# GameUI and TutorialPrompt (JAM-069)

Prefab: Assets/_Game/Prefabs/UI/GameUI.prefab (rebuild: World/Course/Rebuild GameUI Prefab; add to the open scene: World/Course/Add GameUI To Scene, scene owner, not saved automatically). It finds the Player, PlayerHealth, PlayerCameraRig and PlayerRopeSwing at run time and adds an EventSystem (Input System UI module) when the scene has none. Legacy uGUI Text is used (TextMeshPro essentials are not imported). Two canvases, Scale With Screen Size 1920x1080 match 0.5: HUD (sort 0) and PauseMenu (sort 10).

- Health bar (top left): follows PlayerHealth.HealthChanged; fades out 3 s after the last change once health is full.
- Context hint (lower centre): "{Jump} Let go" while swinging, "{Jump} Grab" while the air assist homes on a rope.
- Tutorial panel (bottom centre): shows the active TutorialPrompt zone with fade in and out. Tokens {Jump} {Sprint} {Aim} {Interact} {Attack} {Crouch} resolve to the current binding (keyboard or gamepad by the last button pressed) through InputHints.
- Pause: Esc or gamepad Start. timeScale 0, AudioListener.pause, cursor freed through PlayerCameraRig.SetMenuOpen (the rig then ignores Esc, clicks and look); all restored on resume, disable and destroy. Resume, Restart from checkpoint (PlayerHealth.RespawnAtCheckpoint(true)), Quit (stops Play in the editor, exits in a build).

TutorialPrompt (World/TutorialPrompt.cs): trigger zone; title, message, showOnce, minDisplay, completeWhen (None, Jumped, Vaulted, LedgeGrabbed, Shimmied, ClimbedUp, RopeGrabbed, WallRan, KnifeSwung, Rolled).

## JAM-075 hang-only ledges

A lip with no standing room or headroom above it (an overhang), or on a collider whose TraversalSurface refuses `ClimbUp`, can be grabbed, hung from, shimmied along and turned around corners; it cannot be climbed (`LedgeInfo.canClimb = false`). Climb input there only raises `PlayerLedgeClimb.ClimbRefused`. canClimb is re-evaluated at every shimmy step. `PlayerLedgeClimb.overhangHangEnabled` (default on) switches the behaviour off. The HUD shows "{Jump} Climb" only while hanging where climbing is possible.
