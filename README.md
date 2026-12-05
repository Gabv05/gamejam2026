# GameJam2026

Open this folder as a project using Unity Hub → Add project from disk. Starter editor: **6000.6.12f1**. The project includes the matching Universal 3D template, URP settings, package manifest and package lock. Start in Assets/Scenes/SampleScene.unity. Put team-owned content in Assets/_Game. Keep editable Blender masters and reference sources in SourceArt. Existing sword files in the destination can stay where they are until their owner chooses how to use them.

## Team quick start

1. Install the pinned editor and the build module for the team's target. Open the project, let packages resolve and check the Console.
2. Install Git LFS before adding art to version control. On macOS with Homebrew use `brew install git-lfs`, then `git lfs install`. The staged starter has a local main branch. If you copied the files without .git, run `git init -b main` once in the final folder. After the first shared commit, teammates clone the repository and run `git lfs pull`.
3. Run `sh Tools/install-skills.sh` once when online. Configure the team's Unity, Blender and ElevenLabs connectors in Claude Code on each workstation. Keep credentials local. See Docs/PRODUCTION.md for connection checks.
4. Run `claude --agent coordinator` from this directory. Use Docs/Board.md to assign the first playable milestone. Humans playtest the build using Docs/ManualQA.md.
5. Record the concept, camera, deadline, target device, team owners, jam AI policy and asset budget here once agreed. Current defaults are a 3D URP project and a platform-neutral production pipeline. GitHub publication requires Lewis’s later instruction.

[Production handbook](Docs/PRODUCTION.md) · [Work board](Docs/Board.md) · [Manual QA](Docs/ManualQA.md) · [Art register](Docs/Assets.csv) · [Dialogue register](Docs/Voice.csv)

## Joining the team

After cloning, follow [Setup/README.md](Setup/README.md). Shared skills are included in the checkout. Run `sh Setup/setup.sh` on Mac or `Setup\setup.cmd` on Windows. Setup reports remaining editor, account and connector checks. The shared workflow uses your own Claude access; Lewis handles owner-paid media services.
