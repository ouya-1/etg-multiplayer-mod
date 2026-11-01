#!/usr/bin/env python3
"""#371/#202 「钥匙/Chance 子弹消失」KEYBULLET-VIS 两端只读对照（方法守卫表现，不是像素判据）。

输入是一次原生跑测的 run 目录：`<run>/A/realplay.log`、`<run>/B/realplay.log`（`.log.gz` 一类
gzip 魔数也接受，只在内存里解，不落解压副本）。夹具 `tests/RealPlayEnemyRoster.cs` 的
`EnemyRosterKeybulletVisualSample` 在两端各写一行（原日志可带时间前缀）：

  KEYBULLET-VIS role=A|B guid=<32hex> inst=<int> wire=<-1|u16> tc=<uint> frameCount=<int>
      bodyShader=<token|-> bodyAlpha=<0-100|-> height=<float|-> overrideMaterial=<0|1|->
      bodyEnabled=<0|1|-> bodyActive=<0|1|-> shadowAlpha=<0-100|-> shadowEnabled=<0|1|->
      shadowActive=<0|1|-> shadowSprite=<int|-> phantom=<0|1|-> force=<0|1|->
      prevent=<0|1|-> clip=<name|-> clipFrame=<int|-> playing=<0|1|-> fadeApplied=<0|1|->
      fadeElapsed=<float|-> fadeMisses=<int|-> formAdapter=<keybullet|-> formState=<int|->
      [read-error=<type>]

判据（只判「方法守卫的表现」，不判像素、不判整条淡出曲线、不判性能）：

  1. **ARM**：两端都必须写 `KEYBULLET-VIS-ARM ... on=1`；缺一端或 on=0 → blocked。
     没有这一行时「没有 KEYBULLET-VIS 行」不等于没有缺陷，必须明说不判。
  2. **CAP**：任何 `KEYBULLET-VIS-CAP`（rows / instances 到顶）→ blocked：到顶即静默失证。
  3. **read-error**：任何一行带 `read-error=` → blocked（读数本身坏了，不能当证据）。
  4. **身份**：A 的 `inst` 是**本端**身份，绝不跨端比较。A 同一 inst 出现两个 wire、或同一
     wire 出现两个 inst、或同一 inst 出现两个 guid → blocked。B 同一 (guid, 真实 wire) 出现
     多个本地 inst → blocked。`wire` 是唯一跨端配对键，`wire=0` 是合法值；只有 0..65535 的
     真实 wire 参与冲突核与跨端配对。B 的 `wire=-1` 是「本端未绑定」，不是共同实体 ID：
     不参与冲突核、不借用本地 inst 跨端配对，也不生成 matched。manifest 保留 source/ordinal
     和 payload fields；未绑定行的 source/ordinal/guid/inst/wire/tc 另列 unboundClient。
     额外未绑定行本身不单独降级；缺少真实 wire 对应样本才记 missing，至少 partial，其他错误
     仍可 blocked/failed。A 的 `wire=-1` 仍是 unknown → blocked。
  5. **相位**：A 的 normal 与 phantom 两具都必须真的进入原生 `formAdapter=keybullet`、
     `formState=3`、`playing=1`，连续 ≥2 个样本且跨度 ≥100 ms（这是「原生消失真的触发了」
     的证据）。B 的副本控制器被冻结，**一律不用** B 的 `formState` 判断相位。
     **启动缺证**：只有显式三连 `clip=- clipFrame=- playing=-`、且本端同 (guid, inst) 在原始
     ordinal 顺序中此前既没有具名 clip，也没有 playing=1 的行才算「明确尚未播放」。两种本端
     实例历史单调，playing=0 不复位；任一历史出现后显式三连未知均不豁免。A 另须
     formAdapter=keybullet 且 formState=0/1/2；A 的 formState=3、缺字段、非法值或播放后未知
     一律 blocked。
     B 的显式 pending 若落在 A 实际 form3 连续段（同 GUID、真实 wire 须一致、PAIR_MS 同窗）
     内，仍按 playing 缺证拒收，稍后的好样本不能洗绿。豁免行完整保留 manifest，另列
     source/ordinal/guid/inst/wire/tc diagnostic；不补 0、不删行，也不当合格相位样本。
     拒收原因的细分只进 `startupRejected` diagnostic，错误码沿用 `value-unknown:…:playing`，
     不新增、不改写既有 errors 语义。
  6. **请求组**：`PHANTOM-REQUEST role=A guid=… inst=… req=1 gate=ACCEPTED … after=1` 必须落在
     该 guid 的那具 A 实例上，一组一具。非 ACCEPTED / 缺行 / 落到别的实例 → blocked。
  7. **normal 组**：另一具是控制组。它整窗自然 `phantom=1` 就不是控制组 → blocked。
  8. **phantom 相位**：按身份/时间首条对应，不按期望 shader/phantom 选好样本。A 实际 phantom=1
     的每个样本都列证，B 同身份观察窗内的每个样本再单独列 ordinal/tc 审查；500ms 内缺对应不通过。
     shader/alpha/height 与最近 A 实际读数比；A form3+playing1 时还须 B fadeApplied=0、fadeElapsed=0。
     alpha 容差 ≤2/100、height 差 ≤0.05；未知/非有限值拒收，稍后好帧不能抹掉前面坏帧。
  9. **normal 控制**：只在 A 已合格消失连续段内要求 alpha 首尾下降 ≥5/100，B 同期也须下降，
     且 shader 与 alpha min/max 落在容差内。相位外的下降不计；段内平坦记 partial，不称完整曲线同步。
 10. **shadow**：`shadow*` 字段只完整输出并单列 diagnostic。完整 shadow 缺口尚未原生取证，
     不作为 PASS 条件，也不据此认产品缺陷。

状态与退出码：passed=0 failed=1 blocked=2 partial=3。优先级 blocked > failed > partial > passed；
任何一项缺证都不会被「0/0 自比」或「只数行数」洗成通过。`productAcceptance` /
`pixelAcceptance` / `ticketAutoPass` 恒为 false。

`tc` 是 `Environment.TickCount`（uint）。同机两端共用一把尺子；只在明确看到 uint 回绕
（相邻行 tc 反向掉超过 2^31）时记 blocked，不跨 epoch 猜。
"""
import argparse
import bisect
import gzip
import hashlib
import io
import json
import math
import re
import zlib
from pathlib import Path

EXIT = {"passed": 0, "failed": 1, "blocked": 2, "partial": 3}

MAX_BYTES = 64 * 1024 * 1024
MAX_LINES = 1000000
MAX_LINE = 64 * 1024

PAIR_MS = 500
ALPHA_TOLERANCE = 2
HEIGHT_TOLERANCE = 0.05
PHASE_MIN_SAMPLES = 2
PHASE_MIN_MS = 100
NORMAL_MIN_DROP = 5
WRAP_DROP = 1 << 31

GUID_A = "a446c626b56d4166915a4e29869737fd"
GUID_B = "699cd24270af4cd183d671090d8323a1"
EXPECTED_GUIDS = (GUID_A, GUID_B)

ROW = re.compile(
    r"KEYBULLET-VIS role=(\S+) guid=(\S+) inst=(-?\d+) wire=(-?\d+) tc=(\d+) "
    r"frameCount=(-?\d+)(.*)$")
ARM = re.compile(r"KEYBULLET-VIS-ARM role=(\S+) (.*)$")
CAP = re.compile(r"KEYBULLET-VIS-CAP role=(\S+) (.*)$")
REQUEST = re.compile(r"PHANTOM-REQUEST role=(\S+) guid=(\S+) inst=(-?\d+) (.*)$")
FIELD = re.compile(r"([\w-]+)=([^ ]+)")

SHADOW_KEYS = ("shadowAlpha", "shadowEnabled", "shadowActive", "shadowSprite")


def _int(text):
    if text is None or text == "-":
        return None
    try:
        return int(text)
    except (TypeError, ValueError):
        return None


def _float(text):
    if text is None or text == "-":
        return None
    try:
        value = float(text)
        return value if math.isfinite(value) else None
    except (TypeError, ValueError):
        return None


def _values(fields):
    """字段 split；未知/缺省一律 None，绝不当 0 用（0/0 自比会造出假通过）。"""
    def get(name):
        return fields.get(name, "-")

    return {
        "bodyShader": get("bodyShader"),
        "bodyAlpha": _int(get("bodyAlpha")),
        "height": _float(get("height")),
        "overrideMaterial": _int(get("overrideMaterial")),
        "bodyEnabled": _int(get("bodyEnabled")),
        "bodyActive": _int(get("bodyActive")),
        "phantom": _int(get("phantom")),
        "force": _int(get("force")),
        "prevent": _int(get("prevent")),
        "playing": _int(get("playing")),
        "formState": _int(get("formState")),
        "formAdapter": get("formAdapter"),
        "fadeApplied": _int(get("fadeApplied")),
        "fadeElapsed": _float(get("fadeElapsed")),
        "fadeMisses": _int(get("fadeMisses")),
        "shadowAlpha": _int(get("shadowAlpha")),
        "shadowEnabled": _int(get("shadowEnabled")),
        "shadowActive": _int(get("shadowActive")),
        "shadowSprite": _int(get("shadowSprite")),
        "clip": get("clip"),
        "clipFrame": _int(get("clipFrame")),
        "readError": fields.get("read-error"),
    }


def read_log(path):
    """读取和解压各最多 cap+1 字节；超限输入明确保留不完整身份，不落解压副本。"""
    info = {"path": str(path), "sha256": None, "bytes": 0, "gzip": False,
            "identityComplete": False, "observedBytes": 0, "prefixSha256": None,
            "lines": None, "error": None}
    try:
        with path.open("rb") as stream:
            raw = stream.read(MAX_BYTES + 1)
    except FileNotFoundError:
        info["error"] = "missing:" + path.name
        return info
    except OSError as exc:
        info["error"] = "unreadable:%s:%s" % (path.name, type(exc).__name__)
        return info
    info["observedBytes"] = len(raw)
    if len(raw) > MAX_BYTES:
        info["prefixSha256"] = hashlib.sha256(raw).hexdigest()
        info["error"] = "bytes-over-cap:%s:%d" % (path.name, len(raw))
        return info
    info["sha256"] = hashlib.sha256(raw).hexdigest()
    info["bytes"] = len(raw)
    info["identityComplete"] = True
    if raw[:2] == b"\x1f\x8b":
        info["gzip"] = True
        try:
            with gzip.GzipFile(fileobj=io.BytesIO(raw), mode="rb") as stream:
                expanded = stream.read(MAX_BYTES + 1)
        except (OSError, EOFError, zlib.error) as exc:
            info["error"] = "gzip-broken:%s:%s" % (path.name, type(exc).__name__)
            return info
        if len(expanded) > MAX_BYTES:
            info["error"] = "decompressed-over-cap:" + path.name
            return info
        raw = expanded
    try:
        text = raw.decode("utf-8")
    except UnicodeDecodeError:
        info["error"] = "utf8-strict:" + path.name
        return info
    lines = []
    with io.StringIO(text, newline=None) as stream:
        while True:
            line = stream.readline(MAX_LINE + 2)
            if not line:
                break
            ordinal = len(lines)
            if ordinal >= MAX_LINES:
                info["error"] = "lines-over-cap:%s:%d" % (path.name, ordinal + 1)
                return info
            line = line.rstrip("\r\n")
            if len(line) > MAX_LINE:
                info["error"] = "line-over-cap:%s:%d" % (path.name, ordinal)
                return info
            lines.append(line)
    info["lines"] = lines
    return info


def parse(source, lines):
    out = {"arm": None, "cap": [], "requests": [], "rows": []}
    for ordinal, line in enumerate(lines):
        if "KEYBULLET-VIS-CAP" in line:
            match = CAP.search(line)
            if match:
                out["cap"].append({"source": source, "ordinal": ordinal, "role": match.group(1),
                                   "fields": dict(FIELD.findall(match.group(2))),
                                   "context": line[:400]})
            continue
        if "KEYBULLET-VIS-ARM" in line:
            match = ARM.search(line)
            if match:
                fields = dict(FIELD.findall(match.group(2)))
                out["arm"] = {"source": source, "ordinal": ordinal, "role": match.group(1),
                              "env": fields.get("env"), "guidA": _int(fields.get("guidA")),
                              "guidB": _int(fields.get("guidB")), "form": _int(fields.get("form")),
                              "on": _int(fields.get("on")), "tc": _int(fields.get("tc")),
                              "context": line[:400]}
            continue
        if "PHANTOM-REQUEST" in line:
            match = REQUEST.search(line)
            if match:
                out["requests"].append({
                    "source": source, "ordinal": ordinal, "role": match.group(1),
                    "guid": match.group(2).lower(), "inst": int(match.group(3)),
                    "fields": dict(FIELD.findall(match.group(4))), "context": line[:400]})
            continue
        match = ROW.search(line)
        if not match:
            continue
        fields = dict(FIELD.findall(match.group(7)))
        out["rows"].append({
            "source": source, "ordinal": ordinal, "role": match.group(1),
            "guid": match.group(2).lower(), "inst": int(match.group(3)),
            "wire": int(match.group(4)), "tc": int(match.group(5)),
            "frameCount": int(match.group(6)), "fields": fields,
            "v": _values(fields), "context": line[:400]})
    return out


def _index(rows):
    out = {}
    for row in rows:
        out.setdefault((row["guid"], row["wire"]), []).append(row)
    for key, series in out.items():
        series.sort(key=lambda r: r["tc"])
        out[key] = ([r["tc"] for r in series], series)
    return out


def _lookup(table, key, low, high):
    entry = table.get(key)
    if not entry:
        return []
    stamps, series = entry
    return series[bisect.bisect_left(stamps, low):bisect.bisect_right(stamps, high)]


def _runs(rows):
    """A 端同一条实例序列里，原生 formState=3 且 playing=1 的极大连续段。"""
    runs, current = [], []
    for row in rows:
        value = row["v"]
        live = (value["formAdapter"] == "keybullet" and value["formState"] == 3
                and value["playing"] == 1)
        if live:
            current.append(row)
        elif current:
            runs.append(current)
            current = []
    if current:
        runs.append(current)
    return runs


def _first_qualified(runs):
    for run in runs:
        if len(run) >= PHASE_MIN_SAMPLES and (run[-1]["tc"] - run[0]["tc"]) >= PHASE_MIN_MS:
            return run
    return None


STARTUP_FIELDS = ("clip", "clipFrame", "playing")


def _startup_sentinel(row):
    """显式三连 `clip=- clipFrame=- playing=-`；字段缺失或非法 token 都不算启动缺证。"""
    fields = row["fields"]
    return all(name in fields and fields[name] == "-" for name in STARTUP_FIELDS)


def _named_clip(fields):
    return fields.get("clip") not in (None, "-")


def _startup_allowed(side, row, clip_seen, playing_seen):
    """只放行「明确尚未播放」的显式缺证；放行也不等于合格相位样本。"""
    if clip_seen:
        return False, "after-named-clip"
    if playing_seen:
        return False, "after-playing"
    if side != "A":
        return True, None
    value = row["v"]
    if value["formAdapter"] != "keybullet":
        return False, "a-not-keybullet"
    if value["formState"] not in (0, 1, 2):
        return False, ("a-formstate3" if value["formState"] == 3 else "a-formstate-unknown")
    return True, None


def _group_by_instance(rows):
    out = {}
    for row in rows:
        out.setdefault((row["guid"], row["inst"]), []).append(row)
    return out


def _form3_segments(rows):
    """A 端本端 (guid, inst) 的原生 form3+playing1 极大连续段，只用于 B 启动缺证对照。"""
    segments = []
    for (guid, inst), series in sorted(_group_by_instance(rows).items()):
        series.sort(key=lambda r: r["ordinal"])
        for run in _runs(series):
            segments.append({"guid": guid, "inst": inst, "wire": series[0]["wire"],
                             "stamps": [r["tc"] for r in run]})
    return segments


def _pending_live_segment(by_guid, row):
    """B 的显式 pending 若落在 A 实际 form3 连续段内，就不是「尚未播放」而是缺证。

    自适应 PAIR_MS 搜索窗与本判据同窗：取 A 在该 B 样本之前最近的一条样本，
    只要它仍是原生 form3+playing1，就说明该刻 A 已进入消失段。
    """
    for segment in by_guid.get(row["guid"], ()):
        if 0 <= row["wire"] <= 0xffff and 0 <= segment["wire"] <= 0xffff \
                and segment["wire"] != row["wire"]:
            continue
        previous = bisect.bisect_right(segment["stamps"], row["tc"]) - 1
        if previous < 0:
            continue
        if row["tc"] - segment["stamps"][previous] <= PAIR_MS:
            return segment["stamps"][previous]
    return None


def _wrap_seen(rows):
    for previous, current in zip(rows, rows[1:]):
        if previous["tc"] - current["tc"] > WRAP_DROP:
            return {"from": previous["tc"], "to": current["tc"],
                    "ordinal": current["ordinal"]}
    return None


def _base():
    return {
        "schema": 1, "issue": 371, "ticket": "KEYBULLET-VIS", "status": "blocked",
        "productAcceptance": False, "pixelAcceptance": False, "ticketAutoPass": False,
        "errors": [], "failures": [], "missing": [],
        "limitations": [
            "只读夹具 KEYBULLET-VIS 行；不调用产品方法、不写产品字段、不产生像素证据。",
            "只判方法守卫在 phantom 相位里的表现（shader/alpha/height/fade 位），"
            "不覆盖整条淡出曲线、渲染顺序、帧率或性能。",
            "shadow* 字段只完整输出并单列 diagnostic；完整 shadow 缺口尚未原生取证，"
            "不作为 PASS 条件，也不据此认产品缺陷。",
            "B 端控制器被冻结，相位判定只用 A 端原生 formState/playing；B 的 formState 不参与。",
            "tc 是 Environment.TickCount（uint）；明确检测到回绕即 blocked，不跨 epoch 猜测。",
            "未执行原生跑测的合成输入只能证明判据本身，不构成产品通过。",
        ],
        "manifest": {"currentdir": str(Path.cwd()), "inputs": [], "rows": []},
        "arm": {}, "cap": [], "phases": [], "pairs": [], "shadowDiagnostic": [],
        "startupMissing": [], "startupRejected": [], "unboundClient": [],
        "groups": [], "writeRefused": False, "summary": {},
    }


def analyze(run, out=None):
    run = Path(run)
    result = _base()
    errors, failures, missing = result["errors"], result["failures"], result["missing"]
    paths = [run / "A" / "realplay.log", run / "B" / "realplay.log"]

    if out is not None:
        out = Path(out)
        if out.exists():
            errors.append("out-exists:" + out.name)
            result["writeRefused"] = True
        for path in paths:
            try:
                if out.resolve() == path.resolve():
                    errors.append("out-is-input:" + out.name)
                    result["writeRefused"] = True
            except OSError:
                pass

    parsed = {}
    for side, path in zip(("A", "B"), paths):
        info = read_log(path)
        result["manifest"]["inputs"].append({
            "source": side, "path": info["path"], "sha256": info["sha256"],
            "bytes": info["bytes"], "gzip": info["gzip"], "error": info["error"],
            "identityComplete": info["identityComplete"], "observedBytes": info["observedBytes"],
            "prefixSha256": info["prefixSha256"]})
        if info["error"]:
            errors.append("input:%s:%s" % (side, info["error"]))
            parsed[side] = {"arm": None, "cap": [], "requests": [], "rows": []}
        else:
            parsed[side] = parse(side, info["lines"])

    for side in ("A", "B"):
        for row in parsed[side]["rows"]:
            result["manifest"]["rows"].append({
                "source": side, "kind": "vis", "ordinal": row["ordinal"],
                "fields": dict(row["fields"])})
        for request in parsed[side]["requests"]:
            result["manifest"]["rows"].append({
                "source": side, "kind": "phantom-request", "ordinal": request["ordinal"],
                "fields": dict(request["fields"])})
        for cap in parsed[side]["cap"]:
            result["manifest"]["rows"].append({
                "source": side, "kind": "cap", "ordinal": cap["ordinal"],
                "fields": dict(cap["fields"])})
        if parsed[side]["arm"] is not None:
            result["manifest"]["rows"].append({
                "source": side, "kind": "arm", "ordinal": parsed[side]["arm"]["ordinal"],
                "fields": {k: parsed[side]["arm"][k]
                           for k in ("env", "guidA", "guidB", "form", "on", "tc")}})

    if not parsed["A"]["rows"]:
        errors.append("no-vis-rows:A")
    if not parsed["B"]["rows"]:
        errors.append("no-vis-rows:B")

    a_segments_by_guid = {}
    for segment in _form3_segments(parsed["A"]["rows"]):
        a_segments_by_guid.setdefault(segment["guid"], []).append(segment)
    for segments in a_segments_by_guid.values():
        segments.sort(key=lambda item: item["stamps"][0] if item["stamps"] else 0)

    exempt_rows = set()
    for side in ("A", "B"):
        arm = parsed[side]["arm"]
        if arm is None:
            errors.append("arm-missing:" + side)
        else:
            result["arm"][side] = {k: arm[k] for k in ("env", "guidA", "guidB", "form", "on", "tc")}
            if arm["on"] != 1:
                errors.append("arm-off:" + side)
        for cap in parsed[side]["cap"]:
            # 到顶就是静默失证，不允许「剩下的样本看起来都对」把它洗成通过。
            result["cap"].append({"source": side, "ordinal": cap["ordinal"],
                                  "fields": dict(cap["fields"])})
            errors.append("cap:%s:%s:%s" % (
                side, cap["fields"].get("reason", "?"), cap["fields"].get("guid", "?")))
        clip_seen = {}
        playing_seen = {}
        for row in parsed[side]["rows"]:
            if row["v"]["readError"] is not None:
                errors.append("read-error:%s:%d:%s" % (
                    side, row["ordinal"], row["v"]["readError"]))
            value = row["v"]
            key = (row["guid"], row["inst"])
            playing_unknown = value["playing"] not in (0, 1)
            if playing_unknown and _startup_sentinel(row):
                allowed, reason = _startup_allowed(
                    side, row, clip_seen.get(key, False), playing_seen.get(key, False))
                if allowed and side == "B":
                    if _pending_live_segment(a_segments_by_guid, row) is not None:
                        allowed, reason = False, "b-pending-live-form3"
                if allowed:
                    exempt_rows.add((side, row["ordinal"]))
                    result["startupMissing"].append({
                        "source": side, "ordinal": row["ordinal"], "guid": row["guid"],
                        "inst": row["inst"], "wire": row["wire"], "tc": row["tc"],
                        "role": row["role"], "reason": "not-yet-playing"})
                else:
                    # 拒收原因只进新 diagnostic；错误码沿用原 value-unknown:playing，
                    # 旧结果与新结果的可比 errors 不做增删换名。
                    result["startupRejected"].append({
                        "source": side, "ordinal": row["ordinal"], "guid": row["guid"],
                        "inst": row["inst"], "wire": row["wire"], "tc": row["tc"],
                        "role": row["role"], "reason": reason})
            if _named_clip(row["fields"]):
                clip_seen[key] = True
            if value["playing"] == 1:
                # 本端实例历史单调：一旦真观测到 playing=1，后续 playing=0 也不复位。
                playing_seen[key] = True
            required = ("phantom", "force", "prevent", "overrideMaterial",
                        "bodyEnabled", "bodyActive")
            for name in required:
                if value[name] not in (0, 1):
                    errors.append("value-unknown:%s:%d:%s" % (side, row["ordinal"], name))
            if playing_unknown and (side, row["ordinal"]) not in exempt_rows:
                errors.append("value-unknown:%s:%d:playing" % (side, row["ordinal"]))
            if value["bodyAlpha"] is None or not 0 <= value["bodyAlpha"] <= 100:
                errors.append("value-unknown:%s:%d:bodyAlpha" % (side, row["ordinal"]))
            if value["height"] is None:
                errors.append("value-unknown:%s:%d:height" % (side, row["ordinal"]))
            if value["bodyShader"] in (None, "-"):
                errors.append("value-unknown:%s:%d:bodyShader" % (side, row["ordinal"]))
            if not 0 <= row["tc"] <= 0xffffffff or row["frameCount"] < 0 \
                    or not -1 <= row["wire"] <= 0xffff:
                errors.append("identity-domain:%s:%d" % (side, row["ordinal"]))
        role_bad = [row["ordinal"] for row in parsed[side]["rows"] if row["role"] != side]
        if role_bad:
            errors.append("role-mismatch:%s:%d:%s" % (side, len(role_bad), role_bad[0]))
        wrap = _wrap_seen(parsed[side]["rows"])
        if wrap is not None:
            errors.append("tick-wrap:%s:%d" % (side, wrap["ordinal"]))

    guids = {row["guid"] for side in ("A", "B") for row in parsed[side]["rows"]}
    for guid in sorted(guids - set(EXPECTED_GUIDS)):
        errors.append("unexpected-guid:" + guid)
    for guid in EXPECTED_GUIDS:
        if guid not in guids:
            errors.append("missing-guid:" + guid)

    a_rows = parsed["A"]["rows"]
    row_guids = {}
    wire_of = {}
    insts_by_wire = {}
    for row in a_rows:
        row_guids.setdefault(row["inst"], set()).add(row["guid"])
        wire_of.setdefault(row["inst"], set()).add(row["wire"])
    for inst, wires in wire_of.items():
        if len(wires) > 1:
            errors.append("a-identity-inst-multi-wire:%d:%s" % (inst, sorted(wires)))
    for inst, guidset in row_guids.items():
        if len(guidset) > 1:
            errors.append("a-identity-inst-multi-guid:%d" % inst)
    for inst, wires in wire_of.items():
        if len(wires) != 1:
            continue
        wire = next(iter(wires))
        if wire < 0:
            continue
        insts_by_wire.setdefault(wire, set()).add(inst)
    for wire, insts in insts_by_wire.items():
        if len(insts) > 1:
            errors.append("a-identity-wire-multi-inst:%d:%s" % (wire, sorted(insts)))

    b_insts = {}
    b_unbound = {}
    b_bound_individuals = set()
    for row in parsed["B"]["rows"]:
        if 0 <= row["wire"] <= 0xffff:
            b_insts.setdefault((row["guid"], row["wire"]), set()).add(row["inst"])
            b_bound_individuals.add((row["guid"], row["inst"]))
            continue
        # wire=-1 是本端未绑定，不是共同实体 ID：不参与冲突核，也不跨端配对。
        b_unbound.setdefault((row["guid"], row["inst"]), []).append(row)
    for (guid, wire), insts in b_insts.items():
        if len(insts) > 1:
            errors.append("b-identity-wire-multi-inst:%s:%d:%s" % (guid, wire, sorted(insts)))
    unbound_rows = 0
    for (guid, inst), rows in sorted(b_unbound.items()):
        series = sorted(rows, key=lambda r: r["ordinal"])
        bound_later = (guid, inst) in b_bound_individuals
        unbound_rows += len(series)
        for row in series:
            # wire=-1 是本端未绑定：完整保留逐行身份，不跨端配对、不生成 matched。
            result["unboundClient"].append({
                "source": "B", "ordinal": row["ordinal"], "guid": guid, "inst": inst,
                "wire": row["wire"], "tc": row["tc"], "paired": False,
                "boundLater": bound_later,
                "note": "wire=-1 未绑定：不跨端配对、不生成 matched、不借用本地 inst"})

    a_series = {}
    for row in a_rows:
        a_series.setdefault(row["inst"], []).append(row)
    for series in a_series.values():
        series.sort(key=lambda r: r["tc"])
    # 配对表与原实现逐值一致：启动缺证行仍按原 ordinal/tc 参与选择，
    # B 的 wire=-1 本就无法命中 A 的真实 wire 键，不额外改选样本。
    b_table = _index(parsed["B"]["rows"])

    def judge_request_pair(guid, wire, host_inst, host, client_row=None, audit=False, phase_required=True):
        """只按身份/时间选择，不按待检验的shader/phantom筛选；独立保留每条B异常。"""
        value = host["v"]
        entry = {"group": "request-client-audit" if audit else "request", "guid": guid,
                 "wire": wire, "hostInst": host_inst, "hostOrdinal": host["ordinal"],
                 "hostTc": host["tc"], "hostShader": value["bodyShader"],
                 "hostAlpha": value["bodyAlpha"], "hostHeight": value["height"],
                 "hostPhantom": value["phantom"], "phaseRequired": phase_required,
                 "candidateRows": 0, "matched": False, "clientTc": None,
                 "clientOrdinal": None, "clientShader": None, "clientAlpha": None,
                 "clientHeight": None, "fadeApplied": None, "fadeElapsed": None, "issues": []}
        issues = entry["issues"]
        candidates = [client_row] if client_row is not None else _lookup(
            b_table, (guid, wire), host["tc"], host["tc"] + PAIR_MS)
        entry["candidateRows"] = len(candidates)
        if not candidates:
            missing.append("no-client-sample:%s:%d" % (guid, host["tc"]))
        else:
            match = candidates[0]
            entry["matched"] = True
            client = match["v"]
            entry.update(clientTc=match["tc"], clientOrdinal=match["ordinal"],
                         clientShader=client["bodyShader"], clientAlpha=client["bodyAlpha"],
                         clientHeight=client["height"], fadeApplied=client["fadeApplied"],
                         fadeElapsed=client["fadeElapsed"])
            if client["phantom"] != 1 or client["bodyShader"] != value["bodyShader"]:
                issues.append("phantom-or-shader-mismatch")
            if phase_required:
                if client["fadeApplied"] not in (0, 1):
                    errors.append("fade-applied-unknown:%s:%d" % (guid, match["tc"]))
                elif client["fadeApplied"] != 0:
                    issues.append("fade-applied")
                if client["fadeElapsed"] is None:
                    errors.append("fade-elapsed-unknown:%s:%d" % (guid, match["tc"]))
                elif client["fadeElapsed"] != 0.0:
                    issues.append("fade-elapsed")
            if client["bodyAlpha"] is None or value["bodyAlpha"] is None:
                errors.append("alpha-unknown:%s:%d" % (guid, host["tc"]))
            elif abs(client["bodyAlpha"] - value["bodyAlpha"]) > ALPHA_TOLERANCE:
                issues.append("alpha-drift")
            if client["height"] is None or value["height"] is None:
                errors.append("height-unknown:%s:%d" % (guid, host["tc"]))
            elif abs(client["height"] - value["height"]) > HEIGHT_TOLERANCE:
                issues.append("height-diff")
            for key in ("bodyEnabled", "bodyActive"):
                if client[key] != value[key]:
                    issues.append(key + "-diff")
            shadow = {key: [value[key], client[key]] for key in SHADOW_KEYS}
            diff = {key: values for key, values in shadow.items() if values[0] != values[1]}
            entry["shadow"] = shadow
            result["shadowDiagnostic"].append({
                "guid": guid, "wire": wire, "hostTc": host["tc"], "clientTc": match["tc"],
                "hostOrdinal": host["ordinal"], "clientOrdinal": match["ordinal"],
                "values": shadow, "diff": diff})
        if issues:
            failures.append("request:%s:%d:%s" % (guid, host["tc"], ",".join(issues)))
        return entry

    def judge_normal_group(guid, wire, normal_inst, rows):
        """仅用已合格A消失连续段；B按时间首条对应，下降不能借用相位外样本。"""
        host_values = [row["v"]["bodyAlpha"] for row in rows]
        entry = {"group": "normal", "guid": guid, "wire": wire, "normalInst": normal_inst,
                 "hostSamples": len(rows), "hostMin": None, "hostMax": None,
                 "hostDrop": None, "clientMin": None, "clientMax": None, "clientDrop": None,
                 "phaseFirstTc": rows[0]["tc"], "phaseLastTc": rows[-1]["tc"],
                 "pairsListed": 0, "samples": [], "issues": []}
        issues = entry["issues"]
        if any(value is None for value in host_values):
            errors.append("normal-host-alpha-unknown:" + guid)
            return entry
        entry.update(hostMin=min(host_values), hostMax=max(host_values),
                     hostDrop=host_values[0] - host_values[-1])
        if len(rows) < 2 or max(host_values) - min(host_values) < NORMAL_MIN_DROP:
            missing.append("normal-alpha-flat:" + guid)
            return entry
        if entry["hostDrop"] < NORMAL_MIN_DROP:
            missing.append("normal-alpha-not-declining:" + guid)
            return entry
        client_values = []
        for host in rows:
            candidates = _lookup(b_table, (guid, wire), host["tc"], host["tc"] + PAIR_MS)
            entry["pairsListed"] += 1
            if not candidates:
                missing.append("normal-client-missing:%s:%d" % (guid, host["tc"]))
                continue
            match = candidates[0]
            sample = {"hostOrdinal": host["ordinal"], "clientOrdinal": match["ordinal"],
                      "hostTc": host["tc"], "clientTc": match["tc"],
                      "hostAlpha": host["v"]["bodyAlpha"], "clientAlpha": match["v"]["bodyAlpha"],
                      "hostShader": host["v"]["bodyShader"], "clientShader": match["v"]["bodyShader"]}
            entry["samples"].append(sample)
            if match["v"]["phantom"] != 0 or match["v"]["bodyShader"] != host["v"]["bodyShader"]:
                issues.append("client-shader-or-phantom:%d" % match["tc"])
            if match["v"]["bodyAlpha"] is None:
                errors.append("normal-client-alpha-unknown:%s:%d" % (guid, match["tc"]))
            else:
                client_values.append(match["v"]["bodyAlpha"])
        if len(client_values) >= 2:
            entry.update(clientMin=min(client_values), clientMax=max(client_values),
                         clientDrop=client_values[0] - client_values[-1])
            if entry["clientDrop"] < NORMAL_MIN_DROP:
                issues.append("client-alpha-flat")
            if abs(entry["clientMin"] - entry["hostMin"]) > ALPHA_TOLERANCE:
                issues.append("client-alpha-min-drift")
            if abs(entry["clientMax"] - entry["hostMax"]) > ALPHA_TOLERANCE:
                issues.append("client-alpha-max-drift")
        else:
            missing.append("normal-client-samples:" + guid)
        if issues:
            failures.append("normal:%s:%s" % (guid, ",".join(issues)))
        return entry

    for guid in EXPECTED_GUIDS:
        insts = sorted(inst for inst, series in a_series.items() if series[0]["guid"] == guid)
        if len(insts) != 2:
            errors.append("a-instance-count:%s:%d" % (guid, len(insts)))
            continue
        requests = [item for item in parsed["A"]["requests"] if item["guid"] == guid]
        for item in requests:
            good = (item["role"] == "A" and item["fields"].get("req") == "1"
                    and item["fields"].get("gate") == "ACCEPTED"
                    and str(item["fields"].get("after")) == "1"
                    and item["fields"].get("actorGuid", "-").lower() == guid
                    and item["inst"] in insts)
            if not good:
                errors.append("request-rejected:%s:%s" % (guid, item["fields"].get("gate")))
        accepted = [item for item in requests
                    if item["role"] == "A" and item["fields"].get("req") == "1"
                    and item["fields"].get("gate") == "ACCEPTED"
                    and str(item["fields"].get("after")) == "1"
                    and item["fields"].get("actorGuid", "-").lower() == guid
                    and item["inst"] in insts]
        if len(accepted) != 1:
            errors.append("request-not-accepted:%s:%d" % (guid, len(accepted)))
            continue
        request_inst = accepted[0]["inst"]
        normal_inst = [inst for inst in insts if inst != request_inst][0]
        request_rows = a_series[request_inst]
        normal_rows = a_series[normal_inst]
        request_wire = request_rows[0]["wire"]
        normal_wire = normal_rows[0]["wire"]
        if request_wire < 0 or normal_wire < 0:
            errors.append("a-wire-unknown:" + guid)
            continue
        if any(row["v"]["phantom"] == 1 for row in normal_rows):
            # 自然黑化的那一具不是控制组，不能拿它当 normal 基线。
            errors.append("normal-natural-phantom:%s:%d" % (guid, normal_inst))

        phantom_rows = [row for row in request_rows if row["v"]["phantom"] == 1]
        control_rows = [row for row in normal_rows if row["v"]["phantom"] == 0]
        request_run = _first_qualified(_runs(phantom_rows))
        normal_run = _first_qualified(_runs(control_rows))
        phase = {"guid": guid, "normalInst": normal_inst, "normalWire": normal_wire,
                 "requestInst": request_inst, "requestWire": request_wire,
                 "normalSamples": len(control_rows), "requestSamples": len(phantom_rows),
                 "normalNativeForm3": normal_run is not None,
                 "requestNativeForm3": request_run is not None,
                 "normalForm3Ms": (normal_run[-1]["tc"] - normal_run[0]["tc"]) if normal_run else None,
                 "requestForm3Ms": (request_run[-1]["tc"] - request_run[0]["tc"]) if request_run else None,
                 "normalForm3Rows": len(normal_run) if normal_run else 0,
                 "requestForm3Rows": len(request_run) if request_run else 0}
        result["phases"].append(phase)
        result["groups"].append({
            "guid": guid,
            "normal": {"inst": normal_inst, "wire": normal_wire},
            "request": {"inst": request_inst, "wire": request_wire}})
        if normal_run is None:
            missing.append("normal-native-form3:" + guid)
        if not phantom_rows:
            missing.append("request-phantom-rows:" + guid)
        elif request_run is None:
            missing.append("request-native-form3:" + guid)
        if normal_run is None or request_run is None:
            continue

        for host in phantom_rows:
            phase_required = (host["v"]["formAdapter"] == "keybullet"
                              and host["v"]["formState"] == 3 and host["v"]["playing"] == 1)
            result["pairs"].append(judge_request_pair(
                guid, request_wire, request_inst, host, phase_required=phase_required))
        host_stamps = [row["tc"] for row in phantom_rows]
        for _, client in zip(*b_table.get((guid, request_wire), ([], []))):
            previous = bisect.bisect_right(host_stamps, client["tc"]) - 1
            if previous < 0 or client["tc"] - host_stamps[previous] > PAIR_MS:
                continue
            host = phantom_rows[previous]
            phase_required = (host["v"]["formAdapter"] == "keybullet"
                              and host["v"]["formState"] == 3 and host["v"]["playing"] == 1)
            result["pairs"].append(judge_request_pair(
                guid, request_wire, request_inst, host, client_row=client,
                audit=True, phase_required=phase_required))
        result["pairs"].append(
            judge_normal_group(guid, normal_wire, normal_inst, normal_run))

    result["summary"] = {
        "guids": len(guids),
        "hostInstances": len(a_series),
        "clientInstances": len(b_bound_individuals),
        "clientUnboundInstances": len(b_unbound),
        "clientUnboundRows": unbound_rows,
        "startupMissingRows": len(result["startupMissing"]),
        "visRows": len(a_rows) + len(parsed["B"]["rows"]),
        "requestPairs": sum(1 for pair in result["pairs"] if pair.get("group") == "request"),
        "normalGroups": sum(1 for pair in result["pairs"] if pair.get("group") == "normal"),
        "shadowDiffs": len(result["shadowDiagnostic"]),
        "errors": len(errors), "failures": len(failures), "missing": len(missing),
    }

    if errors:
        result["status"] = "blocked"
    elif failures:
        result["status"] = "failed"
    elif missing:
        result["status"] = "partial"
    else:
        result["status"] = "passed"

    if out is not None and not result["writeRefused"]:
        try:
            with Path(out).open("x", encoding="utf-8") as handle:
                json.dump(result, handle, ensure_ascii=False, indent=2, allow_nan=False)
        except FileExistsError:
            errors.append("out-created-concurrently:" + out.name)
            result["writeRefused"] = True
            result["status"] = "blocked"
    return result


def main(argv=None):
    parser = argparse.ArgumentParser(description="KEYBULLET-VIS 两端只读可视对照")
    parser.add_argument("run", nargs="?", help="跑测 run 目录（含 A/realplay.log、B/realplay.log）")
    parser.add_argument("--out", help="输出 JSON 路径；必须不存在，且不能是输入文件")
    args = parser.parse_args(argv)
    if not args.run:
        parser.error("run directory required")
    result = analyze(Path(args.run), Path(args.out) if args.out else None)
    print(json.dumps(result, ensure_ascii=False, indent=2))
    return EXIT[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
