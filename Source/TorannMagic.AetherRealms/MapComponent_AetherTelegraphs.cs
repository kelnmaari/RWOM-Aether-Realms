using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    internal enum AetherTelegraphShape
    {
        LineAndCircle,
        FieldAoE,
        SelfRing,
        FanVolley,
        BlinkLine
    }

    internal sealed class AetherTelegraphEntry
    {
        public Pawn Caster;
        public int FluidSlot;
        public IntVec3 OriginCell;
        public IntVec3 TargetCell;
        public float Radius;
        public Color Color;
        public int StartTick;
        public int ResolveTick;
        public AetherTelegraphShape Shape;
        public bool IsBoss;
        public List<IntVec3> CachedFieldCells;
        public IntVec3 CachedFieldCenter = IntVec3.Invalid;
        public float CachedFieldRadius = -1f;
        public readonly List<IntVec3> FanCells = new List<IntVec3>(3);
    }

    /// <summary>
    /// Renders Biotech-style world-space aiming telegraphs (targeting lines, fan beams,
    /// contracting countdown circles, field tile borders, and radial aim pies) while
    /// Aether Realm mutants and mini-bosses wind up their attacks.
    /// Zero serialized state: driven directly by active HediffComps and rebuilt on load.
    /// </summary>
    public sealed class MapComponent_AetherTelegraphs : MapComponent
    {
        private readonly Dictionary<object, AetherTelegraphEntry> entries = new Dictionary<object, AetherTelegraphEntry>();
        private readonly List<object> staleKeys = new List<object>();
        private readonly Dictionary<int, Material> lineMats = new Dictionary<int, Material>();
        private readonly List<IntVec3> tempTileList = new List<IntVec3> { IntVec3.Invalid };
        private MapComponent_AetherRealmEvents cachedEvents;

        public MapComponent_AetherTelegraphs(Map map) : base(map)
        {
        }

        public static MapComponent_AetherTelegraphs For(Map map)
        {
            return map?.GetComponent<MapComponent_AetherTelegraphs>();
        }

        internal void SetTelegraph(
            object owner,
            Pawn caster,
            int fluidSlot,
            IntVec3 originCell,
            IntVec3 targetCell,
            float radius,
            Color color,
            int startTick,
            int resolveTick,
            AetherTelegraphShape shape,
            bool isBoss,
            List<IntVec3> fanCells = null)
        {
            if (owner == null || caster == null || !targetCell.IsValid) return;
            if (!entries.TryGetValue(owner, out AetherTelegraphEntry entry))
            {
                entry = new AetherTelegraphEntry();
                entries[owner] = entry;
            }

            entry.Caster = caster;
            entry.FluidSlot = fluidSlot;
            entry.OriginCell = originCell;
            entry.TargetCell = targetCell;
            entry.Radius = Mathf.Max(0.4f, radius);
            entry.Color = color;
            entry.StartTick = startTick;
            entry.ResolveTick = resolveTick;
            entry.Shape = shape;
            entry.IsBoss = isBoss;

            entry.FanCells.Clear();
            if (fanCells != null)
            {
                for (int i = 0; i < fanCells.Count && i < 3; i++)
                {
                    if (fanCells[i].IsValid)
                        entry.FanCells.Add(fanCells[i]);
                }
            }

            if (shape == AetherTelegraphShape.FieldAoE || shape == AetherTelegraphShape.SelfRing || shape == AetherTelegraphShape.BlinkLine)
            {
                if (entry.CachedFieldCells == null)
                    entry.CachedFieldCells = new List<IntVec3>(48);
                if (entry.CachedFieldCenter != targetCell || Mathf.Abs(entry.CachedFieldRadius - entry.Radius) > 0.05f)
                {
                    entry.CachedFieldCells.Clear();
                    foreach (IntVec3 c in GenRadial.RadialCellsAround(targetCell, entry.Radius, useCenter: true))
                    {
                        if (c.InBounds(map))
                            entry.CachedFieldCells.Add(c);
                    }
                    entry.CachedFieldCenter = targetCell;
                    entry.CachedFieldRadius = entry.Radius;
                }
            }
        }

        internal void ClearTelegraph(object owner)
        {
            if (owner != null)
                entries.Remove(owner);
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            RebuildFromActivePawns();
        }

        private void RebuildFromActivePawns()
        {
            entries.Clear();
            var pawns = map?.mapPawns?.AllPawnsSpawned;
            if (pawns == null) return;
            for (int i = 0; i < pawns.Count; i++)
            {
                var hediffs = pawns[i]?.health?.hediffSet?.hediffs;
                if (hediffs == null) continue;
                for (int h = 0; h < hediffs.Count; h++)
                {
                    if (!(hediffs[h] is HediffWithComps hwc)) continue;
                    hwc.TryGetComp<HediffComp_AetherMutant>()?.SyncTelegraphVisual();
                    hwc.TryGetComp<HediffComp_AetherBoss>()?.SyncTelegraphVisual();
                }
            }
        }

        public override void MapComponentDraw()
        {
            base.MapComponentDraw();
            if (Find.CurrentMap != map) return;

            // Render active boss barrier GPU shield domes even when no attack is winding up.
            if (AetherShaderVfx.UseGpu)
            {
                DrawActiveBossBarrierDomes();
            }

            if (entries.Count == 0) return;

            int now = Find.TickManager?.TicksGame ?? 0;
            float layer = AltitudeLayer.MetaOverlays.AltitudeFor();
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 7.5f);

            staleKeys.Clear();
            foreach (var kv in entries)
            {
                AetherTelegraphEntry e = kv.Value;
                if (e.Caster == null || e.Caster.Dead || !e.Caster.Spawned || e.Caster.Map != map || now > e.ResolveTick + 4)
                {
                    staleKeys.Add(kv.Key);
                    continue;
                }

                float total = Mathf.Max(1f, e.ResolveTick - e.StartTick);
                float progress = Mathf.Clamp01((now - e.StartTick) / total);
                float urgent = progress > 0.7f ? 1f : 0f;
                float alpha = Mathf.Lerp(e.IsBoss ? 0.52f : 0.42f, 0.96f, 0.45f * pulse + 0.55f * progress);
                float width = e.IsBoss
                    ? Mathf.Lerp(0.11f, 0.24f, progress + 0.25f * pulse)
                    : Mathf.Lerp(0.06f, 0.13f, progress + 0.2f * pulse);

                Color drawColor = Color.Lerp(e.Color, Color.white, 0.25f * urgent * pulse);
                drawColor.a = alpha;

                Color edgeColor = drawColor;
                edgeColor.a = Mathf.Clamp01(e.IsBoss ? 0.42f + 0.42f * progress : 0.30f + 0.35f * progress);

                Material mat = GetLineMaterial(drawColor);
                Color coreColor = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha * 0.72f));
                Material coreMat = GetLineMaterial(coreColor);
                // Keep ground positions at y = 0 because DrawLineBetween(..., layer, ...) adds Vector3.up * layer itself.
                Vector3 casterPos = e.Caster.DrawPos;
                casterPos.y = 0f;
                Vector3 targetPos = e.TargetCell.ToVector3Shifted();
                targetPos.y = 0f;

                // Layer rich Waylith GPU GLSL 450 shader telegraphs underneath the crisp GenDraw borders.
                AetherShaderVfx.DrawTelegraphShaders(e, casterPos, targetPos, progress, pulse);

                switch (e.Shape)
                {
                    case AetherTelegraphShape.FieldAoE:
                        if (e.CachedFieldCells != null && e.CachedFieldCells.Count > 0)
                            GenDraw.DrawFieldEdges(e.CachedFieldCells, edgeColor);
                        DrawBeamDouble(casterPos, targetPos, layer, mat, coreMat, width);
                        DrawWorldCircle(targetPos, e.Radius, layer, mat, width * 0.9f, 28);
                        DrawWorldCircle(targetPos, Mathf.Max(0.25f, e.Radius * (1f - progress)), layer, coreMat, width * 0.65f, 24);
                        DrawCasterAimPie(casterPos, targetPos, 1f - progress, e.IsBoss ? 52 : 34);
                        break;

                    case AetherTelegraphShape.SelfRing:
                        if (e.CachedFieldCells != null && e.CachedFieldCells.Count > 0)
                            GenDraw.DrawFieldEdges(e.CachedFieldCells, edgeColor);
                        DrawWorldCircle(casterPos, e.Radius, layer, mat, width * 0.95f, 28);
                        DrawWorldCircle(casterPos, Mathf.Max(0.3f, e.Radius * (1f - progress)), layer, coreMat, width * 0.7f, 24);
                        break;

                    case AetherTelegraphShape.FanVolley:
                        DrawCasterAimPie(casterPos, targetPos, 1f - progress, 64);
                        if (e.FanCells.Count > 0)
                        {
                            for (int f = 0; f < e.FanCells.Count; f++)
                            {
                                Vector3 fp = e.FanCells[f].ToVector3Shifted();
                                fp.y = 0f;
                                DrawBeamDouble(casterPos, fp, layer, mat, coreMat, width);
                                DrawWorldCircle(fp, e.Radius, layer, mat, width * 0.8f, 18);
                                DrawWorldCircle(fp, Mathf.Max(0.2f, e.Radius * (1f - progress)), layer, coreMat, width * 0.55f, 14);
                            }
                        }
                        else
                        {
                            DrawBeamDouble(casterPos, targetPos, layer, mat, coreMat, width);
                            DrawWorldCircle(targetPos, e.Radius, layer, mat, width * 0.85f, 18);
                        }
                        break;

                    case AetherTelegraphShape.BlinkLine:
                        DrawBeamDouble(casterPos, targetPos, layer, mat, coreMat, width * 1.1f);
                        if (e.CachedFieldCells != null && e.CachedFieldCells.Count > 0)
                            GenDraw.DrawFieldEdges(e.CachedFieldCells, edgeColor);
                        DrawWorldCircle(targetPos, e.Radius, layer, mat, width * 0.85f, 20);
                        DrawWorldCircle(targetPos, Mathf.Max(0.25f, e.Radius * (1f - progress)), layer, coreMat, width * 0.65f, 18);
                        DrawCasterAimPie(casterPos, targetPos, 1f - progress, 44);
                        break;

                    default: // LineAndCircle
                        DrawBeamDouble(casterPos, targetPos, layer, mat, coreMat, width);
                        tempTileList[0] = e.TargetCell;
                        GenDraw.DrawFieldEdges(tempTileList, edgeColor);
                        DrawWorldCircle(targetPos, e.Radius, layer, mat, width * 0.9f, 18);
                        DrawWorldCircle(targetPos, Mathf.Max(0.2f, e.Radius * (1f - progress)), layer, coreMat, width * 0.6f, 16);
                        DrawCasterAimPie(casterPos, targetPos, 1f - progress, e.IsBoss ? 48 : 34);
                        break;
                }
            }

            for (int i = 0; i < staleKeys.Count; i++)
            {
                entries.Remove(staleKeys[i]);
            }
        }

        private void DrawActiveBossBarrierDomes()
        {
            cachedEvents ??= MapComponent_AetherRealmEvents.For(map);
            if (cachedEvents == null || !cachedEvents.IsRealmMap) return;
            HediffDef barrierDef = AetherRealmsDefCache.BossBarrierHd;
            if (barrierDef == null) return;
            var pawns = map?.mapPawns?.AllPawnsSpawned;
            if (pawns == null) return;
            AetherShaderVfx.ResolvePalette(-1, out _, out Color primary, out Color glow);
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || !p.Spawned) continue;
                if (p.health?.hediffSet?.HasHediff(barrierDef) == true)
                {
                    float diam = Mathf.Max(2.2f, p.BodySize * 1.9f);
                    TorannMagic.Visuals.TM_GpuSkillVfxDirector.TryDrawImmediateShieldDome(
                        p.DrawPos, diam, primary, glow, 0.80f);
                }
            }
        }

        private static void DrawBeamDouble(Vector3 start, Vector3 end, float layer, Material outerMat, Material coreMat, float width)
        {
            if ((end - start).sqrMagnitude < 0.04f) return;
            GenDraw.DrawLineBetween(start, end, layer, outerMat, width * 1.4f);
            GenDraw.DrawLineBetween(start, end, layer + 0.01f, coreMat, width * 0.45f);
        }

        private static void DrawCasterAimPie(Vector3 casterPos, Vector3 targetPos, float remainingFrac, int maxDegrees)
        {
            Vector3 delta = targetPos - casterPos;
            delta.y = 0f;
            if (delta.sqrMagnitude < 0.04f) return;
            int deg = Mathf.Clamp(Mathf.RoundToInt(maxDegrees * Mathf.Clamp01(remainingFrac)), 6, 120);
            GenDraw.DrawAimPieRaw(casterPos, delta.ToAngleFlat(), deg);
        }

        private static void DrawWorldCircle(Vector3 center, float radius, float layer, Material mat, float width, int segments)
        {
            if (radius <= 0.08f || segments < 6) return;
            Vector3 prev = center + new Vector3(radius, 0f, 0f);
            prev.y = 0f;
            float step = (Mathf.PI * 2f) / segments;
            for (int i = 1; i <= segments; i++)
            {
                float a = i * step;
                Vector3 next = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                next.y = 0f;
                GenDraw.DrawLineBetween(prev, next, layer, mat, width);
                prev = next;
            }
        }

        private Material GetLineMaterial(Color color)
        {
            // Quantize slightly so pulsing colors share cached materials instead of allocating per frame.
            int r = Mathf.RoundToInt(color.r * 16f);
            int g = Mathf.RoundToInt(color.g * 16f);
            int b = Mathf.RoundToInt(color.b * 16f);
            int a = Mathf.RoundToInt(color.a * 12f);
            int key = (r << 18) | (g << 12) | (b << 6) | a;
            if (!lineMats.TryGetValue(key, out Material mat) || mat == null)
            {
                Color quantized = new Color(r / 16f, g / 16f, b / 16f, a / 12f);
                mat = MaterialPool.MatFrom(GenDraw.LineTexPath, ShaderDatabase.Transparent, quantized);
                lineMats[key] = mat;
            }
            return mat;
        }
    }
}
