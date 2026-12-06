# Melee enemy: the monkey (JAM-081)

Code `Assets/_Game/Scripts/Runtime/Combat/Enemies/` (`EnemyConfig`, `EnemyHealth`, `EnemyMelee`, `EnemyEncounter`), prefabs `Assets/_Game/Prefabs/Enemies/` (`Enemy_Monkey.prefab`, `Encounter_Monkeys.prefab`, `EnemyConfig_Monkey.asset`). Model, prefab and Animator are Gab's (`PF_MonkeyEnemy`, `AC_MonkeyEnemy`), untouched: `Enemy_Monkey` is a prefab variant of his prefab. No NavMesh: the map is 1000 m of streamed chunks and fights happen in open clearings. Status: applied and edit-mode tested, not play-tested (Lewis tests).

## Rules (one example per mechanic)
- **Notice.** When the player comes within 14 m, in front of a monkey (100 degree half angle) or within 5 m anywhere, with clear line of sight (rays ignore the monkey, the player and other monkeys), an idle monkey turns to face her for 0.6 s (Alert), then charges (Chase).
- **Chase.** 4.2 m/s (player walks 5.2, sprints 9.1, so backing off always works). It slides along walls instead of pushing into them, will not walk off a drop deeper than 2.5 m, and nudges other monkeys apart.
- **Attack.** Within 2.5 m and facing her within 50 degrees (and past the 1.4 s cooldown) it stops and swings. The wind-up is Gab's Attack clip: arms rise 0.13 to 0.53 s, hands hit the ground at about 0.63 s. **One hit lands at 0.62 s** if she is still within 3.0 m, within 75 degrees of its facing and within 1.6 m of its height; stepping out, sidestepping behind it or jumping dodges it. Facing stops tracking 0.2 s before the hit. It calls `targetTransform.GetComponentInParent<IDamageable>().TakeDamage(15, transform.position)`; the player's health does the rest (0.4 s invulnerability, hit reaction). Then Recover 0.6 s, then Chase again.
- **Taking damage.** `EnemyHealth : IDamageable` is on the root, so the knife overlap finds it with `GetComponentInParent<IDamageable>()`. 100 health, 0.12 s invulnerability after each accepted hit (stops one swing counting on several frames). A hit interrupts the wind-up, shoves the monkey 3.5 m/s away from the attacker, tilts it back and flashes it red for 0.35 s (no hit clip exists, so it is procedural). 3 hits of 34 kill.
- **Death.** All colliders off, animation frozen, body tips onto its back in 0.6 s, lies 4 s, sinks 1.4 m in 2.5 s, then the GameObject is switched off. Dead never revives (an encounter counts it dead).
- **Leash and give-up.** It walks home (3.6 m/s) when the monkey is more than 30 m from its post, she is dead, she has been more than 24 m away for 3 s (sprinted off, teleported, checkpoint respawn) or it made no progress for 4 s (stuck). Walking home ignores her and heals to full on arrival; a hit while walking home only damages. If it cannot arrive in 25 s it snaps to the post.
- **Sound.** Each accepted hit and the death play `PlayerAudio.PlayImpact(flesh)` (existing knife-flesh cue, 2D). Turn `playImpactSound` off if JAM-080's knife already plays it, to avoid doubling. The monkey's own hit on her plays her hurt sound through `PlayerHealth`.
- **Animator** (Gab's controller, not edited): `Running` bool while walking, `Attack` trigger for the swing. His controller has no hit or death clips.

## Tunables
All on `Assets/_Game/Prefabs/Enemies/EnemyConfig_Monkey.asset` (`EnemyConfig`): health 100; damage 15; chase 4.2, return 3.6, accel 14, turn 420 deg/s; notice 14, hear 5, half angle 100, eye height 1.3; alert 0.6 s; attack start 2.5, reach 3.0, half angle 75, height tolerance 1.6; impact 0.62 s, duration 0.95 s, lock facing 0.2 s before impact, recover 0.6, cooldown 1.4; stagger 0.35, knock 3.5; leash 30, lose 24 / 3 s, stuck 4 s, return timeout 25; death fall 0.6, lift 0.51 (local units), linger 4, sink 2.5 / 1.4. A second config asset (e.g. a tougher monkey) is a copy assigned in the `EnemyHealth` and `EnemyMelee` config slots.
Measured: Attack clip 1.0 s at 30 fps, hands reach the ground (z 0.64 m ahead, 0.16 m high) at 0.63 s; Gab's Attack to Idle transition exits at 0.95 s. The FBX faces -Z, so `Enemy_Monkey` rotates the model child 180 degrees; the root faces +Z. Root scale 1.3 (the world scale used for the player), capsule 0.39 m radius, 1.61 m tall.

## Place a fight (the level designer)
1. Drag `Assets/_Game/Prefabs/Enemies/Encounter_Monkeys.prefab` into the open clearing (or unpack nothing: just move the root). The root's position is the centre of the fight; keep the three monkeys on flat or gently sloped ground (slope limit 50 degrees).
2. Move the three `Posts/Post_1..3` markers to where the monkeys should stand. At start each monkey is moved to its post, which is also its home. For fewer monkeys delete a `Monkeys/Monkey_n` AND its post entry (arrays on `Enemy Encounter`), or just delete the monkey (a missing one counts as dead; it clears with the rest). More: duplicate a `Monkey_n` and a post, add both to the arrays.
3. `Activation Radius` (16 m): the fight starts when she is this close to the root, all monkeys wake together. `Reset Radius` (45 m): beyond this while the fight is on, or when she dies, the monkeys walk home, heal and go dormant; the fight waits for her return. Select the root to see both spheres.
4. **Gate.** Put a blocker (log, fence, rock cluster; keep it a plain collider, give it a `TraversalSurface` if she should not climb it) on the path, drag it into `Gates` on `Enemy Encounter`. It is switched off when the last monkey dies. `Cleared` (UnityEvent) fires at the same moment (open a door, play a cue, set a checkpoint active). Cleared once is cleared for the run: no respawn, no second event.
5. Do not place the encounter inside a Checkpoint volume that sits where she respawns within the activation radius, or monkeys wake the moment she respawns.
A lone monkey: drag `Enemy_Monkey.prefab` directly (it idles at the spot and notices her on its own). Tick `Start Dormant` for one that waits.

## Reset rule (encounter)
Player dies, or ends up beyond `Reset Radius` (checkpoint respawn, water respawn, long sprint) before the fight is cleared: living monkeys walk home and are healed to full, then stand dormant; dead ones stay dead; the encounter re-arms. This cannot soft-lock: kills persist, so the fight only ever gets shorter, a gate is only ever opened (never closed again), and a stuck monkey snaps home after 25 s.

## Known gaps
- Not play-tested; speeds, damage (3 monkeys at 15 per 1.6 s each can kill in about 4 s of full contact) and radii are first guesses.
- No hit or death clips exist, so those are procedural (lean, flash, tip over). No monkey sounds exist; only the shared flesh impact plays, 2D.
- The monkey is on the Default layer (the project has no named layers). It blocks the player's capsule and the knife can hit it; its `TraversalSurface` refuses every traversal move so ledge, wall-run and vault probes ignore it.
- Obstacle avoidance is a short side probe, fine in clearings, poor in mazes (it gives up and walks home after 4 s without progress).
- Enemy position is not saved; restart-from-checkpoint without a scene reload keeps kills.

---

# Rock golem ambush (JAM-085)

Lewis: "the rock golem needs to randomly on some rocks turn into the rock golem ... golems have their forming animations and all their animations, they need a health bar". Monkeys are no longer placed in the map (prefabs and builder kept). Same framework: `EnemyHealth` / `EnemyMelee` / `EnemyConfig`, plus `GolemAmbush`, `EnemyHealthBar`. Applied and edit-mode tested, not play-tested.

## What exists
- `Assets/_Game/Prefabs/Enemies/Enemy_RockGolem.prefab`: a wrapper (not a variant) around Gab's `PF_RockGolem`: root (scale 0.3, `CharacterController`, `EnemyHealth`, `EnemyMelee`, `EnemyHealthBar`, `TraversalSurface` refuse-all) with a `Visual` child turned 180 degrees about Y (the FBX faces -Z, and Gab's clips animate the model's own root rotation so the turn cannot live on the model) holding the nested golem. Gab's 10 m capsule is removed from the instance. Standing it is 3.2 m tall (his model is 10.72 m), 1.32x the 2.43 m player; the ally bridge golem keeps its own scale.
- `Decoy_RockGolem.prefab`: the same model, scale and Animator in the frozen dormant pose, a capsule and `TraversalSurface`, no scripts.
- `Encounter_RockGolems.prefab` (`GolemAmbush`): 6 spots (`Spots/Spot_1..6`), 3 real golems.
- `EnemyConfig_RockGolem.asset`, new controller `Assets/_Game/Art/Animations/RockGolem/AC_RockGolem_Enemy.controller` (Gab's `AC_RockGolem` and JAM-082's bridge controller are untouched).
- `Mat_EnemyHealthBar.mat` (transparent URP Unlit), used by every `EnemyHealthBar`, monkeys too.
- Menu: `GameJam/Enemies/Rebuild Rock Golem Prefabs`, `Rebuild Monkey Prefabs`, `Rebuild All Enemy Prefabs` (`Assets/_Game/Scripts/Editor/Combat/`). A rebuild keeps existing config assets and the controller, so tuning survives.

## Animations (FBX `SM_RockGolem.fbx`: four clips only, no hit or death clip)
Startup 4.300 s (forming, curled boulder to standing; frame 0 is the boulder), Idle 3.000 s loop, Walk 2.000 s loop, Attack 2.333 s (arms rise to 0.8 s, slam, hands hit the ground at 1.13 s). Controller states: `Dormant` (Startup frozen at frame 0, default), `Startup`, `Idle`, `Walk`, `Attack`, `Curl` (Startup at speed -2, entered by script). Parameters `Walking` (bool), `Attack`, `Awaken` (triggers). Hit and death are procedural (small lean, red flash; tip onto its back and sink).

## Rules
- **Boulder (Dormant).** Frozen on frame 0 of Startup, solid as three boxes on the root that match the curled model to within 0.15 m (2.62 x 1.20 x 3.24 m; the CharacterController is off), no bar, **takes no damage and is never treated as an enemy**. Wakes by itself when she is within 8 m (`wakeRadius`, flat distance, within 6 m height).
- **Forming.** The Startup clip plays in full (4.3 s). It is **invulnerable until formed** (chosen over reduced damage so a rock cannot be killed mid-form), the bar shows, the boxes switch off and the controller (0.81 m radius, 3.1 m tall) takes over. When it re-curls the boxes come back only once her colliders are clear of them (checked 5 times a second), so she is never trapped in the rock. Then Chase.
- **Fight.** Chase 3.4 m/s (she walks 5.2, sprints 9.1). Swing starts within 2.8 m; the hit lands at **1.13 s** (measured: Gab's Attack clip, forearms reach the ground at 1.13 s) if she is within 3.3 m and 70 degrees; 20 damage with knockback (heavy reaction). Armoured: a hit before 0.7 s into the swing staggers it (0.4 s), later hits only damage. Swing 2.2 s, recover 0.9 s, cooldown 2.6 s (about 3 s per hit).
- **Health 170.** The knife combo 34 / 34 / 40 plus 34 plus 34 kills in 5 hits (136, 102, 62, 28, 0). 
- **Leash.** Same logic as the monkey (30 m leash, loses her after 3 s beyond 26 m, she dies or teleports away). It walks home at 3.0 m/s, is healed to full when it arrives, and curls back into a rock (Startup played backwards at double speed, 2.15 s) and is a boulder again, ready to wake. 
- **Death.** No clip: it tips onto its back in 1.2 s, lies 4 s, sinks 3.2 m in 3 s, then deactivates.
- **Health bar** (`EnemyHealthBar`, golems and monkeys): two quads billboarded to the camera, 2.2 m wide (golem) or 1.4 m (monkey), growing 1x to 2.2x with distance so it reads at 5 to 25 m. Hidden at full health until the enemy wakes or notices her, shown while Alert, Forming, Chase, Attack, Recover, Hit, and while walking home hurt, hidden as a boulder or curling. Fill eases to the real health. On death the empty bar stays 1.5 s and fades over 1.5 s. No per-frame allocation (shared mesh, one property block). `GameUI` is not touched.
- **Ambush.** At start `GolemAmbush` picks `golemCount` (3) of its spots (6) at random for real golems and puts a decoy on the rest. The pick is seeded once per play session (a static seed, plus this object's position), so respawns, restarts and scene reloads in one session never reshuffle; a new play session may. Only real golems count: when the last one dies, `Gates` are switched off and `Cleared` fires once. Golems that lose her return and re-curl on their own; nothing else in the ambush needs resetting.

## Tunables (`EnemyConfig_RockGolem.asset`)
disguised on; wake 8 m; form 4.3 s; curl 2.15 s; dormant capsule fields 0 (unused: the boxes are the rock); health 170; chase 3.4, return 3.0, accel 8, turn 180 deg/s; leash 30, lose 26 / 3 s; damage 20, knockback on; start 2.8, reach 3.3, arc 70 degrees, height 1.6; impact 1.13, duration 2.2, recover 0.9, cooldown 2.6, armour after 0.7 s; stagger 0.4, knock 1.2, lean 5 degrees; death tip -90, fall 1.2, lift 2.17 (local units), linger 4, sink 3.2 m over 3 s; bar 2.2 x 0.3 m at 3.7 m above the feet.

## Place it (level designer)
1. Drag `Assets/_Game/Prefabs/Enemies/Encounter_RockGolems.prefab` into the area. The root only holds the component: move the root, or move each `Spots/Spot_n` marker onto an open flat spot among ordinary rocks. Markers drop onto the ground automatically (raycast down, 4 m up to 8 m below); keep them at least 5 m apart on ground under 50 degrees; set the marker's yaw to vary the rocks. All spots look the same until one forms.
2. Count: `Golem Count` on `Golem Ambush` (default 3 of 6). Add or remove markers and keep the `Spots` array in sync; the count is clamped to the number of spots.
3. Gate: drop a blocker into `Gates`; `Cleared` is a UnityEvent for anything else.
4. Keep the markers at least 12 m from any `Checkpoint` / respawn point (wake radius 8 m, plus the 3.3 m reach) so a respawn never lands beside a waking golem, and 10 m from temple entrances. Place real rocks from the existing rock kit around them so the golem boulders are not the only large rocks.
5. A boulder is a solid, non-climbable rock (traversal probes ignore it). The area behind a gate should be reachable only through the fight.

## Known gaps
Not play-tested; values are first guesses (a golem hit is 20 plus heavy knockback every 3 s, three golems can overlap). The boulder boxes are boxes: the rounded underside of the rock is up to 0.17 m inside its box at ground level. No hit, death or golem sound clips exist (the knife's flesh cue plays on hit; `playImpactSound` is off). Forming is invulnerable, so hitting a waking rock does nothing. The bar uses a transparent URP Unlit material; check it against the fog volume in a build.
