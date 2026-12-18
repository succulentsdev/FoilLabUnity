# Moth upgrade v5 (final; v1-v4 kept). Supersedes v3/AUDIT.md.
Light: AfternoonSunny.exr world (sun az -68 deg boat frame, ~35 deg from hero cam, starboard bow-beam) + matching sun lamp (the EXR sun is low energy), AgX, exposure -0.5. Baseline re-rendered with the same script in ../baseline_hdri.
Clip (8-bit >=254, foil and hull masks): foil 0.000% in 05/06/07/d02/d07; hull max 0.009%.
Free tube ends: before 20 flagged (free_tubes_before.json), after 7 all intended terminals (free_tubes_after.json).
Sail: convex roach, max 0.27 m off the clew-head chord, head chord 0.49 m, flat area 8.18 m2, luff 5.14 m; window = 84% transparent film.
Transom: flat-shaded the single transom n-gon and marked its outline sharp (shading only, no vertex moves).
GLB: Assets/StreamingAssets/boats/international-moth/model.glb, 2,058,456 B (old 4,417,832), 79,042 tris (old 17,556), Draco + clearcoat + texture_transform. See glb_*.json.
