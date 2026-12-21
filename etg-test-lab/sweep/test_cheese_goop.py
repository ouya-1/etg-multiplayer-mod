from copy import deepcopy
from analyze_item_sweep import cheese,quantity
from analyze_gun_goop import GROUND,grade,grade_hold,ROLES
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
print(f"PASS cheese, quantity, audio, ten legacy ground fixtures and {checks} fenced ground checks")
