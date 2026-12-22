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

            // 1. Guaranteed Colony Atlas progress loot
            if (profile.GuaranteedAtlasDefs != null)
            {
                for (int i = 0; i < profile.GuaranteedAtlasDefs.Length; i++)
                {
                    ThingDef itemDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.GuaranteedAtlasDefs[i]);
                    if (itemDef != null)
                        GenPlace.TryPlaceThing(ThingMaker.MakeThing(itemDef), pos, map, ThingPlaceMode.Near);
                }
            }

            // 2. Bonus valuable resource cache
            if (!profile.BonusResourceDef.NullOrEmpty() && profile.BonusResourceCount > 0)
            {
                ThingDef bonusDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.BonusResourceDef);
                if (bonusDef != null)
                {
                    Thing stack = ThingMaker.MakeThing(bonusDef);
                    stack.stackCount = Mathf.Min(bonusDef.stackLimit, profile.BonusResourceCount);
                    GenPlace.TryPlaceThing(stack, pos, map, ThingPlaceMode.Near);
                }
            }

            // 3. Replayability reward: 45% chance for a thematic RWoM Spell Book!
            if (profile.RareBookDefs != null && profile.RareBookDefs.Length > 0 && Rand.Chance(0.45f))
            {
                string bookName = profile.RareBookDefs.RandomElement();
                ThingDef bookDef = DefDatabase<ThingDef>.GetNamedSilentFail(bookName);
                if (bookDef != null)
                    GenPlace.TryPlaceThing(ThingMaker.MakeThing(bookDef), pos, map, ThingPlaceMode.Near);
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
            return b.NullOrEmpty() ? line : b + "\n" + line;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref realmSlot, "TM_ar_relSlot", -1);
            Scribe_Values.Look(ref Opened, "TM_ar_relOpened", false);
        }
    }
}
