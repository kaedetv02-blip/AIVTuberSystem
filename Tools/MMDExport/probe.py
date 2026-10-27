import bpy, sys, json
argv = sys.argv[sys.argv.index("--") + 1:]
src, out = argv[0], argv[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
import addon_utils
for m in ("bl_ext.blender_org.vrm", "bl_ext.blender_org.mmd_tools"):
    addon_utils.enable(m, default_set=True)
bpy.ops.import_scene.vrm(filepath=src)
info = {"objects": [], "humanoid": {}, "expressions": {}, "springs": [], "colliders": 0}
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
info["armature"] = arm.name; info["bones"] = len(arm.data.bones)
for o in bpy.data.objects:
    d = {"name": o.name, "type": o.type}
    if o.type == "MESH":
        d["verts"] = len(o.data.vertices); d["mats"] = [m.name for m in o.data.materials if m]
        d["shapekeys"] = len(o.data.shape_keys.key_blocks) if o.data.shape_keys else 0
    info["objects"].append(d)
ext = arm.data.vrm_addon_extension
h = ext.vrm1.humanoid.human_bones
for name in dir(h):
    try:
        v = getattr(h, name)
        if hasattr(v, "node") and hasattr(v.node, "bone_name") and v.node.bone_name:
            info["humanoid"][name] = v.node.bone_name
    except Exception: pass
ex = ext.vrm1.expressions
for name in ("aa","ih","ou","ee","oh","blink","blink_left","blink_right","happy","angry","sad","relaxed","surprised"):
    e = getattr(ex.preset, name, None)
    if e is None: continue
    binds = [(b.node.mesh_object_name, b.index, round(b.weight, 2)) for b in e.morph_target_binds]
    info["expressions"][name] = {"binds": binds, "mat": len(e.material_color_binds) + len(e.texture_transform_binds)}
for c in ex.custom:
    info["expressions"]["custom:" + c.custom_name] = {"binds": [(b.node.mesh_object_name, b.index, round(b.weight, 2)) for b in c.morph_target_binds]}
sb = ext.spring_bone1
for s in sb.springs:
    info["springs"].append({"name": s.vrm_name, "joints": [j.node.bone_name for j in s.joints][:30], "n": len(s.joints),
                            "colliders": len(s.collider_groups)})
info["colliders"] = [(c.node.bone_name, c.shape_type) for c in sb.colliders]
json.dump(info, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
