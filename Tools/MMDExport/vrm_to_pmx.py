"""VRM（UniVRM / VRM Add-on で読める VRM 1.0）を MMD の PMX に変換する。Blender のバックグラウンドで実行する。

blender -b --factory-startup --python vrm_to_pmx.py -- <入力.vrm> <出力フォルダ> <モデル名> <英語名>

- 腕を MMD 標準の A ポーズ（約35度下げ）にしてから、MMD 標準ボーン名（センター/上半身/左腕…）に付け替える
- 全ての親・センター・足IK・つま先IK を追加
- VRM の表情（あいうえお・まばたき・喜怒哀楽）を MMD の表情モーフに焼き込む
- VRM のスプリングボーンを MMD の剛体・ジョイント（揺れ物理）に、コライダーを体の当たり判定に変換
"""
import bpy, sys, os, math, json, re
from mathutils import Vector, Matrix, Euler

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT_DIR, MODEL_NAME, MODEL_NAME_E = argv[0], argv[1], argv[2], argv[3]
ARM_DOWN_DEG = 35.0
os.makedirs(OUT_DIR, exist_ok=True)
TEX_DIR = os.path.join(OUT_DIR, "tex")
os.makedirs(TEX_DIR, exist_ok=True)
report = {"model": MODEL_NAME}

bpy.ops.wm.read_factory_settings(use_empty=True)
import addon_utils
for m in ("bl_ext.blender_org.vrm", "bl_ext.blender_org.mmd_tools"):
    addon_utils.enable(m, default_set=True)
bpy.ops.import_scene.vrm(filepath=SRC)
ctx = bpy.context
scene = ctx.scene

arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
arm_name = arm.name
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
ext = arm.data.vrm_addon_extension

# ------------------------------------------------------------------ ボーン親子付けのメッシュをウェイト付きに直す
for obj in meshes:
    has_mod = any(m.type == "ARMATURE" for m in obj.modifiers)
    bone_parent = obj.parent == arm and obj.parent_type == "BONE" and obj.parent_bone
    weighted = has_mod and len(obj.vertex_groups) > 0
    if weighted and not bone_parent: continue
    bn = obj.parent_bone if bone_parent else None
    mw = obj.matrix_world.copy()
    obj.parent = None
    obj.data.transform(arm.matrix_world.inverted() @ mw, shape_keys=True)
    obj.matrix_world = arm.matrix_world.copy()
    obj.parent = arm; obj.parent_type = "OBJECT"; obj.matrix_parent_inverse = arm.matrix_world.inverted()
    if bn is None:
        # 親ボーンが無いメッシュは頭ボーン付近ならそこへ（念のため）
        bn = arm.data.vrm_addon_extension.vrm1.humanoid.human_bones.head.node.bone_name
    if not weighted:
        for g in list(obj.vertex_groups): obj.vertex_groups.remove(g)
        vg = obj.vertex_groups.new(name=bn); vg.add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")
    if not has_mod:
        m = obj.modifiers.new("Armature", "ARMATURE"); m.object = arm
    print("REWEIGHT", obj.name, "->", bn)

# ------------------------------------------------------------------ 情報の取り出し（改名前に）
human = {}
hb = ext.vrm1.humanoid.human_bones
for name in dir(hb):
    try:
        v = getattr(hb, name)
        if hasattr(v, "node") and getattr(v.node, "bone_name", ""):
            human[name] = v.node.bone_name
    except Exception:
        pass

EXPR_MAP = {"aa": ("あ", "MOUTH"), "ih": ("い", "MOUTH"), "ou": ("う", "MOUTH"), "ee": ("え", "MOUTH"), "oh": ("お", "MOUTH"),
            "blink": ("まばたき", "EYE"), "blink_left": ("ウィンク", "EYE"), "blink_right": ("ウィンク右", "EYE"),
            "happy": ("笑い", "EYE"), "angry": ("怒り", "EYEBROW"), "sad": ("困る", "EYEBROW"),
            "relaxed": ("なごみ", "EYE"), "surprised": ("びっくり", "EYE")}
CUSTOM_MAP = {"jitome": ("ジト目", "EYE"), "winkLeft": ("ウィンク２", "EYE"), "winkRight": ("ｳｨﾝｸ２右", "EYE")}
expressions = []  # (mmd名, 区分, [(mesh名, key名, 重み)])
ex = ext.vrm1.expressions
for key, (jp, cat) in EXPR_MAP.items():
    e = getattr(ex.preset, key, None)
    if e is not None and len(e.morph_target_binds):
        expressions.append((jp, cat, [(b.node.mesh_object_name, b.index, b.weight) for b in e.morph_target_binds]))
for c in ex.custom:
    if c.custom_name in CUSTOM_MAP and len(c.morph_target_binds):
        jp, cat = CUSTOM_MAP[c.custom_name]
        expressions.append((jp, cat, [(b.node.mesh_object_name, b.index, b.weight) for b in c.morph_target_binds]))

sb = ext.spring_bone1
springs = []
for s in sb.springs:
    joints = [(j.node.bone_name, j.hit_radius, j.stiffness, j.drag_force) for j in s.joints if j.node.bone_name]
    springs.append((s.vrm_name, joints))
colliders = []
for c in sb.colliders:
    obj = getattr(c, "bpy_object", None)
    if obj is None: continue
    shape = c.shape_type
    if shape == "Sphere":
        r = c.shape.sphere.radius
    else:
        r = c.shape.capsule.radius
    head = obj.matrix_world.translation.copy()
    tail = None
    for ch in obj.children:
        if "End" in ch.name: tail = ch.matrix_world.translation.copy()
    colliders.append((c.node.bone_name, shape, r, head, tail))
report["springs"] = len(springs); report["colliders"] = len(colliders)

# ------------------------------------------------------------------ 表情を MMD 名のシェイプキーに焼き込む
def set_all_keys(obj, value=0.0):
    if obj.data.shape_keys:
        for kb in obj.data.shape_keys.key_blocks[1:]:
            kb.value = value
baked = {}
for jp, cat, binds in expressions:
    by_mesh = {}
    for mesh_name, key, w in binds:
        by_mesh.setdefault(mesh_name, []).append((key, w))
    for mesh_name, items in by_mesh.items():
        obj = bpy.data.objects.get(mesh_name)
        if obj is None or not obj.data.shape_keys: continue
        kbs = obj.data.shape_keys.key_blocks
        set_all_keys(obj, 0.0)
        ok = False
        for key, w in items:
            if key in kbs:
                kbs[key].slider_max = max(kbs[key].slider_max, 1.0)
                kbs[key].value = min(1.0, kbs[key].value + w); ok = True
        if ok:
            obj.shape_key_add(name="__mmd__" + jp, from_mix=True)
            baked.setdefault(jp, []).append(mesh_name)
        set_all_keys(obj, 0.0)
# 元のキーを消して、MMD 名だけ残す
for obj in meshes:
    sk = obj.data.shape_keys
    if not sk: continue
    for kb in list(sk.key_blocks)[1:]:
        if not kb.name.startswith("__mmd__"):
            obj.shape_key_remove(kb)
    for kb in sk.key_blocks[1:]:
        kb.name = kb.name[len("__mmd__"):]
report["morphs"] = sorted(baked.keys())

# ------------------------------------------------------------------ 腕を A ポーズにしてレストに適用（シェイプキー込み）
def select_only(obj):
    for o in list(ctx.view_layer.objects):
        if o is not None: o.select_set(False)
    obj.select_set(True); ctx.view_layer.objects.active = obj

arm.data.pose_position = "POSE"
try: ext.vrm1.humanoid.pose = "currentPose"
except Exception as e: print("pose mode", e)
select_only(arm)
bpy.ops.object.mode_set(mode="POSE")
for side, sign in (("left", 1), ("right", -1)):
    bname = human.get(side + "_upper_arm")
    if not bname: continue
    pb = arm.pose.bones[bname]
    head = (arm.matrix_world @ pb.head) if False else pb.head.copy()
    rot = Matrix.Rotation(math.radians(ARM_DOWN_DEG) * sign, 4, "Y")
    pb.matrix = Matrix.Translation(head) @ rot @ Matrix.Translation(-head) @ pb.matrix
    ctx.view_layer.update()
bpy.ops.object.mode_set(mode="OBJECT")
arm.data.pose_position = "POSE"
ctx.view_layer.update()
_lb = arm.pose.bones[human["left_upper_arm"]]
print("APOSE_CHECK", tuple(round(x,3) for x in (_lb.tail - _lb.head).normalized()))

dg = ctx.evaluated_depsgraph_get()
def eval_coords(obj):
    arm.data.pose_position = "POSE"
    dg.update()
    ev = obj.evaluated_get(dg)
    me = ev.to_mesh()
    co = [v.co.copy() for v in me.vertices]
    ev.to_mesh_clear()
    return co
for obj in meshes:
    if not any(m.type == "ARMATURE" for m in obj.modifiers): continue
    sk = obj.data.shape_keys
    if sk:
        set_all_keys(obj, 0.0)
        results = {}
        base = eval_coords(obj)
        for kb in sk.key_blocks[1:]:
            set_all_keys(obj, 0.0); kb.value = 1.0
            results[kb.name] = eval_coords(obj)
        set_all_keys(obj, 0.0)
        for i, v in enumerate(obj.data.vertices): v.co = base[i]
        for i, d in enumerate(sk.key_blocks[0].data): d.co = base[i]
        for kb in sk.key_blocks[1:]:
            co = results[kb.name]
            for i, d in enumerate(kb.data): d.co = co[i]
    else:
        base = eval_coords(obj)
        for i, v in enumerate(obj.data.vertices): v.co = base[i]
    obj.data.update()
print("BAKE_CHECK pose_position", arm.data.pose_position, [ (o.name, round(max(v.co.x for v in o.data.vertices),3)) for o in meshes[:2]])
select_only(arm)
bpy.ops.object.mode_set(mode="POSE")
bpy.ops.pose.select_all(action="SELECT")
bpy.ops.pose.armature_apply(selected=False)
bpy.ops.object.mode_set(mode="OBJECT")

# ------------------------------------------------------------------ 元モデルで浮いている金具（クロエの腰の左右）を服にくっつける
FLOATERS = {}  # 元の VRM 側で修正済み（Tools/VRMFix）
_OLD_FLOATERS = {"Body": [((0.213, -0.117, 0.889), 0.03), ((0.214, -0.066, 0.880), 0.03),
                     ((-0.213, -0.117, 0.889), 0.03), ((-0.214, -0.066, 0.880), 0.03)]}
import bmesh
from mathutils.kdtree import KDTree
for mesh_name, targets in FLOATERS.items():
    obj = bpy.data.objects.get(mesh_name)
    if obj is None or "catgirl" not in os.path.basename(SRC).lower() and "kuroe" not in os.path.basename(SRC).lower():
        continue
    me = obj.data
    bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table()
    comp_of = [-1] * len(bm.verts); comps = []
    for v in bm.verts:
        if comp_of[v.index] >= 0: continue
        cid = len(comps); stack = [v]; comp_of[v.index] = cid; comp = []
        while stack:
            x = stack.pop(); comp.append(x.index)
            for e in x.link_edges:
                o = e.other_vert(x)
                if comp_of[o.index] < 0: comp_of[o.index] = cid; stack.append(o)
        comps.append(comp)
    bm.free()
    mw = obj.matrix_world
    for center, rad in targets:
        c = Vector(center)
        sel = [cp for cp in comps if len(cp) < 400 and ((sum((mw @ me.vertices[i].co for i in cp), Vector()) / len(cp)) - c).length < rad]
        if not sel: print("FLOATER not found", center); continue
        moving = set(i for cp in sel for i in cp)
        # 動かさない側：同じ高さ付近の、もっと内側（体寄り）の頂点
        kd = KDTree(len(me.vertices)); n = 0
        for v in me.vertices:
            if v.index in moving: continue
            w = mw @ v.co
            if abs(w.z - c.z) < 0.08 and abs(w.x) < abs(c.x) - 0.005 and abs(w.y - c.y) < 0.08:
                kd.insert(w, v.index); n += 1
        kd.balance()
        best = None
        for i in moving:
            w = mw @ me.vertices[i].co
            co, idx, d = kd.find(w)
            if co is not None and (best is None or d < best[2]): best = (i, idx, d, co, w)
        i, idx, d, co, w = best
        shift = (co - w) * (1.0 - 0.003 / max(d, 1e-6))
        inv = mw.inverted().to_3x3()
        local_shift = inv @ shift
        for vi in moving: me.vertices[vi].co += local_shift
        if me.shape_keys:
            for kb in me.shape_keys.key_blocks:
                for vi in moving: kb.data[vi].co += local_shift
        # ウェイトも付け先の服と同じにして、一緒に動くように
        src_groups = [(g.group, g.weight) for g in me.vertices[idx].groups]
        for vg in obj.vertex_groups: vg.remove(list(moving))
        for gi, wt in src_groups: obj.vertex_groups[gi].add(list(moving), wt, "REPLACE")
        print("FLOATER moved", center, "by", round(shift.length, 4), "m")
    me.update()

# ------------------------------------------------------------------ ボーンを MMD 標準に
NAMES = {"hips": "下半身", "spine": "上半身", "chest": "上半身2", "upper_chest": "上半身3", "neck": "首", "head": "頭",
         "left_eye": "左目", "right_eye": "右目",
         "left_shoulder": "左肩", "left_upper_arm": "左腕", "left_lower_arm": "左ひじ", "left_hand": "左手首",
         "right_shoulder": "右肩", "right_upper_arm": "右腕", "right_lower_arm": "右ひじ", "right_hand": "右手首",
         "left_upper_leg": "左足", "left_lower_leg": "左ひざ", "left_foot": "左足首", "left_toes": "左つま先",
         "right_upper_leg": "右足", "right_lower_leg": "右ひざ", "right_foot": "右足首", "right_toes": "右つま先"}
FINGERS = {"thumb_metacarpal": "親指０", "thumb_proximal": "親指１", "thumb_distal": "親指２",
           "index_proximal": "人指１", "index_intermediate": "人指２", "index_distal": "人指３",
           "middle_proximal": "中指１", "middle_intermediate": "中指２", "middle_distal": "中指３",
           "ring_proximal": "薬指１", "ring_intermediate": "薬指２", "ring_distal": "薬指３",
           "little_proximal": "小指１", "little_intermediate": "小指２", "little_distal": "小指３"}
for side, jp in (("left", "左"), ("right", "右")):
    for k, v in FINGERS.items(): NAMES[f"{side}_{k}"] = jp + v

english = {}
select_only(arm)
bpy.ops.object.mode_set(mode="EDIT")
eb = arm.data.edit_bones
hips = eb[human["hips"]]; spine = eb[human["spine"]]
hips_h = hips.head.copy()
root = eb.new("全ての親"); root.head = Vector((0, 0, 0)); root.tail = Vector((0, 0, 0.12))
center = eb.new("センター"); center.head = Vector((0, hips_h.y, hips_h.z * 0.62)); center.tail = center.head + Vector((0, 0, -0.08))
center.parent = root
# 元の根っこのボーンは全ての親の下へ
for b in eb:
    if b.parent is None and b not in (root,):
        if b.name != "センター": b.parent = root
hips.parent = center
spine.parent = center
spine.use_connect = False
# 下半身は下向きに（PMX では見た目のみ）
legs_mid = (eb[human["left_upper_leg"]].head + eb[human["right_upper_leg"]].head) / 2
hips.head = spine.head.copy(); hips.tail = legs_mid
# IK ボーン
for side, jp in (("left", "左"), ("right", "右")):
    foot = eb[human[side + "_foot"]]
    ik = eb.new(jp + "足ＩＫ"); ik.head = foot.head.copy(); ik.tail = foot.head + Vector((0, -0.08, 0)); ik.parent = root
    toes_name = human.get(side + "_toes")
    toe_pos = eb[toes_name].tail.copy() if toes_name else foot.tail.copy()
    tik = eb.new(jp + "つま先ＩＫ"); tik.head = toe_pos; tik.tail = toe_pos + Vector((0, 0, -0.05)); tik.parent = ik
    for b in (ik, tik): b.use_deform = False
for b in (root, center): b.use_deform = False
bpy.ops.object.mode_set(mode="OBJECT")

# 改名（頂点グループも一緒に変わる）
rename = {}
for k, jp in NAMES.items():
    bn = human.get(k)
    if bn and bn in arm.data.bones:
        english[jp] = bn
        rename[bn] = jp
for old, new in rename.items():
    arm.data.bones[old].name = new
for obj in meshes:
    for vg in obj.vertex_groups:
        if vg.name in rename: vg.name = rename[vg.name]

# IK 拘束
select_only(arm)
bpy.ops.object.mode_set(mode="POSE")
pbs = arm.pose.bones
for jp in ("左", "右"):
    knee = pbs.get(jp + "ひざ"); ankle = pbs.get(jp + "足首")
    if knee:
        c = knee.constraints.new("IK"); c.target = arm; c.subtarget = jp + "足ＩＫ"; c.chain_count = 2; c.iterations = 40
        # ひざは後ろにだけ曲がるように
        ax = (arm.matrix_world.to_3x3() @ knee.bone.matrix_local.to_3x3()) @ Vector((1, 0, 0))
        v = (ankle.bone.head_local - knee.bone.head_local) if ankle else Vector((0, 0, -1))
        back = ax.cross(v).y > 0
        knee.lock_ik_y = True; knee.lock_ik_z = True
        knee.use_ik_limit_x = True
        if back: knee.ik_min_x, knee.ik_max_x = math.radians(0.5), math.radians(180)
        else: knee.ik_min_x, knee.ik_max_x = math.radians(-180), math.radians(-0.5)
    if ankle:
        c = ankle.constraints.new("IK"); c.target = arm; c.subtarget = jp + "つま先ＩＫ"; c.chain_count = 1; c.iterations = 3
bpy.ops.object.mode_set(mode="OBJECT")

# ------------------------------------------------------------------ MMD モデルに変換
for o in [o for o in bpy.data.objects if o.type == "EMPTY"]:
    bpy.data.objects.remove(o, do_unlink=True)
ctx.view_layer.update()
arm = bpy.data.objects[arm_name]
select_only(arm)
bpy.ops.mmd_tools.convert_to_mmd_model(scale=0.08, convert_material_nodes=True)
from bl_ext.blender_org.mmd_tools.core.model import FnModel, Model
from bl_ext.blender_org.mmd_tools.core.material import FnMaterial
from bl_ext.blender_org.mmd_tools.core.rigid_body import FnRigidBody
root_obj = FnModel.find_root_object(arm)
root_obj.mmd_root.name = MODEL_NAME
root_obj.mmd_root.name_e = MODEL_NAME_E
root_obj.mmd_root.comment_text = ""
for pb in arm.pose.bones:
    pb.mmd_bone.name_j = pb.name
    pb.mmd_bone.name_e = english.get(pb.name, pb.name if pb.name.isascii() else "")
cats = {jp: cat for jp, cat, _ in expressions}
for vm in root_obj.mmd_root.vertex_morphs:
    vm.category = cats.get(vm.name, "OTHER")

# ------------------------------------------------------------------ 材質
def safe(n): return re.sub(r"[^0-9A-Za-z_\-]+", "_", n)[:60]
saved = {}
for obj in meshes:
    for m in obj.data.materials:
        if m is None or m.name in saved: continue
        mt = m.vrm_addon_extension.mtoon1
        img = None
        try:
            img = mt.pbr_metallic_roughness.base_color_texture.index.source
        except Exception:
            img = None
        mm = m.mmd_material
        f = list(mt.pbr_metallic_roughness.base_color_factor)
        mm.diffuse_color = f[:3]; mm.alpha = f[3]
        mm.ambient_color = [min(1.0, c * 0.6) for c in f[:3]]
        mm.specular_color = (0, 0, 0); mm.shininess = 5
        mm.is_double_sided = bool(mt.double_sided)
        mm.enabled_toon_edge = True; mm.edge_color = (0.12, 0.08, 0.1, 1.0); mm.edge_weight = 0.4
        mm.enabled_self_shadow = True; mm.enabled_self_shadow_map = True; mm.enabled_drop_shadow = True
        mm.is_shared_toon_texture = True; mm.shared_toon_texture = 1
        if img is not None:
            path = os.path.join(TEX_DIR, safe(img.name) + ".png")
            if path not in saved.values():
                img2 = img.copy(); img2.filepath_raw = path; img2.file_format = "PNG"; img2.save()
            FnMaterial(m).create_texture(path)
        saved[m.name] = img.name if img else ""
report["materials"] = saved

# ------------------------------------------------------------------ 物理（剛体・ジョイント）
rig_group = FnModel.ensure_rigid_group_object(ctx, root_obj)
joint_group = FnModel.ensure_joint_group_object(ctx, root_obj)
bones = arm.data.bones
def wpos(v): return arm.matrix_world @ v
GROUP_BODY, GROUP_ANCHOR = 0, 15
def category(name):
    n = name.lower()
    if re.match(r"(lk|st|fronthair|sidehair|twintail|hair)", n): return "hair", 1
    if re.match(r"(skirt|cl|cr|bg|frill|sleeve)", n): return "cloth", 2
    return "acc", 3
PARAMS = {  # 質量, 移動減衰, 回転減衰, 回転制限(x,y,z 度), 回転ばね
    "hair": (0.15, 0.6, 0.9, (25, 8, 25), 30),
    "cloth": (0.3, 0.5, 0.9, (30, 6, 20), 40),
    "acc": (0.2, 0.6, 0.95, (15, 6, 15), 60),
}
def mask_for(group, extra=()):
    m = [False] * 16
    m[group] = True
    for g in extra: m[g] = True
    return m

made = {}
def add_rigid(name, bone, shape, head, tail, radius, dyn_type, group, mask, mass=1.0, ld=0.5, ad=0.5):
    obj = FnRigidBody.new_rigid_body_object(ctx, rig_group)
    if shape == "SPHERE" or tail is None or (tail - head).length < 1e-4:
        loc = head; rot = Euler((0, 0, 0)); size = Vector((radius, 0, 0)); shape = "SPHERE"
    else:
        d = tail - head
        loc = (head + tail) / 2
        rot = Vector((0, 1, 0)).rotation_difference(d.normalized()).to_euler("YXZ")
        size = Vector((radius, max(d.length - radius * 0.5, radius * 0.5), 0))
    FnRigidBody.setup_rigid_body_object(obj=obj, shape_type=0 if shape == "SPHERE" else 2, location=loc, rotation=rot,
                                        size=size, dynamics_type=dyn_type, collision_group_number=group,
                                        collision_group_mask=mask, name=name, bone=bone, mass=mass,
                                        linear_damping=ld, angular_damping=ad, friction=0.5, bounce=0.0)
    return obj

# 体の当たり判定（VRM コライダー）
body_count = 0
for i, (bone_name, shape, r, head, tail) in enumerate(colliders):
    bn = rename.get(bone_name, bone_name)
    if bn not in bones: continue
    add_rigid(f"体_{bn}_{i}", bn, "SPHERE" if shape == "Sphere" else "CAPSULE", head, tail, max(r, 0.01), 0,
              GROUP_BODY, mask_for(GROUP_BODY, (GROUP_ANCHOR,)), mass=1.0)
    body_count += 1
anchors = {}
def anchor_for(bone_name):
    if bone_name in anchors: return anchors[bone_name]
    b = bones[bone_name]
    obj = add_rigid(f"固定_{bone_name}", bone_name, "SPHERE", wpos(b.head_local), None, 0.01, 0,
                    GROUP_ANCHOR, [True] * 16, mass=1.0)
    anchors[bone_name] = obj
    return obj

def add_joint(name, a, b, at, limits_deg, spring):
    j = FnRigidBody.new_joint_object(ctx, joint_group, 0.02)
    lx, ly, lz = [math.radians(v) for v in limits_deg]
    FnRigidBody.setup_joint_object(obj=j, location=at, rotation=Euler((0, 0, 0)), rigid_a=a, rigid_b=b,
                                   maximum_location=Vector((0, 0, 0)), minimum_location=Vector((0, 0, 0)),
                                   maximum_rotation=Euler((lx, ly, lz)), minimum_rotation=Euler((-lx, -ly, -lz)),
                                   spring_angular=Vector((spring, spring, spring)), spring_linear=Vector((0, 0, 0)), name=name)
    return j

dyn_count = 0; joint_count = 0
for sname, joints in springs:
    names = [rename.get(n, n) for n, *_ in joints]
    names = [n for n in names if n in bones]
    # 末端の飾りボーン（_end など、子のない最後のボーン）は剛体にしない
    chain = [n for n in names if not n.lower().endswith("_end")]
    if not chain: continue
    kind, group = category(sname)
    mass, ld, ad, lim, spring = PARAMS[kind]
    parent = bones[chain[0]].parent
    if parent is None: continue
    prev = anchor_for(parent.name)
    hit = {rename.get(n, n): hr for n, hr, *_ in joints}
    for k, bn in enumerate(chain):
        b = bones[bn]
        head = wpos(b.head_local)
        tail = wpos(bones[chain[k + 1]].head_local) if k + 1 < len(chain) else wpos(b.tail_local)
        r = max(hit.get(bn, 0.0), 0.012 if kind == "hair" else 0.02)
        body = add_rigid(f"{bn}", bn, "CAPSULE", head, tail, r, 1, group, mask_for(group, (GROUP_ANCHOR,)),
                         mass=mass * (0.85 ** k), ld=ld, ad=ad)
        add_joint(f"{bn}", prev, body, head, lim, spring)
        prev = body; dyn_count += 1; joint_count += 1
report["physics"] = {"body_colliders": body_count, "dynamic": dyn_count, "anchors": len(anchors), "joints": joint_count}

# ------------------------------------------------------------------ 書き出し
pmx_path = os.path.join(OUT_DIR, MODEL_NAME + ".pmx")
select_only(root_obj)
bpy.ops.mmd_tools.export_pmx(filepath=pmx_path, scale=12.5, copy_textures_mode="OVERWRITE", sort_materials=False,
                             visible_meshes_only=False, fix_bone_order=True, ik_angle_limits="EXPORT_ALL")
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, MODEL_NAME + "_mmd作業用.blend"), compress=True)
report["pmx"] = pmx_path
json.dump(report, open(os.path.join(OUT_DIR, "_export_report.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1, default=str)
print("DONE", json.dumps(report, ensure_ascii=False, default=str)[:2000])
