import bpy
import math
import json
from pathlib import Path
from mathutils import Vector, Matrix, Quaternion

ROOT = Path(r'C:\Users\kaede\AIVTuberSystem')
OUT = ROOT / 'Artifacts' / 'SeatedEmotions'
OUT.mkdir(parents=True, exist_ok=True)
scene = bpy.context.scene
rig = next(o for o in scene.objects if o.type == 'ARMATURE')
preview_modifiers = [m for o in scene.objects for m in o.modifiers if m.type == 'ARMATURE' and m.show_viewport]
for m in preview_modifiers:
    m.show_viewport = False
source = bpy.data.actions.get('Armature|mixamo.com|Layer0') or rig.animation_data.action
rig.animation_data.action = source
scene.frame_set(1)
bpy.context.view_layer.update()
base = {p.name: p.matrix_basis.copy() for p in rig.pose.bones}
rest_heads = {p.name: p.head.copy() for p in rig.pose.bones}
base_matrices = {p.name: p.matrix.copy() for p in rig.pose.bones}
source.use_fake_user = True
rig.animation_data.action = None
scene.render.fps = 30

def bone(name):
    return rig.pose.bones['mixamorig:' + name]

def reset():
    for p in rig.pose.bones:
        p.matrix_basis = base[p.name]
    bpy.context.view_layer.update()

def aim(p, direction):
    mat = p.matrix.copy()
    q = (p.tail - p.head).normalized().rotation_difference(direction.normalized())
    mat = q.to_matrix().to_4x4() @ mat
    mat.translation = p.head.copy()
    p.matrix = mat
    bpy.context.view_layer.update()

def arm(side, wrist, pole):
    upper = bone(side + 'Arm')
    lower = bone(side + 'ForeArm')
    shoulder = upper.head.copy()
    delta = Vector(wrist) - shoulder
    direction = delta.normalized()
    a, b = upper.length, lower.length
    distance = min(delta.length, a + b - 0.25)
    along = (a*a - b*b + distance*distance) / (2*distance)
    height = math.sqrt(max(0, a*a - along*along))
    bend = Vector(pole) - shoulder
    bend = (bend - direction * bend.dot(direction)).normalized()
    elbow = shoulder + along*direction + height*bend
    aim(upper, elbow - shoulder)
    aim(lower, shoulder + direction*distance - lower.head)

def hand(side, forward, normal, curl, blend):
    p = bone(side + 'Hand')
    ref = base_matrices[p.name].to_3x3()
    f = (rest_heads['mixamorig:' + side + 'HandMiddle1'] - rest_heads[p.name]).normalized()
    across = rest_heads['mixamorig:' + side + 'HandIndex1'] - rest_heads['mixamorig:' + side + 'HandPinky1']
    n = f.cross(across).normalized()
    if n.z < 0:
        n = -n
    f = ref.inverted() @ f
    n = ref.inverted() @ n
    x = f.cross(n).normalized()
    n = x.cross(f).normalized()
    source_frame = Matrix((x, f, n)).transposed()
    target_f = Vector(forward).normalized()
    target_n = Vector(normal)
    target_n = (target_n - target_f * target_n.dot(target_f)).normalized()
    target_x = target_f.cross(target_n).normalized()
    target_frame = Matrix((target_x, target_f, target_n)).transposed()
    rotation = (target_frame @ source_frame.transposed()).to_quaternion()
    rotation = base_matrices[p.name].to_quaternion().slerp(rotation, blend)
    p.matrix = Matrix.LocRotScale(p.head.copy(), rotation, p.matrix.to_scale())
    bpy.context.view_layer.update()
    palm_normal = p.matrix.to_3x3() @ n
    for finger in ['Index', 'Middle', 'Ring', 'Pinky']:
        for segment in [1, 2, 3]:
            fp = bone(side + 'Hand' + finger + str(segment))
            original = base[fp.name].to_quaternion()
            local_palm = fp.bone.matrix_local.to_3x3().inverted() @ (base_matrices[p.name].to_3x3() @ n)
            axis = Vector((0, 1, 0)).cross(-local_palm).normalized()
            q = Quaternion(axis, math.radians(curl * (75 if segment == 1 else 90)))
            fp.rotation_mode = 'QUATERNION'
            fp.rotation_quaternion = original.slerp(q, blend)
    bpy.context.view_layer.update()
    thumb = bone(side + 'HandThumb1')
    thumb_start = thumb.matrix.to_quaternion()
    folded = bone(side + 'HandPinky1').head - thumb.head
    aim(thumb, folded)
    folded_rotation = thumb.matrix.to_quaternion()
    thumb.matrix = Matrix.LocRotScale(thumb.head.copy(), thumb_start.slerp(folded_rotation, curl*blend*.85), thumb.matrix.to_scale())
    bpy.context.view_layer.update()

def interp(keys, t):
    for i in range(len(keys)-1):
        a, b = keys[i], keys[i+1]
        if t <= b[0]:
            u = max(0, min(1, (t-a[0])/(b[0]-a[0])))
            u = u*u*(3-2*u)
            return [a[j]+(b[j]-a[j])*u for j in range(1, len(a))]
    return keys[-1][1:]

definitions = {
    '01_Joy_Seated': (5, [
        (0,0,17,57,38,0,0,0), (.45,.3,19,68,34,.2,0,0),
        (1,.9,29,97,26,1,-2,-2), (1.65,1,48,137,9,1,-3,-3),
        (2.2,1,49,140,9,0,-3,-2), (2.8,1,46,133,11,0,-1,-1),
        (3.4,1,10,88,29,.65,0,0), (4.45,0,17,57,38,0,0,0), (5,0,17,57,38,0,0,0)]),
    '02_Anger_Seated': (4, [
        (0,0,17,57,38,0,0,0), (.45,1,17,60,37,1,0,3),
        (1,1,24,78,28,1,3,6), (1.5,1,30,97,30,1,6,10),
        (1.85,1,31,101,31,1,7,11), (2.2,1,30,98,30,1,6,10),
        (2.65,1,24,70,35,1,3,5), (3.55,0,17,57,38,0,0,0), (4,0,17,57,38,0,0,0)]),
    '03_Sadness_Seated': (6, [
        (0,0,17,57,38,0,0,0), (.7,.2,15,61,38,.15,4,12),
        (1.3,.8,10,87,34,.1,6,18), (2,1,5.4,106,35,0,9,22),
        (2.6,1,5.4,104.5,37,0,10,23), (3.1,1,5.4,105.2,36,0,9,22),
        (3.6,1,5.4,104.5,37,0,10,23), (4.3,.8,10,86,34,.1,6,17),
        (5.4,0,17,57,38,0,0,0), (6,0,17,57,38,0,0,0)]),
    '04_Enjoyment_SeatedClap': (5, [
        (0,0,17,57,38,0,0,0), (.6,.7,22,78,32,0,0,0),
        (1,1,25,91,31,0,-1,-1), (1.35,1,1.8,91,34,0,-1,-1),
        (1.65,1,20,91,32,0,0,0), (1.95,1,1.8,91,34,0,-1,-1),
        (2.25,1,20,91,32,0,0,0), (2.55,1,1.8,91,34,0,-1,-1),
        (2.85,1,20,91,32,0,0,0), (3.15,1,1.8,91,34,0,-1,-1),
        (3.65,1,10,83,34,0,0,0), (4.5,0,17,57,38,0,0,0), (5,0,17,57,38,0,0,0)])
}

checks = {}
for name, (duration, keys) in definitions.items():
    if name in bpy.data.actions:
        bpy.data.actions.remove(bpy.data.actions[name])
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    rig.animation_data.action = action
    count = duration*30+1
    for frame in range(1, count+1):
        t = (frame-1)/30
        scene.frame_set(frame)
        reset()
        weight, x, y, z, curl, lean, nod = interp(keys, t)
        for label, degrees in [('Spine',lean), ('Spine1',lean*.65), ('Spine2',lean*.35), ('Neck',nod*.3), ('Head',nod*.7)]:
            p = bone(label)
            mat = p.matrix.copy()
            rot = Matrix.Rotation(math.radians(degrees), 4, 'X')
            result = rot @ mat
            result.translation = p.head
            p.matrix = result
            bpy.context.view_layer.update()
        for side, sign in [('Left',1), ('Right',-1)]:
            neutral = rest_heads['mixamorig:' + side + 'Hand']
            target = Vector((sign*x,y,z))
            target = neutral.lerp(target, weight)
            pole = (sign*(35 if name.startswith('01') else 32), 74, 12)
            if name.startswith('03'):
                pole = (sign*14, 73, 27)
            pole = rest_heads['mixamorig:' + side + 'ForeArm'].lerp(Vector(pole), weight)
            arm(side, target, pole)
            forward = (sign*.16,1,0)
            normal = (0,0,1)
            if name.startswith('03'):
                forward = (sign*-.12,.8,-.35)
                normal = (0,-.4,-1)
            elif name.startswith('04'):
                forward = (sign*-.10,1,0)
                normal = (-sign,0,0)
            hand(side, forward, normal, curl, weight)
        if weight == 0:
            reset()
        for p in rig.pose.bones:
            p.rotation_mode = 'QUATERNION'
            p.keyframe_insert('location', frame=frame, group=p.name)
            p.keyframe_insert('rotation_quaternion', frame=frame, group=p.name)
            p.keyframe_insert('scale', frame=frame, group=p.name)
    scene.frame_start = 1
    scene.frame_end = count
    bpy.ops.object.select_all(action='DESELECT')
    rig.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(filepath=str(OUT / (name + '.fbx')), use_selection=True, object_types={'ARMATURE'}, add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False, bake_anim_simplify_factor=0, axis_forward='-Z', axis_up='Y')
    reference = None
    max_drift = 0
    for frame in range(1,count+1):
        scene.frame_set(frame)
        positions = [bone(n).matrix.copy() for n in ['Hips','LeftUpLeg','RightUpLeg','LeftLeg','RightLeg','LeftFoot','RightFoot']]
        if reference is None:
            reference = positions
        max_drift = max(max_drift, max(abs(a[r][c]-b[r][c]) for a,b in zip(reference,positions) for r in range(4) for c in range(4)))
    scene.frame_set(1)
    first = {p.name:p.matrix.copy() for p in rig.pose.bones}
    scene.frame_set(count)
    seam = max(abs(p.matrix[r][c]-first[p.name][r][c]) for p in rig.pose.bones for r in range(4) for c in range(4))
    checks[name] = {'seconds':duration,'frames':count,'lower_body_max_drift':max_drift,'start_end_max_difference':seam}
    print(name, checks[name])
rig.animation_data.action = bpy.data.actions['01_Joy_Seated']
scene.frame_start, scene.frame_end = 1,151
scene.frame_set(1)
for m in preview_modifiers:
    m.show_viewport = True
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'SeatedEmotions.blend'))
(OUT / 'validation.json').write_text(json.dumps(checks, indent=2), encoding='utf-8')
print('EXPORTED', str(OUT))
