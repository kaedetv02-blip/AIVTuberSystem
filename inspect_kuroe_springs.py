from inspect_vrm import get_spring_bone
kuroe_sb, kuroe_nodes = get_spring_bone(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')
for i in range(min(30, len(kuroe_sb.get('springs', [])))):
    s = kuroe_sb['springs'][i]
    names = [kuroe_nodes[j['node']]['name'] for j in s.get('joints', [])]
    print(f"Spring {i}: {s.get('name')}, joints={names}")
