using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;

// SDK/Unity/Harmony and datagram delivery are modeled boundaries, not native tests.
// Pending registration, cancellation, ACK, retry, codec, host admission/drain/apply,
// publication and TransactionLedger are unmodified product members in the runner.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public class Transform { public Vector2 position = new Vector2(2f, 3f); }
    public class Component
    {
        public Transform transform = new Transform();
        public int id = 37;
        public T GetComponent<T>() where T : class { return null; }
    }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Pow(float a, float b) { return (float)Math.Pow(a, b); }
    }
    public static class Time { public static float unscaledTime; }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
        public static FieldInfo Field(Type type, string name) { return type.GetField(name); }
    }
}
class FlippableCover { }
public class Chest : Component { public string overrideOpenAnimName; }
public class MinorBreakable : Component
{
    public bool IsBroken;
    public void Break() { IsBroken = true; }
}
public class BreakableObject : Component { public void Break() {} }
public class MajorBreakable : Component
{
    public float HitPoints = 100f, DamageReduction, MinHitPointsFromNonExplosions;
    public int EnemyDamageOverride = -1, calls;
    public bool IsSecretDoor, OnlyExplosions, IsDestroyed;
    public Vector2 sourceDirection;
    public byte sourceFlags;
    public void ApplyDamage(float amount, Vector2 direction, bool enemy, bool explosion = false, bool forced = false)
    {
        calls++;
        sourceDirection = direction;
        sourceFlags = (byte)((enemy ? 1 : 0) | (explosion ? 2 : 0) | (forced ? 4 : 0));
        if (IsDestroyed || (!forced && !explosion && (OnlyExplosions || (IsSecretDoor && HitPoints <= 1f)))) return;
        float reduction = enemy && EnemyDamageOverride > 0 ? EnemyDamageOverride : amount;
        reduction = Math.Max(0f, reduction - DamageReduction);
        if (IsSecretDoor && !forced) reduction = Math.Min(reduction, HitPoints - 1f);
        if (!explosion && MinHitPointsFromNonExplosions > 0f)
            reduction = Math.Min(reduction, HitPoints - MinHitPointsFromNonExplosions);
        if (forced) reduction = enemy && EnemyDamageOverride > 0 ? EnemyDamageOverride : amount;
        if (reduction <= 0f) return;
        HitPoints -= reduction;
        IsDestroyed = HitPoints <= 0f;
        // Explicit Harmony-postfix boundary: publish only after modeled native damage.
        EtgMultiplayer.EtgMultiplayerPlugin.MajorDamagePostfix(this);
    }
}
// These unrelated kind adapters never execute in the Major/Minor cases.
public class FireplaceEvent { public int Slot; }
public class KickableEvent { public int Slot; }
public class TorchEvent { public bool Request; public int Slot, Id; public uint Revision; public float X, Y; }
public class DemonFaceWaterEvent { public bool Request; public int Slot, Id; public uint Sequence; public float X, Y; }
public static class FireplaceWire
{
    public const byte EnvironmentKind = 9;
    public static bool TryRead(byte[] p, uint m, byte r, bool q, out FireplaceEvent v)
    { v = null; throw new NotSupportedException("Fireplace SDK boundary"); }
}
public static class KickableWire
{
    public const byte EnvironmentKind = 10;
    public static bool TryRead(byte[] p, uint m, byte r, bool q, out KickableEvent v)
    { v = null; throw new NotSupportedException("Kickable SDK boundary"); }
}
public static class TorchWire
{
    public const byte EnvironmentKind = 14;
    public static TorchEvent Read(byte[] p) { throw new NotSupportedException("Torch SDK boundary"); }
}
public static class DemonFaceWaterWire
{
    public const byte EnvironmentKind = 15;
    public static DemonFaceWaterEvent Read(byte[] p) { throw new NotSupportedException("Water SDK boundary"); }
}
public static class CrestDoorWire { public const byte EnvironmentKind = 11; }
public static class PressureDoorWire { public const byte EnvironmentKind = 8; }

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; public bool IsValid { get { return id > 0; } } }
    public partial class EtgMultiplayerPlugin
    {
        private byte ApplyBigShotgunRequest(byte[] packet, int slot)
        { throw new NotSupportedException("Big Shotgun requests are outside the environment ordering fixture."); }
        private void CompleteBigShotgun(uint transaction, byte status)
        { throw new NotSupportedException("Big Shotgun completion is outside the environment ordering fixture."); }
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private byte ApplyNpcBlocknerRequest(byte[] packet, int slot)
        { throw new NotSupportedException("Blockner requests are outside the environment ordering fixture."); }
        private void HandleNpcBlocknerState(byte[] packet)
        { throw new NotSupportedException("Blockner state is outside the environment ordering fixture."); }
        private sealed class NpcPersonalVariant { public int source; }
        private sealed class NpcPersonalRewardSource { public uint variantRequest; }
        private static NpcPersonalRewardSource NpcPersonalSource(Component component) { return null; }
        private static bool IsNpcPersonalReward(Component component) { return false; }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer connection)
        { throw new NotSupportedException("Personal NPC request is outside the environment ordering fixture."); }
        private byte ApplyNpcPersonalVariant(NpcPersonalVariant variant, Guid owner)
        { throw new NotSupportedException("Personal NPC execution is outside the environment ordering fixture."); }
        private void CompleteNpcPersonalVariant(uint request, byte outcome)
        { throw new NotSupportedException("Personal NPC acknowledgement is outside the environment ordering fixture."); }
        private const uint Magic = 0x4D475445;
        // External chest/bridge branches are outside this fixture's object boundary.
        private const byte EnvironmentChestCarried = 7, EnvironmentDragunBridge = 7;
        private const byte EnvironmentTruthChestUnsealed = 8;
        private const int MaxPeers = 3;
        private const float FireplacePositionWaitSeconds = 1f;
        private sealed class Peer
        {
            public Guid participantId;
            public int assignedSlot = 1, environmentInFlight;
            public uint connectionGeneration = 1;
            public PeerHandle handle = new PeerHandle { id = 1 };
            public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
        }
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient = true, hosting, replayingEnvironment;
        private bool TransportReady = true, HasManualPeer = true;
        private byte mySlot = 1;
        private int myFloor = 1, hostFloorCounter = 1;
        private uint sessionEpoch = 1;
#if ENV_ALIVE_ORIGINAL
        private int environmentActorSlot;
        private float environmentActorExpiresAt;
#else
        private readonly EnvironmentAttributionCore environmentAttribution = new EnvironmentAttributionCore();
#endif
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private readonly Dictionary<int, Component> world = new Dictionary<int, Component>();
        private readonly List<byte[]> wire = new List<byte[]>();
        private readonly List<byte[]> broadcasts = new List<byte[]>();
        private int hpReplays, brokenReplays;
        private static int checks, failures;
        private sealed class AssertionFailure : Exception {}

        private bool EnvironmentSceneReady() { return true; }
        private int EnvironmentId(byte kind, Component component) { return component.id; }
        // Capturing a send is not host admission. Tests explicitly select deliveries;
        // the second initial datagram is lost and is never passed to host Handle.
        private void SendWorldPacket(byte[] packet, PeerHandle destination) { wire.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source)
        { Component value; return world.TryGetValue(id, out value) ? value : null; }
        private bool TryReplayMajorHitPoints(int id, Vector2 position, float hp)
        {
            Component value;
            if (!world.TryGetValue(id, out value)) return false;
            ((MajorBreakable)value).HitPoints = hp;
            hpReplays++;
            return true;
        }
        private bool TryReplayEnvironmentState(byte[] packet)
        {
            if (packet[25] != EnvironmentMajor || packet[24] != EnvironmentBroken)
                throw new NotSupportedException("Non-Major terminal replay boundary");
            ((MajorBreakable)world[BitConverter.ToInt32(packet, 8)]).IsDestroyed = true;
            brokenReplays++;
            return true;
        }
        private static bool IsEnvironmentDirection(byte direction) { return direction < 4; }
        private bool IsChestCarrySourceTerminal(int id) { return false; }
        private byte OpenChestForClient(int id, Vector2 position) { throw new NotSupportedException(); }
        private bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw new NotSupportedException(); }
        private bool TrySpawnFoldingTable(object spawn) { throw new NotSupportedException(); }
        private bool TryReplayChestOpen(int id, Vector2 position) { throw new NotSupportedException(); }
        private bool TryReplayChestCarrySource(int id, Vector2 position) { throw new NotSupportedException(); }
        private byte ApplyEnvironmentFlipRequest(byte[] packet, int id, int slot, uint txn, PeerHandle source) { throw new NotSupportedException(); }
        private void ApplyEnvironmentTrapRequest(int id, int slot, uint txn, PeerHandle source, Vector2 position) { throw new NotSupportedException(); }
        private byte ReplyEnvironmentTerminalState(int id, uint txn, PeerHandle source) { throw new NotSupportedException("Missing/terminal host lookup boundary"); }
        private const byte EnvironmentLedgerRetryable = 5;
        private void SettleChestKey(uint txn, byte status) { }
        private bool HasChestKeyEscrow(uint txn) { return false; }
        private void CancelUnsentChestKeys(float now) { }
        private bool TrySendQueuedEnvironmentRequest(byte[] packet) { SendWorldPacket(packet, manualPeer); return true; }
        private void HandleCursePotRequest(byte[] packet, Peer connection) { throw new NotSupportedException(); }
        private void HandleCursePotState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleCrestDoorState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleKickableState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleFireplaceState(byte[] packet) { throw new NotSupportedException(); }
        private void HandlePressureDoorState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleTorchState(TorchEvent value) { throw new NotSupportedException(); }
        private void HandleDemonFaceWaterState(DemonFaceWaterEvent value) { throw new NotSupportedException(); }
        private void TryReplayDragunBridge(EnvironmentState state) { throw new NotSupportedException(); }
        private byte ApplyFireplaceRequest(byte[] packet, int slot, bool wait) { throw new NotSupportedException(); }
        private byte ApplyKickableRequest(byte[] packet, int slot) { throw new NotSupportedException(); }
        private byte ApplyTorchRequest(TorchEvent value) { throw new NotSupportedException(); }
        private byte ApplyTruthChestRequest(int id)
        { throw new NotSupportedException("Truth chest requests are outside the environment alive fixture."); }
        private byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent value) { throw new NotSupportedException(); }
        private void LogBoth(string text) {}
        private void EnvironmentLogThrottled(string key, string text) {}
        private void ProfileRetry() {}
        private double ProfileSeconds(long ticks) { return 0; }
        private void PerfDeferredWork(double ms, string name) {}
        private void PerfBusinessApplied(float at, string name) {}
        private static bool Near(float a, float b) { return Math.Abs(a - b) < .0001f; }
        private static void Check(bool value, string name)
        {
            checks++;
            if (value) return;
            failures++;
            Console.WriteLine("FAIL " + name);
            throw new AssertionFailure();
        }
        private static EtgMultiplayerPlugin Client(Component target)
        {
            Time.unscaledTime = 10f;
            var client = new EtgMultiplayerPlugin();
            client.world.Add(target.id, target);
            return client;
        }
        private static EtgMultiplayerPlugin Host(MajorBreakable target)
        {
            var host = new EtgMultiplayerPlugin { IsClient = false, hosting = true };
            host.world.Add(target.id, target);
            host.environmentIndex.Add(target.id, target);
            return host;
        }
        private void ReceiveState(byte[] packet)
        {
            // Independent modeled frames reset the actual inline-replay allowance.
            ResetEnvironmentScanBudget();
            HandleEnvironmentState(packet);
        }
        private static byte[] State(int id, byte kind, byte status, uint revision, float hp)
        {
            var publisher = new EtgMultiplayerPlugin { IsClient = false, hosting = true };
            publisher.PublishEnvironmentState(new EnvironmentState {
                id = id, kind = kind, revision = revision, hitPoints = hp,
                position = new Vector2(2f, 3f), destroyed = status == EnvironmentBroken
            }, status);
            return publisher.broadcasts[0];
        }
        private static byte[] Ack(byte status, uint txn, int id)
        {
            var publisher = new EtgMultiplayerPlugin { IsClient = false, hosting = true };
            publisher.SendEnvironmentAck(new PeerHandle { id = 1 }, status, txn, id, 0f);
            return publisher.wire[0];
        }
        private void RegisterLegacy(int id, uint txn)
        {
            byte[] packet = BuildEnvironmentRequestPacket(id, EnvironmentMajor, 10f, new Vector2(2f, 3f), txn);
            RegisterEnvironmentRequest(packet, id, txn, Time.unscaledTime);
        }
        private static void TwoHitsAndLostSecond()
        {
            var clientMajor = new MajorBreakable();
            var hostMajor = new MajorBreakable();
            var client = Client(clientMajor);
            var host = Host(hostMajor);
            var peer = new Peer();
            Instance = client;
            Check(!MajorDamagePrefix(clientMajor, 10f, new Vector2(1f, 0f), false, false, false), "first ordinary collision redirects damage");
            Check(!MajorDamagePrefix(clientMajor, 10f, new Vector2(0f, -1f), false, false, false), "second ordinary collision redirects damage");
            Check(client.wire.Count == 2 && client.pendingEnvironmentRequests.Count == 2
                && clientMajor.calls == 0 && Near(clientMajor.HitPoints, 100f), "two original requests are pending without local damage");
            byte[] first = client.wire[0], second = client.wire[1];
            uint one = BitConverter.ToUInt32(first, 12), two = BitConverter.ToUInt32(second, 12);
            Check(one == 1 && two == 2 && BitConverter.ToInt32(second, 8) == 37
                && second[27] == 0 && Near(BitConverter.ToSingle(second, 28), 10f), "distinct sequential transactions preserve ordinary damage input");
            host.HandleEnvironmentRequest(first, peer);
            Check(peer.environmentLedger.Contains(one) && !peer.environmentLedger.Contains(two)
                && peer.environmentLedger.Count == 1 && host.pendingHostEnvironmentCount == 1
                && hostMajor.calls == 0, "second lost datagram has never reached host admission");
            Instance = host;
            host.TickHostEnvironmentRequests();
            Check(hostMajor.calls == 1 && Near(hostMajor.HitPoints, 90f) && !hostMajor.IsDestroyed
                && host.broadcasts.Count == 1 && host.wire.Count == 1, "first host apply publishes nonterminal HP90 and precise ACK");
            client.ReceiveState(host.broadcasts[0]);
            Check(client.pendingEnvironmentRequests.ContainsKey(two), "Alive HP90 preserves unadmitted second transaction");
            Check(client.pendingEnvironmentRequests.Count == 2 && client.pendingEnvironmentRequests.ContainsKey(one)
                && Near(clientMajor.HitPoints, 90f) && client.hpReplays == 1
                && !client.environmentStates[37].destroyed, "Alive synchronizes HP without acknowledging either request");
            client.HandleEnvironmentAck(host.wire[0]);
            client.HandleEnvironmentAck(host.wire[0]);
            Check(client.pendingEnvironmentRequests.Count == 1 && client.pendingEnvironmentRequests.ContainsKey(two)
                && client.environmentRequestAcks == 1, "first and duplicate ACK retire exactly transaction one");
            Time.unscaledTime = 10.34f;
            client.TickEnvironmentRequests();
            Check(client.wire.Count == 2, "second waits for original retry deadline");
            Time.unscaledTime = 10.36f;
            client.TickEnvironmentRequests();
            Check(client.wire.Count == 3 && Object.ReferenceEquals(client.wire[2], second)
                && BitConverter.ToUInt32(client.wire[2], 12) == two
                && client.pendingEnvironmentRequests[two].attempts == 2
                && Near(client.pendingEnvironmentRequests[two].firstSentAt, 10f)
                && client.environmentRequestRetries == 1 && !peer.environmentLedger.Contains(two), "retry sends the original unadmitted transaction and retains first-send deadline");
            host.HandleEnvironmentRequest(client.wire[2], peer);
            Check(peer.environmentLedger.Contains(two) && peer.environmentLedger.Highest == two
                && host.pendingHostEnvironmentCount == 1, "original second transaction is now admitted after transaction one");
            host.TickHostEnvironmentRequests();
            Check(hostMajor.calls == 2 && Near(hostMajor.HitPoints, 80f) && !hostMajor.IsDestroyed
                && hostMajor.sourceFlags == 0 && Near(hostMajor.sourceDirection.y, -1f)
                && host.environmentRequestsApplied == 2, "retry performs second relative damage exactly once preserving five parameters");
            host.HandleEnvironmentRequest(second, peer);
            host.TickHostEnvironmentRequests();
            Check(hostMajor.calls == 2 && Near(hostMajor.HitPoints, 80f)
                && host.environmentRequestDuplicates == 1 && host.pendingHostEnvironmentCount == 0
                && peer.environmentLedger.Count == 2, "host duplicate retry never repeats damage");
            client.HandleEnvironmentAck(host.wire[1]);
            client.HandleEnvironmentAck(host.wire[2]);
            client.ReceiveState(host.broadcasts[1]);
            Check(client.pendingEnvironmentRequests.Count == 0 && client.environmentRequestAcks == 2
                && client.hpReplays == 2 && Near(clientMajor.HitPoints, 80f), "second exact and duplicate ACK finish requests and HP converges to 80");
            Time.unscaledTime = 12f;
            client.TickEnvironmentRequests();
            Check(client.wire.Count == 3 && hostMajor.calls == 2, "completed transactions produce no further retry or damage");
        }
        private static void AliveVersionsAndNeighbor()
        {
            var major = new MajorBreakable();
            var client = Client(major);
            client.SendEnvironmentRequest(major, EnvironmentMajor, 10f);
            client.SendEnvironmentRequest(major, EnvironmentMajor, 10f);
            client.ReceiveState(State(37, EnvironmentMajor, EnvironmentAlive, 4, 90f));
            Check(client.pendingEnvironmentRequests.Count == 2 && client.hpReplays == 1 && Near(major.HitPoints, 90f), "new Alive keeps both pending transactions");
            EnvironmentState accepted = client.environmentStates[37];
            client.ReceiveState(State(37, EnvironmentMajor, EnvironmentAlive, 4, 55f));
            client.ReceiveState(State(37, EnvironmentMajor, EnvironmentAlive, 3, 20f));
            Check(client.pendingEnvironmentRequests.Count == 2 && client.hpReplays == 1
                && Object.ReferenceEquals(accepted, client.environmentStates[37]) && Near(major.HitPoints, 90f), "duplicate and older Alive revision have no new effect");
            client.ReceiveState(State(37, EnvironmentMajor, EnvironmentAlive, 5, 80f));
            Check(client.pendingEnvironmentRequests.ContainsKey(1) && client.pendingEnvironmentRequests.ContainsKey(2)
                && client.hpReplays == 2 && Near(major.HitPoints, 80f)
                && client.environmentStates[37].revision == 5, "newer Alive updates HP and still preserves pending transactions");
            var neighbor = new MajorBreakable { id = 38 };
            client.world.Add(38, neighbor);
            client.SendEnvironmentRequest(neighbor, EnvironmentMajor, 10f);
            client.ReceiveState(State(38, EnvironmentMajor, EnvironmentAlive, 1, 95f));
            Check(client.pendingEnvironmentRequests.Count == 3 && client.pendingEnvironmentRequests.ContainsKey(1)
                && client.pendingEnvironmentRequests.ContainsKey(2) && client.pendingEnvironmentRequests[3].id == 38
                && Near(major.HitPoints, 80f) && Near(neighbor.HitPoints, 95f), "neighbor Alive cannot cancel any object's unanswered damage");
        }
        private static void BusyAndExactAck()
        {
            var major = new MajorBreakable();
            var client = Client(major);
            client.SendEnvironmentRequest(major, EnvironmentMajor, 10f);
            client.SendEnvironmentRequest(major, EnvironmentMajor, 10f);
            client.SendEnvironmentRequest(new MajorBreakable { id = 38 }, EnvironmentMajor, 10f);
            client.HandleEnvironmentAck(Ack(EnvironmentAckBusy, 1, 37));
            Check(client.pendingEnvironmentRequests.Count == 3 && client.pendingEnvironmentRequests.ContainsKey(1)
                && client.environmentRequestAcks == 0, "Busy ACK does not retire an unadmitted transaction");
            client.HandleEnvironmentAck(Ack(EnvironmentAckApplied, 1, 37));
            client.HandleEnvironmentAck(Ack(EnvironmentAckApplied, 1, 37));
            Check(client.pendingEnvironmentRequests.Count == 2 && client.pendingEnvironmentRequests.ContainsKey(2)
                && client.pendingEnvironmentRequests.ContainsKey(3) && client.environmentRequestAcks == 1, "precise Applied ACK only removes its named transaction");
            client.HandleEnvironmentAck(Ack(EnvironmentAckUnknown, 3, 38));
            Check(client.pendingEnvironmentRequests.Count == 1 && client.pendingEnvironmentRequests.ContainsKey(2)
                && client.environmentRequestUnknown == 1, "neighbor Unknown ACK only rejects its named transaction");
            client.HandleEnvironmentAck(Ack(EnvironmentAckTerminal, 2, 37));
            Check(client.pendingEnvironmentRequests.Count == 0 && client.environmentRequestAcks == 2, "precise Terminal ACK retires its own remaining transaction");
        }
        private static void TrustedBrokenCleanup()
        {
            // Trusted Broken inputs exercise preserved terminal behavior separately;
            // the loss-recovery case above never kills or manufactures a terminal.
            var major = new MajorBreakable();
            var client = Client(major);
            client.SendEnvironmentRequest(major, EnvironmentMajor, 10f);
            client.SendEnvironmentRequest(major, EnvironmentMajor, 10f);
            client.SendEnvironmentRequest(new MajorBreakable { id = 38 }, EnvironmentMajor, 10f);
            client.pendingEnvironmentSends.Add(client.BuildEnvironmentRequestPacket(37, EnvironmentMajor, 10f, Vector2.zero, 4));
            byte[] queuedNeighbor = client.BuildEnvironmentRequestPacket(38, EnvironmentMajor, 10f, Vector2.zero, 5);
            client.pendingEnvironmentSends.Add(queuedNeighbor);
            byte[] broken = State(37, EnvironmentMajor, EnvironmentBroken, 3, 0f);
            client.ReceiveState(broken);
            Check(client.pendingEnvironmentRequests.Count == 1 && client.pendingEnvironmentRequests[3].id == 38
                && client.pendingEnvironmentSends.Count == 1 && Object.ReferenceEquals(client.pendingEnvironmentSends[0], queuedNeighbor)
                && client.environmentStates[37].destroyed && client.brokenReplays == 1, "new trusted Broken clears only its object's pending and queued legacy requests");
            client.RegisterLegacy(37, 6);
            client.RegisterLegacy(37, 7);
            client.pendingEnvironmentSends.Add(client.BuildEnvironmentRequestPacket(37, EnvironmentMajor, 10f, Vector2.zero, 8));
            client.ReceiveState(broken);
            Check(client.pendingEnvironmentRequests.Count == 1 && client.pendingEnvironmentRequests.ContainsKey(3)
                && client.pendingEnvironmentSends.Count == 1 && client.brokenReplays == 1, "same-revision trusted Broken cleans legacy without repeating replay");
            client.RegisterLegacy(37, 9);
            EnvironmentState terminal = client.environmentStates[37];
            client.ReceiveState(State(37, EnvironmentMajor, EnvironmentBroken, 2, 0f));
            Check(client.pendingEnvironmentRequests.Count == 2 && client.pendingEnvironmentRequests.ContainsKey(9)
                && Object.ReferenceEquals(terminal, client.environmentStates[37]) && client.brokenReplays == 1, "older Broken revision has no new cleanup or replay effect");
            client.ReceiveState(State(37, EnvironmentMajor, EnvironmentBroken, 4, 0f));
            Check(client.pendingEnvironmentRequests.Count == 1 && client.pendingEnvironmentRequests.ContainsKey(3)
                && client.brokenReplays == 2, "newer trusted Broken keeps existing terminal cleanup");
        }
        private static void NoPendingAndMinorAlive()
        {
            var major = new MajorBreakable();
            var client = Client(major);
            client.ReceiveState(State(37, EnvironmentMajor, EnvironmentAlive, 1, 90f));
            Check(client.pendingEnvironmentRequests.Count == 0 && client.environmentRequestAcks == 0
                && client.hpReplays == 1 && Near(major.HitPoints, 90f), "normal no-pending Alive remains an HP-only update");
            var minor = new MinorBreakable { id = 39 };
            client.SendEnvironmentRequest(minor, EnvironmentMinor, 10f);
            client.ReceiveState(State(39, EnvironmentMinor, EnvironmentAlive, 1, 0f));
            Check(client.pendingEnvironmentRequests.Count == 1 && client.pendingEnvironmentRequests[1].id == 39
                && !minor.IsBroken && client.hpReplays == 1, "non-Major Alive is also nonterminal for unanswered requests");
        }
        public static int Main()
        {
            foreach (Action test in new Action[] { TwoHitsAndLostSecond, AliveVersionsAndNeighbor,
                BusyAndExactAck, TrustedBrokenCleanup, NoPendingAndMinorAlive })
            {
                try { test(); }
                catch (AssertionFailure) {}
            }
            Console.WriteLine("ENVIRONMENT_ALIVE_PENDING_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
