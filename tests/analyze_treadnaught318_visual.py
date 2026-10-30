"""#318 独立复算 Treadnaught 双端视觉采样；不联网、不启动游戏。

通过仅表示本窗口读到了真实排气、飞舱盖和 pop 纯视图，不证明像素/随机粒子轨迹等价。
排气只比较 UTC 同时段内主机前后 350ms 都稳定的发射状态，避免把采样边沿误判为失步。
缺证据为 blocked，不是通过；主机未产生的状态不得靠客机默认值补成正控。
"""
import argparse
import csv
import json
import math
from pathlib import Path


def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        values = list(csv.DictReader(stream, delimiter="\t"))
    for value in values:
        for key in ("time", "utc", "x", "y", "z", "sx", "sy", "a"):
            value[key] = float(value[key])
            if not math.isfinite(value[key]):
                raise ValueError("non-finite audit field: " + key)
        for key in ("active", "renderer", "particles", "sprite", "layer", "enemy"):
            value[key] = int(value[key])
    return values


def visible(value):
    return value["active"] == 1 and value["renderer"] == 1 and value["sx"] != 0 and value["sy"] != 0 and value["a"] > 0


def verdict(status, reason, evidence=None):
    return dict(status=status, reason=reason, evidence=evidence or {})


def analyze(a, b):
    result = {"schema": 1, "issue": 318, "productAcceptance": False,
              "boundaries": ["100ms read-only samples; not every rendered frame",
                             "UTC pairing on one machine, not sample index",
                             "no pixel/random-particle trajectory or performance verdict"]}
    host_particles = [r for r in a if r["kind"] == "particle"]
    client_particles = [r for r in b if r["kind"] == "particle"]
    compared, mismatch = 0, []
    by_path = {}
    for row in host_particles:
        by_path.setdefault(row["source"], []).append(row)
    for row in client_particles:
        host = by_path.get(row["source"], [])
        near = [h for h in host if abs(h["utc"] - row["utc"]) <= .35]
        before = any(h["utc"] <= row["utc"] - .2 for h in near)
        after = any(h["utc"] >= row["utc"] + .2 for h in near)
        if before and after and len({h["emission"] for h in near}) == 1:
            compared += 1
            if row["emission"] != near[0]["emission"]:
                mismatch.append(dict(utc=row["utc"], source=row["source"],
                                     host=near[0]["emission"], client=row["emission"]))
    host_states = sorted({r["emission"] for r in host_particles})
    client_states = sorted({r["emission"] for r in client_particles})
    particle_visible = sum(visible(r) and r["particles"] > 0 for r in client_particles)
    evidence = dict(hostSamples=len(host_particles), clientSamples=len(client_particles),
                    hostEmission=host_states, clientEmission=client_states,
                    stablePairs=compared, mismatches=len(mismatch),
                    mismatchExamples=mismatch[:8], visibleParticleSamples=particle_visible)
    if not host_particles or not client_particles or host_states != ["0", "1"] or not compared:
        result["exhaust"] = verdict("blocked", "not-observed: both host emission states and stable pairs required", evidence)
    elif mismatch:
        result["exhaust"] = verdict("failed", "stable host emission differs from client actual component", evidence)
    elif client_states != ["0", "1"] or not particle_visible:
        result["exhaust"] = verdict("failed", "client did not visibly emit and stop", evidence)
    else:
        result["exhaust"] = verdict("passed", "actual client particles plus stable on/off pairs observed", evidence)
    for kind in ("flyer", "pop"):
        host = [r for r in a if r["kind"] == kind and visible(r)]
        client = [r for r in b if r["kind"] == kind and visible(r)]
        facts = dict(hostVisible=len(host), clientVisible=len(client),
                     hostResources=sorted({(r["layer"], r["sprite"]) for r in host}),
                     clientResources=sorted({(r["layer"], r["sprite"]) for r in client}))
        if not host:
            result[kind] = verdict("blocked", "not-observed: native host source absent from audit", facts)
            continue
        if not client:
            result[kind] = verdict("failed", "host source visible but no client live renderer sample", facts)
            continue
        shared = {(r["layer"], r["sprite"]) for r in host} & {(r["layer"], r["sprite"]) for r in client}
        facts["sharedLayerFrames"] = sorted(shared)
        if not shared:
            result[kind] = verdict("failed", "no shared native layer/frame observation", facts)
            continue
        if kind == "flyer":
            positions = {(r["x"], r["y"]) for r in client}
            scales = {r["sx"] for r in client}
            facts.update(distinctPositions=len(positions), distinctScales=len(scales),
                         minScale=min(scales), maxScale=max(scales))
            if len(positions) < 2 or len(scales) < 2:
                result[kind] = verdict("failed", "client flying hatch is static, not sampled native motion/shrink", facts)
                continue
        result[kind] = verdict("passed", "native source and client live pure view both observed", facts)
    result["allThreeObserved"] = all(result[k]["status"] == "passed" for k in ("exhaust", "flyer", "pop"))
    return result


def analyze_run(directory):
    directory = Path(directory)
    receipt = dict(run=str(directory), errors=[], roles={})
    role_rows = {}
    for role in ("A", "B"):
        matches = [p for p in directory.rglob("treadnaught318-visual.tsv") if role in p.relative_to(directory).parts]
        if len(matches) != 1:
            receipt["errors"].append("audit-count:%s=%s" % (role, len(matches)))
            continue
        path = matches[0]
        status = path.with_name("treadnaught318-audit-status.txt")
        error = path.with_name("treadnaught318-audit-errors.txt")
        if not status.exists() or "dropped=0" not in status.read_text(encoding="utf-8"):
            receipt["errors"].append("audit-status-missing-or-dropped:" + role)
        if error.exists() and error.stat().st_size:
            receipt["errors"].append("audit-error:" + role)
        role_rows[role] = rows(path)
        receipt["roles"][role] = dict(path=str(path.relative_to(directory)), rows=len(role_rows[role]))
    if receipt["errors"]:
        receipt.update(status="blocked", productAcceptance=False, issue=318)
        return receipt
    receipt.update(analyze(role_rows["A"], role_rows["B"]))
    receipt["status"] = "passed" if receipt["allThreeObserved"] else "failed" if any(receipt[k]["status"] == "failed" for k in ("exhaust", "flyer", "pop")) else "blocked"
    return receipt


def self_test():
    def row(t, kind="particle", emission="1", source="exhaust#0", x=0, scale=1):
        return dict(utc=t, kind=kind, source=source, emission=emission, active=1,
                    renderer=1, sx=scale, sy=scale, a=1, particles=3, layer=0,
                    sprite=4, x=x, y=0)
    a = [row(i / 10., emission="0" if i < 10 else "1") for i in range(30)]
    b = [dict(r) for r in a]
    for r in (a, b):
        r += [row(1, "flyer", x=1), row(1.1, "flyer", x=2, scale=.9), row(1, "pop")]
    assert analyze(a, b)["allThreeObserved"]
    bad = [dict(r, emission="1") if r["kind"] == "particle" else dict(r) for r in b]
    assert analyze(a, bad)["exhaust"]["status"] == "failed"
    assert analyze([], b)["exhaust"]["status"] == "blocked"
    assert analyze(a, [r for r in b if r["kind"] != "pop"])["pop"]["status"] == "failed"
    frozen = [dict(r, x=1, sx=1, sy=1) if r["kind"] == "flyer" else r for r in b]
    assert analyze(a, frozen)["flyer"]["status"] == "failed"
    hidden = [dict(r, renderer=0) if r["kind"] == "pop" else r for r in b]
    assert analyze(a, hidden)["pop"]["status"] == "failed"
    shifted = [dict(r, utc=r["utc"] + 10) for r in b]
    assert analyze(a, shifted)["exhaust"]["status"] == "blocked"
    print("TREADNAUGHT318_AUDIT_SELF_TEST checks=7 passed=7")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", nargs="?")
    parser.add_argument("--out")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        self_test()
        return 0
    if not args.run:
        parser.error("run or --self-test required")
    result = analyze_run(args.run)
    text = json.dumps(result, ensure_ascii=False, indent=2)
    if args.out:
        Path(args.out).write_text(text, encoding="utf-8")
    print(text)
    return dict(passed=0, failed=1, blocked=2)[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
