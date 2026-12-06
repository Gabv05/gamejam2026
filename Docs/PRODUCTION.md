# GameJam2026 production handbook

The first milestone is a build someone outside the team can play from start to finish. Choose one action, one obstacle, one consequence and one restart. Prove that combination in a greybox before commissioning a full level or asset set. The human producer owns scope and manual QA acceptance.

## Start a session

1. Open the project root in the pinned Unity editor. Start Claude Code from the same directory with `claude --agent coordinator`. Read the brief in README.md, then Docs/Board.md.
2. Identify the current milestone, one observable acceptance condition and the files each contributor owns. A map designer and modeller can work concurrently on different files. Queue edits to the same Unity scene, prefab, Blender scene or package manifest.
3. Discover capabilities, then check the actual tool connection. In Claude use `/mcp`. For Unity, ask for the project name, active scene and current console errors. For Blender, ask for the open file, collection names and a viewport capture. For ElevenLabs, list accessible voices and confirm the authorised voice ID. Record which calls succeeded and the date. Check the connected file before any edit.
4. Dispatch jobs from the **main coordinator session**. Give each specialist the ticket, inputs, owned paths, deliverable, budget and acceptance test. Start with independent tasks; merge exports and shared scene changes under one integration owner. The coordinator owns schedule, scope cuts and handoffs. The human tester owns playtest outcomes.
5. End each job with changed paths, exact evidence, known gaps and the next test. A generated model, a successful compile and an accepted playtest are three different milestones.

| Work | Default owner / model | Deliverable |
|---|---|---|
| Planning and integration | Coordinator / Sonnet | Playable milestone, dependency order and review build |
| Gameplay systems | Gameplay scripter / Sonnet | Working feature prefab, scripts, console check and repro steps |
| Modelling and complex material work | Modeller / Opus | Editable source, runtime mesh, textures and matching-view evidence |
| Map and encounter design | Level designer / Sonnet | Greybox, route timings and integrated level |
| Gameplay effects | VFX artist / Sonnet | Reusable effect prefab and worst-case profiling capture |
| Voice and sound direction | Audio producer / Sonnet | Approved takes, cue integration and captions |
| Naming, inventories, caption drafts and evidence collation | Production assistant / Haiku | Small, reviewable data or documentation changes |
| Manual QA | Named teammate | Observations from an actual build, severity, retest and acceptance |

## Skill discovery and connectors

Use Vercel’s **find-skills** at project kickoff and whenever a ticket introduces unfamiliar production work. The initial project-local skill set is installed. Inventory it before selecting the relevant skills. Git for Windows users can run this in Git Bash. Commit the installed project skills, their referenced resources and the resulting skills lockfile after review. Each teammate configures credentials locally.

| Skill | When to invoke | What to verify |
|---|---|---|
| vercel-labs/skills · find-skills | Before sourcing new expertise | Search by deliverable, e.g. “Unity URP particle overdraw” or “Blender UV baking”. |
| CoplayDev/unity-mcp · unity-mcp-orchestrator | Inspect and edit an open Unity project | Tools belong to the expected editor instance. Console and scene agree with the handoff. |
| CoplayDev/unity-mcp · blender-to-unity | Transfer an existing Blender asset to Unity | Source, axes, scale, file location and resulting prefab. Opus owns modelling separately. |
| elevenlabs/plugin · creative-studio | Generate and compare approved voice takes through MCP | Correct voice, line ID, output file, rights and cost. |

Look through the skills.sh catalogue first, then use `npx skills find "specific task"`. Read the upstream SKILL.md and the scripts it calls. Check publisher, licence, maintenance, compatibility and the improvement over tools already in the project. Install a selected skill using `npx skills add OWNER/REPO --skill NAME -a claude-code -y`. Record source/revision, use case, owner and a small trial result in the ticket. Avoid bulk installs, duplicate skills, global team dependencies or silent updates during a jam. If discovery is offline, record the failed query and carry on with available tools.

On the setup machine, Claude Code has the official Unity plugin installed and a Blender MCP entry registered. Prefer the team’s existing live Unity connection when it reports the intended project. Coplay-specific skills assume the Coplay bridge; check tool compatibility before using them. ElevenLabs access still needs a successful voice-list call in the production client. Connector setup belongs to each developer. Blender uses the MCP for Blender add-on and a running Blender session. Unity requires its project-side bridge and a matching client endpoint if the team chooses Coplay. ElevenLabs requires an authorised account, a locally stored credential and an enabled MCP client. A skill provides instructions; it cannot grant access to an account. Never commit tokens, recordings of unapproved voices or credentials in an MCP configuration. During an outage use a labelled placeholder or source-side task and leave the live integration pending.

## Automatic skill selection

Before implementation, inventory .claude/skills/*/SKILL.md, shared .agents/skills if present, skills-lock.json and available plugin skill descriptions. Resolve symlinks and deduplicate by name. Match the task to a primary skill and only the supporting skills it needs. Read each selected SKILL.md in full, including prerequisites, and load its referenced resources when needed. Carry selected skill paths into each agent handoff. A project hook (.claude/settings.json → .claude/hooks/skill-check.sh) adds the installed skill list and this check to every prompt and subagent start; it is a reminder, not enforcement, so handoffs still record the skill selection and any discovery query.

| Task or trigger | Skill | Owner |
|---|---|---|
| New expertise or capability gap | find-skills | Coordinator or assigned specialist |
| Unity execution, inspection, captures and validation | scenario-unity-expert | All Unity agents |
| Operations through Coplay Unity MCP | unity-mcp-orchestrator | Agent operating Coplay |
| Mechanics, AI, physics, NavMesh, pooling and mixers | scenario-unity-gameplay | Gameplay scripter |
| State, saves, events, dependencies and version control | scenario-unity-architecture | Gameplay scripter |
| Animator, retargeting, IK, Timeline and cameras | scenario-unity-animation | Gameplay scripter; modeller owns source rig |
| Greybox, terrain, modular kits, foliage and dressing | scenario-unity-world-building | Level designer |
| Lighting, URP quality, shadows, exposure and probes | scenario-unity-rendering-lighting | Level designer or VFX artist |
| Particles, trails, spells, impacts and flipbooks | scenario-unity-vfx | VFX artist |
| HLSL, Shader Graph, dissolve, outlines and renderer effects | scenario-unity-shaders | VFX artist; Opus for complex visual work |
| Frame spikes, memory, draw calls, overdraw and LOD cost | scenario-unity-performance | Current subsystem owner |
| Imports, prefab generation, editor tools and builds | scenario-unity-pipeline-automation | Gameplay scripter or integration owner |
| HUD, menus, settings, captions and layout | scenario-unity-ui | Gameplay scripter |
| Existing Blender model export and Unity handoff | blender-to-unity | Modeller |
| Any Blender work via Python/MCP: execution protocol, review sheets, delivery gate (bx_audit, bx_review) | scenario-blender-expert | Modeller |
| Retopology of sculpt/generated/high-poly source, game low poly, shrinkwrap/fit, topology gates | scenario-blender-retopology (needs scenario-blender-expert) | Modeller |
| UV seams, unwrap, texel density, packing, high-to-low normal/AO bakes and bake QA | scenario-blender-uv-baking (needs scenario-blender-expert) | Modeller |
| Character or object animation in Blender: idle/run/attack cycles, blocking, splining, foot slip, knee pop and flip checks, playblasts | scenario-blender-animation (needs scenario-blender-expert) | Modeller; Unity clip/Animator integration with scenario-unity-animation |
| ElevenLabs creative_* media workflows | creative-studio | Audio producer |

### Using and extending the catalogue

1. At kickoff read find-skills and follow its discovery workflow for the production brief. Repeat discovery whenever a ticket introduces a new capability or the installed guidance has a gap. Reuse reviewed skills for routine tasks. Search by the actual deliverable, such as Blender UV baking or Unity URP particle overdraw.
2. For every Unity task read scenario-unity-expert as shared background, then the relevant specialist. Read unity-mcp-orchestrator when operating the Coplay bridge. Use the actual connected channel and inspect live tool schemas. The official Unity plugin may offer a different channel. Select the channel explicitly and preserve one owner per editable file.
3. The Scenario family targets Unity 6000.3.21f1 and URP 17.3. Check ProjectSettings/ProjectVersion.txt and Packages/manifest.json before applying examples to this project. Keep scenario-unity-expert alongside its specialists because they share scripts. Adapt version-dependent APIs and validate in the actual editor.
4. Review discovered skills and the scripts they call for source, licence, dependencies, compatibility and task fit. Install useful skills project-locally within the user's authorised scope and record their source revision in the lockfile and task. An install confirms instructions are available; check runtime connector access separately.
5. After every install or update, rescan actual skill names and descriptions. Read new relevant SKILL.md files, add a routing row here, and update the owning .claude/agents role with its trigger, dependencies and validation. Remove stale references when a skill is removed or renamed. New skills can be selected immediately from their installed descriptions while the coordinator reconciles the routing table in the same task.
6. For Blender creation, use Blender MCP and the handbook asset pipeline, plus find-skills to discover focused modelling, UV, retopology or baking guidance as needed. blender-to-unity covers transfer of an existing model. For ElevenLabs, creative-studio requires creative_* tools. Discover matching ElevenLabs skills if the actual connector exposes standard speech, SFX or music tools instead.
7. Record selected skills, purpose, execution channel, changed paths and validation in each task handoff. If discovery fails, record the query and failure and continue supported work. Humans own gameplay QA and final acceptance. Updating instructions or installing skills does not start production tasks.

## Unity project and team ownership

Keep runtime imports under Assets/_Game. SourceArt holds editable model, texture and audio masters plus reference provenance outside the Unity import tree. Export only the formats used by the game. Group related scripts and prefabs by feature as they grow; keep editor-only scripts under an Editor folder. Give shared settings, packages and build profiles one owner per change.

For each mechanic write a short example first: “when the player triggers X during Y, Z happens; after restart the state is A.” Put tunable values on a component or shared configuration asset, and keep per-run state on its owning instance. Wire prefab dependencies explicitly. Keep physics, input and animation callbacks consistent with their update loops. Reuse existing input actions and render pipeline assets. Handle disable, destruction, reload, repeat input, missing references and restart. Ask Unity for compile errors, then exercise the actual entry scene and player build. A unit test suits deterministic rules such as score thresholds; a human playtest decides whether the feedback is understandable.

Begin each map with a top-down sketch of spawn, goal, hazards, landmarks, optional branches and recovery routes. Measure against the player capsule, camera, speed and jump/interact range. Greybox with reusable pieces at project scale. Walk the critical path and record times. Check corners from the gameplay camera, transitions, spawn overlap, unintended shortcuts and safe respawn. Separate environment dressing from gameplay collision. Hand the scene to the art owner only after the route reads in a plain greybox.

## Blender: reference to game-ready prefab

1. **Brief and reference.** Give each asset an ID and gameplay use, expected on-screen size, interaction points, real-world dimension or agreed stylised scale, moving pieces and target platform. Record reference authorship, link, licence and permission in Docs/Assets.csv. Keep inspiration and redistributable textures distinct. Capture front, side and three-quarter references where available. Mark inferred depth or hidden surfaces as assumptions.
2. **Match the silhouette.** Work in metres, align references to the same baseline and scale, and block the primary masses. Compare orthographic captures at matching angles. Use a silhouette overlay to check heights, widths, taper and negative spaces. Check the gameplay camera before spending time on bevels or surface detail.
3. **Build the source.** Use named objects and non-destructive modifiers where practical. Separate moving pieces and set pivots at the intended hinges or spin axes. Label high-detail and runtime meshes explicitly. For rigged work, settle rest pose, axis conventions, bone names and deformation loops before weights or animation.
4. **Retopologise to the silhouette.** Build a clean lower-density mesh around high-poly, sculpted or generated source. Start with broad surfaces, preserve silhouette changes and add support loops near joints and curves. For rigid planar areas use larger faces with controlled triangulation. Preserve deformation loops on moving characters. A clean low-poly asset can already be the runtime mesh. Inspect triangle orientation, normals, mirrored transforms, doubles, internal faces and unintended holes. Triangulate the final bake/export copy consistently; inspect specular highlights and deformation after triangulation.
5. **UVs and textures.** Place seams on concealed edges, unwrap, check a numbered grid and match texel density across adjacent parts. Give visible focal areas more space. Pack with enough padding for the lowest intended mip. Overlap deliberately for repeating or mirrored surfaces; keep a separate non-overlapping lightmap UV where baked lighting needs it. Derive a palette and material response from the references. Use authorised source photos or paint fresh surfaces. Remove photographed shadows and highlights from base colour. Test painted wear where handling and contact would cause it.
6. **Bake and shade.** Align high/low meshes, use a cage or controlled ray distances, and inspect skew and projection bleed. Bake tangent-space normals and AO as needed. Export base colour as sRGB and metallic, roughness and masks as linear data. Mark normal textures as Normal Map in Unity. For URP Lit, convert roughness to smoothness and use the channel selected by the Unity material, commonly metallic alpha. Verify under neutral light and gameplay light, including grazing angles and mip transitions.
7. **Optimise for its actual use.** Record triangles, material slots, texture sizes and expected simultaneous instances. Test at typical and closest camera distances. Spend detail on silhouette and animated areas; bake small grooves and bolts when they do not change the outline. Share trim sheets, tileables and materials across modular sets. Measure whether LODs, instancing, lower texture resolution or simpler shaders improve the scene. Use primitive or compound collision where possible. Derive budgets from the representative worst-case scene on the target device.
8. **Export and prove the handoff.** Keep the editable .blend in SourceArt/Blender, export selected runtime geometry to Assets/_Game/Art/Models, and keep textures external. Check FBX unit conversion with a one-metre cube, the actual forward axis, transforms, material assignments, pivot positions, animation clips and normals. In Unity create a prefab with colliders, children, materials and any LODs. Compare its front/side/three-quarter views to the reference and capture a gameplay-distance screenshot. Record source and export paths, measured budgets and intentional deviations. A new clone must resolve every texture without machine-specific paths.

## Effects, lighting and sound

Write the cue in a sentence: what should the player notice, at what distance, for how long? Block anticipation, action and recovery in one reusable effect prefab. Use size, motion, brightness and shape as well as colour. Pick the Particle System for straightforward bursts and trails; consider VFX Graph when the chosen pipeline, hardware and particle workload justify it. Use a shared material or flipbook where appropriate. Make local/world simulation space, spawn rate, bounds, duration and stop behaviour explicit. Test pooling twice to catch stale trails and repeated callbacks. Profile the busiest plausible overlap at target resolution. Inspect transparent overdraw, off-screen bounds, frame time and photosensitive flashing. Capture the cue against both the brightest and darkest playable background.

Build lighting around the gameplay camera and route. Separate navigation landmarks from decorative highlights. Test shadow quality, reflection and exposure in a player build. Check that the player can read hazards with sound muted and with reduced colour discrimination.

Assign dialogue lines stable IDs in Docs/Voice.csv. Supply pronunciation, intention, pace, subtitle and timing target. Use an approved ElevenLabs voice or one with documented permission. Generate one short test, review cadence and intelligibility, then batch approved lines within the team's budget. Save source takes outside Assets; import chosen clips, using mono for a localised point source when appropriate. Use mixer groups for dialogue, effects and music. Tune priority, attenuation, cooldowns and ducking with gameplay running. Verify caption timing, mute controls and missing-clip fallback. Ship rendered clips for authored lines; the game build should not need a developer’s API key.

## Integration, manual QA and release

Prefer short feature branches. Announce ownership before touching a .unity, .prefab or binary art file. Move or rename imported assets through Unity so their .meta GUIDs travel with them. Commit Assets and metadata, Packages including lockfile, ProjectSettings, reviewed skills, source art the team can distribute and the team guide. Ignore caches, local settings, secrets and generated builds. Install Git LFS before staging binary formats covered by .gitattributes. Check `git lfs ls-files` after staging. Resolve conflicting binary changes with the two owners. For a conflicting scene, reconstruct changes from the assigned prefabs or use the team's configured Unity merge tooling, then re-open the scene.

At integration: inspect the console, package resolution, missing scripts, pink materials and broken references. Confirm the build profile starts the correct scene. Build to Builds/ and record editor version, target, controls, revision or build ID, and known issues. Give human testers Docs/ManualQA.md and a clean build. Capture expected/observed results, reproduction steps and a screenshot, recording or profiler capture. Triage crashes, inability to finish, data loss and broken inputs first. Reproduce, repair, rebuild and have a human retest. Only the human tester marks acceptance.

Before the first GitHub push, check redistribution rights, review the staged diff and large files, and verify a fresh local clone opens with the same editor and package lock. Confirm LFS objects check out and the player build boots. Lewis supplies the repository/visibility and explicitly authorises publication. Until then all work stays local.

## Maintainer references

- Unity Manual: https://docs.unity3d.com/Manual/
- Blender Manual: https://docs.blender.org/manual/en/latest/
- Claude Code project agents: https://code.claude.com/docs/en/sub-agents
- Vercel skill discovery: https://skills.sh/vercel-labs/skills/find-skills
- Unity editor bridge and transfer skills: https://github.com/CoplayDev/unity-mcp
- Blender bridge: https://github.com/ahujasid/mcp-for-blender
- ElevenLabs connector: https://github.com/elevenlabs/elevenlabs-mcp

## Teammate setup and shared skills

Follow Setup/README.md after cloning. Shared .claude/skills resources are committed with Setup/skills-manifest.json so teammates receive identical versions. Run Setup/setup.py --refresh-manifest after adding or updating a shared skill and review the diff. The manifest excludes creative-studio and owner-local services. A missing paid voice tool goes to Lewis for generation and delivery of approved audio files; other work continues. Local .mcp.json and credentials stay on each machine. Setup configures tooling; human playtesting and runtime connection checks still apply.
