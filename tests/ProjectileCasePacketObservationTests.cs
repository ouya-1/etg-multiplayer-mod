using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using EtgMultiplayer;
using HarmonyLib;

// Offline acceptance fixture for the g165 packet observation.
//
// WHAT IS REAL HERE
//   * The twelve complete product source files below (protocol, transport,
//     delivery, message codec, transport wire, reflection transport) are compiled
//     verbatim, so ProjectileReflectionMessageCodec.TryRead,
//     ProjectileReflectionDeliveryWire, ProjectileReflectionTransportWire,
//     EnvelopeCodec and the real HandleProjectileReflectionTransport all run as
//     the product's own code.
//   * The real Harmony library installs the real prefix/finalizer/postfix pair on
//     those real members, and the observer source under test is the verbatim
//     extracted text of tests/RealPlayProjectilePacketObservation.cs.
//   * The envelope/dispatch chain is real for the reflection path: the entry
//     stand-in below calls the real EtgMultiplayerPlugin.HandleWorldEnvelope,
//     which reaches the real HandleProjectileReflectionTransport, which calls the
//     real ProjectileReflectionMessageDelivery.Receive, which calls the real
//     codec.  A real two-plugin handshake (Hello/Offer/Accept) establishes the
//     real delivery channels before a single delivery datagram is observed.
//
// WHAT IS A LABELLED STAND-IN
//   * UnityEngine.Time and JsonUtility (no Unity process runs here).
//   * EtgMultiplayerPlugin.HandlePacket itself: the product's session-level
//     dispatcher cannot be compiled offline, so the entry point below reproduces
//     its envelope gate and its C1 dispatch step and is marked as a stand-in.
//     The observer's own prefix/finalizer are installed on that member, so what
//     the offline run proves about them is the patch mechanics, the struct state
//     machine and the receipt, not the real session gate's decisions.
//   * The plugin's Unity-side peer tables, clock, send boundary and peer
//     bookkeeping, copied in shape from tests/ProjectileReflectionTransportTests.cs.
//   * RealPlayProbe.Arg/Log/output/projectileCaseName/ProjectileCaseMode/
//     projectileCasePhase: the probe host does not run here, and the real host
//     wiring is checked separately by syntax tree in the PowerShell entry.
//
// No Unity frame, no game process, no native execution, no network.

namespace UnityEngine
{
    public static class Time
    {
        public static float unscaledTime, realtimeSinceStartup;
        public static int frameCount;
    }

    // The only Unity API the receipt writer uses.  It is a plain reflection dump of
    // public fields so the fixture can read back exactly what was published.
    public static class JsonUtility
    {
        public static string ToJson(object value, bool pretty)
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            Write(text, value, 0, pretty);
            return text.ToString();
        }

        private static void Write(System.Text.StringBuilder text, object value, int depth, bool pretty)
        {
            if (value == null) { text.Append("null"); return; }
            Type type = value.GetType();
            if (type == typeof(string)) { WriteString(text, (string)value); return; }
            if (type == typeof(bool)) { text.Append((bool)value ? "true" : "false"); return; }
            if (type.IsPrimitive) { text.Append(Convert.ToString(value, CultureInfo.InvariantCulture)); return; }
            Array array = value as Array;
            if (array != null)
            {
                text.Append('[');
                for (int i = 0; i < array.Length; i++)
                {
                    if (i != 0) text.Append(',');
                    if (pretty) { text.Append('\n'); Indent(text, depth + 1); }
                    Write(text, array.GetValue(i), depth + 1, pretty);
                }
                if (pretty && array.Length != 0) { text.Append('\n'); Indent(text, depth); }
                text.Append(']');
                return;
            }
            text.Append('{');
            FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                if (i != 0) text.Append(',');
                if (pretty) { text.Append('\n'); Indent(text, depth + 1); }
                WriteString(text, fields[i].Name);
                text.Append(pretty ? ": " : ":");
                Write(text, fields[i].GetValue(value), depth + 1, pretty);
            }
            if (pretty && fields.Length != 0) { text.Append('\n'); Indent(text, depth); }
            text.Append('}');
        }

        private static void Indent(System.Text.StringBuilder text, int depth)
        { for (int i = 0; i < depth; i++) text.Append("  "); }

        private static void WriteString(System.Text.StringBuilder text, string value)
        {
            text.Append('"');
            foreach (char c in value)
            {
                if (c == '"' || c == '\\') text.Append('\\').Append(c);
                else if (c == '\n') text.Append("\\n");
                else if (c == '\r') text.Append("\\r");
                else if (c == '\t') text.Append("\\t");
                else text.Append(c);
            }
            text.Append('"');
        }
    }
}

// RealPlayProbe stand-ins: the probe host, the Unity clock it reads and the
    // case phase field the real driver owns.  The PowerShell entry checks by syntax
    // tree that tests/RealPlayProbe.cs really calls the installer from Awake and
    // the receipt writer from Finish, and that tests/RealPlayProjectileCases.cs
    // really declares the case mode and the phase field used here.
public sealed partial class RealPlayProbe
    {
        private string output;
        private string projectileCaseName;
        private int projectileCasePhase;
        internal static readonly List<string> FixtureLog = new List<string>();
        internal static string FixtureAllocation = "true";
        internal static string FixtureCapacity = "64";
        private bool ProjectileCaseMode { get { return !String.IsNullOrEmpty(projectileCaseName); } }
        private string Arg(string name)
        {
            if (name == "-etgm-projectile-allocation") return FixtureAllocation;
            if (name == "-etgm-packet-observation-capacity") return FixtureCapacity;
            return null;
        }
        private void Log(string text) { FixtureLog.Add(text); }
        internal void PacketFixtureConfigure(string outputDirectory, int capacity, bool enabled)
        {
            output = outputDirectory;
            projectileCaseName = enabled ? "packet-observation" : null;
            FixtureCapacity = capacity.ToString(CultureInfo.InvariantCulture);
            FixtureAllocation = enabled ? "true" : "false";
            if (enabled) PrepareProjectilePacketObservation();
        }
        internal void PacketFixtureSetPhase(int phase) { projectileCasePhase = phase; }
        internal int PacketFixturePhase { get { return projectileCasePhase; } }
        internal bool PacketFixtureEnabled { get { return packetObservationEnabled; } }
        internal bool PacketFixtureFailed { get { return packetObservationFailed; } }
        internal string PacketFixtureFailure { get { return packetObservationFailure; } }
        internal int PacketFixtureOuterKept { get { return packetOuterKept; } }
        internal int PacketFixtureReflectionKept { get { return packetReflectionKept; } }
        internal int PacketFixtureDecodeKept { get { return packetDecodeKept; } }
        internal int PacketFixtureOuterDrops { get { return packetOuterDrops; } }
        internal int PacketFixtureDecodeDrops { get { return packetDecodeDrops; } }
        internal int PacketFixtureNonC1 { get { return packetNonC1OuterCalls; } }
        internal int PacketFixtureExceptions { get { return packetObservationExceptions; } }
        internal void PacketFixtureActivate() { packetObservationOwner = this; }
        internal void PacketFixtureInstall(Harmony observation)
        {
            InstallProjectilePacketObservation(observation);
            // g167: the decode-body exception and the re-entrant decode are injected by
            // a second real Harmony prefix on the same real TryRead, from a distinct
            // owner so the observer's own patch wiring stays exactly as the probe
            // installs it.  The prefix runs inside the observed call, after the
            // observer's own prefix has armed.
            EtgMultiplayerPlugin.PacketDecodeStandInPatch(
                new Harmony("com.local.etg.realplay.packet.decodestandin"));
        }
        internal void PacketFixtureWriteReceipt() { WriteProjectilePacketObservation(); }
        internal void PacketFixtureWriteReceipt(string directory)
        {
            string previous = output;
            output = directory;
            try { WriteProjectilePacketObservation(); }
            finally { output = previous; }
        }
        internal void PacketFixtureDisable() { packetObservationEnabled = false; }
        internal void PacketFixtureEnable() { packetObservationEnabled = true; }
        // g167 accessors: the settled capacity, the live decode depth, the decode row
        // list and one decode row's column, so a case can assert the real restore and
        // the real exceptional row instead of trusting a text match.
        internal int PacketFixtureCapacity { get { return packetOuterCapacity; } }
        internal int PacketFixtureRequestedCapacity { get { return packetCapacityRequested; } }
        internal bool PacketFixtureCapacityClamped { get { return packetCapacityArgumentPresent && packetCapacityRequested != packetOuterCapacity; } }
        internal int PacketFixtureDecodeDepth { get { return packetDecodeDepth; } }
        internal static string[] PacketFixtureDecodeColumns { get { return PacketDecodeColumns; } }
        internal static string PacketFixtureCapacityArgumentName { get { return PacketObservationCapacityArgument; } }
        internal static int PacketFixtureDefaultCapacity { get { return PacketObservationDefaultCapacity; } }
        internal static int PacketFixtureMinCapacity { get { return PacketObservationMinCapacity; } }
        internal static int PacketFixtureMaxCapacity { get { return PacketObservationMaxCapacity; } }
        internal int PacketFixtureDecodeRow(int index, int column)
        {
            PacketDecodeSample sample = packetDecodeSamples[index];
            switch (PacketDecodeColumns[column])
            {
                case "success": return sample.success ? 1 : 0;
                case "exception": return sample.exception ? 1 : 0;
                case "nested": return sample.nested ? 1 : 0;
                case "outerC1": return sample.outerC1 ? 1 : 0;
                case "callerPending": return sample.callerPending ? 1 : 0;
                case "depth": return sample.depth;
                case "outerDepth": return sample.outerDepth;
                case "outerId": return sample.outerId;
                case "reflectionId": return sample.reflectionId;
                case "payloadLength": return sample.payloadLength;
                case "kind": return sample.kind;
                case "id": return sample.id;
                case "frame": return sample.frame;
                case "gc0": return sample.gc;
                case "projectileId": return sample.projectileId;
                case "status": return sample.status;
                case "snapshotProjectileId": return sample.snapshotProjectileId;
                case "requestProjectileId": return sample.requestProjectileId;
                default: return -1;
            }
        }
        // The handshake itself reaches the patched transport handler through the
        // fixture's real envelope path, so a case that wants exact counts starts from
        // a cleared probe after the handshake instead of inheriting those rows.
        internal void PacketFixtureReset()
        {
            if (packetOuterSamples != null) packetOuterSamples.Clear();
            if (packetReflectionSamples != null) packetReflectionSamples.Clear();
            if (packetDecodeSamples != null) packetDecodeSamples.Clear();
            packetOuterKept = 0; packetReflectionKept = 0; packetDecodeKept = 0;
            packetOuterDrops = 0; packetReflectionDrops = 0; packetDecodeDrops = 0;
            packetOuterCalls = 0; packetReflectionCalls = 0; packetDecodeCalls = 0;
            packetReenterDrops = 0; packetUnbalanced = 0; packetStackDrops = 0;
            packetNonC1OuterCalls = 0; packetMissingSerial = 0;
            packetOuterDepth = 0; packetReflectionDepth = 0; packetDecodeDepth = 0;
        }
        internal void PacketFixtureRecordFailure(string site, Exception error)
        { RecordPacketObservationFailure(site, error); }
        internal static void FixturePhaseSwitchTo(int phase)
        {
            RealPlayProbe probe = packetObservationOwner;
            if (probe != null) probe.projectileCasePhase = phase;
        }
        internal PacketOuterSample PacketFixtureOuter(int index) { return packetOuterSamples[index]; }
        internal PacketReflectionSample PacketFixtureReflection(int index) { return packetReflectionSamples[index]; }
        internal PacketDecodeSample PacketFixtureDecode(int index) { return packetDecodeSamples[index]; }
}

namespace EtgMultiplayer
{
    // Unity-side plugin state and the physical send boundary are fixtures.  The
    // shape follows tests/ProjectileReflectionTransportTests.cs, whose stand-ins are
    // already verified to compile against these same twelve product files.
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            internal PeerHandle handle;
            internal Guid participantId, incarnationId;
            internal uint originBinding, connectionGeneration;
            internal uint datagramsSentTo;
            internal int assignedSlot, loadedFloor;
            internal float lastRx, lastTxAt;
            internal bool contentVerified, recoveryRequired, transportRecoveryPending;
        }

        private sealed class Readiness
        {
            internal bool ready = true;
            internal bool AllowGameplayRequest() { return ready; }
        }

        private static EtgMultiplayerPlugin Instance;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Readiness recoveryReadiness = new Readiness();
        private bool IsClient, hosting, sessionStarted = true, TransportReady = true;
        private bool gameOverRequested, settlementFinalized, ClientRecoveryBlocked;
        private bool localSessionLeftNatively;
        private bool identityAdmitted = true;
        private int myFloor = 7, hostFloorCounter = 7, mySlot;
        private uint sessionEpoch = 3, localBinding, currentEnvelopeBinding;
        private Guid wireSessionId, participantId, localIncarnation, branch;
        private object projectileReflectionLifetime = new object();
        private PeerHandle manualPeer;
        private Func<byte[], PeerHandle, SendResult> send;
        private ITransport activeTransport;
        private long nativeLeaveSendsBlocked, sendAttempts, sendNotConnected, sendInvalidPackets;
        private long sendErrors, packetsOutDroppedNoTransport, sendUnknownOpcodes, sendBulkPaused;
        private long packetsOut, sendWouldBlock, sendDropped, sendNotAttempted;
        private float lastStateBackpressureAt;
        private static bool CanBorrowEnvelopeInner(byte type) { return false; }
        private byte[] BorrowEnvelopeInnerBuffer(int length) { throw new NotSupportedException(); }
        private int dispatches, invalidPackets;
        private int snapshotApplyAttempts, snapshotsApplied;
        private bool snapshotMetadataReady = true;
        private Action<ProjectileReflectionMessageDelivery, Dictionary<uint, ulong>> snapshotPublisher;
        private sealed class PendingReflectionLeaseQuery { }
        private Func<ProjectileReflectionMessage, bool> leaseLookup;
        private int leaseQueryTicks;
        private void QueueProjectileReflectionLeaseQueries(ReflectionTransportPeer peer, float now)
        { if (IsClient) leaseQueryTicks++; }
        private bool HandleProjectileReflectionLeaseLookup(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (message.Kind != ProjectileReflectionMessageKind.LeaseQuery
                && message.Kind != ProjectileReflectionMessageKind.LeaseReply) return false;
            return leaseLookup != null && leaseLookup(message);
        }
        private void PublishProjectileReflectionSnapshots(ProjectileReflectionMessageDelivery channel,
            Dictionary<uint, ulong> versions)
        { if (snapshotPublisher != null) snapshotPublisher(channel, versions); }
        private void ApplyPendingProjectileReflectionSnapshots(ReflectionTransportPeer peer) { }
        private bool HandleProjectileReflectionSnapshot(ReflectionTransportPeer peer,
            ProjectileReflectionReplicaState snapshot)
        { return ApplyProjectileReflectionSnapshot(snapshot, peer.delivery.Route); }
        private bool ApplyProjectileReflectionSnapshot(ProjectileReflectionReplicaState snapshot,
            ProjectileReflectionDeliveryRoute route)
        {
            Require(IsClient && route.Local.Slot == mySlot
                && route.Local.ConnectionGeneration == localBinding, "Snapshot application lost canonical route.");
            snapshotApplyAttempts++;
            if (!snapshotMetadataReady) return false;
            snapshotsApplied++;
            return true;
        }
        private long worldPacketsDroppedNoSession, envelopeRejects, envelopeSessionRejects, wireSessionRejects;
        private long envelopeFloorRejects, envSrcMismatch, envSrcMismatchChunk, envChunkToDispatch;
        private long envChunkEpochRejectsEver, envBeginEpochRejectsEver, envEndEpochRejectsEver;
        private long envDeathEpochRejectsEver, envRemoveEpochRejectsEver, envSessionGoopOpRejects;
        private long envChunkWireRejectsEver, envBeginWireRejectsEver, envEndWireRejectsEver;
        private long envFloorRejectsChunk, envChunkFloorRejectsEver, envBeginFloorRejectsEver;
        private long envEndFloorRejectsEver, envFloorGoopOpRejects;
        private const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope;
        private const int WorldEnvelopeSize = WireProtocol.EnvelopeSize;
        private const byte MsgEnemyDeath = 0x1A, MsgPlayerViewport = 0x7B;
        private const byte MsgGoopOps = 0x48, MsgGoopBaselineBegin = 0x4D, MsgGoopChunk = 0x4E, MsgGoopBaselineEnd = 0x4F;
        private enum FloorPacketTraceGate { Epoch, Wire, Floor, PoseRoute, Source, Dispatch }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private uint LocalOriginBinding() { return localBinding; }
        private void EnsureWireSession()
        {
            if (wireSessionId == Guid.Empty)
                throw new InvalidOperationException("Wire session creation is outside this fixture.");
        }
        private Guid EnsureLocalIncarnation() { return localIncarnation; }
        private Guid CurrentBranchId() { return branch; }
        private Peer FindPeerBySlot(int slot)
        {
            foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer;
            return null;
        }
        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer identity)
        { return identityAdmitted && slot == 0 && binding == identity.originBinding; }
        private void LogBoth(string message) { }
        private void NotePeerTrace(Peer peer, byte type, byte channel, bool outgoing) { }
        private void ProfileSend(int length) { }

        private class FixtureTransport : ITransport
        {
            private readonly Func<byte[], PeerHandle, SendResult> sender;
            internal FixtureTransport(Func<byte[], PeerHandle, SendResult> sender) { this.sender = sender; }
            public TransportState State { get { return default(TransportState); } }
            public int MaxDatagramBytes { get { return WireProtocol.DatagramBudget; } }
            public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
            {
                Require(policy.Channel == ChannelId.Control && policy.Delivery == DeliveryKind.ReliableNoNagle,
                    "Reflection bypassed its authoritative control delivery policy.");
                Require(offset == 0 && count == buffer.Length, "Unexpected physical buffer range.");
                return sender(buffer, peer);
            }
            public ReceiveResult Receive(out ReceivedPacket packet)
            { packet = default(ReceivedPacket); throw new InvalidOperationException("Physical receive is outside this fixture."); }
            public void Close(PeerHandle peer, DisconnectReason reason) { }
            public void Dispose() { }
        }

        // The real send member only inspects this type for Bulk congestion; reflection is Control.
        private sealed class SteamSocketsTransport : FixtureTransport
        {
            internal SteamSocketsTransport() : base(null) { }
            internal bool IsPeerCongested(PeerHandle peer)
            { throw new InvalidOperationException("SDK congestion is outside this fixture."); }
        }
        private void ProfileInvalidPacket(byte type) { invalidPackets++; }
        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate) { }
        private void ViewportGateRejected(string gate, string detail) { }
        private void ApplyEnvelopedRemotePose(byte[] packet, PeerHandle source, WireEnvelope envelope)
        { throw new InvalidOperationException("Pose dispatch is outside this fixture."); }

        // Parent world dispatchers are not compiled offline; their real call sites in
        // the product are separately checked by syntax tree in the PowerShell entry.
        private void HandleWorldPacket(byte[] packet, PeerHandle source) { DispatchReflection(packet, source); }
        private void HandleClientWorldPacket(byte[] packet, PeerHandle source) { DispatchReflection(packet, source); }
        private void DispatchReflection(byte[] packet, PeerHandle source)
        {
            if (packet[4] != ProjectileReflectionTransportWire.Message)
                throw new InvalidOperationException("Non-reflection dispatch is outside this fixture.");
            dispatches++;
            HandleProjectileReflectionTransport(packet, source);
        }

        private T In<T>(Func<T> action)
        {
            EtgMultiplayerPlugin previous = Instance;
            Instance = this;
            try { return action(); }
            finally { Instance = previous; }
        }
        private void In(Action action) { In(delegate { action(); return true; }); }
        private void Tick(float now) { UnityEngine.Time.unscaledTime = now; In(TickProjectileReflectionTransport); }

        private sealed class Datagram
        {
            internal EtgMultiplayerPlugin sender;
            internal PeerHandle target;
            internal byte[] bytes, inner;
            internal byte kind;
        }

        private sealed class Pair
        {
            internal readonly EtgMultiplayerPlugin H = new EtgMultiplayerPlugin();
            internal readonly EtgMultiplayerPlugin C = new EtgMultiplayerPlugin();
            internal readonly PeerHandle Host = new PeerHandle { id = 1 }, Client = new PeerHandle { id = 2 };
            internal readonly Queue<Datagram> pending = new Queue<Datagram>();
            internal readonly List<Datagram> sent = new List<Datagram>();
            internal Func<Datagram, bool> drop;
            internal Func<Datagram, SendResult> outcome;
            internal Action<Datagram> onSend;

            internal Pair()
            {
                UnityEngine.Time.unscaledTime = 0;
                H.hosting = true; C.IsClient = true; C.mySlot = 1; C.manualPeer = Host;
                H.wireSessionId = C.wireSessionId = Guid.NewGuid();
                H.participantId = Guid.NewGuid(); C.participantId = Guid.NewGuid();
                H.localIncarnation = Guid.NewGuid(); C.localIncarnation = Guid.NewGuid();
                H.branch = Guid.NewGuid(); C.branch = Guid.NewGuid();
                H.localBinding = 11; C.localBinding = 22;
                H.peers[Client] = new Peer { handle = Client, assignedSlot = 1, participantId = C.participantId,
                    incarnationId = Guid.NewGuid(), originBinding = 22, connectionGeneration = 5,
                    contentVerified = true, loadedFloor = 7 };
                C.peers[Host] = new Peer { handle = Host, assignedSlot = 0, participantId = H.participantId,
                    connectionGeneration = 9, loadedFloor = 7 };
                C.remotePlayers[0] = new Peer { handle = Host, assignedSlot = 0, participantId = H.participantId,
                    originBinding = 11, loadedFloor = 7 };
                H.send = delegate(byte[] packet, PeerHandle target) { return Send(H, packet, target); };
                C.send = delegate(byte[] packet, PeerHandle target) { return Send(C, packet, target); };
                H.activeTransport = new FixtureTransport(H.send);
                C.activeTransport = new FixtureTransport(C.send);
            }

            private SendResult Send(EtgMultiplayerPlugin sender, byte[] packet, PeerHandle target)
            {
                WireEnvelope envelope; string error;
                Require(packet != null && packet.Length <= WireProtocol.DatagramBudget
                    && EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error), "Invalid game envelope.");
                envelope = ReadEnvelope(packet);
                Require(envelope.Scope == WireProtocol.ScopeFloor && envelope.Floor == 7, "Reflection lost floor scope.");
                byte[] inner = new byte[envelope.InnerLength];
                Array.Copy(packet, WireProtocol.EnvelopeSize, inner, 0, inner.Length);
                Require(ProjectileReflectionTransportWire.Validate(inner), "Invalid reflection transport frame.");
                Datagram item = new Datagram { sender = sender, target = target, bytes = (byte[])packet.Clone(),
                    inner = inner, kind = inner[6] };
                sent.Add(item);
                if (onSend != null) onSend(item);
                SendResult result = outcome == null ? SendResult.Sent : outcome(item);
                if (result == SendResult.Sent && (drop == null || !drop(item))) pending.Enqueue(item);
                return result;
            }

            internal void Pump()
            {
                int count = 0;
                while (pending.Count > 0)
                {
                    Require(++count < 256, "Unbounded fixture pump.");
                    Datagram item = pending.Dequeue();
                    EtgMultiplayerPlugin receiver = item.sender == H ? C : H;
                    PeerHandle source = item.sender == H ? Host : Client;
                    receiver.In(delegate { receiver.HandleWorldEnvelope(item.bytes, source); });
                }
            }

            // The observed path: the same pending datagrams, but delivered through the
            // instrumented HandlePacket entry so the outer row exists for each one.
            internal int PumpThroughHandlePacket()
            {
                int delivered = 0;
                while (pending.Count > 0)
                {
                    Require(++delivered < 256, "Unbounded observed pump.");
                    Datagram item = pending.Dequeue();
                    EtgMultiplayerPlugin receiver = item.sender == H ? C : H;
                    PeerHandle source = item.sender == H ? Host : Client;
                    receiver.In(delegate { receiver.HandlePacket(item.bytes, source); });
                }
                return delivered;
            }

            internal void Start()
            {
                H.Tick(0); C.Tick(0); Pump();
                Require(H.reflectionTransportPeers.ContainsKey(Client) && C.reflectionTransportPeers.ContainsKey(Host)
                    && H.reflectionTransportPeers[Client].ready && C.reflectionTransportPeers[Host].ready,
                    "Handshake did not complete.");
            }

            internal bool Queue(bool host, ProjectileReflectionMessage message)
            {
                EtgMultiplayerPlugin p = host ? H : C;
                return p.In(delegate { return p.QueueProjectileReflectionMessage(host ? Client : Host, message); });
            }
            internal ReflectionTransportInbound Peek(bool host)
            {
                EtgMultiplayerPlugin p = host ? H : C;
                return p.In(delegate {
                    ReflectionTransportInbound inbound;
                    return p.PeekProjectileReflectionMessage(host ? Client : Host, out inbound) ? inbound : null;
                });
            }
            internal void Receive(EtgMultiplayerPlugin receiver, byte[] inner, uint binding, PeerHandle source)
            {
                byte[] wrapped = EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, 7, 3, H.wireSessionId, binding);
                receiver.In(delegate { receiver.HandleWorldEnvelope(wrapped, source); });
            }
            internal ProjectileReflectionDeliveryRoute Route { get { return H.reflectionTransportPeers[Client].delivery.Route; } }
            internal ProjectileReflectionMessage Message(ProjectileReflectionMessageKind kind, int bytes)
            {
                ProjectileReflectionDeliveryRoute route = Route;
                ProjectileReflectionLease lease = new ProjectileReflectionLease(route.WireSession, route.Branch,
                    route.AuthorityIncarnation, route.Floor, 91, 1);
                if (kind == ProjectileReflectionMessageKind.LeaseQuery)
                    return ProjectileReflectionMessageCodec.CreateLeaseQuery(91, 19);
                if (kind == ProjectileReflectionMessageKind.LeaseReply)
                    return ProjectileReflectionMessageCodec.CreateLeaseReply(
                        ProjectileReflectionMessageCodec.CreateLeaseQuery(91, 19).Lookup,
                        ProjectileReflectionLeaseStatus.Available, lease, route.Local);
                if (kind == ProjectileReflectionMessageKind.Snapshot)
                    return ProjectileReflectionMessageCodec.CreateSnapshot(ProjectileReflectionReplicaState.Create(
                        lease, route.Local, 9, ProjectileReflectionStateCodec.Encode(lease,
                            new ProjectileReflectionObservation { SpriteId = -1, ScaleX = 1, ScaleY = 1, ScaleZ = 1 }, null)));
                byte[] invocation = ProjectileReflectionObservationCodec.EncodeInvocation(lease,
                    new ProjectileReflectionInvocation { NewOwner = new ProjectileReflectionActor(
                        ProjectileReflectionActorKind.Player, 0, route.Remote), MinimumSpeed = 15, Scale = 1, Damage = 1 });
                ProjectileReflectionRequest request = new ProjectileReflectionRequest(lease, route.Remote, 1, 1,
                    ProjectileReflectionObservationCodec.Hash(invocation));
                bool state = kind == ProjectileReflectionMessageKind.Released || kind == ProjectileReflectionMessageKind.Grant;
                bool result = kind == ProjectileReflectionMessageKind.Applied || kind == ProjectileReflectionMessageKind.Result;
                byte[] payload = state || result ? new byte[Math.Max(1, bytes)] : null;
                return ProjectileReflectionMessageCodec.Create(kind, request,
                    kind == ProjectileReflectionMessageKind.Request ? new ProjectileReflectionParticipant() : route.Remote,
                    state ? ProjectileReflectionObservationCodec.Hash(payload) : result ? 37u : 0u,
                    result ? ProjectileReflectionObservationCodec.Hash(payload) : 0u,
                    result ? TxnState.Executed : TxnState.Unknown, invocation, payload);
            }
        }

        private static int checks, failures, uncovered;
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private static void Check(string name, Action action)
        {
            checks++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
        }
        private static void Uncovered(string name, string reason)
        { uncovered++; Console.WriteLine("UNCOVERED " + name + ": " + reason); }
        private static WireEnvelope ReadEnvelope(byte[] bytes)
        {
            WireEnvelope envelope; string error;
            if (!EnvelopeCodec.TryRead(bytes, bytes.Length, out envelope, out error))
                throw new InvalidOperationException("Fixture envelope read failed: " + error);
            return envelope;
        }
    }

    // ------------------------------------------------------------------
    // the observed entry point and the g165 cases
    // ------------------------------------------------------------------
    public partial class EtgMultiplayerPlugin
    {
        // LABELLED STAND-IN for the product's EtgMultiplayerPlugin.HandlePacket.
        // The session-level dispatcher cannot be compiled offline (it owns the
        // whole session state machine), so this reproduces its envelope gate, its
        // inner-type classification and its C1 dispatch step.  What the offline run
        // proves about the observer is the patch mechanics, the struct state machine
        // and the receipt; the real dispatcher's decisions are the product's own and
        // are checked by syntax tree in the PowerShell entry.
        internal static int PacketStandInCalls, PacketStandInGateRejects, PacketStandInNonC1, PacketStandInDispatched;
        internal static bool PacketStandInBypassReflection;
        internal static bool PacketStandInNestedNonC1;
        internal static byte[] PacketStandInNestedPayload;
        internal static int PacketStandInExtraDecodes;
        internal static byte[] PacketStandInExtraPayload;
        internal static int PacketStandInPhaseSwitch = -1;
        internal static bool PacketStandInThrow;
        internal static Exception PacketStandInThrown;
        // g167: a throw raised *inside the real decode body*, not after dispatch.  A
        // second real Harmony patch on ProjectileReflectionMessageCodec.TryRead raises
        // it, so the observer's own prefix has already armed and only its finalizer can
        // settle the depth.  The real codec is reached with the delivery payload
        // (frame.Payload), not with the array a case constructs, so the match is on the
        // real payload's own message-kind byte rather than on case-held object identity.
        internal static bool PacketDecodeStandInActive;
        internal static int PacketDecodeStandInKind = -1;
        internal static Exception PacketDecodeStandInThrown;
        internal static int PacketDecodeStandInCount;
        // g167: a real re-entrant decode.  The marked kind makes the stand-in call the
        // real TryRead once more from inside the observed decode, so the
        // decode-inside-decode nesting is produced by real code instead of asserted.
        internal static int PacketDecodeStandInReentry;
        internal static int PacketDecodeStandInReentryKind = -1;

        // The one real Harmony patch that injects the decode-body exception and the
        // re-entrant decode.  It is installed by the fixture alone and only when a case
        // arms it, so the observer's own patch wiring is never doubled.
        internal static void PacketDecodeStandInPatch(Harmony harmony)
        {
            MethodInfo read = AccessTools.Method(typeof(ProjectileReflectionMessageCodec), "TryRead",
                new Type[] { typeof(byte[]), typeof(ProjectileReflectionMessage).MakeByRefType() });
            harmony.Patch(read, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "PacketDecodeStandInBefore"));
        }

        private static void PacketDecodeStandInBefore(byte[] packet)
        {
            if (!PacketDecodeStandInActive || packet == null || packet.Length < 2) return;
            int kind = packet[1];
            if (PacketDecodeStandInKind >= 0 && kind == PacketDecodeStandInKind)
            {
                PacketDecodeStandInCount++;
                // Disarm before throwing so the re-entrant or repeated decode cannot
                // raise a second, unrelated exception and mask the first one.
                PacketDecodeStandInActive = false;
                throw PacketDecodeStandInThrown;
            }
            if (PacketDecodeStandInReentry > 0 && kind == PacketDecodeStandInReentryKind)
            {
                // Re-enter the real decode from inside the observed decode.  The
                // counter is decremented once per level and the level is reconstructed
                // from the observer's own live depth, so the nesting is produced by the
                // real call chain rather than by a fixed loop that could only ever
                // reach one level.
                PacketDecodeStandInReentry--;
                try
                {
                    ProjectileReflectionMessage nested;
                    ProjectileReflectionMessageCodec.TryRead(packet, out nested);
                }
                finally { PacketDecodeStandInReentry++; }
            }
        }

        private void HandlePacket(byte[] data, PeerHandle from)
        {
            PacketStandInCalls++;
            if (data == null || data.Length < 8 || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic)
            { PacketStandInGateRejects++; return; }
            byte type = data[4];
            if (type == WireProtocol.MsgWorldEnvelope)
            {
                if (!WireProtocol.IsKnownScope(data[WireProtocol.OffsetScope])) { PacketStandInGateRejects++; return; }
                int declared = BitConverter.ToUInt16(data, WireProtocol.OffsetInnerLength);
                if (declared != data.Length - WireProtocol.EnvelopeSize) { PacketStandInGateRejects++; return; }
                type = data[WireProtocol.EnvelopeSize + 4];
            }
            if (PacketStandInPhaseSwitch >= 0)
            {
                // A phase switch inside the observed call: the real case driver does
                // this between waves, and the row must name both real phases.
                RealPlayProbe.FixturePhaseSwitchTo(PacketStandInPhaseSwitch);
                PacketStandInPhaseSwitch = -1;
            }
            if (type != ProjectileReflectionTransportWire.Message)
            {
                PacketStandInNonC1++;
                if (PacketStandInNestedNonC1 && PacketStandInNestedPayload != null)
                {
                    // LABELLED STAND-IN for a nested, non-C1 call that runs a real
                    // decode: this is the bypass shape the observer must isolate, so
                    // it is exercised for real instead of being grepped for.
                    ProjectileReflectionMessage nested;
                    ProjectileReflectionMessageCodec.TryRead(PacketStandInNestedPayload, out nested);
                }
                return;
            }
            if (PacketStandInBypassReflection) return;
            PacketStandInDispatched++;
            if (data[4] == WireProtocol.MsgWorldEnvelope) HandleWorldEnvelope(data, from);
            else HandleProjectileReflectionTransport(data, from);
            if (PacketStandInNestedNonC1 && PacketStandInNestedPayload != null)
            {
                // A nested, non-C1 observed call from inside the C1 call: its own
                // real decode must never join the outer C1 row.
                byte[] nested = new byte[10];
                Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, nested, 0, 4);
                nested[4] = 0x77;
                HandlePacket(nested, from);
            }
            for (int i = 0; i < PacketStandInExtraDecodes; i++)
            {
                ProjectileReflectionMessage extra;
                ProjectileReflectionMessageCodec.TryRead(PacketStandInExtraPayload, out extra);
            }
            if (PacketStandInThrow) throw PacketStandInThrown;
        }

        internal void PacketFixtureSetEnvelopeBinding(uint binding) { currentEnvelopeBinding = binding; }

        private static string scratch;
        private static int caseIndex;

        // One observed probe per case: the patches stay installed, the owner and the
        // bounded buffers are switched, so no case can inherit an earlier case's rows.
        private static RealPlayProbe currentProbe;

        private static RealPlayProbe NewProbe(int capacity)
        {
            RealPlayProbe probe = new RealPlayProbe();
            probe.PacketFixtureConfigure(scratch, capacity, true);
            probe.PacketFixtureActivate();
            UnityEngine.Time.frameCount = 1;
            currentProbe = probe;
            return probe;
        }

        private static Pair Handshaken()
        {
            Pair pair = new Pair();
            pair.Start();
            // The real handshake reaches the patched transport handler through the
            // fixture's envelope path, so the case's own rows start after it.
            if (currentProbe != null) currentProbe.PacketFixtureReset();
            return pair;
        }

        // A real, enveloped C1 delivery datagram built by the product's own wire
        // encoder.  The datagram is delivered from the host to the client, so its
        // route is the host-side route and its wrapper slot is the host's slot: the
        // receiving client requires exactly that direction.
        private static byte[] DeliveryDatagram(Pair pair, ulong sequence, byte[] payload, out byte[] innerPacket)
        {
            uint hash = ProjectileReflectionObservationCodec.Hash(payload);
            byte[] delivery = ProjectileReflectionDeliveryWire.Encode(pair.Route,
                ProjectileReflectionDeliveryWire.Data, sequence, hash, payload);
            Require(delivery != null, "Real delivery encoding failed.");
            innerPacket = ProjectileReflectionTransportWire.WrapDelivery(delivery);
            Require(innerPacket != null, "Real transport wrap failed.");
            byte[] datagram = EnvelopeCodec.Write(innerPacket, WireProtocol.ScopeFloor, 7, 3,
                pair.H.wireSessionId, 11);
            Require(datagram != null, "Real envelope write failed.");
            return datagram;
        }

        // A direct observed delivery has to run with the plugin's own Instance bound
        // to the receiver, exactly as the fixture's pump does: the product's session
        // gates read Instance, and an unbound call would be rejected before the
        // reflection path and would prove nothing about the observer.
        private static void Deliver(EtgMultiplayerPlugin receiver, byte[] datagram, PeerHandle source)
        { receiver.In(delegate { receiver.HandlePacket(datagram, source); }); }

        private static byte[] LeaseReplyPayload(Pair pair)
        {
            ProjectileReflectionMessage reply = pair.Message(ProjectileReflectionMessageKind.LeaseReply, 0);
            Require(reply != null, "Real lease reply construction failed.");
            byte[] payload = ProjectileReflectionMessageCodec.Encode(reply);
            Require(payload != null && payload.Length == ProjectileReflectionMessageCodec.LeaseReplySize,
                "Real lease reply encoding failed.");
            return payload;
        }

        private static void PacketObservationCases()
        {
            // 1. the switch is off: no patch, no row, no output file.
            Check("packet-observation-off-installs-nothing", delegate {
                RealPlayProbe off = new RealPlayProbe();
                off.PacketFixtureConfigure(scratch, 32, false);
                off.PacketFixtureActivate();
                Pair pair = Handshaken();
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, LeaseReplyPayload(pair), out inner);
                Deliver(pair.C, datagram, pair.Host);
                Require(!off.PacketFixtureEnabled, "The observer armed itself while its switch was off.");
                Require(off.PacketFixtureOuterKept == 0 && off.PacketFixtureDecodeKept == 0,
                    "A disabled observer recorded rows.");
                Require(!File.Exists(Path.Combine(scratch, "projectile-packet-observation.json"))
                    && !File.Exists(Path.Combine(scratch, "projectile-packet-outer.tsv")),
                    "A disabled observer created an output file.");
                Harmony observation = new Harmony("com.local.etg.realplay.packet.off");
                MethodInfo handle = AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandlePacket",
                    new Type[] { typeof(byte[]), typeof(PeerHandle) });
                Patches before = Harmony.GetPatchInfo(handle);
                int prefixes = before == null ? 0 : before.Prefixes.Count;
                int finalizers = before == null ? 0 : before.Finalizers.Count;
                off.PacketFixtureConfigure(scratch, 32, false);
                off.PacketFixtureConfigure(scratch, 32, false);
                Require(!off.PacketFixtureEnabled, "The off path enabled the observer.");
                Require(prefixes == (Harmony.GetPatchInfo(handle) == null ? 0 : Harmony.GetPatchInfo(handle).Prefixes.Count)
                    && finalizers == (Harmony.GetPatchInfo(handle) == null ? 0
                        : Harmony.GetPatchInfo(handle).Finalizers.Count),
                    "The off path changed the installed patches.");
            });

            // 2. install for real: the real Harmony library must show our patches.
            RealPlayProbe probe = new RealPlayProbe();
            probe.PacketFixtureConfigure(scratch, 64, true);
            Harmony installed = new Harmony("com.local.etg.realplay.packet");
            probe.PacketFixtureInstall(installed);
            probe.PacketFixtureActivate();
            UnityEngine.Time.frameCount = 1;
            probe.PacketFixtureSetPhase(1);
            Check("packet-observation-real-harmony-wiring", delegate {
                Require(probe.PacketFixtureEnabled, "The observer did not arm with the allocation switch on.");
                MethodInfo handle = AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandlePacket",
                    new Type[] { typeof(byte[]), typeof(PeerHandle) });
                MethodInfo transport = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                    "HandleProjectileReflectionTransport", new Type[] { typeof(byte[]), typeof(PeerHandle) });
                MethodInfo read = AccessTools.Method(typeof(ProjectileReflectionMessageCodec), "TryRead",
                    new Type[] { typeof(byte[]), typeof(ProjectileReflectionMessage).MakeByRefType() });
                Require(transport != null && read != null, "Real observed members were not found.");
                Patches outer = Harmony.GetPatchInfo(handle), reflection = Harmony.GetPatchInfo(transport);
                Patches decode = Harmony.GetPatchInfo(read);
                Require(outer != null && HasOwn(outer.Prefixes, installed.Id) && HasOwn(outer.Finalizers, installed.Id),
                    "HandlePacket has no real prefix/finalizer pair from this owner.");
                Require(reflection != null && HasOwn(reflection.Prefixes, installed.Id)
                    && HasOwn(reflection.Finalizers, installed.Id),
                    "HandleProjectileReflectionTransport has no real prefix/finalizer pair from this owner.");
                Require(decode != null && HasOwn(decode.Prefixes, installed.Id) && HasOwn(decode.Postfixes, installed.Id),
                    "ProjectileReflectionMessageCodec.TryRead has no real prefix/postfix pair from this owner.");
            });

            // 3. non-C1, short and bad-magic datagrams keep the output empty.
            Check("packet-observation-non-c1-and-invalid-zero-output", delegate {
                RealPlayProbe p = NewProbe(64);
                int rows = p.PacketFixtureOuterKept, nonC1 = p.PacketFixtureNonC1;
                byte[] plain = new byte[10];
                Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, plain, 0, 4);
                plain[4] = 0x77;
                Deliver(pair().C, plain, pair().Host);
                byte[] shortDatagram = new byte[6];
                Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, shortDatagram, 0, 4);
                Deliver(pair().C, shortDatagram, pair().Host);
                byte[] badMagic = new byte[16];
                Deliver(pair().C, badMagic, pair().Host);
                Require(p.PacketFixtureOuterKept == rows,
                    "A non-C1 or invalid datagram produced a C1 observation row.");
                Require(p.PacketFixtureNonC1 > nonC1, "The non-C1 call was not seen at all.");
                Require(p.PacketFixtureDecodeKept == 0, "A non-C1 datagram produced a decode row.");
                Require(p.PacketFixtureExceptions == 0, "A non-C1 datagram produced an observer exception.");
            });

            // 4. a legal C1 delivery: raw header, real decode and the exact join.
            Check("packet-observation-legal-c1-delivery-join", delegate {
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                byte[] payload = LeaseReplyPayload(pair);
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, payload, out inner);
                ProjectileReflectionTransportWire.Frame transportFrame;
                Require(ProjectileReflectionTransportWire.TryRead(inner, out transportFrame),
                    "The fixture datagram is not a legal transport frame.");
                ProjectileReflectionDeliveryWire.Frame deliveryFrame;
                Require(ProjectileReflectionDeliveryWire.TryRead(transportFrame.Packet, out deliveryFrame),
                    "The fixture datagram is not a legal delivery frame.");
                Deliver(pair.C, datagram, pair.Host);
                if (p.PacketFixtureDecodeKept == 0)
                {
                    ReflectionTransportPeer diagPeer;
                    bool hasPeer = pair.C.reflectionTransportPeers.TryGetValue(pair.Host, out diagPeer);
                    string detail = "delivery-decode-diagnostic: rejected=" + pair.C.reflectionTransportRejected
                        + " hasPeer=" + hasPeer + " count=" + pair.C.reflectionTransportPeers.Count
                        + " envelopeBinding=" + pair.C.currentEnvelopeBinding
                        + " scopeNull=" + (pair.C.reflectionTransportScope == null)
                        + " hostRouteStream=" + pair.Route.Stream;
                    if (hasPeer)
                    {
                        detail = detail + " ready=" + diagPeer.ready + " slot=" + diagPeer.slot
                            + " identityBinding=" + diagPeer.identityBinding + " binding=" + diagPeer.binding
                            + " deliveryNull=" + (diagPeer.delivery == null)
                            + " sameRoute=" + (diagPeer.delivery != null
                                && diagPeer.delivery.Route.Same(pair.Route.Reverse()));
                    }
                    Require(false, detail);
                }
                Require(p.PacketFixtureOuterKept == 1 && p.PacketFixtureReflectionKept == 1
                    && p.PacketFixtureDecodeKept == 1, "The legal delivery did not produce one row per kind; outer="
                    + p.PacketFixtureOuterKept + " reflection=" + p.PacketFixtureReflectionKept
                    + " decode=" + p.PacketFixtureDecodeKept + " dispatched=" + PacketStandInDispatched);
                RealPlayProbe.PacketOuterSample outer = p.PacketFixtureOuter(0);
                // The fixture reads the same datagram back with the product's own gate
                // and requires the observer's row to agree field by field.
                WireEnvelope fixtureEnvelope; string fixtureError;
                Require(EnvelopeCodec.TryRead(datagram, datagram.Length, out fixtureEnvelope, out fixtureError),
                    "The fixture could not read back its own datagram: " + fixtureError);
                Require(outer.envelope && outer.scope == fixtureEnvelope.Scope
                    && outer.floor == fixtureEnvelope.Floor
                    && outer.sessionEpoch == fixtureEnvelope.SessionEpoch
                    && outer.originBinding == fixtureEnvelope.OriginBindingId
                    && outer.inner == datagram[fixtureEnvelope.InnerOffset + 4],
                    "The observer's envelope read disagrees with the product's own gate; envelope=" + outer.envelope
                    + " scope=" + outer.scope + " floor=" + outer.floor + " inner=" + outer.inner
                    + " outer=" + outer.outer + " length=" + outer.length);
                Require(outer.outer == WireProtocol.MsgWorldEnvelope
                    && outer.inner == ProjectileReflectionTransportWire.Message,
                    "The envelope or the inner C1 type was misread.");
                Require(outer.scope == WireProtocol.ScopeFloor && outer.floor == 7,
                    "The envelope scope or floor was misread.");
                Require(outer.c1KindKnown && outer.c1Kind == 4 && outer.c1DeliveryKind == 1
                    && outer.c1ShapeValid, "The raw C1 delivery header was not read as a valid shape; kind="
                    + outer.c1Kind + " delivery=" + outer.c1DeliveryKind + " slot=" + outer.c1Slot
                    + " length=" + outer.length + " hash=" + outer.c1Hash + " sequence=" + outer.c1Sequence
                    + " payload=" + outer.c1PayloadLength + " envelope=" + outer.envelope);
                Require(outer.c1Slot == transportFrame.Slot && outer.c1Sequence == deliveryFrame.Sequence
                    && outer.c1Hash == deliveryFrame.Hash
                    && outer.c1PayloadLength == deliveryFrame.Payload.Length,
                    "The raw header offsets do not match the product's own wire layout.");
                // The authority's own slot 0 is legal on this path and must be read as
                // a valid shape, not mistaken for an unreadable or truncated header.
                Require(pair.Route.Local.Slot == 0 && outer.c1Slot == 0 && outer.c1ShapeValid,
                    "A host-slot-0 C1 delivery was not accepted as a valid shape (slot="
                    + outer.c1Slot + " routeSlot=" + pair.Route.Local.Slot + ").");
                Require(outer.length == datagram.Length, "The observed datagram length is wrong.");
                Require(outer.ms > 0 && outer.endTick >= outer.startTick,
                    "The outer interval has no real clock span.");
                Require(outer.exception == false, "A legal delivery was recorded as thrown.");
                Require(outer.reflectionObserved == 1 && outer.decodeAttempts == 1 && outer.decodeSuccesses == 1,
                    "The join counters on the C1 row are wrong.");
                RealPlayProbe.PacketReflectionSample reflection = p.PacketFixtureReflection(0);
                Require(reflection.parentId == outer.id && reflection.parentDepth == 1,
                    "The reflection interval is not linked to its exact parent packet serial.");
                Require(reflection.c1Kind == 4 && reflection.c1DeliveryKind == 1 && reflection.routeValid
                    && reflection.sequence == deliveryFrame.Sequence && reflection.hash == deliveryFrame.Hash,
                    "The reflection interval's own C1 header is wrong; kind=" + reflection.c1Kind
                    + " delivery=" + reflection.c1DeliveryKind + " routeValid=" + reflection.routeValid
                    + " sequence=" + reflection.sequence + " expected=" + deliveryFrame.Sequence
                    + " hash=" + reflection.hash + " expected=" + deliveryFrame.Hash
                    + " length=" + reflection.length + " parentId=" + reflection.parentId);
                Require(reflection.ms > 0 && reflection.exception == false,
                    "The reflection interval has no real clock span.");
                RealPlayProbe.PacketDecodeSample decode = p.PacketFixtureDecode(0);
                Require(decode.success && decode.kind == (int)ProjectileReflectionMessageKind.LeaseReply
                    && decode.payloadLength == ProjectileReflectionMessageCodec.LeaseReplySize,
                    "The real decode's return value was not recorded.");
                Require(decode.projectileId == 91 && decode.lookupNonce == 19
                    && decode.status == (int)ProjectileReflectionLeaseStatus.Available,
                    "The real decoded lookup scalars were not recorded.");
                Require(decode.outerC1 && decode.outerId == outer.id && decode.reflectionId == reflection.id
                    && decode.outerDepth == 1 && !decode.nested && decode.callerPending,
                    "The decode row is not attributed to the exact C1 parent and reflection interval; outerC1="
                    + decode.outerC1 + " outerId=" + decode.outerId + " outer=" + outer.id
                    + " reflectionId=" + decode.reflectionId + " reflection=" + reflection.id
                    + " outerDepth=" + decode.outerDepth);
                Require(p.PacketFixtureOuterKept == 1, "The legal delivery produced more than one C1 row.");
            });

            // 5. the real handshake kinds and the real ACK.
            Check("packet-observation-handshake-and-ack", delegate {
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                int hello = -1, offer = -1, accept = -1;
                for (int i = 0; i < pair.sent.Count; i++)
                {
                    if (pair.sent[i].kind == 1 && hello < 0) hello = i;
                    if (pair.sent[i].kind == 2 && offer < 0) offer = i;
                    if (pair.sent[i].kind == 3 && accept < 0) accept = i;
                }
                Require(hello >= 0 && offer >= 0 && accept >= 0, "The real handshake did not send all three kinds.");
                Deliver(pair.H, pair.sent[hello].bytes, pair.Client);
                Deliver(pair.C, pair.sent[offer].bytes, pair.Host);
                Deliver(pair.H, pair.sent[accept].bytes, pair.Client);
                Require(p.PacketFixtureOuterKept == 3, "The three handshake datagrams did not produce three rows.");
                int[] kinds = new int[] { 1, 2, 3 };
                for (int i = 0; i < 3; i++)
                {
                    RealPlayProbe.PacketOuterSample row = p.PacketFixtureOuter(i);
                    Require(row.c1KindKnown && row.c1Kind == kinds[i] && row.c1ShapeValid,
                        "A real handshake kind was not read as its own raw kind; row=" + i
                        + " expected=" + kinds[i] + " known=" + row.c1KindKnown + " kind=" + row.c1Kind
                        + " shape=" + row.c1ShapeValid + " envelope=" + row.envelope
                        + " length=" + row.length + " slot=" + row.c1Slot);
                    Require(row.reflectionObserved == 1 && row.decodeAttempts == 0
                        && row.decodeSuccesses == 0, "A handshake packet claimed a decode.");
                }
                Require(p.PacketFixtureDecodeKept == 0, "A handshake packet produced a decode row.");
                byte[] payload = LeaseReplyPayload(pair);
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, payload, out inner);
                // Replaying the handshake makes the real product re-send its answers,
                // so those are drained unobserved before the ACK is observed.
                pair.Pump();
                Deliver(pair.C, datagram, pair.Host);
                Pair ackPair = pair;
                int beforeAck = p.PacketFixtureOuterKept;
                int delivered = ackPair.PumpThroughHandlePacket();
                Require(delivered == 1, "The real ACK was not the only datagram produced by the receive path; delivered="
                    + delivered);
                RealPlayProbe.PacketOuterSample ack = p.PacketFixtureOuter(p.PacketFixtureOuterKept - 1);
                Require(ack.c1Kind == 4 && ack.c1DeliveryKind == 2 && ack.c1PayloadLength == 0
                    && ack.c1ShapeValid && ack.decodeAttempts == 0,
                    "The ACK row is not an ACK with no payload decode; index=" + beforeAck
                    + " kept=" + p.PacketFixtureOuterKept + " delivered=" + delivered
                    + " kind=" + ack.c1Kind + " delivery=" + ack.c1DeliveryKind
                    + " payload=" + ack.c1PayloadLength + " shape=" + ack.c1ShapeValid
                    + " attempts=" + ack.decodeAttempts + " length=" + ack.length
                    + " inner=" + ack.inner);
            });

            // 6. same-length datagrams with an illegal C1 body, and a failed decode.
            Check("packet-observation-same-length-invalid", delegate {
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                byte[] payload = LeaseReplyPayload(pair);
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, payload, out inner);
                byte[] illegalKind = (byte[])datagram.Clone();
                illegalKind[WireProtocol.EnvelopeSize + 8 + 3] = 9;
                Require(illegalKind.Length == datagram.Length, "The negative control changed the datagram length.");
                Deliver(pair.C, illegalKind, pair.Host);
                RealPlayProbe.PacketOuterSample row = p.PacketFixtureOuter(0);
                Require(row.c1Kind == 4 && row.c1DeliveryKind == 9 && !row.c1ShapeValid,
                    "An illegal same-length delivery kind was reported as valid; kind=" + row.c1Kind
                    + " delivery=" + row.c1DeliveryKind + " shape=" + row.c1ShapeValid
                    + " slot=" + row.c1Slot + " length=" + row.length);
                Require(row.reflectionObserved == 1 && row.decodeAttempts == 0,
                    "An illegal delivery kind claimed a decode.");
                byte[] invalidPayload = (byte[])payload.Clone();
                invalidPayload[1] = 255;
                byte[] invalidInner;
                byte[] invalidDatagram = DeliveryDatagram(pair, 2, invalidPayload, out invalidInner);
                Require(invalidDatagram.Length == datagram.Length,
                    "The invalid-message control changed the datagram length.");
                Require(ProjectileReflectionTransportWire.Validate(invalidInner),
                    "The invalid-message control left the transport shape invalid; it must exercise the codec.");
                Deliver(pair.C, invalidDatagram, pair.Host);
                Require(p.PacketFixtureOuterKept == 2 && p.PacketFixtureDecodeKept >= 1,
                    "The invalid-message control did not reach the real codec.");
                RealPlayProbe.PacketOuterSample second = p.PacketFixtureOuter(1);
                Require(second.c1ShapeValid && second.reflectionObserved == 1 && second.decodeAttempts == 1
                    && second.decodeSuccesses == 0, "A failed real decode was counted as a success.");
                RealPlayProbe.PacketDecodeSample failed = p.PacketFixtureDecode(p.PacketFixtureDecodeKept - 1);
                Require(!failed.success && failed.kind == -1 && failed.payloadLength == payload.Length,
                    "The failed decode row has no real return value.");
                Require(!failed.exception, "A product decode failure was recorded as an observer exception.");
            });

            // 7. short, truncated and unreadable headers: unreadable, never an invented zero.
            Check("packet-observation-short-and-truncated", delegate {
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                byte[] payload = LeaseReplyPayload(pair);
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, payload, out inner);
                byte[] truncated = new byte[WireProtocol.EnvelopeSize + 8 + 92];
                Array.Copy(datagram, 0, truncated, 0, truncated.Length);
                Array.Copy(BitConverter.GetBytes((ushort)(truncated.Length - WireProtocol.EnvelopeSize)),
                    0, truncated, WireProtocol.OffsetInnerLength, 2);
                Deliver(pair.C, truncated, pair.Host);
                RealPlayProbe.PacketOuterSample row = p.PacketFixtureOuter(0);
                Require(row.inner == ProjectileReflectionTransportWire.Message && row.c1Kind == 4,
                    "The truncated delivery header lost its raw kind; inner=" + row.inner + " kind=" + row.c1Kind
                    + " known=" + row.c1KindKnown + " envelope=" + row.envelope + " length=" + row.length
                    + " shape=" + row.c1ShapeValid);
                Require(!row.c1ShapeValid && row.c1SequenceUnreadable && row.c1PayloadUnreadable,
                    "A truncated delivery header was reported as a readable shape.");
                Require(row.decodeAttempts == 0, "A truncated delivery header claimed a decode.");
                byte[] badLength = (byte[])datagram.Clone();
                Array.Copy(BitConverter.GetBytes((ushort)(inner.Length + 1)), 0, badLength,
                    WireProtocol.OffsetInnerLength, 2);
                Deliver(pair.C, badLength, pair.Host);
                RealPlayProbe.PacketOuterSample second = p.PacketFixtureOuter(1);
                Require(!second.envelope && !second.c1KindKnown && !second.c1ShapeValid,
                    "A datagram the envelope gate rejected was reported as a read C1 header.");
                Require(second.decodeAttempts == 0 && second.reflectionObserved == 0,
                    "A rejected envelope reached the reflection handler.");
            });

            // 8. a C1 body that never enters the reflection handler is not-observed.
            Check("packet-observation-bypass-is-not-a-zero-measurement", delegate {
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, LeaseReplyPayload(pair), out inner);
                PacketStandInBypassReflection = true;
                Deliver(pair.C, datagram, pair.Host);
                PacketStandInBypassReflection = false;
                RealPlayProbe.PacketOuterSample row = p.PacketFixtureOuter(0);
                Require(row.c1ShapeValid && row.c1Kind == 4, "The bypass control lost its own raw header.");
                Require(row.reflectionObserved == 0 && row.reflectionId == 0 && row.decodeAttempts == 0,
                    "A C1 body that never entered the handler was reported as observed.");
                Require(p.PacketFixtureReflectionKept == 0, "The bypass control produced a reflection row.");
                Require(p.PacketFixtureDecodeKept == 0, "The bypass control produced a decode row.");
            });

            // 9. a nested non-C1 call with a real decode must not join the outer C1 row.
            Check("packet-observation-nested-non-c1-isolation", delegate {
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                byte[] payload = LeaseReplyPayload(pair);
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, payload, out inner);
                byte[] nested = new byte[10];
                Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, nested, 0, 4);
                nested[4] = 0x77;
                PacketStandInNestedNonC1 = true;
                PacketStandInNestedPayload = payload;
                Deliver(pair.C, datagram, pair.Host);
                PacketStandInNestedNonC1 = false;
                PacketStandInNestedPayload = null;
                int c1Rows = p.PacketFixtureOuterKept;
                Require(c1Rows == 1, "The nested control changed the number of C1 rows.");
                Require(p.PacketFixtureDecodeKept == 2, "The nested non-C1 decode did not run for real.");
                RealPlayProbe.PacketDecodeSample outerDecode = p.PacketFixtureDecode(0);
                RealPlayProbe.PacketDecodeSample nestedDecode = p.PacketFixtureDecode(1);
                Require(!nestedDecode.outerC1 && nestedDecode.outerId == 0 && !nestedDecode.nested
                    && nestedDecode.outerDepth == 2 && outerDecode.outerDepth == 1,
                    "The nested non-C1 decode was attached to a C1 parent; outerC1=" + nestedDecode.outerC1
                    + " outerId=" + nestedDecode.outerId + " outerDepth=" + nestedDecode.outerDepth
                    + " parentDepth=" + outerDecode.outerDepth);
                Require(outerDecode.outerC1 && outerDecode.outerId == p.PacketFixtureOuter(0).id,
                    "The C1 decode lost its own parent link.");
                Require(p.PacketFixtureOuter(0).decodeAttempts == 1
                    && p.PacketFixtureOuter(0).decodeSuccesses == 1,
                    "A nested non-C1 decode was counted on the outer C1 row.");
            });

            // 10. several real decodes inside one packet stay on that packet's row.
            Check("packet-observation-multiple-decodes-one-packet", delegate {
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, LeaseReplyPayload(pair), out inner);
                ProjectileReflectionMessage query = pair.Message(ProjectileReflectionMessageKind.LeaseQuery, 0);
                PacketStandInExtraPayload = ProjectileReflectionMessageCodec.Encode(query);
                PacketStandInExtraDecodes = 2;
                Deliver(pair.C, datagram, pair.Host);
                PacketStandInExtraDecodes = 0;
                PacketStandInExtraPayload = null;
                RealPlayProbe.PacketOuterSample row = p.PacketFixtureOuter(0);
                Require(row.decodeAttempts == 3 && row.decodeSuccesses == 3,
                    "Three real decodes in one packet were not counted on that packet.");
                Require(p.PacketFixtureDecodeKept == 3, "Three real decodes did not produce three rows.");
                for (int i = 0; i < 3; i++)
                    Require(p.PacketFixtureDecode(i).outerC1
                        && p.PacketFixtureDecode(i).outerId == row.id,
                        "A decode inside the packet was attributed elsewhere.");
            });

            // 11. a phase switch inside the observed call names both real phases.
            Check("packet-observation-phase-change", delegate {
                RealPlayProbe p = NewProbe(64);
                p.PacketFixtureSetPhase(1);
                Pair pair = Handshaken();
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, LeaseReplyPayload(pair), out inner);
                PacketStandInPhaseSwitch = 2;
                Deliver(pair.C, datagram, pair.Host);
                RealPlayProbe.PacketOuterSample row = p.PacketFixtureOuter(0);
                Require(row.phase == 1 && row.endPhase == 2,
                    "A phase switch inside the call was not named by both real phases.");
                p.PacketFixtureSetPhase(1);
            });

            // 12. an exception thrown by the observed body propagates unchanged.
            Check("packet-observation-exception-propagates-and-settles", delegate {
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, LeaseReplyPayload(pair), out inner);
                InvalidOperationException thrown = new InvalidOperationException("fixture product failure");
                PacketStandInThrown = thrown;
                PacketStandInThrow = true;
                Exception caught = null;
                try { Deliver(pair.C, datagram, pair.Host); }
                catch (Exception error) { caught = error; }
                PacketStandInThrow = false;
                Require(object.ReferenceEquals(caught, thrown),
                    "The observer did not let the product exception propagate unchanged.");
                RealPlayProbe.PacketOuterSample row = p.PacketFixtureOuter(0);
                Require(row.exception && row.ms > 0 && row.reflectionObserved == 1
                    && row.decodeAttempts == 1 && row.decodeSuccesses == 1,
                    "The throwing call was not settled with its real work and its exception.");
                Require(p.PacketFixtureReflectionKept == 1 && p.PacketFixtureDecodeKept == 1,
                    "The throwing call lost its reflection or decode record.");
                Require(p.PacketFixtureExceptions == 0 && !p.PacketFixtureFailed,
                    "An exception that belongs to the product was recorded as an observer failure.");
                byte[] secondInner;
                byte[] second = DeliveryDatagram(pair, 2, LeaseReplyPayload(pair), out secondInner);
                Deliver(pair.C, second, pair.Host);
                RealPlayProbe.PacketOuterSample next = p.PacketFixtureOuter(1);
                Require(!next.exception && next.depth == 1 && next.decodeAttempts == 1,
                    "The call after the exception inherited state from the failed one.");
            });

            // 13. bounded capacity: overflow is a recorded drop, never a silent loss.
            Check("packet-observation-capacity-and-drops", delegate {
                RealPlayProbe p = NewProbe(16);
                Pair pair = Handshaken();
                byte[] payload = LeaseReplyPayload(pair);
                PacketStandInBypassReflection = true;
                for (int i = 1; i <= 20; i++)
                {
                    byte[] inner;
                    byte[] datagram = DeliveryDatagram(pair, (ulong)i, payload, out inner);
                    Deliver(pair.C, datagram, pair.Host);
                }
                PacketStandInBypassReflection = false;
                Require(p.PacketFixtureOuterKept == 16 && p.PacketFixtureOuterDrops == 4,
                    "The bounded outer buffer did not record its exact overflow.");
                Require(p.PacketFixtureReflectionKept == 0, "A bypassed datagram produced a reflection row.");
                RealPlayProbe q = NewProbe(16);
                Pair second = Handshaken();
                byte[] secondInner;
                byte[] single = DeliveryDatagram(second, 1, LeaseReplyPayload(second), out secondInner);
                ProjectileReflectionMessage query = second.Message(ProjectileReflectionMessageKind.LeaseQuery, 0);
                PacketStandInExtraPayload = ProjectileReflectionMessageCodec.Encode(query);
                PacketStandInExtraDecodes = 20;
                Deliver(second.C, single, second.Host);
                PacketStandInExtraDecodes = 0;
                PacketStandInExtraPayload = null;
                Require(q.PacketFixtureOuter(0).decodeAttempts == 21,
                    "The decode attempts were not counted independently of the buffer.");
                Require(q.PacketFixtureDecodeKept == 16 && q.PacketFixtureDecodeDrops == 5,
                    "The bounded decode buffer did not record its exact overflow; kept="
                    + q.PacketFixtureDecodeKept + " drops=" + q.PacketFixtureDecodeDrops);
            });

            // 14. the observed path adds no allocation, no clone and no heap sample.
            Check("packet-observation-no-allocation-no-clone", delegate {
                AppDomain.MonitoringIsEnabled = true;
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                byte[] payload = LeaseReplyPayload(pair);
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, payload, out inner);
                byte[] secondInner;
                byte[] second = DeliveryDatagram(pair, 2, payload, out secondInner);
                PacketStandInBypassReflection = true;
                for (int i = 0; i < 20; i++) Deliver(pair.C, datagram, pair.Host);
                long armed = Measure(pair, datagram, 400);
                p.PacketFixtureDisable();
                long disarmed = Measure(pair, datagram, 400);
                p.PacketFixtureEnable();
                PacketStandInBypassReflection = false;
                Require(armed == 0, "The armed observer allocated " + armed + " bytes on a bypassed call.");
                Require(armed == disarmed, "The observer added allocation to the observed path.");
                long armedDecode = Measure(pair, second, 200);
                p.PacketFixtureDisable();
                long disarmedDecode = Measure(pair, second, 200);
                p.PacketFixtureEnable();
                Require(armedDecode == disarmedDecode,
                    "The observer added allocation around the real decode path.");
                Require(armedDecode > 0, "The real decode control did not allocate at all; it is not measuring.");
                Require(p.PacketFixtureOuterKept > 0, "The allocation control recorded no rows while armed.");
            });

            // 15. the receipt: the real columns, values and boundary fields.
            Check("packet-observation-receipt-columns-and-values", delegate {
                string directory = Path.Combine(scratch, "receipt");
                Directory.CreateDirectory(directory);
                RealPlayProbe p = new RealPlayProbe();
                p.PacketFixtureConfigure(directory, 8, true);
                p.PacketFixtureActivate();
                p.PacketFixtureSetPhase(2);
                currentProbe = p;
                Pair pair = Handshaken();
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, LeaseReplyPayload(pair), out inner);
                Deliver(pair.C, datagram, pair.Host);
                p.PacketFixtureWriteReceipt();
                string[] names = new string[] { "projectile-packet-outer.tsv",
                    "projectile-packet-reflection.tsv", "projectile-packet-decode.tsv",
                    "projectile-packet-observation.json" };
                foreach (string name in names)
                    Require(File.Exists(Path.Combine(directory, name)), "Missing receipt file: " + name);
                Require(Directory.GetFiles(directory).Length == names.Length,
                    "The receipt wrote an unexpected number of files.");
                string[] outerLines = File.ReadAllLines(Path.Combine(directory, names[0]));
                Require(outerLines.Length == 2, "The outer receipt did not publish exactly one row.");
                int outerColumns = outerLines[0].Split('\t').Length;
                Require(outerColumns == outerLines[1].Split('\t').Length,
                    "The outer receipt row does not match its own header width.");
                Require(outerLines[0].Split('\t')[8] == "ms" && outerLines[0].Split('\t')[29] == "reflectionObserved",
                    "The outer receipt columns changed their meaning or order.");
                string[] reflectionLines = File.ReadAllLines(Path.Combine(directory, names[1]));
                string[] decodeLines = File.ReadAllLines(Path.Combine(directory, names[2]));
                Require(reflectionLines[0].Split('\t').Length == reflectionLines[1].Split('\t').Length,
                    "The reflection receipt row does not match its header width.");
                Require(decodeLines[0].Split('\t').Length == decodeLines[1].Split('\t').Length,
                    "The decode receipt row does not match its header width.");
                string json = File.ReadAllText(Path.Combine(directory, names[3]));
                foreach (string token in new string[] { "\"clockFrequency\"", "\"outerCapacity\"",
                    "\"decodeCapacity\"", "\"outerDrops\"", "\"decodeDrops\"", "\"observationFailed\"",
                    "\"observationExceptions\"", "\"boundaries\"", "\"rowFiles\"",
                    "\"capacityRequested\"", "\"capacityClamped\"", "\"capacityDefault\"",
                    "\"capacityMin\"", "\"capacityMax\"", "\"stackDrops\"", "\"reflectionDrops\"" })
                    Require(json.Contains(token), "The receipt JSON is missing " + token + ".");
                Require(json.Contains("\"observationFailed\": false"),
                    "A healthy receipt reported an observer failure.");
                // The fixed g166 interface must be readable straight off the receipt.
                Require(json.Contains("\"capacityDefault\": 8192")
                    && json.Contains("\"capacityMin\": 16") && json.Contains("\"capacityMax\": 65536"),
                    "The receipt did not publish the fixed capacity band.");
            });

            // 16. an observer failure is recorded and can never read as a silent pass.
            Check("packet-observation-failure-is-recorded", delegate {
                RealPlayProbe p = NewProbe(8);
                p.PacketFixtureRecordFailure("fixture-injected", new InvalidOperationException("fixture observer failure"));
                Require(p.PacketFixtureFailed && p.PacketFixtureExceptions == 1
                    && p.PacketFixtureFailure != null && p.PacketFixtureFailure.Contains("fixture-injected"),
                    "An observer failure was not recorded with its site.");
                string directory = Path.Combine(scratch, "receipt-failure");
                Directory.CreateDirectory(directory);
                p.PacketFixtureWriteReceipt(directory);
                string json = File.ReadAllText(Path.Combine(directory, "projectile-packet-observation.json"));
                Require(json.Contains("\"observationFailed\": true")
                    && json.Contains("fixture observer failure"),
                    "The receipt did not publish the observer failure.");
            });

            // 17. a decode-body exception settles the depth through the finalizer.
            //     The throw comes from a real Harmony prefix on the real TryRead, so the
            //     observer's own prefix is already armed and its postfix never runs: only
            //     its finalizer can restore packetDecodeDepth.  A post-dispatch throw
            //     (case 12) does not cover this gap.
            Check("packet-observation-decode-body-exception-settles", delegate {
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                byte[] payload = LeaseReplyPayload(pair);
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, payload, out inner);
                byte[] secondInner;
                byte[] second = DeliveryDatagram(pair, 2, payload, out secondInner);
                // Arm the real decode stand-in on the LeaseReply kind, after the
                // handshake, so the handshake's own decodes are never intercepted.
                // The reply kind is distinct from the query kind, so the second
                // datagram below decodes normally.
                InvalidOperationException thrown = new InvalidOperationException("fixture decode-body failure");
                EtgMultiplayerPlugin.PacketDecodeStandInThrown = thrown;
                EtgMultiplayerPlugin.PacketDecodeStandInKind =
                    (int)ProjectileReflectionMessageKind.LeaseReply;
                EtgMultiplayerPlugin.PacketDecodeStandInCount = 0;
                EtgMultiplayerPlugin.PacketDecodeStandInActive = true;
                Exception caught = null;
                try { Deliver(pair.C, datagram, pair.Host); }
                catch (Exception error) { caught = error; }
                EtgMultiplayerPlugin.PacketDecodeStandInActive = false;
                EtgMultiplayerPlugin.PacketDecodeStandInKind = -1;
                Require(object.ReferenceEquals(caught, thrown),
                    "The decode-body exception did not propagate as the same instance.");
                Require(EtgMultiplayerPlugin.PacketDecodeStandInCount >= 1, "The real decode stand-in never ran; the case proves nothing.");
                RealPlayProbe.PacketOuterSample row = p.PacketFixtureOuter(0);
                Require(row.exception && row.decodeAttempts == 1,
                    "The throwing decode was not settled on its outer row (attempts=" + row.decodeAttempts + ").");
                // The finalizer publishes exactly one exceptional decode row, and the
                // postfix must not have published a second one for the same call.
                Require(p.PacketFixtureDecodeKept == 1,
                    "The decode-body exception produced " + p.PacketFixtureDecodeKept + " decode rows, expected 1.");
                string[] decodeColumns = RealPlayProbe.PacketFixtureDecodeColumns;
                Require(decodeColumns != null, "The decode column list was not published.");
                int exceptionColumn = Array.IndexOf(decodeColumns, "exception");
                Require(p.PacketFixtureDecodeRow(0, exceptionColumn) == 1,
                    "The exceptional decode row did not carry exception=1.");
                // The depth must be back to zero after the throw: the next call runs at
                // depth 1 with one decode, not at an inherited depth with two.
                Require(p.PacketFixtureDecodeDepth == 0,
                    "The decode depth was not restored after the exception (depth=" + p.PacketFixtureDecodeDepth + ").");
                Deliver(pair.C, second, pair.Host);
                RealPlayProbe.PacketOuterSample next = p.PacketFixtureOuter(1);
                RealPlayProbe.PacketDecodeSample nextDecode = p.PacketFixtureDecode(1);
                Require(!next.exception && next.depth == 1 && next.decodeAttempts == 1,
                    "The call after the decode exception inherited its counters.");
                Require(nextDecode.depth == 0 && !nextDecode.nested,
                    "The call after the decode exception started at a polluted nesting depth.");
            });

            // 18. a real decode inside a decode: the inner call keeps its own record and
            //     never joins the outer C1 row's success count twice.
            Check("packet-observation-decode-inside-decode", delegate {
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                byte[] payload = LeaseReplyPayload(pair);
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, payload, out inner);
                EtgMultiplayerPlugin.PacketDecodeStandInReentryKind =
                    (int)ProjectileReflectionMessageKind.LeaseReply;
                EtgMultiplayerPlugin.PacketDecodeStandInReentry = 2;
                EtgMultiplayerPlugin.PacketDecodeStandInActive = true;
                Deliver(pair.C, datagram, pair.Host);
                EtgMultiplayerPlugin.PacketDecodeStandInActive = false;
                EtgMultiplayerPlugin.PacketDecodeStandInReentry = 0;
                EtgMultiplayerPlugin.PacketDecodeStandInReentryKind = -1;
                // One real outer decode plus two real re-entrant decodes, all inside the
                // one C1 call, all published at their own real nesting depth.  Rows are
                // published by whichever decode settles first, so the inner calls come
                // before the outer one; the depths are asserted by set, not by position.
                Require(p.PacketFixtureDecodeKept == 3,
                    "The nested decode produced " + p.PacketFixtureDecodeKept + " rows, expected 3.");
                bool sawZero = false, sawOne = false, sawTwo = false;
                for (int i = 0; i < p.PacketFixtureDecodeKept; i++)
                {
                    RealPlayProbe.PacketDecodeSample row = p.PacketFixtureDecode(i);
                    Require(row.nested == (row.depth > 0),
                        "A decode row's nested flag disagrees with its own depth (row " + i + ").");
                    Require(row.outerC1 && row.outerId != 0,
                        "A nested decode lost the one C1 call it really ran inside (row " + i + ").");
                    if (row.depth == 0) sawZero = true;
                    else if (row.depth == 1) sawOne = true;
                    else if (row.depth == 2) sawTwo = true;
                }
                Require(sawZero && sawOne && sawTwo,
                    "The three real decode depths were not all observed (0=" + sawZero
                    + " 1=" + sawOne + " 2=" + sawTwo + ").");
                // The outer C1 row counts all three attempts but the successes belong to
                // the call that really returned them.
                Require(p.PacketFixtureOuter(0).decodeAttempts == 3,
                    "The nested decodes were not counted on the one C1 call that ran them.");
                Require(p.PacketFixtureDecodeDepth == 0,
                    "The nested decode left the depth raised (" + p.PacketFixtureDecodeDepth + ").");
            });

            // 19. a decode reached from a nested non-C1 call is not attributed to the
            //     older C1 parent, and does not raise the C1's own counts.
            Check("packet-observation-nested-decode-not-attributed-to-c1", delegate {
                RealPlayProbe p = NewProbe(64);
                Pair pair = Handshaken();
                byte[] payload = LeaseReplyPayload(pair);
                byte[] inner;
                byte[] datagram = DeliveryDatagram(pair, 1, payload, out inner);
                // A real nested non-C1 observed call runs a real decode inside the C1
                // dispatch; that decode must land on no C1 row.
                PacketStandInNestedNonC1 = true;
                PacketStandInNestedPayload = ProjectileReflectionMessageCodec.Encode(
                    pair.Message(ProjectileReflectionMessageKind.LeaseQuery, 0));
                Deliver(pair.C, datagram, pair.Host);
                PacketStandInNestedNonC1 = false;
                PacketStandInNestedPayload = null;
                RealPlayProbe.PacketOuterSample c1 = p.PacketFixtureOuter(0);
                Require(c1.decodeAttempts == 1,
                    "The nested non-C1 decode was attributed to the C1 row (attempts=" + c1.decodeAttempts + ").");
                Require(c1.reflectionObserved == 1,
                    "The C1 row lost its own reflection observation.");
                // Two real decodes ran: the C1's own (linked to the C1 call) and the
                // nested non-C1 one (unlinked).  The nested row must carry no C1 parent,
                // no reflection parent and no C1 flag, so it cannot be read as part of
                // the C1 call.
                Require(p.PacketFixtureDecodeKept == 2,
                    "Expected the C1 decode and the nested decode, found " + p.PacketFixtureDecodeKept + " rows.");
                int linked = 0, unlinked = 0;
                for (int i = 0; i < p.PacketFixtureDecodeKept; i++)
                {
                    RealPlayProbe.PacketDecodeSample row = p.PacketFixtureDecode(i);
                    if (row.outerC1) { linked++; }
                    else
                    {
                        unlinked++;
                        Require(row.outerId == 0 && row.reflectionId == 0,
                            "A nested non-C1 decode inherited a C1 or reflection parent (row " + i + ").");
                    }
                }
                Require(linked == 1 && unlinked == 1,
                    "The C1 decode and the nested decode were not distinguished (linked=" + linked
                    + " unlinked=" + unlinked + ").");
                // Every parent identity and counter on the older C1 call must be exactly
                // what the C1's own work produced: one attempt, one success, one
                // reflection, and one outer row.  A nested decode must not be able to
                // move any of them.
                Require(p.PacketFixtureOuterKept == 1,
                    "The nested call published an extra outer row (" + p.PacketFixtureOuterKept + ").");
                Require(c1.decodeAttempts == 1 && c1.decodeSuccesses == 1,
                    "The older C1 row's decode counters moved because of the nested non-C1 decode (attempts="
                    + c1.decodeAttempts + " successes=" + c1.decodeSuccesses + ").");
                Require(c1.reflectionId != 0 && p.PacketFixtureReflectionKept == 1,
                    "The older C1 row gained or lost a reflection parent.");
                Require(p.PacketFixtureReflection(0).id == c1.reflectionId,
                    "The published reflection interval is not the one the C1 row names as its parent.");
                Require(!p.PacketFixtureReflection(0).exception,
                    "The nested non-C1 decode corrupted the C1 reflection interval.");
                // A decode called with no packet on the stack at all must be published
                // as unattributed (no outer, no reflection, no C1 flag), never attached
                // to whatever C1 call happened to run earlier in this probe.
                int kept = p.PacketFixtureDecodeKept;
                ProjectileReflectionMessage direct;
                ProjectileReflectionMessageCodec.TryRead(
                    ProjectileReflectionMessageCodec.Encode(
                        pair.Message(ProjectileReflectionMessageKind.LeaseQuery, 0)), out direct);
                Require(p.PacketFixtureDecodeKept == kept + 1,
                    "The direct decode outside any packet was not observed at all.");
                RealPlayProbe.PacketDecodeSample directRow = p.PacketFixtureDecode(kept);
                Require(directRow.depth == 0 && !directRow.nested && !directRow.outerC1
                    && directRow.outerId == 0 && directRow.reflectionId == 0
                    && directRow.outerDepth == 0 && !directRow.callerPending,
                    "A decode outside any packet inherited a parent or a C1 flag (outerId="
                    + directRow.outerId + " reflectionId=" + directRow.reflectionId
                    + " outerC1=" + directRow.outerC1 + " callerPending=" + directRow.callerPending + ").");
                Require(p.PacketFixtureOuterKept == 1 && c1.decodeAttempts == 1,
                    "A decode outside any packet changed a published C1 row's counters.");
            });

            // 20. the fixed capacity interface: default 8192, explicit clamping, and the
            //     argument name the g166 wrapper forwards.
            Check("packet-observation-capacity-interface", delegate {
                RealPlayProbe defaults = new RealPlayProbe();
                defaults.PacketFixtureConfigure(scratch, 0, true);
                Require(defaults.PacketFixtureCapacity == 8192,
                    "An absent capacity argument did not fall back to 8192 (got "
                    + defaults.PacketFixtureCapacity + ").");
                RealPlayProbe low = new RealPlayProbe();
                low.PacketFixtureConfigure(scratch, 4, true);
                Require(low.PacketFixtureCapacity == 16,
                    "A capacity below the band was not clamped to 16 (got " + low.PacketFixtureCapacity + ").");
                Require(low.PacketFixtureRequestedCapacity == 4 && low.PacketFixtureCapacityClamped,
                    "A clamped capacity request was not shown as clamped in the receipt values.");
                RealPlayProbe high = new RealPlayProbe();
                high.PacketFixtureConfigure(scratch, 99999, true);
                Require(high.PacketFixtureCapacity == 65536,
                    "A capacity above the band was not clamped to 65536 (got " + high.PacketFixtureCapacity + ").");
                Require(high.PacketFixtureCapacityClamped,
                    "A capacity above the band was not shown as clamped.");
                Require(RealPlayProbe.PacketFixtureCapacityArgumentName == "-etgm-packet-observation-capacity",
                    "The capacity argument name drifted from the fixed g166 interface.");
                Require(RealPlayProbe.PacketFixtureDefaultCapacity == 8192
                    && RealPlayProbe.PacketFixtureMinCapacity == 16
                    && RealPlayProbe.PacketFixtureMaxCapacity == 65536,
                    "The capacity band constants drifted from the fixed g166 interface.");
            });

            // 21. decode-inside-decode now has a real call path (case 18), so nothing
            //     about the decode nesting is left as an unverified claim.
            Uncovered("decode-inside-decode-product-path", "the re-entrant decode in case 18 is "
                + "injected by a real Harmony prefix on the real TryRead, because the product has no "
                + "in-product caller that decodes from inside a decode; the observer's nesting "
                + "behaviour is exercised for real but the product call path itself does not exist");
        }

        private static Pair currentPair;
        private static Pair pair()
        {
            if (currentPair == null) currentPair = Handshaken();
            return currentPair;
        }

        private static bool HasOwn(IList<Patch> patches, string owner)
        {
            for (int i = 0; i < patches.Count; i++) if (patches[i].owner == owner) return true;
            return false;
        }

        // The measured loop binds Instance once and calls the observed member with no
        // per-iteration closure, so the two arms differ only in the observer's own
        // switch and the allocation difference isolates the observer.
        private static long Measure(Pair pair, byte[] datagram, int iterations)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            EtgMultiplayerPlugin previous = Instance;
            Instance = pair.C;
            long before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            try { for (int i = 0; i < iterations; i++) pair.C.HandlePacket(datagram, pair.Host); }
            finally { Instance = previous; }
            return AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before;
        }

        public static int PacketObservationMain(string[] arguments)
        {
            scratch = arguments.Length > 0 ? arguments[0] : ".";
            Directory.CreateDirectory(scratch);
            try
            {
                PacketObservationCases();
            }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine("FAIL packet-observation-harness: " + error);
            }
            Console.WriteLine("PACKET_OBSERVATION_CHECKS=" + checks + " FAIL=" + failures
                + " UNCOVERED=" + uncovered + " HARMONY=1 UNITY=0 NATIVE=0");
            return failures == 0 ? 0 : 1;
        }
    }

    // A dedicated entry point so the fixture's own Main cannot be confused with any
    // other fixture's when several of them share this compilation.  Harmony and
    // MonoMod live beside the game, not beside this exe, and no Harmony type may be
    // JIT'd before this resolver is registered, so the resolver is installed here
    // and the fixture body is only reached through it.
    public static class PacketObservationEntry
    {
        public static int Main(string[] arguments)
        {
            string core = arguments.Length > 0 ? arguments[0] : null;
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
                if (core == null) return null;
                string path = Path.Combine(core, new AssemblyName(e.Name).Name + ".dll");
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            string[] rest = new string[Math.Max(0, arguments.Length - 1)];
            for (int i = 1; i < arguments.Length; i++) rest[i - 1] = arguments[i];
            return EtgMultiplayerPlugin.PacketObservationMain(rest);
        }
    }
}
