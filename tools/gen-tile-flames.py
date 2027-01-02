import math
from pathlib import Path
import numpy as np
from PIL import Image
ROOT = Path(__file__).resolve().parent.parent
SHEETS = ROOT / 'Assets/Sprites/sheets'
OUT = ROOT / 'tools/AssetConverter/data/custom-assets'
N = 6
TAU = 2 * math.pi
def crop(s,x,y,w,h): return np.array(Image.open(SHEETS / f'{s}.png').convert('RGBA'))[y:y+h,x:x+w]
HOT={(238,96,18),(248,152,0),(253,248,111),(254,199,68),(132,72,40),(255,132,0)}
EMBER=(132,72,40)
def mask(a,cols): return np.array([[a[y,x,3]>0 and tuple(a[y,x,:3].tolist()) in cols for x in range(a.shape[1])] for y in range(a.shape[0])])
def bend(art,back,allowed,base,sway,stretch,wave,cols=HOT-{EMBER}):
    h,w=allowed.shape; hot=mask(art,cols); out=[]
    for t in range(N):
        p=TAU*t/N; f=back.copy()
        for y in range(h):
            for x in range(w):
                if not allowed[y,x]: continue
                b=base(x); up=max(0,b-y); k=min(1,up/8)
                sy=b-up/(1+stretch*math.sin(p+x*0.55)*k)
                sx=x+sway*k*math.sin(TAU*y/wave+p)
                ix,iy=round(sx),round(sy)
                if 0<=ix<w and 0<=iy<h and hot[iy,ix]: f[y,x]=art[iy,ix]
        out.append(f)
    return out
def brazier():
    a=crop('20409',96,96,32,32); hot=mask(a,HOT); back=a.copy(); back[hot]=0
    # coals under the flames, so gaps show the bowl's inside and not the floor
    for y in range(8,14):
        xs=np.where(a[y,:,3]>0)[0]
        for x in range(xs.min()+1,xs.max()):
            if hot[y,x] : back[y,x]=(40,40,40,255) if y<10 else (5,5,5,255)
    allowed=(back[...,3]==0)|hot
    allowed[13:]&=hot[13:]
    allowed[:, :6]=False; allowed[:,27:]=False
    return bend(a,back,allowed,lambda x:12,1.3,0.22,11)
def wall():
    a=crop('20441',128,160,32,32); hot=mask(a,HOT); back=a.copy()
    back[hot]=(24,19,27,255)
    for x in range(32):
        if hot[22,x]: back[22,x]=(58,51,73,255)
    dark=mask(a,{(24,19,27)})
    return bend(a,back,hot|dark,lambda x:20,1.2,0.25,10)
def oval():
    a=crop('20441',224,0,96,64); hot=mask(a,HOT); back=a.copy(); back[hot]=0
    hole=(a[...,3]==0)|hot
    bottom=[max([y for y in range(64) if hole[y,x]],default=0) for x in range(96)]
    fr=bend(a,back,hole,lambda x:bottom[x],1.8,0.13,16)
    em=[(x,y) for y,x in np.argwhere(mask(a,{EMBER}))]
    for t,f in enumerate(fr):
        for i,(x,y) in enumerate(em):
            age=(t+i*5)%N; yy=y-age+2; xx=x+round(math.sin(TAU*age/N+i))
            if age<5 and 0<=yy<64 and 0<=xx<96 and hole[yy,xx] and f[yy,xx,3]==0: f[yy,xx]=(*((238,96,18) if age==0 else EMBER),255)
    return fr
B,W,O=brazier(),wall(),oval()
names={'brazier':B,'wall-fire':W}
for i,(x,y) in enumerate([(0,0),(32,0),(64,0),(0,32),(32,32),(64,32)]): names[f'oval-fire-{i+1}']=[f[y:y+32,x:x+32] for f in O]
for n,fr in names.items():
    for t,f in enumerate(fr): Image.fromarray(f).save(OUT / f'tile-anim-{n}-{t+1}.png')
