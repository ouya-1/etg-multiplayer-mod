using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public sealed class SpawnCall
        {
            public GameObject prefab;
            public Vector3 position;
            public Quaternion rotation;
        }
        public static readonly List<SpawnCall> spawns = new List<SpawnCall>();
        public static readonly List<string> actions = new List<string>();
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            spawns.Add(new SpawnCall { prefab = prefab, position = position, rotation = rotation });
            actions.Add("spawn");
            return new GameObject();
        }
        public static void Destroy(GameObject value) { }
    }
    public class GameObject : Object { }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static Vector2 one { get { return new Vector2(1f, 1f); } }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
    public struct Quaternion
    {
        public float x, y, z, w;
        public static Quaternion identity { get { return new Quaternion { w = 1f }; } }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
}

public class tk2dSprite { public GameObject gameObject = new GameObject(); }
public class ExplosionData
{
    public bool useDefaultExplosion, forceUseThisRadius, forcePreventSecretWallDamage;
    public bool doDamage, doForce, breakSecretWalls, doDestroyProjectiles, isFreezeExplosion;
    public float damage, damageToPlayer, damageRadius, explosionDelay;
    public void CopyFrom(ExplosionData source) { }
}
public class VfxBoundaryModel
{
    public int calls;
    public void SpawnAtPosition(Vector2 position) { calls++; UnityEngine.Object.actions.Add("vfx"); }
}
public class SkyRocket
{
    public tk2dSprite sprite;
    public bool IgnoreExplosionQueues;
    public ExplosionData ExplosionData = new ExplosionData();
    public VfxBoundaryModel SpawnVfx = new VfxBoundaryModel();
    public GameObject SpawnObject;
}
public class DungeonSettingsModel { public ExplosionData DefaultExplosionData = new ExplosionData(); }
public class DungeonModel { public DungeonSettingsModel sharedSettingsPrefab = new DungeonSettingsModel(); }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public DungeonModel Dungeon = new DungeonModel();
}
public static class Exploder
{
    public static int calls;
    public static void Explode(Vector2 position, ExplosionData data, Vector2 normal, Action begin, bool ignoreQueues)
    {
        calls++;
        UnityEngine.Object.actions.Add("explosion");
    }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; }
    public class Peer { public int assignedSlot; public float lastRx; public PeerHandle handle; public Guid participantId; }
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 151, MsgRocketState = 0x71, MsgRocketEnd = 0x72, MsgRocketAck = 0x73;
        private const int RocketHeaderSize = 80;
        private const float PeerTimeout = 10f;
        private bool IsClient = true, sessionStarted = true, clientReady = true, templateAvailable = true;
        private float rocketSendTimer;
        private readonly Dictionary<int, HostRocket> hostRockets = new Dictionary<int, HostRocket>();
        private readonly Dictionary<int, RocketVisual> rocketVisuals = new Dictionary<int, RocketVisual>();
        private readonly Dictionary<int, RocketEnd> rocketEnds = new Dictionary<int, RocketEnd>();
        private readonly HashSet<int> completedRocketIds = new HashSet<int>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private SkyRocket resolvedTemplate;
        private bool CanCreateEnemyDummies() { return clientReady; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void ObserveRocketFrame(HostRocket entry) { }
        private void QueueRocketEnd(RocketFrame frame) { }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private void SendWorldPacket(byte[] packet, PeerHandle source) { sent.Add(packet); }
        private static byte[] BuildPickupControl(byte type, int id) { return new byte[] { type }; }
        private SkyRocket ResolveRocketTemplate(RocketFrame frame) { return templateAvailable ? resolvedTemplate : null; }
        private static void DrawRocketVisual(RocketVisual visual, float dt) { }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static EtgMultiplayerPlugin Client(bool spawnObject)
        {
            UnityEngine.Object.spawns.Clear();
            UnityEngine.Object.actions.Clear();
            Exploder.calls = 0;
            Time.unscaledTime = 0f;
            return new EtgMultiplayerPlugin { resolvedTemplate = new SkyRocket {
                SpawnObject = spawnObject ? new GameObject() : null } };
        }
        private static RocketFrame Frame(int id, byte flags)
        {
            return new RocketFrame { id = id, sequence = 1, flags = flags, phase = 2,
                position = new Vector3(40f, 50f, 7f), target = new Vector2(6f, 9f),
                sprite = 1, markerSprite = 1, radius = 3f, damage = .5f, delay = .1f,
                template = "DraGun_SkyBoulder", ownerGuid = "" };
        }
        private static void DirectLandingCases()
        {
            EtgMultiplayerPlugin client = Client(true);
            GameObject expected = client.resolvedTemplate.SpawnObject;
            client.ApplyRocketLanding(Frame(1, 6), client.resolvedTemplate);
            Check(UnityEngine.Object.spawns.Count == 1, "landing invokes one serialized SpawnObject");
            UnityEngine.Object.SpawnCall spawn = UnityEngine.Object.spawns.Count == 1 ? UnityEngine.Object.spawns[0] : null;
            Check(spawn != null && ReferenceEquals(spawn.prefab, expected), "landing uses original template object");
            Check(spawn != null && spawn.position.x == 6f && spawn.position.y == 9f && spawn.position.z == 0f,
                "spawn uses terminal target not in-flight position");
            Check(spawn != null && spawn.rotation.x == 0f && spawn.rotation.y == 0f && spawn.rotation.z == 0f && spawn.rotation.w == 1f,
                "spawn keeps original identity rotation");
            Check(string.Join(",", UnityEngine.Object.actions.ToArray()) == "explosion,vfx,spawn", "original landing side-effect order retained");
            Check(client.rocketLandingsApplied == 1 && ReferenceEquals(client.resolvedTemplate.SpawnObject, expected),
                "one landing counted and template unchanged");

            client = Client(true);
            client.ApplyRocketLanding(Frame(2, 2), client.resolvedTemplate);
            Check(UnityEngine.Object.spawns.Count == 1 && Exploder.calls == 0, "nonexplosive landing still spawns object");
            client = Client(true);
            client.resolvedTemplate.ExplosionData = null;
            client.resolvedTemplate.SpawnVfx = null;
            client.ApplyRocketLanding(Frame(3, 6), client.resolvedTemplate);
            Check(UnityEngine.Object.spawns.Count == 1 && Exploder.calls == 0,
                "missing explosion data and VFX do not suppress SpawnObject");
            client = Client(false);
            client.ApplyRocketLanding(Frame(4, 6), client.resolvedTemplate);
            Check(UnityEngine.Object.spawns.Count == 0 && Exploder.calls == 1 && client.resolvedTemplate.SpawnVfx.calls == 1,
                "null SpawnObject keeps original explosion and VFX");
        }
        private static void TerminalConsumerCases()
        {
            EtgMultiplayerPlugin client = Client(true);
            byte[] packet = BuildRocketPacket(MsgRocketEnd, Frame(10, 6));
            client.HandleRocketEnd(packet);
            Check(client.rocketEnds.Count == 1 && UnityEngine.Object.spawns.Count == 0,
                "terminal receive queues without invoking native landing");
            client.HandleRocketEnd(packet);
            Check(client.rocketEnds.Count == 1, "duplicate pending terminal does not add a second landing");
            client.TickRocketSync(.01f);
            Check(UnityEngine.Object.spawns.Count == 1 && client.rocketLandingsApplied == 1
                && client.completedRocketIds.Contains(10) && client.rocketEnds.Count == 0,
                "real tick consumes landed terminal exactly once");
            client.HandleRocketEnd(packet);
            client.TickRocketSync(.01f);
            RocketFrame newer = Frame(10, 6);
            newer.sequence = 2;
            client.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd, newer));
            client.TickRocketSync(.01f);
            Check(UnityEngine.Object.spawns.Count == 1 && client.sent.Count == 3,
                "completed terminal re-ACKs without re-instantiation");

            client = Client(true);
            client.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd, Frame(11, 4)));
            client.TickRocketSync(.01f);
            Check(UnityEngine.Object.spawns.Count == 0 && client.rocketLandingsApplied == 0
                && client.completedRocketIds.Contains(11) && client.sent.Count == 1,
                "nonlanded air death retires without a circle");

            client = Client(true);
            client.templateAvailable = false;
            packet = BuildRocketPacket(MsgRocketEnd, Frame(12, 2));
            client.HandleRocketEnd(packet);
            client.TickRocketSync(.01f);
            Check(UnityEngine.Object.spawns.Count == 0 && client.rocketEnds.Count == 1
                && !client.completedRocketIds.Contains(12), "missing template preserves pending landing");
            client.templateAvailable = true;
            Time.unscaledTime = .2f;
            client.TickRocketSync(.01f);
            Check(UnityEngine.Object.spawns.Count == 0, "existing template retry interval retained");
            Time.unscaledTime = .3f;
            client.TickRocketSync(.01f);
            client.HandleRocketEnd(packet);
            client.TickRocketSync(.01f);
            Check(UnityEngine.Object.spawns.Count == 1 && client.completedRocketIds.Contains(12)
                && client.rocketEnds.Count == 0, "late template resolves and duplicate terminal stays once");

            client = Client(true);
            client.clientReady = false;
            client.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd, Frame(13, 2)));
            client.TickRocketSync(.01f);
            Check(UnityEngine.Object.spawns.Count == 0 && client.rocketEnds.Count == 1,
                "existing scene gate defers pending landing");
            client.clientReady = true;
            client.TickRocketSync(.01f);
            Check(UnityEngine.Object.spawns.Count == 1, "ready tick consumes deferred landing");
        }
        private static void ActiveAllocationCase()
        {
            EtgMultiplayerPlugin client = Client(false);
            client.templateAvailable = false;
            client.rocketVisuals.Add(21, new RocketVisual { frame = Frame(21, 0), template = client.resolvedTemplate });
            client.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd, Frame(22, 2)));
            EtgMultiplayerPlugin host = Client(false);
            host.IsClient = false;
            host.hostRockets.Add(20, new HostRocket { rocket = new SkyRocket(), frame = Frame(20, 0) });
            host.rocketEnds.Add(23, new RocketEnd { frame = Frame(23, 2), nextSend = 1f });
            for (int tick = 0; tick < 200; tick++) { host.TickRocketSync(.05f); client.TickRocketSync(.05f); }
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long before = allocated();
            for (int tick = 0; tick < 10000; tick++) { host.TickRocketSync(.05f); client.TickRocketSync(.05f); }
            long bytes = allocated() - before;
            Console.WriteLine("ROCKET_ACTIVE ticks_per_endpoint=10000 bytes=" + bytes);
            Check(bytes == 0 && client.rocketVisuals.Count == 1 && client.rocketEnds.Count == 1
                && host.hostRockets.Count == 1 && host.rocketEnds.Count == 1, "active lists and pending terminal retries allocate no scratch");
            Time.unscaledTime = 2.01f;
            client.TickRocketSync(0f);
            Check(client.rocketVisuals.Count == 0 && client.rocketEnds.Count == 1, "expiry removes only the timed-out visual");
        }

        public static int Main(string[] args)
        {
            DirectLandingCases();
            TerminalConsumerCases();
            if (args.Length != 0 && args[0] == "--allocation") ActiveAllocationCase();
            Console.WriteLine("ROCKET_LANDING_SPAWN_BOUNDARY_MODEL checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
