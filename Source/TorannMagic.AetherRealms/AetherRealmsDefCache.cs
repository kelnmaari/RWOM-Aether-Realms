using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    /// <summary>
    /// Lazy static cache for hot-path Def lookups and quantized line Materials
    /// so tick loops and DrawAt never allocate or leak MaterialPool entries in Waylith.
    /// </summary>
    internal static class AetherRealmsDefCache
    {
        private static HediffDef bossHd;
        private static HediffDef bossBarrierHd;
        private static bool bossBarrierChecked;
        private static ThingDef reliquaryDef;
        private static ThingDef riftExitDef;
        private static ThingDef riftGateDef;
        private static ThingDef magicyteOreDef;
        private static ThingDef colonyHeartDef;
        private static bool colonyHeartChecked;

        private static readonly Dictionary<int, Material> RingMaterialCache = new Dictionary<int, Material>();

        public static HediffDef BossHd => bossHd ??= DefDatabase<HediffDef>.GetNamedSilentFail("TM_AR_BossHD");

        public static HediffDef BossBarrierHd
        {
            get
            {
                if (!bossBarrierChecked)
                {
                    bossBarrierChecked = true;
                    bossBarrierHd = DefDatabase<HediffDef>.GetNamedSilentFail("TM_AR_BossBarrierHD");
                }
                return bossBarrierHd;
            }
        }
        public static ThingDef ReliquaryDef => reliquaryDef ??= DefDatabase<ThingDef>.GetNamedSilentFail("TM_AR_Reliquary");
        public static ThingDef RiftExitDef => riftExitDef ??= DefDatabase<ThingDef>.GetNamedSilentFail("TM_AR_RiftExit");
        public static ThingDef RiftGateDef => riftGateDef ??= DefDatabase<ThingDef>.GetNamedSilentFail("TM_AR_RiftGate");
        public static ThingDef MagicyteOreDef => magicyteOreDef ??= DefDatabase<ThingDef>.GetNamedSilentFail("TM_MineableMagicyte");

        public static ThingDef ColonyHeartDef
        {
            get
            {
                if (!colonyHeartChecked)
                {
                    colonyHeartChecked = true;
                    colonyHeartDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_ColonyHeart");
                }
                return colonyHeartDef;
            }
        }

        /// <summary>
        /// Returns a cached line Material quantized into a tiny fixed palette (zero per-frame allocations / leaks).
        /// </summary>
        public static Material GetRingMaterial(Color color, float alpha)
        {
            int r = Mathf.Clamp(Mathf.RoundToInt(color.r * 8f), 0, 8);
            int g = Mathf.Clamp(Mathf.RoundToInt(color.g * 8f), 0, 8);
            int b = Mathf.Clamp(Mathf.RoundToInt(color.b * 8f), 0, 8);
            int a = Mathf.Clamp(Mathf.RoundToInt(alpha * 4f), 1, 4);
            int key = (r << 12) | (g << 8) | (b << 4) | a;
            if (!RingMaterialCache.TryGetValue(key, out Material mat) || mat == null)
            {
                mat = MaterialPool.MatFrom(
                    GenDraw.LineTexPath,
                    ShaderDatabase.Transparent,
                    new Color(r / 8f, g / 8f, b / 8f, a / 4f));
                RingMaterialCache[key] = mat;
            }
            return mat;
        }
    }
}
