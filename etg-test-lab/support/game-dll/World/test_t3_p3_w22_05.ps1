#requires -Version 7.0
$ErrorActionPreference='Stop'
$root=(Join-Path $PSScriptRoot '../../../..')
$flowPath=Join-Path $root 'src/World/EtgMultiplayerShrineTransactions.cs'
$hostPath=Join-Path $root 'src/World/EtgMultiplayerShrines.cs'
$flow=[IO.File]::ReadAllText($flowPath)
$hostText=[IO.File]::ReadAllText($hostPath)
if($flow -match '\bpartial class EtgMultiplayerPlugin\b' -or $flow -notmatch '\binternal sealed class ShrineTransactionCoordinator\b'){throw 'Shrine transaction ownership'}
function Ordered([string]$source,[string]$method,[string[]]$parts){
    $hdr=[regex]::Match($source,'(?m)^        (?:internal|private) (?:static )?[^(\r\n]+ '+[regex]::Escape($method)+'\(')
    if(!$hdr.Success){throw "Missing $method"}
    $end=$source.IndexOf(([string][char]10+'        }'),$hdr.Index,[StringComparison]::Ordinal)
    $cursor=$hdr.Index
    foreach($part in $parts){
        $cursor=$source.IndexOf($part,$cursor,[StringComparison]::Ordinal)
        if($cursor -lt 0 -or $cursor -gt $end){throw "$method missing or misordered: $part"}
        $cursor+=$part.Length
    }
}
Ordered $flow 'GateShrineTransaction' @('ShrineLeaseCurrent(port, lease)','ShrineDecision decision','decision.duplicate','shrineTransactions.Add','BeginShrineNative')
Ordered $flow 'ShrineLeaseCurrent' @('ReferenceEquals(lease.lifetime','lease.localSlot !=','current.connectionGeneration != lease.hostGeneration','owner.assignedSlot != lease.ownerSlot','owner.connectionGeneration != lease.ownerGeneration')
Ordered $flow 'FinishShrineNative' @('if (invocation.finished) return','invocation.finished = true','ShrineNativePaymentRejected(invocation) ? ShrineUseKind.Cancel','port.shrineLedger.Decide','finally { EndShrineNative')
Ordered $flow 'ApplyShrineStateReplay' @('if (entry.attempted) return entry.done','pending.lease.localSlot == entry.key.slot','if (!accepted.stateAttempted)','accepted.stateAttempted = true','port.ApplyShrineConsumedLocally')
Ordered $flow 'RestoreShrineSettlements' @('ShrineSettlementIdentityCurrent','original.CopyForSettlement','retiredShrineSettlements.Remove','port.pendingShrineUses.Add','port.RequestShrineOutcome')
if($hostText -notmatch '(?s)try \{ return original\.MoveNext\(\); \}\s+finally\s+\{.+?FinishShrineConversationStep\(step\);'){throw 'Native conversation release lost its finally'}

$ErrorActionPreference='Stop'
$rows=[IO.File]::ReadAllLines((Join-Path $root 'build/product-compile.rsp'))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$par=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$ts=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$rs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($row in $rows){
 $v=$row.Trim('"')
 if($v.EndsWith('.cs') -and [IO.File]::Exists($v)){
  $ts.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($v),$par,$v))
 } elseif($v.StartsWith('-r:')){
  $rs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($v.Substring(3)))
 }
}
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithAllowUnsafe($true)
$c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PitSweepVerification',$ts,$rs,$opt)
$errs=@(foreach($t in $ts){if($t.FilePath -match 'EtgMultiplayer(ShrineTransactions|Shrines)\.cs$'){ $c.GetSemanticModel($t).GetDiagnostics() | Where-Object Severity -eq Error }})
if($errs.Count){throw (($errs | ForEach-Object ToString) -join [Environment]::NewLine)}
'PASS: modified files compile semantically against the C#5 product sources and references'

'PASS W22-05: reservation/replay, old generation, seat change, payment rejection, late settlement, and conversation release ordering.'

function Product-Method([string]$source,[string]$name,[int]$indent=8) {
    $spaces=' '*$indent
    $m=[regex]::Match($source,'(?m)^'+$spaces+'(?:internal|private|public) [^(\r\n]+ '+[regex]::Escape($name)+'\(')
    if(!$m.Success){throw "Cannot project $name"}
    $e=$source.IndexOf(([string][char]10+$spaces+'}'),$m.Index,[StringComparison]::Ordinal)
    if($e -lt 0){throw "Cannot find the end of $name"}
    return $source.Substring($m.Index,$e+$spaces.Length+2-$m.Index)
}
$target=(Product-Method $flow 'ShrineDeliveryTargetCurrent').Replace('internal bool','internal static bool')
$payment=Product-Method $flow 'ShrineNativePaymentRejected'
$due=Product-Method $flow 'ShrineReplayDue'
$reopen=Product-Method $flow 'ReopenShrineReplay'
$settlement=Product-Method $hostText 'CopyForSettlement' 12
$caseSource=@"
using System;
using System.Collections.Generic;
public static class W2205ShrineCases
{
    internal struct PeerHandle
    {
        public int id;
    }
    internal sealed class Peer
    {
        public PeerHandle handle;
        public int assignedSlot;
        public uint originBinding, connectionGeneration;
        public Guid participantId;
    }
    internal sealed class ShrineDeliveryTarget
    {
        public bool retired;
        public Peer peer, identity;
        public PeerHandle handle, identityHandle;
        public int slot;
        public uint binding, generation, identityGeneration;
        public Guid participant;
    }
    internal sealed class ShrineController
    {
        public bool takesCurrentGun;
        public int uses;
    }
    internal sealed class ShrineNativeInvocation
    {
        public object shrine;
        public bool costRejected;
        public int usesAtEntry;
    }
    internal sealed class ShrineReplayEntry
    {
        public bool attempted, done, failed;
        public float nextAttemptAt, queuedAt, retryDelay;
    }
    internal static class Time
    {
        public static float unscaledTime;
    }
    internal sealed class Port
    {
        public readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        public readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        public const float ShrineReplayLifetime = 10f;
        public static int ShrineUseCountOf(ShrineController c) { return c.uses; }
        public bool RemoteIdentityAdmitted(int slot, uint binding, Peer p)
        {
            return p.assignedSlot == slot && p.originBinding == binding;
        }
    }
    internal sealed class ShrineLease { }
    internal sealed class PendingShrineInteraction
    {
        public ShrineLease lease;
        public bool settlementOnly, effectQueued, admitting, effectStarted, effectDone, cancelled, committed, relayReceived, failed;
        public object conversation;
        $settlement
    }

    $target
    $payment
    $due
    $reopen

    private static void Check(bool passed, string scenario)
    {
        if (!passed) throw new InvalidOperationException(scenario);
    }
    public static void Run()
    {
        var port = new Port();
        var participant = Guid.NewGuid();
        var handle = new PeerHandle { id = 1 };
        var p = new Peer { handle = handle, assignedSlot = 2, originBinding = 9, connectionGeneration = 3, participantId = participant };
        var i = new Peer { handle = handle, assignedSlot = 2, originBinding = 9, connectionGeneration = 7, participantId = participant };
        var snapshot = new ShrineDeliveryTarget { peer = p, identity = i, handle = handle, identityHandle = handle, slot = 2, binding = 9, generation = 3, identityGeneration = 7, participant = participant };
        port.peers.Add(handle,p);
        port.remotePlayers.Add(2,i);
        Check(ShrineDeliveryTargetCurrent(port,snapshot),"current audience accepted");
        p.connectionGeneration++;
        Check(!ShrineDeliveryTargetCurrent(port,snapshot),"old transport generation rejected");
        p.connectionGeneration--;
        i.connectionGeneration++;
        Check(!ShrineDeliveryTargetCurrent(port,snapshot),"old identity generation rejected");
        i.connectionGeneration--;
        i.assignedSlot=1;
        Check(!ShrineDeliveryTargetCurrent(port,snapshot),"identity moved seats; old audience rejected");
        i.assignedSlot=2;
        p.assignedSlot=1;
        Check(!ShrineDeliveryTargetCurrent(port,snapshot),"transport moved seats; old audience rejected");
        p.assignedSlot=2;
        Check(ShrineDeliveryTargetCurrent(port,snapshot),"unchanged original audience passes");

        var shrine = new ShrineController { takesCurrentGun = true, uses = 2 };
        var invocation = new ShrineNativeInvocation { shrine = shrine, usesAtEntry = 2 };
        Check(!ShrineNativePaymentRejected(invocation),"successful debit is not rejected");
        invocation.costRejected=true;
        Check(ShrineNativePaymentRejected(invocation),"native cost rejection does not grant");
        invocation.costRejected=false;
        shrine.uses=1;
        Check(ShrineNativePaymentRejected(invocation),"rolled-back gun debit does not grant");

        var entry = new ShrineReplayEntry();
        Check(ShrineReplayDue(entry),"first replay is due");
        entry.attempted=true;
        entry.done=true;
        Time.unscaledTime=100;
        Check(ReferenceEquals(ReopenShrineReplay(entry),entry) && entry.attempted && entry.done && !ShrineReplayDue(entry),
            "duplicate late replay does not reset an applied effect");
        var original = new PendingShrineInteraction {
            lease=new ShrineLease(), effectStarted=true, effectDone=true, committed=true, effectQueued=true,
            relayReceived=true, admitting=true, conversation=new object()
        };
        var next = new ShrineLease();
        var late = original.CopyForSettlement(next);
        Check(!ReferenceEquals(late,original) && ReferenceEquals(late.lease,next) && late.settlementOnly
            && late.effectStarted && late.effectDone && late.committed && late.relayReceived
            && !late.effectQueued && !late.admitting && late.conversation==null && original.effectQueued,
            "late settlement retains the completed grant and clears only its stale scheduling");
    }
}
"@
Add-Type -TypeDefinition $caseSource -CompilerOptions '/langversion:5','/warn:0'
[W2205ShrineCases]::Run()
'PASS W22-05 executable cases: duplicate replay, old generations, switched seats, native rejection, and late settlement.'
