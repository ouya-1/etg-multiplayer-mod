# W11-05: parse every production tree under strict C#5, then run the actual cadence and four callers in memory.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$src=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../src')).Path
function CsFiles($dir) {
    foreach ($f in (Get-ChildItem -LiteralPath $dir -Force)) {
        if (($f.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "source link: $($f.FullName)" }
        if ($f.PSIsContainer) { CsFiles $f.FullName } elseif ($f.Extension -ieq '.cs') { $f }
    }
}
$files=@(CsFiles $src)
if (!$files.Count) { throw 'empty source index' }
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$rep='Presentation/EtgMultiplayerReplicaParts.cs'; $boss='Gameplay/Combat/EtgMultiplayerBosses.cs'
$bridge='Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBeholsterChildren.cs'; $orchestrator='ReplicaPartsOrchestrator'
$cn='BossReplicaPartSendCadenceCore'; $ow='bossReplicaPartCadence'; $raw='bossPartsSendTimer'
$ownerSyntax="privatereadonly$orchestrator.$cn$ow=new$orchestrator.$cn();"
$parts=@{}; $cnt=@{Core=0;Owner=0;Raw=0;Call=0}
function SyntaxText($n) { $n.DescendantTokens().Text -join '' }
function Up($n,$kind) { while ($null -ne $n -and $n.GetType().Name -cne $kind) { $n=$n.Parent }; return $n }
function Audit($root,$path,$count) {
    foreach ($tok in $root.DescendantTokens()) {
        $v=$tok.ValueText
        if ($v -cnotin $raw,$cn,$ow) { continue }
        $p=$tok.Parent; $kind=$p.GetType().Name
        if ($v -ceq $raw) {
            $cl=Up $p ClassDeclarationSyntax
            if ($path -cne $rep -or $null -eq $cl -or $cl.Identifier.ValueText -cne $cn) { throw 'outside raw access' }
            $count.Raw++; continue
        }
        if ($v -ceq $cn) {
            if ($kind -ceq 'ClassDeclarationSyntax') {
                if ($path -cne $rep -or $p.Parent.GetType().Name -cne 'ClassDeclarationSyntax' -or $p.Parent.Identifier.ValueText -cne $orchestrator -or
                    ($p.Parent.Modifiers.Text -join ' ') -cne 'internal static' -or $p.Parent.Parent.GetType().Name -cne 'NamespaceDeclarationSyntax' -or $p.Parent.Parent.Name.ToString() -cne 'EtgMultiplayer') { throw 'outside Core type' }
                if (($p.Modifiers.Text -join ' ') -cne 'internal sealed' -or $p.Members.Count -ne 3 -or (SyntaxText $p.Members[0]) -cne 'privatefloatbossPartsSendTimer;' -or $p.Members[1].ReturnType.ToString() -cne 'void' -or $p.Members[2].ReturnType.ToString() -cne 'bool') { throw 'Core shape or mutable exposure' }
                $parts.Core=$p.ToString(); $count.Core++
            } else {
                $f=Up $p FieldDeclarationSyntax
                if ($path -cne $bridge -or $null -eq $f -or $f.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or (SyntaxText $f) -cne $ownerSyntax) { throw 'Core alias' }
            }
            continue
        }
        if ($kind -ceq 'VariableDeclaratorSyntax') {
            $f=$p.Parent.Parent
            if ($path -cne $bridge -or $f.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or (SyntaxText $f) -cne $ownerSyntax) { throw 'owner declaration' }
            $parts.Owner=$f.ToString(); $count.Owner++; continue
        }
        $ma=$p.Parent
        if ($ma.GetType().Name -cne 'MemberAccessExpressionSyntax' -or $ma.Expression.SpanStart -ne $p.SpanStart -or $ma.Parent.GetType().Name -cne 'InvocationExpressionSyntax') { throw 'owner escape/ref/out/write' }
        $meth=Up $ma MethodDeclarationSyntax
        if ($null -eq $meth -or $meth.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { throw 'extra owner call' }
        $key=$path+':'+$meth.Identifier.ValueText+':'+(SyntaxText $ma.Parent)
        if ($key -cnotin ($boss+':TrackHostBossState:bossReplicaPartCadence.Reset()'),($boss+':ClearHostBossState:bossReplicaPartCadence.Reset()'),($bridge+':DropAllReplicaBodyParts:bossReplicaPartCadence.Reset()'),($boss+':TickHostBossSync:bossReplicaPartCadence.AdvanceIfDue(dt)')) { throw 'extra owner call' }
        $count.Call++
    }
}
$methods=@('TrackHostBossState','ClearHostBossState','DropAllReplicaBodyParts','TickHostBossSync','ClearFrames')
foreach ($file in $files) {
    $s=[IO.File]::ReadAllText($file.FullName)
    $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt); $r=$t.GetRoot()
    if ($r.ContainsDiagnostics) { foreach ($d in $t.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$($file.Name): $d" } } }
    $rel=[IO.Path]::GetRelativePath($src,$file.FullName).Replace('\','/')
    # Account for escaped identifier spellings as well as verbatim identifiers.
    if ($s -cmatch 'bossReplicaPartCadence|BossReplicaPartSendCadenceCore|bossPartsSendTimer|\\[uU]') { Audit $r $rel $cnt }
    if ($rel -cnotin $boss,$rep,$bridge) { continue }
    foreach ($n in $r.DescendantNodes()) {
        if ($n.GetType().Name -ceq 'MethodDeclarationSyntax' -and $n.Identifier.ValueText -cin $methods) {
            $name=$n.Identifier.ValueText; if ($parts.ContainsKey($name)) { throw "duplicate $name" }
            if ($name -ceq 'ClearFrames') {
                if ($rel -cne $rep -or $n.Parent.Identifier.ValueText -cne $orchestrator) { throw 'ClearFrames owner' }
            } elseif ($n.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { throw "caller owner: $name" }
            $parts[$name]=$n.ToString()
            switch ($name) {
              'TrackHostBossState' { $want='{if(!HasLiveBosses){bossSendTimer=0f;bossReplicaPartCadence.Reset();}hostBossCandidates[id]=state;UpdateHostBlankBossCapEncounter();}' }
              'ClearHostBossState' { $want='{hostBossCandidates.Clear();hostBossFrames.Clear();hostBossStateClearRemaining=0;bossSendTimer=0f;bossReplicaPartCadence.Reset();}' }
              'DropAllReplicaBodyParts' { $want='{ReplicaPartsOrchestrator.ClearFrames(replicaBodyFrames);bossPartsSequence=0;bossReplicaPartCadence.Reset();}' }
              'ClearFrames' { $want='{foreach(ReplicaBodyFrameframeinreplicaBodyFrames.Values)foreach(ReplicaBodyPartpartinframe.parts)DestroyBodySprite(part);replicaBodyFrames.Clear();}' }
              default { $want=$null }
            }
            if ($null -ne $want -and (SyntaxText $n.Body) -cne $want) { throw "caller ordering: $name" }
        }
        if ($n.GetType().Name -ceq 'PropertyDeclarationSyntax' -and $n.Identifier.ValueText -ceq 'HasLiveBosses') { $parts.Live=$n.ToString() }
    }
}
if ($cnt.Core -ne 1 -or $cnt.Owner -ne 1 -or $cnt.Raw -ne 5 -or $cnt.Call -ne 4 -or $parts.Count -ne 8) { throw "incomplete inventory: $($cnt|Out-String) projected=$($parts.Keys)" }
$negative=0
foreach ($q in 'bossPartsSendTimer=3f;','Leak(ref bossPartsSendTimer);','Leak(out bossPartsSendTimer);','bossReplicaPartCadence=null;','Leak(bossReplicaPartCadence);','bossReplicaPartCadence.Reset();') {
    $r=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Bad { void Mutate(){ $q } }",$opt).GetRoot()
    try { Audit $r 'other.cs' @{} } catch {
        if ($_.Exception.Message -notmatch 'outside raw access|owner escape/ref/out/write|extra owner call') { throw }
        $negative++; continue
    }
    throw "undetected negative: $q"
}

$model=@"
using System;
using System.Collections.Generic;
using System.Reflection;
namespace EtgMultiplayer {
using ReplicaBodyPart = EtgMultiplayer.ReplicaPartsOrchestrator.ReplicaBodyPart;
using ReplicaBodyFrame = EtgMultiplayer.ReplicaPartsOrchestrator.ReplicaBodyFrame;
internal static class ReplicaPartsOrchestrator {
$($parts.Core)
$($parts.ClearFrames)
internal sealed class ReplicaBodyPart { internal Action<ReplicaBodyPart> OnDestroy; }
internal sealed class ReplicaBodyFrame { public List<ReplicaBodyPart> parts=new List<ReplicaBodyPart>(); }
private static void DestroyBodySprite(ReplicaBodyPart part){part.OnDestroy(part);}
}
public class Rig {
$($parts.Owner)
$($parts.Live)
$($parts.TrackHostBossState)
$($parts.ClearHostBossState)
$($parts.DropAllReplicaBodyParts)
$($parts.TickHostBossSync)
class EnemyState {}
Dictionary<int,EnemyState> hostBossCandidates=new Dictionary<int,EnemyState>();
List<int> hostBossFrames=new List<int>(), bossChildrenRetirements=new List<int>();
Dictionary<int,ReplicaBodyFrame> replicaBodyFrames=new Dictionary<int,ReplicaBodyFrame>();
uint bossPartsSequence; float bossSendTimer; int hostBossStateClearRemaining; bool fail; string events="";
static int checks;
static void Check(bool ok,string tag){if(!ok)throw new Exception(tag);checks++;}
float TimeLeft(){return (float)typeof(ReplicaPartsOrchestrator.BossReplicaPartSendCadenceCore).GetField("bossPartsSendTimer",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(bossReplicaPartCadence);}
void UpdateHostBlankBossCapEncounter(){events+="A";}
void UpdateBlankBossCapTick(){events+="T";}
void BroadcastBossParts(){Check(TimeLeft()==0.05f,"parts rearmed before broadcast");events+="P";if(fail)throw new InvalidOperationException();}
void BroadcastBossChildren(){Check(TimeLeft()==0.05f,"child rearmed before broadcast");events+="C";if(fail)throw new InvalidOperationException();}
void BroadcastBossState(){Check(bossSendTimer==0.1f,"state independently rearmed");events+="S";if(fail)throw new InvalidOperationException();}
void LogUpdatePhaseException(string phase,Exception ex){events+="["+phase+"]";}
void DestroyBodySprite(ReplicaBodyPart part){Check(replicaBodyFrames.Count==1 && bossPartsSequence==17 && TimeLeft()==0.05f,"destroy before resets");events+="D";}
string Tick(float dt){events="";TickHostBossSync(dt);return events;}
public static int Run(){
 Rig a=new Rig(), b=new Rig();
 Check(a.TimeLeft()==0f && b.TimeLeft()==0f && !Object.ReferenceEquals(a.bossReplicaPartCadence,b.bossReplicaPartCadence),"independent zero defaults");
 Check(a.Tick(1f)=="T" && a.TimeLeft()==0f,"idle freezes timer");
 a.bossChildrenRetirements.Add(4);
 Check(a.Tick(0f)=="TC" && a.TimeLeft()==0.05f,"pending only: exact zero triggers children only");
 a.bossChildrenRetirements.Clear();
 Check(a.Tick(10f)=="T" && a.TimeLeft()==0.05f,"idle preserves positive timer");
 a.hostBossStateClearRemaining=1;
 Check(a.Tick(1f)=="TS" && a.TimeLeft()==0.05f,"state-only flush independent");
 a.bossSendTimer=0.9f;a.TrackHostBossState(2,new EnemyState());
 Check(a.bossSendTimer==0f && a.TimeLeft()==0f && a.HasLiveBosses,"first live resets both");
 Check(a.Tick(0f)=="TPCS","live order");
 a.TrackHostBossState(3,new EnemyState());
 Check(a.TimeLeft()==0.05f && a.bossSendTimer==0.1f,"subsequent tracker does not reset");
 Check(a.Tick(0.025f)=="T" && a.TimeLeft()==0.025f,"partial interval");
 Check(a.Tick(0.025f)=="TPC" && a.TimeLeft()==0.05f,"exact boundary rearms");
 a.fail=true;
 Check(a.Tick(9f)=="TP[BossParts]C[BossChildren]S[BossState]" && a.TimeLeft()==0.05f,"overshoot/three exceptions isolated");
 a.fail=false;
 a.bossPartsSequence=17;ReplicaBodyFrame f=new ReplicaBodyFrame();f.parts.Add(new ReplicaBodyPart {OnDestroy=a.DestroyBodySprite});f.parts.Add(new ReplicaBodyPart {OnDestroy=a.DestroyBodySprite});a.replicaBodyFrames[4]=f;
 a.events="";a.DropAllReplicaBodyParts();
 Check(a.events=="DD" && a.replicaBodyFrames.Count==0 && a.bossPartsSequence==0 && a.TimeLeft()==0f && a.bossSendTimer==0.1f,"replica drop clears only replica timer");
 Check(a.Tick(0f)=="TPC","restarts after replica drop");
 b.TrackHostBossState(7,new EnemyState());b.Tick(0f);b.Tick(0.025f);
 a.hostBossFrames.Add(6);a.ClearHostBossState();
 Check(!a.HasLiveBosses && a.hostBossFrames.Count==0 && a.hostBossStateClearRemaining==0 && a.bossSendTimer==0f && a.TimeLeft()==0f,"host clear");
 Check(b.TimeLeft()==0.025f && b.HasLiveBosses,"second instance unaffected by host clear");
 a.bossChildrenRetirements.Add(9);Check(a.Tick(-1f)=="T" && a.TimeLeft()==1f,"negative dt unchanged arithmetic");
 Check(a.Tick(float.NaN)=="T" && float.IsNaN(a.TimeLeft()),"NaN is not due");
 return checks;
}
}
}
"@
$t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model,$opt)
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([object].Assembly.Location))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1105_'+[guid]::NewGuid().ToString('N'),[Microsoft.CodeAnalysis.SyntaxTree[]]@($t),$refs,$options)
$ms=[IO.MemoryStream]::new()
try {
    $em=$c.Emit($ms); if (!$em.Success) { throw ($em.Diagnostics -join [Environment]::NewLine) }
    $checks=[Reflection.Assembly]::Load($ms.ToArray()).GetType('EtgMultiplayer.Rig').GetMethod('Run').Invoke($null,$null)
} finally { $ms.Dispose() }
Write-Output "PASS W11-05 srcTrees=$($files.Count) core=$($cnt.Core) owner=$($cnt.Owner) rawInside=$($cnt.Raw) callerSites=$($cnt.Call) outsideReads=0 outsideWrites=0 refOut=0 ownerEscapes=0 negative=$negative CSharp5Checks=$checks"
