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
# ±2 s 只是在两端采样里**找**最接近的那条主机记录；票面「状态序列与时间差」的门限是 500 ms，
# 找到之后仍必须落在门限内（verifier 2026-10-31 反例：1000→3000 ms 曾判 passed）。
MAX_DELAY_MS = 500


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

    deltas, unpaired, mismatched, late = [], [], [], []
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
        # 找到最近的一条还不够：客机应用得太晚（> 500 ms）与「没对上」同性质，不能落进 deltas 当通过。
        if abs(best[0]) > MAX_DELAY_MS:
            late.append(r)
            continue
        delta, host = best
        deltas.append(delta)
        expected_gone = 1 if (host["flags"] & 2) else 0
        expected_collides = 0 if (host["flags"] & 4) else 1
        # ApplyEnemyForm writes BOTH fields for every adapter, so both are checked for every adapter.
        # 标志位本身也必须与主机那条完全相同：只看 gone/collides 会漏掉「客机那边 flags 变了、两个派生
        # 字段却恰好还算对」的情形（verifier 反例：host flags=0 / rx flags=2、gone=0 曾判通过）。
        if (host["state"] != r["state"] or host["flags"] != r["flags"]
                or r["gone"] != expected_gone or r["collides"] != expected_collides):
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
    for r in late:
        errors.append("late:" + r["guid"] + ":" + str(r["adapter"]))
    for bad in mismatched:
        errors.append("state-or-flag-mismatch:" + bad["client"]["guid"])

    deltas.sort()
    stats = {}
    if deltas:
        def pct(q):
            return deltas[min(len(deltas) - 1, int(math.floor(q * (len(deltas) - 1))))]
        stats = {"min": deltas[0], "p50": pct(.5), "p90": pct(.9), "max": deltas[-1], "count": len(deltas)}

    # A（verifier 反例）：`observed` 曾经并入全部 tx 的 GUID，于是「主机发过、客机一条都没收到」的 GUID
    # 被当成已观测；同轮还有别的 GUID 正常配对时整轮判 passed。观测只能由客机侧的接收证明。
    # 键是 (guid, adapter)，不是 guid：同一具可能同时挂两个适配器的记录（例如分组里的 TransformBehavior
    # 与组件上的控制器），只按 guid 差会把「另一个 adapter 一条 rx 都没有」吞掉。
    client_keys = set()
    for r in rx:
        client_keys.add((r["guid"], r["adapter"]))
    host_only = sorted({(r["guid"], r["adapter"]) for r in tx} - client_keys)
    for guid, adapter in host_only:
        errors.append("host-tx-without-client-rx:%s:%d" % (guid, adapter))
    observed = set(per_guid)
    unobserved = [g for g in roster if g not in observed]
    # adapter 轴单独报：名单里那一具收到了，但不是它的每一个 adapter 都被收到。
    unobserved_adapters = ["%s:%d" % (guid, adapter) for guid, adapter in host_only]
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
        "unpaired": len(unpaired), "late": len(late),
        "hostOnlyKeys": ["%s:%d" % (g, a) for g, a in host_only],
        "unobservedAdapters": unobserved_adapters,
        "mismatched": len(mismatched),
        "perGuid": per_guid, "errors": errors,
    }
    paired_ok = (tx and rx and not unpaired and not late and not host_only and not mismatched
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
    counted = [0]

    def ok(condition, label):
        counted[0] += 1
        assert condition, "SELF-TEST FAIL " + label

    def tx(guid, adapter, state, flags, tc, seq=1):
        return {"side": "tx", "id": 1, "guid": guid, "adapter": adapter, "state": state, "flags": flags,
                "seq": seq, "tc": tc, "gone": None, "collides": None}
    def rx(guid, adapter, state, flags, tc, gone=0, collides=1):
        return {"side": "rx", "id": 1, "guid": guid, "adapter": adapter, "state": state, "flags": flags,
                "seq": 1, "tc": tc, "gone": gone, "collides": collides}
    a = [tx("g", 5, 0, 0, 1000), tx("g", 5, 1, 6, 2000), tx("g", 5, 2, 0, 3000)]
    b = [rx("g", 5, 0, 0, 1050), rx("g", 5, 1, 6, 2050, gone=1, collides=0), rx("g", 5, 2, 0, 3050)]
    ok(analyze(a, b, ["g"])["status"] == "passed", "baseline passes")
    # 观察到的都对，但名单里还有一条 GUID 没有任何形态记录：整轮必须 partial，不是 passed。
    ok(analyze(a, b, ["g", "h"])["status"] == "partial", "unobserved roster guid is partial")
    ok(analyze(a, b, ["g"])["unobserved"] == [], "nothing unobserved")
    ok(analyze([], b)["status"] == "blocked", "no host rows is blocked")
    bad = [dict(r) for r in b]
    bad[1]["state"] = 0
    ok(analyze(a, bad)["status"] == "failed", "a different state fails")
    bad = [dict(r) for r in b]
    bad[1]["gone"] = 0
    ok(analyze(a, bad)["status"] == "failed", "apply-after gone mismatch fails")
    late = [dict(r, tc=r["tc"] + 5000) for r in b]
    ok(analyze(a, late)["status"] == "failed", "5s late fails")
    ok(analyze(a, [dict(r, guid="other") for r in b])["status"] == "failed", "wrong guid fails")
    # 以下是 verifier 2026-10-31 给出的三个反例，逐条固化成负控（每条都必须 failed）。
    # A：主机发过 h、客机一行都没收到，而 g 正常配对 —— 曾经判 passed。
    host_only = a + [tx("h", 5, 0, 0, 1200)]
    report = analyze(host_only, b, ["g", "h"])
    ok(report["status"] == "failed", "host-only guid is not observed")
    ok(report["hostOnlyKeys"] == ["h:5"], "host-only guid+adapter is named")
    # 名单里没有 h 也一样：主机发过就必须被客机看见。
    ok(analyze(host_only, b, ["g"])["status"] == "failed", "host-only guid fails without roster")
    # B：客机把 flags 改成 2（要求 gone=1）却报 gone=0 —— 曾经判 passed。
    forged = [dict(r) for r in b]
    forged[1]["flags"] = 2
    ok(analyze(a, forged, ["g"])["status"] == "failed", "a forged rx flag fails")
    # B2：客机 flags=2 且 gone=1，但 gone 与它自己那条 flags 的派生值不符（flags=0 时 gone=1）。
    forged = [dict(r) for r in b]
    forged[0]["gone"] = 1
    ok(analyze(a, forged, ["g"])["status"] == "failed", "gone that flags do not demand fails")
    # C：最近的主机记录在 500..2000 ms 之外 —— 曾经判 passed。单独一条记录最干净：
    # 主机只发一条、客机 1000 ms 后才应用，它既不是 unpaired（1 s ≤ 2 s 的寻找窗）也不该算对上。
    slow = analyze([tx("g", 5, 0, 0, 1000)], [rx("g", 5, 0, 0, 2000)], ["g"])
    ok(slow["status"] == "failed", "1s slack fails")
    ok(slow["late"] == 1 and slow["paired"] == 0, "1s slack is counted late, not paired")
    # 同一份多记录输入整体延迟 1200 ms：有的记录能就近对上、有的只能算晚，整轮必须 failed。
    lagged = [dict(r, tc=r["tc"] + 1200) for r in b]
    ok(analyze(a, lagged, ["g"])["status"] == "failed", "a whole lagged window fails")
    # 门限是「不超过 500 ms」；单条记录下边界最干净（多行输入整体平移会把后面的行推到「离下一台主机
    # 记录更近」，那是配对算法的正常行为，不是边界用例）。
    ok(analyze([tx("g", 5, 0, 0, 1000)], [rx("g", 5, 0, 0, 1400)], ["g"])["status"] == "passed",
       "400ms is inside the budget")
    ok(analyze([tx("g", 5, 0, 0, 1000)], [rx("g", 5, 0, 0, 1500)], ["g"])["status"] == "passed",
       "exactly 500ms is inside the budget")
    ok(analyze([tx("g", 5, 0, 0, 1000)], [rx("g", 5, 0, 0, 1501)], ["g"])["status"] == "failed",
       "501ms is outside the budget")
    # R1：同一具的 tx 落在两个 adapter 上，客机只收到其中一个 —— 必须 failed 并点名缺的那个 adapter。
    two = [tx("g", 5, 0, 0, 1000), tx("g", 3, 0, 0, 1000)]
    one = [rx("g", 5, 0, 0, 1050)]
    report = analyze(two, one, ["g"])
    ok(report["status"] == "failed", "an adapter with no client rx fails")
    ok(report["unobservedAdapters"] == ["g:3"], "the missing adapter is named")
    print("ENEMY_FORM_TRACE_SELF_TEST checks=%d passed=%d" % (counted[0], counted[0]))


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
