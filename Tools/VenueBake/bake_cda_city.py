"""Lake Coeur d'Alene waterfront from OpenStreetMap (Overpass) + the CDA lidar building heights, for CdaCity.cs / CdaProps.cs.

  python -I Tools/VenueBake/bake_cda_city.py            # uses Tools/VenueBake/cache/cda-overpass.json, fetching it if missing
  python -I Tools/VenueBake/bake_cda_city.py --refetch  # fetch Overpass again

Sources (CREDITS.md): footprints, piers, beaches, woods, islets, golf features: (c) OpenStreetMap contributors, ODbL.
Heights: OSM height, else the lidar eave / ridge of cda-lidar-buildings.json (Grant's Blender export_sim_buildings.py, the same
file the web's landmarks.js reads) when one of its rectangles has its centre inside the footprint, else building:levels, else a
fallback by building type. The lidar file's x / z are already web-frame world metres (WORLD_SCALE 0.7), so they match to_web.

Frame: GeoFrame.For("cda") = origin 47.67251, -116.80418, bearing 100; web x along the bearing, z a quarter turn clockwise,
times 0.7 (world m). Keep in sync with Runtime/Landmarks/GeoFrame.cs.

Output: Assets/StreamingAssets/baked/landmarks/cda-city.bytes (FoilLabBakedStream "landmarks/cda-city.bytes"), little endian:
  "FLCC" u32 version 1
  u32 nb, per building: u16 n, f32 eave (real m), f32 ridge (real m, = eave for flat), f32 minHeight (real m), u8 cat, u8 roof, u8 hero, n x (f32 x, f32 z)
  u32 np, per pier:     u16 n, f32 width (real m), u8 kind, u8 closed, n x (f32 x, f32 z)
  u32 na, per area:     u16 n, u8 kind, n x (f32 x, f32 z)
  u32 nq, per point:    u8 kind, f32 x, f32 z
cat: 0 house, 1 downtown commercial, 2 campus / civic, 3 condo / hotel tower, 4 resort, 5 utility (garage, shed, warehouse)
roof: 0 flat, 1 gable, 2 hip.  hero: 0, 1 = Coeur d'Alene Resort Tower.
pier kind: 0 fixed dock (line), 1 floating dock (line), 2 deck area (closed outline of the deck itself), 3 boardwalk area.
area kind: 0 beach, 1 wood, 2 islet, 3 golf green, 4 golf bunker, 5 bare rock, 6 park lawn.   point kind: 0 golf pin, 1 slipway.
"""
import json
import math
import struct
import sys
import urllib.parse
import urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
CACHE = HERE / "cache" / "cda-overpass.json"
LIDAR = HERE / "cda-lidar-buildings.json"
OUT = ROOT / "Assets" / "StreamingAssets" / "baked" / "landmarks" / "cda-city.bytes"
LAT0, LON0, BEARING, R, S = 47.67251, -116.80418, 100.0, 6371000.0, 0.7
BBOX_BUILD = (47.650, -116.830, 47.695, -116.735)
BBOX_SHORE = (47.640, -116.830, 47.695, -116.700)
MIN_AREA = 12.0   # real m2: sheds and kiosks under this are dropped

QUERY = """[out:json][timeout:120];
(
  way["building"]({b});
  relation["building"]({b});
  way["man_made"~"pier|breakwater|groyne"]({s});
  way["leisure"~"marina|slipway|golf_course|park"]({s});
  way["golf"]({s});
  node["golf"]({s});
  way["natural"~"beach|bare_rock|wood|scrub"]({s});
  relation["natural"~"beach|wood"]({s});
  way["landuse"~"forest"]({s});
  way["place"~"island|islet"](47.55,-116.90,47.70,-116.70);
  relation["place"~"island|islet"](47.55,-116.90,47.70,-116.70);
  node["leisure"~"marina|slipway"]({s});
);
out body geom;"""


def fetch():
    q = QUERY.replace("{b}", ",".join(map(str, BBOX_BUILD))).replace("{s}", ",".join(map(str, BBOX_SHORE)))
    data = urllib.parse.urlencode({"data": q}).encode()
    req = urllib.request.Request("https://overpass-api.de/api/interpreter", data=data, headers={"User-Agent": "foillab-venue-bake/1.0"})
    raw = urllib.request.urlopen(req, timeout=200).read()
    if b'"elements"' not in raw[:400]: raise SystemExit("Overpass returned no JSON: " + raw[:300].decode("utf8", "replace"))
    CACHE.parent.mkdir(parents=True, exist_ok=True)
    CACHE.write_bytes(raw)


def to_web(lat, lon):
    b = math.radians(BEARING)
    e = math.radians(lon - LON0) * R * math.cos(math.radians(LAT0)); n = math.radians(lat - LAT0) * R
    return ((e * math.sin(b) + n * math.cos(b)) * S, (e * math.cos(b) - n * math.sin(b)) * S)


def area(p):
    return 0.5 * sum(x0 * z1 - x1 * z0 for (x0, z0), (x1, z1) in zip(p, p[1:] + p[:1]))


def inside(pt, poly):
    x, z = pt; c = False
    for (x0, z0), (x1, z1) in zip(poly, poly[1:] + poly[:1]):
        if (z0 > z) != (z1 > z) and x < x0 + (z - z0) * (x1 - x0) / (z1 - z0): c = not c
    return c


def num(v, default=None):
    try: return float(str(v).split(";")[0].replace("m", "").strip())
    except (TypeError, ValueError): return default


def rings(e):
    """Exterior rings of a way or multipolygon relation as lists of (lat, lon)."""
    if e["type"] == "way" and "geometry" in e:
        return [[(p["lat"], p["lon"]) for p in e["geometry"]]]
    out = []
    for m in e.get("members", []):
        if m.get("role") == "outer" and "geometry" in m:
            out.append([(p["lat"], p["lon"]) for p in m["geometry"]])
    return join(out)


def join(segs):
    """Join open outer member ways end to end into closed rings."""
    segs = [s for s in segs if len(s) > 1]; done = []
    while segs:
        r = segs.pop(0)
        changed = True
        while r[0] != r[-1] and changed:
            changed = False
            for i, s in enumerate(segs):
                if s[0] == r[-1]: r = r + s[1:]
                elif s[-1] == r[-1]: r = r + s[::-1][1:]
                elif s[-1] == r[0]: r = s + r[1:]
                elif s[0] == r[0]: r = s[::-1] + r[1:]
                else: continue
                segs.pop(i); changed = True; break
        if r[0] == r[-1] and len(r) >= 4: done.append(r)
    return done


HOUSE = {"house", "detached", "residential", "semidetached_house", "bungalow", "cabin", "terrace", "duplex", "houseboat"}
UTIL = {"garage", "garages", "shed", "carport", "warehouse", "industrial", "storage_tank", "parking", "roof", "service", "hut", "boathouse"}
CIVIC = {"college", "school", "university", "church", "civic", "public", "government", "museum", "temple", "sports_hall", "dormitory", "library", "hospital"}


DOWNTOWN = (47.6712, -116.7900, 47.6800, -116.7700)   # Sherman Ave / Front Ave grid, McEuen
CAMPUS = (47.6740, -116.8030, 47.6800, -116.7930)     # North Idaho College


def within(ll, box): return box[0] <= ll[0] <= box[2] and box[1] <= ll[1] <= box[3]


def classify(t, eave, ll, am2):
    b = t.get("building", "yes")
    if within(ll, CAMPUS) and b in ("yes", "college", "school", "university", "dormitory", "commercial", "sports_hall") and am2 > 120: return 2
    if t.get("name", "").startswith("Coeur d'Alene Resort"): return 4
    if b in UTIL: return 5
    if b in HOUSE: return 0
    if eave >= 24 and b in ("apartments", "hotel", "yes", "commercial", "office", "residential"): return 3
    if b in CIVIC or t.get("amenity") in ("college", "school", "university"): return 2
    if b == "apartments": return 1 if eave > 9 or within(ll, DOWNTOWN) else 0
    if b in ("commercial", "retail", "office", "hotel", "supermarket", "bank"): return 1
    if within(ll, DOWNTOWN): return 1 if am2 > 90 else 0
    return 1 if am2 > 450 or eave > 9 else 0   # untagged building=yes in the neighbourhoods: houses


def fallback_eave(t, area_m2, ll):
    b = t.get("building", "yes")
    if b == "yes" and within(ll, DOWNTOWN) and area_m2 > 150: return 7.5 if area_m2 < 700 else 10.5   # 2-3 storey brick blocks
    if b == "yes" and area_m2 < 400 and not within(ll, CAMPUS): return 3.0 if area_m2 < 110 else 5.6
    if b in UTIL: return 2.8 if area_m2 < 80 else 4.5
    if b in HOUSE: return 3.0 if area_m2 < 110 else 5.6
    if b == "apartments": return 9.0
    if b in CIVIC: return 9.5
    return 4.2 if area_m2 < 250 else 7.0


def main():
    if "--refetch" in sys.argv or not CACHE.exists(): fetch()
    E = json.loads(CACHE.read_text(encoding="utf8"))["elements"]
    lidar = [b for reg in json.loads(LIDAR.read_text())["regions"].values() for b in reg]
    buildings, piers, areas, points = [], [], [], []
    st = dict(osm_h=0, lidar=0, levels=0, fallback=0, small=0)
    for e in E:
        t = e.get("tags", {})
        if "building" in t and t.get("building") not in ("no", "construction", "ruins") and t.get("location") != "underground":
            for ring in rings(e):
                p = [to_web(la, lo) for la, lo in ring[:-1]]
                if len(p) < 3: continue
                ll = (sum(q[0] for q in ring[:-1]) / (len(ring) - 1), sum(q[1] for q in ring[:-1]) / (len(ring) - 1))
                a = area(p)
                if a > 0: p.reverse()                      # web (x, z) signed area < 0, as VenueSkyline extrudes it
                am2 = abs(a) / (S * S)
                if am2 < MIN_AREA: st["small"] += 1; continue
                mh = num(t.get("min_height"), 0.0) or 0.0
                h = num(t.get("height")); lv = num(t.get("building:levels")); shape = t.get("roof:shape", "")
                hits = [b for b in lidar if inside((b["x"], b["z"]), p)]
                if h is not None:
                    eave = ridge = h; st["osm_h"] += 1
                    if shape in ("gabled", "hipped") and lv: eave = min(h, lv * 3.2 + 0.6)
                elif hits:
                    hb = max(hits, key=lambda b: b["ridge"]); eave, ridge = hb["eave"], max(hb["ridge"], hb["eave"]); st["lidar"] += 1
                    if not shape: shape = {"gable": "gabled", "hip": "hipped"}.get(hb.get("roof"), "")
                elif lv:
                    eave = lv * 3.2 + 0.6; ridge = eave; st["levels"] += 1
                else:
                    eave = fallback_eave(t, am2, ll); ridge = eave; st["fallback"] += 1
                cat = classify(t, eave, ll, am2)
                roof = 1 if shape in ("gabled", "gambrel", "saltbox") else 2 if shape in ("hipped", "pyramidal", "half-hipped") else 0
                if not shape and cat in (0, 5) and am2 < 600: roof = 1        # North Idaho houses: pitched shingle roofs
                if roof and ridge <= eave + 0.3:
                    w = min(math.sqrt(am2), 14.0); ridge = eave + max(1.6, 0.32 * w)
                hero = 1 if t.get("name") == "Coeur d'Alene Resort Tower" else 0
                buildings.append((p, eave, ridge, mh, cat, roof, hero))
        elif t.get("man_made") in ("pier", "breakwater", "groyne") and "geometry" in e:
            g = [(q["lat"], q["lon"]) for q in e["geometry"]]
            closed = len(g) > 3 and g[0] == g[-1]
            p = [to_web(la, lo) for la, lo in (g[:-1] if closed else g)]
            w = num(t.get("width"), None)
            float_ = t.get("floating") == "yes"
            kind = 1 if float_ else 0
            if closed:
                per = sum(math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in zip(p, p[1:] + p[:1])) / S
                mean_w = 2 * abs(area(p)) / (S * S) / max(per, 1)      # a thin closed way is the deck outline itself
                kind = 3 if "Boardwalk" in t.get("name", "") else 2
                if mean_w > 14: kind = 0 if not float_ else 1; closed = True   # a broad outline: walk its perimeter
                w = w or (3.6 if kind == 3 else 2.4)
            piers.append((p, w or (2.0 if t.get("man_made") != "pier" else 2.4), kind, 1 if closed else 0))
        else:
            k = None
            if t.get("natural") == "beach": k = 0
            elif t.get("natural") == "wood" or t.get("landuse") == "forest": k = 1
            elif t.get("place") in ("island", "islet") or t.get("natural") == "island": k = 2
            elif t.get("golf") == "green": k = 3
            elif t.get("golf") == "bunker": k = 4
            elif t.get("natural") == "bare_rock": k = 5
            elif t.get("leisure") == "park": k = 6
            if k is not None:
                for ring in rings(e):
                    p = [to_web(la, lo) for la, lo in ring[:-1]]
                    if len(p) >= 3: areas.append((p, k))
            if e["type"] == "node":
                if t.get("golf") == "pin": points.append((0,) + to_web(e["lat"], e["lon"]))
                elif t.get("leisure") == "slipway": points.append((1,) + to_web(e["lat"], e["lon"]))
    b = bytearray(b"FLCC" + struct.pack("<I", 1))
    b += struct.pack("<I", len(buildings))
    for p, eave, ridge, mh, cat, roof, hero in buildings:
        b += struct.pack("<HfffBBB", len(p), eave, ridge, mh, cat, roof, hero) + b"".join(struct.pack("<ff", x, z) for x, z in p)
    b += struct.pack("<I", len(piers))
    for p, w, kind, closed in piers:
        b += struct.pack("<HfBB", len(p), w, kind, closed) + b"".join(struct.pack("<ff", x, z) for x, z in p)
    b += struct.pack("<I", len(areas))
    for p, k in areas:
        b += struct.pack("<HB", len(p), k) + b"".join(struct.pack("<ff", x, z) for x, z in p)
    b += struct.pack("<I", len(points))
    for k, x, z in points: b += struct.pack("<Bff", k, x, z)
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_bytes(bytes(b))
    cats = [0] * 6
    for bd in buildings: cats[bd[4]] += 1
    print(f"{len(buildings)} buildings {st}, by cat {cats}; tallest {sorted(round(bd[1]) for bd in buildings)[-8:]} m")
    print(f"{len(piers)} piers (kinds {[sum(1 for x in piers if x[2] == k) for k in range(4)]}), {len(areas)} areas "
          f"(kinds {[sum(1 for x in areas if x[1] == k) for k in range(7)]}), {len(points)} points; {len(b) // 1024} KB -> {OUT.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
