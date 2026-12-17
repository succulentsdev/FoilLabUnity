# FoilLab Boat Modeling, Blueprint & Geometry Correction Pipeline

Hybrid Blender modeling, lines-plan blueprint generation, reference-comparison, and geometry correction pipeline for **FoilLabUnity** and **succulentsdev/foil-lab**.

## Features
- **Fix Existing `.blend` / `.glb` Models**: Inspect dimensions, symmetry, topology, longitudinal curves, 9-station cross-sections, and structural clearances; deform hull stations via smooth PCHIP FFD, symmetrize, clean meshes, replace inaccurate foils/rudders/rigs, and upgrade PBR materials (`patch_model.py`).
- **Model Boats From Scratch**: Reusable naval architecture CAD + PBR library (`blender/boat_cad.py`) for lofted hulls, swept NACA foils, torpedo bulbs, recessed crew pods, rotating D-wing masts, twin-skin sails, crossbeams/trampolines, and UV liveries.
- **Two-Stage Naval Blueprint System**:
  1. **Target Specification Blueprint (`spec_envelope_blueprint.png`)**: Exact-scale side, plan, and transverse dimensional envelopes + pivot stations before modeling.
  2. **Measured 3D Blueprint (`model_blueprint.png`)**: Blender orthographic renders overlaid with pixel-accurate meter grids, `Z=0` waterline, pivot crosshairs, a vector **9-station Body Plan** sliced via `bmesh.ops.bisect_plane`, and color-coded Target-vs-Actual tolerance badges.
- **Reference Comparison & Silhouette Diffs**: Generates `comparison_board.png` and `overlay_*.png` (green match, red overhang, cyan missing silhouette + IoU metrics). Official drawings tagged `drawing_side`/`drawing_plan` with a manifest calibration block overlay at calibrated true scale (no bbox auto-fit) against rig-inclusive `side_full`/`top_full` ortho renders; see SKILL.md for the calibration schema.
- **Reviewer Gate**: `gate <slug>` aggregates inspection, drawing-overlay IoU, export GLB round-trip validation, and `review.md` sign-off into `gate.json` + the boat's section in `BOAT_AUDIT_STATUS.md`. Registration refuses waterline/`replace`/pivot drift unless `--accept-drift`.
- **Dual Driver**:
  - **Interactive Antigravity Skill** (`boat-modeling-pipeline`): zero external API keys needed — inspect blueprints & comparison boards visually in chat and iterate directly.
  - **Standalone Automated Vision-LLM CLI** (`auto-fix` / `auto-create`): pure-stdlib support for Gemini (`GEMINI_API_KEY`), Anthropic (`ANTHROPIC_API_KEY`), or OpenAI (`OPENAI_API_KEY`) with automatic checkpoint rollback.
- **Master-First**: Every boat's source of truth is a `.blend` master (workspace `master.blend` or tracked `ArtSource/blend/<slug>/*master*.blend`); inspect/render/overlay/gate run from the master and the GLB is baked from it, hull-only by default (class bake owns spars/sails), with GLB round-trip validation before manifest registration.
- **Two-Tier Output**: High-detail `master.blend` + game-ready `.glb` in FoilLab's coordinate frame (`+X` bow, `+Y` up, `+Z` starboard, `Y=0` static waterline, `Pivot_*` empties) registered into `Assets/StreamingAssets/boats/<slug>/model.glb` and `Assets/FoilLab/Data/Baked/boat/glb-boats.json`.

## Quick Start

### 1. Sync & Inspect an Existing Boat from `succulentsdev/foil-lab`
```bash
python3 Tools/BoatPipeline/boat_pipeline.py sync-foillab --boat ac40
python3 Tools/BoatPipeline/boat_pipeline.py inspect ac40
python3 Tools/BoatPipeline/boat_pipeline.py render ac40 --quality fast --transparent
python3 Tools/BoatPipeline/boat_pipeline.py blueprint ac40
python3 Tools/BoatPipeline/boat_pipeline.py compare ac40
```

### 2. Inspect & Patch Any Local `.blend` / `.glb` Model
```bash
python3 Tools/BoatPipeline/boat_pipeline.py init "Nacra 17" --blend path/to/boat.blend --refs path/to/refs/
python3 Tools/BoatPipeline/boat_pipeline.py inspect nacra-17
python3 Tools/BoatPipeline/boat_pipeline.py render nacra-17 --transparent --clay
python3 Tools/BoatPipeline/boat_pipeline.py blueprint nacra-17
python3 Tools/BoatPipeline/boat_pipeline.py compare nacra-17
python3 Tools/BoatPipeline/boat_pipeline.py patch nacra-17 --patch Tools/BoatPipeline/workspace/nacra-17/patch_iter_01.json
```

### 3. Model a Boat Procedurally (`build_<slug>.py`) & Export to Unity
```bash
python3 Tools/BoatPipeline/boat_pipeline.py init "AC40" --refs path/to/refs/
python3 Tools/BoatPipeline/boat_pipeline.py build ac40 --script path/to/build_ac40.py
python3 Tools/BoatPipeline/boat_pipeline.py inspect ac40
python3 Tools/BoatPipeline/boat_pipeline.py render ac40 --quality showcase
python3 Tools/BoatPipeline/boat_pipeline.py export ac40 --tri-budget 50000 --register-unity
```

### 4. Standalone Vision-LLM Auto Loop (Optional)
```bash
export GEMINI_API_KEY=...
python3 Tools/BoatPipeline/boat_pipeline.py auto-fix ac40 --max-iters 4
python3 Tools/BoatPipeline/boat_pipeline.py auto-create "AC40" --refs path/to/refs/ --max-iters 5
```

### 5. Camera-Matched Side Scan Against Reference Photos

Fits the hull to a traced reference photo (solving the boat's heel, pitch and yaw plus scale and offset), renders the boat in
Blender from that camera, and reports where the outline is still off:

    python Tools/BoatPipeline/boat_pipeline.py side-scan <slug> [--scan spec.json] [--input master.blend]

A scan spec lives at `ArtSource/blend/<slug>/refs/side_scan_<name>.json`: the photo path, the hull outline hand-traced in photo
pixels in groups (`deck`, `stem`, `bottom`, `transom`, plus any not to fit, e.g. `waterline`), `fit_groups` and `tolerance_m`.
Trace on gridded zoomed crops to a couple of pixels. Outputs in `workspace/<slug>/comparisons/side_scan/`: `<name>_scan.png`
(photo + matched render + fitted outline + points, green ok / red off / blue not fitted), `<name>_render.png`,
`<name>_pose.json`, `side_scan.json`. Exits 1 if any fitted point is off by more than `tolerance_m`. Code: `bp_side_scan.py`,
`blender/hull_mesh_dump.py`, `blender/render_matched.py`. Telephoto photos only (scaled orthographic camera).

## Coordinate Frame Contract
- **Blender (`.blend`)**: `1 unit = 1 m`, `+X` Bow, `-X` Stern, `+Y` Port, `-Y` Starboard, `+Z` Up, `Z = 0` Static Waterline.
- **glTF / FoilLabUnity (`.glb`)**: `+X` Bow, `+Y` Up, `+Z` Starboard, `Y = 0` Static Waterline (`z_gltf = -y_blender`, `y_gltf = z_blender`).
- **Blender Version Compatibility**: Tested headless on Linux Blender `4.0.2` and compatible with Windows Blender `5.x` (`BLENDER_PATH` env var supported).

## Running Tests
```bash
python3 -m unittest discover -s Tools/BoatPipeline/tests -v
```
