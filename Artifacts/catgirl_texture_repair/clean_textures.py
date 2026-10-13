from pathlib import Path
import numpy as np
from PIL import Image, ImageFilter

root = Path(__file__).parent
Image.MAX_IMAGE_PIXELS = None

def clean(index, radius, strength):
    src = Image.open(root / f'texture_{index}_original.jpg').convert('RGB')
    dst = Image.new('RGB', src.size)
    tile, margin = 1024, 24
    for y in range(0, src.height, tile):
        for x in range(0, src.width, tile):
            box = (max(0,x-margin), max(0,y-margin), min(src.width,x+tile+margin), min(src.height,y+tile+margin))
            patch = src.crop(box)
            smooth = patch.filter(ImageFilter.GaussianBlur(radius))
            a = np.asarray(patch, dtype=np.float32)
            b = np.asarray(smooth, dtype=np.float32)
            # Preserve strong color transitions and UV island borders.
            difference = np.max(np.abs(a-b), axis=2, keepdims=True)
            weight = strength * np.exp(-np.square(difference / 28.0))
            result = Image.fromarray(np.uint8(np.clip(a + (b-a)*weight + 0.5,0,255)), 'RGB')
            inner = (x-box[0], y-box[1], x-box[0]+min(tile,src.width-x), y-box[1]+min(tile,src.height-y))
            dst.paste(result.crop(inner), (x,y))
    out = root / f'texture_{index}_clean.png'
    dst.save(out, compress_level=3)
    print(out)

clean(0, 2.4, 0.78)
clean(1, 1.6, 0.70)
