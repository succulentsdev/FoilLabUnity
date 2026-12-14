# Landmark photo trial

This is an editor experiment. The game does not import the files in Tools.
The pilot perspective-corrects a small patch of wall, estimates window coverage from colour and uses the existing world-space facade shader. It replaces the shared precast material on the San Diego heroes or the CDA resort wall material for the second capture only. It leaves the geometry, trim, water and lighting systems intact. The second pass also changes the stone and glass tints, tile scale and normal map, so this measures a material change as a whole.

## Photo credits

- [Manchester Grand Hyatt Hotel, San Diego](https://commons.wikimedia.org/wiki/File:Manchester_Grand_Hyatt_Hotel,_San_Diego.jpg) by Bernard Gagnon. The cropped, rectified, brightness-adjusted hyattColor and derived hyattMask are offered under [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/).
- [Coeur d'Alene Resort, hotel buildings, east side](https://commons.wikimedia.org/wiki/File:Coeur_d%27Alene_Resort,_hotel_buildings,_east_side.jpg) by Ken Lund. The cropped, rectified, brightness-adjusted eastColor and derived eastMask are offered under [CC BY-SA 2.0](https://creativecommons.org/licenses/by-sa/2.0/).

The adjacent JSON files record Commons metadata. Keep attribution with any shared adaptations. The original files are in Shots/PhotoPilot01 as hyatt.jpg and east.jpg. To rebake with Python, Pillow and NumPy, run from the project root.

    python Tools/PhotoPilot/bake.py Shots/PhotoPilot01

## Reproduce

Use a fresh disposable copy of Assets, Packages and ProjectSettings. Close that copy before installing. The installer adds an editor script and modifies ShotTool only in the copy. Use a new output directory each time.

    ./Tools/PhotoPilot/InstallInCopy.ps1 D:/DisposableFoilLab
    ./Tools/PhotoPilot/Run.ps1 D:/DisposableFoilLab D:/PhotoTrialResults

Compare look0 through look2 to photo0 through photo2 within each folder. Verify the logged sun elevation and the rendered sky separately. Editor render timings include synchronization and are only a rough check. No splats, third-party runtime plugins or new scene objects are required.

The capture harness forces three HDRI presets in the disposable copy. Folder 38 uses Partly cloudy, 4 uses Golden hour and 3 uses Sunset. Numbers are approximate clock targets. The HDRI supplies the actual light direction. The default Night panorama includes unrelated urban landmarks and is excluded. To produce two comparison sheets on Windows after both runs, use the output root as the argument.

    python Tools/PhotoPilot/compare.py D:/PhotoTrialResults

## Gaussian splatting

[UnityGaussianSplatting](https://github.com/aras-p/UnityGaussianSplatting) provides an HDRP example and a viewer for pre-trained data. This test does not install the package. A future trial needs overlapping calibrated views, a reconstruction pipeline with suitable usage rights, and measurements for both the main and planar reflection cameras. The two independent facade photographs cannot supply that coverage.

## First run, December 14

Use Shots/PhotoPilot01/hdri for the final comparison. Earlier trials in the parent folder had mismatched sky or exposure settings. The 18 pairs passed check.py. Both editors logged a SearchDatabase indexing exception during initialization and exited successfully. No extra draw calls were recorded. Median editor render time changed from 35.1 to 46.0 ms in San Diego and 45.6 to 43.0 ms at CDA. This single run cannot establish player performance. Daylight exposure drift makes the daylight pairs unreliable. Golden hour shows clearer window patterns especially at CDA. The facade test does not address city massing or terrain. No continuous sailing, night, or GPU benchmarks were validated.
