#!/usr/bin/env python3
"""Check shared skills and configure this workstation's free production tooling."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parent.parent
MANIFEST = ROOT / 'Setup/skills-manifest.json'
OWNER_ONLY = {'creative-studio'}


def run(args):
    subprocess.run(args, cwd=ROOT, check=True)


def tool(name):
    found = shutil.which(name)
    if found:
        return found
    for directory in [Path.home()/'.local/bin', Path('/opt/homebrew/bin'),
                      Path.home()/'AppData/Local/Microsoft/WinGet/Links']:
        for suffix in ['', '.exe', '.cmd']:
            p = directory / (name + suffix)
            if p.is_file():
                return str(p)
    return None


def files_for(folder):
    return {str(f.relative_to(ROOT)).replace('\\', '/'):
            hashlib.sha256(f.read_bytes()).hexdigest()
            for f in sorted(folder.rglob('*'))
            if f.is_file() and '__pycache__' not in f.parts and f.suffix != '.pyc'}


def refresh():
    old = json.loads(MANIFEST.read_text(encoding='utf-8'))
    lockpath = ROOT / 'skills-lock.json'
    lock = json.loads(lockpath.read_text(encoding='utf-8')).get('skills', {}) if lockpath.exists() else {}
    skills = {}
    for folder in sorted((ROOT/'.claude/skills').iterdir()):
        if folder.name in OWNER_ONLY or not (folder/'SKILL.md').is_file():
            continue
        previous = old['skills'].get(folder.name, {})
        record = lock.get(folder.name, previous)
        if not record.get('source') or not record.get('commit'):
            raise RuntimeError('Record source and commit for ' + folder.name + ' in skills-lock.json first.')
        if not folder.resolve().is_relative_to(ROOT):
            raise RuntimeError('Copy all resources into the project first: ' + folder.name)
        skills[folder.name] = {k: record[k] for k in ['source', 'commit']}
        skills[folder.name]['files'] = files_for(folder)
    MANIFEST.write_text(json.dumps({'skills': skills}, indent=2)+'\n', encoding='utf-8')
    print('Refreshed shared manifest. Review and commit all skill resources and the manifest.')


def verify():
    skills = json.loads(MANIFEST.read_text(encoding='utf-8'))['skills']
    for name, entry in skills.items():
        folder = ROOT/'.claude/skills'/name
        if files_for(folder) != entry['files']:
            raise RuntimeError('Shared skill differs or is missing: ' + name + '. Restore from the team commit or review changes and refresh the manifest.')
    print('Verified', len(skills), 'shared skills including their scripts and references.')


def ensure_tools(install):
    missing = []
    for binary, brew_name, winget_id in [('uvx', 'uv', 'astral-sh.uv'), ('git-lfs', 'git-lfs', 'GitHub.GitLFS')]:
        if not tool(binary) and install:
            if sys.platform == 'darwin' and tool('brew'):
                run([tool('brew'), 'install', brew_name])
            elif sys.platform == 'win32' and tool('winget'):
                run([tool('winget'), 'install', '--id', winget_id, '-e', '--accept-source-agreements', '--accept-package-agreements'])
        if not tool(binary):
            missing.append(binary)
    if missing:
        raise RuntimeError('Install ' + ', '.join(missing) + ' and reopen your terminal. Mac uses Homebrew; Windows uses winget. Then rerun setup. Claude Code and Unity Hub are installed separately.')
    return tool('uvx'), tool('git-lfs')


def configure(uvx, url):
    p = ROOT/'.mcp.json'
    data = json.loads(p.read_text(encoding='utf-8')) if p.exists() else {}
    servers = data.setdefault('mcpServers', {})
    candidates = {'unityMCP': {'type': 'http', 'url': url},
                  'blender': {'type': 'stdio', 'command': uvx, 'args': ['mcp-for-blender']}}
    changed = False
    for name, entry in candidates.items():
        if name not in servers:
            servers[name] = entry
            changed = True
        else:
            print('Keeping existing connector entry:', name)
    if changed:
        if p.exists():
            backup = ROOT/'Setup/local/mcp-before-setup.json'
            backup.parent.mkdir(parents=True, exist_ok=True)
            if not backup.exists():
                shutil.copy2(p, backup)
        temporary = p.with_suffix('.json.tmp')
        temporary.write_text(json.dumps(data, indent=2)+'\n', encoding='utf-8')
        os.chmod(temporary, 0o600)
        temporary.replace(p)
    print('Local Unity and Blender client configuration ready. Approve project MCP servers in Claude Code when prompted.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', help='Read-only verification of shared files and workstation prerequisites')
    parser.add_argument('--install-tools', action='store_true', help='Install missing uv and Git LFS using existing Homebrew or winget')
    parser.add_argument('--blender', action='store_true', help='Install the Blender add-on using its upstream installer; close Blender first')
    parser.add_argument('--refresh-manifest', action='store_true', help='Maintainer: record newly added or deliberately changed shared skills')
    parser.add_argument('--unity-url', default='http://localhost:8080/mcp')
    args = parser.parse_args()
    if args.refresh_manifest:
        refresh()
        return
    verify()
    version = (ROOT/'ProjectSettings/ProjectVersion.txt').read_text().splitlines()[0].split(': ', 1)[1]
    print('Required Unity editor:', version)
    print('Claude Code:', 'found' if tool('claude') else 'install separately and sign into your own account')
    print('Git:', 'found' if tool('git') else 'install Git before setup')
    if args.check:
        for name in ['uvx', 'git-lfs']:
            print(name + ':', 'found' if tool(name) else 'missing')
        print('Read-only check complete. Runtime connections and Unity import still require verification.')
        return
    if not tool('git'):
        raise RuntimeError('Install Git, then rerun setup.')
    uvx, lfs = ensure_tools(args.install_tools)
    run([lfs, 'install', '--local'])
    remotes = subprocess.check_output([tool('git'), 'remote'], cwd=ROOT, text=True).strip()
    head = subprocess.run([tool('git'), 'rev-parse', '--verify', 'HEAD'], cwd=ROOT, capture_output=True)
    if remotes and head.returncode == 0:
        run([lfs, 'pull'])
    else:
        print('New local repository: LFS download will be available after the first shared commit.')
    configure(uvx, args.unity_url)
    if args.blender:
        run([uvx, 'mcp-for-blender', 'install-addon'])
    print('Shared files and local configuration are ready.')
    print('Open this root in Unity Hub with editor ' + version + '; let packages resolve.')
    print('Enable the Coplay bridge in Unity with HTTP matching --unity-url. See Setup/README.md.')
    print('For modelling, open Blender and start its MCP server. Use --blender to install its add-on.')
    print('Restart Claude Code, check /mcp and ask for the active project, scene and Blender file.')
    print('Editor installation, account sign-in and live connection checks remain workstation steps.')


if __name__ == '__main__':
    try:
        main()
    except (RuntimeError, OSError, ValueError, subprocess.CalledProcessError) as error:
        print('Setup incomplete:', type(error).__name__, file=sys.stderr)
        if isinstance(error, RuntimeError):
            print(str(error), file=sys.stderr)
        sys.exit(1)
