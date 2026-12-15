"""Boat specification resolution & reference image gathering."""
from __future__ import annotations

import json
import re
import shutil
import urllib.parse
import urllib.request
from pathlib import Path
from typing import Any

from bp_common import SPECS_DIR, boat_workspace, log, read_json, slugify, write_json

UA = {"User-Agent": "foillab-boat-pipeline/1.0"}

DEFAULT_TOLERANCES = {
    "loa_pct": 3.0,
    "beam_pct": 4.0,
    "depth_pct": 8.0,
    "draft_pct": 6.0,
    "mast_pct": 5.0,
    "symmetry_rms_m": 0.03,
    "pivot_m": 0.02,
    "waterline_m": 0.02,
    "drawing_iou_min": 0.70,
}

DRAWING_ROLES = {"drawing_side", "drawing_plan"}

_UNITS = {"Q11573": 1.0, "Q174728": 0.01, "Q174789": 0.001, "Q3710": 0.3048, "Q218593": 0.0254}
_WD_PROPS = {"loa": "P2043", "beam": "P2261", "draft": "P2262", "height": "P2048"}

_IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".webp"}


def _http_get(url: str, timeout: int = 20, raw: bool = False) -> Any:
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        data = resp.read()
    return data if raw else json.loads(data.decode("utf-8", "replace"))


def _wd_quantity(claims: dict[str, Any], prop: str) -> float | None:
    for c in claims.get(prop, []):
        v = (c.get("mainsnak", {}).get("datavalue") or {}).get("value") or {}
        unit = str(v.get("unit", "")).rsplit("/", 1)[-1]
        if "amount" in v and unit in _UNITS:
            return round(float(v["amount"]) * _UNITS[unit], 3)
    return None


def _infobox_len(text: str, keys: list[str]) -> float | None:
    for k in keys:
        m = re.search(r"\|\s*" + k + r"\s*=\s*([^\n]+)", text, re.I)
        if not m:
            continue
        v = m.group(1)
        c = re.search(r"convert\|([\d.]+)\|(m|ft|cm|mm)\b", v)
        if c:
            n, u = float(c.group(1)), c.group(2).lower()
        else:
            c = re.search(r"([\d.]+)\s*(m|ft|cm|mm|metres|meters|feet)\b", v, re.I)
            if not c:
                continue
            n, u = float(c.group(1)), c.group(2).lower()
        scale = {"m": 1.0, "metres": 1.0, "meters": 1.0, "cm": 0.01, "mm": 0.001, "ft": 0.3048, "feet": 0.3048}[u]
        return round(n * scale, 3)
    return None


def lookup_web_spec(name: str) -> dict[str, Any]:
    """Query Wikipedia/Wikidata for boat class dimensions. Returns {} on any network error."""
    out: dict[str, Any] = {}
    try:
        q = urllib.parse.quote(f"{name} sailing")
        hits = _http_get(f"https://en.wikipedia.org/w/rest.php/v1/search/page?q={q}&limit=5").get("pages", [])
        if not hits:
            return out
        title = hits[0]["key"]
        out["wikiTitle"] = hits[0]["title"]
        summ = _http_get(f"https://en.wikipedia.org/api/rest_v1/page/summary/{urllib.parse.quote(title)}")
        out["wikiUrl"] = (summ.get("content_urls") or {}).get("desktop", {}).get("page")
        lead_img = (summ.get("originalimage") or {}).get("source")
        if lead_img:
            out["leadImage"] = lead_img
        text = _http_get(
            f"https://en.wikipedia.org/w/index.php?title={urllib.parse.quote(title)}&action=raw",
            raw=True,
        ).decode("utf-8", "replace")
        body = (summ.get("extract") or "").lower()
        out["loa"] = _infobox_len(text, ["loa", "hull_length", "length", "length_overall"])
        out["beam"] = _infobox_len(text, ["beam", "hull_beam"])
        out["draft"] = _infobox_len(text, ["draft", "draught", "board_down"])
        out["mastHeight"] = _infobox_len(text, ["mast_height", "mast_length"])
        wd = summ.get("wikibase_item")
        if wd:
            claims = _http_get(f"https://www.wikidata.org/wiki/Special:EntityData/{wd}.json")["entities"][wd]["claims"]
            for k, prop in _WD_PROPS.items():
                val = _wd_quantity(claims, prop)
                key = "mastHeight" if k == "height" else k
                if val and not out.get(key):
                    out[key] = val
        loa = out.get("loa")
        if loa:
            if out.get("mastHeight") and not loa * 0.6 < out["mastHeight"] < loa * 3.2:
                out.pop("mastHeight", None)
            if out.get("draft") and not 0.05 < out["draft"] < loa * 0.7:
                out.pop("draft", None)
            if out.get("beam") and not loa * 0.12 < out["beam"] < loa * 1.1:
                out.pop("beam", None)
        cat = "catamaran" in body or "multihull" in body
        tri = "trimaran" in body
        foil = "hydrofoil" in body or "foiling" in body
        hull_kind = "trimaran" if tri else ("catamaran" if cat else "monohull")
        out["type"] = ("foiling_" if foil else "") + hull_kind
        out["foilType"] = ("J-foil" if cat else "T-foil") if foil else "centerboard"
        out["hasFoils"] = bool(foil)
        out["rudderCount"] = 2 if cat else 1
        out["sailType"] = (
            "rigid_wingsail"
            if ("wingsail" in body or "wing sail" in body)
            else ("twin_skin" if ("twin-skin" in body or "twin skin" in body) else "soft_main")
        )
    except Exception as exc:
        log(f"web spec lookup skipped ({exc})")
    return {k: v for k, v in out.items() if v not in (None, "")}


def find_preset_spec(name_or_slug: str) -> dict[str, Any] | None:
    q = name_or_slug.strip().lower()
    q_slug = slugify(name_or_slug)
    if not SPECS_DIR.is_dir():
        return None
    direct = SPECS_DIR / f"{q_slug}.json"
    if direct.is_file():
        return read_json(direct)
    for p in sorted(SPECS_DIR.glob("*.json")):
        data = read_json(p)
        aliases = [a.lower() for a in data.get("aliases", [])]
        if q == data.get("name", "").lower() or q_slug == data.get("slug", "") or q in aliases:
            return data
    return None


def default_pivots_for(spec: dict[str, Any]) -> dict[str, list[float]]:
    loa = float(spec.get("loa", 10.0))
    beam = float(spec.get("beam", 3.0))
    depth = float(spec.get("hullDepth", max(0.35, 0.1 * loa)))
    wl = float(spec.get("waterlineOffsetY", 0.2 * depth))
    deck_y = round(depth - wl, 3)
    pivots: dict[str, list[float]] = {
        "Pivot_Mast": [round(0.05 * loa, 3), deck_y, 0.0],
    }
    btype = spec.get("type", "monohull")
    is_cat = "catamaran" in btype
    is_tri = "trimaran" in btype
    if is_cat:
        cz = round(0.43 * beam, 3)
        pivots["Pivot_Rudder_Port"] = [round(-0.50 * loa, 3), round(0.1 * deck_y, 3), -cz]
        pivots["Pivot_Rudder_Stbd"] = [round(-0.50 * loa, 3), round(0.1 * deck_y, 3), cz]
        if spec.get("hasFoils"):
            pivots["Pivot_Foil_Port"] = [round(0.04 * loa, 3), round(0.4 * deck_y, 3), round(-0.41 * beam, 3)]
            pivots["Pivot_Foil_Stbd"] = [round(0.04 * loa, 3), round(0.4 * deck_y, 3), round(0.41 * beam, 3)]
    else:
        pivots["Pivot_Rudder"] = [round(-0.50 * loa, 3), round(0.2 * deck_y, 3), 0.0]
        if spec.get("hasFoils"):
            lat = round(0.43 * beam, 3) if not is_tri else round(0.45 * beam, 3)
            pivots["Pivot_Foil_Port"] = [round(0.02 * loa, 3), round(0.45 * deck_y, 3), -lat]
            pivots["Pivot_Foil_Stbd"] = [round(0.02 * loa, 3), round(0.45 * deck_y, 3), lat]
        else:
            pivots["Pivot_Centerboard"] = [round(0.02 * loa, 3), 0.0, 0.0]
    return pivots


def resolve_spec(
    name: str,
    overrides: dict[str, Any] | None = None,
    web: bool = True,
    workspace_spec_path: Path | None = None,
) -> dict[str, Any]:
    """Resolve authoritative boat spec from workspace -> preset -> web lookup -> overrides."""
    overrides = {k: v for k, v in (overrides or {}).items() if v is not None}
    slug = slugify(name)
    ws = boat_workspace(slug)
    ws_spec_file = workspace_spec_path or ws["spec_path"]

    spec: dict[str, Any] = {}
    preset = find_preset_spec(name)
    if preset:
        spec.update(preset)
    if ws_spec_file.is_file():
        existing = read_json(ws_spec_file)
        for k, v in existing.items():
            if v is not None:
                spec[k] = v

    if web and (not spec.get("loa") or not spec.get("beam")):
        web_data = lookup_web_spec(name)
        for k, v in web_data.items():
            if k in ("wikiTitle", "wikiUrl", "leadImage"):
                spec.setdefault("_lookup", {})[k] = v
            elif k not in spec or spec[k] is None:
                spec[k] = v

    spec["name"] = spec.get("name") or name
    spec["slug"] = spec.get("slug") or slug
    spec["classId"] = spec.get("classId") or re.sub(r"[^a-z0-9]", "", spec["slug"])
    spec.setdefault("type", "monohull")
    spec.setdefault("loa", 5.0)
    spec.setdefault("beam", round(0.32 * float(spec["loa"]), 2))
    spec.setdefault("hullDepth", round(max(0.35, 0.11 * float(spec["loa"])), 2))
    spec.setdefault("mastHeight", round(1.5 * float(spec["loa"]), 2))
    spec.setdefault("draft", round(0.28 * float(spec["loa"]), 2))
    spec.setdefault("waterlineOffsetY", round(0.25 * float(spec["hullDepth"]), 3))
    spec.setdefault("hasFoils", "foiling" in spec["type"])
    spec.setdefault("foilType", "T-foil" if spec["hasFoils"] else "centerboard")
    spec.setdefault("rudderCount", 2 if "catamaran" in spec["type"] else 1)
    spec.setdefault("sailType", "soft_main")
    spec.setdefault("hasJib", True)
    spec.setdefault("replace", [])
    # Explicit dimension bases: inspection must never pick whichever candidate
    # happens to sit closest to the spec. Specs may override these fields:
    #   loaIncludes:  hull | hull_deck | sprit/non_rig/overall | full
    #   beamIncludes: hull | hull_deck/racks/platform | appendages/non_rig/overall | full
    # A declared hullLength shorter than LOA (18ft Skiff) means LOA is the
    # sprit-inclusive overall length; otherwise LOA is hull length. Beam is
    # hull+deck/platform (racks, trampoline frame) unless declared otherwise.
    if not spec.get("loaIncludes"):
        hull_len = float(spec.get("hullLength") or 0.0)
        spec["loaIncludes"] = "sprit" if hull_len and float(spec["loa"]) > hull_len * 1.05 else "hull"
    spec.setdefault("beamIncludes", "hull_deck")

    for k, v in overrides.items():
        spec[k] = v

    tols = dict(DEFAULT_TOLERANCES)
    tols.update(spec.get("tolerances") or {})
    spec["tolerances"] = tols

    if not spec.get("pivots"):
        spec["pivots"] = default_pivots_for(spec)

    return spec


def infer_ref_role(filename: str) -> str:
    low = filename.lower().replace("-", "_")
    is_drawing = any(k in low for k in ("drawing", "diagram", "blueprint", "line_drawing", "lines_plan", "sailplan", "sail_plan", "ga_"))
    if is_drawing:
        # A combined side+plan sheet is tagged by its first/primary panel;
        # calibration.crop_px in the manifest selects the panel to overlay.
        if any(k in low for k in ("plan", "top", "overhead")) and not any(
            k in low for k in ("side", "profile", "elevation", "sailplan", "sail_plan")
        ):
            return "drawing_plan"
        return "drawing_side"
    if any(k in low for k in ("bowquarter", "bow_quarter", "3q_bow", "frontquarter", "front_quarter", "hero")):
        return "bow_quarter"
    if any(k in low for k in ("sternquarter", "stern_quarter", "aftquarter", "3q_stern")):
        return "stern_quarter"
    if any(k in low for k in ("side", "profile", "beam_on", "elevation")):
        return "side"
    if any(k in low for k in ("top", "plan", "overhead", "aerial", "deck")):
        return "top"
    if any(k in low for k in ("bow", "front", "head_on", "stem")):
        return "bow"
    if any(k in low for k in ("stern", "aft", "transom")):
        return "stern"
    if any(k in low for k in ("foil", "cockpit", "rudder", "detail", "close")):
        return "detail"
    return "iso_bow"


def _cal_point(cal: dict[str, Any], *keys: str) -> list[float] | None:
    for k in keys:
        v = cal.get(k)
        if isinstance(v, (list, tuple)) and len(v) >= 2:
            return [float(v[0]), float(v[1])]
    return None


def drawing_calibration(entry: dict[str, Any]) -> dict[str, Any] | None:
    """Normalize/validate a drawing ref's calibration block.

    Manifest schema (pixels are in the original drawing image):
      "calibration": {
        "p1_px": [x, y], "p2_px": [x, y], "distance_m": 5.04,
        "origin_px": [x, y],          # world origin projection (x=0, waterline/centreline)
        # or, instead of origin_px:
        "bow_x_px": x, "bow_world_x_m": 2.52,
        "waterline_y_px": y,          # drawing_side
        "centerline_y_px": y,         # drawing_plan
        "bow_direction": "right"|"left",
        "port_direction": "up"|"down",  # drawing_plan only
        "view": "side_full"|"side"|"top_full"|"top",
        "crop_px": [x0, y0, x1, y1],
        "silhouette_polygon_px": [[x, y], ...]
      }
    Returns None when no calibration block exists; raises ValueError when a
    block exists but cannot define a true scale.
    """
    cal = entry.get("calibration")
    if not isinstance(cal, dict) or not cal:
        return None
    p1 = _cal_point(cal, "p1_px", "point1_px", "scale_p1_px")
    p2 = _cal_point(cal, "p2_px", "point2_px", "scale_p2_px")
    dist_m = cal.get("distance_m", cal.get("scale_distance_m"))
    px_per_m = cal.get("px_per_m")
    if px_per_m:
        px_per_m = float(px_per_m)
    elif p1 and p2 and dist_m:
        px = ((p2[0] - p1[0]) ** 2 + (p2[1] - p1[1]) ** 2) ** 0.5
        if px <= 0 or float(dist_m) <= 0:
            raise ValueError("drawing calibration distance must be positive")
        px_per_m = px / float(dist_m)
    else:
        raise ValueError(
            "drawing calibration needs px_per_m or p1_px/p2_px/distance_m; "
            "refusing to auto-fit a drawing overlay"
        )
    out = dict(cal)
    out["px_per_m"] = float(px_per_m)
    out["p1_px"] = p1
    out["p2_px"] = p2
    out["origin_px"] = _cal_point(cal, "origin_px", "origin")
    return out


def build_refs_manifest(refs_dir: Path) -> dict[str, Any]:
    """Merge on-disk images with the existing manifest without losing metadata.

    Accepts both manifest shapes in use ("references" with filename/source and
    the audit agents' "refs" with file/source_url/...), preserves every
    existing field (calibration, license, title, ...), and writes both keys
    so older and newer readers keep working.
    """
    refs_dir.mkdir(parents=True, exist_ok=True)
    manifest_path = refs_dir / "refs_manifest.json"
    existing: dict[str, dict[str, Any]] = {}
    top_meta: dict[str, Any] = {}
    if manifest_path.is_file():
        try:
            raw = read_json(manifest_path)
            if isinstance(raw, dict):
                top_meta = {k: v for k, v in raw.items() if k not in ("references", "refs")}
                for r in raw.get("references") or raw.get("refs") or []:
                    if isinstance(r, dict):
                        name = r.get("filename") or r.get("file")
                        if name:
                            existing[str(name)] = r
        except Exception:
            existing = {}

    refs: list[dict[str, Any]] = []
    seen: set[str] = set()
    for p in sorted(refs_dir.iterdir()):
        if p.is_file() and p.suffix.lower() in _IMAGE_EXTS:
            prev = dict(existing.get(p.name, {}))
            prev.setdefault("filename", p.name)
            prev.setdefault("file", p.name)
            prev["role"] = prev.get("role") or infer_ref_role(p.name)
            prev.setdefault("source", prev.get("source_url", "local"))
            prev.setdefault("notes", "")
            refs.append(prev)
            seen.add(p.name)
    # Keep manifest entries that point into subfolders (e.g. grant-personal/)
    # or at not-yet-downloaded files instead of silently dropping them.
    for name, prev in existing.items():
        if name not in seen and "/" in name:
            entry = dict(prev)
            entry.setdefault("filename", name)
            entry.setdefault("file", name)
            refs.append(entry)

    payload = dict(top_meta)
    payload["references"] = refs
    payload["refs"] = refs
    write_json(manifest_path, payload)
    return payload


_BAD_REF_RE = re.compile(
    r"logo|flag|map|svg|icon|chart|crest|emblem|trophy|portrait|"
    r"poster|painting|kit|toy|sail.?number|badge|stamp|coat_of_arms|"
    r"space|colony|bernal|gigabit|laser.?link|optics|diode|mansion|rowboat|artwork|"
    r"statelibqld|18-footer-vessels|garden-island",
    re.I,
)
_GOOD_REF_RE = re.compile(
    r"side|profile|drawing|diagram|blueprint|lines|sailplan|sailing|underway|racing|regatta|foiling|hull|catamaran|skiff|dinghy|yacht|boat",
    re.I,
)
CLASS_REF_QUERIES = {
    "49er": "49er sailing skiff",
    "laser-dinghy": "Laser sailboat dinghy",
    "ac75": "AC75 America's Cup",
    "ac50": "AC50 catamaran",
    "hobie-16": "Hobie 16",
    "18ft-skiff": "18ft skiff",
    "gitana-17": "Gitana 17",
}

DIRECT_REF_URLS = {
    "persico-69f": [
        ("69f_side_boat", "https://69fsailing.com/wp-content/uploads/The-Boat-2021_white_mobile.jpg"),
        ("69f_foiling", "https://69fsailing.com/wp-content/uploads/69F-Candela-1-w.jpg"),
        ("69f_mallorca", "https://69fsailing.com/wp-content/uploads/69f-mallorca-2022-04-s.jpg"),
        ("69f_racing_yachts", "https://www.racing-yachts.com/app/web/upload/medium/670_f82a60c316169aa080e921fe40e244f2.jpeg"),
    ],
    "18ft-skiff": [
        ("18footers_sailworld_iso_bow", "https://www.sail-world.com/photos/sailworld/photos_2015_11_new/Large_12195124_1701698283396566_6324192495552904753_o1.jpg"),
        ("18footers_sydney_iso_bow", "https://cdn.mysailing.com.au/wp-content/uploads/2026/12/07070228/Two-races-come-together-on-Sydney-Harbour-SailMedia-1024x666.jpg"),
    ],
}


def fetch_references(
    spec: dict[str, Any],
    refs_dir: Path,
    local_refs: list[str] | None = None,
    web: bool = True,
) -> dict[str, Any]:
    refs_dir.mkdir(parents=True, exist_ok=True)
    for src_str in local_refs or []:
        src = Path(src_str)
        if src.is_dir():
            for child in sorted(src.iterdir()):
                if child.is_file() and child.suffix.lower() in _IMAGE_EXTS:
                    shutil.copy2(child, refs_dir / child.name)
                elif child.is_file() and child.name == "SOURCES.md":
                    shutil.copy2(child, refs_dir / "SOURCES.md")
        elif src.is_file() and src.suffix.lower() in _IMAGE_EXTS:
            shutil.copy2(src, refs_dir / src.name)

    existing_imgs = [p for p in refs_dir.iterdir() if p.is_file() and p.suffix.lower() in _IMAGE_EXTS]
    if web and len(existing_imgs) < 2:
        slug = spec.get("slug") or slugify(spec.get("name", ""))
        query_str = CLASS_REF_QUERIES.get(slug, f"{spec.get('name', slug)} sailing")
        scored_candidates: list[tuple[int, str, str]] = []

        lead_url = (spec.get("_lookup") or {}).get("leadImage")
        if lead_url and not _BAD_REF_RE.search(lead_url):
            scored_candidates.append((5, "wikipedia_lead", lead_url))

        try:
            q = urllib.parse.quote(query_str)
            url = (
                "https://commons.wikimedia.org/w/api.php?action=query&format=json&generator=search"
                f"&gsrnamespace=6&gsrlimit=20&gsrsearch={q}&prop=imageinfo&iiprop=url|size|mime&iiurlwidth=1280"
            )
            pages = (_http_get(url).get("query") or {}).get("pages", {}).values()
            for p in pages:
                title_raw = p.get("title", "")
                if _BAD_REF_RE.search(title_raw):
                    continue
                info = (p.get("imageinfo") or [{}])[0]
                mime = info.get("mime", "")
                if mime not in ("image/jpeg", "image/png", "image/webp"):
                    continue
                w_px = int(info.get("width") or 0)
                h_px = int(info.get("height") or 0)
                if w_px < 640 or h_px < 360:
                    continue
                img_url = info.get("thumburl") or info.get("url")
                if not img_url:
                    continue
                score = 0
                if w_px >= h_px:
                    score += 3
                if _GOOD_REF_RE.search(title_raw):
                    score += 4
                title_slug = slugify(title_raw.replace("File:", ""))[:48]
                scored_candidates.append((score, f"commons_{title_slug}", img_url))
        except Exception as exc:
            log(f"commons reference lookup skipped ({exc})")

        for idx_d, (tag_d, url_d) in enumerate(DIRECT_REF_URLS.get(slug, [])):
            scored_candidates.append((3 - idx_d, tag_d, url_d))

        scored_candidates.sort(key=lambda item: item[0], reverse=True)
        sources_lines: list[str] = []
        downloaded = 0
        seen_urls: set[str] = set()
        for _, tag, url in scored_candidates:
            if downloaded >= 3 or url in seen_urls:
                continue
            seen_urls.add(url)
            try:
                raw = _http_get(url, timeout=25, raw=True)
                ext = ".png" if url.lower().endswith(".png") else ".jpg"
                out_p = refs_dir / f"web_{downloaded + 1}_{tag}{ext}"
                out_p.write_bytes(raw)
                sources_lines.append(f"- `{out_p.name}`: {url}")
                downloaded += 1
                log(f"downloaded ref {out_p.name}")
            except Exception as exc:
                log(f"ref download failed ({url}): {exc}")

        if sources_lines:
            sources_md = refs_dir / "SOURCES.md"
            header = f"# {spec.get('name', slug)} web references (query: `{query_str}`)\n\n"
            prev = sources_md.read_text(encoding="utf-8") + "\n" if sources_md.is_file() else header
            sources_md.write_text(prev + "\n".join(sources_lines) + "\n", encoding="utf-8")

    return build_refs_manifest(refs_dir)
