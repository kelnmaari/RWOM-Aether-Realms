using System;
using HarmonyLib;
using RimWorld;
using TorannMagic.AetherFlow;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    /// <summary>
    /// Shared wealth- and settings-based difficulty &amp; Aether reward scaling for Aether Realms.
    /// Calibrated so a $300k-$400k RimWorld colony already faces Tier III (~2.2x-2.5x) threats
    /// and a $5.5M endgame colony faces Tier VI (~7.25x) with anti-one-shot boss mitigation.
    /// </summary>
    public static class AetherRealmScaling
    {
        public static float GetHomeWealth(Map homeMap)
        {
            if (homeMap?.wealthWatcher == null) return 100000f;
            return Mathf.Max(0f, homeMap.wealthWatcher.WealthTotal);
        }

        public static float ComputeWealthScale(float colonyWealth)
        {
            if (colonyWealth <= 100000f) return 1.0f;
            float excessK = (colonyWealth - 100000f) / 100000f;
            return Mathf.Clamp(1.0f + 0.85f * Mathf.Sqrt(excessK), 1.0f, 8.0f);
        }

        public static float ComputeEffectiveScale(float colonyWealth)
        {
            float baseScale = ComputeWealthScale(colonyWealth);
            return Mathf.Clamp(baseScale * AetherRealmsMod.ThreatPointsMultiplier, 0.5f, 12.0f);
        }

        public static int TierForScale(float scale)
        {
            if (scale < 1.4f) return 1;
            if (scale < 2.1f) return 2;
            if (scale < 2.8f) return 3;
            if (scale < 4.0f) return 4;
            if (scale < 5.8f) return 5;
            return 6;
        }

        public static float BossIncomingDamageMultiplier(float scale)
        {
            float s = Mathf.Max(1.0f, scale);
            return 1.0f / (1.0f + 0.38f * (s - 1.0f));
        }

        public static float BossMaxDamagePerHit(Pawn boss, float scale)
        {
            float baseHp = Mathf.Max(100f, (boss?.RaceProps?.baseHealthScale ?? 1.0f) * 180f);
            float pct = Mathf.Lerp(0.18f, 0.08f, Mathf.InverseLerp(1.0f, 6.0f, scale));
            return Mathf.Max(14f, baseHp * pct);
        }

        public static float BossSkillDamageMultiplier(float scale) =>
            Mathf.Clamp(1.0f + Mathf.Max(0f, scale - 1.0f) * 0.35f, 0.65f, 3.8f);

        public static float BossHealMultiplier(float scale) =>
            Mathf.Clamp(scale, 0.75f, 5.0f);

        public static float MutantDamageMultiplier(float scale) =>
            Mathf.Clamp(1.0f + Mathf.Max(0f, scale - 1.0f) * 0.22f, 0.65f, 2.8f);

        public static float RewardMultiplier(float scale) =>
            Mathf.Clamp(1.0f + Mathf.Max(0f, scale - 1.0f) * 0.48f, 0.8f, 4.5f);

        public static float DepthLootMultiplier(int depth)
        {
            if (depth <= 1) return 1.0f;
            if (depth == 2) return 1.5f;
            if (depth == 3) return 2.5f;
            return 4.0f;
        }

        public static float DepthPowerScale(int depth)
        {
            if (depth <= 1) return 1.0f;
            if (depth == 2) return 1.25f;
            if (depth == 3) return 1.55f;
            return 1.95f;
        }

        public static bool DepthForcesTwinBoss(int depth) => depth >= 4;

        public static void SpawnStacked(ThingDef def, int totalCount, IntVec3 pos, Map map)
        {
            if (def == null || totalCount <= 0 || map == null || !pos.IsValid) return;
            int remaining = totalCount;
            int limit = Mathf.Max(1, def.stackLimit);
            while (remaining > 0)
            {
                int batch = Mathf.Min(remaining, limit);
                Thing t = ThingMaker.MakeThing(def);
                t.stackCount = batch;
                GenPlace.TryPlaceThing(t, pos, map, ThingPlaceMode.Near);
                remaining -= batch;
            }
        }

        internal static bool ApplyBossDamageMitigation(Pawn boss, ref DamageInfo dinfo, out int bossRealmSlot)
        {
            bossRealmSlot = AetherAffinityCounters.SlotPure;
            if (boss == null || boss.Dead || dinfo.Amount <= 0f) return false;
            if (dinfo.Amount >= 9999f) return false; // allow dev Kill / admin removal
            if (dinfo.Def == DamageDefOf.ExecutionCut || dinfo.Def == DamageDefOf.SurgicalCut) return false;

            HediffDef bossHdDef = AetherRealmsDefCache.BossHd;
            if (bossHdDef == null) return false;
            HediffWithComps hd = boss.health?.hediffSet?.GetFirstHediffOfDef(bossHdDef) as HediffWithComps;
            if (hd == null) return false;
            HediffComp_AetherBoss comp = hd.TryGetComp<HediffComp_AetherBoss>();
            if (comp == null) return false;

            bossRealmSlot = comp.realmSlot;
            float scale = Mathf.Max(1.0f, comp.powerScale);
            float amount = dinfo.Amount * BossIncomingDamageMultiplier(scale);
            float cap = BossMaxDamagePerHit(boss, scale);
            if (amount > cap) amount = cap;
            dinfo.SetAmount(amount);
            return true;
        }
    }

    internal static class AetherBossDamagePatch
    {
        public static void Apply(Harmony harmony)
        {
            var target = AccessTools.Method(typeof(Pawn), nameof(Pawn.PreApplyDamage));
            var prefix = AccessTools.Method(typeof(AetherBossDamagePatch), nameof(PreApplyDamagePrefix));
            if (target != null && prefix != null)
            {
                harmony.Patch(target, prefix: new HarmonyMethod(prefix));
            }
        }

        private static void PreApplyDamagePrefix(Pawn __instance, ref DamageInfo dinfo)
        {
            bool hasBosses = HediffComp_AetherBoss.ActiveBossCount > 0;
            bool hasMutants = AetherSkillUtility.HasAnyActiveMutant;
            if (!hasBosses && !hasMutants) return;
            if (__instance == null || dinfo.Amount <= 0f || dinfo.Amount >= 9999f) return;
            if (__instance.Faction == Faction.OfPlayer) return;

            bool isRealmTarget = false;
            int targetSlot = AetherAffinityCounters.SlotPure;

            if (hasMutants && AetherSkillUtility.TryGetMutantSlot(__instance, out int mutSlot))
            {
                isRealmTarget = true;
                targetSlot = mutSlot;
            }

            if (hasBosses && AetherRealmScaling.ApplyBossDamageMitigation(__instance, ref dinfo, out int bossSlot))
            {
                isRealmTarget = true;
                targetSlot = bossSlot;
            }

            if (!isRealmTarget) return;
            if (dinfo.Def == DamageDefOf.ExecutionCut || dinfo.Def == DamageDefOf.SurgicalCut) return;

            int attackSlot = AetherAffinityCounters.ResolveAttackSlotFromDamage(dinfo, out bool isPhysicalMight);
            float mult = AetherAffinityCounters.EvaluateDamageMultiplier(attackSlot, targetSlot, isPhysicalMight);
            if (Mathf.Abs(mult - 1.0f) <= 0.01f) return;

            dinfo.SetAmount(dinfo.Amount * mult);

            Map map = __instance.Map;
            if (map != null && __instance.Spawned)
            {
                int now = Find.TickManager?.TicksGame ?? 0;
                int cd = mult > 1.0f
                    ? AetherAffinityCounters.FavorableFeedbackCooldownTicks
                    : AetherAffinityCounters.ResistedFeedbackCooldownTicks;
                if (AetherAffinityCounters.ShouldShowFeedback(__instance.thingIDNumber, now, cd))
                {
                    Color color = mult > 1.0f
                        ? AetherAffinityCounters.ResolveSlotColor(attackSlot)
                        : new Color(0.72f, 0.72f, 0.78f);
                    MoteMaker.ThrowText(__instance.DrawPos, map, $"×{mult:0.00}", color, 1.35f);
                }
            }
        }
    }
}
