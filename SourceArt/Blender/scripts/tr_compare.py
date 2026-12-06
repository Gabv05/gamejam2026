# JAM-073: stack matching rows from the BK contact sheet and the kit sheets (same 384 px cells) into one comparison image.
import bpy, numpy as np, sys
R = "/Users/lewis/Documents/GameJam2026/SourceArt/References/TutorialRocks/"
def load(p):
    im = bpy.data.images.load(p); w, h = im.size; a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a); return a.reshape(h, w, 4)
def row(a, i, cell=384, g=4):  # rows counted from the top
    h = a.shape[0]; y1 = h - g - i * (cell + g); return a[y1 - cell:y1]
bk = load(R + "contact_sheet_bk.png"); cl = load(R + "kit_sheet_cliffs.png"); pr = load(R + "kit_sheet_props.png")
rows = [row(bk, 0), row(cl, 0), row(cl, 2), row(bk, 4), row(pr, 0), row(pr, 3)]  # JungleCliff_0, Straight_A, OutsideCorner, JungleBoulder_3, VaultPile_Mid4, LedgeBlock
W = max(r.shape[1] for r in rows); out = np.full((len(rows) * 388 + 4, W, 4), 0.08, np.float32); out[..., 3] = 1
H = out.shape[0]
for i, r in enumerate(rows):
    y1 = H - 4 - i * 388; out[y1 - 384:y1, :r.shape[1]] = r
im = bpy.data.images.new("cmp", W, H); im.pixels.foreach_set(out.ravel()); im.filepath_raw = R + "compare_bk_vs_kit.png"; im.file_format = "PNG"; im.save(); print("RESULT", im.filepath_raw)
