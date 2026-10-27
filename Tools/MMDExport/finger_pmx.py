import bpy, addon_utils, sys, os, math
from mathutils import Matrix, Vector
argv = sys.argv[sys.argv.index("--")+1:]; PMX, OUT = argv
bpy.ops.wm.read_factory_settings(use_empty=True)
addon_utils.enable("bl_ext.blender_org.mmd_tools", default_set=True)
bpy.ops.mmd_tools.import_model(filepath=PMX, scale=0.08, types={"MESH","ARMATURE"}, rename_bones=False)
arm = next(o for o in bpy.data.objects if o.type=="ARMATURE")
names = [b.name for b in arm.data.bones if "指" in b.name]
print("FINGERBONES", len(names))
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="POSE")
# MMD の手のひら下向き（Aポーズ）で、腕方向に対して曲げる
for side, sgn in (("左", 1), ("右", -1)):
    hand = arm.pose.bones[side + "手首"]
    d = (hand.tail - hand.head).normalized()
    ax = d.cross(Vector((0, 0, -1))).normalized()
    for f in ("人指", "中指", "薬指", "小指"):
        for k, a in zip("１２３", (50, 70, 50)):
            pb = arm.pose.bones.get(side + f + k)
            if pb is None: continue
            m = pb.matrix.copy(); h = m.translation.copy()
            pb.matrix = Matrix.Translation(h) @ Matrix.Rotation(math.radians(a), 4, ax) @ Matrix.Translation(-h) @ m
            bpy.context.view_layer.update()
    for k, a in zip("０１２", (10, 30, 30)):
        pb = arm.pose.bones.get(side + "親指" + k)
        if pb is None: continue
        m = pb.matrix.copy(); h = m.translation.copy()
        pb.matrix = Matrix.Translation(h) @ Matrix.Rotation(math.radians(a), 4, ax) @ Matrix.Translation(-h) @ m
        bpy.context.view_layer.update()
bpy.ops.object.mode_set(mode="OBJECT")
sc=bpy.context.scene
sc.render.engine="BLENDER_WORKBENCH"; sc.display.shading.color_type="TEXTURE"
sc.render.resolution_x, sc.render.resolution_y = 900, 900
cam=bpy.data.objects.new("c",bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera=cam
cam.data.type="ORTHO"; cam.data.ortho_scale=0.35
hb = arm.pose.bones["左手首"]; c = arm.matrix_world @ hb.tail
cam.location=(c.x+0.02, c.y-2, c.z); cam.rotation_euler=(math.radians(90),0,0)
sc.render.filepath=os.path.join(OUT, "_check_fingers.png"); bpy.ops.render.render(write_still=True)
