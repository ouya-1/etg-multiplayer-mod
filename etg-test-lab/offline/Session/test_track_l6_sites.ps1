#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$src = Join-Path $root 'src'
$pluginName = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreName = 'EtgMultiplayer.EtgMultiplayerCrestBindingCore'
$storage = 'crestOfferingItems','crestOfferingEpoch'
$index = New-TestInputIndex -SourceDirectory $src
$currentPaths = @($index.Sources.Keys)
function Resolve-CurrentSource([string]$leaf) {
    $found = @($currentPaths.Where({ [StringComparer]::OrdinalIgnoreCase.Equals([IO.Path]::GetFileName($_), $leaf) }))
    if ($found.Count -ne 1) { throw "Expected one src file named $leaf; found $($found.Count): $found" }
    $found[0]
}
$core = Get-TestMember -Index $index -Id "T:$coreName"
$owner = Get-TestMember -Index $index -Id "F:$pluginName.crestBindings"
$transactions = Get-TestMember -Index $index -Id "F:$pluginName.crestOfferings"
$plugin = $index.Compilation.GetTypeByMetadataName($pluginName)
$getMembers = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@())
$members = $getMembers.Invoke($plugin,@())
$fields = @($members | Where-Object { $_.Kind.ToString() -eq 'Field' })
$owners = @($fields | Where-Object { $_.Type.ToString() -ceq $coreName })
if ($owners.Count -ne 1 -or $owners[0].Name -cne 'crestBindings' -or
    $owner.Path -cne (Resolve-CurrentSource 'EtgMultiplayerCrestConversation.cs') -or
    ($owner.Source -replace '\s','') -cne 'privatereadonlyEtgMultiplayerCrestBindingCorecrestBindings=newEtgMultiplayerCrestBindingCore();' -or
    $transactions.Path -cne $owner.Path -or $transactions.Start -ge $owner.Start) { throw 'Expected one readonly core after crestOfferings' }
if ($core.Path -cne (Resolve-CurrentSource 'EtgMultiplayerCrestBindingCore.cs') -or
    ($core.Node.Modifiers.Text -join ' ') -cne 'internal sealed') { throw 'Not a standalone binding core' }
foreach ($name in $storage) {
    $field = Get-TestMember -Index $index -Id "F:$coreName.$name"
    if (($field.Node.Modifiers.Text -join ' ') -cne 'private') { throw "Not private instance storage: $name" }
    $init = $field.Node.Declaration.Variables[0].Initializer
    if ($name -ceq 'crestOfferingItems') {
        if (($init.ToString() -replace '\s','') -cne '=newDictionary<Guid,PassiveItem>()') { throw 'Initial table changed' }
    } elseif ($init) { throw 'Epoch must start at default zero' }
}
foreach ($member in $core.Node.Members) {
    if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        if (($member.Modifiers.Text -join ' ') -cne 'private') { throw 'Exposed storage' }
    } elseif ($member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
        $member.ReturnType.ToString() -cnotin 'bool','Guid','void') { throw "Unexpected binding API: $member" }
}

$tokenMethod = $core.Node.Members | Where-Object { $_.Identifier.ValueText -ceq 'GetOrCreateToken' }
if (!(($tokenMethod.DescendantTokens().Text -join '').Contains('ReferenceEquals(known.Value,item)'))) {
    throw 'Token identity must use reference equality, not Unity equality or a pickup ID'
}

# Reject even reads of the old names outside the core. ValueText includes escaped identifiers;
# resolving the holder and its calls also rejects reassignments and aliases hiding other writers.
function Get-CrestSites($inputIndex) {
    $c = $inputIndex.Compilation
    $type = Get-TestMember -Index $inputIndex -Id "T:$coreName"
    foreach ($tree in $c.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'crestOfferingItems|crestOfferingEpoch|crestBindings|\\[uU]') { continue }
        $model = $null
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            $name = $token.ValueText
            if ($name -cin $storage) {
                if ($tree.FilePath -cne $type.Path -or !$type.Node.Span.Contains($token.Span)) { "stale:$name" }
                continue
            }
            if ($name -cne 'crestBindings') { continue }
            $id = $token.Parent
            if ($id -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) { continue }
            if (!$model) { $model = $c.GetSemanticModel($tree) }
            $field = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$id).Symbol
            if ($field -and $field.ContainingType.ToString() -cne $pluginName) { continue }
            $access = $id.Parent
            if (!$field -or $field.Type.ToString() -cne $coreName -or
                $access -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
                $access.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { 'external:holder'; continue }
            $call = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$access.Parent).Symbol
            if (!$call -or $call.ContainingType.ToString() -cne $coreName) { 'external:call'; continue }
            $method = [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]($id.Ancestors()) | Select-Object -First 1
            "$($method.Identifier.ValueText):$($call.Name)"
        }
    }
}
$negative = New-TestInputIndex -VirtualSource @(@{Path='Core.cs';Text=[IO.File]::ReadAllText($core.Path)},@{Path='Bad.cs';Text=@'
using Alias = EtgMultiplayer.EtgMultiplayerCrestBindingCore;
namespace EtgMultiplayer {
    class EtgMultiplayerPlugin {
        readonly Alias crestBindings = new Alias();
        void Pass(ref uint x, out uint y) { y = x; }
        void Bad(Alias alias) {
            alias.crestOfferingIt\u0065ms.Clear(); var escaped = alias.crestOfferingItems;
            alias.crestOfferingEpoch = 1; (alias.crestOfferingEpoch) += 1;
            ++alias.crestOfferingEpoch; alias.crestOfferingEpoch--;
            Pass(ref alias.crestOfferingEpoch, out alias.crestOffering\u0045poch);
            crestBindings = alias; var hidden = crestBindings;
            string unrelated = "crestOfferingItems"; // crestOfferingEpoch = 9;
        }
    }
}
'@})
$bad = @(Get-CrestSites $negative)
$expected = @('stale:crestOfferingItems')*2 + @('stale:crestOfferingEpoch')*6 + @('external:holder')*2
if (($bad -join ',') -cne ($expected -join ',')) { throw "Scanner controls: $bad" }

# Ten write sites: six epoch commands and four item mutations. One lookup and three epoch
# queries are reads; inventory validation builds a local table, transferred only once.
$sites = [ordered]@{
    CrestItemToken = 'GetOrCreateToken'
    RequestCrestOffering = 'SetEpoch'
    ProcessReceivedCrestOffering = 'SetEpoch,SetEpoch'
    ApplyCrestOffering = 'TryGetItem'
    TickCrestOfferings = 'HasEpochChanged,ClearItems,SetEpoch'
    RestoreCrestTransactions = 'HasEpochChanged,SetEpoch'
    RestoreCrestRecovery = 'HasEpochChanged,SetEpoch,ReplaceItems'
    RetainMountedCrestBindings = 'RetainMounted'
}
$actual = @(Get-CrestSites $index)
$expected = foreach ($name in $sites.Keys) { foreach ($call in $sites[$name].Split(',')) { '{0}:{1}' -f $name,$call } }
if (($actual -join ',') -cne ($expected -join ',')) { throw "Unexpected crest access: $actual" }

# Project by symbol, not source lines. PlayerController and PassiveItem come from Unity at runtime.
$methods = @{}
foreach ($name in @($sites.Keys) + @('CaptureCrestRecovery','WriteCrestRecovery','ReadCrestRecovery',
    'ReleaseCrestRequest','RejectCrestOffering','AcknowledgeCrestOffering')) {
    $refs = @($members | Where-Object Name -CEQ $name | ForEach-Object DeclaringSyntaxReferences)
    if ($refs.Count -ne 1) { throw "Expected one $name" }
    $methods[$name] = $refs[0].GetSyntax([Threading.CancellationToken]::None)
}
function Require-Site($name, $text) {
    if (!(($methods[$name].DescendantTokens().Text -join '').Contains(($text -replace '\s','')))) { throw "Order changed in $name : $text" }
}
Require-Site RequestCrestOffering 'crestBindings.SetEpoch(sessionEpoch); crestOfferings.Add(frame.operation,transaction); binding.requestPending=true;'
Require-Site ProcessReceivedCrestOffering 'case CrestOfferingCoordinator.ClientStep.Reject: RejectCrestOffering(transaction); break; } crestBindings.SetEpoch(sessionEpoch); return;'
Require-Site ProcessReceivedCrestOffering 'crestOfferings.Add(frame.operation,transaction); crestBindings.SetEpoch(sessionEpoch); if(frame.floor!=hostFloorCounter'
Require-Site TickCrestOfferings 'if(clientJournalRestoreActive)return; if(!sessionStarted||crestBindings.HasEpochChanged(sessionEpoch)){ crestOfferings.Clear(); crestBindings.ClearItems(); foreach(CrestDoorBinding binding in crestDoorBindings)'
Require-Site TickCrestOfferings 'binding.requestOperation=Guid.Empty; } crestBindings.SetEpoch(sessionEpoch); return;'
$epoch = 'if(crestBindings.HasEpochChanged(sessionEpoch))crestOfferings.Clear(); crestBindings.SetEpoch(sessionEpoch);'
Require-Site RestoreCrestTransactions "if(snapshot==null)return; $epoch CrestOfferingCoordinator.RestoreTransactions(snapshot,crestOfferings,sessionEpoch,participantId,IsClient);"
$coordinator = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CrestOfferingCoordinator'
if ($coordinator.Path -cne (Resolve-CurrentSource 'EtgMultiplayerCrestOffering.cs') -or
    $coordinator.Node.Modifiers.ToString() -cne 'internal static') { throw 'Not a standalone offering coordinator' }
$restore = Get-TestMember -Index $index -TypeName 'EtgMultiplayer.CrestOfferingCoordinator' -Kind Method -Name RestoreTransactions
if ($restore.Node.Body.Statements.Count -ne 1 -or
    !($restore.Node.Body.Statements[0].DescendantTokens().Text -join '').StartsWith('foreach(CrestOfferingFramesavedinsnapshot.transactions){')) {
    throw 'Restore must iterate the supplied snapshot transactions'
}
Require-Site RestoreCrestRecovery "bindings.Add(item.Key,player.passiveItems[item.Value]); } $epoch crestBindings.ReplaceItems(bindings); RestoreCrestTransactions(snapshot);"
if (@($methods.RestoreCrestRecovery.DescendantTokens().ValueText -ceq 'bindings').Count -ne 3) { throw 'Restore table alias escaped' }

$wire = 'CrestOfferingCommand','CrestOfferingFrame','CrestOfferingWire' | ForEach-Object {
    (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$_").Source
}
$code = @"
using System;
using System.Collections.Generic;
using System.IO;
using PeerHandle = System.Int32;
namespace EtgMultiplayer {
    $($core.Source)
    $($coordinator.Source)
    $($wire -join [Environment]::NewLine)
    $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CrestRecoveryJournal').Source)
    class PassiveItem { public int PickupObjectId = 305; }
    sealed class CathedralCrestItem : PassiveItem {}
    sealed class PlayerController {
        public List<PassiveItem> passiveItems = new List<PassiveItem>();
        public void RemovePassiveItem(int id) { passiveItems.RemoveAt(passiveItems.FindIndex(delegate(PassiveItem p){ return p.PickupObjectId == id; })); }
    }
    public class EtgMultiplayerPlugin {
        $((Get-TestMember -Index $index -Id "T:$pluginName.CrestOfferingTransaction").Source)
        $((Get-TestMember -Index $index -Id "T:$pluginName.CrestRecoverySnapshot").Source)
        $($transactions.Source)
        $($owner.Source)
        $($methods.Values -join [Environment]::NewLine)

        // Only external game, transport and unrelated transaction effects are substitutes.
        class GameManager { public static bool HasInstance = true; public static GameManager Instance = new GameManager(); public PlayerController PrimaryPlayer; }
        class Time { public static float unscaledTime = 1f; }
        class Vector3 { public float x = 0, y = 0; }
        class Door { public Door transform { get { return this; } } public Vector3 position = new Vector3(); }
        class CrestDoorWire { public const int EnvironmentKind = 1; }
        class CrestDoorBinding { public Door door = new Door(); public bool requestPending, started, queued; public Guid requestOperation; }
        class CrestDoorOffering { public PlayerController player; public PassiveItem item; public int pickupId; }
        static List<CrestDoorOffering> crestDoorOfferingScope;
        static List<CrestDoorBinding> crestDoorBindings = new List<CrestDoorBinding>();
        class Peer { public Guid participantId; public int assignedSlot = 1, connectionGeneration = 1, environmentInFlight; }
        class PendingEnvironmentRequest { public CrestOfferingFrame crestOffering; public int slot, floor, connectionGeneration; public uint epoch; public float receivedAt; }
        class EnvironmentReplayQueueCore {
            $((Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EnvironmentReplayQueueCore.pendingHostEnvironmentCount').Source)
            $((Get-TestMember -Index $index -Id 'P:EtgMultiplayer.EnvironmentReplayQueueCore.PendingCount').Source)
            $((Get-TestMember -Index $index -TypeName 'EtgMultiplayer.EnvironmentReplayQueueCore' -Kind Method -Name HostRequestQueued).Source)
        }
        class QueueState {
            $((Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerEnvironmentState.replayQueue').Source)
            $((Get-TestMember -Index $index -Id 'P:EtgMultiplayer.EtgMultiplayerEnvironmentState.pendingHostEnvironmentCount').Source)
            public Queue<PendingEnvironmentRequest> requests = new Queue<PendingEnvironmentRequest>();
        }
        QueueState environmentState = new QueueState();
        QueueState HostEnvironmentQueueFor(Peer peer) { return environmentState; }
        Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        const int PendingHostRequestCapacity = 16, PendingHostRequestPerConnection = 2, EnvironmentRequestTotalTimeout = 5;
        bool recoveryRuntimeEnabled = true, TransportReady = true, HasManualPeer = true, IsClient = true, sessionStarted = true, hosting = true;
        bool generationAssemblyOpen = false, applyingRecovery = false, clientJournalRestoreActive;
        object currentFloorDescriptor = new object();
        uint sessionEpoch = 7;
        int myFloor = 1, hostFloorCounter = 1;
        byte mySlot = 1;
        PeerHandle manualPeer = 1;
        Guid participantId = Guid.NewGuid();
        byte[] sent;
        string trace = "";
        uint ResolveEnvironmentTransaction() { trace += "resolve "; return 5; }
        int EnvironmentId(int kind, Door door) { return 9; }
        bool PersistNpcContributionState() { trace += "save "; return true; }
        void SendRunPacket(byte[] packet, PeerHandle peer) { trace += "send "; sent = packet; }
        bool EnsureNpcHostTransactions() { return true; }
        void PrepareLocalCrestOffering(CrestOfferingTransaction t) { t.prepared = true; }
        void SendCrestOffering(CrestOfferingTransaction t, Guid id, CrestOfferingCommand cmd) { throw new Exception("Unexpected relay"); }
        void BeginCrestOffering(CrestOfferingTransaction t, int slot) { throw new Exception("Unexpected begin"); }
        void TryCommitCrestOffering(CrestOfferingTransaction t) { throw new Exception("Unexpected commit"); }
        bool EnvironmentSceneReady() { return true; }
        bool IsHostOrClientLoading() { return false; }
        bool FloorAlreadyStandsHere(object d) { return true; }
        void TickHostEnvironmentRequests(bool force) { throw new Exception("Unexpected host tick"); }
        void StartCommittedCrestDoor(CrestOfferingTransaction t) { throw new Exception("Unexpected door"); }

        static int checks;
        static void Check(bool ok, string why) { if (!ok) throw new Exception(why); ++checks; }
        bool Bound(Guid token, PassiveItem expected) {
            PassiveItem item;
            return crestBindings.TryGetItem(token, out item) && ReferenceEquals(expected, item);
        }
        bool Missing(Guid token) { PassiveItem item; return !crestBindings.TryGetItem(token, out item); }
        public static int Run() {
            var p = new EtgMultiplayerPlugin();
            var host = new EtgMultiplayerPlugin { IsClient = false };
            var a = new CathedralCrestItem(); var b = new CathedralCrestItem();
            var player = new PlayerController { passiveItems = { a, b } };
            Guid one = p.CrestItemToken(a), two = p.CrestItemToken(b);
            Check(one != Guid.Empty && two != one && p.CrestItemToken(a) == one, "Reference token reuse");
            Check(!p.crestBindings.HasEpochChanged(7) && host.Missing(one) && host.CrestItemToken(a) != one, "Initial epoch / isolation");
            var door = new CrestDoorBinding();
            Check(p.RequestCrestOffering(door,player,a) && p.trace == "resolve save send ", "Request order");
            Check(door.requestPending && p.crestBindings.HasEpochChanged(8) && !host.crestBindings.HasEpochChanged(8), "Request epoch");
            CrestOfferingFrame request;
            Check(CrestOfferingWire.TryRead(p.sent,out request) && request.token == one && p.sent.Length == 81, "Request frame");
            host.peers.Add(1,new Peer { participantId = p.participantId });
            host.ProcessReceivedCrestOffering(p.sent,1);
            Check(host.crestBindings.HasEpochChanged(8) && host.environmentState.requests.Count == 1 && host.crestOfferings[request.operation].queued, "Host receive");
            var client = new EtgMultiplayerPlugin();
            client.ProcessReceivedCrestOffering(CrestOfferingWire.Build(CrestOfferingWire.Copy(request,CrestOfferingCommand.Prepare)),1);
            Check(client.crestBindings.HasEpochChanged(8) && client.crestOfferings[request.operation].prepared, "Client receive");

            client.ProcessReceivedCrestOffering(CrestOfferingWire.Build(CrestOfferingWire.Copy(request,CrestOfferingCommand.Reject)),1);
            Check(client.crestOfferings[request.operation].cancelled && client.crestBindings.HasEpochChanged(8), "Client reject / epoch");
            var drop = new EtgMultiplayerPlugin();
            var otherFloor = CrestOfferingWire.Copy(request,CrestOfferingCommand.Prepare);
            otherFloor.floor++;
            drop.ProcessReceivedCrestOffering(CrestOfferingWire.Build(otherFloor),1);
            Check(drop.crestOfferings.Count == 0 && !drop.crestBindings.HasEpochChanged(8), "Dropped prepare must not advance epoch");

            var tx = p.crestOfferings[request.operation];
            tx.frame.offerings.Add(p.participantId,one);
            tx.committed = tx.localApplied = tx.localPersisted = true; tx.retryAt = 42;
            var snapshot = p.CaptureCrestRecovery(player);
            Check(snapshot.items[one] == 0 && snapshot.items[two] == 1 && snapshot.transactions.Count == 1, "Capture");
            using (var stream = new MemoryStream()) {
                var writer = new BinaryWriter(stream);
                WriteCrestRecovery(writer,snapshot); writer.Flush(); stream.Position = 0;
                snapshot = ReadCrestRecovery(new BinaryReader(stream));
                Check(stream.Position == stream.Length && snapshot.transactions[0].token == one, "Journal round trip");
            }
            var restored = new PlayerController { passiveItems = { new CathedralCrestItem(), new CathedralCrestItem(), new PassiveItem() } };
            p.sessionEpoch = 8;
            p.RestoreCrestTransactions(null);
            Check(p.crestOfferings[request.operation] == tx && p.crestBindings.HasEpochChanged(8), "Null transactions must be inert");
            foreach (int bad in new int[] { 3, 2 }) {
                snapshot.items[two] = bad; bool rejected = false;
                try { p.RestoreCrestRecovery(snapshot,restored); } catch (InvalidDataException) { rejected = true; }
                Check(rejected && p.Bound(one,a) && p.Bound(two,b), "Invalid index or type replaced items");
                Check(p.crestOfferings[request.operation] == tx && tx.localPersisted && p.crestBindings.HasEpochChanged(8), "Invalid restore touched transactions or epoch");
            }
            snapshot.items[two] = 1;
            p.sessionEpoch = 7;
            p.RestoreCrestRecovery(snapshot,restored);
            Check(p.crestOfferings[request.operation] == tx && !tx.localApplied && !tx.localPersisted && tx.retryAt == 0, "Same epoch committed transaction");
            Guid remounted = p.CrestItemToken(a);
            Check(p.CrestItemToken(restored.passiveItems[0]) == one && p.CrestItemToken(restored.passiveItems[1]) == two && remounted != one, "Restored identity");
            p.sessionEpoch = 8;
            p.RestoreCrestTransactions(snapshot);
            var replay = p.crestOfferings[request.operation];
            Check(replay != tx && replay.committed && replay.frame.epoch == 8 && snapshot.transactions[0].epoch == 7, "Changed epoch replaces transactions by copy");
            Check(p.Bound(one,restored.passiveItems[0]) && p.Bound(two,restored.passiveItems[1]) && p.Bound(remounted,a), "Transaction-only restore replaced bindings");
            GameManager.Instance.PrimaryPlayer = restored;
            p.trace = "";
            Check(p.ApplyCrestOffering(replay) && p.trace == "save save send " && crestDoorOfferingScope == null, "Apply order / scope");
            Check(restored.passiveItems.Count == 2 && p.Bound(two,restored.passiveItems[0]), "Wrong offering removed");
            Check(p.ApplyCrestOffering(replay) && restored.passiveItems.Count == 2, "Duplicate application");
            Guid empty = p.CrestItemToken(null);
            restored.passiveItems.Add(null);
            p.RetainMountedCrestBindings(restored);
            Check(p.Missing(one) && p.Missing(remounted) && p.Missing(empty) && p.Bound(two,restored.passiveItems[0]), "Prune null and unmounted only");
            p.sessionEpoch = 9;
            p.RestoreCrestRecovery(new CrestRecoverySnapshot(),restored);
            Check(p.crestOfferings.Count == 0 && p.Missing(two) && !p.crestBindings.HasEpochChanged(9), "Full restore on epoch change");
            var fresh = new EtgMultiplayerPlugin();
            fresh.crestOfferings.Add(request.operation,tx);
            fresh.RestoreCrestTransactions(new CrestRecoverySnapshot());
            Check(fresh.crestOfferings.Count == 1 && fresh.crestBindings.HasEpochChanged(8), "Zero epoch cleared transaction");
            Guid freshToken = fresh.CrestItemToken(a);
            fresh.RestoreCrestRecovery(null,restored);
            Check(fresh.crestOfferings.Count == 1 && fresh.Missing(freshToken), "Null snapshot replaces only table at same epoch");

            door.queued = true;
            var started = new CrestDoorBinding { started=true, queued=true, requestPending=true, requestOperation=request.operation };
            var idle = new CrestDoorBinding { queued=true };
            crestDoorBindings.AddRange(new CrestDoorBinding[] { door,started,idle });
            Guid retained = host.CrestItemToken(a);
            host.TickCrestOfferings(0f);
            Check(host.Bound(retained,a) && host.crestOfferings.Count == 1, "Same epoch tick");
            host.sessionEpoch = 8; host.clientJournalRestoreActive = true;
            host.TickCrestOfferings(0f);
            Check(host.Bound(retained,a) && host.crestOfferings.Count == 1 && door.requestPending && host.crestBindings.HasEpochChanged(8), "Journal gate");
            host.clientJournalRestoreActive = false;
            host.TickCrestOfferings(0f);
            Check(host.Missing(retained) && host.crestOfferings.Count == 0 && !host.crestBindings.HasEpochChanged(8), "Epoch reset");
            Check(!door.requestPending && !door.queued && door.requestOperation == Guid.Empty, "Pending door");
            Check(started.queued && !started.requestPending && started.requestOperation == Guid.Empty && idle.queued, "Started / idle door");
            Guid stopped = client.CrestItemToken(b);
            client.sessionStarted = false;
            client.TickCrestOfferings(0f);
            Check(client.Missing(stopped) && client.crestOfferings.Count == 0 && fresh.crestOfferings.Count == 1, "Stop and isolation");
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS L6 sources=$($index.Sources.Count) stale=0 externalWrites=0 controls=$($bad.Count) writes=10 initializers=1 runtimeChecks=$checks C#5"
