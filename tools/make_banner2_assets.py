# -*- coding: utf-8 -*-
"""从 `img/提示精灵图.png`（用户 2026-09-21 提供）生成顶部横幅三段，并内嵌进
`src/EtgMultiplayerUiSkin.cs` 的 `BannerLeftB64/BannerMidB64/BannerRightB64`。

素材几何（在 1024x621 的原图上量过）：
  * 顶栏左装饰（齿轮里的子弹人）：(35,60)-(232,258) ⇒ 197x198
  * 顶栏中段底板（无文字的那一段）：(250,116)-(345,218) ⇒ 95x102
  * 右装饰 = 左装饰**镜像**（原图右侧那只被画布右边缘切掉了，镜像才是完整的对称端）
背景是浅色网格：按"亮且低饱和"全局抠掉（不做连通泛洪，网格线本身是断开的），再去掉孤立 1px 噪点。

用法：`python tools/make_banner2_assets.py`
需要 Pillow。产物同时写到 `assets/ui/banner2-{left,mid,right}.png`（便于肉眼核对）。
"""
import base64
import io
import os
import re
from collections import deque  # noqa: F401  (保留给将来的泛洪版本)

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, 'img', '提示精灵图.png')
UI = os.path.join(ROOT, 'assets', 'ui')
SKIN = os.path.join(ROOT, 'src', 'EtgMultiplayerUiSkin.cs')

CROPS = {
    'banner2-left': (35, 60, 232, 258),
    'banner2-mid': (250, 116, 345, 218),
}


def keyout(img, barrier=150, sat=30):
    """亮且低饱和（含网格线与纯白）→ 透明；有色像素一律保留。"""
    out = img.convert('RGBA')
    w, h = out.size
    px = out.load()
    for y in range(h):
        for x in range(w):
            r, g, b, _ = px[x, y]
            if min(r, g, b) > barrier and (max(r, g, b) - min(r, g, b)) < sat:
                px[x, y] = (0, 0, 0, 0)
    return out


def despeckle(img, max_neighbors=1):
    """网格交叉点会留下孤立的 1px 亮点：不透明邻居 <= max_neighbors 就抹掉。"""
    w, h = img.size
    px = img.load()
    remove = []
    for y in range(h):
        for x in range(w):
            if px[x, y][3] == 0:
                continue
            n = 0
            for dx in (-1, 0, 1):
                for dy in (-1, 0, 1):
                    if dx == 0 and dy == 0:
                        continue
                    nx, ny = x + dx, y + dy
                    if 0 <= nx < w and 0 <= ny < h and px[nx, ny][3] > 0:
                        n += 1
            if n <= max_neighbors:
                remove.append((x, y))
    for x, y in remove:
        px[x, y] = (0, 0, 0, 0)
    return len(remove)


def b64_const(name, path):
    raw = io.open(path, 'rb').read()
    s = base64.b64encode(raw).decode('ascii')
    chunks = [s[i:i + 96] for i in range(0, len(s), 96)]
    body = '\n            + '.join('"%s"' % c for c in chunks)
    return 'private const string %s = %s;' % (name, body)


def main():
    im = Image.open(SRC).convert('RGB')
    pieces = {}
    for name, box in CROPS.items():
        img = keyout(im.crop(box))
        removed = despeckle(img)
        path = os.path.join(UI, name + '.png')
        img.save(path)
        pieces[name] = path
        print('%s %s %d bytes (despeckled %d)' % (path, img.size, os.path.getsize(path), removed))
    right = Image.open(pieces['banner2-left']).transpose(Image.FLIP_LEFT_RIGHT)
    right_path = os.path.join(UI, 'banner2-right.png')
    right.save(right_path)
    pieces['banner2-right'] = right_path
    print('%s %s %d bytes' % (right_path, right.size, os.path.getsize(right_path)))

    text = io.open(SKIN, encoding='utf-8-sig').read().replace('\r\n', '\n')
    for const, key in [('BannerLeftB64', 'banner2-left'), ('BannerMidB64', 'banner2-mid'),
                       ('BannerRightB64', 'banner2-right')]:
        m = re.search(r'private const string ' + const + r' =[\s\S]*?;', text)
        if not m:
            raise SystemExit('placeholder not found: ' + const)
        text = text.replace(m.group(0), b64_const(const, pieces[key]))
    io.open(SKIN, 'w', encoding='utf-8-sig', newline='').write(text.replace('\n', '\r\n'))
    print('embedded into', SKIN)


if __name__ == '__main__':
    main()
