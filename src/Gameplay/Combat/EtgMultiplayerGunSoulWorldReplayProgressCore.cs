using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunSoulWorldReplayProgressCore
        {
            private GunSoulWorldTransfer gunSoulWorldPendingLive;
            private IEnumerator gunSoulWorldRecoveryRoutine;
            private uint gunSoulWorldHistoryApplied, gunSoulPersonalSequence;
            private bool gunSoulWorldRecovering, gunSoulWorldRecoveryReady;

            internal uint HistoryApplied { get { return gunSoulWorldHistoryApplied; } }
            internal uint PersonalSequence { get { return gunSoulPersonalSequence; } }
            internal bool Recovering { get { return gunSoulWorldRecovering; } }
            internal bool Ready { get { return gunSoulWorldRecoveryReady; } }

            internal void RestorePersonalSequence(uint sequence) { gunSoulPersonalSequence = sequence; }
            internal void CommitPersonalRevival(uint sequence) { gunSoulPersonalSequence = sequence; }
            internal void RecordAppliedHistory(uint history) { gunSoulWorldHistoryApplied = history; }
            internal void FinishReplay() { gunSoulWorldRecoveryRoutine = null; }

            internal bool BeginClientRecovery(bool isClient)
            {
                if (!isClient || gunSoulWorldRecovering) return false;
                gunSoulWorldRecovering = true;
                gunSoulWorldRecoveryReady = false;
                return true;
            }

            internal void ResumePendingLive(EtgMultiplayerPlugin plugin)
            {
                if (plugin.IsClient && !gunSoulWorldRecovering && gunSoulWorldPendingLive != null && plugin.GunSoulLivePlayerReady())
                {
                    GunSoulWorldTransfer pending = gunSoulWorldPendingLive;
                    if (pending.frame.phase == 1)
                    {
                        gunSoulWorldPendingLive = null;
                        plugin.gunSoulResetOwnership.HandleGunSoulResetFrame(plugin, pending.frame);
                    }
                    else plugin.BeginGunSoulWorldRecovery();
                }
            }

            internal void ReceiveFrame(EtgMultiplayerPlugin plugin, GunSoulResetWire.Frame frame)
            {
                if (frame.mode == GunSoulResetWire.HistoryEnd)
                {
                    if (plugin.gunSoulWorldState.gunSoulWorldEnd == null || frame.history > plugin.gunSoulWorldState.gunSoulWorldEnd.history
                        || (frame.history == plugin.gunSoulWorldState.gunSoulWorldEnd.history && (frame.sequence > plugin.gunSoulWorldState.gunSoulWorldEnd.sequence
                            || (frame.sequence == plugin.gunSoulWorldState.gunSoulWorldEnd.sequence && (frame.phase > plugin.gunSoulWorldState.gunSoulWorldEnd.phase
                                || (frame.phase == plugin.gunSoulWorldState.gunSoulWorldEnd.phase && frame.topologyCut >= plugin.gunSoulWorldState.gunSoulWorldEnd.topologyCut))))))
                        plugin.gunSoulWorldState.gunSoulWorldEnd = frame;
                    if (frame.history > gunSoulWorldHistoryApplied || frame.phase < 3
                        || frame.topologyCut > plugin.drillRoomAppliedSequence) gunSoulWorldRecoveryReady = false;
                    return;
                }
                GunSoulWorldTransfer transfer;
                if (frame.mode == GunSoulResetWire.Live)
                {
                    if (gunSoulWorldPendingLive == null || frame.sequence > gunSoulWorldPendingLive.frame.sequence)
                        gunSoulWorldPendingLive = new GunSoulWorldTransfer { frame = frame };
                    transfer = gunSoulWorldPendingLive;
                    if (frame.sequence != transfer.frame.sequence || frame.participant != transfer.frame.participant
                        || frame.deaths != transfer.frame.deaths || frame.members != transfer.frame.members) return;
                    if (frame.phase >= transfer.frame.phase) transfer.frame = frame;
                    if (frame.sequence > plugin.gunSoulCompletedSequence) gunSoulWorldRecoveryReady = false;
                    if (frame.phase != 2) return;
                }
                else
                {
                    if (frame.history <= gunSoulWorldHistoryApplied) return;
                    if (!plugin.gunSoulWorldState.gunSoulWorldPending.TryGetValue(frame.history, out transfer))
                    {
                        transfer = new GunSoulWorldTransfer { frame = frame };
                        plugin.gunSoulWorldState.gunSoulWorldPending.Add(frame.history, transfer);
                    }
                    if (frame.mode != transfer.frame.mode || frame.sequence != transfer.frame.sequence
                        || frame.participant != transfer.frame.participant || frame.deaths != transfer.frame.deaths) return;
                }
                if (transfer.parts == null) transfer.parts = new List<GunSoulResetWire.Step>[frame.parts];
                if (transfer.parts.Length != frame.parts || transfer.parts[frame.part] != null) return;
                transfer.parts[frame.part] = frame.steps;
                transfer.received++;
                gunSoulWorldRecoveryReady = false;
            }

            internal void TickRecovery(EtgMultiplayerPlugin plugin, bool personalReady, bool topologyReady)
            {
                if (!plugin.IsClient || !gunSoulWorldRecovering || plugin.mySlot == 0 || !plugin.sessionStarted) return;
                bool sendDue = Time.unscaledTime >= plugin.gunSoulWorldState.gunSoulWorldRequestAt;
                if (sendDue)
                {
                    uint next = gunSoulWorldHistoryApplied + 1;
                    GunSoulWorldTransfer pending;
                    plugin.gunSoulWorldState.gunSoulWorldPending.TryGetValue(next, out pending);
                    if (pending == null && plugin.gunSoulWorldState.gunSoulWorldEnd != null && next > plugin.gunSoulWorldState.gunSoulWorldEnd.history) pending = gunSoulWorldPendingLive;
                    byte[] request = new byte[12];
                    GunSoulWorldRecoveryWrite(request, 0, Magic);
                    request[4] = GunSoulResetWire.AckMessage;
                    request[5] = 1;
                    request[6] = (byte)(128 | (pending != null ? pending.MissingPart() : 0));
                    request[7] = ProtocolRevision;
                    GunSoulWorldRecoveryWrite(request, 8, next);
                    plugin.SendWorldPacket(request, plugin.manualPeer);
                    plugin.gunSoulWorldState.gunSoulWorldRequestAt = Time.unscaledTime + 0.35f;
                }
                if (!personalReady || !topologyReady || plugin.gunSoulWorldState.gunSoulWorldEnd == null || gunSoulWorldRecoveryRoutine != null
                    || plugin.drillRoomAppliedSequence < plugin.gunSoulWorldState.gunSoulWorldEnd.topologyCut
                    || !GameManager.HasInstance || GameManager.Instance.Dungeon == null || GameManager.Instance.IsLoadingLevel) return;
                GunSoulWorldTransfer transfer;
                if (plugin.gunSoulWorldState.gunSoulWorldPending.TryGetValue(gunSoulWorldHistoryApplied + 1, out transfer))
                {
                    if (transfer.parts == null || transfer.received != transfer.parts.Length
                        || !plugin.GunSoulWorldRoomsReady(transfer.frame, transfer.Steps())) return;
                    gunSoulWorldRecoveryRoutine = plugin.ReplayGunSoulWorldHistory(transfer, true);
                    plugin.StartCoroutine(gunSoulWorldRecoveryRoutine);
                    return;
                }
                if (plugin.gunSoulWorldState.gunSoulWorldEnd == null || gunSoulWorldHistoryApplied != plugin.gunSoulWorldState.gunSoulWorldEnd.history) return;
                GunSoulWorldTransfer live = gunSoulWorldPendingLive;
                if (live != null && live.frame.sequence > plugin.gunSoulWorldState.gunSoulWorldEnd.sequence) return;
                if (plugin.gunSoulWorldState.gunSoulWorldEnd.participant != Guid.Empty && plugin.gunSoulWorldState.gunSoulWorldEnd.phase < 3)
                {
                    if (live == null || live.frame.sequence != plugin.gunSoulWorldState.gunSoulWorldEnd.sequence) return;
                    if (live.frame.phase >= 2 && !plugin.gunSoulWorldAppliedPlans.Contains(live.frame.sequence)
                        && live.parts != null && live.received == live.parts.Length && plugin.GunSoulWorldRoomsReady(live.frame, live.Steps()))
                    {
                        gunSoulWorldRecoveryRoutine = plugin.ReplayGunSoulWorldHistory(live, false);
                        plugin.StartCoroutine(gunSoulWorldRecoveryRoutine);
                    }
                    return;
                }
                gunSoulWorldRecoveryReady = true;
                if (!sendDue || (!plugin.clientRecoveryRequired && !plugin.clientHostResumeRequired)) return;
                byte[] receipt = new byte[12];
                GunSoulWorldRecoveryWrite(receipt, 0, Magic);
                receipt[4] = GunSoulResetWire.AckMessage;
                receipt[5] = 2;
                receipt[6] = 128;
                receipt[7] = ProtocolRevision;
                GunSoulWorldRecoveryWrite(receipt, 8, gunSoulWorldHistoryApplied);
                plugin.SendWorldPacket(receipt, plugin.manualPeer);
            }

            internal void CompleteRecovery(EtgMultiplayerPlugin plugin)
            {
                gunSoulWorldRecovering = false;
                gunSoulWorldRecoveryReady = false;
                plugin.gunSoulOnlineReceipt.CompleteRecovery();
                plugin.gunSoulWorldState.gunSoulOnlineRevivalFailed = false;
                gunSoulWorldPendingLive = null;
                plugin.gunSoulWorldState.gunSoulWorldEnd = null;
                plugin.gunSoulWorldState.gunSoulOnlineRevival = null;
            }

            internal void ClearRecovery(EtgMultiplayerPlugin plugin)
            {
                if (gunSoulWorldRecoveryRoutine != null)
                {
                    plugin.StopCoroutine(gunSoulWorldRecoveryRoutine);
                    ((IDisposable)gunSoulWorldRecoveryRoutine).Dispose();
                    gunSoulWorldRecoveryRoutine = null;
                }
                foreach (var pair in new List<KeyValuePair<uint, GunSoulWorldObject>>(plugin.gunSoulWorldState.gunSoulWorldObjects))
                    plugin.ApplyGunSoulWorldRetirement(new GunSoulResetWire.Step { kind = 4, objectId = pair.Key });
                plugin.gunSoulWorldState.gunSoulWorldHistory.Clear();
                plugin.gunSoulWorldState.gunSoulWorldPending.Clear();
                plugin.gunSoulWorldAppliedPlans.Clear();
                plugin.gunSoulWorldReceipts.Clear();
                plugin.gunSoulRecoveryResults.Clear();
                plugin.gunSoulWorldState.gunSoulWorldObjectSequence = gunSoulWorldHistoryApplied = gunSoulPersonalSequence = 0;
                plugin.gunSoulWorldState.gunSoulOnlineRevival = null;
                plugin.gunSoulWorldState.gunSoulOnlineRevivalFailed = false;
                CompleteRecovery(plugin);
            }
        }
    }
}
