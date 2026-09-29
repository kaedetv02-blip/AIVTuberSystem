import bpy
import shutil
import tempfile
from pathlib import Path

folder=Path(r'C:\Users\kaede\AIVTuberSystem\Artifacts\SeatedEmotions')
expected={'01_Joy_Seated','02_Anger_Seated','03_Sadness_Seated','04_Enjoyment_SeatedClap'}
audit_copy=Path(tempfile.gettempdir())/'seated-emotions-audit.blend'
shutil.copyfile(folder/'SeatedEmotions.blend',audit_copy)
with bpy.data.libraries.load(str(audit_copy),link=False) as (source,target):
    assert expected.issubset(set(source.actions)), source.actions
    print('SAVED_ACTIONS',sorted(expected))
for name in expected:
    assert (folder/(name+'.fbx')).stat().st_size>100000
    assert (folder/(name+'.mp4')).stat().st_size>1000
print('DELIVERY_AUDIT_PASSED')
