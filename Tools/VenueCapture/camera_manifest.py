#!/usr/bin/env python3
"""Camera manifest for the San Diego / Hyatt-Embarcadero Gaussian slice (no Unity needed).

Reproduces GeoFrame.ToWeb (Assets/FoilLab/Runtime/Landmarks/GeoFrame.cs) and SimToUnity.Point, then writes
Docs/Environment/SanDiego/camera-manifest.json: the 3 seed ShotTool poses from Sailborne-Gaussian-Hybrid-Master-Plan.md
section 4 plus on-water poses at ~100/250/500/1000/2000 m real horizontal distance from the Hyatt towers
(left / head-on / right), a land/water/reachability verdict per pose and a ready FOILLAB_SHOT_LOOK string.

Water data: the baked DEM water channel (Assets/FoilLab/Data/Baked/areas/sandiego-{near,mid,far}.png.bytes, built by
Tools/VenueBake/bake_venue_dem.py from OSM water polygons; blue channel > 127 = water connected to the venue origin,
R*256+G = (height m + 200) * 10, frame = venues.json origin/bearing, +x/+z in unscaled geographic metres). The 0.7 scale is
applied exactly once, by to_web(). If the mask cannot be read every pose is flagged 'unverified'.

Usage: python Tools/VenueCapture/camera_manifest.py [--out PATH] [--check]
"""
import argparse, io, json, math, struct, sys, zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
R_EARTH = 6371000.0
S = 0.7  # TerrainQueries.S, applied once in to_web
VENUES = ROOT / "Tools/VenueBake/venues.json"
AREAS = ROOT / "Assets/FoilLab/Data/Baked/areas"
DEFAULT_OUT = ROOT / "Docs/Environment/SanDiego/camera-manifest.json"
LEVELS = {"near": 1600.0, "mid": 8000.0, "far": 40000.0}  # half-extent, geographic m (bake_venue_dem.LEVELS / TerrainQueries)

HYATT_TOWERS = {  # blender_sandiego_heroes.py
    "harbor": (32.709632, -117.167941, 152.0),
    "seaport": (32.710440, -117.168768, 136.0),
}
SEED_POSES = [  # plan section 4, ShotTool convention: fromLat, fromLon, fromH, toLat, toLon, toH
    (32.704, -117.175, 3, 32.71, -117.165, 32),
    (32.705, -117.172, 3, 32.71, -117.165, 32),
    (32.706, -117.169, 3, 32.71, -117.165, 32),
]
DISTANCES = [100, 250, 500, 1000, 2000]
SIDE_OFFSET = {"head-on": 0.0, "left": +35.0, "right": -35.0}  # bearing shift of the camera around the towers
CAM_H, TARGET_H = 3.0, 60.0  # deck height (plan: minimum quality view); target mid-height of the towers
MIN_DEPTH_M, MIN_CLEARANCE_M = 1.5, 25.0  # a foiler needs water under it and room off the seawall


class GeoFrame:
    """Python port of GeoFrame (ToWeb / Dir / North) plus SimToUnity.Point and the inverse."""

    def __init__(self, lat, lon, bearing):
        self.lat, self.lon, self.bearing = lat, lon, bearing

    def to_web(self, lat, lon):
        b = math.radians(self.bearing)
        east = math.radians(lon - self.lon) * R_EARTH * math.cos(math.radians(self.lat))
        north = math.radians(lat - self.lat) * R_EARTH
        return ((east * math.sin(b) + north * math.cos(b)) * S, (east * math.cos(b) - north * math.sin(b)) * S)

    def from_web(self, x, z):
        b = math.radians(self.bearing)
        x, z = x / S, z / S
        east, north = x * math.sin(b) + z * math.cos(b), x * math.cos(b) - z * math.sin(b)
        return (self.lat + math.degrees(north / R_EARTH),
                self.lon + math.degrees(east / (R_EARTH * math.cos(math.radians(self.lat)))))

    def dir(self, compass_deg):
        r = math.radians(compass_deg - self.bearing)
        return (math.cos(r), math.sin(r))

    def north(self):
        b = math.radians(self.bearing)
        return (math.cos(b), -math.sin(b))


def sim_to_unity(x, y, z):  # SimToUnity.Point
    return (x, y, -z)


def load_frame(venue="sandiego"):
    v = json.loads(VENUES.read_text())[venue]
    return GeoFrame(v["lat"], v["lon"], v["bearing"]), v


def haversine(lat1, lon1, lat2, lon2):
    p1, p2 = math.radians(lat1), math.radians(lat2)
    a = math.sin((p2 - p1) / 2) ** 2 + math.cos(p1) * math.cos(p2) * math.sin(math.radians(lon2 - lon1) / 2) ** 2
    return 2 * R_EARTH * math.asin(math.sqrt(a))


def offset(lat, lon, bearing_deg, dist_m):
    """lat/lon `dist_m` along compass bearing from (lat, lon), local equirectangular (same model as GeoFrame)."""
    br = math.radians(bearing_deg)
    return (lat + math.degrees(dist_m * math.cos(br) / R_EARTH),
            lon + math.degrees(dist_m * math.sin(br) / (R_EARTH * math.cos(math.radians(lat)))))


def bearing_to(lat1, lon1, lat2, lon2):
    e = math.radians(lon2 - lon1) * math.cos(math.radians(lat1))
    n = math.radians(lat2 - lat1)
    return math.degrees(math.atan2(e, n)) % 360


# ---------------------------------------------------------------- water mask
def _read_rgb(path):
    data = Path(path).read_bytes()
    try:
        from PIL import Image
        im = Image.open(io.BytesIO(data)).convert("RGB")
        return im.size[0], im.size[1], im.tobytes()
    except ImportError:
        return _decode_png_rgb(data)


def _decode_png_rgb(data):  # minimal stdlib PNG reader: 8-bit RGB/RGBA, non-interlaced (what the bake writes)
    pos, idat, ihdr = 8, b"", None
    while pos < len(data):
        n, typ = struct.unpack(">I4s", data[pos:pos + 8]); body = data[pos + 8:pos + 8 + n]; pos += 12 + n
        if typ == b"IHDR": ihdr = struct.unpack(">IIBBBBB", body)
        elif typ == b"IDAT": idat += body
    w, h, depth, ctype, _, _, inter = ihdr
    if depth != 8 or ctype not in (2, 6) or inter: raise ValueError("unsupported PNG")
    bpp = 3 if ctype == 2 else 4; stride = w * bpp
    raw = zlib.decompress(idat); out = bytearray(); prev = bytearray(stride); p = 0
    for _ in range(h):
        f = raw[p]; line = bytearray(raw[p + 1:p + 1 + stride]); p += 1 + stride
        for i in range(stride):
            a = line[i - bpp] if i >= bpp else 0; b = prev[i]; c = prev[i - bpp] if i >= bpp else 0
            if f == 1: line[i] = (line[i] + a) & 255
            elif f == 2: line[i] = (line[i] + b) & 255
            elif f == 3: line[i] = (line[i] + ((a + b) >> 1)) & 255
            elif f == 4:
                pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
                line[i] = (line[i] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        out += line; prev = line
    if bpp == 4: out = bytearray(b for i, b in enumerate(out) if i % 4 != 3)
    return w, h, bytes(out)


class WaterMask:
    """The baked DEM water channel, queried by geographic metres in the venue frame."""

    def __init__(self, frame, venue_id="sandiego", areas=AREAS):
        self.frame, self.levels, self.error = frame, {}, None
        for name, half in LEVELS.items():
            p = Path(areas) / f"{venue_id}-{name}.png.bytes"
            try:
                w, h, rgb = _read_rgb(p)
                self.levels[name] = (half, w, h, rgb, 2 * half / w)
            except Exception as e:  # missing / unreadable
                self.error = f"{p.name}: {e}"
        if "near" not in self.levels: self.levels = {}

    @property
    def available(self): return bool(self.levels)

    def _cell(self, lat, lon):
        x, z = (c / S for c in self.frame.to_web(lat, lon))
        for name in ("near", "mid", "far"):
            if name not in self.levels: continue
            half, w, h, rgb, px = self.levels[name]
            if abs(x) <= half and abs(z) <= half:
                return name, int(min(max((x + half) // px, 0), w - 1)), int(min(max((z + half) // px, 0), h - 1))
        return None, 0, 0

    def query(self, lat, lon):
        """-> dict(status water|land|unverified, level, depth_m, clearance_m). clearance = distance to nearest land cell, capped."""
        if not self.available: return {"status": "unverified", "level": None, "depth_m": None, "clearance_m": None}
        name, ix, iz = self._cell(lat, lon)
        if name is None: return {"status": "unverified", "level": None, "depth_m": None, "clearance_m": None}
        half, w, h, rgb, px = self.levels[name]
        o = (iz * w + ix) * 3
        if rgb[o + 2] <= 127:
            return {"status": "land", "level": name, "depth_m": None, "clearance_m": 0.0}
        depth = 200 - (rgb[o] * 256 + rgb[o + 1]) / 10.0
        rad = int(math.ceil(100.0 / px)); best = 100.0
        for dz in range(-rad, rad + 1):
            zz = iz + dz
            if not 0 <= zz < h: continue
            for dx in range(-rad, rad + 1):
                xx = ix + dx
                if not 0 <= xx < w or rgb[(zz * w + xx) * 3 + 2] > 127: continue
                best = min(best, math.hypot(dx, dz) * px)
        return {"status": "water", "level": name, "depth_m": round(depth, 1), "clearance_m": round(best, 1)}


# ---------------------------------------------------------------- manifest
def centroid():
    (a, b) = HYATT_TOWERS["harbor"], HYATT_TOWERS["seaport"]
    return (a[0] + b[0]) / 2, (a[1] + b[1]) / 2


def pose_record(frame, mask, pid, kind, fr, to, extra=None, keepouts=()):
    (flat, flon, fh), (tlat, tlon, th) = fr, to
    fx, fz = frame.to_web(flat, flon); tx, tz = frame.to_web(tlat, tlon)
    cu, tu = sim_to_unity(fx, fh, fz), sim_to_unity(tx, th, tz)
    horiz_u = math.hypot(tu[0] - cu[0], tu[2] - cu[2])
    w = mask.query(flat, flon)
    flags = []
    if w["status"] == "unverified": flags.append("unverified")
    elif w["status"] == "land": flags += ["on_land", "unreachable"]
    else:
        if w["depth_m"] < MIN_DEPTH_M: flags += ["too_shallow", "unreachable"]
        if w["clearance_m"] < MIN_CLEARANCE_M: flags += ["tight_to_shore"]
    for (klat, klon, krad) in keepouts:
        if haversine(flat, flon, klat, klon) <= krad: flags.append("inside_venues_json_exclude_zone")
    ok = w["status"] == "water" and "unreachable" not in flags
    rec = {
        "id": pid, "kind": kind,
        "from": {"lat": flat, "lon": flon, "h_m": fh}, "to": {"lat": tlat, "lon": tlon, "h_m": th},
        "web_m": {"from": [round(fx, 3), round(fz, 3)], "to": [round(tx, 3), round(tz, 3)]},
        "unity": {"from": [round(c, 3) for c in cu], "to": [round(c, 3) for c in tu]},
        "camera_to_target": {
            "horizontal_unity": round(horiz_u, 2), "horizontal_real_m": round(horiz_u / S, 1),
            "horizontal_real_m_haversine": round(haversine(flat, flon, tlat, tlon), 1),
            "distance_3d_unity": round(math.sqrt(horiz_u ** 2 + (th - fh) ** 2), 2),
        },
        "water": w, "flags": flags, "reachable": ok if w["status"] != "unverified" else None,
        "look": ",".join(f"{v:.6f}".rstrip("0").rstrip(".") if i % 3 != 2 else f"{v:g}" for i, v in enumerate((flat, flon, fh, tlat, tlon, th))),
    }
    if extra: rec.update(extra)
    return rec


def build(out_path=DEFAULT_OUT):
    frame, venue = load_frame()
    mask = WaterMask(frame)
    keepouts = [tuple(k) for k in venue.get("exclude", [])]
    clat, clon = centroid()
    target = (clat, clon, TARGET_H)
    poses = [pose_record(frame, mask, f"seed{i}", "seed", s[:3], s[3:], keepouts=keepouts) for i, s in enumerate(SEED_POSES)]
    seed_br = [bearing_to(clat, clon, s[0], s[1]) for s in SEED_POSES]
    head_on = round(math.degrees(math.atan2(sum(math.sin(math.radians(b)) for b in seed_br), sum(math.cos(math.radians(b)) for b in seed_br))) % 360 / 5) * 5 % 360
    shifts = [0] + [s * k for k in range(1, 37) for s in (1, -1)]  # 0, +5, -5, ... then round the whole circle
    for d in DISTANCES:
        taken = []  # bearings already used at this distance: alternates must stay distinct
        for side, off in SIDE_OFFSET.items():
            nominal = (head_on + off) % 360
            chosen = None
            for sh in shifts:
                br = (nominal + sh * 5) % 360
                lat, lon = offset(clat, clon, br, d)
                rec = pose_record(frame, mask, f"d{d}_{side}", "range", (lat, lon, CAM_H), target, keepouts=keepouts)
                rec["nominal_distance_m"], rec["side"] = d, side
                rec["bearing_from_towers_deg"] = round(br, 1)
                rec["towers_horizontal_real_m"] = {k: round(haversine(lat, lon, t[0], t[1]), 1) for k, t in HYATT_TOWERS.items()}
                if sh == 0:
                    rec["nominal_bearing_deg"] = round(nominal, 1); nominal_rec = rec
                if chosen is None and rec["reachable"] is not False and "tight_to_shore" not in rec["flags"] \
                        and all(abs((br - t + 180) % 360 - 180) >= 12 for t in taken):
                    chosen = rec; taken.append(br)
                    if sh != 0:
                        rec["bearing_shift_deg"] = sh * 5
                        rec["nominal_verdict"] = {"status": nominal_rec["water"]["status"], "flags": nominal_rec["flags"]}
                    break
            if chosen is None:  # nothing workable on any bearing: keep the nominal pose, flagged
                chosen = nominal_rec; chosen["flags"].append("no_distinct_water_bearing_at_this_distance")
            poses.append(chosen)
    usable = [p for p in poses if p["reachable"] is True]
    look = ";".join(p["look"] for p in usable)
    nearest_water = None
    if mask.available:  # closest ring (10 m steps, 5 deg bearings) around the towers that holds any water
        nearest_water = next((r for r in range(10, 2001, 10) if any(mask.query(*offset(clat, clon, b, r))["status"] == "water" for b in range(0, 360, 5))), None)
    manifest = {
        "_doc": "Generated by Tools/VenueCapture/camera_manifest.py; do not hand-edit. ShotTool look tuples: fromLat,fromLon,fromH,toLat,toLon,toH (heights in world m).",
        "venue": "sandiego",
        "frame": {"lat": frame.lat, "lon": frame.lon, "bearing_deg": frame.bearing, "scale_S": S,
                  "note": "to_web applies S once; Unity = (webX, h, -webZ); real m = unity horizontal / 0.7"},
        "hyatt": {"towers": {k: {"lat": v[0], "lon": v[1], "height_m": v[2]} for k, v in HYATT_TOWERS.items()},
                  "reference_point": {"lat": round(clat, 6), "lon": round(clon, 6), "note": "midpoint of the two towers; range distances are measured from here, camera-to-tower distances are listed per pose"},
                  "nearest_water_ring_m": nearest_water, "head_on_bearing_from_towers_deg": head_on, "side_offset_deg": SIDE_OFFSET, "camera_h_m": CAM_H, "target_h_m": TARGET_H},
        "water_mask": {"available": mask.available, "levels_loaded": sorted(mask.levels), "error": mask.error,
                       "source": "Assets/FoilLab/Data/Baked/areas/sandiego-*.png.bytes (OSM water, component connected to the venue origin)" if mask.available else None,
                       "thresholds": {"min_depth_m": MIN_DEPTH_M, "min_clearance_m": MIN_CLEARANCE_M},
                       "limits": "Coarse: near level 3.1 m/px (inside +/-1600 m of the origin), mid 15.6 m/px beyond. Not checked: piers, moored vessels, USS Midway, the Coronado/North Island restricted waters, channel traffic or any rule limiting where a player can sail. Player reachability = connected water, so 'reachable' means physically plausible, not verified in play."},
        "poses": poses,
        "foillab_shot_look": look,
        "foillab_shot_look_excluded": [p["id"] for p in poses if p["reachable"] is not True],
    }
    out_path = Path(out_path); out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(json.dumps(manifest, indent=2) + "\n")
    return manifest


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--out", default=str(DEFAULT_OUT))
    args = ap.parse_args()
    m = build(args.out)
    for p in m["poses"]:
        print(f"{p['id']:16s} {p['water']['status']:10s} {p['camera_to_target']['horizontal_real_m']:8.1f} m  unity {p['unity']['from']}  {','.join(p['flags'])}")
    print("mask:", m["water_mask"]["levels_loaded"], m["water_mask"]["error"] or "ok")
    print("FOILLAB_SHOT_LOOK=" + m["foillab_shot_look"])
