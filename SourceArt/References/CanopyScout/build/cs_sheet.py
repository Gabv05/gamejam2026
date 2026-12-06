# usage: sheet2.py <model_dir> <out_prefix> [label]
import sys, numpy as np
from PIL import Image, ImageDraw
R="/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScout/views/CanopyScout_"
md, outp = sys.argv[1], sys.argv[2]; label = sys.argv[3] if len(sys.argv)>3 else "model"
views=["Front","FrontRight","Right","BackRight","Back","BackLeft","Left","FrontLeft"]
def mask_ref(im):
    a=np.array(im.convert("RGB")).astype(int); bg=a[2,2]; return np.abs(a-bg).sum(2)>30
def mask_m(im): return np.array(im.convert("RGBA"))[:,:,3]>40
def bb(m): ys,xs=np.where(m); return xs.min(),ys.min(),xs.max()+1,ys.max()+1
H=520; W=330
def norm(im,m):
    x0,y0,x1,y1=bb(m); im=im.crop((x0,y0,x1,y1)); mm=Image.fromarray((m[y0:y1,x0:x1]*255).astype(np.uint8))
    s=H/im.height; sz=(max(1,round(im.width*s)),H); return im.resize(sz,Image.LANCZOS), np.array(mm.resize(sz,Image.NEAREST))>127
def place(m):
    c=np.zeros((H,W),bool); xs=np.where(m.any(0))[0]; cx=int(round((xs.min()+xs.max())/2)) if len(xs) else m.shape[1]//2
    off=W//2-cx; x0=max(0,off); x1=min(W,off+m.shape[1]); c[:,x0:x1]=m[:,x0-off:x1-off]; return c
sheet=Image.new("RGB",(len(views)*W,2*H+70),(60,60,64)); dr=ImageDraw.Draw(sheet); res={}
for i,v in enumerate(views):
    r=Image.open(R+v+".png"); m=Image.open(md+"/M_"+v+".png")
    ri,rm=norm(r.convert("RGB"),mask_ref(r)); mi,mm=norm(m.convert("RGBA"),mask_m(m))
    bg=Image.new("RGBA",mi.size,(70,70,76,255)); bg.alpha_composite(mi); mi=bg.convert("RGB")
    sheet.paste(ri,(i*W+(W-ri.width)//2,30)); sheet.paste(mi,(i*W+(W-mi.width)//2,30+H+20))
    a=place(rm); b=place(mm); iou=(a&b).sum()/max(1,(a|b).sum()); hh=int(H*0.235); hi=(a[:hh]&b[:hh]).sum()/max(1,(a[:hh]|b[:hh]).sum())
    res[v]=(iou,hi); dr.text((i*W+8,8),"%s  IoU %.3f  head %.3f"%(v,iou,hi),fill=(255,255,255))
dr.text((8,H+34),"TOP: reference contact sheet    BOTTOM: "+label,fill=(255,255,0))
sheet.save(outp+"_all.png"); sheet.crop((0,0,4*W,2*H+70)).save(outp+"_A.png"); sheet.crop((4*W,0,8*W,2*H+70)).save(outp+"_B.png")
for v in views: print(v,"IoU %.3f head %.3f"%res[v])
# head close-ups: reference crops (4 views) over model head renders
import os
if os.path.exists(md+"/M_Face.png"):
    S=Image.new("RGB",(4*420,2*420+10),(60,60,64))
    for i,(v,mn) in enumerate([("Front","Face"),("Right","HeadRight"),("Back","HeadBack"),("Left","HeadLeft")]):
        r=Image.open(R+v+".png").convert("RGB"); x0,y0,x1,y1=bb(mask_ref(r)); cx=(x0+x1)//2
        S.paste(r.crop((cx-48,y0-6,cx+48,y0+90)).resize((420,420),Image.LANCZOS),(i*420,0))
        p=md+"/M_"+mn+".png"
        if os.path.exists(p):
            m=Image.open(p).convert("RGBA"); bg=Image.new("RGBA",m.size,(70,70,76,255)); bg.alpha_composite(m)
            w=bg.width; c=bg.crop((int(w*0.14),int(w*0.02),int(w*0.86),int(w*0.74))).resize((420,420),Image.LANCZOS); S.paste(c.convert("RGB"),(i*420,430))
    S.save(outp+"_head.png")
