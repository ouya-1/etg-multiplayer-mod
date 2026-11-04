#!/usr/bin/env python3
"""把静态普查判为「不适用」的格批量标进五张 Boss 表现票的矩阵。

只改票面单元格文本（原判据保留、前置 `N` 标记与依据），不改判据、不关票。
依据来源：`docs/current/boss-applicability-survey-20261106.md`。
"""
import io
import json
import os
import sys

sys.stdout.reconfigure(encoding="utf-8")

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIMENSIONS = ["身体动画", "附属对象", "粒子/材质", "灯光/屏幕", "镜头/UI", "音效/音乐"]
ROW_LABELS = {"入场 N1": "N1", "战斗 N2": "N2", "转阶段 N3": "N3",
              "死亡 N4": "N4", "退场 N5": "N5"}

# 每张票的 N 格：(阶段, 维度) -> 一句依据。依据必须落在源码或 prefab 上。
NOT_APPLICABLE = {
    87: {
        ("N1", "附属对象"): "N 不适用：`BossChildSources` 对本 GUID 只返回 countdown 环（`src/EtgMultiplayerBossChildren.cs:208-212`），prefab 层级 7 个节点无第二个可镜像子件",
        ("N1", "灯光/屏幕"): "N 不适用：`MineFlayerRoom01` 的 roomEvents 只有 SEAL/UNSEAL；prefab 层级无 `AdditionalBraveLight`；`AIAnimator.OtherScreenShake` 为空",
        ("N2", "灯光/屏幕"): "N 不适用：房间无暗房动作、层级无灯、`OtherScreenShake` 为空",
        ("N3", "身体动画"): "N 不适用：本体无战斗内阶段转换，`ShellGameState` 只是攻击内状态（`decompiled/MineFlayerShellGameBehavior.cs:273-350`）",
        ("N3", "附属对象"): "N 不适用：铃铛是攻击内状态，不是形态切换",
        ("N3", "粒子/材质"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N3", "灯光/屏幕"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N3", "镜头/UI"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N3", "音效/音乐"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N4", "粒子/材质"): "N 不适用：`requiresTransparency=False`（prefab 内联 JSON 实测），`m_cachedShader` 的写（`:276-282`）与还原（`:377-380`）都在该门下 ⇒ 覆盖材质分支不可达",
        ("N4", "灯光/屏幕"): "N 不适用：`OtherScreenShake=0`、层级无灯、房间无暗房动作",
        ("N5", "灯光/屏幕"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
    },
    91: {
        ("N1", "附属对象"): "N 不适用：prefab 只有本体与 `DemonWallShadow` 两具，层级 25 节点无独立子精灵",
        ("N1", "灯光/屏幕"): "N 不适用：`DemonWallRoom01` 的 roomEvents 只有 SEAL/UNSEAL；`OtherScreenShake` 空；层级无灯",
        ("N2", "灯光/屏幕"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N3", "身体动画"): "N 不适用：`DemonWallController` 只有 `Intro/LockCamera/Dead` 三态（`decompiled/DemonWallController.cs:5-11`），无战斗内形态转换",
        ("N3", "附属对象"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N3", "粒子/材质"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N3", "灯光/屏幕"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N3", "镜头/UI"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N3", "音效/音乐"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N4", "灯光/屏幕"): "N 不适用：无 `AdditionalBraveLight`、`OtherScreenShake` 空、房间无暗房动作",
        ("N5", "灯光/屏幕"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
    },
    93: {
        # baby-dragun 组：它不是独立 Boss，是 AdvancedDraGunIntroDoer 的 IntroDummy 子物件。
        ("baby:N1", "灯光/屏幕"): "N 不适用：baby 不是独立 Boss，层级无灯；房间无暗房动作",
        ("baby:N1", "镜头/UI"): "N 不适用：baby 沿用高级体入场，不生成自己的卡片/血条（高级体 `SkipBossCard=1`）",
        ("baby:N2", "身体动画"): "N 不适用：baby 只是入场替身，入场结束即被销毁，不进入战斗（`decompiled/AdvancedDraGunIntroDoer.cs:49-53`）",
        ("baby:N2", "附属对象"): "N 不适用：无战斗期生命周期",
        ("baby:N2", "粒子/材质"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("baby:N2", "灯光/屏幕"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("baby:N2", "镜头/UI"): "N 不适用：沿用高级体战斗镜头",
        ("baby:N2", "音效/音乐"): "N 不适用：无独立战斗音轨",
        ("baby:N3", "灯光/屏幕"): "N 不适用：无灯；房间无暗房动作",
        ("baby:N3", "镜头/UI"): "N 不适用：沿用高级体 UI 交接",
        ("baby:N4", "身体动画"): "N 不适用：baby 无独立死亡流（`tests/analyze_advanced_dragun.py:37` 亦记为非独立路径）",
        ("baby:N4", "附属对象"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("baby:N4", "粒子/材质"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("baby:N4", "灯光/屏幕"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("baby:N4", "镜头/UI"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("baby:N4", "音效/音乐"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("baby:N5", "粒子/材质"): "N 不适用：baby 无独立粒子源",
        ("baby:N5", "灯光/屏幕"): "N 不适用：无灯；房间无暗房动作",
        ("baby:N5", "镜头/UI"): "N 不适用：沿用高级体",
        ("baby:N5", "音效/音乐"): "N 不适用：随本体",
    },
    94: {
        ("N1", "附属对象"): "N 不适用：prefab 层级 6 节点、`ChildAnimator` 为空，无独立子精灵",
        ("N1", "粒子/材质"): "N 不适用：56 条剪辑里 0 条 `eventVfx`；`OtherVFX` 为空",
        ("N1", "灯光/屏幕"): "N 不适用：`ResourcefulRatRoom01` 的 roomEvents 只有 SEAL/UNSEAL；层级无灯",
        ("N2", "灯光/屏幕"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N3", "粒子/材质"): "N 不适用：56 条剪辑 0 条 `eventVfx`",
        ("N4", "粒子/材质"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
        ("N5", "粒子/材质"): "N 不适用：同 N1（房间无暗房动作 / 无灯 / 无震屏）",
    },
    95: {
        ("N4", "灯光/屏幕"): "N 不适用：prefab 层级 19 节点无 `AdditionalBraveLight`；`MetalGearRatRoom01` 的 roomEvents 只有 SEAL/UNSEAL（`OtherScreenShake` 的 7 条是 `PlayVfx` 驱动的震屏，已在粒子里计）",
    },
}


def is_dimension(cell):
    return any(cell.startswith("**") and d in cell for d in ("身体", "附属", "粒子", "灯光", "镜头", "音效", "U/U", "A/", "C/", "N/N"))


def process(number, tables):
    """tables: 矩阵表段序号列表。第一个是主矩阵；#93 有第二组。"""
    path = os.path.join(ROOT, ".tmp_issues", "i%d.json" % number)
    body = json.load(io.open(path, encoding="utf-8"))["body"]
    lines = body.split("\n")
    changed = 0
    section = None
    group = "main"
    for index, line in enumerate(lines):
        if line.startswith("### "):
            section = line
            group = "baby" if "baby-dragun" in line else "main"
        if not line.startswith("| ") or line.count("|") < 7:
            continue
        cells = line.strip().strip("|").split("|")
        if len(cells) != 7:
            continue
        label = cells[0].strip()
        stage = ROW_LABELS.get(label)
        if stage is None:
            continue
        key_stage = (group + ":" + stage) if group == "baby" else stage
        for offset, dimension in enumerate(DIMENSIONS, start=1):
            rule = NOT_APPLICABLE.get(number, {}).get((key_stage, dimension))
            if rule is None:
                continue
            current = cells[offset].strip()
            if current.startswith("N 不适用"):
                continue
            cells[offset] = " " + rule + "。原判据：" + current + " "
            changed += 1
        lines[index] = "|" + "|".join(cells) + "|"
    return "\n".join(lines), changed


def main():
    total = 0
    for number in (87, 91, 93, 94, 95):
        body, changed = process(number, None)
        io.open(os.path.join(ROOT, ".tmp_issues", "i%d.new.md" % number),
                "w", encoding="utf-8", newline="\n").write(body)
        print("issue %d: %d cells marked" % (number, changed))
        total += changed
    print("total", total)


if __name__ == "__main__":
    main()
