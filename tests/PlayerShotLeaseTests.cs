using System;
using System.Collections.Generic;
using UnityEngine;

// Native Unity objects, resource resolution, transport admission and clocks are
// explicit boundaries. The runner extracts the product's state transitions.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 one { get { return new Vector2(1, 1); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator *(Vector2 v, float n) { return new Vector2(v.x * n, v.y * n); }
        public static Vector2 operator /(Vector2 v, float n) { return new Vector2(v.x / n, v.y / n); }
        public static Vector2 ClampMagnitude(Vector2 v, float n)
        { float length = (float)Math.Sqrt(v.sqrMagnitude); return length > n ? v * (n / length) : v; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0); }
        public static explicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t)
        { t = Math.Max(0, Math.Min(1, t)); return new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t); }
    }
    public struct Quaternion
    {
        public float angle;
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { angle = z }; }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public class Transform
    {
        public Vector3 position, eulerAngles, lossyScale = new Vector3(1, 1, 1);
        public Quaternion rotation;
    }
    public class GameObject
    {
        public bool activeInHierarchy = true, destroyed;
        public int destroys;
        public Action onDestroy;
    }
    public static class Object
    {
        public static void Destroy(GameObject value)
        {
            if (value == null) return;
            value.destroys++;
            value.destroyed = true;
            Action callback = value.onDestroy;
            value.onDestroy = null;
            if (callback != null) callback();
        }
    }
    public class Collider
    {
        private bool value = true;
        public Action onDisable;
        public bool enabled
        {
            get { return value; }
            set { this.value = value; if (!value && onDisable != null) onDisable(); }
        }
    }
    public class Renderer { public bool enabled = true; }
    public class Collection { public int[] spriteDefinitions = new int[4]; }
    public class tk2dBaseSprite
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public Collection Collection = new Collection();
        public Renderer renderer = new Renderer();
        public Vector3 scale = new Vector3(1, 1, 1);
        public Color32 color = new Color32(12, 34, 56, 255);
        public int spriteId = 1, updates;
        public bool FlipX, FlipY, IsPerpendicular;
        public float HeightOffGround;
        public Action onSet;
        public List<Collider> colliders = new List<Collider>();
        public void SetSprite(int id) { spriteId = id; if (onSet != null) onSet(); }
        public void UpdateZDepth() { updates++; }
        public void GetComponents<T>(List<T> output) where T : class
        { output.Clear(); foreach (Collider item in colliders) output.Add(item as T); }
    }
    public class tk2dSprite : tk2dBaseSprite { }
    public class tk2dTiledSprite : tk2dBaseSprite { }
    public static class Time { public static float unscaledTime = 10f; }
    public static class Mathf
    {
        public static float Abs(float x) { return Math.Abs(x); }
        public static float Min(float x, float y) { return Math.Min(x, y); }
        public static float Exp(float x) { return (float)Math.Exp(x); }
        public static int RoundToInt(float x) { return (int)Math.Round(x); }
        public static int Clamp(int x, int min, int max) { return Math.Max(min, Math.Min(max, x)); }
    }
}
public enum CoreDamageTypes { None }
public class BeamController { }
public class PlayerController { }
public class SpeculativeRigidbody { public Vector2 Velocity; }
public class Projectile
{
    public object Owner;
    public bool SkipDistanceElapsedCheck;
    public GameObject gameObject = new GameObject();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public T GetComponent<T>() where T : class { return null; }
}
public class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public static bool HasInstance { get { return true; } }
    public readonly PlayerController PrimaryPlayer = new PlayerController();
}
// #246：渲染/接收路径引用本地 hit-stop 钟；lease 离线路径不推进表现，只给可设值边界。
public static class BraveTime { public static float DeltaTime = 1f / 60f; }
public static class StaticReferenceManager
{
    public static readonly List<Projectile> AllProjectiles = new List<Projectile>();
}
namespace EtgMultiplayer
{
    internal sealed class PlayerShotAfterImage
    {
        internal static PlayerShotAfterImage Create(tk2dBaseSprite template, tk2dSprite visual) { return null; }
        internal void Stop() { }
    }

    public enum SendResult
    { Sent = 0, Dropped = 1, Failed = 2, BufferConsumed = 3, WouldBlock = 4, NotConnected = 5, InvalidPacket = 6 }
    // #246 边界：从 PlayerShots 抽取的字段声明引用这两个 reflection 消息 DTO；reflection 的
    // 原生/消息通道不在本 lease 路径执行，这里只给类型占位（不复制产品逻辑）。
    public sealed class ProjectileReflectionLeaseLookup { }
    public sealed class ProjectileReflectionMessageDelivery { }
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public PeerHandle(int id) { this.id = id; }
        public bool IsValid { get { return id != 0; } }
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return id; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private void RemoveDoctorParticipant(int slot) { }
        // #246：生成路径引用的产品成员在 Mod.cs/Projectiles.cs（不在本编译集），按边界给最小声明。
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private long projectileSnapshotShapeRejected;
        internal static readonly bool replicaJumpCap = true;
        private sealed partial class Peer
        {
            public PeerHandle handle;
            public int assignedSlot;
            public uint originBinding, highestPlayerShotId;
            public uint connectionGeneration = 1;
#if !IDENTITY_ANNOUNCEMENT_PROBE
            public Guid participantId;
#endif
            public Guid incarnationId;
            public bool recoveryRequired, transportRecoveryPending;
            public float lastRx;
        }
        private sealed class Readiness
        {
            public bool allowed = true;
            public bool AllowGameplayRequest() { return allowed; }
            public string StageName { get { return "fixture"; } }
        }
        private sealed class Sent
        {
            public PeerHandle target;
            public byte[] data;
        }
        private enum FloorPacketTraceGate { Epoch, Wire, Floor, PoseRoute, Source, Dispatch }
        private const byte MsgGoopChunk = 0x4E, MsgGoopBaselineBegin = 0x4D,
            MsgGoopBaselineEnd = 0x4F, MsgGoopOps = 0x48, MsgPlayerViewport = 0x7B,
            MsgEnemyDeath = 0xFD;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, Guid> ghostIdentity = new Dictionary<int, Guid>();
        private readonly OriginBindingTable originBindings = new OriginBindingTable();
        private readonly Readiness recoveryReadiness = new Readiness();
        private readonly List<Sent> sent = new List<Sent>();
        private bool IsClient, hosting, sessionStarted = true, ClientRecoveryBlocked;
        private bool gameOverRequested, settlementFinalized;
        private bool TransportReady { get { return true; } }
#if !IDENTITY_ANNOUNCEMENT_PROBE
        private Guid participantId;
#endif
        private uint sessionEpoch = 7, currentEnvelopeBinding, localBinding;
        private Guid wireSessionId = new Guid("1f1b5324-8522-469e-bf1e-455b0c621103");
        private int myFloor = 4, hostFloorCounter = 4;
        private byte mySlot;
        private float replicaPresentationTime = -1f;
        private PeerHandle manualPeer = new PeerHandle(100);
        private long envelopeRejects, envelopeSessionRejects, wireSessionRejects, envelopeFloorRejects;
        private long envChunkEpochRejectsEver, envBeginEpochRejectsEver, envEndEpochRejectsEver;
        private long envDeathEpochRejectsEver, envRemoveEpochRejectsEver, envSessionGoopOpRejects;
        private long envChunkWireRejectsEver, envBeginWireRejectsEver, envEndWireRejectsEver;
        private long envFloorRejectsChunk, envChunkFloorRejectsEver, envBeginFloorRejectsEver;
        private long envEndFloorRejectsEver, envFloorGoopOpRejects, envSrcMismatch;
        private long envSrcMismatchChunk, envChunkToDispatch;
        private Action onCasing, onResolve, onSend, onDescribe;
        private static Action onCreate;
        private static readonly List<tk2dSprite> createdSprites = new List<tk2dSprite>();
        private int casings, missing;
        private void EnsureWireSession() { }
        private uint LocalOriginBinding() { return localBinding; }
        private bool LocalVitalsReady() { return true; }
        private bool CanCreateEnemyDummies() { return true; }
        private void ClearPlayerMeshState() { }
        private void RetirePlayerMeshes(int slot) { }
        private void RemoveRemoteTarget(int slot) { }
        private void WatchProjectile(Projectile projectile) { }
        private void NoteUnknownPlayerShotBody(Projectile projectile) { }
        private void NotePlayerShotVisualMissing(NetworkProjectile frame, string reason) { missing++; }
        private void TickTeammateTrailZone(PlayerShot shot, Vector3 displayed) { }
        private static tk2dBaseSprite PlayerShotSprite(Projectile projectile)
        { return projectile == null ? null : projectile.sprite; }
        private NetworkProjectile DescribePlayerShot(Projectile projectile)
        {
            if (onDescribe != null) onDescribe();
            return new NetworkProjectile { kind = 1, template = 38 };
        }
        // #247 边界：Production.cs 在本编译集整体编入，其对 PlayerShots.cs 末段模型弹成员的引用由这些
        // 最小声明满足（Legacy=true：本 lease 夹具不进入模型续算；发送/收包/租约语义仍用真实产品代码）。
        private static class PlayerShotModel
        {
            internal static readonly bool Legacy = true;
            internal static readonly bool Diag = false;
        }
        private struct LinearShotModel
        {
            internal float time, x, y, z, vx, vy;
            internal void Seed(float anchorTime, float px, float py, float pz, float pvx, float pvy)
            { time = anchorTime; x = px; y = py; z = pz; vx = pvx; vy = pvy; }
            internal void EvalForward(float forward, out float px, out float py, out float pz)
            { px = x + vx * forward; py = y + vy * forward; pz = z; }
            internal float Deviation(float px, float py, float displayTime)
            { float forward = displayTime - time; float dx = px - (x + vx * forward), dy = py - (y + vy * forward); return (float)Math.Sqrt(dx * dx + dy * dy); }
        }
        private enum PlayerShotSendDecision { None, Warmup, Correction, Keepalive, Full }
        private struct PlayerShotSendState
        {
            public bool modelLive, ended, birthSent, warmupPending, appearanceChanged;
            public bool angleChanged, deviationOverThreshold, keepaliveDue, velocityChanged;
        }
        private const float PlayerShotModelKeepaliveSeconds = 0.25f, PlayerShotModelWarmupSeconds = 0.05f;
        private const int PlayerShotModelWarmupCount = 2;
        private static bool PlayerShotModelEligible(NetworkProjectile identity, Projectile prefab, Projectile live) { return false; }
        private Projectile ResolvePlayerShotPrefab(NetworkProjectile frame)
        {
            if (onResolve != null) onResolve();
            return new Projectile();
        }
        private static tk2dSprite CreateRocketSprite(tk2dBaseSprite source, string name)
        {
            tk2dSprite result = new tk2dSprite();
            createdSprites.Add(result);
            if (onCreate != null) onCreate();
            return result;
        }
        private void SpawnRemoteFireCasing(PlayerShot shot) { casings++; if (onCasing != null) onCasing(); }
        private void SendTo(byte[] data, PeerHandle target)
        { sent.Add(new Sent { data = (byte[])data.Clone(), target = target }); if (onSend != null) onSend(); }
        private SendResult TrySendTo(byte[] data, PeerHandle target)
        { SendTo(data, target); return SendResult.Sent; }
        private void BroadcastPacket(byte[] data)
        { foreach (Peer peer in peers.Values) if (peer.assignedSlot > 0) SendTo(data, peer.handle); }
        private void LogBoth(string text)
        {
#if IDENTITY_ANNOUNCEMENT_PROBE
            if (text.StartsWith("Remote slot ", StringComparison.Ordinal))
            {
                identityLogs++;
                if (onIdentityLog != null) onIdentityLog();
            }
#endif
        }
        private void ProfileInvalidPacket(byte type) { }
        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate) { }
        private void ViewportGateRejected(string gate, string detail) { }
        // Body and HUD presentations are outside this shot/identity fixture.
        private readonly HashSet<int> coopSignals = new HashSet<int>();
        private void ReleasePresentation(int slot) { }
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
#if !IDENTITY_ANNOUNCEMENT_PROBE
        private void RetireRemoteIdentity(int slot, Peer expected) { }
        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer player)
        {
            Peer current;
            return player != null && player.originBinding == binding
                && remotePlayers.TryGetValue(slot, out current) && ReferenceEquals(player, current);
        }
        private void ApplyEnvelopedRemotePose(byte[] data, PeerHandle source, WireEnvelope envelope)
        { throw new InvalidOperationException("Pose is outside the shot fixture."); }
#endif
        private static int checks, failures;
        private static void Check(bool condition, string name)
        { checks++; if (!condition) failures++; Console.WriteLine((condition ? "PASS " : "FAIL ") + name); }
        private static Peer Member(int slot, uint binding)
        { return new Peer { assignedSlot = slot, originBinding = binding, handle = new PeerHandle(100 + slot) }; }
        private static EtgMultiplayerPlugin Client(int slot)
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = true, mySlot = (byte)slot, localBinding = (uint)(10 + slot) };
            for (int i = 0; i < 4; i++) if (i != slot) p.remotePlayers[i] = Member(i, (uint)(10 + i));
            p.peers[p.manualPeer] = p.remotePlayers[0];
            return p;
        }
        private static EtgMultiplayerPlugin Host()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { hosting = true, localBinding = 10 };
            for (int i = 1; i < 4; i++) { Peer peer = Member(i, (uint)(10 + i)); p.peers.Add(peer.handle, peer); }
            return p;
        }
        private Projectile Capture(uint id)
        {
#if PLAYER_SHOT_PRODUCTION
            PreparePlayerShotProduction();
            PlayerShotProductionEntry existing;
            if (playerShotProduction.TryGetValue(PlayerShotKey(IsClient ? mySlot : 0, id), out existing)
                && existing.local != null) return existing.local.frame.projectile;
#endif
            Projectile projectile = new Projectile { Owner = GameManager.Instance.PrimaryPlayer };
            projectile.sprite.transform.position = new Vector3(2, 3, 4);
            projectile.specRigidbody.Velocity = new Vector2(5, 6);
            nextPlayerShotId = id - 1;
            CaptureLocalPlayerShot(projectile);
            return projectile;
        }
        private byte[] Frame(uint id)
        {
            Projectile projectile = Capture(id);
            sent.Clear();
#if PLAYER_SHOT_PRODUCTION
            // Admission tests need an exact record set. Production scheduling
            // is exercised by the complete-source production suite.
            return WrapWorldPacket(BuildPlayerShotPacket(new List<PlayerShot> { localPlayerShots[projectile] }, 0, 1, 0u));
#else
            SendPlayerShots(new List<PlayerShot> { localPlayerShots[projectile] }, 0, 1);
            return sent[0].data;
#endif
        }
        private byte[] End(uint id)
        {
            Projectile projectile = Capture(id);
            ForgetLocalPlayerShot(projectile);
            Time.unscaledTime += PlayerShotReplayWindow;
            sent.Clear();
            TickPlayerShots(0.1f);
            foreach (Sent item in sent) if (item.data[WorldEnvelopeSize + 4] == MsgPlayerShotEnds) return item.data;
            throw new InvalidOperationException("Actual TickPlayerShots did not produce an end.");
        }
        private byte[] Frames(params uint[] ids)
        {
            List<PlayerShot> shots = new List<PlayerShot>();
            foreach (uint id in ids) shots.Add(localPlayerShots[Capture(id)]);
            sent.Clear();
#if PLAYER_SHOT_PRODUCTION
            return WrapWorldPacket(BuildPlayerShotPacket(shots, 0, shots.Count, 0u));
#else
            SendPlayerShots(shots, 0, shots.Count);
            return sent[0].data;
#endif
        }
        private byte[] Ends(params uint[] ids)
        {
            foreach (uint id in ids) ForgetLocalPlayerShot(Capture(id));
            Time.unscaledTime += PlayerShotReplayWindow;
            sent.Clear();
            TickPlayerShots(0.1f);
            foreach (Sent item in sent) if (item.data[WorldEnvelopeSize + 4] == MsgPlayerShotEnds) return item.data;
            throw new InvalidOperationException("Actual TickPlayerShots did not produce batch ends.");
        }
        private static byte[] Inner(byte[] wrapped)
        {
            byte[] result = new byte[wrapped.Length - WorldEnvelopeSize];
            Array.Copy(wrapped, WorldEnvelopeSize, result, 0, result.Length);
            return result;
        }
        private byte[] Rewrap(byte[] inner, uint binding)
        { return EnvelopeCodec.Write(inner, WireProtocol.ScopeOf(inner[4]), (ushort)myFloor, sessionEpoch, wireSessionId, binding); }
        private static bool Has(EtgMultiplayerPlugin p, int slot, uint id)
        { return p.teammateShots.ContainsKey(PlayerShotKey(slot, id)); }
        private static void Receive(EtgMultiplayerPlugin receiver, byte[] packet, int source)
        {
            receiver.HandleWorldEnvelope(packet, new PeerHandle(source));
#if PLAYER_SHOT_PRODUCTION
            if (!receiver.IsClient)
            {
                Time.unscaledTime += 0.06f;
                receiver.TickPlayerShots(0.06f);
            }
#endif
        }
        private static void SetFloor(EtgMultiplayerPlugin p, int floor)
        { p.myFloor = p.hostFloorCounter = floor; }
        private static void RouteChecks()
        {
            Time.unscaledTime = 10;
            EtgMultiplayerPlugin sender = Client(1), host = Host(), observer = Client(2);
            byte[] packet = sender.Frame(1);
            WireEnvelope envelope; string error;
            bool valid = EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error);
            Check(valid && envelope.Scope == WireProtocol.ScopeFloor && envelope.Floor == 4,
                "producer uses floor envelope");
            byte[] inner = Inner(packet);
            Check(inner.Length == 24 + PlayerShotRecordSize && BitConverter.ToInt32(inner, 12) == 4
                && BitConverter.ToUInt32(inner, 16) == 11, "producer carries exact inner floor and origin");
            inner[5] = 3;
            packet = sender.Rewrap(inner, 11);
            Receive(host, packet, 101);
            Check(Has(host, 1, 1) && !Has(host, 3, 1), "host canonicalizes slot from accepted connection");
            Check(host.sent.Count == 2 && host.sent.TrueForAll(delegate(Sent item) { return item.target.id != 101; }),
                "relay excludes originating connection and retains third player");
            byte[] relayed = host.sent[0].data;
            EnvelopeCodec.TryRead(relayed, relayed.Length, out envelope, out error);
            Check(envelope.OriginBindingId == 11 && envelope.Scope == WireProtocol.ScopeFloor,
                "relay preserves originating lease rather than host origin");
            Receive(observer, relayed, 100);
            observer.TickTeammateShots(0.016f);
            Check(Has(observer, 1, 1) && observer.teammateShots[PlayerShotKey(1, 1)].visual != null,
                "producer envelope relay apply render complete path");
            byte[] end = sender.End(1);
            host.sent.Clear();
            Receive(host, end, 101);
            Check(!Has(host, 1, 1) && host.endedTeammateShots.Contains(PlayerShotKey(1, 1))
                && host.sent.Count == 2, "actual end builder reaches host and relay");
            Receive(observer, host.sent[0].data, 100);
            Receive(observer, relayed, 100);
            Check(!Has(observer, 1, 1) && observer.endedTeammateShots.Contains(PlayerShotKey(1, 1)),
                "end remains terminal after duplicate and reordered frame");
            host = Host(); observer = Client(2);
            byte[] hostFrame = host.Frame(17);
            Receive(observer, hostFrame, 100);
            Check(Has(observer, 0, 17), "host owned projectile remains visible");
        }
        private static void NamespaceChecks()
        {
            Time.unscaledTime = 20;
            EtgMultiplayerPlugin sender = Client(1), observer = Client(2);
            byte[] oldFrame = sender.Frame(1), oldEnd = sender.End(1);
            Receive(observer, oldFrame, 100);
            observer.ClearPlayerShotState();
            SetFloor(observer, 5);
            Receive(observer, oldFrame, 100);
            Check(!Has(observer, 1, 1), "delayed old floor frame cannot resurrect after clear");
            Receive(observer, oldEnd, 100);
            Check(observer.endedTeammateShots.Count == 0, "delayed old floor end cannot poison new floor");
            sender = Client(1); observer = Client(2);
            oldFrame = sender.Frame(1); oldEnd = sender.End(1);
            Receive(observer, oldEnd, 100);
            observer.RemoveRemotePlayer(1);
            observer.remotePlayers[1] = Member(1, 21);
            sender.localBinding = 21;
            byte[] newFrame = sender.Frame(1);
            Receive(observer, newFrame, 100);
            Check(Has(observer, 1, 1), "departed owner's end does not block new seat owner id reuse");
            Receive(observer, oldEnd, 100);
            Check(Has(observer, 1, 1), "old owner's end cannot destroy new seat owner");
            observer = Client(2); sender = Client(1);
            oldFrame = sender.Frame(1);
            Receive(observer, oldFrame, 100);
            observer.TickTeammateShots(0.01f);
            GameObject oldVisual = observer.teammateShots[PlayerShotKey(1, 1)].visual.gameObject;
            Receive(observer, Client(3).Frame(8), 100);
            observer.RemoveRemotePlayer(1);
            Check(!Has(observer, 1, 1) && oldVisual.destroyed && Has(observer, 3, 8),
                "roster departure retires only exact owner's visuals immediately");
            EtgMultiplayerPlugin host = Host();
            Receive(host, sender.Frame(2), 101);
            Receive(host, Client(3).Frame(9), 103);
            host.ReleasePeerOrigin(host.peers[new PeerHandle(101)]);
            Check(!Has(host, 1, 2) && Has(host, 3, 9), "connection origin release retires only departing owner");
            observer = Client(2);
            Receive(observer, oldFrame, 100);
            observer.remotePlayers[1] = Member(1, 21);
            sender.localBinding = 21;
            Receive(observer, sender.Frame(1), 100);
            Check(Has(observer, 1, 1) && observer.casings == 2, "replacement peer gets fresh instance without old sequence inheritance");
            Receive(observer, oldFrame, 100);
            Check(observer.casings == 2, "retired origin frame cannot rebind occupied seat");
            foreach (string change in new string[] { "wire", "epoch", "floor", "owner", "binding", "recovery", "session", "host" })
            {
                observer = Client(2); sender = Client(1);
                Receive(observer, sender.Frame(1), 100);
                observer.TickTeammateShots(0.01f);
                GameObject visual = observer.teammateShots[PlayerShotKey(1, 1)].visual.gameObject;
                if (change == "wire") observer.wireSessionId = Guid.NewGuid();
                if (change == "epoch") observer.sessionEpoch++;
                if (change == "floor") observer.myFloor++;
                if (change == "owner") observer.remotePlayers[1] = Member(1, 11);
                if (change == "binding") observer.remotePlayers[1].originBinding = 21;
                if (change == "recovery") observer.ClientRecoveryBlocked = true;
                if (change == "session") observer.sessionStarted = false;
                if (change == "host") observer.manualPeer = new PeerHandle(199);
                observer.TickTeammateShots(0.01f);
                Check(!Has(observer, 1, 1) && visual.destroyed, "render retires stale " + change + " lease");
            }
        }
        private static void AdmissionChecks()
        {
            foreach (string change in new string[] { "unknown", "recovery", "transport-recovery", "barrier", "outer-origin", "inner-origin", "inner-floor" })
            {
                EtgMultiplayerPlugin sender = Client(1), host = Host();
                byte[] packet = sender.Frame(1), inner = Inner(packet);
                int source = 101;
                if (change == "unknown") source = 199;
                if (change == "recovery") host.peers[new PeerHandle(101)].recoveryRequired = true;
                if (change == "transport-recovery") host.peers[new PeerHandle(101)].transportRecoveryPending = true;
                if (change == "barrier") host.recoveryReadiness.allowed = false;
                if (change == "outer-origin") packet = sender.Rewrap(inner, 99);
#if PLAYER_SHOT_LEASE
                if (change == "inner-origin") { Array.Copy(BitConverter.GetBytes(99u), 0, inner, 16, 4); packet = sender.Rewrap(inner, 11); }
                if (change == "inner-floor") { Array.Copy(BitConverter.GetBytes(3), 0, inner, 12, 4); packet = sender.Rewrap(inner, 11); }
#endif
                Receive(host, packet, source);
                Check(host.teammateShots.Count == 0 && host.sent.Count == 0, "host rejects " + change + " before mutation or relay");
            }
            EtgMultiplayerPlugin observer = Client(2), s = Client(1);
            Receive(observer, s.Frame(1), 101);
            Check(observer.teammateShots.Count == 0, "client accepts world packets only from current host");
            foreach (string change in new string[] { "outer-origin", "inner-origin", "inner-floor" })
            {
                observer = Client(2); s = Client(1);
                byte[] packet = s.Frame(1), inner = Inner(packet);
                if (change == "outer-origin") packet = s.Rewrap(inner, 99);
#if PLAYER_SHOT_LEASE
                if (change == "inner-origin") { Array.Copy(BitConverter.GetBytes(99u), 0, inner, 16, 4); packet = s.Rewrap(inner, 11); }
                if (change == "inner-floor") { Array.Copy(BitConverter.GetBytes(3), 0, inner, 12, 4); packet = s.Rewrap(inner, 11); }
#endif
                Receive(observer, packet, 100);
                Check(observer.teammateShots.Count == 0, "client rejects " + change + " before mutation");
            }
            foreach (string change in new string[] { "wire", "epoch", "floor" })
            {
                observer = Client(2); s = Client(1);
                byte[] packet = s.Frame(1);
                if (change == "wire") observer.wireSessionId = Guid.NewGuid();
                if (change == "epoch") observer.sessionEpoch++;
                if (change == "floor") observer.myFloor++;
                Receive(observer, packet, 100);
                Check(observer.teammateShots.Count == 0, "envelope rejects mismatched " + change);
            }
        }
        private static void ReentryChecks()
        {
            Time.unscaledTime = 30;
            EtgMultiplayerPlugin sender = Client(1), observer = Client(2);
            Receive(observer, sender.Frame(1), 100);
            Receive(observer, sender.Frame(2), 100);
            observer.TickTeammateShots(0.01f);
            PlayerShot first = observer.teammateShots[PlayerShotKey(1, 1)];
            PlayerShot stale = observer.teammateShots[PlayerShotKey(1, 2)];
            byte[] replacement = sender.Frame(2);
            EtgMultiplayerPlugin target = observer;
            first.visual.onSet = delegate
            {
                first.visual.onSet = null;
                target.DestroyTeammateShot(PlayerShotKey(1, 2));
                Receive(target, replacement, 100);
            };
            // #246 渲染改为“spriteId 未变则跳过 SetSprite”，回调不再每帧触发；
            // 强制一次 sprite 变化保持本用例“重入回调发生在渲染中”的原意。
            first.frame.spriteId = (ushort)(first.visual.spriteId == 1 ? 2 : 1);
            observer.TickTeammateShots(0.01f);
            Check(Has(observer, 1, 1) && Has(observer, 1, 2)
                && !ReferenceEquals(observer.teammateShots[PlayerShotKey(1, 2)], stale),
                "stale render snapshot cannot retire replacement in same owner lease");
            sender = Client(1); observer = Client(2);
            Receive(observer, sender.Frame(1), 100);
            observer.TickTeammateShots(0.01f);
            GameObject retiring = observer.teammateShots[PlayerShotKey(1, 1)].visual.gameObject;
            SetFloor(sender, 5); SetFloor(observer, 5);
            target = observer;
            retiring.onDestroy = delegate { target.wireSessionId = Guid.NewGuid(); };
            Receive(observer, sender.Frame(2), 100);
            Check(!Has(observer, 1, 2), "retirement callback cannot retag admitted packet into changed wire session");
            sender = Client(1); observer = Client(2);
            byte[] packet = sender.Frame(1);
            target = observer;
            observer.onCasing = delegate { target.onCasing = null; target.ClearPlayerShotState(); };
            Receive(observer, packet, 100);
            Check(observer.teammateShots.Count == 0, "casing callback clear cannot be undone by late dictionary commit");
            foreach (string callback in new string[] { "resolve", "create", "sprite" })
            {
                sender = Client(1); observer = Client(2); target = observer;
                createdSprites.Clear();
                Receive(observer, sender.Frame(1), 100);
                if (callback == "resolve") observer.onResolve = delegate { target.onResolve = null; target.ClearPlayerShotState(); };
                if (callback == "create") onCreate = delegate { onCreate = null; target.ClearPlayerShotState(); };
                if (callback == "sprite")
                {
                    observer.TickTeammateShots(0.01f);
                    PlayerShot spriteShot = observer.teammateShots[PlayerShotKey(1, 1)];
                    spriteShot.visual.onSet = delegate { target.ClearPlayerShotState(); };
                    // #246 跳过未变化的 SetSprite：强制一次变化让 onSet 在渲染内触发（更新计数仍只在创建帧 +1）。
                    spriteShot.frame.spriteId = (ushort)(spriteShot.visual.spriteId == 1 ? 2 : 1);
                }
                observer.TickTeammateShots(0.01f);
                Check(observer.teammateShots.Count == 0 && !observer.teammateShotScratchInUse
                    && observer.scratchTeammateShotSnapshot.Count == 0, callback + " callback cannot revive cleared shot or leak scratch");
                Check(createdSprites.TrueForAll(delegate(tk2dSprite sprite)
                    { return sprite.gameObject.destroyed && sprite.gameObject.destroys == 1
                        && (callback != "sprite" || sprite.updates == 1); }),
                    callback + " callback leaves no unowned visual or post-retirement update");
            }
        }
        private static void BatchReentryChecks()
        {
            Time.unscaledTime = 40;
            EtgMultiplayerPlugin sender = Client(1), observer = Client(2);
            EtgMultiplayerPlugin target = observer;
            observer.onCasing = delegate { target.onCasing = null; target.ClearPlayerShotState(); };
            Receive(observer, sender.Frames(1, 2), 100);
            Check(observer.teammateShots.Count == 0 && observer.casings == 1,
                "frame batch stops after casing callback retires its lease");
            sender = Client(1); observer = Client(2); target = observer;
            byte[] following = sender.Frame(3);
            observer.onCasing = delegate
            {
                target.onCasing = null;
                Peer owner = target.remotePlayers[1];
                target.RemoveRemotePlayer(1);
                target.remotePlayers[1] = owner;
                Receive(target, following, 100);
            };
            Receive(observer, sender.Frames(1, 2), 100);
            Check(!Has(observer, 1, 1) && !Has(observer, 1, 2) && Has(observer, 1, 3),
                "owner-local retirement stops old batch without retiring replacement lease");
            sender = Client(1); observer = Client(2); target = observer;
            Receive(observer, sender.Frames(1, 2), 100);
            observer.TickTeammateShots(0.01f);
            observer.teammateShots[PlayerShotKey(1, 1)].visual.gameObject.onDestroy =
                delegate { target.ClearPlayerShotState(); };
            Receive(observer, sender.Ends(1, 2), 100);
            Check(observer.teammateShots.Count == 0 && observer.endedTeammateShots.Count == 0,
                "end batch stops after destruction callback retires its lease");
            sender = Client(1); observer = Client(2); target = observer;
            Receive(observer, sender.Frame(1), 100);
            observer.TickTeammateShots(0.01f);
            Peer replacementPeer = Member(1, 21);
            sender.localBinding = 21;
            byte[] replacement = sender.Frame(1);
            observer.teammateShots[PlayerShotKey(1, 1)].visual.gameObject.onDestroy = delegate
            {
                target.remotePlayers[1] = replacementPeer;
                Receive(target, replacement, 100);
            };
            observer.RemoveRemotePlayer(1);
            Peer current;
            Check(observer.remotePlayers.TryGetValue(1, out current) && ReferenceEquals(current, replacementPeer)
                && Has(observer, 1, 1), "roster retirement callback cannot erase replacement peer or shot");
            sender = Client(1); observer = Client(2); target = observer;
            Receive(observer, sender.Frames(1, 2), 100);
            observer.TickTeammateShots(0.01f);
            PlayerShot oldSecond = observer.teammateShots[PlayerShotKey(1, 2)];
            GameObject secondVisual = oldSecond.visual.gameObject;
            EtgMultiplayerPlugin newSender = Client(1);
            newSender.localBinding = 21;
            replacement = newSender.Frame(2);
            replacementPeer = Member(1, 21);
            observer.teammateShots[PlayerShotKey(1, 1)].visual.gameObject.onDestroy = delegate
            {
                target.remotePlayers[1] = replacementPeer;
                Receive(target, replacement, 100);
            };
            observer.RemoveRemotePlayer(1);
            Check(Has(observer, 1, 2) && !ReferenceEquals(observer.teammateShots[PlayerShotKey(1, 2)], oldSecond)
                && secondVisual.destroyed && secondVisual.destroys == 1,
                "owner retirement detaches every old shot before native callbacks can replace another id");
            sender = Client(1);
            EtgMultiplayerPlugin host = Host();
            Receive(host, sender.Frame(1), 101);
            host.TickTeammateShots(0.01f);
            Peer connection = host.peers[new PeerHandle(101)];
            sender.localBinding = 21;
            replacement = sender.Frame(1);
            host.teammateShots[PlayerShotKey(1, 1)].visual.gameObject.onDestroy = delegate
            {
                connection.originBinding = 21;
                Receive(host, replacement, 101);
            };
            host.ReleasePeerOrigin(connection);
            Check(connection.originBinding == 21 && Has(host, 1, 1),
                "origin release callback cannot erase new incarnation binding");
            sender = Client(1); target = sender;
            sender.onDescribe = delegate { target.onDescribe = null; target.ClearPlayerShotState(); };
            sender.Capture(1);
            Check(sender.localPlayerShots.Count == 0,
                "capture stops when native description retires local lease");
        }
        private static void TransportReentryChecks()
        {
            Time.unscaledTime = 50;
            EtgMultiplayerPlugin sender = Client(1), host = Host();
            EtgMultiplayerPlugin target = host;
            host.onCasing = delegate { target.onCasing = null; target.ClearPlayerShotState(); };
            Receive(host, sender.Frame(1), 101);
            Check(host.teammateShots.Count == 0 && host.sent.Count == 0,
                "relay rejects frame retired by its final casing callback");
            sender = Client(1); host = Host(); target = host;
            Receive(host, sender.Frame(1), 101);
            host.TickTeammateShots(0.01f);
            host.sent.Clear();
            host.teammateShots[PlayerShotKey(1, 1)].visual.gameObject.onDestroy =
                delegate { target.ClearPlayerShotState(); };
            Receive(host, sender.End(1), 101);
            Check(host.teammateShots.Count == 0 && host.endedTeammateShots.Count == 0
                && host.sent.Count == 0, "relay rejects end retired by its final destruction callback");
            sender = Client(1); host = Host(); target = host;
            host.onSend = delegate { target.onSend = null; target.ClearPlayerShotState(); };
            Receive(host, sender.Frame(1), 101);
            Check(host.sent.Count == 1 && host.teammateShots.Count == 0,
                "relay stops remaining recipients after lease retirement during send");
            sender = Client(1); host = Host(); target = host;
            host.onSend = delegate
            {
                target.onSend = null;
                target.peers[new PeerHandle(103)] = Member(3, 23);
            };
            bool completed = true;
            try { Receive(host, sender.Frame(1), 101); }
            catch (InvalidOperationException) { completed = false; }
            Check(completed && host.sent.Count == 1 && host.sent[0].target.id == 102,
                "relay does not send old fanout to replacement recipient or invalidate iteration");
            sender = Client(1); target = sender;
            sender.ForgetLocalPlayerShot(sender.Capture(1));
            sender.Capture(2);
            Time.unscaledTime += PlayerShotReplayWindow + 0.1f;
            sender.sent.Clear();
            sender.onSend = delegate { target.onSend = null; SetFloor(target, 5); };
            sender.TickPlayerShots(0.1f);
            Check(sender.sent.Count == 1
                && BitConverter.ToUInt16(sender.sent[0].data, 6) == 4,
                "old pending end cannot be retagged into a floor changed by frame send");
            sender = Client(1);
            EtgMultiplayerPlugin observer = Client(2);
            Receive(observer, sender.Frame(1), 100);
            observer.TickTeammateShots(0.01f);
            GameObject retiring = observer.teammateShots[PlayerShotKey(1, 1)].visual.gameObject;
            SetFloor(sender, 5); SetFloor(observer, 5); target = observer;
            retiring.onDestroy = delegate { target.ClearPlayerShotState(); };
            Receive(observer, sender.Frame(2), 100);
            Check(observer.teammateShots.Count == 0,
                "same metadata clear cannot rebind an admitted packet after retirement callback");
        }
        public static int Main()
        {
#if IDENTITY_ANNOUNCEMENT_PROBE
            return RunIdentityAnnouncements();
#else
            foreach (Action suite in new Action[] { RouteChecks, NamespaceChecks, AdmissionChecks,
                ReentryChecks, BatchReentryChecks, TransportReentryChecks })
            {
                try { suite(); }
                catch (Exception ex)
                {
                    Check(false, "unexpected exception in " + suite.Method.Name);
                    Console.WriteLine(ex.ToString());
                }
            }
            Console.WriteLine("PLAYER-SHOT-LEASE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
#endif
        }
    }
}
