using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    using GunSoulWorldRecoveryPort = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulWorldRecoveryPort;
    using GunSoulWorldTransfer = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulWorldTransfer;
    using GunSoulWorldObject = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulWorldObject;
    using GunSoulWorldReceipt = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulWorldReceipt;
    using GunSoulRecoveryPeer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;

    internal static class GunSoulWorldRecoveryFlow
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct GunSoulWorldRecoveryBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint vuint;
            [System.Runtime.InteropServices.FieldOffset(0)] public int vint;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte b3;

            public void Copy4(byte[] buffer, int offset)
            {
                buffer[offset] = b0;
                buffer[offset + 1] = b1;
                buffer[offset + 2] = b2;
                buffer[offset + 3] = b3;
            }
        }

        private static void GunSoulWorldRecoveryWrite(byte[] buffer, int offset, uint value)
        {
            GunSoulWorldRecoveryBits bits = new GunSoulWorldRecoveryBits();
            bits.vuint = value;
            bits.Copy4(buffer, offset);
        }

        private static void GunSoulWorldRecoveryWrite(byte[] buffer, int offset, int value)
        {
            GunSoulWorldRecoveryBits bits = new GunSoulWorldRecoveryBits();
            bits.vint = value;
            bits.Copy4(buffer, offset);
        }

        private static byte[] Acknowledgement(byte phase, int missingPart, uint history)
        {
            byte[] packet = new byte[12];
            GunSoulWorldRecoveryWrite(packet, 0, GunSoulWorldRecoveryPort.PacketMagic);
            packet[4] = GunSoulResetWire.AckMessage;
            packet[5] = phase;
            packet[6] = (byte)(128 | missingPart);
            packet[7] = GunSoulWorldRecoveryPort.Revision;
            GunSoulWorldRecoveryWrite(packet, 8, history);
            return packet;
        }

        internal static GunSoulResetWire.Frame CopyGunSoulFrame(GunSoulResetWire.Frame source)
        {
            return new GunSoulResetWire.Frame {
                sequence = source.sequence, phase = source.phase, selected = source.selected, members = source.members,
                targetX = source.targetX, targetY = source.targetY, cellX = source.cellX, cellY = source.cellY,
                mode = source.mode, history = source.history, participant = source.participant, deaths = source.deaths,
                topologyCut = source.topologyCut
            };
        }

        internal static void ReceiveFrame(GunSoulWorldRecoveryPort port, GunSoulWorldReplayProgressCore progress,
            GunSoulWorldTransfer live, GunSoulResetWire.Frame frame)
        {
            if (frame.mode == GunSoulResetWire.HistoryEnd)
            {
                if (GunSoulWorldReplayProgressCore.AcceptsHistoryEnd(port.End, frame)) port.End = frame;
                progress.ObserveHistoryEnd(frame, port.AppliedTopology);
                return;
            }
            GunSoulWorldTransfer transfer;
            if (frame.mode == GunSoulResetWire.Live)
            {
                transfer = live;
                if (frame.sequence != transfer.frame.sequence || frame.participant != transfer.frame.participant
                    || frame.deaths != transfer.frame.deaths || frame.members != transfer.frame.members) return;
                if (frame.phase >= transfer.frame.phase) transfer.frame = frame;
                if (frame.sequence > port.CompletedSequence) progress.SetReady(false);
                if (frame.phase != 2) return;
            }
            else
            {
                if (frame.history <= progress.HistoryApplied) return;
                if (!port.Pending.TryGetValue(frame.history, out transfer))
                {
                    transfer = new GunSoulWorldTransfer { frame = frame };
                    port.Pending.Add(frame.history, transfer);
                }
                if (frame.mode != transfer.frame.mode || frame.sequence != transfer.frame.sequence
                    || frame.participant != transfer.frame.participant || frame.deaths != transfer.frame.deaths) return;
            }
            if (transfer.parts == null) transfer.parts = new List<GunSoulResetWire.Step>[frame.parts];
            if (transfer.parts.Length != frame.parts || transfer.parts[frame.part] != null) return;
            transfer.parts[frame.part] = frame.steps;
            transfer.received++;
            progress.SetReady(false);
        }

        internal static bool RequestHistory(GunSoulWorldRecoveryPort port, GunSoulWorldReplayProgressCore progress,
            GunSoulWorldTransfer live)
        {
            if (!(Time.unscaledTime >= port.RequestAt)) return false;
            uint next = progress.HistoryApplied + 1;
            GunSoulWorldTransfer pending;
            port.Pending.TryGetValue(next, out pending);
            if (pending == null && port.End != null && next > port.End.history) pending = live;
            port.Send(Acknowledgement(1, pending != null ? pending.MissingPart() : 0, next));
            port.RequestAt = Time.unscaledTime + 0.35f;
            return true;
        }

        internal static void AdvanceReplay(GunSoulWorldRecoveryPort port, GunSoulWorldReplayProgressCore progress,
            GunSoulWorldTransfer live, bool sendDue)
        {
            GunSoulWorldTransfer transfer;
            if (port.Pending.TryGetValue(progress.HistoryApplied + 1, out transfer))
            {
                if (transfer.parts == null || transfer.received != transfer.parts.Length
                    || !port.RoomsReady(transfer.frame, transfer.Steps())) return;
                port.StartReplay(transfer, true);
                return;
            }
            if (port.End == null || progress.HistoryApplied != port.End.history) return;
            if (live != null && live.frame.sequence > port.End.sequence) return;
            if (port.End.participant != Guid.Empty && port.End.phase < 3)
            {
                if (live == null || live.frame.sequence != port.End.sequence) return;
                if (live.frame.phase >= 2 && !port.PlanApplied(live.frame.sequence)
                    && live.parts != null && live.received == live.parts.Length && port.RoomsReady(live.frame, live.Steps()))
                {
                    port.StartReplay(live, false);
                }
                return;
            }
            progress.SetReady(true);
            if (!sendDue || !port.NeedsClientRecovery) return;
            port.Send(Acknowledgement(2, 0, progress.HistoryApplied));
        }

        internal static void CaptureRetirements(GunSoulWorldRecoveryPort port)
        {
            if (port.IsClient || port.History.Count == 0 || port.ResetInProgress) return;
            var steps = new List<GunSoulResetWire.Step>();
            var removed = new List<uint>();
            foreach (var pair in port.Objects)
            {
                GunSoulWorldObject item = pair.Value;
                if (item.value == null)
                {
                    steps.Add(new GunSoulResetWire.Step { kind = 4, objectId = pair.Key });
                    removed.Add(pair.Key);
                }
                else if (item.active != item.value.activeSelf)
                {
                    item.active = item.value.activeSelf;
                    steps.Add(new GunSoulResetWire.Step { kind = 4, objectId = pair.Key, spawnKind = item.active ? (byte)2 : (byte)1 });
                }
            }
            foreach (uint id in removed) port.Objects.Remove(id);
            for (int start = 0; start < steps.Count; start += GunSoulResetWire.StepsPerPart)
            {
                var entry = new GunSoulResetWire.Frame { mode = GunSoulResetWire.Retirements, phase = 3,
                    selected = 0, members = 1, history = (uint)port.History.Count + 1 };
                entry.steps.AddRange(steps.GetRange(start, Math.Min(GunSoulResetWire.StepsPerPart, steps.Count - start)));
                port.History.Add(entry);
            }
        }

        internal static bool RoomsReady(DungeonData data, GunSoulResetWire.Frame frame, List<GunSoulResetWire.Step> steps)
        {
            if (frame.mode != GunSoulResetWire.Retirements
                && (!data.CheckInBoundsAndValid(frame.cellX, frame.cellY)
                    || data.GetAbsoluteRoomFromPosition(new IntVector2(frame.targetX, frame.targetY)) == null)) return false;
            foreach (GunSoulResetWire.Step step in steps)
            {
                if (step.kind == 4) continue;
                RoomHandler room = data.GetAbsoluteRoomFromPosition(new IntVector2(step.x, step.y));
                if (room == null || room.area.basePosition != new IntVector2(step.x, step.y)) return false;
                if (step.kind != 3) continue;
                RuntimePrototypeRoomData prototype = room.area.runtimePrototypeData;
                if (prototype == null || step.layer >= prototype.additionalObjectLayers.Count) return false;
                var objects = step.layer < 0 ? prototype.placedObjects : prototype.additionalObjectLayers[step.layer].placedObjects;
                if (step.objectIndex >= objects.Count) return false;
                PrototypePlacedObjectData placed = objects[step.objectIndex];
                if (step.spawnKind == 1 ? placed.placeableContents == null || step.variant < 0
                    || step.variant >= placed.placeableContents.variantTiers.Count : placed.nonenemyBehaviour == null) return false;
            }
            return true;
        }

        internal static void TickOnline(GunSoulWorldRecoveryPort port)
        {
            if (!port.CanTickOnline) return;
            port.Protect();
            bool sendDue = Time.unscaledTime >= port.RequestAt;
            port.TickOnlineWorld();
            if (!port.WorldReady) return;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GunSoulResetWire.Frame latest = null, ownResult = null;
            foreach (GunSoulResetWire.Frame frame in port.Results)
                if (port.AcceptsResult(frame))
                {
                    if (latest == null || frame.sequence > latest.sequence) latest = frame;
                    if (port.IsOwnResult(frame) && (ownResult == null || frame.sequence > ownResult.sequence)) ownResult = frame;
                }
            if (ownResult != null && !port.RevivePlayer(player, ownResult)) return;
            if (latest != null)
            {
                if (latest != ownResult) port.MovePlayer(player, latest);
                port.CommitResult(latest);
            }
            port.MarkResultApplied();
            if (sendDue) port.Send(Acknowledgement(3, 0, port.HistoryApplied));
        }

        internal static bool PeerReady(GunSoulWorldRecoveryPort port, GunSoulRecoveryPeer peer)
        {
            CaptureRetirements(port);
            GunSoulWorldReceipt receipt;
            return port.ResetAllowsReceipt && port.Receipts.TryGetValue(peer, out receipt)
                && receipt.attempt == peer.admissionAttempt && receipt.history == port.History.Count
                && peer.drillRoomAcknowledgedCursor >= (receipt.completed && receipt.sequence == port.Sequence
                    ? receipt.topologyCut : port.SentTopology);
        }

        internal static void CompletePeer(GunSoulWorldRecoveryPort port, GunSoulRecoveryPeer peer)
        {
            GunSoulWorldReceipt receipt = port.Receipts[peer];
            receipt.completed = true;
            receipt.sequence = port.Sequence;
            receipt.topologyCut = port.SentTopology;
        }
    }
}
