"""Official-entry controls for detached independent-trail termination."""
import os
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
import unittest

from sweep_gates import _registered_trail_hit, grade_projectile_tail
from test_oracles_3320 import add
from test_perf_outline import gun_rows


class TrailTerminal(unittest.TestCase):
    def register(self, rows, frozen, first=101):
        base = {k: frozen[k] for k in ("ownerSlot", "sourceShot", "borrowGen", "trail")}
        known = any(r["type"] == "trail_component_birth" and
                    all(r["payload"].get(k) == v for k, v in base.items()) for r in rows["host"])
        base.update(birthFrame=100, birthFilter=frozen["boundFilter"], trailEpoch=frozen["trailEpoch"])
        if not known:
            add(rows, "host", "gun_stop", "trail_component_birth", **base, observedFrame=100)
        binding = {k: frozen[k] for k in ("boundWire", "boundPart", "boundFilter")}
        add(rows, "host", "gun_stop", "trail_component_register", **base, **binding, observedFrame=first)

    def owner(self, rows, kind="owned_trail_sample", **fields):
        live = kind == "owned_trail_sample"
        p = dict(ownerSlot=0, wire=2, part=2, sourceShot=101, borrowGen=1, trail=-77)
        p.update(fields)
        if p["wire"]:
            p.update(boundWire=p["wire"], boundPart=p["part"], boundFilter=p["trail"]-1000, trailEpoch=17)
            if live:
                self.register(rows, p)
                p.update(phase="register", observedFrame=101, currentWire=p["wire"], currentPart=p["part"],
                         currentFilter=p["boundFilter"], ownerVerified=True, bindingState="verified",
                         effectiveIndices=6, vertices=48, drawing=True)
            else:
                p.update(phase="spent", observedFrame=109, currentWire=0, currentPart=-1, currentFilter=0,
                         bindingState="missing", reason="destroyed", effectiveIndices=-1)
        return add(rows, "host", "gun_stop", kind, **p)

    def view(self, rows, before="tail_begin", **fields):
        p = dict(key=2, ownerSlot=0, part=2, primary=False, drawing=True,
                 generation=8, vertices=48, phase="fire", epoch=1, effectiveIndices=6)
        p.update(fields)
        p.setdefault("renderer", -600-p["key"])
        return add(rows, "client", before, "mesh_view", **p)

    def end(self, rows, before="tail_begin", **fields):
        p = dict(wire=2, ownerSlot=0, part=2, epoch=1)
        p.update(fields)
        return add(rows, "client", before, "mesh_end", **p)

    def leg(self):
        rows = gun_rows()
        self.owner(rows)
        self.owner(rows, "owned_trail_terminal")
        self.view(rows)
        self.end(rows)
        return rows

    def check(self, rows, status, code=None):
        result = grade_projectile_tail(rows, 10, "host")
        self.assertEqual(result["status"], status, result["issues"])
        if code:
            self.assertIn(code, str(result["issues"]))

    def test_complete_same_key(self):
        self.check(self.leg(), "GREEN")
        # Receiver generation 8 is local to its renderer; producer borrowGen is 1.

    def test_fire_end_needs_its_own_fire_census(self):
        for phase,expected in (("fire","GREEN"),("drain","RED")):
            rows=self.leg()
            end=next(r for r in rows["client"] if r["type"]=="mesh_end")
            end["payload"]["epoch"]=0
            v=next(r for r in rows["client"] if r["type"]=="mesh_view")
            v["payload"]["epoch"]=0
            c=add(rows,"client","tail_begin","shot_census",phase=phase,epoch=0,alive=0,drawable=0,
                  muzzle=0,shot77=0,mesh79=0,shadow=0,hidden=0)
            c["frame"]=end["frame"]
            self.check(rows,expected)

    def test_fire_end_cannot_skip_the_first_census(self):
        for first, offset in (("drain", 0), ("tail", 0), ("fire", -1), ("fire", 1)):
            with self.subTest(first=first, offset=offset):
                rows = self.leg()
                end = next(r for r in rows["client"] if r["type"] == "mesh_end")
                end["payload"]["epoch"] = 0
                v = next(r for r in rows["client"] if r["type"] == "mesh_view")
                v["payload"]["epoch"] = 0
                fields = dict(epoch=0, alive=0, drawable=0, muzzle=0, hidden=0, mesh79=0, shot77=0, shadow=0)
                add(rows, "client", "tail_begin", "shot_census", phase=first, **fields)["frame"] = end["frame"] + offset
                add(rows, "client", "tail_begin", "shot_census", phase="fire", **fields)["frame"] = end["frame"]
                self.check(rows, "RED", "INVALID_TRAIL_RECEIVER_SCOPE")

    def test_registered_offer_uses_terminal_before_its_own_quiet(self):
        for mutation in ("none", "owner_wait", "next_quiet", "trail_epoch", "hidden_swap"):
            with self.subTest(mutation=mutation):
                rows = self.leg()
                add(rows, "host", "gun_stop", "shot_capture", instance=101, borrowGen=1, wire=1)
                first = next(r for r in rows["client"] if r["type"] == "client_sync_witness")
                rows["client"].remove(first)
                add(rows, "client", "mesh_end", "shot_visual", phase="fire", wire=1, drawing=False, template=10)
                hit = add(rows, "client", "tail_begin", "client_sync_witness", version=2, remoteSlot=0,
                          pickupObjectId=10, route="registered_trail", entityId=1, visualId=-602,
                          sourceShot=101, borrowGen=1, meshWire=2, part=2, offerEpoch=1)
                terminal = next(r for r in rows["host"] if r["type"] == "owned_trail_terminal")
                if mutation in ("owner_wait", "next_quiet"):
                    rows["host"].remove(terminal)
                    add(rows, "host", "gun_decision", "owned_trail_terminal",
                        **{k: v for k, v in terminal["payload"].items() if k != "caseId"})
                    if mutation == "next_quiet":
                        second = add(rows, "host", "gun_decision", "owner_quiet", epoch=2, valid=True)
                        second["payload"].update({k: v for k, v in next(r for r in rows["host"]
                            if r["type"] == "owner_quiet")["payload"].items() if k != "epoch"})
                elif mutation == "trail_epoch":
                    terminal["payload"]["trailEpoch"] += 1
                elif mutation == "hidden_swap":
                    self.view(rows, before="mesh_end", renderer=-999, drawing=False, effectiveIndices=0)
                armed = [next(r for r in rows[role] if r["type"] == "gun_armed") for role in ("host", "client")]
                self.assertEqual(_registered_trail_hit(rows["host"], rows["client"], hit, 0, *armed),
                                 mutation == "none")

    @unittest.skipUnless(os.name == "nt", "Framework64 probe projection runs on Windows")
    def test_runtime_receipt_rejects_hidden_replacement(self):
        probe = (Path(__file__).resolve().parent.parent / "probes" / "RuntimeDiffProbe.cs").read_text(encoding="utf-8-sig")
        def section(start, end):
            a = probe.index(start)
            return probe[a:probe.index(end, a)]
        source = """
using System;
using System.Collections.Generic;
class Time { public static int frameCount=101; }
class Probe {
    static Probe active;
    bool syncReady=true, gateArmed=true, gateLocal, gateSeen, synMode, itemMode, synObserving, itemObserving;
    int synMeshes, itemMesh79, itemShot77, itemShadowBeam, itemShadowProj, gateId=10, remoteSlot=1, gateSlot=1;
    int floor, diagEmitted, emitted; string gateCase="fixture", roomName="fixture";
    readonly HashSet<string> syncSeen=new HashSet<string>();
    readonly HashSet<ulong> gateMeshEnds=new HashSet<ulong>();
    readonly Dictionary<int,int> synS77=new Dictionary<int,int>(), synSbm=new Dictionary<int,int>(), synSpj=new Dictionary<int,int>();
    static string Num(long x) { return x.ToString(); }
    static string Quote(string x) { return ((char)34)+x+((char)34); }
    static string Yes(bool x) { return x ? "true" : "false"; }
    bool GateMatches(int x) { return x==gateId; }
    void Add(string kind, string body, string room, int? frame, int f) {
        if(kind=="client_sync_witness" && body.Contains("registered_trail") && body.Contains("offerEpoch")) ++emitted;
    }
    static int Main() {
        const ulong key=(1UL<<32)|2; const string offer="101:1:1:2:2";
        for(int mode=0;mode<3;++mode) {
            var p=active=new Probe(); p.trailReceivedShots.Add(1);
            p.RecordTrailReceiverView(key,2,-602,false,false,true);
            p.RecordTrailReceiverView(key,2,mode==0 ? -602 : -999,false,false,false);
            if(mode==2) p.RecordTrailReceiverView(key,2,-602,false,false,true); // cannot revive admission
            p.gateMeshEnds.Add(key);
            ReceiveRegisteredTrailOffer(offer,1); ReceiveRegisteredTrailOffer(offer,1);
            if(p.gateSeen!=(mode==0) || p.emitted!=(mode==0 ? 1:0)) return 1+mode;
        }
        return 0;
    }
""" + section("    readonly Dictionary<ulong,int> trailViewParts", "    void ClearTrailWitnesses")
        source += section("    void RecordTrailReceiverView", "    void TrackTrailBirth")
        source += section("    void SyncEmit(", "    public static string RegisteredTrailOffer")
        source += section("    public static void ReceiveRegisteredTrailOffer", "    public struct SyncState") + "\n}"
        csc = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        with TemporaryDirectory(prefix="trail-receive-") as tmp:
            cs, exe = Path(tmp) / "Probe.cs", Path(tmp) / "Probe.exe"
            cs.write_text(source, encoding="utf-8")
            build = subprocess.run([str(csc), "/nologo", "/utf8output", "/langversion:5", "/out:" + str(exe), str(cs)],
                                   capture_output=True, text=True, encoding="utf-8")
            self.assertEqual(build.returncode, 0, build.stdout + build.stderr)
            process = subprocess.run([str(exe)], capture_output=True, text=True)
            self.assertEqual(process.returncode, 0, process.stdout + process.stderr)

    def test_wrong_wire_wrong_part(self):
        for fields, code in ((dict(wire=1, part=3), "MISSING_TRAIL_MESH_END"),
                             (dict(part=3), "TRAIL_END_WRONG_PART"),
                             (dict(ownerSlot=1), "MISSING_TRAIL_MESH_END")):
            with self.subTest(fields=fields):
                rows = self.leg()
                next(r for r in rows["client"] if r["type"] == "mesh_end")["payload"].update(fields)
                self.view(rows, before="tail_end", phase="final")
                self.check(rows, "RED", code)

    def test_source_generation_not_borrowed(self):
        rows = self.leg()
        end = next(r for r in rows["host"] if r["type"] == "owned_trail_terminal")
        end["payload"]["borrowGen"] = 2
        self.check(rows, "RED", "TRAIL_BORROW_UNPROVEN")

    def test_reborrow_keeps_independent_trails_distinct(self):
        rows = self.leg()
        add(rows, "host", "gun_stop", "shot_native", instance=101, borrowGen=2, gun=10)
        self.owner(rows, borrowGen=2, wire=3, trail=-78)
        self.owner(rows, "owned_trail_terminal", borrowGen=2, wire=3, trail=-78)
        self.view(rows, key=3)
        self.end(rows, wire=3)
        self.check(rows, "GREEN")
        # Leaving only the new borrow's End cannot retire the first wire.
        rows["client"][:] = [r for r in rows["client"] if not
                             (r["type"] == "mesh_end" and r["payload"]["wire"] == 2)]
        self.check(rows, "RED", "MISSING_TRAIL_MESH_END")

    def test_frozen_binding_does_not_move_to_new_wire(self):
        rows = self.leg()
        self.owner(rows, wire=3)
        self.view(rows, key=3)
        self.end(rows, wire=3)
        self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_conflicting_source_for_same_key(self):
        rows = self.leg()
        self.owner(rows, sourceShot=102, trail=-78)
        self.check(rows, "RED", "CONFLICTING_TRAIL_SOURCE")

    def test_legacy_wire_only_end_cannot_identify_two_parts(self):
        rows = self.leg()
        del next(r["payload"] for r in rows["client"] if r["type"] == "mesh_end")["part"]
        self.view(rows, part=3)
        self.check(rows, "RED", "AMBIGUOUS_TRAIL_PART")

    def test_revives_after_end_then_goes_quiet_again(self):
        rows = self.leg()
        self.view(rows, before="gun_decision", phase="late")
        self.end(rows, before="gun_decision")
        self.check(rows, "RED", "TRAIL_MESH_REVIVED")

    def test_owner_quiet_or_sender_end_is_not_peer_end(self):
        rows = self.leg()
        rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_end"]
        rows["host"][:] = [r for r in rows["host"] if r["type"] != "owned_trail_terminal"]
        add(rows, "host", "gun_stop", "mesh_end", ownerSlot=0, wire=2)
        self.check(rows, "RED", "MISSING_TRAIL_MESH_END")

    def test_no_post_end_clear_frame(self):
        rows = self.leg()
        rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_end"]
        self.end(rows, before="gun_decision")
        self.check(rows, "YELLOW", "TRAIL_POST_END_CLEAR_UNPROVEN")

    def test_wrong_epoch_zero_does_not_buy_clear(self):
        rows = self.leg()
        rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_end"]
        e = self.end(rows, before="gun_decision")
        s = add(rows, "client", "gun_decision", "shot_census", phase="late", epoch=2, alive=0,
                drawable=0, shadow=0, hidden=0, mesh79=0, muzzle=0, shot77=0)
        s["frame"] = e["frame"] + 1
        self.check(rows, "YELLOW", "TRAIL_POST_END_CLEAR_UNPROVEN")

    def test_missing_view_cannot_infer_part_from_owner(self):
        rows = self.leg()
        rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_view"]
        self.check(rows, "YELLOW", "TRAIL_REMOTE_BINDING_UNPROVEN")

    def test_malformed_terminal_fields_fail_closed(self):
        for field in ("wire", "ownerSlot", "part", "sourceShot", "trail", "borrowGen"):
            for bad in (True, None, [], {}, 1.5, "2"):
                with self.subTest(field=field, bad=bad):
                    rows = self.leg()
                    next(r for r in rows["host"] if r["type"] == "owned_trail_terminal")["payload"][field] = bad
                    self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")

    def probe_leg(self, state="verified", wire=2, part=2):
        rows = gun_rows()
        # RuntimeDiffProbe.ObserveTrails :3710-3728. Case envelope and peer
        # evidence are synthetic; observedFrame belongs to the producer.
        frozen = dict(ownerSlot=0, sourceShot=101, borrowGen=1, trail=-77,
                      boundWire=wire, boundPart=part, boundFilter=-45, trailEpoch=17)
        self.register(rows, frozen)
        add(rows, "host", "gun_stop", "owned_trail_sample", phase="register", observedFrame=101,
            **frozen, wire=wire, part=part, currentWire=wire, currentPart=part, currentFilter=-45,
            ownerVerified=True, bindingState=state, effectiveIndices=6, vertices=48, drawing=True)
        end = add(rows, "host", "gun_stop", "owned_trail_terminal", phase="spent", observedFrame=109,
                  **frozen, bindingState="missing", reason="indices_exhausted", effectiveIndices=0,
                  currentWire=0, currentPart=-1, currentFilter=-45, wire=wire, part=part)
        self.view(rows, key=wire, part=part)
        self.end(rows, wire=wire, part=part)
        return rows, end["payload"]

    def middle_missing(self, rows):
        source = next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_sample")
        middle = dict(source)
        del middle["caseId"]  # 'add' supplies this envelope field itself
        middle.update(phase="source-loss", observedFrame=105, bindingState="missing",
                      ownerVerified=False, wire=0, part=-1, currentWire=0, currentPart=-1)
        return add(rows, "host", "owned_trail_terminal", "owned_trail_sample", **middle)["payload"]

    def retained_leg(self, part=2):
        rows, _ = self.probe_leg(wire=13, part=part)
        retained = self.middle_missing(rows)
        retained.update(bindingState="retained", currentWire=13, currentPart=part)
        return rows, retained

    def retained_terminal_leg(self, part=2, live_retained=True):
        rows, _ = self.retained_leg(part) if live_retained else self.probe_leg(wire=13, part=part)
        for r in rows["host"]:
            if r["type"] in ("owned_trail_sample", "owned_trail_terminal"):
                p = r["payload"]
                p.update(sameGen=p.get("ownerVerified") is True, sourceMatch=True, ownerMatch=True, filterMatch=True)
        terminal = next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_terminal")
        terminal.update(bindingState="retained", reason="indices_exhausted", effectiveIndices=0,
                        currentFilter=-45, currentWire=13, currentPart=part)
        return rows, terminal

    def test_retained_terminal_allows_bound_part_zero(self):
        for live in (False, True):
            with self.subTest(live_retained=live):
                rows, _ = self.retained_terminal_leg(part=0, live_retained=live)
                self.check(rows, "GREEN")

    def test_retained_live_or_terminal_rejects_bound_part_minus_one(self):
        for kind in ("owned_trail_sample", "owned_trail_terminal"):
            with self.subTest(kind=kind):
                rows, _ = self.retained_terminal_leg()
                p = next(r["payload"] for r in rows["host"] if r["type"] == kind
                         and r["payload"]["bindingState"] == "retained")
                p.update(part=-1, boundPart=-1, currentPart=-1)
                self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_real_retained_terminal_closes_only_existing_lifetime(self):
        rows, _ = self.retained_terminal_leg()
        self.check(rows, "GREEN")  # verified -> retained sample -> retained terminal; peer End -> zero
        peer = rows["client"]
        fire = next(r for r in peer if r["type"] == "shot_census" and r["payload"]["phase"] == "fire")
        next(r for r in peer if r["type"] == "mesh_view")["frame"] = fire["frame"]
        fire["payload"]["mesh79"] = 2
        self.check(rows, "RED", "REMOTE_PEAK_EXCEEDS_BIRTHS")

    def test_isolated_retained_terminal_or_mismatched_binding_is_red(self):
        for field, value, code in (
                ("isolated", None, "RETAINED_TRAIL_UNPROVEN"),
                ("sourceShot", 102, "RETAINED_TRAIL_UNPROVEN"), ("borrowGen", 2, "RETAINED_TRAIL_UNPROVEN"),
                ("trail", -78, "RETAINED_TRAIL_UNPROVEN"), ("observedFrame", 99, "RETAINED_TRAIL_UNPROVEN"),
                ("currentWire", 14, "CONFLICTING_TRAIL_BINDING"), ("currentPart", 3, "CONFLICTING_TRAIL_BINDING"),
                ("currentFilter", -46, "CONFLICTING_TRAIL_BINDING"), ("reason", "destroyed", "CONFLICTING_TRAIL_BINDING"),
                ("effectiveIndices", 6, "CONFLICTING_TRAIL_BINDING")):
            with self.subTest(field=field):
                rows, terminal = self.retained_terminal_leg()
                if field == "isolated":
                    rows["host"][:] = [r for r in rows["host"] if r["type"] != "owned_trail_sample"]
                else:
                    terminal[field] = value
                self.check(rows, "RED", code)

    def test_retained_terminal_still_requires_same_peer_end_and_post_end_clear(self):
        for bad, status, code in (("wrong_end", "RED", "MISSING_TRAIL_MESH_END"),
                                  ("late_end", "YELLOW", "TRAIL_POST_END_CLEAR_UNPROVEN"),
                                  ("revival", "RED", "TRAIL_MESH_REVIVED")):
            with self.subTest(bad=bad):
                rows, _ = self.retained_terminal_leg()
                if bad == "revival":
                    self.view(rows, before="gun_decision", key=13, phase="late")
                else:
                    rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_end"]
                    self.end(rows, before="tail_begin" if bad == "wrong_end" else "gun_decision",
                             wire=14 if bad == "wrong_end" else 13)
                self.check(rows, status, code)

    def test_retained_continuity_not_new_peak_credit(self):
        from sweep_gates import trail_ownership
        rows, _ = self.retained_leg()
        self.check(rows, "GREEN")
        peer = rows["client"]
        fire = next(r for r in peer if r["type"] == "shot_census" and r["payload"]["phase"] == "fire")
        view = next(r for r in peer if r["type"] == "mesh_view")
        view["frame"] = fire["frame"]
        fire["payload"]["mesh79"] = 1
        self.check(rows, "GREEN")
        # One verified trail + one retained observation, not two subordinates.
        fire["payload"]["mesh79"] = 2
        self.check(rows, "RED", "REMOTE_PEAK_EXCEEDS_BIRTHS")
        no_verified = [r for r in rows["host"] if not r["payload"].get("ownerVerified")]
        self.assertEqual(dict(trail_ownership(no_verified, peer, 10, 0)), {})

    def test_retained_requires_earlier_verified_same_lifetime(self):
        for mutation in ("isolated", "later_verified", "future_frame", "sourceShot", "borrowGen", "trail"):
            with self.subTest(mutation=mutation):
                rows, retained = self.retained_leg()
                local = rows["host"]
                v = next(r for r in local if r["payload"].get("ownerVerified") is True)
                if mutation == "isolated":
                    local.remove(v)
                elif mutation == "later_verified":
                    i, j = local.index(v), next(i for i, r in enumerate(local) if r["payload"] is retained)
                    local[i]["payload"], local[j]["payload"] = local[j]["payload"], local[i]["payload"]
                elif mutation == "future_frame":
                    v["payload"]["observedFrame"] = retained["observedFrame"] + 1
                else:
                    retained[mutation] += 1
                self.check(rows, "RED", "RETAINED_TRAIL_UNPROVEN")

    def test_retained_current_frozen_and_sentinel(self):
        for fields in (dict(currentWire=88), dict(currentPart=9), dict(currentFilter=-46),
                       dict(boundWire=88, currentWire=88), dict(boundPart=3, currentPart=3),
                       dict(boundFilter=-46, currentFilter=-46), dict(boundFilter=0, currentFilter=0),
                       dict(wire=13, part=2), dict(ownerVerified=True, wire=13, part=2)):
            with self.subTest(fields=fields):
                rows, retained = self.retained_leg()
                retained.update(fields)
                self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_retained_cannot_replace_closure_or_revive(self):
        for bad, status, code in (
                ("local_end", "RED", "MISSING_TRAIL_LOCAL_TERMINAL"),
                ("peer_end", "RED", "MISSING_TRAIL_MESH_END"),
                ("no_clear", "YELLOW", "TRAIL_POST_END_CLEAR_UNPROVEN"),
                ("peer_revive", "RED", "TRAIL_MESH_REVIVED"),
                ("local_revive", "RED", "TRAIL_SOURCE_REVIVED")):
            rows, retained = self.retained_leg()
            if bad == "local_end":
                rows["host"][:] = [r for r in rows["host"] if r["type"] != "owned_trail_terminal"]
            elif bad == "peer_end":
                rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_end"]
            elif bad == "no_clear":
                rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_end"]
                self.end(rows, before="gun_decision", wire=13)
            elif bad == "peer_revive":
                self.view(rows, before="gun_decision", key=13, phase="late")
            else:
                add(rows, "host", "gun_stop", "owned_trail_sample",
                    **{k: v for k, v in retained.items() if k != "caseId"})
            with self.subTest(bad=bad):
                self.check(rows, status, code)

    def test_retained_optional_diagnostics_are_strict_bools(self):
        for key in ("sameGen", "sourceMatch", "ownerMatch", "filterMatch"):
            rows, retained = self.retained_leg()
            for ok in (False, True):
                retained[key] = ok
                if key == "filterMatch" and not ok:
                    self.check(rows, "RED", "CONFLICTING_TRAIL_COMPONENT")
                else:
                    self.check(rows, "GREEN")
            for bad in (0, 1, "false", None, [], {}):
                retained[key] = bad
                with self.subTest(key=key, bad=bad):
                    self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")

    def test_tail_extension_never_supplies_tail_evidence(self):
        rows, _ = self.retained_leg()
        end = next(r["payload"] for r in rows["client"] if r["type"] == "tail_end")
        for ok in (False, True):
            end["tailExtendedForSourceTrail"] = ok
            self.check(rows, "GREEN")
        for bad in (0, 1, None, [], {}, "true"):
            end["tailExtendedForSourceTrail"] = bad
            self.check(rows, "RED", "INVALID_TAIL_EXTENSION")
        end.update(tailExtendedForSourceTrail=True, realMs=1999)
        self.check(rows, "YELLOW", "TAIL_WINDOW_UNPROVEN")
        end.update(realMs=2100, zeros=2)
        self.check(rows, "YELLOW", "TAIL_NOT_STABLY_CLEAR")

    def test_verified_missing_terminal_real_fields(self):
        rows, _ = self.probe_leg(wire=13)
        self.middle_missing(rows)
        self.check(rows, "GREEN")
        for k, h in (("boundWire", 18), ("boundPart", 3), ("boundFilter", -46)):
            rows, _ = self.probe_leg(wire=13)
            self.middle_missing(rows)[k] = h
            self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_terminal_diagnostic_conflict_is_not_live_conflict(self):
        for publish_middle in (False, True):
            rows, end = self.probe_leg(wire=13)
            if publish_middle:
                self.middle_missing(rows)
            end.update(bindingState="conflict", currentWire=88, currentPart=9)
            self.check(rows, "GREEN")
            # Diagnostics on a terminal may neither veto nor retire a different key.
            peer_end = next(r["payload"] for r in rows["client"] if r["type"] == "mesh_end")
            peer_end.update(wire=88, part=9)
            self.check(rows, "RED", "MISSING_TRAIL_MESH_END")
            peer_end.update(wire=13, part=2)
            mid = self.middle_missing(rows)
            mid.update(bindingState="conflict", currentWire=88, currentPart=9)
            self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_missing_late_is_a_trace_not_a_state_literal(self):
        rows, end = self.probe_leg(wire=13)
        end.update(phase="late", bindingState="missing", currentWire=0, currentPart=-1)
        self.check(rows, "GREEN")
        for bad in ("missing-late", "bound", "unbound", "Verified", "", "unknown"):
            end["bindingState"] = bad
            self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")
            sample_rows, _ = self.probe_leg(state=bad)
            self.check(sample_rows, "RED", "INVALID_TRAIL_IDENTITY")

    def test_native_reason_enum_and_filter_scalar_types(self):
        rows, end = self.probe_leg()
        for good, live_filter, indices in (("destroyed", 0, -1), ("indices_exhausted", -45, 0)):
            end.update(reason=good, currentFilter=live_filter, effectiveIndices=indices)
            self.check(rows, "GREEN")
        for bad in ("other", None, False, 1, [], {}):
            end["reason"] = bad
            self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")
        for field in ("boundFilter", "currentFilter", "effectiveIndices", "bindingState"):
            rows, end = self.probe_leg()
            del end[field]
            self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")

    def test_native_terminal_frozen_key_only(self):
        rows, end = self.probe_leg()
        del end["wire"], end["part"]
        self.assertFalse({"wire", "part"}.intersection(end))
        self.check(rows, "GREEN")
        # Another currently bound mesh is not the retired lifetime's identity.
        end.update(bindingState="conflict", currentWire=81, currentPart=7)
        self.check(rows, "GREEN")

    def test_parallel_alias_must_agree_and_current_cannot_substitute(self):
        rows, end = self.probe_leg()
        end.update(wire=2, part=2)
        self.check(rows, "GREEN")
        for aliases in (dict(wire=7, part=2), dict(wire=2, part=3)):
            end.update(aliases)
            self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")
        for k in ("wire", "part", "boundWire", "boundPart"):
            del end[k]
        end.update(currentWire=2, currentPart=2)
        self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")

    def test_native_conflict_without_remote_end(self):
        rows, _ = self.probe_leg()
        rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_end"]
        self.middle_missing(rows).update(bindingState="conflict", currentWire=88, currentPart=9,
                                         drawing=True, vertices=48)
        self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_native_field_types_fail_before_hash_or_credit(self):
        rows, end = self.probe_leg()
        sample = next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_sample")
        for payload in (sample, end):
            for k, good in tuple(payload.items()):
                if k in ("caseId", "phase"):
                    continue
                for bad in ([], {}, None, "1" if type(good) is not str else 1,
                            1 if type(good) is bool else True):
                    with self.subTest(k=k, bad=bad):
                        payload[k] = bad
                        self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")
                        payload[k] = good

    def test_terminal_requires_actual_verified_local_sample(self):
        rows, end = self.probe_leg()
        rows["host"][:] = [r for r in rows["host"] if r["type"] != "owned_trail_sample"]
        end["ownerVerified"] = True
        self.check(rows, "RED", "TRAIL_TERMINAL_BINDING_UNPROVEN")

    def test_explicit_probe_state_cannot_launder_missing_or_inconsistent_fields(self):
        for field in ("sourceShot", "trail", "borrowGen", "drawing", "vertices", "ownerVerified"):
            with self.subTest(field=field):
                rows, _ = self.probe_leg()
                del next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_sample")[field]
                self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")
        rows, _ = self.probe_leg()
        sample = next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_sample")
        sample.update(bindingState="missing", ownerVerified=False, currentWire=0, currentPart=-1)
        self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_peer_retirement_cannot_substitute_for_native_terminal(self):
        rows, _ = self.probe_leg()
        rows["host"][:] = [r for r in rows["host"] if r["type"] != "owned_trail_terminal"]
        self.check(rows, "RED", "MISSING_TRAIL_LOCAL_TERMINAL")
        # A synthetic flag on a sample cannot impersonate the terminal event.
        next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_sample")["terminal"] = True
        self.check(rows, "RED", "MISSING_TRAIL_LOCAL_TERMINAL")

    def test_unrecognized_binding_state_is_never_positive_provenance(self):
        rows, _ = self.probe_leg(state="not-a-probe-state")
        self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")

    def test_zero_requires_birth_to_destroyed_component_not_body_visibility(self):
        for mode in ("zero", "late-positive", "hidden-positive", "unknown", "gap", "end-only", "wrong-filter",
                     "second-birth", "competing", "revive", "no-terminal", "foreign-source",
                     "sample-positive", "sample-unknown", "terminal-positive"):
            rows = gun_rows()
            ident = dict(ownerSlot=0, sourceShot=101, borrowGen=1, trail=-77)
            base = dict(ident, birthFilter=-45, birthFrame=101)
            def emit(kind, **kw):
                return add(rows, "host", "gun_stop", kind, **dict(base, **kw))
            emit("trail_component_birth", observedFrame=101)
            if mode == "second-birth":
                emit("trail_component_birth", observedFrame=101)
            for f in range(101,105):
                if mode == "gap" and f == 102 or mode == "end-only" and f < 103:
                    continue
                emit("trail_component_frame", observedFrame=f, effectiveIndices=(
                    -1 if f==104 or mode=="unknown" and f==102 else
                    3 if mode in ("late-positive","hidden-positive") and f==102 else 0),
                    currentFilter=0 if f==104 else (-54 if mode=="wrong-filter" and f==102 else -45),
                    sameFilter=f!=104, destroyed=f==104, captured=False,
                    competing=mode=="competing" and f==102)
            if mode in ("sample-positive","sample-unknown"):
                self.owner(rows,"owned_trail_sample",phase="fire",observedFrame=103,ownerVerified=False,
                    bindingState="missing",effectiveIndices=6 if mode=="sample-positive" else -1,
                    boundWire=0,boundPart=-1,boundFilter=0,currentWire=0,currentPart=-1,
                    currentFilter=-45,wire=0,part=-1,vertices=48,drawing=mode=="sample-positive")
            if mode != "no-terminal":
                self.owner(rows, "owned_trail_terminal", phase="spent", observedFrame=104,
                    bindingState="missing", reason="destroyed", effectiveIndices=6 if mode=="terminal-positive" else -1,
                    boundWire=0, boundPart=-1, boundFilter=0, currentWire=0, currentPart=-1,
                    currentFilter=0, wire=0, part=-1, sourceShot=102 if mode=="foreign-source" else 101)
            if mode=="revive":
                emit("trail_component_frame", observedFrame=105, effectiveIndices=3, currentFilter=-45,
                     sameFilter=True,destroyed=False,captured=False,competing=False)
            with self.subTest(mode=mode):
                self.check(rows,"GREEN" if mode=="zero" else "RED")

    def test_registered_614_c_retained_and_destroyed_frozen_wire(self):
        from test_3328_derived_births import orient
        for mode in ("valid", "no-register", "wrong-epoch", "wrong-slot", "wrong-part", "register-late",
                     "drop-end", "revive", "wrong-room", "peer-epoch", "never-drawn", "empty-draw",
                     "legacy-fallback", "owner-revive"):
            rows, _ = self.retained_leg()
            terminal=next(r["payload"] for r in rows["host"] if r["type"]=="owned_trail_terminal")
            reg=next(r for r in rows["host"] if r["type"]=="trail_component_register")
            terminal.update(reason="destroyed",effectiveIndices=-1,currentFilter=0)
            for entry in rows["client"]:
                if entry["type"] in ("mesh_view","mesh_end"): entry["payload"]["epoch"]=1
                if entry["type"]=="mesh_end": entry["payload"]["part"]=2
            if mode=="no-register": rows["host"].remove(reg)
            elif mode=="wrong-epoch": reg["payload"]["trailEpoch"]=18
            elif mode=="wrong-part": reg["payload"]["boundPart"]=3
            elif mode=="register-late":
                late = dict(reg["payload"]);del late["caseId"];rows["host"].remove(reg)
                add(rows,"host","gun_stop","trail_component_register",**late)
            elif mode=="drop-end":
                rows["client"][:]=[r for r in rows["client"] if r["type"]!="mesh_end"]
            elif mode=="revive": self.view(rows,before="gun_decision",key=13)
            elif mode=="wrong-room": reg["room"]="elsewhere"
            elif mode=="peer-epoch":
                next(r["payload"] for r in rows["client"] if r["type"]=="mesh_end")["epoch"]=2
            elif mode in ("never-drawn","empty-draw"):
                next(r["payload"] for r in rows["client"] if r["type"]=="mesh_view").update(
                    drawing=mode=="empty-draw",vertices=0)
            elif mode=="legacy-fallback":
                rows["host"][:]=[r for r in rows["host"] if r["type"] not in
                                  ("trail_component_birth","trail_component_register")]
                for r in rows["host"]:
                    if r["type"].startswith("owned_trail_"): r["payload"].pop("trailEpoch",None)
                    if r["type"]=="owned_trail_sample" and r["payload"]["ownerVerified"]:
                        r["payload"]["phase"]="late-first"
            elif mode=="owner-revive":
                add(rows,"host","gun_stop","trail_component_revived",ownerSlot=0,sourceShot=101,
                    borrowGen=1,trail=-77,effectiveIndices=6)
            with self.subTest(mode=mode):
                rows=orient(rows,"client")
                if mode=="wrong-slot": reg["payload"]["ownerSlot"]=0
                result=grade_projectile_tail(rows,10,"client")
                self.assertEqual("GREEN" if mode=="valid" else "RED",result["status"],result["issues"])

    def test_registered_live_filter_conflict_requires_no_secondary_row(self):
        from test_3328_derived_births import orient
        for actor in ("host", "client"):
            for mode in ("same", "unknown", "wrong-id", "false-flag", "both", "explicit-same-filter-false"):
                rows, _ = self.retained_leg()
                first = next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_sample")
                live = {k: v for k, v in first.items() if k != "caseId"}
                live.update(phase="pending", observedFrame=103, bindingState="missing", ownerVerified=False,
                            wire=0, part=-1, currentWire=0, currentPart=-1,
                            currentFilter=0 if mode=="unknown" else -45)
                if mode in ("wrong-id","both"):
                    live["currentFilter"]=-9999
                if mode in ("false-flag","both"):
                    live["filterMatch"]=False
                if mode=="explicit-same-filter-false":
                    live["sameFilter"]=False
                add(rows,"host","owned_trail_terminal","owned_trail_sample",**live)
                # The conflicting observation must precede the normal retained row.
                owner = rows["host"]
                pending = next(r for r in owner if r["payload"].get("phase")=="pending")
                owner.remove(pending)
                owner.insert(next(i for i,r in enumerate(owner) if r["payload"].get("bindingState")=="retained"),pending)
                for i,r in enumerate(owner,1):
                    r["seq"]=i
                result=grade_projectile_tail(orient(rows,actor),10,actor)
                expected="GREEN" if mode in ("same","unknown") else "RED"
                with self.subTest(actor=actor,mode=mode):
                    self.assertEqual(expected,result["status"],result["issues"])
                    if expected=="RED":
                        self.assertIn("CONFLICTING_TRAIL_COMPONENT",str(result["issues"]))

    def test_network_draw_needs_receiver_triangles_on_same_key(self):
        from test_3328_derived_births import orient
        for actor in ("host","client"):
            for mode in ("positive","zero","positive-after-zero","unknown","absent","wrong-renderer",
                         "malformed","positive-only-after-end"):
                rows,_=self.retained_leg()
                first=next(r for r in rows["client"] if r["type"]=="mesh_view")
                view=first["payload"]
                if mode in ("zero","positive-after-zero","positive-only-after-end"):
                    view["effectiveIndices"]=0
                if mode=="positive-after-zero":
                    self.view(rows,before="mesh_end",key=13)
                elif mode=="unknown": view["effectiveIndices"]=-1
                elif mode=="absent": del view["effectiveIndices"]
                elif mode=="wrong-renderer": view["renderer"]=0
                elif mode=="malformed": view["effectiveIndices"]=True
                elif mode=="positive-only-after-end": self.view(rows,before="gun_decision",key=13,phase="late")
                result=grade_projectile_tail(orient(rows,actor),10,actor)
                expected={"positive":"GREEN","positive-after-zero":"GREEN","unknown":"YELLOW","absent":"YELLOW"}.get(mode,"RED")
                with self.subTest(actor=actor,mode=mode):
                    self.assertEqual(expected,result["status"],result["issues"])
                    if mode in ("unknown","absent"):
                        self.assertIn("TRAIL_REMOTE_GEOMETRY_UNPROVEN",str(result["issues"]))
                    if mode in ("zero","positive-only-after-end"):
                        self.assertIn("TRAIL_REMOTE_NOT_DRAWN",str(result["issues"]))

    def test_network_draw_uses_inclusive_receiver_armed_to_end_frames(self):
        from test_3328_derived_births import orient
        for actor in ("host", "client"):
            for positive_frame, expected in ((5, "RED"), (6, "GREEN"), (10, "GREEN"), (11, "RED")):
                with self.subTest(actor=actor, frame=positive_frame):
                    rows, _ = self.retained_leg()
                    peer = rows["client"]
                    start = next(r for r in peer if r["type"] == "gun_armed")
                    end = next(r for r in peer if r["type"] == "mesh_end")
                    self.assertEqual((start["frame"], end["frame"]), (6, 10))
                    zero = next(r for r in peer if r["type"] == "mesh_view")
                    zero["frame"] = 7
                    zero["payload"]["effectiveIndices"] = 0
                    # The positive view on the same renderer/wire always has pre-End
                    # sequence; only the receiver's actual frame determines eligibility.
                    draw = self.view(rows, before="mesh_end", key=13)
                    draw["frame"] = positive_frame
                    self.assertEqual(zero["payload"]["renderer"], draw["payload"]["renderer"])
                    self.assertLess(draw["seq"], end["seq"])
                    result = grade_projectile_tail(orient(rows, actor), 10, actor)
                    self.assertEqual(result["status"], expected, result["issues"])
                    if expected == "RED":
                        self.assertIn("TRAIL_REMOTE_NOT_DRAWN", str(result["issues"]))

    def trail_direct_leg(self, children=0):
        rows = gun_rows(births=1,hits=1+children)
        hits = [r for r in rows["client"] if r["type"]=="client_sync_witness"]
        hits[0]["payload"].update(route="shadow_projectile",entityId=-51,visualId=-51)
        rows["host"][:]=[r for r in rows["host"] if r["type"]!="shot_source_wire"]
        fire = next(r for r in rows["client"] if r["type"]=="shot_census" and r["payload"]["phase"]=="fire")
        fire["payload"].update(shadow=1,shot77=children)
        for n in range(2,children+2):
            cap=add(rows,"host","gun_stop","shot_capture",instance=100+n,borrowGen=n,wire=n,template=10)
            cap["payload"]["nativeFrame"]=cap["frame"]
            add(rows,"host","gun_stop","shot_derived",actorSlot=0,gun=10,parentInstance=101,parentBorrowGen=1,
                childInstance=100+n,childBorrowGen=n)
            add(rows,"client","tail_begin","shot_visual",wire=n,visual=-n,template=10,ownerSlot=0,
                phase="fire",drawing=True)["frame"]=fire["frame"]
        base=dict(ownerSlot=0,sourceShot=101,borrowGen=1,trail=-7,birthFilter=-8,birthFrame=101,trailEpoch=17,
                  birthRenderer=-9,bodyRenderer=-10)
        add(rows,"host","gun_stop","trail_component_birth",**base,observedFrame=101)
        for frame in range(101,104):
            end=frame==103
            add(rows,"host","gun_stop","trail_component_frame",**base,observedFrame=frame,
                effectiveIndices=-1 if end else 6,currentFilter=0 if end else -8,
                sameFilter=not end,destroyed=end,captured=False,competing=False,drawing=not end,
                currentRenderer=0 if end else -9)
        self.owner(rows,"owned_trail_terminal",trail=-7,trailEpoch=17,phase="spent",observedFrame=103,
                   bindingState="missing",reason="destroyed",effectiveIndices=-1,
                   boundWire=0,boundPart=-1,boundFilter=0,currentWire=0,currentPart=-1,currentFilter=0,wire=0,part=-1)
        remote=dict(ownerSlot=0,sourceShot=-51,borrowGen=61,trailEpoch=23)
        add(rows,"client","client_sync_witness","shadow_trail_source",**remote,gun=10)
        remote.update(trail=-52,birthFilter=-53,birthFrame=81,birthRenderer=-54,bodyRenderer=-55)
        add(rows,"client","tail_begin","shadow_trail_birth",**remote,observedFrame=81)
        add(rows,"client","tail_begin","shadow_trail_draw",**remote,observedFrame=82,drawing=True,
            renderer=-54,effectiveIndices=6,currentFilter=-53,sameFilter=True)
        add(rows,"client","tail_end","shadow_trail_end",**remote,observedFrame=91,reason="destroyed")
        return rows

    def test_direct_only_and_563_shape_both_directions(self):
        from test_3328_derived_births import orient
        for count in (0,7):
            for actor in ("host","client"):
                with self.subTest(derived=count,actor=actor):
                    r=grade_projectile_tail(orient(self.trail_direct_leg(count),actor),10,actor)
                    self.assertEqual("GREEN",r["status"],r["issues"])
                    self.assertEqual(count,len(r["witness"]["verifiedDerivedBirths"]))

    def test_direct_cannot_borrow_body_child_or_duplicate_mesh(self):
        for mode in ("body-only","hidden","missing-end","wrong-filter","wrong-generation","revive","dual",
                     "unrelated-source","child-for-root","double-mesh","wrong-room","body-renderer",
                     "body-view-renderer","owner-filter-swap","peer-filter-swap"):
            rows=self.trail_direct_leg(7)
            peer=rows["client"]
            view=next(r for r in peer if r["type"]=="shadow_trail_draw")
            end=next(r for r in peer if r["type"]=="shadow_trail_end")
            if mode=="body-only": peer.remove(view)
            elif mode=="hidden": view["payload"]["drawing"]=False
            elif mode=="missing-end": peer.remove(end)
            elif mode=="wrong-filter": view["payload"]["birthFilter"]=-78
            elif mode=="wrong-generation": view["payload"]["borrowGen"]=62
            elif mode=="wrong-room": view["room"]="elsewhere"
            elif mode=="revive":
                q=dict(view["payload"]);del q["caseId"];q["observedFrame"]=92
                add(rows,"client","gun_decision","shadow_trail_draw",**q)
            elif mode in ("dual","unrelated-source"):
                src=next(r for r in peer if r["type"]=="shadow_trail_source")
                q=dict(src["payload"]);del q["caseId"];q["borrowGen"]+=1
                if mode=="dual": add(rows,"client","tail_begin","shadow_trail_source",**q)
                else: src["payload"]["sourceShot"]=-123
            elif mode=="child-for-root":
                for row in rows["host"]:
                    if row["type"].startswith("trail_component_") or row["type"]=="owned_trail_terminal":
                        row["payload"].update(sourceShot=102,borrowGen=2)
            elif mode=="double-mesh": self.view(rows,key=79)
            elif mode=="body-renderer":
                for r in peer:
                    if r["type"] in ("shadow_trail_birth","shadow_trail_draw","shadow_trail_end"):
                        r["payload"]["bodyRenderer"]=-54
            elif mode=="body-view-renderer":
                add(rows,"client","tail_begin","shot_view",instance=-51,borrowGen=61,renderer=-54)
            elif mode=="owner-filter-swap":
                frames=[r for r in rows["host"] if r["type"]=="trail_component_frame"]
                frames[0]["payload"].update(sameFilter=False,currentFilter=-234)
            elif mode=="peer-filter-swap":
                view["payload"].update(sameFilter=False,currentFilter=-234)
            with self.subTest(mode=mode): self.check(rows,"RED")

    def test_ordinary_case_not_activated(self):
        self.check(gun_rows(), "GREEN")


if __name__ == "__main__":
    unittest.main()
