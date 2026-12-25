# ZeepSplitopt Roadmap

Ranked in the recommended build order — balancing fun impact, technical risk, and reusable building blocks (starting with quick visual wins and shared prop-spawning helpers before tackling the full power-up system and ghost replay).

## Planned Features (Ranked Build Order)

### 1. Leader PB Crown *(Visual only, no bonus points)* — **Toggleable**
- Whoever currently holds the fastest PB in the round wears a glowing floating crown above their kart/hat.
- Transfers live the moment someone sets a faster PB (pure bragging rights, zero effect on scoring).
- **Setting:** `Settings → General` → *Leader Crown* (`bool`, default `true`).
- **Why #1:** Tiny scope, instant visual excitement in split-screen, zero physics risk.

### 2. Death Replacement: Spawn a Cat (or Fun Prop) — **Toggleable**
- When a player crashes/dies, spawn a Zeepkist **Cat** (reusing native block `42 - Cats`) where they died instead of (or replacing) their dead carcass.
- Optional prop variety later (cats, tumbleweeds, barrels, etc.).
- **Setting:** `Settings → General` → *Cat On Death* (`bool`, default `false`, with configurable max spawned cap for smooth 4-player FPS).
- **Why #2:** Builds the reusable **in-race prop spawner** helper that we'll immediately reuse for #3 (persistent wreckage) and #5 (power-ups).

### 3. Persistent Chaos Bodies / Wreckage on Reset — **Toggleable**
- Leave behind ragdolls & wrecked karts on *every* reset — including non-lethal fast resets — so tracks pile up with hilarious dead bodies and chaos over the round.
- Can combine cleanly with #2 (spawn a cat pileup instead of corpses!).
- **Setting:** `Settings → General` → *Keep Bodies On Reset* (`bool`, default `false`, with sensible max-body cap for FPS).
- **Why #3:** Quick extension right after #2 using the exact same cap/cleanup lifecycle on level restart & scene change.

### 4. Round Leader Ghost Showdown — **Toggleable**
- Record the current round leader's PB run and spawn a translucent racing ghost on track so everyone is literally chasing the time to beat in real time.
- Updates live whenever someone beats the leader's PB.
- **Setting:** `Settings → General` → *Leader Ghost* (`bool`, default `true`).
- **Why #4:** Huge competitive thrill for Time Attack; moderate effort (position/rotation ring buffer sampled at fixed intervals + lightweight interpolated ghost mesh).

### 5. Mario Kart–Style Respawning Map Power-Ups — **Toggleable**
- Respawning item boxes placed along the track that give players fun, chaotic abilities (triggered with a single button):
  - **Place Cats:** Drop native Zeepkist cats (`42 - Cats`) on the road behind you as bouncing obstacles.
  - **Tumbleweed:** Drop/roll a native tumbleweed (`281 - Tumbleweed Spawner` prop) into the track.
  - **Optional Speed Boost:** On-demand turbo burst (mushroom-style impulse + brief boost particles).
  - **Bouncing High-Velocity Shell:** Fire a projectile forward that keeps a constant high speed and bounces realistically off walls/rails (Green Shell style).
- **Setting:** `Settings → General` → *Power-Ups* (`bool`, default `false`, plus optional per-item toggles later).
- **Why #5:** Biggest feature, made much easier once the prop spawner from #2/#3 is already battle-tested. Includes cleanup on round end/restart and a strict cap on active spawned objects.

### 6. Extra Polish / Nice-to-Haves
- Color swatch preview next to each profile in the Preset Menu.
- Optional countdown warning beep in the final 10 seconds before `FINAL RUN!`.
- Per-item toggles and respawn cooldown tuning for Power-Ups.

---

## Completed
- BepInEx 5 + Harmony compatibility fix for Zeepkist `v2025.02.18` (`LodOptimizerModule.cs` inline LOD/shadow logic).
- Per-player **Name Selector, Popup Preset Menu, and Popup 10×5 Keyboard** with full Rewired KBM/controller isolation and simultaneous multi-player editing.
- Persistent per-name cosmetic profiles (`Color`, `Kart`, `Hat`) using globally unique shelf+ID+prefab keys with `USE` / `SAVE` / `DEL` and in-use protection.
- Crisp procedural button icons (PlayStation Circle/Cross/Square/Triangle, Xbox A/B/X/Y, rounded keycap pills).
- Accurate scoreboard PB matching (`GameMaster.GetResults2` Prefix matched by `playerNum`).
- **`FINAL RUN!` Overtime mode** (no respawns, Reset kills player, waits for everyone to finish/crash) with **FMOD playback** of `finalround.wav` firing 0.5s early.
- Instant respawn resets camera/first-person gates, steering limits, inverted icons, booster/slow/fan/fly states, and stray trails.
