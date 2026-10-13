from glb_utils import read_glb
import json

# Check Kuroe node skeleton for arm position
kuroe_j, _ = read_glb(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')
nodes = kuroe_j['nodes']
ruru_j, _ = read_glb(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
ruru_nodes = ruru_j['nodes']

arm_keywords = ['shoulder', 'upperArm', 'arm', 'hips', 'spine', 'chest', 'upperChest', 'neck', 'head']

print("=== Kuroe Bone Translations (arm/shoulder area) ===")
for idx, node in enumerate(nodes):
    name = node.get('name', '')
    if any(k.lower() in name.lower() for k in arm_keywords):
        trans = node.get('translation', [0,0,0])
        print(f"  [{idx}] {name}: trans={[round(t,4) for t in trans]}")

print("\n=== Ruru Bone Translations (arm/shoulder area) ===")
for idx, node in enumerate(ruru_nodes):
    name = node.get('name', '')
    if any(k.lower() in name.lower() for k in arm_keywords):
        trans = node.get('translation', [0,0,0])
        print(f"  [{idx}] {name}: trans={[round(t,4) for t in trans]}")
