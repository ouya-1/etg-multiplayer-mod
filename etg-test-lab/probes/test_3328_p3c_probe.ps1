$ErrorActionPreference='Stop'
$s=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RuntimeDiffProbe.cs'))
function Part($a,$b){$i=$s.IndexOf($a);$j=$s.IndexOf($b,$i);if($i -lt 0 -or $j -le $i){throw $a};$s.Substring($i,$j-$i)}
$c=@'
using System;using System.Collections;using System.Collections.Generic;using System.Reflection;using System.Globalization;
public class P3C {
public class Obj {public bool dead;public int id=55; public int GetInstanceID(){if(dead)throw new Exception("touched destroyed");return id;}
 public static bool operator ==(Obj a,Obj b){bool x=Object.ReferenceEquals(a,null)||a.dead,y=Object.ReferenceEquals(b,null)||b.dead;return x||y?x==y:Object.ReferenceEquals(a,b);}
 public static bool operator !=(Obj a,Obj b){return !(a==b);}public override bool Equals(object x){return ReferenceEquals(this,x);}public override int GetHashCode(){return base.GetHashCode();}}
public class Shader:Obj{public string name{get{if(dead)throw new Exception("dead shader");return "native";}}}
public class Material:Obj{public Shader shader;}public class Xform{public int position=3;}
public class Component:Obj{public GO gameObject=new GO();public Xform transform=new Xform();public Renderer[] renderers=new Renderer[0];public T[] GetComponentsInChildren<T>(bool b){return typeof(T)==typeof(Renderer)?(T[])(object)renderers:new T[0];}}
public class Renderer:Component{public Material sharedMaterial;public bool isVisible=true,enabled=true;} public class GO:Obj { public bool has,activeInHierarchy=true;public int layer=7; public T[] GetComponentsInChildren<T>(bool inactive){if(!inactive)throw new Exception();return new T[has?1:0];}}
public enum VFXPoolType {None,All,SequentialGroups,RandomGroups,Single} public class VFXPool {public VFXPoolType type;public VFXComplex[] effects;} public class VFXComplex {public VFXObject[] effects;} public class VFXObject {public GO effect;}
public class Projectile:Component{public object Owner;public Gun PossibleSourceGun;public Sprite sprite;public string name="a"; public T GetComponent<T>() where T:class{return null;}}
static class Time{public static int frameCount=1;}bool owner=true;
public class F{public uint id=9;public ushort template=7;public int spriteId=13,flags=17,position=8;public Projectile projectile;}
public class Row{public F frame=new F();}public class Mod{public Hashtable localPlayerShots=new Hashtable();}Mod syncModInst=new Mod();
FieldInfo sf=typeof(Row).GetField("frame"),si=typeof(F).GetField("id"),st=typeof(F).GetField("template");
static object Read(object x,object obj){return x;}static object GateField(object x,string n){return x.GetType().GetField(n).GetValue(x);}
static int SyncGun(object x,ushort t){return t;}string gateCase="case";
public List<string> rows=new List<string>();void Add(string t,string x){rows.Add(t+":"+x);}
public class BeamController:Component{public Projectile projectile;public object Owner,Gun;}
public class Gun{public object CurrentOwner;public int PickupObjectId=7;}
public class Sprite{public Renderer renderer;}public class RobotechProjectile:Projectile{public Data baseData=new Data();public int GetElapsedDistance(){return 0;}}
public class Data{public int range=8;}public class PlayerController{public Gun CurrentGun;}
public class TrailController{}void TrackTrailBirth(TrailController t,Projectile p,int g){}
HashSet<Projectile> gateProjectiles=new HashSet<Projectile>();
static bool Visible(Renderer r){return r != null && r.enabled && r.gameObject.activeInHierarchy;}
void SyncFault(Exception e){throw e;}
void Add(string t,string x,string room,int at,int fl){rows.Add(t+":"+room+":"+at+":"+fl+":"+x);}
public class MeshFilter:Obj{}
public class tk2dBaseSprite:Sprite {public MeshFilter filter=new MeshFilter();public T GetComponent<T>() where T:class{return filter as T;}}
class BeamTracked{public BeamController beam;public Projectile projectile;public tk2dBaseSprite bodySprite;public bool isSubBeam;}
class MeshFrame{public F shot=new F();public int part;}
class MeshRow{public BeamTracked trackedBeam;public Projectile projectile;public tk2dBaseSprite sprite;public bool isSubSprite;public MeshFrame frame=new MeshFrame();}
void Warn(string tag,Exception e){throw new Exception(tag,e);}
public class BasicBeamController:BeamController{} int gateSlot=1, floor=1,derivedEpoch=1;string roomName="r";bool gateLocal=true,gateArmed=true;
object gateOwner=new PlayerController();Gun gateGun=new Gun();static P3C active;
static string Num(long x){return x.ToString();}static string Quote(string x){return x==null?"null":"\""+x+"\"";}static string Yes(bool b){return b?"true":"false";}
'@
$c+=(Part '    static string MuzzleFields(' '    // Before firing')
$c+=(Part '    public static void GunGateBirth(' '    void TraceProduction(')
$c+=(Part '    string ViewBorrowField(' '    readonly List<int> trailIndices')
$c+=(Part '    bool MeshEpoch(' '    bool MeshOrigin(')
$c+=(Part '    sealed class BeamEdge' '    int audioGameThread;')
$c+=@'
static void Check(bool yes,string label){if(!yes)throw new Exception(label);}
static void CheckBind(P3C p,BeamController beam,bool body,bool sub,bool expect,string role){
 var primary=new tk2dBaseSprite{renderer=new Renderer{id=107}};var sprite=body?primary:new tk2dBaseSprite{renderer=new Renderer{id=109}};
 var tracked=new BeamTracked{beam=beam,projectile=beam.projectile,bodySprite=primary,isSubBeam=sub};
 var row=new MeshRow{trackedBeam=tracked,projectile=beam.projectile,sprite=sprite,isSubSprite=!body||sub};
 row.frame.shot.id=73;row.frame.part=body?0:2;var live=new Hashtable();live[sprite.filter]=row;int at=p.rows.Count;
 P3BeamMesh(live,sprite.filter,row,true);
 if(!expect){Check(p.rows.Count==at,"unconfirmed mesh binding");return;}
 Check(p.rows.Count==at+1&&p.rows[at].StartsWith("beam_mesh_bind:")&&p.rows[at].Contains("\"partRole\":"+Quote(role))&&p.rows[at].Contains("\"beamInstance\":"+beam.id+",")&&p.rows[at].Contains("\"beamBorrowGen\":"+p.gateBorrow[beam.projectile]+",")&&p.rows[at].Contains("\"meshWire\":73,"),"actual mesh registration "+role);
}
static P3C New(out Projectile a,out Row r){var p=active=new P3C();p.gateGun.CurrentOwner=p.gateOwner;((PlayerController)p.gateOwner).CurrentGun=p.gateGun;p.traceShotPath=p.traceNativeView=true;Time.frameCount=7;
a=new Projectile{Owner=p.gateOwner};r=new Row();r.frame.projectile=a;return p;}
static void Register(P3C p,Projectile a,Row r){GatePoolSpawn(a);ulong old;GateCaptureBefore(p.syncModInst,a,out old);p.syncModInst.localPlayerShots[a]=r;GateCaptureAfter(p.syncModInst,a,old,true);}
public static void Run(){Projectile a;Row row;var p=New(out a,out row);var live=new Renderer{id=77,sharedMaterial=new Material{shader=new Shader{dead=true}}};
a.renderers=new[]{null,new Renderer{dead=true},live,new Renderer{id=78},new Renderer{id=79,sharedMaterial=new Material()}};
Register(p,a,row);Check(p.rows.Count==0&&p.frozenCaptures.Count==1,"unconfirmed leaked");
Time.frameCount=12;live.enabled=false;live.id=88;row.frame.flags=99;a.renderers=new Renderer[0];p.floor=2;p.roomName="later";
GunGateBirth(a);GunGateBirth(a);var v=p.rows.FindAll(x=>x.StartsWith("shot_view:"));var cap=p.rows.FindAll(x=>x.StartsWith("shot_capture:"));
Check(v.Count==3&&cap.Count==1&&cap[0].StartsWith("shot_capture:r:7:1:")&&cap[0].Contains("\"flags\":17"),"capture metadata/frame");
Check(v.TrueForAll(x=>x.StartsWith("shot_view:r:7:1:")&&x.Contains("\"shader\":null")&&x.Contains("\"nativeFrame\":7"))&&v[0].Contains("\"renderer\":77")&&v[0].Contains("\"drawing\":true"),"frozen tree/fake null");
p=New(out a,out row);a.PossibleSourceGun=p.gateGun;a.renderers=new[]{new Renderer{dead=true},null};Register(p,a,row);GunGateBirth(a);
Check(p.rows.FindAll(x=>x.StartsWith("shot_capture:")).Count==1&&p.rows.FindAll(x=>x.StartsWith("shot_view:")&&x.Contains("\"renderer\":null")).Count==1,"immediate empty tree");
foreach(bool end in new[]{false,true}){p=New(out a,out row);Register(p,a,row);int prior=p.gateBorrow[a];Check(p.pendingSource.ContainsKey(prior),"pending precondition");if(end)GatePoolEnd(a);GatePoolSpawn(a);Check(!p.pendingSource.ContainsKey(prior)&&p.pendingSource.Count==0,"old wire list retained");GunGateBirth(a);Check(!p.rows.Exists(x=>x.StartsWith("shot_capture")||x.StartsWith("shot_view"))&&p.frozenCaptures.Count==0,"reborrow");}
p=New(out a,out row);Register(p,a,row);p.derivedEpoch++;GunGateBirth(a);Check(!p.rows.Exists(x=>x.StartsWith("shot_capture")),"stale case");
p=New(out a,out row);Register(p,a,row);a.Owner=new object();GunGateBirth(a);Check(!p.rows.Exists(x=>x.StartsWith("shot_view")),"foreign");
p=New(out a,out row);var parent=new BasicBeamController{id=11,Owner=p.gateOwner,Gun=p.gateGun,projectile=a};var child=new BasicBeamController{id=12,Owner=p.gateOwner,Gun=p.gateGun,projectile=new Projectile{Owner=p.gateOwner}};
Check(p.ViewBorrowField(parent)=="","unknown beam");P3BeamStarted(parent);Check(p.ViewBorrowField(parent)!="","known beam");
P3Reflected(parent,parent,true);P3Reflected(parent,child,false);P3Reflected(parent,child,true);P3Reflected(parent,child,true);Check(p.ViewBorrowField(child)!="","child gen");
CheckBind(p,parent,true,false,true,"main");CheckBind(p,child,true,false,true,"child");CheckBind(p,child,false,false,true,"extra");
P3BeamEnd(child);P3BeamEnd(child);CheckBind(p,child,true,false,false,null);
Check(p.rows.Count==5&&p.rows[0].Contains("\"case\":\"case\",\"slot\":1,\"frame\":7")&&p.rows[0].Contains("\"childInstance\":12")&&p.rows[4].Contains("\"reason\":\"destroying\"")&&p.ViewBorrowField(child)=="","beam birth/end");
GatePoolSpawn(a);Check(p.ViewBorrowField(parent)=="","beam reborrow");CheckBind(p,parent,true,false,false,null);
P3BeamStarted(parent);P3Reflected(parent,child,true);GatePoolSpawn(child.projectile);CheckBind(p,child,true,false,false,null);
var dry=new VFXComplex{effects=new[]{new VFXObject(),new VFXObject{effect=new GO()}}};
var wet=new VFXComplex{effects=new[]{new VFXObject{effect=new GO{has=true}}}};var pool=new VFXPool{effects=new[]{dry,wet}};
foreach(VFXPoolType t in Enum.GetValues(typeof(VFXPoolType))){pool.type=t;bool want=t==VFXPoolType.RandomGroups||t==VFXPoolType.SequentialGroups;if(!MuzzleFields(pool).Contains("\"muzzleSpawnable\":"+Yes(want)))throw new Exception(t.ToString());}
pool.type=VFXPoolType.Single;
string flag="{\"muzzleSpawnable\":null,\"muzzleSpawnableReason\":\"driver\"}";
Check(MuzzleFields(pool,flag)==",\"muzzlePoolType\":\"Single\",\"muzzleEffectCount\":0","preserve Driver null and add both");
Check(MuzzleFields(null,"{\"muzzlePoolType\":\"All\",\"muzzleEffectCount\":3}")==",\"muzzleSpawnable\":null","preserve type/count");
Check(MuzzleFields(null,"{\"muzzleSpawnable\":false,\"muzzlePoolType\":null,\"muzzleEffectCount\":null}")=="","never replace present");
Check(MuzzleFields(null,"{\"nested\":{\"muzzleEffectCount\":99},\"other\":\"muzzlePoolType\"}").Contains("\"muzzleEffectCount\":null"),"top level only");
pool.type=(VFXPoolType)99;Check(MuzzleFields(pool)==",\"muzzleSpawnable\":null,\"muzzlePoolType\":null,\"muzzleEffectCount\":null","undefined type 99 must be null");}}
'@
Add-Type -TypeDefinition $c -CompilerOptions '/langversion:5' -IgnoreWarnings -WarningAction SilentlyContinue
[P3C]::Run()
if(!(Part '    public static void SyncDriverEvent(' '    static int ParseJsonInt(').Contains('p.CurrentMuzzleFields(__1)') -or !$s.Contains('Yes(gateGun.IsReloading) + CurrentMuzzleFields()')){throw 'muzzle emit paths'}
'PASS C#5: first-frame freeze and fake-null; pending list cleared on reborrow; real P3BeamMesh root=main, reflected child=child, extra=extra, ended/stale suppressed; terminal preserved; undefined VFXPoolType(99)=null'
