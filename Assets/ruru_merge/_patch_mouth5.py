import io
p = r'C:\Users\kaede\3D Objects\ruru_merge\_mouth_rebuild_20261014.py'
s = io.open(p, encoding='utf-8').read()
old = """    def face_z(xy):
        d, q = kd.query(xy, k=16, distance_upper_bound=0.004)
        ok = np.isfinite(d)
        zz = np.where(ok, WP2[front[np.minimum(q, len(front) - 1)], 2], -9)
        return zz.max(1)                      # outermost layer within 4 mm
"""
new = """    def face_z(xy):
        d, q = kd.query(xy, k=16, distance_upper_bound=0.004)
        ok = np.isfinite(d)
        zz = np.where(ok, WP2[front[np.minimum(q, len(front) - 1)], 2], -np.inf)
        z = zz.max(1)                         # outermost layer within 4 mm
        miss = ~np.isfinite(z)
        if miss.any():                        # no face vertex within 4 mm: use the nearest one (never a sentinel)
            _, q1 = kd.query(xy[miss], k=1)
            z[miss] = WP2[front[q1], 2]
        return z
"""
assert s.count(old) == 1
s = s.replace(old, new)
# hard guard: the cavity must stay near the mouth
guard_anchor = "    V = np.r_[Vc, Vt]; Tr = np.r_[Tc, Tt + len(Vc)]\n"
assert s.count(guard_anchor) == 1
s = s.replace(guard_anchor, guard_anchor + "    assert np.all(np.abs(V - center) < 0.03), ('cavity vertex far from mouth', np.abs(V - center).max(0))\n")
io.open(p, 'w', encoding='utf-8').write(s)
print('patched')
