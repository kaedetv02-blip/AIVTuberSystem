from glb_utils import read_glb, write_glb
import json, copy

# ========================
# UNIFIED FIX SCRIPT
# ========================
# 1. Ruru: Fix hair/thigh deformation when dancing
#    - Increase stiffness and drag to prevent "gummy" behavior
#    - Remove per-joint gravity (gravityPower=0) so Unity VRM Runtime handles gravity
#    - Tighten hitRadius for colliders
# 2. Kuroe: Make hair sway more (lower stiffness, reduce drag)
# 3. Kuroe: Ear & Tail same as Ruru
# 4. Both: Remove all gravityDir/gravityPower from joints (Unity controls gravity)
# 5. Kuroe: Fix arm/shoulder Y position

print("Loading VRM files...")
ruru_path = r'C:\Users\kaede\3D Objects\ruru_merge\ruru_latest.vrm'
kuroe_path = r'C:\Users\kaede\3D Objects\catgirl_merge\catgirl_complete\catgirl.vrm'
ruru_unity_path = r'C:\Users\kaede\AIVTuberSystem\Assets\Ruru_latest.vrm'
kuroe_unity_path = r'C:\Users\kaede\AIVTuberSystem\Assets\Kuroe_catgirl.vrm'

ruru_j, ruru_b = read_glb(ruru_path)
kuroe_j, kuroe_b = read_glb(kuroe_path)

ruru_sb = ruru_j['extensions']['VRMC_springBone']
kuroe_sb = kuroe_j['extensions']['VRMC_springBone']
ruru_nodes = ruru_j['nodes']
kuroe_nodes = kuroe_j['nodes']

# ========================
# RURU FIXES
# ========================
print("\n[RURU] Fixing springs...")

for s in ruru_sb['springs']:
    name = s.get('name', '')
    joints = s.get('joints', [])
    num_j = len(joints)

    for ji, j in enumerate(joints):
        t = ji / max(1, num_j - 1)  # 0.0 root -> 1.0 tip

        # CRITICAL: Remove gravity from all joints (Unity VRM runtime handles gravity)
        j['gravityPower'] = 0.0
        j.pop('gravityDir', None)

        if 'TwinTail' in name:
            # TwinTail: was 0.40/0.35 -> increase stiffness dramatically to prevent gummy stretch
            # High stiffness + high drag = natural hair that doesn't go rubbery during fast dance
            j['stiffness'] = 1.8 - 0.8 * t    # 1.8 root -> 1.0 tip
            j['dragForce'] = 0.55 - 0.10 * t   # 0.55 root -> 0.45 tip
            j['hitRadius'] = 0.018

        elif 'SideHair' in name:
            # SideHair: similar issue
            j['stiffness'] = 1.6 - 0.7 * t
            j['dragForce'] = 0.50 - 0.10 * t
            j['hitRadius'] = 0.012

        elif 'FrontHair' in name:
            j['stiffness'] = 1.4 - 0.6 * t
            j['dragForce'] = 0.50 - 0.10 * t
            j['hitRadius'] = 0.010

        elif 'Ear' in name:
            j['stiffness'] = 1.35
            j['dragForce'] = 0.55
            j['hitRadius'] = 0.012

        elif 'Tail' in name and 'TwinTail' not in name:
            # Tail sway
            j['stiffness'] = 0.80 - 0.30 * t
            j['dragForce'] = 0.45 - 0.10 * t
            j['hitRadius'] = 0.022

        elif 'Skirt' in name:
            j['stiffness'] = 0.55 - 0.20 * t
            j['dragForce'] = 0.45 - 0.05 * t
            j['hitRadius'] = 0.030

        elif 'Chain' in name:
            j['stiffness'] = 0.60 - 0.20 * t
            j['dragForce'] = 0.50 - 0.10 * t
            j['hitRadius'] = 0.010

        else:
            # All other (ribbons, sleeves, frills, bows)
            j['stiffness'] = max(0.50 - 0.15 * t, 0.20)
            j['dragForce'] = max(0.45 - 0.10 * t, 0.30)

print("[RURU] Springs fixed.")

# Save Ruru
write_glb(ruru_path, ruru_j, ruru_b)
write_glb(ruru_unity_path, ruru_j, ruru_b)
print("[RURU] Saved.")

# ========================
# KUROE FIXES
# ========================
print("\n[KUROE] Fixing springs...")

# Ruru reference values for ear/tail
ruru_ear_stiff = 1.35
ruru_ear_drag = 0.55
ruru_tail_stiff_root = 0.80
ruru_tail_drag_root = 0.45

for i, s in enumerate(kuroe_sb['springs']):
    name = s.get('name', '')
    joints = s.get('joints', [])
    num_j = len(joints)

    for ji, j in enumerate(joints):
        t = ji / max(1, num_j - 1)

        # CRITICAL: Remove gravity from all joints
        j['gravityPower'] = 0.0
        j.pop('gravityDir', None)

        if name in ['earL', 'earR']:
            # Match Ruru ear feel
            j['stiffness'] = ruru_ear_stiff
            j['dragForce'] = ruru_ear_drag
            j['hitRadius'] = 0.012
            # Assign Head CG
            s['colliderGroups'] = [0]

        elif name == 'tail':
            # Match Ruru tail feel
            j['stiffness'] = ruru_tail_stiff_root - 0.30 * t
            j['dragForce'] = ruru_tail_drag_root - 0.10 * t
            j['hitRadius'] = 0.022
            s['colliderGroups'] = [1, 2]

        elif name.startswith('cL') or name.startswith('cR'):
            # Clip strands (long side/back hair) - make them MORE swingy
            j['stiffness'] = 0.28 - 0.12 * t   # was 0.50; lower = more swing
            j['dragForce'] = 0.32 - 0.08 * t
            j['hitRadius'] = 0.014
            s['colliderGroups'] = [0, 1]

        elif name.startswith('lk'):
            # Short lock strands (front & side) - natural swing
            j['stiffness'] = 0.35 - 0.15 * t
            j['dragForce'] = 0.35 - 0.08 * t
            j['hitRadius'] = 0.012
            s['colliderGroups'] = [0, 1, 3]

        elif name.startswith('st'):
            # Back & side long strands
            j['stiffness'] = 0.28 - 0.12 * t
            j['dragForce'] = 0.32 - 0.08 * t
            j['hitRadius'] = 0.014
            s['colliderGroups'] = [0, 1, 3]

        elif name == 'vialL':
            j['stiffness'] = 0.60
            j['dragForce'] = 0.50
            j['hitRadius'] = 0.008

        else:
            j['stiffness'] = max(0.40 - 0.15 * t, 0.15)
            j['dragForce'] = max(0.40 - 0.10 * t, 0.25)

print("[KUROE] Springs fixed.")

# KUROE ARM FIX
# shoulder.L y offset from upperChest is 0.0845 -> should be closer to Ruru's 0.1204
# This means Kuroe shoulder sits too LOW relative to upperChest
# Ruru: shoulder_y = 0.1204 (from upperChest node local)
# Kuroe: shoulder_y = 0.0845 -> raise by ~0.036m to match Ruru proportional shoulder height
print("\n[KUROE] Fixing shoulder (arm position)...")
# Raise shoulder.L and shoulder.R Y offset to match Ruru proportions
for idx, node in enumerate(kuroe_nodes):
    name = node.get('name', '')
    if name in ['shoulder.L', 'shoulder.R']:
        old_y = node['translation'][1]
        # Ruru: 0.1204; Kuroe: 0.0845 -> difference 0.0359 -> raise by 0.036
        node['translation'][1] = 0.1180  # matches Ruru-like proportion
        print(f"  {name}: y {old_y:.4f} -> {node['translation'][1]:.4f}")

print("[KUROE] Shoulder fixed.")

# Save Kuroe
write_glb(kuroe_path, kuroe_j, kuroe_b)
write_glb(kuroe_unity_path, kuroe_j, kuroe_b)
print("[KUROE] Saved.")

print("\nDONE! Summary:")
print("  Ruru: gravity removed, stiffness/drag increased for anti-deformation")
print("  Kuroe: gravity removed, hair sway increased, ears/tail matched Ruru, shoulder Y fixed")
