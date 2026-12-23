# ZeepSplitopt

Portable **BepInEx 5 + Harmony** mod for **Zeepkist** (Windows & Linux, zero ZeepSDK dependency) combining a local split-screen **Time Attack** mode with split-screen **performance optimizations** and a built-in profiler.

> **Compatibility:** Built and tested against a specific Zeepkist release running on **Unity 2021.3.10f1** with **BepInEx 5.4.23.6**. Other game versions may require updating Harmony patch targets or reflection field names.

## Features

### Split-Screen Time Attack (`Plugin.cs`)
- Rolling Time Attack round timer in local split-screen (2–4 players, default `180s`, configurable in Settings → General).
- Per-player live run timer and personal best (PB) readout anchored above each player's viewport.
- Automatically hides the mod HUD when paused, in the settings menu, in photo mode, or on the race results screen.
- **Zero-alloc instant reset** when pressing Reset while alive and unfinished:
  - Teleports the car and restores upright `fakeRagdoll` limb poses from spawn snapshots.
  - Snaps `CameraGuideScript` / `CameraGuideFollower` straight forward behind the start line with inertia and smoothing state cleared.
  - Revives broken wheels, clears `DamageCarScript` velocity/collision history, resets monorail/inverted controls/paraglider state, and resets `ReadyToReset` state.
- Full clean respawn when crashed or finished (destroys death camera/unparented character and old ragdoll).
- Incomplete finishes (missing checkpoints) are not recorded as PBs.
- Press **`F9`** to end the current round early; once `TIME'S UP!` finishes finalizing, press your **`Reset`** key or **`F9`** again to open results.
- Automatically clears round state, hides the HUD, restores quality settings, and resets profiler counters on level restart, Pause → Quit, or any scene change.

### Split-Screen Performance Optimizations
- **`LodOptimizerModule.cs`**: Cached, zero-allocation `LODManager.Update` replacement with inline AABB distance checks and dirty-checking for mesh LOD tier and shadow casting mode.
- **`HierarchyPatch.cs`**: Non-allocating recursive replacement for `CustomLOD.GetKidsRecursive` (ported from Optikist's `HierarchyPatches`).
- **`AdaptiveQualityModule.cs` / `AdaptiveQualityPolicy.cs`**: VSync/target-FPS-aware governor that scales `QualitySettings.shadowDistance` and `lodBias` to maintain target FPS during split-screen races and restores vanilla settings when exiting or pausing.

### Deep Performance Profiler (`ProfilerModule.cs`)
- Press **`F10`** during gameplay to log a frame-time, rendering, memory, camera, LOD optimizer, and CPU hotspot snapshot and save it to `BepInEx/SplitScreenProfiler/latest.txt`.

## Building

No game assemblies are included in this repository. Point the build at your Zeepkist installation (with BepInEx 5 installed).

### Linux / macOS
```bash
chmod +x build.sh
./build.sh "/path/to/Zeepkist"
# or:
ZEEPKIST_DIR="/path/to/Zeepkist" ./build.sh
```

### Windows (PowerShell)
```powershell
./build.ps1 -ZeepkistDir "C:\Path\To\Zeepkist"
# or:
$env:ZEEPKIST_DIR = "C:\Path\To\Zeepkist"
./build.ps1
```

Alternatively, create a gitignored `Directory.Build.props.user` file next to `Directory.Build.props`:
```xml
<Project>
  <PropertyGroup>
    <ZeepkistDir>/path/to/Zeepkist</ZeepkistDir>
  </PropertyGroup>
</Project>
```

The compiled plugin is written to `artifacts/SplitScreenTimeAttack.dll`.

## Installation

1. Install **BepInEx 5** into your Zeepkist directory.
2. Copy `artifacts/SplitScreenTimeAttack.dll` into `<Zeepkist>/BepInEx/plugins/`.
3. Launch Zeepkist. Options are exposed under **Settings → General** (*Time Attack Mode*, *Round Duration (sec)*, *Split-Screen Optimizations*, *Adaptive FPS Governor*) and in `BepInEx/config/local.zeepkist.splitscreentimeattack.cfg`.

## Project Structure

- `src/SplitScreen.Core/` — Platform-agnostic adaptive quality governor logic (`netstandard2.0`).
- `src/SplitScreen.Mod/` — BepInEx 5 plugin, Harmony patches, HUD, instant reset, LOD optimizer, and profiler (`net472`).

## Credits

- `HierarchyPatch.cs` is ported from Optikist's `HierarchyPatches`.
