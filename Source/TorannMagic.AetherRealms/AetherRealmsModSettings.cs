using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    public sealed class AetherRealmsSettings : ModSettings
    {
        public const float DefaultThreatMultiplier = 1.0f;
        public const float MinThreatMultiplier = 0.5f;
        public const float MaxThreatMultiplier = 5.0f;

        public float threatPointsMultiplier = DefaultThreatMultiplier;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref threatPointsMultiplier, "threatPointsMultiplier", DefaultThreatMultiplier);
            threatPointsMultiplier = Mathf.Clamp(threatPointsMultiplier, MinThreatMultiplier, MaxThreatMultiplier);
        }
    }

    public sealed class AetherRealmsMod : Mod
    {
        public static AetherRealmsSettings Settings { get; private set; }

        public static float ThreatPointsMultiplier =>
            Settings != null
                ? Mathf.Clamp(Settings.threatPointsMultiplier, AetherRealmsSettings.MinThreatMultiplier, AetherRealmsSettings.MaxThreatMultiplier)
                : AetherRealmsSettings.DefaultThreatMultiplier;

        public AetherRealmsMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<AetherRealmsSettings>();
        }

        public override string SettingsCategory() => "RWoM: Aether Realms";

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var listing = new Listing_Standard();
            listing.Begin(inRect);

            listing.Label("TM_AR_SettingsThreatMultLabel".Translate(Settings.threatPointsMultiplier.ToString("F2")));
            float raw = listing.Slider(
                Settings.threatPointsMultiplier,
                AetherRealmsSettings.MinThreatMultiplier,
                AetherRealmsSettings.MaxThreatMultiplier);
            Settings.threatPointsMultiplier = Mathf.Round(raw * 4f) / 4f; // clean 0.25x steps

            listing.Gap(6f);
            Text.Font = GameFont.Tiny;
            GUI.color = Color.gray;
            listing.Label("TM_AR_SettingsThreatMultDesc".TranslateSimple());
            GUI.color = Color.white;
            Text.Font = GameFont.Small;

            listing.Gap(12f);
            if (listing.ButtonText("TM_AR_SettingsReset".TranslateSimple()))
            {
                Settings.threatPointsMultiplier = AetherRealmsSettings.DefaultThreatMultiplier;
            }

            listing.End();
        }
    }
}
