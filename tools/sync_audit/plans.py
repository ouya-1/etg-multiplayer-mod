"""Generate scoped mechanism ownership briefs and parameterized validation plans."""
import argparse
import json
from pathlib import Path

from audit import canonical, write_json
from coverage import LIFECYCLE
from graph import connect, rows


FAULTS = {
    "reorder": ("deliver n+1 before n", "state never regresses; completed newer sample remains"),
    "loss": ("drop middle chunk/event then restore connection", "bounded repair or explicit terminal/expiry, no fabricated completion"),
    "duplicate_conflict": ("same namespace/sequence, different payload", "reject conflict; no second damage, payment or result"),
    "wrap": ("sequence near uint max and first nonzero next value", "serial arithmetic rejects old incarnation, preserves newer sample"),
    "expiry": ("delay past channel deadline or owner lifetime", "no resurrection; expiry accounted separately from packet loss"),
    "budget": ("saturate two channels while limiting receive/apply work", "bounded memory and queue age, independent progress/explicit drops"),
    "pool_reuse": ("return object and rent same instance for new owner", "old lease cannot alter new object's sprite/material/particle/geometry"),
    "owner_removed": ("remove owner between capture, enqueue and apply", "idempotent cleanup; no dangling renderer or effect authority"),
    "floor_change": ("retain old packets across floor namespace switch", "old floor rejected; legitimate new floor initial state accepted"),
    "recovery": ("disconnect while state partially installed, reconnect twice", "one valid baseline namespace, idempotent install and explicit unresolved domains"),
    "clock_skew": ("batch source samples in one frame, vary network and queue delay independently", "source spacing distinguished from arrival/apply clocks; no negative age or invented freshness"),
}


def build(out):
    reviews = {r["id"]: r for r in rows(out / "reviewed-coverage.jsonl")}
    inventory = list(rows(out / "base-inventory.jsonl"))
    groups = [
        ("authority-events", 1, "review:mimic-frame-event", ("animation_event", "fsm_action"),
         "Reuse explicit native capture and cosmetic replay boundaries; classify callback side effects before permitting an event.",
         "Only allowlisted non-gameplay events with actual subscribed callback and active-clip evidence.",
         ["BulletScript callbacks", "FSM payment/reward actions", "local audio independent of network state"],
         "No blanket Animator/FSM re-enable; additive event payload only if existing channel cannot represent it.",
         "CPU callback instrumentation bounded per observed event; avoid frame-by-frame reflection. Bandwidth depends on event rate."),
        ("recovery-namespace", 1, "review:recovery-namespace", ("source_method",),
         "Review the existing recovery gate and provider transition invariants, without reopening stopped isolated research.",
         "Unchanged valid wire/branch/floor should not imply a new baseline; rebind/change must invalidate old installation.",
         ["Intentional new branch/floor", "disposed state", "provider registration is separately idempotent"],
         "Likely gate-local/no wire change if invariant fix confirmed; any baseline identity semantics change requires compatibility review.",
         "Small CPU/state-machine cost; greatest risk is unintended gameplay availability during incomplete recovery."),
        ("clock-and-budget", 1, "review:enemy-clock", ("source_method",),
         "Extend existing arrival/pose instrumentation to enemy history and shared queue budgets before changing interpolation.",
         "One frozen transport/route/version; distinguish sample/send/arrival/dequeue/apply/display.",
         ["Player envelope already uses mapped renderTime", "same-frame minimum interval compensation", "local fallback without queue context"],
         "Probe-only first; adding source ticks to enemy payload would require negotiated protocol/version migration.",
         "Bounded ring counters, no per-packet string logging; assess allocation bytes, queue age, CPU and additional tick bytes."),
        ("lease-aware-visual", 2, "review:wall-death-geometry", ("vfx_pool", "resource_object"),
         "Reuse existing capture generation, lease, typed material catalog and explicit disposal facilities.",
         "Actual spawned/attached/detached instance, stable content mapping and transform-dependent geometry order are known.",
         ["Arbitrary VFXPool modes", "used null material slot", "external particle displacement", "trail history", "Beholster vs mimic mesh paths"],
         "Keep special samplers/catalog validators until equivalent resource variants and terminal behavior proven; protocol changes per state shape.",
         "Particle arrays/mesh uploads may be large; cache validated resources and preallocate within proven caps, never sync whole hierarchy."),
        ("goop-authority", 1, "review:goop-op", ("resource_object",),
         "Review existing goop journal/replay/definition table plus global effect authority together.",
         "Definition identity and shape/transform/expiry known; presentation installation must not grant client damage/state authority.",
         ["Harmless definitions", "direct status effects not damage", "runtime definitions", "name collision requires fingerprint identity"],
         "Keep op IDs/replay semantics; authority guards may be local, definition key changes need version compatibility.",
         "Cell/particle work and replay backlog bounded; do not duplicate native area effects or serialize all cells blindly."),
        ("transaction-result", 1, "review:npc-gun-payment", ("fsm_action", "database_entry"),
         "Extend host reservation/immutable result and nominated native debit only after exact once-only side-effect proof.",
         "Service identity, participant/binding, equipment ticket, payment and result IDs agree.",
         ["All other NPC services not covered by gun muncher/witch", "world drops vs personal inventory", "FSM side effects before authorized scope"],
         "No new client transaction authority; reuse ledger domains and add scoped service adapters after review.",
         "Persistence/retry latency and ledger bounds matter more than frame rate; byte caps and queue pacing must survive duplicate requests."),
        ("floor-readiness", 2, "review:floor-descriptor", ("database_entry", "resource_object"),
         "Reuse host destination descriptors and native-ready/scene/layout gates for special routes.",
         "Native destination and prerequisites frozen; scene/index/epoch/floor/layout agree.",
         ["Past endings", "hidden prerequisites", "unique objects", "late join during loading"],
         "Prefer descriptor validation and existing generation guards; new route metadata needs explicit versioning.",
         "No speculative duplicate loading; measure load wall time separately from update queue cost."),
        ("owned-presentation", 2, "review:player-pose", ("database_entry", "resource_object"),
         "Reuse pose envelope/weapon footer and presentation policy for known body variants.",
         "Local input ownership and remote identity binding remain distinct from gameplay authority.",
         ["Passive/active item side effects", "synergy stat changes", "companions", "weapon projectile authority"],
         "Existing fields where adequate; new effect fields require compatibility and independent lifecycle gates.",
         "Avoid extra transforms/resources per peer; measure pose bandwidth separately from combat effects."),
    ]
    mechanisms, cases = [], []
    for name, priority, review_id, kinds, boundary, applies, exceptions, protocol, cost in groups:
        review = reviews[review_id]
        category = review["categories"][0]
        # Candidate populations are a triage scope, never a guaranteed reuse count.
        subjects = sorted({review["subject"]})
        candidates = [r["id"] for r in inventory if r["kind"] in kinds and (
            name in ("authority-events",) or r["id"] in subjects)]
        paths = sorted({e["path"] for e in review["evidence"].values() if "path" in e})
        mechanisms.append({"id": name, "priority": priority, "category": category,
            "rankingBasis": {"impact": "cross-cutting authority" if priority == 1 else "scoped presentation/route",
                             "evidence": "reviewed_source_boundary", "risk": review["risk"], "implementationCost": cost},
            "review": review_id, "minimumImplementationBoundary": boundary, "applicability": applies,
            "reviewedVariants": subjects, "candidatePopulation": candidates,
            "candidatePopulationMeaning": "Discovery/triage only; do not multiply into implementation coverage.",
            "exceptions": exceptions, "authorityRisk": review["sideEffects"], "expectedFiles": paths,
            "exactEntryEvidence": review["evidence"], "protocolCompatibility": protocol,
            "bandwidthCpuMemoryRisk": cost, "validation": review["minimumValidation"],
            "rollbackCondition": "Any duplicate authority effect, older namespace acceptance, unbounded queue/resource growth or unmatched route regression.",
            "allocation": {"ownership": name, "dependsOn": ["frozen-inputs", "explicit-development-authorization"],
                           "blockedFromExecution": ["stopped isolated research unless user explicitly reauthorizes", "game/deploy in this audit"]}})
        for phase in LIFECYCLE:
            cases.append({"id": name + ":lifecycle:" + phase, "mechanism": name, "review": review_id,
                "category": category, "lifecycle": phase, "resourceVariants": subjects,
                "setup": review["minimumValidation"]["probe"],
                "oracle": "Only authorized namespace/owner/lease advances state; exact once-only effects; terminal is idempotent and releases owned resources.",
                "metrics": ["authority_side_effect_count", "namespace", "lease", "retained_objects", "unresolved_references"],
                "layer": "planned_offline_then_authorized_native", "executed": False})
        for fault, (injection, oracle) in FAULTS.items():
            cases.append({"id": name + ":fault:" + fault, "mechanism": name, "review": review_id,
                "category": category, "fault": fault, "resourceVariants": subjects,
                "injection": injection, "oracle": oracle,
                "metrics": ["capture_to_apply_age", "queue_age", "dropped_expired_conflicting", "duplicate_side_effects", "peak_retained_bytes"],
                "layer": "planned_offline_then_authorized_native", "executed": False})
    write_json(out / "mechanisms.json", {"groups": mechanisms, "priorityBasis": "impact + evidence + authority risk + cost, not raw object count",
        "specialCases": "No deletion/merging authorized by this audit; each exception requires parity evidence."})
    write_json(out / "test-plan.json", {"cases": cases, "count": len(cases),
        "freeze": ["all source hashes", "built and installed DLL SHA/MVID", "protocol", "fixture SHA", "route/prerequisites",
                   "transport settings", "host/client roles", "content hashes"],
        "reuse": "Use existing legitimate native/offline harness only after matching input identities and renewed authorization; no product test executed here.",
        "performanceLayers": ["static risk", "allocation measurement", "offline benchmark", "matched dual-endpoint native causality"],
        "prohibitedShortcuts": ["health increase", "forced progression", "weakened assertions", "random repeated play as denominator",
                              "GC same-frame correlation as cause", "previous frame deltaTime vs current Update work", "different-version before/after"],
        "runtimeAuthorization": False})
    timing(out, reviews)
    print(canonical({"mechanisms": len(mechanisms), "plannedCases": len(cases)}))


def timing(out, reviews):
    db = connect(out)
    source_nodes = {r["id"]: r for r in rows(out / "code-inventory.jsonl")
                    if r["kind"] in ("source_method", "source_namedtype")}
    candidates = []
    signatures = ("Reflection", "GetMethod", "GetField", "Invoke(", "String.Format",
                  "Debug.Log", "Material.", "Mesh.", "GetParticles", "SetParticles", "ToArray", "String.Concat")
    roots = ("Tick", "Update", "Sample", "Apply", "Draw", "Capture", "Broadcast", "Handle")
    for text, target_name in db.execute(
            "SELECT e.data,n.name FROM edges e LEFT JOIN nodes n ON n.id=e.dst WHERE e.kind IN ('call','construct')"):
        edge = json.loads(text)
        source = source_nodes.get(edge["from"])
        if not source or not any(x in source["name"] for x in roots):
            continue
        signature = target_name or edge["to"]
        hits = [s for s in signatures if s in signature]
        if hits:
            candidates.append({"relation": edge["id"], "caller": source["name"], "target": signature,
                "riskSelectors": hits, "evidence": edge["evidence"], "confidence": "declared_call_in_name_selected_hot_path_candidate",
                "notProven": ["actual_frequency", "allocation_bytes", "render_rebuild_cost", "native_stutter_cause"]})
    db.close()
    review_evidence = json.loads((out / "review-evidence.json").read_text())
    anchors = review_evidence["anchors"]
    enemy_clock = ("enemy history uses queue-corrected arrivalTime" if
                   review_evidence.get("implementationStates", {}).get("clock") == "candidate_handled" else
                   "enemy history uses Time.unscaledTime")
    enemy_display = ("enemy compensated velocity is advanced by receiver age, not synthetic future sample stamps" if
                     review_evidence.get("implementationStates", {}).get("enemyDisplay") == "candidate_handled" else
                     "enemy interpolation shares the sample-time helper; same-frame compensated future stamps require a burst probe")
    stages = [
        ("sample", "player sourceTick from Time.unscaledTime; enemy pose sample cadence independent", ["player_source_tick", "enemy_capture"]),
        ("encode_send", "source capture time not guaranteed equal send completion time", ["player_encode", "goop_encode", "pose_relay"]),
        ("arrive", "SampleArrivalTime subtracts current datagram queue delay from apply frame time", ["arrival"]),
        ("queue", "timestamped deferred receive queue and bounded dispatch; delay set before HandlePacket", ["pump"]),
        ("apply", enemy_clock + "; active player envelope uses mapped renderTime", ["enemy_history", "pose_gate", "pose_history"]),
        ("interpolate_display", enemy_display + "; player renderTime is independent; renderer rebuild is a separate cost",
         ["interpolation", "enemy_display", "enemy_display_age", "body_apply", "wall_perp"]),
    ]
    write_json(out / "timing-budget.json", {
        "stages": [{"id": name, "clockMeaning": text, "evidence": [anchors[k] for k in keys]} for name, text, keys in stages],
        "edges": [{"from": stages[i][0], "to": stages[i + 1][0], "confidence": "reviewed_pipeline_boundary_not_measured_duration"} for i in range(len(stages) - 1)],
        "review": reviews["review:enemy-clock"]["id"], "staticHotspotCandidates": sorted(candidates, key=lambda r: r["relation"]),
        "selection": "Exact resolved calls or unresolved declared targets from source methods whose names nominate repeated work. Neither exhaustive runtime hotness nor allocation measurement.",
        "nativeProbe": {"authorizationRequired": True, "versionFreeze": "test-plan.json",
            "clockFields": ["source_sample_tick", "send_monotonic_tick", "arrival_monotonic_tick", "dequeue_tick", "apply_begin_end", "display_frame_index"],
            "metrics": ["frame_time_p50_p95_p99", "visual_sample_gap", "queue_delay_p95_max", "expired_count", "budget_drop_count",
                        "allocated_bytes_per_update", "mesh_uploads", "material_instances", "rebuild_duration", "per_channel_queue_age"],
            "controls": ["one route and exact build/fixture/content", "no per-packet string log", "preallocated bounded counters",
                         "separate main-thread CPU from previous-frame deltaTime", "GC correlation is not pause attribution"]},
        "measurementsPerformed": []})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    build(parser.parse_args().out.resolve())
