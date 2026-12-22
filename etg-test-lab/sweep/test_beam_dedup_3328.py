"""Beam conservation: synthetic two-role legs using RuntimeDiffProbe field shapes."""
import unittest

from sweep_gates import grade_projectile_tail
from test_oracles_3320 import add, ps
from test_perf_outline import gun_rows


def leg(route="shadow_beam", ordinary=0, native_birth=False):
    rows = gun_rows(births=ordinary + int(native_birth), hits=0, provenance=False)
    for kind in ("gun_stop", "owner_quiet"):
        ps(rows, "host", kind)[0].update(beamBirths=1, beamCount=1)
    add(rows, "host", "gun_stop", "beam_enter", instance=-71)
    add(rows, "host", "owner_quiet", "beam_leave", instance=-71)
    def put(role, kind, **fields):
        return add(rows, role, "gun_stop" if role == "host" else "tail_begin", kind, **fields)
    def view(role, inst, obj, kind, renderer=-501):
        phase = "fire"
        frame = next(r["frame"] for r in rows[role] if r["payload"].get("phase") == phase)
        r = put(role, "shot_view", instance=inst, object=obj, renderer=renderer, phase=phase, drawing=True)
        r["payload"]["kind"] = kind
        r["frame"] = frame
        return r
    def hit(route, ent, visual, primary=False):
        return put("client", "client_sync_witness", version=2, pickupObjectId=10, remoteSlot=0,
                   route=route, entityId=ent, visualId=visual, primary=primary)
    if native_birth:
        put("host", "shot_native", instance=-72, gun=10, borrowGen=1)
        view("host", -71, -700, "BasicBeamController")
        view("host", -72, -700, "Projectile")
    fire = next(r for r in rows["client"] if r["payload"].get("phase") == "fire")
    fire["payload"].update(alive=1 + ordinary, drawable=1 + ordinary, shadow=1 + ordinary,
                           mesh79=int(route != "shadow_beam"))
    if route == "shadow_beam":
        hit(route, -11, -501)
        view("client", -11, -100, "BasicBeamController")
    else:
        hit(route, 99, -501, True)
        view("client", -11, -100, "BasicBeamController")
        put("client", "mesh_view", phase="fire", ownerSlot=0, key=99, part=0,
            primary=True, drawing=True, renderer=-501)["frame"] = fire["frame"]
    hit("shadow_projectile", -12, -12)
    projection = view("client", -12, -100, "Projectile")
    for i in range(ordinary):
        hit("shadow_projectile", -20 - i, -20 - i)
        view("client", -20 - i, -200 - i, "Projectile", -600 - i)
    return rows, fire["payload"], projection


def copy_sample(rows, role, source, frame, *, before=None, **changes):
    before = before or ("gun_stop" if role == "host" else "tail_begin")
    row = add(rows, role, before, source["type"])
    row["payload"].update(source["payload"], **changes)
    row["frame"] = frame
    return row


def shared_draw():
    rows, fire, projection = leg("mesh79_primary")
    add(rows, "client", "tail_begin", "client_sync_witness", version=2, remoteSlot=0,
        pickupObjectId=10, route="shadow_beam", entityId=-11, visualId=-501)
    return rows, fire, projection


def p3(rows, kind, *, before="gun_stop", **fields):
    row = add(rows, "host", before, kind)
    p = dict(event=kind, case="gun_10_host", slot=0, frame=row["frame"], **fields)
    if kind == "beam_derived":
        p.update(floor=row["floor"], room=row["room"])
    row["payload"] = p
    return row


def root_view(rows):
    row = add(rows, "host", "gun_stop", "shot_view", instance=-71, object=-700, borrowGen=1,
              renderer=-270, drawing=True, phase="fire")
    row["payload"]["kind"] = "BasicBeamController"
    return row


def bound_leg():
    rows, fire, _ = leg("mesh79_primary")
    root_view(rows)
    p3(rows, "beam_mesh_bind", beamInstance=-71, beamBorrowGen=1,
       meshWire=99, part=0, partRole="main", renderer=-270)
    p3(rows, "beam_mesh_bind", beamInstance=-71, beamBorrowGen=1,
       meshWire=122, part=3, partRole="extra", renderer=-271)
    main = next(r for r in rows["client"] if r["type"] == "mesh_view")
    main["payload"]["vertices"] = 6
    extra = copy_sample(rows, "client", main, main["frame"], key=122, part=3,
                        renderer=-811, primary=False, vertices=8)
    add(rows, "client", "tail_begin", "client_sync_witness", version=2, remoteSlot=0,
        pickupObjectId=10, route="mesh79_generic", entityId=122, visualId=-811, primary=False)
    fire.update(mesh79=2, drawable=2)
    return rows, main, extra


def bound_child_leg():
    rows, main, extra = bound_leg()
    edge = dict(parentInstance=-71,parentBorrowGen=1,childInstance=-73,childBorrowGen=2)
    p3(rows,"beam_derived",reason="reflected_birth",**edge)
    p3(rows,"beam_mesh_bind",beamInstance=-73,beamBorrowGen=2,meshWire=123,part=4,partRole="child",renderer=-901)
    p3(rows,"beam_derived",before="owner_quiet",reason="destroying",**edge)
    copy_sample(rows,"client",extra,main["frame"],key=123,part=4,renderer=-902)
    fire = next(r["payload"] for r in rows["client"] if r["type"] == "shot_census" and r["payload"].get("phase") == "fire")
    fire.update(mesh79=3,drawable=3)
    return rows, fire


def reflection_leg(damage="none"):
    rows,_,projection = leg()
    root_view(rows)
    own = dict(parentInstance=-71,parentBorrowGen=1,childInstance=-73,childBorrowGen=2)
    if damage in ("both_ops","wrong_op"): own["operationId"] = 13
    if damage != "no_source":
        p3(rows,"beam_derived",reason="reflected_birth",**own)
        p3(rows,"beam_derived",before="owner_quiet",reason="destroying",**own)
    if damage == "ambiguous":
        other = dict(own,childInstance=-74,childBorrowGen=3)
        p3(rows,"beam_derived",reason="reflected_birth",**other)
        p3(rows,"beam_derived",before="owner_quiet",reason="destroying",**other)
    frame = projection["frame"]
    obs = dict(parentInstance=-11,parentBorrowGen=7,childInstance=-18,childBorrowGen=9,
               operationId=13 if damage != "wrong_op" else 14)
    def emit(typ,**p):
        side = "host" if damage == "wrong_side" and typ == "shadow_beam_derived" else "client"
        r = add(rows,side,"gun_stop" if side == "host" else "tail_begin",typ,**p)
        r["frame"] = frame
        if typ == "shadow_beam_derived":
            r["payload"] = dict(p,event=typ,frame=frame,case="wrong" if damage=="wrong_case" else "gun_10_host",
                                slot=1 if damage=="wrong_slot" else 0,floor=r["floor"],
                                room="wrong" if damage=="wrong_room" else r["room"])
            if damage=="wrong_end" and p["reason"]=="destroying": r["payload"]["operationId"] += 1
        return r
    rows["client"].remove(next(r for r in rows["client"] if r["type"]=="shot_view"
                               and r["payload"]["instance"]==-11))
    parent_hit = next(p for p in ps(rows,"client","client_sync_witness") if p["route"]=="shadow_beam")
    # Ordinary receiver witnesses carry entity/visual, not source generations or tokens.
    next(r for r in rows["client"] if r["payload"] is parent_hit)["frame"] = frame
    if damage != "no_peer": emit("shadow_beam_derived",reason="reflected_birth",**obs)
    emit("client_sync_witness",route="shadow_beam",entityId=-18,visualId=-502,version=2,remoteSlot=0,
         pickupObjectId=10)
    for inst,gen,rend in ((-11,7,-501),(-18,9,-502)):
        r=emit("shot_view",instance=inst,object=-100 if inst==-11 else -118,borrowGen=gen,renderer=rend,drawing=True,phase="fire")
        r["payload"]["kind"]="BasicBeamController"
        if inst==-18:
            if damage=="generation": r["payload"]["borrowGen"]=8
            if damage=="wrong_renderer": r["payload"]["renderer"]=-599
            if damage=="wrong_frame": r["frame"]+=1
            if damage=="duplicate": copy_sample(rows,"client",r,r["frame"])
    if damage not in ("no_peer","no_end"): emit("shadow_beam_derived",reason="destroying",**obs)
    return rows


def takeover_leg(actor="host", two=False):
    """Role-local identities differ; only the registered mesh wire/part crosses endpoints."""
    rows = gun_rows(actor, births=0, hits=0, provenance=False)
    peer = "client" if actor == "host" else "host"
    slot, tag = int(actor == "client"), "gun_10_" + actor
    for stream in rows.values():
        for row in stream: row["frame"] *= 100
    def emit(role, before, t, frame, **p):
        row = add(rows, role, before, t, **p)
        row["payload"].update(caseId=tag)
        row["frame"] = frame
        return row
    n = 2 if two else 1
    for t in ("gun_stop","owner_quiet"):
        ps(rows,actor,t)[0].update(beamBirths=n,beamCount=n)
    for j in range(n):
        i, w, typ = -71-j, 99+2*j, ("ReverseBeamController","RaidenBeamController")[j]
        emit(actor,"gun_stop","beam_enter",686,instance=i)
        v = emit(actor,"gun_stop","shot_view",689,instance=i,object=i-80,borrowGen=16+j,
                 renderer=i-200,drawing=True,phase="fire")
        v["payload"]["kind"]=typ
        for wire,role,impact in ((w,"main",False),(w+1,"extra",True)):
            r=emit(actor,"gun_stop","beam_mesh_bind",690,event="beam_mesh_bind",case=tag,slot=slot,
                   beamInstance=i,beamBorrowGen=16+j,meshWire=wire,part=0,partRole=role,
                   renderer=-400-2*j-int(impact),isImpactRenderer=impact)
            r["payload"]["frame"]=690
            if not impact: v["payload"]["renderer"]=r["payload"]["renderer"]
        emit(actor,"owner_quiet","beam_leave",1030,instance=i)
    frame0=700
    census=next(r for r in rows[peer] if r["type"]=="shot_census" and r["payload"]["phase"]=="fire")
    census["payload"].update(alive=n,shadow=0,drawable=n*2,mesh79=n)
    for stage in (0,1):
        at=frame0+stage*10
        if stage:
            r=emit(peer,"tail_begin","shot_census",at)
            r["payload"].update(census["payload"],alive=2*n,drawable=2*n,mesh79=2*n)
        for j in range(n):
            w,inst,ren=99+2*j,-100-j,-500-j
            typ=("ReverseBeamController","RaidenBeamController")[j]
            def hit(route,id_,vis,**p):
                return emit(peer,"tail_begin","client_sync_witness",at,version=2,remoteSlot=slot,
                            pickupObjectId=10,route=route,entityId=id_,visualId=vis,**p)
            root=dict(beamInstance=inst,borrowGen=7+j,operationId=13+j,isImpactRenderer=False,isChildRenderer=False)
            if not stage: hit("shadow_beam",inst,ren,**root)
            r=emit(peer,"tail_begin","shot_view",at,instance=inst,object=inst-100,renderer=ren,
                   drawing=not stage,phase="fire",**root)
            r["payload"]["kind"]=typ
            if stage: hit("mesh79_primary",w,-800-j*2,primary=True)
            for wire,primary in ((w,True),(w+1,False)):
                if not stage and primary: continue
                emit(peer,"tail_begin","mesh_view",at,key=wire,ownerSlot=slot,part=0,primary=primary,
                     phase="fire",vertices=8,renderer=-800-j*2-int(not primary),drawing=True)
    for j in range(n):
        for w in (99+2*j,100+2*j): emit(peer,"tail_begin","mesh_end",740,wire=w,ownerSlot=slot)
    return rows, peer


class BeamDedup(unittest.TestCase):
    def grade(self, rows):
        return grade_projectile_tail(rows, 10, "host")
    def test_takeover_lifecycle_per_root_and_early_impact(self):
        for actor in ("client","host"):
            for two in (False,True):
                rows,peer=takeover_leg(actor,two)
                z=grade_projectile_tail(rows,10,actor)
                self.assertEqual("GREEN",z["status"],z["issues"])
                self.assertEqual(1+two,len(z["witness"]["beamTakeovers"]))
                self.assertEqual(1+two,z["witness"]["conservation"]["remoteBeams"])

    def test_takeover_does_not_order_pair_indistinguishable_roots(self):
        for actor in ("host","client"):
            rows, peer = takeover_leg(actor, two=True)
            for stream in rows.values():
                for r in stream:
                    if r["type"] == "shot_view":
                        r["payload"]["kind"] = "ReverseBeamController"
            z = grade_projectile_tail(rows,10,actor)
            self.assertEqual("RED", z["status"])
            self.assertEqual({},z["witness"]["beamTakeovers"])

    def test_native_primary_may_restore_after_wire_end(self):
        for actor in ("host","client"):
            rows, peer = takeover_leg(actor)
            stream = rows[peer]
            original = next(r for r in stream if r["type"]=="shot_view" and r["frame"]==700)
            census = next(r for r in stream if r["type"]=="shot_census" and r["payload"].get("phase")=="fire")
            for src in (original, census):
                r=add(rows,peer,"tail_begin",src["type"])
                r["payload"].update(src["payload"],phase="drain"); r["frame"]=750
                if r["type"]=="shot_census": r["payload"].update(mesh79=0,drawable=1,alive=1,epoch=1)
            z=grade_projectile_tail(rows,10,actor)
            self.assertEqual("GREEN",z["status"],z["issues"])

    def test_takeover_physical_renderer_roles_are_consistent_per_sample(self):
        for actor in ("host", "client"):
            for mode in ("independent", "mesh_uses_body", "impact_uses_body", "impact_state", "same_renderer_two_roots"):
                with self.subTest(actor=actor, mode=mode):
                    rows, peer = takeover_leg(actor, two=mode == "same_renderer_two_roots")
                    stream = rows[peer]
                    if mode == "same_renderer_two_roots":
                        for r in stream:
                            p = r["payload"]
                            if r["type"] == "shot_view" and p["instance"] == -101:
                                p["renderer"] = -500
                            if p.get("route") == "shadow_beam" and p["entityId"] == -101:
                                p["visualId"] = -500
                    else:
                        extra = [r for r in stream if r["type"] == "mesh_view" and r["payload"]["key"] == 100]
                        if mode == "mesh_uses_body":
                            for r in extra: r["payload"]["renderer"] = -500
                        else:
                            body = next(r for r in stream if r["type"] == "shot_view" and r["frame"] == 710)
                            ren = {"independent": -955, "impact_uses_body": -500, "impact_state": -801}[mode]
                            copy_sample(rows, peer, body, 710, before="tail_begin", renderer=ren,
                                        isChildRenderer=True, isImpactRenderer=True, drawing=mode != "impact_state")
                            if mode != "impact_state":
                                stream.remove(extra[-1])
                                next(r for r in stream if r["type"] == "shot_census" and r["frame"] == 710)["payload"]["mesh79"] = 1
                    z = grade_projectile_tail(rows, 10, actor)
                    self.assertEqual("GREEN" if mode == "independent" else "RED", z["status"], z["issues"])
                    if mode != "independent":
                        self.assertIn("CONFLICTING_BEAM_RENDERER", str(z["issues"]))
                        self.assertEqual({}, z["witness"]["beamTakeovers"])

    def test_takeover_same_frame_restore_requires_post_end_seq(self):
        for actor in ("host", "client"):
            for takeover_frame, after in ((710, True), (710, False), (740, True), (740, False)):
                with self.subTest(actor=actor, after=after, takeover_frame=takeover_frame):
                    rows, peer = takeover_leg(actor)
                    stream = rows[peer]
                    # When the two samples share a frame, fire still precedes drain in this journal.
                    for r in stream:
                        if r["frame"] == 710:
                            r["frame"] = takeover_frame
                    hidden = next(r for r in stream if r["type"] == "shot_view" and r["frame"] == takeover_frame)
                    wire_main = next(r for r in stream if r["type"] == "mesh_view" and r["payload"]["key"] == 99)
                    self.assertEqual((12, False, 14, True), (hidden["seq"], hidden["payload"]["drawing"],
                                                             wire_main["seq"], wire_main["payload"]["drawing"]))
                    body = next(r for r in stream if r["type"] == "shot_view" and r["frame"] == 700)
                    restored = copy_sample(rows, peer, body, 740, before="tail_begin", phase="drain")
                    census = next(r for r in stream if r["type"] == "shot_census" and r["frame"] == 700)
                    copy_sample(rows, peer, census, 740, before="tail_begin", phase="drain", mesh79=0, drawable=1, alive=1, epoch=1)
                    end = next(r for r in stream if r["type"] == "mesh_end" and r["payload"]["wire"] == 99)
                    if not after:
                        i, j = stream.index(end), stream.index(restored)
                        stream[i], stream[j] = stream[j], stream[i]
                        for seq, r in enumerate(stream, 1): r["seq"] = seq
                    self.assertEqual((18, 16) if after else (16, 18), (restored["seq"], end["seq"]))
                    z = grade_projectile_tail(rows, 10, actor)
                    self.assertEqual("GREEN" if after else "RED", z["status"], z["issues"])
                    self.assertEqual({-100: 99} if after else {}, z["witness"]["beamTakeovers"])
                    if not after: self.assertIn("BEAM_RESTORE_BEFORE_END", str(z["issues"]))

    def test_takeover_never_infers_missing_identity_visibility_or_terminal(self):
        for actor in ("host","client"):
            for fault in ("no_hidden","dual_main","no_initial","scope","op","gen","wrongwire","wrongpart",
                          "impact_main","double_impact","missing_end","after_end","phase","frame","two_hidden",
                          "no_shadow_hit","inconsistent_source_role","peer_crossroot","residual","orphan_extra"):
                with self.subTest(actor=actor,fault=fault):
                    rows,peer=takeover_leg(actor,fault=="two_hidden")
                    stream=rows[peer]
                    body=next(r for r in stream if r["type"]=="shot_view" and r["frame"]==710)
                    native=next(r for r in stream if r["type"]=="shot_view" and r["frame"]==700)
                    mesh=next(r for r in stream if r["type"]=="mesh_view" and r["payload"].get("primary"))
                    if fault=="no_hidden": stream.remove(body)
                    if fault=="dual_main": body["payload"]["drawing"]=True
                    if fault=="no_initial": native["payload"]["drawing"]=False
                    if fault=="orphan_extra": stream.remove(native)
                    if fault=="no_shadow_hit": stream.remove(next(r for r in stream if r["type"]=="client_sync_witness"
                                                                  and r["payload"].get("route")=="shadow_beam"))
                    if fault=="peer_crossroot": mesh["payload"]["beamInstance"]=-3489
                    if fault=="residual":
                        next(p for p in ps(rows,peer,"shot_census") if p.get("phase")=="final")["alive"]=1
                    if fault=="inconsistent_source_role":
                        next(p for p in ps(rows,actor,"beam_mesh_bind") if p["partRole"]=="main")["isImpactRenderer"]=True
                    if fault=="scope": mesh["payload"]["ownerSlot"]=9
                    if fault=="op": body["payload"]["operationId"]+=1
                    if fault=="gen": body["payload"]["borrowGen"]+=1
                    if fault=="wrongwire": mesh["payload"]["key"]+=35
                    if fault=="wrongpart": mesh["payload"]["part"]+=1
                    if fault=="impact_main": mesh["payload"]["primary"]=False
                    if fault=="double_impact":
                        r=add(rows,peer,"tail_begin","shot_view")
                        r["frame"]=710
                        r["payload"].update(body["payload"],drawing=True,renderer=-965,isImpactRenderer=True,isChildRenderer=True)
                    if fault=="missing_end": stream.remove(next(r for r in stream if r["type"]=="mesh_end"))
                    if fault=="after_end":
                        r=add(rows,peer,"tail_begin","mesh_view")
                        r["frame"]=750; r["payload"].update(mesh["payload"])
                    if fault=="phase": body["payload"]["phase"]="drain"
                    if fault=="frame": body["frame"]+=1
                    if fault=="two_hidden": stream.remove(mesh)
                    z=grade_projectile_tail(rows,10,actor)
                    self.assertNotEqual("GREEN",z["status"],(fault,z["witness"]))

    def test_verified_beam_types_and_optional_impact_flag(self):
        for kind, marker, ok in (("RaidenBeamController",None,True),("ReverseBeamController",None,True),
                ("SomeNativeSubclass",True,True),("FakeBeamController",None,False),("Projectile",True,False)):
            rows, _, _ = bound_leg()
            root = next(r["payload"] for r in rows["host"] if r["type"] == "shot_view")
            root["kind"] = kind
            if marker is not None: root["isBeamController"] = marker
            self.assertEqual(self.grade(rows)["status"] == "GREEN",ok,kind)
        for value,ok in ((None,True),(True,True),(False,True),(1,False),("yes",False)):
            rows,_,_ = bound_leg()
            bind = ps(rows,"host","beam_mesh_bind")[1]
            bind["isImpactRenderer"] = value
            self.assertEqual(self.grade(rows)["status"] == "GREEN",ok)
            if ok:
                fire = next(p for p in ps(rows,"client","shot_census") if p["phase"]=="fire")
                fire["mesh79"] += 1
                self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS",str(self.grade(rows)["issues"]))
        rows,_,_ = bound_leg()
        bind = next(r for r in rows["host"] if r["type"]=="beam_mesh_bind")
        copy_sample(rows,"host",bind,bind["frame"])
        self.assertIn("CONFLICTING_BEAM_PART",str(self.grade(rows)["issues"]))

    def test_receiver_beam_type_cannot_be_overridden_by_shadow_id(self):
        for kind, marker in (("BasicBeamController",False),("Projectile",True),("NotABeam",None)):
            rows,_,_ = shared_draw()
            view = next(p for p in ps(rows,"client","shot_view") if p["instance"] == -11)
            view["kind"] = kind
            if marker is not None: view["isBeamController"] = marker
            self.assertEqual("RED",self.grade(rows)["status"])

    def test_standalone_shadow_hit_cannot_override_its_actual_component(self):
        rows,fire,_ = leg()
        rows["client"] = [r for r in rows["client"]
                          if r["payload"].get("route") != "shadow_projectile"
                          and r["payload"].get("instance") != -12]
        fire["shadow"] = 0
        self.assertEqual("GREEN",self.grade(rows)["status"])
        view, = ps(rows,"client","shot_view")
        view["isBeamController"] = False
        self.assertIn("INVALID_BEAM_TYPE",str(self.grade(rows)["issues"]))

    def test_impact_metadata_is_typed_on_every_receiver_input(self):
        for typ in ("shot_view","shadow_beam","client_sync_witness","beam_mesh_bind"):
            for value in ("false",0,1,True,False,None):
                rows,_,_ = bound_leg()
                if typ == "shadow_beam": p = add(rows,"client","tail_begin",typ)["payload"]
                else: p = ps(rows,"host" if typ=="beam_mesh_bind" else "client",typ)[0]
                p["isImpactRenderer"] = value
                self.assertEqual(self.grade(rows)["status"]=="GREEN",value is None or type(value) is bool,(typ,value))

    def test_probe_census_uses_exact_native_frame(self):
        for delta in (-1,0,1):
            rows,fire,projection = leg()
            row = next(r for r in rows["client"] if r["payload"] is fire)
            fire["nativeFrame"] = projection["frame"] + delta
            row["frame"] = projection["frame"] - 1
            self.assertEqual(self.grade(rows)["status"] == "GREEN",delta == 0)
        rows,fire,_ = leg()
        fire["nativeFrame"] = True
        self.assertIn("INVALID_CENSUS_NATIVE_FRAME",str(self.grade(rows)["issues"]))

    def test_shadow_reflection_real_schema_and_local_lifetimes(self):
        for damage in ("none","both_ops","no_source","wrong_side","wrong_case","wrong_slot","wrong_room",
                       "wrong_end","ambiguous","no_peer","wrong_op","generation","no_end","wrong_frame","duplicate","wrong_renderer"):
            rows = reflection_leg(damage)
            result=self.grade(rows)
            if damage in ("none","both_ops"): self.assertEqual("GREEN",result["status"],result["issues"])
            else: self.assertIn("BEAM_PART_RECEIVER_UNPROVEN",str(result["issues"]),damage)

    def test_shadow_factory_event_and_frame_must_be_present_and_exact(self):
        for index in (0, 1):
            for key, values in (("event", (None, False, "beam_derived")),
                                ("frame", (None, True, -1, "1", 1.0))):
                for missing, value in [(True, None)] + [(False, v) for v in values]:
                    with self.subTest(index=index, key=key, missing=missing, value=value):
                        rows = reflection_leg()
                        p = ps(rows, "client", "shadow_beam_derived")[index]
                        if missing: del p[key]
                        else: p[key] = value
                        z = self.grade(rows)
                        self.assertEqual("RED", z["status"])
                        self.assertIn("BEAM_PART_RECEIVER_UNPROVEN", str(z["issues"]))

    def test_shadow_actual_evidence_must_agree_with_local_factory(self):
        edge = dict(parentInstance=-11, parentBorrowGen=7, childInstance=-18, childBorrowGen=9)
        for typ, primary in (("shot_view","instance"), ("client_sync_witness","entityId")):
            for inst, gen in ((-11, 7), (-18, 9)):
                claims = dict(edge, instance=inst, beamInstance=inst, entityId=inst,
                              borrowGen=gen, beamBorrowGen=gen, operationId=13)
                for field in [None] + list(claims):
                    with self.subTest(typ=typ, inst=inst, field=field):
                        rows = reflection_leg()
                        p = next(p for p in ps(rows,"client",typ) if p.get(primary) == inst)
                        p.update(claims)
                        if field: p[field] += 1
                        z = self.grade(rows)
                        if field:
                            self.assertEqual("RED", z["status"], z["issues"])
                            self.assertIn("BEAM_PART_RECEIVER_UNPROVEN", str(z["issues"]))
                        else: self.assertEqual("GREEN", z["status"], z["issues"])

    def test_shadow_contradictory_extra_row_is_not_hidden_by_its_primary_id(self):
        for typ, primary in (("shot_view","instance"), ("client_sync_witness","entityId")):
            for refs in (dict(beamInstance=-18), dict(parentInstance=-11,childInstance=-18)):
                with self.subTest(typ=typ, refs=refs):
                    rows = reflection_leg()
                    stream = rows["client"]
                    i = next(i for i, r in enumerate(stream) if r["type"] == typ and r["payload"].get(primary) == -18)
                    source = stream[i]
                    stream.insert(i+1, dict(source, payload=dict(source["payload"], **{primary:-190, **refs})))
                    for seq, r in enumerate(stream, 1): r["seq"] = seq
                    z = self.grade(rows)
                    self.assertEqual("RED", z["status"])
                    self.assertIn("BEAM_PART_RECEIVER_UNPROVEN", str(z["issues"]))

    def test_shadow_known_child_borrow_cannot_be_disowned_by_an_extra_draw(self):
        for named_child in (False, True):
            with self.subTest(named_child=named_child):
                rows = reflection_leg()
                stream = rows["client"]
                i = next(i for i, r in enumerate(stream) if r["type"] == "shot_view" and r["payload"]["instance"] == -18)
                view = stream[i]
                p = view["payload"]
                p.update(parentInstance=-11, parentBorrowGen=7)
                if named_child: p.update(childInstance=-18, childBorrowGen=9)
                self.assertEqual("GREEN", self.grade(rows)["status"])
                extra = dict(p, parentInstance=-190, parentBorrowGen=70)
                if named_child: extra["instance"] = -191
                stream.insert(i+1, dict(view, payload=extra))
                for seq, row in enumerate(stream, 1): row["seq"] = seq
                z = self.grade(rows)
                self.assertEqual("RED", z["status"])
                self.assertIn("BEAM_PART_RECEIVER_UNPROVEN", str(z["issues"]))

    def test_shadow_same_frame_parent_operation_before_birth_and_after_retirement(self):
        for reason in ("reflected_birth", "destroying"):
            for operation in (None, 13, 14):
                with self.subTest(reason=reason, operation=operation):
                    rows = reflection_leg()
                    stream = rows["client"]
                    i = next(i for i, r in enumerate(stream) if r["type"] == "shadow_beam_derived" and r["payload"]["reason"] == reason)
                    view = next(r for r in stream if r["type"] == "shot_view" and r["payload"]["instance"] == -11)
                    p = dict(view["payload"])
                    if operation is not None: p["operationId"] = operation
                    stream.insert(i + (reason == "destroying"), dict(view, frame=stream[i]["frame"], payload=p))
                    for seq, row in enumerate(stream, 1): row["seq"] = seq
                    z = self.grade(rows)
                    self.assertEqual("RED" if operation == 14 else "GREEN", z["status"], z["issues"])
                    if operation == 14:
                        self.assertIn("BEAM_PART_RECEIVER_UNPROVEN", str(z["issues"]))

    def test_shadow_factory_frame_is_a_native_int_even_if_envelope_agrees(self):
        rows = reflection_leg()
        end = next(r for r in rows["client"] if r["type"] == "shadow_beam_derived" and r["payload"]["reason"] == "destroying")
        end["frame"] = end["payload"]["frame"] = 2**31
        z = self.grade(rows)
        self.assertEqual("RED", z["status"])
        self.assertIn("BEAM_PART_RECEIVER_UNPROVEN", str(z["issues"]))

    def test_shadow_draw_operation_is_frozen_even_without_receiver_factory_op(self):
        for source_op in (False, True):
            rows = reflection_leg("both_ops" if source_op else "none")
            for p in ps(rows,"client","shadow_beam_derived"): del p["operationId"]
            draws = [p for p in ps(rows,"client","shot_view") if p["instance"] in (-11,-18)]
            for p in draws: p["operationId"] = 13
            self.assertEqual("GREEN", self.grade(rows)["status"])
            draws[-1]["operationId"] = 14
            self.assertEqual("RED", self.grade(rows)["status"])

    def test_derived_beam_requires_root_scope_generation_and_retirement(self):
        for damage in ("none", "room", "generation", "orphan", "leave", "no_root_gen", "wrong_root_gen",
                       "conflicting_views", "missing_source_bind", "missing_child_draw"):
            rows, _, projection = leg()
            root = root_view(rows)
            if damage == "no_root_gen": del root["payload"]["borrowGen"]
            if damage == "wrong_root_gen": root["payload"]["borrowGen"] = 43
            if damage == "conflicting_views": copy_sample(rows, "host", root, root["frame"], borrowGen=43)
            edge = dict(parentInstance=-71, parentBorrowGen=1, childInstance=-73, childBorrowGen=2)
            child = p3(rows, "beam_derived", reason="subbeam_birth", **edge)
            if damage != "leave":
                p3(rows, "beam_derived", before="owner_quiet", reason="destroying", **edge)
            if damage != "missing_source_bind":
                p3(rows, "beam_mesh_bind", beamInstance=-73, beamBorrowGen=2, meshWire=123, part=4,
                   partRole="child", renderer=-901)
            if damage != "missing_child_draw":
                add(rows, "client", "tail_begin", "mesh_view", key=123, part=4, phase="fire", ownerSlot=0,
                    primary=False, renderer=-902, vertices=6, drawing=True)["frame"] = projection["frame"]
            if damage in ("missing_source_bind", "missing_child_draw"):
                # An unrelated peer beam restores exactly the expected *count*.
                add(rows, "client", "tail_begin", "client_sync_witness", route="shadow_beam", entityId=-18,
                    visualId=-502, version=2, remoteSlot=0, pickupObjectId=10)
            if damage == "room": child["payload"]["room"] = "wrong"
            if damage == "generation": del child["payload"]["childBorrowGen"]
            if damage == "orphan": child["payload"]["parentBorrowGen"] = 99
            z = self.grade(rows)
            self.assertEqual(z["status"] == "GREEN", damage == "none", z["issues"])
            if damage != "none":
                self.assertEqual("RED", z["status"])
                code = ("BEAM_PART_RECEIVER_UNPROVEN" if damage in ("missing_source_bind", "missing_child_draw")
                        else "INVALID_DERIVED_BEAM")
                self.assertIn(code, str(z["issues"]))

    def grade_root_view_at(self, anchor_type, *, after=False):
        rows, _ = bound_child_leg()
        host = rows["host"]
        view, = (r for r in host if r["type"] == "shot_view")
        anchor = next(r for r in host if r["type"] == anchor_type)
        host.remove(view)
        host.insert(host.index(anchor) + int(after), view)
        view["frame"] = anchor["frame"]
        for seq, row in enumerate(host, 1):
            row["seq"] = seq
        return self.grade(rows)

    def test_root_view_same_frame_before_enter_is_not_evidence(self):
        z = self.grade_root_view_at("beam_enter")
        self.assertEqual("RED", z["status"], z["issues"])
        self.assertIn("INVALID_DERIVED_BEAM", str(z["issues"]))
        self.assertFalse(z["witness"].get("verifiedDerivedBeams"))

    def test_root_view_same_frame_after_leave_is_not_evidence(self):
        z = self.grade_root_view_at("beam_leave", after=True)
        self.assertEqual("RED", z["status"], z["issues"])
        self.assertIn("INVALID_DERIVED_BEAM", str(z["issues"]))
        self.assertFalse(z["witness"].get("verifiedDerivedBeams"))

    def test_root_view_after_bind_inside_same_frame_boundary_is_evidence(self):
        # gun_stop shares the enter frame and follows all bindings; beam_leave is the other edge.
        for anchor in ("gun_stop", "beam_leave"):
            with self.subTest(anchor=anchor):
                z = self.grade_root_view_at(anchor)
                self.assertEqual("GREEN", z["status"], z["issues"])
                self.assertEqual([(-73, 2)], z["witness"]["verifiedDerivedBeams"])

    def test_exact_same_frame_draw_is_not_set_deduplicated(self):
        for which in (1, 2):
            rows, *views = bound_leg()
            view = views[which-1]
            copy_sample(rows, "client", view, view["frame"])
            z = self.grade(rows)
            self.assertEqual("RED", z["status"])
            self.assertIn("CONFLICTING_BEAM_PART_DRAW", str(z["issues"]))

    def test_source_verified_receiver_component_and_draw(self):
        rows, main, extra = bound_leg()
        z = self.grade(rows)
        self.assertEqual("GREEN", z["status"], z["issues"])
        self.assertEqual(1, z["witness"]["conservation"]["remoteEntities"])
        fire = next(x["payload"] for x in rows["client"] if x["type"] == "shot_census"
                    and x["payload"].get("phase") == "fire")
        fire["mesh79"] += 1
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(self.grade(rows)["issues"]))

    def test_unbound_or_orphan_or_missing_receiver_does_not_group(self):
        for damage in ("source", "receiver", "renderer", "geometry", "conflict", "root", "wrongpart"):
            with self.subTest(damage=damage):
                rows, main, extra = bound_leg()
                b = next(x for x in rows["host"] if x["type"] == "beam_mesh_bind"
                         and x["payload"]["partRole"] == "extra")
                if damage == "source": rows["host"].remove(b)
                if damage == "receiver": rows["client"].remove(extra)
                if damage == "geometry": extra["payload"]["vertices"] = 0
                if damage == "renderer": extra["payload"].pop("renderer")
                if damage == "conflict": b["payload"]["renderer"] = -270
                if damage == "root": b["payload"]["beamInstance"] = -72
                if damage == "wrongpart": extra["payload"]["part"] = 2
                self.assertEqual("RED", self.grade(rows)["status"])

    def test_nonprimary_child_is_one_distinct_derived_entity(self):
        rows, fire = bound_child_leg()
        z = self.grade(rows)
        self.assertEqual("GREEN",z["status"],z["issues"])
        self.assertEqual((2,2),tuple(z["witness"]["conservation"][k] for k in ("remoteBeams","remoteEntities")))
        fire["mesh79"] += 1
        self.assertEqual("RED",self.grade(rows)["status"])

    def test_concurrent_and_cross_frame_draw_divergence(self):
        for damage in ("duplicate", "fork", "orphan_frame"):
            rows, main, extra = bound_leg()
            frame = main["frame"] + (damage != "duplicate")
            if damage == "fork":
                copy_sample(rows, "client", main, frame)
            copy_sample(rows, "client", extra, frame,
                        renderer=extra["payload"]["renderer"] if damage == "orphan_frame" else -888)
            z = self.grade(rows)
            self.assertEqual("RED", z["status"], z["issues"])
            self.assertGreater(z["witness"]["conservation"]["remoteEntities"], 1)
    def test_same_native_gameobject(self):
        rows, _, _ = leg(native_birth=True)
        result = self.grade(rows)
        self.assertEqual(result["status"], "GREEN", result["issues"])
        c = result["witness"]["conservation"]
        self.assertEqual((1, 1, 1), (c["ownerBeamAliases"], c["remoteBeamAliases"], c["remoteEntities"]))
    def test_paired_fire_then_projectile_only_drain(self):
        for change in ({}, {"object": -909}, {"renderer": -888}, {"borrowGen": 2}):
            with self.subTest(change=change):
                rows, fire, projectile = leg()
                projectile["payload"]["borrowGen"] = 1
                frame = projectile["frame"] + 3
                copy_sample(rows, "client", projectile, frame, phase="drain", **change)
                census = next(r for r in rows["client"] if r["payload"] is fire)
                copy_sample(rows, "client", census, frame, phase="drain", epoch=1)
                out = self.grade(rows)
                self.assertEqual(2 if change else 1, out["witness"]["conservation"]["remoteEntities"])
                self.assertEqual("RED" if change else "GREEN", out["status"], out["issues"])

    def test_l5_legacy_operation_fork_fails_even_without_any_alias_stamp(self):
        rows, _, proj = leg()
        for q in ps(rows, "client", "shot_view"):
            q.update(borrowGen=4, operationId=8 if q["kind"] == "Projectile" else 7)
        out = self.grade(rows)
        self.assertEqual("RED", out["status"], out["issues"])
        self.assertEqual(0, out["witness"]["conservation"]["remoteBeamAliases"])

    def test_l5_two_baseline_impacts_cannot_alias_with_or_without_drain(self):
        for drain in (False, True):
            rows, fire, proj = leg()
            beam = next(r for r in rows["client"] if r["type"]=="shot_view" and r["payload"]["instance"]==-11)
            for row in (beam, proj):
                row["payload"].update(aliasBeam=-11, aliasShot=-12, aliasGen=4, aliasOp=7, aliasRole="root")
                for rid in (-602, -603):
                    copy_sample(rows,"client",row,row["frame"],renderer=rid,aliasRole="impact")
            if drain:
                frame = proj["frame"] + 3
                copy_sample(rows,"client",proj,frame,phase="drain",retiredRenderers=[-602,-603])
                census = next(r for r in rows["client"] if r["payload"] is fire)
                copy_sample(rows,"client",census,frame,phase="drain",epoch=1)
            result = self.grade(rows)
            self.assertEqual("RED", result["status"], result["issues"])
            self.assertEqual(0, result["witness"]["conservation"]["remoteBeamAliases"])

    def test_l5_retired_child_requires_frozen_parent_and_physical_retirement(self):
        for change in ("subset","new-impact","outside","live","wrong-gen","wrong-op","no-root","second-impact"):
            with self.subTest(change=change):
                rows,fire,proj=leg()
                beam=next(r for r in rows["client"] if r["type"]=="shot_view" and r["payload"]["instance"]==-11)
                stamp=dict(aliasBeam=-11,aliasShot=-12,aliasGen=4,aliasOp=7,retiredRenderers=[])
                for source in (beam,proj):
                    source["payload"].update(stamp,aliasRole="root")
                    copy_sample(rows,"client",source,proj["frame"],renderer=-602,aliasRole="impact")
                census=next(r for r in rows["client"] if r["payload"] is fire)
                frame=proj["frame"]+3
                last=copy_sample(rows,"client",proj,frame,phase="drain",retiredRenderers=[] if change=="live" else [-602])
                if change in ("wrong-gen","wrong-op","no-root"):last["payload"].update(
                    {"wrong-gen":{"aliasGen":5},"wrong-op":{"aliasOp":8},"no-root":{"aliasRole":""}}[change])
                if change in ("new-impact","outside","second-impact"):
                    copy_sample(rows,"client",last,frame,renderer=-604,aliasRole="" if change=="outside" else "impact")
                    if change=="second-impact":copy_sample(rows,"client",last,frame,renderer=-605,aliasRole="impact")
                copy_sample(rows,"client",census,frame,phase="drain",epoch=1)
                out=self.grade(rows)
                self.assertEqual("GREEN" if change in ("subset","new-impact") else "RED",out["status"],out["issues"])

    def test_l5_paired_drain_must_prove_physical_transition_from_fire(self):
        for case in ("unchanged", "retired", "new-impact", "missing-retirement",
                     "ordinary-child", "new-root", "swapped-roles", "one-retired", "misreported-root"):
            with self.subTest(case=case):
                rows, fire, shot = leg()
                beam = next(r for r in rows["client"] if r["type"] == "shot_view"
                            and r["payload"]["instance"] == -11)
                stamp = dict(aliasBeam=-11, aliasShot=-12, aliasGen=4, aliasOp=7,
                             borrowGen=4, operationId=7, retiredRenderers=[])
                frame = shot["frame"] + 3
                for source in (beam, shot):
                    source["payload"].update(stamp, aliasRole="root")
                    copy_sample(rows, "client", source, shot["frame"], renderer=-602, aliasRole="impact")
                    retired = [] if case in ("unchanged", "missing-retirement", "swapped-roles", "misreported-root") else [-602]
                    if case == "one-retired" and source is beam:
                        retired = []
                    after = copy_sample(rows, "client", source, frame, phase="drain",
                                        renderer=-700 if case == "new-root" else -501,
                                        aliasRole="impact" if case == "swapped-roles" else "root",
                                        retiredRenderers=retired)
                    if case in ("unchanged", "swapped-roles", "misreported-root"):
                        copy_sample(rows, "client", after, frame, renderer=-602,
                                    aliasRole="root" if case == "swapped-roles" else "impact")
                    if case == "misreported-root" and source is beam:
                        after["payload"]["isChildRenderer"] = True
                    if case in ("new-impact", "ordinary-child"):
                        copy_sample(rows, "client", after, frame, renderer=-603,
                                    aliasRole="impact" if case == "new-impact" else "",
                                    isImpactRenderer=case == "new-impact", isChildRenderer=True)
                census = next(r for r in rows["client"] if r["payload"] is fire)
                copy_sample(rows, "client", census, frame, phase="drain", epoch=1)
                out = self.grade(rows)
                ok = case in ("unchanged", "retired", "new-impact")
                c = out["witness"]["conservation"]
                self.assertEqual(("GREEN", 1, 1) if ok else ("RED", 2, 0),
                                 (out["status"], c["remoteEntities"], c["remoteBeamAliases"]), out["issues"])

    def test_l5_latest_paired_fire_is_the_drain_baseline(self):
        for paired in (False, True):
            for retired in ([], [-602]):
                with self.subTest(paired=paired, retired=retired):
                    rows, fire, shot = leg()
                    beam = next(r for r in rows["client"] if r["type"] == "shot_view"
                                and r["payload"]["instance"] == -11)
                    census = next(r for r in rows["client"] if r["payload"] is fire)
                    frame = shot["frame"]
                    for source in (beam, shot):
                        source["payload"].update(aliasBeam=-11, aliasShot=-12, aliasGen=4, aliasOp=7,
                                                 aliasRole="root", retiredRenderers=[])
                        copy_sample(rows, "client", source, frame + 1)
                        copy_sample(rows, "client", source, frame + 1, renderer=-602, aliasRole="impact")
                        if paired or source is shot:
                            copy_sample(rows, "client", source, frame + 2, phase="drain", retiredRenderers=retired)
                    copy_sample(rows, "client", census, frame + 1)
                    copy_sample(rows, "client", census, frame + 2, phase="drain", epoch=1)
                    out = self.grade(rows)
                    self.assertEqual("GREEN" if retired else "RED", out["status"], out["issues"])
                    self.assertEqual(int(bool(retired)), out["witness"]["conservation"]["remoteBeamAliases"])

    def test_l5_all_phases_use_the_previous_physical_sample(self):
        for phase in ("tail", "audit"):
            for mode in ("unchanged", "unchanged-legacy", "retired", "unproved", "unproved-legacy",
                         "ordinary", "swapped", "wrong-parent", "wrong-root"):
                with self.subTest(phase=phase, mode=mode):
                    rows, fire, shot = leg()
                    beam = next(r for r in rows["client"] if r["type"] == "shot_view"
                                and r["payload"]["instance"] == -11)
                    census = next(r for r in rows["client"] if r["payload"] is fire)
                    # First tail census is nonzero, then an uninterrupted run of zeros.
                    tail = next(r for r in rows["client"] if r["type"] == "shot_census"
                                and r["payload"].get("phase") == "tail")
                    tail["payload"].update(alive=1, shadow=1, drawable=1)
                    for src in (beam, shot):
                        src["payload"].update(aliasBeam=-11, aliasShot=-12, aliasGen=4,
                                              aliasOp=7, aliasRole="root", retiredRenderers=[])
                        child = copy_sample(rows, "client", src, shot["frame"], renderer=-602, aliasRole="impact")
                        if src is shot:
                            for r in (src, child):
                                copy_sample(rows, "client", r, shot["frame"]+1, phase="drain")
                        for r in ((src, child) if mode in ("unchanged", "unchanged-legacy", "swapped") else (src,)):
                            q = copy_sample(rows, "client", r, tail["frame"], before="tail_end", phase=phase,
                                            retiredRenderers=[-602] if mode in ("retired", "ordinary") else [])["payload"]
                            if mode in ("unchanged-legacy", "unproved-legacy"):
                                for k in ("aliasBeam","aliasShot","aliasGen","aliasOp","aliasRole","retiredRenderers"):
                                    q.pop(k)
                            if mode == "swapped":
                                q["aliasRole"] = "root" if r is child else "impact"
                            if mode == "wrong-parent":
                                q.update(aliasOp=8, retiredRenderers=[-602])
                            if mode == "wrong-root":
                                q.update(renderer=-701, retiredRenderers=[-501,-602])
                        if mode=="ordinary":
                            copy_sample(rows, "client", src, tail["frame"], before="tail_end", phase=phase,
                                        renderer=-604, aliasRole="", isImpactRenderer=False, isChildRenderer=True,
                                        retiredRenderers=[-602])
                    copy_sample(rows, "client", census, shot["frame"]+1, phase="drain", epoch=1)
                    # Put the frame-9 walks at the first tail census, before
                    # the subsequent clear samples and the final decision.
                    stream = rows["client"]
                    walks = [r for r in stream if r["type"] == "shot_view" and r["frame"] == tail["frame"]]
                    for r in walks:
                        stream.remove(r)
                    offset = stream.index(tail)
                    stream[offset:offset] = walks
                    for seq, r in enumerate(stream, 1):
                        r["seq"] = seq
                    out = self.grade(rows)
                    c = out["witness"]["conservation"]
                    expected = ("GREEN", 1, 1) if mode in ("unchanged","unchanged-legacy","retired") else ("RED",2,0)
                    self.assertEqual(expected,(out["status"],c["remoteEntities"],c["remoteBeamAliases"]),out["issues"])

    def test_l5_fire_after_paired_or_sparse_drain_uses_latest_physical_baseline(self):
        for paired in (True, False):
            for legal in (True, False):
                with self.subTest(paired=paired, legal=legal):
                    rows, fire, shot = leg()
                    beam = next(r for r in rows["client"] if r["type"] == "shot_view" and r["payload"]["instance"] == -11)
                    census = next(r for r in rows["client"] if r["payload"] is fire)
                    for src in (beam, shot):
                        src["payload"].update(aliasBeam=-11,aliasShot=-12,aliasGen=4,aliasOp=7,
                                              aliasRole="root",retiredRenderers=[])
                        if paired or src is shot:
                            d = copy_sample(rows,"client",src,shot["frame"]+1,phase="drain")
                            copy_sample(rows,"client",d,d["frame"],renderer=-603,aliasRole="impact")
                        copy_sample(rows,"client",src,shot["frame"]+2,retiredRenderers=[-603] if legal else [])
                    copy_sample(rows,"client",census,shot["frame"]+1,phase="drain",epoch=1)
                    copy_sample(rows,"client",census,shot["frame"]+2)
                    out = self.grade(rows)
                    c = out["witness"]["conservation"]
                    self.assertEqual(("GREEN",1,1) if legal else ("RED",2,0),
                                     (out["status"],c["remoteEntities"],c["remoteBeamAliases"]),out["issues"])

    def test_l5_same_frame_phases_require_identical_paired_state(self):
        for damage in ("none", "adjacent-control", "retired-reordered", "removed", "retired", "one-retired",
                       "operation", "generation", "root-swap", "drawing", "missing-stamp", "missing-beam"):
            with self.subTest(damage=damage):
                rows, fire, shot = leg()
                stream = rows["client"]
                beam = next(r for r in stream if r["type"] == "shot_view" and r["payload"]["instance"] == -11)
                census = next(r for r in stream if r["payload"] is fire)
                tail = next(r for r in stream if r["type"] == "shot_census" and r["payload"].get("phase") == "tail")
                fr = tail["frame"]
                tail["payload"].update(alive=1, shadow=1, drawable=1)
                for src in (beam, shot):
                    src["payload"].update(aliasBeam=-11, aliasShot=-12, aliasGen=4, aliasOp=7,
                                          aliasRole="root", retiredRenderers=[])
                    copy_sample(rows, "client", src, shot["frame"], renderer=-602, aliasRole="impact")
                for phase in ("drain", "tail"):
                    before = "tail_begin" if phase == "drain" else "tail_end"
                    frame = fr - int(phase == "drain" and damage == "adjacent-control")
                    for src in (beam, shot):
                        if phase == "tail" and damage == "missing-beam" and src is beam:
                            continue
                        for rid, role in ((-501, "root"), (-602, "impact")):
                            later = phase == "tail"
                            if later and damage == "removed" and role == "impact":
                                continue
                            row = copy_sample(rows, "client", src, frame, before=before, phase=phase,
                                              renderer=rid, aliasRole=role)
                            p = row["payload"]
                            if damage == "retired-reordered":
                                p["retiredRenderers"] = [-611, -612] if later else [-612, -611]
                            if later and damage in ("removed", "retired", "one-retired"):
                                if damage != "one-retired" or src is shot:
                                    p["retiredRenderers"] = [-602] if damage == "removed" else [-611]
                            if later and damage == "operation": p["aliasOp"] = 8
                            if later and damage == "generation": p["aliasGen"] = 5
                            if later and damage == "root-swap": p["aliasRole"] = "impact" if role == "root" else "root"
                            if later and damage == "drawing" and role == "impact": p["drawing"] = False
                            if later and damage == "missing-stamp":
                                for key in ("aliasBeam", "aliasShot", "aliasGen", "aliasOp"): p.pop(key)
                    if phase == "drain":
                        copy_sample(rows, "client", census, frame, phase=phase, epoch=1)
                # First live tail sample follows tail_begin and precedes the run of clears.
                walks = [r for r in stream if r["type"] == "shot_view" and r["payload"].get("phase") == "tail"]
                for r in walks: stream.remove(r)
                offset = stream.index(tail)
                stream[offset:offset] = walks
                for seq, r in enumerate(stream, 1): r["seq"] = seq
                out = self.grade(rows)
                c = out["witness"]["conservation"]
                ok = damage in ("none", "adjacent-control", "retired-reordered")
                self.assertEqual(("GREEN", 1, 1) if ok else ("RED", 2, 0),
                                 (out["status"], c["remoteEntities"], c["remoteBeamAliases"]), out["issues"])

    def test_l5_same_frame_whole_walk_sequence_and_tail_boundary(self):
        for damage in ("none", "reversed", "interleaved", "census-crossed", "boundary-late",
                       "seq-view", "seq-census", "seq-boundary", "seq-equal", "seq-backwards",
                       "late-census-stream", "boundary-epoch", "drain-census-first", "tail-census-first",
                       "drain-census-middle", "tail-census-middle", "duplicate-drain", "duplicate-tail",
                       "missing-drain", "missing-tail", "missing-marker", "duplicate-marker", "extra-epoch-marker"):
            with self.subTest(damage=damage):
                rows, fire, shot = leg()
                stream = rows["client"]
                beam = next(r for r in stream if r["type"] == "shot_view" and r["payload"]["instance"] == -11)
                census = next(r for r in stream if r["payload"] is fire)
                mark = next(r for r in stream if r["type"] == "tail_begin")
                tail = next(r for r in stream if r["type"] == "shot_census" and r["payload"].get("phase") == "tail")
                frame = tail["frame"]
                mark["frame"] = frame
                tail["payload"].update(alive=1, shadow=1, drawable=1)
                for src in (shot, beam):
                    src["payload"].update(aliasBeam=-11, aliasShot=-12, aliasGen=4, aliasOp=7,
                                          aliasRole="root", retiredRenderers=[])
                    copy_sample(rows, "client", src, shot["frame"], renderer=-602, aliasRole="impact")
                def views(phase):
                    return [copy_sample(rows, "client", src, frame, phase=phase, renderer=rid, aliasRole=role)
                            for src in (shot, beam) for rid, role in ((-501, "root"), (-602, "impact"))]
                d, t = views("drain"), views("tail")
                dc = copy_sample(rows, "client", census, frame, phase="drain", epoch=1)
                order = d + [dc, mark] + t + [tail]
                if damage == "reversed":
                    order = [mark] + t + [tail] + d + [dc]
                if damage == "interleaved":
                    order = d[:2] + [dc, mark] + t[:2] + d[2:] + t[2:] + [tail]
                if damage == "census-crossed":
                    order = d + [mark] + t + [dc, tail]
                if damage == "boundary-late":
                    order = d + [dc] + t + [mark, tail]
                start = min(stream.index(r) for r in order)
                for r in order:
                    stream.remove(r)
                # All R7 malformed streams are renumbered below: seq is strictly
                # increasing even when a walk ends early, twice, or not at all.
                for phase, views_at, close in (("drain", d, dc), ("tail", t, tail)):
                    if damage in (phase + "-census-first", phase + "-census-middle"):
                        order.remove(close)
                        order.insert(order.index(views_at[0 if damage.endswith("first") else 2]), close)
                    if damage == "duplicate-" + phase:
                        order.insert(order.index(close) + 1, dict(close))
                    if damage == "missing-" + phase:
                        order.remove(close)
                if damage == "missing-marker":
                    order.remove(mark)
                if damage in ("duplicate-marker", "extra-epoch-marker"):
                    other = dict(mark, payload=dict(mark["payload"]))
                    if damage == "extra-epoch-marker":
                        other["payload"]["epoch"] = 2
                    order.insert(order.index(mark) + 1, other)
                stream[start:start] = order
                for i, r in enumerate(stream, 1):
                    r["seq"] = i
                for mode, which in (("seq-view", d[-1]), ("seq-census", dc), ("seq-boundary", mark)):
                    if damage == mode:
                        del which["seq"]
                if damage == "seq-equal":
                    t[0]["seq"] = dc["seq"]
                if damage == "seq-backwards":
                    t[0]["seq"], t[1]["seq"] = t[1]["seq"], t[0]["seq"]
                if damage == "late-census-stream":
                    # Numeric ranges look right, but the drain census actually arrived in the tail walk.
                    stream.remove(dc)
                    stream.insert(stream.index(t[1]), dc)
                if damage == "boundary-epoch":
                    dc["payload"]["epoch"] = 2
                out = self.grade(rows)
                c = out["witness"]["conservation"]
                self.assertEqual(("GREEN", 1, 1) if damage == "none" else ("RED", 2, 0),
                                 (out["status"], c["remoteEntities"], c["remoteBeamAliases"]), out["issues"])

    def test_l5_same_frame_fire_and_drain_cannot_guess_a_conflicting_order(self):
        for mode in ("unchanged", "changed", "conflicting-order"):
            with self.subTest(mode=mode):
                rows, fire, shot = leg()
                stream = rows["client"]
                beam = next(r for r in stream if r["type"] == "shot_view" and r["payload"]["instance"] == -11)
                census = next(r for r in stream if r["payload"] is fire)
                # leg() inserted fire views after its placeholder census. This
                # same-frame positive must reproduce the native closing census.
                stream.remove(census)
                stream.insert(max(stream.index(beam), stream.index(shot)) + 1, census)
                for src in (beam, shot):
                    src["payload"].update(aliasBeam=-11, aliasShot=-12, aliasGen=4, aliasOp=7,
                                          aliasRole="root", retiredRenderers=[])
                    drain = copy_sample(rows, "client", src, shot["frame"], phase="drain",
                                        drawing=mode != "changed")
                    if mode == "conflicting-order" and src is beam:
                        # One component reports drain then fire, the other fire then drain.
                        stream.remove(drain)
                        stream.insert(stream.index(beam), drain)
                copy_sample(rows, "client", census, shot["frame"], phase="drain", epoch=1)
                out = self.grade(rows)
                c = out["witness"]["conservation"]
                self.assertEqual(("GREEN", 1, 1) if mode == "unchanged" else ("RED", 2, 0),
                                 (out["status"], c["remoteEntities"], c["remoteBeamAliases"]), out["issues"])

    def test_invisible_component_is_one_entity_not_a_presentation(self):
        rows, fire, projectile = leg()
        for p in ps(rows, "client", "shot_view"):
            p["drawing"] = False
        fire["drawable"] = 0
        # An unpaired drain observation cannot prove the beam ever drew.
        copy_sample(rows, "client", projectile, projectile["frame"] + 3, phase="drain", drawing=True)
        out = self.grade(rows)
        self.assertEqual(1, out["witness"]["conservation"]["remoteEntities"])
        codes = {i["detail"].split()[0] for i in out["issues"]}
        self.assertIn("BEAM_PRESENTATION_UNPROVEN", codes)
        self.assertNotIn("SHOT_COUNT_MISMATCH", codes)
        self.assertNotIn("REMOTE_PEAK_EXCEEDS_BIRTHS", codes)
        self.assertNotEqual("GREEN", out["status"])

    def test_projectile_witness_cannot_override_component_kind(self):
        for fields in ({"kind": "BasicBeamController"}, {"kind": None}, {"isBeamController": True}):
            with self.subTest(fields=fields):
                rows, _, projectile = leg()
                projectile["payload"].update(fields)
                out = self.grade(rows)
                self.assertEqual(0, out["witness"]["conservation"]["remoteBeamAliases"])
                self.assertEqual(2, out["witness"]["conservation"]["remoteEntities"])
                self.assertEqual("RED", out["status"], out["issues"])

    def test_unpaired_beam_requires_its_own_visible_draw(self):
        for drawing, drawable in ((False, 0), (False, 1), (True, 0), (True, 1)):
            with self.subTest(drawing=drawing, drawable=drawable):
                rows, fire, projectile = leg()
                rows["client"].remove(projectile)
                rows["client"].remove(next(r for r in rows["client"]
                    if r["payload"].get("route") == "shadow_projectile"))
                beam, = ps(rows, "client", "shot_view")
                beam["drawing"] = drawing
                fire.update(shadow=0, drawable=drawable)
                out = self.grade(rows)
                self.assertEqual(1, out["witness"]["conservation"]["remoteEntities"])
                self.assertEqual(bool(drawing and drawable), out["status"] == "GREEN", out["issues"])
                self.assertEqual(not (drawing and drawable), "BEAM_PRESENTATION_UNPROVEN" in str(out["issues"]))

    def test_direct_draw_must_match_witness_semantic_identity(self):
        changes = {"renderRole": "impact", "renderParentBeam": -5010,
                   "beamInstance": -5010, "isChildRenderer": True}
        for fault in (None, *changes):
            rows, fire, projectile = leg()
            rows["client"].remove(projectile)
            rows["client"].remove(next(r for r in rows["client"]
                                       if r["payload"].get("route") == "shadow_projectile"))
            hit, = ps(rows, "client", "client_sync_witness")
            inst = hit["entityId"]
            binding = dict(renderRole="body", renderParentBeam=inst, beamInstance=inst,
                           isChildRenderer=False, borrowGen=7, operationId=13)
            hit.update(binding)
            view, = ps(rows, "client", "shot_view")
            view.update(binding)
            if fault: view[fault] = changes[fault]
            fire.update(shadow=0, drawable=1)
            out = self.grade(rows)
            self.assertEqual(fault is None, out["status"] == "GREEN", (fault, out["issues"]))
            self.assertEqual(fault is not None, "BEAM_PRESENTATION_UNPROVEN" in str(out["issues"]))

    def test_parent_bound_same_role_child_draw(self):
        fields = ("renderParentBeam", "object", "borrowGen", "drawing")
        duplicate_conflicts = [(side, field) for side in ("root", "child") for field in fields]
        for mode in ["valid", "dark", "wrongGen", "orphan", "differentRole",
                     "rootConflict", "childConflict", "wrongRoom", "wrongFloor", "wrongHitBeam"] + duplicate_conflicts:
            rows, fire, projectile=leg()
            rows["client"].remove(projectile)
            rows["client"].remove(next(r for r in rows["client"] if r["payload"].get("route")=="shadow_projectile"))
            h,=ps(rows,"client","client_sync_witness"); inst=h["entityId"]
            binding=dict(renderParentBeam=inst,renderRole="body",beamInstance=inst,borrowGen=7,operationId=13)
            h.update(isChildRenderer=False, **binding)
            if mode == "wrongHitBeam":
                h["beamInstance"] = inst - 1
            root=next(r for r in rows["client"] if r["type"]=="shot_view")
            root["payload"].update(drawing=False,isChildRenderer=False,**binding)
            child = copy_sample(rows,"client",root,root["frame"],renderer=-701,isChildRenderer=True,drawing=mode!="dark",
                        renderParentBeam=inst if mode!="orphan" else -900,borrowGen=8 if mode=="wrongGen" else 7,
                        renderRole="impact" if mode=="differentRole" else "body")
            if mode in ("rootConflict", "childConflict"):
                conflicting = root if mode == "rootConflict" else child
                copy_sample(rows, "client", conflicting, root["frame"], renderRole="impact")
            if isinstance(mode, tuple):
                side, field = mode
                original = root if side == "root" else child
                old = original["payload"][field]
                changed = not old if field == "drawing" else old + 1
                copy_sample(rows, "client", original, root["frame"], **{field: changed})
            if mode in ("wrongRoom", "wrongFloor"):
                field = "room" if mode == "wrongRoom" else "floor"
                root[field] = child[field] = "other-room" if field == "room" else 2
            fire.update(shadow=0,drawable=1)
            out=self.grade(rows)
            self.assertEqual(mode == "valid", out["status"] == "GREEN", (mode, out["issues"]))
            self.assertEqual(mode!="valid", "BEAM_PRESENTATION_UNPROVEN" in str(out["issues"]),out["issues"])

    def test_unpaired_draw_belongs_to_witness_borrow_and_operation(self):
        for gen, op in ((7, 13), (8, 14), (7, 14), (8, 13), (None, 13), (7, None)):
            with self.subTest(gen=gen, op=op):
                rows, fire, projectile = leg()
                rows["client"].remove(projectile)
                rows["client"].remove(next(r for r in rows["client"]
                    if r["payload"].get("route") == "shadow_projectile"))
                hit, = ps(rows, "client", "client_sync_witness")
                hit.update(borrowGen=7, operationId=13)
                beam = next(r for r in rows["client"] if r["type"] == "shot_view")
                beam["payload"].update(drawing=False, borrowGen=7, operationId=13)
                fire.update(drawable=0, shadow=0)
                frame = beam["frame"] + 1
                later = copy_sample(rows, "client", beam, frame, phase="drain", drawing=True)
                for k, v in (("borrowGen", gen), ("operationId", op)):
                    if v is None: del later["payload"][k]
                    else: later["payload"][k] = v
                census = next(r for r in rows["client"] if r["payload"] is fire)
                copy_sample(rows, "client", census, frame, phase="drain", epoch=1, drawable=1)
                out = self.grade(rows)
                matches = (gen, op) == (7, 13)
                self.assertEqual(matches, out["status"] == "GREEN", out["issues"])
                self.assertEqual(not matches, "BEAM_PRESENTATION_UNPROVEN" in str(out["issues"]))
                # Legacy witnesses remain usable only if the local view identity is unambiguous.
                if gen == 8 or op == 14:
                    if gen == 8: del hit["borrowGen"]
                    if op == 14: del hit["operationId"]
                    self.assertIn("BEAM_PRESENTATION_UNPROVEN", str(self.grade(rows)["issues"]))

    def test_frozen_operation_is_unique_within_witnessed_component_borrow(self):
        for first, second, other_gen in ((13, 14, 7), (14, 13, 7), (13, 13, 7), (13, 14, 8)):
            with self.subTest(first=first, second=second, other_gen=other_gen):
                rows, fire, projectile = leg()
                rows["client"].remove(projectile)
                rows["client"].remove(next(r for r in rows["client"]
                    if r["payload"].get("route") == "shadow_projectile"))
                hit, = ps(rows, "client", "client_sync_witness")
                hit.update(borrowGen=7, operationId=13)
                beam = next(r for r in rows["client"] if r["type"] == "shot_view")
                beam["payload"].update(borrowGen=7, operationId=first)
                fire.update(shadow=0, drawable=1)
                frame = beam["frame"] + int(other_gen != 7)
                phase = "fire" if other_gen == 7 else "drain"
                copy_sample(rows, "client", beam, frame, phase=phase, borrowGen=other_gen, operationId=second)
                if other_gen != 7:
                    census = next(r for r in rows["client"] if r["payload"] is fire)
                    copy_sample(rows, "client", census, frame, phase=phase, epoch=1)
                out = self.grade(rows)
                conflict = other_gen == 7 and first != second
                self.assertEqual(conflict, "BEAM_PRESENTATION_UNPROVEN" in str(out["issues"]), out["issues"])
                self.assertEqual(not conflict, out["status"] == "GREEN", out["issues"])

    def test_same_object_components_need_compatible_known_generations_on_each_end(self):
        for role, field in (("host", "ownerBeamAliases"), ("client", "remoteBeamAliases")):
            for gen in (1, 2):
                with self.subTest(role=role, gen=gen):
                    rows, _, _ = leg(native_birth=True)
                    for p in ps(rows, role, "shot_view"):
                        p["borrowGen"] = 1 if p["kind"] == "Projectile" else gen
                    out = self.grade(rows)
                    self.assertEqual(int(gen == 1), out["witness"]["conservation"][field])
                    self.assertEqual("GREEN" if gen == 1 else "RED", out["status"], out["issues"])

    def test_visible_beam_does_not_cover_another_hidden_beam(self):
        rows, fire, projectile = leg()
        for event in ("gun_stop", "owner_quiet"):
            ps(rows, "host", event)[0].update(beamBirths=2, beamCount=2)
        add(rows, "host", "gun_stop", "beam_enter", instance=-75)
        add(rows, "host", "owner_quiet", "beam_leave", instance=-75)
        add(rows, "client", "tail_begin", "client_sync_witness", version=2, pickupObjectId=10,
            remoteSlot=0, route="shadow_beam", entityId=-41, visualId=-541)
        first = next(r for r in rows["client"] if r["payload"].get("instance") == -11)
        copy_sample(rows, "client", first, projectile["frame"], instance=-41, object=-140,
                    renderer=-541, drawing=False)
        out = self.grade(rows)
        self.assertEqual(2, out["witness"]["conservation"]["remoteEntities"])
        self.assertNotEqual("GREEN", out["status"])
        self.assertIn("BEAM_PRESENTATION_UNPROVEN", str(out["issues"]))

    def test_paired_drain_between_paired_fire_and_sparse_drain(self):
        for change in ({}, {"renderer": -888}, {"object": -111}, {"drawing": False}):
            with self.subTest(change=change):
                rows, fire, projectile = leg()
                beam = next(r for r in rows["client"] if r["payload"].get("instance") == -11)
                census = next(r for r in rows["client"] if r["payload"] is fire)
                frame = projectile["frame"]
                for step in (1, 2):
                    copy_sample(rows, "client", projectile, frame + step, phase="drain")
                    if step == 1:
                        copy_sample(rows, "client", beam, frame + step, phase="drain", **change)
                    copy_sample(rows, "client", census, frame + step, phase="drain", epoch=1)
                out = self.grade(rows)
                self.assertEqual(2 if change else 1, out["witness"]["conservation"]["remoteEntities"])
                self.assertEqual("RED" if change else "GREEN", out["status"], out["issues"])

    def test_unmatched_independent_renderer_never_discounted(self):
        for drawing in (False, True):
            rows, _, projectile = leg()
            copy_sample(rows, "client", projectile, projectile["frame"], renderer=-888, drawing=drawing)
            out = self.grade(rows)
            self.assertEqual(2, out["witness"]["conservation"]["remoteEntities"])
            self.assertEqual("RED", out["status"])

    def test_mesh_and_ordinary(self):
        for route in ("mesh79_primary", "mesh79_generic", "shadow_beam"):
            with self.subTest(route=route):
                rows, fire, _ = leg(route, ordinary=1)
                result = self.grade(rows)
                self.assertEqual("GREEN", result["status"], result["issues"])
                self.assertEqual(2, result["witness"]["conservation"]["remoteEntities"])
                fire["shot77"] = 1
                self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(self.grade(rows)["issues"]))
    def test_distinct_native_object(self):
        rows, _, p = leg()
        p["payload"]["object"] = -101
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(self.grade(rows)["issues"]))
        self.assertEqual("RED", self.grade(rows)["status"])
    def test_unidentified_or_different_frame(self):
        for field in ("instance", "object", "frame"):
            rows, _, p = leg()
            (p if field == "frame" else p["payload"]).pop(field)
            self.assertEqual("RED", self.grade(rows)["status"])
    def test_two_wires_never_collapse(self):
        rows, fire, _ = leg("mesh79_generic")
        fire["mesh79"] = 2
        for kind in ("client_sync_witness", "mesh_view"):
            old = next(r for r in rows["client"] if r["type"] == kind)
            duplicate = dict(old, payload=dict(old["payload"]))
            duplicate["payload"]["key" if kind == "mesh_view" else "entityId"] = 100
            rows["client"].insert(rows["client"].index(old) + 1, duplicate)
        out = self.grade(rows)
        self.assertEqual("RED", out["status"])
        self.assertEqual(2, out["witness"]["conservation"]["remoteBeams"])
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(out["issues"]))
    def test_two_independent_native_beams(self):
        rows, _, _ = leg()
        add(rows, "client", "tail_begin", "client_sync_witness", route="shadow_beam",
            version=2, pickupObjectId=10, remoteSlot=0, entityId=-41, visualId=-541)
        out = self.grade(rows)
        self.assertEqual("RED", out["status"])
        self.assertIn("BEAM_COUNT_MISMATCH", str(out["issues"]))
        self.assertEqual(2, out["witness"]["conservation"]["remoteBeams"])

    def test_mixed_routes_in_same_census(self):
        rows, fire, _ = leg("shadow_beam", ordinary=1)
        frame = next(r["frame"] for r in rows["client"] if r["payload"] is fire)
        for key, route in ((30, "mesh79_primary"), (31, "mesh79_generic")):
            add(rows, "host", "gun_stop", "beam_enter", instance=key + 700)
            add(rows, "host", "owner_quiet", "beam_leave", instance=key + 700)
            add(rows, "client", "tail_begin", "client_sync_witness", version=2, remoteSlot=0,
                pickupObjectId=10, route=route, primary=True, entityId=key, visualId=-800-key)
            add(rows, "client", "tail_begin", "mesh_view", key=key, part=0, phase="fire",
                ownerSlot=0, primary=True, drawing=True, renderer=-800-key)["frame"] = frame
        for kind in ("gun_stop", "owner_quiet"):
            ps(rows, "host", kind)[0].update(beamCount=3, beamBirths=3)
        fire.update(mesh79=2, alive=4, drawable=4)
        out = self.grade(rows)
        self.assertEqual("GREEN", out["status"], out["issues"])
        self.assertEqual(4, out["witness"]["conservation"]["remoteEntities"])
        fire["mesh79"] += 1
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(self.grade(rows)["issues"]))

    def test_native_and_mesh_same_draw(self):
        rows, _, _ = leg("mesh79_primary")
        hit = add(rows, "client", "tail_begin", "client_sync_witness", version=2, remoteSlot=0,
                  pickupObjectId=10, route="shadow_beam", entityId=-11, visualId=-501)
        out = self.grade(rows)
        self.assertEqual("GREEN", out["status"], out["issues"])
        self.assertEqual(1, out["witness"]["conservation"]["remoteEntities"])
        hit["payload"]["visualId"] -= 1  # distinct draw, no cross-route credit
        self.assertIn("BEAM_COUNT_MISMATCH", str(self.grade(rows)["issues"]))

    def test_same_then_different_renderer(self):
        for mesh_renderer, expected in ((-501, "GREEN"), (-777, "RED")):
            with self.subTest(mesh_renderer=mesh_renderer):
                rows, fire, _ = leg("mesh79_primary")
                add(rows, "client", "tail_begin", "client_sync_witness", version=2,
                    remoteSlot=0, pickupObjectId=10, route="shadow_beam", entityId=-11, visualId=-501)
                original = [r for r in rows["client"] if r["frame"] == 7
                            and r["type"] in ("shot_census", "mesh_view", "shot_view")]
                self.assertEqual(4, len(original))
                for old in original:
                    payload = dict(old["payload"])
                    payload.pop("caseId")
                    if old["type"] == "mesh_view":
                        payload["renderer"] = mesh_renderer
                    if old["type"] == "shot_census" and mesh_renderer != -501:
                        payload.update(alive=2, drawable=2)
                    row = add(rows, "client", "tail_begin", old["type"])
                    row["payload"].update(payload)
                    row["frame"] = 8
                result = self.grade(rows)
                self.assertEqual(expected, result["status"], result["issues"])
                if expected == "RED":
                    self.assertIn("BEAM_COUNT_MISMATCH", str(result["issues"]))
                    self.assertEqual(2, result["witness"]["conservation"]["remoteBeams"])

    def test_hidden_child_is_not_an_additional_draw(self):
        for kind in ("shot_view", "mesh_view"):
            for is_drawing in (False, True):
                with self.subTest(kind=kind, drawing=is_drawing):
                    rows, _, _ = shared_draw()
                    source = next(r for r in rows["client"] if r["type"] == kind)
                    copy_sample(rows, "client", source, source["frame"], renderer=-888, drawing=is_drawing)
                    result = self.grade(rows)
                    self.assertEqual("RED" if is_drawing else "GREEN", result["status"], result["issues"])
                    self.assertEqual(2 if is_drawing else 1, result["witness"]["conservation"]["remoteBeams"])
                    if is_drawing:
                        self.assertIn("BEAM_COUNT_MISMATCH", str(result["issues"]))

    def test_hidden_view_alone_cannot_prove_a_shared_draw(self):
        for kind in ("shot_view", "mesh_view"):
            rows, _, _ = shared_draw()
            source = next(r for r in rows["client"] if r["type"] == kind)
            source["payload"].update(drawing=False, renderer=None)
            result = self.grade(rows)
            self.assertEqual("RED", result["status"], result["issues"])
            self.assertEqual(2, result["witness"]["conservation"]["remoteBeams"])
            self.assertNotIn("INVALID_COUNT_IDENTITY", str(result["issues"]))

    def test_probe_no_renderer_is_inert_and_keeps_peak_caps(self):
        rows, fire, projection = shared_draw()
        control = self.grade(rows)
        self.assertEqual("GREEN", control["status"], control["issues"])
        # TraceNativeView emits only these fields when there are no renderers.
        sample = add(rows, "client", "tail_begin", "shot_view", phase="fire", instance=-312,
                     object=-313, position="(0.0, 0.0, 0.0)", renderer=None)
        sample["payload"]["kind"] = "Projectile"
        sample["frame"] = projection["frame"]
        self.assertNotIn("drawing", sample["payload"])
        result = self.grade(rows)
        self.assertEqual("GREEN", result["status"], result["issues"])
        self.assertEqual(control["witness"]["conservation"], result["witness"]["conservation"])
        for field in ("shadow", "shot77", "mesh79"):
            with self.subTest(cap=field):
                fire[field] += 1
                result = self.grade(rows)
                self.assertEqual("RED", result["status"], result["issues"])
                self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(result["issues"]))
                fire[field] -= 1

    def test_probe_no_renderer_cannot_establish_shared_draw(self):
        rows, _, _ = shared_draw()
        beam = next(p for p in ps(rows, "client", "shot_view") if p["kind"] == "BasicBeamController")
        beam.update(renderer=None, position="(0.0, 0.0, 0.0)")
        del beam["drawing"]
        result = self.grade(rows)
        self.assertEqual("RED", result["status"], result["issues"])
        self.assertEqual(2, result["witness"]["conservation"]["remoteBeams"])
        self.assertIn("BEAM_COUNT_MISMATCH", str(result["issues"]))
        self.assertNotIn("INVALID_COUNT_IDENTITY", str(result["issues"]))

    def test_view_sentinel_does_not_excuse_malformed_fields(self):
        missing = object()
        controls = [(None, True)] + [(bad, missing) for bad in (0, True, False, [], {}, "17")]
        controls += [(renderer, bad) for renderer in (None, -501, missing)
                     for bad in (None, 0, 1, "false", [], {})]
        for kind in ("shot_view", "mesh_view"):
            for renderer, drawing in controls:
                with self.subTest(kind=kind, renderer=renderer, drawing=drawing):
                    rows, _, _ = shared_draw()
                    source = next(r for r in rows["client"] if r["type"] == kind)
                    sample = copy_sample(rows, "client", source, source["frame"])["payload"]
                    for field, value in (("renderer", renderer), ("drawing", drawing)):
                        if value is missing:
                            sample.pop(field)
                        else:
                            sample[field] = value
                    result = self.grade(rows)
                    self.assertEqual("RED", result["status"], result["issues"])
                    self.assertIn("INVALID_COUNT_IDENTITY", str(result["issues"]))

    def test_integrated_body_and_count_reasons_are_independent(self):
        for field, expected in (("renderer", {"BODY_TRACE_INVALID", "INVALID_COUNT_IDENTITY"}),
                                ("object", {"INVALID_COUNT_IDENTITY"}),
                                ("borrowGen", {"BODY_TRACE_INVALID"})):
            with self.subTest(field=field):
                rows, _, _ = shared_draw()
                ps(rows, "client", "shot_view")[0][field] = []
                result = self.grade(rows)
                self.assertEqual("RED", result["status"], result["issues"])
                codes = {i["detail"].split()[0] for i in result["issues"] if i["status"] == "RED"}
                self.assertEqual(expected, codes & {"BODY_TRACE_INVALID", "INVALID_COUNT_IDENTITY"})

    def test_independent_shot_view_faults_in_either_order(self):
        for first, second, expected in (
                ("object", "borrowGen", ["INVALID_COUNT_IDENTITY", "BODY_TRACE_INVALID"]),
                ("borrowGen", "object", ["BODY_TRACE_INVALID", "INVALID_COUNT_IDENTITY"])):
            with self.subTest(first=first):
                rows, _, _ = shared_draw()
                a, b = [r for r in rows["client"] if r["type"] == "shot_view"]
                self.assertLess(a["seq"], b["seq"])
                a["payload"][first] = []
                b["payload"][second] = []
                result = self.grade(rows)
                self.assertEqual("RED", result["status"], result["issues"])
                self.assertEqual({}, result["witness"])
                self.assertEqual([{"status": "RED", "detail": f"{code} client shot_view seq={r['seq']}"}
                                  for code, r in zip(expected, (a, b))], result["issues"])

    def test_bad_armed_row_does_not_mask_beam_and_view_faults(self):
        for invalid_seq in (False, True):
            with self.subTest(invalid_seq=invalid_seq):
                rows, _, _ = shared_draw()
                armed = next(r for r in rows["host"] if r["type"] == "gun_armed")
                beam = next(r for r in rows["host"] if r["type"] == "beam_enter")
                self.assertLess(armed["seq"], beam["seq"])
                if invalid_seq:
                    armed["seq"] = []
                else:
                    armed["payload"]["actorSlot"] = []
                beam["payload"]["instance"] = []
                ps(rows, "client", "shot_view")[0]["object"] = []
                result = self.grade(rows)
                self.assertEqual("RED", result["status"], result["issues"])
                self.assertEqual({}, result["witness"])
                where = "invalid seq" if invalid_seq else f"seq={armed['seq']}"
                self.assertEqual([
                    {"status": "RED", "detail": "BODY_TRACE_INVALID host gun_armed " + where},
                    {"status": "RED", "detail": f"INVALID_COUNT_IDENTITY host beam_enter seq={beam['seq']}"},
                    {"status": "RED", "detail": "BEAM_EVENT_MISMATCH host"}], result["issues"])

    def test_scalar_beam_mismatch_and_bad_object_in_either_order(self):
        for field, wrong in (("actor", "client"), ("pickupObjectId", 11), ("actorSlot", 1),
                             ("run", "other-run"), ("roomKey", "other-room")):
            for view_first in (False, True):
                for bad_armed in (False, True):
                    with self.subTest(field=field, view_first=view_first, bad_armed=bad_armed):
                        rows, _, _ = leg(native_birth=True)
                        host = rows["host"]
                        beam = next(r for r in host if r["type"] == "beam_enter")
                        view = next(r for r in host if r["type"] == "shot_view")
                        self.assertEqual(-71, beam["payload"]["instance"])
                        beam["payload"][field] = wrong
                        view["payload"]["object"] = []
                        if view_first:
                            i, j = host.index(beam), host.index(view)
                            host[i], host[j] = view, beam
                            view["seq"], beam["seq"] = beam["seq"], view["seq"]
                        self.assertEqual(view_first, view["seq"] < beam["seq"])
                        expected = ["BEAM_EVENT_MISMATCH host",
                                    f"INVALID_COUNT_IDENTITY host shot_view seq={view['seq']}"]
                        if view_first:
                            expected.reverse()
                        if bad_armed:
                            armed = next(r for r in host if r["type"] == "gun_armed")
                            armed["payload"]["actorSlot"] = []
                            expected.insert(0, f"BODY_TRACE_INVALID host gun_armed seq={armed['seq']}")
                        result = self.grade(rows)
                        self.assertEqual(("RED", {}), (result["status"], result["witness"]))
                        self.assertEqual([{"status": "RED", "detail": e} for e in expected], result["issues"])

    def test_earlier_same_object_does_not_hide_later_split(self):
        for role in ("host", "client"):
            for change in ({}, {"object": -909}, {"renderer": -888}):
                with self.subTest(role=role, change=change):
                    rows, _, _ = leg(ordinary=1, native_birth=True)
                    originals = [r for r in rows[role] if r["type"] == "shot_view"][:2]
                    frame = originals[0]["frame"] + 1
                    for r in originals:
                        copy_sample(rows, role, r, frame, **(change if r["payload"]["kind"] == "Projectile" else {}))
                    if role == "client":
                        census = next(r for r in rows[role] if r["type"] == "shot_census"
                                      and r["payload"].get("phase") == "fire")
                        # A second census inside its raw cap: only identity history
                        # can catch the bogus lifetime discount.
                        copy_sample(rows, role, census, frame, shadow=1, drawable=1, alive=1)
                    result = self.grade(rows)
                    key = "ownerBeamAliases" if role == "host" else "remoteBeamAliases"
                    self.assertEqual(0 if change else 1, result["witness"]["conservation"][key])
                    self.assertEqual("RED" if change else "GREEN", result["status"], result["issues"])
                    if change:
                        self.assertIn("SHOT_COUNT_MISMATCH", str(result["issues"]))

    def test_hidden_identity_values_and_null_sentinel(self):
        fields = (("shot_view", "instance"), ("shot_view", "object"), ("shot_view", "renderer"),
                  ("mesh_view", "key"), ("mesh_view", "renderer"))
        for kind, field in fields:
            for value in ([], {}, False, True, "17", 0, None, -777):
                with self.subTest(kind=kind, field=field, value=value):
                    rows, _, _ = shared_draw()
                    source = next(r for r in rows["client"] if r["type"] == kind)
                    # A separate hidden renderer must not invalidate a good draw.
                    # For object/instance/key, use the actual identity as the valid control.
                    valid = (type(value) is int and value != 0) or (field == "renderer" and value is None)
                    actual = source["payload"][field] if valid and field != "renderer" else value
                    copy_sample(rows, "client", source, source["frame"], drawing=False, **{field: actual})
                    result = self.grade(rows)
                    self.assertEqual("GREEN" if valid else "RED", result["status"], result["issues"])
                    self.assertEqual(not valid, "INVALID_COUNT_IDENTITY" in str(result["issues"]))

    def test_malformed_beam_enter(self):
        for value in (None, [], {}, True, "17", 0):
            with self.subTest(value=value):
                rows, _, _ = leg(native_birth=True)
                ps(rows, "host", "beam_enter")[0]["instance"] = value
                result = self.grade(rows)
                self.assertEqual("RED", result["status"], result["issues"])
                self.assertIn("BEAM_EVENT_MISMATCH", str(result["issues"]))

    def test_malformed_join_fields(self):
        for role, kind, field in (("host", "shot_native", "instance"),
                ("client", "client_sync_witness", "entityId"), ("client", "client_sync_witness", "visualId"),
                ("client", "shot_view", "object"), ("client", "shot_view", "instance"),
                ("client", "shot_view", "renderer"), ("client", "mesh_view", "key"),
                ("client", "mesh_view", "renderer")):
            for value in (None, [], {}, True, "99", 0):
                with self.subTest(role=role, kind=kind, field=field, value=value):
                    rows, _, _ = leg("mesh79_primary", native_birth=True)
                    ps(rows, role, kind)[0][field] = value
                    result = self.grade(rows)
                    self.assertEqual("RED", result["status"], result["issues"])

    def test_generic_without_renderer_cannot_certify_same_draw(self):
        # RuntimeDiffProbe's generic receiver emits mesh_view without renderer.
        rows, _, _ = leg("mesh79_generic")
        ps(rows, "client", "mesh_view")[0].pop("renderer")
        add(rows, "client", "tail_begin", "client_sync_witness", version=2, remoteSlot=0,
            pickupObjectId=10, route="shadow_beam", entityId=-11, visualId=-501)
        result = self.grade(rows)
        self.assertEqual("RED", result["status"], result["issues"])
        self.assertIn("BEAM_COUNT_MISMATCH", str(result["issues"]))

    def test_generic_not_primary(self):
        rows, _, _ = leg("mesh79_generic")
        ps(rows, "client", "client_sync_witness")[0]["primary"] = False
        self.assertEqual("RED", self.grade(rows)["status"])


if __name__ == "__main__":
    unittest.main()
