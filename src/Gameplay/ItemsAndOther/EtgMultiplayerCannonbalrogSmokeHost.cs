using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly CannonbalrogSmokeSender cannonbalrogSmokeSender = new CannonbalrogSmokeSender();
        private readonly List<PeerHandle> cannonbalrogSmokePeers = new List<PeerHandle>();
        private object cannonbalrogSmokeWorld;
        private Guid cannonbalrogSmokeSession;
        private uint cannonbalrogSmokeEpoch, cannonbalrogSmokePumpFrame;
        private int cannonbalrogSmokeFloor, cannonbalrogSmokeHostErrors;
        private bool cannonbalrogSmokeHostBound, cannonbalrogSmokePumped;
        private float cannonbalrogSmokeHostClock;
        private float cannonbalrogSmokeHostDiagAt;
        private Func<PeerHandle, byte[], SendResult> cannonbalrogSmokeSend;

        private void TickCannonbalrogSmokeSender()
        {
            var gm = GameManager.Instance;
            if (!CanCaptureCannonbalrogSmoke() || gm == null || gm.IsLoadingLevel || gm.Dungeon == null
                || sessionEpoch == 0 || wireSessionId == Guid.Empty)
            {
                if (cannonbalrogSmokeHostBound) ClearCannonbalrogSmokeCaptures();
                ClearCannonbalrogSmokeSender();
                return;
            }
            float now = Time.unscaledTime;
            if (!CannonbalrogSmokeWire.Finite(now) || now < cannonbalrogSmokeHostClock) return;
            if (cannonbalrogSmokeHostBound && (!object.ReferenceEquals(cannonbalrogSmokeWorld, gm.Dungeon)
                || cannonbalrogSmokeFloor != hostFloorCounter || cannonbalrogSmokeEpoch != sessionEpoch
                || cannonbalrogSmokeSession != wireSessionId))
            {
                // Never wrap a previous scope's borrowed capture in the new envelope.
                ClearCannonbalrogSmokeCaptures();
                ClearCannonbalrogSmokeSender();
            }
            cannonbalrogSmokeHostBound = true;
            cannonbalrogSmokeWorld = gm.Dungeon;
            cannonbalrogSmokeFloor = hostFloorCounter;
            cannonbalrogSmokeEpoch = sessionEpoch;
            cannonbalrogSmokeSession = wireSessionId;
            cannonbalrogSmokeHostClock = now;
            if (cannonbalrogSmokeCaptures.Count == 0 && cannonbalrogSmokeSender.Count == 0) return;
            if (cannonbalrogSmokePumped && cannonbalrogSmokePumpFrame == workGovernor.FrameId) return;
            cannonbalrogSmokePumped = true;
            cannonbalrogSmokePumpFrame = workGovernor.FrameId;
            cannonbalrogSmokePeers.Clear();
            foreach (var pair in peers)
                if (pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= CannonbalrogSmokeSender.MaxPeers
                    && pair.Value.lastRx < PeerTimeout)
                    cannonbalrogSmokePeers.Add(pair.Key);
            if (!cannonbalrogSmokeSender.SetPeers(cannonbalrogSmokePeers))
            {
                ClearCannonbalrogSmokeSender();
                return;
            }
            cannonbalrogSmokeSender.Expire(now);
            LogCannonbalrogSmokeHost(now);
            if (cannonbalrogSmokePeers.Count == 0) return;
            workGovernor.Enter(FrameWorkGovernor.PhaseMesh, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            try
            {
                bool pumped = false;
                // End frames cancel old flights before service. Do not spend the
                // next send opportunity on another full snapshot compression.
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1 && cannonbalrogSmokeSender.HasPending)
                    {
                        PumpCannonbalrogSmokeSender(now);
                        pumped = true;
                    }
                    foreach (var capture in cannonbalrogSmokeCaptures.Values)
                    {
                        if (capture.frame == null || capture.frame.Ended != (pass == 0)) continue;
                        if (capture.floor != hostFloorCounter || capture.frame == null
                            || capture.queuedSequence == capture.frame.Sequence
                            || now < capture.sampledAt || now - capture.sampledAt >= CannonbalrogSmokeSender.SendSeconds)
                            continue;
                        double estimate, start;
                        if (!ReserveCannonbalrogSmokeWork(out estimate, out start)) break;
                        try
                        {
                            // Queue makes an owned encoding before the next native sample
                            // can reuse these borrowed particle arrays.
                            if (cannonbalrogSmokeSender.Queue(capture.frame, now, capture.sampledAt))
                                capture.queuedSequence = capture.frame.Sequence;
                        }
                        finally { SettleCannonbalrogSmokeWork(estimate, start); }
                    }
                }
                if (!pumped) PumpCannonbalrogSmokeSender(now);
            }
            catch (Exception error)
            {
                if (++cannonbalrogSmokeHostErrors <= 8)
                    try { LogBoth("Cannonbalrog smoke send failed: " + error); } catch { }
            }
            finally { workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)); }
        }

        private void PumpCannonbalrogSmokeSender(float now)
        {
            if (cannonbalrogSmokeSend == null) cannonbalrogSmokeSend = SendCannonbalrogSmokePacket;
            cannonbalrogSmokeSender.Pump(now, ProtocolRevision, CannonbalrogSmokeSender.MaxDatagramsPerPump,
                CannonbalrogSmokeSender.MaxDatagramsPerPump * WireProtocol.MaxInnerPayload, cannonbalrogSmokeSend);
        }

        private void LogCannonbalrogSmokeHost(float now)
        {
            if (cannonbalrogSmokeCaptures.Count == 0 || now - cannonbalrogSmokeHostDiagAt < 10f) return;
            cannonbalrogSmokeHostDiagAt = now;
            try
            {
                LogBoth("Cannonbalrog smoke host peers=" + cannonbalrogSmokePeers.Count
                    + " queued=" + cannonbalrogSmokeSender.QueuedFrames
                    + " encodedBytes=" + cannonbalrogSmokeSender.QueuedEncodedBytes
                    + " peakEncodedBytes=" + cannonbalrogSmokeSender.PeakEncodedBytes
                    + " peakChunks=" + cannonbalrogSmokeSender.PeakChunks
                    + " adapterPackets=" + cannonbalrogSmokeSender.AcceptedDatagrams
                    + " adapterInnerBytes=" + cannonbalrogSmokeSender.AcceptedBytes
                    + " adapterFlights=" + cannonbalrogSmokeSender.AdapterCompletedFlights
                    + " expired=" + cannonbalrogSmokeSender.ExpiredBlobs
                    + " aborted=" + cannonbalrogSmokeSender.AbortedFlights
                    + " retainedBytes=" + cannonbalrogSmokeSender.RetainedBytes);
                int reported = 0;
                foreach (var capture in cannonbalrogSmokeCaptures.Values)
                {
                    if (reported++ == 8) break;
                    LogBoth("Cannonbalrog smoke sample id=" + capture.id + " samples=" + capture.samples
                        + " peakMain=" + capture.peakMain + " peakTrail=" + capture.peakTrail
                        + " peakRoom=" + capture.peakRoom + " ended=" + capture.closed);
                }
            }
            catch { }
        }

        private bool ReserveCannonbalrogSmokeWork(out double estimate, out double start)
        {
            start = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            estimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk);
            if (workGovernor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, estimate, start)) return true;
            workGovernor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
            return false;
        }

        private void SettleCannonbalrogSmokeWork(double estimate, double start)
        {
            workGovernor.SettleWork(FrameWorkGovernor.WorkClassBulk, estimate,
                (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency) - start);
        }

        private SendResult SendCannonbalrogSmokePacket(PeerHandle peer, byte[] packet)
        {
            double estimate, start;
            if (!ReserveCannonbalrogSmokeWork(out estimate, out start)) return SendResult.WouldBlock;
            try { return TrySendWorldPacketToPeer(packet, peer); }
            finally { SettleCannonbalrogSmokeWork(estimate, start); }
        }

        private void ClearCannonbalrogSmokeSender()
        {
            cannonbalrogSmokeSender.Clear();
            cannonbalrogSmokePeers.Clear();
            cannonbalrogSmokeWorld = null;
            cannonbalrogSmokeSession = Guid.Empty;
            cannonbalrogSmokeEpoch = 0;
            cannonbalrogSmokeHostBound = false;
            cannonbalrogSmokePumped = false;
            cannonbalrogSmokeHostClock = 0;
            cannonbalrogSmokeHostDiagAt = 0;
            foreach (var capture in cannonbalrogSmokeCaptures.Values) capture.queuedSequence = 0;
            cannonbalrogSmokeHostErrors = 0;
        }
    }
}
