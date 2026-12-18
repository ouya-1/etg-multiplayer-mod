using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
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

        private sealed class GunSoulWorldObject
        {
            public GameObject value;
            public RoomHandler room;
            public bool active;
        }

        private sealed class GunSoulWorldTransfer
        {
            public GunSoulResetWire.Frame frame;
            public List<GunSoulResetWire.Step>[] parts;
            public int received;

            public int MissingPart()
            {
                if (parts != null)
                    for (int index = 0; index < parts.Length; index++)
                        if (parts[index] == null) return index;
                return 0;
            }

            public List<GunSoulResetWire.Step> Steps()
            {
                var result = new List<GunSoulResetWire.Step>();
                foreach (var part in parts) result.AddRange(part);
                return result;
            }
        }

        private sealed class GunSoulWorldReceipt
        {
            public Guid attempt;
            public uint history, sequence, topologyCut;
            public bool completed;
        }

        private sealed class GunSoulWorldRecoveryState
        {
            public readonly List<GunSoulResetWire.Frame> gunSoulWorldHistory = new List<GunSoulResetWire.Frame>();
            public readonly Dictionary<uint, GunSoulWorldObject> gunSoulWorldObjects = new Dictionary<uint, GunSoulWorldObject>();
            public readonly Dictionary<uint, GunSoulWorldTransfer> gunSoulWorldPending = new Dictionary<uint, GunSoulWorldTransfer>();
            public GunSoulResetWire.Frame gunSoulWorldEnd;
            public uint gunSoulWorldObjectSequence;
            public GunSoulRecovery gunSoulOnlineRevival;
            public bool gunSoulOnlineRevivalFailed;
            public float gunSoulWorldRequestAt;

            private readonly GunSoulWorldReplayProgressCore progress = new GunSoulWorldReplayProgressCore();
            private GunSoulWorldTransfer gunSoulWorldPendingLive;
            private IEnumerator gunSoulWorldRecoveryRoutine;

            internal uint HistoryApplied { get { return progress.HistoryApplied; } }
            internal uint PersonalSequence { get { return progress.PersonalSequence; } }
            internal bool Recovering { get { return progress.Recovering; } }
            internal bool Ready { get { return progress.Ready; } }

            internal void RestorePersonalSequence(uint sequence) { progress.RestorePersonalSequence(sequence); }
            internal void CommitPersonalRevival(uint sequence) { progress.CommitPersonalRevival(sequence); }
            internal void RecordAppliedHistory(uint history) { progress.RecordAppliedHistory(history); }
            internal bool BeginClientRecovery(bool isClient) { return progress.BeginClientRecovery(isClient); }
            internal void FinishReplay() { gunSoulWorldRecoveryRoutine = null; }

            internal void ResumePendingLive(EtgMultiplayerPlugin plugin)
            {
                if (plugin.IsClient && !progress.Recovering && gunSoulWorldPendingLive != null && plugin.GunSoulLivePlayerReady())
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
                    if (GunSoulWorldReplayProgressCore.AcceptsHistoryEnd(gunSoulWorldEnd, frame))
                        gunSoulWorldEnd = frame;
                    progress.ObserveHistoryEnd(frame, plugin.drillRoomAppliedSequence);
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
                    if (frame.sequence > plugin.gunSoulCompletedSequence) progress.SetReady(false);
                    if (frame.phase != 2) return;
                }
                else
                {
                    if (frame.history <= progress.HistoryApplied) return;
                    if (!gunSoulWorldPending.TryGetValue(frame.history, out transfer))
                    {
                        transfer = new GunSoulWorldTransfer { frame = frame };
                        gunSoulWorldPending.Add(frame.history, transfer);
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

            internal void TickRecovery(EtgMultiplayerPlugin plugin, bool personalReady, bool topologyReady)
            {
                if (!plugin.IsClient || !progress.Recovering || plugin.mySlot == 0 || !plugin.sessionStarted) return;
                bool sendDue = Time.unscaledTime >= gunSoulWorldRequestAt;
                if (sendDue)
                {
                    uint next = progress.HistoryApplied + 1;
                    GunSoulWorldTransfer pending;
                    gunSoulWorldPending.TryGetValue(next, out pending);
                    if (pending == null && gunSoulWorldEnd != null && next > gunSoulWorldEnd.history) pending = gunSoulWorldPendingLive;
                    byte[] request = new byte[12];
                    GunSoulWorldRecoveryWrite(request, 0, Magic);
                    request[4] = GunSoulResetWire.AckMessage;
                    request[5] = 1;
                    request[6] = (byte)(128 | (pending != null ? pending.MissingPart() : 0));
                    request[7] = ProtocolRevision;
                    GunSoulWorldRecoveryWrite(request, 8, next);
                    plugin.SendWorldPacket(request, plugin.manualPeer);
                    gunSoulWorldRequestAt = Time.unscaledTime + 0.35f;
                }
                if (!personalReady || !topologyReady || gunSoulWorldEnd == null || gunSoulWorldRecoveryRoutine != null
                    || plugin.drillRoomAppliedSequence < gunSoulWorldEnd.topologyCut
                    || !GameManager.HasInstance || GameManager.Instance.Dungeon == null || GameManager.Instance.IsLoadingLevel) return;
                GunSoulWorldTransfer transfer;
                if (gunSoulWorldPending.TryGetValue(progress.HistoryApplied + 1, out transfer))
                {
                    if (transfer.parts == null || transfer.received != transfer.parts.Length
                        || !plugin.GunSoulWorldRoomsReady(transfer.frame, transfer.Steps())) return;
                    gunSoulWorldRecoveryRoutine = plugin.ReplayGunSoulWorldHistory(transfer, true);
                    plugin.StartCoroutine(gunSoulWorldRecoveryRoutine);
                    return;
                }
                if (gunSoulWorldEnd == null || progress.HistoryApplied != gunSoulWorldEnd.history) return;
                GunSoulWorldTransfer live = gunSoulWorldPendingLive;
                if (live != null && live.frame.sequence > gunSoulWorldEnd.sequence) return;
                if (gunSoulWorldEnd.participant != Guid.Empty && gunSoulWorldEnd.phase < 3)
                {
                    if (live == null || live.frame.sequence != gunSoulWorldEnd.sequence) return;
                    if (live.frame.phase >= 2 && !plugin.gunSoulWorldAppliedPlans.Contains(live.frame.sequence)
                        && live.parts != null && live.received == live.parts.Length && plugin.GunSoulWorldRoomsReady(live.frame, live.Steps()))
                    {
                        gunSoulWorldRecoveryRoutine = plugin.ReplayGunSoulWorldHistory(live, false);
                        plugin.StartCoroutine(gunSoulWorldRecoveryRoutine);
                    }
                    return;
                }
                progress.SetReady(true);
                if (!sendDue || (!plugin.clientRecoveryRequired && !plugin.clientHostResumeRequired)) return;
                byte[] receipt = new byte[12];
                GunSoulWorldRecoveryWrite(receipt, 0, Magic);
                receipt[4] = GunSoulResetWire.AckMessage;
                receipt[5] = 2;
                receipt[6] = 128;
                receipt[7] = ProtocolRevision;
                GunSoulWorldRecoveryWrite(receipt, 8, progress.HistoryApplied);
                plugin.SendWorldPacket(receipt, plugin.manualPeer);
            }

            internal void CompleteRecovery(EtgMultiplayerPlugin plugin)
            {
                progress.CompleteRecovery();
                plugin.gunSoulOnlineReceipt.CompleteRecovery();
                gunSoulOnlineRevivalFailed = false;
                gunSoulWorldPendingLive = null;
                gunSoulWorldEnd = null;
                gunSoulOnlineRevival = null;
            }

            internal void ClearRecovery(EtgMultiplayerPlugin plugin)
            {
                if (gunSoulWorldRecoveryRoutine != null)
                {
                    plugin.StopCoroutine(gunSoulWorldRecoveryRoutine);
                    ((IDisposable)gunSoulWorldRecoveryRoutine).Dispose();
                    gunSoulWorldRecoveryRoutine = null;
                }
                foreach (var pair in new List<KeyValuePair<uint, GunSoulWorldObject>>(gunSoulWorldObjects))
                    plugin.ApplyGunSoulWorldRetirement(new GunSoulResetWire.Step { kind = 4, objectId = pair.Key });
                gunSoulWorldHistory.Clear();
                gunSoulWorldPending.Clear();
                plugin.gunSoulWorldAppliedPlans.Clear();
                plugin.gunSoulWorldReceipts.Clear();
                plugin.gunSoulRecoveryResults.Clear();
                progress.ClearSequences();
                gunSoulWorldObjectSequence = 0;
                gunSoulOnlineRevival = null;
                gunSoulOnlineRevivalFailed = false;
                CompleteRecovery(plugin);
            }
        }

        private readonly GunSoulWorldRecoveryState gunSoulWorldState = new GunSoulWorldRecoveryState();
        private readonly HashSet<uint> gunSoulWorldAppliedPlans = new HashSet<uint>();
        private readonly List<GunSoulResetWire.Frame> gunSoulRecoveryResults = new List<GunSoulResetWire.Frame>();
        private readonly Dictionary<Peer, GunSoulWorldReceipt> gunSoulWorldReceipts = new Dictionary<Peer, GunSoulWorldReceipt>();
        // The reset owner uses this view for replay commands without owning a second state.
        private GunSoulWorldRecoveryState gunSoulWorldProgress { get { return gunSoulWorldState; } }
        private bool gunSoulWorldRecovering { get { return gunSoulWorldProgress.Recovering; } }
        private bool gunSoulWorldRecoveryReady { get { return gunSoulWorldProgress.Ready; } }
        private sealed class GunSoulOnlineWorldReceiptCore
        {
            private bool gunSoulWorldOnlineResultApplied;
            private uint gunSoulWorldOnlineStartSequence;

            internal bool ResultApplied { get { return gunSoulWorldOnlineResultApplied; } }

            internal void BeginRecovery(uint completedSequence)
            {
                gunSoulWorldOnlineStartSequence = completedSequence;
            }

            internal void RestoreJournal(uint? worldSequence)
            {
                gunSoulWorldOnlineStartSequence = worldSequence ?? 0u;
            }

            internal bool AcceptsWorldResult(GunSoulResetWire.Frame frame, byte slot)
            {
                return frame.sequence > gunSoulWorldOnlineStartSequence && (frame.members & (1 << slot)) != 0;
            }

            internal void CommitWorldResult(GunSoulResetWire.Frame latest)
            {
                gunSoulWorldOnlineStartSequence = latest.sequence;
            }

            internal void MarkOnlineResultApplied()
            {
                gunSoulWorldOnlineResultApplied = true;
            }

            internal void CompleteRecovery()
            {
                gunSoulWorldOnlineResultApplied = false;
            }
        }

        private readonly GunSoulOnlineWorldReceiptCore gunSoulOnlineReceipt = new GunSoulOnlineWorldReceiptCore();

        private uint CaptureGunSoulPersonalSequence() { return gunSoulWorldProgress.PersonalSequence; }

        private void RestoreGunSoulPersonalSequence(uint sequence)
        {
            gunSoulWorldProgress.RestorePersonalSequence(sequence);
        }

        private void CommitGunSoulRecoveryRevival(uint sequence) { gunSoulWorldProgress.CommitPersonalRevival(sequence); }

        private bool GunSoulWorldRecoveryReady
        {
            get { return !gunSoulWorldRecovering || gunSoulWorldRecoveryReady; }
        }

        private uint GunSoulWorldRecoveryRevision { get { return gunSoulWorldProgress.HistoryApplied; } }

        private uint? GunSoulWorldRecoveryTopologyCut
        {
            get { return gunSoulWorldState.gunSoulWorldEnd == null ? (uint?)null : gunSoulWorldState.gunSoulWorldEnd.topologyCut; }
        }

        private bool GunSoulLivePlayerReady()
        {
            GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
            return !gunSoulWorldRecovering && !clientRecoveryRequired && !clientHostResumeRequired
                && mySlot != 0 && manager != null && manager.PrimaryPlayer != null
                && !manager.IsLoadingLevel && (gunSoulReset != null || NativeFloorReady(currentFloorDescriptor));
        }

        private void BeginGunSoulWorldRecovery()
        {
            gunSoulResetOwnership.BeginGunSoulWorldRecovery(this);
        }

        private static GunSoulResetWire.Frame CopyGunSoulFrame(GunSoulResetWire.Frame source)
        {
            return new GunSoulResetWire.Frame {
                sequence = source.sequence, phase = source.phase, selected = source.selected, members = source.members,
                targetX = source.targetX, targetY = source.targetY, cellX = source.cellX, cellY = source.cellY,
                mode = source.mode, history = source.history, participant = source.participant, deaths = source.deaths,
                topologyCut = source.topologyCut
            };
        }





        private void CaptureGunSoulWorldRetirements()
        {
            if (IsClient || gunSoulWorldState.gunSoulWorldHistory.Count == 0 || (gunSoulReset != null && gunSoulReset.frame.phase < 3)) return;
            var steps = new List<GunSoulResetWire.Step>();
            var removed = new List<uint>();
            foreach (var pair in gunSoulWorldState.gunSoulWorldObjects)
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
            foreach (uint id in removed) gunSoulWorldState.gunSoulWorldObjects.Remove(id);
            for (int start = 0; start < steps.Count; start += GunSoulResetWire.StepsPerPart)
            {
                var entry = new GunSoulResetWire.Frame { mode = GunSoulResetWire.Retirements, phase = 3,
                    selected = 0, members = 1, history = (uint)gunSoulWorldState.gunSoulWorldHistory.Count + 1 };
                entry.steps.AddRange(steps.GetRange(start, Math.Min(GunSoulResetWire.StepsPerPart, steps.Count - start)));
                gunSoulWorldState.gunSoulWorldHistory.Add(entry);
            }
        }





        private void ReceiveGunSoulWorldFrame(GunSoulResetWire.Frame frame)
        {
            gunSoulWorldProgress.ReceiveFrame(this, frame);
        }

        private bool GunSoulWorldRoomsReady(GunSoulResetWire.Frame frame, List<GunSoulResetWire.Step> steps)
        {
            DungeonData data = GameManager.Instance.Dungeon.data;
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

        private void ApplyGunSoulWorldRetirement(GunSoulResetWire.Step step)
        {
            GunSoulWorldObject item;
            if (!gunSoulWorldState.gunSoulWorldObjects.TryGetValue(step.objectId, out item)) return;
            if (item.value != null)
            {
                if (step.spawnKind != 0) { item.value.SetActive(step.spawnKind == 2); return; }
                foreach (IPlayerInteractable interactable in item.value.GetInterfacesInChildren<IPlayerInteractable>())
                {
                    item.room.DeregisterInteractable(interactable);
                    RoomHandler.unassignedInteractableObjects.Remove(interactable);
                }
                var triggers = (Dictionary<int, RoomEventTriggerArea>)GunSoulTriggerMap.GetValue(item.room);
                if (triggers != null)
                    foreach (IEventTriggerable trigger in item.value.GetInterfacesInChildren<IEventTriggerable>())
                        foreach (RoomEventTriggerArea area in triggers.Values) area.events.Remove(trigger);
                item.value.SetActive(false);
                UnityEngine.Object.Destroy(item.value);
            }
            gunSoulWorldState.gunSoulWorldObjects.Remove(step.objectId);
        }

        private IEnumerator ReplayGunSoulWorldHistory(GunSoulWorldTransfer transfer, bool history)
        {
            return gunSoulResetOwnership.ReplayGunSoulWorldHistory(this, transfer, history);
        }

        private void TickGunSoulWorldRecovery(bool personalReady, bool topologyReady)
        {
            gunSoulWorldProgress.TickRecovery(this, personalReady, topologyReady);
        }

        private void TickGunSoulOnlineRecovery()
        {
            if (!IsClient || !gunSoulWorldRecovering || clientRecoveryRequired || clientHostResumeRequired
                || mySlot == 0 || !sessionStarted || !GameManager.HasInstance
                || GameManager.Instance.PrimaryPlayer == null || GameManager.Instance.IsLoadingLevel) return;
            ProtectForRecovery();
            bool sendDue = Time.unscaledTime >= gunSoulWorldState.gunSoulWorldRequestAt;
            uint? topology = GunSoulWorldRecoveryTopologyCut;
            TickGunSoulWorldRecovery(NativeFloorReady(currentFloorDescriptor),
                topology.HasValue && drillRoomAppliedSequence >= topology.Value);
            if (!gunSoulWorldRecoveryReady) return;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GunSoulResetWire.Frame latest = null, ownResult = null;
            foreach (GunSoulResetWire.Frame frame in gunSoulRecoveryResults)
                if (gunSoulOnlineReceipt.AcceptsWorldResult(frame, mySlot))
                {
                    if (latest == null || frame.sequence > latest.sequence) latest = frame;
                    if (frame.participant == participantId && frame.deaths == localVitals.deaths
                        && frame.sequence > gunSoulWorldProgress.PersonalSequence
                        && (ownResult == null || frame.sequence > ownResult.sequence)) ownResult = frame;
                }
            uint sequence = 0;
            Vector3 position = Vector3.zero;
            bool revivalPending = ownResult != null;
            if (revivalPending)
            {
                if (gunSoulWorldState.gunSoulOnlineRevivalFailed) return;
                sequence = ownResult.sequence;
                position = new Vector3(ownResult.cellX + 0.5f, ownResult.cellY + 0.5f, -0.1f);
            }
            if (revivalPending)
            {
                GunSoulRecovery saved = gunSoulWorldState.gunSoulOnlineRevival;
                if (saved == null)
                {
                    saved = new GunSoulRecovery {
                        waiting = true, pendingCursedMaximum = localGunSoulCursedMaximum,
                        hollow = player.IsDarkSoulsHollow, cursedMaximum = player.healthHaver.CursedMaximum,
                        personalSequence = gunSoulWorldProgress.PersonalSequence
                    };
                    gunSoulWorldState.gunSoulOnlineRevival = saved;
                }
                if (gunSoulRecoveryRevival != null && gunSoulRecoveryRevival.failed)
                {
                    gunSoulWorldState.gunSoulOnlineRevivalFailed = true;
                    return;
                }
                uint applied;
                if (!PrepareGunSoulRecoveryRevival(saved, localVitals.deaths, myFloor,
                    sequence, position, out applied)) return;
                gunSoulWorldState.gunSoulOnlineRevival = null;
                localRecoveryVitals.ClearGunSoulWait();
                if (coopProtectedPlayer == player && coopProtectedPlayerId == player.GetInstanceID())
                    clientRecoveryProgress.InheritCoopProtection(coopSavedPreventDamage);
                coopProtection.ClearIdentity();
                SetLocalDowned(false);
                teamCloneWaitSlot.ClearLocalWait();
                heroSacrificeFlow.RevokeEligibility();
                ReleaseGhostCorpse(mySlot);
                localVitals.health = player.healthHaver.GetCurrentHealth();
                localVitals.maximum = player.healthHaver.GetMaxHealth();
                localVitals.armor = player.healthHaver.Armor;
                localVitals.flags = (byte)(player.IsFalling ? 2 : 0);
                localVitals.sequence++;
                localRecoveryVitals.RequestImmediateReport();
                BeginLocalRecovery();
                ProtectForRecovery();
            }
            if (latest != null)
            {
                if (latest != ownResult)
                {
                    player.transform.position = new Vector3(latest.cellX + 0.5f, latest.cellY + 0.5f, -0.1f);
                    player.Reinitialize();
                    player.ForceChangeRoom(player.transform.position.GetAbsoluteRoom());
                    GameManager.Instance.MainCameraController.ForceToPlayerPosition(player);
                    if (localDowned) ApplyCoopDowningNative(player, null);
                    Pixelator.Instance.FadeToBlack(0.5f, true);
                }
                gunSoulOnlineReceipt.CommitWorldResult(latest);
            }
            gunSoulOnlineReceipt.MarkOnlineResultApplied();
            if (!sendDue) return;
            byte[] receipt = new byte[12];
            GunSoulWorldRecoveryWrite(receipt, 0, Magic);
            receipt[4] = GunSoulResetWire.AckMessage;
            receipt[5] = 3;
            receipt[6] = 128;
            receipt[7] = ProtocolRevision;
            GunSoulWorldRecoveryWrite(receipt, 8, gunSoulWorldProgress.HistoryApplied);
            SendWorldPacket(receipt, manualPeer);
        }

        private bool GunSoulPeerWorldRecoveryReady(Peer peer)
        {
            CaptureGunSoulWorldRetirements();
            GunSoulWorldReceipt receipt;
            return (gunSoulReset == null || gunSoulReset.frame.phase == 3)
                && gunSoulWorldReceipts.TryGetValue(peer, out receipt) && receipt.attempt == peer.admissionAttempt
                && receipt.history == gunSoulWorldState.gunSoulWorldHistory.Count
                && peer.drillRoomAcknowledgedCursor >= (receipt.completed && receipt.sequence == gunSoulSequence
                    ? receipt.topologyCut : drillRoomSentSequence);
        }

        private void CompleteGunSoulPeerWorldRecovery(Peer peer)
        {
            GunSoulWorldReceipt receipt = gunSoulWorldReceipts[peer];
            receipt.completed = true;
            receipt.sequence = gunSoulSequence;
            receipt.topologyCut = drillRoomSentSequence;
        }

        private void CompleteGunSoulWorldRecovery()
        {
            gunSoulWorldProgress.CompleteRecovery(this);
        }

        private void ClearGunSoulWorldRecovery()
        {
            gunSoulWorldProgress.ClearRecovery(this);
        }
    }
}
