import bpy
import json
import math
from pathlib import Path

OUT=Path(r'C:\Users\kaede\AIVTuberSystem\Artifacts\SeatedEmotions')
original_scene=bpy.context.scene
verification=bpy.data.scenes.new('FBX verification')
bpy.context.window.scene=verification
report={}
for file in sorted(OUT.glob('*.fbx')):
    before=set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(file))
    created=set(bpy.data.objects)-before
    arm=next(o for o in created if o.type=='ARMATURE')
    action=arm.animation_data.action
    first,last=map(int,action.frame_range)
    feet=['mixamorig:'+s+n for s in ['Left','Right'] for n in ['UpLeg','Leg','Foot']]+['mixamorig:Hips']
    base=None
    initial=None
    previous=None
    drift=0
    worst_angle=0
    worst_bone=''
    for frame in range(first,last+1):
        verification.frame_set(frame)
        matrices={p.name:arm.matrix_world@p.matrix for p in arm.pose.bones}
        if base is None:
            base=matrices
            initial=matrices
        drift=max(drift,max(abs(matrices[n][r][c]-base[n][r][c]) for n in feet for r in range(4) for c in range(4)))
        if previous:
            for n in matrices:
                angle=math.degrees(previous[n].to_quaternion().rotation_difference(matrices[n].to_quaternion()).angle)
                angle=min(angle,360-angle)
                if angle>worst_angle:
                    worst_angle,worst_bone=angle,n
        previous=matrices
    seam=max(abs(matrices[n][r][c]-initial[n][r][c]) for n in matrices for r in range(4) for c in range(4))
    report[file.name]={'bones':len(arm.pose.bones),'frame_range':[first,last],'seconds':(last-first)/verification.render.fps,'lower_body_max_difference':drift,'seam_max_difference':seam,'max_bone_angle_per_frame_degrees':worst_angle,'max_angle_bone':worst_bone}
    assert drift<0.0001,(file.name,'lower body drift',drift)
    assert seam<0.0001,(file.name,'seam',seam)
    assert worst_angle<35,(file.name,'angular discontinuity',worst_angle,worst_bone)
    for o in created:
        bpy.data.objects.remove(o,do_unlink=True)
bpy.context.window.scene=original_scene
bpy.data.scenes.remove(verification)
(OUT/'fbx_roundtrip_validation.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
print(json.dumps(report,indent=2))
