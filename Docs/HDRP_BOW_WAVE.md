# Layered bow wave (HDRP)

The bow wave is now four layers driven by one CPU core (`BowWaveCore`, plain C#, tested outside Unity):

| Layer | What you see | Code |
|---|---|---|
| 1. Curl | The sheet peeling off the stem: clings to the hull, buckles and curls outward with a jagged crest; emerald-to-teal glow when backlit; dense foam where it is high and curved, lacy foam on the receding slope | `BowSheetView.cs`, `Shaders/BowSheet.shader` |
| 2. Crest foam | Tumbling white sheets breaking off the lip in bursts (noise along the bow and in time), landing flat on the water and fading | `BowWave/BowWaveView.cs`, `Shaders/BowCrestFoam.shader` |
| 3. Spray and mist | Thousands of droplets (keep 0.4 to 0.7 of the hull's velocity, gravity, drag toward the air, turbulence) with golden backlit glints; soft mist puffs billowing aft | `BowWaveView.cs`, `Shaders/BowSpray.shader` |
| 4. Hull soak | The topsides the sheet runs up go dark and glossy (smoothness 0.95, a small metallic boost, a water film), ragged top edge, splatter spots and drips; wets in ~0.15 s, dries over ~4 s; a slam soaks fully | `Shaders/Include/FoilLabBowSoak.hlsl`, `Shaders/BoatLit.shader` |

The foam the bow wave leaves on the water behind the boat (Grant's Layer 4 "wake ribbons / decals") is left to the separate wake overhaul task, so the two don't edit the same files.

## Where this differs from the Shader Graph / VFX Graph brief

- **Hand-written HDRP shaders, not Shader Graph.** Every Foil Lab water, sky and boat shader is hand-written HLSL on the FoilLabHDRP shim (absolute world positions, the project's own sun, sky, fog and tone map). A Shader Graph material would not match the water's lighting and exposure, and can't be authored outside the editor.
- **No diffusion profile to register.** HDRP's subsurface scattering pipeline only serves HDRP Lit materials in the deferred/SSS path; these are forward transparent shaders. The diffusion profile's colours and thickness are evaluated in the shader instead (`FLB_Transmit`): emerald `#0D5C53` (thick) to teal `#1EA896` (thin) for the curl, warm cream at thickness 0.1 m for the foam. Nothing needs adding to the HDRP Global Settings.
- **No VFX Graph.** The VFX Graph package is not installed, and `.vfx` assets can't be written by hand. Crest foam, droplets and mist are GPU-flown quads instead, the same way the existing fine spray works: the CPU writes only each particle's birth state into a ring buffer (only the new slots are uploaded), and the vertex shader integrates the flight (gravity, exponential drag toward the moving air, turbulence growing with age). Up to 1024 foam sheets, 4096 droplets and 768 mist puffs.
- **Sorting.** Crest foam sheets are sorted back to front on the CPU each frame (allocation-free); droplets and mist are faint and drawn unsorted. All three soft-fade against hulls and foils through the scene depth copy, and particles die or land where they meet the water.
- **"Wind blowing slightly backward"** is the apparent wind: drag pulls particles toward the real air over the ground (boat velocity plus the apparent air flow past the boat), so they fall behind and drift to leeward.
- **Water height** for landing and soak comes from a 16 x 16 grid of `WaveModel.HeightAt` samples around the boat (30 m square, 6 m aft of the boat), refreshed each frame (256 queries).

## Play-mode checklist

1. Open the HDRP scene and sail a displacement hull (IMOCA or J-Class) at 8 to 12 kn. A curl should peel off both sides of the stem: glued to the hull at the bottom, outward curl and ragged crest at the top.
2. Turn to put a low sun ahead (F7 Golden Hour). The curl should glow teal inside and the foam rims warm gold, not grey.
3. Look along the crest: white sheets should break off in irregular bursts, not as a steady wall, then land and fade on the water.
4. Chase camera close in: a fine haze of droplets thrown out and up, with bright golden pinpoint glints into the sun; soft mist drifting aft and to leeward.
5. Sail into a swell or bear away hard: the spray should spike and the topsides should go dark and glossy near the bow, then dry over a few seconds.
6. The soak band should stay on the sides (not the deck), and sails and glass should stay dry.
7. Foil an AC75 or AC40 until the hulls lift: no curl, no spray, no soak.
8. Camera below the waterline: no crest foam or spray drawn.
9. Fire up the Profiler: no GC Alloc from `BowWaveView.Step` inside the environment update.
10. Run EditMode tests: `BowWaveCoreTests` (11 tests).

## Tunables

- `BowWaveCore`: `SheetGain`, `FoamRate`, `DropRate`, `MistRate`, `SlamGain`, `InheritMin`/`InheritMax`, `SoakRise`/`SoakDry`.
- `BowWaveView`: `SoakDarken` (0.62), `SoakSmoothness` (0.95), `SoakMetal` (0.12), `GridExtent`, `GridAft`.
- Material properties on the runtime materials (inspect `BowCrestFoam`, `BowSpray`, `BowSheets` under the environment object): drag, turbulence, opacity, glint strength and colour, transmission.

## Files

New: `Runtime/Presentation/BowWave/BowWaveCore.cs`, `BowWaveView.cs`, `Shaders/BowCrestFoam.shader`, `Shaders/BowSpray.shader`, `Shaders/Include/FoilLabBowWave.hlsl`, `Shaders/Include/FoilLabBowSoak.hlsl`, `Tests/EditMode/BowWaveCoreTests.cs`.
Changed: `BowSheetView.cs` (shape and height moved into the core, same formula), `Shaders/BowSheet.shader` (rewritten), `EnvironmentView.cs` (creates and steps the bow wave view; two new optional shader fields found by name), `Shaders/BoatLit.shader` (soak in the forward pass only).
No physics, foil, wake field or trailing wake foam files changed.
