# TOPAZ (J8) design reference

Researched 2026-12-18. Confidence: H = multiple sources agree, M = single source or sources differ slightly, L = estimate/inference.

## Corrections to brief

- Designer is NOT Dykstra. Naval architecture, exterior and lines by Hoek Design Naval Architects (Andre Hoek), from Frank C. Paine's unbuilt 1935 design (a "super J", 88 ft LWL; one reader comment claims it is the 1935 Lambert design rather than the 1930 Yankee). Interior Hoek Design + Rhoades Young.
- Builder is NOT Claasen. Holland Jachtbouw (Zaandam) completed her; aluminium hull built by Bloemsma Aluminiumbouw. (Claasen built the J11 Svea hull, a different boat.) Launched June 2015, ex "J8".
- Rig: Bermudan sloop in racing trim with genoa and staysail (classicyachtinfo says "cutter", yacht.de names genoa, staysail, A2/A1.5 kites, gennaker). Treat as sloop with inner staysail optional.

## Principal dimensions (m)

| Item | Value | Sources / conflict | Conf |
|---|---|---|---|
| LOA | 42.62-42.7 (42.68 J Class Assoc) | Boat Intl/classicyachtinfo/SY News 42.62; Hoek, Yachting World 42.7; JClassYachts, yacht.de 42.68. (HJB spec table says 47.62 m: typo) | H |
| LWL | 26.82 (builder/yacht.de/SY News) OR 27.8 (Hoek, Yachting World, JClass 27.87) | Genuine conflict: 26.82 = 88 ft is Paine's original/builder figure; 27.8 is the class-measured/Hoek current. Class rating figure 27.8 is probably with the as-sailed hull; use 27.8 for the sim, 26.82 is a fallback | M |
| Beam | 6.75-6.85 (6.75 Hoek/JClass; 6.85 HJB/Boat Intl) | | H |
| Draft | 4.55 (builder, Boat Intl, yacht.de) / 4.72 (Hoek) | use 4.6 | H |
| Displacement | 175 t (builder) / 178.3 t (JClass, yacht.de) / 180 t (YW) | use 178 | H |
| Hull / deck | Aluminium hull, aluminium superstructure (deckhouses), teak decks; Lloyd's Register, MCA | HJB, yachtcharterfleet | H |
| Spars | Carbon mast and boom (Southern Spars, NZ), fibre (carbon) rigging | Charterworld, search | M |
| Mast length | 54 m as delivered (total length incl. heel in tabernacle/below deck) | Charterworld | M |
| Mast above deck | NOT FOUND. Estimate ~52 m above deck (54 m total minus ~1.5-2 m below deck); above waterline ~53.5 m (freeboard ~1.6 m at mast) | L |
| Boom length | NOT FOUND. Estimate ~14-15 m (J-class booms ~28% of mast; tail past the aft deckhouse) | L |
| Sail area upwind | 959.7 m2 (jib-main rated) | JClass, yacht.de | H |
| Sail area spinnaker | 906.6 m2 (spinnaker alone) | JClass, yacht.de | H |
| Main / genoa / jib / staysail split | NOT FOUND. Genoa is a 130% overlap, black 3Di Raw laminate (yacht.de). Estimate main ~420 m2, genoa ~540 m2 | L |
| Spinnaker pole | ~18 m, >150 kg (yacht.de) | M |
| Freeboard | NOT FOUND. Low bulwark gives crew a flush look. Estimate 2.2 m at bow, ~1.5 m low point just aft of midships, ~1.7 m at transom. hullDepth ~ 4.6 draft + 2.0 = ~6.6-7.0 | L |
| Gross tonnage | 126 GT (Boat Intl) / 300 GT (charter site, inconsistent) | L |
| Propulsion | Hybrid drive like Rainbow; main engine runs in races | M |

## Hull form and lines

- No published offsets/body plan found. Lines are unpublished (Hoek). Use photos; Hoek Design hosts a watercolour/profile (see URLs).
- Hoek's description: lowest wetted surface and highest keel aspect ratio of all Js; fuller forward volume, longest waterline, shorter keel chord than Velsheda-style boats; fast downwind/light air; ranked top three in VPP/CFD (H).
- Bow: spoon bow, long overhang (LOA - LWL ~ 14.8-15.9 m total over both ends), classic Paine clipper-ish spoon. Estimate ~7.5 m bow overhang, ~7.5 m stern at 27.8 LWL, or bow 8.0 / stern 7.0 at LWL 26.82 (L).
- Stern: yacht (counter) stern; elliptic transom (L, photo check).
- Sheer: long, graceful; low bulwark around the whole deck edge (builder says it adds stiffness and is unique among modern replica Js), with a golden ornamental moulding along the rail (yacht.de) (H/M).
- Keel: long-keel displacement hull per yacht.de, but builder/Hoek say high-aspect (narrower, deeper) fin keel with low wetted surface, ballast bulb/lead at foot, separate rudder (spade/skeg-less) (M). Not a traditional full-length keel; draft 4.55-4.72 m. Construction longitudinally framed (shared with Lionheart, Svea) and reinforced for high runner loads.

## Deck layout (H unless noted)

- Flush teak deck with low bulwark all round (differs from Velsheda's bare toe-rail).
- Double cockpit and double deckhouse: aft cockpit (runner cockpit when racing, owner's cockpit when cruising, connects to the owner's cabin), aft deckhouse, then helm station amidships just forward of the aft deckhouse and aft of the main/middle cockpit, then the middle cockpit (sail storage), then the forward deckhouse ("metal compass house", shiny painted finish) (yacht.de, Hoek, HJB). Note: yacht.de says helmsman and tactician stand aft of the compass house. Read: two deckhouses with the helm between them.
- Single helm wheel, placed far forward/centre (yacht.de); not twin wheels (M, single source: verify in photos).
- Primary winches, mainsheet winches and runner winches grouped near the helm; winch controls are push-buttons set into the deck; hydraulic winches (120 mm drums); crew sit on deck not on rail.
- Bowsprit/foredeck: not confirmed. Typical J: short bowsprit for the 130% genoa tack and staysail stay; windlass and sail hatch forward (L).
- Tender (RIB) carried aboard.

## Colours

- Topsides dark (navy) blue; underwater/antifoul turquoise-azure ("azure blue underwater" per builder, "dark blue hull with turquoise antifoul" per Yachting World). Boot-top: not stated, assume thin white/gold line (L). Deckhouse shiny painted (colour unconfirmed; check photos). Golden rail moulding. Black laminate genoa; carbon spars.

## Rig

- Carbon mast (Southern Spars, 54 m), carbon boom, fibre standing rigging. Hull structure built to take very high runner loads; running backstays plus a headstay-tension backstay (Hoek).
- Spreader count: NOT FOUND in text. Modern J carbon rigs show 3 swept pairs plus jumpers; verify in photos (L).
- Mast section: NOT FOUND. Mast position optimised to JCA handicap rule.

## Photo / reference URLs

- J Class Association: https://www.jclassyachts.com/yachts/topaz and https://jclassyachts.com/yacht/737
- Hoek Design (specs, gallery incl. profile watercolour "hoek-design-j8-aquarell-pri.jpg", "topazupwind-01_small.jpg", "topazdownwind-01byyps_small.jpg"): https://www.hoekdesign.com/yacht/j8-topaz
- Holland Jachtbouw: https://www.hollandjachtbouw.nl/yacht/topaz/ ; https://www.hollandjachtbouw.nl/2023/09/19/j-class-topaz/ ; images https://www.hollandjachtbouw.nl/app/uploads/2015/02/Topaz.jpeg , https://www.hollandjachtbouw.nl/app/uploads/2021/02/SB63151.jpg , https://www.hollandjachtbouw.nl/app/uploads/2021/05/SB64488.jpg , https://www.hollandjachtbouw.nl/app/uploads/2021/02/DSC00584-1024x768.jpg
- Yachting World launch article: https://www.yachtingworld.com/j-class/new-j-class-yacht-named-topaz-is-launched-and-the-design-team-says-she-is-absolutely-stunning-65271
- Yachting World pocket guide (colours, sailplan image): https://www.yachtingworld.com/j-class/a-pocket-guide-to-the-j-class-yachts-the-worlds-most-elegant-racing-fleet-105379
- yacht.de deck/rig detail: https://www.yacht.de/en/regatta-yachts/topaz-regatta-day-on-an-impressive-j-class-yacht/
- SuperyachtNews: https://www.superyachtnews.com/fleet/holland-jachtbouw-has-delivered-42m-sailing-yacht-topaz
- Boat International: https://www.boatinternational.com/yachts/the-superyacht-directory/topaz--39243
- Mast delivery (54 m): https://www.charterworld.com/news/mast-class-j8-yacht-arrives-holland-jachtbouwforce_datashare1/arrival-of-the-54m-mast-for-j-class-superyacht-j8-at-holland-jachtbouw
- classicyachtinfo / classicsailboats: https://classicyachtinfo.com/asp_yachts/topaz/ ; https://classicsailboats.org/hoek-design-topaz/
- Not fetched, worth manual image search: Wikimedia Commons, Google Images "Topaz J8 profile / bow-on / stern", J Class regatta photos (Newport 2017, Cowes, Antigua, Palma), Hoek Design J8 line drawing.

## Topaz vs Velsheda

| Item | Topaz | Velsheda | Delta |
|---|---|---|---|
| LOA | 42.7 | 39.4 | +3.3 (Topaz much longer; bigger overhangs) |
| LWL | 27.8 (26.82 alt) | 27.8 | 0 (or -1.0 on alt) |
| Beam | 6.75-6.85 | 6.55-6.6 | +0.2 |
| Draft | 4.55-4.72 | 4.57-4.8 | ~0 |
| Displacement t | 175-180 | 173-180 | ~0 |
| Hull material | aluminium | steel | |
| Spars | carbon (54 m mast) | carbon | |
| Upwind sail m2 | 959.7 | 942 | +18 |
| Spinnaker m2 | 906.6 | 934.7 | -28 |
| Keel | high-aspect fin, short chord | Nicholson-style deep fin | Topaz sleeker |
| Bulwark | low bulwark all round | toe-rail only | add bulwark |
| Deck | double cockpit, double deckhouse, single central helm | double doghouse, twin aft wheels | different |
| Topsides | dark blue, turquoise antifoul | dark blue, white boot, red antifoul | antifoul colour |

## Open items

1. LWL conflict (26.82 vs 27.8): decide by measuring a profile photo against LOA 42.7.
2. Mast above deck (~52 est), boom length, sail split, spreader count: measure from photos.
3. Wheel count (single vs twin), bowsprit, exact deckhouse lengths: photos.
4. No offsets available; use Hoek profile watercolour as profile guide.
