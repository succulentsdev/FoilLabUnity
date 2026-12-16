import bpy, os
S = os.environ.get("SAILOR_WORK", r"C:/FoilLabWork/sailor")
DST = os.environ["DST"]
bpy.ops.wm.open_mainfile(filepath=S + "/sailor_build.blend")
for o in list(bpy.data.objects):
    if o.name not in ("Sailor", "SailorArmature"): bpy.data.objects.remove(o)
import math
arm = bpy.data.objects["SailorArmature"]; arm.rotation_euler[2] += math.pi   # face Blender +Y -> Unity +Z (Humanoid forward)
bpy.ops.object.select_all(action='SELECT'); bpy.context.view_layer.objects.active = arm
bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
bpy.ops.export_scene.fbx(filepath=DST + "/SK_Sailor.fbx", use_selection=True, object_types={'ARMATURE', 'MESH'},
    apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', use_mesh_modifiers=False,
    mesh_smooth_type='FACE', use_tspace=True, add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X',
    bake_anim=False, path_mode='STRIP', embed_textures=False, armature_nodetype='NULL')
print("EXPORTED", os.path.getsize(DST + "/SK_Sailor.fbx"))
