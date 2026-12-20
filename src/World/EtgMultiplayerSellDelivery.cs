using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using EnvironmentState = EtgMultiplayer.EtgMultiplayerPlugin.EnvironmentState;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;

namespace EtgMultiplayer
{
    internal sealed class SellDeliveryChannel
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const uint Magic = WireProtocol.Magic;

        internal interface IHost
        {
            Dictionary<PeerHandle, Peer>.ValueCollection Peers { get; }
            PeerHandle AckTarget { get; }
            byte[] NewControl(int id);
            bool TryApplyStage(int id, byte[] packet, out float phase);
        }

        private readonly IHost host;
        private readonly Action<byte[], PeerHandle> SendWorldPacket;

        internal SellDeliveryChannel(IHost host, Action<byte[], PeerHandle> sendWorldPacket)
        {
            this.host = host;
            this.SendWorldPacket = sendWorldPacket;
        }

        private sealed class SellPitDelivery
        {
            public readonly List<byte[]> stages = new List<byte[]>();
            public readonly Dictionary<uint, uint> acknowledged = new Dictionary<uint, uint>();
            public float nextSend;
        }

        private sealed class SellPitReplay
        {
            public readonly SortedDictionary<uint, byte[]> pending = new SortedDictionary<uint, byte[]>();
            public uint revision;
            public float hold;
            public bool awaitingAck;
            public int frame = -1;
        }

        private readonly Dictionary<int, SellPitDelivery> sellPitDeliveries = new Dictionary<int, SellPitDelivery>();
        private readonly Dictionary<int, SellPitReplay> sellPitReplays = new Dictionary<int, SellPitReplay>();

        [StructLayout(LayoutKind.Explicit)]
        private struct SellDeliveryWord
        {
            [FieldOffset(0)] public ushort Short;
            [FieldOffset(0)] public int Int;
            [FieldOffset(0)] public uint UInt;
            [FieldOffset(0)] public float Float;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write16(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
            }

            public void Write(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        internal void SendSellControlAck(byte kind, int id, uint revision)
        {
            byte[] packet = host.NewControl(id);
            packet[6] = kind;
            packet[7] = ProtocolRevision;
            new SellDeliveryWord { UInt = revision }.Write(packet, 12);
            SendWorldPacket(packet, host.AckTarget);
        }

        internal void ReceiveStage(int id, uint revision, byte[] packet)
        {
            SellPitReplay replay;
            if (!sellPitReplays.TryGetValue(id, out replay))
            {
                replay = new SellPitReplay();
                sellPitReplays.Add(id, replay);
            }
            if (revision <= replay.revision)
            {
                if (!replay.awaitingAck) SendSellControlAck(SellWire.PitAck, id, replay.revision);
                return;
            }
            replay.pending[revision] = packet;
        }

        internal void AcknowledgeStage(int id, uint binding, uint revision)
        {
            SellPitDelivery delivery;
            uint previous;
            if (sellPitDeliveries.TryGetValue(id, out delivery) && delivery.acknowledged.TryGetValue(binding, out previous)
                && revision > previous && revision <= delivery.stages.Count)
                delivery.acknowledged[binding] = revision;
        }

        internal static byte[] OutcomeForRecipient(byte[] packet, byte[] original, ref byte[] removalPacket,
            bool beneficiary, bool saleRecipient, int hostFloorCounter)
        {
            if (!beneficiary)
            {
                if (removalPacket == null)
                {
                    removalPacket = (byte[])original.Clone();
                    removalPacket[22] = byte.MaxValue;
                    Array.Clear(removalPacket, 24, 16);
                }
                packet = removalPacket;
            }
            if (saleRecipient)
            {
                packet = (byte[])packet.Clone();
                packet[23] = 1;
                new SellDeliveryWord { Short = (ushort)hostFloorCounter }.Write16(packet, 5);
            }
            return packet;
        }

        internal void QueueSellPitStage(EnvironmentState state, float peerTimeout)
        {
            SellPitDelivery delivery;
            if (!sellPitDeliveries.TryGetValue(state.id, out delivery))
            {
                delivery = new SellPitDelivery();
                foreach (Peer peer in host.Peers)
                    if (peer.assignedSlot > 0 && peer.lastRx < peerTimeout) delivery.acknowledged[peer.originBinding] = 0;
                sellPitDeliveries.Add(state.id, delivery);
            }
            byte[] packet = new byte[40];
            new SellDeliveryWord { UInt = unchecked((uint)Magic) }.Write(packet, 0);
            packet[4] = SellWire.Control;
            packet[6] = SellWire.PitStage;
            packet[7] = ProtocolRevision;
            new SellDeliveryWord { Int = state.id }.Write(packet, 8);
            new SellDeliveryWord { UInt = state.revision }.Write(packet, 12);
            new SellDeliveryWord { Float = state.position.x }.Write(packet, 16);
            new SellDeliveryWord { Float = state.position.y }.Write(packet, 20);
            packet[24] = EnvironmentWire.Triggered;
            packet[25] = EnvironmentWire.SellPit;
            new SellDeliveryWord { Float = state.hitPoints }.Write(packet, 28);
            delivery.stages.Add(packet);
            delivery.nextSend = 0f;
        }

        internal void SendSellPitSnapshot(EnvironmentState state, byte[] packet, float peerTimeout)
        {
            if (state.hitPoints != 3f) return;
            SellPitDelivery delivery;
            sellPitDeliveries.TryGetValue(state.id, out delivery);
            foreach (Peer peer in host.Peers)
                if (peer.assignedSlot > 0 && peer.lastRx < peerTimeout
                    && (delivery == null || !delivery.acknowledged.ContainsKey(peer.originBinding)))
                    SendWorldPacket(packet, peer.handle);
        }

        internal void TickSellPitDelivery(bool isClient, float peerTimeout, float retryInterval)
        {
            if (!isClient)
            {
                foreach (SellPitDelivery delivery in sellPitDeliveries.Values)
                {
                    if (Time.unscaledTime < delivery.nextSend) continue;
                    delivery.nextSend = Time.unscaledTime + retryInterval;
                    foreach (Peer peer in host.Peers)
                    {
                        uint acknowledged;
                        if (peer.assignedSlot > 0 && peer.lastRx < peerTimeout
                            && delivery.acknowledged.TryGetValue(peer.originBinding, out acknowledged)
                            && acknowledged < delivery.stages.Count)
                            SendWorldPacket(delivery.stages[(int)acknowledged], peer.handle);
                    }
                }
                return;
            }
            foreach (KeyValuePair<int, SellPitReplay> pair in sellPitReplays)
            {
                SellPitReplay replay = pair.Value;
                if (replay.frame == Time.frameCount) continue;
                replay.frame = Time.frameCount;
                if (replay.awaitingAck)
                {
                    replay.hold -= BraveTime.DeltaTime;
                    if (replay.hold > 0f) continue;
                    SendSellControlAck(SellWire.PitAck, pair.Key, replay.revision);
                    replay.awaitingAck = false;
                }
                byte[] packet;
                if (!replay.pending.TryGetValue(replay.revision + 1, out packet)) continue;
                float phase;
                if (!host.TryApplyStage(pair.Key, packet, out phase)) continue;
                replay.revision++;
                replay.pending.Remove(replay.revision);
                replay.hold = phase == 2f ? 0.25f : 0f;
                replay.awaitingAck = true;
            }
        }

        internal void Clear()
        {
            sellPitDeliveries.Clear();
            sellPitReplays.Clear();
        }
    }
}
