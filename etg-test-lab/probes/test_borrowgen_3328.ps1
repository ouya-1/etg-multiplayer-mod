# Offline: compile the verbatim production hooks in memory, not a second implementation.
$ErrorActionPreference = 'Stop'
$src = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RuntimeDiffProbe.cs'))
$first = $src.IndexOf('    public static void GunGateBirth(Projectile shot)')
$last = $src.IndexOf('    public static void EndGunGate()', $first)
$wf = $src.IndexOf('    void WatchShot(Projectile s)')
$we = $src.IndexOf('    void WatchRenderer(Renderer r)', $wf)
if ($wf -lt 0 -or $we -le $wf) { throw 'WatchShot extraction boundary' }
if ($first -lt 0 -or $last -le $first) { throw 'Hook extraction boundary' }
foreach ($marker in @('Patch(capture, "GateCaptureBefore", "GateCaptureAfter")',
    'SyncMethod(t, "CaptureLocalPlayerShot", typeof(void), false, typeof(Projectile))',
    '"DoPostProcessProjectile", "CustomPostProcessProjectile"',
    'Patch(AccessTools.Method(typeof(PlayerController), name), "GatePostprocessBefore", null)',
    'Patch(spawn, "GatePoolSpawn", null); Patch(end, "GatePoolEnd", null)')) {
    if (!$src.Contains($marker)) { throw "Missing installation: $marker" }
}
$pre = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
public class GameActor {}
public class PlayerController : GameActor { public Gun CurrentGun; }
public class Gun { public int PickupObjectId = 77; public GameActor CurrentOwner; }
// Compile the full trail block alongside the real borrow hooks. No trail is
// present in these scenarios: fail rather than invent trail or mesh evidence.
public class TrailComponent3328 {
    public int GetInstanceID(){throw new InvalidOperationException("unexpected trail instance");}
    public T GetComponent<T>() {throw new InvalidOperationException("unexpected trail projection");}
}
public class Renderer : TrailComponent3328 {}
public class TrailController : TrailComponent3328 { public TestGo3328 gameObject; }
public class Mesh3328 { public int vertexCount; }
public class MeshFilter : TrailComponent3328 { public Mesh3328 sharedMesh; }
public static class Time { public static int frameCount=10; }
public class Sprite { public Renderer renderer; }
public class TestGo3328 { public bool activeInHierarchy=true; }
public class Projectile {
    public TestGo3328 gameObject = new TestGo3328();
    public GameActor Owner; public Gun PossibleSourceGun; public string name = "p";
    public Sprite sprite; public int id; public int GetInstanceID() { return id; }
    public T[] GetComponentsInChildren<T>(bool include) { return new T[0]; }
}
public class Frame3328 { public Projectile projectile; public uint id; public ushort template; public int spriteId, flags, position; }
public class Row3328 { public Frame3328 frame; }
public class Local3328 { public Row3328 value; }
public class Target3328 { public bool birthSent; }
public class Entry3328 { public Local3328 Local; public int targetCount; public Target3328 target0; }
public class Mod3328 { public Hashtable localPlayerShots = new Hashtable(), playerShotProduction = new Hashtable(); }
public class Probe3328 {
    static Probe3328 active;
    FieldInfo sf=typeof(Row3328).GetField("frame"), si=typeof(Frame3328).GetField("id"), st=typeof(Frame3328).GetField("template");
    int SyncGun(object mod, ushort wire) {return gateGun.PickupObjectId;}
    Gun gateGun = new Gun(); PlayerController gateOwner = new PlayerController();
    bool gateArmed = true, gateLocal = true; string gateCase = "fixture";
    HashSet<Projectile> gateProjectiles = new HashSet<Projectile>();
    int gateSlot, derivedEpoch;
    string roomName="fixture-room";
    Action<MeshFilter,object,Projectile,int,uint,int,bool> trailRegistration;
    bool RootedParent(Projectile source,int gen){throw new InvalidOperationException("unexpected trail parent");}
    int EffectiveTrailIndices(Mesh3328 mesh){throw new InvalidOperationException("unexpected trail indices");}
    static string Quote(string s) { return "\"" + s + "\""; }
    static string Num(long n) {return n.ToString(System.Globalization.CultureInfo.InvariantCulture);} static string Yes(bool v){return v?"true":"false";}
    static bool Visible(object o){return false;}
    static object GateField(object o, string n) { return o.GetType().GetField(n).GetValue(o); }
    void TraceBoundCaptureView(Projectile source,uint wire,int gen) {} // Independent component tree is exercised in test_3328_p3c_probe.ps1.
    void ForgetFrozen(int gen) {} void DiscardFrozen(uint wire) {} void PublishFrozen(Projectile s,uint w,int g) {}
    void SyncFault(Exception e) {throw new Exception("production hook failed", e);}
    List<string> rows = new List<string>();
    void Add(string type,string payload){rows.Add("{\"type\":"+Quote(type)+",\"payload\":"+payload+"}");}
    void Add(string type,string payload,string room,int frame){
        rows.Add("{\"type\":"+Quote(type)+",\"room\":"+Quote(room)+",\"frame\":"+Num(frame)+",\"payload\":"+payload+"}");
    }
'@
$post = @'
    static void Check(bool b, string label) {if (!b) throw new Exception(label);}
    public static string[] Run(string mode) {
        var p = active = new Probe3328(); var m = new Mod3328();
        p.gateGun.CurrentOwner=p.gateOwner; p.gateOwner.CurrentGun=p.gateGun;
        var a = new Projectile {Owner=p.gateOwner,id=31};
        ulong state;
        if (mode=="unknown") {
            GateCaptureBefore(m,a,out state); Check(state==0,"unobserved capture");
            Map(m,a,1); GateCaptureAfter(m,a,state,true); GunGateBirth(a);
            Check(!p.captureBorrow.ContainsKey(1),"birth backfilled missing capture");
            GateCaptureBefore(m,a,out state); GateCaptureAfter(m,a,state,true);
            Check(!p.captureBorrow.ContainsKey(1),"unchanged map backfilled");
            return p.rows.ToArray();
        }
        if (mode=="untrusted") {
            var other=new PlayerController(); GatePostprocessBefore(other,a);
            Check(!p.gateBorrow.ContainsKey(a),"foreign callback");
            a.Owner=other; GatePostprocessBefore(p.gateOwner,a); GatePoolSpawn(a);
            GateCaptureBefore(m,a,out state); Check(state==0,"foreign owner");
            a.Owner=p.gateOwner; a.PossibleSourceGun=new Gun();
            GateCaptureBefore(m,a,out state); Check(state==0,"foreign gun");
            return p.rows.ToArray();
        }
        if (mode=="early") a.PossibleSourceGun=p.gateGun;
        bool alreadySent = mode=="sent_delayed" || mode=="sent_reborrow";
        bool poll = alreadySent || mode=="poll_reborrow" || mode=="poll_delayed";
        p.traceShotPath=poll;
        GatePostprocessBefore(p.gateOwner,a);
        int one=p.gateBorrow[a]; Check(one>0,"no native epoch");
        GatePostprocessBefore(p.gateOwner,a); Check(p.gateBorrow[a]==one,"duplicate callback advanced epoch");
        GateCaptureBefore(m,a,out state); Check((int)(state>>32)==one,"capture prefix missed epoch");
        Map(m,a,11); GateCaptureAfter(m,a,state,true);
        Check(p.captureBorrow[11]==one,"not bound at capture time");
        Check(p.rows.Count==(mode=="early"?1:0),"source gun not independently established");
        if (poll) {
            if (alreadySent) MarkSent(m,11);
            p.WatchShot(a); p.TraceProduction(m); p.TraceProduction(m);
            Check(p.rows.Count==(alreadySent?1:0) && !p.tracedBirth.Contains(11) && !p.publishedSource.Contains(11),
                "poll published pending wire from owner membership");
            if (alreadySent) Check(p.tracedSent.Contains(11),"single-recipient send not observed");
        }
        GunGateBirth(a); Check(p.gateBorrow[a]==one,"birth advanced first epoch");
        if (poll) {
            p.TraceProduction(m); p.TraceProduction(m);
            if (alreadySent) Check(p.tracedBirth.Contains(11),"send before matching delayed birth suppressed capture");
            if (mode=="poll_reborrow" || mode=="sent_reborrow") {
                GatePoolEnd(a); Check(!p.gateProjectiles.Contains(a),"old object membership survived return");
                GatePoolSpawn(a); int two=p.gateBorrow[a]; Check(two>one,"reborrow did not advance");
                GatePostprocessBefore(p.gateOwner,a); m.localPlayerShots.Remove(a);
                GateCaptureBefore(m,a,out state); Map(m,a,12); GateCaptureAfter(m,a,state,true);
                Check(p.captureBorrow[12]==two,"new borrow not captured");
                p.WatchShot(a); Check(p.gateProjectiles.Contains(a),"missing owner-only observation");
                if (alreadySent) MarkSent(m,12);
                int n=p.rows.Count; p.TraceProduction(m); p.TraceProduction(m);
                // The same poll boundaries without a matching birth must remain unconfirmed.
                p.WatchShot(a); p.TraceProduction(m); p.TraceProduction(m);
                Check(p.rows.Count==n+(alreadySent?1:0) && !p.publishedSource.Contains(12)
                    && !p.tracedBirth.Contains(12),"poll published another borrow without target-gun birth");
            }
        }
        if(mode=="reborrow" || mode=="conflict") {
            GatePoolEnd(a); Check(!p.gateBorrow.ContainsKey(a),"despawn retained active epoch");
            GatePoolSpawn(a); int two=p.gateBorrow[a]; Check(two>one,"reborrow did not advance");
            GatePostprocessBefore(p.gateOwner,a); m.localPlayerShots.Remove(a);
            GateCaptureBefore(m,a,out state);
            uint w=mode=="conflict"?11u:12u; Map(m,a,w); GateCaptureAfter(m,a,state,true);
            Check(p.captureBorrow[w]==(mode=="conflict"?0:two),"binding/poison"); GunGateBirth(a);
            if(mode=="reborrow") Check(p.captureBorrow[11]==one,"historical wire relabelled");
        } else if(mode=="dual") {
            m.localPlayerShots.Remove(a); GateCaptureBefore(m,a,out state);
            Map(m,a,12); GateCaptureAfter(m,a,state,true);
            Check(p.captureBorrow[11]==p.captureBorrow[12],"same-borrow conflict hidden");
        } else if(mode=="interrupted") {
            m.localPlayerShots.Remove(a); GateCaptureBefore(m,a,out state);
            GatePoolEnd(a); GatePoolSpawn(a); Map(m,a,13); GateCaptureAfter(m,a,state,true);
            Check(!p.captureBorrow.ContainsKey(13),"cross-boundary capture");
            m.localPlayerShots.Remove(a); GateCaptureBefore(m,a,out state);
            Map(m,a,14); GateCaptureAfter(m,a,state,false);
            Check(!p.captureBorrow.ContainsKey(14),"skipped original");
        }
        return p.rows.ToArray();
    }
    static void MarkSent(Mod3328 m,uint w){
        var entry=(Entry3328)m.playerShotProduction[w];
        entry.targetCount=1; entry.target0=new Target3328 {birthSent=true};
    }
    static void Map(Mod3328 m,Projectile a,uint w){
        var row=new Row3328 {frame=new Frame3328 {projectile=a,id=w}};
        m.localPlayerShots[a]=row;
        m.playerShotProduction[w]=new Entry3328 {Local=new Local3328 {value=row}};
    }
}
'@
$tf = $src.IndexOf('    sealed class TrailWitness')
$te = $src.IndexOf('    int gateSlot;', $tf)
Add-Type -TypeDefinition ($pre + [Environment]::NewLine + $src.Substring($tf,$te-$tf) + $src.Substring($first,$last-$first) + $src.Substring($wf,$we-$wf) + $post) -CompilerOptions '/langversion:5' -WarningAction SilentlyContinue -IgnoreWarnings
$all=@{}
foreach ($mode in 'early','pending','reborrow','conflict','dual','unknown','untrusted','interrupted','poll_reborrow','poll_delayed','sent_delayed','sent_reborrow') {
    $all[$mode] = @([Probe3328]::Run($mode) | ForEach-Object { $_ | ConvertFrom-Json })
}
$analyzer = @'
import json, sys
sys.path.insert(0,sys.argv[1])
from sweep_gates import visual_occupation
groups=json.load(sys.stdin)
for m,rows in groups.items():
    hits=[] if m not in ("unknown","untrusted") else [{"type":"hit","payload":{"route":"shot77","entityId":1,"visualId":10}}]
    got=set(visual_occupation(rows,[],hits,77))
    expect={"conflict":{"SOURCE_GEN_UNPROVEN"},"dual":{"CONCURRENT_SOURCE_WIRES"},
            "unknown":{"SOURCE_GEN_UNPROVEN","SHOT_CAPTURE_UNPROVEN"},
            "untrusted":{"SOURCE_GEN_UNPROVEN","SHOT_CAPTURE_UNPROVEN"}}.get(m,set())
    assert got==expect,(m,got,expect,rows)
    births=[r["payload"] for r in rows if r["type"]=="shot_native"]
    wires=[r["payload"] for r in rows if r["type"]=="shot_source_wire"]
    if m in ("early","pending","reborrow","interrupted"):
        assert births and len(wires)==(2 if m=="reborrow" else 1),(m,rows)
        assert [(r["instance"],r["borrowGen"]) for r in births]==[(r["instance"],r["borrowGen"]) for r in wires],(m,rows)
    if m=="early": assert rows[0]["type"]=="shot_source_wire",rows
    if m=="pending": assert rows[0]["type"]=="shot_native",rows
    if m in ("poll_reborrow","poll_delayed","sent_delayed","sent_reborrow"):
        captures=[r["payload"] for r in rows if r["type"]=="shot_capture"]
        assert len(births)==len(wires)==len(captures)==1,(m,rows)
        assert wires[0]["wire"]==captures[0]["wire"]==11,(m,rows)
        assert births[0]["instance"]==wires[0]["instance"]==captures[0]["instance"]==31,(m,rows)
        assert births[0]["borrowGen"]==wires[0]["borrowGen"]==captures[0]["borrowGen"]>0,(m,rows)
        if m.startswith("sent_"):
            assert [r["type"] for r in rows[:4]]==["shot_sent","shot_native","shot_source_wire","shot_capture"],(m,rows)
            assert [r["payload"]["wire"] for r in rows if r["type"]=="shot_sent"]==([11,12] if m=="sent_reborrow" else [11]),(m,rows)
        else: assert rows[0]["type"]=="shot_native",(m,rows)
        if m in ("poll_reborrow","sent_reborrow"):
            missing=[{"type":"hit","payload":{"route":"shot77","entityId":12,"visualId":10}}]
            assert set(visual_occupation(rows,[],missing,77))=={"SOURCE_GEN_UNPROVEN","SHOT_CAPTURE_UNPROVEN"},rows
    print(m,":",",".join(sorted(got)) or "OK")
print("PASS",len(groups),"scenarios; production hook projection + unchanged visual_occupation")
'@
$all | ConvertTo-Json -Depth 8 -Compress | python -B -c $analyzer (Join-Path $PSScriptRoot '../sweep')
if ($LASTEXITCODE -ne 0) { throw "Analyzer exit $LASTEXITCODE" }
