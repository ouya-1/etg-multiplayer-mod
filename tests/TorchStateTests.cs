using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static void Destroy(Object value) { value.destroyed = true; }
    }
    public class Component : Object { public Transform transform = new Transform(); }
    public class Transform : Object { public Vector3 position; }
    public class GameObject : Object { public bool active = true; public void SetActive(bool value) { active = value; } }
    public class Renderer : Object { public bool enabled = true; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static readonly Vector2 zero = new Vector2();
        public Vector2 normalized { get { float length = (float)Math.Sqrt(x * x + y * y); return length == 0 ? zero : new Vector2(x / length, y / length); } }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
    }
    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
    }
    public static class Time { public static float unscaledTime = 10; }
}
public struct IntVector2 { public int x, y; public static readonly IntVector2 Zero = new IntVector2(); }
namespace Dungeonator
{
    public class Dungeon { public RoomHandler Room = new RoomHandler(); }
    public class RoomHandler { public Area area = new Area(); }
    public class Area { public IntVector2 basePosition; }
    public class CellData { public CellVisualData cellVisualData = new CellVisualData(); }
    public class CellVisualData { public GameObject lightObject = new GameObject(); }
}
public static class Conversions
{
    public static RoomHandler GetAbsoluteRoom(this Vector3 value) { return GameManager.Instance.Dungeon.Room; }
    public static Vector3 ToVector3ZUp(this Vector2 value) { return new Vector3(value.x, value.y, 0); }
}
public class GameManager
{
    public static GameManager Instance;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class PlayerController : Component { }
public class FlippableCover : Component { }
public class DraGunRoomPlaceable : Component { }
public class Chest : Component { }
public enum CoreDamageTypes { None = 0, Fire = 4, Water = 32 }
public class Projectile : Component
{
    public Component Owner;
    public CoreDamageTypes damageTypes;
    public Vector2 LastVelocity = new Vector2(3, 4);
}
public class Sprite { }
public class SpeculativeRigidbody : Component
{
    public Projectile projectile;
    public Vector2 UnitCenter = new Vector2(11, 14), UnitBottomCenter = new Vector2(9, 8);
}
public class CollisionData { public SpeculativeRigidbody OtherRigidbody; }
public class GoopDefinition { }
public static class StaticReferenceManager { public static List<DeadlyDeadlyGoopManager> AllGoops; }
public class DeadlyDeadlyGoopManager
{
    public GoopDefinition Definition;
    public int Adds, Ignitions;
    public Vector2 AddCenter, IgniteCenter;
    public float AddRadius, IgniteRadius, Duration;
    public bool SuppressSplashes;
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition definition)
    {
        foreach (DeadlyDeadlyGoopManager manager in StaticReferenceManager.AllGoops)
            if (manager.Definition == definition) return manager;
        DeadlyDeadlyGoopManager result = new DeadlyDeadlyGoopManager { Definition = definition };
        StaticReferenceManager.AllGoops.Add(result);
        return result;
    }
    public void TimedAddGoopCircle(Vector2 center, float radius, float duration = 0.5f, bool suppressSplashes = false)
    { Adds++; AddCenter = center; AddRadius = radius; Duration = duration; SuppressSplashes = suppressSplashes; }
    public void IgniteGoopCircle(Vector2 center, float radius)
    { Ignitions++; IgniteCenter = center; IgniteRadius = radius; }
}
public class Visibility
{
    public readonly HashSet<Renderer> ignored = new HashSet<Renderer>();
    public void AddIgnoredRenderer(Renderer value) { ignored.Add(value); }
    public void RemoveIgnoredRenderer(Renderer value) { ignored.Remove(value); }
}
public class VFXPool
{
    public int Spawns, Clears; public Vector3 Position; public bool Keep; public Sprite Parent;
    public void SpawnAtPosition(Vector3 position, float angle = 0f, object parent = null, object normal = null,
        object velocity = null, object offset = null, bool keep = false, object height = null, Sprite sprite = null)
    { Spawns++; Position = position; Keep = keep; Parent = sprite; }
    public void DestroyAll() { Clears++; }
}
public class ShardCluster
{
    public int Calls; public Vector3 Position; public Vector2 Velocity; public float[] Parameters;
    public void SpawnShards(Vector3 position, Vector2 velocity, float angleMin, float angleMax,
        float startHeight, float verticalSpeed, float scale, object parent)
    { Calls++; Position = position; Velocity = velocity; Parameters = new[] { angleMin, angleMax, startHeight, verticalSpeed, scale }; }
}
public class Animator
{
    public GameObject gameObject = new GameObject(); public Renderer renderer = new Renderer();
    public string Animation, End; public int Plays;
    public T GetComponent<T>() where T : class { return renderer as T; }
    public void Play(string name) { Animation = name; End = "play"; Plays++; }
    public void PlayAndDestroyObject(string name) { Animation = name; End = "destroy"; Plays++; }
    public void PlayAndDisableRenderer(string name) { Animation = name; End = "disable"; Plays++; }
}
public class TorchController : Component
{
    internal bool m_isLit = true;
    public bool canBeRelit = true, anyProjectileBreaks, disappearAfterDouse, createsShardsOnDouse;
    public bool deployGoop, igniteGoop;
    public GoopDefinition goopToDeploy = new GoopDefinition();
    public float goopRadius = 3.25f, igniteRadius = 0.75f;
    public int NativeCalls, Starts;
    public Renderer[] renderers = new[] { new Renderer(), new Renderer() };
    public Visibility visibilityManager = new Visibility(); public CellData Cell = new CellData();
    public Transform douseOffset = new Transform { position = new Vector3(10, 12, 1) };
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(); public Sprite sprite = new Sprite();
    public VFXPool douseVfx = new VFXPool(), sparkVfx = new VFXPool();
    public ShardCluster[] douseShards = new[] { new ShardCluster() }; public Animator flameAnimator = new Animator();
    public string flameAnim = "flame", dousedAnim = "douse";
    public bool IsLit { get { return m_isLit; } }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Start() { Starts++; }
    public void Hit(Projectile projectile)
    { OnEnterTrigger(specRigidbody, null, new CollisionData { OtherRigidbody = new SpeculativeRigidbody { projectile = projectile } }); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnEnterTrigger(SpeculativeRigidbody mySpecRigidbody, SpeculativeRigidbody sourceSpecRigidbody, CollisionData collisionData)
    {
        Projectile projectile = collisionData.OtherRigidbody.projectile;
        if (!projectile) return;
        if (m_isLit)
        {
            sparkVfx.SpawnAtPosition(specRigidbody.UnitCenter);
            if (deployGoop)
                DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(goopToDeploy).TimedAddGoopCircle(specRigidbody.UnitBottomCenter, goopRadius);
            if (igniteGoop)
                foreach (DeadlyDeadlyGoopManager manager in StaticReferenceManager.AllGoops)
                    manager.IgniteGoopCircle(new Vector2(specRigidbody.UnitCenter.x, transform.position.y), igniteRadius);
        }
        AnyCollision(projectile);
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public void BeamCollision(Projectile projectile) { AnyCollision(projectile); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AnyCollision(Projectile projectile)
    {
        NativeCalls++;
        if (m_isLit && ((projectile.damageTypes & CoreDamageTypes.Water) != 0 || anyProjectileBreaks)) m_isLit = false;
        else if (!m_isLit && canBeRelit && (projectile.damageTypes & CoreDamageTypes.Fire) != 0) m_isLit = true;
    }
}
namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 0x4D475445; }
    internal struct FireplaceEvent { internal int Slot; }
    internal struct KickableEvent { internal int Slot; }
    internal static class FireplaceWire
    {
        internal const byte EnvironmentKind = 9;
        internal static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out FireplaceEvent value)
        { value = new FireplaceEvent(); throw new InvalidOperationException("Wrong fireplace route"); }
    }
    internal static class KickableWire
    {
        internal const byte EnvironmentKind = 10;
        internal static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out KickableEvent value)
        { value = new KickableEvent(); throw new InvalidOperationException("Wrong kickable route"); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private sealed class ShrineChestResult { }
        private sealed class CrestOfferingTransaction { }
        private readonly Dictionary<Guid, CrestOfferingTransaction> crestOfferings = new Dictionary<Guid, CrestOfferingTransaction>();
        private int environmentActorSlot;
        private float environmentActorExpiresAt, trapIndexRefreshAt;
        private void RejectCrestOffering(CrestOfferingTransaction transaction) { throw new NotSupportedException("Wrong crest route"); }
        private void BeginCrestOffering(CrestOfferingTransaction transaction, int slot) { throw new NotSupportedException("Wrong crest route"); }
        private byte ApplyBigShotgunRequest(byte[] packet, int slot) { throw new NotSupportedException("Wrong shotgun route"); }
        private void CompleteBigShotgun(uint transaction, byte status) { throw new NotSupportedException("Wrong shotgun route"); }
        private byte ApplyRatTrapdoorRequest(RatTrapdoorMessage value) { throw new NotSupportedException("Wrong trapdoor route"); }
        private void HandleRatMazeInput(byte[] packet, Peer peer) { throw new NotSupportedException("Wrong maze route"); }
        private byte ApplyHangingInteractionRequest(byte[] packet, int slot) { throw new NotSupportedException("Wrong hanging route"); }
        private void ApplyEnvironmentTrapRequest(int id, int slot, uint txn, PeerHandle source, Vector2 position,
            byte direction, byte[] packet, bool retryOnIndexMiss) { throw new NotSupportedException("Wrong trap route"); }
        private byte ApplyNpcBlocknerRequest(byte[] packet, int slot)
        { throw new NotSupportedException("Blockner requests are outside the torch fixture."); }
        private sealed class NpcPersonalVariant { public int source; }
        private static bool IsNpcPersonalReward(Component component) { return false; }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer connection)
        { throw new NotSupportedException("Personal NPC request is outside the torch fixture."); }
        private byte ApplyNpcPersonalVariant(NpcPersonalVariant variant, Guid owner)
        { throw new NotSupportedException("Personal NPC execution is outside the torch fixture."); }
        private void CompleteNpcPersonalVariant(uint request, byte outcome)
        { throw new NotSupportedException("Personal NPC acknowledgement is outside the torch fixture."); }
        public static EtgMultiplayerPlugin Instance;
        private const uint Magic = WireProtocol.Magic;
        private const byte EnvironmentTruthChestUnsealed = 8;
        private const float FireplacePositionWaitSeconds = 0.5f;
        private bool IsClient, hosting, sessionStarted = true, TransportReady = true, HasManualPeer = true;
        private byte mySlot; private int hostFloorCounter = 1; private uint sessionEpoch = 1;
        private GameManager manager = new GameManager();
        private readonly List<TorchBinding> savedBindings = new List<TorchBinding>();
        private readonly List<DeadlyDeadlyGoopManager> goops = new List<DeadlyDeadlyGoopManager>();
        private struct PeerHandle { public int Value; public bool IsValid { get { return Value > 0; } } }
        private sealed class Peer
        {
            public Guid participantId;
            public int assignedSlot = 1, environmentInFlight; public uint connectionGeneration = 1;
            public PeerHandle handle = new PeerHandle { Value = 2 }; public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
        }
        private PeerHandle manualPeer = new PeerHandle { Value = 1 };
        private readonly List<byte[]> sent = new List<byte[]>(), broadcasts = new List<byte[]>();
        private readonly System.Diagnostics.Stopwatch profileClock = System.Diagnostics.Stopwatch.StartNew();
        private bool EnvironmentSceneReady() { return true; }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        private void EnvironmentLogThrottled(string key, string message) { }
        private static double ProfileSeconds(long ticks) { return (double)ticks / System.Diagnostics.Stopwatch.Frequency; }
        private void PerfDeferredWork(double elapsed, string name) { }
        private void PerfBusinessApplied(float startedAt, string name) { }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool IsEnvironmentDirection(byte value) { throw new InvalidOperationException("Wrong flip route"); }
        private static int KickableEnvironmentId(Component value) { throw new InvalidOperationException("Wrong kickable identity"); }
        private static int TableId(FlippableCover value) { throw new InvalidOperationException("Wrong table identity"); }
        private int FrozenEnvironmentIdOf(byte kind, Component value) { throw new InvalidOperationException("Wrong frozen identity"); }
        private void HandleCursePotRequest(byte[] packet, Peer connection) { throw new NotSupportedException("CursePot route is not tested by this fixture"); }
        private byte ApplyFireplaceRequest(byte[] packet, int slot, bool wait) { throw new InvalidOperationException("Wrong fireplace apply"); }
        private byte ApplyKickableRequest(byte[] packet, int slot) { throw new InvalidOperationException("Wrong kickable apply"); }
        private byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent value) { throw new NotSupportedException("DemonFace water route is not tested by this fixture"); }
        private byte ApplyTruthChestRequest(int id)
        { throw new NotSupportedException("Truth chest requests are outside the torch fixture."); }
        private byte ApplyEnvironmentRequest(byte[] packet, int slot, uint transaction, PeerHandle source) { throw new InvalidOperationException("Wrong generic apply"); }
        private bool EnvironmentRequestAnswersWithoutWork(int id, byte kind) { throw new InvalidOperationException("Wrong generic fast path"); }
        private byte ReplyEnvironmentTerminalState(int id, uint transaction, PeerHandle source) { throw new InvalidOperationException("Wrong generic terminal"); }
        private const byte EnvironmentLedgerRetryable = 5;
        private void SettleChestKey(uint txn, byte status) { }
        private bool HasChestKeyEscrow(uint txn) { return false; }
        private void CancelUnsentChestKeys(float now) { }
        private bool TrySendQueuedEnvironmentRequest(byte[] packet) { SendWorldPacket(packet, manualPeer); return true; }
        private static int checks, failures;
        private static void Check(bool passed, string name)
        { checks++; if (!passed) failures++; Console.WriteLine((passed ? "PASS " : "FAIL ") + name); }
        private static void Activate(EtgMultiplayerPlugin plugin)
        {
            if (Instance != null) { Instance.savedBindings.Clear(); Instance.savedBindings.AddRange(torchBindings); }
            torchBindings.Clear(); torchBindings.AddRange(plugin.savedBindings); Instance = plugin; GameManager.Instance = plugin.manager;
            StaticReferenceManager.AllGoops = plugin.goops;
        }
        private static EtgMultiplayerPlugin World(bool client)
        { EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = client, hosting = !client, mySlot = client ? (byte)1 : (byte)0 }; Activate(plugin); return plugin; }
        private static TorchController Torch(bool sconce, bool goop = false)
        {
            TorchController torch = new TorchController { anyProjectileBreaks = sconce, canBeRelit = !sconce,
                createsShardsOnDouse = sconce, deployGoop = goop, igniteGoop = goop };
            torch.transform.position = new Vector3(10, 12, 0); torch.Start(); return torch;
        }
        private static TorchEvent Hit(int id, uint revision, CoreDamageTypes damage)
        { return new TorchEvent { Id = id, Revision = revision, Slot = 1, Request = true, DamageTypes = (int)damage, X = 10, Y = 12, VelocityX = 3, VelocityY = 4 }; }
        private static void WireCases()
        {
            foreach (bool request in new[] { true, false })
            {
                TorchEvent value = Hit(5, 9, CoreDamageTypes.Water);
                if (!request) { value.Request = false; value.DamageTypes = 0; value.Slot = 0; }
                byte[] packet = TorchWire.Build(value, ProtocolRevision); TorchEvent read = TorchWire.Read(packet);
                Check(TorchWire.Valid(packet, ProtocolRevision) && read.Id == 5 && read.Revision == 9 && read.VelocityX == 3
                    && read.VelocityY == 4 && read.Request == request, "wire-roundtrip-" + request);
                foreach (int offset in new[] { 0, 4, 6, 7, 8, 12, 24, 25, 38, 39 })
                {
                    byte[] invalid = (byte[])packet.Clone();
                    invalid[offset] = offset == 8 || offset == 12 ? (byte)0
                        : offset == 7 ? (byte)(ProtocolRevision - 1) : (byte)255;
                    Check(!TorchWire.Valid(invalid, ProtocolRevision), "wire-invalid-" + request + "-" + offset);
                }
                foreach (int offset in new[] { 16, 20, 30, 34 })
                {
                    byte[] invalid = (byte[])packet.Clone(); Array.Copy(BitConverter.GetBytes(float.NaN), 0, invalid, offset, 4);
                    Check(!TorchWire.Valid(invalid, ProtocolRevision), "wire-nan-" + request + "-" + offset);
                }
            }
            Check(!TorchWire.Valid(null, ProtocolRevision) && !TorchWire.Valid(new byte[39], ProtocolRevision), "wire-size");
        }
        private static void FlowCases(bool sconce)
        {
            EtgMultiplayerPlugin host = World(false); TorchController hostTorch = Torch(sconce, !sconce);
            EtgMultiplayerPlugin client = World(true); TorchController clientTorch = Torch(sconce, !sconce);
            clientTorch.Hit(new Projectile { Owner = client.manager.PrimaryPlayer, damageTypes = sconce ? CoreDamageTypes.None : CoreDamageTypes.Water });
            Check(clientTorch.IsLit && clientTorch.NativeCalls == 0 && clientTorch.sparkVfx.Spawns == 1, "client-only-cosmetic-spark-before-authority-" + sconce);
            Check(client.goops.Count == 0, "e1-client-no-goop-on-hit-" + sconce);
            Check(client.sent.Count == 1 && client.pendingEnvironmentRequests.Count == 1, "client-actual-dispatch-" + sconce);
            if (client.sent.Count == 0) return;
            byte[] request = client.sent[0]; Peer peer = new Peer(); Activate(host);
            Check((TorchWire.Read(request).DamageTypes & TorchWire.BeamHitFlag) == 0, "client-trigger-has-no-beam-flag-" + sconce);
            host.HandleEnvironmentRequest(request, peer); host.HandleEnvironmentRequest(request, peer);
            Check(hostTorch.IsLit && peer.environmentLedger.StatusOf(1) == EnvironmentAckBusy && host.pendingHostEnvironmentCount == 1,
                "host-admission-and-duplicate-busy-" + sconce);
            host.TickHostEnvironmentRequests();
            Check(!hostTorch.IsLit && hostTorch.NativeCalls == 0 && host.broadcasts.Count == 1, "host-request-applies-original-state-" + sconce);
            if (!sconce)
            {
                DeadlyDeadlyGoopManager deployed = host.goops.SingleOrDefault();
                Check(deployed != null && deployed.Definition == hostTorch.goopToDeploy && deployed.Adds == 1
                    && deployed.AddCenter.x == 9 && deployed.AddCenter.y == 8 && deployed.AddRadius == 3.25f
                    && deployed.Duration == 0.5f && !deployed.SuppressSplashes, "e1-host-deploy-native-arguments");
                Check(deployed != null && deployed.Ignitions == 1 && deployed.IgniteCenter.x == 11 && deployed.IgniteCenter.y == 12
                    && deployed.IgniteRadius == 0.75f && hostTorch.sparkVfx.Spawns == 1
                    && hostTorch.sparkVfx.Position.x == 11 && hostTorch.sparkVfx.Position.y == 14, "e1-host-ignite-includes-new-goop-and-sparks");
            }
            Check(!hostTorch.renderers[0].enabled && hostTorch.visibilityManager.ignored.Count == 2, "visual-renderers-hidden-" + sconce);
            Check(!hostTorch.Cell.cellVisualData.lightObject.active, "visual-cell-doused-" + sconce);
            Check(hostTorch.douseVfx.Spawns == 1 && hostTorch.douseVfx.Keep && hostTorch.douseVfx.Parent == hostTorch.sprite,
                "visual-douse-vfx-arguments-" + sconce);
            Check(hostTorch.douseShards[0].Calls == (sconce ? 1 : 0), "visual-original-shard-option-" + sconce);
            if (sconce && hostTorch.douseShards[0].Calls > 0)
            {
                ShardCluster shard = hostTorch.douseShards[0];
                Check(shard.Velocity.x == -3 && shard.Velocity.y == -4 && Math.Abs(shard.Position.x - 9.4f) < 0.001f
                    && Math.Abs(shard.Position.y - 11.2f) < 0.001f && shard.Position.z == 1
                    && shard.Parameters.SequenceEqual(new[] { -30f, 30f, 0f, 0.5f, 1f }), "visual-original-shard-vector-and-constants");
            }
            Check(peer.environmentLedger.StatusOf(1) == EnvironmentAckApplied && peer.environmentInFlight == 0, "host-committed-ledger-" + sconce);
            byte[] ack = host.sent.Last(); Activate(client); client.HandleEnvironmentAck(ack);
            Check(client.pendingEnvironmentRequests.Count == 0 && client.environmentRequestAcks == 1, "client-real-ack-handler-" + sconce);
            if (host.broadcasts.Count == 0) return;
            byte[] state = host.broadcasts[0]; Check(TorchWire.Valid(state, ProtocolRevision), "host-state-wire-" + sconce);
            client.HandleTorchState(TorchWire.Read(state)); client.HandleTorchState(TorchWire.Read(state));
            Check(!clientTorch.IsLit && clientTorch.douseVfx.Spawns == 1, "downlink-dedup-douse-" + sconce);
            Activate(host); host.HandleEnvironmentRequest(request, peer); host.TickHostEnvironmentRequests();
            Check(hostTorch.douseVfx.Spawns == 1, "host-transaction-dedup-" + sconce);
            if (!sconce)
                Check(host.goops.Sum(goop => goop.Adds) == 1 && host.goops.Sum(goop => goop.Ignitions) == 1
                    && client.goops.Count == 0, "e1-retry-and-downlink-do-not-repeat-goop");
            int id = EnvironmentId(14, hostTorch); host.ApplyTorchRequest(Hit(id, 2, CoreDamageTypes.Fire));
            Check(hostTorch.IsLit == !sconce, "sconce-canBeRelit-preserved-" + sconce);
            if (!sconce)
            {
                Check(host.goops.Sum(goop => goop.Adds) == 1 && host.goops.Sum(goop => goop.Ignitions) == 1
                    && hostTorch.sparkVfx.Spawns == 1, "e1-relight-does-not-spark-deploy-or-ignite");
                Check(hostTorch.renderers.All(renderer => renderer.enabled) && hostTorch.visibilityManager.ignored.Count == 0
                    && hostTorch.douseVfx.Clears == 1 && hostTorch.flameAnimator.Animation == "flame", "visual-original-relight");
                Check(hostTorch.Cell.cellVisualData.lightObject.active, "visual-cell-relit");
                Activate(client); client.HandleTorchState(TorchWire.Read(host.broadcasts.Last())); client.HandleTorchState(TorchWire.Read(state));
                Check(clientTorch.IsLit && clientTorch.douseVfx.Spawns == 1, "downlink-old-state-does-not-douse");
                Activate(host); host.ApplyTorchRequest(Hit(id, 3, CoreDamageTypes.Water));
                Check(!hostTorch.IsLit && hostTorch.douseVfx.Spawns == 2, "host-second-valid-douse");
            }
        }
        private static Projectile shadowProjectile;
        private static bool IsShadowProjectile(Projectile projectile) { return projectile != null && projectile == shadowProjectile; }
        private static void GoopCases()
        {
            foreach (bool deploy in new[] { false, true })
            {
                EtgMultiplayerPlugin host = World(false); TorchController hostTorch = Torch(false, true);
                hostTorch.deployGoop = deploy; hostTorch.igniteGoop = !deploy;
                DeadlyDeadlyGoopManager existing = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(new GoopDefinition());
                EtgMultiplayerPlugin client = World(true); TorchController clientTorch = Torch(false, true);
                clientTorch.deployGoop = deploy; clientTorch.igniteGoop = !deploy;
                clientTorch.Hit(new Projectile { Owner = client.manager.PrimaryPlayer });
                Check(client.sent.Count == 1 && client.goops.Count == 0, "e1-client-ordinary-lit-hit-dispatched-" + deploy);
                if (client.sent.Count == 0) continue;
                Activate(host);
                Peer peer = new Peer();
                host.HandleEnvironmentRequest(client.sent[0], peer); host.TickHostEnvironmentRequests();
                Check(hostTorch.IsLit && hostTorch.sparkVfx.Spawns == 1 && host.broadcasts.Count == 0
                    && host.goops.Sum(goop => goop.Adds) == (deploy ? 1 : 0) && existing.Ignitions == (deploy ? 0 : 1),
                    "e1-host-ordinary-hit-effects-without-state-change-" + deploy);
                host.HandleEnvironmentRequest(client.sent[0], peer); host.TickHostEnvironmentRequests();
                Check(peer.environmentLedger.StatusOf(1) == EnvironmentAckApplied && hostTorch.sparkVfx.Spawns == 1
                    && host.goops.Sum(goop => goop.Adds) == (deploy ? 1 : 0) && existing.Ignitions == (deploy ? 0 : 1),
                    "e1-host-retry-does-not-repeat-lit-hit-effects-" + deploy);
            }

            EtgMultiplayerPlugin invalidClient = World(true); TorchController torch = Torch(false, true);
            torch.Hit(null);
            torch.Hit(new Projectile { Owner = invalidClient.manager.PrimaryPlayer, destroyed = true });
            torch.Hit(new Projectile { Owner = new PlayerController() });
            torch.Hit(new Projectile());
            Check(invalidClient.sent.Count == 0 && invalidClient.goops.Count == 0 && torch.NativeCalls == 0,
                "e1-client-invalid-and-nonlocal-hits-not-submitted");
            Check(!TorchTriggerPrefix(torch, new CollisionData()), "e1-client-no-other-rigidbody");
            torch.specRigidbody = null;
            Check(!TorchTriggerPrefix(torch, new CollisionData { OtherRigidbody = new SpeculativeRigidbody {
                projectile = new Projectile { Owner = invalidClient.manager.PrimaryPlayer } } }) && invalidClient.sent.Count == 0,
                "e1-client-no-torch-rigidbody");

            EtgMultiplayerPlugin transitionHost = World(false); TorchController transitionTorch = Torch(false, true);
            shadowProjectile = new Projectile { damageTypes = CoreDamageTypes.Water };
            transitionTorch.Hit(shadowProjectile);
            Check(transitionTorch.IsLit && transitionTorch.sparkVfx.Spawns == 0 && transitionHost.goops.Count == 0,
                "host-visual-shadow-does-not-duplicate-remote-trigger");
            shadowProjectile = null;
            TorchController nativeTorch = new TorchController { deployGoop = true, igniteGoop = true };
            CoreDamageTypes both = CoreDamageTypes.Fire | CoreDamageTypes.Water;
            CoreDamageTypes[] damage = { CoreDamageTypes.Fire, both, CoreDamageTypes.None, both, CoreDamageTypes.Water };
            bool[] lit = { true, false, false, true, false };
            int id = EnvironmentId(14, transitionTorch);
            for (int index = 0; index < damage.Length; index++)
            {
                nativeTorch.Hit(new Projectile { damageTypes = damage[index] });
                transitionHost.ApplyTorchRequest(Hit(id, (uint)index + 1, damage[index]));
                Check(transitionTorch.IsLit == lit[index] && transitionTorch.IsLit == nativeTorch.IsLit
                    && transitionTorch.sparkVfx.Spawns == nativeTorch.sparkVfx.Spawns,
                    "e1-host-native-transition-and-pre-hit-sparks-" + index);
            }
        }
        private static void BeamCases()
        {
            EtgMultiplayerPlugin host = World(false); TorchController hostTorch = Torch(false, true);
            DeadlyDeadlyGoopManager goop = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(hostTorch.goopToDeploy);
            EtgMultiplayerPlugin client = World(true); TorchController clientTorch = Torch(false, true);
            Projectile water = new Projectile { Owner = client.manager.PrimaryPlayer, damageTypes = CoreDamageTypes.Water };
            Projectile fire = new Projectile { Owner = client.manager.PrimaryPlayer, damageTypes = CoreDamageTypes.Fire };
            SubmitTorchCollision(clientTorch, water);
            Check(clientTorch.IsLit && clientTorch.NativeCalls == 0 && clientTorch.sparkVfx.Spawns == 0 && client.goops.Count == 0,
                "beam-water-client-waits-without-trigger-effects");
            Check(client.sent.Count == 1 && client.pendingEnvironmentRequests.Count == 1, "beam-water-dispatch");
            if (client.sent.Count == 0) return;
            byte[] request = client.sent[0];
            Check(TorchWire.Valid(request, ProtocolRevision)
                && TorchWire.Read(request).DamageTypes == ((int)CoreDamageTypes.Water | TorchWire.BeamHitFlag), "beam-water-request-flag");
            Peer peer = new Peer(); Activate(host);
            host.HandleEnvironmentRequest(request, peer); host.TickHostEnvironmentRequests();
            Check(!hostTorch.IsLit && hostTorch.douseVfx.Spawns == 1 && peer.environmentLedger.StatusOf(1) == EnvironmentAckApplied
                && host.broadcasts.Count == 1, "beam-water-host-douses");
            Check(goop.Adds == 0 && goop.Ignitions == 0 && hostTorch.sparkVfx.Spawns == 0, "beam-water-host-no-trigger-effects");
            if (host.broadcasts.Count != 1) return;
            Activate(client); client.HandleEnvironmentAck(host.sent.Last()); client.HandleTorchState(TorchWire.Read(host.broadcasts[0]));
            Check(!clientTorch.IsLit && clientTorch.douseVfx.Spawns == 1, "beam-water-state-reaches-client");
            SubmitTorchCollision(clientTorch, water);
            Check(client.sent.Count == 1, "beam-water-doused-does-not-dispatch");

            int beforeRelight = client.sent.Count;
            SubmitTorchCollision(clientTorch, fire);
            Check(client.sent.Count == beforeRelight + 1, "beam-fire-doused-dispatches");
            if (client.sent.Count == beforeRelight) return;
            Activate(host); host.HandleEnvironmentRequest(client.sent.Last(), peer); host.TickHostEnvironmentRequests();
            Check(hostTorch.IsLit && host.broadcasts.Count == 2, "beam-fire-host-relights");
            if (host.broadcasts.Count != 2) return;
            Activate(client); client.HandleEnvironmentAck(host.sent.Last()); client.HandleTorchState(TorchWire.Read(host.broadcasts[1]));
            int afterRelight = client.sent.Count;
            for (int frame = 0; frame < 3; frame++) SubmitTorchCollision(clientTorch, fire);
            Check(clientTorch.IsLit && client.sent.Count == afterRelight, "beam-fire-lit-does-not-dispatch");
            Activate(host);
            for (int index = afterRelight; index < client.sent.Count; index++) host.HandleEnvironmentRequest(client.sent[index], peer);
            host.TickHostEnvironmentRequests();
            Check(goop.Adds == 0 && goop.Ignitions == 0 && hostTorch.sparkVfx.Spawns == 0, "beam-fire-host-no-trigger-effects");
        }
        private static void BranchCases()
        {
            foreach (int branch in Enumerable.Range(0, 5))
            {
                World(false); TorchController torch = Torch(false); torch.disappearAfterDouse = branch < 4;
                torch.canBeRelit = branch >= 2; if (branch == 1 || branch == 3) torch.dousedAnim = "";
                TorchApply(torch, false, new Vector2(3, 4));
                bool expected = branch == 0 ? torch.flameAnimator.End == "destroy" : branch == 1 ? torch.flameAnimator.gameObject.destroyed
                    : branch == 2 ? torch.flameAnimator.End == "disable" : branch == 3 ? !torch.flameAnimator.renderer.enabled
                    : torch.flameAnimator.End == "play";
                Check(expected, "visual-original-animation-branch-" + branch);
            }
            EtgMultiplayerPlugin host = World(false); TorchController local = Torch(false);
            local.Hit(new Projectile { damageTypes = CoreDamageTypes.Water });
            Check(local.NativeCalls == 1 && !local.IsLit && host.broadcasts.Count == 1, "host-local-original-call-and-publish");
            host.torchStates.Clear(); host.TickTorches(); Check(host.broadcasts.Count == 2 && local.NativeCalls == 1, "same-dungeon-network-state-rebuild");
            host.manager.Dungeon = new Dungeon(); Check(host.ApplyTorchRequest(Hit(EnvironmentId(14, local), 1, CoreDamageTypes.Water)) == EnvironmentAckUnknown,
                "old-dungeon-no-binding"); host.TickTorches(); Check(torchBindings.Count == 0, "old-dungeon-pruned");
            EtgMultiplayerPlugin client = World(true); TorchEvent state = new TorchEvent { Id = 1, Revision = 1 };
            TorchController neighbour = Torch(false); state.Id = EnvironmentId(14, neighbour) + 1; client.HandleTorchState(state);
            Check(neighbour.IsLit && neighbour.douseVfx.Spawns == 0, "unknown-id-never-applies-neighbour");
            client = World(true); state.Id = EnvironmentId(14, neighbour); client.HandleTorchState(state);
            TorchController late = Torch(false); client.TickTorches(); Check(!late.IsLit && late.douseVfx.Spawns == 1, "downlink-before-start-binding");
            EtgMultiplayerPlugin offline = World(false); offline.sessionStarted = false; local = Torch(false);
            local.Hit(new Projectile { damageTypes = CoreDamageTypes.Water }); Check(local.NativeCalls == 1 && offline.broadcasts.Count == 0, "offline-original");
            client = World(true); local = Torch(false); local.BeamCollision(new Projectile { damageTypes = CoreDamageTypes.Water });
            Check(local.NativeCalls == 1 && client.sent.Count == 0, "bullet-hook-does-not-patch-native-beam");
            local.deployGoop = true;
            SubmitTorchCollision(local, new Projectile());
            Check(client.sent.Count == 0, "beam-admission-not-expanded-for-goop-only-hits");
            Instance = null;
            Projectile water = new Projectile { damageTypes = CoreDamageTypes.Water };
            TorchController withoutPlugin = new TorchController { deployGoop = true, igniteGoop = true };
            SubmitTorchCollision(withoutPlugin, water, true);
            Check(withoutPlugin.IsLit && withoutPlugin.NativeCalls == 0, "trigger-submit-without-plugin-is-ignored");
            SubmitTorchCollision(withoutPlugin, water);
            Check(!withoutPlugin.IsLit && withoutPlugin.NativeCalls == 1, "beam-without-plugin-keeps-native-collision");
        }
        private static void StaticFacts(string path, string source)
        {
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(path))
            {
                TypeDefinition type = assembly.MainModule.Types.Single(candidate => candidate.FullName == "TorchController");
                MethodDefinition collision = type.Methods.Single(method => method.Name == "AnyCollision");
                foreach (string name in new[] { "OnEnterTrigger", "BeamCollision" })
                    Check(type.Methods.Single(method => method.Name == name).Body.Instructions.Count(instruction => instruction.Operand is MethodReference
                        && ((MethodReference)instruction.Operand).FullName == collision.FullName) == 1, "cecil-one-original-call-" + name);
                string[] triggerCalls = type.Methods.Single(method => method.Name == "OnEnterTrigger").Body.Instructions
                    .Select(instruction => instruction.Operand as MethodReference).Where(method => method != null).Select(method => method.Name).ToArray();
                int spark = Array.IndexOf(triggerCalls, "SpawnAtPosition"), deploy = Array.IndexOf(triggerCalls, "TimedAddGoopCircle");
                int ignite = Array.IndexOf(triggerCalls, "IgniteGoopCircle"), any = Array.IndexOf(triggerCalls, "AnyCollision");
                Check(spark >= 0 && spark < deploy && deploy < ignite && ignite < any, "cecil-native-sparks-deploy-ignite-before-collision");
                Check(collision.Body.Instructions.Any(instruction => instruction.Operand is FieldReference
                    && ((FieldReference)instruction.Operand).Name == "canBeRelit") && collision.Body.Instructions.Any(instruction => instruction.Operand is FieldReference
                    && ((FieldReference)instruction.Operand).Name == "anyProjectileBreaks"), "cecil-original-eligibility-fields");
                foreach (string name in new[] { "SpawnShards", "SpawnAtPosition", "DestroyAll", "PlayAndDestroyObject", "PlayAndDisableRenderer" })
                    Check(collision.Body.Instructions.Any(instruction => instruction.Operand is MethodReference
                        && ((MethodReference)instruction.Operand).Name == name), "cecil-original-visual-branch-" + name);
            }
            string environment = File.ReadAllText(Path.Combine(source, "EtgMultiplayerEnvironment.cs"));
            Check(environment.Contains("InstallTorchHooks(harmony);") && environment.Contains("HandleTorchState(TorchWire.Read(packet));")
                && environment.Contains("TickTorches();") && environment.Contains("torchStates.Clear();")
                && !environment.Contains("torchBindings.Clear();"), "static-install-downlink-tick-network-clear");
            string range = File.ReadAllText(Path.Combine(source, "EtgMultiplayerMidWorldRange.cs"));
            string validation = File.ReadAllText(Path.Combine(source, "EtgMultiplayerPacketValidation.cs"));
            Check(validation.Contains("TryValidateMidWorldRange(") && range.Contains("case MsgEnvironmentState:")
                && range.Contains("data[25] != TorchWire.EnvironmentKind || TorchWire.ValidSlice(data, ProtocolRevision)"), "static-wire-boundary");
        }
        public static int Main(string[] args)
        {
            int unexpected = 0;
            try
            {
                new EtgMultiplayerPlugin().InstallTorchHooks(new Harmony("etgm.tests.torch"));
                WireCases(); FlowCases(false); FlowCases(true); GoopCases(); BeamCases(); BranchCases(); StaticFacts(args[0], args[1]);
            }
            catch (Exception error) { unexpected++; Console.WriteLine("UNEXPECTED " + error); }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " unexpected=" + unexpected + " nativeUnityExecution=false");
            return failures == 0 && unexpected == 0 ? 0 : 1;
        }
    }
}
