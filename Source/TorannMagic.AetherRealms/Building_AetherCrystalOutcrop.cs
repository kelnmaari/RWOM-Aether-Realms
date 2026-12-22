using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    /// <summary>
    /// Luminous magicyte crystal cluster native to Aether Realms.
    /// Automatically tints its sprite and 5-cell glower to match the host Realm's aspect,
    /// and yields Raw Magicyte plus 1 matching aspect Mana Crystal when mined.
    /// </summary>
    public sealed class Building_AetherCrystalOutcrop : Mineable
    {
        public int realmSlot = -1;
        private bool realmSlotSet;

        public override Color DrawColor
        {
            get
            {
                Color c = AetherRealmProfiles.ForSlot(realmSlot).TintColor;
                // Vivid aspect-matched crystal facets matching the 5-cell realm glow.
                return new Color(Mathf.Clamp01(c.r * 1.15f), Mathf.Clamp01(c.g * 1.15f), Mathf.Clamp01(c.b * 1.15f), 1f);
            }
        }

        public void SetRealmSlot(int slot)
        {
            realmSlot = slot;
            realmSlotSet = true;
            ApplyGlow();
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!realmSlotSet)
            {
                var atmos = map?.gameConditionManager?.GetActiveCondition<GameCondition_AetherRealmAtmosphere>();
                if (atmos != null)
                {
                    realmSlot = atmos.realmSlot;
                    realmSlotSet = true;
                }
            }
            ApplyGlow();
        }

        private void ApplyGlow()
        {
            var gl = GetComp<CompGlower>();
            if (gl == null) return;
            Color c = AetherRealmProfiles.ForSlot(realmSlot).TintColor;
            gl.GlowColor = new ColorInt(
                Mathf.RoundToInt(c.r * 255f),
                Mathf.RoundToInt(c.g * 255f),
                Mathf.RoundToInt(c.b * 255f),
                0);
            if (Spawned && Map != null)
                gl.UpdateLit(Map);
        }

        internal static void SpawnBonusAspectCrystal(Map map, IntVec3 pos, int slot)
        {
            if (map == null || !pos.IsValid || !pos.InBounds(map)) return;
            string crystalDefName = CompAetherRiftFeed.GetCrystalDefNameForSlot(slot);
            ThingDef crystalDef = DefDatabase<ThingDef>.GetNamedSilentFail(crystalDefName);
            if (crystalDef != null)
            {
                Thing crystal = ThingMaker.MakeThing(crystalDef);
                crystal.stackCount = 1;
                GenPlace.TryPlaceThing(crystal, pos, map, ThingPlaceMode.Near);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref realmSlot, "TM_ar_ocSlot", -1);
            Scribe_Values.Look(ref realmSlotSet, "TM_ar_ocSet", false);
        }
    }
}
