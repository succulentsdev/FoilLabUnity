# Manchester Grand Hyatt from the harbor

The Seaport and Harbor towers are the first building pair in the harbor visual pass. The existing landmark anchors, height targets, scale and OSM exclusion areas remain in place. Only these two of the twelve records changed.

## Reference and interpretation

- downtownviewsandiegocloser.mp4 and midwaytohyattsunny.mp4 informed the roof profiles, window spacing, pale stone strips and dark glazing.
- sandiegodowntownclosewaterfront.mp4 and sandiegodowntownviewfromwater.mp4 helped check the narrower end elevations and how the towers overlap on approach.

The steeper Seaport roof and shallower Harbor crown have distinct silhouettes. Recessed panes, shade variation, projecting mullions and podium trim use the shared Unity materials. Dimensions of these details were estimated visually. This is authored geometry guided by video, with no Hyatt splat training or photo textures.

## Reproduction

From the FoilLab-hdrp project root in PowerShell, stage the two outputs for comparison.

~~~powershell
$h = 'D:/Tools/sailborne-recon/hyatt'
& D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P Tools/VenueBake/blender_sandiego_heroes.py -- "$h/check.bytes" "$h/check.fbx"
& D:/Tools/sailborne-recon/venv/Scripts/python.exe "$h/bounds.py" "$h/backup/sandiego-heroes.bytes" "$h/check.bytes"
~~~

The installed runtime file is Assets/StreamingAssets/baked/landmarks/sandiego-heroes.bytes. The matching art file is Assets/FoilLab/Art/Venues/SanDiego/SanDiegoHeroes.fbx. Local originals are under D:/Tools/sailborne-recon/hyatt/backup.

## Review

Open D:/Tools/sailborne-recon/hyatt/compare.html locally. ShotTool used a 3 m camera, 50° vertical field of view, 1920 × 1080 and 24 warm renders. Golden hour used 7° and EV 9.83. Clear afternoon used 42° and EV 13. See the adjacent look JSON files for poses. ShotTool records the projection after restoring the editor target, so its horizontal coefficient can vary with editor layout. Check landmark alignment in the actual PNGs with verify.py.

The two towers total 22,858 triangles, up from 1,932. The complete bake uses 30,737 of 40,000. Unity reports 29,528 with the separate Midway model. Remaining buildings will need more selective geometry or a revised budget backed by profiling. These editor captures do not benchmark player performance or cover night lighting.
Both SanDiegoHeroTests methods passed by direct invocation in the Unity editor. Median displacement of tracked features with low tracking error was under 0.01 px for each of eight matched pairs. At 250 m the plain end wall and simple waterfront remain conspicuous.
