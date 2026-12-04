using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static float Distance(Vector2 first, Vector2 second) { return (float)Math.Sqrt((first - second).sqrMagnitude); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical) { x = horizontal; y = vertical; z = 0; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public class Object
    {
        public bool destroyed;
        public static List<Component> Scene = new List<Component>();
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static void Destroy(Object value) { value.destroyed = true; }
        public static T[] FindObjectsOfType<T>() where T : Component { return Scene.OfType<T>().Where(value => !value.destroyed).ToArray(); }
    }
    public class Transform { public Vector3 position; }
    public class Component : Object
    {
        public int Identity;
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return null; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Pow(float value, float power) { return (float)Math.Pow(value, power); }
        public static int Clamp(int value, int minimum, int maximum) { return Math.Min(maximum, Math.Max(minimum, value)); }
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        public static MethodInfo Method(Type type, string name, Type[] arguments = null)
        { return arguments == null ? type.GetMethod(name, Flags) : type.GetMethod(name, Flags, null, arguments, null); }
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, Flags); }
    }
    public class HarmonyMethod { public MethodInfo method; public HarmonyMethod(MethodInfo value) { method = value; } }
    public class Harmony
    {
        private sealed class Hooks { public HarmonyMethod prefix, postfix; }
        private static readonly Dictionary<string, Hooks> installed = new Dictionary<string, Hooks>();
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        { installed[method.Name] = new Hooks { prefix = prefix, postfix = postfix }; }
        public static void Invoke(HangingObjectController instance, string name, object argument, Action native)
        {
            Hooks hooks;
            installed.TryGetValue(name, out hooks);
            if (hooks == null || hooks.prefix == null || (bool)hooks.prefix.method.Invoke(null, new[] { (object)instance, argument })) native();
            if (hooks != null && hooks.postfix != null)
                hooks.postfix.method.Invoke(null, hooks.postfix.method.GetParameters().Length == 1 ? new object[] { instance } : new[] { (object)instance, argument });
        }
    }
}
public class PlayerController { public HealthHaver healthHaver = new HealthHaver(); public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(); }
public class HealthHaver { public bool IsDead; }
public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
}
public enum ColliderType { HitBox }
public class SpeculativeRigidbody : UnityEngine.Object
{
    public bool enabled = true;
    public Vector2 GetUnitCenter(ColliderType type) { return new Vector2(5, 24); }
}
public class tk2dBaseSprite { public Vector2 WorldCenter; }
public class tk2dSpriteAnimationClip { }
public class tk2dSpriteAnimator
{
    public tk2dBaseSprite Sprite = new tk2dBaseSprite();
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> OnPlayAnimationCalled;
    public int plays;
    public void Play() { plays++; if (OnPlayAnimationCalled != null) OnPlayAnimationCalled(this, new tk2dSpriteAnimationClip()); }
}
public class RoomHandler
{
    public int deregistrations;
    public void DeregisterInteractable(HangingObjectController value) { deregistrations++; }
}
public class MinorBreakable : Component
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Action OnBreak;
    public bool IsBroken, canSpawnFairy, goopsOnBreak;
    public int breakCalls, cleanupCalls;
    public void CleanupCallbacks() { cleanupCalls++; OnBreak = null; }
    public void Break() { breakCalls++; IsBroken = true; if (OnBreak != null) OnBreak(); }
}
public class MajorBreakable : Component { public bool IsDestroyed; public void Break(Vector2 direction) { throw new NotSupportedException("Major break"); } }
public class BreakableObject : Component { public void Break() { throw new NotSupportedException("Object break"); } }
public class BreakableColumn : Component { }
public class BasicTrapController : Component { public void Trigger() { throw new NotSupportedException("Basic trap execution is outside the hanging scenarios"); } }
class FlippableCover { }
public class Chest : Component { }
public class HangingObjectController : Component
{
    public bool m_hasFallen, m_subsidiary;
    protected MinorBreakable TriggerObjectBreakable;
    protected tk2dSpriteAnimator TriggerObjectAnimator;
    protected RoomHandler m_room = new RoomHandler();
    public object triggerObjectPrefab = new object();
    public int fallStarts;
    public bool Fallen { get { return m_hasFallen; } }
    public int Deregistrations { get { return m_room.deregistrations; } }
    public MinorBreakable Chain { get { return TriggerObjectBreakable; } }
    public tk2dSpriteAnimator Animator { get { return TriggerObjectAnimator; } }
    public HangingObjectController(int identity, MinorBreakable chain, tk2dSpriteAnimator animator)
    {
        Identity = identity; transform.position = new Vector3(identity, 12);
        TriggerObjectBreakable = chain; TriggerObjectAnimator = animator;
        chain.OnBreak += TriggerFallBroken;
    }
    public void LinkSubsidiary(HangingObjectController subsidiary) { TriggerObjectAnimator.OnPlayAnimationCalled += subsidiary.SubTriggerAnim; }
    public void Interact(PlayerController player) { Harmony.Invoke(this, "Interact", player, () => NativeInteract(player)); }
    public void Trigger(int index) { Harmony.Invoke(this, "Trigger", index, () => NativeTrigger(index)); }
    protected void TriggerFallInteracted() { Harmony.Invoke(this, "TriggerFallInteracted", null, NativeTriggerFallInteracted); }
    protected void TriggerFallBroken() { Harmony.Invoke(this, "TriggerFallBroken", null, NativeTriggerFallBroken); }
    private void StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) { } }
    private IEnumerator Fall()
    {
        fallStarts++;
        if (TriggerObjectAnimator != null) TriggerObjectAnimator.Play();
        yield break;
    }
    /*NATIVE_ENTRIES*/
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; public bool IsValid { get { return id != 0; } } }
    public class Peer
    {
        public int assignedSlot, environmentInFlight, floor = 1;
        public Guid participantId;
        public uint connectionGeneration = 1;
        public bool hasPos = true;
        public bool recoveryRequired;
        public float lastRx, lastPacketTime = 10;
        public Vector2 netPos;
        public PeerHandle handle;
        public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
    }
    public struct TorchEvent { public bool Request; public int Slot, Id; public uint Revision; public float X, Y; }
    public struct DemonFaceWaterEvent { public bool Request; public int Slot, Id; public uint Sequence; public float X, Y; }
    public struct FireplaceEvent { public int Slot; }
    public struct KickableEvent { public int Slot; }
    public struct CrestDoorEvent { public int Id; public uint Sequence; public float X, Y; }
    public static class TorchWire { public const byte EnvironmentKind = 14; public static TorchEvent Read(byte[] packet) { throw new NotSupportedException("Torch"); } }
    public static class DemonFaceWaterWire { public const byte EnvironmentKind = 15; public static DemonFaceWaterEvent Read(byte[] packet) { throw new NotSupportedException("Water"); } }
    public static class FireplaceWire
    {
        public const byte EnvironmentKind = 9;
        public static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out FireplaceEvent value) { throw new NotSupportedException("Fireplace"); }
    }
    public static class KickableWire
    {
        public const byte EnvironmentKind = 10;
        public static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out KickableEvent value) { throw new NotSupportedException("Kickable"); }
    }
    public static class CrestDoorWire
    {
        public const byte EnvironmentKind = 11, RequestStatus = 6;
        public static bool TryReadRequest(byte[] packet, uint magic, byte revision, byte slot, out CrestDoorEvent value) { throw new NotSupportedException("Crest"); }
    }
    public static class PressureDoorWire { public const byte EnvironmentKind = 8; }
    public static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
    public static class RatTrapdoorWire { public const byte EnvironmentKind = 19, State = 0; public const int Header = 40; public static object Read(byte[] packet) { throw new NotSupportedException("Rat trapdoor"); } }
    public static class RatMazeWire { public const byte EnvironmentKind = 20; }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcPersonalVariant { public int source; }
        private sealed class CrestOfferingFrame { public ulong operation; }
        private sealed class CrestOfferingTransaction { }
        private sealed class PlayerVitals { public Vector2 hitboxOffset; }
        private sealed class CoopChestTransform { public IEnumerator routine; public CoroutineOwner owner; }
        private sealed class CoroutineOwner
        {
            public void StopCoroutine(IEnumerator routine) { throw Outside(); }
            public void StartCoroutine(IEnumerator routine) { throw Outside(); }
        }
        private sealed class Sent { public EtgMultiplayerPlugin sender; public PeerHandle destination; public byte[] packet; }
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255;
        private const byte BigShotgunEnvironmentKind = 16, EnvironmentCursePot = 13, EnvironmentSellPit = 18,
            EnvironmentTruthChestUnsealed = 8, EnvironmentChestCarried = 7, EnvironmentDragunBridge = 7;
        private const int MaxPeers = 4;
        private const float FireplacePositionWaitSeconds = 1;
        private const float PeerTimeout = 8;
        public static EtgMultiplayerPlugin Instance;
        private static readonly FieldInfo NativeHangingHasFallen = AccessTools.Field(typeof(HangingObjectController), "m_hasFallen");
        private static MethodInfo hangingFallInteracted;
        private static readonly List<Sent> network = new List<Sent>();
        private static EtgMultiplayerPlugin[] worlds;
        private byte mySlot;
        private PeerHandle handle, manualPeer;
        private bool IsClient, hosting, sessionStarted = true, sceneReady = true, transportReady = true;
        private bool replayingTrap, replayingEnvironment, replayingCoopChestBreak, replayingTableFlip;
        private bool environmentIdsDumped, environmentIdsWarmPending, environmentProbeDumped, coopChestMode;
        private byte environmentKindsRebuiltMask;
        private float environmentIdsWarmDeadline, environmentSnapshotTimer, tablePushReportTimer, hostTablePushTimer;
        private uint environmentRequestCounter, sessionEpoch = 1;
        private int hostFloorCounter = 1, myFloor = 1, pendingHostEnvironmentCount, pendingHostEnvironmentCursor;
        private float environmentSendTokens = EnvironmentSendBurst, environmentSendTokenAt;
        private long environmentRequestsStale, environmentRequestDuplicates, environmentTerminalAtAdmission,
            environmentQueueRejects, environmentRequestsDeferred, environmentAcksSent, hangingTriggerPublishes,
            hangingTriggerReplays, environmentSendsPaced, environmentRequestRetries, environmentRequestExpired,
            environmentRequestAcks, environmentRequestUnknown, environmentRequestCounterResets, environmentColumnRegressions;
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private readonly Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests = new Dictionary<uint, ClientEnvironmentRequest>();
        private readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();
        private readonly List<HostEnvironmentQueue> pendingHostEnvironmentRequests = new List<HostEnvironmentQueue>();
        private readonly Dictionary<int, byte[]> pendingEnvironmentStates = new Dictionary<int, byte[]>(), pendingEnvironmentReplays = new Dictionary<int, byte[]>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<ulong, CrestOfferingTransaction> crestOfferings = new Dictionary<ulong, CrestOfferingTransaction>();
        private readonly Dictionary<Chest, CoopChestTransform> coopChestTransforms = new Dictionary<Chest, CoopChestTransform>();
        private readonly bool[] environmentKindWarm = new bool[8];
        private readonly float[] environmentKindNextRebuildAt = new float[8];
        private readonly List<int> mirrorShatters = new List<int>(), cursePotStates = new List<int>(), cursePotReportLedgers = new List<int>(),
            torchStates = new List<int>(), tablePushScratch = new List<int>(), tableRevisions = new List<int>(), tableDirections = new List<int>(),
            tableFlipPositions = new List<int>(), tablePushAuthors = new List<int>(), tablePendingPushRevisions = new List<int>(), tableFlipSentAt = new List<int>(),
            pendingEnvironmentReplayAt = new List<int>(), pendingEnvironmentReplayEpoch = new List<int>(), pendingEnvironmentReplayFloor = new List<int>(),
            pendingEnvironmentReplayDeferredAt = new List<int>(), pendingEnvironmentReplayAttempts = new List<int>(), pendingEnvironmentReplayFirstAt = new List<int>(),
            pendingTableFlipAttempts = new List<int>(), pendingTableFlipFirstAt = new List<int>(), environmentIdsDumpScratch = new List<int>(),
            environmentIndex = new List<int>(), environmentTableIdByInstance = new List<int>(), environmentFrozenIdByInstance = new List<int>(),
            environmentMissLoggedIds = new List<int>(), environmentIndexMissingUntil = new List<int>(), minorList = new List<int>(), majorList = new List<int>(),
            breakableList = new List<int>(), tableList = new List<int>(), pendingTableFlips = new List<int>();
        private object bossRevival, chestRevival, cookieRevival;
        private PlayerController bossRevivingPlayer, chestRevivingPlayer, cookieRevivingPlayer;
        private static FieldInfo NativeCoopChestMode;
        private static MethodInfo NativeChestTransform;
        private readonly GameManager game = new GameManager();
        private readonly List<Component> scene = new List<Component>();
        private bool TransportReady { get { return transportReady; } }
        private bool HasManualPeer { get { return manualPeer.IsValid; } }

        /*ENVIRONMENT_MEMBERS*/
        /*RETRY_CLASSIFIER*/
        /*COOP_POSITION*/

        private void InstallHangingHooks()
        {
            var harmony = new Harmony();
            Type hooks = typeof(EtgMultiplayerPlugin);
            /*HANGING_HOOK_INSTALLATION*/
        }
        private static Exception Outside() { return new NotSupportedException("Unrelated environment path reached"); }
        private bool EnvironmentSceneReady() { return sceneReady; }
        private bool ClientRecoveryEnvironmentHeld() { return false; }
        private bool EnvironmentReplayAllowed() { return sceneReady; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool IsEnvironmentDirection(byte direction) { return direction < 4; }
        private static int EnvironmentId(byte kind, Component component) { return component.Identity; }
        private static double ProfileSeconds(long ticks) { return 0; }
        private static void LogBoth(string text) { }
        private void EnvironmentLogThrottled(string key, string text) { }
        private void PerfDeferredWork(double time, string section) { }
        private void PerfBusinessApplied(float time, string section) { }
        private void ProfileRetry() { }
        private bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer connection) { throw Outside(); }
        private void CompleteNpcPersonalVariant(uint transaction, byte status) { throw Outside(); }
        private void CompleteBigShotgun(uint transaction, byte status) { throw Outside(); }
        private bool EnvironmentRequestAnswersWithoutWork(int id, byte kind) { throw Outside(); }
        private byte ReplyEnvironmentTerminalState(int id, uint transaction, PeerHandle source) { throw Outside(); }
        private byte ApplyEnvironmentRequest(byte[] packet, int slot, uint transaction, PeerHandle source) { throw Outside(); }
        private void SettleChestKey(uint txn, byte status) { }
        private bool HasChestKeyEscrow(uint txn) { return false; }
        private void CancelUnsentChestKeys(float now) { }
        private void RefundChestKeyEscrows() { }
        private bool TrySendQueuedEnvironmentRequest(byte[] packet) { SendWorldPacket(packet, manualPeer); return true; }
        private byte ApplyTruthChestRequest(int id) { throw Outside(); }
        private byte ApplyBigShotgunRequest(byte[] packet, int slot) { throw Outside(); }
        private byte ApplyNpcBlocknerRequest(byte[] packet, int slot) { throw Outside(); }
        private byte ApplyFireplaceRequest(byte[] packet, int slot, bool wait) { throw Outside(); }
        private byte ApplyKickableRequest(byte[] packet, int slot) { throw Outside(); }
        private byte ApplyTorchRequest(TorchEvent value) { throw Outside(); }
        private byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent value) { throw Outside(); }
        private byte ApplyRatTrapdoorRequest(object value) { throw Outside(); }
        private byte ApplyNpcPersonalVariant(NpcPersonalVariant value, Guid owner) { throw Outside(); }
        private void BeginCrestOffering(CrestOfferingTransaction value, int slot) { throw Outside(); }
        private void RejectCrestOffering(CrestOfferingTransaction value) { throw Outside(); }
        private void HandleRatMazeInput(byte[] packet, Peer connection) { throw Outside(); }
        private void HandleCursePotRequest(byte[] packet, Peer connection) { throw Outside(); }
        private void HandleRatTrapdoorState(object packet) { throw Outside(); }
        private void SendSellPitSnapshot(EnvironmentState state, byte[] packet) { throw Outside(); }
        private void HandleRatMazeState(byte[] packet) { throw Outside(); }
        private void HandleNpcBlocknerState(byte[] packet) { throw Outside(); }
        private void HandleBigShotgunState(byte[] packet) { throw Outside(); }
        private void HandleSellPitState(byte[] packet) { throw Outside(); }
        private void HandleCursePotState(byte[] packet) { throw Outside(); }
        private void HandleDemonFaceWaterState(DemonFaceWaterEvent value) { throw Outside(); }
        private void HandleCrestDoorState(byte[] packet) { throw Outside(); }
        private void HandleKickableState(byte[] packet) { throw Outside(); }
        private void HandleFireplaceState(byte[] packet) { throw Outside(); }
        private void HandlePressureDoorState(byte[] packet) { throw Outside(); }
        private void HandleTorchState(TorchEvent value) { throw Outside(); }
        private void TryReplayDragunBridge(EnvironmentState state) { throw Outside(); }
        private bool TryReplayChestCarrySource(int id, Vector2 position) { throw Outside(); }
        private bool TryReplayTruthChestUnseal(int id) { throw Outside(); }
        private bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw Outside(); }
        private bool TrySpawnFoldingTable(object spawn) { throw Outside(); }
        private bool TryReplayChestOpen(int id, Vector2 position) { throw Outside(); }
        private bool TryReplayMajorHitPoints(int id, Vector2 position, float hp) { throw Outside(); }
        private BreakableColumn FindColumn(int id, Vector2 position) { throw Outside(); }
        private bool ReplayColumnState(BreakableColumn column, byte status) { throw Outside(); }
        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source) { throw Outside(); }
        private bool PrepareKickableBreak(MinorBreakable minor, Vector2 position) { throw Outside(); }
        private CoopChestTransform ChangeCoopChest(Chest chest, bool enabled) { throw Outside(); }
        private void ClearPendingEnvironmentReplay(int id) { pendingEnvironmentReplays.Remove(id); }
        private void DeferEnvironmentReplay(int id, byte[] packet) { throw Outside(); }
        private void RestoreCoopPlayer(bool dead) { throw Outside(); }
        private void ClearRatMaze() { }
        private void ClearRatTrapdoors() { }
        private void ClearBigShotgun() { }
        private void ClearNpcBlockner() { }
        private void ClearNpcTutorial() { }
        private void ClearSellPresentation() { }
        private void ClearChestCarrySources() { }
        private void ClearDoorLockState() { }
        private void ClearPressureDoorTerminals() { }
        private void ClearFireplaces() { }
        private void ClearKickables() { }
        private void ClearCrestDoorStates() { }
        private void ClearColumnState() { }

        private void SendWorldPacket(byte[] packet, PeerHandle destination)
        { network.Add(new Sent { sender = this, destination = destination, packet = (byte[])packet.Clone() }); }
        private void BroadcastWorldPacket(byte[] packet)
        { foreach (EtgMultiplayerPlugin world in worlds) if (world.IsClient) SendWorldPacket(packet, world.handle); }
        private void Activate() { Instance = this; GameManager.Instance = game; UnityEngine.Object.Scene = scene; }
        private HangingObjectController Hanging { get { return (HangingObjectController)scene[0]; } }
        private static void Setup(bool shared = false)
        {
            network.Clear(); Time.unscaledTime = 10;
            worlds = new EtgMultiplayerPlugin[3];
            for (byte slot = 0; slot < worlds.Length; slot++)
            {
                var plugin = new EtgMultiplayerPlugin { mySlot = slot, IsClient = slot != 0, hosting = slot == 0,
                    handle = new PeerHandle { id = slot + 1 }, manualPeer = new PeerHandle { id = 1 } };
                var animator = new tk2dSpriteAnimator();
                animator.Sprite.WorldCenter = new Vector2(5, 24);
                var chain = new MinorBreakable();
                var hanging = new HangingObjectController(101, chain, animator);
                plugin.scene.Add(hanging);
                if (shared)
                {
                    var subsidiary = new HangingObjectController(102, chain, null);
                    hanging.LinkSubsidiary(subsidiary);
                    plugin.scene.Add(subsidiary);
                }
                worlds[slot] = plugin;
            }
            for (int slot = 1; slot < worlds.Length; slot++)
            {
                var connection = new Peer { assignedSlot = slot, handle = worlds[slot].handle, netPos = new Vector2(4, 24) };
                worlds[0].peers.Add(connection.handle, connection);
                worlds[0].remotePlayers.Add(slot, connection);
                worlds[0].playerVitals.Add(slot, new PlayerVitals { hitboxOffset = new Vector2(1, 0) });
            }
            worlds[0].Activate(); worlds[0].InstallHangingHooks();
        }
        private void Interact() { Activate(); Hanging.Interact(game.PrimaryPlayer); }
        private void Tick() { Activate(); TickHostEnvironmentRequests(); }
        private static void DeliverRequests()
        {
            Sent[] pending = network.Where(value => value.destination.id == 1).ToArray();
            foreach (Sent sent in pending)
            {
                network.Remove(sent); worlds[0].Activate();
                worlds[0].HandleEnvironmentRequest(sent.packet, worlds[0].peers[sent.sender.handle]);
            }
        }
        private static void DeliverReplies(bool acknowledgements, bool states)
        {
            Sent[] pending = network.Where(value => value.sender == worlds[0] &&
                (value.packet[4] == MsgEnvironmentAck ? acknowledgements : states)).ToArray();
            foreach (Sent sent in pending)
            {
                network.Remove(sent);
                var target = worlds[sent.destination.id - 1]; target.Activate();
                if (sent.packet[4] == MsgEnvironmentAck) target.HandleEnvironmentAck(sent.packet);
                else target.HandleEnvironmentState(sent.packet);
            }
        }
        private static void Check(bool condition, string name)
        { if (!condition) throw new Exception("FAIL: " + name); }
        private static int CountAcks(byte status)
        { return network.Count(value => value.packet[4] == MsgEnvironmentAck && value.packet[6] == status); }

        private static void ManualRoundTrip()
        {
            Setup(); var host = worlds[0]; var client = worlds[1]; var observer = worlds[2];
            client.Interact();
            Check(network.Count == 1 && client.pendingEnvironmentRequests.Count == 1 && client.Hanging.fallStarts == 0,
                "client manual interaction sends request before local fall");
            byte[] packet = network[0].packet;
            Check(packet.Length == 40 && packet[24] == 9 && packet[25] == 6 && packet[5] == 1
                && BitConverter.ToInt32(packet, 8) == 101 && BitConverter.ToUInt32(packet, 12) == 1,
                "hanging has explicit status and original object identity");
            DeliverRequests();
            Check(host.pendingHostEnvironmentCount == 1 && host.Hanging.fallStarts == 0 && network.Count == 0
                && host.remotePlayers[1].environmentLedger.StatusOf(1) == EnvironmentAckBusy,
                "admission queues native work and records busy");
            host.Tick();
            Check(host.Hanging.fallStarts == 1 && host.hangingTriggerPublishes == 1 && CountAcks(EnvironmentAckApplied) == 1
                && network.Count == 3 && network[0].packet[4] == MsgEnvironmentState && network[2].packet[4] == MsgEnvironmentAck,
                "host tick performs native entry then publication and applied ACK");
            Check(host.Hanging.Chain.breakCalls == 0 && host.Hanging.Chain.cleanupCalls == 1 && host.Hanging.Chain.destroyed
                && !host.Hanging.Chain.specRigidbody.enabled && host.Hanging.Deregistrations == 1,
                "native interacted cleanup does not call wall-chain Break");
            DeliverReplies(true, false);
            Check(client.pendingEnvironmentRequests.Count == 0 && client.environmentRequestAcks == 1 && client.Hanging.fallStarts == 0,
                "precise ACK completes transaction independently of state replay");
            DeliverReplies(false, true);
            Check(client.Hanging.fallStarts == 1 && observer.Hanging.fallStarts == 1 && client.hangingTriggerPublishes == 0
                && observer.hangingTriggerPublishes == 0 && client.Hanging.Chain.breakCalls == 0 && observer.Hanging.Chain.breakCalls == 0,
                "requester and observer replay native entry without republishing or chain break");
            client.Interact(); observer.Interact();
            Check(client.environmentRequestCounter == 1 && observer.environmentRequestCounter == 0 && network.Count == 0
                && client.Hanging.fallStarts == 1 && observer.Hanging.fallStarts == 1,
                "already fallen Interact stays native and sends no new transaction");
        }
        private static void InvalidRequests()
        {
            var corruptions = new Dictionary<string, Action<byte[]>> {
                { "wrong kind", packet => packet[25] = EnvironmentMinor },
                { "wrong status", packet => packet[24] = 10 },
                { "wrong slot", packet => packet[5] = 2 },
                { "zero id", packet => BitConverter.GetBytes(0).CopyTo(packet, 8) },
                { "zero transaction", packet => BitConverter.GetBytes(0u).CopyTo(packet, 12) },
                { "NaN x", packet => BitConverter.GetBytes(float.NaN).CopyTo(packet, 16) },
                { "infinite y", packet => BitConverter.GetBytes(float.PositiveInfinity).CopyTo(packet, 20) }
            };
            foreach (var corruption in corruptions)
            {
                Setup(); worlds[1].Interact(); corruption.Value(network[0].packet); DeliverRequests(); worlds[0].Tick();
                Check(worlds[0].pendingHostEnvironmentCount == 0 && worlds[0].Hanging.fallStarts == 0
                    && worlds[0].remotePlayers[1].environmentLedger.Count == 0 && network.Count == 0,
                    "admission rejects " + corruption.Key);
            }
            foreach (float distance in new[] { 1.99f, 2f, 2.01f })
            {
                Setup(); var host = worlds[0]; host.remotePlayers[1].netPos = new Vector2(4 + distance, 24);
                worlds[1].Interact(); DeliverRequests(); host.Tick();
                Check(host.Hanging.fallStarts == (distance < 2f ? 1 : 0)
                    && CountAcks(distance < 2f ? EnvironmentAckApplied : EnvironmentAckUnknown) == 1,
                    "native wall-chain center distance divided by two with strict 1f threshold: " + distance);
            }
            Setup(); worlds[0].remotePlayers[1].netPos = worlds[0].Hanging.transform.position;
            worlds[1].Interact(); DeliverRequests(); worlds[0].Tick();
            Check(worlds[0].Hanging.fallStarts == 0 && CountAcks(EnvironmentAckUnknown) == 1, "hanging root proximity cannot replace wall-chain reach");
            Setup(); worlds[1].Interact(); BitConverter.GetBytes(999).CopyTo(network[0].packet, 8); DeliverRequests(); worlds[0].Tick();
            Check(worlds[0].Hanging.fallStarts == 0 && CountAcks(EnvironmentAckUnknown) == 1, "missing identity does not fall nearest hanging");
            Setup(); worlds[0].remotePlayers[1].hasPos = false; worlds[1].Interact(); DeliverRequests(); worlds[0].Tick();
            Check(worlds[0].Hanging.fallStarts == 0 && CountAcks(EnvironmentAckUnknown) == 1, "missing remote position rejects interaction");
        }
        private static void BodyCenterAndConnectionBoundary()
        {
            Setup(); var host = worlds[0]; host.remotePlayers[1].netPos = new Vector2(3, 24);
            worlds[1].Interact(); DeliverRequests(); host.Tick();
            Check(host.Hanging.fallStarts == 1 && CountAcks(EnvironmentAckApplied) == 1,
                "body center in reach accepts even when transform is at rejected boundary");
            Setup(); host = worlds[0]; host.remotePlayers[1].netPos = new Vector2(6.5f, 24);
            worlds[1].Interact(); DeliverRequests(); host.Tick();
            Check(host.Hanging.fallStarts == 0 && CountAcks(EnvironmentAckUnknown) == 1,
                "body center out of reach rejects even when transform is near chain");
            var unavailable = new Dictionary<string, Action<Peer>> {
                { "disconnected", peer => peer.lastRx = PeerTimeout },
                { "recovery required", peer => peer.recoveryRequired = true },
                { "old floor", peer => peer.floor = 0 },
                { "stale body position", peer => peer.lastPacketTime = Time.unscaledTime - 1.51f }
            };
            foreach (var condition in unavailable)
            {
                Setup(); host = worlds[0]; worlds[1].Interact(); DeliverRequests();
                condition.Value(host.remotePlayers[1]); host.Tick();
                Check(host.Hanging.fallStarts == 0 && CountAcks(EnvironmentAckUnknown) == 1,
                    "TryCoopPosition rejects " + condition.Key + " before native fall");
            }
        }
        private static void RetryAndIdempotence()
        {
            Setup(); var host = worlds[0]; var client = worlds[1];
            client.Interact(); byte[] original = (byte[])network[0].packet.Clone(); DeliverRequests();
            Time.unscaledTime += 0.36f; client.Activate(); client.TickEnvironmentRequests(); DeliverRequests();
            Check(host.pendingHostEnvironmentCount == 1 && CountAcks(EnvironmentAckBusy) == 1 && host.Hanging.fallStarts == 0,
                "retry before host tick returns busy without duplicate queue");
            DeliverReplies(true, false);
            Check(client.pendingEnvironmentRequests.Count == 1, "busy ACK keeps request pending");
            host.Tick(); network.Clear();
            Time.unscaledTime += 0.6f; client.Activate(); client.TickEnvironmentRequests(); DeliverRequests();
            Check(host.Hanging.fallStarts == 1 && host.hangingTriggerPublishes == 1 && CountAcks(EnvironmentAckApplied) == 1
                && host.pendingHostEnvironmentCount == 0, "lost publication and ACK retry returns recorded answer without second fall");
            DeliverReplies(true, false);
            Check(client.pendingEnvironmentRequests.Count == 0, "retry ACK ends pending transaction");
            host.Activate(); BitConverter.GetBytes(2u).CopyTo(original, 12); host.HandleEnvironmentRequest(original, host.remotePlayers[1]); host.Tick();
            Check(host.Hanging.fallStarts == 1 && host.hangingTriggerPublishes == 1 && CountAcks(EnvironmentAckApplied) == 1,
                "new transaction for already fallen object is applied idempotently");
            Setup(); client = worlds[1]; client.Interact(); network.Clear(); Time.unscaledTime += 5.01f;
            client.Activate(); client.TickEnvironmentRequests();
            Check(client.pendingEnvironmentRequests.Count == 0 && client.environmentRequestExpired == 1 && network.Count == 0,
                "unanswered request expires at original deadline");
        }
        private static void FloorLifecycle()
        {
            Setup(); var host = worlds[0]; var client = worlds[1]; client.Interact(); DeliverRequests();
            host.hostFloorCounter++; host.Tick();
            Check(host.Hanging.fallStarts == 0 && host.pendingHostEnvironmentCount == 0 && host.remotePlayers[1].environmentInFlight == 0
                && host.remotePlayers[1].environmentLedger.StatusOf(1) == EnvironmentAckUnknown && CountAcks(EnvironmentAckUnknown) == 1,
                "queued prior-floor request is rejected and ledger leaves busy");
            Setup(); host = worlds[0]; client = worlds[1]; client.Interact(); DeliverRequests();
            client.environmentSendTokens = 0; client.Interact();
            Check(client.pendingEnvironmentSends.Count == 1, "pacer retains unsent request before floor cleanup");
            host.Activate(); host.ClearEnvironmentState(); client.Activate(); client.ClearEnvironmentState(); network.Clear();
            Check(host.pendingHostEnvironmentCount == 0 && host.pendingHostEnvironmentRequests.Count == 0
                && host.remotePlayers[1].environmentLedger.Count == 0 && client.pendingEnvironmentRequests.Count == 0
                && client.pendingEnvironmentSends.Count == 0 && client.environmentRequestCounter == 0,
                "real floor cleanup resets queue ledger pending sends and transaction counter");
            Time.unscaledTime += 1; client.Interact(); DeliverRequests(); host.Tick();
            Check(host.Hanging.fallStarts == 1 && host.remotePlayers[1].environmentLedger.StatusOf(1) == EnvironmentAckApplied,
                "same transaction number executes after floor cleanup");
        }
        private static void OriginalPathsAndSharedChain()
        {
            Setup(); var host = worlds[0]; host.Interact();
            Check(host.Hanging.fallStarts == 1 && host.hangingTriggerPublishes == 1 && host.pendingEnvironmentRequests.Count == 0,
                "host local interact stays native and publishes once");
            Setup(); host = worlds[0]; host.Activate(); host.Hanging.Trigger(0);
            Check(host.Hanging.fallStarts == 0 && network.Count == 0, "area trigger does not replace manual wall chain");
            host.Hanging.triggerObjectPrefab = null; host.Hanging.Trigger(0);
            Check(host.Hanging.fallStarts == 1 && host.hangingTriggerPublishes == 1 && host.Hanging.Chain.cleanupCalls == 0,
                "automatic no-switch trigger preserves broken native path");
            Setup(); host = worlds[0]; host.Activate(); host.Hanging.Chain.Break();
            Check(host.Hanging.fallStarts == 1 && host.hangingTriggerPublishes == 1 && host.Hanging.Chain.breakCalls == 1
                && host.Hanging.Chain.cleanupCalls == 0, "shot callback retains original chain Break path");
            Setup(); var client = worlds[1]; client.sessionStarted = false; client.Interact();
            Check(client.Hanging.fallStarts == 1 && network.Count == 0, "offline native interact remains available");
            Setup(); client = worlds[1]; client.Activate(); client.Hanging.Interact(new PlayerController());
            Check(client.Hanging.fallStarts == 0 && network.Count == 0, "client only sends its own manual interaction");
            client.sceneReady = false; client.Interact();
            Check(client.Hanging.fallStarts == 0 && network.Count == 0, "loading client cannot send or fall locally");
            Setup(true); client = worlds[1]; client.Activate(); client.Hanging.Animator.Play();
            Check(((HangingObjectController)client.scene[1]).fallStarts == 1 && client.Hanging.fallStarts == 0
                && client.environmentRequestCounter == 0 && network.Count == 0,
                "client shared-chain animation enters subsidiary native fall without request");
            Setup(true); host = worlds[0]; host.Activate(); host.Hanging.Animator.Play();
            Check(((HangingObjectController)host.scene[1]).fallStarts == 1 && host.hangingTriggerPublishes == 1
                && host.environmentRequestCounter == 0 && network.All(value => value.packet[24] == EnvironmentTriggered),
                "host shared-chain animation enters subsidiary native fall and publishes");
            Setup(true); host = worlds[0]; worlds[1].Interact(); DeliverRequests(); host.Tick();
            Check(host.scene.Cast<HangingObjectController>().All(value => value.fallStarts == 1) && host.hangingTriggerPublishes == 2,
                "shared chain animation callback falls both host objects and publishes each");
            DeliverReplies(true, true);
            Check(worlds[1].scene.Cast<HangingObjectController>().All(value => value.fallStarts == 1)
                && worlds[2].scene.Cast<HangingObjectController>().All(value => value.fallStarts == 1),
                "both observers replay both shared-chain object identities once");
            Check(network.Count == 0 && worlds[1].environmentRequestCounter == 1 && worlds[2].environmentRequestCounter == 0,
                "shared-chain state replay callbacks do not create request feedback");
        }
        public static int Main(string[] arguments)
        {
            Action[] scenarios = { ManualRoundTrip, InvalidRequests, BodyCenterAndConnectionBoundary, RetryAndIdempotence, FloorLifecycle, OriginalPathsAndSharedChain };
            if (arguments.Length == 1) scenarios = scenarios.Where(value => value.Method.Name == arguments[0]).ToArray();
            if (scenarios.Length == 0) throw new ArgumentException("Unknown scenario");
            int failed = 0;
            foreach (Action scenario in scenarios)
            {
                try { scenario(); Console.WriteLine("PASS " + scenario.Method.Name); }
                catch (Exception error)
                {
                    failed++; while (error is TargetInvocationException && error.InnerException != null) error = error.InnerException;
                    Console.WriteLine(error.Message); Console.WriteLine("SCENARIO " + scenario.Method.Name);
                }
            }
            Console.WriteLine("RESULT scenarios=" + scenarios.Length + " passed=" + (scenarios.Length - failed) + " failed=" + failed);
            Console.WriteLine("BOUNDARY CLR extracted source; Harmony/transport/identity/Fall effects modeled; no game assemblies, Unity execution or WINDOW pairing");
            return failed == 0 ? 0 : 1;
        }
    }
}
