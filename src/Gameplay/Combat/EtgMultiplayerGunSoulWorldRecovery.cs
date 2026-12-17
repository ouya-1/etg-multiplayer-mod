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
        }

        private readonly GunSoulWorldRecoveryState gunSoulWorldState = new GunSoulWorldRecoveryState();
        private readonly HashSet<uint> gunSoulWorldAppliedPlans = new HashSet<uint>();
        private readonly List<GunSoulResetWire.Frame> gunSoulRecoveryResults = new List<GunSoulResetWire.Frame>();
        private readonly Dictionary<Peer, GunSoulWorldReceipt> gunSoulWorldReceipts = new Dictionary<Peer, GunSoulWorldReceipt>();
        private GunSoulWorldTransfer gunSoulWorldPendingLive;
        private IEnumerator gunSoulWorldRecoveryRoutine;
        private uint gunSoulWorldHistoryApplied, gunSoulPersonalSequence;
        private uint gunSoulWorldOnlineStartSequence;
        private bool gunSoulWorldRecovering, gunSoulWorldRecoveryReady, gunSoulWorldOnlineResultApplied;

        private uint CaptureGunSoulPersonalSequence() { return gunSoulPersonalSequence; }

        private void RestoreGunSoulPersonalSequence(uint sequence)
        {
            gunSoulPersonalSequence = sequence;
        }

        private void CommitGunSoulRecoveryRevival(uint sequence) { gunSoulPersonalSequence = sequence; }

        private bool GunSoulWorldRecoveryReady
        {
            get { return !gunSoulWorldRecovering || gunSoulWorldRecoveryReady; }
        }

        private uint GunSoulWorldRecoveryRevision { get { return gunSoulWorldHistoryApplied; } }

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
            if (!IsClient || gunSoulWorldRecovering) return;
            gunSoulWorldRecovering = true;
            gunSoulWorldRecoveryReady = false;
            gunSoulWorldState.gunSoulWorldEnd = null;
            gunSoulWorldState.gunSoulWorldRequestAt = 0f;
            gunSoulWorldOnlineStartSequence = gunSoulCompletedSequence;
            gunSoulWorldState.gunSoulOnlineRevival = null;
            ResetMapTeleportPending();
            ProtectForRecovery();
            if (gunSoulRoutine != null)
            {
                IEnumerator routine = gunSoulRoutine;
                gunSoulRoutine = null;
                StopCoroutine(routine);
                ((IDisposable)routine).Dispose();
            }
            if (gunSoulReset != null)
            {
                if (gunSoulReset.localDone) gunSoulWorldAppliedPlans.Add(gunSoulReset.frame.sequence);
                bool selected = gunSoulReset.frame.participant == participantId;
                gunSoulReset = null;
                if (GameManager.HasInstance)
                {
                    PlayerController player = GameManager.Instance.PrimaryPlayer;
                    if (selected && player != null) player.CurrentInputState = PlayerInputState.AllInput;
                    GameManager.Instance.ForceUnpause();
                    GameManager.Instance.PreventPausing = false;
                    Pixelator.Instance.FadeToBlack(0.5f, true);
                }
            }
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

        private void RememberGunSoulWorldPlan(GunSoulResetPlan plan)
        {
            GunSoulResetWire.Frame entry = CopyGunSoulFrame(plan.frame);
            entry.phase = 3;
            entry.mode = GunSoulResetWire.History;
            entry.history = (uint)gunSoulWorldState.gunSoulWorldHistory.Count + 1;
            entry.steps.AddRange(plan.steps);
            gunSoulWorldState.gunSoulWorldHistory.Add(entry);
            plan.frame.history = entry.history;
        }

        private void TrackGunSoulWorldObject(GunSoulResetWire.Step step, GameObject value, RoomHandler room)
        {
            if (!IsClient) step.objectId = ++gunSoulWorldState.gunSoulWorldObjectSequence;
            gunSoulWorldState.gunSoulWorldObjects[step.objectId] = new GunSoulWorldObject { value = value, room = room, active = value.activeSelf };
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

        private void SendGunSoulWorldParts(GunSoulResetWire.Frame frame, List<GunSoulResetWire.Step> steps,
            PeerHandle target, int firstPart, int budget)
        {
            int parts = Math.Max(1, (steps.Count + GunSoulResetWire.StepsPerPart - 1) / GunSoulResetWire.StepsPerPart);
            for (int part = firstPart; part < parts && part < firstPart + budget; part++)
            {
                GunSoulResetWire.Frame packet = CopyGunSoulFrame(frame);
                packet.part = (ushort)part;
                packet.parts = (ushort)parts;
                packet.steps.AddRange(steps.GetRange(part * GunSoulResetWire.StepsPerPart,
                    Math.Min(GunSoulResetWire.StepsPerPart, steps.Count - part * GunSoulResetWire.StepsPerPart)));
                SendWorldPacket(GunSoulResetWire.Encode(packet, ProtocolRevision), target);
            }
        }

        private void HandleGunSoulWorldRequest(byte[] packet, int slot)
        {
            Peer peer = FindPeerBySlot(slot);
            if (peer == null || currentEnvelopeBinding != peer.originBinding) return;
            CaptureGunSoulWorldRetirements();
            GunSoulWorldReceipt previous;
            gunSoulWorldReceipts.TryGetValue(peer, out previous);
            if (packet[5] >= 2)
            {
                bool completed = previous != null && previous.attempt == peer.admissionAttempt
                    && previous.completed && previous.history == BitConverter.ToUInt32(packet, 8)
                    && previous.history == gunSoulWorldState.gunSoulWorldHistory.Count && previous.sequence == gunSoulSequence;
                if (completed)
                {
                    if (packet[5] == 3) SendWorldPacket(packet, peer.handle);
                    return;
                }
                GunSoulWorldReceipt receipt = new GunSoulWorldReceipt {
                    attempt = peer.admissionAttempt, history = BitConverter.ToUInt32(packet, 8) };
                gunSoulWorldReceipts[peer] = receipt;
                if (packet[5] == 3 && !peer.recoveryRequired && !peer.hostResumeRequired
                    && GunSoulPeerWorldRecoveryReady(peer))
                {
                    BeginDrillRoomReplay(peer);
                    SendWorldPacket(packet, peer.handle);
                }
                return;
            }
            bool completedRequest = previous != null && previous.attempt == peer.admissionAttempt && previous.completed
                && previous.history == gunSoulWorldState.gunSoulWorldHistory.Count && previous.sequence == gunSoulSequence;
            if (!completedRequest) BeginDrillRoomRecovery(peer);
            GunSoulResetWire.Frame end = gunSoulReset != null ? CopyGunSoulFrame(gunSoulReset.frame)
                : new GunSoulResetWire.Frame { sequence = gunSoulSequence, phase = 3, members = 1 };
            end.mode = GunSoulResetWire.HistoryEnd;
            end.history = (uint)gunSoulWorldState.gunSoulWorldHistory.Count;
            end.topologyCut = completedRequest ? previous.topologyCut : peer.drillRoomReplayCut;
            SendWorldPacket(GunSoulResetWire.Encode(end, ProtocolRevision), peer.handle);
            uint next = BitConverter.ToUInt32(packet, 8);
            int part = packet[6] & 127;
            if (next > 0 && next <= gunSoulWorldState.gunSoulWorldHistory.Count)
            {
                GunSoulResetWire.Frame entry = gunSoulWorldState.gunSoulWorldHistory[(int)next - 1];
                SendGunSoulWorldParts(entry, entry.steps, peer.handle, part, 4);
            }
            else if (next == gunSoulWorldState.gunSoulWorldHistory.Count + 1 && gunSoulReset != null)
            {
                var steps = gunSoulReset.frame.phase == 2 ? gunSoulReset.steps : new List<GunSoulResetWire.Step>();
                SendGunSoulWorldParts(gunSoulReset.frame, steps, peer.handle, part, 4);
            }
        }

        private void ReceiveGunSoulWorldFrame(GunSoulResetWire.Frame frame)
        {
            if (frame.mode == GunSoulResetWire.HistoryEnd)
            {
                if (gunSoulWorldState.gunSoulWorldEnd == null || frame.history > gunSoulWorldState.gunSoulWorldEnd.history
                    || (frame.history == gunSoulWorldState.gunSoulWorldEnd.history && (frame.sequence > gunSoulWorldState.gunSoulWorldEnd.sequence
                        || (frame.sequence == gunSoulWorldState.gunSoulWorldEnd.sequence && (frame.phase > gunSoulWorldState.gunSoulWorldEnd.phase
                            || (frame.phase == gunSoulWorldState.gunSoulWorldEnd.phase && frame.topologyCut >= gunSoulWorldState.gunSoulWorldEnd.topologyCut))))))
                    gunSoulWorldState.gunSoulWorldEnd = frame;
                if (frame.history > gunSoulWorldHistoryApplied || frame.phase < 3
                    || frame.topologyCut > drillRoomAppliedSequence) gunSoulWorldRecoveryReady = false;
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
                if (frame.sequence > gunSoulCompletedSequence) gunSoulWorldRecoveryReady = false;
                if (frame.phase != 2) return;
            }
            else
            {
                if (frame.history <= gunSoulWorldHistoryApplied) return;
                if (!gunSoulWorldState.gunSoulWorldPending.TryGetValue(frame.history, out transfer))
                {
                    transfer = new GunSoulWorldTransfer { frame = frame };
                    gunSoulWorldState.gunSoulWorldPending.Add(frame.history, transfer);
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
            GunSoulResetWire.Frame frame = transfer.frame;
            List<GunSoulResetWire.Step> steps = transfer.Steps();
            if (frame.mode == GunSoulResetWire.Retirements)
                foreach (GunSoulResetWire.Step step in steps) ApplyGunSoulWorldRetirement(step);
            else if (!gunSoulWorldAppliedPlans.Contains(frame.sequence))
            {
                GunSoulResetPlan previous = gunSoulReset;
                var replay = new GunSoulResetPlan { frame = frame, running = true };
                replay.steps.AddRange(steps);
                gunSoulReset = replay;
                try { GunSoulResetRooms(null); }
                finally { gunSoulReset = previous; }
                gunSoulWorldAppliedPlans.Add(frame.sequence);
            }
            yield return null;
            if (history)
            {
                gunSoulWorldHistoryApplied = frame.history;
                gunSoulWorldState.gunSoulWorldPending.Remove(frame.history);
                if (frame.mode == GunSoulResetWire.History)
                {
                    gunSoulRecoveryResults.Add(frame);
                    gunSoulCompletedSequence = Math.Max(gunSoulCompletedSequence, frame.sequence);
                }
            }
            gunSoulWorldRecoveryRoutine = null;
            gunSoulWorldState.gunSoulWorldRequestAt = 0f;
        }

        private void TickGunSoulWorldRecovery(bool personalReady, bool topologyReady)
        {
            if (!IsClient || !gunSoulWorldRecovering || mySlot == 0 || !sessionStarted) return;
            bool sendDue = Time.unscaledTime >= gunSoulWorldState.gunSoulWorldRequestAt;
            if (sendDue)
            {
                uint next = gunSoulWorldHistoryApplied + 1;
                GunSoulWorldTransfer pending;
                gunSoulWorldState.gunSoulWorldPending.TryGetValue(next, out pending);
                if (pending == null && gunSoulWorldState.gunSoulWorldEnd != null && next > gunSoulWorldState.gunSoulWorldEnd.history) pending = gunSoulWorldPendingLive;
                byte[] request = new byte[12];
                GunSoulWorldRecoveryWrite(request, 0, Magic);
                request[4] = GunSoulResetWire.AckMessage;
                request[5] = 1;
                request[6] = (byte)(128 | (pending != null ? pending.MissingPart() : 0));
                request[7] = ProtocolRevision;
                GunSoulWorldRecoveryWrite(request, 8, next);
                SendWorldPacket(request, manualPeer);
                gunSoulWorldState.gunSoulWorldRequestAt = Time.unscaledTime + 0.35f;
            }
            if (!personalReady || !topologyReady || gunSoulWorldState.gunSoulWorldEnd == null || gunSoulWorldRecoveryRoutine != null
                || drillRoomAppliedSequence < gunSoulWorldState.gunSoulWorldEnd.topologyCut
                || !GameManager.HasInstance || GameManager.Instance.Dungeon == null || GameManager.Instance.IsLoadingLevel) return;
            GunSoulWorldTransfer transfer;
            if (gunSoulWorldState.gunSoulWorldPending.TryGetValue(gunSoulWorldHistoryApplied + 1, out transfer))
            {
                if (transfer.parts == null || transfer.received != transfer.parts.Length
                    || !GunSoulWorldRoomsReady(transfer.frame, transfer.Steps())) return;
                gunSoulWorldRecoveryRoutine = ReplayGunSoulWorldHistory(transfer, true);
                StartCoroutine(gunSoulWorldRecoveryRoutine);
                return;
            }
            if (gunSoulWorldState.gunSoulWorldEnd == null || gunSoulWorldHistoryApplied != gunSoulWorldState.gunSoulWorldEnd.history) return;
            GunSoulWorldTransfer live = gunSoulWorldPendingLive;
            if (live != null && live.frame.sequence > gunSoulWorldState.gunSoulWorldEnd.sequence) return;
            if (gunSoulWorldState.gunSoulWorldEnd.participant != Guid.Empty && gunSoulWorldState.gunSoulWorldEnd.phase < 3)
            {
                if (live == null || live.frame.sequence != gunSoulWorldState.gunSoulWorldEnd.sequence) return;
                if (live.frame.phase >= 2 && !gunSoulWorldAppliedPlans.Contains(live.frame.sequence)
                    && live.parts != null && live.received == live.parts.Length && GunSoulWorldRoomsReady(live.frame, live.Steps()))
                {
                    gunSoulWorldRecoveryRoutine = ReplayGunSoulWorldHistory(live, false);
                    StartCoroutine(gunSoulWorldRecoveryRoutine);
                }
                return;
            }
            gunSoulWorldRecoveryReady = true;
            if (!sendDue || (!clientRecoveryRequired && !clientHostResumeRequired)) return;
            byte[] receipt = new byte[12];
            GunSoulWorldRecoveryWrite(receipt, 0, Magic);
            receipt[4] = GunSoulResetWire.AckMessage;
            receipt[5] = 2;
            receipt[6] = 128;
            receipt[7] = ProtocolRevision;
            GunSoulWorldRecoveryWrite(receipt, 8, gunSoulWorldHistoryApplied);
            SendWorldPacket(receipt, manualPeer);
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
                if (frame.sequence > gunSoulWorldOnlineStartSequence && (frame.members & (1 << mySlot)) != 0)
                {
                    if (latest == null || frame.sequence > latest.sequence) latest = frame;
                    if (frame.participant == participantId && frame.deaths == localVitals.deaths
                        && frame.sequence > gunSoulPersonalSequence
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
                        personalSequence = gunSoulPersonalSequence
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
                localGunSoulWaiting = false;
                if (coopProtectedPlayer == player && coopProtectedPlayerId == player.GetInstanceID())
                    recoverySavedPreventDamage = coopSavedPreventDamage;
                coopProtectedPlayer = null;
                coopProtectedPlayerId = 0;
                SetLocalDowned(false);
                localCloneWaiting = false;
                localHeroEligible = false;
                ReleaseGhostCorpse(mySlot);
                localVitals.health = player.healthHaver.GetCurrentHealth();
                localVitals.maximum = player.healthHaver.GetMaxHealth();
                localVitals.armor = player.healthHaver.Armor;
                localVitals.flags = (byte)(player.IsFalling ? 2 : 0);
                localVitals.sequence++;
                vitalsSendTimer = 0f;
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
                gunSoulWorldOnlineStartSequence = latest.sequence;
            }
            gunSoulWorldOnlineResultApplied = true;
            if (!sendDue) return;
            byte[] receipt = new byte[12];
            GunSoulWorldRecoveryWrite(receipt, 0, Magic);
            receipt[4] = GunSoulResetWire.AckMessage;
            receipt[5] = 3;
            receipt[6] = 128;
            receipt[7] = ProtocolRevision;
            GunSoulWorldRecoveryWrite(receipt, 8, gunSoulWorldHistoryApplied);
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
            gunSoulWorldRecovering = false;
            gunSoulWorldRecoveryReady = false;
            gunSoulWorldOnlineResultApplied = false;
            gunSoulWorldState.gunSoulOnlineRevivalFailed = false;
            gunSoulWorldPendingLive = null;
            gunSoulWorldState.gunSoulWorldEnd = null;
            gunSoulWorldState.gunSoulOnlineRevival = null;
        }

        private void ClearGunSoulWorldRecovery()
        {
            if (gunSoulWorldRecoveryRoutine != null)
            {
                StopCoroutine(gunSoulWorldRecoveryRoutine);
                ((IDisposable)gunSoulWorldRecoveryRoutine).Dispose();
                gunSoulWorldRecoveryRoutine = null;
            }
            foreach (var pair in new List<KeyValuePair<uint, GunSoulWorldObject>>(gunSoulWorldState.gunSoulWorldObjects))
                ApplyGunSoulWorldRetirement(new GunSoulResetWire.Step { kind = 4, objectId = pair.Key });
            gunSoulWorldState.gunSoulWorldHistory.Clear();
            gunSoulWorldState.gunSoulWorldPending.Clear();
            gunSoulWorldAppliedPlans.Clear();
            gunSoulWorldReceipts.Clear();
            gunSoulRecoveryResults.Clear();
            gunSoulWorldState.gunSoulWorldObjectSequence = gunSoulWorldHistoryApplied = gunSoulPersonalSequence = 0;
            gunSoulWorldState.gunSoulOnlineRevival = null;
            gunSoulWorldState.gunSoulOnlineRevivalFailed = false;
            CompleteGunSoulWorldRecovery();
        }
    }
}
