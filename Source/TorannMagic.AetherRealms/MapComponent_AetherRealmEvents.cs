using System.Collections.Generic;
using System.Linq;
using RimWorld;
using TorannMagic.AetherFlow;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    public enum AetherBossPhase
    {
        BossActive = 0,     // default for legacy saves generated before 85% clear threshold
        AwaitingClear = 1,  // clear 85% of realm creatures to awaken boss(es) & reliquary(ies)
        Defeated = 2        // all bosses slain, exit & reliquaries unlocked
    }

    /// <summary>
    /// Lightweight per-realm event, safe-zone, and 85%-clear boss-phase director
    /// (active only inside Aether Realm pocket maps).
    /// </summary>
    public sealed class MapComponent_AetherRealmEvents : MapComponent
    {
        public const float SafeZoneRadius = 5.0f;
        public const int SafeZoneRechargeTicks = 1250; // 30 in-game minutes (0.5h)
        public const float BossClearThreshold = 0.85f; // 85% of initial creatures slain awakens boss(es)

        public int realmSlot = -1;
        public bool dynamicEventTriggered;
        public bool echoWaveTriggered;
        public bool safeZoneActive = true;
        public int safeZoneRechargeTicks;
        public IntVec3 safeZoneCenter = IntVec3.Invalid;
        private bool safeZoneInitialized;

        // 85% clear -> Boss(es) + Sealed Reliquary(ies) materialize in the Northern Sanctuary
        public AetherBossPhase bossPhaseState = AetherBossPhase.BossActive;
        public bool isTwinBossRift;
        public int initialCreatureCount;
        public int requiredKillsForBoss;
        public int currentKilledCount;
        public float colonyWealth = 100000f;
        public float powerScale = 1.0f;
        private bool stragglersAlerted;

        // Press Your Luck: in-place Depth Diving (zero PocketMap regeneration stall)
        public int realmDepth = 1;
        public int bestDepthRecord = 1;
        public int unbankedBonusPoints;
        private int diveSpawnRemaining;
        private int diveSpawnNextTick;
        private const int DiveSpawnStaggerTicks = 55;

        private int enteredTick = -1;
        private int bossClearedTick = -1;
        private int nextAmbientLightningTick;
        private int lastSafeZoneCheckTick = -1;
        private bool cachedIsRealmMap;
        private int isRealmMapCheckedTick = -99999;
        private readonly List<Pawn> remainingPawnsBuf = new List<Pawn>(32);

        public MapComponent_AetherRealmEvents(Map map) : base(map)
        {
        }

        public static MapComponent_AetherRealmEvents For(Map map) =>
            map?.GetComponent<MapComponent_AetherRealmEvents>();

        public bool IsRealmMap
        {
            get
            {
                if (map?.gameConditionManager == null) return false;
                int now = Find.TickManager?.TicksGame ?? 0;
                if (isRealmMapCheckedTick < 0 || now < isRealmMapCheckedTick || now - isRealmMapCheckedTick >= 250)
                {
                    isRealmMapCheckedTick = now;
                    cachedIsRealmMap = map.gameConditionManager.GetActiveCondition<GameCondition_AetherRealmAtmosphere>() != null;
                }
                return cachedIsRealmMap;
            }
        }

        internal void InvalidateRealmMapCache()
        {
            isRealmMapCheckedTick = -99999;
        }

        public bool IsAwaitingBossSpawn => bossPhaseState == AetherBossPhase.AwaitingClear;
        public int RemainingKillsToSpawnBoss => Mathf.Max(0, requiredKillsForBoss - currentKilledCount);
        public bool CanDiveDeeper => bossPhaseState == AetherBossPhase.Defeated && map != null && !Building_AetherReliquary.IsBossAliveOnMap(map);
        public int DiveSpawnRemaining => diveSpawnRemaining;

        public float SafeZoneRechargeProgress =>
            safeZoneActive ? 1f : Mathf.Clamp01(safeZoneRechargeTicks / (float)SafeZoneRechargeTicks);

        public void InitializeBossPhase(int slot, bool twinBoss, int totalInitialCreatures, float homeWealth = 100000f)
        {
            InvalidateRealmMapCache();
            realmSlot = slot;
            isTwinBossRift = twinBoss;
            colonyWealth = Mathf.Max(0f, homeWealth);
            realmDepth = 1;
            bestDepthRecord = Mathf.Max(bestDepthRecord, 1);
            unbankedBonusPoints = 0;
            diveSpawnRemaining = 0;
            diveSpawnNextTick = 0;
            powerScale = AetherRealmScaling.ComputeEffectiveScale(colonyWealth);
            initialCreatureCount = Mathf.Max(1, totalInitialCreatures);
            requiredKillsForBoss = Mathf.Max(1, Mathf.CeilToInt(initialCreatureCount * BossClearThreshold));
            currentKilledCount = 0;
            stragglersAlerted = false;
            bossPhaseState = AetherBossPhase.AwaitingClear;
        }

        public bool DiveToNextDepth(out string failReason)
        {
            failReason = string.Empty;
            if (map == null || !CanDiveDeeper)
            {
                failReason = "TM_AR_BossLocksRift".TranslateSimple();
                return false;
            }

            int nextDepth = realmDepth + 1;
            realmDepth = nextDepth;
            if (realmDepth > bestDepthRecord)
                bestDepthRecord = realmDepth;
            unbankedBonusPoints += (realmDepth - 1);

            powerScale = AetherRealmScaling.ComputeEffectiveScale(colonyWealth) * AetherRealmScaling.DepthPowerScale(realmDepth);
            if (AetherRealmScaling.DepthForcesTwinBoss(realmDepth))
                isTwinBossRift = true;

            int livingNonBoss = CountLivingNonBossMutants();
            int spawnWave = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(8, initialCreatureCount) * 1.05f), 8, 42);
            initialCreatureCount = Mathf.Max(1, livingNonBoss + spawnWave);
            requiredKillsForBoss = Mathf.Max(1, Mathf.CeilToInt(initialCreatureCount * BossClearThreshold));
            currentKilledCount = 0;
            stragglersAlerted = false;
            echoWaveTriggered = false;
            bossClearedTick = -1;
            bossPhaseState = AetherBossPhase.AwaitingClear;

            int now = Find.TickManager?.TicksGame ?? 0;
            diveSpawnRemaining = spawnWave;
            diveSpawnNextTick = now + DiveSpawnStaggerTicks;

            AetherRealmProfile prof = AetherRealmProfiles.ForSlot(realmSlot);
            EnsureSafeZoneCenter();
            AetherShaderVfx.SpawnPortalStabilizingPulse(map, realmSlot, safeZoneCenter.ToVector3Shifted(), Mathf.Clamp(0.8f + realmDepth * 0.25f, 1.0f, 2.0f));
            Find.LetterStack?.ReceiveLetter(
                "TM_AR_DiveStartedLabel".Translate(prof.LabelKey.TranslateSimple(), realmDepth),
                "TM_AR_DiveStartedText".Translate(
                    realmDepth,
                    AetherRealmScaling.DepthLootMultiplier(realmDepth).ToString("0.0"),
                    AetherRealmScaling.DepthPowerScale(realmDepth).ToString("0.00"),
                    unbankedBonusPoints),
                isTwinBossRift ? LetterDefOf.ThreatBig : LetterDefOf.ThreatSmall,
                new TargetInfo(safeZoneCenter, map));
            return true;
        }

        private int CountLivingNonBossMutants()
        {
            if (map == null) return 0;
            HediffDef bossHd = AetherRealmsDefCache.BossHd;
            int count = 0;
            var all = map.mapPawns?.AllPawnsSpawned;
            if (all == null) return 0;
            for (int i = 0; i < all.Count; i++)
            {
                Pawn p = all[i];
                if (p == null || p.Dead || p.Faction == Faction.OfPlayer) continue;
                if (!AetherSkillUtility.HasRealmMutantHediff(p)) continue;
                if (bossHd != null && p.health?.hediffSet?.HasHediff(bossHd) == true) continue;
                count++;
            }
            return count;
        }

        public string BuildProgressSummary(bool includeBestRecord = true)
        {
            float lootMult = AetherRealmScaling.DepthLootMultiplier(realmDepth);
            string line = "TM_AR_DepthInspect".Translate(realmDepth, lootMult.ToString("0.0"), unbankedBonusPoints);
            if (includeBestRecord && bestDepthRecord > 1)
                line += " | " + "TM_AR_BestDepthInspect".Translate(bestDepthRecord);

            if (bossPhaseState == AetherBossPhase.AwaitingClear)
            {
                int pct = requiredKillsForBoss > 0
                    ? Mathf.Clamp(Mathf.RoundToInt(100f * currentKilledCount / requiredKillsForBoss), 0, 100)
                    : 0;
                line += "\n" + "TM_AR_SoCloseKills".Translate(pct, RemainingKillsToSpawnBoss);
            }
            else if (bossPhaseState == AetherBossPhase.BossActive && map != null)
            {
                float lowestHp = GetLowestLivingBossHpPercent();
                if (lowestHp >= 0f && lowestHp <= 0.25f)
                {
                    line += "\n" + "TM_AR_SoCloseBossHp".Translate(Mathf.RoundToInt(lowestHp * 100f));
                }
            }
            return line;
        }

        private float GetLowestLivingBossHpPercent()
        {
            if (map?.mapPawns == null) return -1f;
            HediffDef bossHd = AetherRealmsDefCache.BossHd;
            if (bossHd == null) return -1f;
            float lowest = 2f;
            var pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || p.health?.hediffSet?.HasHediff(bossHd) != true) continue;
                float pct = p.health.summaryHealth?.SummaryHealthPercent ?? 1f;
                if (pct < lowest) lowest = pct;
            }
            return lowest <= 1f ? lowest : -1f;
        }

        public void EnsureSafeZoneCenter()
        {
            if (safeZoneCenter.IsValid && safeZoneCenter.InBounds(map)) return;
            ThingDef exitDef = AetherRealmsDefCache.RiftExitDef;
            Thing exitThing = exitDef != null ? map?.listerThings?.ThingsOfDef(exitDef)?.FirstOrDefault() : null;
            safeZoneCenter = exitThing != null ? exitThing.Position : (map.Center + new IntVec3(0, 0, -6));
        }

        public bool IsInsideSafeZone(IntVec3 cell)
        {
            if (!IsRealmMap) return false;
            EnsureSafeZoneCenter();
            return safeZoneCenter.IsValid && cell.DistanceToSquared(safeZoneCenter) <= SafeZoneRadius * SafeZoneRadius;
        }

        public bool IsPawnProtectedBySafeZone(Pawn p)
        {
            if (!safeZoneActive || p == null || !p.Spawned || p.Dead) return false;
            if (p.Faction != Faction.OfPlayer) return false;
            if (!IsRealmMap) return false;
            return IsInsideSafeZone(p.Position);
        }

        public void OnColonistDamaged(Pawn p)
        {
            if (!IsRealmMap || p == null || p.Faction != Faction.OfPlayer) return;
            if (!safeZoneActive && safeZoneRechargeTicks > 0)
            {
                safeZoneRechargeTicks = 0;
            }
        }

        public void OnBossCleared()
        {
            if (map != null && Building_AetherReliquary.IsBossAliveOnMap(map)) return;
            bossPhaseState = AetherBossPhase.Defeated;
            if (bossClearedTick < 0)
                bossClearedTick = Find.TickManager?.TicksGame ?? 0;
        }

        public void SetSafeZoneStateForTesting(bool active, int rechargeTicks = 0)
        {
            safeZoneInitialized = true;
            safeZoneActive = active;
            safeZoneRechargeTicks = rechargeTicks;
            lastSafeZoneCheckTick = Find.TickManager?.TicksGame ?? 0;
            EnsureSafeZoneCenter();
        }

        public override void MapComponentTick()
        {
            if (map == null) return;
            int now = Find.TickManager?.TicksGame ?? 0;
            // Fast exit on non-check ticks (zero condition scan on every tick of normal colony maps).
            if (now % 15 != 0) return;
            if (!IsRealmMap) return;

            var atmos = map.gameConditionManager?.GetActiveCondition<GameCondition_AetherRealmAtmosphere>();
            if (atmos == null)
            {
                cachedIsRealmMap = false;
                return;
            }

            realmSlot = atmos.realmSlot;

            // 1. Safe Zone check every 15 ticks (cheap: only iterates player colonists inside active pocket map)
            TickSafeZone(now);

            // 1b. In-place Depth Dive staggered creature respawn (1 creature / 55 ticks — zero PocketMap stall)
            if (diveSpawnRemaining > 0 && now >= diveSpawnNextTick)
            {
                StepDiveSpawnQueue(now);
            }

            // 2. Boss clear threshold check every 30 ticks while awaiting boss spawn
            if (bossPhaseState == AetherBossPhase.AwaitingClear && now % 30 == 0)
            {
                TickBossPhase();
            }

            // 3. Ambient lightning & dynamic expedition events every 250 ticks (~4s real-time)
            if (now % 250 != 0) return;

            if (enteredTick < 0 && HasLivingPlayerPawn(map))
            {
                enteredTick = now;
                nextAmbientLightningTick = now + Rand.Range(2200, 4800);
            }
            if (enteredTick < 0) return;

            // Tempest Shard ambiance: distant lightning flashes
            if (realmSlot == TMAetherImpurityRegistry.SlotWildSurge && now >= nextAmbientLightningTick)
            {
                nextAmbientLightningTick = now + Rand.Range(3200, 6200);
                IntVec3 strike = CellFinder.RandomCell(map);
                if (strike.DistanceTo(map.Center) > 16f && strike.Walkable(map))
                {
                    map.weatherManager?.eventHandler?.AddEvent(new WeatherEvent_LightningStrike(map, strike));
                }
            }

            // 1 dynamic mid-expedition event after ~10 in-game hours (25,000 ticks)
            if (!dynamicEventTriggered && now - enteredTick >= 25000)
            {
                dynamicEventTriggered = true;
                TriggerDynamicEvent(AetherRealmProfiles.ForSlot(realmSlot));
            }

            // Post-boss Rift Echo: 1 small flanking wave ~2 hours (5,000 ticks) after slaying ALL bosses if player lingers
            if (!echoWaveTriggered && bossPhaseState == AetherBossPhase.Defeated && bossClearedTick >= 0 && now - bossClearedTick >= 5000
                && !Building_AetherReliquary.IsBossAliveOnMap(map)
                && HasLivingPlayerPawn(map))
            {
                echoWaveTriggered = true;
                TriggerRiftEcho(AetherRealmProfiles.ForSlot(realmSlot));
            }
        }

        public void TickBossPhase()
        {
            if (map == null || bossPhaseState != AetherBossPhase.AwaitingClear) return;

            HediffDef bossHd = AetherRealmsDefCache.BossHd;
            int livingNonBoss = 0;
            remainingPawnsBuf.Clear();
            var all = map.mapPawns?.AllPawnsSpawned;
            if (all != null)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    Pawn p = all[i];
                    if (p == null || p.Dead || p.Faction == Faction.OfPlayer) continue;
                    if (!AetherSkillUtility.HasRealmMutantHediff(p)) continue;
                    if (bossHd != null && p.health?.hediffSet?.HasHediff(bossHd) == true) continue;
                    livingNonBoss++;
                    remainingPawnsBuf.Add(p);
                }
            }

            currentKilledCount = Mathf.Clamp(initialCreatureCount - (livingNonBoss + diveSpawnRemaining), 0, initialCreatureCount);

            // When <= 5 creatures remain (and spawn queue finished), rouse them into ManhunterPermanent so nobody hides in a distant corner.
            if (!stragglersAlerted && diveSpawnRemaining == 0 && livingNonBoss > 0 && livingNonBoss <= 5)
            {
                stragglersAlerted = true;
                for (int i = 0; i < remainingPawnsBuf.Count; i++)
                {
                    Pawn rp = remainingPawnsBuf[i];
                    if (!rp.InAggroMentalState)
                        rp.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);
                }
            }

            if (diveSpawnRemaining == 0 && (currentKilledCount >= requiredKillsForBoss || livingNonBoss == 0))
            {
                SpawnBossPhase(remainingPawnsBuf);
            }
        }

        private void StepDiveSpawnQueue(int now)
        {
            if (diveSpawnRemaining <= 0 || map == null) return;
            diveSpawnNextTick = now + DiveSpawnStaggerTicks;
            diveSpawnRemaining--;

            AetherRealmProfile prof = AetherRealmProfiles.ForSlot(realmSlot);
            if (prof.MutantAnimalKinds == null || prof.MutantAnimalKinds.Length == 0) return;
            PawnKindDef kd = DefDatabase<PawnKindDef>.GetNamedSilentFail(prof.MutantAnimalKinds.RandomElement());
            if (kd == null) return;

            EnsureSafeZoneCenter();
            float basinRadius = AetherRealmLayout.BasinRadius(map);
            IntVec3 spawnSpot = IntVec3.Invalid;
            for (int attempt = 0; attempt < 18; attempt++)
            {
                IntVec3 cand = CellFinder.RandomCell(map);
                if (!cand.InBounds(map) || !cand.Walkable(map) || cand.GetFirstBuilding(map) != null || cand.GetFirstPawn(map) != null)
                    continue;
                if (safeZoneCenter.IsValid && cand.DistanceTo(safeZoneCenter) < 18f) continue;
                if (cand.DistanceTo(map.Center) > basinRadius - 5f) continue;
                spawnSpot = cand;
                break;
            }
            if (!spawnSpot.IsValid) return;

            Pawn beast = PawnGenerator.GeneratePawn(kd, faction: null);
            GenSpawn.Spawn(beast, spawnSpot, map, Rot4.Random, WipeMode.Vanish);
            HediffDef mutDef = DefDatabase<HediffDef>.GetNamedSilentFail(prof.MutantHediffDef);
            if (mutDef != null)
                beast.health.AddHediff(mutDef);
            AetherSkillUtility.SuppressNeeds(beast);
            beast.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);
            AetherShaderVfx.SpawnTeleportArrivalBurst(map, prof.FluidSlot, map.Center.ToVector3Shifted(), beast.DrawPos);
        }

        public void SpawnBossPhase(List<Pawn> remainingStragglers = null)
        {
            if (map == null || bossPhaseState != AetherBossPhase.AwaitingClear) return;
            bossPhaseState = AetherBossPhase.BossActive;

            AetherRealmProfile profile = AetherRealmProfiles.ForSlot(realmSlot);
            IntVec3 center = map.Center;
            AetherRealmLayout.GetSanctuaryBounds(map, isTwinBossRift, out _, out _, out _, out int sMaxZ);

            // 1. Materialize Sealed Aether Reliquary(ies) in the Northern Sanctuary
            ThingDef relDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_AR_Reliquary");
            int relZ = sMaxZ - 3;
            IntVec3[] relSpots = isTwinBossRift
                ? new[] { new IntVec3(center.x - 4, 0, relZ), new IntVec3(center.x + 4, 0, relZ) }
                : new[] { new IntVec3(center.x, 0, relZ) };
            if (relDef != null)
            {
                foreach (IntVec3 rp in relSpots)
                {
                    var rel = ThingMaker.MakeThing(relDef) as Building_AetherReliquary;
                    if (rel != null)
                    {
                        rel.realmSlot = profile.FluidSlot;
                        rel.powerScale = powerScale;
                        GenSpawn.Spawn(rel, rp, map, Rot4.North, WipeMode.Vanish);
                        var rgl = rel.TryGetComp<CompGlower>();
                        if (rgl != null) rgl.GlowColor = new ColorInt(255, 212, 96, 0);
                        AetherShaderVfx.SpawnTeleportArrivalBurst(map, profile.FluidSlot, center.ToVector3Shifted(), rel.DrawPos);
                    }
                }
            }

            // 2. Materialize 1 (or 2 on Twin Rift) Realm Boss(es) guarding the Reliquary(ies)
            var validKinds = new List<PawnKindDef>();
            if (profile.MutantAnimalKinds != null)
            {
                for (int i = 0; i < profile.MutantAnimalKinds.Length; i++)
                {
                    PawnKindDef kd = DefDatabase<PawnKindDef>.GetNamedSilentFail(profile.MutantAnimalKinds[i]);
                    if (kd != null) validKinds.Add(kd);
                }
            }

            PawnKindDef bossKind = !profile.MiniBossKind.NullOrEmpty()
                ? DefDatabase<PawnKindDef>.GetNamedSilentFail(profile.MiniBossKind)
                : null;
            bool isAnomalyBoss = bossKind != null;
            if (bossKind == null && validKinds.Count > 0)
                bossKind = validKinds[validKinds.Count - 1];

            IntVec3 firstBossPos = new IntVec3(center.x, 0, sMaxZ - 7);
            if (bossKind != null)
            {
                int bossZ = sMaxZ - 7;
                IntVec3[] bossSpots = isTwinBossRift
                    ? new[] { new IntVec3(center.x - 4, 0, bossZ), new IntVec3(center.x + 4, 0, bossZ) }
                    : new[] { new IntVec3(center.x, 0, bossZ) };

                HediffDef mutantDef = DefDatabase<HediffDef>.GetNamedSilentFail(profile.MutantHediffDef);
                HediffDef bossHediffDef = DefDatabase<HediffDef>.GetNamedSilentFail("TM_AR_BossHD");
                Faction bossFaction = isAnomalyBoss ? Faction.OfEntities : null;

                foreach (IntVec3 bSpot in bossSpots)
                {
                    IntVec3 spawnCell = bSpot.InBounds(map) && bSpot.Walkable(map) ? bSpot : new IntVec3(center.x, 0, bossZ - 1);
                    Pawn boss = PawnGenerator.GeneratePawn(bossKind, faction: bossFaction);
                    GenSpawn.Spawn(boss, spawnCell, map);
                    if (mutantDef != null)
                        boss.health.AddHediff(mutantDef);
                    if (bossHediffDef != null)
                    {
                        var bossHd = boss.health.AddHediff(bossHediffDef) as HediffWithComps;
                        var bossComp = bossHd?.TryGetComp<HediffComp_AetherBoss>();
                        if (bossComp != null)
                        {
                            bossComp.realmSlot = profile.FluidSlot;
                            bossComp.powerScale = powerScale;
                        }
                    }
                    AetherSkillUtility.SuppressNeeds(boss);
                    if (bossFaction == null || !bossFaction.HostileTo(Faction.OfPlayer))
                    {
                        boss.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);
                    }
                    AetherShaderVfx.SpawnPortalStabilizingPulse(map, profile.FluidSlot, boss.DrawPos, 0.9f);
                    firstBossPos = spawnCell;
                }

                // Spawn scaled sanctuary escorts on Tier III+ ($300k+) so late-game bosses aren't fought alone
                if (powerScale >= 2.0f && validKinds.Count > 0)
                {
                    int escorts = Mathf.Clamp(Mathf.FloorToInt(powerScale), 2, 6);
                    for (int e = 0; e < escorts; e++)
                    {
                        PawnKindDef eKind = validKinds[Mathf.Min(validKinds.Count - 1, Rand.Range(Mathf.Max(0, validKinds.Count - 3), validKinds.Count))];
                        IntVec3 eSpot = firstBossPos + new IntVec3((e % 3 - 1) * 3, 0, -2 - (e / 3) * 2);
                        if (!eSpot.InBounds(map) || !eSpot.Walkable(map) || eSpot.GetFirstPawn(map) != null)
                        {
                            if (!CellFinder.TryFindRandomCellNear(firstBossPos, map, 4, c => c.InBounds(map) && c.Walkable(map) && c.GetFirstPawn(map) == null, out eSpot))
                                continue;
                        }
                        Pawn escort = PawnGenerator.GeneratePawn(eKind, faction: null);
                        GenSpawn.Spawn(escort, eSpot, map);
                        if (mutantDef != null) escort.health.AddHediff(mutantDef);
                        AetherSkillUtility.SuppressNeeds(escort);
                        escort.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);
                    }
                }
            }

            // 3. Ensure any remaining 1-5 stragglers actively converge on the players
            if (remainingStragglers != null)
            {
                for (int i = 0; i < remainingStragglers.Count; i++)
                {
                    Pawn s = remainingStragglers[i];
                    if (s != null && !s.Dead && !s.InAggroMentalState)
                        s.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);
                }
            }

            // 4. Dramatic notification pointing directly to the Northern Sanctuary!
            string label = isTwinBossRift
                ? "TM_AR_BossAwakenTwinLabel".Translate(profile.LabelKey.TranslateSimple())
                : "TM_AR_BossAwakenLabel".Translate(profile.LabelKey.TranslateSimple());
            string text = isTwinBossRift
                ? "TM_AR_BossAwakenTwinText".Translate(profile.LabelKey.TranslateSimple())
                : "TM_AR_BossAwakenText".Translate(profile.LabelKey.TranslateSimple());
            Find.LetterStack?.ReceiveLetter(label, text, LetterDefOf.ThreatSmall, new TargetInfo(firstBossPos, map));
        }

        private static bool HasLivingPlayerPawn(Map targetMap)
        {
            var pawns = targetMap?.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
            if (pawns == null) return false;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p != null && !p.Dead && p.Spawned)
                    return true;
            }
            return false;
        }

        private void TickSafeZone(int now)
        {
            EnsureSafeZoneCenter();
            int delta = lastSafeZoneCheckTick >= 0 ? Mathf.Clamp(now - lastSafeZoneCheckTick, 1, 60) : 15;
            lastSafeZoneCheckTick = now;

            var cols = map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
            if (cols == null || cols.Count == 0)
            {
                if (!safeZoneActive)
                    safeZoneRechargeTicks = 0;
                return;
            }

            if (!safeZoneInitialized)
            {
                safeZoneInitialized = true;
                safeZoneActive = true;
                safeZoneRechargeTicks = 0;
            }

            bool anyLiving = false;
            bool allInside = true;
            for (int i = 0; i < cols.Count; i++)
            {
                Pawn c = cols[i];
                if (c == null || c.Dead || !c.Spawned) continue;
                anyLiving = true;
                if (!IsInsideSafeZone(c.Position))
                {
                    allInside = false;
                    break;
                }
            }
            if (!anyLiving)
            {
                if (!safeZoneActive)
                    safeZoneRechargeTicks = 0;
                return;
            }

            if (safeZoneActive)
            {
                if (!allInside)
                {
                    safeZoneActive = false;
                    safeZoneRechargeTicks = 0;
                    Messages.Message(
                        "TM_AR_SafeZoneLostMsg".TranslateSimple(),
                        new TargetInfo(safeZoneCenter, map),
                        MessageTypeDefOf.CautionInput,
                        historical: false);
                }
                else
                {
                    RepelHostilesFromSafeZone();
                }
            }
            else
            {
                if (allInside)
                {
                    safeZoneRechargeTicks += delta;
                    if (safeZoneRechargeTicks >= SafeZoneRechargeTicks)
                    {
                        safeZoneActive = true;
                        safeZoneRechargeTicks = 0;
                        AetherShaderVfx.SpawnPortalStabilizingPulse(map, realmSlot, safeZoneCenter.ToVector3Shifted(), 0.7f);
                        Messages.Message(
                            "TM_AR_SafeZoneRestoredMsg".TranslateSimple(),
                            new TargetInfo(safeZoneCenter, map),
                            MessageTypeDefOf.PositiveEvent,
                            historical: false);
                    }
                }
                else if (safeZoneRechargeTicks > 0)
                {
                    safeZoneRechargeTicks = 0;
                }
            }
        }

        private void RepelHostilesFromSafeZone()
        {
            var pawns = map.mapPawns?.AllPawnsSpawned;
            if (pawns == null) return;
            float barrierSq = (SafeZoneRadius + 0.6f) * (SafeZoneRadius + 0.6f);
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || p.Faction == Faction.OfPlayer) continue;
                bool hostile = p.InAggroMentalState
                               || (p.Faction?.HostileTo(Faction.OfPlayer) ?? false)
                               || AetherSkillUtility.HasRealmMutantHediff(p);
                if (!hostile) continue;
                if (p.Position.DistanceToSquared(safeZoneCenter) > barrierSq) continue;

                Vector3 dir = (p.Position - safeZoneCenter).ToVector3();
                if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
                dir.Normalize();
                IntVec3 push = safeZoneCenter + new IntVec3(
                    Mathf.RoundToInt(dir.x * (SafeZoneRadius + 2.2f)),
                    0,
                    Mathf.RoundToInt(dir.z * (SafeZoneRadius + 2.2f)));
                push.ClampInsideMap(map);
                if (!push.Walkable(map) || push.GetFirstBuilding(map) != null)
                {
                    if (!CellFinder.TryFindRandomCellNear(push, map, 3,
                            c => c.InBounds(map) && c.Walkable(map) && c.DistanceTo(safeZoneCenter) > SafeZoneRadius + 1.0f && c.GetFirstBuilding(map) == null,
                            out push))
                        continue;
                }
                p.Position = push;
                p.pather?.StopDead();
                p.Notify_Teleported(endCurrentJob: true, resetTweenedPos: true);
                FleckMaker.ThrowDustPuffThick(push.ToVector3Shifted(), map, 0.8f, AetherRealmProfiles.ForSlot(realmSlot).TintColor);
            }
        }

        private void TriggerDynamicEvent(AetherRealmProfile prof)
        {
            if (Rand.Chance(0.5f))
            {
                int maxRad = Mathf.RoundToInt(Mathf.Min(map.Size.x, map.Size.z) * 0.34f);
                ThingDef crystalDef = DefDatabase<ThingDef>.GetNamedSilentFail(prof.PrimaryCrystalDef);
                if (crystalDef != null && CellFinder.TryFindRandomCellNear(map.Center, map, maxRad,
                    c => c.InBounds(map) && c.DistanceTo(map.Center) >= 16f && c.Walkable(map) && c.GetFirstBuilding(map) == null,
                    out IntVec3 spot))
                {
                    Thing st = ThingMaker.MakeThing(crystalDef);
                    float rMult = AetherRealmScaling.RewardMultiplier(powerScale);
                    st.stackCount = Mathf.Min(crystalDef.stackLimit, Mathf.RoundToInt(Rand.RangeInclusive(2, 4) * rMult));
                    GenPlace.TryPlaceThing(st, spot, map, ThingPlaceMode.Near);
                    AetherShaderVfx.SpawnTeleportArrivalBurst(map, prof.FluidSlot, map.Center.ToVector3Shifted(), spot.ToVector3Shifted());
                    Find.LetterStack?.ReceiveLetter(
                        "TM_AR_EvtBloomLabel".TranslateSimple(),
                        "TM_AR_EvtBloomText".Translate(prof.LabelKey.TranslateSimple()),
                        LetterDefOf.PositiveEvent,
                        new TargetInfo(spot, map));
                    return;
                }
            }

            var flow = MapComponent_AetherFlow.For(map);
            if (flow?.Solver != null)
            {
                for (int i = 0; i < flow.Solver.CellCount; i += 2)
                {
                    flow.Solver.AddDensityImmediate(i, 0.25f);
                    if (prof.FluidSlot >= 0)
                        flow.Solver.AddImpurityImmediate(i, prof.FluidSlot, 0.12f);
                }
            }
            Messages.Message(
                "TM_AR_EvtSurgeMsg".Translate(prof.LabelKey.TranslateSimple()),
                MessageTypeDefOf.NeutralEvent);
        }

        private void TriggerRiftEcho(AetherRealmProfile prof)
        {
            if (prof.MutantAnimalKinds == null || prof.MutantAnimalKinds.Length == 0) return;
            HediffDef mutDef = DefDatabase<HediffDef>.GetNamedSilentFail(prof.MutantHediffDef);
            int spawned = 0;
            IntVec3 anchor = IntVec3.Invalid;
            int echoCount = Mathf.Clamp(Mathf.RoundToInt(2f + Mathf.Max(0f, powerScale - 1f) * 0.6f), 2, 6);
            for (int i = 0; i < echoCount; i++)
            {
                if (!Building_AetherRiftGate.TryFindEmergenceCell(map, map.Center + new IntVec3(0, 0, -14), out IntVec3 c))
                    continue;
                PawnKindDef kd = DefDatabase<PawnKindDef>.GetNamedSilentFail(prof.MutantAnimalKinds.RandomElement());
                if (kd == null) continue;
                Pawn beast = PawnGenerator.GeneratePawn(kd, faction: null);
                GenSpawn.Spawn(beast, c, map, Rot4.Random, WipeMode.Vanish);
                if (mutDef != null) beast.health.AddHediff(mutDef);
                AetherSkillUtility.SuppressNeeds(beast);
                beast.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);
                AetherShaderVfx.SpawnTeleportArrivalBurst(map, prof.FluidSlot, map.Center.ToVector3Shifted(), beast.DrawPos);
                anchor = c;
                spawned++;
            }
            if (spawned > 0)
            {
                Messages.Message(
                    "TM_AR_EvtEchoMsg".Translate(prof.LabelKey.TranslateSimple()),
                    anchor.IsValid ? new TargetInfo(anchor, map) : TargetInfo.Invalid,
                    MessageTypeDefOf.ThreatSmall);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref realmSlot, "TM_ar_evSlot", -1);
            Scribe_Values.Look(ref dynamicEventTriggered, "TM_ar_evDyn", false);
            Scribe_Values.Look(ref echoWaveTriggered, "TM_ar_evEcho", false);
            Scribe_Values.Look(ref safeZoneActive, "TM_ar_szActive", true);
            Scribe_Values.Look(ref safeZoneRechargeTicks, "TM_ar_szRech", 0);
            Scribe_Values.Look(ref safeZoneCenter, "TM_ar_szCenter", IntVec3.Invalid);
            Scribe_Values.Look(ref safeZoneInitialized, "TM_ar_szInit", false);
            Scribe_Values.Look(ref bossPhaseState, "TM_ar_bossPhase", AetherBossPhase.BossActive);
            Scribe_Values.Look(ref isTwinBossRift, "TM_ar_evTwin", false);
            Scribe_Values.Look(ref initialCreatureCount, "TM_ar_initCnt", 0);
            Scribe_Values.Look(ref requiredKillsForBoss, "TM_ar_reqKills", 0);
            Scribe_Values.Look(ref currentKilledCount, "TM_ar_curKills", 0);
            Scribe_Values.Look(ref colonyWealth, "TM_ar_colonyWealth", 100000f);
            Scribe_Values.Look(ref powerScale, "TM_ar_powerScale", 1.0f);
            Scribe_Values.Look(ref stragglersAlerted, "TM_ar_stragAlert", false);
            Scribe_Values.Look(ref enteredTick, "TM_ar_evEntered", -1);
            Scribe_Values.Look(ref bossClearedTick, "TM_ar_evBossClr", -1);
            Scribe_Values.Look(ref nextAmbientLightningTick, "TM_ar_evBolt", 0);
            Scribe_Values.Look(ref lastSafeZoneCheckTick, "TM_ar_szLast", -1);
            Scribe_Values.Look(ref realmDepth, "TM_ar_depth", 1);
            Scribe_Values.Look(ref bestDepthRecord, "TM_ar_bestDepth", 1);
            Scribe_Values.Look(ref unbankedBonusPoints, "TM_ar_unbankedPts", 0);
            Scribe_Values.Look(ref diveSpawnRemaining, "TM_ar_diveRem", 0);
            Scribe_Values.Look(ref diveSpawnNextTick, "TM_ar_diveNext", 0);
        }
    }
}
