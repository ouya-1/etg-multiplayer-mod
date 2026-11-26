# -*- coding: utf-8 -*-
"""从 assets/ui-src.png 更新四格槽位预览和 UiSkin 的 SlotsStripB64。

用法：python tools/make_ui_assets.py（需要 Pillow）。现役横幅单独由
make_banner2_assets.py 从另一张源图生成，本工具不重写横幅。
"""
import base64
import io
import os
import re
from collections import deque

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, 'assets', 'ui-src.png')
UI = os.path.join(ROOT, 'assets', 'ui')
SKIN = os.path.join(ROOT, 'src', 'EtgMultiplayerUiSkin.cs')

def flood_keyout(img, lum_barrier=150, sat_barrier=12):
    """从边缘泛洪：中性灰/黑的连通背景变透明，框体（有色）是障碍。
    sat_barrier=12 保住深蓝底板（sat≈14-17），只放走背景灰影。"""
    w, h = img.size
    px = img.load()

    def is_bg(x, y):
        r, g, b = px[x, y]
        lum = max(r, g, b)
        return lum < lum_barrier and max(r, g, b) - min(r, g, b) < sat_barrier

    seen = [[False] * w for _ in range(h)]
    q = deque()
    for x in range(w):
        for y in (0, h - 1):
            if is_bg(x, y) and not seen[y][x]:
                seen[y][x] = True
                q.append((x, y))
    for y in range(h):
        for x in (0, w - 1):
            if is_bg(x, y) and not seen[y][x]:
                seen[y][x] = True
                q.append((x, y))
    while q:
        x, y = q.popleft()
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            nx, ny = x + dx, y + dy
            if 0 <= nx < w and 0 <= ny < h and not seen[ny][nx] and is_bg(nx, ny):
                seen[ny][nx] = True
                q.append((nx, ny))
    out = img.convert('RGBA')
    po = out.load()
    for y in range(h):
        for x in range(w):
            if seen[y][x]:
                po[x, y] = (0, 0, 0, 0)
    return out


def make_slots(im):
    s = flood_keyout(im.crop((24, 245, 614, 478)))
    bb = s.getbbox()
    return s.crop(bb)


def main():
    with Image.open(SRC) as source:
        slots = make_slots(source.convert('RGB'))
    png = io.BytesIO()
    slots.save(png, format='PNG')
    data = base64.b64encode(png.getvalue()).decode('ascii')
    with open(SKIN, encoding='utf-8-sig', newline='') as fh:
        code = fh.read()
    newline = '\r\n' if '\r\n' in code else '\n'
    lines = ['"' + data[i:i + 80] + '"' for i in range(0, len(data), 80)]
    declaration = 'private const string SlotsStripB64 = ' + (' +' + newline + '            ').join(lines) + ';'
    code, count = re.subn(r'private const string SlotsStripB64\s*=[^;]*;', declaration, code)
    if count != 1:
        raise SystemExit('expected one SlotsStripB64 declaration in UiSkin.cs')
    os.makedirs(UI, exist_ok=True)
    with open(os.path.join(UI, 'slots-strip.png'), 'wb') as fh:
        fh.write(png.getvalue())
    with open(SKIN, 'w', encoding='utf-8-sig', newline='') as fh:
        fh.write(code)
    print('slots-strip embedded:', slots.size)


if __name__ == '__main__':
    main()
