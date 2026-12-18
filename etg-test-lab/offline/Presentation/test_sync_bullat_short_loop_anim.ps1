#requires -Version 7.0
# Exercise the production body-frame driver and root with the existing tk2d doubles, in memory only.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile $src)
function Source([string]$unit) {
    $hits = $sourceFiles.Where({ $_.Name -ceq "EtgMultiplayer$unit.cs" })
    if ($hits.Count -ne 1) { throw "Expected one source for $unit, found $($hits.Count)" }
    [IO.File]::ReadAllText($hits[0].FullName)
}
$body = Source ModReplicaPlayback
$methods = [regex]::Matches($body, '(?ms)^        internal void ApplyEnemyBodyFrame\(.*?^        }')
$limits = [regex]::Matches($body, 'private const (?:int|float) ReplicaFrame\w+ = [^;]+;')
if ($methods.Count -ne 1 -or $limits.Count -ne 2) { throw 'Body driver/thresholds not found' }

# Read just the C# fixture literal, never invoke the other runner or its tests.
$fixture = Join-Path $PSScriptRoot '../Session/test_replica_root_playback_recovery.ps1'
$ast = [Management.Automation.Language.Parser]::ParseFile($fixture, [ref]$null, [ref]$null)
$literal = $ast.Find({ param($node)
    $node -is [Management.Automation.Language.StringConstantExpressionAst] -and
    $node.Value.Contains('__LIMITS__') -and $node.Value.Contains('__METHOD__')
}, $false).Value
$probe = $literal.Substring(0, $literal.IndexOf(' static bool Dirty('))
$probe = $probe.Replace('class Probe {','public class Probe {').Replace('const float DeltaTime','static float DeltaTime')
# Model native same-clip Play(0) and previousFrame suppression in SetFrameInternal.
$probe = $probe.Replace('plays++; if(!silent', 'if(Playing && CurrentClip==c && t==0f)return; plays++; if(!silent')
$probe = $probe.Replace('public int plays,', 'public int previous=-1; public int plays,')
$probe = $probe.Replace('if(fire)events++;Display(i);','if(fire)events++;if(previous!=i)Display(i);previous=i;')
if (!$probe.Contains('previous!=i') -or !$probe.Contains('t==0f)return;')) { throw 'tk2d fixture changed' }
$timing = [regex]::Match($body,'(?ms)^        private sealed class ReplicaTimingState\b.*?^        }').Value
$timingRef = [regex]::Match($body,'(?m)^        private readonly ReplicaTimingState replicaTimingState[^;]+;').Value
if(!$timing -or !$timingRef){throw 'Missing production timing owner'}
# The production routine takes the host port; only its engine/log endpoints use the existing fixture.
$method = $methods[0].Value.Replace('EtgMultiplayerPlugin host','Probe host').Replace('internal void ApplyEnemyBodyFrame','private void ApplyEnemyBodyFrame')
$method = $method.Replace('host.ReplicaApplyMeduzi','host.ApplyMeduziRootFrame').Replace('host.ReplicaEnemyBodyDiagReported','host.enemyBodyDiagReported').Replace('host.ReplicaLog','host.LogBoth')
$probe = $probe.Replace('ApplyEnemyBodyFrame(1,s,s.actor.sprite)','ApplyEnemyBodyFrame(this,1,s,s.actor.sprite)').Replace('__LIMITS__',(($limits.Value -join ' ') + $timing + $timingRef)).Replace('__METHOD__',$method)

$code = @(
    $probe
@'
 int checks;
 void Expect(bool ok,string reason){Check(ok,reason);checks++;}
 void Step(int count=1){while(count-->0){Time.unscaledTime+=.01f;Tick();}}
 void Start(int n,W mode=W.Loop){
    Init(mode,n);s.visible=true;Step();
    Expect(a.Playing&&a.seeks==1&&a.plays==1,"start");
 }
 void Reentry(int n){
    Init(W.Loop,n);s.frameIndex=255;Step();
    Expect(a.plays==0,"no guessed clip");
    a.enabled=true;s.frameIndex=1;Step();s.visible=true;s.frameIndex=(byte)(n-1);Step();
    Expect(a.CurrentFrame==n-1&&s.actor.sprite.spriteId==n-1,"hidden to visible");
    s.visible=false;Step();s.visible=true;s.frameIndex=255;int seeks=a.seeks;Step(80);
    Expect(a.seeks==seeks,"255 must keep the current image");
    s.frameIndex=2;Step();
    Expect(a.CurrentFrame==2&&s.actor.sprite.spriteId==2,"valid frame immediately after 255");
    s.rootPlayback.ObserveVisibility(false);
    s.actor.sprite.spriteId=0; // tk2d previousFrame already equals the requested frame.
    s.rootPlayback.ObserveVisibility(true);Step();
    Expect(s.actor.sprite.spriteId==2&&a.plays==1,"camera re-entry repairs cached sprite");
    a.gameObject.activeInHierarchy=false;Step();s.frameIndex=3;a.gameObject.activeInHierarchy=true;Step();
    Expect(a.CurrentFrame==3&&s.actor.sprite.spriteId==3,"hierarchy wake");
    a.enabled=false;s.frameIndex=0;Step();
    Expect(a.enabled&&a.CurrentFrame==0&&s.actor.sprite.spriteId==0,"animator wake");
    s.rootPlayback.Restore();
 }
 void Stalls(int n){
    Start(n);
    for(int i=0;i<40;i++){s.frameIndex=(byte)(1+(i/10)%(n-1));Step();}
    Expect(a.plays==1,"no early replay");
    s.frameIndex=0;Step(16);
    Expect(a.plays==2&&a.Playing&&a.events==0,"stuck head even when moving host wraps back");
    s.rootPlayback.Restore();
    Start(n);Step(180);
    Expect(a.plays==1&&a.seeks==1,"no replay without authority movement");
    s.frameIndex=1;Step();
    a.clipTime=a.previous=s.actor.sprite.spriteId=1;Step(80);
    Expect(a.plays==1&&a.seeks==1,"a quiet period is not stall credit on the first changed sample");
    s.rootPlayback.Restore();
    Start(n);
    for(int i=0;i<160 && a.seeks==1;i++){
        int f=1+(i/10)%(n-1);
        a.clipTime=a.previous=s.frameIndex=(byte)f; // head and host agree, sprite stays on zero
        Step();
    }
    Expect(a.seeks==2&&a.plays==1&&s.actor.sprite.spriteId==s.frameIndex,"texture stalled");
    s.rootPlayback.Restore();
    Start(n);long nudges=replicaFrameNudges;
    for(int i=0;i<1000;i++){
        int f=(i/10)%n;
        a.clipTime=a.previous=s.actor.sprite.spriteId=f;
        s.frameIndex=(byte)((f+1)%n);Step();
    }
    Expect(a.CurrentFrame!=s.frameIndex&&a.seeks==1&&a.plays==1&&replicaFrameNudges==nudges,
        "healthy persistent one-frame lag must not seek or replay");
    s.rootPlayback.Restore();
    Start(n);
    for(int i=0;i<1000;i++){
        int f=(i/10)%n;
        a.clipTime=a.previous=s.actor.sprite.spriteId=f;
        s.frameIndex=(byte)((i%10<3 ? f+n-1 : f)%n);Step();
    }
    Expect(a.seeks==1&&a.plays==1&&a.events==0,"healthy sampled motion / jitter");
    s.rootPlayback.Restore();
 }
 void PingPong(){
    Start(2,W.PingPong);
    s.frameIndex=1;Step();a.LateUpdate();
    Expect(a.Playing&&a.Paused&&a.CurrentFrame==1&&s.actor.sprite.spriteId==1,"frame 1 survives LateUpdate");
    int seeks=a.seeks;
    for(int i=0;i<100;i++){Step();a.LateUpdate();}
    Expect(a.seeks==seeks&&a.plays==1&&a.events==0&&s.actor.sprite.spriteId==1,"no repeated seek on hold");
    a.Resume();a.LateUpdate();
    Expect(s.actor.sprite.spriteId==0,"native negative control: unpaused fold");
    Step();a.LateUpdate();
    Expect(a.Paused&&s.actor.sprite.spriteId==1,"reassert writer and repair previousFrame hit");
    s.rootTimeScale=0;s.frameIndex=0;Step();a.LateUpdate();
    Expect(a.Paused&&s.actor.sprite.spriteId==0,"freeze entry");
    s.frameIndex=1;Step();a.LateUpdate();
    Expect(s.actor.sprite.spriteId==0,"frozen ignores later samples");
    s.rootTimeScale=1;Step();a.LateUpdate();
    Expect(a.Paused&&a.CurrentFrame==1&&s.actor.sprite.spriteId==1,"visible thaw remains single-writer");
    for(int i=0;i<10000;i++){s.frameIndex=(byte)(i&1);Step();a.LateUpdate();}
    long before=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<100000;i++){s.frameIndex=(byte)(i&1);Step();a.LateUpdate();}
    long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
    Console.WriteLine("Visible PingPong 100000 Update/LateUpdate pairs: {0} B",bytes);
    Expect(bytes==0&&a.events==0&&a.plays==1&&s.actor.sprite.spriteId==1,"allocation or frame ownership");
    var longLoop=new tk2dSpriteAnimationClip{wrapMode=W.Loop,frames=new tk2dSpriteAnimationFrame[16]};
    for(int i=0;i<longLoop.frames.Length;i++)longLoop.frames[i]=c.frames[i%2];
    a.clips=new[]{c,longLoop};s.clipIndex=1;Step();a.LateUpdate();
    Expect(!a.Paused&&a.clipTime>1f&&a.CurrentClip==longLoop,"normal long loop resumes native playback");
    s.clipIndex=0;Step();a.LateUpdate();s.rootPlayback.Restore();
    Expect(!a.Paused&&s.actor.sprite.spriteId==1,"release on teardown");
 }
 void Holds(){
    Start(6);s.rootTimeScale=0;s.frameIndex=2;Step();
    int seeks=a.seeks;
    s.visible=false;Step();s.visible=true;s.frameIndex=3;Step(200);
    s.rootTimeScale=1;s.clipFps=.001f;Step(200);
    Expect(a.seeks==seeks&&a.plays==1&&a.CurrentFrame==2,"freeze + wake + low fps");
    tk2dSpriteAnimator.g_Paused=true;s.clipFps=0;Step(200);
    tk2dSpriteAnimator.g_Paused=false;BraveTime.DeltaTime=0;Step(200);
    Expect(a.seeks==seeks&&a.plays==1,"global pause / stopped clock");
    BraveTime.DeltaTime=.01f;Step();
    Expect(a.CurrentFrame==3&&a.seeks==seeks+1&&a.plays==1,"deferred wake after thaw");
    s.clipFps=.00101f;s.frameIndex=4;Step(300);
    s.clipFps=0;s.rootTimeScale=.0001f;Step(300);
    Expect(a.seeks==seeks+1&&a.plays==1,"slow movement is not a stall");
    s.rootPlayback.Restore();
    Start(2);
    for(int i=0;i<130 && a.seeks==1;i++){
        a.clipTime=a.previous=s.frameIndex=(byte)((i/10)%2);Step();
    }
    Expect(a.plays==1&&a.seeks==2&&s.actor.sprite.spriteId==1,"alternating stale sprite");
    s.rootPlayback.Restore();
    Start(6,W.Once);a.Stop();s.frameIndex=3;Step(200);
    Expect(!a.Playing&&a.plays==1&&a.CurrentFrame==3,"Once waits for host rewind");
    s.rootPlayback.Restore();
    Start(6,W.LoopFidget);Step(200);Expect(a.plays==1&&a.seeks==1,"authored fidget hold");
    s.rootPlayback.Restore();
 }
 public static string Verify(){
    var test=new Probe();
    test.PingPong();test.Stalls(2);
    foreach(int n in new[]{4,6,8,13,16}){test.Reentry(n);test.Stalls(n);}
    test.Holds();
    return "BULLAT_SHORT_LOOP PASS checks="+test.checks+" failures=0 C#5 in-memory, native=false";
 }
}
'@
    foreach ($unit in 'ReplicaRootPlayback','EnemyChildPlayback','MeduziMuzzle') {
        (Source $unit) -replace '(?m)^using [^;]+;', ''
    }
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[Probe]::Verify()
