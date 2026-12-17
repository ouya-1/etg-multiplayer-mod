"""Native ground delta, independent of projectile and transport counters."""
import argparse
import json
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
    for role in ROLES:
        rows = [(e["type"],e["payload"]) for e in streams[role] if e["payload"].get("caseId")==tag]
        tags = [t for t,p in rows if t!="goop_op"]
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
        ids.append((head["roomKey"],head.get("slot")))
        if head.get("gun")!=(384 if test==132 else test) or head.get("actor")!=actor:
            return "RED","wrong gun or direction"
        if rows[-1][1].get("cleaned") is not True:
            return "RED","cleanup"
        grids[role],ops[role]={},{}
        for t,p in rows:
            if t=="goop_fire" and p.get("fired") is not True:
                return "INVALID","attack"
            if t=="goop_key" and (p.get("pressed") is not True or p.get("full") is not True):
                return "INVALID","reload key"
            if t=="goop_op":
                k=p.get("opId")
                if type(k)!=int or k<=0 or k in ops[role] or p.get("applied") is not True:
                    return "RED","invalid operation or replay"
                ops[role][k]=tuple(p[f] for f in ("kind","index","x","y"))
            if t=="goop_grid":
                if p.get("ready") is not True or not isinstance(p.get("cells"),list):
                    return "YELLOW","probe unavailable"
                cells={}
                for name,x,y,burn,electric,freeze in p["cells"]:
                    if not name or any(type(n)!=int for n in (x,y)) or any(type(v)!=bool for v in (burn,electric,freeze)):
                        return "YELLOW","incomplete cell"
                    key=(name.lower(),x,y)
                    if key in cells: return "RED","duplicate cell"
                    cells[key]=(burn,electric,freeze)
                grids[role][p["phase"]]=cells
        if list(grids[role])!=["base","laid","after"] or grids[role]["base"]:
            return "INVALID","baseline"
    if ids[0]!=ids[1] or type(ids[0][1])!=int or not (ids[0][1]==0 if actor=="host" else 1<=ids[0][1]<=3):
        return "INVALID","pair identity"
    if grids["host"]!=grids["client"]: return "RED","ground mismatch"
    laid,after=grids["host"]["laid"],grids["host"]["after"]
    if test==384:
        return ("RED","unexpected ground") if laid or after else ("GREEN","dry control")
    if not laid or not after: return "RED","trigger without new ground"
    if any(GROUND[test] not in k[0] or v[2] for d in (laid,after) for k,v in d.items()):
        return "RED","definition or freeze mismatch"
    if test==196 and any(v[0] for v in laid.values()): return "RED","burn before key"
    if test in (132,196,608) and not any(after[k][int(test==608)] for k in laid.keys() & after.keys()):
        return "RED","missing conversion"
    if not all(ops.values()): return "YELLOW","missing operation"
    if ops["host"]!=ops["client"]: return "RED","replay mismatch"
    return "GREEN",f"{len(laid)} cells, {len(ops['host'])} ops"


def main():
    p=argparse.ArgumentParser()
    p.add_argument("--run-dir",type=Path,required=True)
    p.add_argument("--launcher-exit",type=int)
    p.add_argument("--seed",type=int)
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
