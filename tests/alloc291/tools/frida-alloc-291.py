#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""frida-alloc-291.py — #291 / lane 291-b1 采集 driver（离线优先）

模式：
  --selftest   离线门：node mock 加载/逻辑 dry-run + analyzer 自检 + 收据 schema 检查（不 attach、不启动游戏）
  --dry-run    离线 dry-run：核 agent/依赖身份，产出 plan 与收据骨架（不 attach）
  --attach     真机 attach（需 PREREG 冻结 + --confirm-prereg；本 lane 离线阶段不执行）
  --attach-check 只验证 frida Python API 可用性，不 attach 任何进程

写域：本 lane 只写 build/lane-291-b1/**。
"""
import argparse
import datetime
import hashlib
import json
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))          # tests/alloc291/tools
ALLOC = os.path.dirname(HERE)                               # tests/alloc291
REPO = os.path.dirname(os.path.dirname(ALLOC))              # 仓库根（worktree 内）
BUILD_LANE = os.path.join(REPO, "build", "lane-291-b1")     # 收据/门结果（build 不入 Git）
AGENT = os.path.join(ALLOC, "agent", "alloc291.js")
HARNESS = os.path.join(ALLOC, "mock-frida.mjs")
FIXTURE = os.path.join(ALLOC, "fixtures", "synthetic-events.jsonl")
ANALYZER = os.path.join(HERE, "analyze_alloc_291.py")
PREREG = os.path.join(BUILD_LANE, "PREREG-291-b1.md")

# 16 字段 externalMonitoring（Lead 硬令模板 build/lane-stutter/EXTERNAL-MONITORING-TEMPLATE.md）
EXTERNAL_FIELDS = [
    "tool", "version", "sha256", "target", "attachTime", "mode", "durationSeconds", "samples",
    "sampleStartSeconds", "sampleEndSeconds", "coveredFrames", "coveredLongFrames",
    "coverageVerdict", "classification", "productPass", "note",
]

# explore-291-b1 只读复核（PE 导出，py -3.13 pefile）：本机 mono.dll 806 exports
MONO_PRESENT = {
    "mono_profiler_install_allocation": "0x80af8", "mono_profiler_install": "0x80970",
    "mono_profiler_set_events": "0x809d8", "mono_profiler_create": "0x81ddc",
    "mono_profiler_install_gc": "0x81904", "mono_object_get_size": "0x7964c",
    "mono_object_get_class": "0x79644", "mono_class_get_name": "0x1e4a8",
    "mono_type_get_name": "0x1c070", "mono_pmip": "0x11e990",
    "mono_stack_walk_no_il": "0x484b4", "mono_gc_collect": "0x1b2c4",
    "mono_gc_enable_events": "0x1b4a0", "mono_object_new_fast": "0x7927c",
    "mono_string_new_size": "0x79470", "mono_array_new_specific": "0x7a8a0",
}
MONO_MISSING = [
    "mono_profiler_set_gc_root_register_callback", "mono_profiler_set_gc_root_unregister_callback",
    "mono_profiler_set_gc_alloc_callback", "mono_gc_alloc_obj", "mono_gc_alloc_vector", "mono_gc_alloc_string",
]

MONO_DLL = os.path.join(REPO, "..", "EtG_Data", "Mono", "EmbedRuntime", "mono.dll")
MONO_EXPECT = ("B94968FF341BDA93428CDCE94C329685280293523C7851B83D2136ABD79B50A8", 2633160)


def now_iso():
    return datetime.datetime.now().astimezone().isoformat(timespec="seconds")


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def measure_mono_dll(path=None):
    """窗口前身份再实测（PREREG §6.7）：SHA256/字节 + 可选 pefile 导出集。不 attach、不启动游戏。"""
    p = path or os.path.normpath(MONO_DLL)
    out = {"path": p, "exists": os.path.exists(p), "measuredAt": now_iso()}
    if not out["exists"]:
        out["verdict"] = "UNCOVERED(mono-dll-not-found)"
        return out
    out["sha256"] = sha256_file(p)
    out["bytes"] = os.path.getsize(p)
    out["exportCount"] = None
    out["present"] = {}
    out["missing"] = []
    try:
        import pefile  # 可选：没装就只记 SHA/字节，导出集由 agent status 兜底
        pe = pefile.PE(p, fast_load=True)
        pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY["IMAGE_DIRECTORY_ENTRY_EXPORT"]])
        names = set()
        if hasattr(pe, "DIRECTORY_ENTRY_EXPORT"):
            for e in pe.DIRECTORY_ENTRY_EXPORT.symbols:
                if e.name:
                    names.add(e.name.decode("ascii", "replace"))
            out["exportCount"] = len(names)
        for k in MONO_PRESENT:
            if k in names:
                out["present"][k] = True
        out["missing"] = [k for k in MONO_MISSING if k not in names] if names else []
        pe.close()
    except Exception as e:
        out["pefileError"] = str(e)[:160]
    expected_sha, expected_bytes = MONO_EXPECT
    out["matchesRegistered"] = (out.get("sha256") == expected_sha and out.get("bytes") == expected_bytes)
    out["verdict"] = "OBSERVED(identity-match)" if out["matchesRegistered"] else "INVALID(env-drift)"
    return out


def cmd_verify_identity(args):
    m = measure_mono_dll(getattr(args, "mono_dll", None))
    print(json.dumps({"mode": "verify-window-identity", "monoDll": m,
                      "registered": {"sha256": MONO_EXPECT[0], "bytes": MONO_EXPECT[1]}}, ensure_ascii=False, indent=2))
    return 0 if m.get("matchesRegistered") else 3


def run(cmd, cwd=None):
    p = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True, encoding="utf-8", errors="replace")
    return {"cmd": cmd, "exit": p.returncode, "stdout": p.stdout, "stderr": p.stderr}


def external_block(tool="none", note=""):
    return {k: None for k in EXTERNAL_FIELDS} | {
        "tool": tool, "version": None, "sha256": None, "target": None, "attachTime": None,
        "mode": None, "durationSeconds": 0.0, "samples": 0, "sampleStartSeconds": None,
        "sampleEndSeconds": None, "coveredFrames": 0, "coveredLongFrames": [],
        "coverageVerdict": "UNCOVERED(no-coverage)", "classification": "diagnostic/instrumented",
        "productPass": False, "note": note,
    }


def instrument_block(agent_sha, **kw):
    b = {
        "tool": "Frida", "version": kw.get("frida_version"), "agent": "agent/alloc291.js",
        "agentSha256": agent_sha, "device": "local", "attachTime": kw.get("attach_time"),
        "durationSeconds": kw.get("duration", 0.0), "track": kw.get("track"),
        "events": kw.get("events", 0), "bytes": kw.get("bytes", 0), "dropped": kw.get("dropped", 0),
        "sites": kw.get("sites", 0),
        "coverageVerdict": kw.get("coverageVerdict", "UNCOVERED(no-coverage)"),
        "classification": "diagnostic/instrumented", "productPass": False, "note": kw.get("note", ""),
    }
    return b


def cmd_attach_check(_args):
    out = {"mode": "attach-check", "time": now_iso()}
    try:
        import frida  # noqa
        out["fridaVersion"] = frida.__version__
        out["attachCallable"] = callable(getattr(frida, "attach", None))
        out["devices"] = [d.id for d in frida.enumerate_devices()]
        out["ok"] = out["attachCallable"]
    except Exception as e:
        out["ok"] = False
        out["error"] = str(e)
    print(json.dumps(out, ensure_ascii=False, indent=2))
    return 0 if out.get("ok") else 1


def cmd_selftest(args):
    ts = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
    outdir = args.out or os.path.join(BUILD_LANE, "offline-gate-%s" % ts)
    os.makedirs(outdir, exist_ok=True)
    checks = []

    def add(cid, ok, detail=None):
        checks.append({"id": cid, "ok": bool(ok), "detail": detail})

    # 1) agent 语法
    r = run(["node", "--check", AGENT])
    add("G1.agent-syntax", r["exit"] == 0, r["stderr"][:400] or None)

    # 2) 离线 mock 加载 + 逻辑 dry-run
    r = run(["node", HARNESS, AGENT, "--json"], cwd=os.path.dirname(HARNESS))
    g2 = None
    try:
        g2 = json.loads(r["stdout"])
    except Exception:
        pass
    add("G2.mock-load", r["exit"] == 0 and g2 is not None and g2.get("verdict") == "PASS",
        {"exit": r["exit"], "failed": (g2 or {}).get("failed"), "stderr": r["stderr"][:300]})
    if g2:
        with open(os.path.join(outdir, "mock-frida-result.json"), "w", encoding="utf-8") as f:
            json.dump(g2, f, ensure_ascii=False, indent=2)

    # 3) analyzer 自检（合成事件 + 手算期望）
    r = run([sys.executable, ANALYZER, "--selftest"])
    a = None
    try:
        a = json.loads(r["stdout"])
    except Exception:
        pass
    add("G3.analyzer-selftest", r["exit"] == 0 and a is not None and a.get("verdict") == "PASS",
        {"exit": r["exit"], "failed": (a or {}).get("failed"), "stderr": r["stderr"][:300]})
    if a:
        with open(os.path.join(outdir, "analyzer-selftest-result.json"), "w", encoding="utf-8") as f:
            json.dump(a, f, ensure_ascii=False, indent=2)

    # 4) 负控：malformed 行必须被计数而不是静默丢弃（analyzer 已在 fixture 内含 1 行坏行）
    add("G4.malformed-counted", bool(a) and a.get("checksFailed") == 0 and
        any(c.get("check") == "malformed" and c.get("got") == 1 for c in (a or {}).get("checks", [])),
        None)

    # 5) 收据 schema：externalMonitoring 16 字段 + instrument 段 + productPass=false
    agent_sha = sha256_file(AGENT)
    receipt = {
        "schema": "etgm-alloc291-receipt/1", "ticket": "#291", "lane": "291-b1",
        "runId": "selftest", "mode": "offline-selftest", "generatedAt": now_iso(),
        "externalMonitoring": external_block(),
        "instrument": instrument_block(agent_sha, frida_version="n/a(offline)"),
        "prereg": {"path": os.path.basename(PREREG), "sha256": sha256_file(PREREG) if os.path.exists(PREREG) else None},
        "classification": "diagnostic/instrumented", "productPass": False,
    }
    add("G5.external-16-fields", set(receipt["externalMonitoring"].keys()) == set(EXTERNAL_FIELDS),
        sorted(set(EXTERNAL_FIELDS) ^ set(receipt["externalMonitoring"].keys())))
    add("G5.productPass-false", receipt["productPass"] is False and
        receipt["externalMonitoring"]["productPass"] is False and receipt["instrument"]["productPass"] is False)
    add("G5.instrument-block", receipt["instrument"]["agentSha256"] == agent_sha)

    # 6) 身份：mono.dll 现 SHA/字节 与票面/复核一致（只读；缺文件记 UNCOVERED 不判 FAIL）
    mono = os.path.normpath(os.path.join(HERE, MONO_DLL))
    if os.path.exists(mono):
        got = (sha256_file(mono), os.path.getsize(mono))
        add("G6.mono-dll-identity", got == MONO_EXPECT, {"got": got, "want": MONO_EXPECT})
    else:
        add("G6.mono-dll-identity", None, "UNCOVERED(mono-dll-not-found): " + mono)

    # 7) 依赖：python 3.13 + frida 17.24.3 + node
    dep = {"python": sys.version.split()[0], "node": None, "frida": None}
    r = run(["node", "--version"])
    dep["node"] = r["stdout"].strip() or None
    try:
        import frida
        dep["frida"] = frida.__version__
    except Exception as e:
        dep["frida"] = "import-failed: %s" % e
    add("G7.deps", dep["node"] is not None and dep["frida"] == "17.24.3", dep)

    # 8) 窗口前身份再实测门（PREREG §6.7；离线可跑，不 attach）
    mid = measure_mono_dll(None)
    add("G9.window-identity", mid.get("matchesRegistered") is True,
        {k: mid.get(k) for k in ("sha256", "bytes", "exportCount", "verdict", "pefileError")})

    # 9) 写域：本 lane 只写 build/lane-291-b1/（此处记录实际写路径供复核）
    add("G10.write-scope", os.path.abspath(outdir).startswith(os.path.abspath(BUILD_LANE)), os.path.abspath(outdir))

    failed = [c for c in checks if c["ok"] is False]
    blocked = [c for c in checks if c["ok"] is None]
    result = {
        "schema": "etgm-alloc291-offline-gate/1", "generatedAt": now_iso(),
        "verdict": "PASS" if not failed and not blocked else ("PARTIAL" if not failed else "FAIL"),
        "passed": len([c for c in checks if c["ok"] is True]), "failed": len(failed), "blocked": len(blocked),
        "checks": checks, "agentSha256": agent_sha, "outdir": os.path.abspath(outdir),
        "monoPresent": MONO_PRESENT, "monoMissing": MONO_MISSING,
    }
    with open(os.path.join(outdir, "offline-gate-result.json"), "w", encoding="utf-8") as f:
        json.dump(result, f, ensure_ascii=False, indent=2)
    with open(os.path.join(outdir, "receipt-skeleton.json"), "w", encoding="utf-8") as f:
        json.dump(receipt, f, ensure_ascii=False, indent=2)
    print(json.dumps({"verdict": result["verdict"], "passed": result["passed"], "failed": result["failed"],
                      "blocked": result["blocked"], "outdir": result["outdir"],
                      "failedChecks": failed}, ensure_ascii=False, indent=2))
    return 0 if result["verdict"] == "PASS" else 1


def cmd_dryrun(args):
    ts = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
    outdir = args.out or os.path.join(BUILD_LANE, "dryrun-%s" % ts)
    os.makedirs(outdir, exist_ok=True)
    agent_sha = sha256_file(AGENT)
    plan = {
        "schema": "etgm-alloc291-plan/1", "generatedAt": now_iso(), "mode": "dry-run",
        "attach": False, "gameStarted": False,
        "agent": {"path": AGENT, "sha256": agent_sha, "bytes": os.path.getsize(AGENT)},
        "device": "local (frida.get_local_device(); 历史 GC1–GC4B 无 frida-server 需求)",
        "target": {"process": args.process or "EtG.exe", "pid": args.pid, "note": "dry-run 不解析、不 attach"},
        "plannedSteps": [
            "attach(pid) → create_script(agent) → load()",
            "rpc.start() → 读 ready/status（track=profiler；失败降级 entries 并记 UNCOVERED）",
            "rpc.probeInstall() → 判 OBSERVED(profiler-callback-fires) / UNCOVERED(profiler-callback-silent)",
            "rpc.posctl({count,size,gcMid:true}) → 受控自证：计数/大小/头字节/GC 后单调",
            "等待目标窗（PREREG §1）→ 轮询 status/aggregate；窗结束后 rpc.stop()",
            "落盘 events.jsonl → analyze_alloc_291.py → analysis.json/by-class.csv/top-stacks.csv",
        ],
        "refusals": {
            "requirePrereg": True,
            "requireConfirmFlag": "--confirm-prereg",
            "noAttachIfPreregMissing": True,
            "noGameLaunchByThisDriver": True,
        },
        "monoExportsObserved": MONO_PRESENT,
        "monoExportsMissing": MONO_MISSING,
    }
    receipt = {
        "schema": "etgm-alloc291-receipt/1", "ticket": "#291", "lane": "291-b1",
        "runId": os.path.basename(outdir), "mode": "dry-run", "generatedAt": now_iso(),
        "externalMonitoring": external_block(note="dry-run：未 attach 任何外部采样器"),
        "instrument": instrument_block(agent_sha, frida_version="n/a(dry-run)", track="profiler",
                                       coverageVerdict="UNCOVERED(no-coverage)", note="dry-run 无采集"),
        "classification": "diagnostic/instrumented", "productPass": False,
        "planOnly": True,
    }
    with open(os.path.join(outdir, "plan.json"), "w", encoding="utf-8") as f:
        json.dump(plan, f, ensure_ascii=False, indent=2)
    with open(os.path.join(outdir, "receipt.json"), "w", encoding="utf-8") as f:
        json.dump(receipt, f, ensure_ascii=False, indent=2)
    print(json.dumps({"mode": "dry-run", "outdir": os.path.abspath(outdir), "agentSha256": agent_sha,
                      "attach": False, "plan": plan}, ensure_ascii=False, indent=2))
    return 0


def cmd_attach(args):
    # 真机路径：本 lane 离线阶段不执行；保留实现以便 PREREG 冻结后由执行者使用。
    global PREREG
    if getattr(args, "prereg", None):
        PREREG = os.path.abspath(args.prereg)
    if not args.confirm_prereg:
        print(json.dumps({"ok": False, "error": "refused: --confirm-prereg required"}, ensure_ascii=False))
        return 2
    if not os.path.exists(PREREG):
        print(json.dumps({"ok": False, "error": "refused: PREREG-291-b1.md missing"}, ensure_ascii=False))
        return 2
    prereg_sha = sha256_file(PREREG)
    if args.prereg_sha256 and args.prereg_sha256.upper() != prereg_sha:
        print(json.dumps({"ok": False, "error": "refused: prereg sha mismatch",
                          "got": prereg_sha, "want": args.prereg_sha256.upper()}, ensure_ascii=False))
        return 2
    if not args.pid:
        print(json.dumps({"ok": False, "error": "refused: --pid required (driver never launches the game)"}, ensure_ascii=False))
        return 2
    mono_id = measure_mono_dll(getattr(args, "mono_dll", None))
    if not mono_id.get("matchesRegistered"):
        print(json.dumps({"ok": False, "error": "refused: INVALID(env-drift) mono.dll identity mismatch",
                          "monoDll": mono_id, "registered": {"sha256": MONO_EXPECT[0], "bytes": MONO_EXPECT[1]}},
                         ensure_ascii=False, indent=2))
        return 3
    import time
    import frida  # noqa
    ts = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
    outdir = args.out or os.path.join(BUILD_LANE, "native", "%s-291b1" % ts)
    os.makedirs(outdir, exist_ok=True)
    events_path = os.path.join(outdir, "events.jsonl")
    agent_sha = sha256_file(AGENT)
    with open(AGENT, "r", encoding="utf-8") as f:
        source = f.read()
    started = now_iso()
    t0 = time.time()
    events_fh = open(events_path, "w", encoding="utf-8")

    def on_message(message, data):
        if message.get("type") == "send":
            payload = message.get("payload") or {}
            events_fh.write(json.dumps(payload, ensure_ascii=False) + "\n")
            events_fh.flush()
        else:
            events_fh.write(json.dumps({"t": "frida-error", "raw": message}, ensure_ascii=False) + "\n")
            events_fh.flush()

    session = frida.attach(args.pid)
    script = session.create_script(source)
    script.on("message", on_message)
    script.load()
    status = script.exports_sync.start()
    probe = script.exports_sync.probe_install()
    posctl = None
    if args.posctl_count:
        posctl = script.exports_sync.posctl({"count": args.posctl_count, "size": args.posctl_size, "gcMid": True})
    time.sleep(args.duration)
    stop = script.exports_sync.stop()
    try:
        session.detach()
    finally:
        events_fh.close()
    duration = round(time.time() - t0, 3)
    receipt = {
        "schema": "etgm-alloc291-receipt/1", "ticket": "#291", "lane": "291-b1", "runId": os.path.basename(outdir),
        "mode": "attach", "startedAt": started, "generatedAt": now_iso(),
        "pid": args.pid, "preregSha256": prereg_sha, "agentSha256": agent_sha,
        "externalMonitoring": external_block(note="若同窗挂 Very Sleepy，须按其模板补 Duration/样本/起止/覆盖帧数"),
        "instrument": instrument_block(agent_sha, frida_version=frida.__version__, attach_time=started,
                                       duration=duration, track=status.get("track"),
                                       events=status.get("events", 0), bytes=status.get("bytes", 0),
                                       dropped=status.get("dropped", 0), sites=status.get("sites", 0),
                                       coverageVerdict="OBSERVED(attach)" if status else "UNCOVERED(no-coverage)"),
        "statusStart": status, "probeInstall": probe, "posctl": posctl, "statusStop": stop,
        "instrument.monoDll": dict(mono_id, exportsFromAgent={"present": [k for k, v in (status.get("exports") or {}).items() if v],
                                                              "missing": status.get("missing") or []}),
        "classification": "diagnostic/instrumented", "productPass": False,
    }
    with open(os.path.join(outdir, "receipt.json"), "w", encoding="utf-8") as f:
        json.dump(receipt, f, ensure_ascii=False, indent=2)
    r = run([sys.executable, ANALYZER, "--events", events_path, "--out", outdir])
    print(json.dumps({"mode": "attach", "outdir": os.path.abspath(outdir), "duration": duration,
                      "analyzerExit": r["exit"], "analyzerOut": r["stdout"][:800]}, ensure_ascii=False, indent=2))
    return 0 if r["exit"] == 0 else 1


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--selftest", action="store_true")
    ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--attach-check", action="store_true")
    ap.add_argument("--verify-window-identity", action="store_true")
    ap.add_argument("--mono-dll", default=None)
    ap.add_argument("--attach", action="store_true")
    ap.add_argument("--pid", type=int)
    ap.add_argument("--process", default=None)
    ap.add_argument("--duration", type=float, default=30.0)
    ap.add_argument("--posctl-count", type=int, default=0)
    ap.add_argument("--posctl-size", type=int, default=1024)
    ap.add_argument("--prereg", default=None, help="PREREG 路径（默认 build/lane-291-b1/PREREG-291-b1.md）")
    ap.add_argument("--confirm-prereg", action="store_true")
    ap.add_argument("--prereg-sha256")
    ap.add_argument("--out")
    args = ap.parse_args()
    if args.selftest:
        return cmd_selftest(args)
    if args.dry_run:
        return cmd_dryrun(args)
    if args.attach_check:
        return cmd_attach_check(args)
    if args.verify_window_identity:
        return cmd_verify_identity(args)
    if args.attach:
        return cmd_attach(args)
    ap.error("one of --selftest / --dry-run / --attach-check / --verify-window-identity / --attach required")


if __name__ == "__main__":
    sys.exit(main())
