# A/A acceptance thresholds (PROPOSAL, not agreed criteria)

Status: proposal from one A/A pair. Nothing here has been approved; Grant should confirm or change the numbers before they gate B/C work.

## Why the old comparison was not usable

`compare_aa.py` counted the animated sea as drift (MAE 4-10.6 RGB, 15-36% of pixels over 8 in the water-heavy views). `compare_masked.py` builds a per-view static mask from the pair and reports noise only there.

## Method

- Pair: A1 = `%TEMP%\Sailborne-Gaussian-M1\A-ranges-3`, A2 = `...\A-ranges-2`, 15 looks (look0-14), 1920x1080, Golden hour, fixed EV100 9.83, venue sandiego.
- Static mask per view: exclude pixels with any channel differing by more than 8 between A1 and A2 (temporal), exclude below-horizon pixels that are blue-dominant (mean B - R >= 6 and B >= G; horizon row is computed per column from the sidecar `worldToCamera`), then dilate the exclusion by 3 px.
- Metrics on the mask only: MAE and p95/p99 of absolute RGB difference, PSNR, SSIM (7x7 uniform window, luma, windows fully inside the mask), mean-luma EV drift, edge-overlay offset (Sobel edge maps, best integer shift within +-4 px, parabolic sub-pixel).
- Sidecar compatibility reuses `compare_aa.MATCH_FIELDS` and tolerances (camera matrices, FOV, sky preset, sun elevation, water, size) and adds `skyShown`, `exposureMode`, `requestedFixedEv100`, `presetEv100`.
- `shot_0_12s` is excluded automatically: the boat camera moved between runs (sidecar mismatch), so it is not an A/A pair.

Commands (from `FoilLab-hdrp`):

```
python Tools/VenueCapture/compare_masked.py noise "%TEMP%\Sailborne-Gaussian-M1\A-ranges-3" "%TEMP%\Sailborne-Gaussian-M1\A-ranges-2" --output "%TEMP%\Sailborne-Gaussian-M1\A-masked-aa"
python Tools/VenueCapture/compare_masked.py evaluate <A-ref-run> <candidate-run> --aa "%TEMP%\Sailborne-Gaussian-M1\A-masked-aa" --output <out> [--expect any]
python -m unittest Tools/VenueCapture/test_compare_masked.py
```

## Measured noise floor (static region, 15 views)

| Metric | min | median | max | Worst view |
|---|---|---|---|---|
| Static coverage of frame | 53.8% | 64.9% | 92.0% | look0 (min) |
| MAE (RGB levels, 0-255) | 0.0003 | 0.005 | 0.256 | look13 |
| p95 abs RGB | 0 | 0 | 2.0 | look13 |
| p99 abs RGB | 0 | 0 | 5.0 | look13 |
| SSIM | 0.9961 | 0.99998 | 0.9999998 | look13 |
| abs luma EV drift | 2e-7 | 2e-6 | 1.05e-4 | |
| Edge offset (px) | 0.003 | 0.011 | 0.032 | |

Reading: outside the water the venue renders essentially bit-identical between runs. The noise floor on land and sky is near zero, and look13 (leftover near-horizon glitter that survived the water mask) is the only view above 0.03 MAE. The old full-frame EV drift of up to 0.009 EV was water, not exposure.

## Proposed A/A acceptance (an A/A pair passes a view if all hold)

| Check | Proposed limit | Measured worst | Margin |
|---|---|---|---|
| Static coverage | >= 40% of frame | 53.8% | enough water-free land and sky to judge |
| MAE | <= 0.5 RGB levels | 0.256 | about 2x |
| p95 abs RGB | <= 3 | 2.0 | 1.5x |
| SSIM | >= 0.99 | 0.9961 | |
| abs EV drift | <= 0.005 EV | 0.0001 | far above measured so it only catches a real exposure fault |
| Edge offset | <= 0.10 px | 0.032 | 3x |

Candidate rule (B/C vs A, same mask): a view is `significant_change` only if a metric exceeds max(2 x that view's A/A floor, an absolute guard): MAE 0.25, p95 2, 1-SSIM 0.002, EV 0.01, edge offset 0.25 px, fraction of static pixels over 8 levels 0.5%. Anything below is `within_noise` and must not be reported as an improvement. A `significant_change` says only that the static region differs beyond A/A noise, not that it is better.

## Caveats

- One pair, one sky (Golden hour), one time step and one set of 15 poses. The floor must be re-measured for other skies, night, weather and a different GPU or driver.
- The floor is measured on pixels selected as stable in the same pair, so it is optimistic. A third A run, held out from mask building, would give an unbiased estimate. The fraction-over-8 metric is zero by construction for the A/A pair.
- Water, reflections and wake are not assessed by this tool; they need their own comparison.
- The horizon is derived from the camera matrices at the image aspect ratio (the sidecar `projection` aspect did not match 1920x1080 in the first sample, so only its vertical term is used). Poses that look steeply up or down have no usable horizon and fall back to colour and temporal tests only.
- Static-region identity says nothing about perceptual quality; the master plan's visual review and held-out-view tests still apply.
