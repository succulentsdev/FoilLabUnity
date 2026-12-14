# Capture brief: Hyatt / Embarcadero sector (`embarcadero_hyatt_01`)

Photographer brief derived from plan section 5. Status: proposal, awaiting Grant's approval of cell bounds. Do not travel anywhere access is unavailable or not permitted.

## Cell (proposal)

- One source cell, roughly 400-600 m of shoreline frontage centred on the Manchester Grand Hyatt towers and the Embarcadero waterfront, plus about 15% overlap margin at each end (so 450-700 m walked). Plan section 5 says start at 250-500 m; 400-600 m is a deliberate upper-end ask that must be confirmed against the coverage map before booking.
- Final bounds are fixed by the coverage map (playable water mask, camera routes, sightlines). Distances are horizontal geographic metres, 100-2000 m range per the sector record.
- One owner per final object: buildings split across the cell edge belong to one cell only.

## Passes

1. **Main pass:** walk the visible waterfront slowly, shooting stills from a moving position. Distinct camera positions every step; no spinning in place.
2. **Offset pass:** same route, offset in distance (further back or along a different promenade/pier line). Needed for baseline depth.
3. **Oblique pass:** looks from both ends of the cell toward the towers (side walls, gaps between buildings).
4. **Context frames:** a few wide frames of the skyline and margin beyond both ends.
5. **Evaluation pass:** separate continuous sailing-style pass (or walk at deck height) for validation. Never used for training or tuning.
6. **Light:** base pass in bright overcast. Sunset/evening captured separately as reference and for emission patterns; do not mix times of day or seasons in one training set. Prefer low wind. Note water level, haze, construction.

## Camera

- Fixed focal length per sequence, locked focus, exposure and white balance where practical. No digital zoom, portrait blur, stabilisation crops, watermarks, clipped whites, heavy compression or motion blur.
- Keep originals, EXIF, timestamps and GPS. Record lens, focal length, sensor and settings per sequence. Sharp video frames are acceptable.

## Overlap and coverage

- 75-85% overlap between adjacent views. Planning estimate 100-300 useful frames for a compact urban section; Dense same-spot video adds little.
- Full height: roof edges, podiums, shore contact, side walls, gaps. Margin past both ends.
- Each fixed feature sharp in at least 3 meaningfully separated views; more on key walls (Hyatt towers).
- Wider lateral baseline for distant skyline than for near walls.
- Before leaving: review a contact sheet, run a small pose solve if possible, return for missing side walls.

## Masks (supply or mark for later)

Remove or mask: people, faces, licence plates, boats underway, water and reflections, wake, sky, foreground boat hardware, moving flags, propellers, swaying foliage, cranes, strong changing highlights. Thin masts and rails stay as geometry. Separate masks for pose solving, training and baking. Record whether white means valid or invalid for each tool.

## Held-out route

Reserve 15-20% as contiguous unseen stretches or the separate evaluation route, not every tenth near-duplicate frame. Held-out images are never used for baking, training or tuning. If held-out data selects the model, reserve a further untouched final pass.

## Survey control

8-15 widely separated stable points (quay corners, building corners, roof peaks, pier bases) with depth and elevation variety; hold back at least 3 for independent checks. Photograph each. No floating structures as vertical anchors.

## Rights (every input)

Log in `raw/sources.csv` via `Tools/VenueCapture/ledger.py`: creator, provider, ID/URL, filename, sha256, date, location, optical data, conditions, training and distribution rights, attribution, derivative obligations, review status. Prefer owned or commissioned capture. No scraping map services; do not assume personal photos, map tiles or downloaded models are cleared.

## What real capture is missing (as of 2026-12-14)

- Any real multi-view capture of this sector. Only five single-view Wikimedia photos exist (CC BY / BY-SA, reference-only, not training input, distribution rights pending).
- Approved cell bounds and a coverage map (water mask, routes, sightline plot).
- Access/permission confirmation for the shoreline positions, and whether an owned or commissioned boat pass is possible.
- Camera body, lens and calibration shots (checkerboard) for the capture kit.
- Survey control: surveyed or source-verified GCP coordinates, datum, water level.
- Aerial or DEM/orthophoto/building data with a licence that allows distribution.
- Evaluation sailing pass and its held-out split list (`curated/splits.json`).
- Masks, any cleared rights review, and a clean ledger (zero cleared rows today).
- Decision on GPU/compute for COLMAP and training.
