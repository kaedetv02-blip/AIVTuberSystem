"""手の点群から指の関節位置を推定する（glTF 座標：Y 上、+Z 前、左手は +X）。"""
import numpy as np

def hand_points(g, hand_joint_node, thr=0.3):
    j = g.j; pts = []
    skin = j['skins'][0]; jl = skin['joints']
    hj = jl.index(hand_joint_node)
    for n in j['nodes']:
        if 'mesh' not in n or n.get('skin') is None: continue
        for p in j['meshes'][n['mesh']]['primitives']:
            a = p['attributes']
            if 'JOINTS_0' not in a: continue
            P = g.read(a['POSITION']); J = g.read(a['JOINTS_0']); W = g.read(a['WEIGHTS_0'])
            w = (W * (J == hj)).sum(1)
            pts.append(P[w > thr])
    return np.concatenate(pts)

def split_gaps(vals, k):
    """1 次元の値を、大きい隙間 k-1 個で k 群に分ける。"""
    o = np.argsort(vals); v = vals[o]
    gaps = np.diff(v); cut = np.sort(np.argsort(gaps)[-(k - 1):])
    groups = np.split(o, cut + 1)
    return groups, np.sort(gaps)[-(k - 1):]

def fit_line(Q, ref_dir):
    c = Q.mean(0); u, s, vt = np.linalg.svd(Q - c); d = vt[0]
    if d @ ref_dir < 0: d = -d
    t = (Q - c) @ d
    return c, d, t

FRAC_MCP = {'index': 0.555, 'middle': 0.57, 'ring': 0.55, 'little': 0.52}

def kmeans(X, k, it=60):
    o = np.argsort(X[:, 0]); C = np.array([X[o[int((i + 0.5) * len(X) / k)]] for i in range(k)])
    for _ in range(it):
        L = np.argmin(((X[:, None] - C[None]) ** 2).sum(2), 1)
        C = np.array([X[L == i].mean(0) if (L == i).any() else C[i] for i in range(k)])
    return L, C

def detect(P, head, side):
    X = np.array([side, 0, 0.]); Z = np.array([0, 0, 1.]); Y = np.array([0, 1., 0])
    px = P @ X; hx = head @ X
    m = px > hx + 0.015
    tip_t = P[m][np.argmax(P[m] @ Z)]
    tip_x = px.max(); H = tip_x - hx
    cut = (tip_t @ X) + 0.012
    F = P[px > cut]
    L, C = kmeans(np.stack([F @ Z, F @ Y], 1), 4)
    order = np.argsort(-C[:, 0])  # 前(+Z)から 人差し指→小指
    out = {'_cut': cut}
    names = ['index', 'middle', 'ring', 'little']
    zmax_index = None
    for name, ci in zip(names, order):
        Q = F[L == ci]
        if name == 'index': zmax_index = (Q @ Z).max()
        c, d, t = fit_line(Q, X)
        tip = c + d * t.max()
        mcp_x = hx + FRAC_MCP[name] * H
        s_mcp = (mcp_x - c @ X) / (d @ X)
        mcp = c + d * s_mcp
        Lf = t.max() - s_mcp
        pip = mcp + d * 0.45 * Lf; dip = mcp + d * 0.74 * Lf
        out[name] = {'mcp': mcp, 'pip': pip, 'dip': dip, 'tip': tip, 'len': Lf, 'n': len(Q)}
    dist, prox, meta = 0.16 * H, 0.19 * H, 0.24 * H
    T = P[(np.linalg.norm(P - tip_t, axis=1) < 0.75 * (dist + prox)) & (P @ Z > zmax_index + 0.002)]
    c, d, t = fit_line(T, tip_t - head)
    tip = c + d * t.max()
    ip = tip - d * dist; mcp = ip - d * prox
    v = mcp - head
    cmc = head + X * 0.1 * H + Z * (v @ Z) * 0.5 + Y * (v @ Y) * 0.5
    out['thumb'] = {'cmc': cmc, 'mcp': mcp, 'ip': ip, 'tip': tip, 'len': dist + prox, 'n': len(T)}
    return out
