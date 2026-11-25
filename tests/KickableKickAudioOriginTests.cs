using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

// #642 源绑定回归：本文件不含任何一条 origin 判定，全部来自产品源切片。
// tests/test_kickable_kick_audio_origin.ps1 从 -SourceDirectory 读真实产品源，
// 按成员名切出下面六段并原样插入类体里的同名占位注释：
//   BINDING   EtgMultiplayerKickable.cs: KickableBinding
//   SNAPSHOT  EtgMultiplayerKickable.cs: KickableSnapshot + 快照/绑定字段（到 kickableSequence 为止）
//   STATE     EtgMultiplayerKickable.cs: requestedKickable / requestedKickerPosition / requestedKickSlot
//   PREFIX    EtgMultiplayerKickable.cs: KickableInteractPrefix
//   CAPTURE   EtgMultiplayerKickable.cs: CaptureKickable（滚动快照那条路，用来证明它不发音频事件）
//   AUDIO     EtgMultiplayerKickAudio.cs: 整个 partial 类体（字段 + Capture/Tick/Handle/Play/Emitter/Log）
// 同时编译真实的 EtgMultiplayerKickableWire.cs 与 EtgMultiplayerKickableKickAudioWire.cs。
// 切片缺失时脚本直接抛错，不会静默退化成本地抄写。
// 本文件其余部分只是 UnityEngine/Wwise/Dungeonator/Peer 的最小桩与断言。
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a, float b) { x = a; y = b; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
    }
    public class Transform { public Vector3 position; }
    public class GameObject
    {
        public string name;
        public bool activeSelf = true;
        public Transform transform = new Transform();
        public GameObject() { }
        public GameObject(string value) { name = value; }
        public T AddComponent<T>() where T : Component
        {
            T component = (T)Activator.CreateInstance(typeof(T), true);
            component.gameObject = this;
            return component;
        }
    }
    public class Component
    {
        private static int next;
        private int instance = ++next;
        public Transform transform = new Transform();
        public GameObject gameObject = new GameObject();
        public MinorBreakable minor;
        public int GetInstanceID() { return instance; }
        public T GetComponent<T>() where T : class { return minor as T; }
    }
    public class MonoBehaviour : Component { }
    public static class Object { public static void Destroy(GameObject target) { } }
}

namespace Dungeonator { public class Dungeon { } }

public class MinorBreakable : Component { public bool IsBroken; }

public class SpeculativeRigidbody { public Vector2 Velocity, UnitCenter; }

public class Sprite { public int spriteId, offScreenCachedID; public bool hasOffScreenCachedUpdate; }

public class HealthHaver { public bool IsDead; }

public class PlayerController
{
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Vector2 CenterPosition;
    public bool IsGhost, IsInputOverridden, IsFalling;
}

public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer = new PlayerController();
}

// 原生 KickableObject 只保留本票能碰到的面：交互距离、快照用的 sprite/刚体、MinorBreakable 身份。
public class KickableObject : Component
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Sprite sprite = new Sprite();
    // 原生 timerVFX 是 GameObject；CaptureKickable 只读取存在性与 activeSelf。
    public GameObject timerVFX;
    public KickableObject() { minor = new MinorBreakable(); }
    public float GetDistanceToPoint(Vector2 point)
    {
        return (float)Math.Sqrt((point.x - transform.position.x) * (point.x - transform.position.x)
            + (point.y - transform.position.y) * (point.y - transform.position.y));
    }
}

public enum AKRESULT { AK_Success, AK_Fail }

// Wwise 只在重放端被调用；这里记录"播没播、在哪儿播"。
public static class AkSoundEngine
{
    public static readonly List<string> posted = new List<string>();
    public static Vector3 lastPosition;
    public static GameObject lastEmitter;
    public static AKRESULT RegisterGameObj(GameObject emitter) { return AKRESULT.AK_Success; }
    public static bool IsInitialized() { return true; }
    public static AKRESULT UnregisterGameObj(GameObject emitter) { return AKRESULT.AK_Success; }
    public static AKRESULT SetObjectPosition(GameObject emitter, float positionX, float positionY,
        float positionZ, float orientationX, float orientationY, float orientationZ,
        float frontX, float frontY, float frontZ)
    {
        lastPosition = new Vector3(positionX, positionY, positionZ);
        return AKRESULT.AK_Success;
    }
    public static uint PostEvent(string name, GameObject emitter)
    {
        posted.Add(name);
        lastEmitter = emitter;
        return 1;
    }
}

namespace EtgMultiplayer
{
    // 仅来源回归的发送/连接桩；#859 的真实 wrapper/backpressure 在独立 fixture 内切片。
    public struct PeerHandle
    {
        public int id;
    }
    public enum SendResult { Sent, Dropped, Failed, BufferConsumed, WouldBlock, NotConnected, InvalidPacket }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;

        // @@BINDING@@
        // @@SNAPSHOT@@
        // @@STATE@@
        // @@PREFIX@@
        // @@CAPTURE@@
        // @@AUDIO@@

        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = /*REVISION*/99;

        private bool IsClient, sessionStarted = true, hosting = true, localDowned;
        private uint sessionEpoch = 1;
        private Guid wireSessionId = Guid.NewGuid();
        // 产品的 FindKickable 是 static；切片不覆盖它，所以查找桩也必须 static。
        private static KickableBinding findResult;
        private readonly List<byte[]> sentPackets = new List<byte[]>();
        private int kickRequests;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private const float PeerTimeout = 8f;
        private int hostFloorCounter = 1;
        private bool TransportReady { get { return true; } }
        private bool PeerSendable(PeerHandle handle) { return true; }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle handle)
        {
            sentPackets.Add(packet);
            return SendResult.Sent;
        }
        private GunSoulPlan gunSoulReset;
        private sealed class GunSoulPlan
        {
            public bool worldStarted;
            public GunSoulFrame frame;
        }
        private struct GunSoulFrame { public byte phase; }

        private sealed class Peer
        {
            public int assignedSlot;
            public float lastRx;
            public bool hasPos = true;
            public Vector3 netPos;
        }

        private static KickableBinding FindKickable(Component component) { return findResult; }
        private bool EnvironmentSceneReady() { return true; }
        private void SendKickableRequest(KickableBinding binding) { kickRequests++; }
        private bool BroadcastWorldPacket(byte[] packet) { sentPackets.Add(packet); return true; }
        private void LogBoth(string message) { }

        // 只数 0xDA：滚动快照本身仍会走 0x7D 世界通道，那不是本票的声音事件。
        private int KickAudioPackets()
        {
            int count = 0;
            for (int i = 0; i < sentPackets.Count; i++)
                if (sentPackets[i] != null && sentPackets[i].Length > 4 && sentPackets[i][4] == KickableKickAudioWire.Message)
                    count++;
            return count;
        }

        private int WorldPackets()
        {
            int count = 0;
            for (int i = 0; i < sentPackets.Count; i++)
                if (sentPackets[i] != null && sentPackets[i].Length > 4 && sentPackets[i][4] == 0x7D)
                    count++;
            return count;
        }

        private static int checks;
        private static void Check(bool value, string label)
        {
            checks++;
            if (!value) throw new Exception("FAIL " + label);
        }

        private static EtgMultiplayerPlugin Setup(bool client)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            plugin.IsClient = client;
            plugin.hosting = !client;
            plugin.peers[new PeerHandle { id = 1 }] = new Peer { assignedSlot = 1 };
            GameManager.Instance = new GameManager();
            AkSoundEngine.posted.Clear();
            return plugin;
        }

        private static KickableBinding Bind(int id, out KickableObject item)
        {
            item = new KickableObject();
            item.transform.position = new Vector3(0f, 0f, 0f);
            findResult = new KickableBinding { item = item, minor = item.minor, id = id };
            return findResult;
        }

        private static KickableKickAudioWire.Record[] ReadSingle(byte[] packet, out byte ownerSlot)
        {
            KickableKickAudioWire.Record[] records;
            if (!KickableKickAudioWire.TryRead(packet, ProtocolRevision, out ownerSlot, out records))
                throw new Exception("FAIL kick audio packet does not validate");
            return records;
        }

        // A. 主机自己踢：真实 Interact 仍执行，同时进入捕获（requester 0），
        //    但主机绝不消费自己发出的网络音频。
        private static void HostLocalKickTest()
        {
            EtgMultiplayerPlugin plugin = Setup(false);
            KickableObject item;
            Bind(41, out item);
            Check(KickableInteractPrefix(item, GameManager.Instance.PrimaryPlayer),
                "host-local Interact still reaches the native call");
            Check(plugin.kickableKickAudioCaptured == 1 && plugin.kickableKickAudioQueue.Count == 1,
                "host-local Interact is captured for observers");
            Check(plugin.KickAudioPackets() == 0, "capture waits for the tick");
            plugin.TickKickableKickAudio();
            Check(plugin.KickAudioPackets() == 1 && plugin.kickableKickAudioSent == 1,
                "host-local capture reaches observers");
            byte ownerSlot;
            KickableKickAudioWire.Record[] records = ReadSingle(plugin.sentPackets[0], out ownerSlot);
            Check(ownerSlot == 0 && records.Length == 1 && records[0].kickId == 41
                && records[0].requesterSlot == 0, "host-local kick records requester slot 0");
            Check(AkSoundEngine.posted.Count == 0, "the host never replays its own network audio");
        }

        // B. 主机代远端踢：仍执行真实 Interact，但 requester 记成请求者。
        private static void RemoteRequestTest()
        {
            EtgMultiplayerPlugin plugin = Setup(false);
            KickableObject item;
            Bind(41, out item);
            plugin.requestedKickable = item;
            plugin.requestedKickSlot = 2;
            Check(KickableInteractPrefix(item, GameManager.Instance.PrimaryPlayer),
                "remote-requested Interact still reaches the native call");
            Check(plugin.kickableKickAudioCaptured == 1, "remote-requested Interact is captured");
            plugin.TickKickableKickAudio();
            byte ownerSlot;
            KickableKickAudioWire.Record[] records = ReadSingle(plugin.sentPackets[0], out ownerSlot);
            Check(records[0].requesterSlot == 2, "remote request keeps the requesting slot");
            Check(AkSoundEngine.posted.Count == 0, "the host never replays its own network audio");
        }

        // C. 客机：原生 Interact 仍然被挡，只上行请求，不产生任何声音事件；
        //    客机即使被直接调用捕获也不入队（产品自身的主机门）。
        private static void ClientRequestTest()
        {
            EtgMultiplayerPlugin plugin = Setup(true);
            KickableObject item;
            KickableBinding binding = Bind(41, out item);
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            local.CenterPosition = new Vector2(0f, 0f);
            Check(!KickableInteractPrefix(item, local), "client never runs the native Interact");
            Check(plugin.kickRequests == 1, "client asks the host to kick");
            Check(plugin.kickableKickAudioCaptured == 0 && plugin.kickableKickAudioQueue.Count == 0
                && plugin.KickAudioPackets() == 0, "client never produces a kick audio event");
            plugin.CaptureKickableKickAudio(binding, 0);
            Check(plugin.kickableKickAudioQueue.Count == 0, "capture is host-only");
        }

        // D. 没有新的真实 Interact 就不产新事件：真实 Rolling 快照照常走世界通道，
        //    但绝不为它造音频事件；一次真实 Interact 只产一条音频事件。
        private static void NoInteractTest()
        {
            EtgMultiplayerPlugin plugin = Setup(false);
            KickableObject item;
            KickableBinding binding = Bind(41, out item);
            binding.item.specRigidbody.Velocity = new Vector2(3f, 0f);
            for (int i = 0; i < 5; i++) { plugin.kickableClock += 1f; plugin.CaptureKickable(binding, false); }
            Check(plugin.WorldPackets() > 0, "rolling snapshots really went out over the world channel");
            plugin.TickKickableKickAudio();
            for (int i = 0; i < 5; i++) plugin.TickKickableKickAudio();
            Check(plugin.KickAudioPackets() == 0, "rolling snapshots never produce a kick audio event");
            Check(plugin.kickableKickAudioCaptured == 0, "nothing was captured without a real Interact");
            Check(KickableInteractPrefix(item, GameManager.Instance.PrimaryPlayer),
                "single real Interact reaches the native call");
            plugin.TickKickableKickAudio();
            for (int i = 0; i < 5; i++) plugin.TickKickableKickAudio();
            Check(plugin.KickAudioPackets() == 1, "one real Interact produces exactly one audio event");
            Check(AkSoundEngine.posted.Count == 0, "no replay on the host");
        }

        // E. 收端仍按 host primary（slot 0）发射，请求者 slot 不参与定位；同 session 去重保留。
        private static void ObserverEmitterTest()
        {
            EtgMultiplayerPlugin client = Setup(true);
            client.remotePlayers[0] = new Peer { hasPos = true, netPos = new Vector3(10f, 20f, 0f) };
            client.remotePlayers[2] = new Peer { hasPos = true, netPos = new Vector3(-50f, -60f, 0f) };
            KickableKickAudioWire.Record record;
            record.kickId = 41;
            record.eventSeq = 7;
            record.requesterSlot = 2;
            byte[] packet = KickableKickAudioWire.Build(0,
                new KickableKickAudioWire.Record[] { record }, 0, 1, ProtocolRevision);
            Check(packet != null, "observer fixture packet builds");
            client.HandleKickableKickAudio(packet);
            Check(client.kickableKickAudioReplayed == 1 && AkSoundEngine.posted.Count == 1
                && AkSoundEngine.posted[0] == KickableKickAudioWire.EventName,
                "observer replays the named native event once");
            Check(AkSoundEngine.lastPosition.x == 10f && AkSoundEngine.lastPosition.y == 20f,
                "observer emitter stays on the host primary, not the requester");
            client.HandleKickableKickAudio(packet);
            Check(client.kickableKickAudioDuplicate == 1 && AkSoundEngine.posted.Count == 1,
                "same-session duplicate is still dropped");

            EtgMultiplayerPlugin host = Setup(false);
            host.HandleKickableKickAudio(packet);
            Check(host.kickableKickAudioReplayed == 0 && AkSoundEngine.posted.Count == 0,
                "the host never consumes its own network audio");
            Check(host.kickableKickAudioQueue.Count == 0 && host.KickAudioPackets() == 0,
                "receiving never echoes the event back out");
        }

        public static int Main()
        {
            try
            {
                HostLocalKickTest();
                RemoteRequestTest();
                ClientRequestTest();
                NoInteractTest();
                ObserverEmitterTest();
                Console.WriteLine("PASS kickable-kick-audio-origin checks=" + checks);
                return 0;
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
                return 1;
            }
        }
    }
}
