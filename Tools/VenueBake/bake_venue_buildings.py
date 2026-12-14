"""Import real building footprints + heights for a venue's waterfront skyline (OSM via OpenFreeMap vector tiles, mvt.py).

  python -I Tools/VenueBake/bake_venue_buildings.py [venue ...]

Per venue, every z14 tile over its venues.json zones is read (layer `building`: render_height / render_min_height, hide_3d,
colour). Footprints are clipped to their tile (MVT repeats a building in every tile it touches; clipped pieces abut exactly),
holes dropped, and kept when the centroid lies in a zone. Filtering and fallbacks:
  - footprints under MIN_AREA m2 (sheds, kiosks) are dropped; hide_3d outlines are dropped (their building:part pieces are drawn)
  - OpenMapTiles writes 5 m when OSM has neither height nor building:levels; those get a fallback by zone kind and footprint
    area (cbd blocks rise, town houses stay 2-3 storeys, port sheds are long and low), with a deterministic jitter
  - anything within a venues.json `exclude` circle (hero landmarks built procedurally: USS Midway, Sky Tower, lighthouses...)
    is dropped so the landmark mesh never z-fights an extruded block
Output: Assets/FoilLab/Resources/Skylines/<id>.bytes (Resources, so the player always has it; a few hundred KB):
  "FLSK" u32 version 1, u32 count, then per building: u16 n, f32 height, f32 minHeight (real m), u8 r, g, b (sRGB, 0 = none),
  then n x (f32 x, f32 z) in the web frame at world scale (x 0.7), any winding. VenueSkyline.cs grounds and extrudes.
"""
import hashlib
import json
import math
import struct
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))   # -I drops the script dir
import mvt  # noqa: E402

HERE = Path(__file__).resolve().parent
OUT = HERE.parent.parent / "Assets" / "FoilLab" / "Resources" / "Skylines"
VENUES = {k: v for k, v in json.loads((HERE / "venues.json").read_text()).items() if not k.startswith("_")}
Z, R, S, MIN_AREA = 14, 6371000.0, 0.7, 30.0


def tile_xy(lat, lon):
    n = 2 ** Z
    return (lon + 180) / 360 * n, (1 - math.asinh(math.tan(math.radians(lat))) / math.pi) / 2 * n


def tile_latlon(x, y):
    n = 2 ** Z
    return math.degrees(math.atan(math.sinh(math.pi * (1 - 2 * y / n)))), x / n * 360 - 180


def to_web(a, lat, lon):
    north = math.radians(lat - a["lat"]) * R
    east = math.radians(lon - a["lon"]) * R * math.cos(math.radians(a["lat"]))
    B = math.radians(a["bearing"])
    return (east * math.sin(B) + north * math.cos(B)) * S, (east * math.sin(B + math.pi / 2) + north * math.cos(B + math.pi / 2)) * S


def clip(poly, ext):
    """Sutherland-Hodgman against the tile square [0, ext]."""
    def cut(pts, inside, inter):
        out = []
        for i, p in enumerate(pts):
            q = pts[i - 1]
            if inside(p):
                if not inside(q): out.append(inter(q, p))
                out.append(p)
            elif inside(q): out.append(inter(q, p))
        return out
    def ix(v): return lambda q, p: (v, q[1] + (p[1] - q[1]) * (v - q[0]) / (p[0] - q[0]))
    def iy(v): return lambda q, p: (q[0] + (p[0] - q[0]) * (v - q[1]) / (p[1] - q[1]), v)
    pts = poly[:-1] if poly[0] == poly[-1] else poly
    for inside, inter in ((lambda p: p[0] >= 0, ix(0)), (lambda p: p[0] <= ext, ix(ext)), (lambda p: p[1] >= 0, iy(0)), (lambda p: p[1] <= ext, iy(ext))):
        pts = cut(pts, inside, inter)
        if len(pts) < 3: return []
    return pts


def area_xz(pts):
    return 0.5 * sum(x0 * z1 - x1 * z0 for (x0, z0), (x1, z1) in zip(pts, pts[1:] + pts[:1]))


def fallback(kind, area_m2, seed):
    j = (int(hashlib.md5(seed.encode()).hexdigest()[:6], 16) / 0xFFFFFF)
    if kind == "cbd":
        return 12 + 10 * j if area_m2 < 400 else 18 + 14 * j if area_m2 < 1500 else 26 + 22 * j
    if kind == "port":
        return 8 + 6 * j if area_m2 > 800 else 5 + 3 * j
    return 6 + 4 * j if area_m2 < 250 else 8 + 5 * j if area_m2 < 1200 else 10 + 6 * j


def colour(c):
    if isinstance(c, str) and c.startswith("#") and len(c) == 7:
        return tuple(int(c[i:i + 2], 16) for i in (1, 3, 5))
    return (0, 0, 0)


def bake(vid):
    a = VENUES[vid]
    zones = a["zones"]
    excl = [(to_web(a, la, lo), r * S) for la, lo, r in a.get("exclude", []) + a.get("hero_exclude", [])]   # hero_exclude: Blender hero sets (blender_<id>_heroes.py)
    zw = []
    for s, w, n, e, kind in zones:
        tx0, ty1 = tile_xy(s, w); tx1, ty0 = tile_xy(n, e)
        zw.append((s, w, n, e, kind, range(int(tx0), int(tx1) + 1), range(int(ty0), int(ty1) + 1)))
    tiles = sorted({(x, y) for *_, xs, ys in zw for x in xs for y in ys})
    out, stats = [], dict(small=0, hidden=0, excluded=0, fallback=0, tagged=0)
    for tx, ty in tiles:
        L = mvt.layers(mvt.fetch(Z, tx, ty), {"building"})
        if "building" not in L: continue
        ext, feats = L["building"]
        for props, gtype, parts in feats:
            if gtype != 3: continue
            if props.get("hide_3d"): stats["hidden"] += 1; continue
            for ring in parts:
                if len(ring) < 4 or mvt.ring_area(ring) <= 0: continue   # exterior rings only
                pts = clip(ring, ext)
                if not pts: continue
                ll = [tile_latlon(tx + x / ext, ty + y / ext) for x, y in pts]
                clat = sum(p[0] for p in ll) / len(ll); clon = sum(p[1] for p in ll) / len(ll)
                kind = next((k for s, w, n, e, k, *_ in zw if s <= clat <= n and w <= clon <= e), None)
                if kind is None or kind == "skip": continue   # "skip": zones already baked elsewhere (appending a venue extension)
                web = [to_web(a, la, lo) for la, lo in ll]
                ar = area_xz(web)
                if ar < 0: web.reverse(); ar = -ar   # CCW seen from +y in the web frame: x right, z down the screen
                area_m2 = ar / (S * S)
                if area_m2 < MIN_AREA: stats["small"] += 1; continue
                cx = sum(p[0] for p in web) / len(web); cz = sum(p[1] for p in web) / len(web)
                if any(math.hypot(cx - ex, cz - ez) < er for (ex, ez), er in excl): stats["excluded"] += 1; continue
                h, mh = float(props.get("render_height", 5) or 5), float(props.get("render_min_height", 0) or 0)
                if h == 5 and mh == 0:
                    h = fallback(kind, area_m2, f"{vid}{props.get('id', '')}{cx:.1f}{cz:.1f}"); stats["fallback"] += 1
                else: stats["tagged"] += 1
                if h <= mh: continue
                out.append((web, min(h, 400.0), mh, colour(props.get("colour"))))
    OUT.mkdir(parents=True, exist_ok=True)
    b = bytearray(b"FLSK" + struct.pack("<II", 1, len(out)))
    for web, h, mh, (r, g, bl) in out:
        b += struct.pack("<HffBBB", len(web), h, mh, r, g, bl)
        b += np.asarray(web, "<f4").tobytes()
    (OUT / f"{vid}.bytes").write_bytes(bytes(b))
    hs = sorted(o[1] for o in out)
    print(f"  {len(tiles)} tiles, {len(out)} buildings ({stats}), tallest {hs[-5:] if hs else []} m, {len(b) // 1024} KB")


if __name__ == "__main__":
    for vid in sys.argv[1:] or VENUES:
        print(vid)
        bake(vid)
