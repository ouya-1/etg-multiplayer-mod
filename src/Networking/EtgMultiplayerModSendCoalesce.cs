#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Collections.Generic;
using UnityEngine;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;

namespace EtgMultiplayer
{
    internal static class SendCoalesceFlow
    {
        private const uint UntoleratedDropLimit = 32;

        // One ledger, scratch array and pair of callback targets per plugin, never per send.
        internal sealed class State
        {
            internal long sendAttempts, sendErrors, sendNotConnected, sendWouldBlock, sendDropped, sendNotAttempted;
            internal long sendInvalidPackets, sendUnknownOpcodes, packetsOutDroppedNoTransport, sendBulkPaused;
            internal long broadcastPeerSends, broadcastPeerSkips, untoleratedDrops, untoleratedDropEscalations;
            internal bool broadcastSkipLogged;
            internal readonly SteamSocketSend[] broadcastSends;
            internal readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery = new Dictionary<PeerHandle, Peer>();
            internal readonly StateFrameCoalescer stateCoalescer = new StateFrameCoalescer();
            internal StateFrameCoalescer.SliceSendCallback cachedCoalesceSingleSend;
            internal StateFrameCoalescer.BatchCompletionCallback cachedCoalesceBatchComplete;

            internal State(int maxPeers) { broadcastSends = new SteamSocketSend[maxPeers]; }
        }

        // Only send-side operations cross this boundary. No singleton, receive path or mutable peer map.
        internal interface IPort
        {
            State SendState { get; }
            bool LeftNatively { get; }
            bool Ready { get; }
            bool HasTransport { get; }
            bool IsClient { get; }
            bool HasManualPeer { get; }
            PeerHandle ManualPeer { get; }
            int PeerCount { get; }
            float PeerTimeout { get; }
            Dictionary<PeerHandle, Peer>.Enumerator GetPeers();
            bool TryGetPeer(PeerHandle handle, out Peer peer);
            bool PeerSendable(PeerHandle handle);
            IReadySendBatch Batch { get; }
            bool IsCongested(PeerHandle handle);
            SendResult Send(PeerHandle handle, TransportSendPolicy policy, byte[] buffer, int offset, int count);
            void StampOfferIfNeeded(byte[] packet);
            byte InnerType(byte[] packet);
            bool IsEnemySnapshot(byte opcode);
            ushort Floor { get; }
            uint Epoch { get; }
            Guid SessionId { get; }
            uint OriginBinding();
            byte[] WrapWorld(byte[] inner);
            void EnsureCallbacks();
            void CountLeaveBlock();
            void CountPacketOut();
            void TraceSend(Peer peer, byte opcode, byte channel);
            void ProfileSend(int count);
            void RecordStateBackpressure();
            void Log(string message);
            void RetireTransportPeer(PeerHandle handle);
            void RecoverClient(PeerHandle handle, Peer old);
            void HoldOrDropHostSeat(PeerHandle handle, Peer old);
        }

        internal static SendResult TrySendTo(IPort port, byte[] pkt, PeerHandle to)
        {
            TransportSendPolicy policy;
            SendResult? rejection = RejectSendTo(port, pkt, to, out policy);
            if (rejection.HasValue) return rejection.Value;
            port.StampOfferIfNeeded(pkt);
            return CompleteSendTo(port, pkt, to, policy, port.Send(to, policy, pkt, 0, pkt.Length));
        }

        // A native leave isn't an attempt; an active recovery is. Both precede packet inspection.
        private static bool BeginAttempt(IPort port, State state, PeerHandle to)
        {
            if (port.LeftNatively)
            {
                port.CountLeaveBlock();
                return false;
            }
            state.sendAttempts++;
            Peer peer;
            if (port.TryGetPeer(to, out peer) && peer != null && peer.transportRecoveryPending)
            {
                state.sendNotConnected++;
                return false;
            }
            return true;
        }

        private static bool HasDestination(IPort port, State state, PeerHandle to)
        {
            if (port.HasTransport && to.IsValid) return true;
            state.sendErrors++;
            state.packetsOutDroppedNoTransport++;
            return false;
        }

        internal static SendResult? RejectSendTo(IPort port, byte[] pkt, PeerHandle to, out TransportSendPolicy policy)
        {
            policy = default(TransportSendPolicy);
            State state = port.SendState;
            if (!BeginAttempt(port, state, to)) return SendResult.NotConnected;
            if (pkt == null || pkt.Length < 5)
            {
                state.sendInvalidPackets++;
                if (state.sendInvalidPackets == 1 || state.sendInvalidPackets % 500 == 0)
                    port.Log("SEND REJECTED type=<none> len=" + (pkt == null ? 0 : pkt.Length)
                        + " result=" + SendResult.InvalidPacket + " rejected=" + state.sendInvalidPackets);
                return SendResult.InvalidPacket;
            }
            if (!HasDestination(port, state, to)) return SendResult.NotConnected;
            TransportOpcodePolicy row;
            if (!EtgMultiplayerTransportPolicy.TryGet(port.InnerType(pkt), out row))
            {
                state.sendUnknownOpcodes++;
                if (state.sendUnknownOpcodes == 1 || state.sendUnknownOpcodes % 500 == 0)
                    port.Log("SEND REJECTED type=0x" + pkt[4].ToString("X2") + " len=" + pkt.Length
                        + " result=" + SendResult.InvalidPacket + " unknownOpcodes=" + state.sendUnknownOpcodes);
                return SendResult.InvalidPacket;
            }
            policy.Channel = row.Channel;
            policy.Delivery = row.Delivery;
            // Pause new bulk only for SDK congestion; the producer must still be able to drain its ledger.
            if (policy.Channel == ChannelId.Bulk && port.IsCongested(to))
            {
                state.sendBulkPaused++;
                if (state.sendBulkPaused == 1 || state.sendBulkPaused % 500 == 0)
                    port.Log("BULK PAUSED by peer congestion: type=0x" + pkt[4].ToString("X2")
                        + " len=" + pkt.Length + " paused=" + state.sendBulkPaused + " peer=" + to.id + " sdk=1");
                return SendResult.WouldBlock;
            }
            return null;
        }

        // Completion is not admission: never advance a peer or timestamp for an unaccepted entry.
        private static void RecordAccepted(IPort port, byte[] pkt, int offset, PeerHandle to, TransportSendPolicy policy)
        {
            port.CountPacketOut();
            Peer peer;
            if (port.TryGetPeer(to, out peer) && peer != null)
            {
                peer.lastTxAt = Time.unscaledTime;
                port.TraceSend(peer, pkt[offset + 4], (byte)policy.Channel);
                if (peer.datagramsSentTo != uint.MaxValue) peer.datagramsSentTo++;
            }
        }

        internal static SendResult CompleteSendTo(IPort port, byte[] pkt, PeerHandle to, TransportSendPolicy policy, SendResult result)
        {
            State state = port.SendState;
            if (result == SendResult.NotAttempted) { state.sendNotAttempted++; return result; }
            if (result == SendResult.Sent || result == SendResult.BufferConsumed)
            {
                RecordAccepted(port, pkt, 0, to, policy);
                port.ProfileSend(pkt.Length);
                return result;
            }
            if (result == SendResult.NotConnected) state.sendNotConnected++;
            else if (result == SendResult.WouldBlock)
            {
                state.sendWouldBlock++;
                if (policy.Channel == ChannelId.State) port.RecordStateBackpressure();
            }
            else if (result == SendResult.Dropped)
            {
                state.sendDropped++;
                if (policy.Channel == ChannelId.State) port.RecordStateBackpressure();
            }
            else if (result == SendResult.InvalidPacket)
            {
                state.sendInvalidPackets++;
                if (state.sendInvalidPackets == 1 || state.sendInvalidPackets % 500 == 0)
                    port.Log("SEND REJECTED type=0x" + pkt[4].ToString("X2") + " len=" + pkt.Length
                        + " result=" + result + " rejected=" + state.sendInvalidPackets);
            }
            else
            {
                state.sendErrors++;
                if (state.sendErrors == 1 || state.sendErrors % 500 == 0)
                    port.Log("SEND FAILED type=0x" + pkt[4].ToString("X2") + " len=" + pkt.Length
                        + " result=" + result + " errors=" + state.sendErrors);
            }
            return result;
        }

        // Historical probe only. Production admission above never falls back for an unknown opcode.
        internal static TransportSendPolicy TransportPolicyFor(IPort port, byte[] pkt)
        {
            TransportSendPolicy policy = default(TransportSendPolicy);
            policy.Channel = ChannelIdOf(port, pkt);
            policy.Delivery = SteamTransportPolicy.ReliabilityFor(policy.Channel) == SteamReliability.Reliable
                ? DeliveryKind.ReliableNoNagle : DeliveryKind.UnreliableNoDelay;
            return policy;
        }

        internal static ChannelId ChannelIdOf(IPort port, byte[] pkt)
        {
            if (pkt == null || pkt.Length < 5) return ChannelId.Control;
            byte opcode = port.InnerType(pkt);
            TransportOpcodePolicy row;
            if (EtgMultiplayerTransportPolicy.TryGet(opcode, out row)) return row.Channel;
            return EtgMultiplayerTransportPolicy.LiveChannelFor(opcode);
        }

        internal static void NoteUntoleratedDrop(IPort port, Peer peer, byte opcode, string where)
        {
            State state = port.SendState;
            state.untoleratedDrops++;
            if (peer == null || peer.transportRecoveryPending) return;
            if (peer.untoleratedDrops != uint.MaxValue) peer.untoleratedDrops++;
            long dropped = peer.untoleratedDrops;
            if (dropped == 1 || dropped % 16 == 0)
                port.Log("Local drop of a reliable datagram: where=" + where + " type=0x"
                    + opcode.ToString("X2") + " peer=" + peer.handle.id + " dropped=" + dropped
                    + " total=" + state.untoleratedDrops);
            if (dropped < UntoleratedDropLimit) return;
            peer.untoleratedDrops = 0;
            state.untoleratedDropEscalations++;
            port.Log("Local reliable drops exceeded the limit: where=" + where + " peer="
                + peer.handle.id + " limit=" + UntoleratedDropLimit + " escalations=" + state.untoleratedDropEscalations);
            peer.transportRecoveryPending = true;
            state.pendingTransportRecovery[peer.handle] = peer;
        }

        // Called between ticks, never during a peer enumeration. Match the original peer by identity.
        internal static void ProcessTransportRecovery(IPort port)
        {
            Dictionary<PeerHandle, Peer> recovery = port.SendState.pendingTransportRecovery;
            if (recovery.Count == 0) return;
            List<KeyValuePair<PeerHandle, Peer>> pending = new List<KeyValuePair<PeerHandle, Peer>>(recovery);
            recovery.Clear();
            for (int i = 0; i < pending.Count; i++)
            {
                PeerHandle handle = pending[i].Key;
                Peer old = pending[i].Value;
                Peer current;
                if (!port.TryGetPeer(handle, out current) || !ReferenceEquals(current, old)
                    || !old.handle.Equals(handle)) continue;
                port.RetireTransportPeer(handle);
                if (port.IsClient) port.RecoverClient(handle, old);
                else port.HoldOrDropHostSeat(handle, old);
            }
        }

        private static bool IsLiveSeat(IPort port, Peer peer)
        { return peer.assignedSlot > 0 && peer.lastRx < port.PeerTimeout; }

        internal static void BroadcastPacket(IPort port, byte[] pkt)
        {
            if (!port.Ready) return;
            if (port.IsClient)
            {
                if (port.HasManualPeer && port.PeerSendable(port.ManualPeer)) TrySendTo(port, pkt, port.ManualPeer);
                return;
            }

            State state = port.SendState;
            bool removingEnemies = port.InnerType(pkt) == ActorPacketWire.MsgEnemyRemove;
            IReadySendBatch batch = port.PeerCount > 1 ? port.Batch : null;
            if (batch != null && ChannelIdOf(port, pkt) == ChannelId.Control) batch = null;
            int ready = 0;
            byte[] legacyPoof = null;
            var targets = port.GetPeers();
            while (targets.MoveNext())
            {
                KeyValuePair<PeerHandle, Peer> kv = targets.Current;
                if (IsLiveSeat(port, kv.Value) && port.PeerSendable(kv.Key))
                {
                    state.broadcastPeerSends++;
                    if (removingEnemies) state.stateCoalescer.FlushPeer(kv.Key, state.cachedCoalesceSingleSend);
                    byte[] outgoing = pkt;
                    if (!kv.Value.stablePoof && pkt[4] == WireProtocol.MsgWorldEnvelope
                        && pkt.Length >= WireProtocol.EnvelopeSize + EnemyTransmogrifyWire.HeaderSize
                        && pkt[WireProtocol.EnvelopeSize + 4] == EnemyTransmogrifyWire.Message
                        && (pkt[WireProtocol.EnvelopeSize + EnemyTransmogrifyWire.FlagsOffset] & EnemyTransmogrifyWire.FlagRegisteredVfx) != 0)
                    {
                        if (legacyPoof == null) legacyPoof = EnemyTransmogrifyWire.WithoutRegisteredVfx(pkt);
                        outgoing = legacyPoof;
                    }
                    if (batch == null) TrySendTo(port, outgoing, kv.Key);
                    else
                    {
                        TransportSendPolicy policy;
                        if (!RejectSendTo(port, outgoing, kv.Key, out policy).HasValue)
                            state.broadcastSends[ready++] = new SteamSocketSend {
                                Peer = kv.Key, Policy = policy, Buffer = outgoing, Count = outgoing.Length };
                    }
                    continue;
                }
                state.broadcastPeerSkips++;
                if (IsLiveSeat(port, kv.Value) && pkt != null && pkt.Length >= 8)
                {
                    byte skipType = port.InnerType(pkt);
                    if (!EtgMultiplayerTransportPolicy.IsLossTolerant(skipType))
                        NoteUntoleratedDrop(port, kv.Value, skipType, "broadcast-gate");
                }
                if (!state.broadcastSkipLogged && port.IsEnemySnapshot(pkt[4]))
                {
                    state.broadcastSkipLogged = true;
                    port.Log("BROADCAST SKIPPED 0x10 slot=" + kv.Value.assignedSlot
                        + " lastRx=" + kv.Value.lastRx.ToString("0.0") + "s peers=" + port.PeerCount);
                }
            }
            if (ready > 0) SubmitReadySends(port, batch, state.broadcastSends, ready, false);
        }

        internal static void SubmitReadySends(IPort port, IReadySendBatch batch, SteamSocketSend[] sends, int count, bool continueSkipped)
        {
            try
            {
                batch.TrySendBatch(sends, count);
                for (int i = 0; i < count; i++)
                {
                    SteamSocketSend item = sends[i];
                    // Mesh retries only a definite SDK skip; never replay accepted or ambiguous entries.
                    if (continueSkipped && item.Result == SendResult.NotAttempted)
                    {
                        port.SendState.sendNotAttempted++;
                        item.Result = port.Send(item.Peer, item.Policy, item.Buffer, item.Offset, item.Count);
                    }
                    CompleteSendTo(port, item.Buffer, item.Peer, item.Policy, item.Result);
                }
            }
            finally { Array.Clear(sends, 0, count); }
        }

        internal static bool TryCoalesceWorldBroadcast(IPort port, byte[] inner)
        {
            if (port.LeftNatively || !port.Ready || inner == null) return false;
            if (!StateFrameCoalesceWire.IsEligible(inner, 0, inner.Length)) return false;
            State state = port.SendState;
            port.EnsureCallbacks();
            ushort floor = port.Floor;
            uint originBinding = port.OriginBinding();

            if (port.IsClient)
            {
                if (!port.HasManualPeer || !port.PeerSendable(port.ManualPeer)) return true;
                return state.stateCoalescer.TryEnqueue(port.ManualPeer, inner, 0, inner.Length,
                    floor, port.Epoch, port.SessionId, originBinding, state.cachedCoalesceSingleSend);
            }

            bool allQueued = true;
            var targets = port.GetPeers();
            while (targets.MoveNext())
            {
                KeyValuePair<PeerHandle, Peer> kv = targets.Current;
                if (IsLiveSeat(port, kv.Value) && port.PeerSendable(kv.Key))
                {
                    state.broadcastPeerSends++;
                    if (!state.stateCoalescer.TryEnqueue(kv.Key, inner, 0, inner.Length,
                        floor, port.Epoch, port.SessionId, originBinding, state.cachedCoalesceSingleSend))
                    {
                        allQueued = false;
                        byte[] fallback = port.WrapWorld(inner);
                        if (fallback != null) TrySendTo(port, fallback, kv.Key);
                    }
                    continue;
                }
                state.broadcastPeerSkips++;
            }
            return allQueued || port.PeerCount > 0;
        }

        internal static bool TryCoalesceWorldSend(IPort port, byte[] inner, PeerHandle target)
        {
            if (port.LeftNatively || !port.Ready || inner == null || !target.IsValid) return false;
            if (!StateFrameCoalesceWire.IsEligible(inner, 0, inner.Length)) return false;
            port.EnsureCallbacks();
            State state = port.SendState;
            return state.stateCoalescer.TryEnqueue(target, inner, 0, inner.Length,
                port.Floor, port.Epoch, port.SessionId, port.OriginBinding(), state.cachedCoalesceSingleSend);
        }

        internal static void FlushStateCoalescer(IPort port)
        {
            State state = port.SendState;
            if (port.LeftNatively || !port.Ready)
            {
                state.stateCoalescer.Clear();
                return;
            }
            port.EnsureCallbacks();
            state.stateCoalescer.FlushFrame(state.cachedCoalesceSingleSend, port.Batch, state.cachedCoalesceBatchComplete);
        }

        internal static SendResult SendCoalescedSliceTo(IPort port, PeerHandle to, TransportSendPolicy policy,
            byte[] buffer, int offset, int count)
        {
            State state = port.SendState;
            if (!BeginAttempt(port, state, to) || !HasDestination(port, state, to)) return SendResult.NotConnected;
            SendResult result = port.Send(to, policy, buffer, offset, count);
            return CompleteCoalescedSliceSend(port, buffer, offset, count, to, policy, result);
        }

        internal static void CompleteCoalescedBatchItem(IPort port, PeerHandle to, TransportSendPolicy policy,
            byte[] buffer, int count, SendResult result)
        {
            port.SendState.sendAttempts++;
            CompleteCoalescedSliceSend(port, buffer, 0, count, to, policy, result);
        }

        // Slices profile only their count and trace offset+4. They do not feed the ordinary
        // send path's state-backpressure sampler or its throttled error messages.
        internal static SendResult CompleteCoalescedSliceSend(IPort port, byte[] pkt, int offset, int count,
            PeerHandle to, TransportSendPolicy policy, SendResult result)
        {
            State state = port.SendState;
            if (result == SendResult.NotAttempted) state.sendNotAttempted++;
            else if (result == SendResult.Sent || result == SendResult.BufferConsumed)
            {
                RecordAccepted(port, pkt, offset, to, policy);
                port.ProfileSend(count);
            }
            else if (result == SendResult.NotConnected) state.sendNotConnected++;
            else if (result == SendResult.WouldBlock) state.sendWouldBlock++;
            else if (result == SendResult.InvalidPacket) state.sendInvalidPackets++;
            else if (result == SendResult.Dropped) state.sendDropped++;
            else state.sendErrors++;
            return result;
        }
    }
}
#endif
