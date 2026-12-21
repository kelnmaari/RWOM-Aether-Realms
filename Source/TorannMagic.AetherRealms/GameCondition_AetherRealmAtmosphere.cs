using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    /// <summary>
    /// Permanent pocket-map condition applying distinct sky, ambient lighting, and shadow tint
    /// matching the Aether fluid used to open the Realm.
    /// </summary>
    public sealed class GameCondition_AetherRealmAtmosphere : GameCondition
    {
        public int realmSlot = -1;

        public override float SkyTargetLerpFactor(Map map) => 1f;

        public override SkyTarget? SkyTarget(Map map)
        {
            AetherRealmProfile p = AetherRealmProfiles.ForSlot(realmSlot);
            var colors = new SkyColorSet(p.SkyColor, p.ShadowColor, p.SkyOverlayColor, p.SkySaturation);
            return new SkyTarget(p.SkyGlow, colors, 1f, 1f);
        }

        public override string LabelCap
        {
            get
            {
                AetherRealmProfile p = AetherRealmProfiles.ForSlot(realmSlot);
                return p.LabelKey.TranslateSimple();
            }
        }

        public override string Description
        {
            get
            {
                AetherRealmProfile p = AetherRealmProfiles.ForSlot(realmSlot);
                return p.DescKey.TranslateSimple();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref realmSlot, "TM_ar_skyRealmSlot", -1);
        }
    }
}
