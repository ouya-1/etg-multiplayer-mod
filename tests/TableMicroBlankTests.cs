using System;
using System.Collections.Generic;
using UnityEngine;

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static System.Reflection.FieldInfo Field(Type type, string name)
        { return type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic); }
    }
}

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }
    public class Transform { public Vector2 position = new Vector2(2f, 3f); }
    public class Component { public Transform transform = new Transform(); }
    public static class Time { public static float unscaledTime = 10f; }
    public static class Mathf
    {
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Pow(float value, float power) { return (float)Math.Pow(value, power); }
    }
}

public class PlayerController { }
public class SpeculativeRigidbody { public object gameActor; public Vector2 UnitBottomLeft, UnitDimensions; }
public class MinorBreakable : Component { public bool IsBroken; }
public class MajorBreakable : Component { public bool IsDestroyed; }
public class Chest : Component { }
public class DraGunRoomPlaceable : Component { }
public class ShrineChestResult { }
public class DungeonData { public enum Direction { NORTH, NORTHEAST, EAST, SOUTHEAST, SOUTH, SOUTHWEST, WEST, NORTHWEST } }
public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class FlippableCover : Component
{
    public SpeculativeRigidbody specRigidbody;
    public int id, blanks, flips, setFlippers;
    public bool IsFlipped;
    public float radius;
    public PlayerController flipper;
    private PlayerController m_flipperPlayer;
    public readonly List<string> calls = new List<string>();
    public int GetInstanceID() { return id; }
    public void ForceSetFlipper(PlayerController player) { setFlippers++; flipper = player; m_flipperPlayer = player; }
    public void ForceBlank(float value) { blanks++; radius = value; calls.Add("blank"); }
    public void Flip(DungeonData.Direction direction) { flips++; IsFlipped = true; calls.Add("flip"); }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; public bool IsValid { get { return id > 0; } } }
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted = true, replayingTableFlip;
        private bool TransportReady = true, HasManualPeer = true;
        private byte mySlot = 1;
        private uint sessionEpoch = 1, environmentRequestCounter;
        private int hostFloorCounter = 1;
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private FlippableCover playerTableFlipSource;
        private float environmentSendTokens = 4f, environmentSendTokenAt;
        private int pendingHostEnvironmentCount, environmentRequestsDeferred, environmentRequestDuplicates,
            environmentRequestsStale, environmentTerminalAtAdmission, environmentQueueRejects,
            environmentNoWorkMissingCache, environmentFlipRejects, environmentFlipsApplied,
            environmentAcksSent, environmentFlipRequests, environmentSendsPaced, environmentRequestRetries,
            environmentRequestExpired, environmentRequestAcks, environmentRequestUnknown;
        private readonly Dictionary<int, int> environmentTableIdByInstance = new Dictionary<int, int>();
        private readonly Dictionary<int, FlippableCover> tables = new Dictionary<int, FlippableCover>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Component> environmentIndex = new Dictionary<int, Component>();
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private readonly Dictionary<int, float> environmentIndexMissingUntil = new Dictionary<int, float>();
        private readonly Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests = new Dictionary<uint, ClientEnvironmentRequest>();
        private readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();
        private readonly List<HostEnvironmentQueue> pendingHostEnvironmentRequests = new List<HostEnvironmentQueue>();
        private readonly List<byte[]> wire = new List<byte[]>();
        private sealed class Peer
        {
            public int assignedSlot = 1, environmentInFlight;
            public uint connectionGeneration = 1;
            public uint originBinding = 1001;
            public bool hasPos = true;
            public Vector2 netPos = new Vector2(2f, 3f);
            public PeerHandle handle = new PeerHandle { id = 1 };
            PEER_LEDGER_DECLARATION
        }
        private sealed class CrestOfferingFrame { }
        private sealed class NpcPersonalVariant { }
        private static class RatMazeWire { public const byte EnvironmentKind = 20; }
        private static class RatTrapdoorWire { public const byte EnvironmentKind = 19, State = 1; }
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer peer) { throw new NotSupportedException("Unrelated NPC parser branch NOT_RUN"); }
        private void HandleRatMazeInput(byte[] packet, Peer peer) { throw new NotSupportedException("Unrelated maze parser branch NOT_RUN"); }
        private void HandleCursePotRequest(byte[] packet, Peer peer) { throw new NotSupportedException("Unrelated curse pot parser branch NOT_RUN"); }
        private void CompleteBigShotgun(uint transaction, byte status) { throw new NotSupportedException("Unrelated shotgun ACK NOT_RUN"); }
        private void CompleteNpcPersonalVariant(uint transaction, byte status) { throw new NotSupportedException("Unrelated NPC ACK NOT_RUN"); }
        private static int ComputeEnvironmentId(byte kind, FlippableCover cover) { return cover.id; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private uint LocalOriginBinding() { return 1001; }
        private bool IsChestCarrySourceTerminal(int id) { throw new NotSupportedException("Unrelated chest admission NOT_RUN"); }
        private FlippableCover FindTable(int id, Vector2 position, byte source)
        { FlippableCover table; return tables.TryGetValue(id, out table) ? table : null; }
        private byte ReplyEnvironmentTerminalState(int id, uint transaction, PeerHandle source)
        { SendEnvironmentAck(source, EnvironmentAckUnknown, transaction, id, 0f); return EnvironmentAckUnknown; }
        private void SettleChestKey(uint txn, byte status) { }
        private void CancelUnsentChestKeys(float now) { }
        private bool TrySendQueuedEnvironmentRequest(byte[] packet) { SendWorldPacket(packet, manualPeer); return true; }
        private const byte EnvironmentLedgerRetryable = 5;
        private PendingEnvironmentRequest resolvingEnvironmentTrap;
        private void SendWorldPacket(byte[] packet, PeerHandle destination) { wire.Add((byte[])packet.Clone()); }
        private void LogBoth(string text) { }
        private void EnvironmentLogThrottled(string key, string text) { }
        private void ProfileRetry() { }

        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static FlippableCover Table(int id) { return new FlippableCover { id = id }; }
        private static EtgMultiplayerPlugin Client()
        {
            Time.unscaledTime = 10f;
            var client = new EtgMultiplayerPlugin { IsClient = true };
            Instance = client;
            return client;
        }
        private static EtgMultiplayerPlugin Host(FlippableCover table, Peer peer)
        {
            var host = new EtgMultiplayerPlugin { hosting = true };
            host.tables[table.id] = table;
            host.remotePlayers[peer.assignedSlot] = peer;
            return host;
        }
        private static void Wrapper(FlippableCover table, object actor, Action action)
        {
            FlippableCover previous;
            TablePlayerFlipPrefix(table, new SpeculativeRigidbody { gameActor = actor }, out previous);
            try { action(); }
            finally { TablePlayerFlipFinalizer(previous); }
        }
        private void DeliverAdmittedToFlipConsumer()
        {
            foreach (HostEnvironmentQueue queue in pendingHostEnvironmentRequests)
                while (queue.requests.Count != 0)
                {
                    PendingEnvironmentRequest pending = queue.requests.Dequeue();
                    pendingHostEnvironmentCount--;
                    queue.connection.environmentInFlight--;
                    if (pending.packet[24] != EnvironmentFlipRequest) throw new InvalidOperationException("Only flip consumer is modeled");
                    ApplyEnvironmentFlipRequest(pending.packet, BitConverter.ToInt32(pending.packet, 8), pending.slot, pending.txn, pending.source);
                    byte answer = wire[wire.Count - 1][6];
                    queue.connection.environmentLedger.Update(pending.txn, answer == EnvironmentAckBusy ? EnvironmentLedgerRetryable : answer);
                }
        }
        private static byte[] Send(EtgMultiplayerPlugin client, FlippableCover table, object actor, bool wrapper)
        {
            Instance = client;
            Action direction = delegate { TableFlipPrefix(table, DungeonData.Direction.EAST); };
            if (wrapper) Wrapper(table, actor, direction); else direction();
            return client.wire[client.wire.Count - 1];
        }
        private static void OrdinaryPlayer()
        {
            var local = Table(41); var client = Client();
            byte[] packet = Send(client, local, new PlayerController(), true);
            Check(packet.Length == 40 && packet[24] == EnvironmentFlipRequest && packet[25] == EnvironmentTableSpawn
                && packet[26] == (byte)DungeonData.Direction.EAST && packet[27] == 1, "ordinary-player-sender-origin-bit");
            Check(BitConverter.ToInt32(packet, 8) == 41 && BitConverter.ToUInt32(packet, 12) == 1
                && packet[5] == 1 && packet[7] == ProtocolRevision, "sender-keeps-identity-direction-transaction");
            Check(!local.IsFlipped && local.blanks == 0 && client.playerTableFlipSource == null
                && client.pendingEnvironmentRequests.Count == 1, "client-direction-suppressed-and-pending-registered");
            var remote = Table(41); var peer = new Peer(); var host = Host(remote, peer);
            host.HandleEnvironmentRequest(packet, peer);
            Check(host.pendingHostEnvironmentCount == 1 && remote.blanks == 0 && remote.flips == 0, "parser-defers-native-boundary-work");
            host.DeliverAdmittedToFlipConsumer();
            Check(remote.blanks == 1 && remote.radius == 2f && remote.flips == 1
                && remote.calls.Count == 2 && remote.calls[0] == "blank" && remote.calls[1] == "flip", "ordinary-player-host-microblank-once-radius2-before-flip");
            Check(remote.setFlippers == 1 && remote.flipper == GameManager.Instance.PrimaryPlayer, "consumer-preserves-original-flipper-binding");
            client.HandleEnvironmentAck(host.wire[0]);
            Check(client.pendingEnvironmentRequests.Count == 0 && client.environmentRequestAcks == 1, "exact-ack-completes-pending-flip");
            host.HandleEnvironmentRequest(packet, peer); host.DeliverAdmittedToFlipConsumer();
            Check(remote.blanks == 1 && remote.flips == 1 && host.environmentRequestDuplicates == 1, "duplicate-transaction-does-not-repeat-microblank");
            byte[] another = client.BuildEnvironmentFlipRequestPacket(41, 2, local.transform.position, 2, true);
            host.HandleEnvironmentRequest(another, peer); host.DeliverAdmittedToFlipConsumer();
            Check(remote.blanks == 1 && remote.flips == 1 && host.pendingHostEnvironmentCount == 0, "new-transaction-already-flipped-does-not-repeat-microblank");
        }
        private static void NonPlayerSources()
        {
            foreach (string name in new[] { "enemy-wrapper", "direct-direction", "chain-stale-flipper", "null-actor-wrapper" })
            {
                var table = Table(50); var client = Client();
                table.ForceSetFlipper(new PlayerController());
                byte[] packet = Send(client, table, name == "enemy-wrapper" ? new object() : null,
                    name == "enemy-wrapper" || name == "null-actor-wrapper");
                var remote = Table(50); var peer = new Peer(); var host = Host(remote, peer);
                host.HandleEnvironmentRequest(packet, peer); host.DeliverAdmittedToFlipConsumer();
                Check(packet[27] == 0 && remote.flips == 1 && remote.blanks == 0, name + "-no-microblank");
            }
        }
        private static void ScopeRestoration()
        {
            var client = Client(); var outer = Table(61); var inner = Table(62);
            Wrapper(outer, new PlayerController(), delegate {
                TableFlipPrefix(inner, DungeonData.Direction.NORTH);
                Check(client.wire[0][27] == 0, "other-table-direct-inside-player-scope-no-origin");
                Time.unscaledTime += .1f;
                Wrapper(inner, new PlayerController(), delegate { TableFlipPrefix(inner, DungeonData.Direction.EAST); });
                Check(client.wire[1][27] == 1, "nested-player-captures-own-table");
                Time.unscaledTime += .1f;
                TableFlipPrefix(outer, DungeonData.Direction.EAST);
                Check(client.wire[2][27] == 1, "nested-player-restores-outer-origin");
                Time.unscaledTime += .1f;
                Wrapper(outer, new object(), delegate { TableFlipPrefix(outer, DungeonData.Direction.EAST); });
                Check(client.wire[3][27] == 0, "nested-enemy-same-table-clears-player-origin");
                Time.unscaledTime += .1f;
                TableFlipPrefix(outer, DungeonData.Direction.EAST);
                Check(client.wire[4][27] == 1, "nested-enemy-restores-outer-origin");
                bool caught = false;
                try { Wrapper(inner, new PlayerController(), delegate { throw new InvalidOperationException("fixture wrapper exception"); }); }
                catch (InvalidOperationException) { caught = true; }
                Time.unscaledTime += .1f;
                TableFlipPrefix(outer, DungeonData.Direction.EAST);
                Check(caught && client.wire[5][27] == 1, "nested-exception-restores-outer-origin");
            });
            Time.unscaledTime += .1f;
            TableFlipPrefix(outer, DungeonData.Direction.EAST);
            Check(client.wire[6][27] == 0 && client.playerTableFlipSource == null, "outer-finalizer-does-not-leak-player-origin");
            try { Wrapper(outer, new PlayerController(), delegate { throw new InvalidOperationException(); }); }
            catch (InvalidOperationException) { }
            Time.unscaledTime += .1f;
            TableFlipPrefix(outer, DungeonData.Direction.EAST);
            Check(client.wire[7][27] == 0 && client.playerTableFlipSource == null, "top-level-exception-does-not-leak-player-origin");
        }
        private static void ParserRejections()
        {
            foreach (byte origin in new byte[] { 2, 127, 255 })
            {
                var client = Client(); var table = Table(70); var peer = new Peer(); var host = Host(table, peer);
                byte[] packet = client.BuildEnvironmentFlipRequestPacket(70, 2, table.transform.position, 1, true);
                packet[27] = origin;
                host.HandleEnvironmentRequest(packet, peer); host.DeliverAdmittedToFlipConsumer();
                Check(host.pendingHostEnvironmentCount == 0 && peer.environmentLedger.Count == 0
                    && table.blanks == 0 && table.flips == 0, "parser-rejects-origin-" + origin);
            }
            foreach (string fault in new[] { "short", "long", "revision", "direction", "kind", "zero-transaction", "position" })
            {
                var client = Client(); var table = Table(71); var peer = new Peer(); var host = Host(table, peer);
                byte[] packet = client.BuildEnvironmentFlipRequestPacket(71, 2, table.transform.position, 1, true);
                if (fault == "short") Array.Resize(ref packet, 39);
                if (fault == "long") Array.Resize(ref packet, 41);
                if (fault == "revision") packet[7] = (byte)(ProtocolRevision - 1);
                if (fault == "direction") packet[26] = 1;
                if (fault == "kind") packet[25] = EnvironmentMajor;
                if (fault == "zero-transaction") Array.Copy(BitConverter.GetBytes(0u), 0, packet, 12, 4);
                if (fault == "position") Array.Copy(BitConverter.GetBytes(float.NaN), 0, packet, 16, 4);
                host.HandleEnvironmentRequest(packet, peer);
                Check(host.pendingHostEnvironmentCount == 0 && peer.environmentLedger.Count == 0, "parser-rejects-" + fault);
            }
        }
        private static void ConsumerRejections()
        {
            foreach (string fault in new[] { "missing-table", "missing-peer", "no-pose", "out-of-reach", "already-flipped" })
            {
                var client = Client(); var table = Table(80); var peer = new Peer(); var host = Host(table, peer);
                byte[] packet = client.BuildEnvironmentFlipRequestPacket(80, 2, table.transform.position, 1, true);
                if (fault == "missing-table") host.tables.Clear();
                if (fault == "missing-peer") host.remotePlayers.Clear();
                if (fault == "no-pose") peer.hasPos = false;
                if (fault == "out-of-reach") peer.netPos = new Vector2(100f, 100f);
                if (fault == "already-flipped") table.IsFlipped = true;
                host.HandleEnvironmentRequest(packet, peer); host.DeliverAdmittedToFlipConsumer();
                Check(table.blanks == 0 && table.flips == 0 && table.setFlippers == 0
                    && host.wire.Count == 1, "consumer-" + fault + "-no-microblank");
            }
        }
        private static void RetryAndPacing()
        {
            var client = Client(); var local = Table(90);
            byte[] first = Send(client, local, new PlayerController(), true);
            var table = Table(90); var peer = new Peer(); var host = Host(table, peer);
            host.pendingHostEnvironmentCount = PendingHostRequestCapacity;
            host.HandleEnvironmentRequest(first, peer);
            Check(host.wire.Count == 1 && host.wire[0][6] == EnvironmentAckBusy
                && peer.environmentLedger.Count == 0 && peer.environmentInFlight == 0, "busy-rejection-does-not-admit-transaction");
            client.HandleEnvironmentAck(host.wire[0]);
            Time.unscaledTime += EnvironmentRequestRetryInterval + .01f;
            client.TickEnvironmentRequests();
            byte[] retry = client.wire[client.wire.Count - 1];
            Check(client.wire.Count == 2 && retry[27] == 1 && BitConverter.ToUInt32(retry, 12) == BitConverter.ToUInt32(first, 12)
                && client.pendingEnvironmentRequests.Count == 1, "busy-retry-keeps-origin-and-transaction");
            host.pendingHostEnvironmentCount = 0;
            host.HandleEnvironmentRequest(retry, peer); host.DeliverAdmittedToFlipConsumer();
            Check(table.blanks == 1 && table.flips == 1 && peer.environmentLedger.Count == 1, "busy-retry-eventually-applies-once");
            Time.unscaledTime += 1f;
            client.TickEnvironmentRequests();
            host.HandleEnvironmentRequest(client.wire[client.wire.Count - 1], peer); host.DeliverAdmittedToFlipConsumer();
            Check(table.blanks == 1 && table.flips == 1 && host.environmentRequestDuplicates == 1, "lost-ack-retry-does-not-repeat-microblank");
            client.HandleEnvironmentAck(host.wire[host.wire.Count - 1]);
            Check(client.pendingEnvironmentRequests.Count == 0, "duplicate-ack-finishes-client-request");
            client = Client(); client.environmentSendTokens = 0; local = Table(91);
            Instance = client;
            Wrapper(local, new PlayerController(), delegate { TableFlipPrefix(local, DungeonData.Direction.EAST); });
            Check(client.pendingEnvironmentSends.Count == 1 && client.wire.Count == 0, "pacer-queues-before-registration");
            Time.unscaledTime += .1f; client.TickEnvironmentSends();
            Check(client.wire.Count == 1 && client.wire[0][27] == 1 && client.pendingEnvironmentRequests.Count == 1, "pacer-registers-on-actual-send-preserving-origin");
            client = Client(); local = Table(92); Send(client, local, new PlayerController(), true);
            Time.unscaledTime += EnvironmentRequestTotalTimeout; client.TickEnvironmentRequests();
            Check(client.pendingEnvironmentRequests.Count == 0 && client.environmentRequestExpired == 1, "unanswered-request-expires-without-success");
        }
        private static void BypassAndDirections()
        {
            foreach (string state in new[] { "host-local", "replay", "session-off", "already-flipped", "transport-off", "no-peer" })
            {
                var client = Client(); var table = Table(100);
                if (state == "host-local") client.IsClient = false;
                if (state == "replay") client.replayingTableFlip = true;
                if (state == "session-off") client.sessionStarted = false;
                if (state == "already-flipped") table.IsFlipped = true;
                if (state == "transport-off") client.TransportReady = false;
                if (state == "no-peer") client.HasManualPeer = false;
                bool allow = false;
                Wrapper(table, new PlayerController(), delegate { allow = TableFlipPrefix(table, DungeonData.Direction.EAST); });
                Check(client.wire.Count == 0 && table.blanks == 0 && table.flips == 0
                    && (state == "transport-off" || state == "no-peer" ? !allow : allow), state + "-does-not-add-native-blank");
            }
            foreach (DungeonData.Direction direction in new[] { DungeonData.Direction.NORTH, DungeonData.Direction.EAST, DungeonData.Direction.SOUTH, DungeonData.Direction.WEST })
            {
                var client = Client(); var local = Table(110); var peer = new Peer(); var table = Table(110); var host = Host(table, peer);
                Instance = client;
                Wrapper(local, new PlayerController(), delegate { TableFlipPrefix(local, direction); });
                host.HandleEnvironmentRequest(client.wire[0], peer); host.DeliverAdmittedToFlipConsumer();
                Check(client.wire[0][26] == (byte)direction && table.blanks == 1 && table.flips == 1, "cardinal-direction-" + direction);
            }
        }
        public static int Main()
        {
            OrdinaryPlayer(); NonPlayerSources(); ScopeRestoration(); ParserRejections();
            ConsumerRejections(); RetryAndPacing(); BypassAndDirections();
            Console.WriteLine("TABLE_MICROBLANK checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
