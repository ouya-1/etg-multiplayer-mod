using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly MineFlayerTrailSender mineFlayerTrailSender = new MineFlayerTrailSender();
        private readonly Dictionary<uint, MineFlayerTrailCapture> mineFlayerTrailPending =
            new Dictionary<uint, MineFlayerTrailCapture>();
        private readonly List<uint> mineFlayerTrailQueued = new List<uint>();
        private readonly List<PeerHandle> mineFlayerTrailPeers = new List<PeerHandle>();
        private object mineFlayerTrailWorld;
        private Guid mineFlayerTrailSession;
        private uint mineFlayerTrailEpoch, mineFlayerTrailPumpFrame;
        private int mineFlayerTrailFloor, mineFlayerTrailHostErrors;
        private bool mineFlayerTrailBound, mineFlayerTrailPumped;
        private float mineFlayerTrailHostClock;
        private Func<PeerHandle, byte[], SendResult> mineFlayerTrailSend;

        private bool MineFlayerTrailHostScope()
        {
            var gm = GameManager.Instance;
            return mineFlayerTrailBound && CanCaptureMineFlayerTrails()
                && gm != null && !gm.IsLoadingLevel && gm.Dungeon != null
                && MineFlayerTrailScopeMatches(gm);
        }

        private bool MineFlayerTrailScopeMatches(GameManager gm)
        {
            return object.ReferenceEquals(mineFlayerTrailWorld, gm.Dungeon)
                && mineFlayerTrailFloor == hostFloorCounter
                && mineFlayerTrailEpoch == sessionEpoch && mineFlayerTrailSession == wireSessionId;
        }

        private void TickMineFlayerTrailSender()
        {
            var gm = GameManager.Instance;
            if (!CanCaptureMineFlayerTrails() || gm == null || gm.IsLoadingLevel || gm.Dungeon == null
                || sessionEpoch == 0 || wireSessionId == Guid.Empty)
            {
                if (mineFlayerTrailBound) ClearMineFlayerTrailCaptures();
                ClearMineFlayerTrailSender();
                return;
            }
            float now = Time.unscaledTime;
            if (!MineFlayerTrailWire.Finite(now) || now < mineFlayerTrailHostClock) return;
            if (mineFlayerTrailBound && !MineFlayerTrailScopeMatches(gm))
            {
                ClearMineFlayerTrailCaptures();
                ClearMineFlayerTrailSender();
            }
            mineFlayerTrailBound = true;
            mineFlayerTrailWorld = gm.Dungeon;
            mineFlayerTrailFloor = hostFloorCounter;
            mineFlayerTrailEpoch = sessionEpoch;
            mineFlayerTrailSession = wireSessionId;
            mineFlayerTrailHostClock = now;
            if (mineFlayerTrailPending.Count == 0 && mineFlayerTrailSender.ActiveCount == 0) return;
            if (mineFlayerTrailPumped && mineFlayerTrailPumpFrame == workGovernor.FrameId) return;
            mineFlayerTrailPumped = true;
            mineFlayerTrailPumpFrame = workGovernor.FrameId;
            mineFlayerTrailPeers.Clear();
            foreach (var pair in peers)
                if (pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= MineFlayerTrailSender.MaxPeers
                    && pair.Value.lastRx < PeerTimeout)
                    mineFlayerTrailPeers.Add(pair.Key);
            if (!mineFlayerTrailSender.SetPeers(mineFlayerTrailPeers))
            { ClearMineFlayerTrailSender(); return; }
            mineFlayerTrailSender.Expire(now);
            mineFlayerTrailQueued.Clear();
            workGovernor.Enter(FrameWorkGovernor.PhaseMesh, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            try
            {
                bool pumped = false;
                // End frames cancel old flights before service. Existing datagrams
                // get a budget opportunity before encoding replacement geometry.
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1 && mineFlayerTrailSender.HasPending)
                    {
                        PumpMineFlayerTrailSender(now);
                        pumped = true;
                    }
                    foreach (var pair in mineFlayerTrailPending)
                    {
                        var capture = pair.Value;
                        if (capture.ended != (pass == 0)) continue;
                        if (capture.floor != hostFloorCounter || !MineFlayerTrailWire.Finite(capture.sampledAt)
                            || now < capture.sampledAt || now - capture.sampledAt >= MineFlayerTrailSender.SendSeconds)
                        { mineFlayerTrailQueued.Add(pair.Key); continue; }
                        if (mineFlayerTrailPeers.Count == 0) continue;
                        double estimate, start;
                        if (!ReserveMineFlayerTrailWork(out estimate, out start)) break;
                        try
                        {
                            // Encoding owns the arrays before the next native EOF sample.
                            if (mineFlayerTrailSender.Queue(new MineFlayerTrailWire.Frame {
                                ProjectileId = capture.id, Sequence = capture.sequence,
                                Owner = (ushort)capture.owner, Template = capture.template,
                                Ended = capture.ended, Mesh = capture.frame
                            }, ProtocolRevision, now, capture.sampledAt))
                                mineFlayerTrailQueued.Add(pair.Key);
                        }
                        finally { SettleMineFlayerTrailWork(estimate, start); }
                    }
                }
                if (!pumped) PumpMineFlayerTrailSender(now);
            }
            catch (Exception error)
            {
                if (++mineFlayerTrailHostErrors <= 8)
                    try { LogBoth("Mine Flayer trail send failed: " + error); } catch { }
            }
            finally
            {
                foreach (uint id in mineFlayerTrailQueued) mineFlayerTrailPending.Remove(id);
                mineFlayerTrailQueued.Clear();
                workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            }
        }

        private void PumpMineFlayerTrailSender(float now)
        {
            if (mineFlayerTrailSend == null) mineFlayerTrailSend = SendMineFlayerTrailPacket;
            mineFlayerTrailSender.Pump(now, ProtocolRevision, MineFlayerTrailSender.MaxDatagramsPerPump,
                MineFlayerTrailSender.MaxDatagramsPerPump * WireProtocol.MaxInnerPayload, mineFlayerTrailSend);
        }

        private bool ReserveMineFlayerTrailWork(out double estimate, out double start)
        {
            start = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            estimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk);
            if (workGovernor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, estimate, start)) return true;
            workGovernor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
            return false;
        }

        private void SettleMineFlayerTrailWork(double estimate, double start)
        {
            workGovernor.SettleWork(FrameWorkGovernor.WorkClassBulk, estimate,
                (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency) - start);
        }

        private SendResult SendMineFlayerTrailPacket(PeerHandle peer, byte[] packet)
        {
            double estimate, start;
            if (!ReserveMineFlayerTrailWork(out estimate, out start)) return SendResult.WouldBlock;
            try { return TrySendWorldPacketToPeer(packet, peer); }
            finally { SettleMineFlayerTrailWork(estimate, start); }
        }

        private void ClearMineFlayerTrailSender()
        {
            mineFlayerTrailSender.Clear();
            mineFlayerTrailPending.Clear();
            mineFlayerTrailQueued.Clear();
            mineFlayerTrailPeers.Clear();
            mineFlayerTrailWorld = null;
            mineFlayerTrailSession = Guid.Empty;
            mineFlayerTrailEpoch = 0;
            mineFlayerTrailBound = mineFlayerTrailPumped = false;
            mineFlayerTrailHostClock = 0;
            mineFlayerTrailHostErrors = 0;
        }
    }
}
