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
3. No rope climbing (up/down along the rope) in the first pass.
4. Camera: the existing follow camera, adjustable later.
5. Rope visuals: simple segmented rope from the Rope.png contact sheet; swing physics do not simulate rope bending.

## Tickets
JAM-021 core (scripter), JAM-022 clips (modeller, Blender Batch 5), JAM-023 rope prefabs + test course (level designer, new scene RopeTest.unity).
