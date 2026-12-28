using System.Collections.Generic;
using RimWorld;
using TorannMagic.AetherFlow;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    internal static class AetherRealmLayout
    {
        public static float BasinRadius(Map map)
        {
            int half = Mathf.Min(map.Size.x, map.Size.z) / 2;
            return Mathf.Max(36f, half - 14f);
        }

        public static void GetSanctuaryBounds(Map map, bool twinBoss, out int minX, out int maxX, out int minZ, out int maxZ)
        {
            IntVec3 c = map.Center;
            float basin = BasinRadius(map);
            int halfW = twinBoss ? 14 : 11;
            int offsetZ = Mathf.RoundToInt(Mathf.Clamp(basin * 0.44f, 12f, 44f));
            minX = c.x - halfW;
            maxX = c.x + halfW;
            minZ = c.z + offsetZ;
            maxZ = c.z + offsetZ + (twinBoss ? 18 : 15);
        }
    }

    public sealed class GenStep_AetherRealmTerrain : GenStep
    {
        public override int SeedPart => 74190211;

        public override void Generate(Map map, GenStepParams parms)
        {
            var gate = PocketMapUtility.currentlyGeneratingPortal as Building_AetherRiftGate;
            int fluidSlot = gate?.CurrentRealmSlot ?? -1;
            bool twinBoss = gate?.IsTwinBossRift ?? false;
            AetherRealmProfile profile = AetherRealmProfiles.ForSlot(fluidSlot);

            TerrainDef outerFloor = DefDatabase<TerrainDef>.GetNamedSilentFail(profile.OuterTerrainDef) ?? TerrainDefOf.Soil;
            TerrainDef plazaFloor = DefDatabase<TerrainDef>.GetNamedSilentFail(profile.PlazaTerrainDef) ?? TerrainDefOf.Concrete;
            TerrainDef wallBase = DefDatabase<TerrainDef>.GetNamedSilentFail("Slate_Rough") ?? TerrainDefOf.Gravel;
            ThingDef rockDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.WallRockDef) ?? ThingDefOf.Slate;
            TerrainDef waterDef = DefDatabase<TerrainDef>.GetNamedSilentFail("WaterShallow");

            IntVec3 center = map.Center;
            float basinRadius = AetherRealmLayout.BasinRadius(map);
            AetherRealmLayout.GetSanctuaryBounds(map, twinBoss, out int sMinX, out int sMaxX, out int sMinZ, out int sMaxZ);

            foreach (IntVec3 c in map.AllCells)
            {
                float dist = c.DistanceTo(center);
                if (dist > basinRadius + Mathf.Sin(c.x * 0.10f) * 5.5f + Mathf.Cos(c.z * 0.10f) * 5.5f)
                {
                    map.terrainGrid.SetTerrain(c, wallBase);
                    GenSpawn.Spawn(rockDef, c, map);
                }
                else if (dist <= 9.5f)
                {
                    // Compact arrival plaza wrapping the 5-cell Safe Zone around the exit portal
                    map.terrainGrid.SetTerrain(c, plazaFloor);
                }
                else if (Mathf.Abs(c.x - center.x) <= 2 && c.z >= center.z - 7 && c.z <= sMinZ + 4)
                {
                    // Paved causeway leading straight north toward the boss sanctuary
                    map.terrainGrid.SetTerrain(c, plazaFloor);
                }
                else if (c.x >= sMinX && c.x <= sMaxX && c.z >= sMinZ && c.z <= sMaxZ)
                {
                    // Northern Boss Sanctuary paved floor
                    map.terrainGrid.SetTerrain(c, plazaFloor);
                }
                else
                {
                    map.terrainGrid.SetTerrain(c, outerFloor);
                }
                map.fogGrid.Unfog(c);
            }

            // Per-realm environmental pools / terrain details
            if (fluidSlot == -1 && waterDef != null)
            {
                int poolZ = Mathf.RoundToInt((sMinZ - center.z) * 0.42f);
                foreach (IntVec3 poolCenter in new[] { center + new IntVec3(-14, 0, poolZ), center + new IntVec3(14, 0, poolZ) })
                {
                    foreach (IntVec3 pc in GenRadial.RadialCellsAround(poolCenter, 4.5f, useCenter: true))
                    {
                        if (pc.InBounds(map) && pc.GetFirstBuilding(map) == null)
                            map.terrainGrid.SetTerrain(pc, waterDef);
                    }
                }
            }

            // Lush flora scatter inside Anima Grace grove (scaled for 200x200!)
            if (profile.ScatterWildFlora)
            {
                ThingDef grassDef = DefDatabase<ThingDef>.GetNamedSilentFail("Plant_Grass");
                ThingDef treeDef = DefDatabase<ThingDef>.GetNamedSilentFail("Plant_TreeOak")
                                   ?? DefDatabase<ThingDef>.GetNamedSilentFail("Plant_TreePoplar");
                ThingDef bushDef = DefDatabase<ThingDef>.GetNamedSilentFail("Plant_Bush");
                float scale = Mathf.Clamp(basinRadius / 40f, 1f, 2.5f);

                if (grassDef != null)
                {
                    int target = Mathf.RoundToInt(190 * scale);
                    for (int i = 0; i < target; i++)
                    {
                        IntVec3 c = CellFinder.RandomCell(map);
                        if (c.DistanceTo(center) < 12f || !c.Standable(map) || c.GetFirstBuilding(map) != null || c.GetPlant(map) != null)
                            continue;
                        if (GenSpawn.Spawn(grassDef, c, map) is Plant plant)
                            plant.Growth = Rand.Range(0.45f, 1.0f);
                    }
                }
                if (treeDef != null)
                {
                    int targetTrees = Mathf.RoundToInt(26 * scale);
                    int trees = 0;
                    for (int attempt = 0; attempt < targetTrees * 8 && trees < targetTrees; attempt++)
                    {
                        IntVec3 c = CellFinder.RandomCell(map);
                        if (c.DistanceTo(center) < 14f || c.DistanceTo(center) > basinRadius - 4f) continue;
                        if (Mathf.Abs(c.x - center.x) <= 6 && c.z >= center.z - 8 && c.z <= sMaxZ + 2) continue;
                        if (c.x >= sMinX - 2 && c.x <= sMaxX + 2 && c.z >= sMinZ - 2 && c.z <= sMaxZ + 2) continue;
                        if (!c.Standable(map) || c.GetFirstBuilding(map) != null || c.GetPlant(map) != null) continue;
                        if (GenSpawn.Spawn(treeDef, c, map) is Plant tr)
                            tr.Growth = Rand.Range(0.65f, 1.0f);
                        trees++;
                    }
                }
                if (bushDef != null)
                {
                    int targetBushes = Mathf.RoundToInt(20 * scale);
                    int bushes = 0;
                    for (int attempt = 0; attempt < targetBushes * 8 && bushes < targetBushes; attempt++)
                    {
                        IntVec3 c = CellFinder.RandomCell(map);
                        if (c.DistanceTo(center) < 12f || !c.Standable(map) || c.GetFirstBuilding(map) != null || c.GetPlant(map) != null)
                            continue;
                        if (GenSpawn.Spawn(bushDef, c, map) is Plant bu)
                            bu.Growth = Rand.Range(0.55f, 1.0f);
                        bushes++;
                    }
                }
            }
        }
    }

    public sealed class GenStep_AetherRealmResources : GenStep
    {
        public override int SeedPart => 74190223;

        public override void Generate(Map map, GenStepParams parms)
        {
            var gate = PocketMapUtility.currentlyGeneratingPortal as Building_AetherRiftGate;
            bool twinBoss = gate?.IsTwinBossRift ?? false;
            AetherRealmProfile profile = AetherRealmProfiles.ForSlot(gate?.CurrentRealmSlot ?? -1);

            ThingDef magicyteOre = DefDatabase<ThingDef>.GetNamedSilentFail("TM_MineableMagicyte");
            ThingDef crystalDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.PrimaryCrystalDef);
            ThingDef outcropDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_AR_CrystalOutcrop");
            ThingDef wallDef = ThingDefOf.Wall;
            ThingDef stuffDef = profile.WallRockDef switch
            {
                "Marble" => DefDatabase<ThingDef>.GetNamedSilentFail("BlocksMarble") ?? ThingDefOf.BlocksGranite,
                "Granite" => ThingDefOf.BlocksGranite,
                _ => DefDatabase<ThingDef>.GetNamedSilentFail("BlocksSlate") ?? ThingDefOf.BlocksGranite
            };

            IntVec3 center = map.Center;
            float basinRadius = AetherRealmLayout.BasinRadius(map);
            float scale = Mathf.Clamp(basinRadius / 40f, 1f, 2.5f);
            AetherRealmLayout.GetSanctuaryBounds(map, twinBoss, out int sMinX, out int sMaxX, out int sMinZ, out int sMaxZ);

            // Scatter ruined cover walls along the causeway & mid-basin for telegraph dodging!
            if (wallDef != null)
            {
                int midZ = (center.z + sMinZ) / 2;
                IntVec3[] coverAnchors =
                {
                    center + new IntVec3(-6, 0, 8),
                    center + new IntVec3(6, 0, 8),
                    new IntVec3(center.x - 8, 0, midZ),
                    new IntVec3(center.x + 8, 0, midZ),
                    new IntVec3(center.x - 16, 0, midZ + 6),
                    new IntVec3(center.x + 16, 0, midZ + 6),
                    new IntVec3(center.x - 18, 0, center.z - 6),
                    new IntVec3(center.x + 18, 0, center.z - 6),
                    new IntVec3(center.x - 7, 0, sMinZ - 5),
                    new IntVec3(center.x + 7, 0, sMinZ - 5),
                    new IntVec3(center.x - 28, 0, center.z + 18),
                    new IntVec3(center.x + 28, 0, center.z + 18),
                };
                foreach (IntVec3 anchor in coverAnchors)
                {
                    if (!anchor.InBounds(map)) continue;
                    int len = Rand.RangeInclusive(1, 2);
                    for (int k = 0; k < len; k++)
                    {
                        IntVec3 wc = anchor + new IntVec3(k * (anchor.x < center.x ? 1 : -1), 0, 0);
                        if (!wc.InBounds(map) || !wc.Walkable(map) || wc.GetFirstBuilding(map) != null) continue;
                        Thing w = ThingMaker.MakeThing(wallDef, stuffDef);
                        GenSpawn.Spawn(w, wc, map, Rot4.North, WipeMode.Vanish);
                    }
                }
            }

            // Magicyte ore veins scaled across the larger 200x200 basin
            int targetClusters = Mathf.RoundToInt(profile.MagicyteClusters * scale);
            int placed = 0;
            for (int attempt = 0; attempt < targetClusters * 40 && placed < targetClusters; attempt++)
            {
                IntVec3 c = CellFinder.RandomCell(map);
                if (c.DistanceTo(center) < 16f || c.DistanceTo(center) > basinRadius - 5f) continue;
                if (c.x >= sMinX - 3 && c.x <= sMaxX + 3 && c.z >= sMinZ - 3 && c.z <= sMaxZ + 3) continue;
                if (!c.Walkable(map) || c.GetFirstBuilding(map) != null) continue;

                if (magicyteOre != null)
                {
                    int veinSize = Rand.RangeInclusive(4, 8);
                    foreach (IntVec3 cell in GenRadial.RadialCellsAround(c, 2.3f, true))
                    {
                        if (veinSize <= 0) break;
                        if (!cell.InBounds(map) || !cell.Walkable(map) || cell.GetFirstBuilding(map) != null) continue;
                        GenSpawn.Spawn(magicyteOre, cell, map);
                        veinSize--;
                    }
                }
                placed++;
            }

            // Glowing mineable magicyte crystal outcrops (5-cell realm glow; drop Raw Magicyte + 1 aspect crystal!)
            if (outcropDef != null)
            {
                int targetOutcrops = Mathf.RoundToInt(22 * scale);
                int spawnedOc = 0;
                for (int i = 0; i < targetOutcrops * 10 && spawnedOc < targetOutcrops; i++)
                {
                    IntVec3 c = CellFinder.RandomCell(map);
                    if (c.DistanceTo(center) < 12f || c.DistanceTo(center) > basinRadius - 4f) continue;
                    if (!c.Standable(map) || c.GetFirstBuilding(map) != null) continue;
                    Thing oc = GenSpawn.Spawn(outcropDef, c, map);
                    if (oc is Building_AetherCrystalOutcrop aoc)
                        aoc.SetRealmSlot(profile.FluidSlot);
                    spawnedOc++;
                }
            }

            // Scattered loose aspect crystals in the outer basin
            if (crystalDef != null)
            {
                int remaining = Mathf.RoundToInt(profile.PrimaryCrystalCount * scale);
                for (int i = 0; i < remaining * 12 && remaining > 0; i++)
                {
                    IntVec3 c = CellFinder.RandomCell(map);
                    if (c.DistanceTo(center) < 16f || c.DistanceTo(center) > basinRadius - 6f) continue;
                    if (!c.Standable(map) || c.GetFirstItem(map) != null) continue;
                    Thing stack = ThingMaker.MakeThing(crystalDef);
                    stack.stackCount = 1;
                    GenSpawn.Spawn(stack, c, map);
                    remaining--;
                }
            }
        }
    }

    public sealed class GenStep_AetherRealmSanctuary : GenStep
    {
        public override int SeedPart => 74190237;

        public override void Generate(Map map, GenStepParams parms)
        {
            var gate = PocketMapUtility.currentlyGeneratingPortal as Building_AetherRiftGate;
            bool twinBoss = gate?.IsTwinBossRift ?? false;
            AetherRealmProfile profile = AetherRealmProfiles.ForSlot(gate?.CurrentRealmSlot ?? -1);
            IntVec3 center = map.Center;
            float basinRadius = AetherRealmLayout.BasinRadius(map);
            float scale = Mathf.Clamp(basinRadius / 40f, 1f, 2.5f);
            AetherRealmLayout.GetSanctuaryBounds(map, twinBoss, out int sMinX, out int sMaxX, out int sMinZ, out int sMaxZ);

            IntVec3 exitPos = center + new IntVec3(0, 0, -6);
            IntVec3 arrivalSpot = center + new IntVec3(0, 0, -4);
            MapGenerator.PlayerStartSpot = arrivalSpot;

            // 1. Apply permanent Realm-specific sky & lighting tint condition
            GameConditionDef atmosDef = DefDatabase<GameConditionDef>.GetNamedSilentFail("TM_AR_AtmosphereCondition");
            if (atmosDef != null)
            {
                var cond = (GameCondition_AetherRealmAtmosphere)GameConditionMaker.MakeConditionPermanent(atmosDef);
                cond.realmSlot = profile.FluidSlot;
                map.gameConditionManager.RegisterCondition(cond);
            }

            ColorInt realmGlow = new ColorInt(
                Mathf.RoundToInt(profile.TintColor.r * 255f),
                Mathf.RoundToInt(profile.TintColor.g * 255f),
                Mathf.RoundToInt(profile.TintColor.b * 255f),
                0);

            // 2. Return Exit Portal at south side of arrival plaza (locked until ALL bosses die!)
            ThingDef exitDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_AR_RiftExit");
            if (exitDef != null)
            {
                var exitThing = ThingMaker.MakeThing(exitDef);
                exitThing.SetFactionDirect(Faction.OfPlayer);
                Thing spawnedExit = GenSpawn.Spawn(exitThing, exitPos, map, Rot4.North, WipeMode.Vanish);
                var exitGl = spawnedExit?.TryGetComp<CompGlower>();
                if (exitGl != null) exitGl.GlowColor = realmGlow;
            }

            // Initialize safe-zone center right on the exit portal!
            var ev = MapComponent_AetherRealmEvents.For(map);
            if (ev != null)
            {
                ev.safeZoneCenter = exitPos;
                ev.safeZoneActive = true;
                ev.safeZoneRechargeTicks = 0;
            }

            // 3. Glowing crystal outcrops framing arrival plaza & Northern Sanctuary entrance (5-cell glow + mineable!)
            ThingDef outcropDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_AR_CrystalOutcrop");
            if (outcropDef != null)
            {
                IntVec3[] pillars =
                {
                    center + new IntVec3(-6, 0, -6),
                    center + new IntVec3(6, 0, -6),
                    new IntVec3(center.x - 6, 0, sMinZ),
                    new IntVec3(center.x + 6, 0, sMinZ),
                    new IntVec3(sMinX + 2, 0, sMaxZ - 2),
                    new IntVec3(sMaxX - 2, 0, sMaxZ - 2),
                };
                foreach (IntVec3 p in pillars)
                {
                    if (!p.InBounds(map)) continue;
                    Thing oc = GenSpawn.Spawn(outcropDef, p, map, Rot4.North, WipeMode.Vanish);
                    if (oc is Building_AetherCrystalOutcrop aoc)
                        aoc.SetRealmSlot(profile.FluidSlot);
                }
            }

            // 4. Walled Northern Boss Sanctuary (wider for Twin-Boss Enhanced Rifts!)
            ThingDef wallDef = ThingDefOf.Wall;
            ThingDef stuffDef = profile.WallRockDef switch
            {
                "Marble" => DefDatabase<ThingDef>.GetNamedSilentFail("BlocksMarble") ?? ThingDefOf.BlocksGranite,
                "Granite" => ThingDefOf.BlocksGranite,
                _ => DefDatabase<ThingDef>.GetNamedSilentFail("BlocksSlate") ?? ThingDefOf.BlocksGranite
            };
            int midZ = (sMinZ + sMaxZ) / 2;
            if (wallDef != null)
            {
                for (int x = sMinX; x <= sMaxX; x++)
                {
                    SpawnRuinedWall(map, new IntVec3(x, 0, sMaxZ), wallDef, stuffDef);
                    if (Mathf.Abs(x - center.x) > 3 && Mathf.Abs(x - center.x) != 6)
                        SpawnRuinedWall(map, new IntVec3(x, 0, sMinZ), wallDef, stuffDef);
                }
                for (int z = sMinZ; z <= sMaxZ; z++)
                {
                    if (z != midZ)
                    {
                        SpawnRuinedWall(map, new IntVec3(sMinX, 0, z), wallDef, stuffDef);
                        SpawnRuinedWall(map, new IntVec3(sMaxX, 0, z), wallDef, stuffDef);
                    }
                }
                // Tactical cover columns inside the boss arena
                int colX = twinBoss ? 7 : 5;
                foreach (IntVec3 col in new[] {
                    new IntVec3(center.x - colX, 0, sMinZ + 5), new IntVec3(center.x + colX, 0, sMinZ + 5),
                    new IntVec3(center.x - colX, 0, sMaxZ - 4), new IntVec3(center.x + colX, 0, sMaxZ - 4) })
                {
                    SpawnRuinedWall(map, col, wallDef, stuffDef);
                }
            }

            // 5. Boss(es) & Sealed Reliquary(ies) now materialize after clearing 85% of the realm's creatures!
            // (Legacy saves that already have bosses/reliquaries keep their BossActive/Defeated state.)

            // 6. Seed Realm-matched Aether Flow density and dissolved impurity
            MapComponent_AetherFlow flow = MapComponent_AetherFlow.For(map);
            if (flow?.Solver != null)
            {
                int count = flow.Solver.CellCount;
                for (int idx = 0; idx < count; idx++)
                {
                    flow.Solver.SetDensityImmediate(idx, profile.AmbientDensity);
                    if (profile.FluidSlot >= 0 && profile.AmbientImpurityLevel > 0.01f)
                    {
                        flow.Solver.AddImpurityImmediate(idx, profile.FluidSlot, profile.AmbientImpurityLevel);
                    }
                }
            }

            // 7. Spawn aspect-mutated wildlife (needs disabled!). Boss(es) & reliquary(ies) awaken at 85% cleared.
            HediffDef mutantDef = DefDatabase<HediffDef>.GetNamedSilentFail(profile.MutantHediffDef);
            var validKinds = new List<PawnKindDef>();
            if (profile.MutantAnimalKinds != null)
            {
                for (int i = 0; i < profile.MutantAnimalKinds.Length; i++)
                {
                    PawnKindDef kd = DefDatabase<PawnKindDef>.GetNamedSilentFail(profile.MutantAnimalKinds[i]);
                    if (kd != null) validKinds.Add(kd);
                }
            }

            int totalSpawned = 0;
            float homeWealth = AetherRealmScaling.GetHomeWealth(gate?.Map);
            float powerScale = AetherRealmScaling.ComputeEffectiveScale(homeWealth);
            if (validKinds.Count > 0)
            {
                float threatPts = Building_AetherRiftGate.GetVanillaThreatPoints(gate?.Map ?? map);
                float mult = AetherRealmsMod.ThreatPointsMultiplier;
                float extraScale = Mathf.Max(0f, powerScale - 1f);

                // 7a. Sanctuary guardians scaled by real colony wealth + vanilla threat points + full mod slider
                float guardBudget = Mathf.Clamp(threatPts * 0.55f * (1f + 0.25f * extraScale), 140f, 6500f * Mathf.Max(0.5f, mult));
                int minGuardians = profile.GuardianCount + (twinBoss ? 2 : 0);
                int maxGuardians = Mathf.RoundToInt(Mathf.Clamp((twinBoss ? 14 : 12) + extraScale * 1.6f, 4, 24) * Mathf.Clamp(mult, 0.5f, 2.0f));
                var guardPack = Building_AetherRiftGate.BuildScaledMutantPack(profile, guardBudget, minGuardians, maxGuardians, preferLarge: false);
                for (int g = 0; g < guardPack.Count; g++)
                {
                    PawnKindDef kind = guardPack[g];
                    int row = g / 6;
                    int colIdx = g % 6;
                    IntVec3 gp = new IntVec3(center.x + (colIdx - 2) * 3, 0, sMinZ + 3 + row * 2);
                    if (!gp.InBounds(map) || !gp.Walkable(map)) gp = new IntVec3(center.x, 0, sMinZ + 2);
                    Pawn beast = PawnGenerator.GeneratePawn(kind, faction: null);
                    GenSpawn.Spawn(beast, gp, map);
                    if (mutantDef != null)
                        beast.health.AddHediff(mutantDef);
                    AetherSkillUtility.SuppressNeeds(beast);
                    beast.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);
                    totalSpawned++;
                }

                // 7b. Roaming mutated wildlife scaled by real colony wealth + vanilla threat points across the 200x200 basin
                float roamBudget = Mathf.Clamp(threatPts * 1.15f * (1f + 0.20f * extraScale), 280f, 12000f * Mathf.Max(0.5f, mult));
                int minRoam = Mathf.RoundToInt(profile.RoamingMutantCount * scale);
                int maxRoam = Mathf.RoundToInt(Mathf.Clamp(28f + extraScale * 3.5f, 10f, 52f) * Mathf.Clamp(mult, 0.5f, 1.8f));
                var roamPack = Building_AetherRiftGate.BuildScaledMutantPack(profile, roamBudget, minRoam, maxRoam, preferLarge: false);
                int spawnedRoaming = 0;
                for (int attempt = 0; attempt < roamPack.Count * 25 && spawnedRoaming < roamPack.Count; attempt++)
                {
                    IntVec3 rp = CellFinder.RandomCell(map);
                    if (rp.DistanceTo(arrivalSpot) < 22f || rp.DistanceTo(center) > basinRadius - 5f) continue;
                    if (!rp.Walkable(map) || rp.GetFirstBuilding(map) != null) continue;
                    PawnKindDef kind = roamPack[spawnedRoaming];
                    Pawn beast = PawnGenerator.GeneratePawn(kind, faction: null);
                    GenSpawn.Spawn(beast, rp, map);
                    if (mutantDef != null)
                        beast.health.AddHediff(mutantDef);
                    AetherSkillUtility.SuppressNeeds(beast);
                    spawnedRoaming++;
                    totalSpawned++;
                }
            }

            ev?.InitializeBossPhase(profile.FluidSlot, twinBoss, totalSpawned, homeWealth);
        }

        private static void SpawnRuinedWall(Map map, IntVec3 cell, ThingDef wallDef, ThingDef stuffDef)
        {
            if (!cell.InBounds(map) || cell.GetFirstBuilding(map) != null) return;
            Thing w = ThingMaker.MakeThing(wallDef, stuffDef);
            GenSpawn.Spawn(w, cell, map, Rot4.North, WipeMode.Vanish);
        }
    }
}
