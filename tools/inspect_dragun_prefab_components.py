#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""只读：列出 DraGun / AdvancedDraGun 子树上的原生脚本组件。

用途：为「普通 DraGun prefab 根对象是否带 DragunCracktonMap + DraGunDeathController」
这一事实提供**可复核**的证据。此前该结论只存在于一次性脚本的输出里，
没有落盘产物，第三方无法复核（2026-11-05 独立核验指出）。

不启动游戏、不改资源。只读 UnityPy。

用法：
    python tools/inspect_dragun_prefab_components.py [--bundle <path>] [--json <out>]
"""
import argparse
import json
import os
import sys

sys.stdout.reconfigure(encoding="utf-8")

DEFAULT_BUNDLE = os.path.join(
    os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
    "..", "EtG_Data", "StreamingAssets", "Assets", "enemies_base_001")

ROOTS = ("DraGun", "AdvancedDraGun")
# 客机流式死亡判据用到的三个 + 入场/本体，便于对照。
WANT = ("AIActor", "HealthHaver", "DraGunController", "DraGunIntroDoer",
        "DragunCracktonMap", "DraGunDeathController", "AdvancedDraGunDeathController")


def inspect(bundle):
    import UnityPy

    env = UnityPy.load(bundle)
    readers = {r.path_id: r for r in env.objects}
    type_of = {p: r.type.name for p, r in readers.items()}

    gobj_name, comps, tf_go, tf_par = {}, {}, {}, {}
    for p, r in readers.items():
        if r.type.name == "GameObject":
            go = r.read()
            gobj_name[p] = go.m_Name
            comps[p] = [c.component.path_id for c in go.m_Component if c.component]
        elif r.type.name in ("Transform", "RectTransform"):
            t = r.read_typetree()
            gp = (t.get("m_GameObject") or {}).get("m_PathID")
            if gp is None:
                continue
            tf_go[p] = gp
            tf_par[p] = (t.get("m_Father") or {}).get("m_PathID")

    parent = {}
    for tf_pid, go_pid in tf_go.items():
        p_tf = tf_par.get(tf_pid)
        parent[go_pid] = tf_go.get(p_tf) if p_tf else None

    # MonoBehaviour -> MonoScript -> m_ClassName (read_typetree's m_Name is NOT the class name).
    mono_name = {}
    for p, r in readers.items():
        if r.type.name == "MonoScript":
            try:
                t = r.read_typetree()
            except Exception:
                continue
            mono_name[p] = t.get("m_ClassName") or t.get("m_Name")

    def script_for(mb_pid):
        try:
            t = readers[mb_pid].read_typetree()
        except Exception:
            return None
        return mono_name.get(((t.get("m_Script") or {}).get("m_PathID")))

    report = {"readOnly": True, "unityPy": UnityPy.__version__,
              "bundle": os.path.abspath(bundle), "roots": {}}
    for target in ROOTS:
        entries = []
        for root in [p for p, n in gobj_name.items() if n == target]:
            stack, seen = [root], []
            while stack:
                cur = stack.pop()
                seen.append(cur)
                stack.extend([g for g, pa in parent.items() if pa == cur])
            on_root, elsewhere = [], []
            for g in seen:
                for c in comps.get(g, []):
                    if type_of.get(c) != "MonoBehaviour":
                        continue
                    nm = script_for(c)
                    if nm in WANT:
                        (on_root if g == root else elsewhere).append(
                            {"component": nm, "on": gobj_name.get(g)})
            entries.append({"rootPid": root, "subtreeObjects": len(seen),
                            "onRoot": sorted({e["component"] for e in on_root}),
                            "elsewhere": sorted({(e["component"], e["on"]) for e in elsewhere})})
        report["roots"][target] = entries
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bundle", default=DEFAULT_BUNDLE)
    parser.add_argument("--json")
    args = parser.parse_args()
    try:
        report = inspect(args.bundle)
    except ImportError:
        print("UnityPy is not installed; this tool requires it.")
        return 2
    text = json.dumps(report, ensure_ascii=False, indent=1)
    if args.json:
        with open(args.json, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
    print(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
