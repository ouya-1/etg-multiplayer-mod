import argparse
import json
from collections import Counter
from pathlib import Path

ap = argparse.ArgumentParser()
ap.add_argument("--run-dir", type=Path, required=True)
ap.add_argument("--catalog", type=Path, required=True)
args = ap.parse_args()
root = args.run_dir
rows, issues = [], []


def read(p):
    return json.loads(p.read_text(encoding="utf-8-sig"))


def require(ok, msg):
    if not ok:
        raise ValueError(msg)


def integer(n):
    return type(n) is int and n >= 0


def audio(pending, p, origin):
    op, pid, em = p.get("op"), p.get("playingId"), p.get("emitterId")
    if op == "stop_all" and "emitterId" not in p:
        pending.clear()
    elif op == "stop_all_go" and type(em) is int and em:
        for k, v in list(pending.items()):
            if v[2] == em:
                del pending[k]
    elif op == "stop_id" and integer(pid) and pid:
        pending.pop(pid, None)
    elif op == "post":
        require(integer(pid) and pid and pid not in pending, "bad audio ID")
        pending[pid] = (origin, p["eventName"].casefold(), em)
    elif op == "stop_name" and integer(pid) and pid and em:
        name = p["eventName"].casefold()
        if name.startswith("stop_"):
            for k, v in list(pending.items()):
                if v[1:] == ("play_" + name[5:], em):
                    del pending[k]


def scan(role, specs):
    current, last, pos = None, -1, 0
    ends, obs, pending = {}, {}, {}
    done = False
    with (root / (role + ".events.ndjson")).open(encoding="utf-8-sig") as f:
        for line in f:
            e = json.loads(line)
            tag, p, seq = e["type"], e["payload"], e["seq"]
            require(e["role"] == role and integer(seq) and seq > last,
                    role + ": invalid sequence")
            last = seq
            if tag == "case_begin":
                require(current is None and pos < len(specs), "unexpected begin")
                current, g, partner = specs[pos]
                require((p["synergyIndex"], p["primaryGunId"], p["partnerId"])
                        == (current, g, partner), "wrong case/order")
            elif tag == "case_end":
                require(current is not None and p["synergyIndex"] == current,
                        "unpaired end")
                ends[current] = p
                pos += 1
                current = None
            elif tag == "client_synergy_obs":
                require(role == "client" and current is not None
                        and current not in obs and p["synergyIndex"] == current
                        and p["primaryGunId"] == specs[pos][1], "bad observation")
                obs[current] = p
            elif tag in ("runtime_exception", "log_error", "driver_error"):
                if current is not None:
                    records[current]["red"].append(f"{role}:{tag}@{seq}")
                elif tag == "driver_error":
                    issues.append(role + ":driver_error")
            elif tag == "probe_hook_warn":
                issues.append(role + ":probe:" + str(p.get("hook")))
            elif tag == "driver_milestone" and p.get("stage") == "scenario_done":
                require(current is None and pos == len(specs), "early done")
                done = True
            elif tag in ("audio_event", "audio_stop") and not done:
                audio(pending, p, current)
    require(done and pos == len(specs), role + ": incomplete run")
    for pid, (origin, name, em) in pending.items():
        if origin in records:
            records[origin]["red"].append(f"{role}:U6:{name}:{pid}:{em}")
    return ends, obs


def check(r, h, o, types):
    red, yellow = r["red"], r["yellow"]
    for key, expected in (("baselineActive", False), ("synergyActive", True),
                          ("deactivated", True), ("cleaned", True)):
        if h.get(key) is not expected:
            (yellow if key in ("baselineActive", "synergyActive") else red).append(key)
    if h.get("status") != "ok":
        red.append("HOST_STATUS")
    r["host"], r["client"] = h, o
    if not o:
        yellow.append("NO_OBSERVATION")
        return
    a, b, sec = h["baseEffId"], h["synEffId"], h["hostSecondaryId"]
    require(integer(a) and integer(b) and type(sec) is int and sec >= -1,
            "invalid effective/secondary ID")
    primary, secondary = o["observedPrimaryGuns"], o["observedSecondaryGuns"]
    require(all(type(x) is list and all(map(integer, x))
                for x in (primary, secondary)), "bad gun lists")

    def hits(key):
        d = o[key]
        require(type(d) is dict and all(k.isdecimal() and integer(v)
                for k, v in d.items()), "bad " + key)
        return {int(k) for k, v in d.items() if v}

    proj, beam, relay = map(hits, ("shadowProjGuns", "shadowBeamGuns", "shot77Guns"))
    mesh = o["mesh79Count"]
    hc, cc = h["hostHoverCount"], o["clientHoverCount"]
    require(all(map(integer, (mesh, hc, cc, h["hostBeamCount"],
                              h["baseProjCount"], h["synProjCount"]))), "bad counters")
    if a != b and b not in set(primary) | proj | beam:
        red.append("TRANSFORM_MISSING")
    if sec >= 0 and sec not in secondary:
        red.append("SECONDARY_MISSING")
    if "DualWield" in types and sec < 0:
        yellow.append("NO_HOST_SECONDARY")
    if "TransformGun" in types and a == b:
        yellow.append("NO_HOST_TRANSFORM")
    if hc > 0 and cc == 0:
        red.append(f"HOVER_MISSING:{hc}/{cc}")
    elif hc != cc:
        yellow.append(f"HOVER:{hc}/{cc}")
    if "HoveringGun" in types and not hc:
        yellow.append("NO_HOST_HOVER")
    if not (h["synProjCount"] or h["hostBeamCount"]):
        yellow.append("NO_HOST_FIRE")
    if b not in proj | beam | relay:
        yellow.append("UNATTRIBUTED_MESH" if mesh else "NO_MATCHING_FIRE")
    shot77_total = sum(o["shot77Guns"].values())
    if a == b and any(t in types for t in
                      ("ModifyProjectile", "VolleyReplacement", "FireOnReload")):
        if b in relay or shot77_total > 0:
            pass
        elif b in proj and not (beam or relay or mesh):
            yellow.append("SAME_ID_SHADOW_ONLY")
        else:
            yellow.append("SYNERGY_DELTA_UNPROVEN")
    if ("FireSubBeam" in types or "ModifyBeam" in types) and not (mesh or beam):
        yellow.append("NO_BEAM_EVIDENCE")


try:
    m = read(root / "run.json")
    manifest = read(root / "synergy_specs.json")
    specs = [tuple(map(int, s.split(":"))) for s in manifest["specs"].split(",")]
    require(specs and len({s[0] for s in specs}) == len(specs), "invalid specs")
    cat = {e["index"]: e for e in read(args.catalog)["synergies"]}
    rows = [dict(index=i, primary=g, partner=p, name=cat[i]["nameKey"],
                 processors=cat[i]["linkedProcessorTypes"],
                 red=[], yellow=[]) for i, g, p in specs]
    records = {r["index"]: r for r in rows}
    if (m["scenario"] != "synergy_sweep" or m["mode"] != "headless"
            or manifest["launcherExit"] != 0 or m.get("runnerError")
            or m["residualEtgCount"] != 0
            or any(m["roles"][role]["exitCode"] != 0 for role in ("host", "client"))):
        issues.append("INVALID_DUO")
    host, _ = scan("host", specs)
    client, obs = scan("client", specs)
    for i, g, p in specs:
        if client[i].get("status") != "ok":
            records[i]["red"].append("CLIENT_STATUS")
        check(records[i], host[i], obs.get(i),
              " ".join(cat[i]["linkedProcessorTypes"]))
except (OSError, ValueError, TypeError, KeyError, IndexError, AttributeError) as ex:
    issues.append(str(ex))

for r in rows:
    r["status"] = "RED" if r["red"] else "YELLOW" if r["yellow"] or issues else "GREEN"
counts = Counter(r["status"] for r in rows)
code = 1 if counts["RED"] else 2 if issues or counts["YELLOW"] or not rows else 0
summary = dict(total=len(rows), counts=dict(counts), issues=issues, exitCode=code)
(root / "synergy_report.json").write_text(
    json.dumps(dict(summary=summary, cases=rows), ensure_ascii=False, indent=2),
    encoding="utf-8")
lines = ["# 枪械协同扫测", "", "；".join(issues), "",
         "| 索引 | 协同 | 主枪/搭档 | 结果 | 诊断 |", "|---:|---|---|---|---|"]
for r in rows:
    detail = "；".join(r["red"] + r["yellow"]).replace("|", "／")
    name = r["name"].replace("|", "／")
    lines.append(f"| {r['index']} | {name} | {r['primary']}/{r['partner']} "
                 f"| {r['status']} | {detail} |")
(root / "synergy_report.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
print(json.dumps(summary, ensure_ascii=False))
raise SystemExit(code)
