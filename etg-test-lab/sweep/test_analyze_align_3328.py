"""Offline analyzer contract replay: both directions, actual analyze() and camera paths.
I/O and duo infrastructure are in memory. The two P1-only gate result shapes
are fixtures for this consumer; they don't claim to test the P1 producer.
"""
import unittest
from contextlib import ExitStack
from pathlib import Path
from unittest.mock import patch

import analyze_sweep as az
import sweep_gates
from test_perf_outline import gun_rows


def stream(kind, actor):
    peer = "client" if actor == "host" else "host"
    hidden = kind in ("hidden", "white", "missing", "incomplete", "wrong_camera")
    beam = kind in ("alias", "double")
    rows = gun_rows(actor, births=7 if hidden else 0 if beam else 2,
                    hits=6 if hidden else 2, provenance=not beam)
    tag = "gun_10_" + actor

    def add(role, before, event, frame=None, **fields):
        rr = rows[role]
        at = next(i for i, r in enumerate(rr) if r["type"] == before)
        ctx = rr[at]
        rr.insert(at, dict(ctx, type=event, frame=ctx["frame"] if frame is None else frame,
                           payload=dict(caseId=tag, **fields)))

    def get(role, event):
        return [r for r in rows[role] if r["type"] == event]

    if beam:
        for event in ("gun_stop", "owner_quiet"):
            get(actor, event)[0]["payload"].update(beamBirths=1, beamCount=1)
        for anchor, event in (("gun_stop", "beam_enter"), ("owner_quiet", "beam_leave")):
            base = get(actor, anchor)[0]["payload"].copy()
            del base["caseId"]
            add(actor, anchor, event, instance=501, **base)
        # One physical beam seen on two rendering routes; raw witness count is two.
        hits = get(peer, "client_sync_witness")
        hits[0]["payload"].update(route="mesh79_primary", entityId=33, visualId=-501)
        rend = -501 if kind == "alias" else -777
        hits[1]["payload"].update(route="shadow_beam", entityId=-22, visualId=rend)
        fire = next(r for r in get(peer, "shot_census") if r["payload"]["phase"] == "fire")
        fire["payload"].update(shot77=0, mesh79=1, alive=1, drawable=1)
        add(peer, "tail_begin", "mesh_view", fire["frame"], key=33, part=0, ownerSlot=int(actor=="client"),
            primary=True, drawing=True, renderer=-501, phase="fire")
        add(peer, "tail_begin", "shot_view", fire["frame"], instance=-22, object=-88, renderer=rend,
            kind="BeamController", drawing=True, phase="fire")
    else:
        limit = 7 if hidden else 2
        for wire in range(1, limit+1):
            empty = hidden and wire == 7
            if empty:
                add(actor, "gun_stop", "shot_native", instance=107, borrowGen=1, gun=10, sprite=False, drawing=False)
            else:
                get(actor, "shot_native")[wire-1]["payload"]["drawing"] = True
            add(actor, "gun_stop", "shot_view", instance=100+wire, borrowGen=1,
                **({"renderer":None} if empty else {"renderer":-100-wire, "drawing":True}))
            add(actor, "gun_stop", "shot_capture", instance=100+wire, borrowGen=1, wire=wire,
                template=-1 if empty else 10, flags=0 if empty else 1)
            if not (kind == "incomplete" and empty):
                add(actor, "gun_stop", "shot_sent", wire=wire)
            for _ in range(2):
                drawn = not empty or kind=="white"
                add(peer, "tail_begin", "shot_visual", wire=wire, visual=-wire, template=-1 if empty else 10,
                    drawing=drawn and not (kind=="missing" and wire==1), alpha=255,
                    seenByCamera=drawn and not (kind=="wrong_camera" and wire==1), shell=empty, layer=22)
        if kind == "missing":
            rows[peer].remove(get(peer, "client_sync_witness")[0])
        if kind == "tail":
            next(r for r in get(peer, "shot_census") if r["payload"]["phase"]=="final")["payload"]["alive"] = 1
    for rr in rows.values():
        for n, r in enumerate(rr, 1):
            r["seq"] = n
    return rows


def gate_fixture(rows, gun, actor, kind):
    # Only stand in for changes in the separate P1 gate worktree. All other
    # analyzer paths consume the real local gate. Shapes mirror its JSON result.
    leg = az_gate(rows, gun, actor)
    if hasattr(sweep_gates, "wire_body_contract") and hasattr(sweep_gates, "beam_aliases"):
        return leg  # once integrated, always exercise the real producer too
    c = leg["witness"]["conservation"]
    if kind in ("alias", "hidden", "white", "missing", "incomplete", "wrong_camera"):
        leg["issues"] = []
        leg["status"] = "GREEN"
        c.update(ownerBeamAliases=0, remoteBeamAliases=0)
        if kind=="alias":
            c.update(remoteBeams=1, remoteEntities=1)
        elif kind in ("hidden","wrong_camera"):
            c["expectedVisible"] = 6
            leg["witness"]["wireBody"] = dict(status="GREEN", hiddenWires=[7], expectedVisible=6)
        else:
            level, reason = {"white":("RED","UNEXPECTED_VISIBLE_BODY"),"missing":("RED","MISSING_VISIBLE_BODY"),
                             "incomplete":("YELLOW","BODY_GEOMETRY_UNPROVEN")}[kind]
            leg["witness"]["wireBody"] = dict(status=level, reason=reason)
            leg.update(status=level, issues=[dict(status=level, detail=reason+" peer")])
    return leg


az_gate = az.grade_projectile_tail


def replay(kind, *, residual=0, audio=False, corrupt=None, gun=10, edit_stream=None):
    legs = {a: stream(kind, a) for a in az.ROLES}
    if edit_stream:
        for actor, rr in legs.items():
            edit_stream(actor, rr)
    rows = {}
    for role in az.ROLES:
        rows[role] = [dict(type="probe_awake", payload={}, seq=0)]
        for actor in az.ROLES:
            rows[role].extend(r for r in legs[actor][role] if actor=="host" or r["type"]!="client_sync_capability")
        for n, r in enumerate(rows[role], 1):
            r["seq"] = n
            if gun != 10:
                q = r["payload"]
                if "caseId" in q:
                    q["caseId"] = q["caseId"].replace("gun_10_", f"gun_{gun}_")
                for key in ("pickupObjectId","effectivePickupObjectId","gun","template"):
                    if q.get(key) == 10:
                        q[key] = gun
    def grade(rr, gun, actor):
        leg = gate_fixture(rr, gun, actor, kind)
        if corrupt:
            corrupt(leg)
        return leg
    out = {}
    root = Path("synthetic")
    cfg = dict(ids=[gun], mode="desktop", seed=1, sha256="abc", directions="both", trace=True)
    state = dict(config=cfg, attempts=[dict(dir="sample", ids=[gun], completedIds=[gun], settled=True,
                                             exitCode=0, residual=residual)])
    docs = {"catalog.json":{"guns":[dict(pickupObjectId=gun,isAudioLoop=audio)]},
            "run.json":dict(cfg, scenario="gun_sweep", modSha256="abc"),
            "checkpoint.json":dict(directions="both",leg="client",completedIds=[gun],lastStage="done")}
    with ExitStack() as stack:
        for name, func in dict(locate=lambda a,b:root, read=lambda p:docs[p.name],
                               write=lambda p,v:out.update({p.name:v}), validate_duo=lambda *a:[],
                               read_role=lambda d,r:(rows[r],[]), grade_projectile_tail=grade).items():
            stack.enter_context(patch.object(az,name,func))
        _, summary = az.analyze(root,state)
    case = out["sweep_report.json"]["cases"][0]
    return summary["verdict"], {p["code"] for p in case["issues"]}


class Alignment(unittest.TestCase):
    def test_derived_paths_use_gate_graph_not_capture(self):
        from test_3328_derived_births import seed, of
        for damage in ("none", "orphan", "room", "generation", "missing"):
            rows = seed()
            row = of(rows, "host", "shot_derived")[0]
            if damage == "orphan":
                row["payload"]["parentInstance"] = -999
            if damage == "room":
                row["room"] = "elsewhere"
            if damage == "generation":
                del row["payload"]["parentBorrowGen"]
            if damage == "missing":
                rows["host"].remove(row)
            for r in of(rows, "client", "shot_visual"):
                r["payload"].update(layer=1, alpha=1, seenByCamera=True)
            paths = az.shot_path(rows, "gun_10_host", "host")
            self.assertEqual(next(p for p in paths if p["wire"] == 5)["native"], damage == "none")

    def test_discrete(self):
        self.assertEqual(replay("ordinary"), ("GREEN",set()))

    def test_dedup(self):
        self.assertEqual(replay("alias"), ("GREEN",set()))

    def test_exact_hidden_camera(self):
        self.assertEqual(replay("hidden"), ("GREEN",set()))
        verdict, codes = replay("wrong_camera")
        self.assertEqual(verdict,"RED")
        self.assertIn("SHOT_NOT_SEEN_BY_CAMERA",codes)

    def test_double(self):
        verdict,codes = replay("double")
        self.assertEqual(verdict,"RED")
        self.assertIn("BEAM_COUNT_MISMATCH",codes)

    def test_missing_visible_and_white(self):
        for k,code in (("missing","MISSING_VISIBLE_BODY"),("white","UNEXPECTED_VISIBLE_BODY")):
            verdict,codes = replay(k)
            self.assertEqual(verdict,"RED")
            self.assertIn(code,codes)

    def test_missing_link(self):
        verdict,codes = replay("incomplete")
        self.assertNotEqual(verdict,"GREEN")
        self.assertIn("SHOT_TRACE_INCOMPLETE",codes)

    def test_missing_visible_trace(self):
        for kind in ("ordinary", "hidden"):
            for target in az.ROLES:
                for removed in ({"shot_sent"}, {"shot_sent", "shot_capture", "shot_visual"},
                                {"shot_sent", "shot_capture", "shot_visual", "shot_source_wire"},
                                {"shot_sent", "shot_capture", "shot_visual", "client_sync_witness"}):
                    def drop(actor, rows):
                        if actor != target:
                            return
                        for rr in rows.values():
                            rr[:] = [r for r in rr if not (r["type"] in removed and
                                     r["payload"].get("wire", r["payload"].get("entityId")) == 2)]
                    with self.subTest(kind=kind, actor=target, removed=removed):
                        verdict, codes = replay(kind, edit_stream=drop)
                        self.assertNotEqual(verdict, "GREEN")
                        self.assertIn("SHOT_TRACE_INCOMPLETE", codes)

    def test_missing_both_alias_fields(self):
        def drop(leg):
            c = leg["witness"]["conservation"]
            del c["ownerBeamAliases"], c["remoteBeamAliases"]
        verdict, codes = replay("alias", corrupt=drop)
        self.assertNotEqual(verdict, "GREEN")
        self.assertIn("SHOT_COUNT_UNPROVEN", codes)

    def test_missing_proof(self):
        for mut in (lambda l:l["witness"].pop("wireBody"),
                    lambda l:l["witness"].pop("conservation"),
                    lambda l:l["witness"]["conservation"].pop("remoteBeams"),
                    lambda l:l["witness"]["conservation"].pop("expectedVisible")):
            verdict,codes = replay("hidden",corrupt=mut)
            self.assertNotEqual(verdict,"GREEN")
            self.assertIn("SHOT_COUNT_UNPROVEN",codes)

    def test_other_gates_remain_independent(self):
        for kind,opts,level,code in (("tail",{},"RED","RESIDUAL_PROJECTILE"),
                                     ("hidden",{"residual":1},"RED","RESIDUAL_ETG"),
                                     ("hidden",{"audio":True},"YELLOW","AUDIO_LOOP_PAIR_UNPROVEN"),
                                     ("hidden",{"gun":384},"YELLOW","GOOP_UNPROVEN")):
            verdict,codes = replay(kind,**opts)
            self.assertEqual(verdict,level)
            self.assertIn(code,codes)
            self.assertNotIn("REMOTE_QUANTITY",codes)


if __name__ == "__main__":
    unittest.main()
