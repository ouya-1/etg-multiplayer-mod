using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dungeonator { }
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static System.Reflection.FieldInfo Field(Type type, string name)
        { return type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); }
    }
}
namespace UnityEngine
{
    public class Object
    {
        public static DraGunRoomPlaceable[] Rooms = new DraGunRoomPlaceable[0];
        public static T[] FindObjectsOfType<T>() { return (T[])(object)Rooms; }
    }
    public class Component
    {
        public int identity = 700;
        public Transform transform = new Transform();
        public GameObject gameObject = new GameObject();
    }
    public class GameObject { public bool activeInHierarchy = true; }
    public class Transform { public Vector2 position; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a, float b) { x = a; y = b; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    public static class Time { public static float unscaledTime; }
}
public sealed class Body { public bool enabled; }
public sealed class MovingPlatform { public Body specRigidbody = new Body(); }
public sealed class DraGunRoomPlaceable : Component
{
    private MovingPlatform m_deathBridge;
    public bool DraGunKilled;
    public int extensions;
    public bool fail;
    public void InitializeBridge() { m_deathBridge = new MovingPlatform(); }
    public void ExtendDeathBridge()
    {
        if (fail) throw new InvalidOperationException("native bridge not ready");
        extensions++;
        m_deathBridge.specRigidbody.enabled = true;
        EtgMultiplayer.EtgMultiplayerPlugin.DragunDeathBridgePostfix(this);
    }
}
class FlippableCover { }
public sealed class BasicTrapController { public void Trigger() { throw new Exception("wrong replay"); } }
public sealed class HangingObjectController { }

namespace EtgMultiplayer
{
    public static class PressureDoorWire { public const byte EnvironmentKind = 8; }
    public static class FireplaceWire { public const byte EnvironmentKind = 9; }
    public static class KickableWire { public const byte EnvironmentKind = 10; }
    public static class CrestDoorWire { public const byte EnvironmentKind = 11; }
    public partial class EtgMultiplayerPlugin
    {
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private void HandleNpcBlocknerState(byte[] packet)
        { throw new NotSupportedException("Blockner state is outside the Dragun bridge fixture."); }
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient;
        private bool sceneReady = true, replayingTrap;
        private int environmentReplaysThisFrame;
        private const uint Magic = 123;
        private const byte EnvironmentChestCarried = 7;
        private const int MaxPeers = 3;
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private readonly Dictionary<int, byte[]> pendingEnvironmentStates = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayDeferredAt = new Dictionary<int, float>();
        private readonly Dictionary<int, uint> pendingEnvironmentReplayEpoch = new Dictionary<int, uint>();
        private readonly Dictionary<int, int> pendingEnvironmentReplayFloor = new Dictionary<int, int>();
        private readonly Dictionary<int, int> pendingEnvironmentReplayAttempts = new Dictionary<int, int>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayFirstAt = new Dictionary<int, float>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private int cleared, pressureDoorPackets, fireplacePackets;
        private void HandlePressureDoorState(byte[] packet) { pressureDoorPackets++; }
        private void HandleFireplaceState(byte[] packet) { fireplacePackets++; }
        private int kickablePackets;
        private void HandleKickableState(byte[] packet) { kickablePackets++; }
        private int crestDoorPackets;
        private void HandleCrestDoorState(byte[] packet) { crestDoorPackets++; }
        private static int EnvironmentId(byte kind, Component component) { return component.identity; }
        private bool EnvironmentSceneReady() { return sceneReady; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void LogBoth(string text) { }
        private void EnvironmentLogThrottled(string key, string text) { }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private void ClearPendingEnvironmentRequestsForObject(int id) { cleared++; }
        private void DeferEnvironmentReplay(int id, byte[] packet) { throw new Exception("bridge used bounded legacy replay"); }
        private bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw new Exception("wrong kind"); }
        private bool TrySpawnFoldingTable(object spawn) { throw new Exception("wrong replay"); }
        private bool TryReplayChestOpen(int id, Vector2 position) { throw new Exception("wrong replay"); }
        private bool TryReplayChestCarrySource(int id, Vector2 position) { throw new Exception("wrong replay"); }
        private bool TryReplayMajorHitPoints(int id, Vector2 position, float health) { throw new Exception("wrong replay"); }
        private bool TryReplayEnvironmentState(byte[] packet) { throw new Exception("wrong replay"); }
        private static BasicTrapController FindTrap(int id, Vector2 position) { throw new Exception("wrong replay"); }
        private static HangingObjectController FindHanging(int id, Vector2 position) { throw new Exception("wrong replay"); }
        private void CallHangingFall(HangingObjectController value) { throw new Exception("wrong replay"); }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static EtgMultiplayerPlugin New(bool client)
        {
            var p = new EtgMultiplayerPlugin { IsClient = client };
            Instance = p;
            UnityEngine.Object.Rooms = new DraGunRoomPlaceable[0];
            return p;
        }
        private static byte[] Packet(int id, uint revision, byte kind, byte status)
        {
            byte[] packet = new byte[EnvironmentPacketSize];
            packet[7] = ProtocolRevision;
            packet[25] = kind; packet[24] = status;
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(revision), 0, packet, 12, 4);
            return packet;
        }
        public static int Main()
        {
            var host = New(false);
            var native = new DraGunRoomPlaceable();
            native.InitializeBridge();
            DragunDeathBridgePostfix(native);
            Check(host.sent.Count == 0, "no death means no bridge publication");
            native.DraGunKilled = true;
            DragunDeathBridgePostfix(native);
            Check(host.sent.Count == 0, "death before native extension does not publish");
            native.ExtendDeathBridge();
            Check(host.sent.Count == 1 && host.sent[0][25] == 7 && host.sent[0][24] == 5,
                "native extension publishes terminal environment state");
            DragunDeathBridgePostfix(native);
            Check(host.sent.Count == 1 && host.environmentStates[700].revision == 1, "duplicate native hook is idempotent");
            host.environmentStates[700].lastPublished = -10;
            host.RepublishTerminalStates();
            Check(host.sent.Count == 2, "lost terminal publication is periodically repeated");
            byte[] packet = host.sent[0];
            host.HandleEnvironmentState(packet);
            Check(native.extensions == 1, "host does not replay client environment state");
            var inactive = New(false);
            inactive.sessionStarted = false;
            DragunDeathBridgePostfix(native);
            Check(inactive.sent.Count == 0, "inactive session cannot publish");
            var client = New(true);
            DragunDeathBridgePostfix(native);
            Check(client.sent.Count == 0, "client cannot publish terminal bridge");
            client.sceneReady = false;
            client.HandleEnvironmentState(packet);
            Check(client.environmentStates.Count == 1 && client.pressureDoorPackets == 0,
                "not-ready scene retains terminal state without pressure-door dispatch");
            var replica = new DraGunRoomPlaceable();
            UnityEngine.Object.Rooms = new[] { replica };
            client.sceneReady = true;
            client.environmentReplaysThisFrame = 0;
            client.TickClientDragunBridge();
            Check(replica.extensions == 0 && !replica.DraGunKilled, "missing native bridge does not pretend success");
            replica.InitializeBridge();
            client.environmentReplaysThisFrame = 0;
            client.TickClientDragunBridge();
            Check(replica.extensions == 1 && replica.DraGunKilled && client.sent.Count == 0, "late bridge initializes and replays once");
            client.HandleEnvironmentState(packet);
            client.environmentReplaysThisFrame = 0;
            client.TickClientDragunBridge();
            Check(replica.extensions == 1, "duplicate snapshot does not replay bridge twice");
            client.HandleEnvironmentState(Packet(700, 2, 7, 5));
            Check(replica.extensions == 1 && client.environmentStates[700].revision == 2, "new revision preserves applied terminal");
            client.HandleEnvironmentState(packet);
            Check(client.environmentStates[700].revision == 2, "stale revision does not roll state back");
            client.environmentStates.Clear();
            client.environmentReplaysThisFrame = 0;
            client.TickClientDragunBridge();
            Check(replica.extensions == 1, "floor ledger clear removes pending bridge state");

            foreach (string invalid in new[] { "kind", "status", "revision", "identity", "protocol", "nan", "short" })
            {
                client = New(true);
                var bad = Packet(700, 1, 7, 5);
                if (invalid == "kind") bad[25] = 12;
                if (invalid == "status") bad[24] = 1;
                if (invalid == "revision") Array.Clear(bad, 12, 4);
                if (invalid == "identity") Array.Clear(bad, 8, 4);
                if (invalid == "protocol") bad[7]--;
                if (invalid == "nan") Array.Copy(BitConverter.GetBytes(float.NaN), 0, bad, 16, 4);
                if (invalid == "short") bad = new byte[39];
                client.HandleEnvironmentState(bad);
                Check(client.environmentStates.Count == 0, "invalid bridge packet rejected " + invalid);
            }
            client = New(true);
            client.HandleEnvironmentState(Packet(700, 1, PressureDoorWire.EnvironmentKind, 5));
            Check(client.pressureDoorPackets == 1 && client.environmentStates.Count == 0,
                "pressure-door kind is routed outside bridge ledger");
            client.HandleEnvironmentState(Packet(700, 1, FireplaceWire.EnvironmentKind, 5));
            Check(client.fireplacePackets == 1 && client.environmentStates.Count == 0,
                "fireplace kind is routed outside bridge ledger");
            client.HandleEnvironmentState(Packet(700, 1, KickableWire.EnvironmentKind, 5));
            Check(client.kickablePackets == 1 && client.environmentStates.Count == 0,
                "kickable kind is routed outside bridge ledger");
            client.HandleEnvironmentState(Packet(700, 1, CrestDoorWire.EnvironmentKind, 5));
            Check(client.crestDoorPackets == 1 && client.environmentStates.Count == 0,
                "crest-door kind is routed outside bridge ledger");
            foreach (string mismatch in new[] { "id", "position", "inactive", "duplicate", "throw", "budget" })
            {
                client = New(true);
                replica = new DraGunRoomPlaceable();
                replica.InitializeBridge();
                UnityEngine.Object.Rooms = new[] { replica };
                if (mismatch == "id") replica.identity++;
                if (mismatch == "position") replica.transform.position = new Vector2(9, 0);
                if (mismatch == "inactive") replica.gameObject.activeInHierarchy = false;
                if (mismatch == "duplicate") UnityEngine.Object.Rooms = new[] { replica, new DraGunRoomPlaceable() };
                if (mismatch == "throw") replica.fail = true;
                if (mismatch == "budget") client.environmentReplaysThisFrame = EnvironmentReplaysPerFrame;
                client.HandleEnvironmentState(packet);
                Check(replica.extensions == 0 && !replica.DraGunKilled && !client.environmentStates[700].terminalTrigger,
                    "unready or wrong native bridge rejected " + mismatch);
                if (mismatch == "throw" || mismatch == "budget")
                {
                    replica.fail = false;
                    client.environmentReplaysThisFrame = 0;
                    client.TickClientDragunBridge();
                    Check(replica.extensions == 1, "deferred bridge retries after " + mismatch);
                }
            }
            Console.WriteLine("CHECKS " + checks + " FAILURES " + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
