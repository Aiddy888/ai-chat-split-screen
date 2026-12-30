#!/usr/bin/env python3
"""程式繪製蛋形圖示，輸出 PNG-in-ICO（16/32/48/64/128/256）。不使用任何外部素材。"""
import struct, zlib, math, sys

def png(size):
    rows = []
    cx = cy = size / 2
    rx, ry = size * 0.30, size * 0.42
    for y in range(size):
        row = bytearray([0])
        for x in range(size):
            # 蛋形：上窄下寬，用 y 修正 x 半徑
            t = (y - (cy - ry)) / (2 * ry)  # 0 top .. 1 bottom
            scale = 0.82 + 0.28 * t
            dx = (x - cx) / (rx * scale)
            dy = (y - cy) / ry
            d = dx * dx + dy * dy
            # 蛋黃
            yx = (x - cx) / (size * 0.14)
            yy = (y - size * 0.58) / (size * 0.14)
            yd = yx * yx + yy * yy
            if yd <= 1.0:
                r, g, b, a = 242, 153, 74, 255
            elif d <= 0.86:
                r, g, b, a = 255, 248, 235, 255
            elif d <= 1.0:
                r, g, b, a = 242, 153, 74, 255
            else:
                r, g, b, a = 0, 0, 0, 0
            row += bytes([r, g, b, a])
        rows.append(bytes(row))
    raw = b"".join(rows)
    def chunk(typ, data):
        c = struct.pack(">I", len(data)) + typ + data
        c += struct.pack(">I", zlib.crc32(typ + data) & 0xFFFFFFFF)
        return c
    ihdr = struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr)
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))

sizes = [16, 32, 48, 64, 128, 256]
images = [png(s) for s in sizes]
header = struct.pack("<HHH", 0, 1, len(sizes))
offset = 6 + 16 * len(sizes)
entries = b""
for s, img in zip(sizes, images):
    entries += struct.pack("<BBBBHHII", s % 256, s % 256, 0, 0, 1, 32, len(img), offset)
    offset += len(img)
out = sys.argv[1] if len(sys.argv) > 1 else "egg.ico"
with open(out, "wb") as f:
    f.write(header + entries + b"".join(images))
print("wrote", out)
