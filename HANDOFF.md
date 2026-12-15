# Handoff: Corsair F27 Blender model (FoilLab-hdrp, branch hdrp-migration, unpushed)
- Source of truth: ArtSource/blend/corsair-f27/F27_master.blend (edit in place, no generator); export: `blender -b F27_master.blend --python export_glb.py -- out.glb` -> Assets/StreamingAssets/boats/corsair-f27/model.glb. Blender D:\Blender\blender.exe, renders crash often: one process per view + retry.
- Last done: foredeck replaced by new `Foredeck_Skin` crowned surface (step gone), hatch/pad re-seated (script foredeck_skin_edit.py, already applied). Smoothing hull verts in place TEARS the mesh; don't.
- Left: small shards along foredeck sheer edge (x 3-4, near rim), sawtooth at cabin-front seam x~1.7, sheer not rounded, nets render brown, Unity import never checked.
- Next: view ArtSource/captures/f27/pov/*.png, clean rim shards, then open in Unity to verify (mast step height 1.34 must stay).
