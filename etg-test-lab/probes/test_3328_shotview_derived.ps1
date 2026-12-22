$ErrorActionPreference='Stop'
$s=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RuntimeDiffProbe.cs'))
function Part($a,$b){$i=$s.IndexOf($a);$j=$s.IndexOf($b,$i);if($i -lt 0 -or $j -le $i){throw $a};$s.Substring($i,$j-$i)}
foreach($m in @('bool traceView = traceNativeView && gateArmed && publish;','fields += ViewBorrowField(source);','const int Capacity = 8192, Batch = 256','code.InsertRange(mark + 1','code.InsertRange(code.IndexOf(ret)','new CodeInstruction(code[mark-2].opcode, code[mark-2].operand)')){if(!$s.Contains($m)){throw $m}}
$src=@'
using System; using System.IO; using System.Collections; using System.Collections.Generic;
class Component {public int id; public int GetInstanceID(){return id;}}
class Projectile:Component {public object Owner;public Gun PossibleSourceGun=null;public bool SpawnedFromOtherPlayerProjectile;}
class BeamController:Component{public Projectile projectile=null;} class Beam:BeamController{}
class Gun {public object CurrentOwner;public int PickupObjectId=19;}
public class P3 {static P3 active;int gateSlot=2,nextBorrow,derivedEpoch=1;bool gateLocal=true,gateArmed=true,traceShotPath,traceNativeView;
string gateCase="fixture";object gateOwner=new object();Gun gateGun=new Gun(); HashSet<int> nativeBorrow=new HashSet<int>(),derivedBirths=new HashSet<int>();
Dictionary<Projectile,int> gateBorrow=new Dictionary<Projectile,int>();List<string> rows=new List<string>();
static string Quote(string s){return "\""+s+"\"";}static string Num(long x){return x.ToString();}void Add(string t,string x){if(t=="mesh_source_wire"){meshRows.Add(x);return;}if(t!="shot_derived")throw new Exception(t);rows.Add(x);}
Dictionary<BeamController,int> beamGenerations=new Dictionary<BeamController,int>();bool BeamScope(BeamController b){return b.projectile!=null;}
class File{public static bool Exists(string s){return Path.GetFileName(s)=="shot-trace.test";}}
class Environment{public static string GetEnvironmentVariable(string k){return k=="ETG_LAB_SCENARIO"?"gun_sweep":"out";}}void Config(){
'@
$src+=(Part '        string traceScenario = Environment.GetEnvironmentVariable(' '        p4Trace = traceShotPath')+'}'+(Part '    int ObserveNativeBorrow(' '    // Product capture')+(Part '    sealed class DerivedEdge' '    // The method is void:')+(Part '    string ViewBorrowField(' '    void TraceNativeView(')
$src+=(Part '    sealed class MeshBirth' '    sealed class DerivedEdge')+(Part '    bool GateOwnerMatches(' '    int ObserveNativeBorrow(')
foreach($call in @('p.ClearMeshBirths();','active.ClearMeshBirths();','if (gateArmed && gateLocal) ObserveMeshSources(mod);','Patch(AccessTools.Method(registry, "Register"), null, "MeshRegistered");')){if(!$s.Contains($call)){throw $call}}
if(!(Part '    public static void BeginGunGate(' '    public static void SetItemObserverSlot').Contains('p.ClearMeshBirths();') -or !(Part '    public static void EndGunGate()' '    static bool Visible').Contains('active.ClearMeshBirths();')){throw 'mesh lifecycle'}
$src+=@'
class TrailController{}
class MeshFilter:Component {public Projectile parent;public TrailController trail;public T GetComponent<T>() where T:class{return trail as T;} public T GetComponentInParent<T>() where T:class{return parent as T;}}
class TrailWitness{public string Case;public int Slot,Gen;public Projectile Source;public Dictionary<Projectile,int> OtherBirths=null;}
Dictionary<TrailController,TrailWitness> gateTrails=new Dictionary<TrailController,TrailWitness>();List<string> meshRows=new List<string>();
class Header{public uint id;}class Frame{public Header shot=new Header();public int part;public bool primaryBeam;}
class Row{public Projectile projectile;public Frame frame=new Frame();}class Mod{public System.Collections.IDictionary localPlayerMeshes=new System.Collections.Hashtable();}
static object GateField(object o,string n){return o.GetType().GetField(n).GetValue(o);}void SyncFault(Exception e){throw e;}
static MeshFilter Register(Mod m,Projectile s,uint w,int part,int id,bool primary=false,MeshFilter filter=null){
 var f=filter??new MeshFilter{id=id,parent=s};var r=new Row{projectile=s};r.frame.shot.id=w;r.frame.part=part;r.frame.primaryBeam=primary;
 m.localPlayerMeshes[f]=r;MeshRegistered(m.localPlayerMeshes,f,r,true);return f;}
public static string[] MeshTest(){var p=active=new P3();var m=new Mod();p.gateGun.CurrentOwner=p.gateOwner;
 var src=new Projectile{id=-51,Owner=p.gateOwner};p.gateBorrow[src]=12;p.nativeBorrow.Add(12);
 Register(m,src,201,3,-301);Register(m,src,502,0,-302);Register(m,src,503,0,-303,true);
 Register(m,src,0,3,901);Register(m,src,506,-1,902);Register(m,src,507,3,0);
 p.ObserveMeshSources(m);p.ObserveMeshSources(m);C(p.meshRows.Count==2,"part 3, nonprimary 0 exactly once");
 var f=new Projectile{id=77,Owner=new object()};p.gateBorrow[f]=13;p.nativeBorrow.Add(13);Register(m,f,510,3,71);
 var z=new Projectile{id=88,Owner=p.gateOwner};p.gateBorrow[z]=0;p.nativeBorrow.Add(0);Register(m,z,511,3,72);
 var u=new Projectile{id=89,Owner=p.gateOwner};p.gateBorrow[u]=15;Register(m,u,512,3,73);
 var dead=new Projectile{id=0,Owner=p.gateOwner};p.gateBorrow[dead]=16;p.nativeBorrow.Add(16);Register(m,dead,513,3,74);
 Register(m,src,514,3,75);Register(m,src,514,0,76); // conflicting admissions, same wire
 var rf=Register(m,src,515,3,77);((Row)m.localPlayerMeshes[rf]).projectile=f;
 var rg=Register(m,src,516,3,78);((Row)m.localPlayerMeshes[rg]).frame.part=0;
 var tf=new MeshFilter{id=79,parent=src,trail=new TrailController()};var old=new TrailWitness{Case="fixture",Slot=2,Gen=2,Source=src};
 p.gateTrails[tf.trail]=old;Register(m,src,517,3,79,false,tf); // retained old borrow
 var xf=new MeshFilter{id=80,parent=f};Register(m,src,518,3,80,false,xf); // same-owner data cannot infer missing provenance
 p.ObserveMeshSources(m);C(p.meshRows.Count==2,"unknown, zero, foreign, poisoned, changed, unrooted, retained");
 var ghost=new Projectile{id=993,Owner=p.gateOwner};p.gateBorrow[ghost]=12;Register(m,src,525,3,90);p.gateBorrow.Remove(ghost);
 Register(m,src,526,3,91);var stale=new Row{projectile=f};stale.frame.shot.id=526;m.localPlayerMeshes[new MeshFilter{id=92}]=stale;
 p.ObserveMeshSources(m);C(p.meshRows.Count==2,"conflicting live generation or registry wire");
 Register(m,src,530,3,81);p.gateBorrow[src]=30;p.nativeBorrow.Add(30);p.ObserveMeshSources(m);C(p.meshRows.Count==2,"reborrow");
 Register(m,src,531,3,82);src.Owner=null;p.ObserveMeshSources(m);C(p.meshRows.Count==2,"owner lost before observation");
 p.ClearMeshBirths();src.Owner=p.gateOwner;p.gateCase="next";p.ObserveMeshSources(m);C(p.meshRows.Count==2,"old case not reattributed");
 m.localPlayerMeshes.Clear();Register(m,src,201,3,-301);p.ObserveMeshSources(m);p.ObserveMeshSources(m);C(p.meshRows.Count==3,"new admission per case");
 return p.meshRows.ToArray();}
'@
$src+=@'
static void C(bool b,string m){if(!b)throw new Exception(m);}
public static string Run(){var p=active=new P3();p.gateGun.CurrentOwner=p.gateOwner;p.Config();C(p.traceNativeView,"headless");
var a=new Projectile{id=7,Owner=p.gateOwner};var b=new Projectile{id=8,SpawnedFromOtherPlayerProjectile=true};
C(p.ViewBorrowField(a)==""&&p.ViewBorrowField(new Beam())=="","unknown view");C(BeginDerived(a,b)==null,"unknown parent");
int ag=p.ObserveNativeBorrow(a);C(BeginDerived(a,b)==null,"unrooted");p.nativeBorrow.Add(ag);var e=BeginDerived(a,b);C(e!=null&&e.ChildGen>0,"birth");
FinishDerived(e);b.Owner=new object();FinishDerived(e);C(p.rows.Count==0&&p.ViewBorrowField(b)=="","foreign owner");
b.Owner=p.gateOwner;C(p.ViewBorrowField(b)==",\"borrowGen\":"+e.ChildGen,"known view");FinishDerived(e);FinishDerived(e);C(p.rows.Count==1,"duplicate");
var c=new Projectile{id=9,Owner=p.gateOwner,SpawnedFromOtherPlayerProjectile=true};var f=BeginDerived(b,c);C(f!=null,"nested");
p.gateBorrow[c]=++p.nextBorrow;FinishDerived(f);C(p.rows.Count==1,"reborrow");f=BeginDerived(b,c);p.derivedEpoch++;FinishDerived(f);C(p.rows.Count==1,"case");
p.gateBorrow[b]=0;C(p.ViewBorrowField(b)=="","zero view");return p.rows[0];}}
'@
Add-Type -TypeDefinition $src
$r=[P3]::Run() | ConvertFrom-Json
if($r.caseId -ne 'fixture' -or $r.actorSlot -ne 2 -or $r.gun -ne 19 -or $r.parentInstance -ne 7 -or $r.parentBorrowGen -ne 1 -or $r.childInstance -ne 8 -or $r.childBorrowGen -ne 2){throw 'edge payload'}
'PASS real trace-only gate, positive/unknown/zero/beam views, rooted edge, owner/duplicate/reborrow/case controls'

$mr=@([P3]::MeshTest() | ForEach-Object { $_ | ConvertFrom-Json })
if($mr.Count -ne 3){throw 'mesh count'}
$expected=@(@('fixture',12,201,3,-301),@('fixture',12,502,0,-302),@('next',30,201,3,-301))
foreach($i in 0..2){$x=$mr[$i];$v=$expected[$i]
 if((($x.PSObject.Properties.Name | Sort-Object) -join ',') -cne 'actorSlot,borrowGen,caseId,filter,meshWire,part,sourceShot' -or
 $x.caseId -cne $v[0] -or $x.actorSlot -ne 2 -or $x.sourceShot -ne -51 -or $x.borrowGen -ne $v[1] -or
 $x.meshWire -ne $v[2] -or $x.part -ne $v[3] -or $x.filter -ne $v[4]){throw "mesh payload $i"}}
'PASS mesh_source_wire: 3 exact 7-field rows across 2 cases; part 3 + nonprimary part 0 once; fail-closed guards'

