import bpy
import json

bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
bpy.ops.import_scene.fbx(filepath=r'C:\Users\kaede\AIVTuberSystem\Assets\X Bot@Sitting (2).fbx')
scene = bpy.context.scene
scene.frame_set(1)
print('OBJECTS', [(o.name, o.type, tuple(o.dimensions)) for o in scene.objects])
for obj in scene.objects:
    if obj.type == 'ARMATURE':
        print('ARMATURE', obj.name, list(obj.matrix_world), 'ACTION', obj.animation_data.action.name)
        print('BONES', json.dumps({p.name: {'head': list(p.head), 'tail': list(p.tail)} for p in obj.pose.bones}))
print('ACTIONS', [(a.name, list(a.frame_range)) for a in bpy.data.actions])
