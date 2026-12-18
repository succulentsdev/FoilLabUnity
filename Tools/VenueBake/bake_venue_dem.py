"""Bake a venue's DEM levels (near / mid / far) into the sim's heightmap PNGs, from public terrain tiles.

  python -I Tools/VenueBake/bake_venue_dem.py [venue ...] [--preview]

Same output format as the web repo's tools/bake_area_dem.py (which this follows; that repo is read-only for Unity work):
  Assets/FoilLab/Data/Baked/areas/<id>-near|mid|far.png.bytes, frame = venues.json origin / bearing,
  pixel (i, j) centre = (-half + (i+.5)*px, -half + (j+.5)*px) geo m, R*256+G = (h + 200) * 10 dm, B > 127 = water.
Shoreline: OSM water polygons (OpenFreeMap vector tiles, mvt.py: classes ocean / lake / river / dock), flood filled from the origin
so only water connected to the sailing area counts (inland ponds stay land). The DEM alone cannot place the shore: 3DEP reads the bay
surface and the low shore alike as 0 m, EU-DEM puts the Solent at +1.5 m. Land = DEM minus the local sea datum (median DEM over open
water), at least 0.3 m. Water depth = the DEM's bathymetry where it has any (< -2 m), else a shelf from the distance to shore
(-1 m at the edge to -16 m offshore), clamped to [-60, shallow]: shoals and channel edges register in HeightAt.

Alpine lakes (venues.json "lake": true, Garda): the DEM reads the lake surface at its real altitude (65 m), so the datum is the median DEM over the
near level's open water, applied to every level, instead of the clipped sea datum above; the bed falls to -60 m within about a kilometre of the
shore (the lake is 350 m deep) instead of the 16 m harbour shelf. "levels": {"mid": [px, demZoom, waterZoom, waterRes]} overrides a level's
pixel count and tile zooms for that venue only (Garda: mid 2048 px from z14 tiles, far 2048 px from z12 tiles); other venues bake byte-identically.
A "wide" entry in "levels" adds the render-only ring (+-22000 geo m, Garda: 2048 px = 21.5 m/px from z13 tiles, OSM water z12) between mid and far:
<id>-wide.png.bytes, same format / frame / lake datum. TerrainQueries and the sim never read it. `--only wide` bakes just that level (near is read for the datum).

Source: AWS Terrain Tiles (Mapzen terrarium, public, no key): USGS 3DEP in the US, SRTM / EU-DEM / LINZ elsewhere, bathymetry at sea.
Tiles are cached in Tools/VenueBake/cache/<z>/<x>/<y>.png (git-ignored). --preview writes Tools/VenueBake/preview/<id>-<level>.png.
"""
import io
import json
import sys
import urllib.request
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from PIL import ImageDraw

sys.path.insert(0, str(Path(__file__).resolve().parent))   # -I drops the script dir
import mvt  # noqa: E402

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
OUT = ROOT / "Assets" / "FoilLab" / "Data" / "Baked" / "areas"
CACHE = HERE / "cache"
R_EARTH = 6371000.0
URL = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{z}/{x}/{y}.png"
VENUES = {k: v for k, v in json.loads((HERE / "venues.json").read_text()).items() if not k.startswith("_")}
# name: (half geo m, pixels, zoom, shallowest water m) - as the web bake / TerrainQueries LEVELS
# "wide" (+-22 km, render-only ring between mid and far) is baked only for venues whose "levels" config names it (Garda); the sim never reads it
LEVELS = {"near": (1600, 1024, 15, -0.2), "mid": (8000, 1024, 13, -1.0), "wide": (22000, 2048, 13, -1.0), "far": (40000, 512, 10, -1.0)}
# vector-tile zoom and raster px per tile for the water mask of each level
WATER_Z = {"near": (14, 1024), "mid": (12, 1024), "wide": (12, 1024), "far": (9, 512)}
WATER_CLASSES = {"ocean", "lake", "river", "dock"}
# Per-venue despike patches [lat, lon, radius m] for a level: the z10 terrarium tile holds 0.4-1.9 km spikes over San Diego's Coronado Islands (real summits 190-225 m; one
# needle read 2.35 deg tall from the bay, 35 km south). Inside the circle any texel more than 60 m above the same point sampled two zooms finer takes the finer value.
DESPIKE = {"sandiego": {"far": [(32.405, -117.245, 6000.0)]}}


def geo_to_latlon(a, x, z):
    B = np.radians(a["bearing"])
    east = x * np.sin(B) + z * np.sin(B + np.pi / 2)
    north = x * np.cos(B) + z * np.cos(B + np.pi / 2)
    return a["lat"] + np.degrees(north / R_EARTH), a["lon"] + np.degrees(east / (R_EARTH * np.cos(np.radians(a["lat"]))))


def latlon_to_geo(a, lat, lon):
    north = np.radians(np.asarray(lat) - a["lat"]) * R_EARTH
    east = np.radians(np.asarray(lon) - a["lon"]) * R_EARTH * np.cos(np.radians(a["lat"]))
    B = np.radians(a["bearing"])
    return east * np.sin(B) + north * np.cos(B), east * np.sin(B + np.pi / 2) + north * np.cos(B + np.pi / 2)


def merc(lat, lon, z):
    n = 2 ** z * 256
    s = np.sin(np.radians(lat))
    return (lon + 180) / 360 * n, (0.5 - np.log((1 + s) / (1 - s)) / (4 * np.pi)) * n


def tile(z, x, y):
    p = CACHE / str(z) / str(x) / f"{y}.png"
    if not p.exists():
        p.parent.mkdir(parents=True, exist_ok=True)
        req = urllib.request.Request(URL.format(z=z, x=x, y=y), headers={"User-Agent": "foillab-venue-bake"})
        p.write_bytes(urllib.request.urlopen(req, timeout=60).read())
    a = np.asarray(Image.open(io.BytesIO(p.read_bytes())).convert("RGB")).astype(np.float64)
    return a[..., 0] * 256 + a[..., 1] + a[..., 2] / 256 - 32768


def sample(lat, lon, z):
    X, Y = merc(lat, lon, z)
    tx0, tx1 = int(np.floor(X.min() / 256)), int(np.floor(X.max() / 256))
    ty0, ty1 = int(np.floor(Y.min() / 256)), int(np.floor(Y.max() / 256))
    mos = np.zeros(((ty1 - ty0 + 1) * 256, (tx1 - tx0 + 1) * 256))
    for ty in range(ty0, ty1 + 1):
        for tx in range(tx0, tx1 + 1):
            mos[(ty - ty0) * 256:(ty - ty0 + 1) * 256, (tx - tx0) * 256:(tx - tx0 + 1) * 256] = tile(z, tx, ty)
    print(f"    z{z}: {(tx1 - tx0 + 1) * (ty1 - ty0 + 1)} tiles")
    return ndi.map_coordinates(mos, [Y - ty0 * 256 - 0.5, X - tx0 * 256 - 0.5], order=1, mode="nearest")


def water_mask(lat, lon, z, res):
    """Rasterize the OSM water polygons of the covering tiles at res px per tile, sample at the grid (nearest)."""
    X, Y = merc(lat, lon, z)
    X, Y = X / 256, Y / 256   # tile units
    tx0, tx1, ty0, ty1 = int(np.floor(X.min())), int(np.floor(X.max())), int(np.floor(Y.min())), int(np.floor(Y.max()))
    mos = np.zeros(((ty1 - ty0 + 1) * res, (tx1 - tx0 + 1) * res), np.uint8)
    for ty in range(ty0, ty1 + 1):
        for tx in range(tx0, tx1 + 1):
            img = Image.new("L", (res, res), 0); d = ImageDraw.Draw(img)
            L = mvt.layers(mvt.fetch(z, tx, ty), {"water"})
            if "water" in L:
                ext, feats = L["water"]; k = res / ext
                for props, gtype, parts in feats:
                    if gtype != 3 or props.get("class") not in WATER_CLASSES or props.get("intermittent") == 1: continue
                    for r in parts:
                        if len(r) < 3: continue
                        d.polygon([(x * k, y * k) for x, y in r], fill=1 if mvt.ring_area(r) > 0 else 0)
            mos[(ty - ty0) * res:(ty - ty0 + 1) * res, (tx - tx0) * res:(tx - tx0 + 1) * res] = np.asarray(img)
    print(f"    water z{z}: {(tx1 - tx0 + 1) * (ty1 - ty0 + 1)} tiles")
    iy = np.clip(((Y - ty0) * res).astype(int), 0, mos.shape[0] - 1); ix = np.clip(((X - tx0) * res).astype(int), 0, mos.shape[1] - 1)
    return mos[iy, ix] > 0


def bake(vid, preview, only=None):
    a = VENUES[vid]
    OUT.mkdir(parents=True, exist_ok=True)
    lake = bool(a.get("lake")); lake_datum = None
    for name, (half, n, z, shallow) in LEVELS.items():
        if name == "wide" and "wide" not in a.get("levels", {}): continue   # opt-in per venue: every other venue bakes byte-identically
        if only and name != only and not (lake and name == "near"): continue   # --only: the near level is still read for the lake datum
        wz, wres = WATER_Z[name]
        if name in a.get("levels", {}): n, z, wz, wres = a["levels"][name]
        px = 2 * half / n
        c = -half + (np.arange(n) + 0.5) * px
        gx, gz = np.meshgrid(c, c)  # rows run along +z
        lat, lon = geo_to_latlon(a, gx, gz)
        h = sample(lat, lon, z)
        for la0, lo0, rad in DESPIKE.get(vid, {}).get(name, []):
            dist = np.hypot((lat - la0) * (R_EARTH * np.pi / 180), (lon - lo0) * (R_EARTH * np.pi / 180) * np.cos(np.radians(la0)))
            sel = np.where(dist < rad)
            if sel[0].size:
                fine = sample(lat[sel], lon[sel], z + 2)
                print(f"    despike {name}: {int((h[sel] - fine > 60.0).sum())} texels")
                h[sel] = np.where(h[sel] - fine > 60.0, fine, h[sel])
        ci = n // 2
        osm = water_mask(lat, lon, wz, wres)
        lab, _ = ndi.label(osm)
        if not lab[ci, ci]: raise SystemExit(f"{vid} {name}: origin is not on OSM water")
        water = lab == lab[ci, ci]
        if name == "far":  # the open sea around the squares: every large water body touching the edge counts as well
            edge = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))) - {0}
            water |= np.isin(lab, [l for l in edge if (lab == l).sum() > 200])
        dw = ndi.distance_transform_edt(water) * px   # water: m to land
        if lake:   # alpine lake: the DEM's lake surface at altitude; the near level fixes the datum for all levels (no seams)
            if lake_datum is None: lake_datum = float(np.median(h[water & (dw > 60)]))
            datum = lake_datum
        else:
            open_w = water & (dw > 60) & (np.abs(h) < 5)   # the sea surface, not bathymetry
            datum = float(np.median(h[open_w])) if open_w.sum() > 100 else 0.0
            datum = float(np.clip(datum, -1.0, 3.0))
        h = h - datum
        shelf = -(1.0 + 59.0 * (1 - np.exp(-dw / 250.0))) if lake else -(1.0 + 15.0 * (1 - np.exp(-dw / 180.0)))
        depth = shelf if lake else np.where(h < -2.0, np.minimum(h, shelf * 0.5), shelf)
        hh = np.where(water, np.clip(depth, -60.0, shallow), np.maximum(h, 0.3))
        v = np.clip(np.round((hh + 200.0) * 10.0), 0, 65535).astype(np.int64)
        rgb = np.stack([v >> 8, v & 255, np.where(water, 255, 0)], -1).astype(np.uint8)
        if only and name != only: continue
        buf = io.BytesIO(); Image.fromarray(rgb, "RGB").save(buf, "PNG", optimize=True)
        (OUT / f"{vid}-{name}.png.bytes").write_bytes(buf.getvalue())
        print(f"  {name}: {n}px @ {px:.1f} m/px, water {water.mean() * 100:.1f}%, land max {hh.max():.0f} m, depth min {hh.min():.0f} m, datum {datum:+.2f} m")
        if preview:
            (HERE / "preview").mkdir(exist_ok=True)
            land = np.clip(hh / max(hh.max(), 1), 0, 1)
            img = np.stack([np.where(water, 20, 60 + 180 * land), np.where(water, 60 + 120 * np.clip(-hh / 30, 0, 1), 90 + 140 * land), np.where(water, 140, 40 + 100 * land)], -1)
            Image.fromarray(img.astype(np.uint8)).save(HERE / "preview" / f"{vid}-{name}.png")


if __name__ == "__main__":
    pv = "--preview" in sys.argv
    only = sys.argv[sys.argv.index("--only") + 1] if "--only" in sys.argv else None
    for vid in [x for x in sys.argv[1:] if not x.startswith("--") and x != only] or VENUES:
        print(vid)
        bake(vid, pv, only)
