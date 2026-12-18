# #2361. Offline only: extract production C# and stub the Unity world + transport.
# No game assemblies, sockets, logs, journal, or deployment. Run with pwsh -File.
param([switch]$InMemory)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Read-Source([string]$name) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $root src) -Recurse -File -Filter "EtgMultiplayer$name.cs")
    if ($hits.Count -ne 1) { throw "Expected a unique $name" }
    $path = $hits[0].FullName
    $item = Get-Item -LiteralPath $path
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked input: $name" }
    [IO.File]::ReadAllText($item.FullName)
}
function Block([string]$body, [string]$header) {
    $at = $body.IndexOf($header, [StringComparison]::Ordinal)
    if ($at -lt 0 -or $body.IndexOf($header, $at+1, [StringComparison]::Ordinal) -ge 0) {
        throw "Missing or ambiguous production block: $header"
    }
    # All selected methods and types are single class members, indented eight spaces.
    $end = $body.IndexOf(([string][char]10 + '        }'), $at, [StringComparison]::Ordinal)
    if ($end -lt 0) { throw "Unterminated production block: $header" }
    $body.Substring($at, $end + 10 - $at)
}
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Owner([string]$unit, [string]$name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Source $unit))
    $types = @($tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($types.Count -ne 1 -or $tree.GetRoot().ContainsDiagnostics) { throw "Invalid projection: $unit.$name" }
    $types[0]
}
function OwnedMember($owner, [string]$name, [switch]$Node) {
    $members = @($owner.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($members.Count -ne 1) { throw "Missing or ambiguous member: $($owner.Identifier).$name" }
    if ($Node) { return $members[0] }
    $members[0].ToFullString()
}
# The four claim partials still own the exercised plugin paths. Durability is
# projected in its standalone owner, with its production plugin bridge.
$currency = @(foreach ($unit in 'Currency','CurrencyClaims','CurrencyWorldView','CurrencyBaseline') {
    (Owner $unit EtgMultiplayerPlugin).Members | ForEach-Object ToFullString
}) -join [char]10
$journal = Owner RecoveryJournal EtgMultiplayerPlugin
$durability = Owner CurrencyDurability IncomeJournalDurability
$attract = Read-Source CoinAttract
$protocol = Read-Source Protocol
if ($protocol -notmatch '\bRevision\s*=\s*255\s*;' -or $protocol -notmatch '\bCompatibilityRevision\s*=\s*410\s*;') {
    throw 'Unexpected protocol revisions'
}
$source = @'
using System;
using System.Collections.Generic;
using Dungeonator;
namespace Dungeonator { class RoomHandler {} }
namespace EtgMultiplayer {
static class WireSessionKey { public static string ShortId(Guid id) { return id.ToString(); } }
struct Vector2 {
    public float x,y;
    public Vector2(float a,float b) { x=a; y=b; }
    public static Vector2 zero { get { return new Vector2(); } }
    public float sqrMagnitude { get { return x*x+y*y; } }
    public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
    public Vector2 normalized { get { return this*(1f/magnitude); } }
    public static float Distance(Vector2 a,Vector2 b) { return (a-b).magnitude; }
    public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
    public static Vector2 operator *(Vector2 a,float f) { return new Vector2(a.x*f,a.y*f); }
}
struct Vector3 {
    public float x,y,z;
    public Vector3(float a,float b,float c) { x=a; y=b; z=c; }
    public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x,v.y); }
    public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x,v.y,0f); }
}
static class Mathf {
    public static int Clamp(int v,int lo,int hi) { return Math.Max(lo,Math.Min(hi,v)); }
    public static float Max(float a,float b) { return Math.Max(a,b); }
    public static int RoundToInt(float f) { return (int)Math.Round(f); }
}
class Renderer {} class tk2dBaseSprite {}
class DebrisObject { public bool Static=true; }
class Body { public Vector2 Velocity; public void Reinitialize() {} }
class PickupMover { public bool enabled=true; public Body specRigidbody=new Body(); }
class CurrencyPickup {
    public int GetInstanceID() { return GetHashCode(); }
    public Vector3 position; public bool PreventPickup;
    public CurrencyPickup transform { get { return this; } }
    public CurrencyPickup gameObject { get { return this; } }
    public Body specRigidbody=new Body();
    public T GetComponent<T>() where T:class { return null; }
}
class PlayerController { public Vector2 CenterPosition; }
class GameManager {
    public static GameManager Instance=new GameManager();
    public PlayerController PrimaryPlayer=new PlayerController();
}
static class Time { public static float unscaledTime; public static int frameCount; }
struct PeerHandle { public bool IsValid; }
class Peer {
    public int assignedSlot, floor=8, originBinding; public Guid incarnationId=Guid.NewGuid();
    public PeerHandle handle=new PeerHandle { IsValid=true };
    public bool hasPos=true; public float poseUpdatedAt;
    public Vector2 lastPos,netPos; public RoomHandler remoteOccupiedRoom;
}
static class BankBagItem { public static float cachedCoinLifespan; }
class Recovery { public bool GameplayAllowed; public void CancelInstall(string s) {} }
public partial class EtgMultiplayerPlugin {
    const uint Magic=1; const byte ProtocolRevision=255;
    static EtgMultiplayerPlugin Instance;
    static readonly RoomHandler room=new RoomHandler();
    static RoomHandler CoinAttractRoomAt(Vector2 p) { return room; }
    static bool IsFinite(float f) { return !float.IsInfinity(f) && !float.IsNaN(f); }
    bool CoinAttractCoinFor(PickupMover mover,out uint id) { id=2066; return true; }
    bool sessionStarted=true,hosting,down;
    EtgMultiplayerPlugin currencyState { get { return this; } }
    bool IsClient { get { return !hosting; } }
    bool IsCoopDown(int slot) { return down && slot!=0; }
    int myFloor=8,hostFloorCounter=8,mySlot=3,currentEnvelopeBinding;
    uint nextCoinId=2067,nextCoinClaimId=1;
    uint coinSnapshotRevisionBoundary;
    bool coinSnapshotApplying;
    readonly CoinIncomeProgressCore coinIncomeProgress=new CoinIncomeProgressCore();
    long liveBaselineCoins,liveBaselineInstalls;
    float coinSpawnResendAt; PeerHandle manualPeer;
    Recovery recoveryReadiness=new Recovery();
    HashSet<uint> localCollectedMetaCoins=new HashSet<uint>();
    Dictionary<int,uint> coinIdByObject=new Dictionary<int,uint>();
    long metaCoinsCollectedNative;
    List<uint> coinSpawnResendIds=new List<uint>();
    Dictionary<uint,WorldCoin> worldCoins=new Dictionary<uint,WorldCoin>();
    Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    Dictionary<uint,CoinClaimTransaction> clientClaims=new Dictionary<uint,CoinClaimTransaction>();
    CoinTerminalLedger coinTerminals=new CoinTerminalLedger();
    CoinClaimRegistry coinClaims=new CoinClaimRegistry();
    IncomeLedger incomeLedger=new IncomeLedger();
    class CoinFlight { public WorldCoin coin; }
    List<CoinFlight> coinFlights=new List<CoinFlight>();
    long coinClaimDuplicatesAnswered,coinClaimsReceived,coinClaimStalePoseAccepts,
        coinCollectRejects,coinClaimLateAccepts,metaCoinClaimsServed,coinClaimRejects,coinClaimTerminalRejects,
        coinClaimGoneRejects,coinTerminalStaleRejects,coinSpawnResends,coinClaimMismatched;
    bool ShouldLogCoinClaim() { return false; }
    void LogBoth(string message) {}
    void RecordCoinClaimAccepted(uint a,uint b,Vector2 c,Vector2 d,float e,int f) {}
    void HostAnnounceCoinRemoval(uint id) {}
    void GrantPersonalCoinReturn(WorldCoin c,byte s,uint id,PeerHandle p) { throw new Exception("personal"); }
    void TryRolloverHostCoins() {}
    void StartCoinFlight(uint c,byte s) {}
    void RegisterPendingIncomeCommit(IncomeCommit c,byte[] b) {}
    Guid IncomeBranch() { return incomeLedger.BranchId; }
    bool AcceptCoinPacket(ref byte[] p, Peer c=null) { return true; }
    byte[] StampCoinPacket(byte[] p) { return p; }
    List<byte[]> sent=new List<byte[]>();
    void SendWorldPacket(byte[] p, PeerHandle target) { sent.Add(p); }
    void BroadcastWorldPacket(byte[] p) { sent.Add(p); }
    void BroadcastRunPacket(byte[] p) { sent.Add(p); }
    int applied;
    void ApplyIncomeCommit(IncomeCommit c,bool host) { applied++; }
    void DestroyCoinReplica(uint id) { worldCoins.Remove(id); }
    void RequestIncomeBaseline(string reason) { throw new Exception(reason); }
    void ResetCoinPickupLatch(CurrencyPickup pickup) {}
    CurrencyPickup CoinPickupFromWire(ushort id) { throw new Exception("unexpected new replica"); }
    void CreateCoinReplica(WorldCoin c,CurrencyPickup p) { throw new Exception("unexpected new replica"); }
    void TryCompleteAdoptedCoinsForId(uint id) {}
'@
$members = @(
    'internal sealed class WorldCoin', 'private uint NextCoinClaimId(',
    'private void OnNativeMetaPickup(',
    'private void BeginLocalCoinClaim(', 'private void HandleCoinClaim(',
    'private void HandleCoinResult(', 'private void ReleaseRejectedCoinClaim(',
    'private void RecordAndSendClaimAnswer(', 'private void GrantTeamIncome(',
    'private void FinishCoin(',
    'private byte[] BuildCoinClaim(', 'private byte[] BuildCoinResult(',
    'private byte[] BuildCoinSpawn(', 'private byte[] BuildCoinGrant(',
    'private Vector2 CoinWirePose(', 'private void FollowCoinWirePose(',
    'private void HandleCoinSpawn(', 'private void ResendGroundedCoinSpawns(',
    'private byte[] BuildCoinBaseline(', 'private bool TryPrepareBaselineCoinState(',
    'private bool ApplyLiveCoinBaseline('
)
$parts = @(
    $source
    & (Join-Path $PSScriptRoot 'test_coin_packet_alloc.ps1') -ProjectMethods @('SelectPose','Spawn','Claim','Grant')
    OwnedMember (Owner PersonalLootDedup EtgMultiplayerPlugin) coinNamespaceInstall
    foreach ($unit in 'CoinIncomeProgressCore','CoinAnnounceRingRules') {
        $raw = Read-Source $unit
        $ns = $raw.IndexOf('{', $raw.IndexOf('namespace EtgMultiplayer')) + 1
        $raw.Substring($ns, $raw.LastIndexOf('}') - $ns)
    }
    & (Join-Path $PSScriptRoot 'test_v8_r2_income_baseline_gate.ps1') -ProjectionOnly
    [regex]::Matches($currency, '(?m)^        private const (?:byte|float|int) (?:MsgCoin|Coin)(?:Phase|Claim|Result|Grant|Spawn|RejectedTouch|Magnet|WirePose|Baseline)\w*\s*=[^;]+;') | ForEach-Object { $_.Value }
    foreach ($header in $members) { Block $currency $header }
    foreach ($name in 'CommitContentHash','PutIncomeWord32','PutIncomeWord64') { OwnedMember $journal $name }
    '[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]'
    Block (Read-Source Combat) 'private struct StatsBytes'
    $start = $attract.IndexOf('private const float CoinAttractSwitchMargin')
    $attract.Substring($start, $attract.IndexOf('private void InstallCoinAttractHook') - $start)
    Block $attract 'private static void ReleaseHostCoinAttract('
    Block $attract 'internal static void CoinAttractPostfix('
    'static class PersonalCoinRules {'
    [regex]::Match((Read-Source PersonalCoinRules), 'public const uint SequenceMask = [^;]+;').Value
    Block (Read-Source PersonalCoinRules) 'public static bool ShouldAttractToRemote('
    'public static float ResolveLifespanSeconds(float cached) { throw new Exception("personal spawn"); }'
    '} static class MetaCoinRules {'
    Block (Read-Source MetaCoinRules) 'public static bool ShouldAllowHostSpawnResend('
    Block (Read-Source MetaCoinRules) 'public static bool ShouldSuppressClientMetaReplica('
    '}'
)
$fixture = @'
    static void Check(bool ok,string name) { if (!ok) throw new Exception(name); }
    static readonly Vector2 entry=new Vector2(143.1f,136.4f);
    WorldCoin AddCoin(Vector2 live) {
        WorldCoin coin=new WorldCoin { coinId=2066, sourceEventId=2066, amount=5, pickupObjectId=1,
            phase=CoinPhaseGrounded, floor=8, position=entry, cachedMover=new PickupMover(),
            pickup=new CurrencyPickup { position=live } };
        Check(coinTerminals.MarkGrounded(coin.coinId,0),"register");
        coin.revision=coinTerminals.RevisionOf(coin.coinId);
        worldCoins.Add(coin.coinId,coin);
        return coin;
    }
    static Peer At(int slot,Vector2 p,float age) {
        return new Peer { assignedSlot=slot, poseUpdatedAt=Time.unscaledTime-age,lastPos=p,netPos=p };
    }
    static void Move(EtgMultiplayerPlugin game,WorldCoin coin) {
        Instance=game; Time.frameCount++;
        coin.cachedMover.specRigidbody.Velocity=new Vector2(-2,0);
        CoinAttractPostfix(coin.cachedMover);
        Check(game.coinAttractErrors==0,"attract threw");
    }
    // Each sampled rejection is an independent checkpoint, not a fabricated
    // sequence of 53 positions. Only distances were logged, so use an x-axis
    // displacement with the observed magnitude for each player position.
    static void Sample(int attempt,int slot,float x,float y,float distance,float reported,float age) {
        Time.unscaledTime=100;
        Vector2 live=new Vector2(x,y);
        Vector2 at=new Vector2(x+reported,y);
        Peer peer=At(slot,new Vector2(x+distance,y),age);
        var host=new EtgMultiplayerPlugin { hosting=true };
        var client=new EtgMultiplayerPlugin { mySlot=slot };
        host.remotePlayers[slot]=peer;
        client.remotePlayers[0]=At(0,entry,0);
        var coin=host.AddCoin(live);
        var view=client.AddCoin(at);
        coin.claimRejects=attempt-1;
        coin.attractSlot=slot;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        Check(host.sent.Count==0,"old coin should have aged out of normal resends");
        client.BeginLocalCoinClaim(view,new PlayerController { CenterPosition=at });
        Check(client.sent.Count==1 && client.sent[0].Length==22,"ordinary client touch");
        host.HandleCoinClaim(client.sent[0],peer);
        Check(coin.claimRejects==attempt && host.sent.Count==2,"missing pose repair at "+attempt);
        Check(host.sent[0].Length==37 && host.sent[0][14]==CoinClaimOutcome.Rejected,"retryable range refusal");
        Check(host.sent[1].Length==38 && host.sent[1][4]==MsgCoinSpawn,"existing spawn format");
        Check(coin.attractSlot==-1 && host.applied==0 && host.incomeLedger.CommitSeq==0,"no credit or lock");
        if (attempt%2==0) client.HandleCoinSpawn(host.sent[1]);
        client.HandleCoinResult(host.sent[0]);
        if (attempt%2!=0 && attempt!=1) client.HandleCoinSpawn(host.sent[1]);
        Time.unscaledTime+=0.7f;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        Check(host.sent.Count==3,"budgeted repair replay");
        if (attempt==1) client.HandleCoinSpawn(host.sent[2]); // First correction lost.
        Check(Vector2.Distance(view.pickup.transform.position,live)<0.01f,"wrong replica position");
        Check(!view.pickup.PreventPickup && client.clientClaims.Count==0,"latch release");
        Move(client,view);
        Check(view.cachedMover.specRigidbody.Velocity.sqrMagnitude==0,"replica pulled back");
        Move(host,coin);
        Check(coin.cachedMover.specRigidbody.Velocity.x==-2,"host motion retained");
        client.BeginLocalCoinClaim(view,new PlayerController { CenterPosition=live });
        Check(client.sent.Count==1,"cooldown shortened");
        Time.unscaledTime+=0.4f;
        if (attempt==53) {
            host.GrantTeamIncome(coin,0,0,default(PeerHandle)); // Original native host pickup.
        } else {
            peer.lastPos=peer.netPos=live; peer.poseUpdatedAt=Time.unscaledTime;
            client.BeginLocalCoinClaim(view,new PlayerController { CenterPosition=live });
            Check(client.sent.Count==2,"real subsequent touch");
            host.HandleCoinClaim(client.sent[1],peer);
            host.HandleCoinClaim(client.sent[1],peer); // Lost receipt: ordinary retry.
            Check(host.coinClaimDuplicatesAnswered==1,"receipt replay");
        }
        Check(host.applied==1 && host.incomeLedger.TotalCommitted==5 &&
              host.incomeLedger.CommitSeq==1 && host.coinTerminals.CollectedCount==1 &&
              host.worldCoins.Count==0,"expected one +5 commit and one terminal");
        Check(host.sent.FindAll(delegate(byte[] b){return b[4]==MsgCoinGrant;}).Count==1,"grant count");
    }
    static void Lag(bool otherRoom) {
        Time.unscaledTime=110;
        var host=new EtgMultiplayerPlugin { hosting=true };
        var coin=host.AddCoin(entry);
        var peer=At(3,new Vector2(entry.x+0.4f,entry.y),0);
        host.remotePlayers[3]=peer;
        if(otherRoom) peer.remoteOccupiedRoom=new RoomHandler();
        Move(host,coin);
        Check(coin.attractSlot==3 && (otherRoom ? coin.cachedMover.specRigidbody.Velocity.x==0 :
            coin.cachedMover.specRigidbody.Velocity.x>0),"initial remote targeting");
        for (int i=1;i<=50;i++) {
            Time.unscaledTime=110+i*0.1f;
            peer.poseUpdatedAt=Time.unscaledTime;
            Move(host,coin);
            if (i>=25) Check(coin.attractSlot==-1 && coin.cachedMover.specRigidbody.Velocity.x==-2,"orbit reacquired");
        }
        Check(host.applied==0 && host.sent.Count==0,"timeout cannot grant");
        Time.unscaledTime=150;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        Check(host.sent.Count==0,"repair window unbounded");
    }
    static void Ineligible(bool down) {
        Time.unscaledTime=110;
        var host=new EtgMultiplayerPlugin { hosting=true, down=down };
        var coin=host.AddCoin(entry);
        var peer=At(3,entry,0);
        if (!down) peer.floor=7;
        host.remotePlayers[3]=peer;
        host.HandleCoinClaim(host.BuildCoinClaim(coin.coinId,CoinClaimIdNamespace.Compose(3,1),entry),peer);
        Check(host.sent.Count==1 && host.sent[0][14]==CoinClaimOutcome.Rejected &&
            !coin.remoteAttractReleased && host.applied==0,"floor/down validation");
    }
    static void TransientRefusal() {
        Time.unscaledTime=150;
        var host=new EtgMultiplayerPlugin { hosting=true, down=true };
        var client=new EtgMultiplayerPlugin();
        var near=new Vector2(entry.x+2f,entry.y);
        var coin=host.AddCoin(near);
        var view=client.AddCoin(near); // cached entry is stale
        Peer peer=At(3,near,0);
        host.remotePlayers[3]=peer;
        client.remotePlayers[0]=At(0,entry,0);
        client.BeginLocalCoinClaim(view,new PlayerController { CenterPosition=near });
        host.HandleCoinClaim(client.sent[0],peer);
        client.HandleCoinResult(host.sent[0]);
        Check(!coin.remoteAttractReleased && client.clientClaims.Count==0 && !view.pickup.PreventPickup,
            "transient refusal did not rearm");
        Check(Vector2.Distance(view.pickup.position,near)<.01f,"refusal snapped to cached entry");
        Time.unscaledTime=150.7f;
        Move(client,view);
        Check(view.cachedMover.specRigidbody.Velocity.sqrMagnitude==0,"missing short hold");
        Time.unscaledTime=151.01f;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        Check(host.sent.Count==1 && host.applied==0,"unexpected repair or credit");
        client.HandleCoinResult(host.sent[0]); // duplicate must not renew suppression
        Move(client,view);
        Check(view.cachedMover.specRigidbody.Velocity.x==-2,"magnet still suppressed without repair");
        host.down=false; peer.poseUpdatedAt=Time.unscaledTime;
        client.BeginLocalCoinClaim(view,new PlayerController { CenterPosition=near });
        Check(client.sent.Count==2,"next touch blocked");
        host.HandleCoinClaim(client.sent[1],peer);
        Check(host.applied==1 && host.incomeLedger.TotalCommitted==5,"retry did not settle once");
    }
    // Production baseline builder, prepare/install and live-row reconciliation.
    void InstallOne(byte[] snapshot,uint frontier) {
        uint cut=BitConverter.ToUInt32(snapshot,38);
        Check(BitConverter.ToUInt16(snapshot,42)==0 && BitConverter.ToUInt16(snapshot,44)==1,
            "expected one live row and no terminal prefix");
        coinSnapshotApplying=true; coinSnapshotRevisionBoundary=frontier;
        CoinTerminalLedger prepared;
        Check(TryPrepareBaselineCoinState(snapshot,44,0,46,1,cut,out prepared),"prepare snapshot");
        coinTerminals.InstallPreparedBaseline(prepared);
        Check(ApplyLiveCoinBaseline(snapshot,46,1,new CurrencyPickup[1]),"apply snapshot");
        coinTerminals.CompactBehindCut(cut);
        coinSnapshotApplying=false;
    }
    static void DelayedMetaBaseline() {
        Time.unscaledTime=180;
        var host=new EtgMultiplayerPlugin { hosting=true };
        var client=new EtgMultiplayerPlugin();
        var coin=host.AddCoin(entry);
        var view=client.AddCoin(entry);
        coin.isMeta=view.isMeta=true;
        coin.spawnedAt=Time.unscaledTime;
        client.coinIdByObject.Add(view.pickup.GetInstanceID(),view.coinId);
        byte[] delayed=host.BuildCoinBaseline();
        uint frontier=coin.revision;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        client.HandleCoinSpawn(host.sent[0]);
        client.OnNativeMetaPickup(view.pickup,GameManager.Instance.PrimaryPlayer);
        Check(coin.revision>frontier && client.coinTerminals.RevisionOf(coin.coinId)==coin.revision &&
            client.localCollectedMetaCoins.Contains(coin.coinId) && !client.worldCoins.ContainsKey(coin.coinId),
            "meta pickup must remove only the display after the newer spawn");
        client.InstallOne(delayed,frontier); // RequestIncomeBaseline throws on a rejected install.
        byte state; uint revision;
        Check(client.coinTerminals.TryGet(coin.coinId,out state,out revision) &&
            state==CoinTerminalState.Grounded && revision==coin.revision,"delayed meta revision regressed");
        // A subsequent snapshot must still advance the hidden row if its resend was lost.
        Time.unscaledTime+=.7f;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        client.InstallOne(host.BuildCoinBaseline(),coin.revision);
        client.HandleCoinSpawn(host.sent[0]);
        Check(coin.revision>revision && client.coinTerminals.RevisionOf(coin.coinId)==coin.revision &&
            client.coinIncomeProgress.CoinTerminalCapacityHolds==0 && client.worldCoins.Count==0 && client.sent.Count==0,
            "suppressed meta row stalled or reappeared");
        Check(client.metaCoinsCollectedNative==1 && client.applied==0 && host.applied==0 &&
            client.incomeLedger.TotalCommitted==0 && host.incomeLedger.TotalCommitted==0,
            "meta replay duplicated pickup or credited team income");
    }
    static void OrderedPoses() {
        Time.unscaledTime=200;
        var host=new EtgMultiplayerPlugin { hosting=true };
        var client=new EtgMultiplayerPlugin();
        var coin=host.AddCoin(entry);
        var view=client.AddCoin(entry);
        byte[] original=host.BuildCoinSpawn(coin);
        Check(host.coinTerminals.MarkTerminal(99,CoinTerminalState.Expired,0),"cut setup");
        uint cut=host.coinTerminals.RevisionOf(99);
        host.coinTerminals.CompactBehindCut(cut);
        client.InstallOne(host.BuildCoinBaseline(),cut);
        Check(view.revision<cut && client.coinTerminals.CutRevision==cut &&
            ReferenceEquals(client.worldCoins[2066],view),"baseline did not retain coin");
        Vector2 repair=new Vector2(entry.x+25f,entry.y);
        coin.pickup.position=repair;
        var far=new Vector2(entry.x+60f,entry.y);
        var peer=At(3,far,0);
        host.remotePlayers[3]=peer;
        client.BeginLocalCoinClaim(view,new PlayerController { CenterPosition=far });
        host.HandleCoinClaim(client.sent[0],peer);
        Check(host.sent.Count==2 && host.sent[1].Length==38 && host.applied==0,"repair expected");
        client.HandleCoinSpawn(host.sent[1]);
        client.HandleCoinResult(host.sent[0]);
        Check(view.revision>cut && Vector2.Distance(view.pickup.position,repair)<.01f,
            "cut survivor rejected repair");
        byte[] delayed=host.BuildCoinBaseline();
        uint frontier=coin.revision;
        coin.pickup.position=new Vector2(entry.x+30f,entry.y);
        Time.unscaledTime+=.7f;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        Vector2 latest=new Vector2(entry.x+40f,entry.y);
        coin.pickup.position=latest;
        Time.unscaledTime+=.7f;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        Check(host.sent.Count==4 && BitConverter.ToUInt32(host.sent[2],22)>frontier &&
            BitConverter.ToUInt32(host.sent[3],22)>BitConverter.ToUInt32(host.sent[2],22),
            "ordinary resend revisions did not increase");
        client.HandleCoinSpawn(host.sent[3]);
        client.HandleCoinSpawn(host.sent[2]);
        client.HandleCoinSpawn(host.sent[1]);
        client.HandleCoinSpawn(original);
        client.InstallOne(delayed,frontier);
        Check(Vector2.Distance(view.pickup.position,latest)<.01f && Vector2.Distance(view.position,latest)<.01f &&
            view.revision==coin.revision && client.coinTerminals.RevisionOf(2066)==view.revision &&
            host.coinTerminals.RevisionOf(2066)==coin.revision,"older pose won");
        // Same-revision snapshot follows this spawn. Late replay must not roll it back.
        var landed=new Vector2(entry.x+45f,entry.y);
        coin.pickup.position=landed;
        client.InstallOne(host.BuildCoinBaseline(),coin.revision);
        client.HandleCoinSpawn(host.sent[3]);
        Check(Vector2.Distance(view.pickup.position,landed)<.01f,"equal-revision spawn beat baseline");
        // A lost resend must not make the next baseline fail ledger admission.
        Time.unscaledTime+=.7f; coin.pickup.position=repair;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        client.InstallOne(host.BuildCoinBaseline(),coin.revision);
        Check(view.revision==coin.revision && Vector2.Distance(view.pickup.position,repair)<.01f,
            "baseline missed newer pose");
        host.GrantTeamIncome(coin,0,0,default(PeerHandle));
        Check(host.applied==1 && host.incomeLedger.TotalCommitted==5 && host.coinTerminals.CollectedCount==1
            && coin.revision>view.revision && client.coinTerminals.InstallTerminal(2066,
                CoinTerminalState.Collected,coin.revision),"terminal did not supersede pose");
        client.DestroyCoinReplica(2066);
        client.HandleCoinSpawn(host.sent[4]);
        client.coinTerminals.CompactBehindCut(coin.revision);
        client.HandleCoinSpawn(host.sent[4]);
        Check(client.worldCoins.Count==0 && client.applied==0,"late pose revived or credited coin");
    }
    public static int Main() {
        try {
            Sample(1,3,129.4f,134.3f,59.2f,58.7f,.02f);
            Sample(6,3,129.4f,134.3f,81.8f,80.9f,.02f);
            Sample(11,3,129.4f,134.3f,83.2f,82.3f,0);
            Sample(16,3,106.3f,120.2f,89.1f,88.3f,.01f);
            Sample(21,3,86f,116.1f,95.8f,95.4f,.07f);
            Sample(24,2,122.1f,75.9f,95.9f,97f,.02f);
            Sample(29,2,122.1f,75.9f,95.9f,97f,0);
            Sample(34,2,122.1f,75.9f,97.9f,99f,0);
            Sample(39,2,122.1f,75.9f,106.4f,107.5f,.01f);
            Sample(44,2,163.3f,82.5f,80f,81.1f,.01f);
            Sample(49,2,163.3f,82.5f,69f,70.1f,.01f);
            Sample(53,2,193.1f,127.3f,32f,33f,.03f);
            Console.WriteLine("PASS 2066: 12 logged checkpoints (attempts 1..53); pose repair, loss and reordering");
            Console.WriteLine("PASS 1 x +5, 1 terminal, 1 grant per case; 0 extra credits");
            TransientRefusal();
            Console.WriteLine("PASS transient refusal: no stale snap; native magnet and next touch recover after 1s");
            DelayedMetaBaseline();
            Console.WriteLine("PASS delayed meta baseline: hidden grounded revision retained, no retry or extra credit");
            OrderedPoses();
            Console.WriteLine("PASS retained cut survivor, delayed poses and snapshots, terminal and post-cut replay");
            Lag(false); Lag(true); Ineligible(false); Ineligible(true);
            Console.WriteLine("PASS host close lock + room freeze released by 2.5s; floor/down checks; wire 255/410");
            return 0;
        } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
} }
'@
$fixture += "`nnamespace EtgMultiplayer { internal static class IncomeJournalDurability {`n" +
    (OwnedMember $durability CommitContentHash) + "`n} }`n"
# The claim fixture needs the namespace's install state, not its transport/rollover port.
# Project the same state and transitions as before, now on their actual namespace owner.
$install = Owner CoinNamespace CoinNamespaceInstallCore
$installState = foreach ($name in 'coinNamespace','installingCoinNamespace','replacingCoinNamespace',
    'Active','IsReplacing','CommitPreparedHostRollover','BeginClientInstall','NeedsReplacement',
    'ApplyPreparedClientNamespace','EndCoinStateInstall','EndClientInstall','ResetIncome') {
    OwnedMember $install $name -Node
}
$projected = $install.WithMembers([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::List[Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax](
    [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax[]]$installState))
$fixture += "`nnamespace $($install.Parent.Name) {`n" + $projected.ToString() + "`n}`n"
$income = Read-Source Income
if ($InMemory) {
    $incomeBody=$income.Substring($income.IndexOf('namespace EtgMultiplayer'))
    $all=(($parts + $fixture + $incomeBody) -join [Environment]::NewLine)
    Add-Type -TypeDefinition $all -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
    exit [EtgMultiplayer.EtgMultiplayerPlugin]::Main()
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'Requires the .NET Framework 4.x C# 5 compiler' }
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('.offline-2361-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $scratch
$program = Join-Path $scratch 'Coin2361.cs'
$ledger = Join-Path $scratch 'Income.cs'
$exe = Join-Path $scratch 'Coin2361.exe'
$oldTmp = $env:TMP
$oldTemp = $env:TEMP
try {
    $env:TMP = $scratch
    $env:TEMP = $scratch
    [IO.File]::WriteAllText($program, (($parts + $fixture) -join [Environment]::NewLine))
    [IO.File]::WriteAllText($ledger, $income)
    & $csc /noconfig /nologo /codepage:65001 /langversion:5 /target:exe /r:System.dll /r:System.Core.dll /nowarn:0649,0414,0169 "/out:$exe" $program $ledger
    if ($LASTEXITCODE -ne 0) { throw "C# 5 compile failed ($LASTEXITCODE)" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Offline test failed ($LASTEXITCODE)" }
} finally {
    $env:TMP = $oldTmp
    $env:TEMP = $oldTemp
    foreach ($out in @($program, $ledger, $exe)) { [IO.File]::Delete($out) }
    [IO.Directory]::Delete($scratch, $false)
}
