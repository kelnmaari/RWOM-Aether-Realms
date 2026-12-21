using RimWorld;
using TorannMagic.AetherFlow;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    public class HediffCompProperties_AetherMutant : HediffCompProperties
    {
        public int fluidSlot = -1;
        public float aggroRadius = 13f;
        public float castRange = 9.5f;
        public int castCooldownTicks = 480;
        public int windupTicks = 90;

        public HediffCompProperties_AetherMutant()
        {
            compClass = typeof(HediffComp_AetherMutant);
        }
    }

    /// <summary>
    /// Mutates vanilla RimWorld wildlife (and Anomaly split forms) to embody an Aether Realm aspect:
    /// turns aggressive when colonists approach, emits aspect motes, and autocasts a telegraphed
    /// weak disruptive spell locked onto a ground tile so players can read and dodge it.
    /// </summary>
    public sealed class HediffComp_AetherMutant : HediffComp
    {
        private const float ImpactRadius = 1.35f;

        private int nextCastTick;
        private int nextCheckTick;
        private int pendingStartTick;
        private int pendingCastTick;
        private IntVec3 pendingCell = IntVec3.Invalid;
        private Pawn pendingTarget;

        public HediffCompProperties_AetherMutant Props => (HediffCompProperties_AetherMutant)props;

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            Pawn p = Pawn;
            if (p == null || !p.Spawned || p.Dead || p.Downed || p.Map == null)
            {
                ClearPendingCast();
                return;
            }

            int now = Find.TickManager?.TicksGame ?? 0;

            // Subtle ambient shimmer so players visually recognize mutated wildlife at a glance.
            if (p.IsHashIntervalTick(160))
            {
                Color c = AetherRealmProfiles.ForSlot(Props.fluidSlot).TintColor;
                FleckMaker.ThrowDustPuffThick(p.DrawPos, p.Map, 0.7f, c);
            }

            // Finish a locked-cell telegraphed cast if one is winding up.
            if (pendingCastTick > 0)
            {
                if (now >= pendingCastTick)
                {
                    IntVec3 lockedCell = pendingCell;
                    ClearPendingCast();

                    bool isSplit = AetherSkillUtility.IsSplitFleshbeast(p);
                    if (lockedCell.IsValid && lockedCell.InBounds(p.Map) && AetherSkillUtility.HasLineOfSight(p, lockedCell))
                    {
                        TryCastAspectAbilityAtCell(p, lockedCell, isSplit);
                    }
                    int cd = isSplit ? Mathf.RoundToInt(Props.castCooldownTicks * 1.75f) : Props.castCooldownTicks;
                    nextCastTick = now + cd;
                }
                else
                {
                    SyncTelegraphVisual();
                    if (p.IsHashIntervalTick(24))
                    {
                        Color c = AetherRealmProfiles.ForSlot(Props.fluidSlot).TintColor;
                        FleckMaker.ThrowDustPuffThick(p.DrawPos, p.Map, 0.55f, c);
                    }
                }
                return;
            }

            if (now < nextCheckTick) return;
            nextCheckTick = now + 45;

            Pawn nearestTarget = AetherSkillUtility.FindNearestColonist(p, Props.aggroRadius, requireLos: false);
            if (nearestTarget != null && !p.InAggroMentalState && !(p.Faction?.HostileTo(Faction.OfPlayer) ?? false))
            {
                p.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);
            }

            if (now < nextCastTick) return;
            if (!p.InAggroMentalState && !(p.Faction?.HostileTo(Faction.OfPlayer) ?? false)) return;

            // Bosses use their own signature kit inside HediffComp_AetherBoss.
            if (AetherSkillUtility.IsBoss(p)) return;

            Pawn castTarget = AetherSkillUtility.FindNearestColonist(p, Props.castRange, requireLos: true);
            if (castTarget == null) return;

            bool split = AetherSkillUtility.IsSplitFleshbeast(p);
            int windup = split ? Mathf.Max(Props.windupTicks, 100) : Mathf.Max(60, Props.windupTicks);

            pendingTarget = castTarget;
            pendingCell = castTarget.Position;
            pendingStartTick = now;
            pendingCastTick = now + windup;

            SyncTelegraphVisual();
            FleckMaker.ThrowLightningGlow(p.DrawPos, p.Map, 0.85f);
        }

        internal void SyncTelegraphVisual()
        {
            if (pendingCastTick <= 0 || !pendingCell.IsValid || Pawn?.Map == null || Pawn.Dead || !Pawn.Spawned)
                return;

            var telegraphs = MapComponent_AetherTelegraphs.For(Pawn.Map);
            if (telegraphs == null) return;

            Color aspectColor = AetherRealmProfiles.ForSlot(Props.fluidSlot).TintColor;
            telegraphs.SetTelegraph(
                owner: this,
                caster: Pawn,
                fluidSlot: Props.fluidSlot,
                originCell: Pawn.Position,
                targetCell: pendingCell,
                radius: ImpactRadius,
                color: aspectColor,
                startTick: pendingStartTick > 0 ? pendingStartTick : pendingCastTick - Props.windupTicks,
                resolveTick: pendingCastTick,
                shape: AetherTelegraphShape.LineAndCircle,
                isBoss: false);
        }

        private void ClearPendingCast()
        {
            if (Pawn?.Map != null)
                MapComponent_AetherTelegraphs.For(Pawn.Map)?.ClearTelegraph(this);
            pendingStartTick = 0;
            pendingCastTick = 0;
            pendingCell = IntVec3.Invalid;
            pendingTarget = null;
        }

        private void TryCastAspectAbilityAtCell(Pawn caster, IntVec3 targetCell, bool isSplit)
        {
            Map map = caster.Map;
            float dmgScale = isSplit ? 0.65f : 1.0f;
            float debuffScale = isSplit ? 0.65f : 1.0f;
            Color aspectColor = AetherRealmProfiles.ForSlot(Props.fluidSlot).TintColor;
            Vector3 targetPos = targetCell.ToVector3Shifted();

            // Players who step out of the glowing Biotech-style circle cleanly dodge the shot!
            var victims = AetherSkillUtility.FindColonistsInRadius(map, targetCell, ImpactRadius);

            // Rich Waylith GPU GLSL 450 beam + impact geometry (respects Classic/Enhanced/Ultra setting)
            AetherShaderVfx.SpawnMinorCastImpact(map, Props.fluidSlot, caster.DrawPos, targetPos, isSplit);

            switch (Props.fluidSlot)
            {
                case TMAetherImpurityRegistry.SlotAnimaGrace:
                    AetherSkillUtility.ThrowBeamTrail(map, caster.DrawPos, targetPos, new Color(0.38f, 0.96f, 0.80f));
                    FleckMaker.ThrowDustPuffThick(targetPos, map, 1.15f, new Color(0.38f, 0.96f, 0.80f));
                    if (victims.Count > 0)
                    {
                        AetherSkillUtility.HealPawnMinorInjuries(caster, isSplit ? 0.8f : 1.8f);
                        for (int i = 0; i < victims.Count; i++)
                            AetherSkillUtility.ApplyHediff(victims[i], "TM_AR_BindHD", 0.60f * debuffScale);
                    }
                    break;

                case TMAetherImpurityRegistry.SlotWildSurge:
                    DamageDef wildDmg = AetherSkillUtility.ResolveDamage("TM_ElectricalBurn", DamageDefOf.Burn);
                    AetherSkillUtility.ThrowBeamTrail(map, caster.DrawPos, targetPos, aspectColor, sparks: true);
                    FleckMaker.ThrowMicroSparks(targetPos, map);
                    for (int i = 0; i < victims.Count; i++)
                    {
                        victims[i].TakeDamage(new DamageInfo(wildDmg, 4.0f * dmgScale, 0.1f, -1f, caster));
                        if (Rand.Chance(isSplit ? 0.35f : 0.55f))
                            victims[i].stances?.stunner?.StunFor(isSplit ? 25 : 35, caster);
                    }
                    break;

                case TMAetherImpurityRegistry.SlotNecrotic:
                    DamageDef necDmg = AetherSkillUtility.ResolveDamage("TM_Toxin", DamageDefOf.Burn);
                    AetherSkillUtility.ThrowBeamTrail(map, caster.DrawPos, targetPos, new Color(0.30f, 0.86f, 0.50f));
                    AetherSkillUtility.EmitImpurity(map, targetCell, TMAetherImpurityRegistry.SlotNecrotic, 0.14f * debuffScale);
                    FleckMaker.ThrowDustPuffThick(targetPos, map, 1.25f, new Color(0.30f, 0.86f, 0.50f));
                    for (int i = 0; i < victims.Count; i++)
                    {
                        victims[i].TakeDamage(new DamageInfo(necDmg, 2.5f * dmgScale, 0f, -1f, caster));
                        if (HediffDefOf.ToxicBuildup != null)
                            HealthUtility.AdjustSeverity(victims[i], HediffDefOf.ToxicBuildup, 0.05f * debuffScale);
                    }
                    break;

                case TMAetherImpurityRegistry.SlotVoidHaze:
                    DamageDef voidDmg = AetherSkillUtility.ResolveDamage("TM_Shadow", DamageDefOf.Blunt);
                    AetherSkillUtility.ThrowBeamTrail(map, caster.DrawPos, targetPos, new Color(0.86f, 0.24f, 0.42f));
                    AetherSkillUtility.EmitImpurity(map, targetCell, TMAetherImpurityRegistry.SlotVoidHaze, 0.14f * debuffScale);
                    FleckMaker.ThrowDustPuffThick(targetPos, map, 1.25f, new Color(0.86f, 0.24f, 0.42f));
                    for (int i = 0; i < victims.Count; i++)
                    {
                        victims[i].TakeDamage(new DamageInfo(voidDmg, 2.5f * dmgScale, 0.1f, -1f, caster));
                        AetherSkillUtility.ApplyHediff(victims[i], "TM_AR_DreadHD", 0.60f * debuffScale);
                    }
                    break;

                default:
                    DamageDef pureDmg = AetherSkillUtility.ResolveDamage("TM_Arcane", DamageDefOf.Frostbite);
                    AetherSkillUtility.ThrowBeamTrail(map, caster.DrawPos, targetPos, new Color(0.55f, 0.90f, 1.00f), sparks: true);
                    FleckMaker.ThrowMicroSparks(targetPos, map);
                    for (int i = 0; i < victims.Count; i++)
                    {
                        victims[i].TakeDamage(new DamageInfo(pureDmg, 4.5f * dmgScale, 0.1f, -1f, caster));
                    }
                    break;
            }
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            Pawn?.Drawer?.renderer?.SetAllGraphicsDirty();
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            ClearPendingCast();
            Pawn?.Drawer?.renderer?.SetAllGraphicsDirty();
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            ClearPendingCast();
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref nextCastTick, "TM_ar_nextCastTick", 0);
            Scribe_Values.Look(ref nextCheckTick, "TM_ar_nextCheckTick", 0);
            Scribe_Values.Look(ref pendingStartTick, "TM_ar_pendingStartTick", 0);
            Scribe_Values.Look(ref pendingCastTick, "TM_ar_pendingCastTick", 0);
            Scribe_Values.Look(ref pendingCell, "TM_ar_pendingCell", IntVec3.Invalid);
            Scribe_References.Look(ref pendingTarget, "TM_ar_pendingTarget");
        }
    }
}
