"""Full-leg controls: mutate evidence, not the expected status or gate."""
import unittest
from test_perf_outline import gun_rows, ConservationTests as _Fixture
from sweep_gates import grade_projectile_tail
from analyze_sweep import witness_count
# prevent unittest discovering the imported fixture class as additional cases
leased = _Fixture().leased
del _Fixture


def add(rows, role, before, kind, **kw):
    stream=rows[role]
    i=next(i for i,r in enumerate(stream) if r["type"] == before)
    x=dict(stream[i], type=kind, payload=dict(caseId="gun_10_host", **kw))
    if kind in ("beam_enter","beam_leave"):
        x["payload"] = dict(stream[i]["payload"], **kw)
    stream.insert(i,x)
    for n,r in enumerate(stream): r["seq"]=n+1
    return x


def proven_trail(rows, source, gen, wire, trail):
    # Real probe owner binding and its frozen terminal. The receiver has its own local renderer.
    frozen = dict(phase="fire", ownerSlot=0, part=2, sourceShot=source, borrowGen=gen, trail=trail,
                  wire=wire, boundWire=wire, boundPart=2, boundFilter=-800-wire)
    live = add(rows, "host", "gun_stop", "owned_trail_sample", **frozen, observedFrame=10,
               ownerVerified=True, currentFilter=-800-wire, currentWire=wire, currentPart=2,
               bindingState="verified", effectiveIndices=6, vertices=12, drawing=True)
    return live


def trail_end(rows, live):
    p = live["payload"]
    frozen = {k:p[k] for k in ("phase", "ownerSlot", "sourceShot", "borrowGen", "trail",
                                "wire", "part", "boundWire", "boundPart", "boundFilter")}
    return add(rows, "host", "gun_stop", "owned_trail_terminal", **frozen, observedFrame=12,
               reason="destroyed", bindingState="missing", currentWire=0, currentPart=-1,
               currentFilter=0, effectiveIndices=0)


def registered_trail(rows, source, gen, wire, trail, *, part=2, filter_id=None):
    """Probe-shaped L4 source: component born from the native borrow, then registered."""
    native = next(row for row in rows["host"] if row["type"] == "shot_native"
                  and row["payload"].get("instance") == source and row["payload"].get("borrowGen") == gen)
    birth_filter = -800-wire if filter_id is None else filter_id
    life = dict(ownerSlot=0, sourceShot=source, borrowGen=gen, trail=trail, trailEpoch=17,
                birthFrame=native["frame"], birthFilter=birth_filter, birthRenderer=-1600, bodyRenderer=-1601)
    add(rows, "host", "gun_stop", "trail_component_birth", **life, observedFrame=life["birthFrame"])
    binding = dict(boundWire=wire, boundPart=part, boundFilter=birth_filter)
    observed = life["birthFrame"] + 1
    add(rows, "host", "gun_stop", "trail_component_register", **life, **binding, observedFrame=observed)
    return add(rows, "host", "gun_stop", "owned_trail_sample", **life, **binding,
               phase="register", observedFrame=observed, ownerVerified=True, bindingState="verified",
               wire=wire, part=part, currentWire=wire, currentPart=part, currentFilter=birth_filter,
               sameGen=True, sourceMatch=True, ownerMatch=True, filterMatch=True,
               effectiveIndices=6, vertices=48, drawing=True)


def registered_trail_end(rows, live):
    first = live["payload"]
    frozen = {k:first[k] for k in ("ownerSlot", "sourceShot", "borrowGen", "trail", "trailEpoch",
                                  "wire", "part", "boundWire", "boundPart", "boundFilter")}
    return add(rows, "host", "gun_stop", "owned_trail_terminal", **frozen,
               phase="settle", observedFrame=first["observedFrame"] + 2, reason="destroyed",
               bindingState="missing", currentWire=0, currentPart=-1, currentFilter=0,
               sameGen=False, sourceMatch=False, ownerMatch=False, filterMatch=False, effectiveIndices=-1)


def ps(rows, role, kind):
    return [r["payload"] for r in rows[role] if r["type"] == kind]


class Oracles(unittest.TestCase):
    def grade(self, rows):
        return grade_projectile_tail(rows, 10, "host")

    def test_unknown_mesh(self):
        r=gun_rows()
        self.assertEqual("GREEN", self.grade(r)["status"])
        next(p for p in ps(r,"client","shot_census") if p["phase"]=="fire")["mesh79"]=1
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS",str(self.grade(r)["issues"]))
        self.assertEqual("RED",self.grade(r)["status"])

    def test_proven_trail_only(self):
        r=gun_rows()
        fire=next(x for x in r["client"] if x["payload"].get("phase")=="fire")
        fire["payload"]["mesh79"]=1
        own=registered_trail(r,101,1,31,-730)
        end=registered_trail_end(r,own)
        add(r,"client","tail_begin","mesh_view",ownerSlot=0,key=31,part=2,drawing=True,phase="fire",
            primary=False,epoch=0,vertices=48,renderer=-631,generation=8,effectiveIndices=6)["frame"]=fire["frame"]
        add(r,"client","tail_begin","mesh_end",wire=31,ownerSlot=0,part=2,epoch=1)
        self.assertEqual("GREEN",self.grade(r)["status"])
        own["payload"]["borrowGen"]=end["payload"]["borrowGen"]=99
        self.assertEqual("RED",self.grade(r)["status"])
        del own["payload"]["borrowGen"]
        self.assertEqual("RED",self.grade(r)["status"])
        own["payload"]["borrowGen"]=end["payload"]["borrowGen"]=1
        own["payload"]["sourceShot"]=99
        self.assertEqual("RED",self.grade(r)["status"])

    def test_shell_cross_frame(self):
        r=gun_rows(provenance=False)
        add(r,"host","gun_stop","shot_native",instance=8,borrowGen=1,gun=10)
        for i, tm in [(1,10),(2,-1)]:
            add(r,"host","gun_stop","shot_capture",instance=8,borrowGen=1,wire=i,template=tm)
            add(r,"client","tail_begin","shot_visual",wire=i,visual=-i,drawing=True,template=tm)["frame"]=4+i
        self.assertIn("CONCURRENT_SOURCE_WIRES",str(self.grade(r)["issues"]))
        self.assertEqual("RED",self.grade(r)["status"])

    def test_serial_lending(self):
        r=gun_rows(provenance=False)
        for q in ps(r,"client","client_sync_witness"): q["visualId"]=7
        for i in (1,2):
            add(r,"host","gun_stop","shot_native",instance=i,borrowGen=1,gun=10)
            add(r,"host","gun_stop","shot_capture",instance=i,borrowGen=1,wire=i,template=10)
            add(r,"client","tail_begin","shot_visual",wire=i,visual=7,template=10,drawing=True)["frame"]=9
            if i==1: retire=add(r,"client","tail_begin","shot_visual_retired",wire=1,visual=7)
        self.assertEqual("GREEN",self.grade(r)["status"])
        r["client"].remove(retire)
        self.assertEqual("RED",self.grade(r)["status"])

    def test_real_primary_and_forged_count(self):
        r=gun_rows(births=0,hits=1)
        ps(r,"client","client_sync_witness")[0]["route"]="mesh79_primary"
        fire=next(p for p in ps(r,"client","shot_census") if p["phase"]=="fire")
        fire.update(shot77=0,mesh79=1)
        frame=next(x["frame"] for x in r["client"] if x["payload"] is fire)
        add(r,"client","tail_begin","mesh_view",ownerSlot=0,key=1,part=0,primary=True,drawing=True,phase="fire")["frame"]=frame
        for t in ("gun_stop","owner_quiet"):
            ps(r,"host",t)[0].update(beamBirths=1,beamCount=1)
        enter=add(r,"host","gun_stop","beam_enter",instance=44)
        add(r,"host","owner_quiet","beam_leave",instance=44)
        self.assertEqual("GREEN",self.grade(r)["status"])
        self.assertEqual("GREEN",witness_count(r,"gun_10_host","host"))
        witness=ps(r,"client","client_sync_witness")[0]
        witness.update(route="mesh79_generic", primary=True)
        self.assertEqual("GREEN",self.grade(r)["status"])
        self.assertEqual("GREEN",witness_count(r,"gun_10_host","host"))
        witness["primary"]=False
        self.assertIn("BEAM_COUNT_MISMATCH",str(self.grade(r)["issues"]))
        self.assertEqual("RED",witness_count(r,"gun_10_host","host"))
        witness["primary"]=True
        r["host"].remove(enter)
        self.assertEqual("RED",self.grade(r)["status"])
        self.assertEqual("RED",witness_count(r,"gun_10_host","host"))

    def test_declared_needs_independent_muzzle_evidence(self):
        r=gun_rows()
        self.assertEqual("GREEN",self.grade(r)["status"])
        ps(r,"host","gun_armed")[0]["continuous"]=True
        self.assertNotEqual("GREEN",self.grade(r)["status"])
        self.assertIn("CONTINUOUS_MUZZLE_UNSEEN",str(self.grade(r)["issues"]))

    def test_no_trace_missing_or_duplicate_wire(self):
        r=gun_rows()
        self.assertEqual("GREEN",self.grade(r)["status"])
        ps(r,"host","shot_source_wire")[1]["instance"]=101
        self.assertIn("CONCURRENT_SOURCE_WIRES",str(self.grade(r)["issues"]))
        self.assertEqual("RED",self.grade(r)["status"])
        r=gun_rows(provenance=False)
        self.assertNotEqual("GREEN",self.grade(r)["status"])
        self.assertIn("SHOT_CAPTURE_UNPROVEN",str(self.grade(r)["issues"]))

    def test_two_borrows_before_first_census(self):
        r=gun_rows(provenance=False)
        for gen in (11,12):
            add(r,"host","gun_stop","shot_native",instance=8,gun=10,borrowGen=gen)
        cap=[add(r,"host","gun_stop","shot_source_wire",instance=8,wire=i,borrowGen=g)
             for i,g in ((1,11),(2,12))]
        self.assertEqual("GREEN",self.grade(r)["status"])
        cap[0]["payload"].pop("borrowGen")
        inc=self.grade(r)
        self.assertEqual("YELLOW",inc["status"])
        self.assertIn("SOURCE_GEN_UNPROVEN",str(inc["issues"]))
        self.assertNotIn("CONCURRENT_SOURCE_WIRES",str(inc["issues"]))
        cap[0]["payload"]["borrowGen"]=11
        contradiction=add(r,"host","gun_stop","shot_source_wire",instance=8,wire=1,borrowGen=12)
        conflict=self.grade(r)
        self.assertEqual("YELLOW",conflict["status"])
        self.assertNotIn("CONCURRENT_SOURCE_WIRES",str(conflict["issues"]))
        r["host"].remove(contradiction)
        cap[0]["payload"]["borrowGen"]=12
        dup=self.grade(r)
        self.assertEqual("RED",dup["status"])
        self.assertIn("CONCURRENT_SOURCE_WIRES",str(dup["issues"]))

    def test_first_beam_after_stop(self):
        from gun_coverage import direction
        r=gun_rows(births=0,hits=1)
        ps(r,"client","client_sync_witness")[0]["route"]="mesh79_primary"
        f=next(p for p in ps(r,"client","shot_census") if p["phase"]=="fire")
        f.update(shot77=0,mesh79=1)
        frame=next(x["frame"] for x in r["client"] if x["payload"] is f)
        add(r,"client","tail_begin","mesh_view",ownerSlot=0,key=1,part=0,primary=True,drawing=True,phase="fire")["frame"]=frame
        ps(r,"host","gun_stop")[0].update(fired=False,beamBirths=0,beamCount=0)
        ps(r,"host","owner_quiet")[0].update(beamBirths=1,beamCount=1)
        self.assertIn("NO_LOCAL_FIRE",str(self.grade(r)["issues"]))
        self.assertEqual(0,direction(r,10,"host")["fired"])
        enter=add(r,"host","owner_quiet","beam_enter",instance=77)
        leave=add(r,"host","owner_quiet","beam_leave",instance=77)
        # Physical leave precedes the three settle-zero samples.
        stream=r["host"]
        stream.remove(enter); stream.remove(leave)
        i=next(i for i,x in enumerate(stream) if x["type"]=="gun_stop")+1
        stream[i:i]=[enter,leave]
        for i,x in enumerate(stream): x["seq"]=i+1
        self.assertEqual("GREEN",self.grade(r)["status"],self.grade(r)["issues"])
        data=direction(r,10,"host")
        self.assertEqual((False,1),(data["fireAtStop"],data["fired"]))
        leave["payload"]["actorSlot"]=1
        self.assertEqual(0,direction(r,10,"host")["fired"])
        self.assertNotEqual("GREEN",self.grade(r)["status"])
        leave["payload"]["actorSlot"]=0
        ps(r,"host","owner_quiet")[0]["valid"]=False
        self.assertEqual(0,direction(r,10,"host")["fired"])

    def test_continuous_capability(self):
        r=leased()
        self.assertEqual("GREEN",grade_projectile_tail(r,177,"host",regression=True)["status"])
        ps(r,"host","gun_armed")[0].pop("continuous")
        z=grade_projectile_tail(r,177,"host",regression=True)
        self.assertNotEqual("GREEN",z["status"])
        self.assertEqual("per_entity",z["witness"]["conservation"]["mode"])


if __name__=="__main__": unittest.main()
