# ZeepSplitopt Roadmap

Ranked in the recommended build order — balancing fun impact, technical risk, and reusable building blocks. Notes include source-verified Zeepkist `v2025.02.18` hooks and gotchas so each feature can be built cleanly on top of the game's own systems.

## Planned Features (Ranked Build Order)

### 1. Leader PB Crown *(Visual only, no bonus points)* — **Toggleable**
- Whoever currently holds the fastest PB in the round wears a glowing floating crown above their kart/hat. Transfers live when beaten (pure bragging rights).
- **Setting:** `Settings → General` → *Leader Crown* (`bool`, default `true`).
- **Implementation notes:**
  - Anchor as a separate unparented upright visual `GameObject` (no collider/rigidbody) tracking `leaderCar.hatParent.position + Vector3.up * offset` when alive (`paragliderHeight = 3.5f` when `currentZeepkistState == 3`, `normalHeight = 2.5f` otherwise), or `leaderCar.characterDamage.topRB.position` when dead.
  - Keep it on layer `0` (Default) — do **not** put it on layer `10` (that hides it from *other* players in FP too). Instead hide it *only* from the leader's own 4 FP cameras (`cam1_bonnet`, `cam1_bumper`, `cam1_static3`, `cam1_lookback`) via `Camera.onPreCull` / `onPostRender` toggling `forceRenderingOff`.

### 2. `FINAL RUN!` Per-Viewport Spectator Camera — **Toggleable**
- Dead/finished players in `FINAL RUN!` can cycle watching surviving racers with cinematic angles (**Chase**, **Trackside LookAt**, **Bonnet**, **Static3**) inside their own viewport while survivors keep racing untouched.
- **Setting:** `Settings → General` → *Final Run Spectator* (`bool`, default `true`).
- **Implementation notes:**
  - Do **not** use `EnableFlyingCamera2` or `master.isPhotoMode` (both are global single-camera and set `Time.timeScale = 0`).
  - Drive `carSetups[deadIdx].theCamera` directly: disable `characterDamage.lookatScript`, `CameraGuideFollower`, and `FastIsZoom`; keep paired `SkyboxCamera` active.
  - Switch `cullingMask` to `target.skyboxCamera.firstPersonMask` when mirroring `cam1_bonnet` (restore `baseCameraMask` otherwise).
  - Read that dead player's own `cc.SteerAction2`, `cc.ArmsUpAction2`, and `cc.BrakeAction2` (`ChangeCamera` / `Cam0..3` are singleplayer-only).
  - Call `PlayerManager.Instance.SetActiveCameraReference(deadIdx, specCam, targetRb)` (pass `null` RB for P2–P4 to avoid doubled FMOD audio).

### 3. Death Replacement: Spawn a Cat *(and future props)* — **Toggleable**
- When a player crashes/dies, spawn a native Zeepkist **Cat** (`42 - Cats`) where they died instead of their dead ragdoll.
- **Setting:** `Settings → General` → *Cat On Death* (`bool`, default `false`, capped for FPS).
- **Implementation notes:**
  - Prefix `DamageCharacterScript.CreateRagdoll` returning `false` (skip finish-line deaths if unwanted by checking `ReadyToReset.finished`).
  - Look up prefab via `PlayerManager.Instance.loader.globalBlockList.blocks[42].GetComponentInChildren<SpawnAnimals>(true).catPrefab`.
  - Assign `AnimalController.master = master`, copy `rb.velocity`, redirect `lookatScript.target = cat.front.transform`, add `DestroyOnRestart`, and actively `Destroy()` retired cats in a capped ring buffer (so `AnimalController.OnDestroy` disposes its persistent `NativeArray`s).

### 4. Persistent Chaos Bodies / Wreckage on Reset — **Toggleable**
- Leave behind ragdolls & wrecked karts on *every* reset — including non-lethal fast resets — so tracks fill with pileups over the round.
- **Setting:** `Settings → General` → *Keep Bodies On Reset* (`bool`, default `false`, capped for FPS).
- **Implementation notes:**
  - **Never** `Instantiate(setupCar.gameObject)` (duplicates cameras, `TopSphereMan`, FMOD rolling noise, etc.).
  - Build a stripped visual-only wreck shell (single root `Rigidbody` named `"Wreck_P#"`, colliders on layer `13 "Debris"`, untagged, zero trigger/camera/damage scripts) + baked/cloned driver mesh.
  - Clear or ignore collisions inside a 4–5m radius around spawn points so wrecks don't launch newly respawned cars.

### 5. Round Leader Ghost Showdown — **Toggleable**
- Record the current round leader's PB run and spawn a translucent racing ghost on track so everyone chases the time to beat in real time.
- **Setting:** `Settings → General` → *Leader Ghost* (`bool`, default `true`).
- **Implementation notes:**
  - Zeepkist's built-in `BadReplay`/`NetworkedZeepkistGhost` are unusable offline; use a pre-allocated flat `struct GhostFrame[]` ring buffer (20–30 Hz, zero GC).
  - Visual via `PlayerManager.Instance.photoZeepkist.spawner.zeepkistGhostPrefab.ghostModel` (`DoCarSetup(..., false, true, true)` only when leader changes), cloned translucent material assigned once, `ShadowCastingMode.Off`.
  - Either run one global looping pace ghost or per-player synced ghosts toggled via `Camera.onPreCull` / `onPostRender`.

### 6. Mario Kart–Style Respawning Map Power-Ups — **Toggleable**
- Auto-placed respawning item boxes along the track (anchored off enabled non-finish `BlockTriggerFinishOrCheckpoint` gates inside `levelHolder.transform`, snapped to road via `New_CustomWheel.layerMask` raycasts):
  - **Place Cats:** Spawn `42 - Cats` behind you.
  - **Tumbleweed:** Spawn `281 - Tumbleweed Spawner` `ObjectShooter.prefab` (never call `ObjectShooter.LoadProperties()` on the prefab!).
  - **Optional Speed Boost:** Mushroom burst via `BoosterFirePointer.Update` prefix + temporary `MaxSpeed.maxSpeed` raise (like `Slipstream.cs`).
  - **Bouncing High-Velocity Shell:** Zero-friction `bounciness=1` `PhysicMaterial` + constant-speed horizontal reflection + short downward hover raycast + `extendedTags` (`dont_trash = true`, `ignore_edgeBugCheck = true`) + trigger hit applying `VelocityChange` / `KillCharacter`.
- **Setting:** `Settings → General` → *Power-Ups* (`bool`, default `false`, plus optional per-item toggles).

### 7. Extra Polish / Nice-to-Haves
- Color swatch preview next to each profile in the Preset Menu.
- Optional countdown warning beep in the final 10 seconds before `FINAL RUN!`.
- Per-item toggles and respawn cooldown tuning for Power-Ups.

---

## Completed
- BepInEx 5 + Harmony compatibility fix for Zeepkist `v2025.02.18` (`LodOptimizerModule.cs` inline LOD/shadow logic).
- Per-player **Name Selector, Popup Preset Menu, and Popup 10×5 Keyboard** with full Rewired KBM/controller isolation and simultaneous multi-player editing.
- Persistent per-name cosmetic profiles (`Color`, `Kart`, `Hat`) using unique `shelf#itemID#prefabName` keys + index fallback, `USE` / `SAVE` / `DEL`, and in-use lock protection.
- Crisp procedural button icons (PlayStation Circle/Cross/Square/Triangle, Xbox A/B/X/Y, rounded keycap pills).
- Accurate scoreboard PB matching (`GameMaster.GetResults2` prefix matched by `playerNum`, double-run guard).
- **`FINAL RUN!` Overtime mode** (no respawns, Reset kills player with full UI cleanup, waits for everyone) with **FMOD playback** of `finalround.wav` 0.5s early.
- **Core Stability & Perf Audit Pass** (`StabilityModule.cs`): `New_CustomWheel.GetCurrentSurface()` GC leak fix, `Fan.stayingColliders` teleport detach, `BlockTriggerKillZeepkist` glow clearing, `DamageCarScript`/`AntiRoll` coroutine stops, `RotateDragOnBrake`/`MaxSpeed`/`Slipstream`/wheel/steering/skidmark/particle/spark/FixedJoint/`FastIsZoom`/camera instant-respawn resets, `CPpanel`/`CPimage` restore, and `SpeedDisplay` split-screen `PlayerNumber` transpiler fix.
