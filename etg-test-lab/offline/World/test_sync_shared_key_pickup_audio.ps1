# Compile and execute production pickup paths in memory; Unity and Wwise are test doubles.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
function Resolve-Source([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $src, found $($found.Count)" }
    $found[0].FullName
}
$pickups = [IO.File]::ReadAllText((Resolve-Source 'EtgMultiplayerPickups.cs'))
$keys = [IO.File]::ReadAllText((Resolve-Source 'EtgMultiplayerSharedKeys.cs'))
$core = [IO.File]::ReadAllText((Resolve-Source 'EtgMultiplayerSharedKeysCore.cs'))
function Method([string]$source, [string]$name) {
    $pattern = '(?ms)^        (?:private|public)(?: static)? \w+ ' + [regex]::Escape($name) + '\(.*?^        \}'
    $found = [regex]::Matches($source, $pattern)
    if ($found.Count -ne 1) { throw "Expected one production method $name, found $($found.Count)" }
    $found[0].Value
}
$personal = Method $pickups 'CompleteNpcPersonalKey'
if ([regex]::Matches($personal, '\bPlaySharedGroundKeyPickupChime\(').Count -ne 1 -or
    [regex]::Matches($pickups.Replace($personal,''), '\bPlaySharedGroundKeyPickupChime\(').Count -ne 2 -or
    [regex]::Matches($keys, '\bPlaySharedGroundKeyPickupChime\(').Count -ne 1) {
    throw 'Expected one chime on personal confirmation and the two shared ground-pickup sites.'
}
$unit = [IO.File]::ReadAllText((Resolve-Source 'EtgMultiplayerPickupOutcomeCapacityGateCore.cs'))
$identity = [IO.File]::ReadAllText((Resolve-Source 'EtgMultiplayerPickupGrantAndIdentityCore.cs'))
$gate = [regex]::Matches($unit, '(?ms)^    internal sealed class PickupOutcomeCapacityGateCore\s*\{.*?^    \}')
if ($gate.Count -ne 1) { throw 'Expected exactly one production capacity gate' }
$pedestals = [IO.File]::ReadAllText((Resolve-Source 'EtgMultiplayerPedestal.cs'))
$ratRooms = [IO.File]::ReadAllText((Resolve-Source 'EtgMultiplayerRatBossRooms.cs'))
$production = @(
    Method $ratRooms 'TickRatBossRooms'
    Method $pedestals 'RegisterRatKeyPedestals'
    [regex]::Match($pedestals, '(?m)^        private const byte RatKeyPedestal = .*;').Value
    foreach ($name in 'NetworkPedestalInteract','CreatePedestalPickup','IsPedestalPickupChimeCandidate') {
        (Method $pedestals $name).Replace('public static bool','private static bool').Replace('EtgMultiplayerPlugin plugin','SharedGroundKeyChimeFixture plugin')
    }
    foreach ($name in 'CommitHostPickup', 'CommitDirectHostPickup', 'FinishClientPickupOutcome', 'HandlePickupReject', 'RememberSharedKeyChimeClaim',
        'RecordHostPickupOutcome', 'BroadcastPickupOutcome',
        'IsCurrentSharedKeyChimeClaim', 'ClearDeferredPickupOutcomes', 'AcknowledgeDurablePickupGrants') { Method $pickups $name }
    foreach ($name in 'IsOrdinarySharedKey', 'OrdinarySharedKey', 'NoteSharedKeyCollected',
        'PlaySharedGroundKeyPickupChime', 'CreditSharedKeyPickup', 'ApplySharedKeyMirror') { Method $keys $name }
) -join [Environment]::NewLine
$source = @"
using System;
using System.Collections.Generic;
using EtgMultiplayer;
$unit
$($identity.Substring($identity.IndexOf('namespace EtgMultiplayer')))
public sealed class SharedGroundKeyChimeFixture
{
    const byte MaxPeers = 3, MsgPickupRemove = 1;
    const int NpcJailKeyId = 392;
    const float PeerTimeout = 5;
    struct PeerHandle { public int id; }
    struct Vector2 {
        public float x,y;
        public static bool operator ==(Vector2 a,Vector2 b) { return a.x==b.x && a.y==b.y; }
        public static bool operator !=(Vector2 a,Vector2 b) { return !(a==b); }
        public override bool Equals(object b) { return b is Vector2 && this==(Vector2)b; }
        public override int GetHashCode() { return x.GetHashCode(); }
    }
    RewardPedestal[] ratRewardPedestals;
    sealed class Health { public bool IsDead = false; }
    sealed class ItemDisplay { public GameObject gameObject = new GameObject(); }
    sealed class RewardPedestal {
        public bool pickedUp;
        public PickupObject contents;
        public RewardPedestal transform { get { return this; } }
        public Vector2 position;
        public ItemDisplay m_itemDisplaySprite = new ItemDisplay();
        public void DoMimicTransformation(PickupObject item) { throw new Exception(); }
    }
    static class RatBossRoomWire { public const int FlagMechDestroyed = 1; }
    sealed class RatRooms {
        public int ratBossRoomFlags = 1, clientRatBossRoomFlags = 1, ratBossRoomSequence = 1;
        public float ratBossRoomPublishTimer = 1;
        public RatRooms clientRewardRoomController { get { return this; } }
        public RewardPedestal[] m_pedestals;
    }
    readonly RatRooms ratRoomCacheState = new RatRooms(), ratBossRoomsState = new RatRooms();
    readonly Dictionary<RewardPedestal, NetPickup> pedestalPickups = new Dictionary<RewardPedestal, NetPickup>();
    static SharedGroundKeyChimeFixture Instance;
    bool hosting { get { return !IsClient; } }
    bool sessionStarted = true;
    bool EnvironmentSceneReady() { return true; }
    void ResolveClientRatBossRooms() {}
    void ApplyClientRatBossRoomState() {}
    void RetryClientRatMouseTraps(float now) {}
    void UpdateClientMechCamera() {}
    void CheckHostRatPhaseTwoRemotePitfall() {}
    void PublishRatBossRoomState() {}
    static bool IsFinite(float f) { return true; }
    bool IsNetworkBossPedestal(RewardPedestal view) { return false; }
    bool PedestalClaimInReach(int slot,NetPickup entry) { return true; }
    int requested;
    void SendPickupClaim(NetPickup entry) { requested = entry.netId; }
    static void PlayPedestalPickupChime(PlayerController player) { throw new Exception(); }
    sealed class Peer { public int assignedSlot = 1; public float lastRx = 0; public Guid participantId = Guid.Empty; }
    sealed class GameObject { public bool active = true; public void SetActive(bool value) { active = value; } }
    sealed class PlayerConsumables { public int KeyBullets = 1; }
    sealed class PlayerController {
        public Health healthHaver = new Health();
        public bool IsGhost = false, IsInputOverridden = false;
        public GameObject gameObject = new GameObject();
        public PlayerConsumables carriedConsumables = new PlayerConsumables();
        public bool HasGottenKeyThisRun;
    }
    sealed class GameManager {
        public static GameManager Instance;
        public static bool HasInstance { get { return Instance != null; } }
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    sealed class GameUIRoot {
        public static readonly GameUIRoot Instance = new GameUIRoot();
        public static bool HasInstance { get { return true; } }
    }
    static class AkSoundEngine {
        public static int Count;
        public static string Name;
        public static GameObject Emitter;
        public static Func<bool> Allowed;
        public static bool TooEarly;
        public static uint PostEvent(string name, GameObject emitter) {
            if (Allowed != null && !Allowed()) TooEarly = true;
            Count++; Name = name; Emitter = emitter;
            return 1;
        }
        public static void Clear() { Count = 0; Name = null; Emitter = null; Allowed = null; TooEarly = false; }
    }
    interface IPlayerInteractable {}
    static class RoomHandler {
        public static List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
    }
    class PickupObject { public int PickupObjectId; }
    sealed class KeyBulletPickup : PickupObject { public int numberKeyBullets = 1; public bool IsRatKey; }
    sealed class PickupState {
        public bool pedestalMimic = false;
        public int pickupId; public int kind = 4; public float[] extra = new float[1];
        public PickupState CopyForAcquisition() { return (PickupState)MemberwiseClone(); }
    }
    struct SharedKeyChimeClaim {
        public PlayerController collector;
        public int scene, floor;
        public uint epoch, binding;
    }
    static class Time { public static float unscaledTime = 1f; }
    sealed class ClientRecoveryJournal { public int[] grants = new[] { 1 }; }
    PeerHandle manualPeer = new PeerHandle();
    const byte MsgPickupAck = 0x5b;
    bool IsClient = true, ClientRecoveryBlocked, CheckpointLocalBlocked = false;
    uint sessionEpoch = 1, localOriginBinding = 7;
    int pickupOutcomeScene, sentAcks;
    readonly Queue<KeyValuePair<int, PickupOutcome>> deferredPickupOutcomes = new Queue<KeyValuePair<int, PickupOutcome>>();
    void QueuePickupOutcome(KeyValuePair<int, PickupOutcome> pair, float now, bool recovering) {}
    byte[] BuildPickupControl(byte code, int id) { return new byte[] { code, (byte)id }; }
    void SendRunPacket(byte[] packet, PeerHandle peer) {
        Check(packet[0] == MsgPickupAck && packet[1] == 1, "wrong durable pickup ACK");
        sentAcks++;
    }
    sealed class NetPickup {
        public byte pedestalVariant;
        public RewardPedestal pedestal;
        public Guid owner;
        public SharedKeyChimeClaim pedestalChimeClaim;
        public int netId, pickupObjectId;
        public PickupState state; public PickupObject pickup;
        public object position = null;
        public bool claimed, pendingClaim;
        public SharedKeyChimeClaim chimeClaim;
    }
    sealed class PickupOutcome {
        public PickupState state; public PickupObject localPickup; public Guid winner;
        public SharedKeyChimeClaim chimeClaim;
        public byte slot; public byte[] packet;
        public HashSet<Guid> beneficiaries = new HashSet<Guid>();
    }
    sealed class PickupAcquisition { public bool rejected = false, attempted = false; }
    static class SharedKeyPolicy {
        const int OrdinaryKeyId = 67, IronKeyId = 147, RatKeyId = 727, NpcJailKeyId = 392;
$(Method $core 'IsOrdinarySharedKeyItemId')
    }
    static class PickupObjectDatabase {
        public static bool HasInstance = true;
        public static PickupObject GetById(int id) { return Key(id); }
    }
    sealed class SharedKeyLedger {
        readonly object gate = new object();
        readonly HashSet<int> pickups = new HashSet<int>();
        public int Balance = 1, Version;
        bool CanCredit(int amount) { return amount > 0; }
        void Credit(int amount) { Balance += amount; Version++; }
$(Method $core 'TryCreditPickup')
    }
    readonly SharedKeyLedger sharedKeyLedger = new SharedKeyLedger();
    readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
    readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
    readonly Dictionary<int, Peer> participants = new Dictionary<int, Peer>();
    readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
    readonly Dictionary<PickupState, PickupAcquisition> pickupAcquisitions = new Dictionary<PickupState, PickupAcquisition>();
    readonly HashSet<int> completedPickupGrants = new HashSet<int>(), pendingRecoveryPickupAcks = new HashSet<int>();
    readonly Guid participantId = Guid.NewGuid(), remote = Guid.NewGuid();
    bool SharedKeysActive = true, sharedKeyMirrorApplying, ready = true;
    readonly PickupOutcomeCapacityGateCore pickupOutcomeCapacityGate = new PickupOutcomeCapacityGateCore();
    readonly PickupGrantAndIdentityCore pickupGrantAndIdentity = new PickupGrantAndIdentityCore();
    bool capacity = true;
    bool HasHostPickupCapacity() { return capacity; }
    PickupState CapturePickupState(PickupObject item) { return new PickupState { pickupId = item.PickupObjectId }; }
    int directRecords;
    void RecordHostPickupCommittedBossRush(byte slot, PickupState state) {
        Check(pickupOutcomes.ContainsKey(1) && pickupOutcomes[1].state == state && pickupOutcomes[1].slot == slot && !pickupOutcomeCapacityGate.IsBlocked,
            "direct result registered before boss accounting");
        directRecords++;
    }
    SharedGroundKeyChimeFixture() { pickupOutcomeCapacityGate.RememberFailedReclaim(); }
    bool localDowned = false, settlementPending = false, settlementFinalized = false;
    int sharedKeyBalance = 1, hostFloorCounter = 1, myFloor = 1, mySlot = 1, pickupOutcomeWaits, retired, native;
    long sharedKeyVersion;
    bool SharedKeyHostReady() { return ready; }
    void BroadcastSharedKeySnapshot() { ApplySharedKeyMirror(sharedKeyLedger.Balance, sharedKeyLedger.Version); }
    void DoorLog(string a, string b) {}
    void LogBoth(string log) {}
    Guid ParticipantForSlot(int slot) { return slot == 0 ? participantId : remote; }
    byte[] BuildPickupMessage(byte code, int id, PickupState state, object pos, Guid winner, byte slot) { return new byte[1]; }
    void NotifyHostPickupClaimedForRatTheft(NetPickup entry, byte slot) {}
    void ApplySpreadAmmoTeammateShare() {}
    void CommitNpcRewardPickup(PickupObject pick) {}
    void UnregisterPickup(NetPickup entry, bool keep) { retired++; }
    readonly List<Peer> recipients = new List<Peer>();
    void SendPickupOutcomePacket(byte[] bytes, Peer peer) {
        Check(pickupOutcomes.ContainsKey(1) && pickupOutcomes[1].packet == bytes && !pickupOutcomeCapacityGate.IsBlocked && (directRecords == 1 || retired == 1),
            "register, retire or account, then send");
        recipients.Add(peer);
    }
    void CommitRainbowChoice(NetPickup entry) {}
    bool LocalVitalsReady() { return true; }
    bool TryAcquireSharedPickup(PickupState state, PickupObject pick, PlayerController player) { native++; return true; }
    bool CanCollectWorldConsumable(PickupObject pick, PlayerController player) { return true; }
    void DestroyGroundPickup(PickupObject pick, string why) { retired++; }
    void MarkClientRecoveryDirty() {}
$production
    static PickupObject Key(int type) {
        if (type == 67 || type == 147 || type == 727)
            return new KeyBulletPickup { PickupObjectId = type, IsRatKey = type == 727 };
        return new PickupObject { PickupObjectId = type };
    }
    static NetPickup Entry(int id, int type) {
        return new NetPickup { netId = id, pickupObjectId = type, state = new PickupState { pickupId = type }, pickup = Key(type) };
    }
    PickupOutcome Receipt(int id, int type, byte slot, bool winner, bool view, bool didClaim = true) {
        var entry = Entry(id, type);
        if (winner && didClaim) RememberSharedKeyChimeClaim(entry, GameManager.Instance.PrimaryPlayer);
        var outcome = new PickupOutcome {
            state = entry.state, localPickup = view ? entry.pickup : null, chimeClaim = entry.chimeClaim,
            slot = slot, winner = winner ? participantId : remote
        };
        pickupOutcomes[id] = outcome;
        return outcome;
    }
    static void Check(bool pass, string name) { if (!pass) throw new InvalidOperationException(name); }
    static void Expect(int count, string name) {
        Check(AkSoundEngine.Count == count && !AkSoundEngine.TooEarly, name);
        if (count != 0) Check(AkSoundEngine.Name == "Play_OBJ_key_pickup_01"
            && ReferenceEquals(AkSoundEngine.Emitter, GameManager.Instance.PrimaryPlayer.gameObject), name + " event/emitter");
        Console.WriteLine("PASS " + name + ": " + count);
    }
    static SharedGroundKeyChimeFixture Fresh() {
        AkSoundEngine.Clear(); GameManager.Instance = new GameManager();
        return new SharedGroundKeyChimeFixture();
    }
    static void SettledAndAcked(SharedGroundKeyChimeFixture client, PickupOutcome win, string label) {
        client.FinishClientPickupOutcome(1, win);
        Check(client.completedPickupGrants.Contains(1) && client.pendingRecoveryPickupAcks.Contains(1)
            && client.native == 0, label + " must still settle shared grant");
        client.AcknowledgeDurablePickupGrants(new ClientRecoveryJournal());
        client.AcknowledgeDurablePickupGrants(new ClientRecoveryJournal());
        Check(client.sentAcks == 1 && !client.pickupOutcomes.ContainsKey(1)
            && !client.pendingRecoveryPickupAcks.Contains(1), label + " must still send one durable ACK");
        Expect(0, label + " settlement/ACK");
    }
    static RewardPedestal[] RewardRoom(SharedGroundKeyChimeFixture plugin) {
        int[] items = {78,85,224,67,600,120,565,67,727};
        var views = new RewardPedestal[items.Length];
        for(int i = 0; i < items.Length; i++)
            views[i] = new RewardPedestal { contents = Key(items[i]), position = new Vector2 { x = i, y = 1 } };
        plugin.ratRoomCacheState.m_pedestals = views;
        plugin.TickRatBossRooms(0);
        plugin.TickRatBossRooms(0);
        return views;
    }
    static void RatKeys() {
        var host = Instance = Fresh(); host.IsClient = false;
        var player = GameManager.Instance.PrimaryPlayer;
        var views = RewardRoom(host);
        Check(!NetworkPedestalInteract(views[3], player) && host.sharedKeyLedger.Balance == 2,
            "A4 host pedestal must credit shared ledger once");
        Check(host.pedestalPickups.Count == 2 && host.netPickupsById.Count == 2 && host.native == 0,
            "two authored keys, no direct prefab grant");
        Check(NetworkPedestalInteract(views[0], player) && NetworkPedestalInteract(views[8], player),
            "other rewards and personal rat keys stay native");
        var second = host.pedestalPickups[views[7]];
        var client = Instance = Fresh();
        Check(client.CreatePedestalPickup(second.netId, second.state, (Vector2)second.position, second.owner, second.pedestalVariant, null) == null,
            "early definition waits for native room");
        var remoteViews = RewardRoom(client);
        Check(remoteViews[3].pickedUp && !remoteViews[3].m_itemDisplaySprite.gameObject.active
            && !remoteViews[0].pickedUp && !remoteViews[8].pickedUp,"client waits for host availability");
        client.CreatePedestalPickup(second.netId, second.state, (Vector2)second.position, second.owner, second.pedestalVariant, null);
        Check(remoteViews[7].m_itemDisplaySprite.gameObject.active && !remoteViews[7].pickedUp
            && !NetworkPedestalInteract(remoteViews[7], GameManager.Instance.PrimaryPlayer)
            && client.requested == second.netId && client.sharedKeyLedger.Balance == 1,
            "client claims B4 by host id, leaves A4 retired and waits for mirror");
        host.CommitHostPickup(host.netPickupsById[client.requested], 1);
        host.CommitHostPickup(second, 0);
        Check(host.sharedKeyLedger.Balance == 3 && host.retired == 2,"A4/B4 have distinct receipts, duplicate suppressed");
        Console.WriteLine("PASS rat reward keys: host A4, client B4 and duplicate");
    }
    public static void Run() {
        RatKeys();
        foreach (bool direct in new[] { false, true }) {
            var host = Fresh(); host.IsClient = false;
            Guid reserved = Guid.NewGuid(), live = Guid.NewGuid();
            host.participants[1] = new Peer { participantId = reserved, lastRx = PeerTimeout };
            host.participants[2] = new Peer { assignedSlot = 0, participantId = Guid.NewGuid() };
            var online = new Peer { assignedSlot = 2, participantId = live };
            var anonymous = new Peer { assignedSlot = 3 };
            host.peers[new PeerHandle { id = 1 }] = online;
            host.peers[new PeerHandle { id = 2 }] = anonymous;
            host.peers[new PeerHandle { id = 3 }] = new Peer { participantId = Guid.NewGuid(), lastRx = PeerTimeout };
            host.peers[new PeerHandle { id = 4 }] = new Peer { participantId = Guid.NewGuid(), assignedSlot = 0 };
            var expected = new HashSet<Guid> { host.participantId, reserved, live };
            if (direct) {
                host.capacity = false;
                Check(!host.CommitDirectHostPickup(Key(67), 1, new Vector2()) && host.pickupOutcomes.Count == 0
                    && host.pickupOutcomeCapacityGate.IsBlocked && host.recipients.Count == 0, "capacity denial leaves no outcome");
                host.capacity = true;
                Check(host.CommitDirectHostPickup(Key(67), 1, new Vector2()), "direct key grant");
                expected.Add(host.remote);
            } else host.CommitHostPickup(Entry(1, 67), 1);
            Check(host.pickupOutcomes[1].beneficiaries.SetEquals(expected) && host.pickupOutcomes[1].winner == host.remote,
                "reserved, live and local identities; direct winner guaranteed independently of roster");
            Check(host.recipients.Count == 2 && host.recipients.Contains(online) && host.recipients.Contains(anonymous),
                "active recipients differ from durable beneficiaries");
            Check(host.sharedKeyLedger.Version == 1 && host.directRecords == (direct ? 1 : 0), "single credit and direct accounting");
            Expect(0, direct ? "direct grant" : "ground remote claim");
        }
        var refused = Fresh(); refused.IsClient = false; refused.ready = false;
        Check(!refused.CommitDirectHostPickup(Key(67), 1, new Vector2()) && refused.pickupOutcomes.Count == 0
            && refused.pickupOutcomeCapacityGate.IsBlocked && refused.directRecords == 0, "credit denial cannot register a direct grant");
        foreach (int type in new int[] { 67, 147 }) {
            var host = Fresh();
            var entry = Entry(1, type);
            AkSoundEngine.Allowed = delegate { return host.sharedKeyLedger.Version == 1 && entry.claimed
                && host.pickupOutcomes.ContainsKey(1) && !host.pickupOutcomeCapacityGate.IsBlocked && host.retired == 1; };
            host.CommitHostPickup(entry, 0);
            Expect(1, "host authoritative " + type);
            AkSoundEngine.Clear();
            host.CommitHostPickup(entry, 0); host.CommitHostPickup(Entry(1, type), 0);
            Expect(0, "host replay " + type);
            Check(host.sharedKeyLedger.Balance == 2 && host.native == 0, "host no second credit/native");
            var client = Fresh();
            var win = client.Receipt(1, type, 1, true, type == 67);
            AkSoundEngine.Allowed = delegate { return client.completedPickupGrants.Contains(1)
                && client.pendingRecoveryPickupAcks.Contains(1) && client.retired == 1; };
            client.FinishClientPickupOutcome(1, win);
            Expect(1, "client winner " + type);
            AkSoundEngine.Clear();
            client.FinishClientPickupOutcome(1, client.Receipt(1, type, 1, true, true));
            Expect(0, "client replay " + type);
            client.ApplySharedKeyMirror(2, 1); client.ApplySharedKeyMirror(2, 1);
            Expect(0, "repeat snapshot " + type);
            Check(client.native == 0 && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 2, "client mirror only");
        }
        var newFloor = Fresh();
        var oldFloorWin = newFloor.Receipt(1, 67, 1, true, true);
        newFloor.ClearDeferredPickupOutcomes();
        Check(oldFloorWin.localPickup == null && newFloor.pickupOutcomes.ContainsKey(1), "old ground view gone, outcome retained");
        newFloor.myFloor++;
        SettledAndAcked(newFloor, oldFloorWin, "winning old floor");
        var recovering = Fresh();
        var oldRecoveryWin = recovering.Receipt(1, 147, 1, true, true);
        recovering.ClearDeferredPickupOutcomes();
        Check(oldRecoveryWin.localPickup == null, "recovery must clear the old view");
        SettledAndAcked(recovering, oldRecoveryWin, "winning old scene after same-floor recovery");
        var rebind = Fresh();
        var oldBindingWin = rebind.Receipt(1, 147, 1, true, false);
        rebind.localOriginBinding++;
        SettledAndAcked(rebind, oldBindingWin, "winning retired recovery binding");
        var noClaim = Fresh();
        SettledAndAcked(noClaim, noClaim.Receipt(1, 67, 1, true, false, false), "winning without local claim");
        var blocked = Fresh();
        var blockedWin = blocked.Receipt(1, 67, 1, true, true);
        blocked.ClientRecoveryBlocked = true;
        SettledAndAcked(blocked, blockedWin, "winning during recovery");
        var rejected = Fresh();
        rejected.ready = false;
        rejected.CommitHostPickup(Entry(1, 67), 0);
        Check(rejected.pickupOutcomes.Count == 0 && rejected.sharedKeyLedger.Version == 0, "rejection no commit");
        Expect(0, "rejected credit");
        var deniedClient = Fresh();
        var pending = Entry(1, 147);
        pending.pendingClaim = true;
        deniedClient.netPickupsById[1] = pending;
        var rejection = new byte[40];
        Buffer.BlockCopy(BitConverter.GetBytes(1), 0, rejection, 8, 4);
        deniedClient.HandlePickupReject(rejection);
        deniedClient.HandlePickupReject(rejection);
        Check(!pending.pendingClaim && deniedClient.completedPickupGrants.Count == 0, "client rejected and not completed");
        Expect(0, "client rejection and replay");
        var remoteHost = Fresh();
        remoteHost.CommitHostPickup(Entry(1, 147), 1);
        Check(remoteHost.sharedKeyLedger.Version == 1, "remote host still credits");
        Expect(0, "host watching client pickup");
        var remoteClient = Fresh();
        remoteClient.FinishClientPickupOutcome(1, remoteClient.Receipt(1, 67, 0, false, true));
        Expect(0, "client watching host pickup");
        var other = Fresh();
        other.CommitHostPickup(Entry(1, 67), 255);
        other.CommitHostPickup(Entry(2, 727), 0);
        other.FinishClientPickupOutcome(3, other.Receipt(3, 727, 1, true, true));
        Expect(0, "retire only / rat key (extra chime)");
        Check(other.native == 1 && other.sharedKeyLedger.Version == 0, "non-shared key keeps native acquisition");
    }
}
"@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5' -IgnoreWarnings -ErrorAction Stop
[SharedGroundKeyChimeFixture]::Run()
