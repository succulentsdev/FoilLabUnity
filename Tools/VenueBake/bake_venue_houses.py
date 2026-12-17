"""Pick the single-family house footprints of a residential district from the OSM extract, for the instanced house props.

  python -I Tools/VenueBake/bake_venue_houses.py [venue] [path/to/extract.osm]      (default: sandiego, ArtSource/OSM2World/bay.osm; sandiego.osm stops at lon -117.228, short of Point Loma)

Only the `houses` regions in HOUSE_REGIONS (Point Loma, Coronado) are read. A footprint is a house when it lies in a region and
  - building = house / detached / semidetached_house / bungalow / residential, or
  - building = yes with no other use tag (amenity, shop, office, tourism, man_made, military, ...) and at least NEIGHBOURS house-tagged
    buildings within NEIGHBOUR_R m (OSM often leaves a whole street at building=yes; landuse=residential is too sparse to rely on),
and it is a plausible dwelling: 55-420 m2, 2-3 storeys at most (building:levels / height tags), not on a building:part, >= 4 corners,
and its minimum-area bounding rectangle fills >= 0.72 of itself and measures 4.5-28 m (so L-shaped and curved outlines stay with the OSM mesh).
Output: Assets/FoilLab/Resources/Skylines/<id>-houses.bytes
  "FLHO" u32 version 1, u32 count, then per house: f32 cx, f32 cz (web frame, world m), f32 yaw (rad, the long side, +x toward +z), f32 length, f32 width (real m),
  u8 source (0 tagged house, 1 inferred from a house-tagged neighbourhood), u16 n, then n x (f32 x, f32 z) (web frame, world m).
The runtime (VenueHouses.cs) draws a library house on each and drops the OSM box / OSM2World triangles it replaces.
"""
import json
import math
import struct
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

HERE = Path(__file__).resolve().parent
OUT = HERE.parent.parent / "Assets" / "FoilLab" / "Resources" / "Skylines"
VENUES = {k: v for k, v in json.loads((HERE / "venues.json").read_text()).items() if not k.startswith("_")}
R, S = 6371000.0, 0.7
HOUSE_TAGS = {"house", "detached", "semidetached_house", "bungalow", "residential"}
OTHER_USE = ("amenity", "shop", "office", "tourism", "man_made", "military", "craft", "industrial", "leisure", "healthcare", "historic", "power")
MIN_AREA, MAX_AREA, MIN_FILL = 55.0, 420.0, 0.72
MAX_LEN, MIN_WID = 28.0, 4.5   # m: a 40 m sliver is a row of garages or a fence line, not a house
NEIGHBOURS, NEIGHBOUR_R = 3, 60.0
# [name, south, west, north, east]: residential parts of each venue's map
HOUSE_REGIONS = {"sandiego": [["Point Loma", 32.668, -117.255, 32.7525, -117.2205], ["Coronado", 32.664, -117.195, 32.703, -117.158]]}
# [lat, lon, radius m]: hero landmarks (sandiego_heroes/coronado_bayshore.py Marriott + Ferry Landing) already stand here; no houses inside
KEEP_OUT = {"sandiego": [[32.6953, -117.1658, 150.0], [32.6985, -117.1714, 125.0]]}


def to_web(a, lat, lon):
    north = math.radians(lat - a["lat"]) * R
    east = math.radians(lon - a["lon"]) * R * math.cos(math.radians(a["lat"]))
    B = math.radians(a["bearing"])
    return (east * math.sin(B) + north * math.cos(B)) * S, (east * math.sin(B + math.pi / 2) + north * math.cos(B + math.pi / 2)) * S


def area_xz(p):
    return 0.5 * sum(x0 * z1 - x1 * z0 for (x0, z0), (x1, z1) in zip(p, p[1:] + p[:1]))


def min_rect(p):
    """(yaw, length, width, area) of the minimum-area bounding rectangle (rotating calipers on the polygon's own edge directions)."""
    best = None
    for (x0, z0), (x1, z1) in zip(p, p[1:] + p[:1]):
        a = math.atan2(z1 - z0, x1 - x0)
        c, s = math.cos(-a), math.sin(-a)
        us = [x * c - z * s for x, z in p]; vs = [x * s + z * c for x, z in p]
        l, w = max(us) - min(us), max(vs) - min(vs)
        if best is None or l * w < best[3]:
            best = (a, l, w, l * w)
    a, l, w, ar = best
    if w > l: a, l, w = a + math.pi / 2, w, l
    return a % math.pi, l, w, ar


def main():
    vid = sys.argv[1] if len(sys.argv) > 1 else "sandiego"
    osm = Path(sys.argv[2]) if len(sys.argv) > 2 else HERE.parent.parent.parent / "ArtSource" / "OSM2World" / "bay.osm"
    a = VENUES[vid]; regions = HOUSE_REGIONS[vid]
    nodes = {}; ways = []
    for ev, el in ET.iterparse(str(osm), events=("end",)):
        if el.tag == "node":
            nodes[el.get("id")] = (float(el.get("lat")), float(el.get("lon"))); el.clear()
        elif el.tag == "way":
            tags = {t.get("k"): t.get("v") for t in el.findall("tag")}
            if "building" in tags or "building:part" in tags:
                ways.append(([n.get("ref") for n in el.findall("nd")], tags))
            el.clear()
    cand = []   # (web pts, tags, region)
    for refs, tags in ways:
        if "building" not in tags or len(refs) < 5 or refs[0] != refs[-1]: continue
        ll = [nodes.get(r) for r in refs[:-1]]
        if any(p is None for p in ll): continue
        clat, clon = sum(p[0] for p in ll) / len(ll), sum(p[1] for p in ll) / len(ll)
        if any(math.hypot(math.radians(clat - k[0]) * R, math.radians(clon - k[1]) * R * math.cos(math.radians(clat))) < k[2] for k in KEEP_OUT.get(vid, ())): continue
        reg = next((r[0] for r in regions if r[1] <= clat <= r[3] and r[2] <= clon <= r[4]), None)
        if reg is None: continue
        pts = [to_web(a, la, lo) for la, lo in ll]
        ar = area_xz(pts)
        if ar > 0: pts.reverse()
        cand.append((pts, tags, reg))
    # neighbourhood evidence: house-tagged footprints per 60 m cell
    cell = NEIGHBOUR_R * S
    grid = {}
    def cen(p): return sum(x for x, _ in p) / len(p), sum(z for _, z in p) / len(p)
    for pts, tags, _ in cand:
        if tags["building"] in HOUSE_TAGS:
            cx, cz = cen(pts); grid.setdefault((int(cx // cell), int(cz // cell)), []).append((cx, cz))
    def neighbours(cx, cz):
        n = 0
        for i in (-1, 0, 1):
            for j in (-1, 0, 1):
                for x, z in grid.get((int(cx // cell) + i, int(cz // cell) + j), ()):
                    if (x - cx) ** 2 + (z - cz) ** 2 <= cell * cell: n += 1
        return n - 1
    out = []; stats = {}
    for pts, tags, reg in cand:
        b = tags["building"]; tagged = b in HOUSE_TAGS
        if not tagged and (b != "yes" or any(k in tags for k in OTHER_USE)): continue
        try:
            lev = float(str(tags.get("building:levels", "1")).split(";")[0]); h = float(str(tags.get("height", "0")).replace("m", "").split(";")[0])
        except ValueError:
            continue
        if lev > 3 or h > 11: continue
        area = abs(area_xz(pts)) / (S * S)
        if not MIN_AREA <= area <= MAX_AREA: continue
        yaw, l, w, rect = min_rect(pts)
        if abs(area_xz(pts)) / rect < MIN_FILL or l / S > MAX_LEN or w / S < MIN_WID: continue
        cx, cz = cen(pts)
        if not tagged and neighbours(cx, cz) < NEIGHBOURS: continue
        out.append((cx, cz, yaw, l / S, w / S, 0 if tagged else 1, pts)); stats[reg] = stats.get(reg, 0) + 1
    data = bytearray(b"FLHO" + struct.pack("<II", 1, len(out)))
    for cx, cz, yaw, l, w, src, pts in out:
        data += struct.pack("<fffffBH", cx, cz, yaw, l, w, src, len(pts))
        for x, z in pts: data += struct.pack("<ff", x, z)
    OUT.mkdir(parents=True, exist_ok=True)
    (OUT / f"{vid}-houses.bytes").write_bytes(bytes(data))
    print(f"{vid}: {len(out)} houses {stats}, {sum(1 for o in out if o[5] == 0)} tagged, {len(data)} bytes")


if __name__ == "__main__":
    main()
