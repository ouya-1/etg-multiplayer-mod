"""Native ground delta, independent of projectile and transport counters."""
import argparse
import json
import math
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


def grade_hold(streams, actor):
    tag = "goop_608_" + actor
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
    for role in (actor, peer):
        for sample in samples[role]:
            if role == actor and sample.get("firing") is not True:
                return "YELLOW", "native firing interrupted at sample %s" % sample["sample"]
            if not 0 < sample.get("electric", 0) <= sample.get("water", 0):
                return ("INVALID" if role == actor else "RED"), "no electrified water on %s at sample %s" % (role, sample["sample"])
    return "GREEN", "11 acknowledged observations with electrified water before release"


def main():
    p=argparse.ArgumentParser()
    p.add_argument("--run-dir",type=Path,required=True)
    p.add_argument("--launcher-exit",type=int)
    p.add_argument("--seed",type=int)
    p.add_argument("--sustained",action="store_true")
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
            if a.sustained and n == 608:
                results[f"hold_{r}"]=grade_hold(rows,r)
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
