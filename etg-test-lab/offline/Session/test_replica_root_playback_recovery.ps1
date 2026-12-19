param([switch]$ProjectionOnly)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$sources = @(Get-EtgmSourceFile (Join-Path $repo 'src'))
function Replica-Source([string]$Name) {
    $hits = @($sources | Where-Object Name -ieq "EtgMultiplayer$Name.cs")
    if ($hits.Count -ne 1) { throw "Expected one replica source '$Name'; found $($hits.Count)" }
    $hits[0].FullName
}
$playbackFile = Replica-Source 'ModReplicaPlayback'
$playback = [IO.File]::ReadAllText($playbackFile)
$index = New-TestInputIndex -SourceFiles @($playbackFile)
$syntax = @($index.Compilation.SyntaxTrees)[0].GetRoot()
$flow = @($syntax.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ReplicaPlaybackFlow'
})
if ($flow.Count -ne 1) { throw 'Missing or ambiguous replica playback flow' }
$methods = @($flow[0].Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ApplyEnemyBodyFrame'
})
$fixtureFields = 'ReplicaFrameDriftMax','ReplicaFrameNudgeSeconds','replicaAnimatorLookups','replicaAnimatorEnabled','replicaFrameNudges'
$fields = @($flow[0].Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -cin $fixtureFields }).Count
})
$actualFields = ($fields.Declaration.Variables.Identifier.ValueText | Sort-Object -CaseSensitive) -join ' '
$expectedFields = ($fixtureFields | Sort-Object -CaseSensitive) -join ' '
if ($actualFields -cne $expectedFields) { throw 'Missing or ambiguous body-frame constants or counters' }
$limits = ($fields | ForEach-Object ToString) -join [Environment]::NewLine
$state=[regex]::Matches($playback,'(?ms)^        private sealed class ReplicaTimingState\b.*?^        }')
$ref=[regex]::Matches($playback,'(?m)^        private readonly ReplicaTimingState replicaTimingState = new ReplicaTimingState\(\);')
if ($state.Count -ne 1 -or $ref.Count -ne 1) { throw 'Replica timing holder missing or ambiguous' }
# Other timing counters are intentionally not written by this body-frame slice.
$limits += [Environment]::NewLine + '#pragma warning disable 0649' + [Environment]::NewLine +
    $state[0].Value + [Environment]::NewLine + '#pragma warning restore 0649' + [Environment]::NewLine + $ref[0].Value
if ($methods.Count -ne 1 -or $methods[0].Modifiers.ValueText -cnotcontains 'internal') { throw 'Missing or ambiguous production body-frame flow method' }
$method = $methods[0].ToString()
$code=@'
using System;
using System.Collections.Generic;
using UnityEngine;
using W = tk2dSpriteAnimationClip.WrapMode;
using EtgMultiplayer;
using EtgMultiplayerPlugin = global::Probe;
namespace UnityEngine {
 public class GameObject : Obj {}
 public static class Mathf {
    public static float Min(float a,float b){return Math.Min(a,b);}
    public static int Clamp(int n,int a,int b){return Math.Max(a,Math.Min(b,n));}
 }
 public static class Time {public static float unscaledTime;}
}
public class GameManager {public const float INVARIANT_DELTA_TIME=.02f;}
public class BraveTime {public const float DeltaTime=.01f;}
public class SpriteOutlineManager {public static bool HasOutline(object s){return false;}}
public class CompanionAdmission {public static bool ActorIsCompanion(AIActor a){return a.companion;}}
public class Obj {public bool activeInHierarchy=true;}
public class VFXPool {
 readonly GameObject[] effects;
 public VFXPool(params GameObject[] effects){this.effects=effects;}
 public void ForEach(Action<GameObject> visit){foreach(GameObject effect in effects)visit(effect);}
}
public class AIActor {
 public Obj gameObject=new Obj();
 public bool companion,IsBlackPhantom,procedurallyOutlined,IsBoss,HasHealthBar;
 public AIActor healthHaver,BlackPhantomProperties;
 public float LocalTimeScaleMultiplier=1;
 public tk2dBaseSprite sprite=new tk2dBaseSprite();
 public void SetOutlines(bool b){}
 public int GetInstanceID(){return 1;}
 public T GetComponent<T>(){return default(T);}
 public T GetComponentInChildren<T>(){return default(T);}
}
public class tk2dBaseSprite {
 public Obj gameObject;
 public int spriteId;
 public tk2dSpriteCollectionData Collection;
 public void SetSprite(tk2dSpriteCollectionData c,int i){Collection=c;spriteId=i;}
}
public class tk2dSpriteCollectionData { public int[] spriteDefinitions=new int[1]; }
public class tk2dSpriteAnimationFrame {
 public enum OutlineModifier {None,TurnOn,TurnOff}
 public OutlineModifier eventOutline;
 public bool triggerEvent;
 public int spriteId;
 public tk2dSpriteCollectionData spriteCollection=new tk2dSpriteCollectionData();
}
public class tk2dSpriteAnimationClip {
 public enum WrapMode {Loop,RandomLoop,LoopSection,LoopFidget,PingPong,Once,Single,RandomFrame}
 public W wrapMode;
 public int loopStart;
 public float fps=10;
 public tk2dSpriteAnimationFrame[] frames;
}
public class tk2dSpriteAnimator {
 public Obj gameObject;
 public AIActor aiActor;
 public bool enabled,Playing,Paused,MuteAudio,playAutomatically=true,alwaysUpdateOffscreen,
    maximumDeltaOneFrame,ignoreTimeScale,deferNextStartClip;
 public static bool g_Paused;
 public Action<tk2dSpriteAnimator,tk2dSpriteAnimationClip> OnPlayAnimationCalled,AnimationCompleted;
 public Action<tk2dSpriteAnimator,tk2dSpriteAnimationClip,int> AnimationEventTriggered;
 public tk2dSpriteAnimator Library;
 public tk2dSpriteAnimationClip CurrentClip;
 public tk2dSpriteAnimationClip[] clips;
 public int plays,seeks,resumes,events;
 public float clipTime,OverrideTimeScale;
 public int CurrentFrame {get{if(CurrentClip.wrapMode==W.RandomFrame)throw new Exception();return (int)clipTime;}}
 float fps;
 public float ClipFps {get{return fps;} set{fps=value>0?value:CurrentClip.fps;}}
 public void Stop(){Playing=false;}
 public void Pause(){Paused=true;}
 public void Resume(){resumes++;Paused=false;}
 public void Play(tk2dSpriteAnimationClip c,float t,float f,bool silent=false){
    plays++; if(!silent || !alwaysUpdateOffscreen || !MuteAudio)events++;
    CurrentClip=c;ClipFps=f;Playing=c.wrapMode!=W.Single && c.wrapMode!=W.RandomFrame;
 }
 void Display(int i){
    var frame=CurrentClip.frames[i];
    aiActor.sprite.SetSprite(frame.spriteCollection,frame.spriteId);
 }
 public void SetFrame(int i,bool fire){seeks++;if(fire)events++;Display(i);}
 // Native tk2dSpriteAnimator: LateUpdate still dispatches UpdateAnimation(0).
 // Its PingPong branch reflects the period, not the phase used by CurrentFrame.
 public void LateUpdate(){
    float dt;
    if(!ReplicaRootPlayback.TryGetDeltaTime(this,out dt))throw new Exception("unowned animator");
    UpdateAnimation(dt);
 }
 void UpdateAnimation(float dt){
    if(!Playing||Paused||g_Paused)return;
    clipTime+=dt*ClipFps;
    if(CurrentClip.wrapMode!=W.PingPong)return;
    int n=CurrentClip.frames.Length;
    int frame=n>1?2*n-2:0;
    if(frame>=n)frame=2*n-2-frame;
    Display(frame);
 }
}
public class EnemyState {
 public AIActor actor=new AIActor();
 public tk2dSpriteAnimator animator=new tk2dSpriteAnimator();
 public EnemyState replica;
 internal ReplicaRootPlayback rootPlayback;
 public bool clientTerminal,inactive,bodyFrameRewound,visible;
 public float lastPacket,rootTimeScale=1,clipFps,replicaFrameNudgeAt;
 public byte frameIndex,clipIndex;
 public string guid;
}
class Probe {
  int meduziRootCalls;
  internal bool ReplicaApplyMeduzi(int id,EnemyState s,tk2dSpriteAnimator a,tk2dSpriteAnimationClip c){meduziRootCalls++;return true;}
  internal void ReplicaLog(string s){}
  internal readonly HashSet<int> ReplicaEnemyBodyDiagReported=new HashSet<int>();
  sealed class ReplicaPlaybackFlow {
   __LIMITS__
   __METHOD__
  }
  readonly ReplicaPlaybackFlow playback=new ReplicaPlaybackFlow();
  EnemyState s;
 tk2dSpriteAnimator a;
 tk2dSpriteAnimationClip c;
 static void Check(bool b,string why){if(!b)throw new Exception(why);}
 void Tick(int n=1){while(n-->0)playback.ApplyEnemyBodyFrame(this,1,s,s.actor.sprite);}
 void Init(W w=W.Loop,int n=14){
    s=new EnemyState();s.replica=s;s.actor.healthHaver=s.actor;
    a=s.animator;a.aiActor=s.actor;a.Library=a;
    a.gameObject=s.actor.sprite.gameObject=s.actor.gameObject;
    c=new tk2dSpriteAnimationClip{wrapMode=w,frames=new tk2dSpriteAnimationFrame[n]};
    var collection=new tk2dSpriteCollectionData{spriteDefinitions=new int[n]};
    for(int i=0;i<n;i++)c.frames[i]=new tk2dSpriteAnimationFrame{spriteCollection=collection,spriteId=i};
    a.clips=new[]{c};a.CurrentClip=c;a.ClipFps=0;
 }
 static bool Dirty(float f,float p,float t,float u){
    return EnemySnapWire.ShouldMarkDirty(true,0,0,1,false,false,0,0,0,0,1,0,0,0,0,0,0,0,f,p,t,u,new EnemyGunPose(),new EnemyGunPose());
 }
 static void Wire(float f){
    byte[] b=new byte[26];
    int end=EnemySnapWire.WriteRecord(b,0,1,0,0,0,0,0,255,0,new EnemyGunPose(),0,f,1);
    int off=0;ushort id;short x,y;byte flags,cl,fr,sh;float h,r,t;bool beam,v,u;EnemyGunPose gun;
    Check(EnemySnapWire.TryReadRecord(b,end,ref off,out id,out x,out y,out flags,out cl,out fr,out sh,
        out h,out gun,out beam,out r,out t,out v,out u)&&v&&r==f&&off==end&&end==(f==0?10:14),"wire");
    bool freeze=f>0 && f<=.001f;
    Check(Dirty(f,0,1,1)==freeze && Dirty(0,f,1,1)==freeze,"fps transition");
 }
 void FrozenPingPong(bool startFrozen){
    Init(W.PingPong,2);
    if(!startFrozen)Tick();
    s.frameIndex=1;
    if(startFrozen)s.clipFps=.001f;else s.rootTimeScale=0;
    Tick();
    int seeks=a.seeks;
    Check(a.CurrentFrame==1&&s.actor.sprite.spriteId==1,"PingPong seek");
    for(int i=0;i<100;i++){
        a.LateUpdate();
        Check(a.CurrentFrame==1&&s.actor.sprite.spriteId==1,"PingPong frozen LateUpdate");
        Tick();
    }
    Check(a.plays==1&&a.seeks==seeks&&a.events==0,"PingPong stable hold");
    s.rootTimeScale=1;s.clipFps=0;Tick();
    Check(a.Playing&&!a.Paused&&a.plays==1&&a.seeks==seeks,"PingPong thaw");
    // Negative control: confirm the native quirk is observable without a pause.
    s.rootPlayback.timeScale=0;
    a.LateUpdate();
    Check(a.CurrentFrame==1&&s.actor.sprite.spriteId==0,"native zero-delta reflection");
    s.rootPlayback.timeScale=1;s.rootTimeScale=0;Tick();
    s.rootPlayback.Restore();
    Check(!a.Paused,"freeze pause cleanup");
 }
 void StoppedOnce(){
    Init(W.Once,14);s.frameIndex=5;Tick();
    a.clipTime=13;a.SetFrame(13,false);a.Stop();
    s.rootTimeScale=0;Tick(100);
    Check(a.CurrentFrame==5&&s.actor.sprite.spriteId==5,"Once delayed freeze");
    Check(!s.bodyFrameRewound&&!a.Playing&&a.plays==1,"Once invented rewind");
    s.rootTimeScale=1;Tick(100);
    Check(!a.Playing&&a.plays==1&&a.resumes==0,"stopped Once thaw replay");
    int seeks=a.seeks;
    for(byte frame=6;frame<=13;frame++){
        s.frameIndex=frame;Tick();
        Check(a.CurrentFrame==frame&&s.actor.sprite.spriteId==frame,"stopped Once host advance");
    }
    Tick(5000);long start=GC.GetAllocatedBytesForCurrentThread();
    Tick(100000);long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
    Check(!a.Playing&&a.plays==1&&a.resumes==0&&a.events==0&&a.seeks==seeks+8,"stopped Once hold");
    Console.WriteLine("Stopped Once 100000 ticks: {0} B",bytes);Check(bytes==0,"Once alloc");
    s.rootTimeScale=0;Tick();s.frameIndex=2;s.bodyFrameRewound=true;Tick(100);
    Check(!a.Playing&&a.plays==1&&s.bodyFrameRewound,"lost frozen host rewind");
    s.rootTimeScale=1;Tick(100);
    Check(a.Playing&&a.plays==2&&a.CurrentFrame==2&&!s.bodyFrameRewound,"Once real rewind");
    s.rootPlayback.Restore();
 }
 void Run(){
    foreach(float f in new[]{0f,.00001f,.0001f,.001f,.00101f})Wire(f);
    Check(Dirty(.001f,.00101f,1,1)&&Dirty(.00101f,.001f,1,1)
        &&Dirty(0,0,0,.0001f)&&Dirty(0,0,.0001f,0),"threshold crossings");
    foreach(W w in Enum.GetValues(typeof(W)))
    foreach(int n in new[]{1,2,6,12,13,14})
    for(int state=0;state<4;state++){
        Init(w,n); Tick();
        a.Playing=(state&1)!=0; a.Paused=(state&2)!=0;
        bool loop=n>1 && (int)w<(int)W.Once;
        int starts=loop&&!a.Playing?2:1;
        int wakes=a.Paused&&(loop||(n>1&&w==W.Once&&a.Playing))?1:0;
        Tick(100);s.visible=true;Tick(100);
        Check(a.plays==starts&&a.seeks==starts&&a.resumes==wakes&&a.events==0,"idempotency "+w);
        s.rootPlayback.Restore();
    }
    Init();s.frameIndex=255;Tick();s.frameIndex=0;s.clipIndex=1;Tick();s.clipIndex=0;
    s.lastPacket=-99;Tick();s.lastPacket=0;s.clientTerminal=true;Tick();s.clientTerminal=false;
    a.gameObject.activeInHierarchy=false;Tick();Check(!a.enabled&&a.plays==0,"inactive");
    a.gameObject.activeInHierarchy=true;Tick();Check(a.plays==1&&a.alwaysUpdateOffscreen,"wake");
    a.Stop();a.Pause();a.ignoreTimeScale=true;float dt;
    tk2dSpriteAnimator.g_Paused=true;Tick(100);tk2dSpriteAnimator.g_Paused=false;
    s.rootTimeScale=0;Tick(100);
    Check(ReplicaRootPlayback.TryGetDeltaTime(a,out dt)&&dt==0&&a.seeks==2,"time stop");
    Check(!ReplicaRootPlayback.TryGetDeltaTime(new tk2dSpriteAnimator{aiActor=s.actor},out dt),"sibling");
    s.rootTimeScale=1;s.clipFps=.00001f;Tick(100);s.clipFps=.001f;Tick(100);
    Check(ReplicaRootPlayback.TryGetDeltaTime(a,out dt)&&dt==0&&a.plays==1&&a.resumes==0&&a.seeks==2,"hold");
    s.clipFps=.00101f;Tick(100);
    Check(a.plays==2&&a.resumes==1&&ReplicaRootPlayback.TryGetDeltaTime(a,out dt)&&dt>0,"thaw");
    s.clipFps=0;c.fps=.001f;Tick();Check(ReplicaRootPlayback.TryGetDeltaTime(a,out dt)&&dt==0,"authored");
    c.fps=10;Tick();int seeks=a.seeks;
    s.frameIndex=7;Time.unscaledTime=.499f;Tick();s.frameIndex=6;Time.unscaledTime=.5f;Tick();
    Check(a.seeks==seeks,"drift guard");s.frameIndex=7;Tick();Check(a.seeks==seeks+1,"drift nudge");
    var old=s.rootPlayback;old.Restore();old.Restore();
    Check(!a.alwaysUpdateOffscreen&&!a.MuteAudio&&a.playAutomatically,"restore");
    int callbacks=0;a.AnimationCompleted=delegate{callbacks++;};a.AnimationEventTriggered=delegate{callbacks++;};
    a.OnPlayAnimationCalled=delegate{callbacks++;};s.rootPlayback=null;Tick();old.Restore();
    Check(ReplicaRootPlayback.TryGetDeltaTime(a,out dt),"rebind");s.rootPlayback.Restore();s.rootPlayback.Restore();
    a.AnimationCompleted(a,c);a.AnimationEventTriggered(a,c,0);a.OnPlayAnimationCalled(a,c);
    Check(callbacks==3,"callbacks");
    Init(W.Once);s.frameIndex=13;Tick();a.Stop();Tick(100);Check(a.plays==1&&a.seeks==1,"terminal");
    s.frameIndex=0;s.bodyFrameRewound=true;Tick(100);Check(a.plays==2&&a.seeks==2,"rewound");
    Check(MeduziMuzzle.LiveVfxCount(null)==0 && MeduziMuzzle.LiveVfxCount(new VFXPool(null,
        new GameObject{activeInHierarchy=false}))==0 && MeduziMuzzle.LiveVfxCount(new VFXPool(null,
        new GameObject(),new GameObject{activeInHierarchy=false},new GameObject()))==2,"Meduzi live VFX");
    Init();s.actor.HasHealthBar=true;Tick();s.actor.HasHealthBar=false;
    s.guid="c367f00240a64d5d9f3c26484dc35833";Tick();
    s.guid=null;s.actor.companion=true;Tick();s.actor.companion=false;s.replica=null;Tick();
    Check(a.plays==0&&a.seeks==0&&s.rootPlayback==null&&!ReplicaRootPlayback.TryGetDeltaTime(a,out dt),"special");
    Check(meduziRootCalls==1,"Meduzi GUID routing");
    StoppedOnce();
    FrozenPingPong(false);FrozenPingPong(true);
    Console.WriteLine("PASS stopped Once thaw and frozen PingPong LateUpdate");
    Init();Tick(5000);long start=GC.GetAllocatedBytesForCurrentThread();
    Tick(100000);long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
    Console.WriteLine("Healthy 100000 ticks: {0} B",bytes);Check(bytes==0,"alloc");
    Console.WriteLine("PASS replica root recovery");
 }
 static void Main(){new Probe().Run();}
}
'@
$code = $code.Replace('__LIMITS__',$limits).Replace('__METHOD__',$method)
if ($ProjectionOnly) { return $code }
. (Join-Path $PSScriptRoot '../Gameplay/helpers/TrackFixtureHarness.ps1') -HarnessOnly
$files='ReplicaRootPlayback','EnemyChildPlayback','EnemySnapWire','EnemyGunPoseWire','ProjectileWire','MeduziMuzzle' |
    ForEach-Object { Replica-Source $_ }
Invoke-P2Fixture $code $files 'Probe' -WarningsAreErrors
