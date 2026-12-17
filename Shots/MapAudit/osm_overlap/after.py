from an2 import *
from PIL import Image, ImageDraw
import sys
f,cov,pos,tri = pickle.load(open("raw.pkl","rb")); hs=heroes2()
ci=np.load("comp.npy"); rule=np.load("rule_dropcomp.npy")
P3=pos[tri]; cen=P3.mean(1)
def state(after):
    dropped=np.zeros(len(tri),bool)
    for h in hs: dropped|=inkeep(h,cen[:,0],cen[:,1])
    if after: dropped|=rule[ci]
    return dropped
def leaks(dropped):
    out={}
    for h in hs:
        if h['name'] in ("San Diego-Coronado Bridge","NAS North Island East Wharf"): continue
        e0,n0=h['e0'],h['n0']; R=min(max(h['kx'],h['ky'])*1.5+40,450); N=int(2*R)
        mk=Image.new("L",(N,N),0); dr=ImageDraw.Draw(mk)
        X=h['E']-(e0-R); Y=R+n0-h['N']
        for a,b,c in h['idx']:
            if h['Z'][[a,b,c]].max()<3: continue
            dr.polygon([(X[a],Y[a]),(X[b],Y[b]),(X[c],Y[c])],fill=255)
        m=np.asarray(mk)>0; mm=m.copy(); mm[1:]|=m[:-1]; mm[:-1]|=m[1:]; mm[:,1:]|=m[:,:-1]; mm[:,:-1]|=m[:,1:]
        ids=np.nonzero((np.abs(cen[:,0]-e0)<R)&(np.abs(cen[:,1]-n0)<R)&~dropped&(P3[:,:,2].max(1)>3))[0]
        hit=np.zeros(len(ids),bool)
        for j in range(4):
            pt=P3[ids][:,j] if j<3 else cen[ids]
            ix=(pt[:,0]-(e0-R)).astype(int); iy=(R+n0-pt[:,1]).astype(int)
            ok=(ix>=0)&(ix<N)&(iy>=0)&(iy<N); hh=np.zeros(len(ids),bool); hh[ok]=mm[iy[ok],ix[ok]]; hit|=hh
        # footprint area of hit (roof area of hit tris)
        t=P3[ids[hit]]; A=np.abs((t[:,1,0]-t[:,0,0])*(t[:,2,1]-t[:,0,1])-(t[:,2,0]-t[:,0,0])*(t[:,1,1]-t[:,0,1]))/2
        if hit.sum(): out[h['name']]=(int(hit.sum()), float(A.sum()), float(t[:,:,2].max()))
    return out
b=leaks(state(False)); a=leaks(state(True))
print("tris dropped before/after", state(False).sum(), state(True).sum())
print("%-40s %s | %s"%("hero","before tris/m2/zmax","after"))
for k in sorted(set(b)|set(a)): print("%-40s %-24s | %s"%(k, b.get(k,"-"), a.get(k,"-")))
print("sum before", sum(v[0] for v in b.values()), "after", sum(v[0] for v in a.values()))
pickle.dump((b,a),open("leaks_ba.pkl","wb"))
