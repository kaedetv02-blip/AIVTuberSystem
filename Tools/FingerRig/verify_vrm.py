import bpy, addon_utils, sys, os, math
from mathutils import Matrix, Vector
argv = sys.argv[sys.argv.index("--")+1:]; SRC, OUT, TAG, MODE = argv
bpy.ops.wm.read_factory_settings(use_empty=True)
addon_utils.enable("bl_ext.blender_org.vrm", default_set=True)
bpy.ops.import_scene.vrm(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type=="ARMATURE")
arm.data.pose_position = "POSE"
hb = arm.data.vrm_addon_extension.vrm1.humanoid.human_bones
try: arm.data.vrm_addon_extension.vrm1.humanoid.pose = "currentPose"
except Exception: pass
names = [n for n in dir(hb) if any(f in n for f in ("thumb","index","middle","ring","little"))]
found = {n: getattr(hb, n).node.bone_name for n in names if hasattr(getattr(hb, n), "node") and getattr(hb, n).node.bone_name}
print("FINGERS", len(found))
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="POSE")
def rot_world(pb, axis, deg):
    m = pb.matrix.copy(); h = m.translation.copy()
    pb.matrix = Matrix.Translation(h) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-h) @ m
    bpy.context.view_layer.update()
ang = {"fist": (55, 75, 55, 35, 30), "relax": (25, 35, 25), "spread": (0,0,0,0,0)}[MODE]
for side, ax in (("left", Vector((0,1,0))), ("right", Vector((0,-1,0)))):
    for f in ("index","middle","ring","little"):
        for k, seg in enumerate(("proximal","intermediate","distal")):
            bn = found.get(f"{side}_{f}_{seg}")
            if bn: rot_world(arm.pose.bones[bn], ax, ang[k])
    # 親指：手のひら側へ
    for k, seg in enumerate(("metacarpal","proximal","distal")):
        bn = found.get(f"{side}_thumb_{seg}")
        if bn:
            pb = arm.pose.bones[bn]
            d = (pb.tail - pb.head).normalized()
            rot_world(pb, d.cross(Vector((0,0,-1))).normalized(), {"fist": (15, 35, 30), "relax": (5, 15, 15)}.get(MODE, (0,0,0))[k])
bpy.ops.object.mode_set(mode="OBJECT")
sc=bpy.context.scene
sc.render.engine="BLENDER_WORKBENCH"; sc.display.shading.color_type="TEXTURE"
sc.render.resolution_x = sc.render.resolution_y = 800
cam=bpy.data.objects.new("c",bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera=cam
cam.data.type="ORTHO"
lh = arm.pose.bones[getattr(hb, os.environ.get("SIDE","left") + "_hand").node.bone_name]
c = arm.matrix_world @ (lh.head + (lh.tail-lh.head)*float(os.environ.get("VZ_OFF","1.2")))
for name, loc, rot, sc_ in (("top",(c.x,c.y,c.z+2),(0,0,0),float(os.environ.get("VZ","0.2"))),("front",(c.x,c.y-2,c.z),(90,0,0),float(os.environ.get("VZ","0.2"))),("back",(c.x,c.y+2,c.z),(90,0,180),float(os.environ.get("VZ","0.2"))),("bottom",(c.x,c.y,c.z-2),(180,0,0),float(os.environ.get("VZ","0.2")))):
    cam.data.ortho_scale = sc_
    cam.location=loc; cam.rotation_euler=[math.radians(a) for a in rot]
    sc.render.filepath=os.path.join(OUT, f"v_{TAG}_{MODE}_{name}.png"); bpy.ops.render.render(write_still=True)
