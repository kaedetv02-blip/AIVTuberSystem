# Ruru mouth rebuild (2026-10-14)
# The mouth is a thin slit (hole) in the face primitive. Its rest shape was a frown (centre high, corners low),
# the Mouth_* morphs only dropped the lower lip 1-2 mm (an upside-down bowl shape), and nothing was behind the
# slit (the inside of the head showed through as stripes).
# 1) rest slit reshaped to a nearly straight line with corners slightly up
# 2) Mouth_A/I/U/E/O/Joy/Angry/Sad/Surprised re-authored: upper/lower lip edges go to target curves, the
#    surrounding skin follows by a harmonic (Laplace) blend inside a 20 mm radius
# 3) an oral cavity (dark red) and a tongue (pink) are added behind the slit (static, face material)
import sys, io, copy, numpy as np
sys.path.insert(0, r"C:\Users\kaede\3D Objects\ruru_merge")
import _knee_helper_patch as K
from PIL import Image
from scipy.spatial import cKDTree
from scipy.sparse import coo_matrix, csr_matrix
from scipy.sparse.linalg import spsolve

R = 0.020
mm = 0.001
# name: (upper lift U, lower drop L, width scale, corner lift C, lower exponent)
SHAPES = {
    "Mouth_A":         (1.2, 7.5, 0.95, 0.3, 0.8),
    "Mouth_I":         (0.8, 2.6, 1.10, 0.5, 1.0),
    "Mouth_U":         (1.6, 3.6, 0.62, 0.0, 0.7),
    "Mouth_E":         (1.0, 4.2, 1.06, 0.4, 0.9),
    "Mouth_O":         (2.0, 6.5, 0.74, 0.0, 0.7),
    "Mouth_Joy":       (0.6, 4.8, 1.12, 2.2, 1.2),
    "Mouth_Angry":     (0.0, 1.2, 0.88, -1.6, 1.0),
    "Mouth_Sad":       (0.9, 0.3, 0.92, -2.0, 1.0),
    "Mouth_Surprised": (2.4, 8.0, 0.70, 0.0, 0.7),
}

def add_acc(j, b, arr, comp, typ, target=None, minmax=False):
    arr = np.ascontiguousarray(arr)
    while len(b) % 4: b.append(0)
    off = len(b); b.extend(arr.tobytes())
    bv = {"buffer": 0, "byteOffset": off, "byteLength": arr.nbytes}
    if target: bv["target"] = target
    j['bufferViews'].append(bv)
    acc = {"bufferView": len(j['bufferViews']) - 1, "componentType": comp, "count": len(arr), "type": typ}
    if minmax:
        a2 = arr.reshape(len(arr), -1); acc["min"] = a2.min(0).tolist(); acc["max"] = a2.max(0).tolist()
    j['accessors'].append(acc)
    return len(j['accessors']) - 1

def find_slit(WP, Tw, c0):
    cen = WP[Tw].mean(1)
    sel = (np.linalg.norm(cen[:, :2] - c0[:2], axis=1) < 0.025) & (cen[:, 2] > 0.1)
    T = Tw[sel]
    E = np.sort(np.concatenate([T[:, [0, 1]], T[:, [1, 2]], T[:, [2, 0]]]), 1)
    u, cnt = np.unique(E, axis=0, return_counts=True)
    bnd = u[cnt == 1]
    adj = {}
    for a, b in bnd: adj.setdefault(a, []).append(b); adj.setdefault(b, []).append(a)
    seen = set(); best = None
    for s in list(adj):
        if s in seen: continue
        loop = [s]; seen.add(s); prev = None; cur = s
        while True:
            nxt = [n for n in adj[cur] if n != prev and n not in seen]
            if not nxt: break
            prev, cur = cur, nxt[0]; loop.append(cur); seen.add(cur)
        L = np.array(loop)
        bb = WP[L].max(0) - WP[L].min(0)
        if len(L) < 8 or bb[0] > 0.03 or bb[1] > 0.012: continue
        d = np.linalg.norm(WP[L, :2].mean(0) - c0[:2])
        if best is None or d < best[0]: best = (d, L)
    L = best[1]
    i0 = int(np.argmin(WP[L, 0])); i1 = int(np.argmax(WP[L, 0])); n = len(L)
    def path(a, b):
        out = [a]; k = a
        while k != b: k = (k + 1) % n; out.append(k)
        return L[out]
    p1, p2 = path(i0, i1), path(i1, i0)
    up, lo = (p1, p2) if WP[p1, 1].mean() > WP[p2, 1].mean() else (p2, p1)
    return up, lo, L[i0], L[i1]

def harmonic_field(WP, Tw, fixed_ids, fixed_disp, center):
    """displacement on welded verts within R of center; fixed verts get fixed_disp, ring at R gets 0."""
    dist = np.linalg.norm(WP - center, axis=1)
    region = np.where((dist < R) & (WP[:, 2] > 0.1))[0]
    rid = -np.ones(len(WP), int); rid[region] = np.arange(len(region))
    E = np.concatenate([Tw[:, [0, 1]], Tw[:, [1, 2]], Tw[:, [2, 0]]])
    E = E[(rid[E[:, 0]] >= 0) & (rid[E[:, 1]] >= 0)]
    a, b = rid[E[:, 0]], rid[E[:, 1]]
    n = len(region)
    A = coo_matrix((np.ones(2 * len(a)), (np.r_[a, b], np.r_[b, a])), shape=(n, n)).tocsr()
    A.data[:] = 1.0
    deg = np.asarray(A.sum(1)).ravel()
    Lap = csr_matrix((deg, (np.arange(n), np.arange(n))), shape=(n, n)) - A
    val = np.zeros((n, 3)); isfix = np.zeros(n, bool)
    ring = dist[region] > R * 0.92
    isfix[ring] = True
    fr = rid[fixed_ids]; isfix[fr] = True; val[fr] = fixed_disp
    free = np.where(~isfix)[0]; fx = np.where(isfix)[0]
    out = np.zeros((len(WP), 3))
    if len(free):
        Lff = Lap[free][:, free].tocsc(); Lfx = Lap[free][:, fx]
        for c in range(3):
            val[free, c] = spsolve(Lff, -Lfx @ val[fx, c])
    out[region] = val
    return out

def texel_uv(T, target, step=4):
    small = T[::step, ::step]
    H, W = small.shape[:2]
    pad = np.pad(small, ((1, 1), (1, 1), (0, 0)), mode='edge')
    var = np.zeros((H, W))
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            var += np.abs(pad[1 + dy:H + 1 + dy, 1 + dx:W + 1 + dx] - small).sum(2)
    score = np.linalg.norm(small - np.array(target), axis=2) + var * 0.5
    r, c = np.unravel_index(np.argmin(score), score.shape)
    return np.array([(c * step + step / 2) / T.shape[1], (r * step + step / 2) / T.shape[0]]), small[r, c]

def apply(src, dst):
    j, b = K.read_glb(src)
    fni = [i for i, n in enumerate(j['nodes']) if n.get('name') == 'Ruru_Complete_Latest'][0]
    mesh = j['meshes'][j['nodes'][fni]['mesh']]
    names = mesh.get('extras', {}).get('targetNames') or mesh['primitives'][0]['extras']['targetNames']
    pr = mesh['primitives'][0]; at = pr['attributes']
    P = K.acc_read(j, b, at['POSITION']).astype(np.float64)
    I = K.acc_read(j, b, pr['indices']).reshape(-1, 3).astype(np.int64)
    Jt = K.acc_read(j, b, at['JOINTS_0']); Wt = K.acc_read(j, b, at['WEIGHTS_0'])
    mat = j['materials'][pr['material']]
    ti = mat['pbrMetallicRoughness']['baseColorTexture']['index']; im = j['images'][j['textures'][ti]['source']]
    bv = j['bufferViews'][im['bufferView']]
    T = np.asarray(Image.open(io.BytesIO(bytes(b[bv.get('byteOffset', 0): bv.get('byteOffset', 0) + bv['byteLength']]))).convert('RGB')).astype(float)
    DA = K.acc_read(j, b, pr['targets'][names.index('Mouth_A')]['POSITION']).astype(np.float64)
    key = np.c_[np.round(P * 1e5), np.round(DA * 1e4)].astype(np.int64)   # keep upper/lower lip apart
    _, wid = np.unique(key, axis=0, return_inverse=True); wid = wid.reshape(-1)
    WP = np.zeros((wid.max() + 1, 3)); WP[wid] = P
    Tw = wid[I]
    c0 = np.array([0.0, 1.3085, 0.13])
    from _mouth_edges import lip_edges
    WDA = np.zeros_like(WP); WDA[wid] = DA
    lower_e, upper_e, w, mids = lip_edges(WP, WDA, c0)
    xm = c0[0]
    ymid = lambda x: np.interp(x, mids[:, 0], mids[:, 1])
    chain = np.r_[upper_e, lower_e]
    center = np.array([xm, mids[:, 1].mean(), WP[chain, 2].max()])
    log = {"half width mm": round(w * 1000, 2), "upper edge": len(upper_e), "lower edge": len(lower_e),
           "slit y mm centre/ends": (round((ymid(0) - c0[1]) * 1000, 2), round((ymid(-w) - c0[1]) * 1000, 2), round((ymid(w) - c0[1]) * 1000, 2))}
    # 1) rest reshape: slit midline -> y = yc + 0.5 mm * s^2 (gentle line, corners slightly up); both lips shift together
    yc = ymid(0) - 0.0003
    xs_ = WP[chain, 0] - xm; s_ = np.clip(xs_ / w, -1, 1)
    # edges snapped onto the line (removes the 0.26 mm grid staircase); lips 0.24 mm apart
    side = np.r_[np.ones(len(upper_e)), -np.ones(len(lower_e))]
    side[np.abs(s_) >= 0.9] = 0.0
    d_rest = np.zeros((len(chain), 3)); d_rest[:, 1] = (yc + 0.0005 * s_ ** 2 + side * 0.00012) - WP[chain, 1]
    F_rest = harmonic_field(WP, Tw, chain, d_rest, center)
    WP2 = WP + F_rest
    P2 = WP2[wid]
    log["rest move max mm"] = round(np.abs(d_rest[:, 1]).max() * 1000, 2)
    # 2) mouth morphs on the new rest
    nup = len(upper_e)
    new_targets = {}
    for nm, (U, Lw, sx, C, pw) in SHAPES.items():
        disp = np.zeros((len(chain), 3))
        for k, v in enumerate(chain):
            x = WP2[v, 0] - xm; ss = np.clip(x / w, -1, 1); body = max(1 - ss * ss, 0.0)
            if abs(ss) >= 0.9: dy = C * mm                          # corners: both lips together
            elif k < nup: dy = (U * body + C * ss * ss) * mm         # upper lip edge
            else: dy = (-Lw * body ** pw + C * ss * ss) * mm         # lower lip edge
            disp[k] = [(sx - 1) * x, dy, -0.2 * abs(dy)]
        F = harmonic_field(WP2, Tw, chain, disp, center)
        new_targets[nm] = F[wid]
        log[nm] = round(np.linalg.norm(F, axis=1).max() * 1000, 2)
    # write base + targets
    pr['attributes']['POSITION'] = add_acc(j, b, P2.astype(np.float32), 5126, "VEC3", 34962, True)
    for nm, D in new_targets.items():
        pr['targets'][names.index(nm)]['POSITION'] = add_acc(j, b, D.astype(np.float32), 5126, "VEC3", None, True)
    # 3) oral cavity + tongue (static)
    front = np.where(np.linalg.norm(WP2[:, :2] - center[:2], axis=1) < 0.03)[0]
    front = front[WP2[front, 2] > 0.1]
    kd = cKDTree(WP2[front, :2])
    def face_z(xy):
        d, q = kd.query(xy, k=16, distance_upper_bound=0.004)
        ok = np.isfinite(d)
        zz = np.where(ok, WP2[front[np.minimum(q, len(front) - 1)], 2], -np.inf)
        z = zz.max(1)                         # outermost layer within 4 mm
        miss = ~np.isfinite(z)
        if miss.any():                        # no face vertex within 4 mm: use the nearest one (never a sentinel)
            _, q1 = kd.query(xy[miss], k=1)
            z[miss] = WP2[front[q1], 2]
        return z
    cav_uv, cav_rgb = texel_uv(T, (92, 28, 44))
    ton_uv, ton_rgb = texel_uv(T, (236, 132, 152))
    def grid(x0, x1, y0, y1, nx, ny, depth_fn):
        gx = np.linspace(x0, x1, nx); gy = np.linspace(y0, y1, ny)
        X, Y = np.meshgrid(gx, gy)
        XY = np.stack([X.ravel(), Y.ravel()], 1)
        Z = face_z(XY) - depth_fn(XY)
        V = np.c_[XY, Z]
        tris = []
        for r in range(ny - 1):
            for c in range(nx - 1):
                a = r * nx + c; b_ = a + 1; cc = a + nx; d = cc + 1
                tris += [[a, cc, b_], [b_, cc, d]]
        return V, np.array(tris)
    def cav_depth(XY):
        rx = (XY[:, 0] - xm) / 0.014; ry = (XY[:, 1] - (yc - 0.002)) / 0.010
        return 0.0045 + 0.0030 * np.clip(1 - rx ** 2 - ry ** 2, 0, 1)
    Vc, Tc = grid(xm - 0.011, xm + 0.011, yc - 0.0105, yc + 0.004, 23, 15, cav_depth)
    def ton_depth(XY):
        return cav_depth(XY) - 0.0012
    # tongue: ellipse patch in the lower part
    Vt, Tt = grid(xm - 0.0075, xm + 0.0075, yc - 0.010, yc - 0.0035, 16, 8, ton_depth)
    tx = (Vt[:, 0] - xm) / 0.0075; ty = (Vt[:, 1] - (yc - 0.0068)) / 0.0033
    inside = tx ** 2 + ty ** 2 <= 1.05
    keep = inside[Tt].all(1); Tt = Tt[keep]
    V = np.r_[Vc, Vt]; Tr = np.r_[Tc, Tt + len(Vc)]
    assert np.all(np.abs(V - center) < 0.03), ('cavity vertex far from mouth', np.abs(V - center).max(0))
    UVn = np.r_[np.tile(cav_uv, (len(Vc), 1)), np.tile(ton_uv, (len(Vt), 1))]
    # face +z
    nz = np.cross(V[Tr[:, 1]] - V[Tr[:, 0]], V[Tr[:, 2]] - V[Tr[:, 0]])[:, 2]
    Tr[nz < 0] = Tr[nz < 0][:, [0, 2, 1]]
    _, nn = cKDTree(P2).query(V)
    newp = {"attributes": {}, "material": pr['material'], "mode": 4}
    newp['attributes']['POSITION'] = add_acc(j, b, V.astype(np.float32), 5126, "VEC3", 34962, True)
    newp['attributes']['NORMAL'] = add_acc(j, b, np.tile([[0, 0, 1]], (len(V), 1)).astype(np.float32), 5126, "VEC3", 34962)
    newp['attributes']['TEXCOORD_0'] = add_acc(j, b, UVn.astype(np.float32), 5126, "VEC2", 34962)
    jcomp = j['accessors'][at['JOINTS_0']]['componentType']; jdt = {5121: np.uint8, 5123: np.uint16}[jcomp]
    newp['attributes']['JOINTS_0'] = add_acc(j, b, Jt[nn].astype(jdt), jcomp, "VEC4", 34962)
    newp['attributes']['WEIGHTS_0'] = add_acc(j, b, Wt[nn].astype(np.float32), 5126, "VEC4", 34962)
    newp['indices'] = add_acc(j, b, Tr.astype(np.uint32).reshape(-1), 5125, "SCALAR", 34963)
    zero = add_acc(j, b, np.zeros((len(V), 3), np.float32), 5126, "VEC3", None, True)
    newp['targets'] = [{"POSITION": zero} for _ in names]
    if 'extras' in pr: newp['extras'] = copy.deepcopy(pr['extras'])
    mesh['primitives'].append(newp)
    j['buffers'][0]['byteLength'] = len(b)
    K.write_glb(j, b, dst)
    log["cavity rgb"] = cav_rgb.round().tolist(); log["tongue rgb"] = ton_rgb.round().tolist()
    return log

if __name__ == "__main__":
    print(apply(sys.argv[1], sys.argv[2]))
