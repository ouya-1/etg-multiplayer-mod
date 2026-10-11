# -*- coding: utf-8 -*-
# 从 assets/ui-src.png（玩家提供的 UI 素材图）裁剪联机 UI 部件，抠掉背景后
# 写成 base64 内嵌进 src/EtgMultiplayerUiSkin.cs（替换 @@NAME@@ 占位符）。
# 需要 Pillow：python tools/make_ui_assets.py
#
# 素材坐标都在 1536x1024 的 ui-src.png 上标定过：
#   标题横幅 (20,54)-(540,188)：擦掉烤在图里的文字，右端用左端镜像（原设计对称骷髅挂饰）
#   四格空位带 (24,245)-(614,478)：P1-P4 标签、格内“等待玩家加入...”占位文字全部保留
import base64
import os
from collections import deque

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, 'assets', 'ui-src.png')
UI = os.path.join(ROOT, 'assets', 'ui')
SKIN = os.path.join(ROOT, 'src', 'EtgMultiplayerUiSkin.cs')

FLOOR = (19, 22, 36)  # 横幅底板色（擦字后回填，保持内部纹理一致）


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


def make_banner(im):
    b = im.crop((20, 54, 540, 188))
    p = b.load()
    # 擦掉烤在图里的“等待玩家加入 / 当前人数 1/4”两行字，运行时叠动态文字
    for y in range(14, 116):
        for x in range(100, 340):
            p[x, y] = FLOOR
    # 清空右端（原右框缘+右骷髅残迹），贴左端镜像得到对称的右骷髅
    for y in range(b.height):
        for x in range(340, b.width):
            p[x, y] = (0, 0, 0)
    b = flood_keyout(b)
    left = b.crop((0, 0, 130, b.height))
    b.alpha_composite(left.transpose(Image.FLIP_LEFT_RIGHT), (b.width - 130, 0))
    bb = b.getbbox()
    return b.crop(bb)


def make_slots(im):
    s = flood_keyout(im.crop((24, 245, 614, 478)))
    bb = s.getbbox()
    return s.crop(bb)


def cpp_blob(data, width=80):
    # 生成 C# 多行字符串字面量的“中间部分”：替换进 "@@NAME@@" 后得到
    #   "line0" +
    #   "line1" ...
    # 每段之间补引号与续行符，首尾的引号由源码里的占位符引号提供。
    lines = [data[i:i + width] for i in range(0, len(data), width)]
    return '" +\n            "'.join(lines)


def main():
    os.makedirs(UI, exist_ok=True)
    im = Image.open(SRC).convert('RGB')
    banner = make_banner(im)
    slots = make_slots(im)
    banner.save(os.path.join(UI, 'banner-full.png'))
    banner.crop((0, 0, 130, banner.height)).save(os.path.join(UI, 'banner-left.png'))
    banner.crop((130, 0, banner.width - 130, banner.height)).save(os.path.join(UI, 'banner-mid.png'))
    banner.crop((banner.width - 130, 0, banner.width, banner.height)).save(os.path.join(UI, 'banner-right.png'))
    slots.save(os.path.join(UI, 'slots-strip.png'))

    blobs = {}
    for name in ('banner-left', 'banner-mid', 'banner-right', 'slots-strip'):
        with open(os.path.join(UI, name + '.png'), 'rb') as fh:
            blobs[name] = base64.b64encode(fh.read()).decode()

    with open(SKIN, 'r', encoding='utf-8-sig') as fh:
        code = fh.read()
    for name, blob in blobs.items():
        token = '@@%s@@' % name.upper().replace('-', '_')
        if token not in code:
            raise SystemExit('placeholder missing in UiSkin.cs: ' + token)
        code = code.replace(token, cpp_blob(blob))
    with open(SKIN, 'w', encoding='utf-8') as fh:
        fh.write(code)
    print('ui assets embedded:',
          {k: len(v) for k, v in blobs.items()},
          'banner', banner.size, 'slots', slots.size)


if __name__ == '__main__':
    main()
