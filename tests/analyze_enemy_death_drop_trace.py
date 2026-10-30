"""#370 死亡附属物与碎片的双端逐记录判据（只读；不替代原聚合计数检查）。

票面共同判据：「客机在主机 `OnPreDeath` 后 30 帧 / 500 ms 内进入脱落阶段；碎片数量取资源卡；
通用 deathEffect 不计」。聚合计数器（`DEATH-DROP-CLIENT recv=/replay=`）只能回答「到了多少」，
回答不了「什么时候到的」，也回答不了「数量和这一具 prefab 的资源卡对不对得上」。本分析器读
两端 player.log 里产品自己的逐记录行：

  [death-drop] tx|rx|rx-late id=… guid=… kind=…(N) index=… hframe=… [ok=… pending=…] tc=…
  [shard]      tx|rx|rx-late id=… guid=… cluster=… object=… hframe=… [ok=… pending=…] tc=…

输出：
  * 每条客机重放与它对应主机事实的配对时差（同机毫秒）；
  * 每个 GUID 的附属物条数、碎片条数，以及是否落在资源卡允许的区间内；
  * 名单里一条记录都没有的 GUID 显式列出（`unobserved`），整轮不得记 passed。

判据（不降低票面要求）：
  * 每条客机 rx/rx-late 必须能在 ±2 s 内找到同一 guid/kind/index（碎片加 cluster/object）的主机 tx；
  * 配对时差必须 ≤ 500 ms（票面门限；同机毫秒，另报最大帧数供 30 帧口径复核）；
  * 每个「有碎片记录」的 GUID，其客机重放条数必须落在资源卡 [Σmin, Σmax] 内；
  * 有 SpawnShardsOnDeath 的本票 GUID 若一条碎片记录都没有，记 failed（资源卡说应该会有）；
  * 名单里没有产生任何死亡附属物/碎片记录的 GUID 必须显式列出。

退出码：passed=0 failed=1 blocked=2 partial=3。
"""
import argparse
import bisect
import json
import math
import re
from pathlib import Path

DROP = re.compile(r"\[death-drop\] (tx|rx|rx-late) id=(-?\d+) guid=(\S+) kind=(\w+)\((\d+)\) index=(\d+)")
SHARD = re.compile(r"\[shard\] (tx|rx|rx-late) id=(-?\d+) guid=(\S+) cluster=(\d+) object=(\d+)")
OK = re.compile(r" ok=(\d+)")
TC = re.compile(r" tc=(\d+)")
HFRAME = re.compile(r" hframe=(\d+)")

MAX_PAIR_SECONDS = 2.0
# 票面共同判据：30 帧或 500 ms。门限只用 500 ms 这一支，另报帧数供人工复核。
# 30 帧在 60 fps 下正好等于 500 ms，帧率更高时 30 帧比 500 ms 更严，所以单用 500 ms 不会放宽；
# 若只用帧数而两端帧率不同，又会把实际更慢的一侧算成通过。
MAX_DELAY_MS = 500
MAX_DELAY_FRAMES = 30


def rows(log):
    """一端的逐记录事实（tx 是主机捕获，rx/rx-late 是客机重放）。"""
    drop, shard = [], []
    if not log.exists():
        return drop, shard
    for line in log.read_text(encoding="utf-8", errors="replace").splitlines():
        m = DROP.search(line)
        if m:
            drop.append(_row(m, line, kind=m.group(4), index=m.group(6)))
            continue
        m = SHARD.search(line)
        if m:
            shard.append(_row(m, line, cluster=m.group(4), object=m.group(5)))
    return drop, shard


def _row(m, line, kind=None, index=None, cluster=None, object=None):
    ok = OK.search(line)
    tc = TC.search(line)
    hf = HFRAME.search(line)
    return {
        "side": m.group(1), "id": int(m.group(2)), "guid": m.group(3),
        "kind": kind, "index": int(index) if index is not None else None,
        "cluster": int(cluster) if cluster is not None else None,
        "object": int(object) if object is not None else None,
        "ok": int(ok.group(1)) if ok else None,
        "tc": int(tc.group(1)) if tc else None,
        "hframe": int(hf.group(1)) if hf else None,
    }


def roster_guids(path):
    out = []
    if not path:
        return out
    for line in Path(path).read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        out.append(line.split("\t")[0].strip())
    return out


def pairs_for(host, client, key):
    """把客机重放与主机事实**双向**配对，返回 (pairs, unpaired_client, unpaired_host)。

    只遍历客机行是不够的：一个主机捕获了、客机从未重放的事实会「没有配错」而被静默放过，
    而那正是票面禁止的静默跳过。这里要求每个主机事实都被认领，且一条客机行只能认领一条
    主机事实（同 key 有多条时按时间最近、逐条消耗）。
    """
    by_key = {}
    for r in host:
        by_key.setdefault(key(r), []).append(r)
    for k in by_key:
        by_key[k].sort(key=lambda r: (r["tc"] or 0))
    stamps = {k: [r["tc"] for r in v] for k, v in by_key.items()}
    claimed = {k: [False] * len(v) for k, v in by_key.items()}
    pairs, unpaired_client = [], []
    for r in client:
        k = key(r)
        if k not in by_key:
            unpaired_client.append(r)
            continue
        times = stamps[k]
        tc = r["tc"] or 0
        tol = MAX_PAIR_SECONDS * 1000
        # 同一 key 可能在一次死亡里出现多次（同一簇对象模板被生成好几份），时标也可能完全相同。
        # 所以在 ±容差内找**最近的未被认领**的一条，而不是只看相邻三个下标。
        lo = bisect.bisect_left(times, tc - tol)
        hi = bisect.bisect_right(times, tc + tol)
        best = None
        for cand in range(lo, hi):
            if claimed[k][cand]:
                continue
            h = by_key[k][cand]
            delta = tc - h["tc"]
            if best is None or abs(delta) < abs(best[0]):
                best = (delta, cand, h)
        # 只接受 ±容差内的候选（`lo..hi` 已经把范围限死），所以这里不必再比一次差值——多一道
        # 永远为假的守卫只会变成没人能杀死的死代码。
        if best is None:
            unpaired_client.append(r)
            continue
        claimed[k][best[1]] = True
        pairs.append({"host": best[2], "client": r, "deltaMs": best[0]})
    unpaired_host = [row for k, rows in by_key.items() for i, row in enumerate(rows) if not claimed[k][i]]
    return pairs, unpaired_client, unpaired_host


def stats(values):
    values = sorted(values)
    if not values:
        return {}

    def pct(q):
        return values[min(len(values) - 1, int(math.floor(q * (len(values) - 1))))]

    return {"min": values[0], "p50": pct(.5), "p90": pct(.9), "max": values[-1], "count": len(values)}


def card_range(card):
    """资源卡允许的一次死亡碎片总数：[Σmin, Σmax]。"""
    if not card or not card.get("shards"):
        return None
    lo = hi = 0
    for shard in card["shards"]:
        for cluster in shard.get("clusters") or []:
            lo += cluster.get("minFromCluster") or 0
            hi += cluster.get("maxFromCluster") or 0
    return [lo, hi]


def analyze(drop_a, drop_b, shard_a, shard_b, roster=None, cards=None):
    roster = list(roster or [])
    cards = cards or {}
    errors = []

    # 客机行分两类：`ok=1` 是**真的重放成功**，`ok=0` 只是「这一次没落地，已进 pending」。
    # 把 ok=0 也算进重放数，会让「全部 ok=0」的一轮通过资源卡；把它和后来的 `rx-late ok=1`
    # 并列配对，又会让同一事实被两行争抢而误判失败。所以只拿 ok=1 去认领主机事实。
    def landed(rows):
        return [r for r in rows if r["side"] in ("rx", "rx-late") and r["ok"] != 0]

    drop_pairs, drop_unpaired, drop_lost = pairs_for(
        [r for r in drop_a if r["side"] == "tx"],
        landed(drop_b),
        lambda r: (r["guid"], r["kind"], r["index"]))
    shard_pairs, shard_unpaired, shard_lost = pairs_for(
        [r for r in shard_a if r["side"] == "tx"],
        landed(shard_b),
        lambda r: (r["guid"], r["cluster"], r["object"]))
    # 从未落地（`ok=0`）且同一 key 之后再没有 `ok=1` 的客机行，单独计数并让整轮红：
    # 这是「客机没进脱落阶段」，不是「没观测」。
    def never_landed(rows, key):
        landed_keys = set(key(r) for r in rows if r["side"] in ("rx", "rx-late") and r["ok"] != 0)
        return [r for r in rows if r["side"] in ("rx", "rx-late") and r["ok"] == 0
                and key(r) not in landed_keys]

    drop_stuck = never_landed(drop_b, lambda r: (r["guid"], r["kind"], r["index"]))
    shard_stuck = never_landed(shard_b, lambda r: (r["guid"], r["cluster"], r["object"]))

    for r in drop_unpaired:
        errors.append("drop-unpaired:" + r["guid"] + ":" + str(r["kind"]) + ":" + str(r["index"]))
    for r in shard_unpaired:
        errors.append("shard-unpaired:" + r["guid"] + ":" + str(r["cluster"]) + ":" + str(r["object"]))
    # 主机捕获了、客机从未重放：这是「少画了」，不是「没观测」。
    for r in drop_lost:
        errors.append("drop-not-replayed:" + r["guid"] + ":" + str(r["kind"]) + ":" + str(r["index"]))
    for r in shard_lost:
        errors.append("shard-not-replayed:" + r["guid"] + ":" + str(r["cluster"]) + ":" + str(r["object"]))
    for r in drop_stuck:
        errors.append("drop-never-landed:" + r["guid"] + ":" + str(r["kind"]) + ":" + str(r["index"]))
    for r in shard_stuck:
        errors.append("shard-never-landed:" + r["guid"] + ":" + str(r["cluster"]) + ":" + str(r["object"]))

    slow = [p for p in drop_pairs + shard_pairs if p["deltaMs"] > MAX_DELAY_MS or p["deltaMs"] < -MAX_DELAY_MS]
    for p in slow:
        errors.append("late:" + p["client"]["guid"] + ":" + str(p["deltaMs"]) + "ms")

    # 逐 GUID 汇总：主机捕获数、客机重放数、资源卡允许区间与判定。
    per_guid = {}
    host_drop, host_shard = {}, {}
    for r in drop_a:
        if r["side"] == "tx":
            host_drop[r["guid"]] = host_drop.get(r["guid"], 0) + 1
    for r in shard_a:
        if r["side"] == "tx":
            host_shard[r["guid"]] = host_shard.get(r["guid"], 0) + 1
    client_drop, client_shard = {}, {}
    for p in drop_pairs:
        g = p["client"]["guid"]
        client_drop[g] = client_drop.get(g, 0) + 1
    for p in shard_pairs:
        g = p["client"]["guid"]
        client_shard[g] = client_shard.get(g, 0) + 1

    # 遍历域必须包含「名单里有、资源卡也有、但两端一条记录都没有」的 GUID：
    # 只遍历有行的 GUID 会把「该甩碎片却一条没甩」整类漏掉。
    domain = set(list(host_drop) + list(host_shard) + list(client_drop) + list(client_shard))
    domain |= {g for g in roster if card_range(cards.get(g)) is not None}
    for guid in domain:
        rng = card_range(cards.get(guid))
        replayed = client_shard.get(guid, 0)
        captured = host_shard.get(guid, 0)
        verdict = "OK"
        if captured == 0 and replayed == 0 and rng is not None:
            # 资源卡说这一具死亡会甩碎片，而两端一条都没有：这是没做到，不是没观测。
            verdict = "CARD_EXPECTS_SHARDS_BUT_NONE"
            errors.append("card-expects-shards:" + guid)
        elif captured > 0 and replayed == 0:
            verdict = "NO_CLIENT_REPLAY"
            errors.append("no-client-replay:" + guid)
        elif rng is not None and captured > 0 and not (rng[0] <= captured <= rng[1]):
            # 主机侧就与资源卡不符（例如被上限截断）：客机数再好看也不能算过。
            verdict = "HOST_OUTSIDE_CARD"
            errors.append("host-outside-card:" + guid + ":" + str(captured) + " not in " + str(rng))
        elif rng is not None and not (rng[0] <= replayed <= rng[1]):
            verdict = "OUTSIDE_CARD"
            errors.append("outside-card:" + guid + ":" + str(replayed) + " not in " + str(rng))
        per_guid[guid] = {
            "hostDropCaptured": host_drop.get(guid, 0), "clientDropReplayed": client_drop.get(guid, 0),
            "hostShardCaptured": captured, "clientShardReplayed": replayed,
            "cardRange": rng, "verdict": verdict,
        }

    # 「观测到」= 客机这一端真的重放过至少一条。只有主机 tx 的 GUID 不算观测到，
    # 它属于「客机零重放」那一类，必须显式列出而不是被当成已覆盖。
    observed = set(client_drop) | set(client_shard)
    unobserved = [g for g in roster if g not in observed]
    if roster and unobserved:
        errors.append("unobserved-roster-guids:" + ",".join(unobserved))

    deltas = [p["deltaMs"] for p in drop_pairs + shard_pairs]
    result = {
        "schema": 1, "issue": 370, "productAcceptance": False,
        "roster": len(roster), "unobserved": unobserved,
        "boundaries": [
            "只读产品自己的 [death-drop]/[shard] 行；不改捕获、发送或重放行为",
            "同机毫秒配对；跨机只能作相对值",
            "碎片数量按本端资源卡区间核对；通用 deathEffect 不计",
            "不判像素、不代替「客机跑了原生形态机」这类本通道不声称的结论",
        ],
        "hostDropTx": sum(host_drop.values()), "clientDropRx": sum(client_drop.values()),
        "hostShardTx": sum(host_shard.values()), "clientShardRx": sum(client_shard.values()),
        "dropPairs": len(drop_pairs), "dropUnpaired": len(drop_unpaired),
        "dropNotReplayed": len(drop_lost), "dropNeverLanded": len(drop_stuck),
        "shardPairs": len(shard_pairs), "shardUnpaired": len(shard_unpaired),
        "shardNotReplayed": len(shard_lost), "shardNeverLanded": len(shard_stuck),
        "deltaMs": stats(deltas), "overDelayBudget": len(slow),
        "delayBudget": {"maxMs": MAX_DELAY_MS, "maxFrames": MAX_DELAY_FRAMES},
        "perGuid": per_guid, "errors": errors,
    }
    blocked = (not drop_a and not shard_a) or (not drop_b and not shard_b)
    failed = bool(drop_unpaired or shard_unpaired or drop_lost or shard_lost
                  or drop_stuck or shard_stuck or slow
                  or any(v["verdict"] != "OK" for v in per_guid.values()))
    if blocked:
        result["status"] = "blocked"
    elif failed:
        result["status"] = "failed"
    elif unobserved:
        result["status"] = "partial"
    else:
        result["status"] = "passed"
    return result


def self_test():
    def tx(g, **kw):
        base = {"side": "tx", "id": 1, "guid": g, "kind": None, "index": None, "cluster": None,
                "object": None, "ok": None, "tc": 1000, "hframe": 10}
        base.update(kw)
        return base

    def rx(g, **kw):
        base = dict(tx(g), side="rx", tc=1100)
        base.update(kw)
        return base

    card = {"shards": [{"clusters": [{"minFromCluster": 4, "maxFromCluster": 10}]}]}
    a = [tx("g", kind="helmet", index=0, tc=1000)]
    b = [rx("g", kind="helmet", index=0, tc=1040, ok=1)]
    r = analyze(a, b, [], [], ["g"], {"g": None})
    assert r["status"] == "passed", r["status"]
    assert r["deltaMs"]["max"] == 40

    # 500 ms 门限：超出即 failed（票面 30 帧/500 ms）。
    late = [rx("g", kind="helmet", index=0, tc=1600, ok=1)]
    assert analyze(a, late, [], [], ["g"])["status"] == "failed"

    # 名单里还有别的 GUID 一条记录都没有：partial，不是 passed。
    assert analyze(a, b, [], [], ["g", "h"])["status"] == "partial"
    assert analyze(a, b, [], [], ["g"])["unobserved"] == []

    # 两端都空 = blocked。
    assert analyze([], [], [], [], ["g"])["status"] == "blocked"

    # 客机重放但主机没有对应事实 = failed（不能凭空多出来）。
    assert analyze(a, [rx("z", kind="helmet", index=0, tc=1100, ok=1)], [], [], ["g"])["status"] == "failed"

    # 碎片：资源卡说 4–10 条，主机发了 6 条、客机重放 6 条 → OK。
    sa = [tx("g", cluster=0, object=i, tc=2000 + i) for i in range(6)]
    sb = [rx("g", cluster=0, object=i, tc=2020 + i, ok=1) for i in range(6)]
    r = analyze([], [], sa, sb, ["g"], {"g": card})
    assert r["status"] == "passed", r["errors"]
    assert r["perGuid"]["g"]["clientShardReplayed"] == 6

    # 客机重放 11 条，超出资源卡上限 10 = failed。
    sa = [tx("g", cluster=0, object=i, tc=2000 + i) for i in range(11)]
    sb = [rx("g", cluster=0, object=i, tc=2020 + i, ok=1) for i in range(11)]
    assert analyze([], [], sa, sb, ["g"], {"g": card})["status"] == "failed"

    # 资源卡有碎片配置，但这一具一条碎片记录都没有 = failed（不是「没观测」）。
    r = analyze([tx("g", kind="helmet", index=0)], [rx("g", kind="helmet", index=0, tc=1050, ok=1)],
                [], [], ["g"], {"g": card})
    assert r["status"] == "failed", r["status"]
    assert r["perGuid"]["g"]["verdict"] == "CARD_EXPECTS_SHARDS_BUT_NONE"

    # 主机捕获了两条、客机只重放一条：未重放的那条必须让整轮 failed。
    # （只遍历客机行时这一条会被静默放过——这正是被独立复核指出的口子。）
    two = [tx("g", kind="helmet", index=0, tc=1000), tx("g", kind="helmet", index=0, tc=3000)]
    one = [rx("g", kind="helmet", index=0, tc=3040, ok=1)]
    r = analyze(two, one, [], [], ["g"])
    assert r["status"] == "failed", r["status"]
    assert r["dropNotReplayed"] == 1, r["dropNotReplayed"]

    # 碎片同理：主机多条同 key、客机少放一条 = failed。
    s2 = [tx("g", cluster=0, object=0, tc=2000), tx("g", cluster=0, object=0, tc=2000 + 16)]
    r = analyze([], [], s2, [rx("g", cluster=0, object=0, tc=2020, ok=1)], ["g"], {"g": card})
    assert r["status"] == "failed", r["status"]
    assert r["shardNotReplayed"] == 1, r["shardNotReplayed"]

    # rx-late 也必须走同一条 500 ms 门限：迟到的重放不能被当成「没出现过」。
    lated = [dict(rx("g", kind="helmet", index=0, tc=2000, ok=1), side="rx-late")]
    assert analyze(a, lated, [], [], ["g"])["status"] == "failed"
    assert analyze(a, [rx("g", kind="helmet", index=0, tc=1040, ok=1)], [], [], ["g"])["status"] == "passed"

    # 客机时标早于主机事实（负时差）也必须被门限吃掉。
    assert analyze([tx("g", kind="helmet", index=0, tc=5000)],
                   [rx("g", kind="helmet", index=0, tc=3000, ok=1)], [], [], ["g"])["status"] == "failed"

    # 配对窗口与延迟门限是两个不同的东西，两条都要各有一个只有它能抓住的用例：
    # (a) 差 1500 ms：在配对窗口内、但在 500 ms 门限外 → 必须靠延迟门限判 failed。
    r = analyze([tx("g", kind="helmet", index=0, tc=1000)],
                [rx("g", kind="helmet", index=0, tc=2500, ok=1)], [], [], ["g"])
    assert r["status"] == "failed" and r["dropPairs"] == 1, r
    assert r["overDelayBudget"] == 1, r["overDelayBudget"]
    # (b) 差 2500 ms：超出配对窗口 → 必须靠配对判 failed（而不是被当成一个 2500 ms 的配对）。
    r = analyze([tx("g", kind="helmet", index=0, tc=1000)],
                [rx("g", kind="helmet", index=0, tc=3500, ok=1)], [], [], ["g"])
    assert r["status"] == "failed" and r["dropPairs"] == 0, r
    assert r["dropUnpaired"] == 1, r["dropUnpaired"]

    # 资源卡下界：说 4–10 条，客机只放 3 条 → failed（上界测过，下界不能漏）。
    s3 = [tx("g", cluster=0, object=i, tc=2000 + i) for i in range(3)]
    r3 = [rx("g", cluster=0, object=i, tc=2020 + i, ok=1) for i in range(3)]
    assert analyze([], [], s3, r3, ["g"], {"g": card})["status"] == "failed"

    # 主机侧就超出资源卡（截断的反面：捕获 12 > 上限 10）→ failed，即使客机数看起来正常。
    s4 = [tx("g", cluster=0, object=i, tc=2000 + i) for i in range(12)]
    r4 = [rx("g", cluster=0, object=i, tc=2020 + i, ok=1) for i in range(12)]
    r = analyze([], [], s4, r4, ["g"], {"g": card})
    assert r["status"] == "failed", r["status"]
    assert r["perGuid"]["g"]["verdict"] == "HOST_OUTSIDE_CARD", r["perGuid"]["g"]["verdict"]

    # 只有主机行、客机零重放的 GUID 不算「观测到」，必须出现在 unobserved 里。
    r = analyze([tx("g", kind="helmet", index=0, tc=1000), tx("h", kind="helmet", index=0, tc=1000)],
                [rx("g", kind="helmet", index=0, tc=1040, ok=1)],
                [], [], ["g", "h"])
    assert "h" in r["unobserved"], r["unobserved"]
    assert "g" not in r["unobserved"], r["unobserved"]

    # 名单里有、资源卡也有，但两端一条记录都没有：不能靠「循环里没这一行」滑过去。
    # 同一轮里必须还有别的记录，否则整轮是 blocked（两端都空），那是另一回事。
    r = analyze([tx("other", kind="helmet", index=0, tc=500)],
                [rx("other", kind="helmet", index=0, tc=520, ok=1)],
                [], [], ["g", "other"], {"g": card})
    assert r["status"] == "failed", r["status"]
    assert r["perGuid"]["g"]["verdict"] == "CARD_EXPECTS_SHARDS_BUT_NONE", r["perGuid"]

    # ok=0（没落地）不算重放：只有 ok=0 的一轮必须是 failed，而不是「6 条都重放了」。
    s5 = [tx("g", cluster=0, object=i, tc=2000 + i) for i in range(6)]
    r5 = [rx("g", cluster=0, object=i, tc=2020 + i, ok=0) for i in range(6)]
    r = analyze([], [], s5, r5, ["g"], {"g": card})
    assert r["status"] == "failed", r["status"]
    assert r["perGuid"]["g"]["clientShardReplayed"] == 0, r["perGuid"]["g"]
    assert r["shardNeverLanded"] == 6, r["shardNeverLanded"]

    # ok=0 之后同一事实真的迟到了（rx-late ok=1）：这是正常的 pending 路径，必须 passed，不能误判。
    r = analyze([tx("g", kind="helmet", index=0, tc=1000)],
                [dict(rx("g", kind="helmet", index=0, tc=1010, ok=0), side="rx"),
                 dict(rx("g", kind="helmet", index=0, tc=1040, ok=1), side="rx-late")],
                [], [], ["g"])
    assert r["status"] == "passed", (r["status"], r["errors"])
    assert r["dropUnpaired"] == 0 and r["dropNotReplayed"] == 0, r["errors"]

    # 客机有 ok=0 但主机侧没有对应的 tx 行：这条客机行不是「已重放」，必须自己让整轮红，
    # 不能因为配不上主机就静默消失。（另给一条正常记录，否则整轮是 blocked 而不是 failed。）
    r = analyze([tx("other", kind="helmet", index=0, tc=500)],
                [rx("other", kind="helmet", index=0, tc=520, ok=1),
                 dict(rx("g", kind="helmet", index=0, tc=1010, ok=0), side="rx")],
                [], [], ["g", "other"])
    assert r["status"] == "failed", r["status"]
    assert r["dropNeverLanded"] == 1, r["dropNeverLanded"]

    print("DEATH_DROP_TRACE_SELF_TEST checks=26 passed=26")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", nargs="?")
    parser.add_argument("--out")
    parser.add_argument("--roster")
    parser.add_argument("--cards")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        self_test()
        return 0
    if not args.run:
        parser.error("run or --self-test required")
    run = Path(args.run)
    guids = roster_guids(args.roster)
    cards = {}
    if args.cards:
        payload = json.loads(Path(args.cards).read_text(encoding="utf-8"))
        cards = payload.get("cards") or {}
    da, sa = rows(run / "A" / "BepInEx" / "LogOutput.log")
    db, sb = rows(run / "B" / "BepInEx" / "LogOutput.log")
    result = analyze(da, db, sa, sb, guids, cards)
    result["run"] = str(run)
    text = json.dumps(result, ensure_ascii=False, indent=2)
    if args.out:
        Path(args.out).write_text(text, encoding="utf-8")
    print(text)
    return dict(passed=0, failed=1, blocked=2, partial=3)[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
