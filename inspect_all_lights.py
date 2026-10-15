import re

with open('Assets/Scenes/SampleScene.unity', 'r', encoding='utf-8') as f:
    text = f.read()

lights = re.findall(r'--- !u!108 &(\d+)\nLight:\n(.*?)(?=\n--- !u|\Z)', text, re.DOTALL)
gameobjects = re.findall(r'--- !u!1 &(\d+)\nGameObject:\n(.*?)(?=\n--- !u|\Z)', text, re.DOTALL)
transforms = re.findall(r'--- !u!4 &(\d+)\nTransform:\n(.*?)(?=\n--- !u|\Z)', text, re.DOTALL)

go_names = {}
for gid, body in gameobjects:
    m = re.search(r'm_Name:\s*(.+)', body)
    if m: go_names[gid] = m.group(1)

trans_map = {}
for tid, body in transforms:
    gid_m = re.search(r'm_GameObject:\s*\{fileID:\s*(\d+)\}', body)
    pos_m = re.search(r'm_LocalPosition:\s*\{x:\s*([^,]+),\s*y:\s*([^,]+),\s*z:\s*([^\}]+)\}', body)
    rot_m = re.search(r'm_LocalRotation:\s*\{x:\s*([^,]+),\s*y:\s*([^,]+),\s*z:\s*([^,]+),\s*w:\s*([^\}]+)\}', body)
    if gid_m:
        trans_map[gid_m.group(1)] = {
            'pos': (pos_m.group(1), pos_m.group(2), pos_m.group(3)) if pos_m else None,
            'rot': (rot_m.group(1), rot_m.group(2), rot_m.group(3), rot_m.group(4)) if rot_m else None
        }

print("=== All Lights in SampleScene ===")
for lid, body in lights:
    gid_m = re.search(r'm_GameObject:\s*\{fileID:\s*(\d+)\}', body)
    gid = gid_m.group(1) if gid_m else None
    name = go_names.get(gid, 'Unknown')
    int_m = re.search(r'm_Intensity:\s*([^\n]+)', body)
    col_m = re.search(r'm_Color:\s*\{r:\s*([^,]+),\s*g:\s*([^,]+),\s*b:\s*([^,]+),\s*a:\s*([^\}]+)\}', body)
    type_m = re.search(r'm_Type:\s*([^\n]+)', body)
    t_info = trans_map.get(gid, {})
    print(f"Light '{name}' (gid={gid}, lid={lid}):")
    print(f"  Type: {type_m.group(1) if type_m else 'None'}, Intensity: {int_m.group(1) if int_m else 'None'}")
    print(f"  Color: {col_m.groups() if col_m else 'None'}")
    print(f"  Pos: {t_info.get('pos')}")
