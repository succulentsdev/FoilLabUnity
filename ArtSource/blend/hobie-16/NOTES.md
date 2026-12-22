# Hobie 16 master notes

Master: `H16_master.blend` (seeded by `Tools/BoatPipeline/builders/build_hobie-16.py`,
round-2 integrator pass 2026-12-15 after independent review FAIL).
Source textures: `textures/tex_hobie-16_*_basecolor.png`, referenced by
relative path, not packed.

## Identity / variant

- Class/US standard rig (IHCA hull 5.04 m, beam 2.41 m, mast spar 8.08 m,
  boom, no spinnaker). EU listing figures (5.11 m, mast height 7.92 m) are a
  different convention; do not mix.
- Livery target is Grant's own Hobie 16 (six reference photos in the
  gitignored pipeline workspace, `refs/grant-personal/`): white hulls,
  blue/navy/magenta triple stripe stepped at the bow, HOBIE 16 aft, black
  trampoline/frame/spars/rudder blades. **No towing straps, trailer, or
  storage gear** (explicit Grant instruction).
- Asymmetric banana-rocker hulls, flat/vertical outboard, curved inboard,
  deck flange lip, no daggerboards. Twin kick-up transom rudders.

## Structure (master contract)

- Collections: `EXPORT_HULL` (ships), `RIG_REFERENCE` (mast/boom/main/jib/
  rigging; never ships, Unity class bake owns animated spars/sails),
  `PIVOTS` (pivot empties only), `REFS`, `SCRATCH`.
- Pivots are empties: `Pivot_Mast`, `Pivot_Boom` (child of mast pivot),
  `Pivot_Rudder_Port/Stbd`, plus `Pivot_Rudder_Kickup_Port/Stbd` so kick-up
  is separate from steering. Blade + casting parented under the rudder
  pivot; `TillerBar` (crossbar + both tiller arms + root bosses, one
  connected linkage) parented under `Pivot_Rudder_Port`; driven node
  `Tiller` is its child, origin on the crossbar centreline.
- Materials are `Mat_*`; hull livery uses separate port/starboard textures
  so HOBIE 16 reads correctly on both sides.

## Known defects / honesty flags

- `hullBeam` 0.384 m and `hullDepth` ~0.60 m are estimates; no primary
  source. Modeled hull depth (bbox) is ~0.64 m after the round-2 bow
  upsweep; within spec tolerance, still flagged.
- Spec `draft` 0.735 m is rudder-tip depth, not published draft
  (0.25 m rudder-up). No authoritative rudder-down figure exists.
- No public dimensioned plan drawing or hull lines exist (IHCA drawings are
  held by World Sailing / Hobie Cat Co.), so `drawing_plan` overlay cannot
  be calibrated honestly; gate `--require-drawings both` will fail on plan
  until a source lands or a waiver is recorded. `drawing_side` is calibrated
  from the official Hobie side illustration using hull LOA; the illustration
  is not a measured drawing and is vertically compressed, so overlay IoU is
  indicative, not factory truth.
- Manifest pivots in `glb-boats.json` are stale vs spec/master (mast/boom/
  rudder heights). Registration will drift-block; drift must be named and
  accepted deliberately with Grant approval. Unity 180-degree Y-rotation /
  livery orientation screenshot still owed on first registration.
- Sail reference geometry (main/jib camber, batten layout) is proportioned
  from published areas and the official illustration, not a sailmaker plan.
- Deck nonskid was a flat material; BoatPBR detail added 2026-12-15 (below).

## BoatPBR (2026-12-15)

Applied in place via `Tools/BoatPipeline/apply_boat_pbr.py hobie-16`
(dry-run + apply reports, before/after inspection, gate, and side/iso_bow/top
renders in `Tools/BoatPipeline/workspace/hobie-16/progress/pbr/`). Derived
512px normal/ORM maps in `ArtSource/blend/_pbr/`, referenced `//../_pbr/`;
base colours/livery preserved, no scan albedo imposed. Sets by material:
`fiberglass` hull livery port/stbd, `diamondshapedgriptexture` deck nonskid,
`mattemetal` hardware + spar anodized, `alttrampolinefabric` trampoline,
`standardrope` trampoline lacing, `steelcable` rigging wire,
`weavepatterntrampolinefabric` rudder blades (carbon class). Kept untouched:
sails, batten, comptip. 9 materials applied, 4 kept.

Geometry unchanged: tris 42,980, verts 21,978, bounds/measured identical
before/after (LOA 5.0398 m, beam 2.4063 m), dimension audit PASS. Export
(hull-only, from ArtSource master, not registered): 32,816 round-trip tris,
all 7 round-trip checks PASS, GLB 4,562,284 bytes (512px PBR maps embedded;
was ~138 KB). Gate (`--require-export`, no status write): PASS except
drawing_plan coverage warn (waived, see above). Caveat: the workspace
`master.blend` copy was synced byte-identical, but its `//../_pbr/` relative
paths only resolve from `ArtSource/blend/hobie-16/`; render/export from the
ArtSource master.

## Director pass (2026-12-16)

Master edited in place from Grant's photos (workspace `refs/grant-personal/`,
gitignored); the builder script no longer reproduces it. Edit scripts and
renders are in `Tools/BoatPipeline/workspace/hobie-16/director/` (gitignored).

- Hull re-lofted to the side-profile drawing (`refs/grant-personal/12_side_drawing.png`,
  faired sub-pixel trace in `director/drawing_outline.json`, checked by
  `director/profile_check.py`: sheer within 6 mm, stem 5 mm, keel 8 mm except the
  raked transom corner). Deck z 0.214 amidships (was 0.39), 0.29 stern, 0.37 bow;
  keel -0.265, flat-outboard / curved-inboard section,
  shallow transom, convex stem, rolled deck lip with seam, livery repainted
  at 4096x1024 (navy/blue/mauve band 0.10 m, bow kink, HOBIE 16 in the band).
- Frame: black pylons, white deck bosses, silver corner castings, dolphin
  striker, three-piece black woven-mesh trampoline with laced seams.
- Rudders: gudgeons + pin, upper/lower castings, smooth paddle blade, silver
  tiller arms. Pivots, origins and parents unchanged.
- Sails (reference only, never ship): roach, 9 battens, seams, window.
  Areas are under target (main 11.9 m2, jib 4.03 m2); sail number is a
  placeholder.
- Tramp, frame, mast step and all pivots kept at their old heights. Waterline
  offset is now 0.265 (spec 0.245). Unity's `HobieRig.cs` shroud anchors
  (y 0.47) sit ~0.2 m above the new deck and need lowering on registration.
- Test export (not registered): 44,372 tris, all 7 round-trip checks pass.

Later the same day: hull ends and rudder re-fitted to two higher-resolution
close-ups of the drawing (`refs/grant-personal/13_*.png`, `14_*.png`). Targets
are in `director/drawing_outline_v2.json`, checked by `director/profile_check2.py`
(bow lip 3 mm, transom 7 mm, sheer 2 mm, keel 4 mm). Transom rakes 10 degrees,
bottom aft. Rudder side silhouette follows the drawing, shifted 0.04 m aft to
keep the pivots; blade tip z -0.63. Livery repainted from photos 10 and 04.
Test export: 46,216 tris.

### Unity look (2026-12-16, after registration)

- Registered with `export hobie-16 --tri-budget 50000 --register-unity --accept-drift`
  (drift = the two added `Pivot_Rudder_Kickup_*` manifest entries only).
- Sails never ship from the `.blend`. The in-game sail livery (white Dacron, H,
  sail number) is `make_unity_sail_textures.py` in this folder, written to
  `Assets/FoilLab/Resources/SailLivery/hobie16-{main,jib}-{a,b}.png` and picked
  up by `SailLivery.cs` / `ClassBoatView.SetupSailCloth`. Battens and seams are
  drawn by the cloth shader, not painted.
- `BoatMaterialDetails.cs`: the trampoline keeps its own black mesh map; the
  hull livery map is no longer tinted to 0.66 on top of the shader's own cap;
  `Mat_Deck_NonSkid` is treated as smooth gelcoat (the grit read as dirt).

## First-person polish (2026-12-21)

Master edited in place by `polish_first_person_2026_12_21.py` (run from this folder on the
pre-polish master); textures by `make_tramp_mesh_textures.py textures`.

- Trampoline: new tileable PVC-coated plain-weave set `textures/tex_hobie-16_tramp_mesh_{basecolor,normal,orm}.png`
  (512 px = 0.192 m tile, 4.8 mm pitch, open holes dark), sheen 0.2. Names keep `_tramp_` so Unity's
  `BoatMaterialDetails` keeps the map instead of tinting.
- Lacing: the flat white zig-zag ribbons are gone. New object `Trampoline_Lacing` (parented to `Hobie16`,
  EXPORT_HULL): 4.8 mm black braided line, 5-sided tube, laced through the existing grommets (centre seam and
  aft edge, grommets paired by nearest neighbour), dips into each grommet. Rope normal from `_pbr/standardrope`.
- Hems: black vinyl tape (was 0.45 grey). Hiking straps: black webbing with the weave normal. Grommets: stainless.
- Relinked three textures that pointed at a Windows temp folder (`Mat_Spar_Anodized` ORM, `Mat_Rigging_Wire`
  normal + ORM) to `//../_pbr/`.
- Export: `export hobie-16 --tri-budget 50000` (all 7 round-trip checks pass), 48,924 tris. The Linux bpy wheel
  has no Draco bridge, so Draco was applied after export with `gltf-transform draco` (4.94 MB; was 3.76 MB, the
  difference is the new tramp and rope maps). Not registered: pivots, nodes and material names are unchanged
  apart from the added `Trampoline_Lacing` node.
- Not compiled or checked in Unity.
