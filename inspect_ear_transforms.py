from glb_utils import read_glb
j, b = read_glb(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
nodes = j['nodes']
for name in ['Head', 'Ear.L.1', 'Ear.L.2', 'Ear.L.3', 'Ear.R.1', 'Ear.R.2', 'Ear.R.3']:
    for idx, node in enumerate(nodes):
        if node.get('name') == name:
            print(f"{name} (node {idx}): trans={node.get('translation')}, rot={node.get('rotation')}")
