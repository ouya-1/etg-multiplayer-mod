"""Assemble and audit the complete offline deliverable without promoting runtime acceptance."""
from __future__ import annotations

import argparse
from collections import Counter
import heapq
import importlib.metadata
import json
from pathlib import Path
import subprocess
import sys

from audit import canonical, digest, file_record, stable_id, write_json, write_rows
from coverage import CATEGORIES, STAGES
from graph import rows
from pipeline import checked_output


PROBES = {
    "virtual_dispatch": "At this IL/source call site, observe the host's concrete receiver type and invoked override for one instantiated resource variant; bind both to the frozen assembly signature. Do not execute gameplay on the client.",
    "implicit_dispatch": "Trace this component's native lifecycle or coroutine MoveNext entry/exit, instance lease and floor on the host; compare replica spawn/terminal ownership without enabling client AI.",
    "dynamic_entry": "Observe only this reflection/delegate/runtime-load site: resolved method/type or asset key, caller, owner lease and versioned content identity. Distinguish never-executed configuration from an observed call.",
    "dynamic_event_handler": "Record this subscription's concrete delegate invocation list at add/remove and the actual dispatch count; classify each callback's state writes before any cosmetic replay.",
    "anonymous_delegate_dispatch": "Observe this exact anonymous body at delegate creation and invocation, recording captured owner/lease and subscription removal. A stable syntax identity does not prove execution or justify replaying client gameplay.",
    "unresolved_symbolic_endpoint": "First resolve the recorded declared signature, generic substitutions and forwarding assemblies offline. If runtime-dependent, trace only the concrete receiver/target at this recorded site; never join by similar names.",
    "unbound_source_operation": "Reinspect the recorded Roslyn expression and referenced API signatures against the frozen compile list. For dynamic binding, sample its concrete target and argument types on an authorized host run.",
    "fullinspector_object_index_binding": "Read the field's FullInspector serializer schema, then map that typed index to the same component's _objectReferences. If runtime replacement is involved, observe the resolved field on that one host instance and its lease.",
    "fsm_runtime_dispatch": "For this FSM only, trace current state, dispatched event, action entry/exit and variable changes through one native interaction; count fee/reward/state effects on the authority side and verify no duplicate client execution.",
    "fsm_transition_target": "Resolve local versus global/external transition targets from this FSM's serialized event record; if still ambiguous, trace that event and resulting state once on the host without invoking a client action.",
    "script_null": "Inspect this object's owner prefab and whether the matching native load retains a component at the null script slot; do not assign a class or defect solely from its name.",
    "enemy_database_prefab_unresolved": "Resolve this exact database GUID/path in the full content catalog; if loaded dynamically, observe the host's requested key and returned prefab identity during its legitimate spawn.",
    "unknown_component_class": "Resolve this MonoScript assembly/namespace/class against matching managed metadata first; then observe native component retention only if forwarding or runtime injection remains unresolved.",
}


def annotated_issues(path):
    for row in rows(path):
        row.setdefault("minimumValidation", {
            "scope": row.get("subject") or row.get("evidence"),
            "probe": PROBES.get(row["kind"], "Reproduce this recorded parsing/reference failure offline with its frozen bytes first; then observe only the unresolved operation and concrete target if runtime binding remains necessary."),
            "authorization": "plan_only_no_game_launch", "versionFreeze": "inputs.json and test-plan.json",
            "oracle": "Resolve this exact site/variant or retain an explicit bounded unknown; no automatic coverage promotion."})
        yield row


def merge_sorted(path, streams):
    count, last, previous = 0, None, None
    with path.open("w", encoding="utf-8", newline="\n") as target:
        for row in heapq.merge(*streams, key=lambda r: r["id"]):
            if last == row["id"]:
                if previous != canonical(row):
                    raise ValueError("Conflicting final identity: " + last)
                continue
            previous = canonical(row)
            target.write(previous + "\n")
            last = row["id"]
            count += 1
    return count


def powershell_literal(value):
    return "'" + str(value).replace("'", "''") + "'"


def entry_commands(out, cecil):
    return {
        "reproduce": [
            "$run = Join-Path 'local' ('sync-audit-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))",
            "$reuse = " + powershell_literal(out),
            "$cecil = " + powershell_literal(cecil),
            "py -3.13 tools/sync_audit/audit.py init --out $run",
            "py -3.13 tools/sync_audit/pipeline.py --out $run --reuse $reuse --cecil $cecil",
            "py -3.13 tools/sync_audit/evidence.py --project . --out $run",
            "py -3.13 tools/sync_audit/evidence.py --project . --out $run --verify-repeat",
            "py -3.13 tools/sync_audit/validate.py --out $run",
            "py -3.13 tools/sync_audit/pipeline.py --out $run --force --cecil $cecil",
            "py -3.13 tools/sync_audit/finalize.py --out $run --require-repeat",
            "py -3.13 tools/sync_audit/finalize.py --out $run --require-repeat --verify-repeat",
        ],
        "dependencyPreparation": {
            "reuse": "pipeline.py copies the pinned python-deps from the verified reuse directory; no global installation.",
            "withoutReuse": "py -3.13 -m pip install --no-deps --only-binary=:all: --target (Join-Path $run 'python-deps') TypeTreeGeneratorAPI==0.0.10",
        },
        "query": "py -3.13 tools/sync_audit/graph.py query --out " + powershell_literal(out) +
                 " --text MimicAwakenBehavior --direction out --limit 8",
    }


def build(out, require_repeat):
    inputs = json.loads((out / "inputs.json").read_text())
    project = Path(inputs["project"])
    checked_output(project, out)
    reviews = list(rows(out / "reviewed-coverage.jsonl"))
    sites = list(rows(out / "review-inventory.jsonl"))
    edges = []
    for row in rows(out / "review-relations.jsonl"):
        row["id"] = stable_id(row)
        edges.append(row)
    review_issues = []
    for review in reviews:
        for stage, record in review["chain"].items():
            if record["status"] != "not_established":
                continue
            row = {"kind": "review_chain_break", "subject": review["subject"],
                   "evidence": {"review": review["id"], "stage": stage, "detail": record},
                   "impact": review["gaps"], "minimumValidation": review["minimumValidation"]}
            row["id"] = stable_id(row)
            review_issues.append(row)
    for row in rows(out / "artifact-unresolved.jsonl"):
        row["id"] = stable_id(row)
        review_issues.append(row)
    counts = {
        "inventory": merge_sorted(out / "inventory.jsonl", [rows(out / "base-inventory.jsonl"), iter(sorted(sites, key=lambda r: r["id"]))]),
        "relations": merge_sorted(out / "relations.jsonl", [rows(out / "base-relations.jsonl"), iter(sorted(edges, key=lambda r: r["id"]))]),
        "unresolved": merge_sorted(out / "unresolved.jsonl", [annotated_issues(out / "base-unresolved.jsonl"), iter(sorted(review_issues, key=lambda r: r["id"]))]),
        "coverage": merge_sorted(out / "coverage.jsonl", [rows(out / "automatic-coverage.jsonl"), iter(sorted(reviews, key=lambda r: r["id"]))]),
    }
    dispositions = [{"id": r["id"], "disposition": "reviewed_source_evidence",
                     "processed": "version_checked_source_anchor"} for r in sites]
    merge_sorted(out / "dispositions.jsonl", [rows(out / "automatic-dispositions.jsonl"),
                                            iter(sorted(dispositions, key=lambda r: r["id"]))])
    nodes = {r["id"] for r in rows(out / "inventory.jsonl")}
    disposed = {r["id"] for r in rows(out / "dispositions.jsonl")}
    checks = {"every_inventory_node_has_disposition": nodes == disposed, "review_count_at_least_8": len(reviews) >= 8,
              "reviewed_each_category": all(any(c in r["categories"] for r in reviews) for c in CATEGORIES),
              "positive_missing_indeterminate_samples": {"positive_partial_source_chain", "suspected_missing", "indeterminate"} <= {r["sampleKind"] for r in reviews}}
    checks["null_script_not_falsely_classified"] = all(r["categories"] == ["unclassified"] and r["verificationLevel"] == "unverified"
                                                      for r in reviews if r["sampleKind"] == "indeterminate")
    contracts, bad_subjects, counts_by_category = [], [], {}
    for row in rows(out / "coverage.jsonl"):
        if row["subject"] not in nodes:
            bad_subjects.append(row["id"])
        required = ("inputVersion", "resourceVariant", "trigger", "state", "authority", "associationStatus", "verificationLevel",
                    "chain", "lifecycle", "ownership", "evidence", "gaps", "minimumValidation", "counterexample")
        missing = [k for k in required if k not in row]
        if not row.get("inputVersion"):
            missing.append("nonempty_inputVersion")
        if missing or set(row["chain"]) != set(STAGES):
            contracts.append({"id": row["id"], "missing": missing})
        for category in row["categories"]:
            counts_by_category.setdefault(category, Counter())[row["associationStatus"]] += 1
    checks["coverage_contracts"] = not contracts
    checks["coverage_subjects_exist"] = not bad_subjects
    relation_failures, symbolic, edge_kinds = [], 0, Counter()
    for row in rows(out / "relations.jsonl"):
        edge_kinds[row["kind"]] += 1
        if row["from"] not in nodes:
            relation_failures.append({"id": row["id"], "from": row["from"]})
        if row["to"] not in nodes:
            symbolic += 1
        if not row.get("evidence") or not row.get("confidence"):
            relation_failures.append({"id": row["id"], "reason": "missing_provenance_or_confidence"})
    checks["relation_source_and_provenance"] = not relation_failures
    checks["typed_review_chain_edges"] = all(edge_kinds[k] > 0 for k in ("capture", "encode", "route", "apply", "cleanup"))
    scanner_issues = Counter(r["kind"] for r in rows(out / "unresolved.jsonl"))
    checks["no_scanner_parse_failure"] = not any(count for kind, count in scanner_issues.items()
                                                if kind.endswith("_failure") or kind == "source_binding_error")
    checks["native_export_matches_assemblies"] = all(r["matches"] for r in inputs["reuseAssemblyHashes"])
    checks["native_export_byte_comparison"] = not inputs["decompilationByteComparison"]["different"] and not inputs["decompilationByteComparison"]["missing"]
    resource = json.loads((out / "resource-scan.json").read_text())
    graph = json.loads((out / "graph-statistics.json").read_text())
    coverage = json.loads((out / "coverage-statistics.json").read_text())
    crosscheck = json.loads((out / "crosscheck-statistics.json").read_text())
    manifest = json.loads((out / "pipeline-manifest.json").read_text())
    repeated = {s: r.get("repeatComparison") for s, r in manifest["stages"].items()}
    checks["full_pipeline_repeatability"] = len(repeated) == 9 and all(v and all(v.values()) for v in repeated.values())
    artifact_repeat = json.loads((out / "artifact-repeatability.json").read_text())
    checks["artifact_repeatability"] = artifact_repeat["status"] == "PASS"
    test = json.loads((out / "tool-validation.json").read_text())
    checks["own_tool_tests_pass"] = test["status"] == "PASS"
    execution = json.loads((out / "pipeline-execution.json").read_text())
    cecil = next(arg.removeprefix("-p:CecilPath=") for command in execution["commands"]
                 for arg in command["command"] if arg.startswith("-p:CecilPath="))
    entry_path = out / "entry-validation.json"
    entry_validation = json.loads(entry_path.read_text()) if entry_path.exists() else None
    if entry_validation:
        checks["executable_entry_and_fresh_reuse"] = (
            entry_validation["status"] == "PASS" and
            entry_validation["entryKey"] == stable_id(entry_commands(out, cecil)))
    protection_command = [sys.executable, str(project / "tools/sync_audit/audit.py"), "protect", "--out", str(out)]
    protected = subprocess.run(protection_command, capture_output=True, text=True, check=False)
    protection = json.loads((out / "protection-check.json").read_text())
    checks["protected_baseline_unchanged"] = protected.returncode == 0 and not protection["newProtectedFiles"]
    artifacts = json.loads((out / "artifact-identities.json").read_text())
    tools = [file_record(p, "audit_tool_or_test") for root in (project / "tools/sync_audit", project / "etg-test-lab/support/sync_audit")
             for p in sorted(root.rglob("*")) if p.is_file() and not any(x in p.parts for x in ("bin", "obj", "__pycache__"))]
    inputs["auditToolIdentities"] = tools
    inputs["pipelineVersions"] = manifest["versions"]
    inputs["assemblyIdentities"] = [r for r in rows(out / "code-inventory.jsonl") if r["kind"] == "assembly"]
    inputs["compileManifest"] = file_record(out / "code-config.json", "source_and_reference_compile_manifest_not_product_build")
    prior = json.loads((project / "local/decomp-feasibility-20261008-222848/feasibility-summary.json").read_text(encoding="utf-8-sig"))
    inputs["tools"]["reusedExportTool"] = prior["decompilation"]["tool"]
    inputs["tools"]["typeTreeGeneratorAPI"] = next(
        d.version for d in importlib.metadata.distributions(path=[str(out / "python-deps")])
        if d.metadata["Name"].lower() == "typetreegeneratorapi")
    scanner_bin = project / "tools/sync_audit/bin/Debug/net8.0"
    inputs["tools"]["scannerDependencyVersions"] = sorted(json.loads((scanner_bin / "AuditScan.deps.json").read_text())["libraries"])
    inputs["compiledAuditTools"] = [file_record(p, "compiled_audit_tool_dependency") for p in sorted(scanner_bin.glob("*.dll"))]
    sdk = subprocess.run(["dotnet", "--version"], capture_output=True, text=True, check=True)
    inputs["tools"]["dotnetSdk"] = sdk.stdout.strip()
    inputs["artifactIdentityIndex"] = file_record(out / "artifact-identities.json", "independent_source_build_installed_archive_test_identities")
    inputs["rawArtifactIndex"] = file_record(out / "artifact-inventory.jsonl", "raw_test_artifact_identity_index")
    inputs["rawArtifactPolicy"] = "Fingerprint-only except explicitly reviewed raw artifacts. No referenced Markdown is followed."
    write_json(out / "inputs.json", inputs)
    ignored = {"full_pipeline_repeatability"} if not require_repeat else set()
    passed = all(v for k, v in checks.items() if k not in ignored)
    report = {"status": "PASS" if passed else "FAIL", "checks": checks, "counts": counts,
        "categoryAssociationCounts": counts_by_category, "relationKinds": edge_kinds, "unresolvedSymbolicTargets": symbolic,
        "contractFailures": contracts[:30], "badSubjects": bad_subjects[:30], "relationFailures": relation_failures[:30],
        "repeatability": repeated, "toolValidation": file_record(out / "tool-validation.json", "own_tool_validation"),
        "execution": execution,
        "entryValidation": file_record(entry_path, "executable_entry_and_fresh_reuse") if entry_validation else None,
        "protectionCommand": {"command": protection_command, "exitCode": protected.returncode, "stdout": protected.stdout},
        "protection": protection, "newFiles": tools,
        "newToolAndTestFilePaths": sorted(str(p) for root in (project / "tools/sync_audit", project / "etg-test-lab/support/sync_audit")
                                          for p in root.rglob("*") if p.is_file()),
        "newAuditFilePaths": sorted({str(p) for p in out.rglob("*") if p.is_file()} |
                                   {str(out / n) for n in ("summary.txt", "index.json", "audit-validation.json",
                                                          "final-repeatability.json")}),
        "policy": {"gameStarted": False, "productBuilt": False, "deployed": False, "existingTestsRun": False,
                   "projectMarkdownRead": False, "imagesViewed": False, "stoppedResearchResumed": False,
                   "hashesDoNotProveCompleteSaveIsolation": True},
        "completionCeiling": "Limited-input offline coverage audit only; not full-game semantic exhaustion, implementation completion or dual-endpoint acceptance."}
    write_json(out / "audit-validation.json", report)
    summary(out, inputs, counts, coverage, crosscheck, resource, graph, reviews, artifacts, report)
    filenames = ("inputs.json", "inventory.jsonl", "relations.jsonl", "coverage.jsonl", "dispositions.jsonl", "unresolved.jsonl",
                 "findings.jsonl", "mechanisms.json", "test-plan.json", "summary.txt", "audit-validation.json", "reviewed-coverage.jsonl",
                 "review-evidence.json", "longitudinal.json", "channels.json", "enemy-boss-index.jsonl", "artifact-identities.json",
                 "artifact-inventory.jsonl", "artifact-repeatability.json", "timing-budget.json", "resource-scan.json",
                 "graph-statistics.json", "coverage-statistics.json", "crosscheck-statistics.json",
                 "pipeline-manifest.json", "tool-validation.json", "protection-check.json")
    if entry_validation:
        filenames += ("entry-validation.json",)
    write_json(out / "index.json", {"artifacts": [file_record(out / name, "audit_deliverable") for name in filenames],
        "entry": "summary.txt", **entry_commands(out, cecil),
        "shell": {"path": "C:/Users/17559/.cache/codex-runtimes/codex-primary-runtime/dependencies/native/powershell/pwsh.exe",
                  "arguments": ["-NoProfile"], "cwd": str(project)},
        "queryScope": "audit.sqlite indexes base resolved graph; reviewed boundary edges are in relations.jsonl and review-relations.jsonl.",
        "incremental": "Fresh input baseline for changes. --reuse copies only content-key-matching stages; --force verifies stable outputs. Frozen drift refuses execution."})
    print(canonical({"status": report["status"], "checks": checks, "counts": counts}), flush=True)
    return 0 if passed else 1


def finding_summary(out):
    findings = list(rows(out / "findings.jsonl"))
    if not findings or len({r["id"] for r in findings}) != len(findings):
        raise ValueError("Summary requires nonempty, unique current findings.")
    return ["  " + canonical({key: row[key] for key in (
        "id", "seedStatus", "title", "condition", "verificationLevel", "notNativeAcceptance")})
        for row in sorted(findings, key=lambda r: r["id"])]


def summary(out, inputs, counts, coverage, crosscheck, resource, graph, reviews, artifacts, report):
    resource_counts = resource["counts"]
    resource_brief = {
        "containers": len(inputs["resourceFiles"]), "serializedFiles": graph["nodesByKind"]["resource_file"],
        "objects": graph["nodesByKind"]["resource_object"],
        "parsedObjects": sum(v for k, v in resource_counts.items() if k.startswith("typeTree:")),
        "animationLibraries": resource_counts.get("script:tk2dSpriteAnimation", 0),
        "animationClips": graph["nodesByKind"]["animation_clip"], "frameEvents": resource_counts["animationEvents"],
        "FSM": resource_counts.get("script:PlayMakerFSM", 0), "nullScripts": resource_counts["nullScriptPointers"],
        "resolvedPointers": resource_counts["pointer:resolved"]}
    category_notes = {
        "player_equipment": ("玩家、武器、道具、协同与同伴", "发现玩家/装备继承与数据库条目；活动姿态 envelope 有身份与时钟门。道具、协同和同伴副作用不由姿态链路证明；验证绑定、效果与一次性副作用。"),
        "enemies_bosses": ("敌人、Boss、生成/变形/死亡", "发现敌人根、行为配置、脚本选择器和 Boss 元数据；宝箱怪 fire 事件帧关联到原生玩法回调。缺口是事件的纯表现分离及各变体生命周期；验证触发数、主机子弹数与客机无重复玩法。"),
        "combat_effects": ("弹幕、光束、碰撞、爆炸与 Goop", "发现弹库、脚本、光束和区域配置；Goop 操作的发布、编码、接收、过期和去重有源码证据。客户端原生效果权限尚不能仅靠发布门证明；验证伤害/状态推进与清理。"),
        "presentation": ("动画、附属效果、材质、粒子、拖尾及音效", "发现动画事件、VFXPool、材质及粒子配置；墙体变换顺序有源码候选。资源映射、分离后代、租期和外部粒子位移仍需分别验证；不能把主体帧当全部表现。"),
        "world_transactions": ("场景交互、机关、掉落、商店及 NPC", "发现可交互类型、数据库和 FSM 动作；NPC 票据/预约/支付链路有局部权限证据。不能推广到所有服务与掉落；验证幂等扣费、奖励、重复请求及恢复结果。"),
        "floors_routes": ("普通/隐藏楼层、特殊路线、房间与地图", "发现地牢包及目的地配置；楼层描述符与 readiness 有源码关联。路线前置条件和唯一对象仍需匹配版本验证；验证旧楼层包拒绝、特殊目的地及晚加入。"),
        "session_lifecycle": ("死亡、复活、退出、恢复、持久化与结局", "发现生命周期入口和状态类型；恢复 namespace 与安装迁移存在静态重入风险。不是已证实的原生故障原因；验证同一 namespace 的安装次数及切换/重连失效。"),
        "transport_timing": ("传输、队列预算、表现时钟和性能", "发现消息常量及调用/应用边界；敌人历史与 freshness 使用不同时间语义。尚无原生卡顿因果；按 timing-budget.json 分开测量采样、到达、排队、应用、显示和重建。"),
        "unclassified": ("未分类", "对象与配置均保留。缺少具体类型/状态语义时不猜测归类；先解析组件与运行入口，再进行最小授权运行探针。"),
    }
    lines = [
        "同步覆盖离线审计",
        "状态：" + report["status"] + "。详见 audit-validation.json；所有验证维度彼此独立。",
        "范围：当前三个核心程序集、相关托管依赖、37 个资源容器，以及当前 src/*.cs。未读取项目既有 Markdown。",
        "本轮未启动游戏、未构建产品、未部署、未修改协议/产品/既有测试/存档或恢复停止研究。",
        "",
        "一、分母与范围",
        "图节点 {inventory}；关系 {relations}；覆盖记录 {coverage}；显式未解析项 {unresolved}。".format(**counts),
        "资源统计：" + canonical(resource_brief) + "；完整分类型计数见 resource-scan.json。",
        "图分类统计：" + canonical(graph["nodesByKind"]),
        "反向通道及 Boss 根统计：" + canonical(crosscheck),
        "自动候选与人工复核记录分别保留。类型、资源对象、行为变体、协议常量不能混成完成率。",
        "分类允许交叉；unclassified 单列，不被分配给看似相近的类别。全部节点均有 dispositions.jsonl 处理状态。",
        "属性访问器、委托声明和按源码位置区分的 lambda 已补入枚举；它们改变了早期试跑分母，最终以本次产物为准。匿名委托的实际调用仍单列未解析。",
        "解析成功不等于运行时已执行。自动 partially_linked 只说明准确绑定的基类/API 访问，不代表行为被捕获或端到端已覆盖。",
        "",
        "二、各类发现、关联、缺口与最小验证",
    ]
    for category, stats in coverage["byCategory"].items():
        labels = [r for r in reviews if category in r["categories"]]
        title, note = category_notes[category]
        lines.append(title + " (" + category + ")：" + canonical(stats))
        lines.append("  " + note)
        for row in labels:
            lines.append("  代表：" + row["id"] + "；关联=" + row["associationStatus"] + "；策略=" +
                         row["authority"]["executionStrategy"] + "；验证=" + row["verificationLevel"])
            lines.append("  逐阶段断点与具体探针见 reviewed-coverage.jsonl 中该记录；本审计未执行原生运行。")
        if not labels:
            lines.append("  未分类条目保留原始资源/类型身份和动态派发断点；须先按具体状态写入及组件关系归类，不按名字认定覆盖。")
    lines += [
        "",
        "三、真实纵向与回归种子",
        "纵向样例：MimicAwakenBehavior 资源 -> 主体/ChildAnimator -> 跨包 tk2d 动画库 -> fire 帧 -> 原生回调 -> BulletScript；Mod 的 SetSprite 不等于执行原版动画事件。",
        "路径只允许组件挂载、ChildAnimator 和 library，排除了 OtherVFX 可达但不属于主体订阅的动画库。完整证据见 longitudinal.json。",
        "当前光束按 id+sequence 保留多代分片；金蛇材质容许真正未使用空槽；墙 Boss 在 IsPerpendicular 重建前设置旋转和缩放。三者均为当前源码候选，不能重复登记为旧问题仍未修。",
        "墙 Boss 几何顺序不等于资源映射异常已解决；Meduzi 枪口、眼睛、烟雾逐粒子位移、拖尾是不同机制，不能由主体动画覆盖推导。",
        "本次 findings 的逐项版本状态如下；candidate_handled 仅表示源码规则识别到候选，不等于离线测试或原生验收通过：",
        *finding_summary(out),
        "卡顿仍须同冻结版本的双端测量。静态分配/重建风险、离线基准和原生因果严格分开。",
        "",
        "四、版本与既有结果",
        "当前源码 namespace：" + canonical(artifacts["currentSource"]["versionNamespaces"]),
        "构建 DLL SHA256：" + artifacts["build"]["sha256"],
        "安装 DLL SHA256：" + artifacts["installed"]["sha256"],
        "交付 ZIP 与内部 DLL、原始测试产物分别取证；原始产物数：" + str(artifacts["rawArtifactCount"]),
        "real-play-20261008-191941-864 仍为 FAIL，包含 Combat bot downed; survival not passed，未恢复该场次。",
        "墙 Boss baseline 的 564 检查不代表完整变异流程通过；shadow-part-resolution 以资源拒绝异常提前结束。历史 API 哈希一致也不能代替当前源码/夹具/双端匹配。",
        "",
        "五、后续划分",
        "mechanisms.json：8 组独立所有权建议，按影响、证据、权威风险、成本排序；包含适用条件、例外、确切入口、文件、兼容性与回退条件。",
        "test-plan.json：192 个机制×生命周期/故障条件参数用例；均为计划，未执行原生测试。",
        "优先复核权限/事务、恢复状态迁移和时钟预算；随后扩展已有租期/纯表现/路由设施。不得以通用引擎替换证据，不得删除未证明等价的特例。",
        "停止的隔离研究需要用户重新授权；本轮只记录静态证据与后续边界，不分配或重启。",
        "",
        "六、复现与保护",
        "入口 index.json；pipeline.py 以输入/工具/依赖输出哈希做阶段复用，冻结输入漂移会拒绝运行；新版本需新建 run，再 --reuse 旧阶段。",
        "同输入 --force 逐阶段比较输出；审计自身测试含跨资源/循环/同名不同对象/空指针/缺失脚本/继承事件/失败保留/版本变异/来源/误关联负例。",
        "保护检查：" + canonical(report["protection"]),
        "未变哈希仅证明列明的输入边界，不代表完整存档隔离证明。新增工具和测试逐项列于 inputs.json/audit-validation.json。",
        "",
        "结论边界：完成的是限定输入与方法边界下的同步覆盖审计，不是数学意义的全游戏语义穷尽，不是全部联机实现完成，更不是原生双端验收通过。",
        "静态虚调用、反射、委托数据流、生命周期、协程、FSM 调度、FullInspector 对象索引和运行时生成/克隆等未解析项见 unresolved.jsonl，不能被自动关联分数掩盖。",
    ]
    (out / "summary.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    parser.add_argument("--require-repeat", action="store_true")
    parser.add_argument("--verify-repeat", action="store_true", help="Compare stable final deliverables with the previous assembly.")
    args = parser.parse_args()
    files = ("inventory.jsonl", "relations.jsonl", "coverage.jsonl", "unresolved.jsonl", "findings.jsonl",
             "mechanisms.json", "test-plan.json", "timing-budget.json", "longitudinal.json", "summary.txt")
    before = {n: digest(args.out / n) for n in files} if args.verify_repeat else {}
    code = build(args.out.resolve(), args.require_repeat)
    if args.verify_repeat:
        after = {n: digest(args.out / n) for n in files}
        comparison = {n: before[n] == after[n] for n in files}
        write_json(args.out / "final-repeatability.json", {"before": before, "after": after, "comparison": comparison,
                   "metadataExcluded": ["inputs.json audit-tool listing", "index.json", "audit-validation.json run/file listing"],
                   "status": "PASS" if all(comparison.values()) else "FAIL"})
        report = json.loads((args.out / "audit-validation.json").read_text())
        report["finalAssemblyRepeatability"] = comparison
        if not all(comparison.values()):
            report["status"] = "FAIL"
            code = 1
        write_json(args.out / "audit-validation.json", report)
        index = json.loads((args.out / "index.json").read_text())
        index["artifacts"] = [file_record(Path(r["path"]), r["role"]) for r in index["artifacts"]]
        index["artifacts"].append(file_record(args.out / "final-repeatability.json", "final_assembly_repeatability"))
        write_json(args.out / "index.json", index)
    raise SystemExit(code)
