# usage: cs2_sheet.py <model_dir> <out_prefix> [label]   -> comparison sheets + silhouette IoU against the reference panels
import sys, os, numpy as np
from PIL import Image, ImageDraw, ImageFilter
R = "/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutV2/views/CS2_"
md, outp = sys.argv[1], sys.argv[2]; label = sys.argv[3] if len(sys.argv) > 3 else "model"
views = ["Front", "FrontRight", "Right", "BackRight", "Back", "BackLeft", "Left", "FrontLeft"]
def mask_ref(im):
    a = np.array(im.convert("RGB")).astype(np.float32); h, w = a.shape[:2]
    c = [a[4:14, 4:14].reshape(-1, 3).mean(0), a[4:14, -14:-4].reshape(-1, 3).mean(0), a[-14:-4, 4:14].reshape(-1, 3).mean(0), a[-14:-4, -14:-4].reshape(-1, 3).mean(0)]
    u = np.linspace(0, 1, w)[None, :, None]; v = np.linspace(0, 1, h)[:, None, None]
    bg = (c[0]*(1-u) + c[1]*u)*(1-v) + (c[2]*(1-u) + c[3]*u)*v
    d = np.abs(a - bg).sum(2); chroma = (a[..., 0] - a[..., 2]) - (bg[..., 0] - bg[..., 2])
    m = (d > 52) | (chroma > 14)
    mi = Image.fromarray((m*255).astype(np.uint8)).filter(ImageFilter.MinFilter(3)).filter(ImageFilter.MaxFilter(3))
    m = np.array(mi) > 127
    # keep the largest connected blob (drops jpeg specks and the floor shadow fringe)
    from collections import deque
    lab = np.zeros(m.shape, np.int32); best = (0, 0); cur = 0
    for y0, x0 in zip(*np.where(m)):
        if lab[y0, x0]: continue
        cur += 1; q = deque([(y0, x0)]); lab[y0, x0] = cur; n = 0
        while q:
            y, x = q.popleft(); n += 1
            for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                yy, xx = y+dy, x+dx
                if 0 <= yy < m.shape[0] and 0 <= xx < m.shape[1] and m[yy, xx] and not lab[yy, xx]: lab[yy, xx] = cur; q.append((yy, xx))
        if n > best[0]: best = (n, cur)
    return lab == best[1]
def mask_m(im): return np.array(im.convert("RGBA"))[:, :, 3] > 40
def bb(m): ys, xs = np.where(m); return xs.min(), ys.min(), xs.max()+1, ys.max()+1
H = 560; W = 380
def norm(im, m):
    x0, y0, x1, y1 = bb(m); im = im.crop((x0, y0, x1, y1)); mm = Image.fromarray((m[y0:y1, x0:x1]*255).astype(np.uint8))
    s = H/im.height; sz = (max(1, round(im.width*s)), H); return im.resize(sz, Image.LANCZOS), np.array(mm.resize(sz, Image.NEAREST)) > 127
def place(m):
    c = np.zeros((H, W), bool); xs = np.where(m.any(0))[0]; cx = int(round((xs.min()+xs.max())/2)) if len(xs) else m.shape[1]//2
    off = W//2 - cx; x0 = max(0, off); x1 = min(W, off+m.shape[1]); c[:, x0:x1] = m[:, x0-off:x1-off]; return c
sheet = Image.new("RGB", (len(views)*W, 3*H+90), (60, 60, 64)); dr = ImageDraw.Draw(sheet); res = {}
for i, v in enumerate(views):
    r = Image.open(R+v+".png"); m = Image.open(md+"/M_"+v+".png")
    ri, rm = norm(r.convert("RGB"), mask_ref(r)); mi, mm = norm(m.convert("RGBA"), mask_m(m))
    bg = Image.new("RGBA", mi.size, (70, 70, 76, 255)); bg.alpha_composite(mi); mi = bg.convert("RGB")
    sheet.paste(ri, (i*W+(W-ri.width)//2, 30)); sheet.paste(mi, (i*W+(W-mi.width)//2, 30+H+20))
    a = place(rm); b = place(mm); iou = (a & b).sum()/max(1, (a | b).sum())
    ov = np.zeros((H, W, 3), np.uint8); ov[...] = (40, 40, 44); ov[a & b] = (200, 200, 200); ov[a & ~b] = (230, 70, 60); ov[b & ~a] = (60, 140, 235)
    sheet.paste(Image.fromarray(ov), (i*W, 30+2*H+40))
    res[v] = iou; dr.text((i*W+8, 8), "%s  silhouette IoU %.3f" % (v, iou), fill=(255, 255, 255))
dr.text((8, H+34), "TOP: reference   MIDDLE: " + label + "   BOTTOM: overlay (grey = both, red = reference only, blue = model only)", fill=(255, 255, 0))
sheet.save(outp+"_all8.png"); sheet.crop((0, 0, 4*W, 3*H+90)).save(outp+"_A.png"); sheet.crop((4*W, 0, 8*W, 3*H+90)).save(outp+"_B.png")
for v in views: print(v, "IoU %.3f" % res[v])
if os.path.exists(md+"/M_Face.png"):
    S = Image.new("RGB", (4*420, 2*420+10), (60, 60, 64))
    for i, (v, mn) in enumerate([("Front", "Face"), ("Right", "HeadRight"), ("Back", "HeadBack"), ("Left", "HeadLeft")]):
        r = Image.open(R+v+".png").convert("RGB"); x0, y0, x1, y1 = bb(mask_ref(r)); cx = (x0+x1)//2
        if v in ("Right",): cx += 8
        if v in ("Left",): cx -= 8
        S.paste(r.crop((cx-48, y0-8, cx+48, y0+88)).resize((420, 420), Image.LANCZOS), (i*420, 0))
        p = md+"/M_"+mn+".png"
        if os.path.exists(p):
            m = Image.open(p).convert("RGBA"); bg = Image.new("RGBA", m.size, (70, 70, 76, 255)); bg.alpha_composite(m)
            S.paste(bg.resize((420, 420), Image.LANCZOS).convert("RGB"), (i*420, 430))
    S.save(outp+"_head.png")
