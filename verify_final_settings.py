from glb_utils import read_glb

# 1. Verify Ruru
ruru_j, _ = read_glb(r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm')
unity_ruru_j, _ = read_glb(r'C:\Users\kaede\AIVTuberSystem\Assets\Ruru_latest.vrm')

print("=== Verify Ruru ===")
print("Extensions used:", ruru_j.get('extensionsUsed'))
skin_mat = [m for m in ruru_j['materials'] if '3f349993' in m.get('name', '')][0]
print("Body skin MToon present:", 'VRMC_materials_mtoon' in skin_mat.get('extensions', {}))
if 'VRMC_materials_mtoon' in skin_mat.get('extensions', {}):
    mtoon = skin_mat['extensions']['VRMC_materials_mtoon']
    print(f"  shadingShiftFactor={mtoon.get('shadingShiftFactor')}, shadeColorFactor={mtoon.get('shadeColorFactor')}")

ruru_sb = ruru_j['extensions']['VRMC_springBone']
for s in ruru_sb['springs']:
    if s.get('name') in ['Ear.L', 'Ear.R']:
        j0 = s['joints'][0]
        print(f"Ruru {s['name']}: cgs={s.get('colliderGroups')}, stiffness={j0.get('stiffness')}, gravity={j0.get('gravityPower')}, drag={j0.get('dragForce')}, hitRadius={j0.get('hitRadius')}")

# 2. Verify Kuroe
kuroe_j, _ = read_glb(r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm')
unity_kuroe_j, _ = read_glb(r'C:\Users\kaede\AIVTuberSystem\Assets\Kuroe_catgirl.vrm')

print("\n=== Verify Kuroe ===")
kuroe_sb = kuroe_j['extensions']['VRMC_springBone']
print("Kuroe Head Colliders count:", len(kuroe_sb['colliderGroups'][0]['colliders']))
for s_idx in [16, 25, 40, 60]:
    s = kuroe_sb['springs'][s_idx]
    j0 = s['joints'][0]
    j_end = s['joints'][-1]
    print(f"Kuroe Spring {s_idx} ({s['name']}): cgs={s.get('colliderGroups')}")
    print(f"  Root: stiffness={j0.get('stiffness'):.2f}, drag={j0.get('dragForce'):.2f}, grav={j0.get('gravityPower'):.2f}, hitRadius={j0.get('hitRadius'):.3f}")
    print(f"  Tip:  stiffness={j_end.get('stiffness'):.2f}, drag={j_end.get('dragForce'):.2f}, grav={j_end.get('gravityPower'):.2f}, hitRadius={j_end.get('hitRadius'):.3f}")
