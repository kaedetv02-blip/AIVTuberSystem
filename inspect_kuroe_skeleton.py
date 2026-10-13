from glb_utils import read_glb
import json

# Check Kuroe node skeleton for full hierarchy around shoulder/arm
kuroe_j, _ = read_glb(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')
nodes = kuroe_j['nodes']

# Check VRM humanoid bone mapping
vrm_ext = kuroe_j.get('extensions', {}).get('VRMC_vrm', {})
humanoid = vrm_ext.get('humanoid', {})
humanBones = humanoid.get('humanBones', {})

print("=== Kuroe VRM HumanBones (arm/shoulder) ===")
arm_bones = ['leftShoulder', 'leftUpperArm', 'leftLowerArm', 'leftHand',
             'rightShoulder', 'rightUpperArm', 'rightLowerArm', 'rightHand',
             'upperChest', 'chest', 'spine', 'hips']
for bn in arm_bones:
    bd = humanBones.get(bn, {})
    nidx = bd.get('node')
    if nidx is not None:
        n = nodes[nidx]
        trans = n.get('translation', [0,0,0])
        print(f"  {bn} -> node[{nidx}] '{n.get('name')}': trans={[round(t,4) for t in trans]}")

print("\n=== Kuroe node hierarchy around shoulder ===")
def print_node_chain(idx, depth=0):
    n = nodes[idx]
    name = n.get('name', f'node_{idx}')
    trans = n.get('translation', [0,0,0])
    rot = n.get('rotation', [0,0,0,1])
    print("  " * depth + f"[{idx}] {name}: trans={[round(t,4) for t in trans]}")
    for child_idx in n.get('children', []):
        print_node_chain(child_idx, depth+1)

# Get shoulder.L node and print chain
shoulder_l_idx = humanBones.get('leftShoulder', {}).get('node')
if shoulder_l_idx is not None:
    print(f"LeftShoulder chain:")
    print_node_chain(shoulder_l_idx)
