#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""frida-alloc-291.py — #291 / lane 291-b1 采集 driver（离线优先）

模式：
  --selftest   离线门：node mock 加载/逻辑 dry-run + analyzer 自检 + 收据 schema 检查（不 attach、不启动游戏）
  --dry-run    离线 dry-run：核 agent/依赖身份，产出 plan 与收据骨架（不 attach）
  --attach     真机 1 窗（需 PREREG 冻结 + --confirm-prereg + 钉死 --prereg-sha256 + EtG.exe 进程核验 +
               mono.dll 身份门 + posctl 200x1024 自证；本 lane 离线阶段不执行）
  --attach-check 只验证 frida Python API 可用性，不 attach 任何进程
  --attach-smoke 离线 attach-flow 冒烟（桩 frida；AST 接线 + window_sequence happy/abort + 完整 mock attach）

R1 窗与收据：posctl 自证 → pre-roll → mark_window('window-start') → window 秒 → mark_window('window-end')
→ stop；收据含 window/posctl 段、drops 定义、recompute（events SHA + 复算命令）；判词 P0–P6 未全过 → exit 4。

写域：本 lane 只写 build/lane-291-b1/**。
"""
import argparse
import datetime
import hashlib
import json
import os
import shutil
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

# mono.dll 身份基线（explore-291-b1 PE 复核 + minilead 复算；py -3.13 pefile）
MONO_EXPORT_COUNT = 806
MONO_PRESENT = {   # agent 探测的 20 个导出（RVA 实测）
    "mono_pmip": "0x11e990", "mono_object_get_size": "0x7964c", "mono_object_get_class": "0x79644",
    "mono_class_get_name": "0x1e4a8", "mono_class_get_namespace": "0x1e4b0", "mono_gc_collect": "0x1b2c4",
    "mono_gc_get_used_size": "0x1b2e8", "mono_get_root_domain": "0x33454", "mono_thread_attach": "0xa42a4",
    "mono_gc_enable_events": "0x1b4a0", "mono_profiler_install": "0x80970",
    "mono_profiler_install_allocation": "0x80af8", "mono_profiler_set_events": "0x809d8",
    "mono_get_corlib": "0x33ed8", "mono_class_from_name": "0x26fbc", "mono_array_class_get": "0x228a4",
    "mono_array_new_specific": "0x7a8a0", "mono_array_new": "0x7c0b4", "mono_class_vtable": "0x7c550",
    "mono_domain_get": "0x3345c",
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
    out["registered"] = {"sha256": expected_sha, "bytes": expected_bytes, "exportCount": MONO_EXPORT_COUNT,
                         "present": sorted(MONO_PRESENT.keys()), "missing": sorted(MONO_MISSING)}
    sha_ok = (out.get("sha256") == expected_sha and out.get("bytes") == expected_bytes)
    pe_ok = out.get("exportCount") is not None
    exports_ok = bool(pe_ok and out["exportCount"] == MONO_EXPORT_COUNT
                      and all(out["present"].get(k) for k in MONO_PRESENT)
                      and set(out["missing"]) == set(MONO_MISSING))
    out["shaOk"] = sha_ok
    out["exportsOk"] = exports_ok
    out["matchesRegistered"] = bool(sha_ok and exports_ok)
    if not pe_ok:
        out["verdict"] = "BLOCKED(pefile-unavailable)"
    elif not sha_ok:
        out["verdict"] = "INVALID(env-drift:sha-bytes)"
    elif not exports_ok:
        out["verdict"] = "INVALID(env-drift:exports)"
    else:
        out["verdict"] = "OBSERVED(identity-match)"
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
        "agentSha256": agent_sha, "agentSourceSha256": kw.get("agent_source_sha256"),
        "agentCopySha256": kw.get("agent_copy_sha256"),
        "agentPathAtRun": kw.get("agent_path"),
        "executionRoot": kw.get("execution_root"), "device": "local", "attachTime": kw.get("attach_time"),
        "durationSeconds": kw.get("duration", 0.0), "track": kw.get("track"),
        "events": kw.get("events", 0), "profilerBytes": kw.get("profiler_bytes", 0),
        "entryBytes": kw.get("entry_bytes", 0), "bytes": kw.get("bytes", 0),
        "sampleEvents": kw.get("sample_events", 0), "sampleDropped": kw.get("sample_dropped", 0),
        "residualDropped": kw.get("residual_dropped", 0),
        "sites": kw.get("sites", 0), "sitesSkipped": kw.get("sites_skipped", 0),
        "coverageVerdict": kw.get("coverageVerdict", "UNCOVERED(no-coverage)"),
        "coverageSource": kw.get("coverage_source"),
        "classification": "diagnostic/instrumented", "productPass": False, "note": kw.get("note", ""),
        "listenerRefs": kw.get("listener_refs", 0), "bucketsPath": kw.get("buckets_path"),
        "listenerKeepAlive": kw.get("listener_keep_alive", False),
    }
    if kw.get("mono_dll") is not None:
        b["monoDll"] = kw["mono_dll"]
    if kw.get("window") is not None:
        b["window"] = kw["window"]
    if kw.get("posctl") is not None:
        b["posctl"] = kw["posctl"]
    if kw.get("probe") is not None:
        b["probeInstall"] = kw["probe"]
    return b

def define_drops():
    """B4：drops 唯一定义（与 agent/analyzer 同口径）
    sampleDrops = ring 满时被丢弃的**抽样事件**数（agent pushSample() 内递增，全量计数不受影响）；
    dropRate = sampleDrops / (sampleDrops + sampleEvents)；window 口径取 window-start/end 两次 agg 快照之差。"""
    return {"field": "sampleDropped", "countedAt": "agent:pushSample()（ring 满分支）",
            "formula": "dropRate = sampleDropped / (sampleDropped + sampleEvents)",
            "doesNotAffect": "eventsTotal / profilerBytes / entryBytes（全量计数）"}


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

    # 10) drops 唯一定义（B4）
    dr = define_drops()
    add("G11.drops-definition", dr["field"] == "sampleDropped" and dr["formula"].startswith("dropRate"), dr)

    # 11) verdict 评估器正/负控（不 attach）
    def good_receipt(coverage=True):
        ext = external_block()
        if coverage:
            ext["coverageVerdict"] = "COVERED"
            ext["coveredFrames"] = 100
            ext["samples"] = 50
        return {
            "agentSha256": agent_sha, "productPass": False, "externalMonitoring": ext,
            "instrument": instrument_block(agent_sha, mono_dll={"matchesRegistered": True, "verdict": "OBSERVED(identity-match)"},
                                           window={"posctlBeforeWindow": True}, posctl={"ok": True},
                                           agent_source_sha256=agent_sha, agent_copy_sha256=agent_sha,
                                           agent_path="<outdir>/agent/alloc291.js", execution_root="<outdir>"),
            "statusStart": {"module": {"name": "mono.dll"}},
            "probeInstall": {"ok": True, "verdict": "OBSERVED(profiler-callback-fires)"},
            "posctl": {"ok": True, "created": 200, "errors": 0, "eventsDelta": 200, "monotonicStrict": True,
                       "sampleDroppedDelta": 0, "headerBytes": 16, "sizeFromGetSize": [1040], "gcRan": True,
                       "midEvents": 100, "midBytes": 11600, "gcResetDetected": False,
                       "gcUsedSizeBefore": 1000, "gcUsedSizeMid": 900, "gcUsedSizeAfter": 2000},
            "window": {"posctlBeforeWindow": True},
            "drops": define_drops(),
            "recompute": {"eventsSha256": "A" * 64, "analysisCmd": "python analyze_alloc_291.py --events e --out o"},
        }

    good_analysis = {"fullCounters": {"window": {"events": 100}},
                     "samples": {"window": {"count": 5}},
                     "stacks": {"siteRecords": 30, "managedFrameShare": 0.8}}
    v_good = evaluate_verdict(good_receipt(True), good_analysis)
    v_nocov = evaluate_verdict(good_receipt(False), good_analysis)
    bad_receipt = good_receipt(True)
    bad_receipt["instrument"]["monoDll"]["matchesRegistered"] = False
    v_bad = evaluate_verdict(bad_receipt, good_analysis)
    add("G12.verdict-evaluator",
        v_good["verdict"].startswith("OBSERVED_REVIEW_REQUIRED")
        and v_nocov["verdict"] == "UNCOVERED_OR_FAILED" and "P5.coverage" in v_nocov["failed"]
        and v_bad["verdict"] == "UNCOVERED_OR_FAILED" and "P0.identity" in v_bad["failed"],
        {"good": v_good["verdict"], "noCoverage": v_nocov["verdict"], "noCoverageFailed": v_nocov["failed"],
         "badMono": v_bad["verdict"], "badMonoFailed": v_bad["failed"]})

    # 12) attach-flow 冒烟（G13；桩 frida，不接触进程）
    smoke_dir = os.path.join(outdir, "attach-smoke")
    r = run([sys.executable, os.path.abspath(__file__), "--attach-smoke", "--out", smoke_dir])
    sm = None
    try:
        sm = json.loads(r["stdout"])
    except Exception:
        pass
    add("G13.attach-flow-smoke", r["exit"] == 0 and sm is not None and sm.get("ok") is True,
        {"exit": r["exit"], "checks": (sm or {}).get("checks"), "stderr": r["stderr"][:300]})
    if sm:
        with open(os.path.join(outdir, "attach-smoke-result.json"), "w", encoding="utf-8") as f:
            json.dump(sm, f, ensure_ascii=False, indent=2)

    # 13) late-json 覆盖门（G14）：happy 必须 COVERED+正数，负控必须 UNCOVERED+非零
    sm2 = None
    try:
        with open(os.path.join(outdir, "attach-smoke-result.json"), "r", encoding="utf-8") as f:
            sm2 = json.load(f)
    except Exception:
        sm2 = None
    sm_checks = (sm2 or {}).get("checks") or {}
    add("G14.late-external-json", bool(sm_checks.get("lateHappy") and sm_checks.get("lateNegative")),
        {"lateHappy": sm_checks.get("lateHappy"), "lateNegative": sm_checks.get("lateNegative")})
    # 14) profiler 安装事件位断言（G15；P1 根因回归：probeInstall.eventsFlag 必须 0x80）
    add("G15.profiler-events-flag", bool(sm_checks.get("probeEventsFlag")),
        {"probeEventsFlag": sm_checks.get("probeEventsFlag")})
    # 15) entries 轨 100ms 分桶 + 自证 + 负控（G16）
    good_rows = [{"bucketStartMs": 0, "bucketEndMs": 100, "count": 3, "bytes": None},
                 {"bucketStartMs": 100, "bucketEndMs": 200, "count": 1, "bytes": 16}]
    gap_rows = [{"bucketStartMs": 0, "bucketEndMs": 100, "count": 3, "bytes": None},
                {"bucketStartMs": 200, "bucketEndMs": 300, "count": 1, "bytes": None}]
    add("G16.entries-buckets",
        bool(sm_checks.get("entriesExit0") and sm_checks.get("entriesTrack")
             and sm_checks.get("entriesBucketsPath") and sm_checks.get("entriesSelfProof")
             and sm_checks.get("entriesNegative")
             and entries_buckets_ok(good_rows) and not entries_buckets_ok([]) and not entries_buckets_ok(gap_rows)),
        {"exit0": sm_checks.get("entriesExit0"), "track": sm_checks.get("entriesTrack"),
         "buckets": sm_checks.get("entriesBucketsPath"), "selfProof": sm_checks.get("entriesSelfProof"),
         "negative": sm_checks.get("entriesNegative")})
    # 16) profiler 节点读回 + 回调保活（G17；mock S15 正负控 + attach-smoke node 读回）
    mock_checks = {c.get("id"): c.get("ok") for c in (g2 or {}).get("checks", [])}
    add("G17.profiler-node-readback",
        bool(sm_checks.get("probeNodeReadback")
             and mock_checks.get("S15.node-readback-ok") and mock_checks.get("S15.callback-refs")
             and mock_checks.get("S15.node-events-negative") and mock_checks.get("S15.node-callback-negative")),
        {"smoke": sm_checks.get("probeNodeReadback"),
         "mock": {k: mock_checks.get(k) for k in ("S15.node-readback-ok", "S15.callback-refs",
                                                   "S15.node-events-negative", "S15.node-callback-negative")}})
    # 17) entries 轨不依赖 profiler 安装/读回（G18；Bug2 回归）
    add("G18.entries-no-profiler-gate",
        bool(sm_checks.get("entriesNoProfilerGate")
             and mock_checks.get("S16.entries-no-profiler-install")
             and mock_checks.get("S16.entries-status-clean")
             and mock_checks.get("S16.entries-selfproof")),
        {"smoke": sm_checks.get("entriesNoProfilerGate"),
         "mock": {k: mock_checks.get(k) for k in ("S16.entries-no-profiler-install", "S16.entries-status-clean",
                                                   "S16.entries-selfproof")}})
    # 18) driver start payload 接线（G19；传 entries / 漏传默认 profiler）
    add("G19.start-track-wiring",
        bool(sm_checks.get("startPayloadTrack")
             and all(mock_checks.get(k) for k in (
                 "S17.payload-entries-track", "S17.payload-entries-no-install", "S17.payload-logged",
                 "S17.default-profiler-track", "S17.default-profiler-install", "S17.default-log-visible"))),
        {"smoke": sm_checks.get("startPayloadTrack"),
         "mock": {k: mock_checks.get(k) for k in ("S17.payload-entries-track", "S17.payload-entries-no-install",
                                                   "S17.payload-logged", "S17.default-profiler-track",
                                                   "S17.default-profiler-install", "S17.default-log-visible")}})
    # 19) RPC 包装层 start 必须透传 opts（G20；entries4 根因回归，含漏传负控）
    add("G20.rpc-start-passthrough",
        bool(mock_checks.get("S18.rpc-start-passthrough") and mock_checks.get("S18.rpc-start-missing-default")
             and sm_checks.get("startPayloadTrack")),
        {"mock": {k: mock_checks.get(k) for k in ("S18.rpc-start-passthrough", "S18.rpc-start-missing-default")},
         "smoke": sm_checks.get("startPayloadTrack")})
    # 20) selfProof 判据 delta>=1（G21；delta=1/2 过、delta=0 负控）
    add("G21.selfproof-delta",
        bool(mock_checks.get("S19.delta1-pass") and mock_checks.get("S19.delta2-pass")
             and mock_checks.get("S19.delta0-negative") and mock_checks.get("S19.objnull-negative")),
        {k: mock_checks.get(k) for k in ("S19.delta1-pass", "S19.delta2-pass",
                                         "S19.delta0-negative", "S19.objnull-negative")})
    # 22) entries 稀疏分桶：缺桶允许、真断裂失败（G23）
    def _bucket_rows(starts):
        return [{"bucketStartMs": s, "bucketEndMs": s + 100, "count": 1, "bytes": None} for s in starts]

    ok_full, miss_full = entries_buckets_sparse_ok(_bucket_rows(range(0, 1000, 100)))
    ok_gap1, miss_gap1 = entries_buckets_sparse_ok(_bucket_rows([0, 100, 300, 400]))
    ok_gap20, miss_gap20 = entries_buckets_sparse_ok(_bucket_rows([0, 100] + list(range(2200, 2400, 100))))
    ok_break, _ = entries_buckets_sparse_ok(_bucket_rows([0, 50]))
    ok_overlap, _ = entries_buckets_sparse_ok(_bucket_rows([0, 100, 100]))
    add("G23.entries-buckets-sparse",
        bool(ok_full and not miss_full and ok_gap1 and miss_gap1 == [{"afterMs": 200, "count": 1}]
             and ok_gap20 and miss_gap20 == [{"afterMs": 200, "count": 20}]
             and not ok_break and not ok_overlap),
        {"full": [ok_full, miss_full], "gap1": [ok_gap1, miss_gap1],
         "gap20": [ok_gap20, miss_gap20], "break": ok_break, "overlap": ok_overlap})

    # 24) gc 轨：E5–E8 正控 + 无 selfProof / events 空负控（G24）
    def _mk_gc_receipt(selfproof=True, events=None):
        a = sha256_file(AGENT)
        inst = instrument_block(a, track="gc", mono_dll={"matchesRegistered": True, "verdict": "MATCH"},
                                window={"posctlBeforeWindow": False}, posctl={},
                                probe={"ok": True, "verdict": "synthetic-gc"},
                                agent_source_sha256=a, agent_copy_sha256=a,
                                agent_path="synthetic/agent.js", execution_root="synthetic")
        evs = [{"t": "gc", "startMs": 0, "endMs": 3, "durMs": 3, "gen": 0},
               {"t": "gc", "startMs": 100, "endMs": 104, "durMs": 4, "gen": 2}] if events is None else events
        gc = {"count": len(evs), "totalMs": sum(e["durMs"] for e in evs), "maxMs": 4,
              "listenerRefs": 1, "error": None}
        if selfproof:
            gc["selfProof"] = {"attempted": True, "before": 0, "after": 1, "delta": 1, "ok": True}
        return {"schema": "etgm-alloc291-receipt/1", "ticket": "#291", "lane": "291-b1", "mode": "attach",
                "agentSha256": a, "productPass": False, "externalMonitoring": external_block(),
                "instrument": inst, "statusStart": {"module": {"name": "mono.dll"}, "track": "gc"},
                "statusStop": {"track": "gc"}, "probeInstall": {"ok": True}, "posctl": {}, "window": {},
                "gc": gc, "gcEvents": evs, "gcCount": len(evs),
                "gcTotalMs": gc["totalMs"], "gcMaxMs": 4, "gcEventsPath": "synthetic/gc-events.jsonl",
                "startPayload": {"track": "gc"}, "track": "gc", "skippedByTrack": True,
                "skippedGates": ["P2.posctl", "P3.pre-window-selfproof", "P3.window-events",
                                  "P3.window-samples", "P4.stack-share", "P5.coverage"],
                "skipReason": "profiler-gate-skipped:gc-track",
                "drops": {}, "recompute": {"eventsSha256": "A" * 64, "analysisCmd": "synthetic"}}

    rec_g = _mk_gc_receipt()
    ev_g = evaluate_verdict(rec_g, None)
    ev_g1 = evaluate_verdict(_mk_gc_receipt(selfproof=False), None)
    ev_g2 = evaluate_verdict(_mk_gc_receipt(events=[]), None)
    g_ids = [c["id"] for c in ev_g["checks"]]
    add("G24.gc-track",
        bool(ev_g["verdict"].startswith("OBSERVED")
             and all(i in g_ids for i in ("E5.gc-start-payload", "E6.gc-status-track",
                                          "E7.gc-selfproof", "E8.gc-events"))
             and not any(i.startswith(("P2.", "P3.", "P4.", "P5.")) for i in g_ids)
             and "E7.gc-selfproof" in ev_g1["failed"] and "E8.gc-events" in ev_g2["failed"]
             and rec_g.get("skippedByTrack") is True
             and mock_checks.get("S21.gc-track") and mock_checks.get("S21.gc-selfproof")
             and mock_checks.get("S21.gc-events")),
        {"gcChecks": g_ids, "noSelfProofFailed": ev_g1["failed"], "emptyEventsFailed": ev_g2["failed"],
         "mock": {k: mock_checks.get(k) for k in ("S21.gc-track", "S21.gc-selfproof", "S21.gc-events")}})

    # 21) entries 轨跳过仅属 profiler 的门；profiler 仍强制（G22，负控证明未放宽）
    def _mk_verdict_receipt(track):
        a = sha256_file(AGENT)
        inst = instrument_block(a, track=track, mono_dll={"matchesRegistered": True, "verdict": "MATCH"},
                                window={"posctlBeforeWindow": False}, posctl={},
                                probe={"ok": True, "verdict": "synthetic"},
                                agent_source_sha256=a, agent_copy_sha256=a,
                                agent_path="synthetic/agent.js", execution_root="synthetic")
        return {"schema": "etgm-alloc291-receipt/1", "ticket": "#291", "lane": "291-b1", "mode": "attach",
                "agentSha256": a, "productPass": False, "externalMonitoring": external_block(),
                "instrument": inst, "statusStart": {"module": {"name": "mono.dll"}, "track": track},
                "probeInstall": {"ok": True}, "posctl": {}, "window": {},
                "statusStop": {"allocBuckets": [
                    {"bucketStartMs": 0, "bucketEndMs": 100, "count": 3, "bytes": None},
                    {"bucketStartMs": 100, "bucketEndMs": 200, "count": 1, "bytes": None}]},
                "selfProof": {"ok": True, "delta": 1}, "startPayload": {"track": track},
                "drops": {}, "recompute": {"eventsSha256": "A" * 64, "analysisCmd": "synthetic"},
                "track": track, "skippedByTrack": (track == "entries"),
                "skippedGates": (["P2.posctl", "P3.pre-window-selfproof", "P3.window-events",
                                  "P3.window-samples", "P4.stack-share", "P5.coverage"] if track == "entries" else []),
                "skipReason": ("profiler-gate-skipped:entries-track" if track == "entries" else None)}

    rec_e = _mk_verdict_receipt("entries")
    ev_e = evaluate_verdict(rec_e, None)
    ev_p = evaluate_verdict(_mk_verdict_receipt("profiler"), None)
    e_ids = [c["id"] for c in ev_e["checks"]]
    add("G22.entries-skip-profiler-gates",
        bool(ev_e["verdict"].startswith("OBSERVED")
             and not any(i.startswith(("P2.", "P3.", "P4.", "P5.")) for i in e_ids)
             and all(i in e_ids for i in ("E1.entries-start-payload", "E2.entries-status-track",
                                          "E3.entries-selfproof", "E4.entries-buckets"))
             and rec_e.get("skippedByTrack") is True
             and rec_e.get("skipReason") == "profiler-gate-skipped:entries-track"
             and "P2.posctl" in (rec_e.get("skippedGates") or [])
             and "P2.posctl" in ev_p["failed"] and "P3.pre-window-selfproof" in ev_p["failed"]
             and mock_checks.get("S20.entries-start-fields") and mock_checks.get("S20.profiler-start-fields")),
        {"entriesChecks": e_ids, "profilerFailed": ev_p["failed"],
         "skippedByTrack": rec_e.get("skippedByTrack"),
         "mock": {k: mock_checks.get(k) for k in ("S20.entries-start-fields", "S20.profiler-start-fields")}})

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
            "attach(pid) → create_script(agent) → load()（先核 EtG.exe/pid/StartTime）",
            "rpc.start() → 读 ready/status（track=profiler；失败降级 entries 并记 UNCOVERED）",
            "rpc.probeInstall() → 判 OBSERVED(profiler-callback-fires) / UNCOVERED(profiler-callback-silent)；不 ok 即早停",
            "rpc.posctl({count:200,size:1024,gcMid:true}) → 受控自证：计数/大小/头字节/GC 后严格单调",
            "pre-roll（默认 10s）→ rpc.markWindow('window-start')（记录 wall/入参/帧区间）",
            "window（默认 60s，PREREG §1）→ rpc.markWindow('window-end')",
            "rpc.stop()（循环排空 ring，残留记 residualDropped）",
            "落盘 events.jsonl → analyze_alloc_291.py → analysis.json/by-class.csv/top-stacks.csv（窗内聚合，posctl 自证在其前、自然剔除）",
        ],
        "windowPlan": {"preRollSeconds": 10, "windowSeconds": 60, "postRollSeconds": 0,
                       "markers": ["window-start", "window-end"],
                       "posctlBeforeWindow": True,
                       "note": "driver 记录谁在何时置窗、入参、帧区间；analyzer 按 marker ts 过滤，不做全量聚合冒充窗内"},
        "receiptSections": ["externalMonitoring(16 字段)", "instrument(含嵌套 monoDll/window/posctl/probeInstall)",
                            "window", "posctl", "drops(定义)", "recompute(events SHA + 分析命令)"],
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


def entries_buckets_ok(rows):
    """entries 轨分桶合法性：非空、100ms 边界、严格递增、count>0（bytes 可为 null）。"""
    if not rows or not isinstance(rows, list):
        return False
    prev = None
    for r in rows:
        if not isinstance(r, dict):
            return False
        start, end, count = r.get("bucketStartMs"), r.get("bucketEndMs"), r.get("count")
        if not isinstance(start, int) or not isinstance(end, int) or not isinstance(count, int):
            return False
        if start % 100 != 0 or end - start != 100:
            return False
        if count <= 0:
            return False
        if prev is not None and start != prev + 100:
            return False
        prev = start
    return True


def entries_buckets_sparse_ok(rows, max_last_start=300000):
    """entries 稀疏分桶：零分配桶允许缺失；仅对存在的桶要求 100ms 边界与不重叠，
    缺失间隔必须是 100ms 的整数倍；返回 (ok, missing[{afterMs,count}])。"""
    if not rows or not isinstance(rows, list):
        return False, []
    missing = []
    prev = None
    for r in rows:
        if not isinstance(r, dict):
            return False, []
        start, end, count = r.get("bucketStartMs"), r.get("bucketEndMs"), r.get("count")
        if not isinstance(start, int) or not isinstance(end, int) or not isinstance(count, int):
            return False, []
        if start % 100 != 0 or end - start != 100:
            return False, []
        if count <= 0:
            return False, []
        if prev is not None:
            gap = start - prev["bucketEndMs"]
            if gap < 0 or gap % 100 != 0:
                return False, []
            if gap > 0:
                missing.append({"afterMs": prev["bucketEndMs"], "count": gap // 100})
        prev = r
    if prev["bucketStartMs"] > max_last_start:
        return False, []
    return True, missing


def p2_ok(p, expect_count=200, expect_size=1024):
    """P2 全部条件（早停与终判共用）：计数/错误/增量/唯一 size/头字节/严格单调/抽样零丢/GC。"""
    if not p:
        return False
    return (p.get("ok") is True and p.get("created") == expect_count and p.get("errors") == 0
            and p.get("eventsDelta", 0) >= expect_count and len(p.get("sizeFromGetSize") or []) == 1
            and p.get("headerBytes") == 16 and p.get("monotonicStrict") is True
            and p.get("sampleDroppedDelta") == 0 and p.get("gcRan") is True
            # 三点单调：before<=mid<=after（mid 为 GC 后快照）；GC 重置则 gcResetDetected=true
            and isinstance(p.get("midEvents"), int) and p.get("midEvents", -1) >= 0
            and p.get("midBytes", -1) >= 0 and p.get("gcResetDetected") is False
            # gcUsedSize 证据：三个采样点都必须可读（不做硬阈值，GC 时机不定）
            and p.get("gcUsedSizeBefore") is not None and p.get("gcUsedSizeMid") is not None
            and p.get("gcUsedSizeAfter") is not None)


def evaluate_verdict(receipt, analysis):
    """P0–P6 逐条判定（R1）。不写“通过”，只给 OBSERVED_REVIEW_REQUIRED(diagnostic) 或 UNCOVERED_OR_FAILED。"""
    checks = []

    def add(cid, ok, detail=None):
        checks.append({"id": cid, "ok": bool(ok), "detail": detail})

    inst = receipt.get("instrument") or {}
    monodll = inst.get("monoDll") or {}
    st0 = receipt.get("statusStart") or {}
    probe = receipt.get("probeInstall") or {}
    posctl = receipt.get("posctl") or {}
    win = receipt.get("window") or {}
    add("P0.identity",
        bool(monodll.get("matchesRegistered")) and (st0.get("module") or {}).get("name") == "mono.dll"
        and inst.get("agentSha256") == receipt.get("agentSha256") and receipt.get("productPass") is False,
        {"monoDll": monodll.get("verdict"), "module": (st0.get("module") or {}).get("name")})
    track = receipt.get("track") or inst.get("track") or "profiler"
    entries_mode = (track == "entries")
    gc_mode = (track == "gc")
    add("P1.profiler-install", probe.get("ok") is True, probe.get("verdict"))
    if entries_mode:
        # entries 轨：跳过仅属 profiler 的门（P2/P3×3/P4/P5），改用 entries 自证门
        sp = receipt.get("selfProof") or {}
        add("E1.entries-start-payload", (receipt.get("startPayload") or {}).get("track") == "entries",
            receipt.get("startPayload"))
        add("E2.entries-status-track", st0.get("track") == "entries", st0.get("track"))
        add("E3.entries-selfproof",
            bool(sp.get("ok") is True and (sp.get("delta") if isinstance(sp.get("delta"), int) else 0) >= 1), sp)
        rows = (receipt.get("statusStop") or {}).get("allocBuckets") or []
        e4_ok, e4_missing = entries_buckets_sparse_ok(rows)
        add("E4.entries-buckets", bool(e4_ok and len(rows) >= 1),
            {"rows": len(rows), "missing": e4_missing})
        receipt["bucketsRows"] = len(rows)
        receipt["bucketsMissing"] = e4_missing
        receipt["skippedGates"] = ["P2.posctl", "P3.pre-window-selfproof", "P3.window-events",
                                   "P3.window-samples", "P4.stack-share", "P5.coverage"]
        receipt["skippedByTrack"] = True
    elif gc_mode:
        # gc 轨：跳过 profiler/entries 专属门，改判 E5–E8
        gc = receipt.get("gc") or {}
        gsp = gc.get("selfProof") or {}
        add("E5.gc-start-payload", (receipt.get("startPayload") or {}).get("track") == "gc",
            receipt.get("startPayload"))
        add("E6.gc-status-track", st0.get("track") == "gc"
            and (receipt.get("statusStop") or {}).get("track") == "gc",
            {"start": st0.get("track"), "stop": (receipt.get("statusStop") or {}).get("track")})
        add("E7.gc-selfproof",
            bool(gsp.get("ok") is True and (gsp.get("delta") if isinstance(gsp.get("delta"), int) else 0) >= 1),
            gsp)
        evs = receipt.get("gcEvents") or []
        e8_ok = len(evs) >= 1
        prev_start = None
        for e in evs:
            try:
                s, en, d = int(e.get("startMs")), int(e.get("endMs")), int(e.get("durMs"))
            except Exception:
                e8_ok = False
                break
            if not (0 <= s <= en and d == en - s):
                e8_ok = False
                break
            if prev_start is not None and s < prev_start:
                e8_ok = False
                break
            prev_start = s
        if e8_ok and isinstance(receipt.get("gcCount"), int):
            e8_ok = (receipt["gcCount"] == len(evs))
        add("E8.gc-events", bool(e8_ok), {"events": len(evs), "gcCount": receipt.get("gcCount")})
        receipt["skippedGates"] = ["P2.posctl", "P3.pre-window-selfproof", "P3.window-events",
                                   "P3.window-samples", "P4.stack-share", "P5.coverage"]
        receipt["skippedByTrack"] = True
    else:
        add("P2.posctl", p2_ok(posctl, 200, 1024),
            {k: posctl.get(k) for k in ("created", "eventsDelta", "monotonicStrict", "sampleDroppedDelta",
                                        "headerBytes", "sizeFromGetSize", "gcRan")})
        add("P3.pre-window-selfproof", win.get("posctlBeforeWindow") is True, win)
        afw = ((analysis or {}).get("fullCounters") or {}).get("window") or {}
        add("P3.window-events", (afw.get("events") or 0) >= 1, afw.get("events"))
        sw = ((analysis or {}).get("samples") or {}).get("window") or {}
        add("P3.window-samples", (sw.get("count") or 0) >= 1, sw.get("count"))
        stx = (analysis or {}).get("stacks") or {}
        add("P4.stack-share", (stx.get("siteRecords") or 0) >= 20 and (stx.get("managedFrameShare") or 0) >= 0.5,
            {"siteRecords": stx.get("siteRecords"), "managedFrameShare": stx.get("managedFrameShare")})
        receipt["skippedGates"] = []
        receipt["skippedByTrack"] = False
    ext = receipt.get("externalMonitoring") or {}
    cov = str(ext.get("coverageVerdict") or "")
    if not entries_mode and not gc_mode:
        add("P5.coverage",
            cov.startswith("COVERED") and (ext.get("coveredFrames") or 0) > 0 and (ext.get("samples") or 0) > 0,
            {"coverageVerdict": cov, "coveredFrames": ext.get("coveredFrames"), "samples": ext.get("samples")})
    rc = receipt.get("recompute") or {}
    p6_ok = (set(ext.keys()) == set(EXTERNAL_FIELDS) and ext.get("productPass") is False
             and inst.get("productPass") is False
             # 嵌套段
             and isinstance(inst.get("monoDll"), dict) and isinstance(inst.get("window"), dict)
             and isinstance(inst.get("posctl"), dict) and isinstance(receipt.get("drops"), dict)
             and isinstance(rc, dict) and isinstance(rc.get("eventsSha256"), str) and len(rc["eventsSha256"]) == 64
             and isinstance(rc.get("analysisCmd"), str) and rc["analysisCmd"]
             # §6.6 双 SHA：源 = 收据 agentSha256 = instrument.agentSha256；副本 = 源；执行根/路径在
             and isinstance(inst.get("agentSourceSha256"), str) and len(inst["agentSourceSha256"]) == 64
             and inst.get("agentSourceSha256") == receipt.get("agentSha256") == inst.get("agentSha256")
             and inst.get("agentCopySha256") == inst.get("agentSourceSha256")
             and bool(inst.get("agentPathAtRun")) and bool(inst.get("executionRoot")))
    add("P6.receipt", p6_ok,
        {"extKeys": sorted(ext.keys()), "hasMonoDll": isinstance(inst.get("monoDll"), dict),
         "hasWindow": isinstance(inst.get("window"), dict), "hasPosctl": isinstance(inst.get("posctl"), dict),
         "hasDrops": isinstance(receipt.get("drops"), dict), "recompute": sorted(rc.keys()) if isinstance(rc, dict) else None,
         "agentSource": inst.get("agentSourceSha256"), "agentCopy": inst.get("agentCopySha256")})
    failed = [c["id"] for c in checks if not c["ok"]]
    return {"verdict": "OBSERVED_REVIEW_REQUIRED(diagnostic)" if not failed else "UNCOVERED_OR_FAILED",
            "checks": checks, "failed": failed}


def find_process(device, pid, expect_name):
    try:
        for pr in device.enumerate_processes():
            if pr.pid == pid:
                return {"pid": pr.pid, "name": pr.name, "expected": expect_name,
                        "nameOk": (pr.name or "").lower() == expect_name.lower()}
    except Exception as e:
        return {"pid": pid, "name": None, "expected": expect_name, "nameOk": False, "error": str(e)[:160]}
    return {"pid": pid, "name": None, "expected": expect_name, "nameOk": False, "error": "pid-not-found"}


def window_sequence(exports, args, sleep=None, clock=None):
    """P1/P2 通过后的窗时序（attach 与冒烟共用）：pre-roll → mark(start) → window → mark(end) → post-roll。"""
    import time as _time
    sleep = sleep or _time.sleep
    clock = clock or _time.time
    sleep(args.pre_roll)
    start = clock()
    exports.mark_window("window-start")
    sleep(args.window_seconds)
    exports.mark_window("window-end")
    end = clock()
    if args.post_roll > 0:
        sleep(args.post_roll)
    return start, end


def check_attach_args_wiring(source_path=None):
    """AST：cmd_attach 内用到的 args.X 必须全部是 argparse 的 dest（抓 args.window 这类错）。"""
    import ast
    path = source_path or os.path.abspath(__file__)
    with open(path, "r", encoding="utf-8") as f:
        tree = ast.parse(f.read())
    dests = set()
    for node in ast.walk(tree):
        if isinstance(node, ast.Call) and isinstance(node.func, ast.Attribute) and node.func.attr == "add_argument":
            for a in node.args:
                if isinstance(a, ast.Constant) and isinstance(a.value, str) and a.value.startswith("--"):
                    dests.add(a.value[2:].replace("-", "_"))
            for kw in node.keywords:
                if kw.arg == "dest" and isinstance(kw.value, ast.Constant):
                    dests.add(kw.value.value)
    used = set()
    for node in ast.walk(tree):
        if isinstance(node, ast.FunctionDef) and node.name == "cmd_attach":
            for sub in ast.walk(node):
                if (isinstance(sub, ast.Attribute) and isinstance(sub.value, ast.Name)
                        and sub.value.id == "args"):
                    used.add(sub.attr)
    missing = sorted(used - dests)
    return {"ok": not missing, "missing": missing, "used": sorted(used)}


def load_external_json(path):
    """读取并校验 16 字段外部采样 JSON（必需键 + 类型 + 未知键）。返回 (data, error_dict|None)。"""
    try:
        with open(path, "r", encoding="utf-8") as f:
            data = json.load(f)
    except Exception as e:
        return None, {"error": "external-json unreadable", "detail": str(e)[:160]}
    if not isinstance(data, dict):
        return None, {"error": "external-json must be an object"}
    unknown = sorted(set(data.keys()) - set(EXTERNAL_FIELDS))
    if unknown:
        return None, {"error": "external-json has unknown keys", "unknown": unknown}
    required = ("coverageVerdict", "coveredFrames", "samples")
    missing = [k for k in required if k not in data]
    if missing:
        return None, {"error": "external-json missing required keys", "missing": missing}

    def _bad_count(v):
        return isinstance(v, bool) or not isinstance(v, int) or v < 0

    if _bad_count(data["coveredFrames"]) or _bad_count(data["samples"]):
        return None, {"error": "external-json coveredFrames/samples must be int>=0 (bool rejected)",
                      "coveredFrames": data.get("coveredFrames"), "samples": data.get("samples")}
    if not isinstance(data["coverageVerdict"], str):
        return None, {"error": "external-json coverageVerdict must be a string"}
    return data, None


def load_late_external(out_path):
    """stop 之后解析真实 sleepy 产物（.sleepy 的 Stats.txt 或 SLEEPY-DONE.json），派生覆盖三键。
    返回 (ext, source_path|None)。缺失/解析失败 ⇒ UNCOVERED(no-coverage)/0/0。"""
    import glob
    import re
    import zipfile
    d = os.path.dirname(os.path.abspath(out_path)) or "."
    cands = []
    done = os.path.join(d, "SLEEPY-DONE.json")
    if os.path.exists(done):
        cands.append(done)
    direct = os.path.join(d, "client-full.sleepy")
    if os.path.exists(direct):
        cands.append(direct)
    if not cands:
        sleepies = sorted(glob.glob(os.path.join(d, "*.sleepy")))
        if sleepies:
            cands.append(sleepies[-1])
    for src in cands:
        try:
            if src.lower().endswith(".sleepy"):
                z = zipfile.ZipFile(src)
                names = [n for n in z.namelist() if n.lower().endswith("stats.txt")]
                if not names:
                    z.close()
                    continue
                txt = z.read(names[0]).decode("utf-8", "replace")
                z.close()
                samples = 0
                dur = 0.0
                for m in re.finditer(r"(?m)^\s*(Samples|Duration)\s*:\s*([0-9.]+)", txt):
                    if m.group(1) == "Samples":
                        samples = int(float(m.group(2)))
                    else:
                        dur = float(m.group(2))
                ok = samples > 0 and dur > 0
                return ({"coverageVerdict": "COVERED" if ok else "UNCOVERED(no-coverage)",
                         "coveredFrames": samples, "samples": samples, "durationSeconds": dur,
                         "note": "late-json: %s Stats.txt (coveredFrames=Stats.Samples)" % os.path.basename(src)},
                        src)
            with open(src, "r", encoding="utf-8") as f:
                data = json.load(f)
            if not isinstance(data, dict):
                continue
            samples = data.get("samples")
            frames = data.get("coveredFrames")
            if isinstance(samples, bool) or not isinstance(samples, int) or samples < 0:
                samples = 0
            if isinstance(frames, bool) or not isinstance(frames, int) or frames < 0:
                frames = samples
            cov = data.get("coverageVerdict")
            cov = str(cov) if isinstance(cov, str) else ("COVERED" if samples > 0 and frames > 0 else "UNCOVERED(no-coverage)")
            out = {"coverageVerdict": cov, "coveredFrames": frames, "samples": samples,
                   "note": "late-json: %s" % os.path.basename(src)}
            dur = data.get("durationSeconds")
            if isinstance(dur, (int, float)) and not isinstance(dur, bool):
                out["durationSeconds"] = float(dur)
            return out, src
        except Exception:
            continue
    return {"coverageVerdict": "UNCOVERED(no-coverage)", "coveredFrames": 0, "samples": 0,
            "note": "late-json: missing/unparsable"}, None


def cmd_attach(args):
    """真机 1 窗（本 lane 离线阶段不执行）。门控：PREREG sha 必填且匹配 + EtG.exe 进程核验 + mono.dll 身份 + posctl 精确自证。"""
    global PREREG
    if getattr(args, "prereg", None):
        PREREG = os.path.abspath(args.prereg)
    if not args.confirm_prereg:
        print(json.dumps({"ok": False, "error": "refused: --confirm-prereg required"}, ensure_ascii=False))
        return 2
    if not args.prereg_sha256:
        print(json.dumps({"ok": False, "error": "refused: --prereg-sha256 required (pinned, not self-computed)"}, ensure_ascii=False))
        return 2
    if not os.path.exists(PREREG):
        print(json.dumps({"ok": False, "error": "refused: PREREG missing", "path": PREREG}, ensure_ascii=False))
        return 2
    prereg_sha = sha256_file(PREREG)
    if args.prereg_sha256.upper() != prereg_sha:
        print(json.dumps({"ok": False, "error": "refused: prereg sha mismatch (pinned != on-disk)",
                          "onDisk": prereg_sha, "pinned": args.prereg_sha256.upper()}, ensure_ascii=False))
        return 2
    if not args.pid:
        print(json.dumps({"ok": False, "error": "refused: --pid required (driver never launches the game)"}, ensure_ascii=False))
        return 2
    if not args.allow_custom_posctl and (args.posctl_count != 200 or args.posctl_size != 1024):
        print(json.dumps({"ok": False, "error": "refused: P2 requires --posctl-count 200 --posctl-size 1024 (or --allow-custom-posctl)"},
                         ensure_ascii=False))
        return 2
    ext_in = {}
    if getattr(args, "external_json", None):
        ext_in, ext_err = load_external_json(args.external_json)
        if ext_err:
            print(json.dumps(dict(ok=False, **ext_err), ensure_ascii=False))
            return 2
    mono_id = measure_mono_dll(getattr(args, "mono_dll", None))
    if not mono_id.get("matchesRegistered"):
        print(json.dumps({"ok": False, "error": "refused: mono.dll identity gate failed", "monoDll": mono_id},
                         ensure_ascii=False, indent=2))
        return 3
    import time
    import frida  # noqa
    device = frida.get_local_device()
    proc = find_process(device, args.pid, args.expect_process)
    if not proc.get("nameOk"):
        print(json.dumps({"ok": False, "error": "refused: P0 process check failed", "process": proc}, ensure_ascii=False))
        return 3
    ts = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
    outdir = args.out or os.path.join(BUILD_LANE, "native", "%s-291b1" % ts)
    os.makedirs(outdir, exist_ok=True)
    events_path = os.path.join(outdir, "events.jsonl")
    # §6.6 双 SHA：源 → 执行根副本，两处都记录；不一致 ⇒ INVALID(agent-copy-drift)
    agent_src_sha = sha256_file(AGENT)
    agent_dir = os.path.join(outdir, "agent")
    os.makedirs(agent_dir, exist_ok=True)
    agent_copy = os.path.join(agent_dir, "alloc291.js")
    shutil.copyfile(AGENT, agent_copy)
    agent_copy_sha = sha256_file(agent_copy)
    if agent_copy_sha != agent_src_sha:
        print(json.dumps({"ok": False, "error": "INVALID(agent-copy-drift)",
                          "source": agent_src_sha, "copy": agent_copy_sha}, ensure_ascii=False))
        return 3
    with open(agent_copy, "r", encoding="utf-8") as f:
        source = f.read()
    started = now_iso()
    t0 = time.time()
    events_fh = open(events_path, "w", encoding="utf-8")

    def on_message(message, data):
        if message.get("type") == "send":
            events_fh.write(json.dumps(message.get("payload") or {}, ensure_ascii=False) + "\n")
        else:
            events_fh.write(json.dumps({"t": "frida-error", "raw": message}, ensure_ascii=False) + "\n")
        events_fh.flush()

    session = frida.attach(args.pid)
    script = session.create_script(source)
    script.on("message", on_message)
    script.load()
    track = getattr(args, "track", "profiler")
    status = script.exports_sync.start({"track": track})
    abort = None
    posctl = None
    pos_t0 = time.time()
    if track == "entries":
        sp = (status or {}).get("selfProof") or {}
        probe = {"ok": bool(sp.get("ok")), "entriesTrack": True, "selfProof": sp,
                 "listenerRefs": (status or {}).get("listenerRefs", 0),
                 "verdict": "OBSERVED(entries-track)" if sp.get("ok") else "BLOCKED(entry-selfproof-failed)"}
        if not probe["ok"]:
            abort = "P1.entry-selfproof"
    elif track == "gc":
        g = (status or {}).get("gc") or {}
        sp = g.get("selfProof") or {}
        probe = {"ok": bool(sp.get("ok")), "gcTrack": True, "selfProof": sp,
                 "listenerRefs": g.get("listenerRefs", 0),
                 "verdict": "OBSERVED(gc-track)" if sp.get("ok") else "BLOCKED(gc-selfproof-failed)"}
        if not probe["ok"]:
            abort = "P1.gc-selfproof"
    else:
        probe = script.exports_sync.probe_install()
        if not probe.get("ok"):
            abort = "P1.profiler-install"
    if abort is None and track not in ("entries", "gc"):
        posctl = script.exports_sync.posctl({"count": args.posctl_count, "size": args.posctl_size, "gcMid": True})
        if not p2_ok(posctl, args.posctl_count, args.posctl_size):
            abort = "P2.posctl"
    elif abort is None and track in ("entries", "gc"):
        # entries/gc 轨不跑 profiler-only P2.posctl，也不得因此 abort
        posctl = {}
    posctl_rec = dict(posctl or {})
    posctl_rec.update({"count": args.posctl_count, "size": args.posctl_size, "gcMid": True,
                       "wallStart": pos_t0, "wallEnd": time.time()})
    if abort is None:
        win_start_wall, win_end_wall = window_sequence(script.exports_sync, args)
    else:
        win_start_wall = win_end_wall = None
    stop = script.exports_sync.stop()
    buckets_path = None
    if track == "entries":
        rows = (stop or {}).get("allocBuckets") or []
        buckets_path = os.path.join(outdir, "alloc-buckets.tsv")
        with open(buckets_path, "w", encoding="utf-8") as f:
            f.write("bucketStartMs\tbucketEndMs\tcount\tbytes\n")
            for r in rows:
                f.write("%d\t%d\t%d\t%s\n" % (r.get("bucketStartMs", 0), r.get("bucketEndMs", 0),
                                              r.get("count", 0), "null" if r.get("bytes") is None else r.get("bytes")))
    gc_events_path = None
    if track == "gc":
        gc_events = (stop or {}).get("gcEvents") or []
        gc_events_path = os.path.join(outdir, "gc-events.jsonl")
        with open(gc_events_path, "w", encoding="utf-8") as f:
            for e in gc_events:
                f.write(json.dumps(e, ensure_ascii=False) + "\n")
    late = None
    late_src = None
    if getattr(args, "external_json_late", None):
        late, late_src = load_late_external(args.external_json_late)
    try:
        session.detach()
    finally:
        events_fh.close()
    duration = round(time.time() - t0, 3)
    window_rec = {"preRollSeconds": args.pre_roll, "windowSeconds": args.window_seconds, "postRollSeconds": args.post_roll,
                  "windowStartWall": win_start_wall, "windowEndWall": win_end_wall,
                  "posctlBeforeWindow": bool(win_start_wall is not None and posctl_rec["wallEnd"] <= win_start_wall),
                  "markers": (["window-start", "window-end"] if win_start_wall is not None else []),
                  "skipped": abort is not None, "skipReason": abort}
    ext = external_block(note="Very Sleepy 同窗必挂；cover 判定以 coveredFrames/样本数支撑，attach 成功不算覆盖")
    if ext_in:
        ext.update(ext_in)
        if ext_in.get("note"):
            ext["note"] = ext_in["note"]
    if args.external_coverage != "UNCOVERED(no-coverage)" or not ext_in.get("coverageVerdict"):
        ext["coverageVerdict"] = args.external_coverage
    if args.covered_frames:
        ext["coveredFrames"] = int(args.covered_frames)
    if args.external_samples:
        ext["samples"] = int(args.external_samples)
    if late is not None:
        ext.update({k: late[k] for k in ("coverageVerdict", "coveredFrames", "samples") if k in late})
        if late.get("durationSeconds") is not None:
            ext["durationSeconds"] = late["durationSeconds"]
        ext["note"] = ((ext.get("note") or "") + " | " + (late.get("note") or "")).strip(" |")
        try:
            late_out = args.external_json_late
            if late_out.lower().endswith(".sleepy"):
                late_out = late_out + ".external.json"
            with open(late_out, "w", encoding="utf-8") as f:
                json.dump(dict(ext), f, ensure_ascii=False, indent=2)
        except Exception:
            pass
    # 残留②：P5 与 instrument 共用同一 cov_ok（startswith + frames>0 + samples>0）
    cov_ok = (str(ext.get("coverageVerdict") or "").startswith("COVERED")
              and (ext.get("coveredFrames") or 0) > 0 and (ext.get("samples") or 0) > 0)
    cov_source = ("late-json+stats" if late is not None
                  else ("external-json" if getattr(args, "external_json", None)
                        else ("flags" if (args.covered_frames or args.external_samples
                                          or args.external_coverage != "UNCOVERED(no-coverage)") else "default")))
    # R2：instrument 一律取 stop() 后的终态快照（不是 start status）
    fin = stop or {}
    inst = instrument_block(agent_src_sha, frida_version=frida.__version__, attach_time=started, duration=duration,
                            agent_source_sha256=agent_src_sha, agent_copy_sha256=agent_copy_sha,
                            agent_path=agent_copy, execution_root=outdir,
                            track=fin.get("track"), events=fin.get("events", 0),
                            profiler_bytes=fin.get("profilerBytes", 0), entry_bytes=fin.get("entryBytes", 0),
                            bytes=fin.get("bytes", 0), sample_events=fin.get("sampleEvents", 0),
                            sample_dropped=fin.get("sampleDropped", 0),
                            residual_dropped=fin.get("residualDropped", 0),
                            sites=fin.get("sites", 0), sites_skipped=fin.get("sitesSkipped", 0),
                            coverageVerdict=("COVERED(frida-window-events)"
                                             if (cov_ok and (fin.get("sampleEvents") or 0) > 0)
                                             else "UNCOVERED(no-coverage)"),
                            coverage_source=cov_source,
                            note="coverageVerdict 只由外部采样覆盖 + 窗内样本支撑；attach 成功不算覆盖",
                            listener_refs=(stop or {}).get("listenerRefs", 0),
                            buckets_path=buckets_path, listener_keep_alive=(track == "entries"),
                            mono_dll=dict(mono_id, exportsFromAgent={
                                "present": [k for k, v in (fin.get("exports") or {}).items() if v],
                                "missing": fin.get("missing") or []}),
                            window=window_rec, posctl=posctl_rec, probe=probe)
    receipt = {
        "schema": "etgm-alloc291-receipt/1", "ticket": "#291", "lane": "291-b1", "runId": os.path.basename(outdir),
        "mode": "attach", "startedAt": started, "generatedAt": now_iso(),
        "pid": args.pid, "process": proc, "preregPath": PREREG, "preregSha256": prereg_sha,
        "preregBytes": os.path.getsize(PREREG), "agentSha256": agent_src_sha,
        "agentCopySha256": agent_copy_sha, "agentCopyPath": agent_copy,
        "executionRoot": outdir, "externalMonitoring": ext, "instrument": inst,
        "externalMonitoringSource": cov_source,
        "externalMonitoringLate": (os.path.abspath(args.external_json_late) if getattr(args, "external_json_late", None) else None),
        "externalMonitoringLateSource": (os.path.abspath(late_src) if late_src else None),
        "window": window_rec, "posctl": posctl_rec, "probeInstall": probe,
        "track": track, "startPayload": {"track": track}, "skippedByTrack": (track in ("entries", "gc")),
        "skippedGates": (["P2.posctl", "P3.pre-window-selfproof", "P3.window-events", "P3.window-samples",
                          "P4.stack-share", "P5.coverage"] if track in ("entries", "gc") else []),
        "skipReason": ("profiler-gate-skipped:%s-track" % track if track in ("entries", "gc") else None),
        "bucketsRows": (len((stop or {}).get("allocBuckets") or []) if track == "entries" else None),
        "bucketsMissing": (entries_buckets_sparse_ok((stop or {}).get("allocBuckets") or [])[1]
                           if track == "entries" else None),
        "bucketsPath": buckets_path, "listenerKeepAlive": (track == "entries"),
        "gc": ((stop or {}).get("gc") or {}), "gcEvents": ((stop or {}).get("gcEvents") or []),
        "gcEventsPath": gc_events_path,
        "gcCount": ((stop or {}).get("gcCount") if track == "gc" else None),
        "gcTotalMs": ((stop or {}).get("gcTotalMs") if track == "gc" else None),
        "gcMaxMs": ((stop or {}).get("gcMaxMs") if track == "gc" else None),
        "selfProof": ((stop or {}).get("gc") or {}).get("selfProof") if track == "gc"
                     else ((stop or {}).get("selfProof") or probe.get("selfProof") or {}),
        "statusStart": status, "statusStop": stop,
        "drops": define_drops(),
        "recompute": {
            "eventsSha256": sha256_file(events_path),
            "eventsBytes": os.path.getsize(events_path),
            "analyzer": os.path.abspath(ANALYZER),
            "analysisCmd": "%s %s --events %s --out %s" % (sys.executable, ANALYZER, events_path, outdir),
        },
        "classification": "diagnostic/instrumented", "productPass": False,
    }
    with open(os.path.join(outdir, "receipt.json"), "w", encoding="utf-8") as f:
        json.dump(receipt, f, ensure_ascii=False, indent=2)
    r = run([sys.executable, ANALYZER, "--events", events_path, "--out", outdir])
    analysis = None
    try:
        with open(os.path.join(outdir, "analysis.json"), "r", encoding="utf-8") as f:
            analysis = json.load(f)
    except Exception:
        analysis = None
    verdict = evaluate_verdict(receipt, analysis)
    receipt["verdict"] = verdict
    with open(os.path.join(outdir, "receipt.json"), "w", encoding="utf-8") as f:
        json.dump(receipt, f, ensure_ascii=False, indent=2)
    print(json.dumps({"mode": "attach", "outdir": os.path.abspath(outdir), "duration": duration,
                      "analyzerExit": r["exit"], "verdict": verdict["verdict"], "failed": verdict["failed"]},
                     ensure_ascii=False, indent=2))
    return 0 if verdict["verdict"] == "OBSERVED_REVIEW_REQUIRED(diagnostic)" else 4


class _SmokeExports:
    """桩 rpc：走 start/probe/posctl/mark_window/stop 全路径，不接触真进程。"""

    def __init__(self, probe_ok=True, entries_proof_ok=True):
        self.probe_ok = probe_ok
        self.entries_proof_ok = entries_proof_ok
        self.marked = []
        self.stop_called = False
        self.track = "profiler"

    def start(self, opts=None):
        tr = ((opts or {}).get("track") or "profiler")
        self.track = tr
        out = {"schema": "etgm-alloc291/1", "status": "HOOKS-READY", "track": tr,
               "module": {"name": "mono.dll", "base": "0x7ff00000", "size": 2633160},
               "exports": {}, "missing": [], "listenerRefs": 15 if tr == "entries" else 0}
        if tr == "entries":
            out["selfProof"] = {"attempted": True, "ok": self.entries_proof_ok,
                                "countBefore": 0, "countAfter": 1 if self.entries_proof_ok else 0,
                                "delta": 1 if self.entries_proof_ok else 0}
        return out

    def probe_install(self):
        return {"ok": self.probe_ok,
                "verdict": "OBSERVED(profiler-callback-fires)" if self.probe_ok else "UNCOVERED(profiler-callback-silent)",
                "eventsFlag": 128 if self.probe_ok else 0,
                "structPtr": "0xdead0000" if self.probe_ok else None,
                "attachRet": "0xbeef0000" if self.probe_ok else None,
                "domainAfter": "0xdd00" if self.probe_ok else None,
                "bindings": {"arrayNew": self.probe_ok, "arrayNewSpecific": self.probe_ok},
                "nodePtr": "0x0e00000" if self.probe_ok else None,
                "nodeEventsByte": 128 if self.probe_ok else None,
                "nodeCallbackPtr": "0x00cb0000" if self.probe_ok else None,
                "callbackRefs": 1 if self.probe_ok else 0}

    def posctl(self, o):
        return {"ok": True, "track": "profiler", "allocPath": "mono_array_new(domain,eclass,n)",
                "requested": 200, "created": 200, "errors": 0, "requestedSize": 1024,
                "sizeFromGetSize": [1040], "headerBytes": 16, "eventsDelta": 200, "bytesDelta": 208000,
                "callbacksDelta": 200, "sampleDroppedDelta": 0, "gcMidRequested": True, "gcRan": True,
                "midEvents": 100, "midBytes": 104000, "midCaptured": True, "gcResetDetected": False,
                "gcUsedSizeBefore": 1000, "gcUsedSizeMid": 900, "gcUsedSizeAfter": 2000,
                "monotonicStrict": True, "totalSampleDropped": 0, "reentrant": 0}

    def mark_window(self, label):
        self.marked.append(label)

    def stop(self):
        self.stop_called = True
        out = {"schema": "etgm-alloc291/1", "status": "HOOKS-READY", "track": self.track,
               "module": {"name": "mono.dll"}, "exports": {}, "missing": [],
               "events": 1234, "profilerBytes": 80000, "entryBytes": 0, "bytes": 80000,
               "sampleEvents": 3, "sampleDropped": 0, "residualDropped": 0, "sites": 20, "sitesSkipped": 0}
        if self.track == "entries":
            out["listenerRefs"] = 15
            out["allocBuckets"] = [{"bucketStartMs": 0, "bucketEndMs": 100, "count": 40, "bytes": None},
                                   {"bucketStartMs": 100, "bucketEndMs": 200, "count": 50, "bytes": None}]
            out["selfProof"] = {"attempted": True, "ok": self.entries_proof_ok,
                                "countBefore": 0, "countAfter": 1 if self.entries_proof_ok else 0,
                                "delta": 1 if self.entries_proof_ok else 0}
        return out


class _SmokeScript:
    def __init__(self, exports, payloads):
        self.exports_sync = exports
        self._payloads = payloads
        self._handler = None

    def on(self, name, fn):
        self._handler = fn

    def load(self):
        for pl in self._payloads:
            if self._handler:
                self._handler({"type": "send", "payload": pl}, None)


class _SmokeSession:
    def __init__(self, script):
        self._script = script

    def create_script(self, src):
        return self._script

    def detach(self):
        pass


class _SmokeDevice:
    def __init__(self, exports, payloads):
        self.exports = exports
        self.payloads = payloads

    def enumerate_processes(self):
        class P:
            pass

        p = P()
        p.pid = 4242
        p.name = "EtG.exe"
        return [p]

    def attach(self, pid):
        return _SmokeSession(_SmokeScript(self.exports, self.payloads))


class _SmokeFrida:
    def __init__(self, exports, payloads):
        self.__version__ = "17.24.3-smoke"
        self.device = _SmokeDevice(exports, payloads)

    def get_local_device(self):
        return self.device

    def attach(self, pid):
        return self.device.attach(pid)


def _smoke_payloads():
    """mock 一份窗内 events/marker/agg/site，供 analyzer 按 marker ts 聚合。"""
    def ev(ts, size):
        return {"schema": "etgm-alloc291/1", "t": "ev", "seq": 0, "ts": ts, "tid": 1, "track": "profiler",
                "entry": "profiler-alloc", "cls": "0x9300", "clsName": "Game.Bullet", "size": size}

    def site(ts):
        return {"schema": "etgm-alloc291/1", "t": "site", "ts": ts, "tid": 1, "entry": "mono_object_new_fast",
                "size": 64, "stack": ["M:Game.Foo.Update()", "N:mono.dll!mono_object_new_fast"]}

    def agg(marker, ts, events, pb, se, sites, outer):
        return {"schema": "etgm-alloc291/1", "t": "agg", "marker": marker, "ts": ts, "track": "profiler",
                "eventsTotal": events, "profilerBytes": pb, "entryBytes": 0, "bytesTotal": pb,
                "sampleEvents": se, "sampleDropped": 0, "residualDropped": 0, "sites": sites,
                "sitesSkipped": 0, "perEntryOuter": outer}

    out = [{"schema": "etgm-alloc291/1", "t": "ready", "status": "HOOKS-READY", "track": "profiler",
            "module": {"name": "mono.dll"}, "entryHooks": ["mono_object_new_fast"], "ringCapacity": 50000,
            "sampleEvery": 1024},
           agg(None, 0, 0, 0, 0, 0, {}),
           {"schema": "etgm-alloc291/1", "t": "marker", "label": "window-start", "ts": 1000},
           agg("window-start", 1000, 1000, 64000, 1, 0, {"mono_object_new_fast": 100}),
           {"schema": "etgm-alloc291/1", "t": "events", "n": 2, "ev": [ev(1500, 100), ev(2500, 100)]}]
    out += [site(1100 + i * 180) for i in range(20)]
    out += [{"schema": "etgm-alloc291/1", "t": "marker", "label": "window-end", "ts": 5000},
            agg("window-end", 5000, 1200, 76800, 3, 20, {"mono_object_new_fast": 110})]
    return out


def _smoke_external():
    ext = {k: None for k in EXTERNAL_FIELDS}
    ext.update({"tool": "Very Sleepy", "version": "0.91", "sha256": "A" * 64, "target": "EtG.exe",
                "attachTime": now_iso(), "mode": "sampling", "durationSeconds": 60.0, "samples": 60,
                "sampleStartSeconds": 0.0, "sampleEndSeconds": 60.0, "coveredFrames": 120,
                "coveredLongFrames": [1, 2, 3], "coverageVerdict": "COVERED",
                "classification": "diagnostic/instrumented", "productPass": False,
                "note": "attach-smoke stub（无真实采样器）"})
    return ext


def cmd_attach_smoke(args):
    """attach-flow 离线冒烟（G13）：AST 接线 + window_sequence happy/abort + 完整 mock attach（无 frida/进程）。"""
    import contextlib
    import io
    ts = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
    root = args.out or os.path.join(BUILD_LANE, "attach-smoke-%s" % ts)
    os.makedirs(root, exist_ok=True)
    checks = {}

    # 1) AST 接线 + 负控（旧式 args.window 必须被抓）
    wiring = check_attach_args_wiring()
    neg_src = os.path.join(root, "neg_attach_args.py")
    with open(neg_src, "w", encoding="utf-8") as f:
        f.write("import argparse\n\n\ndef cmd_attach(args):\n    return args.window\n\n\n"
                "def main():\n    ap = argparse.ArgumentParser()\n    ap.add_argument('--window-seconds')\n")
    neg = check_attach_args_wiring(neg_src)
    checks["wiring"] = bool(wiring["ok"])
    checks["wiringNegativeControl"] = (not neg["ok"]) and ("window" in neg["missing"])

    # 2) window_sequence happy path
    class E2:
        def __init__(self):
            self.marked = []

        def mark_window(self, label):
            self.marked.append(label)

    calls = []
    clock = [100.0]

    def sleep_stub(s):
        calls.append(s)
        clock[0] += s

    e2 = E2()
    ns = argparse.Namespace(pre_roll=1.0, window_seconds=2.0, post_roll=0.5)
    s, en = window_sequence(e2, ns, sleep=sleep_stub, clock=lambda: clock[0])
    checks["sequenceHappy"] = (calls == [1.0, 2.0, 0.5] and e2.marked == ["window-start", "window-end"] and en > s)

    # 3) 外部 JSON（16 字段）与参数
    ext_path = os.path.join(root, "external.json")
    with open(ext_path, "w", encoding="utf-8") as f:
        json.dump(_smoke_external(), f, ensure_ascii=False)
    prereg_sha = sha256_file(PREREG)

    def mk_args(outdir, external_json=None, probe_ok=True, external_json_late=None, track="profiler"):
        return argparse.Namespace(attach=True, confirm_prereg=True, prereg_sha256=prereg_sha, prereg=PREREG,
                                  pid=4242, expect_process="EtG.exe", pre_roll=0.01, window_seconds=0.02,
                                  post_roll=0.0, posctl_count=200, posctl_size=1024, allow_custom_posctl=False,
                                  external_json=external_json, external_coverage="UNCOVERED(no-coverage)",
                                  covered_frames=0, external_samples=0, mono_dll=None, out=outdir,
                                  external_json_late=external_json_late, track=track)

    def run_stub(outdir, exports, payloads, external_json, external_json_late=None, track="profiler"):
        saved = sys.modules.get("frida")
        sys.modules["frida"] = _SmokeFrida(exports, payloads)
        try:
            with contextlib.redirect_stdout(io.StringIO()):
                return cmd_attach(mk_args(outdir, external_json, external_json_late=external_json_late, track=track))
        finally:
            if saved is None:
                sys.modules.pop("frida", None)
            else:
                sys.modules["frida"] = saved

    # 4) 完整 mock attach（happy）
    happy_dir = os.path.join(root, "happy")
    ex_h = _SmokeExports(True)
    rc_h = run_stub(happy_dir, ex_h, _smoke_payloads(), ext_path)
    rec_h = None
    try:
        with open(os.path.join(happy_dir, "receipt.json"), "r", encoding="utf-8") as f:
            rec_h = json.load(f)
    except Exception:
        rec_h = None
    checks["happyExit0"] = (rc_h == 0)
    checks["happyMarkers"] = (ex_h.marked == ["window-start", "window-end"])
    win = (rec_h or {}).get("window") or {}
    checks["happyWindowRecord"] = bool(win.get("markers") == ["window-start", "window-end"]
                                       and win.get("windowStartWall") is not None
                                       and win.get("windowEndWall") is not None)
    checks["happyVerdict"] = str(((rec_h or {}).get("verdict") or {}).get("verdict", "")).startswith("OBSERVED_REVIEW_REQUIRED")
    ext_h = (rec_h or {}).get("externalMonitoring") or {}
    inst_h = (rec_h or {}).get("instrument") or {}
    checks["probeEventsFlag"] = bool((rec_h or {}).get("probeInstall", {}).get("eventsFlag") == 128)
    checks["probeArrayBindings"] = bool((rec_h or {}).get("probeInstall", {}).get("bindings", {}).get("arrayNew") is True
                                        and (rec_h or {}).get("posctl", {}).get("allocPath") not in (None, "none"))
    checks["probeNodeReadback"] = bool((rec_h or {}).get("probeInstall", {}).get("nodeEventsByte") == 128
                                       and (rec_h or {}).get("probeInstall", {}).get("nodeCallbackPtr")
                                       and (rec_h or {}).get("probeInstall", {}).get("nodePtr"))
    checks["happyCoverageConsistent"] = (ext_h.get("coverageVerdict") == "COVERED"
                                         and inst_h.get("coverageVerdict") == "COVERED(frida-window-events)"
                                         and inst_h.get("coverageSource") == "external-json")

    # 5) abort path（P1 失败）：不发 window-end、不 sleep 窗、stop 必执行、exit 4
    abort_dir = os.path.join(root, "abort")
    ex_a = _SmokeExports(False)
    rc_a = run_stub(abort_dir, ex_a, [], ext_path)
    rec_a = None
    try:
        with open(os.path.join(abort_dir, "receipt.json"), "r", encoding="utf-8") as f:
            rec_a = json.load(f)
    except Exception:
        rec_a = None
    checks["abortExit4"] = (rc_a == 4)
    checks["abortNoWindowMark"] = (ex_a.marked == [] and bool(((rec_a or {}).get("window") or {}).get("skipped")))
    checks["abortStopCalled"] = (ex_a.stop_called is True)

    # 5b) late-json happy：真实 .sleepy Stats.txt ⇒ COVERED + 写盘
    import zipfile
    late_dir = os.path.join(root, "late")
    os.makedirs(late_dir, exist_ok=True)

    def make_sleepy(path, samples=100, dur=90.0):
        with zipfile.ZipFile(path, "w") as z:
            z.writestr("Stats.txt", "Duration: %.3f\nSamples: %d\n" % (dur, samples))

    make_sleepy(os.path.join(late_dir, "client-full.sleepy"))
    late_path = os.path.join(late_dir, "late-external.json")
    rc_l = run_stub(os.path.join(late_dir, "out"), _SmokeExports(True), _smoke_payloads(), None, late_path)
    try:
        with open(os.path.join(late_dir, "out", "receipt.json"), "r", encoding="utf-8") as f:
            rec_l = json.load(f)
    except Exception:
        rec_l = None
    checks["lateHappy"] = bool(rc_l == 0 and rec_l
                               and rec_l["externalMonitoring"]["coverageVerdict"] == "COVERED"
                               and rec_l.get("externalMonitoringSource") == "late-json+stats"
                               and rec_l["externalMonitoring"]["samples"] == 100
                               and rec_l["externalMonitoring"]["coveredFrames"] == 100
                               and os.path.exists(late_path))
    # 5c) late-json 负控：无 .sleepy/Stats ⇒ UNCOVERED、P5 不过、非零退出
    neg_dir = os.path.join(root, "late-neg")
    os.makedirs(neg_dir, exist_ok=True)
    rc_n = run_stub(os.path.join(neg_dir, "out"), _SmokeExports(True), _smoke_payloads(), None,
                    os.path.join(neg_dir, "late-external.json"))
    try:
        with open(os.path.join(neg_dir, "out", "receipt.json"), "r", encoding="utf-8") as f:
            rec_n = json.load(f)
    except Exception:
        rec_n = None
    checks["lateNegative"] = bool(rc_n == 4 and rec_n
                                  and str(rec_n["externalMonitoring"]["coverageVerdict"]).startswith("UNCOVERED")
                                  and rec_n.get("externalMonitoringSource") == "late-json+stats")

    # 6) coverage 四组（P5 与 instrument 同源）
    def cov_instrument(ext_cov, frames, samples, sample_events):
        cov_ok = (str(ext_cov).startswith("COVERED") and frames > 0 and samples > 0)
        return "COVERED(frida-window-events)" if (cov_ok and sample_events > 0) else "UNCOVERED(no-coverage)"

    checks["coverageMatrix"] = (cov_instrument("COVERED", 120, 60, 3) == "COVERED(frida-window-events)"
                                and cov_instrument("UNCOVERED(no-coverage)", 0, 0, 3) == "UNCOVERED(no-coverage)"
                                and cov_instrument("COVERED", 120, 60, 0) == "UNCOVERED(no-coverage)")

    # 7) external-json 负控
    def bad_json(payload, name):
        path = os.path.join(root, "bad-%s.json" % name)
        with open(path, "w", encoding="utf-8") as f:
            json.dump(payload, f)
        outdir = os.path.join(root, "bad-out-%s" % name)
        return run_stub(outdir, _SmokeExports(True), [], path)

    checks["extJsonMissingKey"] = bad_json({"coveredFrames": 1, "samples": 1}, "missing") == 2
    checks["extJsonBoolRejected"] = bad_json({"coverageVerdict": "COVERED", "coveredFrames": True, "samples": 1}, "bool") == 2
    checks["extJsonNegativeRejected"] = bad_json({"coverageVerdict": "COVERED", "coveredFrames": -1, "samples": 1}, "neg") == 2
    checks["extJsonUnknownRejected"] = bad_json({"coverageVerdict": "COVERED", "coveredFrames": 1, "samples": 1, "bogus": 1}, "unknown") == 2
    checks["extJsonNonStringRejected"] = bad_json({"coverageVerdict": 1, "coveredFrames": 1, "samples": 1}, "nonstr") == 2

    # 4b) entries 轨（100ms 分桶 + listener 保引用 + 自证；桩 frida 不接触进程）
    def load_receipt(d):
        try:
            with open(os.path.join(d, "receipt.json"), "r", encoding="utf-8") as f:
                return json.load(f)
        except Exception:
            return None

    entries_dir = os.path.join(root, "entries")
    ex_e = _SmokeExports(True)
    rc_e = run_stub(entries_dir, ex_e, _smoke_payloads(), ext_path, track="entries")
    rec_e = load_receipt(entries_dir)
    checks["entriesExit0"] = (rc_e == 0)
    checks["entriesTrack"] = bool(rec_e and rec_e.get("track") == "entries"
                                  and rec_e.get("listenerKeepAlive") is True
                                  and rec_e.get("instrument", {}).get("listenerRefs", 0) > 0)
    checks["entriesBucketsPath"] = bool(rec_e and rec_e.get("bucketsPath")
                                        and os.path.exists(rec_e.get("bucketsPath"))
                                        and (rec_e.get("selfProof") or {}).get("ok") is True)
    checks["entriesSelfProof"] = bool(rec_e and entries_buckets_ok(rec_e.get("statusStop", {}).get("allocBuckets") or []))
    bad_entries_dir = os.path.join(root, "entries-negative")
    ex_b = _SmokeExports(True, entries_proof_ok=False)
    rc_b = run_stub(bad_entries_dir, ex_b, _smoke_payloads(), ext_path, track="entries")
    rec_b = load_receipt(bad_entries_dir)
    checks["entriesNegative"] = bool(rc_b == 4 and rec_b
                                     and rec_b.get("window", {}).get("skipReason") == "P1.entry-selfproof")
    checks["startPayloadTrack"] = bool((rec_h or {}).get("startPayload", {}).get("track") == "profiler"
                                        and (rec_e or {}).get("startPayload", {}).get("track") == "entries")
    checks["entriesNoProfilerGate"] = bool(rec_e
                                           and (rec_e.get("statusStart") or {}).get("status") not in
                                               ("BLOCKED(profiler-node-readback-failed)", "BLOCKED(profiler-install-silent)")
                                           and (rec_e.get("probeInstall") or {}).get("entriesTrack") is True
                                           and (rec_e.get("selfProof") or {}).get("ok") is True)

    result = {"mode": "attach-smoke", "ok": all(checks.values()), "root": os.path.abspath(root),
              "wiringMissing": wiring.get("missing"), "checks": checks}
    print(json.dumps(result, ensure_ascii=False, indent=2))
    return 0 if result["ok"] else 1


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--selftest", action="store_true")
    ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--attach-check", action="store_true")
    ap.add_argument("--attach-smoke", action="store_true", help="离线 attach-flow 冒烟（桩 frida，不接触进程）")
    ap.add_argument("--verify-window-identity", action="store_true")
    ap.add_argument("--mono-dll", default=None)
    ap.add_argument("--attach", action="store_true")
    ap.add_argument("--track", choices=["profiler", "entries", "gc"], default="profiler",
                    help="采集轨：profiler（legacy 回调）或 entries（Interceptor 入口 + 100ms 分桶 + 自证）")
    ap.add_argument("--pid", type=int)
    ap.add_argument("--process", default=None)
    ap.add_argument("--pre-roll", type=float, default=10.0)
    ap.add_argument("--window-seconds", type=float, default=60.0)
    ap.add_argument("--post-roll", type=float, default=0.0)
    ap.add_argument("--expect-process", default="EtG.exe")
    ap.add_argument("--external-coverage", default="UNCOVERED(no-coverage)",
                    help="外部采样覆盖判词（如 COVERED）；attach 成功不自动算覆盖")
    ap.add_argument("--covered-frames", type=int, default=0, help="外部采样覆盖帧数（P5 需 >0）")
    ap.add_argument("--external-samples", type=int, default=0, help="外部采样样本数（P5 需 >0）")
    ap.add_argument("--external-json-late", default=None,
                    help="stop 后解析同目录真实 .sleepy/Stats.txt 或 SLEEPY-DONE.json，派生覆盖三键并写入该路径（缺失⇒UNCOVERED）")
    ap.add_argument("--external-json", default=None,
                    help="外部采样 16 字段 JSON（Very Sleepy 报表映射；键必须属于 EXTERNAL_FIELDS）")
    ap.add_argument("--posctl-count", type=int, default=200)
    ap.add_argument("--posctl-size", type=int, default=1024)
    ap.add_argument("--allow-custom-posctl", action="store_true")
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
    if args.attach_smoke:
        return cmd_attach_smoke(args)
    if args.verify_window_identity:
        return cmd_verify_identity(args)
    if args.attach:
        return cmd_attach(args)
    ap.error("one of --selftest / --dry-run / --attach-check / --verify-window-identity / --attach required")


if __name__ == "__main__":
    sys.exit(main())
