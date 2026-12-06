import json, sys, numpy as np
from PIL import Image
R="/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutV2/"
im=Image.open(R+"CanopyScoutV2_ContactSheet.jpg").convert("RGB"); print(im.size)
a=np.array(im).astype(int)
# panel detection: panels are lighter (71,71,73) than gutter (~30)
lum=a.sum(2)/3
cols=np.where((lum>55).mean(0)>0.5)[0]; rows=np.where((lum>55).mean(1)>0.5)[0]
def runs(ix):
    out=[]; s=ix[0]; p=ix[0]
    for i in ix[1:]:
        if i!=p+1: out.append((s,p+1)); s=i
        p=i
    out.append((s,p+1)); return [r for r in out if r[1]-r[0]>100]
cx=runs(cols); ry=runs(rows); print(cx,ry)
names=[["Front","FrontRight","Right","BackRight"],["Back","BackLeft","Left","FrontLeft"],["Top","Bottom","HighFR","HighBL"]]
P={}
for j,(y0,y1) in enumerate(ry):
    for i,(x0,x1) in enumerate(cx):
        n=names[j][i]; c=im.crop((x0,y0,x1,y1)); c.save(R+"views/CS2_%s.png"%n)
        p=np.array(c).astype(int); bg=np.median(p[:12,:12].reshape(-1,3),0)
        m=np.abs(p-bg).sum(2)>36
        ys,xs=np.where(m); bb=[int(xs.min()),int(ys.min()),int(xs.max())+1,int(ys.max())+1]
        P[n]=dict(panel=[int(x0),int(y0),int(x1),int(y1)],bbox=bb,h=bb[3]-bb[1],w=bb[2]-bb[0])
json.dump(P,open(R+"views/panels.json","w"),indent=1)
for n in P: print(n,P[n]["bbox"],P[n]["h"],P[n]["w"])
# front profile: width & x-extent by height fraction
for n in ("Front","Right"):
    c=np.array(Image.open(R+"views/CS2_%s.png"%n).convert("RGB")).astype(int); bg=np.median(c[:12,:12].reshape(-1,3),0); m=np.abs(c-bg).sum(2)>36
    x0,y0,x1,y1=P[n]["bbox"]; H=y1-y0; cxm=(x0+x1)/2
    print(n,"frac_from_top  xmin xmax (in heights, rel centre)  segments")
    for f in np.arange(0.0,1.001,0.025):
        y=min(y1-1,int(y0+f*H)); xs=np.where(m[y])[0]
        if len(xs)==0: continue
        segs=[]; s=xs[0]; p=xs[0]
        for i in xs[1:]:
            if i>p+2: segs.append((s,p)); s=i
            p=i
        segs.append((s,p))
        print("%.3f"%f," ".join("[%.3f,%.3f]"%((s-cxm)/H,(e-cxm)/H) for s,e in segs))
