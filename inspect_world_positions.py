from glb_utils import read_glb
import json

kuroe_j, _ = read_glb(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')
ruru_j, _ = read_glb(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
nodes_k = kuroe_j['nodes']
nodes_r = ruru_j['nodes']

vrm_k = kuroe_j['extensions']['VRMC_vrm']['humanoid']['humanBones']
vrm_r = ruru_j['extensions']['VRMC_vrm']['humanoid']['humanBones']

# Calculate world positions for key bones
def get_world_pos(nodes, vrm_bones, bone_name):
    """Walk spine up to accumulate world position"""
    bone_path = {
        'hips': ['hips'],
        'spine': ['hips', 'spine'],
        'chest': ['hips', 'spine', 'chest'],
        'upperChest': ['hips', 'spine', 'chest', 'upperChest'],
        'leftShoulder': ['hips', 'spine', 'chest', 'upperChest', 'leftShoulder'],
        'leftUpperArm': ['hips', 'spine', 'chest', 'upperChest', 'leftShoulder', 'leftUpperArm'],
        'rightShoulder': ['hips', 'spine', 'chest', 'upperChest', 'rightShoulder'],
        'rightUpperArm': ['hips', 'spine', 'chest', 'upperChest', 'rightShoulder', 'rightUpperArm'],
    }
    path = bone_path.get(bone_name, [bone_name])
    pos = [0.0, 0.0, 0.0]
    for bp in path:
        bd = vrm_bones.get(bp, {})
        nidx = bd.get('node')
        if nidx is not None:
            t = nodes[nidx].get('translation', [0,0,0])
            for i in range(3):
                pos[i] += t[i]
    return pos

print("=== World Positions Comparison ===")
bones_to_compare = ['hips', 'spine', 'chest', 'upperChest', 'leftShoulder', 'leftUpperArm']
for b in bones_to_compare:
    p_k = get_world_pos(nodes_k, vrm_k, b)
    p_r = get_world_pos(nodes_r, vrm_r, b)
    print(f"{b}:")
    print(f"  Kuroe: [{p_k[0]:.4f}, {p_k[1]:.4f}, {p_k[2]:.4f}]")
    print(f"  Ruru:  [{p_r[0]:.4f}, {p_r[1]:.4f}, {p_r[2]:.4f}]")

# Specifically check shoulder Y offset relative to upperChest
print("\n=== Shoulder Y offset from upperChest ===")
for model, nodes, vrm in [("Kuroe", nodes_k, vrm_k), ("Ruru", nodes_r, vrm_r)]:
    uc_idx = vrm.get('upperChest', {}).get('node')
    ls_idx = vrm.get('leftShoulder', {}).get('node')
    if uc_idx and ls_idx:
        uc = nodes[uc_idx].get('translation', [0,0,0])
        ls = nodes[ls_idx].get('translation', [0,0,0])
        print(f"{model}: upperChest.trans_y={uc[1]:.4f}, leftShoulder.trans_y={ls[1]:.4f}")
        print(f"  shoulder_y_relative_to_upperChest = {ls[1]:.4f}")
        print(f"  shoulder_x (lateral offset) = {ls[0]:.4f}")
