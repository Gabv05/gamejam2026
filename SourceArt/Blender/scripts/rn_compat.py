# JAM-084: load the scenario-blender skill modules on Blender 4.4.1 (skills target 5.2).
# Only change: `image_settings.media_type` (5.0+) is skipped when the attribute does not exist.
import sys, types, re
SK = "/Users/lewis/Documents/GameJam2026/.claude/skills"
def load(name, path):
    src = open(path).read()
    src = re.sub(r"^(\s*)(\S+\.media_type\s*=\s*.+)$", r"\1try: \2\n\1except AttributeError: pass", src, flags=re.M)
    m = types.ModuleType(name); m.__file__ = path; sys.modules[name] = m
    exec(compile(src, path, "exec"), m.__dict__); return m
bx_review = load("bx_review", SK + "/scenario-blender-expert/scripts/bx_review.py")
bx_audit = load("bx_audit", SK + "/scenario-blender-expert/scripts/bx_audit.py")
sys.path.append(SK + "/scenario-blender-uv-baking/scripts")
