import math

def quat_to_forward(x, y, z, w):
    # Unity forward is (0, 0, 1) rotated by quaternion
    # forward = q * (0,0,1) * q^-1
    fx = 2 * (x*z + w*y)
    fy = 2 * (y*z - w*x)
    fz = 1 - 2 * (x*x + y*y)
    return (fx, fy, fz)

lights = {
    'Cyan Rim': {'pos': (4.2, 2.9, 1.1), 'rot': (0.23109792, -0.62207067, 0.19938348, 0.7210188)},
    'Key Softbox': {'pos': (1.5, 3.8, 3.4), 'rot': (0, 0.8816746, -0.47185794, 0)},
    'Pink Fill': {'pos': (-1.4, 2.6, 2.1), 'rot': (0.1587631, 0.75052536, -0.19497304, 0.6111395)},
}

chars = {
    'Ruru': (1.75, 1.0, 0.0),
    'Kuroe': (1.15, 1.0, 0.0),
}

for name, l in lights.items():
    fwd = quat_to_forward(*l['rot'])
    print(f"=== {name} ===")
    print(f"  Pos: {l['pos']}")
    print(f"  Forward: ({fwd[0]:.3f}, {fwd[1]:.3f}, {fwd[2]:.3f})")
    for cname, cpos in chars.items():
        # vector from light to char
        to_char = (cpos[0]-l['pos'][0], cpos[1]-l['pos'][1], cpos[2]-l['pos'][2])
        dist = math.sqrt(sum(v**2 for v in to_char))
        dir_char = tuple(v/dist for v in to_char)
        # dot product with light forward
        dot = sum(a*b for a, b in zip(fwd, dir_char))
        angle_deg = math.acos(max(-1.0, min(1.0, dot))) * 180 / math.pi
        print(f"  To {cname}: dist={dist:.2f}m, angle_from_center={angle_deg:.1f} deg")
