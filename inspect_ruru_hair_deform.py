from glb_utils import read_glb
import json

# Inspect Ruru hair bones for deformation issue - check normal vectors and bone weights
ruru_j, ruru_b = read_glb(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
nodes = ruru_j['nodes']
skins = ruru_j.get('skins', [])
meshes = ruru_j.get('meshes', [])
mats = ruru_j.get('materials', [])

print("=== Ruru Skins ===")
for i, skin in enumerate(skins):
    jnt_names = [nodes[j].get('name') for j in skin.get('joints', [])]
    print(f"Skin {i}: name={skin.get('name')}, joints({len(jnt_names)}): {jnt_names[:20]}...")

print("\n=== Ruru Meshes + Skins ===")
for mesh_node in nodes:
    mesh_idx = mesh_node.get('mesh')
    skin_idx = mesh_node.get('skin')
    name = mesh_node.get('name', 'unknown')
    if mesh_idx is not None:
        mesh = meshes[mesh_idx]
        print(f"  Node '{name}': mesh={mesh.get('name')}, skin={skin_idx}")
        # Check TwinTail mesh specifically
        if 'hair' in name.lower() or 'tail' in name.lower() or 'twin' in name.lower():
            print(f"    ** HAIR/TAIL MESH **")

# Also check Ruru spring bone springs for TwinTail
ruru_sb = ruru_j['extensions']['VRMC_springBone']
print("\n=== Ruru TwinTail Springs ===")
for s in ruru_sb['springs']:
    if 'TwinTail' in s.get('name', '') or 'SideHair' in s.get('name', '') or 'FrontHair' in s.get('name', ''):
        joints = s.get('joints', [])
        j0 = joints[0] if joints else {}
        jn = joints[-1] if joints else {}
        print(f"Spring {s.get('name')}:")
        print(f"  Root: stiff={j0.get('stiffness'):.2f}, drag={j0.get('dragForce'):.2f}, grav={j0.get('gravityPower'):.3f}, cgs={s.get('colliderGroups')}, hitR={j0.get('hitRadius'):.3f}")
        print(f"  Tip:  stiff={jn.get('stiffness'):.2f}, drag={jn.get('dragForce'):.2f}, grav={jn.get('gravityPower'):.3f}, hitR={jn.get('hitRadius'):.3f}")
        print(f"  Joints ({len(joints)}): {[nodes[jj['node']]['name'] for jj in joints]}")
