"""Buildings-only OSM extract for a large area (OSM API /map in small tiles), for OSM2World + bake_venue_detail.py.

  python -I Tools/VenueBake/fetch_region_osm.py <out.osm> <s> <w> <n> <e> [min_area_m2] [cache.osm]

Keeps ways / relations tagged building or building:part (and their nodes) whose footprint is at least min_area_m2 (default 0).
cache.osm: an earlier extract; tiles it fully covers are not fetched again (its elements are merged in). Failed tiles are retried 3 times.
"""
import math
import sys
import time
import urllib.request
import xml.etree.ElementTree as ET

STEP = 0.007


def tags(el): return {t.get("k"): t.get("v") for t in el.iter("tag")}


def is_b(t): return "building" in t or "building:part" in t


def main(out, s, w, n, e, min_area=0.0, cache=None, cbox=None):
    nodes, ways, rels = {}, {}, {}
    def add(root):
        for el in root: {"node": nodes, "way": ways, "relation": rels}.get(el.tag, {})[el.get("id")] = el
    cb = None
    if cache:
        root = ET.parse(cache).getroot(); add(root)
        cb = tuple(float(v) for v in cbox.split(","))   # s,w,n,e the cache was fetched over (its nodes spill outside it)
        cb = (cb[0], cb[1], cb[2], cb[3]); print("cache covers", cb, len(ways), "ways")
    ky, kx = math.ceil((n - s) / STEP), math.ceil((e - w) / STEP)
    for i in range(ky):
        for j in range(kx):
            b = (w + (e - w) * j / kx, s + (n - s) * i / ky, w + (e - w) * (j + 1) / kx, s + (n - s) * (i + 1) / ky)
            if cb and cb[0] <= b[1] and cb[2] >= b[3] and cb[1] <= b[0] and cb[3] >= b[2]: continue
            url = "https://api.openstreetmap.org/api/0.6/map?bbox=" + ",".join(f"{x:.5f}" for x in b)
            for attempt in range(3):
                try:
                    add(ET.fromstring(urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "foillab-venue-bake/1"}), timeout=180).read())); break
                except Exception as ex:
                    print("tile", i, j, "retry", attempt, ex, flush=True); time.sleep(8 * (attempt + 1))
            print("tile", i, j, "of", ky, kx, len(ways), flush=True); time.sleep(1)
    # relations whose member ways are missing: fetch whole relation
    for rid, r in list(rels.items()):
        if is_b(tags(r)) and any(m.get("type") == "way" and m.get("ref") not in ways for m in r.iter("member")):
            try:
                add(ET.fromstring(urllib.request.urlopen(urllib.request.Request(f"https://api.openstreetmap.org/api/0.6/relation/{rid}/full", headers={"User-Agent": "foillab-venue-bake/1"}), timeout=60).read())); time.sleep(1)
            except Exception as ex: print("relation", rid, ex)
    def area(w_):
        pts = [(float(nodes[nd.get("ref")].get("lon")), float(nodes[nd.get("ref")].get("lat"))) for nd in w_.iter("nd") if nd.get("ref") in nodes]
        if len(pts) < 3: return 0.0
        la0 = pts[0][1]; k = 111320.0
        return abs(0.5 * sum((x0 - x1) * math.cos(math.radians(la0)) * k * (y0 + y1) * k * 0 + (x0 * math.cos(math.radians(la0)) * k) * (y1 * k) - (x1 * math.cos(math.radians(la0)) * k) * (y0 * k) for (x0, y0), (x1, y1) in zip(pts, pts[1:] + pts[:1])))
    keepw, keeprel = {}, {}
    for rid, r in rels.items():
        if is_b(tags(r)):
            keeprel[rid] = r
            for m in r.iter("member"):
                if m.get("type") == "way" and m.get("ref") in ways: keepw[m.get("ref")] = ways[m.get("ref")]
    for wid, w_ in ways.items():
        if wid not in keepw and is_b(tags(w_)) and area(w_) >= min_area: keepw[wid] = w_
    keepn = {nd.get("ref") for w_ in keepw.values() for nd in w_.iter("nd")}
    root = ET.Element("osm", version="0.6", generator="foillab")
    for nid in keepn:
        if nid in nodes: root.append(nodes[nid])
    for el in list(keepw.values()) + list(keeprel.values()): root.append(el)
    ET.ElementTree(root).write(out, encoding="utf-8", xml_declaration=True)
    print(out, len(keepn), "nodes", len(keepw), "ways", len(keeprel), "relations (of", len(ways), "ways fetched)")


if __name__ == "__main__":
    a = sys.argv
    main(a[1], *(float(x) for x in a[2:6]), float(a[6]) if len(a) > 6 else 0.0, a[7] if len(a) > 7 else None, a[8] if len(a) > 8 else None)
