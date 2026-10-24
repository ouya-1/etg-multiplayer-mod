#!/usr/bin/env python3
"""#101 Door Lord offline gate: serialized-resource evidence, fixture contract, self-check.

All modes are offline and read-only.  Exit 0 only when every executed check passes.
Nothing here launches the game, writes into the repository or claims native evidence.
"""
import argparse, hashlib, json, os, re, shutil, sys, tempfile

BUNDLES = {"shared": ("StreamingAssets/Assets/shared_auto_001", None),
           "resources": ("StreamingAssets/Assets/brave_resources_001", None),
           "enemies": ("StreamingAssets/Assets/enemies_base_001", None)}
ROOM_NAME = b"BossDoorMimicRoom01"
ROOM_GUID = b"a9faf9fe-bfbc-4270-9d68-c54118de0fa6"
TABLE_PREFIX = b"BossTable_XX_"
TABLE_TAIL = b"DoorMimic"
BEAM_GUID = b"9189f46c47564ed588b9108965f975c9"
BOSS_MANAGER = b"AAA_BOSS_MANAGER"
CALIBRATION = [b"BossTable_02_Bashellisk", b"BossTable_04_Statues", b"BossTable_06_Lich"]
TEST_ID, BOSS_TYPE, ISSUE = "boss-presentation-door-lord-room", "BossDoorMimic", 101
FORBIDDEN = {"pin": "PriorFloorSelectedBossRoom", "spawn": "AIActor.Spawn",
             "teleport": ".Teleport(", "floor-progression": "RunFloorProgression",
             "pass-branch": 'status = "PASS"'}
RESULTS = []


def record(cid, ok, reading):
    RESULTS.append({"check": cid, "ok": bool(ok), "reading": reading})
    print(("PASS " if ok else "FAIL ") + cid + " | " + reading)
    return ok


def game_root(start):
    cur = os.path.abspath(start)
    while True:
        if os.path.isfile(os.path.join(cur, "EtG_Data", BUNDLES["shared"][0])):
            return cur
        parent = os.path.dirname(cur)
        if parent == cur:
            return None
        cur = parent


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as fh:
        for chunk in iter(lambda: fh.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def evidence(root):
    shared = os.path.join(root, "EtG_Data", BUNDLES["shared"][0])
    if not os.path.isfile(shared):
        return record("EV1-bundle", False, "missing " + shared)
    data = open(shared, "rb").read()
    record("EV1-bundle", True, "%s bytes=%d sha256=%s" % (shared, len(data), sha256(shared)))
    i = data.find(ROOM_NAME)
    record("EV2-room-prototype", i >= 0, "BossDoorMimicRoom01 count=%d offset=%d" % (data.count(ROOM_NAME), i))
    j = data.find(ROOM_GUID)
    record("EV3-room-guid", j >= 0, "a9faf9fe-... count=%d offset=%d" % (data.count(ROOM_GUID), j))
    p, t = data.find(TABLE_PREFIX), data.find(TABLE_TAIL)
    record("EV4-wildcard-table", p >= 0 and t > p and t - p < 64,
           "BossTable_XX_ offset=%d ; DoorMimic offset=%d ; gap=%s" % (p, t, t - p if t > p else "n/a"))
    found = [c.decode() for c in CALIBRATION if data.find(c) >= 0]
    record("EV5-table-calibration", len(found) == len(CALIBRATION),
           "numeric-tileset tables found=%s absent=%s"
           % (found, [c.decode() for c in CALIBRATION if c.decode() not in found]))
    b = data.find(BEAM_GUID)
    record("EV6-beam-guid", b >= 0, "9189f46c... count=%d offset=%d" % (data.count(BEAM_GUID), b))
    res = os.path.join(root, "EtG_Data", BUNDLES["resources"][0])
    if os.path.isfile(res):
        rd = open(res, "rb").read()
        record("EV7-boss-manager", rd.count(BOSS_MANAGER) == 1,
               "AAA_BOSS_MANAGER count=%d BossTable=%d DoorMimic=%d (payload not plain text)"
               % (rd.count(BOSS_MANAGER), rd.count(b"BossTable"), rd.count(b"DoorMimic")))
    else:
        record("EV7-boss-manager", False, "missing " + res)
    en = os.path.join(root, "EtG_Data", BUNDLES["enemies"][0])
    if os.path.isfile(en):
        ed = open(en, "rb").read()
        record("EV8-enemy-prefab", ed.count(b"BossDoorMimic") > 0,
               "BossDoorMimic strings=%d (compressed bundle: any 32hex nearby is a candidate, never a binding value)"
               % ed.count(b"BossDoorMimic"))
    else:
        record("EV8-enemy-prefab", False, "missing " + en)


def text(path):
    raw = open(path, "rb").read()
    if raw.startswith(b"\xef\xbb\xbf"):
        raw = raw[3:]
    return raw.decode("utf-8", "replace").replace("\r\n", "\n")


def fixture_checks(path, repo, test_id):
    out = []
    def note(cid, ok, reading):
        out.append({"check": cid, "ok": bool(ok), "reading": reading})
    name = os.path.basename(os.path.abspath(path).rstrip("\\/"))
    if not os.path.isdir(path):
        note("FX1-directory", False, "missing " + path)
        return out
    note("FX1-directory", name == test_id, "directory=%s expected=%s" % (name, test_id))
    cfg, cfg_path = {}, os.path.join(path, "fixture.json")
    if os.path.isfile(cfg_path):
        try:
            cfg = json.loads(open(cfg_path, "rb").read().decode("utf-8-sig"))
            note("FX2-fixture-json", True, "parsed keys=" + ",".join(sorted(cfg)))
        except Exception as err:
            note("FX2-fixture-json", False, "unparsable: %s" % err)
    else:
        note("FX2-fixture-json", False, "missing fixture.json")
    guid, floor = str(cfg.get("bossGuid", "")), cfg.get("targetFloor")
    room = (cfg.get("expectedRoom") or {}).get("name")
    note("FX3-identity",
         cfg.get("testId") == test_id and cfg.get("issue") == ISSUE and cfg.get("bossType") == BOSS_TYPE
         and cfg.get("mode") == "native-elevator-direct-boss-room" and isinstance(floor, int)
         and 1 <= floor <= 8 and bool(re.match(r"^[a-f0-9]{32}$", guid)) and bool(room),
         "testId=%s issue=%s bossType=%s mode=%s floor=%s guid=%s room=%s"
         % (cfg.get("testId"), cfg.get("issue"), cfg.get("bossType"), cfg.get("mode"), floor, guid, room))
    route = cfg.get("route")
    steps_ok = (isinstance(route, dict) and route.get("schema") == 1 and route.get("id") == test_id
                and route.get("kind") == "elevator-direct" and route.get("bossDoorStep") == 1
                and route.get("gatherRequired") is True and isinstance(route.get("steps"), list)
                and len(route["steps"]) == 2)
    if steps_ok:
        a, b = route["steps"][0], route["steps"][1]
        steps_ok = (a.get("kind") == "elevator" and b.get("kind") == "boss-door"
                    and (a.get("expect") or {}).get("floor") == floor
                    and (b.get("expect") or {}).get("floor") == floor
                    and (b.get("expect") or {}).get("bossGuid") == guid
                    and a.get("allowRoomClears") is False and b.get("allowRoomClears") is False)
    note("FX4-route-steps", steps_ok,
         "route wrapper=%s" % (json.dumps(route)[:220] if route is not None else "missing"))
    note("FX4b-seed-pin-fields",
         "seed" in cfg and "pinBossRoom" in cfg and cfg.get("pinBossRoom") is False,
         "seed=%s pinBossRoom=%s (pin must be false for native compliance)"
         % (cfg.get("seed"), cfg.get("pinBossRoom")))
    want = "tests/fixtures/%s/RealPlayBossPresentation%s.cs" % (test_id, BOSS_TYPE)
    files = [str(d).replace("\\", "/") for d in (cfg.get("driverFiles") or [])]
    note("FX5-driver-files", want in files, "driverFiles=%s want=%s" % (files, want))
    tpl = os.path.join(repo, "tests", "fixtures", "boss-presentation-template", "run.ps1")
    run = os.path.join(path, "run.ps1")
    if os.path.isfile(tpl) and os.path.isfile(run):
        want_run = text(tpl).replace("boss-presentation-template", test_id)
        got_run = text(run)
        note("FX6-run-ps1-identical", want_run == got_run,
             "run.ps1 == template(testId swapped):%s bytes=%d/%d" % (want_run == got_run, len(want_run), len(got_run)))
        low = got_run.lower()
        note("FX7-run-ps1-contract", "floorcount = 2" in low and "floor-progression.json" not in low,
             "FloorCount=2:%s no-floor-progression.json:%s"
             % ("floorcount = 2" in low, "floor-progression.json" not in low))
    else:
        note("FX6-run-ps1-identical", False, "template or fixture run.ps1 missing")
        note("FX7-run-ps1-contract", False, "cannot read run.ps1")
    rj = os.path.join(path, "route.json")
    if os.path.isfile(rj):
        try:
            same = json.dumps(json.loads(open(rj, "rb").read().decode("utf-8-sig"))) == json.dumps(route)
            note("FX8-route-json", same, "route.json mirrors fixture.json route:%s" % same)
        except Exception as err:
            note("FX8-route-json", False, "unparsable: %s" % err)
    else:
        note("FX8-route-json", False, "missing route.json")
    drv = os.path.join(path, "RealPlayBossPresentation%s.cs" % BOSS_TYPE)
    if not os.path.isfile(drv):
        note("FX9-driver-registration", False, "missing " + os.path.basename(drv))
        return out
    src = text(drv)
    note("FX9-driver-registration",
         "RegisterBossPresentationFixture" in src and test_id in src and str(ISSUE) in src and BOSS_TYPE in src,
         "registration triple present")
    note("FX10-incomplete-default", "INCOMPLETE" in src and "yield break" in src,
         "INCOMPLETE+yield break:%s" % ("INCOMPLETE" in src and "yield break" in src))
    bad = [k for k, v in FORBIDDEN.items() if v in src]
    note("FX11-no-forbidden-route", not bad, "forbidden=%s" % (bad or "none"))
    reg = os.path.join(path, "issue-registration.md")
    if os.path.isfile(reg):
        body = text(reg)
        note("FX12-issue-registration", test_id in body and str(ISSUE) in body,
             "test_id+issue present:%s" % (test_id in body and str(ISSUE) in body))
    else:
        note("FX12-issue-registration", False, "missing issue-registration.md")
    return out


SKELETON = """// synthetic skeleton, gate self-check only
using System.Collections;
using Dungeonator;
public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation O = new BossPresentationFixtureObservation();
    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "%s", issue = 101, bossGuid = "%s", targetFloor = 1,
            expectedRoom = "BossDoorMimicRoom01", observationSeconds = 120f },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveX(room); }, O);
    }
    private IEnumerator ObserveX(RoomHandler room)
    {
        BossFixtureLogBoth("%s observer INCOMPLETE");
        yield break;
    }
}
"""


def synthetic(root, test_id, guid, mutate):
    fx = os.path.join(root, "tests", "fixtures", test_id)
    os.makedirs(fx)
    route = {"schema": 1, "id": test_id, "kind": "elevator-direct",
             "steps": [{"index": 0, "kind": "elevator", "expect": {"floor": 1}, "allowRoomClears": False},
                       {"index": 1, "kind": "boss-door", "expect": {"floor": 1, "bossGuid": guid},
                        "allowRoomClears": False}],
             "bossDoorStep": 1, "gatherRequired": True, "budgetSeconds": 900,
             "saveAdvance": False, "multiActor": False}
    cfg = {"schema": 1, "testId": test_id, "issue": ISSUE, "bossType": BOSS_TYPE, "bossGuid": guid,
           "seed": 0, "pinBossRoom": False,
           "targetFloor": 1, "expectedRoom": {"name": "BossDoorMimicRoom01", "guid": None},
           "observationSeconds": 120, "mode": "native-elevator-direct-boss-room",
           "fixtureHealthMaximum": 100, "damageEnabled": True, "collisionEnabled": True,
           "driverFiles": ["tests/fixtures/%s/RealPlayBossPresentation%s.cs" % (test_id, BOSS_TYPE)],
           "route": route}
    src = SKELETON % (test_id, guid, test_id)
    reg = "# %s\nissue=%d bossType=%s room=BossDoorMimicRoom01\n" % (test_id, ISSUE, BOSS_TYPE)
    if mutate == "mode":
        cfg["mode"] = "arena-direct"
    elif mutate == "floor":
        cfg["targetFloor"] = 9
    elif mutate == "guid":
        cfg["bossGuid"] = "not-a-guid"
    elif mutate == "route-allow-clears":
        route["steps"][0]["allowRoomClears"] = True
    elif mutate == "route-missing":
        cfg.pop("route")
    elif mutate == "driver-files":
        cfg["driverFiles"] = []
    elif mutate == "pin-token":
        src += "\n// PriorFloorSelectedBossRoom\n"
    elif mutate == "pass-branch":
        src += '\n// status = "PASS"\n'
    elif mutate == "no-incomplete":
        src = src.replace("INCOMPLETE", "DONE")
    elif mutate == "registration":
        reg = "# unrelated\n"
    run = text(os.path.join(root, "tests", "fixtures", "boss-presentation-template", "run.ps1"))
    run = run.replace("boss-presentation-template", test_id)
    if mutate == "run-floor-progression":
        run += "\n# FloorProgression\n"
    for rel, body in (("fixture.json", json.dumps(cfg, ensure_ascii=False, indent=2) + "\n"),
                      ("route.json", json.dumps(route, ensure_ascii=False, indent=2) + "\n"),
                      ("RealPlayBossPresentation%s.cs" % BOSS_TYPE, src),
                      ("issue-registration.md", reg),
                      ("run.ps1", run)):
        open(os.path.join(fx, rel), "w", encoding="utf-8", newline="\n").write(body)
    return fx


def selfcheck(repo):
    tmp = tempfile.mkdtemp(prefix="doorlord-gate-")
    try:
        os.makedirs(os.path.join(tmp, "tests", "fixtures"))
        shutil.copytree(os.path.join(repo, "tests", "fixtures", "boss-presentation-template"),
                        os.path.join(tmp, "tests", "fixtures", "boss-presentation-template"))
        guid = "0123456789abcdef0123456789abcdef"
        cases = [("positive-compliant", None, True), ("negative-mode", "mode", False),
                 ("negative-floor", "floor", False), ("negative-guid", "guid", False),
                 ("negative-route-allow-clears", "route-allow-clears", False),
                 ("negative-route-missing", "route-missing", False),
                 ("negative-driver-files", "driver-files", False),
                 ("negative-run-floor-progression", "run-floor-progression", False),
                 ("negative-pin-token", "pin-token", False),
                 ("negative-pass-branch", "pass-branch", False),
                 ("negative-no-incomplete", "no-incomplete", False),
                 ("negative-registration", "registration", False)]
        bad = []
        for label, mutate, expect_pass in cases:
            test_id = "boss-presentation-%s-room" % re.sub(r"[^a-z0-9]+", "-", label).strip("-")
            fx = synthetic(tmp, test_id, guid, mutate)
            verdicts = fixture_checks(fx, tmp, test_id)
            passed = all(v["ok"] for v in verdicts)
            failed = [v["check"] for v in verdicts if not v["ok"]]
            ok = (passed == expect_pass) and (expect_pass or failed)
            if not ok:
                bad.append({"case": label, "expectedPass": expect_pass, "gotPass": passed, "failed": failed})
            print("%s SELFCHECK %-32s expectPass=%-5s gotPass=%-5s failed=%s"
                  % ("PASS" if ok else "FAIL", label, expect_pass, passed, failed))
        record("SC1-selfcheck", not bad, "OBSERVATION-GATE-CHECKS checked=%d failed=%s"
               % (len(cases), json.dumps(bad)))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def main(argv):
    ap = argparse.ArgumentParser(description="Door Lord offline gate")
    ap.add_argument("--evidence", action="store_true")
    ap.add_argument("--fixture")
    ap.add_argument("--test-id", default=TEST_ID)
    ap.add_argument("--selfcheck", action="store_true")
    ap.add_argument("--repo-root")
    ap.add_argument("--game-root")
    ap.add_argument("--out")
    args = ap.parse_args(argv)
    repo = args.repo_root or os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    root = args.game_root or game_root(repo)
    if args.evidence:
        if root is None:
            record("EV0-game-root", False, "no EtG_Data above " + repo)
        else:
            record("EV0-game-root", True, root)
            evidence(root)
    if args.fixture:
        for item in fixture_checks(args.fixture, repo, args.test_id):
            record(item["check"], item["ok"], item["reading"])
    if args.selfcheck:
        selfcheck(repo)
    if not (args.evidence or args.fixture or args.selfcheck):
        ap.error("choose --evidence and/or --fixture and/or --selfcheck")
    failed = [r for r in RESULTS if not r["ok"]]
    receipt = {"testId": args.test_id if args.fixture else TEST_ID, "issue": ISSUE,
               "gameRoot": root, "checks": RESULTS, "passed": len(RESULTS) - len(failed),
               "failed": len(failed), "status": "PASS" if not failed else "FAIL",
               "boundary": "offline only; never native evidence, never product acceptance"}
    print(json.dumps(receipt, ensure_ascii=False, indent=2, sort_keys=True))
    if args.out:
        with open(args.out, "w", encoding="utf-8", newline="\n") as fh:
            json.dump(receipt, fh, ensure_ascii=False, indent=2, sort_keys=True)
            fh.write("\n")
    return 0 if not failed else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
