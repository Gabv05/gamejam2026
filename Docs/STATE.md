# GameJam2026: current state and how to continue

Last updated 2026-12-06 by the coordinator session. Read this first, then Docs/DESIGN.md (every design and mechanics decision, with reasons and file paths), then Docs/Board.md (every ticket row).

## How to use this with a change list

Lewis gives a list of changes. For each item the coordinator:
1. Finds the matching section in DESIGN.md and the owning files below, and checks the Board for related tickets.
2. Opens a new JAM ticket row (next free id: **JAM-090**; the temple-interiors session also adds ids, so check the board's highest id first).
3. Dispatches one owner per file (see "Who owns what"), with the skill paths, owned files, acceptance check and "no Play mode, no commit".
4. On the report: updates the Board row, commits locally, and tells Lewis what to test. Push only when Lewis says "push".
5. Asks instead of guessing when wording could mean two different mechanics (see "Lessons").

## Build snapshot

| Item | Value |
|---|---|
| Unity | 6000.6.12f1, URP 17.6, Forward+, PC_RPAsset / PC_Renderer |
| Entry scene | `Assets/_Game/Scenes/GAB_THIS_IS_THE_CONCEPT_MAP_USE_THIS_ONE_YOU_CUNT.unity` (mateomaj concept map, first in the build list). Gab's `Jungle_Map_Main.unity` is unused. |
| Terrain | `Assets/_Game/Levels/Jungle/Jungle_Map_Main_TerrainData.asset`, 1000 x 320 x 1000 m, heightmap 2049, triplanar slope material `Assets/_Game/VFX/Terrain/M_JungleTerrain_TriplanarSlopes.mat`, 3329 trees |
| Streaming | 57 additive chunk scenes in `Assets/_Game/Scenes/Jungle_Chunks/`, `WorldStreaming`/`ChunkStreamer` |
| Spawn | (-370.5, 34.45, 372.5), facing west into the tutorial |
| Git | branch `lewis/unity-scene-work`, pushed to `main` on Lewis's "push". Last push: `935dd2b`. Remote `Gabv05/gamejam2026` (private), Git LFS for .blend/.fbx/.wav |
| Local-only | `AgentScripts/`, `Screenshots/`, `.claude/settings.local.json`, Blender backups |
| Unity channel | `unity command ...` CLI (`script eval`, `console status`, `recompile`). The Coplay unityMCP connector is down (ECONNREFUSED). |

## What exists (finished, agent-verified, Lewis playtest pending unless noted)

**Player and movement.** Canopy Scout on a CC4 rig at 1.3x scale. Walk, sprint, walk modifier, jump chain with landing tiers, roll after long falls, turn-in-place steps, combat-stance 8-way strafe (hold Aim = right mouse / left trigger, or 0.35 s after a knife swing; Sprint cancels). Health, directional hit reactions, heavy-hit knockback, death and respawn at the last checkpoint.

**Traversal.**
- Ledge grab / hang / shimmy (A/D) / climb (W or Jump) / drop (S), corners, edge catch on walk-off, missed-jump grab, hop-up assist; tolerant fan probes for organic rock.
- **Hang-only ledges (JAM-075):** a lip with an overhang above can be grabbed and shimmied but not climbed (`LedgeInfo.canClimb`); climb-up returns where there is standing room. `TraversalSurface` can opt out of Ledge, WallRun, Vault or ClimbUp per object.
- Vault (0.78-1.43 m band), wall run + wall jump (entry 5.85 m/s).
- Rope: planar swing, W/S pump both ways in time with the swing, camera aims the swing plane, release at the real swing speed, air-grab assist (jump at a rope within 13 m and you curve onto it, grab on contact), rope climbing W/S with top-out. No aim arc, no "Whoo" voice.

**Combat.** Knife 3-hit combo + air slashes; single-swing cooldown fixed (it was the stance linger).

**World.** Concept map with fog (custom volumetric renderer feature), trees, triplanar cliffs, terraced Path_1 ledges (R0/R1/R2), the tutorial course and stylised water.

**Tutorial course (`Course_Tutorial` in the concept scene).**
- Current, committed and pushed: jump step, 3 vault logs, ledge block, shimmy pier over a pit, knife dummy, one-rope river crossing (12 m rope, launch shelf), wall-run chasm (13 m fin). 8 TutorialPrompts, checkpoints and fall hazards.
- Being rebuilt right now (see "In flight").

**UI.** `Assets/_Game/Prefabs/UI/GameUI.prefab` in the scene: health bar, context hints (rope grab / let go / climb), tutorial prompt panel with real key names, pause menu (Esc/Start: Resume, Restart from checkpoint, Quit).

**Audio.** Carla (ElevenLabs) voice lines, SFX, mixer, foot-plant footsteps, jungle ambience. Annoyed fall lines only play inside an `AnnoyedVoiceZone` (none placed; Lewis will say where).

## In flight (2026-12-06, may finish after a context clear)

| Ticket | Owner | State | Next step when it reports |
|---|---|---|---|
| JAM-077 natural tutorial look | Level designer | Pass 3 committed: invisible TR_ gameplay colliders, BK boulder dressing, ~5 m rounded terrain walls, darker moss copies, trees. Walls still read tan; wall rock clusters look planted | Lewis's call on further polish |
| JAM-078 boulder soft-lock | Scripter | Guards committed, cause unproven | Lewis retests; if stuck, note PlayerController Mode + PlayerLedgeClimb reasons and the spot |
| JAM-079 rope fallen log | Modeller + level designer | Done, committed | Optional: carve bank notches to show the log ends |
| JAM-080 ability unlocks + knife damage | Scripter A | Running | Feed prefab paths to JAM-083 stage 2 |
| JAM-081 monkey enemies | Scripter B | Running | Same |
| JAM-082 golem bridge + ending | Scripter C | Running | Same; apply any GameUI guard JAM-080 asks for |
| JAM-083 map flow layout | Level designer (owns the concept scene) | Stage 1 running | Send stage 2 (place shrines, encounters, bridge set, ending) once 080-082 report; then tell `gamejam2026-52` the scene is free |

Map flow decisions (Lewis, 2026-12-06): only knife and golem are locked; route and temple mapping are in the Board NOTE above JAM-080.

If those agents are gone after a context clear, re-dispatch from the Board rows JAM-073/074. They hold the full spec.

**Other Claude session (temple interiors, `gamejam2026-52`).** Owns `TempleInteriors` assets, `TempleInteriorBuilder.cs`, `TempleInteriors.blend`, and in the concept scene the roots `TempleInteriors`, `TempleEntrances` and the material overrides on the 6 `SM_JungleTemple*`. Its work is uncommitted by its choice, until Lewis asks. It is waiting for the coordinator to say the concept scene is free. **Tell it when JAM-074 is saved.** Never delete its roots.

## Open decisions for Lewis

1. **The 7 big cliffs** (34-136 m, too steep to terrace; lips listed in DESIGN.md 7.4): ropes on posts standing off the face, leave as scenery, or another way up.
2. **Annoyed voice zones:** where to place them.
3. **Course art:** replace the wall-run fin and rope beam with a temple-interior piece later.
4. **Rope landing vs the wall-run chasm:** a full swing lands 2-5 m from the chasm lip, so the run-up is cramped; move the wall-run section ~6 m if it plays badly.
5. **Rights:** the CC4 rig, Gab's knife texture, rope textures and ElevenLabs library-voice terms are unconfirmed.

## Known gaps (not yet fixed)

- Nothing has been play-tested by agents (Lewis's rule); every recent ticket is "applied, Lewis tests".
- Vault on natural rocks mostly fails (tilted faces); the tutorial uses purpose-built pieces.
- Knife dummy is a prop with no hit reaction.
- Mobile quality tier has the Depth and Opaque textures off (water looks wrong there).
- Golem and monkey enemies: models and animations only; to damage the player, the golem's attack needs `if (target.GetComponentInParent<IDamageable>() is { } d) d.TakeDamage(20f, transform.position);`.
- No get-up animation after death; respawn blends straight to standing.

## Who owns what (one owner per file)

| Area | Owner role | Main paths |
|---|---|---|
| Player code, animator, importer, UI code | Gameplay scripter | `Assets/_Game/Scripts/Runtime/{Player,Rope,Combat,World,UI}`, `Scripts/Editor/{CanopyScoutClipImporter,AdventurerControllerBuilder}.cs`, `Prefabs/Player.prefab`, `Art/Animations/CanopyScout.controller` |
| Concept scene, terrain, chunks, course layout | Level designer | concept scene, `Levels/Jungle/*`, `Scenes/Jungle_Chunks/*`, `Scripts/Editor/World/*` |
| Models, animation clips (Blender) | Modeller (Opus) | `SourceArt/Blender/*`, `SourceArt/References/*`, `Art/Models/*`, `Art/Animations/CanopyScout/*.fbx` |
| Shaders, water, fog, particles | VFX artist (Opus) | `Assets/_Game/VFX/*` |
| Voice, SFX, mixer | Audio producer | `Assets/_Game/Audio/*`, `Docs/Voice.csv`, `Docs/SFX.csv` |
| Board, docs, commits, pushes | Coordinator | `Docs/Board.md`, `Docs/STATE.md`, `Docs/DESIGN.md` |

Agents share one Unity editor: one recompile at a time, never open a scene in Single mode while another agent edits a scene, check `compiling` before refreshing, wait while `isPlaying`.

## Lewis's standing rules

- Agents never enter Play mode or play-test; Lewis tests. Agents compile and check the console only.
- Push only when Lewis says "push". Before pushing, merge origin/main, keep `AgentScripts/` and `Screenshots/` out, and don't commit another session's files without its owner.
- ElevenLabs spends Lewis's credits: never retry a generation, voice IDs only from `creative_list_voices`.
- Keep scope small ("it's a game jam").
- **Lessons:** "flat lowered ledges" was misread twice, first as stair slabs and then as a climb mechanic. When a request could mean a terrain change or a new mechanic, ask one question first. The rope chain was replaced by one rope, the aim arc and "Whoo" were removed, and the annoyed voice was zoned, all from Lewis's playtest feedback.

## Key docs

- `Docs/DESIGN.md`: every decision, values and file paths (plus a dated addendum at the end).
- `Docs/Board.md`: every ticket, owner, acceptance check and status.
- `Docs/Mechanics/*.md`: Audio, Combat, Health, KnifeMelee, RopeSwing, UI, WallRun.
- `Docs/ManualQA.md`: Lewis's test checklists.
- `Docs/PRODUCTION.md` and `AGENTS.md`: team process and skill routing.
