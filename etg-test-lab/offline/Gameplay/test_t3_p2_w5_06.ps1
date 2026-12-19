#requires -Version 7.0
# #2683: parse the entire product; compile the real income owner and its callers in memory.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$state = 'EtgMultiplayer.EtgMultiplayerCurrencyState'
$core = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.IncomeBaselinePersistenceCore'
function Member([string]$id) { Get-TestMember -Index $index -Id $id }
function Method([string]$name) { Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name }
function Check([bool]$ok, [string]$why) { if (!$ok) { throw $why } }

$targets = 'incomeBaselineId','incomeBranchAuthority','incomePersistAt'
$expectedTypes = 'Guid','Guid','float'
$views = 'BaselineId','BranchAuthority','PersistAt'
$holder = Member "F:$state.incomeBaselinePersistence"
Check ($holder.Node.Modifiers.ToString() -ceq 'internal readonly' -and
    $holder.Node.Declaration.Variables[0].Initializer.Value.ToString() -ceq 'new IncomeBaselinePersistenceCore()') 'owner lifetime'
$fields = @($core.Node.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
Check ($fields.Count -eq 3) 'expected exactly three scalar storage fields'
foreach ($i in 0..2) {
    $f = Member ("F:EtgMultiplayer.IncomeBaselinePersistenceCore." + $targets[$i])
    Check ($f.Node.Modifiers.ToString() -ceq 'private' -and $f.Node.Declaration.Type.ToString() -ceq $expectedTypes[$i]) "storage: $($targets[$i])"
    $p = Member ("P:$state." + $targets[$i])
    Check ($p.Node.Type.ToString() -ceq $expectedTypes[$i] -and $p.Node.AccessorList.Accessors.Count -eq 1 -and
        $p.Node.AccessorList.Accessors[0].Keyword.Text -ceq 'get' -and
        $p.Node.AccessorList.Accessors[0].Body.Statements[0].Expression.ToString() -ceq ("incomeBaselinePersistence." + $views[$i])) "facade: $($targets[$i])"
}
foreach ($m in $core.Node.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { continue }
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        Check ($m.Type.ToString() -cin $expectedTypes -and $m.AccessorList.Accessors.Count -eq 1 -and
            $m.AccessorList.Accessors[0].Keyword.Text -ceq 'get') "writable, ref or mutable core view: $m"
    } else {
        Check ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $m.ReturnType.ToString() -ceq 'void' -and
            @($m.ParameterList.Parameters | Where-Object { $_.Modifiers.Count -gt 0 }).Count -eq 0) "mutable return/ref/out escape: $m"
    }
}

# All source trees were parsed at C# 5 above. Do not classify array[s.incomePersistAt] = ... as a scalar write.
function Violations($tree) {
    if ($tree.ToString() -cnotmatch 'incomeBaselineId|incomeBranchAuthority|incomePersistAt|\\[uU]') { return }
    $syntax = $tree.GetRoot()
    if ($syntax.ContainsDirectives) {
        foreach ($v in $syntax.DescendantTrivia()) {
            if ($v.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::DisabledTextTrivia) { continue }
            foreach ($t in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($v.ToString())) {
                if ($t.ValueText -cin $targets) { "unexamined conditional target $($tree.FilePath): $($t.Text)"; break }
            }
        }
    }
    foreach ($t in $syntax.DescendantTokens()) {
        if ($t.ValueText -cnotin $targets) { continue }
        if ($tree.FilePath -eq $core.Path -and $core.Node.Span.Contains($t.Span)) { continue }
        $n = $t.Parent
        if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
            $n.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { "duplicate storage: $n"; continue }
        if ($n -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
        while ($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax] -or
              ($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $n.Parent.Name.Span.Equals($n.Span))) { $n = $n.Parent }
        $p = $n.Parent
        if (($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $p.Left.Span.Equals($n.Span)) -or
            ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $p.RefKindKeyword.Text -cin 'ref','out','in') -or
            ($p.Kind().ToString() -cin 'PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression',
                'RefExpression','MakeRefExpression','AddressOfExpression')) { "$($tree.FilePath): $p" }
    }
}
$leaks = @(foreach ($tree in $index.Compilation.SyntaxTrees) { Violations $tree })
Check (!$leaks.Count) ("external storage/write/ref/out: " + ($leaks -join '; '))
$negative = 's.incomeBaselineId = id;', '(s.incomePersistAt) += 1f;', '++s.incomePersistAt;', 's.@incomePersistAt--;',
    'F(ref s.incomeBranchAuthority);','F(out s.incomeBaselineId);'
foreach ($case in $negative) {
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Other { void M() { $case } }", $core.Node.SyntaxTree.Options)
    Check (!@($t.GetDiagnostics()).Count -and @(Violations $t).Count -eq 1) "negative control missed: $case"
}
$t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('class Other { void M() { slots[s.incomeBaselineId] = s.incomeBranchAuthority; } }', $core.Node.SyntaxTree.Options)
Check (!@(Violations $t).Count) 'ordinary scalar read misclassified'

function Statements($member) { foreach ($s in $member.Node.Body.Statements) { $s.ToString() } }
function Slice($member, [string]$first, [string]$last) {
    $ss = @(Statements $member)
    $lo = [Array]::IndexOf($ss, $first); $hi = [Array]::IndexOf($ss, $last)
    Check ($lo -ge 0 -and $hi -ge $lo -and $lo -eq [Array]::LastIndexOf($ss,$first) -and $hi -eq [Array]::LastIndexOf($ss,$last)) "non-unique phase: $($member.Name)"
    $ss[$lo..$hi]
}
$reset = Method 'ResetIncomeState'
Check ($reset.Node.Body.Statements[0].ToString() -ceq 'WaitForIncomeRecoveryWrite();') 'wait before reset'
$resetPhase = @(Slice $reset 'currencyState.ClearIncome();' 'currencyState.coinIncomeProgress.ResetBaselineRequest();')
$clear = @(Statements (Member 'M:EtgMultiplayer.IncomeBaselinePersistenceCore.ClearIncomeIdentity'))
Check (($clear -join ' ') -ceq 'incomeBaselineId = Guid.Empty; incomeBranchAuthority = Guid.Empty;') 'clear the baseline, then the branch'
function Actual-RecoveryType([string]$leaf, [string]$owner) {
    $path=Join-Path $root "src/Session/$leaf"
    $unit=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
    $nodes=@($unit.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner
    })
    Check ($nodes.Count -eq 1) "current recovery owner: $owner"
    $nodes[0]
}
function Actual-RecoveryMethod($owner,[string]$name) {
    $nodes=@($owner.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    Check ($nodes.Count -eq 1) "current recovery method: $name"
    $nodes[0]
}
$coordinator=Actual-RecoveryType 'EtgMultiplayerRecoveryCommit.cs' 'RecoveryCommitCoordinator'
$recoveryPort=Actual-RecoveryType 'EtgMultiplayerModSessionFloorBridge.cs' 'RecoveryCommitPort'
$publish=Actual-RecoveryMethod $coordinator 'Publish'
$walletInstall=Actual-RecoveryMethod $coordinator 'InstallRecoveryWallet'
$progress=Actual-RecoveryMethod $recoveryPort 'InstallProgress'
$published=Slice ([pscustomobject]@{Node=$publish;Name='Publish'}) 'host.InstallRecords(restore);' 'host.NotifyInstalled(restore);'
Check ($published.Count -eq 6 -and $published[1] -ceq 'InstallRecoveryWallet(restore.wallet, restore.walletAfter);' -and
    $published[2] -ceq 'host.InstallProgress(restore);' -and
    ($published[3] -creplace '\s','') -ceq 'if(restore.snapshot.floor==restore.floor&&restore.snapshot.damageWire==restore.wire)host.RestoreCredit(restore.snapshot.damageGeneration,restore.snapshot.damageApplied,restore.snapshot.damageSequence);' -and
    $published[4] -ceq 'restore.completed = true;') 'recovery publish/order or conditional damage changed'
$progressPhase=Slice ([pscustomobject]@{Node=$progress;Name='InstallProgress'}) 'plugin.currencyState.InstallIncome();' 'plugin.currencyState.incomeBaselinePersistence.AdoptAuthoritativeBranch(restore.snapshot.incomeBranch);'
$journalPhase=@($published[1]; foreach($step in $progressPhase){$step.Substring('plugin.'.Length)})
$tick = @(Statements (Method 'TickCurrency'))
Check ([Array]::IndexOf($tick,'float now = Time.unscaledTime;') -ge 0 -and
       [Array]::IndexOf($tick,'TickIncomePersist(now);') -gt [Array]::IndexOf($tick,'float now = Time.unscaledTime;')) 'per-frame persistence clock'
$flow = (Member 'T:EtgMultiplayer.CurrencyBaselineFlow').Node
$flowNames = 'InstallIncomeBaseline','TryPrepareBaselineCoinState','baselineIdFrom','InstallLocalIncomeBaseline','AdoptIncomeContinuation'
$flowMethods = @($flowNames | ForEach-Object { (Actual-RecoveryMethod $flow $_).ToString() })
$forward = @(Statements (Method 'AdoptIncomeContinuation'))
Check ($forward.Count -eq 1 -and $forward[0] -ceq 'CurrencyBaselineFlow.AdoptIncomeContinuation(new CurrencyBaselinePort(this), branch, commitSeq, cumulative);') 'continuation forward'
Check (((Actual-RecoveryMethod $flow 'AdoptIncomeContinuation').Body.Statements.ForEach({$_.ToString()})) -join ' ' -ceq
    'port.WaitRecoveryWrite(); port.Progress.ResetPersistWork(); port.Persistence.MakePersistDue(); port.Progress.ClearContinuationWatermark(); port.ResetLedger(branch, commitSeq, cumulative); port.ClearContinuationCaches(); port.Wallet(); InstallLocalIncomeBaseline(port, commitSeq, cumulative); port.CountInstall();') 'continuation order'
function Project-PortNodes($owner, [string[]]$names) {
    foreach ($name in $names) {
        $matches = @($owner.Members | Where-Object {
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
             $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name
        })
        Check ($matches.Count -eq 1) "unique port member: $name"
        $matches[0].ToString()
    }
}
function Project-Port($entry, [string[]]$names) {
    $port = $entry.Node
    $lines = @($port.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax]
    })
    Check ($lines.Count -eq 2) "one real port field and constructor: $($port.Identifier.ValueText)"
    ($port.ToString().Substring(0,$port.OpenBraceToken.SpanStart-$port.SpanStart) + '{' +
        ((@($lines.ForEach({$_.ToString()})) + @(Project-PortNodes $port $names)) -join [char]10) + '}')
}
$ports = 'Floor','Participant','Authority','Restored','Namespace','Progress','Persistence','Ledger','Frontier','CoinSize','TerminalSize',
    'AckDurableCode','AckInMemoryCode','AckRecoverRequiredCode','AckNeedBaselineCode','Wallet','Ack','Log','Request','Template',
    'RejectLedger','BeginBarrier','Ready','InstallIncome','Relabel','CountInstall','Persist','PublishCoins','Commit','Credit',
    'InstallLocal','WaitRecoveryWrite','ResetLedger','ClearContinuationCaches'
$flowInterface = $flow.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InterfaceDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IPort' }
$flowInterfaceProjection = (Project-PortNodes $flowInterface $ports) -join [char]10
$baselinePort = Project-Port (Member "T:$plugin.CurrencyBaselinePort") $ports
$durability = (Member 'T:EtgMultiplayer.IncomeJournalDurability').Node
$durableMethodNames = 'CommitContentHash','SyntheticCommit','RequestIncomePersist','TickIncomePersist','WaitForIncomeRecoveryWrite','CompleteIncomeRecoveryWrite','WriteIncomeJournal'
$durableMethods = @($durableMethodNames | ForEach-Object { (Actual-RecoveryMethod $durability $_).ToString() })
$durablePorts = 'Now','PersistSeconds','RetrySeconds','MaxAttempts','Client','Participant','LocalWallet','JournalPath','Enqueue','Done','Wait','Log','Ack'
$durableInterface = $durability.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InterfaceDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IPort' }
$durableInterfaceProjection = (Project-PortNodes $durableInterface $durablePorts) -join [char]10
$journalPort = Project-Port (Member "T:$plugin.IncomeJournalPort") $durablePorts

# The full baseline installer, continuation, durability and flush methods are real; only non-income/native effects,
# clock, writer and unrelated session domains below are stand-ins. The two long reset/journal methods use contiguous AST phases.
$nl = [Environment]::NewLine
$types = foreach ($type in 'WireSessionKey','PersistState','WalletApplication','CoinIncomeProgressCore','CoinAnnounceRingRules','CoinOrigin',
    'IncomeOutcome','IncomeApplyResult','IncomeCommit','IncomeApplicator','IncomeLedger','IncomeBaselinePersistenceCore','CoinTerminalLedger','CoinTerminalState') { (Member "T:EtgMultiplayer.$type").Source }
$gate = (Member "T:$state.IncomeBaselineGateCore").Path
$gateSource = [IO.File]::ReadAllText($gate)
$ns = (Member 'T:EtgMultiplayer.CoinNamespaceInstallCore').Node
$nsFields = @($ns.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Declaration.Variables.Count -eq 1 -and $_.Declaration.Variables[0].Identifier.ValueText -cin 'coinNamespace','installingCoinNamespace' })
Check ($nsFields.Count -eq 2) 'coin namespace fields'
$nsProjection = 'internal sealed class CoinNamespaceInstallCore {' + ((@($nsFields.ForEach({$_.ToString()})) + @(Project-PortNodes $ns @('NeedsReplacement'))) -join [char]10) + '}'
$sf = foreach ($name in 'incomeBaselinePersistence','coinIncomeProgress','incomeWallets','incomeLedger','incomeRecoveryWrite','writingIncomePayload',
    'failedIncomeJournalPath','failedIncomeJournalBranch','writingIncomeWallet','writingIncomeBranch','writingIncomeCommit','writingIncomeCumulative',
    'incomePersistWrites','incomePersistFailures','incomeBaselineInstalls','incomeBaselineRelabels','coinTerminals') { (Member "F:$state.$name").Source }
$sp = foreach ($name in $targets + @('incomePersistPending','incomePersistAttempts')) { (Member "P:$state.$name").Source }
$pm = foreach ($name in 'LocalWallet','WalletFor','IncomeBranch','NpcAuthorityBranch','baselineIdFrom','CommitContentHash','SyntheticCommit',
    'InstallIncomeBaseline','InstallLocalIncomeBaseline','AdoptIncomeContinuation','RequestIncomePersist','TickIncomePersist',
    'WaitForIncomeRecoveryWrite','CompleteIncomeRecoveryWrite','WriteIncomeJournal','FlushRecoveryWrites','PutIncomeWord64','PutIncomeWord32') { (Method $name).Source }
$pc = foreach ($name in 'RecoveryPersistSeconds','IncomePersistRetrySeconds','IncomePersistMaxAttempts','AckInMemory','AckDurable','AckRecoverRequired','AckNeedBaseline',
    'RecoveryKindIncome','CoinBaselineCoinSize','CoinBaselineTerminalSize') { (Member "F:$plugin.$name").Source }
$pc += (Member "T:$plugin.StatsBytes").Source
$pc += (Member "T:$plugin.ClientRecoverySaveResult").Source
$mask = (Member 'F:EtgMultiplayer.PersonalCoinRules.SequenceMask').Source
$fixture = @"
using System;
using System.Collections.Generic;
$gateSource
namespace EtgMultiplayer {
internal sealed class CurrencyPickup { }
$nsProjection
$($types -join $nl)
static class PersonalCoinRules { $mask }
internal sealed partial class EtgMultiplayerCurrencyState {
$($sf -join $nl)
$($sp -join $nl)
    internal readonly List<int> coinClaims = new List<int>(), pendingIncomeCommits = new List<int>(), announceWindows = new List<int>();
}
internal static class CurrencyBaselineFlow {
    internal interface IPort {
$flowInterfaceProjection
    }
$($flowMethods -join $nl)
}
internal static class IncomeJournalDurability {
    internal interface IPort {
$durableInterfaceProjection
    }
$($durableMethods -join $nl)
}
public sealed class EtgMultiplayerPlugin {
$baselinePort
$journalPort
$($pc -join $nl)
$($pm -join $nl)
$walletInstall
    void ResetPhase() {
$($resetPhase.ForEach({ $_ + ' resetTrace.Add(ResetMask());' }) -join $nl)
    }
    void InstallJournalPhase(Restore restore) {
$($journalPhase.ForEach({ $_ + ' RecordJournal(restore);' }) -join $nl)
    }
"@ + @'
    // Readiness, game actors and the other recovery domains are not being tested here.
    readonly EtgMultiplayerCurrencyState currencyState = new EtgMultiplayerCurrencyState();
    static readonly RecoveryFileWriter recoveryFileWriter = new RecoveryFileWriter();
    static class Time { internal static float unscaledTime; internal static float time = 7000f; }
    sealed class PlayerController { internal sealed class Consumables { internal int Currency = 0; } internal Consumables carriedConsumables = new Consumables(); }
    sealed class GameManager { internal static GameManager Instance = new GameManager(); internal PlayerController PrimaryPlayer = new PlayerController(); }

    readonly CoinNamespaceInstallCore coinNamespaceInstall = new CoinNamespaceInstallCore();
    bool coinSnapshotApplying; uint coinSnapshotRevisionBoundary;
    sealed class Readiness { internal bool GameplayAllowed = false; internal void CancelInstall(string reason) { } }
    readonly Readiness recoveryReadiness = new Readiness();
    static Guid Id(int key) { return new Guid(key, 2, 3, new byte[8]); }
    readonly Guid participantId = Id(1);
    Guid localBranch = Id(2), branchAtBarrier;
    bool IsClient = true, prepare = true, ready = true, hosting = false, clientRecoveryDirty = false, sessionStarted = false;
    int myFloor = 1, hostFloorCounter = 1, durableAcks;
    readonly Dictionary<string,object> failedClientRecoveryWrites = new Dictionary<string,object>();
    readonly string clientRecoveryPath = null;
    Guid CurrentBranchId() { return localBranch; }
    string IncomeJournalPath() { return "memory-income"; }
    void BeginRecoveryBarrier(string label, ushort floor) { branchAtBarrier = currencyState.incomeBranchAuthority; }
    bool IncomeApplicationReady(bool installing) { return ready; }
    ulong lastAckCommit;
    byte lastAckCode;
    void SendIncomeAck(ulong commit, byte code) { lastAckCommit = commit; lastAckCode = code; if (code == AckDurable) durableAcks++; }
    void LogBoth(string message) { }
    CurrencyPickup CoinPickupFromWire(ushort value) { throw new Exception("unexpected native coin"); }
    void RequestIncomeBaseline(string reason) { throw new Exception("unexpected missing coin template"); }

    void InstallBaselineCoinState(byte[] bytes, int ta, int tc, int ca, int cc, uint cut, CoinTerminalLedger next, CurrencyPickup[] views, bool replace)
    { if (tc != 0 || cc != 0) throw new Exception("only the income part of an empty live set is tested"); }
    void TickRecoveryReceive() { }
    bool CompleteClientRecoveryWrite(bool wait) { return true; }
    ClientRecoverySaveResult SaveClientRecovery(bool wait, bool allowDisconnected) { return ClientRecoverySaveResult.NotRequired; }
    void RetryFailedClientRecoveryWrite(string path) { throw new Exception("unexpected non-income I/O"); }
    sealed class Restore { internal WalletApplication wallet, walletAfter; internal Snapshot snapshot = new Snapshot(); }
    sealed class Snapshot { internal Guid incomeBranch; }
    readonly List<int> journalTrace = new List<int>(), resetTrace = new List<int>();
    void RecordJournal(Restore r) {
        journalTrace.Add((r.wallet.PendingBaselineId == r.walletAfter.PendingBaselineId ? 16 : 0)
            | (currencyState.incomeBaselineId == r.walletAfter.PendingBaselineId ? 8 : 0)
            | (currencyState.incomeBranchAuthority == r.snapshot.incomeBranch ? 4 : 0)
            | (currencyState.incomeBaselineInstalled ? 2 : 0) | (currencyState.incomeWalletRestored ? 1 : 0));
    }
    int ResetMask() {
        return (currencyState.incomeBaselineInstalled ? 32 : 0) | (currencyState.incomeBaselineId != Guid.Empty ? 16 : 0)
            | (currencyState.incomeBranchAuthority != Guid.Empty ? 8 : 0) | (currencyState.incomeWalletRestored ? 4 : 0)
            | (currencyState.incomePersistPending || currencyState.incomePersistAttempts != 0 || currencyState.coinIncomeProgress.IncomePersistInFlight ? 2 : 0)
            | (currencyState.incomePersistAt != 0f ? 1 : 0);
    }

    static int checks;
    static void C(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
    void Install(ulong commit, long earned, Guid branch) {
        InstallIncomeBaseline(commit, earned, 0u, new byte[prepare ? 0 : CoinBaselineTerminalSize], 0, prepare ? 0 : 1, 0, 0, branch);
    }
    void ExerciseIdentity() {
        var s = currencyState;
        var wallet = LocalWallet();
        var host = Id(11);
        C(ResetMask() == 0 && s.incomePersistAt == 0f, "empty defaults");
        C(NpcAuthorityBranch() == Guid.Empty && IncomeBranch() == localBranch, "unknown client branch: NPC has no fallback");
        IsClient = false;
        C(NpcAuthorityBranch() == localBranch && IncomeBranch() == localBranch, "host fallback");
        IsClient = true;
        prepare = false;
        Install(10, 70, host);
        C(s.incomeBranchAuthority == Guid.Empty && s.incomeBaselineId == Guid.Empty, "unprepared live set cannot publish identity");
        prepare = true; ready = false;
        Install(10, 70, host);
        C(branchAtBarrier == host && s.incomeBranchAuthority == host && NpcAuthorityBranch() == host, "prepared host branch before barrier");
        C(s.incomeBaselineId == Guid.Empty && !s.incomeBaselineInstalled && wallet.BranchId == localBranch, "not ready before wallet/baseline");
        ready = true;
        Install(10, 70, host);
        Guid computed = baselineIdFrom(host, 10, 70);
        C(s.incomeBaselineId == computed && wallet.PendingBaselineId == computed && s.incomeBranchAuthority == host, "full baseline source");
        C(wallet.BranchId == host && wallet.InMemoryAppliedEarned == 70 && wallet.DurableAppliedEarned == 0 &&
            s.incomeBaselineInstalled && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 70, "pending baseline is not durable");
        Install(9, 69, host);
        C(lastAckCommit == 9 && lastAckCode == AckInMemory && wallet.InMemoryAppliedCommit == 10
            && wallet.InMemoryAppliedEarned == 70 && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 70,
            "late baseline ACK must not roll back wallet or claim durability");
        Install(10, 71, host);
        C(lastAckCommit == 10 && lastAckCode == AckRecoverRequired && wallet.InMemoryAppliedEarned == 70
            && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 70, "same watermark with changed income rejects");
        s.ClearIncome();
        var after = new WalletApplication(); after.Reset(participantId, Id(12)); after.AdoptBaseline(14, 91, Id(13));
        var restore = new Restore { wallet = wallet, walletAfter = after }; restore.snapshot.incomeBranch = Id(14);
        InstallJournalPhase(restore);
        C(string.Join(",", journalTrace) == "16,18,26,27,31", "journal phase transitions");
        C(s.incomeBaselineId == Id(13) && s.incomeBranchAuthority == Id(14) && wallet.BranchId == Id(12), "journal uses restored wallet ID and snapshot branch separately");
        Install(15, 99, Id(15));
        C(s.incomeBaselineId == wallet.PendingBaselineId && s.incomeBaselineId == baselineIdFrom(Id(15),15,99) &&
            s.incomeBranchAuthority == Id(15) && s.incomeBaselineRelabels == 1, "restored cross-branch relabel");
        C(GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 70, "relabel does not double-credit");
        s.coinIncomeProgress.BeginPersist(); s.coinIncomeProgress.QueuePersist(); s.coinIncomeProgress.RecordPersistFailure();
        C(ResetMask() == 63, "seed all reset phases");
        ResetPhase();
        C(string.Join(",", resetTrace) == "31,7,3,1,0,0", "reset phase transitions");
        C(!s.incomePersistPending && !s.coinIncomeProgress.IncomePersistInFlight && s.incomePersistAttempts == 0 &&
            s.incomePersistAt == 0 && s.incomeBaselineId == Guid.Empty && s.incomeBranchAuthority == Guid.Empty, "reset final");
        // Distinct inputs expose substituting the ledger's argument for the wallet's own branch.
        localBranch = Id(17); s.SetWalletRestored(true);
        s.coinIncomeProgress.CaptureWatermark(72, 100); RequestIncomePersist();
        AdoptIncomeContinuation(Id(18), 20, 300);
        wallet = LocalWallet();
        C(s.incomeLedger.BranchId == Id(18) && wallet.BranchId == Id(17) && s.incomeBranchAuthority == Id(17), "local continuation's authority is the wallet");
        C(s.incomeBaselineId == wallet.PendingBaselineId && s.incomeBaselineId == baselineIdFrom(Id(17),20,300) &&
            wallet.DurableAppliedCommit == 20 && wallet.DurableAppliedEarned == 300, "local continuation baseline");
        C(!s.incomeWalletRestored && s.incomeBaselineInstalled && s.liveCoinsInstalled && !s.incomePersistPending &&
            s.incomePersistAt == 0f && s.coinIncomeProgress.PersistCommitSeq == 0 && s.coinIncomeProgress.PersistCumulative == 0, "continuation reset");
    }

    void ExerciseTiming() {
        var s = currencyState; var p = s.incomeBaselinePersistence; var wallet = LocalWallet(); var io = recoveryFileWriter;
        C(RecoveryPersistSeconds == 3f && IncomePersistRetrySeconds == 1.5f && IncomePersistMaxAttempts == 40, "existing timing constants");
        wallet.AdoptPendingBaseline(10, 80, Id(21)); Time.unscaledTime = 10f; RequestIncomePersist();
        C(s.incomePersistAt == 13f && s.incomePersistPending, "first request uses the unscaled clock");
        s.coinIncomeProgress.ResetPersistWork(); p.ScheduleAfterStart(100f, 3f);
        RequestIncomePersist();
        C(s.incomePersistAt == 103f, "max retains the later deadline");
        Time.unscaledTime = 300f; RequestIncomePersist();
        C(s.incomePersistAt == 103f, "pending request cannot postpone write");
        TickIncomePersist(102.9f);
        C(io.Enqueues == 0, "before deadline");
        TickIncomePersist(103f);
        C(io.Enqueues == 1 && s.incomePersistAt == 106f && s.coinIncomeProgress.IncomePersistInFlight && !s.incomePersistPending, "due at equality");
        RequestIncomePersist();
        C(s.incomePersistAt == 106f && s.incomePersistPending, "in-flight request does not postpone");
        C(io.LastPayload.Length == 40 && BitConverter.ToUInt64(io.LastPayload,16) == 10 && BitConverter.ToInt64(io.LastPayload,24) == 80, "real journal payload");
        io.Fail = true;
        for (int attempt = 1; attempt <= 41; attempt++) {
            if (attempt != 1) { TickIncomePersist(s.incomePersistAt); C(io.Enqueues == attempt, "retry becomes due"); }
            Time.unscaledTime = 500f + 10f * attempt;
            WaitForIncomeRecoveryWrite();
            C(s.incomePersistAt == Time.unscaledTime + (attempt > 40 ? 6f : 1.5f) &&
                s.incomePersistAttempts == attempt && s.incomePersistPending && s.failedIncomeJournalBytes != null, "retry " + attempt);
            C(wallet.DurableAppliedCommit == 0 && durableAcks == 0 && s.incomeRecoveryWrite == null, "failure cannot advance durability");
        }
        io.Fail = false;
        var seen = new List<float>(); io.OnEnqueue = delegate { seen.Add(s.incomePersistAt); };
        C(FlushRecoveryWrites(false, true) && seen.Count == 1 && seen[0] == 0f && io.Waits == 42, "force due and wait before deadline");
        C(wallet.DurableAppliedCommit == 10 && durableAcks == 1 && s.incomePersistAttempts == 0 &&
            !s.incomePersistPending && s.failedIncomeJournalBytes == null, "successful retry clears failed work");
        seen.Clear(); int before = io.Waits;
        wallet.AdoptPendingBaseline(11, 81, Id(22)); RequestIncomePersist();
        io.NextWait = delegate { wallet.AdoptPendingBaseline(12, 89, Id(23)); };
        C(FlushRecoveryWrites(false, true) && seen.Count == 2 && seen[0] == 0f && seen[1] == 0f && io.Waits == before + 2,
            "reconciled watermark forces a second due/tick/wait");
        C(wallet.DurableAppliedCommit == 12 && wallet.DurableAppliedEarned == 89 && !s.incomePersistPending && durableAcks == 3, "second write covers newest watermark");
        float normal = s.incomePersistAt; before = io.Enqueues;
        C(FlushRecoveryWrites(false,true) && normal > Time.unscaledTime && s.incomePersistAt == normal && io.Enqueues == before, "idle flush preserves deadline");
        byte[] failed = new byte[] { 8, 9, 1 }; s.failedIncomeJournalBytes = failed; s.failedIncomeJournalPath = "retry-only";
        s.failedIncomeJournalBranch = wallet.BranchId; seen.Clear();
        C(FlushRecoveryWrites(false,true) && seen.Count == 1 && seen[0] == 0f && Object.ReferenceEquals(io.LastPayload,failed) &&
            s.failedIncomeJournalBytes == null && io.Waits == io.Enqueues, "failed-payload-only flush");
    }
    public static int Run() {
        checks = 0; Time.unscaledTime = 4f; GameManager.Instance = new GameManager();
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
        C(!Object.ReferenceEquals(a.currencyState.incomeBaselinePersistence, b.currencyState.incomeBaselinePersistence), "distinct owners");
        a.ExerciseIdentity();
        C(b.ResetMask() == 0, "second instance remains at defaults");
        b.ExerciseTiming();
        C(a.currencyState.incomePersistAt == 0f && a.currencyState.incomeBranchAuthority == Id(17) && a.currencyState.incomeBaselineId == baselineIdFrom(Id(17),20,300),
            "second instance cannot change first");
        return checks;
    }
}
internal sealed class RecoveryFileWriter {
    internal sealed class Write { internal string Path; internal bool Completed; internal Exception Error; }
    internal Action NextWait, OnEnqueue;
    internal bool Fail;
    internal int Enqueues, Waits;
    internal byte[] LastPayload;
    internal Write Enqueue(string path, byte kind, byte[] payload) {
        if (OnEnqueue != null) OnEnqueue();
        Enqueues++; LastPayload = payload; return new Write { Path = path };
    }
    internal bool IsCompleted(Write w) { return w.Completed; }
    internal void Wait(Write w) {
        Waits++; if (NextWait != null) { var cb = NextWait; NextWait = null; cb(); }
        w.Completed = true; if (Fail) w.Error = new InvalidOperationException("simulated offline writer failure");
    }
}
}
'@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0414,0649'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()

# Swap two real reset-phase statements in a second, in-memory projection.
$wrong = [string[]]$resetPhase.Clone()
$wrong[0],$wrong[1] = $wrong[1],$wrong[0]
$format = { $_ + ' resetTrace.Add(ResetMask());' }
$original = $resetPhase.ForEach($format) -join $nl
$reordered = $wrong.ForEach($format) -join $nl
$mutant = $fixture.Replace($original,$reordered).Replace('namespace EtgMultiplayer','namespace ReorderedW506')
Check ($original -cne $reordered -and $fixture.Contains($original)) 'could not construct reset negative control'
Add-Type -TypeDefinition $mutant -CompilerOptions '/langversion:5','/nowarn:0414,0649'
$reason = ''
try { $null = [ReorderedW506.EtgMultiplayerPlugin]::Run() } catch { $reason = $_.Exception.GetBaseException().Message }
Check ($reason -ceq 'reset phase transitions') "reset negative must fail the intended invariant: $reason"
"PASS T3-P2-W5-06 sources=$($index.Sources.Count) storage=3 private externalWrites=0 refOut=0 mutableEscapes=0 negative=$($negative.Count + 1) C#5=$count resetOrder=PASS retry=1..41 flush=PASS"
