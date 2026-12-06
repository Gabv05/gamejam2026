# Knife melee spec (JAM-033)

Owner: Gameplay scripter. Status: draft 2026-12-05 (Lewis: "a knife swing set of animations in all states, combos up to 3 clicks, use a placeholder for now and I'll add the knife in later"). Assumptions at the bottom stand unless Lewis objects.

## One-line example
When the player clicks Attack while standing, walking, running, sprinting or airborne, the knife swings (swing 1); a second click inside the combo window chains swing 2, then swing 3; after swing 3, or when no click arrives in the window, the combo resets once the recovery ends, and a late click starts a new swing 1. After a restart (Teleport) there is no swing, no queued click and no slow-down.

## Input
`Attack` in the Player map of `Assets/InputSystem_Actions.inputactions` (left mouse, gamepad West, Enter). Read in `PlayerMelee.Update` with `WasPressedThisFrame()` (a fresh press only; holding does nothing), the same way `PlayerController` reads Jump. A click made while a mode blocks melee is dropped, not buffered.

## States (PlayerMelee, per-run state on the component; tunables in `KnifeConfig`)
| State | Meaning | Leaves on |
|---|---|---|
| Idle (`ComboStep` 0) | no swing | click -> Swing 1 |
| Swing n (`ComboStep` 1..3, `SwingIsAir`) | the swing runs `SwingTime` 0..duration | see below |

Swing n timeline (seconds from its start, per ground/air set, from the modeller's report):
- `hitStart..hitEnd`: hit window. `OnHitWindowStart` / `OnHitWindowEnd` are raised; `DoHitCheck` is an empty per-frame hook (no enemies yet).
- `comboOpen..comboClose`: combo window (swing 3 has none). A click between `comboOpen - inputBuffer` (0.25 s) and `comboClose` chains: the next swing starts at `max(click time, comboOpen)`.
- `comboClose..duration`: recovery. A click here (or any click on swing 3, or too early) is kept for `inputBuffer`; if the swing ends within that time a new swing 1 starts at once.
- `duration`: the swing ends (`SwingEnded(swing, false)`), `ComboStep` returns to 0.

The ground or air variant is chosen again at the start of every swing (air = airborne for `airVariantDelay` 0.08 s, or rising), so a combo may mix both.

## Allowed and blocked
Allowed: `PlayerControlMode.Normal` only (standing, walking, running, sprinting, jumping, falling). Blocked in v1: Hanging, Climbing, Rolling, Vaulting, RopeSwinging, WallRunning (and so edge catch). A blocked mode refuses a start and cancels a swing in progress (`SwingEnded(swing, true)`, hit window closed first).

## Movement
No turn-lock and no root motion. On the ground the top speed is multiplied by `KnifeConfig.groundMoveMultiplier` (0.85) while a swing is active through `PlayerController.MoveSpeedMultiplier`. At swing start the body turns up to `snapMaxAngle` toward the move direction (moving) or the camera forward (standing) in `snapDuration` 0.08 s; steering is free afterwards.

## Restart, disable, failure paths
- `PlayerController.Teleport` (restart/checkpoint): `Teleported` -> `PlayerMelee.ResetCombo()`: swing cancelled, click buffer cleared, multiplier back to 1, animator trigger cleared, `Attacking` false.
- Disable or destroy of PlayerMelee: same reset, input action disabled, events cleared on destroy.
- Missing `KnifeConfig` or Attack action reference: one error, PlayerMelee disables itself; the rest of the player is unaffected.
- Missing hand bone: `KnifeHolder` warns once and disables (no knife, no grip pose); swings still play and raise events.
- Controller lacks the knife layers/parameters: the driver warns once listing them and skips; swings still run in code.
- Clip length differs from `KnifeConfig` duration by more than 0.05 s: the driver warns once.
- Mode changes mid-swing, repeated clicks, a click on the frame a roll starts: covered above, no stale trigger (the driver clears `Attack` on every swing end).

## Animation contract (PlayerAnimatorDriver, CanopyScout.controller, Adventurer.controller)
Parameters: `Attack` (trigger, raised at every swing start), `ComboStep` (int 1..3), `AttackAir` (bool), `Attacking` (bool, true for the whole swing or chain; authority for leaving the slash states), `KnifeEquipped` (bool, knife in hand).
Layers (default weight 0, set every frame by the driver):
- `UpperBody` (Override, mask `Assets/_Game/Art/Animations/Masks/UpperBodyMask.mask`: Body, Head, both arms, left fingers; no legs, no Root): `None` plus `KnifeSlash1-3` and `KnifeAirSlash1-3`. The legs keep the base layer (Idle, Locomotion, Jump, Fall), so the same in-place clips read standing, moving and airborne with no pop when the player starts or stops moving mid-swing.
- `Grip` (Override, mask `RightHandFingersMask.mask`: right fingers only): `KnifeGrip` loop, weight 1 while the knife is visible.
Clips (modeller, in place, `Assets/_Game/Art/Animations/CanopyScout/CanopyScout_<name>.fbx`): KnifeGrip (loop), KnifeSlash1/2 (about 0.45 s), KnifeSlash3 (about 0.65 s), KnifeAirSlash1-3. Until they exist the slash states borrow the LedgeGrab clip so the code path can be tested.

## The knife (placeholder now, yours later)
`KnifeHolder` (on Player root) finds `CC_Base_R_Hand` under the active visual, makes a runtime child `KnifeSocket` with the socket transform and instantiates the **Knife Prefab** under it. The placeholder is `Assets/_Game/Prefabs/Knife/KnifePlaceholder.prefab` (grey boxes: handle 0.11 m, blade 0.22 m, no colliders). **To use your own knife:** select `Assets/_Game/Prefabs/Player.prefab`, open the Knife Holder component and drop your model prefab on "Knife Prefab". Its origin is the grip, +Y the blade direction (rotate it inside a parent prefab if your model differs), an optional child named `Tip` marks the blade end for damage sweeps. Adjust "Socket Local Position / Euler / Scale" until the blade leaves the fist correctly. Colliders on your knife are switched off at runtime. The knife hides (and the grip pose fades out) while hanging, climbing or on a rope.

## Acceptance (Lewis, human QA)
1. Click once standing, walking, running and sprinting: a swing plays from the upper body while the legs keep moving.
2. Click 1, 2, 3 in rhythm: swings chain 1 -> 2 -> 3; a slow click after the window starts swing 1 again.
3. Click in the air (jump and fall): the air swing plays, then the player lands normally.
4. The hand holds the knife; no knife clipping needed to be fixed by code.
5. No swing while hanging, on a rope, vaulting, rolling or wall running; none left running after a restart; console clean.

## Assumptions
1. "All states" = standing, walking, running/sprinting and airborne; excluded states listed above (v1).
2. One input action (left click); no hold or charge.
3. Damage: see "JAM-080: damage and unlock" below (was out of scope in v1).
4. No camera or time effects (hit stop) in v1.

## JAM-068: single-swing recovery

Cause: the combat stance (PlayerController.Stance) lingered `combatStanceLinger` = 3 s after every swing: strafe pose, body locked to the camera, speed capped to the strafe run speed, sprint ignored, no turn-in-place. The swing itself was fine (KnifeSlash1 0.467 s, hit 0.167 to 0.267 s, 0.2 s tail, 0.12 s exit blend, upper body only, legs free).
Fix: linger now 0.35 s (code default and Player.prefab), and a Sprint press while moving ends the linger at once. Combo chain unchanged (comboOpen 0.267, comboClose 0.4, buffer 0.25). Swing end to full locomotion: before about 0.2 + 0.12 + 3.0 = 3.3 s of restricted movement, after about 0.35 s.

## JAM-080: damage and unlock

Locked knife: until `Ability.Knife` is unlocked (Docs/Mechanics/Abilities.md) `PlayerMelee.ModeAllows` is false, so Attack is ignored, no swing starts (a swing in progress at lock time is cancelled), the knife is hidden by `KnifeHolder` (grip pose follows) and the combat-stance linger after a swing never starts. Holding Aim still gives the stance.

Damage: while the hit window is open `PlayerMelee.DoHitCheck` runs each frame: `Physics.OverlapSphereNonAlloc` at chest height (`originHeight` 1.2 m above the feet) with radius `reach`, trigger colliders included, player colliders skipped. Each collider's `GetComponentInParent<IDamageable>()` that is alive, not already hit by this swing id, whose nearest surface point is within `reach` and inside the forward cone (`arcDegrees` total, flat) gets `TakeDamage(damage, player position, knockback)`. A target that returns false (invulnerable) is retried later in the same window; one that returns true is never hit again by that swing. The first accepted hit of a swing plays the flesh impact (`PlayerAudio.PlayImpact(true)`); the stone ray in PlayerAudio is unchanged.

KnifeConfig (asset `Assets/_Game/Prefabs/Knife/KnifeConfig.asset`): `damagePerSwing` 34 / 34 / 40 (a 100 health target dies in 3 hits), `reach` 1.8 m, `arcDegrees` 120, `originHeight` 1.2, `hitMask` Everything, `knockbackOnLastSwing` true (swing 3 asks for the heavy reaction). No per-frame allocation (fixed buffers of 64 colliders and 16 targets per swing). Tests: `Assets/_Game/Tests/EditMode/AbilityAndMeleeTests.cs`.
