#!/bin/sh
# Injects a skill-selection reminder. Usage: skill-check.sh <HookEventName>
# Prints JSON only; never blocks. See Docs/PRODUCTION.md "Automatic skill selection".
event="${1:-UserPromptSubmit}"
root="${CLAUDE_PROJECT_DIR:-.}"
skills=""
for d in "$root"/.claude/skills/*/; do
  [ -f "$d/SKILL.md" ] || continue
  n=$(basename "$d")
  skills="${skills:+$skills, }$n"
done
msg="Skill check (Docs/PRODUCTION.md, Automatic skill selection). Installed project skills: ${skills:-none}. Before acting, match this task to a primary skill and read its SKILL.md. If the task introduces a capability none of these cover, or the guidance has a gap, read .claude/skills/find-skills/SKILL.md and run discovery (npx skills find \\\"<deliverable>\\\"); record the query and result, or the failure if offline. Do not install without review. Skip this for tasks the installed skills already cover."
printf '{"hookSpecificOutput":{"hookEventName":"%s","additionalContext":"%s"}}\n' "$event" "$msg"
