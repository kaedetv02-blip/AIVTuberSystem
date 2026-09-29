import bpy
import json
from mathutils import Vector

rig = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
report = {}
for side in ['Left', 'Right']:
    names = [side+n for n in ['ForeArm','Hand','HandIndex1','HandMiddle1','HandPinky1','HandThumb1','HandThumb2','HandThumb3']]
    report[side] = {n: {'head':list(rig.data.bones['mixamorig:'+n].head_local),'tail':list(rig.data.bones['mixamorig:'+n].tail_local)} for n in names}
print(json.dumps(report))
