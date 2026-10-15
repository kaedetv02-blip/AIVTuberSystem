from glb_utils import read_glb
j, b = read_glb(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
mats = j['materials']
meshes = j['meshes']

print("=== Meshes and Materials in Ruru ===")
for m_idx, mesh in enumerate(meshes):
    print(f"Mesh {m_idx}: {mesh.get('name')}")
    for p_idx, prim in enumerate(mesh.get('primitives', [])):
        mat_id = prim.get('material')
        mat_name = mats[mat_id]['name'] if mat_id is not None and mat_id < len(mats) else 'None'
        print(f"  Prim {p_idx}: material {mat_id} ({mat_name})")
