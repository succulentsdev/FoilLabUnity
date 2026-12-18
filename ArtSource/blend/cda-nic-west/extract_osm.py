"""Run with system python: OSM (cache/cda-overpass.json) -> local E,N features in west.json (+ bbox)."""
import json, sys, math
from pathlib import Path
sys.path.insert(0, r"C:\Users\Grant\Desktop\CDABlenderProject\pipeline")
from geo import Geo, load_config
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE)); from common import web
cfg=load_config(Path(r"C:\Users\Grant\Desktop\CDABlenderProject\config.json")); geo=Geo(cfg)
d=json.load(open(HERE.parents[2]/"Tools/VenueBake/cache/cda-overpass.json"))
out=[]
for e in d['elements']:
    if e['type']!='way' or 'geometry' not in e: continue
    t=e.get('tags',{})
    pts=[geo.lonlat_to_local(p['lon'],p['lat']) for p in e['geometry']]
    wx,wz=zip(*[web(*p) for p in pts]); cx=sum(wx)/len(wx); cz=sum(wz)/len(wz)
    if not((-320<cx<760 and -700<cz<80) or (1650<cx<2450 and -60<cz<420)): continue
    out.append(dict(id=e['id'],tags=t,pts=[[round(x,2),round(y,2)] for x,y in pts],c=[round(cx,1),round(cz,1)]))
json.dump(out,open(HERE/"osm_west.json","w"))
import collections
print(len(out),collections.Counter(next((k for k in ('building','highway','waterway','natural','leisure','man_made','amenity','landuse','barrier') if k in o['tags']),'other') for o in out))
for o in out:
    t=o['tags']
    if any(k in t for k in ('man_made','leisure','natural','waterway','barrier')) : print(o['c'],{k:v for k,v in t.items() if k in('man_made','leisure','natural','waterway','name','barrier','surface')})
