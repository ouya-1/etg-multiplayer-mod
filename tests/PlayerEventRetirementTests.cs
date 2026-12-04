using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float positionX, float positionY, float positionZ)
        { x = positionX; y = positionY; z = positionZ; }
    }
    public class Transform { public Vector3 position; }
    public class GameObject
    {
        public string name;
        public Transform transform = new Transform();
        public GameObject(string value) { name = value; }
        public T AddComponent<T>() where T : new() { return new T(); }
    }
    public static class Object { public static void Destroy(GameObject target) { } }
}

namespace HarmonyLib
{
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public class Harmony
    {
        public void Patch(MethodInfo target, HarmonyMethod prefix = null, HarmonyMethod postfix = null) { }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] arguments) { return null; }
    }
}

public class GameActor { }
public class PlayerController : GameActor
{
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
}
public class PickupObject { public int PickupObjectId; }
public class Gun : PickupObject { }
public class OwnedAudioEmitter { }
public class PassiveItem : PickupObject { }
public class PlayerItem : PickupObject { }
public class BlinkPassiveItem : PassiveItem { public GameObject BlinkpoofVfx; }
public class ConsumableStealthItem : PlayerItem { public GameObject poofVfx; }
public class MachoBraceItem : PassiveItem { public GameObject DustUpVFX, BurstVFX; }
public class TeleporterPrototypeItem : PlayerItem { public GameObject TelefragVFXPrefab; }
public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer = new PlayerController();
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int itemId) { return Items[itemId]; }
}
public static class SpawnManager
{
    public static readonly List<GameObject> Spawned = new List<GameObject>();
    public static GameObject SpawnVFX(GameObject prefab)
    {
        GameObject instance = new GameObject(prefab.name);
        Spawned.Add(instance);
        return instance;
    }
}
public enum AKRESULT { AK_Success }
public static class AkSoundEngine
{
    public static readonly List<string> Posted = new List<string>();
    public static AKRESULT RegisterGameObj(GameObject emitter) { return AKRESULT.AK_Success; }
    public static AKRESULT SetObjectPosition(GameObject emitter, float positionX, float positionY,
        float positionZ, float forwardX, float forwardY, float forwardZ, float upX, float upY, float upZ)
    { return AKRESULT.AK_Success; }
    public static uint PostEvent(string name, GameObject emitter) { Posted.Add(name); return 1; }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int value; }
    public enum SendResult { Sent, BufferConsumed, WouldBlock, NotConnected, Failed }
    public struct WireSessionKey { public WireSessionKey(Guid wire, uint epoch) { } }
    public partial class EtgMultiplayerPlugin
    {
        private readonly CompatPickupWireMap pickupWireMap = InstalledPickupFixture.Build(new BlinkPassiveItem {PickupObjectId=436}, new ConsumableStealthItem {PickupObjectId=462});
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted = true, HasManualPeer = true, TransportReady = true;
        private int mySlot = 3, myFloor = 1, hostFloorCounter = 1;
        private uint sessionEpoch = 1, localOriginBinding = 10;
        private Guid wireSessionId = Guid.NewGuid();
        private PeerHandle manualPeer = new PeerHandle { value = 1 };
        private const float PeerTimeout = 8f;
        private SendResult sendOutcome = SendResult.Sent;
        private readonly List<byte[]> sent = new List<byte[]>();
        private bool PeerSendable(PeerHandle handle) { return true; }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle handle)
        {
            if (sendOutcome == SendResult.Sent || sendOutcome == SendResult.BufferConsumed) sent.Add(packet);
            return sendOutcome;
        }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private void LogBoth(string value) { }
        private sealed class KickableBinding { public int id = 1; }
        private sealed class GunSoulPlan { public bool worldStarted; public GunSoulFrame frame; }
        private struct GunSoulFrame { public byte phase; }
        private GunSoulPlan gunSoulReset;
        private sealed class Watermark
        {
            public void Reset(string reason, Guid origin, WireSessionKey session) { }
        }
        private sealed class PoseGate { public Watermark Watermark = new Watermark(); }
        private sealed class Peer
        {
            public int assignedSlot;
            public uint originBinding;
            public Guid participantId = Guid.NewGuid();
            public float lastRx;
            public bool hasPos = true, hasLifeOrbReleasePose;
            public Vector3 netPos;
            public PoseGate poseGate = new PoseGate();
        }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly HashSet<int> playerVitals = new HashSet<int>();
        private readonly HashSet<int> vitalsEquipment = new HashSet<int>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, object> participants = new Dictionary<Guid, object>();
        private readonly Dictionary<Peer, object> hitHistories = new Dictionary<Peer, object>();
        private readonly List<object> pendingEnemyHits = new List<object>();
        private readonly List<object> pendingDrillRoomEvents = new List<object>();
        private readonly List<object> pendingTransportRecovery = new List<object>();
        private readonly List<object> lobbyRemovedIdentities = new List<object>();
        private readonly List<object> lobbyRemovedSteamIds = new List<object>();
        private readonly Dictionary<int, object> lobbyNames = new Dictionary<int, object>();
        private readonly Dictionary<int, object> challengeOwnerProfiles = new Dictionary<int, object>();
        private sealed class ChallengeRoomGroup { public Dictionary<int, object> OwnerEvents = new Dictionary<int, object>(); }
        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups = new Dictionary<int, ChallengeRoomGroup>();
        private sealed class RescueChannel { public int target; }
        private readonly Dictionary<int, RescueChannel> rescueChannels = new Dictionary<int, RescueChannel>();
        private int localRescueTarget = -1;
        private const int LifeReasonRescuerLost = 1;
        private bool hasRosterRevision, pastSceneActive;
        private int rosterRevision;
        private byte lastSentIdentity, lobbyFoyerMask;
        private float peerAnnounceTimer;
        private long poseNamespaceResets;
        private enum LinkState { Connecting }
        private LinkState link;
        private string linkError;
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, object> ghostIdentity = new Dictionary<int, object>();
        private readonly Dictionary<int, object> ghostShips = new Dictionary<int, object>();
        private readonly Dictionary<int, object> shipPalettes = new Dictionary<int, object>();
        private readonly Dictionary<int, object> shipShaders = new Dictionary<int, object>();
        private readonly Dictionary<int, object> ghostBodies = new Dictionary<int, object>();
        private readonly Dictionary<int, object> ghostCostumes = new Dictionary<int, object>();
        private readonly Dictionary<int, object> remotePresentations = new Dictionary<int, object>();
        private readonly Dictionary<int, object> lastFlashDamage = new Dictionary<int, object>();
        private readonly Dictionary<int, object> metalSkinOriginalShader = new Dictionary<int, object>();
        private readonly Dictionary<int, object> metalSkinLast = new Dictionary<int, object>();
        private readonly HashSet<int> coopSignals = new HashSet<int>();
        private static class DrawSmoothing { public static void ClearAll() { } }
        private void ClearShadowPlayers() { }
        private void ClearSuperhotClock() { }
        private void ClearCompanionPetting() { }
        private void ClearPlayerBurnBurst() { }
        private void ClearPlayerCosmic() { }
        private void ClearPlayerBattleStandard() { }
        private void ClearPlayerRageFace() { }
        private void ClearPlayerJetpack() { }
        private void ClearGunLight() { }
        private void ClearTalkingGun() { }
        private void ClearBlackHolePresentation() { }
        private void ClearInstantSingleVisual() { }
        private void ClearPlayerCigaretteSlot(int slot) { }
        private void ClearPlayerDownwellAfterImageSlot(int slot) { }
        private void ClearPlayerBurnBurstSlot(int slot) { }
        private void ClearPlayerCosmicSlot(int slot) { }
        private void ClearPlayerBattleStandardSlot(int slot) { }
        private void ClearPlayerRageFaceSlot(int slot) { }
        private void ClearPlayerJetpackSlot(int slot) { }
        private void ClearGunLightSlot(int slot) { }
        private void ClearTalkingGunSlot(int slot) { }
        private void ClearBlackHolePresentationSlot(int slot) { }
        private void ClearInstantSingleVisualSlot(int slot) { }
        private void ClearCompanionPetSlot(int slot) { }
        private void ClearPlayerCheeseGhosts() { }
        private void ClearPlayerCardboardGhosts() { }
        private void ResetRemotePoseSpatialState(Peer player) { }
        private void RemoveBelloParticipant(int slot) { }
        private void RemoveDoctorParticipant(int slot) { }
        private void RetireRemoteIdentity(int slot, Peer player) { }
        private void ClearGhostShots(int slot) { }
        private void ClearGhostShots() { }
        private void ReleaseGhostCorpse(int slot) { }
        private void ReleaseMinimapMarker(int slot) { }
        private void CancelRescueChannel(int slot, int reason) { }
        private void InvalidatePingSlot(int slot) { }
        private void RemoveRemoteTarget(int slot) { }
        private void RetirePlayerShotPeer(Peer player) { }
        private void ReleasePresentation(int slot) { }
        private void ClearGoopBaselineSender() { }
        private void ClearLobbyRemovals() { }
        private void ResetFoyerRestartSession() { }
        private void ResetFoyerLobby() { }
        private void ClearRemoteTargets() { }
        private void ClearPingSnapshot() { }
        private void HandleSteamClientPeerTimeout() { }
        private void CloseHostPeer(PeerHandle handle, string reason) { }
        private void ResetLobbyReadiness() { }
        private void DiscardConnectionWork(Peer player) { }
        private void BeginGunSoulWorldRecovery() { }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void DumpLinkLedger(Peer player, string reason) { }
        private int PeerSlotForKey(int key) { return remotePlayers.ContainsKey(key) ? key : -1; }
        private void DisposeAllRemoteGunVisuals(string reason) { }
        private void ReleaseMinimapMarkers() { }
        private void ClearGhostCorpses() { }
        private void ReleaseAllScarfMesh() { }

        private static int checks, failures;
        private static void Check(bool passed, string label)
        {
            checks++;
            if (!passed) { failures++; Console.WriteLine("FAIL " + label); }
        }
        private static EtgMultiplayerPlugin Setup(bool client)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = client, hosting = !client };
            Instance = plugin;
            plugin.Join(0); plugin.Join(1); plugin.Join(2);
            plugin.peers[new PeerHandle { value = 1 }] = plugin.remotePlayers[1];
            SpawnManager.Spawned.Clear(); AkSoundEngine.Posted.Clear();
            playerItemPoofPrefabs.Clear(); playerItemPoofLookupFailure.Clear(); playerItemPoofFields.Clear();
            GameManager.Instance = new GameManager();
            BlinkPassiveItem blink = new BlinkPassiveItem { PickupObjectId = 436, BlinkpoofVfx = new GameObject("blink") };
            ConsumableStealthItem smoke = new ConsumableStealthItem { PickupObjectId = 462, poofVfx = new GameObject("smoke") };
            PickupObjectDatabase.Items[436] = blink; PickupObjectDatabase.Items[462] = smoke;
            GameManager.Instance.PrimaryPlayer.passiveItems.Add(blink);
            GameManager.Instance.PrimaryPlayer.activeItems.Add(smoke);
            return plugin;
        }
        private void Join(int slot)
        {
            remotePlayers[slot] = new Peer { assignedSlot = slot, originBinding = (uint)(slot + 1) };
            ghosts[slot] = new GameObject("body");
        }
        private void Poof(byte slot, uint sequence, uint itemId)
        {
            PlayerItemPoofWire.Record record = new PlayerItemPoofWire.Record {
                itemId = itemId, eventSeq = sequence, field = itemId == 436 ? "BlinkpoofVfx" : "poofVfx", x = 3, y = 4, z = 5 };
            byte[] packet = PlayerItemPoofWire.Build(slot, new[] { record }, 0, 1, ProtocolRevision);
            if (IsClient) HandlePlayerItemPoof(packet);
            else HandlePlayerItemPoofUplink(packet, remotePlayers[slot]);
        }
        private void Kick(uint sequence)
        {
            KickableKickAudioWire.Record record = new KickableKickAudioWire.Record { kickId = 1, eventSeq = sequence };
            HandleKickableKickAudio(KickableKickAudioWire.Build(0, new[] { record }, 0, 1, ProtocolRevision));
        }
        private void CapturePoof()
        {
            BlinkPassiveItem item = (BlinkPassiveItem)GameManager.Instance.PrimaryPlayer.passiveItems[0];
            CapturePlayerItemPoof(GameManager.Instance.PrimaryPlayer, item.BlinkpoofVfx, new Vector3(7, 8, 9));
        }
        private void ChangeScope(string scope)
        {
            if (scope == "wire") wireSessionId = Guid.NewGuid();
            if (scope == "epoch") sessionEpoch++;
            if (scope == "binding") localOriginBinding++;
            if (scope == "floor") { myFloor++; hostFloorCounter++; }
        }
        private static void SameSourceAndSlotRetirement()
        {
            EtgMultiplayerPlugin plugin = Setup(true);
            plugin.Poof(1, 100, 436); plugin.Poof(1, 101, 462); plugin.Poof(2, 100, 436); plugin.Kick(100);
            plugin.Poof(1, 101, 462); plugin.Kick(100);
            Check(SpawnManager.Spawned.Count == 3 && AkSoundEngine.Posted.Count == 1, "same-source duplicates stay suppressed");
            Check(SpawnManager.Spawned[1].name == "smoke" && SpawnManager.Spawned[1].transform.position.z == 5,
                "real consumer resolves smoke resource and applies final position");
            plugin.RemoveRemotePlayer(1); plugin.Join(1);
            plugin.Poof(1, 1, 436); plugin.Poof(1, 2, 462); plugin.Poof(1, 2, 462);
            Check(SpawnManager.Spawned.Count == 5, "slot retirement accepts new low poof sequence once");
            int before = SpawnManager.Spawned.Count;
            plugin.Poof(2, 100, 436); plugin.Kick(100);
            Check(SpawnManager.Spawned.Count == before && AkSoundEngine.Posted.Count == 1, "slot retirement preserves other sources");
            plugin.RemoveRemotePlayer(0); plugin.Join(0); plugin.Kick(1); plugin.Kick(1);
            Check(AkSoundEngine.Posted.Count == 2, "host retirement accepts new low kick sequence once");
            plugin = Setup(false);
            plugin.Poof(1, 100, 436); plugin.RemoveRemotePlayer(1); plugin.Join(1); plugin.Poof(1, 1, 462); plugin.Poof(1, 1, 462);
            Check(SpawnManager.Spawned.Count == 2, "host uplink consumer retires the replaced slot");
        }
        private static void AllRetirement(string path)
        {
            EtgMultiplayerPlugin plugin = Setup(true);
            plugin.Poof(1, 100, 436); plugin.Kick(100); plugin.CapturePoof();
            if (path == "clear") plugin.ClearPeerState();
            if (path == "disconnect") plugin.DropConnection(plugin.manualPeer, plugin.remotePlayers[0], "expired");
            if (path == "epoch") { plugin.sessionEpoch++; plugin.ResetRemotePoseState("session-epoch"); }
            plugin.Join(0); plugin.Join(1); plugin.mySlot = 3;
            plugin.Poof(1, 1, 436); plugin.Poof(1, 2, 462); plugin.Poof(1, 2, 462); plugin.Kick(1); plugin.Kick(1);
            Check(SpawnManager.Spawned.Count == 3, path + " accepts low poof sequence once");
            Check(AkSoundEngine.Posted.Count == 2, path + " accepts low kick sequence once");
            plugin.TickPlayerItemPoof();
            Check(plugin.sent.Count == 0, path + " does not relabel queued old poof");
        }
        private static void OrdinaryFloor()
        {
            EtgMultiplayerPlugin plugin = Setup(true);
            plugin.Poof(1, 100, 436); plugin.Kick(100);
            plugin.myFloor++; plugin.ClearGhosts();
            plugin.Poof(1, 100, 436); plugin.Kick(100);
            Check(SpawnManager.Spawned.Count == 1 && AkSoundEngine.Posted.Count == 1, "ordinary floor and body retirement preserve duplicate suppression");
            plugin.Poof(1, 101, 462); plugin.Kick(101);
            Check(SpawnManager.Spawned.Count == 2 && AkSoundEngine.Posted.Count == 2, "ordinary floor accepts next sequence");
        }
        private static void LocalBindingRetirement()
        {
            EtgMultiplayerPlugin plugin = Setup(true);
            plugin.Poof(1, 100, 436); plugin.Kick(100); plugin.CapturePoof();
            plugin.localOriginBinding++; plugin.ResetRemotePoseState("slot-assignment");
            plugin.Poof(1, 100, 436); plugin.Kick(100);
            Check(SpawnManager.Spawned.Count == 1 && AkSoundEngine.Posted.Count == 1,
                "local binding retirement preserves unchanged remote sources");
            plugin.TickPlayerItemPoof();
            Check(plugin.sent.Count == 0, "local binding retirement drops old local queue");
        }
        private static void PoofSender(string scope, bool captureBeforeTick)
        {
            EtgMultiplayerPlugin plugin = Setup(true);
            plugin.CapturePoof(); plugin.ChangeScope(scope);
            plugin.ResetRemotePoseState(scope == "binding" ? "slot-assignment" : "session-epoch");
            if (captureBeforeTick) plugin.CapturePoof();
            plugin.TickPlayerItemPoof();
            if (!captureBeforeTick)
            {
                Check(plugin.sent.Count == 0, scope + " retirement discards old poof scope");
                plugin.CapturePoof(); plugin.TickPlayerItemPoof();
            }
            byte owner;
            PlayerItemPoofWire.Record[] records;
            bool parsed = PlayerItemPoofWire.TryRead(plugin.sent[plugin.sent.Count - 1], ProtocolRevision, out owner, out records);
            Check(parsed && records.Length == 1 && records[0].eventSeq == 2 && owner == 3,
                scope + (captureBeforeTick ? " capture" : " tick") + " keeps only new poof and monotonic sender sequence");
        }
        private static void PoofSenderFloor()
        {
            EtgMultiplayerPlugin plugin = Setup(true);
            plugin.CapturePoof(); plugin.TickPlayerItemPoof();
            plugin.myFloor++; plugin.ClearGhosts();
            plugin.CapturePoof(); plugin.TickPlayerItemPoof();
            byte owner;
            PlayerItemPoofWire.Record[] records;
            bool parsed = PlayerItemPoofWire.TryRead(plugin.sent[1], ProtocolRevision, out owner, out records);
            Check(parsed && plugin.sent.Count == 2 && records[0].eventSeq == 2,
                "ordinary floor keeps poof sender sequence monotonic");
        }
        private static void KickSender(string scope, bool retireAll)
        {
            EtgMultiplayerPlugin plugin = Setup(false);
            plugin.CaptureKickableKickAudio(new KickableBinding(), 0);
            plugin.sendOutcome = SendResult.WouldBlock; plugin.TickKickableKickAudio();
            Check(plugin.sent.Count == 0, scope + " kick pending is not SDK accepted");
            if (retireAll)
            {
                plugin.ClearPeerState(); plugin.Join(1);
                plugin.peers[new PeerHandle { value = 1 }] = plugin.remotePlayers[1];
            }
            else plugin.ChangeScope(scope);
            plugin.sendOutcome = SendResult.Sent; plugin.TickKickableKickAudio();
            Check(plugin.sent.Count == 0, scope + " discards old pending kick");
            plugin.CaptureKickableKickAudio(new KickableBinding(), 0); plugin.TickKickableKickAudio();
            byte owner;
            KickableKickAudioWire.Record[] records;
            bool parsed = KickableKickAudioWire.TryRead(plugin.sent[plugin.sent.Count - 1], ProtocolRevision, out owner, out records);
            Check(parsed && records.Length == 1 && records[0].eventSeq == 2, scope + " keeps kick sender sequence monotonic");
        }
        public static int Main()
        {
            SameSourceAndSlotRetirement();
            foreach (string path in new[] { "clear", "disconnect", "epoch" }) AllRetirement(path);
            OrdinaryFloor();
            LocalBindingRetirement();
            foreach (string scope in new[] { "wire", "epoch", "binding" })
            { PoofSender(scope, false); PoofSender(scope, true); }
            PoofSenderFloor();
            foreach (string scope in new[] { "wire", "epoch", "floor" }) KickSender(scope, false);
            KickSender("all-clear", true);
            Console.WriteLine("PLAYER-EVENT-RETIREMENT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
