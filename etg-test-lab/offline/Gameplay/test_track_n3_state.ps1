#requires -Version 7.0
# N3: in-memory C# 5 projections only. No generated source, executable or temp output.
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Resolve-N3Source([string]$root,[string]$name) {
    $files = @(Get-ChildItem -LiteralPath $root -Recurse -File -Filter $name | Where-Object Name -ceq $name)
    if ($files.Count -ne 1) { throw "Expected one $name, found $($files.Count)" }
    $files[0].FullName
}

function Invoke-N3Fixture([string[]]$code,[string]$main) {
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($unit in $code) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($unit,$parse,"unit$($unit.Length).cs")
    })
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($path in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
        if ([IO.Path]::GetFileName($path) -match '^(System\..*|Microsoft\.Win32\.Primitives)\.dll$') {
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)
        }
    })
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName($main).WithOptimizationLevel(
        [Microsoft.CodeAnalysis.OptimizationLevel]::Release)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('N3'+[guid]::NewGuid().ToString('N'),$trees,$refs,$opts)
    $stream = [IO.MemoryStream]::new()
    $log = [IO.StringWriter]::new()
    $stdout = [Console]::Out
    try {
        $emit = $comp.Emit($stream)
        if (!$emit.Success) {
            $errors = @($emit.Diagnostics | Where-Object { $_.Severity -eq 'Error' })
            throw ("C# 5 compilation failed: " + ($errors -join [Environment]::NewLine))
        }
        $assembly = [Reflection.Assembly]::Load($stream.ToArray())
        [Console]::SetOut($log)
        $rc = $assembly.EntryPoint.Invoke($null,$null)
        [pscustomobject]@{ ExitCode = $rc; Lines = $log.ToString().TrimEnd() -split '\r?\n' }
    } finally {
        [Console]::SetOut($stdout)
        $log.Dispose()
        $stream.Dispose()
    }
}

if ($MyInvocation.InvocationName -eq '.') { return }

$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $repo 'src'
# Exact retired direct-storage identifiers (DeathStream 24, GhostShots 20, GunSoulWorldRecovery 8).
# Their spelling is the regression surface; historical field totals and declaration order are not.
$movedNames = @"
deathStreamSeq deathAckBySlot deathRedeliverNextAt nextDeathConsume deathStreamHold deathStreamGapSince
deathStreamBaselineSince deathStreamMinObservedSeq deathStreamBaselinePacket deathAckDirty deathAckNextSendAt
deathAckLastSent deathStreamAccepted deathStreamDuplicates deathStreamRefused deathStreamHeld deathStreamConsumed
deathStreamAbandons deathStreamRedeliveries deathStreamRedeliverPasses deathStreamAcksSent deathStreamAcksReceived
deathStreamAckRegressions deathStreamDiagScratch
ghostShots clientEndedGhostShotSeq clientSlotClearedSeq ghostShotBodies ghostShotEmitters scratchGhostShots
scratchGhostShotFrames ghostShotStatePackets scratchGhostShotClear nextGhostShotId localGhostShotSequence
ghostShotSampleSequence receivedGhostShotSequenceKnown ghostShotTime nextLocalGhostShotAt ghostShotSendTimer
ghostShotStateFrame ghostShotIntents ghostShotHits ghostShotBlocked
gunSoulWorldHistory gunSoulWorldObjects gunSoulWorldPending gunSoulWorldEnd gunSoulWorldObjectSequence
gunSoulOnlineRevival gunSoulOnlineRevivalFailed gunSoulWorldRequestAt
"@ -split '\s+' | Where-Object { $_ }
if ($movedNames.Count -ne 52 -or @($movedNames | Sort-Object -CaseSensitive -Unique).Count -ne 52) { throw 'Expected 52 distinct N3 field names' }

function Assert-N3NoDirectMovedFields([string]$sourceRoot, [string[]]$names) {
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $count = 0
    foreach ($file in Get-ChildItem -LiteralPath $sourceRoot -Recurse -File -Force -Filter '*.cs') {
        if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked N3 source: $file" }
        $text = [IO.File]::ReadAllText($file.FullName)
        if ($text -cnotmatch 'EtgMultiplayerPlugin|\\[uU]') { continue }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $parse, $file.FullName)
        foreach ($ns in $tree.GetRoot().Members) {
            if ($ns -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
                $ns.Name.Identifier.ValueText -cne 'EtgMultiplayer') { continue }
            foreach ($part in $ns.Members) {
                if ($part -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
                    $part.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or $part.TypeParameterList -or
                    $part.Modifiers.Text -cnotcontains 'partial') { continue }
                $count++
                foreach ($field in $part.Members) {
                    if ($field -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { continue }
                    foreach ($var in $field.Declaration.Variables) {
                        $name = $var.Identifier.ValueText
                        if ($name -cin $names) {
                            $path = [IO.Path]::GetRelativePath($repo, $file.FullName).Replace('\','/')
                            $line = $tree.GetLineSpan($var.Span).StartLinePosition.Line + 1
                            throw "Migrated N3 field on EtgMultiplayer.EtgMultiplayerPlugin: $name at ${path}:$line"
                        }
                    }
                }
            }
        }
    }
    if (!$count) { throw 'No EtgMultiplayer.EtgMultiplayerPlugin partials found' }
    $count
}
$pluginPartials = Assert-N3NoDirectMovedFields $src $movedNames

function Read-N3Owner([string]$unit,[string]$owner) {
    $path = Resolve-N3Source $src "EtgMultiplayer$unit.cs"
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path),$parse)
    if ($tree.GetRoot().ContainsDiagnostics) { throw "C# 5 syntax $unit" }
    $types = @($tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq $owner })
    if ($types.Count -ne 1) { throw "Candidate owner $unit / $owner" }
    $types[0]
}
# Keep the live holder contract; runtime isolation and reset checks below use these same bindings.
foreach ($row in @(
    'BossRevival DeathStreamState deathStreamState'
    'GhostDamage GhostShotState ghostShotState'
    'GunSoulWorld GunSoulWorldRecoveryState gunSoulWorldState'
)) {
    $unit,$holder,$id = $row.Split(' ')
    $live = Read-N3Owner $unit 'EtgMultiplayerPlugin'
    $state = @($live.Members | Where-Object { $_.Identifier.ValueText -ceq $holder })
    $binding = @($live.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains $id
    })
    if ($state.Count -ne 1 -or $binding.Count -ne 1 -or ($binding[0].Modifiers.Text -join ' ') -cne 'private readonly' -or
        $binding[0].Declaration.Type.ToString() -cne $holder -or 'sealed' -notin $state[0].Modifiers.Text) {
        throw "Live owner $holder"
    }
}
function Select-Members($owner,[string[]]$names) {
    foreach ($name in $names) {
        $nodes = @($owner.Members | Where-Object {
            $null -eq $_.ExplicitInterfaceSpecifier -and
                ($_.Identifier.ValueText -ceq $name -or $name -cin $_.Declaration.Variables.Identifier.ValueText) })
        if ($nodes.Count -ne 1) { throw "Projection $name" }
        $nodes[0].ToString()
    }
}
function Project-N3Type($type,[string]$names,[string]$extra='') {
    $body = (Select-Members $type ($names -split ' ')) -join "`n"
    "$($type.Modifiers) $($type.Keyword) $($type.Identifier) {$body`n$extra}"
}
function Nested($type,$name) { @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name })[0] }
$death = Read-N3Owner BossRevival EtgMultiplayerPlugin
$ghost = Read-N3Owner GhostDamage EtgMultiplayerPlugin
$world = Read-N3Owner GunSoulWorld EtgMultiplayerPlugin
$reset = Read-N3Owner GunSoulReset EtgMultiplayerPlugin
$service = Read-N3Owner GunSoulResetOwnershipCore GunSoulResetOwnershipService
$plan = Project-N3Type (Nested $service GunSoulResetPlan) 'liveFrame poofKey frame steps running'
$members = @(
    Select-Members $death @('DeathStreamState','deathStreamState','ClearDeathStreamState','NextDeathStreamSeq')
    Project-N3Type (Nested $death DeathStreamPort) 'owner DeathStreamPort State Streams Session ClearRecent Log'
    Select-Members $ghost @('GhostShotState','ghostShotState','ghostShotReceiveSequence','GhostShotData','GhostShotSequence','GhostShotClient','GhostShotLocalSlot','ClearGhostShots')
    Select-Members $world @('GunSoulWorldObject','GunSoulWorldTransfer','GunSoulWorldReceipt','gunSoulWorldState','gunSoulWorldProgress','gunSoulWorldAppliedPlans','gunSoulWorldReceipts','gunSoulRecoveryResults','GunSoulOnlineWorldReceiptCore','gunSoulOnlineReceipt','ReceiveGunSoulWorldFrame','ReplayGunSoulWorldHistory','CompleteGunSoulWorldRecovery','ClearGunSoulWorldRecovery')
    Project-N3Type (Nested $world GunSoulWorldRecoveryState) 'gunSoulWorldHistory gunSoulWorldObjects gunSoulWorldPending gunSoulWorldEnd gunSoulWorldObjectSequence gunSoulOnlineRevival gunSoulOnlineRevivalFailed gunSoulWorldRequestAt progress gunSoulWorldPendingLive gunSoulWorldRecoveryRoutine HistoryApplied RecordAppliedHistory FinishReplay ReceiveFrame CompleteRecovery ClearRecovery'
    Project-N3Type (Nested $world GunSoulWorldRecoveryPort) 'owner GunSoulWorldRecoveryPort State End Pending Results AppliedTopology CompletedSequence PlanApplied StopRoutine' 'internal void Retire(GunSoulResetWire.Step step) { owner.ApplyGunSoulWorldRetirement(step); }'
    Select-Members $reset @('gunSoulResetOwnership','gunSoulCompletedSequence')
    Project-N3Type (Nested $reset GunSoulResetHost) 'owner GunSoulResetHost World RecordAppliedHistory FinishReplay MarkPlanApplied' 'internal void ResetRooms(){owner.replays++;}'
)
$deathService = Read-N3Owner DeathStream DeathStreamReplication
$liveServices = @(
    Project-N3Type $deathService 'NextDeathStreamSeq ClearDeathStreamState'
    Project-N3Type (Read-N3Owner GhostShots GhostShotReplication) 'GhostShot GhostShotEmitter GhostShotReceiveSequenceCore ClearGhostShots' 'static void EndGhostShot(EtgMultiplayerPlugin host,GhostShot shot,byte outcome){throw new Exception("empty clear only");}'
    Project-N3Type (Read-N3Owner Protocol SourceTickCodec) 'IsNewer'
    (Read-N3Owner GunSoulWorldReplayProgressCore GunSoulWorldReplayProgressCore).ToString()
    Project-N3Type (Read-N3Owner GunSoulWorldRecovery GunSoulWorldRecoveryFlow) 'ReceiveFrame'
    Project-N3Type $service 'gunSoulSequence gunSoulReset CompletedSequence ReplayGunSoulWorldHistory' ($plan + ' static void GunSoulResetRooms(GunSoulResetHost host, RoomHandler room){host.ResetRooms();}')
)
$probe = @'
using System;
using System.Text;
using System.Collections;
using System.Collections.Generic;
using DeathPort = EtgMultiplayer.EtgMultiplayerPlugin.DeathStreamPort;
using DeathState = EtgMultiplayer.EtgMultiplayerPlugin.DeathStreamState;
using GhostShot = EtgMultiplayer.GhostShotReplication.GhostShot;
using GhostShotEmitter = EtgMultiplayer.GhostShotReplication.GhostShotEmitter;
using GhostShotReceiveSequenceCore = EtgMultiplayer.GhostShotReplication.GhostShotReceiveSequenceCore;
using GunSoulWorldRecoveryPort = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulWorldRecoveryPort;
using GunSoulWorldTransfer = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulWorldTransfer;
using GunSoulResetHost = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetHost;
namespace EtgMultiplayer {
__SERVICES__
internal class GameObject {}
internal class RoomHandler {}
internal class tk2dBaseSprite {}
internal class Material {}
internal class SpeculativeRigidbody {}
internal struct Vector2 {}
internal struct GhostShotFrame { public int Slot; }
internal static class GhostShotWire { public const int MaxStateRecords=32; public const byte Cleared=0; }
internal class ReliableStreamRegistry {public int DropWhere(Guid a,Guid b,int c,int d){return 0;}}
internal static class TransactionDomains {public const int Death=1;}
public partial class EtgMultiplayerPlugin {
    __MEMBERS__
    class Peer {}
    bool IsClient;
    int mySlot;
    Guid wireSessionId;
    ReliableStreamRegistry blankStreams=new ReliableStreamRegistry();
    List<int> recentDeathDescriptors=new List<int>();
    void LogBoth(string message){}
    class GunSoulRecovery {}
    uint drillRoomAppliedSequence;
    int replays;
    void StopCoroutine(IEnumerator routine){throw new Exception("unexpected stop");}
    void ApplyGunSoulWorldRetirement(GunSoulResetWire.Step step){throw new Exception("no retirements");}
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    void Hot(){
        Check(NextDeathStreamSeq()==1U,"death stream sequence restarts after floor clear");
        ClearDeathStreamState();
        ClearGhostShots();
        CompleteGunSoulWorldRecovery();
    }
    void Test(){
        var b=new EtgMultiplayerPlugin();
        var d=deathStreamState;var g=ghostShotState;var w=gunSoulWorldState;
        Check(d!=b.deathStreamState && g!=b.ghostShotState && w!=b.gunSoulWorldState,"instance ownership");
        Check(d.nextDeathConsume==1 && d.deathStreamGapSince==-1 && d.deathStreamBaselineSince==-1 &&
            d.deathAckLastSent==-9999 && g.ghostShotStateFrame==-1,"sentinels");
        uint first=NextDeathStreamSeq(), second=NextDeathStreamSeq();
        Check(first==1U && second==2U,"death stream consecutive sequence");
        d.deathStreamHold.Add(3,new byte[1]);d.deathStreamAccepted=8;d.deathStreamGapSince=7;
        d.deathAckLastSent=6;d.nextDeathConsume=4;d.deathAckDirty=true;
        g.ghostShotStateFrame=23;Check(GhostShotSequence.TryReceiveState(36,g), "seed ghost sequence");
        g.clientSlotClearedSeq.Add(1,23);
        ClearDeathStreamState();
        Hot();Hot();
        Check(d.deathStreamHold.Count==0 && d.deathStreamAccepted==8 && d.deathStreamGapSince==-1 &&
            d.deathAckLastSent==6 && !d.deathAckDirty && d.nextDeathConsume==1 && d.deathStreamSeq==0,"floor reset");
        Check(g.ghostShotStateFrame==-1 && !g.receivedGhostShotSequenceKnown && GhostShotSequence.Current==36 &&
            g.clientSlotClearedSeq.Count==0,"ghost reset");
        var frame=new GunSoulResetWire.Frame{history=1,sequence=8,mode=GunSoulResetWire.History};
        ReceiveGunSoulWorldFrame(frame);ReceiveGunSoulWorldFrame(frame);
        var transfer=w.gunSoulWorldPending[1];
        Check(transfer.received==1 && b.gunSoulWorldState.gunSoulWorldPending.Count==0,"duplicate part");
        var replay=ReplayGunSoulWorldHistory(transfer,true);
        Check(replay.MoveNext() && replays==1 && w.HistoryApplied==0,"replay yield");
        Check(!replay.MoveNext() && w.HistoryApplied==1 && gunSoulRecoveryResults.Count==1,"replay commit");
        ReceiveGunSoulWorldFrame(frame);
        Check(w.gunSoulWorldPending.Count==0 && gunSoulCompletedSequence==8,"late replay blocked");
        ClearGunSoulWorldRecovery();ClearGunSoulWorldRecovery();
        Check(w.HistoryApplied==0 && gunSoulRecoveryResults.Count==0 && gunSoulWorldAppliedPlans.Count==0,"clear");
        for(int i=0;i<2048;i++)Hot();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<8192;i++)Hot();
        long delta=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(delta==0 && d==deathStreamState && g==ghostShotState && w==gunSoulWorldState,"hot reset allocation");
        Console.WriteLine("PASS isolation, reset, replay; warmed hot iterations=8192 bytes="+delta);
    }
    public static int Main(){new EtgMultiplayerPlugin().Test();return 0;}
}}
'@
$wire = [IO.File]::ReadAllText((Resolve-N3Source $src 'EtgMultiplayerGunSoulResetWire.cs'))
$parts = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($wire).GetRoot().Members[0].Members[0]
$types = ($parts.Members | Where-Object { 'const' -in $_.Modifiers.Text -or $_.Identifier.ValueText -in 'Step','Frame' } | ForEach-Object ToString) -join "`n"
$liveUnit = $probe.Replace('__MEMBERS__',($members -join "`n")).Replace('__SERVICES__',($liveServices -join "`n"))
$wireUnit = "using System; using System.Collections.Generic; namespace EtgMultiplayer {static class GunSoulResetWire {$types}}"
$main = 'EtgMultiplayer.EtgMultiplayerPlugin'
$run = Invoke-N3Fixture @($liveUnit,$wireUnit) $main
$run.Lines
if ($run.ExitCode -ne 0) { throw 'N3 projection' }

# Mutate the current sender method in memory; a compile error or an unrelated failure is not a kill.
$next = @($deathService.Members | Where-Object { $_.Identifier.ValueText -ceq 'NextDeathStreamSeq' })[0]
$arg = $next.ParameterList.Parameters[0].Identifier.Text
$noIncrement = $next.WithBody([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement("{ return $arg.deathStreamSeq; }"))
$mutantUnit = $liveUnit.Replace($next.ToString(),$noIncrement.ToString())
if ($mutantUnit -ceq $liveUnit) { throw 'Death stream sender mutation not applied' }
try {
    $null = Invoke-N3Fixture @($mutantUnit,$wireUnit) $main
    throw 'Surviving death stream no-increment mutant'
} catch {
    if ($_.Exception.GetBaseException().Message -cne 'death stream consecutive sequence') { throw }
    'PASS caught death-stream-no-increment: death stream consecutive sequence'
}
foreach ($script in 'test_reconnect_broadcast_streams','test_ghost_shot_delivery','test_plan_2311_w1_g1_ghost_shots',
        'test_plan_2311_w2_g1_ghost_seat_dedup','test_r15_a_world') {
    & pwsh -NoProfile -File (Join-Path $PSScriptRoot $(switch -Exact ($script) { 'test_plan_2311_w2_g1_ghost_seat_dedup' {'../Session/test_plan_2311_w2_g1_ghost_seat_dedup.ps1';break} 'test_r15_a_world' {'../Networking/test_r15_a_world.ps1';break} 'test_reconnect_broadcast_streams' {'../Session/test_reconnect_broadcast_streams.ps1';break} default {"$script.ps1"} }))
    if ($LASTEXITCODE -ne 0) { throw "$script failed" }
}
foreach ($mutation in 'drop-all','host-generation','adapter-host') {
    $log = & pwsh -NoProfile -File (Join-Path $PSScriptRoot '../Session/test_reconnect_broadcast_streams.ps1') -NegativeControl $mutation
    if ($LASTEXITCODE -ne 0 -or 'EXPECTED_BEHAVIOR_FAILURE' -notin $log) { throw "Negative control $mutation" }
    "PASS caught $mutation"
}
"PASS N3 forbiddenFields=$($movedNames.Count) pluginPartials=$pluginPartials holders=3 legacy=5 negative=4 (reconnect=3, death-stream=1)"
