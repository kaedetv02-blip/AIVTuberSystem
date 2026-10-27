import bpy, addon_utils, sys, os, math, json
import numpy as np
from mathutils import Matrix, Vector
argv = sys.argv[sys.argv.index("--")+1:]; SRC, OUT = argv
bpy.ops.wm.read_factory_settings(use_empty=True)
addon_utils.enable("bl_ext.blender_org.vrm", default_set=True)
bpy.ops.import_scene.vrm(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type=="ARMATURE"); arm.data.pose_position="POSE"
hb = arm.data.vrm_addon_extension.vrm1.humanoid.human_bones
obj = max([o for o in bpy.data.objects if o.type=="MESH"], key=lambda o: len(o.data.vertices))
me = obj.data
dg = bpy.context.evaluated_depsgraph_get()
def coords():
    dg.update(); ev = obj.evaluated_get(dg); m = ev.to_mesh()
    c = np.array([v.co[:] for v in m.vertices]); ev.to_mesh_clear(); return c
rest = coords()
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="POSE")
def rot_world(pb, axis, deg):
    m = pb.matrix.copy(); h = m.translation.copy()
    pb.matrix = Matrix.Translation(h) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-h) @ m
    bpy.context.view_layer.update()
for side, ax in (("left", Vector((0,1,0))), ("right", Vector((0,-1,0)))):
    for f in ("index","middle","ring","little"):
        for k, seg in enumerate(("proximal","intermediate","distal")):
            bn = getattr(hb, f"{side}_{f}_{seg}").node.bone_name
            rot_world(arm.pose.bones[bn], ax, (55,75,55)[k])
bpy.ops.object.mode_set(mode="OBJECT")
pose = coords()
gn = {g.index: g.name for g in obj.vertex_groups}
bad = []
for p in me.polygons:
    vs = list(p.vertices)
    r = [np.linalg.norm(rest[vs[i]] - rest[vs[(i+1)%len(vs)]]) for i in range(len(vs))]
    q = [np.linalg.norm(pose[vs[i]] - pose[vs[(i+1)%len(vs)]]) for i in range(len(vs))]
    s = max(b/(a+1e-9) for a,b in zip(r,q)); s2 = min(b/(a+1e-9) for a,b in zip(r,q))
    if s > 1.6 or s2 < 0.4:
        moved = np.linalg.norm(pose[vs]-rest[vs],axis=1).max()
        if moved < 1e-4: continue
        bad.append((s, s2, p.index, vs))
bad.sort(reverse=True)
print("BAD", len(bad))
for s, s2, pi, vs in bad[:25]:
    info = []
    for v in vs:
        ws = sorted([(round(g.weight,2), gn[g.group]) for g in me.vertices[v].groups if g.weight>0.02], reverse=True)
        info.append((v, [round(x,4) for x in rest[v]], ws))
    print("BADP", round(s,2), round(s2,2), json.dumps(info, ensure_ascii=True))
