#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$build=[IO.Path]::GetFullPath((Join-Path $project 'build'))+'\'
$Out=[IO.Path]::GetFullPath($Out)
if(-not $Out.StartsWith($build,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)){throw 'Fresh build child required'}
$sourcePath=Join-Path $PSScriptRoot 'RealPlayRedShotgunInstance.cs'
$text=Get-Content -LiteralPath $sourcePath -Raw
$hash=(Get-FileHash -LiteralPath $sourcePath).Hash
function Method([string]$Marker){
 $start=$text.IndexOf($Marker,[StringComparison]::Ordinal)
 if($start -lt 0){throw "Missing source method: $Marker"}
 $open=$text.IndexOf('{',$start);$depth=0
 for($i=$open;$i -lt $text.Length;$i++){
  if($text[$i] -eq '{'){$depth++}elseif($text[$i] -eq '}'){$depth--;if($depth -eq 0){return $text.Substring($start,$i-$start+1)}}
 }
 throw "Unbounded method: $Marker"
}
# g202 (#36): the client spread judgement moved into the plain `RedShotgunReplicaSpread` class (it is
# part of the trailing class block this harness compiles), so the old extracted method is gone and the
# real class is exercised directly below.
$methods=@('private void BindRedShotgunBank','private void UnbindRedShotgunBank','private void FireRedShotgunVolley','private void OnRedShotgunBulletSpawned','private bool RedShotgunRootsEnded','private IEnumerator RunRedShotgunVolleys','private bool InstanceAllRedShotgunDrained','private int InstanceRedShotgunLiveCount')|ForEach-Object {Method $_}
$plan=$text.Substring($text.IndexOf('public sealed class RedShotgunWavePlan'))
$prefix=@'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using UnityEngine;
namespace UnityEngine {
 public class Transform {public Vector3 position;public Quaternion rotation;public Vector3 eulerAngles;}
 public class Vector3 {public float x,y,z;public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}}
 public class Quaternion {public static Quaternion Euler(float x,float y,float z){return new Quaternion();}}
 public struct Vector2 {public float x,y;public Vector2(float x,float y){this.x=x;this.y=y;}}
 public static class Mathf {public const float Rad2Deg=57.29578f;public static float Atan2(float y,float x){return (float)Math.Atan2(y,x);}public static int Max(int a,int b){return Math.Max(a,b);}public static float Abs(float v){return Math.Abs(v);}public static float DeltaAngle(float a,float b){float d=b-a;while(d>180f)d-=360f;while(d<-180f)d+=360f;return d;}}
 public static class Time {public static float realtimeSinceStartup;public static int frameCount;}
 public class GameObject {public Transform transform=new Transform();object component;public GameObject(string name){}public T AddComponent<T>() where T:new(){var c=new T();component=c;var s=c as BulletScriptSource;if(s!=null)s.transform=transform;return c;} public T GetComponent<T>() where T:class{return component as T;}}
}
'@
$harness=@'
public class Bullet {public UnityEngine.Transform RootTransform;}
public class Projectile {}
public class AIBulletBank {public event Action<Bullet,Projectile> OnBulletSpawned;public void Fire(Bullet b){if(OnBulletSpawned!=null)OnBulletSpawned(b,new Projectile());}}
public class AIActor {public AIBulletBank bulletBank=new AIBulletBank();}
public class BulletScriptSelector {public bool delayed;}
public class BulletScriptSource {
 public UnityEngine.Transform transform;public AIBulletBank BulletManager;public BulletScriptSelector BulletScript;public bool IsEnded;
 static readonly List<BulletScriptSource> pending=new List<BulletScriptSource>();
 public void Initialize(){if(BulletScript.delayed)pending.Add(this);else Emit();}
 void Emit(){for(int i=0;i<5;i++)BulletManager.Fire(new Bullet{RootTransform=transform});IsEnded=true;}
 public static void Advance(){foreach(var source in pending)source.Emit();pending.Clear();}
}
public class RoomHandler{}
public class PlayerController {public RoomHandler CurrentRoom=new RoomHandler();}
public class GameManager {public static readonly GameManager Instance=new GameManager();public PlayerController PrimaryPlayer=new PlayerController();}
public class RedShotgunScriptClock {public bool Ready=true;public string Error,ScriptTypeName="stand-in";public int Ticks;public static RedShotgunScriptClock Create(AIBulletBank bank,UnityEngine.Vector2 point){return new RedShotgunScriptClock();}}
public sealed partial class RealPlayProbe {
 const int RedShotgunVolley=5;const float RedShotgunAngleStep=6f;const float DrainGraceSeconds=5;
 string role="A";bool planVolleys;float instanceStarted;int instancePhase=2,redShotgunLoadFirstFrame,redShotgunLoadLastFrame,redShotgunPeakAlive,redShotgunOverlapTransitions,redShotgunFinalTick,redShotgunScriptTicksAtEnd;
 int instanceSelfSpawned;
 bool instanceCaptureArmed,instanceRootEndedImmediately,redShotgunScheduleInterrupted,redShotgunTicksCoverLifetime,redShotgunLoadDrained;
 float redShotgunLoadSeconds;string redShotgunLoadFailure,redShotgunClockType;AIActor instanceActor=new AIActor();UnityEngine.Vector2 instanceFirePoint,instanceAxis=new UnityEngine.Vector2(1,0);
 UnityEngine.GameObject instanceSourceObject;BulletScriptSource instanceSource;BulletScriptSelector redShotgunSelector=new BulletScriptSelector();RedShotgunScriptClock redShotgunClock;
 List<Bullet> instanceBullets=new List<Bullet>();List<bool> instanceEnded=new List<bool>();List<float> instanceClearances=new List<float>();List<UnityEngine.Vector2> instanceFlights=new List<UnityEngine.Vector2>();
 List<RedShotgunVolleyRecord> redShotgunVolleys=new List<RedShotgunVolleyRecord>();
 Dictionary<uint,float> redShotgunReplicaDirection=new Dictionary<uint,float>();
 Dictionary<UnityEngine.Transform,RedShotgunVolleyRecord> redShotgunSources=new Dictionary<UnityEngine.Transform,RedShotgunVolleyRecord>();List<UnityEngine.GameObject> redShotgunSourceObjects=new List<UnityEngine.GameObject>();
 void Log(string text){}void InstanceRefreshWorldIds(){}int RedShotgunLiveBulletCount(){return instanceBullets.Count;}
 float InstanceClearance(RoomHandler room,UnityEngine.Vector2 p,UnityEngine.Vector2 f){return 14f;}
 // g202 (#36): OnRedShotgunBulletSpawned also records the lane measured with the fixture's native raycast
 // (cached per shot direction); the stand-in returns a fixed lane so the capture contract stays observable
 // offline without touching Unity physics.
 float RedShotgunCachedLaneWall(RoomHandler room,UnityEngine.Vector2 origin,UnityEngine.Vector2 direction){return 16f;}
 List<float> redShotgunLaneWalls=new List<float>();
 void OnInstanceBulletSpawned(Bullet b,Projectile p){if(!instanceCaptureArmed)return;instanceBullets.Add(b);instanceEnded.Add(true);instanceClearances.Add(0f);instanceFlights.Add(new UnityEngine.Vector2(1,0));}
'@
$checks=@'
 static int checks,failures;
 static void Check(bool yes,string name){checks++;if(!yes)failures++;Console.WriteLine((yes?"PASS ":"FAIL ")+name);}
 public static int Main(){
  foreach(bool delayed in new[]{false,true}){
   var p=new RealPlayProbe();p.BindRedShotgunBank(p.instanceActor.bulletBank);p.FireRedShotgunVolley(new BulletScriptSelector{delayed=delayed},0);
   Check(p.instanceBullets.Count==(delayed?0:5),"synchronous-or-delayed-before-update-"+delayed);
   BulletScriptSource.Advance();Check(p.instanceBullets.Count==5&&p.redShotgunVolleys[0].count==5&&p.redShotgunVolleys[0].first==0,"real-callback-captures-five-"+delayed);
   Check(p.instanceClearances.TrueForAll(x=>x==14f),"real-clearance-recorded-"+delayed);
   p.UnbindRedShotgunBank(p.instanceActor.bulletBank);p.FireRedShotgunVolley(new BulletScriptSelector(),1);Check(p.instanceBullets.Count==5,"unbound-callback-does-not-capture-"+delayed);
  }
  UnityEngine.Time.realtimeSinceStartup=0;var load=new RealPlayProbe();load.BindRedShotgunBank(load.instanceActor.bulletBank);load.redShotgunSelector.delayed=true;
  var plan=RedShotgunWavePlan.Create("legacy",15);var run=load.RunRedShotgunVolleys(plan,15);
  Check(run.MoveNext(),"deferred-native-first-frame-stays-observing");
  BulletScriptSource.Advance();UnityEngine.Time.realtimeSinceStartup=.02f;Check(run.MoveNext()&&load.instanceBullets.Count==5,"five-observed-but-requested-window-remains");
  UnityEngine.Time.realtimeSinceStartup=15.1f;Check(!run.MoveNext()&&load.redShotgunLoadSeconds>=15,"full-requested-window-not-root-duration");
  var noCapture=new RealPlayProbe();UnityEngine.Time.realtimeSinceStartup=0;var absent=noCapture.RunRedShotgunVolleys(plan,15);absent.MoveNext();UnityEngine.Time.realtimeSinceStartup=21;Check(!absent.MoveNext()&&noCapture.redShotgunScheduleInterrupted,"missing-capture-is-bounded-failure-not-vacuous-drain");
  var pressure=RedShotgunWavePlan.Create("script-overlap",15);Check(pressure.RequestedTotal==320&&pressure.waves==64&&pressure.spacingTicks==6,"pressure-keeps-64-real-five-shot-volleys");
  // g201 (#36): the plan is also the dispatch bound. The measured run fired 606 volleys against this
  // 64-volley/320-bullet plan because nothing stopped wave 64, 65, ...; the bound is now part of the
  // schedule contract that this extracted real code executes.
  Check(pressure.RequestedVolleys==64&&pressure.WaveDue(63,63*pressure.spacingTicks)&&!pressure.WaveDue(64,100000)&&!pressure.WaveDue(65,100000),"pressure-schedule-stops-at-its-own-plan");
  // g202 (#36): the client-side spread judgement is executed here as real extracted code. The grouping
  // basis is the VOLLEY (blocks of five in the host's world-ID order), because the source aim really
  // jitters between volleys -- measured on the authority: 9 distinct centre directions over 64 volleys,
  // 114.174..117.988 degrees -- so a global direction cluster is not a valid grouping and reported a
  // failure that never happened. The feed below varies the centre per volley exactly like that, and the
  // negative controls are the same ones the fixture proves at run time.
  var ids=new List<uint>();var dirs=new Dictionary<uint,float>();var drift=new Dictionary<uint,float>();
  float[] centres={115.31f,116.30f,114.17f};
  System.Action<int,float[]> feed=delegate(int copies,float[] slots){
   ids.Clear();dirs.Clear();drift.Clear();uint id=1;
   for(int c=0;c<copies;c++){float centre=centres[c%3];foreach(float s in slots){ids.Add(id);dirs[id]=centre+s;drift[id]=0f;id++;}}
  };
  float[] original={-12f,-6f,0f,6f,12f};
  feed(1,original);Check(RedShotgunReplicaSpread.Judge(ids,dirs,drift,5).passed,"replica-spread-single-volley-five-slots");
  feed(64,original);Check(RedShotgunReplicaSpread.Judge(ids,dirs,drift,5).passed,"replica-spread-64-jittering-volleys");
  feed(606,original);Check(RedShotgunReplicaSpread.Judge(ids,dirs,drift,5).passed,"replica-spread-606-jittering-volleys");
  feed(3,new float[]{-12f,-6f,0f,6f,13.5f});Check(!RedShotgunReplicaSpread.Judge(ids,dirs,drift,5).passed,"replica-spread-rejects-a-re-aimed-slot");
  feed(3,new float[]{-10f,-6f,0f,6f,12f});Check(!RedShotgunReplicaSpread.Judge(ids,dirs,drift,5).passed,"replica-spread-rejects-a-changed-spread");
  feed(3,new float[]{-12f,-6f,0f,6f});Check(!RedShotgunReplicaSpread.Judge(ids,dirs,drift,5).passed,"replica-spread-rejects-a-missing-slot");
  // The two controls that decide whether the judgement can go red at all: a volley re-aimed at one point,
  // and a replica turned while it flies.
  feed(3,original);for(int i=6;i<=10;i++)dirs[(uint)i]=centres[1];Check(!RedShotgunReplicaSpread.Judge(ids,dirs,drift,5).passed,"replica-spread-rejects-a-volley-re-aimed-at-one-point");
  feed(3,original);drift[3u]=RedShotgunReplicaSpread.AngleTolerance+2f;Check(!RedShotgunReplicaSpread.Judge(ids,dirs,drift,5).passed,"replica-spread-rejects-a-replica-turned-in-flight");
  Console.WriteLine("RED-SHOTGUN-CAPTURE checks="+checks+" failures="+failures);return failures==0?0:1;
 }
}
'@
$null=New-Item -ItemType Directory -Path $Out
$file=Join-Path $Out 'CaptureProbe.cs';$exe=Join-Path $Out 'CaptureProbe.exe'
[IO.File]::WriteAllText($file,$prefix+"`n"+$harness+($methods -join "`n")+"`n"+$checks+"`n"+$plan)
try{
 & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -noconfig -codepage:65001 -langversion:5 -target:exe "-out:$exe" -r:System.dll $file 2>&1 | Tee-Object -FilePath (Join-Path $Out 'compile-raw.txt')
 if($LASTEXITCODE -ne 0){throw 'Capture development harness compile failed'}
 & $exe 2>&1|Tee-Object -FilePath (Join-Path $Out 'test-raw.txt')
 $exit=$LASTEXITCODE
 $stable=(Get-FileHash $sourcePath).Hash -ceq $hash
 [pscustomobject]@{exit=$exit;sourceStable=$stable;sourceSha256=$hash;boundary='real extracted callback/dispatcher with engine stand-ins, not native';gameLaunched=$false}|ConvertTo-Json|Set-Content (Join-Path $Out 'result.json')
 if($exit -ne 0 -or -not $stable){throw 'Capture development regression failed'}
}finally{
 $generated=@($file,$exe)|Where-Object {Test-Path -LiteralPath $_ -PathType Leaf}
 $bytes=[long](($generated|Get-Item|Measure-Object Length -Sum).Sum)
 foreach($path in $generated){if((Get-Item $path).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Generated output reparse'};Remove-Item -LiteralPath $path -Force}
 "CLEANUP generatedBytes=$bytes -> 0"|Tee-Object -FilePath (Join-Path $Out 'cleanup.txt')
}
