from inspect_vrm import get_spring_bone

kuroe_sb, kuroe_nodes = get_spring_bone(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')
print(f"Total Kuroe Springs: {len(kuroe_sb.get('springs', []))}")
for i, s in enumerate(kuroe_sb.get('springs', [])):
    names = [kuroe_nodes[j['node']]['name'] for j in s.get('joints', [])]
    print(f"Spring {i}: {s.get('name')}, joints={names}, cgs={s.get('colliderGroups')}")

print("\n--- Kuroe Collider Groups ---")
for i, cg in enumerate(kuroe_sb.get('colliderGroups', [])):
    print(f"CG {i}: {cg}")

print("\n--- Kuroe Bones under Head ---")
# find head node and its children
head_idx = None
for idx, node in enumerate(kuroe_nodes):
    if node.get('name') == 'head':
        head_idx = idx
        break
print(f"Head idx: {head_idx}")
if head_idx is not None:
    def print_tree(n_idx, depth=0):
        n = kuroe_nodes[n_idx]
        print("  " * depth + f"{n.get('name')} (node {n_idx})")
        for child in n.get('children', []):
            print_tree(child, depth + 1)
    print_tree(head_idx)
