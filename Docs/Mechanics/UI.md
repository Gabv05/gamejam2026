# GameUI and TutorialPrompt (JAM-069)

Prefab: Assets/_Game/Prefabs/UI/GameUI.prefab (rebuild: World/Course/Rebuild GameUI Prefab; add to the open scene: World/Course/Add GameUI To Scene, scene owner, not saved automatically). It finds the Player, PlayerHealth, PlayerCameraRig and PlayerRopeSwing at run time and adds an EventSystem (Input System UI module) when the scene has none. Legacy uGUI Text is used (TextMeshPro essentials are not imported). Two canvases, Scale With Screen Size 1920x1080 match 0.5: HUD (sort 0) and PauseMenu (sort 10).

- Health bar (top left): follows PlayerHealth.HealthChanged; fades out 3 s after the last change once health is full.
- Context hint (lower centre): "{Jump} Let go" while swinging, "{Jump} Grab" while the air assist homes on a rope.
- Tutorial panel (bottom centre): shows the active TutorialPrompt zone with fade in and out. Tokens {Jump} {Sprint} {Aim} {Interact} {Attack} {Crouch} resolve to the current binding (keyboard or gamepad by the last button pressed) through InputHints.
- Pause: Esc or gamepad Start. timeScale 0, AudioListener.pause, cursor freed through PlayerCameraRig.SetMenuOpen (the rig then ignores Esc, clicks and look); all restored on resume, disable and destroy. Resume, Restart from checkpoint (PlayerHealth.RespawnAtCheckpoint(true)), Quit (stops Play in the editor, exits in a build).

TutorialPrompt (World/TutorialPrompt.cs): trigger zone; title, message, showOnce, minDisplay, completeWhen (None, Jumped, Vaulted, LedgeGrabbed, Shimmied, ClimbedUp, RopeGrabbed, WallRan, KnifeSwung, Rolled).

## JAM-075 hang-only ledges

A lip with no standing room or headroom above it (an overhang), or on a collider whose TraversalSurface refuses `ClimbUp`, can be grabbed, hung from, shimmied along and turned around corners; it cannot be climbed (`LedgeInfo.canClimb = false`). Climb input there only raises `PlayerLedgeClimb.ClimbRefused`. canClimb is re-evaluated at every shimmy step. `PlayerLedgeClimb.overhangHangEnabled` (default on) switches the behaviour off. The HUD shows "{Jump} Climb" only while hanging where climbing is possible.

## Ending (JAM-082)
`GameEnding` (World/GameEnding.cs, prefab Prefabs/World/EndingTrigger.prefab) is a trigger box; the first time the player enters it calls `GameUI.ShowEnding()` (once per scene load). Place it in the final temple doorway and size the BoxCollider. `Reached` is a UnityEvent for extras.

`GameUI.ShowEnding()` locks the player like the pause menu: timeScale 0, AudioListener.pause, cursor freed through `PlayerCameraRig.SetMenuOpen(true)`; a third canvas `EndingMenu` (sort 20) fades in over `endingFadeTime` (1.5 s real time) with "You escaped the valley", "Run time m:ss" (Time.timeSinceLevelLoad: scaled seconds since the scene loaded, so pauses are excluded) and two buttons. Play again is pre-selected; Up/Down, D-pad or stick move between buttons and Submit/Enter/gamepad South presses (Input System UI module), the mouse works too. The pause key is ignored while the ending shows.
- Play again: restores timeScale, audio and cursor, then reloads the GameUI's scene (`SceneManager.LoadScene`, Single). Per-run state starts fresh. Abilities: `AbilityState` is a static that is not reset by a scene reload, but `GameProgression.Awake` calls `SetStartingAbilities`, so a scene that contains a GameProgression object starts with its configured abilities again. Without one everything stays unlocked (the default).
- Quit: same as the pause menu (stops Play in the editor, exits in a build).
- `GameUI.OnDisable` restores timeScale and audio if the ending is showing.

## Context hints from the world (JAM-082)
`GameUI.Current` (static, set while a GameUI is enabled), `SetContextHint(owner, text)` and `ClearContextHint(owner)` show a line in the existing lower-centre hint box with tokens resolved ({Interact}). Rope and ledge hints take priority; hidden while paused or ending. First user: GolemSummonPoint.

Rebuild: World/Course/Rebuild GameUI Prefab (GameUIBuilder.cs) now builds the EndingMenu canvas and wires it, producing the same panel as the shipped prefab.

## Objectives (JAM-086)
`ObjectiveRoute` (World/Objectives, one per scene) holds an ordered list of `ObjectivePoint` (empty transforms with a label, a reach radius, default 8 m, and optional "interior" + `InteriorProxy`). The first point is current at scene start. A point completes when the player comes within its radius (distance poll every 0.1 s, no colliders, so teleports and respawns cannot strand it) or when `ObjectiveRoute.Complete()` is called (wire it to a UnityEvent: `GolemBridgeSequence.BridgeCompleted`, an encounter's Cleared, a shrine unlock). Progress only moves forward, is never touched by respawn or Restart from checkpoint, and starts again at point 0 on scene load. Events: `ObjectivePoint.Reached` per point, `ObjectiveRoute.RouteFinished`, C# `ObjectiveChanged(index)`.

Interiors: temple interiors sit about 1.5 km outside the map and are entered by teleport. The player counts as inside an interior when she is more than `MinimapConfig.interiorMargin` (60 m) outside the map rectangle. Then the arrow follows the current point's `InteriorProxy` (and the point completes when she is near the proxy); a current point with no proxy, or not flagged interior, hides the arrow. Use the doorway outside as the point's own transform and the spot inside as the proxy, or chain two points (door, then interior point).

Placement: 1. Add an empty object with `ObjectiveRoute` anywhere in the scene (leave Map Config empty, GameUI fills it). 2. Create one empty per stop with `ObjectivePoint`, set Label ("Reach the first temple"), Radius, then drag them into the route's Points in order. 3. Optional: connect `Complete()` to events for objectives that are not a place.

HUD (GameUI): the label sits under the minimap. When the target is in view a diamond marker with the distance in metres shows over it; when it is off screen or behind, an arrow on the screen edge points toward it with the distance next to it. Both fade between 3 and 9 m (`objectiveFadeDistance`) and are hidden while paused, at the ending, or with no route.

## Minimap (JAM-086)
Top-right circle (194 px at the 1080 reference height, 18 %), player-up: the map rotates with the camera yaw, a fixed player arrow in the centre, an "N" tick orbiting the rim, the current objective as a diamond clamped to the rim when beyond `MinimapConfig.viewRadius` (70 m). Checkpoints are not shown. No second camera: the background is one baked top-down texture that the HUD scrolls and rotates through a RawImage uvRect (a few Rect writes per frame). Outside the baked rectangle by more than the margin (interiors) the circle shows a plate "Inside temple"; before a bake it shows "No map". Hidden with the pause menu and the ending panel.

Data: `Assets/_Game/Art/UI/Minimap/MinimapConfig.asset` (texture, `worldMin`/`worldMax` in x,z, `bakeResolution`, `viewRadius`, `interiorMargin`). Mapping is north-up: u = (x - minX) / width, v = (z - minZ) / depth. The default rect is the terrain footprint (-500,-500)..(500,500).

Bake (level designer, once the terrain is final): open the concept scene with its chunks loaded, check the rect on the MinimapConfig asset (GameJam/UI/Use Terrain Rect For Minimap copies the active terrain's footprint), then run GameJam/UI/Bake Minimap. It renders one orthographic top-down capture at `bakeResolution` (2048, about 0.25 s, 2.4 MB PNG) to `Assets/_Game/Art/UI/Minimap/Minimap.png`, with fog off (the bake camera has no volumes), and assigns it to the config. Re-bake after terrain or tree changes. Trees and temple roofs show; to hide trees from the map, bake with the tree layer deselected or add a culling mask later. Rebuild: World/Course/Rebuild GameUI Prefab builds the minimap, the objective layer, the ending and the pause menu; it creates the generated sprites and the config asset only when missing.
