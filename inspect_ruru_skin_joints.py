from glb_utils import read_glb

ruru_j, ruru_b = read_glb(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
nodes = ruru_j['nodes']
skins = ruru_j.get('skins', [])

# Check the skin joint list - specifically looking for thigh/leg bones
skin = skins[0]
joints = skin.get('joints', [])
print('All Skin Joints:')
for idx, j in enumerate(joints):
    name = nodes[j].get('name')
    print(f"  [{idx}] -> node[{j}] = {name}")
