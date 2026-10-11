"""Build report figures from archived gameplay captures, without running EtG."""

from pathlib import Path
import hashlib
import json
import math

from PIL import Image, ImageDraw, ImageFont


HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
OUT = HERE / "images"
OUT.mkdir(exist_ok=True)
FONT = Path("C:/Windows/Fonts/msyh.ttc")
BOLD = Path("C:/Windows/Fonts/msyhbd.ttc")
BG = "#F5F7F8"
INK = "#20272B"
MUTED = "#58676E"
GREEN = "#177B61"
BLUE = "#267AAF"
RED = "#B24C61"
records = []


def font(size, bold=False):
    return ImageFont.truetype(str(BOLD if bold else FONT), size)


def label(draw, xy, text, size=25, color=INK, bold=False):
    draw.text(xy, text, font=font(size, bold), fill=color)


def lines(draw, xy, text, size=24, color=INK, gap=14):
    x, y = xy
    for line in text.split("\n"):
        label(draw, (x, y), line, size, color)
        y += size + gap


def panel(draw, box, title, body, accent=GREEN):
    x0, y0, x1, y1 = box
    draw.rounded_rectangle(box, radius=8, fill="white", outline="#CCD5D9", width=2)
    draw.rectangle((x0, y0, x0 + 7, y1), fill=accent)
    label(draw, (x0 + 25, y0 + 20), title, 29, accent, True)
    lines(draw, (x0 + 25, y0 + 70), body)


def arrow(draw, start, end, color=MUTED, width=4):
    draw.line((start, end), fill=color, width=width)
    theta = math.atan2(end[1] - start[1], end[0] - start[0])
    points = [end]
    for delta in (-0.48, 0.48):
        points.append((end[0] - 17 * math.cos(theta + delta),
                       end[1] - 17 * math.sin(theta + delta)))
    draw.polygon(points, fill=color)


def save_generated(name, image, note):
    target = OUT / name
    image.save(target, optimize=True)
    records.append({"output": name, "kind": "code-derived diagram", "note": note})


def archive_image(source, name, crop=None):
    original = ROOT / source
    with Image.open(original) as image:
        image = image.convert("RGB")
        if crop is not None:
            image = image.crop(crop)
        image.save(OUT / name, optimize=True)
    records.append({
        "output": name, "kind": "archived gameplay capture",
        "source": str(original), "crop": crop,
        "source_sha256": hashlib.sha256(original.read_bytes()).hexdigest(),
    })


archive_image("dist/promo/release-20260926/four-view-check.png", "01-four-player-combat.png")
archive_image("build/four-player/20260925-234843-075/A/lobby-browser-rows.png",
              "02-room-browser.png", (160, 90, 1120, 630))
archive_image("build/four-player/20260925-234843-075/A/foyer-wait-three.png",
              "03-foyer-assembly.png", (160, 90, 1120, 630))
archive_image("build/four-player/20260925-223054-390/B/ammoconda-grown-stable.png",
              "04-boss-body.png")
archive_image("build/four-player/20260925-194321-544/A/victory-team-settlement.png",
              "05-team-settlement.png")

image = Image.new("RGB", (1520, 1010), BG)
d = ImageDraw.Draw(image)
label(d, (55, 35), "一名主机 + 三名客户端：按对象分配权威", 38, INK, True)
label(d, (55, 96), "代码结构示意，不是实测网络拓扑截图", 23, MUTED)
panel(d, (55, 155, 690, 440), "HOST / 主机",
      "原生地图生成、敌人 AI 与敌方弹幕\n敌人生命、命中裁决、掉落与共享收入\n救援、集合、换层及全队结算\n同时运行主机自己的玩家与本地视角")
panel(d, (865, 155, 1465, 440), "CLIENT × 3 / 每端各一名玩家",
      "本地输入、移动、武器与自身受击\n向主机报告动作、命中和交互请求\n接收世界状态，重建敌人与队友表现\n保留各自镜头、库存和钱包", BLUE)
arrow(d, (855, 225), (700, 225), BLUE)
label(d, (724, 182), "请求 / 上报", 19, BLUE)
arrow(d, (700, 355), (855, 355), GREEN)
label(d, (724, 310), "状态 / 裁决", 19, GREEN)
label(d, (55, 475), "传输与一致性", 29, INK, True)
panel(d, (55, 535, 495, 725), "UDP 直连", "默认端口 7777\n客户端只连接主机\n主机需要网络可达")
panel(d, (535, 535, 975, 725), "Steam Legacy P2P", "当前默认 Steam 后端\n房间发现、邀请与成员绑定\n复用同一套游戏会话", BLUE)
panel(d, (1015, 535, 1465, 725), "Steam Sockets（实验）",
      "显式选择 + 自有 native 桥\n四类传输 lane、背压与回执\n尚无游戏内四端验收", RED)
d.line((55, 785, 1465, 785), fill="#CCD5D9", width=2)
lines(d, (55, 810),
      "共同约束：会话 / 楼层 / 身份隔离，序号去重，可靠重传，快照重组与终态清理。\n"
      "表现副本不重复运行完整玩法；矿车运动由驾驶者本端模拟，主机管理乘员与转发。\n"
      "因此，这是主机统筹的混合权威模型，并非所有逻辑都只在主机执行。", 25)
save_generated("06-authority-architecture.png", image,
               "Derived from Mod, Transport, Protocol, Combat, Vitals, MineCart and Steam modules.")

image = Image.new("RGB", (1520, 800), BG)
d = ImageDraw.Draw(image)
label(d, (55, 35), "掉落不是一份大家抢：先个人分配，再主动分享", 36, INK, True)
label(d, (55, 94), "世界装备与 Boss 装备的个人奖励路径；不代表所有商店及特殊奖励入口", 23, MUTED)
panel(d, (55, 175, 430, 415), "1  主机生成奖励",
      "主机保留原生装备结果\n其他槽位独立抽同类装备\n品质围绕原档位浮动")
panel(d, (565, 175, 940, 415), "2  私人份额",
      "拥有者可见、可领取\n同一奖励重发不重新抽取\n晚加入有模板补发")
panel(d, (1075, 175, 1465, 415), "3  按 F 主动共享",
      "靠近自己的地面掉落物\n转成全队可见的同一件物品\n主机裁决，最终只领取一次", BLUE)
arrow(d, (445, 290), (550, 290))
arrow(d, (955, 290), (1060, 290))
panel(d, (55, 490, 730, 705), "装备状态随物品走",
      "枪械弹药 / 弹匣、主动道具冷却 / 次数\n不会把分享变成凭空生成另一套库存\n候选不足允许重复，不能保证四份一定不同")
panel(d, (785, 490, 1465, 705), "例外与独立经济",
      "消耗品与 Master Round 不走普通装备重抽\n金币：一人收集，全队分别获得收入\n商店扣款仍由各人钱包承担", BLUE)
save_generated("07-personal-loot-flow.png", image,
               "Derived from WorldLoot.RollPersonalRewardState, Sharing and Currency.")

image = Image.new("RGB", (1960, 1270), BG)
d = ImageDraw.Draw(image)
label(d, (25, 12), "协议 79 历史回归：第五层 Forge 的四端截图", 34, INK, True)
label(d, (25, 60), "不同玩家与视角；截图只展示场景，布局一致性结论来自该轮检查记录", 23, MUTED)
run = "build/real-play-20260927-202958-352"
for index, role in enumerate("ABCD"):
    path = ROOT / run / role / "floor5.png"
    with Image.open(path) as frame:
        frame = frame.convert("RGB")
        if frame.size == (1280, 720):
            frame = frame.crop((160, 90, 1120, 630))
        frame.thumbnail((950, 520), Image.Resampling.LANCZOS)
        x = 20 + (index % 2) * 975
        y = 112 + (index // 2) * 576
        label(d, (x, y), f"{role} / {'HOST' if index == 0 else 'CLIENT'}", 21, GREEN, True)
        image.paste(frame, (x, y + 30))
    records.append({"output": "08-forge-four-view.png", "kind": "montage source",
                    "source": str(path), "source_sha256": hashlib.sha256(path.read_bytes()).hexdigest()})
image.save(OUT / "08-forge-four-view.png", optimize=True)

for record in records:
    target = OUT / record["output"]
    record["output_sha256"] = hashlib.sha256(target.read_bytes()).hexdigest()
    with Image.open(target) as image:
        record["output_size"] = list(image.size)
(HERE / "image-provenance.json").write_text(
    json.dumps(records, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Built {len(set(r['output'] for r in records))} figures in {OUT}")
