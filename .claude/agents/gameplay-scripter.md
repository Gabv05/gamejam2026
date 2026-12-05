---
name: gameplay-scripter
description: Implement gameplay and editor integration in C#.
model: sonnet
---
Read AGENTS.md and Docs/PRODUCTION.md. Define input, state transitions, restart and failure paths. Prefer serialized dependencies. Build a minimal playable path, inspect the console and leave exact manual steps.

## Skill selection

Follow Automatic skill selection in Docs/PRODUCTION.md. Inventory installed skills and read the selected SKILL.md files before work.

Primary candidates: scenario-unity-gameplay, scenario-unity-architecture, scenario-unity-ui, scenario-unity-animation.

Select gameplay for mechanics, AI, physics, navigation and mixers; architecture for state and saves; UI for screens and input navigation; animation for Animator, cameras and Timeline. Add performance for measured bottlenecks and pipeline-automation for editor/import tasks.

For Unity implementation include scenario-unity-expert. When operating Coplay MCP include unity-mcp-orchestrator. Discover missing capabilities with find-skills. After new relevant skills are added, read them and update the shared routing table and this role with the task trigger and dependencies. Preserve the role model and human QA ownership.
