$ErrorActionPreference='Stop'
$s=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RuntimeDiffProbe.cs'))
function Part($a,$b){$i=$s.IndexOf($a);$j=$s.IndexOf($b,$i);if($i -lt 0 -or $j -le $i){throw $a};$s.Substring($i,$j-$i)}
foreach($m in @('bool traceView = traceNativeView && gateArmed && publish;','fields += ViewBorrowField(source);','const int Capacity = 8192, Batch = 256','code.InsertRange(mark + 1','code.InsertRange(code.IndexOf(ret)','new CodeInstruction(code[mark-2].opcode, code[mark-2].operand)')){if(!$s.Contains($m)){throw $m}}
$src=@'
using System; using System.IO; using System.Collections; using System.Collections.Generic;
class Component {public int id; public int GetInstanceID(){return id;}}
class ChainLightningModifier {public Projectile projectile;public tk2dTiledSprite m_extantLink;} class tk2dTiledSprite {public object filter;public T GetComponent<T>() where T:class{return filter as T;}}
class Projectile:Component {public ChainLightningModifier[] chains=new ChainLightningModifier[0];public T[] GetComponents<T>(){return (T[])(object)chains;}public object Owner;public Gun PossibleSourceGun=null;public bool SpawnedFromOtherPlayerProjectile;}
class BeamController:Component{public Projectile projectile=null;} class Beam:BeamController{}
class Gun {public object CurrentOwner;public int PickupObjectId=19;}
public class P3 {static P3 active;int gateSlot=2,nextBorrow,derivedEpoch=1;bool gateLocal=true,gateArmed=true,traceShotPath,traceNativeView;
string gateCase="fixture";object gateOwner=new object();Gun gateGun=new Gun(); HashSet<int> nativeBorrow=new HashSet<int>(),derivedBirths=new HashSet<int>();
Dictionary<Projectile,int> gateBorrow=new Dictionary<Projectile,int>();List<string> rows=new List<string>();
static string Quote(string s){return "\""+s+"\"";}static string Num(long x){return x.ToString();}void Add(string t,string x){if(t=="chain_mesh_birth" || t=="chain_mesh_conflict" || t=="chain_source_operation"){chainRows.Add(t+" "+x);return;}if(t=="mesh_source_wire"){meshRows.Add(x);return;}if(t!="shot_derived")throw new Exception(t);rows.Add(x);}
Dictionary<BeamController,int> beamGenerations=new Dictionary<BeamController,int>();bool BeamScope(BeamController b){return b.projectile!=null;}
class File{public static bool Exists(string s){return Path.GetFileName(s)=="shot-trace.test";}}
class Environment{public static string GetEnvironmentVariable(string k){return k=="ETG_LAB_SCENARIO"?"gun_sweep":"out";}}void Config(){
'@
$src+=(Part '        string traceScenario = Environment.GetEnvironmentVariable(' '        p4Trace = traceShotPath')+'}'+(Part '    int ObserveNativeBorrow(' '    // Product capture')+(Part '    sealed class DerivedEdge' '    // The method is void:')+(Part '    string ViewBorrowField(' '    void TraceNativeView(')
$src+=(Part '    static object ChainOrigin(' '    sealed class DerivedEdge')+(Part '    bool GateOwnerMatches(' '    int ObserveNativeBorrow(')
foreach($call in @('p.ClearMeshBirths();','active.ClearMeshBirths();','if (gateArmed && gateLocal) ObserveMeshSources(mod);','Patch(AccessTools.Method(registry, "Register"), null, "MeshRegistered");')){if(!$s.Contains($call)){throw $call}}
if(!(Part '    public static void BeginGunGate(' '    public static void SetItemObserverSlot').Contains('p.ClearMeshBirths();') -or !(Part '    public static void EndGunGate()' '    static bool Visible').Contains('active.ClearMeshBirths();')){throw 'mesh lifecycle'}
$src+=(Part '    string ChainReceiverFields(' '    void AddCensusView(')+(Part '    readonly List<int> trailIndices' '    // Read the mesh attached')+(Part '    static bool Visible(Renderer r)' '    // All census members are fields.')
$parentVisual=Part '                    AddCensusView("shot_visual"' '                WatchRenderer(r);'
if(!$s.Contains('part == 33 ? ChainReceiverFields(r, vertices)') -or
   !$parentVisual.Contains('",\"renderer\":" + Num(r.GetInstanceID())')){throw 'chain census wiring'}
$src+=@'
class GO {public bool activeInHierarchy=true;}
class Renderer {public bool enabled=true; public GO gameObject=new GO(); public MeshFilter filter; public T GetComponent<T>() where T:class{return filter as T;}}
enum MeshTopology {Triangles}
class Mesh {public bool isReadable=true; public int subMeshCount=1,vertexCount=4;public int[] data={0,1,2,0,2,3};
 public MeshTopology GetTopology(int n){return MeshTopology.Triangles;}public void GetTriangles(List<int> a,int n){a.AddRange(data);}}
static string Yes(bool b){return b?"true":"false";}
class TrailController{}
class MeshFilter:Component {public Mesh sharedMesh;public Projectile parent;public TrailController trail;public T GetComponent<T>() where T:class{return trail as T;} public T GetComponentInParent<T>() where T:class{return parent as T;}}
class TrailWitness{public string Case;public int Slot,Gen;public Projectile Source;public Dictionary<Projectile,int> OtherBirths=null;}
Dictionary<TrailController,TrailWitness> gateTrails=new Dictionary<TrailController,TrailWitness>();List<string> meshRows=new List<string>(),chainRows=new List<string>();
class Header{public uint id;}class Frame{public Header shot=new Header();public int part;public bool primaryBeam;}
class Row{public tk2dTiledSprite sprite; public Projectile projectile;public Frame frame=new Frame();}class Mod{public System.Collections.IDictionary localPlayerMeshes=new System.Collections.Hashtable();}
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
public static void ChainTest(){
 var p=active=new P3(); var m=new Mod(); p.gateGun.CurrentOwner=p.gateOwner;p.chainOrigin=ChainOrigin;
 var geo=new Mesh();var rr=new Renderer{filter=new MeshFilter{sharedMesh=geo}};
 C(p.ChainReceiverFields(rr,4)==",\"drawing\":true,\"effectiveIndices\":6","real submitted geometry");
 C(p.ChainReceiverFields(rr,0)==",\"drawing\":false,\"effectiveIndices\":6","empty wire frame");
 rr.enabled=false;C(p.ChainReceiverFields(rr,4).Contains("\"drawing\":false"),"hidden");rr.enabled=true;
 geo.data=new int[6];C(p.ChainReceiverFields(rr,4)==",\"drawing\":false,\"effectiveIndices\":0","padding");
 geo.isReadable=false;C(p.ChainReceiverFields(rr,4)==",\"drawing\":false,\"effectiveIndices\":-1","unknown");
 var src=new Projectile{id=-51,Owner=p.gateOwner};p.gateBorrow[src]=12;p.nativeBorrow.Add(12);
 var f=new MeshFilter{id=71}; var spr=new tk2dTiledSprite{filter=f};var cm=new ChainLightningModifier{projectile=src,m_extantLink=spr};
 src.chains=new[]{cm};var row=new Row{projectile=src,sprite=spr};row.frame.shot.id=301;row.frame.part=33;
 m.localPlayerMeshes[f]=row;MeshRegistered(m.localPlayerMeshes,f,row,true);
 C(p.chainRows.Count==1 && p.chainRows[0].Contains("\"leaseEpoch\":1") && p.chainRows[0].Contains("\"filter\":71"),"admission callback");
 p.ObserveMeshSources(m);C(p.meshRows.Count==1,"external link has real source");
 MeshRegistered(m.localPlayerMeshes,f,row,true);C(p.chainRows.Count==2 && p.chainRows[1].StartsWith("chain_mesh_conflict"),"reuse poison");
 p.ClearMeshBirths();cm.m_extantLink=new tk2dTiledSprite();MeshRegistered(m.localPlayerMeshes,f,row,true);
 p.ObserveMeshSources(m);C(p.chainRows.Count==2 && p.meshRows.Count==1,"wrong extant link cannot bind");
 ChainShotConfirmed(p.gateGun,src,true,true);ChainPulseSample(p.gateGun,7,128,true);ChainPulseSample(p.gateGun,7,128,true);
 C(p.chainRows.Count==3 && p.chainRows[2].Contains("\"operationId\":7"),"one accepted direct source op");
 }
'@
$src+=@'
static void C(bool b,string m){if(!b)throw new Exception(m);}
public static string Run(){var p=active=new P3();p.gateGun.CurrentOwner=p.gateOwner;p.Config();C(p.traceNativeView,"headless");
var a=new Projectile{id=7,Owner=p.gateOwner};var b=new Projectile{id=8,SpawnedFromOtherPlayerProjectile=true};
C(p.ViewBorrowField(a)==""&&p.ViewBorrowField(new Beam())=="","unknown view");C(BeginDerived(a,b)==null,"unknown parent");
int ag=p.ObserveNativeBorrow(a);C(BeginDerived(a,b)==null,"unrooted");p.nativeBorrow.Add(ag);var e=BeginDerived(a,b);C(e!=null&&e.ChildGen>0,"birth");
FinishDerived(e);b.Owner=new object();FinishDerived(e);C(!e.Accepted && p.rows.Count==0&&p.ViewBorrowField(b)=="","foreign owner");
b.Owner=p.gateOwner;C(p.ViewBorrowField(b)==",\"borrowGen\":"+e.ChildGen,"known view");FinishDerived(e);C(e.Accepted,"finished owned");FinishDerived(e);C(p.rows.Count==1,"duplicate");
var c=new Projectile{id=9,Owner=p.gateOwner,SpawnedFromOtherPlayerProjectile=true};var f=BeginDerived(b,c);C(f!=null,"nested");
p.gateBorrow[c]=++p.nextBorrow;FinishDerived(f);C(p.rows.Count==1,"reborrow");f=BeginDerived(b,c);p.derivedEpoch++;FinishDerived(f);C(p.rows.Count==1,"case");
p.gateBorrow[b]=0;C(p.ViewBorrowField(b)=="","zero view");return p.rows[0];}}
'@
Add-Type -TypeDefinition $src -CompilerOptions "/langversion:5"
[P3]::ChainTest()
'PASS C#5 real chain registry/pulse: external filter, collision, wrong link, one accepted source operation'
'PASS part33 production geometry: submitted triangles, zero vertices, hidden, padding, unreadable'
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

# Use the exact production decision methods. No replacement LifeEmit or artificial success row.
$impl='using System; public class L3400 {'+(Part '    sealed class LifeBudget' '    LifeBudget lifeBudget')+(Part '    static bool LifeScale(' '    Life LifeFind(')+(Part '    static bool LifeNext(' '    static void LifeSpawned(')
$impl+=@"
 public static void Run(){
 var b=new LifeBudget();for(int i=0;i<2052;i++)if(b.TakeLine()!=(i<2047))throw new Exception("line budget");
 if(b.Lines+1!=2048 || b.OverflowLines!=5)throw new Exception("window cap/overflow");
 for(int i=0;i<259;i++)if(b.TakeObject()!=(i<256))throw new Exception("object budget");
 if(b.Objects!=256||b.OverflowObjects!=3)throw new Exception("object overflow");
 if(!LifeScale(-1,2,3)||LifeScale(1,0,1)||LifeScale(float.NaN,1,1)||LifeScale(1,1,float.PositiveInfinity))throw new Exception("geometry");
 if(!LifeNext(7,8,8)||LifeNext(7,8,9)||LifeNext(7,7,7)||LifeNext(0,1,1))throw new Exception("frozen invocation");
 }}
"@
Add-Type -TypeDefinition $impl -CompilerOptions '/langversion:5'
[L3400]::Run()
'PASS #3400 cumulative budget: 2052 attempts -> 2047 data + 1 reserved summary, 5 overflow; 259 objects -> 256 + 3; signed/zero/nonfinite scale; exact vs nested generation'
# Execute the actual sampler, ownership check and emitter against a small Unity-shaped hierarchy.
# The same GameObject supplies a valid MeshFilter to every renderer kind, including the counterexample.
$sample=@'
using System; using System.Collections.Generic; using System.Diagnostics; using System.Globalization;
public class Renderer3400 {
 struct Vector3 {
  public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;}
  public static Vector3 operator -(Vector3 a,Vector3 b){return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);}
  public static Vector3 Cross(Vector3 a,Vector3 b){return new Vector3(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);}
  public float sqrMagnitude{get{return x*x+y*y+z*z;}}
 }
 class Transform{public Vector3 lossyScale=new Vector3(1,1,1),position=new Vector3();}
 enum MeshTopology{Triangles}
 class Mesh{public bool isReadable=true; public int subMeshCount=1; public Vector3[] vertices={new Vector3(),new Vector3(1,0,0),new Vector3(0,1,0)};
  public int vertexCount{get{return vertices.Length;}} public MeshTopology GetTopology(int k){return MeshTopology.Triangles;}public int[] GetTriangles(int k){return new[]{0,1,2};}}
 class MeshFilter{public Mesh sharedMesh;}
 class GameObject{public MeshFilter filter=new MeshFilter();public bool activeInHierarchy=true;public int layer=22;}
 class tk2dBaseSprite{public int spriteId=0;}
 class Renderer{public Projectile parent;public GameObject gameObject;public Transform transform=new Transform();public bool enabled=true,isVisible=true;
  public T GetComponentInParent<T>() where T:class{return parent as T;}public T GetComponent<T>() where T:class{return gameObject.filter as T;}public int GetInstanceID(){return 23;}}
 class MeshRenderer:Renderer{} class SkinnedMeshRenderer:Renderer{public Mesh sharedMesh;}
 class OtherRenderer:Renderer{}
 class Projectile{public GameObject gameObject=new GameObject();public Transform transform=new Transform();public tk2dBaseSprite sprite=null;
  public Renderer[] renderers;public T[] GetComponentsInChildren<T>(bool inactive){return (T[])(object)renderers;}public T GetComponentInChildren<T>(bool inactive) where T:class{return null;}}
 static class Time{public static int frameCount=4;}
 class Edge{public Projectile Child;public int Epoch=1,ChildGen=1;}
 class Life{public Edge Edge;public string Key="\"test\":true";public int Born=1,Last=-1;public bool Finished=true,Ended=false,Fault,Collision=false,Entered=false,Drawn,Camera;}
 class Row{public long stamp;public int frame,floor;public string room,type,payload;}
 bool gateArmed=true,gateLocal=true,running=true;int derivedEpoch=1,lifeQueued,floor=1;string roomName="fixture";object gate=new object();
 Dictionary<Projectile,Life> life=new Dictionary<Projectile,Life>();Dictionary<Projectile,int> gateBorrow=new Dictionary<Projectile,int>();Queue<Row> rows=new Queue<Row>();
 static string Quote(string v){return "\""+v+"\"";} static string Num(int n){return n.ToString(CultureInfo.InvariantCulture);}static string Yes(bool v){return v?"true":"false";}
'@
$sample+=(Part '    sealed class LifeBudget' '    static void LifeReturn(')+(Part '    static string LifePosition(' '    void LateUpdate(')+(Part '    static bool Visible(Renderer r)' '    // All census members are fields.')
$sample+=@'
 public static string[] Cases(){
  var p=new Renderer3400();var source=new Projectile();var shape=new Mesh();source.gameObject.filter.sharedMesh=shape;
  var skinned=new SkinnedMeshRenderer{parent=source,gameObject=source.gameObject,sharedMesh=null};
  var ordinary=new MeshRenderer{parent=source,gameObject=source.gameObject};
  var other=new OtherRenderer{parent=source,gameObject=source.gameObject};
  var life=new Life{Edge=new Edge{Child=source}};p.life[source]=life;p.gateBorrow[source]=1;
  source.renderers=new Renderer[]{skinned};p.LifeSample(life,"skinned_null");
  source.renderers=new Renderer[]{other};p.LifeSample(life,"unsupported");
  source.renderers=new Renderer[]{ordinary};p.LifeSample(life,null);
  p.LifeSample(life,null); // sticky first geometry cannot be emitted twice
  var fresh=new Life{Edge=new Edge{Child=source}};p.life[source]=fresh;
  source.gameObject.filter.sharedMesh=null;skinned.sharedMesh=shape;source.renderers=new Renderer[]{skinned};
  p.LifeSample(fresh,null);
  var output=new List<string>();foreach(var row in p.rows)output.Add(row.payload);return output.ToArray();
 }}
'@
Add-Type -TypeDefinition $sample -CompilerOptions '/langversion:5'
$rr=@([Renderer3400]::Cases() | ForEach-Object { $_ | ConvertFrom-Json })
if($rr.Count -ne 4){throw "sampler row count $($rr.Count)"}
foreach($i in 0..3){
 $x=$rr[$i];$r=$x.renderers[0];$expectedPositive=$i -ge 2
 $kind=@('SkinnedMeshRenderer','OtherRenderer','MeshRenderer','SkinnedMeshRenderer')[$i]
 $stage=@('skinned_null','unsupported','first_geometry','first_geometry')[$i]
 if($x.stage -cne $stage -or $x.firstGeometry -ne $expectedPositive -or $x.drawableObserved -ne $expectedPositive -or
    $x.firstCamera -ne $expectedPositive -or $x.renderers.Count -ne 1 -or !($r.rendererType.EndsWith('+'+$kind))){throw "renderer case $i"}
 if($expectedPositive){if($r.readableMesh -ne $true -or $r.nondegenerateTriangle -ne $true -or $r.triangleIndices -ne 3){throw "positive geometry $i"}}
 elseif($null -ne $r.readableMesh -or $null -ne $r.nondegenerateTriangle -or $null -ne $r.triangleIndices){throw "foreign geometry $i"}
}
'PASS #3400 production LifeSample/LifeEmit: skinned null + valid sibling filter and unknown renderer give no firstGeometry; MeshRenderer filter and skinned own mesh each emit first_geometry once'
function Has([string]$v,[string]$n){if(!$v.Contains($n)){throw $n}}
$find=Part '    Life LifeFind(' '    void LifeEmit('
Has $find 's==null || !life.TryGetValue';Has $find '!w.Finished'
$cap=Part '    static void LifeCapture(' '    static void LifeAdmission('
Has $cap '__0==null';Has $cap 'capture_guard_detail_available';if($cap.Contains('.sprite') -or $cap.Contains('GetComponent')){throw 'reads native components in capture prefix'}
$emit=Part '    void LifeEmit(' '    static void LifeReturn('
Has $emit '!lifeBudget.TakeLine()';Has $emit 'rows.Enqueue(';Has (Part '    static void LifeReturn(' '    static string LifePosition(') '!e.Accepted'
$flush=Part '    void FlushBatch(' '    static string EventPath('
if($flush.Contains('lifeBudget')){throw 'flush modified per-window budget'}
$geo=Part '    void LifeSample(' '    void LateUpdate('
foreach($n in 'r.transform.lossyScale','LifeScale(scale.x,scale.y,scale.z)','m.isReadable','rendererType','Vector3.Cross','rendererScanTruncated'){Has $geo $n}
$collision=Part '    static void LifeCollision(' '    static void LifeDestroyBefore('
Has $collision '"collision_arg_call"';if($collision.Contains('.Ended')){throw 'collision treated as terminal'}
$close=Part '    static void LifeClose()' '    void InstallLife('
foreach($n in 'overflow_lines','overflow_objects','b.Lines+1','window_summary'){Has $close $n}
'PASS #3400 static hook wiring: Unity null guard, no capture sprite access; finished owner gate, real queue/budget/flush, geometry observation, nonterminal collision and window summary'
