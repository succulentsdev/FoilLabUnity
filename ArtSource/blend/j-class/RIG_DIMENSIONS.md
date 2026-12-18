# Topaz (J8, 2015) rig dimensions (from builders/jclass/rig.py)

Reference geometry only (collection RIG_REFERENCE, never ships). Frame: glTF x (+bow), y_up (origin keel bottom, waterline y=4.65), z_stbd. Sourced: 54 m carbon mast (Southern Spars), upwind area 959.7 m2. Boom and gooseneck now follow the Hoek J8 drawing (TOPAZ_COMPARE.md #4); mast above deck, sail split, spreader count (3 pairs) remain estimates.

| Item | Value |
|---|---|
| Mast station x | 3.5 m, mast foot y_up 6.25 (deck), z 0 |
| Masthead above deck / above waterline | 52.0 m / 53.6 m (y_up 58.25). Overall mast 54 m = 52 above deck + ~2 m below deck |
| Headstay hound | 48.2 m above deck (y_up 54.45), x 3.9 |
| Headstay tack | [22.6, 7.47, 0] = deck.py bowsprit tip (X_BOW + 1.25) |
| Inner forestay (staysail) tack / hound | [11.8, 6.81, 0] (deck.py forestayDeck x) / 28.0 m above deck (y_up 34.25) |
| Spreaders | 3 swept pairs (18 deg), 13.5 / 26.5 / 39.0 m above deck, 2.7 / 2.3 / 1.6 m per side; jumper strut at 43.5 m |
| Boom length | 19.5 m (params.BOOM_LENGTH), gooseneck 2.9 m above deck, Pivot_Boom [2.95, 9.15, 0], end [-16.55, 8.55, 0] (slopes down aft 0.6 m) |
| Pivot_Mast | [3.5, 6.25, 0] |
| Pivot_Boom | [2.95, 9.15, 0] |
| Backstay / runners / checkstays | backstay masthead to x -20.15 (X_STERN + 1.2); runners from 47 m, land x -6.5, +/-2.4; checkstays from 33 m, land x -3.5, +/-1.2 |

Rig-module overrides (params.py untouched): BACKSTAY_DECK_X -20.15 (deck.py still returns backstayDeck -19.0, Velsheda stern); deck.py headstayDeck (furler) 17.8 and forestayDeck 11.8 are still the Velsheda values, rig uses bowspritTip for the tack and forestayDeck x for the staysail.

## Sails (flat area, upwind set, racing J8 plan: main + overlapping genoa, no staysail)

| Sail | Luff | Foot | Leech | Area m2 | Tack | Head | Clew |
|---|---|---|---|---|---|---|---|
| Main | 46.7 | 18.0 | 50.6 (roach 1.0 m) | 455.7 | [2.87, 9.40, 0] | [3.26, 56.05, 0] | [-15.15, 8.83, 0] |
| Genoa (overlap) | 50.6 | 21.8 | 46.8 | 504.0 | [22.6, 7.47, 0] | [3.9, 54.45, 0] | [0.76, 7.75, 0] |
| Staysail (STAYSAIL=True only) | | | | 0 | | | |
| Total | | | | 959.7 (target 959.7) | | | |

Split: main 455.7 (47.5%) / genoa 504.0 (52.5%). Genoa foot 21.8 m vs J (tack to mast) 19.1 m = ~114% overlap, clew 2.7 m abaft the mast. A 130% genoa would need ~560 m2 and breaks the sourced 959.7 total unless the main shrinks below 400 m2.
Boom: measured on the Hoek J8 drawing (boom length vs hull LOA scale) = ~19.6 m, matching params.BOOM_LENGTH 19.5; kept. Main clew sits 1.4 m shy of the boom end (outhaul), head 49.8 m above deck.

Sail geometry: every sail is a closed 3 mm two-sided cloth solid (0 non-manifold edges, own UVs u luff-to-leech, v foot-to-head). Draft 11% in the lower third tapering to ~6% at the head, max draft ~40% aft, leech twist 6 deg main / 5 deg genoa, main roach 1.0 m, genoa hollow leech -0.25 m and rounded foot, genoa clew sheeted 1.9 m to leeward. 7 full battens on the main (closed raised pocket solids, Rig_Sail_Main_BattenN).

## Sail set switch
Custom property `sail_set` on collection RIG_REFERENCE: `cream` (default) or `racing_black`. Each sail/batten has two material slots (0 racing, 1 cream); build() applies the property. To change in an open file set the property then run `rig.apply_sail_set(bpy)` (or `apply_sail_set(bpy, 'cream')`).
- racing_black (Rig_Sail_Racing): dark navy-charcoal membrane (0.060, 0.066, 0.092), sheen, faint panel seams, white luff/leech/foot tape and 4 white stripes at v = .19/.40/.60/.80 (photos hoek_ac35_17cb_050913, 60181).
- cream (Rig_Sail_Cream): cream cloth (0.87, 0.83, 0.71), visible darker panel seams (26 rows), light edge tape (J8 drawing).

## Colours (from photos)
Mast and boom: white/light-grey painted carbon (0.86, 0.87, 0.89). Spreaders kept at 3 pairs: no photo gives a clean count. Mast x kept 3.5 (drawing 3.2-3.5).
