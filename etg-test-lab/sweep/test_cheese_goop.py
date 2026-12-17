from copy import deepcopy
from analyze_item_sweep import cheese,quantity
from analyze_gun_goop import GROUND,grade,ROLES
from analyze_sweep import witness_count,loop_closed

def fixture(n,a):
    streams={}
    for role in ROLES:
        h=dict(caseId=f"goop_{n}_{a}",gun=384 if n==132 else n,actor=a,slot=int(a=="client"),roomKey="A")
        rows=streams[role]=[]
        def emit(t,**p):
            rows.append(dict(seq=len(rows)+1,type="goop_"+t,payload=dict(h,**p)))
        emit("begin",valid=True)
        emit("grid",ready=True,baseline=0,cells=[],phase="base")
        if role==a: emit("fire",fired=True)
        if n!=384: emit("op",opId=1,kind=2,index=3,x=1,y=2,applied=True)
        for phase in ("laid","after"):
            fire=n==132 or n==196 and phase=="after"
            emit("grid",ready=True,baseline=0,phase=phase,cells=[] if n==384 else [[GROUND[n],1,2,fire,n==608,False]])
            if phase=="laid" and n==196 and role==a: emit("key",full=True,pressed=True,reload=False)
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
print("PASS cheese, quantity, audio and ten directional ground fixtures")
