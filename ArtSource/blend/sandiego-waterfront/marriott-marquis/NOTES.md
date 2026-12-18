# Marriott Marquis San Diego Marina (id marriott-marquis)
Build: `D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P build_marriott_marquis.py` (add `-- nopreview` to skip renders, `--retex` to regenerate textures).
Output: Assets/StreamingAssets/landmarks/sandiego-assets/marriott-marquis.glb/.json; master `marriott_marquis_master.blend`. Anchor 32.7081, -117.165403 (between the towers).
Replaces: North Tower, South Tower, Meeting Hall.

## Sources
- Plans/registration: circle fits to OSM tower outlines already in Tools/VenueBake/sandiego_heroes/marriott.py (N lens R 54.9 heading 253; S crescent concave west face R 58.6, convex east R 79.4, core bay; both 110 m, 25 floors). Hall ring: hero_I_embarcadero.py `mhall` (OSM), 15 m.
- Refs (Wikimedia Commons, in scratchpad blendassets/marriott-marquis/refs): "San Diego Marriott marina (00106).jpg", "Marriott Marquis in San Diego (18844482404).jpg", "San Diego Marriott.jpg", "Marriott marina.jpg", "San Diego West Harbor Drive Marriott Hyatt.jpg".
  Take-aways used: dark steel-blue reflective glass, per-floor pale balcony slabs with a thin red-brown edge line, glass balcony rails, balcony dividers, full-height flush mirror end panels, red vertical stripe on the north tower tips, red "Marriott" crown sign, pale cornice + mechanical penthouse.

## Modelled
- Curved plans at 1.9-2.2 m chords (78 / 82 ring points), 25 floors on a 3.7 m pitch (real floor-aligned UVs), per-floor: recessed curtain glass 1.1 m behind the ring, poured slab (top/soffit/fascia + red accent line), glass guard + handrail, divider fins (stacks), mirror end panels / core bay flush, steps where they stand proud, lobby glazing with columns and entrance canopy, crown band + emissive glow strip, overhanging cornice, parapet, mechanical penthouse (louvres, plant boxes, masts, window-washing rig), North-tower "Marriott" sign (extruded text).
- Podium (both towers, OSM-derived plan from the old hero): 2-level plinth, arcade bays with pilasters + header, glass deck guard. Pool terrace on the marina face: pavers, raised crescent pool with coping, 11 palms.
- Meeting hall: 15 m precast block on the OSM ring, pilasters, glazed pre-function ribbon, roof plant.
- Materials: image textures only (numpy, make_textures.py): curtain/mirror/crown/lobby glass, concrete, roof, pavers, bark, frond; flats for rail glass, metal, red trim, pool, sign (emissive).
- Concrete/metal/red/sign meshes carry a 2-segment bevel modifier (applied on export).

## Known gaps
- No baked AO; no marina docks/boats (the old "marina in front" is not modelled); hall is a plain block (the saucer-shaped restaurant visible in photos is not in the OSM data); palms are simple geometry (no alpha cards).
- Ground fixed at 3.4 m above the water line for both towers (DEM there is 3.4-4.4, OSM-baked podium areas read 7-8).
- sd_common.preview() pitches the camera the wrong way for look_h > cam_h (acos(d/L) should be acos(-d/L)); this script mirrors look_h around cam_h as a workaround.
