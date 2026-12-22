using RimWorld;
using TorannMagic.AetherFlow;
using TorannMagic.Visuals;
using UnityEngine;
using Verse;

namespace TorannMagic.AetherRealms
{
    /// <summary>
    /// Maps Aether Realm aspects to TorannMagic Waylith GPU GLSL 450 shader palettes,
    /// beams, zones, domes, and bespoke spell impact geometries.
    /// Automatically respects the player's Classic / Enhanced / Ultra VFX quality setting.
    /// </summary>
    internal static class AetherShaderVfx
    {
        public static bool UseGpu => TM_WaylithShaderEngine.UseGpuShaders;

        public static void ResolvePalette(int fluidSlot, out TM_VisualSchool school, out Color primary, out Color glow)
        {
            switch (fluidSlot)
            {
                case TMAetherImpurityRegistry.SlotAnimaGrace:
                    school = TM_VisualSchool.Nature;
                    primary = new Color(0.22f, 0.88f, 0.66f);
                    glow = new Color(0.68f, 1.00f, 0.86f);
                    break;

                case TMAetherImpurityRegistry.SlotWildSurge:
                    school = TM_VisualSchool.Lightning;
                    primary = new Color(0.76f, 0.34f, 1.00f);
                    glow = new Color(0.95f, 0.72f, 1.00f);
                    break;

                case TMAetherImpurityRegistry.SlotNecrotic:
                    school = TM_VisualSchool.Shadow;
                    primary = new Color(0.32f, 0.82f, 0.34f);
                    glow = new Color(0.72f, 1.00f, 0.42f);
                    break;

                case TMAetherImpurityRegistry.SlotVoidHaze:
                    school = TM_VisualSchool.Shadow;
                    primary = new Color(0.90f, 0.20f, 0.42f);
                    glow = new Color(1.00f, 0.56f, 0.78f);
                    break;

                default: // Pure Mana
                    school = TM_VisualSchool.Arcane;
                    primary = new Color(0.30f, 0.78f, 1.00f);
                    glow = new Color(0.78f, 0.96f, 1.00f);
                    break;
            }
        }

        public static void DrawTelegraphShaders(
            AetherTelegraphEntry e,
            Vector3 casterPos,
            Vector3 targetPos,
            float progress,
            float pulse)
        {
            if (!UseGpu) return;

            ResolvePalette(e.FluidSlot, out TM_VisualSchool school, out Color primary, out Color glow);
            float t = Time.realtimeSinceStartup;
            float agePreview = 0.22f + progress * 0.45f;
            float beamWidth = e.IsBoss ? Mathf.Lerp(0.30f, 0.55f, progress) : Mathf.Lerp(0.18f, 0.30f, progress);
            float alpha = Mathf.Lerp(0.45f, 0.92f, 0.4f * pulse + 0.6f * progress);
            int seed = (e.Caster?.thingIDNumber ?? 17) + (e.FluidSlot + 2) * 13;

            switch (e.Shape)
            {
                case AetherTelegraphShape.FanVolley:
                {
                    if (e.FanCells.Count > 0)
                    {
                        for (int i = 0; i < e.FanCells.Count; i++)
                        {
                            Vector3 fp = e.FanCells[i].ToVector3Shifted();
                            fp.y = 0f;
                            TM_GpuSkillVfxDirector.TryDrawImmediateBeam(
                                casterPos, fp, agePreview, 1.4f, beamWidth,
                                skyPillar: false, school, rank: 2, primary, glow, seed + i * 7);
                            TM_GpuSkillVfxDirector.TryDrawImmediateZone(
                                fp, e.Radius, TM_GpuZoneMode.RadiantTotemNode, 1.6f,
                                primary, glow, alpha * 0.85f, underPawns: true, timeOffset: i * 0.4f);
                        }
                    }
                    else
                    {
                        TM_GpuSkillVfxDirector.TryDrawImmediateBeam(
                            casterPos, targetPos, agePreview, 1.4f, beamWidth,
                            skyPillar: false, school, rank: 2, primary, glow, seed);
                    }
                    break;
                }

                case AetherTelegraphShape.FieldAoE:
                {
                    TM_GpuZoneMode zoneMode = e.FluidSlot == TMAetherImpurityRegistry.SlotVoidHaze
                        ? TM_GpuZoneMode.ChronoGravityDome
                        : TM_GpuZoneMode.BillowingShroudCloud;
                    TM_GpuSkillVfxDirector.TryDrawImmediateZone(
                        targetPos, e.Radius, zoneMode, e.IsBoss ? 2.2f : 1.1f,
                        primary, glow, alpha * 0.72f, underPawns: true);
                    TM_GpuSkillVfxDirector.TryDrawImmediateZone(
                        targetPos, Mathf.Max(0.45f, e.Radius * (1f - progress * 0.78f)),
                        TM_GpuZoneMode.RadiantTotemNode, 1.5f,
                        primary, glow, alpha * 0.75f, underPawns: true, timeOffset: 1.3f);
                    TM_GpuSkillVfxDirector.TryDrawImmediateBeam(
                        casterPos, targetPos, agePreview, 1.5f, beamWidth * 0.85f,
                        skyPillar: false, school, rank: e.IsBoss ? 2 : 1, primary, glow, seed,
                        explicitMode: e.FluidSlot == TMAetherImpurityRegistry.SlotNecrotic ? 2f : -1f);
                    break;
                }

                case AetherTelegraphShape.SelfRing:
                {
                    TM_GpuZoneMode selfMode = e.FluidSlot switch
                    {
                        TMAetherImpurityRegistry.SlotAnimaGrace => TM_GpuZoneMode.RadiantTotemNode,
                        TMAetherImpurityRegistry.SlotVoidHaze => TM_GpuZoneMode.ChronoGravityDome,
                        TMAetherImpurityRegistry.SlotWildSurge => TM_GpuZoneMode.SwirlingStormVortex,
                        _ => TM_GpuZoneMode.ShieldDome
                    };
                    TM_GpuSkillVfxDirector.TryDrawImmediateZone(
                        casterPos, e.Radius, selfMode, 2.2f,
                        primary, glow, alpha * 0.82f, underPawns: selfMode != TM_GpuZoneMode.ShieldDome);
                    break;
                }

                case AetherTelegraphShape.BlinkLine:
                {
                    bool isWild = e.FluidSlot == TMAetherImpurityRegistry.SlotWildSurge;
                    TM_GpuSkillVfxDirector.TryDrawImmediateBeam(
                        casterPos, targetPos, agePreview, 1.4f, beamWidth * 1.15f,
                        skyPillar: false, school, rank: 2, primary, glow, seed,
                        explicitMode: isWild ? 3f : 2f); // forked lightning for Chimera, braided void tether for Devourer
                    TM_GpuSkillVfxDirector.TryDrawImmediateZone(
                        targetPos, e.Radius,
                        isWild ? TM_GpuZoneMode.SwirlingStormVortex : TM_GpuZoneMode.DimensionalPortalVortex,
                        2.1f, primary, glow, alpha * 0.90f, underPawns: true, timeOffset: t * 0.1f);
                    break;
                }

                default: // Minor mutant LineAndCircle
                {
                    bool isWild = e.FluidSlot == TMAetherImpurityRegistry.SlotWildSurge;
                    TM_GpuSkillVfxDirector.TryDrawImmediateBeam(
                        casterPos, targetPos, agePreview, 1.2f, beamWidth,
                        skyPillar: false, school, rank: 1, primary, glow, seed,
                        explicitMode: isWild ? 3f : -1f);
                    TM_GpuSkillVfxDirector.TryDrawImmediateZone(
                        targetPos, e.Radius,
                        e.FluidSlot == TMAetherImpurityRegistry.SlotVoidHaze
                            ? TM_GpuZoneMode.ChronoGravityDome
                            : TM_GpuZoneMode.RadiantTotemNode,
                        1.0f, primary, glow, alpha * 0.80f, underPawns: true);
                    break;
                }
            }
        }

        public static void SpawnMinorCastImpact(Map map, int fluidSlot, Vector3 casterPos, Vector3 targetPos, bool isSplit)
        {
            if (map == null || !UseGpu) return;
            ResolvePalette(fluidSlot, out TM_VisualSchool school, out Color primary, out Color glow);
            float scale = isSplit ? 0.72f : 1.0f;
            float dirDeg = Mathf.Atan2(targetPos.x - casterPos.x, targetPos.z - casterPos.z) * Mathf.Rad2Deg;

            switch (fluidSlot)
            {
                case TMAetherImpurityRegistry.SlotAnimaGrace:
                    TM_GpuSkillVfxDirector.SpawnBeam(map, casterPos, targetPos, 0.34f, 0.38f * scale, school, 1, primary, glow, soulTether: true);
                    TM_GpuSkillVfxDirector.SpawnPlume(map, targetPos, 1.55f * scale, 0.70f, school, primary, glow, 0.85f, false, TM_GpuImpactMode.RadiantLotusBloom, dirDeg, 6f, 1f);
                    break;

                case TMAetherImpurityRegistry.SlotWildSurge:
                    TM_GpuSkillVfxDirector.SpawnLightningDischarge(map, casterPos, targetPos, isSplit ? 0 : 1, primary, glow, includeSkyThunderbolt: false, includeCasterArc: true, craterRadius: 1.45f * scale);
                    break;

                case TMAetherImpurityRegistry.SlotNecrotic:
                    TM_GpuSkillVfxDirector.SpawnBeam(map, casterPos, targetPos, 0.32f, 0.36f * scale, school, 1, primary, glow, soulTether: true);
                    TM_GpuSkillVfxDirector.SpawnPlume(map, targetPos, 1.75f * scale, 0.80f, school, primary, glow, 0.85f, false, TM_GpuImpactMode.ContractingHexClaw, dirDeg, 5f, -1f);
                    break;

                case TMAetherImpurityRegistry.SlotVoidHaze:
                    TM_GpuSkillVfxDirector.SpawnBeam(map, casterPos, targetPos, 0.34f, 0.38f * scale, school, 1, primary, glow);
                    TM_GpuSkillVfxDirector.SpawnPlume(map, targetPos, 1.75f * scale, 0.80f, school, primary, glow, 0.85f, false, TM_GpuImpactMode.AbyssalFearShockwave, dirDeg, 6f, 1f);
                    break;

                default: // Pure Mana
                    TM_GpuSkillVfxDirector.SpawnBeam(map, casterPos, targetPos, 0.34f, 0.42f * scale, school, 1, primary, glow);
                    TM_GpuSkillVfxDirector.SpawnPlume(map, targetPos, 1.55f * scale, 0.68f, school, primary, glow, 0.90f, false, TM_GpuImpactMode.CrystalEarthSpikes, dirDeg, 6f, 1f);
                    break;
            }
        }

        public static void SpawnBossPrimaryImpact(Map map, int fluidSlot, Vector3 casterPos, Vector3 targetPos, float radius)
        {
            if (map == null || !UseGpu) return;
            ResolvePalette(fluidSlot, out TM_VisualSchool school, out Color primary, out Color glow);
            float dirDeg = Mathf.Atan2(targetPos.x - casterPos.x, targetPos.z - casterPos.z) * Mathf.Rad2Deg;

            switch (fluidSlot)
            {
                case TMAetherImpurityRegistry.SlotAnimaGrace: // Spore Bloom
                    TM_GpuSkillVfxDirector.SpawnPlume(map, targetPos, radius * 1.15f, 1.45f, school, primary, glow, 1.0f, false, TM_GpuImpactMode.VerdantRainCanopy, dirDeg, 8f, 1f);
                    TM_GpuSkillVfxDirector.SpawnPersistentZone(map, targetPos, radius, 4.0f, TM_GpuZoneMode.BillowingShroudCloud, 2.0f, primary, glow, 0.72f, underPawns: true);
                    break;

                case TMAetherImpurityRegistry.SlotWildSurge: // Chain Surge (called per bounce too)
                    TM_GpuSkillVfxDirector.SpawnLightningDischarge(map, casterPos, targetPos, 2, primary, glow, includeSkyThunderbolt: true, includeCasterArc: true, craterRadius: radius * 1.1f);
                    break;

                case TMAetherImpurityRegistry.SlotNecrotic: // Miasma Wave
                    TM_GpuSkillVfxDirector.SpawnPlume(map, targetPos, radius * 1.15f, 1.40f, school, primary, glow, 1.05f, false, TM_GpuImpactMode.ContractingHexClaw, dirDeg, 6f, -1.2f);
                    TM_GpuSkillVfxDirector.SpawnPersistentZone(map, targetPos, radius, 4.5f, TM_GpuZoneMode.BillowingShroudCloud, 2.4f, primary, glow, 0.80f, underPawns: true);
                    TM_GpuSkillVfxDirector.SpawnEjecta(map, targetPos, radius * 0.65f, school, primary, glow, 2);
                    break;

                case TMAetherImpurityRegistry.SlotVoidHaze: // Distortion Pulse
                    TM_GpuSkillVfxDirector.SpawnPlume(map, casterPos, radius * 1.15f, 1.35f, school, primary, glow, 1.10f, true, TM_GpuImpactMode.AbyssalFearShockwave, dirDeg, 8f, 1.4f);
                    TM_GpuSkillVfxDirector.SpawnPlume(map, casterPos, radius * 0.75f, 1.10f, school, primary, glow, 0.95f, false, TM_GpuImpactMode.DimensionalRift, dirDeg, 4f, -1f);
                    break;

                default: // Pure Mana — Prismatic Volley bolt
                    TM_GpuSkillVfxDirector.SpawnBeam(map, casterPos, targetPos, 0.52f, 0.68f, school, 2, primary, glow);
                    TM_GpuSkillVfxDirector.SpawnPlume(map, targetPos, radius * 1.2f, 0.95f, school, primary, glow, 1.0f, false, TM_GpuImpactMode.CrystalEarthSpikes, dirDeg, 6f, 1f);
                    TM_GpuSkillVfxDirector.SpawnEjecta(map, targetPos, 1.2f, school, primary, glow, 2);
                    break;
            }
        }

        public static void SpawnBossSecondaryImpact(Map map, int fluidSlot, Vector3 originPos, Vector3 destPos, float radius)
        {
            if (map == null || !UseGpu) return;
            ResolvePalette(fluidSlot, out TM_VisualSchool school, out Color primary, out Color glow);

            switch (fluidSlot)
            {
                case TMAetherImpurityRegistry.SlotAnimaGrace: // Grove Symbiosis
                    TM_GpuSkillVfxDirector.SpawnPlume(map, originPos, radius * 0.95f, 1.35f, school, primary, glow, 1.0f, false, TM_GpuImpactMode.RadiantLotusBloom, 0f, 8f, 1f);
                    break;

                case TMAetherImpurityRegistry.SlotWildSurge: // Tempest Lunge
                    TM_GpuSkillVfxDirector.SpawnBeam(map, originPos, destPos, 0.45f, 0.85f, school, 2, primary, glow, forkedLightning: true);
                    TM_GpuSkillVfxDirector.SpawnLightningDischarge(map, originPos, destPos, 2, primary, glow, includeSkyThunderbolt: false, includeCasterArc: false, craterRadius: radius);
                    break;

                case TMAetherImpurityRegistry.SlotNecrotic: // Carrion Harvest
                    TM_GpuSkillVfxDirector.SpawnPlume(map, destPos, radius * 1.2f, 1.45f, school, primary, glow, 1.1f, false, TM_GpuImpactMode.NecroCryptAwaken, 0f, 6f, 1f);
                    TM_GpuSkillVfxDirector.SpawnPlume(map, destPos, radius * 0.95f, 1.05f, school, primary, glow, 0.9f, true, TM_GpuImpactMode.ExplosivePlume, 0f, 6f, -1f);
                    break;

                case TMAetherImpurityRegistry.SlotVoidHaze: // Void Blink
                    TM_GpuSkillVfxDirector.SpawnPlume(map, originPos, 2.2f, 0.95f, school, primary, glow, 1.0f, false, TM_GpuImpactMode.DimensionalRift, 0f, 4f, -1f);
                    TM_GpuSkillVfxDirector.SpawnPlume(map, destPos, 2.6f, 1.05f, school, primary, glow, 1.05f, false, TM_GpuImpactMode.DimensionalRift, 0f, 4f, 1f);
                    TM_GpuSkillVfxDirector.SpawnBeam(map, originPos, destPos, 0.42f, 0.55f, school, 2, primary, glow, soulTether: true);
                    break;

                default: // Pure Mana — Aether Barrier activation burst
                    TM_GpuSkillVfxDirector.SpawnPlume(map, originPos, radius * 1.15f, 1.15f, school, primary, glow, 1.0f, false, TM_GpuImpactMode.TemporalSonicRipple, 0f, 8f, 1f);
                    break;
            }
        }

        public static void SpawnPortalStabilizingPulse(Map map, int fluidSlot, Vector3 portalPos, float progress)
        {
            if (map == null || !UseGpu) return;
            ResolvePalette(fluidSlot, out _, out Color primary, out Color glow);
            float radius = Mathf.Lerp(2.1f, 3.8f, Mathf.Clamp01(progress));
            TM_GpuSkillVfxDirector.SpawnPersistentZone(
                map, portalPos, radius, 1.6f, TM_GpuZoneMode.DimensionalPortalVortex,
                1.4f + progress * 1.2f, primary, glow, Mathf.Lerp(0.45f, 0.88f, progress), underPawns: true);
        }

        public static void SpawnTeleportTelegraph(Map map, int fluidSlot, Vector3 destPos)
        {
            if (map == null) return;
            ResolvePalette(fluidSlot, out TM_VisualSchool school, out Color primary, out Color glow);
            if (UseGpu)
            {
                TM_GpuSkillVfxDirector.SpawnPersistentZone(
                    map, destPos, 1.25f, 0.60f, TM_GpuZoneMode.DimensionalPortalVortex,
                    2.2f, primary, glow, 0.62f, underPawns: true);
                TM_GpuSkillVfxDirector.SpawnPlume(
                    map, destPos, 1.15f, 0.50f, school, primary, glow, 0.65f,
                    false, TM_GpuImpactMode.DimensionalRift, 0f, 4f, -0.9f);
            }
            if (destPos.ToIntVec3().InBounds(map))
            {
                FleckMaker.ThrowDustPuffThick(destPos, map, 0.9f, primary);
            }
        }

        public static void SpawnTeleportArrivalBurst(Map map, int fluidSlot, Vector3 portalPos, Vector3 destPos)
        {
            if (map == null) return;
            ResolvePalette(fluidSlot, out TM_VisualSchool school, out Color primary, out Color glow);
            if (UseGpu)
            {
                TM_GpuSkillVfxDirector.SpawnBeam(map, portalPos, destPos, 0.28f, 0.26f, school, 1, primary, glow, soulTether: true);
                TM_GpuSkillVfxDirector.SpawnPlume(
                    map, destPos, 1.45f, 0.78f, school, primary, glow, 0.78f,
                    false, TM_GpuImpactMode.DimensionalRift, 0f, 4f, 1.1f);
                TM_GpuSkillVfxDirector.SpawnPlume(
                    map, destPos, 1.75f, 0.72f, school, primary, glow, 0.65f,
                    false, TM_GpuImpactMode.TemporalSonicRipple, 0f, 8f, 1.0f);
            }
            if (destPos.ToIntVec3().InBounds(map))
            {
                FleckMaker.ThrowLightningGlow(destPos, map, 1.05f);
                FleckMaker.ThrowMicroSparks(destPos, map);
                FleckMaker.ThrowDustPuffThick(destPos, map, 1.2f, primary);
            }
        }

        public static void SpawnReliquaryUnlockBurst(Map map, int fluidSlot, Vector3 pos)
        {
            if (map == null) return;
            ResolvePalette(fluidSlot, out TM_VisualSchool school, out Color primary, out Color glow);
            if (UseGpu)
            {
                TM_GpuSkillVfxDirector.SpawnPlume(map, pos, 3.6f, 1.4f, school, new Color(1f, 0.82f, 0.32f), glow, 1.15f, true, TM_GpuImpactMode.RadiantLotusBloom, 0f, 8f, 1.2f);
                TM_GpuSkillVfxDirector.SpawnPlume(map, pos, 4.0f, 1.1f, school, primary, glow, 1.0f, false, TM_GpuImpactMode.TemporalSonicRipple, 0f, 10f, 1.0f);
            }
            if (pos.ToIntVec3().InBounds(map))
            {
                FleckMaker.ThrowLightningGlow(pos, map, 2.4f);
                FleckMaker.ThrowDustPuffThick(pos, map, 1.8f, new Color(1f, 0.86f, 0.42f));
            }
        }
    }
}
