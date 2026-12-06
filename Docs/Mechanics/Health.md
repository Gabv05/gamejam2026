# Health, hit reactions, death and respawn (JAM-051 part 1)

`PlayerHealth` (Player.prefab) + `IDamageable` (Runtime/Combat). Strafe (part 2) adds a locomotion layer only; this system does not touch the Locomotion blend tree.

## API
`TakeDamage(float amount, Vector3 sourcePosition, bool knockback = false)` (returns false if ignored), `Heal`, `Kill()`, `Respawn()`, `SetCheckpoint(pos, yaw)`. Events: `Damaged(DamageInfo)`, `Died(DamageInfo)`, `Respawned`, `HealthChanged(cur, max)`.
Attacker one-liner: `if (target.GetComponentInParent<IDamageable>() is { } d) d.TakeDamage(20f, transform.position);` (add `, true` for knockback).

## Reaction table (direction: a = SignedAngle(forward, toAttacker); |a| <= 45 Front, >= 135 Back, else Right if a > 0, Left if a < 0)
| Player state | Light hit (< heavyThreshold 30) | Heavy (>= 30 or knockback) |
|---|---|---|
| Normal, grounded, speed < 0.5 | HitFront/Back/Left/Right on the base layer; legs held 0.27 s; interruptible from f8 | HitHeavy: faces the attacker, root motion ~1.2 m back, movement locked 0.9 s |
| Normal, moving or airborne | same clips on the UpperBody layer, legs keep going | grounded: HitHeavy as above; airborne: upper-body hit |
| Hang, climb, rope, wall run | damage + grunt only | lets go (Teleport-in-place clears the module), then upper-body hit while falling |
| Roll, vault, staggered | damage + grunt only | damage + grunt only |
A hit cancels a melee swing and a turn-in-place; jump and melee are held for the 0.27 s stun. 0.4 s invulnerability after each accepted hit.

## Death and respawn
Fatal hit: every module is cancelled, input locked (control mode Dead), capsule shrinks to the floor, attacker in the front half -> DeathBackward, else DeathForward (root motion, last frame held). After 2.5 s: teleport to the respawn point, full health, 1.5 s invulnerable, `PlayerAudio.PlayRespawn()`. Respawn point order: `SetCheckpoint`, the `respawnPoint` field, a scene object named `PlayerSpawn`, the start position. An outside `Teleport` (RopeRespawnVolume) while dead also completes the respawn there. Optional kill plane `killBelowY` (off).

## Audio
Hurt: `PlayHurt(severity)`, severity = amount / (2 x heavyThreshold), at least 0.5 for heavy; 20 % chance of a bark 0.9 s after a surviving light hit. Death: `PlayDeath`. Footsteps and dust are suppressed during the stun, stagger and death.

## Try it without enemies (Play mode)
Right-click the PlayerHealth header on the Player in the Hierarchy: Debug: Take 20 from front / back / left / right, Heavy hit from front / back, Kill (front / behind), Respawn now, Heal full. Optional Editor keys: tick `debugKeys`, then Left Alt + 1..8.

## Animator (CanopyScout.controller)
Parameters Hit, HitUpper, HitHeavy (triggers), HitDir (int 0 Front, 1 Back, 2 Left, 3 Right), Dead, DeathBackward (bools). Base layer states HitFront/Back/Left/Right, HitHeavy, DeathForward/Backward (Any State entries, require Dead == false except the deaths; deaths leave only on Dead == false). UpperBody layer states HitUpperFront/Back/Left/Right. Rebuild: GameJam > Player > Build CanopyScout Animator Controller.

## Passive regeneration (JAM-089)
`PlayerHealth` regenerates: after `regenDelay` 5 s without an accepted hit, health rises at `regenPerSecond` 8 (100 in about 12.5 s) up to max. Any accepted hit (`TakeDamage`) restarts the delay; invulnerable-ignored hits do not. Nothing while dead (including the respawn wait), at full health or with `regenEnabled` off. `Heal`, respawn and checkpoint restore are unchanged. Regen is applied in 0.1 s steps and `HealthChanged` is raised once per step (10 per second, not per frame), which the HUD bar and label already follow; the bar's hide-at-full timer restarts when it reaches max. The three fields are code defaults (`regenEnabled` true, `regenDelay` 5, `regenPerSecond` 8) and can be tuned on the Player's PlayerHealth component. Test: `Tests/EditMode/PlayerHealthRegenTests.cs`.
