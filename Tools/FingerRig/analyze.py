import sys, json, numpy as np
sys.path.insert(0, sys.path[0])
from glb import GLB
from detect import hand_points, detect
import matplotlib; matplotlib.use('Agg'); import matplotlib.pyplot as plt
src, tag, outdir = sys.argv[1:4]
g = GLB(src); j = g.j
hb = j['extensions']['VRMC_vrm']['humanoid']['humanBones']
skin = j['skins'][0]; ibm = g.read(skin['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1)
fig, axs = plt.subplots(2, 2, figsize=(16, 12))
result = {}
for col, (side, sgn) in enumerate((('left', 1), ('right', -1))):
    hn = hb[side + 'Hand']['node']
    head = np.linalg.inv(ibm[skin['joints'].index(hn)])[:3, 3]
    P = hand_points(g, hn)
    r = detect(P, head, sgn)
    result[side] = {'head': head.tolist(), **{k: {kk: (np.asarray(vv).tolist()) for kk, vv in v.items()} for k, v in r.items() if not k.startswith('_')}}
    print(side, 'cut', round(r['_cut'], 4), {k: (round(v['len'], 4), v['n']) for k, v in r.items() if not k.startswith('_')})
    for row, (a, b, lab) in enumerate(((0, 2, 'top: x / z(front)'), (0, 1, 'front: x / y(up)'))):
        ax = axs[row, col]
        ax.scatter(P[:, a], P[:, b], s=0.5, c='#999')
        for name, v in r.items():
            if name.startswith('_'): continue
            keys = ['cmc', 'mcp', 'ip', 'tip'] if name == 'thumb' else ['mcp', 'pip', 'dip', 'tip']
            ch = np.array([head] + [np.array(v[k]) for k in keys])
            ax.plot(ch[:, a], ch[:, b], '-o', ms=4, label=name)
        ax.axvline(r['_cut']*sgn, color='r', lw=0.5)
        ax.set_aspect('equal'); ax.set_title(f'{tag} {side} {lab}'); ax.legend(fontsize=7)
plt.tight_layout(); plt.savefig(f'{outdir}/detect_{tag}.png', dpi=80)
json.dump(result, open(f'{outdir}/joints_{tag}.json', 'w'), indent=1)
