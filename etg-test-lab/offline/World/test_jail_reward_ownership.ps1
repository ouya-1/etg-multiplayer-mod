#requires -Version 7.0
param([string]$SourceRoot = (Join-Path $PSScriptRoot '../../..'))
$ErrorActionPreference = 'Stop'
. (Join-Path $SourceRoot 'tools/test_input_index.ps1')
$files = 'World/EtgMultiplayerEnvironmentNativeHooks.cs','World/EtgMultiplayerRoomAdmission.cs',
    'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs','Gameplay/ItemsAndOther/UI/EtgMultiplayerMinimapDockDrop.cs'
$index = New-TestInputIndex -SourceFiles @($files | ForEach-Object { Join-Path $SourceRoot "src/$_" })
$names = 'BabyDragunFeedPrefix','GiveBabyDragunReward','SpawnBabyDragunReward','IsLivingLocalRoomOccupant',
    'CommitDirectHostPickup','DropInfoName','StripDropInfoCloneSuffix'
$methods = foreach ($tree in $index.Compilation.SyntaxTrees) {
    $tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -in $names
    } | ForEach-Object ToString
}
$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
public class EtgMultiplayerPlugin {
    public class Component { public int GetInstanceID() { return 1; } }
    public class RoomHandler {}
    public class Vector2 {}
    public class BabyDragunJailController : Component {
        public int m_itemsEaten = 3, RequiredItems = 4;
        public RoomHandler m_room = new RoomHandler();
        public BabyDragunJailController CagedBabyDragun { get { return this; } }
        public Vector2 WorldCenter = new Vector2();
    }
    class PickupObject : Component {
        public int PickupObjectId = 735;
        public string name = "BabyDragunItem", EncounterNameOrDisplayName = "ITEMS_STRING_NOT_FOUND";
    }
    class PlayerOrbitalItem : PickupObject {}
    class KeyBulletPickup : PickupObject {}
    class GameObject {
        public PickupObject item = new PlayerOrbitalItem();
        public TItem GetComponent<TItem>() where TItem:class { return item as TItem; }
    }
    class PickupState {
        public int flags = 1, pickupId = 735;
        public PickupState CopyForAcquisition() { return new PickupState {flags=0, pickupId=pickupId}; }
    }
    class NetPickup { public Guid owner; public PickupState state = new PickupState(); }
    class PickupOutcome {
        public Guid winner; public PickupState state; public byte slot; public byte[] packet;
        public HashSet<Guid> beneficiaries = new HashSet<Guid>();
    }
    class Peer { public Guid participantId = Guid.NewGuid(); public RoomHandler room; }
    class PlayerController {
        public RoomHandler CurrentRoom; public bool IsGhost = false, IsDead = false;
        public PlayerController healthHaver { get { return this; } }
        public int grants;
    }
    class GameManager { public static GameManager Instance = new GameManager(); public PlayerController PrimaryPlayer; }
    static class LootEngine {
        public static void GivePrefabToPlayer(GameObject prefab, PlayerController player) { player.grants++; }
    }
    static EtgMultiplayerPlugin Instance;
    EtgMultiplayerPlugin environmentState { get { return this; } }
    EtgMultiplayerPlugin pickupGrantAndIdentity { get { return this; } }
    readonly Dictionary<int,Guid?> hostBabyDragunFeeder = new Dictionary<int,Guid?>();
    readonly Dictionary<int,NetPickup> netPickupsByObject = new Dictionary<int,NetPickup>();
    readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
    bool IsClient, localDowned, sessionStarted = true, capacity = true;
    uint sessionEpoch = 1; int hostFloorCounter = 4, sent, publicDrops;
    const byte MaxPeers = 3, MsgPickupRemove = 1;
    Guid participantId = Guid.NewGuid();
    PickupOutcome receipt;
    IEnumerator pending;
    static string MenuText(string english, string chinese) { return english; }
    void StartCoroutine(IEnumerator body) { if (body.MoveNext()) pending = body; }
    bool HasHostPickupCapacity() { return capacity; }
    RoomHandler ResolveRemoteRoom(Peer peer) { return peer.room; }
    Guid ParticipantForSlot(int slot) { return remotePlayers[slot].participantId; }
    PickupState CapturePickupState(PickupObject item) { return new PickupState {pickupId=item.PickupObjectId}; }
    NetPickup CreateOwnedSharedPickup(int id, PickupState state, Vector2 pos, Guid owner) { return new NetPickup {owner=owner,state=state}; }
    void PublishPickupDefinition(NetPickup drop) { Check(drop.owner==Guid.Empty && drop.state.pickupId==735,"public identity"); publicDrops++; }
    int TakePickupNetId() { return 23; }
    byte[] BuildPickupMessage(byte op, int id, PickupState state, Vector2 pos, Guid winner, byte slot) { return new byte[1]; }
    bool IsOrdinarySharedKey(PickupObject item) { return item is KeyBulletPickup; }
    bool CreditSharedKeyPickup(int id, KeyBulletPickup item) { throw new Exception("not a key"); }
    void RecordHostPickupOutcome(int id, PickupOutcome outcome) { receipt=outcome; }
    void RecordHostPickupCommittedBossRush(byte slot, PickupState state) {}
    void BroadcastPickupOutcome(PickupOutcome outcome) { sent++; }
    void LogBoth(string line) {}
    __METHODS__
    static void Check(bool condition, string reason) { if (!condition) throw new Exception(reason); }
    void Run(string scenario) {
        Instance = this;
        var jail = new BabyDragunJailController();
        var host = GameManager.Instance.PrimaryPlayer = new PlayerController {CurrentRoom=jail.m_room};
        var remote = remotePlayers[2] = new Peer {room=jail.m_room};
        var meal = new PickupObject {PickupObjectId=565};
        var prefab = new GameObject();
        netPickupsByObject[1] = new NetPickup {owner=remote.participantId};
        if (scenario=="host") netPickupsByObject[1].owner=participantId;
        if (scenario=="unknown") netPickupsByObject[1].state.flags=0;
        if (scenario=="client") IsClient=true;
        BabyDragunFeedPrefix(jail,meal);
        GiveBabyDragunReward(prefab,host,jail);
        Check(sent+host.grants+publicDrops==0,"early");
        jail.m_itemsEaten++;
        if (scenario=="changed seat") { remotePlayers[2]=new Peer {room=jail.m_room}; remotePlayers[1]=remote; }
        if (scenario=="host fallback" || scenario=="empty") remote.room=null;
        if (scenario=="empty" || scenario=="unknown") localDowned=true;
        if (scenario=="wait" || scenario=="floor") capacity=false;
        GiveBabyDragunReward(prefab,host,jail);
        BabyDragunFeedPrefix(jail,meal);
        GiveBabyDragunReward(prefab,host,jail);
        if (!capacity) {
            Check(pending!=null && sent+host.grants+publicDrops==0,"capacity");
            if (scenario=="floor") hostFloorCounter++;
            capacity=true;
            Check(!pending.MoveNext(),"retry");
        }
        if (scenario=="client" || scenario=="floor") Check(sent+host.grants+publicDrops==0,scenario);
        else if (scenario=="host" || scenario=="host fallback") Check(host.grants==1 && sent+publicDrops==0,scenario);
        else if (scenario=="empty") Check(publicDrops==1 && sent+host.grants==0,scenario);
        else Check(host.grants+publicDrops==0 && sent==1 && receipt.winner==remote.participantId
            && receipt.slot==(scenario=="changed seat" ? 1 : 2) && receipt.state.pickupId==735
            && receipt.beneficiaries.SetEquals(new[]{remote.participantId}),scenario);
    }
    public static void Test() {
        foreach (string scenario in new[]{"feeder","changed seat","host","host fallback","unknown","empty","client","wait","floor"})
            new EtgMultiplayerPlugin().Run(scenario);
        Check(DropInfoName(new PlayerOrbitalItem())=="Baby Dragun", "missing text");
        Check(DropInfoName(new PlayerOrbitalItem {PickupObjectId=631, EncounterNameOrDisplayName="Holey Grail"})=="Holey Grail", "grail");
    }
}
'@
Add-Type -TypeDefinition $fixture.Replace('__METHODS__', ($methods -join "`n"))
[EtgMultiplayerPlugin]::Test()
'PASS jail reward: 9 ownership/lifetime scenarios, 735/631 names'
