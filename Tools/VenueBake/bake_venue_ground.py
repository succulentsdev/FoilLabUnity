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
OSM building zones are (venues.json zones), sea bed from sand to dark silt with depth. COASTAL venues (San Diego) use coastal_land
instead: Southern California sandstone / chaparral / golden grass by slope, aspect and height, plus OSM land cover (sand, lawns, built and
military ground) from the OpenFreeMap tiles; their mid ring casts shadows (CAST_MID).
ALPINE venues (Lake Garda) use alpine_land: pre-Alpine altitude / slope zoning (olive belt, dark broadleaf forest darker in gullies, pale limestone on
faces steeper than ~35-40 deg, alpine meadow and bare rock above ~1500-1700 m a.s.l.; DEM heights are relative to the 65 m lake surface), with denser
grids (GRIDS_BY_VENUE: mid 769, wide 1025 over +-22 km, far 1025 verts per side; the wide and far grids are about 0.9 M vertices each, written with 32-bit
indices, which TerrainGroundView reads; it adds one mesh per FLTG entry, whatever its name)."""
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
sys.path.insert(0, str(HERE))   # -I drops the script dir (bake_venue_dem / mvt for the coastal land cover)
BAKED = HERE.parent.parent / "Assets" / "FoilLab" / "Data" / "Baked"
S = 0.7
VENUES = {k: v for k, v in json.loads((HERE / "venues.json").read_text()).items() if not k.startswith("_")}
# name: (geo half m, grid verts per side, FLTG flags: 1 cast, 2 receive)
GRIDS = [("terrain.near", 1600, 385, 3), ("terrain.mid", 8000, 383, 2), ("terrain.far", 40000, 323, 2)]
# garda: terrain.wide (+-22000 geo m, 43 m spacing, from garda-wide.png.bytes) is the render-only ring between mid and far; each ring drops the cells the next finer one covers
GRIDS_BY_VENUE = {"garda": [("terrain.near", 1600, 385, 3), ("terrain.mid", 8000, 769, 2), ("terrain.wide", 22000, 1025, 2), ("terrain.far", 40000, 1025, 2)]}
# per-venue land palette (linear): scrub, dry, rock
PALETTE = {
    "sandiego": ((0.09, 0.10, 0.05), (0.16, 0.14, 0.08), (0.16, 0.13, 0.09)),     # sage-green chaparral, sandstone bluffs
    "auckland": ((0.07, 0.11, 0.035), (0.10, 0.12, 0.045), (0.06, 0.055, 0.05)),  # green pasture, dark basalt
    "newport": ((0.07, 0.10, 0.04), (0.10, 0.11, 0.05), (0.11, 0.10, 0.09)),      # New England woods, granite
    "solent": ((0.08, 0.11, 0.04), (0.11, 0.12, 0.05), (0.15, 0.13, 0.09)),       # downs and chalk
    "kiel": ((0.08, 0.12, 0.04), (0.12, 0.13, 0.05), (0.12, 0.11, 0.08)),         # Holstein farmland, glacial till
    "garda": ((0.10, 0.11, 0.045), (0.17, 0.16, 0.08), (0.36, 0.33, 0.26)),       # unused (alpine_land); olive belt, dry grass, limestone
}
SAND, URBAN, BED_SHALLOW, BED_DEEP = np.array((0.33, 0.27, 0.16)), np.array((0.21, 0.20, 0.185)), np.array((0.26, 0.22, 0.13)), np.array((0.04, 0.05, 0.035))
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


# ---- Southern California coast (San Diego) ---------------------------------------------------------------------------------------------
# Land colours from slope, aspect, height and OSM land cover (OpenFreeMap tiles, mvt.py) instead of the generic palette, which crushed the
# relief into 0.05-0.16 linear browns. Linear values of the reference sRGB swatches (mid-tones, so midday sun never blows them out).
def _lin(hexs):
    c = np.array([int(hexs[i:i + 2], 16) / 255.0 for i in (1, 3, 5)])
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


ALPINE = {"garda"}
LAKE_A_S_L = 65.0   # lake surface altitude, m: DEM heights are relative to it
GARDA = {   # linear (sRGB swatches of photographs of the west shore, Monte Baldo and the Tremosine plateau)
    "olive": (_lin("#4C5136"), _lin("#5C5F42")),        # olive groves, terraces, maquis on the low belt (grey-green, not game green)
    "forest_dark": _lin("#20291D"), "forest_light": _lin("#3A4529"),   # holm oak / hop-hornbeam / beech: dark in gullies, lighter on convex spurs
    "limestone": (_lin("#857F73"), _lin("#9A9385")),    # pale grey-cream Maiolica / Scaglia faces (Limone, Tremosine, Baldo's west flank)
    "bare_rock": _lin("#7F7C75"),                       # crest rock above the tree line
    "meadow": _lin("#7C8052"),                          # alpine pasture, pale yellow-green
    "urban": _lin("#8A8070"), "pebble": _lin("#9A9486"),   # cream / ochre town ground; pale pebble shore
    "bed_shallow": _lin("#8F8A78"), "bed_deep": np.array((0.004, 0.008, 0.009)),
}
COASTAL = {"sandiego"}
CAST_MID = {"sandiego"}   # the mid ring casts too: Point Loma and the inland hills lie in it (SkyWeatherController's San Diego shadow range)
SOCAL = {
    "sandstone": (_lin("#9E8B74"), _lin("#B5A189")),     # Point Loma's bluffs
    "granite": _lin("#8C8476"),                           # Otay / San Miguel outcrops, above the coastal terraces
    "chaparral": (_lin("#4E593F"), _lin("#5D6649")),      # coastal sage scrub and chaparral, greener on north-facing slopes
    "grass": _lin("#9B8E6C"),                             # dry golden-tan grass, on the sunny side
    "sand": _lin("#C9BC9F"),                              # Coronado, Silver Strand, Cabrillo coves
    "asphalt": _lin("#5C5D5E"), "concrete": _lin("#8E8B86"),
    "park": _lin("#5F6C42"),                              # irrigated lawn: Embarcadero Marina Park, Ruocco, Tidelands, the cemetery
    "trees": _lin("#3E4831"),
    "suburb": _lin("#6B6A5F"),                            # roofs, streets and street trees on the mesas
}
# OSM tile zoom and raster px per tile for each level's land cover
LANDCOVER_Z = {"near": (14, 512), "mid": (13, 512), "far": (10, 256)}
PARK_SUB = {"park", "grass", "garden", "recreation_ground", "golf_course", "village_green", "flowerbed", "allotments"}
URBAN_LU = {"commercial", "retail", "industrial", "railway", "stadium", "hospital", "school", "university", "college", "garages", "quarry", "harbour", "port"}


def _vnoise(x, z, cell, seed):
    """World-anchored value noise 0..1 (smoothstep-interpolated hashed lattice), so the near / mid / far grids agree at their seams."""
    gx, gz = x / cell, z / cell; ix, iz = np.floor(gx), np.floor(gz); fx, fz = gx - ix, gz - iz
    fx, fz = fx * fx * (3 - 2 * fx), fz * fz * (3 - 2 * fz)

    def h(a, b):
        v = (a.astype(np.int64) * 374761393 + b.astype(np.int64) * 668265263 + seed * 2246822519) & 0xFFFFFFFF
        v = ((v ^ (v >> 13)) * 1274126177) & 0xFFFFFFFF
        return ((v ^ (v >> 16)) & 0xFFFF) / 65535.0
    return (h(ix, iz) * (1 - fx) + h(ix + 1, iz) * fx) * (1 - fz) + (h(ix, iz + 1) * (1 - fx) + h(ix + 1, iz + 1) * fx) * fz


def _fbm(x, z, cells, seed):
    w = 0.5; s = 0.0; t = 0.0
    for k, c in enumerate(cells):
        s += w * _vnoise(x, z, c, seed + 31 * k); t += w; w *= 0.6
    return s / t


def landcover(vid, level, X, Z, step):
    """OSM land cover on a level's grid (world m), each 0..1: sand, park, urban, military, wood, wild (nature reserves / national park)."""
    import bake_venue_dem as dem   # geo_to_latlon, merc; its mvt import shares the tile cache
    from PIL import ImageDraw
    a = VENUES[vid]; z, res = LANDCOVER_Z[level]
    lat, lon = dem.geo_to_latlon(a, X / S, Z / S)
    mx, my = dem.merc(lat, lon, z); mx, my = mx / 256, my / 256
    tx0, tx1, ty0, ty1 = int(np.floor(mx.min())), int(np.floor(mx.max())), int(np.floor(my.min())), int(np.floor(my.max()))
    keys = ("sand", "park", "urban", "military", "wood", "wild")
    mos = {k: np.zeros(((ty1 - ty0 + 1) * res, (tx1 - tx0 + 1) * res), np.uint8) for k in keys}
    for ty in range(ty0, ty1 + 1):
        for tx in range(tx0, tx1 + 1):
            L = dem.mvt.layers(dem.mvt.fetch(z, tx, ty), {"landcover", "landuse", "park", "aeroway"})
            imgs = {k: Image.new("L", (res, res), 0) for k in keys}; draws = {k: ImageDraw.Draw(imgs[k]) for k in keys}
            for ln, (ext, feats) in L.items():
                k_ = res / ext
                for props, gtype, parts in feats:
                    if gtype != 3: continue
                    cl, sub = props.get("class"), props.get("subclass")
                    if ln == "landcover": key = "sand" if cl == "sand" else "park" if cl == "grass" and sub in PARK_SUB else "wood" if cl == "wood" else None
                    elif ln == "landuse": key = "park" if cl in ("pitch", "playground", "cemetery") else "urban" if cl in URBAN_LU else "military" if cl == "military" else None
                    elif ln == "park": key = "wild" if cl in ("national_park", "nature_reserve", "protected_area", "wilderness_preserve", "wildlife_refuge", "State Park", "forest_reserve") else None
                    else: key = "urban" if cl in ("aerodrome", "apron", "runway", "taxiway") else None
                    if key is None: continue
                    for r in parts:
                        if len(r) >= 3: draws[key].polygon([(x * k_, y * k_) for x, y in r], fill=1 if dem.mvt.ring_area(r) > 0 else 0)
            for k in keys: mos[k][(ty - ty0) * res:(ty - ty0 + 1) * res, (tx - tx0) * res:(tx - tx0 + 1) * res] = np.asarray(imgs[k])
    print(f"    landcover {level} z{z}: {(tx1 - tx0 + 1) * (ty1 - ty0 + 1)} tiles")
    m_per_px = 40075016.0 * np.cos(np.radians(a["lat"])) / (2 ** z * res)
    sig = max(0.0, 0.5 * step / m_per_px)   # pre-filter to the grid spacing, so a coarse grid gets coverage, not aliasing
    fy, fx = (my - ty0) * res - 0.5, (mx - tx0) * res - 0.5
    return {k: np.clip(ndi.map_coordinates(ndi.gaussian_filter(v.astype(np.float32), sig) if sig > 0.3 else v.astype(np.float32), [fy, fx], order=1, mode="nearest"), 0, 1) for k, v in mos.items()}


def coastal_land(vid, level, X, Z, Y, W, nrm, slope, step, urban, hgt, px):
    """Linear land colours for a Southern California coastal venue (see SOCAL)."""
    a = VENUES[vid]; P = SOCAL
    # slope at the DEM's own resolution (finer than the grid): the bluffs register as bluffs on the 29 m mid grid
    hy, hx = np.gradient(hgt, px)
    sd = 1 - 1 / np.sqrt(1 + hx * hx + hy * hy)
    res = hgt.shape[0]; half = res * px / 2
    k = int(round(step / px)); sd = ndi.maximum_filter(sd, k) if k > 1 else sd   # a bluff anywhere in the vertex's cell counts
    fi = np.clip((X + half) / px - 0.5, 0, res - 1.001); fj = np.clip((Z + half) / px - 0.5, 0, res - 1.001)
    sl = np.maximum(slope, ndi.map_coordinates(sd, [fj, fi], order=1))
    lc = landcover(vid, level, X, Z, step)
    n_big, n_mid, n_fine = _fbm(X, Z, (2200, 900), 11), _fbm(X, Z, (380, 150), 23), _fbm(X, Z, (60, 24), 37)
    B = np.radians(a["bearing"]); hn = np.hypot(nrm[..., 0], nrm[..., 2]) + 1e-6
    north = (nrm[..., 0] * np.cos(B) - nrm[..., 2] * np.sin(B)) / hn * np.clip(sl / 0.06, 0, 1)   # +1 north-facing, -1 south-facing
    # hillsides: chaparral where it is north-facing, higher or in the noise's wet patches; golden grass on the sunny side and the low terraces
    chap = P["chaparral"][0] + (P["chaparral"][1] - P["chaparral"][0]) * n_fine[..., None]
    g = np.clip(0.45 + 0.9 * (n_big - 0.5) + 0.7 * (n_mid - 0.5) - 0.38 * north + 0.15 * (1 - np.clip(Y / 60, 0, 1))
                - 0.25 * np.clip((Y - 120) / 200, 0, 1), 0, 1)   # the mountains are mostly chaparral
    land = chap + (P["grass"] - chap) * g[..., None]
    land *= (0.92 + 0.16 * n_fine)[..., None]
    # mesas: suburbs (roofs, streets, street trees) on the flat ground below the mountains, except the reserves and the military land
    mesa = (1 - np.clip((sl - 0.03) / 0.05, 0, 1)) * np.clip((Y - 6) / 10, 0, 1) * (1 - np.clip((Y - 160) / 80, 0, 1))
    sub = mesa * (1 - lc["wild"]) * (1 - lc["military"]) * np.clip(0.55 + 0.6 * (n_mid - 0.5), 0, 1)
    land = land + (P["suburb"] * (0.9 + 0.2 * n_fine)[..., None] - land) * (0.6 * sub)[..., None]
    # bluffs: pale sandstone on the terraces, greyer granite up on the mountains (strata detail is the shader's, _FlCoastal)
    shore = ndi.distance_transform_edt(~W) * step
    cliff = np.clip((sl - 0.10) / 0.08, 0, 1) * np.clip((Y - 2) / 6, 0, 1)
    cliff = np.maximum(cliff, np.clip((Y - 5) / 6, 0, 1) * (1 - np.clip((shore - step) / 40, 0, 1)) * np.clip(sl / 0.05, 0, 1))   # high ground right at the water: a sea bluff
    rock =P["sandstone"][0] + (P["sandstone"][1] - P["sandstone"][0]) * n_mid[..., None]
    rock = rock + (P["granite"] - rock) * np.clip((Y - 140) / 120, 0, 1)[..., None]
    land = land + (rock * (0.94 + 0.12 * n_fine)[..., None] - land) * (0.9 * cliff)[..., None]
    # built ground: asphalt and concrete (concrete at the water's edge: dark asphalt reads as flooded at a grazing angle), the flat part of
    # the military land (NAS North Island, the Point Loma base), runways
    flat = 1 - np.clip((sl - 0.05) / 0.08, 0, 1)
    built = np.clip(np.maximum.reduce([urban, lc["urban"], lc["military"] * flat * (1 - np.clip((Y - 12) / 8, 0, 1))]), 0, 1)
    paved = P["asphalt"] + (P["concrete"] - P["asphalt"]) * np.clip(0.35 + 0.8 * (n_fine - 0.5) + 0.6 * (1 - np.clip(shore / 70, 0, 1)), 0, 1)[..., None]
    land = land + (paved - land) * (0.9 * built)[..., None]
    # parks, lawns, the cemetery; tree cover; sand
    land = land + (P["park"] * (0.88 + 0.24 * n_fine)[..., None] - land) * (0.9 * lc["park"])[..., None]
    land = land + (P["trees"] * (0.9 + 0.2 * n_mid)[..., None] - land) * (0.8 * lc["wood"])[..., None]
    beach = lc["sand"] * (1 - np.clip((Y - 6) / 6, 0, 1)) * (1 - np.clip((sl - 0.15) / 0.1, 0, 1))
    land = land + (P["sand"] * (0.95 + 0.1 * n_fine)[..., None] - land) * beach[..., None]
    return land


def alpine_land(vid, level, X, Z, Y, W, step, urban, hgt, px):
    """Linear land colours for the pre-Alpine lake (see GARDA): altitude zoning, slope-driven limestone, curvature-driven forest value."""
    P = GARDA
    alt = Y / S + LAKE_A_S_L   # m a.s.l. (Y is world m = geo m x S)
    # slope and curvature at the DEM's own resolution (finer than the grid), so faces and gullies register on the coarse grids
    hy, hx = np.gradient(hgt, px)
    tan = np.hypot(hx, hy)
    k = int(round(step / px)); tan = ndi.uniform_filter(tan, k) if k > 1 else tan   # the cell's mean slope: a lone steep pixel must not paint the whole vertex rock
    sig = max(100.0 * S / px, 1.0)
    curv = -ndi.laplace(ndi.gaussian_filter(hgt, sig)) / (px * px) * 100.0 * S
    land_px = hgt > 0.2
    cs = max(float(np.percentile(np.abs(curv[land_px]), 98)), 1e-6) if land_px.sum() > 100 else 1.0
    res = hgt.shape[0]; half = res * px / 2
    fi = np.clip((X + half) / px - 0.5, 0, res - 1.001); fj = np.clip((Z + half) / px - 0.5, 0, res - 1.001)
    t = ndi.map_coordinates(tan, [fj, fi], order=1)
    c = np.clip(ndi.map_coordinates(curv, [fj, fi], order=1) / cs, -1, 1)   # + convex spur, - gully
    n_big, n_mid, n_fine = _fbm(X, Z, (3000, 1100), 51), _fbm(X, Z, (420, 160), 52), _fbm(X, Z, (70, 28), 53)
    # low belt: olive grey-green, varied between grove and dry maquis
    land = P["olive"][0] + (P["olive"][1] - P["olive"][0]) * np.clip(0.5 + 1.2 * (n_mid - 0.5) + 0.5 * (n_big - 0.5), 0, 1)[..., None]
    # broadleaf forest 300-1400 m, darker in gullies, lighter on spurs; patchy at its lower edge
    f = np.maximum(_ss(110, 280, alt + 80 * (n_big - 0.5)), _ss(0.30, 0.55, t)) * (1 - _ss(1350, 1650, alt + 100 * (n_mid - 0.5)))
    forest = P["forest_dark"] + (P["forest_light"] - P["forest_dark"]) * np.clip(0.42 + 0.55 * c + 0.5 * (n_fine - 0.5), 0, 1)[..., None]
    land = land + (forest - land) * f[..., None]
    # alpine pasture above the tree line, on the gentler ground
    m = _ss(1450, 1800, alt + 80 * (n_mid - 0.5)) * (1 - _ss(0.5, 0.8, t))
    meadow = P["meadow"] * (0.85 + 0.3 * n_fine)[..., None]
    land = land + (meadow - land) * m[..., None]
    # rock: the per-pixel rock maps (bake_venue_rock.py, FoilLabTerrainMacro.hlsl) draw the cliffs, tiers, scars and scree; the vertex colour keeps the
    # vegetated base and only a SOFT weathered grey where rock covers most of a cell (a 21-62 m cell cannot hold ledges, so no pale blobs here)
    steep = _ss(1.15, 1.60, t)
    crest = _ss(1800, 2100, alt) * _ss(0.55, 0.9, t)
    rw = np.maximum(steep, crest) * 0.35
    rock = P["limestone"][0] * 0.62 + (P["bare_rock"] * 0.7 - P["limestone"][0] * 0.62) * _ss(1500, 2000, alt)[..., None]
    land = land + (rock * (n_mid[..., None] * 0.2 + 0.9) - land) * rw[..., None]
    # towns: cream / ochre ground on the flat low belt
    land = land + (P["urban"] * (0.9 + 0.2 * n_fine)[..., None] - land) * (urban * (1 - rw))[..., None] * 0.8
    shore = ndi.distance_transform_edt(~W) * step
    beach = np.clip(1 - Y / 2.0, 0, 1) * np.clip(1 - shore / 25.0, 0, 1) * (1 - np.clip(t / 0.4, 0, 1))
    return land + (P["pebble"] - land) * beach[..., None]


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


def _ss(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)


def sandiego_relief(Y, X, Z, level):
    """Visual relief only. Wide-FOV sailing cameras flatten distant ridges, so: (1) far ring above 80 m x1.45 (Cowles / San Miguel / Otay
    read above the downtown towers); (2) Point Loma's upper ridge x1.4, 1.0 at y<=10 m rising to full by 35 m, masked to a lat/lon box
    around the peninsula so downtown (y<12 m anyway) and Coronado are untouched. Waterline and y<12 m land stay (nearly) exact."""
    if level == "far":
        return np.where(Y > 80, 80 + (Y - 80) * 1.45, Y)
    a = VENUES["sandiego"]
    x0, z0 = latlon_to_geo(a, 32.655, -117.262); x1, z1 = latlon_to_geo(a, 32.728, -117.222)
    xa, xb = sorted((x0 * S, x1 * S)); za, zb = sorted((z0 * S, z1 * S))
    fall = 600.0                                              # soft box edge, m
    m = _ss(xa, xa + fall, X) * _ss(-xb, -xb + fall, -X) * _ss(za, za + fall, Z) * _ss(-zb, -zb + fall, -Z)
    k = 1 + 0.4 * _ss(10, 35, Y) * m
    return np.where(Y > 0, Y * k, Y)


def grid(vid, name, half, n, inner):
    print(f"   grid {name} {n}x{n}")
    level = name.split(".")[1]
    hgt, water = decode(vid, level)
    res = hgt.shape[0]; px = 2 * half * S / res
    c = np.linspace(-half * S, half * S, n)
    X, Z = np.meshgrid(c, c)                                   # rows along +z
    fi = np.clip((X + half * S) / px - 0.5, 0, res - 1.001); fj = np.clip((Z + half * S) / px - 0.5, 0, res - 1.001)
    Y = ndi.map_coordinates(hgt, [fj, fi], order=1)
    W = ndi.map_coordinates(water.astype(float), [fj, fi], order=1) > 0.5
    step = c[1] - c[0]
    if vid == "sandiego": Y = sandiego_relief(Y, X, Z, level)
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
    if vid in ALPINE:
        land = alpine_land(vid, level, X, Z, Y, W, step, urban, hgt, px)
    if vid in COASTAL:
        land = coastal_land(vid, level, X, Z, Y, W, nrm, slope, step, urban, hgt, px)
    t = np.clip(-Y / 12.0, 0, 1)[..., None]
    bs_, bd_ = (GARDA["bed_shallow"], GARDA["bed_deep"]) if vid in ALPINE else BED_BY_VENUE.get(vid, (BED_SHALLOW, BED_DEEP))
    if vid in ALPINE: t = np.clip(-Y / 25.0, 0, 1)[..., None] ** 0.6   # deep alpine water: the bed is gone within ~25 world m of depth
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
    out = io.BytesIO(); out.write(b"FLTG"); out.write(struct.pack("<II", 1, len(GRIDS_BY_VENUE.get(vid, GRIDS))))
    prev = None
    for name, half, n, flags in GRIDS_BY_VENUE.get(vid, GRIDS):
        pos, nrm, col, tri = grid(vid, name, half, n, prev)
        prev = half * S
        if name == "terrain.mid" and vid in CAST_MID: flags |= 1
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
