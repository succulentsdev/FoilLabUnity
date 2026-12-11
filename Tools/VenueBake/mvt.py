"""OpenFreeMap vector tiles (OpenMapTiles schema, OSM data, public, no key) for the VenueBake tools: fetch + cache + a
minimal Mapbox Vector Tile decoder (no third-party packages). Tiles are cached in Tools/VenueBake/cache/mvt/<z>/<x>/<y>.pbf.

Layers used: water (class ocean / lake / river / dock ...) for the shoreline, building (render_height, render_min_height) for
the skylines. OpenMapTiles sets render_height = height tag, else building:levels x 3.66, else 5 m."""
import gzip
import json
import struct
import urllib.request
from pathlib import Path

CACHE = Path(__file__).resolve().parent / "cache" / "mvt"
TILEJSON = "https://tiles.openfreemap.org/planet"
_url = None


def _template():
    global _url
    if _url is None:
        meta = CACHE / "tilejson.json"
        if not meta.exists():
            CACHE.mkdir(parents=True, exist_ok=True)
            req = urllib.request.Request(TILEJSON, headers={"User-Agent": "foillab-venue-bake/1.0"})
            meta.write_bytes(urllib.request.urlopen(req, timeout=60).read())
        _url = json.loads(meta.read_text())["tiles"][0]   # pinned to the first fetched planet build, so re-bakes are stable
    return _url


def fetch(z, x, y):
    p = CACHE / str(z) / str(x) / f"{y}.pbf"
    if not p.exists():
        p.parent.mkdir(parents=True, exist_ok=True)
        req = urllib.request.Request(_template().format(z=z, x=x, y=y), headers={"User-Agent": "foillab-venue-bake/1.0"})
        for k in range(4):
            try:
                p.write_bytes(urllib.request.urlopen(req, timeout=60).read()); break
            except Exception:
                if k == 3: raise
    b = p.read_bytes()
    return gzip.decompress(b) if b[:2] == b"\x1f\x8b" else b


def _varint(b, i):
    r = s = 0
    while True:
        c = b[i]; i += 1; r |= (c & 0x7F) << s; s += 7
        if c < 0x80: return r, i


def _fields(b):
    i, n = 0, len(b)
    while i < n:
        key, i = _varint(b, i); f, t = key >> 3, key & 7
        if t == 0: v, i = _varint(b, i)
        elif t == 1: v = b[i:i + 8]; i += 8
        elif t == 2: l, i = _varint(b, i); v = b[i:i + l]; i += l
        elif t == 5: v = b[i:i + 4]; i += 4
        else: raise ValueError("wire type %d" % t)
        yield f, t, v


def _packed(b):
    out, i = [], 0
    while i < len(b):
        v, i = _varint(b, i); out.append(v)
    return out


def _value(b):
    for f, t, v in _fields(b):
        if f == 1: return v.decode("utf-8", "replace")
        if f == 2: return struct.unpack("<f", v)[0]
        if f == 3: return struct.unpack("<d", v)[0]
        if f in (4, 5): return v
        if f == 6: return (v >> 1) ^ -(v & 1)
        if f == 7: return bool(v)
    return None


def _geometry(cmds):
    """Decode a command stream into rings / lines (lists of (x, y) in tile units)."""
    parts, cur, x, y, i = [], None, 0, 0, 0
    while i < len(cmds):
        c = cmds[i]; i += 1; op, cnt = c & 7, c >> 3
        if op == 7:
            if cur: cur.append(cur[0])
            continue
        for _ in range(cnt):
            dx, dy = cmds[i], cmds[i + 1]; i += 2
            x += (dx >> 1) ^ -(dx & 1); y += (dy >> 1) ^ -(dy & 1)
            if op == 1: cur = [(x, y)]; parts.append(cur)
            else: cur.append((x, y))
    return parts


def layers(data, want):
    """{layer name: (extent, [(props, geom type, parts)])} for the layers in want."""
    out = {}
    for f, t, lb in _fields(data):
        if f != 3: continue
        name, feats, keys, vals, extent = None, [], [], [], 4096
        for g, _, v in _fields(lb):
            if g == 1: name = v.decode()
            elif g == 2: feats.append(v)
            elif g == 3: keys.append(v.decode())
            elif g == 4: vals.append(_value(v))
            elif g == 5: extent = v
        if name not in want: continue
        fl = []
        for fb in feats:
            tags, gtype, geom = [], 0, []
            for g, _, v in _fields(fb):
                if g == 2: tags = _packed(v)
                elif g == 3: gtype = v
                elif g == 4: geom = _packed(v)
            props = {keys[tags[k]]: vals[tags[k + 1]] for k in range(0, len(tags), 2)}
            fl.append((props, gtype, _geometry(geom)))
        out[name] = (extent, fl)
    return out


def ring_area(r):
    """Shoelace area in tile units (y down): > 0 = exterior ring (MVT v2), < 0 = hole."""
    return 0.5 * sum(x0 * y1 - x1 * y0 for (x0, y0), (x1, y1) in zip(r, r[1:]))
