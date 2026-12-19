using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) value.destroyed = true; }
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.destroyed;
            bool bn = ReferenceEquals(b, null) || b.destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Component : Object
    {
        private GameObject owner;
        public GameObject gameObject
        {
            get { if (owner == null) owner = new GameObject(); return owner; }
            set { owner = value; }
        }
        internal void Attach(GameObject value) { owner = value; }
        public Transform transform { get { return gameObject.transform; } }
    }
    public class Transform : Component
    {
        public Vector3 position;
    }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        public readonly Transform transform;
        public string name;
        public bool active = true;
        private readonly List<Component> components = new List<Component>();
        public GameObject() { transform = new Transform(); transform.Attach(this); }
        public GameObject(string value) : this() { name = value; }
        public T AddComponent<T>(T component) where T : Component
        {
            component.Attach(this);
            components.Add(component);
            return component;
        }
        public T AddComponent<T>() where T : Component
        {
            return AddComponent((T)Activator.CreateInstance(typeof(T), true));
        }
        public T GetComponent<T>() where T : Component
        {
            foreach (Component component in components)
                if (component != null && component is T) return (T)component;
            return null;
        }
    }
    public static class Time { public static float unscaledTime; }
}

public class Projectile : UnityEngine.MonoBehaviour
{
    public object Owner { get; set; }
}

public class PlayerController { }

public class GameManager
{
    public static GameManager Instance { get; set; }
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer { get; set; }
}

public enum AKRESULT { AK_Fail = 0, AK_Success = 1 }

public static class AkSoundEngine
{
    public static int calls;
    public static string lastName;
    public static UnityEngine.GameObject lastEmitter;
    public static readonly List<string> Posted = new List<string>();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static uint PostEvent(string name, UnityEngine.GameObject emitter)
    {
        calls++; lastName = name; lastEmitter = emitter; Posted.Add(name);
        return 42u;
    }
    public static AKRESULT RegisterGameObj(UnityEngine.GameObject emitter) { return AKRESULT.AK_Success; }
    public static bool IsInitialized() { return true; }
    public static AKRESULT UnregisterGameObj(UnityEngine.GameObject emitter) { return AKRESULT.AK_Success; }
    public static AKRESULT SetObjectPosition(UnityEngine.GameObject emitter,
        float x, float y, float z, float fx, float fy, float fz, float ux, float uy, float uz)
    {
        if (emitter != null) emitter.transform.position = new UnityEngine.Vector3(x, y, z);
        return AKRESULT.AK_Success;
    }
}

namespace EtgMultiplayer
{
    public enum SendResult
    {
        Sent = 0, Dropped = 1, Failed = 2, BufferConsumed = 3, WouldBlock = 4,
        NotConnected = 5, InvalidPacket = 6
    }

    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int Value;
        public PeerHandle(int value) { Value = value; }
        public bool Equals(PeerHandle other) { return Value == other.Value; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return Value; }
    }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient, hosting = true;
        private bool verboseLogs;
        private uint sessionEpoch = 7;
        private byte mySlot;
        private int myFloor = 2;
        private int hostFloorCounter = 2;
        private Guid wireSessionId = Guid.NewGuid();
        private bool HasManualPeer;
        private PeerHandle manualPeer;
        private const int MaxPeers = 3;
        private const byte ProtocolRevision = 140;
        private long pumpOverflow;
        private void LogBoth(string msg) { if (msg != null && msg.StartsWith("[impact-audio] ")) ImpactLines.Add(msg); }
        public readonly List<string> ImpactLines = new List<string>();
        public readonly List<byte[]> StubBroadcast = new List<byte[]>();
        public readonly List<byte[]> StubSent = new List<byte[]>();
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle target)
        {
            StubSent.Add(packet);
            return SendResult.Sent;
        }
        private bool BroadcastWorldPacket(byte[] packet)
        {
            StubBroadcast.Add(packet);
            return true;
        }
        private sealed class Peer
        {
            public int assignedSlot;
            public bool recoveryRequired, transportRecoveryPending;
            public PeerHandle handle;
        }
    }
}

namespace PlayerImpactAudioFixture
{
    internal static class Program
    {
        private static int checks;
        private static readonly List<string> failures = new List<string>();
        private static readonly Type PluginType = typeof(EtgMultiplayer.EtgMultiplayerPlugin);

        private static void Check(bool condition, string name, string detail)
        {
            checks++;
            if (condition) return;
            failures.Add(name + ": " + (detail ?? string.Empty));
        }

        private static object Invoke(object target, string name, params object[] args)
        {
            MethodInfo method = PluginType.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (method == null) throw new MissingMethodException(PluginType.FullName, name);
            return method.Invoke(target, args);
        }

        private static object ReadField(object target, string name)
        {
            FieldInfo field = PluginType.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null) throw new MissingFieldException(PluginType.FullName, name);
            return field.GetValue(target);
        }

        private static void WriteField(object target, string name, object value)
        {
            FieldInfo field = PluginType.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null) throw new MissingFieldException(PluginType.FullName, name);
            field.SetValue(target, value);
        }

        private static long Long(object target, string name) { return Convert.ToInt64(ReadField(target, name)); }
        private static int Int(object target, string name) { return Convert.ToInt32(ReadField(target, name)); }
        private static ushort UShort(object target, string name) { return Convert.ToUInt16(ReadField(target, name)); }
        private static bool Bool(object target, string name) { return Convert.ToBoolean(ReadField(target, name)); }
        private static int QueueCount(object target, string name)
        {
            object queue = ReadField(target, name);
            return Convert.ToInt32(queue.GetType().GetProperty("Count").GetValue(queue, null));
        }

        private static EtgMultiplayer.EtgMultiplayerPlugin NewPlugin(bool client, byte slot, bool hosting)
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
            EtgMultiplayer.EtgMultiplayerPlugin.Instance = plugin;
            WriteField(plugin, "IsClient", client);
            WriteField(plugin, "hosting", hosting);
            WriteField(plugin, "mySlot", slot);
            WriteField(plugin, "sessionStarted", true);
            WriteField(plugin, "sessionEpoch", 7u);
            WriteField(plugin, "wireSessionId", Guid.NewGuid());
            WriteField(plugin, "myFloor", 2);
            WriteField(plugin, "hostFloorCounter", 2);
            WriteField(plugin, "HasManualPeer", client);
            WriteField(plugin, "manualPeer", new EtgMultiplayer.PeerHandle(client ? 1 : 0));
            return plugin;
        }

        private static void Tick(EtgMultiplayer.EtgMultiplayerPlugin plugin, float dt)
        {
            Invoke(plugin, "TickPlayerImpactAudio", dt);
        }

        private static object NewPeer(int assignedSlot)
        {
            Type peerType = PluginType.GetNestedType("Peer", BindingFlags.NonPublic);
            object peer = Activator.CreateInstance(peerType, true);
            peerType.GetField("assignedSlot").SetValue(peer, assignedSlot);
            return peer;
        }

        private static UnityEngine.GameObject LocalProjectile(out Projectile projectile, object owner)
        {
            UnityEngine.GameObject go = new UnityEngine.GameObject("Projectile");
            projectile = new Projectile { Owner = owner };
            go.AddComponent(projectile);
            go.transform.position = new UnityEngine.Vector3(3.5f, -2.25f, 0f);
            return go;
        }

        private static bool installed;
        private static readonly List<string> installLogs = new List<string>();
        private static string installFailure;
        private static void Install(EtgMultiplayer.EtgMultiplayerPlugin plugin)
        {
            if (installed) return;
            installed = true;
            try { Invoke(plugin, "PlayerImpactAudioInstall", new Action<string>(installLogs.Add)); }
            catch (Exception e) { installFailure = e.ToString(); }
        }

        private static string InstallDetail()
        {
            string detail = string.Join(" | ", installLogs.ToArray());
            if (!string.IsNullOrEmpty(installFailure)) detail = detail + " | INSTALL_EXCEPTION=" + installFailure;
            return detail;
        }

        public static void SmokePrefix(object[] __args) { }

        // install 失败时把反射目标/Harmony 环境逐项暴露，避免只看到 captureReady=false。
        private static void TestPreflight()
        {
            Type projectile = AccessTools.TypeByName("Projectile");
            Type manager = AccessTools.TypeByName("GameManager");
            Check(projectile != null, "preflight/Projectile-type", "AccessTools.TypeByName returned null");
            Check(manager != null, "preflight/GameManager-type", "AccessTools.TypeByName returned null");
            if (projectile != null)
                Check(projectile.GetProperty("Owner", BindingFlags.Public | BindingFlags.Instance) != null,
                    "preflight/Projectile.Owner", "public instance property missing");
            if (manager != null)
            {
                Check(manager.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static) != null
                    || manager.GetField("Instance", BindingFlags.Public | BindingFlags.Static) != null,
                    "preflight/GameManager.Instance", "static Instance missing");
                Check(manager.GetProperty("PrimaryPlayer", BindingFlags.Public | BindingFlags.Instance) != null
                    || manager.GetField("PrimaryPlayer", BindingFlags.Public | BindingFlags.Instance) != null,
                    "preflight/GameManager.PrimaryPlayer", "instance PrimaryPlayer missing");
            }
            MethodInfo getComponent = typeof(UnityEngine.GameObject).GetMethod("GetComponent", Type.EmptyTypes);
            Check(getComponent != null && getComponent.IsGenericMethodDefinition,
                "preflight/GetComponent<T>()", "GameObject.GetComponent<T>() missing");
            Check(AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(UnityEngine.GameObject) }) != null,
                "preflight/PostEvent(string,GameObject)", "AkSoundEngine.PostEvent signature missing");
            Check(typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("PlayerImpactAudioPostPrefix",
                BindingFlags.Static | BindingFlags.NonPublic, null,
                new Type[] { typeof(string), typeof(UnityEngine.GameObject) }, null) != null,
                "preflight/prefix-method", "typed PlayerImpactAudioPostPrefix missing");
            try
            {
                MethodInfo post = AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                    new Type[] { typeof(string), typeof(UnityEngine.GameObject) });
                Harmony harmony = new Harmony("etgm.impact.offline.smoke");
                harmony.Patch(post, prefix: new HarmonyMethod(typeof(Program), "SmokePrefix"));
                Check(true, "preflight/harmony-smoke-patch", string.Empty);
            }
            catch (Exception e) { Check(false, "preflight/harmony-smoke-patch", e.ToString()); }
        }

        private static byte[] BuildPacket(byte ownerSlot, ushort generation, uint shotId, ushort ordinal,
            string token, uint sourceMillis, float x, float y)
        {
            EtgMultiplayer.PlayerImpactAudioRecord record;
            record.shotId = shotId;
            record.ordinal = ordinal;
            record.sourceMillis = sourceMillis;
            record.x = x;
            record.y = y;
            record.z = 0f;
            record.token = token;
            return EtgMultiplayer.PlayerImpactAudioWire.Encode(ownerSlot, generation,
                new EtgMultiplayer.PlayerImpactAudioRecord[] { record }, 0, 1,
                (byte)140);
        }

        public static int Main()
        {
            try
            {
                GameObjectForTest();
                TestPreflight();
                TestWire();
                TestCaptureReplay();
                TestDedupAndTtl();
                TestClockOffsetsAndGeneration();
                TestUplinkAndGeneration();
                TestQueueAndRejects();
            }
            catch (Exception e)
            {
                failures.Add("EXCEPTION: " + e);
            }
            foreach (string failure in failures) Console.WriteLine("FAIL " + failure);
            Console.WriteLine("IMPACT_CHECKS " + checks + " FAILURES " + failures.Count);
            if (failures.Count == 0) Console.WriteLine("IMPACT_AUDIO OK");
            return failures.Count == 0 ? 0 : 1;
        }

        private static void GameObjectForTest() { }

        private static void TestWire()
        {
            string token;
            Check(EtgMultiplayer.PlayerImpactAudioWire.TryExtractToken(
                "Play_WPN_ak47_impact_01", out token) && token == "ak47", "wire/token-extract", token);
            Check(!EtgMultiplayer.PlayerImpactAudioWire.TryExtractToken(
                "Play_WPN_bad-name_impact_01", out token), "wire/token-charset", token);
            Check(!EtgMultiplayer.PlayerImpactAudioWire.TryExtractToken("Play_WPN_x_impact_02", out token),
                "wire/token-suffix", token);
            Check(EtgMultiplayer.PlayerImpactAudioWire.BuildEventName("ak47")
                == "Play_WPN_ak47_impact_01", "wire/build-name", string.Empty);

            EtgMultiplayer.PlayerImpactAudioRecord[] records =
                new EtgMultiplayer.PlayerImpactAudioRecord[EtgMultiplayer.PlayerImpactAudioWire.MaxRecords];
            for (int i = 0; i < records.Length; i++)
            {
                records[i].shotId = (uint)(i + 1);
                records[i].ordinal = (ushort)(i + 1);
                records[i].sourceMillis = 1234u;
                records[i].x = 1.5f; records[i].y = -2.5f; records[i].z = 0f;
                records[i].token = "impact" + i;
            }
            byte[] packet = EtgMultiplayer.PlayerImpactAudioWire.Encode(2, 9,
                records, 0, records.Length, (byte)140);
            Check(packet != null && packet.Length == 12 + 15 * 72, "wire/max-length",
                packet == null ? "null" : packet.Length.ToString());
            EtgMultiplayer.PlayerImpactAudioPacket parsed;
            Check(EtgMultiplayer.PlayerImpactAudioWire.TryRead(packet,
                (byte)140, out parsed), "wire/read-max", string.Empty);
            Check(parsed.ownerSlot == 2 && parsed.generation == 9 && parsed.records.Length == 15,
                "wire/header-roundtrip", parsed.ownerSlot + "/" + parsed.generation);
            Check(parsed.records[14].shotId == 15 && parsed.records[14].ordinal == 15
                && parsed.records[14].token == "impact14"
                && parsed.records[14].x == 1.5f, "wire/record-roundtrip", string.Empty);

            byte[] badRevision = (byte[])packet.Clone();
            badRevision[7] = 137;
            Check(!EtgMultiplayer.PlayerImpactAudioWire.Validate(badRevision, 140), "wire/reject-revision", string.Empty);
            byte[] badReserved = (byte[])packet.Clone();
            badReserved[10] = 1;
            Check(!EtgMultiplayer.PlayerImpactAudioWire.Validate(badReserved, 140), "wire/reject-reserved", string.Empty);
            byte[] badFlags = (byte[])packet.Clone();
            badFlags[12 + 7] = 1;
            Check(!EtgMultiplayer.PlayerImpactAudioWire.Validate(badFlags, 140), "wire/reject-flags", string.Empty);
            byte[] badTail = (byte[])packet.Clone();
            badTail[12 + 24 + 20] = (byte)'X';
            Check(!EtgMultiplayer.PlayerImpactAudioWire.Validate(badTail, 140), "wire/reject-token-tail", string.Empty);
            byte[] shortPacket = new byte[packet.Length - 1];
            Array.Copy(packet, shortPacket, shortPacket.Length);
            Check(!EtgMultiplayer.PlayerImpactAudioWire.Validate(shortPacket, 140), "wire/reject-length", string.Empty);
            Check(!EtgMultiplayer.PlayerImpactAudioWire.Validate(null, 140), "wire/reject-null", string.Empty);
        }

        private static void TestCaptureReplay()
        {
            GameManager manager = new GameManager();
            GameManager.Instance = manager;
            PlayerController local = new PlayerController();
            manager.PrimaryPlayer = local;
            EtgMultiplayer.EtgMultiplayerPlugin host = NewPlugin(false, 0, true);
            Install(host);
            Console.WriteLine("INSTALL_LOG " + InstallDetail());
            Check(Bool(host, "playerImpactHooksReady"), "capture/hooks-ready", InstallDetail());
            Check(Bool(host, "playerImpactCaptureReady"), "capture/install", InstallDetail());
            Projectile projectile;
            UnityEngine.GameObject go = LocalProjectile(out projectile, local);
            UnityEngine.Time.unscaledTime = 10f;
            AkSoundEngine.PostEvent("Play_WPN_ak47_impact_01", go);
            Check(Long(host, "playerImpactCaptured") == 1, "capture/local-owner", Long(host, "playerImpactCaptured").ToString());
            Check(QueueCount(host, "playerImpactSendQueue") == 1, "capture/queued", string.Empty);
            AkSoundEngine.PostEvent("Play_WPN_ak47_fire_01", go);
            Check(Long(host, "playerImpactCaptured") == 1, "capture/non-impact-name-ignored", string.Empty);
            AkSoundEngine.PostEvent("Play_WPN_bad-name_impact_01", go);
            Check(Long(host, "playerImpactNameRejected") == 1, "capture/name-rejected", string.Empty);
            Projectile enemy;
            object otherOwner = new PlayerController();
            UnityEngine.GameObject enemyGo = LocalProjectile(out enemy, otherOwner);
            AkSoundEngine.PostEvent("Play_WPN_ak47_impact_01", enemyGo);
            Check(Long(host, "playerImpactOwnerRejected") == 1, "capture/owner-rejected", string.Empty);
            AkSoundEngine.PostEvent("Play_WPN_ak47_impact_01", new UnityEngine.GameObject("plain"));
            Check(Long(host, "playerImpactCaptured") == 1, "capture/non-projectile-ignored", string.Empty);
            GameManager.Instance = null;
            AkSoundEngine.PostEvent("Play_WPN_ak47_impact_01", go);
            Check(Long(host, "playerImpactCaptured") == 1 && Long(host, "playerImpactOwnerRejected") == 2,
                "capture/no-manager-rejected", string.Empty);
            GameManager.Instance = manager;

            Tick(host, 0.016f);
            Check(host.ImpactLines.Count == 0, "diag/quiet-mode-does-not-log", string.Empty);
            WriteField(host, "verboseLogs", true);
            Invoke(host, "PlayerImpactTickDiagnostics");
            Check(host.StubBroadcast.Count == 1, "host/broadcast-once", host.StubBroadcast.Count.ToString());
            Check(Long(host, "playerImpactSent") == 1 && Long(host, "playerImpactPackets") == 1, "host/sent-count", string.Empty);
            byte[] packet = host.StubBroadcast[0];
            EtgMultiplayer.PlayerImpactAudioPacket parsed;
            Check(EtgMultiplayer.PlayerImpactAudioWire.TryRead(packet, 140, out parsed)
                && parsed.ownerSlot == 0 && parsed.generation >= 1 && parsed.records.Length == 1
                && parsed.records[0].token == "ak47" && parsed.records[0].ordinal == 1
                && parsed.records[0].x == 3.5f && parsed.records[0].y == -2.25f,
                "host/packet-shape", string.Empty);

            EtgMultiplayer.EtgMultiplayerPlugin client = NewPlugin(true, 1, false);
            UnityEngine.Time.unscaledTime = 10.02f;
            Tick(client, 0.001f);
            Invoke(client, "HandlePlayerImpactAudio", packet);
            Check(Long(client, "playerImpactRecv") == 1, "client/recv", string.Empty);
            int before = AkSoundEngine.calls;
            Tick(client, 0.016f);
            Check(Long(client, "playerImpactPlayed") == 1, "client/played", string.Empty);
            Check(AkSoundEngine.calls > before && AkSoundEngine.lastName == "Play_WPN_ak47_impact_01",
                "client/replay-name", AkSoundEngine.lastName);
            Check(Long(client, "playerImpactCaptured") == 0, "client/replay-not-recaptured", string.Empty);
            Check(host.ImpactLines.Count == 1 && host.ImpactLines[0].Contains("captured=1"),
                "diag/first-tick-emits-fixed-schema", host.ImpactLines.Count.ToString());
        }

        private static void TestDedupAndTtl()
        {
            GameManager manager = new GameManager();
            GameManager.Instance = manager;
            manager.PrimaryPlayer = new PlayerController();
            EtgMultiplayer.EtgMultiplayerPlugin client = NewPlugin(true, 1, false);
            Install(client);
            UnityEngine.Time.unscaledTime = 20f;
            Tick(client, 0.001f);
            uint now = 20000u;
            byte[] fresh = BuildPacket(0, 4, 100u, 1, "ak47", now, 1f, 2f);
            Invoke(client, "HandlePlayerImpactAudio", fresh);
            Tick(client, 0.016f);
            Check(Long(client, "playerImpactPlayed") == 1, "dedup/play-first", string.Empty);
            Invoke(client, "HandlePlayerImpactAudio", fresh);
            Check(Long(client, "playerImpactRecvDup") == 1, "dedup/duplicate", string.Empty);
            Tick(client, 0.016f);
            Check(Long(client, "playerImpactPlayed") == 1, "dedup/no-double-play", string.Empty);
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(0, 4, 100u, 2, "ak47", now, 1f, 2f));
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(0, 4, 100u, 1, "ak47", now, 1f, 2f));
            Check(Long(client, "playerImpactRecvOutOfOrder") == 1, "dedup/out-of-order", string.Empty);
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(0, 3, 100u, 9, "ak47", now, 1f, 2f));
            Check(Long(client, "playerImpactRecvOldBinding") == 1, "dedup/old-generation", string.Empty);
            // TTL 口径：同一 generation 内先锚定 offset（首样本只锚定/仍会播放），再发明显更老的
            // sourceMillis 才判 stale；不把 generation 首包（Reset 后重新锚定）当 stale 断言。
            UnityEngine.Time.unscaledTime = 25f;
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(0, 4, 101u, 1, "ak47", 25000u, 1f, 2f));
            Tick(client, 0.016f);
            long staleBefore = Long(client, "playerImpactRecvStale");
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(0, 4, 102u, 1, "ak47", 20000u, 1f, 2f));
            Tick(client, 0.016f);
            Check(Long(client, "playerImpactRecvStale") == staleBefore + 1, "dedup/ttl-stale",
                staleBefore + "->" + Long(client, "playerImpactRecvStale"));
            byte[] own = BuildPacket(1, 4, 103u, 1, "ak47", 25000u, 1f, 2f);
            Invoke(client, "HandlePlayerImpactAudio", own);
            Check(Long(client, "playerImpactRecvOwnSlot") == 1, "dedup/own-slot", string.Empty);
        }

        private static void TestClockOffsetsAndGeneration()
        {
            GameManager manager = new GameManager();
            GameManager.Instance = manager;
            manager.PrimaryPlayer = new PlayerController();
            EtgMultiplayer.EtgMultiplayerPlugin client = NewPlugin(true, 1, false);
            Install(client);
            UnityEngine.Time.unscaledTime = 30f;
            Tick(client, 0.001f);
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(0, 4, 200u, 1, "ak47", 29990u, 1f, 2f));
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(2, 4, 200u, 1, "ak47", 30010u, 1f, 2f));
            Tick(client, 0.016f);
            Check(Long(client, "playerImpactPlayed") == 2, "clock-offsets/positive-and-negative-seeds", string.Empty);

            UnityEngine.Time.unscaledTime = 30.4f;
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(0, 4, 201u, 1, "ak47", 29990u, 1f, 2f));
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(2, 4, 201u, 1, "ak47", 30010u, 1f, 2f));
            Tick(client, 0.016f);
            Check(Long(client, "playerImpactPlayed") == 4, "clock-offsets/both-signs-fresh-within-ttl", string.Empty);

            long staleBefore = Long(client, "playerImpactRecvStale");
            UnityEngine.Time.unscaledTime = 30.6f;
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(0, 4, 202u, 1, "ak47", 29990u, 1f, 2f));
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(2, 4, 202u, 1, "ak47", 30010u, 1f, 2f));
            Tick(client, 0.016f);
            Check(Long(client, "playerImpactRecvStale") == staleBefore + 2,
                "clock-offsets/both-signs-expire-after-ttl", string.Empty);

            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(0, 5, 203u, 1, "ak47", 30610u, 1f, 2f));
            Tick(client, 0.016f);
            Check(Long(client, "playerImpactPlayed") == 5, "clock-offsets/new-generation-reseeds-negative", string.Empty);
            staleBefore = Long(client, "playerImpactRecvStale");
            Invoke(client, "HandlePlayerImpactAudio", BuildPacket(0, 5, 204u, 1, "ak47", 30100u, 1f, 2f));
            Tick(client, 0.016f);
            Check(Long(client, "playerImpactRecvStale") == staleBefore + 1,
                "clock-offsets/new-generation-estimate-controls-ttl", string.Empty);
        }

        private static void TestUplinkAndGeneration()
        {
            GameManager manager = new GameManager();
            GameManager.Instance = manager;
            manager.PrimaryPlayer = new PlayerController();
            EtgMultiplayer.EtgMultiplayerPlugin host = NewPlugin(false, 0, true);
            Install(host);
            UnityEngine.Time.unscaledTime = 30f;
            Tick(host, 0.001f);
            byte[] clientPacket = BuildPacket(1, 6, 7u, 1, "ak47", 30000u, -3f, 4f);
            int broadcasts = host.StubBroadcast.Count;
            Invoke(host, "HandlePlayerImpactAudioUplink", clientPacket, NewPeer(1));
            Check(host.StubBroadcast.Count == broadcasts + 1, "uplink/relay", string.Empty);
            Check(Long(host, "playerImpactRecv") == 1, "uplink/local-recv", string.Empty);
            Tick(host, 0.016f);
            Check(Long(host, "playerImpactPlayed") == 1, "uplink/local-play", string.Empty);
            Invoke(host, "HandlePlayerImpactAudioUplink",
                BuildPacket(2, 6, 8u, 1, "ak47", 30000u, 0f, 0f), NewPeer(1));
            Check(Long(host, "playerImpactRecvOldBinding") == 1, "uplink/source-slot-mismatch", string.Empty);

            EtgMultiplayer.EtgMultiplayerPlugin sender = NewPlugin(false, 0, true);
            Install(sender);
            Tick(sender, 0.016f);
            ushort first = UShort(sender, "playerImpactGeneration");
            WriteField(sender, "sessionEpoch", 8u);
            Tick(sender, 0.016f);
            ushort second = UShort(sender, "playerImpactGeneration");
            Check(second != first, "generation/bumped-on-origin-change", first + "->" + second);
        }

        private static void TestQueueAndRejects()
        {
            GameManager manager = new GameManager();
            GameManager.Instance = manager;
            manager.PrimaryPlayer = new PlayerController();
            EtgMultiplayer.EtgMultiplayerPlugin host = NewPlugin(false, 0, true);
            Install(host);
            UnityEngine.Time.unscaledTime = 40f;
            Projectile projectile;
            UnityEngine.GameObject go = LocalProjectile(out projectile, manager.PrimaryPlayer);
            for (int i = 0; i < 70; i++)
            {
                UnityEngine.Time.unscaledTime = 40f + i * 0.001f;
                AkSoundEngine.PostEvent("Play_WPN_ak47_impact_01", go);
            }
            Check(Long(host, "playerImpactCaptured") == 70, "queue/captured-70", string.Empty);
            Check(Long(host, "playerImpactSendQueueFull") == 6, "queue/full-drop-oldest", Long(host, "playerImpactSendQueueFull").ToString());
            Tick(host, 0.016f);
            Check(Long(host, "playerImpactPackets") == 1 && Long(host, "playerImpactSent") == 15,
                "queue/one-packet-per-tick-15", Long(host, "playerImpactPackets") + "/" + Long(host, "playerImpactSent"));
            EtgMultiplayer.PlayerImpactAudioPacket parsed;
            bool read = EtgMultiplayer.PlayerImpactAudioWire.TryRead(
                host.StubBroadcast[host.StubBroadcast.Count - 1], 140, out parsed);
            Check(read && parsed.records[0].ordinal == 7, "queue/drop-oldest-ordinal",
                read ? parsed.records[0].ordinal.ToString() : "unreadable");
            int captured = Int(host, "playerImpactCaptured");
            AkSoundEngine.PostEvent("Play_WPN_impact_01", go);
            Check(Int(host, "playerImpactCaptured") == captured, "air-end/no-capture-without-impact-name", string.Empty);
        }
    }
}
