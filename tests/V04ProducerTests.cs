using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // ---------------------------------------------------------------------------------------------
    // V04 - goop baseline outbox producer disposition matrix.
    //
    // Every method under test is extracted verbatim from src/ by tests/test_v04_producers.ps1:
    //   src/EtgMultiplayerGoopBaseline.cs : TickGoopBaselineOutbox
    //   src/EtgMultiplayerWorld.cs        : TrySendWorldPacketToPeer, WrapWorldPacket
    //   src/EtgMultiplayerMod.cs          : SendTo, TrySendTo, InnerTypeOf, ChannelIdOf
    //   src/EtgMultiplayerWorld.cs        : MsgWorldEnvelope, WorldEnvelopeSize
    //   src/EtgMultiplayerGoopWire.cs     : MsgGoopChunk
    // and compiled against the real src/EtgMultiplayerBaselineTransfer.cs (BaselineTransferTracker),
    // src/EtgMultiplayerWorkScheduler.cs (FrameWorkGovernor), src/EtgMultiplayerTransport.cs
    // (SendResult / ITransport / TransportSendPolicy), src/EtgMultiplayerTransportPolicy.cs and
    // src/EtgMultiplayerProtocol.cs (WireProtocol / EnvelopeCodec).
    //
    // This file only supplies the service objects those methods talk to: a scripted transport, the
    // governor, the tracker, the clock and the wire-session fields. `WrapWithScope` is the single
    // plumbing stand-in; the bytes it mints still come from the product's own EnvelopeCodec.Write.
    // ---------------------------------------------------------------------------------------------

    internal static partial class Time
    {
        internal static float realtimeSinceStartup;
    }

    public partial class EtgMultiplayerPlugin
    {
        // ---- session / world-envelope fields the extracted WrapWorldPacket reads ----
        private bool hosting;
        private bool sessionStarted;
        private uint sessionEpoch;
        private Guid wireSessionId = Guid.Empty;
        private int myFloor;
        private int hostFloorCounter;
        private bool IsClient;
        private long worldPacketsDroppedNoSession;

        // ---- goop baseline outbox state (names and types as in src/EtgMultiplayerGoopBaseline.cs) ----
        private BaselineTransferTracker baselineTransfers;
        private int goopBaselineNextStream;
        private long goopBaselineOutboxDropped;
        private long goopBaselineOutboxDeferred;
        private long goopBaselineOutboxBytes;
        private long goopBaselineOutboxPeak;
        private long goopBaselineOutboxDrains;
        private long goopBaselineTransfersSuspended;
        private long goopBaselineFloorBarrier;
        private long goopBaselinePartsSent;

        private System.Diagnostics.Stopwatch profileClock = System.Diagnostics.Stopwatch.StartNew();

        private double ProfileSeconds(long ticks)
        {
            return (double)ticks / System.Diagnostics.Stopwatch.Frequency;
        }

        private BaselineTransferTracker BaselineTransfers()
        {
            if (baselineTransfers == null) baselineTransfers = new BaselineTransferTracker(workGovernor);
            return baselineTransfers;
        }

        // The real one (src/EtgMultiplayerWorld.cs:442-446) is
        //   EnsureWireSession(); return EnvelopeCodec.Write(inner, scope, floor, sessionEpoch,
        //                                                     wireSessionId, LocalOriginBinding());
        // `EnsureWireSession` / `LocalOriginBinding` live in src/EtgMultiplayerIdentity.cs and need the
        // participant/incarnation plumbing this fixture has no session for, so only the origin-binding
        // id is pinned to 0. The envelope itself is the real codec, and nothing on the outbox path
        // reads the binding back.
        private byte[] WrapWithScope(byte[] inner, ushort floor, byte scope)
        {
            return EnvelopeCodec.Write(inner, scope, floor, sessionEpoch, wireSessionId, 0u);
        }

        // -----------------------------------------------------------------------------------------
        // Scripted transport: the injection point for the four SendResult dispositions.
        // -----------------------------------------------------------------------------------------
        internal sealed class OutboxTransport : ITransport
        {
            internal SendResult Next = SendResult.Sent;
            internal readonly Dictionary<int, SendResult> Fixed = new Dictionary<int, SendResult>();
            internal readonly Dictionary<int, List<SendResult>> Scripted = new Dictionary<int, List<SendResult>>();
            private readonly Dictionary<int, int> scriptCursor = new Dictionary<int, int>();
            internal int SendCalls;
            internal readonly List<PeerHandle> Targets = new List<PeerHandle>();
            internal readonly List<TransportSendPolicy> Policies = new List<TransportSendPolicy>();
            internal readonly List<byte[]> Sent = new List<byte[]>();

            public TransportState State { get { return TransportState.Connected; } }
            public int MaxDatagramBytes { get { return WireProtocol.DatagramBudget; } }

            public ReceiveResult Receive(out ReceivedPacket packet)
            {
                packet = null;
                return ReceiveResult.Empty;
            }

            public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer,
                int offset, int count)
            {
                SendCalls++;
                Targets.Add(peer);
                Policies.Add(policy);
                byte[] copy = new byte[count];
                Array.Copy(buffer, offset, copy, 0, count);
                Sent.Add(copy);
                List<SendResult> script;
                if (Scripted.TryGetValue(peer.id, out script))
                {
                    int at;
                    if (!scriptCursor.TryGetValue(peer.id, out at)) at = 0;
                    if (at < script.Count)
                    {
                        scriptCursor[peer.id] = at + 1;
                        return script[at];
                    }
                }
                SendResult fixedResult;
                if (Fixed.TryGetValue(peer.id, out fixedResult)) return fixedResult;
                return Next;
            }

            public void Close(PeerHandle peer, DisconnectReason reason) { }
            public void Dispose() { }

            internal int SendsTo(int peerId)
            {
                int total = 0;
                for (int i = 0; i < Targets.Count; i++) if (Targets[i].id == peerId) total++;
                return total;
            }
        }

        internal sealed class OutboxPeer
        {
            internal int Slot;
            internal PeerHandle Handle;
            internal uint TransferId;
        }

        // ---- fixture bookkeeping ----
        internal static int V04Checks;
        internal static int V04Failures;
        internal static int V04Findings;
        internal static bool V04Smoke;
        private OutboxTransport v04Transport;
        private FrameWorkGovernor v04Governor;

        internal static void V04Check(bool ok, string message)
        {
            V04Checks++;
            if (ok) return;
            V04Failures++;
            Console.WriteLine("V04 FAIL " + message);
        }

        internal static void V04Record(string line) { Console.WriteLine(line); }

        internal static void V04Finding(string line)
        {
            V04Findings++;
            Console.WriteLine("FINDING " + line);
        }

        internal void V04Reset()
        {
            v04Transport = new OutboxTransport();
            v04Governor = new FrameWorkGovernor();
            activeTransport = v04Transport;
            workGovernor = v04Governor;
            baselineTransfers = null;
            hosting = true;
            sessionStarted = true;
            sessionEpoch = 7u;
            wireSessionId = new Guid("11111111-2222-3333-4444-555555555555");
            myFloor = 3;
            hostFloorCounter = 3;
            IsClient = false;
            worldPacketsDroppedNoSession = 0;
            goopBaselineNextStream = 0;
            goopBaselineOutboxDropped = 0;
            goopBaselineOutboxDeferred = 0;
            goopBaselineOutboxBytes = 0;
            goopBaselineOutboxPeak = 0;
            goopBaselineOutboxDrains = 0;
            goopBaselineTransfersSuspended = 0;
            goopBaselineFloorBarrier = 0;
            goopBaselinePartsSent = 0;
            Time.realtimeSinceStartup = 0f;
        }

        // One product outbox tick. `TickGoopBaselineOutbox` has no clock parameter - it reads
        // `Time.realtimeSinceStartup` - and the product converts that fixture clock to
        // MILLISECONDS (`Time.realtimeSinceStartup * 1000.0`) for every governor/stream API.
        // The frame therefore opens and closes on the SAME millisecond instant as the stream
        // registration, while the tracker/transfer APIs called from this fixture stay in
        // seconds and keep receiving nowSeconds unchanged.
        internal int V04Tick(double nowSeconds)
        {
            Time.realtimeSinceStartup = (float)nowSeconds;
            double nowMs = nowSeconds * 1000.0;
            workGovernor.BeginFrame(nowMs);
            int before = v04Transport.SendCalls;
            TickGoopBaselineOutbox();
            workGovernor.EndFrame(nowMs, 16.0);
            return v04Transport.SendCalls - before;
        }

        internal static List<byte[]> V04Datagrams(int count, int size)
        {
            List<byte[]> datagrams = new List<byte[]>(count);
            for (int i = 0; i < count; i++)
            {
                byte[] datagram = new byte[size];
                for (int j = 0; j < size; j++) datagram[j] = (byte)((i * 37 + j) % 251);
                datagram[4] = MsgGoopChunk;
                datagrams.Add(datagram);
            }
            return datagrams;
        }

        internal OutboxPeer V04AddPeer(int slot, uint transferId, List<byte[]> datagrams, double nowSeconds)
        {
            OutboxPeer peer = new OutboxPeer();
            peer.Slot = slot;
            peer.Handle = BoundaryPeer(100 + slot);
            peer.TransferId = transferId;
            if (!BaselineTransfers().TryOpen(peer.Handle, slot, transferId, myFloor, datagrams, nowSeconds))
                throw new Exception("V04 fixture: TryOpen refused slot " + slot);
            return peer;
        }

        // The envelope is the real 36B v18 header followed by the fragment, so this also proves the
        // bytes handed to the transport are the cursor's fragment and nothing else.
        internal static bool V04ServesDatagram(byte[] envelope, byte[] datagram)
        {
            if (envelope == null || datagram == null) return false;
            if (envelope.Length != WireProtocol.EnvelopeSize + datagram.Length) return false;
            for (int i = 0; i < datagram.Length; i++)
                if (envelope[WireProtocol.EnvelopeSize + i] != datagram[i]) return false;
            return true;
        }

        // =============================================================================================
        // P01 - a single peer that would block does not advance its cursor, and does next round.
        // =============================================================================================
        internal void V04CaseP01()
        {
            V04Reset();
            List<byte[]> datagrams = V04Datagrams(3, 300);
            OutboxPeer peer = V04AddPeer(1, 4001u, datagrams, 100.0);
            v04Transport.Fixed[peer.Handle.id] = SendResult.WouldBlock;

            int wouldBlockTick = V04Tick(100.0);
            BaselineTransferTracker tracker = baselineTransfers;
            BaselineTransferTracker.Transfer transfer;
            BaselineTransferTracker.Verdict verdict = tracker.Peek(peer.Slot, out transfer);
            V04Record("P01 wouldblock sends=" + wouldBlockTick + " cursor=" + transfer.cursor
                + " wouldBlocks=" + transfer.wouldBlocks + " outboxDeferred=" + goopBaselineOutboxDeferred
                + " partsSent=" + goopBaselinePartsSent + " remaining=" + tracker.TotalRemainingBytes
                + " peek=" + verdict + " activeCount=" + tracker.ActiveCount);
            V04Check(wouldBlockTick == 1, "P01 a would-blocking peer is attempted once and not busy-retried in the tick");
            V04Check(transfer.cursor == 0, "P01 would-block leaves the fragment at the cursor");
            V04Check(transfer.wouldBlocks == 1, "P01 the transfer books the would-block");
            V04Check(goopBaselineOutboxDeferred == 1, "P01 the deferral is counted");
            V04Check(goopBaselinePartsSent == 0, "P01 nothing is counted as sent");
            V04Check(verdict == BaselineTransferTracker.Verdict.Send, "P01 the fragment is still ready for the next round");
            V04Check(tracker.TotalRemainingBytes == 900, "P01 would-block loses no byte");

            v04Transport.Fixed.Remove(peer.Handle.id);
            int acceptedTick = V04Tick(101.0);
            tracker.Peek(peer.Slot, out transfer);
            V04Record("P01 next-round sends=" + acceptedTick + " cursor=" + transfer.cursor
                + " bytesAccepted=" + transfer.bytesAccepted + " partsSent=" + goopBaselinePartsSent
                + " remaining=" + tracker.TotalRemainingBytes + " completed=" + tracker.Completed);
            V04Check(acceptedTick == 3, "P01 the next round drains the whole three-fragment transfer");
            V04Check(transfer.cursor == acceptedTick, "P01 every accepted send advances the cursor by exactly one fragment");
            V04Check(transfer.bytesAccepted == 900 && transfer.bytesRemaining == 0,
                "P01 the accepted bytes add up to the snapshot");
            bool inOrder = true;
            for (int i = 0; i < datagrams.Count; i++)
                if (!V04ServesDatagram(v04Transport.Sent[wouldBlockTick + i], datagrams[i])) inOrder = false;
            V04Check(inOrder, "P01 the envelopes carry the source fragments in cursor order, framed by the real codec");
        }

        // =============================================================================================
        // P02 - Failed: the drop is counted, the peer is not revisited, and it is never "complete".
        // =============================================================================================
        internal void V04CaseP02()
        {
            V04Reset();
            List<byte[]> datagrams = V04Datagrams(4, 250);
            OutboxPeer peer = V04AddPeer(2, 4002u, datagrams, 100.0);
            v04Transport.Fixed[peer.Handle.id] = SendResult.Failed;

            int failedTick = V04Tick(100.0);
            BaselineTransferTracker tracker = baselineTransfers;
            BaselineTransferTracker.Transfer transfer;
            BaselineTransferTracker.Verdict verdict = tracker.Peek(peer.Slot, out transfer);
            V04Record("P02 failed sends=" + failedTick + " outboxDropped=" + goopBaselineOutboxDropped
                + " trackerAbandoned=" + tracker.Abandoned + " active=" + tracker.ActiveCount
                + " remaining=" + tracker.TotalRemainingBytes + " peek=" + verdict
                + " transferNull=" + (transfer == null) + " partsSent=" + goopBaselinePartsSent);
            V04Check(failedTick == 1, "P02 a failed peer is not revisited inside the same tick");
            V04Check(goopBaselineOutboxDropped == 1, "P02 the failure is booked as a drop");
            V04Check(tracker.Abandoned == 1, "P02 the tracker books the abandonment once");
            V04Check(verdict == BaselineTransferTracker.Verdict.Idle && transfer == null,
                "P02 the transfer is gone (Idle), not quietly flipped to Complete");
            V04Check(tracker.ActiveCount == 0, "P02 no active transfer remains");
            V04Check(goopBaselinePartsSent == 0, "P02 nothing is counted as sent");

            tracker.Expire(135.0);
            V04Record("P02 expire(+35s) completed=" + tracker.Completed + " expiredRetires=" + tracker.ExpiredRetires
                + " active=" + tracker.ActiveCount + " remaining=" + tracker.TotalRemainingBytes
                + " suspensions=" + tracker.Suspensions + " appliedReports=" + tracker.AppliedReports);
            V04Check(tracker.Completed == 0, "P02 an unconfirmed transfer is never counted as complete");
            V04Check(tracker.ExpiredRetires == 0, "P02 there is nothing left for the retire window to expire");

            V04Finding("P02 a transport Failed abandons the peer's whole baseline transfer: 1000B staged, 0B confirmed,"
                + " outboxDropped=1, trackerAbandoned=1, active=0, remaining=0, completed=0 (after Expire(+35s) too)."
                + " The outbox keeps no record of those 1000B beyond the drop counter, so the lost baseline can only"
                + " come back from the receiver's repair path - a transient transport failure is not retried here.");
        }

        // =============================================================================================
        // P03 - NotConnected suspends in place; recovery re-cuts and nothing is dropped.
        // =============================================================================================
        internal void V04CaseP03()
        {
            V04Reset();
            List<byte[]> datagrams = V04Datagrams(8, 250);
            OutboxPeer peer = V04AddPeer(1, 4003u, datagrams, 100.0);
            v04Transport.Scripted[peer.Handle.id] =
                new List<SendResult>(new SendResult[] { SendResult.Sent, SendResult.NotConnected });

            int suspendedTick = V04Tick(100.0);
            BaselineTransferTracker tracker = baselineTransfers;
            BaselineTransferTracker.Transfer transfer;
            BaselineTransferTracker.Verdict verdict = tracker.Peek(peer.Slot, out transfer);
            // One shared query instant for BOTH controls, in the governor's own
            // millisecond domain and inside its stream-staleness window:
            //   * V04Tick(100.0) reads the fixture clock as 100.0 s, so the
            //     product's registration site writes 100000 ms into the governor;
            //   * StreamLive requires now - streamLastSeenMs <= StreamStaleMs
            //     (= 2000.0 ms), otherwise StreamWaitMs returns 0;
            //   * so the query instant is 100000 + 500 ms: a healthy stream has
            //     accrued 500 ms of wait (> 0) while a suspended one must be 0.
            // A raw 110.0 (seconds) produced 110 - 100000 = -99890 ms, and a raw
            // 110000 ms landed 10000 ms after the stamp, i.e. outside the window.
            double controlNowMs = (100.0 * 1000.0) + 500.0;
            double waitAfterSuspend = v04Governor.StreamWaitMs(
                FrameWorkGovernor.WorkClassBaseline, peer.Slot, controlNowMs);
            V04Record("P03 suspend sends=" + suspendedTick + " cursor=" + transfer.cursor
                + " accepted=" + transfer.bytesAccepted + " remaining=" + transfer.bytesRemaining
                + " acceptedPlusRemaining=" + (transfer.bytesAccepted + transfer.bytesRemaining)
                + " snapshot=2000 peek=" + verdict + " suspensions=" + tracker.Suspensions
                + " outboxSuspended=" + goopBaselineTransfersSuspended
                + " stagedPending=" + transfer.stagedPendingBytes
                + " governorWaitMsAfterSuspend=" + waitAfterSuspend
                + " baselineGrants=" + v04Governor.StreamGrants(FrameWorkGovernor.WorkClassBaseline, peer.Slot));
            V04Check(suspendedTick == 2, "P03 one fragment is accepted before the connection reports NotConnected");
            V04Check(verdict == BaselineTransferTracker.Verdict.Suspended, "P03 the tracker reports the transfer suspended");
            V04Check(goopBaselineTransfersSuspended == 1, "P03 the suspension is counted");
            V04Check(transfer.bytesAccepted + transfer.bytesRemaining == 2000,
                "P03 accepted + remaining still equals the snapshot");
            V04Check(transfer.stagedPendingBytes == 0, "P03 NotConnected releases the staged pending bytes");
            V04Check(waitAfterSuspend == 0.0, "P03 the governor no longer waits on the suspended stream");

            // Control: the same shape on a healthy transport keeps its governor stream registered, so the
            // 0.0 above is the suspension and not a stream that was never there.
            EtgMultiplayerPlugin control = new EtgMultiplayerPlugin();
            control.V04Reset();
            OutboxPeer controlPeer = control.V04AddPeer(1, 4013u, V04Datagrams(32, 250), 100.0);
            control.V04Tick(100.0);
            // Same single millisecond instant as the suspension query above: the
            // control's stream was registered by V04Tick(100.0) at 100000 ms, and
            // controlNowMs keeps it inside the 2000 ms staleness window, so the
            // healthy stream must accrue 500 ms of wait.
            double controlWait = control.v04Governor.StreamWaitMs(
                FrameWorkGovernor.WorkClassBaseline, controlPeer.Slot, controlNowMs);
            V04Record("P03 control healthyStream governorWaitMs=" + controlWait
                + " baselineGrants=" + control.v04Governor.StreamGrants(
                    FrameWorkGovernor.WorkClassBaseline, controlPeer.Slot));
            V04Check(controlWait > 0.0, "P03 control: a healthy stream stays registered and accrues wait");

            V04Check(tracker.CanOpen(peer.Handle, peer.Slot, myFloor),
                "P03 a suspended transfer lets recovery re-cut the snapshot");
            bool reopened = tracker.TryOpen(peer.Handle, peer.Slot, peer.TransferId, myFloor, datagrams, 101.0);
            tracker.Peek(peer.Slot, out transfer);
            V04Record("P03 reopen ok=" + reopened + " cursor=" + transfer.cursor
                + " fragments=" + transfer.DatagramCount + " remaining=" + transfer.bytesRemaining
                + " superseded=" + tracker.Superseded);
            V04Check(reopened, "P03 the re-cut opens on the suspended slot");
            V04Check(transfer.DatagramCount == 8 && transfer.bytesRemaining == 2000,
                "P03 the re-cut carries the whole snapshot, no fragment dropped");

            int resumedTick = V04Tick(101.0);
            tracker.Peek(peer.Slot, out transfer);
            bool resumedInOrder = true;
            for (int i = 0; i < datagrams.Count; i++)
                if (!V04ServesDatagram(v04Transport.Sent[suspendedTick + i], datagrams[i])) resumedInOrder = false;
            V04Record("P03 resume sends=" + resumedTick + " fragments=" + transfer.DatagramCount
                + " completed=" + tracker.Completed + " active=" + tracker.ActiveCount
                + " remaining=" + tracker.TotalRemainingBytes + " partsSent=" + goopBaselinePartsSent
                + " inOrder=" + resumedInOrder);
            V04Check(resumedTick == 8, "P03 the resumed pass delivers every fragment");
            V04Check(resumedInOrder, "P03 the resumed pass delivers the snapshot fragments in cursor order");
            V04Check(tracker.Completed == 1, "P03 the re-cut transfer completes exactly once");
            V04Check(tracker.TotalRemainingBytes == 0, "P03 nothing is left to send after the resumed pass");
            // ActiveCount is byStreamPeer.Count, so a finished transfer stays counted until the receiver's
            // applied report lands (or Expire retires it). 1 here is the completed re-cut, not a leak.
            V04Check(tracker.ActiveCount == 1, "P03 the completed transfer stays tracked until the peer reports applied");
            bool applied = tracker.NoteApplied(peer.Handle, peer.Slot, peer.TransferId, myFloor);
            V04Record("P03 appliedReport ok=" + applied + " active=" + tracker.ActiveCount
                + " remaining=" + tracker.TotalRemainingBytes + " appliedReports=" + tracker.AppliedReports
                + " staleApplied=" + tracker.StaleApplied);
            V04Check(applied && tracker.ActiveCount == 0 && tracker.AppliedReports == 1,
                "P03 the peer's applied report retires the completed transfer");

            V04Finding("P03 the recovery re-cut restarts at cursor 0: the suspended attempt had accepted 250B of 2000B"
                + " (cursor=1), and the re-open delivered all 8 fragments / 2000B again - so 250B is retransmitted."
                + " No fragment is lost (inOrder=True, completed=1), but the resume is a fresh snapshot cut, not a"
                + " mid-stream continuation from the suspension point.");
        }

        // =============================================================================================
        // P04 - three stream peers, peer 0 permanently would-blocking: the fairness record.
        // =============================================================================================
        internal void V04CaseP04()
        {
            V04Reset();
            OutboxPeer[] peers = new OutboxPeer[3];
            for (int i = 0; i < 3; i++)
                peers[i] = V04AddPeer(i, (uint)(4100 + i), V04Datagrams(32, 300), 100.0);
            v04Transport.Fixed[peers[0].Handle.id] = SendResult.WouldBlock;

            int firstTick = V04Tick(100.0);
            int peer0First = v04Transport.SendsTo(peers[0].Handle.id);
            int peer1First = v04Transport.SendsTo(peers[1].Handle.id);
            int peer2First = v04Transport.SendsTo(peers[2].Handle.id);
            V04Record("FAIRNESS tick=1 peer0sent=" + peer0First + " peer1sent=" + peer1First
                + " peer2sent=" + peer2First + " deferred=" + goopBaselineOutboxDeferred
                + " dropped=" + goopBaselineOutboxDropped + " budgetSpent=" + firstTick);
            V04Check(peer0First == 1, "P04 the would-blocking peer is attempted once and then stops for the tick");
            V04Check(peer1First >= 1 && peer2First >= 1,
                "P04 both healthy peers advance at least one fragment in the same tick");
            V04Check(goopBaselineOutboxDeferred >= 1, "P04 the stall is booked as a deferral");

            int extraTicks = V04Smoke ? 0 : 5;
            for (int tick = 0; tick < extraTicks; tick++) V04Tick(101.0 + tick);

            int peer0 = v04Transport.SendsTo(peers[0].Handle.id);
            int peer1 = v04Transport.SendsTo(peers[1].Handle.id);
            int peer2 = v04Transport.SendsTo(peers[2].Handle.id);
            BaselineTransferTracker tracker = baselineTransfers;
            BaselineTransferTracker.Transfer stuck;
            tracker.Peek(peers[0].Slot, out stuck);
            V04Record("FAIRNESS ticks=" + (1 + extraTicks) + " cumulative peer0=" + peer0
                + " peer1=" + peer1 + " peer2=" + peer2 + " deferred=" + goopBaselineOutboxDeferred
                + " dropped=" + goopBaselineOutboxDropped + " partsSent=" + goopBaselinePartsSent
                + " stuckCursor=" + stuck.cursor + " stuckWouldBlocks=" + stuck.wouldBlocks
                + " healthyActive=" + tracker.ActiveCount);
            V04Check(peer0 == 1 + extraTicks, "P04 the stuck peer is attempted exactly once per tick and never advances");
            V04Check(stuck != null && stuck.cursor == 0 && stuck.wouldBlocks == 1 + extraTicks,
                "P04 the stuck peer's cursor never moves while it would block");
            V04Check(peer1 >= 1 && peer2 >= 1, "P04 the healthy peers are driven to zero by nobody");
            if (extraTicks > 0)
            {
                V04Check(peer1 > peer1First && peer2 > peer2First,
                    "P04 both healthy peers keep advancing on the later ticks");
            }
            V04Check(goopBaselinePartsSent == peer1 + peer2,
                "P04 partsSent counts exactly the fragments the healthy peers accepted");
        }

        // =============================================================================================
        // P05 - more stream peers than the governor's named slots: the over-cap boundary.
        // =============================================================================================
        internal void V04CaseP05()
        {
            V04Reset();
            int attempted = 10;
            int opened = 0;
            int refused = 0;
            for (int slot = 0; slot < attempted; slot++)
            {
                OutboxPeer peer = new OutboxPeer();
                peer.Slot = slot;
                peer.Handle = BoundaryPeer(500 + slot);
                peer.TransferId = (uint)(5100 + slot);
                if (BaselineTransfers().TryOpen(peer.Handle, slot, peer.TransferId, myFloor,
                        V04Datagrams(32, 300), 100.0)) opened++;
                else refused++;
            }
            BaselineTransferTracker tracker = baselineTransfers;
            int sends = V04Tick(100.0);
            int advanced = 0;
            for (int slot = 0; slot < attempted; slot++)
            {
                BaselineTransferTracker.Transfer transfer;
                if (tracker.Peek(slot, out transfer) == BaselineTransferTracker.Verdict.Send
                    && transfer.cursor > 0) advanced++;
            }
            V04Record("P05 attempted=" + attempted + " opened=" + opened + " refused=" + refused
                + " malformedOpens=" + tracker.MalformedOpens + " active=" + tracker.ActiveCount
                + " streamPeers=" + tracker.StreamPeers().Count
                + " workStreamPeers=" + FrameWorkGovernor.WorkStreamPeers
                + " sendsInTick=" + sends + " peersAdvanced=" + advanced
                + " deferred=" + goopBaselineOutboxDeferred + " dropped=" + goopBaselineOutboxDropped
                + " suspended=" + goopBaselineTransfersSuspended);
            V04Check(opened == FrameWorkGovernor.WorkStreamPeers,
                "P05 exactly the eight named stream slots open");
            V04Check(refused == attempted - FrameWorkGovernor.WorkStreamPeers,
                "P05 every slot past the cap is refused");
            V04Check(tracker.MalformedOpens == attempted - FrameWorkGovernor.WorkStreamPeers,
                "P05 the refusal lands in the tracker's malformed-open counter");
            V04Check(tracker.StreamPeers().Count == FrameWorkGovernor.WorkStreamPeers,
                "P05 the drain loop only ever sees the eight named slots");
            V04Check(sends == FrameWorkGovernor.WorkStreamPeers,
                "P05 one tick spends its eight-fragment budget across the eight healthy peers");
            V04Check(advanced == FrameWorkGovernor.WorkStreamPeers, "P05 every healthy peer advances a fragment in that tick");
            V04Check(goopBaselineOutboxDeferred == 0 && goopBaselineOutboxDropped == 0
                && goopBaselineTransfersSuspended == 0,
                "P05 the excess peers move no outbox counter");

            V04Finding("P05 stream slots >= FrameWorkGovernor.WorkStreamPeers (8) cannot be opened:"
                + " attempted=10 opened=8 refused=2 and the only trace is tracker.MalformedOpens=2."
                + " TickGoopBaselineOutbox's own counters (deferred/suspended/dropped/floorBarrier) all stay 0,"
                + " so an over-cap peer is invisible to the outbox - and the governor has no stream for it"
                + " (FrameWorkGovernor.StreamIndexOf(workClass, slot >= 8) returns -1).");
        }
    }

    internal static class V04ProducerMain
    {
        private static void Run(string name, Action<EtgMultiplayerPlugin> body)
        {
            try
            {
                body(new EtgMultiplayerPlugin());
                Console.WriteLine("V04 case " + name + " done");
            }
            catch (Exception error)
            {
                EtgMultiplayerPlugin.V04Checks++;
                EtgMultiplayerPlugin.V04Failures++;
                Console.WriteLine("V04 FAIL " + name + " threw " + error.GetType().Name + ": " + error.Message);
            }
        }

        private static int Main(string[] args)
        {
            EtgMultiplayerPlugin.V04Smoke = args.Length > 0 && args[0] == "--smoke";
            Console.WriteLine("V04 mode=" + (EtgMultiplayerPlugin.V04Smoke ? "smoke" : "full")
                + " productMethods=extracted sourceRoot=tests/V04ProducerTests.cs");
            Run("P01", delegate(EtgMultiplayerPlugin plugin) { plugin.V04CaseP01(); });
            Run("P02", delegate(EtgMultiplayerPlugin plugin) { plugin.V04CaseP02(); });
            Run("P03", delegate(EtgMultiplayerPlugin plugin) { plugin.V04CaseP03(); });
            Run("P04", delegate(EtgMultiplayerPlugin plugin) { plugin.V04CaseP04(); });
            if (EtgMultiplayerPlugin.V04Smoke) Console.WriteLine("V04 smoke skipped P05");
            else Run("P05", delegate(EtgMultiplayerPlugin plugin) { plugin.V04CaseP05(); });
            Console.WriteLine("V04 checks=" + EtgMultiplayerPlugin.V04Checks + " failures="
                + EtgMultiplayerPlugin.V04Failures + " findings=" + EtgMultiplayerPlugin.V04Findings);
            return EtgMultiplayerPlugin.V04Failures == 0 ? 0 : 1;
        }
    }
}
