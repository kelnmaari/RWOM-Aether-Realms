using System.Collections.Generic;
using RimWorld;
using TorannMagic.AetherFlow;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    public class Building_AetherRiftGate : MapPortal
    {
        public const int DefaultCooldownTicks = 120000; // 2 in-game days

        private CompAetherRiftFeed feedComp;
        private int currentRealmSlot = -1;
        private int cooldownUntilTick;

        public CompAetherRiftFeed Feed => feedComp ??= GetComp<CompAetherRiftFeed>();
        public int CurrentRealmSlot => currentRealmSlot;
        public bool IsOnCooldown => (Find.TickManager?.TicksGame ?? 0) < cooldownUntilTick;
        public int CooldownTicksRemaining => Mathf.Max(0, cooldownUntilTick - (Find.TickManager?.TicksGame ?? 0));

        public AetherRealmProfile ActiveProfile =>
            AetherRealmProfiles.ForSlot(PocketMapExists ? currentRealmSlot : (Feed?.ActiveFluidSlot ?? -1));

        public override string Label
        {
            get
            {
                if (PocketMapExists)
                    return base.Label + " (" + ActiveProfile.LabelKey.TranslateSimple() + ")";
                return base.Label;
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            feedComp = GetComp<CompAetherRiftFeed>();
        }

        public override bool IsEnterable(out string reason)
        {
            if (!AetherFlowToggleUtility.IsEnabled)
            {
                reason = "TM_AR_Disabled".TranslateSimple();
                return false;
            }
            if (!PocketMapExists)
            {
                if (IsOnCooldown)
                {
                    reason = "TM_AR_OnCooldown".Translate((CooldownTicksRemaining / 60000f).ToString("F1"));
                    return false;
                }
                if (Feed == null || !Feed.HasOpenCharge)
                {
                    reason = "TM_AR_NeedCharge".Translate(
                        (Feed?.BufferedUnits ?? 0f).ToString("F1"),
                        (Feed?.Props.unitsToOpenRift ?? 25f).ToString("F0"));
                    return false;
                }
            }
            return base.IsEnterable(out reason);
        }

        public bool TryOpenRealmNow(out Map createdMap, out string failReason)
        {
            createdMap = null;
            failReason = string.Empty;
            if (!AetherFlowToggleUtility.IsEnabled)
            {
                failReason = "TM_AR_Disabled".TranslateSimple();
                return false;
            }
            if (PocketMapExists)
            {
                createdMap = PocketMap;
                return true;
            }
            if (IsOnCooldown)
            {
                failReason = "TM_AR_OnCooldown".Translate((CooldownTicksRemaining / 60000f).ToString("F1"));
                return false;
            }
            if (Feed == null || !Feed.TryConsumeOpenCharge(out int consumedSlot))
            {
                failReason = "TM_AR_NeedCharge".Translate(
                    (Feed?.BufferedUnits ?? 0f).ToString("F1"),
                    (Feed?.Props.unitsToOpenRift ?? 25f).ToString("F0"));
                return false;
            }

            currentRealmSlot = consumedSlot;
            PocketMapUtility.currentlyGeneratingPortal = this;
            try
            {
                pocketMap = GeneratePocketMapInt();
                createdMap = pocketMap;
            }
            finally
            {
                PocketMapUtility.currentlyGeneratingPortal = null;
            }

            if (createdMap != null)
            {
                AetherRealmProfile prof = ActiveProfile;
                Messages.Message(
                    "TM_AR_RiftOpenedMsg".Translate(prof.LabelKey.TranslateSimple()),
                    this,
                    MessageTypeDefOf.PositiveEvent);
            }
            return createdMap != null;
        }

        public bool TryCollapseRealm(out string failReason)
        {
            failReason = string.Empty;
            Map target = PocketMap;
            if (target == null)
            {
                failReason = "TM_AR_NoOpenRift".TranslateSimple();
                return false;
            }

            // Refuse collapse while any player colonist or tame animal remains inside.
            var pawns = target.mapPawns?.FreeColonistsSpawned;
            if (pawns != null && pawns.Count > 0)
            {
                failReason = "TM_AR_ColonistsInside".Translate(pawns.Count);
                return false;
            }
            var playerAnimals = target.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
            if (playerAnimals != null && playerAnimals.Count > 0)
            {
                failReason = "TM_AR_ColonistsInside".Translate(playerAnimals.Count);
                return false;
            }

            PocketMapUtility.DestroyPocketMap(target);
            pocketMap = null;
            exit = null;
            cooldownUntilTick = (Find.TickManager?.TicksGame ?? 0) + DefaultCooldownTicks;
            Messages.Message("TM_AR_RiftCollapsedMsg".TranslateSimple(), this, MessageTypeDefOf.NeutralEvent);
            return true;
        }

        public override Map GetOtherMap()
        {
            if (PocketMap == null)
            {
                TryOpenRealmNow(out _, out _);
            }
            return PocketMap;
        }

        protected override Map GeneratePocketMapInt()
        {
            return PocketMapUtility.GeneratePocketMap(
                new IntVec3(def.portal.pocketMapSize, 1, def.portal.pocketMapSize),
                def.portal.pocketMapGenerator,
                GetExtraGenSteps(),
                Map);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            if (!PocketMapExists)
            {
                var open = new Command_Action
                {
                    defaultLabel = "TM_AR_OpenRiftBtn".TranslateSimple(),
                    defaultDesc = "TM_AR_OpenRiftDesc".Translate(ActiveProfile.LabelKey.TranslateSimple()),
                    icon = def.uiIcon,
                    action = () =>
                    {
                        if (!TryOpenRealmNow(out _, out string reason) && !reason.NullOrEmpty())
                            Messages.Message(reason, this, MessageTypeDefOf.RejectInput, historical: false);
                    }
                };
                if (!IsEnterable(out string disableReason))
                    open.Disable(disableReason);
                yield return open;
            }
            else
            {
                yield return new Command_Action
                {
                    defaultLabel = "TM_AR_CollapseRiftBtn".TranslateSimple(),
                    defaultDesc = "TM_AR_CollapseRiftDesc".TranslateSimple(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel"),
                    action = () =>
                    {
                        if (!TryCollapseRealm(out string reason) && !reason.NullOrEmpty())
                            Messages.Message(reason, this, MessageTypeDefOf.RejectInput, historical: false);
                    }
                };
            }
        }

        public override string GetInspectString()
        {
            string baseStr = base.GetInspectString();
            AetherRealmProfile prof = ActiveProfile;
            string fluidName = AetherFluidUtility.GetSlotLabel(PocketMapExists ? currentRealmSlot : (Feed?.ActiveFluidSlot ?? -1));
            string chargeLine = "TM_AR_Inspect".Translate(
                prof.LabelKey.TranslateSimple(),
                fluidName,
                (Feed?.BufferedUnits ?? 0f).ToString("F1"),
                (Feed?.Props.maxBufferUnits ?? 60f).ToString("F0"),
                (Feed?.Props.unitsToOpenRift ?? 25f).ToString("F0"));
            if (IsOnCooldown && !PocketMapExists)
                chargeLine += "\n" + "TM_AR_OnCooldown".Translate((CooldownTicksRemaining / 60000f).ToString("F1"));
            if (baseStr.NullOrEmpty()) return chargeLine;
            return baseStr + "\n" + chargeLine;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref currentRealmSlot, "TM_ar_currentRealmSlot", -1);
            Scribe_Values.Look(ref cooldownUntilTick, "TM_ar_cooldownUntilTick", 0);
        }
    }

    public class Building_AetherRiftExit : PocketMapExit
    {
        public override string EnterString => "TM_AR_ExitLabel".TranslateSimple();
    }
}
