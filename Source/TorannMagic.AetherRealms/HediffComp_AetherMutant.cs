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

        public HediffCompProperties_AetherMutant()
        {
            compClass = typeof(HediffComp_AetherMutant);
        }
    }

    /// <summary>
    /// Mutates vanilla RimWorld wildlife to embody an Aether Realm aspect:
    /// turns aggressive when colonists approach, emits aspect motes, and autocasts a weak disruptive spell.
    /// </summary>
    public sealed class HediffComp_AetherMutant : HediffComp
    {
        private int nextCastTick;
        private int nextCheckTick;

        public HediffCompProperties_AetherMutant Props => (HediffCompProperties_AetherMutant)props;

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            Pawn p = Pawn;
            if (p == null || !p.Spawned || p.Dead || p.Downed || p.Map == null) return;

            int now = Find.TickManager?.TicksGame ?? 0;

            // Subtle ambient shimmer so players visually recognize mutated wildlife at a glance.
            if (p.IsHashIntervalTick(160))
            {
                Color c = AetherRealmProfiles.ForSlot(Props.fluidSlot).TintColor;
                FleckMaker.ThrowDustPuffThick(p.DrawPos, p.Map, 0.7f, c);
            }

            if (now < nextCheckTick) return;
            nextCheckTick = now + 45;

            Pawn nearestTarget = FindNearestColonist(p, Props.aggroRadius);
            if (nearestTarget != null && !p.InAggroMentalState && !(p.Faction?.HostileTo(Faction.OfPlayer) ?? false))
            {
                p.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);
            }

            if (now < nextCastTick) return;
            if (!p.InAggroMentalState && !(p.Faction?.HostileTo(Faction.OfPlayer) ?? false)) return;

            Pawn castTarget = FindNearestColonist(p, Props.castRange);
            if (castTarget == null) return;

            TryCastAspectAbility(p, castTarget);
            nextCastTick = now + Props.castCooldownTicks;
        }

        private static Pawn FindNearestColonist(Pawn caster, float maxRange)
        {
            var colonists = caster.Map?.mapPawns?.FreeColonistsSpawned;
            if (colonists == null || colonists.Count == 0) return null;
            float bestDistSq = maxRange * maxRange;
            Pawn best = null;
            for (int i = 0; i < colonists.Count; i++)
            {
                Pawn c = colonists[i];
                if (c == null || c.Dead || c.Downed || !c.Spawned) continue;
                float dSq = c.Position.DistanceToSquared(caster.Position);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    best = c;
                }
            }
            return best;
        }

        private void TryCastAspectAbility(Pawn caster, Pawn target)
        {
            Map map = caster.Map;
            switch (Props.fluidSlot)
            {
                case TMAetherImpurityRegistry.SlotAnimaGrace:
                    // Binding Roots: mild slowing debuff
                    ApplyHediff(target, "TM_AR_BindHD", 0.65f);
                    FleckMaker.ThrowDustPuffThick(target.DrawPos, map, 1.1f, new Color(0.38f, 0.96f, 0.80f));
                    break;

                case TMAetherImpurityRegistry.SlotWildSurge:
                    // Static Jolt: light shock damage + brief stun
                    target.TakeDamage(new DamageInfo(DamageDefOf.Burn, 4f, 0f, -1f, caster));
                    target.stances?.stunner?.StunFor(45, caster);
                    FleckMaker.ThrowMicroSparks(target.DrawPos, map);
                    break;

                case TMAetherImpurityRegistry.SlotNecrotic:
                    // Miasma Spit: leaks Necrotic Miasma into local air + mild toxic buildup
                    EmitImpurity(map, target.Position, TMAetherImpurityRegistry.SlotNecrotic, 0.14f);
                    if (HediffDefOf.ToxicBuildup != null)
                        HealthUtility.AdjustSeverity(target, HediffDefOf.ToxicBuildup, 0.05f);
                    FleckMaker.ThrowDustPuffThick(target.DrawPos, map, 1.2f, new Color(0.30f, 0.86f, 0.50f));
                    break;

                case TMAetherImpurityRegistry.SlotVoidHaze:
                    // Dread Gaze: mild consciousness/sight disruption + Void Haze puff
                    EmitImpurity(map, target.Position, TMAetherImpurityRegistry.SlotVoidHaze, 0.14f);
                    ApplyHediff(target, "TM_AR_DreadHD", 0.65f);
                    FleckMaker.ThrowDustPuffThick(target.DrawPos, map, 1.2f, new Color(0.86f, 0.24f, 0.42f));
                    break;

                default:
                    // Pure Mana — Arcane Pulse: light arcane ping
                    target.TakeDamage(new DamageInfo(DamageDefOf.Frostbite, 4f, 0f, -1f, caster));
                    FleckMaker.ThrowMicroSparks(target.DrawPos, map);
                    break;
            }
        }

        private static void ApplyHediff(Pawn target, string defName, float severity)
        {
            HediffDef hd = DefDatabase<HediffDef>.GetNamedSilentFail(defName);
            if (hd != null)
                HealthUtility.AdjustSeverity(target, hd, severity);
        }

        private static void EmitImpurity(Map map, IntVec3 pos, int slot, float amount)
        {
            var flow = MapComponent_AetherFlow.For(map);
            if (flow?.Solver == null) return;
            int idx = flow.Solver.CellToIndex(pos.x, pos.z);
            if (idx >= 0)
                flow.Solver.AddImpurityImmediate(idx, slot, amount);
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            Pawn?.Drawer?.renderer?.SetAllGraphicsDirty();
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            Pawn?.Drawer?.renderer?.SetAllGraphicsDirty();
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref nextCastTick, "TM_ar_nextCastTick", 0);
        }
    }
}
