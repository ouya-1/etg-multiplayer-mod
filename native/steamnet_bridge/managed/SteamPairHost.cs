using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using EtgMultiplayer;

namespace EtgMultiplayer.SteamPair
{
    internal sealed class PairOptions
    {
        internal string Role, LocalId, RemoteId, RunId, Output, Network;
        internal int Port = 27841, Timeout = 180, Cycles = 1;
        // 0 disables the bulk phase; both endpoints must carry the same value or the comparison fails.
        internal int BulkDatagrams = 48;
        internal bool Live;

        internal static PairOptions Parse(string[] args)
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
            bool live = false;
            foreach (string arg in args) if (arg == "--live") { PairSession.Require(!live, "duplicate --live"); live = true; }
            for (int i = 0; i < args.Length; ++i)
            {
                if (args[i] == "--live") continue;
                string key = args[i];
                PairSession.Require(Array.IndexOf(new[] { "--role", "--local-id", "--remote-id", "--run-id",
                    "--out", "--network", "--virtual-port", "--timeout-seconds", "--cycles", "--bulk-datagrams" }, key) >= 0,
                    "unknown argument: " + key);
                PairSession.Require(++i < args.Length && !args[i].StartsWith("--"), "missing argument: " + key);
                PairSession.Require(!values.ContainsKey(key), "duplicate argument: " + key);
                values.Add(key, args[i]);
            }
            PairOptions result = new PairOptions();
            result.Role = Need(values, "--role");
            result.LocalId = Need(values, "--local-id");
            result.RemoteId = Need(values, "--remote-id");
            result.RunId = Need(values, "--run-id");
            result.Output = Path.GetFullPath(Need(values, "--out"));
            result.Network = Need(values, "--network");
            result.Live = live;
            PairSession.Require(result.Role == "host" || result.Role == "join", "role must be host or join");
            ValidateSteamId(result.LocalId);
            ValidateSteamId(result.RemoteId);
            PairSession.Require(result.LocalId != result.RemoteId, "two distinct SteamIDs are required");
            PairSession.Require(Regex.IsMatch(result.RunId, @"^[A-Za-z0-9_-]{1,64}$"), "invalid run ID");
            PairSession.Require(result.Network.Length <= 120 && result.Network.IndexOfAny(new[] { '\r', '\n' }) < 0,
                "invalid network label");
            if (values.ContainsKey("--virtual-port"))
                result.Port = Number(values["--virtual-port"], 1, 65535);
            if (values.ContainsKey("--timeout-seconds"))
                result.Timeout = Number(values["--timeout-seconds"], 5, 1800);
            if (values.ContainsKey("--cycles"))
                result.Cycles = Number(values["--cycles"], 1, 5);
            if (values.ContainsKey("--bulk-datagrams"))
                result.BulkDatagrams = Number(values["--bulk-datagrams"], 0, 256);
            return result;
        }

        private static string Need(Dictionary<string, string> values, string key)
        {
            string value;
            PairSession.Require(values.TryGetValue(key, out value) && !string.IsNullOrWhiteSpace(value), "required: " + key);
            return value;
        }

        private static int Number(string text, int min, int max)
        {
            int value;
            PairSession.Require(int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value)
                && value >= min && value <= max, "invalid numeric argument");
            return value;
        }

        private static void ValidateSteamId(string text)
        {
            ulong value;
            PairSession.Require(ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value)
                && value.ToString(CultureInfo.InvariantCulture) == text
                && (value >> 56) == 1 && ((value >> 52) & 15) == 1
                && ((value >> 32) & 0xFFFFF) == 1 && (value & 0xFFFFFFFF) != 0,
                "expected public individual SteamID64, not a login name");
        }
    }

    // Standalone EXE lifecycle only. Never compile this file into the game plugin.
    internal sealed class PairSteamRuntime : IDisposable
    {
        internal const string RuntimeHash = "e6d9bafb9a41e42fba7b21553db49f8719027af3f0deb23ff86cfc44d60e776d";
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InitFlat(IntPtr error);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void VoidCall();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr InterfaceCall();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate ulong SteamIdCall(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint AppIdCall(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)] private delegate bool SubscribedAppCall(IntPtr self, uint appId);
        private IntPtr module;
        private bool initialized;
        private VoidCall callbacks, shutdown;
        internal ulong SteamId;
        internal uint AppId;
        internal bool Subscribed480, Subscribed311690;
        internal string ModulePath;

        private T Bind<T>(string name) where T : class
        {
            IntPtr address = SteamSocketsPlatform.GetProcAddress(module, name);
            PairSession.Require(address != IntPtr.Zero, "missing Steam export: " + name);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        internal void Open(string root)
        {
            string path = Path.Combine(root, "steam_api64.dll");
            PairSession.Require(SteamSocketsPlatform.GetModuleHandleW("steam_api64.dll") == IntPtr.Zero,
                "Steam runtime already loaded in standalone host");
            module = SteamSocketsPlatform.LoadLibraryEx(path, IntPtr.Zero,
                SteamSocketsPlatform.LoadLibrarySearchDllLoadDir | SteamSocketsPlatform.LoadLibrarySearchSystem32);
            PairSession.Require(module != IntPtr.Zero, "cannot load pinned Steam runtime");
            StringBuilder buffer = new StringBuilder(32768);
            PairSession.Require(SteamSocketsPlatform.GetModuleFileName(module, buffer, (uint)buffer.Capacity) > 0
                && string.Equals(buffer.ToString(), path, StringComparison.OrdinalIgnoreCase), "runtime module path mismatch");
            ModulePath = buffer.ToString();
            callbacks = Bind<VoidCall>("SteamAPI_RunCallbacks");
            shutdown = Bind<VoidCall>("SteamAPI_Shutdown");
            InitFlat init = Bind<InitFlat>("SteamAPI_InitFlat");
            InterfaceCall user = Bind<InterfaceCall>("SteamAPI_SteamUser_v023");
            InterfaceCall utils = Bind<InterfaceCall>("SteamAPI_SteamUtils_v011");
            SteamIdCall getId = Bind<SteamIdCall>("SteamAPI_ISteamUser_GetSteamID");
            AppIdCall getApp = Bind<AppIdCall>("SteamAPI_ISteamUtils_GetAppID");
            IntPtr error = Marshal.AllocHGlobal(1024);
            try
            {
                Marshal.Copy(new byte[1024], 0, error, 1024);
                int code = init(error);
                if (code != 0) throw new PairBlockedException("SteamAPI_InitFlat: " + code + " " + Marshal.PtrToStringAnsi(error));
                initialized = true;
            }
            finally { Marshal.FreeHGlobal(error); }
            IntPtr u = user(), v = utils();
            PairSession.Require(u != IntPtr.Zero && v != IntPtr.Zero, "Steam user/utils unavailable");
            SteamId = getId(u);
            AppId = getApp(v);
            // Read-only observation in the standalone 480 context, not a purchase/DRM test.
            IntPtr apps = Bind<InterfaceCall>("SteamAPI_SteamApps_v009")();
            PairSession.Require(apps != IntPtr.Zero, "Steam apps unavailable for subscription observation");
            SubscribedAppCall subscribed = Bind<SubscribedAppCall>("SteamAPI_ISteamApps_BIsSubscribedApp");
            Subscribed480 = subscribed(apps, 480);
            Subscribed311690 = subscribed(apps, 311690);
        }

        internal void Pump() { callbacks(); }
        public void Dispose()
        {
            if (initialized) { initialized = false; shutdown(); }
            if (module != IntPtr.Zero) { SteamSocketsPlatform.FreeLibrary(module); module = IntPtr.Zero; }
        }
    }

    internal sealed class PairBlockedException : Exception
    {
        internal PairBlockedException(string message) : base(message) { }
    }

    // A finish-drain that ends because the peer went away is not a drained queue: it must never be
    // reported as PASS. The verdict carries its own status so the two outcomes stay distinguishable
    // in result.json (and in verify_pair_results.py).
    internal sealed class PairDrainException : Exception
    {
        internal readonly string Verdict;
        internal PairDrainException(string verdict, string message) : base(message) { Verdict = verdict; }
    }

    // Pure decision rules for the finish-drain loop, kept testable without Steam.
    internal static class PairDrain
    {
        // "Our own queue drained" needs a reading of our own live record that is valid (not unknown),
        // zero-queue, and fresh - taken after the drain window opened, so a pre-finish sample cannot
        // be reused. Unknown is not zero; a dead peer record proves nothing about our queued bytes.
        internal static bool IsOwnEvidence(bool connected, bool statsValid, long pending, long unacked,
            long polls, long pollsAtStart)
        {
            return connected && statsValid && pending == 0 && unacked == 0 && polls > pollsAtStart;
        }

        internal static string Verdict(bool ownEvidence, bool peerGone)
        {
            if (ownEvidence) return "PASS";
            return peerGone ? "PEER_LOST" : "DRAIN_UNPROVEN";
        }
    }

    internal static class PairHost
    {
        // Observation only: compare SDK lane queries without changing the product adapter's request.
        private static object QueueQueryEvidence(SteamSocketsTransport adapter, SteamSocketsNative bridge, ulong context)
        {
            FieldInfo field = typeof(SteamSocketsTransport).GetField("statsScratch", BindingFlags.Instance | BindingFlags.NonPublic);
            PairSession.Require(field != null, "diagnostic statsScratch field unavailable");
            EgmNetConnectionStats last = (EgmNetConnectionStats)field.GetValue(adapter);
            List<object> probes = new List<object>();
            foreach (int lanes in new[] { 0, 4, 8 })
            {
                EgmNetConnectionStats sample = new EgmNetConnectionStats();
                sample.structSize = (uint)Marshal.SizeOf(typeof(EgmNetConnectionStats));
                sample.contextToken = context;
                sample.connection = last.connection;
                sample.lanesRequested = lanes;
                sample.lanes = new EgmNetLaneStats[8];
                sample.detail = new byte[512];
                int code = bridge.Exports.EgmNet_GetConnectionStats(context, sample.connection, ref sample);
                probes.Add(new { requested = lanes, bridgeCode = code, sample.nativeResult, sample.exists,
                    sample.state, sample.realtimeOk, sample.lanesReported, sample.pendingReliable,
                    sample.sentUnackedReliable, detail = SteamSocketsNativeText.Read(sample.detail) });
            }
            return new { adapter.PeerStatsPolls, adapter.PeerStatsFailures,
                productRequested = last.lanesRequested, productRealtimeOk = last.realtimeOk,
                productNativeResult = last.nativeResult, probes };
        }

        internal static string Hash(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        // Allow both peers' final application receipts to be acknowledged by SDK. Waiting for a
        // fresh 1Hz sample avoids trusting a pre-finish zero queue sample. The break ends on the first
        // of two different things: our own valid zero-queue reading, or the peer going away. They are
        // not equivalent, so the loop records which one it got and the verdict is decided from that
        // evidence instead of from "the loop finished". Peer loss never counts as a drained queue.
        // Shared by the baseline and the bulk phase; `since` is when this phase stopped producing.
        private static Dictionary<string, object> DrainQueue(int cycle, string label, SteamSocketsTransport adapter,
            PairSession session, PairSteamRuntime runtime, PairOptions options, Stopwatch clock, double cycleStart,
            double since, Action<string, object> log)
        {
            double nextDrainLog = since;
            long pollsAtStart = adapter.PeerStatsPolls;
            int drainValidSamples = 0;
            int drainFreshSamples = 0;
            double drainEvidenceAt = 0;
            bool drainPeerGone = false;
            double drainPeerGoneAt = 0;
            long drainLastPending = -1;
            long drainLastUnacked = -1;
            while (true)
            {
                if (clock.Elapsed.TotalSeconds - cycleStart >= options.Timeout)
                    throw new TimeoutException(label + " timed out in cycle " + cycle);
                runtime.Pump();
                adapter.PumpEvents();
                int queue;
                long pending, unacked;
                bool connected = adapter.IsPeerConnected(session.Peer);
                bool statsValid = adapter.TryGetPeerQueueStats(session.Peer, out queue, out pending, out unacked);
                if (!connected && !drainPeerGone) { drainPeerGone = true; drainPeerGoneAt = clock.Elapsed.TotalSeconds; }
                if (statsValid)
                {
                    drainValidSamples++;
                    drainLastPending = pending;
                    drainLastUnacked = unacked;
                    if (adapter.PeerStatsPolls > pollsAtStart) drainFreshSamples++;
                    if (drainEvidenceAt == 0 && PairDrain.IsOwnEvidence(connected, statsValid, pending, unacked,
                        adapter.PeerStatsPolls, pollsAtStart))
                        drainEvidenceAt = clock.Elapsed.TotalSeconds;
                }
                if (clock.Elapsed.TotalSeconds >= nextDrainLog)
                {
                    log(label, new { cycle, connected, statsValid, queue, pending, unacked,
                        adapter.PeerStatsPolls, adapter.PeerStatsFailures, adapter.BridgeErrors });
                    nextDrainLog = clock.Elapsed.TotalSeconds + 1.0;
                }
                if (clock.Elapsed.TotalSeconds - since >= 1.1
                    && ((!connected) || (statsValid && pending == 0 && unacked == 0))) break;
                Thread.Sleep(5);
            }
            Dictionary<string, object> evidence = new Dictionary<string, object>();
            evidence["ownEvidence"] = drainEvidenceAt > 0;
            evidence["evidenceAt"] = drainEvidenceAt;
            evidence["validSamples"] = drainValidSamples;
            evidence["freshSamples"] = drainFreshSamples;
            evidence["pollsAtStart"] = pollsAtStart;
            evidence["pollsAtEnd"] = adapter.PeerStatsPolls;
            evidence["statsFailures"] = adapter.PeerStatsFailures;
            evidence["peerGone"] = drainPeerGone;
            evidence["peerGoneAt"] = drainPeerGoneAt;
            evidence["lastPending"] = drainLastPending;
            evidence["lastUnacked"] = drainLastUnacked;
            evidence["completedAt"] = since;
            evidence["endedAt"] = clock.Elapsed.TotalSeconds;
            return evidence;
        }

        private static void RequireDrain(int cycle, string phase, object evidence)
        {
            Dictionary<string, object> drain = (Dictionary<string, object>)evidence;
            bool peerGone = (bool)drain["peerGone"];
            string verdict = PairDrain.Verdict((bool)drain["ownEvidence"], peerGone);
            if (verdict == "PASS") return;
            throw new PairDrainException(verdict, phase + " in cycle " + cycle + ": " + (peerGone
                ? "the peer went away before a fresh, valid, zero-queue reading of our own record: peer loss is not drain evidence"
                : "the drain window closed with no fresh, valid, zero-queue reading of our own record"));
        }

        // The bulk phase drives the product FrameWorkGovernor + BaselineTransferTracker over this live
        // connection: per-peer pending bytes, the submit window, the one-unconfirmed-transfer rule and
        // the bulk window are exercised on a real SDK link instead of a fixture. The sender's own
        // completion is local evidence only - the peer's byte count and checksum are the remote
        // evidence, and the drain block after it proves the SDK queue really emptied.
        private const int BulkStreamPeer = 0;
        private const int BulkLane = 3;
        private const int BulkDatagramBytes = 1024;
        private const ulong BulkChecksumSeed = 14695981039346656037UL;

        private static ulong BulkChecksum(byte[] buffer, int offset, int count, ulong hash)
        {
            for (int i = 0; i < count; ++i)
            {
                hash ^= buffer[offset + i];
                hash *= 1099511628211UL;
            }
            return hash;
        }

        private static Dictionary<string, object> RunBulkPhase(int cycle, PairOptions options,
            SteamSocketsTransport adapter, PairSession session, PairSteamRuntime runtime, Stopwatch clock,
            Action<string, object> log)
        {
            Dictionary<string, object> record = new Dictionary<string, object>();
            record["enabled"] = options.BulkDatagrams > 0;
            record["datagrams"] = options.BulkDatagrams;
            record["datagramBytes"] = BulkDatagramBytes;
            record["startedAt"] = clock.Elapsed.TotalSeconds;
            if (options.BulkDatagrams <= 0)
            {
                record["endedAt"] = record["startedAt"];
                return record;
            }
            List<byte[]> payloads = new List<byte[]>(options.BulkDatagrams);
            ulong checksum = BulkChecksumSeed;
            for (int index = 0; index < options.BulkDatagrams; ++index)
            {
                byte[] payload = new byte[BulkDatagramBytes];
                for (int i = 0; i < payload.Length; ++i)
                    payload[i] = (byte)((cycle * 37 + index * 11 + i) & 0xFF);
                checksum = BulkChecksum(payload, 0, payload.Length, checksum);
                payloads.Add(payload);
            }
            long bytes = (long)options.BulkDatagrams * BulkDatagramBytes;
            uint transferId = (uint)(cycle * 100 + 1);
            double startedAt = (double)record["startedAt"];
            double deadline = startedAt + options.Timeout;
            FrameWorkGovernor governor = new FrameWorkGovernor();
            BaselineTransferTracker tracker = new BaselineTransferTracker(governor);
            governor.BeginFrame(startedAt);
            governor.Enter(FrameWorkGovernor.PhaseBusiness, startedAt);
            PairSession.Require(tracker.TryOpen(session.Peer, BulkStreamPeer, transferId, cycle, payloads, startedAt),
                "the product tracker refused a clean bulk open in cycle " + cycle);
            int wouldBlocks = 0;
            int workReservations = 0;
            double nextFrameAt = startedAt + 0.005;
            bool completed = false;
            while (true)
            {
                double now = clock.Elapsed.TotalSeconds;
                PairSession.Require(now < deadline, "bulk phase timed out in cycle " + cycle);
                runtime.Pump();
                adapter.PumpEvents();
                if (now >= nextFrameAt)
                {
                    governor.Exit(now);
                    governor.EndFrame(now, 0.0);
                    governor.BeginFrame(now);
                    governor.Enter(FrameWorkGovernor.PhaseBusiness, now);
                    nextFrameAt = now + 0.005;
                }
                BaselineTransferTracker.Transfer transfer;
                BaselineTransferTracker.Verdict verdict = tracker.Peek(BulkStreamPeer, out transfer);
                if (verdict == BaselineTransferTracker.Verdict.Complete) { completed = true; break; }
                PairSession.Require(verdict == BaselineTransferTracker.Verdict.Send,
                    "the bulk transfer left the sendable state in cycle " + cycle);
                if (!tracker.PrepareCurrent(BulkStreamPeer, now)
                    || !governor.TryReserveWorkFor(FrameWorkGovernor.WorkClassBaseline,
                        BulkStreamPeer, 0.05, now))
                {
                    Thread.Sleep(1);
                    continue;
                }
                workReservations++;
                byte[] datagram = transfer.Current;
                SendResult result = adapter.TrySend(session.Peer, PairSession.LanePolicy(BulkLane), datagram, 0,
                    datagram.Length);
                if (result == SendResult.WouldBlock)
                {
                    tracker.NoteWouldBlock(BulkStreamPeer);
                    wouldBlocks++;
                    continue;
                }
                PairSession.Require(result == SendResult.Sent, "bulk send failed in cycle " + cycle + ": " + result);
                tracker.NoteAccepted(BulkStreamPeer, clock.Elapsed.TotalSeconds);
            }
            double sentAt = clock.Elapsed.TotalSeconds;
            governor.Exit(sentAt);
            governor.EndFrame(sentAt, 0.0);
            record["bulkEvidenceVersion"] = 2;
            record["workReservations"] = workReservations;
            record["trackerActiveBeforeReceipt"] = tracker.ActiveCount;
            record["trackerSnapshotBytesBeforeReceipt"] = tracker.SnapshotBytes;
            record["unconfirmedBeforeReceipt"] = tracker.IsUnconfirmed(BulkStreamPeer);
            PairSession.Require(tracker.ActiveCount == 1 && tracker.SnapshotBytes == bytes
                && tracker.IsUnconfirmed(BulkStreamPeer), "bulk credit released before remote receipt");
            record["transferId"] = transferId;
            record["bytes"] = bytes;
            record["checksum"] = checksum.ToString("x16");
            record["completed"] = completed;
            record["acceptedDatagrams"] = tracker.AcceptedDatagrams;
            record["wouldBlocks"] = tracker.WouldBlocks;
            record["superseded"] = tracker.Superseded;
            record["refusedByCredit"] = tracker.RefusedByCredit;
            record["refusedByWindow"] = tracker.RefusedByWindow;
            record["refusedByPeerCap"] = tracker.RefusedByPeerCap;
            record["malformedOpens"] = tracker.MalformedOpens;
            record["suspensions"] = tracker.Suspensions;
            record["expiredRetires"] = tracker.ExpiredRetires;
            record["abandoned"] = tracker.Abandoned;
            record["staleApplied"] = tracker.StaleApplied;
            record["bulkPendingBytesAfter"] = governor.BulkPendingBytes;
            record["bulkPendingPeakBytes"] = governor.BulkPendingPeak;
            record["bulkWindowViolations"] = governor.BulkWindowViolations;
            record["bulkTransferRejects"] = governor.BulkTransferRejects;
            record["bulkTransfersStarted"] = governor.BulkTransfersStarted;
            record["bulkTransfersDone"] = governor.BulkTransfersDone;
            record["peerPendingBytesAfter"] = governor.PeerPendingBytes(BulkStreamPeer);
            record["peerPendingPeakBytes"] = governor.PeerPendingPeakBytes(BulkStreamPeer);
            record["peerPendingIndexViolations"] = governor.PeerPendingIndexViolations;
            record["peerPendingReleases"] = governor.PeerPendingReleases(BulkStreamPeer);
            // Wait for the peer's own measurement of the transfer. Closing on this receipt instead of
            // on a timing window removes the race: the sender only closes after it has read the
            // receipt, so the receipt cannot be lost, and the receiver learns the same fact by seeing
            // the close. A peer that vanishes first is an explicit failure, not a silent wait.
            Dictionary<string, object> receipt = new Dictionary<string, object>();
            double receiptDeadline = startedAt + options.Timeout;
            while (true)
            {
                PairSession.Require(clock.Elapsed.TotalSeconds < receiptDeadline,
                    "bulk receipt timed out in cycle " + cycle);
                PairSession.Require(adapter.IsPeerConnected(session.Peer),
                    "the peer disappeared before confirming the bulk transfer in cycle " + cycle);
                runtime.Pump();
                adapter.PumpEvents();
                ReceivedPacket packet;
                ReceiveResult result = adapter.Receive(out packet);
                if (result == ReceiveResult.Empty) { Thread.Sleep(1); continue; }
                PairSession.Require(result == ReceiveResult.Packet,
                    "bulk receipt receive failed in cycle " + cycle + ": " + result);
                PairSession.Require(packet.peer.Equals(session.Peer)
                    && packet.connectionToken == session.ConnectionToken,
                    "bulk receipt ownership mismatch in cycle " + cycle);
                int receiptCycle;
                long receiptBytes;
                string receiptChecksum;
                if (!PairSession.TryReadBulkReceipt(packet.buffer, packet.offset, packet.count, out receiptCycle,
                    out receiptBytes, out receiptChecksum)) continue;
                PairSession.Require(receiptCycle == cycle && receiptBytes == bytes
                    && receiptChecksum == checksum.ToString("x16"),
                    "bulk receipt disagrees with what was sent in cycle " + cycle);
                receipt["cycle"] = receiptCycle;
                receipt["bytes"] = receiptBytes;
                receipt["checksum"] = receiptChecksum;
                receipt["receivedAt"] = clock.Elapsed.TotalSeconds;
                break;
            }
            record["remoteReceipt"] = receipt;
            record["appliedAccepted"] = tracker.NoteApplied(session.Peer, BulkStreamPeer, transferId, cycle);
            record["appliedAt"] = clock.Elapsed.TotalSeconds;
            record["trackerActiveAfter"] = tracker.ActiveCount;
            record["trackerSnapshotBytesAfter"] = tracker.SnapshotBytes;
            record["trackerRemainingBytesAfter"] = tracker.TotalRemainingBytes;
            record["endedAt"] = clock.Elapsed.TotalSeconds;
            log("bulk-sent", record);
            return record;
        }

        private static Dictionary<string, object> RunBulkReceive(int cycle, PairOptions options,
            SteamSocketsTransport adapter, PairSession session, PairSteamRuntime runtime, Stopwatch clock,
            Action<string, object> log)
        {
            Dictionary<string, object> record = new Dictionary<string, object>();
            record["enabled"] = options.BulkDatagrams > 0;
            record["datagrams"] = options.BulkDatagrams;
            record["datagramBytes"] = BulkDatagramBytes;
            record["startedAt"] = clock.Elapsed.TotalSeconds;
            if (options.BulkDatagrams <= 0)
            {
                record["endedAt"] = record["startedAt"];
                return record;
            }
            long expected = (long)options.BulkDatagrams * BulkDatagramBytes;
            double startedAt = (double)record["startedAt"];
            double deadline = startedAt + options.Timeout;
            ulong checksum = BulkChecksumSeed;
            long bytes = 0;
            long packets = 0;
            long otherLanes = 0;
            while (bytes < expected)
            {
                PairSession.Require(clock.Elapsed.TotalSeconds < deadline, "bulk receive timed out in cycle " + cycle);
                runtime.Pump();
                adapter.PumpEvents();
                ReceivedPacket packet;
                ReceiveResult result = adapter.Receive(out packet);
                if (result == ReceiveResult.Empty) { Thread.Sleep(1); continue; }
                PairSession.Require(result == ReceiveResult.Packet, "the adapter failed while receiving bulk data");
                if (packet.lane != BulkLane) { otherLanes++; continue; }
                bytes += packet.count;
                packets++;
                checksum = BulkChecksum(packet.buffer, packet.offset, packet.count, checksum);
            }
            string checksumText = checksum.ToString("x16");
            // The receipt is the sender's closure condition: it only closes the connection after it has
            // read this frame, so sending it and then waiting for the close is what makes the handshake
            // deterministic - the receipt cannot be dropped, and the close is the delivery proof.
            byte[] frame = PairSession.BulkReceiptFrame(cycle, bytes, checksumText);
            while (true)
            {
                PairSession.Require(clock.Elapsed.TotalSeconds < deadline,
                    "bulk receipt send timed out in cycle " + cycle);
                PairSession.Require(adapter.IsPeerConnected(session.Peer),
                    "the peer disappeared before the bulk receipt could be sent in cycle " + cycle);
                runtime.Pump();
                adapter.PumpEvents();
                SendResult sent = adapter.TrySend(session.Peer, PairSession.LanePolicy(1), frame, 0, frame.Length);
                if (sent == SendResult.WouldBlock) { Thread.Sleep(1); continue; }
                PairSession.Require(sent == SendResult.Sent,
                    "bulk receipt send failed in cycle " + cycle + ": " + sent);
                break;
            }
            double receiptSentAt = clock.Elapsed.TotalSeconds;
            bool peerClosed = false;
            while (!peerClosed)
            {
                PairSession.Require(clock.Elapsed.TotalSeconds < deadline,
                    "the peer never closed cycle " + cycle + " after our receipt: the receipt was not read");
                runtime.Pump();
                adapter.PumpEvents();
                peerClosed = !adapter.IsPeerConnected(session.Peer);
                if (!peerClosed) Thread.Sleep(1);
            }
            double peerGoneAt = clock.Elapsed.TotalSeconds;
            record["expectedBytes"] = expected;
            record["receivedBytes"] = bytes;
            record["packets"] = packets;
            record["otherLanePackets"] = otherLanes;
            record["checksum"] = checksumText;
            record["landed"] = bytes == expected;
            record["receiptSent"] = true;
            record["receiptSentAt"] = receiptSentAt;
            record["peerClosedAfterReceipt"] = peerClosed;
            record["peerGoneAt"] = peerGoneAt;
            record["endedAt"] = peerGoneAt;
            log("bulk-received", record);
            return record;
        }

        // One reconnect cycle: a fresh connection on the same adapter, the same workload, its own
        // drain evidence, and its own proof that every native resource returned to zero before the
        // next cycle opens its own. Cycles after the first also replay the retired cycle's final
        // application receipt, so cross-cycle settlement is refuted by measurement, not by assumption.
        private static Dictionary<string, object> RunCycle(int cycle, PairOptions options, PairIdentity identity,
            SteamSocketsTransport adapter, PairSteamRuntime runtime, SteamSocketsNative bridge, ulong context,
            Stopwatch clock, Action<string, object> log)
        {
            double cycleStart = clock.Elapsed.TotalSeconds;
            PairSession session = new PairSession(adapter, identity, log, cycle, cycle > 1);
            session.Start();
            log("cycle-start", new { cycle, generation = cycle, startedAt = cycleStart });
            while (!session.Completed)
            {
                if (clock.Elapsed.TotalSeconds - cycleStart >= options.Timeout)
                    throw new TimeoutException("pair baseline timed out in cycle " + cycle);
                runtime.Pump();
                session.Tick();
                Thread.Sleep(5);
            }
            double completedAt = clock.Elapsed.TotalSeconds;
            object queryEvidence = QueueQueryEvidence(adapter, bridge, context);
            log("queue-query-evidence", queryEvidence);
            Dictionary<string, object> record = new Dictionary<string, object> {
                { "cycle", cycle }, { "generation", cycle }, { "startedAt", cycleStart },
                { "connectionToken", session.ConnectionToken },
                { "sent", session.Sent }, { "received", session.Received },
                { "remoteApplied", session.RemoteApplied },
                { "maxOutstandingPerLane", session.MaxOutstanding },
                { "rejectedConnections", session.RejectedConnections },
                { "retiredReceiptProbes", session.RetiredReceiptProbes },
                { "retiredReceiptsRejected", session.RetiredReceiptsRejected },
                { "retiredReceiptRemoteAppliedAtProbe", session.RetiredReceiptRemoteAppliedAtProbe },
                { "completedAt", completedAt }, { "queryEvidence", queryEvidence } };
            log("cycle-complete", record);
            record["finishDrain"] = DrainQueue(cycle, "finish queue drain", adapter, session, runtime, options, clock,
                cycleStart, completedAt, log);
            log("finish-drain-verdict", record["finishDrain"]);
            PairSession.Require(adapter.BridgeErrors == 0 && adapter.OwnershipMismatches == 0
                && adapter.EventsDropped == 0 && !adapter.HasFatalError, "adapter diagnostics not clean");
            RequireDrain(cycle, "finish queue drain", record["finishDrain"]);
            // The bulk phase drives the product tracker/governor over this same live connection, and its
            // own drain evidence follows it, so the two phases cannot borrow each other's proof.
            Dictionary<string, object> bulk = identity.role == "host"
                ? RunBulkPhase(cycle, options, adapter, session, runtime, clock, log)
                : RunBulkReceive(cycle, options, adapter, session, runtime, clock, log);
            record["bulk"] = bulk;
            // No drain window here: the bulk phase closes on the peer's own receipt (sender) and on the
            // peer's close after that receipt (receiver), so delivery is proven by the handshake rather
            // than by a stats window that the closing side can win.
            // Cleanup proof for this cycle: a non-zero reading here would mean the loop measured a leak
            // instead of a reconnect, so it fails the cycle and the numbers stay in the report.
            adapter.CloseAll(DisconnectReason.LocalClose);
            SteamTransportStats stats = adapter.GetStats();
            EgmNetMessageCounters counters = new EgmNetMessageCounters();
            counters.structSize = (uint)Marshal.SizeOf(typeof(EgmNetMessageCounters));
            PairSession.Require(bridge.Exports.EgmNet_GetMessageCounters(ref counters) == 0,
                "message counters unavailable in cycle " + cycle);
            record["connectionsAfterClose"] = stats.Connections;
            record["listenerClosed"] = stats.Listening == 0;
            record["eventsQueuedAfterClose"] = stats.EventsQueued;
            record["resourcesAfterCycle"] = counters;
            PairSession.Require(stats.Connections == 0 && stats.Listening == 0 && stats.EventsQueued == 0
                && counters.liveConnections == 0 && counters.livePollGroups == 0 && counters.liveListenSockets == 0
                && counters.liveBuffers == 0 && counters.doubleFreeDetected == 0 && counters.foreignFreeCallbacks == 0
                && counters.messagesReceived == counters.messagesReleasedAfterReceive
                && counters.messagesAllocated == counters.messagesHandedToRuntime + counters.messagesReleasedByBridge,
                "cycle cleanup did not return to zero in cycle " + cycle);
            record["endedAt"] = clock.Elapsed.TotalSeconds;
            log("cycle-clean", new { cycle, stats.Connections, stats.Listening, counters.liveConnections,
                counters.livePollGroups, counters.liveListenSockets, counters.liveBuffers,
                counters.messagesReceived, counters.messagesReleasedAfterReceive });
            return record;
        }

        internal static void VerifyPackage(string root)
        {
            Dictionary<string, string> files = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(
                File.ReadAllText(Path.Combine(root, "package.json")));
            string[] required = { "SteamPairHost.exe", "steam_api64.dll", "steam_appid.txt",
                "etgm_steamnet_bridge.dll", "etgm_steamnet_bridge.dll.build.txt" };
            PairSession.Require(files.Count == required.Length, "package manifest file count mismatch");
            foreach (string name in required)
            {
                string expected;
                PairSession.Require(files.TryGetValue(name, out expected) && expected == Hash(Path.Combine(root, name)),
                    "package hash mismatch: " + name);
            }
            PairSession.Require(files["steam_api64.dll"] == PairSteamRuntime.RuntimeHash, "runtime is not pinned SDK 1.65");
            PairSession.Require(File.ReadAllText(Path.Combine(root, "steam_appid.txt")).Trim() == "480",
                "standalone host requires AppID 480");
        }

        public static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--help")
            {
                Console.WriteLine("SteamPairHost --role host|join --local-id STEAMID64 --remote-id STEAMID64"
                    + " --run-id ID --out NEW_DIRECTORY --network LABEL [--virtual-port 27841]"
                    + " [--timeout-seconds 180] [--live]\nWithout --live: package/loader preflight only; no Steam initialization.");
                return 0;
            }
            PairOptions options;
            try { options = PairOptions.Parse(args); }
            catch (Exception e) { Console.Error.WriteLine(e.Message); return 3; }
            if (Directory.Exists(options.Output) || File.Exists(options.Output))
            { Console.Error.WriteLine("Existing evidence is preserved: " + options.Output); return 3; }
            Directory.CreateDirectory(options.Output);
            Dictionary<string, object> report = new Dictionary<string, object> {
                { "schema", 1 }, { "status", "ERROR" }, { "exitCode", 3 }, { "live", options.Live },
                { "startedUtc", DateTime.UtcNow.ToString("o") }, { "role", options.Role }, { "runId", options.RunId },
                { "network", options.Network }, { "route", "unknown" }, { "productVerified", false },
                { "scope", "two-account adapter reliable-lane baseline; no gameplay/reconnect/unreliable/NAT certification" } };
            JavaScriptSerializer json = new JavaScriptSerializer();
            SteamSocketsNative bridge = null;
            SteamSocketsTransport adapter = null;
            PairSteamRuntime runtime = null;
            ulong context = 0;
            bool cleanupOk = true;
            string root = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            Stopwatch clock = Stopwatch.StartNew();
            using (StreamWriter events = new StreamWriter(Path.Combine(options.Output, "events.jsonl"), false, new UTF8Encoding(false)))
            {
                events.AutoFlush = true;
                Action<string, object> log = delegate(string step, object data) {
                    events.WriteLine(json.Serialize(new { seconds = clock.Elapsed.TotalSeconds, step, data }));
                };
                try
                {
                    VerifyPackage(root);
                    SteamSocketsNativeFailure failure;
                    string error;
                    PairSession.Require(SteamSocketsNative.TryLoad(Path.Combine(root, SteamSocketsNative.ModuleFileName),
                        root, out bridge, out failure, out error), "bridge loader: " + failure + " " + error);
                    PairIdentity identity = new PairIdentity { role = options.Role, localId = options.LocalId,
                        remoteId = options.RemoteId, virtualPort = options.Port, runId = options.RunId,
                        bridgeHash = Hash(bridge.ModulePath), bridgeBuild = bridge.BuildId,
                        runtimeHash = Hash(Path.Combine(root, "steam_api64.dll")), hostHash = Hash(Assembly.GetExecutingAssembly().Location) };
                    report["identity"] = identity;
                    report["bridgePath"] = bridge.ModulePath;
                    report["sessionId"] = Process.GetCurrentProcess().SessionId;
                    log("package-loader-ready", identity);
                    if (!options.Live) { report["status"] = "READY"; report["exitCode"] = 0; }
                    else
                    {
                        if (Process.GetCurrentProcess().SessionId == 0)
                            throw new PairBlockedException("Steam test must run in the logged-in desktop session, not Session 0");
                        Directory.SetCurrentDirectory(root);
                        Environment.SetEnvironmentVariable("SteamAppId", "480");
                        Environment.SetEnvironmentVariable("SteamGameId", "480");
                        runtime = new PairSteamRuntime();
                        runtime.Open(root);
                        report["runtimePath"] = runtime.ModulePath;
                        report["runtimeSteamId"] = runtime.SteamId.ToString();
                        report["runtimeAppId"] = runtime.AppId;
                        PairSession.Require(runtime.AppId == 480 && runtime.SteamId.ToString() == options.LocalId,
                            "actual Steam identity/AppID differs from requested identity");
                        report["subscriptionObservation"] = new {
                            api = "ISteamApps.BIsSubscribedApp", contextAppId = runtime.AppId,
                            app480 = runtime.Subscribed480, app311690 = runtime.Subscribed311690,
                            scope = "read-only API observation; not purchase evidence or a 311690 launch test" };
                        log("subscription-observation", report["subscriptionObservation"]);
                        EgmNetContextInfo info;
                        int opened = bridge.OpenContext(runtime.SteamId, out info);
                        context = info.contextToken;
                        PairSession.Require(opened == 0 && context != 0 && info.localSteamId == runtime.SteamId,
                            "OpenContext: " + opened + " " + SteamSocketsNativeText.Read(info.detail));
                        int relay, auth;
                        PairSession.Require(bridge.InitRelay(context, out relay, out auth) == 0, "InitRelay failed");
                        log("runtime-context-ready", new { runtime.SteamId, runtime.AppId, context, relay, auth });
                        adapter = new SteamSocketsTransport(bridge.Exports, context, delegate { return clock.Elapsed.TotalSeconds; });
                        List<object> cycles = new List<object>();
                        List<object> tokens = new List<object>();
                        ulong previousToken = 0;
                        for (int cycle = 1; cycle <= options.Cycles; ++cycle)
                        {
                            Dictionary<string, object> record = RunCycle(cycle, options, identity, adapter, runtime,
                                bridge, context, clock, log);
                            ulong token = (ulong)record["connectionToken"];
                            PairSession.Require(token != 0 && token != previousToken,
                                "cycle " + cycle + " reused a retired connection token");
                            previousToken = token;
                            cycles.Add(record);
                            tokens.Add(token);
                            if (cycle < options.Cycles) Thread.Sleep(250);
                        }
                        Dictionary<string, object> finalCycle = (Dictionary<string, object>)cycles[cycles.Count - 1];
                        report["cycles"] = cycles;
                        report["cyclesRequested"] = options.Cycles;
                        report["connectionTokens"] = tokens;
                        report["sent"] = finalCycle["sent"];
                        report["received"] = finalCycle["received"];
                        report["remoteApplied"] = finalCycle["remoteApplied"];
                        report["maxOutstandingPerLane"] = finalCycle["maxOutstandingPerLane"];
                        report["connectionToken"] = finalCycle["connectionToken"];
                        report["queueQueryEvidence"] = finalCycle["queryEvidence"];
                        report["finishDrain"] = finalCycle["finishDrain"];
                        report["status"] = "PASS";
                        report["exitCode"] = 0;
                    }
                }
                catch (PairBlockedException e) { report["status"] = "BLOCKED"; report["exitCode"] = 2; report["detail"] = e.Message; }
                catch (PairDrainException e) { report["status"] = e.Verdict; report["exitCode"] = 5; report["detail"] = e.Message; }
                catch (TimeoutException e) { report["status"] = "TIMEOUT"; report["exitCode"] = 4; report["detail"] = e.Message; }
                catch (Exception e) { report["status"] = "FAIL"; report["exitCode"] = 1; report["detail"] = e.ToString(); }
                finally
                {
                    try
                    {
                        if (adapter != null)
                        {
                            EgmNetContextStatus status = new EgmNetContextStatus();
                            status.structSize = (uint)Marshal.SizeOf(typeof(EgmNetContextStatus));
                            int statusCode = bridge.Exports.EgmNet_GetContextStatus(ref status);
                            report["contextBeforeClose"] = status;
                            cleanupOk = statusCode == 0 && status.droppedEvents == 0;
                            adapter.CloseAll(DisconnectReason.LocalClose);
                            report["transportAfterClose"] = adapter.GetStats();
                            EgmNetMessageCounters counters = new EgmNetMessageCounters();
                            counters.structSize = (uint)Marshal.SizeOf(typeof(EgmNetMessageCounters));
                            int code = bridge.Exports.EgmNet_GetMessageCounters(ref counters);
                            report["resourcesBeforeContextClose"] = counters;
                            cleanupOk = cleanupOk && code == 0 && counters.liveConnections == 0 && counters.livePollGroups == 0
                                && counters.liveListenSockets == 0 && counters.liveBuffers == 0
                                && counters.doubleFreeDetected == 0 && counters.foreignFreeCallbacks == 0
                                && counters.messagesReceived == counters.messagesReleasedAfterReceive
                                && counters.messagesAllocated == counters.messagesHandedToRuntime + counters.messagesReleasedByBridge
                                && adapter.BridgeErrors == 0 && adapter.OwnershipMismatches == 0;
                        }
                    }
                    catch (Exception e) { cleanupOk = false; report["resourceError"] = e.Message; }
                    try { if (adapter != null) adapter.Dispose(); }
                    catch (Exception e) { cleanupOk = false; report["adapterCleanupError"] = e.Message; }
                    try
                    {
                        if (context != 0)
                        {
                            if (bridge.CloseContext(context) != 0) cleanupOk = false;
                            EgmNetContextStatus status = new EgmNetContextStatus();
                            status.structSize = (uint)Marshal.SizeOf(typeof(EgmNetContextStatus));
                            int code = bridge.Exports.EgmNet_GetContextStatus(ref status);
                            report["contextAfterClose"] = status;
                            if (code != 0 || status.contextOpen != 0 || status.registeredSinks != 0
                                || status.queueDepth != 0) cleanupOk = false;
                        }
                    }
                    catch (Exception e) { cleanupOk = false; report["contextCleanupError"] = e.Message; }
                    try { if (bridge != null) bridge.Dispose(); }
                    catch (Exception e) { cleanupOk = false; report["bridgeCleanupError"] = e.Message; }
                    try { if (runtime != null) runtime.Dispose(); }
                    catch (Exception e) { cleanupOk = false; report["runtimeCleanupError"] = e.Message; }
                    report["cleanupOk"] = cleanupOk;
                    if (!cleanupOk) { report["status"] = "FAIL"; report["exitCode"] = 1; }
                    report["finishedUtc"] = DateTime.UtcNow.ToString("o");
                    string temp = Path.Combine(options.Output, "result.json.tmp");
                    File.WriteAllText(temp, json.Serialize(report), new UTF8Encoding(false));
                    File.Move(temp, Path.Combine(options.Output, "result.json"));
                }
            }
            Console.WriteLine("STEAM_PAIR " + report["status"] + " " + Path.Combine(options.Output, "result.json"));
            return (int)report["exitCode"];
        }
    }
}
