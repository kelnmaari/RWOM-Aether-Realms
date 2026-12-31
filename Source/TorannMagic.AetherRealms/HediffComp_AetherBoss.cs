using System.Collections.Generic;
using RimWorld;
using TorannMagic.AetherFlow;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    public class HediffCompProperties_AetherBoss : HediffCompProperties
    {
        public HediffCompProperties_AetherBoss()
        {
            compClass = typeof(HediffComp_AetherBoss);
        }
    }

    /// <summary>
    /// Marks a realm's Sanctuary mini-boss (optional Anomaly entity or alpha mutant fallback):
    /// provides two Biotech-style telegraphed signature skills with ground zone/beam previews,
    /// amplifies visual shimmer, tracks realmSlot for trophy drops, and spawns guaranteed
    /// aspect crystals + an Atlas relic on death.
    /// </summary>
    public sealed class HediffComp_AetherBoss : HediffComp
    {
        private const int SkillNone = 0;
        private const int SkillPrimary = 1;
        private const int SkillSecondary = 2;

        private static int activeBossCount;
        private static int activeGameHash;

        internal static int ActiveBossCount
        {
            get
            {
                EnsureCurrentGame();
                return activeBossCount;
            }
        }

        private static void EnsureCurrentGame()
        {
            int hash = Current.Game != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Current.Game) : 0;
            if (hash != activeGameHash)
            {
                activeGameHash = hash;
                activeBossCount = 0;
            }
        }

        public int realmSlot = -1;
        public float powerScale = 1.0f;
        private bool droppedLoot;
        private bool countedActive;

        // Combat skill timers & locked telegraphed cast
        private int nextPrimaryTick;
        private int nextSecondaryTick;
        private int nextCheckTick;
        private int pendingSkill;
        private int pendingStartTick;
        private int pendingResolveTick;
        private IntVec3 pendingCell = IntVec3.Invalid;
        private Pawn pendingTarget;
        private bool usedPhaseTrigger;
        private List<IntVec3> pendingFanCells = new List<IntVec3>();

        public override string CompLabelInBracketsExtra
        {
            get
            {
                int tier = AetherRealmScaling.TierForScale(powerScale);
                if (powerScale <= 1.05f) return "TM_AR_BossTag".Translate();
                return "TM_AR_BossTagTier".Translate(tier, powerScale.ToString("0.0"));
            }
        }

        private void RegisterActiveBoss()
        {
            EnsureCurrentGame();
            if (countedActive || Pawn == null || Pawn.Dead) return;
            countedActive = true;
            activeBossCount++;
        }

        private void UnregisterActiveBoss()
        {
            EnsureCurrentGame();
            if (!countedActive) return;
            countedActive = false;
            if (activeBossCount > 0) activeBossCount--;
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            RegisterActiveBoss();
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            Pawn p = Pawn;
            if (p == null || !p.Spawned || p.Dead || p.Downed || p.Map == null)
            {
                ClearPending();
                return;
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            Color tint = AetherRealmProfiles.ForSlot(realmSlot).TintColor;

            if (p.IsHashIntervalTick(110))
            {
                FleckMaker.ThrowDustPuffThick(p.DrawPos, p.Map, 1.35f, tint);
            }

            // Finish active telegraphed boss skill.
            if (pendingSkill != SkillNone)
            {
                if (now >= pendingResolveTick)
                {
                    int skill = pendingSkill;
                    Pawn target = pendingTarget;
                    IntVec3 cell = pendingCell;
                    var fanSnapshot = new List<IntVec3>(pendingFanCells);
                    ClearPending();
                    ResolveBossSkill(p, skill, target, cell, fanSnapshot, now);
                }
                else
                {
                    SyncTelegraphVisual();
                    if (p.IsHashIntervalTick(28))
                    {
                        FleckMaker.ThrowDustPuffThick(p.DrawPos, p.Map, 0.9f, tint);
                    }
                }
                return;
            }

            if (now < nextCheckTick) return;
            nextCheckTick = now + 50;

            bool hostile = p.InAggroMentalState || (p.Faction?.HostileTo(Faction.OfPlayer) ?? false);
            if (!hostile) return;

            Pawn nearest = AetherSkillUtility.FindNearestColonist(p, 18f, requireLos: false);
            if (nearest == null) return;

            if (now >= nextSecondaryTick && TryBeginSecondarySkill(p, nearest, now, tint))
                return;

            if (now >= nextPrimaryTick && TryBeginPrimarySkill(p, now, tint))
                return;
        }

        private void ClearPending()
        {
            if (Pawn?.Map != null)
                MapComponent_AetherTelegraphs.For(Pawn.Map)?.ClearTelegraph(this);
            pendingSkill = SkillNone;
            pendingStartTick = 0;
            pendingResolveTick = 0;
            pendingCell = IntVec3.Invalid;
            pendingTarget = null;
            pendingFanCells?.Clear();
        }

        private float GetTelegraphRadius(int skill)
        {
            if (skill == SkillPrimary)
            {
                return realmSlot switch
                {
                    TMAetherImpurityRegistry.SlotAnimaGrace => 4.2f,
                    TMAetherImpurityRegistry.SlotNecrotic => 4.5f,
                    TMAetherImpurityRegistry.SlotVoidHaze => 4.8f,
                    TMAetherImpurityRegistry.SlotWildSurge => 1.9f,
                    _ => 1.55f
                };
            }
            return realmSlot switch
            {
                TMAetherImpurityRegistry.SlotAnimaGrace => 5.0f,
                TMAetherImpurityRegistry.SlotWildSurge => 2.5f,
                TMAetherImpurityRegistry.SlotNecrotic => 3.0f,
                TMAetherImpurityRegistry.SlotVoidHaze => 2.2f,
                _ => 3.5f
            };
        }

        private AetherTelegraphShape GetTelegraphShape(int skill)
        {
            if (skill == SkillPrimary)
            {
                return realmSlot switch
                {
                    TMAetherImpurityRegistry.SlotAnimaGrace => AetherTelegraphShape.FieldAoE,
                    TMAetherImpurityRegistry.SlotNecrotic => AetherTelegraphShape.FieldAoE,
                    TMAetherImpurityRegistry.SlotVoidHaze => AetherTelegraphShape.SelfRing,
                    TMAetherImpurityRegistry.SlotWildSurge => AetherTelegraphShape.LineAndCircle,
                    _ => AetherTelegraphShape.FanVolley
                };
            }
            return realmSlot switch
            {
                TMAetherImpurityRegistry.SlotAnimaGrace => AetherTelegraphShape.SelfRing,
                TMAetherImpurityRegistry.SlotWildSurge => AetherTelegraphShape.BlinkLine,
                TMAetherImpurityRegistry.SlotNecrotic => AetherTelegraphShape.FieldAoE,
                TMAetherImpurityRegistry.SlotVoidHaze => AetherTelegraphShape.BlinkLine,
                _ => AetherTelegraphShape.SelfRing
            };
        }

        internal void SyncTelegraphVisual()
        {
            if (pendingSkill == SkillNone || Pawn?.Map == null || Pawn.Dead || !Pawn.Spawned)
                return;

            IntVec3 cell = pendingCell.IsValid ? pendingCell : Pawn.Position;
            var telegraphs = MapComponent_AetherTelegraphs.For(Pawn.Map);
            if (telegraphs == null) return;

            Color tint = AetherRealmProfiles.ForSlot(realmSlot).TintColor;
            telegraphs.SetTelegraph(
                owner: this,
                caster: Pawn,
                fluidSlot: realmSlot,
                originCell: Pawn.Position,
                targetCell: cell,
                radius: GetTelegraphRadius(pendingSkill),
                color: tint,
                startTick: pendingStartTick > 0 ? pendingStartTick : pendingResolveTick - 140,
                resolveTick: pendingResolveTick,
                shape: GetTelegraphShape(pendingSkill),
                isBoss: true,
                fanCells: pendingSkill == SkillPrimary && realmSlot == -1 ? pendingFanCells : null);
        }

        private bool TryBeginPrimarySkill(Pawn caster, int now, Color tint)
        {
            switch (realmSlot)
            {
                case TMAetherImpurityRegistry.SlotAnimaGrace:
                {
                    Pawn target = AetherSkillUtility.FindNearestColonist(caster, 14f, requireLos: true);
                    if (target == null) return false;
                    StartTelegraph(caster, SkillPrimary, target, target.Position, now, 165, tint, "TM_AR_Skill_SporeBloom");
                    return true;
                }

                case TMAetherImpurityRegistry.SlotWildSurge:
                {
                    Pawn target = AetherSkillUtility.FindNearestColonist(caster, 15f, requireLos: true);
                    if (target == null) return false;
                    StartTelegraph(caster, SkillPrimary, target, target.Position, now, 140, tint, "TM_AR_Skill_ChainSurge");
                    return true;
                }

                case TMAetherImpurityRegistry.SlotNecrotic:
                {
                    Pawn target = AetherSkillUtility.FindNearestColonist(caster, 14f, requireLos: true);
                    if (target == null) return false;
                    StartTelegraph(caster, SkillPrimary, target, target.Position, now, 165, tint, "TM_AR_Skill_MiasmaWave");
                    return true;
                }

                case TMAetherImpurityRegistry.SlotVoidHaze:
                {
                    Pawn target = AetherSkillUtility.FindNearestColonist(caster, 6.2f, requireLos: true);
                    if (target == null) return false;
                    StartTelegraph(caster, SkillPrimary, null, caster.Position, now, 150, tint, "TM_AR_Skill_DistortionPulse");
                    return true;
                }

                default:
                {
                    // Pure Mana — Prismatic Volley: lock 3-prong fan toward primary target so players can sidestep beams
                    Pawn target = AetherSkillUtility.FindNearestColonist(caster, 16f, requireLos: true);
                    if (target == null) return false;
                    BuildPrismaticFan(caster, target.Position, caster.Map);
                    StartTelegraph(caster, SkillPrimary, target, target.Position, now, 150, tint, "TM_AR_Skill_PrismaticVolley");
                    return true;
                }
            }
        }

        private void BuildPrismaticFan(Pawn caster, IntVec3 targetCell, Map map)
        {
            if (pendingFanCells == null) pendingFanCells = new List<IntVec3>(3);
            pendingFanCells.Clear();
            pendingFanCells.Add(targetCell);

            Vector3 dir = (targetCell - caster.Position).ToVector3();
            float dist = dir.magnitude;
            if (dist < 1f) return;

            float baseAngle = Mathf.Atan2(dir.z, dir.x);
            float spreadRad = 22f * Mathf.Deg2Rad;
            for (int side = -1; side <= 1; side += 2)
            {
                float a = baseAngle + side * spreadRad;
                IntVec3 wing = caster.Position + new IntVec3(
                    Mathf.RoundToInt(Mathf.Cos(a) * dist),
                    0,
                    Mathf.RoundToInt(Mathf.Sin(a) * dist));
                wing.ClampInsideMap(map);
                pendingFanCells.Add(wing);
            }
        }

        private bool TryBeginSecondarySkill(Pawn caster, Pawn nearest, int now, Color tint)
        {
            float hpPct = caster.health?.summaryHealth?.SummaryHealthPercent ?? 1f;

            switch (realmSlot)
            {
                case TMAetherImpurityRegistry.SlotAnimaGrace:
                {
                    if (hpPct > 0.85f) return false;
                    StartTelegraph(caster, SkillSecondary, null, caster.Position, now, 100, tint, "TM_AR_Skill_GroveSymbiosis");
                    return true;
                }

                case TMAetherImpurityRegistry.SlotWildSurge:
                {
                    Pawn far = AetherSkillUtility.FindFurthestColonistInRange(caster, 6f, 13f, requireLos: true);
                    if (far == null) return false;
                    if (!CellFinder.TryFindRandomCellNear(far.Position, caster.Map, 2, c => c.Walkable(caster.Map) && c.GetFirstPawn(caster.Map) == null, out IntVec3 dest))
                        return false;
                    StartTelegraph(caster, SkillSecondary, far, dest, now, 150, tint, "TM_AR_Skill_TempestLunge");
                    return true;
                }

                case TMAetherImpurityRegistry.SlotNecrotic:
                {
                    Corpse corpse = FindNearbyMutantCorpse(caster, 9f);
                    if (corpse != null)
                    {
                        StartTelegraph(caster, SkillSecondary, null, corpse.Position, now, 110, tint, "TM_AR_Skill_CarrionHarvest");
                        return true;
                    }
                    if (!usedPhaseTrigger && hpPct <= 0.50f)
                    {
                        usedPhaseTrigger = true;
                        StartTelegraph(caster, SkillSecondary, null, caster.Position, now, 115, tint, "TM_AR_Skill_CarrionHarvest");
                        return true;
                    }
                    return false;
                }

                case TMAetherImpurityRegistry.SlotVoidHaze:
                {
                    Pawn far = AetherSkillUtility.FindFurthestColonistInRange(caster, 5f, 15f, requireLos: true);
                    if (far == null) return false;
                    IntVec3 preferred = far.Position + (far.Position - caster.Position).ClampMagnitude(1);
                    if (!preferred.InBounds(caster.Map) || !preferred.Walkable(caster.Map) || preferred.GetFirstPawn(caster.Map) != null)
                    {
                        if (!CellFinder.TryFindRandomCellNear(far.Position, caster.Map, 2, c => c.Walkable(caster.Map) && c.GetFirstPawn(caster.Map) == null, out preferred))
                            return false;
                    }
                    StartTelegraph(caster, SkillSecondary, far, preferred, now, 145, tint, "TM_AR_Skill_VoidBlink");
                    return true;
                }

                default:
                {
                    if (usedPhaseTrigger || hpPct > 0.55f) return false;
                    usedPhaseTrigger = true;
                    StartTelegraph(caster, SkillSecondary, null, caster.Position, now, 90, tint, "TM_AR_Skill_AetherBarrier");
                    return true;
                }
            }
        }

        private void StartTelegraph(Pawn caster, int skill, Pawn target, IntVec3 cell, int now, int windupTicks, Color tint, string labelKey)
        {
            pendingSkill = skill;
            pendingTarget = target;
            pendingCell = cell;
            pendingStartTick = now;
            pendingResolveTick = now + windupTicks;

            SyncTelegraphVisual();
            AetherSkillUtility.ThrowCallout(caster, labelKey);
            FleckMaker.ThrowLightningGlow(caster.DrawPos, caster.Map, 1.3f);
        }

        private void ResolveBossSkill(Pawn caster, int skill, Pawn target, IntVec3 cell, List<IntVec3> fanCells, int now)
        {
            Map map = caster.Map;
            Color tint = AetherRealmProfiles.ForSlot(realmSlot).TintColor;
            float dmgMult = AetherRealmScaling.BossSkillDamageMultiplier(powerScale);
            float healMult = AetherRealmScaling.BossHealMultiplier(powerScale);

            if (skill == SkillPrimary)
            {
                switch (realmSlot)
                {
                    case TMAetherImpurityRegistry.SlotAnimaGrace:
                        ResolveSporeBloom(caster, map, cell, tint, dmgMult);
                        nextPrimaryTick = now + 780;
                        break;

                    case TMAetherImpurityRegistry.SlotWildSurge:
                        ResolveChainSurge(caster, map, cell, tint, dmgMult);
                        nextPrimaryTick = now + 690;
                        break;

                    case TMAetherImpurityRegistry.SlotNecrotic:
                        ResolveMiasmaWave(caster, map, cell, tint, dmgMult);
                        nextPrimaryTick = now + 750;
                        break;

                    case TMAetherImpurityRegistry.SlotVoidHaze:
                        ResolveDistortionPulse(caster, map, tint, dmgMult);
                        nextPrimaryTick = now + 720;
                        break;

                    default:
                        ResolvePrismaticVolley(caster, map, cell, fanCells, tint, dmgMult);
                        nextPrimaryTick = now + 720;
                        break;
                }
            }
            else if (skill == SkillSecondary)
            {
                switch (realmSlot)
                {
                    case TMAetherImpurityRegistry.SlotAnimaGrace:
                        ResolveGroveSymbiosis(caster, map, tint, healMult);
                        nextSecondaryTick = now + 1080;
                        break;

                    case TMAetherImpurityRegistry.SlotWildSurge:
                        ResolveTempestLunge(caster, map, cell, tint, dmgMult);
                        nextSecondaryTick = now + 900;
                        break;

                    case TMAetherImpurityRegistry.SlotNecrotic:
                        ResolveCarrionHarvest(caster, map, cell, tint, dmgMult, healMult);
                        nextSecondaryTick = now + 600;
                        break;

                    case TMAetherImpurityRegistry.SlotVoidHaze:
                        ResolveVoidBlink(caster, map, cell, tint, dmgMult);
                        nextSecondaryTick = now + 960;
                        break;

                    default:
                        ResolveAetherBarrier(caster, map, tint, dmgMult);
                        nextSecondaryTick = now + 99999;
                        break;
                }
            }
        }

        private static void ResolvePrismaticVolley(Pawn caster, Map map, IntVec3 primaryCell, List<IntVec3> fanCells, Color tint, float dmgMult)
        {
            DamageDef arcane = AetherSkillUtility.ResolveDamage("TM_Arcane", DamageDefOf.Frostbite);
            var hitPawns = new HashSet<Pawn>();
            var impactPoints = (fanCells != null && fanCells.Count > 0) ? fanCells : new List<IntVec3> { primaryCell };

            for (int i = 0; i < impactPoints.Count; i++)
            {
                IntVec3 cell = impactPoints[i];
                if (!cell.IsValid || !cell.InBounds(map)) continue;
                Vector3 endPos = cell.ToVector3Shifted();
                AetherShaderVfx.SpawnBossPrimaryImpact(map, -1, caster.DrawPos, endPos, 1.55f);
                AetherSkillUtility.ThrowBeamTrail(map, caster.DrawPos, endPos, tint, sparks: true);
                FleckMaker.ThrowMicroSparks(endPos, map);

                var victims = AetherSkillUtility.FindColonistsInRadius(map, cell, 1.55f);
                for (int v = 0; v < victims.Count; v++)
                {
                    if (!hitPawns.Add(victims[v])) continue;
                    victims[v].TakeDamage(new DamageInfo(arcane, 7.0f * dmgMult, 0.25f, -1f, caster));
                }
            }
        }

        private static void ResolveAetherBarrier(Pawn caster, Map map, Color tint, float dmgMult)
        {
            AetherSkillUtility.ApplyHediff(caster, "TM_AR_BossBarrierHD", 1.0f);
            AetherShaderVfx.SpawnBossSecondaryImpact(map, -1, caster.DrawPos, caster.DrawPos, 3.5f);
            AetherSkillUtility.ThrowTelegraphRing(map, caster.DrawPos, 3.5f, tint, 16);

            DamageDef arcane = AetherSkillUtility.ResolveDamage("TM_Arcane", DamageDefOf.Frostbite);
            var nearby = AetherSkillUtility.FindColonistsInRadius(map, caster.Position, 3.5f, losSource: caster);
            for (int i = 0; i < nearby.Count; i++)
            {
                Pawn t = nearby[i];
                t.TakeDamage(new DamageInfo(arcane, 5.0f * dmgMult, 0.15f, -1f, caster));
                t.stances?.stunner?.StunFor(35, caster);
            }
        }

        private static void ResolveSporeBloom(Pawn caster, Map map, IntVec3 cell, Color tint, float dmgMult)
        {
            if (!cell.IsValid || !cell.InBounds(map)) return;
            DamageDef toxin = AetherSkillUtility.ResolveDamage("TM_Toxin", DamageDefOf.Burn);
            AetherShaderVfx.SpawnBossPrimaryImpact(map, TMAetherImpurityRegistry.SlotAnimaGrace, caster.DrawPos, cell.ToVector3Shifted(), 4.2f);
            AetherSkillUtility.ThrowTelegraphRing(map, cell.ToVector3Shifted(), 4.2f, tint, 16);
            var victims = AetherSkillUtility.FindColonistsInRadius(map, cell, 4.2f);
            for (int i = 0; i < victims.Count; i++)
            {
                Pawn t = victims[i];
                AetherSkillUtility.ApplyHediff(t, "TM_AR_BindHD", 0.80f);
                if (HediffDefOf.ToxicBuildup != null)
                    HealthUtility.AdjustSeverity(t, HediffDefOf.ToxicBuildup, 0.06f);
                t.TakeDamage(new DamageInfo(toxin, 3.5f * dmgMult, 0f, -1f, caster));
            }
        }

        private static void ResolveGroveSymbiosis(Pawn caster, Map map, Color tint, float healMult)
        {
            AetherSkillUtility.HealPawnMinorInjuries(caster, 14f * healMult);
            AetherShaderVfx.SpawnBossSecondaryImpact(map, TMAetherImpurityRegistry.SlotAnimaGrace, caster.DrawPos, caster.DrawPos, 5.0f);
            AetherSkillUtility.ThrowTelegraphRing(map, caster.DrawPos, 5.0f, tint, 14);

            var pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn ally = pawns[i];
                if (ally == null || ally == caster || ally.Dead || ally.Downed) continue;
                if (ally.Position.DistanceToSquared(caster.Position) > 64f) continue;
                if (!AetherSkillUtility.HasRealmMutantHediff(ally)) continue;
                AetherSkillUtility.HealPawnMinorInjuries(ally, 6f * healMult);
                AetherSkillUtility.ApplyHediff(ally, "TM_AR_BossHasteHD", 1.0f);
                AetherShaderVfx.SpawnMinorCastImpact(map, TMAetherImpurityRegistry.SlotAnimaGrace, caster.DrawPos, ally.DrawPos, isSplit: true);
                FleckMaker.ThrowDustPuffThick(ally.DrawPos, map, 0.85f, tint);
            }
        }

        private static void ResolveChainSurge(Pawn caster, Map map, IntVec3 lockedCell, Color tint, float dmgMult)
        {
            if (!lockedCell.IsValid || !lockedCell.InBounds(map)) return;
            DamageDef lightning = AetherSkillUtility.ResolveDamage("TM_Lightning", DamageDefOf.Burn);
            Vector3 strikePos = lockedCell.ToVector3Shifted();
            AetherShaderVfx.SpawnBossPrimaryImpact(map, TMAetherImpurityRegistry.SlotWildSurge, caster.DrawPos, strikePos, 1.9f);
            AetherSkillUtility.ThrowBeamTrail(map, caster.DrawPos, strikePos, tint, sparks: true);
            FleckMaker.ThrowLightningGlow(strikePos, map, 1.0f);

            // Hits only if a colonist remained inside the locked danger circle!
            var initialHits = AetherSkillUtility.FindColonistsInRadius(map, lockedCell, 1.9f);
            if (initialHits.Count == 0) return;

            Pawn current = initialHits[0];
            Vector3 fromPos = strikePos;
            var hit = new HashSet<Pawn>();
            float[] damages = { 8.0f * dmgMult, 6.0f * dmgMult, 4.5f * dmgMult };

            for (int bounce = 0; bounce < damages.Length && current != null; bounce++)
            {
                hit.Add(current);
                if (bounce > 0)
                {
                    AetherShaderVfx.SpawnMinorCastImpact(map, TMAetherImpurityRegistry.SlotWildSurge, fromPos, current.DrawPos, isSplit: false);
                    AetherSkillUtility.ThrowBeamTrail(map, fromPos, current.DrawPos, tint, sparks: true);
                }
                current.TakeDamage(new DamageInfo(lightning, damages[bounce], 0.2f, -1f, caster));
                if (bounce == 0)
                    current.stances?.stunner?.StunFor(40, caster);
                FleckMaker.ThrowLightningGlow(current.DrawPos, map, 0.9f);

                fromPos = current.DrawPos;
                var candidates = AetherSkillUtility.FindColonistsInRadius(map, current.Position, 4.5f);
                Pawn next = null;
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (!hit.Contains(candidates[i]))
                    {
                        next = candidates[i];
                        break;
                    }
                }
                current = next;
            }
        }

        private static void ResolveTempestLunge(Pawn caster, Map map, IntVec3 dest, Color tint, float dmgMult)
        {
            if (!dest.IsValid || !dest.InBounds(map)) return;
            if (!dest.Walkable(map) || dest.GetFirstPawn(map) != null)
            {
                if (!CellFinder.TryFindRandomCellNear(dest, map, 2, c => c.Walkable(map) && c.GetFirstPawn(map) == null, out dest))
                    return;
            }

            Vector3 originPos = caster.DrawPos;
            AetherShaderVfx.SpawnBossSecondaryImpact(map, TMAetherImpurityRegistry.SlotWildSurge, originPos, dest.ToVector3Shifted(), 2.5f);
            AetherSkillUtility.ThrowBeamTrail(map, originPos, dest.ToVector3Shifted(), tint, sparks: true);
            caster.Position = dest;
            caster.Notify_Teleported(endCurrentJob: false, resetTweenedPos: true);
            AetherSkillUtility.ThrowTelegraphRing(map, dest.ToVector3Shifted(), 2.5f, tint, 12);

            DamageDef elec = AetherSkillUtility.ResolveDamage("TM_ElectricalBurn", DamageDefOf.Burn);
            var victims = AetherSkillUtility.FindColonistsInRadius(map, dest, 2.5f);
            for (int i = 0; i < victims.Count; i++)
            {
                victims[i].TakeDamage(new DamageInfo(elec, 6.0f * dmgMult, 0.15f, -1f, caster));
                victims[i].stances?.stunner?.StunFor(30, caster);
            }
        }

        private static void ResolveMiasmaWave(Pawn caster, Map map, IntVec3 cell, Color tint, float dmgMult)
        {
            if (!cell.IsValid || !cell.InBounds(map)) return;
            DamageDef decay = AetherSkillUtility.ResolveDamage("TM_DecayDD", AetherSkillUtility.ResolveDamage("TM_Toxin", DamageDefOf.Burn));
            AetherShaderVfx.SpawnBossPrimaryImpact(map, TMAetherImpurityRegistry.SlotNecrotic, caster.DrawPos, cell.ToVector3Shifted(), 4.5f);
            AetherSkillUtility.EmitImpurityDisk(map, cell, 3, TMAetherImpurityRegistry.SlotNecrotic, 0.35f);
            AetherSkillUtility.ThrowTelegraphRing(map, cell.ToVector3Shifted(), 4.5f, tint, 16);

            var victims = AetherSkillUtility.FindColonistsInRadius(map, cell, 4.5f);
            for (int i = 0; i < victims.Count; i++)
            {
                Pawn t = victims[i];
                t.TakeDamage(new DamageInfo(decay, 6.0f * dmgMult, 0.15f, -1f, caster));
                if (HediffDefOf.ToxicBuildup != null)
                    HealthUtility.AdjustSeverity(t, HediffDefOf.ToxicBuildup, 0.10f);
            }
        }

        private static void ResolveCarrionHarvest(Pawn caster, Map map, IntVec3 cell, Color tint, float dmgMult, float healMult)
        {
            if (!cell.IsValid || !cell.InBounds(map)) cell = caster.Position;
            Corpse corpse = FindNearbyMutantCorpse(caster, 9.5f);
            if (corpse != null && !corpse.Destroyed)
            {
                cell = corpse.Position;
                corpse.Destroy(DestroyMode.Vanish);
            }

            // Pawn-only corpse blast keeps sanctuary walls and dropped relics completely safe.
            DamageDef blast = AetherSkillUtility.ResolveDamage("TM_CorpseExplosion", DamageDefOf.Bomb);
            AetherShaderVfx.SpawnBossSecondaryImpact(map, TMAetherImpurityRegistry.SlotNecrotic, caster.DrawPos, cell.ToVector3Shifted(), 3.0f);
            AetherSkillUtility.EmitImpurityDisk(map, cell, 2, TMAetherImpurityRegistry.SlotNecrotic, 0.30f);
            AetherSkillUtility.ThrowTelegraphRing(map, cell.ToVector3Shifted(), 3.0f, tint, 14);
            AetherSkillUtility.HealPawnMinorInjuries(caster, 18f * healMult);

            var victims = AetherSkillUtility.FindColonistsInRadius(map, cell, 3.0f);
            for (int i = 0; i < victims.Count; i++)
            {
                victims[i].TakeDamage(new DamageInfo(blast, 8.0f * dmgMult, 0.2f, -1f, caster));
            }
        }

        private static void ResolveDistortionPulse(Pawn caster, Map map, Color tint, float dmgMult)
        {
            DamageDef dist = AetherSkillUtility.ResolveDamage("TM_DistortionDD", DamageDefOf.Blunt);
            AetherShaderVfx.SpawnBossPrimaryImpact(map, TMAetherImpurityRegistry.SlotVoidHaze, caster.DrawPos, caster.DrawPos, 4.8f);
            AetherSkillUtility.EmitImpurityDisk(map, caster.Position, 3, TMAetherImpurityRegistry.SlotVoidHaze, 0.35f);
            AetherSkillUtility.ThrowTelegraphRing(map, caster.DrawPos, 4.8f, tint, 18);

            var victims = AetherSkillUtility.FindColonistsInRadius(map, caster.Position, 4.8f, losSource: caster);
            for (int i = 0; i < victims.Count; i++)
            {
                Pawn t = victims[i];
                t.TakeDamage(new DamageInfo(dist, 6.5f * dmgMult, 0.25f, -1f, caster));
                AetherSkillUtility.ApplyHediff(t, "TM_AR_DreadHD", 0.85f);
            }
        }

        private static void ResolveVoidBlink(Pawn caster, Map map, IntVec3 preferred, Color tint, float dmgMult)
        {
            if (!preferred.IsValid || !preferred.InBounds(map)) return;
            if (!preferred.Walkable(map) || preferred.GetFirstPawn(map) != null)
            {
                if (!CellFinder.TryFindRandomCellNear(preferred, map, 2, c => c.Walkable(map) && c.GetFirstPawn(map) == null, out preferred))
                    return;
            }

            Vector3 originPos = caster.DrawPos;
            AetherShaderVfx.SpawnBossSecondaryImpact(map, TMAetherImpurityRegistry.SlotVoidHaze, originPos, preferred.ToVector3Shifted(), 2.2f);
            AetherSkillUtility.ThrowTelegraphRing(map, originPos, 1.8f, tint, 10);
            caster.Position = preferred;
            caster.Notify_Teleported(endCurrentJob: false, resetTweenedPos: true);
            AetherSkillUtility.ThrowTelegraphRing(map, preferred.ToVector3Shifted(), 2.2f, tint, 12);
            AetherSkillUtility.EmitImpurity(map, preferred, TMAetherImpurityRegistry.SlotVoidHaze, 0.25f);

            DamageDef shadow = AetherSkillUtility.ResolveDamage("TM_Shadow", DamageDefOf.Blunt);
            var victims = AetherSkillUtility.FindColonistsInRadius(map, preferred, 2.2f);
            for (int i = 0; i < victims.Count; i++)
            {
                victims[i].TakeDamage(new DamageInfo(shadow, 5.0f * dmgMult, 0.2f, -1f, caster));
                AetherSkillUtility.ApplyHediff(victims[i], "TM_AR_DreadHD", 0.60f);
            }
        }

        private static Corpse FindNearbyMutantCorpse(Pawn caster, float maxRange)
        {
            Map map = caster.Map;
            if (map == null) return null;
            float rSq = maxRange * maxRange;
            var corpses = map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse);
            for (int i = 0; i < corpses.Count; i++)
            {
                if (!(corpses[i] is Corpse c) || c.Destroyed || !c.Spawned) continue;
                if (c.Position.DistanceToSquared(caster.Position) > rSq) continue;
                Pawn inner = c.InnerPawn;
                if (inner != null && AetherSkillUtility.HasRealmMutantHediff(inner))
                    return c;
            }
            return null;
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            UnregisterActiveBoss();
            ClearPending();
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            UnregisterActiveBoss();
            ClearPending();
            if (droppedLoot) return;
            droppedLoot = true;

            Pawn p = Pawn;
            Map map = p?.MapHeld;
            IntVec3 pos = p?.PositionHeld ?? IntVec3.Invalid;
            if (map == null || !pos.IsValid || !pos.InBounds(map)) return;

            AetherRealmProfile profile = AetherRealmProfiles.ForSlot(realmSlot);
            int depth = MapComponent_AetherRealmEvents.For(map)?.realmDepth ?? 1;
            float rewardMult = AetherRealmScaling.RewardMultiplier(powerScale) * AetherRealmScaling.DepthLootMultiplier(depth);

            ThingDef crystalDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.PrimaryCrystalDef);
            if (crystalDef != null && profile.MiniBossDropCrystalCount > 0)
            {
                int crystalCount = Mathf.RoundToInt(profile.MiniBossDropCrystalCount * rewardMult);
                AetherRealmScaling.SpawnStacked(crystalDef, crystalCount, pos, map);
            }

            ThingDef magicyteDef = DefDatabase<ThingDef>.GetNamedSilentFail("RawMagicyte");
            if (magicyteDef != null)
            {
                AetherRealmScaling.SpawnStacked(magicyteDef, Mathf.RoundToInt(35f * rewardMult), pos, map);
            }

            if (!profile.MiniBossAtlasDropDef.NullOrEmpty())
            {
                ThingDef atlasDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.MiniBossAtlasDropDef);
                if (atlasDef != null)
                {
                    int atlasCount = 1 + (powerScale >= 3.0f ? 1 : 0) + (powerScale >= 5.5f ? 1 : 0);
                    AetherRealmScaling.SpawnStacked(atlasDef, atlasCount, pos, map);
                }
            }

            int remainingBosses = Building_AetherReliquary.CountLivingBossesOnMap(map);
            if (p.Faction != Faction.OfPlayer)
            {
                if (remainingBosses > 0)
                {
                    Messages.Message(
                        "TM_AR_BossDefeatedRemainingMsg".Translate(p.LabelShortCap, profile.LabelKey.Translate(), remainingBosses),
                        new TargetInfo(pos, map),
                        MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    Messages.Message(
                        "TM_AR_BossDefeatedMsg".Translate(p.LabelShortCap, profile.LabelKey.Translate()),
                        new TargetInfo(pos, map),
                        MessageTypeDefOf.PositiveEvent);
                }
            }

            // Unseal Northern Sanctuary reliquary(ies) and unlock the Return Gate once ALL bosses are slain!
            if (remainingBosses == 0)
            {
                Building_AetherReliquary.UnlockAllOnMap(map);
                MapComponent_AetherRealmEvents.For(map)?.OnBossCleared();
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref realmSlot, "TM_ar_bossRealmSlot", -1);
            Scribe_Values.Look(ref powerScale, "TM_ar_bossPowerScale", 1.0f);
            Scribe_Values.Look(ref droppedLoot, "TM_ar_bossDroppedLoot", false);
            Scribe_Values.Look(ref nextPrimaryTick, "TM_ar_bossNextPrimary", 0);
            Scribe_Values.Look(ref nextSecondaryTick, "TM_ar_bossNextSecondary", 0);
            Scribe_Values.Look(ref nextCheckTick, "TM_ar_bossNextCheck", 0);
            Scribe_Values.Look(ref pendingSkill, "TM_ar_bossPendingSkill", SkillNone);
            Scribe_Values.Look(ref pendingStartTick, "TM_ar_bossPendingStart", 0);
            Scribe_Values.Look(ref pendingResolveTick, "TM_ar_bossPendingTick", 0);
            Scribe_Values.Look(ref pendingCell, "TM_ar_bossPendingCell", IntVec3.Invalid);
            Scribe_References.Look(ref pendingTarget, "TM_ar_bossPendingTarget");
            Scribe_Values.Look(ref usedPhaseTrigger, "TM_ar_bossUsedPhase", false);
            Scribe_Collections.Look(ref pendingFanCells, "TM_ar_bossFanCells", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (pendingFanCells == null) pendingFanCells = new List<IntVec3>();
                RegisterActiveBoss();
            }
        }
    }
}
