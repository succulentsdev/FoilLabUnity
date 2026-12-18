# International Moth upgrade - v3 audit (final iteration; v1/v2 kept for history)
Master: ArtSource/blend/international-moth/InternationalMoth_master.blend (backup: InternationalMoth_master.pre-upgrade-20261217.blend)
Script: ArtSource/blend/international-moth/upgrade_detail.py (idempotent). Measurements: v3/measurements.json (measure_model.py).
Pivot/origin assertion: ASSERT OK, all baseline origins, rotations, parents, collections unchanged (<=1 mm), hull bbox and 4994 polys unchanged.

## Model vs target
| Item | Model | Target / rule | Status |
|---|---|---|---|
| Hull LOA / beam | 3.355 / 0.350 m | 3.355 (rule 6.1) | OK, unchanged |
| Overall beam | 2.241 m | <= 2.250 (rule 6.2), was 2.318 | OK |
| Mast length | 6.243 m | <= 6.250 (8.1) | OK |
| Mast / main foil from bow | 0.96 / 1.48 m | Grant rulings | OK |
| Rudder stock aft of transom | 0.350 m | 0.35 | OK |
| Main foil span / root chord / mean chord | 0.95 / 0.133 / 0.081 m | ~0.95 span | OK |
| Rudder foil span / root chord | 0.70 / 0.120 m | ~0.70 | OK |
| Foil t/c (wing and strut) | 12.1% (strut 0.0138 m on 0.115 m) | ~12% | OK |
| Flap chord (main / rudder) | 0.032 / 0.028 m (~24% / ~24%) | 25-30% | slightly low (hinge fixed by pivots) |
| Main strut below hull | 0.995 m | 1.0 | OK |
| Sail luff | 5.14 m | <= 5.185 (9.2) | OK, throat-point definition not found, see open items |
| Sail flat area | 8.18 m2 (head chord 0.835) | <= 8.25 | OK |
| Wand rod | 1.52 m | ~1.5 | OK |
| Tiller + extension | 1.22 m | n/a | plausible |
| EXPORT_HULL tris | 79,714 | < 150k | OK |

## Changes
Foils: NACA-style 12% sections, cambered wings, tapered, elliptic tips, bulb fairing, flaps with hinge gap and horn. Racks: beam 2.241, 24-side tapered tubes, collars, brackets, chainplates. Tramps: 12 mm sag, binding, lacing, eyelets; padded straps. Deck: non-skid, coaming, board-case fairing, mast-step cup, cam cleats, bridle blocks. Wand: tapered telescoping rod, shaped paddle, pivot cheeks, pushrod and bellcrank, bow eye. Gantry: 24-side tubes, rudder-head bearing, tiller universal joint, extension with rubber grip. Rig: oval tapered mast with hounds and masthead, tapered boom, vang and control lines, stays with terminals. Sail: double-skin, 8 full battens with pockets, window, luff sleeve, headboard, corner rings, camber ~9% at 40%, twist.
Materials: twill carbon map, white painted gloss foils, brushed stainless, gelcoat with roughness variation (normal map dropped in v3: orange-peel look), dark laminate sail.
v1->v3 fixes: removed lumpy gelcoat normal; fixed sail material slots (indices were reset, so window/pocket/tape never showed); darkened tape/pocket/window; widened sail head (0.709 -> 0.835 m).

## Renames (Unity classifier is name-based)
Mat_Foil_Carbon -> Mat_Foil_Composite (the word carbon would classify as Carbon). Mat_Metal -> Mat_Stainless (Metal would classify as None).

## Open items / polish
- Under-wing diagonal struts NOT modelled: photo 8 (pass11_wings_vs_photo8.png) shows none. Question for Grant.
- Sail "throat point" not defined in 2017 rules text I could extract (Measurement Manual needed). Luff 5.14 m, deck-sweeper tack, ~0.93 m bare masthead chosen.
- Sail colour dark charcoal to match photo 8; panel stripes (orange) not added.
- No foredeck fairing or carved cockpit recess (hull is signed-off geometry); coaming and non-skid instead.
- Wand and flap linkage static (no Unity driver exists); flap pushrod is a stub.
- Foil white is still near-blown under the studio key light; check in Unity HDRP.
- Sail window reads as flat grey slab; could use more translucency/sheen.
- No reference photos in refs folder, critique was against boards only.
