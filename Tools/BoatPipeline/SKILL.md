---
name: boat-modeling-pipeline
description: Model realistic sailing/foiling boats from scratch (e.g. "model me an AC40"), generate naval architecture blueprints, or inspect and fix existing .blend/.glb boat models against real reference photos and FoilLab/FoilLabUnity dimensions.
---

# Boat Modeling, Blueprint & Geometry Correction Skill

Use this skill whenever the user asks to:
- Model a new boat from scratch (e.g. `"model me an AC40"`, `"build a realistic Moth"`, `"create an IMOCA 60"`).
- Compare an existing `.blend` / `.glb` boat model (or a boat from `succulentsdev/foil-lab`) against real reference photos and fix geometry, proportions, foils, rig, symmetry, or PBR materials.
- Generate naval blueprints, cross-section body plans, silhouette diff overlays, or export game-ready `.glb` + high-detail `master.blend` assets for `FoilLabUnity` (`Assets/StreamingAssets/boats/` + `Assets/FoilLab/Data/Baked/boat/glb-boats.json`).

## Pipeline Location & Entrypoint
- CLI entrypoint: `Tools/BoatPipeline/boat_pipeline.py` (inside `/home/antigravity/succulentsdev/FoilLabUnity`, or locate via repo root).
- CAD/PBR library for procedural builder scripts: `Tools/BoatPipeline/blender/boat_cad.py`.
- All working files go inside `Tools/BoatPipeline/workspace/<slug>/` (gitignored).

## Architecture: .blend Master -> Baked GLB (every boat)

The `.blend` master is the source of truth for every boat (workspace `master.blend` from a builder, or tracked `ArtSource/blend/<slug>/*master*.blend` like the F27). Inspect/render/blueprint/compare/gate run from the master; the shipped GLB is baked from it. **Hull-only export is the default**: the class bake owns animated mast/boom/sails/crew, so the GLB carries hull/platform/appendages/hardware only (`--no-hull-only` only for studio or a class with no bake). Pivot-named spar meshes become pivot empties in the GLB so manifest pivots and parented hardware (`Tiller`, `Furler_Drum`) survive. Export re-imports the GLB and validates tris/bounds/pivots/no-rig-meshes/driven nodes before registration; registration refuses waterline/`replace`/pivot drift without `--accept-drift`. `replace` names **bake** meshes to hide, not GLB nodes. Manifest pivots are a QA/register contract, not read at runtime.

## Coordinate & Pivot Contract (Enforce Strictly)
- **Blender (`.blend`)**: `1 unit = 1 m`, `+X` Bow, `-X` Stern, `+Y` Port, `-Y` Starboard, `+Z` Up, `Z = 0` Static Waterline (hull bottom rests at `Z = -waterlineOffsetY`).
- **glTF / FoilLabUnity (`.glb`)**: `+X` Bow, `+Y` Up, `+Z` Starboard (`z_gltf = -y_blender`, `y_gltf = z_blender`), `Y = 0` Static Waterline.
- **Pivots**: `Pivot_Mast`, `Pivot_Boom`, `Pivot_Rudder` (or `_Port`/`_Stbd`), `Pivot_Foil_Port`/`_Stbd`, `Pivot_Centerboard`, `Pivot_Keel`, `Daggerboard_Port`/`_Stbd`. Always author `pivots` in `spec.json` in glTF `[x, y_up, z_stbd]` and place Blender empties via `boat_cad.place_pivots()`. Inspection gates pivot diffs at `tolerances.pivot_m` (default 0.02 m) and waterline offset at `tolerances.waterline_m` (default 0.02 m); bow must be `+X`.
- **Driven node names**: Unity drives GLB nodes named exactly `Tiller` (child of `Pivot_Rudder`) and `Furler_Drum`; preserve name + hierarchy or hardware silently reverts to procedural stand-ins.
- **Dimension bases**: declare `loaIncludes` (`hull`|`hull_deck`|`sprit`|`full`) and `beamIncludes` (`hull`|`hull_deck`/`racks`|`appendages`|`full`) in spec when LOA/beam are not plain hull/hull+deck. Inspection reports every candidate and gates only the declared basis, never the closest to spec. `mastHeightBasis` is `spar` or `air_draft`.

---

## Workflow A: Correcting an Existing `.blend` / `.glb` or `foil-lab` Boat

1. **Load model + refs into workspace**:
   - From `succulentsdev/foil-lab`:
     ```bash
     python3 Tools/BoatPipeline/boat_pipeline.py sync-foillab --boat <slug>
     ```
   - From a local `.blend` / `.glb`:
     ```bash
     python3 Tools/BoatPipeline/boat_pipeline.py init "<Name>" --blend <path> --refs <refs_dir_or_file>
     ```
   - If `< 3` reference photos exist in `workspace/<slug>/refs/`, search/download crisp side-profile, bow-quarter, stern-quarter, and overhead photos and tag their roles (`side`, `bow_quarter`, `stern_quarter`, `top`, `bow`, `stern`) in `refs/refs_manifest.json`.

2. **Baseline inspection, multi-view renders, blueprint & comparison**:
   ```bash
   python3 Tools/BoatPipeline/boat_pipeline.py inspect <slug>
   python3 Tools/BoatPipeline/boat_pipeline.py render <slug> --views all --quality fast --transparent --px-per-m 120
   python3 Tools/BoatPipeline/boat_pipeline.py blueprint <slug> --iteration 0
   python3 Tools/BoatPipeline/boat_pipeline.py compare <slug>
   ```
   *(Tip: pass `--clay` to `render` when checking surface dents, hard chines, or foil intersections.)*

3. **Visual Critique (Mandatory `view_file` inspection)**:
   - Open and inspect **all** of:
     - `Tools/BoatPipeline/workspace/<slug>/inspection.json`
     - `Tools/BoatPipeline/workspace/<slug>/blueprints/model_blueprint.png`
     - `Tools/BoatPipeline/workspace/<slug>/comparisons/comparison_board.png`
     - Key reference photos in `Tools/BoatPipeline/workspace/<slug>/refs/`
   - Evaluate every point of the **10-Point Naval Architecture Rubric**:
     1. **Silhouette & Proportions**: `LOA`, `Beam`, `Hull Depth`, `Draft`, `Mast Height`, `Foil Span` vs `spec.json`.
     2. **Bow Profile & Rake**: Plumb / reverse wave-piercing / spoon / raked forefoot & stem thickness matching refs.
     3. **Sheerline vs. Keel Rocker**: Never leave curved decks flat or flat decks curved; verify sheer drop and bow/stern rocker against `side.png` + real side ref.
     4. **Cross-Sections, Chines & Bustle**: Inspect the 9-station **Body Plan** on `model_blueprint.png` for authentic hull chine height, tumblehome/flare, undercut flanks, and centreline bustle.
     5. **Appendages & Structural Clearances**: Foil arm arch & knee bend, bulb & T/J/L wing span/sweep, rudder rake & elevator, catamaran/trimaran bridgedeck/pylon vertical clearance. Verify rounded NACA leading edges face `+X` bow.
     6. **Port / Starboard Symmetry**: Check bow/stern ortho renders + `symmetry.rms_m` (`<= 0.03 m` unless class is intentionally asymmetric).
     7. **Deck, Cockpits, Crossbeams & Trampolines**: Recessed crew pods, spine fairing, collars, no floating detached parts (`detached_warning`).
     8. **Rig, Mast, Bowsprit & Sails**: Mast chord/taper/rake, sprit alignment, sail camber/roach.
     9. **PBR Materials & Livery**: Realistic clear-coat gelcoat/metallic paint, carbon twill weave, matte non-skid, clean team livery.
     10. **FoilLab Technical Contract**: Outward normals (`inverted_objects == []`), clean manifold topology, accurate `Pivot_*` positions.

4. **Apply Fixes & Iterate**:
   - **If a procedural builder (`workspace/<slug>/build_<slug>.py`) exists**: prefer editing the station tables / appendage parameters / materials in `build_<slug>.py` and rebuilding:
     ```bash
     python3 Tools/BoatPipeline/boat_pipeline.py build <slug>
     ```
   - **Otherwise (direct `.blend` / `.glb` mesh surgery)**: author `workspace/<slug>/patch_iter_N.json` using `patch_model.py` operations (`align_frame`, `scale_to_spec`, `deform_hull_stations`, `symmetrize`, `transform_objects`, `delete_objects`, `replace_part`, `clean_mesh`, `upgrade_materials`, `sync_pivots`, `python_hook`) and run:
     ```bash
     python3 Tools/BoatPipeline/boat_pipeline.py patch <slug> --patch Tools/BoatPipeline/workspace/<slug>/patch_iter_N.json
     ```
   - Re-run `inspect` → `render --transparent` → `blueprint --iteration N` → `compare` and re-inspect with `view_file` until **0 blocking issues**, **0 major defects**, and all dimension/symmetry/normal checks pass.

5. **Two-Tier Export & Studio Polish**:
   - Render a high-detail studio showcase (`--quality showcase --views showcase`) and inspect `iso_bow.png` / `full_rig_iso.png`.
   - Export game-ready `.glb` (and optionally register into FoilLabUnity if requested):
     ```bash
     python3 Tools/BoatPipeline/boat_pipeline.py export <slug> --tri-budget 50000 --register-unity
     ```
     *(Hull-only is the default; `--no-hull-only` only for studio/full-rig GLBs or a class with no bake.)*

---

## Official-Drawing Overlay + Reviewer Gate

Tag official drawings `drawing_side` / `drawing_plan` in `refs/refs_manifest.json` and add a calibration block (pixels in the original image). Drawing overlays are calibrated true scale, never bbox auto-fit; uncalibrated drawings report `calibration_missing`.

```json
{"file": "drawing_side.png", "role": "drawing_side",
 "calibration": {"p1_px": [250, 320], "p2_px": [750, 320], "distance_m": 5.04,
                 "origin_px": [500, 300], "waterline_y_px": 300,
                 "bow_direction": "right", "view": "side_full"}}
```

`origin_px` is the world-origin projection (x=0 at waterline for side, x=0 at centreline for plan; plan uses `centerline_y_px` + `port_direction`). Instead of `origin_px`, `bow_x_px` + `bow_world_x_m` + `waterline_y_px`/`centerline_y_px` works. Optional `silhouette_polygon_px` overrides line-art silhouette extraction. Render `side_full`/`top_full` (rig-inclusive ortho, in `--views all`) at a fixed `--px-per-m`/`--ortho-scale` so before/after and drawing overlays share scale; `compare` reports per-drawing IoU, length error %, and station top/bottom errors in metres.

Reviewer gate (independent sign-off in `workspace/<slug>/review.md` with a `Verdict: PASS` line):

```bash
python3 Tools/BoatPipeline/boat_pipeline.py gate <slug> --require-drawings both --require-export
```

Aggregates dimensions/symmetry/normals/detached/pivots/waterline/orientation, drawing IoU (default min `tolerances.drawing_iou_min` = 0.70), export round-trip validation, and review verdict; writes `workspace/<slug>/gate.json` and updates the boat's managed section in `BOAT_AUDIT_STATUS.md`. `--no-review` is provisional only. Export re-imports and validates the GLB by default (`--skip-round-trip` to bypass); registration refuses waterline/`replace`/pivot drift vs the Unity manifest unless `--accept-drift` is passed. Default tri budget is 50000.

## Workflow B: Modeling a Boat From Scratch (e.g. `"model me an AC40"`)

1. **Gather Authoritative Specs & Real Reference Photos**:
   - Use `google_search` if needed to confirm exact class dimensions (LOA, beam, hull depth, draft, mast height, foil span, rig type) and find 4–6 clean multi-angle reference photos (side elevation, bow quarter, stern quarter, overhead deck/plan, appendage detail).
   - Initialize the workspace:
     ```bash
     python3 Tools/BoatPipeline/boat_pipeline.py init "<Boat Name>" --refs <refs_dir> [--loa ... --beam ...]
     ```
   - Inspect `workspace/<slug>/blueprints/spec_envelope_blueprint.png`.
   - **Optional Reference-Conditioned Blueprint**: If helpful for complex deck/foil proportions before writing CAD stations, call `generate_image` conditioned on the real reference photos to produce a clean side/top/bow orthographic naval guide image (`target_blueprint.png`), treating `spec.json` and real photos as numeric ground truth.

2. **Write Procedural Builder (`workspace/<slug>/build_<slug>.py`)**:
   - Use `Tools/BoatPipeline/blender/boat_cad.py` (`sys.path.insert(0, os.environ["BOAT_BLENDER_DIR"])`) to build cleanly organized collections (`Hull`, `Appendages`, `Deck`, `Rig`, `Pivots`):
     - `build_lofted_hull` with smooth PCHIP station tables (`u`, `halfBreadth`, `keel`, `sheer`, `chineHeight`, `chineBreadthFrac`, `bustleWidth`, `crown`, `fullness`)
     - `carve_cockpit_recess` for recessed crew pods / cockpit trenches
     - `build_swept_foil` + `build_torpedo_bulb` for curved canting foil arms, T/J/L wings, rudders, elevators
     - `build_bowsprit`, `build_mast`, `build_sail` (with realistic draft/camber or twin-skin), `build_catamaran_beam_and_tramp`
     - `mat_gelcoat`, `mat_metallic_paint`, `mat_carbon_fiber`, `mat_nonskid_deck`, `mat_metal`, `paint_hull_livery` + `mat_image_pbr`
     - `place_pivots` from `spec["pivots"]`
   - Save `master.blend` to `sys.argv[sys.argv.index("--") + 1]`.

3. **Build, Inspect, Blueprint, Compare & Iterate in Three Phases**:
   - Run `build` → `inspect` → `render --transparent` → `blueprint` → `compare`, then visually inspect `model_blueprint.png` and `comparison_board.png` via `view_file`.
   - **Phase 1 (Iterations 0–1)**: Nail hull silhouette, bow stem profile, sheerline curve, keel rocker, cross-section Body Plan, and main dimensions within tolerances.
   - **Phase 2 (Iterations 2–3)**: Refine chines/bustle, cockpit recesses, foil arm arch/cant/wing sweep, torpedo bulbs, rudder T-foil & A-frame fairing, mast, bowsprit, sails, and `Pivot_*` locations.
   - **Phase 3 (Iteration 4+)**: Upgrade PBR shaders (carbon weave, metallic/clearcoat paint, deck non-skid, UV livery textures), render `--quality clay` to verify flawless surface shading, then render `--quality showcase` and run final `export`.

## Critical Render & Critique Safeguards
- **Hull-Only vs. Full-Rig Framing**: `render_views.py` excludes tall masts/sails from bounding boxes for `side`, `top`, `bow`, `stern`, `bottom`, and `iso_bow` so the hull fills the frame; `side_full`/`top_full` are rig-inclusive ortho for drawing overlays and `full_rig_iso` frames the entire rig. Pass `--px-per-m`/`--ortho-scale` for fixed-scale before/after renders.
- **No Unintended Flat Decks**: Explicitly verify `longitudinal_curves.sheer_drop_m` and `rocker_bow_m` against real side photos.
- **No Backwards Foils**: Verify rounded NACA leading edges face `+X` (bow) and sharp trailing edges face `-X` (stern).
- **Standalone Automated Mode**: If the user has `GEMINI_API_KEY`, `ANTHROPIC_API_KEY`, or `OPENAI_API_KEY`, `auto-fix` / `auto-create` can also run the loop autonomously.
