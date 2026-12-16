using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgSellControl = 0x64;
        private const byte SellBeginAck = 1, SellPitStage = 2, SellPitAck = 3;
        private readonly Dictionary<int, byte[]> sellPickupRemovals = new Dictionary<int, byte[]>();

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

        private static bool IsCompleteSellControlPacket(byte[] packet)
        {
            if (packet.Length < 24 || packet[7] != ProtocolRevision || BitConverter.ToInt32(packet, 8) <= 0) return false;
            uint revision = BitConverter.ToUInt32(packet, 12);
            if (packet[6] == SellBeginAck) return packet.Length == 24 && revision == 1;
            if (packet[6] == SellPitAck) return packet.Length == 24 && revision >= 1 && revision <= 3;
            if (packet[6] != SellPitStage || packet.Length != 40 || revision < 1 || revision > 3
                || packet[24] != EnvironmentTriggered || packet[25] != EnvironmentSellPit) return false;
            float phase = BitConverter.ToSingle(packet, 28);
            return IsFinite(BitConverter.ToSingle(packet, 16)) && IsFinite(BitConverter.ToSingle(packet, 20))
                && (phase == 1f || phase == 2f || phase == 3f);
        }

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

        private void SendSellControlAck(byte kind, int id, uint revision)
        {
            byte[] packet = BuildPickupControl(MsgSellControl, id);
            packet[6] = kind;
            packet[7] = ProtocolRevision;
            new SellDeliveryWord { UInt = revision }.Write(packet, 12);
            SendWorldPacket(packet, manualPeer);
        }

        private void HandleSellControl(byte[] packet, PeerHandle source)
        {
            int id = BitConverter.ToInt32(packet, 8);
            uint revision = BitConverter.ToUInt32(packet, 12);
            if (IsClient)
            {
                if (packet[6] != SellPitStage) return;
                SellPitReplay replay;
                if (!sellPitReplays.TryGetValue(id, out replay))
                {
                    replay = new SellPitReplay();
                    sellPitReplays.Add(id, replay);
                }
                if (revision <= replay.revision)
                {
                    if (!replay.awaitingAck) SendSellControlAck(SellPitAck, id, replay.revision);
                    return;
                }
                replay.pending[revision] = packet;
                return;
            }
            Peer peer;
            if (!hosting || !peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0) return;
            if (packet[6] == SellBeginAck)
            {
                SellPickupPresentation sale;
                if (sellPickupPresentations.TryGetValue(id, out sale) && sale.recipients.Contains(peer.originBinding))
                    sale.acknowledged.Add(peer.originBinding);
            }
            else if (packet[6] == SellPitAck)
            {
                SellPitDelivery delivery;
                uint previous;
                if (sellPitDeliveries.TryGetValue(id, out delivery) && delivery.acknowledged.TryGetValue(peer.originBinding, out previous)
                    && revision > previous && revision <= delivery.stages.Count)
                    delivery.acknowledged[peer.originBinding] = revision;
            }
        }

        private bool DeferSellPickupRemoval(int id, byte[] packet)
        {
            if (packet[23] != 1 || BitConverter.ToUInt16(packet, 5) != myFloor) return false;
            SellPickupPresentation sale;
            if (sellPickupPresentations.TryGetValue(id, out sale) && sale.beginAcknowledged && sale.displayScale <= 0.01f)
            {
                sellPickupRemovals.Remove(id);
                if (sale.owner == participantId)
                {
                    GameObject target = GameObject.FindGameObjectWithTag("SellCellController");
                    SellCellController seller = target != null ? target.GetComponent<SellCellController>() : null;
                    if (seller != null) seller.SellPitDweller.SendPlaymakerEvent("playerSoldSomething");
                }
                return false;
            }
            sellPickupRemovals[id] = packet;
            pendingPickupSpawns.Remove(id);
            pickupSpawnRetryAt.Remove(id);
            NetPickup entry;
            if (netPickupsById.TryGetValue(id, out entry) && entry.pickup != null)
            {
                entry.pickup.IsBeingSold = true;
                DetachPickupInteraction(entry.pickup);
            }
            return true;
        }

        private void SendPickupOutcomePacket(byte[] packet, Peer peer)
        {
            int id = BitConverter.ToInt32(packet, 8);
            PickupOutcome outcome = pickupOutcomes[id];
            if (!outcome.beneficiaries.Contains(peer.participantId))
            {
                if (outcome.removalPacket == null)
                {
                    outcome.removalPacket = (byte[])outcome.packet.Clone();
                    outcome.removalPacket[22] = byte.MaxValue;
                    Array.Clear(outcome.removalPacket, 24, 16);
                }
                packet = outcome.removalPacket;
            }
            SellPickupPresentation sale;
            if (sellPickupPresentations.TryGetValue(id, out sale)
                && sale.recipients.Contains(peer.originBinding))
            {
                packet = (byte[])packet.Clone();
                packet[23] = 1;
                new SellDeliveryWord { Short = (ushort)hostFloorCounter }.Write16(packet, 5);
            }
            SendRunPacket(packet, peer.handle);
        }

        private void QueueSellPitStage(EnvironmentState state)
        {
            SellPitDelivery delivery;
            if (!sellPitDeliveries.TryGetValue(state.id, out delivery))
            {
                delivery = new SellPitDelivery();
                foreach (Peer peer in peers.Values)
                    if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout) delivery.acknowledged[peer.originBinding] = 0;
                sellPitDeliveries.Add(state.id, delivery);
            }
            byte[] packet = new byte[40];
            new SellDeliveryWord { UInt = unchecked((uint)Magic) }.Write(packet, 0);
            packet[4] = MsgSellControl;
            packet[6] = SellPitStage;
            packet[7] = ProtocolRevision;
            new SellDeliveryWord { Int = state.id }.Write(packet, 8);
            new SellDeliveryWord { UInt = state.revision }.Write(packet, 12);
            new SellDeliveryWord { Float = state.position.x }.Write(packet, 16);
            new SellDeliveryWord { Float = state.position.y }.Write(packet, 20);
            packet[24] = EnvironmentTriggered;
            packet[25] = EnvironmentSellPit;
            new SellDeliveryWord { Float = state.hitPoints }.Write(packet, 28);
            delivery.stages.Add(packet);
            delivery.nextSend = 0f;
        }

        private void SendSellPitSnapshot(EnvironmentState state, byte[] packet)
        {
            if (state.hitPoints != 3f) return;
            SellPitDelivery delivery;
            sellPitDeliveries.TryGetValue(state.id, out delivery);
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout
                    && (delivery == null || !delivery.acknowledged.ContainsKey(peer.originBinding)))
                    SendWorldPacket(packet, peer.handle);
        }

        private void TickSellPitDelivery()
        {
            if (!IsClient)
            {
                foreach (SellPitDelivery delivery in sellPitDeliveries.Values)
                {
                    if (Time.unscaledTime < delivery.nextSend) continue;
                    delivery.nextSend = Time.unscaledTime + PickupRetryInterval;
                    foreach (Peer peer in peers.Values)
                    {
                        uint acknowledged;
                        if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout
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
                    SendSellControlAck(SellPitAck, pair.Key, replay.revision);
                    replay.awaitingAck = false;
                }
                byte[] packet;
                if (!replay.pending.TryGetValue(replay.revision + 1, out packet)) continue;
                HandleSellPitState(packet);
                EnvironmentState state = environmentState.environmentStates[pair.Key];
                if (!state.terminalTrigger) ApplySellPitState(state);
                if (!state.terminalTrigger) continue;
                replay.revision++;
                replay.pending.Remove(replay.revision);
                replay.hold = state.hitPoints == 2f ? 0.25f : 0f;
                replay.awaitingAck = true;
            }
        }
    }
}
