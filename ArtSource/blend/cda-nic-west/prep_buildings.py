"""system python: osm_west.json + buildings_v.npy + terrain_west.npz -> buildings_west.json (footprint, ground z, lidar roof z)."""
import json, numpy as np
from pathlib import Path
from matplotlib.path import Path as MP
H=Path(__file__).parent
osm=json.load(open(H/"osm_west.json")); V=np.load(H/"data/buildings_v.npy"); T=np.load(H/"data/terrain_west.npz")
Hg=T['H']; E0=float(T['E0']); N0=float(T['N0']); st=float(T['step'])
def ground(e,n):
    i=int(round((e-E0)/st)); j=int(round((n-N0)/st)); i=min(max(i,0),Hg.shape[1]-1); j=min(max(j,0),Hg.shape[0]-1); return float(Hg[j,i])
out=[]
for o in osm:
    if 'building' not in o['tags']: continue
    p=np.array(o['pts']); 
    if np.allclose(p[0],p[-1]): p=p[:-1]
    if len(p)<3: continue
    mp=MP(p); bb=(p.min(0),p.max(0))
    m=(V[:,0]>=bb[0][0]-1)&(V[:,0]<=bb[1][0]+1)&(V[:,1]>=bb[0][1]-1)&(V[:,1]<=bb[1][1]+1)
    cand=V[m]
    ins=cand[mp.contains_points(cand[:,:2],radius=1.0)] if len(cand) else cand
    gs=[ground(*q) for q in p]+[ground(*p.mean(0))]
    g0=min(gs); g1=float(np.mean(gs))
    roof=float(ins[:,2].max()) if len(ins) else None
    area=0.5*abs(sum(p[i,0]*p[(i+1)%len(p),1]-p[(i+1)%len(p),0]*p[i,1] for i in range(len(p))))
    out.append(dict(id=o['id'],tags=o['tags'],pts=p.round(2).tolist(),g0=round(g0,2),g1=round(g1,2),roof=None if roof is None else round(roof,2),area=round(area,1),c=o['c']))
json.dump(out,open(H/"buildings_west.json","w"))
print(len(out)); 
import statistics
hs=[b['roof']-b['g1'] for b in out if b['roof']]
print("with roof",len(hs),"median h",statistics.median(hs),"max",max(hs))
for b in out:
    if b['tags'].get('name'): print(b['tags']['name'],b['area'],b['g1'],b['roof'])
