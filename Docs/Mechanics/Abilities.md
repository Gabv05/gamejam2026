# Ability gating (JAM-080)

Owner: Gameplay scripter. Status: built, compiled, edit-mode tested; Lewis play test pending.

## Rules
- Four abilities in story order: `Knife`, `Rope`, `WallRun`, `Golem` (`enum Ability`). State is the static `AbilityState` (`Has`, `Unlock`, `SetStartingAbilities`, `UnlockAll`, `Unlocked` event). With no `GameProgression` in the scene everything is unlocked (CharacterTest, RopeDev unchanged).
- Real game (Lewis): knife and golem locked at the start; rope and wall run available from the start (the tutorial uses them). The gates for rope and wall run still exist and work if a flag is unticked.
- Unlocks are static, so checkpoint respawn and "Restart from checkpoint" keep them. A fresh Play session resets them (`GameProgression.Awake`, or all unlocked without one).
- Checks happen at the point of use, so nothing sticks mid-move:
  - Knife: `PlayerMelee.ModeAllows` (Attack ignored, swing cancelled if it was running), `KnifeHolder.LateUpdate` hides the knife, `PlayerController.TickStance` ignores swings.
  - Rope: `PlayerRopeSwing.Update` skips the catch and the air assist, `OnJumped` plans no assist, `TryAttach` refuses. A rope already held when locked keeps working until released (no stuck player). The HUD hints "Grab" and "Let go" follow `AssistRope` and `IsSwinging`, so they never show while locked: no GameUI change needed.
  - Wall run: `PlayerWallRun.TryEnter` refuses (`LastReject` "locked").
  - Golem: gate is `AbilityState.Has(Ability.Golem)` in JAM-082's code.

## Place it
1. `GameProgression`: add the component to an empty object in the level scene (once). Flags: Knife off, Rope on, Wall Run on, Golem off by default.
2. `AbilityShrine`: drag `Assets/_Game/Prefabs/Progression/AbilityShrine.prefab` into the scene at the temple, set "Ability" on the Ability Unlock component (Knife for temple 1, Golem for temple 4; Rope and Wall Run also work). Optional "Message" overrides the toast; `{Attack}`, `{Jump}` etc. show real key names. The trigger sphere is radius 2.2 m on the root; the pillar has a solid collider.
3. On entry: unlock, `Cue_SFX_PlayerRespawn` plays, the glow and light go out, `AbilityToast` shows about 4 s ("Knife unlocked. {Attack} to slash"). Entering again does nothing. A shrine whose ability is already unlocked at Start is dark.

## Test in the Inspector
Right-click the `GameProgression` header (Play mode): "Unlock all", "Lock all", "Apply start flags". Lock all then check:
- Knife: click Attack, nothing; no knife in the hand. Unlock all: knife appears, swings and damage work.
- Rope: jump at a rope, no assist, no catch, no "Grab" hint.
- Wall run: sprint-jump at a wall, no run.
Then walk into an `AbilityShrine` for the toast and glow.

## Files
`Scripts/Runtime/Progression/{AbilityState,GameProgression,AbilityUnlock,AbilityToast}.cs`, `Prefabs/Progression/AbilityShrine.prefab` (+ two materials), `Prefabs/UI/AbilityToast.prefab` (own canvas, sort order 50, does not touch GameUI), tests `Tests/EditMode/AbilityAndMeleeTests.cs`.
