#requires -Version 7.0
# Compile the real C3 mirror, wire codec and plugin adapter with memory-only Unity objects.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$o=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit($file) {
    $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root "src/$file")), $o)
    if (@($t.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "$file parse" }
    $t.GetRoot().Members.Members
}
$core=Unit 'Presentation/EtgMultiplayerEnemySubParts.cs'
if ($core.Identifier.Text -cne 'EnemySubParts' -or $core.Modifiers.ToString() -cne 'internal sealed') { throw 'Expected standalone mirror' }
$plugin=@((Unit 'World/EtgMultiplayerNativeEnemyObstacles.cs') | Where-Object {
    $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' -and $_.Members.Identifier.Text -ccontains 'EnemySubPartsPort'
})
if ($plugin.Count -ne 1) { throw 'Expected one EnemySubParts adapter owner' }
$plugin=$plugin[0]
$adapter=@($plugin.Members | Where-Object {
    $_.Identifier.Text -cin @('EnemySubPartsState','EnemySubPartsPort','SubParts','BroadcastEnemySubParts','HandleEnemySubParts','TickEnemySubParts','ClearEnemySubPartsState','HideTerminalMuleShadow') -or
    (@($_.Declaration.Variables)[0]).Identifier.Text -cmatch '^(enemySubParts|partsState)' 
} | ForEach-Object ToString)
$wire=Unit 'Networking/EtgMultiplayerEnemySubPartsWire.cs'
$binary=Unit 'Networking/EtgMultiplayerProjectileWire.cs'
$bits=$binary.Members | Where-Object { $_.Identifier.Text -cin @('FloatBits','WriteUInt16','WriteUInt32','WriteSingle','ReadSingle','ReadUInt32') } | ForEach-Object ToString
$hash=(Unit 'Networking/EtgMultiplayerBossChildrenWire.cs').Members | Where-Object { $_.Identifier.Text -ceq 'Key' }
$seq=(Unit 'Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs').Members | Where-Object { $_.Identifier.Text -ceq 'IsEnemySampleNewer' }
$protocol=(Unit 'Networking/EtgMultiplayerProtocol.cs') | Where-Object { $_.Identifier.Text -ceq 'WireProtocol' }
$constants=$protocol.Members | Where-Object { $_.Declaration.Variables.Identifier.Text -cin @('Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload','CompatibilityRevision') } | ForEach-Object ToString
$fixture=@'
namespace UnityEngine {
 public struct Vector3 { public float x,y,z; }
 public struct Quaternion { public static Quaternion Euler(float x,float y,float z){return new Quaternion();} }
 public class GameObject { public bool activeInHierarchy=true; public Transform transform; public Renderer renderer=new Renderer(); public T GetComponent<T>() where T:class { return renderer as T; } }
 public class Transform { public string name; public GameObject gameObject; public Transform parent; public Vector3 localPosition,localEulerAngles,localScale; public Quaternion localRotation; public object component;
 public Transform Find(string name){return null;} public T[] GetComponentsInChildren<T>(bool active){return new T[0];} public T GetComponent<T>() where T:class{return component as T;} }
 public class Renderer {public bool enabled=true;}
 public static class Time {public static float unscaledTime,unscaledDeltaTime;}
 public static class Mathf {public static int Clamp(int n,int a,int b){return Math.Max(a,Math.Min(b,n));} public static int Abs(int n){return Math.Abs(n);} }
}
namespace EtgMultiplayer {
 public class AIActor {public Transform transform=new Transform(); public GameObject ShadowObject; public T GetComponent<T>() where T:class{return null;}}
 public class AIAnimator {public tk2dSpriteAnimator spriteAnimator;}
 public class BulletKingToadieController {public tk2dSpriteAnimator scepterAnimator;}
 public class tk2dBaseSprite {public int spriteId; public GameObject gameObject; public Renderer renderer; public void SetSprite(int i){spriteId=i;}}
 public class tk2dSpriteAnimator {public Transform transform; public tk2dBaseSprite sprite; public int CurrentFrame; public float ClipFps; public bool enabled,Playing; public tk2dSpriteAnimationClip CurrentClip; public Lib Library; public void Play(tk2dSpriteAnimationClip c,float t,float f,bool force=false){CurrentClip=c;Playing=true;} }
 public class Lib {public tk2dSpriteAnimationClip[] clips;}
 public class tk2dSpriteAnimationClip {public enum WrapMode{Once} public string name; public float fps; public WrapMode wrapMode; public int[] frames;}
 static class EnemyChildPlayback {public static int Drift(int a,int b,tk2dSpriteAnimationClip c){return Math.Abs(a-b);} public static void Seek(tk2dSpriteAnimator a,int f,bool keep){a.CurrentFrame=f;}}
}
'@
$exercise=@'
 private sealed class EnemyState { public AIActor actor; public string guid; public int floor; public bool hasSampleSeq,inactive,gone,clientTerminal; }
 private readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
 bool IsClient,sessionStarted,accept; int hostFloorCounter; byte[] packet;
 void LogBoth(string s){} bool BroadcastWorldPacket(byte[] b){packet=b;return accept;}
 int n; void Check(bool ok,string label){if(!ok)throw new Exception(label); n++;}
 public int Run(){
    var go=new GameObject(); var actor=new AIActor{ShadowObject=go};
    go.transform=new Transform{gameObject=go};
    go.transform.component=new tk2dBaseSprite{gameObject=go,renderer=go.renderer,spriteId=17};
    var e=new EnemyState{actor=actor,guid="98e52539e1964749a8bbce0fe6a85d6b",floor=3,hasSampleSeq=true};
    enemyStates.Add(1,e); Time.unscaledTime=1; hostFloorCounter=3;
    BroadcastEnemySubParts(); Check(packet==null,"inactive session");
    sessionStarted=true; e.floor=4; BroadcastEnemySubParts(); Check(packet==null,"other floor");
    e.floor=3; Time.unscaledTime=2; BroadcastEnemySubParts(); Check(packet.Length==38 && packet[4]==0xc3 && packet[7]==255 && enemySubPartsSentRecords==0,"declined send");
    accept=true; Time.unscaledTime=3; BroadcastEnemySubParts(); Check(enemySubPartsSentRecords==1,"accepted send");
    var row=new EnemySubPartsWire.Record(); Check(EnemySubPartsWire.ReadRecord(packet,0,row)&&row.seq==1&&row.part==1&&row.spriteId==17,"host row and no advance on refusal");
    BroadcastEnemySubParts(); Check(enemySubPartsSentRecords==1,"throttle");
    var other=new EtgMultiplayerPlugin(); other.HandleEnemySubParts(packet); Check(other.enemySubPartsReceived==0,"host receive guard");
    other.IsClient=true; other.HandleEnemySubParts(null); Check(other.enemySubPartsInvalid==1,"shape");
    other.HandleEnemySubParts(packet); other.HandleEnemySubParts(packet); Check(other.enemySubPartsStaleSeq==1 && other.partsState.enemySubPartsPending.Count==1,"dedup pending");
    other.TickEnemySubParts(.1f); Check(other.enemySubPartsApplied==0,"await definition");
    other.enemyStates.Add(1,e); go.renderer.enabled=false; other.TickEnemySubParts(.1f);
    Check(other.enemySubPartsApplied==1 && go.renderer.enabled,"bind/apply");
    e.clientTerminal=true; other.TickEnemySubParts(.1f); Check(!go.renderer.enabled,"terminal mask");
    go.renderer.enabled=true; HideTerminalMuleShadow(e); Check(!go.renderer.enabled,"immediate terminal");
    other.HandleEnemySubParts(packet); Check(other.enemySubPartsStaleSeq==2,"applied sequence");
    other.ClearEnemySubPartsState(); other.ClearEnemySubPartsState(); Check(other.partsState.enemySubPartsAppliedSeq.Count==0 && other.partsState.enemySubPartViews.Count==0,"floor reset");
    other.HandleEnemySubParts(packet); Check(other.partsState.enemySubPartsPending.Count==1 && partsState.enemySubPartsPending.Count==0,"instance isolation and sequence reuse");
    return n;
 }
'@
$code = @(
 'using System; using System.Collections.Generic; using System.Runtime.InteropServices; using UnityEngine;'
 [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root "src/World/EtgMultiplayerNativeEnemyObstacles.cs")),$o).GetRoot().Usings | Where-Object Alias | ForEach-Object ToString
 $fixture; 'namespace EtgMultiplayer {'; $core.ToString(); $wire.ToString()
 'public static class WireProtocol {'; $constants; '} static class ProjectileWire {'; $bits; '} static class BossChildrenWire {'; $hash.ToString(); '}'
 'public partial class EtgMultiplayerPlugin {'; $adapter; $seq.ToString(); $exercise; '}}'
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::new().Run()
"W7-12 PASS C#5 checks=$n wire=255 compat=411 C3=8+30n native=false"

