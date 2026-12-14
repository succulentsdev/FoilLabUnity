#!/usr/bin/env python3
"""Collect openly licensed reference photos from the Wikimedia Commons public API only.

Stdlib + Pillow. Serial requests, descriptive generic User-Agent, sleeps between calls.
Phases (cached in <root>/_work): discover -> meta -> download -> index -> ledger.
  python collect_commons.py all --root Shots/SourcePhotos
Accepts CC0 / public domain / CC BY / CC BY-SA only. Output is reference material, not training data.
"""
from __future__ import annotations
import argparse, csv, hashlib, html, json, math, re, sys, time, urllib.error, urllib.parse, urllib.request
from collections import defaultdict
from datetime import date, datetime, timedelta
from pathlib import Path

UA = "ReferencePhotoCollector/1.0 (hobby game-dev reference research; Wikimedia Commons API client)"
API = "https://commons.wikimedia.org/w/api.php"
API_SLEEP, DL_SLEEP = 2.0, 1.5
THUMB_W, MIN_W = 2560, 1280
PER_VENUE_CAP, TOTAL_BYTES_CAP = 600, 3 * 1024 ** 3

VENUES = {
    "SanDiego": dict(
        center=(32.7090, -117.1700), bbox=(32.55, 32.95, -117.35, -117.00),
        seeds=["Downtown San Diego", "Embarcadero (San Diego)", "San Diego Bay", "Manchester Grand Hyatt San Diego",
               "San Diego Marriott Hotel and Marina", "Seaport Village", "San Diego-Coronado Bridge",
               "Gaslamp Quarter, San Diego", "Harbor Island, San Diego", "Shelter Island, San Diego",
               "Glorietta Bay", "San Diego Convention Center", "Broadway Pier (San Diego)", "Tuna Harbor",
               "USS Midway Museum", "Maritime Museum of San Diego", "Sunsets in San Diego", "San Diego at night",
               "Night views of San Diego", "Skyline of San Diego", "San Diego-Coronado Bridge at night",
               "Coronado Ferry Landing", "Waterfront Park (San Diego)", "Little Italy, San Diego",
               "Petco Park", "Naval ships of the United States in San Diego Bay", "Port of San Diego",
               "Bayside at the Embarcadero", "Embarcadero Marina Park North, San Diego",
               "Embarcadero Marina Park South, San Diego, California", "Chula Vista Bayfront",
               "Aerial photographs of San Diego", "Sheraton San Diego Hotel and Marina"],
        geo=[(32.7086, -117.1706, 1000), (32.7030, -117.1685, 1000), (32.7094, -117.1716, 800),
             (32.7110, -117.1600, 1200), (32.7070, -117.1620, 1200), (32.7150, -117.1745, 1000),
             (32.7200, -117.1740, 1000), (32.7260, -117.1780, 1500), (32.7260, -117.2000, 2000),
             (32.7240, -117.2270, 2500), (32.6800, -117.1790, 2000), (32.6925, -117.1480, 2500),
             (32.6900, -117.1300, 2000), (32.6400, -117.1100, 2500), (32.7450, -117.1950, 2000)],
        # (bucket, regex over categories) specific first
        cat_rules=[("hyatt-embarcadero", r"manchester grand hyatt|hyatt"), ("marriott-marina", r"marriott"),
                   ("seaport-village", r"seaport village"), ("coronado-bridge", r"coronado bridge|bay bridge"),
                   ("embarcadero-waterfront", r"embarcadero|uss midway|maritime museum|tuna harbor|broadway pier|star of india|bayside at|waterfront park|county administration|navy pier|b street pier"),
                   ("gaslamp-downtown", r"gaslamp|downtown san diego|horton|little italy|petco park|convention center|east village|skyline"),
                   ("bay-shoreline", r"harbor island|shelter island|glorietta|ferry landing|coronado,|spanish landing|chula vista|point loma|national wildlife refuge|bayfront|sheraton san diego|naval base")],
        generic_rule=("harbor-water", r"san diego bay|port of san diego|boats|ships|sailing|ferry|yacht|harbor|sunsets? in|at night|night views"),
        circles=[("hyatt-embarcadero", 32.7086, -117.1706, 300), ("seaport-village", 32.7094, -117.1716, 250),
                 ("marriott-marina", 32.7030, -117.1685, 400), ("embarcadero-waterfront", 32.7150, -117.1745, 600),
                 ("gaslamp-downtown", 32.7110, -117.1600, 900), ("coronado-bridge", 32.6925, -117.1480, 1500),
                 ("bay-shoreline", 32.7260, -117.2000, 2500)],
        buckets=["hyatt-embarcadero", "marriott-marina", "seaport-village", "embarcadero-waterfront",
                 "gaslamp-downtown", "harbor-water", "bay-shoreline", "coronado-bridge", "other"]),
    "CoeurDAlene": dict(
        center=(47.6700, -116.7790), bbox=(47.30, 47.90, -117.05, -116.30),
        seeds=["Coeur d'Alene, Idaho", "Coeur D'Alene Lake", "Lake Coeur d'Alene", "Coeur d'Alene Resort",
               "Coeur d'Alene Resort - Lake Tower", "Tubbs Hill", "Steamboats of Lake Coeur d'Alene",
               "Harrison, Idaho", "Rockford Bay, Idaho", "Harrison Slough", "Mineral Ridge Trail",
               "Idaho State Highway 97", "McEuen Park", "Independence Point", "Coeur d'Alene City Beach",
               "Coeur d'Alene Marina", "Fernan Lake", "Wolf Lodge Bay", "Higgens Point", "Beauty Bay",
               "Bennett Bay", "Mica Bay", "Heyburn State Park", "Chatcolet Lake", "Sunsets in Idaho",
               "Coeur d'Alene, Idaho at night", "Downtown Coeur d'Alene"],
        geo=[(47.6700, -116.7795, 1500), (47.6745, -116.7800, 1500), (47.6645, -116.7710, 1500),
             (47.6180, -116.7540, 4000), (47.6020, -116.8000, 5000), (47.6850, -116.7000, 5000),
             (47.5600, -116.7550, 5000), (47.4700, -116.7500, 6000), (47.4600, -116.8700, 8000),
             (47.4850, -116.7150, 5000), (47.6950, -116.8200, 4000), (47.6500, -116.7900, 3000)],
        cat_rules=[("resort-boardwalk", r"coeur d'alene resort|boardwalk|floating green"),
                   ("marina-shoreline", r"marina|independence point|city beach|mceuen|waterfront|\bdocks?\b|harbou?r"),
                   ("forested-shore", r"tubbs hill|higgens|wolf lodge|beauty bay|mica bay|bennett bay|harrison|rockford|forest|\btrail|state park|mineral ridge|hiking|conifer|carlin bay|cave bay|heyburn|chatcolet|fernan|highway 97"),
                   ("downtown", r"downtown|sherman avenue|courthouse|church|historic district|city hall|school|hotel|building|street")],
        generic_rule=("lake-water", r"steamboat|lake coeur d'alene|coeur d'alene lake|boats|cruise|ferry|sailing|sunsets?"),
        circles=[("resort-boardwalk", 47.6700, -116.7795, 400), ("marina-shoreline", 47.6683, -116.7735, 350),
                 ("marina-shoreline", 47.6727, -116.7770, 300), ("forested-shore", 47.6645, -116.7710, 600),
                 ("downtown", 47.6745, -116.7800, 700), ("forested-shore", 47.6180, -116.7540, 3000),
                 ("forested-shore", 47.6020, -116.8000, 4000), ("forested-shore", 47.6850, -116.7000, 4000),
                 ("forested-shore", 47.5600, -116.7550, 4000), ("forested-shore", 47.4700, -116.7500, 5000),
                 ("forested-shore", 47.4850, -116.7150, 4000)],
        buckets=["resort-boardwalk", "downtown", "marina-shoreline", "forested-shore", "lake-water", "other"]),
}

TIMES = ["dawn", "morning", "midday", "afternoon", "golden-hour-sunset", "dusk-night", "unknown"]
CAT_SKIP = re.compile(r"people|births|deaths|portrait|\bmaps?\b|sanborn|postcards|documents|logos?\b|flags?\b|videos?|audio|"
                      r"\bsvg\b|diagrams|coats of arms|stamps|newspapers|\bpress\b|interior|rooms|lobby|restaurants|"
                      r"cuisine|food|events|festival|parade|protest|crowd|demonstration|sports|athletes|obituar|"
                      r"graves|cemeter|signatures|drawings|paintings|posters|advertise|steamboat.*advert|history of", re.I)
PEOPLE_FILE = re.compile(r"people|persons?|portrait|crowd|children|\bwomen|\bmen\b|selfie|\bfaces?\b|wedding|"
                         r"parade|protest|athletes?|runners?|marathon|cosplay|musician|speaker|politician|"
                         r"\bmayor|\bgovernor|\bsenator|\bgirl|\bboy\b|\bfamily|\bcouple", re.I)
LICENSE_OK = re.compile(r"^(cc0|cc[- ]zero|public domain|pd[- ]|pd$|cc[- ]by[- ](sa[- ])?\d)", re.I)
LICENSE_BAD = re.compile(r"\bnc\b|non-?commercial|\bnd\b|no-?deriv|fair use|gfdl$|copyrighted|unknown|all rights", re.I)


# ---------------------------------------------------------------- http
_last_call = [0.0]


def _get(url: str, binary=False, sleep=API_SLEEP):
    wait = sleep - (time.time() - _last_call[0])
    if wait > 0:
        time.sleep(wait)
    err = None
    for i in range(6):
        try:
            req = urllib.request.Request(url, headers={"User-Agent": UA})
            with urllib.request.urlopen(req, timeout=90) as r:
                data = r.read()
                ctype = r.headers.get("Content-Type", "")
            _last_call[0] = time.time()
            return (data, ctype) if binary else json.loads(data)
        except urllib.error.HTTPError as e:
            err = e
            if e.code in (404, 403, 400):
                raise
            ra = e.headers.get("Retry-After")
            delay = int(ra) if ra and ra.isdigit() else 30 * (i + 1)
            print(f"  HTTP {e.code}; backing off {delay}s", flush=True)
            time.sleep(min(delay, 300))
        except Exception as e:  # network
            err = e
            time.sleep(10 * (i + 1))
    raise err


def api(**p):
    p.update(format="json", formatversion=2)
    return _get(API + "?" + urllib.parse.urlencode(p))


def api_all(**p):
    """Follow API continuation, yielding each response."""
    cont = {}
    while True:
        d = api(**p, **cont)
        yield d
        if "continue" not in d:
            return
        cont = d["continue"]


# ---------------------------------------------------------------- discover
def discover(venue: str, work: Path) -> dict:
    out = work / f"{venue}_cands.json"
    if out.exists():
        return json.loads(out.read_text(encoding="utf-8"))
    cfg = VENUES[venue]
    cands: dict[str, dict] = {}  # title -> {via: [...], geo:[lat,lon]|None}
    seen_cats, queue, ncat = set(), [(f"Category:{s}", 0) for s in cfg["seeds"]], 0
    while queue and ncat < 260:
        cat, depth = queue.pop(0)
        if cat in seen_cats:
            continue
        seen_cats.add(cat); ncat += 1
        try:
            for typ in ("file", "subcat"):
                for d in api_all(action="query", list="categorymembers", cmtitle=cat, cmtype=typ, cmlimit=500):
                    for m in d.get("query", {}).get("categorymembers", []):
                        if typ == "file":
                            cands.setdefault(m["title"], {"via": [], "geo": None})["via"].append(cat)
                        elif depth < 3 and not CAT_SKIP.search(m["title"]):
                            queue.append((m["title"], depth + 1))
        except urllib.error.HTTPError:
            continue
        if ncat % 20 == 0:
            print(f"  [{venue}] cats={ncat} files={len(cands)} queue={len(queue)}", flush=True)
    for lat, lon, rad in cfg["geo"]:
        try:
            d = api(action="query", list="geosearch", gscoord=f"{lat}|{lon}", gsradius=min(rad, 10000),
                    gslimit=500, gsnamespace=6, gsprimary="all")
        except urllib.error.HTTPError:
            continue
        for g in d.get("query", {}).get("geosearch", []):
            c = cands.setdefault(g["title"], {"via": [], "geo": None})
            c["geo"] = [g["lat"], g["lon"]]
            c["via"].append("geosearch")
    out.write_text(json.dumps(cands), encoding="utf-8")
    print(f"[{venue}] discovered {len(cands)} candidate files from {ncat} categories", flush=True)
    return cands


# ---------------------------------------------------------------- metadata
def fetch_meta(venue: str, cands: dict, work: Path) -> dict:
    out = work / f"{venue}_meta.json"
    meta = json.loads(out.read_text(encoding="utf-8")) if out.exists() else {}
    todo = [t for t in cands if t not in meta and re.search(r"\.(jpe?g|png)$", t, re.I)]
    print(f"[{venue}] metadata: {len(todo)} to fetch ({len(meta)} cached)", flush=True)
    for i in range(0, len(todo), 25):
        batch = todo[i:i + 25]
        pages: dict[int, dict] = {}
        for d in api_all(action="query", titles="|".join(batch), prop="imageinfo|categories|coordinates",
                         iiprop="url|size|mime|sha1|extmetadata|metadata", iiextmetadatafilter="ImageDescription|Artist|Credit|LicenseShortName|LicenseUrl|UsageTerms|Copyrighted|NonFree|Restrictions|DateTimeOriginal|DateTime|ObjectName|GPSLatitude|GPSLongitude|Categories",
                         iiurlwidth=THUMB_W, cllimit="max", clshow="!hidden", colimit="max"):
            for p in d.get("query", {}).get("pages", []):
                q = pages.setdefault(p["pageid"] if "pageid" in p else p["title"], {"title": p["title"]})
                for k in ("imageinfo", "coordinates"):
                    if k in p:
                        q[k] = p[k]
                if "categories" in p:
                    q.setdefault("categories", []).extend(c["title"] for c in p["categories"])
        for p in pages.values():
            meta[p["title"]] = p
        for t in batch:
            meta.setdefault(t, {"title": t, "missing": True})
        if (i // 25) % 10 == 0:
            out.write_text(json.dumps(meta), encoding="utf-8")
            print(f"  [{venue}] meta {i + len(batch)}/{len(todo)}", flush=True)
    out.write_text(json.dumps(meta), encoding="utf-8")
    return meta


# ---------------------------------------------------------------- classify
def strip_html(s: str) -> str:
    return re.sub(r"\s+", " ", html.unescape(re.sub(r"<[^>]+>", " ", s or ""))).strip()


def hav(lat1, lon1, lat2, lon2) -> float:
    r = 6371000.0
    p1, p2 = math.radians(lat1), math.radians(lat2)
    a = math.sin((p2 - p1) / 2) ** 2 + math.cos(p1) * math.cos(p2) * math.sin(math.radians(lon2 - lon1) / 2) ** 2
    return 2 * r * math.asin(math.sqrt(a))


def classify_location(venue: str, cats: list[str], via: list[str], geo) -> tuple[str, str]:
    cfg = VENUES[venue]
    text = " | ".join(c.replace("Category:", "") for c in cats + [v for v in via if v.startswith("Category:")]).lower()
    for bucket, rx in cfg["cat_rules"]:
        m = re.search(rx, text)
        if m:
            return bucket, f"category match '{m.group(0)}'"
    if geo:
        best = None
        for bucket, lat, lon, rad in cfg["circles"]:
            d = hav(geo[0], geo[1], lat, lon)
            if d <= rad and (best is None or d < best[0]):
                best = (d, bucket)
        if best:
            return best[1], f"geotag within {int(best[0])} m of {best[1]} reference point"
    gb, grx = cfg["generic_rule"]
    m = re.search(grx, text)
    if m:
        return gb, f"category match '{m.group(0)}'"
    return "other", "no category or geotag match"


def us_dst(d: date) -> bool:
    def nth_sun(y, m, n):
        x = date(y, m, 1)
        x += timedelta(days=(6 - x.weekday()) % 7)
        return x + timedelta(weeks=n - 1)
    y = d.year
    if y >= 2007:
        return nth_sun(y, 3, 2) <= d < nth_sun(y, 11, 1)
    last_oct = date(y, 10, 31)
    last_oct -= timedelta(days=(last_oct.weekday() + 1) % 7)
    return nth_sun(y, 4, 1) <= d < last_oct


def sunset_local(lat: float, lon: float, d: date) -> float:
    n = d.timetuple().tm_yday
    g = 2 * math.pi / 365 * (n - 1)
    eq = 229.18 * (0.000075 + 0.001868 * math.cos(g) - 0.032077 * math.sin(g) - 0.014615 * math.cos(2 * g) - 0.040849 * math.sin(2 * g))
    dec = (0.006918 - 0.399912 * math.cos(g) + 0.070257 * math.sin(g) - 0.006758 * math.cos(2 * g)
           + 0.000907 * math.sin(2 * g) - 0.002697 * math.cos(3 * g) + 0.00148 * math.sin(3 * g))
    la = math.radians(lat)
    c = math.cos(math.radians(90.833)) / (math.cos(la) * math.cos(dec)) - math.tan(la) * math.tan(dec)
    ha = math.degrees(math.acos(max(-1, min(1, c))))
    utc_min = 720 - 4 * (lon - ha) - eq
    return (utc_min / 60.0 + (-7 if us_dst(d) else -8)) % 24


TEXT_TIME = [("dawn", r"sunrise|\bdawn\b|early morning|first light"),
             ("dusk-night", r"\bat night|\bnight\b|nighttime|\bdusk\b|twilight|blue hour|\bmidnight|illuminated"),
             ("golden-hour-sunset", r"sunset|golden hour|\bevening\b|sundown"),
             ("midday", r"\bnoon\b|midday"), ("afternoon", r"afternoon"), ("morning", r"\bmorning\b")]


def classify_time(exif_dt: str, text: str, geo, venue: str) -> tuple[str, str]:
    m = re.match(r"(\d{4})[:\-](\d\d)[:\-](\d\d)[ T](\d\d):(\d\d)(?::(\d\d))?", exif_dt or "")
    if m:
        y, mo, dd, hh, mi, ss = (int(x or 0) for x in m.groups())
        if (hh, mi, ss) != (0, 0, 0) and 1 <= mo <= 12:
            try:
                d = date(y, mo, dd)
                lat, lon = geo or VENUES[venue]["center"]
                sset = sunset_local(lat, lon, d)
                h = hh + mi / 60
                if h > sset + 0.5 or h < 4:
                    b = "dusk-night"
                elif h >= min(18.0, sset - 1.0):
                    b = "golden-hour-sunset"
                elif h < 7:
                    b = "dawn" if h >= 4 else "dusk-night"
                elif h < 11:
                    b = "morning"
                elif h < 15:
                    b = "midday"
                else:
                    b = "afternoon"
                return b, f"EXIF DateTimeOriginal {exif_dt} (assumed camera-local; est. sunset {int(sset)}:{int((sset % 1) * 60):02d})"
            except ValueError:
                pass
    low = text.lower()
    for b, rx in TEXT_TIME:
        mm = re.search(rx, low)
        if mm:
            return b, f"title/description/category word '{mm.group(0)}'"
    return "unknown", "no EXIF time (or midnight date-only) and no time words"


def license_ok(em: dict) -> tuple[bool, str]:
    lic = strip_html(em.get("LicenseShortName", {}).get("value", ""))
    if not lic:
        return False, "no licence recorded"
    if em.get("NonFree", {}).get("value", "").lower() in ("true", "1", "yes"):
        return False, f"non-free ({lic})"
    if LICENSE_BAD.search(lic) or not LICENSE_OK.match(lic):
        return False, f"licence not accepted ({lic})"
    if "personality" in strip_html(em.get("Restrictions", {}).get("value", "")).lower():
        return False, "personality-rights restriction"
    return True, lic


def build_records(venue: str, cands: dict, meta: dict) -> tuple[list[dict], dict]:
    cfg, recs, refused = VENUES[venue], [], defaultdict(int)
    seen_sha = set()
    for title, p in meta.items():
        if p.get("missing") or not p.get("imageinfo"):
            refused["missing/no imageinfo"] += 1; continue
        ii = p["imageinfo"][0]
        em = ii.get("extmetadata", {})
        if ii.get("mime") not in ("image/jpeg", "image/png"):
            refused["not jpeg/png"] += 1; continue
        if ii.get("width", 0) < MIN_W:
            refused[f"narrower than {MIN_W}px"] += 1; continue
        ok, lic = license_ok(em)
        if not ok:
            key = re.sub(r"\(.*", "", lic)[:60]
            refused[f"licence: {key}"] += 1; continue
        cats = p.get("categories", [])
        via = cands.get(title, {}).get("via", [])
        desc = strip_html(em.get("ImageDescription", {}).get("value", ""))
        blob = " ".join([title, desc] + [c.replace("Category:", "") for c in cats])
        if PEOPLE_FILE.search(blob):
            refused["likely people-focused (category/title/description)"] += 1; continue
        if re.search(r"\bmap\b|\blogo\b|\bdiagram\b|\bsign\b.*\b(plaque)\b|\bposter\b|\bpostcard\b|interior|\bhistoric(al)? (photo|image)", blob, re.I):
            refused["map/logo/diagram/postcard/interior"] += 1; continue
        geo = None
        if p.get("coordinates"):
            geo = [p["coordinates"][0]["lat"], p["coordinates"][0]["lon"]]
        elif cands.get(title, {}).get("geo"):
            geo = cands[title]["geo"]
        else:
            try:
                geo = [float(em["GPSLatitude"]["value"]), float(em["GPSLongitude"]["value"])]
            except (KeyError, ValueError, TypeError):
                geo = None
        if geo:
            b = cfg["bbox"]
            if not (b[0] <= geo[0] <= b[1] and b[2] <= geo[1] <= b[3]):
                refused["geotag outside venue region"] += 1; continue
        if ii["sha1"] in seen_sha:
            refused["duplicate content (same Commons sha1)"] += 1; continue
        seen_sha.add(ii["sha1"])
        exif = ""
        for item in ii.get("metadata") or []:
            if item.get("name") in ("DateTimeOriginal", "DateTimeDigitized") and isinstance(item.get("value"), str):
                exif = item["value"]; break
        focal = next((str(i["value"]) for i in (ii.get("metadata") or []) if i.get("name") == "FocalLength"), "")
        if not exif:  # extmetadata DateTimeOriginal is often derived from EXIF but may be a free-text date
            exif = strip_html(em.get("DateTimeOriginal", {}).get("value", ""))
        bucket, bev = classify_location(venue, cats, via, geo)
        tb, tev = classify_time(exif, blob, geo, venue)
        artist = strip_html(em.get("Artist", {}).get("value", "")) or strip_html(em.get("Credit", {}).get("value", "")) or "unknown"
        recs.append(dict(
            title=title, pageid=p.get("pageid") or hashlib.sha1(title.encode()).hexdigest()[:10],
            venue=venue, location=bucket, location_evidence=bev, time_bucket=tb, time_evidence=tev,
            page_url=ii.get("descriptionurl", ""), creator=artist[:200], license=lic,
            license_url=em.get("LicenseUrl", {}).get("value", ""),
            thumb_url=ii.get("thumburl") or ii["url"], orig_w=ii["width"], orig_h=ii["height"],
            lat=geo[0] if geo else "", lon=geo[1] if geo else "", exif_datetime=exif[:40], focal_length=focal,
            commons_sha1=ii["sha1"], description=desc[:300], categories=cats[:12]))
    return recs, dict(refused)


# ---------------------------------------------------------------- download
def select(recs: list[dict], cap: int) -> list[dict]:
    """Round-robin across (location, time) groups so every populated bucket is represented first."""
    groups: dict[tuple, list] = defaultdict(list)
    for r in recs:
        groups[(r["location"], r["time_bucket"])].append(r)
    for g in groups.values():
        g.sort(key=lambda r: -r["orig_w"])
    keys = sorted(groups, key=lambda k: (k[1] == "unknown", len(groups[k])))
    out = []
    while len(out) < cap and any(groups.values()):
        for k in keys:
            if groups[k] and len(out) < cap:
                out.append(groups[k].pop(0))
    return out


def safe(s: str) -> str:
    s = re.sub(r"^File:", "", s)
    s = re.sub(r"\.[A-Za-z]+$", "", s)
    return re.sub(r"[^A-Za-z0-9._-]+", "_", s)[:70].strip("_")


def dir_bytes(root: Path) -> int:
    return sum(f.stat().st_size for f in root.rglob("*") if f.is_file() and "_work" not in f.parts)


def download(venue: str, sel: list[dict], root: Path, total_cap: int) -> list[dict]:
    from PIL import Image
    done = []
    used = dir_bytes(root)
    for n, r in enumerate(sel, 1):
        if used >= total_cap:
            print("  3 GB total cap reached", flush=True); break
        folder = root / venue / r["location"] / r["time_bucket"]
        folder.mkdir(parents=True, exist_ok=True)
        existing = list(folder.glob(f"{r['pageid']}_*"))
        if existing:
            path = existing[0]
        else:
            try:
                data, ctype = _get(r["thumb_url"], binary=True, sleep=DL_SLEEP)
            except Exception as e:
                print(f"  skip {r['title']}: {e}", flush=True); continue
            ext = ".png" if "png" in ctype else ".jpg"
            path = folder / f"{r['pageid']}_{safe(r['title'])}{ext}"
            path.write_bytes(data)
            used += len(data)
        try:
            with Image.open(path) as im:
                r["px_w"], r["px_h"] = im.size
        except Exception:
            path.unlink(missing_ok=True); continue
        r["file"] = path.relative_to(root).as_posix()
        r["sha256"] = hashlib.sha256(path.read_bytes()).hexdigest()
        r["bytes"] = path.stat().st_size
        done.append(r)
        if n % 25 == 0:
            print(f"  [{venue}] downloaded {n}/{len(sel)}  total {used / 1e9:.2f} GB", flush=True)
    return done


# ---------------------------------------------------------------- index / ledger
def share_alike(lic: str) -> bool:
    return "SA" in lic.upper().split() or "-SA" in lic.upper() or " SA " in lic.upper()


def attribution(r: dict) -> str:
    return f"{r['creator']}, {r['license']}, via Wikimedia Commons ({r['page_url']})"


def write_index(venue: str, recs: list[dict], root: Path):
    cols = ["file", "location", "location_evidence", "time_bucket", "time_evidence", "page_url", "creator", "license",
            "attribution", "sha256", "px_w", "px_h", "orig_w", "orig_h", "lat", "lon", "exif_datetime", "focal_length", "title"]
    d = root / venue
    with (d / "index.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=cols, extrasaction="ignore")
        w.writeheader()
        for r in recs:
            w.writerow({**r, "attribution": attribution(r)})
    (d / "index.json").write_text(json.dumps([{**r, "attribution": attribution(r)} for r in recs], indent=1), encoding="utf-8")


def make_ledger(all_recs: list[dict], root: Path):
    sys.path.insert(0, str(Path(__file__).parent))
    import ledger as L
    rows = []
    for r in all_recs:
        sa = share_alike(r["license"])
        gps = f"{r['lat']:.5f},{r['lon']:.5f}" if r["lat"] != "" else "no GPS"
        rows.append(dict(
            source_id=f"commons-{r['venue']}-{r['pageid']}", role="material_reference", creator=r["creator"],
            provider="Wikimedia Commons", stable_id_or_url=r["page_url"], filename=r["file"], sha256=r["sha256"],
            captured_at=(r["exif_datetime"] or "")[:10].replace(":", "-"),
            location=f"{r['venue']} / {r['location']} ({r['location_evidence']}); {gps}",
            optical_data=f"{r['px_w']}x{r['px_h']} px thumbnail of {r['orig_w']}x{r['orig_h']} original; focal length {r['focal_length'] or 'not recorded'}",
            conditions=f"time bucket {r['time_bucket']} ({r['time_evidence']})",
            training_rights="no", distribution_rights="pending", attribution=attribution(r),
            derivative_obligations=("Share-alike (CC BY-SA): adaptations must carry the same licence, credit the creator and indicate changes"
                                    if sa else "Credit creator and indicate changes" if "CC BY" in r["license"].upper()
                                    else "None required by licence (CC0/public domain); keep source record"),
            review_status="reference_only",
            notes="Collected from the Wikimedia Commons API. Reference/validation only; scattered single photos give no calibrated multi-view coverage. People filter was automatic (not visually verified)."))
    errs = L.validate(rows, root)
    for e in errs[:20]:
        print("LEDGER ERROR", e)
    L.write_ledger(root / "sources.csv", rows)
    return rows, errs


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("phase", choices=["discover", "meta", "download", "ledger", "all"])
    ap.add_argument("--root", type=Path, default=Path("Shots/SourcePhotos"))
    ap.add_argument("--venues", nargs="*", default=list(VENUES))
    a = ap.parse_args()
    root = a.root.resolve()
    if "Assets" in root.parts:
        sys.exit("refusing to write under Assets")
    work = root / "_work"; work.mkdir(parents=True, exist_ok=True)
    done_all, summary = [], {}
    for v in ([] if a.phase == "ledger" else a.venues):
        (root / v).mkdir(exist_ok=True)
        cands = discover(v, work)
        if a.phase == "discover":
            continue
        meta = fetch_meta(v, cands, work)
        recs, refused = build_records(v, cands, meta)
        summary[v] = dict(candidates=len(cands), accepted_pool=len(recs), refused=refused)
        (work / f"{v}_refused.json").write_text(json.dumps(refused, indent=1), encoding="utf-8")
        print(f"[{v}] pool after filters: {len(recs)}; refused {sum(refused.values())}", flush=True)
        if a.phase == "meta":
            continue
        sel = select(recs, PER_VENUE_CAP)
        got = download(v, sel, root, TOTAL_BYTES_CAP)
        write_index(v, got, root)
        done_all += got
        summary[v]["downloaded"] = len(got)
    if a.phase in ("all", "ledger"):
        if a.phase == "ledger":
            for v in a.venues:
                done_all += json.loads((root / v / "index.json").read_text(encoding="utf-8"))
        rows, errs = make_ledger(done_all, root)
        print(f"ledger rows: {len(rows)}; validation errors: {len(errs)}")
    (work / "summary.json").write_text(json.dumps(summary, indent=1), encoding="utf-8")


if __name__ == "__main__":
    main()
