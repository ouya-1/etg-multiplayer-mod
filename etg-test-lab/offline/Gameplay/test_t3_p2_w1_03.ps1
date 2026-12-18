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
foreach ($name in 'TryWakeHeadOfLineAnnounce','RecomputeMinUnadoptedCoinToken','TickClientAnnounces',
    'RecordHostRecentTeamMint','WorldCoinReset','ResetIncomeState','ClearWorldCoins') {
    $methods[$name] = (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Node
}

# Reject even a read of an old field outside the exact core, including escaped identifiers.
# The owner may only occur at the known call sites, never as an alias or replacement.
function Find-Escapes($idx) {
    foreach ($tree in $idx.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'coinAnnounce|hostRecentTeamMint|CoinAnnounceCursorCore|\\[uU]|\p{Cf}') { continue }
        foreach ($t in $tree.GetRoot().DescendantTokens()) {
            if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -eq $coreDecl.Path -and $core.Span.Contains($t.Span)) { continue }
            if ($t.ValueText -cin $storage) { $t.ValueText; continue }
            if ($t.ValueText -cnotin 'CoinAnnounceCursorCore','coinAnnounceCursor') { continue }
            if ($tree.FilePath -eq $ownerDecl.Path -and $owner.Span.Contains($t.Span)) { continue }
            $access = $t.Parent.Parent.Parent
            if ($access.Kind().ToString() -ceq 'SimpleMemberAccessExpression' -and
                (Tokens $access.Expression) -ceq 'currencyState.coinAnnounceCursor') {
                $method = $access.Parent
                while ($method -and $method.Kind().ToString() -ne 'MethodDeclaration') { $method = $method.Parent }
                if ($method -and $methods[$method.Identifier.ValueText] -eq $method) {
                    if ($access.Name.Identifier.ValueText -ceq 'TeamMintIndex' -and
                        $access.Parent.Parent.Kind().ToString() -ceq 'BracketedArgumentList') { continue }
                    if ($access.Parent.Kind().ToString() -ceq 'InvocationExpression' -and
                        $access.Name.Identifier.ValueText -cin 'IsWakeThrottled','RecordHeadWake','RetryStart',
                            'CompleteRetryPass','AdvanceTeamMint','ResetTeamMints','ResetAnnounces') { continue }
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
$controls = @(Find-Escapes $bad)
if (($controls -join ',') -cne 'coinAnnounceRetryCursor,hostRecentTeamMintCursor,coinAnnounceLastWakeAt,coinAnnounceRetryCursor,coinAnnounceCursor') {
    throw "Cursor negative controls: $controls"
}
$escapes = @(Find-Escapes $index)
if ($escapes.Count) { throw "External cursor access: $escapes" }

# Check relative ordering that cannot be distinguished from post-reset values alone.
function Require-Sequence($node, $text) {
    if (!(Tokens $node).Contains($text.Replace(' ',''))) { throw "Missing ordered sequence: $text" }
}
Require-Sequence $core 'coinAnnounceRetryCursor = 0; coinAnnounceLastWakeAt = -10f;'
$ring = 'Array.Clear(currencyState.hostRecentTeamMints,0,currencyState.hostRecentTeamMints.Length); currencyState.coinAnnounceCursor.ResetTeamMints();'
$announces = 'currencyState.minUnadoptedCoinToken = 0u; currencyState.coinAnnounceCursor.ResetAnnounces();'
Require-Sequence $methods.ResetIncomeState "$ring currencyState.clientClaims.Clear(); currencyState.announcedCoins.Clear(); currencyState.pendingAnnounceSendQueue.Clear(); $announces currencyState.rejectedCoinRefs.Clear();"
Require-Sequence $methods.ResetIncomeState 'ResetCoinBaselineTransfers(); WorldCoinReset();'
Require-Sequence $methods.WorldCoinReset "$ring coinAttractSnapshotFrame = -1;"
Require-Sequence $methods.ClearWorldCoins "currencyState.nextCoinAnnounceToken = 1u; $announces currencyState.localCollectedMetaCoins.Clear();"
Require-Sequence $methods.TryWakeHeadOfLineAnnounce 'head.nextAttemptAt = now; currencyState.coinAnnounceCursor.RecordHeadWake(now);'
Require-Sequence $methods.TickClientAnnounces 'sentThisFrame++; } currencyState.coinAnnounceCursor.CompleteRetryPass(start,keyCount); } currencyState.coinAnnounceScratchKeys.Clear();'
Require-Sequence $methods.RecordHostRecentTeamMint 'currencyState.hostRecentTeamMints[currencyState.coinAnnounceCursor.TeamMintIndex] = entry; currencyState.coinAnnounceCursor.AdvanceTeamMint();'

function Fields($parent, $names) {
    foreach ($name in $names -split '\s+') { (Get-TestMember -Index $index -Id "F:$parent.$name").Source }
}
$stateFields = Fields $state 'coinAnnounceCursor hostRecentTeamMints announcedCoins pendingAnnounceSendQueue
    coinAnnounceScratchKeys coinAnnounceDeadKeys minUnadoptedCoinToken nextCoinAnnounceToken worldCoins coinFlights
    coinIdByObject personalSpawnedCoinIds localCollectedMetaCoins pendingCoinExpirations rejectedCoinObjects'
$pluginFields = Fields $plugin 'currencyState HostRecentTeamMintCapacity CoinAnnounceWakeThrottleSeconds
    CoinAnnounceRetryBudgetPerFrame CoinAnnounceTotalBudgetPerFrame CoinAnnounceNewBudgetPerFrame CoinAnnounceRetrySeconds
    CoinAnnounceInactiveGraceSeconds CoinClaimAttemptBudget CoinClaimSlowRetrySeconds'
$types = foreach ($name in 'WorldCoin','CoinFlight','AnnouncedCoin','HostRecentTeamMint') {
    (Get-TestMember -Index $index -Id "T:$plugin.$name").Source
}
$rules = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CoinAnnounceRingRules').Source

# Whole product methods; substitute only game objects, transport and unrelated ledger dependencies.
$probe = @"
using System;
using System.Collections.Generic;
#pragma warning disable 0649, 0414, 0169
namespace EtgMultiplayer {
$core
$rules
struct Vector2 {}
class PickupMover {} class DebrisObject {} class Renderer {} class tk2dBaseSprite {}
class CurrencyPickup {
    public bool activeInHierarchy = true, PreventPickup;
    public CurrencyPickup gameObject { get { return this; } }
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
        rejectedCoinRefs = new List<int>(), coinRemoveResends = new List<int>();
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
    $($methods.Values -join [char]10)
    bool hosting, replacingCoinNamespace;
    bool IsClient { get { return !hosting; } }
    int coinAttractSnapshotFrame, coinNamespace, installingCoinNamespace;
    object pendingCoinSnapshot, manualPeer;
    List<int> coinBaselineDeliveries = new List<int>();
    List<uint> sent = new List<uint>();
    void WaitForIncomeRecoveryWrite() {}
    Guid CurrentBranchId() { return Guid.Empty; }
    void ResetCoinBaselineTransfers() { ExpectReset(true); }
    void RetireCoinView(WorldCoin coin) {}
    void TryExpireWorldCoin(WorldCoin coin, bool notify) {}
    void PruneRejectedCoinObjects(float now) {}
    bool TryCompleteAdoptedCoin(uint token, AnnouncedCoin coin) { return false; }
    void LogBoth(string line) {}
    void RequestIncomeBaseline(string reason) { throw new Exception(reason); }
    uint BuildCoinAnnounce(AnnouncedCoin coin, CurrencyPickup pickup) { return coin.token; }
    void SendWorldPacket(uint token, object peer) { sent.Add(token); }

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
        s.minUnadoptedCoinToken = 2;
        TryWakeHeadOfLineAnnounce(3, 1f);
        Check(s.minUnadoptedCoinToken == 1 && !c.IsWakeThrottled(1f, 0.5f), "missing head recomputes only");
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
        WorldCoinReset();
        Check(c.TeamMintIndex == 0 && s.hostRecentTeamMints[0].coinId == 0 && s.hostRecentTeamMints[63].coinId == 0, "world reset clears ring");
        Check(c.RetryStart(2) == 1 && c.IsWakeThrottled(1.6f, 0.5f), "world reset preserves announces");
        RecordHostRecentTeamMint(new WorldCoin { coinId = 77 });
        hosting = true;
        ClearWorldCoins();
        ExpectReset(false);
        Check(c.TeamMintIndex == 1 && s.hostRecentTeamMints[0].coinId == 77, "hosting floor keeps ring");
        hosting = false;
        c.RecordHeadWake(8f);
        c.CompleteRetryPass(0, 2);
        ClearWorldCoins();
        ExpectReset(true);
        RecordHostRecentTeamMint(new WorldCoin { coinId = 88 });
        c.RecordHeadWake(10f);
        c.CompleteRetryPass(0, 2);
        ResetIncomeState();
        ExpectReset(true);
    }
    public static int Run() { new EtgMultiplayerPlugin().Exercise(); return checks; }
}
}
"@
Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W1-03 C#5 in-memory checks=$checks sources=$($index.Sources.Count) private=3 externalWrites=0 ref/out=0 collectionEscapes=0 negatives=$($controls.Count) wake=0.5s retry=16/24 mint=64 reset=-10f isolation=OK"
