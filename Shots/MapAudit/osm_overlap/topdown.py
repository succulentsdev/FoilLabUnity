from an2 import *
from PIL import Image, ImageDraw
import sys
def topdown(out, bounds, scale=2.0, heropath=None, keepover=None, after=False):
    f,cov,pos,tri = pickle.load(open("raw.pkl","rb"))
    hs = heroes2(heropath)
    if keepover:
        for h in hs:
            if h['name'] in keepover: h['kx'],h['ky']=keepover[h['name']]
    e0,e1,n0,n1 = bounds
    W=int((e1-e0)*scale); H=int((n1-n0)*scale)
    img = Image.new("RGB",(W,H),(30,40,55)); dr = ImageDraw.Draw(img)
    cen = pos[tri].mean(1)
    dropped = np.zeros(len(tri), bool)
    for h in hs: dropped |= inkeep(h, cen[:,0], cen[:,1])
    if after: dropped |= np.load('rule_dropcomp.npy')[np.load('comp.npy')]
    # hero mask
    hm = Image.new("L",(W,H),0); hd = ImageDraw.Draw(hm)
    def px(E,N): return (E-e0)*scale, (n1-N)*scale
    for h in hs:
        if h['name'] in ("San Diego-Coronado Bridge","NAS North Island East Wharf"): continue
        if not (e0-300<h['e0']<e1+300 and n0-300<h['n0']<n1+300): continue
        X,Y = px(h['E'],h['N'])
        for a,b,c in h['idx']:
            if h['Z'][[a,b,c]].max()<3: continue
            hd.polygon([(X[a],Y[a]),(X[b],Y[b]),(X[c],Y[c])],fill=255)
    # OSM tris in view
    inb = (cen[:,0]>e0)&(cen[:,0]<e1)&(cen[:,1]>n0)&(cen[:,1]<n1)&(pos[tri][:,:,2].max(1)>3)
    ids = np.nonzero(inb)[0]
    hmask = np.asarray(hm)>0
    # keep-out region mask (for flagging survivors that overlap a keepout box)
    for i in ids:
        a,b,c = tri[i]; X,Y = px(pos[[a,b,c],0],pos[[a,b,c],1])
        col = (90,90,90) if not dropped[i] else (30,40,55)
        dr.polygon(list(zip(X,Y)),fill=col)
    arr = np.asarray(img).copy()
    # survivors overlapping hero mask -> red
    red = Image.new("L",(W,H),0); rd = ImageDraw.Draw(red)
    for i in ids:
        if dropped[i]: continue
        a,b,c = tri[i]; X,Y = px(pos[[a,b,c],0],pos[[a,b,c],1])
        # test vertices/centroid in hero mask
        hit=False
        for j in range(4):
            x = X[j] if j<3 else X.mean(); y = Y[j] if j<3 else Y.mean()
            xi,yi=int(x),int(y)
            if 0<=xi<W and 0<=yi<H and hmask[yi,xi]: hit=True;break
        if hit: rd.polygon(list(zip(X,Y)),fill=255)
    arr[hmask] = (60,140,240)
    arr[np.asarray(red)>0] = (255,40,40)
    img = Image.fromarray(arr); dr = ImageDraw.Draw(img)
    # keepout outlines
    for h in hs:
        if not (e0-300<h['e0']<e1+300 and n0-300<h['n0']<n1+300): continue
        pts=[]
        for sa,sb in ((1,1),(1,-1),(-1,-1),(-1,1)):
            E = h['e0']+sa*h['kx']*h['f'][0]+sb*h['ky']*h['l'][0]; N = h['n0']+sa*h['kx']*h['f'][1]+sb*h['ky']*h['l'][1]
            pts.append(px(E,N))
        dr.line(pts+[pts[0]],fill=(255,220,0),width=1)
    img.save(out); print(out, img.size)
if __name__=="__main__":
    e0,n0 = ll2enu(32.7035,-117.180); e1,n1 = ll2enu(32.7225,-117.150)
    topdown("tb.png",(e0,e1,n0,n1),1.5)
    topdown("ta.png",(e0,e1,n0,n1),1.5,after=True)
    a=Image.open("tb.png"); b=Image.open("ta.png")
    W,H=a.size; o=Image.new("RGB",(W,H*2+30),(0,0,0)); o.paste(a,(0,0)); o.paste(b,(0,H+30))
    d=ImageDraw.Draw(o); d.text((10,5),"BEFORE: blue=hero, red=surviving OSM detail overlapping a hero, grey=OSM, yellow=keep-out box",fill=(255,255,255)); d.text((10,H+35),"AFTER (whole-building clip)",fill=(255,255,255))
    o.save("overlap_map.png"); print(o.size)
