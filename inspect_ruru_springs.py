from inspect_vrm import get_spring_bone

ruru_sb, ruru_nodes = get_spring_bone(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
print(f"Total Ruru Springs: {len(ruru_sb.get('springs', []))}")
for i, s in enumerate(ruru_sb.get('springs', [])):
    names = [ruru_nodes[j['node']]['name'] for j in s.get('joints', [])]
    j0 = s.get('joints', [])[0] if s.get('joints') else {}
    print(f"Ruru Spring {i}: {s.get('name')}, joints={names}, stiffness={j0.get('stiffness')}, drag={j0.get('dragForce')}, gravity={j0.get('gravityPower')}, hitRadius={j0.get('hitRadius')}, cgs={s.get('colliderGroups')}")
