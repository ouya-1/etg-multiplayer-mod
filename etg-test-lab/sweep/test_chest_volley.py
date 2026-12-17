"""In-memory positive, negative and incomplete evidence. No launch or archive writes."""
import math
from pathlib import Path
import sys
import unittest

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.path.insert(0, str(HERE.parent / "compare"))
import analyze_chest_key_sweep as chest
import volley_gate as volley
import test_compare_self as compare


def manifest(scenario):
    return dict(scenario=scenario, runnerError=None, residualEtgCount=0,
                roles={role: {"exitCode": 0} for role in volley.ROLES})


def emit(rows, role, tag, payload, frame=1):
    rows.append(dict(seq=len(rows) + 1, type=tag, payload=payload, role=role,
                     frame=frame, floor=1, room="test", tMonoMs=frame * 16))


def number(rows):
    for seq, r in enumerate(rows, 1):
        r["seq"] = seq


def find(rows, tag, **values):
    return [r for r in rows if r["type"] == tag and
            all(r["payload"].get(k) == v for k, v in values.items())]


def chest_logs(wood=False, reconnect=False):
    logs = {}
    for role in volley.ROLES:
        host = role == "host"
        rows = logs[role] = []
        common = dict(caseId=chest.WOOD_CASE if wood else "chest_key_case", floor=1, envId=85)
        run = "18395530-63dd-45f8-a3df-765ec3469cb1"
        source = -80 if host else -69
        restore = reconnect and not host
        receipt = dict(epoch=17, objectId=source, runId=run)

        def add(tag, **payload):
            emit(rows, role, tag, dict(common, **payload))

        def image(phase, ms):
            initial = phase == "fixture"
            graphic = dict(receipt, phase=phase, missing=False, majorId=96, hasMajor=True,
                majorRevision=None, revision=None if initial else 6, status=None if initial else 3,
                isOpen=not initial, pickedUp=not initial, isBroken=False, majorDestroyed=False,
                fuse=False, mimic=False, locked=initial, lockVisible=initial, registered=initial,
                sameRoom=True, collision=True, visible=True, collection="Chest", collectionId=12,
                spriteId=33 if initial else 41, clip="closed" if initial else "open",
                playing=False, animatorFrame=0 if initial else 8, expectedClip="open", expectedFrame=8,
                displayedFrame=-1 if initial else 8, expectedSpriteId=41, expectedCollection="Chest",
                expectedCollectionId=12, reconnects=int(restore and not initial), frame=ms // 10,
                gameMs=ms, wallMs=ms)
            if phase == "reconnect":
                graphic.update(restoreOpen=True, applied=True)
            add("chest_visual", **graphic)

        emit(rows, role, "chest_visual_ready", dict(ok=True, reconnectHook=True))
        emit(rows, role, "chest_key_sweep_probe_ready", dict(ok=True))
        add("case_begin")
        add("chest_fixture", clientSlot=1, binding=99, runId=run, cellX=5, cellY=6, quality="D" if wood else "C",
            ordinary=not wood, locked=True, visibleLock=True, infiniteKeys=False, isOpen=False,
            pickedUp=False, registered=True, balance=1, keyVersion=3, mimic=wood,
            mimicGuid=chest.WOOD_GUID if wood else None, sourceObjectId=source)
        if not wood:
            image("fixture", 0)
        direction = "send" if host else "recv"
        add("chest_packet", code=125, direction="recv" if host else "send", kind=5, status=4,
            slot=1, binding=99, txn=53, paidKey=True)
        if host:
            if not wood:
                add("chest_effect", effect="native_open", txn=53)
            add("chest_effect", effect="key_commit", txn=53, balanceBefore=1, balanceAfter=0,
                versionBefore=3, versionAfter=4)
        else:
            for attempt in (1, 2):
                add("chest_interact", attempt=attempt, txn=53, near=True, native=True, alreadyPending=attempt == 2)
        add("chest_packet", code=125, status=12 if wood else 3, kind=5, revision=6, direction=direction)
        add("chest_packet", code=133, status=1, txn=53, resolvedId=85, direction=direction)
        add("chest_packet", code=161, phase=8, runId=run, keyVersion=4, balance=0, direction=direction)
        terminal = dict(runId=run, revision=6, txn=53, balance=0, keyVersion=4,
                        pendingEscrow=0, registered=False, lootRolls=int(host))
        if wood:
            identity = dict(revision=6, txn=53, runId=run, epoch=17, objectId=84 if host else 91,
                            guid=chest.WOOD_GUID, wireId=0)
            add("chest_mimic_terminal", **dict(terminal, **identity), status=12, linked=True, roomActors=1,
                sourceObjectId=source, sourceDestroyed=True, cellsReleased=True, nativeSpawns=int(host))
            add("chest_mimic_retired", **identity, objectDestroyed=True, unregistered=True, wireRetired=True)
            for ms in range(1000, 4500, 100):
                add("chest_source_retired", **receipt, sourceDestroyed=True, registered=False, lootRolls=int(host),
                    gameMs=ms, wallMs=ms, frame=ms // 10)
        else:
            if restore:
                image("reconnect", 800)
            for ms in range(1000, 4500, 100):
                image("sample", ms)
            add("chest_terminal", **terminal, isOpen=True, pickedUp=True)
            image("final", 5500)
        add("case_end", status="ok")
        emit(rows, role, "driver_milestone", dict(stage="scenario_done", detail=chest.SCENARIO))
    return logs


class ChestContract(unittest.TestCase):
    def check(self, logs, expected="GREEN", **kwargs):
        for rows in logs.values():
            number(rows)
        result = chest.analyze(manifest(chest.SCENARIO), logs, **kwargs)
        self.assertEqual(result["status"], expected, result)

    def test_regular_open(self):
        self.check(chest_logs())

    def test_exact_native_rolls(self):
        for role, rolls in (("host", 0), ("host", 2), ("client", 1)):
            logs = chest_logs()
            find(logs[role], "chest_terminal")[0]["payload"]["lootRolls"] = rolls
            self.check(logs, "RED")

    def test_logically_open_closed_sprite(self):
        for target in ("sample", "final"):
            logs = chest_logs()
            p = find(logs["client"], "chest_visual", phase=target)[-1]["payload"]
            p.update(spriteId=33, expectedSpriteId=33)
            self.check(logs, "RED")

    def test_intermediate_corruption_despite_good_final(self):
        for mutation in (dict(spriteId=81), dict(collectionId=-100), dict(playing=True, clip="idle"),
                         dict(displayedFrame=0), dict(majorDestroyed=True), dict(fuse=True), dict(mimic=True),
                         dict(locked=True), dict(registered=True), dict(visible=False), dict(collision=False),
                         dict(objectId=17), dict(isOpen=False)):
            with self.subTest(mutation=mutation):
                logs = chest_logs()
                find(logs["host"], "chest_visual", phase="sample")[24]["payload"].update(mutation)
                self.check(logs, "RED")

    def test_missing_or_short_visual_cycle(self):
        for key in ("gameMs", "wallMs", "clip", "spriteId", "majorDestroyed", "fuse", "reconnects"):
            logs = chest_logs()
            del find(logs["client"], "chest_visual", phase="sample")[3]["payload"][key]
            self.check(logs, "YELLOW")
        for count in (0, 29):
            logs = chest_logs()
            for event in find(logs["host"], "chest_visual", phase="sample")[count:]:
                logs["host"].remove(event)
            self.check(logs, "YELLOW")

    def test_reconnect_needs_actual_callback(self):
        self.check(chest_logs(), "YELLOW", require_reconnect=True)
        self.check(chest_logs(reconnect=True), require_reconnect=True)
        for changes in (dict(applied=False), dict(restoreOpen=False), dict(spriteId=33)):
            logs = chest_logs(reconnect=True)
            find(logs["client"], "chest_visual", phase="reconnect")[0]["payload"].update(changes)
            self.check(logs, "RED", require_reconnect=True)

    def test_broken_supersedes_open_and_fuse_retires(self):
        logs = chest_logs()
        for rows in logs.values():
            find(rows, "chest_visual", phase="fixture")[0]["payload"]["fuse"] = True
            for event in find(rows, "chest_visual")[2:]:
                event["payload"].update(majorRevision=3, majorDestroyed=True, isBroken=True, collision=False,
                                        spriteId=55, expectedSpriteId=55, clip="break", expectedClip="break")
        self.check(logs)
        last = find(logs["client"], "chest_visual", phase="final")[0]["payload"]
        last.update(isBroken=False, majorDestroyed=False, collision=True, clip="open", expectedClip="open",
                    spriteId=41, expectedSpriteId=41)
        self.check(logs, "RED")

    def test_mimic_requires_packet_and_durable_source_retirement(self):
        self.check(chest_logs(True), mimic_wood=True)
        logs = chest_logs(True)
        logs["client"].remove(find(logs["client"], "chest_packet", status=12)[0])
        self.check(logs, "YELLOW", mimic_wood=True)
        logs = chest_logs(True)
        find(logs["host"], "chest_source_retired")[-1]["payload"]["registered"] = True
        self.check(logs, "RED", mimic_wood=True)


def volley_logs():
    logs = {}
    for role in volley.ROLES:
        rows = logs[role] = []
        emit(rows, role, "volley_probe_ready", dict(ok=True, setter=True, shadow=True, shot77=True))
        for op, (tag, actor, item, phase) in enumerate(volley.PLAN, 1):
            base = op * 300
            local, held = role == actor, phase == "with"
            slot = 0 if actor == "host" else 1
            angles = [0, 177] if item == 287 else [-17, 0, 15]
            if not held:
                angles = [0]
            common = dict(caseId=tag, run="a" * 32, epoch=16, clientBinding=84, roomKey="4|7", clientSlot=1,
                          operation=op, actor=actor, slot=slot, floor=1, gunId=38, passiveId=item, phase=phase)

            def add(event, frame, **data):
                emit(rows, role, event, dict(common, **data), base + frame)

            add("volley_begin", 0)
            add("volley_armed", 1, local=local, gunObject=42 if local else -42)
            if local:
                add("volley_fire", 4, aim=0, modules=len(angles), held=held)
                add("volley_trigger", 5, success=True, births=len(angles))
            items = list(enumerate(angles))
            for index, angle in (items if local else reversed(items)):
                angle = math.radians(angle)
                add("volley_shot", 249, born=base + (4 if local else 8), firstVisible=base + 10,
                    retired=base + 40, visibleSamples=20, suppressed=False, ownerSlot=slot,
                    source="native" if local else ("shot77" if held else "shadow"), sourceGun=38,
                    objectId=34 + index, rendererId=-8 - index, wireId=op * 10 + index if held else 0,
                    dx=math.cos(angle), dy=math.sin(angle), moveX=math.cos(angle), moveY=math.sin(angle),
                    x=2, y=4, substitute=False, activeAtEnd=False, visibleAtEnd=False)
            add("volley_census", 249, count=len(items), samples=200, frameEnd=base + 249)
            add("volley_end", 250, ok=True)
        emit(rows, role, "driver_milestone", dict(stage="scenario_done", detail="volley"), 4500)
    return logs


class VolleyContract(unittest.TestCase):
    def check(self, logs, expected="GREEN", run=None):
        for rows in logs.values():
            number(rows)
        result = volley.analyze(manifest("volley") if run is None else run, logs)
        self.assertEqual(result["status"], expected, [result["issues"]] +
                         [(c["caseId"], c["issues"]) for c in result["cases"] if c["status"] != "GREEN"])
        return result

    def test_both_roles_reordered_wires_and_controls(self):
        result = self.check(volley_logs())
        self.assertEqual(len(result["cases"]), 12)
        self.assertEqual(sum(len(c["pairs"]) for c in result["cases"]), 18)

    def test_trigger_counts_cannot_replace_actor_projectiles(self):
        # Archive failure: all 18 callbacks counted, but only observers emitted shots.
        logs = volley_logs()
        for role, rows in logs.items():
            for event in find(rows, "volley_shot", source="native"):
                rows.remove(event)
            for event in find(rows, "volley_census", actor=role):
                event["payload"]["count"] = 0
        cases = self.check(logs, "YELLOW")["cases"]
        self.assertEqual(sum(c["observer"] for c in cases), 18)
        for case in cases:
            self.assertEqual(case["issues"], {"YELLOW": [f"native births 0/{case['expected']}"]})

    def test_actor_duplicate_and_motion_evidence(self):
        for actor in volley.ROLES:
            tag = f"{actor}_241_with"
            logs = volley_logs()
            rows = logs[actor]
            shot = find(rows, "volley_shot", caseId=tag)[0]
            rows.insert(rows.index(shot), dict(shot))
            find(rows, "volley_census", caseId=tag)[0]["payload"]["count"] += 1
            self.check(logs, "RED")
            for mutation, status in ((dict(moveX=0, moveY=0), "YELLOW"),
                                     (dict(moveX=-1, moveY=0), "RED"),
                                     (dict(visibleSamples=0), "RED"), (dict(retired=-1), "YELLOW")):
                logs = volley_logs()
                find(logs[actor], "volley_shot", caseId=tag)[0]["payload"].update(mutation)
                self.check(logs, status)

    def test_two_or_three_to_one(self):
        for owner, peer in (("host", "client"), ("client", "host")):
            for item in (287, 241):
                for shadow in (True, False):
                    logs = volley_logs()
                    tag = f"{owner}_{item}_with"
                    rows = logs[peer]
                    shots = find(rows, "volley_shot", caseId=tag)
                    for shot in shots[1:]:
                        rows.remove(shot)
                    if shadow:
                        shots[0]["payload"].update(source="shadow", wireId=0)
                    find(rows, "volley_census", caseId=tag)[0]["payload"]["count"] = 1
                    self.check(logs, "RED")

    def test_duplicate_wrong_direction_and_survivors(self):
        for mutation in (dict(wireId=20), dict(source="shadow"), dict(dx=1, dy=0), dict(visibleSamples=0),
                         dict(activeAtEnd=True), dict(visibleAtEnd=True), dict(rendererId=-8), dict(sourceGun=42),
                         dict(ownerSlot=1), dict(suppressed=True), dict(objectId=34), dict(substitute=True),
                         dict(moveX=1, moveY=0)):
            with self.subTest(mutation=mutation):
                logs = volley_logs()
                find(logs["client"], "volley_shot", caseId="host_287_with")[0]["payload"].update(mutation)
                self.check(logs, "RED")

    def test_double_draw_vs_suppressed_shadow(self):
        for hidden, status in ((False, "RED"), (True, "GREEN")):
            logs = volley_logs()
            rows = logs["client"]
            first = find(rows, "volley_shot", caseId="host_287_with")[0]
            shadow = dict(first["payload"], objectId=50, rendererId=28, source="shadow", wireId=0)
            if hidden:
                shadow.update(visibleSamples=0, suppressed=True, rendererId=0, firstVisible=-1)
            rows.insert(rows.index(first), dict(first, payload=shadow))
            find(rows, "volley_census", caseId="host_287_with")[0]["payload"]["count"] = 3
            self.check(logs, status)

    def test_missing_fields_peer_and_trigger(self):
        for field in ("dx", "moveX", "wireId", "firstVisible", "retired", "rendererId", "visibleAtEnd"):
            logs = volley_logs()
            del find(logs["client"], "volley_shot", caseId="host_241_with")[0]["payload"][field]
            self.check(logs, "YELLOW")
        logs = volley_logs()
        del logs["host"]
        self.check(logs, "YELLOW")
        logs = volley_logs()
        logs["client"].remove(find(logs["client"], "volley_shot", caseId="host_287_with")[0])
        self.check(logs, "YELLOW")
        logs = volley_logs()
        find(logs["host"], "volley_trigger")[0]["payload"]["births"] = 0
        self.check(logs, "YELLOW")

    def test_launch_and_fixture_invalid(self):
        logs = volley_logs()
        self.check(logs, "INVALID", dict(manifest("volley"), residualEtgCount=1))
        self.check(logs, "INVALID", dict(manifest("volley"), runnerError="fixture failed"))
        find(logs["host"], "volley_trigger")[0]["payload"]["success"] = False
        self.check(logs, "INVALID")


class CompareContracts(unittest.TestCase):
    def test_kickable_controls(self):
        for n, code in ((5, 0), (1, 2)):
            self.assertEqual(compare.memory_case("kickable", {"host": compare.kickable(),
                             "client": compare.kickable(12, n=n)})[0], code)

    def test_quarantine_controls(self):
        for value, code in ((False, 0), (None, 2), (True, 1)):
            self.assertEqual(compare.memory_case("quarantine", {"host": compare.quarantine(False),
                             "client": compare.quarantine(True, teleported=value)})[0], code)

    def test_drill_controls(self):
        for skip, code in ((0, 0), (1, 2)):
            self.assertEqual(compare.memory_case("drill", {"host": compare.drill()[skip:],
                             "client": compare.drill(75, named=True)})[0], code)


if __name__ == "__main__":
    unittest.main(verbosity=2)
