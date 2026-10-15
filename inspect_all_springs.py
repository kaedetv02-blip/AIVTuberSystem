from glb_utils import read_glb, write_glb
import json

ruru_j, ruru_b = read_glb(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
kuroe_j, kuroe_b = read_glb(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')

ruru_sb = ruru_j['extensions']['VRMC_springBone']
kuroe_sb = kuroe_j['extensions']['VRMC_springBone']

ruru_nodes = ruru_j['nodes']
kuroe_nodes = kuroe_j['nodes']

print("=== Ruru All Springs ===")
for i, s in enumerate(ruru_sb['springs']):
    joints = s.get('joints', [])
    j0 = joints[0] if joints else {}
    names = [ruru_nodes[jj['node']]['name'] for jj in joints]
    print(f"Spring {i:2d} ({s.get('name')}): cgs={s.get('colliderGroups')}, joints={len(joints)}, stiff={j0.get('stiffness'):.2f}, drag={j0.get('dragForce'):.2f}, grav={j0.get('gravityPower'):.3f}, first={names[0] if names else 'N/A'}")

print("\n=== Kuroe All Springs ===")
for i, s in enumerate(kuroe_sb['springs'][:20]):
    joints = s.get('joints', [])
    j0 = joints[0] if joints else {}
    names = [kuroe_nodes[jj['node']]['name'] for jj in joints]
    print(f"Spring {i:2d} ({s.get('name')}): cgs={s.get('colliderGroups')}, joints={len(joints)}, stiff={j0.get('stiffness'):.2f}, drag={j0.get('dragForce'):.2f}, grav={j0.get('gravityPower'):.3f}, first={names[0] if names else 'N/A'}")
