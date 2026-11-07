# -*- coding: utf-8 -*-
"""只读：#623 RoarDummy 死亡末段的 `_OverrideColor` 是否落在可见绘制路径上。

回答三件事（都是静态可复核的）：
 1. RoarDummy 绘制用的材质与它的 shader 关键字；
 2. 该材质的 shader 是否声明 `_OverrideColor`，且关键字分支的输出是否真的做
    `rgb = lerp(base, _OverrideColor.rgb, _OverrideColor.a)`；
 3. `death_body_head_explode` 的帧表 —— FadeBodyCR 期间 `spriteId` 有没有变化
    （变化会触发 `tk2dSprite.UpdateMaterial()`，在 `usesOverrideMaterial=false` 下
    把材质换回共享 atlas 实例）。

不启动游戏、不改资源。用法：
    python tools/inspect_roardummy_override.py [--assets <StreamingAssets/Assets>] [--json <out>]
"""
import argparse
import json
import os
import sys

sys.stdout.reconfigure(encoding="utf-8")

DEFAULT_ASSETS = os.path.join(
    os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
    "..", "EtG_Data", "StreamingAssets", "Assets")

SPRITE = "dragun_gold_death_body_001"
CLIP = "death_body_head_explode"
# FadeBodyCR 的起点：`Play("death_body_head_explode")` 之后 1.67 + 0.66 秒
# （`decompiled/AdvancedDraGunDeathController.cs:121,129,131`），时长 1.33 秒。
FADE_START_SECONDS = 1.67 + 0.66


def script_class(reader):
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    try:
        script = reader.read().m_Script
        return script.read().m_ClassName if script.path_id else "MissingScript"
    except (FileNotFoundError, AttributeError):
        return "UnresolvedScript"


def by_path_id(environment, path_id):
    for obj in environment.objects:
        if obj.path_id == path_id:
            return obj
    return None


def shader_properties(shader):
    form = getattr(shader, "m_ParsedForm", None)
    if form is None:
        return None
    return [prop.m_Name for prop in form.m_PropInfo.m_Props]


def inspect(assets):
    import UnityPy

    env = UnityPy.load(assets)
    report = {"assets": str(os.path.abspath(assets)), "sprite": SPRITE, "clip": CLIP}

    roar = next((c for c in [entry.component.deref()
                             for go in env.objects if go.type.name == "GameObject"
                             and go.read().m_Name == "RoarDummy"
                             for entry in go.read().m_Component]
                 if script_class(c) in ("tk2dSprite", "tk2dClippedSprite")), None)
    if roar is None:
        report["error"] = "RoarDummy sprite not found"
        return report

    data = roar.read_typetree()
    collection = by_path_id(env, data["collection"]["m_PathID"])
    tree = collection.read_typetree()
    definitions = tree["spriteDefinitions"]
    names = [d["name"] for d in definitions]
    if SPRITE not in names:
        report["error"] = "sprite missing from collection"
        return report
    definition = definitions[names.index(SPRITE)]
    material = by_path_id(env, tree["materials"][definition["materialId"]]["m_PathID"])
    material_data = material.read()
    shader = material_data.m_Shader.read() if material_data.m_Shader.path_id else None
    properties = shader_properties(shader) if shader is not None else None

    report["material"] = {
        "asset": material.assets_file.name,
        "pathId": material.path_id,
        "name": material_data.m_Name,
        "keywords": sorted(material_data.m_ShaderKeywords.split()),
        "shader": shader.m_ParsedForm.m_Name if properties is not None else None,
        "declaresOverrideColor": bool(properties) and "_OverrideColor" in properties,
        "overrideColorDefault": next(
            ({"r": c[1].r, "g": c[1].g, "b": c[1].b, "a": c[1].a}
             for c in material_data.m_SavedProperties.m_Colors if c[0] == "_OverrideColor"), None),
    }

    # 该材质关键字对应的 shader 程序块：检查输出是否用 `_OverrideColor` 混合。
    # 注意 UnityPy 的 `export()` 把 d3d11 子程序导成占位串
    # `// shader disassembly not supported on DXBC`，真正的可见混合只在
    # glcore / vulkan / metal 这些能反编译成源码的子程序里；它们与 d3d11 由同一份
    # HLSL 编译而来，所以“glcore 有输出混合”可以证明该变体的 HLSL 里有这一步。
    # 块边界取下一个 `Keywords {` 行：GLSL 正文里也有 `}`，按大括号切会截断。
    programs = []
    if shader is not None:
        text = shader.export()
        lines = text.splitlines()
        starts = [i for i, line in enumerate(lines) if line.strip().startswith("Keywords {")]
        wanted = set(report["material"]["keywords"])
        for index, begin in enumerate(starts):
            header = lines[begin]
            tokens = {t.strip('"') for t in header[header.find("{") + 1:header.rfind("}")].split()}
            if not wanted.issubset(tokens):
                continue
            platform = "?"
            for back in range(begin - 1, max(begin - 3, -1), -1):
                if lines[back].strip().startswith("SubProgram \""):
                    platform = lines[back].split('"')[1].strip()
                    break
            end = starts[index + 1] if index + 1 < len(starts) else len(lines)
            body = lines[begin + 1:end]
            uses = [line.strip() for line in body if "_OverrideColor" in line and "uniform" not in line]
            programs.append({
                "platform": platform,
                "keywords": header.strip(),
                "bodyLines": len(body),
                "disassembled": not any("disassembly not supported" in line for line in body),
                "overrideColorUses": uses[:3],
                "usesOverrideColor": bool(uses),
            })
    report["programs"] = programs
    report["platformsUsingOverrideColor"] = sorted(
        {program["platform"] for program in programs if program["usesOverrideColor"]})
    # `rendersOverrideColor` 的口径：至少有一份能反编译出源码的子程序（glcore/vulkan/metal）
    # 在该材质的关键字组合下读了 `_OverrideColor`。d3d11 子程序被 UnityPy 导成占位串，
    # 看不到反汇编，所以这里不能说“只有 glcore 会生效”——三者由同一份 HLSL 编译。
    report["rendersOverrideColor"] = bool(report["platformsUsingOverrideColor"])
    report["d3d11DisassemblyAvailable"] = any(
        program["platform"] == "d3d11" and program["disassembled"] for program in programs)

    animator = None
    for reader in env.objects:
        if reader.type.name != "GameObject":
            continue
        go = reader.read()
        if go.m_Name != "RoarDummy":
            continue
        animator = next((entry.component.deref() for entry in go.m_Component
                         if script_class(entry.component.deref()) == "tk2dSpriteAnimator"), None)
        break
    if animator is not None:
        library_id = animator.read_typetree()["library"]["m_PathID"]
        library = next((obj for obj in env.objects
                        if obj.path_id == library_id and script_class(obj) == "tk2dSpriteAnimation"), None)
        if library is not None:
            clip = next((c for c in library.read_typetree()["clips"] if c.get("name") == CLIP), None)
            if clip is not None:
                frames = clip["frames"]
                fps = clip.get("fps") or 0
                first = int(FADE_START_SECONDS * fps) if fps else None
                ids = [frame["spriteId"] for frame in frames]
                report["clip"] = {
                    "fps": fps,
                    "frameCount": len(frames),
                    "spriteIds": ids,
                    "fadeWindowFrames": [first, len(frames) - 1] if first is not None else None,
                    "fadeWindowSpriteIds": ids[first:] if first is not None else None,
                    "spriteIdChangesDuringFade": len(set(ids[first:])) - 1 if first is not None else None,
                    "forceMaterialUpdateFrames": [i for i, frame in enumerate(frames)
                                                  if frame.get("forceMaterialUpdate")],
                }
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--assets", default=DEFAULT_ASSETS)
    parser.add_argument("--json")
    args = parser.parse_args()
    report = inspect(args.assets)
    text = json.dumps(report, ensure_ascii=False, indent=1)
    if args.json:
        with open(args.json, "w", encoding="utf-8", newline="\n") as stream:
            stream.write(text + "\n")
    print(text)
    return 0 if report.get("rendersOverrideColor") else 1


if __name__ == "__main__":
    raise SystemExit(main())
