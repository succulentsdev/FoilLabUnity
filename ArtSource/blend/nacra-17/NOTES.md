# Nacra 17 master (modular port of foil-lab build_nacra-17.py v6)

Master: `Nacra17_master.blend` (built, not hand-edited: edit the module, rebuild). 1 unit = 1 m, +X bow, +Y port, Z=0 waterline.

## Commands (run from this folder; Blender = D:/Blender/blender.exe, 5.x)
- Build: `blender -b --python build_master.py -- Nacra17_master.blend`
- Render: `blender -b Nacra17_master.blend --python render_views.py -- <abs_out_dir> [--views side,top,...] [--rig] [--clay] [--engine cycles]`
  Views: side top bow stern iso_bow iso_stern low_bow tramp_close board_close rudder_close (1600x1000, Eevee). `side` is from starboard so the bow is on the right.
  Use an ABSOLUTE out dir. `python contact_sheet.py <png_dir> [out.png]` tiles a folder (Pillow).
- Lint: `blender -b Nacra17_master.blend --python lint_master.py` (non-zero exit on FAIL).
- Export (later): `python Tools/BoatPipeline/boat_pipeline.py export nacra-17`.

## Structure
Collections: EXPORT_HULL (Hull, Frame, Trampoline, Daggerboard_Port/Stbd, Rudder_Port/Stbd, TillerBar), RIG_REFERENCE (Mast, Boom, Rig_Wires; never ships),
PIVOTS (empties Pivot_Mast, Pivot_Boom [child of mast], Pivot_Rudder_Port/Stbd), REFS, SCRATCH.
Rudder blade meshes (Rudder_*) are children of Pivot_Rudder_* (Unity yaws those pivots); Mast/Boom meshes are children of their pivot empties.
Daggerboard_* stay meshes whose origin is the pivot (export keeps Daggerboard_ names as pivots). TillerBar is a static crossbar in EXPORT_HULL
(no node named `Tiller` yet; Unity falls back to its stand-in as in v6). Materials keep v6 names (no Mat_ prefix required by export/Unity).

## Modules (one owner per area; edit in parallel)
- n17_common.py: dimension tables (LOA, KEEL, SHEER, CROWN, W_OUT, W_IN, beam/board stations), interp, new_obj, new_empty, loft, merge, beam_along,
  foil_section, rounded_rect, crown_at, station_xs, deck_z, init_derived() (sets C.FRAME_Z, C.REAR_Z, C.STEP_Z, C.SPRIT_TIP; read as `C.X`, never `from ... import X`).
- n17_materials.py: make_materials() -> livery, deck, hardware, tramp, foil.
- n17_hull.py: build_hull, hull_section, mound (beam landings, board case mounds).
- n17_platform.py: build_frame (beams, step, striker, sprit, bridles), build_trampoline, oval, end_round.
- n17_appendages.py: build_daggerboard, build_rudder -> (pivot, blade), build_tillerbar, fillet_path.
- n17_rig.py: build_mast -> (Pivot_Mast, Mast, Pivot_Boom, Boom), build_rig_wires.
- build_master.py: entry point, collections, normals, report. lint_master.py note: foil LE check assumes the loft ring layout (rudder blade starts at vert 196).

## Baseline (v7_baseline = v6 geometry)
Verts identical to v6 (max diff 0); 41136 tris (37296 export + 3840 rig). Lint known: Hull has 120 non-manifold edges (open bases of the 6 mounds).
Renders: Tools/BoatPipeline/workspace/nacra-17/renders/v7_baseline/{mat,clay}, contact_mat.png, contact_clay.png.

## Status 2026-12-18 (v11, registered)

Rebuilt from v6 in three critique passes against Grant's 7 race photos (CRITIQUE_v7.md, CRITIQUE_v9.md; refs in the
gitignored `Tools/BoatPipeline/workspace/nacra-17/refs/`). Egg-section hulls 0.49 m wide / 0.57 m deep (photo-scaled,
no published figure), fair domed deck, crisp near-plumb stem; aero front beam, mesh tramp with lacing and straps,
gennaker sock, traveller, foot straps; T-foil rudders with cassette/bulb/elevator; painted white + navy livery (no hull numerals; Grant removed the "17" decal).
Lint PASS. Export: 57,908 tris, Draco, ~10.7 MB (4k livery/deck PNGs), all round-trip checks pass. Manifest
`replace` now hides the bake's hull_nacra17, frame_nacra17, tramp_nacra17. Pivot drift accepted: rudder stocks moved
inboard to y ±1.05 (hull centreline moved with the wider hull), daggerboard/mast heights follow the new deck.

Open:
- `HullWaterlines.Generated.cs` Nacra table is still v6's: the bake can't read Draco GLBs (already blocked by Hobie 16).
- Not checked in Unity yet (livery orientation, bake leftovers such as unnamed small meshes, crew foot positions on the
  wider hulls). Stem has no distinct reverse rake; foot straps still a little handle-like; tramp reads flat black far off.
