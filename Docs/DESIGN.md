# GameJam2026 design record

Everything decided so far on design and mechanics, so a fresh session can clear context and carry on. Written 2026-12-06 from Docs/Board.md, Docs/Mechanics/*.md, the Player scripts and the serialized values on Player.prefab and the config assets. Where the board and the code disagree, the code wins and the difference is noted ("Board vs code"). Detail lives in the per-mechanic specs under Docs/Mechanics/; this file is the index and the decision log. Nothing here is play-tested unless it says so: Lewis does all playtesting and acceptance.

Ticket ids: JAM-nnn rows in Docs/Board.md. Values quoted are the serialized (prefab or asset) values at the 1.3x character scale unless marked "code default".

---

## 1. Snapshot

**The game.** A third-person traversal-and-combat game in a jungle. You play the Canopy Scout, a jungle expedition explorer who climbs ledges, shimmies, vaults, wall-runs, swings and climbs ropes, rolls out of long falls and fights with a knife. The producer's first milestone (Docs/PRODUCTION.md) is a build a stranger can play start to finish: one action, one obstacle, one consequence, one restart. There is a tutorial course on the first path (river crossing by rope, then a wall-run chasm) and no enemies wired yet (the golem and monkey models exist, see 5).

**Entry scene.** `Assets/_Game/Scenes/GAB_THIS_IS_THE_CONCEPT_MAP_USE_THIS_ONE_YOU_CUNT.unity`, the concept map by mateomaj (branch map-layout-concept, merged in 348ab4d, his TerrainData taken as newest). It already contains our integration (Player, Cinemachine rig, fog, ambience, WorldStreaming, far clip 800) and is first in the build list (JAM-052 superseded, 3983e1f). `Jungle_Map_Main.unity` is Gab's regenerated version and is unused. Other scenes: CharacterTest (movement and rope test course, wall-run course), RopeDev (rope test), plus 57 additive chunk scenes in `Assets/_Game/Scenes/Jungle_Chunks/`.

**Engine.** Unity 6000.6.12f1 (ProjectSettings/ProjectVersion.txt), URP 17.6.0, Input System 1.20.0, Cinemachine 6.6.0 (Packages/manifest.json). The Scenario skill family is written for 6000.3 / URP 17.3, so adapt version-dependent APIs.

**Git.** Work happens on `lewis/unity-scene-work` and is pushed to `main` (fast-forward) only when Lewis authorises it, after a clean console and an LFS check (backups, Screenshots and AgentScripts are excluded). Gab (Gabv05) pushes the map, models and animations from his own clone and merges arrive as merge commits. First-push checks (rights, LFS, fresh-clone open) are in Docs/PRODUCTION.md. At the time of writing, uncommitted work in the tree is the JAM-063 rope-feel edit (Rope scripts, RopeSwingConfig, PlayerAudioCues, AudioSetup, Board, RopeSwing.md) and the untracked AgentScripts folder.

---

## 2. Character

**Model.** Canopy Scout "V2" (JAM-014 first pass, JAM-018 V2): a Character Creator 4 (CC4) "Female" base rig dressed with jacket, top, trousers, gloves, boots, belt, pouches, rope, hat and Lewis's hair import. LOD0 52,511 tris, one material, 2K BaseColor/Normal/AO/MetallicSmoothness, 142 bones, Humanoid avatar, 1.868 m before scaling. Files: `Assets/_Game/Art/Models/CanopyScoutV2/`, `Assets/_Game/Prefabs/Player.prefab` (Visual child), source `SourceArt/Blender/CanopyScoutV2.blend`. Fallbacks via menu `GameJam/Player/Visual -> ...` (Adventurer, Scout V1). The Adventurer was only a test character (JAM-006). The old retarget route (JAM-018 retarget) was replaced by remaking every clip on the Scout's own rig (Lewis: "just remake the animations", JAM-019).

**1.3x scale (JAM-043, Lewis).** The character is uniformly 1.3x bigger. How it is handled:
- `Visual` child scale is 1.3; `PlayerController.CharacterScale` reads `visual.lossyScale.y`. Anything that converts clip metres to world metres multiplies by it (strafe speeds, StrafeX/Y, etc).
- CharacterController: height 2.34, radius 0.52, step offset 0.52, slope limit 50.
- Every metre-based tunable on the configs and modules was multiplied by 1.3 (walk 4 to 5.2, sprint 7 to 9.1, ledge band 1.8-3.2 to 2.34-4.16, vault 0.6-1.1 to 0.78-1.43, wall-run entry speed 4.5 to 5.85, camera radius 4.5 to 5.85, and so on). Specs in Docs/Mechanics quote the pre-scale numbers; use the prefab values below.
- Dust size scale `sizeScale` 1.3 (SurfaceFxConfig).

**Camera.** Cinemachine 3 `CinemachineCamera` with `CinemachineOrbitalFollow` plus `CinemachineRotationComposer`, driven by `PlayerCameraRig` (Update, before the Brain). One camera in the scene. Values (scene and `Assets/_Game/Prefabs/PlayerCameraConfig.asset`):

| Setting | Value |
|---|---|
| Orbital radius | 5.85 (orbits: top r2.6 h6.5, centre r5.2 h2.925, bottom r3.25 h0.13) |
| Position damping | x 0.12, y 0.25, z 0.12; rotation composer damping x 0.15, y 0.25 |
| Pitch range / start | -20 to 65 / 18 degrees |
| Mouse / gamepad sensitivity | 0.12 / 160; invert Y off; auto-recenter off; cursor locked at start |
| Obstacle avoidance | on, camera radius 0.325, minimum distance from target 0.26 |
| Lens | FOV 60, near 0.1, far clip 800 (also on Main Camera) |
| Hang framing | extra radius 1.95, target raise 1.04, max yaw offset 70, yaw speed 180, blend 0.35 s |

**Input bindings** (`Assets/InputSystem_Actions.inputactions`, Player map):

| Action | Keyboard and mouse | Gamepad |
|---|---|---|
| Move | WASD or arrow keys | Left stick |
| Look | Mouse delta | Right stick |
| Jump | Space | South button |
| Sprint | Left Shift | Left stick press |
| Walk modifier (slow walk) | Left Ctrl | Left shoulder |
| Crouch (also lets go of a ledge) | C | East button |
| Attack (knife) | Left mouse, Enter | West button |
| Aim (combat stance) | Right mouse | Left trigger |
| Interact | E | North button |
| Previous / Next | 1 / 2 | D-pad left / right |
Interact and Previous/Next are bound but unused by any mechanic so far.

**Control modes** (`PlayerControlMode` in PlayerController.cs): Normal, Hanging, Climbing (ledge pull-up), Rolling, Vaulting, RopeSwinging (also rope climb and top-out), WallRunning, Staggered, Dead. Modules (ledge, vault, roll, rope, wall run, melee, health) are separate components on Player.prefab with execution order: PlayerController 0, PlayerRopeSwing 5, ledge and vault 10, wall run 12. Higher-priority grabs win in the same frame (rope, then ledge, then wall run). Teleport (restart, checkpoint, respawn) clears every module.

---

## 3. Movement

Files: `Assets/_Game/Scripts/Runtime/Player/PlayerController.cs` (+ `.Stance.cs`, `.TurnInPlace.cs`, `.Combat.cs`), `PlayerMovementConfig.cs`, asset `Assets/_Game/Prefabs/PlayerMovementConfig.asset`. Tickets: JAM-005, 012, 013, 015, 043, 047, 048, 051.

| Tunable | Value | Notes |
|---|---|---|
| Walk / sprint speed | 5.2 / 9.1 m/s | Left Shift sprints |
| Walk modifier cap | 1.733 m/s | Left Ctrl; matches the WalkSlow clip speed times 1.3 |
| Ground accel / decel | 32.5 / 41.6 | air control 0.3 |
| Turn speed | 600 deg/s (air x0.4) | |
| Jump height | 1.95 m | gravity 22, fall gravity x1.6, max fall 35 m/s |
| Jump cut | 0.45 | releasing Space early shortens the jump |
| Coyote / buffer | 0.08 s / 0.15 s | coyote only from real contact (centre-support probe) |
| Ground loss grace | 0.05 s | hides one-frame contact flicker |
| Rim ground grace | 0.15 s, support radius 0.325 | stair lips and platform rims |
| Slope limit / step | 50 degrees / 0.52 m | steeper slopes slide at 7.8 m/s |
| Leap threshold | 3.25 m/s | jumps or walk-offs above it use Leap clips |

**Jump chain and landing tiers (JAM-015, Lewis: "chained run-jumps with no wait").** Landing impact speed decides the outcome:
- Below 13.112 m/s (normal jump landing): no Land pose, no cooldown, so run-jumps chain with 0 s wait.
- 13.112 to 15.9625 m/s (about a 2 m drop): Land pose plus 0.6 s jump cooldown (presses in the window are dropped, not buffered).
- 15.9625 m/s and above (about 3 m+ drop): roll. Max impact 35, above it plain Land, no damage anywhere.
- A step-up pop of +0.40 m was caused by CharacterController step offset and fixed by gating it.
- JAM-013: after landing, a held Space never re-jumps; a fresh press is needed.

**Roll after a long fall (JAM-013, 019, 025).** An over-the-shoulder roll (Lewis: "diagonally across the back, up on the opposite hip, ends standing facing forward"): 0.8 s clip, right shoulder only, root motion 2.6 m forward at 1.3x (rollClipDistance and minimum 2.6). The roll heads where the camera faces (turn 1080 deg/s) and keeps landing momentum (exit speed max(3.25, landing speed), capped at sprint; momentum margin 1.1, root-motion stretch cap x3). Input is locked during the roll; a wall stops it; timeout margin 0.75 s. The leg spasm in the roll was a muscle curve outside -1..1; a derived clip `Roll_TwistClamped.anim` is built by the importer (FBX untouched).

**Slope rules.** Walkable up to 50 degrees; steeper contacts count as unwalkable only after 0.1 s (steepContactDebounce); `slideOnSteepSlopes` on. `visualSkinCompensation` 1 lowers Visual by skin width so soles touch the floor (JAM-009).

**Turn-in-place (JAM-047/048, Lewis: "when we turn a little... we step in the direction").** Six clips TurnL/R 45, 90, 180 (0.7, 0.9, 1.1 s). When near-idle (turnMaxStartSpeed 0.6 m/s) and the wanted facing differs from body yaw: from a movement key the clip is used when the angle is at least `inputTurnMinAngle` 60 degrees (smaller turns use the old scripted spin), absolute floor `turnMinAngle` 20; interrupt angle 45; moving cancels cleanly. Camera-driven turning (`turnToCameraWhenIdle`, trigger angle 60) exists but is OFF on the prefab (Board vs code: board JAM-048 says "keys or camera-driven facing"; keys only is what ships). Footsteps and dust fire on turn plants. Never plays in combat stance.

**Combat stance and strafe (JAM-050/051, Lewis chose: strafe only in knife/combat stance, normal movement unchanged).** Spec: Docs/Mechanics/Combat.md.
- On while Aim is held (RMB / left trigger), or for `combatStanceLinger` 3 s after the last knife swing (timer restarts during a swing). Only in Normal mode.
- She faces the camera (turn 540 deg/s) and moves 8-way: strafe walk 1.5 m/s (with the Walk modifier) and strafe run 4 m/s, both x CharacterScale. **Sprint is ignored in stance.**
- Animator: `Stance` bool, `StrafeX/StrafeY`, a 2D freeform directional `Strafe` tree (StrafeIdle, 8 walk at r 1.5, 8 run at r 4.0). The script drives speed; clip root motion is not applied.
- Foot IK and turn-in-place are off in stance.

---

## 4. Traversal

All traversal modules measure walls with fans of rays (JAM-053) and are character-relative on input unless noted. Any collider counts as a surface by default; see 4.7 for the opt-out.

### 4.1 Ledge grab, hang, shimmy, climb-up, drop
Files: `PlayerLedgeClimb.cs`, `PlayerHandIK.cs`. Tickets: JAM-008, 010, 013, 016, 017, 029, 053, 054, 058.

Rules and controls:
- Detection only while airborne in Normal mode: a near-vertical wall in front, a flat walkable top, standing room and headroom on top, a free hang spot.
- **Grab band 2.34 to 4.16 m above the feet at 1.3x** (minLedgeHeight / maxLedgeHeight; was 1.8-3.2 m unscaled; the JAM-054 and JAM-058 "reach" figure). Hang height 2.34; wrists must be within -0.455 to +0.715 m of the top.
- While hanging, input is **character-relative** (JAM-017, Lewis prefers movement-key relative): A/D shimmy along the ledge, W (or Jump) pulls up, S or Crouch lets go. Shimmy speed 0.832 m/s, stops at ends (margin 0.39), minimum hang 0.25 s, cooldown after let-go 0.6 s and after climb 0.3 s.
- **Cover corners:** shimmy wraps outside and inside corners (0.55 s, reach 1.17 m, JAM-013/017).
- **Edge catch (JAM-029, Lewis: "so it's not annoying"):** walking or running off an edge (not a jump, rope release, wall jump or vault exit) over a drop of at least 2.6 m (2 m x1.3) turns her round and grabs the ledge just left, within 0.25 s, below 7.8 m/s take-off speed (sprint leaps are not caught). Max lip distance 1.95. Clip LedgeCatchTurn 0.467 s. Left turn only.
- **Missed-jump help (JAM-016):** a generous grab while falling (chest-height misses, fallingMinLedgeHeight 0.78) and a **hop-up assist** onto short ledges 0.325-1.95 m, gated to a real fall plus 0.12 s air plus input toward the ledge. Does not fire on walking, sprinting, rising or walk-offs.
- **Wall-kick climb REMOVED (JAM-016):** it allowed infinite wall climbing. No wall-climb code remains. A later free-climb mechanic (JAM-056/057) was also cancelled, see 7.5.
- **Organic rock (JAM-053):** the diagnosis was geometric (single strict ray thresholds), not layer masks. Fix: 3x3 fan probes across the wall (half width 0.45, half height 0.3, 55 percent of rays must hit, averaged normal.y between -0.25 and 0.55, coherence at least 0.6), a lip sampled over a 0.8 m hand span (walkable normal.y at least 0.64, heights within 0.3 m), lip search shifted up to 1.0 m for leaning walls, and hang clearance up to 0.3 m for bumps. Result in edit-mode probes: ledge grabs 0 to 46 of 163 candidates. Temple MeshColliders were added and `bakeCollisionMeshes` turned on.
- Hands: hand IK puts the hands on the ledge top (`PlayerHandIK`), wrist 0.052 above the surface; the hang clip is authored with flat palms. Hang camera framing is in 2.

Known gaps: mesh through wall in hang up to 0.16 m with the retargeted clips (fixed to 0.68 cm with the remade clips), LedgeDrop and corners need Lewis's check at 1.3x, rope-hat clipping.

### 4.2 Vault
Files: `PlayerVault.cs`. Tickets: JAM-011, 019 (Batch 4), 030, 032, 053.
- Running at a low obstacle (speed at least 3.9 m/s) or jumping near one while running vaults over it. **Height band 0.78 to 1.43 m** (0.6-1.1 unscaled), depth 0.195 to 1.04, approach within 35 degrees, landing room 0.468 radius by 2.34 high. Taller obstacles are left to the ledge grab; standing jumps never vault.
- Clip is 0.833 s root-motion, distance scaled 1 to 1.7 with run speed, played at a speed that preserves entry speed (max anim speed 1.6).
- The arm and leg spasm in the vault clip was fixed with a derived clip `Derived/Vault.anim` (clamped and smoothed leg and arm muscles). Lewis first said legs, then corrected to arms; both are fixed. Untested by Lewis.
- JAM-053 added a ray fan across the body, rounded-top tolerance (peak plus 0.3 m, mean normal.y at least 0.7), face normal.y limits -0.3 to 0.45. **Vaulting on rocks is still largely unsolved:** edit-mode result 0 to 2 of 74 candidates.
- Board vs code: board JAM-011 text says 0.6-1.2 m; the prefab is 0.78-1.43.

### 4.3 Wall run
Files: `PlayerWallRun.cs`. Spec: Docs/Mechanics/WallRun.md. Tickets: JAM-027, 028, 031, 053, 061.
- **Entry:** airborne, horizontal speed at least **5.85 m/s** (4.5 unscaled), a wall within 0.91 m left or right, wall normal.y below 0.3 (near vertical), travel within 35 degrees of the wall plane (45 for chained runs), move input held forward (character-relative, at least 0.5), at least 0.65 m above the floor, 0.1 s of air. Ledge grab and rope catch keep priority. Not from standing.
- **Run:** speed 8.45 m/s, up kick 1.71 (up to 3.42 when entering from the ground) then gravity x0.3; **max duration 1.2 s**; body held 0.637 m from the wall; ends on timeout, wall end (probe 0.65 ahead), steering away (input 0.7 for 0.12 s), obstacle or floor.
- **Wall jump:** a fresh Jump press after 0.12 s: wall normal x 6.5 + 7.41 up, forward speed kept (6.5/7.41 are the 5/6.5 spec values scaled). Rope and ledge catches work from it.
- **Lockout:** the same wall plane cannot be re-entered until grounded; any new run waits 0.6 s (reentryCooldown); a different wall replaces the lock, so facing walls can chain (chimney). Never an infinite climb (the repeated-jump wall climb was removed on purpose).
- **JAM-053 organic walls:** 5x3 fan over 1.2 m, 55 percent hit fraction, coherence at least 0.75, run tolerates normal.y up to 0.5, grace 0.12 s on lost probes, protrusion offset up to 0.3 m. Wall-run simulation success 154 to 332 of 2168.
- Test course: JAM-031 WallRunCourse in CharacterTest; tutorial wall-run chasm in the concept map (see 7.6). Gaps: A/D steer-away untested with real keys, 0.5 m early end at a wall end.

### 4.4 Rope swing and rope climb
Files: `Assets/_Game/Scripts/Runtime/Rope/*.cs` (RopeAnchor, RopeMomentum, PlayerRopeSwing, PlayerRopeHandIK, RopeBendVisual, RopeSwingConfig, RopeAimIndicator, RopeRespawnVolume), `Assets/_Game/Prefabs/Rope/` (Rope.prefab, RopeSwingConfig.asset, RopeBraid.mat, RopeTube.asset), tests RopeMomentum EditMode (18/18). Spec and controls: Docs/Mechanics/RopeSwing.md. Tickets: JAM-021, 022, 023, 026, 034-037, 059, 060, 063, 064.

Model: a pendulum (`RopeMomentum`, angular momentum about the anchor) moved by CharacterController.Move, not a physics joint. Confirmed by Lewis 2026-12-05: body gyro = a momentum accumulator, stacking = ropes chained (also at different heights), v1 had no rope climbing (superseded, see below).

Controls, as of JAM-063 (current):

| Input | Calm hang on a climbable rope (grip below 1.5 m/s) | Swinging or non-climbable rope |
|---|---|---|
| W | climb up, top out at the anchor | pump while the swing moves toward the camera aim |
| S | climb down, step off or let go at the bottom | pump while the swing moves away from the aim (no brake) |
| Shift + W / S | pump from rest | pump |
| Camera | she faces it | the swing plane turns toward it at 110 deg/s |
| Jump (fresh press) | backflip dismount away from rope (2.5 m/s) | release; a rope in reach takes the momentum instead (chain) |
Catching: jump, fall or hang within `catchRadius` 1.56 m of a rope's grab height holding or pressing Jump. A key held through the catch does not start a climb until released once. Release has a 0.4 s cooldown before re-catching the same rope.

Decisions and values:
- **Planar swing (JAM-036, Lewis: "swing circles instead of forward/back").** The plane is set from the approach direction at grab and out-of-plane motion is damped (`planeDamping` 10; angled grab 6.3 to 0.0 degrees out of plane after 3 s). A/D plane steer exists but is off.
- **W/S pump both directions (JAM-063, Lewis).** Hold W through the forward swing and S through the back swing. The old brake-only S was removed (`brakeDamping` gone); with no input the swing dies at `idleDamping` 0.12/s. Pump accel 6.5, cap `maxSwingAngle` 75, max angular speed 3, gravity scale 0.7.
- **Release at the real tangent speed.** `releaseBoost` 1.0 (was 1.1 until JAM-063), plus up kick 1.7103 m/s, horizontal part turned toward the camera aim when within about 100 degrees of it. No other clamp: air momentum is kept. So launch distance scales with swing energy. Sim table (JAM-063): a 12 m rope with a full swing reaches 14.4 m, a weak swing 4.9 m. Release below 1 m/s horizontal is the backflip dismount instead.
- **Backflip dismount** (RopeRelease clip, 0.667 s, -350 degrees, visual only, in place). Release airtime is about 0.88 s against a 0.667 s clip.
- **Catch and chain.** RopeReachAir (arms-out Tarzan reach) then RopeCatch (0.3 s) to the next rope; momentum is recomputed at the new rope, so chains and different-height staircases work. A miss falls, lands or rolls normally. `chainWindow` 1.5 s.
- **Rope climbing (JAM-059, Lewis: "add ropes for ones too big to climb up and make it so we can climb up ropes with animations").** Climb speed 1.04 up, 0.78 down (clip speeds 0.80/0.60 x1.3), engage below 1.5 m/s, keep climbing until 3 m/s. Top out via an auto-probed standing spot near the anchor (or a per-rope target), duration 2 s, then the hands leave the rope. At the bottom, S steps off (ground within 0.8 m) or lets go. Per rope flags on `RopeAnchor`: `climbable`, `swingable`, `topOutMode`, `topOutTarget`, `topOutDirection`, `topStopDistance`. A rope that W/S would climb (the default) does not pump from rest with W/S; use Shift+W/S or untick `climbable` on swing-only ropes such as the river rope.
- **Aim arc REMOVED (JAM-063).** `showAimIndicator` is off and `RopeAimIndicator` is no longer added at run time (class kept).
- **"Whoo!" release VO REMOVED (JAM-063, Lewis).** `ropeReleaseVO` is unassigned in PlayerAudioCues.asset and AudioSetup no longer assigns it. The clip VO_ROPEREL_01.wav and cue asset stay. The ROPE_RELEASE whoosh still plays.
- **Rope visual (JAM-034/035/037).** `RopeBendVisual`: a skinned tube with **96 bones/rings, 16 sides, 4 cm diameter** (1,649 verts, 3,056 tris per rope), driven by a 32-point verlet chain on a Catmull-Rom curve (a 96-point chain stretched 8 percent or went unstable). It bows 0.1-0.4 m while held and settles in about 6 s. Lewis's braid maps (BaseColor, Normal 0.7, MetallicSmoothness) on URP/Lit, V repeat = circumference. History: first a stiff cylinder, then 16 bones, then 32 ("add more bones"), then 96 and thinner ("add a lot of bones so its not low poly", "ropes are too thick"). A climbable rope is drawn full length; a non-climbable one ends 0.156 m below the grip.
- **Hand IK (JAM-026).** `PlayerRopeHandIK` pins both hands to the grip, grip point (0.052, 2.5181, 0.0923) at 1.3x, with `climbWeight` 1 for the one-pose placeholder clips.
- Real JAM-060 clips are bound (verified by controller dump): RopeClimbIdle/Up/Down (Kinds Loop/LoopRootY), RopeClimbTopOut (OneShotRootAll), climb 1.04 up / 0.78 down m/s at 1.3x, TopOut 0.2 s exit blend, rope hidden after let-go at normalised 0.43. `climbWeight` default is now 0.4.

Known gaps: hat brim intersects the upper arms in the overhead grip (needs a hat bone), no rope collision, catch can skip RopeReachAir on short gaps, real-keys swings and chains at 1.3x not tested by Lewis.

### 4.5 Checkpoints and water/gap hazards
Files: `Assets/_Game/Scripts/Runtime/World/Checkpoint.cs`, `WaterHazard.cs`, `Assets/_Game/Scripts/Editor/World/CourseHazardWiring.cs` (menu `World/Course/Wire Hazards And Checkpoints`), `Rope/RopeRespawnVolume.cs`. Tickets: JAM-059, 061.
- `Checkpoint` (trigger): the last one entered becomes the respawn point (`PlayerHealth.SetCheckpoint`), snapped to the ground below it (raycast 8 m, offset 0.05).
- `WaterHazard` (trigger; kind Water splashes, kind Gap does not): on entry plays the splash, the annoyed line, then after 0.8 s `PlayerHealth.RespawnAtCheckpoint` teleports her to the last checkpoint and clears every module (no rope held, no stuck animator). Optional damage that never kills.
- Without a checkpoint the death respawn order applies: SetCheckpoint, `respawnPoint` field, an object named `PlayerSpawn`, start position.

### 4.6 TraversalSurface opt-out
`Assets/_Game/Scripts/Runtime/World/Traversal/TraversalSurface.cs` (+ `TraversalProbe.cs`, the shared fan probe). Every collider counts as climbable, wall-runnable and vaultable by default (JAM-053). Put `TraversalSurface` on a rock or any ancestor (e.g. a chunk root) and tick the moves it refuses (Ledge, WallRun, Vault); the probes then ignore it as a wall or ledge but it still blocks movement. It only removes moves.

---

## 5. Combat and health

Files: `PlayerMelee.cs`, `KnifeConfig.cs`, `KnifeHolder.cs`, `PlayerHealth.cs`, `Runtime/Combat/IDamageable.cs`. Specs: Docs/Mechanics/KnifeMelee.md, Health.md, Combat.md. Tickets: JAM-033, 045, 046, 049, 050, 051.

**Knife combo (JAM-033, Lewis: "a knife swing set of animations in all states, combos up to 3 clicks, placeholder for now").**
- Click Attack (left mouse, a fresh press) up to 3 times: swing 1, 2, 3. Ground and air variants, chosen per swing (air = airborne 0.08 s or rising), so a combo can mix. Allowed only in Normal mode (stand, walk, run, sprint, jump, fall); not while hanging, on a rope, vaulting, rolling or wall running (v1).
- Timings from the clips (ground): swing 1 and 2 0.467 s, swing 3 0.667 s; combo window closes at 0.40 s; input buffer 0.25 s; ground move multiplier 0.85 during a swing; body snaps up to 180 degrees toward the move direction or camera in 0.08 s.
- Upper-body layer (mask Body, Head, both arms, left fingers) plays over locomotion; a Grip layer keeps the right hand closed on the knife. Legs keep the base layer so there is no pop starting or stopping mid-swing.
- Restart, disable or Teleport cancels the swing and clears the click buffer.
- **Combo-3 yell removed (JAM-046, Lewis hated the "yahhh").** `VO_ATK3_01` is rejected; swing 3 has the whoosh only. Swings 1 and 2 keep VO_ATK1/2.
- **Knife model (JAM-045).** Real Jungle Knife (`Assets/_Game/Art/Models/JungleKnife/SM_JungleKnife.fbx`, wrapper `Assets/_Game/Prefabs/Knife/Knife_Jungle.prefab`, origin at the grip, blade +Y, 0.446 m, Tip child) on a runtime socket under `CC_Base_R_Hand` (socket local position (0.04366, 0.06796, 0.01585), euler (279.9, 182.5, 350.89)). Colliders are stripped at run time; the knife hides while hanging, climbing or on a rope. Placeholder prefab still exists. Texture sheet came from Gab, licence unconfirmed.
- **Damage is not wired.** `PlayerMelee.DoHitCheck` is an empty per-frame hook that raises hit window events; the only hit effect is a knife tip ray into static geometry that plays KNIFE_STONE_01 once per swing. No enemy takes damage yet.

**IDamageable and the damage hook line.** `IDamageable { bool IsDead; bool TakeDamage(float amount, Vector3 sourcePosition, bool knockback = false); }`. `PlayerHealth` implements it. The one-liner an attacker (golem, monkey, anything) uses, from the interface's doc comment:

`if (target.GetComponentInParent<IDamageable>() is { } d) d.TakeDamage(20f, transform.position);` (add `, true` for knockback)

The Rock Golem (CHR-GOLEM-001, Attack impact at 1.13 s) and Monkey Enemy (CHR-MONKEY-001, PF_MonkeyEnemy.prefab) models and animations came from Gab, imported by `JungleTempleAsset.cs`; no AI or damage code calls this hook yet.

**PlayerHealth (JAM-051 part 1).** Max 100; 0.4 s invulnerability after each accepted hit; heavy threshold 30 (or knockback); light stun 0.27 s; heavy lock 0.9 s; respawn delay 2.5 s, respawn invulnerability 1.5 s; kill plane off.
- Hit direction: angle from forward to attacker; within 45 degrees Front, beyond 135 Back, else Right if positive, Left if negative.
- **Light hit** (below 30): HitFront/Back/Left/Right 0.47-0.5 s. Standing still (speed below 0.5): base layer, legs held 0.27 s. **Moving or airborne: upper-body layer, the legs keep going.** In combat stance light hits also use the upper-body layer.
- **Heavy hit** (30 or more, or knockback): HitHeavy 1.27 s, faces the attacker, about 1.2 m root-motion knockback, movement locked 0.9 s; airborne uses the upper-body hit.
- Hanging, climbing, roped, wall running: light hit is damage plus grunt only; heavy lets go (Teleport-in-place) then plays an upper-body hit while falling. Rolling, vaulting, staggered: damage plus grunt only. A hit cancels a swing and a turn-in-place.
- **Death:** all modules cancelled, input locked (Dead), capsule shrinks to the floor, DeathBackward if the attacker is in the front half else DeathForward (root motion, last frame held). After 2.5 s: teleport to the respawn point, full health, `PlayerAudio.PlayRespawn()` ("Rise... I need help."). Debug: right-click the PlayerHealth header for take-damage and kill items; optional `debugKeys` (Left Alt + 1..8).

---

## 6. Animation pipeline

**Authoring.** Clips are procedural keyframes authored from scratch by modeller agents (no mocap, no external reference) in headless Blender with `csa_*.py` scripts (`csa_turn.py`, `csa_hit.py`, `csa_climb.py`, `csa_ropeclimb.py`, `csa_solver` IK) on the Scout's own skeleton. Sources: `SourceArt/Blender/CanopyScoutAnim.blend` (core set), `CanopyScoutStrafe.blend`, `CanopyScoutRopeClimb.blend` (a wall-climb blend was cancelled). Keys at 60 Hz. Each clip ships with review sheets (contact sheets from several angles) and measured numbers: foot slide (p50 below 0.012 m/s), loop seam in mm, root-motion displacement, penetration, max degrees per frame. Gate learned in JAM-025: **no Humanoid muscle value outside -1..1**, or Unity flips the joint for one frame (the "leg spasm").

**Exports and import.** FBX to `Assets/_Game/Art/Animations/CanopyScout/CanopyScout_<name>.fbx`, rows in Docs/Assets.csv (ASSET-005 onward). `Assets/_Game/Scripts/Editor/CanopyScoutClipImporter.cs` sets Humanoid, loop flags and root-motion baking per clip by **Kind**. Why: root motion decides who moves the body.
- Locomotion/loops (Idle, Walk, Run, Fall): in place, script drives movement; loop flags set.
- Root-motion Kinds (Roll, ClimbUp, Vault, LedgeCatchTurn, HitHeavy, Death): the clip's root motion moves the body (forwarded from Animator.deltaPosition); scaled by `climbRootMotionScale` (1, 1.053, 0.97) and a vault distance scale. Roll lowers floor penetration with derived clips.
- Turn-in-place Kind: root rotation not baked (the script applies yaw), no translation.
- Strafe clips use Kind.LoopRootMotion: loop, root rotation and Y baked (Original), XZ not baked; the script drives speed.
- Derived clips fix muscle problems without touching the FBX: `Roll_TwistClamped.anim`, `Derived/Vault.anim`.
- Avatar per clip is "Create From This Model" with the Adventurer muscle limits and the V2 reference pose (feet within about 1 cm).
Menus: `GameJam/Player/Import CanopyScout Clips (retarget muscle limits)` and the "... only" variants (Hit + Death, Rope Climb, Strafe, Turn-In-Place).

**Animator controller.** `GameJam/Player/Build CanopyScout Animator Controller (keeps bound clips)` (`AdventurerControllerBuilder.cs`) rebuilds `CanopyScout.controller` and keeps previously bound clips; it is the only supported way to change the controller (re-run it after any importer or parameter change). Layers: base, UpperBody (Override, mask `Assets/_Game/Art/Animations/Masks/UpperBodyMask.mask`), Grip (right fingers only). Parameter groups: locomotion (Speed, Grounded, Leap, VerticalVelocity), ledge (Hanging, Climbing, Shimmy, LedgeGrab/ClimbUp/LedgeDrop/LedgeCatchTurn), Rolling/RollSpeed, Vault/VaultSpeed, rope (RopeSwinging, SwingLean, SwingSpeed, RopeGrab/Release/Catch, RopeClimbing, RopeClimbSpeed, RopeTopOut), wall run (WallRunning, WallSide, WallRunStart, WallJump), melee (Attack, ComboStep, AttackAir, Attacking, KnifeEquipped), turn (Turning, TurnClip), health (Hit, HitUpper, HitHeavy, HitDir, Dead, DeathBackward), stance (Stance, StrafeX, StrafeY). Driver: `PlayerAnimatorDriver.cs` (speed damp 0.08, max blend speed 7).

**Foot IK is OFF (JAM-024, Lewis 2026-12-05: "get rid of grounding as it just glitches the legs and looks bad").** `PlayerFootIK` stays on Player.prefab with `applyIK: 0`; the script is kept so it can return (tick the component and `applyIK`). Hand IK for ledges and ropes is on. The controller's IK Pass stays on because hand IK needs it. The earlier foot gap fix is the skin-width visual compensation, not IK.

**Clip sets (all on the Canopy Scout rig).**
| Set | Clips | Ticket |
|---|---|---|
| Locomotion | Idle 3.0 s, Walk 0.8 s (4 m/s), WalkSlow 1.1 s, Run 0.733 s (7 m/s), Roll 0.8 s | JAM-019 B1 |
| Air | JumpStart, JumpLeap, Fall, FallLeap, Land | JAM-019 B2 |
| Ledge | LedgeGrab, LedgeHang, LedgeShimmyLeft/Right, ClimbUp, LedgeDrop, LedgeCatchTurn | JAM-019 B3, 029 |
| Vault | Vault 0.833 s | JAM-019 B4, 032 |
| Rope | RopeGrab, RopeHang, RopeSwingForward/Back, RopeRelease (backflip), RopeReachAir, RopeCatch | JAM-022 |
| Rope climb | RopeClimbIdle, RopeClimbUp, RopeClimbDown, RopeClimbTopOut | JAM-060 |
| Wall run | WallRunLeft/Right, WallJumpLeft/Right | JAM-028 |
| Knife | KnifeGrip, KnifeSlash1-3, KnifeAirSlash1-3 | JAM-033 |
| Turn | TurnL/R 45, 90, 180 | JAM-047 |
| Hit and death | HitFront/Back/Left/Right, HitHeavy, DeathForward/Backward | JAM-049 |
| Strafe | 8-way walk, 8-way run, StrafeIdle (17 clips) | JAM-050 |
Cancelled: ClimbIdle/Up/Down/Left/Right/TopOut/JumpOff wall-climb set (JAM-057). Optional WallRunEnter clips were never needed.

---

## 7. World and level

### 7.1 The concept map, streaming and LODs
Terrain: `Jungle_Map_Main_TerrainData` (heightmap raised to **2049** by JAM-058, from 1025 by bilinear resampling, shape kept, so 3 m risers pass). Layout paths come from a `PathNetwork` object (Path_1 etc.).

**Chunk streaming (JAM-041).** The original rocks and mountains were split into **57 additive chunk scenes** in `Assets/_Game/Scenes/Jungle_Chunks/` (125 m cells for rocks, 250 m for mountains, grid origin (-500, -500)), described by a `ChunkManifest` asset and loaded by distance by `ChunkStreamer` (on a `WorldStreaming` object; load radius with hysteresis unload; a neighbour ring of 1 cell stays loaded; gameplay-critical chunks can be `alwaysLoaded`). Console lines `[ChunkStreamer] loaded ...`. The streamer was never run in Play by an agent; Lewis tests (ManualQA item 7). **How to re-split:** `World/Chunks/Split Jungle_Map_Main` (also `World/Chunks/Report` and `Restore Pre-Chunk Backup`; backup `Assets/_Game/Scenes/Backup/Jungle_Map_Main_PreChunks.unity`). The tool is `ChunkSplitter.cs`. Delete the old Jungle_Chunks first so nothing duplicates. The concept TerrainData changed under the 57 chunk rocks, so check for floating or buried rocks.

**LODs.** `lodBias` 2.0 to 1.3 (QualitySettings; one tier still reads 1.0), 20 rock/cliff/mountain LOD variants with crossfade in `Assets/_Game/Art/Environment/RockLOD`, shadows 4 to 3 cascades with Medium soft, terrain tree distance 800 / detail 70 / pixel error 8 / basemap 300. If pop is visible set lodBias to 1.6. Baseline before the work (editor, 1280x720): about 22.9-27.0M tris, 6.5-10.8k draw calls, frame about 22 ms average. No after-measurement was taken (Lewis asked agents to skip profiling). Recommended but not applied: GPU Resident Drawer, Prebake Collision Meshes.

### 7.2 Volumetric fog and terrain material
**Fog (JAM-042).** URP 17.6 has no built-in volumetric fog, so it is a custom Render Graph renderer feature `VolumetricFog` on `Assets/Settings/PC_Renderer.asset` only (Mobile untouched). Files: `Assets/_Game/VFX/VolumetricFog/` (shader, asmdef, `VolumetricFog_Jungle.asset`). Raymarched, half-res, height-based with sun scattering and light shafts. Settings: density 0.0045, base height 45, height falloff 0.03, distance 2 to 80 m, max opacity 0.96, anisotropy 0.55, 24 steps, resolution divisor 2, bilateral blur on, albedo (0.74, 0.85, 0.72). Cost p50 +0.56 to +0.59 ms at 1080p (tiers +0.95 / +0.21). RenderSettings Exp2 fog stays. The Volume sits at priority 1; far clip 800 m. Clouds are clipped by the 800 m far clip so the sky is a plain gradient (coordinator default, fog hides it; a sky-only cloud pass is a later option).

**Triplanar slope terrain (JAM-055).** Shader `GameJam/Terrain/Lit Triplanar Slopes` (copy of URP TerrainLit, triplanar blend only between 35 and 50 degrees) and `Assets/_Game/VFX/Terrain/M_JungleTerrain_TriplanarSlopes.mat`, assigned to the concept terrain. Hides texture stretching on steep slopes without changing heights; flat ground identical within noise; about +0.7 ms worst at 1080p (estimate).

### 7.3 Trees
JAM-054: the concept TerrainData arrived with 0 tree instances (19 prototypes; the old map had about 3,922). **3,329 trees restored**, re-projected onto the new heights (`TreeRestorer.cs`); 593 dropped (477 on slopes, 81 on temples, 22 in rocks, 13 at route ends). Real trees already have capsule colliders. Musa/Tropica tree prefabs have no colliders. Trees on terraced cells were re-placed after JAM-058.

### 7.4 Terraced Path_1 cliffs and the 7 unresolved cliffs
**JAM-058 (Lewis: "ledges flat and lowered").** Cliff faces the path must climb are reshaped into flat, level ledges stepped 2.6-3.4 m (inside the 2.34-4.16 grab band) with top depth at least 1.2 m. Path_1 terraces R0 (1 step, 2.9 m), R1 (3 steps, 3.33 m) and R2 (3 steps, 2.97 m) all pass the edit-mode `TryFindLedge` check. Where a rise is too tall or vertical a climb rope is the intended answer (JAM-059).

**Unresolved: 7 big cliffs.** 34-136 m tall, 70-87 degrees. They are not terraced and no rope can be placed (an anchor would sit inside rock). Waiting for Lewis's decision (options: ropes on posts standing off the face, leave as scenery, or another climb method). Lip positions from the JAM-058 survey (world x, z; rise):

| Cliff | Lip (x, z) | Rise |
|---|---|---|
| P1 mountain | (-327.4, 56.2) | 136 m |
| P2 | (-290.2, -89.3) | 110 m |
| P3a | (-229.9, 62.4) | 47 m |
| P3b | (-217.0, 89.6) | 53 m |
| P4a | (-116.4, 257.0) | 49 m |
| P4b | (-100.1, 253.7) | 34 m |
| P4c | (-72.4, 214.8) | 62 m |

Also: the terrain heightmap was raised from 1025 to 2049 samples (bilinear resample, shape unchanged) so 3 m risers are steep enough for the ledge probe; reverting the resolution means reverting the terraces.

### 7.5 What was added and then removed
- **Climb-route staircases (JAM-054b, ClimbRouteBuilder, Route_A..F).** Five stepped-block routes (spawn bluff, C, D big temple, E medium temple, F) were built, then **removed**: Lewis did not want staircases ("remove the staircase... following along the path everything must be wall grabable"). The Route_* objects are gone; the two flat wall-run walls by D and E (JAM-054) were kept. The builder is still in the repo (`World/Climb Routes/*`). `AgentScripts/ClimbRouteBuilder.cs` is a copy.
- **Free-climb mechanic (JAM-056 code, JAM-057 clips): CANCELLED.** Lewis wanted flat lowered ledges, not a climb mechanic. Agents stopped, code and clips reverted; only the Route_* removal was kept. Replaced by terracing (7.4) and rope climbing (4.4).

### 7.6 Tutorial course on Path_1 (JAM-061, 064)
`Course_Tutorial` object in the concept scene (the board names `Assets/_Game/Prefabs/Course/*`, which does not exist as a folder; the course lives in the scene), before the small temple, with checkpoints at each section:
1. **River crossing.** An 18 m stylised-water pool (`Water.prefab`, JAM-062). Originally a 3-rope chain (ropes 6 m apart on stone beams). **JAM-064 (applied, not play-tested): now ONE rope.** `Rope_Swing` (12 m, swingable, climbable off) hangs from `Beam_Rope` with its anchor at (-383.6, 40.6, 319.0), 11 m above the bank top. A terrain launch shelf 1.7 m above the bank (lip z 330.05, flat 16 m run-up) lets a full sprint jump (>= 8.2 m/s) catch the rope; walking jumps fall short. The pool was extended to the shelf face so a full back swing clears (min 0.95 m). Model: full swing lands 5.5-8.4 m past the far lip; a weak 25 degree swing lands about 0.4 m short, in the water. `Checkpoint_RopeSwing` is on the shelf at (-383.6, 31.4, 336.0). Known gap: a full-swing landing leaves only 2-5 m before the wall-run chasm lip (z 299), so the player walks back for the 8 m run-up.
2. **Wall-run chasm.** 10.5 m gap crossed by a 13 m `WallRun_Fin` flat wall (simulated run 1.22 s / 10.3 m).
3. Water and gap-fall volumes (`WaterHazard`, `Hazard_GapFall*`) respawn at the last checkpoint. Climb ropes for too-tall cliffs were not placed. Beams and fin are plain boxes (dressing pending).

### 7.8 Temple interiors and teleports (JAM-071, applied, not play-tested)
The interiors do not fit inside the exterior models (Lewis: "they wont match in size so they will just teleport the player to them"). Each interior sits far outside the map (x 1200 / 1400 / 1650, beyond the 800 m far clip) under the scene root `TempleInteriors`; `TempleEntrances` holds one trigger per exterior temple.
- **Mapping:** SM_JungleTemple -> Small; all four SM_JungleTemple2 -> the one Medium interior; SM_JungleTemple3 -> Large. The entrance trigger covers the summit shrine plus 0.8 m (the shrine passages are 2.2 m tall, below the 2.43 m player), 4 m tall from the summit platform: climbing the stairs onto the shrine sends her in. Return point: 2 m outside the trigger on the forward stairs, facing down.
- **Teleport rules (`TempleTeleporter`):** PlayerController.Teleport (clears modules/rope, warps the camera), arrival snapped to the floor, the arrival point becomes the checkpoint, 0.75 s shared cooldown. Interior exits (EXIT at the far end, EXIT_BACK in the glowing entry doorway) use Return To Entrance: `TempleInterior` remembers which exterior she came from.
- **Small:** landing + stairs down, entry hall with niches and pots, side alcove (altar), dart hall (dart wall bays, pressure tiles, 1.3 m vault block; darts are decor, no trap code), parkour gap (10 m pit, two stepping blocks, 1.5-2 m jumps), shrine room (steps, altar, gate = exit).
- **Medium:** pillared entry hall, wall-run corridor (smooth run wall 24 m, 9 m spike pit, spikes deal 20 then respawn), rope hall (12 m chasm, beam + iron ring, ROPE_1 anchor 12.6 m up), exit door.
- **Large:** processional hall (raised causeway, vault blocks, sunken courts, twin flanking stairs, stepped dais to a doorway 7.5 m up), ledge shimmy hall (grab ledge top 2.9 m above the terrace, 15 m long over a pit), rope gallery (two 8 m gaps, central pillar platform, ROPE_1/2 anchors 21.6 m up), exit door.
- **Ropes (placed):** `Rope.prefab` hangs from each `*_ROPE_n` ring inside the interior prefabs (Medium 1, Large 2), 12 m, swing-only (climbable off, like the river rope), so the rope air-grab assist and release launch apply. Medium: anchor 12.6 m over the hall floor, 6 m from each lip of the 12 m chasm, rope end 0.64 m above floor level. Large: anchors 14.1 m over the gallery floor, 4 m from each lip of the two 8 m gaps, ends 2.1 m above the floor. Every hanging grip stays above the chasm Gap hazard.
- **Doorway glow (JAM-071 fix, Lewis: "glowing part flush so you cant see outside"):** the glow card fills the doorway flush with the room-side wall face (1 cm in, 5 cm oversize buried in the jambs, lintel and floor), so nothing beyond the opening shows from any angle. The exit triggers now start at the card, so touching the glow sends her.
- Pits and spikes are `WaterHazard` (Gap) volumes; each section has a `Checkpoint`. Warm point lights (no shadows) per room; skylights let the sun in.
- **Exterior textures:** the concept map's SM_JungleTemple* instances rendered with the URP default grey Lit because their FBX importer imports no materials (JungleTempleAsset only assigns them on the PF_JungleTemple* prefabs). Scene instances now use M_JungleTemple / 2 / 3.
- Rebuild: Blender `SourceArt/Blender/scripts/ti_build.py` (then export), Unity menu `GameJam/World/Temple Interiors/1, 2, 3`. Placeholder cubes (Temple_*_PlaceholderCube) are untouched and unused.

### 7.7 Warning: Gab's JungleMapBuilder wipes integration
`Assets/_Game/Scripts/Editor/JungleMapBuilder.cs` (menu `Tools/Jungle Map/Rebuild Jungle_Map_Main`) **regenerates the scene from scratch**. Gab's d378c43 did this from a pre-JAM-039 copy and dropped the Player, camera rig, far clip, fog volume, ambience, LOD variants and chunk streaming (the JAM-052 problem). Never run it on a scene carrying our integration; it also recreates terrain. The proposal to keep gameplay in a separate additive scene so builder re-runs stop wiping integration was not adopted; the concept map is now the source of truth. `GameJam.Editor.asmdef` references URP because of that script. Also: a pre-existing missing script on the Environment Manager and BK vendor profile are not ours to edit.

---

## 8. Audio

Spec: Docs/Mechanics/Audio.md. Files: `Scripts/Runtime/Audio/` (`PlayerAudio`, `SoundCue`, `GameAudio`, `SurfaceResolver`, `AmbienceBed`, `FootPlantDetector`, `PlayerAudioCues`), `Assets/_Game/Audio/` (`GameMixer.mixer`, `Config/` with 37 cue assets plus `PlayerAudioCues.asset`, `VO/`, `SFX/<category>/`), `Prefabs/Audio/JungleAmbience.prefab`, menu `GameJam > Audio > Run All Setup` (AudioSetup.cs, re-runnable). Tickets: JAM-037, 038, 040, 046. Rows: Docs/Voice.csv (70 lines written), Docs/SFX.csv.

**Voice.** All Canopy Scout lines via ElevenLabs, voice **"Carla - Warm & Friendly Aussie" (id vA1I2hWbJ7X1SEeQL45Y, en-australian)**, chosen by the coordinator 2026-12-05 as the only English "Carla" in the library. Model eleven_v3, prompts like "[grunts] Hup!", 2 takes per line. Scope was cut to **19 lines** after a first 70-line plan (Lewis: keep it small); 19 delivered with 38 takes (864 credits), masters and alternates in `SourceArt/Audio/Voice/`, trimmed mono wavs in `Assets/_Game/Audio/VO/`. Clips on disk (19): VO_JUMP_01/02, VO_HARDLAND_01, VO_LEDGEGRAB_01, VO_CLIMBUP_01, VO_EDGECATCH_01, VO_WALLJUMP_01, VO_ATK1/2/3_01, VO_BARK_01/02, VO_HURT_01/02, VO_DEATH_01, VO_RESPAWN_01 ("Rise... I need help."), VO_FALL_01/02 (annoyed long-fall lines), VO_ROPEREL_01. Approval state in Voice.csv is "pending Lewis"; nobody has auditioned the takes.
**Rejected or removed (clip files kept on disk, cues unassigned):** VO_ATK3_01 (the "yahhh" on combo 3, Lewis JAM-046); VO_ROPEREL_01 "Whoo!" (JAM-063); the other ~51 lines in the 70-line Voice.csv plan were never generated.

**SFX.** 22 cues in 24 clips (ElevenLabs Sound Effects, ~1,100 credits, about 270 credits went on now-unused cues): knife swings and stone/flesh impacts, rope grab/creak/swing/release, rock crumble (x2), rock scrape, climb pull-up, footsteps (dirt x2, stone x1 plus pitch variation), landing light/heavy, roll, vault (VAULT_02 used, 01 near silent), wall-run loop, wall jump, edge catch, death, respawn. Gaps: loops not verified seamless, ROPE_RELEASE_01 quiet and may hiss, one stone footstep clip only, no captions, no music.

**Mixer.** `GameMixer.mixer`: Master > Music, SFX (> Ambience, Footsteps), Voice. Exposed dB parameters MasterVolume, MusicVolume, SFXVolume, VoiceVolume, AmbienceVolume, FootstepsVolume. User sliders via `GameAudio.SetUserVolume01` (PlayerPrefs `audio.vol.<param>`). Ducking is code, not a snapshot: during a voice line music drops 6 dB and SFX 3 dB (attack 0.06 s, release 0.5 s), added on top of the slider value. The mixer was built by reflection on `UnityEditor.Audio` (a deviation from the audio-setup-mixers skill advice, logged). Editor compile once broke after apply (Mono fd error) and needed a restart.

**Rules.** One voice line at a time; a new line interrupts only at equal or higher `voicePriority`; per-cue cooldowns 0.12-1 s; bark 4 s; VO_FALL 30 s. **Long fall:** a total drop over 10 m (landing, ledge grab or rope grab) queues VO_FALL, played 0.9 s after she moves again, expires after 25 s. Teleport/disable/respawn stop all loops and clips; a missing cue is silent with one warning. All player cues are 2D. `PlayAnnoyed` is the fallVO cue used by water hazards.

**Footsteps by foot-plant detection (JAM-046, Lewis: footsteps "don't work").** `FootPlantDetector` watches the humanoid foot bones and fires when a lifted foot returns to its floor height (grounded Normal mode, speed at least 0.78 m/s, not rolling/vaulting/wall-running, quiet 0.14 s after landing). The earlier distance-stride method was replaced. Step clips trimmed to 0.16-0.22 s at -6 dBFS, `stepLevel` 0.42, pitch 0.92-1.08 and never within 0.04 of the last. Combat stance has a timed plant fallback at strafe phase 0.0 and 0.5. Turn-in-place plants also fire steps.

**Surface types.** `SurfaceResolver.Resolve(RaycastHit)`: terrain by dominant layer name (Dirt, Path, Grass, Rock...), other colliders by an optional `SurfaceTag` or rock/wood names, else Default. STEP_DIRT on Dirt/Path/Grass, STEP_STONE otherwise. The same resolver feeds dust.

**Ambience.** `JungleAmbience.prefab` (AmbienceBed; canopy and wind), placed in the concept scene. SFX.csv lists AMB_CANOPY and AMB_WIND rows.

**Events for other systems.** `PlayerAudio.Footstep(pos, surface, speed01)` and `Landed(pos, surface, impact01)` drive VFX; `PlayHurt/PlayDeath/PlayRespawn/PlayBark/PlayImpact` serve health and enemies.

---

## 9. VFX

- **Surface dust (JAM-044, 046).** `PlayerSurfaceFx` + `SurfaceFxPool` + `SurfaceFxConfig` (`Assets/_Game/VFX/Surface/SurfaceFxConfig.asset`, builder `GameJam/VFX/Build Surface FX Assets`). Three pooled world-space systems (dust, flecks, pebbles) via EmitParams, per-surface looks (dirt/path puffs, green grass flecks, rock grit), landing rings, roll trail, ledge/shimmy crumble debris, wall-run scuffs, hand bursts on ledge grab and edge catch. Hooks onto `PlayerAudio` Footstep/Landed and ledge/roll/wall-run events, so dust fires on foot plants. Scale 1.3. **Lewis reported dust did not show (JAM-046);** root cause was a texture/material with 5.7 percent alpha plus soft particles, with grass lowest; fixed and measured, not yet seen by Lewis. Target worst case below 0.3 ms.
- **Stylised water (JAM-062).** `Assets/_Game/VFX/Water/`: `Water.prefab` (URP shader: depth-tinted colour, shore and intersection foam, animated normal ripples, soft edge, cheap fake reflection, world-space shading) and `WaterSplash.prefab`. Needs the Depth and Opaque textures (on for PC, off on the Mobile tier). Cost about +0.26 ms full-screen at 1080p. Works with the volumetric fog depth.
- **Fog:** see 7.2. **Terrain triplanar:** 7.2. Rope braid visual: 4.4.
- Screenshots for these are under `Screenshots/JAM-0xx` (local only, not committed).

---

## 10. Process rules Lewis set

1. **Agents never play-test; Lewis tests.** Notes of 2026-12-06: from JAM-040/041/043/044/045 and JAM-048 onward, agents skip Play/smoke tests, screenshots and profiling; "compile + console 0 errors only". Human QA owns acceptance and only a human marks a ticket Accepted. Earlier agent Play-mode runs are recorded as evidence only.
2. **One owner per asset.** Announce ownership before touching a .unity, .prefab, Blender or binary file; queue edits to the same scene/prefab. The coordinator dispatches from the main session. Modellers do not touch Scripts/Prefabs/scenes/controllers/.meta; scripters do not edit .blend files.
3. **Push only when Lewis says.** Lewis explicitly controls the first GitHub push and later ones (e.g. "push JAM-046/047/048 to main when done" is the same flow as b707baa). Until authorised, everything stays local. Check rights, staged diff, large files, LFS, a fresh clone before the first push.
4. **ElevenLabs credits.** Generations spend Lewis's credits and are not repeated to retry. Voice work was approved in batches of about 4 nodes with a local allow rule in `.claude/settings.local.json` (not committed); the scope was cut to 19 voice lines. Account usage is unreadable (insufficient scope), so remaining credits are unknown. Public voices need ElevenLabs terms checked. If the connector is unavailable, hand voice generation to Lewis.
5. **Keep scope small ("it's a game jam").** Lewis cut JAM-026 (deferred the rest to JAM-030 "speed-up"), cut voice to 19 lines, accepted agent smoke only for several tickets, and queued polish behind features. Prefer the minimum that reads in play.
6. **Ask, don't guess, on ambiguous design wording.** The ledges misread: a request about "ledges" was first built as stepped climb-route staircases (JAM-054b) and then as a free-climb mechanic (JAM-056/057); what Lewis meant was flat, lowered ledges on the cliffs (JAM-058). Both builds were wasted. When wording like "wall grabable" or "climbable" could mean more than one mechanic, ask which, and record the assumption on the ticket.
7. **Skill discipline.** Use find-skills at kickoff and for new capability gaps; read selected SKILL.md in full and pass paths to delegates; record discovery queries (most found nothing). Setup changes do not start production.
8. **Never commit secrets** (.mcp.json, credentials, unapproved recordings). Backups (`AgentScripts/backups`), `Screenshots/` and `AgentScripts/` are excluded from pushes. Move assets inside Unity so .meta GUIDs travel.

---

## 11. Open items and known gaps

**Awaiting Lewis QA (applied but not play-tested by anyone):** JAM-032 vault spasm, JAM-033 knife combos (real mouse), JAM-034/035/037 rope visual with the 96-bone rope under swing, JAM-036 planar swing, JAM-040 audio wiring, JAM-041/042/043/044/045 jungle optimisation, fog, 1.3x, dust, knife, JAM-046 footsteps and dust retest, JAM-048 turn-in-place, JAM-051 health and strafe, JAM-054 trees, JAM-059/061/062/063 rope climb, tutorial course, water, rope feel. Docs/ManualQA.md has the checklists (the "Build check 2026-12-06" section still says release "whoo", which JAM-063 removed).

**Partial or in progress:**
- JAM-064 river crossing as ONE 12 m rope: applied, not play-tested; landing is close to the wall-run chasm (move that section ~6 m south if it feels cramped).
- JAM-053 traversal on nature: PARTIAL. Vaulting on rocks unsolved (0-2 of 74), trees untouched, ledge success 46/163, wall-run 332/2168.
- JAM-058 cliff terracing: PARTIAL. 7 big cliffs unresolved (7.4).
- JAM-061: climb ropes for tall cliffs not placed; beams and fin are plain boxes.
- JAM-030 (deferred from JAM-026): vault hand height per obstacle, climbRootMotionScale re-derivation, LedgeDrop and corners with new clips, real Space-key test: queued.
- JAM-023 RopeTest greybox: queued, never built (RopeDev exists instead).
- JAM-003/004/002 template tickets (first prop, standalone build playtest, one greybox loop): still Draft. No standalone player build has been made or human-tested.
- Combat is a stub: no enemies, no AI, no damage dealt (monkey and golem assets only).
- No music, no captions component (Voice.csv holds subtitles).

**Known defects:** hat brim and braid clip into floor mid-roll (12 cm) and upper arms in rope grip; ClimbUp calf 3 cm into wall; a pre-existing missing script on the Environment Manager; one run drifted 6-14 m/s with no input while virtual input devices were present (unconfirmed); shimmy hand stride 0.17 m vs 0.32 m code stride; roll boundary near 2.85 m; Jungle_Map_Main concept terrain changed under the chunk rocks.

**Rights questions (all block the first push per the board):**
1. CC4 "Female Base Mesh.fbx" rig and mesh under the Scout: licence unconfirmed (ASSET-003/004), also Lewis's hair-style.zip and the tile pack.
2. Jungle Knife texture sheet (TEX-KNIFE-SHEET-001) and the temple, golem and monkey sheets: supplied by Gab, authorship and licence "to be confirmed before public redistribution".
3. ElevenLabs terms for the library voice Carla (commercial use of library voices) and for the generated SFX.
4. Rope braid textures: Lewis's own pipeline, recorded as team-generated (ASSET-012). Poly Haven rocky_trail is CC0.

---

## 12. Where things are

| What | Path |
|---|---|
| Team board, handbook | `Docs/Board.md`, `Docs/PRODUCTION.md`, `AGENTS.md`, `CLAUDE.md` |
| Mechanic specs | `Docs/Mechanics/{Audio,Combat,Health,KnifeMelee,RopeSwing,WallRun}.md` |
| Human QA record | `Docs/ManualQA.md`, `Docs/QA/` |
| Data tables | `Docs/Voice.csv`, `Docs/SFX.csv`, `Docs/Assets.csv` |
| Entry scene | `Assets/_Game/Scenes/GAB_THIS_IS_THE_CONCEPT_MAP_USE_THIS_ONE_YOU_CUNT.unity` |
| Other scenes | `Assets/_Game/Scenes/{CharacterTest,RopeDev,Jungle_Map_Main}.unity`, `Jungle_Chunks/`, `Backup/` |
| Player prefab and configs | `Assets/_Game/Prefabs/Player.prefab`, `PlayerMovementConfig.asset`, `PlayerCameraConfig.asset` |
| Player scripts | `Assets/_Game/Scripts/Runtime/Player/` |
| Rope scripts and assets | `Assets/_Game/Scripts/Runtime/Rope/`, `Assets/_Game/Prefabs/Rope/` |
| World scripts | `Assets/_Game/Scripts/Runtime/World/` (Checkpoint, WaterHazard, ChunkStreamer, ChunkManifest, `Traversal/`) |
| Audio scripts and assets | `Assets/_Game/Scripts/Runtime/Audio/`, `Assets/_Game/Audio/` |
| VFX scripts and assets | `Assets/_Game/Scripts/Runtime/VFX/`, `Assets/_Game/VFX/{Surface,Water,VolumetricFog,Terrain}/` |
| Combat | `Assets/_Game/Scripts/Runtime/Combat/IDamageable.cs`, `Assets/_Game/Prefabs/Knife/` |
| Editor tools | `Assets/_Game/Scripts/Editor/` (importer, controller builder, audio setup, chunk splitter, tree restorer, hazard wiring, map builder) |
| Character model, clips | `Assets/_Game/Art/Models/CanopyScoutV2/`, `Assets/_Game/Art/Animations/CanopyScout/`, `.../Masks/` |
| Environment art | `Assets/_Game/Art/Environment/RockLOD`, `Assets/_Game/Art/Models/JungleKnife/` |
| Source masters | `SourceArt/Blender/`, `SourceArt/Audio/{Voice,SFX}/`, `SourceArt/References/`, `SourceArt/Textures/` |
| Input actions | `Assets/InputSystem_Actions.inputactions` |
| Local only (not pushed) | `AgentScripts/`, `AgentScripts/backups/`, `Screenshots/` |
| Skills | `.claude/skills/`, `skills-lock.json`, `Setup/` |

## Addendum 2026-12-06 (after first write)
- **Rope air-grab assist (JAM-065).** The catch used to need Jump held; a tap jump missed the river rope by 3.7 m. Now any jump take-off toward a swingable rope within 13 m (35 degree cone, line of sight, never on walk-offs) bends her flight toward the rope (+4 m/s max), holds the full jump arc, and grabs on contact with no button. Tunables: RopeSwingConfig "Air grab assist". Code: Rope/RopeAirAssist.cs, PlayerRopeSwing.cs, PlayerController.SteerAir.
- **Annoyed fall voice only in zones (JAM-067, Lewis: "only in certain parts, I'll tell you when").** Long-fall and water annoyed lines play only inside an AnnoyedVoiceZone (World/AnnoyedVoiceZone.cs); none placed yet. WaterHazard.forceAnnoyedLine overrides per hazard (default off).
- **Course walls (JAM-066).** All generated Slab meshes had inverted top faces; fixed in place and in ClimbRouteBuilder. ClimbSlab uses BK JungleCliff.mat. Plan: replace the wall-run fin and rope beam with a piece from the modeller's interior set later (Lewis).
- **Knife cooldown (JAM-068).** The 'cooldown' after one swing was the combat stance lingering 3 s (strafe lock). combatStanceLinger is now 0.35 s and Sprint cancels it; combo timings unchanged.
- **GUI (JAM-069).** Assets/_Game/Prefabs/UI/GameUI.prefab (uGUI legacy Text; TMP not imported): health bar (fades at full), context hint (rope grab / let go), tutorial prompt panel, pause (Esc/Start: Resume, Restart from checkpoint, Quit). TutorialPrompt trigger zones with {Jump}/{Sprint}/{Attack}... tokens and completeWhen. Docs/Mechanics/UI.md.
- **Tutorial yard (JAM-070).** Spawn moved to (-370.5, 34.45, 372.5) facing west. Order: move/jump step, 3 vault logs, ledge block, shimmy pier over a 9 m pit, knife dummy, then rope swing and wall-run chasm. Checkpoints per section. Known: the shimmy can be skipped by climbing up early; slabs are greybox.
- **Hang-only ledges (JAM-075).** TryFindLedge returns overhang lips with `LedgeInfo.canClimb = false` (hang, shimmy and corners allowed, climb refused, `ClimbRefused` event); a hidden-lip fallback finds lips under a ceiling; `TraversalMoves.ClimbUp` opt-out; `overhangHangEnabled` toggle; the HUD shows the climb hint only when climbing is allowed.
- **In flight:** JAM-073 rock kit (contact sheet from the BK rocks, purpose-built vault pile and cliff-ledge modules) and JAM-074 linear tutorial rebuild (vault pile across the path, shimmy round an outside corner, no bypass). See Docs/STATE.md.
