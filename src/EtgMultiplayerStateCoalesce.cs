using System;

namespace EtgMultiplayer
{
    // Track 3: Frame-end cross-message coalescing for small unreliable State-lane floor packets.
    // Unity-free, Steam-free, strict C# 5, zero heap allocations on hot encode/flush/unpack paths.
    //
    // Wire layout of inner MsgStateCoalescedBatch (opcode 0x2C, inside a single 36-byte WorldEnvelope):
    //   [0..3]  uint32  Magic (0x4D475445 "ETGM" LE)
    //   [4]     byte    Opcode (0x2C)
    //   [5]     byte    FormatVersion (1)
    //   [6]     byte    SubPacketCount (2..MaxSubPackets)
    //   [7]     byte    Flags (0, reserved)
    //   Repeated SubPacketCount times:
    //     [+0..+1] uint16 LE subLen (MinSubPacketBytes..MaxSubPacketBytes)
    //     [+2..+2+subLen-1] complete raw inner State floor packet
    //
    // Security invariants:
    //   * Total inner length <= WireProtocol.MaxInnerPayload (1164 bytes).
    //   * Nested MsgWorldEnvelope (0x0F), nested MsgStateCoalescedBatch (0x2C), and MsgPlayerState (0x01)
    //     are strictly rejected on both encode and decode.
    //   * Only ChannelId.State + DeliveryKind.UnreliableNoDelay + ScopeFloor packets are eligible.
    //   * Reliable Control / Event / Bulk packets never enter the coalescing buffer.
    //   * Single-packet frames bypass the 0x2C wrapper and emit the raw inner packet directly (0 extra bytes).
    internal static class StateFrameCoalesceWire
    {
        public const byte Message = 0x2C;
        public const byte FormatVersion = 1;
        public const int HeaderSize = 8;
        public const int LengthPrefixSize = 2;
        public const int MinSubPacketBytes = 8;
        public const int MaxInnerPayload = WireProtocol.MaxInnerPayload; // 1164
        public const int MaxSubPacketBytes = MaxInnerPayload - HeaderSize - LengthPrefixSize; // 1154
        // Only small State packets (< 576 B) enter the coalescing buffer so at least 2 can share a 1164 B batch.
        public const int CoalesceThresholdBytes = 576;
        public const int MaxSubPackets = 64;
        private const byte MsgPlayerStateOpcode = 0x01;
        private const byte MsgProjectileSnapshotOpcode = 0x30;
        private const byte MsgPlayerShotsOpcode = 0x77;

        internal struct CoalescedSubPacket
        {
            public int Offset;
            public int Length;
            public byte Opcode;
        }

        internal static bool IsEligible(byte[] inner, int offset, int length)
        {
            if (inner == null || offset < 0 || length < MinSubPacketBytes || length >= CoalesceThresholdBytes)
                return false;
            if (offset > inner.Length - length) return false;
            if (!HasMagic(inner, offset)) return false;

            byte opcode = inner[offset + 4];
            if (!IsAllowedSubOpcode(opcode)) return false;
            if (opcode == MsgProjectileSnapshotOpcode || opcode == MsgPlayerShotsOpcode) return false;

            return true;
        }

        internal static bool IsAllowedSubOpcode(byte opcode)
        {
            if (opcode == WireProtocol.MsgWorldEnvelope
                || opcode == Message
                || opcode == MsgPlayerStateOpcode)
                return false;

            TransportOpcodePolicy policy;
            if (!EtgMultiplayerTransportPolicy.TryGet(opcode, out policy)) return false;
            if (policy.Channel != ChannelId.State || policy.Delivery != DeliveryKind.UnreliableNoDelay)
                return false;

            return WireProtocol.ScopeOf(opcode) == WireProtocol.ScopeFloor;
        }

        internal static bool IsValidPacket(byte[] data, int offset, int length)
        {
            int count;
            return ValidateAndScan(data, offset, length, null, out count);
        }

        internal static bool TryUnpackSlices(byte[] data, int offset, int length,
            CoalescedSubPacket[] output, out int count)
        {
            count = 0;
            if (output == null || output.Length == 0) return false;
            int verifiedCount;
            if (!ValidateAndScan(data, offset, length, null, out verifiedCount)) return false;
            if (verifiedCount > output.Length) return false;
            return ValidateAndScan(data, offset, length, output, out count);
        }

        private static bool ValidateAndScan(byte[] data, int offset, int length,
            CoalescedSubPacket[] output, out int count)
        {
            count = 0;
            if (data == null || offset < 0 || length < HeaderSize || length > MaxInnerPayload)
                return false;
            if (offset > data.Length - length) return false;
            if (!HasMagic(data, offset)) return false;
            if (data[offset + 4] != Message) return false;
            if (data[offset + 5] != FormatVersion) return false;

            int declaredCount = data[offset + 6];
            if (declaredCount < 2 || declaredCount > MaxSubPackets) return false;
            if (data[offset + 7] != 0) return false;

            int end = offset + length;
            int pos = offset + HeaderSize;
            for (int i = 0; i < declaredCount; i++)
            {
                if (pos > end - LengthPrefixSize) return false;
                int subLen = data[pos] | (data[pos + 1] << 8);
                pos += LengthPrefixSize;
                if (subLen < MinSubPacketBytes || subLen > MaxSubPacketBytes || pos > end - subLen)
                    return false;
                if (!HasMagic(data, pos)) return false;

                byte subOpcode = data[pos + 4];
                if (!IsAllowedSubOpcode(subOpcode)) return false;
                if ((subOpcode == MsgProjectileSnapshotOpcode || subOpcode == MsgPlayerShotsOpcode)
                    && (data[pos + 6] & 0x80) != 0)
                    return false;

                if (output != null)
                {
                    output[i].Offset = pos;
                    output[i].Length = subLen;
                    output[i].Opcode = subOpcode;
                }
                pos += subLen;
            }

            if (pos != end) return false;
            count = declaredCount;
            return true;
        }

        internal static bool HasMagic(byte[] data, int offset)
        {
            return data[offset] == (byte)(WireProtocol.Magic & 0xFF)
                && data[offset + 1] == (byte)((WireProtocol.Magic >> 8) & 0xFF)
                && data[offset + 2] == (byte)((WireProtocol.Magic >> 16) & 0xFF)
                && data[offset + 3] == (byte)((WireProtocol.Magic >> 24) & 0xFF);
        }

        internal static void WriteHeader(byte[] buffer, int offset, int subCount)
        {
            buffer[offset] = (byte)(WireProtocol.Magic & 0xFF);
            buffer[offset + 1] = (byte)((WireProtocol.Magic >> 8) & 0xFF);
            buffer[offset + 2] = (byte)((WireProtocol.Magic >> 16) & 0xFF);
            buffer[offset + 3] = (byte)((WireProtocol.Magic >> 24) & 0xFF);
            buffer[offset + 4] = Message;
            buffer[offset + 5] = FormatVersion;
            buffer[offset + 6] = (byte)subCount;
            buffer[offset + 7] = 0;
        }
    }

    // Per-peer zero-GC frame-end State packet coalescer with per-frame unreliable packet rate cap.
    internal sealed class StateFrameCoalescer
    {
        internal const int MaxTrackedPeers = 8;
        internal const int DefaultMaxUnreliablePacketsPerFlush = 16;

        internal delegate SendResult SliceSendCallback(PeerHandle peer, TransportSendPolicy policy,
            byte[] buffer, int offset, int count);

        internal delegate void BatchCompletionCallback(PeerHandle peer, TransportSendPolicy policy,
            byte[] buffer, int count, SendResult result);

        private sealed class PeerSlot
        {
            public bool InUse;
            public PeerHandle Peer;
            public ushort Floor;
            public uint SessionEpoch;
            public Guid WireSessionId;
            public readonly byte[] WireSessionIdBytes = new byte[16];
            public bool HasCachedSessionId;
            public uint OriginBindingId;

            // Pre-allocated 1164 B inner coalescing buffer & 1200 B enveloped datagram buffer.
            public readonly byte[] InnerBuffer = new byte[WireProtocol.MaxInnerPayload];
            public readonly byte[] EnvelopeBuffer = new byte[WireProtocol.DatagramBudget];
            public int SubCount;
            public int WritePos;
            public int FirstSubLength;
            public bool HasRealtimeState;

            // Per-frame anti-backlog protection (inspired by MaxPacketsPerFlush).
            public int UnreliableSentThisFrame;
            public int UnreliableDroppedThisFrame;
            public int UnreliableDroppedLastFrame;
            public long UnreliableDroppedTotal;
            public bool FrameDropTriggered;
        }

        private static readonly TransportSendPolicy StatePolicy = new TransportSendPolicy
        {
            Channel = ChannelId.State,
            Delivery = DeliveryKind.UnreliableNoDelay,
        };

        private readonly PeerSlot[] slots = new PeerSlot[MaxTrackedPeers];
        private readonly SteamSocketSend[] flushBatch = new SteamSocketSend[MaxTrackedPeers];
        private readonly PeerSlot[] flushBatchSlots = new PeerSlot[MaxTrackedPeers];
        private readonly int[] flushBatchSubCounts = new int[MaxTrackedPeers];
        private int maxUnreliablePacketsPerFlush = DefaultMaxUnreliablePacketsPerFlush;

        // Observability counters (read-only diagnostics & adaptive throttling inputs).
        public long SubPacketsBuffered;
        public long SubPacketsCoalescedTotal;
        public long CoalescedDatagramsSent;
        public long DirectRawDatagramsSent;
        public long EnvelopeBytesSaved;
        public long RateCapDrops;
        public long SdkDrops;
        public int LastFrameDroppedCount;

        internal StateFrameCoalescer()
            : this(DefaultMaxUnreliablePacketsPerFlush)
        {
        }

        internal StateFrameCoalescer(int maxUnreliablePerFlush)
        {
            maxUnreliablePacketsPerFlush = maxUnreliablePerFlush < 0 ? 0 : maxUnreliablePerFlush;
            for (int i = 0; i < MaxTrackedPeers; i++)
                slots[i] = new PeerSlot();
        }

        internal int MaxUnreliablePacketsPerFlush
        {
            get { return maxUnreliablePacketsPerFlush; }
            set { maxUnreliablePacketsPerFlush = value < 0 ? 0 : value; }
        }

        internal bool TryEnqueue(PeerHandle peer, byte[] inner, int innerOffset, int innerLength,
            ushort floor, uint sessionEpoch, Guid wireSessionId, uint originBindingId,
            SliceSendCallback immediateFlushSend)
        {
            if (!peer.IsValid || !StateFrameCoalesceWire.IsEligible(inner, innerOffset, innerLength))
                return false;

            PeerSlot slot = GetOrCreateSlot(peer);
            if (slot == null) return false;

            // If buffered data belongs to different envelope metadata (floor/epoch/session/origin), flush first.
            if (slot.SubCount > 0 && !MatchesEnvelope(slot, floor, sessionEpoch, wireSessionId, originBindingId))
            {
                FlushSingleSlot(slot, immediateFlushSend);
            }

            // If adding this sub-packet would overflow the 1164 B inner budget or MaxSubPackets, flush first.
            int entrySize = StateFrameCoalesceWire.LengthPrefixSize + innerLength;
            if (slot.SubCount > 0 && (slot.SubCount >= StateFrameCoalesceWire.MaxSubPackets
                || slot.WritePos + entrySize > WireProtocol.MaxInnerPayload))
            {
                FlushSingleSlot(slot, immediateFlushSend);
            }

            if (slot.SubCount == 0)
            {
                slot.Floor = floor;
                slot.SessionEpoch = sessionEpoch;
                SetSessionId(slot, wireSessionId);
                slot.OriginBindingId = originBindingId;
                slot.WritePos = StateFrameCoalesceWire.HeaderSize;
                slot.FirstSubLength = innerLength;
                slot.HasRealtimeState = false;
            }

            int pos = slot.WritePos;
            slot.InnerBuffer[pos] = (byte)(innerLength & 0xFF);
            slot.InnerBuffer[pos + 1] = (byte)((innerLength >> 8) & 0xFF);
            Buffer.BlockCopy(inner, innerOffset, slot.InnerBuffer, pos + StateFrameCoalesceWire.LengthPrefixSize, innerLength);
            slot.WritePos = pos + entrySize;
            slot.SubCount++;
            slot.HasRealtimeState |= EtgMultiplayerTransportPolicy.IsRealtimeState(inner[innerOffset + 4]);
            SubPacketsBuffered++;
            return true;
        }

        // Flushes all pending per-peer State buffers at frame end and resets per-frame rate-cap counters.
        // Uses IReadySendBatch (single P/Invoke across peers) when available and >= 2 peers are ready.
        internal void FlushFrame(SliceSendCallback singleSend, IReadySendBatch readyBatch,
            BatchCompletionCallback batchCompletion)
        {
            int ready = 0;
            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                PeerSlot slot = slots[i];
                if (!slot.InUse || slot.SubCount <= 0) continue;

                if (IsSlotRateCapped(slot))
                {
                    RecordSlotRateCapDrop(slot);
                    slot.SubCount = 0;
                    slot.WritePos = StateFrameCoalesceWire.HeaderSize;
                    slot.FirstSubLength = 0;
                    continue;
                }

                int subCount = slot.SubCount;
                int datagramLen = BuildEnvelopedDatagram(slot);
                slot.SubCount = 0;
                slot.WritePos = StateFrameCoalesceWire.HeaderSize;
                slot.FirstSubLength = 0;

                if (readyBatch != null)
                {
                    flushBatch[ready] = new SteamSocketSend
                    {
                        Peer = slot.Peer,
                        Policy = StatePolicy,
                        Buffer = slot.EnvelopeBuffer,
                        Offset = 0,
                        Count = datagramLen,
                    };
                    flushBatchSlots[ready] = slot;
                    flushBatchSubCounts[ready] = subCount;
                    ready++;
                }
                else
                {
                    SendResult result = singleSend != null
                        ? singleSend(slot.Peer, StatePolicy, slot.EnvelopeBuffer, 0, datagramLen)
                        : SendResult.NotConnected;
                    RecordFlushOutcome(slot, subCount, datagramLen, result);
                }
            }

            if (ready > 0)
            {
                if (ready == 1 && singleSend != null)
                {
                    // Single peer: avoid batch array overhead, go straight through singleSend.
                    PeerSlot slot = flushBatchSlots[0];
                    int count = flushBatch[0].Count;
                    int subCount = flushBatchSubCounts[0];
                    SendResult result = singleSend(slot.Peer, StatePolicy, slot.EnvelopeBuffer, 0, count);
                    RecordFlushOutcome(slot, subCount, count, result);
                    flushBatch[0] = default(SteamSocketSend);
                    flushBatchSlots[0] = null;
                }
                else
                {
                    try
                    {
                        readyBatch.TrySendBatch(flushBatch, ready);
                        for (int j = 0; j < ready; j++)
                        {
                            PeerSlot slot = flushBatchSlots[j];
                            int datagramLen = flushBatch[j].Count;
                            SendResult result = flushBatch[j].Result;
                            RecordFlushOutcome(slot, flushBatchSubCounts[j], datagramLen, result);
                            if (batchCompletion != null)
                                batchCompletion(slot.Peer, StatePolicy, slot.EnvelopeBuffer, datagramLen, result);
                        }
                    }
                    finally
                    {
                        for (int j = 0; j < ready; j++)
                        {
                            flushBatch[j] = default(SteamSocketSend);
                            flushBatchSlots[j] = null;
                        }
                    }
                }
            }

            EndFrameCounters();
        }

        internal void FlushPeer(PeerHandle peer, SliceSendCallback singleSend)
        {
            PeerSlot slot = FindSlot(peer);
            if (slot != null && slot.SubCount > 0)
                FlushSingleSlot(slot, singleSend);
        }

        internal void RemovePeer(PeerHandle peer)
        {
            PeerSlot slot = FindSlot(peer);
            if (slot == null) return;
            slot.InUse = false;
            slot.Peer = default(PeerHandle);
            slot.SubCount = 0;
            slot.WritePos = StateFrameCoalesceWire.HeaderSize;
            slot.FirstSubLength = 0;
            slot.UnreliableSentThisFrame = 0;
            slot.UnreliableDroppedThisFrame = 0;
            slot.UnreliableDroppedLastFrame = 0;
            slot.UnreliableDroppedTotal = 0;
            slot.FrameDropTriggered = false;
        }

        internal void Clear()
        {
            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                PeerSlot slot = slots[i];
                slot.InUse = false;
                slot.Peer = default(PeerHandle);
                slot.SubCount = 0;
                slot.WritePos = StateFrameCoalesceWire.HeaderSize;
                slot.FirstSubLength = 0;
                slot.UnreliableSentThisFrame = 0;
                slot.UnreliableDroppedThisFrame = 0;
                slot.UnreliableDroppedLastFrame = 0;
                slot.UnreliableDroppedTotal = 0;
                slot.FrameDropTriggered = false;
            }
            LastFrameDroppedCount = 0;
        }

        internal int PendingSubPacketsFor(PeerHandle peer)
        {
            PeerSlot slot = FindSlot(peer);
            return slot == null ? 0 : slot.SubCount;
        }

        internal bool TryGetPeerDropStats(PeerHandle peer, out int lastFrameDrops, out long totalDrops)
        {
            PeerSlot slot = FindSlot(peer);
            if (slot == null)
            {
                lastFrameDrops = 0;
                totalDrops = 0;
                return false;
            }
            lastFrameDrops = slot.UnreliableDroppedLastFrame;
            totalDrops = slot.UnreliableDroppedTotal;
            return true;
        }

        private void FlushSingleSlot(PeerSlot slot, SliceSendCallback singleSend)
        {
            if (slot.SubCount <= 0) return;

            if (IsSlotRateCapped(slot))
            {
                RecordSlotRateCapDrop(slot);
                slot.SubCount = 0;
                slot.WritePos = StateFrameCoalesceWire.HeaderSize;
                slot.FirstSubLength = 0;
                return;
            }

            int subCount = slot.SubCount;
            int datagramLen = BuildEnvelopedDatagram(slot);
            slot.SubCount = 0;
            slot.WritePos = StateFrameCoalesceWire.HeaderSize;
            slot.FirstSubLength = 0;

            SendResult result = singleSend != null
                ? singleSend(slot.Peer, StatePolicy, slot.EnvelopeBuffer, 0, datagramLen)
                : SendResult.NotConnected;
            RecordFlushOutcome(slot, subCount, datagramLen, result);
        }

        private bool IsSlotRateCapped(PeerSlot slot)
        {
            return !slot.HasRealtimeState && (slot.FrameDropTriggered
                || (maxUnreliablePacketsPerFlush > 0 && slot.UnreliableSentThisFrame >= maxUnreliablePacketsPerFlush));
        }

        private void RecordSlotRateCapDrop(PeerSlot slot)
        {
            slot.UnreliableDroppedThisFrame++;
            slot.UnreliableDroppedTotal++;
            RateCapDrops++;
        }

        private void RecordFlushOutcome(PeerSlot slot, int subCount, int datagramLen, SendResult result)
        {
            if (result == SendResult.Sent || result == SendResult.BufferConsumed)
            {
                if (!slot.HasRealtimeState) slot.UnreliableSentThisFrame++;
                if (subCount == 1)
                {
                    DirectRawDatagramsSent++;
                }
                else
                {
                    CoalescedDatagramsSent++;
                    SubPacketsCoalescedTotal += subCount;
                    // Saved bytes vs sending subCount separate WorldEnvelopes:
                    // Uncoalesced overhead = subCount * 36 B; coalesced overhead = 36 + 8 + subCount * 2 B.
                    int saved = (subCount - 1) * WireProtocol.EnvelopeSize
                        - StateFrameCoalesceWire.HeaderSize
                        - subCount * StateFrameCoalesceWire.LengthPrefixSize;
                    if (saved > 0) EnvelopeBytesSaved += saved;
                }
            }
            else if (result == SendResult.Dropped || result == SendResult.WouldBlock)
            {
                if (!slot.HasRealtimeState) slot.FrameDropTriggered = true;
                slot.UnreliableDroppedThisFrame++;
                slot.UnreliableDroppedTotal++;
                SdkDrops++;
            }
        }

        private void EndFrameCounters()
        {
            int frameDrops = 0;
            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                PeerSlot slot = slots[i];
                if (!slot.InUse) continue;
                slot.UnreliableDroppedLastFrame = slot.UnreliableDroppedThisFrame;
                frameDrops += slot.UnreliableDroppedThisFrame;
                slot.UnreliableSentThisFrame = 0;
                slot.UnreliableDroppedThisFrame = 0;
                slot.FrameDropTriggered = false;
            }
            LastFrameDroppedCount = frameDrops;
        }

        private static int BuildEnvelopedDatagram(PeerSlot slot)
        {
            int innerLen;
            if (slot.SubCount == 1)
            {
                // Single packet in frame: bypass 0x2C wrapper completely (0 extra bytes).
                innerLen = slot.FirstSubLength;
                WriteEnvelopeHeaderZeroAlloc(slot.EnvelopeBuffer, WireProtocol.ScopeFloor, slot.Floor,
                    slot.SessionEpoch, slot.WireSessionIdBytes, slot.OriginBindingId, innerLen);
                Buffer.BlockCopy(slot.InnerBuffer,
                    StateFrameCoalesceWire.HeaderSize + StateFrameCoalesceWire.LengthPrefixSize,
                    slot.EnvelopeBuffer, WireProtocol.EnvelopeSize, innerLen);
            }
            else
            {
                innerLen = slot.WritePos;
                StateFrameCoalesceWire.WriteHeader(slot.InnerBuffer, 0, slot.SubCount);
                WriteEnvelopeHeaderZeroAlloc(slot.EnvelopeBuffer, WireProtocol.ScopeFloor, slot.Floor,
                    slot.SessionEpoch, slot.WireSessionIdBytes, slot.OriginBindingId, innerLen);
                Buffer.BlockCopy(slot.InnerBuffer, 0,
                    slot.EnvelopeBuffer, WireProtocol.EnvelopeSize, innerLen);
            }
            return WireProtocol.EnvelopeSize + innerLen;
        }

        private static void WriteEnvelopeHeaderZeroAlloc(byte[] packet, byte scope, ushort floor,
            uint sessionEpoch, byte[] wireSessionIdBytes, uint originBindingId, int innerLength)
        {
            packet[WireProtocol.OffsetMagic] = (byte)(WireProtocol.Magic & 0xFF);
            packet[WireProtocol.OffsetMagic + 1] = (byte)((WireProtocol.Magic >> 8) & 0xFF);
            packet[WireProtocol.OffsetMagic + 2] = (byte)((WireProtocol.Magic >> 16) & 0xFF);
            packet[WireProtocol.OffsetMagic + 3] = (byte)((WireProtocol.Magic >> 24) & 0xFF);
            packet[WireProtocol.OffsetEnvelopeType] = WireProtocol.MsgWorldEnvelope;
            packet[WireProtocol.OffsetScope] = scope;
            packet[WireProtocol.OffsetFloor] = (byte)floor;
            packet[WireProtocol.OffsetFloor + 1] = (byte)(floor >> 8);
            packet[WireProtocol.OffsetSessionEpoch] = (byte)sessionEpoch;
            packet[WireProtocol.OffsetSessionEpoch + 1] = (byte)(sessionEpoch >> 8);
            packet[WireProtocol.OffsetSessionEpoch + 2] = (byte)(sessionEpoch >> 16);
            packet[WireProtocol.OffsetSessionEpoch + 3] = (byte)(sessionEpoch >> 24);
            Buffer.BlockCopy(wireSessionIdBytes, 0, packet, WireProtocol.OffsetWireSessionId, 16);
            packet[WireProtocol.OffsetOriginBinding] = (byte)originBindingId;
            packet[WireProtocol.OffsetOriginBinding + 1] = (byte)(originBindingId >> 8);
            packet[WireProtocol.OffsetOriginBinding + 2] = (byte)(originBindingId >> 16);
            packet[WireProtocol.OffsetOriginBinding + 3] = (byte)(originBindingId >> 24);
            packet[WireProtocol.OffsetInnerLength] = (byte)innerLength;
            packet[WireProtocol.OffsetInnerLength + 1] = (byte)(innerLength >> 8);
            packet[WireProtocol.OffsetReserved] = (byte)WireProtocol.ReservedMustBeZero;
            packet[WireProtocol.OffsetReserved + 1] = (byte)(WireProtocol.ReservedMustBeZero >> 8);
        }

        private static bool MatchesEnvelope(PeerSlot slot, ushort floor, uint sessionEpoch,
            Guid wireSessionId, uint originBindingId)
        {
            return slot.Floor == floor
                && slot.SessionEpoch == sessionEpoch
                && slot.OriginBindingId == originBindingId
                && slot.WireSessionId.Equals(wireSessionId);
        }

        private static void SetSessionId(PeerSlot slot, Guid wireSessionId)
        {
            if (slot.HasCachedSessionId && slot.WireSessionId.Equals(wireSessionId)) return;
            slot.WireSessionId = wireSessionId;
            byte[] bytes = wireSessionId.ToByteArray();
            Buffer.BlockCopy(bytes, 0, slot.WireSessionIdBytes, 0, 16);
            slot.HasCachedSessionId = true;
        }

        private PeerSlot FindSlot(PeerHandle peer)
        {
            int targetId = peer.id;
            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                PeerSlot slot = slots[i];
                if (slot.InUse && slot.Peer.id == targetId) return slot;
            }
            return null;
        }

        private PeerSlot GetOrCreateSlot(PeerHandle peer)
        {
            int targetId = peer.id;
            PeerSlot free = null;
            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                PeerSlot slot = slots[i];
                if (slot.InUse)
                {
                    if (slot.Peer.id == targetId) return slot;
                }
                else if (free == null)
                {
                    free = slot;
                }
            }
            if (free != null)
            {
                free.InUse = true;
                free.Peer = peer;
                free.SubCount = 0;
                free.WritePos = StateFrameCoalesceWire.HeaderSize;
                free.FirstSubLength = 0;
                free.UnreliableSentThisFrame = 0;
                free.UnreliableDroppedThisFrame = 0;
                free.UnreliableDroppedLastFrame = 0;
                free.UnreliableDroppedTotal = 0;
                free.FrameDropTriggered = false;
            }
            return free;
        }
    }
}
