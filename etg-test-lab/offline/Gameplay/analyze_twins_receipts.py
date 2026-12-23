#!/usr/bin/env python3
"""#79 扳机双子 Trigger Twins 表现收据的机器复算器。

只信任收据里的**原始数值**（aggregates / bossSegments / killFrame / survivor* ），
按票面口径重算每一条判据；receipt 自报的 verdict 只做一致性核对，不作通过依据。
判据与原生侧共用一套定义（etg-test-lab/offline/World/RealPlayBossPresentationTwinsChecks.cs 的 TwinsRules）。

用法：
  python etg-test-lab/offline/Gameplay/analyze_twins_receipts.py --root <run>/twins          # 复算一次窗口
  python etg-test-lab/offline/Gameplay/analyze_twins_receipts.py --root <dir> --write        # 另写 twins-analysis.tsv
  python etg-test-lab/offline/Gameplay/analyze_twins_receipts.py --selftest                  # 用 golden 正负控自检
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path

TESTS_DIR = Path(__file__).resolve().parent
FIXTURES = TESTS_DIR / "fixtures" / "boss-presentation" / "twins"
NAME_RE = re.compile(r"^twins-(?P<case>[a-z0-9\-]+)-(?P<repeat>\d+)-(?P<role>[AB])\.json$")
TOLERANCE_COLOR = 0.05
RETIREMENT_MAX_FRAMES = 180

CASES = {
    "twins-pair": {"dead": None, "survivor": None},
    "twins-smiley-enraged": {"dead": "shades", "survivor": "smiley"},
    "twins-shades-enraged": {"dead": "smiley", "survivor": "shades"},
}

REQUIRED_TOP = [
    "schema", "issue", "instanceId", "case", "repeat", "role", "peer", "deadTwin", "survivorTwin",
    "killFrame", "survivorKeptFrames", "survivorHealthBefore", "survivorMaxHealth", "survivorEnrageAnim",
    "survivorEnrageRootClip", "productVisualReceived", "productVisualBodySpawned",
    "productVisualOverheadSpawned", "productVisualDropped",
    "survivorHealFraction", "survivorPostSpeed", "survivorBehaviorBefore", "survivorBehaviorAfter",
    "bossBars", "bossSegments", "bossFraction", "introRunning", "playerDown", "guids",
    "introTriggered", "introCompleted", "clientNativeIntroFrames",
    "audioObservedDelta", "audioPlaybackFailuresDelta", "audioEvents",
    "aggregates", "checks", "uncovered", "verdict",
]

REQUIRED_AGG = [
    "twin", "guid", "frames", "existsFrames", "deadFrames", "enragedFrames", "clipEnrageFrames",
    "gunHiddenFrames", "gunShownFrames", "handHiddenFrames", "goneFrame", "firstSeenFrame", "clip",
    "overrideSources", "healthFirst", "healthLast", "maxHealth", "speedFirst", "speedLast",
    "colorR", "colorG", "colorB", "colorA",
    "introFrames", "introGunHiddenFrames", "introGunShownFrames",
    "dummyShownFrames", "dummyClearedFrames", "bodyVisibleFrames",
    "tintChanges", "enrageTintFrames",
    "enrageVfxAuthored", "enrageVfxSpawned", "enrageVfxLiveFrames",
    "overheadVfxAuthored", "overheadVfxSpawned", "overheadVfxLiveFrames",
]


class Invalid(Exception):
    pass


def check(name: str, expected: str, observed: str, equal: bool, reason: str) -> dict:
    return {"name": name, "expected": expected, "observed": observed, "equal": bool(equal), "reason": reason}


def num(value) -> str:
    if isinstance(value, bool):
        return "1" if value else "0"
    if isinstance(value, float):
        text = ("%.3f" % value).rstrip("0").rstrip(".")
        return text if text else "0"
    return str(value)


# The pair control has no survivor, so its survivor-only fields are legitimately JSON null.
# Treating null as "field absent" made every pair receipt INVALID (t36), which is a shape
# artifact of the control case rather than missing evidence.
NULLABLE_TOP = {
    "survivorTwin", "survivorEnrageAnim", "survivorEnrageRootClip", "survivorHealthBefore",
    "survivorMaxHealth", "survivorHealFraction", "survivorPostSpeed",
    "survivorBehaviorBefore", "survivorBehaviorAfter",
}


def require(rec: dict, keys, where: str) -> None:
    missing = [key for key in keys
               if key not in rec or (rec[key] is None and key not in NULLABLE_TOP)]
    if missing:
        raise Invalid("missing-field:" + where + ":" + ",".join(missing))


def aggregate(rec: dict, twin: str) -> dict:
    for item in rec["aggregates"]:
        if item.get("twin") == twin:
            require(item, REQUIRED_AGG, "aggregate:" + twin)
            return item
    raise Invalid("missing-aggregate:" + twin)


def near(left, right, tolerance: float = TOLERANCE_COLOR) -> bool:
    try:
        return abs(float(left) - float(right)) <= tolerance
    except (TypeError, ValueError):
        return False


def judge(case: str, authority: dict, client: dict):
    """返回 (verdict, checks, invalid_reason)。"""
    spec = CASES.get(case)
    if spec is None:
        raise Invalid("unknown-case:" + case)
    require(authority, REQUIRED_TOP, "A")
    require(client, REQUIRED_TOP, "B")
    if authority.get("peer") != "authority" or client.get("peer") != "client":
        raise Invalid("peer-role-mismatch")
    if authority.get("deadTwin") != (spec["dead"] or "none") or client.get("deadTwin") != (spec["dead"] or "none"):
        raise Invalid("dead-twin-mismatch")
    if authority.get("guids") != client.get("guids"):
        raise Invalid("peer-guid-mismatch")
    guids = str(authority.get("guids", "")).split(",")
    if len(guids) != 2 or guids[0] == guids[1]:
        raise Invalid("guids-not-distinct")

    smiley_a = aggregate(authority, "smiley")
    shades_a = aggregate(authority, "shades")
    smiley_b = aggregate(client, "smiley")
    shades_b = aggregate(client, "shades")
    checks = []

    # ---- 双体 ----
    bodies = (
        smiley_a["existsFrames"] > 0 and shades_a["existsFrames"] > 0
        and smiley_b["existsFrames"] > 0 and shades_b["existsFrames"] > 0
    )
    checks.append(check(
        "pair.bodies",
        "authority=2 client=2 distinctGuids=2 mirrored=1",
        "authority=%d client=%d distinctGuids=%d mirrored=1" % (
            (1 if smiley_a["existsFrames"] > 0 else 0) + (1 if shades_a["existsFrames"] > 0 else 0),
            (1 if smiley_b["existsFrames"] > 0 else 0) + (1 if shades_b["existsFrames"] > 0 else 0),
            2),
        bodies, "two independent mirrored bodies" if bodies else "the pair is not two mirrored independent bodies"))

    if spec["dead"] is None:
        bars_ok = authority["bossBars"] == 2 and client["bossBars"] == 2 \
            and authority["bossSegments"] == 2 and client["bossSegments"] == 2
        checks.append(check(
            "pair.bars", "bossBars=2 bossSegments=2 (both peers)",
            "A=%s/%s B=%s/%s" % (num(authority["bossBars"]), num(authority["bossSegments"]),
                                 num(client["bossBars"]), num(client["bossSegments"])),
            bars_ok, "both twins own one native bar segment each" if bars_ok
            else "the twins do not own two native bar segments"))
    else:
        bars_ok = authority["bossSegments"] == 2 and client["bossSegments"] == 2 \
            and authority["bossBars"] >= 1 and client["bossBars"] >= 1
        checks.append(check(
            "pair.barsAfterFirstDeath", "bossSegments=2 bossBars>=1 (both peers)",
            "A=%s/%s B=%s/%s" % (num(authority["bossBars"]), num(authority["bossSegments"]),
                                 num(client["bossBars"]), num(client["bossSegments"])),
            bars_ok, "the native combined bar keeps two segments and drops only the dead registration"
            if bars_ok else "the first death changed the native two-segment bar layout"))

    # ---- 原生入场：权威跑 GenericIntroDoer.TriggerSequence，客机不重跑原生入场 ----
    intro_native_ok = bool(authority["introTriggered"]) and bool(authority["introCompleted"])         and bool(client["introCompleted"]) and int(client["clientNativeIntroFrames"]) == 0
    checks.append(check(
        "intro.nativeAndMirrored", "triggered=1 completed=1 clientNativeIntro=0",
        "A_triggered=%s A_completed=%s B_completed=%s B_nativeFrames=%s" % (
            num(authority["introTriggered"]), num(authority["introCompleted"]),
            num(client["introCompleted"]), num(client["clientNativeIntroFrames"])),
        intro_native_ok, "the authority completed the original intro and the client never ran its native controller"
        if intro_native_ok else "the original intro did not complete on both peers or the client ran a native intro"))

    # ---- 入场双体 / shadowDummy / 藏枪窗口 ----
    for label, rec in (("authority", authority), ("client", client)):
        sa = aggregate(rec, "smiley")
        sh = aggregate(rec, "shades")
        if label == "authority":
            visuals_ok = sa["introFrames"] > 0 and sh["introFrames"] > 0
            detail = "both authority bodies played the intro clip"
        else:
            visuals_ok = sa["introFrames"] > 0 and sh["introFrames"] > 0
            detail = "both client replicas played the streamed intro clip"
        dummy_ok = (sa["dummyShownFrames"] + sh["dummyShownFrames"]) > 0             and (sa["dummyClearedFrames"] + sh["dummyClearedFrames"]) > 0
        weapon_ok = (sa["introGunHiddenFrames"] + sh["introGunHiddenFrames"]) > 0             and (sa["introGunShownFrames"] + sh["introGunShownFrames"]) > 0
        ok = visuals_ok and dummy_ok and weapon_ok
        checks.append(check(
            "intro.bodyDummyAndWeapons." + label,
            "introBodies=2 dummy>0 cleared>0 gunHidden>0 restored>0",
            "smileyIntro=%s shadesIntro=%s dummyShown=%s cleared=%s gunHidden=%s restored=%s" % (
                num(sa["introFrames"]), num(sh["introFrames"]),
                num(sa["dummyShownFrames"] + sh["dummyShownFrames"]),
                num(sa["dummyClearedFrames"] + sh["dummyClearedFrames"]),
                num(sa["introGunHiddenFrames"] + sh["introGunHiddenFrames"]),
                num(sa["introGunShownFrames"] + sh["introGunShownFrames"])),
            ok, detail if ok else "the intro body/dummy/weapon sequence was not fully observed on the " + label))

    # ---- 单存活者 + 狂暴 ----
    if spec["dead"] is not None:
        survivor = spec["survivor"]
        dead = spec["dead"]
        survivor_a = aggregate(authority, survivor)
        survivor_b = aggregate(client, survivor)
        dead_a = aggregate(authority, dead)
        dead_b = aggregate(client, dead)
        kill_frame = authority["killFrame"]

        segments_ok = authority["bossSegments"] == 2 and client["bossSegments"] == 2
        checks.append(check(
            "singleSurvivor.barSegments", "bossSegments=2 (both peers)",
            "A=%s B=%s" % (num(authority["bossSegments"]), num(client["bossSegments"])),
            segments_ok, "the survivor keeps the native two-segment denominator" if segments_ok
            else "the first death cleared or rescaled the survivor bar"))

        alive_ok = survivor_a["existsFrames"] > 0 and survivor_a["deadFrames"] == 0 \
            and survivor_b["existsFrames"] > 0 and survivor_b["deadFrames"] == 0
        checks.append(check(
            "singleSurvivor.alive", "survivor existsFrames>0 deadFrames=0 (both peers)",
            "A=%s/%s B=%s/%s" % (num(survivor_a["existsFrames"]), num(survivor_a["deadFrames"]),
                                 num(survivor_b["existsFrames"]), num(survivor_b["deadFrames"])),
            alive_ok, "exactly one twin is left alive on both peers" if alive_ok
            else "the survivor is missing or dead on at least one peer"))

        enrage_anim = authority["survivorEnrageAnim"] or ""
        # A finite enrage normally ends before the observation window closes.
        clip_ok = bool(enrage_anim) and survivor_a["clipEnrageFrames"] > 0
        checks.append(check(
            "enrage.clip", "authority played " + enrage_anim,
            "clip=%s frames=%s" % (survivor_a["clip"], num(survivor_a["clipEnrageFrames"])),
            clip_ok, "the authority played the native enrage animation" if clip_ok
            else "the authority never played BroController.enrageAnim inside the window"))

        heal_fraction = float(authority["survivorHealFraction"])
        max_health = float(authority["survivorMaxHealth"])
        before = float(authority["survivorHealthBefore"])
        after = float(survivor_a["healthLast"])
        threshold = heal_fraction * max_health
        if before >= threshold - 0.01:
            heal_ok = after >= before - 0.01
            heal_reason = "survivor was above the native heal threshold; no heal required"
        else:
            heal_ok = after >= threshold - 0.01
            heal_reason = "native enrage heal restored the survivor to enrageHealToPercent"
        checks.append(check(
            "enrage.heal", "after>=" + num(threshold),
            "before=%s after=%s max=%s healTo=%s" % (num(before), num(after), num(max_health), num(heal_fraction)),
            heal_ok, heal_reason if heal_ok else "native enrage heal did not restore the survivor"))

        gun_ok = survivor_a["gunHiddenFrames"] > 0 and survivor_a["gunShownFrames"] > 0
        checks.append(check(
            "enrage.gunHand", "hiddenFrames>0 restoredFrames>0",
            "hidden=%s shown=%s" % (num(survivor_a["gunHiddenFrames"]), num(survivor_a["gunShownFrames"])),
            gun_ok, "the native gun/hand window opened and closed" if gun_ok
            else "the native gun/hand window was not observed both ways"))

        post_speed = float(authority["survivorPostSpeed"])
        if post_speed < 0:
            speed_ok, speed_reason = True, "the prefab does not publish postEnrageMoveSpeed; recorded only"
        else:
            speed_ok = near(survivor_a["speedLast"], post_speed, 0.01)
            speed_reason = "the native post-enrage movement speed took effect"
        checks.append(check(
            "enrage.moveSpeed", "after=" + num(post_speed),
            "before=%s after=%s" % (num(survivor_a["speedFirst"]), num(survivor_a["speedLast"])),
            speed_ok, speed_reason if speed_ok else "postEnrageMoveSpeed was not applied"))

        behavior_ok = authority["survivorBehaviorBefore"] != authority["survivorBehaviorAfter"]
        checks.append(check(
            "enrage.behavior", "probability table changed",
            "before=[%s] after=[%s]" % (authority["survivorBehaviorBefore"], authority["survivorBehaviorAfter"]),
            behavior_ok, "the native attack-probability rewrite really happened" if behavior_ok
            else "the authority attack-probability table did not change"))

        frames_to_retire = dead_a["goneFrame"] - kill_frame if dead_a["goneFrame"] >= 0 and kill_frame >= 0 else RETIREMENT_MAX_FRAMES + 1
        retirement_ok = dead_a["goneFrame"] >= 0 and dead_b["goneFrame"] >= 0 \
            and survivor_a["existsFrames"] > 0 and survivor_b["existsFrames"] > 0 \
            and frames_to_retire <= RETIREMENT_MAX_FRAMES
        checks.append(check(
            "retirement.deadBrother", "gone=1/1 survivorKept=1 frames<=" + num(RETIREMENT_MAX_FRAMES),
            "A_gone=%s B_gone=%s frames=%s" % (num(dead_a["goneFrame"]), num(dead_b["goneFrame"]), num(frames_to_retire)),
            retirement_ok, "the dead brother retired on both peers and only that one" if retirement_ok
            else "the dead brother's retirement is not isolated to that body"))

        tint_ok = near(authority["aggregates"][0 if survivor == "smiley" else 1]["colorR"], survivor_b["colorR"]) \
            and near(aggregate(authority, survivor)["colorG"], survivor_b["colorG"]) \
            and near(aggregate(authority, survivor)["colorB"], survivor_b["colorB"]) \
            and near(aggregate(authority, survivor)["colorA"], survivor_b["colorA"]) \
            and float(aggregate(authority, survivor)["colorA"]) > 0.0
        authority_survivor = aggregate(authority, survivor)
        tint_transition_ok = survivor_a["tintChanges"] > 0 and survivor_a["enrageTintFrames"] > 0             and float(survivor_a["colorA"]) > 0.0
        checks.append(check(
            "enrage.tintTransition", "tintChanges>0 enrageTintFrames>0 alpha>0",
            "changes=%s enrageTintFrames=%s alpha=%s" % (
                num(survivor_a["tintChanges"]), num(survivor_a["enrageTintFrames"]),
                num(survivor_a["colorA"])),
            tint_transition_ok, "the authored BroEnrage color transition was sampled"
            if tint_transition_ok else "no authored BroEnrage color transition was sampled"))

        vfx_ok = (not survivor_a["enrageVfxAuthored"]
                  or (survivor_a["enrageVfxSpawned"] > 0 and survivor_a["enrageVfxLiveFrames"] > 0))             and (not survivor_a["overheadVfxAuthored"]
                 or (survivor_a["overheadVfxSpawned"] > 0 and survivor_a["overheadVfxLiveFrames"] > 0))             and (survivor_a["enrageVfxAuthored"] or survivor_a["overheadVfxAuthored"])
        checks.append(check(
            "enrage.vfx", "every authored enrage/overhead VFX spawned and observable",
            "bodyAuthored=%s spawned=%s live=%s overheadAuthored=%s spawned=%s live=%s" % (
                num(survivor_a["enrageVfxAuthored"]), num(survivor_a["enrageVfxSpawned"]),
                num(survivor_a["enrageVfxLiveFrames"]), num(survivor_a["overheadVfxAuthored"]),
                num(survivor_a["overheadVfxSpawned"]), num(survivor_a["overheadVfxLiveFrames"])),
            vfx_ok, "the real authored VFX instances were produced and observed"
            if vfx_ok else "an authored enrage VFX was not produced or observable"))

        # The client cannot read native authored prefabs (frozen BroController); the authority's
        # vfx-plan already told it which ones exist. Requiring client-authored flags made B fail
        # while the product actually spawned both (t26 B receipt productVisualBodySpawned=1).
        body_authored = survivor_a["enrageVfxAuthored"]
        overhead_authored = survivor_a["overheadVfxAuthored"]
        client_vfx_ok = (not body_authored or survivor_b["enrageVfxLiveFrames"] > 0)             and (not overhead_authored or survivor_b["overheadVfxLiveFrames"] > 0)             and (body_authored or overhead_authored)
        checks.append(check(
            "clientEnrage.vfx", "client carries every authored enrage VFX instance",
            "bodyLive=%s overheadLive=%s bodyAuthored=%s overheadAuthored=%s" % (
                num(survivor_b["enrageVfxLiveFrames"]), num(survivor_b["overheadVfxLiveFrames"]),
                num(survivor_b["enrageVfxAuthored"]), num(survivor_b["overheadVfxAuthored"])),
            client_vfx_ok, "the client contains the real enrage VFX objects"
            if client_vfx_ok else "the client lacks an authored enrage VFX object"))

        checks.append(check(
            "clientEnrage.tint", "client within %s/channel of the authority" % num(TOLERANCE_COLOR),
            "A=(%s,%s,%s,%s) B=(%s,%s,%s,%s)" % (
                num(authority_survivor["colorR"]), num(authority_survivor["colorG"]),
                num(authority_survivor["colorB"]), num(authority_survivor["colorA"]),
                num(survivor_b["colorR"]), num(survivor_b["colorG"]),
                num(survivor_b["colorB"]), num(survivor_b["colorA"])),
            tint_ok, "the client replica carries the authority enrage tint" if tint_ok
            else "the client replica does not carry the authority enrage tint (0x8B bit4 path)"))

        client_clip_ok = bool(enrage_anim) and survivor_b["clipEnrageFrames"] > 0
        checks.append(check(
            "clientEnrage.clip", "client clip=" + enrage_anim,
            "clip=%s frames=%s" % (survivor_b["clip"], num(survivor_b["clipEnrageFrames"])),
            client_clip_ok, "the client replica played the streamed enrage animation" if client_clip_ok
            else "the client replica never reached the enrage animation"))

    intro_ok = authority["introRunning"] is False and client["introRunning"] is False
    checks.append(check(
        "noIntroReplay", "introRunning=0 (both peers)",
        "A=%s B=%s" % (num(authority["introRunning"]), num(client["introRunning"])),
        intro_ok, "no entrance period was re-entered after the first death" if intro_ok
        else "an entrance/intro phase restarted after the first death"))

    declared = authority.get("verdict")
    recomputed = "PASS" if all(item["equal"] for item in checks) else "FAIL"
    checks.append(check(
        "declared.verdict", recomputed, str(declared),
        str(declared) == recomputed, "the receipt's own verdict matches the recomputation"
        if str(declared) == recomputed else "the receipt claims a verdict the raw numbers do not support"))
    verdict = "PASS" if all(item["equal"] for item in checks) else "FAIL"
    return verdict, checks, None


def load_window(root: Path) -> dict:
    window = {}
    for path in sorted(root.glob("twins-*.json")):
        match = NAME_RE.match(path.name)
        if match is None:
            continue
        key = (match.group("case"), int(match.group("repeat")))
        window.setdefault(key, {})[match.group("role")] = (path, json.loads(path.read_text(encoding="utf-8")))
    return window


def analyze(root: Path, write: bool = False) -> int:
    window = load_window(root)
    if not window:
        print("NO-RECEIPTS root=" + str(root), file=sys.stderr)
        return 2
    failures = 0
    rows = ["case\trepeat\tverdict\tfailing\tinvalid"]
    for (case, repeat) in sorted(window):
        peers = window[(case, repeat)]
        try:
            if "A" not in peers or "B" not in peers:
                raise Invalid("missing-peer:" + ",".join(sorted(peers)))
            verdict, checks, invalid = judge(case, peers["A"][1], peers["B"][1])
        except Invalid as error:
            verdict, checks, invalid = "INVALID", [], str(error)
        failing = [item["name"] for item in checks if not item["equal"]]
        if verdict != "PASS":
            failures += 1
        rows.append("%s\t%d\t%s\t%s\t%s" % (case, repeat, verdict, ",".join(failing) or "-", invalid or "-"))
        print("CASE %s#%d verdict=%s failing=%s invalid=%s" % (case, repeat, verdict, ",".join(failing) or "-", invalid or "-"))
        for item in checks:
            print("  %-28s equal=%-5s expected=%s observed=%s" % (item["name"], str(item["equal"]), item["expected"], item["observed"]))
    if write:
        target = root / "twins-analysis.tsv"
        target.write_text("\n".join(rows) + "\n", encoding="utf-8")
        print("WROTE " + str(target))
    print("WINDOW cases=%d failures=%d" % (len(window), failures))
    return 0 if failures == 0 else 1


def selftest() -> int:
    golden = FIXTURES / "golden"
    if not golden.is_dir():
        print("NO-GOLDEN " + str(golden), file=sys.stderr)
        return 2
    failures = 0
    for directory in sorted(path for path in golden.iterdir() if path.is_dir()):
        expect = json.loads((directory / "expect.json").read_text(encoding="utf-8"))
        window = load_window(directory)
        (case, repeat) = sorted(window)[0]
        peers = window[(case, repeat)]
        try:
            if "A" not in peers or "B" not in peers:
                raise Invalid("missing-peer")
            verdict, checks, invalid = judge(case, peers["A"][1], peers["B"][1])
        except Invalid as error:
            verdict, checks, invalid = "INVALID", [], str(error)
        failing = [item["name"] for item in checks if not item["equal"]]
        ok = verdict == expect["verdict"] and sorted(failing) == sorted(expect.get("failing", []))
        if not ok:
            failures += 1
        print("SELFTEST %-18s expect=%s/%s got=%s/%s %s" % (
            directory.name, expect["verdict"], ",".join(expect.get("failing", [])) or "-",
            verdict, ",".join(failing) or "-", "PASS" if ok else "MISMATCH"))
    print("SELFTEST golden=%d failures=%d" % (len([p for p in golden.iterdir() if p.is_dir()]), failures))
    return 0 if failures == 0 else 1


def main(argv) -> int:
    parser = argparse.ArgumentParser(description="Recompute the #79 twins presentation receipts.")
    parser.add_argument("--root", help="a window directory that holds twins-<case>-<n>-<role>.json")
    parser.add_argument("--write", action="store_true", help="also write twins-analysis.tsv next to the receipts")
    parser.add_argument("--selftest", action="store_true", help="run the golden positive/negative controls")
    args = parser.parse_args(argv)
    if args.selftest:
        return selftest()
    if not args.root:
        parser.print_help()
        return 2
    return analyze(Path(args.root).resolve(), args.write)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
