# HDRP Water Master Stack test (timeboxed)

Goal: get HDRP's water lighting, shadows, refraction, caustics and underwater by drawing **our** SeaField waves through a copy of
HDRP's default `Water.shadergraph`, instead of HDRP's own FFT bands. The physics and the drawn surface must stay the same
surface (< 2 cm). This is a test, not the shipping path: WaterRealistic stays the default until this passes.

## What is in the branch
| Piece | Where | What it does |
|---|---|---|
| Custom Function file | `Shaders/HdrpSpike/FoilLabSeaWaterSG.hlsl` | `FoilLabSeaDisplacement` (vertex) and `FoilLabSeaNormal` (fragment): the same `FL_SeaFactors` / `FL_SeaDispF` terms WaterRealistic draws and the physics integrates. |
| Bridge | `Runtime/Presentation/Hdrp/HdrpWaterGraphSpike.cs` | Publishes the sea uniforms as shader globals (`EnvironmentView.PublishSeaGlobals`), hides WaterRealistic's mesh, **F9** flips between the two for A/B. |
| Setup menu | **FoilLab ▸ HDRP ▸ Water Graph Spike ▸ Set Up / Remove** | Turns on `supportWater`, copies the default graph to `Shaders/HdrpSpike/FoilLabSeaWater.shadergraph`, makes a material, adds an infinite Ocean WaterSurface with HDRP's bands, ripples and foam turned off, plus the bridge. Remove undoes it. (**Set Up Pipeline** also turns `supportWater` off again.) |

## Wiring the graph (about five minutes, by hand)
Open `Shaders/HdrpSpike/FoilLabSeaWater.shadergraph`.

1. **Vertex.** Add a Custom Function node: Type File, Source `FoilLabSeaWaterSG.hlsl`, Name `FoilLabSeaDisplacement`.
   - Input `PositionWS` (Vector3). Outputs `Displacement` (Vector3), `LowFrequencyHeight` (Float), `SSSMask` (Float).
   - Feed `PositionWS` from the same node that feeds **Evaluate Simulation Displacement** today (Compute Vertex Position Water).
   - Connect its three outputs to **Pack Water Vertex Data** in place of Evaluate Simulation Displacement's. Delete that node.
2. **Fragment normals.** Add a second Custom Function: same file, Name `FoilLabSeaNormal`.
   - Input `PositionWS` (Vector3) from a Position node (World). Outputs `NormalWS`, `LowFrequencyNormalWS` (Vector3).
   - Connect them to the **Normal (World Space)** and **Low Frequency Normal** blocks in place of what Evaluate Simulation
     Additional Data gives. Leave that node for foam/surface data, or delete it if nothing else uses it.
3. Save. Run **Set Up** again so the material picks up the graph. Press Play on a Sea map.

## What to check (pass = keep going, fail beyond an easy fix = fall back to Option 1)
1. **Sync.** Turn on F3 and park the boat. The hull waterline should sit on the HDRP surface the same as on WaterRealistic
   (F9 to flip). Anything visibly off (> 2 cm) is a fail: the vertex stage isn't drawing our surface.
2. **Shadows.** The boat and sails should cast onto the water, and the water should take the sun shadow.
3. **Underwater.** Dip the camera under: the HDRP underwater volume should line up with our surface, no gap or doubled surface.
4. **Refraction and caustics** should follow our waves, not flat water or HDRP's bands.
5. **Latency.** Fast pans and a moving boat: no frame of lag between hull and waves (the sea uniforms are set in the same
   LateUpdate as WaterRealistic's, at SimRunner.RenderTime).
6. **Cost.** Profiler: HDRP still runs its water simulation passes even with the bands at 0. Note the GPU ms beside WaterRealistic's.

## Known risks
- HDRP may still evaluate its band textures for foam, caustics and the underwater line even though we replaced the
  displacement. If the underwater line or caustics follow HDRP's (flat) sea, that's the "fights our displacement" case.
- HDRP's water mesh is its own quadtree; the far mesh drops short waves by camera distance (`spacing` in the file), not by the
  exact grid spacing WaterRealistic uses. Near the boat every ridden wave is kept.
- The include declares the sea uniforms as plain globals, so the copied graph isn't SRP Batcher compatible. Fine for a test.
- Shore damping, swell attenuation and the depth cap come from `uWaveAtten` (already a global), so they work unchanged.

## Fallback (Option 1)
If any check fails beyond an easy fix: run **Remove**, leave `supportWater` off, and keep WaterRealistic. The next step there is
the known regressions in `HDRP_WATER_AND_6DOF.md`: real-time sun shadows into `FL_MainLightShadow`, and HDRP fog / volumetrics.
