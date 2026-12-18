import json, numpy as np
from PIL import Image
import io
S=0.7
def load(p):
    return np.array(Image.open(p).convert('RGB')).astype(np.float64)
base='Assets/FoilLab/Data/Baked/'
near=load(base+'cda-near.png.bytes')
W=near.shape[0]
half=1600*S; px=2*half/W
v=near[:,:,0]*256+near[:,:,1]
H=(v/10-200)*S
water=near[:,:,2]>127
Hg=np.where(water,np.minimum(H,0),np.maximum(H,0))
def hat(x,z):
    fx=np.clip((x+half)/px-0.5,0,W-1.0001); fz=np.clip((z+half)/px-0.5,0,W-1.0001)
    ix=int(fx); iz=int(fz); tx=fx-ix; tz=fz-iz
    a=Hg
    return (a[iz,ix]*(1-tx)+a[iz,ix+1]*tx)*(1-tz)+(a[iz+1,ix]*(1-tx)+a[iz+1,ix+1]*tx)*tz
def isw(x,z):
    ix=int(np.clip(np.floor((x+half)/px),0,W-1)); iz=int(np.clip(np.floor((z+half)/px),0,W-1)); return water[iz,ix]
if __name__=='__main__':
    d=json.load(open('Assets/StreamingAssets/landmarks/cda-astra/cda-astra.json'))
    print('px',px,'water frac',water.mean(), 'Hmax',Hg.max())
    rows=[]
    for h in d['hulls']:
        p=np.array(h['hull']).reshape(-1,2); c=p.mean(0)
        if abs(c[0])>half or abs(c[1])>half: continue
        rows.append((h['kind'],h['name'].replace('CDA_AUTHORED__',''),h['z0']*S,h['z1']*S,hat(*c),isw(*c)))
    import collections
    for k in ('ground','dock','building'):
        r=[x for x in rows if x[0]==k]
        print(k,len(r))
        for x in r[: (40 if k=='ground' else 12)]:
            print('  %-42s z0=%6.2f z1=%6.2f dem=%6.2f water=%s'%(x[1][:42],x[2],x[3],x[4],x[5]))
    b=[x for x in rows if x[0]=='building']
    diff=np.array([x[2]-x[4] for x in b]); print('building base-dem: mean %.2f med %.2f p5 %.2f p95 %.2f'%(diff.mean(),np.median(diff),*np.percentile(diff,[5,95])))
