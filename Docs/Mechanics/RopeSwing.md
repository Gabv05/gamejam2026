# Rope swing mechanic spec (JAM-021 / JAM-022 / JAM-023)

Owner of this document: Coordinator. Status: assumptions 1-3 CONFIRMED by Lewis 2026-12-05 (body gyro = momentum accumulator; stacking = chained ropes incl. different heights; no rope climbing in v1). Assumptions 4-5 (camera, rope visuals) stand as stated unless Lewis objects.

## One-line example
When the player jumps, falls or hangs within reach of a rope while holding Jump (or presses it), they catch it and swing; pumping the movement keys in time with the swing stores energy; pressing Jump releases and launches them along the swing's tangent with the stored speed; they can catch the next rope in the chain mid-air or transfer between ropes. After a restart no rope is held, all ropes hang at rest and the momentum store is zero.

## Terms
- **Rope** (RopeAnchor): a fixed anchor point overhead, a length L (about 4 to 8 m) and a rest direction straight down. It has a visual (segmented line/mesh) but no Rigidbody. Ropes are placed in the level and can be chained in rows ("stacked": several ropes within transfer reach of one another, including at different heights) so the player traverses between them.
- **Momentum accumulator (the "body gyro")**: Unity has no BodyGyro; the Roblox behaviour is reproduced as a small struct, `RopeMomentum`, that stores the swing's angular momentum vector about the anchor (rope-local frame), updates each frame (gravity torque, pumping, damping), and converts to and from linear velocity at attach and release. It is the single owner of swing state. It is not a physics body; the player is moved by CharacterController.Move so collisions stay consistent with the rest of the game.

## Model
- Spherical pendulum, rope length L (constant while swinging; optional climb later). State: angular velocity vector w (rad/s) about the anchor and the bob direction d (unit, from anchor to hands).
- Per frame (dt clamped like PlayerController): gravity torque, g*sin(angle) tangent acceleration; pump: movement input along the current swing tangent adds angular acceleration only while moving with the swing (input aligned with tangent velocity), scaled by `pumpAccel`; damping `airDamping` small; clamp `maxSwingAngle` (e.g. 80 degrees) and `maxAngularSpeed`.
- Attach: incoming linear velocity v at radius r converts to angular momentum (w = r x v / |r|^2), clamped; vertical velocity contributes to the swing; the player is snapped to the rope over a short blend (grab time ~0.15 s) so there is no pop.
- Release (Jump): linear velocity = w x r (tangent) times `releaseBoost`, plus a small upward kick, handed to PlayerController.ApplyAirImpulse; `releaseCooldown` blocks re-catching the same rope for ~0.4 s.
- Multi-rope traversal: while swinging, a catch volume (radius `catchRadius`, e.g. 1.2 m) around each other rope's grab height checks for a rope within reach in front of the swing direction; holding Jump near it during/after release catches it. Momentum carries across (angular momentum recomputed from the release velocity at the new rope), so stacked ropes chain. A transfer takes an animation (RopeCatch) of ~0.25 s blended from the mid-air pose.
- Ledge interplay: a rope release near a ledge still goes through PlayerLedgeClimb (falling grab). Roll/land after a long drop works as normal.

## States and animation parameters (Animator, driver)
PlayerControlMode gets `RopeSwinging`. Parameters: `RopeSwinging` (bool), `SwingLean` (float -1..1 forward/back from angular velocity), `SwingSpeed` (0..1), triggers `RopeGrab`, `RopeRelease`, `RopeCatch`. Clips (JAM-022, modeller, Canopy Scout rig): RopeGrab (reach and catch), RopeHang (loop, two-hand grip), RopeSwingForward and RopeSwingBack (lean poses, blended by SwingLean), RopeRelease (BACKFLIP dismount, ~0.6-0.7 s, visual only, in place), RopeReachAir (airborne Tarzan reach, arms out to catch the next rope; loop until catch or landing), RopeCatch (mid-air reach and close on the next rope). All holding clips use an authored finger grip wrapped round the rope (Lewis 2026-12-05). Flow after release: RopeRelease -> RopeReachAir -> RopeCatch, or Fall/Land/Roll on a miss.

## Acceptance (for Lewis, human QA)
1. Run and jump at a rope: catch without a pop; momentum feels like a pendulum.
2. Hold a direction to pump: swing arc grows to a cap, no jitter at the extremes; release with Jump launches along the tangent and lands where the arc suggests.
3. Two or three ropes in a row: catch the next one mid-air, keep momentum, traverse all of them; missing a catch lets you fall normally.
4. Restart/teleport resets the momentum store; no rope remains held.
5. Console clean; no collision tunnelling with walls or the floor under the arc; the camera follows without making you ill.

## Assumptions to confirm with Lewis (do not block the first build)
1. "Body gyro" = a momentum accumulator as above, not a physics joint or a Roblox port.
2. "Stacking ropes" = ropes chained in sequence (and at different heights) that you swing between, not ropes hanging off other ropes or one long climbable rope.
3. ~~No rope climbing in the first pass.~~ Superseded by JAM-059 (Lewis 2026-12-06): ropes climb, and the swing is aimed. See the JAM-059 section.
4. Camera: the existing follow camera, adjustable later.
5. Rope visuals: simple segmented rope from the Rope.png contact sheet; swing physics do not simulate rope bending.

## Tickets
JAM-021 core (scripter), JAM-022 clips (modeller, Blender Batch 5), JAM-023 rope prefabs + test course (level designer, new scene RopeTest.unity).


## JAM-059: climbing, aimed swing, water and checkpoints (2026-12-06)

Status: code applied, compiled, not play-tested (Lewis tests). Owner: gameplay scripter. Spec by Lewis: "add ropes for ones too big to climb up and make it so we can climb up ropes with animations ... rope swinging so we can aim where to swing as we are doing it".

### One-line examples
- When she hangs on a climbable rope and the swing is calm (grip slower than `climbEngageSpeed`, 1.5 m/s), W slides the grip up the rope and S slides it down at `climbSpeed`; at the top, holding W plays RopeTopOut and she ends standing on the ledge at the anchor; holding S at the bottom steps her off (ground within `stepOffHeight`) or lets go. After a restart no rope is held and every rope hangs at rest.
- When she swings, the swing plane turns toward where the camera looks (flattened) at `aimTurnRate` degrees per second; W pumps while swinging toward the aim and S while swinging away (JAM-063: both-way pump, no brake), Jump releases and flies toward the aim. After a restart the momentum store is zero.
- When she enters a WaterHazard (or gap-fall volume) a splash plays, she says the annoyed line, and after 0.8 s she is back at the last Checkpoint she entered.

### Controls (rope)
| Input | Calm hang on a climbable rope | Swinging (grip faster than 1.5 m/s) or non-climbable rope |
|---|---|---|
| W | climb up (top out at the top) | pump on the forward swing (toward the camera aim), timed with the motion |
| S | climb down (step off / let go at the bottom) | pump on the back swing (away from the aim), timed with the motion; no brake: with no W/S the swing dies away slowly (`idleDamping`) |
| Shift + W / S | pump from rest (start a swing toward / away from the aim) | pump |
| A / D | unused (optional plane steer `planeSteerDegPerSec`, off) | unused |
| Mouse / camera | she turns to face the aim; the swing plane turns toward it | the plane turns toward it at `aimTurnRate`, the release is aimed |
| Jump (fresh press) | backflip dismount away from the way she faces (`dismountSpeed` 2.5 m/s) | release: tangent x `releaseBoost`, horizontal part turned toward the aim when within about 100 degrees of it; a rope in reach takes the momentum instead (chain) |

A key held through the catch, or through braking down to a calm rope, does not start a climb until it has been released once (no surprise climbing).

### Design choices
1. **Climb vs swing: climbing damps the swing, and only runs while the swing is calm.** W/S climb only below `climbEngageSpeed` (1.5 m/s) and keep climbing until the grip exceeds `climbKeepSpeed` (3 m/s). While W/S climb, the angular velocity decays at `climbSwingDamping` (3 per second) so the rope settles. Above the engage speed W/S pump the swing (JAM-063). There is no speed gate beyond that.
2. **Pendulum length = grip distance from the anchor.** `RopeMomentum.SetLength` conserves angular momentum about the anchor (r squared times w): climbing up spins the pendulum faster, down slows it, then the usual angle and speed caps apply. Swinging from any grip height works; a grab never snaps to the usual range (the clamp only applies to the climb itself).
3. **The grip slides along the rope's line.** The pendulum is a straight line anchor to grip; the bone-chain visual bends slightly while swinging and is straight when calm, which is when you climb. A climbable rope is drawn full length (it continues below the hands); a non-climbable rope still ends at the hands. The hand IK targets are computed from the same grip point (`Momentum.BobOffset`), so they follow the grip. `PlayerRopeHandIK.climbWeight` (1 = hands pinned to the grip, the right setting for the one-pose placeholders; lower it to about 0.3 to 0.5 when the hand-over-hand clips arrive).
4. **Top out.** Per rope `RopeTopOutMode`: Auto (default), Target (use `topOutTarget`: position = standing spot, forward = facing) or None. Auto probes from the anchor: ground within `topOutMaxBelowAnchor` (2.4 m) below to `topOutAboveAnchor` (0.4 m) above the anchor, flat (normal.y at least 0.7), above her feet, with `topOutHeadroom` x `topOutRadius` standing room, nearest first (0.5 to 3 m, capped by `topOutReach`), preferring the cliff side (`RopeAnchor.topOutDirection` if set, else the direction of the nearest wall beside the rope at hand height). No spot: she stops at `RopeAnchor.topStopDistance` (1.1 m) below the anchor and the probe reason is in `PlayerRopeSwing.LastTopOutReason`. The top out is script-driven in RopeSwinging mode (up to the ledge height, then over the lip), then `EndExternalControl(grounded)` and a final snap to the probed spot; hands are off the rope (IK weight 0). Duration is `RopeSwingConfig.topOutDuration` (1.6 s) until the modeller's RopeClimbTopOut clip length is read by the driver.
5. **Aim.** The camera aim is `PlayerController.CameraForwardFlat()`. The plane turns by at most `aimTurnRate` (110 deg/s) per second, always by the smaller turn (the plane is a line: either sense counts), so it never flips; the existing planar damping keeps the swing planar and stable. Off-plane pumping is discarded by the plane as before. The release redirects the horizontal velocity toward the aim (`releaseAimBlend`, 1) when the swing is moving within about 100 degrees of it, so releasing on the back swing still goes backward. Below `dismountBelowSpeed` (1 m/s) the release is the backflip dismount instead.
6. **Aim arc.** `RopeAimIndicator` (added to the player at run time) draws the ballistic path of the predicted release (`PlayerRopeSwing.PredictRelease`) as a thin LineRenderer, 24 points, one Linecast per segment, hidden while climbing or topping out. Toggle: `RopeSwingConfig.showAimIndicator` or `PlayerRopeSwing.AimIndicatorEnabled` at run time. Assign `aimArcMaterial` so the shader survives a build.
7. **Water and checkpoints.** `Checkpoint` (trigger; the last one entered becomes the respawn point via `PlayerHealth.SetCheckpoint`, snapped to the ground below its respawn transform). `WaterHazard` (trigger; kind Water splashes, kind Gap does not; the annoyed line is `PlayerAudio.PlayAnnoyed` (the `fallVO` cue); after `respawnDelay` 0.8 s `PlayerHealth.RespawnAtCheckpoint`, which teleports and clears every module; no damage unless `damage` is above 0). With no checkpoint set, the death respawn point order applies (PlayerSpawn). Wire a scene with the menu World > Course > Wire Hazards And Checkpoints (WaterHazard_Volume*, Hazard_GapFall*, Checkpoint_*).

### Animator contract (JAM-059)
Parameters: `RopeClimbing` (bool: on a climbable rope and climbing or hanging calm), `RopeClimbSpeed` (float -1 down to +1 up), trigger `RopeTopOut`. States: `RopeClimb` (1D blend on RopeClimbSpeed: RopeClimbDown -1, RopeClimbIdle 0, RopeClimbUp +1) and `RopeTopOut`. Placeholders until JAM-060: all three climb children are RopeHang (up plays at 1.8x, down at 1.4x), TopOut plays ClimbUp. Swap: import CanopyScout_RopeClimb{Idle,Up,Down,TopOut}.fbx (importer rows are in place), then GameJam > Player > Build CanopyScout Animator Controller; the real clips replace the placeholders and the time scales return to 1. Match `climbSpeed` to the measured clip speed.

### Tunables (RopeSwingConfig)
Aim: `aimSwing`, `aimTurnRate` 110, `brakeDamping` 2.5, `releaseAimBlend` 1, `dismountBelowSpeed` 1, `dismountSpeed` 2.5, `showAimIndicator`, `aimArcSeconds` 1.6, `aimArcMaterial`.
Climb: `climbSpeed` 1.1, `climbSmoothing` 0.15, `climbEngageSpeed` 1.5, `climbKeepSpeed` 3, `climbSwingDamping` 3, `climbCycleMetres` 0.45, `bottomMargin` 0.35, `topOutHold` 0.15, `bottomLetGoHold` 0.25, `stepOffHeight` 0.8, `topOutDuration` 1.6, `topOutReach` 2.6, `topOutMaxBelowAnchor` 2.4, `topOutAboveAnchor` 0.4, `topOutHeadroom` 1.8, `topOutRadius` 0.35.
Per rope (RopeAnchor): `climbable` (default on), `swingable` (default on; off = holds and climbs but settles instead of swinging), `topStopDistance` 1.1, `topOutMode`, `topOutTarget`, `topOutDirection`.

### Acceptance (Lewis, JAM-059)
1. Catch a rope low on a cliff: hang, W climbs smoothly to the top, S climbs down; the hands stay on the rope.
2. At the top of a cliff rope whose anchor is at the ledge: W climbs over onto the ledge and she stands there, facing away from the rope; with no ledge she stops below the anchor.
3. S at the bottom: ground close steps off, otherwise she lets go.
4. Swing a chain rope: turn the camera while swinging and the swing turns with it; W pumps toward the aim, S pumps the back swing; Jump flies toward the aim (aim arc removed in JAM-063); she can still catch the next rope.
5. Fall into the water volume: splash, annoyed line, back at the last checkpoint after about 0.8 s, no rope held, no stuck animator state.
6. Console clean.


### JAM-063 (2026-12-06): swing feel
- Whoo VO removed: `ropeReleaseVO` is unassigned in PlayerAudioCues.asset and AudioSetup no longer assigns it (the clip VO_ROPEREL_01.wav and Cue_VO_RopeRelease stay). The ROPE_RELEASE whoosh still plays.
- Pump both ways: W pumps while the swing moves toward the aim, S while it moves away; hold W through the forward swing and S through the back swing. `brakeDamping` is gone; `idleDamping` 0.12/s slowly damps a swing with no W/S input. Camera aim still turns the plane. Cap `maxSwingAngle` 75.
- Release: the real tangent velocity (`releaseBoost` 1.0, horizontal part turned toward the aim), plus `releaseUpKick` 1.71 m/s up. No other clamp (air momentum is kept through the flight). Dismount backflip below 1 m/s stays.
- The aim arc is off (`showAimIndicator` false, RopeAimIndicator is no longer added at run time; the class stays).
- A rope that W/S would climb (default `climbable` on) does not pump from rest with W/S: use Shift+W/S, or set `climbable` off on swing-only ropes such as the river rope.

## JAM-065: air grab assist (river rope reach)

Diagnosis (edit-mode integration with the real configs, lip z 330.05, root y 31.3, rope line z 319.0, hands about 2.52 m above the root): an unassisted sprint jump (9.1 m/s, Jump held) only reaches the catch radius at t = 1.04 s with the hands at y 29.2, about 0.6 m above the rope tip, falling 21 m/s, so it catches only by luck at the very end. A Jump tap (the early release cuts the arc by x0.45) closes to 3.7 m and misses; 6 m/s misses by 4.4 m. Catch also needed Jump held or pressed in the last 0.2 s. No facing or height band gates it.

Behaviour now (all in RopeSwingConfig, section "Air grab assist"):
- `autoGrabInAir` (on): airborne contact within the catch radius grabs without a button. The Jump-hold grab still works.
- `airAssist` (on): on a Jump take-off (never on a walk-off), the nearest swingable, free rope within `assistRange` (13 m; `assistStandingRange` 6 m when take-off speed is below `assistMinSpeed` 4 m/s) and `assistConeAngle` (35 degrees of velocity, or facing when slow), with line of sight, is planned with `RopeAirAssist.Plan`: the highest arrival height on the grippable span (anchor + 1.5 m to the rope end + 0.4 m, no lower than `assistMaxDrop` 4.5 m below take-off hands) that needs at most take-off speed + 0.7 x `assistMaxBoost` (else up to max(speed + 4, `assistTopSpeed` 11)). Velocity bends toward the rope at `assistAccel` 30 m/s squared, never slows her, re-planned every frame.
- `assistHoldsJumpArc` (on): while homing, releasing Jump does not cut the arc.
- Ends on: steering input more than `assistBreakAngle` (70 degrees) from the rope (deliberate jump past), passing the rope line, landing, another air impulse, `assistMaxTime` 2.5 s, or the plan becoming unreachable.
- Controller API: `PlayerController.SteerAir(v)`, `EndAirSteer()`, `HoldJumpArc()` (no Jump animator trigger).
