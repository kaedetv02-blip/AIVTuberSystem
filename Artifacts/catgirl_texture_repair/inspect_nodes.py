import bpy
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=r'C:\Users\kaede\Downloads\catgirl_parts.glb')
for m in bpy.data.materials:
 n=m.node_tree.nodes.get('Mix');print(m.name,n.data_type,n.blend_type)
 for i,s in enumerate(n.inputs):
  if hasattr(s,'default_value'): print(i,s.name,tuple(s.default_value) if hasattr(s.default_value,'__len__') else s.default_value)
