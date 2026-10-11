using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using EtgMultiplayer;

namespace EtgMultiplayer.SteamPair
{
    internal sealed class PairIdentity
    {
        public int schema = 1;
        public int appId = 480;
        public uint abi = EgmtConstants.EGMT_ABI_VERSION;
        public int wireRevision = WireProtocol.Revision;
        public uint bridgeBuild;
        public string bridgeHash;
        public string runtimeHash;
        public string hostHash;
        public string runId;
        public string role;
        public string localId;
        public string remoteId;
        public int virtualPort;

        internal static PairIdentity Decode(byte[] bytes)
        {
            string text = new UTF8Encoding(false, true).GetString(bytes, 1, bytes.Length - 1);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            Dictionary<string, object> fields = serializer.DeserializeObject(text) as Dictionary<string, object>;
            string[] numbers = { "schema", "appId", "abi", "wireRevision", "bridgeBuild", "virtualPort" };
            string[] strings = { "bridgeHash", "runtimeHash", "hostHash", "runId", "role", "localId", "remoteId" };
            PairSession.Require(fields != null && fields.Count == numbers.Length + strings.Length, "incomplete hello");
            foreach (string key in numbers)
            {
                object value;
                PairSession.Require(fields.TryGetValue(key, out value) && (value is int || value is long),
                    "invalid hello number: " + key);
            }
            foreach (string key in strings)
            {
                object value;
                PairSession.Require(fields.TryGetValue(key, out value) && value is string
                    && !string.IsNullOrEmpty((string)value), "invalid hello string: " + key);
            }
            return serializer.Deserialize<PairIdentity>(text);
        }

        internal void Match(PairIdentity other)
        {
            PairSession.Require(other != null && other.schema == schema && other.appId == 480
                && other.abi == abi && other.wireRevision == wireRevision
                && other.bridgeBuild == bridgeBuild && other.bridgeHash == bridgeHash
                && other.runtimeHash == runtimeHash && other.hostHash == hostHash
                && other.runId == runId && other.virtualPort == virtualPort
                && other.role == (role == "host" ? "join" : "host")
                && other.localId == remoteId && other.remoteId == localId
                && other.localId != localId, "peer identity/build/run mismatch");
        }
    }

    // Test workload only. All network and connection operations use the product adapter.
    // Reliable State traffic here tests lane routing, not gameplay's loss-tolerant policy.
    internal sealed class PairSession
    {
        internal const int ChunkBytes = 1024;
        internal const int Window = 16;
        internal static readonly int[] Totals = { 8, 8, 8, 384 };
        private const byte Hello = 1, Data = 2, Applied = 3, Finish = 4, FinishAck = 5, HelloAck = 6,
            BulkReceipt = 7;
        private static readonly ChannelId[] Channels =
            { ChannelId.State, ChannelId.Control, ChannelId.Event, ChannelId.Bulk };
        private readonly ISteamPeerTransport transport;
        private readonly PairIdentity identity;
        private readonly Action<string, object> log;
        private readonly int[] appliedSent = new int[4];
        internal readonly int[] Sent = new int[4];
        internal readonly int[] Received = new int[4];
        internal readonly int[] RemoteApplied = new int[4];
        internal PeerHandle Peer;
        internal ulong ConnectionToken;
        internal bool Connected, PeerVerified, Completed;
        internal int MaxOutstanding, RejectedConnections;
        private bool helloSent, finishSent, remoteFinish, finishAckSent, remoteFinishAck;
        private bool helloAckSent, helloAckReceived;

        internal readonly int Generation;
        internal int RetiredReceiptProbes, RetiredReceiptsRejected, RetiredReceiptRemoteAppliedAtProbe = -1;
        private readonly bool probeRetiredReceipts;
        private bool retiredProbeSent, retiredProbeSeen;

        // `generation` is the reconnect cycle. Each cycle opens its own listen socket / connect
        // attempt, so events and receipts that belong to a retired cycle can never be mistaken for
        // this one. From the second cycle on both ends replay the retired cycle's final application
        // receipt once (lane 3, sequence 384), making "a retired cycle must not settle the new one"
        // a measured fact on live traffic instead of an assumption.
        internal PairSession(ISteamPeerTransport transport, PairIdentity identity, Action<string, object> log,
            int generation = 1, bool probeRetiredReceipts = false)
        {
            this.transport = transport;
            this.identity = identity;
            this.log = log;
            Generation = generation;
            this.probeRetiredReceipts = probeRetiredReceipts;
        }

        internal static void Require(bool value, string error)
        {
            if (!value) throw new InvalidDataException(error);
        }

        internal void Start()
        {
            string error;
            bool ok = identity.role == "host"
                ? transport.BeginListen(identity.virtualPort, Generation, out error)
                : transport.BeginConnect(ulong.Parse(identity.remoteId), identity.virtualPort, Generation,
                    Generation, out Peer, out error);
            Require(ok, "begin: " + error);
            if (Peer.IsValid) CheckEarlySend(Peer);
            log("started", new { identity.role, identity.virtualPort });
        }

        private void CheckEarlySend(PeerHandle peer)
        {
            byte[] bytes = { 0 };
            Require(transport.TrySend(peer, Policy(1), bytes, 0, bytes.Length) == SendResult.NotConnected,
                "product allowed a send before Connected");
        }

        internal void Tick()
        {
            transport.PumpEvents();
            Require(transport.State != TransportState.Failed, "adapter failed");
            SteamPeerEvent e;
            while (transport.TryDequeueEvent(out e))
            {
                log("connection", new { kind = e.Kind.ToString(), peer = e.Peer.id, token = e.ConnectionToken,
                    remoteId = e.RemoteSteamId.ToString(), e.OperationGeneration, e.AttemptGeneration, e.EndReason, e.EndDebug });
                if (e.Kind == SteamPeerEventKind.IncomingConnection)
                {
                    if (identity.role != "host" || e.RemoteSteamId.ToString() != identity.remoteId
                        || e.OperationGeneration != Generation || Peer.IsValid)
                    {
                        RejectedConnections++;
                        transport.Close(e.Peer, DisconnectReason.ProtocolError);
                        log("rejected", new { reason = "identity/duplicate/operation", peer = e.Peer.id });
                        continue;
                    }
                    CheckEarlySend(e.Peer);
                    string error;
                    Require(transport.TryAcceptIncoming(e.Peer, out error), "accept: " + error);
                    Peer = e.Peer;
                }
                else if (e.Kind == SteamPeerEventKind.Connected)
                {
                    Require(e.Peer.Equals(Peer) && !Connected && e.ConnectionToken != 0
                        && e.RemoteSteamId.ToString() == identity.remoteId && e.OperationGeneration == Generation
                        && (identity.role == "host" || e.AttemptGeneration == Generation), "unexpected Connected event");
                    Connected = true;
                    ConnectionToken = e.ConnectionToken;
                }
                else if (e.Peer.Equals(Peer)
                    && (e.Kind == SteamPeerEventKind.Disconnected || e.Kind == SteamPeerEventKind.Failed))
                {
                    Require(Completed, "peer disconnected before application completion");
                }
            }
            if (!Connected || Completed) return;
            if (!helloSent)
            {
                byte[] text = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(identity));
                byte[] hello = new byte[text.Length + 1];
                hello[0] = Hello;
                Buffer.BlockCopy(text, 0, hello, 1, text.Length);
                helloSent = Send(1, hello);
            }

            for (int budget = 0; budget < 64; ++budget)
            {
                ReceivedPacket packet;
                ReceiveResult result = transport.Receive(out packet);
                if (result == ReceiveResult.Empty) break;
                Require(result == ReceiveResult.Packet, "adapter rejected a packet or failed");
                Handle(packet);
            }
            if (!PeerVerified || !helloSent) return;
            if (!helloAckSent) helloAckSent = Send(1, new byte[] { HelloAck });
            if (!helloAckSent || !helloAckReceived) return;
            if (probeRetiredReceipts && !retiredProbeSent && Send(1, RetiredReceipt()))
            {
                retiredProbeSent = true;
                RetiredReceiptProbes++;
                log("retired-receipt-probe", new { lane = 3, sequence = Totals[3], generation = Generation });
            }
            for (int lane = 0; lane < 4; ++lane)
            {
                if (appliedSent[lane] < Received[lane]
                    && Send(1, Header(Applied, lane, Received[lane])))
                    appliedSent[lane] = Received[lane];
                if (Sent[lane] < Totals[lane] && Sent[lane] - RemoteApplied[lane] < Window
                    && Send(lane, Payload(identity.role, lane, Sent[lane])))
                {
                    Sent[lane]++;
                    MaxOutstanding = Math.Max(MaxOutstanding, Sent[lane] - RemoteApplied[lane]);
                }
            }
            if (AllApplied() && !finishSent) finishSent = Send(1, new byte[] { Finish });
            if (finishSent && remoteFinish && !finishAckSent)
                finishAckSent = Send(1, new byte[] { FinishAck });
            Completed = finishAckSent && remoteFinishAck;
            if (Completed) log("application-complete", new { Sent, Received, RemoteApplied, MaxOutstanding });
        }

        private void Handle(ReceivedPacket packet)
        {
            Require(packet != null && packet.peer.Equals(Peer) && packet.connectionToken == ConnectionToken
                && !packet.synthetic && packet.buffer != null && packet.offset >= 0
                && packet.count > 0 && packet.count <= transport.MaxDatagramBytes
                && packet.offset <= packet.buffer.Length - packet.count, "packet ownership/size mismatch");
            byte[] bytes = new byte[packet.count];
            Buffer.BlockCopy(packet.buffer, packet.offset, bytes, 0, bytes.Length);
            byte kind = bytes[0];
            if (kind == Hello)
            {
                Require(!PeerVerified && packet.lane == 1, "duplicate or wrong-lane hello");
                identity.Match(PairIdentity.Decode(bytes));
                PeerVerified = true;
                log("peer-verified", new { identity.remoteId });
                return;
            }
            Require(PeerVerified, "application data before identity handshake");
            if (kind == HelloAck)
            {
                Require(packet.lane == 1 && bytes.Length == 1 && helloSent && !helloAckReceived,
                    "invalid hello ack");
                helloAckReceived = true;
                return;
            }
            if (kind == Data || kind == Applied)
            {
                Require(bytes.Length >= 6, "short workload frame");
                int lane = bytes[1];
                int sequence = BitConverter.ToInt32(bytes, 2);
                Require(lane < 4, "invalid workload lane");
                if (kind == Data)
                {
                    Require(packet.lane == lane && sequence == Received[lane] && sequence < Totals[lane],
                        "data lane/sequence mismatch");
                    byte[] expected = Payload(identity.role == "host" ? "join" : "host", lane, sequence);
                    Require(bytes.Length == expected.Length, "payload length mismatch");
                    for (int i = 0; i < bytes.Length; ++i)
                        Require(bytes[i] == expected[i], "payload content mismatch");
                    Received[lane]++;
                    log("received", new { lane, sequence, bytes = bytes.Length, token = ConnectionToken });
                }
                else
                {
                    if (probeRetiredReceipts && !retiredProbeSeen && lane == 3 && sequence == Totals[3]
                        && sequence > Sent[lane])
                    {
                        // The armed probe: the retired cycle's exact final receipt, replayed on this
                        // connection. A legal receipt can never satisfy sequence > Sent[lane], so only
                        // a cross-cycle frame lands here; refusing it must leave our ledger untouched.
                        retiredProbeSeen = true;
                        RetiredReceiptsRejected++;
                        RetiredReceiptRemoteAppliedAtProbe = RemoteApplied[lane];
                        log("retired-receipt-rejected", new { lane, sequence, sent = Sent[lane],
                            remoteApplied = RemoteApplied[lane], generation = Generation });
                        return;
                    }
                    Require(packet.lane == 1 && bytes.Length == 6
                        && sequence > RemoteApplied[lane] && sequence <= Sent[lane], "invalid application receipt");
                    RemoteApplied[lane] = sequence;
                    log("applied", new { lane, count = sequence });
                }
                return;
            }
            Require(bytes.Length == 1 && packet.lane == 1 && AllApplied(), "premature or invalid finish");
            if (kind == Finish)
            {
                Require(!remoteFinish, "duplicate finish");
                remoteFinish = true;
            }
            else
            {
                Require(kind == FinishAck && finishSent && remoteFinish && !remoteFinishAck, "invalid finish ack");
                remoteFinishAck = true;
            }
        }

        private bool AllApplied()
        {
            for (int lane = 0; lane < 4; ++lane)
                if (Received[lane] != Totals[lane] || RemoteApplied[lane] != Totals[lane]) return false;
            return true;
        }

        private static TransportSendPolicy Policy(int lane)
        {
            return new TransportSendPolicy { Channel = Channels[lane], Delivery = DeliveryKind.ReliableNoNagle };
        }

        // The bulk phase drives the product BaselineTransferTracker over the same live adapter, so it
        // needs the same lane policy the session uses for lane 3 rather than a private copy of it.
        internal static TransportSendPolicy LanePolicy(int lane)
        {
            return Policy(lane);
        }

        private bool Send(int lane, byte[] bytes)
        {
            Require(bytes.Length <= transport.MaxDatagramBytes, "test frame exceeds product datagram budget");
            SendResult result = transport.TrySend(Peer, Policy(lane), bytes, 0, bytes.Length);
            SteamSocketsTransport product = transport as SteamSocketsTransport;
            log("send", new { lane, kind = bytes[0], bytes = bytes.Length, result = result.ToString(),
                sdkResult = product == null ? 0 : product.LastSdkSendResult });
            if (result == SendResult.WouldBlock) return false;
            Require(result == SendResult.Sent, "send failed: " + result);
            return true;
        }

        private static byte[] Header(byte kind, int lane, int sequence)
        {
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(kind);
                writer.Write((byte)lane);
                writer.Write(sequence);
                return stream.ToArray();
            }
        }

        // The retired cycle's final application receipt for the bulk lane, replayed verbatim.
        // A fresh cycle's send ledger is still empty, so this frame is exactly the cross-cycle
        // settlement that must be refused instead of being applied to the new connection.
        private static byte[] RetiredReceipt()
        {
            return Header(Applied, 3, Totals[3]);
        }

        // Bulk-phase receipt: the receiving end reports what it actually assembled, so the sender can
        // close on measured delivery instead of a timing window. The frame keeps the session's own
        // header; the bulk phase parses it in its own loop because the session is already complete.
        // The peer's own close is the delivery proof for this frame: the sender only closes after it
        // has read the receipt, so the receiver never has to guess when it is safe to stop.
        internal static byte[] BulkReceiptFrame(int cycle, long bytes, string checksum)
        {
            byte[] header = Header(BulkReceipt, 1, cycle);
            byte[] text = Encoding.ASCII.GetBytes(bytes.ToString() + ":" + checksum);
            byte[] frame = new byte[header.Length + text.Length];
            Array.Copy(header, frame, header.Length);
            Array.Copy(text, 0, frame, header.Length, text.Length);
            return frame;
        }

        internal static bool TryReadBulkReceipt(byte[] buffer, int offset, int count, out int cycle, out long bytes,
            out string checksum)
        {
            cycle = 0;
            bytes = 0;
            checksum = "";
            if (buffer == null || offset < 0 || count < 6 || offset + count > buffer.Length) return false;
            if (buffer[offset] != BulkReceipt || buffer[offset + 1] != 1) return false;
            cycle = BitConverter.ToInt32(buffer, offset + 2);
            string text = Encoding.ASCII.GetString(buffer, offset + 6, count - 6);
            int separator = text.IndexOf(':');
            if (separator <= 0) return false;
            if (!long.TryParse(text.Substring(0, separator), out bytes)) return false;
            checksum = text.Substring(separator + 1);
            return checksum.Length == 16;
        }

        internal static byte[] Payload(string role, int lane, int sequence)
        {
            byte[] header = Header(Data, lane, sequence);
            byte[] bytes = new byte[6 + (lane == 3 ? ChunkBytes : 64)];
            Buffer.BlockCopy(header, 0, bytes, 0, 6);
            for (int i = 6; i < bytes.Length; ++i)
                bytes[i] = (byte)((role == "host" ? 17 : 113) + lane * 29 + sequence * 7 + i);
            return bytes;
        }
    }
}
