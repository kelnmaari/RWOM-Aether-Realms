using System;
using System.Collections.Generic;
using RimWorld;
using TorannMagic.AetherFlow;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace TorannMagic.AetherRealms
{
    public sealed class GenStep_AetherRealmTerrain : GenStep
    {
        public override int SeedPart => 74190211;

        public override void Generate(Map map, GenStepParams parms)
        {
            int fluidSlot = (PocketMapUtility.currentlyGeneratingPortal as Building_AetherRiftGate)?.CurrentRealmSlot ?? -1;
            AetherRealmProfile profile = AetherRealmProfiles.ForSlot(fluidSlot);

            TerrainDef outerFloor = DefDatabase<TerrainDef>.GetNamedSilentFail(profile.OuterTerrainDef) ?? TerrainDefOf.Soil;
            TerrainDef plazaFloor = DefDatabase<TerrainDef>.GetNamedSilentFail(profile.PlazaTerrainDef) ?? TerrainDefOf.Concrete;
            TerrainDef wallBase = DefDatabase<TerrainDef>.GetNamedSilentFail("Slate_Rough") ?? TerrainDefOf.Gravel;
            ThingDef rockDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.WallRockDef) ?? ThingDefOf.Slate;

            IntVec3 center = map.Center;
            int half = Mathf.Min(map.Size.x, map.Size.z) / 2;
            float basinRadius = half - 10f;

            foreach (IntVec3 c in map.AllCells)
            {
                float dist = c.DistanceTo(center);
                if (dist > basinRadius + Mathf.Sin(c.x * 0.14f) * 4f + Mathf.Cos(c.z * 0.14f) * 4f)
                {
                    map.terrainGrid.SetTerrain(c, wallBase);
                    GenSpawn.Spawn(rockDef, c, map);
                }
                else if (dist <= 11f)
                {
                    map.terrainGrid.SetTerrain(c, plazaFloor);
                }
                else
                {
                    map.terrainGrid.SetTerrain(c, outerFloor);
                }
                map.fogGrid.Unfog(c);
            }

            // Optional lush flora tufts inside the Anima Grace grove
            if (profile.ScatterWildFlora)
            {
                ThingDef grassDef = DefDatabase<ThingDef>.GetNamedSilentFail("Plant_Grass");
                if (grassDef != null)
                {
                    for (int i = 0; i < 160; i++)
                    {
                        IntVec3 c = CellFinder.RandomCell(map);
                        if (c.DistanceTo(center) < 12f || !c.Standable(map) || c.GetFirstBuilding(map) != null || c.GetPlant(map) != null)
                            continue;
                        if (GenSpawn.Spawn(grassDef, c, map) is Plant plant)
                            plant.Growth = Rand.Range(0.45f, 1.0f);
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
            AetherRealmProfile profile = AetherRealmProfiles.ForSlot(gate?.CurrentRealmSlot ?? -1);

            ThingDef magicyteOre = DefDatabase<ThingDef>.GetNamedSilentFail("TM_MineableMagicyte");
            ThingDef crystalDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.PrimaryCrystalDef);
            ThingDef outcropDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_AR_CrystalOutcrop");

            IntVec3 center = map.Center;
            int placed = 0;
            for (int attempt = 0; attempt < 250 && placed < profile.MagicyteClusters; attempt++)
            {
                IntVec3 c = CellFinder.RandomCell(map);
                if (c.DistanceTo(center) < 16f || c.DistanceTo(center) > 40f) continue;
                if (!c.Walkable(map) || c.GetFirstBuilding(map) != null) continue;

                if (magicyteOre != null)
                {
                    int veinSize = Rand.RangeInclusive(4, 7);
                    foreach (IntVec3 cell in GenRadial.RadialCellsAround(c, 2.2f, true))
                    {
                        if (veinSize <= 0) break;
                        if (!cell.InBounds(map) || !cell.Walkable(map) || cell.GetFirstBuilding(map) != null) continue;
                        GenSpawn.Spawn(magicyteOre, cell, map);
                        veinSize--;
                    }
                }
                placed++;
            }

            // Scatter decorative glowing crystal outcrops across the basin (tinted to match Realm!)
            if (outcropDef != null)
            {
                ColorInt realmGlow = new ColorInt(
                    Mathf.RoundToInt(profile.TintColor.r * 255f),
                    Mathf.RoundToInt(profile.TintColor.g * 255f),
                    Mathf.RoundToInt(profile.TintColor.b * 255f),
                    0);
                for (int i = 0; i < 18; i++)
                {
                    IntVec3 c = CellFinder.RandomCell(map);
                    if (c.DistanceTo(center) < 12f || c.DistanceTo(center) > 38f) continue;
                    if (!c.Standable(map) || c.GetFirstBuilding(map) != null) continue;
                    Thing oc = GenSpawn.Spawn(outcropDef, c, map);
                    var gl = oc?.TryGetComp<CompGlower>();
                    if (gl != null) gl.GlowColor = realmGlow;
                }
            }

            // Drop scattered crystal clusters near mined pockets
            if (crystalDef != null)
            {
                int remaining = profile.PrimaryCrystalCount;
                for (int i = 0; i < 80 && remaining > 0; i++)
                {
                    IntVec3 c = CellFinder.RandomCell(map);
                    if (c.DistanceTo(center) < 15f || c.DistanceTo(center) > 36f) continue;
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
            AetherRealmProfile profile = AetherRealmProfiles.ForSlot(gate?.CurrentRealmSlot ?? -1);
            IntVec3 center = map.Center;
            MapGenerator.PlayerStartSpot = center + new IntVec3(0, 0, -4);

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

            // 2. Return Exit Portal at south side of sanctuary plaza (tinted to match Realm!)
            ThingDef exitDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_AR_RiftExit");
            if (exitDef != null)
            {
                IntVec3 exitPos = center + new IntVec3(0, 0, -6);
                var exitThing = ThingMaker.MakeThing(exitDef);
                exitThing.SetFactionDirect(Faction.OfPlayer);
                Thing spawnedExit = GenSpawn.Spawn(exitThing, exitPos, map, Rot4.North, WipeMode.Vanish);
                var exitGl = spawnedExit?.TryGetComp<CompGlower>();
                if (exitGl != null) exitGl.GlowColor = realmGlow;
            }

            // 3. Ring of glowing crystal outcrops framing the sanctuary (tinted to match Realm!)
            ThingDef outcropDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_AR_CrystalOutcrop");
            if (outcropDef != null)
            {
                IntVec3[] pillars =
                {
                    center + new IntVec3(-8, 0, -8),
                    center + new IntVec3(8, 0, -8),
                    center + new IntVec3(-8, 0, 8),
                    center + new IntVec3(8, 0, 8),
                };
                foreach (IntVec3 p in pillars)
                {
                    if (p.InBounds(map))
                    {
                        Thing oc = GenSpawn.Spawn(outcropDef, p, map, Rot4.North, WipeMode.Vanish);
                        var gl = oc?.TryGetComp<CompGlower>();
                    if (gl != null) gl.GlowColor = realmGlow;
                    }
                }
            }

            // 4. Guaranteed Colony Atlas progress loot around sanctuary center
            if (profile.GuaranteedAtlasDefs != null)
            {
                for (int i = 0; i < profile.GuaranteedAtlasDefs.Length; i++)
                {
                    ThingDef itemDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.GuaranteedAtlasDefs[i]);
                    if (itemDef == null) continue;
                    IntVec3 spot = center + new IntVec3((i - (profile.GuaranteedAtlasDefs.Length - 1) * 0.5f) > 0 ? 2 : -2, 0, 2 + (i / 2));
                    GenPlace.TryPlaceThing(ThingMaker.MakeThing(itemDef), spot, map, ThingPlaceMode.Near);
                }
            }

            // 5. Bonus valuable resource cache
            if (!profile.BonusResourceDef.NullOrEmpty() && profile.BonusResourceCount > 0)
            {
                ThingDef bonusDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.BonusResourceDef);
                if (bonusDef != null)
                {
                    Thing stack = ThingMaker.MakeThing(bonusDef);
                    stack.stackCount = Mathf.Min(bonusDef.stackLimit, profile.BonusResourceCount);
                    GenPlace.TryPlaceThing(stack, center + new IntVec3(0, 0, 3), map, ThingPlaceMode.Near);
                }
            }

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

            // 7. Spawn aspect-mutated RimWorld wildlife:
            //    - Sanctuary pack guarding the Atlas cache (immediately aggressive manhunters)
            //    - Vanilla-density roaming mutants across the 100x100 basin (aggro on approach + autocast weak spells)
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

            if (validKinds.Count > 0)
            {
                // 7a. Sanctuary guardians (always aggressive)
                for (int g = 0; g < profile.GuardianCount; g++)
                {
                    PawnKindDef kind = validKinds[g % validKinds.Count];
                    IntVec3 gp = center + new IntVec3((g - profile.GuardianCount / 2) * 3, 0, 12);
                    if (!gp.InBounds(map) || !gp.Walkable(map)) gp = center + new IntVec3(0, 0, 10);
                    Pawn beast = PawnGenerator.GeneratePawn(kind, faction: null);
                    GenSpawn.Spawn(beast, gp, map);
                    if (mutantDef != null)
                        beast.health.AddHediff(mutantDef);
                    beast.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);
                }

                // 7b. Vanilla-density roaming mutated wildlife across the basin (safe 15-cell buffer around exit portal)
                int spawnedRoaming = 0;
                for (int attempt = 0; attempt < 250 && spawnedRoaming < profile.RoamingMutantCount; attempt++)
                {
                    IntVec3 rp = CellFinder.RandomCell(map);
                    if (rp.DistanceTo(center) < 16f || rp.DistanceTo(center) > 40f) continue;
                    if (!rp.Walkable(map) || rp.GetFirstBuilding(map) != null) continue;
                    PawnKindDef kind = validKinds.RandomElement();
                    Pawn beast = PawnGenerator.GeneratePawn(kind, faction: null);
                    GenSpawn.Spawn(beast, rp, map);
                    if (mutantDef != null)
                        beast.health.AddHediff(mutantDef);
                    spawnedRoaming++;
                }

                // 7c. Sanctuary mini-boss: optional Anomaly entity with bespoke aspect mutation,
                //     falling back cleanly to the largest vanilla mutant when Anomaly DLC is absent.
                PawnKindDef bossKind = !profile.MiniBossKind.NullOrEmpty()
                    ? DefDatabase<PawnKindDef>.GetNamedSilentFail(profile.MiniBossKind)
                    : null;
                bool isAnomalyBoss = bossKind != null;
                if (bossKind == null)
                    bossKind = validKinds[validKinds.Count - 1];

                IntVec3 bossSpot = center + new IntVec3(0, 0, 14);
                if (!bossSpot.InBounds(map) || !bossSpot.Walkable(map)) bossSpot = center + new IntVec3(0, 0, 11);

                Faction bossFaction = isAnomalyBoss ? Faction.OfEntities : null;
                Pawn boss = PawnGenerator.GeneratePawn(bossKind, faction: bossFaction);
                GenSpawn.Spawn(boss, bossSpot, map);
                if (mutantDef != null)
                    boss.health.AddHediff(mutantDef);

                HediffDef bossHediffDef = DefDatabase<HediffDef>.GetNamedSilentFail("TM_AR_BossHD");
                if (bossHediffDef != null)
                {
                    var bossHd = boss.health.AddHediff(bossHediffDef) as HediffWithComps;
                    var bossComp = bossHd?.TryGetComp<HediffComp_AetherBoss>();
                    if (bossComp != null) bossComp.realmSlot = profile.FluidSlot;
                }

                if (bossFaction == null || !bossFaction.HostileTo(Faction.OfPlayer))
                {
                    boss.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);
                }
            }
        }
    }
}
