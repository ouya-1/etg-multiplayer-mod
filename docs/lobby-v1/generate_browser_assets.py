"""Original public-room browser art, separate from the in-room sprite atlas."""

import json
from pathlib import Path

from PIL import Image, ImageDraw

import generate_assets as base


ROOT = Path(__file__).resolve().parent
OUT = ROOT / "assets"
PARTS = OUT / "browser-sprites"
ART = {}
# 与 generate_assets.py 顶部同一套「黄铜与暗紫」令牌（UiTheme.*），两处必须一起改。
INK = "#0c0a11"      # UiTheme.Backdrop
WHITE = "#f3ead6"    # UiTheme.Ink
MUTED = "#b2a5b8"    # UiTheme.Muted
GREEN = "#7ece96"    # UiTheme.Mint：只表示「已准备/成功/一致」
CORAL = "#d85454"    # UiTheme.Crimson：只表示危险/失败/不兼容
GOLD = "#deb05c"     # UiTheme.Brass：主操作、选中、装饰
BRIGHT = "#f7d68c"   # UiTheme.BrassBright
BLUE = "#7aaae0"     # UiTheme.Sky：中性信息


def glyph(name, frame=0):
    im = base.image(16, 16)
    d = ImageDraw.Draw(im)
    if name == "search":
        d.rectangle((2, 2, 9, 9), outline=WHITE, width=2)
        d.line((9, 9, 14, 14), fill=WHITE, width=2)
    elif name == "refresh":
        d.line((12, 4, 9, 2, 4, 2, 2, 5, 2, 9), fill=WHITE, width=2)
        d.line((3, 11, 6, 13, 11, 13, 13, 10, 13, 6), fill=WHITE, width=2)
        d.polygon([(8, 4), (13, 4), (13, 0)], fill=GOLD)
        d.polygon([(6, 11), (1, 11), (1, 15)], fill=GOLD)
    elif name == "public":
        d.rectangle((3, 1, 12, 14), outline=BLUE)
        d.line((1, 4, 1, 11, 3, 13), fill=BLUE)
        d.line((14, 4, 14, 11, 12, 13), fill=BLUE)
        d.line((1, 7, 14, 7), fill=BLUE)
        d.line((7, 1, 5, 5, 5, 10, 7, 14), fill=BLUE)
        d.line((8, 1, 10, 5, 10, 10, 8, 14), fill=BLUE)
    elif name == "friends":
        d.rectangle((3, 2, 6, 6), fill=GOLD)
        d.rectangle((9, 3, 12, 7), fill=GOLD)
        d.polygon([(1, 12), (2, 8), (7, 8), (9, 12)], fill=GOLD)
        d.polygon([(8, 13), (9, 9), (13, 9), (15, 13)], fill="#a67c37")
    elif name == "waiting":
        d.rectangle((2, 2, 13, 13), outline=GREEN, width=2)
        d.line((8, 4, 8, 8, 11, 8), fill=WHITE)
    elif name == "full":
        for x in (1, 6, 11):
            d.rectangle((x, 3, x + 2, 6), fill=GOLD)
            d.rectangle((x, 8, x + 2, 12), fill=GOLD)
    elif name == "version":
        d.polygon([(8, 1), (15, 14), (1, 14)], fill=CORAL)
        d.rectangle((7, 5, 8, 9), fill=INK)
        d.rectangle((7, 11, 8, 12), fill=INK)
    elif name == "create":
        d.rectangle((2, 3, 13, 13), outline=WHITE)
        d.rectangle((5, 1, 10, 3), fill=WHITE)
        d.line((4, 8, 11, 8), fill=BRIGHT, width=2)
        d.line((8, 5, 8, 11), fill=BRIGHT, width=2)
    elif name == "join":
        d.rectangle((9, 2, 14, 13), outline=WHITE)
        d.line((1, 8, 10, 8), fill=BRIGHT, width=2)
        d.line((6, 4, 10, 8, 6, 12), fill=BRIGHT, width=2)
    elif name == "back":
        d.line((13, 8, 2, 8), fill=WHITE, width=2)
        d.line((6, 3, 1, 8, 6, 13), fill=WHITE, width=2)
    elif name == "sort":
        d.polygon([(2, 6), (5, 2), (8, 6)], fill=WHITE)
        d.line((5, 5, 5, 13), fill=WHITE, width=2)
        d.line((10, 3, 10, 11), fill=MUTED, width=2)
        d.polygon([(7, 9), (10, 13), (13, 9)], fill=MUTED)
    elif name == "check_off":
        d.rectangle((2, 2, 13, 13), outline=MUTED)
    elif name == "check_on":
        d.rectangle((2, 2, 13, 13), outline=GOLD)
        d.line((4, 7, 7, 10, 12, 4), fill=GOLD, width=2)
    elif name == "close":
        d.line((3, 3, 12, 12), fill=WHITE, width=2)
        d.line((3, 12, 12, 3), fill=WHITE, width=2)
    elif name == "chevron":
        d.line((3, 6, 7, 10, 11, 6), fill=MUTED, width=2)
    elif name == "busy":
        return base.icon("reconnect", frame)
    return im


def stamp(name, state):
    im = base.image(48, 48)
    d = ImageDraw.Draw(im)
    d.polygon([(4, 10), (13, 4), (34, 4), (43, 10), (43, 36), (34, 44), (13, 44), (4, 36)],
              fill=INK)
    d.polygon([(6, 11), (14, 6), (33, 6), (41, 11), (41, 35), (33, 41), (14, 41), (6, 35)],
              fill="#3d3150")
    d.line((8, 12, 15, 8, 32, 8, 39, 12), fill="#7d6c96", width=2)
    d.rectangle((12, 13, 35, 34), fill="#1a1423", outline="#5b4c72")
    icon = ART["browser_" + state]
    im.alpha_composite(icon, (16, 16))
    d.rectangle((19, 37, 28, 38), fill=GOLD if state != "version" else CORAL)
    return im


def make_art():
    for name in ("search", "refresh", "public", "friends", "waiting", "full", "version",
                 "create", "join", "back", "sort", "check_off", "check_on", "close", "chevron"):
        ART["browser_" + name] = glyph(name)
    for n in range(4):
        ART["browser_busy_" + str(n)] = glyph("busy", n)
    for name, state in (("empty", "search"), ("error", "version"), ("joining", "join")):
        ART["browser_stamp_" + name] = stamp(name, state)
    # 行状态与 UiTheme 一一对应：默认 Surface / 悬停 SurfaceHover / 选中 SurfaceRaised + 黄铜左侧条 / 禁用 Disabled。
    for name, fill, color in (("normal", "#1a1423", "#382c46"), ("hover", "#30253f", "#624e3a"),
                              ("selected", "#231b2f", GOLD), ("disabled", "#2c2534", "#382c46")):
        im = base.image(24, 24)
        d = ImageDraw.Draw(im)
        d.rectangle((1, 1, 22, 22), fill=fill, outline=color)
        if name == "selected":
            d.rectangle((1, 1, 3, 22), fill=GOLD)
        ART["browser_row_" + name] = im
    atlas = base.image(256, 192)
    entries = []
    x = y = row_h = 0
    PARTS.mkdir(parents=True, exist_ok=True)
    for name, im in ART.items():
        if x + im.width + 4 > atlas.width:
            x, y, row_h = 0, y + row_h + 4, 0
        px, py = x + 2, y + 2
        assert py + im.height + 2 <= atlas.height
        atlas.alpha_composite(im, (px, py))
        im.save(str(PARTS / (name + ".png")))
        entry = {
            "name": name, "rect_top_left": [px, py, im.width, im.height],
            "rect_unity_bottom_left": [px, atlas.height - py - im.height, im.width, im.height],
            "pivot": [0.5, 0.5], "duration_ms": 125 if "_busy_" in name else 0,
        }
        if "_row_" in name:
            entry["nine_slice_lbrt"] = [4, 4, 4, 4]
        entries.append(entry)
        x += im.width + 4
        row_h = max(row_h, im.height)
    atlas.save(str(OUT / "browser-atlas.png"))
    metadata = {"schema": 1, "atlas": "browser-atlas.png", "size": list(atlas.size),
                "source": "Original pixel drawings; no existing image inputs.",
                "padding_each_side": 2, "filter": "Point", "mipmaps": False,
                "sprites": entries,
                "animations": {"busy": {"frames": ["browser_busy_" + str(i) for i in range(4)],
                                       "fps": 8, "loop": True}}}
    (OUT / "browser-atlas.json").write_text(json.dumps(metadata, indent=2), encoding="utf-8")
    return atlas, entries


def paste(im, name, xy, scale=2):
    sp = ART["browser_" + name]
    sp = sp.resize((sp.width * scale, sp.height * scale), Image.NEAREST)
    im.alpha_composite(sp, xy)


def checkbox(im, x, y, label, on=True):
    paste(im, "check_on" if on else "check_off", (x, y), 1)
    base.text(ImageDraw.Draw(im), (x + 25, y - 5), label, 17)


def button(im, box, label, glyph_name, active=True):
    d = ImageDraw.Draw(im)
    x, y, r, b = box
    d.rectangle(box, fill="#684a26" if active else "#2c2534",
                outline="#deb05c" if active else "#382c46", width=2)
    paste(im, glyph_name, (x + 14, y + 12), 2)
    base.centered(d, ((x + r) // 2 + 13, y + 14), label, 19, WHITE if active else MUTED)


def browser():
    im = Image.new("RGBA", (1440, 900), "#1a1423")
    d = ImageDraw.Draw(im)
    # Full-width structural bands, with pixel ornaments rather than floating cards.
    d.rectangle((0, 0, 1439, 111), fill="#130f1a")
    base.text(d, (42, 20), "联机大厅", 34, WHITE, True)
    base.text(d, (43, 69), "ENTER THE GUNGEON  /  ROOM BROWSER", 14, MUTED)
    paste(im, "public", (765, 41))
    base.text(d, (810, 41), "Steam · 在线", 18, GREEN)
    button(im, (1028, 27, 1250, 84), "创建房间", "create")
    paste(im, "back", (1360, 40))
    d.line((32, 111, 1408, 111), fill="#836840")
    for name, x, active in (("公开房间", 45, True), ("好友房间", 215, False), ("IP 直连", 385, False)):
        base.text(d, (x, 135), name, 21, WHITE if active else MUTED, active)
        if active:
            d.line((x, 177, x + 130, 177), fill=GOLD, width=3)
    d.rectangle((44, 203, 524, 252), fill="#0c0a11", outline="#624e3a")
    paste(im, "search", (59, 212), 2)
    base.text(d, (104, 215), "搜索房间名称", 18, MUTED)
    checkbox(im, 565, 222, "仅可加入", True)
    checkbox(im, 719, 222, "仅兼容版本", True)
    d.rectangle((919, 203, 1129, 252), outline="#624e3a")
    base.text(d, (935, 215), "范围：全球", 18)
    paste(im, "chevron", (1100, 222), 1)
    paste(im, "refresh", (1180, 212), 2)
    base.text(d, (1228, 214), "刷新", 18)
    base.text(d, (44, 272), "本次返回 12 间 · 匹配 8 间", 15, MUTED)
    base.text(d, (1100, 272), "上次刷新：刚刚", 15, MUTED)
    d.line((43, 308, 1397, 308), fill="#836840")
    d.rectangle((1050, 309, 1439, 785), fill="#130f1a")
    d.line((1050, 309, 1050, 785), fill="#836840")
    columns = [(91, "房间"), (504, "人数"), (625, "模式"), (768, "版本"), (893, "状态")]
    for x, label in columns:
        base.text(d, (x, 323), label, 16, MUTED)
    paste(im, "sort", (550, 329), 1)
    rows = [
        ("下班进地牢", "砂糖", "3 / 4", "普通", "一致", "等待中"),
        ("新手慢慢来", "青苔", "1 / 4", "普通", "一致", "等待中"),
        ("再来一局", "白昼", "2 / 4", "普通", "一致", "等待中"),
        ("弹壳收集队", "铁皮", "2 / 4", "普通", "一致", "等待中"),
        ("周末集结", "夜航", "3 / 4", "普通", "一致", "等待中"),
    ]
    for i, row in enumerate(rows):
        y = 361 + i * 80
        if i == 0:
            d.rectangle((43, y, 1027, y + 76), fill="#231b2f")
            d.rectangle((43, y, 46, y + 76), fill=GOLD)
        else:
            d.line((43, y + 77, 1027, y + 77), fill="#382c46")
        paste(im, "public", (58, y + 26), 1)
        base.text(d, (92, y + 9), row[0], 23, WHITE, i == 0)
        base.text(d, (94, y + 44), "房主 · " + row[1], 14, MUTED)
        for x, value in zip((505, 626, 769, 921), row[2:]):
            base.text(d, (x, y + 27), value, 18, GREEN if x >= 769 else WHITE)
        paste(im, "waiting", (895, y + 32), 1)
    base.text(d, (1080, 333), "房间详情", 22, WHITE, True)
    gate = base.gate(0).resize((144, 144), Image.NEAREST)
    im.alpha_composite(gate, (1180, 378))
    base.text(d, (1082, 542), "下班进地牢", 25, WHITE, True)
    for y, label, value in ((591, "房主", "砂糖"), (630, "可见性", "公开"),
                            (669, "内容校验", "一致"), (708, "当前人数", "3 / 4")):
        base.text(d, (1082, y), label, 17, MUTED)
        base.text(d, (1253, y), value, 17, GREEN if y == 669 else WHITE)
    base.text(d, (44, 756), "显示 1–5 / 8", 15, MUTED)
    paste(im, "chevron", (990, 760), 1)
    d.rectangle((0, 787, 1439, 899), fill="#130f1a")
    d.line((32, 787, 1408, 787), fill="#836840")
    button(im, (44, 815, 313, 872), "房间号加入", "join")
    base.text(d, (379, 832), "STEAM  /  公开队伍", 16, MUTED)
    button(im, (1077, 815, 1397, 872), "加入房间", "join")
    im.convert("RGB").save(str(OUT / "browser-public-rooms.png"))
    return im


def board():
    im = Image.new("RGBA", (1440, 1110), "#100c16")
    d = ImageDraw.Draw(im)
    base.text(d, (48, 30), "公开房间大厅 / 原创像素精灵", 32, WHITE, True)
    base.text(d, (49, 79), "ROOM BROWSER ASSETS  /  02", 16, MUTED)
    d.line((48, 119, 1392, 119), fill="#836840")
    labels = [
        ("search", "搜索"), ("refresh", "刷新"), ("public", "公开"),
        ("friends", "好友"), ("waiting", "等待中"), ("full", "满员"),
        ("version", "不兼容"), ("create", "创建"), ("join", "加入"),
        ("back", "返回"), ("sort", "排序"), ("close", "关闭"),
        ("check_off", "未勾选"), ("check_on", "已勾选"), ("chevron", "下拉"),
    ]
    base.text(d, (48, 145), "01   工具与状态 / 16 × 16", 20, GOLD)
    for i, (name, label) in enumerate(labels):
        x, y = 65 + (i % 5) * 272, 206 + (i // 5) * 113
        paste(im, name, (x, y), 3)
        base.text(d, (x + 70, y + 10), label, 20)
    d.line((48, 542, 1392, 542), fill="#836840")
    base.text(d, (48, 568), "02   查询中 / 4 帧 · 8 fps", 20, GOLD)
    for i in range(4):
        paste(im, "busy_" + str(i), (80 + 130 * i, 624), 3)
    base.text(d, (733, 568), "03   行状态 / 24 × 24 · 九宫格", 20, GOLD)
    for i, (name, label) in enumerate((("normal", "默认"), ("hover", "悬停"),
                                      ("selected", "选中"), ("disabled", "不可用"))):
        paste(im, "row_" + name, (751 + 161 * i, 621), 3)
        base.text(d, (754 + 161 * i, 708), label, 16, MUTED)
    d.line((48, 751, 1392, 751), fill="#836840")
    base.text(d, (48, 777), "04   空状态图章 / 48 × 48", 20, GOLD)
    for i, (name, label) in enumerate((("empty", "暂无房间"), ("error", "查询失败"), ("joining", "加入中"))):
        paste(im, "stamp_" + name, (76 + 418 * i, 829), 2)
        base.text(d, (194 + 418 * i, 864), label, 21)
    base.text(d, (48, 1020), "26 张独立透明 PNG + 256 × 192 图集 + JSON 坐标 / 不复用旧四竖卡素材", 18, MUTED)
    base.text(d, (48, 1055), "房名、人数、版本、错误信息由 UI 实时绘制；图集不烘焙任何文字。", 16, MUTED)
    im.convert("RGB").save(str(OUT / "browser-sprites-preview.png"))


def states():
    im = Image.new("RGBA", (1440, 1000), "#100c16")
    d = ImageDraw.Draw(im)
    base.text(d, (48, 30), "公开房间大厅 / 状态设计", 32, WHITE, True)
    examples = [("empty", "暂无可加入的房间", "扩大搜索范围", "创建房间"),
                ("error", "房间列表查询失败", "上次结果 · 2 分钟前", "重新查询"),
                ("joining", "正在加入：下班进地牢", "正在验证房间与版本", "取消加入")]
    for i, (name, heading, detail, action) in enumerate(examples):
        y = 117 + i * 274
        d.line((48, y, 1392, y), fill="#836840")
        paste(im, "stamp_" + name, (80, y + 59), 3)
        base.text(d, (280, y + 61), heading, 28, WHITE, True)
        base.text(d, (282, y + 113), detail, 18, MUTED)
        button(im, (1074, y + 83, 1368, y + 140), action,
               "create" if name == "empty" else "refresh" if name == "error" else "close")
    base.text(d, (48, 951), "所有内容为设计示例，不表示当前存在真实在线房间。", 16, MUTED)
    im.convert("RGB").save(str(OUT / "browser-states.png"))


def create_room():
    im = Image.new("RGBA", (1440, 900), "#1a1423")
    d = ImageDraw.Draw(im)
    d.rectangle((0, 0, 1439, 111), fill="#130f1a")
    base.text(d, (44, 26), "创建 Steam 房间", 32, WHITE, True)
    base.text(d, (45, 72), "ENTER THE GUNGEON  /  HOST A ROOM", 14, MUTED)
    paste(im, "back", (1360, 40))
    d.line((32, 111, 1408, 111), fill="#836840")
    base.text(d, (76, 163), "房间名称", 20, MUTED)
    d.rectangle((76, 208, 855, 272), fill="#0c0a11", outline="#624e3a", width=2)
    base.text(d, (99, 224), "下班进地牢", 25)
    base.text(d, (76, 324), "房间可见性", 20, MUTED)
    # Neither option is preselected: creation requires an explicit choice.
    for x, name, symbol in ((76, "公开", "public"), (470, "仅好友可见", "friends")):
        d.rectangle((x, 374, x + 384, 463), fill="#231b2f", outline="#624e3a", width=2)
        paste(im, symbol, (x + 23, 402))
        base.text(d, (x + 76, 403), name, 24)
        d.ellipse((x + 338, 407, x + 356, 425), outline=MUTED, width=2)
    base.text(d, (76, 489), "请选择房间可见性", 17, GOLD)
    d.line((76, 545, 855, 545), fill="#836840")
    base.text(d, (76, 579), "人数上限", 20, MUTED)
    base.text(d, (427, 579), "4 人", 20)
    base.text(d, (76, 634), "游戏模式", 20, MUTED)
    base.text(d, (427, 634), "普通", 20)
    base.text(d, (76, 689), "版本与内容", 20, MUTED)
    base.text(d, (427, 689), "创建后校验", 20, BLUE)
    d.line((935, 145, 935, 747), fill="#836840")
    gate = base.gate(0).resize((288, 288), Image.NEAREST)
    im.alpha_composite(gate, (1023, 230))
    base.centered(d, (1167, 564), "集结前厅", 27, WHITE, True)
    base.centered(d, (1167, 614), "STEAM  /  4 PLAYERS", 16, MUTED)
    d.rectangle((0, 787, 1439, 899), fill="#130f1a")
    d.line((32, 787, 1408, 787), fill="#836840")
    button(im, (76, 815, 294, 872), "取消", "back")
    button(im, (1077, 815, 1397, 872), "创建房间", "create", False)
    im.convert("RGB").save(str(OUT / "browser-create-room.png"))


def validate(atlas, entries):
    occupied = []
    for entry in entries:
        name = entry["name"]
        x, y, w, h = entry["rect_top_left"]
        assert atlas.crop((x, y, x + w, y + h)).tobytes() == ART[name].tobytes()
        assert set(ART[name].getchannel("A").getdata()) == {0, 255}
        for ox, oy, ow, oh in occupied:
            assert x + w <= ox or ox + ow <= x or y + h <= oy or oy + oh <= y
        occupied.append((x, y, w, h))
    assert len(entries) == 26
    print("PASS: 26 browser sprites; 256x192 atlas; alpha/crops/non-overlap verified.")


if __name__ == "__main__":
    atlas, entries = make_art()
    browser()
    board()
    states()
    create_room()
    validate(atlas, entries)
