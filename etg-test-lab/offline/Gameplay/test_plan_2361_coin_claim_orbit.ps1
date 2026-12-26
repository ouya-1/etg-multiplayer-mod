# #2361. Offline only: extract production C# and stub the Unity world + transport.
# No game assemblies, sockets, logs, journal, or deployment. Run with pwsh -File.
param([switch]$InMemory)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Read-Source([string]$name) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $root src) -Recurse -File -Filter "EtgMultiplayer$name.cs")
    if ($hits.Count -ne 1) { throw "Expected a unique $name" }
    $path = $hits[0].FullName
    $item = Get-Item -LiteralPath $path
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked input: $name" }
    [IO.File]::ReadAllText($item.FullName)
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
function Project-Type($owner, [string[]]$names, [string]$extra) {
    $nodes = @(foreach ($name in $names) { OwnedMember $owner $name -Node }
        if ($extra) { [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($extra) })
    $owner.WithMembers([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::List[Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax](
        [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax[]]$nodes)).ToString()
}
$currency = Owner Currency EtgMultiplayerPlugin
$claims = Owner CurrencyClaims CurrencyClaimCoordinator
$attract = Owner CoinAttract EtgMultiplayerPlugin
$viewBridge = Owner PickupState EtgMultiplayerPlugin
$view = Owner CurrencyWorldView WorldCoinPresentation
# The claim path expires a personal coin through the state-only overload.
$hostExpiry = $view.Members | Where-Object { $_.Identifier.ValueText -ceq 'TryExpireWorldCoin' -and $_.ParameterList.Parameters.Count -eq 3 }
$view = $view.WithMembers($view.Members.Remove($hostExpiry))
$baselineBridge = Owner ShopStealable EtgMultiplayerPlugin
$baseline = Owner CurrencyBaseline CurrencyBaselineFlow
$journal = Owner RecoveryCompletion EtgMultiplayerPlugin
$durability = Owner CurrencyDurability IncomeJournalDurability
$protocol = Read-Source Protocol
if ($protocol -notmatch '\bRevision\s*=\s*255\s*;') {
    throw 'Unexpected protocol revisions'
}
$source = @'
using System;
using System.Collections.Generic;
using Dungeonator;
using WorldCoin = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoin;
using PendingPersonalCoinCredit = EtgMultiplayer.EtgMultiplayerPlugin.PendingPersonalCoinCredit;
using CoinWords = EtgMultiplayer.EtgMultiplayerPlugin.CoinNativeWords;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoinViewPort;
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
    public static Vector2 operator +(Vector2 a,Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); }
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
enum ColliderType { HitBox }
class Body {
    public Vector2 Velocity;
    public void Reinitialize() {}
    public Vector2 GetUnitCenter(ColliderType type) { throw new Exception("unexpected local body lookup"); }
}
class PickupMover { public bool enabled=true; public Body specRigidbody=new Body(); }
class CurrencyPickup {
    public int PickupObjectId;
    public int GetInstanceID() { return GetHashCode(); }
    public Vector3 position; public bool PreventPickup;
    public CurrencyPickup transform { get { return this; } }
    public CurrencyPickup gameObject { get { return this; } }
    public Body specRigidbody=new Body();
    public T GetComponent<T>() where T:class { return null; }
}
class GameObject {}
class Consumables { public int Currency; }
class PlayerController { public Vector2 CenterPosition; public GameObject gameObject; public Body specRigidbody; public Consumables carriedConsumables=new Consumables(); }
class GameManager {
    public static bool HasInstance { get { return Instance!=null; } }
    public static GameManager Instance=new GameManager();
    public PlayerController PrimaryPlayer=new PlayerController();
}
static class Time { public static float unscaledTime; public static int frameCount; }
struct PeerHandle { public bool IsValid; }
class Peer {
    public Guid participantId = Guid.NewGuid();
    public int assignedSlot, floor=8, originBinding; public Guid incarnationId=Guid.NewGuid();
    public PeerHandle handle=new PeerHandle { IsValid=true };
    public bool hasPos=true; public float poseUpdatedAt, lastRx;
    public float lastPacketTime { get { return poseUpdatedAt; } }
    public Vector2 lastPos,netPos; public RoomHandler remoteOccupiedRoom;
}
static class BankBagItem { public static float cachedCoinLifespan; }
class RecoveryReadiness { public bool GameplayAllowed; public void CancelInstall(string s) {} }
public partial class EtgMultiplayerPlugin {
    const uint Magic=1; const byte ProtocolRevision=255;
    static EtgMultiplayerPlugin Instance;
    static readonly RoomHandler room=new RoomHandler();
    static RoomHandler CoinAttractRoomAt(Vector2 p) { return room; }
    static bool IsFinite(float f) { return !float.IsInfinity(f) && !float.IsNaN(f); }
    bool CoinAttractCoinFor(PickupMover mover,out uint id) { id=2066; return true; }
    bool sessionStarted=true,hosting,down;
    // Sample #2066 starts after the host has already minted that ID.
    EtgMultiplayerPlugin() {
        typeof(CoinRegistrationCore).GetField("nextCoinId", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic).SetValue(currencyState.coinRegistration,2067u);
    }
    bool IsClient { get { return !hosting; } }
    bool IsCoopDown(int slot) { return down && slot!=0; }
    int myFloor=8,hostFloorCounter=8,mySlot=3;
    uint coinSnapshotRevisionBoundary,currentEnvelopeBinding;
    bool coinSnapshotApplying;
    PeerHandle manualPeer;
    RecoveryReadiness recoveryReadiness=new RecoveryReadiness();
    Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    class PlayerVitals { public Vector2 hitboxOffset; }
    Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
    bool CoopSlotConnected(int slot) { return remotePlayers.ContainsKey(slot); }
    Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    bool ShouldLogCoinClaim() { return false; }
    void LogBoth(string message) {}
    void RecordCoinClaimAccepted(uint a,uint b,Vector2 c,Vector2 d,float e,int f) {}
    void HostAnnounceCoinRemoval(uint id) {}
    static string CoinPickupEventName(int id) { return "coin"; }
    void TryPlayCoinAudio(string name,GameObject target) {}
    void SendRunPacket(byte[] packet,PeerHandle target) { sent.Add(packet); }
    void TryRolloverHostCoins() {}
    bool failFlight;
    void StartCoinFlight(uint c,byte s) { if(failFlight) throw new InvalidOperationException("flight"); }
    void RegisterPendingIncomeCommit(IncomeCommit c,byte[] b) {}
    Guid IncomeBranch() { return currencyState.incomeLedger.BranchId; }
    bool AcceptCoinPacket(ref byte[] p, Peer c=null, bool acknowledgement=false) { return true; }
    byte[] StampCoinPacket(byte[] p) { return p; }
    List<byte[]> sent=new List<byte[]>();
    void SendWorldPacket(byte[] p, PeerHandle target) { sent.Add(p); }
    void BroadcastWorldPacket(byte[] p) { sent.Add(p); }
    bool failBroadcast;
    void BroadcastRunPacket(byte[] p) { if(failBroadcast) throw new InvalidOperationException("broadcast"); sent.Add(p); }
    int applied;
    void ApplyIncomeCommit(IncomeCommit c,bool host) { applied++; }
    void DestroyCoinReplica(uint id) { currencyState.worldCoins.Remove(id); }
    void RequestIncomeBaseline(string reason) { throw new Exception(reason); }
    void ResetCoinPickupLatch(CurrencyPickup pickup) {}
    CurrencyPickup CoinPickupFromWire(ushort id) { throw new Exception("unexpected new replica"); }
    void CreateCoinReplica(WorldCoin c,CurrencyPickup p) { throw new Exception("unexpected new replica"); }
    void TryCompleteAdoptedCoinsForId(uint id) {}
'@
# Only the methods reached by this claim fixture belong in its baseline port.
# Select the same contract members on the real interface and the real struct.
$baselineRoutes = 'BuildCoinBaseline','TryPrepareBaselineCoinState','ApplyLiveCoinBaseline'
$baselinePortMembers = 'Namespace','Progress','Ledger','Floor','Frontier','CoinSize','TerminalSize',
    'Request','Now','Grounded','MagicValue','BaselineTag','Version','CommitSequence','TotalCommitted','Branch',
    'Coins','SuppressMeta','DestroyReplica','Follow','CreateReplica','WirePose','CountLiveCoin','CountLiveInstall',
    'WriteU16','WriteU32','WriteU64','WriteSingle'
$viewRoutes = 'HandleCoinSpawn','FollowCoinWirePose','ResendGroundedCoinSpawns'
$viewPortMembers = 'owner','WorldCoinViewPort','State','IsClient','Hosting','HostFloor','LocalFloor','Now',
    'PersonalLifespan','Finite','PickupFromWire','AcceptPacket','RequestBaseline','CompleteAdopted','PublishSpawn',
    'CoinSpawnPacketSize','CoinPhaseGrounded','CoinPhaseExpired','CoinWirePoseDeadZoneSq','CoinSpawnResendSeconds',
    'CoinSpawnResendWindowSeconds','CoinSpawnResendBudget','MoveRestingReplica'
$claimNames = @('BeginLocalCoinClaim','HandleCoinClaim','HandleCoinResult','ReleaseRejectedCoinClaim',
    'RecordAndSendClaimAnswer','GrantTeamIncome','GrantPersonalCoinReturn','PreparePersonalCredit','SweepFloorCoins','FinishCoin','BuildCoinResult','BuildClaimAnswer')
$claimBody = Project-Type $claims $claimNames
$claimPortMembers = @(
    'owner','CurrencyClaimPort'
    foreach ($node in $claimNames | ForEach-Object { OwnedMember $claims $_ -Node }) {
        $node.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
            $_.Expression.ToString() -cin 'port','Port'
        } | ForEach-Object { $_.Name.Identifier.ValueText }
    }
) | Select-Object -Unique
$claimPort = Project-Type (OwnedMember $attract CurrencyClaimPort -Node) $claimPortMembers
# The old fixture seams are still outside claim admission/retirement: transport,
# native wallet delivery, pending-delivery registration, and diagnostic logging.
$claimPort = $claimPort.Insert($claimPort.LastIndexOf('}'), @'
    internal bool ShouldLogForFixture() { return owner.ShouldLogCoinClaim(); }
    internal void LogAcceptedForFixture(uint a,uint b,Vector2 c,Vector2 d,float e,int f) { owner.RecordCoinClaimAccepted(a,b,c,d,e,f); }
    internal void ApplyForFixture(IncomeCommit c,bool h) { owner.ApplyIncomeCommit(c,h); }
    internal void RegisterForFixture(IncomeCommit c,byte[] b) { owner.RegisterPendingIncomeCommit(c,b); }
'@)
$claimBody = ($claimBody -creplace '\bPort\b','EtgMultiplayerPlugin.CurrencyClaimPort')
$claimBody = $claimBody.Insert($claimBody.LastIndexOf('}'), @'
    bool ShouldLogCoinClaim(EtgMultiplayerPlugin.CurrencyClaimPort p) { return p.ShouldLogForFixture(); }
    void RecordCoinClaimAccepted(EtgMultiplayerPlugin.CurrencyClaimPort p, uint a,uint b,Vector2 c,Vector2 d,float e,int f) { p.LogAcceptedForFixture(a,b,c,d,e,f); }
    void ApplyIncomeCommit(EtgMultiplayerPlugin.CurrencyClaimPort p, IncomeCommit c,bool h) { p.ApplyForFixture(c,h); }
    void RegisterPendingIncomeCommit(EtgMultiplayerPlugin.CurrencyClaimPort p, IncomeCommit c,byte[] b) { p.RegisterForFixture(c,b); }
'@)
$parts = @(
    $source
    OwnedMember (Owner Session EtgMultiplayerPlugin) PeerTimeout
    OwnedMember (Owner Lifecycle EtgMultiplayerPlugin) TryCoopPosition
    foreach ($name in 'currencyState','WorldCoin','CoinFlight','CoinNativeWords','PendingPersonalCoinCredit','NextCoinClaimId','OnNativeMetaPickup',
            'CoinWirePose','BuildCoinClaim','BuildCoinSpawn','BuildCoinGrant') { OwnedMember $currency $name }
    foreach ($name in 'CurrencyClaims','BeginLocalCoinClaim','HandleCoinClaim','HandleCoinResult','GrantTeamIncome') {
        OwnedMember $attract $name
    }
    $claimPort
    OwnedMember (Owner PersonalLootDedup EtgMultiplayerPlugin) coinNamespaceInstall
    # Keep production constants, including cutoffs, budget, packet lengths and the pose dead zone.
    [regex]::Matches($currency.ToFullString(), '(?m)^        private const (?:byte|float|int) (?:MsgCoin|Coin)(?:Phase|Claim|Result|Grant|Spawn|RejectedTouch|Magnet|WirePose|Baseline)\w*\s*=[^;]+;') | ForEach-Object { $_.Value }
    foreach ($name in $viewRoutes) { OwnedMember $viewBridge $name }
    Project-Type (OwnedMember $viewBridge WorldCoinViewPort -Node) $viewPortMembers 'internal static void Destroy(CurrencyPickup pickup) { throw new Exception("unexpected native destruction"); }'
    foreach ($name in $baselineRoutes) { OwnedMember $baselineBridge $name }
    Project-Type (OwnedMember $baselineBridge CurrencyBaselinePort -Node) (@('p','CurrencyBaselinePort') + $baselinePortMembers)
    foreach ($name in 'CommitContentHash','PutIncomeWord32','PutIncomeWord64') { OwnedMember $journal $name }
    OwnedMember (Owner Combat EtgMultiplayerPlugin) StatsBytes
    foreach ($name in 'CoinAttractSwitchMargin','CoinAttractDwellSeconds','CoinAttractHostLeaseSeconds',
            'CoinAttractCloseLockDistSq','CoinAttractPoseFreshSeconds','CoinAttractMaxCandidates','CoinAttractLogLimit',
            'CoinAttractTickBudget','CoinAttractCacheLimit','CoinAttractCandidate','CoinAttractNearer','PickCoinAttractTarget',
            'coinAttractScratch','CoinAttractSnapshotFrameCore','coinAttractSnapshot','CoinAttractLocalState',
            'coinAttractLocalState','coinAttractErrors','ReleaseHostCoinAttract','CoinAttractPostfix') { OwnedMember $attract $name }
)
$fixture = @'
    static void Check(bool ok,string name) { if (!ok) throw new Exception(name); }
    static readonly Vector2 entry=new Vector2(143.1f,136.4f);
    WorldCoin AddCoin(Vector2 live) {
        WorldCoin coin=new WorldCoin { coinId=2066, sourceEventId=2066, amount=5, pickupObjectId=1,
            phase=CoinPhaseGrounded, floor=8, position=entry, cachedMover=new PickupMover(),
            pickup=new CurrencyPickup { position=live } };
        Check(currencyState.coinTerminals.MarkGrounded(coin.coinId,0),"register");
        coin.revision=currencyState.coinTerminals.RevisionOf(coin.coinId);
        currencyState.worldCoins.Add(coin.coinId,coin);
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
    static void Sample(int attempt,int slot,float x,float y,float distance,float reported,float age,Vector2? registered=null) {
        Time.unscaledTime=100;
        Vector2 live=new Vector2(x,y);
        Vector2 at=new Vector2(x+reported,y);
        Peer peer=At(slot,new Vector2(x+distance,y),age);
        var host=new EtgMultiplayerPlugin { hosting=true };
        var client=new EtgMultiplayerPlugin { mySlot=slot };
        host.remotePlayers[slot]=peer;
        client.remotePlayers[0]=At(0,entry,0);
        var coin=host.AddCoin(live);
        coin.position=registered ?? entry;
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
        Check(coin.attractSlot==-1 && host.applied==0 && host.currencyState.incomeLedger.CommitSeq==0,"no credit or lock");
        if (attempt%2==0) client.HandleCoinSpawn(host.sent[1]);
        client.HandleCoinResult(host.sent[0]);
        if (attempt%2!=0 && attempt!=1) client.HandleCoinSpawn(host.sent[1]);
        Time.unscaledTime+=0.7f;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        Check(host.sent.Count==3,"budgeted repair replay");
        if (attempt==1) client.HandleCoinSpawn(host.sent[2]); // First correction lost.
        Check(Vector2.Distance(view.pickup.transform.position,live)<0.01f,"wrong replica position");
        Check(!view.pickup.PreventPickup && client.currencyState.clientClaims.Count==0,"latch release");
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
            Check(host.currencyState.coinClaimDuplicatesAnswered==1,"receipt replay");
        }
        Check(host.applied==1 && host.currencyState.incomeLedger.TotalCommitted==5 &&
              host.currencyState.incomeLedger.CommitSeq==1 && host.currencyState.coinTerminals.CollectedCount==1 &&
              host.currencyState.worldCoins.Count==0,"expected one +5 commit and one terminal");
        Check(host.sent.FindAll(delegate(byte[] b){return b[4]==MsgCoinGrant;}).Count==1,"grant count");
    }
    static void CenteredMagnet(bool enabled, bool personal) {
        Time.unscaledTime=100;
        var host=new EtgMultiplayerPlugin { hosting=true };
        var coin=host.AddCoin(entry);
        coin.cachedMover.enabled=enabled;
        if (personal) coin.personalOwnerSlot=0;
        var peer=At(1,new Vector2(entry.x-9.6f,entry.y),.01f);
        host.remotePlayers[1]=peer;
        host.playerVitals[1]=new PlayerVitals { hitboxOffset=new Vector2(1.1f,0f) };
        var center=peer.lastPos+host.playerVitals[1].hitboxOffset;
        var packet=host.BuildCoinClaim(coin.coinId,CoinClaimIdNamespace.Compose(1,1),center);
        host.HandleCoinClaim(packet,peer);
        if (enabled && !personal)
            Check(host.applied==1 && host.currencyState.incomeLedger.TotalCommitted==5,"valid center inside 9 rejected");
        else
            Check(host.sent[0][14]==CoinClaimOutcome.Rejected && host.applied==0 &&
                  host.currencyState.worldCoins.ContainsKey(coin.coinId),"personal or disabled mover used magnet range");
    }
    static void HitboxRange() {
        // Synthetic offsets: the logs give the two distances but not the player's direction or hitbox.
        Time.unscaledTime=100;
        var host=new EtgMultiplayerPlugin { hosting=true };
        var client=new EtgMultiplayerPlugin { mySlot=1 };
        var live=new Vector2(120.1f,31.9f);
        var coin=host.AddCoin(live);
        coin.position=new Vector2(81.2f,28.8f);
        var view=client.AddCoin(live);
        var peer=At(1,new Vector2(live.x+8.5f,live.y-.6f),.01f);
        host.remotePlayers[1]=peer;
        host.playerVitals[1]=new PlayerVitals { hitboxOffset=new Vector2(1.1f,.6f) };
        Move(host,coin);
        Vector2 velocity=coin.cachedMover.specRigidbody.Velocity;
        Check(velocity.x>0 && Math.Abs(velocity.y)<.001f,"magnet must aim at the remote hitbox center");

        // Origin inside 9, center outside: even a claimed touch at the live coin cannot pay.
        var player=new PlayerController { CenterPosition=live };
        client.BeginLocalCoinClaim(view,player);
        host.HandleCoinClaim(client.sent[0],peer);
        Check(host.sent[0][14]==CoinClaimOutcome.Rejected && host.applied==0,"origin-only magnet admission");
        client.HandleCoinResult(host.sent[0]);
        client.HandleCoinSpawn(host.sent[1]);
        Check(!view.pickup.PreventPickup && client.currencyState.clientClaims.Count==0,"retry latch");

        // Origin 9.6 away, center 8.5 away. The previous receipt must stay rejected.
        Time.unscaledTime+=1.1f;
        peer.lastPos=peer.netPos=new Vector2(live.x-9.6f,live.y-.6f);
        peer.poseUpdatedAt=Time.unscaledTime-.01f;
        player.CenterPosition=peer.lastPos+host.playerVitals[1].hitboxOffset;
        host.HandleCoinClaim(client.sent[0],peer);
        Check(host.sent[2][14]==CoinClaimOutcome.Rejected && host.applied==0,"replayed refusal changed");
        client.BeginLocalCoinClaim(view,player);
        Check(client.sent.Count==2,"corrected touch did not open a new claim");
        host.HandleCoinClaim(client.sent[1],peer);
        host.HandleCoinClaim(client.sent[1],peer);
        Check(host.applied==1 && host.currencyState.incomeLedger.TotalCommitted==5 &&
              host.currencyState.coinTerminals.CollectedCount==1 && host.currencyState.coinClaimDuplicatesAnswered==2,
              "center within magnet radius must settle once");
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
        Check(!coin.remoteAttractReleased && client.currencyState.clientClaims.Count==0 && !view.pickup.PreventPickup,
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
        Check(host.applied==1 && host.currencyState.incomeLedger.TotalCommitted==5,"retry did not settle once");
    }
    // Production baseline builder, prepare/install and live-row reconciliation.
    void InstallOne(byte[] snapshot,uint frontier) {
        uint cut=BitConverter.ToUInt32(snapshot,38);
        Check(BitConverter.ToUInt16(snapshot,42)==0 && BitConverter.ToUInt16(snapshot,44)==1,
            "expected one live row and no terminal prefix");
        coinSnapshotApplying=true; coinSnapshotRevisionBoundary=frontier;
        CoinTerminalLedger prepared;
        Check(TryPrepareBaselineCoinState(snapshot,44,0,46,1,cut,out prepared),"prepare snapshot");
        currencyState.coinTerminals.InstallPreparedBaseline(prepared);
        Check(ApplyLiveCoinBaseline(snapshot,46,1,new CurrencyPickup[1]),"apply snapshot");
        currencyState.coinTerminals.CompactBehindCut(cut);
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
        client.currencyState.coinIdByObject.Add(view.pickup.GetInstanceID(),view.coinId);
        byte[] delayed=host.BuildCoinBaseline();
        uint frontier=coin.revision;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        client.HandleCoinSpawn(host.sent[0]);
        client.OnNativeMetaPickup(view.pickup,GameManager.Instance.PrimaryPlayer);
        Check(coin.revision>frontier && client.currencyState.coinTerminals.RevisionOf(coin.coinId)==coin.revision &&
            client.currencyState.localCollectedMetaCoins.Contains(coin.coinId) && !client.currencyState.worldCoins.ContainsKey(coin.coinId),
            "meta pickup must remove only the display after the newer spawn");
        client.InstallOne(delayed,frontier); // RequestIncomeBaseline throws on a rejected install.
        byte state; uint revision;
        Check(client.currencyState.coinTerminals.TryGet(coin.coinId,out state,out revision) &&
            state==CoinTerminalState.Grounded && revision==coin.revision,"delayed meta revision regressed");
        // A subsequent snapshot must still advance the hidden row if its resend was lost.
        Time.unscaledTime+=.7f;
        host.ResendGroundedCoinSpawns(Time.unscaledTime);
        client.InstallOne(host.BuildCoinBaseline(),coin.revision);
        client.HandleCoinSpawn(host.sent[0]);
        Check(coin.revision>revision && client.currencyState.coinTerminals.RevisionOf(coin.coinId)==coin.revision &&
            client.currencyState.coinIncomeProgress.CoinTerminalCapacityHolds==0 && client.currencyState.worldCoins.Count==0 && client.sent.Count==0,
            "suppressed meta row stalled or reappeared");
        Check(client.currencyState.metaCoinsCollectedNative==1 && client.applied==0 && host.applied==0 &&
            client.currencyState.incomeLedger.TotalCommitted==0 && host.currencyState.incomeLedger.TotalCommitted==0,
            "meta replay duplicated pickup or credited team income");
    }
    static void OrderedPoses() {
        Time.unscaledTime=200;
        var host=new EtgMultiplayerPlugin { hosting=true };
        var client=new EtgMultiplayerPlugin();
        var coin=host.AddCoin(entry);
        var view=client.AddCoin(entry);
        byte[] original=host.BuildCoinSpawn(coin);
        Check(host.currencyState.coinTerminals.MarkTerminal(99,CoinTerminalState.Expired,0),"cut setup");
        uint cut=host.currencyState.coinTerminals.RevisionOf(99);
        host.currencyState.coinTerminals.CompactBehindCut(cut);
        client.InstallOne(host.BuildCoinBaseline(),cut);
        Check(view.revision<cut && client.currencyState.coinTerminals.CutRevision==cut &&
            ReferenceEquals(client.currencyState.worldCoins[2066],view),"baseline did not retain coin");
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
            view.revision==coin.revision && client.currencyState.coinTerminals.RevisionOf(2066)==view.revision &&
            host.currencyState.coinTerminals.RevisionOf(2066)==coin.revision,"older pose won");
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
        Check(host.applied==1 && host.currencyState.incomeLedger.TotalCommitted==5 && host.currencyState.coinTerminals.CollectedCount==1
            && coin.revision>view.revision && client.currencyState.coinTerminals.InstallTerminal(2066,
                CoinTerminalState.Collected,coin.revision),"terminal did not supersede pose");
        client.DestroyCoinReplica(2066);
        client.HandleCoinSpawn(host.sent[4]);
        client.currencyState.coinTerminals.CompactBehindCut(coin.revision);
        client.HandleCoinSpawn(host.sent[4]);
        Check(client.currencyState.worldCoins.Count==0 && client.applied==0,"late pose revived or credited coin");
    }
    void CheckSweep(int expected, int expectedSkips) {
        int skipped=0;
        int actual=CurrencyClaims.SweepFloorCoins(new CurrencyClaimPort(this),8,new List<WorldCoin>(),ref skipped);
        Check(actual==expected && skipped==expectedSkips,"sweep expected "+expected+"/"+expectedSkips+" got "+actual+"/"+skipped);
    }
    static void SweepCredits() {
        var team=new EtgMultiplayerPlugin { hosting=true };
        team.AddCoin(entry);
        team.CheckSweep(5,0);
        var duplicate=new WorldCoin { coinId=2067,sourceEventId=2066,amount=5,phase=CoinPhaseGrounded,floor=8 };
        team.currencyState.worldCoins.Add(2067,duplicate);
        team.CheckSweep(0,0);
        Check(team.currencyState.coinTerminals.IsTerminal(2067) && team.currencyState.incomeLedger.TotalCommitted==5 && team.applied==1,"paid origin retired without new grant");
        team.failFlight=true;
        team.currencyState.worldCoins.Add(2068,new WorldCoin { coinId=2068,sourceEventId=2066,amount=5,phase=CoinPhaseGrounded,floor=8 });
        team.CheckSweep(0,1);
        Check(team.currencyState.worldCoins.ContainsKey(2068) && team.applied==1,"interrupted duplicate removal not reported as finished");
        var fault=new EtgMultiplayerPlugin { hosting=true, failBroadcast=true };
        fault.AddCoin(entry);
        fault.CheckSweep(5,0);
        fault.CheckSweep(0,0);
        Check(fault.currencyState.incomeLedger.TotalCommitted==5 && fault.applied==1 && fault.sent.Count==0,"post-commit broadcast failure");
        var history=new EtgMultiplayerPlugin { hosting=true };
        for(uint id=1;id<=IncomeLedger.SourceHistoryCapacity;id++) {
            IncomeCommit prior;
            Check(history.currencyState.incomeLedger.TryCommit(1,id,0,new CoinOrigin(id+10000,0),1,out prior),"seed income history");
        }
        history.AddCoin(entry);
        history.CheckSweep(0,1);
        Check(history.currencyState.incomeLedger.HistoryHolds==1 && history.applied==0 && history.currencyState.worldCoins.Count==1,"unpaid history hold");
        var full=new EtgMultiplayerPlugin { hosting=true };
        for (uint id=1;id<=CoinTerminalLedger.Capacity;id++)
            Check(full.currencyState.coinTerminals.MarkGrounded(id,0),"fill terminal ledger");
        var held=new WorldCoin { coinId=9000,sourceEventId=9000,amount=5,phase=CoinPhaseGrounded,floor=8 };
        full.currencyState.worldCoins.Add(held.coinId,held);
        full.CheckSweep(0,1);
        held.personalOwnerSlot=0;
        full.CheckSweep(0,1);
        Check(full.currencyState.coinIncomeProgress.CoinTerminalCapacityHolds==2 && full.currencyState.worldCoins.Count==1 && full.applied==0,"held coins not recovered");
        var local=new EtgMultiplayerPlugin { hosting=true };
        var coin=local.AddCoin(entry); coin.personalOwnerSlot=0; coin.amount=10001;
        var player=GameManager.Instance.PrimaryPlayer;
        int before=player.carriedConsumables.Currency;
        local.CheckSweep(10000,0);
        Check(player.carriedConsumables.Currency==before+10000,"report clamped wallet credit");
        var deferred=new EtgMultiplayerPlugin { hosting=true };
        deferred.AddCoin(entry).personalOwnerSlot=0;
        GameManager.Instance.PrimaryPlayer=null;
        deferred.CheckSweep(5,0);
        GameManager.Instance.PrimaryPlayer=player;
        Check(deferred.currencyState.coinIncomeProgress.HostDeferredPersonalCurrency==5,"deferred local credit");
        var missing=new EtgMultiplayerPlugin { hosting=true };
        missing.AddCoin(entry).personalOwnerSlot=2;
        missing.CheckSweep(0,1);
        Check(missing.currencyState.pendingPersonalCoinCredits.Count==0 && missing.currencyState.personalCoinsReturned==0,"unknown recipient not credited");
        var remote=new EtgMultiplayerPlugin { hosting=true };
        var returned=remote.AddCoin(entry); returned.personalOwnerSlot=2; returned.announcedBy=Guid.NewGuid();
        remote.CheckSweep(5,0);
        remote.CheckSweep(0,0);
        Check(remote.currencyState.pendingPersonalCoinCredits[2066].amount==5 && remote.sent.Count==0 && remote.currencyState.personalCoinsReturned==1,"known absent recipient registered once, not delivered");
        var online=new EtgMultiplayerPlugin { hosting=true };
        online.remotePlayers[2]=new Peer { assignedSlot=2 };
        online.peers.Add(online.remotePlayers[2].handle,online.remotePlayers[2]);
        online.AddCoin(entry).personalOwnerSlot=2;
        online.CheckSweep(5,0);
        var pending=online.currencyState.pendingPersonalCoinCredits[2066];
        Check(online.sent.Count==1 && pending.packet==online.sent[0] && pending.attempts==1 && pending.amount==5
            && pending.ownerParticipantId==online.remotePlayers[2].participantId,"online credit sent and pending acknowledgement");
    }
    public static int Main() {
        try {
            SweepCredits();
            Console.WriteLine("PASS sweep credits: team, duplicate, capacity, personal clamp, deferral and pending recipient");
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
            Sample(1,1,120.1f,31.9f,9.6f,8.5f,.01f,new Vector2(81.2f,28.8f));
            Sample(1,1,134.1f,100.2f,12f,11.3f,.02f,new Vector2(141f,110.3f));
            Sample(1,1,174.7f,179.8f,62.5f,62.7f,.01f,new Vector2(182f,180.1f));
            Console.WriteLine("PASS no offset: reject 9.6, 12.0 and 62.5; lost correction replay and next touch");
            CenteredMagnet(true,false);
            CenteredMagnet(false,false);
            CenteredMagnet(true,true);
            HitboxRange();
            Console.WriteLine("PASS synchronized center for attraction and range; duplicate refusal and grant");
            TransientRefusal();
            Console.WriteLine("PASS transient refusal: no stale snap; native magnet and next touch recover after 1s");
            DelayedMetaBaseline();
            Console.WriteLine("PASS delayed meta baseline: hidden grounded revision retained, no retry or extra credit");
            OrderedPoses();
            Console.WriteLine("PASS retained cut survivor, delayed poses and snapshots, terminal and post-cut replay");
            Lag(false); Lag(true); Ineligible(false); Ineligible(true);
            Console.WriteLine("PASS host close lock + room freeze released by 2.5s; floor/down checks; wire 255");
            return 0;
        } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
} }
'@
$standalone = @(
    $claimBody
    Project-Type $durability @('CommitContentHash')
    Project-Type (Owner CurrencyPacketAdapters CoinPacketBodyCodec) @('SelectPose','Spawn','Claim','Grant')
    Project-Type $view ($viewRoutes + @('IsPersonalCoinExpired','TryExpireWorldCoin','RetireCoinView')) 'private static void CreateCoinReplica(Port port, WorldCoin coin, CurrencyPickup template) { throw new Exception("unexpected new replica"); }'
    (Owner PersonalCoinRules PersonalCoinPitfallRespawnState).ToString()
    (Owner PersonalCoinRules PersonalCoinPitfallRespawnScope).ToString()
    $contract = Project-Type (OwnedMember $baseline IPort -Node) $baselinePortMembers
    Project-Type $baseline $baselineRoutes $contract
    Project-Type (Owner CoinNamespace CoinNamespaceInstallCore) @('coinNamespace','installingCoinNamespace',
        'replacingCoinNamespace','Active','IsReplacing','CommitPreparedHostRollover','BeginClientInstall','NeedsReplacement',
        'ApplyPreparedClientNamespace','EndCoinStateInstall','EndClientInstall','ResetIncome')
    Project-Type (Owner CurrencyState EtgMultiplayerCurrencyState) @('coinRegistration','nextCoinId','nextCoinClaimId',
        'coinIncomeProgress','liveBaselineCoins','liveBaselineInstalls','coinSpawnResendAt','localCollectedMetaCoins',
        'coinIdByObject','pendingCoinExpirations','personalSpawnedCoinIds','rejectedCoinObjects',
        'metaCoinsCollectedNative','coinSpawnResendIds','worldCoins','clientClaims','coinTerminals',
        'coinClaims','incomeLedger','coinFlights','coinClaimDuplicatesAnswered','coinClaimsReceived','coinClaimStalePoseAccepts',
        'coinCollectRejects','coinClaimLateAccepts','metaCoinClaimsServed','coinClaimRejects','coinClaimTerminalRejects',
        'coinClaimGoneRejects','coinTerminalStaleRejects','coinSpawnResends','coinClaimMismatched','pendingPersonalCoinCredits','personalCoinsReturned')
    (Owner IncomeBaselineGateCore EtgMultiplayerCurrencyState).ToString()
    foreach ($name in 'CoinRegistrationCore','CoinIncomeProgressCore','CoinAnnounceRingRules') { (Owner $name $name).ToString() }
    Project-Type (Owner PersonalCoinRules PersonalCoinRules) @('SequenceMask','ShouldAttractToRemote','BuildPacket','WriteUInt16','WriteUInt32','PacketSize','SubTypeCredit','MsgCoinPersonalCredit') 'public static float ResolveLifespanSeconds(float cached) { throw new Exception("personal spawn"); }'
    Project-Type (Owner MetaCoinRules MetaCoinRules) @('ShouldAllowHostSpawnResend','ShouldSuppressClientMetaReplica')
)
$fixture += "`nnamespace EtgMultiplayer {`n" + ($standalone -join "`n") + "`n}`n"
$fixture += [Environment]::NewLine + [IO.File]::ReadAllText((Join-Path $root 'src/Networking/CoinWire.cs'))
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
