from copy import deepcopy
from analyze_item_sweep import cheese,quantity
from analyze_gun_goop import GROUND,grade,grade_hold,hold_cases,ROLES
from analyze_sweep import witness_count,loop_closed,shot_path

SESSION = "a8522438-5748-445f-98c1-aab62de03531"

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
               session=SESSION,epoch=3,floor=1,pairBinding=12,holdSchema=2)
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
        if role=="client" and material=="water":
            first["applyBefore"]["chargedBefore"]=[]
            first["electricChanged"]=dict(cell,beforeElectric=False,afterElectric=True,**{"async":False})
        if actor=="client": first["intentAccepted" if role=="host" else "intentSendCall"]=intent
        for i in range(1,12):
            defs=[] if material is None else [dict(definition=asset,defIndex=2,sourceDefinition=True,cells=[[4,5+j,material=="napalm",material=="water",False,rid] for j in range(i+1)],drawableChunks=1)]
            p=dict(holdId=tag,sample=i,room="room",cut=100,slot=h["slot"],actor=actor,session=SESSION,
                   epoch=3,floor=1,pairBinding=12,observed=True,firing=role==actor,synergy132=material=="napalm",
                   appliedCut=100+i,snapshot=False,cameraPresent=True,graphicsDevice="Direct3D11",
                   gunMatches=True if role==actor else None,isFiring=True if role==actor else None,
                   sourceGunId=384 if test==132 else test,currentGunId=(384 if test==132 else test) if role==actor else -1,
                   shotCount=i if role==actor else -1,ammo=100-i if role==actor else -1,
                   clip=20-i if role==actor else -1,onCooldown=False if role==actor else None,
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
    return got[1]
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
    # A real native write is independent of a mesh dirty callback. A later flood
    # must carry the original op and definition; already-charged observations
    # and an identical final total never certify a transition.
    for mode,want in (("direct-no-dirty","GREEN"),("later-same-flood","GREEN"),
                      ("already-charged-only","YELLOW"),("wrong-write-op","RED"),
                      ("wrong-write-definition","RED")):
        d=observed_hold(608,actor)
        for e in d["client"]:
            if e["type"]!="hold_ground": continue
            marks=e["payload"]["first"]; changed=marks["electricChanged"]
            if mode in ("direct-no-dirty","later-same-flood","already-charged-only"):
                marks.pop("dirty")
            if mode=="later-same-flood":
                e["frame"]+=1
                changed.update(frame=2,**{"async":True})
                marks["nativeCell"]=changed.copy()
                marks["electricAsync"]=changed.copy()
                marks["drawableChunk"]["frame"]=2
            if mode=="already-charged-only":
                marks["applyBefore"]["chargedBefore"]=[[4,5],[4,6]]
                marks["electricAlreadyCharged"]=dict(changed,beforeElectric=True)
                del marks["electricChanged"],marks["nativeCell"]
            if mode=="wrong-write-op": changed["opId"]+=1
            if mode=="wrong-write-definition": changed["defIndex"]+=1
        hold_expect(d,actor,608,want)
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
# A request/receipt is not a shared simulation cut. Preserve the exact first delta,
# then require full convergence on a shared cut before the bounded deadline.
for actor in ROLES:
    d=observed_hold(333,actor)
    h=d["host"][2]["payload"]; h["appliedCut"]+=1
    g=h["defs"][0]; g["cells"].append([9,10,False,False,False,g["cells"][0][5]])
    hold_expect(d,actor,333,"GREEN")
    first=grade_hold(d,actor,333)[1]["result"]["cutComparison"]["firstDifference"]
    assert first["sample"]==1 and first["cuts"]=={"host":102,"client":101}
    assert (first["hostOnly"],first["clientOnly"])==(1,0)
    for e in d["host"][3:7]:
        g=e["payload"]["defs"][0]; g["cells"].append([9,10,False,False,False,g["cells"][0][5]])
    hold_expect(d,actor,333,"RED")  # eventually equal, but outside the permitted bound
    for bad in ("wrong-gun","initial-shot-only","isFiring-only"):
        d=observed_hold(384,actor)
        for e in d[actor]:
            if e["type"]!="hold_ground": continue
            q=e["payload"]
            if bad=="wrong-gun": q.update(gunMatches=False,currentGunId=196)
            elif bad=="initial-shot-only": q["shotCount"]=1
            else: q["shotCount"]=0
        hold_expect(d,actor,384,"INVALID")
    d=observed_hold(333,actor)
    for role in ROLES:
        for e in d[role]:
            if e["type"]!="hold_ground": continue
            q=e["payload"]; q.update(graphicsDevice="NullDevice",cameraPresent=False)
            q["first"].pop("drawableChunk")
            g=q["defs"][0]; g["drawableChunks"]=0
            for row in g["cells"]: row[5]=0
    hold_expect(d,actor,333,"YELLOW")
    ends=grade_hold(d,actor,333)[1]["endpoints"]
    for role in ROLES:
        assert ends[role][0]["native"]==2 and ends[role][0]["converted"]==2
        assert ends[role][0]["transparentTriangles"]==0 and "NullDevice" in ends[role][0]["presentation"]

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
# #333: paired transfer and committed install close only the missing prefix covered by that cut.
def snapshot_case(actor,received=(101,103),refused_duplicate=False):
    pub=[[k,11,3,k,2,True] for k in (101,102,103)]
    replay=[pub[k-101][:] for k in received]
    if refused_duplicate: replay.insert(1,pub[0][:-1]+[False])
    case=fixture(333,actor,dict(host=pub,client=replay))
    for role in ROLES:
        case[role][0]["payload"].update(session=SESSION,epoch=1,floor=1,clientSlot=1,pairBinding=12)
        idx=next(i for i,e in enumerate(case[role]) if e["type"]=="goop_grid" and e["payload"]["phase"]=="laid")
        event=dict(type="goop_snapshot",payload=dict(caseId=f"goop_333_{actor}",
            phase="offer" if role=="host" else "installed",baselineId=7,opCut=102,aggregate=555,nonempty=True,decodedSlots=64,occupiedCells=5,
            session=SESSION,epoch=1,floor=1,receiver=1,binding=12))
        case[role].insert(idx,event)
    return case

for snap_actor in ROLES:
    for nonempty in (False,None):
        d=snapshot_case(snap_actor)
        for r in ROLES:
            next(e for e in d[r] if e["type"]=="goop_snapshot")["payload"]["nonempty"]=nonempty
        expect(d,333,snap_actor,"RED")
    for dup in (False,True):
        d=snapshot_case(snap_actor,refused_duplicate=dup)
        expect(d,333,snap_actor,"GREEN")
        detail=grade(d,333,snap_actor)[1]
        assert "2/3 applied" in detail and "1 snapshot-covered (cut=102)" in detail
    expect(snapshot_case(snap_actor,(101,)),333,snap_actor,"RED")  # 103 is beyond the matched cut
    for attr,val in (("baselineId",8),("aggregate",556),("opCut",103),("binding",13),
                     ("caseId","goop_333_other"),("floor",2),("phase","offer")):
        d=snapshot_case(snap_actor)
        next(e for e in d["client"] if e["type"]=="goop_snapshot")["payload"][attr]=val
        expect(d,333,snap_actor,"RED")
    for side in ROLES:
        d=snapshot_case(snap_actor); row=next(e for e in d[side] if e["type"]=="goop_snapshot")
        d[side].remove(row); expect(d,333,snap_actor,"RED")
        d[side].insert(1,row); expect(d,333,snap_actor,"RED")  # before this role's base sample
    d=snapshot_case(snap_actor)
    payload(d,"client","grid","after")["cells"][0][1]+=1
    expect(d,333,snap_actor,"RED")  # matching receipts cannot discharge a final map difference
for actor in ROLES:
    # R2 snapshot: neither endpoint may populate its independent window from a receipt.
    for bad in ("missing-session","wrong-slot","epoch","floor","pairBinding","clientSlot","foreign-session"):
        d=snapshot_case(actor)
        for r in ROLES:
            head=d[r][0]["payload"]; z=next(e["payload"] for e in d[r] if e["type"]=="goop_snapshot")
            if bad in ("missing-session","foreign-session"): z["session"]="390b442b-1600-4414-b830-76f0d9bcbeea"
            if bad=="missing-session": del head["session"]
            if bad=="wrong-slot": z["receiver"]=3
            if bad in ("epoch","floor","pairBinding","clientSlot"): del head[bad]
        expect(d,333,actor,"RED")
    for n in (333,608):
        d=observed_hold(n,actor)
        for r in ROLES:
            for e in d[r]:
                if e["type"]=="hold_ground": e["payload"]["appliedCut"]=100
        hold_expect(d,actor,n,"RED")
    # Real post-write convergence: first H102/C101 (second water cell still uncharged on client).
    d=observed_hold(608,actor); d["host"][2]["payload"]["appliedCut"]=102
    d["client"][2]["payload"]["defs"][0]["cells"][1][3]=False
    hold_expect(d,actor,608,"GREEN")
    fd=grade_hold(d,actor,608)[1]["result"]["cutComparison"]["firstDifference"]
    assert fd["sample"]==1 and fd["cuts"]=={"host":102,"client":101}
    assert fd["cells"]==[dict(definition="Water Goop",defIndex=2,x=4,y=6,
                              hostFlags=[False,True,False],clientFlags=[False,False,False])]
    # Even an equal full map fails if its eligible seed remains unconverted.
    for r in ROLES: d[r][3]["payload"]["defs"][0]["cells"][1][3]=False
    hold_expect(d,actor,608,"RED")
    failed=grade_hold(d,actor,608)[1]["result"]
    assert failed["sample"]==2 and failed["cutComparison"]["firstDifference"]==fd
    d=observed_hold(333,actor); d["client"][2]["payload"]["defs"][0]["cells"][1][2]=True
    hold_expect(d,actor,333,"GREEN")
    fd=grade_hold(d,actor,333)[1]["result"]["cutComparison"]["firstDifference"]
    assert fd["hostOnly"]==fd["clientOnly"]==fd["convertedHostOnly"]==fd["convertedClientOnly"]==0
    assert fd["cells"]==[dict(definition="Blood Goop",defIndex=2,x=4,y=6,
                              hostFlags=[False,False,False],clientFlags=[True,False,False])]
    for mode,want in (("null-clear","YELLOW"),("desktop-clear","RED"),("missing-camera","YELLOW"),
                      ("missing-device","YELLOW"),("both-missing","YELLOW")):
        d=observed_hold(333,actor)
        for r in ROLES:
            for e in d[r]:
                if e["type"]!="hold_ground": continue
                q=e["payload"]
                if mode in ("missing-camera","both-missing"): del q["cameraPresent"]
                if mode in ("missing-device","both-missing"): del q["graphicsDevice"]
                if mode in ("null-clear","desktop-clear"):
                    if mode=="null-clear": q["graphicsDevice"]="NullDevice"
                    q["first"].pop("drawableChunk"); g=q["defs"][0]; g["drawableChunks"]=0
                    g["transparentCells"]=[row[:2] for row in g["cells"]]
                    for row in g["cells"]: row[5]=0
        hold_expect(d,actor,333,want)
        if mode=="null-clear":
            eps=grade_hold(d,actor,333)[1]["endpoints"]
            assert all(eps[r][0]["camera"] is True and eps[r][0]["cpuTransparentCells"]==2 and
                       eps[r][0]["desktopPixelsObserved"] is False and
                       "no desktop pixels" in eps[r][0]["presentation"] for r in ROLES)
    # #333: the dirty/native cell is CPU-transparent; the neighbouring cell
    # owns the only positive draw marker. Change only one endpoint's device.
    for side in ROLES:
        other="client" if side=="host" else "host"
        for device,want in (("NullDevice","YELLOW"),("Direct3D11","RED")):
            d=observed_hold(333,actor)
            for e in d[side]:
                if e["type"]!="hold_ground": continue
                q=e["payload"]; q["graphicsDevice"]=device
                g=q["defs"][0]; g["cells"][0][5]=0; g["transparentCells"]=[[4,5]]
                q["first"]["drawableChunk"]["cellY"]=6
            detail=hold_expect(d,actor,333,want)
            ep=detail["endpoints"][side][0]; opposite=detail["endpoints"][other][0]
            assert (ep["native"],ep["converted"],ep["cpuTransparentCells"],ep["drawn"])==(2,2,1,1)
            assert (opposite["cpuTransparentCells"],opposite["drawn"],opposite["device"])==(0,2,"Direct3D11")
            assert ep["desktopPixelsObserved"] is False
            if device=="NullDevice":
                assert "no desktop pixels" in ep["presentation"]
            else:
                assert detail["result"]=="readable transparent target mesh; not a desktop pixel observation"
    # Paired with the existing later-same-flood positive: only the delayed visit is absent.
    d=observed_hold(608,actor)
    for e in d["client"]:
        if e["type"]!="hold_ground": continue
        marks=e["payload"]["first"]; e["frame"]+=1
        changed=marks["electricChanged"]; changed.update(frame=2,**{"async":True})
        marks["nativeCell"]=changed.copy(); marks.pop("dirty"); marks["drawableChunk"]["frame"]=2
    hold_expect(d,actor,608,"YELLOW")
print("PASS %d sustained hold checks"%s5checks)
print(f"PASS cheese, quantity, audio, ten legacy ground fixtures and {checks} fenced ground checks")

# A drained water footprint and later natural extinction are separate paired facts.
decay_cases={}
for actor in ROLES:
    d=fixture(608,actor,{})
    for r in ROLES:
        h=d[r][0]["payload"]; h.update(session=SESSION,epoch=1,floor=1,pairBinding=17,clientSlot=1,holdSchema=2)
        i=next(i for i,e in enumerate(d[r]) if e["type"]=="goop_grid" and e["payload"]["phase"]=="after")
        after=d[r][i]["payload"]["cells"]; before=deepcopy(after); after[0][4]=False
        scope={k:h[k] for k in ("session","epoch","floor","roomKey","clientSlot","pairBinding")}
        observations=[dict(type="goop_settle",frame=f,payload=dict(scope,barrier=h["caseId"],observation=obs,round=1,cut=102,phase=0,generation=3,cells=n))
                      for f,obs,n in [(21,"positive",1),(32,"expired",0)]]
        next(e for e in d[r] if e["type"]=="goop_grid" and e["payload"]["phase"]=="laid")["frame"]=18
        opens=[dict(type="goop_settle",frame=19+j,payload=dict(barrier=h["caseId"],roundStart=True,round=j)) for j in (0,1)]
        d[r][i:i]=opens+observations+[dict(type="goop_decay",frame=32,payload=dict(h,round=1,cut=102,generation=3,positiveFrame=21,expiredFrame=32,positive=before,expired=deepcopy(after)))]
    expect(d,608,actor,"GREEN")
    decay_cases[actor]=d
    for key,value in (("round",2),("cut",103),("pairBinding",18),("positive",[]),("expired",[])):
        bad=deepcopy(d)
        next(e for e in bad["client"] if e["type"]=="goop_decay")["payload"][key]=value
        expect(bad,608,actor,"RED")
    partial=deepcopy(d)
    for role in ROLES:
        for e in partial[role]:
            p=e["payload"]
            if e["type"]=="goop_grid" and p["phase"]!="base": p["cells"].append(["water",99,98,False,False,False])
            if e["type"]=="goop_decay":
                for k in ("positive","expired"): p[k].append(["water",99,98,False,False,False])
    expect(partial,608,actor,"GREEN")
    for variant in ("binding","slot","wrong-round","reinstall"):
        bad=deepcopy(d)
        for r in ROLES:
            for e in bad[r]:
                p=e["payload"]
                if variant=="binding" and "pairBinding" in p: p["pairBinding"]=-99
                if variant=="slot" and "clientSlot" in p: p["clientSlot"]=4 if actor=="host" else 2
                if variant=="wrong-round" and e["type"]=="goop_settle": p["round"]=7
            if variant=="reinstall":
                i=next(i for i,e in enumerate(bad[r]) if e["payload"].get("observation")=="expired")
                bad[r].insert(i,dict(type="goop_snapshot",payload=dict(caseId=d[r][0]["payload"]["caseId"],phase="offer" if r=="host" else "installed",baselineId=7,opCut=102,aggregate=555,nonempty=True,decodedSlots=64,occupiedCells=1,session=SESSION,epoch=1,floor=1,receiver=1,binding=17)))
        expect(bad,608,actor,"RED")
    # R3: authentic in-window round/operation frontier, no contradictory telemetry or native counts.
    for side in ROLES:
        for fault in ("before-fire","before-frontier","wrong-round","before-round-frame","pending","flood","snapshot","count","quiet"):
            bad=deepcopy(d); events=bad[side]
            pos=next(e for e in events if e["payload"].get("observation")=="positive")
            end=next(e for e in events if e["payload"].get("observation")=="expired")
            if fault=="before-fire":
                events.remove(pos); events.insert(2,pos)
            elif fault=="before-frontier":
                batch=next(e for e in events if e["type"]=="goop_ops")
                last=batch["payload"]["items"].pop()
                late=deepcopy(batch); late["payload"]["items"]=[last]
                events.insert(events.index(pos)+1,late)
                payload(bad,side,"grid","laid").update(ops=1,applied=1)
            elif fault=="wrong-round":
                for e in events:
                    if e["payload"].get("observation") or e["type"]=="goop_decay": e["payload"]["round"]=9
            elif fault=="before-round-frame":
                pos["frame"]=17
                next(e for e in events if e["type"]=="goop_decay")["payload"]["positiveFrame"]=17
            elif fault=="count": pos["payload"]["cells"]=99
            else:
                quiet=dict(barrier=pos["payload"]["barrier"],round=1,cut=102,phase=0,pending=0,flood=0,snapshot=False)
                if fault!="quiet": quiet[fault]=True if fault=="snapshot" else 1
                events.insert(events.index(end),dict(type="goop_settle",frame=25,payload=quiet))
            expect(bad,608,actor,"GREEN" if fault=="quiet" else "RED")
    for a,b,rx,val,want in ((0,0,(101,103),12,"RED"),(5,6,(101,103),12,"RED"),
                            (5,6,(101,102,103),12,"RED"),(5,5,(101,103),4294967296,"RED"),
                            (5,5,(101,103),0xffffffff,"GREEN"),(5,5,(101,103),0,"RED"),
                            (None,5,(101,103),12,"RED"),(True,1,(101,103),12,"RED")):
        variant=snapshot_case(actor,rx)
        for role,num in zip(ROLES,(a,b)):
            variant[role][0]["payload"]["pairBinding"]=val
            receipt=next(e["payload"] for e in variant[role] if e["type"]=="goop_snapshot")
            receipt.update(binding=val,occupiedCells=num)
        expect(variant,333,actor,want)
    early=snapshot_case(actor); row=next(e for e in early["host"] if e["type"]=="goop_snapshot"); early["host"].remove(row); early["host"].insert(2,row)
    expect(early,333,actor,"RED")
print("natural-decay paired positives=2 negatives=10; empty/unknown cut controls=4; R2 partial positives=2, identity/round/install/frontier negatives=10")
print("R3 decay positives=4 negatives=32; snapshot positives=2 negatives=14; final fenced checks=%d"%checks)

r4_start=checks
for actor in ROLES:
    for side in ROLES:
        for fault in ("quiet","unresolved","serial","same-frame-before","same-frame-after","new-positive"):
            variant=deepcopy(decay_cases[actor]); events=variant[side]
            pos=next(e for e in events if e["payload"].get("observation")=="positive")
            end=next(e for e in events if e["payload"].get("observation")=="expired")
            def settle(frame,cells,serial,unresolved=0):
                return dict(type="goop_settle",frame=frame,payload=dict(barrier=pos["payload"]["barrier"],
                    round=1,cut=102,phase=0,pending=0,flood=0,snapshot=False,unresolved=unresolved,
                    serial=serial,cells=cells))
            before=fault=="same-frame-before"
            events.insert(events.index(pos)+(0 if before else 1),
                          settle(21,0 if fault.startswith("same-frame") else 1,50))
            events.insert(events.index(end),settle(25,1,51 if fault=="serial" else 50,
                                                   int(fault in ("unresolved","new-positive"))))
            if fault=="new-positive":
                events.insert(events.index(end),dict(deepcopy(pos),frame=28))
                next(e["payload"] for e in events if e["type"]=="goop_decay")["positiveFrame"]=28
            expect(variant,608,actor,"GREEN" if fault in ("quiet","new-positive") else "RED")
    for envelope in ("goop_op","goop_ops"):
        variant=deepcopy(decay_cases[actor]); events=variant["client"]
        end=next(e for e in events if e["payload"].get("observation")=="expired")
        item=next(e["payload"]["items"][0][:] for e in events if e["type"]=="goop_ops")
        item[-1]=False
        row=dict(items=[item]) if envelope=="goop_ops" else dict(zip(("opId","kind","index","x","y","applied"),item))
        events.insert(events.index(end),dict(type=envelope,frame=25,payload=dict(row,caseId=events[0]["payload"]["caseId"])))
        payload(variant,"client","grid","after")["ops"]+=1  # truthful attempt total; successful total unchanged
        expect(variant,608,actor,"RED")
r4_decay=checks-r4_start
for actor in ROLES:
    for fault in ("hash-and-cells","hash-and-empty","hash-only","both-empty","extra-empty-offer",
                  "extra-positive-offer","extra-installed","duplicate-identical"):
        extra=fault.startswith("extra") or fault=="duplicate-identical"
        variant=snapshot_case(actor,(101,103) if extra else (101,102,103))
        role="host" if "offer" in fault or fault=="duplicate-identical" else "client"
        events=variant[role]; receipt=next(e for e in events if e["type"]=="goop_snapshot")
        if extra:
            row=deepcopy(receipt); events.insert(events.index(receipt)+1,row)
        else: row=receipt
        if fault=="both-empty":
            for side in ROLES:
                next(e["payload"] for e in variant[side] if e["type"]=="goop_snapshot").update(occupiedCells=0,nonempty=False)
        elif fault!="duplicate-identical":
            cells=0 if "empty" in fault else 5 if fault=="hash-only" else 6
            row["payload"].update(aggregate=556,occupiedCells=cells,nonempty=cells>0)
        expect(variant,333,actor,"GREEN" if fault=="duplicate-identical" else "RED")
print("R4 decay checks=%d snapshot checks=%d; final fenced checks=%d"%(r4_decay,checks-r4_start-r4_decay,checks))

# R5: a retransmission cannot change even one component of the payload of a single baseline ID.
r5_start, r5_hold = checks, s5checks
for actor in ROLES:
    for rx in ((101,102,103),(101,103)):
        for side in ROLES:
            for variant in ("fork","cut-only","identical","replace-client","new-baseline"):
                if variant=="replace-client" and side!="client": continue
                case=snapshot_case(actor,rx); events=case[side]
                rec=next(e for e in events if e["type"]=="goop_snapshot"); row=deepcopy(rec)
                if variant=="replace-client": row=rec
                else: events.insert(events.index(rec)+1,row)
                if variant!="identical": row["payload"]["opCut"]=101
                if variant not in ("identical","cut-only"): row["payload"].update(aggregate=556,occupiedCells=6)
                if variant=="new-baseline": row["payload"]["baselineId"]=8
                expect(case,333,actor,"GREEN" if variant in ("identical","new-baseline") else "RED")
    for field,bound in (("baselineId",0xffffffff),("epoch",0xffffffff),("binding",0xffffffff),
                        ("aggregate",0xffffffff),("floor",0xffff)):
        for value in (bound,bound+1):
            case=snapshot_case(actor)
            for r in ROLES:
                rec=next(e["payload"] for e in case[r] if e["type"]=="goop_snapshot")
                rec[field]=value
                headfield={"binding":"pairBinding","floor":"floor","epoch":"epoch"}.get(field)
                if headfield: case[r][0]["payload"][headfield]=value
            expect(case,333,actor,"GREEN" if value==bound else "RED")
    for bid in (0,-1,True):
        case=snapshot_case(actor)
        for r in ROLES: next(e["payload"] for e in case[r] if e["type"]=="goop_snapshot")["baselineId"]=bid
        expect(case,333,actor,"RED")
    # A 64-bit operation frontier is not a uint32 transfer ID. Starting just below 2**32
    # permits a real host publication and installed cut beyond 2**32, still covering a gap.
    case=snapshot_case(actor); offset=0xffffffff-101
    for r in ROLES:
        case[r][0]["payload"]["cut"]+=offset
        for event in case[r]:
            p=event["payload"]
            if event["type"]=="goop_ops":
                for item in p["items"]: item[0]+=offset
            if event["type"]=="goop_snapshot": p["opCut"]+=offset
    expect(case,333,actor,"GREEN")
    for r in ROLES: next(e["payload"] for e in case[r] if e["type"]=="goop_snapshot")["opCut"]=1<<64
    expect(case,333,actor,"RED")
    for field,value,status in (("epoch",0xffffffff,"GREEN"),("epoch",1<<32,"INVALID"),
                               ("pairBinding",0xffffffff,"GREEN"),("pairBinding",1<<32,"INVALID"),
                               ("session",12,"INVALID"),("session","00000000-0000-0000-0000-000000000000","INVALID")):
        case=observed_hold(333,actor)
        for r in ROLES:
            for e in case[r]:
                p=e["payload"]
                if field in p: p[field]=value
                if field=="pairBinding":
                    for k,m in p.get("first",{}).items():
                        if "binding" in m: m["binding"]=value
        hold_expect(case,actor,333,status)
    case=snapshot_case(actor,(101,102,103))
    case["client"][0]["payload"]["epoch"]=2
    next(e["payload"] for e in case["client"] if e["type"]=="goop_snapshot")["epoch"]=2
    expect(case,333,actor,"RED")  # full operation replay is not a scope override
for value in (0,True,0xffffffff,1<<32):
    case=observed_hold(333,"client")
    for r in ROLES:
        for e in case[r]:
            if e["type"]=="hold_ground":
                k="intentAccepted" if r=="host" else "intentSendCall"
                e["payload"]["first"][k]["intentSeq"]=value
    hold_expect(case,"client",333,"GREEN" if value==0xffffffff else "RED")
print("R5 snapshot/width checks=%d hold/width checks=%d; final fenced=%d sustained=%d"%(checks-r5_start,s5checks-r5_hold,checks,s5checks))

# R6: match the producer's capture ceiling and the distinct begin/receipt field domains.
def snapshot_row(case, role):
    return next(e for e in case[role] if e["type"]=="goop_snapshot")


def shift_fence(case, begin):
    for role in ROLES:
        head=case[role][0]["payload"]
        delta=begin-head["cut"]
        head["cut"]=begin
        for e in case[role]:
            if e["type"]=="goop_ops":
                for item in e["payload"]["items"]: item[0]+=delta
            if e["type"]=="goop_snapshot": e["payload"]["opCut"]+=delta


r6_start,r6_hold=checks,s5checks
for actor in ROLES:
    for rx in ((101,102,103),(101,103)):
        for cells,want in ((-1,"RED"),(0,"RED"),(1,"GREEN"),(20000,"GREEN"),(20001,"RED"),
                           (262145,"RED"),(2147483648,"RED"),(4294967295,"RED")):
            case=snapshot_case(actor,rx)
            for r in ROLES: snapshot_row(case,r)["payload"].update(decodedSlots=22016,occupiedCells=cells,nonempty=cells>0)
            expect(case,333,actor,want)
            if cells==20000 and 102 not in rx:
                assert "1 snapshot-covered (cut=102)" in grade(case,333,actor)[1]

        for begin,want in ((0,"GREEN"),(0xffffffff,"GREEN"),(0x100000000,"INVALID")):
            case=snapshot_case(actor,rx)
            shift_fence(case,begin)
            expect(case,333,actor,want)
            if begin==0xffffffff and 102 not in rx:
                assert "1 snapshot-covered (cut=4294967297)" in grade(case,333,actor)[1]

        # A valid matched pair still covers 102. An unused install with a separate ID
        # isolates reserved-value rejection from matching, offer bounds and coverage.
        for opcut,want in ((0,"GREEN"),(0xfffffffffffffffe,"GREEN"),
                           (0xffffffffffffffff,"RED"),(1<<64,"RED")):
            case=snapshot_case(actor,rx)
            receipt=snapshot_row(case,"client"); extra=deepcopy(receipt)
            extra["payload"].update(baselineId=8,opCut=opcut)
            case["client"].insert(case["client"].index(receipt)+1,extra)
            expect(case,333,actor,want)

    # The sustained scorer reads the same matched begin cut, not the ulong opCut.
    for begin,want in ((0,"GREEN"),(0xffffffff,"GREEN"),(0x100000000,"INVALID")):
        case=observed_hold(384,actor)
        for r in ROLES:
            for e in case[r]:
                if e["type"] in ("goop_begin","hold_ground","goop_end"): e["payload"]["cut"]=begin
                # Dry hold: no advancing operation. Keep appliedCut legal even for the bad begin.
                if e["type"]=="hold_ground": e["payload"]["appliedCut"]=min(begin,0xffffffff)
        hold_expect(case,actor,384,want)

print("R6 receipt/fence checks=%d hold/fence checks=%d; final fenced=%d sustained=%d"%(checks-r6_start,s5checks-r6_hold,checks,s5checks))

# Exact transfer units. Identical raw numbers are not evidence across schema boundaries.
unit_start=checks
for actor in ROLES:
    for rx in ((101,103),(101,102,103)):
        for defect in ("none","decoded","occupied","missing","null-host","legacy-host","legacy-client","both-legacy","both-missing-occupied","both-missing-decoded","alias","fork","over-limit","occupied-over-slots","decoded-cap","other-round"):
            case=snapshot_case(actor,rx)
            h,c=(snapshot_row(case,r)["payload"] for r in ROLES)
            for p in (h,c):
                p.update(decodedSlots=1536,occupiedCells=692)
            if defect=="decoded": c["decodedSlots"]=1535
            if defect=="occupied": h["occupiedCells"]=691
            if defect=="missing": del c["decodedSlots"]
            if defect=="null-host": h["occupiedCells"]=None
            for side,p in zip(("host","client"),(h,c)):
                if defect in ("legacy-"+side,"both-legacy"):
                    del p["decodedSlots"],p["occupiedCells"]
                    p["cells"]=692
                if defect=="both-missing-occupied": del p["occupiedCells"]
                if defect=="both-missing-decoded": del p["decodedSlots"]
            if defect=="alias": c["cells"]=692
            if defect=="fork":
                e=deepcopy(snapshot_row(case,"host")); e["payload"]["occupiedCells"]=693
                case["host"].insert(case["host"].index(snapshot_row(case,"host"))+1,e)
            if defect=="over-limit":
                for p in (h,c): p.update(decodedSlots=22016,occupiedCells=20001)
            if defect=="occupied-over-slots":
                for p in (h,c): p.update(decodedSlots=691,occupiedCells=692)
            if defect=="decoded-cap":
                for p in (h,c): p["decodedSlots"]=262145
            if defect=="other-round": c["baselineId"]=8
            want="GREEN" if defect=="none" or defect=="other-round" and 102 in rx else "RED"
            expect(case,333,actor,want)
            if defect=="none" and 102 not in rx: assert "1 snapshot-covered" in grade(case,333,actor)[1]
print("typed receipt checks=%d; final fenced=%d sustained=%d"%(checks-unit_start,checks,s5checks))
