using System;
using HarmonyLib;
using TorannMagic.AetherFlow;
using Verse;

namespace TorannMagic.AetherRealms
{
    [StaticConstructorOnStartup]
    public static class AetherRealmsStartup
    {
        public static readonly string[] RegisteredDefNames =
        {
            "TM_AR_RiftGate",
            "TM_AR_RiftExit",
            "TM_AR_CrystalOutcrop"
        };

        private static bool initialized;
        private static Harmony harmony;

        static AetherRealmsStartup()
        {
            EnsureInitialized();
        }

        public static void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            for (int i = 0; i < RegisteredDefNames.Length; i++)
            {
                AetherFlowToggleUtility.RegisterExternalAetherDef(RegisteredDefNames[i]);
            }

            try
            {
                harmony = new Harmony("huginn.rwom.aetherrealms");
                MutantVisualRegistry.ApplyPatches(harmony);
                AetherBossDamagePatch.Apply(harmony);
            }
            catch (Exception ex)
            {
                Log.Error("[RWoM Aether Realms] Failed to apply mutation visual patches: " + ex);
            }
        }
    }
}
