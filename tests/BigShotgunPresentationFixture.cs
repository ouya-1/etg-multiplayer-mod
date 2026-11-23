using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        internal bool destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object first, Object second)
        {
            bool firstAlive = !ReferenceEquals(first, null) && !first.destroyed;
            bool secondAlive = !ReferenceEquals(second, null) && !second.destroyed;
            if (!firstAlive || !secondAlive) return !firstAlive && !secondAlive;
            return ReferenceEquals(first, second);
        }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
    }
    public class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public string name;
        public int layer;
        public bool activeInHierarchy;
        public GameObject(string name)
        {
            this.name = name;
            transform = new Transform { gameObject = this };
            components.Add(transform);
        }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T { gameObject = this };
            components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component is T) return component as T;
            return null;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class { return gameObject.GetComponent<T>(); }
    }
    public class Transform : Component
    {
        public Vector3 position, localPosition, localScale = Vector3.one, lossyScale = Vector3.one, eulerAngles;
        public Quaternion rotation;
        private Transform owner;
        public Transform parent
        {
            get { return owner; }
            set { owner = value; }
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public static Vector3 zero { get { return new Vector3(); } }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public struct Quaternion
    {
        public float angle;
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { angle = z }; }
    }
    public class Texture2D : Object { }
    public class Material : Object
    {
        public readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        public void SetTexture(string key, Texture2D value) { textures[key] = value; }
    }
    public class Renderer : Component
    {
        public readonly Material material = new Material();
        public Material sharedMaterial;
    }
    public class tk2dSpriteDefinition { }
    public class tk2dSpriteCollectionData : Object
    {
        public tk2dSpriteDefinition[] spriteDefinitions = new tk2dSpriteDefinition[64];
    }
    public class tk2dBaseSprite : Component
    {
        public tk2dSpriteCollectionData Collection;
        public int spriteId;
        public Renderer renderer = new Renderer();
        public float HeightOffGround;
        public bool automaticallyManagesDepth;
        public void SetSprite(tk2dSpriteCollectionData collection, int id)
        {
            Collection = collection;
            spriteId = id;
        }
        public void SetSprite(int id) { spriteId = id; }
    }
    public class tk2dSprite : tk2dBaseSprite { }
    public static class Time
    {
        public static float unscaledTime;
    }
}

public class AIActor
{
    public tk2dSprite sprite;
    public Texture2D optionalPalette;
    public string EnemyGuid;
}
public class EnemyDatabase
{
    public static readonly Dictionary<string, AIActor> samples = new Dictionary<string, AIActor>();
    public static AIActor GetOrLoadByGuid(string guid)
    {
        AIActor value;
        return samples.TryGetValue(guid, out value) ? value : null;
    }
}
public class Gun { public GameActor CurrentOwner; }
public class GameActor { }
public class PlayerController : GameActor { public Gun CurrentGun; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class BigShotgunController { }

namespace HarmonyLib
{
    public class Harmony
    {
        public void Patch(System.Reflection.MethodInfo method, HarmonyMethod postfix) { }
    }
    public class HarmonyMethod
    {
        public HarmonyMethod(Type type, string method) { }
    }
    public static class AccessTools
    {
        public static System.Reflection.MethodInfo Method(Type type, string name) { return null; }
    }
}

namespace EtgMultiplayer
{
    public struct PeerHandle
    {
        public int Slot;
        public bool IsValid { get { return Slot >= 0; } }
        public bool Equals(PeerHandle other) { return Slot == other.Slot; }
        public override bool Equals(object value) { return value is PeerHandle && Equals((PeerHandle)value); }
        public override int GetHashCode() { return Slot; }
    }
    public enum SendResult { Sent, Dropped, Failed, BufferConsumed, WouldBlock, NotConnected, InvalidPacket }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public int assignedSlot;
            public PeerHandle handle;
            public uint originBinding, connectionGeneration = 1;
            public Guid participantId;
            public bool recoveryRequired, transportRecoveryPending, contentVerified = true, hasIdentity = true;
        }
        private sealed class PlayerShot
        {
            public PlayerShotOwnerLease ownerLease;
            public tk2dSprite visual;
            public AfterImageBoundary afterImage;
        }
        private sealed class AfterImageBoundary { public void Stop() { } }
        private struct OffsetBoundary { public void Reset() { } }
        private bool IsClient, hosting, sessionStarted = true, ClientRecoveryBlocked, hasRosterRevision = true;
        private byte mySlot;
        private const int MaxPeers = 3;
        private int myFloor = 4, hostFloorCounter = 4;
        private uint currentEnvelopeBinding, localOriginBinding = 12, lastRosterEpoch = 1;
        private PeerHandle manualPeer = new PeerHandle { Slot = 100 };
        private Guid wireSessionId = new Guid("11111111-1111-1111-1111-111111111111");
        private uint sessionEpoch = 1;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
        private readonly float[] lastCasingTime = new float[4];
        private readonly Vector2[] lastCasingPosition = new Vector2[4];
        private readonly OffsetBoundary[] playerShotSourceOffset = new OffsetBoundary[4];
        private readonly Dictionary<object, PlayerShot> localPlayerShots = new Dictionary<object, PlayerShot>();
        private readonly List<PlayerShot> pendingPlayerShotReplays = new List<PlayerShot>();
        private readonly Dictionary<uint, float> pendingPlayerShotEnds = new Dictionary<uint, float>();
        private float playerShotTimer;
        private long teammateShotsEnded;
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<PeerHandle> recipients = new List<PeerHandle>();
        private uint LocalOriginBinding() { return localOriginBinding; }
        private void RetirePlayerMeshes(int slot) { }
        private SendResult TrySendTo(byte[] packet, PeerHandle handle)
        {
            sent.Add(packet);
            recipients.Add(handle);
            return SendResult.Sent;
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void LogBoth(string text) { }
        private const byte ProtocolRevision = WireProtocol.Revision;
        private static EtgMultiplayerPlugin Instance;

        private sealed class FixtureAssertion : Exception
        {
            public FixtureAssertion(string message) : base(message) { }
        }
        private static int checks, failures, errors;
        private static readonly Guid Enemy = new Guid("01234567-89ab-cdef-0123-456789abcdef");
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new FixtureAssertion(message);
        }
        private static void Case(string name, Action action)
        {
            checks++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (FixtureAssertion error) { failures++; Console.WriteLine("FAIL " + name + " :: " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " :: " + error); }
        }
        private static BigShotgunFrame Frame(byte slot, uint sequence, bool end)
        {
            return new BigShotgunFrame { Slot = slot, Id = 7, Sequence = sequence, Floor = 4, Enemy = Enemy,
                SpriteId = 42, X = 1, Y = 2, Z = 3, Rotation = 4, ScaleX = .5f, ScaleY = .25f, ScaleZ = 1,
                OffsetX = .1f, OffsetY = .2f, Height = .3f, Layer = 17, End = end };
        }
        private void AdmitIdentity(int slot, uint binding, Peer transport)
        {
            Peer player = new Peer { assignedSlot = slot, originBinding = binding, handle = transport.handle,
                participantId = slot == 0 ? transport.participantId : Guid.NewGuid() };
            remotePlayers[slot] = player;
            identityRosterMask |= (byte)(1 << slot);
            identityAnnouncements[slot] = new IdentityAnnouncementCursor { wire = wireSessionId, epoch = sessionEpoch,
                slot = slot, binding = binding, participant = player.participantId, client = IsClient,
                localSlot = mySlot, localBinding = localOriginBinding, host = manualPeer, source = transport, player = player };
        }
        private static EtgMultiplayerPlugin Client()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            Peer transport = new Peer { assignedSlot = 0, handle = plugin.manualPeer,
                originBinding = 10, participantId = Guid.NewGuid() };
            plugin.peers[plugin.manualPeer] = transport;
            plugin.AdmitIdentity(0, 10, transport);
            plugin.AdmitIdentity(2, 22, transport);
            EnemyDatabase.samples[Enemy.ToString("N")] = Template();
            return plugin;
        }
        private void Receive(BigShotgunFrame frame, uint binding)
        {
            byte[] packet = BigShotgunWire.Build(frame, ProtocolRevision);
            Require(BigShotgunWire.Valid(packet, ProtocolRevision), "fixture packet invalid");
            currentEnvelopeBinding = binding;
            HandleBigShotgunVisual(packet);
        }
        private static AIActor Template()
        {
            AIActor actor = new AIActor { sprite = new tk2dSprite(), optionalPalette = new Texture2D() };
            actor.sprite.Collection = new tk2dSpriteCollectionData();
            return actor;
        }
        private RemoteBigShotgunVisual Live(byte slot)
        {
            RemoteBigShotgunVisual remote;
            Require(remoteBigShotgunCopies.TryGetValue(PlayerShotKey(slot, 7), out remote)
                && remote.Root != null && remote.Sprite != null && !remote.End, "valid client frame was rejected");
            return remote;
        }
        private static EtgMultiplayerPlugin LiveClient(byte slot)
        {
            EtgMultiplayerPlugin client = Client();
            client.Receive(Frame(slot, 1, false), slot == 0 ? 10u : 22u);
            client.Live(slot);
            return client;
        }
        private static void RunBigShotgunPresentation()
        {
            Case("host-shooter", delegate {
                EtgMultiplayerPlugin client = LiveClient(0);
                RemoteBigShotgunVisual remote = client.Live(0);
                Require(!ReferenceEquals(client.peers[client.manualPeer], client.remotePlayers[0])
                    && ReferenceEquals(remote.Origin.peer, client.peers[client.manualPeer])
                    && ReferenceEquals(remote.Owner.owner, client.remotePlayers[0]), "transport and shooter identities were conflated");
                Require(remote.Root.transform.position.x == 1 && remote.Root.transform.localScale.y == .25f
                    && remote.Sprite.spriteId == 42 && remote.Sprite.transform.localPosition.y == .2f
                    && remote.Palette.textures.ContainsKey("_PaletteTex"), "received geometry or palette missing");
            });
            Case("forwarded-shooter", delegate {
                EtgMultiplayerPlugin client = LiveClient(2);
                RemoteBigShotgunVisual remote = client.Live(2);
                Require(ReferenceEquals(remote.Origin.peer, client.peers[client.manualPeer])
                    && ReferenceEquals(remote.Owner.owner, client.remotePlayers[2]) && remote.Owner.binding == 22,
                    "forwarded frame lost shooter binding");
            });
            Case("wrong-shooter-binding", delegate {
                EtgMultiplayerPlugin client = Client(); client.Receive(Frame(2, 1, false), 10);
                Require(client.remoteBigShotgunCopies.Count == 0, "host binding admitted another shooter");
            });
            Case("missing-transport", delegate {
                EtgMultiplayerPlugin client = Client(); client.peers.Clear(); client.Receive(Frame(0, 1, false), 10);
                Require(client.remoteBigShotgunCopies.Count == 0, "missing host connection admitted a frame");
            });
            Case("unadmitted-host", delegate {
                EtgMultiplayerPlugin client = Client(); client.identityAnnouncements[0] = null;
                client.Receive(Frame(2, 1, false), 22);
                Require(client.remoteBigShotgunCopies.Count == 0, "unadmitted host identity admitted a frame");
            });
            Case("departed-shooter", delegate {
                EtgMultiplayerPlugin client = Client(); client.remotePlayers.Remove(2); client.Receive(Frame(2, 1, false), 22);
                Require(client.remoteBigShotgunCopies.Count == 0, "departed shooter admitted a frame");
            });
            Case("wrong-floor", delegate {
                EtgMultiplayerPlugin client = Client(); BigShotgunFrame frame = Frame(0, 1, false); frame.Floor++;
                client.Receive(frame, 10); Require(client.remoteBigShotgunCopies.Count == 0, "other floor admitted a frame");
            });
            Case("local-slot", delegate {
                EtgMultiplayerPlugin client = Client(); client.AdmitIdentity(1, 12, client.peers[client.manualPeer]);
                client.Receive(Frame(1, 1, false), 12);
                Require(client.remoteBigShotgunCopies.Count == 0, "local slot admitted remote copy");
            });
            Case("end-lifecycle", delegate {
                EtgMultiplayerPlugin client = LiveClient(2); RemoteBigShotgunVisual remote = client.Live(2);
                GameObject root = remote.Root; Material palette = remote.Palette;
                client.Receive(Frame(2, 2, true), 22);
                Require(remote.End && remote.Sequence == 2 && remote.Root == null && remote.Sprite == null
                    && root.destroyed && palette.destroyed, "end did not retire root and palette");
                client.Receive(Frame(2, 3, false), 22);
                Require(remote.End && remote.Root == null && client.remoteBigShotgunCopies.Count == 1, "late frame resurrected copy");
            });
            Case("end-first", delegate {
                EtgMultiplayerPlugin client = Client(); client.Receive(Frame(0, 1, true), 10);
                RemoteBigShotgunVisual remote;
                Require(client.remoteBigShotgunCopies.TryGetValue(PlayerShotKey(0, 7), out remote)
                    && remote.End && remote.Root == null, "valid client end was rejected");
                client.Receive(Frame(0, 2, false), 10);
                Require(remote.Root == null && remote.End, "end-first copy resurrected");
            });
            Case("stale-frame", delegate {
                EtgMultiplayerPlugin client = LiveClient(0); BigShotgunFrame frame = Frame(0, 2, false); frame.X = 8;
                client.Receive(frame, 10); client.Receive(Frame(0, 1, false), 10);
                Require(client.Live(0).Sequence == 2 && client.Live(0).Root.transform.position.x == 8, "stale frame overwrote pose");
            });
            Case("leave-retires-copy", delegate {
                EtgMultiplayerPlugin client = LiveClient(2); RemoteBigShotgunVisual remote = client.Live(2);
                GameObject root = remote.Root; Material palette = remote.Palette;
                Peer owner = client.remotePlayers[2]; client.RetirePlayerShotPeer(owner); client.remotePlayers.Remove(2);
                client.TickBigShotgunPresentation();
                Require(root.destroyed && palette.destroyed && client.remoteBigShotgunCopies.Count == 0, "departed copy survived tick");
                client.Receive(Frame(2, 2, true), 22);
                Require(client.remoteBigShotgunCopies.Count == 0, "departed end recreated record");
            });
            Case("slot-rebind", delegate {
                EtgMultiplayerPlugin client = LiveClient(2); GameObject oldRoot = client.Live(2).Root;
                client.AdmitIdentity(2, 33, client.peers[client.manualPeer]); client.Receive(Frame(2, 1, false), 33);
                Require(oldRoot.destroyed && client.Live(2).Owner.binding == 33, "replacement shooter inherited old copy");
            });
            Case("old-end-after-rebind", delegate {
                EtgMultiplayerPlugin client = LiveClient(2);
                client.AdmitIdentity(2, 33, client.peers[client.manualPeer]); client.Receive(Frame(2, 1, false), 33);
                GameObject root = client.Live(2).Root; client.Receive(Frame(2, 9, true), 22);
                Require(ReferenceEquals(root, client.Live(2).Root), "old binding ended replacement copy");
            });
            Case("session-clear", delegate {
                EtgMultiplayerPlugin client = LiveClient(0); RemoteBigShotgunVisual remote = client.Live(0);
                GameObject root = remote.Root; Material palette = remote.Palette; client.ClearBigShotgunPresentation();
                Require(root.destroyed && palette.destroyed && client.remoteBigShotgunCopies.Count == 0
                    && client.bigShotgunVisualSends.Count == 0, "clear retained copy or palette");
            });
            Case("resource-retry", delegate {
                EtgMultiplayerPlugin client = Client(); EnemyDatabase.samples.Clear(); client.Receive(Frame(0, 1, false), 10);
                client.Receive(Frame(0, 2, false), 10);
                Require(client.remoteBigShotgunCopies.Count == 0, "unresolved resources accumulated copies");
                EnemyDatabase.samples[Enemy.ToString("N")] = Template(); client.Receive(Frame(0, 3, false), 10); client.Live(0);
            });
            Case("transport-identity-current", delegate {
                EtgMultiplayerPlugin client = Client(); PlayerShotProductionTarget target = client.CapturePlayerShotTarget(client.peers[client.manualPeer]);
                Require(client.PlayerShotTargetIdentityCurrent(target), "real host target not current");
                client.peers[client.manualPeer].connectionGeneration++;
                Require(!client.PlayerShotTargetIdentityCurrent(target), "old connection generation stayed current");
                target = client.CapturePlayerShotTarget(client.peers[client.manualPeer]);
                client.remotePlayers[0].participantId = Guid.NewGuid();
                Require(!client.PlayerShotTargetIdentityCurrent(target), "changed identity stayed current");
            });
            Case("host-relay-to-client", delegate {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
                Peer shooter = new Peer { assignedSlot = 2, originBinding = 22, participantId = Guid.NewGuid(), handle = new PeerHandle { Slot = 200 } };
                Peer viewer = new Peer { assignedSlot = 1, originBinding = 12, participantId = Guid.NewGuid(), handle = new PeerHandle { Slot = 101 } };
                host.peers[shooter.handle] = shooter; host.peers[viewer.handle] = viewer; host.currentEnvelopeBinding = 22;
                EtgMultiplayerPlugin client = Client();
                host.RelayBigShotgunVisual(BigShotgunWire.Build(Frame(2, 1, false), ProtocolRevision), shooter.handle);
                host.TickBigShotgunPresentation();
                Require(host.sent.Count == 1 && host.recipients[0].Equals(viewer.handle), "relay did not exclude shooter");
                DeliverEnvelope(client, host.sent[0]); client.Live(2);
                host.RelayBigShotgunVisual(BigShotgunWire.Build(Frame(2, 2, true), ProtocolRevision), shooter.handle);
                host.TickBigShotgunPresentation(); DeliverEnvelope(client, host.sent[1]);
                Require(client.remoteBigShotgunCopies[PlayerShotKey(2, 7)].End && host.bigShotgunVisualSends.Count == 0,
                    "relayed end did not close copy and send");
            });
            Case("wrong-relay-slot", delegate {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
                Peer shooter = new Peer { assignedSlot = 2, originBinding = 22, handle = new PeerHandle { Slot = 200 } };
                host.peers[shooter.handle] = shooter; host.currentEnvelopeBinding = 22;
                host.RelayBigShotgunVisual(BigShotgunWire.Build(Frame(0, 1, false), ProtocolRevision), shooter.handle);
                Require(host.remoteBigShotgunCopies.Count == 0 && host.bigShotgunVisualSends.Count == 0, "uplink impersonated host");
            });
            Console.WriteLine("BIG_SHOTGUN_PRESENTATION checks=" + checks + " failures=" + failures + " errors=" + errors);
            if (failures != 0 || errors != 0) Environment.Exit(1);
        }
        private static void DeliverEnvelope(EtgMultiplayerPlugin client, byte[] packet)
        {
            WireEnvelope envelope; string error;
            Require(EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error)
                && envelope.OriginBindingId == 22 && envelope.Scope == WireProtocol.ScopeFloor, "relay lost envelope origin");
            byte[] inner = new byte[envelope.InnerLength];
            Array.Copy(packet, envelope.InnerOffset, inner, 0, inner.Length);
            client.currentEnvelopeBinding = envelope.OriginBindingId;
            client.HandleBigShotgunVisual(inner);
        }
        public static void Main()
        {
            RunBigShotgunPresentation();
        }
    }
}
