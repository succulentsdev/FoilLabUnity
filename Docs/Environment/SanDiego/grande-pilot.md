# Grande South | First real façade test

14 December 2026 · Local experiment only

## Decision

Use the existing building mesh as the geometric starting point. Direct photo projection was the better texture source on this 12 m wide by 39 m high west-facing panel. Treat the splat as an alternative source of appearance. Neither texture provides measured balcony geometry. Keep unsupported surfaces on existing materials. No Unity object, production asset or scene was changed.

## Geometry and camera checks

The aerial clip yielded 27 selected views in joint05 model 0 with median/p95 reprojection error 0.421/2.144 source pixels. These are 27 of 27 aerial views, not 27 of 27 views of the whole city. The other clips were tested in [joint registration](joint-registration.md). Their poses did not enter training.

Approximate local ENU meters use venue origin 32.709 N, 117.182 W. Cached [OpenStreetMap](https://www.openstreetmap.org/copyright) footprints via [OpenFreeMap](https://openfreemap.org/) place the two Grande crowns about 85 m apart. The crown pair sets north, scale and origin. The northern west roof corner of the B Street terminal supplies a tilt constraint. Roof heights are nominal, and the ground and tidal datums remain unresolved. The three controls establish a local hypothesis, short of the plan's 8–15 point geographic registration. Independent 3D distances to nominal references were approximately 7 m at Bayside, 11 m at Pacific Gate, 20 m at One America Plaza and 10 m at the other pier roof corner. These approximate manual markers test gross depth order only.

The test uses the central plane of the Grande South west face, clipped to 12 m of the 13 m OSM edge. The OBJ is local ENU, with origin [1053,930.5,73] m. The patch spans heights 59–98 m. A training-only depth sweep from -20 to +64 m minimized mean absolute channel deviation from the median rectified image. The best sampling offset was +17 m east, reducing disagreement from 5.13 to 3.29 levels out of 255. This is a local camera-to-surface correction with uncertain cause. It does not establish that the building should move. The OBJ retains the original plane. Uncorrected world-space viewing remains a limitation.

## Training and evaluation

Native-resolution undistorted 144 × 216 camera crops. Three unseen frames 548, 582 and 616 came from the excluded interval. Pose estimation tracked skyline points outside the target crop against the frozen solve, with 634/514/619 PnP inliers and median residuals of 0.54/0.60/0.60 px. No withheld color entered the bake or optimization. These are nearby interpolated views in the same lighting. No independent route, time-of-day or deck-height generalization has been established.

On the RTX 3080 the run took 5.46 seconds within the training and rendering loop. Peak PyTorch allocation was 57 MiB. Seed 42, Adam, 480 steps, batch 3 views. The 4212 Gaussians start on a fixed 36 × 117 grid in corrected sampling space with bounded positional residuals, optimized scales and RGB, fixed identity orientations and opacity 0.87. No view dependence, densification, pruning or exposure correction. Loss is masked smooth L1 in display RGB with coverage and displacement penalties. The mask excludes the panel perimeter. Offline orthographic rendering produces the Gaussian texture. The direct bake rejects color outliers and averages in linear RGB. Both outputs use the same UVs.

| Method | Masked PSNR at native resolution |
|---|---:|
| Constant training mean | 27.25 dB |
| Direct projection | 40.00 dB |
| Live splat | 38.07 dB |
| Baked splat | 34.54 dB |

The three test masks total 7327 pixels. A second comparison reloaded the actual exported PNGs. On 6844 pixels common to both placements, direct projection scored 40.09 dB with the correction and 31.01 dB without. The corrected splat bake scored 34.56 dB. This confirms the sampling correction matters. The 36 × 117 textures show floor bands but limited fine detail. The Gaussian export has noisy perimeter pixels outside the scoring mask. Do not use either patch as a final relightable material.

## Repeat

From FoilLab-hdrp, use fresh output folders. The prepared camera inputs and calibration are in D:/Tools/sailborne-recon/joint05. The first run is in D:/Tools/sailborne-recon/grande01/pilot1. Its OBJ files reference adjacent MTL and PNG files. panel.pt stores the splats in sampling coordinates, not an engine-ready asset. comparison.png shows the actual frame 582 rays at enlarged scale.

~~~powershell
$d = "D:/Tools/sailborne-recon"
$py = "$d/venv/Scripts/python.exe"
$train = "$d/gs/Scripts/python.exe"
$src = "sandiegogaussianreferences/sandiegodowntownaerialoldsailingshiptomidwayPOV.mp4"
$r = "$d/grande-repeat"
& $py Tools/VenueCapture/grande_prepare.py "$d/joint05" $src $r
& $py Tools/VenueCapture/grande_depth.py $r
& $train Tools/VenueCapture/grande_train.py $r pilot1
& $py Tools/VenueCapture/grande_export_check.py $r
~~~

To regenerate the source data, run aerial_pass.py and closer_pass.py with each source path and a new output directory. Pass the root, fresh run directory, closer frames folder and aerial frames folder to combine_downtown.py. Verify aerial model 0 and frame order before running aerial_screen.py on that directory. Inspect independent controls and the orientation before repeating the bake.

Next prioritize the sunny/closer pair for the Hyatt façades. Verify near quay corners, vertical lines and withheld roof points before baking. Build architectural relief only where independently supported by more than one view. Retain a new validation pass for the deck and chase views.
