import bpy, addon_utils, sys, os, math
from mathutils import Vector
argv = sys.argv[sys.argv.index("--")+1:]; SRC, OUT, TAG = argv
bpy.ops.wm.read_factory_settings(use_empty=True)
addon_utils.enable("bl_ext.blender_org.vrm", default_set=True)
bpy.ops.import_scene.vrm(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type=="ARMATURE")
COL = {"Thumb": (1,0.2,0.2), "Index": (1,0.8,0.1), "Middle": (0.2,0.9,0.2), "Ring": (0.2,0.6,1), "Little": (0.8,0.3,1)}
SEG = {"Metacarpal": 0.45, "Proximal": 0.6, "Intermediate": 0.8, "Distal": 1.0}
for o in bpy.data.objects:
    if o.type != "MESH": continue
    me = o.data
    attr = me.color_attributes.new("wv", "FLOAT_COLOR", "POINT")
    gn = {g.index: g.name for g in o.vertex_groups}
    for v in me.vertices:
        c = Vector((0.35,0.35,0.35)); tot = 0
        acc = Vector((0,0,0))
        for g in v.groups:
            n = gn.get(g.group, "")
            for f, col in COL.items():
                if n.startswith(f + "_"):
                    seg = n.split("_")[1].split(".")[0]
                    acc += Vector(col) * SEG.get(seg, 1) * g.weight; tot += g.weight
        c = c * (1 - tot) + acc
        attr.data[v.index].color = (c.x, c.y, c.z, 1)
    for m in o.data.materials:
        pass
sc=bpy.context.scene
sc.render.engine="BLENDER_WORKBENCH"; sc.display.shading.color_type="VERTEX"; sc.display.shading.light="FLAT"
sc.render.resolution_x = sc.render.resolution_y = 900
cam=bpy.data.objects.new("c",bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera=cam
cam.data.type="ORTHO"; cam.data.ortho_scale=0.13
hb = arm.data.vrm_addon_extension.vrm1.humanoid.human_bones
lh = arm.data.bones[hb.left_hand.node.bone_name]
c = arm.matrix_world @ (lh.head_local + (lh.tail_local-lh.head_local)*1.4)
for name, loc, rot in (("top",(c.x,c.y,c.z+2),(0,0,0)),("front",(c.x,c.y-2,c.z),(90,0,0)),("bottom",(c.x,c.y,c.z-2),(180,0,0))):
    cam.location=loc; cam.rotation_euler=[math.radians(a) for a in rot]
    sc.render.filepath=os.path.join(OUT, f"w_{TAG}_{name}.png"); bpy.ops.render.render(write_still=True)
