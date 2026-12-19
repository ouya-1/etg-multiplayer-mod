using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using EtgMultiplayer;
using EtgMultiplayer.SteamSocketsTests;

namespace EtgMultiplayer.SteamPair
{
    internal static class PairTests
    {
        private const string A = "76561198000000001", B = "76561198000000002";
        private static int passed, failed;
        private static void Check(bool value, string message) { PairSession.Require(value, message); }
        private static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new Exception("negative control was accepted");
        }
        private static void Case(string name, Action action)
        {
            try { action(); passed++; Console.WriteLine("PASS " + name); }
            catch (Exception e) { failed++; Console.WriteLine("FAIL " + name + ": " + e); }
        }
        private static PairIdentity Identity(bool host)
        {
            return new PairIdentity { role = host ? "host" : "join", localId = host ? A : B, remoteId = host ? B : A,
                runId = "offline-only", bridgeHash = new string('a', 64), runtimeHash = new string('b', 64),
                hostHash = new string('c', 64), bridgeBuild = 1, virtualPort = 27841 };
        }
        private static string[] Options()
        {
            return new[] { "--role", "host", "--local-id", A, "--remote-id", B, "--run-id", "offline",
                "--out", Path.Combine(Path.GetTempPath(), "etgm-pair-test"), "--network", "offline-fake" };
        }

        private sealed class Duo : IDisposable
        {
            internal readonly FakeBridge Left = new FakeBridge(), Right = new FakeBridge();
            internal readonly SteamSocketsTransport LT, RT;
            internal PairSession L, R;
            internal FakeBridge.Conn LC, RC;
            private int lsent, rsent;
            internal bool DropReceipts, Corrupt, WrongLane, ReverseLanes;
            private double time;
            internal Duo()
            {
                LT = new SteamSocketsTransport(Left.Exports, FakeBridge.Token, delegate { return time; });
                RT = new SteamSocketsTransport(Right.Exports, FakeBridge.Token, delegate { return time; });
                Connect();
            }
            // Starts a fresh pair of sessions on the same adapters: the reconnect / next-cycle path.
            internal void Connect(int generation = 1, bool probe = false)
            {
                L = new PairSession(LT, Identity(true), delegate { }, generation, probe);
                R = new PairSession(RT, Identity(false), delegate { }, generation, probe);
                L.Start();
                R.Start();
                LC = Left.OfferIncoming(Left.LastListener(), ulong.Parse(B));
                L.Tick();
                RC = Right.LastConnection();
                Left.MakeConnected(LC);
                Right.MakeConnected(RC);
            }
            internal void Route(FakeBridge source, FakeBridge target, FakeBridge.Conn conn, ref int index)
            {
                List<FakeBridge.Sent> batch = new List<FakeBridge.Sent>();
                while (index < source.SentCount) batch.Add(source.SentAt(index++));
                // FakeBridge records all attempts, including SDK-rejected ones.
                // The script outcome is constant during each test tick.
                if (source.Script_Send != FakeBridge.SendOutcome.Queued) return;
                // Change ordering only between lanes; preserve each reliable lane's order.
                for (int n = 0; n < (ReverseLanes ? 4 : 1); ++n)
                    foreach (FakeBridge.Sent sent in batch)
                    {
                        if (ReverseLanes && sent.Lane != 3 - n) continue;
                        if (DropReceipts && sent.Data[0] == 3) continue;
                        byte[] bytes = (byte[])sent.Data.Clone();
                        if (Corrupt && bytes[0] == 2) bytes[bytes.Length - 1] ^= 1;
                        target.PushMessage(target.LastPollGroup(), conn.Handle, bytes,
                            WrongLane && bytes[0] == 2 ? (sent.Lane + 1) % 4 : sent.Lane, sent.Flags);
                    }
            }
            internal void Tick()
            {
                time += 0.01;
                L.Tick();
                R.Tick();
                Route(Left, Right, RC, ref lsent);
                Route(Right, Left, LC, ref rsent);
            }
            internal void Run()
            {
                for (int i = 0; i < 3000 && !(L.Completed && R.Completed); ++i) Tick();
                Check(L.Completed && R.Completed, "did not finish");
            }
            public void Dispose() { LT.Dispose(); RT.Dispose(); }
        }

        public static int Main()
        {
            Case("drain-target-realtime-failure-and-other-peer", delegate { QueueStatsFreshnessTests.Run(0); });
            Case("drain-target-missing-stats-and-other-peer", delegate { QueueStatsFreshnessTests.Run(1); });
            Case("drain-target-export-failure-and-other-peer", delegate { QueueStatsFreshnessTests.Run(2); });
            Case("drain-target-actual-host-loop", QueueStatsFreshnessTests.RunHostDrain);
            Case("options-preflight-default", delegate {
                PairOptions o = PairOptions.Parse(Options());
                Check(!o.Live && o.Port == 27841 && o.Timeout == 180, "unsafe default");
            });
            Case("options-same-account", delegate {
                string[] args = Options(); args[5] = A; Reject(delegate { PairOptions.Parse(args); });
            });
            Case("options-login-not-steamid", delegate {
                string[] args = Options(); args[5] = "login-name"; Reject(delegate { PairOptions.Parse(args); });
            });
            Case("options-range-and-unknown", delegate {
                List<string> args = new List<string>(Options()); args.AddRange(new[] { "--virtual-port", "65536" });
                Reject(delegate { PairOptions.Parse(args.ToArray()); });
                args = new List<string>(Options()); args.AddRange(new[] { "--password", "never-accepted" });
                Reject(delegate { PairOptions.Parse(args.ToArray()); });
            });
            Case("options-cycles-range", delegate {
                Check(PairOptions.Parse(Options()).Cycles == 1, "the default is not the single-cycle run");
                List<string> args = new List<string>(Options()); args.AddRange(new[] { "--cycles", "5" });
                Check(PairOptions.Parse(args.ToArray()).Cycles == 5, "a legal cycle count was refused");
                args = new List<string>(Options()); args.AddRange(new[] { "--cycles", "0" });
                Reject(delegate { PairOptions.Parse(args.ToArray()); });
                args = new List<string>(Options()); args.AddRange(new[] { "--cycles", "6" });
                Reject(delegate { PairOptions.Parse(args.ToArray()); });
                args = new List<string>(Options()); args.AddRange(new[] { "--cycles", "many" });
                Reject(delegate { PairOptions.Parse(args.ToArray()); });
            });
            Case("handshake-mismatch-matrix", delegate {
                Action<PairIdentity>[] mutations = {
                    delegate(PairIdentity p) { p.schema++; }, delegate(PairIdentity p) { p.appId = 311690; },
                    delegate(PairIdentity p) { p.abi++; }, delegate(PairIdentity p) { p.wireRevision++; },
                    delegate(PairIdentity p) { p.bridgeBuild++; }, delegate(PairIdentity p) { p.bridgeHash = "bad"; },
                    delegate(PairIdentity p) { p.runtimeHash = "bad"; }, delegate(PairIdentity p) { p.hostHash = "bad"; },
                    delegate(PairIdentity p) { p.runId = "old-run"; }, delegate(PairIdentity p) { p.virtualPort++; },
                    delegate(PairIdentity p) { p.localId = A; }, delegate(PairIdentity p) { p.remoteId = B; },
                    delegate(PairIdentity p) { p.role = "host"; }
                };
                Identity(true).Match(Identity(false));
                foreach (Action<PairIdentity> mutation in mutations)
                {
                    PairIdentity other = Identity(false); mutation(other);
                    Reject(delegate { Identity(true).Match(other); });
                }
            });
            Case("handshake-missing-field-rejected", delegate {
                JavaScriptSerializer json = new JavaScriptSerializer();
                Dictionary<string, object> fields = json.Deserialize<Dictionary<string, object>>(json.Serialize(Identity(false)));
                foreach (string key in new List<string>(fields.Keys))
                {
                    object original = fields[key];
                    fields.Remove(key);
                    byte[] hello = Encoding.UTF8.GetBytes("\u0001" + json.Serialize(fields));
                    Reject(delegate { PairIdentity.Decode(hello); });
                    fields.Add(key, original);
                }
            });
            Case("product-adapter-two-way-baseline", delegate {
                using (Duo duo = new Duo())
                {
                    duo.Run();
                    for (int lane = 0; lane < 4; ++lane)
                    {
                        Check(duo.L.Sent[lane] == PairSession.Totals[lane]
                            && duo.R.Received[lane] == PairSession.Totals[lane]
                            && duo.L.RemoteApplied[lane] == PairSession.Totals[lane], "lane ledger mismatch");
                    }
                    Check(duo.L.MaxOutstanding <= PairSession.Window && duo.R.MaxOutstanding <= PairSession.Window,
                        "window exceeded");
                    Check(duo.Left.LastLaneCount == 4 && duo.Right.LastLaneCount == 4, "product did not configure lanes");
                    Check(duo.LT.SendsNotConnected == 1 && duo.RT.SendsNotConnected == 1, "early-send checks missing");
                    duo.LT.CloseAll(DisconnectReason.LocalClose);
                    duo.RT.CloseAll(DisconnectReason.LocalClose);
                    Check(duo.Left.ListenerCount == 0 && duo.Left.PollGroupCount == 0
                        && duo.Right.PollGroupCount == 0, "cleanup leaked");
                }
            });
            Case("cross-lane-reordering", delegate { using (Duo d = new Duo()) { d.ReverseLanes = true; d.Run(); } });
            Case("corruption-rejected", delegate {
                using (Duo d = new Duo()) { d.Corrupt = true; Reject(delegate { d.Run(); }); }
            });
            Case("wrong-lane-rejected", delegate {
                using (Duo d = new Duo()) { d.WrongLane = true; Reject(delegate { d.Run(); }); }
            });
            Case("applied-is-not-sdk-queued", delegate {
                using (Duo d = new Duo())
                {
                    d.DropReceipts = true;
                    for (int i = 0; i < 150; ++i) d.Tick();
                    Check(!d.L.Completed && !d.R.Completed && d.L.Sent[3] == PairSession.Window
                        && d.L.RemoteApplied[3] == 0, "SDK queued confused with application receipt");
                }
            });
            Case("wouldblock-retries-without-losing-sequence", delegate {
                using (Duo d = new Duo())
                {
                    d.Left.Script_Send = FakeBridge.SendOutcome.LimitExceeded;
                    for (int i = 0; i < 20; ++i) d.Tick();
                    Check(d.L.Sent[3] == 0 && !d.L.Completed, "backpressure advanced the ledger");
                    d.Left.Script_Send = FakeBridge.SendOutcome.Queued;
                    d.Run();
                    Check(d.LT.SendsWouldBlock > 0 && d.L.RemoteApplied[3] == 384, "retry coverage missing");
                }
            });
            Case("premature-applied-rejected", delegate {
                using (Duo d = new Duo())
                {
                    for (int i = 0; i < 4; ++i) d.Tick();
                    d.Left.PushMessage(d.Left.LastPollGroup(), d.LC.Handle, new byte[] { 3, 3, 127, 0, 0, 0 }, 1, 9);
                    Reject(delegate { d.Tick(); });
                }
            });
            Case("unauthorized-and-duplicate-rejected", delegate {
                using (Duo d = new Duo())
                {
                    FakeBridge.Conn stranger = d.Left.OfferIncoming(d.Left.LastListener(), 76561198000000003UL);
                    FakeBridge.Conn duplicate = d.Left.OfferIncoming(d.Left.LastListener(), ulong.Parse(B));
                    d.Tick();
                    Check(stranger.CloseCalls == 1 && duplicate.CloseCalls == 1 && d.L.RejectedConnections == 2,
                        "unwanted connection accepted");
                    d.Run();
                }
            });
            Case("disconnect-before-completion-fails", delegate {
                using (Duo d = new Duo())
                {
                    d.Tick();
                    d.Left.MakeClosedByPeer(d.LC, 1000, "test disconnect");
                    Reject(delegate { d.Tick(); });
                }
            });
            Case("retired-peer-cannot-complete", delegate {
                using (Duo d = new Duo())
                {
                    for (int i = 0; i < 4; ++i) d.Tick();
                    d.Left.VanishConnection(d.LC.Handle);
                    Reject(delegate { d.Tick(); });
                    Check(!d.L.Completed, "retired peer completed");
                }
            });
            Case("finish-drain-requires-own-evidence", delegate {
                // The only drain evidence is a fresh, valid, zero-queue reading of our own live record.
                Check(PairDrain.IsOwnEvidence(true, true, 0, 0), "a fresh zero reading was refused");
                Check(!PairDrain.IsOwnEvidence(true, false, 0, 0), "stale or unknown stats were treated as zero");
                Check(!PairDrain.IsOwnEvidence(true, true, 1, 0), "queued bytes did not block the evidence");
                Check(!PairDrain.IsOwnEvidence(true, true, 0, 4096), "unacked bytes did not block the evidence");
                Check(!PairDrain.IsOwnEvidence(false, true, 0, 0), "a dead peer record produced evidence");
                Check(PairDrain.Verdict(true, false) == "PASS", "own evidence must pass");
                Check(PairDrain.Verdict(true, true) == "PASS", "evidence taken before the peer left must pass");
                // The host-收尾 blind spot: the peer (host) dying used to end the drain loop as PASS.
                Check(PairDrain.Verdict(false, true) == "PEER_LOST", "peer loss alone was reported as pass");
                Check(PairDrain.Verdict(false, false) == "DRAIN_UNPROVEN", "an unproven drain was reported as pass");
                try { throw new PairDrainException(PairDrain.Verdict(false, true), "peer loss is not drain evidence"); }
                catch (PairDrainException e)
                {
                    Check(e.Verdict == "PEER_LOST" && e.Message.IndexOf("not drain evidence") >= 0,
                        "the drain failure lost its status/detail");
                }
            });
            Case("reconnect-cycle-uses-a-fresh-token", delegate {
                using (Duo d = new Duo())
                {
                    d.Run();
                    ulong firstHostToken = d.L.ConnectionToken, firstJoinToken = d.R.ConnectionToken;
                    uint retired = d.LC.Handle;
                    Check(firstHostToken != 0 && firstJoinToken != 0, "the first cycle had no connection token");
                    d.LT.CloseAll(DisconnectReason.LocalClose);
                    d.RT.CloseAll(DisconnectReason.LocalClose);
                    Check(d.Left.ListenerCount == 0 && d.Left.PollGroupCount == 0
                        && d.Right.ListenerCount == 0 && d.Right.PollGroupCount == 0, "the first cycle leaked native objects");
                    d.Connect();
                    Check(d.L.Sent[3] == 0 && d.L.Received[3] == 0 && d.L.RemoteApplied[3] == 0,
                        "the new cycle inherited the retired cycle's ledger");
                    for (int i = 0; i < 40 && (d.L.ConnectionToken == 0 || d.R.ConnectionToken == 0); ++i) d.Tick();
                    Check(d.L.ConnectionToken != 0 && d.R.ConnectionToken != 0,
                        "the reconnect cycle never observed a connection token");
                    Check(d.L.ConnectionToken != firstHostToken,
                        "the host reused a retired connection token");
                    Check(d.R.ConnectionToken != firstJoinToken,
                        "the join reused a retired connection token");
                    // Anything the runtime still holds for the retired handle must not reach the new cycle.
                    // Injected mid-cycle: a completed session stops pumping, so the refusal has to be
                    // observed while the live cycle is still receiving.
                    long refusedBefore = d.LT.ReceiveRefused;
                    long stateBefore = d.L.Received[0];
                    d.Left.PushMessage(d.Left.LastPollGroup(), retired, new byte[] { 2, 0, 0, 0, 0, 0 }, 0, 9);
                    // Whether the refused slot surfaces as Rejected here depends on batching (a batch that
                    // also carries live data still yields a Packet); the refusal itself is what matters.
                    try { d.Tick(); }
                    catch (InvalidDataException) { }
                    Check(d.LT.ReceiveRefused > refusedBefore, "the adapter did not refuse the retired handle");
                    Check(d.L.Received[0] == stateBefore, "a retired handle delivered workload data to the new cycle");
                    // A refused stale packet must not poison the next cycle either.
                    d.LT.CloseAll(DisconnectReason.LocalClose);
                    d.RT.CloseAll(DisconnectReason.LocalClose);
                    d.Connect();
                    d.Run();
                    Check(d.L.RemoteApplied[3] == PairSession.Totals[3] && d.R.RemoteApplied[3] == PairSession.Totals[3],
                        "the cycle after a refused packet did not complete the workload");
                }
            });
            Case("retired-cycle-receipts-cannot-settle-the-new-cycle", delegate {
                using (Duo d = new Duo())
                {
                    d.Run();
                    d.LT.CloseAll(DisconnectReason.LocalClose);
                    d.RT.CloseAll(DisconnectReason.LocalClose);
                    d.Connect();
                    for (int i = 0; i < 40 && !(d.L.PeerVerified && d.R.PeerVerified); ++i) d.Tick();
                    Check(d.L.PeerVerified && d.R.PeerVerified, "the new cycle did not complete the handshake");
                    Check(d.L.RemoteApplied[3] == 0, "the new cycle started with settled receipts");
                    // The retired cycle's last receipt (lane 3, sequence 384) replayed verbatim on the live connection.
                    d.Left.PushMessage(d.Left.LastPollGroup(), d.LC.Handle,
                        new byte[] { 3, 3, 0x80, 0x01, 0x00, 0x00 }, 1, 9);
                    Reject(delegate { d.Tick(); });
                }
            });
            Case("retired-receipt-probe-is-refused-and-unsettled", delegate {
                using (Duo d = new Duo())
                {
                    d.Run();
                    Check(d.L.RetiredReceiptProbes == 0 && d.L.RetiredReceiptsRejected == 0,
                        "the unarmed first cycle replayed a retired receipt");
                    d.LT.CloseAll(DisconnectReason.LocalClose);
                    d.RT.CloseAll(DisconnectReason.LocalClose);
                    d.Connect(2, true);
                    d.Run();
                    // Both ends replayed the retired cycle's final receipt once. It has to be refused, and
                    // refusing it must not move the new cycle's ledger: that is what makes the live cycle
                    // loop evidence instead of an assumption.
                    Check(d.L.RetiredReceiptProbes == 1 && d.R.RetiredReceiptProbes == 1,
                        "the armed cycle did not replay the retired receipt exactly once per end");
                    Check(d.L.RetiredReceiptsRejected == 1 && d.R.RetiredReceiptsRejected == 1,
                        "a replayed retired receipt was not counted as refused");
                    Check(d.L.RetiredReceiptRemoteAppliedAtProbe == 0 && d.R.RetiredReceiptRemoteAppliedAtProbe == 0,
                        "the ledger had already moved when the retired receipt was refused");
                    Check(d.L.RemoteApplied[3] == PairSession.Totals[3] && d.R.RemoteApplied[3] == PairSession.Totals[3]
                        && d.L.Sent[3] == PairSession.Totals[3] && d.R.Sent[3] == PairSession.Totals[3],
                        "the armed cycle did not complete the workload");
                }
            });
            Case("looped-cycles-stay-clean", delegate {
                using (Duo d = new Duo())
                {
                    for (int cycle = 0; cycle < 3; ++cycle)
                    {
                        if (cycle > 0) d.Connect();
                        d.Run();
                        Check(d.L.RemoteApplied[3] == PairSession.Totals[3]
                            && d.R.RemoteApplied[3] == PairSession.Totals[3], "a cycle did not complete the workload");
                        d.LT.CloseAll(DisconnectReason.LocalClose);
                        d.RT.CloseAll(DisconnectReason.LocalClose);
                        Check(d.Left.ListenerCount == 0 && d.Left.PollGroupCount == 0
                            && d.Right.ListenerCount == 0 && d.Right.PollGroupCount == 0, "a cycle leaked native objects");
                    }
                    d.Connect();
                    d.Run();
                    Check(d.L.RemoteApplied[3] == PairSession.Totals[3], "the cycle after cleanup did not complete");
                }
            });
            Console.WriteLine("STEAM_PAIR_OFFLINE passed=" + passed + " failed=" + failed
                + " realSteam=false realNetwork=false");
            return failed == 0 ? 0 : 1;
        }
    }
}
