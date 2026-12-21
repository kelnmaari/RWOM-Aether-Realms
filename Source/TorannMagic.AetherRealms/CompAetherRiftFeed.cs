using RimWorld;
using TorannMagic.AetherFlow;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    public class CompProperties_AetherRiftFeed : CompProperties
    {
        public float maxBufferUnits = 60f;
        public float unitsToOpenRift = 25f;

        public CompProperties_AetherRiftFeed()
        {
            compClass = typeof(CompAetherRiftFeed);
        }
    }

    /// <summary>
    /// Attaches to TM_AR_RiftGate so AetherPipeNetwork automatically discovers and pressurizes the portal.
    /// The fed fluid slot determines which Aether Realm dimension opens.
    /// </summary>
    public sealed class CompAetherRiftFeed : ThingComp, IAetherPipeConsumer
    {
        private const float SwitchThresholdRatio = 0.35f;

        private float bufferedUnits;
        private int activeFluidSlot = -1; // -1 = Pure, 0..3 = Impurity

        public CompProperties_AetherRiftFeed Props => (CompProperties_AetherRiftFeed)props;
        public float BufferedUnits => bufferedUnits;
        public int ActiveFluidSlot => activeFluidSlot;
        public bool HasOpenCharge => bufferedUnits >= Props.unitsToOpenRift;

        public bool CanAcceptFromPipe =>
            AetherFlowToggleUtility.IsEnabled
            && parent != null
            && parent.Spawned
            && !parent.IsBrokenDown()
            && bufferedUnits < Props.maxBufferUnits - 0.05f;

        public float AcceptFluidFromPipe(int impuritySlot, float offeredPipeUnits)
        {
            if (!CanAcceptFromPipe || offeredPipeUnits <= 0.0001f) return 0f;
            if (bufferedUnits > 0.5f && activeFluidSlot != impuritySlot)
            {
                if (bufferedUnits > Props.maxBufferUnits * SwitchThresholdRatio)
                    return 0f;
            }
            activeFluidSlot = impuritySlot;
            float space = Mathf.Max(0f, Props.maxBufferUnits - bufferedUnits);
            float take = Mathf.Min(offeredPipeUnits, space);
            bufferedUnits += take;
            return take;
        }

        public bool TryConsumeOpenCharge(out int consumedSlot)
        {
            consumedSlot = activeFluidSlot;
            if (bufferedUnits < Props.unitsToOpenRift)
                return false;
            bufferedUnits = Mathf.Max(0f, bufferedUnits - Props.unitsToOpenRift);
            return true;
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
