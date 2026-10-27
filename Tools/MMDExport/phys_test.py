import bpy, addon_utils, sys, os, math
argv = sys.argv[sys.argv.index("--")+1:]; PMX, OUT = argv
addon_utils.enable("bl_ext.blender_org.mmd_tools", default_set=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
addon_utils.enable("bl_ext.blender_org.mmd_tools", default_set=True)
bpy.ops.mmd_tools.import_model(filepath=PMX, scale=0.08, rename_bones=False)
root = next(o for o in bpy.data.objects if o.mmd_type=="ROOT")
arm = next(o for o in bpy.data.objects if o.type=="ARMATURE")
sc = bpy.context.scene
bpy.context.view_layer.objects.active = root; root.select_set(True)
bpy.ops.mmd_tools.build_rig()
pb = arm.pose.bones["センター"]
sc.frame_start, sc.frame_end = 1, 45
# 横にステップして急停止＋上半身ひねり
for f, x, rz in ((1,0,0),(10,0,0),(22,0.25,0.5),(26,0.25,0.5)):
    pb.location = (x/0.08*0.08, 0, 0); pb.keyframe_insert("location", frame=f)
    up = arm.pose.bones["上半身"]; up.rotation_mode="XYZ"; up.rotation_euler=(0,rz,0); up.keyframe_insert("rotation_euler", frame=f)
sc.rigidbody_world.point_cache.frame_end = 45
for f in range(1, 46): sc.frame_set(f)
for o in bpy.data.objects:
    if o.mmd_type in ("RIGID_BODY","JOINT") or o.mmd_type.endswith("GRP_OBJ"): o.hide_render = True
for o in bpy.data.objects:
    if o.type=="EMPTY" or (o.type=="MESH" and o.mmd_type!="NONE"): o.hide_render=True
sc.render.engine="BLENDER_WORKBENCH"; sc.display.shading.color_type="TEXTURE"
sc.render.resolution_x, sc.render.resolution_y = 600, 900
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera=cam
cam.data.type="ORTHO"; cam.data.ortho_scale=1.9; cam.location=(0.2,-5,0.78); cam.rotation_euler=(math.radians(90),0,0)
for f in (30, 45):
    sc.frame_set(f); sc.render.filepath=os.path.join(OUT, f"_check_phys_{f}.png"); bpy.ops.render.render(write_still=True)
print("PHYS done")
