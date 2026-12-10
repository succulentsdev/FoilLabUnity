"""Naval architecture blueprint sheet generator (pre-build spec envelope + measured 3D Blender lines plan)."""
from __future__ import annotations

import math
from pathlib import Path
from typing import Any

import numpy as np
from PIL import Image, ImageDraw, ImageFont

from bp_common import read_json

FONT_CANDIDATES_MONO = [
    "/usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf",
    "C:/Windows/Fonts/consola.ttf",
    "/System/Library/Fonts/Menlo.ttc",
]
FONT_CANDIDATES_BOLD = [
    "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
    "C:/Windows/Fonts/arialbd.ttf",
    "/System/Library/Fonts/Supplemental/Arial Bold.ttf",
]
FONT_CANDIDATES_REG = [
    "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
    "C:/Windows/Fonts/arial.ttf",
    "/System/Library/Fonts/Supplemental/Arial.ttf",
]

BG_CANVAS = (8, 23, 43)
BG_PANEL = (11, 31, 58)
BORDER_PANEL = (45, 96, 152)
GRID_MINOR = (18, 46, 80)
GRID_MAJOR = (28, 72, 120)
TEXT_WHITE = (241, 246, 252)
TEXT_MUTED = (148, 178, 210)
CYAN_WL = (56, 189, 248)
AMBER_CL = (251, 191, 36)
MAGENTA_PIVOT = (244, 114, 182)
GREEN_PASS = (16, 185, 129)
AMBER_WARN = (245, 158, 11)
RED_FAIL = (239, 68, 68)


def _load_font(paths: list[str], size: int) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    for p in paths:
        if Path(p).is_file():
            try:
                return ImageFont.truetype(p, size)
            except Exception:
                pass
    return ImageFont.load_default()


def _draw_dashed_line(
    draw: ImageDraw.ImageDraw,
    p0: tuple[float, float],
    p1: tuple[float, float],
    color: tuple[int, ...],
    width: int = 2,
    dash: float = 12.0,
    gap: float = 8.0,
) -> None:
    x0, y0 = p0
    x1, y1 = p1
    dist = math.hypot(x1 - x0, y1 - y0)
    if dist < 1.0:
        return
    ux, uy = (x1 - x0) / dist, (y1 - y0) / dist
    cur = 0.0
    while cur < dist:
        nxt = min(dist, cur + dash)
        draw.line([(x0 + ux * cur, y0 + uy * cur), (x0 + ux * nxt, y0 + uy * nxt)], fill=color, width=width)
        cur = nxt + gap


def _draw_dim_arrow(
    draw: ImageDraw.ImageDraw,
    p0: tuple[float, float],
    p1: tuple[float, float],
    label: str,
    font: Any,
    color: tuple[int, int, int] = (186, 230, 253),
    tick: float = 7.0,
) -> None:
    x0, y0 = p0
    x1, y1 = p1
    dx, dy = x1 - x0, y1 - y0
    dist = math.hypot(dx, dy)
    if dist < 4.0:
        return
    ux, uy = dx / dist, dy / dist
    nx, ny = -uy, ux
    draw.line([(x0, y0), (x1, y1)], fill=color, width=2)
    # End ticks
    draw.line([(x0 - nx * tick, y0 - ny * tick), (x0 + nx * tick, y0 + ny * tick)], fill=color, width=2)
    draw.line([(x1 - nx * tick, y1 - ny * tick), (x1 + nx * tick, y1 + ny * tick)], fill=color, width=2)
    # Arrowheads
    ah = 8.0
    draw.polygon([(x0, y0), (x0 + ux * ah + nx * 4, y0 + uy * ah + ny * 4), (x0 + ux * ah - nx * 4, y0 + uy * ah - ny * 4)], fill=color)
    draw.polygon([(x1, y1), (x1 - ux * ah + nx * 4, y1 - uy * ah + ny * 4), (x1 - ux * ah - nx * 4, y1 - uy * ah - ny * 4)], fill=color)

    mx, my = 0.5 * (x0 + x1), 0.5 * (y0 + y1)
    bbox = draw.textbbox((0, 0), label, font=font)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    pad = 4
    draw.rectangle([mx - tw / 2 - pad, my - th / 2 - pad, mx + tw / 2 + pad, my + th / 2 + pad], fill=BG_PANEL)
    draw.text((mx - tw / 2, my - th / 2 - 1), label, fill=color, font=font)


def _panel_box(
    draw: ImageDraw.ImageDraw,
    rect: tuple[int, int, int, int],
    title: str,
    font_title: Any,
) -> tuple[int, int, int, int]:
    x0, y0, x1, y1 = rect
    draw.rectangle([x0, y0, x1, y1], fill=BG_PANEL, outline=BORDER_PANEL, width=2)
    hdr_h = 34
    draw.rectangle([x0, y0, x1, y0 + hdr_h], fill=(15, 42, 78), outline=BORDER_PANEL, width=1)
    draw.text((x0 + 12, y0 + 7), title, fill=TEXT_WHITE, font=font_title)
    return (x0 + 6, y0 + hdr_h + 6, x1 - 6, y1 - 6)


def generate_spec_envelope_blueprint(spec: dict[str, Any], out_png: Path | str) -> Path:
    """Draw a pre-build architectural blueprint sheet showing exact target dimensional envelopes and pivots."""
    W, H = 2400, 1500
    img = Image.new("RGB", (W, H), BG_CANVAS)
    draw = ImageDraw.Draw(img)

    f_hdr = _load_font(FONT_CANDIDATES_BOLD, 28)
    f_title = _load_font(FONT_CANDIDATES_BOLD, 18)
    f_mono = _load_font(FONT_CANDIDATES_MONO, 15)
    f_small = _load_font(FONT_CANDIDATES_REG, 15)

    # Outer border & top banner
    draw.rectangle([16, 16, W - 16, H - 16], outline=BORDER_PANEL, width=3)
    draw.rectangle([16, 16, W - 16, 86], fill=(13, 36, 66), outline=BORDER_PANEL, width=2)
    draw.text(
        (36, 32),
        f"TARGET SPECIFICATION BLUEPRINT  //  {spec.get('name', spec.get('slug', 'BOAT')).upper()}  [{spec.get('type', '')}]",
        fill=TEXT_WHITE,
        font=f_hdr,
    )
    loa = float(spec.get("loa", 10.0))
    beam = float(spec.get("beam", 3.0))
    depth = float(spec.get("hullDepth", 1.2))
    draft = float(spec.get("draft", 2.0))
    mast = float(spec.get("mastHeight", 16.0))
    wl = float(spec.get("waterlineOffsetY", 0.25))
    draw.text(
        (W - 640, 40),
        f"LOA {loa:.2f}m | BEAM {beam:.2f}m | DRAFT {draft:.2f}m | MAST {mast:.2f}m",
        fill=CYAN_WL,
        font=f_title,
    )

    side_inner = _panel_box(draw, (32, 102, 1520, 770), "SIDE PROFILE ENVELOPE (+X BOW RIGHT, Z=0 WATERLINE)", f_title)
    plan_inner = _panel_box(draw, (32, 786, 1520, 1468), "HALF-BREADTH / DECK ENVELOPE (+X BOW RIGHT, Y=0 CENTERLINE)", f_title)
    sec_inner = _panel_box(draw, (1536, 102, 2368, 770), "BOW / TRANSVERSE ENVELOPE (BEAM x DRAFT x RIG)", f_title)
    notes_inner = _panel_box(draw, (1536, 786, 2368, 1468), "SPECIFICATION & NAVAL DESIGN BRIEF", f_title)

    # Shared X scale for Side & Plan
    grid_step = 1.0 if loa <= 16.0 else 2.0
    span_x = max(loa * 1.28, 4.0)
    span_z = max(depth + draft + 1.2, 2.5)
    px_per_m = min((side_inner[2] - side_inner[0]) / span_x, (side_inner[3] - side_inner[1]) / span_z)
    cx_sp = 0.5 * (side_inner[0] + side_inner[2])
    cz_side = 0.5 * (side_inner[1] + side_inner[3]) - 0.5 * (draft - (depth - wl)) * px_per_m

    def s_pt(x: float, z: float) -> tuple[float, float]:
        return (cx_sp + x * px_per_m, cz_side - z * px_per_m)

    # Side grid
    gx0 = -math.ceil(span_x / 2)
    gx1 = math.ceil(span_x / 2)
    x_cur = gx0
    while x_cur <= gx1:
        px = cx_sp + x_cur * px_per_m
        if side_inner[0] < px < side_inner[2]:
            col = GRID_MAJOR if abs(round(x_cur) % 2) == 0 else GRID_MINOR
            draw.line([(px, side_inner[1]), (px, side_inner[3])], fill=col, width=1)
        x_cur += grid_step
    z_cur = -math.ceil(draft + 2)
    while z_cur <= math.ceil(depth + 2):
        py = cz_side - z_cur * px_per_m
        if side_inner[1] < py < side_inner[3]:
            col = GRID_MAJOR if abs(round(z_cur) % 2) == 0 else GRID_MINOR
            draw.line([(side_inner[0], py), (side_inner[2], py)], fill=col, width=1)
        z_cur += grid_step

    _draw_dashed_line(draw, (side_inner[0], cz_side), (side_inner[2], cz_side), CYAN_WL, width=2)
    _draw_dashed_line(draw, (cx_sp, side_inner[1]), (cx_sp, side_inner[3]), AMBER_CL, width=1, dash=14, gap=6)

    # Draw approximate profile box + stylized hull silhouette inside envelope
    x_aft, x_fwd = -0.5 * loa, 0.5 * loa
    z_bot, z_top = -wl, depth - wl
    draw.rectangle([s_pt(x_aft, z_top), s_pt(x_fwd, z_bot)], outline=(70, 130, 190), width=1)
    # Stylized sheer & rocker hull guide
    hull_poly = [
        s_pt(x_aft, z_bot + 0.25 * depth),
        s_pt(x_aft, z_top - 0.1 * depth),
        s_pt(0.0, z_top),
        s_pt(x_fwd - 0.02 * loa, z_top + 0.05 * depth),
        s_pt(x_fwd, z_bot + 0.35 * depth),
        s_pt(0.2 * loa, z_bot),
        s_pt(-0.2 * loa, z_bot),
    ]
    draw.polygon(hull_poly, outline=TEXT_WHITE, width=3)
    # Draft line
    _draw_dashed_line(draw, s_pt(x_aft, -draft), s_pt(x_fwd, -draft), (125, 211, 252), width=2)
    _draw_dim_arrow(draw, s_pt(x_aft, z_top + 0.45), s_pt(x_fwd, z_top + 0.45), f"LOA = {loa:.2f} m", f_mono)
    _draw_dim_arrow(draw, s_pt(x_fwd + 0.4, 0.0), s_pt(x_fwd + 0.4, -draft), f"Draft {draft:.2f} m", f_mono)
    _draw_dim_arrow(draw, s_pt(x_aft - 0.4, z_bot), s_pt(x_aft - 0.4, z_top), f"Depth {depth:.2f} m", f_mono)

    # Plan view
    px_plan_scale = min((plan_inner[2] - plan_inner[0]) / span_x, (plan_inner[3] - plan_inner[1]) / max(beam * 1.45, 2.5))
    cy_plan = 0.5 * (plan_inner[1] + plan_inner[3])

    def p_pt(x: float, y: float) -> tuple[float, float]:
        return (cx_sp + x * px_plan_scale, cy_plan - y * px_plan_scale)

    _draw_dashed_line(draw, (plan_inner[0], cy_plan), (plan_inner[2], cy_plan), AMBER_CL, width=2, dash=14, gap=6)
    _draw_dashed_line(draw, (cx_sp, plan_inner[1]), (cx_sp, plan_inner[3]), AMBER_CL, width=1, dash=14, gap=6)
    hb = 0.5 * beam
    plan_poly = [
        p_pt(x_aft, 0.65 * hb),
        p_pt(-0.15 * loa, hb),
        p_pt(0.25 * loa, 0.72 * hb),
        p_pt(x_fwd, 0.02),
        p_pt(x_fwd, -0.02),
        p_pt(0.25 * loa, -0.72 * hb),
        p_pt(-0.15 * loa, -hb),
        p_pt(x_aft, -0.65 * hb),
    ]
    draw.polygon(plan_poly, outline=TEXT_WHITE, width=3)
    _draw_dim_arrow(draw, p_pt(-0.15 * loa, -hb), p_pt(-0.15 * loa, hb), f"BEAM = {beam:.2f} m", f_mono)

    # Plot pivots on side & plan
    for pname, p_gltf in (spec.get("pivots") or {}).items():
        xg, yg_up, zg_stbd = float(p_gltf[0]), float(p_gltf[1]), float(p_gltf[2])
        yb = -zg_stbd
        sx, sy = s_pt(xg, yg_up)
        if side_inner[0] < sx < side_inner[2] and side_inner[1] < sy < side_inner[3]:
            draw.ellipse([sx - 5, sy - 5, sx + 5, sy + 5], outline=MAGENTA_PIVOT, width=2)
            draw.text((sx + 8, sy - 8), pname.replace("Pivot_", ""), fill=MAGENTA_PIVOT, font=f_mono)
        pxp, pyp = p_pt(xg, yb)
        if plan_inner[0] < pxp < plan_inner[2] and plan_inner[1] < pyp < plan_inner[3]:
            draw.ellipse([pxp - 5, pyp - 5, pxp + 5, pyp + 5], outline=MAGENTA_PIVOT, width=2)

    # Transverse envelope (right top) including mast scale
    span_w_sec = max(beam * 1.4, float(spec.get("foilSpan") or beam) * 1.3, 3.0)
    span_h_sec = max(mast + draft + 2.0, 5.0)
    sec_scale = min((sec_inner[2] - sec_inner[0]) / span_w_sec, (sec_inner[3] - sec_inner[1]) / span_h_sec)
    scx = 0.5 * (sec_inner[0] + sec_inner[2])
    scz = sec_inner[3] - (draft + 1.0) * sec_scale

    def t_pt(y: float, z: float) -> tuple[float, float]:
        return (scx + y * sec_scale, scz - z * sec_scale)

    _draw_dashed_line(draw, (sec_inner[0], scz), (sec_inner[2], scz), CYAN_WL, width=2)
    _draw_dashed_line(draw, (scx, sec_inner[1]), (scx, sec_inner[3]), AMBER_CL, width=1)
    draw.rectangle([t_pt(-hb, z_top), t_pt(hb, z_bot)], outline=TEXT_WHITE, width=2)
    draw.line([t_pt(0.0, z_top), t_pt(0.0, mast)], fill=(200, 225, 255), width=3)
    draw.line([t_pt(0.0, 0.0), t_pt(0.0, -draft)], fill=CYAN_WL, width=3)
    _draw_dim_arrow(draw, t_pt(hb + 0.4, 0.0), t_pt(hb + 0.4, mast), f"Mast {mast:.2f}m", f_mono)
    _draw_dim_arrow(draw, t_pt(-hb, z_bot - 0.4), t_pt(hb, z_bot - 0.4), f"Beam {beam:.2f}m", f_mono)

    # Design Notes block (right bottom)
    nx, ny = notes_inner[0] + 16, notes_inner[1] + 16
    for k, v in (spec.get("designNotes") or {}).items():
        draw.text((nx, ny), f"[{k.upper()}]", fill=CYAN_WL, font=f_title)
        ny += 24
        words = str(v).split()
        line = ""
        for w in words:
            test = (line + " " + w).strip()
            if len(test) > 74:
                draw.text((nx + 10, ny), line, fill=TEXT_WHITE, font=f_small)
                ny += 20
                line = w
            else:
                line = test
        if line:
            draw.text((nx + 10, ny), line, fill=TEXT_WHITE, font=f_small)
            ny += 26
        ny += 4

    out_p = Path(out_png)
    out_p.parent.mkdir(parents=True, exist_ok=True)
    img.save(out_p, optimize=True)
    return out_p


def _paste_ortho_view(
    canvas: Image.Image,
    draw: ImageDraw.ImageDraw,
    rect: tuple[int, int, int, int],
    view_path: Path,
    vmeta: dict[str, Any] | None,
    res_x: int,
    res_y: int,
    spec: dict[str, Any],
    show_wl: bool = True,
    show_cl_x: bool = True,
    show_cl_y: bool = False,
    show_pivots: bool = True,
) -> tuple[Any, Any]:
    """Composite a Blender ortho render over a pixel-accurate metric drafting grid + annotations."""
    x0, y0, x1, y1 = rect
    pw, ph = x1 - x0, y1 - y0
    f_mono = _load_font(FONT_CANDIDATES_MONO, 13)

    if not view_path.is_file() or not vmeta:
        draw.text((x0 + 20, y0 + 20), f"Missing view: {view_path.name}", fill=AMBER_WARN, font=f_mono)
        return None, None

    scale = min(pw / max(res_x, 1), ph / max(res_y, 1))
    nw, nh = max(1, int(round(res_x * scale))), max(1, int(round(res_y * scale)))
    ox = x0 + (pw - nw) // 2
    oy = y0 + (ph - nh) // 2

    center = np.asarray(vmeta["center"], dtype=float)
    right = np.asarray(vmeta["right"], dtype=float)
    up = np.asarray(vmeta["up"], dtype=float)
    ortho_scale = float(vmeta["ortho_scale"])
    px_per_m = (res_x / ortho_scale) * scale

    def world_to_px(pt3: np.ndarray) -> tuple[float, float]:
        d = pt3 - center
        dx = float(np.dot(d, right))
        dy = float(np.dot(d, up))
        return (ox + nw * 0.5 + dx * px_per_m, oy + nh * 0.5 - dy * px_per_m)

    # Metric grid spacing based on ortho_scale
    step = 0.5 if ortho_scale <= 6.0 else (1.0 if ortho_scale <= 18.0 else 2.0)
    # Draw metric grid along view right/up directions
    origin_px = world_to_px(np.zeros(3))
    max_r = int(math.ceil(ortho_scale / step)) + 2
    for k in range(-max_r, max_r + 1):
        val = k * step
        gx = origin_px[0] + val * px_per_m
        if x0 < gx < x1:
            col = GRID_MAJOR if k % 2 == 0 else GRID_MINOR
            draw.line([(gx, y0), (gx, y1)], fill=col, width=1)
        gy = origin_px[1] - val * px_per_m
        if y0 < gy < y1:
            col = GRID_MAJOR if k % 2 == 0 else GRID_MINOR
            draw.line([(x0, gy), (x1, gy)], fill=col, width=1)

    # Composite Blender render (RGBA transparent or RGB)
    src_im = Image.open(view_path).convert("RGBA").resize((nw, nh), Image.Resampling.LANCZOS)
    canvas.paste(src_im, (ox, oy), src_im)

    # Overlay Waterline Z=0 & Centerlines
    if show_wl:
        wy = origin_px[1]
        if y0 < wy < y1:
            _draw_dashed_line(draw, (x0 + 4, wy), (x1 - 4, wy), CYAN_WL, width=2)
            draw.text((x0 + 8, wy - 16), "Z=0 WL", fill=CYAN_WL, font=f_mono)
    if show_cl_x:
        mx = origin_px[0]
        if x0 < mx < x1:
            _draw_dashed_line(draw, (mx, y0 + 4), (mx, y1 - 4), AMBER_CL, width=1, dash=10, gap=6)
            draw.text((mx + 4, y0 + 4), "X=0", fill=AMBER_CL, font=f_mono)
    if show_cl_y:
        cy = origin_px[1]
        if y0 < cy < y1:
            _draw_dashed_line(draw, (x0 + 4, cy), (x1 - 4, cy), AMBER_CL, width=2, dash=12, gap=6)
            draw.text((x0 + 8, cy - 16), "Y=0 CL", fill=AMBER_CL, font=f_mono)

    if show_pivots:
        placed_labels: list[tuple[float, float]] = []
        for pname, p_gltf in (spec.get("pivots") or {}).items():
            pb = np.array([float(p_gltf[0]), -float(p_gltf[2]), float(p_gltf[1])], dtype=float)
            px, py = world_to_px(pb)
            if x0 + 6 < px < x1 - 6 and y0 + 6 < py < y1 - 6:
                draw.line([(px - 6, py), (px + 6, py)], fill=MAGENTA_PIVOT, width=2)
                draw.line([(px, py - 6), (px, py + 6)], fill=MAGENTA_PIVOT, width=2)
                draw.ellipse([px - 4, py - 4, px + 4, py + 4], outline=MAGENTA_PIVOT, width=1)
                ly = py - 7
                while any(abs(px - ox_l) < 85 and abs(ly - oy_l) < 14 for ox_l, oy_l in placed_labels):
                    ly += 14
                placed_labels.append((px, ly))
                draw.text((px + 7, ly), pname.replace("Pivot_", ""), fill=MAGENTA_PIVOT, font=f_mono)

    return world_to_px, px_per_m


def _draw_body_plan(
    draw: ImageDraw.ImageDraw,
    rect: tuple[int, int, int, int],
    slices: list[dict[str, Any]],
    font_mono: Any,
) -> None:
    """Render Naval Architecture Body Plan from 9 cross-section station slices."""
    x0, y0, x1, y1 = rect
    all_pts = [pt for sl in slices for poly in sl.get("polylines", []) for pt in poly]
    if not all_pts:
        draw.text((x0 + 16, y0 + 16), "No cross-section slices available", fill=AMBER_WARN, font=font_mono)
        return

    arr = np.asarray(all_pts, dtype=float)
    max_half_y = max(float(np.abs(arr[:, 0]).max()), 0.3)
    z_min, z_max = float(arr[:, 1].min()), float(arr[:, 1].max())
    z_span = max(z_max - z_min, 0.3)
    cx = 0.5 * (x0 + x1)
    scale = min((x1 - x0) * 0.86 / (2.0 * max_half_y), (y1 - y0) * 0.80 / z_span)
    cz = y1 - (y1 - y0) * 0.14 + z_min * scale

    def b_pt(y: float, z: float) -> tuple[float, float]:
        return (cx + y * scale, cz - z * scale)

    # Grid + centerline + waterline
    _draw_dashed_line(draw, (cx, y0 + 8), (cx, y1 - 8), AMBER_CL, width=2, dash=10, gap=6)
    wl_y = cz
    if y0 < wl_y < y1:
        _draw_dashed_line(draw, (x0 + 10, wl_y), (x1 - 10, wl_y), CYAN_WL, width=2)
        draw.text((x0 + 12, wl_y - 16), "WL Z=0", fill=CYAN_WL, font=font_mono)

    draw.text((x0 + 12, y0 + 8), "AFT STATIONS (-X)", fill=CYAN_WL, font=font_mono)
    draw.text((cx + 14, y0 + 8), "FWD STATIONS (+X)", fill=TEXT_WHITE, font=font_mono)

    for sl in slices:
        u = float(sl.get("u", 0.0))
        is_mid = abs(u) < 0.05
        is_fwd = u >= 0.0
        col = (253, 224, 71) if is_mid else (TEXT_WHITE if is_fwd else CYAN_WL)
        width = 3 if is_mid else 2

        for poly in sl.get("polylines", []):
            if len(poly) < 2:
                continue
            # Filter/split points onto left half (aft: y <= 0) or right half (fwd: y >= 0)
            pts_side: list[tuple[float, float]] = []
            for y, z in poly:
                if is_mid or (is_fwd and y >= -0.02) or ((not is_fwd) and y <= 0.02):
                    pts_side.append(b_pt(y, z))
                elif len(pts_side) >= 2:
                    draw.line(pts_side, fill=col, width=width)
                    pts_side = []
            if len(pts_side) >= 2:
                draw.line(pts_side, fill=col, width=width)


def generate_model_blueprint(
    spec: dict[str, Any],
    inspection: dict[str, Any],
    render_dir: Path | str,
    out_png: Path | str,
    iteration: int = 0,
) -> Path:
    """Composite Blender orthographic renders, measured 3D Body Plan, and QA block into model_blueprint.png."""
    rdir = Path(render_dir)
    rmeta_p = rdir / "render_meta.json"
    rmeta = read_json(rmeta_p) if rmeta_p.is_file() else {"res_x": 960, "res_y": 720, "views": {}}
    res_x = int(rmeta.get("res_x", 960))
    res_y = int(rmeta.get("res_y", 720))
    views_meta = rmeta.get("views") or {}

    W, H = 2400, 1600
    img = Image.new("RGB", (W, H), BG_CANVAS)
    draw = ImageDraw.Draw(img)

    f_hdr = _load_font(FONT_CANDIDATES_BOLD, 28)
    f_title = _load_font(FONT_CANDIDATES_BOLD, 17)
    f_mono = _load_font(FONT_CANDIDATES_MONO, 14)
    f_small = _load_font(FONT_CANDIDATES_REG, 14)

    # Top title banner
    draw.rectangle([16, 16, W - 16, H - 16], outline=BORDER_PANEL, width=3)
    draw.rectangle([16, 16, W - 16, 84], fill=(13, 36, 66), outline=BORDER_PANEL, width=2)
    name_up = str(spec.get("name", spec.get("slug", "BOAT"))).upper()
    draw.text((34, 30), f"MEASURED 3D NAVAL BLUEPRINT  //  {name_up}  [ITERATION {iteration}]", fill=TEXT_WHITE, font=f_hdr)

    meas = inspection.get("measured") or {}
    sym = inspection.get("symmetry") or {}
    topo = inspection.get("topology") or {}
    dim_audit = inspection.get("dimension_audit") or {}
    overall_ok = bool(dim_audit.get("passed", True)) and sym.get("status") != "FAIL" and not topo.get("inverted_objects")
    badge_col = GREEN_PASS if overall_ok else RED_FAIL
    badge_txt = "DIM/TOPO PASS" if overall_ok else "NEEDS FIXES"
    draw.rectangle([W - 250, 28, W - 36, 72], fill=badge_col)
    draw.text((W - 228, 39), badge_txt, fill=(8, 16, 26), font=f_title)

    # Panel rects
    side_in = _panel_box(draw, (32, 98, 1520, 820), "SIDE PROFILE (+X BOW RIGHT, STARBOARD SIDE, Z=0 WATERLINE)", f_title)
    top_in = _panel_box(draw, (32, 836, 1520, 1568), "PLAN / DECK VIEW (+X BOW RIGHT, +Y PORT TOP)", f_title)
    bow_stern_in = _panel_box(draw, (1536, 98, 2368, 520), "BOW (LEFT)  &  STERN (RIGHT) ORTHOGRAPHIC VIEWS", f_title)
    body_in = _panel_box(draw, (1536, 536, 2368, 1020), "NAVAL BODY PLAN (9 CROSS-SECTION SLICES)", f_title)
    qa_in = _panel_box(draw, (1536, 1036, 2368, 1568), "TOLERANCE & TOPOLOGY AUDIT + 3/4 VIEW", f_title)

    # 1. Side & Top views
    w2p_side, _ = _paste_ortho_view(
        img, draw, side_in, rdir / "side.png", views_meta.get("side"), res_x, res_y, spec,
        show_wl=True, show_cl_x=True, show_cl_y=False, show_pivots=True,
    )
    if w2p_side and inspection.get("bounds", {}).get("hull"):
        hbb = inspection["bounds"]["hull"]
        nbb = inspection.get("bounds", {}).get("non_rig") or hbb
        x_lo, x_hi = hbb["min"][0], hbb["max"][0]
        z_hi = hbb["max"][2]
        z_draft = nbb["min"][2]
        p_a = w2p_side(np.array([x_lo, 0.0, z_hi + 0.35]))
        p_b = w2p_side(np.array([x_hi, 0.0, z_hi + 0.35]))
        _draw_dim_arrow(draw, p_a, p_b, f"LOA {meas.get('loa', 0):.2f}m", f_mono)
        p_d0 = w2p_side(np.array([x_hi + 0.35, 0.0, 0.0]))
        p_d1 = w2p_side(np.array([x_hi + 0.35, 0.0, z_draft]))
        if abs(z_draft) > 0.05:
            _draw_dim_arrow(draw, p_d0, p_d1, f"Draft {meas.get('draft', 0):.2f}m", f_mono)

    w2p_top, _ = _paste_ortho_view(
        img, draw, top_in, rdir / "top.png", views_meta.get("top"), res_x, res_y, spec,
        show_wl=False, show_cl_x=True, show_cl_y=True, show_pivots=True,
    )
    if w2p_top and inspection.get("bounds", {}).get("hull_deck"):
        hdbb = inspection["bounds"]["hull_deck"]
        y_lo, y_hi = hdbb["min"][1], hdbb["max"][1]
        x_mid = 0.5 * (hdbb["min"][0] + hdbb["max"][0])
        _draw_dim_arrow(
            draw,
            w2p_top(np.array([x_mid, y_lo, 0.0])),
            w2p_top(np.array([x_mid, y_hi, 0.0])),
            f"Beam {meas.get('beam', 0):.2f}m",
            f_mono,
        )

    # 2. Bow & Stern side-by-side
    bx_mid = (bow_stern_in[0] + bow_stern_in[2]) // 2
    draw.line([(bx_mid, bow_stern_in[1]), (bx_mid, bow_stern_in[3])], fill=BORDER_PANEL, width=1)
    _paste_ortho_view(
        img, draw, (bow_stern_in[0], bow_stern_in[1], bx_mid - 2, bow_stern_in[3]),
        rdir / "bow.png", views_meta.get("bow"), res_x, res_y, spec,
        show_wl=True, show_cl_x=False, show_cl_y=False, show_pivots=False,
    )
    _paste_ortho_view(
        img, draw, (bx_mid + 2, bow_stern_in[1], bow_stern_in[2], bow_stern_in[3]),
        rdir / "stern.png", views_meta.get("stern"), res_x, res_y, spec,
        show_wl=True, show_cl_x=False, show_cl_y=False, show_pivots=False,
    )

    # 3. Body plan from 9 cross sections
    _draw_body_plan(draw, body_in, inspection.get("cross_sections") or [], f_mono)

    # 4. QA Title Block + ISO thumbnail
    qx, qy = qa_in[0] + 12, qa_in[1] + 10
    draw.text((qx, qy), "METRIC          TARGET    ACTUAL    DELTA", fill=TEXT_MUTED, font=f_mono)
    qy += 24
    checks = dim_audit.get("checks") or {}
    for k, chk in checks.items():
        st = chk["status"]
        scol = GREEN_PASS if st == "PASS" else (AMBER_WARN if st == "WARN" else RED_FAIL)
        row_txt = f"{k:<14} {chk['target']:>7.2f}m  {chk['actual']:>7.2f}m  {chk['delta_pct']:>5.1f}% [{st}]"
        draw.text((qx, qy), row_txt, fill=scol, font=f_mono)
        qy += 22

    qy += 10
    sym_col = GREEN_PASS if sym.get("status") == "PASS" else (AMBER_WARN if sym.get("status") == "WARN" else RED_FAIL)
    draw.text((qx, qy), f"Symmetry RMS:  {sym.get('rms_m', 0):.4f} m  [{sym.get('status', '?')}]", fill=sym_col, font=f_mono)
    qy += 22
    draw.text((qx, qy), f"Triangles:     {topo.get('total_tris', 0):,}  ({inspection.get('object_counts', {}).get('total_meshes', 0)} objs)", fill=TEXT_WHITE, font=f_mono)
    qy += 22
    nm = topo.get("non_manifold_edges", 0)
    inv = len(topo.get("inverted_objects", []))
    draw.text((qx, qy), f"Non-manifold:  {nm}   Inverted: {inv}", fill=GREEN_PASS if inv == 0 else RED_FAIL, font=f_mono)
    qy += 22
    miss_piv = inspection.get("pivots", {}).get("missing", [])
    draw.text((qx, qy), f"Pivots:        {'ALL PRESENT' if not miss_piv else 'MISSING ' + ','.join(miss_piv)}", fill=GREEN_PASS if not miss_piv else RED_FAIL, font=f_mono)
    qy += 22
    curves = inspection.get("longitudinal_curves") or {}
    draw.text(
        (qx, qy),
        f"Sheer drop: {curves.get('sheer_drop_m', 0):.3f}m | Rocker bow/stern: {curves.get('rocker_bow_m', 0):.2f}/{curves.get('rocker_stern_m', 0):.2f}m",
        fill=TEXT_MUTED,
        font=f_mono,
    )

    # ISO thumbnail in bottom-right corner of QA block
    iso_p = rdir / "iso_bow.png"
    if iso_p.is_file():
        tw, th = 280, 210
        tx0, ty0 = qa_in[2] - tw - 10, qa_in[3] - th - 10
        draw.rectangle([tx0 - 2, ty0 - 2, tx0 + tw + 2, ty0 + th + 2], fill=(16, 40, 70), outline=BORDER_PANEL, width=1)
        iso_im = Image.open(iso_p).convert("RGBA").resize((tw, th), Image.Resampling.LANCZOS)
        img.paste(iso_im, (tx0, ty0), iso_im)

    out_p = Path(out_png)
    out_p.parent.mkdir(parents=True, exist_ok=True)
    img.save(out_p, optimize=True)
    return out_p
