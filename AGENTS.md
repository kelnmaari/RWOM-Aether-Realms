# AGENTS.md — RWoM: Aether Realms (`RWOM-Aether-Realms`)

Contributor and AI-agent guide for developing **RWoM: Aether Realms** on **RimWorld 1.7 (.NET 10)**.

## 1. Architecture

Add-on introducing pocket Aether Realms, rift gates, realm bosses/mutants, telegraphs, and custom shaders:

- **World & map generation:** `AetherRealmProfiles.cs`, `GenStep_AetherRealm.cs`, `GameCondition_AetherRealmAtmosphere.cs`.
- **Buildings & pipe feeds:** `Building_AetherRiftGate.cs`, `Building_AetherCrystalOutcrop.cs`, `Building_AetherReliquary.cs`, `CompAetherRiftFeed.cs` (`IAetherPipeConsumer`).
- **Events & combat:** `MapComponent_AetherRealmEvents.cs`, `MapComponent_AetherTelegraphs.cs`, `HediffComp_AetherBoss.cs`, `HediffComp_AetherMutant.cs`, `AetherSkillUtility.cs`.
- **Visuals & caching:** `AetherRealmsDefCache.cs`, `AetherShaderVfx.cs`, `MutantVisualPatches.cs`.
- **Settings & startup:** `AetherRealmsModSettings.cs`, `AetherRealmsStartup.cs`.

## 2. Performance rules

Pocket maps amplify tick and VFX costs because they run simultaneously with the colony map:

- **Cache all Defs in `AetherRealmsDefCache.cs`** — never call `DefDatabase<T>.GetNamedSilentFail` inside ticks, telegraphs, or rendering.
- **Throttle `MapComponentTick`** in `MapComponent_AetherRealmEvents` and `MapComponent_AetherTelegraphs`: avoid iterating `map.listerThings.AllThings` or allocating `List<Pawn>` every tick. Use indexed `for` loops over `map.mapPawns.AllPawnsSpawned` or maintained registries.
- **Guard VFX & shaders for headless runs:** check `UnityData.IsInMainThread` / null shaders/materials before creating GPU assets so map/component logic never crashes in headless tests or dedicated/stubbed environments.
- **Bound active telegraphs & spawns:** cap simultaneous telegraphs, outcrops, and mutant spawns so long-running realms cannot degrade colony TPS.
- **Log once on repeating errors** via `Log.ErrorOnce` with `GenText.StableStringHash(...)`.

## 3. Save & lifecycle invariants

- Clean up references when a pocket realm map is unloaded or destroyed — never retain dead `Map` or `Pawn` objects in static fields.
- Keep `Scribe` field names stable for rift links, realm profiles, boss states, and active telegraphs; default missing fields cleanly when loading older saves.
- Follow the `IAetherPipeConsumer` contract in `CompAetherRiftFeed.cs` (exact clamped accepted units, side-effect-free `CanAcceptFromPipe`).

## 4. Building & headless testing

Build with outputs outside the repository:

```powershell
dotnet build Source/TorannMagic.AetherRealms/TorannMagic.AetherRealms.csproj -c Release `
  "-p:GameDir=<RimWorldDir>" `
  "-p:HarmonyPath=<Harmony17AssembliesDir>/0Harmony.dll" `
  "-p:ModAssemblyPath=<TorannMagicDll>" `
  "-p:CoreAssemblyPath=<TorannMagicCoreDll>" `
  "-p:OutputPath=<OutDir>/realms/out/" `
  "-p:BaseIntermediateOutputPath=<OutDir>/realms/obj/" `
  -p:NuGetAudit=false
```

**Headless verification:**
- Build against `TorannMagic.dll` and `TorannMagic.Core.dll` and verify zero compiler errors.
- Validate XML syntax for every modified file in `v1.7/Defs/` and `v1.7/Patches/` (`[xml](Get-Content -Raw <file>)`).
- For headless logic tests (profile selection, rift energy math, `Scribe` round-trips, telegraph expiration), compile a small `net10.0` driver referencing `Assembly-CSharp.dll` + `UnityStubs.dll` + your built DLL, and set `COMPlus_JitNoInline=1` and `COMPlus_TieredCompilation=0` when installing temporary Harmony patches.
- **In-game check:** open a rift gate, generate a realm, fight a boss/mutant encounter, save & reload inside the realm, return, destroy/close the realm, and verify TPS (Dubs Performance Analyzer) + clean `Player.log`.

## 5. Hygiene

- Never delete or overwrite `About/PublishedFileId.txt` (ASCII, no BOM).
- Keep `obj/` and `bin/` untracked.
- Only bump `modVersion` in `About/About.xml` when preparing a release.
