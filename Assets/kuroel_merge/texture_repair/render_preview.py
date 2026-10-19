import bpy
from mathutils import Vector
from pathlib import Path

root = Path(__file__).parent
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=r'C:\Users\kaede\Downloads\catgirl_parts.glb')
objects = [o for o in bpy.context.scene.objects if o.type == 'MESH']
points = [o.matrix_world @ Vector(c) for o in objects for c in o.bound_box]
lo = Vector(tuple(min(p[i] for p in points) for i in range(3)))
hi = Vector(tuple(max(p[i] for p in points) for i in range(3)))
center = (lo + hi) / 2
print('BOUNDS', tuple(lo), tuple(hi))
world = bpy.data.worlds.new('Preview World')
bpy.context.scene.world = world
world.color = (0.8, 0.8, 0.8)
bpy.ops.object.light_add(type='AREA', location=(center.x+2, center.y-3, center.z+3))
bpy.context.object.data.energy = 800
bpy.context.object.data.shape = 'DISK'
bpy.context.object.data.size = 5
bpy.ops.object.camera_add()
camera = bpy.context.object
bpy.context.scene.camera = camera
camera.data.type = 'ORTHO'
camera.data.ortho_scale = max(hi.z-lo.z, hi.x-lo.x, hi.y-lo.y) * 1.2
scene = bpy.context.scene
scene.render.engine = 'BLENDER_EEVEE'
scene.render.resolution_x = 600
scene.render.resolution_y = 800
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.render.film_transparent = False
scene.render.resolution_percentage = 100
for label, direction in [('front', (0,-1,0)), ('back',(0,1,0)), ('right',(1,0,0)), ('left',(-1,0,0))]:
    camera.location = center + Vector(direction) * max(hi.z-lo.z, hi.x-lo.x, hi.y-lo.y) * 2
    camera.rotation_euler = (center-camera.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath = str(root / f'preview_{label}.png')
    bpy.ops.render.render(write_still=True)
