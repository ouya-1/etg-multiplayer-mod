"""Draw original lobby design assets. No existing game/project images are read."""

import json
import math
import random
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


ROOT = Path(__file__).resolve().parent
OUT = ROOT / "assets"
SPRITES = OUT / "sprites"
# 「黄铜与暗紫」调色板：与 src/EtgMultiplayerUiTheme.cs 的令牌逐项对应，像素画不另起一套颜色。
# 主题改了就同步这里，再依次重跑 generate_assets.py 与 generate_browser_assets.py。
# 语义同主题：黄铜 = 主操作/选中/装饰；薄荷 = 只表示「已准备/成功」；绯红 = 只表示危险/失败/离线；
# 天蓝 = 中性信息（IP、重连保留）；Faint = 未准备等低强调状态。
INK = "#0c0a11"      # UiTheme.Backdrop：描边与最深处
EDGE = "#130f1a"     # UiTheme.Band
STONE = "#624e3a"    # UiTheme.Border
LIGHT = "#b2a5b8"    # UiTheme.Muted：结构高光、图标描边
WHITE = "#f3ead6"    # UiTheme.Ink：奶白
MUTED = "#b2a5b8"    # UiTheme.Muted
FAINT = "#7a6e84"    # UiTheme.Faint
GREEN = "#7ece96"    # UiTheme.Mint
CORAL = "#d85454"    # UiTheme.Crimson
GOLD = "#deb05c"     # UiTheme.Brass
BRIGHT = "#f7d68c"   # UiTheme.BrassBright
DEEP = "#684a26"     # UiTheme.BrassDeep
BLUE = "#7aaae0"     # UiTheme.Sky
FONT = Path("C:/Windows/Fonts/msyh.ttc")
BOLD = Path("C:/Windows/Fonts/msyhbd.ttc")
registry = []
art = {}


def image(w, h):
    return Image.new("RGBA", (w, h), (0, 0, 0, 0))


def put(name, im, pivot=(0.5, 0.0), role="prop", duration_ms=0):
    art[name] = im
    registry.append({
        "name": name, "size": list(im.size), "pivot_unity": list(pivot),
        "role": role, "duration_ms": duration_ms,
    })


def text(draw, xy, value, size=20, fill=WHITE, bold=False):
    font = ImageFont.truetype(str(BOLD if bold else FONT), size)
    draw.text(xy, value, font=font, fill=fill)


def centered(draw, xy, value, size=20, fill=WHITE, bold=False):
    font = ImageFont.truetype(str(BOLD if bold else FONT), size)
    box = draw.textbbox((0, 0), value, font=font)
    draw.text((xy[0] - (box[2] - box[0]) / 2, xy[1]), value, font=font, fill=fill)


def gate(frame):
    im = image(96, 96)
    d = ImageDraw.Draw(im)
    d.polygon([(4, 87), (12, 10), (25, 2), (71, 2), (84, 10), (92, 87)], fill=INK)
    d.rectangle((10, 14, 85, 87), fill="#352a47")
    d.polygon([(15, 13), (27, 5), (69, 5), (81, 13)], fill="#52426a")
    d.line((24, 7, 72, 7), fill=LIGHT, width=2)
    for x in (12, 75):
        for y in range(16, 83, 13):
            d.rectangle((x, y, x + 8, y + 10), fill="#46385c", outline=INK)
            d.line((x + 1, y + 1, x + 7, y + 1), fill="#6c5b88")
    d.rectangle((23, 15, 72, 81), fill="#08060c")
    d.rectangle((26, 18, 69, 79), outline="#866132", width=2)
    opening = (0, 6, 14, 21)[frame]
    for left in (True, False):
        x0, x1 = (28, 47 - opening) if left else (48 + opening, 67)
        if x1 < x0:
            continue
        d.rectangle((x0, 20, x1, 77), fill="#41335a", outline=INK)
        d.line((x0 + 1, 21, x1 - 1, 21), fill=GOLD)
        for x in range(x0 + 3, x1, 6):
            d.line((x, 23, x, 73), fill="#2a2037", width=2)
        for y in (29, 63):
            d.rectangle((x0, y, x1, y + 3), fill="#866132")
    if frame == 0:
        d.rectangle((40, 39, 55, 57), fill=INK)
        d.rectangle((42, 41, 53, 55), fill=GOLD)
        d.rectangle((46, 44, 49, 49), fill=INK)
        d.rectangle((47, 49, 48, 52), fill=INK)
    else:
        for y in range(25, 77, 7):
            width = max(1, opening - 4 - (77 - y) // 8)
            d.rectangle((48 - width, y, 48 + width, y + 1), fill="#3a2c52")
    # Twin cartridges are an original gate emblem, not a borrowed game logo.
    d.rectangle((36, 4, 59, 18), fill=INK)
    for x in (40, 51):
        d.polygon([(x, 14), (x, 7), (x + 2, 5), (x + 4, 7), (x + 4, 14)], fill=GOLD)
        d.line((x - 1, 15, x + 5, 15), fill=LIGHT)
    for y, x in ((81, 18), (85, 12), (90, 6)):
        d.rectangle((x, y, 95 - x, y + 4), fill="#4a3d60", outline=INK)
        d.line((x + 1, y + 1, 94 - x, y + 1), fill="#7d6c96")
    return im


def plinth(kind):
    im = image(48, 24)
    d = ImageDraw.Draw(im)
    d.polygon([(2, 10), (10, 3), (37, 3), (45, 10), (45, 16), (36, 22), (10, 22), (2, 16)],
              fill=INK)
    d.polygon([(4, 10), (11, 5), (36, 5), (43, 10), (36, 16), (11, 16)], fill="#4a3e5f")
    d.line((5, 11, 11, 17, 36, 17, 43, 11), fill="#7d6c96", width=1)
    d.polygon([(11, 9), (17, 6), (30, 6), (36, 9), (30, 13), (17, 13)], fill="#2a2135")
    color = {"empty": "#5a4c70", "joined": FAINT, "ready": GREEN, "reconnect": BLUE}[kind]
    d.line((10, 17, 16, 20, 31, 20, 37, 17), fill=color, width=2)
    if kind == "ready":
        d.line((19, 9, 22, 11, 29, 7), fill=GREEN, width=2)
    elif kind == "empty":
        d.line((21, 9, 26, 9), fill=LIGHT)
        d.line((24, 7, 24, 11), fill=LIGHT)
    return im


def lantern(frame):
    im = image(16, 32)
    d = ImageDraw.Draw(im)
    d.rectangle((5, 1, 10, 4), fill=INK)
    d.line((6, 0, 6, 4), fill=LIGHT)
    d.polygon([(3, 5), (12, 5), (14, 9), (14, 23), (11, 27), (4, 27), (1, 23), (1, 9)], fill=INK)
    d.rectangle((4, 9, 11, 22), fill="#6b4a22")
    d.rectangle((6, 10 + frame % 2, 9, 20), fill=GOLD)
    d.rectangle((7, 13 + frame % 3, 8, 18), fill="#fff1c9")
    for x in (3, 12):
        d.line((x, 8, x, 23), fill="#866132")
    d.line((4, 6, 11, 6), fill=GOLD)
    d.rectangle((4, 25, 11, 27), fill="#5b4c72")
    d.rectangle((6, 28, 9, 30), fill=INK)
    return im


def flag():
    im = image(32, 64)
    d = ImageDraw.Draw(im)
    d.rectangle((2, 2, 29, 5), fill=INK)
    d.line((3, 3, 28, 3), fill=LIGHT)
    d.polygon([(6, 7), (25, 7), (25, 52), (16, 61), (6, 52)], fill=INK)
    d.polygon([(8, 8), (23, 8), (23, 51), (16, 57), (8, 51)], fill="#47305e")
    d.line((9, 9, 9, 50, 16, 55), fill=CORAL)
    d.rectangle((20, 9, 22, 49), fill="#2f2040")
    d.polygon([(12, 29), (12, 21), (15, 18), (18, 21), (18, 29)], fill="#deb05c")
    d.rectangle((11, 30, 19, 32), fill="#deb05c")
    d.line((10, 36, 20, 36), fill="#b26c3e")
    return im


def console():
    im = image(48, 48)
    d = ImageDraw.Draw(im)
    d.polygon([(3, 21), (13, 9), (40, 9), (45, 20), (41, 38), (8, 38)], fill=INK)
    d.polygon([(5, 21), (14, 11), (38, 11), (42, 20), (34, 28), (13, 28)], fill="#4a3e5f")
    d.polygon([(11, 20), (17, 14), (34, 14), (37, 19), (32, 24), (15, 24)], fill="#1a1423")
    d.line((17, 19, 20, 22, 28, 17), fill=GREEN, width=2)
    d.rectangle((12, 29, 36, 34), fill="#352a45")
    d.rectangle((10, 39, 15, 42), fill=INK)
    d.rectangle((34, 39, 39, 42), fill=INK)
    d.rectangle((30, 29, 33, 30), fill=GOLD)
    return im


def icon(kind, frame=0):
    im = image(16, 16)
    d = ImageDraw.Draw(im)
    if kind == "host":
        d.polygon([(2, 11), (2, 4), (5, 7), (8, 2), (11, 7), (14, 4), (14, 11)], fill=GOLD)
        d.rectangle((3, 12, 13, 13), fill="#866132")
    elif kind == "ready":
        d.line((3, 8, 6, 11, 13, 4), fill=GREEN, width=3)
    elif kind == "wait":
        d.rectangle((3, 3, 12, 12), outline=FAINT, width=2)
        d.rectangle((7, 6, 8, 8), fill=FAINT)
    elif kind == "ip":
        for x in (1, 6, 11):
            d.rectangle((x, 10, x + 3, 13), fill=BLUE)
        d.line((2, 8, 13, 8), fill=BLUE)
        d.line((8, 4, 8, 10), fill=BLUE)
        d.rectangle((5, 1, 11, 4), fill=BLUE)
    elif kind == "steam":
        # Generic connected nodes; deliberately not the official Steam trademark.
        d.rectangle((9, 1, 14, 6), outline=LIGHT, width=2)
        d.line((11, 6, 6, 11, 2, 9), fill=LIGHT, width=2)
        d.rectangle((4, 9, 7, 13), outline=LIGHT)
    elif kind == "lock":
        d.rectangle((5, 2, 10, 8), outline=GOLD, width=2)
        d.rectangle((3, 7, 12, 13), fill=GOLD)
        d.rectangle((7, 9, 8, 11), fill=INK)
    elif kind == "copy":
        d.rectangle((2, 2, 10, 11), outline=LIGHT, width=2)
        d.rectangle((5, 5, 13, 14), fill=INK, outline=WHITE, width=2)
    elif kind == "invite":
        d.rectangle((1, 4, 12, 12), outline=WHITE)
        d.line((2, 5, 6, 8, 11, 5), fill=WHITE)
        d.rectangle((10, 9, 15, 14), fill=INK)
        d.line((10, 11, 14, 11), fill=GOLD)
        d.line((12, 9, 12, 13), fill=GOLD)
    elif kind == "exit":
        # 退出键本身是危险（绯红）按钮：箭头用奶白，才不会红压红糊成一团。
        d.rectangle((2, 2, 8, 13), outline=LIGHT)
        d.line((6, 8, 14, 8), fill=WHITE, width=2)
        d.line((11, 5, 14, 8, 11, 11), fill=WHITE, width=2)
    elif kind == "signal":
        for n, h in enumerate((3, 6, 9)):
            d.rectangle((3 + n * 4, 13 - h, 5 + n * 4, 12), fill=GREEN)
    elif kind == "reconnect":
        positions = [(8, 2), (12, 4), (13, 8), (11, 12), (7, 13), (3, 11), (2, 7), (4, 3)]
        for i, (x, y) in enumerate(positions):
            d.rectangle((x, y, x + 1, y + 1), fill=BLUE if (i - frame * 2) % 8 < 3 else "#4a3e5f")
    elif kind == "focus":
        for x, y, dx, dy in ((1, 1, 1, 1), (14, 1, -1, 1), (1, 14, 1, -1), (14, 14, -1, -1)):
            d.line((x, y + dy * 3, x, y, x + dx * 3, y), fill=WHITE)
    return im


def actor(style, frame):
    im = image(32, 40)
    d = ImageDraw.Draw(im)
    coats = ("#d9718f", "#6fc3d6", "#d9b25c", "#b7aec4")
    coat = coats[style]
    y = frame % 2
    d.rectangle((10, 30 + y, 14, 36), fill=INK)
    d.rectangle((19, 30 + y, 23, 36), fill=INK)
    d.rectangle((9, 35, 15, 37), fill="#5b4c72")
    d.rectangle((19, 35, 25, 37), fill="#5b4c72")
    d.polygon([(9, 20 + y), (23, 20 + y), (26, 30 + y), (7, 30 + y)], fill=INK)
    d.rectangle((10, 21 + y, 22, 30 + y), fill=coat)
    d.rectangle((11, 27 + y, 22, 29 + y), fill="#2a2135")
    d.rectangle((15, 27 + y, 18, 29 + y), fill=GOLD)
    d.rectangle((5, 22 + y, 9, 29 + y), fill=INK)
    d.rectangle((6, 23 + y, 8, 26 + y), fill=coat)
    d.polygon([(7, 8 + y), (11, 3 + y), (22, 3 + y), (26, 9 + y), (25, 20 + y),
               (9, 20 + y)], fill=INK)
    d.polygon([(9, 8 + y), (12, 5 + y), (21, 5 + y), (24, 9 + y), (24, 17 + y),
               (10, 17 + y)], fill=coat)
    d.rectangle((13, 12 + y, 24, 18 + y), fill="#e3cfae")
    d.rectangle((14, 12 + y, 24, 14 + y), fill="#1a1423")
    d.point((17, 13 + y), fill=WHITE)
    d.point((22, 13 + y), fill=WHITE)
    if style == 0:
        d.rectangle((9, 9 + y, 14, 16 + y), fill="#8a4560")
        d.rectangle((6, 18 + y, 12, 21 + y), fill="#d9718f")
    elif style == 1:
        d.rectangle((10, 8 + y, 26, 10 + y), fill="#cfc7da")
        d.rectangle((12, 5 + y, 14, 7 + y), fill="#cfc7da")
    elif style == 2:
        d.rectangle((12, 11 + y, 24, 15 + y), fill=INK)
        d.rectangle((13, 12 + y, 16, 14 + y), fill=BLUE)
        d.rectangle((20, 12 + y, 23, 14 + y), fill=BLUE)
    else:
        d.rectangle((11, 10 + y, 23, 17 + y), fill="#6b6080")
        d.rectangle((15, 12 + y, 22, 13 + y), fill=GOLD)
    d.rectangle((23, 24 + y, 30, 27 + y), fill=INK)
    d.line((24, 24 + y, 29, 24 + y), fill=LIGHT)
    d.rectangle((23, 27 + y, 25, 29 + y), fill="#c9a97e")
    return im


def pack():
    atlas = image(512, 256)
    x = y = row_h = 0
    for entry in registry:
        im = art[entry["name"]]
        w, h = im.size
        if x + w + 2 > atlas.width:
            x = 0
            y += row_h + 4
            row_h = 0
        assert y + h + 2 <= atlas.height
        px, py = x + 2, y + 2
        atlas.alpha_composite(im, (px, py))
        entry["rect_top_left"] = [px, py, w, h]
        entry["rect_unity_bottom_left"] = [px, atlas.height - py - h, w, h]
        im.save(str(SPRITES / (entry["name"] + ".png")))
        x += w + 4
        row_h = max(row_h, h)
    atlas.save(str(OUT / "lobby-atlas.png"))
    manifest = {
        "schema": 1, "atlas": "lobby-atlas.png", "size": list(atlas.size),
        "source": "Original deterministic pixel drawings; no input images.",
        "coordinate_origin": "top-left",
        "padding_each_side": 2, "filter": "Point", "mipmaps": False,
        "compression": "None", "recommended_world_ppu": 16,
        "sprites": registry,
        "animations": {
            "gate_open": {"frames": ["gate_{}".format(i) for i in range(4)], "loop": False, "fps": 8},
            "lantern_idle": {"frames": ["lantern_{}".format(i) for i in range(4)], "loop": True, "fps": 6},
            "reconnect": {"frames": ["icon_reconnect_{}".format(i) for i in range(4)], "loop": True, "fps": 8},
            "actor_idle": {"frames": ["actor_coral_0", "actor_coral_1"], "loop": True, "fps": 2},
        },
    }
    (OUT / "lobby-atlas.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    return atlas


def contact_sheet():
    im = Image.new("RGB", (1440, 1120), "#100c16")
    d = ImageDraw.Draw(im)
    text(d, (48, 32), "集结前厅 / 原创像素精灵", 32, bold=True)
    text(d, (48, 82), "LOBBY ASSET SHEET   /   01    石门 · 台座 · 信号 · 队员", 16, MUTED)
    d.line((48, 125, 1392, 125), fill="#624e3a", width=2)
    text(d, (48, 145), "01   出发大门  /  96 × 96  /  4 帧", 19, GOLD)
    for i in range(4):
        im.paste(art["gate_{}".format(i)].resize((192, 192), Image.NEAREST), (64 + 248 * i, 189),
                 art["gate_{}".format(i)].resize((192, 192), Image.NEAREST))
        text(d, (78 + 248 * i, 392), "gate_{}  ·  {} ms".format(i, 125), 17, MUTED)
    text(d, (1100, 148), "02   场景道具", 19, GOLD)
    for name, pos, scale in (("flag", (1112, 202), 2), ("console", (1234, 230), 2),
                             ("lantern_0", (1176, 346), 2)):
        sp = art[name]
        sp = sp.resize((sp.width * scale, sp.height * scale), Image.NEAREST)
        im.paste(sp, pos, sp)
    d.line((48, 436, 1392, 436), fill="#624e3a")
    text(d, (48, 455), "03   集结台座  /  48 × 24", 19, GOLD)
    for i, (kind, label) in enumerate((("empty", "空位"), ("joined", "未准备"),
                                      ("ready", "已准备"), ("reconnect", "重连保留"))):
        sp = art["plinth_" + kind].resize((144, 72), Image.NEAREST)
        im.paste(sp, (64 + i * 198, 510), sp)
        text(d, (88 + i * 198, 595), label, 18, MUTED)
    text(d, (902, 455), "04   角色占位  /  32 × 40", 19, GOLD)
    for i, style in enumerate(("coral", "teal", "ochre", "silver")):
        sp = art["actor_" + style + "_0"].resize((96, 120), Image.NEAREST)
        im.paste(sp, (908 + i * 114, 500), sp)
    d.line((48, 657, 1392, 657), fill="#624e3a")
    text(d, (48, 678), "05   状态与工具图标  /  16 × 16  /  文字不烘焙", 19, GOLD)
    kinds = [("host", "房主"), ("ready", "准备"), ("wait", "未准备"), ("ip", "IP"),
             ("steam", "平台连接"), ("lock", "锁定"), ("copy", "复制"), ("invite", "邀请"),
             ("exit", "离开"), ("signal", "连接质量"), ("reconnect_0", "重连"), ("focus", "焦点")]
    for i, (kind, label) in enumerate(kinds):
        x, y = 60 + (i % 6) * 222, 733 + (i // 6) * 130
        sp = art["icon_" + kind].resize((48, 48), Image.NEAREST)
        im.paste(sp, (x, y), sp)
        text(d, (x + 62, y + 8), label, 18, WHITE)
    d.line((48, 1004, 1392, 1004), fill="#624e3a")
    text(d, (48, 1030), "透明 PNG + JSON 切图坐标  ·  Point 采样  ·  整数倍率  ·  无抗锯齿精灵", 18, MUTED)
    text(d, (48, 1064), "全部为本次原创绘制；角色仅作布局占位，正式版读取游戏内已选角色。", 16, MUTED)
    im.save(str(OUT / "lobby-sprites-preview.png"))


def scene(countdown):
    im = Image.new("RGBA", (480, 300), "#1d1626")
    d = ImageDraw.Draw(im)
    rng = random.Random(311690)
    # Deliberately restrained floor texture; no gradients or blurred lighting.
    for row, y in enumerate(range(20, 300, 16)):
        for x in range(-24 if row % 2 else 0, 480, 32):
            color = rng.choice(("#2e2540", "#31283f", "#352b45", "#2b2339"))
            d.rectangle((x + 1, y + 1, x + 30, y + 14), fill=color)
            d.line((x + 2, y + 1, x + 29, y + 1), fill="#44385a")
            if rng.random() < 0.18:
                d.line((x + 12, y + 6, x + 15, y + 8, x + 12, y + 10), fill="#201a2b")
    for y in range(26, 76, 12):
        for x in range(0, 480, 24):
            xx = x - (12 if y % 24 else 0)
            d.rectangle((xx + 1, y + 1, xx + 22, y + 10), fill="#3a2f4d", outline="#201a2b")
            d.line((xx + 2, y + 1, xx + 21, y + 1), fill="#52446a")
    d.rectangle((0, 74, 479, 80), fill="#1d1626")
    d.line((0, 81, 479, 81), fill="#866132", width=2)
    for x in (10, 321):
        d.rectangle((x, 31, x + 17, 111), fill=INK)
        for y in range(33, 103, 14):
            d.rectangle((x + 2, y, x + 15, y + 11), fill="#4a3d60", outline="#241b30")
            d.line((x + 3, y + 1, x + 14, y + 1), fill="#7d6c96")
        d.rectangle((x - 2, 103, x + 20, 109), fill="#5b4c72", outline=INK)
    for x in (59, 261):
        im.alpha_composite(art["flag"], (x, 34))
    for x in (102, 228):
        im.alpha_composite(art["lantern_1"], (x, 59))
    im.alpha_composite(art["gate_0"], (125, 39))
    # Inset runner, intentionally no giant decorative skulls or player cards.
    d.polygon([(151, 123), (195, 123), (248, 263), (96, 263)], fill="#3b2a4f")
    d.line((152, 126, 101, 262), fill="#866132", width=2)
    d.line((194, 126, 243, 262), fill="#866132", width=2)
    for y in range(140, 254, 14):
        d.line((172, y, 174, y + 1), fill="#684a26")
    positions = [(100, 176), (151, 195), (203, 195), (254, 176)]
    for idx, (x, y) in enumerate(positions):
        kind = "ready" if countdown or idx < 2 else ("joined" if idx == 2 else "empty")
        im.alpha_composite(art["plinth_" + kind], (x - 24, y))
        if countdown or idx < 3:
            name = ("coral", "teal", "ochre", "silver")[idx]
            im.alpha_composite(art["actor_" + name + "_0"], (x - 16, y - 27))
    im.alpha_composite(art["console"], (279, 211))
    for x, y in ((24, 173), (314, 146), (47, 234), (300, 264)):
        for k in range(4):
            d.rectangle((x + k * 3, y + (k % 2) * 2, x + k * 3 + 1, y + 3 + (k % 2) * 2),
                        fill="#4a3d60")
    return im.resize((1440, 900), Image.NEAREST)


def paste_icon(im, name, xy, scale=2):
    sp = art["icon_" + name]
    sp = sp.resize((sp.width * scale, sp.height * scale), Image.NEAREST)
    im.alpha_composite(sp, xy)


def mockup(mode, countdown=False):
    im = scene(countdown)
    d = ImageDraw.Draw(im)
    d.rectangle((0, 0, 1439, 112), fill="#130f1a")
    d.line((32, 111, 1407, 111), fill="#836840", width=2)
    text(d, (42, 18), "集结前厅", 34, bold=True)
    text(d, (42, 66), "ENTER THE GUNGEON  /  MULTIPLAYER", 15, MUTED)
    paste_icon(im, "ip" if mode == "IP" else "steam", (830, 37))
    text(d, (875, 35), "IP 直连" if mode == "IP" else "Steam 好友房间", 20)
    text(d, (875, 67), "3 / 4 已加入" if not countdown else "4 / 4 已准备", 15, GREEN if countdown else GOLD)
    paste_icon(im, "exit", (1360, 37))
    # Roster is a fixed sidebar with separators, not nested or repeated cards.
    d.rectangle((1060, 113, 1439, 791), fill="#1a1423")
    d.line((1060, 113, 1060, 791), fill="#836840", width=2)
    text(d, (1092, 137), "队伍", 24, bold=True)
    text(d, (1277, 147), "4 人上限", 15, MUTED)
    members = [("砂糖", "房主 · 你", "已准备", "coral", "ready", "--"),
               ("青苔", "队员", "已准备", "teal", "ready", "42 ms"),
               ("铁皮", "队员", "已准备" if countdown else "选择角色中", "ochre",
                "ready" if countdown else "wait", "68 ms"),
               ("白昼" if countdown else "等待队友", "队员" if countdown else "开放席位",
                "已准备" if countdown else "可邀请加入", "silver",
                "ready" if countdown else "invite", "35 ms" if countdown else "")]
    for i, (name, role, state, style, status, ping) in enumerate(members):
        y = 192 + i * 115
        d.line((1092, y - 9, 1406, y - 9), fill="#382c46")
        if countdown or i != 3:
            sp = art["actor_" + style + "_0"].resize((64, 80), Image.NEAREST)
            im.alpha_composite(sp, (1087, y + 4))
        else:
            paste_icon(im, "invite", (1101, y + 21))
        text(d, (1170, y + 1), name, 22, WHITE if countdown or i != 3 else MUTED, True)
        text(d, (1170, y + 34), role, 14, MUTED)
        if i == 0:
            paste_icon(im, "host", (1378, y + 4), 1)
        paste_icon(im, status, (1171, y + 66), 1)
        text(d, (1196, y + 59), state, 16, GREEN if status == "ready" else MUTED)
        if ping:
            text(d, (1337, y + 38), ping, 13, MUTED)
    d.line((1092, 656, 1406, 656), fill="#382c46")
    text(d, (1092, 675), "普通模式", 18)
    text(d, (1265, 678), "房主设置", 14, MUTED)
    text(d, (1092, 715), "相同角色：允许", 16, MUTED)
    text(d, (1092, 747), "版本与内容：一致", 16, GREEN)
    # Character labels stay below the sprites and outside the feet.
    for x, y, name in ((300, 595, "砂糖"), (453, 652, "青苔"), (609, 652, "铁皮"),
                       (762, 595, "白昼" if countdown else "空位")):
        width = 90
        d.rectangle((x - width // 2, y, x + width // 2, y + 27), fill="#231b2f")
        centered(d, (x, y + 2), name, 16, WHITE if name != "空位" else MUTED)
    if countdown:
        d.rectangle((389, 333, 653, 438), fill="#1a1423", outline="#deb05c", width=2)
        centered(d, (521, 345), "即将出发", 18, BRIGHT)
        centered(d, (521, 367), "3", 44, WHITE, True)
    else:
        d.rectangle((386, 421, 654, 468), fill="#231b2f", outline="#624e3a", width=2)
        centered(d, (520, 430), "等待队员准备", 21)
    d.rectangle((0, 793, 1439, 899), fill="#130f1a")
    d.line((32, 792, 1408, 792), fill="#836840", width=2)
    paste_icon(im, "copy", (42, 824))
    text(d, (87, 815), "192.168.1.8:7777" if mode == "IP" else "Steam 房间 · 仅好友", 19)
    text(d, (87, 847), "实际监听端口 7777" if mode == "IP" else "连接已验证 · 大厅内", 14, MUTED)
    paste_icon(im, "invite" if mode == "Steam" else "signal", (462, 824))
    text(d, (507, 824), "邀请好友" if mode == "Steam" else "连接信息", 19)
    d.rectangle((887, 816, 1061, 875), fill="#684a26", outline="#deb05c", width=2)
    paste_icon(im, "ready", (902, 830))
    text(d, (944, 829), "已准备", 20, GREEN)
    d.rectangle((1080, 816, 1396, 875), fill="#5c2228" if countdown else "#2c2534",
                outline=CORAL if countdown else "#382c46", width=2)
    centered(d, (1238, 831), "取消倒计时" if countdown else "等待全员准备", 20,
             WHITE if countdown else MUTED)
    im.convert("RGB").save(str(OUT / ("lobby-{}-{}.png".format(mode.lower(), "countdown" if countdown else "waiting"))))


def validate():
    atlas = Image.open(str(OUT / "lobby-atlas.png"))
    occupied = []
    for entry in registry:
        x, y, w, h = entry["rect_top_left"]
        assert x >= 2 and y >= 2 and x + w <= atlas.width and y + h <= atlas.height
        crop = atlas.crop((x, y, x + w, y + h))
        assert crop.tobytes() == art[entry["name"]].tobytes()
        alpha = set(crop.getchannel("A").getdata())
        assert alpha == {0, 255}, (entry["name"], alpha)
        for ox, oy, ow, oh in occupied:
            assert x + w <= ox or ox + ow <= x or y + h <= oy or oy + oh <= y
        occupied.append((x, y, w, h))
    print("PASS: {} sprites; atlas 512x256; unique rects; alpha 0/255; crops match.".format(len(registry)))
    print("Output: {}".format(OUT))


def main():
    if not FONT.exists() or not BOLD.exists():
        raise RuntimeError("Microsoft YaHei fonts are required for the Chinese presentation labels.")
    SPRITES.mkdir(parents=True, exist_ok=True)
    for i in range(4):
        put("gate_{}".format(i), gate(i), duration_ms=125)
    for kind in ("empty", "joined", "ready", "reconnect"):
        put("plinth_" + kind, plinth(kind))
    for i in range(4):
        put("lantern_{}".format(i), lantern(i), duration_ms=167)
    put("flag", flag())
    put("console", console())
    for kind in ("host", "ready", "wait", "ip", "steam", "lock", "copy", "invite", "exit", "signal", "focus"):
        put("icon_" + kind, icon(kind), (0.5, 0.5), "ui")
    for i in range(4):
        put("icon_reconnect_{}".format(i), icon("reconnect", i), (0.5, 0.5), "ui", 125)
    for style, color_id in (("coral", 0), ("teal", 1), ("ochre", 2), ("silver", 3)):
        for frame in range(2):
            put("actor_{}_{}".format(style, frame), actor(color_id, frame), (0.5, 0.05), "placeholder", 500)
    pack()
    contact_sheet()
    mockup("Steam", False)
    mockup("IP", False)
    mockup("Steam", True)
    validate()


if __name__ == "__main__":
    main()
