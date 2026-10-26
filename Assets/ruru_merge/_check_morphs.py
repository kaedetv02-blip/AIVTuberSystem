import sys, numpy as np
sys.path.insert(0, r"C:\Users\kaede\3D Objects\ruru_merge")
import _knee_helper_patch as K
j, b = K.read_glb(sys.argv[1])
for i, n in enumerate(j['nodes']):
    if 'mesh' not in n: continue
    m = j['meshes'][n['mesh']]
    names = m.get('extras', {}).get('targetNames') or m['primitives'][0].get('extras', {}).get('targetNames') or []
    for pi, pr in enumerate(m['primitives']):
        P = K.acc_read(j, b, pr['attributes']['POSITION']).astype(float)
        for ti, t in enumerate(pr.get('targets', [])):
            D = K.acc_read(j, b, t['POSITION']).astype(float)
            mv = np.linalg.norm(D, axis=1)
            if mv.max() > 0.03:
                k = int(np.argmax(mv))
                print(f"{n['name']} prim{pi} target {ti} {names[ti] if ti < len(names) else '?'}: max {mv.max()*1000:.1f} mm, n>30mm {int((mv > 0.03).sum())}, at {np.round(P[k],3).tolist()} delta {np.round(D[k]*1000,1).tolist()}")
