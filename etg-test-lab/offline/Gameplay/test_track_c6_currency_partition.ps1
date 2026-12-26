#requires -Version 7.0
# Offline C6 refactor gate. No game, transport, build outputs or shared test runners.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax

$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $repo 'src'
. (Join-Path $repo 'tools/test_input_index.ps1')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in Get-EtgmSourceFile $src) { $byLeaf.Add($item.Name, $item.FullName) }
$opts = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Parse-Unit([string]$code, [string]$label) {
    $tree = [CSharpSyntaxTree]::ParseText($code, $opts, $label)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw "$label parse errors: $errors" }
    $tree.GetRoot()
}
function Member-Name($node) {
    if ($node -is [FieldDeclarationSyntax]) { return $node.Declaration.Variables[0].Identifier.ValueText }
    $node.Identifier.ValueText
}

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
# Keep each selected body under its real owner. Slice the ports to the interface
# surface exercised here; native views and disk/transport remain fixture seams.
$trees = @{}
function Get-C6Type([string]$file, [string]$owner) {
    if (!$trees.ContainsKey($file)) {
        $path = $byLeaf.get_Item("EtgMultiplayer$file.cs")
        $trees[$file] = Parse-Unit ([IO.File]::ReadAllText($path)) $path
    }
    $found = @($trees[$file].DescendantNodes() | Where-Object {
        $_ -is [TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner
    })
    if ($found.Count -ne 1) { throw "C6 missing/ambiguous owner $file.$owner" }
    $found[0]
}
function Get-C6Member([string]$file, [string]$owner, [string]$name) {
    $type = Get-C6Type $file $owner
    $found = @($type.Members | Where-Object { (Member-Name $_) -ceq $name })
    if ($found.Count -ne 1) { throw "C6 missing/ambiguous member $file.$owner.$name" }
    $found[0]
}
function Members([string]$file, [string]$owner, [string]$names) {
    foreach ($name in $names.Split(' ')) { (Get-C6Member $file $owner $name).ToString() }
}
$plugin = 'EtgMultiplayerPlugin'

# Assert the actual caller/owner/port edges, not the historical partition inventory.
function Assert-C6Text([string]$actual, [string]$expected, [string]$contract) {
    if (($actual -creplace '\s+', '') -cne ($expected -creplace '\s+', '')) {
        throw "C6 $contract mismatch: expected $expected; found $actual"
    }
}
function Assert-C6Call($node, [string]$name, [string]$arguments, [int]$count = 1) {
    $found = @($node.DescendantNodes() | Where-Object {
        $_ -is [InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq $name -and
        ($_.ArgumentList.ToString() -creplace '\bout\s+\w+','out _' -creplace '\s+','') -ceq ($arguments -creplace '\s+','')
    })
    if ($found.Count -ne $count) {
        throw "C6 $($node.Identifier): expected $count actual $name$arguments calls; found $($found.Count)"
    }
}

# A Harmony ABI contract: bind the native target to these static plugin callbacks.
$install = Get-C6Member WorldLoot $plugin InstallWorldLootHooks
$binding = @($install.DescendantNodes() | Where-Object { $_ -is [VariableDeclaratorSyntax] -and $_.Identifier.ValueText -ceq 'currencyPickup' })
if ($binding.Count -ne 1) { throw 'C6 CurrencyPickup target missing or ambiguous' }
Assert-C6Text $binding[0].Initializer.Value.ToString() 'AccessTools.Method(typeof(CurrencyPickup), "Pickup")' 'CurrencyPickup target'
Assert-C6Call $install InstallPatch '(harmony,"CurrencyPickup.Pickup(prefix+postfix)",currencyPickup,"CurrencyPickupPrefix","CurrencyPickupPostfix")'
$resolver = @((Get-C6Type WorldLoot $plugin).Members | Where-Object {
    $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'InstallPatch' -and
    $_.ParameterList.Parameters.Count -eq 5 -and $_.ParameterList.Parameters[2].Type.ToString() -ceq 'MethodInfo'
})
if ($resolver.Count -ne 1) { throw 'C6 Harmony resolver missing or ambiguous' }
Assert-C6Call $resolver[0] 'typeof(EtgMultiplayerPlugin).GetMethod' '(prefixName,any)'
Assert-C6Call $resolver[0] 'typeof(EtgMultiplayerPlugin).GetMethod' '(postfixName,any)'
Assert-C6Call $resolver[0] 'harmony.Patch' '(target,prefix:prefix,postfix:postfix)'
$prefix = Get-C6Member Currency $plugin CurrencyPickupPrefix
$postfix = Get-C6Member Currency $plugin CurrencyPickupPostfix
Assert-C6Text "$($prefix.Modifiers) $($prefix.ReturnType) $($prefix.ParameterList)" 'public static bool (CurrencyPickup __instance, PlayerController player, bool __runOriginal)' 'prefix ABI'
Assert-C6Text "$($postfix.Modifiers) $($postfix.ReturnType) $($postfix.ParameterList)" 'public static void (CurrencyPickup __instance, PlayerController player, bool __runOriginal)' 'postfix ABI'
Assert-C6Call $prefix 'plugin.BeginLocalCoinClaim' '(coin,player)'
Assert-C6Call $prefix 'plugin.GrantTeamIncome' '(coin,0,0u,default(PeerHandle))'
Assert-C6Call $prefix 'plugin.GrantPersonalCoinReturn' '(coin,0,0u,default(PeerHandle))'
Assert-C6Call $postfix 'plugin.OnNativeMetaPickup' '(__instance,player)'

$claimOwner = 'CurrencyClaimCoordinator'
$claimPort = 'CurrencyClaimPort'
$claimCalls = [ordered]@{
    BeginLocalCoinClaim = 'coin,player'; HandleCoinClaim = 'packet,connection'; HandleCoinResult = 'packet'
    GrantTeamIncome = 'coin,collectorSlot,claimId,claimant,out _'; GrantPersonalCoinReturn = 'coin,collectorSlot,claimId,claimant,out _'
    HandleCoinPersonalCredit = 'packet,connection'; ApplyIncomeCommit = 'commit,hostSide'; HoldCoinGrant = ''
    HandleCoinGrant = 'packet'; WalletAckState = ''; HandleCoinGrantAck = 'packet,connection'; SendIncomeAck = 'commitSeq,state'
}
Assert-C6Text (Get-C6Member CoinAttract $plugin CurrencyClaims).AccessorList.ToString() '{get{return coinAttractLocalState.Claims;}}' 'claim owner instance'
Assert-C6Text (Get-C6Member CoinAttract CoinAttractLocalState Claims).Declaration.ToString() 'global::EtgMultiplayer.CurrencyClaimCoordinator Claims = new global::EtgMultiplayer.CurrencyClaimCoordinator()' 'claim owner storage'
Assert-C6Text (Get-C6Member CoinAttract $claimPort State).AccessorList.ToString() '{get{return owner.currencyState;}}' 'claim port state identity'
Assert-C6Call (Get-C6Member CoinAttract $claimPort StartCoinFlight) 'owner.StartCoinFlight' '(coinId,slot)'
foreach ($name in $claimCalls.Keys) {
    $member = Get-C6Member CurrencyClaims $claimOwner $name
    if ($member -isnot [MethodDeclarationSyntax] -or $member.ParameterList.Parameters[0].Type.ToString() -cne 'Port') {
        throw "C6 claim owner $claimOwner.$name missing its claim port"
    }
    $argsAfterPort = if ($claimCalls[$name]) { ',' + $claimCalls[$name] } else { '' }
    Assert-C6Call (Get-C6Member CoinAttract $plugin $name) "CurrencyClaims.$name" "(new CurrencyClaimPort(this)$argsAfterPort)"
}
Assert-C6Call (Get-C6Member CurrencyClaims $claimOwner GrantTeamIncome) 'FinishCoin' '(port,coin,collectorSlot,commit.CommitSeq)'
Assert-C6Call (Get-C6Member CurrencyClaims $claimOwner GrantPersonalCoinReturn) 'FinishCoin' '(port,coin,collectorSlot,0UL)'
Assert-C6Call (Get-C6Member CurrencyClaims $claimOwner FinishCoin) 'port.State.coinTerminals.MarkTerminal' '(coin.coinId,CoinTerminalState.Collected,commitSeq)'
Assert-C6Call (Get-C6Member CurrencyClaims $claimOwner ApplyIncomeCommit) 'port.State.coinTerminals.CanInstallTerminal' '(commit.CoinId,CoinTerminalState.Collected,commit.TerminalRevision)'
Assert-C6Call (Get-C6Member PickupState $plugin StartCoinFlight) 'WorldCoinPresentation.StartCoinFlight' '(new WorldCoinViewPort(this),coinId,collectorSlot)'
Write-Host "C6 Roslyn: pickup target/prefix/postfix ABI; $($claimCalls.Count) live claim/dispatch edges, same host state and world-view port"


$hostMembers = @(
    Members Currency $plugin 'currencyState CoinPhaseGrounded CoinPhaseCollected CoinPhaseExpired HostRecentTeamMintCapacity CoinPickupLatch WorldCoin CoinFlight PendingIncomeCommit AnnouncedCoin RejectedCoinRef AnnounceReceipt AnnounceWindow MetaClaimResend CoinRemoveResend PendingPersonalCoinCredit HostRecentTeamMint IsTeamCoin OnNativeMetaPickup ResetCoinPickupLatch ResetIncomeState WorldCoinReset ClearWorldCoins CurrencyPickupPostfix AckDurable'
    Members RecoveryCompletion $plugin 'LocalWallet WalletFor IncomeBranch IncomeApplicationReady'
    Members ShopStealable $plugin 'IncomeDomainProvider IncomeDomainReady OnIncomeRecoveryCancelled InstallBaselineCoinState'
    Members NpcPersonalRewards $plugin 'TryCompleteAdoptedCoin TryCompleteAllAdoptedCoins RecomputeMinUnadoptedCoinToken'
    Members PickupState $plugin 'RetireCoinView TryExpireWorldCoin'
    Members CoinAttract $plugin 'CoinAttractSnapshotFrameCore coinAttractSnapshot coinAttractLocalState CurrencyClaims ApplyIncomeCommit'
    'private sealed class CoinAttractLocalState {'
    Members CoinAttract CoinAttractLocalState 'Claims'
    '}'
    Members PersonalLootDedup $plugin 'coinNamespaceInstall'
    Members NpcCoopFixes $plugin 'coinBaselineSnapshots'
) -join [char]10
$ann = 'TryCompleteAdoptedCoin TryCompleteAllAdoptedCoins RecomputeMinUnadoptedCoinToken'
$base = 'InstallBaselineCoinState IncomeDomainReady OnIncomeRecoveryCancelled'
$basePort = 'Ledger Namespace InvalidatePair ClearClaimsAndFlights ApplyRows PublishPair Log CompleteAdoptions CancelIncomplete Matches Hosting IncomeInstalled InstalledNamespace Wallet LiveInstalled ClearInstalledNamespace'
$shop = 'CurrencyBaselinePort'
$portMembers = @(
    'internal struct CurrencyAnnouncePort {'
    Members NpcPersonalRewards CurrencyAnnouncePort 'owner CurrencyAnnouncePort currencyState myFloor ResetCoinPickupLatch'
    '} internal struct CurrencyClaimPort {'
    Members CoinAttract CurrencyClaimPort 'owner CurrencyClaimPort State CoinPhaseCollected StartCoinFlight Recovery LogBoth IsClient IncomeBranch LocalWallet IncomeApplicationReady RequestIncomeBaseline RequestIncomePersist AckDurable'
    '} internal struct WorldCoinViewPort {'
    Members PickupState WorldCoinViewPort 'owner WorldCoinViewPort State CoinPhaseExpired Destroy Log ClearBaselineDeliveries HostFloor AnnounceRemoval'
    '} private struct CurrencyBaselinePort : CurrencyBaselineFlow.IPort {'
    Members ShopStealable $shop "p CurrencyBaselinePort $basePort"
    '}'
) -join [char]10
function Flow($file,$owner,$prefix,$methods,$suffix) {
    (@($prefix) + @(Members $file $owner $methods) + @($suffix)) -join [char]10
}
$flows = @(
    'namespace EtgMultiplayer { using AnnouncedCoin = EtgMultiplayer.EtgMultiplayerPlugin.AnnouncedCoin; using WorldCoin = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoin;'
    'using Port = EtgMultiplayer.EtgMultiplayerPlugin.CurrencyAnnouncePort;'
    Flow CurrencyAnnounceRuntime CurrencyAnnounceCoordinator 'internal static class CurrencyAnnounceCoordinator {' $ann '}'
    '}'
    'namespace EtgMultiplayer { using Port = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoinViewPort; using WorldCoin = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoin;'
    'internal static class WorldCoinPresentation {'
    (Get-C6Type CurrencyWorldView WorldCoinPresentation).Members |
        Where-Object { $_.Identifier.ValueText -cin 'TryExpireWorldCoin','RetireCoinView' } |
        ForEach-Object { $_.ToString() }
    '} }'
    'namespace EtgMultiplayer { using Port = EtgMultiplayer.EtgMultiplayerPlugin.CurrencyClaimPort; using WorldCoin = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoin;'
    Flow CurrencyClaims CurrencyClaimCoordinator 'internal sealed class CurrencyClaimCoordinator {' 'FinishCoin ApplyIncomeCommit HoldCoinGrant' 'internal void CollectForTest(Port p, WorldCoin c, byte slot, ulong seq) { FinishCoin(p,c,slot,seq); } private void SendIncomeAck(Port p, ulong seq, byte state) { throw new Exception("unexpected immediate ack for undurable grant"); } }'
    '} namespace EtgMultiplayer { internal static class CurrencyBaselineFlow { internal interface IPort {'
    Members CurrencyBaseline IPort $basePort
    '}'
    Members CurrencyBaseline CurrencyBaselineFlow $base
    '}'
    Flow CoinNamespace CoinNamespaceInstallCore 'internal sealed class CoinNamespaceInstallCore {' 'coinNamespace installingCoinNamespace replacingCoinNamespace NeedsReplacement ApplyPreparedClientNamespace EndCoinStateInstall ResetIncome' '}'
    Flow CoinBaselineSnapshotStateCore CoinBaselineSnapshotStateCore 'internal sealed class CoinBaselineSnapshotStateCore {' 'pendingCoinSnapshot PendingCoinSnapshot ReleasePending' '}'
    'internal static class CoinBaselineWire { internal class Receiver {} } }'
) -join [char]10
$fixture = @"
using System;
using System.Collections.Generic;
using Ring = EtgMultiplayer.CoinAnnounceRingRules;
namespace UnityEngine { class Object { public static void Destroy(object obj) {} } }
namespace EtgMultiplayer {
$key
class RecoveryFileWriter { public class Write {} }
class PickupMover {} class Renderer {} class tk2dBaseSprite {}
public struct Vector2 { public float x, y; }
public class DebrisObject { public bool Static; }
public class PickupObject {}
public class GameObject {}
public class CurrencyPickup : PickupObject {
    public bool IsMetaCurrency, PreventPickup;
    public int GetInstanceID() { return 91; }
    public GameObject gameObject;
    public DebrisObject debris;
    public CurrencyPickup transform { get { return this; } }
    public Vector2 position;
    private bool m_hasBeenPickedUp = true;
    public bool Latched { get { return m_hasBeenPickedUp; } }
}
class CarriedConsumables { public int Currency; }
public class PlayerController { internal readonly CarriedConsumables carriedConsumables = new CarriedConsumables(); }
class GameManager {
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsFoyer, IsLoadingLevel;
}
public partial class EtgMultiplayerPlugin {
$hostMembers
$portMembers
$matchesNamespace
    Guid participantId = Guid.NewGuid(), runId = Guid.NewGuid(), wireSessionId = Guid.NewGuid(), branch = Guid.NewGuid();
    uint sessionEpoch = 7, localOriginBinding = 2;
    int myFloor = 3, hostFloorCounter = 3, flights, removals;
    void FinishCoin(WorldCoin c, byte slot, ulong seq) { CurrencyClaims.CollectForTest(new CurrencyClaimPort(this), c, slot, seq); }

    static EtgMultiplayerPlugin Instance;
    bool hosting, viewReady, sessionStarted, pendingStartSeen;
    int mySlot = 2, grantPersistRequests, grantBaselineRequests;
    float followLoadTimer = -1f;
    object clientLoadingFloor;
    string grantBaselineReason;
    void RequestIncomePersist() { grantPersistRequests++; }
    void RequestIncomeBaseline(string reason) { grantBaselineRequests++; grantBaselineReason = reason; }
    bool IsClient { get { return !hosting; } }
    Guid CurrentBranchId() { return branch; }
    RecoveryReadiness recoveryReadiness = new RecoveryReadiness();
    List<object> coinBaselineDeliveries = new List<object>();
    void LogBoth(string s) {}
    void WaitForIncomeRecoveryWrite() {}
    void ResetCoinBaselineTransfers() {}
    bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    void StartCoinFlight(uint id, byte slot) {
        if (!currencyState.worldCoins.ContainsKey(id)) throw new Exception("retired before flight");
        flights++;
    }
    void HostAnnounceCoinRemoval(uint id) { removals++; }
    bool ApplyLiveCoinBaseline(byte[] data, int offset, int count, CurrencyPickup[] views) { return viewReady; }

    static int checks, negatives;
    static void Check(bool ok, string name) {
        if (!ok) throw new Exception(name);
        ++checks;
    }
    static void Reject(bool accepted, string name) {
        Check(!accepted, name);
        ++negatives;
        Console.WriteLine("C6 negative PASS: {0}", name);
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
        currencyState.announcedCoins.Add(1, new AnnouncedCoin());
        currencyState.announcedCoins.Add(n, new AnnouncedCoin());
        RecomputeMinUnadoptedCoinToken();
        Check(currencyState.coinIncomeProgress.MinUnadoptedCoinToken == n, "oldest across wrap");
        currencyState.announcedCoins[n].adoptedCoinId = 1;
        RecomputeMinUnadoptedCoinToken();
        Check(currencyState.coinIncomeProgress.MinUnadoptedCoinToken == 1, "adopted skipped");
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
        Check(currencyState.liveCoinsInstalled && !currencyState.incomeBaselineInstalled, "initial flags");
        Check(!r.Evaluate() && r.MissingDomains().Count == 2, "live alone insufficient");
        currencyState.InvalidatePair();
        currencyState.InstallIncome();
        currencyState.incomeInstalledNamespace = b;
        Check(!r.Evaluate() && income.IsReady(b) && !live.IsReady(b), "income alone insufficient");
        LocalWallet().BranchId = Guid.NewGuid();
        Reject(income.IsReady(b), "wrong wallet branch");
        LocalWallet().BranchId = branch;
        currencyState.incomeInstalledNamespace.Floor++;
        Reject(income.IsReady(b), "wrong installed floor");
        var a = new AnnouncedCoin { adoptedCoinId = 99, adoptedRevision = 1 };
        currencyState.announcedCoins[8] = a;
        currencyState.coinTerminals.CutRevision = 1;
        Check(!TryCompleteAdoptedCoin(8,a), "cut waits for both installs");
        viewReady = true;
        InstallBaselineCoinState(null,0,0,0,0,1,new CoinTerminalLedger(),null);
        Check(r.Evaluate() && r.GameplayAllowed && income.IsReady(b) && live.IsReady(b), "paired install");
        Check(!currencyState.announcedCoins.ContainsKey(8), "covered adoption retired");
        Check(!IncomeDomainReady("unknown",b), "unknown domain");
        RecoveryBaseline other = b; other.SessionEpoch++;
        Reject(live.IsReady(other) || income.IsReady(other), "stale session");
        viewReady = false;
        InstallBaselineCoinState(null,0,0,0,0,1,new CoinTerminalLedger(),null);
        Check(!r.GameplayAllowed && r.Stage == RecoveryStage.Suspended, "incomplete replacement revokes readiness");
        Check(!currencyState.liveCoinsInstalled && !currencyState.incomeBaselineInstalled && !currencyState.incomeInstalledNamespace.IsValid, "both installs cancelled");
        hosting = true;
        Check(income.IsReady(b) && live.IsReady(b) && !live.IsReady(other), "host authority still scoped");
    }
    void Terminals() {
        var c = new WorldCoin { coinId = 11, floor = myFloor, phase = CoinPhaseGrounded };
        currencyState.worldCoins[c.coinId] = c;
        Check(currencyState.coinTerminals.MarkGrounded(11,1), "grounded");
        FinishCoin(c,2,4);
        FinishCoin(c,3,5);
        Check(flights == 1 && c.collectorSlot == 2 && !currencyState.worldCoins.ContainsKey(11), "collect once");
        Check(!currencyState.coinTerminals.InstallGroundedPose(11,9), "no late pose revival");
        Check(!currencyState.coinTerminals.InstallTerminal(11,CoinTerminalState.Expired,10), "collection wins");
        var expired = new WorldCoin { coinId = 12, floor = myFloor, phase = CoinPhaseGrounded };
        currencyState.worldCoins[12] = expired;
        Check(TryExpireWorldCoin(expired,true) && removals == 1 && !currencyState.worldCoins.ContainsKey(12), "expire");
        FinishCoin(expired,2,7);
        sessionStarted = true;
        currencyState.PublishPair();
        var granted = new IncomeCommit { BranchId = IncomeBranch(), CommitSeq = 1, CumulativeEarned = 3, ContentHash = 1 };
        ApplyIncomeCommit(granted, false);
        var lateGrant = new IncomeCommit { BranchId = IncomeBranch(), CommitSeq = 2, CumulativeEarned = 9,
            ContentHash = 2, CoinId = 12, TerminalRevision = 7, CollectorSlot = 2 };
        ApplyIncomeCommit(lateGrant, false);
        Check(flights == 1 && expired.phase == CoinPhaseExpired && currencyState.coinTerminals.IsTerminal(12)
            && LocalWallet().InMemoryAppliedCommit == 1 && LocalWallet().InMemoryAppliedEarned == 3
            && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 3 && grantPersistRequests == 1
            && grantBaselineRequests == 1 && grantBaselineReason == "coin-grant-ledger"
            && !currencyState.liveCoinsInstalled && !currencyState.incomeBaselineInstalled, "expiry wins; late grant held before wallet credit");
        Console.WriteLine("C6 terminal PASS: applied watermark {0}; late grant held without extra credit or flight",
            LocalWallet().InMemoryAppliedCommit);
        var late = new AnnouncedCoin { adoptedCoinId = 12, adoptedRevision = 1 };
        currencyState.announcedCoins[4] = late;
        Check(TryCompleteAdoptedCoin(4,late) && !currencyState.announcedCoins.ContainsKey(4), "late adopt closed");
    }
    void Boundaries() {
        var pickup = new CurrencyPickup();
        Check(IsTeamCoin(pickup), "ordinary coin");
        pickup.IsMetaCurrency = true;
        Check(!IsTeamCoin(pickup), "meta excluded");
        ResetCoinPickupLatch(pickup);
        Check(!pickup.Latched, "reflection latch");
        currencyState.worldCoins[19] = new WorldCoin { coinId = 19, pickup = pickup, isMeta = true };
        currencyState.coinIdByObject[91] = 19;
        Instance = this;
        sessionStarted = true;
        CurrencyPickupPostfix(pickup, GameManager.Instance.PrimaryPlayer, false);
        Reject(currencyState.metaCoinsCollectedNative != 0 || currencyState.localCollectedMetaCoins.Count != 0
            || !currencyState.coinIdByObject.ContainsKey(91) || currencyState.coinIdByObject[91] != 19
            || !currencyState.worldCoins.ContainsKey(19) || currencyState.worldCoins[19].pickup != pickup
            || currencyState.worldCoins[19].localCollectedMeta, "skipped native pickup preserves mapped meta coin");
        CurrencyPickupPostfix(pickup, GameManager.Instance.PrimaryPlayer, true);
        Instance = null;
        Check(currencyState.metaCoinsCollectedNative == 1 && currencyState.localCollectedMetaCoins.Contains(19)
            && !currencyState.coinIdByObject.ContainsKey(91) && !currencyState.worldCoins.ContainsKey(19), "personal meta removed locally");
        Check(!currencyState.coinTerminals.IsTerminal(19) && currencyState.incomeLedger.TotalCommitted == 0, "meta not team income");
        Check(!currencyState.personalCoinCreditDedup.TryClaimCredit(branch,branch,2,3,20,6), "nonowner refused");
        Check(currencyState.personalCoinCreditDedup.TryClaimCredit(branch,branch,2,2,20,6), "owner credited");
        currencyState.incomeLedger.TotalCommitted = 14;
        currencyState.coinTerminals.MarkTerminal(21,CoinTerminalState.Collected,1);
        for (int i = 1; i < 9; i++) currencyState.coinIncomeProgress.TakeAnnounceToken();
        ClearWorldCoins();
        Check(currencyState.coinIncomeProgress.NextCoinAnnounceToken == 1 && currencyState.localCollectedMetaCoins.Count == 0, "floor clears local state");
        Check(currencyState.incomeLedger.TotalCommitted == 14 && currencyState.coinTerminals.IsTerminal(21), "floor retains ledger and terminals");
        Check(!currencyState.personalCoinCreditDedup.TryClaimCredit(branch,branch,2,2,20,6), "floor retains owner dedup");
        ResetIncomeState();
        Check(currencyState.incomeLedger.TotalCommitted == 0 && currencyState.coinTerminals.Count == 0, "run resets ledger and terminals");
        Check(currencyState.personalCoinCreditDedup.TryClaimCredit(branch,branch,2,2,20,6), "run resets owner dedup");
    }
    public static void Main() {
        new EtgMultiplayerPlugin().Tokens();
        new EtgMultiplayerPlugin().Recovery();
        new EtgMultiplayerPlugin().Terminals();
        new EtgMultiplayerPlugin().Boundaries();
        if (checks != 45 || negatives != 4) throw new Exception("C6 assertion/negative count incomplete");
        Console.WriteLine("C6 C#5 PASS: {0}/45 assertions, {1}/4 negatives", checks, negatives);
    }
}
}
"@

$units = @('Income','CurrencyState','IncomeBaselineGateCore','CoinAnnounceCursorCore','CoinIncomeProgressCore','CoinRegistrationCore','IncomeBaselinePersistenceCore','RecoveryReadiness','PersonalCoinRules','CoinAnnounceRingRules') |
    ForEach-Object { [IO.File]::ReadAllText($byLeaf.get_Item("EtgMultiplayer$_.cs")) }
$units += $flows
$units += $fixture
$pattern = '(?m)^using [^;\n]+;'
$usings = [regex]::Matches(($units -join [char]10),$pattern) | ForEach-Object Value | Sort-Object -Unique
$source = ($usings + ($units -replace $pattern,'')) -join [char]10
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0169,0414,0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::Main()
