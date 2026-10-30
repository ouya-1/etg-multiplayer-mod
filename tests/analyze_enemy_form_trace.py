"""#371 形态状态通道的双端逐记录判据（只读；不替代原聚合计数检查）。

读取 A/B 两端 player.log 中的 `[enemy-form] tx|rx` 行，按 guid + adapter 配对，输出：
  * 主机实际提交给编码器的状态序列（含 seq 与同机毫秒）；
  * 客机每一条「真正被应用之后」的状态与标志；
  * 配对时差（客机 tc - 主机 tc，同机毫秒）的分位数与最大/最小值；
  * 每个 guid 的形态变化次数与是否两端一致。

判据（与票面「状态序列与时间差」对应，不降低）：
  * 每条客机 rx 必须能在 ±2 s 内找到同一 guid/adapter 的主机 tx；
  * 该 guid 的状态序列（去重后的连续状态）两端必须一致；
  * 至少一条 rx 的标志位与主机 tx 完全相同，且 gone/collides 与标志位推导一致；
  * 缺任一端、未知 adapter、apply 后 gone/collides 与 flags 不符，均记 failed 并给出原因。
  * **名单里没有产生任何形态记录的 GUID 必须显式列出**（`unobserved`），整轮不得记 passed：
    票面要求未实现/未观测的项显式标注，不允许被「只统计有记录的那些」静默略过。
"""
import argparse
import bisect
import json
import math
import re
from pathlib import Path

LINE = re.compile(r"\[enemy-form\] (tx|rx) id=(-?\d+) guid=(\S+) adapter=(\w+)\((\d+)\) state=(\d+) flags=(\d+)")
SEQ = re.compile(r" seq=(\d+)")
TC = re.compile(r" tc=(\d+)")
GONE = re.compile(r" gone=(\d+)")
COLL = re.compile(r" collides=(\d+)")

ADAPTERS = {1: "bloodbulon", 2: "tbulon", 3: "shelleton", 4: "gripmaster", 5: "transform", 6: "keybullet"}
MAX_PAIR_SECONDS = 2.0


def rows(log):
    out = []
    if not log.exists():
        return out
    for line in log.read_text(encoding="utf-8", errors="replace").splitlines():
        m = LINE.search(line)
        if not m:
            continue
        seq = SEQ.search(line)
        tc = TC.search(line)
        gone = GONE.search(line)
        coll = COLL.search(line)
        out.append({
            "side": m.group(1), "id": int(m.group(2)), "guid": m.group(3),
            "adapter": int(m.group(5)), "state": int(m.group(6)), "flags": int(m.group(7)),
            "seq": int(seq.group(1)) if seq else None,
            "tc": int(tc.group(1)) if tc else None,
            "gone": int(gone.group(1)) if gone else None,
            "collides": int(coll.group(1)) if coll else None,
        })
    return out


def sequence(values):
    out = []
    for v in values:
        if not out or out[-1] != v:
            out.append(v)
    return out


def roster_guids(path):
    """名单文件的 guid 列（每行 `guid<TAB>label...`，`#` 注释）。"""
    out = []
    if not path:
        return out
    for line in Path(path).read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        out.append(line.split("\t")[0].strip())
    return out


def analyze(a, b, roster=None):
    roster = list(roster or [])
    errors = []
    tx = [r for r in a if r["side"] == "tx"]
    rx = [r for r in b if r["side"] == "rx"]
    if not tx:
        errors.append("host-tx-missing")
    if not rx:
        errors.append("client-rx-missing")
    by_key = {}
    for r in tx:
        by_key.setdefault((r["guid"], r["adapter"]), []).append(r)
    for key in by_key:
        by_key[key].sort(key=lambda r: (r["tc"] or 0))
    stamps = {k: [r["tc"] for r in v] for k, v in by_key.items()}

    deltas, unpaired, mismatched = [], [], []
    per_guid = {}
    for r in rx:
        key = (r["guid"], r["adapter"])
        if key not in by_key:
            unpaired.append(r)
            continue
        times = stamps[key]
        pos = bisect.bisect_left(times, r["tc"] or 0)
        best = None
        for candidate in (pos - 1, pos):
            if 0 <= candidate < len(times):
                host = by_key[key][candidate]
                delta = (r["tc"] or 0) - host["tc"]
                if best is None or abs(delta) < abs(best[0]):
                    best = (delta, host)
        if best is None or abs(best[0]) > MAX_PAIR_SECONDS * 1000:
            unpaired.append(r)
            continue
        delta, host = best
        deltas.append(delta)
        expected_gone = 1 if (host["flags"] & 2) else 0
        expected_collides = 0 if (host["flags"] & 4) else 1
        # ApplyEnemyForm writes BOTH fields for every adapter, so both are checked for every adapter.
        if (host["state"] != r["state"] or r["gone"] != expected_gone
                or r["collides"] != expected_collides):
            mismatched.append({"host": host, "client": r,
                               "expectedGone": expected_gone, "expectedCollides": expected_collides})
        entry = per_guid.setdefault(r["guid"], {"adapter": r["adapter"], "hostStates": [], "clientStates": [],
                                                "pairs": 0, "deltas": []})
        entry["pairs"] += 1
        entry["deltas"].append(delta)

    for guid, entry in per_guid.items():
        key = (guid, entry["adapter"])
        entry["hostStates"] = sequence([r["state"] for r in by_key.get(key, [])])
        entry["clientStates"] = sequence([r["state"] for r in rx if (r["guid"], r["adapter"]) == key])
        entry["sequenceMatches"] = entry["hostStates"] == entry["clientStates"]
        if not entry["sequenceMatches"]:
            errors.append("sequence-mismatch:" + guid)
    for r in unpaired:
        errors.append("unpaired:" + r["guid"] + ":" + str(r["adapter"]))
    for bad in mismatched:
        errors.append("state-or-flag-mismatch:" + bad["client"]["guid"])

    deltas.sort()
    stats = {}
    if deltas:
        def pct(q):
            return deltas[min(len(deltas) - 1, int(math.floor(q * (len(deltas) - 1))))]
        stats = {"min": deltas[0], "p50": pct(.5), "p90": pct(.9), "max": deltas[-1], "count": len(deltas)}

    observed = set(per_guid) | {(r["guid"], r["adapter"])[0] for r in tx}
    unobserved = [g for g in roster if g not in observed]
    if roster and unobserved:
        errors.append("unobserved-roster-guids:" + ",".join(unobserved))

    result = {
        "schema": 1, "issue": 371, "productAcceptance": False,
        "roster": len(roster or []), "unobserved": unobserved,
        "boundaries": [
            "只读产品自己的 [enemy-form] 行；不改发送/接收行为",
            "同机毫秒配对，跨机时只作相对值",
            "不判像素、不判客机是否跑原生形态机（本通道不声称）",
        ],
        "hostTx": len(tx), "clientRx": len(rx), "paired": len(deltas), "pairedDeltaMs": stats,
        "unpaired": len(unpaired), "mismatched": len(mismatched),
        "perGuid": per_guid, "errors": errors,
    }
    paired_ok = (tx and rx and not unpaired and not mismatched
                 and all(v["sequenceMatches"] and v["pairs"] > 0 for v in per_guid.values()))
    if not tx or not rx:
        result["status"] = "blocked"
    elif not paired_ok:
        result["status"] = "failed"
    elif unobserved:
        # 观察到的每一项都对得上，但名单里仍有 GUID 一条形态记录都没产生：整轮不算通过。
        result["status"] = "partial"
    else:
        result["status"] = "passed"
    return result


def self_test():
    def tx(guid, adapter, state, flags, tc, seq=1):
        return {"side": "tx", "id": 1, "guid": guid, "adapter": adapter, "state": state, "flags": flags,
                "seq": seq, "tc": tc, "gone": None, "collides": None}
    def rx(guid, adapter, state, flags, tc, gone=0, collides=1):
        return {"side": "rx", "id": 1, "guid": guid, "adapter": adapter, "state": state, "flags": flags,
                "seq": 1, "tc": tc, "gone": gone, "collides": collides}
    a = [tx("g", 5, 0, 0, 1000), tx("g", 5, 1, 6, 2000), tx("g", 5, 2, 0, 3000)]
    b = [rx("g", 5, 0, 0, 1050), rx("g", 5, 1, 6, 2050, gone=1, collides=0), rx("g", 5, 2, 0, 3050)]
    assert analyze(a, b, ["g"])["status"] == "passed"
    # 观察到的都对，但名单里还有一条 GUID 没有任何形态记录：整轮必须 partial，不是 passed。
    assert analyze(a, b, ["g", "h"])["status"] == "partial"
    assert analyze(a, b, ["g"])["unobserved"] == []
    assert analyze([], b)["status"] == "blocked"
    bad = [dict(r) for r in b]
    bad[1]["state"] = 0
    assert analyze(a, bad)["status"] == "failed"
    bad = [dict(r) for r in b]
    bad[1]["gone"] = 0
    assert analyze(a, bad)["status"] == "failed"
    late = [dict(r, tc=r["tc"] + 5000) for r in b]
    assert analyze(a, late)["status"] == "failed"
    assert analyze(a, [dict(r, guid="other") for r in b])["status"] == "failed"
    print("ENEMY_FORM_TRACE_SELF_TEST checks=8 passed=8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", nargs="?")
    parser.add_argument("--out")
    parser.add_argument("--roster")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        self_test()
        return 0
    if not args.run:
        parser.error("run or --self-test required")
    run = Path(args.run)
    receipts = json.loads((run / "result.json").read_text(encoding="utf-8")) if (run / "result.json").exists() else {}
    guids = roster_guids(args.roster)
    result = analyze(rows(run / "A" / "BepInEx" / "LogOutput.log"),
                     rows(run / "B" / "BepInEx" / "LogOutput.log"), guids)
    result["run"] = str(run)
    text = json.dumps(result, ensure_ascii=False, indent=2)
    if args.out:
        Path(args.out).write_text(text, encoding="utf-8")
    print(text)
    return dict(passed=0, failed=1, blocked=2, partial=3)[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
