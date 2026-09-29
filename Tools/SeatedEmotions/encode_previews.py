import subprocess
import shutil
from pathlib import Path

OUT=Path(__file__).resolve().parents[2]/'Artifacts'/'SeatedEmotions'
ffmpeg=shutil.which('ffmpeg')
names=['01_Joy_Seated','02_Anger_Seated','03_Sadness_Seated','04_Enjoyment_SeatedClap']
for name in names:
    subprocess.run([ffmpeg,'-y','-loglevel','error','-framerate','10','-i',str(OUT/'frames'/name/'%04d.png'),'-c:v','libx264','-crf','18','-pix_fmt','yuv420p','-movflags','+faststart',str(OUT/(name+'.mp4'))],check=True)
    count=len(list((OUT/'frames'/name).glob('*.png')))
    selection='+'.join(f'eq(n\\,{round(i*(count-1)/8)})' for i in range(9))
    subprocess.run([ffmpeg,'-y','-loglevel','error','-i',str(OUT/(name+'.mp4')),'-vf',f'select={selection},scale=256:320,tile=3x3','-frames:v','1','-update','1',str(OUT/(name+'_sheet.png'))],check=True)
args=[ffmpeg,'-y','-loglevel','error']
for name in names:
    args+=['-i',str(OUT/(name+'.mp4'))]
labels=['JOY - 5s','ANGER - 4s','SADNESS - 6s','CLAP - 5s']
filters=[]
for i,label in enumerate(labels):
    filters.append(f"[{i}:v]tpad=stop_mode=clone:stop_duration=2,drawtext=text='{label}':fontcolor=white:fontsize=21:x=16:y=16:box=1:boxcolor=black@0.6:boxborderw=6[v{i}]")
filters.append('[v0][v1][v2][v3]xstack=inputs=4:layout=0_0|w0_0|0_h0|w0_h0[out]')
args+=['-filter_complex',';'.join(filters),'-map','[out]','-t','6','-c:v','libx264','-crf','18','-pix_fmt','yuv420p','-movflags','+faststart',str(OUT/'SeatedEmotions_Preview.mp4')]
subprocess.run(args,check=True)
print(OUT/'SeatedEmotions_Preview.mp4')
