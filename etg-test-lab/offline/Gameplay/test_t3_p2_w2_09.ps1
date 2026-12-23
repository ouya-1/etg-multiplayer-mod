#requires -Version 7
# #2650: Roslyn ownership audit and in-memory C# 5 registration/ledger regression.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$trees = @{}
foreach ($tree in $index.Compilation.SyntaxTrees) {
    $trees.Add([IO.Path]::GetFileNameWithoutExtension($tree.FilePath), $tree)
}
function Types($unit) { $trees["EtgMultiplayer$unit"].GetRoot().Members[0].Members }
function TypeMember($type, $name) {
    $found = @($type.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($found.Count -ne 1) { throw "Expected one $($type.Identifier).$name, found $($found.Count)" }
    $found[0]
}
function PluginMember($unit, $name) {
    $type = @((Types $unit) | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if ($type.Count -ne 1) { throw "Missing/ambiguous plugin partial in $unit" }
    TypeMember $type[0] $name
}
function Tokens($node) { $node.DescendantTokens().Text -join '' }
$state = 'EtgMultiplayer.EtgMultiplayerCurrencyState'
$coreDecl = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CoinRegistrationCore'
$ownerDecl = Get-TestMember -Index $index -Id "F:$state.coinRegistration"
$idDecl = Get-TestMember -Index $index -Id "P:$state.nextCoinId"
$core, $owner, $idView = $coreDecl.Node, $ownerDecl.Node, $idDecl.Node
$storage = 'nextCoinId','coinSourceMisses','metaCoinsRegistered','personalCoinsRegistered'
if ($core.Modifiers.ToString() -cne 'internal sealed' -or
    (Tokens $owner) -cne 'internalreadonlyCoinRegistrationCorecoinRegistration=newCoinRegistrationCore();' -or
    (Tokens $idView) -cne 'internaluintnextCoinId{get{returncoinRegistration.NextCoinId;}}') { throw 'Owner or read-only id view' }

# Only private scalar storage, scalar getters and domain commands; no collection or by-ref surface.
$fields = foreach ($m in $core.Members) {
    switch ($m.Kind().ToString()) {
        FieldDeclaration {
            if ($m.Modifiers.ToString() -cne 'private' -or $m.Declaration.Type.ToString() -cnotin 'uint','long') { throw "Storage: $m" }
            $m.Declaration.Variables.Identifier.ValueText
        }
        PropertyDeclaration {
            if ($m.Type.ToString() -cnotin 'uint','long' -or ($m.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get') { throw "Query: $m" }
        }
        MethodDeclaration {
            if ($m.ReturnType.ToString() -cnotin 'bool','void' -or $m.Identifier.ValueText -cnotin
                'RecordMetaRegistration','RecordPersonalRegistration','RecordSourceMiss','TryRegisterGrounded') { throw "Command: $m" }
        }
        default { throw "Unexpected registration member: $m" }
    }
}
if ($fields.Count -ne 4 -or (Compare-Object $storage $fields -CaseSensitive) -or
    $core.DescendantTokens().Text -cmatch '^(ref|out)$') { throw 'Expected four private fields and no ref/out' }

# Permit only the three actual read expressions and direct domain calls. ValueText also
# catches escaped identifiers. No alias, assignment, increment, ref/out or extra owner.
function Find-Escapes($idx) {
    foreach ($tree in $idx.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'coinSourceMisses|metaCoinsRegistered|personalCoinsRegistered|nextCoinId|[Cc]oinRegistration|\\[uU]|\p{Cf}') { continue }
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            $name = $token.ValueText
            if ($name -cnotin $storage -and $name -cnotin 'CoinRegistrationCore','coinRegistration') { continue }
            if ($tree.FilePath -ceq $coreDecl.Path -and $core.Span.Contains($token.Span)) { continue }
            if ($tree.FilePath -ceq $ownerDecl.Path -and $owner.Span.Contains($token.Span)) { continue }
            if ($tree.FilePath -ceq $idDecl.Path -and $idView.Span.Contains($token.Span)) { continue }
            $use = $token.Parent.Parent.Parent
            # Only the actual lifted announce method may use the new port spelling.
            $ctx = $token.Parent.Ancestors() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] } | Select-Object -First 1
            $isAnnounce = $tree.FilePath -ceq $trees['EtgMultiplayerCurrencyAnnounceRuntime'].FilePath -and
                $ctx.Parent.Identifier.ValueText -ceq 'CurrencyAnnounceCoordinator' -and
                $ctx.Identifier.ValueText -ceq 'HandleCoinAnnounce' -and (Tokens $ctx.ParameterList.Parameters[0]) -ceq 'Portport'
            $isWorld = $tree.FilePath -ceq $trees['EtgMultiplayerCurrencyWorldView'].FilePath -and
                $ctx.Parent.Identifier.ValueText -ceq 'WorldCoinPresentation' -and
                $ctx.Identifier.ValueText -cin 'RegisterHostWorldCoin','CreateCoinReplica' -and (Tokens $ctx.ParameterList.Parameters[0]) -ceq 'Portport'
            $expr = Tokens $use
            if ($name -ceq 'nextCoinId' -and $tree.FilePath -ceq $trees['EtgMultiplayerCurrencyClaims'].FilePath -and $ctx.Parent.Identifier.ValueText -ceq 'CurrencyClaimCoordinator' -and $ctx.Identifier.ValueText -ceq 'HandleCoinClaim' -and $expr -ceq 'coinId<port.State.nextCoinId') { continue }
            $ownerExpr = if ($use.Expression) { Tokens $use.Expression } else { '' }
            if ($isAnnounce) { $expr=$expr.Replace('port.currencyState.','currencyState.'); if ($ownerExpr -ceq 'port.currencyState.coinRegistration') { $ownerExpr='currencyState.coinRegistration' } }
            if ($name -ceq 'nextCoinId' -and $expr -cin 'currencyState.nextCoinId==0u',
                'world.coinId=currencyState.nextCoinId','coinId<currencyState.nextCoinId') { continue }
            if ($name -ceq 'coinRegistration' -and $use.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
                $ownerExpr -ceq 'currencyState.coinRegistration' -and
                $use.Name.Identifier.ValueText -cin 'RecordMetaRegistration','RecordPersonalRegistration','RecordSourceMiss','TryRegisterGrounded') {
                if ($isWorld -or $isAnnounce) { continue }
            }
            $name
        }
    }
}
$bad = New-TestInputIndex -VirtualSource @(@{Path='Negative.cs';Text=@'
class Negative {
    void Change() {
        s.coinSourceMisses = 1;
        s.personalCoinsRegistered++;
        ++s.metaCoinsRegistered;
        s.nextCoinId += 1;
        Touch(ref s.nextCoinId, out s.coinSourceMiss\u0065s);
        var alias = currencyState.coinRegistration;
    }
}
'@})
$controls = @(Find-Escapes $bad)
if (($controls -join ',') -cne 'coinSourceMisses,personalCoinsRegistered,metaCoinsRegistered,nextCoinId,nextCoinId,coinSourceMisses,coinRegistration') {
    throw "Missed negative control: $controls"
}
$escapes = @(Find-Escapes $index)
if ($escapes.Count) { throw "Unexpected external registration access: $escapes" }

$view = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.WorldCoinPresentation').Node
if ($view.Modifiers.ToString() -cne 'internal static') { throw 'Expected the standalone world coin presentation class' }
$native = TypeMember $view RegisterHostWorldCoin
$replica = TypeMember $view CreateCoinReplica
$announced = TypeMember (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CurrencyAnnounceCoordinator').Node HandleCoinAnnounce
$claims = TypeMember (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CurrencyClaimCoordinator').Node HandleCoinClaim
if (!(Tokens $claims).Contains('coinId<port.State.nextCoinId')) { throw 'CurrencyClaims lost the id query' }
foreach ($method in $native,$announced) {
    $text = Tokens $method
    if ($method -eq $announced) { $text=$text.Replace('port.currencyState.','currencyState.') }
    if ($text -cnotmatch 'RecordMetaRegistration\(\);.*RecordPersonalRegistration\(\);.*if\(!currencyState\.coinRegistration\.TryRegisterGrounded\(currencyState\.coinTerminals,world\.coinId\)\)' -or
        !$text.Contains('return;}world.sourceEventId=currencyState.incomeLedger.NextSourceEvent();world.revision=currencyState.coinTerminals.RevisionOf(world.coinId);world.phase=Port.CoinPhaseGrounded;currencyState.worldCoins[world.coinId]=world;')) {
        throw "Registration order: $($method.Identifier)"
    }
}

# Use the decoded, deduplicating admission tail, starting at the receipt lookup.
# No packets or network. The same real ledger and world state serve both paths.
$body = $announced.Body.Statements
$start = @($body | Where-Object { (Tokens $_) -ceq 'AnnounceReceiptexisting;' })
if ($start.Count -ne 1) { throw 'Missing admission boundary' }
$tail = $body | Where-Object { $_.SpanStart -ge $start[0].SpanStart }
$types = foreach ($unit in 'CoinRegistrationCore','CurrencyState','IncomeBaselineGateCore','CoinAnnounceCursorCore',
    'CoinIncomeProgressCore','IncomeBaselinePersistenceCore','CoinAnnounceRingRules','PersonalCoinRules','Income') {
    Types $unit
}
$types += (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.WireSessionKey').Node
$members = foreach ($name in ('currencyState WorldCoin CoinFlight PendingIncomeCommit PendingPersonalCoinCredit AnnouncedCoin RejectedCoinRef ' +
    'AnnounceReceipt AnnounceWindow MetaClaimResend CoinRemoveResend HostRecentTeamMint HostRecentTeamMintCapacity CoinPhaseGrounded ' +
    'MaxActiveAnnounceWindow ResetIncomeState WorldCoinReset ClearWorldCoins').Split(' ')) { PluginMember Currency $name }
# Run both real forwarding stubs, the standalone methods, and their actual value-port operations.
$members += PluginMember PickupState RegisterHostWorldCoin
$members += PluginMember PickupState CreateCoinReplica
$viewPort = PluginMember PickupState WorldCoinViewPort
$portNames = 'owner WorldCoinViewPort State HostFloor Now PersonalLifespan Tracing Trace WireId AdvanceCut RecordTeamMint PublishSpawn CoinPhaseGrounded CacheNativeView DisablePersonalMover Spawn ShowReplica DropReplica Destroy'
$portMembers = foreach ($key in $portNames.Split(' ')) { TypeMember $viewPort $key }
$members += "internal struct WorldCoinViewPort { $($portMembers -join [Environment]::NewLine) }"
$viewAliases = @($trees['EtgMultiplayerCurrencyWorldView'].GetRoot().Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -cin 'Port','WorldCoin' })
if ($viewAliases.Count -ne 2) { throw 'Missing native view aliases' }
$types += (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.SharedPickupSpawnScopeCore').Node
$members += PluginMember Pickups spawningSharedPickup
$install = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CoinNamespaceInstallCore').Node
$resetMembers = $install.Members.Where({$_.Identifier.ValueText -ceq 'ResetIncome' -or $_.Declaration.Variables.Identifier.ValueText -cin 'coinNamespace','installingCoinNamespace','replacingCoinNamespace'})
if($resetMembers.Count -ne 4){throw 'Missing namespace reset closure'}
$types += 'internal sealed class CoinNamespaceInstallCore { ' + ($resetMembers -join [Environment]::NewLine) + ' }'
$members += PluginMember PersonalLootDedup coinNamespaceInstall
$members += PluginMember CoinAttract CoinAttractSnapshotFrameCore
$members += PluginMember CoinAttract coinAttractSnapshot
$members += (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.coinBaselineSnapshots').Node
# This floor-reset fixture never decodes a snapshot. Keep its payload opaque, but
# use the production storage declaration and the production release operation.
$snapshot = 'EtgMultiplayer.CoinBaselineSnapshotStateCore'
$pending = (Get-TestMember -Index $index -Id "F:$snapshot.pendingCoinSnapshot").Node
$release = (Get-TestMember -Index $index -Id "M:$snapshot.ReleasePending").Node
$types += "internal sealed class CoinBaselineSnapshotStateCore { private sealed class PendingCoinSnapshot {} $pending $release }"

$probe = @"
using System;
using System.Collections.Generic;
#pragma warning disable 0649, 0414, 0169
namespace UnityEngine { class Object { public static void Destroy(object obj) {} } }
namespace EtgMultiplayer {
$($viewAliases -join [char]10)
internal static class WorldCoinPresentation { $native $replica }
}
namespace EtgMultiplayer {
using Port = EtgMultiplayer.EtgMultiplayerPlugin;
$($types -join [char]10)
class RecoveryFileWriter { public class Write {} }
class RecoveryBaseline {}
struct Vector2 { public float x, y; }
struct Vector3 { public static Vector3 zero; public Vector3(float x, float y, float z) {} }
static class Quaternion { public static object identity; }
static class Color { public static object white; }
class PickupMover { public bool enabled; }
class Renderer { public bool enabled; }
class tk2dBaseSprite { public object color; }
class EphemeralObject { public enum EphemeralPriority { Critical } }
class DebrisObject {
    public bool shouldUseSRBMotion, canRotate;
    public float angularVelocity;
    public EphemeralObject.EphemeralPriority Priority;
    public void Trigger(Vector3 v, float t) {}
}
class GameObject {
    public T GetComponent<T>() where T : class { return this as T; }
    public T GetOrAddComponent<T>() where T : new() { return new T(); }
}
class CurrencyPickup : GameObject {
    public bool IsMetaCurrency, PreventPickup, MissingReplica;
    public DebrisObject debris;
    public Renderer renderer;
    public tk2dBaseSprite sprite;
    public int currencyValue = 1, wire = 68;
    public int GetInstanceID() { return GetHashCode(); }
    public GameObject gameObject { get { return MissingReplica ? null : this; } }
}
static class SpawnManager { public static GameObject SpawnDebris(GameObject go, Vector3 v, object q) { return go; } }
static class Time { public static float unscaledTime; }
static class BankBagItem { public static float cachedCoinLifespan; }
static class Mathf { public static int Clamp(int x, int lo, int hi) { return Math.Max(lo, Math.Min(hi, x)); } }
public partial class EtgMultiplayerPlugin {
    $($members -join [char]10)
    class PickupsLocalState { internal readonly SharedPickupSpawnScopeCore spawn = new SharedPickupSpawnScopeCore(); }
    readonly PickupsLocalState pickupsLocalState = new PickupsLocalState();
    class Peer { public int assignedSlot = 1; public Guid participantId; public int handle; }
    readonly Peer connection = new Peer();
    readonly AnnounceWindow window = new AnnounceWindow();
    AnnounceReceipt reply;
    CurrencyPickup templateAsset;
    bool hosting = true, fold;
    int hostFloorCounter;
    static int groundLootTraceLines;
    static string groundLootTracePath;
    string resetTrace;
    List<int> coinBaselineDeliveries = new List<int>();
    void WaitForIncomeRecoveryWrite() { resetTrace += "wait/"; }
    Guid CurrentBranchId() { return Guid.Empty; }
    void ResetCoinBaselineTransfers() {
        Check(currencyState.coinTerminals.Count == 0 && currencyState.incomeLedger.NextSourceEventId == 1, "ledgers reset before transfers");
        resetTrace += "transfers/";
    }
    void RetireCoinView(WorldCoin coin) { resetTrace += "retire/"; }
    void TryExpireWorldCoin(WorldCoin coin, bool notify) { currencyState.worldCoins.Remove(coin.coinId); }
    static void SweepTrace(string line) {}
    void LogBoth(string line) {}
    void TryAdvanceHostCoinCut() {}
    void RecordHostRecentTeamMint(WorldCoin coin) {}
    int CoinWirePickupId(CurrencyPickup coin) { return coin.wire; }
    CurrencyPickup CoinPickupFromWire(ushort id) { return templateAsset; }
    float Now { get { return Time.unscaledTime; } }
    float PersonalLifespan { get { return BankBagItem.cachedCoinLifespan; } }
    void CheckAnnounceWindowPressure(Port port, AnnounceWindow w, int slot) {}
    bool TryFoldClientTeamAnnounce(Port port, int slot, int floor, ushort id, int amount, Vector2 p, out uint coin, out uint rev) {
        coin = 1; rev = 1; return fold;
    }
    WorldCoin BuildCoinSpawn(WorldCoin coin) { return coin; }
    void BroadcastWorldPacket(WorldCoin coin) {
        Check(currencyState.worldCoins[coin.coinId] == coin && currencyState.nextCoinId == unchecked(coin.coinId + 1u)
            && coin.sourceEventId + 1 == currencyState.incomeLedger.NextSourceEventId
            && coin.revision != 0 && coin.revision == currencyState.coinTerminals.RevisionOf(coin.coinId), "published only after registration");
    }
    AnnounceReceipt BuildCoinAdopt(uint token, uint id, uint rev) { return new AnnounceReceipt { CoinId=id, Revision=rev }; }
    void SendWorldPacket(AnnounceReceipt receipt, int handle) { reply = receipt; }
    void Announce(uint token, CurrencyPickup asset, bool personal = false) {
        templateAsset = asset;
        ushort pickupObjectId = 68, clientAmount = 1;
        uint clientOrdinal = personal ? PersonalCoinRules.EncodePersonalOrdinal(1, token) : 0u;
        ulong clientSource = token;
        Vector2 position = new Vector2();
        reply = new AnnounceReceipt { CoinId = 99, Revision = 99 };
        var port = this;
        $($tail -join [char]10)
    }
    static int checks;
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); ++checks; }
    void Expect(uint next, long misses, long meta, long personal, string why) {
        var c = currencyState.coinRegistration;
        Check(currencyState.nextCoinId == next && c.SourceMisses == misses && c.MetaRegistered == meta
            && c.PersonalRegistered == personal, why);
    }
    void Native(CurrencyPickup pickup, int slot = -1) { RegisterHostWorldCoin(pickup, new Vector2(), slot); }
    void Exercise() {
        var other = new EtgMultiplayerPlugin();
        var s = currencyState;
        Check(!ReferenceEquals(s.coinRegistration, other.currencyState.coinRegistration), "distinct owners");
        Expect(1, 0, 0, 0, "defaults");
        Native(new CurrencyPickup { IsMetaCurrency = true });
        Announce(1, new CurrencyPickup(), true);
        Announce(1, new CurrencyPickup(), true);
        Check(s.coinAnnounceDuplicates == 1 && reply.CoinId == 2 && s.worldCoins[2].personalOwnerSlot == 1, "announced personal retry");
        Native(new CurrencyPickup(), 0);
        Announce(2, new CurrencyPickup { IsMetaCurrency = true });
        Check(s.worldCoins[3].personalLocalNative && s.worldCoins[4].isMeta && s.worldCoins[4].announced, "both routes and classifications");
        Expect(5, 0, 2, 2, "successes");
        fold = true;
        Announce(3, new CurrencyPickup());
        Check(s.coinAnnounceTeamFolds == 1 && reply.CoinId == 1, "team fold");
        fold = false;
        Announce(4, new CurrencyPickup { MissingReplica = true });
        Check(!spawningSharedPickup && s.worldCoins[5].pickup == null && reply.CoinId == 5, "replica failure after insertion");
        Expect(6, 1, 2, 2, "replica miss");
        ClearWorldCoins();
        Check(s.worldCoins.Count == 0 && s.coinTerminals.Count == 5, "host floor expiry");
        Expect(6, 1, 2, 2, "host floor");
        Native(new CurrencyPickup());
        hosting = false;
        ClearWorldCoins();
        Check(s.worldCoins.Count == 0 && s.coinTerminals.Count == 6, "client floor reset");
        Expect(7, 1, 2, 2, "client floor");
        hosting = true;
        Native(new CurrencyPickup());
        resetTrace = "";
        ResetIncomeState();
        Check(resetTrace == "wait/transfers/retire/" && s.worldCoins.Count == 0, "reset order");
        Expect(8, 1, 2, 2, "ledger reset");
        Native(new CurrencyPickup());
        Check(s.worldCoins[8].sourceEventId == 1 && s.worldCoins[8].revision == 1, "fresh ledgers, continuous ids");
        other.Expect(1, 0, 0, 0, "isolation");
        other.Refusals();
        Expect(9, 1, 2, 2, "reverse isolation");
    }
    void Refusals() {
        var s = currencyState;
        Native(new CurrencyPickup { wire = -1 });
        Announce(1, null);
        Check(s.coinAnnounceAssetMisses == 1 && reply.Revision == 0, "asset miss");
        Expect(1, 0, 0, 0, "asset miss is not source miss");
        for (uint i=1; i<=1024; i++) s.worldCoins.Add(i, new WorldCoin());
        Announce(2, new CurrencyPickup());
        Check(!window.Active.ContainsKey(2) && reply.CoinId == 0 && reply.Revision == 1, "1024 announce deferral");
        for (uint i=1025; i<=4096; i++) s.worldCoins.Add(i, new WorldCoin());
        Native(new CurrencyPickup { IsMetaCurrency = true });
        Expect(1, 2, 0, 0, "world limits");
        s.worldCoins.Clear();
        for (uint i=0; i<CoinTerminalLedger.Capacity; i++) {
            if (!s.coinTerminals.MarkGrounded(5000u+i, 0u)) throw new Exception("terminal setup");
        }
        Native(new CurrencyPickup { IsMetaCurrency = true });
        Native(new CurrencyPickup(), 0);
        Expect(1, 4, 1, 1, "native holds count misses and attempts");
        Announce(2, new CurrencyPickup(), true);
        Announce(3, new CurrencyPickup { IsMetaCurrency = true });
        Expect(1, 4, 2, 2, "announce holds count attempts only");
        Check(s.coinIncomeProgress.CoinTerminalCapacityHolds == 4 && reply.Revision == 1 && !window.Active.ContainsKey(3)
            && s.incomeLedger.NextSourceEventId == 1 && s.worldCoins.Count == 0, "no id, event or insertion on hold");
        s.coinTerminals.Clear();
        Announce(3, new CurrencyPickup { IsMetaCurrency = true });
        Check(reply.CoinId == 1 && s.worldCoins[1].sourceEventId == 1, "retry after hold");
        // Seed only this isolated fixture at the last id, without a product setter.
        typeof(CoinRegistrationCore).GetField("nextCoinId", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic).SetValue(s.coinRegistration, uint.MaxValue);
        Native(new CurrencyPickup());
        Expect(0, 4, 3, 2, "last id");
        ClearWorldCoins();
        Native(new CurrencyPickup { IsMetaCurrency = true });
        Announce(4, new CurrencyPickup(), true);
        Check(window.Active[4].State == 2 && reply.CoinId == 0 && reply.Revision == 0
            && s.incomeLedger.NextSourceEventId == 3 && s.worldCoins.Count == 0, "permanent exhaustion");
        Expect(0, 6, 3, 2, "no renumbering at floor");
    }
    public static int Run() { new EtgMultiplayerPlugin().Exercise(); return checks; }
}
}
"@
Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W2-09 C#5 in-memory checks=$checks sources=$($index.Sources.Count) private=4 externalWrites=0 ref/out=0 collectionEscapes=0 negatives=$($controls.Count) native+announce=OK reset+isolation=OK exhaustion=OK"
