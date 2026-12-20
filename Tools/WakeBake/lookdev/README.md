# Wake bake look-dev renderer

Replays a wake cache (`Assets/StreamingAssets/wake/hobie16_u*.bytes`, format v1 or v2) the way `WakeBakePlayback.cs` +
`CSBake` do (numpy port), instances low-poly spheres per grain with Geometry Nodes and renders with EEVEE.
No Unity editor needed. 1920x1080, 30 fps, every frame, one camera view per clip.

```
D:\Blender\blender.exe -b --factory-startup --python Tools/WakeBake/lookdev/render_bake.py -- --view bow   --seconds 3 --cache Assets/StreamingAssets/wake/hobie16_u45.bytes
D:\Blender\blender.exe -b --factory-startup --python Tools/WakeBake/lookdev/render_bake.py -- --view chase --seconds 3
D:\Blender\blender.exe -b --factory-startup --python Tools/WakeBake/lookdev/render_bake.py -- --view overhead --seconds 3
```

Output: frames `D:\FoilLabWakeBake\lookdev\<name>\f0001.png ...`, `<name>.mp4` (H.264 via Blender's FFMPEG) and
`<name>_still.png` (middle frame), `<name>` = `<speed>_<view>_v<format>` unless `--name` is given.

Options: `--view bow|chase|overhead`, `--seconds`, `--turn deg/s`, `--sun-elev deg` (25), `--cache path`, `--out dir`,
`--samples` (32), `--ico-sub` (grain sphere subdivisions, 2), `--grain-scale` (1.0), `--exposure` (-0.6),
`--res-pct 50` (quick test), `--only-frame N --count M` (render M frames from N, no mp4).

Quick test: `... -- --view bow --name t --res-pct 50 --only-frame 40` (first run compiles shaders, ~40 s).
