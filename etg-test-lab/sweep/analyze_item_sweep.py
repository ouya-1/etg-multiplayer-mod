import argparse
import json
import os
import sys
from pathlib import Path

# The lab launchers also use python -I -S.
sys.path.insert(0, str(Path(__file__).resolve().parent))
from sweep_gates import read_role, strict_json, grade_ghost_library, validate_duo


COMPANION_TYPES = {"CompanionItem", "PlayerOrbitalItem", "IounStoneOrbitalItem"}



def grade_clone820(logs, actor_role):
    """Kind-5 witnesses, not generic companion counters or a view surviving until quit."""
    observer = "host" if actor_role == "client" else "client"
    phases = {}
    for role in (actor_role, observer):
        active = False
        begin = end = 0
        ready = boundary = local_done = False
        phases[role] = []
        last_seq = 0
        for row in logs[role]:
            payload = row.get("payload") or {}
            kind = row.get("type")
            seq = row.get("seq")
            if payload.get("caseId") != "active_820":
                if active and (kind in ("probe_overflow", "probe_drop", "unity_error", "bepinex_error")
                    or (kind == "probe_hook_warn" and str(payload.get("hook", "")).startswith("clone820"))):
                    return "YELLOW", f"{role}: incomplete #820 witness stream"
                continue
            if row.get("role") != role or type(seq) is not int or seq <= last_seq:
                return "YELLOW", f"{role}: invalid #820 evidence sequence"
            last_seq = seq
            if kind == "case_begin":
                begin += 1
                active = True
            elif kind == "case_end":
                end += 1
                active = False
            elif not active:
                return "YELLOW", f"{role}: out-of-window #820 evidence"
            elif kind == "clone820_probe":
                ready = payload.get("ready") is True and payload.get("actorRole") == actor_role
            elif kind == "clone820_local_end":
                local_done = payload.get("live") is False
            elif kind == "clone820_boundary":
                if payload.get("unretired") is True:
                    return "YELLOW", f"{role}: #820 visual still live or pending Destroy at boundary; retirement not observed"
                boundary = (payload.get("unretired") is False and payload.get("settled") is True
                            and payload.get("pendingDestroy") == 0 and payload.get("quietMs", -1) >= 2000)
            elif kind == "clone820":
                phases[role].append((seq, payload))
        if begin != 1 or end != 1 or not ready:
            return "YELLOW", f"{role}: missing #820 hook or case window"
        if not boundary or (role == actor_role and not local_done):
            return "YELLOW", f"{role}: #820 lifetime/quiet interval not proven"

    def identity(payload):
        fields = tuple(payload.get(k) for k in ("slot", "floor", "binding", "key"))
        if (payload.get("kind") != 5 or not all(type(n) is int for n in fields)
                or not (fields[0] == 0 if actor_role == "host" else 0 < fields[0] <= 3)
                or min(fields[1:]) <= 0 or max(fields[1:]) > 2**32 - 1):
            return None
        return fields

    def wire(payload):
        key, seq = identity(payload), payload.get("wireSeq")
        return (key, seq) if key is not None and type(seq) is int and 0 < seq <= 2**32 - 1 else None

    sent = {wire(row) for _, row in phases[actor_role] if row.get("phase") == "send"}
    received = {}
    created = {}
    destroyed = {}
    for seq, row in phases[observer]:
        phase = row.get("phase")
        key = wire(row)
        if key is None:
            return "YELLOW", f"observer: unidentified #820 {phase}"
        if phase == "recv":
            received.setdefault(key, seq)
            continue
        iid = row.get("objectId")
        if phase not in ("created", "destroyed") or type(iid) is not int or iid == 0:
            return "YELLOW", f"observer: missing #820 object identity for {phase}"
        obj = key[0], iid
        cohort = created if phase == "created" else destroyed
        if obj in cohort:
            return "RED", f"observer: duplicate #820 {phase} for the same native object"
        cohort[obj] = seq, key, row.get("reason")

    if not sent or not received or not created:
        return "YELLOW", f"missing #820 kind-5 witness (sent={len(sent)}, recv={len(received)}, created={len(created)})"
    if created.keys() != destroyed.keys():
        return "YELLOW", "observer: #820 visual instances lack matching native retirement"
    accepted = {"owner said gone", "empty owner state", "presentation suspended", "owner stopped reporting"}
    for obj, (created_seq, key, _) in created.items():
        end_seq, _, reason = destroyed[obj]
        if key not in sent or key not in received or received[key] >= created_seq:
            return "YELLOW", "observer: #820 visual creation lacks a prior paired kind-5 datagram"
        if end_seq <= created_seq:
            return "RED", "observer: #820 native lifecycle reversed"
        if reason not in accepted:
            return "YELLOW", "observer: #820 destroyed outside ordinary lifecycle"
    return "GREEN", f"clone820_kind5(sent={len(sent)},recv={len(received)},paired_lifecycle={len(created)})"


def cheese(h, c):
    for p in (h,c):
        if not all(type(p.get(k)) is int for k in ("wire","floor","slot","txn")):
            return "YELLOW","missing cheese identity"
        if not 0 <= p["wire"] <= 65535 or p["floor"] <= 0 or p["txn"] <= 0:
            return "RED","invalid cheese identity"
    if any(h[k]!=c[k] for k in ("wire","floor","slot","txn")):
        return "RED","cheese identity mismatch"
    if h.get("variant") not in ("normal","cheese","frozen","stun") or h.get("eligible") is not True or (h if h["slot"]==0 else c).get("contact") is not True:
        return "YELLOW","missing eligible contact"
    state={"normal":"normal","cheese":"IsCheezen","frozen":"IsFrozen","stun":"IsStunned"}[h["variant"]]
    if h.get(state) is not True:
        return "YELLOW","missing actual "+state
    for p,k,v in ((h,"erases",1),(h,"rewards",1),(c,"retired",True),(c,"colliding",False),(c,"beforeCleanup",True)):
        if k not in p: return "YELLOW","missing "+k
        if type(p[k])!=type(v) or p[k]!=v: return "RED","cheese mismatch "+k
    return "GREEN","contact authority reward retirement"


def quantity(pid,a,obs):
    ns=[a.get("hostProj"),obs.get("shot77"),obs.get("shadowProj")]
    if any(type(n)!=int or n<0 for n in ns) or not ns[0]:
        return "YELLOW","missing projectile counts"
    n,x,y=ns
    if n < {287:2,241:3}[pid] or x+y!=n: return "RED","volley quantity mismatch"
    return "GREEN","volley quantity preserved"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--run-dir", required=True)
    ap.add_argument("--catalog", required=True)
    ap.add_argument("--specs", required=True)
    ap.add_argument("--suite", default="Pilot")
    ap.add_argument("--actor-role", default="host", choices=["host", "client"])
    ap.add_argument("--shard-index", type=int, default=0)
    ap.add_argument("--shard-count", type=int, default=1)
    ap.add_argument("--launcher-exit", type=int)
    ap.add_argument("--seed", type=int)
    args = ap.parse_args()

    manifest_path = os.path.join(args.run_dir, "run.json")
    manifest = strict_json(Path(manifest_path).read_text(encoding="utf-8-sig")) if os.path.exists(manifest_path) else {}
    cat = json.load(open(args.catalog, "r", encoding="utf-8"))
    item_meta = {}
    for x in cat.get("active_items", []):
        item_meta[("active", int(x["pickupObjectId"]))] = x
    for x in cat.get("passive_items", []):
        item_meta[("passive", int(x["pickupObjectId"]))] = x

    host_events, host_errors = read_role(args.run_dir, "host")
    client_events, client_errors = read_role(args.run_dir, "client")
    gate_errors = host_errors + client_errors
    checks = validate_duo(manifest, {"host": host_events, "client": client_events},
                          args.launcher_exit, "item_sweep", require_launcher=False)
    gate_errors.extend(x["detail"] for x in checks if x["status"] == "RED")
    gate_missing = [x["detail"] for x in checks if x["status"] == "YELLOW"]
    if args.seed is not None and manifest.get("seed") != args.seed:
        gate_missing.append("seed mismatch")

    host_end = {}
    client_end = {}
    host_sync = {}
    client_sync = {}

    for ev in host_events:
        t = ev.get("type")
        p = ev.get("payload") or {}
        if t == "case_end" and p.get("caseId"):
            host_end[p["caseId"]] = p
        elif t == "item_sync_end" and p.get("caseId"):
            host_sync[p["caseId"]] = p

    for ev in client_events:
        t = ev.get("type")
        p = ev.get("payload") or {}
        if t == "case_end" and p.get("caseId"):
            client_end[p["caseId"]] = p
        elif t == "item_sync_end" and p.get("caseId"):
            client_sync[p["caseId"]] = p

    actor_end_map = client_end if args.actor_role == "client" else host_end

    roles = manifest.get("roles") or {}
    host_exit = (roles.get("host") or {}).get("exitCode")
    client_exit = (roles.get("client") or {}).get("exitCode")
    residual = manifest.get("residualEtgCount")
    run_healthy = (host_exit == 0 and client_exit == 0 and residual == 0
                   and not manifest.get("runnerError") and not gate_errors and not gate_missing)

    specs = [s.strip() for s in args.specs.split(",") if s.strip()]
    results = []
    counts = {"GREEN": 0, "YELLOW": 0, "RED": 0}

    for spec in specs:
        kind, id_str = spec.split(":")
        pid = int(id_str)
        case_id = f"{kind}_{pid}"
        meta = item_meta.get((kind, pid), {})
        name = meta.get("displayName") or meta.get("name") or case_id
        itype = meta.get("type") or "unknown"
        a = actor_end_map.get(case_id)
        hs = host_sync.get(case_id) or {}
        cs = client_sync.get(case_id) or {}
        obs_sync = hs if args.actor_role == "client" else cs

        verdict = "YELLOW"
        reason = ""
        if not a or (not hs and not cs):
            verdict = "YELLOW" if not run_healthy else "RED"
            reason = f"missing_events(actor={bool(a)},hostSync={bool(hs)},clientSync={bool(cs)})"
        else:
            acquired = bool(a.get("acquired"))
            cleaned = bool(a.get("cleaned"))
            used = bool(a.get("used"))
            host_eff = bool(a.get("hostEffect"))
            can_use = bool(a.get("canUse"))

            use_sent = int(cs.get("activeItemUseSent", 0))
            use_acc = int(hs.get("activeItemUseAccepted", 0))
            use_exec = int(hs.get("activeItemUseExecuted", 0))
            act_delta = sum(int(hs.get(k, 0)) + int(cs.get(k, 0)) for k in (
                "activeItemShieldAccepted", "activeItemHealAccepted", "activeItemHealApplied",
                "activeItemGoopCircleAccepted", "activeItemGoopLineAccepted",
                "activeItemStrikeAccepted", "activeItemRadialControlAccepted",
                "activeItemPresentationPlayed"
            ))
            comp_spawn = int(obs_sync.get("companionSpawned", 0))
            comp_destroy = int(obs_sync.get("companionDestroyed", 0))
            comp_hover = int(obs_sync.get("companionHoverProxyCreated", 0))
            comp_unres = int(hs.get("companionPrefabUnresolved", 0)) + int(cs.get("companionPrefabUnresolved", 0))
            comp_rej = int(hs.get("companionStateRejected", 0)) + int(cs.get("companionStateRejected", 0))
            act_fail = int(hs.get("activeItemPresentationFailed", 0)) + int(cs.get("activeItemPresentationFailed", 0))
            act_rej = int(hs.get("activeItemUseRejected", 0)) + int(cs.get("activeItemUseRejected", 0))
            proj_obs = sum(int(obs_sync.get(k, 0)) for k in ("shot77", "mesh79", "shadowProj", "shadowBeam"))
            env_sent = int(cs.get("environmentRequestCounter", 0))
            env_ack = int(hs.get("envAckApplied", 0))
            blank_ack = int(hs.get("blankAckAccepted", 0))
            goop_req = int(hs.get("goopRequestsReceived", 0))
            bh_uplink = int(hs.get("blackHoleUplink", 0))
            host_shots = int(hs.get("hostShotsReceived", 0))

            if kind == "passive" and pid == 607:
                verdict, reason = grade_ghost_library({"host": host_events, "client": client_events},
                                                      args.actor_role, a.get("actorSlot"))
                if not cleaned or act_fail or act_rej or comp_unres or comp_rej:
                    verdict, reason = "RED", "MASK_CLEANUP_OR_SYNC_FAILED"
            elif not acquired or not cleaned:
                verdict = "RED"
                reason = f"actor_failed(acquired={acquired},cleaned={cleaned},detail={a.get('detail','')})"
            elif act_fail > 0 or act_rej > 0 or comp_unres > 0 or comp_rej > 0:
                verdict = "RED"
                reason = f"mod_reject_or_fail(actFail={act_fail},actRej={act_rej},compUnres={comp_unres},compRej={comp_rej})"
            elif kind == "active" and pid == 820:
                if not used or not can_use or not run_healthy:
                    verdict, reason = "YELLOW", "missing healthy #820 activation evidence"
                else:
                    verdict, reason = grade_clone820({"host": host_events, "client": client_events}, args.actor_role)
            elif kind == "active" and pid == 662:
                verdict, reason = cheese(hs,cs) if used and can_use else ("YELLOW","not activated")
            elif kind == "passive" and pid in (287,241):
                verdict, reason = quantity(pid,a,obs_sync)
            elif itype in COMPANION_TYPES:
                if comp_spawn == comp_destroy and comp_spawn > 0:
                    verdict = "GREEN"
                    reason = f"companion_synced(spawn={comp_spawn},destroy={comp_destroy})"
                elif comp_spawn > 0:
                    verdict = "YELLOW"
                    reason = f"companion_spawned_no_destroy_delta(spawn={comp_spawn},destroy={comp_destroy})"
                else:
                    verdict = "RED"
                    reason = f"companion_not_spawned_on_observer(hostCompDelta={a.get('hostCompDelta',0)})"
            elif kind == "active":
                if not can_use:
                    verdict = "YELLOW"
                    reason = f"can_use_false({a.get('detail','')})"
                elif args.actor_role == "client":
                    if use_sent > 0 and use_acc > 0 and use_exec > 0:
                        verdict = "GREEN"
                        reason = f"client_active_synced(sent={use_sent},acc={use_acc},exec={use_exec},eff={act_delta},comp={comp_spawn})"
                    elif act_delta > 0 or comp_spawn > 0 or comp_hover > 0:
                        verdict = "GREEN"
                        reason = f"client_active_effect_synced(eff={act_delta},comp={comp_spawn},hover={comp_hover})"
                    elif env_sent > 0 and env_ack > 0:
                        verdict = "GREEN"
                        reason = f"client_env_trap_synced(envSent={env_sent},envAck={env_ack})"
                    elif blank_ack > 0:
                        verdict = "GREEN"
                        reason = f"client_blank_synced(blankAck={blank_ack})"
                    elif goop_req > 0:
                        verdict = "GREEN"
                        reason = f"client_goop_synced(goopReq={goop_req})"
                    elif bh_uplink > 0:
                        verdict = "GREEN"
                        reason = f"client_blackhole_synced(bhUplink={bh_uplink})"
                    elif host_shots > 0:
                        verdict = "GREEN"
                        reason = f"client_shot_synced(hostShots={host_shots})"
                    elif used and host_eff:
                        verdict = "YELLOW"
                        reason = f"client_local_only(sent={use_sent},acc={use_acc},exec={use_exec})"
                    else:
                        verdict = "YELLOW"
                        reason = f"client_active_no_effect(used={used},hostEff={host_eff})"
                else:
                    if used and host_eff and (act_delta > 0 or comp_spawn > 0 or comp_hover > 0 or proj_obs > 0):
                        verdict = "GREEN"
                        reason = f"active_synced(actDelta={act_delta},comp={comp_spawn},proj={proj_obs})"
                    elif used and host_eff:
                        verdict = "YELLOW"
                        reason = "host_used_no_client_effect_delta(local_or_unobserved)"
                    else:
                        verdict = "YELLOW"
                        reason = f"active_no_observable_effect(used={used},hostEff={host_eff})"
            else:
                if proj_obs > 0 or comp_spawn > 0 or comp_hover > 0:
                    verdict = "GREEN"
                    reason = f"passive_synced(proj={proj_obs},comp={comp_spawn},hover={comp_hover})"
                else:
                    verdict = "YELLOW"
                    reason = "passive_no_client_proj_or_companion_obs"

        if verdict == "GREEN":
            for rows in (host_events,client_events):
                tags=[e["type"] for e in rows if e["payload"].get("caseId")==case_id
                      and e["type"] in ("case_begin","case_end","item_sync_end")]
                if tags!=["case_begin","item_sync_end","case_end"]:
                    verdict,reason="YELLOW","missing or duplicate item evidence window"
            if comp_spawn != comp_destroy:
                verdict,reason="RED","companion quantity mismatch"
            if kind=="active" and not used:
                verdict,reason="YELLOW","activation missing"
        if gate_errors:
            verdict, reason = "RED", f"duo veto: {gate_errors[0]}; case: {reason}"
        elif not run_healthy and verdict == "GREEN":
            verdict, reason = "YELLOW", "incomplete duo; " + reason
        counts[verdict] += 1
        results.append({
            "caseId": case_id,
            "kind": kind,
            "pickupObjectId": pid,
            "name": name,
            "type": itype,
            "verdict": verdict,
            "reason": reason,
            "actorRole": args.actor_role,
            "actor": a,
            "hostSync": hs,
            "clientSync": cs,
        })

    summary = {
        "suite": args.suite,
        "shardIndex": args.shard_index,
        "shardCount": args.shard_count,
        "runDir": args.run_dir,
        "runHealthy": run_healthy,
        "hostExit": host_exit,
        "clientExit": client_exit,
        "residualEtgCount": residual,
        "hostErrorCount": len(host_errors),
        "clientErrorCount": len(client_errors),
        "gateErrors": gate_errors,
        "gateMissing": gate_missing,
        "launcherExit": args.launcher_exit,
        "counts": counts,
        "cases": results,
    }
    json_out = os.path.join(args.run_dir, "item_sweep_summary.json")
    with open(json_out, "w", encoding="utf-8") as f:
        json.dump(summary, f, ensure_ascii=False, indent=2)

    md_lines = [
        f"# Item Sweep 报告 ({args.suite} shard {args.shard_index}/{args.shard_count})",
        "",
        f"- 运行状态：`hostExit={host_exit}`, `clientExit={client_exit}`, `residualEtgCount={residual}`, `runHealthy={run_healthy}`",
        f"- 结果统计：**GREEN={counts['GREEN']}**, **YELLOW={counts['YELLOW']}**, **RED={counts['RED']}** (总计 {len(results)})",
        "",
        "| Case | 名称 | 类型 | 判定 | 说明 |",
        "|---|---|---|---|---|",
    ]
    for r in results:
        md_lines.append(f"| `{r['caseId']}` | {r['name']} | `{r['type']}` | **{r['verdict']}** | {r['reason']} |")
    md_out = os.path.join(args.run_dir, "item_sweep_report.md")
    with open(md_out, "w", encoding="utf-8") as f:
        f.write("\n".join(md_lines) + "\n")

    print(f"ITEM_SWEEP_SUMMARY suite={args.suite} shard={args.shard_index}/{args.shard_count} "
          f"GREEN={counts['GREEN']} YELLOW={counts['YELLOW']} RED={counts['RED']} "
          f"hostExit={host_exit} clientExit={client_exit} residual={residual}")
    if not run_healthy or counts["RED"] > 0:
        sys.exit(1)
    if counts["YELLOW"] > 0:
        sys.exit(2)
    sys.exit(0)


if __name__ == "__main__":
    main()
