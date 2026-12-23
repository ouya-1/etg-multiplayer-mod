#requires -Version 7.0
# Offline C#5: run the real state, Begin admission, watchdog and throttle.
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
# Historical slices inline state fields in the plugin. Project the actual Core
# and its owner members, and bind all accesses to that same fixture instance.
function Get-V8GoopMembers($index,$part) {
    $path=$index.get_Item("EtgMultiplayerGoop$part.cs")
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    if ($tree.GetRoot().ContainsDiagnostics) { throw $path }
    $tree.GetRoot().Members[0].Members[0].Members
}
function Add-V8GoopProjection($index,$selected,$fields,$refs) {
    foreach ($node in (Get-V8GoopMembers $index State)) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $fields.Add($node) }
    }
    foreach ($node in (Get-V8GoopMembers $index BaselineRequestCore)) { $selected.Add($node.ToString()) }
    [void]$refs.Remove('goopState')
    $selected.Add('private EtgMultiplayerPlugin goopState { get { return this; } }')
}
if ($MyInvocation.InvocationName -eq '.') { return }
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
$index=Get-H2UnitIndex (Join-Path $PSScriptRoot '../../../src')
$files=@{}
foreach ($name in '','State','BaselineRequestCore','Baseline','DefinitionsSync','Recovery','Causality') {
    $file=$index.get_Item("EtgMultiplayerGoop$name.cs")
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file),$opt)
    if ($tree.GetRoot().ContainsDiagnostics) { throw "Invalid C#5: $file" }
    $files[$name]=$tree.GetRoot().Members[0].Members[0].Members
}
$fields=@(foreach ($m in ($files.State + $files.BaselineRequestCore)) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $m.Modifiers.Text -notcontains 'const' -and $m.Modifiers.Text -notcontains 'static') {
        $m.Declaration.Variables.Identifier.ValueText
    }
})
function Select-R4Members($members,[string]$names) {
    $seen=@{}
    foreach ($id in $names.Split(' ')) {
        $matchesForId=@($members | Where-Object { $_.Identifier.ValueText -ceq $id -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $id -cin $_.Declaration.Variables.Identifier.ValueText) })
        if ($matchesForId.Count -ne 1) {throw "Missing/ambiguous Goop member $id"}
        $node=$matchesForId[0]
        if (!$seen.ContainsKey($node.SpanStart)) { $seen[$node.SpanStart]=$true; $node.ToString() }
    }
}
$storage=@{}
foreach ($type in 'GoopCaptureReplayCore','GoopRepairWatermarkCore','RepairSignatureCore') {
    $owner=@(Get-H2GoopUnitMembers $index $type -NamespaceTypes:($type -cin 'GoopCaptureReplayCore','GoopRepairWatermarkCore') |
        Where-Object {$_.Identifier.ValueText -ceq $type})
    if ($owner.Count -ne 1) {throw "Invalid C#5 owner $type"}
    $storage[$type]=$owner[0].Members
}
# Reassemble the historical 255 storage identities under their actual owners, excluding
# the two new owner references. A lost, duplicate or renamed field still fails this gate.
$logical=@($fields | Where-Object { $_ -cnotin 'Capture','Repair' }) + @(foreach ($group in $storage.Values) {
    foreach ($m in $group) {if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $m.Modifiers.Text -notcontains 'static' -and $m.Modifiers.Text -notcontains 'const') {$m.Declaration.Variables.Identifier.ValueText}}
})
$historical=@(foreach ($part in 'State','BaselineRequestCore') {
    $p=[IO.Path]::GetRelativePath(((Join-Path $PSScriptRoot '../../..')),$index.get_Item("EtgMultiplayerGoop$part.cs")).Replace('\','/')
    $s=git --no-optional-locks -C ((Join-Path $PSScriptRoot '../../..')) show ("380f8a1a:"+$p)
    if ($LASTEXITCODE) {throw "Missing historical Goop layout $part"}
    $unit=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($s -join [char]10),$opt).GetRoot()
    foreach ($m in $unit.Members[0].Members[0].Members) {
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $m.Modifiers.Text -notcontains 'static' -and
            $m.Modifiers.Text -notcontains 'const') {$m.Declaration.Variables.Identifier.ValueText}
    }
})
if ($fields.Count -ne 186 -or @($fields -ceq 'baselineRequest').Count -ne 1 -or
    $historical.Count -ne 255 -or $logical.Count -ne 255 -or (Compare-Object $historical $logical -CaseSensitive)) {
    throw "Goop state fields: direct=$($fields.Count), logical=$($logical.Count)"
}
$body=($files.Values | ForEach-Object { foreach ($member in $_) { $member.ToString() } }) -join [Environment]::NewLine
$body=($body -creplace '(?m)//.*$','').Replace('port.State.','goopState.')
if ($body -cmatch '\bgoopBaselineRequested(?:At)?\s*=(?!=)') { throw 'direct baseline request write' }
foreach ($name in 'ResetForFloor','AcceptBegin','PublishCut','RequestPromptly','SettleGap','TryTakeWant','ArmKeepingThrottle') {
    $expected=if ($name -eq 'ArmKeepingThrottle') {3} else {1}
    if ([regex]::Matches($body,"\bgoopState\.$name\(").Count -ne $expected) { throw "wrong command count: $name" }
}
function Method($file,$id) {
    $match=@($files[$file] | Where-Object { $_.Identifier.ValueText -ceq $id })
    if ($match.Count -ne 1) { throw $id }
    $source = $match[0].ToString()
    if ($file -cne 'Recovery') { return $source }
    $source.Replace('internal static ','').Replace('Port port, ','').Replace('(Port port)','()').
        Replace('port.State.','goopState.').Replace('RequestGoopReplay(port, ','RequestGoopReplay(').
        Replace('GoopCut(port)','GoopCut()').Replace('port.','').Replace('Port.','')
}
$repair=Method Recovery TickGoopRepair
$tail=$repair.Substring($repair.IndexOf('SendResult result = TrySend(')).
    Replace('BuildRequest((ushort)myFloor, GoopCut(), want, ProtocolRevision));',
        'BuildRequest((ushort)myFloor, GoopCut(), want, ProtocolRevision), manualPeer);').
    Replace('SendResult result = TrySend(', 'SendResult result = TrySendWorldPacketToPeer(')
$table=$body -cmatch '(?s)if \(clientGoopBaselineId == 0 && clientGoopBaselineParts\.Count > 0\)\s*\{\s*goopState\.ArmKeepingThrottle\(\);\s*RequestGoopReplay\("baseline-begin-missing"\);\s*\}'
if (!$table) { throw 'missing definition gate' }
$onTable=$Matches[0]
$captureMembers=(Select-R4Members $storage.GoopCaptureReplayCore 'goopSnapshotRequired goopDefinitionTableNeed appliedGoopOpPrefix goopNextExpectedOpId SnapshotRequired DefinitionTableNeed AppliedGoopOpPrefix NextExpectedOpId RequireSnapshot RequireDefinitions') -join [char]10
$stateOwners=(Select-R4Members $files.State 'Capture Repair goopNextExpectedOpId') -join [char]10
$receiptOwner=Select-R4Members $files.Baseline 'baselineReceipts'
if ($repair -cnotmatch 'var repair = goopState\.Repair;') {throw 'Goop repair tail alias'}
$code=@(
@'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
'@
    "internal sealed class GoopCaptureReplayCore { $captureMembers }"
    "internal sealed partial class EtgMultiplayerGoopState { $stateOwners"
@'
    internal long goopRepairBaselineAckWhileBusy,goopBaselineRequestsSuppressed,goopDefinitionAsks,goopReplayRequests,goopGapDetected;
    internal List<int> goopUnresolvedOpIds=new List<int>(),goopDefinitions=new List<int>();
    internal Clock goopClock=new Clock();
}
class Clock { internal float AgeSince(uint tick){return 0;} }
static class Time { internal static float unscaledTime; }
static class BraveTime { internal static float ScaledTimeSinceStartup; }
enum GoopWireError {None}
enum SendResult {Sent,BufferConsumed,WouldBlock}
static class GoopWire {
    internal const byte RequestWantDefinitions=4;
    internal static bool ValidateBaselineBegin(byte[] p,int rev,out uint id,out uint tick,out int count,out GoopWireError error) {
        id=p[0]; tick=p[1]; count=p[2]; error=GoopWireError.None; return id!=0;
    }
    internal static ulong ReadUInt64(byte[] p,int at){return at==16?1UL:0UL;}
    internal static uint ReadUInt32(byte[] p,int at){return 0;}
    internal static byte[] BuildRequest(ushort f,uint cut,byte want,int rev){return null;}
    internal static byte[] BuildBaselineApplied(uint id,ushort floor,int cells,uint hash,byte rev){throw new NotSupportedException();}
    internal static byte[] WriteBaselineApplied(byte[] packet, uint id, ushort floor, int cells, uint hash, byte rev){throw new NotSupportedException();}
}
class Probe {
    readonly EtgMultiplayerGoopState goopState=new EtgMultiplayerGoopState();
    const int ProtocolRevision=255,myFloor=1,manualPeer=0;
    bool IsClient=true,sessionStarted=true;
    int sessionEpoch=1,GoopInstallQueued,goopBaselineInstallStallLogged,clientGoopBaselineChunks,clientGoopBaselineFloor;
    int goopBaselineShapeRejects,goopBaselineStaleDrops,goopBaselineRepeatsIgnored,goopBaselineBackpressureRejects,goopBaselineAssemblyTimeouts;
    uint clientGoopBaselineId,clientGoopBaselineBeginTick,clientGoopBaselineSnapshotTick,clientGoopBaselineDecodedCells;
    uint clientGoopBaselineReceivedCells,goopBaselineKeepForId,clientGoopBaselineHash;
    ulong clientGoopBaselineOpCut,clientGoopBaselineDefinitionHash;
    float clientGoopBaselineSampleAt,clientGoopBaselineExtraAge,clientGoopBaselineAt,goopBaselineProgressAt;
    byte clientGoopBaselinePhase;
    object goopBaselineKeep;
    List<uint> clientGoopBaselineParts=new List<uint>(),clientGoopBaselineVerifiedIds=new List<uint>();
    void GoopBaselineReleaseClaim(){} void ClearPendingGoopBaselineRefusal(){} void ClearGoopChunkInboundQueue(){}
    void ResetGoopBaselineInstallLedger(){} void LogBoth(string s){}
    ulong GoopDefinitionTableFingerprint(){return 1;}
    string last; void RequestGoopReplay(string s){last=s;}
    uint GoopCut(){return 0;}
    SendResult next;
    SendResult TrySendWorldPacketToPeer(byte[] b,int peer){return next;}
    static int checks;
    static void Check(bool ok,string test){checks++;if(!ok)throw new Exception(test);}
'@
    foreach ($m in ($files[''] + $files.Baseline)) {
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $m.Declaration.Variables.Identifier.ValueText -cmatch '^GoopBaseline(RepeatSeconds|AssemblyTtlSeconds|Phase\w+|InstallCellsPerFrame)$') { $m.ToString() }
    }
    $receiptOwner
    Method Recovery GoopBaselineWantAllowed
    Method Recovery RequestGoopBaseline
    Method Recovery GoopRepairSettled
    Method Baseline HandleGoopBaselineBegin
    Method Baseline TickGoopBaselineWatchdog
    "void OnTable() { $onTable }"
    "void Tail(float now,byte want) { var repair = goopState.Repair; $tail"
@'
    void Test(){
        var s=goopState;
        var other=new Probe().goopState;
        Check(!s.goopBaselineRequested && s.goopBaselineRequestedAt==-1000f,"initial");
        RequestGoopBaseline("initial");
        Check(s.goopBaselineRequested && GoopBaselineWantAllowed(0),"prompt");
        Check(!other.goopBaselineRequested && other.goopBaselineRequestedAt==-1000f,"independent");
        s.RequestPromptly();
        Check(!GoopBaselineWantAllowed(1.4999999f) && s.goopBaselineRequestedAt==0,"repeat before");
        Check(GoopBaselineWantAllowed(1.5f) && s.goopBaselineRequestedAt==1.5f,"repeat equal");
        clientGoopBaselineId=1;
        foreach(byte phase in new byte[]{GoopBaselinePhaseInstalling,GoopBaselinePhaseCommitting}){
            clientGoopBaselinePhase=phase;
            Check(!GoopBaselineWantAllowed(5),"busy");
        }
        Check(s.goopRepairBaselineAckWhileBusy==2 && s.goopBaselineRequestsSuppressed==1 && s.goopBaselineRequestedAt==1.5f,"accounting");
        GoopRepairSettled(); Check(s.goopBaselineRequested,"in flight");
        clientGoopBaselineId=0; GoopRepairSettled(); Check(!s.goopBaselineRequested,"settled");
        s.Capture.RequireSnapshot(); GoopRepairSettled(); Check(s.goopBaselineRequested,"gap");
        s.PublishCut(); Check(!s.goopBaselineRequested && s.goopBaselineRequestedAt==1.5f,"cut");
        HandleGoopBaselineBegin(new byte[]{1,1,1});
        Check(last=="baseline-table" && !s.goopBaselineRequested,"no table");
        OnTable();Check(!s.goopBaselineRequested,"no parts");
        clientGoopBaselineParts.Add(1);OnTable();
        Check(last=="baseline-begin-missing" && s.goopBaselineRequested && !GoopBaselineWantAllowed(2),"parts keep throttle");
        s.goopDefinitions.Add(1); GoopInstallQueued=GoopBaselineInstallCellsPerFrame*8+1;
        HandleGoopBaselineBegin(new byte[]{0,1,1});Check(s.goopBaselineRequested && clientGoopBaselineId==0,"reject");
        HandleGoopBaselineBegin(new byte[]{1,1,1});
        Check(clientGoopBaselineId==1 && !s.goopBaselineRequested && s.goopBaselineRequestedAt==1.5f,"requested bypass");
        HandleGoopBaselineBegin(new byte[]{2,1,1});Check(goopBaselineBackpressureRejects==1 && clientGoopBaselineId==1,"unsolicited");
        Time.unscaledTime=2.9999998f; TickGoopBaselineWatchdog();Check(!s.goopBaselineRequested,"before ttl");
        Time.unscaledTime=3; TickGoopBaselineWatchdog();TickGoopBaselineWatchdog();
        Check(s.goopBaselineRequested && goopBaselineAssemblyTimeouts==1 && s.goopBaselineRequestedAt==-1000f,"equal ttl");
        Check(GoopBaselineWantAllowed(3),"prompt reset");
        HandleGoopBaselineBegin(new byte[]{1,1,1});HandleGoopBaselineBegin(new byte[]{1,2,1});
        Check(s.goopBaselineRequested && goopBaselineProgressAt==0 && s.goopBaselineRequestedAt==3,"duplicate and shape");
        HandleGoopBaselineBegin(new byte[]{2,1,0});
        Check(!s.goopBaselineRequested && clientGoopBaselineId==2 && goopBaselineProgressAt==3,"replacement");
        Time.unscaledTime=6; TickGoopBaselineWatchdog();Check(s.goopBaselineRequested && goopBaselineAssemblyTimeouts==2,"end");
        s.TryTakeWant(6,1.5f); s.ResetForFloor();Check(!s.goopBaselineRequested && s.goopBaselineRequestedAt==-1000f,"floor");
        s.Repair.AwaitBaselineTail(); s.goopDefinitionAsks=1; next=SendResult.WouldBlock; Tail(6,4);
        Check(s.Repair.Pending && s.Capture.DefinitionTableNeed && s.goopDefinitionAsks==0 && s.Repair.TailPending,"tail blocked");
        foreach(SendResult r in new SendResult[]{SendResult.Sent,SendResult.BufferConsumed}){
            next=r;Tail(6,0);Check(!s.Repair.Pending && s.Repair.TailPending && s.Repair.NextAt==7.5f,"tail accepted");
        }
    }
    public static int Main(){
        new Probe().Test();Console.WriteLine("V8-R4 checks={0} failures=0 stateFields=255 direct=186 writes=0 C#5/CoreCLR",checks);return 0;
    }
} }
'@
) -join [Environment]::NewLine
Invoke-H2Fixture V8R4 $code @($index.get_Item('EtgMultiplayerGoopBaselineRequestCore.cs'),$index.get_Item('EtgMultiplayerGoopBaselineReceiptCore.cs'),
    $index.get_Item('EtgMultiplayerGoopRepairWatermarkCore.cs'))
