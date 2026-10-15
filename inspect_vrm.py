import struct, json

def get_spring_bone(path):
    with open(path, 'rb') as f:
        magic = f.read(4)
        version, length = struct.unpack('<II', f.read(8))
        chunk_len, chunk_type = struct.unpack('<II', f.read(8))
        gltf = json.loads(f.read(chunk_len).decode('utf-8'))
        sb = gltf.get('extensions', {}).get('VRMC_springBone', {})
        nodes = gltf.get('nodes', [])
        return sb, nodes

ruru_sb, ruru_nodes = get_spring_bone(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
kuroe_sb, kuroe_nodes = get_spring_bone(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')

print('=== Ruru Springs mentioning Ear or similar ===')
for i, s in enumerate(ruru_sb.get('springs', [])):
    names = [ruru_nodes[j['node']]['name'] for j in s.get('joints', [])]
    sname = s.get('name', '')
    if any('ear' in x.lower() or 'mimi' in x.lower() for x in names + [sname]):
        print(f"Spring {i}: {sname}, joints={names}, cgs={s.get('colliderGroups')}")
        for ji, j in enumerate(s.get('joints', [])):
            print(f"  Joint {ji} ({names[ji]}): {j}")

print('\n=== Ruru Colliders around Head / Ear ===')
for i, c in enumerate(ruru_sb.get('colliders', [])):
    node_name = ruru_nodes[c['node']]['name']
    if any(k in node_name.lower() for k in ['head', 'ear', 'mimi', 'neck', 'face']):
        print(f"Collider {i}: node={node_name}, shape={c.get('shape')}")

print('\n=== Kuroe Springs (all) ===')
for i, s in enumerate(kuroe_sb.get('springs', [])):
    names = [kuroe_nodes[j['node']]['name'] for j in s.get('joints', [])]
    sname = s.get('name', '')
    print(f"Kuroe Spring {i}: {sname}, joints={names}, cgs={s.get('colliderGroups')}")
    for ji, j in enumerate(s.get('joints', [])):
        print(f"  Joint {ji} ({names[ji]}): {j}")

print('\n=== Kuroe Colliders ===')
for i, c in enumerate(kuroe_sb.get('colliders', [])):
    node_name = kuroe_nodes[c['node']]['name']
    print(f"Kuroe Collider {i}: node={node_name}, shape={c.get('shape')}")
