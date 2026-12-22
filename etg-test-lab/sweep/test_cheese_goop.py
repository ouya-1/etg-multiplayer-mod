from copy import deepcopy
from analyze_item_sweep import cheese,quantity
from analyze_gun_goop import GROUND,grade,grade_hold,hold_cases,ROLES
from analyze_sweep import witness_count,loop_closed,shot_path

def fixture(n,a,batches=None):
    streams={}
    for role in ROLES:
        h=dict(caseId=f"goop_{n}_{a}",gun=384 if n==132 else n,actor=a,slot=int(a=="client"),roomKey="A")
        rows=streams[role]=[]
        def emit(t,**p):
            rows.append(dict(seq=len(rows)+1,type="goop_"+t,payload=dict(h,**p)))
        counts = {}
        if batches is not None:
            h["cut"] = 100
            counts = dict(ops=0,applied=0)
        def batch(items):
            for i in range(0,len(items),128):
                emit("ops",items=deepcopy(items[i:i+128]))
            counts["ops"] += len(items)
            counts["applied"] += sum(op[5] for op in items)
        emit("begin",valid=True)
        emit("grid",ready=True,baseline=0,cells=[],phase="base",**counts)
        if role==a: emit("fire",fired=True)
        if batches is not None:
            native = [] if n==384 else [[101,11,3,1,2,True]]
            if n==608: native.append([102,10,3,1.5,2,True])
            batch(batches.get(role,native))
        elif n!=384: emit("op",opId=1,kind=2,index=3,x=1,y=2,applied=True)
        for phase in ("laid","after"):
            if phase=="after" and n==196 and batches is not None:
                batch([[102,8,3,1,2,True]])
            fire=n==132 or n==196 and phase=="after"
            emit("grid",ready=True,baseline=0,phase=phase,cells=[] if n==384 else [[GROUND[n],1,2,fire,n==608,False]],**counts)
            if phase=="laid" and n==196 and role==a: emit("key",full=True,pressed=True,reload=False,unlit=True)
        emit("end",cleaned=True)
    return streams

for n in GROUND:
    for actor in ROLES:
        data=fixture(n,actor)
        assert grade(data,n,actor)[0]=="GREEN"
        x=deepcopy(data)
        x["host"][0]["payload"]["valid"]=False
        assert grade(x,n,actor)[0]=="INVALID"
        data["client"][-2]["payload"]["cells"]=[["wrong",1,2,False,False,True]]
        assert grade(data,n,actor)[0]=="RED"
        data["client"]=[]
        assert grade(data,n,actor)[0]=="YELLOW"

def payload(data,role,kind,phase=None):
    return next(r["payload"] for r in data[role] if r["type"]=="goop_"+kind and r["payload"].get("phase")==phase)

checks = 0
def expect(data,n,actor,status):
    global checks
    result=grade(data,n,actor)
    assert result[0]==status,(n,actor,status,result)
    checks+=1

for n in GROUND:
    for actor in ROLES:
        data=fixture(n,actor,{})
        expect(data,n,actor,"GREEN")
        payload(data,"client","grid","base")["baseline"]=520  # A delta of [] is NOT a dry room.
        expect(data,n,actor,"INVALID")

for actor in ROLES:
    for n,flag in ((608,4),(196,3)):
        data=fixture(n,actor,{})
        for role in ROLES:
            for phase in ("laid","after"):
                cells=payload(data,role,"grid",phase)["cells"]
                cells.append([GROUND[n],2,2,*cells[0][3:]])
        if n==608:
            payload(data,"client","grid","laid")["cells"][1][4]=False  # one cell behind
        expect(data,n,actor,"GREEN")
        # Both peers still have a converted cell: even a single frontier difference at after is RED.
        for phase,field,value in (("laid",1,3),("after",1,3),("after",flag,False)):
            x=deepcopy(data)
            payload(x,"client","grid",phase)["cells"][1][field]=value
            expect(x,n,actor,"RED")
        x=deepcopy(data)
        for i,role in enumerate(ROLES): payload(x,role,"grid","after")["cells"][i][flag]=False
        expect(x,n,actor,"RED")  # equal totals, different converted coordinates
        for role in ROLES: payload(data,role,"grid","laid")["cells"]=[]
        expect(data,n,actor,"RED")
    for field,value in ((0,"oil"),(3,True),(5,True)):
        data=fixture(608,actor,{})
        payload(data,"client","grid","laid")["cells"][0][field]=value
        expect(data,608,actor,"RED")
    for phase,flag,value in (("laid",3,True),("after",3,False)):
        data=fixture(196,actor,{})
        for role in ROLES: payload(data,role,"grid",phase)["cells"][0][flag]=value
        expect(data,196,actor,"RED")
    for field,status in (("pressed","INVALID"),("full","INVALID"),("unlit","RED")):
        data=fixture(196,actor,{})
        payload(data,actor,"key")[field]=False
        expect(data,196,actor,status)
    data=fixture(196,actor,{})
    del payload(data,actor,"key")["reload"]
    expect(data,196,actor,"INVALID")
    data=fixture(196,actor,{})
    for role in ROLES: data[role][-3]["payload"]["items"][0][1]=13  # fire spread without the reload line
    expect(data,196,actor,"RED")
    data=fixture(196,actor,{})
    for role in ROLES: payload(data,role,"ops")["items"][0][1]=8  # ignition before the key
    expect(data,196,actor,"RED")
    data=fixture(608,actor,{})
    for role in ROLES: payload(data,role,"grid","after")["cells"][0][4]=False
    expect(data,608,actor,"RED")
    data=fixture(608,actor,{})
    for role in ROLES: payload(data,role,"grid","after")["cells"][0][0]="oil"
    expect(data,608,actor,"RED")

# An actual-size water burst: a refused line, its retry, and gaps
# repaired by terrain convergence. Every current id still has to match its publication.
host=[[101,11,2,1,2,True]]+[[k,10,2,1.5,k,True] for k in range(102,3379)]
stale=[[99,13,0,1,2,True],[100,12,0,1,2,False]]
client=[host[0],host[1][:-1]+[False],host[1]]+host[3::2]
data=fixture(608,"client",dict(host=host,client=client))
assert sum(r["type"]=="goop_ops" for r in data["host"])==26
expect(data,608,"client","GREEN")
assert "0 stale" in grade(data,608,"client")[1]
expect(fixture(608,"client",dict(host=host,client=stale+client)),608,"client","RED")
for field,value in ((0,9999),(1,8),(2,3),(3,99),(4,99),(5,1)):
    x=deepcopy(data)
    payload(x,"client","ops")["items"][4][field]=value
    expect(x,608,"client","RED")
x=deepcopy(data)
x["client"].remove([r for r in x["client"] if r["type"]=="goop_ops"][1])
expect(x,608,"client","YELLOW")
for items,status in ((stale,"RED"),([op[:-1]+[False] for op in host[:2]],"YELLOW"),
                     ([host[0],host[1][:-1]+[False]],"RED"),(host[:2]+[host[1]],"RED")):
    expect(fixture(608,"host",dict(host=host[:2],client=items)),608,"host",status)
data=fixture(608,"host",{})
payload(data,"client","begin")["cut"]=99
expect(data,608,"host","INVALID")
data=fixture(333,"client",dict(host=host[:2],client=host[:1]))
expect(data,333,"client","RED")  # never relax other guns to water's subset rule
data=fixture(608,"client",{})
payload(data,"host","grid","after")["applied"]=0
expect(data,608,"client","YELLOW")
data=fixture(384,"host",dict(host=host[:1],client=host[:1]))
expect(data,384,"host","RED")

for wire in (-1,0,1,65535,65536):
    h=dict(wire=wire,slot=1,txn=1,floor=1,variant="frozen",IsFrozen=True,eligible=True,erases=1,rewards=1)
    c=dict(h,contact=True,colliding=False,retired=True,beforeCleanup=True)
    assert cheese(h,c)[0]==("GREEN" if 0<=wire<=65535 else "RED")
    assert cheese(h,dict(c,retired=False))[0]=="RED"
assert cheese(dict(sent=2,acc=1,exec=1,eff=0),{})[0]=="YELLOW"
for pid,n in ((241,3),(287,2)):
    for k in (1,n,n+1):
        assert quantity(pid,dict(hostProj=n),dict(shot77=0,shadowProj=k))[0]==("GREEN" if k==n else "RED")
    assert quantity(pid,{}, {})[0]=="YELLOW"
rows=[dict(type=t,seq=i,payload=dict(caseId="x",op=op,playingId=3,emitterId=4,eventName="play_loop")) for i,(t,op) in enumerate([("case_begin",""),("audio_event","post"),("audio_event","stop_id"),("case_end","")])]
assert loop_closed(rows,"x") and not loop_closed(rows[:2],"x") and not loop_closed([],"x")
for actor in ROLES:
    peer = "client" if actor == "host" else "host"
    tag = "goop_608_" + actor
    hold = {role: [dict(type="hold_ground", frame=index, tMonoMs=index*500+int(role!=actor), payload=dict(holdId=tag, sample=index, firing=role==actor,
                    water=12, electric=10)) for index in range(1,12)] for role in ROLES}
    hold[actor].append(dict(type="hold_release", tMonoMs=6010, payload=dict(holdId=tag, heldMs=6010, seen=11)))
    assert grade_hold(hold, actor)[0] == "GREEN"
    delayed = deepcopy(hold)
    delayed[peer][0]["frame"] = 2
    assert grade_hold(delayed, actor)[0] == "YELLOW"
    delayed[peer][0].update(frame=1, tMonoMs=1000)
    assert grade_hold(delayed, actor)[0] == "YELLOW"
    hold[peer][5]["payload"]["electric"] = 0
    assert grade_hold(hold, actor)[0] == "RED"
    hold[actor][-1]["payload"]["seen"] = 10
    assert grade_hold(hold, actor)[0] == "YELLOW"
    visual = dict(caseId="test", wire=3, layer=10, drawing=True, alpha=255, seenByCamera=False)
    shots = {actor: [dict(type="shot_native", payload=dict(caseId="test", instance=4)),
                     dict(type="shot_capture", payload=dict(caseId="test", instance=4, wire=3, template=130)),
                     dict(type="shot_sent", payload=dict(caseId="test", wire=3))],
             peer: [dict(type="shot_visual", payload=visual)]}
    assert not shot_path(shots, "test", actor)[0]["drawn"]
    visual.update(layer=22, seenByCamera=True)
    assert shot_path(shots, "test", actor)[0]["drawn"]
    visual["wire"] = 4
    paths = shot_path(shots, "test", actor)
    assert len(paths) == 2 and not paths[0]["drawn"] and not paths[1]["native"]
# New native hold schema. Distinct real sample frames and pre-release peer receipts,
# not eleven copies of the eventual post-release grid.
def observed_hold(test,actor):
    material=GROUND[test]; tag=f"goop_{test}_{actor}"; out={}
    asset={"blood":"Blood Goop","water":"Water Goop","napalm":"NapalmGoopThatWorks"}.get(material)
    for role in ROLES:
        h=dict(caseId=tag,valid=True,roomKey="room",cut=100,slot=int(actor=="client"),actor=actor,
               session="session",epoch=3,floor=1,pairBinding=12,holdSchema=2)
        rows=out[role]=[dict(type="goop_begin",frame=0,tMonoMs=0,payload=h)]
        rows.append(dict(type="hold_open",frame=0,tMonoMs=1,payload=dict(holdId=tag)))
        rid=-21 if role=="host" else -42
        op=dict(frame=1,opId=101,defIndex=2,kind={"napalm":5,"water":7}.get(material,0),x=1.,y=1.25,bx=.5,by=0.,cx=0.)
        intent=dict(frame=1,intentSeq=2,binding=12,slot=1,floor=1,x=4,y=5)
        cell=dict(frame=1,definition=asset,defIndex=2,cellX=4,cellY=5)
        if role=="client": cell["opId"]=op["opId"]
        first={"nativeCell":cell.copy(),"dirty":cell.copy(),"drawableChunk":dict(cell,renderer=rid)}
        for k in (("append","broadcast") if role=="host" else ("enqueued","applied")): first[k]=dict(op)
        if role=="client" and material in ("water","napalm"):
            first["applyBefore"]=dict(op,definition=asset,canIgnite=material=="napalm",canElectrify=material=="water",cells=[[4,5,False,True],[4,6,False,True]])
        if actor=="client": first["intentAccepted" if role=="host" else "intentSendCall"]=intent
        for i in range(1,12):
            defs=[] if material is None else [dict(definition=asset,defIndex=2,sourceDefinition=True,cells=[[4,5+j,material=="napalm",material=="water",False,rid] for j in range(i+1)],drawableChunks=1)]
            p=dict(holdId=tag,sample=i,room="room",cut=100,slot=h["slot"],actor=actor,session="session",
                   epoch=3,floor=1,pairBinding=12,observed=True,firing=role==actor,synergy132=material=="napalm",
                   defs=defs,first=deepcopy(first) if material else {},pending=0,pendingOldestMs=0,unsent=0,
                   definitionMisses=0,phase=0,sentGoopBytes=60*i,admittedGoopBytes=60*i)
            rows.append(dict(type="hold_ground",frame=i,tMonoMs=i*500+int(role!=actor),payload=p))
        if role==actor: rows.append(dict(type="hold_release",frame=15,tMonoMs=6000,payload=dict(holdId=tag,heldMs=6000,seen=11)))
        rows.append(dict(type="goop_end",frame=16,tMonoMs=6100,payload=h.copy()))
    return out

s5checks=0
def hold_expect(data,actor,test,status):
    global s5checks
    got=grade_hold(data,actor,test)
    assert got[0]==status,(actor,test,got,status)
    s5checks+=1
for actor in ROLES:
    peer="client" if actor=="host" else "host"
    for n in (384,132,333,608):
        d=observed_hold(n,actor)
        hold_expect(d,actor,n,"GREEN")
        d[peer][6]["payload"]["pairBinding"]+=1
        hold_expect(d,actor,n,"INVALID")
    d=observed_hold(384,actor)
    d[peer][2]["payload"]["defs"]=[dict(definition="napalm",cells=[[3,4]],burn=1,charge=0,drawableChunks=1)]
    hold_expect(d,actor,384,"RED")
    for key,val,role,status in (("floor",2,peer,"INVALID"),("synergy132",False,actor,"INVALID"),("observed",False,peer,"YELLOW")):
        d=observed_hold(132,actor); d[role][2]["payload"][key]=val
        hold_expect(d,actor,132,status)
    d=observed_hold(333,actor)
    for e in d[peer]:
        if e["type"]!="hold_ground": continue
        p=e["payload"]; p["first"].pop("drawableChunk"); g=p["defs"][0]
        g["drawableChunks"]=0
        for row in g["cells"]: row[5]=0  # unreadable/out of view, no transparency observation
    hold_expect(d,actor,333,"YELLOW")
    d=observed_hold(608,actor); del d[peer][3]
    hold_expect(d,actor,608,"YELLOW")
    d=observed_hold(333,actor); d[peer][4]["payload"]["defs"]=[] # updates only after release cannot pass
    hold_expect(d,actor,333,"RED")
    for bad in ("moved","lookalike","wrong-definition","empty","late","wrong-cell","wrong-renderer",
                "split-chain","wrong-index","only-transparent-converted","drop-version",
                "peer-partial-conversion","translated-chain","dirty-neighbour","dirty-undrawn-in-shape","one-transparent"):
        d=observed_hold(132,actor)
        for r in ROLES:
            for e in d[r]:
                p=e["payload"]
                if e["type"]=="goop_begin" and bad=="drop-version": p.pop("holdSchema")
                if e["type"]!="hold_ground": continue
                marks=p["first"]; g=p["defs"][0]
                if bad=="moved" and r==peer:
                    for j,v in enumerate(g["cells"]): v[:2]=[900+j,900]
                    for k in ("nativeCell","dirty","drawableChunk"): marks[k].update(cellX=900,cellY=900)
                if bad=="lookalike": g["definition"]="not_napalm"
                if bad=="wrong-definition": g["sourceDefinition"]=False
                if bad=="empty": marks["nativeCell"]={}
                if bad=="late": marks["drawableChunk"]["frame"]=99999
                if bad=="wrong-cell": marks["dirty"]["cellX"]=775
                if bad=="wrong-renderer": marks["drawableChunk"]["renderer"]=-999
                if bad=="split-chain":
                    marks["append" if r=="host" else "applied"].update(opId=234,x=775,y=991)
                if bad=="wrong-index":
                    marks["broadcast" if r=="host" else "enqueued"]["defIndex"]=44
                if bad=="peer-partial-conversion" and r==peer:
                    for row in g["cells"][1:]: row[2]=False
                if bad=="translated-chain":
                    for k in ("append","broadcast") if r=="host" else ("enqueued","applied"):
                        marks[k].update(x=900.,y=900.)
                if bad=="dirty-neighbour":
                    g["cells"].append([5,5,False,False,False,0])
                    marks["dirty"].update(cellX=5,cellY=5)
                if bad=="dirty-undrawn-in-shape":
                    # A wide circle covers both: the *other* converted cell's
                    # visible triangle cannot back the claimed dirty witness.
                    for k in ("append","broadcast") if r=="host" else ("enqueued","applied"):
                        marks[k]["bx"]=1.0
                    g["cells"].append([5,5,True,False,False,0])
                    marks["dirty"].update(cellX=5,cellY=5)
                if bad=="one-transparent" and len(g["cells"])>1:
                    v=g["cells"][-1]; v[5]=0; g["transparentCells"]=[v[:2]]
                if bad=="only-transparent-converted":
                    g["transparentCells"]=[g["cells"][0][:2]]
                    g["cells"][0][5]=0 # converted but not drawn
                    for row in g["cells"][1:]: row[2]=False
                    g["cells"].append([10,10,False,False,False,-11])
                    g["drawableChunks"]=len({row[5] for row in g["cells"] if row[5]})
        hold_expect(d,actor,132,"RED")
    # Both directions: each counterexample retains a matching chain and valid samples.
    for bad,want in (("shared-partial","RED"),("early-dirty","RED"),("early-nativeCell","RED"),
                     ("wrong-op","RED"),("same-name-other-index","RED"),("no-before","YELLOW"),
                     ("unknown-eligibility","YELLOW")):
        d=observed_hold(132,actor)
        for r in ROLES:
            for e in d[r]:
                if e["type"]!="hold_ground": continue
                p=e["payload"]; marks=p["first"]; g=p["defs"][0]
                if bad=="shared-partial": g["cells"][1][2]=False
                if bad.startswith("early-") and r=="client": marks[bad[6:]]["frame"]=0
                if bad=="wrong-op" and r=="client": marks["dirty"]["opId"]+=1
                if bad=="no-before" and r=="client": marks.pop("applyBefore")
                if bad=="unknown-eligibility" and r=="client": marks["applyBefore"]["canIgnite"]=None
                if bad=="same-name-other-index":
                    other=deepcopy(g); other["defIndex"]=3
                    for row in other["cells"]: row[5]=-300
                    p["defs"].append(other)
                    if r==peer: marks["drawableChunk"].update(defIndex=3,renderer=-300)
        hold_expect(d,actor,132,want)
    # Native 0.25-grid transform bounds at (1,1.25), radius 0.5: [2,6) x [3,7).
    # Each candidate exists unfrozen and active before apply and on both peers
    # throughout the hold. Only the observed conversion flag changes.
    for test,(gx,gy),converted,want in (
            (132,(2,3),False,"RED"),(132,(2,3),True,"GREEN"),
            (132,(6,5),False,"GREEN"),(132,(3,7),False,"GREEN"),
            (608,(2,3),False,"GREEN"),(608,(2,5),False,"RED"),
            (608,(2,5),True,"GREEN"),(608,(6,5),False,"GREEN")):
        d=observed_hold(test,actor)
        for r in ROLES:
            for e in d[r]:
                if e["type"]!="hold_ground": continue
                p=e["payload"]; g=p["defs"][0]
                g["cells"].append([gx,gy,test==132 and converted,test==608 and converted,False,g["cells"][0][5]])
                if r=="client": p["first"]["applyBefore"]["cells"].append([gx,gy,False,True])
        hold_expect(d,actor,test,want)
    # Round-trip JSON numbers from native Single. Keep an in-bounds anchor
    # and vary ONLY the observed burning flag of the eligible edge cell.
    for center,radius,anchor,edge in ((1.1,.85,4,1),(1.9999999,.5,8,9)):
        for burning,want in ((False,"RED"),(True,"GREEN")):
            d=observed_hold(132,actor)
            for role in ROLES:
                for e in d[role]:
                    if e["type"]!="hold_ground": continue
                    p=e["payload"]; marks=p["first"]; g=p["defs"][0]
                    rid=g["cells"][0][5]
                    g["cells"]=[[anchor,5,True,False,False,rid],[edge,5,burning,False,False,rid]]
                    for k in ("append","broadcast") if role=="host" else ("enqueued","applied","applyBefore"):
                        marks[k].update(x=center,y=1.25,bx=radius)
                    for k in ("nativeCell","dirty","drawableChunk"):
                        marks[k].update(cellX=anchor,cellY=5)
                    if role=="client":
                        marks["applyBefore"]["cells"]=[[anchor,5,False,True],[edge,5,False,True]]
                    if actor=="client":
                        marks["intentAccepted" if role=="host" else "intentSendCall"]["x"]=anchor
            hold_expect(d,actor,132,want)
    # Native creation distance at (4,5) is 0.8000001907 grid units:
    # radius .2 does not cover it after Single rounding, but .3 does.
    for radius,want in ((.2,"RED"),(.3,"GREEN")):
        d=observed_hold(333,actor)
        for role in ROLES:
            for e in d[role]:
                if e["type"]!="hold_ground": continue
                p=e["payload"]; g=p["defs"][0]
                g["cells"]=[g["cells"][0]]  # (4,5) is the only observed/drawn cell
                for k in ("append","broadcast") if role=="host" else ("enqueued","applied"):
                    p["first"][k].update(kind=0,x=1.2,y=1.25,bx=radius)
        hold_expect(d,actor,333,want)
    # Creation shapes belong to blood occupancy; they cannot prove ignition.
    for shape,status in ((dict(kind=11,x=4,y=5,bx=1),"GREEN"),(dict(kind=11,x=1,y=1),"RED"),
                         (dict(kind=2,x=.25,y=1.25,bx=2.,by=1.25,cx=.2),"GREEN"),
                         (dict(kind=2,x=0.,y=0.,bx=2.,by=2.,cx=.02),"RED"),
                         (dict(kind=0,x=1.5,y=1.75,bx=.5),"RED"),  # corner outside creation disc
                         (dict(kind=0,x=1.5,y=1.25,bx=.5),"RED"),  # creation excludes exact rim
                         (dict(kind=1,x=1.,y=1.25,bx=.1,by=1.),"RED"),
                         (dict(kind=3,x=0.,y=0.,bx=2.,by=2.),"GREEN")):
        d=observed_hold(333,actor)
        for r in ROLES:
            for e in d[r]:
                if e["type"]=="hold_ground":
                    for k in ("append","broadcast") if r=="host" else ("enqueued","applied"):
                        e["payload"]["first"][k].update(shape)
        hold_expect(d,actor,333,status)
    for k in ("nativeCell","dirty","drawableChunk"):
        for value in ({},dict(frame=99999)):
            d=observed_hold(132,actor)
            d[peer][2]["payload"]["first"][k]=value
            hold_expect(d,actor,132,"RED")
# CLI uses this exact dispatcher. Explicit legacy runs only the old 608 pair;
# the current/default contract never interprets missing modern telemetry as old.
old={r:[] for r in ROLES}
for actor in ROLES:
    d=observed_hold(608,actor)
    for r in ROLES:
        for e in d[r]:
            if e["type"]=="hold_release": old[r].append(e)
            if e["type"]=="hold_ground":
                p=e["payload"]; old[r].append(dict(e,payload=dict(holdId=p["holdId"],sample=p["sample"],
                    firing=p["firing"],water=12,electric=10)))
assert all(v[0]=="GREEN" for v in hold_cases(old,"legacy-608").values())
assert not all(v[0]=="GREEN" for v in hold_cases(old,"v2").values())
assert hold_cases(observed_hold(608,"host"),"legacy-608")["hold_schema"][0]=="RED"
print("PASS %d sustained hold checks"%s5checks)
print(f"PASS cheese, quantity, audio, ten legacy ground fixtures and {checks} fenced ground checks")
