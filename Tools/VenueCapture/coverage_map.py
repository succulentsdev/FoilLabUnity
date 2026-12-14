#!/usr/bin/env python3
"""Overhead coverage map for the Hyatt / Embarcadero sector (plan section 5 'Make a coverage map first'). No Unity needed.

Reuses camera_manifest.py (GeoFrame port, WaterMask, tower constants, haversine/offset) and Docs/Environment/SanDiego/camera-manifest.json.
Draws, north-up in real geographic metres around the midpoint of the Hyatt towers:
  water / land / outside-mask raster (baked DEM water channel), 100/250/500/1000/2000 m rings (arcs green where water, red where land),
  manifest camera poses with sight cones and sightlines to both towers (cyan reachable, red unreachable), tower footprints
  (venues.json hero_exclude circles), proposed capture cell (core + 15% overlap), tower facades coloured by distance to first water,
  and red wedges from the towers' reference point to the first water on each bearing ("no playable viewpoint" inside that range;
  bearings with no water inside --min-water are the blocked ones).
Not modelled: piers, buildings, moored vessels, access rules. Distances are real metres (Unity horizontal = real x 0.7).

Usage: python Tools/VenueCapture/coverage_map.py [--out PNG] [--extent 2200] [--size 1800] [--hfov 60] [--min-water 180]
"""
import argparse, json, math, sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import camera_manifest as cm

ROOT = cm.ROOT
DEFAULT_OUT = ROOT / "Docs/Environment/SanDiego/coverage-map.png"
MANIFEST = ROOT / "Docs/Environment/SanDiego/camera-manifest.json"
RINGS = cm.DISTANCES  # 100/250/500/1000/2000
CELL_ALONG_M, CELL_OVERLAP, CELL_INLAND_M, CELL_SEAWARD_M = 500.0, 0.15, 300.0, 30.0
FACADE_DIRS = 16


# ------------------------------------------------------------------ geometry (local metres: east, north from the reference point)
class Local:
    def __init__(self, frame, lat0, lon0):
        self.frame, self.lat0, self.lon0 = frame, lat0, lon0
        self.kx = cm.R_EARTH * math.cos(math.radians(lat0)) * math.pi / 180  # m per degree lon (offset() model)
        self.ky = cm.R_EARTH * math.pi / 180

    def en(self, lat, lon): return ((lon - self.lon0) * self.kx, (lat - self.lat0) * self.ky)
    def latlon(self, e, n): return (self.lat0 + n / self.ky, self.lon0 + e / self.kx)

    def web_affine(self):
        """GeoFrame.to_web is affine in (lat, lon): derive its matrix from the port instead of re-implementing it."""
        c = self.frame.to_web(self.lat0, self.lon0)
        a = self.frame.to_web(self.lat0 + 1, self.lon0); b = self.frame.to_web(self.lat0, self.lon0 + 1)
        return c, (a[0] - c[0], b[0] - c[0]), (a[1] - c[1], b[1] - c[1])


def water_raster(np, mask, loc, extent, size):
    """-> uint8 array [size,size]: 0 outside mask, 1 land, 2 water. Row 0 = north."""
    mpp = 2 * extent / size
    e = (np.arange(size) + 0.5) * mpp - extent
    n = extent - (np.arange(size) + 0.5) * mpp
    E, N = np.meshgrid(e, n)
    lat, lon = loc.lat0 + N / loc.ky, loc.lon0 + E / loc.kx
    c, (xa, xb), (za, zb) = loc.web_affine()
    X = (c[0] + xa * (lat - loc.lat0) + xb * (lon - loc.lon0)) / cm.S
    Z = (c[1] + za * (lat - loc.lat0) + zb * (lon - loc.lon0)) / cm.S
    out = np.zeros((size, size), np.uint8)
    done = np.zeros((size, size), bool)
    for name in ("near", "mid", "far"):
        if name not in mask.levels: continue
        half, w, h, rgb, px = mask.levels[name]
        arr = np.frombuffer(rgb, np.uint8).reshape(h, w, 3)
        inside = (np.abs(X) <= half) & (np.abs(Z) <= half) & ~done
        ix = np.clip(((X + half) // px).astype(int), 0, w - 1); iz = np.clip(((Z + half) // px).astype(int), 0, h - 1)
        wet = arr[iz, ix, 2] > 127
        out[inside] = np.where(wet[inside], 2, 1)
        done |= inside
    return out


def first_water(mask, clat, clon, bearing, max_m, step=5.0):
    r = step
    while r <= max_m:
        if mask.query(*cm.offset(clat, clon, bearing, r))["status"] == "water": return r
        r += step
    return None


def hero_circles(frame_venue, clat, clon, within=150.0):
    return [(la, lo, r) for la, lo, r in frame_venue.get("hero_exclude", []) if cm.haversine(clat, clon, la, lo) <= within]


def propose_cell(np, raster, loc, extent, size, focus_m=500.0):
    """Shore tangent by PCA of the water/land boundary near the centre; cell = along-shore core + overlap, shoreline to inland. Local metres."""
    mpp = 2 * extent / size
    ys, xs = np.nonzero((raster[1:-1, 1:-1] == 2) & ((raster[:-2, 1:-1] == 1) | (raster[2:, 1:-1] == 1) | (raster[1:-1, :-2] == 1) | (raster[1:-1, 2:] == 1)))
    pts = np.stack([((xs + 1.5) * mpp - extent), (extent - (ys + 1.5) * mpp)], 1)
    pts = pts[np.hypot(pts[:, 0], pts[:, 1]) <= focus_m]
    if len(pts) < 20: return None
    p0 = pts[np.argmin(np.hypot(pts[:, 0], pts[:, 1]))]  # nearest shore point to the towers
    loc_pts = pts[np.hypot(pts[:, 0] - p0[0], pts[:, 1] - p0[1]) <= 250.0]  # tangent from the shoreline next to the towers only
    ctr = loc_pts.mean(0); u = np.linalg.svd(loc_pts - ctr)[2][0]  # along-shore unit vector
    n = np.array([-u[1], u[0]]); n = n if n @ (-p0) > 0 else -n  # inland = from shore point toward the towers
    along = CELL_ALONG_M / 2; ov = along * (1 + 2 * CELL_OVERLAP)  # overlap = 15% of the frontage at each end
    def rect(a): return [p0 + u * s + n * c for s, c in ((-a, -CELL_SEAWARD_M), (a, -CELL_SEAWARD_M), (a, CELL_INLAND_M), (-a, CELL_INLAND_M))]
    shore_deg = math.degrees(math.atan2(u[0], u[1])) % 180
    return {"core": [tuple(map(float, q)) for q in rect(along)], "with_overlap": [tuple(map(float, q)) for q in rect(ov)],
            "shore_point": tuple(map(float, p0)), "shore_axis_deg": round(shore_deg, 1),
            "frontage_m": CELL_ALONG_M, "frontage_with_overlap_m": round(CELL_ALONG_M * (1 + 2 * CELL_OVERLAP), 0)}


# ------------------------------------------------------------------ analysis
def analyse(mask, clat, clon, poses, min_water, towers):
    bearings = list(range(0, 360, 5))
    fw = {b: first_water(mask, clat, clon, b, 2000.0) for b in bearings}
    blocked = [b for b in bearings if fw[b] is None or fw[b] > min_water]
    ring_land = {r: [b for b in bearings if mask.query(*cm.offset(clat, clon, b, r))["status"] != "water"] for r in RINGS}
    facades = {}
    for name, (la, lo, _h) in towers.items():
        row = {}
        for k in range(FACADE_DIRS):
            brg = k * 360 / FACADE_DIRS
            row[brg] = first_water(mask, la, lo, brg, 2000.0)
        facades[name] = row
    return {"first_water_m": fw, "blocked_bearings": blocked, "ring_land_bearings": ring_land, "facades": facades,
            "nearest_water_m": min((v for v in fw.values() if v is not None), default=None),
            "unreachable_poses": [p["id"] for p in poses if p.get("reachable") is not True]}


# ------------------------------------------------------------------ drawing
def _font(size):
    from PIL import ImageFont
    for f in ("arial.ttf", "DejaVuSans.ttf", "segoeui.ttf"):
        try: return ImageFont.truetype(f, size)
        except OSError: pass
    try: return ImageFont.load_default(size)
    except TypeError: return ImageFont.load_default()


def render(out_path, extent=2200.0, size=1800, hfov=60.0, min_water=180.0):
    import numpy as np
    from PIL import Image, ImageDraw
    frame, venue = cm.load_frame()
    mask = cm.WaterMask(frame)
    if not mask.available: raise SystemExit(f"water mask unavailable: {mask.error}")
    manifest = json.loads(MANIFEST.read_text())
    clat, clon = cm.centroid(); loc = Local(frame, clat, clon)
    mpp = 2 * extent / size
    def P(e, n): return (size / 2 + e / mpp, size / 2 - n / mpp)
    def PL(lat, lon): return P(*loc.en(lat, lon))
    raster = water_raster(np, mask, loc, extent, size)
    stats = analyse(mask, clat, clon, manifest["poses"], min_water, cm.HYATT_TOWERS)
    cell = propose_cell(np, raster, loc, extent, size)

    pal = np.array([[70, 70, 78], [196, 186, 160], [58, 112, 150]], np.uint8)  # outside / land / water
    img = Image.fromarray(pal[raster], "RGB").convert("RGBA")
    # translucent shapes each get their own transparent layer (ImageDraw writes pixels directly, it does not accumulate alpha)
    ov_w, ov_c, ov = (Image.new("RGBA", img.size, (0, 0, 0, 0)) for _ in range(3))
    dw, dc, d = ImageDraw.Draw(ov_w), ImageDraw.Draw(ov_c), ImageDraw.Draw(ov)
    f12, f15, f20 = _font(14), _font(17), _font(24)

    # blocked-bearing wedges (no water inside min_water, drawn out to the first water or 2 km)
    for b in range(0, 360, 5):
        r = stats["first_water_m"][b]
        if b in stats["blocked_bearings"]:
            rr = (r if r else 2000.0) / mpp
            dw.pieslice([size / 2 - rr, size / 2 - rr, size / 2 + rr, size / 2 + rr], b - 90 - 2.5, b - 90 + 2.5, fill=(200, 40, 40, 60))
    # rings
    for r in RINGS:
        rr = r / mpp
        d.ellipse([size / 2 - rr, size / 2 - rr, size / 2 + rr, size / 2 + rr], outline=(255, 255, 255, 150), width=1)
        for b in range(0, 360, 2):
            wet = mask.query(*cm.offset(clat, clon, b, r))["status"] == "water"
            d.arc([size / 2 - rr, size / 2 - rr, size / 2 + rr, size / 2 + rr], b - 90 - 1, b - 90 + 1, fill=(60, 220, 90, 255) if wet else (235, 50, 50, 255), width=5)
        d.text((size / 2 + 6, size / 2 - rr - 20), f"{r} m", font=f15, fill=(255, 255, 255, 255), stroke_width=2, stroke_fill=(0, 0, 0, 255))
    # proposed cell
    if cell:
        for key, dash in (("with_overlap", (255, 200, 40, 200)), ("core", (255, 240, 120, 255))):
            pts = [P(*q) for q in cell[key]]; d.line(pts + [pts[0]], fill=dash, width=3 if key == "core" else 2)
        c = P(*cell["core"][3]); d.text((c[0] + 6, c[1] - 22), f"proposed cell: {cell['frontage_m']:.0f} m frontage (+15% overlap each end), {CELL_INLAND_M:.0f} m inland", font=f12, fill=(255, 240, 120, 255), stroke_width=2, stroke_fill=(0, 0, 0, 255))
    # sight cones + sightlines
    tx = {k: PL(v[0], v[1]) for k, v in cm.HYATT_TOWERS.items()}
    for p in manifest["poses"]:
        ok = p.get("reachable") is True
        e, n = loc.en(p["from"]["lat"], p["from"]["lon"]); te, tn = loc.en(p["to"]["lat"], p["to"]["lon"])
        brg = math.degrees(math.atan2(te - e, tn - n)); L = min(math.hypot(te - e, tn - n), extent)
        col = (40, 220, 240) if ok else (255, 60, 60)
        poly = [P(e, n)] + [P(e + L * math.sin(math.radians(brg + s)), n + L * math.cos(math.radians(brg + s))) for s in (-hfov / 2, 0, hfov / 2)]
        dc.polygon(poly, fill=col + (28,), outline=col + (110,))
        for t in tx.values(): d.line([P(e, n), t], fill=col + (200 if ok else 110,), width=1)
    for p in manifest["poses"]:
        ok = p.get("reachable") is True
        x, y = P(*loc.en(p["from"]["lat"], p["from"]["lon"])); col = (40, 230, 250, 255) if ok else (255, 60, 60, 255)
        d.ellipse([x - 5, y - 5, x + 5, y + 5], fill=col if ok else None, outline=col, width=2)
        if not ok: d.line([x - 6, y - 6, x + 6, y + 6], fill=col, width=2); d.line([x - 6, y + 6, x + 6, y - 6], fill=col, width=2)
        lab = p["id"].replace("_head-on", "-C").replace("_left", "-L").replace("_right", "-R") if p["kind"] == "range" else p["id"]
        d.text((x + 7, y - 8), lab, font=f12, fill=(255, 255, 255, 255), stroke_width=2, stroke_fill=(0, 0, 0, 255))
    # tower footprints + facade arrows
    for la, lo, r in hero_circles(venue, clat, clon):
        x, y = PL(la, lo); rr = max(r / mpp, 3); d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=(250, 120, 20, 150), outline=(255, 170, 60, 255), width=2)
    for name, row in stats["facades"].items():
        la, lo, h = cm.HYATT_TOWERS[name]; x, y = PL(la, lo)
        for brg, dist in row.items():
            col = (60, 230, 90, 255) if dist and dist <= 500 else (255, 215, 60, 255) if dist else (130, 130, 130, 255)
            a = math.radians(brg); x1, y1 = x + 34 * math.sin(a), y - 34 * math.cos(a)
            d.line([x, y, x1, y1], fill=col, width=3)
        d.text((x + 10, y + 10), f"{name} tower {h:.0f} m", font=f15, fill=(255, 255, 255, 255), stroke_width=2, stroke_fill=(0, 0, 0, 255))
    d.ellipse([size / 2 - 4, size / 2 - 4, size / 2 + 4, size / 2 + 4], outline=(255, 255, 255, 255), width=2)
    # north arrow + scale bar
    d.line([size - 60, 90, size - 60, 40], fill=(255, 255, 255, 255), width=3); d.text((size - 68, 8), "N", font=f20, fill=(255, 255, 255, 255), stroke_width=2, stroke_fill=(0, 0, 0, 255))
    bar = 500 / mpp; d.line([40, size - 40, 40 + bar, size - 40], fill=(255, 255, 255, 255), width=4); d.text((40, size - 70), "500 m", font=f15, fill=(255, 255, 255, 255), stroke_width=2, stroke_fill=(0, 0, 0, 255))

    # legend + findings panel
    nw = stats["nearest_water_m"]; nb = len(stats["blocked_bearings"]) * 5
    lines = ["Hyatt / Embarcadero coverage map (real metres, north up)", "",
             "Water | land | outside mask (grey)", "Ring arcs: green = water at that radius, red = land (no viewpoint)",
             "Cyan cone/dot: reachable manifest pose; red X: unreachable (land/shallow)",
             "Orange: tower footprints (hero_exclude); arrows: facade dir, green <500 m to water, yellow <2 km, grey none",
             "Yellow box: proposed capture cell, outer = +15% overlap", f"Red wedges: bearings with no water within {min_water:.0f} m of the towers",
             "", f"Nearest water to the tower midpoint: {nw:.0f} m" if nw else "No water within 2 km",
             f"Bearings blocked at {min_water:.0f} m: {nb} of 360 deg",
             "Land at ring: " + ", ".join(f"{r} m {len(v) * 5}/360" for r, v in stats["ring_land_bearings"].items()),
             "Unreachable poses: " + (", ".join(stats["unreachable_poses"]) or "none"),
             "Not modelled: piers, buildings, vessels, access rules"]
    pw = 760; ph = 24 * len(lines) + 16
    d.rectangle([14, 14, 14 + pw, 14 + ph], fill=(0, 0, 0, 170))
    for i, t in enumerate(lines): d.text((24, 22 + 24 * i), t, font=f15, fill=(255, 255, 255, 255))
    out = Image.alpha_composite(Image.alpha_composite(Image.alpha_composite(img, ov_w), ov_c), ov).convert("RGB")
    out_path = Path(out_path); out_path.parent.mkdir(parents=True, exist_ok=True); out.save(out_path)
    return {"out": str(out_path), "stats": stats, "cell": cell}


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--out", default=str(DEFAULT_OUT)); ap.add_argument("--extent", type=float, default=2200.0, help="half-width of the map, real m")
    ap.add_argument("--size", type=int, default=1800); ap.add_argument("--hfov", type=float, default=60.0, help="sight-cone width, degrees")
    ap.add_argument("--min-water", type=float, default=180.0, help="a bearing with no water inside this range has no playable viewpoint, m")
    ap.add_argument("--zoom-extent", type=float, default=700.0, help="half-width of the second, close-up map (cell and facades), real m")
    ap.add_argument("--no-zoom", action="store_true")
    a = ap.parse_args()
    r = render(a.out, a.extent, a.size, a.hfov, a.min_water); s = r["stats"]
    if not a.no_zoom:
        z = Path(a.out).with_name(Path(a.out).stem + "-zoom.png"); render(z, a.zoom_extent, a.size, a.hfov, a.min_water); print("wrote", z)
    print("wrote", r["out"])
    print("nearest water from tower midpoint (m):", s["nearest_water_m"])
    print(f"blocked bearings (no water within {a.min_water:g} m): {len(s['blocked_bearings']) * 5}/360 deg")
    for rr, v in s["ring_land_bearings"].items(): print(f"  ring {rr:5d} m: land on {len(v) * 5:3d}/360 deg")
    for name, row in s["facades"].items():
        print(f"  {name} facades to first water (m):", {int(k): v for k, v in row.items() if v})
    print("unreachable poses:", s["unreachable_poses"])
    if r["cell"]: print("cell shore axis deg:", r["cell"]["shore_axis_deg"], "frontage with overlap m:", r["cell"]["frontage_with_overlap_m"])


if __name__ == "__main__":
    main()
