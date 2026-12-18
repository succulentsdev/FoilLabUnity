# 18ft Skiff baseline audit (master as of 2026-12-18)

Renders: `01..06_*.png` here = rig shown (`--rig`); `hull_only/` = same cameras, rig hidden, tighter frames.
Numbers: `measurements.json` (from `measure_model.py`, targets in `dimensions.json`). Tolerance default 3 %.
Photos named below are in `Tools/BoatPipeline/workspace/18ft-skiff/refs/`.

## (a) Dimensions off target
| Item | Target | Model | Off | Basis |
|---|---|---|---|---|
| Bobstay attach above keel line | 0.100-0.130 (0.115) | 0.164 | +43 %, OUT OF RULE | rules 1f/1g |
| Chainplate span | <= 1.810 | 1.849 | +2.1 %, OVER the maximum (illegal) | rule 1h |
| Rack net z-thickness (should be one flat plane) | <~0.08 | 0.362 | net is a sloped sheet, 0.36 m rise across the span | Grant ruling, grant_rack_single_layer.png |
| Jib area | 9.3 m2 | 6.39 | -31 % | Wikipedia 9.28 |
| Jib luff | 7.2 | 7.70 | +6.9 % | grant_side_honda_marine.jpg |
| Main foot | 3.3 | 2.91 | -11.7 % (boom is 3.33, sail stops 0.4 m short of the clew) | |
| Main area | 19.5 | 21.4 | +9.7 % (within 10 % tol; roach too big/rounded) | |
| Upwind total | 29 | 27.8 | -4.2 % (range 26-32, fine) | |
| Board chord at hull | 0.35 | 0.30 | -14 % | est. |
| Hound/shroud top | 7.6 | 8.25 | +8.5 % | est. |
| Mast rake | 3.5 deg | 3.0 | -14 % (est., not a defect) | |
| Spreaders | ~1.2 m span | 0 on the Mast; ~1.2 m inside Rig_Standing (bow view z~5.1) | spreaders are fused into the wire mesh, not spars | Andoo-charging... |
| Stem rake | ~2 deg | 0.0 (plumb) | Grant ruling says ~2 | grant_honda_drawing.jpg |
Within 3 %: hull length 5.486, beam 1.696, sheer 0.708, wings 2.1195 each side / 4.239 tip-tip (-0.7 %), bowsprit 0.63, prod 3.78, mast 10.21 / 10.227 above deck at step, boom 3.33, gooseneck 1.02 (>= 0.95).
Board draft 1.53 (spec) vs ~1.1 below hull (SOURCES.md) is an unresolved source conflict; no class number.

## (b) CG / toy shortcuts, by part (S = severity 1 minor .. 3 breaks the look)
**Hull (S2).** Smooth featureless white tub. Bow view (hull_only/03_bow): rounded bowl, polygonal chine facets (visible 8-sided silhouette), no hard chine or flared knuckle like yandy73886.jpg / grant_bow_appliances_online.png (big flat flared topsides, crisp chine, wide flat aft sections). Side (01_side): keel is a smooth bathtub curve with a big blunt rounded forefoot; stem is dead plumb. No sheer stripe, rubbing strake, gunwale lip, or tape lines. Transom is a flat blank slab with no scuppers/drain flaps.
**Deck / cockpit (S3).** Hull_only/02_top and 06 closeup: deck is one continuous slab with two raised "bench" moulds and a lone black box (case top). Photos (grant_bow_appliances_online.png, yandy73886.jpg) show an open tray cockpit with floor, side decks, hatches, bag-chute opening, cleat/jammer clusters. No non-skid pattern visible (Mat_Deck_NonSkid reads as plain grey), no spinnaker chute, no hatches, no mainsheet system.
**Racks / tramps (S3).** Racks are two parallel tubes + one forward diagonal strut + two posts, net is a mesh slab with a visible hexagonal alpha look. Bow view shows 4-5 tubes converging like an umbrella and the net sloping 0.36 m (violates single-layer ruling). Real (Andoo-charging... 1024x905, yandy140319.jpg): thick tapered carbon wing tubes with fabric tramp hung between, crew foot straps on the tube, hiking-strap loops; wings sit much further aft/forward in a long trapezoid and attach to a big wing-mount beam on the hull, not to the gunwale. Foot loops are floating white arcs (06 closeup).
**Appendages (S2).** Board and rudder are flat plates, white (hull colour), sharp rectangle with tapered edge. Photos (grant_side_honda_marine.jpg, yandy73886.jpg) show a painted/carbon board with a rounded profile, bulb-less but cambered; rudder with head and gantry stock. Rudder gantry reads as white toy bars. Board case trunk is a stub with no slot gasket. Rudder tilt/lift mechanism missing.
**Bowsprit / prod (S2).** Bowsprit is a 0.06 m plain stub with a plastic-looking gusset; bob strut is a 6-poly flat plate (reads as a ruler; photo shows a streamlined carbon strut with bobstay wire). Prod is a straight rod, no cone/tip fitting, no bearing at the bow; side stays are lines but no tension.
**Mast / standing rigging (S3).** Mast is a uniform black cylinder-ish pole (chord 0.125 -> 0.083) with a stub ball top (03_bow), no hounds, tangs, sheave, masthead crane. Rig_Standing is ONE merged mesh of unrealistically thin wires, spreaders are single lines with no spreader tubes/ends, no turnbuckles/lowers, no diamond. Photos (Andoo-charging..., grant_side_honda_marine.jpg): deep carbon wing mast with luff track, swept spreaders with wire diamonds, trapeze wires with handles, jib halyard.
**Sails (S3).** Both are flat dark-grey shells (Mat_Sail_*), no seams, panel batten pockets, windows, logos, camber twist, luff sleeve, reefing patches, tell-tales. Main outline is a smooth sweep with an unrealistic tall slim shape (top 10.51 m ends 0.19 m below the mast top with no headboard), looks like a cardboard cutout from the top (02_top shows near-zero camber). Jib clew is a sharp point with no clew board; hangs 0.63 m off the deck with no luff wire detail. Compare: grant_side_honda_marine.jpg (broad roach, window, white spinnaker), grant_rack_single_layer.png (large clear window). Sail_Spinnaker sits in SCRATCH, so only a main + jib exist in the render.
**Hardware (S2).** Chainplates, cleats, blocks, tiller joint are tiny clumps of verts; boom is a black 0.11 m cylinder with no gooseneck, kicker, outhaul or sheet; tiller is a bar, extension a rod. No jammers, no mainsheet or kite sheets, no trapeze system, no hiking straps on hull. Mast base has no step/tang (06 closeup).
**Materials (S3).** Everything uses matte white or flat black; no carbon weave, no clearcoat/gelcoat gloss, no velvety fabric on tramps, no sail cloth (weave/normal). White hull is correct per Grant's ruling but has a flat sheen compared to photos (gloss vs roughness). Mat_Wire pure-black thin lines vanish at distance.

## Priority for the upgrade (blunt)
1. Fix the illegal items: bobstay height 0.164 -> ~0.115, chainplate span 1.849 -> <=1.81.
2. Rack: single flat layer, thick tapered carbon tubes, fabric tramp; fix slope.
3. Sails: re-shape (jib area up ~45 %, main foot to boom), add camber, panels/windows/battens, cloth material.
4. Mast: real section, hounds, spreaders as spars, separate wires, turnbuckles.
5. Hull: chine/flare per yandy73886.jpg & grant_bow_appliances_online.png, deck tray detail.
