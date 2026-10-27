"""VRM(GLB) の Body メッシュで、体から浮いている小さなパーツを一番近い服の面までくっつける。
ウェイト（JOINTS_0/WEIGHTS_0）もくっつけ先の頂点と同じにする。
python3 fix_floating_parts.py <in.vrm> <out.vrm> x,y,z[,半径] ...   （座標は glTF 空間、メートル）"""
import sys, json, struct
import numpy as np
src, dst = sys.argv[1], sys.argv[2]
targets = []
for a in sys.argv[3:]:
    v = [float(t) for t in a.split(',')]
    targets.append((np.array(v[:3]), v[3] if len(v) > 3 else 0.03))
d = bytearray(open(src, 'rb').read())
jl = struct.unpack('<I', d[12:16])[0]
j = json.loads(d[20:20 + jl])
bin_off = 20 + jl + 8
mesh = next(m for m in j['meshes'] if m['name'] == 'Body')
prim = mesh['primitives'][0]
def view(acc_i):
    a = j['accessors'][acc_i]; bv = j['bufferViews'][a['bufferView']]
    comp = {5126: 4, 5123: 2, 5121: 1, 5125: 4}[a['componentType']]
    n = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[a['type']]
    esize = comp * n
    stride = bv.get('byteStride', esize)
    start = bin_off + bv.get('byteOffset', 0) + a.get('byteOffset', 0)
    return a, start, stride, esize
pa, ps, pst, pes = view(prim['attributes']['POSITION'])
N = pa['count']
pos = np.array([struct.unpack_from('<3f', d, ps + i * pst) for i in range(N)])
ia, is_, ist, ies = view(prim['indices'])
fmt = {4: 'I', 2: 'H', 1: 'B'}[ies]
idx = np.array(struct.unpack_from('<%d%s' % (ia['count'], fmt), d, is_)) if ist == ies else None
tri = idx.reshape(-1, 3)
# 同じ位置の頂点はつながっているとみなして島を作る（UV の切れ目対策）
key = {tuple(np.round(p, 5)): k for k, p in enumerate(pos)}
weld = np.array([key[tuple(np.round(p, 5))] for p in pos])
parent = list(range(N))
def find(x):
    while parent[x] != x:
        parent[x] = parent[parent[x]]; x = parent[x]
    return x
def union(a, b):
    a, b = find(a), find(b)
    if a != b: parent[a] = b
for a, b, c in weld[tri]:
    union(a, b); union(b, c)
for i in range(N): union(i, weld[i])
roots = np.array([find(i) for i in range(N)])
comps = {}
for i, r in enumerate(roots): comps.setdefault(r, []).append(i)
ja, js, jst, jes = view(prim['attributes']['JOINTS_0'])
wa, ws, wst, wes = view(prim['attributes']['WEIGHTS_0'])
moved_all = set()
for c, rad in targets:
    sel = [v for v in comps.values() if len(v) < 800 and np.linalg.norm(pos[v].mean(0) - c) < rad]
    if not sel:
        print('not found', c); continue
    mv = sorted(set(i for v in sel for i in v))
    ms = set(mv)
    cand = [i for i in range(N) if i not in ms and abs(pos[i, 1] - c[1]) < 0.08 and abs(pos[i, 2] - c[2]) < 0.08
            and abs(pos[i, 0]) < abs(c[0]) - 0.005]
    cp = pos[cand]
    best = None
    for i in mv:
        dd = np.linalg.norm(cp - pos[i], axis=1); k = int(dd.argmin())
        if best is None or dd[k] < best[2]: best = (i, cand[k], dd[k])
    i, tgt, dist = best
    shift = (pos[tgt] - pos[i]) * (1 - 0.003 / max(dist, 1e-6))
    pos[mv] += shift
    jb = bytes(d[js + tgt * jst: js + tgt * jst + jes]); wb = bytes(d[ws + tgt * wst: ws + tgt * wst + wes])
    for v in mv:
        struct.pack_into('<3f', d, ps + v * pst, *pos[v])
        d[js + v * jst: js + v * jst + jes] = jb
        d[ws + v * wst: ws + v * wst + wes] = wb
    moved_all |= ms
    print('moved %d verts by %.4f m (center %s)' % (len(mv), np.linalg.norm(shift), np.round(c, 3)))
pa['min'] = [float(x) for x in pos.min(0)]; pa['max'] = [float(x) for x in pos.max(0)]
js_new = json.dumps(j, ensure_ascii=False, separators=(',', ':')).encode('utf-8')
js_new += b' ' * ((4 - len(js_new) % 4) % 4)
out = bytearray(d[:12]) + struct.pack('<I', len(js_new)) + d[16:20] + js_new + d[20 + jl:]
struct.pack_into('<I', out, 8, len(out))
open(dst, 'wb').write(out)
print('written', dst, len(out))
