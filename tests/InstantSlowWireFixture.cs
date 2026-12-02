using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull && rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
    }
    public class Component : Object
    {
        private GameObject attached;
        public GameObject gameObject
        {
            get
            {
                if (ReferenceEquals(attached, null)) { attached = new GameObject(); attached.Attach(this); }
                return attached;
            }
            set { attached = value; }
        }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component
    {
        public static readonly List<IEnumerator> Started = new List<IEnumerator>();
        public object StartCoroutine(IEnumerator routine) { Started.Add(routine); return routine; }
    }
    public class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        public void Attach(Component component) { component.gameObject = this; components.Add(component); }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component is T) return (T)(object)component;
            return null;
        }
        public T GetOrAddComponent<T>() where T : Component, new()
        {
            T found = GetComponent<T>();
            if (found == null) { found = new T(); Attach(found); }
            return found;
        }
    }
    public static class Mathf
    {
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Lerp(float first, float second, float amount)
        {
            return first + (second - first) * Math.Max(0f, Math.Min(1f, amount));
        }
    }
    public static class Time { public static float unscaledTime; }
}

public static class BraveTime { public static float DeltaTime = 0.25f; }
public sealed class HealthHaver : UnityEngine.Object { public bool IsDead; public bool IsAlive { get { return !IsDead; } } }
public sealed class AIActor : UnityEngine.MonoBehaviour
{
    public float LocalTimeScale = 1f;
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsNormalEnemy = true;
}
public class InstantlyDamageAllProjectile : UnityEngine.MonoBehaviour
{
    public bool DoesRadialSlow = true;
    public float RadialSlowInTime, RadialSlowHoldTime = 1f, RadialSlowOutTime = 0.5f,
        RadialSlowTimeModifier;
    public void ApplySlowToEnemy(AIActor target) { }
}

namespace Dungeonator
{
    public class RoomHandler { }
}

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int Value;
        public int id { get { return Value; } }
        public bool IsValid { get { return Value >= 0; } }
        public bool Equals(PeerHandle other) { return Value == other.Value; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return Value; }
    }

    internal abstract class SteamSocketsTransport : ITransport
    {
        public bool IsPeerCongested(PeerHandle peer) { throw new NotSupportedException(); }
        public abstract TransportState State { get; }
        public abstract int MaxDatagramBytes { get; }
        public abstract ReceiveResult Receive(out ReceivedPacket packet);
        public abstract SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] packet, int offset, int count);
        public abstract void Close(PeerHandle peer, DisconnectReason reason);
        public abstract void Dispose();
    }

    internal sealed class NetworkEnemyReplica : UnityEngine.MonoBehaviour { }

    public partial class EtgMultiplayerPlugin
    {
        private float lastStateBackpressureAt;
        private static bool CanBorrowEnvelopeInner(byte type) { return false; }
        private byte[] BorrowEnvelopeInnerBuffer(int length) { throw new NotSupportedException(); }
        private bool TryCoalesceWorldBroadcast(byte[] packet) { return false; }
        private sealed class EnemyState { internal AIActor actor; internal int floor; }

        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting = true, sessionStarted = true;
        private byte mySlot = 1;
        private int myFloor = 4, hostFloorCounter = 4;
        private uint sessionEpoch = 1;
        private PeerHandle manualPeer;
        private Guid wireSessionId = new Guid("11111111-1111-1111-1111-111111111111");
        private uint localOriginBinding = 11, currentEnvelopeBinding;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<byte[]> broadcasts = new List<byte[]>();
        internal readonly List<InstantSlowFrame> applied = new List<InstantSlowFrame>();
        private readonly List<Delivery> deliveries = new List<Delivery>();
        private readonly Dictionary<PeerHandle, SendResult> sendResults = new Dictionary<PeerHandle, SendResult>();
        private ITransport activeTransport;
        private bool localSessionLeftNatively, hasRosterRevision;
        private uint lastRosterEpoch, lastRosterRevision = 1;
        private float sinceLastRx;
        private const int MaxPeers = 3;
        private const byte MaxLobbyCharacterIdentity = 10, MsgIdentity = 6;
        private const uint Magic = WireProtocol.Magic;
        private const float PeerTimeout = 8f;
        private enum LinkState { Connected }
        private LinkState link;
        private string linkError;
        private long nativeLeaveSendsBlocked, sendAttempts, sendInvalidPackets, sendUnknownOpcodes,
            sendErrors, sendNotConnected, sendWouldBlock, sendDropped, packetsOut,
            packetsOutDroppedNoTransport, sendBulkPaused;
        private long broadcastPeerSends, broadcastPeerSkips;
        private bool broadcastSkipLogged;
        private const byte MsgEnemySnap = 0x10;
        private const byte MsgProjectileSnapshot = 0x30;
        private const int ProjectileRecordSize = 1;
        private bool TransportReady { get { return activeTransport != null; } }
        private bool HasManualPeer { get { return IsClient; } }
        private bool PeerSendable(PeerHandle peer) { return !peers[peer].transportRecoveryPending; }
        private void NoteUntoleratedDrop(Peer peer, byte opcode, string where) { }
        private sealed class GunSoulResetFrame { internal byte phase; }
        private sealed class GunSoulResetPlan
        {
            internal bool worldStarted;
            internal GunSoulResetFrame frame;
            internal readonly List<byte[]> worldPackets = new List<byte[]>();
        }
        private GunSoulResetPlan gunSoulReset;
        private long worldPacketsDroppedNoSession;

        private sealed class Delivery
        {
            internal byte[] packet;
            internal PeerHandle target;
            internal TransportSendPolicy policy;
        }

        private sealed class FixtureTransport : ITransport
        {
            internal EtgMultiplayerPlugin owner;
            public TransportState State { get { return TransportState.Connected; } }
            public int MaxDatagramBytes { get { return 1200; } }
            public ReceiveResult Receive(out ReceivedPacket packet) { packet = null; return ReceiveResult.Empty; }
            public SendResult TrySend(PeerHandle target, TransportSendPolicy policy, byte[] packet, int offset, int count)
            {
                SendResult result;
                if (!owner.sendResults.TryGetValue(target, out result)) result = SendResult.Sent;
                if (result == SendResult.Sent || result == SendResult.BufferConsumed)
                {
                    owner.sent.Add(packet);
                    owner.deliveries.Add(new Delivery { target = target, packet = packet, policy = policy });
                    if (!owner.IsClient && !owner.broadcasts.Contains(packet)) owner.broadcasts.Add(packet);
                }
                return result;
            }
            public void Close(PeerHandle peer, DisconnectReason reason) { }
            public void Dispose() { }
        }

        private void LogBoth(string message) { }
        private void ProfileSend(int bytes) { }
        private void NotePeerTrace(Peer peer, byte type, byte channel, bool outbound) { }
        private void ResetLobbyReadiness() { }
        private byte[] BuildIdentityPacket(int slot, byte character, Guid participant)
        { throw new FixtureAssertion("unexpected host identity forwarding"); }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        {
            byte[] value = new byte[16];
            Array.Copy(packet, offset, value, 0, 16);
            return new Guid(value);
        }
        private void RemoveRemotePlayer(int slot)
        {
            Peer removed;
            if (remotePlayers.TryGetValue(slot, out removed)) RetireRemoteIdentity(slot, removed);
            remotePlayers.Remove(slot);
        }
        private void Announce(int slot, uint binding, uint sequence = 1)
        {
            byte[] packet = new byte[56];
            BitConverter.GetBytes(Magic).CopyTo(packet, 0);
            packet[4] = MsgIdentity; packet[5] = (byte)slot; packet[7] = ProtocolRevision;
            new Guid("22222222-2222-2222-2222-22222222222" + slot).ToByteArray().CopyTo(packet, 8);
            BitConverter.GetBytes(binding).CopyTo(packet, 24);
            wireSessionId.ToByteArray().CopyTo(packet, 28);
            BitConverter.GetBytes(sessionEpoch).CopyTo(packet, 44);
            BitConverter.GetBytes(sequence).CopyTo(packet, 48);
            BitConverter.GetBytes(lastRosterRevision).CopyTo(packet, 52);
            Require(IsCompletePacket(packet), "identity rejected by real completeness branch");
            HandleIdentityAnnouncement(packet, manualPeer);
        }

        private sealed class Peer
        {
            internal bool stablePoof;
            internal int assignedSlot;
            internal uint originBinding;
            internal PeerHandle handle;
            internal float lastRx;
            internal bool recoveryRequired, transportRecoveryPending, contentVerified = true, hasIdentity;
            internal byte claimedSlot, charIdentity;
            internal Guid participantId;
            internal uint connectionGeneration = 1, datagramsSentTo;
            internal float lastTxAt;
        }
        private Peer FindPeerBySlot(int slot)
        {
            foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer;
            return null;
        }
        private uint LocalOriginBinding() { return IsClient ? localOriginBinding : 10u; }
        private void EnsureWireSession() { }
        private const int WorldEnvelopeSize = 36;
        private const byte MsgWorldEnvelope = 0x0F, MsgPlayerState = 3, MsgEnemyRequest = 0x13,
            MsgGoopChunk = 0x80, MsgGoopBaselineBegin = 0x81, MsgGoopBaselineEnd = 0x82,
            MsgEnemyDeath = 0x19, MsgEnemyRemove = 0x1A, MsgGoopOps = 0x83, MsgPlayerViewport = 0x84;
        private long envelopeRejects, envelopeSessionRejects, envChunkEpochRejectsEver, envBeginEpochRejectsEver,
            envEndEpochRejectsEver, envDeathEpochRejectsEver, envRemoveEpochRejectsEver, envSessionGoopOpRejects,
            wireSessionRejects, envChunkWireRejectsEver, envBeginWireRejectsEver, envEndWireRejectsEver,
            envelopeFloorRejects, envFloorRejectsChunk, envChunkFloorRejectsEver, envBeginFloorRejectsEver,
            envEndFloorRejectsEver, envFloorGoopOpRejects, envSrcMismatch, envSrcMismatchChunk, envChunkToDispatch;
        private enum FloorPacketTraceGate { Dispatch, PoseRoute, Epoch, Wire, Floor, Source }
        private void ProfileInvalidPacket(byte type) { }
        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate) { }
        private void ViewportGateRejected(string gate, string detail) { }
        private void ApplyEnvelopedRemotePose(byte[] packet, PeerHandle source, WireEnvelope envelope)
        { throw new FixtureAssertion("unexpected pose dispatch"); }
        private sealed class Readiness
        {
            internal bool Ready = true;
            internal string StageName { get { return "fixture"; } }
            internal bool AllowGameplayRequest() { return Ready; }
        }
        private readonly Readiness recoveryReadiness = new Readiness();

        internal static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        internal static bool IsNetworkEnemyReplica(UnityEngine.Component value) { return true; }
        internal int EnemyIdForActor(AIActor actor)
        {
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (ReferenceEquals(pair.Value.actor, actor)) return pair.Key;
            return -1;
        }
        private void StartCoroutine(IEnumerator routine) { UnityEngine.MonoBehaviour.Started.Add(routine); }
        private sealed class FixtureAssertion : Exception { internal FixtureAssertion(string message) : base(message) { } }
        private static int checks, failures, errors;
        private static void Require(bool value, string message) { if (!value) throw new FixtureAssertion(message); }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < 0.0001f; }
        private static void Check(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (FixtureAssertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
        }

        private static EtgMultiplayerPlugin Fresh(bool client, bool host)
        {
            UnityEngine.MonoBehaviour.Started.Clear();
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.IsClient = client;
            plugin.hosting = host;
            plugin.activeTransport = new FixtureTransport { owner = plugin };
            if (client)
            {
                plugin.AddPeer(0, 0);
                plugin.EnsureIdentityAnnouncementNamespace();
                plugin.hasRosterRevision = true;
                plugin.lastRosterEpoch = plugin.sessionEpoch;
                plugin.identityRosterMask = 15;
                plugin.Announce(0, 10);
                plugin.Announce(2, 12);
            }
            else plugin.AddPeer(3, 1030);
            Instance = plugin;
            return plugin;
        }

        private AIActor AddEnemy(int id, int floor)
        {
            AIActor actor = new AIActor();
            enemyStates[id] = new EnemyState { actor = actor, floor = floor };
            return actor;
        }

        private static byte[] Inner(byte[] wrapped)
        {
            WireEnvelope envelope;
            string error;
            Require(EnvelopeCodec.TryRead(wrapped, wrapped.Length, out envelope, out error), "invalid real envelope");
            byte[] inner = new byte[envelope.InnerLength];
            Array.Copy(wrapped, envelope.InnerOffset, inner, 0, inner.Length);
            return inner;
        }

        private void Receive(byte[] inner, PeerHandle source, uint binding = 0)
        {
            if (binding == 0) binding = (uint)(10 + inner[5]);
            HandleWorldEnvelope(EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, (ushort)myFloor,
                sessionEpoch, wireSessionId, binding), source);
        }

        private void AddPeer(int slot, int handle)
        {
            PeerHandle address = new PeerHandle { Value = handle };
            peers[address] = new Peer { assignedSlot = slot, originBinding = (uint)(10 + slot), handle = address };
        }

        private static byte[] Frame(byte slot, uint sequence, int enemy, int floor, float inTime,
            float holdTime, float outTime, float modifier)
        {
            byte[] packet = InstantSlowWire.Build(slot, sequence, enemy, floor, inTime, holdTime,
                outTime, modifier, ProtocolRevision);
            Require(packet != null, "valid fixture frame did not build");
            return packet;
        }

        private static InstantlyDamageAllProjectile Shot(float inTime, float hold, float outTime, float modifier)
        {
            InstantlyDamageAllProjectile shot = new InstantlyDamageAllProjectile {
                RadialSlowInTime = inTime, RadialSlowHoldTime = hold,
                RadialSlowOutTime = outTime, RadialSlowTimeModifier = modifier
            };
            return shot;
        }

        private static bool Valid(byte[] packet)
        {
            return InstantSlowWire.Valid(packet, ProtocolRevision);
        }

        private static void RunTimeline()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            AIActor actor = plugin.AddEnemy(1, 4);
            BraveTime.DeltaTime = 0.25f;
            IEnumerator routine = plugin.RadialSlowProgram(actor, 0.5f, 1f, 0.5f, 0.25f);
            Require(routine.MoveNext(), "timeline in-phase did not start");
            Require(Near(actor.LocalTimeScale, 0.625f), "timeline in-phase first write");
            Require(routine.MoveNext(), "timeline in-phase second step missing");
            Require(Near(actor.LocalTimeScale, 0.25f), "timeline in-phase interpolation");
            Require(routine.MoveNext(), "timeline hold did not start");
            Require(Near(actor.LocalTimeScale, 0.25f), "timeline hold value");
            while (routine.MoveNext()) { }
            Require(Near(actor.LocalTimeScale, 1f), "timeline terminal restore");
        }

        private static void RunWireShape()
        {
            byte[] packet = Frame(1, 7u, 9, 4, 0.5f, 1f, 0.5f, 0.25f);
            Require(packet.Length == 32 && packet[4] == 0x23 && packet[5] == 1 && packet[6] == 0 && packet[7] == ProtocolRevision
                && BitConverter.ToUInt32(packet, 8) == 7u && BitConverter.ToUInt16(packet, 12) == 9
                && BitConverter.ToUInt16(packet, 14) == 4
                && Near(BitConverter.ToSingle(packet, 16), 0.5f)
                && Near(BitConverter.ToSingle(packet, 20), 1f)
                && Near(BitConverter.ToSingle(packet, 24), 0.5f)
                && Near(BitConverter.ToSingle(packet, 28), 0.25f), "wire layout changed");
            Require(Valid(packet), "valid frame rejected");
            foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                byte[] bad = (byte[])packet.Clone();
                BitConverter.GetBytes(value).CopyTo(bad, 16);
                Require(!Valid(bad), "non-finite in-time accepted");
            }
            byte[] negative = (byte[])packet.Clone(); BitConverter.GetBytes(-1f).CopyTo(negative, 20);
            Require(!Valid(negative), "negative hold accepted");
            byte[] modifier = (byte[])packet.Clone(); BitConverter.GetBytes(1.01f).CopyTo(modifier, 28);
            Require(!Valid(modifier), "modifier above one accepted");
            byte[] sequence = (byte[])packet.Clone(); BitConverter.GetBytes(0u).CopyTo(sequence, 8);
            Require(!Valid(sequence), "zero sequence accepted");
            byte[] slot = (byte[])packet.Clone(); slot[5] = 4;
            Require(!Valid(slot), "slot above three accepted");
            byte[] revision = (byte[])packet.Clone(); revision[7] = 2;
            Require(!Valid(revision), "foreign revision accepted");
        }

        private static void HostBroadcast()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            AIActor actor = plugin.AddEnemy(3, 4);
            plugin.SubmitInstantSlow(actor, 0.5f, 1f, 0.5f, 0.25f);
            Require(plugin.broadcasts.Count == 1, "host did not broadcast exactly once");
            byte[] packet = Inner(plugin.broadcasts[0]);
            Require(packet[5] == 0 && BitConverter.ToUInt16(packet, 12) == 3
                && BitConverter.ToUInt16(packet, 14) == 4, "host broadcast identity changed");
            Require(Near(BitConverter.ToSingle(packet, 16), 0.5f)
                && Near(BitConverter.ToSingle(packet, 20), 1f)
                && Near(BitConverter.ToSingle(packet, 24), 0.5f)
                && Near(BitConverter.ToSingle(packet, 28), 0.25f), "host broadcast programme changed");
        }

        private static void ClientRequest()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(5, 4);
            plugin.SubmitInstantSlow(actor, 0.5f, 1f, 0.5f, 0.25f);
            Require(plugin.sent.Count == 1, "client did not send one request");
            byte[] packet = Inner(plugin.sent[0]);
            Require(packet[5] == 1 && BitConverter.ToUInt16(packet, 12) == 5
                && BitConverter.ToUInt16(packet, 14) == 4, "client request identity changed");
            Require(plugin.pendingInstantSlow.Count == 1, "client request did not retain retry state");
        }

        private static void ClientTick()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(6, 4);
            plugin.SubmitInstantSlow(actor, 0.5f, 1f, 0.5f, 0.25f);
            byte[] original = plugin.sent[0];
            Time.unscaledTime = 0f;
            plugin.TickInstantSlow();
            Require(plugin.sent.Count == 1, "client retried before its delay");
            Time.unscaledTime = 0.16f;
            plugin.TickInstantSlow();
            Require(plugin.sent.Count == 2 && ReferenceEquals(plugin.sent[1], original),
                "client retry did not reuse the wrapped packet");
            Time.unscaledTime = 4.1f;
            plugin.TickInstantSlow();
            Require(plugin.pendingInstantSlow.Count == 0, "client request did not expire");
            Require(plugin.instantSlowRejectedClient == 1,
                "expired request was not counted");
        }

        private static void HostReceiveAndRelay()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            AIActor actor = plugin.AddEnemy(7, 4);
            plugin.AddPeer(1, 100);
            byte[] packet = Frame(1, 10u, 7, 4, 0f, 1f, 0f, 0.5f);
            plugin.Receive(packet, new PeerHandle { Value = 100 });
            Require(plugin.instantSlowRelayed == 1 && plugin.broadcasts.Count == 1,
                "host did not apply and relay the client request");
            Require(plugin.instantSlowClientApplied == 1 && plugin.instantSlowHostApplied == 0,
                "host counter classified the client request as a host cast");
            Require(Inner(plugin.broadcasts[0])[5] == 1, "relay lost the source slot");
            Require(BitConverter.ToUInt32(plugin.broadcasts[0], 28) == 11, "relay lost original binding");
        }

        private static void ClientReceive()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(8, 4);
            byte[] packet = Frame(0, 11u, 8, 4, 0f, 1f, 0f, 0.5f);
            plugin.Receive(packet, new PeerHandle { Value = 0 });
            Require(plugin.instantSlowHostApplied == 1 && plugin.broadcasts.Count == 0,
                "client did not apply the host broadcast once");
            plugin.Receive(packet, new PeerHandle { Value = 0 });
            Require(plugin.instantSlowHostApplied == 1 && plugin.instantSlowDuplicates == 1,
                "duplicate host broadcast was applied twice");
        }

        private static void ClientApplyClearsRetry()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(16, 4);
            plugin.SubmitInstantSlow(actor, 0f, 1f, 0f, 0.5f);
            uint sequence = BitConverter.ToUInt32(Inner(plugin.sent[0]), 8);
            plugin.Receive(Frame(1, sequence, 16, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.pendingInstantSlow.Count == 0,
                "applied host answer left the client request retrying");
        }

        private static void ClientKeepsRetryForForeignSequence()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(17, 4);
            plugin.SubmitInstantSlow(actor, 0f, 1f, 0f, 0.5f);
            plugin.Receive(Frame(0, 101u, 17, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.pendingInstantSlow.Count == 1, "host cast retired an unrelated client request");
            plugin.Receive(Frame(2, 1u, 17, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.pendingInstantSlow.Count == 1, "another slot retired the client request");
            plugin.Receive(Frame(1, 99u, 17, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.pendingInstantSlow.Count == 1, "foreign sequence retired the client request");
        }

        private static void ClientAcceptsRelayedClientSource()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(21, 4);
            plugin.Receive(Frame(2, 70u, 21, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.instantSlowClientApplied == 1 && plugin.instantSlowInvalid == 0,
                "client rejected the host relay of another player's slow");
            plugin.Receive(Frame(2, 71u, 21, 4, 0f, 1f, 0f, 0.5f),
                new PeerHandle { Value = 202 });
            Require(plugin.instantSlowClientApplied == 1,
                "client accepted a relay attributed to the wrong source");
        }

        private static void ClientExpiryCountsOnce()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(22, 4);
            Time.unscaledTime = 0f;
            plugin.SubmitInstantSlow(actor, 0f, 1f, 0f, 0.5f);
            Time.unscaledTime = 4.1f;
            plugin.TickInstantSlow();
            plugin.TickInstantSlow();
            Require(plugin.pendingInstantSlow.Count == 0 && plugin.instantSlowRejectedClient == 1,
                "expired request was counted more than once or retained");
        }

        private static void ClientApplyKeepsOtherTargets()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor first = plugin.AddEnemy(18, 4);
            AIActor second = plugin.AddEnemy(19, 4);
            plugin.SubmitInstantSlow(first, 0f, 1f, 0f, 0.5f);
            plugin.SubmitInstantSlow(second, 0f, 1f, 0f, 0.5f);
            plugin.Receive(Frame(1, 1u, 18, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.pendingInstantSlow.Count == 1,
                "host answer for one target retired another target's request");
            Require(BitConverter.ToUInt16(Inner(plugin.pendingInstantSlow[2]
                .packet), InstantSlowWire.EnemyIdOffset) == 19,
                "retained request no longer names the other target");
        }

        private static void ClientApplyKeepsRepeatedRequestForSameTarget()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(20, 4);
            plugin.SubmitInstantSlow(actor, 0f, 1f, 0f, 0.5f);
            plugin.SubmitInstantSlow(actor, 0f, 1f, 0f, 0.5f);
            plugin.Receive(Frame(1, 1u, 20, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.pendingInstantSlow.Count == 1 && plugin.pendingInstantSlow.ContainsKey(2),
                "one host answer retired an unrelated later slow for the same target");
        }

        private static void StaleSequence()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            plugin.AddEnemy(9, 4);
            plugin.Receive(Frame(0, 20u, 9, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            plugin.Receive(Frame(0, 19u, 9, 4, 0f, 1f, 0f, 0.25f), new PeerHandle());
            Require(plugin.instantSlowHostApplied == 1 && plugin.instantSlowDuplicates == 1,
                "older sequence replaced a newer slow");
        }

        private static void DifferentSources()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            plugin.AddEnemy(10, 4);
            plugin.AddPeer(1, 101);
            plugin.AddPeer(2, 102);
            plugin.Receive(Frame(1, 30u, 10, 4, 0f, 1f, 0f, 0.5f), new PeerHandle { Value = 101 });
            plugin.Receive(Frame(2, 30u, 10, 4, 0f, 1f, 0f, 0.5f), new PeerHandle { Value = 102 });
            Require(plugin.instantSlowClientApplied == 2 && plugin.instantSlowDuplicates == 0,
                "two sources sharing a sequence were treated as one");
        }

        private static void WrongSourceOrFloor()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            plugin.AddEnemy(12, 4);
            plugin.AddPeer(1, 103);
            plugin.Receive(Frame(2, 40u, 12, 4, 0f, 1f, 0f, 0.5f), new PeerHandle { Value = 103 });
            Require(plugin.instantSlowRelayed == 0, "claimed slot differing from the connection was accepted");
            plugin.Receive(Frame(1, 41u, 12, 5, 0f, 1f, 0f, 0.5f), new PeerHandle { Value = 103 });
            Require(plugin.instantSlowRelayed == 0, "wrong-floor request was accepted");
            plugin.Receive(Frame(1, 42u, 12, 4, 0f, 1f, 0f, 0.5f), new PeerHandle { Value = 999 });
            Require(plugin.instantSlowRelayed == 0, "unknown connection was accepted");
        }

        private static void DeadOrForeignTarget()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(13, 4);
            actor.healthHaver.IsDead = true;
            plugin.Receive(Frame(0, 50u, 13, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.instantSlowHostApplied == 0, "dead target received a slow");
            actor.healthHaver.IsDead = false; actor.IsNormalEnemy = false;
            plugin.Receive(Frame(0, 51u, 13, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.instantSlowHostApplied == 0, "non-normal target received a slow");
            plugin.Receive(Frame(0, 52u, 99, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.instantSlowHostApplied == 0, "unknown target received a slow");
        }

        private static void ClearState()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            plugin.AddEnemy(14, 4);
            plugin.Receive(Frame(0, 60u, 14, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            plugin.ClearInstantSlow();
            plugin.Receive(Frame(0, 1u, 14, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.instantSlowHostApplied == 1 && plugin.instantSlowDuplicates == 0,
                "floor/session clear retained an old sequence");
        }

        private static void NativePostfixGate()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            AIActor actor = plugin.AddEnemy(15, 4);
            InstantlyDamageAllProjectile shot = Shot(0.5f, 1f, 0.5f, 0.25f);
            EtgMultiplayerPlugin.ApplySlowToEnemyPostfix(shot, actor);
            Require(plugin.broadcasts.Count == 1, "postfix did not broadcast the native slow");
            shot.DoesRadialSlow = false;
            EtgMultiplayerPlugin.ApplySlowToEnemyPostfix(shot, actor);
            Require(plugin.broadcasts.Count == 1, "non-slow projectile was reported");
            shot.DoesRadialSlow = true; shot.RadialSlowHoldTime = float.NaN;
            EtgMultiplayerPlugin.ApplySlowToEnemyPostfix(shot, actor);
            Require(plugin.broadcasts.Count == 1, "non-finite native fields were reported");
        }

        private static void ThreeEndpointRoundtrip()
        {
            EtgMultiplayerPlugin sender = Fresh(true, false);
            EtgMultiplayerPlugin host = Fresh(false, true);
            EtgMultiplayerPlugin observer = Fresh(true, false);
            observer.mySlot = 2;
            observer.localOriginBinding = 12;
            observer.Announce(0, 10, 2);
            observer.Announce(1, 11);
            host.AddPeer(1, 101);
            sender.SubmitInstantSlow(sender.AddEnemy(30, 4), 0f, 1f, 0.5f, 0f);
            host.AddEnemy(30, 4);
            observer.AddEnemy(30, 4);
            host.HandleWorldEnvelope(sender.sent[0], new PeerHandle { Value = 101 });
            Require(host.broadcasts.Count == 1 && host.instantSlowClientApplied == 1, "uplink did not apply");
            sender.HandleWorldEnvelope(host.broadcasts[0], sender.manualPeer);
            observer.HandleWorldEnvelope(host.broadcasts[0], observer.manualPeer);
            Require(sender.pendingInstantSlow.Count == 0, "real relay failed exact ACK");
            Require(observer.instantSlowClientApplied == 1, "real relay did not reach observer");
            host.HandleWorldEnvelope(sender.sent[0], new PeerHandle { Value = 101 });
            observer.HandleWorldEnvelope(host.broadcasts[1], observer.manualPeer);
            Require(host.instantSlowClientApplied == 1 && observer.instantSlowClientApplied == 1,
                "duplicate uplink/relay restarted slow");
        }

        private static void HostRecoveryBinding()
        {
            EtgMultiplayerPlugin host = Fresh(false, true);
            host.AddEnemy(31, 4);
            host.AddPeer(1, 101);
            PeerHandle address = new PeerHandle { Value = 101 };
            host.Receive(Frame(1, 100u, 31, 4, 0f, 1f, 0f, 0.5f), address);
            host.peers[address].originBinding = 21;
            host.Receive(Frame(1, 1u, 31, 4, 0f, 1f, 0f, 0.5f), address, 21);
            Require(host.instantSlowClientApplied == 2, "old binding watermark blocked restarted client");
            host.Receive(Frame(1, 101u, 31, 4, 0f, 1f, 0f, 0.5f), address, 11);
            Require(host.instantSlowClientApplied == 2 && host.broadcasts.Count == 2,
                "old binding was accepted after reconnect");
        }

        private static void ObserverRecoveryBinding()
        {
            EtgMultiplayerPlugin observer = Fresh(true, false);
            observer.AddEnemy(32, 4);
            observer.Receive(Frame(2, 100u, 32, 4, 0f, 1f, 0f, 0.5f), observer.manualPeer);
            observer.Announce(2, 22);
            observer.Receive(Frame(2, 1u, 32, 4, 0f, 1f, 0f, 0.5f), observer.manualPeer, 22);
            Require(observer.instantSlowClientApplied == 2, "observer retained old binding watermark");
            observer.Receive(Frame(2, 101u, 32, 4, 0f, 1f, 0f, 0.5f), observer.manualPeer, 12);
            Require(observer.instantSlowClientApplied == 2, "observer accepted retired binding");
        }

        private static void RetireOldPendingBinding()
        {
            EtgMultiplayerPlugin client = Fresh(true, false);
            client.SubmitInstantSlow(client.AddEnemy(33, 4), 0f, 1f, 0f, 0.5f);
            client.localOriginBinding = 21;
            Time.unscaledTime = 0.2f;
            client.TickInstantSlow();
            Require(client.pendingInstantSlow.Count == 0 && client.sent.Count == 1,
                "retry crossed the local binding transition");
        }

        private static void ExactAckTargetAndBinding()
        {
            EtgMultiplayerPlugin client = Fresh(true, false);
            client.SubmitInstantSlow(client.AddEnemy(34, 4), 0f, 1f, 0f, 0.5f);
            client.AddEnemy(35, 4);
            client.Receive(Frame(1, 1u, 35, 4, 0f, 1f, 0f, 0.5f), client.manualPeer);
            Require(client.pendingInstantSlow.Count == 1, "wrong target cleared request");
            client.Receive(Frame(1, 1u, 34, 4, 0f, 1f, 0f, 0.5f), client.manualPeer, 9);
            Require(client.pendingInstantSlow.Count == 1, "wrong binding cleared request");
            client.enemyStates.Remove(34);
            client.Receive(Frame(1, 1u, 34, 4, 0f, 1f, 0f, 0.5f), client.manualPeer);
            Require(client.pendingInstantSlow.Count == 0, "retired enemy prevented exact receipt cleanup");
        }

        private static void EnvelopeAndRecoveryGates()
        {
            EtgMultiplayerPlugin host = Fresh(false, true);
            host.AddEnemy(36, 4);
            host.AddPeer(1, 101);
            PeerHandle source = new PeerHandle { Value = 101 };
            byte[] packet = Frame(1, 1u, 36, 4, 0f, 1f, 0f, 0.5f);
            host.peers[source].recoveryRequired = true;
            host.Receive(packet, source);
            host.peers[source].recoveryRequired = false;
            host.recoveryReadiness.Ready = false;
            host.Receive(packet, source);
            host.recoveryReadiness.Ready = true;
            host.HandleWorldEnvelope(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 5, 1, host.wireSessionId, 11), source);
            host.HandleWorldEnvelope(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 4, 2, host.wireSessionId, 11), source);
            host.HandleWorldEnvelope(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 4, 1, Guid.NewGuid(), 11), source);
            Require(host.instantSlowClientApplied == 0 && host.broadcasts.Count == 0, "world/recovery gate was bypassed");
            host.Receive(packet, source);
            Require(host.instantSlowClientApplied == 1, "ready request failed after gate opened");
        }

        private static void SequenceWrap()
        {
            EtgMultiplayerPlugin client = Fresh(true, false);
            client.AddEnemy(37, 4);
            client.Receive(Frame(0, uint.MaxValue, 37, 4, 0f, 1f, 0f, 0.5f), client.manualPeer);
            client.Receive(Frame(0, 1, 37, 4, 0f, 1f, 0f, 0.5f), client.manualPeer);
            client.Receive(Frame(0, uint.MaxValue, 37, 4, 0f, 1f, 0f, 0.5f), client.manualPeer);
            Require(client.instantSlowHostApplied == 2 && client.instantSlowDuplicates == 1, "serial wrap changed");
        }

        private int PendingCount(string field)
        {
            FieldInfo member = typeof(EtgMultiplayerPlugin).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
            return member == null ? 0 : ((ICollection)member.GetValue(this)).Count;
        }

        private static void Team(out EtgMultiplayerPlugin sender, out EtgMultiplayerPlugin host,
            out EtgMultiplayerPlugin observer, uint senderBinding = 11)
        {
            sender = Fresh(true, false);
            host = Fresh(false, true);
            observer = Fresh(true, false);
            host.peers.Clear();
            host.AddPeer(1, 101);
            host.AddPeer(2, 102);
            host.peers[new PeerHandle { Value = 101 }].originBinding = senderBinding;
            sender.localOriginBinding = senderBinding;
            observer.mySlot = 2;
            observer.localOriginBinding = 12;
            observer.Announce(0, 10, 2);
            observer.Announce(1, 11);
            sender.AddEnemy(40, 4);
            host.AddEnemy(40, 4);
            observer.AddEnemy(40, 4);
        }

        private static void Deliver(EtgMultiplayerPlugin host, EtgMultiplayerPlugin recipient, int target)
        {
            foreach (Delivery delivery in host.deliveries)
                if (delivery.target.Value == target)
                {
                    Require(IsCompletePacket(delivery.packet), "slow rejected by real World completeness entry");
                    recipient.HandleWorldEnvelope(delivery.packet, recipient.manualPeer);
                }
        }

        private static void ObserverBackpressure(bool hostCast, SendResult accepted)
        {
            EtgMultiplayerPlugin sender, host, observer;
            Team(out sender, out host, out observer);
            PeerHandle blocked = new PeerHandle { Value = 102 };
            host.sendResults[blocked] = SendResult.WouldBlock;
            if (hostCast) host.SubmitInstantSlow(host.enemyStates[40].actor, 0f, 1f, 0f, .25f);
            else
            {
                sender.SubmitInstantSlow(sender.enemyStates[40].actor, 0f, 1f, 0f, .25f);
                host.HandleWorldEnvelope(sender.sent[0], new PeerHandle { Value = 101 });
                Deliver(host, sender, 101);
                Require(sender.pendingInstantSlow.Count == 0, "origin echo did not acknowledge the request");
                host.HandleWorldEnvelope(sender.sent[0], new PeerHandle { Value = 101 });
            }
            Require(host.sendWouldBlock == 1 && host.PendingCount("instantSlowDeliveries") == 1,
                "observer refusal was not retained independently of origin ACK");
            int originPackets = host.deliveries.FindAll(delivery => delivery.target.Value == 101).Count;
            Time.unscaledTime = .16f;
            host.TickInstantSlow();
            Require(host.sendWouldBlock == 2 && host.PendingCount("instantSlowDeliveries") == 1,
                "repeated WouldBlock advanced the observer delivery");
            host.sendResults[blocked] = accepted;
            Time.unscaledTime = .32f;
            host.TickInstantSlow();
            Deliver(host, observer, 102);
            Require(host.PendingCount("instantSlowDeliveries") == 0
                && observer.instantSlowHostApplied + observer.instantSlowClientApplied == 1,
                "accepted retry did not deliver the slow exactly once");
            Delivery sentToObserver = host.deliveries.Find(delivery => delivery.target.Value == 102);
            Require(sentToObserver != null && sentToObserver.policy.Channel == ChannelId.Event
                && sentToObserver.policy.Delivery == DeliveryKind.ReliableNoNagle
                && BitConverter.ToUInt32(sentToObserver.packet, 28) == (hostCast ? 10u : 11u)
                && BitConverter.ToUInt32(Inner(sentToObserver.packet), 8) == 1,
                "retry changed event policy, original binding or sequence");
            Time.unscaledTime = .5f;
            host.TickInstantSlow();
            Require(host.deliveries.FindAll(delivery => delivery.target.Value == 102).Count == 1
                && host.deliveries.FindAll(delivery => delivery.target.Value == 101).Count == originPackets,
                "accepted target remained in retry work");
        }

        private static void DelayedIdentity(bool absent)
        {
            EtgMultiplayerPlugin sender, host, observer;
            Team(out sender, out host, out observer, 21);
            if (absent) observer.RemoveRemotePlayer(1);
            sender.SubmitInstantSlow(sender.enemyStates[40].actor, 0f, 1f, 0f, .25f);
            host.HandleWorldEnvelope(sender.sent[0], new PeerHandle { Value = 101 });
            Deliver(host, sender, 101);
            Deliver(host, observer, 102);
            Deliver(host, observer, 102);
            Require(sender.pendingInstantSlow.Count == 0 && observer.instantSlowClientApplied == 0
                && observer.PendingCount("deferredInstantSlow") == 1,
                "new binding event was lost before its Control identity announcement");
            observer.Announce(1, 21);
            Require(observer.RemoteIdentityAdmitted(1, 21, observer.remotePlayers[1]), "real identity entry did not admit binding");
            Time.unscaledTime = .2f;
            observer.currentEnvelopeBinding = 999;
            observer.TickInstantSlow();
            Require(observer.instantSlowClientApplied == 1 && observer.PendingCount("deferredInstantSlow") == 0,
                "identity confirmation did not consume retained Event");
            Deliver(host, observer, 102);
            observer.TickInstantSlow();
            Require(observer.instantSlowClientApplied == 1 && observer.instantSlowDuplicates == 1,
                "deferred dispatch used another envelope binding or applied a duplicate");
            observer.Receive(Frame(1, 100, 40, 4, 0f, 1f, 0f, .5f), observer.manualPeer, 11);
            Require(observer.PendingCount("deferredInstantSlow") == 0 && observer.instantSlowClientApplied == 1,
                "late old binding was revived after identity replacement");
        }

        private static void DeferredRetirement(string change)
        {
            EtgMultiplayerPlugin sender, host, observer;
            Team(out sender, out host, out observer, 21);
            sender.SubmitInstantSlow(sender.enemyStates[40].actor, 0f, 1f, 0f, .25f);
            host.HandleWorldEnvelope(sender.sent[0], new PeerHandle { Value = 101 });
            Deliver(host, observer, 102);
            Require(observer.PendingCount("deferredInstantSlow") == 1, "precondition deferred Event missing");
            if (change == "retired")
            {
                observer.Announce(1, 21);
                observer.RetireRemoteIdentity(1, observer.remotePlayers[1]);
            }
            else if (change == "newer") observer.Announce(1, 31);
            else if (change == "expiry") Time.unscaledTime = 4.1f;
            else if (change == "floor") observer.myFloor++;
            else if (change == "wire") observer.wireSessionId = Guid.NewGuid();
            else if (change == "epoch") observer.sessionEpoch++;
            else if (change == "local") observer.localOriginBinding++;
            else if (change == "host") observer.peers[observer.manualPeer].connectionGeneration++;
            else if (change == "clear") observer.ClearInstantSlow();
            observer.TickInstantSlow();
            Require(observer.PendingCount("deferredInstantSlow") == 0 && observer.instantSlowClientApplied == 0,
                "deferred Event survived " + change);
            if (change == "expiry" || change == "retired" || change == "newer")
            {
                observer.Announce(1, 21, 3);
                observer.TickInstantSlow();
                Require(observer.instantSlowClientApplied == 0, "late Control revived retired deferred Event");
            }
        }

        private static void DeliveryRetirement(string change)
        {
            EtgMultiplayerPlugin sender, host, observer;
            Team(out sender, out host, out observer);
            PeerHandle blocked = new PeerHandle { Value = 102 };
            host.sendResults[blocked] = SendResult.WouldBlock;
            sender.SubmitInstantSlow(sender.enemyStates[40].actor, 0f, 1f, 0f, .25f);
            host.HandleWorldEnvelope(sender.sent[0], new PeerHandle { Value = 101 });
            Require(host.PendingCount("instantSlowDeliveries") == 1, "precondition refused send missing");
            if (change == "target") host.peers[blocked].originBinding++;
            else if (change == "generation") host.peers[blocked].connectionGeneration++;
            else if (change == "replacement") host.AddPeer(2, 102);
            else if (change == "origin") host.peers[new PeerHandle { Value = 101 }].originBinding++;
            else if (change == "floor") host.hostFloorCounter++;
            else if (change == "wire") host.wireSessionId = Guid.NewGuid();
            else if (change == "epoch") host.sessionEpoch++;
            else if (change == "clear") host.ClearInstantSlow();
            Time.unscaledTime = change == "expiry" ? 4.1f : .2f;
            host.sendResults[blocked] = SendResult.Sent;
            host.TickInstantSlow();
            Require(host.PendingCount("instantSlowDeliveries") == 0
                && host.deliveries.FindAll(delivery => delivery.target.Value == 102).Count == 0,
                "refused send crossed " + change);
        }

        private static void DelayedIdentityEnvelopeGates()
        {
            EtgMultiplayerPlugin client = Fresh(true, false);
            client.AddEnemy(40, 4);
            byte[] packet = Frame(2, 1, 40, 4, 0f, 1f, 0f, .25f);
            client.Receive(packet, new PeerHandle { Value = 999 }, 22);
            client.HandleWorldEnvelope(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 5, 1, client.wireSessionId, 22), client.manualPeer);
            client.HandleWorldEnvelope(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 4, 2, client.wireSessionId, 22), client.manualPeer);
            client.HandleWorldEnvelope(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 4, 1, Guid.NewGuid(), 22), client.manualPeer);
            Require(client.PendingCount("deferredInstantSlow") == 0 && client.instantSlowClientApplied == 0,
                "deferred path bypassed real World source/floor/epoch/wire gates");
        }

        private static void GunSoulWorldGate()
        {
            EtgMultiplayerPlugin host = Fresh(false, true);
            host.gunSoulReset = new GunSoulResetPlan { worldStarted = true, frame = new GunSoulResetFrame { phase = 2 } };
            host.SubmitInstantSlow(host.AddEnemy(40, 4), 0f, 1f, 0f, .25f);
            Require(host.sent.Count == 0,
                "slow bypassed world reset buffering");
            Time.unscaledTime = .2f;
            host.TickInstantSlow();
            Require(host.sent.Count == 0, "slow retry bypassed world reset buffering");
            host.gunSoulReset.frame.phase = 3;
            foreach (byte[] packet in host.gunSoulReset.worldPackets) host.BroadcastWorldPacket(packet);
            host.gunSoulReset.worldPackets.Clear();
            Time.unscaledTime = .4f;
            host.TickInstantSlow();
            Require(host.sent.Count == 1 && host.PendingCount("instantSlowDeliveries") == 0,
                "world reset release did not drain slow delivery");
        }

        private static void OrderedPendingEvents(bool identityDelay, bool interleaved = false)
        {
            EtgMultiplayerPlugin sender, host, observer;
            Team(out sender, out host, out observer, identityDelay ? 21u : 11u);
            PeerHandle target = new PeerHandle { Value = 102 };
            if (!identityDelay) host.sendResults[target] = SendResult.WouldBlock;
            sender.SubmitInstantSlow(sender.enemyStates[40].actor, 0f, 1f, 0f, .25f);
            host.HandleWorldEnvelope(sender.sent[0], new PeerHandle { Value = 101 });
            if (interleaved)
            {
                if (identityDelay)
                {
                    Deliver(host, observer, 102);
                    host.deliveries.Clear();
                    observer.Announce(1, 21);
                }
                else host.sendResults[target] = SendResult.Sent;
            }
            sender.SubmitInstantSlow(sender.enemyStates[40].actor, 0f, 1f, 0f, .5f);
            host.HandleWorldEnvelope(sender.sent[1], new PeerHandle { Value = 101 });
            if (identityDelay)
            {
                Deliver(host, observer, 102);
                observer.Announce(1, 21);
                observer.TickInstantSlow();
            }
            else
            {
                host.sendResults[target] = SendResult.Sent;
                Time.unscaledTime = .2f;
                host.TickInstantSlow();
                Deliver(host, observer, 102);
            }
            Require(observer.instantSlowClientApplied == 2 && observer.instantSlowDuplicates == 0,
                "pending consumption reordered consecutive slow events");
        }

        private static void RetryAllocation()
        {
            EtgMultiplayerPlugin sender, host, observer;
            Team(out sender, out host, out observer);
            host.sendResults[new PeerHandle { Value = 102 }] = SendResult.WouldBlock;
            AIActor actor = sender.enemyStates[40].actor;
            sender.SubmitInstantSlow(actor, 0f, 1f, 0f, .25f);
            sender.SubmitInstantSlow(actor, 0f, 1f, 0f, .5f);
            host.HandleWorldEnvelope(sender.sent[0], new PeerHandle { Value = 101 });
            host.HandleWorldEnvelope(sender.sent[1], new PeerHandle { Value = 101 });
            Require(sender.pendingInstantSlow.Count == 2 && host.PendingCount("instantSlowDeliveries") == 2,
                "fixture must hold two retries at each endpoint");
            Time.unscaledTime = .16f;
            host.TickInstantSlow();
            sender.TickInstantSlow();
            for (int tick = 0; tick < 200; tick++) { host.TickInstantSlow(); sender.TickInstantSlow(); }
            int sent = sender.sent.Count + host.sent.Count;
            long refused = host.sendWouldBlock;
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long before = allocated();
            for (int tick = 0; tick < 10000; tick++) { host.TickInstantSlow(); sender.TickInstantSlow(); }
            long bytes = allocated() - before;
            Console.WriteLine("INSTANT_SLOW_RETRY ticks_per_endpoint=10000 bytes=" + bytes);
            Require(bytes == 0 && sent == sender.sent.Count + host.sent.Count && refused == host.sendWouldBlock,
                "retained retries allocated or overtook the first queued event");
        }

        public static int Main(string[] args)
        {
            try
            {
                Harmony harmony = new Harmony("etgm.instant-slow.1153");
                new EtgMultiplayerPlugin().InstallInstantSlowHooks(harmony);
                MethodInfo apply = AccessTools.Method(typeof(InstantlyDamageAllProjectile), "ApplySlowToEnemy");
                Patches patches = Harmony.GetPatchInfo(apply);
                Require(patches != null && patches.Postfixes.Count == 1
                    && patches.Postfixes[0].owner == "etgm.instant-slow.1153",
                    "native ApplySlowToEnemy postfix was not installed");
            }
            catch (Exception error)
            {
                Console.WriteLine("ERROR installation | " + error);
                return 2;
            }
            Check("wire-shape-and-rejections", RunWireShape);
            Check("radial-slow-timeline", RunTimeline);
            Check("host-broadcast", HostBroadcast);
            Check("client-request", ClientRequest);
            Check("client-retry-and-expiry", ClientTick);
            Check("host-receive-and-relay", HostReceiveAndRelay);
            Check("client-receive-and-dedupe", ClientReceive);
            Check("client-apply-clears-retry", ClientApplyClearsRetry);
            Check("client-keeps-retry-for-foreign-sequence", ClientKeepsRetryForForeignSequence);
            Check("client-accepts-relayed-client-source", ClientAcceptsRelayedClientSource);
            Check("client-expiry-counts-once", ClientExpiryCountsOnce);
            Check("client-answer-keeps-other-targets", ClientApplyKeepsOtherTargets);
            Check("client-answer-keeps-repeated-same-target", ClientApplyKeepsRepeatedRequestForSameTarget);
            Check("stale-sequence", StaleSequence);
            Check("different-source-sequences", DifferentSources);
            Check("wrong-source-or-floor", WrongSourceOrFloor);
            Check("dead-or-foreign-target", DeadOrForeignTarget);
            Check("clear-floor-scope", ClearState);
            Check("native-postfix-gate", NativePostfixGate);
            Check("three-endpoint-roundtrip", ThreeEndpointRoundtrip);
            Check("host-recovery-binding", HostRecoveryBinding);
            Check("observer-recovery-binding", ObserverRecoveryBinding);
            Check("retire-old-pending-binding", RetireOldPendingBinding);
            Check("exact-ack-target-and-binding", ExactAckTargetAndBinding);
            Check("envelope-and-recovery-gates", EnvelopeAndRecoveryGates);
            Check("sequence-wrap", SequenceWrap);
            Check("observer-wouldblock-after-origin-ack", () => ObserverBackpressure(false, SendResult.Sent));
            Check("host-cast-wouldblock", () => ObserverBackpressure(true, SendResult.Sent));
            Check("observer-buffer-consumed", () => ObserverBackpressure(false, SendResult.BufferConsumed));
            Check("event-before-new-identity", () => DelayedIdentity(false));
            Check("event-before-absent-identity", () => DelayedIdentity(true));
            Check("deferred-envelope-gates", DelayedIdentityEnvelopeGates);
            Check("world-reset-delivery-gate", GunSoulWorldGate);
            Check("ordered-delivery-retry", () => OrderedPendingEvents(false));
            if (args.Length > 0 && args[0] == "--allocation") Check("retry-allocation", RetryAllocation);
            Check("ordered-identity-deferred", () => OrderedPendingEvents(true));
            Check("new-event-after-backpressure", () => OrderedPendingEvents(false, true));
            Check("new-event-after-identity", () => OrderedPendingEvents(true, true));
            foreach (string change in new[] { "retired", "newer", "expiry", "floor", "wire", "epoch", "local", "host", "clear" })
            {
                string selected = change;
                Check("deferred-retire-" + selected, () => DeferredRetirement(selected));
            }
            foreach (string change in new[] { "target", "generation", "replacement", "origin", "floor", "wire", "epoch", "expiry", "clear" })
            {
                string selected = change;
                Check("delivery-retire-" + selected, () => DeliveryRetirement(selected));
            }
            Console.WriteLine("INSTANT_SLOW checks=" + checks + " failures=" + failures + " errors=" + errors
                + " nativeUnity=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
