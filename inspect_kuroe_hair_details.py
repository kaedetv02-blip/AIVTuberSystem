from glb_utils import read_glb
j, b = read_glb(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')
sb = j['extensions']['VRMC_springBone']
nodes = j['nodes']

print("=== Kuroe Springs Analysis ===")
for i, s in enumerate(sb['springs']):
    name = s.get('name')
    joint_nodes = [nodes[jt['node']] for jt in s.get('joints', [])]
    node_names = [nd.get('name') for nd in joint_nodes]
    first_trans = joint_nodes[0].get('translation', [0,0,0])
    # classify by name prefix or position
    print(f"Spring {i:2d} ({name}): joints={len(s.get('joints', []))}, first_bone={node_names[0]}, pos={first_trans}")
