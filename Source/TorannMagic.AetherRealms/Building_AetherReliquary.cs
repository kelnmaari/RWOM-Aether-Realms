using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    /// <summary>
    /// Sealed arcane vault placed in each Realm's Northern Sanctuary behind the Realm Boss.
    /// Remains locked until the living Realm Boss is defeated, then shatters open to spill
    /// guaranteed Atlas relics, bonus resources, and a random rare RWoM spell book.
    /// </summary>
    public sealed class Building_AetherReliquary : Building
    {
        public int realmSlot = -1;
        public float powerScale = 1.0f;
        public bool Opened;

        public static int CountLivingBossesOnMap(Map map)
        {
            if (map?.mapPawns == null) return 0;
            HediffDef bossHd = AetherRealmsDefCache.BossHd;
            if (bossHd == null) return 0;
            int count = 0;
            var pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p != null && !p.Dead && p.health?.hediffSet?.HasHediff(bossHd) == true)
                    count++;
            }
            return count;
        }

        public static bool IsBossAliveOnMap(Map map) => CountLivingBossesOnMap(map) > 0;

        public override void TickRare()
        {
            base.TickRare();
            if (!Spawned || Map == null || Opened) return;
            // Fail-safe: if the boss was deleted/vanished without triggering Notify_PawnDied, unseal automatically.
            if (!IsBossAliveOnMap(Map))
            {
                TryUnlockAndSpillLoot();
            }
        }

        public bool TryUnlockAndSpillLoot()
        {
            if (Opened || !Spawned || Map == null) return false;
            Opened = true;

            Map map = Map;
            IntVec3 pos = Position;
            AetherRealmProfile profile = AetherRealmProfiles.ForSlot(realmSlot);
            int depth = MapComponent_AetherRealmEvents.For(map)?.realmDepth ?? 1;
            float rewardMult = AetherRealmScaling.RewardMultiplier(powerScale) * AetherRealmScaling.DepthLootMultiplier(depth);

            // 1. Guaranteed Colony Atlas progress loot (+ extra codex/notes on higher tiers)
            if (profile.GuaranteedAtlasDefs != null)
            {
                for (int i = 0; i < profile.GuaranteedAtlasDefs.Length; i++)
                {
                    ThingDef itemDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.GuaranteedAtlasDefs[i]);
                    if (itemDef != null)
                        GenPlace.TryPlaceThing(ThingMaker.MakeThing(itemDef), pos, map, ThingPlaceMode.Near);
                }
            }
            if (powerScale >= 2.5f)
            {
                ThingDef notes = DefDatabase<ThingDef>.GetNamedSilentFail("TM_DevelopmentNotes");
                if (notes != null) AetherRealmScaling.SpawnStacked(notes, powerScale >= 4.5f ? 2 : 1, pos, map);
            }
            if (powerScale >= 4.5f)
            {
                ThingDef codex = DefDatabase<ThingDef>.GetNamedSilentFail("TM_AetherCodex");
                if (codex != null) AetherRealmScaling.SpawnStacked(codex, 1, pos, map);
            }

            // 2. Primary Aether rewards scaled with colony wealth / tier
            ThingDef crystalDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.PrimaryCrystalDef);
            if (crystalDef != null && profile.PrimaryCrystalCount > 0)
            {
                AetherRealmScaling.SpawnStacked(crystalDef, Mathf.RoundToInt(profile.PrimaryCrystalCount * rewardMult), pos, map);
            }

            ThingDef magicyteDef = DefDatabase<ThingDef>.GetNamedSilentFail("RawMagicyte");
            if (magicyteDef != null)
            {
                AetherRealmScaling.SpawnStacked(magicyteDef, Mathf.RoundToInt(55f * rewardMult), pos, map);
            }

            ThingDef manaweaveDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_Manaweave");
            ThingDef arcalleumDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_Arcalleum");
            if (manaweaveDef != null || arcalleumDef != null)
            {
                if (manaweaveDef != null)
                    AetherRealmScaling.SpawnStacked(manaweaveDef, Mathf.RoundToInt(15f * rewardMult), pos, map);
                if (arcalleumDef != null)
                    AetherRealmScaling.SpawnStacked(arcalleumDef, Mathf.RoundToInt(10f * rewardMult), pos, map);
            }
            else if (!profile.BonusResourceDef.NullOrEmpty() && profile.BonusResourceCount > 0)
            {
                ThingDef bonusDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.BonusResourceDef);
                AetherRealmScaling.SpawnStacked(bonusDef, Mathf.RoundToInt(profile.BonusResourceCount * rewardMult), pos, map);
            }

            // 3. Optional cross-addon Aether drops (zero hard dependencies)
            ThingDef unknownAspect = DefDatabase<ThingDef>.GetNamedSilentFail("TM_MM_UnknownAspect");
            if (unknownAspect != null && powerScale >= 1.5f)
            {
                AetherRealmScaling.SpawnStacked(unknownAspect, powerScale >= 4.0f ? 2 : 1, pos, map);
            }
            ThingDef sealedRelic = DefDatabase<ThingDef>.GetNamedSilentFail("TM_AR_SealedRelic");
            if (sealedRelic != null && (powerScale >= 3.0f || Rand.Chance(0.45f)))
            {
                AetherRealmScaling.SpawnStacked(sealedRelic, 1, pos, map);
            }

            // 4. Thematic RWoM Spell Books (guaranteed at Tier III+ / >= 2.0x; chance for 2nd at >= 4.0x)
            if (profile.RareBookDefs != null && profile.RareBookDefs.Length > 0)
            {
                if (powerScale >= 2.0f || Rand.Chance(0.45f))
                {
                    ThingDef bookDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.RareBookDefs.RandomElement());
                    if (bookDef != null)
                        GenPlace.TryPlaceThing(ThingMaker.MakeThing(bookDef), pos, map, ThingPlaceMode.Near);
                }
                if (powerScale >= 4.0f && Rand.Chance(0.50f))
                {
                    ThingDef bookDef2 = DefDatabase<ThingDef>.GetNamedSilentFail(profile.RareBookDefs.RandomElement());
                    if (bookDef2 != null)
                        GenPlace.TryPlaceThing(ThingMaker.MakeThing(bookDef2), pos, map, ThingPlaceMode.Near);
                }
            }

            AetherShaderVfx.SpawnReliquaryUnlockBurst(map, realmSlot, DrawPos);
            Messages.Message(
                "TM_AR_ReliquaryUnlockedMsg".Translate(profile.LabelKey.TranslateSimple()),
                new TargetInfo(pos, map),
                MessageTypeDefOf.PositiveEvent);

            // Also update the event component so Rift Echo reinforcement can fire after boss kill!
            MapComponent_AetherRealmEvents.For(map)?.OnBossCleared();

            Destroy(DestroyMode.Vanish);
            return true;
        }

        public static void UnlockAllOnMap(Map map)
        {
            if (map == null) return;
            // In Twin-Boss Enhanced Rifts, BOTH bosses must fall before any reliquary unseals!
            if (IsBossAliveOnMap(map)) return;
            ThingDef def = AetherRealmsDefCache.ReliquaryDef;
            if (def == null) return;
            var list = map.listerThings.ThingsOfDef(def).OfType<Building_AetherReliquary>().ToList();
            for (int i = 0; i < list.Count; i++)
                list[i].TryUnlockAndSpillLoot();
        }

        public override string GetInspectString()
        {
            string b = base.GetInspectString();
            string line = Opened
                ? "TM_AR_ReliquaryOpen".TranslateSimple()
                : "TM_AR_ReliquarySealed".TranslateSimple();
            if (powerScale > 1.05f)
                line += "\n" + "TM_AR_ReliquaryTier".Translate(AetherRealmScaling.TierForScale(powerScale), powerScale.ToString("0.0"));
            return b.NullOrEmpty() ? line : b + "\n" + line;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref realmSlot, "TM_ar_relSlot", -1);
            Scribe_Values.Look(ref powerScale, "TM_ar_relPowerScale", 1.0f);
            Scribe_Values.Look(ref Opened, "TM_ar_relOpened", false);
        }
    }
}
