"""Reference comparison & silhouette diff overlay engine (comparison_board.png + overlay_*.png + comparison.json)."""
from __future__ import annotations

from pathlib import Path
from typing import Any

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

from bp_common import read_json, write_json
from bp_spec import build_refs_manifest

ROLE_TO_VIEW = {
    "side": "side",
    "top": "top",
    "bow": "bow",
    "stern": "stern",
    "bow_quarter": "iso_bow",
    "stern_quarter": "iso_stern",
    "iso_bow": "iso_bow",
    "detail": "iso_bow",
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


def run_comparison(refs_dir: Path, renders_dir: Path, out_dir: Path) -> dict[str, Any]:
    out_dir.mkdir(parents=True, exist_ok=True)
    manifest = build_refs_manifest(refs_dir)
    refs = manifest.get("references") or []

    f_hdr = _load_font(22)
    f_sub = _load_font(15)
    pairs_report: list[dict[str, Any]] = []

    if not refs:
        board = Image.new("RGB", (1400, 320), (14, 24, 38))
        d = ImageDraw.Draw(board)
        d.text((40, 40), "NO REFERENCE PHOTOS IN WORKSPACE/REFS", fill=(250, 200, 90), font=f_hdr)
        d.text((40, 90), "Add reference photos to workspace/<slug>/refs/ or pass --refs when initializing.", fill=(210, 225, 240), font=f_sub)
        board.save(out_dir / "comparison_board.png", optimize=True)
        res = {"pairs": [], "board": str(out_dir / "comparison_board.png")}
        write_json(out_dir.parent / "comparison.json", res)
        return res

    col_w = 720
    row_h = 470
    hdr_h = 64
    board_w = col_w * 3 + 48
    board_h = hdr_h + len(refs) * (row_h + 24) + 24
    board = Image.new("RGB", (board_w, board_h), (12, 20, 34))
    draw = ImageDraw.Draw(board)
    draw.rectangle([0, 0, board_w, hdr_h], fill=(18, 36, 62))
    draw.text((24, 18), "REFERENCE COMPARISON BOARD  (GREEN=MATCH | RED=MODEL OVERHANG | CYAN=MISSING VS REF)", fill=(240, 246, 255), font=f_hdr)

    for idx, r in enumerate(refs[:6]):
        ref_path = refs_dir / r["filename"]
        role = r.get("role", "iso_bow")
        view_name = ROLE_TO_VIEW.get(role, "iso_bow")
        render_path = renders_dir / f"{view_name}.png"
        if not render_path.is_file():
            render_path = renders_dir / "iso_bow.png"
        if not render_path.is_file():
            pngs = sorted(renders_dir.glob("*.png"))
            if not pngs:
                raise FileNotFoundError(f"No rendered PNGs found in {renders_dir}")
            render_path = pngs[0]

        ov_path = out_dir / f"overlay_{ref_path.stem}.png"
        metrics = compare_pair(ref_path, render_path, role, ov_path)
        pairs_report.append(metrics)

        y0 = hdr_h + 16 + idx * (row_h + 24)
        # Render card row
        tiles = [
            (f"REAL REF: {ref_path.name} [{role}]", Image.open(ref_path).convert("RGB")),
            (f"BLENDER RENDER: {render_path.name}", Image.open(render_path).convert("RGBA")),
            (f"OVERLAY (IoU {metrics['silhouette_iou']:.2f} | AR err {metrics['aspect_ratio_err_pct']:.1f}%)", Image.open(ov_path).convert("RGB")),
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
    summary = {
        "board": str(board_path),
        "pairs": pairs_report,
        "mean_iou": round(float(np.mean([p["silhouette_iou"] for p in pairs_report])), 3) if pairs_report else 0.0,
    }
    write_json(out_dir.parent / "comparison.json", summary)
    return summary
