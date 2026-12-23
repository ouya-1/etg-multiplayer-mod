import argparse
import json
from collections import Counter, defaultdict
from pathlib import Path
import sys

# The lab launchers also use python -I -S.
sys.path.insert(0, str(Path(__file__).resolve().parent))
from sweep_gates import read_role, strict_json

ap = argparse.ArgumentParser()
ap.add_argument("--run-dir", type=Path, required=True)
ap.add_argument("--catalog", type=Path, required=True)
args = ap.parse_args()
root = args.run_dir
rows, issues = [], []


def read(p):
    return strict_json(p.read_text(encoding="utf-8-sig"))


def require(ok, msg):
    if not ok:
        raise ValueError(msg)


def integer(n):
    return type(n) is int and n >= 0


RECIPES = {228: (228, 176, 14), 229: (229, 225, 98), 326: (326, 377, 39), 347: (347, 57, 467, 468)}
TRANSFORMS = {229: (225, 745), 326: (377, 680), 347: (57, 696), 373: (176, 739)}
PROBE_RECIPES = {145: (145, 169, 474), 230: (230, 123, 421), 290: (290, 18, 69), 437: (437, 58, 593)}
RECIPES.update(PROBE_RECIPES)
HOVERS = {230: (123, 3, "ON_DAMAGE"), 290: (18, 1, "ON_ACTIVE_ITEM"), 437: (593, 1, "ON_RELOAD")}


def parse_specs(text):
    specs = [tuple(map(int, s.split(":"))) for s in text.split(",")]
    require(specs and all(len(s) in (3, 4) for s in specs)
            and len({s[0] for s in specs}) == len(specs), "invalid specs")
    for s in specs:
        require(s == RECIPES.get(s[0], s) and (len(s) == 3 or s[0] == 347)
                and min(s) >= 0 and len(set(s[1:])) == len(s) - 1, f"invalid recipe {s}")
    return specs


def recipe_matches(payload, spec):
    idx, gun, partner, *tail = spec
    return (payload.get("synergyIndex"), payload.get("primaryGunId"), payload.get("partnerId"),
            payload.get("extraPartnerId", -1)) == (idx, gun, partner, tail[0] if tail else -1)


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


CEREBRAL = "play_wpn_cerebralbore_loop_01"
CEREBRAL_CASES = (182, 369)


def shadow_suppressed(p, index):
    # The probe also reports unrelated shadow mutes. Only a skipped loop
    # (ID zero) or the disarmed projectile (no post attempted) explains U6.
    name = p.get("eventName")
    if (not integer(p.get("synergyIndex")) or p["synergyIndex"] != index or type(p.get("emitterId")) is not int
            or not isinstance(name, str) or name.casefold() != CEREBRAL):
        return False
    if p.get("reason") == "shadow_player_mute":
        return p.get("postAttempted") is True and integer(p.get("playingId")) and p["playingId"] == 0
    return (p.get("reason") == "cerebral_bore_suppress" and p.get("postAttempted") is False
            and "playingId" in p and p["playingId"] is None)


def grade_wwise(role, posts, native, rounds, stop_all, suppressed):
    complete = [n for n, _ in rounds] == [1, 2]
    for index in CEREBRAL_CASES:
        if index not in records:
            continue
        r = records[index]
        cases = {serial: chain for serial, chain in native.items()
                 if chain and chain[0][1].get("synergyIndex") == index}
        witnessed_posts = Counter((p.get("playingId"), p.get("emitterId"))
                                  for _, p in posts if p["origin"] == index)
        seen_posts = Counter((chain[0][1].get("playingId"), chain[0][1].get("emitterId"))
                             for chain in cases.values())
        if not complete:
            r["yellow"].append(f"{role}:U6:missing_rounds")
        if not witnessed_posts and not seen_posts:
            if role == "client" and complete and suppressed.get(index) is not None:
                r["clientU6"] = "N/A_EXPECTED_SILENT"
                r["clientU6WitnessSeq"] = suppressed[index]
            else:
                r["yellow"].append(f"{role}:U6:no_post")
            continue
        if witnessed_posts != seen_posts:
            r["yellow"].append(f"{role}:U6:chain_mismatch")
        for serial, chain in cases.items():
            def identity(p):
                return tuple(p.get(k) for k in ("synergyIndex", "playingId", "emitterId", "expectedEvent", "expectedObject"))

            def match(p):
                return (integer(p.get("eventId")) and integer(p.get("akObjectId"))
                        and p["eventId"] == first["expectedEvent"] and p["akObjectId"] == first["expectedObject"])

            def gone(p):
                return (integer(p.get("eventId")) and integer(p.get("akObjectId"))
                        and p["eventId"] == 0 and p["akObjectId"] in (0, 2**64 - 1))

            seq0, first = chain[0]
            stages = [p.get("stage") for _, p in chain]
            valid_post = (stages[0] == "post" and first.get("eventName", "").casefold() == CEREBRAL
                          and all(type(x) is int and x != 0 for x in identity(first))
                          and 0 < first["playingId"] < 2**32 and 0 < first["expectedEvent"] < 2**32
                          and 0 < first["expectedObject"] < 2**64 - 1)
            # A confirmed live ID at either deadline outranks gaps elsewhere.
            if valid_post and any(p.get("round") in (1, 2) and p.get("stage") == "active"
                                  and identity(p) == identity(first) and match(p) for _, p in chain):
                r["red"].append(f"{role}:U6:confirmed live:{first['playingId']}:{first['emitterId']}")
                continue
            if (not valid_post or type(serial) is not int or serial <= 0 or stages[:2] != ["post", "baseline"]
                    or [p.get("round") for _, p in chain] != [0, 0, 1, 2]
                    or not all(integer(p.get("round")) for _, p in chain)
                    or not complete or not chain[2][0] < rounds[0][1] < chain[3][0] < rounds[1][1]
                    or any(identity(p) != identity(first) for _, p in chain)
                    or not all(p.get("eventName", "").casefold() == CEREBRAL for _, p in chain)
                    or any(seq0 < seq <= chain[-1][0] for seq in stop_all)):
                r["yellow"].append(f"{role}:U6:unknown closure:{serial}")
            elif not (match(chain[1][1]) and stages[2:] == ["gone", "gone"] and all(gone(p) for _, p in chain[2:])):
                r["yellow"].append(f"{role}:U6:inconclusive native closure:{serial}")



def object_id(value):
    # Unity instance IDs may be negative and are local to one process.
    return type(value) is int and value != 0


def wire_id(value):
    return integer(value) and 0 < value < 2**32


def subbeam_proof(host, client):
    def source(p):
        ids = tuple(p.get(k) for k in ("parentProjectileId", "subBeamId", "subBeamProjectileId"))
        require(all(map(object_id, ids)) and len(set(ids)) == 3, "INVALID_SUBBEAM_SOURCE")
        return ids

    created = {}
    for seq, p in host["subbeam"]:
        key = source(p)
        require(key not in created, "DUPLICATE_SUBBEAM")
        created[key] = seq
    require(created, "NO_NATIVE_SUBBEAM")
    meshes, visible = {}, set()
    for seq, p in host["subbeam_mesh"]:
        key = source(p)
        mid, gun = p.get("meshId"), p.get("wireGunId")
        require(key in created and created[key] < seq and p.get("messageCode") == 0x79
                and wire_id(mid) and mid not in meshes and integer(gun) and gun < 65536, "INVALID_SUBBEAM_79")
        meshes[mid] = (gun, key)
    for _, p in client["mesh_visible"]:
        mid = p.get("meshId")
        if not wire_id(mid) or mid not in meshes:
            continue  # Unrelated meshes, including the baseline, prove nothing.
        flags = p.get("flags")
        require(p.get("messageCode") == 0x79 and integer(p.get("wireGunId"))
                and p["wireGunId"] == meshes[mid][0] and mid not in visible
                and object_id(p.get("visualId")) and p.get("rendererVisible") is True
                and integer(flags) and flags <= 255 and flags & 1
                and integer(p.get("vertices")) and p["vertices"] > 0, "INVALID_VISIBLE_79")
        visible.add(mid)  # A child beam need not carry the primary-beam bit (0x10).
    require({meshes[mid][1] for mid in visible} == set(created), "UNPAIRED_SUBBEAM_79")
    return {"subBeamMeshes": sorted(visible)}


def hover_proof(role, stream, target, count, transient):
    peaks = stream["hover_peak"]
    require(len(peaks) == 1 and peaks[0][1].get("targetGunId") == target
            and integer(peaks[0][1].get("peak")) and peaks[0][1]["peak"] == count,
            f"{role}:HOVER_PEAK:{target}x{count}")
    objects = defaultdict(list)
    for seq, p in stream["hover"]:
        oid = p.get("objectId")
        require(object_id(oid) and p.get("targetGunId") == target and integer(p.get("creatorKind"))
                and p["creatorKind"] == 0 and integer(p.get("creatorIndex")) and p["creatorIndex"] < count
                and type(p.get("rendererVisible")) is bool, role + ":INVALID_HOVER_SOURCE")
        objects[oid].append((seq, p))
    require(len(objects) == count, role + ":HOVER_INSTANCE_COUNT")
    links = {}
    for oid, chain in objects.items():
        phases = [p.get("phase") for _, p in chain]
        opening = ["enabled", "wire"] if role == "host" else ["proxy"]
        require(phases == opening + ["retired"] or (not transient and phases == opening),
                role + ":HOVER_LIFECYCLE")
        seq, bound = chain[len(opening) - 1]
        key, index = bound.get("wireKey"), bound["creatorIndex"]
        require(wire_id(key) and key not in links and seq < peaks[0][0], role + ":HOVER_WIRE")
        for _, p in chain:
            retired = p["phase"] == "retired"
            require(p["creatorIndex"] == index and integer(p.get("wireKey"))
                    and p["wireKey"] == (0 if p["phase"] == "enabled" else key)
                    and p.get("objectDestroyed") is retired and not (retired and p["rendererVisible"]),
                    role + ":HOVER_IDENTITY_OR_RETIRE")
        # Proxy construction can precede its first draw. The peak is sampled
        # from simultaneously drawable objects, not the end-of-case total.
        links[key] = (index, oid, chain[0][0], chain[-1][0] if phases[-1] == "retired" else None)
    require(len({v[0] for v in links.values()}) == count, role + ":HOVER_CREATOR_REUSED")
    if transient:
        require(max(v[2] for v in links.values()) < min(v[3] for v in links.values()),
                role + ":DISJOINT_HOVER_LIFETIMES")
    return links


def reload_proof(host, client, native, proxy):
    for role, stream in (("host", host), ("client", client)):
        for _, p in stream["gun_shot"]:
            require(p.get("gunId") == 58 and p.get("shadow") is (role == "client")
                    and object_id(p.get("gunObjectId")) and object_id(p.get("projectileId")),
                    role + ":INVALID_PRIMARY_SHOT:58")
    _, obj, start, end = native
    primary = {p["projectileId"] for _, p in host["gun_shot"]}
    require(host["reload_projectile"], "NO_RELOAD_FIRE:593")
    for seq, p in host["reload_projectile"]:
        require(p.get("gunId") == 593 and p.get("reloadGunId") == 58 and p.get("duringReload") is True
                and p.get("hoverObjectId") == obj and object_id(p.get("projectileId"))
                and p["projectileId"] not in primary and host["gun_shot"][0][0] < seq
                and start < seq and (end is None or seq < end), "INVALID_RELOAD_FIRE:593")
    # The host logs a Unity projectile ID, not a wire projectile ID.
    # Join via the target proxy's wire key and the actual remote 593 route.
    _, _, start, end = proxy
    shots = set()
    for seq, p in client["shot77_visible"]:
        if p.get("gunId") != 593:
            continue
        shot = p.get("projectileWireId")
        require(p.get("messageCode") == 0x77 and wire_id(shot) and shot not in shots
                and object_id(p.get("visualId")) and start < seq and (end is None or seq < end),
                "INVALID_RELOAD_77:593")
        shots.add(shot)
    require(shots, "NO_VISIBLE_RELOAD_77:593")
    return sorted(shots)


def recipe_proof(r, h, o, streams):
    index, gun = r["index"], r["primary"]
    host, client = streams
    identity = None
    floors = []
    for role, stream in (("host", host), ("client", client)):
        require(stream["case_begin"] and stream["case_end"], role + ":MISSING_CASE_BOUNDARY")
        action = stream["syn_action"]
        if role == "client":
            require(len(action) == 1, "MISSING_SYN_ACTION")
        for tag, events in stream.items():
            for seq, p in events:
                driver = tag in ("case_begin", "case_end", "syn_action")
                ordinal = p.get("index" if driver else "caseOrdinal")
                require(p.get("caseId") == f"syn_{index}" and recipe_matches(p, RECIPES[index])
                        and integer(ordinal) and ordinal == h.get("index"), role + ":WRONG_CASE_IDENTITY")
                if driver:
                    floors.append(p["_floor"])
                    continue
                gen, epoch = p.get("generation"), p.get("epoch")
                require(integer(gen) and gen > 0 and wire_id(epoch), role + ":INVALID_FLOOR_EPOCH")
                if identity is None:
                    identity = gen, epoch
                require(identity == (gen, epoch), role + ":WRONG_FLOOR_EPOCH")
                if tag not in ("subbeam", "hover_peak"):
                    require(integer(p.get("ownerSlot")) and p["ownerSlot"] == 0, role + ":WRONG_OWNER")
                if role == "client" and not (index == 437 and tag == "hover"):
                    require(seq > action[0][0], "CLIENT_PROOF_BEFORE_ACTION")
    if identity is not None:
        require(all(integer(f) and f == identity[0] for f in floors), "MISMATCHED_PROBE_FLOOR")
    require((h["baseEffId"], h["synEffId"]) == (gun, gun) and gun in o["observedPrimaryGuns"],
            f"WRONG_PRIMARY:{gun}")
    require(h["synProjCount"], f"NO_HOST_FIRE:{gun}")
    if index == 145:
        require(h["baseProjCount"], "NO_BASELINE_FIRE:169")
        proof = subbeam_proof(host, client)
        return dict(proof, generation=identity[0], epoch=identity[1])
    target, count, trigger = HOVERS[index]
    if index == 437:
        require(host["gun_shot"] and client["gun_shot"], "NO_INDEPENDENT_PRIMARY_SHOT:58")
    native = hover_proof("host", host, target, count, index != 437)
    proxy = hover_proof("client", client, target, count, index != 437)
    require(o["clientHoverCount"] == count and {k: v[0] for k, v in native.items()}
            == {k: v[0] for k, v in proxy.items()}, "HOVER_PROXY_MISMATCH")
    # The trigger is recipe metadata, not a claim to have seen the callback.
    proof = dict(targetGunId=target, expectedTrigger=trigger, peak=count, hoverKeys=sorted(native),
                 generation=identity[0], epoch=identity[1])
    if index == 437:
        key = next(iter(native))
        proof["reloadShots77"] = reload_proof(host, client, native[key], proxy[key])
        proof["primaryShots58"] = {"host": len(host["gun_shot"]), "client": len(client["gun_shot"])}
        require(o["shot77Guns"].get("593") == len(proof["reloadShots77"]), "RELOAD_77_COUNT:593")
    return proof


def scan(role, specs):
    current, last, pos = None, -1, 0
    ends, obs, pending = {}, {}, {}
    proofs = {s[0]: defaultdict(list) for s in specs if s[0] in PROBE_RECIPES}
    native, posts, rounds, stop_all, suppressed = {}, [], [], [], {}
    done = False
    for e in events[role]:
        tag, p, seq = e["type"], e["payload"], e["seq"]
        require(e["role"] == role and integer(seq) and seq > last,
                role + ": invalid sequence")
        last = seq
        if tag == "case_begin":
            require(current is None and pos < len(specs), "unexpected begin")
            current = specs[pos][0]
            require(recipe_matches(p, specs[pos]), "wrong case/order or recipe")
            if current in proofs:
                if p.get("index") != pos:
                    records[current]["yellow"].append(role + ":WRONG_CASE_ORDINAL")
                proofs[current][tag].append((seq, dict(p, _floor=e.get("floor"))))
        elif tag == "case_end":
            require(current is not None and recipe_matches(p, specs[pos]), "unpaired end or wrong recipe")
            if current in proofs:
                proofs[current][tag].append((seq, dict(p, _floor=e.get("floor"))))
            ends[current] = p
            pos += 1
            current = None
        elif tag == "syn_action" and current in proofs:
            proofs[current][tag].append((seq, dict(p, _floor=e.get("floor"))))
        elif tag == "synergy_probe_ready":
            if not integer(p.get("contract")) or p["contract"] != 1:
                for index in proofs:
                    records[index]["yellow"].append(role + ":UNSUPPORTED_PROBE_CONTRACT")
        elif tag.startswith("synergy_probe_") and not done:
            # Destruction can be deferred past case_end. Only a retirement
            # bearing the original identity may close a previous chain.
            index = p.get("synergyIndex")
            late = tag == "synergy_probe_hover" and p.get("phase") == "retired" and index in ends
            owner = index if late else current
            if owner in proofs:
                proofs[owner][tag[len("synergy_probe_"):]].append((seq, p))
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
        elif tag == "shadow_wwise_suppressed" and role == "client" and current in CEREBRAL_CASES:
            if shadow_suppressed(p, current):
                suppressed.setdefault(current, seq)
        elif tag == "synergy_wwise" and not done:
            if p.get("stage") == "post" and current in CEREBRAL_CASES and p.get("synergyIndex") != current:
                suppressed[current] = None
                records[current]["yellow"].append(f"{role}:U6:mislabeled post@{seq}")
            native.setdefault(p.get("serial"), []).append((seq, p))
        elif tag == "synergy_wwise_round" and not done:
            valid = pos == len(specs) and p.get("complete") is True and integer(p.get("round"))
            rounds.append((p["round"] if valid else None, seq))
        elif tag in ("audio_event", "audio_stop") and not done:
            if p.get("op") == "stop_all" and "emitterId" not in p:
                stop_all.append(seq)
            target = p.get("eventName", "").casefold() == CEREBRAL
            if target and p.get("op") == "post" and current in CEREBRAL_CASES:
                posts.append((seq, dict(p, origin=current)))
            else:
                audio(pending, p, current)
    require(done and pos == len(specs), role + ": incomplete run")
    for pid, (origin, name, em) in pending.items():
        if origin in records:
            records[origin]["red"].append(f"{role}:U6:{name}:{pid}:{em}")
    grade_wwise(role, posts, native, rounds, stop_all, suppressed)
    return ends, obs, proofs


def check(r, h, o, types, streams=None):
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
    if r["index"] == 64:
        yellow.append("PASSIVE_PAIR_REQUIRES_VOLLEY_FIXTURE:287+352")
        return
    if r["index"] in TRANSFORMS:
        expected_base, expected_syn = TRANSFORMS[r["index"]]
        if (a, b) != (expected_base, expected_syn):
            red.append(f"WRONG_NATIVE_TRANSFORM:{a}/{b}!={expected_base}/{expected_syn}")
        if expected_syn not in set(primary) | proj | beam | relay:
            red.append(f"EXPECTED_CLIENT_TRANSFORM_MISSING:{expected_syn}")
    if a != b and b not in set(primary) | proj | beam:
        red.append("TRANSFORM_MISSING")
    if sec >= 0 and sec not in secondary:
        red.append("SECONDARY_MISSING")
    if "DualWield" in types and sec < 0:
        yellow.append("NO_HOST_SECONDARY")
    if "TransformGun" in types and a == b:
        yellow.append("NO_HOST_TRANSFORM")
    if r["index"] in PROBE_RECIPES:
        if r["index"] in (230, 290) and b not in proj | beam | relay:
            yellow.append(f"NO_MATCHING_FIRE:{b}")
        try:
            r["proof"] = recipe_proof(r, h, o, streams)
        except (ValueError, KeyError, TypeError) as ex:
            yellow.append(f"SYNERGY_PROOF:{ex}")
        return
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
    matching_mesh = hits("mesh79Guns") if "mesh79Guns" in o else set()
    if a == b and any(t in types for t in
                      ("ModifyProjectile", "VolleyReplacement", "FireOnReload")):
        if b in relay:
            pass
        elif b in proj and b not in beam | matching_mesh:
            yellow.append("SAME_ID_SHADOW_ONLY")
        else:
            yellow.append("SYNERGY_DELTA_UNPROVEN")
    if ("FireSubBeam" in types or "ModifyBeam" in types) and b not in beam | matching_mesh:
        yellow.append("NO_BEAM_EVIDENCE")


events, gate_errors = {}, []
for role in ("host", "client"):
    events[role], errors = read_role(root, role)
    gate_errors.extend(errors)
issues.extend(gate_errors)
try:
    m = read(root / "run.json")
    manifest = read(root / "synergy_specs.json")
    specs = parse_specs(manifest["specs"])
    cat = {e["index"]: e for e in read(args.catalog)["synergies"]}
    rows = [dict(index=i, primary=g, partner=p, extraPartner=tail[0] if tail else None, name=cat[i]["nameKey"],
                 processors=cat[i]["linkedProcessorTypes"],
                 red=[], yellow=[]) for i, g, p, *tail in specs]
    records = {r["index"]: r for r in rows}
    if (m["scenario"] != "synergy_sweep" or m["mode"] != "headless"
            or manifest["launcherExit"] != 0 or m.get("runnerError")
            or m["residualEtgCount"] != 0
            or any(m["roles"][role]["exitCode"] != 0 for role in ("host", "client"))):
        issues.append("INVALID_DUO")
    host, _, host_proofs = scan("host", specs)
    client, obs, client_proofs = scan("client", specs)
    for i, g, p, *tail in specs:
        if client[i].get("status") != "ok":
            records[i]["red"].append("CLIENT_STATUS")
        check(records[i], host[i], obs.get(i),
              " ".join(cat[i]["linkedProcessorTypes"]), (host_proofs.get(i), client_proofs.get(i)))
except (OSError, ValueError, TypeError, KeyError, IndexError, AttributeError) as ex:
    issues.append(str(ex))

for r in rows:
    if gate_errors:
        r["red"].append("DUO_VETO")
    r["status"] = "RED" if r["red"] else "YELLOW" if r["yellow"] or issues else "GREEN"
counts = Counter(r["status"] for r in rows)
code = 1 if counts["RED"] or gate_errors else 2 if issues or counts["YELLOW"] or not rows else 0
summary = dict(total=len(rows), counts=dict(counts), issues=issues, exitCode=code)
(root / "synergy_report.json").write_text(
    json.dumps(dict(summary=summary, cases=rows), ensure_ascii=False, indent=2),
    encoding="utf-8")
lines = ["# 枪械协同扫测", "", "；".join(issues), "",
         "| 索引 | 协同 | 主枪/搭档 | 结果 | 诊断 |", "|---:|---|---|---|---|"]
for r in rows:
    notes = [f"client:U6:{r['clientU6']}@{r['clientU6WitnessSeq']}"] if "clientU6" in r else []
    detail = "；".join(r["red"] + r["yellow"] + notes).replace("|", "／")
    name = r["name"].replace("|", "／")
    recipe = "/".join(str(x) for x in (r["primary"], r["partner"], r["extraPartner"]) if x is not None)
    lines.append(f"| {r['index']} | {name} | {recipe} "
                 f"| {r['status']} | {detail} |")
(root / "synergy_report.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
print(json.dumps(summary, ensure_ascii=False))
raise SystemExit(code)
