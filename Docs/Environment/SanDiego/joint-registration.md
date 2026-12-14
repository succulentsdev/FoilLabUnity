# Downtown and sunny Hyatt joint registration

14 December 2026 · San Diego · Master plan §§6.1–6.3

## Inputs and exclusions

The experiment uses the existing local source sets from downtownsandiegofrommidwaytopastdowntown.mp4 and midwaytohyattsunny.mp4. No original capture was changed or uploaded. Source rights remain unverified for distribution. The two clips show different construction stages, lighting and viewpoints. They must retain distinct intrinsics.

The initial experiment used 27 moving views with the prior per-view regions, and 30 curated sunny frames with a skyline band at rows 220–651. The sunny mask avoids the marina but can include construction and some sky. The mask is for finding features only. Kept moving source frames 120–149 out of the solve along with sunny files f_0042, f_0045, f_0049 and f_0051. The sunny set was seen in earlier exploratory solves. Reserve a fresh final pass before any production claim.

## Exhaustive SIFT

COLMAP 4.2.1 used one SIMPLE_RADIAL camera per folder, 6144 requested SIFT features and guided exhaustive matching. Confirmed two distinct camera IDs. None of the 810 cross-video pairs survived verification. The largest two components had no common 3D track. Component counts cannot be added to claim a complete reconstruction.

| Component | Cameras | Median / p95 error in pixels | Focal length in pixels |
|---|---:|---:|---:|
| 1, sunny | 30/30 | 0.368 / 2.042 | 2231 |
| 2, moving | 27/27 | 0.677 / 2.704 | 464 |
| 0, discarded sunny subset | 5/30 | 0.194 / 1.179 | 5681 |

## Independent landmark alignment

Triangulated eight candidate roof locations within each component using manually picked roof features. Fit a seven-parameter similarity with Bayside, Grande North, Grande South, the Pacific Gate tip and a red roof. Reserved One America Plaza and both Hyatt roof candidates. No held-out landmark was used to refine this transform.

The following numbers are median pixel distances between a transferred 3D landmark and the independently marked roof in the destination clip. Values are scaled to 1080p. The 2–3 pixel goal applies only with sufficiently precise controls. Differences in visible roof edges and construction make these checks approximate.

| Withheld landmark | Moving to sunny | Sunny to moving |
|---|---:|---:|
| One America Plaza | 179 | 194 |
| Hyatt pitched roof | 163 | 116 |
| Hyatt flat roof | 289 | 228 |

The cross-video transform fails the independent test. The simple roof picks have within-pass median reprojection residuals up to 10.5 source pixels, and the sunny flat roof has only three picks. Treat individual magnitudes as diagnostic. The discrepancies substantially exceed manual marking uncertainty.

A second test uses the line through the Grande towers and the roughly 85 m footprint spacing as a scale reference. At that scale One America Plaza is about 161 m inland in the sunny solve and 3 m bayward in the moving solve. The cached [OpenStreetMap](https://www.openstreetmap.org/copyright) building data via [OpenFreeMap](https://openfreemap.org/) places it about 177 m inland. These are directional checks in the first camera horizontal plane. They are distinct from a georeferenced fit. The sunny solve also misplaces the far Hyatt roof. Elevation datum and water level remain unresolved. No diagnostic transform is approved for export.

## Repeat the experiments

Run in FoilLab-hdrp with fresh output folders. The first test reads the existing moving01 and A_curated34_SR inputs. Verify component IDs and frame order against the original run before reusing the manually picked locations. check_joint_roofs.py assumes sunny component 1 and moving component 2.

~~~powershell
$d = "D:/Tools/sailborne-recon"
$py = "$d/venv/Scripts/python.exe"
$c = "$d/colmap-4.2.1/bin/colmap.exe"
$j = "$d/joint-repeat"
$o = "$d/learned-repeat"
& $py Tools/VenueCapture/combine_downtown.py $d $j
& $py Tools/VenueCapture/check_joint_roofs.py $j
New-Item -ItemType Directory $o
Copy-Item "$d/joint02/list.txt" "$o/list.txt"
& $c feature_extractor --image_path "$j/images" --image_list_path "$o/list.txt" --database_path "$o/db.db" --ImageReader.single_camera_per_folder 1 --ImageReader.mask_path "$j/masks" --FeatureExtraction.type ALIKED_N16ROT --AlikedExtraction.max_num_features 4096 --FeatureExtraction.use_gpu 0 --FeatureExtraction.num_threads 2 --FeatureExtraction.max_image_size 1600
& $c exhaustive_matcher --database_path "$o/db.db" --FeatureMatching.type ALIKED_LIGHTGLUE --FeatureMatching.use_gpu 0 --FeatureMatching.num_threads 2
& $py Tools/VenueCapture/audit_cross_matches.py "$o/db.db"
& $py Tools/VenueCapture/map_joint_tracks.py $o $j
& $py Tools/VenueCapture/check_bridge.py $o
~~~

Original external folders are D:/Tools/sailborne-recon/joint01 and joint02. The first contains similarity.json with both normalized transforms, landmark coordinates and errors. The second uses 12 early views per clip to prioritize overlap. Learned feature extraction and matching ran on CPU because the COLMAP ONNX CUDA provider could not load. The separate gsplat environment was unchanged.

## Joint results with learned matching

The 24-view ALIKED and LightGlue overlap test verified 91/144 cross-video pairs and 1815 pairwise observations. The mapper put 12+12 images in one model with median 0.305 and p95 2.114 px. Only 11 reconstructed points crossed cameras. None had at least two observations from each clip. The moving-to-sunny transfer check across the early roofs missed by a median 358.5 px at 1080p, and some reverse projections landed behind the camera. Reject the merge.

Two additional sources arrived during testing. Kept all camera groups separate. For the closer source, downtownviewsandiegocloser.mp4, 875 frames decoded at 60 fps out of 876 nominal. Excluded frames 360–439. For sandiegodowntownaerialoldsailingshiptomidwayPOV.mp4, decoded 1167 frames at approximately 30 fps. Selected within frames 150–1049 to avoid the screen-recording transitions, reserving 540–629. Feature masks excluded the upper interface and water in the main skyline regions. Hand-drawn pier regions are approximate. Originals stayed local and rights remain unverified.

| Folder | Experiment | Outcome |
|---|---|---|
| joint03 | 47 views from 3 clips, SIFT | 0/720 cross pairs. Closer alone registered 20/20. |
| joint04 | 6 per clip, learned | Sunny and closer registered 6+6 in model 1, with 368 shared tracks and 255 supported by 2+ views per side. 0.605/2.096 px median/p95. No moving views in this component. |
| joint05 | 74 views from 4 clips, SIFT | 0/1989 cross pairs. Four separate models, including the 27/27 aerial model used for the pilot. |
| joint06 | 4 per clip, learned | Model 0 linked sunny and closer with 138 tracks. Model 1 registered 12/16 but all 62 shared tracks were air/move. No evidence of a reliable four-way bridge. |

The sunny/closer connection warrants further independent control checks. The aerial-only result supports the [first real local training experiment](grande-pilot.md). No combined camera set is approved for city-wide reconstruction.

The additional runs use the input lists stored in joint04 and joint06. For joint04 repeat the learned commands with the joint03 image and mask folders, one CPU thread, 1750 requested features and maximum image size 1100. For joint06 use joint05, one thread, 1152 requested features and maximum size 896. Use map_joint_tracks.py after matching, with the matching run and source run as arguments. check_bridge.py is specific to joint02.
