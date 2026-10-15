from inspect_vrm import get_spring_bone
kuroe_sb, kuroe_nodes = get_spring_bone(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')
for i in [0, 1]:
    s = kuroe_sb['springs'][i]
    print(f"Spring {i}: {s.get('name')}, cgs={s.get('colliderGroups')}")
    for j in s.get('joints', []):
        print(f"  {kuroe_nodes[j['node']]['name']}: {j}")
