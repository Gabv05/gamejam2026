# Wall run mechanic spec (JAM-027 / JAM-028)

Owner: Coordinator. Status: draft 2026-12-05 (Lewis: "make wall running with animations"). Assumptions at the bottom stand unless Lewis objects.

## One-line example
When the player sprints or leaps alongside a near-vertical wall at a shallow angle, they run along it for up to about 1.2 s on a gentle arc; pressing Jump kicks them off and away from the wall (diagonally forward and up), which can land them on another wall, a ledge or a rope; letting the timer run out or steering away drops them into a normal fall. After a restart there is no wall run, the per-wall lockout is clear and the timer is zero.

## Rules
- **Entry:** airborne (from a jump or walk-off), horizontal speed >= about 4.5 m/s, a wall within about 0.7 m to the left or right of the capsule, wall normal near horizontal (|n.y| < 0.3), angle between the travel direction and the wall plane <= about 35 degrees (running along it, not into it), and the move input held forward (character-relative). Not from the ground directly, not while rising faster than a jump's initial speed, not into a wall face that is a ledge the grab would take (ledge grab keeps priority).
- **Run:** speed along the wall is kept (or eased to a set wallRunSpeed about 6.5 m/s); vertical: a small upward kick at entry (about 1.5 m/s) then reduced gravity (about 0.3x) so the path is a shallow arc; max duration 1.2 s; the body sticks to the wall at a fixed offset; the run ends early if the wall ends (probe ahead), the player steers away, or hits an obstacle.
- **Wall jump:** a fresh Jump press during the run launches away from the wall: wall normal * about 5 m/s + up about 6.5 m/s + forward speed kept; lockout on that wall (cannot re-run the same wall until grounded or 0.6 s and a different wall); alternating between two facing walls is allowed (classic chimney), but each run still has the 1.2 s cap and the same wall cannot be re-entered, so there is no infinite climb.
- **Exit:** timer out or wall end -> fall (FallLeap pose), landing tiers as normal (Land / roll); ledge grab and rope catch work from a wall-run exit or wall jump.
- **Restart, Teleport, disable:** clear the run, the timer and the lockouts.

## States and animation parameters
PlayerControlMode gets `WallRunning`. Parameters: `WallRunning` (bool), `WallSide` (float, -1 wall on the left, +1 wall on the right), triggers `WallRunStart`, `WallJump`. Clips (JAM-028, modeller, Canopy Scout rig, in place): `WallRunLeft` (loop, wall on the left: body leaning toward the wall, left-side feet planting on the wall), `WallRunRight` (loop, mirror), `WallJumpLeft` and `WallJumpRight` (one-shot push off the wall, ends blending into FallLeap or JumpLeap), plus `WallRunEnterLeft/Right` optional short catch steps (about 0.2 s) if the blend from FallLeap reads badly.

## Acceptance (Lewis, human QA)
1. Sprint and jump along a wall: wall run starts, legs run on the wall, about 1 s, then a natural fall.
2. Jump during the run: kick off away from the wall and land, or chain to a facing wall; never an infinite climb.
3. No wall run when running straight into a wall (ledge grab or a stop instead), none from standing.
4. Wall run then ledge grab or rope catch works.
5. Restart mid-run is clean; console clean; no leg spasms or pops.

## Assumptions
1. Horizontal side wall run along the wall (parkour style), not a vertical run up a wall (the earlier repeated-jump wall climb was removed on purpose).
2. Limited duration plus per-wall lockout; facing-wall chaining allowed.
3. Same controls: sprint + jump to enter, Jump to kick off, no extra key.
4. No camera tilt in v1 (can add later).
