using System.Collections.Generic;
using System.Linq;
using RimWorld;
using TorannMagic.AetherFlow;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    public enum AetherRiftState
    {
        Idle = 0,
        Stabilizing = 1,
        Open = 2,
        Cooldown = 3
    }

    public class Building_AetherRiftGate : MapPortal
    {
        public const int StabilizationDurationTicks = 60000; // 1 in-game day (24h)
        public const int UnenteredExpireTicks = 120000;      // 2 in-game days if nobody enters
        public const int DefaultCooldownTicks = 120000;      // 2 in-game days
        public const float CancelRefundFraction = 0.50f;
        public const float TwinBossChance = 0.05f;           // 5% chance for Enhanced Twin-Boss Rift
        private const int EmergenceStaggerTicks = 55;
        private const int EmergenceTelegraphLeadTicks = 25;

        private CompAetherRiftFeed feedComp;
        private int currentRealmSlot = -1;
        private int cooldownUntilTick;
        private AetherRiftState riftState = AetherRiftState.Idle;
        private int openingStartTick;
        private int openingCompleteTick;
        private int openedAtTick;
        private bool everEntered;
        private float lockedOpeningUnits;
        private bool sentHalfwayNotice;
        private bool sentImminentNotice;
        private bool isTwinBossRift;
        private bool forceTwinBossNext;
        private int bestDepthRecord = 1;

        // Staggered rift breach emergence queue (native creatures teleported beside the gate on open)
        private int emergenceRemaining;
        private int emergenceRealmSlot = -1;
        private int nextEmergenceTelegraphTick;
        private int nextEmergenceSpawnTick;
        private IntVec3 pendingEmergenceCell = IntVec3.Invalid;
        private string pendingEmergenceKind;

        private int lastTintedSlot = -99;

        public CompAetherRiftFeed Feed => feedComp ??= GetComp<CompAetherRiftFeed>();
        public int CurrentRealmSlot => currentRealmSlot;
        public AetherRiftState RiftState => SyncStateFromRuntime();
        public bool IsStabilizing => RiftState == AetherRiftState.Stabilizing;
        public int StabilizationTicksRemaining => IsStabilizing ? Mathf.Max(0, openingCompleteTick - NowTick) : 0;
        public bool IsOnCooldown => NowTick < cooldownUntilTick && !PocketMapExists && riftState != AetherRiftState.Stabilizing;
        public int CooldownTicksRemaining => Mathf.Max(0, cooldownUntilTick - NowTick);
        public int EmergenceRemaining => emergenceRemaining;
        public bool IsTwinBossRift => isTwinBossRift;
        public int BestDepthRecord => bestDepthRecord;
        public override bool AutoDraftOnEnter => true;

        public void SyncDepthStateFromPocketMap(MapComponent_AetherRealmEvents ev)
        {
            if (ev == null) return;
            if (ev.bestDepthRecord > bestDepthRecord)
                bestDepthRecord = ev.bestDepthRecord;
            if (ev.isTwinBossRift && !isTwinBossRift)
                isTwinBossRift = true;
        }

        public bool TryDiveDeeper(out string failReason)
        {
            failReason = string.Empty;
            Map target = PocketMap;
            var ev = MapComponent_AetherRealmEvents.For(target);
            if (target == null || ev == null)
            {
                failReason = "TM_AR_NoOpenRift".TranslateSimple();
                return false;
            }
            if (!ev.DiveToNextDepth(out failReason))
                return false;
            SyncDepthStateFromPocketMap(ev);
            SyncGlowerTint(force: true);
            return true;
        }

        public void ForceTwinBossForTesting(bool twin)
        {
            forceTwinBossNext = twin;
            isTwinBossRift = twin;
        }

        private static int NowTick => Find.TickManager?.TicksGame ?? 0;

        public AetherRealmProfile ActiveProfile =>
            AetherRealmProfiles.ForSlot(
                PocketMapExists || riftState == AetherRiftState.Stabilizing
                    ? currentRealmSlot
                    : (Feed?.ActiveFluidSlot ?? -1));

        public bool IsBossAliveInPocketMap
        {
            get
            {
                Map pm = PocketMap;
                if (pm == null) return false;
                if (Building_AetherReliquary.IsBossAliveOnMap(pm)) return true;
                var ev = MapComponent_AetherRealmEvents.For(pm);
                return ev != null && ev.IsAwaitingBossSpawn;
            }
        }

        public bool IsLockedByLivingBoss => PocketMapExists && IsBossAliveInPocketMap;

        public override string Label
        {
            get
            {
                if (PocketMapExists || riftState == AetherRiftState.Stabilizing)
                {
                    int depth = PocketMapExists ? (MapComponent_AetherRealmEvents.For(PocketMap)?.realmDepth ?? 1) : 1;
                    string depthTag = depth >= 2 ? $" D{depth}" : "";
                    string twinTag = isTwinBossRift ? " — " + "TM_AR_TwinRiftTag".TranslateSimple() : "";
                    return base.Label + " (" + ActiveProfile.LabelKey.TranslateSimple() + depthTag + twinTag + ")";
                }
                return base.Label;
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            feedComp = GetComp<CompAetherRiftFeed>();
            SyncStateFromRuntime();
            SyncGlowerTint(force: true);
        }

        private AetherRiftState SyncStateFromRuntime()
        {
            if (PocketMapExists)
            {
                riftState = AetherRiftState.Open;
                return riftState;
            }
            if (riftState == AetherRiftState.Open && !PocketMapExists)
            {
                riftState = NowTick < cooldownUntilTick ? AetherRiftState.Cooldown : AetherRiftState.Idle;
            }
            if (riftState == AetherRiftState.Cooldown && NowTick >= cooldownUntilTick)
            {
                riftState = AetherRiftState.Idle;
            }
            if (riftState == AetherRiftState.Idle && NowTick < cooldownUntilTick)
            {
                riftState = AetherRiftState.Cooldown;
            }
            return riftState;
        }

        public override void PreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            if (IsLockedByLivingBoss)
            {
                absorbed = true;
                return;
            }
            base.PreApplyDamage(ref dinfo, out absorbed);
        }

        public override bool IsEnterable(out string reason)
        {
            if (!AetherFlowToggleUtility.IsEnabled)
            {
                reason = "TM_AR_Disabled".TranslateSimple();
                return false;
            }
            AetherRiftState st = SyncStateFromRuntime();
            if (st == AetherRiftState.Stabilizing)
            {
                reason = "TM_AR_StabilizingEnterBlocked".Translate((StabilizationTicksRemaining / 2500f).ToString("F1"));
                return false;
            }
            if (!PocketMapExists)
            {
                if (st == AetherRiftState.Cooldown)
                {
                    reason = "TM_AR_OnCooldown".Translate((CooldownTicksRemaining / 60000f).ToString("F1"));
                    return false;
                }
                reason = "TM_AR_MustOpenFirst".Translate(
                    (Feed?.BufferedUnits ?? 0f).ToString("F0"),
                    (Feed?.Props.unitsToOpenRift ?? 2000f).ToString("F0"));
                return false;
            }
            return base.IsEnterable(out reason);
        }

        /// <summary>
        /// Begins the 24-hour (60,000-tick) stabilization countdown, spending 2,000 Aether and locking the fluid slot.
        /// </summary>
        public bool TryBeginStabilization(out string failReason)
        {
            failReason = string.Empty;
            if (!AetherFlowToggleUtility.IsEnabled)
            {
                failReason = "TM_AR_Disabled".TranslateSimple();
                return false;
            }
            if (Map != null && IsOrbitMap(Map))
            {
                failReason = "TM_AR_NoGateInOrbit".TranslateSimple();
                return false;
            }
            if (PocketMapExists)
            {
                failReason = "TM_AR_AlreadyOpen".TranslateSimple();
                return false;
            }
            AetherRiftState st = SyncStateFromRuntime();
            if (st == AetherRiftState.Stabilizing)
            {
                failReason = "TM_AR_AlreadyStabilizing".TranslateSimple();
                return false;
            }
            if (st == AetherRiftState.Cooldown)
            {
                failReason = "TM_AR_OnCooldown".Translate((CooldownTicksRemaining / 60000f).ToString("F1"));
                return false;
            }
            float needed = Feed?.Props.unitsToOpenRift ?? 2000f;
            if (Feed == null || !Feed.TryConsumeOpenCharge(out int consumedSlot))
            {
                failReason = "TM_AR_NeedCharge".Translate(
                    (Feed?.BufferedUnits ?? 0f).ToString("F0"),
                    needed.ToString("F0"));
                return false;
            }

            currentRealmSlot = consumedSlot;
            lockedOpeningUnits = needed;
            openingStartTick = NowTick;
            openingCompleteTick = openingStartTick + StabilizationDurationTicks;
            sentHalfwayNotice = false;
            sentImminentNotice = false;
            isTwinBossRift = forceTwinBossNext || Rand.Chance(TwinBossChance);
            forceTwinBossNext = false;
            riftState = AetherRiftState.Stabilizing;
            SyncGlowerTint(force: true);

            AetherRealmProfile prof = ActiveProfile;
            if (Spawned && Map != null)
            {
                AetherShaderVfx.SpawnPortalStabilizingPulse(Map, currentRealmSlot, DrawPos, isTwinBossRift ? 0.55f : 0.1f);
                string msg = isTwinBossRift
                    ? "TM_AR_StabilizeTwinStartedMsg".Translate(prof.LabelKey.TranslateSimple())
                    : "TM_AR_StabilizeStartedMsg".Translate(prof.LabelKey.TranslateSimple());
                Messages.Message(msg, this, isTwinBossRift ? MessageTypeDefOf.CautionInput : MessageTypeDefOf.NeutralEvent);
            }
            return true;
        }

        /// <summary>
        /// Cancels an active 24h stabilization and refunds 50% (1,000u) back into the portal buffer.
        /// </summary>
        public bool TryCancelStabilization(out float refundedUnits, out string failReason)
        {
            refundedUnits = 0f;
            failReason = string.Empty;
            if (SyncStateFromRuntime() != AetherRiftState.Stabilizing)
            {
                failReason = "TM_AR_NotStabilizing".TranslateSimple();
                return false;
            }

            float refund = lockedOpeningUnits * CancelRefundFraction;
            refundedUnits = Feed != null ? Feed.RefundUnits(currentRealmSlot, refund) : 0f;
            lockedOpeningUnits = 0f;
            openingStartTick = 0;
            openingCompleteTick = 0;
            sentHalfwayNotice = false;
            sentImminentNotice = false;
            isTwinBossRift = false;
            riftState = AetherRiftState.Idle;
            SyncGlowerTint(force: true);

            if (Spawned && Map != null)
            {
                Messages.Message(
                    "TM_AR_StabilizeCancelledMsg".Translate(refundedUnits.ToString("F0")),
                    this,
                    MessageTypeDefOf.NeutralEvent);
            }
            return true;
        }

        /// <summary>
        /// Immediately opens the pocket map (called when the 24h stabilization finishes, or directly by tests).
        /// Queues the native realm breach emergence event around the portal.
        /// </summary>
        public bool TryCompleteOpenAndGenerate(out Map createdMap, out string failReason, bool triggerEmergence = true)
        {
            createdMap = null;
            failReason = string.Empty;
            if (PocketMapExists)
            {
                createdMap = PocketMap;
                return true;
            }

            if (riftState != AetherRiftState.Stabilizing && Feed != null && Feed.BufferedUnits > 0.5f)
                currentRealmSlot = Feed.ActiveFluidSlot;

            if (riftState != AetherRiftState.Stabilizing && !isTwinBossRift)
                isTwinBossRift = forceTwinBossNext || Rand.Chance(TwinBossChance);
            forceTwinBossNext = false;

            openingStartTick = 0;
            openingCompleteTick = 0;
            lockedOpeningUnits = 0f;
            sentHalfwayNotice = false;
            sentImminentNotice = false;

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

            if (createdMap == null)
            {
                riftState = AetherRiftState.Idle;
                failReason = "PocketMap generation returned null.";
                return false;
            }

            riftState = AetherRiftState.Open;
            openedAtTick = NowTick;
            everEntered = false;
            SyncGlowerTint(force: true);

            AetherRealmProfile prof = ActiveProfile;
            if (triggerEmergence && Spawned && Map != null)
            {
                int breachCount = QueueEmergence(prof);
                AetherShaderVfx.SpawnPortalStabilizingPulse(Map, currentRealmSlot, DrawPos, isTwinBossRift ? 1.25f : 1.0f);
                Find.LetterStack?.ReceiveLetter(
                    "TM_AR_BreachLetterLabel".Translate(prof.LabelKey.TranslateSimple()),
                    "TM_AR_BreachLetterText".Translate(prof.LabelKey.TranslateSimple(), breachCount),
                    LetterDefOf.ThreatSmall,
                    this);
            }
            else if (Spawned && Map != null)
            {
                Messages.Message(
                    "TM_AR_RiftOpenedMsg".Translate(prof.LabelKey.TranslateSimple()),
                    this,
                    MessageTypeDefOf.PositiveEvent);
            }
            return true;
        }

        // Backward-compatible wrapper used by existing callers/tests.
        public bool TryOpenRealmNow(out Map createdMap, out string failReason)
        {
            createdMap = null;
            failReason = string.Empty;
            if (!AetherFlowToggleUtility.IsEnabled)
            {
                failReason = "TM_AR_Disabled".TranslateSimple();
                return false;
            }
            if (Map != null && IsOrbitMap(Map))
            {
                failReason = "TM_AR_NoGateInOrbit".TranslateSimple();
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
                    (Feed?.BufferedUnits ?? 0f).ToString("F0"),
                    (Feed?.Props.unitsToOpenRift ?? 2000f).ToString("F0"));
                return false;
            }
            currentRealmSlot = consumedSlot;
            return TryCompleteOpenAndGenerate(out createdMap, out failReason, triggerEmergence: true);
        }

        public static bool IsOrbitMap(Map map)
        {
            if (map == null) return false;
            if (WorldComponent_AetherCurrents.IsOrbitTile(map.Tile)) return true;
            return map.Biome?.inVacuum == true;
        }

        public static float GetVanillaThreatPoints(Map map)
        {
            float pts = map != null ? StorytellerUtility.DefaultThreatPointsNow(map) : 300f;
            float mult = AetherRealmsMod.ThreatPointsMultiplier;
            return Mathf.Max(80f, pts * mult);
        }

        public static List<PawnKindDef> BuildScaledMutantPack(AetherRealmProfile prof, float budget, int minCount, int maxCount, bool preferLarge = false)
        {
            var pool = new List<PawnKindDef>();
            string[] names = (preferLarge && prof.EmergenceLargeKinds != null && prof.EmergenceLargeKinds.Length > 0)
                ? prof.EmergenceLargeKinds
                : prof.MutantAnimalKinds;
            if (names != null)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    var kd = DefDatabase<PawnKindDef>.GetNamedSilentFail(names[i]);
                    if (kd != null) pool.Add(kd);
                }
            }
            if (pool.Count == 0 && prof.MutantAnimalKinds != null)
            {
                for (int i = 0; i < prof.MutantAnimalKinds.Length; i++)
                {
                    var kd = DefDatabase<PawnKindDef>.GetNamedSilentFail(prof.MutantAnimalKinds[i]);
                    if (kd != null) pool.Add(kd);
                }
            }

            var result = new List<PawnKindDef>();
            if (pool.Count == 0) return result;

            float spent = 0f;
            while (result.Count < maxCount && (result.Count < minCount || spent < budget))
            {
                PawnKindDef pick = pool.RandomElement();
                result.Add(pick);
                spent += Mathf.Max(45f, pick.combatPower);
            }
            return result;
        }

        private int emergenceStaggerCurrent = EmergenceStaggerTicks;

        public int QueueEmergence(AetherRealmProfile prof)
        {
            float threatPts = GetVanillaThreatPoints(Map);
            float mult = AetherRealmsMod.ThreatPointsMultiplier;
            float breachBudget = Mathf.Clamp(threatPts * 0.65f, 100f, 3600f * Mathf.Clamp(mult, 1f, 3f));
            int capScale = Mathf.RoundToInt((isTwinBossRift ? 18 : 14) * Mathf.Clamp(mult, 1f, 2.5f));
            int minBreach = Mathf.Clamp(prof.EmergenceCount, 2, 4);
            var pack = BuildScaledMutantPack(prof, breachBudget, minBreach, capScale, preferLarge: true);

            emergenceRealmSlot = prof.FluidSlot;
            emergenceRemaining = Mathf.Max(minBreach, pack.Count);
            emergenceStaggerCurrent = Mathf.Clamp(55 - emergenceRemaining * 2, 18, 45);
            pendingEmergenceCell = IntVec3.Invalid;
            pendingEmergenceKind = null;
            nextEmergenceTelegraphTick = NowTick + 10;
            nextEmergenceSpawnTick = nextEmergenceTelegraphTick + EmergenceTelegraphLeadTicks;
            return emergenceRemaining;
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned || Map == null) return;

            int now = NowTick;

            if (now % 120 == 0)
                SyncGlowerTint(force: false);

            // 1. Active 24-hour stabilization countdown
            if (riftState == AetherRiftState.Stabilizing && !PocketMapExists)
            {
                float progress = Mathf.Clamp01((now - openingStartTick) / (float)StabilizationDurationTicks);
                int rem = openingCompleteTick - now;

                if (!sentHalfwayNotice && rem <= StabilizationDurationTicks / 2)
                {
                    sentHalfwayNotice = true;
                    Messages.Message(
                        "TM_AR_StabilizeHalfMsg".Translate(ActiveProfile.LabelKey.TranslateSimple()),
                        this,
                        MessageTypeDefOf.NeutralEvent);
                }
                if (!sentImminentNotice && rem <= 2500) // ~1 in-game hour left
                {
                    sentImminentNotice = true;
                    Messages.Message(
                        "TM_AR_StabilizeImminentMsg".Translate(ActiveProfile.LabelKey.TranslateSimple()),
                        this,
                        MessageTypeDefOf.CautionInput);
                }
                if (now % 90 == 0)
                {
                    AetherShaderVfx.SpawnPortalStabilizingPulse(Map, currentRealmSlot, DrawPos, progress);
                    FleckMaker.ThrowDustPuffThick(DrawPos, Map, Mathf.Lerp(0.9f, 1.8f, progress), ActiveProfile.TintColor);
                }
                if (now >= openingCompleteTick)
                {
                    TryCompleteOpenAndGenerate(out _, out string err, triggerEmergence: true);
                    if (!err.NullOrEmpty())
                        Log.Error("[RWoM Aether Realms] Failed opening rift after stabilization: " + err);
                }
            }

            // 2. Auto-collapse after 2 in-game days if nobody ever entered (NO refund + spawns another breach wave!)
            if (riftState == AetherRiftState.Open && PocketMapExists && !everEntered)
            {
                if (CountLivingPlayerPawns(PocketMap) > 0)
                {
                    everEntered = true;
                }
                else if (openedAtTick <= 0)
                {
                    openedAtTick = now; // legacy save safeguard
                }
                else if (now >= openedAtTick + UnenteredExpireTicks)
                {
                    ExpireUnenteredRift();
                }
            }

            // 3. Staggered rift breach creature emergence beside the portal
            if (emergenceRemaining > 0)
            {
                StepEmergenceQueue(now);
            }
        }

        public int ExpireUnenteredRift()
        {
            Map target = PocketMap;
            AetherRealmProfile prof = ActiveProfile;
            int breachCount = 0;

            if (target != null)
            {
                PocketMapUtility.DestroyPocketMap(target);
            }
            pocketMap = null;
            exit = null;
            openedAtTick = 0;
            everEntered = false;
            isTwinBossRift = false;
            cooldownUntilTick = NowTick + DefaultCooldownTicks;
            riftState = AetherRiftState.Cooldown;
            SyncGlowerTint(force: true);

            if (Spawned && Map != null)
            {
                breachCount = QueueEmergence(prof);
                AetherShaderVfx.SpawnPortalStabilizingPulse(Map, currentRealmSlot, DrawPos, 1.1f);
                Find.LetterStack?.ReceiveLetter(
                    "TM_AR_ExpiredUnenteredLabel".Translate(prof.LabelKey.TranslateSimple()),
                    "TM_AR_ExpiredUnenteredText".Translate(prof.LabelKey.TranslateSimple(), breachCount),
                    LetterDefOf.ThreatSmall,
                    this);
            }
            return breachCount;
        }

        public void StepEmergenceQueue(int now)
        {
            if (emergenceRemaining <= 0 || !Spawned || Map == null) return;

            AetherRealmProfile prof = AetherRealmProfiles.ForSlot(emergenceRealmSlot);
            if (!pendingEmergenceCell.IsValid && now >= nextEmergenceTelegraphTick)
            {
                if (!TryFindEmergenceCell(Map, Position, out pendingEmergenceCell))
                {
                    emergenceRemaining = 0;
                    return;
                }
                // Guarantee at least one larger native beast on the first wave, NEVER the Realm Boss!
                bool pickLarge = emergenceRemaining == prof.EmergenceCount || Rand.Chance(0.55f);
                string[] pool = (pickLarge && prof.EmergenceLargeKinds != null && prof.EmergenceLargeKinds.Length > 0)
                    ? prof.EmergenceLargeKinds
                    : prof.MutantAnimalKinds;
                pendingEmergenceKind = (pool != null && pool.Length > 0) ? pool.RandomElement() : null;
                AetherShaderVfx.SpawnTeleportTelegraph(Map, emergenceRealmSlot, pendingEmergenceCell.ToVector3Shifted());
                nextEmergenceSpawnTick = now + EmergenceTelegraphLeadTicks;
                return;
            }

            if (pendingEmergenceCell.IsValid && now >= nextEmergenceSpawnTick)
            {
                SpawnEmergenceCreature(Map, prof, pendingEmergenceCell, pendingEmergenceKind);
                pendingEmergenceCell = IntVec3.Invalid;
                pendingEmergenceKind = null;
                emergenceRemaining--;
                if (emergenceRemaining > 0)
                {
                    nextEmergenceTelegraphTick = now + emergenceStaggerCurrent;
                    nextEmergenceSpawnTick = nextEmergenceTelegraphTick + EmergenceTelegraphLeadTicks;
                }
            }
        }

        private void SpawnEmergenceCreature(Map map, AetherRealmProfile prof, IntVec3 cell, string kindName)
        {
            if (kindName.NullOrEmpty()) return;
            PawnKindDef kd = DefDatabase<PawnKindDef>.GetNamedSilentFail(kindName);
            if (kd == null) return;
            // Safety: re-verify cell is still walkable & unobstructed
            if (!cell.InBounds(map) || !cell.Walkable(map) || cell.GetFirstPawn(map) != null)
            {
                if (!TryFindEmergenceCell(map, Position, out cell)) return;
            }

            Pawn beast = PawnGenerator.GeneratePawn(kd, faction: null);
            GenSpawn.Spawn(beast, cell, map, Rot4.Random, WipeMode.Vanish);
            HediffDef mutDef = DefDatabase<HediffDef>.GetNamedSilentFail(prof.MutantHediffDef);
            if (mutDef != null)
            {
                var hd = beast.health.AddHediff(mutDef) as HediffWithComps;
                var mutComp = hd?.TryGetComp<HediffComp_AetherMutant>();
                if (mutComp != null)
                {
                    mutComp.isBreachCreature = true;
                    mutComp.breachGateCell = Position;
                }
            }
            AetherSkillUtility.SuppressNeeds(beast);
            // Keep breach creatures hostile to colonists/turrets while TickBreachAI controls LOS, door-bashing, heart attacks & portal wandering.
            beast.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forceWake: true);

            AetherShaderVfx.SpawnTeleportArrivalBurst(map, prof.FluidSlot, DrawPos, beast.DrawPos);
        }

        private static bool IsHazardousSpawnTerrain(TerrainDef td)
        {
            if (td == null) return false;
            if (td.dangerous || td.burnDamage > 0 || td.heatPerTick > 0f) return true;
            return !td.defName.NullOrEmpty() && td.defName.IndexOf("Lava", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool TryFindEmergenceCell(Map map, IntVec3 origin, out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            if (map == null) return false;
            // Teleport within a 15-cell radius regardless of enclosing walls/rooms (expand further if 15 is fully packed).
            // Never spawn on lava or other hazardous terrain!
            int[] radii = { 15, 22, 30 };
            for (int r = 0; r < radii.Length; r++)
            {
                if (CellFinder.TryFindRandomCellNear(origin, map, radii[r],
                    c => c.InBounds(map)
                         && c.DistanceToSquared(origin) >= 4f
                         && c.Walkable(map)
                         && !IsHazardousSpawnTerrain(c.GetTerrain(map))
                         && c.GetEdifice(map) == null
                         && c.GetFirstPawn(map) == null,
                    out cell))
                {
                    return true;
                }
            }
            return false;
        }

        private static int CountLivingPlayerPawns(Map target)
        {
            var pawns = target?.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
            if (pawns == null) return 0;
            int count = 0;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p != null && !p.Dead && p.Spawned)
                    count++;
            }
            return count;
        }

        private static int CountGolemWorkstations(Map target)
        {
            var buildings = target?.listerThings?.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            if (buildings == null) return 0;
            int count = 0;
            for (int i = 0; i < buildings.Count; i++)
            {
                Thing b = buildings[i];
                if (b == null || !b.Spawned || b.Destroyed) continue;
                if (IsGolemWorkstation(b))
                    count++;
            }
            return count;
        }

        private static bool IsGolemWorkstation(Thing thing)
        {
            System.Type t = thing.GetType();
            while (t != null)
            {
                if (t.FullName == "TorannMagic.Golems.Building_TMGolemBase")
                    return true;
                t = t.BaseType;
            }
            return false;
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

            // Hardcore lock: cannot close while awaiting boss spawn OR while any Realm Boss lives!
            var ev = MapComponent_AetherRealmEvents.For(target);
            if (Building_AetherReliquary.IsBossAliveOnMap(target) || (ev != null && ev.IsAwaitingBossSpawn))
            {
                failReason = "TM_AR_BossLocksRift".TranslateSimple();
                return false;
            }

            // Refuse collapse while any player colonist, tame animal, mech, or active golem remains inside.
            int livingPlayerPawns = CountLivingPlayerPawns(target);
            if (livingPlayerPawns > 0)
            {
                failReason = "TM_AR_ColonistsInside".Translate(livingPlayerPawns);
                return false;
            }

            // Refuse collapse while any dormant golem workstation remains folded inside the realm.
            int golemStations = CountGolemWorkstations(target);
            if (golemStations > 0)
            {
                failReason = "TM_AR_GolemStationInside".Translate(golemStations);
                return false;
            }

            // Automatically extract all remaining ground items & corpses (magicyte, crystals, loot, animal & boss corpses) before destroying the pocket map!
            ExtractAllLootFromPocketMap(target, out _, out _);

            // Bank Press Your Luck bonus payout if player safely cleared & extracted from depth 2+
            if (ev != null)
            {
                if (ev.bestDepthRecord > bestDepthRecord)
                    bestDepthRecord = ev.bestDepthRecord;
                if (ev.bossPhaseState == AetherBossPhase.Defeated && ev.unbankedBonusPoints > 0 && Spawned && Map != null)
                {
                    AetherRealmProfile prof = ActiveProfile;
                    ThingDef crystalDef = DefDatabase<ThingDef>.GetNamedSilentFail(prof.PrimaryCrystalDef);
                    ThingDef magicyteDef = DefDatabase<ThingDef>.GetNamedSilentFail("RawMagicyte");
                    int bonusCrystals = Mathf.Max(2, ev.unbankedBonusPoints * 3);
                    int bonusMagicyte = Mathf.Max(25, ev.unbankedBonusPoints * 30);
                    if (crystalDef != null)
                        AetherRealmScaling.SpawnStacked(crystalDef, bonusCrystals, Position, Map);
                    if (magicyteDef != null)
                        AetherRealmScaling.SpawnStacked(magicyteDef, bonusMagicyte, Position, Map);
                    Messages.Message(
                        "TM_AR_DepthBonusBankedMsg".Translate(ev.realmDepth, bonusCrystals, bonusMagicyte),
                        this,
                        MessageTypeDefOf.PositiveEvent);
                }
            }

            PocketMapUtility.DestroyPocketMap(target);
            pocketMap = null;
            exit = null;
            emergenceRemaining = 0;
            isTwinBossRift = false;
            cooldownUntilTick = NowTick + DefaultCooldownTicks;
            riftState = AetherRiftState.Cooldown;
            SyncGlowerTint(force: true);
            Messages.Message("TM_AR_RiftCollapsedMsg".TranslateSimple(), this, MessageTypeDefOf.NeutralEvent);
            return true;
        }

        /// <summary>
        /// Teleports every spawned ground item and corpse (mined magicyte, aspect crystals,
        /// reliquary loot, animal corpses, boss corpses, dropped gear) out beside this gate on the home map.
        /// Idempotent and safe against missing/full destination cells.
        /// </summary>
        public int ExtractAllLootFromPocketMap(Map sourceMap, out int extractedItemStacks, out int extractedCorpses)
        {
            extractedItemStacks = 0;
            extractedCorpses = 0;
            if (sourceMap == null || !Spawned || Map == null || Map == sourceMap)
                return 0;

            var toMove = new List<Thing>();
            var all = sourceMap.listerThings?.AllThings;
            if (all == null) return 0;
            for (int i = 0; i < all.Count; i++)
            {
                Thing t = all[i];
                if (t == null || !t.Spawned || t.Destroyed) continue;
                if (t is Corpse || t.def.category == ThingCategory.Item)
                    toMove.Add(t);
            }
            if (toMove.Count == 0) return 0;

            Map destMap = Map;
            IntVec3 anchor = Position;
            for (int i = 0; i < toMove.Count; i++)
            {
                Thing t = toMove[i];
                if (t == null || !t.Spawned || t.Destroyed) continue;
                IntVec3 origPos = t.Position;
                bool isCorpse = t is Corpse;
                t.DeSpawn(DestroyMode.Vanish);
                bool placed = GenPlace.TryPlaceThing(t, anchor, destMap, ThingPlaceMode.Near);
                if (!placed)
                {
                    // Fail-safe: never lose an item if the home map somehow has zero free cells.
                    GenSpawn.Spawn(t, origPos, sourceMap, Rot4.North, WipeMode.Vanish);
                    continue;
                }
                if (t.def.HasComp(typeof(CompForbiddable)))
                    t.SetForbidden(false, warnOnFail: false);

                if (isCorpse) extractedCorpses++;
                else extractedItemStacks++;
            }

            int total = extractedItemStacks + extractedCorpses;
            if (total > 0)
            {
                AetherShaderVfx.SpawnPortalStabilizingPulse(destMap, currentRealmSlot, DrawPos, 0.75f);
                Messages.Message(
                    "TM_AR_LootExtractedMsg".Translate(extractedItemStacks, extractedCorpses),
                    this,
                    MessageTypeDefOf.PositiveEvent);
            }
            return total;
        }

        public override Map GetOtherMap()
        {
            // Never bypass the 24h stabilization ritual.
            return PocketMap;
        }

        public override void OnEntered(Pawn pawn)
        {
            base.OnEntered(pawn);
            if (pawn != null && PocketMap != null)
            {
                everEntered = true;
                // Always enter Aether Realms in drafted mode so colonists hold inside the 5-cell safe zone!
                if (pawn.drafter != null && !pawn.drafter.Drafted)
                    pawn.drafter.Drafted = true;

                // Ensure safe zone initializes centered on the exit gate.
                MapComponent_AetherRealmEvents.For(PocketMap)?.EnsureSafeZoneCenter();

                // Unique per-realm atmospheric arrival letter!
                AetherRealmProfile prof = ActiveProfile;
                string body = prof.ArrivalTextKey.Translate(pawn.Named("PAWN"));
                if (isTwinBossRift)
                    body += "\n\n" + "TM_AR_TwinBossWarning".TranslateSimple();
                Find.LetterStack?.ReceiveLetter(
                    prof.LabelKey.TranslateSimple() + (isTwinBossRift ? " (" + "TM_AR_TwinRiftTag".TranslateSimple() + ")" : ""),
                    body,
                    isTwinBossRift ? LetterDefOf.ThreatSmall : LetterDefOf.NeutralEvent,
                    pawn);
            }
        }

        protected override Map GeneratePocketMapInt()
        {
            return PocketMapUtility.GeneratePocketMap(
                new IntVec3(def.portal.pocketMapSize, 1, def.portal.pocketMapSize),
                def.portal.pocketMapGenerator,
                GetExtraGenSteps(),
                Map);
        }

        private void SyncGlowerTint(bool force)
        {
            int slot = (PocketMapExists || riftState == AetherRiftState.Stabilizing)
                ? currentRealmSlot
                : (Feed?.ActiveFluidSlot ?? -1);
            if (!force && slot == lastTintedSlot) return;
            lastTintedSlot = slot;
            CompGlower gl = GetComp<CompGlower>();
            if (gl == null || Map == null) return;
            Color c = AetherRealmProfiles.ForSlot(slot).TintColor;
            gl.GlowColor = new ColorInt(
                Mathf.RoundToInt(c.r * 255f),
                Mathf.RoundToInt(c.g * 255f),
                Mathf.RoundToInt(c.b * 255f),
                0);
            gl.UpdateLit(Map);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            // Subtle aspect ring tint right over the portal vortex when charged/stabilizing/open
            if (PocketMapExists || riftState == AetherRiftState.Stabilizing || (Feed?.BufferedUnits ?? 0f) > 50f)
            {
                int depth = PocketMapExists ? (MapComponent_AetherRealmEvents.For(PocketMap)?.realmDepth ?? 1) : 1;
                Color baseCol = isTwinBossRift ? new Color(1.0f, 0.78f, 0.28f, 1f) : ActiveProfile.TintColor;
                Color c = depth >= 4
                    ? Color.Lerp(baseCol, new Color(1.0f, 0.24f, 0.36f, 1f), 0.50f)
                    : (depth >= 2 ? Color.Lerp(baseCol, new Color(1.0f, 0.84f, 0.32f, 1f), (depth - 1) * 0.18f) : baseCol);
                float speedMult = 1f + (depth - 1) * 0.45f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * (IsStabilizing ? 5.5f : 2.2f * speedMult));
                Material ringMat = AetherRealmsDefCache.GetRingMaterial(c, IsStabilizing ? 0.5f : Mathf.Clamp(0.25f + (depth - 1) * 0.15f, 0.25f, 0.75f));
                Vector3 center = drawLoc;
                center.y = 0f;
                float layer = AltitudeLayer.BuildingOnTop.AltitudeFor();
                float rad = IsStabilizing ? Mathf.Lerp(1.35f, 1.85f, pulse) : Mathf.Lerp(1.48f, 1.72f, Mathf.Clamp01((depth - 1) / 3f));
                float lineW = IsStabilizing ? Mathf.Lerp(0.11f, 0.18f, pulse) : Mathf.Clamp(0.09f + (depth - 1) * 0.025f, 0.09f, 0.18f);
                Vector3 prev = center + new Vector3(rad, 0f, 0f);
                for (int i = 1; i <= 20; i++)
                {
                    float a = (i / 20f) * Mathf.PI * 2f;
                    Vector3 next = center + new Vector3(Mathf.Cos(a) * rad, 0f, Mathf.Sin(a) * rad);
                    GenDraw.DrawLineBetween(prev, next, layer, ringMat, lineW);
                    prev = next;
                }
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            AetherRiftState st = SyncStateFromRuntime();

            // Wrap vanilla MapPortal gizmos: hide Enter until Open, and add No-Return warning dialog before entering!
            foreach (Gizmo g in base.GetGizmos())
            {
                if (g is Command_Action cmd && !cmd.defaultLabel.NullOrEmpty()
                    && (cmd.defaultLabel == EnterString
                        || (EnterTex != null && cmd.icon == EnterTex)
                        || cmd.defaultLabel.StartsWith("Enter ", System.StringComparison.OrdinalIgnoreCase)
                        || cmd.defaultLabel.StartsWith("Войти", System.StringComparison.OrdinalIgnoreCase)))
                {
                    if (st != AetherRiftState.Open) continue;
                    var originalAction = cmd.action;
                    if (originalAction != null)
                    {
                        cmd.action = () =>
                        {
                            if (IsLockedByLivingBoss)
                            {
                                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                                    "TM_AR_EnterWarningBody".Translate(ActiveProfile.LabelKey.TranslateSimple()),
                                    confirmedAct: originalAction,
                                    destructive: true,
                                    title: "TM_AR_EnterWarningTitle".TranslateSimple()));
                            }
                            else
                            {
                                originalAction();
                            }
                        };
                    }
                }
                yield return g;
            }

            if (st == AetherRiftState.Idle || st == AetherRiftState.Cooldown)
            {
                var open = new Command_Action
                {
                    defaultLabel = "TM_AR_OpenRiftBtn".TranslateSimple(),
                    defaultDesc = "TM_AR_OpenRiftDesc".Translate(
                        (Feed?.Props.unitsToOpenRift ?? 2000f).ToString("F0"),
                        ActiveProfile.LabelKey.TranslateSimple()),
                    icon = def.uiIcon,
                    action = () =>
                    {
                        if (!TryBeginStabilization(out string reason) && !reason.NullOrEmpty())
                            Messages.Message(reason, this, MessageTypeDefOf.RejectInput, historical: false);
                    }
                };
                if (!AetherFlowToggleUtility.IsEnabled)
                    open.Disable("TM_AR_Disabled".TranslateSimple());
                else if (Map != null && IsOrbitMap(Map))
                    open.Disable("TM_AR_NoGateInOrbit".TranslateSimple());
                else if (st == AetherRiftState.Cooldown)
                    open.Disable("TM_AR_OnCooldown".Translate((CooldownTicksRemaining / 60000f).ToString("F1")));
                else if (Feed == null || !Feed.HasOpenCharge)
                    open.Disable("TM_AR_NeedCharge".Translate(
                        (Feed?.BufferedUnits ?? 0f).ToString("F0"),
                        (Feed?.Props.unitsToOpenRift ?? 2000f).ToString("F0")));
                yield return open;

                // Load aspect Mana Crystal (+375u each = 25% below 500u craft cost)
                if (st == AetherRiftState.Idle)
                {
                    yield return new Command_Action
                    {
                        defaultLabel = "TM_AR_LoadCrystalBtn".TranslateSimple(),
                        defaultDesc = "TM_AR_LoadCrystalDesc".Translate((Feed?.Props.unitsPerCrystal ?? 375f).ToString("F0")),
                        icon = ContentFinder<Texture2D>.Get("Buildings/AetherRealms/AetherCrystalOutcrop", false) ?? def.uiIcon,
                        action = OpenLoadCrystalMenu
                    };

                    if ((Feed?.BufferedUnits ?? 0f) > 0.5f)
                    {
                        yield return new Command_Action
                        {
                            defaultLabel = "TM_AR_DrainBtn".TranslateSimple(),
                            defaultDesc = "TM_AR_DrainDesc".Translate((Feed?.BufferedUnits ?? 0f).ToString("F0")),
                            icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel", false) ?? def.uiIcon,
                            action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                                "TM_AR_DrainConfirm".Translate(
                                    (Feed?.BufferedUnits ?? 0f).ToString("F0"),
                                    AetherFluidUtility.GetSlotLabel(Feed?.ActiveFluidSlot ?? -1)),
                                () =>
                                {
                                    float d = Feed?.DrainBuffer() ?? 0f;
                                    SyncGlowerTint(force: true);
                                    Messages.Message("TM_AR_DrainedMsg".Translate(d.ToString("F0")), this, MessageTypeDefOf.NeutralEvent, false);
                                },
                                destructive: true))
                        };
                    }
                }
            }
            else if (st == AetherRiftState.Stabilizing)
            {
                yield return new Command_Action
                {
                    defaultLabel = "TM_AR_CancelStabilizeBtn".TranslateSimple(),
                    defaultDesc = "TM_AR_CancelStabilizeDesc".Translate((lockedOpeningUnits * CancelRefundFraction).ToString("F0")),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel", false) ?? def.uiIcon,
                    action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                        "TM_AR_CancelStabilizeConfirm".Translate((lockedOpeningUnits * CancelRefundFraction).ToString("F0")),
                        () => TryCancelStabilization(out _, out _),
                        destructive: true))
                };
            }
            else if (st == AetherRiftState.Open)
            {
                var ev = MapComponent_AetherRealmEvents.For(PocketMap);
                if (ev != null && ev.CanDiveDeeper)
                {
                    int nextD = ev.realmDepth + 1;
                    float nextLoot = AetherRealmScaling.DepthLootMultiplier(nextD);
                    float nextPow = AetherRealmScaling.DepthPowerScale(nextD);
                    yield return new Command_Action
                    {
                        defaultLabel = "TM_AR_DiveDeeperBtn".Translate(nextD),
                        defaultDesc = "TM_AR_DiveDeeperDesc".Translate(nextD, nextLoot.ToString("0.0"), nextPow.ToString("0.00")),
                        icon = def.uiIcon,
                        action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                            "TM_AR_DiveDeeperConfirm".Translate(nextD, nextLoot.ToString("0.0"), nextPow.ToString("0.00"), ev.unbankedBonusPoints + nextD - 1),
                            () =>
                            {
                                if (!TryDiveDeeper(out string reason) && !reason.NullOrEmpty())
                                    Messages.Message(reason, this, MessageTypeDefOf.RejectInput, historical: false);
                            },
                            destructive: true))
                    };
                }

                var collapse = new Command_Action
                {
                    defaultLabel = "TM_AR_CollapseRiftBtn".TranslateSimple(),
                    defaultDesc = "TM_AR_CollapseRiftDesc".TranslateSimple(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel", false) ?? def.uiIcon,
                    action = () =>
                    {
                        if (!TryCollapseRealm(out string reason) && !reason.NullOrEmpty())
                            Messages.Message(reason, this, MessageTypeDefOf.RejectInput, historical: false);
                    }
                };
                if (IsLockedByLivingBoss)
                    collapse.Disable("TM_AR_BossLocksRift".TranslateSimple());
                yield return collapse;
            }
        }

        private void OpenLoadCrystalMenu()
        {
            if (Feed == null || Map == null) return;
            var opts = new List<FloatMenuOption>();
            int[] slots = { -1, TMAetherImpurityRegistry.SlotAnimaGrace, TMAetherImpurityRegistry.SlotWildSurge, TMAetherImpurityRegistry.SlotNecrotic, TMAetherImpurityRegistry.SlotVoidHaze };
            foreach (int slot in slots)
            {
                string defName = CompAetherRiftFeed.GetCrystalDefNameForSlot(slot);
                ThingDef td = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                if (td == null) continue;
                int avail = Map.listerThings.ThingsOfDef(td).Where(t => !t.IsForbidden(Faction.OfPlayer)).Sum(t => t.stackCount);
                string label = $"{td.LabelCap} (+{Feed.Props.unitsPerCrystal:F0}) [{avail}]";
                if (avail <= 0)
                {
                    opts.Add(new FloatMenuOption(label, null));
                }
                else if (!Feed.CanAcceptFluidSlot(slot))
                {
                    opts.Add(new FloatMenuOption($"{label} — {"TM_AR_CrystalLockedShort".TranslateSimple()}", null));
                }
                else
                {
                    int capturedSlot = slot;
                    opts.Add(new FloatMenuOption(label, () => ConsumeMapCrystalIntoGate(capturedSlot, td)));
                }
            }
            if (opts.Count == 0)
                opts.Add(new FloatMenuOption("TM_AR_NoCrystals".TranslateSimple(), null));
            Find.WindowStack.Add(new FloatMenu(opts));
        }

        private void ConsumeMapCrystalIntoGate(int slot, ThingDef crystalDef)
        {
            if (Feed == null || Map == null || crystalDef == null) return;
            Thing stack = Map.listerThings.ThingsOfDef(crystalDef).FirstOrDefault(t => !t.IsForbidden(Faction.OfPlayer) && t.stackCount > 0);
            if (stack == null) return;
            if (!Feed.TryLoadCrystalUnits(slot, 1, out float added, out string reason))
            {
                Messages.Message(reason, this, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            stack.SplitOff(1).Destroy(DestroyMode.Vanish);
            SyncGlowerTint(force: true);
            FleckMaker.ThrowDustPuffThick(DrawPos, Map, 1.0f, AetherRealmProfiles.ForSlot(slot).TintColor);
            Messages.Message(
                "TM_AR_CrystalLoadedMsg".Translate(crystalDef.LabelCap, added.ToString("F0"), Feed.BufferedUnits.ToString("F0"), Feed.Props.unitsToOpenRift.ToString("F0")),
                this,
                MessageTypeDefOf.PositiveEvent,
                historical: false);
        }

        public override string GetInspectString()
        {
            string baseStr = base.GetInspectString();
            AetherRealmProfile prof = ActiveProfile;
            AetherRiftState st = SyncStateFromRuntime();
            string fluidName = AetherFluidUtility.GetSlotLabel(PocketMapExists || st == AetherRiftState.Stabilizing ? currentRealmSlot : (Feed?.ActiveFluidSlot ?? -1));
            string chargeLine = "TM_AR_Inspect".Translate(
                prof.LabelKey.TranslateSimple(),
                fluidName,
                (Feed?.BufferedUnits ?? 0f).ToString("F0"),
                (Feed?.Props.maxBufferUnits ?? 2500f).ToString("F0"),
                (Feed?.Props.unitsToOpenRift ?? 2000f).ToString("F0"));
            if (st == AetherRiftState.Stabilizing)
                chargeLine += "\n" + "TM_AR_StabilizingInspect".Translate((StabilizationTicksRemaining / 2500f).ToString("F1"));
            else if (st == AetherRiftState.Cooldown)
                chargeLine += "\n" + "TM_AR_OnCooldown".Translate((CooldownTicksRemaining / 60000f).ToString("F1"));
            else if (st == AetherRiftState.Open && !everEntered && openedAtTick > 0)
            {
                float hrs = Mathf.Max(0f, (openedAtTick + UnenteredExpireTicks - NowTick) / 2500f);
                chargeLine += "\n" + "TM_AR_UnenteredTimerInspect".Translate(hrs.ToString("F1"));
            }
            else if (st == AetherRiftState.Open && IsLockedByLivingBoss)
                chargeLine += "\n" + "TM_AR_BossLocksRift".TranslateSimple();
            if (st == AetherRiftState.Open && PocketMap != null)
            {
                var ev = MapComponent_AetherRealmEvents.For(PocketMap);
                if (ev != null)
                    chargeLine += "\n" + ev.BuildProgressSummary(includeBestRecord: true);
            }
            else if (bestDepthRecord > 1)
            {
                chargeLine += "\n" + "TM_AR_BestDepthInspect".Translate(bestDepthRecord);
            }
            if (baseStr.NullOrEmpty()) return chargeLine;
            return baseStr + "\n" + chargeLine;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref currentRealmSlot, "TM_ar_currentRealmSlot", -1);
            Scribe_Values.Look(ref cooldownUntilTick, "TM_ar_cooldownUntilTick", 0);
            Scribe_Values.Look(ref riftState, "TM_ar_riftState", AetherRiftState.Idle);
            Scribe_Values.Look(ref openingStartTick, "TM_ar_openingStartTick", 0);
            Scribe_Values.Look(ref openingCompleteTick, "TM_ar_openingCompleteTick", 0);
            Scribe_Values.Look(ref openedAtTick, "TM_ar_openedAtTick", 0);
            Scribe_Values.Look(ref everEntered, "TM_ar_everEntered", false);
            Scribe_Values.Look(ref lockedOpeningUnits, "TM_ar_lockedUnits", 0f);
            Scribe_Values.Look(ref sentHalfwayNotice, "TM_ar_sentHalf", false);
            Scribe_Values.Look(ref sentImminentNotice, "TM_ar_sentImm", false);
            Scribe_Values.Look(ref emergenceRemaining, "TM_ar_emergeRem", 0);
            Scribe_Values.Look(ref emergenceRealmSlot, "TM_ar_emergeSlot", -1);
            Scribe_Values.Look(ref nextEmergenceTelegraphTick, "TM_ar_emergeTeleTick", 0);
            Scribe_Values.Look(ref nextEmergenceSpawnTick, "TM_ar_emergeSpawnTick", 0);
            Scribe_Values.Look(ref pendingEmergenceCell, "TM_ar_emergeCell", IntVec3.Invalid);
            Scribe_Values.Look(ref pendingEmergenceKind, "TM_ar_emergeKind", null);
            Scribe_Values.Look(ref isTwinBossRift, "TM_ar_isTwinBoss", false);
            Scribe_Values.Look(ref forceTwinBossNext, "TM_ar_forceTwin", false);
            Scribe_Values.Look(ref bestDepthRecord, "TM_ar_bestDepthRec", 1);
            Scribe_Values.Look(ref emergenceStaggerCurrent, "TM_ar_emergeStagger", EmergenceStaggerTicks);
        }
    }

    /// <summary>
    /// Restricts each colony map/settlement to at most one Aether Rift Gate (including blueprints & frames).
    /// </summary>
    public sealed class PlaceWorker_SingleRiftGatePerMap : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            if (map == null || !(checkingDef is ThingDef def)) return true;

            if (Building_AetherRiftGate.IsOrbitMap(map))
                return new AcceptanceReport("TM_AR_NoGateInOrbit".TranslateSimple());

            var existing = map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < existing.Count; i++)
            {
                if (existing[i] != thingToIgnore && existing[i] != thing)
                    return new AcceptanceReport("TM_AR_OnlyOneGatePerMap".TranslateSimple());
            }
            if (def.blueprintDef != null)
            {
                var bps = map.listerThings.ThingsOfDef(def.blueprintDef);
                for (int i = 0; i < bps.Count; i++)
                {
                    if (bps[i] != thingToIgnore && bps[i] != thing)
                        return new AcceptanceReport("TM_AR_OnlyOneGatePerMap".TranslateSimple());
                }
            }
            if (def.frameDef != null)
            {
                var frames = map.listerThings.ThingsOfDef(def.frameDef);
                for (int i = 0; i < frames.Count; i++)
                {
                    if (frames[i] != thingToIgnore && frames[i] != thing)
                        return new AcceptanceReport("TM_AR_OnlyOneGatePerMap".TranslateSimple());
                }
            }
            return true;
        }
    }

    public class Building_AetherRiftExit : PocketMapExit
    {
        public override string EnterString => "TM_AR_ExitLabel".TranslateSimple();

        public override bool IsEnterable(out string reason)
        {
            if (Map != null)
            {
                var ev = MapComponent_AetherRealmEvents.For(Map);
                if (ev != null && ev.IsAwaitingBossSpawn)
                {
                    reason = "TM_AR_ExitLockedClear".Translate(ev.RemainingKillsToSpawnBoss);
                    return false;
                }
                if (Building_AetherReliquary.IsBossAliveOnMap(Map))
                {
                    reason = "TM_AR_ExitLockedBoss".TranslateSimple();
                    return false;
                }
            }
            return base.IsEnterable(out reason);
        }

        public override void OnEntered(Pawn pawn)
        {
            Map sourceMap = Map;
            Building_AetherRiftGate gate = entrance as Building_AetherRiftGate;
            base.OnEntered(pawn);

            // When the LAST player pawn leaves the cleared realm, automatically eject all ground loot & corpses at the home gate!
            if (sourceMap != null && gate != null && gate.Spawned && gate.Map != null)
            {
                int remainingPlayer = 0;
                var playerPawns = sourceMap.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
                if (playerPawns != null)
                {
                    for (int i = 0; i < playerPawns.Count; i++)
                    {
                        if (playerPawns[i] != null && playerPawns[i] != pawn && !playerPawns[i].Dead)
                            remainingPlayer++;
                    }
                }
                if (remainingPlayer == 0 && !Building_AetherReliquary.IsBossAliveOnMap(sourceMap))
                {
                    gate.ExtractAllLootFromPocketMap(sourceMap, out _, out _);
                }
            }
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (!Spawned || Map == null) return;
            var ev = MapComponent_AetherRealmEvents.For(Map);
            if (ev == null || !ev.IsRealmMap) return;

            // Visible 5-cell Portal Safe Zone ring (bright cyan-emerald when Active, amber while recharging, faint coral when broken)
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 2.4f);
            Color ringColor;
            float width;
            Material mat;
            if (ev.safeZoneActive)
            {
                ringColor = new Color(0.24f, 1.00f, 0.86f, 1f);
                width = Mathf.Lerp(0.18f, 0.26f, pulse);
                mat = AetherRealmsDefCache.GetRingMaterial(ringColor, 0.75f);
            }
            else if (ev.safeZoneRechargeTicks > 0)
            {
                ringColor = new Color(1.00f, 0.78f, 0.22f, 1f);
                width = Mathf.Lerp(0.18f, 0.28f, pulse);
                mat = AetherRealmsDefCache.GetRingMaterial(ringColor, 0.75f);
            }
            else
            {
                ringColor = new Color(1.00f, 0.30f, 0.26f, 1f);
                width = 0.16f;
                mat = AetherRealmsDefCache.GetRingMaterial(ringColor, 0.50f);
            }

            Vector3 center = drawLoc;
            center.y = 0f;
            float layer = AltitudeLayer.BuildingOnTop.AltitudeFor();
            float rad = MapComponent_AetherRealmEvents.SafeZoneRadius;
            const int segments = 48;
            Vector3 prev = center + new Vector3(rad, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                Vector3 next = center + new Vector3(Mathf.Cos(a) * rad, 0f, Mathf.Sin(a) * rad);
                GenDraw.DrawLineBetween(prev, next, layer, mat, width);
                prev = next;
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            if (Map == null) yield break;
            var ev = MapComponent_AetherRealmEvents.For(Map);
            if (ev != null && ev.CanDiveDeeper)
            {
                int nextD = ev.realmDepth + 1;
                float nextLoot = AetherRealmScaling.DepthLootMultiplier(nextD);
                float nextPow = AetherRealmScaling.DepthPowerScale(nextD);
                var gate = entrance as Building_AetherRiftGate;
                yield return new Command_Action
                {
                    defaultLabel = "TM_AR_DiveDeeperBtn".Translate(nextD),
                    defaultDesc = "TM_AR_DiveDeeperDesc".Translate(nextD, nextLoot.ToString("0.0"), nextPow.ToString("0.00")),
                    icon = def.uiIcon,
                    action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                        "TM_AR_DiveDeeperConfirm".Translate(nextD, nextLoot.ToString("0.0"), nextPow.ToString("0.00"), ev.unbankedBonusPoints + nextD - 1),
                        () =>
                        {
                            if (gate != null)
                            {
                                if (!gate.TryDiveDeeper(out string reason) && !reason.NullOrEmpty())
                                    Messages.Message(reason, this, MessageTypeDefOf.RejectInput, historical: false);
                            }
                            else if (!ev.DiveToNextDepth(out string reason) && !reason.NullOrEmpty())
                            {
                                Messages.Message(reason, this, MessageTypeDefOf.RejectInput, historical: false);
                            }
                        },
                        destructive: true))
                };
            }
        }

        public override string GetInspectString()
        {
            string b = base.GetInspectString();
            if (Map == null) return b;
            int livingBosses = Building_AetherReliquary.CountLivingBossesOnMap(Map);
            var relDef = AetherRealmsDefCache.ReliquaryDef;
            int sealedRel = relDef != null
                ? Map.listerThings.ThingsOfDef(relDef).OfType<Building_AetherReliquary>().Count(r => !r.Opened)
                : 0;
            var oreDef = AetherRealmsDefCache.MagicyteOreDef;
            int veins = oreDef != null ? (Map.listerThings.ThingsOfDef(oreDef)?.Count ?? 0) : 0;

            var ev = MapComponent_AetherRealmEvents.For(Map);
            string bossStr;
            string relStr;
            if (ev != null && ev.IsAwaitingBossSpawn)
            {
                bossStr = "TM_AR_StatusDormant".Translate(ev.currentKilledCount, ev.requiredKillsForBoss);
                relStr = "TM_AR_StatusHidden".TranslateSimple();
            }
            else
            {
                bossStr = livingBosses > 1
                    ? "TM_AR_StatusAliveCount".Translate(livingBosses)
                    : (livingBosses == 1 ? "TM_AR_StatusAlive" : "TM_AR_StatusDefeated").TranslateSimple();
                relStr = (sealedRel > 0 ? "TM_AR_StatusSealed" : "TM_AR_StatusOpened").TranslateSimple();
            }
            string status = "TM_AR_RealmStatusInspect".Translate(bossStr, relStr, veins);

            if (ev != null && ev.IsRealmMap)
            {
                string szLine;
                if (ev.safeZoneActive)
                    szLine = "TM_AR_SafeZoneActive".TranslateSimple();
                else if (ev.safeZoneRechargeTicks > 0)
                {
                    int pct = Mathf.RoundToInt(ev.SafeZoneRechargeProgress * 100f);
                    szLine = "TM_AR_SafeZoneRecharging".Translate(pct);
                }
                else
                    szLine = "TM_AR_SafeZoneInactive".TranslateSimple();
                status += "\n" + szLine;
                status += "\n" + ev.BuildProgressSummary(includeBestRecord: true);
            }

            return b.NullOrEmpty() ? status : b + "\n" + status;
        }
    }
}
