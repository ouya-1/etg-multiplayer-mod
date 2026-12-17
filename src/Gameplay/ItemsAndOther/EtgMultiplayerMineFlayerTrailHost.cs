using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class MineFlayerTrailHostState
        {
            internal readonly MineFlayerTrailSender mineFlayerTrailSender = new MineFlayerTrailSender();
            internal readonly List<uint> mineFlayerTrailQueued = new List<uint>();
            internal readonly List<PeerHandle> mineFlayerTrailPeers = new List<PeerHandle>();
            internal object mineFlayerTrailWorld;
            internal Guid mineFlayerTrailSession;
            internal uint mineFlayerTrailEpoch, mineFlayerTrailPumpFrame;
            internal int mineFlayerTrailFloor, mineFlayerTrailHostErrors;
            internal bool mineFlayerTrailBound, mineFlayerTrailPumped;
            internal float mineFlayerTrailHostClock;
            internal Func<PeerHandle, byte[], SendResult> mineFlayerTrailSend;
        }

        private readonly MineFlayerTrailHostState mineFlayerTrailHostState = new MineFlayerTrailHostState();
        private readonly Dictionary<uint, MineFlayerTrailCapture> mineFlayerTrailPending =
            new Dictionary<uint, MineFlayerTrailCapture>();

        private bool MineFlayerTrailHostScope()
        {
            var gm = GameManager.Instance;
            return mineFlayerTrailHostState.mineFlayerTrailBound && CanCaptureMineFlayerTrails()
                && gm != null && !gm.IsLoadingLevel && gm.Dungeon != null
                && MineFlayerTrailScopeMatches(gm);
        }

        private bool MineFlayerTrailScopeMatches(GameManager gm)
        {
            return object.ReferenceEquals(mineFlayerTrailHostState.mineFlayerTrailWorld, gm.Dungeon)
                && mineFlayerTrailHostState.mineFlayerTrailFloor == hostFloorCounter
                && mineFlayerTrailHostState.mineFlayerTrailEpoch == sessionEpoch && mineFlayerTrailHostState.mineFlayerTrailSession == wireSessionId;
        }

        private void TickMineFlayerTrailSender()
        {
            var gm = GameManager.Instance;
            if (!CanCaptureMineFlayerTrails() || gm == null || gm.IsLoadingLevel || gm.Dungeon == null
                || sessionEpoch == 0 || wireSessionId == Guid.Empty)
            {
                if (mineFlayerTrailHostState.mineFlayerTrailBound) ClearMineFlayerTrailCaptures();
                ClearMineFlayerTrailSender();
                return;
            }
            float now = Time.unscaledTime;
            if (!MineFlayerTrailWire.Finite(now) || now < mineFlayerTrailHostState.mineFlayerTrailHostClock) return;
            if (mineFlayerTrailHostState.mineFlayerTrailBound && !MineFlayerTrailScopeMatches(gm))
            {
                ClearMineFlayerTrailCaptures();
                ClearMineFlayerTrailSender();
            }
            mineFlayerTrailHostState.mineFlayerTrailBound = true;
            mineFlayerTrailHostState.mineFlayerTrailWorld = gm.Dungeon;
            mineFlayerTrailHostState.mineFlayerTrailFloor = hostFloorCounter;
            mineFlayerTrailHostState.mineFlayerTrailEpoch = sessionEpoch;
            mineFlayerTrailHostState.mineFlayerTrailSession = wireSessionId;
            mineFlayerTrailHostState.mineFlayerTrailHostClock = now;
            if (mineFlayerTrailPending.Count == 0 && mineFlayerTrailHostState.mineFlayerTrailSender.ActiveCount == 0) return;
            if (mineFlayerTrailHostState.mineFlayerTrailPumped && mineFlayerTrailHostState.mineFlayerTrailPumpFrame == workGovernor.FrameId) return;
            mineFlayerTrailHostState.mineFlayerTrailPumped = true;
            mineFlayerTrailHostState.mineFlayerTrailPumpFrame = workGovernor.FrameId;
            mineFlayerTrailHostState.mineFlayerTrailPeers.Clear();
            foreach (var pair in peers)
                if (pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= MineFlayerTrailSender.MaxPeers
                    && pair.Value.lastRx < PeerTimeout)
                    mineFlayerTrailHostState.mineFlayerTrailPeers.Add(pair.Key);
            if (!mineFlayerTrailHostState.mineFlayerTrailSender.SetPeers(mineFlayerTrailHostState.mineFlayerTrailPeers))
            { ClearMineFlayerTrailSender(); return; }
            mineFlayerTrailHostState.mineFlayerTrailSender.Expire(now);
            mineFlayerTrailHostState.mineFlayerTrailQueued.Clear();
            workGovernor.Enter(FrameWorkGovernor.PhaseMesh, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            try
            {
                bool pumped = false;
                // End frames cancel old flights before service. Existing datagrams
                // get a budget opportunity before encoding replacement geometry.
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1 && mineFlayerTrailHostState.mineFlayerTrailSender.HasPending)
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
                        { mineFlayerTrailHostState.mineFlayerTrailQueued.Add(pair.Key); continue; }
                        if (mineFlayerTrailHostState.mineFlayerTrailPeers.Count == 0) continue;
                        double estimate, start;
                        if (!ReserveMineFlayerTrailWork(out estimate, out start)) break;
                        try
                        {
                            // Encoding owns the arrays before the next native EOF sample.
                            if (mineFlayerTrailHostState.mineFlayerTrailSender.Queue(new MineFlayerTrailWire.Frame {
                                ProjectileId = capture.id, Sequence = capture.sequence,
                                Owner = (ushort)capture.owner, Template = capture.template,
                                Ended = capture.ended, Mesh = capture.frame
                            }, ProtocolRevision, now, capture.sampledAt))
                                mineFlayerTrailHostState.mineFlayerTrailQueued.Add(pair.Key);
                        }
                        finally { SettleMineFlayerTrailWork(estimate, start); }
                    }
                }
                if (!pumped) PumpMineFlayerTrailSender(now);
            }
            catch (Exception error)
            {
                if (++mineFlayerTrailHostState.mineFlayerTrailHostErrors <= 8)
                    try { LogBoth("Mine Flayer trail send failed: " + error); } catch { }
            }
            finally
            {
                foreach (uint id in mineFlayerTrailHostState.mineFlayerTrailQueued) mineFlayerTrailPending.Remove(id);
                mineFlayerTrailHostState.mineFlayerTrailQueued.Clear();
                workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            }
        }

        private void PumpMineFlayerTrailSender(float now)
        {
            if (mineFlayerTrailHostState.mineFlayerTrailSend == null) mineFlayerTrailHostState.mineFlayerTrailSend = SendMineFlayerTrailPacket;
            mineFlayerTrailHostState.mineFlayerTrailSender.Pump(now, ProtocolRevision, MineFlayerTrailSender.MaxDatagramsPerPump,
                MineFlayerTrailSender.MaxDatagramsPerPump * WireProtocol.MaxInnerPayload, mineFlayerTrailHostState.mineFlayerTrailSend);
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
            mineFlayerTrailHostState.mineFlayerTrailSender.Clear();
            mineFlayerTrailPending.Clear();
            mineFlayerTrailHostState.mineFlayerTrailQueued.Clear();
            mineFlayerTrailHostState.mineFlayerTrailPeers.Clear();
            mineFlayerTrailHostState.mineFlayerTrailWorld = null;
            mineFlayerTrailHostState.mineFlayerTrailSession = Guid.Empty;
            mineFlayerTrailHostState.mineFlayerTrailEpoch = 0;
            mineFlayerTrailHostState.mineFlayerTrailBound = mineFlayerTrailHostState.mineFlayerTrailPumped = false;
            mineFlayerTrailHostState.mineFlayerTrailHostClock = 0;
            mineFlayerTrailHostState.mineFlayerTrailHostErrors = 0;
        }
    }
}
