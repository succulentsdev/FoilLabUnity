# blender -b ArtSource/blend/corsair-f27/F27_master.blend --python export_glb.py -- <out.glb>
import bpy,sys
out=sys.argv[sys.argv.index("--")+1]
bpy.ops.export_scene.gltf(filepath=out,export_format="GLB",export_yup=True,export_apply=True,export_normals=True,export_texcoords=True,
    export_materials="EXPORT",export_extras=True,export_cameras=False,export_lights=False,export_animations=False,export_draco_mesh_compression_enable=False)
