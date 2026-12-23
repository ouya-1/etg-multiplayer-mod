# Pure production projection: no game assembly, process, network or native runtime.
$ErrorActionPreference='Stop'
$p=Join-Path $PSScriptRoot DriverPlugin.cs
$s=[IO.File]::ReadAllText($p)
$a=$s.IndexOf('    Dictionary<int, Vector2> NativePositions(');$b=$s.IndexOf('    readonly Dictionary<int, BeamController>', $a)
function Read-ProductionSpan($from,$until) {
    $i=$s.IndexOf($from); if($i -lt 0) {throw "missing $from"}
    $j=$s.IndexOf($until,$i); if($j -le $i) {throw "missing $until"}
    $s.Substring($i,$j-$i)
}
$formatAndOwner=(Read-ProductionSpan '    static string Quote(' '    static object Member(') +
    (Read-ProductionSpan '    bool OwnsSweepGun(' '    IEnumerator gunRun;') +
    [regex]::Match($s,'(?m)^    static string SynBool\([^\r\n]+').Value
if ($a -lt 0 -or $b -le $a) {throw 'projection missing'}
# Bind the tested helpers to real deadline/census call sites. A late grant cannot use now.
foreach ($needle in @('NextOwnerWindow(settleStart, due, current.Count != 0)', 'if (due <= now) break;',
    'strictMuzzle |= rootObserved || PeerFile(tag + ".root-seen");', 'bool rootProof = StrictPresentation(witness, last);',
    'if (LatchRoot(ref rootObserved, c) && local) OwnFile(tag + ".root-seen", tag);',
    'PickupRead(key + ".root-proof") != "proved"', 'EmitEvent("gun_armed", fields + ArmedMuzzleFields(local, p, needMuzzle, out muzzleSpawnable)')) {
    if (-not $s.Contains($needle)) { throw "missing production binding: $needle" }
}
if ($s -match 'Census\("(?:tail|late|final|drain|owner_wait|fire|settle)"') {throw 'post-baseline census bypasses root latch'}
$t=Join-Path ([IO.Path]::GetTempPath()) ('.p3c-fixture-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($t)
try {
$pre=@'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Globalization;
class Renderer {}
class GO { public bool draw; public T[] GetComponentsInChildren<T>(bool any){return new T[draw?1:0];} }
enum VFXPoolType {None, Single, All, RandomGroups, SequentialGroups}
class PlayerController {public Gun CurrentGun; public Inventory inventory=new Inventory();}
class Inventory {public List<Gun> AllGuns=new List<Gun>();}
class Active {public bool activeInHierarchy=true;}
class Transform {public Vector2 position;}
class Projectile {public Active gameObject=new Active(); public Transform transform=new Transform(); public Gun PossibleSourceGun;public PlayerController Owner; public bool SpawnedFromOtherPlayerProjectile;}
class VFXPool { public VFXPoolType type; public G[] effects; }
class G { public I[] effects; }
class I { public GO effect; }
class ProjectileModule { public enum ShootStyle {Single,Charged} public bool usesOptionalFinalProjectile; public ShootStyle shootStyle; public List<C> chargeProjectiles; }
class C {public bool UsesOverrideMuzzleFlashVfxPool; public VFXPool OverrideMuzzleFlashVfxPool;}
class VolleyData {public List<ProjectileModule> projectiles;}
class Gun {public bool IsReloading; public PlayerController CurrentOwner; public int PickupObjectId; public bool usesContinuousMuzzleFlash=true; public VFXPool muzzleFlashEffects,finalMuzzleFlashEffects,CriticalMuzzleFlashEffects; public VolleyData Volley,alternateVolley,modifiedFinalVolley,OptionalReloadVolley;public ProjectileModule DefaultModule=new ProjectileModule();}
struct Vector2 {public float x,y;public float sqrMagnitude {get{return x*x+y*y;}}public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2{x=a.x-b.x,y=a.y-b.y};}}
class Driver {
static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
Gun sweepGun; Inventory sweepInventory; Gun[] sweepOriginal=new Gun[0]; int[] sweepIds=new int[1]; int sweepIndex;
Dictionary<string,object> probe=new Dictionary<string,object>();
object TrailProbe(string tag,int slot){return probe;}
object Member(object p,string k){return ((Dictionary<string,object>)p)[k];}
'@
$post=@'
// Run the unmodified production owner-settle loop. Only clocks, input observations
// and the prior soft deadline are supplied by the fixture; it cannot award zeros.
class Frame {
    public double now; public int alive, births, beams, beamBirths; public bool reload;
    public Frame(double at,int alive=0,int births=0,bool reload=false,int beams=0,int beamBirths=0) {
        now=at;this.alive=alive;this.births=births;this.reload=reload;this.beams=beams;this.beamBirths=beamBirths;
    }
}
Frame frame;
double SynNow {get{return frame.now;}}
int localBirths {get{return frame.births;}}
int observedFrames, finalZeros;bool finalQuiet;
static void CheckSyn(bool pass,string why){if(!pass)throw new Exception(why);}
int[] observe(string phase,int epoch,bool log){observedFrames++;return new[]{frame.alive,0,0,1};}
void SampleCaseBeams(PlayerController p,string fields,HashSet<int> live,HashSet<int> next,ref int births,ref int peak){
    live.Clear();if(frame.beams!=0)live.Add(1);births=frame.beamBirths;
}
IEnumerable<object> Settle(PlayerController p,double due) {
    const string tag="test",fields="";const int slot=0,epoch=1; const double settleStart=0;
    double sample=0;bool bsg=false,valid=true,baseline=true,sweepFired=true,reloadSeen=false,autoReload=true;
    int zeros=0,births=0,observedBeams=0,beamBirths=0,beamPeak=0;
    Dictionary<int,Vector2> priorNative=null;var liveBeamIds=new HashSet<int>();var nextBeamIds=new HashSet<int>();
/* ACTUAL OWNER SETTLE LOOP */
    finalZeros=zeros;finalQuiet=quiet;
}
static bool Timeline(double due,bool quiet,int zeros,int reads,params Frame[] frames) {
    var d=new Driver();var p=new PlayerController();var g=new Gun{CurrentOwner=p};d.sweepGun=g;
    p.CurrentGun=g;p.inventory.AllGuns.Add(g);d.sweepInventory=p.inventory;d.probe["gateGun"]=g;d.probe["gateOwner"]=p;
    d.probe["nativeBorrow"]=new HashSet<int>();d.probe["derivedBirths"]=new HashSet<int>();
    d.probe["gateBorrow"]=new Dictionary<Projectile,int>(); // no surviving movement witness
    using(var it=d.Settle(p,due).GetEnumerator()) {
        for(int i=0;i<frames.Length;i++) {
            d.frame=frames[i];g.IsReloading=d.frame.reload;
            if(it.MoveNext()!=(i+1<frames.Length))return false;
        }
    }
    return d.finalZeros==zeros && d.finalQuiet==quiet && d.observedFrames==reads;
}
static int checks;
static void Check(bool b,string s){if(!b)throw new Exception(s); checks++;}
static VFXPool P(GO a){return new VFXPool{type=VFXPoolType.Single,effects=new[]{new G{effects=new[]{new I{effect=a}}}}};}
public static int Main(){
// Scheduled zero #1 before cutoff; crossing frames below the next sample cannot count.
Check(Timeline(9,true,3,5,new Frame(8.943),new Frame(9.005),new Frame(9.020),new Frame(9.053),new Frame(9.163)),"1 pre-deadline zero, 2 genuine spaced zeros");
Check(Timeline(9,true,3,4,new Frame(8.830),new Frame(8.943),new Frame(9.005),new Frame(9.053)),"2 pre-deadline zeros, 1 genuine spaced zero");
Check(Timeline(9,false,0,2,new Frame(8.943),new Frame(9.005,alive:1)),"revival on unscheduled frame revokes immediately");
Check(Timeline(9,false,0,3,new Frame(8.943),new Frame(9.053),new Frame(9.060,births:1)),"newborn already gone before next sample cancels streak");
Check(Timeline(9,false,0,2,new Frame(8.943),new Frame(9.005,reload:true)),"even permitted auto-reload revokes grace");
Check(Timeline(9,false,0,2,new Frame(8.943),new Frame(9.005,beams:1)),"live beam revokes grace");
Check(Timeline(9,false,0,2,new Frame(8.943),new Frame(9.005,beamBirths:1)),"retired beam birth revokes grace");
Check(Timeline(9,false,0,1,new Frame(8.943,alive:1),new Frame(9.005)),"disappearance without prior zero is not movement");
Check(Timeline(9,false,1,1,new Frame(8.943),new Frame(10.000)),"deadline+1 is not a rolling grant");
Check(Timeline(16,false,2,2,new Frame(15.790),new Frame(15.900),new Frame(16.000)),"at 16s no third sample");
Check(Timeline(16,false,2,2,new Frame(15.790),new Frame(15.900),new Frame(16.021)),"past 16s remains owner_unproven");
var z=new Vector2();var m=new Vector2{x=2}; Check(MovedNative(z,m),"native moves");Check(!MovedNative(m,m),"stalled");Check(!MovedNative(z,new Vector2{x=float.NaN}),"NaN");
Check(NextOwnerWindow(0,8,true)==9,"extend");Check(NextOwnerWindow(0,8,false)==8,"no progress");Check(NextOwnerWindow(20,35.7,true)==36,"hard cap");Check(NextOwnerWindow(20,36,true)==36,"no renewal");
double delayed=8.7; Check(NextOwnerWindow(0,8,true)==9 && NextOwnerWindow(0,8,true)<delayed+1,"late sample cannot move expired deadline");
Check(NextOwnerWindow(0,8,true)<=9.2,"missed entire step expires");
var subject=new Driver();var expected=subject.sweepGun=new Gun();var owner=new PlayerController();var shot=new Projectile{PossibleSourceGun=expected,Owner=owner};
subject.probe["gateGun"]=expected;subject.probe["gateOwner"]=owner;subject.probe["nativeBorrow"]=new HashSet<int>{11};subject.probe["derivedBirths"]=new HashSet<int>();subject.probe["gateBorrow"]=new Dictionary<Projectile,int>{{shot,11}};
Check(subject.NativePositions("case",0,owner).ContainsKey(11),"original source");
shot.transform.position=m;shot.PossibleSourceGun=new Gun();Check(!subject.NativePositions("case",0,owner).ContainsKey(11),"same instance/gen now foreign");
((HashSet<int>)subject.probe["derivedBirths"]).Add(11);Check(!subject.NativePositions("case",0,owner).ContainsKey(11),"derived not exempt");
shot.PossibleSourceGun=null;Check(!subject.NativePositions("case",0,owner).ContainsKey(11),"unproven source");
var none=new VFXPool{type=VFXPoolType.None};var empty=P(null);var real=P(new GO{draw=true});var gun=new Gun{muzzleFlashEffects=empty,finalMuzzleFlashEffects=none,CriticalMuzzleFlashEffects=none};
Check(SourceMuzzle(gun)==false,"empty wrapped effect");Check(PoolMuzzle(none)==false,"None");Check(PoolMuzzle(null)==null,"missing pool");Check(PoolMuzzle(new VFXPool{type=VFXPoolType.Single})==null,"missing group array");Check(PoolMuzzle(P(new GO()))==null,"unknown script prefab");
gun.finalMuzzleFlashEffects=real;Check(SourceMuzzle(gun)==null,"alternate final drawable");Check(MergeMuzzle(false,SourceMuzzle(gun))==null,"form switched");gun.finalMuzzleFlashEffects=none;gun.CriticalMuzzleFlashEffects=real;Check(SourceMuzzle(gun)==null,"critical alternative");gun.CriticalMuzzleFlashEffects=none;
var alt=new VolleyData{projectiles=new List<ProjectileModule>{new ProjectileModule{chargeProjectiles=new List<C>{new C{UsesOverrideMuzzleFlashVfxPool=true,OverrideMuzzleFlashVfxPool=real}}}}};
gun.OptionalReloadVolley=alt;Check(SourceMuzzle(gun)==null,"alternate reload effect");gun.OptionalReloadVolley=null;
gun.modifiedFinalVolley=alt;Check(SourceMuzzle(gun)==null,"alternate final volley");gun.modifiedFinalVolley=null;
gun.alternateVolley=alt;Check(SourceMuzzle(gun)==null,"alternate volley");gun.alternateVolley=null;
gun.DefaultModule.chargeProjectiles=alt.projectiles[0].chargeProjectiles;Check(SourceMuzzle(gun)==null,"charge override");Check(MergeMuzzle(false,null)==null,"unknown form");gun.DefaultModule.chargeProjectiles=null;
string kind;int n;Check(SourceMuzzle(gun,out kind,out n)==false&&kind=="Single"&&n==0,"empty count");gun.muzzleFlashEffects=real;
Check(SourceMuzzle(gun,out kind,out n)==true&&kind=="Single"&&n==1,"drawable count");gun.usesContinuousMuzzleFlash=false;Check(SourceMuzzle(gun)==null,"noncontinuous");
// Execute the serializer called inline by gun_armed, including the production ownership recheck.
subject.sweepGun=gun;owner.CurrentGun=gun;gun.CurrentOwner=owner;subject.sweepInventory=owner.inventory;owner.inventory.AllGuns.Add(gun);
const string no=",\"continuous\":false", yes=",\"continuous\":true";
const string unknown=yes+",\"muzzleSpawnable\":null,\"muzzleSpawnableReason\":\"no_complete_current_pool_proof\",\"muzzlePoolType\":null,\"muzzleEffectCount\":null";
const string known=yes+",\"muzzleSpawnable\":true,\"muzzleSpawnableReason\":\"authored_drawable_prefab\",\"muzzlePoolType\":\"Single\",\"muzzleEffectCount\":1";
bool? state;
Check(subject.ArmedMuzzleFields(true,owner,false,out state)==no && state==null,"ordinary: all three keys absent, not null");
Check(subject.ArmedMuzzleFields(true,owner,true,out state)==unknown && state==null,"independent continuous requirement: explicitly unknown");
gun.usesContinuousMuzzleFlash=true;Check(subject.ArmedMuzzleFields(true,owner,false,out state)==known && state==true,"clone continuous: known all three");
gun.muzzleFlashEffects=new VFXPool{type=(VFXPoolType)99};Check(subject.ArmedMuzzleFields(true,owner,true,out state)==unknown && state==null,"undefined enum: JSON null, never string 99");
gun.muzzleFlashEffects=null;Check(subject.ArmedMuzzleFields(true,owner,true,out state)==unknown && state==null,"continuous missing pool stays strict null");
gun.muzzleFlashEffects=real;owner.CurrentGun=new Gun();Check(subject.ArmedMuzzleFields(true,owner,true,out state)==yes && state==null,"armed frame switched: no stale fields");
owner.CurrentGun=null;Check(subject.ArmedMuzzleFields(true,owner,true,out state)==yes && state==null,"armed frame current gun null");
owner.CurrentGun=gun;gun.CurrentOwner=new PlayerController();Check(subject.ArmedMuzzleFields(true,owner,true,out state)==yes && state==null,"lost owner while equipped");
gun.CurrentOwner=owner;Check(subject.ArmedMuzzleFields(false,owner,true,out state)==yes && state==null,"observer cannot publish owner fields");
subject.sweepGun=null;Check(subject.ArmedMuzzleFields(true,owner,true,out state)==yes && state==null,"lost clone cannot publish stale fields");
int[] before=new int[9],end=new int[9],brief=new int[9],claim=new int[9];before[2]=1;end[7]=1;brief[1]=1;claim[4]=1;
bool latched=false;int rising=0;foreach(var frame in new[]{before,brief,end})if(LatchRoot(ref latched,frame))rising++;
Check(rising==1 && !LatchRoot(ref latched,brief),"transient root latches once through otherwise quiet tail");
Check(latched&&!StrictPresentation(before,end),"brief tail root cannot grant late presentation");
before[5]=1;Check(StrictPresentation(before,end),"bound pre-tail muzzle plus shot");before[2]=0;Check(!StrictPresentation(before,end),"muzzle alone cannot prove shot");
before[6]=8;Check(StrictPresentation(before,end),"native source plus bound muzzle");end[7]=0;Check(!StrictPresentation(before,end),"lost hand");Check(!SawRoot(claim),"claim never presents");
Check(ReadMuzzle(null)==null && ReadMuzzle("1")==null && ReadMuzzle("unknown")==null,"missing malformed null");Check(ReadMuzzle("true")==true&&ReadMuzzle("false")==false,"boolean");
Console.WriteLine("PASS "+checks+" checks");return 0;}}
'@
$loop=Read-ProductionSpan '                    while (zeros < 3)' '                    EmitEvent(quiet ? "owner_quiet"'
$post=$post.Replace('/* ACTUAL OWNER SETTLE LOOP */',$loop)
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$cs=Join-Path $t Driver.cs;$exe=Join-Path $t Driver.exe
[IO.File]::WriteAllText($cs,($pre+"`n"+$formatAndOwner+"`n"+$s.Substring($a,$b-$a)+"`n"+$post))
& $csc /nologo /warn:0 /langversion:5 "/out:$exe" $cs
if($LASTEXITCODE){throw "csc exit $LASTEXITCODE"}
& $exe
if($LASTEXITCODE){throw "fixture exit $LASTEXITCODE"}
} finally { foreach($n in 'Driver.exe','Driver.cs'){$f=Join-Path $t $n;if([IO.File]::Exists($f)){[IO.File]::Delete($f)}};[IO.Directory]::Delete($t) }

