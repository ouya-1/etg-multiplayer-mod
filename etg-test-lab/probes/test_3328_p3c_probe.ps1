$ErrorActionPreference='Stop'
$s=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RuntimeDiffProbe.cs'))
function Part($a,$b){$i=$s.IndexOf($a);$j=$s.IndexOf($b,$i);if($i -lt 0 -or $j -le $i){throw $a};$s.Substring($i,$j-$i)}
$c=@'
using System;using System.Linq;using System.Collections;using System.Collections.Generic;using System.Reflection;using System.Globalization;
public class P3C {
public class Obj {public bool dead;public int id=55; public int GetInstanceID(){if(dead)throw new Exception("touched destroyed");return id;}
 public static bool operator ==(Obj a,Obj b){bool x=Object.ReferenceEquals(a,null)||a.dead,y=Object.ReferenceEquals(b,null)||b.dead;return x||y?x==y:Object.ReferenceEquals(a,b);}
 public static bool operator !=(Obj a,Obj b){return !(a==b);}public override bool Equals(object x){return ReferenceEquals(this,x);}public override int GetHashCode(){return base.GetHashCode();}}
public class Shader:Obj{public string name{get{if(dead)throw new Exception("dead shader");return "native";}}}
public class Material:Obj{public Shader shader;}public class PathologicalGames {public class PrefabPool {public List<Xform> spawned=new List<Xform>(),despawned=new List<Xform>();}}
public class Xform{public int position=3; public Xform parent; public GO gameObject;public Component component;public T GetComponent<T>() where T:class{return component as T;} public bool IsChildOf(Xform other){return ReferenceEquals(parent,other);}}
public class Component:Obj{public GO gameObject=new GO();public Xform transform=new Xform();public Component(){transform.gameObject=gameObject;transform.component=this;}public Renderer[] renderers=new Renderer[0];public T[] GetComponentsInChildren<T>(bool b){return typeof(T)==typeof(Renderer)?(T[])(object)renderers:new T[0];}}
public class Renderer:Component{public Material sharedMaterial;public bool isVisible=true,enabled=true;} public class GameObject:GO{} public class GO:Obj { public bool has,activeInHierarchy=true,activeSelf=true;public int layer=7; public T[] GetComponentsInChildren<T>(bool inactive){if(!inactive)throw new Exception();return new T[has?1:0];}}
public enum VFXPoolType {None,All,SequentialGroups,RandomGroups,Single} public class VFXPool {public VFXPoolType type;public VFXComplex[] effects;} public class VFXComplex {public VFXObject[] effects;} public class VFXObject {public GO effect;}
public class MotionData {public float speed=8,damping=.5f,range=90;}
public class OrbitProjectileMotionModule {public float lifespan=-1,MinRadius=2,MaxRadius=5;public int OrbitGroup=0;private bool m_isOrbiting=true;public bool usesAlternateOrbitTarget=false;}
public class BecomeOrbitProjectileModifier:Component{public float MinRadius=2,MaxRadius=9;public int OrbitGroup=15;public bool TriggerOnBounce=true;} public class MomentumProjectile:Projectile {public float momentumFraction=.35f;}
public class Projectile:Component{public bool SkipDistanceElapsedCheck,m_usesNormalMoveRegardless;public object Owner,OverrideMotionModule,baseData; public float m_currentSpeed=4,m_distanceElapsed,m_timeElapsed;public BecomeOrbitProjectileModifier modifier;public Gun PossibleSourceGun;public Sprite sprite;public string name="a"; public BeamController beam; public T GetComponent<T>() where T:class{return modifier as T ?? beam as T;}}
static class Time{public static int frameCount=1;}bool owner=true;
public class F{public uint id=9;public ushort template=7;public int spriteId=13,flags=17,position=8;public Projectile projectile;}
public class Row{public F frame=new F();}public class Mod{public HashSet<Projectile> playerShotRangeOverrides=new HashSet<Projectile>();public List<BeamController> shadowBeams=new List<BeamController>();public Hashtable remoteGunVisuals=new Hashtable(); public Hashtable localPlayerShots=new Hashtable();}Mod syncModInst=new Mod();
FieldInfo sf=typeof(Row).GetField("frame"),si=typeof(F).GetField("id"),st=typeof(F).GetField("template");
static object Read(object x,object obj){return x;}static object GateField(object x,string n){return x.GetType().GetField(n).GetValue(x);}
static int SyncGun(object x,ushort t){return t;}string gateCase="case";
public List<string> rows=new List<string>();void Add(string t,string x){rows.Add(t+":"+x);}
public class BeamController:Component{public Projectile projectile;public object Owner,Gun;public void GetComponentsInChildren<T>(bool inactive,List<T> result){result.AddRange(base.GetComponentsInChildren<T>(inactive));}}
HashSet<int> gateLive=new HashSet<int>();List<Renderer> gateBeamChildren=new List<Renderer>();
void WatchRenderer(Renderer r){} void SyncEmit(int gun,string route,long entity,int visual,string proof,int? sampleFrame){rows.Add(route+":"+sampleFrame);}
public class ProjectileModule{public enum ShootStyle {Charged,Single}; public ShootStyle shootStyle;public bool usesOptionalFinalProjectile; public List<Charge> chargeProjectiles; public class Charge{public bool UsesOverrideMuzzleFlashVfxPool;}} public class Volley{public List<object> projectiles;} int remoteSlot=1; bool gateFlashSeen; static object StateOwner(object o,string n){return o;} class Visual {public ushort gunId=7,lastOperationId=9;public bool drawReady=true;public GameObject go=new GameObject();} public class ModuleShootData{public BeamController beam;} public class Gun{public Projectile LastProjectile; public Dictionary<ProjectileModule,ModuleShootData> RuntimeModuleData=new Dictionary<ProjectileModule,ModuleShootData>();public List<ModuleShootData> ActiveBeams=new List<ModuleShootData>(); public bool usesContinuousMuzzleFlash; public VFXPool finalMuzzleFlashEffects,CriticalMuzzleFlashEffects,muzzleFlashEffects; public ProjectileModule DefaultModule; public Volley Volley,modifiedFinalVolley,OptionalReloadVolley,alternateVolley;public object CurrentOwner;public int PickupObjectId=7;}
public class Sprite{public Renderer renderer;}public class RobotechProjectile:Projectile{public Data baseData=new Data();public int GetElapsedDistance(){return 0;}}
public class Data{public int range=8;}public class PlayerController{public Gun CurrentGun;}
public class TrailController{}void TrackTrailBirth(TrailController t,Projectile p,int g){}
HashSet<Projectile> gateProjectiles=new HashSet<Projectile>(); HashSet<int> p4PoisonedGenerations=new HashSet<int>();bool RootedParent(Projectile p,int gen){return nativeBorrow.Contains(gen);}
static bool Visible(Renderer r){return r != null && r.enabled && r.gameObject.activeInHierarchy;}
void SyncFault(Exception e){throw e;}
void Add(string t,string x,string room,int at,int fl){rows.Add(t+":"+room+":"+at+":"+fl+":"+x);}
public class MeshFilter:Obj{}
public class tk2dBaseSprite:Sprite {public MeshFilter filter=new MeshFilter();public T GetComponent<T>() where T:class{return filter as T;}}
class BeamTracked{public BeamController beam;public Projectile projectile;public tk2dBaseSprite bodySprite;public bool isSubBeam;}
class MeshFrame{public F shot=new F();public int part;}
class MeshRow{public BeamTracked trackedBeam;public Projectile projectile;public tk2dBaseSprite sprite;public bool isSubSprite;public MeshFrame frame=new MeshFrame();}
void Warn(string tag,Exception e){throw new Exception(tag,e);}
public class BasicBeamController:BeamController{} public class Variant:BasicBeamController{public object ImpactRenderer;} int gateSlot=1, floor=1,derivedEpoch=1;string roomName="r";bool gateLocal=true,gateArmed=true;
object gateOwner=new PlayerController();Gun gateGun=new Gun();static P3C active;
static string Num(long x){return x.ToString();}static string Quote(string x){return x==null?"null":"\""+x+"\"";}static string Yes(bool b){return b?"true":"false";}
'@
$c+=((Part '    // S4 motion observations' '    void InstallClientSync()') -creplace '\bRuntimeDiffProbe\b','P3C' -creplace '\bTransform\b','Xform')
$c+=(Part '    static bool P4ResolveWire(' '    public static string P4BorrowKeys()')
$c+=(Part '    static string MuzzleFields(' '    void WatchFlash(')
$c+=(Part '    public static void GunGateBirth(' '    void TraceProduction(')
$c+=(Part '    string ViewBorrowField(' '    readonly List<int> trailIndices')
$c+=(Part '    bool MeshEpoch(' '    bool MeshOrigin(')
$c+=(Part '    void AddCensusView(' '    int[] Census(')
$c+=(Part '    sealed class BeamEdge' '    int audioGameThread;')
# Preserve each actual call site's phase/frame operands; use a minimal JSON payload.
$census=Part '    int[] Census(' '    // Raw P4 witnesses'
$c+='void ExerciseCensusFrames(string phase){int sampleFrame=Time.frameCount;Time.frameCount++;'
$m=[regex]::Matches($census,'(?s)AddCensusView\("(mesh_view|shot_visual)",[^;]+?,\s*([^,;]+?),\s*([^,;]+?)\);')
if($m.Count -ne 3 -or $m[0].Groups[1].Value -ne 'shot_visual' -or $m[1].Groups[1].Value -ne 'mesh_view' -or $m[2].Groups[1].Value -ne 'mesh_view'){throw 'Census view branches missing'}
foreach($x in $m){$c+='AddCensusView("'+$x.Groups[1].Value+'","{\"id\":1",'+$x.Groups[2].Value+','+$x.Groups[3].Value+');'}
# Project the real shot_census call's final argument, just as for the three view calls.
$cm=[regex]::Matches($census,'(?s)\bAddCensus\([^;]+,\s*(?<frame>[^,;\r\n]+?)\s*\);')
if($cm.Count -ne 1 -or !$cm[0].Value.Contains('",\"phase\":" + Quote(phase)')){throw 'real shot_census call/phase missing'}
$frame=$cm[0].Groups['frame'].Value.Trim()
$c+='AddCensus("{\"phase\":"+Quote(phase),'+$frame+');}'
# Mutate only the real call site's frame operand in memory. A writer-clock mutant must fail the same proof.
$lateCall=[regex]::Replace($cm[0].Value,',\s*'+[regex]::Escape($frame)+'\s*\);$',', Time.frameCount);')
$mutant=$census.Replace($cm[0].Value,$lateCall)
$late=[regex]::Match($mutant,'(?s)\bAddCensus\([^;]+,\s*(?<frame>[^,;\r\n]+?)\s*\);')
if(!$late.Success -or $late.Groups['frame'].Value.Trim() -cne 'Time.frameCount'){throw 'shot_census mutant invalid'}
$c+='void ExerciseLateCensusFrame(string phase){int sampleFrame=Time.frameCount;Time.frameCount++;AddCensus("{\"phase\":"+Quote(phase),'+$late.Groups['frame'].Value+');}'
$c+='void ExerciseShadowList(string phase,int sampleFrame){bool traceView=true;var mod=syncModInst;'
$c+=(Part '            foreach (BeamController b in (IEnumerable)GateField(mod, "shadowBeams"))' '            foreach (DictionaryEntry row in (IDictionary)GateField(mod, "teammateShots"))')
$c+='}'
if(!$census.Contains('int sampleFrame = Time.frameCount;') -or !$census.Contains('sampledBeams.Clear();') -or !$census.Contains('TraceBoundBeams(phase, sampleFrame);') -or !$s.Contains('"P3RootBefore", "P3RootAfter"')){throw 'P3E census/birth hookup'}
$c+=@'
static void Check(bool yes,string label){if(!yes)throw new Exception(label);}
static void CheckBind(P3C p,BeamController beam,bool body,bool sub,bool expect,string role){
 var primary=new tk2dBaseSprite{renderer=new Renderer{id=107}};var sprite=body?primary:new tk2dBaseSprite{renderer=new Renderer{id=109}};
 var tracked=new BeamTracked{beam=beam,projectile=beam.projectile,bodySprite=primary,isSubBeam=sub};
 var row=new MeshRow{trackedBeam=tracked,projectile=beam.projectile,sprite=sprite,isSubSprite=!body||sub};
 row.frame.shot.id=73;row.frame.part=body?0:2;var live=new Hashtable();live[sprite.filter]=row;int at=p.rows.Count;
 P3BeamMesh(live,sprite.filter,row,true);
 if(!expect){Check(p.rows.Count==at,"unconfirmed mesh binding");return;}Check(p.rows[at].Contains("\"isImpactRenderer\":null"),"unproven bind impact unknown");
 Check(p.rows.Count==at+1&&p.rows[at].StartsWith("beam_mesh_bind:")&&p.rows[at].Contains("\"partRole\":"+Quote(role))&&p.rows[at].Contains("\"beamInstance\":"+beam.id+",")&&p.rows[at].Contains("\"beamBorrowGen\":"+p.gateBorrow[beam.projectile]+",")&&p.rows[at].Contains("\"meshWire\":73,"),"actual mesh registration "+role);
}
static P3C New(out Projectile a,out Row r){var p=active=new P3C();p.gateGun.CurrentOwner=p.gateOwner;((PlayerController)p.gateOwner).CurrentGun=p.gateGun;p.traceShotPath=p.traceNativeView=true;Time.frameCount=7;
a=new Projectile{Owner=p.gateOwner,SkipDistanceElapsedCheck=true};r=new Row();r.frame.projectile=a;return p;}
static void Register(P3C p,Projectile a,Row r){GatePoolSpawn(a);ulong old;GateCaptureBefore(p.syncModInst,a,out old);p.syncModInst.localPlayerShots[a]=r;GateCaptureAfter(p.syncModInst,a,old,true);}
static void P3E(){
 Projectile a;Row fake;var p=New(out a,out fake);p.ExerciseCensusFrames("fire");
 Check(p.rows.Count==4&&p.rows.TrueForAll(x=>x.Contains(":r:7:1:")&&x.Contains("\"phase\":\"fire\""))&&p.rows[3].StartsWith("shot_census:r:7:1:")&&p.rows[3].Contains("\"nativeFrame\":7")&&Time.frameCount==8,"entry frame not clock-at-write");
 p.rows.Clear();p.ExerciseLateCensusFrame("fire");Check(p.rows.Count==1&&!p.rows[0].StartsWith("shot_census:r:8:1:")&&p.rows[0].StartsWith("shot_census:r:9:1:")&&p.rows[0].Contains("\"nativeFrame\":9"),"write-clock mutant must fail entry-frame proof");
 foreach(int mode in new[]{0,1,2,3,4,5,6,7,8}){
 p=New(out a,out fake);p.gateLocal=false;var gun=p.gateGun;var mod=new ProjectileModule();var row=new ModuleShootData();
 gun.RuntimeModuleData.Add(mod,row);var root=new BasicBeamController{id=41,Gun=gun,Owner=p.gateOwner,projectile=a};a.beam=root;a.gameObject=root.gameObject;
 if(mode==5)row.beam=root;
 DriveBirth prev=default(DriveBirth);
 if(mode!=1)BeamDriveHook.Before(mode==7?2:1,mode==6?new Gun():gun,(ushort)(mode==8?0:9),out prev);
 RootBefore before;P3RootBefore(gun,mod,out before);
 row.beam=root;gun.LastProjectile=mode==4?new Projectile():a;if(mode!=3)gun.ActiveBeams.Add(row);
 P3RootAfter(gun,mod,before,mode!=2);if(mode!=1)BeamDriveHook.End(prev);
 if(mode>=2&&mode!=8){Check(!p.gateBorrow.ContainsKey(a)&&!p.beamGenerations.ContainsKey(root),"invalid root accepted "+mode);continue;}
 // Non-pooled root: neither GatePoolSpawn nor LocalBeamStarted was called.
 Check(p.gateBorrow.ContainsKey(a)&&p.gateProjectiles.Contains(a),"missing real root");
 var modB=new ProjectileModule();var rowB=new ModuleShootData();gun.RuntimeModuleData.Add(modB,rowB);
 int frozen=p.gateBorrow[a];BeamDriveHook.Before(1,gun,10,out prev);P3RootBefore(gun,modB,out before);
 rowB.beam=root;gun.ActiveBeams.Add(rowB);P3RootAfter(gun,modB,before,true);BeamDriveHook.End(prev);
 Check(p.gateBorrow[a]==frozen&&p.beamGenerations[root]==frozen&&p.FrozenBeamOperation(root,frozen)==(mode==0?9:0),"second module must not relabel same borrow");
 gun.ActiveBeams.Clear();
 var c=new BasicBeamController{id=42,Gun=gun,Owner=p.gateOwner,projectile=new Projectile{Owner=p.gateOwner}};c.projectile.beam=c;
 BeamDriveHook.Before(1,gun,10,out prev);P3Reflected(root,c,true);BeamDriveHook.End(prev);
 P3BeamEnd(c);Check(p.rows.Count==2&&p.rows[0].Contains("reflected_birth")&&p.rows[1].Contains("destroying")&&p.rows.TrueForAll(x=>x.StartsWith("shadow_beam_derived:")&&x.Contains("\"parentInstance\":41")&&x.Contains("\"childInstance\":42")&&(mode==0?x.Contains("\"operationId\":9,"):!x.Contains("operationId"))),"nonpool reflected op "+mode);
 p.rows.Clear();p.sampledBeams.Clear();p.TraceNativeView(a,"drain",23);p.TraceBoundBeams("drain",23);p.TraceBoundBeams("drain",23);
 Check(p.rows.Count==2&&p.rows.TrueForAll(x=>x.StartsWith("shot_view:r:23:1:")&&x.Contains("\"phase\":\"drain\""))&&p.rows[1].Contains("\"instance\":41,"),"bound pair once after removal from list");
 p.rows.Clear();p.sampledBeams.Clear();root.gameObject.activeInHierarchy=false;p.TraceBoundBeams("drain",24);root.gameObject.activeInHierarchy=true;
 root.Owner=new object();p.TraceBoundBeams("drain",24);root.Owner=p.gateOwner;GatePoolSpawn(a);p.TraceBoundBeams("drain",24);
 P3BeamEnd(root);p.TraceBoundBeams("drain",24);Check(p.rows.Count==0,"retired/inactive/foreign/reborrowed beam");}
 foreach(string fault in new[]{"retired","foreign","reborrow"}){
 p=New(out a,out fake);p.gateLocal=false;var gun=p.gateGun;var mod=new ProjectileModule();var row=new ModuleShootData();
 gun.RuntimeModuleData.Add(mod,row);var b=new BasicBeamController{id=41,Gun=gun,Owner=p.gateOwner,projectile=a,renderers=new[]{new Renderer()}};
 a.beam=b;a.gameObject=b.gameObject;RootBefore start;P3RootBefore(gun,mod,out start);row.beam=b;gun.LastProjectile=a;gun.ActiveBeams.Add(row);P3RootAfter(gun,mod,start,true);
 p.syncModInst.shadowBeams.Add(b);p.ExerciseShadowList("drain",23);p.TraceBoundBeams("drain",23);
 Check(p.rows.Count==2&&p.rows[0]=="shadow_beam:23"&&p.rows[1].StartsWith("shot_view:r:23:1:"),"live original list + supplemental exactly once");
 p.rows.Clear();p.sampledBeams.Clear();
 if(fault=="retired")P3BeamEnd(b);else if(fault=="foreign")b.Owner=new object();else GatePoolSpawn(a);
 p.ExerciseShadowList("drain",24);p.TraceBoundBeams("drain",24);
 Check(p.syncModInst.shadowBeams.Count==1&&p.rows.Count==0,"original shadow list must reject "+fault);}
}
static void S4Motion(){
 Projectile unused;Row fake;var p=New(out unused,out fake);
 var a=new MomentumProjectile{Owner=p.gateOwner,modifier=new BecomeOrbitProjectileModifier(),SkipDistanceElapsedCheck=true,
     OverrideMotionModule=new OrbitProjectileMotionModule(),baseData=new MotionData(),m_distanceElapsed=88.5f,m_usesNormalMoveRegardless=true};
 p.gateProjectiles.Add(a);GatePoolSpawn(a);
 int gen=p.gateBorrow[a];
 Check(p.MotionSnapshot(a,p.syncModInst)==null,"unconfirmed source not admitted");
 p.nativeBorrow.Add(gen);var u=p.MotionSnapshot(a,null);
 Check(u!=null && p.MotionFields(u).Contains("\"wire\":null")&&u.Fields.Contains("\"skipDistOwnership\":\"unknown\""),"missing wire/set retain genuine native borrow only");
 p.captureBorrow[71]=gen;p.captureInstance[71]=a.id;p.confirmedSource.Add(71);
 p.syncModInst.playerShotRangeOverrides.Add(a);p.SampleMotion(a,p.syncModInst,"drain",55);
 string v=p.rows[p.rows.Count-1];
 foreach(string part in new[]{"shot_native_motion:r:55","\"borrowGen\":"+gen,"\"wire\":71","OrbitProjectileMotionModule",
 "\"orbitLifespan\":-1","\"orbiting\":true","\"orbitGroup\":0","\"minRadius\":2","\"maxRadius\":5","\"usesAlternateOrbitTarget\":false",
 "\"becomeOrbitModifier\":true","\"triggerOnBounce\":true","\"modifierOrbitGroup\":15","\"modifierMaxRadius\":9","\"momentum\":true","\"momentumFraction\":0.35","\"currentSpeed\":4","\"baseSpeed\":8","\"damping\":0.5",
 "\"distance\":88.5","\"range\":90","\"skipDistCheck\":true","\"normalMoveDespiteOverride\":true","\"rangeOverrideMember\":true","\"skipDistOwnership\":\"mod_override\""})
 Check(v.Contains(part),"S4 actual field "+part);
 a.SkipDistanceElapsedCheck=false;var contradiction=p.MotionSnapshot(a,p.syncModInst).Fields;
 Check(contradiction.Contains("\"skipDistCheck\":false")&&contradiction.Contains("\"rangeOverrideMember\":true")&&contradiction.Contains("\"skipDistOwnership\":\"unknown\""),"contradictory ownership unknown");
 a.SkipDistanceElapsedCheck=true;a.OverrideMotionModule=null;a.baseData=null;a.modifier=null;p.syncModInst.playerShotRangeOverrides.Clear();
 var partial=p.MotionSnapshot(a,p.syncModInst).Fields;
 Check(partial.Contains("\"motionModuleType\":null")&&partial.Contains("\"orbitLifespan\":null")&&partial.Contains("\"baseSpeed\":null")
    &&partial.Contains("\"becomeOrbitModifier\":false")&&partial.Contains("\"skipDistOwnership\":\"not_mod_override\""),"null is not false/zero/default");
 Check(MotionValue(new ThrowingField(),"speed")=="null"&&MotionValue(new object(),"speed")=="null","throwing/missing getters");
 p.captureBorrow[72]=gen;p.captureInstance[72]=a.id;p.confirmedSource.Add(72);
 Check(p.MotionFields(p.MotionSnapshot(a,p.syncModInst)).Contains("\"wire\":null"),"two wires ambiguous");p.captureBorrow.Remove(72);
 var death=typeof(MotionCallbacks).GetMethod("HandleDestruction");var destroyed=typeof(MotionCallbacks).GetMethod("OnDestroy");
 var callback=new MotionCallbacks{mode=MotionCallbacks.DestroyMode.None};MotionObservation saved;MotionBoundary.Before(a,out saved);int count=p.rows.Count;
 MotionBoundary.After(death,saved,false);Check(p.rows.Count==count,"skipped callback not death");
 callback.HandleDestruction();MotionBoundary.After(death,saved,true);
 Check(callback.called && a.gameObject.activeSelf && p.rows[p.rows.Count-1].Contains("\"reason\":\"destruction_callback\",\"terminal\":false"),"DestroyMode.None returned without termination");
 MotionBoundary.After(destroyed,saved,true);Check(p.rows[p.rows.Count-1].Contains("\"reason\":\"component_destroyed\",\"terminal\":true"),"independent OnDestroy");
 MotionBoundary.SpawnCall bound;MotionBoundary.BeforeSpawn(a,out bound);MotionBoundary.AfterSpawn(a,bound,true);
 Check(p.rows[p.rows.Count-1].Contains("\"reason\":\"spawn_callback\",\"terminal\":false")&&!p.motionReturned.ContainsKey(a),"manual OnSpawned without return");
 gen=p.gateBorrow[a];p.nativeBorrow.Add(gen);p.captureBorrow[71]=gen;
 var pool=new PathologicalGames.PrefabPool();pool.spawned.Add(a.transform);
 MotionBoundary.BeforeReturn(pool,a.transform,out saved);GatePoolEnd(a);
 count=p.rows.Count;MotionBoundary.AfterReturn(a.transform,saved,true,true);
 Check(p.rows.Count==count&&!p.motionReturned.ContainsKey(a),"OnDespawned alone is not a pool return");
 pool.spawned.Clear();pool.despawned.Add(a.transform);a.gameObject.activeSelf=false;
 MotionBoundary.AfterReturn(a.transform,saved,true,true);
 Check(p.rows[p.rows.Count-1].Contains("\"reason\":\"pool_return\"")&&p.motionReturned.ContainsKey(a),"actual old-gen return");
 int oldFrame=Time.frameCount;Time.frameCount++;pool.despawned.Clear();pool.spawned.Add(a.transform);a.gameObject.activeSelf=true;
 MotionBoundary.BeforeSpawn(a,out bound);MotionBoundary.AfterSpawn(a,bound,true);
 Check(p.rows[p.rows.Count-1].Contains("\"borrowGen\":"+gen+",")&&p.rows[p.rows.Count-1].Contains("\"wire\":71")
    &&p.rows[p.rows.Count-1].Contains("\"reason\":\"reborrow\"")&&p.rows[p.rows.Count-1].Contains("\"metadataFrame\":"+oldFrame+",")
    &&p.rows[p.rows.Count-1].Contains("\"nextBorrowGen\":"+p.gateBorrow[a]+",")&&!p.motionReturned.ContainsKey(a),"reborrow retained old identity and observation frame");
 p.gateProjectiles.Add(a);p.nativeBorrow.Add(p.gateBorrow[a]);MotionBoundary.Before(a,out saved);
 count=p.rows.Count;CloseMotionWindow();
 Check(p.rows.Count==count+1&&p.rows[count].StartsWith("shot_native_motion_window_end:")&&p.rows[count].Contains("\"terminal\":false"),"cleanup is an open lifetime, not a death");
 p.gateArmed=false;MotionBoundary.After(death,saved,true);Check(p.rows.Count==count+1,"post-fixture destruction suppressed");
 p=New(out unused,out fake);GatePoolSpawn(unused);p.nativeBorrow.Add(p.gateBorrow[unused]);
 Check(p.MotionSnapshot(unused,p.syncModInst)==null,"unrelated source excluded");
 unused.modifier=new BecomeOrbitProjectileModifier();
 Check(p.MotionSnapshot(unused,p.syncModInst).Fields.Contains("\"motionModuleType\":null")&&p.MotionSnapshot(unused,p.syncModInst).Fields.Contains("\"triggerOnBounce\":true"),"modifier present before native orbit");
 unused.modifier=null;unused.OverrideMotionModule=new OrbitProjectileMotionModule();
 Check(p.MotionSnapshot(unused,p.syncModInst).Fields.Contains("\"momentum\":false")&&p.MotionSnapshot(unused,p.syncModInst).Fields.Contains("\"orbitLifespan\":-1"),"orbit source without momentum");
 int first=p.gateBorrow[unused];p.captureBorrow[71]=first;p.captureInstance[71]=unused.id;p.confirmedSource.Add(71);
 p.captureBorrow[72]=first;p.captureInstance[72]=unused.id;p.confirmedSource.Add(72);
 var other=new MomentumProjectile{id=83,Owner=p.gateOwner};GatePoolSpawn(other);int second=p.gateBorrow[other];p.nativeBorrow.Add(second);
 p.captureBorrow[73]=second;p.captureInstance[73]=other.id;p.confirmedSource.Add(73);
 ulong previous;GateCaptureBefore(p.syncModInst,other,out previous);
 var conflicting=new Row();conflicting.frame.projectile=other;conflicting.frame.id=71;p.syncModInst.localPlayerShots[other]=conflicting;
 GateCaptureAfter(p.syncModInst,other,previous,true);
 Check(p.p4CaptureConflict==null&&p.captureBorrow[71]==0&&p.motionPoisonedGenerations.Contains(first)&&p.motionPoisonedGenerations.Contains(second),"ordinary sweep poisons both generations independently of P4");
 Check(p.MotionFields(p.MotionSnapshot(unused,p.syncModInst)).Contains("\"wire\":null")&&p.MotionFields(p.MotionSnapshot(other,p.syncModInst)).Contains("\"wire\":null"),"an alternative valid wire cannot mask a poisoned generation");
}
class ThrowingField{public float speed {get{throw new Exception();}}}
class MotionCallbacks{public enum DestroyMode {None} public DestroyMode mode;public bool called;public void HandleDestruction(){called=mode==DestroyMode.None;}public void OnDestroy(){}}
public static void Run(){S4Motion();P3E();Projectile a;Row row;var p=New(out a,out row);var live=new Renderer{id=77,sharedMaterial=new Material{shader=new Shader{dead=true}}};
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
p=New(out a,out row);Check(p.CurrentMuzzleFields()=="","ordinary no muzzle");p.gateGun.usesContinuousMuzzleFlash=true;Check(p.CurrentMuzzleFields().Contains("\"muzzleSpawnable\":null"),"continuous remains unknown");p.gateGun.usesContinuousMuzzleFlash=false;Check(p.CurrentMuzzleFields("",true).Contains("\"muzzleSpawnable\":null"),"observed activity strict");
a.SkipDistanceElapsedCheck=true;GunGateBirth(a);Check(p.rows[0].Contains("\"skipDistCheck\":true"),"native read");
var impact=new Renderer{id=67};var variant=new Variant{id=91,projectile=a,Owner=p.gateOwner,Gun=p.gateGun,ImpactRenderer=impact};var other=new Renderer{id=68};variant.renderers=new[]{impact,other};
P3BeamStarted(variant);p.TraceNativeView(variant,"fire",99);Check(p.rows.Exists(x=>x.StartsWith("shot_view:r:99:")&&x.Contains("\"isBeamController\":true")&&x.Contains("\"borrowGen\":")&&x.Contains("\"skipDistCheck\":true")&&x.Contains("\"isImpactRenderer\":true"))&&p.rows.Exists(x=>x.Contains("\"isImpactRenderer\":false")),"variant frame/role/gen/impact");
variant.ImpactRenderer=new tk2dBaseSprite{renderer=other};Check(ImpactField(variant,other).Contains(":true"),"actual impact member renderer");variant.ImpactRenderer=null;Check(ImpactField(variant,other).Contains(":null"),"unknown impact");a.SkipDistanceElapsedCheck=false;Check(DistanceField(a).Contains(":false")&&DistanceField(null).Contains(":null"),"false/unknown distance");
foreach(bool known in new[]{true,false}){
p=New(out a,out row);p.gateLocal=false;var hand=new Visual();p.syncModInst.remoteGunVisuals[1]=hand;
parent=new BasicBeamController{id=31,projectile=a,Gun=p.gateGun,Owner=p.gateOwner};a.beam=parent;
child=new BasicBeamController{id=32,projectile=new Projectile{Owner=p.gateOwner},Gun=p.gateGun,Owner=p.gateOwner};child.projectile.beam=child;
P3Reflected(parent,child,true);Check(p.rows.Count==0,"no known parent lifetime");
DriveBirth previous;BeamDriveHook.Before(1,p.gateGun,(ushort)(known?9:0),out previous);
GatePoolSpawn(a);P3PoolBorn(a,true);p.gateGun.ActiveBeams.Add(new ModuleShootData{beam=parent});P3BeamStarted(parent);BeamDriveHook.End(previous);
hand.lastOperationId=10;p.gateGun.ActiveBeams.Clear();BeamDriveHook.Before(1,p.gateGun,10,out previous);GatePoolSpawn(child.projectile);P3PoolBorn(child.projectile,true);P3Reflected(parent,child,true);BeamDriveHook.End(previous);
string op=known?",\"operationId\":9":"";
string ids=",\"parentInstance\":31,\"parentBorrowGen\":"+p.gateBorrow[a]+",\"childInstance\":32,\"childBorrowGen\":"+p.gateBorrow[child.projectile];
string head="shadow_beam_derived:r:7:1:{\"event\":\"shadow_beam_derived\""+op+",\"case\":\"case\",\"slot\":1,\"frame\":7,\"floor\":1,\"room\":\"r\""+ids+",\"reason\":";
string fields=p.ShadowFields(child);Check(fields.Contains(ids)&&fields.Contains("operationId")==known&&(!known||fields.Contains("\"operationId\":9,")),"frozen view");
P3BeamEnd(child);Check(p.rows.Count==2&&p.rows[0]==head+"\"reflected_birth\"}"&&p.rows[1]==head+"\"destroying\"}","exact frozen birth and terminal / absent when unknown");
GatePoolSpawn(child.projectile);P3Reflected(parent,child,true);GatePoolSpawn(a);Check(!p.ShadowFields(child).Contains("parentInstance"),"old parent life");P3BeamEnd(child);Check(p.rows.Count==3,"stale terminal");}
p.AddCensus("{\"phase\":\"fire\"",111);Check(p.rows.Exists(x=>x.StartsWith("shot_census:r:111:")&&x.Contains("\"nativeFrame\":111")),"identical census envelope and payload frame");
other.transform.parent=parent.transform;Check(p.ReceiverRendererFields(parent,other).Contains(":true"),"actual receiver child");other.transform.parent=null;Check(p.ReceiverRendererFields(parent,other)=="","unrelated unknown");
var dry=new VFXComplex{effects=new[]{new VFXObject(),new VFXObject{effect=new GO()}}};
var wet=new VFXComplex{effects=new[]{new VFXObject{effect=new GO{has=true}}}};var pool=new VFXPool{effects=new[]{dry,wet}};
foreach(VFXPoolType t in Enum.GetValues(typeof(VFXPoolType))){pool.type=t;bool want=t==VFXPoolType.RandomGroups||t==VFXPoolType.SequentialGroups;if(!MuzzleFields(pool).Contains("\"muzzleSpawnable\":"+Yes(want)))throw new Exception(t.ToString());}
pool.type=VFXPoolType.Single;
string flag="{\"muzzleSpawnable\":null,\"muzzleSpawnableReason\":\"driver\"}";
Check(MuzzleFields(pool,flag)==",\"muzzlePoolType\":\"Single\",\"muzzleEffectCount\":0","preserve Driver null and add both");
Check(MuzzleFields(null,"{\"muzzlePoolType\":\"All\",\"muzzleEffectCount\":3}")==",\"muzzleSpawnable\":null","preserve type/count");
Check(MuzzleFields(null,"{\"muzzleSpawnable\":false,\"muzzlePoolType\":null,\"muzzleEffectCount\":null}")=="","never replace present");
Check(MuzzleFields(null,"{\"nested\":{\"muzzleEffectCount\":99},\"other\":\"muzzlePoolType\"}").Contains("\"muzzleEffectCount\":null"),"top level only");
pool.type=VFXPoolType.Single;pool.effects=null;Check(MuzzleFields(pool).Contains("\"muzzleSpawnable\":null")&&MuzzleFields(pool).Contains("\"muzzleEffectCount\":null"),"missing effects array is not empty");
pool.type=(VFXPoolType)99;Check(MuzzleFields(pool)==",\"muzzleSpawnable\":null,\"muzzlePoolType\":null,\"muzzleEffectCount\":null","undefined type 99 must be null");}}
'@
Add-Type -TypeDefinition $c -CompilerOptions '/langversion:5' -IgnoreWarnings -WarningAction SilentlyContinue
[P3C]::Run()
foreach($hook in @('if (motionTrace && gateLocal && publish) SampleMotion(s,mod,phase,sampleFrame);','new HarmonyMethod(typeof(MotionBoundary),"BeforeSpawn")','new HarmonyMethod(typeof(MotionBoundary),"AfterSpawn")','typeof(PathologicalGames.PrefabPool),"DespawnInstance"','"EndGunGate"),"CloseMotionWindow",null','typeof(Projectile),"HandleDestruction"')){if(!$s.Contains($hook)){throw "S4 missing hookup: $hook"}}
'PASS S4 C#5: native module and motion values, null vs false/zero, ownership, exact source generation and wire, native destruction/pool/reborrow versus fixture close.'
if(!(Part '    public static void SyncDriverEvent(' '    static int ParseJsonInt(').Contains('p.CurrentMuzzleFields(__1)') -or !$s.Contains('Yes(gateGun.IsReloading) + CurrentMuzzleFields("", flashes > 0 || lit || claims > 0)')){throw 'muzzle emit paths'}
'PASS C#5: first-frame freeze and fake-null; pending list cleared on reborrow; real P3BeamMesh root=main, reflected child=child, extra=extra, ended/stale suppressed; terminal preserved; undefined VFXPoolType(99)=null'

if(!$s.Contains('Patch(spawn, null, "P3PoolBorn")') -or !$s.Contains('prefix: new HarmonyMethod(typeof(BeamDriveHook), "Before")') -or !$s.Contains('finalizer: new HarmonyMethod(typeof(BeamDriveHook), "End")')){throw 'missing receiver birth hooks'}
'PASS P3D R2: 2 exact-row controls, 4 birth/destroy rows: 9 -> slot 10 stays 9; unknown -> slot 10 omits operationId'
'PASS P3D: ordinary muzzle omission vs observed/continuous unknown, nonstandard real beam type+generation, explicit sample frame, native + view skip flag, impact yes/no/null, remote factory operation + stale lifetime negatives'

'PASS P3E C#5: four real Census call sites share entry frame/phase; shot_census write-clock mutant rejected; cross-module same borrow keeps frozen operation; original list and drain reject retired/foreign/reborrow.'
