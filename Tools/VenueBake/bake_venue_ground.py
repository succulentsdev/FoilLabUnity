"""Bake a venue's drawn ground from its DEM PNGs (run bake_venue_dem.py first).

  python -I Tools/VenueBake/bake_venue_ground.py [venue ...]

Writes, per venue:
  Data/Baked/terrain-ground-<id>.bytes    FLTG v1 (TerrainGroundView): terrain.near / mid / far grids, web frame, world m (x 0.7).
                                          Each coarser grid drops the cells the finer one covers (a 2-cell overlap, sunk 0.3 m,
                                          so there are no cracks). Water cells are the sea bed at the DEM depth.
  Data/Baked/terrain/terrain-high-<id>.bytes  FLTB v1 with no meshes: the web's createTerrain bake (trees, kelp, rocks) does not
                                          exist for these venues; TerrainView then only provides the queries. Props come from
                                          LakeShoreProps / VenueProps and the OSM skyline instead.
Vertex colours are linear (three's convention): sand at the waterline, coastal scrub, rock on steep faces, grey where the venue's
OSM building zones are (venues.json zones), sea bed from sand to dark silt with depth."""
import gzip
import io
import json
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

HERE = Path(__file__).resolve().parent
BAKED = HERE.parent.parent / "Assets" / "FoilLab" / "Data" / "Baked"
S = 0.7
VENUES = {k: v for k, v in json.loads((HERE / "venues.json").read_text()).items() if not k.startswith("_")}
# name: (geo half m, grid verts per side, FLTG flags: 1 cast, 2 receive)
GRIDS = [("terrain.near", 1600, 385, 3), ("terrain.mid", 8000, 383, 2), ("terrain.far", 40000, 323, 2)]
# per-venue land palette (linear): scrub, dry, rock
PALETTE = {
    "sandiego": ((0.09, 0.10, 0.05), (0.16, 0.14, 0.08), (0.16, 0.13, 0.09)),     # sage-green chaparral, sandstone bluffs
    "auckland": ((0.07, 0.11, 0.035), (0.10, 0.12, 0.045), (0.06, 0.055, 0.05)),  # green pasture, dark basalt
    "newport": ((0.07, 0.10, 0.04), (0.10, 0.11, 0.05), (0.11, 0.10, 0.09)),      # New England woods, granite
    "solent": ((0.08, 0.11, 0.04), (0.11, 0.12, 0.05), (0.15, 0.13, 0.09)),       # downs and chalk
    "kiel": ((0.08, 0.12, 0.04), (0.12, 0.13, 0.05), (0.12, 0.11, 0.08)),         # Holstein farmland, glacial till
}
SAND, URBAN, BED_SHALLOW, BED_DEEP = np.array((0.33, 0.27, 0.16)), np.array((0.14, 0.135, 0.125)), np.array((0.26, 0.22, 0.13)), np.array((0.04, 0.05, 0.035))
# per-venue overrides. San Diego Bay: the water is murky green-brown, so a clear-water look over a beach-sand bed reads as a second beach in front of
# the seawall (and the dark 0.14 urban grey takes a blue sky sheen at grazing angles, which reads as flooded ground): silt for the bed, mid concrete
# for the waterfront
URBAN_BY_VENUE = {"sandiego": np.array((0.27, 0.26, 0.235))}
BED_BY_VENUE = {"sandiego": (np.array((0.085, 0.085, 0.055)), BED_DEEP)}
BEACH_BY_VENUE = {"sandiego": 0.3}   # the bay front is seawall, lawn and quay, not beach: only a trace of sand at the water line


def decode(vid, level):
    a = np.asarray(Image.open(io.BytesIO((BAKED / "areas" / f"{vid}-{level}.png.bytes").read_bytes())).convert("RGB")).astype(np.float64)
    hh = (a[..., 0] * 256 + a[..., 1]) / 10 - 200
    water = a[..., 2] > 127
    return np.where(water, np.minimum(hh, 0), np.maximum(hh, 0)) * S, water   # TerrainQueries.Hgt (world m)


def latlon_to_geo(a, lat, lon):
    north = np.radians(np.asarray(lat) - a["lat"]) * 6371000.0
    east = np.radians(np.asarray(lon) - a["lon"]) * 6371000.0 * np.cos(np.radians(a["lat"]))
    B = np.radians(a["bearing"])
    return east * np.sin(B) + north * np.cos(B), east * np.sin(B + np.pi / 2) + north * np.cos(B + np.pi / 2)


_CENTRES = {}


def building_centres(vid):
    """Footprint centres (web world m) from the skyline bake, Resources/Skylines/<vid>.bytes (FLSK v1)."""
    if vid not in _CENTRES:
        f = HERE.parents[1] / "Assets" / "FoilLab" / "Resources" / "Skylines" / f"{vid}.bytes"
        xs, zs = [], []
        if f.exists():
            b = f.read_bytes(); assert b[:4] == b"FLSK"
            count = struct.unpack_from("<i", b, 8)[0]; o = 12
            for _ in range(count):
                k = struct.unpack_from("<H", b, o)[0]; o += 13
                pts = np.frombuffer(b, "<f4", 2 * k, o).reshape(k, 2); o += 8 * k
                xs.append(pts[:, 0].mean()); zs.append(pts[:, 1].mean())
        _CENTRES[vid] = (np.array(xs), np.array(zs))
    return _CENTRES[vid]


def grid(vid, name, half, n, inner):
    level = name.split(".")[1]
    hgt, water = decode(vid, level)
    res = hgt.shape[0]; px = 2 * half * S / res
    c = np.linspace(-half * S, half * S, n)
    X, Z = np.meshgrid(c, c)                                   # rows along +z
    fi = np.clip((X + half * S) / px - 0.5, 0, res - 1.001); fj = np.clip((Z + half * S) / px - 0.5, 0, res - 1.001)
    Y = ndi.map_coordinates(hgt, [fj, fi], order=1)
    W = ndi.map_coordinates(water.astype(float), [fj, fi], order=1) > 0.5
    step = c[1] - c[0]
    gy, gx = np.gradient(Y, step)
    nrm = np.stack([-gx, np.ones_like(Y), -gy], -1); nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
    slope = 1 - nrm[..., 1]
    a = VENUES[vid]; scrub, dry, rock = (np.array(p) for p in PALETTE[vid])
    rng = np.random.default_rng(len(vid) * 7919 + n)
    mott = ndi.gaussian_filter(rng.random(Y.shape), 2.0); mott = (mott - mott.mean()) / (mott.std() + 1e-6)
    land = scrub[None, None] + (dry - scrub)[None, None] * np.clip(0.5 + 0.35 * mott, 0, 1)[..., None]
    land = land + (rock - land) * np.clip((slope - 0.12) / 0.2, 0, 1)[..., None]
    urban = np.zeros(Y.shape)
    for s_, w_, n_, e_, *_ in a.get("zones", []):
        x0, z0 = latlon_to_geo(a, s_, w_); x1, z1 = latlon_to_geo(a, n_, e_)
        xa, xb, za, zb = sorted((x0 * S, x1 * S)) + sorted((z0 * S, z1 * S))
        urban = np.maximum(urban, ((X >= xa) & (X <= xb) & (Z >= za) & (Z <= zb)).astype(float))
    urban = ndi.gaussian_filter(urban, 1.0) * 0.5                    # zone boxes: a light wash; the building density below does the rest
    bx, bz = building_centres(vid)
    if len(bx):                                                       # built-up ground: grey where the OSM footprints are dense
        dens, _, _ = np.histogram2d(bz, bx, bins=n, range=[[-half * S - step / 2, half * S + step / 2]] * 2)
        dens = ndi.gaussian_filter(dens, max(1.0, 40.0 / step)) * (np.pi * max(1.0, 40.0 / step) ** 2)
        urban = np.maximum(urban, np.clip(dens / 3.0, 0, 1))
    land = land + (URBAN_BY_VENUE.get(vid, URBAN) - land) * urban[..., None] * 0.85
    shore = ndi.distance_transform_edt(~W) * step                     # world m to the nearest water
    beach = np.clip(1 - Y / 2.5, 0, 1) * np.clip(1 - shore / 30.0, 0, 1) * (1 - urban) * (slope < 0.25)
    land = land + (SAND - land) * (beach * BEACH_BY_VENUE.get(vid, 1.0))[..., None]
    t = np.clip(-Y / 12.0, 0, 1)[..., None]
    bs_, bd_ = BED_BY_VENUE.get(vid, (BED_SHALLOW, BED_DEEP))
    bed = bs_ + (bd_ - bs_) * t
    col = np.where(W[..., None], bed, land).astype(np.float32)
    if inner is not None:                                       # sink under the finer grid's skirt
        inside = (np.abs(X) < inner - 2 * step) & (np.abs(Z) < inner - 2 * step)
        Y = np.where(inside, Y - 0.3, Y)
    pos = np.stack([X, Y, Z], -1).reshape(-1, 3).astype(np.float32)
    idx = np.arange(n * n).reshape(n, n)
    i00, i10, i01, i11 = idx[:-1, :-1], idx[:-1, 1:], idx[1:, :-1], idx[1:, 1:]   # i10: +x, i01: +z
    keep = np.ones((n - 1, n - 1), bool)
    if inner is not None:
        cx = (X[:-1, :-1] + X[1:, 1:]) / 2; cz = (Z[:-1, :-1] + Z[1:, 1:]) / 2
        keep = ~((np.abs(cx) < inner - 2 * step) & (np.abs(cz) < inner - 2 * step))
    tri = np.stack([i00, i01, i10, i10, i01, i11], -1)[keep].reshape(-1).astype(np.uint32)   # CCW from +y in the web frame
    used = np.unique(tri); remap = np.full(n * n, -1, np.int64); remap[used] = np.arange(len(used))
    return pos[used], nrm.reshape(-1, 3)[used].astype(np.float32), col.reshape(-1, 3)[used], remap[tri].astype(np.uint32)


def bake(vid):
    out = io.BytesIO(); out.write(b"FLTG"); out.write(struct.pack("<II", 1, len(GRIDS)))
    prev = None
    for name, half, n, flags in GRIDS:
        pos, nrm, col, tri = grid(vid, name, half, n, prev)
        prev = half * S
        nb = name.encode()
        out.write(struct.pack("<H", len(nb))); out.write(nb); out.write(struct.pack("<BII", flags, len(pos), len(tri)))
        for arr in (pos, nrm, col): out.write(arr.astype("<f4").tobytes())
        out.write(np.zeros(len(pos), "<f4").tobytes())         # aDetail: none
        out.write(tri.astype("<u4").tobytes())
        print(f"  {name}: {len(pos)} verts, {len(tri) // 3} tris, y {pos[:, 1].min():.1f}..{pos[:, 1].max():.1f}")
    (BAKED / f"terrain-ground-{vid}.bytes").write_bytes(gzip.compress(out.getvalue(), 6, mtime=0))
    fltb = b"FLTB" + struct.pack("<I", 1) + struct.pack("<H", 4) + b"high" + struct.pack("<I", 0) + struct.pack("<H", 0)
    (BAKED / "terrain" / f"terrain-high-{vid}.bytes").write_bytes(gzip.compress(fltb, 9, mtime=0))


if __name__ == "__main__":
    for vid in sys.argv[1:] or VENUES:
        print(vid)
        bake(vid)
