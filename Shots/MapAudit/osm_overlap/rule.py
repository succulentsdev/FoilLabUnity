from an2 import *
f,cov,pos,tri = pickle.load(open("raw.pkl","rb"))
ci = np.load("comp.npy"); hs = heroes2()
P3 = pos[tri]; cen = P3.mean(1)
dropped = np.zeros(len(tri), bool)
for h in hs: dropped |= inkeep(h, cen[:,0], cen[:,1])
nc=ci.max()+1; ntri=np.bincount(ci); nd=np.bincount(ci,dropped)
a=P3[:,1]-P3[:,0]; b=P3[:,2]-P3[:,0]
up=np.abs(a[:,0]*b[:,1]-a[:,1]*b[:,0])/2
nrm=np.cross(a,b); hz=np.abs(nrm[:,2])/np.maximum(np.linalg.norm(nrm,axis=1),1e-9)>0.7
roofA=np.bincount(ci,up*hz); roofD=np.bincount(ci,up*hz*dropped)
def rule(tf,af):
    return (nd>0)&((nd/ntri>=tf)|(roofD>=af*np.maximum(roofA,1e-6)))
for tf,af in ((0.25,0.2),(0.15,0.2),(0.12,0.2),(0.10,0.15)):
    r=rule(tf,af)
    newt=r[ci]&~dropped
    print(tf,af,"comps",r.sum(),"extra tris",newt.sum(),"extra tall comps(>25m rel)",(r&(nd<ntri)).sum())
r=rule(0.12,0.2)
zmax=np.full(nc,-1e9); np.maximum.at(zmax,ci,P3[:,:,2].max(1))
np.save("rule_dropcomp.npy", r)
