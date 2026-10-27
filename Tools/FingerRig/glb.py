"""最小限の GLB 読み書き（VRM 用）。"""
import json, struct
import numpy as np
CT = {5120: ('b', 1), 5121: ('B', 1), 5122: ('h', 2), 5123: ('H', 2), 5125: ('I', 4), 5126: ('f', 4)}
NC = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}
NP = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}

class GLB:
    def __init__(self, path):
        d = open(path, 'rb').read()
        jl = struct.unpack('<I', d[12:16])[0]
        self.j = json.loads(d[20:20 + jl])
        bl = struct.unpack('<I', d[20 + jl:24 + jl])[0]
        self.bin = bytearray(d[28 + jl:28 + jl + bl])
    def read(self, ai):
        a = self.j['accessors'][ai]; bv = self.j['bufferViews'][a['bufferView']]
        n = NC[a['type']]; dt = np.dtype(NP[a['componentType']]).newbyteorder('<')
        es = dt.itemsize * n; st = bv.get('byteStride', es)
        off = bv.get('byteOffset', 0) + a.get('byteOffset', 0)
        if st == es:
            arr = np.frombuffer(self.bin, dtype=dt, count=a['count'] * n, offset=off).reshape(a['count'], n)
        else:
            arr = np.stack([np.frombuffer(self.bin, dtype=dt, count=n, offset=off + i * st) for i in range(a['count'])])
        arr = arr.astype(np.float64 if a['componentType'] == 5126 else np.int64)
        if a.get('normalized'):
            arr = arr / float(np.iinfo(NP[a['componentType']]).max)
        return arr
    def add(self, arr, ctype, atype, target=None, minmax=False):
        dt = np.dtype(NP[ctype]).newbyteorder('<')
        raw = np.ascontiguousarray(arr, dtype=dt).tobytes()
        while len(self.bin) % 4: self.bin.append(0)
        bv = {'buffer': 0, 'byteOffset': len(self.bin), 'byteLength': len(raw)}
        if target: bv['target'] = target
        self.bin += raw
        self.j['bufferViews'].append(bv)
        acc = {'bufferView': len(self.j['bufferViews']) - 1, 'componentType': ctype, 'count': int(arr.shape[0]), 'type': atype}
        if minmax:
            acc['min'] = [float(x) for x in arr.min(0)]; acc['max'] = [float(x) for x in arr.max(0)]
        self.j['accessors'].append(acc)
        return len(self.j['accessors']) - 1
    def save(self, path):
        while len(self.bin) % 4: self.bin.append(0)
        self.j['buffers'][0]['byteLength'] = len(self.bin)
        js = json.dumps(self.j, ensure_ascii=False, separators=(',', ':')).encode('utf-8')
        js += b' ' * ((4 - len(js) % 4) % 4)
        out = b'glTF' + struct.pack('<II', 2, 12 + 8 + len(js) + 8 + len(self.bin))
        out += struct.pack('<I', len(js)) + b'JSON' + js + struct.pack('<I', len(self.bin)) + b'BIN\x00' + bytes(self.bin)
        open(path, 'wb').write(out)

def trs(n):
    if 'matrix' in n: return np.array(n['matrix']).reshape(4, 4).T
    t = n.get('translation', [0, 0, 0]); r = n.get('rotation', [0, 0, 0, 1]); s = n.get('scale', [1, 1, 1])
    x, y, z, w = r
    R = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                  [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                  [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
    M = np.eye(4); M[:3, :3] = R * np.array(s); M[:3, 3] = t
    return M
