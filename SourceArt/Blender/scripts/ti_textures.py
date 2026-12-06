# TEMPLE-INT-001: tileable texture set from the temple interior contact sheets.
# Run: blender -b --factory-startup --python-exit-code 1 -P ti_textures.py -- <refdir> <outdir> [<outdir2>]
# Crops each swatch, makes it wrap (half-offset + edge crossfade), resamples to 512, and derives an
# OpenGL (+Y) tangent normal map from luminance. Base colour is sRGB, normals are linear data.
import bpy, sys, os, json
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
REF, OUTS = argv[0], argv[1:]
SIZE = 512

# (name, sheet, x0, y0, x1, y1 in top-left pixel coords, normal strength)
CROPS = [
    ("Limestone",  "Temple_Textures.png",     18,  59,  438, 408, 5.0),
    ("RunWall",    "Temple_Textures.png",    461,  59,  876, 408, 2.0),
    ("Floor",      "Temple_Textures.png",    900,  59, 1316, 408, 5.0),
    ("Trim",       "Temple_Textures.png",   1340,  59, 1756, 408, 6.0),
    ("Mossy",      "Temple_Textures.png",     18, 467,  438, 834, 5.0),
    ("Foundation", "Temple_Textures.png",    461, 467,  876, 834, 5.0),
    ("Iron",       "Temple_Textures.png",   1340, 467, 1756, 834, 2.0),
    ("Terracotta", "Small_Temple_Addons.png", 784, 580, 1140, 980, 2.5),
    ("RootBark",   "Small_Temple_Addons.png",1164, 580, 1520, 980, 6.0),
]
# Trim is a horizontal band: wrap only along X so the frieze rows stay intact.
WRAP_Y = {"Trim": False}

def load(path):
    img = bpy.data.images.load(path, check_existing=True)
    w, h = img.size
    a = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, img.channels)
    return a[::-1, :, :3].copy()  # top-left origin, RGB (values are the stored sRGB bytes /255)

def resample(a, H, W):
    h, w, _ = a.shape
    ys = np.linspace(0, h - 1, H); xs = np.linspace(0, w - 1, W)
    y0 = np.floor(ys).astype(int); x0 = np.floor(xs).astype(int)
    y1 = np.minimum(y0 + 1, h - 1); x1 = np.minimum(x0 + 1, w - 1)
    fy = (ys - y0)[:, None, None]; fx = (xs - x0)[None, :, None]
    top = a[y0][:, x0] * (1 - fx) + a[y0][:, x1] * fx
    bot = a[y1][:, x0] * (1 - fx) + a[y1][:, x1] * fx
    return top * (1 - fy) + bot * fy

def make_tileable(a, wrap_y=True, band=0.18):
    h, w, _ = a.shape
    s = np.roll(a, w // 2, axis=1)
    if wrap_y: s = np.roll(s, h // 2, axis=0)
    def ramp(n):
        d = np.minimum(np.arange(n), np.arange(n)[::-1]) / (n * band)
        d = np.clip(d, 0, 1); return d * d * (3 - 2 * d)
    wx = ramp(w)[None, :]
    wy = ramp(h)[:, None] if wrap_y else np.ones((h, 1))
    m = (wx * wy)[:, :, None]
    return a * m + s * (1 - m)

def blur(x, r=1):
    for _ in range(r):
        x = (x + np.roll(x, 1, 0) + np.roll(x, -1, 0) + np.roll(x, 1, 1) + np.roll(x, -1, 1)) / 5.0
    return x

def normal_from(a, strength):
    lum = a[:, :, 0] * 0.3 + a[:, :, 1] * 0.59 + a[:, :, 2] * 0.11
    hgt = blur(lum, 2)
    dx = (np.roll(hgt, -1, 1) - np.roll(hgt, 1, 1)) * 0.5
    dy_down = (np.roll(hgt, -1, 0) - np.roll(hgt, 1, 0)) * 0.5   # rows go downward in top-left order
    nx = -dx * strength; ny = dy_down * strength; nz = np.ones_like(nx)  # +Y up (OpenGL)
    l = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.stack([nx / l * 0.5 + 0.5, ny / l * 0.5 + 0.5, nz / l * 0.5 + 0.5], -1)

def save(arr, path, colorspace):
    h, w, _ = arr.shape
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=False, float_buffer=False)
    img.colorspace_settings.name = colorspace
    rgba = np.concatenate([arr[::-1], np.ones((h, w, 1), np.float32)], -1)
    img.pixels.foreach_set(np.clip(rgba, 0, 1).astype(np.float32).ravel())
    img.filepath_raw = path; img.file_format = "PNG"; img.save()
    bpy.data.images.remove(img)

sheets = {}
report = {}
for name, sheet, x0, y0, x1, y1, st in CROPS:
    if sheet not in sheets: sheets[sheet] = load(os.path.join(REF, sheet))
    crop = sheets[sheet][y0:y1, x0:x1]
    base = resample(crop, SIZE, SIZE)
    base = make_tileable(base, WRAP_Y.get(name, True))
    nrm = normal_from(base, st)
    seam = float(np.abs(base[:, 0] - base[:, -1]).mean())
    report[name] = {"crop_px": [x1 - x0, y1 - y0], "mean": [round(float(v), 3) for v in base.reshape(-1, 3).mean(0)], "wrap_seam_x": round(seam, 4)}
    for out in OUTS:
        os.makedirs(out, exist_ok=True)
        save(base, os.path.join(out, f"T_Temple{name}_BaseColor.png"), "sRGB")
        save(nrm, os.path.join(out, f"T_Temple{name}_Normal.png"), "Non-Color")
print("RESULT " + json.dumps(report))
