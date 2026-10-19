import sys, numpy as np
sys.path.insert(0, r"C:\Users\kaede\3D Objects\ruru_merge")
import _knee_helper_patch as K
j, b = K.read_glb(sys.argv[1])
for i, n in enumerate(j['nodes']):
    if 'mesh' not in n or 'skin' not in n: continue
    sk = j['skins'][n['skin']]; joints = sk['joints']
    m = j['meshes'][n['mesh']]
    for pi, pr in enumerate(m['primitives']):
        at = pr['attributes']
        if 'WEIGHTS_0' not in at: continue
        W = K.acc_read(j, b, at['WEIGHTS_0']).astype(float)
        J = K.acc_read(j, b, at['JOINTS_0']).astype(int)
        acc = j['accessors'][at['WEIGHTS_0']]
        if acc.get('normalized') and acc['componentType'] != 5126:
            W = W / (255.0 if acc['componentType'] == 5121 else 65535.0)
        s = W.sum(1)
        bad = np.abs(s - 1) > 0.01
        oob = (J >= len(joints)).any(1)
        P = K.acc_read(j, b, at['POSITION'])
        mat = j['materials'][pr['material']]['name'] if 'material' in pr else '-'
        line = f"{n['name']} prim{pi} ({mat}) verts {len(W)} sum[min {s.min():.3f} max {s.max():.3f}] off>1%: {bad.sum()} joint-oob: {oob.sum()}"
        if bad.any():
            k = np.where(bad)[0][:5]
            line += " e.g. " + "; ".join(f"v{v} sum {s[v]:.3f} pos {np.round(P[v],3).tolist()} joints {[j['nodes'][joints[x]]['name'] for x in J[v][W[v] > 0]]}" for v in k)
        print(line)
