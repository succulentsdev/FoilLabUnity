# HDRP boat materials: less plastic up close

Builds on `Docs/HDRP_REALISM_PASS.md` (sail weave, 6% graphic inset, depth prepass). Nothing paid, no new assets: every texture is
generated at runtime.

## What was wrong

- Every boat part was FoilLab/BoatLit with one smooth, uniform sheen: no micro-surface, no coat over the base, white close to 1.0.
- SSAO was off twice over: `supportSSAO: 0` in `Assets/Settings/FoilLabHDRP.asset` and intensity 0 in
  `Resources/FoilLabHDRPVolume.asset`. And the boat shaders never read HDRP's AO texture anyway.
- The boat shaders' depth prepass (`DepthOnly`, `ColorMask R`) wrote 0 into HDRP's normal buffer, which is the prepass colour
  target under forward rendering, so SSAO would have had garbage normals on the boats.
- Black laminate sails only let `albedo × 0.8 + 0.015` of the sun through: nothing glowed at sunset.

## What changed

**`BoatMaterialDetails.cs` (Runtime/Presentation).** Generates three 256² linear RGBA maps once, on first use, and caches them
(`Get(Pattern)`): RG height slope, B roughness offset (both 0.5-centred, roughness re-centred so the material's value stays the
average), A cavity. The mip chain is filtered on the CPU and each mip's roughness grows by the slope variance it averaged away
(Toksvig), so grit and weave go dull at a distance instead of back to plastic. Uploaded once, non-readable, `HideFlags.DontSave`.
Generating all three takes well under 0.1 s.

| Map | Pattern | Tile |
| --- | --- | --- |
| NonSkid | raised diamonds on a 45° lattice (6 mm pitch) with grit and sand, worn tops, dirty grooves | 18 per m |
| CarbonWeave | 2x2 twill of 2 mm tows, warp and weft trading roughness (the carbon checker), fibre lines | 62.5 per m (40 on sails) |
| Gelcoat | very low orange peel, separate broad roughness blotches | 2 per m |

`ApplyTo(root)` sets each BoatLit material by what the part is, from renderer and material names first, then the baked colour /
roughness / metalness signature for unnamed bake parts. Crew (anything under a `Group` node), glass, nets, rope, wire, hardware,
antifouling and glb sails are left alone. Called once per model from `ClassBoatView.Build`, `BoatBakeView` (Hobie 14) and
`GlbBoatView.SwapMaterials`; `BoatSailsView` and `BoatRigView` set the Hobie's alloy mast and tiller bar directly.

| Kind | Detail | Base | Coat |
| --- | --- | --- | --- |
| Paint (hull, coachroof, livery, trim, painted foils) | gelcoat, slope 0.035, roughness ±0.035 | smoothness 0.87, metal 0, white capped at 0.84 linear | mask 0.9, smoothness 0.95, follows the orange peel |
| NonSkid (deck, pads, EVA) | non-skid, slope 0.45, roughness ±0.22, cavity 0.4 | smoothness 0.32 | none |
| Carbon (spars, foils, cockpit carbon, unnamed carbon parts) | twill, slope 0.18, roughness ±0.16, cavity 0.3 | smoothness 0.80, metal 0 | mask 0.85, smoothness 0.93, smooth over the weave |
| Anodized (Hobie mast, tiller bar, alloy frames) | gelcoat grain, slope 0.02 | keeps its metal, roughness ≥ 0.3 | mask 0.5, smoothness 0.85 |
| Sail (class-boat cloth) | twill as laminate scrim, slope 0.08, roughness ±0.18 | roughness floor 0.42 (was 0.6) | none; translucency, see below |

**`BoatLit.shader`.** New properties `_DetailMap`, `_Detail` (slope, tiles per m, roughness amplitude, cavity), `_Coat` (mask,
smoothness, albedo cap, coat follows detail) and `_Transmit` (tint floor rgb, strength); all default off, so a material nobody set
looks as before. Detail is triplanar in object space scaled to metres (planar in the sail's x-y plane on sails). The clear coat is a
second GGX lobe (F0 0.04) for the sun and the environment, dimming the base by its Fresnel, in `UniversalFragmentPBR`
(`Include/FoilLabHDRP.hlsl`, used only where `clearCoatMask > 0`). Sails: with `_Transmit.w > 0` the sun behind the cloth comes through
`max(albedo, tint floor)` with a forward-scatter lobe toward the sun, cloud-shadowed, cut by 70% at batten pockets and 65% on the luff /
leech / foot tapes and corner and head patches.

**SSAO.** `supportSSAO: 1`; volume: intensity 0.9, radius 0.45 m, direct lighting strength 0.25, temporal accumulation off (the
pipeline has no motion vectors, so it would smear). `FoilLabHdrpSetup` sets the same, so re-running it keeps them. BoatLit and BoatSail
read `_AmbientOcclusionTexture` as HDRP's own forward materials do and apply it to the ambient SH, the environment reflection, the
hemisphere fill and the lake bounce; `directLightingStrength` of it reaches the sun term (`FL_DirectOcclusion`). Their depth passes
are now `DepthForwardOnly` and write normal + roughness into the normal buffer (`Include/FoilLabBoatSurface.hlsl`).

## Why not HDRP/Lit

The brief asked for HDRP `Lit`. The boats stay on FoilLab/BoatLit with Lit's features added instead, because switching would drop
the legacy look's in-shader tone mapping, the hemisphere fill, boat.js's lake bounce / caustics / rims / nav lights and the wet
waterline band, and would need a diffusion profile and keyword setup for every runtime-built material. If the custom-shader route
falls short in Play mode, that switch is the next step.

## Known gaps

- The boat shaders still get no HDRP sun shadows (only the cloud shadow); SSAO's direct strength stands in for contact shadows in
  the cockpit, but a boom or a sail will not cast onto the deck.
- Indirect light is HDRP's ambient probe and sky cube in physical mode (`_FlSH` and `_FlSpecCube` in the legacy look). HDRP
  reflection probes are not sampled, so a probe placed near the boat changes nothing.
- glb sails (AC50 jib) get no detail or translucency: their cloth plane isn't known.
- Nothing here was compiled or rendered in Unity. Only the detail-map generator was run (outside Unity, with stand-in engine types).

## Play-mode checklist

1. Unity compiles with no errors; EditMode tests pass (`BoatMaterialDetailsTests`, plus GerstnerGpuParityTests and the sim tests, untouched).
2. Frame debugger, depth prepass: the boat draws under `DepthForwardOnly`; Rendering Debugger > Lighting > Fullscreen debug mode
   `ScreenSpaceAmbientOcclusion` shows dark contact in the cockpit, under the boom fittings and at the hull-deck joins, not noise.
3. Close-up, IMOCA, midday (F7 Realistic Clear Midday), camera in the cockpit: the coachroof reads as glossy gelcoat with a sharp
   coat highlight and faint orange peel, white no longer clipping; the non-skid deck is matte with visible grit at a metre; the
   cockpit corners darken.
4. Close-up of an AC40 / AC75 mast, boom or foil: carbon twill visible under a smooth coat highlight, fading to satin at distance
   without shimmer.
5. Mid-distance, sunset (F7 Golden Hour), sun behind the sails: black sails glow amber through the cloth, darker along the luff,
   leech, foot, corner patches and batten pockets; grazing light picks out the laminate texture instead of a flat black.
6. Hobie 14: the hulls look gelcoated, the mast anodised, the sails unchanged except contact darkening.
7. Shadowed sides of the hulls stay lifted by the sky (no crushed black); if SSAO is too strong, lower intensity in
   `FoilLabHDRPVolume.asset`.
8. Deck walking and the E interactables still work (ClassBoatView only gained one line after `SetTack`), the per-tack sail lettering
   still swaps, and clouds no longer draw over the sails (the depth prepass fix).

## Realism pass, batch 1 (IMOCA 60, AC75)

- `BoatMaterialDetails`: new kinds `Metal` (winches, blocks, cleats, rails, steel / titanium: metallic 0.92, smoothness ~0.66) and `Foil` (wet-sanded, smoothness 0.88, full coat);
  anodised alloy is now metallic >= 0.9, smoothness 0.58-0.68.
- `BoatCockpitKit`, from class references (Yachting World's Charal tour, Wikimedia Commons IMOCA cockpit photos, America's Cup / Yachting World AC75 write-ups):
  IMOCA = no wheels (modern foilers steer with a tiller from a folding seat): carbon tiller + extension and a seat each side, three screens on the cuddy's aft face; the grinder pedestal and winches are in the bake.
  AC75 = the mandated small wheel with a button cluster and rate dial, a low dash console, a hooded display, and trimmer consoles (screen, joystick, buttons) at the sheet stations; no grinders or winch drums.
  Proportions are estimates (no close-up AC75 helm photo was found); the readouts are static textures. Built once on the class model's root by `ClassBoatView`.
- `DeckLayouts`: sunk cockpits and pods get stair treads (0.30 m rise, 0.34 m run) so every floor change on the way in or out is under `StepUp`; `DeckWalkTests.DeckToHelm_HasNoStepBiggerThanStepUp`.
- `Editor/BoatRealismCapture`: five fixed boat-local first-person shots per boat under frozen golden-hour light, plus a plan view with the deck walk map burned in (`FOILLAB_CAP_MASK=1`).

### IMOCA 60 finished (batch 1)
- Deck: BoatLit `_Deck` blend on upward faces of the glb gelcoat (non-skid 45 tiles/m, slope 0.14, albedo x0.80, no clear coat); topsides stay gloss.
- Cockpit kit (BoatCockpitKit): per-side folding seat and carbon tiller with extension; three readouts (TWS / speed / TWA, decorative) hung under the cuddy roof's aft edge (glb Coachroof overhangs to x = -7.5, underside ~2.75), tipped 18 deg to the helm; two banks of five line clutches on the roof's aft end. The glb CockpitGear already carries the pedestal grinder and pit winches.
- Fixed: kit Box / Torus / Quad meshes were wound inside-out (pale, speckled parts); Hardware_Carbon parts mis-classed as Metal.
- Capture tool: `FOILLAB_CAP_EXTRA=1` adds views 6 (cockpit looking forward) and 7 (helm hardware close-up); the dump prints sim-frame bounds and a UV stretch audit; `FOILLAB_CAP_PROBE=<part>` logs a centreline profile of one part. Plan view now frames the whole hull.
- Known: glb UV stretch is high on Hull (p95 42x median), keel and rudders; detail maps are triplanar so only the livery base map is affected. The walk map lets you stand under the cuddy roof with ~1.1-1.25 m headroom (real crews crouch); no crouch pose yet.

## AC40 deck & cockpit pass (helm and foredeck reference POVs)

Rebuilt in `Tools/BoatPipeline/builders/build_ac40.py` (`build -> export --tri-budget 95000 --no-draco --register-unity`; Blender 5.x with Pillow). The white / blue / black livery is untouched; the photos only drove textures and geometry. Every new part is ray-cast onto the built hull, so it hugs the crown and the cockpit bowl.

- **Geometry:** satin-carbon coaming rails (1.2 cm roll) round both pods, cross ribs, a 6 cm footwell step and inner-wall panel frames per crew pod; 3 mm chamfered EVA pads on the foredeck, side decks, spine and cockpit soles; curved anodised jib track with end stops, a separate `JibCar` under `Pivot_JibCar` and low control lines to deck fairleads; flush rounded-corner hatch with gasket ring and two recessed twist-latches; aero mast collar + fairleads; clevis hinges and fairing lips round the foil-arm pockets; 5 mm acrylic windscreens on both crew pods' forward lips with carbon flanges; F1-style D wheels (`Wheel_Port` / `Wheel_Stbd`, each under its own `Pivot_Wheel_*` on the column axis, +Z toward the driver) and telemetry consoles on the divider hump, with bezel and FOIL / CANT / TRIM / AUTO button pods. The old torus wheels in `DeckGear` are gone. Hull edges carry a 1.5 cm Bevel modifier (angle 60 deg) under the weighted normals.
- **Slots:** `AC40_CarbonSatin` (smoothness 0.54, was Cockpit_Carbon / Satin_Carbon), `AC40_NonSkidEVA` (0.21), `AC40_MetalHardware`, `AC40_AcrylicGlass`, `AC40_TelemetryScreen` (one atlas: screen + four button caps), plus `AC40_Lines` for ropes and gaskets. New parts use planar 1 m UVs; the detail maps are triplanar in object space, so weave and grit can't stretch.
- **Unity:** `BoatMaterialDetails` classes `AC40_MetalHardware` as Metal ahead of the "deck" name rule, and gives the AC40 carbon / EVA their smoothness. `GlbBoatView.SpecialSurface` switches BoatLit's new glass blend (`_Glass`, `Blend One OneMinusSrcAlpha`, queue 3000, no depth prepass) on `AcrylicGlass` and map-driven emission (`_EmitBase`) on `TelemetryScreen`.
- **Manifest:** `Pivot_Wheel_Port`, `Pivot_Wheel_Stbd`, `Pivot_JibCar` appended to the ac40 entry; the foil, rudder and mast pivots are unchanged.
- **Unverified:** nothing was compiled or run in Unity (the editor had this worktree open). Check BoatLit still compiles, the screen glows, the glass is see-through, and run `ClassBoatBakesWiredTests`, `GerstnerGpuParityTests` and the DeckWalk tests.

## First-person realism pass (2026-12-16)

- **Restored from a lost autostash (2026-12-15):** BoatLit / BoatSail again declare and use `_ClothTex` / `_ClothTexP` (scanned sail fabric with parallax, `SailFabric.cs`), `_SailWindow` / `_SailWindowB` (clear jib and main windows), `_Macro.w` (clear-coat smoothness variation), sky light through the cloth, and a `MotionVectors` pass for TAA. The C# had been setting all of these against shaders that ignored them.
- **Gelcoat:** `_PeelMap` / `_Peel` (Pattern.OrangePeel, 4 mm dimples at 5 tiles/m, slope 0.035 in the coat normal, 30% in the base, fades 3-10 m) and `_PrintMap` / `_Print` (woven-roving print-through at 1 cm, and `_Print.z` a warm subsurface wrap at the terminator). Coat smoothness 0.75 -> 0.84 so the peel breaks a sharp highlight instead of sitting under an even satin glaze.
- **Metal:** `BoatMaterialDetails.MetalFloor` lifts a metal's base colour to >= 0.13 (a metal's albedo is its reflectance; black anodise at 0.05 read as plastic). `DeckHardwareStyler` sends anything named anodised to satin alloy, and polished stainless gets faint handling marks.
- **Trampoline:** Pattern.TrampMesh (open over-under mesh, 3.5 mm pitch, Toksvig mips) replaces the 128 px GPU-mipped weave.
- **Sails (BoatLit cloth):** batten rod inside the pocket (opaque against the light), panel seams (`_ClothB.z` count, `.w` half width), warm transmitted light, and the back-lit shadow test taken 6 cm sunward of the cloth so the sail no longer shadows its own glow while the mast, jib and crew still draw on it.
- **Wet surfaces:** runoff streaks are laid out in object metres (they swam with the camera in world space); drying film breaks into beads on smooth surfaces.
- **Camera:** `FirstPersonSailorCamera.WindBuffet` (apparent wind > 14 kt, flogging main) and vertical give under heave.
- **Verified:** editor import and script compile with no errors. Not yet reviewed in a render; `BoatMaterialDetailsTests` and `FirstPersonSailorCameraTests` not run (editor was in use).
