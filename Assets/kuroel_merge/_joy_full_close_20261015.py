# Kuroe: make the happy expression fully close the eyes at the operating weight.
# AIManager drives Happy at smileExpressionWeight (0.8), so Eye_Joy reached only 80%.
# Scale the Eye_Joy morph deltas (all Face primitives, incl. hang-lash prim) by 1/0.8 so that
# Happy=0.8 -> eyes fully closed. Mouth_Joy / Brows untouched.
import sys, numpy as np
sys.path.insert(0, r"C:\Users\kaede\3D Objects\ruru_merge")
import _knee_helper_patch as K

SRC = r"C:\Users\kaede\3D Objects\kuroel_merge\Kuroe_catgirl_lashes_20261014.vrm"
DST = r"C:\Users\kaede\3D Objects\kuroel_merge\Kuroe_catgirl_joyclose_20261015.vrm"
SCALE = 1.0 / 0.8

j, b = K.read_glb(SRC)
fi = [i for i, n in enumerate(j['nodes']) if n.get('name') == 'Face'][0]
mesh = j['meshes'][j['nodes'][fi]['mesh']]
names = mesh.get('extras', {}).get('targetNames') or mesh['primitives'][0]['extras']['targetNames']
ti = names.index('Eye_Joy')
done = set()
for pi, pr in enumerate(mesh['primitives']):
    if 'targets' not in pr: continue
    for attr, acc in pr['targets'][ti].items():
        if acc in done: continue
        # make sure accessor isn't shared with another morph target
        for pr2 in mesh['primitives']:
            for k, t in enumerate(pr2.get('targets', [])):
                if k != ti: assert acc not in t.values(), (pi, k, attr)
        done.add(acc)
        if attr not in ('POSITION', 'NORMAL'): continue
        d = K.acc_read(j, b, acc).astype(np.float64)
        before = np.linalg.norm(d, axis=1).max()
        d2 = (d * SCALE).astype(np.float32)
        K.acc_write(j, b, acc, d2)
        a = j['accessors'][acc]
        if 'min' in a or attr == 'POSITION':
            a['min'] = d2.min(0).tolist(); a['max'] = d2.max(0).tolist()
        print(f"prim {pi} {attr} acc {acc}: max {before*1000:.2f}mm -> {np.linalg.norm(d2,axis=1).max()*1000:.2f}mm")
K.write_glb(j, b, DST)
print("written", DST)
