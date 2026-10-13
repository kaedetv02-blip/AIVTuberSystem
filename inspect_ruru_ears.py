from inspect_vrm import get_spring_bone

ruru_sb, ruru_nodes = get_spring_bone(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
for i, s in enumerate(ruru_sb.get('springs', [])):
    names = [ruru_nodes[j['node']]['name'] for j in s.get('joints', [])]
    sname = s.get('name', '')
    if any('ear' in x.lower() or 'mimi' in x.lower() for x in names + [sname]):
        print(f"Ruru Spring {i}: {sname}, joints={names}, cgs={s.get('colliderGroups')}")
        for ji, j in enumerate(s.get('joints', [])):
            print(f"  Joint {ji} ({names[ji]}): {j}")

for i, c in enumerate(ruru_sb.get('colliders', [])):
    node_name = ruru_nodes[c['node']]['name']
    if any(k in node_name.lower() for k in ['head', 'ear', 'mimi', 'neck', 'face']):
        print(f"Ruru Collider {i}: node={node_name}, shape={c.get('shape')}")

for i, cg in enumerate(ruru_sb.get('colliderGroups', [])):
    print(f"Ruru ColliderGroup {i}: {cg}")
