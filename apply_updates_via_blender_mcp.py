import socket
import json
import os
import sys

def execute_in_blender(code_str):
    s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    s.connect(('localhost', 9876))
    req = {
        'type': 'execute',
        'code': code_str,
        'strict_json': False
    }
    s.sendall(json.dumps(req).encode('utf-8') + b'\0')
    data = b''
    while not data.endswith(b'\0'):
        chunk = s.recv(4096)
        if not chunk:
            break
        data += chunk
    s.close()
    res = json.loads(data[:-1].decode('utf-8'))
    return res

blender_script = '''
import bpy
import json
import struct
import os

def read_glb(filepath):
    with open(filepath, "rb") as f:
        magic, version, length = struct.unpack("<4sII", f.read(12))
        assert magic == b"glTF"
        chunks = []
        while f.tell() < length:
            chunk_header = f.read(8)
            if not chunk_header or len(chunk_header) < 8:
                break
            chunk_len, chunk_type = struct.unpack("<II", chunk_header)
            chunk_data = f.read(chunk_len)
            chunks.append((chunk_type, chunk_data))
    json_chunk = None
    bin_chunk = None
    for c_type, c_data in chunks:
        if c_type == 0x4E4F534A:
            json_chunk = json.loads(c_data.decode("utf-8"))
        elif c_type == 0x004E4942:
            bin_chunk = c_data
    return json_chunk, bin_chunk

def write_glb(filepath, json_obj, bin_data):
    json_bytes = json.dumps(json_obj, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    json_padding = (4 - (len(json_bytes) % 4)) % 4
    json_bytes += b" " * json_padding
    bin_padding = (4 - (len(bin_data) % 4)) % 4
    bin_data_padded = bin_data + (b"\\x00" * bin_padding)
    total_length = 12 + 8 + len(json_bytes) + 8 + len(bin_data_padded)
    with open(filepath, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, total_length))
        f.write(struct.pack("<II", len(json_bytes), 0x4E4F534A))
        f.write(json_bytes)
        f.write(struct.pack("<II", len(bin_data_padded), 0x004E4942))
        f.write(bin_data_padded)

# 1. Load Kuroe template to extract exact MToon shader properties
kuroe_path = r"C:\\Users\\kaede\\3D Objects\\catgirl_merge\\catgirl_complete\\catgirl.vrm"
kuroe_json, kuroe_bin = read_glb(kuroe_path)
mtoon_template = None
for m in kuroe_json.get("materials", []):
    mtoon = m.get("extensions", {}).get("VRMC_materials_mtoon")
    if mtoon:
        mtoon_template = json.loads(json.dumps(mtoon))
        break

# 2. Modify Ruru (Materials & Ears)
ruru_path = r"C:\\Users\\kaede\\3D Objects\\ruru_merge\\ruru_latest.vrm"
ruru_json, ruru_bin = read_glb(ruru_path)

# Update extensionsUsed
ext_used = set(ruru_json.get("extensionsUsed", []))
ext_used.update(["VRMC_materials_mtoon", "KHR_materials_unlit", "KHR_materials_emissive_strength"])
ruru_json["extensionsUsed"] = list(ext_used)

# Apply MToon to Ruru materials (especially skin and body)
skin_keywords = ["skin", "hada", "face", "body", "forehead", "underside", "tripo_3f349993"]
for m in ruru_json.get("materials", []):
    m_name = m.get("name", "").lower()
    is_skin = any(k in m_name for k in skin_keywords)
    
    # We apply MToon to all materials to ensure consistent NPR shading, matching Kuroe
    if "extensions" not in m:
        m["extensions"] = {}
    
    # Clean up conflicting PBR specular if present
    m["extensions"].pop("KHR_materials_specular", None)
    m["extensions"]["KHR_materials_unlit"] = {}
    
    # Create MToon configuration
    m_mtoon = json.loads(json.dumps(mtoon_template))
    # Match shadeMultiplyTexture to baseColorTexture
    base_tex = m.get("pbrMetallicRoughness", {}).get("baseColorTexture")
    if base_tex:
        m_mtoon["shadeMultiplyTexture"] = {"index": base_tex["index"]}
    else:
        m_mtoon.pop("shadeMultiplyTexture", None)
        
    m["extensions"]["VRMC_materials_mtoon"] = m_mtoon

# Update Ruru SpringBone (Ears & Head Colliders)
ruru_sb = ruru_json.get("extensions", {}).get("VRMC_springBone", {})
ruru_nodes = ruru_json.get("nodes", [])

# Find Head node index
head_node_idx = None
for idx, node in enumerate(ruru_nodes):
    if node.get("name") == "Head":
        head_node_idx = idx
        break

# Ensure Head colliders cover ear roots and inner head
# Existing colliders in Head CG (0): [0, 7, 8]
head_cg = ruru_sb.get("colliderGroups", [])[0]
existing_head_colliders = list(head_cg.get("colliders", []))

# Add left/right upper head colliders to prevent ear penetration inwards
new_col_l_idx = len(ruru_sb.get("colliders", []))
ruru_sb["colliders"].append({
    "node": head_node_idx,
    "shape": {
        "sphere": {
            "offset": [0.065, 0.145, -0.055],
            "radius": 0.050
        }
    }
})
new_col_r_idx = len(ruru_sb.get("colliders", []))
ruru_sb["colliders"].append({
    "node": head_node_idx,
    "shape": {
        "sphere": {
            "offset": [-0.065, 0.145, -0.055],
            "radius": 0.050
        }
    }
})
existing_head_colliders.extend([new_col_l_idx, new_col_r_idx])
head_cg["colliders"] = existing_head_colliders

# Adjust Ear Springs
for s in ruru_sb.get("springs", []):
    s_name = s.get("name", "")
    if s_name in ["Ear.L", "Ear.R"]:
        # Assign Head ColliderGroup (0)
        s["colliderGroups"] = [0]
        for j in s.get("joints", []):
            j["stiffness"] = 1.35
            j["gravityPower"] = 0.00
            j["dragForce"] = 0.55
            j["hitRadius"] = 0.012

# Save modified Ruru
write_glb(ruru_path, ruru_json, ruru_bin)
unity_ruru_path = r"C:\\Users\\kaede\\AIVTuberSystem\\Assets\\Ruru_latest.vrm"
write_glb(unity_ruru_path, ruru_json, ruru_bin)

# 3. Modify Kuroe (Hair Springs & Head Colliders)
kuroe_sb = kuroe_json.get("extensions", {}).get("VRMC_springBone", {})
kuroe_nodes = kuroe_json.get("nodes", [])

head_node_kuroe = None
for idx, node in enumerate(kuroe_nodes):
    if node.get("name") == "head":
        head_node_kuroe = idx
        break

# Enhance Kuroe Head Colliders
head_cg_kuroe = kuroe_sb.get("colliderGroups", [])[0]
kuroe_head_colliders = list(head_cg_kuroe.get("colliders", []))

# Adjust existing Head colliders
# Collider 0: main head center sphere -> enlarge slightly from 0.088 to 0.093
kuroe_sb["colliders"][0]["shape"]["sphere"]["radius"] = 0.093
# Collider 16: forehead / face sphere -> enlarge from 0.065 to 0.072 and adjust offset
kuroe_sb["colliders"][16]["shape"]["sphere"]["radius"] = 0.072
kuroe_sb["colliders"][16]["shape"]["sphere"]["offset"] = [0.0, 0.082, 0.026]

# Add back of head collider (prevents back hair from penetrating skull)
back_col_idx = len(kuroe_sb.get("colliders", []))
kuroe_sb["colliders"].append({
    "node": head_node_kuroe,
    "shape": {
        "sphere": {
            "offset": [0.0, 0.090, -0.035],
            "radius": 0.078
        }
    }
})
# Add left & right temple colliders (prevents side hair penetration)
left_side_col_idx = len(kuroe_sb.get("colliders", []))
kuroe_sb["colliders"].append({
    "node": head_node_kuroe,
    "shape": {
        "sphere": {
            "offset": [0.058, 0.086, -0.010],
            "radius": 0.055
        }
    }
})
right_side_col_idx = len(kuroe_sb.get("colliders", []))
kuroe_sb["colliders"].append({
    "node": head_node_kuroe,
    "shape": {
        "sphere": {
            "offset": [-0.058, 0.086, -0.010],
            "radius": 0.055
        }
    }
})
kuroe_head_colliders.extend([back_col_idx, left_side_col_idx, right_side_col_idx])
head_cg_kuroe["colliders"] = kuroe_head_colliders

# Adjust Kuroe Hair Springs (Springs 16 through 72: lk01-lk50, st00-st28)
for i in range(16, len(kuroe_sb.get("springs", []))):
    s = kuroe_sb["springs"][i]
    # Ensure Head, Body, Arms collider groups are assigned
    s["colliderGroups"] = [0, 1, 3]
    joints = s.get("joints", [])
    num_joints = len(joints)
    
    # Check if this hair strand is front, side, or back based on first joint's node translation
    first_node = kuroe_nodes[joints[0]["node"]]
    pos_z = first_node.get("translation", [0, 0, 0])[2]
    
    is_front = pos_z > 0.002
    
    for ji, j in enumerate(joints):
        t = ji / max(1, num_joints - 1) # 0.0 at root, 1.0 at tip
        if is_front:
            # Front hair: stiffness 0.55 at root down to 0.38 at tip
            j["stiffness"] = 0.55 - 0.17 * t
            j["dragForce"] = 0.40 - 0.05 * t
            j["gravityPower"] = 0.10 + 0.06 * t
            j["hitRadius"] = 0.012
        else:
            # Side & Back hair: stiffness 0.48 at root down to 0.32 at tip
            j["stiffness"] = 0.48 - 0.16 * t
            j["dragForce"] = 0.40 - 0.06 * t
            j["gravityPower"] = 0.15 + 0.07 * t
            j["hitRadius"] = 0.014

# Save modified Kuroe
write_glb(kuroe_path, kuroe_json, kuroe_bin)
unity_kuroe_path = r"C:\\Users\\kaede\\AIVTuberSystem\\Assets\\Kuroe_catgirl.vrm"
write_glb(unity_kuroe_path, kuroe_json, kuroe_bin)

result = {
    "status": "success",
    "ruru_materials_updated": len(ruru_json.get("materials", [])),
    "ruru_ears_adjusted": True,
    "kuroe_hair_springs_adjusted": len(kuroe_sb.get("springs", [])) - 16,
    "kuroe_head_colliders_total": len(head_cg_kuroe["colliders"])
}
'''

res = execute_in_blender(blender_script)
print(json.dumps(res, indent=2))
