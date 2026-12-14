# HDRP wake: lace foam over a turquoise bubble trail

The trailing wake is no longer a visible ribbon. The trail ribbons that `FoamTrails.cs` already builds (unchanged, so the web-parity tests still hold) are drawn top-down every frame into a world-space wake mask, and the realistic water shader turns that mask into two layers of the water surface itself.

Audit of the old wake and why it looked wrong: `/mnt/project-files/foil-lab-unity/wake-audit.md` (cloud copy). In short: the ribbon's outer edge stayed 28 to 66 percent bright, so its geometric edge showed as a hard line; several alpha-blended ribbons overlapped and started and stopped; the lace noise lived in ribbon-local coordinates, so it stretched and swirled in turns; and the fade was one uniform alpha ramp.

## How it works

| Piece | What it does |
| --- | --- |
| `Runtime/Presentation/WakeMaskView.cs` | Owns one RGBA8 render target (1024² over 300 m, 512² over 200 m on small devices) that follows the boat, snapped to whole texels. Each frame it rasterises the trail mesh into it with one command buffer and sends it to the water. Hides the old on-screen ribbon while the realistic pass is on. Allocated once: no per-frame GC. |
| `Shaders/WakeMask.shader` (`Hidden/FoilLab/WakeMask`) | Draws the ribbons with max blending: R foam coverage (centre churn splitting into the two Kelvin arms, soft cross-track and tail fades), G youth, B bubble coverage (wider and longer than the foam), A age in seconds. Overlapping ribbons never stack. |
| `Shaders/Include/FoilLabWake.hlsl` | `FL_WakeEval`: per water pixel, the two layers. Everything is in world space, drifting with the water. |
| `Shaders/WaterRealistic.shader` | Calls `FL_WakeEval` with the mask, the GPU wake field's foam and bubbles near the boat, and the Kelvin aeration wedge, then lights both layers with the scene's sky and sun. |

Layer A, the bubble trail: turquoise `#0E5A68` (old) to `#2A8F9D` (fresh), with noise-eroded edges, lit by the same ambient and sun as the water, so it dims and warms at sunset and never glows.

Layer B, the lace: Worley cell walls at two scales (about 1.25 m and 0.46 m cells) over a gentle domain warp. Age thins the walls: solid churn behind the transom (0 to 0.15 of the trail), webbing gathered in meandering clumps mid-wake, sparse broken filaments far aft, nothing before the trail ends. Dark water shows through every cell. The fine cells exist only near the stern. Foam is matte (a broad, faint sun lobe), lit by the scene light.

The surface it sits on is the water's own displaced surface, so it follows the live FFT and Gerstner waves exactly. Width, density and length come from the trails, which already scale with speed and hull immersion, and stop feeding when a hull lifts out while foiling.

## Tunables (on `WakeMaskView`)

`FoamScale` (cell size, 1), `EdgeSoftness` (filament edge in cell units, 0.035), `Erosion` (1), `Spread` (outward drift of the lace, 0.05 m per second of age, capped at 1.5 m), `AirDeep`, `AirShallow`, `AirStrength` (0.75).

Note: the material's `_WakeFoam` (default 1.2) is now capped at 1 for the wake, so the old 1.2 boost no longer applies.

## Files touched

New: `WakeMaskView.cs`, `WakeMask.shader`, `Include/FoilLabWake.hlsl` (with .meta files), this doc.
Edited: `WaterRealistic.shader` (wake block and composite), `EnvironmentView.cs` (+5 lines: create, render, dispose), `FoamSprayView.cs` (+4 lines: exposes the trail mesh), `Resources/FoilLabShaderRefs.asset` (+1 line: keeps the new shader in builds).
Not touched: `Runtime/Sim`, `FoamTrails.cs`, `FoamTrails.shader`, the wake field, `WaterUniformDriver.cs`, tests.

## Not verified in the cloud

Nothing here was compiled or rendered in Unity. The look was checked only with an offline numpy port of the shader (top-down previews in `/mnt/project-files/foil-lab-unity/wake-preview/`).

## Play-mode checklist

Realistic water on (Quality High or above), any hull boat, then a catamaran.

Stern chase camera, close:
1. No straight edges, quad seams or segment steps anywhere in the wake, also in a hard turn.
2. No circular smearing or swirling: the lace pattern stays put on the water as the boat moves away from it.
3. Crisp white webbing with dark water visible through the cells, over a soft turquoise trail.
4. The foam rides the waves, not floating above or sinking under them.
5. At sunset the foam warms and the turquoise dims with the light; at night neither glows.

High top-down camera:
6. Solid churn at the transom, webbing breaking into clumps mid-wake, thin filaments far aft, gone before the trail ends.
7. The turquoise trail is wider than the foam and fades out softly, with no square or circular cutoff.
8. A catamaran shows two hull wakes merging; when it foils, they shrink to the strut wakes.

Then:
9. San Diego: check the F11 counter with the wake on screen against the same view with realistic water off.
10. EditMode tests, including `FoamSprayParityTests` and `WakeFieldParityTests`, still pass.
11. Before a player build: FoilLab > Release > Refresh shader references.
