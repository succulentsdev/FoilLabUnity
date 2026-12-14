"""Detailed waterfront buildings for a venue: OSM2World meshes (setbacks, stepped tops, windows) in place of the extruded boxes.

  python -I Tools/VenueBake/bake_venue_detail.py fetch <venue> <out.osm>       # OSM API /map in tiles (Overpass is not needed)
  java -jar OSM2World.jar convert -i <out.osm> --lod 3 -o <dir>/city.obj      # OSM2World (MIT, Java 17), textures under its textures/
  python -I Tools/VenueBake/bake_venue_detail.py bake <venue> <city.obj> <out.osm> <osm2world dir>

venues.json `<venue>.detail.bbox` [s, w, n, e] is the area. The bake keeps only triangles on an OSM building or building:part
footprint (no roads, fences, lamps, trees) and above the ground, outside the `exclude` hero-landmark circles. It grounds them on
the venue DEM, chunks them per CHUNK world m by building, and quantises them. Untagged walls and flat roofs (OSM2World's default
tan plaster and red tiles) take the box skyline's palette per building, so the city keeps its colour variety; materials with
OSM colour or material tags keep their own. The FLSK footprints (Skylines/<id>.bytes) that the detail covers are listed so
VenueSkyline drops their boxes; towers OSM2World could not build keep theirs.
Output, both under Assets/FoilLab/Resources/Skylines:
  <id>-detail.bytes  "FLDT" u32 1, u32 FLSK byte length, u32 n + n x u32 covered FLSK indices, u32 textures + per texture
                     (u16 + UTF-8 name under Detail/, "" = none; u8 overlay), u32 parts, per part: u16 texture, f32 ox oy oz,
                     u32 nv, nv x i16 x y z (1/64 m from the origin), nv x i8 nx ny nz pad, nv x f32 u v, nv x u8 r g b a
                     (linear albedo x 63.75, so 0..4: a tint over its texture), u32 ni, ni x u32. Web frame (x, y, z), CCW, world m.
  Detail/<texture>.png|jpg  textures at <= TEX px.
"""
import json
import math
import re
import struct
import sys
import time
import urllib.request
import xml.etree.ElementTree as ET
from pathlib import Path

import numpy as np
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import bake_venue_ground as bg  # noqa: E402

HERE = Path(__file__).resolve().parent
OUT = HERE.parent.parent / "Assets" / "FoilLab" / "Resources" / "Skylines"
S, R, CHUNK, Q, TEX, CELL = bg.S, 6371000.0, 700.0, 64.0, 512, 1.0
VENUES = bg.VENUES

# box-skyline palettes (VenueSkyline.cs LowRise / Concrete / Glass, linear)
LOW = {"sandiego": [(.52, .46, .36), (.45, .42, .38), (.58, .55, .50), (.40, .30, .22)]}
CONCRETE, GLASS, GLASS_LIGHT = (.34, .33, .31), (.11, .14, .18), (.20, .25, .30)
DEFAULT_KD = (0.5019608, 0.4509804, 0.27450982)   # OSM2World BUILDING_DEFAULT
SKIP = re.compile(r"^(ENTRANCE|GARAGE_DOOR|DOOR|TREE|GRASS|HEDGE|SCRUB|WATER|SAND|TENNIS|PITCH|HELIPAD|KERB|ROAD_MARKING|RED_ROAD|RAILWAY|RUNWAY)", re.I)
SKIP_TEX = re.compile(r"Door|tree|Grass|Water|helipad|pitch|tennis|road_|Railway|Kerb", re.I)


def lin(c): c = np.asarray(c, float); return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def fetch(vid, out):
    s, w, n, e = VENUES[vid]["detail"]["bbox"]
    nodes, ways, rels = {}, {}, {}
    ky, kx = max(3, math.ceil((n - s) / 0.007)), max(3, math.ceil((e - w) / 0.007))   # tiles of <= 0.007 deg: the /map call is capped at 50k nodes
    for i in range(ky):
        for j in range(kx):
            b = (w + (e - w) * j / kx, s + (n - s) * i / ky, w + (e - w) * (j + 1) / kx, s + (n - s) * (i + 1) / ky)
            url = "https://api.openstreetmap.org/api/0.6/map?bbox=" + ",".join(f"{x:.5f}" for x in b)
            req = urllib.request.Request(url, headers={"User-Agent": "foillab-venue-bake/1"})
            try: root = ET.fromstring(urllib.request.urlopen(req, timeout=180).read())
            except Exception as ex: print("tile", i, j, "FAILED", ex); time.sleep(5); continue
            for el in root:
                {"node": nodes, "way": ways, "relation": rels}.get(el.tag, {})[el.get("id")] = el
            print("tile", i, j, len(nodes), len(ways), len(rels)); time.sleep(1)
    for rid, r in list(rels.items()):   # building relations whose member ways run outside the bbox: the full relation
        t = {x.get("k"): x.get("v") for x in r.iter("tag")}
        if ("building" in t or "building:part" in t) and any(m.get("type") == "way" and m.get("ref") not in ways for m in r.iter("member")):
            url = f"https://api.openstreetmap.org/api/0.6/relation/{rid}/full"
            for el in ET.fromstring(urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "foillab-venue-bake/1"}), timeout=60).read()):
                {"node": nodes, "way": ways, "relation": rels}.get(el.tag, {})[el.get("id")] = el
            time.sleep(1)
    root = ET.Element("osm", version="0.6", generator="foillab")
    for d in (nodes, ways, rels):
        for el in d.values(): root.append(el)
    ET.ElementTree(root).write(out, encoding="utf-8", xml_declaration=True)
    print(out, len(nodes), "nodes", len(ways), "ways", len(rels), "relations")


def footprints(osm, a):
    """OSM building outlines and parts as web-frame polygons; parts first so outlines (drawn last) own the cells."""
    root = ET.parse(osm).getroot()
    nd = {n.get("id"): (float(n.get("lat")), float(n.get("lon"))) for n in root.iter("node")}
    ways = {w.get("id"): w for w in root.iter("way")}
    tags = lambda el: {x.get("k"): x.get("v") for x in el.iter("tag")}

    def ring(w):
        ll = [nd[r.get("ref")] for r in w.iter("nd") if r.get("ref") in nd]
        if len(ll) < 3: return None
        X, Z = bg.latlon_to_geo(a, np.array([p[0] for p in ll]), np.array([p[1] for p in ll]))
        return np.stack([X * S, Z * S], 1)

    parts, outlines = [], []
    for w in ways.values():
        t = tags(w)
        if "building:part" in t or "building" in t:
            r = ring(w)
            if r is not None: (outlines if "building" in t else parts).append(r)
    for rel in root.iter("relation"):
        t = tags(rel)
        if "building" in t or "building:part" in t:
            for m in rel.iter("member"):
                if m.get("type") == "way" and m.get("role", "outer") == "outer" and m.get("ref") in ways:
                    r = ring(ways[m.get("ref")])
                    if r is not None: (outlines if "building" in t else parts).append(r)
    return parts + outlines


def raster(polys, x0, z0, nx, nz):
    """Building id per CELL m cell (-1 none), via PIL polygon fill."""
    from PIL import Image, ImageDraw
    img = Image.new("I", (nx, nz), -1); d = ImageDraw.Draw(img)
    for i, p in enumerate(polys):
        d.polygon([((x - x0) / CELL, (z - z0) / CELL) for x, z in p], fill=i)
    return np.array(img, dtype=np.int32)


def read_obj(obj):
    src = Path(obj).read_text(encoding="utf-8", errors="replace").splitlines()
    lat0 = lon0 = None
    for l in src[:12]:
        m = re.search(r"origin \(0,0,0\): lat ([-\d.]+), lon ([-\d.]+)", l)
        if m: lat0, lon0 = float(m.group(1)), float(m.group(2))
    V, VT, VN, faces, cur = [], [], [], {}, None
    for l in src:
        if l.startswith("v "): V.append(l.split()[1:4])
        elif l.startswith("vt "): VT.append(l.split()[1:3])
        elif l.startswith("vn "): VN.append(l.split()[1:4])
        elif l.startswith("usemtl "): cur = l.split()[1]
        elif l.startswith("f "):
            idx = [tuple(int(t) - 1 if t else -1 for t in (c.split("/") + ["", ""])[:3]) for c in l.split()[1:]]
            for k in range(1, len(idx) - 1): faces.setdefault(cur, []).append((idx[0], idx[k], idx[k + 1]))
    mtl, cur = {}, None
    for l in Path(obj + ".mtl").read_text(encoding="utf-8", errors="replace").splitlines():
        p = l.split()
        if not p: continue
        if p[0] == "newmtl": cur = p[1]; mtl[cur] = {"Kd": (1.0, 1.0, 1.0), "tex": ""}
        elif p[0] == "Kd": mtl[cur]["Kd"] = tuple(map(float, p[1:4]))
        elif p[0] == "map_Kd":
            t = l.split(None, 1)[1].replace("-clamp on ", "").strip()
            mtl[cur]["tex"] = t if Path(t).is_absolute() else str(Path(obj).parent / t)
    f = lambda L, n: np.array(L, float) if L else np.zeros((1, n))
    return lat0, lon0, f(V, 3), f(VT, 2), f(VN, 3), faces, mtl


def quad_mates(f):
    """Index arrays (a, b) of disjoint triangle pairs that are the two halves of one quad: consecutive faces that share two
    positions and the normal (OSM2World emits (1,2,3)(3,4,1))."""
    if len(f) < 2: return np.zeros(0, int), np.zeros(0, int)
    p, n = f[:, :, 0], f[:, 0, 2]
    shared = (p[:-1, :, None] == p[1:, None, :]).sum((1, 2))
    ok = np.nonzero((shared == 2) & (n[:-1] == n[1:]))[0]
    a, last = [], -2
    for i in ok:
        if i >= last + 2: a.append(i); last = i
    a = np.array(a, int)
    return a, a + 1


def tex_name(path, o2w):
    p = Path(path)
    try: rel = p.relative_to(Path(o2w) / "textures")
    except ValueError: rel = Path(p.name)
    return re.sub(r"[^A-Za-z0-9_]+", "_", str(rel.with_suffix("")))


def bake(vid, obj, osm, o2w):
    from PIL import Image
    a = VENUES[vid]; det = a["detail"]
    lat0, lon0, V, VT, VN, faces, mtl = read_obj(obj)

    def to_web(x, z):   # OSM2World: x east, z south (m)
        lat = lat0 + np.degrees(-z / R); lon = lon0 + np.degrees(x / (R * math.cos(math.radians(lat0))))
        X, Z = bg.latlon_to_geo(a, lat, lon); return X * S, Z * S

    # ground: near DEM where inside, else mid; blurred so a building's walls share one base
    levels = []
    for name, half in (("near", 1600), ("mid", 8000)):
        h, w = bg.decode(vid, name); h = np.where(w, 0.0, h)
        levels.append((half * S, ndi.gaussian_filter(h, 50.0 / (2 * half * S / h.shape[0]))))

    def ground(X, Z):
        out = np.zeros_like(X)
        for hw, h in reversed(levels):
            res = h.shape[0]; px = 2 * hw / res
            fi = np.clip((X + hw) / px - 0.5, 0, res - 1.001); fj = np.clip((Z + hw) / px - 0.5, 0, res - 1.001)
            out = np.where((np.abs(X) < hw * 0.98) & (np.abs(Z) < hw * 0.98), ndi.map_coordinates(h, [fj, fi], order=1), out)
        return out

    WX, WZ = to_web(V[:, 0], V[:, 2]); WY = V[:, 1] * S + ground(WX, WZ) - 0.7
    x0e, z0e = to_web(np.array([0.0]), np.array([0.0])); xe, ze = to_web(np.array([1.0]), np.array([0.0])); xs, zs = to_web(np.array([0.0]), np.array([1.0]))
    J = np.array([[(xe - x0e)[0], 0, (xs - x0e)[0]], [0, S, 0], [(ze - z0e)[0], 0, (zs - z0e)[0]]])
    flip = np.linalg.det(J) < 0
    Nw = VN @ J.T; Nw /= np.maximum(np.linalg.norm(Nw, axis=1, keepdims=True), 1e-9)

    polys = footprints(osm, a)
    x0, z0 = WX.min() - 10, WZ.min() - 10; nx, nz = int((WX.max() + 10 - x0) / CELL) + 1, int((WZ.max() + 10 - z0) / CELL) + 1
    ids = raster(polys, x0, z0, nx, nz)
    dist, (ii, jj) = ndi.distance_transform_edt(ids < 0, return_indices=True)
    near = np.where(dist * CELL <= 2.5, ids[ii, jj], -1)   # 2.5 m: eaves, balconies and the window layer stay with their building
    cen = np.array([p.mean(0) for p in polys])
    excl = [(np.array(bg.latlon_to_geo(a, e[0], e[1])) * S, e[2] * S) for e in a.get("exclude", []) + a.get("hero_exclude", [])]
    dead = np.zeros(len(polys), bool)
    for c, r in excl: dead |= np.linalg.norm(cen - c, axis=1) < r

    # per material: triangles on a building, above the ground
    tris = []   # (mtl, faces (n,3,3), building id per tri)
    fixed = [0, 0]   # triangles kept only because their quad mate passed, triangles kept by the plain centroid test
    for name, fl in faces.items():
        if SKIP.match(name) or SKIP_TEX.search(mtl.get(name, {}).get("tex", "")): continue
        f = np.array(fl)
        cx = WX[f[:, :, 0]].mean(1); cz = WZ[f[:, :, 0]].mean(1)
        bid = near[np.clip(((cz - z0) / CELL).astype(int), 0, nz - 1), np.clip(((cx - x0) / CELL).astype(int), 0, nx - 1)]
        keep = (bid >= 0) & (V[f[:, :, 0], 1].max(1) > 0.25)
        keep[keep] &= ~dead[bid[keep]]
        # OSM2World writes every quad as two triangles; the centroid test above can pass one and fail its mate, leaving a lone
        # wedge. Both triangles of a quad take one decision (kept if either passes) and one building id (the passing one's).
        a, b = quad_mates(f)
        if len(a):
            pre = keep.copy()
            ka, kb = keep[a], keep[b]
            hit = bid >= 0; hit[hit] = dead[bid[hit]]   # tris on an excluded hero building: the pair goes with it
            both = (ka | kb) & ~(hit[a] | hit[b])
            bid[b] = np.where(ka, bid[a], bid[b]); bid[a] = np.where(ka, bid[a], bid[b])
            keep[a] = both; keep[b] = both
            fixed[0] += int((keep & ~pre).sum()); fixed[1] += int((pre & keep).sum())
        if keep.any(): tris.append((name, f[keep][:, ::-1] if flip else f[keep], bid[keep]))
    built = np.zeros(len(polys), bool); top = np.zeros(len(polys))
    for _, f, b in tris:
        built[b] = True; np.maximum.at(top, b, (WY[f[:, :, 0]].max(1) - ground(WX[f[:, 0, 0]], WZ[f[:, 0, 0]])) / S)

    print(f"quad mates: {fixed[0]} triangles rescued from lone-wedge orphans, {fixed[1]} kept as before")

    # building colour for the default materials: the box skyline's rule (height classes, venue low-rise palette)
    rng = np.random.default_rng(20251210); hsh = rng.integers(0, 1 << 30, len(polys))
    pal = np.array(LOW.get(vid, LOW["sandiego"]))
    col = pal[(hsh >> 3) % len(pal)]
    col = np.where(((top > 25) & (hsh % 4 != 0))[:, None], CONCRETE, col)
    col = np.where(((top > 25) & (hsh % 4 == 0)) [:, None] | (top > 60)[:, None], np.where((hsh % 2 == 0)[:, None], GLASS, GLASS_LIGHT), col)

    # textures: name, overlay, mean linear colour; untinted textured materials use Kd / 0.502 (OSM2World: 128 = texture as is)
    texs, tex_ix, tex_mean = [], {}, {}
    (OUT / "Detail").mkdir(parents=True, exist_ok=True)
    for old in (OUT / "Detail").glob("*"):
        if not old.name.endswith(".meta"): old.unlink()

    def tex(path, overlay):
        key = (tex_name(path, o2w) if path else "", overlay)
        if key not in tex_ix:
            tex_ix[key] = len(texs); texs.append(key)
            if path:
                im = Image.open(path); im = im.convert("RGBA" if im.mode in ("RGBA", "LA", "P") else "RGB")
                if im.mode == "RGBA" and im.getchannel("A").getextrema()[0] == 255: im = im.convert("RGB")
                if max(im.size) > TEX: im = im.resize((TEX, TEX * im.size[1] // im.size[0]) if im.size[0] >= im.size[1] else (TEX * im.size[0] // im.size[1], TEX), Image.LANCZOS)
                arr = np.asarray(im, float) / 255.0
                w8 = arr[..., 3:4] if arr.shape[2] == 4 else 1.0
                tex_mean[key[0]] = (lin(arr[..., :3]) * w8).sum((0, 1)) / np.maximum(np.sum(w8 * np.ones_like(arr[..., :1]), (0, 1)), 1)
                fn = OUT / "Detail" / (key[0] + (".png" if im.mode == "RGBA" else ".jpg"))
                im.save(fn, quality=88) if im.mode == "RGB" else im.save(fn)
        return tex_ix[key]

    parts = {}   # (chunk, tex) -> lists
    for name, f, b in tris:
        m = mtl.get(name, {"Kd": (1, 1, 1), "tex": ""}); overlay = name.endswith("_1")
        ti = tex(m["tex"], overlay); tn = texs[ti][0]
        kd = np.array(m["Kd"])
        default = name.startswith(("BUILDING_DEFAULT", "ROOF_DEFAULT")) or np.allclose(kd, DEFAULT_KD, atol=2e-3)
        if overlay: c = np.ones((len(b), 3))
        elif default:
            mean = tex_mean.get(tn, np.ones(3)); c = col[b] / np.maximum(mean, 0.05)
            if name.startswith("ROOF_DEFAULT"): c = c * 0.72
        else: c = np.tile(lin(kd) / (lin(0.5019608) if m["tex"] else 1.0), (len(b), 1))
        c = np.clip(c, 0, 4.0)
        ch = np.floor(cen[b] / CHUNK).astype(int)
        for key in {tuple(k) for k in ch}:
            sel = (ch[:, 0] == key[0]) & (ch[:, 1] == key[1])
            parts.setdefault((key, ti), []).append((f[sel], c[sel], overlay))

    out = bytearray(b"FLDT" + struct.pack("<I", 1))
    flsk = (OUT / f"{vid}.bytes").read_bytes(); out += struct.pack("<I", len(flsk))
    covered = covered_flsk(flsk, built, ids, x0, z0, nx, nz)
    out += struct.pack("<I", len(covered)) + np.array(covered, "<u4").tobytes()
    out += struct.pack("<I", len(texs))
    for tn, ov in texs: t = tn.encode(); out += struct.pack("<H", len(t)) + t + struct.pack("<B", int(ov))
    out += struct.pack("<I", len(parts)); ntri = nvert = 0
    for (key, ti), lst in sorted(parts.items()):
        f = np.concatenate([x[0] for x in lst]); c = np.concatenate([x[1] for x in lst]); ov = lst[0][2]
        cc = np.repeat(c, 3, 0)                                 # colour per corner
        flat = f.reshape(-1, 3)
        q8 = np.clip(np.round(cc * 63.75), 0, 255).astype(int)   # colour stored x 1/63.75: 0..4 linear
        key_ = np.concatenate([flat, q8], 1)
        uk, inv = np.unique(key_, axis=0, return_inverse=True)
        pos = np.stack([WX[uk[:, 0]], WY[uk[:, 0]], WZ[uk[:, 0]]], 1)
        nrm = Nw[np.maximum(uk[:, 2], 0)]
        if ov: pos = pos + nrm * 0.04                           # window layer just proud of its wall
        uv = VT[np.maximum(uk[:, 1], 0)]
        o = np.array([(key[0] + 0.5) * CHUNK, 0.0, (key[1] + 0.5) * CHUNK])
        qp = np.round((pos - o) * Q); assert np.abs(qp).max() < 32767, "chunk too large for i16"
        out += struct.pack("<H3fI", ti, *o, len(uk))
        out += qp.astype("<i2").tobytes()
        out += np.concatenate([np.round(nrm * 127).astype("<i1"), np.zeros((len(uk), 1), "<i1")], 1).tobytes()
        out += uv.astype("<f4").tobytes()
        out += np.concatenate([uk[:, 3:6], np.full((len(uk), 1), 255)], 1).astype("<u1").tobytes()
        out += struct.pack("<I", inv.size) + inv.astype("<u4").ravel().tobytes()
        ntri += len(f); nvert += len(uk)
    (OUT / f"{vid}-detail.bytes").write_bytes(out)
    print(f"{vid}: {built.sum()}/{len(polys)} OSM buildings built, {len(covered)} boxes covered, {len(texs)} textures, "
          f"{len(parts)} parts, {ntri} tris, {nvert} verts, {len(out) // 1024} KiB")


def covered_flsk(flsk, built, ids, x0, z0, nx, nz):
    """FLSK boxes whose footprint is at least half on built OSM2World buildings (sampled on a 3 x 3 grid inside it)."""
    r = memoryview(flsk); n = struct.unpack_from("<I", r, 8)[0]; o = 12; cov = []
    okc = np.zeros(ids.shape, bool); m = ids >= 0; okc[m] = built[ids[m]]
    for i in range(n):
        k = struct.unpack_from("<H", r, o)[0]; o += 2 + 4 + 4 + 3
        p = np.frombuffer(flsk, "<f4", 2 * k, o).reshape(k, 2); o += 8 * k
        c = p.mean(0); pts = [c] + [c + (v - c) * t for v in p for t in (0.4, 0.75)]
        hit = tot = 0
        for x, z in pts:
            ci, cj = int((x - x0) / CELL), int((z - z0) / CELL)
            if 0 <= ci < nx and 0 <= cj < nz: tot += 1; hit += okc[cj, ci]
        if tot >= len(pts) * 0.8 and hit >= tot * 0.5: cov.append(i)
    return cov


if __name__ == "__main__":
    cmd = sys.argv[1]
    if cmd == "fetch": fetch(sys.argv[2], sys.argv[3])
    elif cmd == "bake": bake(*sys.argv[2:6])
    else: sys.exit(__doc__)
