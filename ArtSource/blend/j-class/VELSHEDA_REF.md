# VELSHEDA (JK7) design reference

Researched 2026-12-18. Web sources give hull numbers well; rig/deck/lines detail is thin. Confidence: H = multiple sources agree, M = single source or sources differ slightly, L = estimate/inference, not sourced.

Correction to brief: she is a Bermudan sloop (Dykstra lists "Sloop"), not a cutter/ketch. Original 1933 rig had a staysail/jib set from a single forestay; treat modern rig as sloop with genoa/jib + spinnaker.

## Principal dimensions (m)

| Item | Value | Sources / conflict | Conf |
|---|---|---|---|
| LOA (hull+overhangs) | 39.4 (39.25 J Class Assoc) | Dykstra, Wikipedia, Yachting World 39.4; JClassYachts 39.25; Boat Intl 38.5 (likely excl. bowsprit/rounding) | H |
| LWL | 27.8 (27.73-27.79) | Dykstra 27.8, Wikipedia 27.79, JClass 27.73. (classicsailboats 83 ft/25.3 m is an old/odd figure, ignore) | H |
| Beam | 6.55-6.6 | Wikipedia/YW 6.55, Dykstra 6.6, JClass 6.55, Boat Intl 6.49 | H |
| Draft | 4.57-4.8 | Wikipedia/YW 4.57 (15 ft), Pendennis 4.6, Boat Intl 4.7, Dykstra 4.8 (modern, with current keel) | M |
| Displacement | 173 t (Dykstra, modern) / 180 t (JClass) / 143 t (Wikipedia, 1933 figure) | Current figure is ~173-180 t | M |
| Hull | Steel; superstructure aluminium (cased teak); spars carbon | Dykstra, Boat Intl | H |
| Sail area upwind | 942 m2 | JClassYachts | H |
| Sail area spinnaker | 934.7 m2 (as listed; spinnaker alone, not total) | JClassYachts | M |
| Mast height above deck | NOT FOUND. Estimate ~50-52 m above deck (J-Class peers: Ranger 153 ft = 46.6 m, Yankee 153 ft, Shamrock V 150 ft above deck per UNR J-class page; Velsheda's modern carbon rig is taller than 1933 originals) | L |
| Boom length | NOT FOUND. Estimate ~13-14 m (J-class booms run ~ 1/3 of mast; main ~ 40% of area) | L |
| Main / genoa / jib / staysail areas split | NOT FOUND. Only totals above. Rule of thumb for design: main ~ 380-400 m2, genoa/jib ~ 500+ m2 | L |
| Freeboard | NOT FOUND. Inferred: hull depth ~ 2.3-2.6 m amidships to deck at sheer, lower (~1.7-2.0) at the sheer low point aft of midships; current spec uses 2.58 | L |
| Fuel / water | 5,450 L / 4,000 L (Dykstra) | M |
| Engine | Inboard MTU diesel (replaced Pendennis 2016); 10-11 kn | M |

## Spec vs current j-class.json

| Field | j-class.json | Velsheda | Delta / action |
|---|---|---|---|
| loa | 41.22 | 39.4 | spec 1.8 m too long (+4.6%, outside 3% tol). Use 39.4 |
| lwl | 27.4 | 27.8 | +0.4 |
| beam | 6.4 | 6.55-6.6 | +0.15-0.2 |
| draft | 4.62 | 4.57-4.8 | fine; 4.7 compromise |
| mastHeight | 49.5 | unknown; est 50-52 above deck | verify; keep ~50 unless photo scaling says otherwise |
| hullDepth | 7.2 | draft 4.7 + freeboard ~2.5 = ~7.2 | OK |
| hasJib / sloop | true | true | OK |
| designNotes rig "double spreaders" | | Photos of modern J-Class carbon rigs typically show 3 pairs of swept spreaders plus jumper struts; not confirmed from text sources | verify against photos |
| displacement | not in spec | 173-180 t | add |

## Hull form and lines (qualitative, from Nicholson J-class practice; no offsets found)

- No published offsets/body plan located online. Lines drawings exist at Camper & Nicholsons archive / Dykstra (not public). Use photos for stations.
- Sheer: long, gently sweeping, lowest around 55-60% LWL aft of bow, rising to a high bow and slight lift at the counter. Dark blue hull topsides, bright white boot top / waterline stripe, red-brown antifoul below.
- Bow: plumb-to-slightly-raked stem, moderate (about 5.5-6 m / ~14% LOA) fine, knife-edge overhang with spoon curve; clipper-ish but not extreme.
- Stern: long counter, roughly 6 m overhang aft of LWL, elliptical/canoe transom, rounded.
- Keel: Nicholson-style deep fin with long cutaway forefoot, ballast bulb/long keel-chord with rudder hung on a skeg-less trailing edge (modern Dykstra rebuild: lead ballast keel profile, rudder separate, spade-style on modern refit). Draft ~4.6-4.8 m.
- Sections: deep, moderate-beam, hard bilge turn at midships, V forward.

## Deck layout (from Yachting World; photos needed for exact positions)

- Flush teak deck, double doghouse (two aluminium doghouses clad in teak, forward of cockpit, long low coachroof between mast and helm area).
- Original-style aft cockpit with twin wheels (modern J-class convention), crew winch grinder pedestals in cockpit, large primary winches aft of cockpit, hydraulic gear.
- Low teak toe-rail, tubular guard lifelines only (no high bulwarks), few stanchions; varnished teak coamings.
- Forward: short bowsprit (J-class typical), anchor windlass on foredeck, sail-handling hatch, spinnaker pole stowage on the mast.
- Aft: no bumpkin on modern sloop rig (backstay to deck at stern); running backstays and checkstays.
- Mast: single carbon one-piece mast, stepped just forward of main doghouse (~ 35-38% LWL aft of stem). Boom mounted ~ 3 m above deck, extending past the cockpit.
- Colour palette: dark/navy blue hull, white boot top, white superstructure/spars (carbon likely black or white painted), teak deck, blue/white/red spinnaker (Yachting World).

## Rig

- Bermudan sloop, 1997 carbon mast replaced steel (1984) and original riveted aluminium (1933).
- Standing rigging EC6 carbon (Yachting World), originally solid rod.
- Spreaders: multiple pair swept-back (count unconfirmed from text; verify in photos).
- Backstay (hydraulic) plus running backs; hydraulic vang/ outhaul etc.

## Photo / reference URLs to use for stations and details

- J Class Association: https://www.jclassyachts.com/yachts/velsheda-jk7-
- Dykstra design page (profile drawing, specs): https://www.dykstra-na.nl/designs/jk7-velsheda/
- Yachting World feature: https://www.yachtingworld.com/uncategorized/velsheda-jk7-64110
- Wikipedia (history, images): https://en.wikipedia.org/wiki/Velsheda
- Boat International directory: https://www.boatinternational.com/yachts/the-superyacht-directory/velsheda--44405
- Pendennis refit case study: https://www.pendennis.com/case-studies/velsheda
- Dykstra newsletters (may include rig drawings): https://www.dykstra-na.nl/workspace/uploads/2016_dykstra_newsletter_5-2-SCREEN_1.pdf
- Peer J-Class rig data (Ranger etc.): https://www.cse.unr.edu/~arnold/jclass/ranger
- Not fetched, worth manual image search: Wikimedia Commons "Velsheda" (category), Google Images profile/bow-on, J Class regatta photos (Newport / Cowes / Antigua). Street View: not applicable (afloat).

## Open items for a person

1. Mast height above deck and boom length: not in any fetched source. Measure from a side-profile photo using LWL 27.8 as scale.
2. Spreader count, exact doghouse length and cockpit position: scale from deck-level photos.
3. Hull body-plan stations: none available; extrapolate from Nicholson J-class (Endeavour/Shamrock V) profiles if needed.
