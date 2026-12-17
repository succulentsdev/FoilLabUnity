# Sailor character build

Builds `Assets/FoilLab/Art/Characters/Sailor/SK_Sailor.fbx` and its six textures from the raw downloads. The downloads (about 150 MB) stay out of git.

## Sources (repo root `ArtSource/VenueProps/`)
| Download | What is used |
|---|---|
| `4y2smyqys680-HumanBase.zip` → `BaseHuman.fbx` | Body and skeleton. The 550k-tri sculpt base is decimated to about 12k; its detail is baked into the normal map. Eyes, teeth and brows are dropped because the sunglasses cover them. |
| `lifejacketmodel80mbs.zip` → `LIFE JACKET sketchfab.blend` | PFD foam shells at multires level 2, smoothed to flat foam panels (the level-0 cage and the fit stretch read lumpy) and decimated to about 9k, plus straps. Its 2K KAJUTA textures go into the atlas. The 3K fabric maps are unused. |
| `whitebaseballcap16mb.zip` → `source/Headwear1.zip` → `Hat1.fbx` | Cap, about 1.6k tris |
| `卫衣内搭夹克外套工装裤套装_obj.zip` → `茶色墨镜` object only | Sunglasses, about 0.9k tris. The rest of the outfit is unused (optional spray-top layer later). |
| `newbalanceshoe.glb` | Shoe, about 1.4k tris, mirrored for the other foot |
| `lifevestmodel.zip` | Unused (messy Cinema 4D export) |

The wetsuit is the body mesh itself. A baked skin mask splits neoprene from skin (head above the collar, hands) in the body textures.

## Run
Work folder: `SAILOR_WORK` (default `C:/FoilLabWork/sailor`). Unzip the sources into it as:
`humanbase/BaseHuman.fbx`, `gear/jacket/{source,textures}`, `gear/cap/inner/{Hat1.fbx,Textures1}` (unzip `Headwear1.zip`),
`gear/work/work.obj` (rename the OBJ). Set `SHOE_GLB` in `build.py`/`atlas.py` if the shoe moves. Then run:

```
blender -b --factory-startup -P build.py      # fit + decimate + bake -> $SAILOR_WORK/sailor_build.blend, atlas/T_Sailor_Body_{Normal,SkinMask}
python atlas.py                               # gear atlas (BaseColor/Normal/Mask, 2048)
python body_compose.py                        # body BaseColor/Mask from the skin mask
DST=<repo>/FoilLab-hdrp/Assets/FoilLab/Art/Characters/Sailor blender -b --factory-startup -P export.py
blender -b --factory-startup -P preview.py    # optional Eevee turnaround renders
```
Copy `atlas/T_Sailor_*.png` (minus the SkinMask) into the asset's `Textures/` folder. In Unity, run **FoilLab > Characters > Build Sailor Materials**. `SailorAssetImporter` handles the Humanoid import and texture settings.

Fit knobs (environment variables): `BODY_TRIS`, `PFD_TRIS` (foam shells), `PFD_LEVEL`, `PFD_SMOOTH`, `PFD_LINER_GAP`, `PFD_BLOTCH` (atlas.py: painted wrinkle shading kept, 0-1), `PFD_SX/SY/SZ/Y/Z`, `CAP_W/Y/Z`, `GL_S/GAP/DZ`, `SH_LEN/TOE/Z`, `FOOT_CUT`, `BAKE_RES`.

Result: 28,687 tris, 17.3k verts, 2 material slots (`M_Sailor_Body`, `M_Sailor_Gear`, both HDRP/Lit), valid Humanoid Avatar with 51 bones mapped, A-pose rest, facing +Z, 1.83 m including the cap.
