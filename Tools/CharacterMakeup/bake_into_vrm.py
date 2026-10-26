"""Unity で作ったメイク入りテクスチャを VRM（GLB）の中の画像と差し替えて、VRM ファイル自体に焼き込む。

使い方:
  python bake_into_vrm.py 入力.vrm 出力.vrm "画像名=メイク入り.png" ["画像名=メイク入り.png" ...]

- 画像名は VRM 内の images[].name。
- 元の画像と比べて変わったピクセルだけを差し替える（それ以外は元のまま）。
- 元が JPEG なら JPEG（品質95・色の間引きなし）、PNG なら PNG で保存し直す。
"""
import io
import json
import struct
import sys

import numpy as np
from PIL import Image


def read_glb(path):
    data = open(path, "rb").read()
    magic, version, _ = struct.unpack("<4sII", data[:12])
    assert magic == b"glTF" and version == 2, "GLB(v2) ではありません"
    offset = 12
    chunks = []
    while offset < len(data):
        length, kind = struct.unpack("<I4s", data[offset:offset + 8])
        chunks.append((kind, data[offset + 8:offset + 8 + length]))
        offset += 8 + length
    gltf = json.loads(chunks[0][1].decode("utf-8"))
    binary = chunks[1][1] if len(chunks) > 1 else b""
    return gltf, binary


def write_glb(path, gltf, binary):
    js = json.dumps(gltf, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    js += b" " * ((4 - len(js) % 4) % 4)
    binary += b"\0" * ((4 - len(binary) % 4) % 4)
    total = 12 + 8 + len(js) + 8 + len(binary)
    with open(path, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, total))
        f.write(struct.pack("<I4s", len(js), b"JSON")); f.write(js)
        f.write(struct.pack("<I4s", len(binary), b"BIN\0")); f.write(binary)


def merge(original_bytes, makeup_path, mime):
    original = Image.open(io.BytesIO(original_bytes))
    has_alpha = original.mode in ("RGBA", "LA") or "transparency" in original.info
    base = np.asarray(original.convert("RGBA")).copy()
    makeup = np.asarray(Image.open(makeup_path).convert("RGBA"))
    if makeup.shape != base.shape:
        raise ValueError(f"大きさが違います: 元 {base.shape} / メイク {makeup.shape}")
    changed = np.abs(base[..., :3].astype(int) - makeup[..., :3].astype(int)).max(-1) > 1
    base[changed, :3] = makeup[changed, :3]
    image = Image.fromarray(base, "RGBA")
    out = io.BytesIO()
    if mime == "image/jpeg":
        image.convert("RGB").save(out, "JPEG", quality=95, subsampling=0)
    else:
        (image if has_alpha else image.convert("RGB")).save(out, "PNG", optimize=True)
    return out.getvalue(), int(changed.sum())


def main():
    src, dst, *pairs = sys.argv[1:]
    gltf, binary = read_glb(src)
    replace = dict(p.split("=", 1) for p in pairs)
    views = gltf["bufferViews"]
    new_data = {}
    for image in gltf["images"]:
        name = image.get("name")
        if name not in replace:
            continue
        view = views[image["bufferView"]]
        start = view.get("byteOffset", 0)
        data, count = merge(binary[start:start + view["byteLength"]], replace.pop(name), image.get("mimeType"))
        new_data[image["bufferView"]] = data
        print(f"{name}: {count} ピクセルを差し替え ({view['byteLength']} → {len(data)} bytes)")
    if replace:
        raise SystemExit(f"VRM 内に見つからない画像: {list(replace)}")

    # バッファを組み直す（各 bufferView を 4 バイト境界で詰め直す）
    out = bytearray()
    for index, view in enumerate(views):
        start = view.get("byteOffset", 0)
        chunk = new_data.get(index, binary[start:start + view["byteLength"]])
        out += b"\0" * ((4 - len(out) % 4) % 4)
        view["byteOffset"] = len(out)
        view["byteLength"] = len(chunk)
        out += chunk
    gltf["buffers"][0]["byteLength"] = len(out)
    write_glb(dst, gltf, bytes(out))
    print(f"保存: {dst}")


if __name__ == "__main__":
    main()
