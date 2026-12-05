# Team setup

Repository: https://github.com/Gabv05/gamejam2026

Use this repository root as the Unity project folder. Install Python 3.9+, Git, Unity Hub and the editor version recorded in ProjectSettings/ProjectVersion.txt. For Claude-assisted work install Claude Code and sign into your own account. The shared skill instructions are included in .claude/skills with their scripts and references. Setup verifies these exact versions locally, so skill downloads and paid-service accounts are unnecessary for the shared skill installation.

## After cloning or pulling

On macOS, double-click Setup/Setup.command, or run from the repository root:

```sh
sh Setup/setup.sh
```

On Windows, double-click Setup/setup.cmd or run it from a terminal. Python and Git must be on PATH. Windows users may need to reopen their terminal after a package install. The script installs missing uv and Git LFS using existing Homebrew or winget, enables LFS for this repository, downloads LFS assets and creates this workstation's ignored .mcp.json. Existing connector entries are preserved. Without a supported package manager it reports the missing tools and stops with a nonzero exit code. Run setup again after installing them.

For Blender modelling, install Blender first, close it, then run:

```sh
sh Setup/setup.sh --blender
```

Windows users can run `Setup\setup.cmd --blender`. This uses the upstream Blender add-on installer. Open Blender, enable MCP for Blender in Preferences if needed, and check its server in the viewport sidebar. Blender can prompt you to allow the add-on.

Open this folder through Unity Hub and let its pinned packages resolve. For the generated Unity HTTP configuration, add the Coplay package through Package Manager using `https://github.com/CoplayDev/unity-mcp.git?path=/MCPForUnity#main`, then start its HTTP server at http://localhost:8080/mcp. The integration owner should commit the resulting package manifest and lock so subsequent teammates inherit the same bridge version. If using an existing different Unity connector, retain its local configuration and follow its matching skill. Run setup with `--unity-url URL` when the team uses a different HTTP endpoint and edit an existing local entry when changing it later.

Restart Claude Code in this root, approve the project's MCP servers if prompted, and inspect `/mcp`. Ask it to identify the active Unity project, scene and current console errors. Modellers should also ask for the open Blender file and a viewport capture. Skill verification alone cannot confirm these live connections. Humans still playtest builds.

## Shared and personal capabilities

The initial shared manifest contains 14 skills: Vercel find-skills, the 11 Scenario Unity skills and both Coplay skills. The seven agent definitions are also part of the repository. ElevenLabs creative-studio, account credentials, paid connections and local connector files are excluded from the shared setup. Lewis handles generated voice deliverables for the team. Teammates import the final approved audio clips as ordinary game assets. Add each future owner-only skill name to OWNER_ONLY in Setup/setup.py and its directory to .gitignore before refreshing the shared manifest.

Claude usage depends on each teammate's own access. Installing these instructions does not share Lewis's Claude subscription, model allowance or other paid accounts. Teammates can also open and edit the Unity project without using an agent.

## Keeping the team aligned

Commit Assets and metadata, Packages/manifest.json, Packages/packages-lock.json, ProjectSettings, agent definitions, the shared skill directories and Setup/skills-manifest.json together. The same commit and LFS objects provide the same project files and recorded skill versions. Local accounts, tool installations, graphics hardware and live editor sessions belong to each machine.

Before pulling, save Unity work and commit changes on a feature branch. Pull the team's changes, then rerun setup. If setup reports a changed skill, inspect the diff and restore or reconcile it; it will not overwrite that skill silently. Agree on ownership before editing the same scene, prefab or binary model. Merge completed features into main so teammates can pull the integrated state.

After adding or updating a shared skill, the coordinator reviews its instructions and resources, updates the handbook routing and owning agent, and runs:

```sh
python3 Setup/setup.py --refresh-manifest
python3 Setup/setup.py --check
```

Windows can use `py -3` in place of `python3`. Review and commit the skill contents, skills-lock.json and refreshed manifest. Updating an upstream repository without committing the resulting local files does not update other teammates.

The existing Tools/install-skills.sh delegates to this shared setup. Personal paid tools are configured separately by their owner.

## First publication from Lewis’s Mac

After reviewing the project and running setup, run `sh Setup/first-push.sh`. It uses the agreed GitHub repository, checks that it is empty, stages the project with its ignore rules, commits and pushes to main. Git prompts for your own authentication if needed. Configure your Git name/email if Git requests them. If the repository already has history, the helper stops for integration. It never force pushes. Future work uses normal feature branches and reviewed merges.
