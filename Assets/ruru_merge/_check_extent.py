import sys, numpy as np
sys.path.insert(0, r"C:\Users\kaede\3D Objects\ruru_merge")
import _knee_helper_patch as K
j, b = K.read_glb(sys.argv[1])
bad = 0
for i, n in enumerate(j['nodes']):
    if 'mesh' not in n: continue
    m = j['meshes'][n['mesh']]
    names = m.get('extras', {}).get('targetNames') or m['primitives'][0].get('extras', {}).get('targetNames') or []
    for pi, pr in enumerate(m['primitives']):
        P = K.acc_read(j, b, pr['attributes']['POSITION']).astype(float)
        lo, hi = P.min(0), P.max(0)
        out = (np.abs(P[:, 0]) > 1.0) | (P[:, 1] < -0.1) | (P[:, 1] > 2.0) | (np.abs(P[:, 2]) > 1.0)
        worst_t = 0.0
        for t in pr.get('targets', []):
            D = K.acc_read(j, b, t['POSITION']).astype(float)
            worst_t = max(worst_t, float(np.linalg.norm(D, axis=1).max()))
        flag = out.any() or worst_t > 0.05
        bad += int(flag)
        print(f"{'!!' if flag else 'ok'} {n['name']} prim{pi}: bbox {np.round(lo,3).tolist()} .. {np.round(hi,3).tolist()}  outside-body {int(out.sum())}  max morph {worst_t*1000:.1f} mm")
print('PROBLEMS', bad)
