"""Reference comparison: photo silhouette diffs + true-scale official-drawing overlays.

Photo pairs keep the legacy bbox-fit IoU (shape only). Drawing pairs
(role drawing_side/drawing_plan with a manifest calibration block, see
bp_spec.drawing_calibration) are overlaid at calibrated true scale: the model
ortho render is scaled by render_meta px_per_m to the drawing px_per_m and
aligned on the calibrated origin (waterline/centreline + station), never
auto-fit into the drawing bounding box, so scale error stays visible.
Outputs comparison_board.png + overlay_*.png + comparison.json.
"""
from __future__ import annotations

import json
from pathlib import Path
from typing import Any

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

from bp_common import read_json, write_json
from bp_spec import DRAWING_ROLES, build_refs_manifest, drawing_calibration

ROLE_TO_VIEW = {
    "side": "side",
    "top": "top",
    "bow": "bow",
    "stern": "stern",
    "bow_quarter": "iso_bow",
    "stern_quarter": "iso_stern",
    "iso_bow": "iso_bow",
    "detail": "iso_bow",
    "drawing_side": "side_full",
    "drawing_plan": "top_full",
    "owner_photos": "iso_bow",
    "manual": "iso_bow",
}

def _load_font(size: int) -> Any:
    for p in (
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf",
        "C:/Windows/Fonts/arialbd.ttf",
    ):
        if Path(p).is_file():
            try:
                return ImageFont.truetype(p, size)
            except Exception:
                pass
    return ImageFont.load_default()


def _model_mask_and_edges(render_path: Path) -> tuple[np.ndarray, np.ndarray, Image.Image]:
    im = Image.open(render_path).convert("RGBA")
    arr = np.asarray(im, dtype=np.float32)
    alpha = arr[:, :, 3]
    if alpha.min() < 245:
        mask = alpha > 128.0
    else:
        border = np.vstack([arr[0, :, :3], arr[-1, :, :3], arr[:, 0, :3], arr[:, -1, :3]])
        bg = np.median(border, axis=0)
        dist = np.linalg.norm(arr[:, :, :3] - bg[None, None, :], axis=2)
        mask = dist > 20.0

    # Clean edges from alpha/luminance Sobel
    gray = np.asarray(im.convert("L"), dtype=np.float32)
    gx = np.abs(np.diff(gray, axis=1, prepend=gray[:, :1]))
    gy = np.abs(np.diff(gray, axis=0, prepend=gray[:1, :]))
    mgx = np.abs(np.diff(mask.astype(np.float32), axis=1, prepend=0))
    mgy = np.abs(np.diff(mask.astype(np.float32), axis=0, prepend=0))
    edges = ((gx + gy) > 36.0) | ((mgx + mgy) > 0.5)
    return mask, edges, im


def _ref_fg_mask(ref_rgb: np.ndarray) -> tuple[np.ndarray, float]:
    """Estimate foreground mask from a real photo or render against its border background."""
    h, w, _ = ref_rgb.shape
    # Row-wise border baseline helps separate boats against gradient sky/sea backgrounds
    left_edge = ref_rgb[:, : max(4, w // 32), :]
    right_edge = ref_rgb[:, -max(4, w // 32) :, :]
    top_edge = ref_rgb[: max(4, h // 32), :, :]
    row_bg = 0.5 * (np.median(left_edge, axis=1, keepdims=True) + np.median(right_edge, axis=1, keepdims=True))
    dist_row = np.linalg.norm(ref_rgb - row_bg, axis=2)
    global_bg = np.median(np.vstack([top_edge.reshape(-1, 3), left_edge.reshape(-1, 3), right_edge.reshape(-1, 3)]), axis=0)
    dist_glob = np.linalg.norm(ref_rgb - global_bg[None, None, :], axis=2)
    dist = np.minimum(dist_row, dist_glob)
    thresh = max(24.0, float(np.percentile(dist, 42)) * 1.45)
    mask = dist > thresh
    fg_frac = float(mask.mean())
    conf = 1.0 if 0.04 < fg_frac < 0.72 else 0.35
    return mask, conf


def _bbox_of_mask(mask: np.ndarray) -> tuple[int, int, int, int] | None:
    ys, xs = np.where(mask)
    if len(xs) < 10:
        return None
    return int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1


def compare_pair(ref_path: Path, render_path: Path, role: str, out_overlay_path: Path) -> dict[str, Any]:
    ref_im = Image.open(ref_path).convert("RGB")
    rw, rh = ref_im.size
    ref_arr = np.asarray(ref_im, dtype=np.float32)
    ref_mask, ref_conf = _ref_fg_mask(ref_arr)

    mod_mask, mod_edges, mod_rgba = _model_mask_and_edges(render_path)
    rbox = _bbox_of_mask(ref_mask)
    mbox = _bbox_of_mask(mod_mask)

    iou = 0.0
    ar_ref = 1.0
    ar_mod = 1.0
    ar_err_pct = 0.0

    # Prepare visual overlay canvas at standardized width 760
    cw = 760
    ch = max(260, int(round(cw * (rh / max(rw, 1)))))
    base_ref = ref_im.resize((cw, ch), Image.Resampling.LANCZOS)
    overlay_arr = (np.asarray(base_ref, dtype=np.float32) * 0.45).copy()

    if rbox and mbox:
        rx0, ry0, rx1, ry1 = rbox
        mx0, my0, mx1, my1 = mbox
        ar_ref = (rx1 - rx0) / max(ry1 - ry0, 1)
        ar_mod = (mx1 - mx0) / max(my1 - my0, 1)
        ar_err_pct = 100.0 * abs(ar_mod - ar_ref) / max(ar_ref, 1e-5)

        # Rescale tight ref & model masks to canvas
        rm_crop = Image.fromarray((ref_mask[ry0:ry1, rx0:rx1] * 255).astype(np.uint8)).resize(
            (int((rx1 - rx0) * cw / rw), int((ry1 - ry0) * ch / rh)),
            Image.Resampling.NEAREST,
        )
        # Fit model mask inside reference bounding box preserving model aspect ratio, centered horizontally & bottom-aligned
        box_w = max(8, rm_crop.width)
        box_h = max(8, rm_crop.height)
        m_crop_im = Image.fromarray((mod_mask[my0:my1, mx0:mx1] * 255).astype(np.uint8))
        e_crop_im = Image.fromarray((mod_edges[my0:my1, mx0:mx1] * 255).astype(np.uint8))
        scale_fit = min(box_w / max(m_crop_im.width, 1), box_h / max(m_crop_im.height, 1))
        mw_fit = max(4, int(round(m_crop_im.width * scale_fit)))
        mh_fit = max(4, int(round(m_crop_im.height * scale_fit)))
        m_fit = m_crop_im.resize((mw_fit, mh_fit), Image.Resampling.NEAREST)
        e_fit = e_crop_im.resize((mw_fit, mh_fit), Image.Resampling.NEAREST)

        ref_canvas_mask = np.zeros((ch, cw), dtype=bool)
        mod_canvas_mask = np.zeros((ch, cw), dtype=bool)
        edge_canvas_mask = np.zeros((ch, cw), dtype=bool)

        ox_ref = int(round(rx0 * cw / rw))
        oy_ref = int(round(ry0 * ch / rh))
        ref_canvas_mask[oy_ref : oy_ref + rm_crop.height, ox_ref : ox_ref + rm_crop.width] = np.asarray(rm_crop) > 127

        ox_mod = ox_ref + (box_w - mw_fit) // 2
        oy_mod = oy_ref + (box_h - mh_fit)
        x_end = min(cw, ox_mod + mw_fit)
        y_end = min(ch, oy_mod + mh_fit)
        ox_mod_c = max(0, ox_mod)
        oy_mod_c = max(0, oy_mod)
        mod_arr = np.asarray(m_fit) > 127
        edge_arr = np.asarray(e_fit) > 127
        mod_canvas_mask[oy_mod_c:y_end, ox_mod_c:x_end] = mod_arr[: y_end - oy_mod_c, : x_end - ox_mod_c]
        edge_canvas_mask[oy_mod_c:y_end, ox_mod_c:x_end] = edge_arr[: y_end - oy_mod_c, : x_end - ox_mod_c]

        inter = np.logical_and(ref_canvas_mask, mod_canvas_mask).sum()
        union = np.logical_or(ref_canvas_mask, mod_canvas_mask).sum()
        iou = float(inter / max(union, 1))

        only_mod = np.logical_and(mod_canvas_mask, ~ref_canvas_mask)
        only_ref = np.logical_and(ref_canvas_mask, ~mod_canvas_mask)
        both = np.logical_and(mod_canvas_mask, ref_canvas_mask)

        overlay_arr[both] = overlay_arr[both] * 0.55 + np.array([20.0, 210.0, 120.0]) * 0.45
        overlay_arr[only_mod] = overlay_arr[only_mod] * 0.45 + np.array([255.0, 75.0, 75.0]) * 0.55
        overlay_arr[only_ref] = overlay_arr[only_ref] * 0.45 + np.array([50.0, 195.0, 255.0]) * 0.55
        overlay_arr[edge_canvas_mask] = np.array([250.0, 250.0, 90.0])

    ov_img = Image.fromarray(np.clip(overlay_arr, 0, 255).astype(np.uint8))
    out_overlay_path.parent.mkdir(parents=True, exist_ok=True)
    ov_img.save(out_overlay_path, optimize=True)

    return {
        "kind": "photo",
        "status": "ok",
        "ref_file": ref_path.name,
        "role": role,
        "matched_render": render_path.name,
        "overlay_file": out_overlay_path.name,
        "silhouette_iou": round(iou, 3),
        "aspect_ratio_ref": round(ar_ref, 3),
        "aspect_ratio_model": round(ar_mod, 3),
        "aspect_ratio_err_pct": round(ar_err_pct, 2),
        "ref_segmentation_confidence": round(ref_conf, 2),
    }



def _largest_component(mask: np.ndarray) -> np.ndarray:
    if mask.sum() < 10:
        return mask
    try:
        from scipy import ndimage  # optional; present on the audit VM

        labels, n = ndimage.label(mask)
        if n <= 1:
            return mask
        counts = np.bincount(labels.ravel())
        counts[0] = 0
        return labels == int(np.argmax(counts))
    except Exception:
        return mask


def _drawing_silhouette(ref_im: Image.Image, cal: dict[str, Any]) -> np.ndarray:
    """Filled silhouette from a line drawing / illustration.

    A manifest silhouette_polygon_px wins. Otherwise dark/coloured linework is
    thresholded against the border background, dilated to close gaps, flood-
    filled from the borders, and the enclosed interior plus linework is kept
    (largest component only, so dimension text does not become hull).
    """
    w, h = ref_im.size
    poly = cal.get("silhouette_polygon_px")
    if isinstance(poly, list) and len(poly) >= 3:
        canvas = Image.new("L", (w, h), 0)
        ImageDraw.Draw(canvas).polygon([(float(x), float(y)) for x, y in poly], fill=255)
        return np.asarray(canvas) > 127

    arr = np.asarray(ref_im.convert("RGB"), dtype=np.float32)
    border = np.vstack([arr[0], arr[-1], arr[:, 0], arr[:, -1]])
    bg = np.median(border, axis=0)
    dist = np.linalg.norm(arr - bg[None, None, :], axis=2)
    line = dist > max(30.0, float(np.percentile(dist, 90)) * 0.35)
    if line.mean() > 0.45:  # filled illustration, not line art
        return _largest_component(line)

    dilate = 5 if min(w, h) > 700 else 3
    line_im = Image.fromarray((line * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(dilate))
    # PIL floodfill is a no-op on mode "L" here; use RGB.
    flood = Image.fromarray(
        np.where(np.asarray(line_im)[:, :, None] > 127, 0, 255).astype(np.uint8).repeat(3, axis=2)
    )
    for xy in ((0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1), (w // 2, 0), (w // 2, h - 1)):
        if flood.getpixel(xy) == (255, 255, 255):
            ImageDraw.floodfill(flood, xy, (128, 128, 128), thresh=0)
    interior = np.asarray(flood)[:, :, 0] == 255
    return _largest_component((np.asarray(line_im) > 127) | interior)


def _paste_scaled_mask(
    shape: tuple[int, int],
    mask: np.ndarray,
    center_px: tuple[float, float],
    scale: float,
    flip_x: bool = False,
    flip_y: bool = False,
) -> np.ndarray:
    h, w = shape
    im = Image.fromarray((mask * 255).astype(np.uint8))
    nw = max(1, int(round(im.width * scale)))
    nh = max(1, int(round(im.height * scale)))
    im = im.resize((nw, nh), Image.Resampling.NEAREST)
    if flip_x:
        im = im.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    if flip_y:
        im = im.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    arr = np.asarray(im) > 127
    x0 = int(round(center_px[0] - nw / 2.0))
    y0 = int(round(center_px[1] - nh / 2.0))
    canvas = np.zeros((h, w), dtype=bool)
    sx0, sy0 = max(0, -x0), max(0, -y0)
    dx0, dy0 = max(0, x0), max(0, y0)
    dx1, dy1 = min(w, x0 + nw), min(h, y0 + nh)
    if dx1 > dx0 and dy1 > dy0:
        canvas[dy0:dy1, dx0:dx1] = arr[sy0 : sy0 + (dy1 - dy0), sx0 : sx0 + (dx1 - dx0)]
    return canvas


def compare_drawing_pair(
    ref_path: Path,
    render_path: Path,
    role: str,
    out_overlay_path: Path,
    entry: dict[str, Any] | None = None,
    render_meta: dict[str, Any] | None = None,
) -> dict[str, Any]:
    """True-scale overlay of an ortho render on a calibrated official drawing."""
    entry = entry or {}
    ref_im = Image.open(ref_path).convert("RGB")
    base: dict[str, Any] = {
        "kind": "drawing",
        "ref_file": ref_path.name,
        "role": role,
        "matched_render": render_path.name,
        "overlay_file": out_overlay_path.name,
        "silhouette_iou": None,
        "aspect_ratio_err_pct": None,
    }
    try:
        cal = drawing_calibration(entry)
    except ValueError as exc:
        cal = None
        base["calibration_error"] = str(exc)
    if cal is None:
        base["status"] = "calibration_missing"
        base["note"] = (
            "Add calibration {p1_px,p2_px,distance_m,origin_px|bow_x_px+waterline_y_px/centerline_y_px} "
            "to this ref in refs_manifest.json; drawing overlays are never auto-fit."
        )
        out_overlay_path.parent.mkdir(parents=True, exist_ok=True)
        ref_im.save(out_overlay_path, optimize=True)
        return base
    if not render_meta or not render_meta.get("px_per_m"):
        base["status"] = "render_meta_missing"
        base["note"] = "Re-render with render_views.py so render_meta.json records px_per_m/center."
        out_overlay_path.parent.mkdir(parents=True, exist_ok=True)
        ref_im.save(out_overlay_path, optimize=True)
        return base

    ppm_d = float(cal["px_per_m"])
    ppm_r = float(render_meta["px_per_m"])
    center = [float(v) for v in render_meta.get("center", [0.0, 0.0, 0.0])]
    is_plan = role == "drawing_plan"
    sx = -1.0 if str(cal.get("bow_direction", "right")).lower() == "left" else 1.0
    sy = -1.0 if str(cal.get("port_direction", "up")).lower() == "down" else 1.0

    draw_mask = _drawing_silhouette(ref_im, cal)
    mod_mask, _edges, _rgba = _model_mask_and_edges(render_path)
    dbox = _bbox_of_mask(draw_mask)
    mbox = _bbox_of_mask(mod_mask)
    if not dbox or not mbox:
        base["status"] = "empty_silhouette"
        out_overlay_path.parent.mkdir(parents=True, exist_ok=True)
        ref_im.save(out_overlay_path, optimize=True)
        return base

    # Calibrated origin: world (x=0, z=0 waterline) for side, (x=0, y=0) for plan.
    warnings: list[str] = []
    origin = cal.get("origin_px")
    if origin:
        origin_x, origin_y = float(origin[0]), float(origin[1])
        alignment = "origin_px"
    else:
        alignment = "bow+waterline"
        if cal.get("bow_x_px") is not None and cal.get("bow_world_x_m") is not None:
            origin_x = float(cal["bow_x_px"]) - sx * float(cal["bow_world_x_m"]) * ppm_d
        elif cal.get("bow_x_px") is not None:
            # Align bow tips; length error then shows at the stern. Scale is
            # still calibrated, so this is not bbox auto-fit.
            model_bow_x = center[0] + (mbox[2] - mod_mask.shape[1] / 2.0) / ppm_r
            origin_x = float(cal["bow_x_px"]) - sx * model_bow_x * ppm_d
            alignment = "bow_tip+waterline"
        else:
            origin_x = 0.5 * (dbox[0] + dbox[2]) - sx * center[0] * ppm_d
            alignment = "bbox_center_fallback"
            warnings.append("no origin_px/bow_x_px: x aligned on drawing bbox centre")
        if is_plan:
            origin_y = float(cal["centerline_y_px"]) if cal.get("centerline_y_px") is not None else 0.5 * (dbox[1] + dbox[3])
            if cal.get("centerline_y_px") is None:
                warnings.append("no centerline_y_px: y aligned on drawing bbox centre")
        else:
            origin_y = float(cal["waterline_y_px"]) if cal.get("waterline_y_px") is not None else float(dbox[3])
            if cal.get("waterline_y_px") is None:
                warnings.append("no waterline_y_px: y aligned on drawing silhouette bottom")

    if is_plan:
        center_px = (origin_x + sx * center[0] * ppm_d, origin_y - sy * center[1] * ppm_d)
    else:
        center_px = (origin_x + sx * center[0] * ppm_d, origin_y - center[2] * ppm_d)
    model_canvas = _paste_scaled_mask(
        draw_mask.shape, mod_mask, center_px, ppm_d / ppm_r,
        flip_x=sx < 0, flip_y=is_plan and sy < 0,
    )

    inter = np.logical_and(draw_mask, model_canvas).sum()
    union = np.logical_or(draw_mask, model_canvas).sum()
    iou = float(inter / max(union, 1))

    # Station extents in metres (sheer/keel for side, half-beam for plan).
    stations: list[dict[str, Any]] = []
    top_errs: list[float] = []
    bot_errs: list[float] = []
    for u in (-0.8, -0.6, -0.4, -0.2, 0.0, 0.2, 0.4, 0.6, 0.8):
        x_px = int(round(dbox[0] + (u + 1.0) / 2.0 * (dbox[2] - dbox[0])))
        if not (0 <= x_px < draw_mask.shape[1]):
            continue
        dcol = np.where(draw_mask[:, x_px])[0]
        mcol = np.where(model_canvas[:, x_px])[0]
        if len(dcol) == 0 or len(mcol) == 0:
            continue
        def _world_y(py: float) -> float:
            return (sy * (origin_y - py) / ppm_d) if is_plan else ((origin_y - py) / ppm_d)
        d_top, d_bot = _world_y(float(dcol.min())), _world_y(float(dcol.max()))
        m_top, m_bot = _world_y(float(mcol.min())), _world_y(float(mcol.max()))
        top_errs.append(abs(m_top - d_top))
        bot_errs.append(abs(m_bot - d_bot))
        stations.append({
            "u": u,
            "world_x_m": round(sx * (x_px - origin_x) / ppm_d, 3),
            "drawing_top_m": round(d_top, 3), "model_top_m": round(m_top, 3),
            "drawing_bottom_m": round(d_bot, 3), "model_bottom_m": round(m_bot, 3),
        })

    overlay_arr = (np.asarray(ref_im, dtype=np.float32) * 0.55).copy()
    both = np.logical_and(model_canvas, draw_mask)
    only_mod = np.logical_and(model_canvas, ~draw_mask)
    only_ref = np.logical_and(draw_mask, ~model_canvas)
    overlay_arr[both] = overlay_arr[both] * 0.5 + np.array([20.0, 210.0, 120.0]) * 0.5
    overlay_arr[only_mod] = overlay_arr[only_mod] * 0.4 + np.array([255.0, 75.0, 75.0]) * 0.6
    overlay_arr[only_ref] = overlay_arr[only_ref] * 0.4 + np.array([50.0, 195.0, 255.0]) * 0.6
    ov = Image.fromarray(np.clip(overlay_arr, 0, 255).astype(np.uint8))
    d = ImageDraw.Draw(ov)
    d.line([(0, origin_y), (ov.width, origin_y)], fill=(250, 220, 60), width=2)
    d.line([(origin_x, 0), (origin_x, ov.height)], fill=(250, 220, 60), width=1)
    for pt in (cal.get("p1_px"), cal.get("p2_px")):
        if pt:
            x, y = float(pt[0]), float(pt[1])
            d.line([(x - 8, y), (x + 8, y)], fill=(255, 60, 200), width=3)
            d.line([(x, y - 8), (x, y + 8)], fill=(255, 60, 200), width=3)
    out_overlay_path.parent.mkdir(parents=True, exist_ok=True)
    ov.save(out_overlay_path, optimize=True)

    draw_len_m = (dbox[2] - dbox[0]) / ppm_d
    model_len_m = (mbox[2] - mbox[0]) / ppm_r
    base.update({
        "status": "ok",
        "silhouette_iou": round(iou, 3),
        "alignment": alignment,
        "drawing_px_per_m": round(ppm_d, 3),
        "render_px_per_m": round(ppm_r, 3),
        "drawing_length_m": round(draw_len_m, 3),
        "model_length_m": round(model_len_m, 3),
        "length_err_pct": round(100.0 * (model_len_m - draw_len_m) / max(draw_len_m, 1e-5), 2),
        "stations": stations,
        "station_top_err_median_m": round(float(np.median(top_errs)), 4) if top_errs else None,
        "station_bottom_err_median_m": round(float(np.median(bot_errs)), 4) if bot_errs else None,
        "warnings": warnings,
    })
    return base


def run_comparison(
    refs_dir: Path,
    renders_dir: Path,
    out_dir: Path,
    max_refs: int = 8,
    spec: dict[str, Any] | None = None,
) -> dict[str, Any]:
    out_dir.mkdir(parents=True, exist_ok=True)
    manifest = build_refs_manifest(refs_dir)
    refs = manifest.get("references") or []
    # Drawings first: they are the gated evidence, photos are supporting.
    refs = sorted(refs, key=lambda r: 0 if r.get("role") in DRAWING_ROLES else 1)
    render_meta_all: dict[str, Any] = {}
    meta_path = renders_dir / "render_meta.json"
    if meta_path.is_file():
        try:
            render_meta_all = read_json(meta_path).get("views") or {}
        except Exception:
            render_meta_all = {}

    f_hdr = _load_font(22)
    f_sub = _load_font(15)
    pairs_report: list[dict[str, Any]] = []

    if not refs:
        board = Image.new("RGB", (1400, 320), (14, 24, 38))
        d = ImageDraw.Draw(board)
        d.text((40, 40), "NO REFERENCE PHOTOS IN WORKSPACE/REFS", fill=(250, 200, 90), font=f_hdr)
        d.text((40, 90), "Add reference photos to workspace/<slug>/refs/ or pass --refs when initializing.", fill=(210, 225, 240), font=f_sub)
        board.save(out_dir / "comparison_board.png", optimize=True)
        res = {"pairs": [], "board": str(out_dir / "comparison_board.png"), "mean_iou": 0.0,
               "drawing_pairs": [], "by_role": {}}
        write_json(out_dir.parent / "comparison.json", res)
        return res

    shown = refs[:max_refs]
    col_w = 720
    row_h = 470
    hdr_h = 64
    board_w = col_w * 3 + 48
    board_h = hdr_h + len(shown) * (row_h + 24) + 24
    board = Image.new("RGB", (board_w, board_h), (12, 20, 34))
    draw = ImageDraw.Draw(board)
    draw.rectangle([0, 0, board_w, hdr_h], fill=(18, 36, 62))
    draw.text((24, 18), "REFERENCE COMPARISON BOARD  (GREEN=MATCH | RED=MODEL OVERHANG | CYAN=MISSING VS REF)", fill=(240, 246, 255), font=f_hdr)

    for idx, r in enumerate(shown):
        ref_path = refs_dir / (r.get("filename") or r.get("file") or "")
        role = r.get("role", "iso_bow")
        cal_view = (r.get("calibration") or {}).get("view") if isinstance(r.get("calibration"), dict) else None
        view_name = cal_view or ROLE_TO_VIEW.get(role, "iso_bow")
        render_path = renders_dir / f"{view_name}.png"
        if not render_path.is_file() and role == "drawing_side":
            view_name, render_path = "side", renders_dir / "side.png"
        if not render_path.is_file() and role == "drawing_plan":
            view_name, render_path = "top", renders_dir / "top.png"
        if not render_path.is_file():
            view_name, render_path = "iso_bow", renders_dir / "iso_bow.png"
        if not render_path.is_file():
            pngs = sorted(renders_dir.glob("*.png"))
            if not pngs:
                raise FileNotFoundError(f"No rendered PNGs found in {renders_dir}")
            render_path = pngs[0]
            view_name = render_path.stem

        ov_path = out_dir / f"overlay_{ref_path.stem}.png"
        if role in DRAWING_ROLES:
            metrics = compare_drawing_pair(
                ref_path, render_path, role, ov_path,
                entry=r, render_meta=render_meta_all.get(view_name),
            )
        else:
            metrics = compare_pair(ref_path, render_path, role, ov_path)
        pairs_report.append(metrics)

        y0 = hdr_h + 16 + idx * (row_h + 24)
        iou = metrics.get("silhouette_iou")
        iou_txt = f"{iou:.2f}" if isinstance(iou, (int, float)) else str(metrics.get("status", "n/a"))
        tiles = [
            (f"REAL REF: {ref_path.name} [{role}]", Image.open(ref_path).convert("RGB")),
            (f"BLENDER RENDER: {render_path.name}", Image.open(render_path).convert("RGBA")),
            (f"OVERLAY (IoU {iou_txt})", Image.open(ov_path).convert("RGB")),
        ]
        for ci, (cap, tile_im) in enumerate(tiles):
            tx0 = 12 + ci * (col_w + 12)
            draw.rectangle([tx0, y0, tx0 + col_w, y0 + row_h], fill=(20, 32, 50), outline=(50, 82, 120), width=2)
            draw.text((tx0 + 12, y0 + 8), cap[:62], fill=(215, 232, 250), font=f_sub)
            max_iw, max_ih = col_w - 16, row_h - 44
            scale = min(max_iw / max(tile_im.width, 1), max_ih / max(tile_im.height, 1))
            nw = max(1, int(round(tile_im.width * scale)))
            nh = max(1, int(round(tile_im.height * scale)))
            resized = tile_im.resize((nw, nh), Image.Resampling.LANCZOS)
            px = tx0 + (col_w - nw) // 2
            py = y0 + 36 + (max_ih - nh) // 2
            if resized.mode == "RGBA":
                bg = Image.new("RGB", (nw, nh), (28, 42, 62))
                bg.paste(resized, (0, 0), resized)
                board.paste(bg, (px, py))
            else:
                board.paste(resized, (px, py))

    board_path = out_dir / "comparison_board.png"
    board.save(board_path, optimize=True)
    numeric = [p["silhouette_iou"] for p in pairs_report if isinstance(p.get("silhouette_iou"), (int, float))]
    by_role: dict[str, Any] = {}
    for p in pairs_report:
        slot = by_role.setdefault(p["role"], {"count": 0, "ious": []})
        slot["count"] += 1
        if isinstance(p.get("silhouette_iou"), (int, float)):
            slot["ious"].append(p["silhouette_iou"])
    for slot in by_role.values():
        ious = slot.pop("ious")
        slot["mean_iou"] = round(float(np.mean(ious)), 3) if ious else None
    drawing_pairs = [p for p in pairs_report if p.get("kind") == "drawing"]
    summary = {
        "board": str(board_path),
        "pairs": pairs_report,
        "mean_iou": round(float(np.mean(numeric)), 3) if numeric else 0.0,
        "by_role": by_role,
        "drawing_pairs": drawing_pairs,
        "drawing_mean_iou": (
            round(float(np.mean([p["silhouette_iou"] for p in drawing_pairs
                                 if isinstance(p.get("silhouette_iou"), (int, float))])), 3)
            if any(isinstance(p.get("silhouette_iou"), (int, float)) for p in drawing_pairs) else None
        ),
    }
    write_json(out_dir.parent / "comparison.json", summary)
    return summary
