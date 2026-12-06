# Combat stance and strafe (JAM-051 part 2)

Normal movement is unchanged: she faces the move direction. In **combat stance** she keeps facing the camera and moves 8-way with the strafe clips.

## When the stance is on
- The **Aim** input is held: right mouse button, gamepad left trigger (action `Player/Aim` in `InputSystem_Actions`, wired to `PlayerController.aimAction`), **or**
- within `combatStanceLinger` (3 s) of the last knife swing (the timer restarts while a swing is active).
- Only in Normal control mode (hang, climb, rope, wall run, roll, vault, stagger and death are never in stance). Off otherwise; leaving it returns to the old behaviour exactly.

## What changes in stance (PlayerController.Stance.cs)
- Body yaw turns toward the camera's flattened forward at `stanceTurnSpeed` (540 deg/s). Not while a standing hit holds the legs.
- Movement stays camera-relative, so a diagonal key moves her diagonally relative to her facing.
- Speed cap = `strafeSpeedRun` (4) x CharacterScale; with the Walk modifier `strafeSpeedWalk` (1.5) x CharacterScale. **Sprint is ignored** in stance (leaving the stance on a sprint press would spin her to face the move direction in the middle of a fight).
- Turn-in-place never plays; foot IK is off (PlayerFootIK skips the stance).
- Melee works as before; the UpperBody knife layers play over the strafe. Light hits use the UpperBody layer while in stance; heavy hits and death still use the base layer (then return to the strafe).

## Animator (CanopyScout.controller)
Parameters `Stance` (bool), `StrafeX` / `StrafeY` (floats = local velocity / CharacterScale, her right / forward, clamped to 4 m/s, damped 0.12 s). State `Strafe` (tag Strafe): 2D Freeform Directional, StrafeIdle at (0,0), walk ring r = 1.5, run ring r = 4.0 in the 8 directions. Idle / Locomotion -> Strafe on `Stance` (0.18 s), Strafe -> Locomotion / Idle when `Stance` is false (0.18 s); jump, fall and vault leave it directly. Clips: loop, root rotation + Y baked (Original), XZ not baked; left foot plants at phase 0.0, right at 0.5. The script drives the speed; the clips' root motion is not applied.

## Footsteps and dust
`FootPlantDetector` watches the foot bones, so it should fire on the strafe plants. As a safety net `PlayerAudio` also fires a timed plant when the strafe phase crosses 0.0 (left) and 0.5 (right); a foot that already planted in the last 0.25 s is skipped, so there are no doubles. `PlayerController.StrafePhase` is the phase.

## Rebuild / setup
GameJam > Player > Import CanopyScout Strafe Clips only; Build CanopyScout Animator Controller; Wire Combat Stance Aim Action To Player Prefab.

## Test (Lewis)
Hold RMB (or left trigger) and walk with WASD: she keeps facing where the camera looks and strafes; release it, swing the knife (LMB) and the stance lasts 3 s. Hold Shift (sprint): no change in stance. Hold the Walk modifier: slower strafe. Take a debug hit in stance: upper-body flinch, legs keep strafing.
