import bpy
from mathutils import Vector
from pathlib import Path

root = Path(__file__).parent
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=r'C:\Users\kaede\Downloads\catgirl_parts.glb')

replacements = {
    'anime+character+3d+model_basecolor': bpy.data.images.load(str(root / 'texture_0_clean.png')),
    'cat-eared+anime+girl+3d+model_basecolor': bpy.data.images.load(str(root / 'texture_1_clean.png')),
}
changed = 0
for material in bpy.data.materials:
    if not material.use_nodes:
        continue
    for node in material.node_tree.nodes:
        if node.type == 'TEX_IMAGE' and node.image:
            for name, image in replacements.items():
                if node.image.name.startswith(name):
                    print('REPLACE', material.name, node.image.name, image.filepath)
                    node.image = image
                    changed += 1
                    break
    # Original glTF multiplies both atlases by 0.8, dulling the painted colors.
    for node in material.node_tree.nodes:
        if node.type == 'MIX' and node.data_type == 'RGBA' and node.blend_type == 'MULTIPLY':
            node.inputs[7].default_value = (1.0, 1.0, 1.0, 1.0)
assert changed == 2, f'Expected two texture replacements, got {changed}'

bpy.ops.export_scene.gltf(filepath=str(root / 'catgirl_parts_clean.glb'), export_format='GLB')

objects = [o for o in bpy.context.scene.objects if o.type == 'MESH']
points = [o.matrix_world @ Vector(c) for o in objects for c in o.bound_box]
lo = Vector(tuple(min(p[i] for p in points) for i in range(3)))
hi = Vector(tuple(max(p[i] for p in points) for i in range(3)))
center = (lo + hi) / 2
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
camera.location = center + Vector((0,-1,0)) * max(hi.z-lo.z, hi.x-lo.x, hi.y-lo.y) * 2
camera.rotation_euler = (center-camera.location).to_track_quat('-Z','Y').to_euler()
scene = bpy.context.scene
scene.render.engine = 'BLENDER_EEVEE'
scene.render.resolution_x = 600
scene.render.resolution_y = 800
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.render.filepath = str(root / 'preview_clean_front.png')
bpy.ops.render.render(write_still=True)
