# GameJam2026

A third-person traversal-and-combat game set in a jungle, made for a game jam in Unity 6. You play the **Canopy Scout**, a jungle expedition explorer who climbs ledges, shimmies, vaults, wall-runs, swings on ropes and fights with a knife.

The first milestone is a build someone outside the team can play from start to finish.

## Features

- **Traversal:** dynamic movement, ledge hang and shimmy, vaulting, wall-running, rope swing and climb, and a roll out of long falls.
- **Combat:** a three-hit knife combo (the third swing knocks back), combat stance and 8-way strafe, and player health with hit reactions and respawn.
- **Enemies:**
  - **Rock Golem:** starts as a dormant pile of rocks, wakes when you get near, chases and hits hard (medium health, medium damage). It spawns along the paths. When it dies, its wake-up animation plays in reverse.
  - **Monkey:** fast, fragile and weak. It spawns around temples, attacks when you get close and returns home if you escape.
- **World:** a 1 km × 1 km jungle terrain with paths, rocky mountains, jungle temples with interiors and a river with a rope crossing. The world streams in additive chunks.

## Requirements

| Tool | Version |
|---|---|
| Unity | 6000.6.12f1 |
| Render pipeline | URP 17.6 |
| Input System | 1.20.0 |
| Cinemachine | 6.6.0 |
| Git LFS | required for binary art |
| Blender (optional) | 5.x, for editing models and animations |

## Getting started

1. Clone the repository and run `git lfs install` followed by `git lfs pull`.
2. Add the folder in Unity Hub (**Add project from disk**) and open it with 6000.6.12f1. Let the packages resolve and check that the Console is clean.
3. Open `Assets/_Game/Scenes/GAB_THIS_IS_THE_CONCEPT_MAP_USE_THIS_ONE_YOU_CUNT.unity` and press Play.
4. Teammates should run `sh Setup/setup.sh` (Mac) or `Setup\setup.cmd` (Windows). See [Setup/README.md](Setup/README.md).

## Controls

| Action | Input |
|---|---|
| Move | WASD / left stick |
| Look | Mouse / right stick |
| Sprint | Shift |
| Jump / climb / vault | Space |
| Knife attack | Left mouse button |
| Combat stance | Hold right mouse button / left trigger |

Check the Input System asset (`InputSystem_Actions`) for the full and current bindings.

## Project layout

| Path | Contents |
|---|---|
| `Assets/_Game` | All game content: scenes, scripts, prefabs, art |
| `Assets/_Game/Scripts/Runtime` | Gameplay code (player, combat, enemies, world) |
| `Assets/_Game/Scripts/Editor` | Editor-only tools and builders |
| `Assets/_Game/Prefabs/Enemies` | Golem and monkey enemy prefabs |
| `SourceArt` | Editable Blender masters, textures and reference material |
| `Docs` | Design record, production handbook, board, manual QA |
| `Setup` | Teammate setup scripts and shared skill manifest |
| `Tools` | Helper scripts |

## Tuning enemies

All enemy numbers are on the prefabs in `Assets/_Game/Prefabs/Enemies` (`EnemyAgent` and `EnemyHealth`).

| | Health | Damage | Wakes / aggro range | Attack range |
|---|---|---|---|---|
| Rock Golem | 150 | 25 + knockback | 18 m wake, 45 m chase | 5.5 m |
| Monkey | 30 | 8 | 12 m chase | 1.3 m |

To rebuild the prefabs or re-place the enemies, use the menu items **GameJam > Enemies > Build Enemy Prefabs** and **GameJam > Enemies > Place Enemies In Open Scene**.

## Documentation

- [Design record](Docs/DESIGN.md): every mechanic and design decision
- [Current state](Docs/STATE.md): in-flight work and how to apply changes
- [Production handbook](Docs/PRODUCTION.md): workflow, asset pipeline and ownership
- [Work board](Docs/Board.md): tickets and their state
