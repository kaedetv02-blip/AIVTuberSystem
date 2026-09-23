import re
import os

path = 'Assets/Kuroe.prefab'
with open(path, 'r', encoding='utf-8') as f:
    content = f.read()

# Find Face SkinnedMeshRenderer materials
match = re.search(r'm_Name: Face\n.*?m_Materials:\n(.*?)\n  m_StaticBatchInfo', content, re.DOTALL)
if match:
    mats_block = match.group(1)
    guids = re.findall(r'guid: ([a-f0-9]+)', mats_block)
    for guid in guids:
        for root, dirs, files in os.walk('Assets'):
            for file in files:
                if file.endswith('.meta'):
                    meta_path = os.path.join(root, file)
                    with open(meta_path, 'r', encoding='utf-8', errors='ignore') as mf:
                        if guid in mf.read():
                            print(f'Guid {guid} -> {file[:-5]}')
                            break
