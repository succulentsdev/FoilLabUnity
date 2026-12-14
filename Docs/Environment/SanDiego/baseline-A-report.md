# Baseline A (existing) report, San Diego, 2026-12-14

Capture of the 15 non-excluded manifest looks (seed0-2, d250/d500/d1000/d2000 x head-on/left/right) in the connected UnityMCP editor via ShotTool.Begin(), 1920x1080, sun 7, warm 24, TIMES=12, sky 'Golden hour', fixed EV100 9.83, venue sandiego, profile Coastal_SanDiego. d100_* poses are excluded by the manifest (on land, unreachable).

Folders (under %TEMP%\Sailborne-Gaussian-M1): **A1 = A-ranges-3**, **A2 = A-ranges-2** (the two valid runs). **A-ranges-1 is INVALID, do not use** (see failures). Contact sheets: A-ranges-3-sheet.png, A-ranges-2-sheet.png. Compare JSON: A-ranges-aa.json (compare_aa.py A-ranges-3 A-ranges-2; all metadata fields matched on 15/15 views).

## Checks
- Every sidecar (A1 and A2, 16 each: shot_0_12s + look0-14) reports skyShown 'Golden hour', exposureMode Fixed, requestedFixedEv100 9.83. Sun 6.92 deg, climate Bay, clarity 8, SSS 1.1.
- read_console: no errors in A1 or A2 (only A-ranges-1 logged an error, see below). 13 'referenced script (Unknown) missing' warnings were present in the console from the first run's scene load (not investigated).
- PNGs inspected via contact sheet: no blank frames, sky is the golden-hour HDRI everywhere, no bare seabed; skyline, marina boats, palms and seawall visible. Low-fidelity placeholder look (flat box buildings, blocky shore) is the existing baseline. Sheets show d2000 views have a low flat shoreline with small skyline.

## A/A drift (A1 vs A2)
Mean luma exposure drift is tiny (max |0.009| EV), so fixed exposure holds. Pixel drift is NOT zero: the near-water views (look0-2, 6-11, 14) have MAE 4-10.6 RGB with 15-36% of pixels differing by more than 8 (animated sea surface and reflections; look3-5 with large static foreground have MAE 0.1-0.4). Differences are measured, no pass threshold applied.

| look | pose | real horiz m | 3D unity m | MAE RGB | p95 | >8 px % | luma dEV | render ms A1 | render ms A2 |
|---|---|---|---|---|---|---|---|---|---|
| look0 | seed0 | 1149 | 804.9 | 10.57 | 55 | 36.0 | +0.0063 | 34.1 | 55.0 |
| look1 | seed1 | 859 | 602.1 | 9.26 | 48 | 34.3 | -0.0072 | 21.3 | 39.0 |
| look2 | seed2 | 581 | 407.9 | 5.88 | 37 | 22.0 | +0.0044 | 21.3 | 17.7 |
| look3 | d250_head-on | 250 | 184.1 | 0.30 | 0 | 1.1 | +0.0004 | 16.2 | 6.5 |
| look4 | d250_left | 250 | 184.1 | 0.12 | 0 | 0.5 | -0.0001 | 22.4 | 22.1 |
| look5 | d250_right | 250 | 184.1 | 0.43 | 2 | 1.8 | +0.0004 | 8.4 | 7.6 |
| look6 | d500_head-on | 500 | 354.6 | 5.37 | 33 | 23.1 | +0.0012 | 7.3 | 9.7 |
| look7 | d500_left | 500 | 354.6 | 6.85 | 42 | 24.3 | -0.0010 | 9.6 | 25.9 |
| look8 | d500_right | 500 | 354.6 | 3.90 | 27 | 15.8 | -0.0030 | 26.5 | 14.8 |
| look9 | d1000_head-on | 1000 | 702.3 | 7.42 | 40 | 30.5 | -0.0042 | 44.7 | 27.2 |
| look10 | d1000_left | 1000 | 702.3 | 8.51 | 46 | 31.3 | -0.0057 | 22.6 | 11.4 |
| look11 | d1000_right | 1000 | 702.3 | 7.24 | 39 | 30.4 | -0.0041 | 8.9 | 12.8 |
| look12 | d2000_head-on | 2000 | 1401.2 | 2.16 | 11 | 14.3 | -0.0090 | 17.8 | 9.8 |
| look13 | d2000_left | 2000 | 1401.2 | 1.84 | 10 | 12.7 | -0.0011 | 17.4 | n/a |
| look14 | d2000_right | 2000 | 1401.2 | 9.20 | 47 | 34.3 | +0.0047 | 9.4 | n/a |

## ShotTool perf lines (editor, smoke test only)
Render ms is CPU-side per camera.Render over the settled warm renders in the editor; it is noisy (4-55 ms across views and between runs, e.g. look0 34 vs 55 ms) and not a player frame time. Scene stats were identical for every view in a run (A1: batches 2804, draw calls 2800, setpass 685, tris 17.76 M; A2: batches 2809, 2806, 690, 17.93 M; trees lod0/lod1/far all 0), so they are not per-view. A2 per-view render times are listed for look0-12 only; the console page cut off look13-14 and shot_0_12s was 18.0 (A2) and 11.3 ms (A1).

## Failures and caveats
- A-ranges-1 (first run in this editor session) was invalid: ShotTool logged 'requested HDRI preset not found: Golden hour', HdriSkyManager.Shown null, climate/sun unknown, exposureMode Fixed but old procedural puffy-cloud sky, no skyline or venue (batches 611, tris 8.58 M). The scene had the weather/sky objects missing, so the HDRI lookup found no manager. Cause not diagnosed (probably first play after the editor state / scene reload not yet installing WeatherDriver). Reruns A-ranges-2 and A-ranges-3 were correct without changes. Practical rule: check the sidecar skyShown after the first run in a fresh editor session and discard it if 'unknown'.
- The editor scene shows isDirty after Begin (FillAll / scene open); it was not saved. git shows the scene already modified before this task (bowMound line). No files other than this report and the temp outputs were written.
- Heights: seed looks use 3 m camera height and target 32 m; range looks target 60 m. Distances are horizontal real metres from the manifest (3D unity distance is smaller than real distance, scale about 0.7, see the manifest).
- Look sets only cover the GeoFrame-based look path; the shot_0_12s boat view is incidental.
- Editor timings and one pair of runs are smoke tests, not a performance baseline.
