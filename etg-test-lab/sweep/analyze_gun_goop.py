"""Native ground delta, independent of projectile and transport counters."""
import argparse
import json
import math
import struct
import sys
from pathlib import Path
from uuid import UUID
sys.path.insert(0,str(Path(__file__).resolve().parent))
from sweep_gates import read_role, strict_json, validate_duo

ROLES = ("host","client")
GROUND = {384:None,132:"napalm",333:"blood",608:"water",196:"oil"}
RANK = ["GREEN","YELLOW","INVALID","RED"]


U32, U64, I32 = (1 << 32)-1, (1 << 64)-1, (1 << 31)-1
MAX_BASELINE_CELLS = 20000  # GoopBaselineMaxCells: over-limit captures are abandoned.


def integer(value, low, high):
    return type(value) is int and low <= value <= high


def wire_session(value):
    # GroundSnapshot/GoopPhaseScope serialize Guid.ToString() (canonical D).
    if not isinstance(value,str): return False
    try: guid=UUID(value)
    except ValueError: return False
    return guid.int!=0 and str(guid)==value


def grade(streams, test, actor):
    tag = f"goop_{test}_{actor}"
    grids, ops, ids = {}, {}, []
    snapshots = {r:set() for r in ROLES}
    snapshot_meta = {}  # One immutable offer/install identity has exactly one declared payload.
    scopes=[]
    decay={}
    stale = 0
    for role in ROLES:
        rows = [(e["type"],e["payload"],e.get("frame")) for e in streams[role] if
                e["payload"].get("caseId")==tag or e["type"]=="goop_settle" and e["payload"].get("barrier")==tag]
        witness = {}
        # Ordinary settle telemetry is keyed by barrier, not caseId. Dry barriers may precede begin.
        rows = [r for r in rows if r[0]!="goop_settle" or r[1].get("barrier")==tag]
        tags = [t for t,p,frame in rows if t not in ("goop_op","goop_ops","goop_snapshot","goop_decay","goop_settle")]
        expected = ["goop_begin","goop_grid"]
        if role == actor:
            expected.append("goop_fire")
        expected.append("goop_grid")
        if role == actor and test==196:
            expected.append("goop_key")
        if tags != expected+["goop_grid","goop_end"] or rows[0][0]!="goop_begin" or rows[-1][0]!="goop_end":
            return "YELLOW","missing or unordered window"
        head = rows[0][1]
        if not head.get("roomKey") or head.get("valid") is not True:
            return "INVALID","room, gun or synergy"
        # Old individual rows have no fence. Only a matched cut from both dry barriers
        # can prove that a late replay belongs to the preceding case.
        fenced = "cut" in head
        cut = head.get("cut",0)
        # Both quiet barriers must agree; the receiver samples (uint)GoopCut().
        if not integer(cut,0,U32): return "INVALID","operation cut"
        if "pairBinding" in head and not integer(head["pairBinding"],1,U32):
            return "RED","invalid pair binding"
        if ("epoch" in head and not integer(head["epoch"],1,U32) or
            "session" in head and not wire_session(head["session"]) or
            "floor" in head and not integer(head["floor"],1,I32)):
            return "RED","invalid ground scope"
        ids.append((head["roomKey"],head.get("slot"),fenced,cut))
        scopes.append(tuple(head.get(k) for k in ("session","epoch","floor","clientSlot","pairBinding")))
        if head.get("gun")!=(384 if test==132 else test) or head.get("actor")!=actor:
            return "RED","wrong gun or direction"
        if rows[-1][1].get("cleaned") is not True:
            return "RED","cleanup"
        grids[role],ops[role]={},{}
        frontier, settle_round, round_frame, laid_frame = cut, -1, None, None
        total = applied = 0
        ordinary = {}
        serial = None
        if test==608:
            for t,p,frame in rows:
                if t=="goop_settle" and p.get("observation") is None and p.get("roundStart") is not True and type(frame)==int:
                    ordinary.setdefault(frame,[]).append(p)
        def drained(p):
            return (all(type(p.get(k))==int and p[k]==0 for k in ("pending","flood"))
                    and type(p.get("unresolved",0))==int and p.get("unresolved",0)==0 and p.get("snapshot") is False)
        pressed = False
        for t,p,frame in rows:
            if t=="goop_settle":
                obs=p.get("observation")
                if p.get("roundStart") is True:
                    if (obs is not None or list(grids[role])!=["base","laid"] or type(p.get("round"))!=int
                            or p["round"]!=settle_round+1 or type(frame)!=int or type(laid_frame)!=int
                            or frame<laid_frame or round_frame is not None and frame<round_frame):
                        return "RED","invalid settle round"
                    settle_round,round_frame=p["round"],frame
                    witness.clear()
                    serial=None
                elif witness and ((p.get("round"),p.get("cut"),p.get("phase"))!=witness["positive"][1:4]
                        or obs is None and not drained(p)):
                    witness.clear()
                if "serial" in p:
                    if not integer(p["serial"],-I32-1,I32): return "RED","invalid ground activity serial"
                    if serial is not None and serial!=p["serial"]: witness.clear()
                    serial=p["serial"]
                if obs is not None:
                    signature=(frame,p.get("round"),p.get("cut"),p.get("phase"),p.get("generation"))
                    if (list(grids[role])!=["base","laid"] or signature[1]!=settle_round or
                        signature[2]!=frontier or frontier<=cut or type(frame)!=int or round_frame is None or frame<round_frame or
                        any(type(n)!=int or n<0 for n in signature[1:]) or signature[3]!=0 or
                        any(type(p.get(k))!=type(head.get(k)) or p.get(k)!=head.get(k)
                            for k in ("session","epoch","floor","roomKey","clientSlot","pairBinding")) or
                        type(p.get("cells"))!=int or obs not in ("positive","expired") or
                        (p["cells"]<=0 if obs=="positive" else p["cells"]!=0)): return "RED","invalid independent settle"
                    # The producer uses one native count for both same-frame rows, in either log order.
                    for q in ordinary.get(frame,()):
                        if q.get("round")!=settle_round: continue
                        if (not drained(q) or (q.get("cut"),q.get("phase"))!=signature[2:4]
                                or type(q.get("cells"))!=int or q["cells"]!=p["cells"]):
                            return "RED","ordinary/independent settle mismatch"
                    if obs=="positive": witness={"positive":signature,"cells":p["cells"]}
                    elif not witness or signature[1:]!=witness["positive"][1:] or frame<=witness["positive"][0]:
                        return "RED","unpaired independent settle"
                    else: witness["expired"]=signature
            if t=="goop_fire" and p.get("fired") is not True:
                return "INVALID","attack"
            if t=="goop_key":
                if fenced and p.get("unlit") is not True: return "RED","no unlit oil before key"
                if (p.get("pressed") is not True or p.get("full") is not True
                        or type(p.get("reload"))!=bool):
                    return "INVALID","reload key"
                pressed = True
            if t=="goop_decay":
                if (role in decay or GROUND[test]!="water" or head.get("holdSchema")!=2 or
                    list(grids[role])!=["base","laid"] or not fenced or
                    any(type(p.get(k))!=type(head.get(k)) or p.get(k)!=head.get(k) or not p.get(k)
                        for k in ("roomKey","session","epoch","floor","pairBinding","clientSlot")) or
                    not integer(p.get("pairBinding"),1,U32) or
                    type(p.get("clientSlot"))!=int or not 1<=p["clientSlot"]<=3 or
                    (actor=="client" and head.get("slot")!=p["clientSlot"]) or
                    not wire_session(p.get("session")) or
                    not integer(p.get("epoch"),1,U32) or not integer(p.get("floor"),1,I32) or
                    frame!=p.get("expiredFrame") or type(p.get("generation"))!=int or p["generation"]<0 or
                    any(type(p.get(k))!=int or p[k]<0 for k in ("positiveFrame","expiredFrame")) or
                    any(witness.get(obs)!=(p[obs+"Frame"],p.get("round"),p.get("cut"),0,p["generation"])
                        for obs in ("positive","expired")) or
                    type(p.get("round"))!=int or p["round"]<0 or type(p.get("cut"))!=int or p["cut"]<=cut):
                    return "RED","decay evidence identity or window"
                maps=[]
                for key in ("positive","expired"):
                    rows=p.get(key)
                    if not isinstance(rows,list) or not rows: return "RED","missing decay footprint"
                    state={}
                    for row in rows:
                        if (not isinstance(row,list) or len(row)!=6 or not isinstance(row[0],str) or
                            any(type(n)!=int for n in row[1:3]) or any(type(n)!=bool for n in row[3:]) or
                            "water" not in row[0].lower() or row[3] or row[5] or (key=="expired" and row[4])):
                            return "RED","invalid decay footprint"
                        pos=(row[0].lower(),row[1],row[2])
                        if pos in state: return "RED","duplicate decay cell"
                        state[pos]=tuple(row[3:])
                    maps.append(state)
                if sum(v[1] for v in maps[0].values())!=witness["cells"]: return "RED","charged count/map mismatch"
                if maps[0].keys()!=maps[1].keys(): return "RED","decay footprint moved"
                decay[role]=(tuple(p[k] for k in ("roomKey","session","epoch","floor","pairBinding","clientSlot","round","cut")),*maps)
            if t=="goop_snapshot":
                if ((test!=333 and head.get("holdSchema")!=2) or not fenced or "base" not in grids[role] or "after" in grids[role]
                        or p.get("phase")!=("offer" if role=="host" else "installed")):
                    return "RED","snapshot outside fenced transfer"
                fields=("session","epoch","floor","receiver","binding","baselineId","aggregate","opCut")
                session,epoch,floor,receiver,binding,bid,aggregate,opcut=(p.get(k) for k in fields)
                decoded,cells=p.get("decodedSlots"),p.get("occupiedCells")
                # A legacy cells count cannot identify either independent transfer unit.
                if ("cells" in p or not integer(decoded,1,4096*64) or
                    not integer(cells,1,MAX_BASELINE_CELLS) or cells>decoded):
                    return "RED","snapshot requires explicit decodedSlots and occupiedCells"
                if (not wire_session(session) or not all(integer(n,1,U32) for n in (epoch,binding,bid)) or
                    not integer(floor,1,0xffff if role=="client" else I32) or not integer(receiver,1,3) or
                    p.get("nonempty") is not True or
                    not integer(aggregate,0,U32) or not integer(opcut,0,U64-1) or  # ulong.MaxValue is reserved.
                    (actor=="client" and receiver!=head.get("slot")) or
                    any(type(head.get(k))!=type(v) or head[k]!=v for k,v in (
                        ("session",session),("epoch",epoch),("floor",floor),
                        ("clientSlot",receiver),("pairBinding",binding)))):
                    return "RED","snapshot transfer identity"
                identity=(session,epoch,floor,receiver,binding,bid)
                metadata=(opcut,aggregate,cells,decoded)
                if snapshot_meta.setdefault(identity,metadata)!=metadata:
                    return "RED","contradictory snapshot metadata"
                sig=(identity,metadata)
                if role=="client":
                    witness.clear()  # even same-cut installs invalidate a positive sample
                    if cells and sig in snapshots["host"]:
                        frontier=max(frontier,opcut)
                        while frontier+1 in ops[role]: frontier+=1
                if role=="host" and opcut>cut+total: return "RED","offer exceeds published frontier"
                snapshots[role].add(sig)
            if t in ("goop_op","goop_ops"):
                if "base" not in grids[role] or "after" in grids[role]:
                    return "RED","operation outside samples"
                if t=="goop_op":
                    items = [[p.get(f) for f in ("opId","kind","index","x","y","applied")]]
                else:
                    items = p.get("items")
                    if not fenced or not isinstance(items,list) or not 1<=len(items)<=128:
                        return "YELLOW","incomplete batch"
                for item in items:
                    if not isinstance(item,list) or len(item)!=6: return "YELLOW","incomplete operation"
                    k,kind,index,x,y,ok = item
                    if (not integer(k,1,U64) or type(kind)!=int or not 0<=kind<=14
                            or type(index)!=int or not 0<=index<64 or type(ok)!=bool
                            or any(type(v) not in (int,float) or not math.isfinite(v) for v in (x,y))):
                        return "RED","invalid operation"
                    # GroundOp increments activity for every attempt, including rejected/old replays.
                    witness.clear()
                    serial=None
                    total += 1
                    applied += ok
                    if role=="client" and k<=cut:
                        stale += 1
                        continue
                    signature = (kind,index,x,y)
                    if role=="host":
                        if not ok or (fenced and k!=cut+total): return "RED","publication boundary"
                    elif ops["host"].get(k)!=signature:
                        return "RED","unmatched replay"
                    if not ok: continue  # Refused attempts are not successful replay evidence.
                    if k in ops[role]: return "RED","duplicate applied operation"
                    if test==196 and kind in (5,8,13) and ("laid" not in grids[role] or role==actor and not pressed):
                        return "RED","ignition before key"
                    ops[role][k]=signature
                    while frontier+1 in ops[role]: frontier+=1
            if t=="goop_grid":
                if p.get("ready") is not True or not isinstance(p.get("cells"),list):
                    return "YELLOW","probe unavailable"
                if type(p.get("baseline"))!=int or p["baseline"]!=0:
                    return "INVALID","dirty or missing baseline"
                if fenced and (type(p.get("ops"))!=int or type(p.get("applied"))!=int
                               or (p["ops"],p["applied"])!=(total,applied)):
                    return "YELLOW","operation count mismatch"
                cells={}
                for cell in p["cells"]:
                    if not isinstance(cell,list) or len(cell)!=6: return "YELLOW","incomplete cell"
                    name,x,y,burn,electric,freeze = cell
                    if (not isinstance(name,str) or not name or any(type(n)!=int for n in (x,y))
                            or any(type(v)!=bool for v in (burn,electric,freeze))):
                        return "YELLOW","incomplete cell"
                    key=(name.lower(),x,y)
                    if key in cells: return "RED","duplicate cell"
                    cells[key]=(burn,electric,freeze)
                grids[role][p.get("phase")]=cells
                if p.get("phase")=="laid": laid_frame=frame
        if list(grids[role])!=["base","laid","after"] or grids[role]["base"]:
            return "INVALID","baseline"
    if ids[0]!=ids[1] or type(ids[0][1])!=int or not (ids[0][1]==0 if actor=="host" else 1<=ids[0][1]<=3):
        return "INVALID","pair identity"

    if (any(snapshots.values()) or decay) and scopes[0]!=scopes[1]: return "RED","different endpoint transfer scopes"
    if test==608 and stale: return "RED",f"{stale} stale operations"
    def laid_state(role):
        cells=grids[role]["laid"]
        if test!=608: return cells
        # Water is still charging. Compare every cell except its charge until the settled sample.
        return {key:(burn,freeze) for key,(burn,_,freeze) in cells.items()}
    laid,after=grids["host"]["laid"],grids["host"]["after"]
    if after!=grids["client"]["after"] or laid_state("host")!=laid_state("client"):
        return "RED","ground mismatch"
    if test==384:
        return ("RED","unexpected ground") if laid or after or any(ops.values()) else ("GREEN","dry control")
    if not laid or not after: return "RED","trigger without new ground"
    if any(GROUND[test] not in k[0] or v[2] for d in (laid,after) for k,v in d.items()):
        return "RED","definition or freeze mismatch"
    if test==196 and any(v[0] for v in laid.values()): return "RED","burn before key"
    if decay and (set(decay)!=set(ROLES) or decay["host"]!=decay["client"] or
        decay["host"][0][-1]!=max(ops["host"],default=cut) or decay["host"][2]!=after or
        laid.keys()!=after.keys()): return "RED","unmatched decay phase/cut"
    if not decay and test in (132,196,608) and not any(after[k][int(test==608)] for k in laid.keys() & after.keys()):
        return "RED","missing conversion"
    # Full laid/after maps have already matched. A matched, in-window offer AND committed
    # install covers state through its cut, not a successful per-operation callback.
    missing=ops["host"].keys()-ops["client"].keys()
    covered_cut=0
    if (test==333 or decay) and fenced and missing:
        last=max(ops["host"],default=cut)
        covered_cut=max((opcut for _,(opcut,_,cells,_) in snapshots["host"] & snapshots["client"]
                         if cells>0 and cut<opcut<=last),default=0)
        if not covered_cut or any(k>covered_cut for k in missing):
            return "RED","replay gap outside a verified snapshot cut"
    if not ops["host"] or not ops["client"] and not covered_cut: return "YELLOW","missing applied operation"
    # Water retains its historical flood rule; non-water gaps require the above #333 evidence.
    if test!=608 and missing and not covered_cut: return "RED","replay mismatch"
    if fenced or ops["host"]!=ops["client"]:
        created = {i for kind,i,x,y in ops["client"].values() if kind in (0,1,2,3,11)}
        snap_creation=covered_cut and any(ops["host"][k][0] in (0,1,2,3,11) for k in missing)
        if not created and not snap_creation: return "RED","missing applied creation"
        if test in (608,196):
            # #196's native key path is IgniteGoopsLine; a later spreading cell
            # (kind 13) alone cannot prove that the key caused ignition.
            kinds = (7,10) if test==608 else (8,)
            if not any(kind in kinds and i in created for kind,i,x,y in ops["client"].values()):
                return "RED","missing applied conversion"
    path=f", {len(missing)} snapshot-covered (cut={covered_cut})" if covered_cut else ""
    if decay: path+=", matched charged footprint then natural zero"
    return "GREEN",f"{len(laid)} cells, {len(ops['client'])}/{len(ops['host'])} applied, {stale} stale{path}"


def grade_hold(streams, actor, test=None):
    # No test argument = historical 608 water/electric contract. New runs require v2 telemetry.
    tag = "goop_%s_%s" % (608 if test is None else test, actor)
    samples = {}
    ticks = {}
    for role in ROLES:
        rows = [event for event in streams[role] if event["payload"].get("holdId") == tag]
        ticks[role] = [event for event in rows if event["type"] == "hold_ground"]
        samples[role] = [event["payload"] for event in ticks[role]]
        if [sample.get("sample") for sample in samples[role]] != list(range(1, 12)):
            return "YELLOW", "incomplete during-fire observations: " + role
        if any(left["frame"] >= right["frame"] for left, right in zip(ticks[role], ticks[role][1:])):
            return "YELLOW", "repeated or reversed observation frame: " + role
        if role == actor:
            if rows[-1]["type"] != "hold_release" or not 6000 <= rows[-1]["payload"].get("heldMs", 0) <= 10000:
                return "YELLOW", "unverified release"
            if rows[-1]["payload"].get("seen") != 11:
                return "YELLOW", "peer sampling not acknowledged before release"
            release = rows[-1]
    peer = "client" if actor == "host" else "host"
    for sent, seen, following in zip(ticks[actor], ticks[peer], ticks[actor][1:] + [release]):
        if not sent["tMonoMs"] <= seen["tMonoMs"] < following["tMonoMs"]:
            return "YELLOW", "observation outside its request/release barriers"
    if test is not None:
        status, detail = sustained_evidence(streams, samples, ticks, actor, peer, tag, GROUND[test])
        # Native counts and presentation evidence belong to each endpoint, even on a failed gate.
        return status, {"result":detail, "endpoints":{r:hold_endpoint(samples[r], GROUND[test]) for r in ROLES}}
    for role in (actor, peer):
        for sample in samples[role]:
            if role == actor and sample.get("firing") is not True:
                return "YELLOW", "native firing interrupted at sample %s" % sample["sample"]
            if not 0 < sample.get("electric", 0) <= sample.get("water", 0):
                return ("INVALID" if role == actor else "RED"), "no electrified water on %s at sample %s" % (role, sample["sample"])
    return "GREEN", "11 acknowledged observations with electrified water before release"


def presentation_device(sample):
    device=sample.get("graphicsDevice")
    if not isinstance(device,str) or not device.strip() or device.strip().lower() in ("unknown","none"):
        return "graphics device unavailable"
    if device.strip().lower() in ("null","nulldevice","null device"): return "NullDevice; no desktop pixels"
    if sample.get("cameraPresent") is not True: return "camera unavailable"
    return None


def hold_endpoint(samples, material):
    evidence=[]
    for sample in samples:
        native=target=drawn=clear=0
        rejects={}
        for definition in sample.get("defs") or []:
            for key,value in (definition.get("meshReject") or {}).items():
                if type(value) is int and value>=0: rejects[key]=rejects.get(key,0)+value
            for row in definition.get("cells") or []:
                if not isinstance(row,list) or len(row)!=6: continue
                native+=1
                active=material=="blood" or material=="water" and row[3] or material=="napalm" and row[2]
                target+=bool(active); drawn+=bool(active and row[5])
            clear+=len(definition.get("transparentCells") or [])
        device=sample.get("graphicsDevice")
        unavailable=presentation_device(sample)
        reason=("probe unavailable" if sample.get("observed") is not True else
                "no native target" if not target else
                unavailable if unavailable else
                "readable transparent triangles, not pixel evidence" if clear else
                "no positive camera/mesh witness" if not drawn else
                "partial mesh witness" if drawn<target else "target mesh witnessed; pixels not measured")
        evidence.append(dict(sample=sample.get("sample"),appliedCut=sample.get("appliedCut"),
                             native=native,converted=target,drawn=drawn,transparentTriangles=clear,presentation=reason,
                             cpuTransparentCells=clear,meshReject=rejects,desktopPixelsObserved=False,
                             camera=sample.get("cameraPresent"),device=device,
                             gun={k:sample.get(k) for k in ("gunMatches","sourceGunId","currentGunId","isFiring",
                                                           "shotCount","ammo","clip","onCooldown")}))
    return evidence


def compare_hold_cuts(samples,ticks,states):
    # A receipt synchronizes the request, not the simulation. Only an equal current cut
    # on both sides can close a divergent pair. Never hide the first observed delta.
    first=None; unresolved=None; unmatched=False; matched=0
    last={r:-1 for r in ROLES}
    for i,(h,c) in enumerate(zip(states["host"],states["client"])):
        cuts={r:samples[r][i].get("appliedCut") for r in ROLES}
        if any(type(k)!=int or k<samples[r][i]["cut"] or k<last[r] for r,k in cuts.items()):
            return "YELLOW",dict(reason="missing or regressed applied cut",sample=i+1,firstDifference=first)
        append=samples["host"][i].get("first",{}).get("append",{})
        if type(append.get("opId"))==int and cuts["host"]<append["opId"]:
            return "RED",dict(reason="host journal cut predates observed append",sample=i+1,
                              cuts=cuts,append=append["opId"],firstDifference=first)
        last=cuts
        aligned=(cuts["host"]==cuts["client"] and all(samples[r][i].get("phase")==0 and
                  samples[r][i].get("snapshot") is False for r in ROLES))
        same=h[3]==c[3]
        now=max(ticks[r][i]["tMonoMs"] for r in ROLES)
        if not same and first is None:
            hm={k:f for k,*f in h[3]}; cm={k:f for k,*f in c[3]}
            first=dict(sample=i+1,cuts=cuts,
                       cells=[dict(definition=k[0],defIndex=k[1],x=k[2],y=k[3],
                                   hostFlags=hm.get(k),clientFlags=cm.get(k))
                              for k in sorted(hm.keys()|cm.keys()) if hm.get(k)!=cm.get(k)],
                       hostOnly=len(h[0]-c[0]),clientOnly=len(c[0]-h[0]),
                       convertedHostOnly=len(h[1]-c[1]),convertedClientOnly=len(c[1]-h[1]))
        if unresolved is not None and (i-unresolved[0]>2 or now-unresolved[1]>1100):
            return "RED",dict(reason="native difference exceeded two samples/1100 ms",firstDifference=first,sample=i+1)
        if not same and unresolved is None: unresolved=(i,now)
        if same and aligned:
            matched+=1; unresolved=None
        unmatched=not aligned
    if unresolved is not None: return "RED",dict(reason="native difference did not converge before release",firstDifference=first)
    if not matched or unmatched: return "YELLOW",dict(reason="no final equal applied cut",firstDifference=first)
    return "GREEN",dict(matchedCuts=matched,firstDifference=first,maxWaitSamples=2,maxWaitMs=1100)


def _single(value):
    return struct.unpack("<f", struct.pack("<f", value))[0]


def op_supports(mark, key):
    # GoopOpWire ax/ay are subcell keys ONLY for cell ops. For shapes,
    # use native 0.25-world-unit lattice, as in GoopNativeAdapter.GoopOpCoversCell.
    name, index, gx, gy = key
    if index != mark["defIndex"]: return False
    k = mark["kind"]
    ax,ay,bx,by,cx=(mark[f] for f in ("x","y","bx","by","cx"))
    if k in (11,13): return (gx,gy)==(ax,ay)
    x,y=gx*0.25,gy*0.25
    if k==3: return min(ax,bx)<=x<=max(ax,bx) and min(ay,by)<=y<=max(ay,by)
    if k in (2,8,10):
        dx,dy=bx-ax,by-ay
        den=dx*dx+dy*dy
        t=0 if not den else min(1,max(0,((x-ax)*dx+(y-ay)*dy)/den))
        return cx>0 and (x-ax-t*dx)**2+(y-ay-t*dy)**2<cx*cx
    if k in (5,7):  # IgniteCircle / ElectrifyCircle: GoopTransformCirclePrefix
        # JSON round-trips Single inputs, but Python arithmetic is double.
        # Match each native Single operation before converting to integer bounds.
        grid=0.25
        try:
            ax,ay,r=map(_single,(ax,ay,bx))
            if not (math.ceil(_single(_single(ax-r)/grid))<=gx<math.floor(_single(_single(ax+r)/grid))
                    and math.ceil(_single(_single(ay-r)/grid))<=gy<math.floor(_single(_single(ay+r)/grid))): return False
            if k==5: return True  # Ignition visits the whole half-open box.
            # Electrification additionally clips by Vector2.sqrMagnitude.
            dx=_single(_single(gx)-_single(ax/grid))
            dy=_single(_single(gy)-_single(ay/grid))
            radius=_single(r/grid)
            return _single(_single(dx*dx)+_single(dy*dy))<=_single(radius*radius)
        except (OverflowError,struct.error):
            return False  # Not representable as a native circle.
    if k==0:  # GoopNativeAdapter.GoopOpCoversCell: strict creation disc in grid units.
        grid=0.25
        try:
            dx=_single(_single(gx)-_single(_single(ax)/grid))
            dy=_single(_single(gy)-_single(_single(ay)/grid))
            dist=_single(math.sqrt(_single(_single(dx*dx)+_single(dy*dy))))
            return dist<_single(_single(bx)/grid)
        except (OverflowError,struct.error):
            return False
    return k==1 and 0<=bx<=math.hypot(x-ax,y-ay)<=by


def sustained_evidence(streams, samples, ticks, actor, peer, tag, material):
    # Acknowledged pre-release observations only; this does not replace the settled grid/operation oracle.
    names={"water":{"water goop","watergoop","water"},"blood":{"blood goop","bloodgoop","blood"},
           "napalm":{"napalmgoopquickignite","napalmgoopshortlife","napalmgoopthatworks","napalm"}}
    same_samples={}
    reference = None
    diagnostics = {}
    unproved = None
    for role in (actor, peer):
        heads = [e["payload"] for e in streams[role] if e["type"]=="goop_begin" and e["payload"].get("caseId")==tag]
        if len(heads)!=1 or heads[0].get("valid") is not True:
            return "INVALID","missing valid baseline: "+role
        head=heads[0]
        opened=[e for e in streams[role] if e["type"]=="hold_open" and e["payload"].get("holdId")==tag]
        if type(head.get("holdSchema"))!=int or head["holdSchema"]!=2 or len(opened)!=1:
            return "RED","missing v2 window/schema"
        start=opened[0].get("frame")
        if type(start)!=int or start<0 or start>ticks[role][0]["frame"]:
            return "RED","invalid hold open"
        same_samples[role]=[]
        # Only observed cell/renderer pairs can attest a marker. Renderer IDs are process-local.
        known_cells=set(); known_draws=set(); indices=set()
        edges=[(i,e["type"]) for i,e in enumerate(streams[role]) if e["type"] in ("goop_begin","goop_end") and e["payload"].get("caseId")==tag]
        if [t for _,t in edges]!=["goop_begin","goop_end"] or any(not edges[0][0]<i<edges[1][0] for i,e in enumerate(streams[role]) if e["payload"].get("holdId")==tag):
            return "YELLOW","hold evidence outside case window"
        phases = {}
        for j,s in enumerate(samples[role]):
            ident=tuple(s.get(k) for k in ("session","epoch","floor","room","cut","actor","slot","pairBinding"))
            session,epoch,floor,room,cut,who,slot,binding=ident
            if (not wire_session(session) or not room or who!=actor or
                    not integer(epoch,1,U32) or not integer(floor,1,I32) or not integer(binding,1,U32) or not integer(cut,0,U32) or
                    any(type(head.get(k)) is not int for k in ("epoch","floor","pairBinding","cut","slot")) or
                    type(slot)!=int or not (slot==0 if actor=="host" else 1<=slot<=3) or
                    (room,cut,slot,who,session,epoch,floor,binding)!=tuple(head.get(k) for k in ("roomKey","cut","slot","actor","session","epoch","floor","pairBinding"))):
                return "INVALID","scope: "+role
            if "appliedCut" in s and not integer(s["appliedCut"],0,U32 if role=="client" else U64):
                return "RED","invalid applied cut"
            if reference is None: reference=ident
            if ident!=reference: return "INVALID","scope changed: "+role
            if s.get("observed") is not True or not isinstance(s.get("defs"),list): return "YELLOW","missing hold probe"
            if role==actor and (s.get("firing") is not True or s.get("synergy132") is not (material=="napalm")):
                return "INVALID","actor firing/synergy"
            if material is None and role==actor:
                old=samples[role][j-1].get("shotCount") if j else 0
                if (s.get("gunMatches") is not True or s.get("sourceGunId")!=384 or s.get("currentGunId")!=384
                        or s.get("isFiring") is not True
                        or type(old)!=int or type(s.get("shotCount"))!=int or s["shotCount"]<=old
                        or type(s.get("ammo"))!=int or type(s.get("clip"))!=int or type(s.get("onCooldown"))!=bool):
                    return "INVALID","dry control: no verified same-gun native emission in interval %d"%(j+1)
            cells=set(); converted=set(); visual=set(); flags=set()
            this_frame=ticks[role][j]["frame"]
            for d in s["defs"]:
                name=d.get("definition"); idx=d.get("defIndex")
                if (not isinstance(name,str) or material is None or name.casefold() not in names[material]
                    or d.get("sourceDefinition") is not True or type(idx)!=int or not 0<=idx<64):
                    return "RED","not the gun module's registered definition"
                coords=d.get("cells")
                if not isinstance(coords,list) or not coords: return "RED","missing native cells"
                indices.add(idx)
                renders=set()
                clear=d.get("transparentCells",[])
                if not isinstance(clear,list) or any(not isinstance(c,list) or len(c)!=2 or
                        any(type(n)!=int for n in c) for c in clear):
                    return "RED","bad transparent-cell witness"
                clear={tuple(c) for c in clear}
                native_coords=set()
                for row in coords:
                    if not isinstance(row,list) or len(row)!=6: return "RED","malformed live-cell witness"
                    x,y,burn,charge,frozen,renderer=row
                    key=(name,idx,x,y)
                    if (type(x)!=int or type(y)!=int or any(type(q)!=bool for q in (burn,charge,frozen))
                        or type(renderer)!=int or key in cells or frozen): return "RED","invalid cell/flags"
                    cells.add(key); known_cells.add(key); flags.add((key,burn,charge,frozen))
                    native_coords.add((x,y))
                    target=material=="blood" or material=="napalm" and burn or material=="water" and charge
                    if target: converted.add(key)
                    if (x,y) in clear and renderer: return "RED","contradictory CPU mesh evidence"
                    if (x,y) in clear and target and presentation_device(s) is None:
                        return "RED","readable transparent target mesh; not a desktop pixel observation"
                    if renderer:
                        renders.add(renderer); known_draws.add((this_frame,name,idx,x,y,renderer))
                        if target: visual.add(key)
                if not clear <= native_coords: return "RED","transparent cell not in native map"
                if type(d.get("drawableChunks"))!=int or d["drawableChunks"]!=len(renders):
                    return "RED","inconsistent per-cell chunk count"
            if material and not cells: return ("INVALID" if role==actor else "RED"),"no live state"
            if material and (not converted or visual!=converted or presentation_device(s) is not None):
                unproved="camera/mesh presentation unproved; see both endpoints"
            same_samples[role].append((cells,converted,visual,flags))
            first=s.get("first")
            if not isinstance(first,dict): return "YELLOW","missing stage telemetry"
            if material is None and first: return "RED","dry control generated goop activity"
            for k,mark in first.items():
                if (not isinstance(mark,dict) or type(mark.get("frame"))!=int or
                    not start<=mark["frame"]<=this_frame or k in phases and mark!=phases[k]):
                    return "RED","invalid or mutable first stage "+k
                if "opId" in mark and not integer(mark["opId"],1,U64): return "RED","invalid stage operation ID"
                if k in ("intentAccepted","intentSendCall") and (not integer(mark.get("intentSeq"),1,U32)
                        or not integer(mark.get("binding"),1,U32) or not integer(mark.get("floor"),1,0xffff)
                        or not integer(mark.get("slot"),1,3)): return "RED","invalid intent identity"
                if k in ("nativeCell","dirty","drawableChunk","electricChanged","electricAsync","electricAlreadyCharged"):
                    name=mark.get("definition"); x=mark.get("cellX"); y=mark.get("cellY")
                    if type(mark.get('defIndex'))!=int or type(x)!=int or type(y)!=int or (name,mark['defIndex'],x,y) not in known_cells:
                        return "RED","unbound native cell "+k
                    if k=="drawableChunk" and (type(mark.get("renderer"))!=int or
                        (mark["frame"],name,mark["defIndex"],x,y,mark["renderer"]) not in known_draws):
                        return "RED","unbound drawable cell/renderer"
                phases[k]=mark
        required=(["append","broadcast"] if role=="host" else ["enqueued","applied"])
        if actor=="client": required.append("intentAccepted" if role=="host" else "intentSendCall")
        if material:
            visual_stages=["drawableChunk"] if role=="client" and material=="water" else ["nativeCell","dirty","drawableChunk"]
            for k in visual_stages+required:
                if not isinstance(phases.get(k),dict):
                    if k=="drawableChunk" and unproved: continue
                    return "YELLOW","first unproved stage %s/%s"%(role,k)
            if actor=="client":
                mark=phases[required[-1]]
                if (mark.get("binding"),mark.get("slot"),mark.get("floor"))!=(binding,slot,floor): return "RED","wrong intent scope"
            for k in required[:2]:
                mark=phases[k]
                if (type(mark.get("opId"))!=int or mark["opId"]<=cut or type(mark.get("defIndex"))!=int or
                    mark["defIndex"] not in indices or type(mark.get("kind"))!=int or not 0<=mark["kind"]<=14 or any(type(mark.get(q)) not in (float,int) or
                    not math.isfinite(mark[q]) for q in ("x","y","bx","by","cx"))): return "RED","unbound stage "+k
        a,b=samples[role][0],samples[role][-1]
        ms=ticks[role][-1]["tMonoMs"]-ticks[role][0]["tMonoMs"]
        field="sentGoopBytes" if role=="host" else "admittedGoopBytes"
        if ms<=0 or any(type(s.get(field))!=int or s[field]<0 for s in samples[role]): return "YELLOW","missing traffic readings"
        diagnostics[role]=dict(first=phases,innerBytesPerSec=round(1000*(b[field]-a[field])/ms,1),
                               maxPending=max(s["pending"] for s in samples[role]),maxPendingAgeMs=max(s["pendingOldestMs"] for s in samples[role]),
                               maxUnsent=max(s["unsent"] for s in samples[role]),definitionMissDelta=b["definitionMisses"]-a["definitionMisses"],
                               snapshotPhases=sorted({s["phase"] for s in samples[role]}))
    if material:
        # Match actual operation coordinates, never infer a send from an Append or an apply from an enqueue.
        h,c=(diagnostics[r]["first"] for r in ROLES)
        chain=(h["append"],h["broadcast"],c["enqueued"],c["applied"])
        if len({tuple(z[k] for k in ("opId","defIndex","kind","x","y","bx","by","cx")) for z in chain})!=1:
            return "RED","mixed operation chain"
        if chain[0]["frame"]>chain[1]["frame"] or chain[2]["frame"]>chain[3]["frame"]:
            return "RED","local stage order"
        pre=c.get("applyBefore")
        signature=("opId","defIndex","kind","x","y","bx","by","cx")
        for stage in ("dirty","nativeCell"):
            z=c.get(stage)
            if material=="water" and z is None: continue
            delayed=material=="water" and z.get("async") is True
            if (z.get("opId")!=chain[3]["opId"] or z["frame"]<chain[2]["frame"] or
                    (z["frame"]<chain[3]["frame"] if delayed else z["frame"]>chain[3]["frame"])):
                return "RED","client witness outside operation: "+stage
        expected=set()
        if material in ("napalm","water"):
            op=chain[3]; modes=(5,8,13) if material=="napalm" else (7,10)
            if pre is None or op["kind"] not in modes:
                unproved="missing native conversion prerequisites"
            elif any(pre.get(k)!=op[k] for k in signature) or not chain[2]["frame"]<=pre["frame"]<=min([op["frame"]]+[c[k]["frame"] for k in ("dirty","nativeCell") if k in c]):
                return "RED","pre-apply observation belongs to another operation"
            elif (not isinstance(pre.get("definition"),str) or pre["definition"].casefold() not in names[material] or
                  pre.get("canIgnite" if material=="napalm" else "canElectrify") is not True or not isinstance(pre.get("cells"),list)):
                unproved="native conversion prerequisites not proved"
            else:
                before=set()
                for row in pre["cells"]:
                    if (not isinstance(row,list) or len(row)!=4 or type(row[0])!=int or type(row[1])!=int or
                        type(row[2])!=bool or type(row[3])!=bool or tuple(row[:2]) in before):
                        return "RED","invalid pre-apply native cell"
                    before.add(tuple(row[:2]))
                    key=(pre["definition"],op["defIndex"],row[0],row[1])
                    if not row[2] and row[3] and op_supports(op,key): expected.add(key)
                if not expected: unproved="no verified convertible native cell"
                if material=="water":
                    charged=pre.get("chargedBefore")
                    if charged is None: unproved="missing pre-apply electric state"
                    elif not isinstance(charged,list) or any(not isinstance(x,list) or len(x)!=2 or
                            any(type(y)!=int for y in x) or tuple(x) not in before for x in charged):
                        return "RED","invalid pre-charged coordinates"
                    else:
                        charged={tuple(x) for x in charged}
                        for k in ("electricChanged","electricAsync","electricAlreadyCharged"):
                            z=c.get(k)
                            if z is None: continue
                            pos=(z["cellX"],z["cellY"]); key=(z["definition"],z["defIndex"],*pos)
                            delayed=z.get("async")
                            if (z.get("opId")!=op["opId"] or z["defIndex"]!=op["defIndex"] or z["definition"]!=pre["definition"]
                                    or type(delayed)!=bool or type(z.get("beforeElectric"))!=bool or type(z.get("afterElectric"))!=bool
                                    or (z["frame"]<op["frame"] if delayed else not pre["frame"]<=z["frame"]<=op["frame"])):
                                return "RED","foreign or mistimed native electric witness: "+k
                            if k=="electricAsync" and not delayed: return "RED","not an asynchronous electric visit"
                            if k=="electricAlreadyCharged" and not (z["beforeElectric"] and z["afterElectric"]):
                                return "RED","incorrect already-charged witness"
                            if k=="electricChanged":
                                if z["beforeElectric"] or not z["afterElectric"]: return "RED","not a native electric transition"
                                if pos in charged or key not in expected:
                                    unproved="transition not a new eligible seed of this operation"
                                native=c.get("nativeCell")
                                if native is None or any(native.get(f)!=z.get(f) for f in ("opId","frame","definition","defIndex","cellX","cellY")):
                                    return "RED","electric write and native witness disagree"
                        changed=c.get("electricChanged")
                        if changed is None: unproved="no attributable uncharged-to-charged write"
                        elif changed["async"]:
                            visit=c.get("electricAsync")
                            if visit is None: unproved="delayed write lacks attributable electricAsync visit"
                            elif visit["frame"]>changed["frame"]: return "RED","async visit follows first delayed write"
                        diagnostics["electric"]={"prechargedInShape":sum(k[2:] in charged for k in expected),
                            "eligibleInShape":len(expected),"write":c.get("electricChanged"),
                            "async":c.get("electricAsync"),"alreadyCharged":c.get("electricAlreadyCharged"),"dirty":c.get("dirty")}

        if material in ("blood","water"):
            cut_status,cut_detail=compare_hold_cuts(samples,ticks,same_samples)
            diagnostics["cutComparison"]=cut_detail
            if cut_status!="GREEN": return cut_status,cut_detail
        else:
            for i,((ac,at,av,_),(bc,bt,bv,_)) in enumerate(zip(same_samples[actor],same_samples[peer]),1):
                if at!=bt: return "RED","converted footprints differ at sample %d"%i
                if ac!=bc: unproved="native footprint not aligned at sample %d"%i
        for role in ROLES:
            f=diagnostics[role]["first"]
            op=f["append" if role=="host" else "applied"]
            if expected:
                when=op["frame"]
                if role=="client" and material=="water": when=max(when,c.get("electricChanged",op)["frame"])
                if material=="water":
                    # A local first sample may still lead or trail the other endpoint. Check
                    # the first shared, settled, post-write cut with the identical FULL map.
                    after=next((j for j,(hs,cs) in enumerate(zip(samples["host"],samples["client"]))
                        if ticks["host"][j]["frame"]>=h["append"]["frame"] and
                        ticks["client"][j]["frame"]>=max(c["applied"]["frame"],c.get("electricChanged",c["applied"])["frame"])
                        and hs["appliedCut"]==cs["appliedCut"]>=op["opId"] and
                        all(s.get("phase")==0 and s.get("snapshot") is False for s in (hs,cs)) and
                        same_samples["host"][j][3]==same_samples["client"][j][3]),None)
                else:
                    after=next((j for j,e in enumerate(ticks[role]) if e["frame"]>=when),None)
                if after is None: unproved="no post-operation sample"
                elif not expected <= same_samples[role][after][1]:
                    if material=="water":
                        return "RED",dict(reason="eligible native cells not converted: "+role,
                                          sample=after+1,cutComparison=diagnostics["cutComparison"])
                    return "RED","eligible native cells not converted: "+role
            # Use the actual presentation frame, never the union of cells seen in this run.
            shown=f.get("drawableChunk")
            if shown is None: continue  # no positive draw witness => unproved above
            idx=next((j for j,e in enumerate(ticks[role]) if e["frame"]==shown["frame"]),None)
            if idx is None: return "RED","no matching presentation sample"
            _,target,visible,_=same_samples[role][idx]
            can_judge_presentation=presentation_device(samples[role][idx]) is None
            cell_stages=[k for k in ("dirty","drawableChunk","nativeCell") if k in f]
            if shown["frame"]<max([op["frame"]]+[f[k]["frame"] for k in cell_stages if k!="drawableChunk"]):
                return "RED","presentation precedes operation/native witnesses"
            for stage in cell_stages:
                z=f[stage]
                key=(z["definition"],z["defIndex"],z["cellX"],z["cellY"])
                if key not in target or not op_supports(op,key):
                    return "RED","stage outside converted operation footprint: "+role+"/"+stage
                # CPU geometry on a headless endpoint can identify the renderer
                # for its own cell, but cannot establish a presentation failure.
                if can_judge_presentation and key not in visible:
                    return "RED","presentation marker borrowed from another cell: "+stage
        if actor=="client":
            keys=("intentSeq","binding","slot","floor","x","y")
            if any(k not in c["intentSendCall"] or c["intentSendCall"][k]!=h["intentAccepted"].get(k) for k in keys):
                return "YELLOW","first intent not matched to acceptance"
    if unproved: diagnostics["unproved"]=unproved
    return ("YELLOW" if unproved else "GREEN"),diagnostics


def hold_cases(rows,version):
    if version=="legacy-608":
        # An explicitly requested historical replay may not downgrade versioned/new records.
        if any("holdSchema" in e["payload"] or
               (e["type"]=="hold_ground" and ("observed" in e["payload"] or
               e["payload"].get("holdId") not in ("goop_608_host","goop_608_client")))
               for group in rows.values() for e in group):
            return {"hold_schema":("RED","not a legacy 608 archive")}
        return {"hold_608_"+r:grade_hold(rows,r) for r in ROLES}
    return {"hold_%s_%s"%(n,r):grade_hold(rows,r,n) for n in GROUND if n!=196 for r in ROLES}


def main():
    p=argparse.ArgumentParser()
    p.add_argument("--run-dir",type=Path,required=True)
    p.add_argument("--launcher-exit",type=int)
    p.add_argument("--seed",type=int)
    p.add_argument("--sustained",action="store_true")
    p.add_argument("--archive-version",choices=("legacy-608","v2"),default="v2")
    a=p.parse_args()
    d=a.run_dir
    rows,results={},{}
    for r in ROLES:
        rows[r],errors=read_role(d,r)
        if errors: results[r]=("RED",str(errors))
    m=strict_json((d/"run.json").read_text(encoding="utf-8-sig"))
    for j,v in enumerate(validate_duo(m,rows,a.launcher_exit,"gun_goop")):
        results[f"gate{j}"]=(v["status"],v["detail"])
    if a.seed and m.get("seed")!=a.seed: results["seed"]=("INVALID","seed")
    for n in GROUND:
        for r in ROLES:
            results[f"{n}_{r}"]=grade(rows,n,r)
    if a.sustained: results.update(hold_cases(rows,a.archive_version))
    worst=max((v[0] for v in results.values()),key=RANK.index)
    report=json.dumps(dict(status=worst,cases=results),indent=2)
    print(report)
    (d/"gun_goop_report.json").write_text(report,encoding="utf8")
    return {"GREEN":0,"RED":1,"INVALID":3,"YELLOW":2}[worst]


if __name__=="__main__":
    try: sys.exit(main())
    except (OSError,KeyError,TypeError,ValueError,AttributeError) as exc:
        print("YELLOW",exc)
        sys.exit(2)
