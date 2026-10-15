from glb_utils import read_glb
import json

kuroe_j, _ = read_glb(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')
nodes_k = kuroe_j['nodes']

# Check full upper body node tree
def print_node_tree(idx, depth=0, visited=None):
    if visited is None:
        visited = set()
    if idx in visited:
        return
    visited.add(idx)
    n = nodes_k[idx]
    name = n.get('name', f'node_{idx}')
    trans = n.get('translation', [0,0,0])
    print("  " * depth + f"[{idx}] {name}: y={trans[1]:.4f}, x={trans[0]:.4f}, z={trans[2]:.4f}")
    for child_idx in n.get('children', []):
        print_node_tree(child_idx, depth+1, visited)

# Find hips node
vrm_k = kuroe_j['extensions']['VRMC_vrm']['humanoid']['humanBones']
hips_idx = vrm_k['hips']['node']
chest_idx = vrm_k.get('chest', {}).get('node')
upper_chest_idx = vrm_k.get('upperChest', {}).get('node')

print(f"Printing tree from upperChest [node {upper_chest_idx}]:")
print_node_tree(upper_chest_idx)

# Also check all colliders and see which nodes they're on
ruru_j, _ = read_glb(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
nodes_r = ruru_j['nodes']
ruru_sb = ruru_j['extensions']['VRMC_springBone']
print("\n=== Ruru Colliders ===")
for i, c in enumerate(ruru_sb.get('colliders', [])):
    node_name = nodes_r[c['node']].get('name')
    print(f"  [{i}] on '{node_name}': {c['shape']}")

print("\n=== Ruru ColliderGroups ===")
for i, cg in enumerate(ruru_sb.get('colliderGroups', [])):
    print(f"  CG {i}: {cg}")
