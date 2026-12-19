#requires -Version 7.0
# Rejoin the split by method identity, not by snapshotting the new source as the oracle.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
# Reuse the exact verified syntax nodes for the runtime projection below.
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$declarations = & {
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    function Unit($file, [bool]$baseline) {
        $path = if ($file -ceq 'GunPose') { 'src/Gameplay/Combat/EtgMultiplayerEnemyGunPose.cs' } else { "src/Presentation/EtgMultiplayerEnemyChild$file.cs" }
        $source = if ($baseline) { (git --no-optional-locks -C $repo show "6ff46b50b82e:$path") -join [char]10 } else { [IO.File]::ReadAllText((Join-Path $repo $path)) }
        if (!$source) { throw "Missing $path" }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$options)
        foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$path $d" } }
        $top = $tree.GetRoot().Members
        if ($top.Count -ne 1 -or $top[0].Name.ToString() -cne 'EtgMultiplayer') { throw "wrong namespace: $path" }
        $top[0].Members
    }
    function Tokens($node) { $node.DescendantTokens().Text -join '' }
    function Methods($node) { @($node.Members.Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]})) }
    function Fields($node) { @($node.Members.Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]})) }
    $oa=Unit Animation $true; $op=Unit Pose $true; $oldGun=Unit GunPose $true
    $core=Unit Animation $false; $play=Unit Pose $false; $bridge=Unit GunPose $false
    if ($core.Count -ne 1 -or $core.Identifier.ValueText -cne 'EnemyChildAnimation' -or $core.Modifiers.ToString() -cne 'internal sealed' -or
        $play.Count -ne 1 -or $play.Identifier.ValueText -cne 'EnemyChildPosePlayback' -or $play.Modifiers.ToString() -cne 'internal static' -or
        $bridge.Count -ne 1 -or $bridge.Identifier.ValueText -cne 'EtgMultiplayerPlugin') {throw 'wrong owners'}
    $bind='BindEnemyChildAnimationView'; $apply='ApplyEnemyChildAnimation'; $reset='ResetEnemyChildAnimationState'
    $moved=@('FindEnemyChildAnimationChild',$bind,'GetEnemyChildAnimationRecord','QueueEnemyChildAnimationRecord','CommitEnemyChildAnimationHost','StorePendingEnemyChildAnimation','PrepareEnemyChildReplicaAnimator','ShouldCorrectShortChildLoop','ShouldResumeShortChildLoop','AlignShortChildLoopFrame',$apply,'FindEnemyChildAnimationClip',$reset)
    $internal=@($bind,'QueueEnemyChildAnimationRecord','CommitEnemyChildAnimationHost','StorePendingEnemyChildAnimation','PrepareEnemyChildReplicaAnimator','ShouldCorrectShortChildLoop','ShouldResumeShortChildLoop','AlignShortChildLoopFrame',$apply,$reset)
    $engineCalls=@($bind,'QueueEnemyChildAnimationRecord','CommitEnemyChildAnimationHost','StorePendingEnemyChildAnimation',$apply)
    $cross=@('PrepareEnemyChildReplicaAnimator','ShouldCorrectShortChildLoop','ShouldResumeShortChildLoop','AlignShortChildLoopFrame')
    $gate='if(childAnimationState.enemyChildAnimationQueued>=EnemyChildAnimationWire.MaxRecords)FlushEnemyChildAnimationBatch();'
    # Translate only the W17 owner/port edits on the historical expectation. Never
    # normalize the candidate's body, drop an old method, or take it as the oracle.
    $playMethods = @('FlushEnemyChildAnimationBatch','HandleEnemyChildAnimation','ApplyPendingEnemyChildAnimation','ApplyEnemyChildAnimationRecord',
        'PruneEnemyChildAnimationViews','GetEnemyChildPoseRecord','QueueEnemyChildPoseRecord','FillEnemyChildPoseTransform','FlushEnemyChildPoseBatch',
        'CommitEnemyChildPoseHost','HandleEnemyChildPose','ApplyEnemyChildPose','FindEnemyChildPoseClip','ApplyEnemyChildPoseTransform',
        'PruneEnemyChildPoseViews','ClearEnemyChildPoseState')
    function W17Method($n, [string]$want) {
        $track = if ($n.Contains('Animation')) { 'Animation' } else { 'Pose' }
        $owner = "child${track}State"
        if ($n -cnotin $playMethods) {
            if ($n -cin 'BroadcastEnemyChildAnimation','BroadcastEnemyChildPose') {
                $last = "$owner.enemyChild${track}LastSample"; $queued = "$owner.enemyChild${track}Queued"
                $want = $want.Replace("if(Time.unscaledTime-$last<EnemyChild${track}SampleInterval)return;$last=Time.unscaledTime;$queued=0;",
                    "if(!EnemyChildPosePlayback.BeginSample(ref$last,ref$queued))return;EnemyChildWirePortwire=newEnemyChildWirePort(this);")
                $want = $want.Replace($gate+'childAnimationState.Engine.QueueEnemyChildAnimationRecord((ushort)entry.Key,view);',
                    'EnemyChildPosePlayback.SampleAnimation(wire,childAnimationState,(ushort)entry.Key,view);').Replace('ChildAnimationViewview','EnemyChildAnimation.ChildAnimationViewview')
                $want = $want.Replace('QueueEnemyChildPoseRecord((ushort)alive[i].Key,EnemyChildPoseWire.VfxPath,view);if(view.sparkDoer!=null)QueueEnemyChildPoseRecord((ushort)alive[i].Key,EnemyChildPoseWire.SparkPath,view);',
                    'EnemyChildPosePlayback.SamplePose(wire,childPoseState,(ushort)alive[i].Key,view);')
                return $want.Replace("FlushEnemyChild${track}Batch()", "EnemyChildPosePlayback.FlushEnemyChild${track}Batch(wire,$owner)")
            }
            if ($n -cin 'TickEnemyChildAnimation','TickPendingEnemyChildAnimation','TickEnemyChildPoseClient') {
                return $want.Replace("PruneEnemyChild${track}Views()","EnemyChildPosePlayback.PruneEnemyChild${track}Views(this,$owner)").Replace('EnemyChildAnimationSampleInterval','EnemyChildPosePlayback.SampleInterval')
            }
            if ($n -cin 'FindEnemyChildPoseChild','FindSimpleSparksDoer','BindEnemyChildPoseView') {
                return $want.Replace('privateboolBindEnemyChildPoseView','internalboolBindEnemyChildPoseView').Replace('catch(Exception)','catch(System.Exception)').Replace('String.','System.String.').Replace('StringComparison.','System.StringComparison.')
            }
            return $want
        }
        if ($n -cin 'FillEnemyChildPoseTransform','ApplyEnemyChildPoseTransform','FindEnemyChildPoseClip') { return $want }
        $at = $want.IndexOf('{')
        $sig = $want.Substring(0,$at); $body = $want.Substring($at)
        $visibility = if ($n -cmatch '^(Flush|Handle|Prune|ApplyPending|Clear)') { 'internalstatic' } else { 'privatestatic' }
        $sig = $sig -creplace '^private',$visibility
        $state = "EtgMultiplayerPlugin.EnemyChild${track}Statestate"
        $prefix = if ($n -cmatch '^(Flush|Queue)') { 'EtgMultiplayerPlugin.EnemyChildWirePortwire,' }
                  elseif ($n -cmatch '^(Handle|Apply|Prune)') { 'EtgMultiplayerPluginhost,' } else { '' }
        $sig = $sig.Replace("$n(","$n($prefix$state,").Replace(',)',')').Replace('ChildPoseViewview','EtgMultiplayerPlugin.ChildPoseViewview')
        $body = $body.Replace("$owner.",'state.').Replace('ProtocolRevision','WireProtocol.Revision')
        $body = $body.Replace('if(!IsClient)return;','').Replace('if(hosting||actor==null)return;','')
        $body = $body.Replace('EnemyStatestate;if(!enemyStates.TryGetValue(record.id,outstate)||state==null||state.actor==null)',
            'AIActoractor=host.ChildPoseEnemyActor(record.id);if(actor==null)').Replace(',state.actor,',',actor,')
        $body = $body.Replace('EnemyStatestate;if(waking&&enemyStates.TryGetValue(record.id,outstate)&&state.actor==view.actor)waking=state.visible;',
            'if(waking)waking=host.ChildPoseParentVisible(record.id,view.actor);')
        $body = $body.Replace('enemyStates.Count','host.ChildPoseEnemyCount').Replace('enemyStates.ContainsKey(','host.HasChildPoseEnemy(')
        $body = $body.Replace('IsEnemySampleNewer(','EtgMultiplayerPlugin.ChildAnimationSampleNewer(').Replace('IsReplicaLoopSectionStartValid(','EtgMultiplayerPlugin.ChildAnimationLoopValid(')
        $body = $body.Replace('BroadcastWorldPacket(packet)','wire.Send(packet)').Replace("child${track}Sent+=count;","wire.${track}Sent(count);")
        $body = $body.Replace('ChildPoseViewview','EtgMultiplayerPlugin.ChildPoseViewview').Replace(',ChildPoseView>',',EtgMultiplayerPlugin.ChildPoseView>').Replace("AppliedChild$track","EtgMultiplayerPlugin.AppliedChild$track")
        $body = $body.Replace('ApplyEnemyChildAnimationRecord(','ApplyEnemyChildAnimationRecord(host,state,').Replace('ApplyEnemyChildPose(','ApplyEnemyChildPose(host,state,')
        $body = $body.Replace('GetEnemyChildPoseRecord(','GetEnemyChildPoseRecord(state,').Replace('CommitEnemyChildPoseHost(','CommitEnemyChildPoseHost(state,').Replace('FlushEnemyChildPoseBatch()','FlushEnemyChildPoseBatch(wire,state)')
        $body = $body.Replace('BindEnemyChildPoseView(','host.BindEnemyChildPoseView(').Replace('ApplyEnemyChildVisibility(','host.SetChildPoseVisibility(')
        $body = $body -creplace 'child(Animation(?:Invalid|Received|Stale|Drops|Missing|Applied|ClipResolved|ClipUnresolved|AnimatorEnabled)|Pose(?:Invalid|Received|Stale|Drops|Missing|Applied)|ClipResolved|ClipUnresolved|AnimatorEnabled|SparkToggles)(?=\+\+|[,);])','host.$0'
        return $sig + $body
    }
    $tested=0
    foreach ($from in $oa,$op) {
        foreach ($method in (Methods $from)) {
            $n=$method.Identifier.ValueText
            $to=if ($moved -ccontains $n) {$core} elseif ($n -cin $playMethods) {$play} else {$bridge}
            $hits=@((Methods $to).Where({$_.Identifier.ValueText -ceq $n}))
            if ($hits.Count -ne 1) {throw "missing or extra $n"}
            $want=Tokens $method
            if ($internal -ccontains $n) {$want=$want -creplace '^private','internal'}
            if ($moved -ccontains $n) {
                $want=$want.Replace('IsReplicaLoopSectionStartValid(','EtgMultiplayerPlugin.ChildAnimationLoopValid(').Replace('IsEnemySampleNewer(','EtgMultiplayerPlugin.ChildAnimationSampleNewer(')
                if ($n -ceq $bind) {$want=$want.Replace('outChildAnimationViewview)','outChildAnimationViewview,reflongchildAnimationMissing)')}
                if ($n -ceq $apply) {$want=$want.Replace('EnemyChildAnimationWire.Recordrecord)','EnemyChildAnimationWire.Recordrecord,reflongchildAnimationClipResolved,reflongchildAnimationClipUnresolved,reflongchildAnimationAnimatorEnabled)')}
                if ($n -ceq 'QueueEnemyChildAnimationRecord') {$want=$want.Replace($gate,'')}
            } elseif ($from -eq $oa) {
                foreach ($call in $engineCalls) {$want=$want.Replace($call+'(', 'childAnimationState.Engine.'+$call+'(')}
                $want=$want.Replace('outview)','outview,refchildAnimationMissing)').Replace('ApplyEnemyChildAnimation(view,record)','ApplyEnemyChildAnimation(view,record,refchildAnimationClipResolved,refchildAnimationClipUnresolved,refchildAnimationAnimatorEnabled)')
                $want=$want.Replace('childAnimationState.Engine.QueueEnemyChildAnimationRecord(', $gate+'childAnimationState.Engine.QueueEnemyChildAnimationRecord(')
            } else {
                foreach ($call in $cross) {$want=$want.Replace($call+'(', 'EnemyChildAnimation.'+$call+'(')}
            }
            if ($n -cnotin $moved) { $want=W17Method $n $want }
            if ((Tokens $hits[0]) -cne $want) {throw "changed signature, expression or order: $n"}
            $tested++
        }
    }
    $extra=@('privatevoidResetEnemyChildAnimationState(){childAnimationState.Engine.ResetEnemyChildAnimationState();}',
             'internalstaticboolChildAnimationSampleNewer(uintincoming,uintprevious){returnIsEnemySampleNewer(incoming,previous);}',
             'internalstaticboolChildAnimationLoopValid(tk2dSpriteAnimationClipclip){returnIsReplicaLoopSectionStartValid(clip);}')
    $extra += @('privatevoidHandleEnemyChildAnimation(byte[]data){if(IsClient)EnemyChildPosePlayback.HandleEnemyChildAnimation(this,childAnimationState,data);}',
        'privatevoidApplyPendingEnemyChildAnimation(intid,AIActoractor){if(hosting||actor==null)return;EnemyChildPosePlayback.ApplyPendingEnemyChildAnimation(this,childAnimationState,id,actor);}',
        'privatevoidHandleEnemyChildPose(byte[]data){if(IsClient)EnemyChildPosePlayback.HandleEnemyChildPose(this,childPoseState,data);}',
        'privatevoidClearEnemyChildPoseState(){EnemyChildPosePlayback.ClearEnemyChildPoseState(childPoseState);}',
        'internalboolHasChildPoseEnemy(intid){returnenemyStates.ContainsKey(id);}',
        'internalAIActorChildPoseEnemyActor(intid){EnemyStatestate;returnenemyStates.TryGetValue(id,outstate)&&state!=null?state.actor:null;}',
        'internalboolChildPoseParentVisible(intid,AIActoractor){EnemyStatestate;return!(enemyStates.TryGetValue(id,outstate)&&state.actor==actor)||state.visible;}',
        'internalvoidSetChildPoseVisibility(intid,AIActoractor,Rendererrenderer,boolvisible){ApplyEnemyChildVisibility(id,actor,renderer,visible);}')
    $helpers = @('internalstaticboolBeginSample(reffloatlastSample,refintqueued){if(Time.unscaledTime-lastSample<SampleInterval)returnfalse;lastSample=Time.unscaledTime;queued=0;returntrue;}',
        'internalstaticvoidSampleAnimation(EtgMultiplayerPlugin.EnemyChildWirePortwire,EtgMultiplayerPlugin.EnemyChildAnimationStatestate,ushortid,ChildAnimationViewview){if(state.enemyChildAnimationQueued>=EnemyChildAnimationWire.MaxRecords)FlushEnemyChildAnimationBatch(wire,state);state.Engine.QueueEnemyChildAnimationRecord(id,view);}',
        'internalstaticvoidSamplePose(EtgMultiplayerPlugin.EnemyChildWirePortwire,EtgMultiplayerPlugin.EnemyChildPoseStatestate,ushortid,EtgMultiplayerPlugin.ChildPoseViewview){QueueEnemyChildPoseRecord(wire,state,id,EnemyChildPoseWire.VfxPath,view);if(view.sparkDoer!=null)QueueEnemyChildPoseRecord(wire,state,id,EnemyChildPoseWire.SparkPath,view);}')
    $policyMethods = @((Methods $play) | ForEach-Object { Tokens $_ })
    foreach ($helper in $helpers) { if ($helper -cnotin $policyMethods) { throw "sample helper: $helper" } }
    $hostExtra = @('internalintChildPoseEnemyCount{get{returnenemyStates.Count;}}',
        'internalstructEnemyChildWirePort{privatereadonlyEtgMultiplayerPluginowner;internalEnemyChildWirePort(EtgMultiplayerPluginowner){this.owner=owner;}internalboolSend(byte[]packet){returnowner.BroadcastWorldPacket(packet);}internalvoidAnimationSent(intcount){owner.childAnimationSent+=count;}internalvoidPoseSent(intcount){owner.childPoseSent+=count;}}')
    $memberTokens = @($bridge.Members | ForEach-Object { Tokens $_ })
    foreach ($entry in $hostExtra) { if ($entry -cnotin $memberTokens) { throw "playback port: $entry" } }
    $actual=@((Methods $bridge) | ForEach-Object {Tokens $_})
    foreach ($adapter in $extra) {if ($actual -cnotcontains $adapter){throw "adapter: $adapter"}}
    $unrelated = @(Methods $oldGun)
    foreach ($m in $unrelated) {
        if (@((Methods $bridge).Where({$_.Identifier.ValueText -ceq $m.Identifier.ValueText})).Count -ne 1) { throw "ambiguous existing gun member $($m.Identifier)" }
    }
    if (@(Methods $bridge).Count+@(Methods $core).Count+$policyMethods.Count -ne $tested+$extra.Count+$helpers.Count+$unrelated.Count) {throw 'unaccounted method'}
    # Split grouped declarations by variable: retain type, exact modifiers, initializer and multiplicity.
    function FieldSpecs($nodes,[bool]$translate) {
        foreach ($f in $nodes) {
            foreach ($v in $f.Declaration.Variables) {
                $mods=$f.Modifiers.ToString(); $type=$f.Declaration.Type.ToString(); $value=Tokens $v
                if ($translate -and $type -ceq 'long' -and $mods -ceq 'private' -and $v.Identifier.ValueText -cnotin 'childAnimationSent','childPoseSent') { $mods='internal' }
                if ($translate -and $v.Identifier.ValueText -cin 'EnemyChildAnimationSampleInterval','EnemyChildPoseSampleInterval') {
                    if ($value -cne ($v.Identifier.ValueText+'=0.1f') -or $mods -cne 'private const' -or $type -cne 'float') { throw 'old sample constants differ' }
                    if ($v.Identifier.ValueText -ceq 'EnemyChildPoseSampleInterval') { continue } # both tracks now call the checked BeginSample
                    $mods='internal const'; $value='SampleInterval=0.1f'
                }
                "$mods|$type|$value"
            }
        }
    }
    $newFields=@(FieldSpecs ((Fields $bridge)+(Fields $core)+(Fields $play)) $false)
    $oldFields=@(FieldSpecs ((Fields $op)+(Fields $oa)) $true)+@(FieldSpecs (Fields $oldGun) $false)+@('private readonly|EtgMultiplayerPlugin.EnemyChildAnimationState|childAnimationState')
    if ((($newFields | Sort-Object) -join '|') -cne (($oldFields | Sort-Object) -join '|')) {throw 'field or initializer drift'}
    foreach ($from in $op,$oa) {
        foreach ($old in $from.Members.Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]})) {
            $n=$old.Identifier.ValueText; $to=if ($n -cin 'ChildAnimationView','PendingChildAnimation') {$core} else {$bridge}
            $hit=@($to.Members.Where({$_.Identifier.ValueText -ceq $n}))
            if ($hit.Count -ne 1){throw "nested class $n"}
            $want=Tokens $old
            if ($n -cin 'ChildAnimationView','PendingChildAnimation','EnemyChildAnimationState','ChildPoseView','EnemyChildPoseState') {$want=$want -creplace '^privatesealed','internalsealed'}
            if ($n -ceq 'EnemyChildAnimationState') {$want=$want.Replace(',ChildAnimationView>',',EnemyChildAnimation.ChildAnimationView>').Replace(',PendingChildAnimation>',',EnemyChildAnimation.PendingChildAnimation>')}
            if ($n -ceq 'EnemyChildAnimationState') {$want=$want.Replace('EnemyChildAnimationState{','EnemyChildAnimationState{internalreadonlyEnemyChildAnimationEngine;internalEnemyChildAnimationState(){Engine=newEnemyChildAnimation(this);}') }
            if ((Tokens $hit[0]) -cne $want) {throw "state/record change: $n"}
        }
    }
    $ctor=@($core.Members.Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax]}))
    if ($ctor.Count -ne 1 -or (Tokens $ctor[0]) -cne 'internalEnemyChildAnimation(EtgMultiplayerPlugin.EnemyChildAnimationStatestate){childAnimationState=state;}') {throw 'owner wiring'}
    Write-Host "W7-11 structure PASS: $tested original methods, $($extra.Count) adapters and $($helpers.Count) sample helpers; fields, cache types, initializers, owner and port checked."
    [pscustomobject]@{ Core=$core; Playback=$play; Bridge=$bridge }
}
# Compile every real animation-side method, including the playback policy and its host
# forwards. Project by member identity: pose rendering and native gun methods are unrelated.
$pose=[IO.File]::ReadAllText((Join-Path $repo 'src/Presentation/EtgMultiplayerEnemyChildPose.cs'))
$wire=[IO.File]::ReadAllText((Join-Path $repo 'src/Networking/EtgMultiplayerEnemyChildAnimationWire.cs'))
$aliases=@([regex]::Matches($pose,'(?m)^using (?:ChildAnimationView|PendingChildAnimation) = [^;]+;').Value)
if (($aliases -join '|') -cne 'using ChildAnimationView = EtgMultiplayer.EnemyChildAnimation.ChildAnimationView;|using PendingChildAnimation = EtgMultiplayer.EnemyChildAnimation.PendingChildAnimation;') {throw 'unexpected animation view/pending type aliases'}
$usings=@('using System;','using System.Collections.Generic;','using System.Text;','using UnityEngine;')+$aliases
$playParts=@($declarations.Playback.Members | Where-Object {
    $_.Identifier.ValueText -cmatch 'Animation|^BeginSample$' -or 'SampleInterval' -cin @($_.Declaration.Variables.Identifier.ValueText)
} | ForEach-Object ToString)
$hostParts=@($declarations.Bridge.Members | Where-Object {
    $_.Identifier.ValueText -cmatch 'Animation|^(EnemyChildWirePort|ChildPoseEnemyCount|HasChildPoseEnemy|ChildPoseEnemyActor)$' -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        ($_.Declaration.Variables.Identifier.ValueText -cmatch '^(childAnimation|EnemyChildAnimation|childPoseSent$)'))
} | ForEach-Object ToString)
$projected = @('namespace EtgMultiplayer {', $declarations.Core.ToString(), 'internal static class EnemyChildPosePlayback {') +
    $playParts + @('}', 'public partial class EtgMultiplayerPlugin {') + $hostParts + @('} }')
$units=@(($wire -creplace '(?m)^using [^;]+;', ''),($projected -join [char]10))
$standins=@'
namespace UnityEngine {
 public class Component { public Transform transform; public GameObject gameObject; public T GetComponent<T>() where T:class{return null;} }
 public class Transform:Component {public string name; public Vector3 localPosition,localEulerAngles,localScale; public Transform Find(string n){return null;} public T[] GetComponentsInChildren<T>(bool b){return new T[0];}}
 public struct Vector3 {public float x,y,z;} public class GameObject {public bool activeInHierarchy,activeSelf;public void SetActive(bool v){activeSelf=v;}}
 public static class Time {public static float unscaledTime,unscaledDeltaTime;} public static class Mathf {public static int Clamp(int n,int a,int b){return Math.Max(a,Math.Min(n,b));}public static float Min(float a,float b){return Math.Min(a,b);}}
 public class Renderer {public bool enabled;}
}
public class AIActor:Component {} public class CoalGuyController {public tk2dSpriteAnimator eyes;}
public class tk2dBaseSprite:Component {public Renderer renderer; public object Collection; public int spriteId;public void SetSprite(object x,int id){Collection=x;spriteId=id;}}
public class tk2dSpriteAnimationClip {public enum WrapMode{Loop,LoopSection} public WrapMode wrapMode; public string name; public float fps;public int loopStart;public tk2dSpriteAnimationFrame[] frames;}
public class tk2dSpriteAnimationFrame {public object spriteCollection;public int spriteId;}
public class ClipLibrary {public tk2dSpriteAnimationClip[] clips;}
public class tk2dSpriteAnimator:Component {public tk2dBaseSprite sprite;public bool enabled,Playing,Paused,playAutomatically; public static bool g_Paused; public ClipLibrary Library;public tk2dSpriteAnimationClip CurrentClip;public int CurrentFrame;public float clipTime;
public void SetFrame(int n,bool f){CurrentFrame=n;}public void Stop(){Playing=false;}public void ForceClearCurrentClip(){CurrentClip=null;}public void Resume(){Paused=false;}public void Play(tk2dSpriteAnimationClip c,float t,float fps,bool p=false){CurrentClip=c;Playing=true;Paused=p;} public tk2dSpriteAnimationClip GetClipByName(string n){return null;}}
namespace EtgMultiplayer {
static class EnemyChildPlayback {internal static int ReadFrame(tk2dSpriteAnimator a){return a.CurrentFrame;}internal static void Seek(tk2dSpriteAnimator a,int n,bool b){a.SetFrame(n,b);}internal static int Drift(int x,int y,tk2dSpriteAnimationClip c){return Math.Abs(x-y);}}
static class WireProtocol {public const byte Revision=255;public const uint Magic=0x4D475445;public const int MaxInnerPayload=1164;}
static class ProjectileWire {public static void WriteUInt16(byte[] d,int o,ushort x){BitConverter.GetBytes(x).CopyTo(d,o);}public static void WriteUInt32(byte[] d,int o,uint x){BitConverter.GetBytes(x).CopyTo(d,o);}public static void WriteSingle(byte[] d,int o,float x){BitConverter.GetBytes(x).CopyTo(d,o);}}
public partial class EtgMultiplayerPlugin {
class EnemyState {public AIActor actor;public int floor;public string guid;} Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
bool IsClient=true,hosting,sessionStarted;int hostFloorCounter;const byte ProtocolRevision=255;
static bool IsEnemySampleNewer(uint a,uint b){return unchecked((int)(a-b))>0;}
static bool IsReplicaLoopSectionStartValid(tk2dSpriteAnimationClip c){return c!=null&&c.frames!=null&&c.frames.Length!=0&&(c.wrapMode!=tk2dSpriteAnimationClip.WrapMode.LoopSection||(c.loopStart>=0&&c.loopStart<c.frames.Length));}
bool BroadcastWorldPacket(byte[] d){return true;} void LogBoth(string s){}
static void Check(bool b,string s){if(!b)throw new Exception(s);}
public static string ProbeW711(){
Time.unscaledTime=0f;var p=new EtgMultiplayerPlugin();var h=p.childAnimationState;var r=new EnemyChildAnimationWire.Record{id=7,seq=3};
byte[] d=EnemyChildAnimationWire.Build(255,new[]{r},0,1);
Check(d.Length==63 && d[4]==0x1d,"wire");p.HandleEnemyChildAnimation(d);
Check(p.childAnimationReceived==1&&h.enemyChildAnimationPending[7].record.seq==3,"packet pending");
r.seq=2;h.Engine.StorePendingEnemyChildAnimation(r);Check(h.enemyChildAnimationPending[7].record.seq==3,"reject stale");
r.seq=4;h.Engine.StorePendingEnemyChildAnimation(r);r.seq=19;Check(h.enemyChildAnimationPending[7].record.seq==4,"owned copy");
for(ushort id=8;id<264;id++){r.id=id;h.Engine.StorePendingEnemyChildAnimation(r);}
Check(h.enemyChildAnimationPending.Count==256&&h.childAnimationPendingOverflow==1,"capacity");
r.id=7;r.seq=24;h.Engine.StorePendingEnemyChildAnimation(r);Check(h.enemyChildAnimationPending[7].record.seq==24,"refresh full");
Time.unscaledTime=6;p.TickPendingEnemyChildAnimation(0);Check(h.enemyChildAnimationPending.Count==256,"exact ttl");
Time.unscaledTime=6.01f;p.TickPendingEnemyChildAnimation(0);Check(h.enemyChildAnimationPending.Count==0&&p.childAnimationDrops==256,"expiry");
p.HandleEnemyChildAnimation(new byte[0]);Check(p.childAnimationInvalid==1,"invalid");
p.ResetEnemyChildAnimationState();Check(h.childAnimationPendingOverflow==0&&p.childAnimationDrops==256,"reset");
return "W7-11 C#5 core + production adapters, actual 0x1D codec: 10 runtime checks PASS";}}
}
'@
if (-not ('EtgMultiplayer.EtgMultiplayerPlugin' -as [type])) {
    Add-Type -TypeDefinition (($usings+$units+@($standins)) -join [char]10) -CompilerOptions '/langversion:5','/warn:0'
}
[EtgMultiplayer.EtgMultiplayerPlugin]::ProbeW711()
