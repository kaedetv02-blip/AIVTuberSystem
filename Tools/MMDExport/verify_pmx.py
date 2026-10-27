import bpy, sys, os, math, json
from mathutils import Vector
argv = sys.argv[sys.argv.index("--") + 1:]
PMX, OUT = argv[0], argv[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
import addon_utils
addon_utils.enable("bl_ext.blender_org.mmd_tools", default_set=True)
bpy.ops.mmd_tools.import_model(filepath=PMX, scale=0.08, types={"MESH","ARMATURE","PHYSICS","MORPHS","DISPLAY"}, rename_bones=False)
root = next(o for o in bpy.data.objects if o.mmd_type == "ROOT")
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.mmd_type == "NONE"]
need = ["全ての親","センター","上半身","下半身","首","頭","左腕","右腕","左ひじ","左足","左ひざ","左足首","左足ＩＫ","右足ＩＫ","左つま先ＩＫ"]
info = {"bones": len(arm.data.bones), "missing": [n for n in need if n not in arm.pose.bones],
        "morphs": [m.name for m in root.mmd_root.vertex_morphs],
        "rigid": sum(1 for o in bpy.data.objects if o.mmd_type == "RIGID_BODY"),
        "joints": sum(1 for o in bpy.data.objects if o.mmd_type == "JOINT"),
        "verts": sum(len(o.data.vertices) for o in meshes)}
for o in bpy.data.objects:
    if o.mmd_type in ("RIGID_BODY","JOINT","RIGID_GRP_OBJ","JOINT_GRP_OBJ","TEMPORARY_GRP_OBJ"): o.hide_render = True
# 高さ
zs = [ (o.matrix_world @ v.co).z for o in meshes for v in list(o.data.vertices)[::50]]
info["height_m"] = round(max(zs) - min(zs), 3)
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"; sc.display.shading.light = "STUDIO"; sc.display.shading.color_type = "TEXTURE"
sc.render.resolution_x, sc.render.resolution_y = 600, 900
sc.render.film_transparent = False
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
h = info["height_m"]
cam.data.type = "ORTHO"; cam.data.ortho_scale = h * 1.15
cam.location = (0, -5, h / 2); cam.rotation_euler = (math.radians(90), 0, 0)
def shot(name):
    sc.render.filepath = os.path.join(OUT, name); bpy.ops.render.render(write_still=True)
shot("_check_rest.png")
info["bone_names"] = [b.name for b in arm.data.bones][:60]
json.dump(info, open(os.path.join(OUT, "_verify.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
# 表情＋ポーズのテスト
for o in meshes:
    sk = o.data.shape_keys
    if sk:
        for n in ("あ", "笑い"):
            if n in sk.key_blocks: sk.key_blocks[n].value = 1.0
pb = arm.pose.bones
pb["左足ＩＫ"].location = (0, 0.25, 0.4) if False else pb["左足ＩＫ"].location
pb["センター"].location.z -= 0.0
ik = pb["左足ＩＫ"]; ik.matrix = ik.matrix.copy()
import mathutils
m = ik.matrix.copy(); m.translation += Vector((0, -0.15, 0.25)); ik.matrix = m
bpy.context.view_layer.update()
pb["右腕"].rotation_mode = "XYZ"
ra = pb["右腕"]; m = ra.matrix.copy()
rot = mathutils.Matrix.Rotation(math.radians(-60), 4, "Y")
ra.matrix = mathutils.Matrix.Translation(m.translation) @ rot @ mathutils.Matrix.Translation(-m.translation) @ m
bpy.context.view_layer.update()
shot("_check_pose.png")
json.dump(info, open(os.path.join(OUT, "_verify.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("VERIFY", json.dumps(info, ensure_ascii=True))
