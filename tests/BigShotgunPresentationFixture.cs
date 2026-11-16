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
    public class tk2dSpriteCollectionData : Object { }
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
    internal static class EnvelopeCodec
    {
        internal static byte[] Write(byte[] inner, byte scope, ushort floor, uint epoch, Guid session, uint binding)
        {
            return inner;
        }
    }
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
            public uint originBinding;
            public Guid participantId;
        }
        private sealed class PlayerShotOwnerLease
        {
            public Peer owner;
            public object lifetime;
            public PeerHandle host;
            public bool client;
            public Guid session;
            public uint epoch, binding;
            public int floor, slot;
        }
        private sealed class PlayerShotProductionTarget
        {
            public Peer peer;
            public PeerHandle handle;
            public uint sentVersion;
        }
        private bool IsClient, hosting, sessionStarted = true;
        private byte mySlot;
        private int myFloor = 4, hostFloorCounter = 4;
        private uint currentEnvelopeBinding = 11;
        private PeerHandle manualPeer = new PeerHandle { Slot = 0 };
        private Guid wireSessionId = new Guid("11111111-1111-1111-1111-111111111111");
        private uint sessionEpoch = 1;
        private PlayerShotOwnerLease localPlayerShotOwner;
        private readonly Dictionary<int, PlayerShotOwnerLease> playerShotOwners =
            new Dictionary<int, PlayerShotOwnerLease>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();

        private bool PrepareLocalPlayerShotOwner() { return true; }
        private static ulong PlayerShotKey(byte slot, uint id)
        {
            return ((ulong)slot << 32) | id;
        }
        private Peer PlayerShotPeer(int slot)
        {
            Peer peer;
            return remotePlayers.TryGetValue(slot, out peer) ? peer : null;
        }
        private bool TryPlayerShotOwner(int slot, int floor, uint binding, out PlayerShotOwnerLease lease)
        {
            Peer owner = PlayerShotPeer(slot);
            if (owner == null)
            {
                lease = null;
                return false;
            }
            PlayerShotOwnerLease current;
            if (playerShotOwners.TryGetValue(slot, out current))
            {
                lease = current;
                return true;
            }
            lease = new PlayerShotOwnerLease { slot = slot, floor = floor, binding = binding, owner = owner };
            playerShotOwners[slot] = lease;
            return true;
        }
        private PlayerShotProductionTarget CapturePlayerShotTarget(Peer peer)
        {
            return new PlayerShotProductionTarget { peer = peer };
        }
        private bool PlayerShotTargetIdentityCurrent(PlayerShotProductionTarget target) { return target != null && target.peer != null; }
        private bool PlayerShotOwnerCurrent(PlayerShotOwnerLease lease) { return lease != null && lease.owner != null; }
        private SendResult TrySendTo(byte[] packet, PeerHandle handle) { return SendResult.Sent; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void LogBoth(string text) { }
        private const byte ProtocolRevision = WireProtocol.Revision;
        private static EtgMultiplayerPlugin Instance;

        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static BigShotgunFrame Frame(uint sequence, Guid enemy, bool end)
        {
            return new BigShotgunFrame { Slot = 1, Id = 7, Sequence = sequence, Floor = 4, Enemy = enemy,
                SpriteId = 42, X = 1, Y = 2, Z = 3, Rotation = 4, ScaleX = .5f, ScaleY = .25f, ScaleZ = 1,
                OffsetX = .1f, OffsetY = .2f, Height = .3f, Layer = 17, End = end };
        }
        private static EtgMultiplayerPlugin Endpoint()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.remotePlayers[1] = new Peer { assignedSlot = 1, handle = new PeerHandle { Slot = 1 } };
            return plugin;
        }
        private static string GuidKey(Guid value)
        {
            return value.ToString("N");
        }
        private static AIActor Template()
        {
            AIActor actor = new AIActor { sprite = new tk2dSprite(), optionalPalette = new Texture2D() };
            actor.sprite.Collection = new tk2dSpriteCollectionData();
            return actor;
        }
        private void AcceptFrame(BigShotgunFrame frame)
        {
            PlayerShotOwnerLease lease;
            Peer owner = PlayerShotPeer(frame.Slot);
            if (owner != null && TryPlayerShotOwner(frame.Slot, frame.Floor, currentEnvelopeBinding, out lease))
                ApplyBigShotgunVisual(frame, lease, CapturePlayerShotTarget(owner));
        }
        private static void Accept(EtgMultiplayerPlugin endpoint, BigShotgunFrame frame)
        {
            endpoint.AcceptFrame(frame);
        }
        private void RunBigShotgunPresentation()
        {
            string guid = "01234567-89ab-cdef-0123-456789abcdef";
            Guid enemy = new Guid(guid);
            EtgMultiplayerPlugin client = Endpoint();
            BigShotgunFrame first = Frame(1, Guid.NewGuid(), false);
            client.AcceptFrame(first);
            Check(client.remoteBigShotgunCopies.Count == 0, "unresolved first frame leaves no record");
            client.AcceptFrame(Frame(2, Guid.NewGuid(), false));
            Check(client.remoteBigShotgunCopies.Count == 0, "repeated unresolved frame does not accumulate");
            EnemyDatabase.samples[GuidKey(enemy)] = Template();
            client.AcceptFrame(Frame(3, enemy, false));
            RemoteBigShotgunVisual live;
            Check(client.remoteBigShotgunCopies.TryGetValue(PlayerShotKey(1, 7), out live) && live.Root != null,
                "retry after resource recovery creates one remote root");
            EtgMultiplayerPlugin earlyEnd = Endpoint();
            Accept(earlyEnd, Frame(1, enemy, true));
            RemoteBigShotgunVisual tombstone;
            Check(earlyEnd.remoteBigShotgunCopies.TryGetValue(PlayerShotKey(1, 7), out tombstone)
                && tombstone.End && tombstone.Root == null && tombstone.Sprite == null,
                "end before root resolution leaves a tombstone");
            client.AcceptFrame(Frame(4, enemy, true));
            RemoteBigShotgunVisual ended = client.remoteBigShotgunCopies[PlayerShotKey(1, 7)];
            Check(ended.End && ended.Root == null && ended.Sprite == null, "end destroys root and leaves tombstone");
            client.AcceptFrame(Frame(5, enemy, false));
            Check(client.remoteBigShotgunCopies[PlayerShotKey(1, 7)].Root == null, "late frame cannot resurrect an ended copy");
            client.ClearBigShotgunPresentation();
            Check(client.remoteBigShotgunCopies.Count == 0 && client.bigShotgunVisualSends.Count == 0,
                "session clear removes remote copies and pending sends");
            Console.WriteLine("BIG_SHOTGUN_PRESENTATION checks=" + checks + " failures=" + failures);
            if (failures != 0) Environment.Exit(1);
        }
        public static void Main()
        {
            new EtgMultiplayerPlugin().RunBigShotgunPresentation();
        }
    }
}
