using System.Collections.Generic;
using RimWorld;
using TorannMagic.AetherFlow;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    /// <summary>
    /// Shared targeting, LOS, RWoM damage lookup, telegraph VFX, and aspect helper routines
    /// for Aether Realm minor mutants and sanctuary mini-bosses.
    /// </summary>
    internal static class AetherSkillUtility
    {
        public static bool IsSplitFleshbeast(Pawn p)
        {
            string defName = p?.kindDef?.defName;
            return defName == "Fingerspike" || defName == "Trispike" || defName == "Toughspike";
        }

        public static DamageDef ResolveDamage(string defName, DamageDef fallback)
        {
            if (!defName.NullOrEmpty())
            {
                DamageDef found = DefDatabase<DamageDef>.GetNamedSilentFail(defName);
                if (found != null) return found;
            }
            return fallback;
        }

        public static bool HasLineOfSight(Pawn caster, IntVec3 targetCell)
        {
            if (caster?.Map == null || !targetCell.IsValid || !targetCell.InBounds(caster.Map))
                return false;
            return GenSight.LineOfSight(caster.Position, targetCell, caster.Map, skipFirstCell: true);
        }

        public static bool IsValidColonistTarget(Pawn caster, Pawn target, float maxRange, bool requireLos = true)
        {
            if (caster == null || target == null || caster.Map == null) return false;
            if (!target.Spawned || target.Dead || target.Downed || target.Map != caster.Map) return false;
            if (caster.Position.DistanceToSquared(target.Position) > maxRange * maxRange) return false;
            if (requireLos && !HasLineOfSight(caster, target.Position)) return false;
            return true;
        }

        public static Pawn FindNearestColonist(Pawn caster, float maxRange, bool requireLos = false)
        {
            var targets = caster?.Map?.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
            if (targets == null || targets.Count == 0) return null;
            float bestDistSq = maxRange * maxRange;
            Pawn best = null;
            var ev = MapComponent_AetherRealmEvents.For(caster.Map);
            for (int i = 0; i < targets.Count; i++)
            {
                Pawn c = targets[i];
                if (c == null || c.Dead || c.Downed || !c.Spawned) continue;
                if (ev != null && ev.IsPawnProtectedBySafeZone(c)) continue;
                float dSq = c.Position.DistanceToSquared(caster.Position);
                if (dSq > bestDistSq) continue;
                if (requireLos && !HasLineOfSight(caster, c.Position)) continue;
                bestDistSq = dSq;
                best = c;
            }
            return best;
        }

        public static Pawn FindFurthestColonistInRange(Pawn caster, float minRange, float maxRange, bool requireLos = true)
        {
            var targets = caster?.Map?.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
            if (targets == null || targets.Count == 0) return null;
            float minSq = minRange * minRange;
            float maxSq = maxRange * maxRange;
            float bestDistSq = -1f;
            Pawn best = null;
            var ev = MapComponent_AetherRealmEvents.For(caster.Map);
            for (int i = 0; i < targets.Count; i++)
            {
                Pawn c = targets[i];
                if (c == null || c.Dead || c.Downed || !c.Spawned) continue;
                if (ev != null && ev.IsPawnProtectedBySafeZone(c)) continue;
                float dSq = c.Position.DistanceToSquared(caster.Position);
                if (dSq < minSq || dSq > maxSq || dSq <= bestDistSq) continue;
                if (requireLos && !HasLineOfSight(caster, c.Position)) continue;
                bestDistSq = dSq;
                best = c;
            }
            return best;
        }

        public static List<Pawn> FindColonistsInRadius(Map map, IntVec3 origin, float radius, Pawn losSource = null)
        {
            var result = new List<Pawn>();
            var targets = map?.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
            if (targets == null || targets.Count == 0) return result;
            float rSq = radius * radius;
            var ev = MapComponent_AetherRealmEvents.For(map);
            for (int i = 0; i < targets.Count; i++)
            {
                Pawn c = targets[i];
                if (c == null || c.Dead || c.Downed || !c.Spawned) continue;
                if (ev != null && ev.IsPawnProtectedBySafeZone(c)) continue;
                if (c.Position.DistanceToSquared(origin) > rSq) continue;
                if (losSource != null && !HasLineOfSight(losSource, c.Position)) continue;
                result.Add(c);
            }
            return result;
        }

        public static void SuppressNeeds(Pawn pawn)
        {
            var list = pawn?.needs?.AllNeeds;
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                Need n = list[i];
                if (n != null && n.MaxLevel > 0f)
                    n.CurLevel = n.MaxLevel;
            }
        }

        public static void ApplyHediff(Pawn target, string defName, float severity)
        {
            if (target == null || target.Dead || severity <= 0f) return;
            HediffDef hd = DefDatabase<HediffDef>.GetNamedSilentFail(defName);
            if (hd != null)
                HealthUtility.AdjustSeverity(target, hd, severity);
        }

        public static void EmitImpurity(Map map, IntVec3 pos, int slot, float amount)
        {
            if (map == null || slot < 0 || amount <= 0f) return;
            var flow = MapComponent_AetherFlow.For(map);
            if (flow?.Solver == null) return;
            int idx = flow.Solver.CellToIndex(pos.x, pos.z);
            if (idx >= 0)
                flow.Solver.AddImpurityImmediate(idx, slot, amount);
        }

        public static void EmitImpurityDisk(Map map, IntVec3 center, int radius, int slot, float centerAmount)
        {
            if (map == null || slot < 0 || centerAmount <= 0f) return;
            var flow = MapComponent_AetherFlow.For(map);
            if (flow?.Solver == null) return;
            int rSq = radius * radius;
            for (int dz = -radius; dz <= radius; dz++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int dSq = dx * dx + dz * dz;
                    if (dSq > rSq) continue;
                    int x = center.x + dx;
                    int z = center.z + dz;
                    if (x < 0 || z < 0 || x >= map.Size.x || z >= map.Size.z) continue;
                    int idx = flow.Solver.CellToIndex(x, z);
                    if (idx < 0) continue;
                    float falloff = 1f - Mathf.Sqrt(dSq) / (radius + 0.5f);
                    flow.Solver.AddImpurityImmediate(idx, slot, centerAmount * falloff);
                }
            }
        }

        public static void HealPawnMinorInjuries(Pawn pawn, float totalBudget)
        {
            if (pawn?.health?.hediffSet == null || totalBudget <= 0f) return;
            var hediffs = pawn.health.hediffSet.hediffs;
            float remaining = totalBudget;
            for (int i = hediffs.Count - 1; i >= 0 && remaining > 0.01f; i--)
            {
                if (hediffs[i] is Hediff_Injury injury && injury.CanHealNaturally())
                {
                    float heal = Mathf.Min(remaining, injury.Severity);
                    injury.Heal(heal);
                    remaining -= heal;
                }
            }
        }

        private static Game lastMutantGame;
        private static readonly Dictionary<int, int> activeMutantSlots = new Dictionary<int, int>(64);

        private static void EnsureMutantGame()
        {
            Game cur = Current.Game;
            if (!ReferenceEquals(cur, lastMutantGame))
            {
                activeMutantSlots.Clear();
                lastMutantGame = cur;
            }
        }

        public static bool HasAnyActiveMutant
        {
            get
            {
                EnsureMutantGame();
                return activeMutantSlots.Count > 0;
            }
        }

        public static void RegisterMutant(Pawn pawn, int fluidSlot)
        {
            if (pawn == null) return;
            EnsureMutantGame();
            activeMutantSlots[pawn.thingIDNumber] = fluidSlot;
        }

        public static void UnregisterMutant(Pawn pawn)
        {
            if (pawn == null) return;
            EnsureMutantGame();
            activeMutantSlots.Remove(pawn.thingIDNumber);
        }

        public static bool TryGetMutantSlot(Pawn pawn, out int fluidSlot)
        {
            fluidSlot = AetherAffinityCounters.SlotPure;
            if (pawn == null) return false;
            EnsureMutantGame();
            return activeMutantSlots.Count > 0 && activeMutantSlots.TryGetValue(pawn.thingIDNumber, out fluidSlot);
        }

        public static bool HasRealmMutantHediff(Pawn pawn)
        {
            if (pawn == null) return false;
            EnsureMutantGame();
            if (activeMutantSlots.Count == 0 || !activeMutantSlots.ContainsKey(pawn.thingIDNumber))
                return false;
            var hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs == null) return false;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is HediffWithComps hwc && hwc.TryGetComp<HediffComp_AetherMutant>() != null)
                    return true;
            }
            activeMutantSlots.Remove(pawn.thingIDNumber);
            return false;
        }

        public static void ThrowTelegraphRing(Map map, Vector3 center, float radius, Color color, int points = 12)
        {
            if (map == null || points <= 0) return;
            for (int i = 0; i < points; i++)
            {
                float angle = (i / (float)points) * Mathf.PI * 2f;
                Vector3 pos = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (pos.ToIntVec3().InBounds(map))
                {
                    FleckMaker.ThrowDustPuffThick(pos, map, 1.05f, color);
                }
            }
            if (center.ToIntVec3().InBounds(map))
            {
                FleckMaker.ThrowLightningGlow(center, map, Mathf.Clamp(radius * 0.45f, 0.8f, 2.6f));
            }
        }

        public static void ThrowBeamTrail(Map map, Vector3 start, Vector3 end, Color color, bool sparks = false)
        {
            if (map == null) return;
            float dist = Vector3.Distance(start, end);
            int steps = Mathf.Clamp(Mathf.RoundToInt(dist * 1.4f), 3, 14);
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                Vector3 p = Vector3.Lerp(start, end, t);
                if (!p.ToIntVec3().InBounds(map)) continue;
                FleckMaker.ThrowDustPuffThick(p, map, 0.72f, color);
                if (sparks && (i % 2 == 0))
                    FleckMaker.ThrowMicroSparks(p, map);
            }
        }

        public static void ThrowCallout(Pawn caster, string translationKey)
        {
            if (caster?.Map == null || !caster.Spawned || translationKey.NullOrEmpty()) return;
            MoteMaker.ThrowText(caster.DrawPos + new Vector3(0f, 0f, 0.6f), caster.Map, translationKey.Translate(), Color.white, 1.9f);
        }

        public static bool IsBoss(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null) return false;
            var hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is HediffWithComps hwc && hwc.TryGetComp<HediffComp_AetherBoss>() != null)
                    return true;
            }
            return false;
        }
    }
}
