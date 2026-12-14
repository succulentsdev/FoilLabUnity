"""Roads, rail and park / woodland polygons for a venue (OSM via OpenFreeMap vector tiles, mvt.py).

  python -I Tools/VenueBake/bake_venue_roads.py <venue> [s w n e]     # bbox defaults to the venue's zones' union

Layers `transportation` (bridges / tunnels dropped: the heroes and bridges are built separately; footpaths dropped) and `landcover`
(grass park / lawn and wood polygons of at least MIN_PARK m2). Output Assets/FoilLab/Resources/Skylines/<id>-roads.bytes:
  "FLRD" u32 1, u32 nRoads, u32 nParks; per road u8 class (0 minor, 1 secondary/tertiary, 2 primary, 3 trunk/motorway, 4 rail), u16 n,
  n x (f32 x, f32 z); per park u8 kind (0 lawn, 1 wood), u16 n, n x (f32 x, f32 z). Web frame at world scale (x 0.7), like Skylines/<id>.bytes.
"""
import json
import math
import struct
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import mvt  # noqa: E402
from bake_venue_buildings import Z, tile_xy, tile_latlon, to_web, VENUES, OUT, S  # noqa: E402

MIN_PARK = 1500.0
CLASS = {"motorway": 3, "trunk": 3, "primary": 2, "secondary": 1, "tertiary": 1, "minor": 0, "service": 0, "residential": 0, "rail": 4, "transit": 4}


def bake(vid, bbox=None):
    a = VENUES[vid]
    if bbox is None:
        zs = a["zones"]; bbox = (min(z[0] for z in zs), min(z[1] for z in zs), max(z[2] for z in zs), max(z[3] for z in zs))
    s, w, n, e = bbox
    tx0, ty1 = tile_xy(s, w); tx1, ty0 = tile_xy(n, e)
    roads, parks, seen = [], [], set()
    for tx in range(int(tx0), int(tx1) + 1):
        for ty in range(int(ty0), int(ty1) + 1):
            L = mvt.layers(mvt.fetch(Z, tx, ty), {"transportation", "landcover"})
            if "transportation" in L:
                ext, feats = L["transportation"]
                for props, gtype, parts in feats:
                    if gtype != 2 or props.get("brunnel") in ("bridge", "tunnel"): continue
                    cls = CLASS.get(props.get("class"))
                    if cls is None: continue
                    for line in parts:
                        if len(line) < 2: continue
                        web = [to_web(a, *tile_latlon(tx + x / ext, ty + y / ext)) for x, y in line]
                        key = (round(web[0][0] * 2), round(web[0][1] * 2), round(web[-1][0] * 2), round(web[-1][1] * 2), cls)
                        if key in seen: continue
                        seen.add(key); roads.append((cls, web))
            if "landcover" in L:
                ext, feats = L["landcover"]
                for props, gtype, parts in feats:
                    c, sc = props.get("class"), props.get("subclass")
                    kind = 1 if c == "wood" else 0 if c == "grass" and sc in ("park", "grass", "village_green", "recreation_ground", "meadow") else None
                    if gtype != 3 or kind is None: continue
                    for ring in parts:
                        if len(ring) < 4 or mvt.ring_area(ring) <= 0: continue
                        web = [to_web(a, *tile_latlon(tx + x / ext, ty + y / ext)) for x, y in ring[:-1]]
                        ar = abs(0.5 * sum(x0 * z1 - x1 * z0 for (x0, z0), (x1, z1) in zip(web, web[1:] + web[:1]))) / (S * S)
                        if ar < MIN_PARK or len(web) > 65000: continue
                        key = (round(sum(p[0] for p in web) / len(web)), round(sum(p[1] for p in web) / len(web)), kind)
                        if key in seen: continue
                        seen.add(key); parks.append((kind, web))
    b = bytearray(b"FLRD" + struct.pack("<III", 1, len(roads), len(parks)))
    for cls, pts in roads:
        b += struct.pack("<BH", cls, len(pts)); b += struct.pack("<%df" % (2 * len(pts)), *[v for p in pts for v in p])
    for kind, pts in parks:
        b += struct.pack("<BH", kind, len(pts)); b += struct.pack("<%df" % (2 * len(pts)), *[v for p in pts for v in p])
    OUT.mkdir(parents=True, exist_ok=True)
    (OUT / f"{vid}-roads.bytes").write_bytes(bytes(b))
    print(f"{vid}: {len(roads)} roads, {len(parks)} parks/woods, {len(b) // 1024} KB")


if __name__ == "__main__":
    bake(sys.argv[1], tuple(float(v) for v in sys.argv[2:6]) if len(sys.argv) >= 6 else None)
