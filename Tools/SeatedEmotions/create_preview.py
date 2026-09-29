import bpy
import math
from pathlib import Path
from mathutils import Vector

OUT = Path(r'C:\Users\kaede\AIVTuberSystem\Artifacts\SeatedEmotions')
scene = bpy.context.scene
rig = next(o for o in scene.objects if o.type == 'ARMATURE')
rig.animation_data.action = bpy.data.actions['01_Joy_Seated']
scene.frame_set(1)
bpy.context.view_layer.update()
for obj in list(scene.objects):
    if obj != rig:
        bpy.data.objects.remove(obj, do_unlink=True)

mat = bpy.data.materials.new('Mannequin porcelain')
mat.diffuse_color = (.19,.29,.39,1)
mat.use_nodes = True
bsdf = mat.node_tree.nodes.get('Principled BSDF')
bsdf.inputs['Base Color'].default_value = (.19,.29,.39,1)
bsdf.inputs['Roughness'].default_value = .52

def ellipsoid(name, center, radii, p, direction=None):
    rotation = Vector((0,1,0)).rotation_difference(Vector(direction).normalized()) if direction is not None else None
    deformation_inv = (p.matrix @ p.bone.matrix_local.inverted()).inverted()
    verts, faces = [], []
    rings, slices = 12, 20
    for i in range(rings+1):
        theta = math.pi*i/rings
        for j in range(slices):
            phi = 2*math.pi*j/slices
            v = Vector((radii[0]*math.sin(theta)*math.cos(phi),radii[1]*math.cos(theta),radii[2]*math.sin(theta)*math.sin(phi)))
            if rotation:
                v = rotation @ v
            verts.append(deformation_inv @ (Vector(center)+v))
    for i in range(rings):
        for j in range(slices):
            a = i*slices+j
            b = i*slices+(j+1)%slices
            faces.append((a,b,b+slices,a+slices))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name,mesh)
    scene.collection.objects.link(obj)
    obj.matrix_world = rig.matrix_world.copy()
    obj.data.materials.append(mat)
    for poly in mesh.polygons:
        poly.use_smooth = True
    group = obj.vertex_groups.new(name=p.name)
    group.add(list(range(len(verts))),1,'REPLACE')
    modifier = obj.modifiers.new('Rig','ARMATURE')
    modifier.object = rig

for p in rig.pose.bones:
    n = p.name.split(':')[-1]
    center = (p.head+p.tail)*.5
    if n == 'Hips':
        ellipsoid(n,p.head,(13,9,10),p)
    elif n in ['Spine','Spine1','Spine2']:
        width = {'Spine':11,'Spine1':13,'Spine2':16}[n]
        ellipsoid(n,center,(width,p.length*.75,8.5),p,p.tail-p.head)
    elif n == 'Neck':
        ellipsoid(n,center,(4,p.length*.65,4),p,p.tail-p.head)
    elif n == 'Head':
        ellipsoid(n,p.head+Vector((0,10,0)),(7.8,11,8.5),p)
    elif n.endswith('Shoulder'):
        ellipsoid(n,center,(4.5,p.length*.7,4.5),p,p.tail-p.head)
    elif n.endswith('ForeArm') or n.endswith('Arm'):
        radius = 3.8 if n.endswith('ForeArm') else 4.8
        ellipsoid(n,center,(radius,p.length*.57,radius),p,p.tail-p.head)
        ellipsoid(n+'Joint',p.head,(radius,radius,radius),p)
    elif n.endswith('UpLeg') or n.endswith('Leg'):
        radius = 7 if n.endswith('UpLeg') else 5
        ellipsoid(n,center,(radius,p.length*.56,radius),p,p.tail-p.head)
        ellipsoid(n+'Joint',p.head,(radius,radius,radius),p)
    elif n.endswith('Foot'):
        ellipsoid(n,center,(4.5,p.length*.7,3.5),p,p.tail-p.head)
    elif n.endswith('ToeBase'):
        ellipsoid(n,center,(4.5,p.length*.6,2.6),p,p.tail-p.head)
    elif n.endswith('Hand'):
        ellipsoid(n,center,(3.8,p.length*.64,1.7),p,p.tail-p.head)
    elif 'Hand' in n and n[-1] in '123':
        ellipsoid(n,center,(.85,p.length*.61,.85),p,p.tail-p.head)

def cube(name,location,scale,color):
    bpy.ops.mesh.primitive_cube_add(size=1,location=location)
    obj = bpy.context.object
    obj.name = name
    obj.scale = scale
    material = bpy.data.materials.new(name)
    material.diffuse_color = (*color,1)
    obj.data.materials.append(material)
    bevel = obj.modifiers.new('Soft edges','BEVEL')
    bevel.width = .025
    bevel.segments = 3
    return obj

cube('Seat',(0,-.12,.44),(.52,.47,.07),(.12,.14,.17))
cube('Backrest',(0,.09,.77),(.52,.055,.59),(.12,.14,.17))
for x in [-.21,.21]:
    for y in [-.30,.05]:
        cube('Chair leg',(x,y,.20),(.035,.035,.40),(.10,.12,.15))
cube('Floor',(0,0,-.065),(200,200,.1),(.86,.88,.91))
world = bpy.data.worlds.new('Studio')
world.use_nodes=True
world.node_tree.nodes['Background'].inputs[0].default_value=(.72,.76,.85,1)
world.node_tree.nodes['Background'].inputs[1].default_value=.5
scene.world=world
for name,location,power,size in [('Key',(-3,-4,5),700,4),('Fill',(3,-1,3),450,3),('Rim',(0,3,4),650,3)]:
    data=bpy.data.lights.new(name,'AREA')
    data.energy=power
    data.shape='DISK'
    data.size=size
    obj=bpy.data.objects.new(name,data)
    scene.collection.objects.link(obj)
    obj.location=location
    obj.rotation_euler=(Vector((0,0,.8))-obj.location).to_track_quat('-Z','Y').to_euler()
camera_data=bpy.data.cameras.new('Front')
camera=bpy.data.objects.new('Front',camera_data)
scene.collection.objects.link(camera)
camera.location=(0,-4,1.7)
camera.rotation_euler=(Vector((0,-.13,.8))-camera.location).to_track_quat('-Z','Y').to_euler()
camera_data.type='ORTHO'
camera_data.ortho_scale=1.9
scene.camera=camera
scene.render.engine='CYCLES'
scene.cycles.samples=16
scene.render.resolution_x=512
scene.render.resolution_y=640
scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
scene.view_settings.view_transform='AgX'
for name,frame in [('01_Joy_Seated',67),('02_Anger_Seated',53),('03_Sadness_Seated',79),('04_Enjoyment_SeatedClap',42)]:
    rig.animation_data.action=bpy.data.actions[name]
    scene.frame_set(frame)
    scene.render.filepath=str(OUT/(name+'.png'))
    bpy.ops.render.render(write_still=True)
rig.animation_data.action=bpy.data.actions['01_Joy_Seated']
scene.frame_set(1)
scene.frame_end=151
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'SeatedEmotions.blend'))
print('PREVIEWS_RENDERED')
