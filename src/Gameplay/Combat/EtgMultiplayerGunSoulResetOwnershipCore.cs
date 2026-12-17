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
        private readonly GunSoulResetOwnershipCore gunSoulResetOwnership = new GunSoulResetOwnershipCore();
        private uint gunSoulCompletedSequence { get { return gunSoulResetOwnership.CompletedSequence; } }
        private GunSoulResetReadView gunSoulReset { get { return gunSoulResetOwnership.View; } }

        // Compatibility facade for other plugin partials: no Wire frame or plan can escape.
        private interface GunSoulResetReadView
        {
            bool running { get; }
            bool worldStarted { get; }
            bool waitingForTopology { get; }
            GunSoulResetFrameView frame { get; }
        }

        private struct GunSoulResetFrameView
        {
            private readonly byte phaseValue, selectedValue;
            private readonly uint topologyValue;
            internal byte phase { get { return phaseValue; } }
            internal byte selected { get { return selectedValue; } }
            internal uint topologyCut { get { return topologyValue; } }
            internal GunSoulResetFrameView(byte phase, byte selected, uint topologyCut)
            {
                phaseValue = phase;
                selectedValue = selected;
                topologyValue = topologyCut;
            }
        }

        private sealed class GunSoulResetOwnershipCore
        {
            private uint gunSoulCompletedSequence;
            private GunSoulResetPlan gunSoulReset;
            private IEnumerator gunSoulRoutine;

            internal uint CompletedSequence { get { return gunSoulCompletedSequence; } }
            internal GunSoulResetReadView View { get { return gunSoulReset; } }

            internal object CapturePoofResetKey()
            {
                return gunSoulReset == null ? null : gunSoulReset.CapturePoofResetKey();
            }

            internal bool MatchesPoofResetKey(object key)
            {
                return gunSoulReset != null && gunSoulReset.MatchesPoofResetKey(key);
            }

            internal void BufferWorldPacket(byte[] packet)
            {
                gunSoulReset.worldPackets.Add((byte[])packet.Clone());
            }

            private sealed class GunSoulResetPlan : GunSoulResetReadView
            {
                private GunSoulResetWire.Frame liveFrame;
                private object poofKey;

                public GunSoulResetWire.Frame frame
                {
                    get { return liveFrame; }
                    set
                    {
                        if (!ReferenceEquals(liveFrame, value)) poofKey = null;
                        liveFrame = value;
                    }
                }

                public object CapturePoofResetKey()
                {
                    return poofKey ?? (poofKey = new object());
                }

                public bool MatchesPoofResetKey(object key)
                {
                    return key != null && ReferenceEquals(poofKey, key);
                }

                bool GunSoulResetReadView.running { get { return running; } }
                bool GunSoulResetReadView.worldStarted { get { return worldStarted; } }
                bool GunSoulResetReadView.waitingForTopology { get { return waitingForTopology; } }
                GunSoulResetFrameView GunSoulResetReadView.frame
                {
                    get { return new GunSoulResetFrameView(frame.phase, frame.selected, frame.topologyCut); }
                }
                public readonly List<GunSoulResetWire.Step> steps = new List<GunSoulResetWire.Step>();
                public readonly Dictionary<int, byte> receipts = new Dictionary<int, byte>();
                public readonly List<byte[]> worldPackets = new List<byte[]>();
                public readonly Dictionary<GameObject, GunSoulResetWire.Step> capturedObjects = new Dictionary<GameObject, GunSoulResetWire.Step>();
                public RoomHandler target;
                public List<GunSoulResetWire.Step>[] parts;
                public int receivedParts, drillCursor;
                public bool waitingForTopology, announced;
                public bool running, worldStarted, localReady, localDone, roomsApplied, released;
                public float fadeDuration, fadeHold;
                public int stepCursor;
            }

            internal bool TryBeginGunSoulReset(EtgMultiplayerPlugin plugin)
            {
                if (gunSoulReset != null) return true;
                int selected = -1;
                byte members = 0;
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    if (!plugin.CoopSlotConnected(slot)) continue;
                    Peer peer = slot == 0 ? null : plugin.FindPeerBySlot(slot);
                    if (peer != null && plugin.DrillRoomRecoveryActive(peer)) continue;
                    members |= (byte)(1 << slot);
                    if (!plugin.IsCoopDown(slot)) return false;
                    PlayerVitals vitals;
                    bool waiting = slot == 0 ? plugin.localGunSoulWaiting
                        : plugin.playerVitals.TryGetValue(slot, out vitals) && (vitals.flags & 32) != 0;
                    if (waiting && selected < 0) selected = slot;
                }
                if (selected < 0) return false;
                gunSoulReset = new GunSoulResetPlan { frame = new GunSoulResetWire.Frame {
                    sequence = ++plugin.gunSoulSequence, phase = 1, selected = (byte)selected, members = members,
                    participant = plugin.ParticipantForSlot(selected), deaths = plugin.GetCoopLife(selected).deaths } };
                GameManager.Instance.PauseRaw(true);
                PrepareGunSoulPlayer(plugin);
                if (!plugin.bonfireRecovery.HasPending) gunSoulReset.localReady = true;
                plugin.gunSoulSendAt = 0f;
                return true;
            }

            private void PrepareGunSoulPlayer(EtgMultiplayerPlugin plugin)
            {
                plugin.ResetMapTeleportPending();
                GunSoulResetPlan plan = gunSoulReset;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (plan.frame.selected == (plugin.IsClient ? plugin.mySlot : 0))
                {
                    plugin.RecoverCoopPitFall(player);
                    plugin.RestoreCoopStatusLayer(player);
                    if (plugin.IsClient)
                    {
                        plugin.ClearGunSoulRecoveryRevival();
                        plugin.gunSoulRecoveryRevival = new GunSoulRecoveryRevival {
                            player = player, data = GameManager.Instance.Dungeon.data,
                            deaths = plan.frame.deaths, floor = plugin.myFloor, epoch = plugin.sessionEpoch,
                            sequence = plan.frame.sequence };
                    }
                    PlayerController previousPlayer = plugin.cookieRevivingPlayer;
                    GunSoulRecoveryRevival previousRevival = plugin.startingGunSoulRecoveryRevival;
                    plugin.cookieRevivingPlayer = player;
                    plugin.startingGunSoulRecoveryRevival = plugin.IsClient ? plugin.gunSoulRecoveryRevival : null;
                    try { AccessTools.Method(typeof(PlayerController), "ContinueDarkSoulResetCoop").Invoke(player, null); }
                    finally
                    {
                        plugin.cookieRevivingPlayer = previousPlayer;
                        plugin.startingGunSoulRecoveryRevival = previousRevival;
                    }
                    player.CurrentInputState = PlayerInputState.NoInput;
                }
                plan.localReady = !plugin.bonfireRecovery.HasPending;
                plan.receipts[plugin.IsClient ? plugin.mySlot : 0] = 1;
                gunSoulRoutine = null;
            }

            private IEnumerator RunGunSoulWorld(EtgMultiplayerPlugin plugin)
            {
                GunSoulResetPlan plan = gunSoulReset;
                plan.worldStarted = true;
                plan.running = true;
                plugin.ResetMapTeleportPending();
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                bool selected = plan.frame.selected == (plugin.IsClient ? plugin.mySlot : 0);
                IEnumerator native = (IEnumerator)AccessTools.Method(typeof(Dungeon), "HandleDarkSoulsReset_CR")
                    .Invoke(GameManager.Instance.Dungeon, new object[] { player, false, selected ? plugin.localGunSoulCursedMaximum : 0 });
                try { while (native.MoveNext()) yield return native.Current; }
                finally { ((IDisposable)native).Dispose(); plan.running = false; }
                GameManager.Instance.PreventPausing = true;
                plan.localDone = true;
                plugin.gunSoulWorldAppliedPlans.Add(plan.frame.sequence);
                if (!plugin.IsClient)
                {
                    CaptureGunSoulTopology(plugin, plan);
                    plan.frame.phase = 2;
                }
                plan.receipts[plugin.IsClient ? plugin.mySlot : 0] = 2;
                gunSoulRoutine = null;
                plugin.gunSoulSendAt = 0f;
            }

            internal void TickGunSoulReset(EtgMultiplayerPlugin plugin)
            {
                if (!plugin.IsClient) plugin.CaptureGunSoulWorldRetirements();
                if (plugin.IsClient && plugin.clientRecoveryRequired && !plugin.clientHostResumeRequired) BeginGunSoulWorldRecovery(plugin);
                if (plugin.IsClient && !plugin.gunSoulWorldRecovering && plugin.gunSoulWorldPendingLive != null && plugin.GunSoulLivePlayerReady())
                {
                    GunSoulWorldTransfer pending = plugin.gunSoulWorldPendingLive;
                    if (pending.frame.phase == 1)
                    {
                        plugin.gunSoulWorldPendingLive = null;
                        HandleGunSoulResetFrame(plugin, pending.frame);
                    }
                    else BeginGunSoulWorldRecovery(plugin);
                }
                plugin.TickGunSoulOnlineRecovery();
                plugin.bonfireRecovery.ResendIfDue(plugin);
                GunSoulResetPlan plan = gunSoulReset;
                if (plan == null) return;
                if (plugin.IsClient && !plugin.bonfireRecovery.HasPending) plan.localReady = true;
                if (!plugin.IsClient)
                {
                    if (plan.frame.phase == 3 && !plan.released)
                    {
                        plan.released = FinishGunSoulReset(plugin);
                        if (plan.released) plan.receipts[0] = 3;
                    }
                    if (plan.frame.phase == 1) CaptureGunSoulTopology(plugin, plan);
                    plan.waitingForTopology = false;
                    bool complete = true;
                    for (int slot = 0; slot <= MaxPeers; slot++)
                    {
                        if ((plan.frame.members & (1 << slot)) == 0 || !plugin.CoopSlotConnected(slot)) continue;
                        Peer peer = slot == 0 ? null : plugin.FindPeerBySlot(slot);
                        if (peer != null && plugin.DrillRoomRecoveryActive(peer)) continue;
                        if (peer != null && plan.frame.phase < 3 && peer.drillRoomAcknowledgedCursor < plan.frame.topologyCut)
                            plan.waitingForTopology = true;
                        byte reached;
                        if (!plan.receipts.TryGetValue(slot, out reached) || reached < plan.frame.phase) complete = false;
                    }
                    // Keep even an older 402 client in its normal room tick until the
                    // initial cut is installed. Later growth is carried on live retries.
                    if (plan.waitingForTopology && !plan.announced) return;
                    if (plan.waitingForTopology) complete = false;
                    if (complete && plan.frame.phase == 1 && !plan.running)
                    {
                        gunSoulRoutine = RunGunSoulWorld(plugin);
                        plugin.StartCoroutine(gunSoulRoutine);
                    }
                    else if (complete && plan.frame.phase == 2)
                    {
                        plan.frame.phase = 3;
                        PlayerVitals selectedVitals;
                        if (plan.frame.selected != 0 && plugin.playerVitals.TryGetValue(plan.frame.selected, out selectedVitals))
                            selectedVitals.flags = (byte)(selectedVitals.flags & ~32);
                        if (plugin.CoopSlotConnected(plan.frame.selected))
                            plugin.CommitCoopRevival(plan.frame.selected, plugin.GetCoopLife(plan.frame.selected).deaths, -1, plugin.hostFloorCounter);
                        RememberGunSoulWorldPlan(plugin, plan);
                        plan.released = FinishGunSoulReset(plugin);
                        if (plan.released) plan.receipts[0] = 3;
                        foreach (byte[] packet in plan.worldPackets) plugin.BroadcastWorldPacket(packet);
                        plan.worldPackets.Clear();
                        plugin.gunSoulSendAt = 0f;
                    }
                    else if (complete && plan.frame.phase == 3)
                    {
                        gunSoulCompletedSequence = plan.frame.sequence;
                        gunSoulReset = null;
                        GameManager.Instance.ForceUnpause();
                        GameManager.Instance.PreventPausing = false;
                        plugin.BroadcastCoopLife();
                        return;
                    }
                }
                if (plugin.IsClient && plugin.drillRoomAppliedSequence < plan.frame.topologyCut) return;
                if (Time.unscaledTime < plugin.gunSoulSendAt) return;
                plugin.gunSoulSendAt = Time.unscaledTime + 0.15f;
                if (plugin.IsClient)
                {
                    byte reached = plan.released ? (byte)3 : plan.localDone ? (byte)2 : plan.localReady ? (byte)1 : (byte)0;
                    if (reached != 0 && !plugin.bonfireRecovery.HasPending) plugin.SendGunSoulAck(plan.frame.sequence, reached);
                    return;
                }
                plan.announced = true;
                int parts = plan.frame.phase == 2 ? Math.Max(1, (plan.steps.Count + GunSoulResetWire.StepsPerPart - 1) / GunSoulResetWire.StepsPerPart) : 1;
                for (int part = 0; part < parts; part++)
                {
                    GunSoulResetWire.Frame frame = CopyGunSoulFrame(plan.frame);
                    frame.part = (ushort)part;
                    frame.parts = (ushort)parts;
                    if (frame.phase == 2) frame.steps.AddRange(plan.steps.GetRange(part * GunSoulResetWire.StepsPerPart,
                        Math.Min(GunSoulResetWire.StepsPerPart, plan.steps.Count - part * GunSoulResetWire.StepsPerPart)));
                    plugin.BroadcastWorldPacket(GunSoulResetWire.Encode(frame, ProtocolRevision));
                }
            }

            internal void HandleGunSoulReset(EtgMultiplayerPlugin plugin, byte[] packet)
            {
                GunSoulResetWire.Frame frame;
                if (!GunSoulResetWire.TryRead(packet, ProtocolRevision, out frame)) return;
                if (frame.mode != GunSoulResetWire.Live)
                {
                    if (plugin.gunSoulWorldRecovering) plugin.ReceiveGunSoulWorldFrame(frame);
                    return;
                }
                if (plugin.clientRecoveryRequired && !plugin.clientHostResumeRequired) BeginGunSoulWorldRecovery(plugin);
                if (!plugin.clientHostResumeRequired && gunSoulReset == null && frame.phase > 1
                    && frame.sequence > gunSoulCompletedSequence)
                    BeginGunSoulWorldRecovery(plugin);
                if (!plugin.clientHostResumeRequired && gunSoulReset != null && frame.phase == 3
                    && frame.sequence == gunSoulReset.frame.sequence && !gunSoulReset.localDone && !gunSoulReset.running)
                    BeginGunSoulWorldRecovery(plugin);
                if (plugin.gunSoulWorldRecovering || !plugin.GunSoulLivePlayerReady())
                {
                    plugin.ReceiveGunSoulWorldFrame(frame);
                    return;
                }
                HandleGunSoulResetFrame(plugin, frame);
            }

            private void HandleGunSoulResetFrame(EtgMultiplayerPlugin plugin, GunSoulResetWire.Frame frame)
            {
                if ((frame.members & (1 << plugin.mySlot)) == 0) return;
                if (frame.sequence == gunSoulCompletedSequence) { plugin.SendGunSoulAck(frame.sequence, 3); return; }
                if (unchecked((int)(frame.sequence - gunSoulCompletedSequence)) < 0) return;
                if (gunSoulReset == null)
                {
                    if (frame.phase != 1) return;
                    gunSoulReset = new GunSoulResetPlan { frame = frame };
                    GameManager.Instance.PauseRaw(true);
                    PrepareGunSoulPlayer(plugin);
                }
                GunSoulResetPlan plan = gunSoulReset;
                if (frame.sequence != plan.frame.sequence || frame.phase < plan.frame.phase) return;
                if (frame.selected != plan.frame.selected || frame.members != plan.frame.members
                    || frame.participant != plan.frame.participant || frame.deaths != plan.frame.deaths) return;
                // Remember the dependency even if this fragment precedes the F8
                // creation. Never let an older phase-1 retry lower the cut.
                plan.frame.topologyCut = Math.Max(plan.frame.topologyCut, frame.topologyCut);
                if (frame.phase == 2 && !plan.worldStarted)
                {
                    if (plugin.drillRoomAppliedSequence < plan.frame.topologyCut || frame.topologyCut < plan.frame.topologyCut) return;
                    DungeonData data = GameManager.Instance.Dungeon.data;
                    RoomHandler target = data.GetAbsoluteRoomFromPosition(new IntVector2(frame.targetX, frame.targetY));
                    if (target == null || target.area.basePosition != new IntVector2(frame.targetX, frame.targetY)
                        || data[new IntVector2(frame.cellX, frame.cellY)] == null) return;
                    foreach (GunSoulResetWire.Step step in frame.steps)
                    {
                        RoomHandler room = data.GetAbsoluteRoomFromPosition(new IntVector2(step.x, step.y));
                        if (room == null || room.area.basePosition != new IntVector2(step.x, step.y)) return;
                        if (step.kind == 3)
                        {
                            RuntimePrototypeRoomData prototype = room.area.runtimePrototypeData;
                            if (step.layer >= prototype.additionalObjectLayers.Count) return;
                            List<PrototypePlacedObjectData> objects = step.layer < 0 ? prototype.placedObjects : prototype.additionalObjectLayers[step.layer].placedObjects;
                            if (step.objectIndex >= objects.Count) return;
                            PrototypePlacedObjectData placed = objects[step.objectIndex];
                            if ((step.spawnKind == 1 && (placed.placeableContents == null || step.variant < 0
                                || step.variant >= placed.placeableContents.variantTiers.Count))
                                || (step.spawnKind != 1 && placed.nonenemyBehaviour == null)) return;
                        }
                    }
                    if (plan.parts == null) plan.parts = new List<GunSoulResetWire.Step>[frame.parts];
                    if (frame.parts != plan.parts.Length || plan.parts[frame.part] != null) return;
                    plan.parts[frame.part] = frame.steps;
                    plan.receivedParts++;
                    if (plan.receivedParts != plan.parts.Length) return;
                    foreach (List<GunSoulResetWire.Step> steps in plan.parts) plan.steps.AddRange(steps);
                    plan.frame = frame;
                    plan.target = target;
                    gunSoulRoutine = RunGunSoulWorld(plugin);
                    plugin.StartCoroutine(gunSoulRoutine);
                }
                else if (frame.phase == 3 && plan.localDone)
                {
                    plan.frame.phase = 3;
                    if (!plan.released && !FinishGunSoulReset(plugin)) return;
                    plan.released = true;
                    gunSoulCompletedSequence = frame.sequence;
                    GameManager.Instance.ForceUnpause();
                    GameManager.Instance.PreventPausing = false;
                    gunSoulReset = null;
                    plugin.SendGunSoulAck(frame.sequence, 3);
                }
            }

            internal void HandleGunSoulAck(EtgMultiplayerPlugin plugin, byte[] packet, int slot)
            {
                if ((packet[6] & 128) != 0)
                {
                    if (!plugin.IsClient && packet[5] <= 3) HandleGunSoulWorldRequest(plugin, packet, slot);
                    else if (plugin.IsClient && packet[5] == 3 && plugin.gunSoulWorldOnlineResultApplied && plugin.gunSoulWorldRecoveryReady
                        && !plugin.clientRecoveryRequired && !plugin.clientHostResumeRequired
                        && BitConverter.ToUInt32(packet, 8) == plugin.gunSoulWorldHistoryApplied)
                    {
                        plugin.CompleteGunSoulWorldRecovery();
                        plugin.ReleaseRecoveryProtection();
                        plugin.MarkClientRecoveryDirty();
                        plugin.clientRecoveryProgress.RequestPersistence();
                    }
                    return;
                }
                uint sequence = BitConverter.ToUInt32(packet, 8);
                if (packet[5] == 4)
                {
                    plugin.bonfireRecovery.Acknowledge(sequence);
                    return;
                }
                if (plugin.IsClient || gunSoulReset == null || sequence != gunSoulReset.frame.sequence
                    || packet[5] > gunSoulReset.frame.phase || (gunSoulReset.frame.members & (1 << slot)) == 0) return;
                byte reached;
                gunSoulReset.receipts.TryGetValue(slot, out reached);
                gunSoulReset.receipts[slot] = Math.Max(reached, packet[5]);
            }

            private bool FinishGunSoulReset(EtgMultiplayerPlugin plugin)
            {
                if (gunSoulReset.frame.selected == (plugin.IsClient ? plugin.mySlot : 0))
                {
                    plugin.localGunSoulWaiting = false;
                    plugin.RestoreCoopPlayer(false);
                    if (plugin.localDowned) return false;
                    plugin.gunSoulPersonalSequence = gunSoulReset.frame.sequence;
                    plugin.BeginLocalRecovery();
                }
                else plugin.ApplyCoopDowningNative(GameManager.Instance.PrimaryPlayer, null);
                Pixelator.Instance.FadeToBlack(gunSoulReset.fadeDuration, true, gunSoulReset.fadeHold);
                return true;
            }

            internal void ClearGunSoulReset(EtgMultiplayerPlugin plugin)
            {
                plugin.ClearGunSoulWorldRecovery();
                if (gunSoulRoutine != null)
                {
                    IEnumerator routine = gunSoulRoutine;
                    gunSoulRoutine = null;
                    plugin.StopCoroutine(routine);
                    ((IDisposable)routine).Dispose();
                }
                if (gunSoulReset != null && GameManager.HasInstance)
                {
                    PlayerController player = GameManager.Instance.PrimaryPlayer;
                    if (player != null) player.CurrentInputState = PlayerInputState.AllInput;
                    GameManager.Instance.ForceUnpause();
                    GameManager.Instance.PreventPausing = false;
                    Pixelator.Instance.FadeToBlack(0.5f, true);
                }
                gunSoulReset = null;
                plugin.localGunSoulWaiting = false;
                plugin.bonfireRecovery.ForgetObservation();
                plugin.networkGunSoulBonfire = null;
                plugin.bonfireRecovery.DiscardNotification();
                plugin.gunSoulBonfireReceipts.Clear();
                plugin.gunSoulVisitedRooms.Clear();
                plugin.bonfireRecovery.ResetSequence();
                gunSoulCompletedSequence = plugin.gunSoulSequence = 0;
            }

            internal void BeginGunSoulWorldRecovery(EtgMultiplayerPlugin plugin)
            {
                if (!plugin.IsClient || plugin.gunSoulWorldRecovering) return;
                plugin.gunSoulWorldRecovering = true;
                plugin.gunSoulWorldRecoveryReady = false;
                plugin.gunSoulWorldState.gunSoulWorldEnd = null;
                plugin.gunSoulWorldState.gunSoulWorldRequestAt = 0f;
                plugin.gunSoulWorldOnlineStartSequence = gunSoulCompletedSequence;
                plugin.gunSoulWorldState.gunSoulOnlineRevival = null;
                plugin.ResetMapTeleportPending();
                plugin.ProtectForRecovery();
                if (gunSoulRoutine != null)
                {
                    IEnumerator routine = gunSoulRoutine;
                    gunSoulRoutine = null;
                    plugin.StopCoroutine(routine);
                    ((IDisposable)routine).Dispose();
                }
                if (gunSoulReset != null)
                {
                    if (gunSoulReset.localDone) plugin.gunSoulWorldAppliedPlans.Add(gunSoulReset.frame.sequence);
                    bool selected = gunSoulReset.frame.participant == plugin.participantId;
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

            private void RememberGunSoulWorldPlan(EtgMultiplayerPlugin plugin, GunSoulResetPlan plan)
            {
                GunSoulResetWire.Frame entry = CopyGunSoulFrame(plan.frame);
                entry.phase = 3;
                entry.mode = GunSoulResetWire.History;
                entry.history = (uint)plugin.gunSoulWorldState.gunSoulWorldHistory.Count + 1;
                entry.steps.AddRange(plan.steps);
                plugin.gunSoulWorldState.gunSoulWorldHistory.Add(entry);
                plan.frame.history = entry.history;
            }

            private static void TrackGunSoulWorldObject(EtgMultiplayerPlugin plugin, GunSoulResetWire.Step step, GameObject value, RoomHandler room)
            {
                if (!plugin.IsClient) step.objectId = ++plugin.gunSoulWorldState.gunSoulWorldObjectSequence;
                plugin.gunSoulWorldState.gunSoulWorldObjects[step.objectId] = new GunSoulWorldObject { value = value, room = room, active = value.activeSelf };
            }

            private void SendGunSoulWorldParts(EtgMultiplayerPlugin plugin, GunSoulResetWire.Frame frame, List<GunSoulResetWire.Step> steps,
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
                    plugin.SendWorldPacket(GunSoulResetWire.Encode(packet, ProtocolRevision), target);
                }
            }

            private void HandleGunSoulWorldRequest(EtgMultiplayerPlugin plugin, byte[] packet, int slot)
            {
                Peer peer = plugin.FindPeerBySlot(slot);
                if (peer == null || plugin.currentEnvelopeBinding != peer.originBinding) return;
                plugin.CaptureGunSoulWorldRetirements();
                GunSoulWorldReceipt previous;
                plugin.gunSoulWorldReceipts.TryGetValue(peer, out previous);
                if (packet[5] >= 2)
                {
                    bool completed = previous != null && previous.attempt == peer.admissionAttempt
                        && previous.completed && previous.history == BitConverter.ToUInt32(packet, 8)
                        && previous.history == plugin.gunSoulWorldState.gunSoulWorldHistory.Count && previous.sequence == plugin.gunSoulSequence;
                    if (completed)
                    {
                        if (packet[5] == 3) plugin.SendWorldPacket(packet, peer.handle);
                        return;
                    }
                    GunSoulWorldReceipt receipt = new GunSoulWorldReceipt {
                        attempt = peer.admissionAttempt, history = BitConverter.ToUInt32(packet, 8) };
                    plugin.gunSoulWorldReceipts[peer] = receipt;
                    if (packet[5] == 3 && !peer.recoveryRequired && !peer.hostResumeRequired
                        && plugin.GunSoulPeerWorldRecoveryReady(peer))
                    {
                        plugin.BeginDrillRoomReplay(peer);
                        plugin.SendWorldPacket(packet, peer.handle);
                    }
                    return;
                }
                bool completedRequest = previous != null && previous.attempt == peer.admissionAttempt && previous.completed
                    && previous.history == plugin.gunSoulWorldState.gunSoulWorldHistory.Count && previous.sequence == plugin.gunSoulSequence;
                if (!completedRequest) plugin.BeginDrillRoomRecovery(peer);
                GunSoulResetWire.Frame end = gunSoulReset != null ? CopyGunSoulFrame(gunSoulReset.frame)
                    : new GunSoulResetWire.Frame { sequence = plugin.gunSoulSequence, phase = 3, members = 1 };
                end.mode = GunSoulResetWire.HistoryEnd;
                end.history = (uint)plugin.gunSoulWorldState.gunSoulWorldHistory.Count;
                end.topologyCut = completedRequest ? previous.topologyCut : peer.drillRoomReplayCut;
                plugin.SendWorldPacket(GunSoulResetWire.Encode(end, ProtocolRevision), peer.handle);
                uint next = BitConverter.ToUInt32(packet, 8);
                int part = packet[6] & 127;
                if (next > 0 && next <= plugin.gunSoulWorldState.gunSoulWorldHistory.Count)
                {
                    GunSoulResetWire.Frame entry = plugin.gunSoulWorldState.gunSoulWorldHistory[(int)next - 1];
                    SendGunSoulWorldParts(plugin, entry, entry.steps, peer.handle, part, 4);
                }
                else if (next == plugin.gunSoulWorldState.gunSoulWorldHistory.Count + 1 && gunSoulReset != null)
                {
                    var steps = gunSoulReset.frame.phase == 2 ? gunSoulReset.steps : new List<GunSoulResetWire.Step>();
                    SendGunSoulWorldParts(plugin, gunSoulReset.frame, steps, peer.handle, part, 4);
                }
            }

            internal IEnumerator ReplayGunSoulWorldHistory(EtgMultiplayerPlugin plugin, GunSoulWorldTransfer transfer, bool history)
            {
                GunSoulResetWire.Frame frame = transfer.frame;
                List<GunSoulResetWire.Step> steps = transfer.Steps();
                if (frame.mode == GunSoulResetWire.Retirements)
                    foreach (GunSoulResetWire.Step step in steps) plugin.ApplyGunSoulWorldRetirement(step);
                else if (!plugin.gunSoulWorldAppliedPlans.Contains(frame.sequence))
                {
                    GunSoulResetPlan previous = gunSoulReset;
                    var replay = new GunSoulResetPlan { frame = frame, running = true };
                    replay.steps.AddRange(steps);
                    gunSoulReset = replay;
                    try { GunSoulResetRooms(null); }
                    finally { gunSoulReset = previous; }
                    plugin.gunSoulWorldAppliedPlans.Add(frame.sequence);
                }
                yield return null;
                if (history)
                {
                    plugin.gunSoulWorldHistoryApplied = frame.history;
                    plugin.gunSoulWorldState.gunSoulWorldPending.Remove(frame.history);
                    if (frame.mode == GunSoulResetWire.History)
                    {
                        plugin.gunSoulRecoveryResults.Add(frame);
                        gunSoulCompletedSequence = Math.Max(gunSoulCompletedSequence, frame.sequence);
                    }
                }
                plugin.gunSoulWorldRecoveryRoutine = null;
                plugin.gunSoulWorldState.gunSoulWorldRequestAt = 0f;
            }

            internal static bool GunSoulRoomShouldReset(RoomHandler room)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && plugin.gunSoulResetOwnership.gunSoulReset != null && plugin.gunSoulResetOwnership.gunSoulReset.running && plugin.IsClient)
                {
                    GunSoulResetWire.Step step = plugin.gunSoulResetOwnership.gunSoulReset.steps[plugin.gunSoulResetOwnership.gunSoulReset.stepCursor++];
                    GunSoulRoomReward.SetValue(room, step.rewarded);
                    return step.reset;
                }
                bool rewarded = (bool)GunSoulRoomReward.GetValue(room);
                bool reset = GameManager.Instance.PrimaryPlayer.CurrentRoom != room
                    && (room.visibility != RoomHandler.VisibilityStatus.OBSCURED
                        || (plugin != null && plugin.gunSoulResetOwnership.gunSoulReset != null && plugin.gunSoulResetOwnership.gunSoulReset.running
                            && plugin.gunSoulVisitedRooms.Contains(room)))
                    && !(room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS && rewarded);
                if (plugin != null && plugin.gunSoulResetOwnership.gunSoulReset != null && plugin.gunSoulResetOwnership.gunSoulReset.running)
                {
                    plugin.gunSoulResetOwnership.gunSoulReset.steps.Add(new GunSoulResetWire.Step { x = (short)room.area.basePosition.x,
                        y = (short)room.area.basePosition.y, reset = reset, rewarded = rewarded });
                    if (reset)
                    {
                        List<AIActor> actors = (List<AIActor>)GunSoulActiveEnemies.GetValue(room);
                        if (actors != null)
                            foreach (KeyValuePair<int, EnemyState> enemy in plugin.enemyStates)
                                if (actors.Contains(enemy.Value.actor)) plugin.silentRetiredEnemyIds.Add(enemy.Key);
                    }
                }
                return reset;
            }

            internal static void GunSoulResetRooms(RoomHandler room)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || plugin.gunSoulResetOwnership.gunSoulReset == null || !plugin.IsClient || !plugin.gunSoulResetOwnership.gunSoulReset.running)
                { room.ResetPredefinedRoomLikeDarkSouls(); return; }
                GunSoulResetPlan plan = plugin.gunSoulResetOwnership.gunSoulReset;
                if (plan.roomsApplied) return;
                plan.roomsApplied = true;
                bool previous = plugin.networkRoomLedger.BeginApply();
                try
                {
                    while (plan.stepCursor < plan.steps.Count)
                    {
                        GunSoulResetWire.Step step = plan.steps[plan.stepCursor];
                        if (step.kind != 1) throw new InvalidOperationException("GunSoul room plan order");
                        GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(new IntVector2(step.x, step.y))
                            .ResetPredefinedRoomLikeDarkSouls();
                    }
                }
                finally { plugin.networkRoomLedger.RestoreApply(previous); }
            }

            internal static GameObject GunSoulResetPlaceable(DungeonPlaceable placeable, RoomHandler room,
                IntVector2 location, bool onlyActors, bool deferConfiguration)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && plugin.IsClient && plugin.gunSoulResetOwnership.gunSoulReset != null && plugin.gunSoulResetOwnership.gunSoulReset.running) return null;
                int variant;
                GameObject result = placeable.InstantiateObject(room, location, out variant, -1, onlyActors, deferConfiguration);
                if (plugin != null && plugin.gunSoulResetOwnership.gunSoulReset != null && plugin.gunSoulResetOwnership.gunSoulReset.running
                    && result != null && result.GetComponent<AIActor>() == null)
                    plugin.gunSoulResetOwnership.gunSoulReset.capturedObjects[result] = new GunSoulResetWire.Step { kind = 3, spawnKind = 1,
                        x = (short)room.area.basePosition.x, y = (short)room.area.basePosition.y,
                        variant = (short)variant, locationX = (short)location.x, locationY = (short)location.y };
                return result;
            }

            internal static GameObject GunSoulResetActors(DungeonPlaceableBehaviour prefab, RoomHandler room,
                IntVector2 location, bool deferConfiguration)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && plugin.IsClient && plugin.gunSoulResetOwnership.gunSoulReset != null && plugin.gunSoulResetOwnership.gunSoulReset.running
                    && prefab.GetComponent<AIActor>() != null) return null;
                GameObject result = prefab.InstantiateObjectOnlyActors(room, location, deferConfiguration);
                if (plugin != null && !plugin.IsClient && plugin.gunSoulResetOwnership.gunSoulReset != null && plugin.gunSoulResetOwnership.gunSoulReset.running
                    && result != null && result.GetComponent<AIActor>() == null)
                    plugin.gunSoulResetOwnership.gunSoulReset.capturedObjects[result] = new GunSoulResetWire.Step { kind = 3, spawnKind = 2,
                        x = (short)room.area.basePosition.x, y = (short)room.area.basePosition.y,
                        locationX = (short)location.x, locationY = (short)location.y };
                return result;
            }

            internal static GameObject GunSoulResetObjects(DungeonPlaceableBehaviour prefab, RoomHandler room,
                IntVector2 location, bool deferConfiguration)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && plugin.IsClient && plugin.gunSoulResetOwnership.gunSoulReset != null && plugin.gunSoulResetOwnership.gunSoulReset.running
                    && prefab.GetComponent<AIActor>() != null) return null;
                GameObject result = prefab.InstantiateObject(room, location, deferConfiguration);
                if (plugin != null && !plugin.IsClient && plugin.gunSoulResetOwnership.gunSoulReset != null && plugin.gunSoulResetOwnership.gunSoulReset.running
                    && result != null && result.GetComponent<AIActor>() == null)
                    plugin.gunSoulResetOwnership.gunSoulReset.capturedObjects[result] = new GunSoulResetWire.Step { kind = 3, spawnKind = 3,
                        x = (short)room.area.basePosition.x, y = (short)room.area.basePosition.y,
                        locationX = (short)location.x, locationY = (short)location.y };
                return result;
            }

            internal static void GunSoulResetFields(RoomHandler room, PrototypePlacedObjectData placed, GameObject result)
            {
                room.HandleFields(placed, result);
                EtgMultiplayerPlugin plugin = Instance;
                GunSoulResetWire.Step step;
                if (plugin == null || plugin.gunSoulResetOwnership.gunSoulReset == null || !plugin.gunSoulResetOwnership.gunSoulReset.running
                    || !plugin.gunSoulResetOwnership.gunSoulReset.capturedObjects.TryGetValue(result, out step)) return;
                RuntimePrototypeRoomData prototype = room.area.runtimePrototypeData;
                for (int layer = -1; layer < prototype.additionalObjectLayers.Count; layer++)
                {
                    List<PrototypePlacedObjectData> objects = layer < 0 ? prototype.placedObjects : prototype.additionalObjectLayers[layer].placedObjects;
                    int index = objects.IndexOf(placed);
                    if (index < 0) continue;
                    step.layer = (short)layer;
                    step.objectIndex = (ushort)index;
                    step.positionX = result.transform.position.x;
                    step.positionY = result.transform.position.y;
                    step.positionZ = result.transform.position.z;
                    TrackGunSoulWorldObject(plugin, step, result, room);
                    plugin.gunSoulResetOwnership.gunSoulReset.steps.Add(step);
                    plugin.gunSoulResetOwnership.gunSoulReset.capturedObjects.Remove(result);
                    break;
                }
            }

            internal static bool GunSoulReplayPlacement(RoomHandler room)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || plugin.gunSoulResetOwnership.gunSoulReset == null || !plugin.gunSoulResetOwnership.gunSoulReset.running) return false;
                GunSoulResetPlan plan = plugin.gunSoulResetOwnership.gunSoulReset;
                RuntimePrototypeRoomData prototype = room.area.runtimePrototypeData;
                if (!plugin.IsClient)
                {
                    plan.steps.Add(new GunSoulResetWire.Step { kind = 2, x = (short)room.area.basePosition.x, y = (short)room.area.basePosition.y });
                    return false;
                }
                GunSoulResetWire.Step marker = plan.steps[plan.stepCursor++];
                if (marker.kind != 2) throw new InvalidOperationException("GunSoul placement plan order");
                while (plan.stepCursor < plan.steps.Count && plan.steps[plan.stepCursor].kind == 3)
                {
                    GunSoulResetWire.Step step = plan.steps[plan.stepCursor++];
                    PrototypePlacedObjectData placed = step.layer < 0 ? prototype.placedObjects[step.objectIndex]
                        : prototype.additionalObjectLayers[step.layer].placedObjects[step.objectIndex];
                    IntVector2 location = new IntVector2(step.locationX, step.locationY);
                    GameObject result = step.spawnKind == 1
                        ? DungeonPlaceableUtility.InstantiateDungeonPlaceableOnlyActors(
                            placed.placeableContents.variantTiers[step.variant].GetOrLoadPlaceableObject, room, location, false)
                        : step.spawnKind == 2 ? placed.nonenemyBehaviour.InstantiateObjectOnlyActors(room, location)
                        : placed.nonenemyBehaviour.InstantiateObject(room, location);
                    result.transform.position = new Vector3(step.positionX, step.positionY, step.positionZ);
                    SpeculativeRigidbody body = result.GetComponent<SpeculativeRigidbody>();
                    if (body != null)
                    {
                        body.Reinitialize();
                        OnGunSoulWorldObstacleReinitialized(body);
                    }
                    IPlayerInteractable[] interactables = result.GetInterfacesInChildren<IPlayerInteractable>();
                    foreach (IPlayerInteractable interactable in interactables) room.RegisterInteractable(interactable);
                    room.HandleFields(placed, result);
                    result.transform.parent = room.hierarchyParent;
                    TrackGunSoulWorldObject(plugin, step, result, room);
                    Dictionary<int, RoomEventTriggerArea> triggers = (Dictionary<int, RoomEventTriggerArea>)GunSoulTriggerMap.GetValue(room);
                    if (placed.linkedTriggerAreaIDs != null && triggers != null)
                        foreach (int trigger in placed.linkedTriggerAreaIDs)
                            if (triggers.ContainsKey(trigger)) triggers[trigger].AddGameObject(result);
                    PathMover path = result.GetComponent<PathMover>();
                    if (placed.assignedPathIDx != -1 && path != null)
                    {
                        path.Path = prototype.paths[placed.assignedPathIDx];
                        path.PathStartNode = placed.assignedPathStartNode;
                        path.RoomHandler = room;
                    }
                }
                List<PrototypeRoomObjectLayer> reinforcements = (List<PrototypeRoomObjectLayer>)GunSoulReinforcements.GetValue(room);
                if (reinforcements != null) reinforcements.Clear();
                return true;
            }

            internal static RoomHandler GunSoulResetTarget(DungeonData data)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || plugin.gunSoulResetOwnership.gunSoulReset == null || !plugin.gunSoulResetOwnership.gunSoulReset.running) return data.Entrance;
                if (!plugin.IsClient)
                    plugin.gunSoulResetOwnership.gunSoulReset.target = plugin.networkGunSoulBonfire ?? data.Entrance;
                return plugin.gunSoulResetOwnership.gunSoulReset.target;
            }

            internal static IntVector2 GunSoulResetCell(RoomHandler room, int width, int height)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || plugin.gunSoulResetOwnership.gunSoulReset == null || !plugin.gunSoulResetOwnership.gunSoulReset.running)
                    return room.GetCenteredVisibleClearSpot(width, height);
                GunSoulResetWire.Frame frame = plugin.gunSoulResetOwnership.gunSoulReset.frame;
                if (!plugin.IsClient)
                {
                    IntVector2 cell = room.GetCenteredVisibleClearSpot(width, height);
                    frame.targetX = (short)room.area.basePosition.x;
                    frame.targetY = (short)room.area.basePosition.y;
                    frame.cellX = (short)cell.x;
                    frame.cellY = (short)cell.y;
                }
                return new IntVector2(frame.cellX, frame.cellY);
            }

            internal static void GunSoulResetFade(Pixelator pixelator, float duration, bool reverse, float hold)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && plugin.gunSoulResetOwnership.gunSoulReset != null && plugin.gunSoulResetOwnership.gunSoulReset.running && reverse)
                {
                    plugin.gunSoulResetOwnership.gunSoulReset.fadeDuration = duration;
                    plugin.gunSoulResetOwnership.gunSoulReset.fadeHold = hold;
                }
                else pixelator.FadeToBlack(duration, reverse, hold);
            }

            // Drill replay is cumulative. Require the prefix through the last room/shape
            // change, not any chest, player or camera traffic that happens to follow it.
            private void CaptureGunSoulTopology(EtgMultiplayerPlugin plugin, GunSoulResetPlan plan)
            {
                while (plan.drillCursor < plugin.drillRoomHistory.Count)
                {
                    DrillRoomEvent entry = plugin.drillRoomHistory[plan.drillCursor++];
                    if (entry.Operation == DrillRoomOperation.Duplicate || entry.Operation == DrillRoomOperation.Fallback
                        || entry.Operation == DrillRoomOperation.CreepyEye || entry.Operation == DrillRoomOperation.Expand
                        || entry.Operation == DrillRoomOperation.Shrink)
                        plan.frame.topologyCut = entry.Sequence;
                }
            }
        }
    }
}
