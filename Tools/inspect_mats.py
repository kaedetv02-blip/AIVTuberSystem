import re

scene_path = r"Assets/Scenes/SampleScene.unity"

with open(scene_path, "r", encoding="utf-8", errors="ignore") as f:
    content = f.read()

docs = content.split("--- !u!")
game_objects = {}
mesh_renderers = {}

for doc in docs:
    if not doc.strip(): continue
    h = doc.split("\n", 1)[0]
    m = re.match(r"(\d+)\s+&(\d+)", h)
    if not m: continue
    t_id, f_id = m.group(1), m.group(2)

    if t_id == "1":
        name_m = re.search(r"m_Name:\s*(.*)", doc)
        act_m = re.search(r"m_IsActive:\s*(\d+)", doc)
        game_objects[f_id] = {
            "name": name_m.group(1).strip() if name_m else "",
            "active": int(act_m.group(1)) if act_m else 1
        }
    elif t_id == "23":  # MeshRenderer
        go_m = re.search(r"m_GameObject:\s*\{fileID:\s*(\d+)\}", doc)
        mats_m = re.findall(r"guid:\s*([0-9a-fA-F]{32})", doc)
        if go_m:
            mesh_renderers[go_m.group(1)] = mats_m

# Sample some renderers
print(f"Total MeshRenderers: {len(mesh_renderers)}")
count = 0
for go_id, mats in mesh_renderers.items():
    name = game_objects.get(go_id, {}).get("name", "?")
    if "Cube" in name or "wall" in name.lower():
        print(f"  '{name}' uses materials: {mats}")
        count += 1
        if count > 10: break
