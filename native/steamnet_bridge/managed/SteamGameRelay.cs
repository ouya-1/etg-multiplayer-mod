// Test-only IPC <-> real Steam Sockets relay. Never compile into the game plugin.
// All tunneled datagrams use one reliable lane, NOT the native game SNS integration.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using EtgMultiplayer;

namespace EtgMultiplayer.SteamPair
{
    internal sealed class RelayOptions
    {
        public string role, localId, remoteId, runId, ipc;
        public int timeout = 540, virtualPort = 27849;
        public bool preservePolicy;
    }
    internal sealed class RelaySpool : IDisposable
    {
        internal const int MaxPacket = 65507;
        internal const long MaxFile = 256L * 1024 * 1024;
        private readonly FileStream input, output;
        private readonly BinaryReader reader;
        private readonly BinaryWriter writer;
        internal RelaySpool(string path)
        {
            input = new FileStream(Path.Combine(path, "input.frames"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            output = new FileStream(Path.Combine(path, "output.frames"), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite);
            reader = new BinaryReader(input); writer = new BinaryWriter(output);
        }
        internal byte[] Read()
        {
            PairSession.Require(input.Length <= MaxFile, "IPC input size cap exceeded");
            long start = input.Position;
            if (input.Length - start < 4) return null;
            int count = reader.ReadInt32();
            PairSession.Require(count > 0 && count <= MaxPacket, "invalid IPC frame size");
            if (input.Length - input.Position < count) { input.Position = start; return null; }
            byte[] bytes = reader.ReadBytes(count);
            PairSession.Require(bytes.Length == count, "short IPC read");
            return bytes;
        }
        internal long BacklogBytes { get { return input.Length - input.Position; } }
        internal bool Empty { get { return BacklogBytes == 0; } }
        internal void Write(byte[] bytes)
        {
            PairSession.Require(output.Position + bytes.Length + 4 <= MaxFile, "IPC output size cap exceeded");
            writer.Write(bytes.Length); writer.Write(bytes); writer.Flush();
        }
        public void Dispose() { reader.Close(); writer.Close(); }
    }
    internal static class GameRelay
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private static void Require(bool value, string message) { PairSession.Require(value, message); }
        private static string Hash(string path) { using (SHA256 h = SHA256.Create()) using (Stream f = File.OpenRead(path)) return Hex(h.ComputeHash(f)); }
        private static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant(); }
        private static void Snapshot(string path, object value)
        {
            File.WriteAllText(path + ".tmp", Json.Serialize(value), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".tmp", path);
        }
        private static void VerifyPackage(string root)
        {
            var hashes = Json.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(root, "package.json")));
            string[] files = { "SteamGameRelay.exe", "steam_api64.dll", "steam_appid.txt", "etgm_steamnet_bridge.dll", "etgm_steamnet_bridge.dll.build.txt" };
            Require(hashes.Count == files.Length, "unexpected relay manifest");
            foreach (string file in files) Require(hashes.ContainsKey(file) && Hash(Path.Combine(root, file)) == hashes[file], "relay package hash mismatch: " + file);
            Require(hashes["steam_api64.dll"] == PairSteamRuntime.RuntimeHash, "unrecognized Steam runtime");
            Require(File.ReadAllText(Path.Combine(root, "steam_appid.txt")).Trim() == "480", "relay requires 480");
        }
        private static void ValidateId(string text)
        {
            ulong id;
            Require(ulong.TryParse(text, out id) && id.ToString() == text && (id >> 56) == 1
                && ((id >> 52) & 15) == 1 && ((id >> 32) & 0xFFFFF) == 1 && (id & 0xFFFFFFFF) != 0, "invalid individual SteamID");
        }
        public static int Main(string[] args)
        {
            if (args.Length != 1) return 2;
            RelayOptions o = Json.Deserialize<RelayOptions>(File.ReadAllText(args[0]));
            Require(o.role == "host" || o.role == "join", "invalid role");
            ValidateId(o.localId); ValidateId(o.remoteId);
            Require(o.localId != o.remoteId && o.timeout >= 30 && o.timeout <= 1800, "invalid identity/timeout");
            Guid.Parse(o.runId);
            Require(o.virtualPort == 27849, "invalid test port");
            string root = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            VerifyPackage(root);
            Require(Directory.Exists(o.ipc) && !File.Exists(Path.Combine(o.ipc, "result.json")), "preserving relay evidence");
            var report = new Dictionary<string, object> { { "status", "STARTED" }, { "runId", o.runId }, { "role", o.role },
                { "gameNativeSnsVerified", false }, { "delivery", o.preservePolicy ? "four-lane product policy game transport" : "single-lane ReliableNoNagle tunnel" }, { "relayHash", Hash(Assembly.GetExecutingAssembly().Location) } };
            PairSteamRuntime runtime = null; SteamSocketsNative bridge = null; SteamSocketsTransport transport = null;
            PolicyGameRelay policyRelay = null;
            ulong context = 0, token = 0; PeerHandle peer = default(PeerHandle);
            bool connected = false, helloSent = false, verified = false, stopSent = false, remoteStop = false, clean = true;
            long inputCount = 0, sent = 0, received = 0, sentBytes = 0, receivedBytes = 0, pausedDrops = 0, wouldBlocks = 0;
            long sendSeq = 0, recvSeq = 0; int sendAt = 0, recvAt = 0; byte[] pending = null, assembling = null;
            Stopwatch clock = Stopwatch.StartNew();
            SHA256 sentHash = SHA256.Create(), receiveHash = SHA256.Create();
            try
            {
                Directory.SetCurrentDirectory(root);
                Environment.SetEnvironmentVariable("SteamAppId", "480"); Environment.SetEnvironmentVariable("SteamGameId", "480");
                runtime = new PairSteamRuntime(); runtime.Open(root);
                Require(runtime.SteamId.ToString() == o.localId && runtime.AppId == 480, "runtime identity or AppID mismatch");
                Require(Process.GetCurrentProcess().SessionId != 0, "desktop session required");
                report["runtimeAppId"] = runtime.AppId; report["identityMatched"] = true;
                report["subscriptions"] = new { app480 = runtime.Subscribed480, app311690 = runtime.Subscribed311690 };
                SteamSocketsNativeFailure failure; string error;
                Require(SteamSocketsNative.TryLoad(Path.Combine(root, SteamSocketsNative.ModuleFileName), root, out bridge, out failure, out error), "bridge load: " + error);
                EgmNetContextInfo info;
                int opened = bridge.OpenContext(runtime.SteamId, out info); context = info.contextToken;
                Require(opened == 0 && context != 0 && info.localSteamId == runtime.SteamId, "context open failed");
                int relay, auth; Require(bridge.InitRelay(context, out relay, out auth) == 0, "relay initialization failed");
                transport = new SteamSocketsTransport(bridge.Exports, context, delegate { return clock.Elapsed.TotalSeconds; });
                bool started = o.role == "host" ? transport.BeginListen(o.virtualPort, 1, out error)
                    : transport.BeginConnect(ulong.Parse(o.remoteId), o.virtualPort, 1, 1, out peer, out error);
                Require(started, "connection start: " + error);
                byte[] hello = Encoding.ASCII.GetBytes("H" + o.runId + ":" + (string)report["relayHash"]);
                var policy = new TransportSendPolicy { Channel = ChannelId.Event, Delivery = DeliveryKind.ReliableNoNagle };
                double nextStatus = 0;
                if (o.preservePolicy) policyRelay = new PolicyGameRelay(o.ipc);
                FieldInfo statsField = typeof(SteamSocketsTransport).GetField("statsScratch", BindingFlags.Instance | BindingFlags.NonPublic);
                using (var timing = new StreamWriter(new FileStream(Path.Combine(o.ipc, "timing.tsv"), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite)))
                using (var spool = new RelaySpool(o.ipc))
                {
                    timing.WriteLine("seconds	steamPingMs	realtimeOk	steamQueueUsec	pendingReliable	sentUnacked	ipcBacklogBytes	sent	received");
                    while (policyRelay != null ? !policyRelay.Closed : (!stopSent || !remoteStop))
                    {
                        Require(clock.Elapsed.TotalSeconds < o.timeout, "relay watchdog expired");
                        runtime.Pump(); transport.PumpEvents();
                        Require(!transport.HasFatalError, "transport fatal error");
                        SteamPeerEvent e;
                        while (transport.TryDequeueEvent(out e))
                        {
                            if (e.Kind == SteamPeerEventKind.IncomingConnection)
                            {
                                if (o.role != "host" || peer.IsValid || e.RemoteSteamId.ToString() != o.remoteId || e.OperationGeneration != 1)
                                { transport.Close(e.Peer, DisconnectReason.ProtocolError); throw new InvalidDataException("unexpected incoming peer"); }
                                Require(transport.TryAcceptIncoming(e.Peer, out error), "accept failed: " + error); peer = e.Peer;
                            }
                            else if (e.Kind == SteamPeerEventKind.Connected)
                            {
                                Require(e.Peer.Equals(peer) && !connected && e.ConnectionToken != 0 && e.RemoteSteamId.ToString() == o.remoteId
                                    && e.OperationGeneration == 1 && (o.role == "host" || e.AttemptGeneration == 1), "unexpected connected event");
                                connected = true; token = e.ConnectionToken;
                            }
                            else if (e.Peer.Equals(peer) && (e.Kind == SteamPeerEventKind.Disconnected || e.Kind == SteamPeerEventKind.Failed))
                                Require(policyRelay != null ? policyRelay.Drained : (stopSent && remoteStop), "Steam connection lost before relay completion");
                        }
                        if (!connected) { Thread.Sleep(2); continue; }
                        if (!helloSent)
                        {
                            SendResult result = transport.TrySend(peer, policy, hello, 0, hello.Length);
                            Require(result == SendResult.Sent || result == SendResult.WouldBlock, "hello send failed");
                            helloSent = result == SendResult.Sent;
                        }
                        for (int n = 0; n < 512; n++)
                        {
                            ReceivedPacket packet; ReceiveResult result = transport.Receive(out packet);
                            if (result == ReceiveResult.Empty) break;
                            Require(result == ReceiveResult.Packet, "relay receive rejected/fatal");
                            Require(packet.peer.Equals(peer) && packet.connectionToken == token, "packet ownership mismatch");
                            byte[] b = new byte[packet.count]; Buffer.BlockCopy(packet.buffer, packet.offset, b, 0, b.Length);
                            if (b.Length > 0 && b[0] == (byte)'H')
                            {
                                Require(packet.lane == 2 && !verified && Encoding.ASCII.GetString(b) == Encoding.ASCII.GetString(hello), "relay hello mismatch");
                                verified = true; File.WriteAllText(Path.Combine(o.ipc, "ready"), "real Steam peer verified"); continue;
                            }
                            Require(verified && helloSent, "payload before peer verification");
                            if (policyRelay != null && PolicyGameRelay.IsGame(b))
                            {
                                policyRelay.Receive(b, packet.lane); spool.Write(b);
                                receiveHash.TransformBlock(b, 0, b.Length, b, 0);
                                received++; receivedBytes += b.Length; continue;
                            }
                            if (policyRelay != null && b.Length > 0 && (b[0] == 4 || b[0] == 5))
                            { policyRelay.ReceiveControl(b, packet.lane); continue; }
                            Require(packet.lane == 2, "legacy control/fragment arrived on wrong lane");
                            if (b.Length == 1 && b[0] == 3) { Require(policyRelay == null, "legacy finish in policy mode"); Require(!remoteStop && assembling == null, "invalid stop"); remoteStop = true; continue; }
                            Require(!remoteStop && b.Length > 17 && b[0] == 2, "invalid relay fragment");
                            long seq = BitConverter.ToInt64(b, 1); int total = BitConverter.ToInt32(b, 9), offset = BitConverter.ToInt32(b, 13);
                            if (offset == 0)
                            {
                                Require(assembling == null && seq == recvSeq + 1 && total > 0 && total <= RelaySpool.MaxPacket, "invalid relay datagram start");
                                assembling = new byte[total]; recvAt = 0; recvSeq = seq;
                            }
                            Require(assembling != null && seq == recvSeq && total == assembling.Length && offset == recvAt
                                && b.Length - 17 <= total - recvAt, "invalid relay fragment ordering");
                            Buffer.BlockCopy(b, 17, assembling, recvAt, b.Length - 17); recvAt += b.Length - 17;
                            if (recvAt == total)
                            {
                                spool.Write(assembling); receiveHash.TransformBlock(assembling, 0, total, assembling, 0);
                                received++; receivedBytes += total; assembling = null;
                            }
                        }
                        bool paused = File.Exists(Path.Combine(o.ipc, "pause"));
                        string pauseAck = Path.Combine(o.ipc, "paused");
                        if (paused && pending == null && !File.Exists(pauseAck)) File.WriteAllText(pauseAck, "outbound Steam payload gated");
                        if (!paused && File.Exists(pauseAck)) File.Delete(pauseAck);
                        if (verified && helloSent && !stopSent)
                        {
                            for (int n = 0; n < 256; n++)
                            {
                                if (pending == null)
                                {
                                    pending = spool.Read(); sendAt = 0;
                                    if (pending == null) break;
                                    inputCount++;
                                    if (paused) { pausedDrops++; pending = null; continue; }
                                    if (policyRelay == null || !PolicyGameRelay.IsGame(pending)) sendSeq++;
                                }
                                if (policyRelay != null && PolicyGameRelay.IsGame(pending))
                                {
                                    SendResult direct = policyRelay.Send(transport, peer, pending);
                                    if (direct == SendResult.WouldBlock) { wouldBlocks++; break; }
                                    if (direct == SendResult.Sent)
                                    {
                                        sentHash.TransformBlock(pending, 0, pending.Length, pending, 0);
                                        sent++; sentBytes += pending.Length;
                                    }
                                    pending = null; sendAt = 0; continue;
                                }
                                int size = Math.Min(1024, pending.Length - sendAt);
                                byte[] frame = new byte[17 + size]; frame[0] = 2;
                                Buffer.BlockCopy(BitConverter.GetBytes(sendSeq), 0, frame, 1, 8);
                                Buffer.BlockCopy(BitConverter.GetBytes(pending.Length), 0, frame, 9, 4);
                                Buffer.BlockCopy(BitConverter.GetBytes(sendAt), 0, frame, 13, 4);
                                Buffer.BlockCopy(pending, sendAt, frame, 17, size);
                                SendResult result = transport.TrySend(peer, policy, frame, 0, frame.Length);
                                if (result == SendResult.WouldBlock) { wouldBlocks++; break; }
                                Require(result == SendResult.Sent, "relay data send failed: " + result);
                                sendAt += size;
                                if (sendAt == pending.Length)
                                { sent++; sentBytes += pending.Length; sentHash.TransformBlock(pending, 0, pending.Length, pending, 0); pending = null; }
                            }
                            if (File.Exists(Path.Combine(o.ipc, "stop")) && pending == null && spool.Empty)
                            {
                                if (policyRelay != null) policyRelay.PumpFinish(transport, peer);
                                else
                                {
                                    byte[] end = { 3 }; SendResult result = transport.TrySend(peer, policy, end, 0, 1);
                                    Require(result == SendResult.Sent || result == SendResult.WouldBlock, "stop send failed");
                                    stopSent = result == SendResult.Sent;
                                }
                            }
                        }
                        if (clock.Elapsed.TotalSeconds >= nextStatus)
                        {
                            Snapshot(Path.Combine(o.ipc, "status.json"), new { verified, inputCount, sent, received, sentBytes, receivedBytes, pausedDrops, paused, seconds = clock.Elapsed.TotalSeconds });
                            EgmNetConnectionStats stats = (EgmNetConnectionStats)statsField.GetValue(transport);
                            // Multi-lane connection-level queue time can be Int64.MaxValue (unknown).
                            long worstQueue = -1;
                            if (stats.lanesReported == 0 && stats.queueTimeUsec >= 0 && stats.queueTimeUsec < long.MaxValue)
                                worstQueue = stats.queueTimeUsec;
                            for (int lane = 0; lane < Math.Min(stats.lanesReported, stats.lanes.Length); lane++)
                                if (stats.lanes[lane].queueTimeUsec >= 0 && stats.lanes[lane].queueTimeUsec < long.MaxValue)
                                    worstQueue = Math.Max(worstQueue, stats.lanes[lane].queueTimeUsec);
                            timing.WriteLine(clock.Elapsed.TotalSeconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + "	"
                                + stats.pingMs + "	" + stats.realtimeOk + "	" + worstQueue + "	" + stats.pendingReliable
                                + "	" + stats.sentUnackedReliable + "	" + spool.BacklogBytes + "	" + sent + "	" + received);
                            timing.Flush();
                            if (policyRelay != null) policyRelay.Flush();
                            nextStatus = clock.Elapsed.TotalSeconds + 0.5;
                        }
                        Thread.Sleep(2);
                    }
                }
                Require(sent > 0 && received > 0 && assembling == null, "empty/incomplete relay run");
                report["status"] = "PASS";
            }
            catch (Exception e) { report["status"] = "FAIL"; report["error"] = e.Message; report["errorType"] = e.GetType().Name; }
            finally
            {
                sentHash.TransformFinalBlock(new byte[0], 0, 0); receiveHash.TransformFinalBlock(new byte[0], 0, 0);
                report["sentSha256"] = Hex(sentHash.Hash); report["receivedSha256"] = Hex(receiveHash.Hash);
                sentHash.Dispose(); receiveHash.Dispose();
                if (policyRelay != null) report["policyTransport"] = policyRelay.Summary();
                report["inputCount"] = inputCount; report["sent"] = sent; report["received"] = received;
                report["sentBytes"] = sentBytes; report["receivedBytes"] = receivedBytes;
                report["pausedDrops"] = pausedDrops; report["wouldBlocks"] = wouldBlocks;
                report["peerVerified"] = verified; report["stopSent"] = stopSent; report["remoteStop"] = remoteStop;
                try
                {
                    if (transport != null)
                    {
                        transport.CloseAll(DisconnectReason.LocalClose);
                        EgmNetMessageCounters c = new EgmNetMessageCounters(); c.structSize = (uint)Marshal.SizeOf(typeof(EgmNetMessageCounters));
                        int code = bridge.Exports.EgmNet_GetMessageCounters(ref c);
                        report["resources"] = c;
                        clean = code == 0 && c.liveConnections == 0 && c.livePollGroups == 0 && c.liveListenSockets == 0 && c.liveBuffers == 0
                            && c.doubleFreeDetected == 0 && c.foreignFreeCallbacks == 0 && c.messagesReceived == c.messagesReleasedAfterReceive
                            && c.messagesAllocated == c.messagesHandedToRuntime + c.messagesReleasedByBridge
                            && transport.BridgeErrors == 0 && transport.OwnershipMismatches == 0 && transport.EventsDropped == 0;
                        transport.Dispose();
                    }
                    if (context != 0)
                    {
                        clean = bridge.CloseContext(context) == 0 && clean;
                        EgmNetContextStatus s = new EgmNetContextStatus(); s.structSize = (uint)Marshal.SizeOf(typeof(EgmNetContextStatus));
                        clean = bridge.Exports.EgmNet_GetContextStatus(ref s) == 0 && s.contextOpen == 0 && s.registeredSinks == 0 && s.queueDepth == 0 && s.droppedEvents == 0 && clean;
                        report["contextAfterClose"] = s;
                    }
                }
                catch (Exception e) { clean = false; report["cleanupError"] = e.Message; }
                try { if (policyRelay != null) policyRelay.Dispose(); } catch { clean = false; }
                try { if (bridge != null) bridge.Dispose(); } catch { clean = false; }
                try { if (runtime != null) runtime.Dispose(); } catch { clean = false; }
                report["cleanupOk"] = clean; if (!clean) report["status"] = "FAIL";
                report["elapsedSeconds"] = clock.Elapsed.TotalSeconds;
                Snapshot(Path.Combine(o.ipc, "result.json"), report);
            }
            Console.WriteLine("STEAM_GAME_RELAY " + report["status"]);
            return (string)report["status"] == "PASS" ? 0 : 1;
        }
    }
}
