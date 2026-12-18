import sys, json, numpy as np
sys.path.insert(0,'ArtSource/captures/cda-ground')
import fltb
from matplotlib.path import Path
man=json.load(open('Assets/StreamingAssets/landmarks/cda-astra/cda-astra.json'))
paths={}
for k in ('ground','dock','building'):
    paths[k]=[(Path(np.array(h['hull']).reshape(-1,2)),h) for h in man['hulls'] if h['kind']==k]
ms={m['name']:m for m in fltb.read('Assets/FoilLab/Data/Baked/terrain/terrain-high.bytes') if m['name'].startswith('landmarks') or True}
lm=fltb.read('Assets/FoilLab/Data/Baked/landmarks/landmarks-high.bytes')
for m in lm:
    if m['kind']!=0 or m['index'] is None or m['name'] not in('landmarks.shore','landmarks.structures'): continue
    P=m['attrs']['position']; M=m['matrix'].reshape(4,4).T  # column-major
    W=(np.c_[P,np.ones(len(P))]@M.T)[:,:3]
    idx=m['index'].reshape(-1,3); c=W[idx].mean(1)
    pts=c[:,[0,2]]
    res={}
    for k,pl in paths.items():
        ins=np.zeros(len(pts),bool)
        for p,h in pl: ins|=p.contains_points(pts,radius=-1.0)
        res[k]=ins
    anyin=res['ground']|res['dock']|res['building']
    print(m['name'],len(idx),'tris; in ground hull',res['ground'].sum(),'dock',res['dock'].sum(),'building',res['building'].sum(),'any',anyin.sum())
    # bbox of tris
    print('  extent x',pts[:,0].min(),pts[:,0].max(),'z',pts[:,1].min(),pts[:,1].max())
