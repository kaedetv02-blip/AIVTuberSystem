from glb_utils import read_glb
j, b = read_glb(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')
sb = j['extensions']['VRMC_springBone']
nodes = j['nodes']

print("=== Kuroe Head Colliders ===")
head_cgs = sb['colliderGroups'][0]
print("Head ColliderGroup:", head_cgs)
for cid in head_cgs['colliders']:
    c = sb['colliders'][cid]
    node = nodes[c['node']]
    print(f"Collider {cid} on node '{node['name']}': shape={c['shape']}")
