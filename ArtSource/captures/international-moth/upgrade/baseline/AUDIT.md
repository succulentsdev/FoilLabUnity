# International Moth - Step 1 baseline audit

Model audited: `ArtSource/blend/international-moth/InternationalMoth_master.blend` (unchanged), 2026-12-17.
Renders (identical fixed cameras, `render_views.py`): `01_side 02_top 03_bow 04_stern 05_hero 06_foils_closeup` (+ `07_side_hull` hull zoom) in this folder.
Raw numbers: `measurements.json`. Targets and sources: `ArtSource/blend/international-moth/dimensions.json`.
Scene: 1 unit = 1 m, Blender +X bow / +Y port / +Z up, Z=0 bare-boat waterline, 17,472 tris total (hull 10,084), 9 materials, no modifiers except SOLIDIFY on tramps/straps.

Grant's NOTES.md rulings (shallow near-plumb bow, constant 2 cm deck-edge bevel, fair keel, wing roots x -0.20..-1.14 swept aft ~41 deg dihedral, rudder stock x -2.027, mast 0.96 / main foil 1.48 from bow, 0.35 m gantry) are treated as fixed and are NOT listed as errors below.

## (a) Dimensions: model vs target

| Dimension | Model | Target | Err % | Flag | Basis |
|---|---|---|---|---|---|
| LOA (hull, excl. gantry/bowsprit) | 3.355 | 3.355 | +0.0 |  | class rule 6.1 |
| Hull max beam | 0.35 | 0.35 | +0.0 |  | estimate (no public lines) |
| Hull depth keel to foredeck crown | 0.422 | 0.42 | +0.5 |  | NOTES pass 9 ruling (~0.43) / thesis 0.40 |
| Overall beam over racks | 2.318 | 2.25 | +3.0 | **FLAG** | class rule 6.2 (max) |
| Mast spar length | 6.243 | 6.25 | -0.1 |  | class rule 8.1 |
| Mast station from bow | 0.96 | 0.96 | +0.0 |  | NOTES pass 4 |
| Boom length | 2.271 | 2.25 | +0.9 |  | estimate |
| Sail luff (head z 6.609 - tack z 0.458) | 6.151 | 5.15 | +19.4 | **FLAG** | class rule 9.2 (<=5.185) |
| Sail area, projected (one side) | 7.957 | 8.25 | -3.5 | **FLAG** | class rule 9.1 (max) |
| Sail area, mesh surface (one side) | 8.083 | 8.25 | -2.0 |  | class rule 9.1 (max) |
| Main foil span | 0.95 | 0.95 | +0.0 |  | published 0.85-0.99 |
| Main foil total chord (foil+flap) | 0.1224 | 0.12 | +2.0 |  | published |
| Main foil thickness (mm) | 9.9 | 14.4 | -31.2 | **FLAG** | 12% x 120 mm, published |
| Main foil t/c | 0.0809 | 0.12 | -32.6 | **FLAG** | published 10-12% |
| Main strut length below hull | 0.9994 | 1 | -0.1 |  | estimate |
| Main strut thickness (mm) | 14.4 | 14 | +2.9 |  | published ~12% |
| Main foil station from bow | 1.48 | 1.48 | +0.0 |  | NOTES pass 4 |
| Rudder foil span | 0.7 | 0.7 | +0.0 |  | published 0.63-0.70 |
| Rudder foil total chord | 0.1122 | 0.11 | +2.0 |  | published |
| Rudder foil thickness (mm) | 9 | 13.2 | -31.8 | **FLAG** | 12% x 110 mm |
| Rudder foil t/c | 0.0802 | 0.12 | -33.2 | **FLAG** | published |
| Rudder foil depth below Z=0 | 0.9873 | 0.98 | +0.7 |  | spec |
| Rudder stock aft of transom | 0.3495 | 0.35 | -0.1 |  | NOTES pass 15 (x -2.027) |
| Rudder stock station from bow | 3.705 | 3.705 | +0.0 |  | NOTES pass 15 |
| Gantry extent aft of transom | 0.3413 | 0.35 | -2.5 |  | NOTES pass 15 |
| Tiller + extension length | 1.224 | 1.3 | -5.9 | **FLAG** | estimate (1.1-1.5) |
| Wand length (pivot to paddle tip) | 1.587 | 1.5 | +5.8 | **FLAG** | photo-derived, NOTES pass 4/8 (1.1-1.55) |
| Bowsprit length | 0.4841 | 0.48 | +0.9 |  | estimate |

Reading the flags:
- Overall beam 2.318 m is 3.0 % over (and therefore illegal under) the 2.25 m class limit; trim the tip reach ~3.4 cm per side, keeping the ruled roots/dihedral.
- Sail luff 6.15 m vs class max 5.185 m is the largest real error: the sail is a tall narrow triangle (head x 0.39 z 6.61; tack x 0.71 z 0.46; clew x -1.56 z 0.50; straight leech, no roach). To reach 8.25 m2 inside a 5.185 m luff the real sail is wider/square-topped.
- Foil/rudder thickness: 8 % t/c (9-10 mm) vs the published ~12 % (14 mm).
- Tiller and wand flags are estimate-only (no public figures). Wand 1.52 m is the photo-derived value from NOTES pass 4/8; leave unless Grant rules.
- Not flagged but low confidence: hull beam 0.35, boom 2.27, strut chords. Hull depth/length OK.

## (b) Visual shortcuts that read CG / toy-like (ranked by visual impact)

1. **Mainsail is a plain white triangle** (`Mainsail_Reference`, 260 polys): luff 6.15 m, straight leech, no roach or square-top head, no headboard, tack/clew fittings, or leech line; the flat bright-white silhouette dominates every view.
2. **Sail surface is a single flat material** (`Mat_Sail_Main`: constant 0.82/0.84/0.86, rough 0.55, no texture): no battens or batten pockets, no clear window, no seams/panel lines, no cloth weave or film translucency, no sail number/insignia, and only one UV map.
3. **Foils are flat rectangular slabs**: `Foil_Main` / `Foil_Rudder` are constant-chord rectangles, 168 tris, t/c 8 % (9.9 / 9.0 mm), no section camber, no leading-edge radius profile, no taper, no tip shape. The flap is a separate 2-3 mm slab (`Foil_Flap_*`, thickness 0.0025 / 0.0023) with a visible gap; no gap seal or hinge detail.
4. **Struts are constant-width plain rectangles**: `Daggerboard` (0.178 x 0.014 x 1.447) and `Rudder` (0.134 x 0.013 x 1.297) are 168-tri slabs with a square leading edge and square foot, no taper, no fairing, no strut-to-foil fuselage/junction fairing at the T, no bottom radius.
5. **Hull is a smooth featureless white capsule**: `Hull` has one uniform white gelcoat, no cockpit recess/footwell, no deck non-skid, no visible mould/sheer line break, no aero fairing detail on the foredeck, no hatch or inspection port, no class insignia/sail number. (Shape is Grant-ruled; the listed items are detail, not shape.)
6. **Tramps are dead-flat dark planes** (`Trampoline_*`, 128 tris + solidify): no sag/catenary between bars, no visible lacing or stitch line at render distance, uniform near-black, no weave read, no binding tape on the edges, no cut-outs; the two rectangles read as sheet metal.
7. **Rack/wing frame is plain 12-sided straight tubes** (`Rack_Frame_*`, `Rack_Cross_Rear_*`, `Rack_Outer_*`; 14 polys each): constant diameter, no tube-end caps/plugs, no tapered or curved outer tube, no joints/lugs, no under-wing diagonal struts (omitted since pass 3), no fixing blocks to the hull.
8. **Mast is a near-cylindrical tube** (`Mast_Reference`, 48 polys, ~52 mm athwart): no taper, no oval/foil section, no hounds, no spreader/shroud attachment hardware (shrouds end on a dot), no head sheave or masthead plug, no mast-base sleeve; `Deck_Step_Casting` is a blob.
9. **Standing rigging is thin flat grey lines** (`Stay_Reference_*`, 44 tris each, `Mat_Rigging_Wire`): no terminals, thimbles, lashings, or shroud adjusters, no catenary/tension variation; forestay ends on a stub instead of a hull-bow fitting.
10. **Wand and bowsprit are bare sticks**: `Wand` is a 44-tri carbon rod with a 12-tri block paddle (`Wand_Paddle`), no foam float shaping, no boom-like taper, no rubber line; `Bowsprit` is a 60-tri stub; `Deck_Wand_Linkage` (864 tris) reads as a bar not a pushrod + bellcrank under a fairing.
11. **Gantry and rudder head are plain 14-poly boxes** (`Gantry_Frame_*`, `Gantry_Head_*`, `Gantry_Head_Cross`): no rudder cassette/bearing, no carbon tube section, no pintles, no tiller-to-stock joint or extension telescoping/universal joint/grip on `Tiller` (60 tris).
12. **Missing rig control hardware**: no vang, no Cunningham, no outhaul, no boom-end fittings, no mainsheet blocks/ratchet, no camber inducer; `Deck_Mainsheet_Bridle` and `Deck_Control_Line_*` are generic (700 tris each, uniform thin cord with no blocks/cleats on the line).
13. **Materials are texture-borrowed and flat**: `Mat_Carbon`/`Mat_Foil_Carbon` use the trampoline-fabric weave normal (not a carbon twill/UD layout), ORM-driven (rough/metal factors 1.0) at one scale for all spars; `Mat_Hull_Gelcoat` uses an orange-peel fibreglass normal map but a single colour with no roughness variation, no decals, no clearcoat reflection break; `Mat_Metal` is generic matte metal (no brushed stainless/anodised), `Mat_Trampoline` near-black with no colour variation; hiking straps (`Mat_Hiking_Strap`, 12 polys each) are flat ribbons with no padding/buckle.
14. **Tube/box hard edges**: gantry, rack and strut meshes have no bevels or weighted normals (hard 14-poly prisms, `Foil_*` trailing edges sharp); rendered with smooth shading but silhouette and highlight read as CG primitives. Only the hull has the ruled 2 cm deck-edge bevel.
15. **Hull-to-appendage junctions unresolved**: `Deck_Board_Case` (60 tris) is a rectangular box on the deck; the daggerboard simply penetrates it with no case fairing or sealing, and the rudder stock/gantry head has no bearing housing; cleat blocks (`Deck_Cleat_Block_*`, 440 tris each) read as black boxes.

Lighting/scale notes for the reviewer: the model sits with Z=0 at the bare-boat waterline, foils reach z -1.058 (main) / -0.987 (rudder), wand paddle z -1.14; 07_side_hull is the clearest comparison frame for hull/foil work.

## (c) Names / hierarchy / pivots that MUST be preserved

Unity reads these by exact node name (`GlbHardwareDriver.cs`: `Tiller` (child of `Pivot_Rudder`), `Pivot_Rudder` / `_Port` / `_Stbd`; `GlbBoatView.cs`/`ClassBoatView.cs`: `Pivot_Mast`, `Pivot_Boom`, `Pivot_Rudder*`). Wand and flap pivots (`Pivot_Wand`, `Pivot_Flap_Main`, `Pivot_Flap_Rudder`) have no Unity driver yet (static v1) but the names/origins are in the spec. Parent chain: `InternationalMoth` (empty root, origin 0,0,0) is the parent of everything unparented below; `Pivot_Centerboard` -> `Daggerboard`, `Foil_Main`, `Pivot_Flap_Main` -> `Foil_Flap_Main`; `Pivot_Rudder` -> `Rudder`, `Foil_Rudder`, `Tiller`, `Pivot_Flap_Rudder` -> `Foil_Flap_Rudder`; `Pivot_Wand` -> `Wand`, `Wand_Paddle`. Collections: EXPORT_HULL + PIVOTS are exported; RIG_REFERENCE / REFS / SCRATCH are excluded. Keep every object name, collection membership, parent link and the world origin below (note `Wand`, `Wand_Paddle` and many Deck_/Gantry_/Rack_ meshes have their object origin at world (0,0,0); the exporter relies on the parent empties' positions, so do not re-origin them).

Spec pivots, glTF frame (x, y-up = Blender z, z = -Blender y), from `Tools/BoatPipeline/specs/international-moth.json` (tolerance 0.02 m): Pivot_Mast [0.717, 0.368, 0], Pivot_Boom [0.688, 0.518, 0], Pivot_Centerboard [0.198, 0.27, 0], Pivot_Rudder [-2.027, 0.295, 0], Pivot_Wand [2.052, 0.262, 0], Pivot_Flap_Main [0.203, -1.05, 0], Pivot_Flap_Rudder [-2.092, -0.98, 0].

Also keep: `loa` 3.355 hull only, Z=0 waterline (keel at z -0.054, `waterlineOffsetY` 0.054), hull x +/-1.6775, bow tip empty `Guide_Bow_Tip` (1.678,0,0.30), `Guide_Transom` (-1.678,0,0.28), `Guide_Waterline_Centre` (0,0,0), material names (`Mat_Hull_Gelcoat`, `Mat_Carbon`, `Mat_Foil_Carbon`, `Mat_Trampoline`, `Mat_Metal`, `Mat_Rigging_Wire`, `Mat_Hiking_Strap`, `Mat_Sail_Main`) unless a pipeline step renames them consistently.

| Object | Type | Parent | World origin (Blender x,y,z) | Tris |
|---|---|---|---|---|
| **EXPORT_HULL** | | | | |
| Bowsprit | MESH | InternationalMoth | (0.000, 0.000, -0.104) | 60 |
| Daggerboard | MESH | Pivot_Centerboard | (0.198, 0.000, 0.270) | 168 |
| Deck_Board_Case | MESH | InternationalMoth | (0.098, 0.000, 0.122) | 60 |
| Deck_Cleat_Block_Port | MESH | InternationalMoth | (0.000, 0.000, 0.064) | 440 |
| Deck_Cleat_Block_Stbd | MESH | InternationalMoth | (0.000, 0.000, 0.064) | 440 |
| Deck_Control_Line_Port | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 700 |
| Deck_Control_Line_Stbd | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 700 |
| Deck_Hiking_Strap_Port | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 24 |
| Deck_Hiking_Strap_Stbd | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 24 |
| Deck_Mainsheet_Bridle | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 208 |
| Deck_Step_Casting | MESH | InternationalMoth | (0.268, 0.000, 0.098) | 440 |
| Deck_Wand_Linkage | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 864 |
| Foil_Flap_Main | MESH | Pivot_Flap_Main | (0.203, 0.000, -1.050) | 280 |
| Foil_Flap_Rudder | MESH | Pivot_Flap_Rudder | (-2.092, 0.000, -0.980) | 280 |
| Foil_Main | MESH | Pivot_Centerboard | (0.198, 0.000, -1.050) | 280 |
| Foil_Rudder | MESH | Pivot_Rudder | (-2.027, 0.000, -0.980) | 280 |
| Gantry_Frame_Lower_Port | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Gantry_Frame_Lower_Stbd | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Gantry_Frame_Port | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Gantry_Frame_Stbd | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Gantry_Head_Cross | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Gantry_Head_Port | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Gantry_Head_Stbd | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Hull | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 10084 |
| InternationalMoth | EMPTY | - | (0.000, 0.000, 0.000) | - |
| Rack_Cross_Rear_Port | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Rack_Cross_Rear_Stbd | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Rack_Frame_Port | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Rack_Frame_Stbd | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Rack_Outer_Port | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Rack_Outer_Stbd | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Rudder | MESH | Pivot_Rudder | (-2.027, 0.000, 0.295) | 168 |
| Stay_Reference_0 | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Stay_Reference_1 | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Stay_Reference_2 | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 44 |
| Tiller | MESH | Pivot_Rudder | (-2.027, 0.000, 0.295) | 60 |
| Trampoline_Port | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 256 |
| Trampoline_Stbd | MESH | InternationalMoth | (0.000, 0.000, 0.000) | 256 |
| Wand | MESH | Pivot_Wand | (0.000, 0.000, 0.000) | 44 |
| Wand_Paddle | MESH | Pivot_Wand | (0.000, 0.000, 0.000) | 12 |
| **PIVOTS** | | | | |
| Pivot_Boom | EMPTY | InternationalMoth | (0.688, 0.000, 0.518) | - |
| Pivot_Centerboard | EMPTY | InternationalMoth | (0.198, 0.000, 0.270) | - |
| Pivot_Flap_Main | EMPTY | Pivot_Centerboard | (0.203, 0.000, -1.050) | - |
| Pivot_Flap_Rudder | EMPTY | Pivot_Rudder | (-2.092, 0.000, -0.980) | - |
| Pivot_Mast | EMPTY | InternationalMoth | (0.718, 0.000, 0.368) | - |
| Pivot_Rudder | EMPTY | InternationalMoth | (-2.027, 0.000, 0.295) | - |
| Pivot_Wand | EMPTY | InternationalMoth | (2.052, 0.000, 0.262) | - |
| **RIG_REFERENCE** | | | | |
| Boom_Reference | MESH | InternationalMoth | (0.268, 0.000, 0.098) | 48 |
| Mainsail_Reference | MESH | InternationalMoth | (0.268, 0.000, 0.098) | 520 |
| Mast_Reference | MESH | InternationalMoth | (0.268, 0.000, 0.098) | 72 |
| **REFS** | | | | |
| Guide_Bow_Tip | EMPTY | - | (1.677, 0.000, 0.300) | - |
| Guide_Transom | EMPTY | - | (-1.677, 0.000, 0.280) | - |
| Guide_Waterline_Centre | EMPTY | - | (0.000, 0.000, 0.000) | - |
