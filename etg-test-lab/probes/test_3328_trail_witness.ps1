# Offline projection: real probe birth, binding, geometry validation, emission and case boundaries.
$ErrorActionPreference='Stop'
$src=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RuntimeDiffProbe.cs'))
function Section($from,$to) {
    $i=$src.IndexOf($from,[StringComparison]::Ordinal); if($i -lt 0){throw "Missing $from"}
    $j=$src.IndexOf($to,$i,[StringComparison]::Ordinal); if($j -le $i){throw "Missing $to"}
    return $src.Substring($i,$j-$i)
}
$parts=@(
 (Section '    sealed class TrailWitness' '    int gateSlot;')
 (Section '    public static void BeginGunGate(' '    public static void SetItemObserverSlot')
 (Section '    public static void GunGateBirth(' '    bool traceShotPath')
 (Section '    bool GateOwnerMatches(' '    // Product capture can run')
 (Section '    public static void GatePoolSpawn(' '    static uint GateMappedWire(')
 (Section '    public static void EndGunGate()' '    static bool Visible')
 (Section '    static bool Visible(Renderer r)' '    // All census members are fields.')
 (Section '    readonly List<int> trailIndices' '    // Called by the Driver every update')
 (Section '    sealed class MeshBirth' '    sealed class DerivedEdge')
)
if(!$src.Contains('if (gateArmed && gateTrails.Count != 0) ObserveTrails(mod, phase, publish);')){throw 'Missing census call'}
if(!$src.Contains('+ ReceiverTrailGeometry(r) + ",\"seenByCamera\":"')){throw 'Missing receiver row geometry'}
$pre=@'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
public class Obj {
    public int id; public bool dead;
    public int GetInstanceID(){return id;}
    public static bool operator ==(Obj a,Obj b){
        bool x=ReferenceEquals(a,null)||a.dead, y=ReferenceEquals(b,null)||b.dead;
        return x||y?x==y:ReferenceEquals(a,b);
    }
    public static bool operator !=(Obj a,Obj b){return !(a==b);}
    public override bool Equals(object other){return ReferenceEquals(this,other);}
    public override int GetHashCode(){return base.GetHashCode();}
}
public class Xform { public Xform parent; public bool IsChildOf(Xform x){return ReferenceEquals(parent,x);} }
public class GO {public bool activeInHierarchy=true;}
public class GameActor : Obj {}
public class Gun : Obj {public GameActor CurrentOwner;public int PickupObjectId=77;}
public class Renderer:Obj{
    public bool enabled=true;public readonly GO gameObject=new GO();public MeshFilter filter;
    public T GetComponent<T>() where T:class {return filter as T;}
}
public class tk2dBaseSprite {public Renderer renderer;} public class Sprite:tk2dBaseSprite {}
public enum MeshTopology{Triangles,Lines}
public class Mesh:Obj {
    public bool isReadable=true;public int subMeshCount=1,vertexCount=64;public MeshTopology topology;
    public int[] indices={0,1,2,2,3,0,0,0,0,0,0,0};
    public MeshTopology GetTopology(int n){return topology;}
    public void GetTriangles(List<int> dst,int n){dst.Clear();dst.AddRange(indices);}
}
public class MeshFilter:Obj{public Mesh sharedMesh=new Mesh(); public TrailController trail; public Projectile parent;
    public T GetComponent<T>() where T:class {return trail as T;}
    public T GetComponentInParent<T>() where T:class {return parent as T;}
}
public class TrailController:Obj{
    public readonly Xform transform=new Xform();public readonly GO gameObject=new GO();
    public Renderer renderer=new Renderer();public MeshFilter filter=new MeshFilter{id=301};
    public bool destroyOnEmpty=true;public ArrayList m_bones=new ArrayList{1,2};
    public tk2dBaseSprite art=new Sprite();public T GetComponent<T>() where T:class{return typeof(T)==typeof(MeshFilter)?filter as T:typeof(T)==typeof(tk2dBaseSprite)?art as T:renderer as T;}
}
public class Projectile:Obj{
    public readonly Xform transform=new Xform(); public readonly GO gameObject=new GO();
    public GameActor Owner;public Gun PossibleSourceGun;
    public bool SpawnedFromOtherPlayerProjectile;public TrailController[] children;public Sprite sprite;public string name="test";
    public T[] GetComponentsInChildren<T>(bool include){if(typeof(T)==typeof(tk2dBaseSprite)){var l=new List<T>();if(sprite!=null)l.Add((T)(object)sprite);foreach(var t in children)l.Add((T)(object)t.art);return l.ToArray();}return (T[])(object)children;}
}
public static class Time{public static int frameCount=19;}
public class Shot{public uint id;} public class Frame{public Shot shot;public byte part;public bool primaryBeam;}
public class Row{public Projectile projectile;public Frame frame;public object registeringTrail;} public class FrozenTicket{public Projectile projectile;public MeshFilter filter;public TrailController component;public int resolvedPart;public uint shotId; public ulong lease;public bool originalEnded,beamSource;}
public class AdmissionFixture {public string phase="DetachedVerifiedAwaitingGeometry",firstReject="mesh_admission";public bool originalEnded=true;public uint shotId=19;public ulong lease=311;} public class Mod{public Hashtable localPlayerMeshes=new Hashtable(), localPlayerTrails=new Hashtable();}
public class ProbeTrail3328{
    sealed class P4SpawnWitness {} // BeginGunGate only clears the P4 cache in this projection.
    readonly Dictionary<Projectile, P4SpawnWitness> p4Prefabs = new Dictionary<Projectile, P4SpawnWitness>();
    readonly HashSet<int> frozenCaptures=new HashSet<int>(),beamGenerations=new HashSet<int>();
    void ForgetFrozen(int gen){} void PublishFrozen(Projectile s,uint w,int g){}
    void SyncFault(Exception e){throw e;}
    bool RootedParent(Projectile p,int g){return nativeBorrow.Contains(g);}
    static void Register(Mod m,TrailController t,Row row){
        t.filter.trail=t;t.filter.parent=row.projectile;m.localPlayerMeshes[t.filter]=row;
        MeshRegistered(m.localPlayerMeshes,t.filter,row,true);
    }
    static ProbeTrail3328 active;int gateId,gateSlot,remoteSlot,gateSourceShot,nextBorrow; string gateCase;
    bool gateArmed,gateLocal,gateSeen,gateFlashSeen;GameActor gateOwner;Gun gateGun;
    Dictionary<Projectile,int> gateBorrow=new Dictionary<Projectile,int>();
    Dictionary<uint,int> captureInstance=new Dictionary<uint,int>(),captureBorrow=new Dictionary<uint,int>();
    HashSet<int> nativeBorrow=new HashSet<int>();Dictionary<int,List<uint>> pendingSource=new Dictionary<int,List<uint>>();
    HashSet<uint> confirmedSource=new HashSet<uint>(),publishedSource=new HashSet<uint>(),tracedBirth=new HashSet<uint>(),tracedSent=new HashSet<uint>();
    HashSet<int> gateMeshViews=new HashSet<int>(),gateMeshEnds=new HashSet<int>(),syncSeen=new HashSet<int>(),gateRenderers=new HashSet<int>(),gateFlash=new HashSet<int>();
    HashSet<Projectile> gateProjectiles=new HashSet<Projectile>(); List<string> rows=new List<string>();
    static string Yes(bool b){return b?"true":"false";} static string Num(long x){return x.ToString(System.Globalization.CultureInfo.InvariantCulture);}
    static string Quote(string x){return "\""+x+"\"";}
    static object GateField(object o,string n){return o.GetType().GetField(n).GetValue(o);}
    void Add(string k,string p){rows.Add(k+" "+p);}
    bool TryPublishBoundSource(uint wire,int id,out int gen){throw new Exception("trail fixture cannot confirm a shot wire");}
'@
$post=@'
    public static string[] ReceivingGeometry(){
        var p=new ProbeTrail3328();
        var mesh=new Mesh{vertexCount=48};var renderer=new Renderer{id=543,filter=new MeshFilter{sharedMesh=mesh}};
        string same="{\"drawing\":" + Yes(Visible(renderer)) + ",\"vertices\":" + Num(mesh.vertexCount);
        string positive=same+p.ReceiverTrailGeometry(renderer)+"}";
        mesh.indices=new int[12];string padding=same+p.ReceiverTrailGeometry(renderer)+"}";
        mesh.isReadable=false;string unreadable=same+p.ReceiverTrailGeometry(renderer)+"}";
        renderer.filter=null;string missing=same+p.ReceiverTrailGeometry(renderer)+"}";
        return new[]{positive,padding,unreadable,missing};
    }
    public static string[] ZeroLifetime(){
        var p=active=new ProbeTrail3328();var own=new GameActor();var g=new Gun{CurrentOwner=own};
        BeginGunGate("zero",77,2,true,g);p.gateArmed=true;Time.frameCount=51;
        var tr=new TrailController{id=-31};var a=new Projectile{id=-22,Owner=own,children=new[]{tr}};
        tr.filter.sharedMesh.indices=new int[6];GunGateBirth(a);var m=new Mod();m.localPlayerTrails[tr]=new AdmissionFixture();
        p.ObserveTrails(m,"fire",false);Time.frameCount++;tr.filter.sharedMesh.isReadable=false;
        p.ObserveTrails(m,"fire",false);Time.frameCount++;tr.dead=true;
        p.ObserveTrails(m,"tail",true);var receipts=p.rows.FindAll(x=>x.StartsWith("trail_admission_observed"));Assert(receipts.Count==1 && receipts[0].Contains("DetachedVerifiedAwaitingGeometry") && receipts[0].Contains("mesh_admission") && receipts[0].Contains("311"),"bounded frozen ticket receipt");return p.rows.FindAll(x=>x.StartsWith("trail_component_")).ToArray();
    }
    public static string[] ShadowEvidence(string mode){
        var p=active=new ProbeTrail3328();var own=new GameActor();var g=new Gun{CurrentOwner=own};
        BeginGunGate("shadow",77,2,false,g);p.gateArmed=true;Time.frameCount=70;
        var tr=new TrailController{id=-31,renderer=new Renderer{id=954}};
        var body=mode=="alias"?tr.renderer:new Renderer{id=955};
        var a=new Projectile{id=-22,Owner=own,children=new[]{tr},sprite=new Sprite{renderer=body}};
        p.TrackTrailBirth(tr,a,1,true);var m=new Mod();var first=tr.filter;
        if(mode=="filter")tr.filter=new MeshFilter{id=first.id};
        if(mode=="renderer")tr.renderer=new Renderer{id=954};
        p.ObserveTrails(m,"fire",false);
        tr.filter=first;Time.frameCount++;p.ObserveTrails(m,"fire",true);
        Time.frameCount++;tr.dead=true;p.ObserveTrails(m,"tail",true);
        return p.rows.FindAll(x=>x.StartsWith("shadow_trail_")).ToArray();
    }
    public static string[] Revived(){
        var p=active=new ProbeTrail3328();var own=new GameActor();var g=new Gun{CurrentOwner=own};
        BeginGunGate("revived",77,2,true,g);p.gateArmed=true;Time.frameCount=71;
        var tr=new TrailController{id=-31};var a=new Projectile{id=-22,Owner=own,children=new[]{tr}};
        GunGateBirth(a);var m=new Mod();var row=new Row{projectile=a,frame=new Frame{shot=new Shot{id=13},part=2}};
        Register(m,tr,row);GatePoolEnd(a);tr.m_bones.Clear();tr.filter.sharedMesh.indices=new int[6];
        Time.frameCount++;p.ObserveTrails(m,"zero",false);
        Time.frameCount++;tr.filter.sharedMesh.indices=new[]{0,1,2,2,3,0};
        p.ObserveTrails(m,"reappeared",false);Time.frameCount++;p.ObserveTrails(m,"reappeared",true);
        return p.rows.FindAll(x=>x.StartsWith("owned_trail_terminal ")||x.StartsWith("trail_component_revived ")).ToArray();
    }
    static int checks;static void Assert(bool v,string m){if(!v)throw new Exception(m);checks++;}
    public static string[] Delayed(string mode){
        var p=active=new ProbeTrail3328();var own=new GameActor();var g=new Gun{CurrentOwner=own};
        BeginGunGate("deferred",77,2,true,g);p.gateArmed=true;
        var tr=new TrailController{id=-31};var a=new Projectile{id=-22,Owner=own,children=new[]{tr}};
        Time.frameCount=100;GunGateBirth(a);
        var m=new Mod();var row=new Row{projectile=a,frame=new Frame{shot=new Shot{id=13},part=2}};
        m.localPlayerMeshes[tr.filter]=row;
        Time.frameCount=101;Register(m,tr,row);p.ObserveTrails(m,"first",false);
        Time.frameCount=102;tr.filter.sharedMesh.vertexCount=8;p.ObserveTrails(m,"later",false);
        var obs=p.rows.FindAll(x=>x.StartsWith("owned_trail_"));
        if(obs.Count!=1 || !obs[0].Contains("register"))throw new Exception("must verify at admission, not census");
        bool publishLost=mode=="missing"||mode=="changed";
        if(mode=="missing")m.localPlayerMeshes.Clear();
        else {a.Owner=new GameActor();row.frame.shot.id=88;row.frame.part=9;}
        Time.frameCount=105;tr.renderer.enabled=false;p.ObserveTrails(m,"source-loss",publishLost);
        if(mode!="end-live"){
            p.gateBorrow.Remove(a);tr.m_bones.Clear();tr.filter.sharedMesh.indices=new int[6];
            Time.frameCount=109;p.ObserveTrails(m,"spent",false);
            if(p.rows.Exists(x=>x.StartsWith("owned_trail_terminal ")))throw new Exception("unpublished terminal emitted");
            if(mode!="end"){
                Time.frameCount=119;p.ObserveTrails(m,"flush",true);p.ObserveTrails(m,"flush",true);
            }
        }
        EndGunGate();EndGunGate();
        return p.rows.FindAll(x=>x.StartsWith("owned_trail_")).ToArray();
    }
    public static string[] Binding(string mode){
        var p=active=new ProbeTrail3328();var own=new GameActor();var gun=new Gun{CurrentOwner=own};
        BeginGunGate("binding",77,2,true,gun);p.gateArmed=true;
        var tr=new TrailController{id=331};var a=new Projectile{id=221,Owner=own,children=new[]{tr}};
        GatePoolSpawn(a);GunGateBirth(a);
        var m=new Mod();var row=new Row{projectile=a,frame=new Frame{shot=new Shot{id=13},part=2}};
        m.localPlayerMeshes[tr.filter]=row;
        if(mode!="never"){Register(m,tr,row);p.ObserveTrails(m,"trust",false);}
        if(mode=="owner-lost") {a.Owner=null;a.gameObject.activeInHierarchy=false;}
        else if(mode=="unknown-owner") a.Owner=null;
        else if(mode=="unknown-gen") p.gateBorrow.Remove(a); // Simulate one failed lookup, not a pool-end hook.
        else if(mode=="no-observer") p.gateOwner=null;
        else if(mode!="dual-live") {GatePoolEnd(a);a.Owner=null;}
        if(mode=="reborrow" || mode=="new-claim"){
            a.Owner=own;a.children=mode=="new-claim"?new[]{tr}:new TrailController[0];
            GatePoolSpawn(a);GunGateBirth(a);
        }
        if(mode=="other" || mode=="dual-live" || mode=="dual-after"){
            var b=new Projectile{id=222,Owner=own,children=mode=="other"?new TrailController[0]:new[]{tr}};
            GatePoolSpawn(b);GunGateBirth(b);if(mode=="other")row.projectile=b;
        }
        if(mode=="wire")row.frame.shot.id=27;
        if(mode=="part")row.frame.part=9;
        if(mode=="filter"){m.localPlayerMeshes.Clear();tr.filter=new MeshFilter{id=301};m.localPlayerMeshes[tr.filter]=row;}
        if(mode=="row")m.localPlayerMeshes[tr.filter]=new Row{projectile=a,frame=row.frame};
        if(mode=="null-source")row.projectile=null;
        if(mode=="missing")m.localPlayerMeshes.Clear();
        p.ObserveTrails(m,"now",true);
        return p.rows.FindAll(x=>x.StartsWith("owned_trail_sample ")).ToArray();
    }
    public static void LateHook(string mode){
        var p=active=new ProbeTrail3328();var own=new GameActor();var g=new Gun{CurrentOwner=own};
        BeginGunGate("late",77,2,true,g);p.gateArmed=true;
        var t=new TrailController{id=110};var old=new Projectile{id=74,Owner=own,children=new[]{t},sprite=new Sprite()};
        GatePoolSpawn(old);GunGateBirth(old);int gen=p.gateBorrow[old];
        p.captureInstance[42]=old.id;p.captureBorrow[42]=gen;p.confirmedSource.Add(42);
        var ticket=new FrozenTicket{component=t,projectile=old,filter=t.filter,resolvedPart=2,lease=8,shotId=42,originalEnded=true};
        bool ownerRetired=mode.StartsWith("owner-retired-");
        if(ownerRetired||mode=="confirmed-fake-null"){
            ticket.originalEnded=!ownerRetired;old.Owner=new GameActor();old.children=new TrailController[0];
            old.dead=mode!="owner-retired-live";Assert(!ReferenceEquals(old,null)&&(old==null)==old.dead,"native fake-null control");
        }else {GatePoolEnd(old);old.children=mode=="claim"?new[]{t}:new TrailController[0];GatePoolSpawn(old);GunGateBirth(old);}
        var m=new Mod();var row=new Row{projectile=old,frame=new Frame{shot=new Shot{id=113},part=2},registeringTrail=ticket};
        if(mode=="wronggen")p.captureBorrow[42]=p.gateBorrow[old];
        if(mode=="wrongpart"){ticket.resolvedPart=3;row.frame.part=3;}
        if(mode=="filter")ticket.filter=new MeshFilter{id=t.filter.id};
        if(mode=="component")ticket.component=new TrailController{id=t.id};
        if(mode=="wire")p.meshBirths[113]=null;
        Register(m,t,row);var w=p.gateTrails[t];
        bool expectBound=mode=="ok"||mode=="confirmed-fake-null";
        Assert((w.Wire==113 && w.Gen==gen && w.Part==2 && !w.RegistrationConflict)==expectBound,"late actual Register "+mode);
        if(!expectBound)Assert(w.RegistrationConflict,"negative must latch "+mode);
        else Assert(p.rows.Exists(x=>x.Contains("\"frozenBirthProof\":true")),"explicit frozen proof");
    }
    public static int Run(){
        foreach(string mode in new[]{"ok","wronggen","wrongpart","filter","component","wire","claim","owner-retired-live","owner-retired-dead","confirmed-fake-null"})LateHook(mode);
        var p=active=new ProbeTrail3328();var own=new GameActor();var g=new Gun{CurrentOwner=own};
        BeginGunGate("r1",77,2,true,g);p.gateArmed=true;
        var tr=new TrailController{id=-31};var a=new Projectile{id=-22,Owner=own,children=new[]{tr}};
        GunGateBirth(a);var w=p.gateTrails[tr];int first=p.gateBorrow[a];
        var m=new Mod();var row=new Row{projectile=a,frame=new Frame{shot=new Shot{id=13},part=2}};
        Register(m,tr,row);
        p.ObserveTrails(m,"shot",true);Assert(first>0 && w.Gen==first && w.SourceId==-22 && w.TrailId==-31,"original birth");
        Assert(w.Case=="r1"&&w.Slot==2&&w.Wire==13&&w.Part==2&&w.FilterId==301&&w.HadIndices,"first proven tuple");
        Assert(p.rows[p.rows.Count-1].Contains("\"effectiveIndices\":6")&&p.rows[p.rows.Count-1].Contains("\"ownerVerified\":true"),"effective draw, binding");
        GunGateBirth(a);Assert(ReferenceEquals(w,p.gateTrails[tr])&&w.Wire==13,"duplicate birth reset");
        m.localPlayerMeshes.Clear();p.ObserveTrails(m,"settle",true);string s=p.rows[p.rows.Count-1];
        Assert(s.Contains("\"bindingState\":\"missing\"")&&s.Contains("\"ownerVerified\":false")&&s.Contains("\"wire\":0")&&s.Contains("\"boundWire\":13")&&s.Contains("\"part\":-1"),"registry loss not owner credit");
        m.localPlayerMeshes[tr.filter]=row;a.Owner=new GameActor();p.ObserveTrails(m,"settle",true);
        Assert(p.rows[p.rows.Count-1].Contains("\"bindingState\":\"conflict\"")&&p.rows[p.rows.Count-1].Contains("\"ownerVerified\":false"),"changed owner");
        a.Owner=own;row.frame.shot.id=27;p.ObserveTrails(m,"settle",true);
        Assert(w.Wire==13&&p.rows[p.rows.Count-1].Contains("\"currentWire\":27")&&p.rows[p.rows.Count-1].Contains("\"ownerVerified\":false"),"wire fork not rebound");
        row.frame.shot.id=13;tr.renderer.enabled=false;tr.filter.sharedMesh.indices=new int[6];p.ObserveTrails(m,"settle",true);
        Assert(w.Terminal==null&&p.rows[p.rows.Count-1].Contains("\"drawing\":false"),"paused draw still alive");
        p.gateBorrow.Remove(a);var next=new TrailController{id=-32};a.children=new[]{tr,next};GunGateBirth(a);
        Assert(p.gateBorrow[a]>first&&w.Gen==first&&p.gateTrails[next].Gen==p.gateBorrow[a],"new birth cannot steal old trail");
        p.ObserveTrails(m,"settle",true);Assert(w.Terminal==null && !w.TerminalSent,"bones still live");
        tr.m_bones.Clear();tr.destroyOnEmpty=false;p.ObserveTrails(m,"settle",true);Assert(w.Terminal==null,"may re-extend");
        tr.destroyOnEmpty=true;tr.transform.parent=a.transform;p.ObserveTrails(m,"settle",true);Assert(w.Terminal==null,"not detached");
        tr.transform.parent=null;tr.filter.sharedMesh.indices=new[]{0,1,999,2,3,0};p.ObserveTrails(m,"settle",true);Assert(w.Terminal==null,"malformed indices not empty");
        tr.filter.sharedMesh.isReadable=false;tr.filter.sharedMesh.indices=new int[6];p.ObserveTrails(m,"settle",true);Assert(w.Terminal==null,"unreadable is unknown");
        tr.filter.sharedMesh.isReadable=true;tr.gameObject.activeInHierarchy=false;p.ObserveTrails(m,"settle",true);Assert(w.Terminal==null,"inactive is not destroyed");
        tr.gameObject.activeInHierarchy=true;p.ObserveTrails(m,"zero",false);Assert(w.Terminal=="indices_exhausted"&&!w.TerminalSent,"terminal latched not published");
        tr.dead=true;p.ObserveTrails(m,"after",true);p.ObserveTrails(m,"after",true);
        var ends=p.rows.FindAll(x=>x.StartsWith("owned_trail_terminal "));
        Assert(ends.Count==1&&ends[0].Contains("\"effectiveIndices\":0")&&ends[0].Contains("\"phase\":\"zero\"")&&ends[0].Contains("\"reason\":\"indices_exhausted\""),"terminal once with original observation");
        next.dead=true;p.ObserveTrails(m,"end",false);Assert(p.rows.FindAll(x=>x.StartsWith("owned_trail_terminal ")).Count==1,"pending destroy");
        EndGunGate();ends=p.rows.FindAll(x=>x.StartsWith("owned_trail_terminal "));Assert(ends.Count==2&&ends[1].Contains("\"reason\":\"destroyed\"")&&p.gateTrails.Count==0,"end flush and clear");
        BeginGunGate("r2",77,3,true,g);p.gateArmed=true;
        var u=new TrailController{id=-45};a.Owner=new GameActor();a.children=new[]{u};GunGateBirth(a);
        m.localPlayerMeshes[u.filter]=row;p.ObserveTrails(m,"shot",true);
        Assert(p.gateTrails.Count==1&&p.gateTrails[u].Gen==0&&p.gateTrails[u].Wire==0&&!p.gateBorrow.ContainsKey(a),"case isolation/zero generation");
        Assert(p.rows[p.rows.Count-1].Contains("\"caseId\":\"r2\"")&&p.rows[p.rows.Count-1].Contains("\"ownerSlot\":3"),"new case/slot");
        Assert(!p.rows.Exists(x=>x.StartsWith("shot_source_wire ")),"never publish projectile provenance");
        BeginGunGate("r3",77,1,true,g);Assert(p.gateTrails.Count==0,"begin clear");
        return checks;
    }
}
'@
Add-Type -TypeDefinition ($pre+[Environment]::NewLine+($parts -join [Environment]::NewLine)+$post) -CompilerOptions '/langversion:5' -WarningAction SilentlyContinue -IgnoreWarnings
$n=[ProbeTrail3328]::Run()
# Parse the actual production emission payload, not an independently constructed wire record.
$extra=0
function Verify([bool]$ok,[string]$why){if(!$ok){throw $why};$script:extra++}
$remoteMesh=@([ProbeTrail3328]::ReceivingGeometry() | ForEach-Object { $_ | ConvertFrom-Json -AsHashtable })
Verify ($remoteMesh.Count -eq 4 -and @($remoteMesh | Where-Object { !$_.drawing -or $_.vertices -ne 48 }).Count -eq 0) 'receiver states have identical visibility and vertex counts'
Verify ($remoteMesh[0].effectiveIndices -eq 6) 'receiver mesh has six actual triangle indices'
Verify ($remoteMesh[1].effectiveIndices -eq 0) 'enabled receiver with padding triangles is not drawn'
Verify ($remoteMesh[2].effectiveIndices -eq -1 -and $remoteMesh[3].effectiveIndices -eq -1) 'unreadable or detached mesh is unknown'
$life=@([ProbeTrail3328]::ZeroLifetime() | ForEach-Object { ($_ -split ' ',2)[1] | ConvertFrom-Json -AsHashtable })
Verify ($life.Count -eq 4 -and $life[0].birthFrame -eq 51 -and $life[0].birthFilter -eq 301) "component birth identity"
Verify ($life[1].observedFrame -eq 51 -and $life[1].sameFilter -and $life[1].effectiveIndices -eq 0) "original filter readable empty"
Verify ($life[2].observedFrame -eq 52 -and $life[2].effectiveIndices -eq -1 -and !$life[2].destroyed) "unreadable is not empty"
Verify ($life[3].observedFrame -eq 53 -and $life[3].destroyed -and $life[3].birthFilter -eq 301) "original component destroyed"
foreach($mode in 'valid','alias','filter','renderer'){
    $s=@([ProbeTrail3328]::ShadowEvidence($mode))
    $draw=@($s | Where-Object { $_.StartsWith('shadow_trail_draw ') })
    $bad=@($s | Where-Object { $_.StartsWith('shadow_trail_conflict ') })
    if($mode -eq 'valid'){
        Verify ($draw.Count -eq 2 -and $bad.Count -eq 0 -and $s[-1].StartsWith('shadow_trail_end ')) 'draw and independent destroy'
        $p=($draw[0] -split ' ',2)[1]|ConvertFrom-Json -AsHashtable
        Verify ($p.renderer -eq 954 -and $p.bodyRenderer -eq 955 -and $p.sameFilter -and $p.currentFilter -eq 301) 'distinct frozen renderer and filter'
    }else{
        Verify ($draw.Count -eq 0 -and $bad.Count -eq 1) "$mode cannot emit or recover draw"
    }
}
$revived=@([ProbeTrail3328]::Revived())
Verify ($revived.Count -eq 2 -and $revived[0].StartsWith('owned_trail_terminal ') -and $revived[1].StartsWith('trail_component_revived ')) 'latch one terminal and one revival'
$terminal=($revived[0] -split ' ',2)[1]|ConvertFrom-Json -AsHashtable
$rev=($revived[1] -split ' ',2)[1]|ConvertFrom-Json -AsHashtable
Verify ($terminal.observedFrame -eq 72 -and $terminal.reason -eq 'indices_exhausted' -and $rev.observedFrame -eq 73 -and $rev.effectiveIndices -eq 6) 'revival does not overwrite first End'
foreach($mode in 'missing','changed','late','end','end-live'){
    $rows=@([ProbeTrail3328]::Delayed($mode) | ForEach-Object {
        $k,$body=$_ -split ' ',2
        [pscustomobject]@{kind=$k; q=($body | ConvertFrom-Json -AsHashtable)}
    })
    $live=$mode -eq 'end-live'; $current=$mode -in 'missing','changed'
    $want=if($live){1}elseif($current){3}else{2}
    Verify ($rows.Count -eq $want) "$mode repeated or lost evidence"
    $q=$rows[0].q
    Verify ($rows[0].kind -ceq 'owned_trail_sample' -and $q.ownerVerified -is [bool] -and $q.ownerVerified -and $q.bindingState -ceq 'verified') "$mode missing initial trusted sample"
    Verify ($q.observedFrame -eq 101 -and $q.phase -ceq 'register' -and $q.caseId -ceq 'deferred' -and $q.ownerSlot -eq 2) "$mode stamped at delivery or wrong case"
    Verify ($q.sourceShot -eq -22 -and $q.trail -eq -31 -and $q.borrowGen -gt 0 -and $q.currentFilter -eq 301 -and $q.boundFilter -eq 301) "$mode lost original provenance"
    Verify ($q.wire -eq 13 -and $q.boundWire -eq 13 -and $q.currentWire -eq 13 -and $q.part -eq 2 -and $q.boundPart -eq 2 -and $q.currentPart -eq 2) "$mode not the original binding"
    Verify ($q.vertices -eq 64 -and $q.effectiveIndices -eq 6 -and $q.drawing -is [bool] -and $q.drawing) "$mode geometry not frozen"
    if($current){
        $c=$rows[1].q
        Verify ($rows[1].kind -ceq 'owned_trail_sample' -and $c.observedFrame -eq 105 -and $c.phase -ceq 'source-loss' -and $c.ownerVerified -is [bool] -and !$c.ownerVerified -and $c.wire -eq 0 -and $c.part -eq -1) "$mode falsely credited the publishing frame"
        $state=if($mode -eq 'missing'){'missing'}else{'conflict'}
        Verify ($c.bindingState -ceq $state -and $c.boundWire -eq 13 -and $c.boundPart -eq 2) "$mode lost binding state"
    }
    if(!$live){
        $t=$rows[-1].q
        Verify ($rows[-1].kind -ceq 'owned_trail_terminal' -and $t.reason -ceq 'indices_exhausted' -and $t.phase -ceq 'spent' -and $t.observedFrame -eq 109) "$mode terminal out of order or wrong frame"
        Verify ($t.wire -is [long] -and $t.part -is [long] -and $t.wire -eq $t.boundWire -and $t.part -eq $t.boundPart -and $t.wire -eq 13 -and $t.part -eq 2) "$mode terminal identity is not frozen"
        $cw=if($mode -eq 'missing'){0}else{88};$cp=if($mode -eq 'missing'){-1}else{9}
        Verify ($t.currentWire -eq $cw -and $t.currentPart -eq $cp -and $t.borrowGen -eq $q.borrowGen) "$mode current vs frozen binding collapsed"
    }
}
# Verify the real birth/spawn/end hooks, frozen chronological evidence, and emitted JSON.
$matrix=@(
    'pool retained 0 1 0 1','reborrow retained 0 1 1 1','owner-lost retained 1 1 0 1',
    'never conflict 0 1 0 0','unknown-owner conflict 1 1 0 1','no-observer conflict 1 1 0 1',
    'unknown-gen conflict 0 1 1 1','other conflict 0 0 1 1','dual-live conflict 1 1 1 1',
    'dual-after conflict 0 1 0 1','new-claim conflict 0 1 1 1',
    'wire conflict 0 1 0 1','part conflict 0 1 0 1','filter conflict 0 1 0 0',
    'row conflict 0 1 0 1','null-source conflict 0 0 0 1','missing missing 0 0 0 1'
)
foreach($line in $matrix){
    $mode,$state,$g,$s,$o,$f=$line -split ' '
    $rows=@([ProbeTrail3328]::Binding($mode) | ForEach-Object { ($_ -split ' ',2)[1] | ConvertFrom-Json -AsHashtable })
    $nrows=if($mode -eq 'never'){1}else{2}
    Verify ($rows.Count -eq $nrows) "$mode sample count"
    if($nrows -eq 2){
        $prior=$rows[0]
        Verify ($prior.phase -ceq 'register' -and $prior.bindingState -ceq 'verified' -and $prior.ownerVerified -is [bool] -and $prior.ownerVerified -and $prior.sameGen -and $prior.sourceMatch -and $prior.ownerMatch -and $prior.filterMatch) "$mode prior trusted binding"
    }
    $q=$rows[-1]
    Verify ($q.phase -ceq 'now' -and $q.bindingState -ceq $state -and $q.ownerVerified -is [bool] -and !$q.ownerVerified -and $q.wire -eq 0 -and $q.part -eq -1) "$mode state/false ownership sentinel"
    foreach($k in 'sameGen','sourceMatch','ownerMatch','filterMatch'){
        $v=@{sameGen=$g;sourceMatch=$s;ownerMatch=$o;filterMatch=$f}[$k]
        Verify ($q[$k] -is [bool] -and $q[$k] -eq ($v -ceq '1')) "$mode diagnostic $k"
    }
    if($mode -ne 'never'){
        Verify ($q.boundWire -eq 13 -and $q.boundPart -eq 2 -and $q.boundFilter -eq 301 -and $q.sourceShot -eq 221 -and $q.trail -eq 331 -and $q.borrowGen -eq $prior.borrowGen) "$mode original binding overwritten"
    }else{
        Verify ($q.boundWire -eq 0 -and $q.boundPart -eq -1 -and $q.boundFilter -eq 0) 'never trusted must not freeze'
    }
    $cw=if($mode -eq 'missing'){0}elseif($mode -eq 'wire'){27}else{13}
    $cp=if($mode -eq 'missing'){-1}elseif($mode -eq 'part'){9}else{2}
    Verify ($q.currentWire -eq $cw -and $q.currentPart -eq $cp -and $q.currentFilter -eq 301) "$mode current vs frozen fields"
}
"PASS $($n+$extra) checks (production birth, pool hooks, trail observation, terminal, Begin/End, deferred binding payloads; $($matrix.Count) binding scenarios)"
