import bpy
from pathlib import Path

OUT=Path(r'C:\Users\kaede\AIVTuberSystem\Artifacts\SeatedEmotions')
scene=bpy.context.scene
rig=next(o for o in scene.objects if o.type=='ARMATURE')
scene.render.engine='BLENDER_WORKBENCH'
scene.display.shading.light='STUDIO'
scene.display.shading.studiolight_rotate_z=.4
scene.display.shading.color_type='MATERIAL'
scene.display.shading.show_shadows=False
scene.display.shading.show_cavity=True
scene.display.shading.cavity_type='BOTH'
scene.display.shading.background_type='WORLD'
scene.world.color=(.8,.8,.8)
scene.render.resolution_x=384
scene.render.resolution_y=480
scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
for name in ['01_Joy_Seated','02_Anger_Seated','03_Sadness_Seated','04_Enjoyment_SeatedClap']:
    rig.animation_data.action=bpy.data.actions[name]
    last=int(rig.animation_data.action.frame_range[1])
    folder=OUT/'frames'/name
    folder.mkdir(parents=True,exist_ok=True)
    for i,frame in enumerate(range(1,last,3)):
        scene.frame_set(frame)
        scene.render.filepath=str(folder/f'{i:04d}.png')
        bpy.ops.render.render(write_still=True)
        if i=={'01_Joy_Seated':22,'02_Anger_Seated':17,'03_Sadness_Seated':26,'04_Enjoyment_SeatedClap':13}[name]:
            bpy.data.images['Render Result'].save_render(str(OUT/(name+'.png')))
    print('RENDERED',name)
rig.animation_data.action=bpy.data.actions['01_Joy_Seated']
scene.frame_set(1)
scene.frame_end=151
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            area.spaces.active.region_3d.view_perspective='CAMERA'
            area.spaces.active.overlay.show_overlays=False
            area.spaces.active.shading.type='SOLID'
            area.spaces.active.shading.color_type='MATERIAL'
            area.spaces.active.shading.show_shadows=False
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'SeatedEmotions.blend'))
