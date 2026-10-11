// Test-only policy-preserving path. Reliable stream proofs travel over Steam;
// the shared close marker only coordinates cleanup after BOTH sides have proved drain.
using System;
using System.IO;
using System.Security.Cryptography;
using EtgMultiplayer;

namespace EtgMultiplayer.SteamPair
{
    internal sealed class PolicyGameRelay : IDisposable
    {
        private readonly HashAlgorithm[] sentHashes = new HashAlgorithm[4], receivedHashes = new HashAlgorithm[4];
        private readonly string[] sentDigests = new string[4], receivedDigests = new string[4];
        private readonly long[] reliableSent = new long[4], reliableReceived = new long[4];
        private readonly long[] sentBytes = new long[4], receivedBytes = new long[4];
        private readonly bool[] finSent = new bool[4], finReceived = new bool[4];
        private readonly StreamWriter ledger;
        private readonly string ipc;
        private bool ackSent, ackReceived, published;
        internal long GameSent, GameReceived, NoDelayDropped;
        internal bool Closed;
        internal bool Drained { get { return All(finSent) && All(finReceived) && ackSent && ackReceived; } }
        internal PolicyGameRelay(string directory)
        {
            ipc = directory;
            ledger = new StreamWriter(new FileStream(Path.Combine(ipc, "policy-ledger.tsv"), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite));
            ledger.WriteLine("action\tlane\tdelivery\tlength\tsha256");
            for (int i = 0; i < 4; i++) { sentHashes[i] = SHA256.Create(); receivedHashes[i] = SHA256.Create(); }
        }
        private static bool All(bool[] values) { foreach (bool v in values) if (!v) return false; return true; }
        private static void Require(bool value, string message) { PairSession.Require(value, message); }
        private static string Hex(byte[] hash) { return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant(); }
        private static string Finish(HashAlgorithm hash, ref string cached)
        {
            if (cached == null) { hash.TransformFinalBlock(new byte[0], 0, 0); cached = Hex(hash.Hash); }
            return cached;
        }
        internal static bool IsGame(byte[] b)
        {
            return b != null && b.Length >= 8 && BitConverter.ToUInt32(b, 0) == WireProtocol.Magic;
        }
        internal static TransportSendPolicy Policy(byte[] b)
        {
            Require(IsGame(b) && b.Length <= WireProtocol.DatagramBudget, "invalid raw game packet");
            byte type = b[4];
            if (type == WireProtocol.MsgWorldEnvelope)
            {
                Require(b.Length >= WireProtocol.EnvelopeSize + 8 && BitConverter.ToUInt16(b, 32) == b.Length - WireProtocol.EnvelopeSize
                    && BitConverter.ToUInt32(b, WireProtocol.EnvelopeSize) == WireProtocol.Magic, "invalid raw game envelope");
                type = b[WireProtocol.EnvelopeSize + 4];
            }
            TransportOpcodePolicy row;
            Require(EtgMultiplayerTransportPolicy.TryGet(type, out row), "game opcode has no audited policy");
            return new TransportSendPolicy { Channel = row.Channel, Delivery = row.Delivery };
        }
        private static bool Reliable(TransportSendPolicy p)
        {
            return p.Delivery == DeliveryKind.Reliable || p.Delivery == DeliveryKind.ReliableNoNagle;
        }
        private void Note(string action, byte[] data, TransportSendPolicy p)
        {
            Require(GameSent + GameReceived + NoDelayDropped < 500000, "policy ledger cap exceeded");
            string digest;
            using (HashAlgorithm hash = SHA256.Create()) digest = Hex(hash.ComputeHash(data));
            ledger.WriteLine(action + "\t" + (int)EtgMultiplayerTransportPolicy.LaneOf(p.Channel) + "\t" + p.Delivery
                + "\t" + data.Length + "\t" + digest);
        }
        internal SendResult Send(SteamSocketsTransport transport, PeerHandle peer, byte[] data)
        {
            TransportSendPolicy p = Policy(data);
            int lane = (int)EtgMultiplayerTransportPolicy.LaneOf(p.Channel);
            Require(!finSent[lane], "game packet arrived after lane finish");
            SendResult result = transport.TrySend(peer, p, data, 0, data.Length);
            if (result == SendResult.Sent)
            {
                if (Reliable(p))
                {
                    sentHashes[lane].TransformBlock(data, 0, data.Length, data, 0);
                    reliableSent[lane]++; sentBytes[lane] += data.Length;
                }
                Note("sent", data, p); GameSent++;
            }
            else if (result == SendResult.Dropped)
            {
                Require(!Reliable(p), "reliable game message was dropped");
                Note("dropped", data, p); NoDelayDropped++;
            }
            else Require(result == SendResult.WouldBlock, "policy game send failed: " + result);
            return result;
        }
        internal void Receive(byte[] data, int lane)
        {
            TransportSendPolicy p = Policy(data);
            Require(lane == (int)EtgMultiplayerTransportPolicy.LaneOf(p.Channel), "game packet arrived on wrong policy lane");
            if (Reliable(p))
            {
                Require(!finReceived[lane], "reliable packet after lane finish");
                receivedHashes[lane].TransformBlock(data, 0, data.Length, data, 0);
                reliableReceived[lane]++; receivedBytes[lane] += data.Length;
            }
            Note("received", data, p); GameReceived++;
        }
        internal void ReceiveControl(byte[] b, int lane)
        {
            if (b.Length == 1 && b[0] == 5)
            {
                Require(lane == 2 && !ackReceived, "duplicate/foreign drain acknowledgment");
                ackReceived = true; return;
            }
            Require(b.Length == 50 && b[0] == 4 && b[1] == lane && lane >= 0 && lane < 4 && !finReceived[lane], "invalid lane finish");
            byte[] digest = new byte[32]; Buffer.BlockCopy(b, 18, digest, 0, 32);
            Require(BitConverter.ToInt64(b, 2) == reliableReceived[lane] && BitConverter.ToInt64(b, 10) == receivedBytes[lane]
                && Hex(digest) == Finish(receivedHashes[lane], ref receivedDigests[lane]), "reliable Steam lane drain proof mismatch");
            finReceived[lane] = true;
        }
        internal void PumpFinish(SteamSocketsTransport transport, PeerHandle peer)
        {
            ChannelId[] channels = { ChannelId.State, ChannelId.Control, ChannelId.Event, ChannelId.Bulk };
            for (int lane = 0; lane < 4; lane++)
            {
                if (finSent[lane]) continue;
                Finish(sentHashes[lane], ref sentDigests[lane]);
                byte[] b = new byte[50]; b[0] = 4; b[1] = (byte)lane;
                Buffer.BlockCopy(BitConverter.GetBytes(reliableSent[lane]), 0, b, 2, 8);
                Buffer.BlockCopy(BitConverter.GetBytes(sentBytes[lane]), 0, b, 10, 8);
                Buffer.BlockCopy(sentHashes[lane].Hash, 0, b, 18, 32);
                var p = new TransportSendPolicy { Channel = channels[lane], Delivery = DeliveryKind.ReliableNoNagle };
                SendResult result = transport.TrySend(peer, p, b, 0, b.Length);
                Require(result == SendResult.Sent || result == SendResult.WouldBlock, "lane finish send failed");
                finSent[lane] = result == SendResult.Sent;
            }
            if (All(finSent) && All(finReceived) && !ackSent)
            {
                byte[] ack = { 5 };
                var p = new TransportSendPolicy { Channel = ChannelId.Event, Delivery = DeliveryKind.ReliableNoNagle };
                SendResult result = transport.TrySend(peer, p, ack, 0, 1);
                Require(result == SendResult.Sent || result == SendResult.WouldBlock, "drain acknowledgment send failed");
                ackSent = result == SendResult.Sent;
            }
            if (Drained && !published)
            {
                Flush(); File.WriteAllText(Path.Combine(ipc, "drained"), "Steam reliable lane proofs and peer acknowledgment verified");
                published = true;
            }
            Closed = Drained && File.Exists(Path.Combine(ipc, "close"));
        }
        internal void Flush() { ledger.Flush(); }
        internal object Summary()
        {
            for (int i = 0; i < 4; i++)
            {
                Finish(sentHashes[i], ref sentDigests[i]); Finish(receivedHashes[i], ref receivedDigests[i]);
            }
            return new { mode = "four-lane product policy", gameSent = GameSent, gameReceived = GameReceived,
                noDelayDropped = NoDelayDropped, reliableSent, reliableReceived, sentBytes, receivedBytes,
                sentSha256 = sentDigests, receivedSha256 = receivedDigests, drained = Drained,
                finSent, finReceived, ackSent, ackReceived };
        }
        public void Dispose()
        {
            ledger.Dispose();
            for (int i = 0; i < 4; i++) { sentHashes[i].Dispose(); receivedHashes[i].Dispose(); }
        }
    }
}
