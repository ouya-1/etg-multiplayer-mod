#requires -Version 7.3
# #2632: scan all product partials, then run the real cursor and its six callers in memory.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root src)
$state = 'EtgMultiplayer.EtgMultiplayerCurrencyState'
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$type = 'EtgMultiplayer.CoinAnnounceCursorCore'
$coreDecl = Get-TestMember -Index $index -Id "T:$type"
$ownerDecl = Get-TestMember -Index $index -Id "F:$state.coinAnnounceCursor"
$core = $coreDecl.Node
$owner = $ownerDecl.Node
$storage = 'coinAnnounceRetryCursor','coinAnnounceLastWakeAt','hostRecentTeamMintCursor'
function Tokens($node) { $node.DescendantTokens().Text -join '' }
if ($core.Modifiers.ToString() -cne 'internal sealed' -or
    (Tokens $owner) -cne 'internalreadonlyCoinAnnounceCursorCorecoinAnnounceCursor=newCoinAnnounceCursorCore();') {
    throw 'Expected a sealed cursor and one readonly instance per CurrencyState'
}
foreach ($name in $storage) {
    $field = (Get-TestMember -Index $index -Id "F:$type.$name").Node
    if ($field.Modifiers.ToString() -cne 'private') { throw "Non-private or shared storage: $name" }
}
# No collection, setter, ref/out parameter or storage escape in the command surface.
foreach ($member in $core.Members) {
    switch ($member.Kind().ToString()) {
        FieldDeclaration {
            if ($member.Declaration.Type.ToString() -cnotin 'int','float' -or
                $member.Declaration.Variables.Count -ne 1 -or
                $member.Declaration.Variables[0].Identifier.ValueText -cnotin $storage) { throw "Storage: $member" }
        }
        PropertyDeclaration {
            if ($member.Type.ToString() -cne 'int' -or $member.Identifier.ValueText -cne 'TeamMintIndex' -or
                ($member.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get') { throw "Query: $member" }
        }
        MethodDeclaration {
            if ($member.ReturnType.ToString() -cnotin 'void','bool','int') { throw "Return: $member" }
        }
        default { throw "Unexpected cursor member: $member" }
    }
}
if ($core.DescendantTokens().Text -ccontains 'ref' -or $core.DescendantTokens().Text -ccontains 'out') { throw 'Cursor by-reference escape' }
$methods = @{}
$announce = 'EtgMultiplayer.CurrencyAnnounceCoordinator'
$announceNames = 'TryWakeHeadOfLineAnnounce','RecomputeMinUnadoptedCoinToken','TickClientAnnounces','RecordHostRecentTeamMint'
$bridges = @{}
$port = "$plugin.CurrencyAnnouncePort"
$portOwner = (Get-TestMember -Index $index -Id "F:$port.owner").Node
$portCtor = (Get-TestMember -Index $index -Id "M:$port.#ctor(EtgMultiplayer.EtgMultiplayerPlugin)").Node
$portState = (Get-TestMember -Index $index -Id "P:$port.currencyState").Node
function Test-PortOwner($property) {
    $get = $property.AccessorList.Accessors
    (Tokens $portOwner) -ceq 'privatereadonlyEtgMultiplayerPluginowner;' -and
        $portCtor.Body.Statements.Count -eq 1 -and (Tokens $portCtor.Body.Statements[0]) -ceq 'this.owner=owner;' -and
        $get.Count -eq 1 -and $get[0].Keyword.ValueText -ceq 'get' -and $get[0].Body.Statements.Count -eq 1 -and
        $get[0].Body.Statements[0] -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] -and
        (Tokens $get[0].Body.Statements[0].Expression) -ceq 'owner.currencyState'
}
function Test-AnnounceBridge($bridge,[string]$name) {
    if ($bridge.Body.Statements.Count -ne 1 -or
        $bridge.Body.Statements[0] -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax]) { return $false }
    $call = $bridge.Body.Statements[0].Expression
    if ($call -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or
        (Tokens $call.Expression) -cne "CurrencyAnnounceCoordinator.$name") { return $false }
    $arguments = $call.ArgumentList.Arguments
    $parameters = $bridge.ParameterList.Parameters
    if ($arguments.Count -ne $parameters.Count+1 -or (Tokens $arguments[0]) -cne 'newCurrencyAnnouncePort(this)') { return $false }
    for($i=0; $i -lt $parameters.Count; $i++) {
        if ((Tokens $arguments[$i+1]) -cne $parameters[$i].Identifier.Text) { return $false }
    }
    return $true
}
if (!(Test-PortOwner $portState)) { throw 'Announce port does not expose its owning instance state' }
$receivers = @{}
foreach ($name in 'TryWakeHeadOfLineAnnounce','RecomputeMinUnadoptedCoinToken','TickClientAnnounces',
    'RecordHostRecentTeamMint','WorldCoinReset','ResetIncomeState','ClearWorldCoins') {
    $ownerType = if($name -cin $announceNames){$announce}else{$plugin}
    $methods[$name] = (Get-TestMember -Index $index -TypeName $ownerType -Kind Method -Name $name).Node
    $receivers[$name] = if($ownerType -ceq $announce){'port.currencyState.coinAnnounceCursor'}else{'currencyState.coinAnnounceCursor'}
    if($ownerType -ceq $announce){
        $bridges[$name] = (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Node
        if (!(Test-AnnounceBridge $bridges[$name] $name)) { throw "Invalid executable announce bridge $name" }
    }
}
$commands = @{
    TryWakeHeadOfLineAnnounce = 'IsWakeThrottled','RecordHeadWake'
    TickClientAnnounces = 'RetryStart','CompleteRetryPass'
    RecordHostRecentTeamMint = 'AdvanceTeamMint'
    ResetIncomeState = 'ResetTeamMints','ResetAnnounces'
    WorldCoinReset = 'ResetTeamMints'
    ClearWorldCoins = 'ResetAnnounces'
}

# Reject even a read of an old field outside the exact core, including escaped identifiers.
# The owner may only occur at the known call sites, never as an alias or replacement.
function Test-MintRingIndex($access) {
    $arg = $access.Parent
    $element = $arg.Parent.Parent
    $store = $element.Parent
    $arg -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $arg.Expression -eq $access -and
        $element -is [Microsoft.CodeAnalysis.CSharp.Syntax.ElementAccessExpressionSyntax] -and
        $element.ArgumentList.Arguments.Count -eq 1 -and (Tokens $element.Expression) -ceq 'port.currencyState.hostRecentTeamMints' -and
        $store -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and
        $store.Kind().ToString() -ceq 'SimpleAssignmentExpression' -and $store.Left -eq $element
}
function Find-Escapes($trees,$callers) {
    foreach ($tree in $trees) {
        if ($tree.ToString() -cnotmatch 'coinAnnounce|hostRecentTeamMint|CoinAnnounceCursorCore|\\[uU]|\p{Cf}') { continue }
        foreach ($t in $tree.GetRoot().DescendantTokens()) {
            if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -eq $coreDecl.Path -and $core.Span.Contains($t.Span)) { continue }
            if ($t.ValueText -cin $storage) { $t.ValueText; continue }
            if ($t.ValueText -cnotin 'CoinAnnounceCursorCore','coinAnnounceCursor') { continue }
            if ($tree.FilePath -eq $ownerDecl.Path -and $owner.Span.Contains($t.Span)) { continue }
            $access = $t.Parent.Parent.Parent
            if ($access -and $access.Kind().ToString() -ceq 'SimpleMemberAccessExpression') {
                $method = $access.Parent
                while ($method -and $method.Kind().ToString() -ne 'MethodDeclaration') { $method = $method.Parent }
                if ($method -and $callers[$method.Identifier.ValueText] -eq $method -and
                    (Tokens $access.Expression) -ceq $receivers[$method.Identifier.ValueText]) {
                    if ($method.Identifier.ValueText -ceq 'RecordHostRecentTeamMint' -and
                        $access.Name.Identifier.ValueText -ceq 'TeamMintIndex' -and
                        (Test-MintRingIndex $access)) { continue }
                    if ($access.Parent.Kind().ToString() -ceq 'InvocationExpression' -and
                        $access.Name.Identifier.ValueText -cin $commands[$method.Identifier.ValueText]) { continue }
                }
            }
            $t.ValueText
        }
    }
}
$bad = New-TestInputIndex -VirtualSource @(@{ Path='Control.cs'; Text=@'
class Control {
    void Change() {
        state.coinAnnounceRetryCursor = 1;
        ++state.hostRecentTeamMintCursor;
        Touch(ref state.coinAnnounceLastWakeAt, out state.coinAnnounceRetryCurs\u006fr);
        var alias = currencyState.coinAnnounceCursor;
    }
}
'@ })
$controls = @(Find-Escapes $bad.Compilation.SyntaxTrees $methods)
if (($controls -join ',') -cne 'coinAnnounceRetryCursor,hostRecentTeamMintCursor,coinAnnounceLastWakeAt,coinAnnounceRetryCursor,coinAnnounceCursor') {
    throw "Cursor negative controls: $controls"
}
$escapes = @(Find-Escapes $index.Compilation.SyntaxTrees $methods)
if ($escapes.Count) { throw "External cursor access: $escapes" }
$wrongRoute = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration(
    'void TickClientAnnounces(float now) { CurrencyAnnounceCoordinator.TickClientAnnounces(new CurrencyAnnouncePort(null), now); }')
$deadRoute = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration(
    'void TickClientAnnounces(float now) { /* CurrencyAnnounceCoordinator.TickClientAnnounces(new CurrencyAnnouncePort(this), now); */ }')
$wrongState = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration(
    'internal EtgMultiplayerCurrencyState currencyState { get { return new EtgMultiplayerCurrencyState(); } }')
if ((Test-AnnounceBridge $wrongRoute 'TickClientAnnounces') -or (Test-AnnounceBridge $deadRoute 'TickClientAnnounces') -or
    (Test-PortOwner $wrongState)) { throw 'Wrong-owner or non-executable forwarding negative accepted' }
$mint = $methods.RecordHostRecentTeamMint
$mintTree = $mint.GetLocation().SourceTree
$mutation = 'var unrelated = new HostRecentTeamMint[64]; unrelated[port.currencyState.coinAnnounceCursor.TeamMintIndex] = entry;'
$mutant = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    $mintTree.GetText([Threading.CancellationToken]::None).ToString().Insert($mint.Body.CloseBraceToken.Span.Start,$mutation), $mintTree.Options)
$mutantCallers = @{}
foreach ($node in $mutant.GetRoot().DescendantNodes()) {
    if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $node.Parent.Identifier.ValueText -ceq 'CurrencyAnnounceCoordinator' -and $node.Identifier.ValueText -cin $announceNames) {
        $mutantCallers[$node.Identifier.ValueText] = $node
    }
}
if ($mutantCallers.Count -ne $announceNames.Count -or
    (@(Find-Escapes @($mutant) $mutantCallers) -join ',') -cne 'coinAnnounceCursor') { throw 'Unrelated subscript negative not isolated' }

# Check relative ordering that cannot be distinguished from post-reset values alone.
function Require-Sequence($node, $text) {
    if (!(Tokens $node).Contains($text.Replace(' ',''))) { throw "Missing ordered sequence: $text" }
}
Require-Sequence $core 'coinAnnounceRetryCursor = 0; coinAnnounceLastWakeAt = -10f;'
$ring = 'Array.Clear(currencyState.hostRecentTeamMints,0,currencyState.hostRecentTeamMints.Length); currencyState.coinAnnounceCursor.ResetTeamMints();'
$announces = 'currencyState.coinIncomeProgress.ClearUnadopted(); currencyState.coinAnnounceCursor.ResetAnnounces();'
Require-Sequence $methods.ResetIncomeState "$ring currencyState.clientClaims.Clear(); currencyState.announcedCoins.Clear(); currencyState.pendingAnnounceSendQueue.Clear(); $announces currencyState.rejectedCoinRefs.Clear();"
Require-Sequence $methods.ResetIncomeState 'ResetCoinBaselineTransfers(); WorldCoinReset();'
Require-Sequence $methods.WorldCoinReset "$ring coinAttractSnapshot.Invalidate();"
Require-Sequence $methods.ClearWorldCoins 'currencyState.coinIncomeProgress.ResetFloorAnnounces(); currencyState.coinAnnounceCursor.ResetAnnounces(); currencyState.localCollectedMetaCoins.Clear();'
Require-Sequence $methods.TryWakeHeadOfLineAnnounce 'head.nextAttemptAt = now; port.currencyState.coinAnnounceCursor.RecordHeadWake(now);'
Require-Sequence $methods.TickClientAnnounces 'sentThisFrame++; } port.currencyState.coinAnnounceCursor.CompleteRetryPass(start,keyCount); } port.currencyState.coinAnnounceScratchKeys.Clear();'
Require-Sequence $methods.RecordHostRecentTeamMint 'port.currencyState.hostRecentTeamMints[port.currencyState.coinAnnounceCursor.TeamMintIndex] = entry; port.currencyState.coinAnnounceCursor.AdvanceTeamMint();'

function Fields($parent, $names) {
    foreach ($name in $names -split '\s+') { (Get-TestMember -Index $index -Id "F:$parent.$name").Source }
}
$stateFields = Fields $state 'coinAnnounceCursor hostRecentTeamMints announcedCoins pendingAnnounceSendQueue
    coinAnnounceScratchKeys coinAnnounceDeadKeys coinIncomeProgress incomeBaselinePersistence worldCoins coinFlights
    coinIdByObject personalSpawnedCoinIds localCollectedMetaCoins pendingCoinExpirations rejectedCoinObjects rejectedCoinRefs rejectedCoinPruneAt'
$pluginFields = Fields $plugin 'currencyState HostRecentTeamMintCapacity CoinAnnounceWakeThrottleSeconds
    CoinAnnounceRetryBudgetPerFrame CoinAnnounceTotalBudgetPerFrame CoinAnnounceNewBudgetPerFrame CoinAnnounceRetrySeconds
    CoinAnnounceInactiveGraceSeconds CoinClaimAttemptBudget CoinClaimSlowRetrySeconds CoinAnnouncePacketSize MsgCoinAnnounce Magic RejectedCoinPruneSeconds'
$types = foreach ($name in 'WorldCoin','CoinFlight','AnnouncedCoin','HostRecentTeamMint','RejectedCoinRef','StatsBytes') {
    (Get-TestMember -Index $index -Id "T:$plugin.$name").Source
}
$rules = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CoinAnnounceRingRules').Source
function Projection([string[]]$ids) { (New-TestProjection -Index $index -MemberIds $ids).Code }
$cores = @(
    Projection 'T:EtgMultiplayer.CoinWire'
    Projection 'T:EtgMultiplayer.CoinIncomeProgressCore'
    'internal static class PersonalCoinRules {'
    Projection 'F:EtgMultiplayer.PersonalCoinRules.SequenceMask'
    '}'
    'internal sealed class CoinNamespaceInstallCore {'
    Projection @('F:EtgMultiplayer.CoinNamespaceInstallCore.coinNamespace',
        'F:EtgMultiplayer.CoinNamespaceInstallCore.installingCoinNamespace',
        'F:EtgMultiplayer.CoinNamespaceInstallCore.replacingCoinNamespace',
        'M:EtgMultiplayer.CoinNamespaceInstallCore.ResetIncome')
    '}'
    'internal sealed class IncomeBaselinePersistenceCore {'
    Projection @('F:EtgMultiplayer.IncomeBaselinePersistenceCore.incomeBaselineId',
        'F:EtgMultiplayer.IncomeBaselinePersistenceCore.incomeBranchAuthority',
        'F:EtgMultiplayer.IncomeBaselinePersistenceCore.incomePersistAt',
        'M:EtgMultiplayer.IncomeBaselinePersistenceCore.ClearIncomeIdentity',
        'M:EtgMultiplayer.IncomeBaselinePersistenceCore.MakePersistDue')
    '}'
) -join [char]10
$attract = (New-TestProjection -Index $index -MemberIds @(
    "T:$plugin.CoinAttractSnapshotFrameCore"
    "F:$plugin.coinAttractSnapshot"
    "F:$plugin.coinNamespaceInstall"
)).Code
$resets = foreach($name in 'WorldCoinReset','ResetIncomeState','ClearWorldCoins'){ $methods[$name].ToString() }
$portCode = @(
    'internal struct CurrencyAnnouncePort {'
    $portOwner.ToString(); $portCtor.ToString(); $portState.ToString()
    foreach ($name in 'IsClient','manualPeer','Now') { Projection "P:$port.$name" }
    foreach ($name in 'CoinAnnounceWakeThrottleSeconds','CoinAnnounceRetryBudgetPerFrame','CoinAnnounceTotalBudgetPerFrame',
        'CoinAnnounceNewBudgetPerFrame','CoinAnnounceRetrySeconds','CoinAnnounceInactiveGraceSeconds',
        'CoinClaimAttemptBudget','CoinClaimSlowRetrySeconds','CoinAnnouncePacketSize','MsgCoinAnnounce',
        'Magic','ProtocolRevision','RejectedCoinPruneSeconds') { Projection "F:$port.$name" }
    foreach ($name in 'LogBoth','SendWorldPacket','RequestIncomeBaseline','StampCoinPacket','PutU32','PutU64','PutU16','PutSingle') {
        (Get-TestMember -Index $index -TypeName "$plugin+CurrencyAnnouncePort" -Kind Method -Name $name).Source
    }
    '}'
) -join [char]10
$coordinator = @(
    'internal static class CurrencyAnnounceCoordinator {'
    foreach ($name in $announceNames) { $methods[$name].ToString() }
    foreach ($name in 'BuildCoinAnnounce','PruneRejectedCoinObjects') {
        # The indexed owner is real; Unity's CurrencyPickup is supplied by the in-memory fixture.
        $members = @($methods.TickClientAnnounces.Parent.Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($members.Count -ne 1) { throw "Expected one coordinator method $name" }
        $members[0].ToString()
    }
    'static bool TryCompleteAdoptedCoin(Port port,uint token,AnnouncedCoin coin) { throw new Exception("unexpected native adoption"); }'
    '}'
) -join [char]10
$revision = (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.WireProtocol.Revision').Source

# Whole product methods; substitute only game objects, transport and unrelated ledger dependencies.
$probe = @"
using System;
using System.Collections.Generic;
#pragma warning disable 0649, 0414, 0169
namespace EtgMultiplayer {
using AnnouncedCoin = EtgMultiplayerPlugin.AnnouncedCoin;
using HostRecentTeamMint = EtgMultiplayerPlugin.HostRecentTeamMint;
using RejectedCoinRef = EtgMultiplayerPlugin.RejectedCoinRef;
using WorldCoin = EtgMultiplayerPlugin.WorldCoin;
using Port = EtgMultiplayerPlugin.CurrencyAnnouncePort;
$core
$rules
$cores
$coordinator
struct Vector2 { public float x, y; }
struct PeerHandle {}
class PickupMover {} class DebrisObject {} class Renderer {} class tk2dBaseSprite {}
class CurrencyPickup {
    public bool activeInHierarchy = true, PreventPickup;
    public CurrencyPickup gameObject { get { return this; } }
    public CurrencyPickup transform { get { return this; } }
    public Vector2 position;
}
static class Time { public static float unscaledTime = 3f; }
class Ledger {
    public ulong CommitSeq;
    public void Reset(Guid id) {}
    public void Clear() {}
    public int CompactSourceHistory(ulong seq) { return 0; }
    public bool IsTerminal(uint id) { return false; }
}
internal sealed class EtgMultiplayerCurrencyState {
    $($stateFields -join [char]10)
    internal Ledger incomeLedger = new Ledger(), coinTerminals = new Ledger(), personalCoinCreditDedup = new Ledger();
    internal List<int> incomeWallets = new List<int>(), coinClaims = new List<int>(), pendingIncomeCommits = new List<int>(),
        pendingPersonalCoinCredits = new List<int>(), clientClaims = new List<int>(), announceWindows = new List<int>(),
        coinRemoveResends = new List<int>();
    internal int hostDeferredPersonalCurrency, incomePersistAttempts;
    internal Guid incomeBaselineId, incomeBranchAuthority;
    internal bool incomePersistPending, incomePersistInFlight;
    internal float incomePersistAt, coinBaselineRequestAt, coinSnapshotAt;
    internal uint coinSpawnResendAfter;
    internal long coinAnnounceStarved, coinAnnounceVanished, coinAnnounceRetries, coinAnnouncePersonalExpired, metaCoinClaimsSent;
    internal void ClearIncome() {}
    internal void SetWalletRestored(bool value) {}
}
public class EtgMultiplayerPlugin {
    $($pluginFields -join [char]10)
    $($types -join [char]10)
    $($resets -join [char]10)
    $($bridges.Values -join [char]10)
    $portCode
    static class WireProtocol { $revision }
    const byte ProtocolRevision = WireProtocol.Revision;
    $attract
    bool hosting, replacingCoinNamespace;
    bool IsClient { get { return !hosting; } }
    sealed class BaselineSnapshots { public void ReleasePending() {} }
    readonly BaselineSnapshots coinBaselineSnapshots = new BaselineSnapshots();
    PeerHandle manualPeer;
    List<int> coinBaselineDeliveries = new List<int>();
    List<uint> sent = new List<uint>();
    void WaitForIncomeRecoveryWrite() {}
    Guid CurrentBranchId() { return Guid.Empty; }
    void ResetCoinBaselineTransfers() { ExpectReset(true); }
    void RetireCoinView(WorldCoin coin) {}
    void TryExpireWorldCoin(WorldCoin coin, bool notify) {}
    void LogBoth(string line) {}
    void RequestIncomeBaseline(string reason) { throw new Exception(reason); }
    byte[] StampCoinPacket(byte[] packet) { return packet; }
    void SendWorldPacket(byte[] packet, PeerHandle peer) {
        Check(packet.Length == CoinAnnouncePacketSize && packet[4] == MsgCoinAnnounce && packet[5] == ProtocolRevision,
            "actual announce header reaches in-memory sink");
        sent.Add(BitConverter.ToUInt32(packet, 6));
    }

    static int checks;
    static void Check(bool ok, string name) {
        if (!ok) throw new Exception(name);
        ++checks;
    }
    void ExpectReset(bool ring) {
        var c = currencyState.coinAnnounceCursor;
        Check(c.RetryStart(17) == 0, "retry reset");
        Check(c.IsWakeThrottled(-9.5001f, 0.5f) && !c.IsWakeThrottled(-9.5f, 0.5f), "wake reset -10f");
        if (ring) Check(c.TeamMintIndex == 0 && currencyState.hostRecentTeamMints[0].coinId == 0, "mint reset");
    }
    void Wake() {
        var s = currencyState;
        var c = s.coinAnnounceCursor;
        var head = new AnnouncedCoin { token = 1, nextAttemptAt = 9f };
        s.announcedCoins.Add(1, head);
        s.coinIncomeProgress.FinishUnadoptedScan(2);
        TryWakeHeadOfLineAnnounce(3, 1f);
        Check(s.coinIncomeProgress.MinUnadoptedCoinToken == 1 && !c.IsWakeThrottled(1f, 0.5f), "missing head recomputes only");
        TryWakeHeadOfLineAnnounce(1, 1f);
        Check(head.nextAttemptAt == 9f, "same token cannot wake");
        head.nextAttemptAt = 1f;
        TryWakeHeadOfLineAnnounce(2, 1f);
        Check(!c.IsWakeThrottled(1f, 0.5f), "already due does not consume wake");
        head.nextAttemptAt = 9f;
        TryWakeHeadOfLineAnnounce(2, 1f);
        Check(head.nextAttemptAt == 1f && c.IsWakeThrottled(1f, 0.5f), "deferred head wakes");
        head.nextAttemptAt = 9f;
        TryWakeHeadOfLineAnnounce(2, 1.499f);
        Check(head.nextAttemptAt == 9f, "inside throttle");
        TryWakeHeadOfLineAnnounce(2, 1.5f);
        Check(head.nextAttemptAt == 1.5f, "exact throttle boundary");
        s.announcedCoins.Clear();
    }
    void Retries() {
        var s = currencyState;
        var c = s.coinAnnounceCursor;
        for (uint i = 1; i <= 26; ++i) {
            s.announcedCoins.Add(i, new AnnouncedCoin { token = i, pickup = new CurrencyPickup(), initialSendPending = i > 17 });
            if (i > 17) s.pendingAnnounceSendQueue.Enqueue(i);
        }
        TickClientAnnounces(2f);
        Check(sent.Count == 24 && sent[0] == 1 && sent[15] == 16 && sent[16] == 18 && sent[23] == 25, "retry/new budgets");
        Check(c.RetryStart(26) == 1 && s.pendingAnnounceSendQueue.Count == 1, "one slot per pass");
        sent.Clear();
        TickClientAnnounces(3f);
        Check(sent[0] == 2 && sent[15] == 17 && sent[16] == 26 && c.RetryStart(26) == 2, "rotated start");
        foreach (var entry in s.announcedCoins.Values) entry.nextAttemptAt = 9f;
        sent.Clear();
        TickClientAnnounces(4f);
        Check(sent.Count == 0 && c.RetryStart(26) == 3, "idle pass advances");
        s.announcedCoins.Clear();
        TickClientAnnounces(4f);
        Check(c.RetryStart(26) == 3 && c.RetryStart(2) == 1, "empty preserves cursor; shrink renormalizes");
        c.CompleteRetryPass(c.RetryStart(2), 2);
        Check(c.RetryStart(26) == 0, "wrap at reduced size");
        c.CompleteRetryPass(0, 2);
    }
    void Exercise() {
        var other = new EtgMultiplayerPlugin();
        var s = currencyState;
        var c = s.coinAnnounceCursor;
        Check(Object.ReferenceEquals(new CurrencyAnnouncePort(this).currencyState, s) &&
            Object.ReferenceEquals(new CurrencyAnnouncePort(other).currencyState, other.currencyState) &&
            !Object.ReferenceEquals(s, other.currencyState), "port binds its specific owner");
        Check(!Object.ReferenceEquals(c, other.currencyState.coinAnnounceCursor), "distinct owners");
        ExpectReset(true);
        Wake();
        Retries();
        Check(HostRecentTeamMintCapacity == 64, "ring capacity");
        for (uint i = 1; i <= 65; ++i) {
            RecordHostRecentTeamMint(new WorldCoin { coinId = i, revision = i + 1 });
            var entry = s.hostRecentTeamMints[(i - 1) % 64];
            Check(entry.coinId == i && entry.revision == i + 1 && c.TeamMintIndex == i % 64, "store before rotation");
        }
        other.ExpectReset(true);
        const int attractFrame = 37;
        Check(coinAttractSnapshot.TryBeginSnapshot(attractFrame, false) &&
            !coinAttractSnapshot.TryBeginSnapshot(attractFrame, false), "warm same-frame attraction cache");
        Check(other.coinAttractSnapshot.TryBeginSnapshot(attractFrame, false), "warm other instance attraction cache");
        WorldCoinReset();
        Check(coinAttractSnapshot.TryBeginSnapshot(attractFrame, false) &&
            !coinAttractSnapshot.TryBeginSnapshot(attractFrame, false), "world reset allows one same-frame resample");
        Check(!other.coinAttractSnapshot.TryBeginSnapshot(attractFrame, false), "world reset preserves other instance cache");
        Check(c.TeamMintIndex == 0 && s.hostRecentTeamMints[0].coinId == 0 && s.hostRecentTeamMints[63].coinId == 0, "world reset clears ring");
        Check(c.RetryStart(2) == 1 && c.IsWakeThrottled(1.6f, 0.5f), "world reset preserves announces");
        RecordHostRecentTeamMint(new WorldCoin { coinId = 77 });
        hosting = true;
        var progress = s.coinIncomeProgress;
        uint hostToken = progress.TakeAnnounceToken();
        progress.FinishUnadoptedScan(hostToken);
        Check(hostToken == 1u && progress.NextCoinAnnounceToken == 2u &&
            progress.MinUnadoptedCoinToken == hostToken, "host floor reset has non-default tokens");
        ClearWorldCoins();
        Check(progress.MinUnadoptedCoinToken == 0u && progress.NextCoinAnnounceToken == 1u,
            "host floor reset clears minimum and restarts token issuance");
        ExpectReset(false);
        Check(c.TeamMintIndex == 1 && s.hostRecentTeamMints[0].coinId == 77, "hosting floor keeps ring");
        hosting = false;
        c.RecordHeadWake(8f);
        c.CompleteRetryPass(0, 2);
        uint clientToken = progress.TakeAnnounceToken();
        progress.FinishUnadoptedScan(clientToken);
        Check(clientToken == 1u && progress.NextCoinAnnounceToken == 2u &&
            progress.MinUnadoptedCoinToken == clientToken, "client floor reset has non-default tokens");
        ClearWorldCoins();
        Check(progress.MinUnadoptedCoinToken == 0u && progress.NextCoinAnnounceToken == 1u,
            "client floor reset clears minimum and restarts token issuance");
        ExpectReset(true);
        RecordHostRecentTeamMint(new WorldCoin { coinId = 88 });
        c.RecordHeadWake(10f);
        c.CompleteRetryPass(0, 2);
        uint runToken = progress.TakeAnnounceToken();
        progress.FinishUnadoptedScan(runToken);
        Check(runToken != 0u && progress.MinUnadoptedCoinToken == runToken, "income reset has pending minimum");
        Check(coinAttractSnapshot.TryBeginSnapshot(attractFrame, false) &&
            !coinAttractSnapshot.TryBeginSnapshot(attractFrame, false), "warm attraction cache before income reset");
        ResetIncomeState();
        Check(progress.MinUnadoptedCoinToken == 0u, "income reset clears pending minimum");
        Check(coinAttractSnapshot.TryBeginSnapshot(attractFrame, false),
            "income reset invalidates the current-frame attraction snapshot");
        ExpectReset(true);
    }
    public static int Run() { new EtgMultiplayerPlugin().Exercise(); return checks; }
}
}
"@
$compiled = @(Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:5' -ErrorAction Stop -PassThru |
    Where-Object FullName -ceq $plugin)
if ($compiled.Count -ne 1) { throw 'Expected one compiled plugin fixture' }
$fixture = $compiled[0]
$checks = $fixture::Run()
"PASS T3-P2-W1-03 C#5 in-memory checks=$checks sources=$($index.Sources.Count) private=3 externalWrites=0 ref/out=0 collectionEscapes=0 negatives=$($controls.Count+4) wake=0.5s retry=16/24 mint=64 reset=-10f isolation=OK realPort=OK resetTokens=OK sameFrameResample=OK"
