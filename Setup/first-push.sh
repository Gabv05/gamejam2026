#!/bin/sh
# Run locally after installing shared tooling and reviewing the project contents.
set -eu
cd "$(dirname "$0")/.."
repo=https://github.com/Gabv05/gamejam2026.git
python3 Setup/setup.py --check
if ! git rev-parse --git-dir >/dev/null 2>&1; then
  git init -b main
fi
git lfs version >/dev/null
git lfs install --local
if git remote get-url origin >/dev/null 2>&1; then
  current=$(git remote get-url origin)
  if [ "$current" != "$repo" ] && [ "$current" != "https://github.com/Gabv05/gamejam2026" ] && [ "$current" != "git@github.com:Gabv05/gamejam2026.git" ]; then
    echo "Origin points to another repository. Review it before publishing."
    exit 1
  fi
else
  git remote add origin "$repo"
fi
# Refuse to replace an existing remote history. Network/auth errors stop here.
remote_refs=$(git ls-remote origin)
if [ -n "$remote_refs" ]; then
  echo "The GitHub repository has history already. Fetch and integrate it before pushing."
  exit 1
fi
git add --all
python3 - <<'PY'
import subprocess
paths=subprocess.check_output(['git','diff','--cached','--name-only','-z']).decode().split('\0')
for name in paths:
    parts=name.split('/')
    if any(p == '.env' or p.startswith('.env.') and p != '.env.example' for p in parts) or name in {'.mcp.json','.mcp.local.json','.claude/settings.local.json'} or 'creative-studio' in parts:
        raise SystemExit('Private setup file is staged. Unstage it before publishing: '+name)
PY
if ! git diff --cached --quiet; then
  git commit -m "Set up Unity project and shared team production workflow"
fi
git push -u origin HEAD:main
echo "Published. Teammates can clone the repository and run Setup/setup.sh or Setup/setup.cmd."
