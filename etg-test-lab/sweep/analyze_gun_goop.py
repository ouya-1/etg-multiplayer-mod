"""Native ground delta, independent of projectile and transport counters."""
import argparse
import json
import math
import struct
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from sweep_gates import read_role, strict_json, validate_duo

ROLES = ("host","client")
GROUND = {384:None,132:"napalm",333:"blood",608:"water",196:"oil"}
RANK = ["GREEN","YELLOW","INVALID","RED"]


def grade(streams, test, actor):
    tag = f"goop_{test}_{actor}"
    grids, ops, ids = {}, {}, []
    stale = 0
    for role in ROLES:
        rows = [(e["type"],e["payload"]) for e in streams[role] if e["payload"].get("caseId")==tag]
        tags = [t for t,p in rows if t not in ("goop_op","goop_ops")]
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
        if type(cut)!=int or cut<0: return "INVALID","operation cut"
        ids.append((head["roomKey"],head.get("slot"),fenced,cut))
        if head.get("gun")!=(384 if test==132 else test) or head.get("actor")!=actor:
            return "RED","wrong gun or direction"
        if rows[-1][1].get("cleaned") is not True:
            return "RED","cleanup"
        grids[role],ops[role]={},{}
        total = applied = 0
        pressed = False
        for t,p in rows:
            if t=="goop_fire" and p.get("fired") is not True:
                return "INVALID","attack"
            if t=="goop_key":
                if fenced and p.get("unlit") is not True: return "RED","no unlit oil before key"
                if (p.get("pressed") is not True or p.get("full") is not True
                        or type(p.get("reload"))!=bool):
                    return "INVALID","reload key"
                pressed = True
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
                    if (type(k)!=int or k<=0 or type(kind)!=int or not 0<=kind<=14
                            or type(index)!=int or not 0<=index<64 or type(ok)!=bool
                            or any(type(v) not in (int,float) or not math.isfinite(v) for v in (x,y))):
                        return "RED","invalid operation"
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
        if list(grids[role])!=["base","laid","after"] or grids[role]["base"]:
            return "INVALID","baseline"
    if ids[0]!=ids[1] or type(ids[0][1])!=int or not (ids[0][1]==0 if actor=="host" else 1<=ids[0][1]<=3):
        return "INVALID","pair identity"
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
    if test in (132,196,608) and not any(after[k][int(test==608)] for k in laid.keys() & after.keys()):
        return "RED","missing conversion"
    if not all(ops.values()): return "YELLOW","missing applied operation"
    # Only the water flood can converge via fewer applied transforms than publications.
    # All attempts still have to match host id/kind/definition/coordinates above.
    if test!=608 and ops["host"]!=ops["client"]: return "RED","replay mismatch"
    if fenced or ops["host"]!=ops["client"]:
        created = {i for kind,i,x,y in ops["client"].values() if kind in (0,1,2,3,11)}
        if not created: return "RED","missing applied creation"
        if test in (608,196):
            # #196's native key path is IgniteGoopsLine; a later spreading cell
            # (kind 13) alone cannot prove that the key caused ignition.
            kinds = (7,10) if test==608 else (8,)
            if not any(kind in kinds and i in created for kind,i,x,y in ops["client"].values()):
                return "RED","missing applied conversion"
    return "GREEN",f"{len(laid)} cells, {len(ops['client'])}/{len(ops['host'])} applied, {stale} stale"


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
        return sustained_evidence(streams, samples, ticks, actor, peer, tag, GROUND[test])
    for role in (actor, peer):
        for sample in samples[role]:
            if role == actor and sample.get("firing") is not True:
                return "YELLOW", "native firing interrupted at sample %s" % sample["sample"]
            if not 0 < sample.get("electric", 0) <= sample.get("water", 0):
                return ("INVALID" if role == actor else "RED"), "no electrified water on %s at sample %s" % (role, sample["sample"])
    return "GREEN", "11 acknowledged observations with electrified water before release"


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
            if (not isinstance(session,str) or not session.strip("0-") or not room or who!=actor or
                    any(type(x)!=int or x<=0 for x in (epoch,floor,binding)) or type(cut)!=int or cut<0 or
                    type(slot)!=int or not (slot==0 if actor=="host" else 1<=slot<=3) or
                    (room,cut,slot,who,session,epoch,floor,binding)!=tuple(head.get(k) for k in ("roomKey","cut","slot","actor","session","epoch","floor","pairBinding"))):
                return "INVALID","scope: "+role
            if reference is None: reference=ident
            if ident!=reference: return "INVALID","scope changed: "+role
            if s.get("observed") is not True or not isinstance(s.get("defs"),list): return "YELLOW","missing hold probe"
            if role==actor and (s.get("firing") is not True or s.get("synergy132") is not (material=="napalm")):
                return "INVALID","actor firing/synergy"
            cells=set(); converted=set(); visual=set()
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
                    cells.add(key); known_cells.add(key)
                    native_coords.add((x,y))
                    target=material=="blood" or material=="napalm" and burn or material=="water" and charge
                    if target: converted.add(key)
                    if (x,y) in clear and (target or renderer): return "RED","readable transparent target or contradictory renderer"
                    if renderer:
                        renders.add(renderer); known_draws.add((this_frame,name,idx,x,y,renderer))
                        if target: visual.add(key)
                if not clear <= native_coords: return "RED","transparent cell not in native map"
                if type(d.get("drawableChunks"))!=int or d["drawableChunks"]!=len(renders):
                    return "RED","inconsistent per-cell chunk count"
            if material and not cells: return ("INVALID" if role==actor else "RED"),"no live state"
            if material and (not converted or visual!=converted):
                unproved="unreadable/out-of-camera converted cells: "+role
            same_samples[role].append((cells,converted,visual))
            first=s.get("first")
            if not isinstance(first,dict): return "YELLOW","missing stage telemetry"
            if material is None and first: return "RED","dry control generated goop activity"
            for k,mark in first.items():
                if (not isinstance(mark,dict) or type(mark.get("frame"))!=int or
                    not start<=mark["frame"]<=this_frame or k in phases and mark!=phases[k]):
                    return "RED","invalid or mutable first stage "+k
                if k in ("nativeCell","dirty","drawableChunk"):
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
            for k in ["nativeCell","dirty","drawableChunk"]+required:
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
            z=c[stage]
            if z.get("opId")!=chain[3]["opId"] or not chain[2]["frame"]<=z["frame"]<=chain[3]["frame"]:
                return "RED","client witness outside operation: "+stage
        expected=set()
        if material in ("napalm","water"):
            op=chain[3]; modes=(5,8,13) if material=="napalm" else (7,10)
            if pre is None or op["kind"] not in modes:
                unproved="missing native conversion prerequisites"
            elif any(pre.get(k)!=op[k] for k in signature) or not chain[2]["frame"]<=pre["frame"]<=min(c["dirty"]["frame"],c["nativeCell"]["frame"]):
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
        for i,((ac,at,av),(bc,bt,bv)) in enumerate(zip(same_samples[actor],same_samples[peer]),1):
            if at!=bt: return "RED","converted footprints differ at sample %d"%i
            if ac!=bc: unproved="native footprint not aligned at sample %d"%i
        for role in ROLES:
            f=diagnostics[role]["first"]
            op=f["append" if role=="host" else "applied"]
            if expected:
                after=next((j for j,e in enumerate(ticks[role]) if e["frame"]>=op["frame"]),None)
                if after is None: unproved="no post-operation sample"
                elif not expected <= same_samples[role][after][1]:
                    return "RED","eligible native cells not converted: "+role
            # Use the actual presentation frame, never the union of cells seen in this run.
            shown=f.get("drawableChunk")
            if shown is None: continue  # no positive draw witness => unproved above
            idx=next((j for j,e in enumerate(ticks[role]) if e["frame"]==shown["frame"]),None)
            if idx is None: return "RED","no matching presentation sample"
            _,target,visible=same_samples[role][idx]
            if shown["frame"]<max(op["frame"],f["dirty"]["frame"],f["nativeCell"]["frame"]):
                return "RED","presentation precedes operation/native witnesses"
            for stage in ("dirty","drawableChunk","nativeCell"):
                z=f[stage]
                key=(z["definition"],z["defIndex"],z["cellX"],z["cellY"])
                if key not in target or not op_supports(op,key):
                    return "RED","stage outside converted operation footprint: "+role+"/"+stage
                if key not in visible:
                    # There IS a positive renderer marker; do not let some other
                    # cell discharge the obligation for the claimed dirty/native witness.
                    return "RED","presentation marker borrowed from another cell: "+stage
        if actor=="client":
            keys=("intentSeq","binding","slot","floor","x","y")
            if any(k not in c["intentSendCall"] or c["intentSendCall"][k]!=h["intentAccepted"].get(k) for k in keys):
                return "YELLOW","first intent not matched to acceptance"
    return ("YELLOW",unproved) if unproved else ("GREEN",diagnostics)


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
