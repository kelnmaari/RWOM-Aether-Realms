using RimWorld;
using TorannMagic.AetherFlow;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    public class CompProperties_AetherRiftFeed : CompProperties
    {
        public float maxBufferUnits = 2500f;
        public float unitsToOpenRift = 2000f;
        // 25% less than the 500u required to synthesize a standard Mana Crystal in TM_AetherCrystallizer.
        public float unitsPerCrystal = 375f;

        public CompProperties_AetherRiftFeed()
        {
            compClass = typeof(CompAetherRiftFeed);
        }
    }

    /// <summary>
    /// Attaches to TM_AR_RiftGate so AetherPipeNetwork automatically discovers and pressurizes the portal.
    /// Also supports loading aspect Mana Crystals (375u each = 25% below 500u crafting cost) and draining the buffer.
    /// The fed fluid slot determines which Aether Realm dimension opens.
    /// </summary>
    public sealed class CompAetherRiftFeed : ThingComp, IAetherPipeConsumer
    {
        private const float SwitchThresholdRatio = 0.10f;

        private float bufferedUnits;
        private int activeFluidSlot = -1; // -1 = Pure, 0..3 = Impurity

        public CompProperties_AetherRiftFeed Props => (CompProperties_AetherRiftFeed)props;
        public float BufferedUnits => bufferedUnits;
        public int ActiveFluidSlot => activeFluidSlot;
        public bool HasOpenCharge => bufferedUnits >= Props.unitsToOpenRift - 0.01f;

        public bool CanAcceptFromPipe =>
            AetherFlowToggleUtility.IsEnabled
            && parent != null
            && parent.Spawned
            && !parent.IsBrokenDown()
            && bufferedUnits < Props.maxBufferUnits - 0.05f;

        public static string GetCrystalDefNameForSlot(int fluidSlot)
        {
            return fluidSlot switch
            {
                TMAetherImpurityRegistry.SlotNecrotic => "TM_ManaCrystal_Necrotic",
                TMAetherImpurityRegistry.SlotWildSurge => "TM_ManaCrystal_Wild",
                TMAetherImpurityRegistry.SlotAnimaGrace => "TM_ManaCrystal_Anima",
                TMAetherImpurityRegistry.SlotVoidHaze => "TM_ManaCrystal_Void",
                _ => "TM_ManaCrystal_Pure"
            };
        }

        public bool CanAcceptFluidSlot(int fluidSlot)
        {
            if (bufferedUnits <= 0.5f || activeFluidSlot == fluidSlot)
                return true;
            return bufferedUnits <= Props.maxBufferUnits * SwitchThresholdRatio;
        }

        public float AcceptFluidFromPipe(int impuritySlot, float offeredPipeUnits)
        {
            if (!CanAcceptFromPipe || offeredPipeUnits <= 0.0001f) return 0f;
            if (!CanAcceptFluidSlot(impuritySlot)) return 0f;
            activeFluidSlot = impuritySlot;
            float space = Mathf.Max(0f, Props.maxBufferUnits - bufferedUnits);
            float take = Mathf.Min(offeredPipeUnits, space);
            bufferedUnits += take;
            return take;
        }

        /// <summary>
        /// Direct crystal charge (375u per crystal = 25% less than TM_AetherCrystallizer's 500u cost).
        /// Does not require an active pipe connection; respects fluid lock unless buffer is empty or <= 35%.
        /// </summary>
        public bool TryLoadCrystalUnits(int fluidSlot, int count, out float addedUnits, out string failReason)
        {
            addedUnits = 0f;
            failReason = string.Empty;
            if (count <= 0)
            {
                failReason = "Invalid crystal count.";
                return false;
            }
            if (!AetherFlowToggleUtility.IsEnabled)
            {
                failReason = "TM_AR_Disabled".TranslateSimple();
                return false;
            }
            if (bufferedUnits > 0.5f && activeFluidSlot != fluidSlot)
            {
                failReason = "TM_AR_CrystalMismatch".Translate(
                    AetherFluidUtility.GetSlotLabel(activeFluidSlot),
                    AetherFluidUtility.GetSlotLabel(fluidSlot));
                return false;
            }
            float space = Mathf.Max(0f, Props.maxBufferUnits - bufferedUnits);
            if (space < 1f)
            {
                failReason = "TM_AR_BufferFull".Translate();
                return false;
            }
            float desired = count * Props.unitsPerCrystal;
            addedUnits = Mathf.Min(desired, space);
            activeFluidSlot = fluidSlot;
            bufferedUnits += addedUnits;
            return true;
        }

        public bool TryConsumeOpenCharge(out int consumedSlot)
        {
            consumedSlot = activeFluidSlot;
            if (bufferedUnits < Props.unitsToOpenRift - 0.01f)
                return false;
            bufferedUnits = Mathf.Max(0f, bufferedUnits - Props.unitsToOpenRift);
            return true;
        }

        public float RefundUnits(int fluidSlot, float amount)
        {
            if (amount <= 0f) return 0f;
            if (bufferedUnits <= 0.5f) activeFluidSlot = fluidSlot;
            float space = Mathf.Max(0f, Props.maxBufferUnits - bufferedUnits);
            float add = Mathf.Min(amount, space);
            bufferedUnits += add;
            return add;
        }

        public float DrainBuffer()
        {
            float drained = bufferedUnits;
            bufferedUnits = 0f;
            activeFluidSlot = -1;
            return drained;
        }

        public void SetChargeForTesting(float units, int fluidSlot = -1)
        {
            bufferedUnits = Mathf.Clamp(units, 0f, Props.maxBufferUnits);
            activeFluidSlot = fluidSlot;
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            base.PostDrawExtraSelectionOverlays();
            if (parent?.Map != null)
                MapComponent_AetherFlow.For(parent.Map)?.DrawPipeConduitHighlights();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref bufferedUnits, "TM_ar_buffer", 0f);
            Scribe_Values.Look(ref activeFluidSlot, "TM_ar_fluidSlot", -1);
        }
    }
}
