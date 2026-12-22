using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    /// <summary>
    /// Custom render node properties attached to TM_AR_Mutant_*HD HediffDefs.
    /// Places a crisp transparent dorsal or full-body aspect mutation overlay directly onto
    /// any original RimWorld (or modded) animal without replacing its silhouette or animations.
    /// </summary>
    public class PawnRenderNodeProperties_AetherMutantOverlay : PawnRenderNodeProperties
    {
        public bool isFullBodyWrap;
        public float overlayWidthFactor = 0.66f;
        public float overlayHeightFactor = 0.66f;
        public float dorsalOffsetFactor = 0.19f;

        public PawnRenderNodeProperties_AetherMutantOverlay()
        {
            nodeClass = typeof(PawnRenderNode_AetherMutantOverlay);
            workerClass = typeof(PawnRenderNodeWorker_AetherMutantOverlay);
            pawnType = RenderNodePawnType.NonHumanlikeOnly;
            rotDrawMode = RotDrawMode.Fresh | RotDrawMode.Rotting;
            baseLayer = 12f;
        }
    }

    public class PawnRenderNode_AetherMutantOverlay : PawnRenderNode
    {
        public PawnRenderNode_AetherMutantOverlay(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
            : base(pawn, props, tree)
        {
        }

        public override GraphicMeshSet MeshSetFor(Pawn pawn)
        {
            return MeshPool.GetMeshSetForSize(1f, 1f);
        }

        public override Graphic GraphicFor(Pawn pawn)
        {
            if (props?.texPath.NullOrEmpty() ?? true) return null;
            return GraphicDatabase.Get<Graphic_Single>(props.texPath, ShaderDatabase.Transparent, Vector2.one, Color.white);
        }

        public override Color ColorFor(Pawn pawn)
        {
            // Keep crystal/lightning/blossom/bone/void overlays vivid and untinted.
            return Color.white;
        }
    }

    public class PawnRenderNodeWorker_AetherMutantOverlay : PawnRenderNodeWorker
    {
        public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms)
        {
            if (parms.pawn == null || parms.pawn.Dead) return false;
            if (MutantVisualRegistry.HasCustomMutantSprite(parms.pawn)) return false;
            return base.CanDrawNow(node, parms);
        }

        private static Vector2 GetBodyDrawSize(Pawn pawn)
        {
            Vector2? ds = pawn?.ageTracker?.CurKindLifeStage?.bodyGraphicData?.drawSize;
            if (ds.HasValue && ds.Value.x > 0.1f && ds.Value.y > 0.1f)
            {
                return new Vector2(
                    Mathf.Clamp(ds.Value.x, 0.7f, 4.2f),
                    Mathf.Clamp(ds.Value.y, 0.7f, 4.2f));
            }
            float fallback = Mathf.Clamp((pawn?.BodySize ?? 1f) * 1.4f, 0.8f, 3.6f);
            return new Vector2(fallback, fallback);
        }

        public override Vector3 ScaleFor(PawnRenderNode node, PawnDrawParms parms)
        {
            Vector3 s = base.ScaleFor(node, parms);
            var mp = node.Props as PawnRenderNodeProperties_AetherMutantOverlay;
            Vector2 ds = GetBodyDrawSize(parms.pawn);
            bool horiz = parms.facing.IsHorizontal;

            if (mp != null && mp.isFullBodyWrap)
            {
                float w = ds.x * (horiz ? mp.overlayWidthFactor : mp.overlayWidthFactor * 0.74f);
                float h = ds.y * (horiz ? mp.overlayHeightFactor : mp.overlayHeightFactor * 1.04f);
                return new Vector3(s.x * w, s.y, s.z * h);
            }

            float wf = mp?.overlayWidthFactor ?? 0.66f;
            float hf = mp?.overlayHeightFactor ?? 0.66f;
            float sideScale = Mathf.Sqrt(ds.x * ds.y);
            float width = sideScale * (horiz ? wf : wf * 0.66f);
            float height = sideScale * (horiz ? hf : hf * 0.90f);
            return new Vector3(s.x * width, s.y, s.z * height);
        }

        public override Vector3 OffsetFor(PawnRenderNode node, PawnDrawParms parms, out Vector3 pivot)
        {
            Vector3 off = base.OffsetFor(node, parms, out pivot);
            var mp = node.Props as PawnRenderNodeProperties_AetherMutantOverlay;
            Vector2 ds = GetBodyDrawSize(parms.pawn);
            float sideScale = Mathf.Sqrt(ds.x * ds.y);

            if (mp != null && mp.isFullBodyWrap)
            {
                // Center lightning wrap right across the torso.
                off.z += sideScale * 0.02f;
                return off;
            }

            float dorsal = mp?.dorsalOffsetFactor ?? 0.19f;
            if (parms.facing == Rot4.South)
                off.z += sideScale * (dorsal + 0.04f);
            else if (parms.facing == Rot4.North)
                off.z += sideScale * (dorsal - 0.02f);
            else
                off.z += sideScale * dorsal;

            return off;
        }
    }

    /// <summary>
    /// Fast aspect tint registry and Harmony patch so original RimWorld animal sprites
    /// visually shift into their Aether Realm palette while preserving all vanilla fur/chitin detail.
    /// </summary>
    public static class MutantVisualRegistry
    {
        public static readonly Color TintPure = new Color(0.50f, 0.80f, 1.00f, 1f);
        public static readonly Color TintAnima = new Color(0.46f, 1.00f, 0.72f, 1f);
        public static readonly Color TintWild = new Color(0.86f, 0.48f, 1.00f, 1f);
        public static readonly Color TintNecrotic = new Color(0.54f, 0.84f, 0.50f, 1f);
        public static readonly Color TintVoid = new Color(0.72f, 0.34f, 0.72f, 1f);

        private static bool patched;

        public static void ApplyPatches(Harmony harmony)
        {
            if (patched || harmony == null) return;
            patched = true;

            // Patch PawnRenderNode_AnimalPart.GraphicFor(Pawn) directly because RimWorld 1.7
            // bakes animal body Graphic colors there (skipping ColorFor for standard creatures).
            var graphicTarget = AccessTools.Method(typeof(PawnRenderNode_AnimalPart), nameof(PawnRenderNode_AnimalPart.GraphicFor), new[] { typeof(Pawn) });
            var graphicPostfix = AccessTools.Method(typeof(Patch_PawnRenderNode_AnimalPart_AetherMutantGraphic), nameof(Patch_PawnRenderNode_AnimalPart_AetherMutantGraphic.Postfix));
            if (graphicTarget != null && graphicPostfix != null)
            {
                harmony.Patch(graphicTarget, postfix: new HarmonyMethod(graphicPostfix));
            }
            else
            {
                Log.Warning("[RWoM Aether Realms] Could not locate PawnRenderNode_AnimalPart.GraphicFor(Pawn) for mutation tint patch.");
            }

            var colorTarget = AccessTools.Method(typeof(PawnRenderNode), nameof(PawnRenderNode.ColorFor), new[] { typeof(Pawn) });
            var colorPostfix = AccessTools.Method(typeof(Patch_PawnRenderNode_AetherMutantTint), nameof(Patch_PawnRenderNode_AetherMutantTint.Postfix));
            if (colorTarget != null && colorPostfix != null)
            {
                harmony.Patch(colorTarget, postfix: new HarmonyMethod(colorPostfix));
            }

            // Automatically mutate split Fleshbeasts (Fingerspike / Trispike / Toughspike) spawned inside
            // an Aether Realm so Bulbfreak and Dreadmeld splits inherit their parent realm's aspect & sprites.
            var spawnTarget = AccessTools.Method(typeof(GenSpawn), nameof(GenSpawn.Spawn),
                new[] { typeof(Thing), typeof(IntVec3), typeof(Map), typeof(Rot4), typeof(WipeMode), typeof(bool), typeof(bool) });
            var spawnPostfix = AccessTools.Method(typeof(Patch_GenSpawn_MutateRealmSplitFleshbeasts), nameof(Patch_GenSpawn_MutateRealmSplitFleshbeasts.Postfix));
            if (spawnTarget != null && spawnPostfix != null)
            {
                harmony.Patch(spawnTarget, postfix: new HarmonyMethod(spawnPostfix));
            }

            // Prevent Anomaly boss (Faction.OfEntities) from fighting factionless Manhunter realm mutants.
            var hostileTarget = AccessTools.Method(typeof(GenHostility), nameof(GenHostility.HostileTo), new[] { typeof(Thing), typeof(Thing) });
            var hostilePostfix = AccessTools.Method(typeof(Patch_GenHostility_AetherMutantAllies), nameof(Patch_GenHostility_AetherMutantAllies.Postfix));
            if (hostileTarget != null && hostilePostfix != null)
            {
                harmony.Patch(hostileTarget, postfix: new HarmonyMethod(hostilePostfix));
            }

            // Block player Deconstruct orders on a Rift Gate locked by a living Realm Boss.
            var deconstructTarget = AccessTools.Method(typeof(Designator_Deconstruct), nameof(Designator_Deconstruct.CanDesignateThing), new[] { typeof(Thing) });
            var deconstructPostfix = AccessTools.Method(typeof(Patch_Designator_Deconstruct_LockedRiftGate), nameof(Patch_Designator_Deconstruct_LockedRiftGate.Postfix));
            if (deconstructTarget != null && deconstructPostfix != null)
            {
                harmony.Patch(deconstructTarget, postfix: new HarmonyMethod(deconstructPostfix));
            }

            // Portal Safe Zone: absorb hostile hits inside an active safe zone & reset 30m recharge timer when hit!
            var preDmgTarget = AccessTools.Method(typeof(Pawn), nameof(Pawn.PreApplyDamage));
            var preDmgPostfix = AccessTools.Method(typeof(Patch_Pawn_PreApplyDamage_AetherSafeZone), nameof(Patch_Pawn_PreApplyDamage_AetherSafeZone.Postfix));
            if (preDmgTarget != null && preDmgPostfix != null)
            {
                harmony.Patch(preDmgTarget, postfix: new HarmonyMethod(preDmgPostfix));
            }

            // Mineable Aether Crystal Outcrop: drop +1 matching aspect Mana Crystal alongside Raw Magicyte when mined.
            var minedTarget = AccessTools.Method(typeof(Mineable), nameof(Mineable.DestroyMined), new[] { typeof(Pawn) });
            var minedPrefix = AccessTools.Method(typeof(Patch_Mineable_DestroyMined_AetherCrystalOutcrop), nameof(Patch_Mineable_DestroyMined_AetherCrystalOutcrop.Prefix));
            var minedPostfix = AccessTools.Method(typeof(Patch_Mineable_DestroyMined_AetherCrystalOutcrop), nameof(Patch_Mineable_DestroyMined_AetherCrystalOutcrop.Postfix));
            if (minedTarget != null && minedPrefix != null && minedPostfix != null)
            {
                harmony.Patch(minedTarget, prefix: new HarmonyMethod(minedPrefix), postfix: new HarmonyMethod(minedPostfix));
            }

            // Disable needs (food, rest, etc.) for realm mutants and bosses so they never starve or sleep during 200x200 expeditions.
            var needsTarget = AccessTools.Method(typeof(Pawn_NeedsTracker), "NeedsTrackerTickInterval", new[] { typeof(int) });
            var needsPrefix = AccessTools.Method(typeof(Patch_Pawn_NeedsTracker_DisableForRealmMutants), nameof(Patch_Pawn_NeedsTracker_DisableForRealmMutants.Prefix));
            if (needsTarget != null && needsPrefix != null)
            {
                harmony.Patch(needsTarget, prefix: new HarmonyMethod(needsPrefix));
            }
        }

        public static bool IsSplitFleshbeastKind(string defName)
        {
            return defName == "Fingerspike" || defName == "Trispike" || defName == "Toughspike";
        }

        public static Color ApplyTint(Color src, Color tint)
        {
            float a = src.a;
            Color multiplied = new Color(src.r * tint.r, src.g * tint.g, src.b * tint.b, a);
            return new Color(
                Mathf.Lerp(multiplied.r, tint.r, 0.25f),
                Mathf.Lerp(multiplied.g, tint.g, 0.25f),
                Mathf.Lerp(multiplied.b, tint.b, 0.25f),
                a);
        }

        private static readonly System.Collections.Generic.Dictionary<string, bool> SpriteExistsCache
            = new System.Collections.Generic.Dictionary<string, bool>(System.StringComparer.Ordinal);

        public static bool TryGetMutantAspectFolder(Pawn pawn, out string folder, out Color tint)
        {
            folder = null;
            tint = Color.white;
            var hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null) return false;
            for (int i = 0; i < hediffs.Count; i++)
            {
                var comp = (hediffs[i] as HediffWithComps)?.TryGetComp<HediffComp_AetherMutant>();
                if (comp == null) continue;
                switch (comp.Props.fluidSlot)
                {
                    case TorannMagic.AetherFlow.TMAetherImpurityRegistry.SlotAnimaGrace:
                        folder = "Anima";
                        tint = TintAnima;
                        return true;
                    case TorannMagic.AetherFlow.TMAetherImpurityRegistry.SlotWildSurge:
                        folder = "Wild";
                        tint = TintWild;
                        return true;
                    case TorannMagic.AetherFlow.TMAetherImpurityRegistry.SlotNecrotic:
                        folder = "Necrotic";
                        tint = TintNecrotic;
                        return true;
                    case TorannMagic.AetherFlow.TMAetherImpurityRegistry.SlotVoidHaze:
                        folder = "Void";
                        tint = TintVoid;
                        return true;
                    default:
                        folder = "Pure";
                        tint = TintPure;
                        return true;
                }
            }
            return false;
        }

        public static bool TryGetCustomMutantTexPath(Pawn pawn, out string texPath)
        {
            texPath = null;
            if (pawn?.kindDef == null || !TryGetMutantAspectFolder(pawn, out string folder, out _))
                return false;
            string candidate = "Mutants/" + folder + "/" + pawn.kindDef.defName;
            if (!SpriteExistsCache.TryGetValue(candidate, out bool exists))
            {
                exists = ContentFinder<Texture2D>.Get(candidate + "_south", false) != null;
                SpriteExistsCache[candidate] = exists;
            }
            if (!exists) return false;
            texPath = candidate;
            return true;
        }

        public static bool HasCustomMutantSprite(Pawn pawn)
            => TryGetCustomMutantTexPath(pawn, out _);

        public static bool TryGetMutantBodyTint(Pawn pawn, out Color tint)
            => TryGetMutantAspectFolder(pawn, out _, out tint);
    }

    public static class Patch_PawnRenderNode_AnimalPart_AetherMutantGraphic
    {
        public static void Postfix(PawnRenderNode_AnimalPart __instance, Pawn pawn, ref Graphic __result)
        {
            if (__result == null || pawn == null) return;
            if (pawn.RaceProps == null || pawn.RaceProps.Humanlike) return;

            if (MutantVisualRegistry.TryGetCustomMutantTexPath(pawn, out string customPath))
            {
                Vector2 drawSize = __result.drawSize;
                if (drawSize.x <= 0.05f || drawSize.y <= 0.05f) drawSize = Vector2.one * 1.4f;
                // Give mutated antlers/crystals slightly generous headroom over vanilla drawSize.
                __result = GraphicDatabase.Get<Graphic_Multi>(customPath, ShaderDatabase.Cutout, drawSize * 1.12f, Color.white);
                return;
            }

            if (MutantVisualRegistry.TryGetMutantBodyTint(pawn, out Color tint))
            {
                Color c1 = MutantVisualRegistry.ApplyTint(__result.color, tint);
                Color c2 = MutantVisualRegistry.ApplyTint(__result.colorTwo, tint);
                __result = __result.GetColoredVersion(__result.Shader, c1, c2);
            }
        }
    }

    public static class Patch_PawnRenderNode_AetherMutantTint
    {
        public static void Postfix(PawnRenderNode __instance, Pawn pawn, ref Color __result)
        {
            if (pawn == null || __instance is PawnRenderNode_AetherMutantOverlay) return;
            if (pawn.RaceProps == null || pawn.RaceProps.Humanlike) return;
            if (!(__instance is PawnRenderNode_AnimalPart))
            {
                // Recolor animated Anomaly Fleshbeast tentacle/appendage sub-nodes so pink vanilla tendrils
                // blend naturally with bespoke Anima vine-flesh and Necrotic corpse-flesh sprites.
                if (MutantVisualRegistry.HasCustomMutantSprite(pawn) && MutantVisualRegistry.TryGetMutantBodyTint(pawn, out Color subTint))
                {
                    __result = MutantVisualRegistry.ApplyTint(__result, subTint);
                }
                return;
            }
            if (MutantVisualRegistry.HasCustomMutantSprite(pawn))
            {
                __result = Color.white;
                return;
            }

            if (MutantVisualRegistry.TryGetMutantBodyTint(pawn, out Color tint))
            {
                __result = MutantVisualRegistry.ApplyTint(__result, tint);
            }
        }
    }

    public static class Patch_GenSpawn_MutateRealmSplitFleshbeasts
    {
        public static void Postfix(Thing __result, Map map)
        {
            if (!(__result is Pawn pawn) || pawn.kindDef == null || map?.gameConditionManager == null) return;
            if (!MutantVisualRegistry.IsSplitFleshbeastKind(pawn.kindDef.defName)) return;

            var atmos = map.gameConditionManager.GetActiveCondition<GameCondition_AetherRealmAtmosphere>();
            if (atmos == null) return;

            AetherRealmProfile profile = AetherRealmProfiles.ForSlot(atmos.realmSlot);
            HediffDef mutantDef = DefDatabase<HediffDef>.GetNamedSilentFail(profile.MutantHediffDef);
            if (mutantDef != null && !pawn.health.hediffSet.HasHediff(mutantDef))
            {
                pawn.health.AddHediff(mutantDef);
                AetherSkillUtility.SuppressNeeds(pawn);
            }
        }
    }

    public static class Patch_GenHostility_AetherMutantAllies
    {
        public static void Postfix(Thing a, Thing b, ref bool __result)
        {
            if (!__result) return;
            if (a is Pawn pa && b is Pawn pb && pa != pb && !pa.Dead && !pb.Dead)
            {
                // 1. Keep Anomaly boss & realm guardians allied
                if (pa.RaceProps != null && !pa.RaceProps.Humanlike
                    && pb.RaceProps != null && !pb.RaceProps.Humanlike
                    && AetherSkillUtility.HasRealmMutantHediff(pa) && AetherSkillUtility.HasRealmMutantHediff(pb))
                {
                    __result = false;
                    return;
                }
                // 2. Active Portal Safe Zone: enemies ignore player pawns standing inside the 5-cell ring
                var ev = pa.Map != null && pa.Map == pb.Map ? MapComponent_AetherRealmEvents.For(pa.Map) : null;
                if (ev != null && ev.safeZoneActive && ev.IsRealmMap)
                {
                    bool paSafe = ev.IsPawnProtectedBySafeZone(pa);
                    bool pbSafe = ev.IsPawnProtectedBySafeZone(pb);
                    if ((paSafe && pb.Faction != Faction.OfPlayer) || (pbSafe && pa.Faction != Faction.OfPlayer))
                    {
                        __result = false;
                    }
                }
            }
        }
    }

    public static class Patch_Designator_Deconstruct_LockedRiftGate
    {
        public static void Postfix(Thing t, ref AcceptanceReport __result)
        {
            if (!__result.Accepted) return;
            if (t is Building_AetherRiftGate gate && gate.IsLockedByLivingBoss)
            {
                __result = new AcceptanceReport("TM_AR_BossLocksRift".TranslateSimple());
            }
            else if (t is Building_AetherReliquary rel && !rel.Opened)
            {
                __result = new AcceptanceReport("TM_AR_ReliquarySealed".TranslateSimple());
            }
        }
    }

    public static class Patch_Pawn_PreApplyDamage_AetherSafeZone
    {
        public static void Postfix(Pawn __instance, ref DamageInfo dinfo, ref bool absorbed)
        {
            if (__instance == null || !__instance.Spawned || __instance.Faction != Faction.OfPlayer) return;
            var ev = MapComponent_AetherRealmEvents.For(__instance.Map);
            if (ev == null || !ev.IsRealmMap) return;

            if (ev.IsPawnProtectedBySafeZone(__instance))
            {
                // Active 5-cell Portal Safe Zone absorbs hostile attacks inside the ring.
                if (dinfo.Instigator == null || dinfo.Instigator.Faction != Faction.OfPlayer)
                {
                    absorbed = true;
                    return;
                }
            }
            else if (!absorbed && dinfo.Amount > 0.01f)
            {
                // Any damage taken while recharging resets the 30-minute timer!
                ev.OnColonistDamaged(__instance);
            }
        }
    }

    public static class Patch_Mineable_DestroyMined_AetherCrystalOutcrop
    {
        public struct MinedState
        {
            public bool Valid;
            public Map Map;
            public IntVec3 Pos;
            public int Slot;
        }

        public static void Prefix(Mineable __instance, out MinedState __state)
        {
            if (__instance is Building_AetherCrystalOutcrop oc && oc.Spawned && oc.Map != null)
            {
                __state = new MinedState
                {
                    Valid = true,
                    Map = oc.Map,
                    Pos = oc.Position,
                    Slot = oc.realmSlot
                };
            }
            else
            {
                __state = default;
            }
        }

        public static void Postfix(MinedState __state)
        {
            if (__state.Valid)
            {
                Building_AetherCrystalOutcrop.SpawnBonusAspectCrystal(__state.Map, __state.Pos, __state.Slot);
            }
        }
    }

    public static class Patch_Pawn_NeedsTracker_DisableForRealmMutants
    {
        public static bool Prefix(Pawn ___pawn)
        {
            if (___pawn == null || ___pawn.RaceProps == null || ___pawn.RaceProps.Humanlike)
                return true;
            if (___pawn.Faction == Faction.OfPlayer)
                return true;
            if (AetherSkillUtility.HasRealmMutantHediff(___pawn))
                return false;
            return true;
        }
    }
}
