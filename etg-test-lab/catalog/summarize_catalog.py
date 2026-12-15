"""Normalize ETG runtime metadata (Python 3 standard library only)."""
import argparse
import collections
import hashlib
import json
import math
import os
import sys
import tempfile
import unicodedata
from pathlib import Path

GROUPS = ("guns", "active_items", "passive_items", "other_pickups", "enemies",
          "bosses", "other_actors", "npcs_and_encounters")
PICKUP = {
    "pickupObjectId": int, "name": str, "displayName": str, "type": str,
    "quality": str, "isGun": bool, "isActiveItem": bool, "isPassiveItem": bool,
    "gunClass": str, "isAudioLoop": bool, "infiniteAmmo": bool,
    "shootStyle": str, "usesRechargeLikeActiveItem": bool, "consumable": bool,
    "timeCooldown": float, "damageCooldown": float, "roomCooldown": int,
}
ACTOR = {
    "myGuid": str, "unityGuid": str, "encounterGuid": str, "name": str,
    "path": str, "isNormalEnemy": bool, "isInBossTab": bool, "difficulty": str,
    "placeableWidth": int, "placeableHeight": int, "forcedPositionInAmmonomicon": int,
}
ENCOUNTER = {
    "myGuid": str, "unityGuid": str, "path": str, "name": str, "pickupObjectId": int,
    "shootStyleInt": int, "isPlayerItem": bool, "isPassiveItem": bool,
    "isInfiniteAmmoGun": bool, "proxyEncounterGuid": str,
}


def canonical(obj):
    return json.dumps(obj, ensure_ascii=True, sort_keys=True,
                      separators=(",", ":"), allow_nan=False)


def unique_keys(pairs):
    out = {}
    for key, value in pairs:
        if key in out:
            raise ValueError("重复 JSON 字段: " + key)
        out[key] = value
    return out


def reject_constant(value):
    raise ValueError("非法数值: " + value)


def text(value):
    value = "".join("\ufffd" if 0xd800 <= ord(ch) <= 0xdfff else ch for ch in value)
    return unicodedata.normalize("NFC", value.strip())


def normalize_rows(records, schema, label, anomalies):
    result = []
    for index, raw in enumerate(records):
        if not isinstance(raw, dict):
            anomalies.append(f"{label}[{index}]: 非对象记录")
            continue
        row = {}
        for key, kind in schema.items():
            val = raw.get(key)
            if val is not None:
                if kind is str and isinstance(val, str):
                    val = text(val) or None
                    if val and key.lower().endswith("guid"):
                        val = val.casefold()
                elif kind is float and type(val) in (int, float) and math.isfinite(val):
                    val = float(val) or 0.0
                elif kind is not float and type(val) is kind:
                    pass
                else:
                    anomalies.append(f"{label}[{index}].{key}: 类型或数值异常")
                    val = None
            row[key] = val
        result.append(row)
    return result


def dedup(rows, identity, label, warnings, anomalies):
    buckets = collections.defaultdict(list)
    for row in rows:
        key = identity(row)
        if key is None or key == "":
            anomalies.append(f"{label}: 缺少有效稳定 ID: {canonical(row)}")
            continue
        buckets[key].append(row)
    result = []
    for key, candidates in sorted(buckets.items()):
        variants = {canonical(row): row for row in candidates}
        if len(variants) > 1:
            anomalies.append(f"{label} ID={key}: {len(variants)} 个冲突版本")
        if len(candidates) > len(variants):
            warnings.append(f"{label} ID={key}: 合并 {len(candidates)-len(variants)} 条重复记录")
        result.append(min(variants.values(),
                          key=lambda row: (-sum(v is not None for v in row.values()), canonical(row))))
    return result


def counts(rows, field):
    def label(v):
        if v is None:
            return "(unknown)"
        if type(v) is bool:
            return "true" if v else "false"
        return str(v)
    return dict(sorted(collections.Counter(label(row[field]) for row in rows).items()))


def build(raw):
    if not isinstance(raw, dict) or type(raw.get("schemaVersion")) is not int or raw["schemaVersion"] != 1:
        raise ValueError("不支持的 schemaVersion")
    for name in ("pickups", "enemies", "encounters"):
        if not isinstance(raw.get(name), list) or not raw[name]:
            raise ValueError(f"核心数据库缺失或为空: {name}")
    if not isinstance(raw.get("warnings", []), list):
        raise ValueError("warnings 不是数组")
    warnings = [text(x) if isinstance(x, str) else canonical(x) for x in raw.get("warnings", [])]
    anomalies = []
    groups = {key: [] for key in GROUPS}

    picks = normalize_rows(raw["pickups"], PICKUP, "pickups", anomalies)
    picks = dedup(picks, lambda p: p["pickupObjectId"] if p["pickupObjectId"] is not None and
                  p["pickupObjectId"] >= 0 else None, "pickups", warnings, anomalies)
    flags = (("isGun", "guns"), ("isActiveItem", "active_items"),
             ("isPassiveItem", "passive_items"))
    for p in picks:
        matching = [group for flag, group in flags if p[flag] is True]
        if len(matching) > 1 or any(p[flag] is None for flag, _ in flags):
            anomalies.append(f"pickup {p['pickupObjectId']}: 分类标志冲突或不完整")
        groups[matching[0] if len(matching) == 1 else "other_pickups"].append(p)

    actors = normalize_rows(raw["enemies"], ACTOR, "enemies", anomalies)
    enemy_links = {a["encounterGuid"] for a in actors if a["encounterGuid"]}
    actors = dedup(actors, lambda a: a["myGuid"] or a["unityGuid"],
                   "enemies", warnings, anomalies)
    for a in actors:
        group = "bosses" if a["isInBossTab"] else "enemies" if a["isNormalEnemy"] else "other_actors"
        if a["isInBossTab"] is None or a["isNormalEnemy"] is None:
            anomalies.append(f"actor {a['myGuid'] or a['unityGuid']}: 分类标志不完整")
        groups[group].append(a)

    enc = dedup(normalize_rows(raw["encounters"], ENCOUNTER, "encounters", anomalies),
                lambda e: e["myGuid"] or e["unityGuid"], "encounters", warnings, anomalies)
    if not picks or not actors or not enc:
        raise ValueError("归一化后核心目录为空")
    linked = 0
    for e in enc:
        pid = e["pickupObjectId"]
        if pid is None or pid < -1:
            anomalies.append(f"encounter {e['myGuid'] or e['unityGuid']}: pickupObjectId 异常")
        elif pid == -1:
            if any(e[k] in enemy_links for k in ("myGuid", "unityGuid", "proxyEncounterGuid")):
                linked += 1
            else:
                groups["npcs_and_encounters"].append(e)

    content = {"schemaVersion": 1, **groups}
    stats = {"counts": {k: len(groups[k]) for k in GROUPS},
             "quality": counts(picks, "quality"), "excludedEnemyEncounterLinks": linked}
    for field in ("gunClass", "shootStyle", "isAudioLoop"):
        stats[field] = counts(groups["guns"], field)
    return {
        **content, "catalogHash": hashlib.sha256(canonical(content).encode("utf-8")).hexdigest(),
        "source": {k: raw.get(k) for k in ("exportedAtUtc", "unityVersion", "graphicsDeviceType")},
        "statistics": stats, "warnings": sorted(warnings), "anomalies": sorted(anomalies),
    }


def escape(v):
    return ("—" if v is None else str(v).replace("&", "&amp;").replace("<", "&lt;")
            .replace(">", "&gt;").replace("|", r"\|").replace("\r", " ").replace("\n", " "))


def markdown(catalog):
    stats = catalog["statistics"]
    lines = ["# ETG 运行时目录汇总", "", f"目录 SHA-256：{catalog['catalogHash']}",
             "", "| 分类 | 数量 |", "|---|---:|"]
    lines.extend(f"| {k} | {stats['counts'][k]} |" for k in GROUPS)
    lines.extend(["", "Boss 按 isInBossTab 分类。NPC/遭遇为候选集合，不等于纯 NPC 数量。",
                  f"排除的敌人遭遇链接：{stats['excludedEnemyEncounterLinks']}。"])
    for field, title in (("gunClass", "枪械类别"), ("shootStyle", "枪械动作类型"),
                         ("quality", "全部拾取物品质"), ("isAudioLoop", "枪械循环音频标志")):
        lines.extend(["", f"## {title}", "", "| 值 | 数量 |", "|---|---:|"])
        lines.extend(f"| {escape(k)} | {v} |" for k, v in stats[field].items())
        if not stats[field]:
            lines.append("| 无记录 | 0 |")
    lines.extend(["", "## Boss 列表", "", "| 名称 | GUID | 路径 |", "|---|---|---|"])
    for boss in catalog["bosses"]:
        lines.append(f"| {escape(boss['name'])} | {escape(boss['myGuid'] or boss['unityGuid'])} | {escape(boss['path'])} |")
    for field, title in (("anomalies", "结构异常"), ("warnings", "导出告警")):
        values = catalog[field]
        lines.extend(["", f"## {title}（{len(values)}）", ""])
        lines.extend([f"- {escape(x)}" for x in values] or ["无。"])
    return "\n".join(lines) + "\n"


def atomic_write(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = None
    try:
        with tempfile.NamedTemporaryFile(mode="w", encoding="utf-8", newline="\n",
                                         dir=path.parent, prefix=".catalog-", delete=False) as out:
            tmp = Path(out.name)
            out.write(data)
            out.flush()
            os.fsync(out.fileno())
        os.replace(tmp, path)
        tmp = None
    finally:
        if tmp is not None:
            tmp.unlink(missing_ok=True)


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--raw", required=True, type=Path)
    p.add_argument("--out-json", required=True, type=Path)
    p.add_argument("--out-md", required=True, type=Path)
    args = p.parse_args()
    try:
        paths = (args.raw, args.out_json, args.out_md)
        if any(x.is_symlink() for x in paths) or len({os.path.normcase(str(x.resolve())) for x in paths}) != 3:
            raise ValueError("输入和两个输出必须是不同文件，且不能是符号链接")
        raw = json.loads(args.raw.read_text(encoding="utf-8-sig"), object_pairs_hook=unique_keys,
                         parse_constant=reject_constant)
        catalog = build(raw)
        atomic_write(args.out_json, json.dumps(catalog, ensure_ascii=True, indent=2,
                                              sort_keys=True, allow_nan=False) + "\n")
        atomic_write(args.out_md, markdown(catalog))
        print(canonical({"catalogHash": catalog["catalogHash"], "counts": catalog["statistics"]["counts"],
                         "warnings": len(catalog["warnings"]), "anomalies": len(catalog["anomalies"])}))
        return 0
    except (OSError, UnicodeError, ValueError, TypeError, OverflowError) as exc:
        print(f"CATALOG_ERROR: {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
