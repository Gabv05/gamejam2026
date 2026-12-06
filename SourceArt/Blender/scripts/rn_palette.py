# JAM-084: measure reference palettes (sRGB byte/255 means) for the rune props.
import bpy, numpy as np, json, sys
R = "/Users/lewis/Documents/GameJam2026/Assets/_Game/Art/Textures/"
def load(p):
    im = bpy.data.images.load(R + p); w, h = im.size
    a = np.array(im.pixels[:], np.float32).reshape(h, w, im.channels)[:, :, :3]
    return a
out = {}
for name in ["TempleInteriors/T_TempleLimestone_BaseColor.png", "TempleInteriors/T_TempleMossy_BaseColor.png", "TempleInteriors/T_TempleTrim_BaseColor.png",
             "TempleInteriors/T_TempleFoundation_BaseColor.png", "JungleTemple/T_JungleTemple_BaseColor.png", "RockGolem/T_RockGolem_BaseColor.png"]:
    a = load(name).reshape(-1, 3)
    a = a[a.sum(1) > 0.05]
    mx = a.max(1); mn = a.min(1); sat = (mx - mn) / np.maximum(mx, 1e-4)
    g = a[:, 1]; green = (g > a[:, 0] * 1.08) & (g > a[:, 2] * 1.2) & (sat > 0.25)
    yellow = (a[:, 0] > 0.7) & (a[:, 1] > 0.6) & (a[:, 2] < 0.35)
    stone = ~green & (sat < 0.35)
    d = {"all": a.mean(0).round(3).tolist(), "stone": a[stone].mean(0).round(3).tolist() if stone.any() else None,
         "stone_p10": np.percentile(a[stone], 10, 0).round(3).tolist(), "stone_p90": np.percentile(a[stone], 90, 0).round(3).tolist(),
         "moss": a[green].mean(0).round(3).tolist() if green.any() else None, "moss_frac": round(float(green.mean()), 3),
         "yellow": a[yellow].mean(0).round(3).tolist() if yellow.sum() > 20 else None, "yellow_n": int(yellow.sum())}
    out[name] = d
print("RESULT " + json.dumps(out, indent=1))
