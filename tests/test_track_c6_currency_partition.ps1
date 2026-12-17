#requires -Version 7.0
# Offline C6 refactor gate. No game, transport, build outputs or shared test runners.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$src = Join-Path $repo 'src'
. (Join-Path $repo 'tools/test_input_index.ps1')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in Get-EtgmSourceFile $src) { $byLeaf.Add($item.Name, $item.FullName) }
$opts = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Parse-Unit([string]$code, [string]$label) {
    $tree = [CSharpSyntaxTree]::ParseText($code, $opts)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw "$label parse errors: $errors" }
    $tree.GetRoot()
}
function Member-Name($node) {
    if ($node -is [FieldDeclarationSyntax]) { return $node.Declaration.Variables[0].Identifier.ValueText }
    $node.Identifier.ValueText
}

# Compare complete Roslyn nodes (including signatures, statements and initializers)
# with the pinned input. The only edits allowed are the two rules' accessibility
# and the qualification of their existing call sites.
$old = git --no-optional-locks -C $repo --no-pager show '68f9f7f9:src/EtgMultiplayerCurrency.cs'
if ($LASTEXITCODE -ne 0) { throw 'C6 baseline 68f9f7f9 unavailable' }
$old = ($old -join [char]10) -creplace '(?<!static bool )\b(IsValidCoinToken|IsCoinTokenBefore)\(', 'CoinAnnounceRingRules.$1('
$old = $old -creplace 'private static bool (IsValidCoinToken|IsCoinTokenBefore)\(', 'internal static bool $1('
$old = $old.Replace('spawningSharedPickup = true;', 'pickupsLocalState.spawn.Enter();').
    Replace('spawningSharedPickup = previousSpawning;', 'pickupsLocalState.spawn.Restore(previousSpawning);')
# R2: map only the original write sequences; keep the historical member and order checks.
$old = $old -creplace 'incomeBaselineInstalled = false;\s+liveCoinsInstalled = false;', 'currencyState.InvalidatePair();'
$old = $old -creplace 'liveCoinsInstalled = true;\s+incomeBaselineInstalled = true;', 'currencyState.PublishPair();'
$old = $old -creplace 'incomeWalletRestored = false;\s+incomeBaselineInstalled = true;\s+//[^\n]+\s+//[^\n]+\s+liveCoinsInstalled = true;', 'currencyState.InstallLocal();'
$old = $old.Replace('incomeBaselineInstalled = true;', 'currencyState.InstallIncome();').
    Replace('incomeBaselineInstalled = false;', 'currencyState.ClearIncome();').
    Replace('incomeWalletRestored = false;', 'currencyState.SetWalletRestored(false);')
$original = (Parse-Unit $old '68f9f7f9').Members[0].Members[0]
$rules = 'CoinAnnounceRingRules'
$ruleNames = 'CoinTokenRingMod','CoinTokenRingHalf','IsValidCoinToken','IsCoinTokenBefore'
$files = [ordered]@{
    Currency = 'CurrencyPickupPrefix CurrencyPickupPostfix TickCurrency ResetIncomeState WorldCoinReset ClearWorldCoins'
    CurrencyClaims = 'BeginLocalCoinClaim HandleCoinClaim GrantTeamIncome GrantPersonalCoinReturn FinishCoin SendIncomeAck'
    CurrencyWorldView = 'ObserveWorldCoin HandleCoinSpawn CreateCoinReplica TryExpireWorldCoin'
    CurrencyAnnounceRuntime = 'HandleCoinAnnounce HandleCoinAdopt TickClientAnnounces RecomputeMinUnadoptedCoinToken'
    CurrencyBaseline = 'InstallIncomeBaseline InstallBaselineCoinState IncomeDomainProvider IncomeDomainReady OnIncomeRecoveryCancelled'
    CurrencyDurability = 'LocalWallet IncomeBranch WalletFor TickIncomePersist ReconcileIncomeJournal'
    CurrencyPacketAdapters = 'HandleCoinLedger BuildCoinSpawn BuildCoinClaim BuildCoinGrant BuildCoinAdopt BuildCoinRemove'
    CoinAnnounceRingRules = $ruleNames -join ' '
}
# C# distinguishes the nextCoinClaimId field from NextCoinClaimId().
$nodes = [Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
$owners = [hashtable]::new([StringComparer]::Ordinal)
foreach ($part in $files.Keys) {
    $path = $byLeaf.get_Item("EtgMultiplayer$part.cs")
    $lines = [IO.File]::ReadAllLines($path)
    $limit = if ($part -eq 'Currency') { 1399 } else { 999 } # stricter C6 plan
    if ($lines.Length -gt $limit) { throw "$part exceeds $limit lines" }
    $unit = Parse-Unit ($lines -join [char]10) $part
    $ns = $unit.Members[0]
    $type = $ns.Members[0]
    $header = if ($part -eq $rules) { 'internal static class CoinAnnounceRingRules' } else { 'public partial class EtgMultiplayerPlugin' }
    if ($unit.Members.Count -ne 1 -or $ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
        $type -isnot [ClassDeclarationSyntax] -or "$($type.Modifiers) class $($type.Identifier)" -cne $header) {
        throw "$part unexpected class/namespace"
    }
    foreach ($node in $type.Members) {
        $name = Member-Name $node
        if ($nodes.Contains($name)) { throw "duplicate C6 member: $name" }
        if (($part -eq $rules) -ne ($ruleNames -ccontains $name)) { throw "misplaced rule: $name" }
        $nodes.Add($name, $node)
        $owners[$name] = $part
    }
    foreach ($anchor in $files[$part].Split(' ')) {
        if ($owners[$anchor] -ne $part) { throw "missing $part.$anchor" }
    }
    Write-Host "$part $($lines.Length) lines"
}
if ($nodes.Count -ne $original.Members.Count) { throw 'unexpected C6 member count' }
foreach ($prior in $original.Members) {
    $name = Member-Name $prior
    if (!$nodes.Contains($name) -or !$prior.IsEquivalentTo($nodes[$name], $false)) {
        throw "changed/missing C6 member: $name"
    }
}
$fields = foreach ($prior in $original.Members) {
    if ($prior -is [FieldDeclarationSyntax] -and (Member-Name $prior) -notin $ruleNames) { Member-Name $prior }
}
$rootFields = foreach ($name in $nodes.Keys) {
    if ($owners[$name] -eq 'Currency' -and $nodes[$name] -is [FieldDeclarationSyntax]) { $name }
}
if (($fields -join ',') -cne ($rootFields -join ',')) { throw 'C6 field order or location drift' }
$loot = [IO.File]::ReadAllText($byLeaf.get_Item('EtgMultiplayerWorldLoot.cs'))
if ($loot -cnotmatch 'InstallPatch\(harmony,\s*"CurrencyPickup\.Pickup\(prefix\+postfix\)",\s*currencyPickup,\s*"CurrencyPickupPrefix",\s*"CurrencyPickupPostfix"\)') {
    throw 'WorldLoot currency pickup hook binding missing'
}
Write-Host "Roslyn: $($nodes.Count)/$($original.Members.Count) members, $($fields.Count) ordered root fields, WorldLoot hooks OK"

# Project the actual declarations, provider, install, cleanup and terminal methods.
# Only game views, I/O and the surrounding session are simulated.
function Related-Node([string]$file, [string]$name) {
    $unit = Parse-Unit ([IO.File]::ReadAllText($byLeaf.get_Item("EtgMultiplayer$file.cs"))) $file
    $found = @($unit.DescendantNodes() | Where-Object {
        ($_ -is [StructDeclarationSyntax] -or $_ -is [MethodDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name
    })
    if ($found.Count -ne 1) { throw "expected a unique $file.$name" }
    $found[0].ToString()
}
$key = Related-Node Protocol WireSessionKey
$matchesNamespace = Related-Node ModSessionFloorBridge RecoveryNamespaceMatches
$methods = @(
    'LocalWallet','WalletFor','IncomeBranch','IncomeDomainReady','OnIncomeRecoveryCancelled','InstallBaselineCoinState',
    'RecomputeMinUnadoptedCoinToken','TryCompleteAllAdoptedCoins','TryCompleteAdoptedCoin','FinishCoin','TryExpireWorldCoin',
    'RetireCoinView','ClearWorldCoins','WorldCoinReset','ResetIncomeState','ResetCoinPickupLatch','OnNativeMetaPickup','IsTeamCoin'
)
$projection = foreach ($name in $nodes.Keys) {
    if ($owners[$name] -ne $rules -and ($nodes[$name] -isnot [MethodDeclarationSyntax] -or $name -cin $methods)) {
        $nodes[$name].ToString()
    }
}
$fixture = @"
using System;
using System.Collections.Generic;
using Ring = EtgMultiplayer.CoinAnnounceRingRules;
namespace UnityEngine { class Object { public static void Destroy(object obj) {} } }
namespace EtgMultiplayer {
$key
class RecoveryFileWriter { public class Write {} }
class PickupMover {} class Renderer {} class tk2dBaseSprite {}
struct Vector2 { public float x, y; }
class DebrisObject { public bool Static; }
class PickupObject {}
class CurrencyPickup : PickupObject {
    public bool IsMetaCurrency, PreventPickup;
    public int GetInstanceID() { return 91; }
    public object gameObject;
    public DebrisObject debris;
    public CurrencyPickup transform { get { return this; } }
    public Vector2 position;
    private bool m_hasBeenPickedUp = true;
    public bool Latched { get { return m_hasBeenPickedUp; } }
}
class PlayerController {}
class GameManager {
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public partial class EtgMultiplayerPlugin {
$(& (Join-Path $PSScriptRoot 'test_v8_r1_shared_pickup_spawn_scope.ps1') -ProjectionOnly)
$(& (Join-Path $PSScriptRoot 'test_v8_r2_income_baseline_gate.ps1') -ProjectionOnly)
$($projection -join [char]10)
$matchesNamespace
    Guid participantId = Guid.NewGuid(), runId = Guid.NewGuid(), wireSessionId = Guid.NewGuid(), branch = Guid.NewGuid();
    uint sessionEpoch = 7, localOriginBinding = 2;
    int myFloor = 3, hostFloorCounter = 3, coinAttractSnapshotFrame, flights, removals;
    ulong coinNamespace = 1, installingCoinNamespace;
    object pendingCoinSnapshot;
    bool hosting, replacingCoinNamespace, viewReady;
    bool IsClient { get { return !hosting; } }
    Guid CurrentBranchId() { return branch; }
    RecoveryReadiness recoveryReadiness = new RecoveryReadiness();
    List<object> coinBaselineDeliveries = new List<object>();
    void LogBoth(string s) {}
    void WaitForIncomeRecoveryWrite() {}
    void ResetCoinBaselineTransfers() {}
    bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    void StartCoinFlight(uint id, byte slot) {
        if (!worldCoins.ContainsKey(id)) throw new Exception("retired before flight");
        flights++;
    }
    void HostAnnounceCoinRemoval(uint id) { removals++; }
    bool ApplyLiveCoinBaseline(byte[] data, int offset, int count, CurrencyPickup[] views) { return viewReady; }

    static int checks;
    static void Check(bool ok, string name) {
        if (!ok) throw new Exception(name);
        ++checks;
    }
    void Tokens() {
        const uint n = 0x00FFFFFEu, half = n / 2;
        Check(n == PersonalCoinRules.SequenceMask - 1u, "issuer bound");
        Check(!Ring.IsValidCoinToken(0), "zero");
        Check(Ring.IsValidCoinToken(1) && Ring.IsValidCoinToken(n), "inclusive endpoints");
        Check(!Ring.IsValidCoinToken(n+1) && !Ring.IsValidCoinToken(uint.MaxValue), "reserved");
        Check(Ring.IsCoinTokenBefore(n,1) && !Ring.IsCoinTokenBefore(1,n), "wrap");
        Check(!Ring.IsCoinTokenBefore(n,n) && !Ring.IsCoinTokenBefore(1,1), "equal");
        Check(!Ring.IsCoinTokenBefore(1,1+half) && !Ring.IsCoinTokenBefore(1+half,1), "half turn");
        Check(!Ring.IsCoinTokenBefore(n,half) && !Ring.IsCoinTokenBefore(half,n), "wrapped half turn");
        Check(Ring.IsCoinTokenBefore(n,half-1) && !Ring.IsCoinTokenBefore(n,half+1), "around half");
        announcedCoins.Add(1, new AnnouncedCoin());
        announcedCoins.Add(n, new AnnouncedCoin());
        RecomputeMinUnadoptedCoinToken();
        Check(minUnadoptedCoinToken == n, "oldest across wrap");
        announcedCoins[n].adoptedCoinId = 1;
        RecomputeMinUnadoptedCoinToken();
        Check(minUnadoptedCoinToken == 1, "adopted skipped");
    }
    void Recovery() {
        RecoveryReadiness r = recoveryReadiness;
        var income = new IncomeDomainProvider(this, "income");
        var live = new IncomeDomainProvider(this, "live-coins");
        r.Register(income); r.Register(live);
        r.Bind(new WireSessionKey(wireSessionId, sessionEpoch), runId, branch, (ushort)myFloor, localOriginBinding);
        RecoveryBaseline b = r.Current;
        r.BeginStaging(b);
        Check(r.BeginInstalling() && r.TryPublish(b), "start recovery");
        Check(liveCoinsInstalled && !incomeBaselineInstalled, "initial flags");
        Check(!r.Evaluate() && r.MissingDomains().Count == 2, "live alone insufficient");
        currencyState.InvalidatePair();
        currencyState.InstallIncome();
        incomeInstalledNamespace = b;
        Check(!r.Evaluate() && income.IsReady(b) && !live.IsReady(b), "income alone insufficient");
        LocalWallet().BranchId = Guid.NewGuid();
        Check(!income.IsReady(b), "wrong wallet");
        LocalWallet().BranchId = branch;
        incomeInstalledNamespace.Floor++;
        Check(!income.IsReady(b), "wrong installed floor");
        var a = new AnnouncedCoin { adoptedCoinId = 99, adoptedRevision = 1 };
        announcedCoins[8] = a;
        coinTerminals.CutRevision = 1;
        Check(!TryCompleteAdoptedCoin(8,a), "cut waits for both installs");
        viewReady = true;
        InstallBaselineCoinState(null,0,0,0,0,1,new CoinTerminalLedger(),null);
        Check(r.Evaluate() && r.GameplayAllowed && income.IsReady(b) && live.IsReady(b), "paired install");
        Check(!announcedCoins.ContainsKey(8), "covered adoption retired");
        Check(!IncomeDomainReady("unknown",b), "unknown domain");
        RecoveryBaseline other = b; other.SessionEpoch++;
        Check(!live.IsReady(other) && !income.IsReady(other), "stale session");
        viewReady = false;
        InstallBaselineCoinState(null,0,0,0,0,1,new CoinTerminalLedger(),null);
        Check(!r.GameplayAllowed && r.Stage == RecoveryStage.Suspended, "incomplete replacement revokes readiness");
        Check(!liveCoinsInstalled && !incomeBaselineInstalled && !incomeInstalledNamespace.IsValid, "both installs cancelled");
        hosting = true;
        Check(income.IsReady(b) && live.IsReady(b) && !live.IsReady(other), "host authority still scoped");
    }
    void Terminals() {
        var c = new WorldCoin { coinId = 11, floor = myFloor, phase = CoinPhaseGrounded };
        worldCoins[c.coinId] = c;
        Check(coinTerminals.MarkGrounded(11,1), "grounded");
        FinishCoin(c,2,4);
        FinishCoin(c,3,5);
        Check(flights == 1 && c.collectorSlot == 2 && !worldCoins.ContainsKey(11), "collect once");
        Check(!coinTerminals.InstallGroundedPose(11,9), "no late pose revival");
        Check(!coinTerminals.InstallTerminal(11,CoinTerminalState.Expired,10), "collection wins");
        var expired = new WorldCoin { coinId = 12, floor = myFloor, phase = CoinPhaseGrounded };
        worldCoins[12] = expired;
        Check(TryExpireWorldCoin(expired,true) && removals == 1 && !worldCoins.ContainsKey(12), "expire");
        FinishCoin(expired,2,7);
        Check(flights == 1 && expired.phase == CoinPhaseExpired && coinTerminals.IsTerminal(12), "expiry wins");
        var late = new AnnouncedCoin { adoptedCoinId = 12, adoptedRevision = 1 };
        announcedCoins[4] = late;
        Check(TryCompleteAdoptedCoin(4,late) && !announcedCoins.ContainsKey(4), "late adopt closed");
    }
    void Boundaries() {
        var pickup = new CurrencyPickup();
        Check(IsTeamCoin(pickup), "ordinary coin");
        pickup.IsMetaCurrency = true;
        Check(!IsTeamCoin(pickup), "meta excluded");
        ResetCoinPickupLatch(pickup);
        Check(!pickup.Latched, "reflection latch");
        worldCoins[19] = new WorldCoin { coinId = 19, pickup = pickup, isMeta = true };
        coinIdByObject[91] = 19;
        OnNativeMetaPickup(pickup, GameManager.Instance.PrimaryPlayer);
        Check(localCollectedMetaCoins.Contains(19) && !worldCoins.ContainsKey(19), "personal meta removed locally");
        Check(!coinTerminals.IsTerminal(19) && incomeLedger.TotalCommitted == 0, "meta not team income");
        Check(!personalCoinCreditDedup.TryClaimCredit(branch,branch,2,3,20,6), "nonowner refused");
        Check(personalCoinCreditDedup.TryClaimCredit(branch,branch,2,2,20,6), "owner credited");
        incomeLedger.TotalCommitted = 14;
        coinTerminals.MarkTerminal(21,CoinTerminalState.Collected,1);
        nextCoinAnnounceToken = 9;
        ClearWorldCoins();
        Check(nextCoinAnnounceToken == 1 && localCollectedMetaCoins.Count == 0, "floor clears local state");
        Check(incomeLedger.TotalCommitted == 14 && coinTerminals.IsTerminal(21), "floor retains ledger and terminals");
        Check(!personalCoinCreditDedup.TryClaimCredit(branch,branch,2,2,20,6), "floor retains owner dedup");
        ResetIncomeState();
        Check(incomeLedger.TotalCommitted == 0 && coinTerminals.Count == 0, "run resets ledger and terminals");
        Check(personalCoinCreditDedup.TryClaimCredit(branch,branch,2,2,20,6), "run resets owner dedup");
    }
    public static void Main() {
        new EtgMultiplayerPlugin().Tokens();
        new EtgMultiplayerPlugin().Recovery();
        new EtgMultiplayerPlugin().Terminals();
        new EtgMultiplayerPlugin().Boundaries();
        Console.WriteLine("C6 C#5 PASS: {0} assertions", checks);
    }
}
}
"@

$units = @('Income','RecoveryReadiness','PersonalCoinRules','CoinAnnounceRingRules') |
    ForEach-Object { [IO.File]::ReadAllText($byLeaf.get_Item("EtgMultiplayer$_.cs")) }
$units += $fixture
$pattern = '(?m)^using [^;\n]+;'
$usings = [regex]::Matches(($units -join [char]10),$pattern) | ForEach-Object Value | Sort-Object -Unique
$source = ($usings + ($units -replace $pattern,'')) -join [char]10
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0169,0414,0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::Main()
