#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""只读：核对 `Pilot_Ship_Collection` 的调色板索引图与调色板。

用途：为「`atlas0_pmap` 是调色板索引图、R 通道即 `_PaletteTex` 的索引」
这一结论提供**可从仓库复现**的证据。此前该结论只有一次性脚本的输出
（`local/_shipatlas/`，未入库），独立核验无法复核（2026-11-08 指出）。

不启动游戏、不改资源。只读 UnityPy。

判据（三条同时成立才说明是索引图而非红色美术图）：
  1. `_MainTex` 的 G/B 通道**恒为 0**，只有 R 变化；
  2. R 值 `>> 4` 落在调色板**有数据的列**上；
  3. R 值 `& 15` 覆盖调色板的行范围。
纯红美术图只满足 1（G/B 也是 0），不满足 2/3 的列/行对应关系。

用法：
    python tools/inspect_pilot_ship_palette.py [--bundle <path>] [--json <out>]

退出码：0 = 三条判据全部成立；1 = 有判据不成立（逐条打印）。
"""
import argparse
import json
import os
import sys

sys.stdout.reconfigure(encoding="utf-8")

def _find_bundle():
    """从本文件所在目录逐级向上找游戏安装目录下的资源。

    本仓可能在主检出（`multiplayer_mod/`）里，也可能在
    `multiplayer_mod/.claude/worktrees/<name>/` 下，两者到游戏根
    的层数不同，所以逐级探测而不是写死相对路径。
    """
    here = os.path.dirname(os.path.abspath(__file__))
    while True:
        candidate = os.path.join(here, "EtG_Data", "StreamingAssets",
                                 "Assets", "shared_auto_002")
        if os.path.exists(candidate):
            return candidate
        parent = os.path.dirname(here)
        if parent == here:
            break
        here = parent
    raise SystemExit(
        "找不到游戏资源目录（EtG_Data/StreamingAssets/Assets/shared_auto_002）；"
        "请用 --bundle 显式指定")


DEFAULT_BUNDLE = _find_bundle()

COLLECTION = "Pilot_Ship_Collection"
# 用来抽样的帧：idle_e 的第 0 帧（spriteId 13）。
SAMPLE_SPRITE_ID = 13


def pid_of(value):
    if isinstance(value, dict):
        return value.get("m_PathID")
    return getattr(value, "m_PathID", None)


def first_name(pair):
    """UnityPy 的 KeyValuePair 在不同版本里是 tuple / dict / 对象三种形状。"""
    if isinstance(pair, tuple):
        return pair[0]
    if isinstance(pair, dict):
        return (pair.get("first") or {}).get("name")
    key = getattr(pair, "first", None)
    if isinstance(key, str):
        return key
    return getattr(key, "name", None)


def second_value(pair):
    if isinstance(pair, tuple):
        return pair[1]
    if isinstance(pair, dict):
        return pair.get("second")
    return getattr(pair, "second", None)


def inspect(bundle):
    import UnityPy

    env = UnityPy.load(bundle)
    objects = {r.path_id: r for r in env.objects}

    collection_pid = None
    for pid, reader in objects.items():
        if reader.type.name != "MonoBehaviour":
            continue
        try:
            tree = reader.read_typetree()
        except Exception:
            continue
        if isinstance(tree, dict) and tree.get("spriteCollectionName") == COLLECTION:
            collection_pid = pid
            break
    if collection_pid is None:
        raise SystemExit("collection %s not found in %s" % (COLLECTION, bundle))

    collection = objects[collection_pid].read_typetree()
    materials = collection.get("materials") or []
    material_pid = pid_of(materials[0]) if materials else None

    report = {
        "bundle": os.path.abspath(bundle),
        "collection": COLLECTION,
        "collectionPathId": collection_pid,
        "needMaterialInstance": collection.get("needMaterialInstance"),
        "spriteDefinitions": len(collection.get("spriteDefinitions") or []),
        "material": None,
        "mainTexture": None,
        "paletteTexture": None,
    }

    main_tex_pid = palette_tex_pid = None
    if material_pid is not None and material_pid in objects:
        material_tree = objects[material_pid].read_typetree()
        saved = material_tree.get("m_SavedProperties") or {}
        report["material"] = {
            "pathId": material_pid,
            "name": material_tree.get("m_Name"),
            "shaderPathId": pid_of(material_tree.get("m_Shader")),
        }
        for pair in saved.get("m_TexEnvs") or []:
            name = first_name(pair)
            value = second_value(pair) or {}
            texture = value.get("m_Texture") if isinstance(value, dict) else None
            texture_pid = pid_of(texture)
            if name == "_MainTex":
                main_tex_pid = texture_pid
            elif name == "_PaletteTex":
                palette_tex_pid = texture_pid

    def texture_info(pid, tag):
        if pid is None or pid not in objects:
            return None
        reader = objects[pid]
        tree = reader.read_typetree()
        info = {
            "pathId": pid,
            "name": tree.get("m_Name"),
            "width": tree.get("m_Width"),
            "height": tree.get("m_Height"),
            "format": tree.get("m_TextureFormat"),
        }
        if tag == "main":
            try:
                image = reader.read().image.convert("RGBA")
                pixels = list(image.getdata())
                info["distinctR"] = sorted({p[0] for p in pixels})
                info["distinctG"] = sorted({p[1] for p in pixels})
                info["distinctB"] = sorted({p[2] for p in pixels})
                info["distinctA"] = sorted({p[3] for p in pixels})
                # 2026-11-08（独立核验提出的分支）：图里有 alpha=0 的 texel，
                # 那些 texel 永远不会以可见颜色被采样。所以「引用了调色板的空槽」
                # 只有在**该 R 值出现在 alpha>0 的像素上**时才是真失配。
                # 这里把可见像素的 R 单独列出来，判据用这一份而不是全部 R。
                visible = [p for p in pixels if p[3] > 0]
                info["visiblePixelCount"] = len(visible)
                info["distinctRVisible"] = sorted({p[0] for p in visible})
                info["distinctRTransparent"] = sorted({p[0] for p in pixels if p[3] == 0})
            except Exception as error:  # 资源读不出来时如实记，不伪造读数
                info["imageError"] = str(error)
        elif tag == "palette":
            try:
                image = reader.read().image.convert("RGBA")
                columns = {}
                cells = []
                for x in range(image.width):
                    count = 0
                    for y in range(image.height):
                        if image.getpixel((x, y))[3] > 0:
                            count += 1
                            cells.append([x, y])
                    if count:
                        columns[x] = count
                info["nonEmptyColumns"] = columns
                # 逐格非空清单：判据要核对「被引用的 (列,行) 那一格是否真的有颜色」，
                # 光有列计数分不出列里的哪几行是空的。
                info["nonEmptyCells"] = cells
            except Exception as error:
                info["imageError"] = str(error)
        return info

    report["mainTexture"] = texture_info(main_tex_pid, "main")
    report["paletteTexture"] = texture_info(palette_tex_pid, "palette")

    # 判据 1：G/B 恒为 0
    main = report["mainTexture"]
    checks = []
    if main and "distinctG" in main:
        checks.append(("mainTex G channel all zero", main["distinctG"] == [0]))
        checks.append(("mainTex B channel all zero", main["distinctB"] == [0]))
        reds = [r for r in main["distinctR"] if r != 0]
        checks.append(("mainTex R varies", len(reds) > 1))
        # 判据 2/3：R 的列/行索引与调色板**实际非空槽位**对应。
        #
        # 2026-11-08 更正（独立静态核验指出两处缺陷）：
        #   旧判据 3 `all(0 <= (r & 15) < height)` 恒真 —— r 是 byte，`r & 15` 必在 0..15，
        #     height 又是 16，所以它永不可能失败，证据量为零。
        #   旧判据 2 是**子集**检验 `all(c in columns)`，对"R 全落在 222..255"的纯红美术图
        #     同样成立，无区分力。
        # 现在改成对**具体被引用的槽位**逐一核对：(列, 行) 那一格在调色板里必须非空，
        # 并且被引用的槽位集合要覆盖调色板**全部**非空槽位（相等，不是子集）。
        palette = report["paletteTexture"]
        if palette and "nonEmptyColumns" in palette:
            columns = sorted(int(c) for c in palette["nonEmptyColumns"])
            used_columns = sorted({r >> 4 for r in reds})
            # 每个 (col,row) 是否真的非空 —— 需要逐格 alpha，而不只是列计数。
            occupied = set(tuple(c) for c in (palette.get("nonEmptyCells") or []))
            referenced = sorted({(r >> 4, r & 15) for r in reds})
            # 只统计 alpha>0 的像素：全透明 texel 不会被采样，指向空槽是良性的。
            visible_reds = [r for r in (main.get("distinctRVisible") or []) if r != 0]
            referenced_visible = sorted({(r >> 4, r & 15) for r in visible_reds})
            report["usedSlots"] = [list(s) for s in referenced]
            report["usedSlotsVisible"] = [list(s) for s in referenced_visible]
            report["paletteNonEmptyCells"] = sorted(list(s) for s in occupied)
            checks.append(("every VISIBLE referenced slot is non-empty in palette",
                           all(s in occupied for s in referenced_visible)))
            checks.append(("visible referenced slots cover all palette non-empty cells",
                           set(referenced_visible) == occupied))
            # 全量版本（含透明 texel）只作对照，不作为失败依据。
            checks.append(("all referenced slots (incl. transparent) are non-empty",
                           all(s in occupied for s in referenced)))
            report["usedColumns"] = used_columns
            report["paletteColumns"] = columns
    report["checks"] = [{"name": n, "ok": bool(v)} for n, v in checks]

    # 抽样帧的 UV，说明「切开是红圆点」来自哪一块
    definitions = collection.get("spriteDefinitions") or []
    if SAMPLE_SPRITE_ID < len(definitions):
        definition = definitions[SAMPLE_SPRITE_ID]
        report["sampleSprite"] = {
            "id": SAMPLE_SPRITE_ID,
            "name": definition.get("name"),
            "uvs": definition.get("uvs"),
        }
    return report


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--bundle", default=DEFAULT_BUNDLE)
    parser.add_argument("--json", dest="json_out")
    options = parser.parse_args()

    report = inspect(options.bundle)
    text = json.dumps(report, ensure_ascii=False, indent=2)
    print(text)
    if options.json_out:
        with open(options.json_out, "w", encoding="utf-8") as handle:
            handle.write(text)
    failed = [c for c in report["checks"] if not c["ok"]]
    return 0 if report["checks"] and not failed else 1


if __name__ == "__main__":
    sys.exit(main())
