from glb_utils import read_glb

ruru_j, ruru_b = read_glb(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
nodes = ruru_j['nodes']
ruru_sb = ruru_j['extensions']['VRMC_springBone']
skins = ruru_j.get('skins', [])

# Check TwinTail bone translations (rest pose positions)
print("=== TwinTail Bone Positions ===")
twin_names = ['TwinTail.L.1', 'TwinTail.L.2', 'TwinTail.L.3', 'TwinTail.L.4', 'TwinTail.L.5', 'TwinTail.L.6', 'TwinTail.L.7']
for name in twin_names:
    for idx, node in enumerate(nodes):
        if node.get('name') == name:
            trans = node.get('translation', [0,0,0])
            print(f"  {name} (node {idx}): trans=[{trans[0]:.4f}, {trans[1]:.4f}, {trans[2]:.4f}]")

# Check FrontHair bone positions
print("\n=== FrontHair Bone Positions ===")
for name in ['FrontHair.1.1', 'FrontHair.2.1', 'FrontHair.3.1']:
    for idx, node in enumerate(nodes):
        if node.get('name') == name:
            trans = node.get('translation', [0,0,0])
            parent_node = None
            for pidx, pnode in enumerate(nodes):
                if idx in pnode.get('children', []):
                    parent_node = pnode.get('name')
            print(f"  {name} (node {idx}): trans=[{trans[0]:.4f}, {trans[1]:.4f}, {trans[2]:.4f}], parent={parent_node}")

# The main issue with dancing deformation is typically:
# 1. Too low stiffness -> hair bends excessively relative to animation speed
# 2. Too low drag -> oscillation doesn't dampen quickly
# 3. Gravity pulling too hard during fast motion
# 4. hitRadius too small -> bones clip through body
# Let's also check what collider groups are NOT assigned (missing protection)
print("\n=== Missing ColliderGroups per Spring ===")
for s in ruru_sb['springs']:
    cgs = s.get('colliderGroups')
    name = s.get('name', '')
    if cgs is None:
        print(f"  NO CGs: {name}")
    elif 'Hair' in name or 'Tail' in name:
        print(f"  Hair/Tail '{name}': cgs={cgs}")
