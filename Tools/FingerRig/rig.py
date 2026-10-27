"""VRM に指ボーンを追加し、手のウェイトを指に振り分けて、ヒューマノイドに登録する。
python3 rig.py <in.vrm> <out.vrm> <tag>"""
import sys, json, numpy as np
sys.path.insert(0, sys.path[0])
from glb import GLB
from detect import hand_points, detect
src, dst, tag = sys.argv[1:4]
g = GLB(src); j = g.j
hb = j['extensions']['VRMC_vrm']['humanoid']['humanBones']
skin = j['skins'][0]
ibm = g.read(skin['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1)  # 列優先 → 行列
bind = {n: np.linalg.inv(ibm[k]) for k, n in enumerate(skin['joints'])}
CHAINS = {'thumb': (['cmc', 'mcp', 'ip', 'tip'], ['Metacarpal', 'Proximal', 'Distal']),
          'index': (['mcp', 'pip', 'dip', 'tip'], ['Proximal', 'Intermediate', 'Distal']),
          'middle': (['mcp', 'pip', 'dip', 'tip'], ['Proximal', 'Intermediate', 'Distal']),
          'ring': (['mcp', 'pip', 'dip', 'tip'], ['Proximal', 'Intermediate', 'Distal']),
          'little': (['mcp', 'pip', 'dip', 'tip'], ['Proximal', 'Intermediate', 'Distal'])}
new_joints = []   # (node index)
hand_info = {}
report = {}
for side, sgn, sfx in (('left', 1, 'L'), ('right', -1, 'R')):
    hn = hb[side + 'Hand']['node']
    B = bind[hn]; head = B[:3, 3]; R = B[:3, :3]
    P = hand_points(g, hn)
    det = detect(P, head, sgn)
    H = (P[:, 0] * sgn).max() - head[0] * sgn
    chains = {}
    for fname, (keys, segs) in CHAINS.items():
        pts = [np.asarray(det[fname][k]) for k in keys]
        parent = hn; parent_bind = B; bones = []
        for si, seg in enumerate(segs):
            Bn = np.eye(4); Bn[:3, :3] = R; Bn[:3, 3] = pts[si]
            local = np.linalg.inv(parent_bind) @ Bn
            name = f'{fname.capitalize()}_{seg}.{sfx}'
            node = {'name': name, 'translation': [float(x) for x in local[:3, 3]]}
            q = local[:3, :3]
            # 回転はほぼ単位（親と同じ向き）。念のため四元数に
            w = np.sqrt(max(0, 1 + q[0, 0] + q[1, 1] + q[2, 2])) / 2
            if w > 1e-6:
                node['rotation'] = [float((q[2, 1] - q[1, 2]) / (4 * w)), float((q[0, 2] - q[2, 0]) / (4 * w)), float((q[1, 0] - q[0, 1]) / (4 * w)), float(w)]
            j['nodes'].append(node); ni = len(j['nodes']) - 1
            j['nodes'][parent].setdefault('children', []).append(ni)
            skin['joints'].append(ni); bind[ni] = Bn
            hb[side + fname.capitalize() + seg] = {'node': ni}
            bones.append(ni); parent = ni; parent_bind = Bn
        chains[fname] = (np.array(pts), bones)
    hand_info[hn] = (chains, H, head, sgn)
    print(side, 'hand length H', round(float(H), 4))
    report[side] = {f: [round(float(v), 4) for v in np.linalg.norm(np.diff(chains[f][0], axis=0), axis=1)] for f in chains}

def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)

def chain_param(pts, v):
    """折れ線 pts への最近点：(距離, 弧長 s, 区間 k)。s は始点の手前なら負。"""
    best = None; acc = 0
    for k in range(len(pts) - 1):
        a, b = pts[k], pts[k + 1]; d = b - a; L = np.linalg.norm(d); u = d / L
        t = (v - a) @ u
        tc = np.clip(t, 0, L) if 0 < k < len(pts) - 2 else (min(t, L) if k == 0 else max(t, 0))
        if k == 0 and len(pts) == 2: tc = t
        dist = np.linalg.norm(v - (a + u * np.clip(t, 0, L)))
        s = acc + tc
        if best is None or dist < best[0]: best = (dist, s, k)
        acc += L
    return best

joint_index = {n: k for k, n in enumerate(skin['joints'])}

# ---- 後処理：指先の取り違えを直し、メッシュのつながりに沿ってなめらかにする
fam_of = {}   # joint index -> (finger, seg)
for hn, (chains, H, head, sgn) in hand_info.items():
    for fname, (pts, bones) in chains.items():
        for q, b in enumerate(bones): fam_of[joint_index[b]] = (hn, fname, q)
hand_joints = {joint_index[hn] for hn in hand_info}

def cleanup(Pp, J, W, idx):
    nV = len(Pp)
    fingerj = np.array(sorted(fam_of)); allj = np.array(sorted(set(fam_of) | hand_joints))
    touched = np.where((np.isin(J, allj) & (W > 0)).any(1))[0]
    if len(touched) == 0: return J, W
    # 位置で溶接した隣接
    key = np.round(Pp / 1e-5).astype(np.int64)
    _, weld = np.unique(key, axis=0, return_inverse=True); weld = weld.reshape(-1)
    tri = idx.reshape(-1, 3)
    tw = weld[tri]
    tset = set(touched.tolist())
    rows_w = {}
    for r in touched: rows_w.setdefault(weld[r], []).append(r)
    nbr = {}
    for a, b, c in tw:
        for x, y in ((a, b), (b, c), (c, a)):
            if x in rows_w or y in rows_w:
                nbr.setdefault(x, set()).add(y); nbr.setdefault(y, set()).add(x)
    # 疎な重み -> dict（溶接頂点単位）
    def vec(r):
        d = {}
        for jj, ww in zip(J[r], W[r]):
            if ww > 0: d[int(jj)] = d.get(int(jj), 0) + float(ww)
        return d
    wv = {}
    for wi in rows_w: wv[wi] = vec(rows_w[wi][0])
    # 1) 中節・末節が主の頂点の連結成分ごとに、多数決で指を決めて統一
    tipset = {wi for wi, d in wv.items() if sum(w for j, w in d.items() if j in fam_of and fam_of[j][2] >= 1) > 0.5}
    seen = set(); fixed = 0
    for s0 in tipset:
        if s0 in seen: continue
        comp = []; st = [s0]; seen.add(s0)
        while st:
            x = st.pop(); comp.append(x)
            for y in nbr.get(x, ()):
                if y in tipset and y not in seen: seen.add(y); st.append(y)
        vote = {}
        for x in comp:
            for j, w in wv[x].items():
                if j in fam_of: k = fam_of[j][:2]; vote[k] = vote.get(k, 0) + w
        best = max(vote, key=vote.get)
        target = {fam_of[j][2]: j for j in fam_of if fam_of[j][:2] == best}
        for x in comp:
            d = wv[x]; nd = {}
            for j, w in d.items():
                if j in fam_of and fam_of[j][:2] != best:
                    j2 = target[fam_of[j][2]]; fixed += 1
                else: j2 = j
                nd[j2] = nd.get(j2, 0) + w
            wv[x] = nd
    # 2) 手の部分だけラプラシアン平滑（2 回）
    for _ in range(2):
        new = {}
        for x, d in wv.items():
            ns = [y for y in nbr.get(x, ()) if y in wv]
            if not ns: new[x] = d; continue
            acc = {}
            for y in ns:
                for j, w in wv[y].items(): acc[j] = acc.get(j, 0) + w / len(ns)
            nd = {}
            for j in set(d) | set(acc): nd[j] = 0.5 * d.get(j, 0) + 0.5 * acc.get(j, 0)
            new[x] = nd
        # 手に関係ない骨の割合は元のまま保つ（腕との境目を崩さない）
        for x in new:
            orig = wv[x]
            other_o = sum(w for j, w in orig.items() if j not in fam_of and j not in hand_joints)
            nd = new[x]
            hand_n = {j: w for j, w in nd.items() if j in fam_of or j in hand_joints}
            hs = sum(hand_n.values()); ho = 1 - other_o
            out = {j: w for j, w in orig.items() if j not in fam_of and j not in hand_joints}
            if hs > 0:
                for j, w in hand_n.items(): out[j] = w * ho / hs
            new[x] = out
        wv = new
    J = J.copy(); W = W.copy()
    for wi, rows in rows_w.items():
        items = sorted([(w, j) for j, w in wv[wi].items() if w > 1e-4], reverse=True)[:4]
        tot = sum(w for w, _ in items)
        for r in rows:
            J[r] = 0; W[r] = 0
            for c, (w, j) in enumerate(items): J[r, c] = j; W[r, c] = w / tot
    print('cleanup: weld verts', len(rows_w), 'tip relabeled entries', fixed)
    return J, W


done = {}
changed = 0
for n in j['nodes']:
    if 'mesh' not in n or n.get('skin') is None: continue
    for p in j['meshes'][n['mesh']]['primitives']:
        a = p['attributes']
        if 'JOINTS_0' not in a: continue
        key = (a['JOINTS_0'], a['WEIGHTS_0'])
        if key in done:
            a['JOINTS_0'], a['WEIGHTS_0'] = done[key]; continue
        Pp = g.read(a['POSITION']); J = g.read(a['JOINTS_0']).copy(); W = g.read(a['WEIGHTS_0']).copy()
        mod = False
        for hn, (chains, H, head, sgn) in hand_info.items():
            hj = joint_index[hn]
            rows = np.where(((J == hj) & (W > 0)).any(1))[0]
            for r in rows:
                v = Pp[r]
                wh = W[r][J[r] == hj].sum()
                # 指ごとの影響（近い指ほど強く、境目はなめらかに混ぜる）
                per = []
                for fname, (pts, bones) in chains.items():
                    dist, s, k = chain_param(pts, v)
                    seglen = np.linalg.norm(np.diff(pts, axis=0), axis=1)
                    if fname == 'thumb':
                        a0 = smooth(-0.1 * seglen[0], 0.45 * seglen[0], s); rc = 0.17 * H
                    else:
                        a0 = smooth(-0.3 * seglen[0], 0.25 * seglen[0], s); rc = 0.11 * H
                    gfall = 1 - smooth(rc, 1.7 * rc, dist)
                    per.append((dist, fname, s, seglen, a0 * gfall))
                dmin = min(p[0] for p in per)
                sig = 0.035 * H
                prox_w = np.array([np.exp(-((p[0] - dmin) / sig) ** 2) for p in per]); prox_w /= prox_w.sum()
                # 指の股より先は、一番近い指だけに付ける（隣の指に引っ張られないように）
                kbest = int(np.argmin([p[0] for p in per]))
                sb, lb = per[kbest][2], per[kbest][3][0]
                hard = smooth(0.15 * lb, 0.45 * lb, sb)
                onehot = np.zeros(len(per)); onehot[kbest] = 1
                prox_w = prox_w * (1 - hard) + onehot * hard
                inf = {}
                for jj, ww in zip(J[r], W[r]):
                    if ww > 0: inf[int(jj)] = inf.get(int(jj), 0) + float(ww)
                total = 0
                for (dist, fname, s, seglen, share), pw in zip(per, prox_w):
                    sh = share * pw
                    if sh < 1e-4: continue
                    bones = chains[fname][1]
                    cum = np.concatenate([[0], np.cumsum(seglen)])
                    segw = np.zeros(3)
                    for q in range(3):
                        lo = 1.0 if q == 0 else smooth(cum[q] - 0.18 * seglen[q - 1], cum[q] + 0.18 * seglen[q], s)
                        hi = 1.0 if q == 2 else 1 - smooth(cum[q + 1] - 0.18 * seglen[q], cum[q + 1] + 0.18 * seglen[q + 1], s)
                        segw[q] = lo * hi
                    segw /= segw.sum()
                    for q in range(3):
                        if segw[q] > 1e-4:
                            bj = joint_index[bones[q]]; inf[bj] = inf.get(bj, 0) + wh * sh * segw[q]
                    total += sh
                if total < 1e-3: continue
                inf[hj] = inf.get(hj, 0) - wh * total
                items = sorted([(w, jx) for jx, w in inf.items() if w > 1e-5], reverse=True)[:4]
                tot = sum(w for w, _ in items)
                J[r] = 0; W[r] = 0
                for c, (w, jx) in enumerate(items): J[r, c] = jx; W[r, c] = w / tot
                mod = True; changed += 1
        if mod:
            J, W = cleanup(Pp, J, W, g.read(p['indices']).reshape(-1) if 'indices' in p else np.arange(len(Pp)))
            ja = g.add(J.astype(np.uint16), 5123, 'VEC4', target=34962)
            wa = g.add(W.astype(np.float32), 5126, 'VEC4', target=34962)
            done[key] = (ja, wa); a['JOINTS_0'], a['WEIGHTS_0'] = ja, wa
# 逆バインド行列を作り直す
M = np.stack([np.linalg.inv(bind[n]).T.reshape(16) for n in skin['joints']])  # 列優先
skin['inverseBindMatrices'] = g.add(M.astype(np.float32), 5126, 'MAT4')
g.save(dst)
print('verts changed', changed, 'joints', len(skin['joints']))
print(json.dumps(report))
