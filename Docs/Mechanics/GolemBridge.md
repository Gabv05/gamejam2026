# Golem bridge and ending (JAM-082)

Example: when the player stands in the rune circle with the Golem ability and presses Interact, the dormant rock golem wakes, fetches the bridge-shaped rock, carries it along the waypoints, sets it on the socket in the gap and walks to its idle spot. After that the rock is a walkable bridge. After "Restart from checkpoint", a respawn or death the bridge stays built; a second Interact does nothing. After "Play again" (scene reload) the whole thing is dormant again.

## Rules
- Input: Interact (action `Interact` of InputSystem_Actions: E, gamepad North), read through `InputHints.AssetFor(player)`; falls back to E / North if the asset has no such action. Needs the player inside the circle (horizontal radius 3.5 m, 3 m vertical) and timeScale above 0.
- Without `AbilityState.Has(Ability.Golem)`: hint "The stones do not answer yet". With it: "{Interact} Summon golem" (real key name, keyboard or gamepad by last device). Hints go through `GameUI.SetContextHint`; rope and ledge hints take priority.
- States (`GolemBridgeSequence.State`): Dormant, Rising, WalkingToRock, Grabbing, Carrying, Placing, Settling, Returning, Done. All motion is scripted in `Step(dt)` (no physics, no NavMesh, no root motion). Pausing freezes it (scaled time).
- Animator: new controller `Art/Animations/RockGolem/AC_RockGolem_Bridge.controller` (copy of Gab's AC_RockGolem, only change: default state `Dormant`, the frozen first frame of Startup). Uses `Awaken` trigger (Startup 4.3 s, then Idle), `Walking` bool (Walk clip), `Attack` trigger (clip impact at 1.13 s). Gab's controller, prefab and model are untouched. There is no lift or carry clip: the grab and the set-down both play Attack and the rock moves on the impact beat; the walk clip is used while carrying.
- Rock: collider on while at rest, off from the grab impact until placed. The collider is switched on only when no part of the player's capsule is inside the rock box (plus 0.25 m), otherwise the settle waits, so she is never trapped. `BridgeCompleted` fires when the collider goes on. The golem has no collider (its capsule is disabled in the set) and nothing pushes or damages the player. If she stands on the rock at the grab she drops to the ground.
- The rock ends exactly on the socket's position and rotation (snapped at the end of Settling). The ghost outline is hidden when the lowering starts.
- Events on `GolemBridgeSequence`: `SequenceStarted`, `BridgeCompleted`.

## Default tunables (GolemBridgeSequence)
walkSpeed 3 m/s, turnSpeed 90 deg/s (walks only when within 20 degrees of the heading), riseDuration 4.3 s, attackImpactTime 1.13 s, liftDuration 1.6 s, settleDuration 0.6 s, settleHop 0.15 m. Default layout total (set-local metres, +X toward the bridge): rise 4.3 s, walk 12.7 m to the rock 4.5 s, grab 2.7 s, carry 10.3 m 3.5 s, place 1.1 s, settle 0.6 s (bridge walkable at 17.0 s), return 15.8 m 7.0 s, done at 24.0 s. The golem is 10.7 m tall; the carry point sits 5.8 m in front of it and 9 m up.

Rebuild: menu World/Golem Bridge/Rebuild Prefabs (Scripts/Editor/World/GolemBridgeBuilder.cs) regenerates the prefabs, materials and AC_RockGolem_Bridge below (it overwrites them); World/Course/Rebuild GameUI Prefab regenerates the HUD, pause and ending canvases.

## Assets (Prefabs/World/GolemBridge/)
- `GolemBridgeSet.prefab`: root with `GolemBridgeSequence`; children `Golem` (mover, yaw 90) > `Model` (nested PF_RockGolem turned 180 degrees because the FBX faces -Z; Animator uses the bridge controller; capsule disabled) and `CarryPoint`; nested `BridgeRock`, `BridgeSocket`, `GolemSummonPoint`; `Waypoints` (RockApproach, Carry_1, Carry_2_SetDownStand, ReturnSpot).
- `BridgeRock.prefab`: root with BoxCollider 10 x 5 x 20, child `Mesh` (cube, BK Block_1 rock material). Swap art by replacing `Mesh`; keep the collider size in step.
- `BridgeSocket.prefab`: cyan line-box outline (`Ghost`) of the piece. Its pose is the target pose.
- `GolemSummonPoint.prefab`: rune circle from primitives (emissive amber), component `GolemSummonPoint`.
- `Prefabs/World/EndingTrigger.prefab`: 8 m trigger box with `GameEnding`.

## Placing and wiring (level designer, no scene edits were made)
1. Drag `GolemBridgeSet` into the concept scene at the summon spot (root origin = golem resting spot; +X is the bridge direction, rotate the root if the bridge runs another way). Unpack nothing; move children inside the instance.
2. Remove the greybox `SM_RockGolem` and `Cube (3)`. Move `BridgeRock` onto the real rock position (its pivot is the box centre; the base should sit on the ground). If the designer's rock is another model, add it under `BridgeRock` and delete `Mesh`.
3. Move `BridgeSocket` to the gap (pivot is the box centre; bottom face level with the plateau and deck tops it should join). Its rotation is the rock's final rotation.
4. Set `Waypoints/RockApproach` so the rock centre is 5.8 m ahead of it along the golem's heading (the grab then only lifts); `Carry_2_SetDownStand` 5.8 m behind the socket centre along the bridge direction (the golem stands at the plateau edge); keep `Carry_1` on the line between. Place every marker on the ground: heights are followed as authored (no ground snapping). `ReturnSpot` is where the golem stands afterwards (yaw = facing); keep it clear of the bridge box. Select the set to see the route as gizmos.
5. Move `GolemSummonPoint` beside the dormant golem (not inside it); radius is a field on the component.
6. Place `EndingTrigger` in the final temple doorway; resize its BoxCollider. `GolemBridgeSequence.BridgeCompleted` can drive anything else (a checkpoint, a sound).
7. Needs the GameUI prefab in the scene (hints, ending screen) and a `GameProgression` object if abilities should start locked.

## Test (Lewis)
Console clean, Play. Without the Golem ability stand in the circle: the hint reads "The stones do not answer yet". Unlock it (temple 4 or GameProgression golem on): "E Summon golem" (gamepad: North). Press it: golem wakes, walks to the rock, grabs, carries, sets it down, walks off; you can walk, jump and die throughout. The bridge is solid only after the settle. Die and use Restart from checkpoint: the bridge stays. Press Interact again in the circle: nothing.

## Known gaps
Placeholder rune art and box rock; no dust, sound or camera shake; foot sliding is possible at walk 3 m/s (tune `walkSpeed` while watching the Walk clip); the grab and set-down reuse the Attack clip so arms swing through the rock; the golem does not avoid the player (no collider by design).
