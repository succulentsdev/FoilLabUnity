#!/usr/bin/env python3
"""Source rights ledger (raw/sources.csv) for venue capture. Stdlib only, offline.

Commands:
  seed      --out raw/sources.csv --photopilot Shots/PhotoPilot01   (reference-only rows)
  validate  raw/sources.csv [--root DIR]    schema, enums, hashes (re-hash files if --root)
  release   raw/sources.csv --out release.csv [--strict]   write only cleared rows
"""
from __future__ import annotations
import argparse, csv, hashlib, json, re, sys
from pathlib import Path

FIELDS = ["source_id", "role", "creator", "provider", "stable_id_or_url", "filename", "sha256",
          "captured_at", "location", "optical_data", "conditions", "training_rights",
          "distribution_rights", "attribution", "derivative_obligations", "review_status", "notes"]
ROLES = {"survey_control", "reconstruction_input", "material_reference", "validation_only"}
RIGHTS = {"cleared", "reference_only", "no", "pending"}
REVIEW = {"pending", "reviewed", "cleared", "reference_only", "rejected"}
REQUIRED_NONEMPTY = ["source_id", "role", "creator", "provider", "stable_id_or_url", "filename",
                     "sha256", "training_rights", "distribution_rights", "review_status"]
# Extra fields that must be filled before a row may ship.
RELEASE_NONEMPTY = ["captured_at", "location", "optical_data", "conditions", "attribution",
                    "derivative_obligations"]
# Old column names (pre-unification) accepted when reading; the canonical names are FIELDS.
ALIASES = {"rights_for_training": "training_rights", "rights_for_game": "distribution_rights",
           "source_file": "filename"}
SHA_RE = re.compile(r"^[0-9a-f]{64}$")


def sha256_file(p: Path) -> str:
    h = hashlib.sha256()
    with p.open("rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""):
            h.update(b)
    return h.hexdigest()


def normalize_row(row: dict) -> dict:
    """Map old column names to canonical ones (canonical value wins), strip, keep only FIELDS."""
    out = {}
    for k, v in row.items():
        k = ALIASES.get(k, k)
        if k in FIELDS and (k not in out or not out[k]):
            out[k] = (v or "").strip()
    return out


def read_ledger(path: Path) -> list[dict]:
    with path.open(newline="", encoding="utf-8") as f:
        r = csv.DictReader(f)
        have = {ALIASES.get(c, c) for c in (r.fieldnames or [])}
        missing = [c for c in FIELDS if c not in have]
        if missing:
            raise ValueError(f"ledger missing columns: {missing}")
        return [normalize_row(row) for row in r]


def write_ledger(path: Path, rows: list[dict]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=FIELDS)
        w.writeheader()
        for r in rows:
            w.writerow({k: r.get(k, "") for k in FIELDS})


def row_errors(r: dict) -> list[str]:
    """Structural problems (apply to every row, any status)."""
    e = [f"{c} is empty" for c in REQUIRED_NONEMPTY if not r.get(c)]
    if r.get("role") and r["role"] not in ROLES:
        e.append(f"unknown role {r['role']!r}")
    for c in ("training_rights", "distribution_rights"):
        if r.get(c) and r[c] not in RIGHTS:
            e.append(f"unknown {c} {r[c]!r}")
    if r.get("review_status") and r["review_status"] not in REVIEW:
        e.append(f"unknown review_status {r['review_status']!r}")
    if r.get("sha256") and not SHA_RE.match(r["sha256"]):
        e.append("sha256 is not 64 lowercase hex chars")
    if r.get("review_status") == "cleared" and not (
            r.get("training_rights") == "cleared" and r.get("distribution_rights") == "cleared"):
        e.append("review_status=cleared requires training and distribution rights cleared")
    if r.get("review_status") == "reference_only" and r.get("training_rights") == "cleared":
        e.append("reference_only row must not have training_rights=cleared")
    return e


def release_blockers(r: dict) -> list[str]:
    """Reasons a row may not appear in release output. Empty list = cleared."""
    b = row_errors(r)
    if r.get("review_status") != "cleared":
        b.append(f"review_status={r.get('review_status')!r}")
    if r.get("distribution_rights") != "cleared":
        b.append(f"distribution_rights={r.get('distribution_rights')!r}")
    if r.get("role") == "reconstruction_input" and r.get("training_rights") != "cleared":
        b.append("training_rights not cleared for reconstruction_input")
    b += [f"{c} is empty" for c in RELEASE_NONEMPTY if not r.get(c)]
    return b


def validate(rows: list[dict], root: Path | None = None) -> list[str]:
    errs, seen = [], set()
    if not rows:
        errs.append("ledger has no rows")
    for i, r in enumerate(rows, start=2):  # line 1 is header
        sid = r.get("source_id", "")
        if sid in seen:
            errs.append(f"line {i}: duplicate source_id {sid!r}")
        seen.add(sid)
        errs += [f"line {i} ({sid}): {m}" for m in row_errors(r)]
        if root is not None and r.get("filename"):
            p = root / r["filename"]
            if not p.is_file():
                errs.append(f"line {i} ({sid}): file missing: {p}")
            elif r.get("sha256") and sha256_file(p) != r["sha256"]:
                errs.append(f"line {i} ({sid}): sha256 mismatch for {p}")
    return errs


def release(rows: list[dict]) -> tuple[list[dict], list[tuple[str, list[str]]]]:
    ok, rejected = [], []
    for r in rows:
        b = release_blockers(r)
        (rejected.append((r.get("source_id", "?"), b)) if b else ok.append(r))
    return ok, rejected


# Wikimedia originals in Shots/PhotoPilot01; metadata from the adjacent JSON files.
PILOT = [("hyatt", "Bernard Gagnon", "CC BY-SA 3.0", "https://creativecommons.org/licenses/by-sa/3.0/"),
         ("east", "Ken Lund", "CC BY-SA 2.0", "https://creativecommons.org/licenses/by-sa/2.0/"),
         ("cda", "Bobak Ha'Eri", "CC BY 3.0", "https://creativecommons.org/licenses/by/3.0/"),
         ("resort", "Rick McCharles", "CC BY 2.0", "https://creativecommons.org/licenses/by/2.0/"),
         ("sd", "Erin Asadourian", "CC BY 4.0", "https://creativecommons.org/licenses/by/4.0/")]


def seed_photopilot(folder: Path) -> list[dict]:
    rows = []
    for stem, creator, lic, lic_url in PILOT:
        img, meta = folder / f"{stem}.jpg", folder / f"{stem}.json"
        if not img.is_file() or not meta.is_file():
            continue
        m = json.loads(meta.read_text(encoding="utf-8"))
        em = m.get("extmetadata", {})
        gps = [em.get(k, {}).get("value") for k in ("GPSLatitude", "GPSLongitude")]
        sa = "SA" in lic
        rows.append({
            "source_id": f"photopilot01-{stem}", "role": "material_reference",
            "creator": creator, "provider": "Wikimedia Commons",
            "stable_id_or_url": m.get("descriptionurl", ""),
            "filename": f"{folder.name}/{stem}.jpg", "sha256": sha256_file(img),
            "captured_at": (em.get("DateTime", {}).get("value") or "")[:10],
            "location": ", ".join(g for g in gps if g) or "unknown (no GPS in metadata)",
            "optical_data": f"{m.get('width')}x{m.get('height')} px; focal length and lens not recorded",
            "conditions": "unrecorded third-party daylight photo",
            "training_rights": "no", "distribution_rights": "pending",
            "attribution": f"{creator}, {lic}, via Wikimedia Commons ({lic_url})",
            "derivative_obligations": ("Share-alike: adaptations must carry the same licence and credit"
                                       if sa else "Credit creator; indicate changes"),
            "review_status": "reference_only",
            "notes": "PhotoPilot facade-material trial only. Not reconstruction or training input; "
                     "single views give no baseline. Distribution rights stay pending until the "
                     "licence terms are reviewed for the shipped adaptation."})
    return rows


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    s = sub.add_parser("seed"); s.add_argument("--out", type=Path, required=True)
    s.add_argument("--photopilot", type=Path, default=Path("Shots/PhotoPilot01"))
    s.add_argument("--force", action="store_true")
    v = sub.add_parser("validate"); v.add_argument("ledger", type=Path); v.add_argument("--root", type=Path)
    r = sub.add_parser("release"); r.add_argument("ledger", type=Path)
    r.add_argument("--out", type=Path, required=True); r.add_argument("--strict", action="store_true")
    a = ap.parse_args(argv)
    try:
        if a.cmd == "seed":
            if a.out.exists() and not a.force:
                print(f"refusing to overwrite {a.out} (use --force)", file=sys.stderr); return 1
            rows = seed_photopilot(a.photopilot)
            if not rows:
                print("no PhotoPilot originals found", file=sys.stderr); return 1
            write_ledger(a.out, rows); print(f"wrote {len(rows)} reference-only rows to {a.out}"); return 0
        rows = read_ledger(a.ledger)
        if a.cmd == "validate":
            errs = validate(rows, a.root)
            for e in errs: print("ERROR", e, file=sys.stderr)
            print("ledger OK" if not errs else f"{len(errs)} error(s)"); return 1 if errs else 0
        errs = validate(rows)
        if errs:
            for e in errs: print("ERROR", e, file=sys.stderr)
            return 1
        ok, rejected = release(rows)
        write_ledger(a.out, ok)
        for sid, b in rejected: print(f"EXCLUDED {sid}: {'; '.join(b)}", file=sys.stderr)
        print(f"release: {len(ok)} cleared, {len(rejected)} excluded -> {a.out}")
        return 2 if (rejected and a.strict) else 0
    except (ValueError, OSError) as ex:
        print(f"error: {ex}", file=sys.stderr); return 1


if __name__ == "__main__":
    sys.exit(main())
