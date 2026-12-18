using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    using GunSoulResetHost = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetHost;

    // Compatibility facade for other plugin partials: no Wire frame or plan can escape.
    internal interface GunSoulResetReadView
    {
        bool running { get; }
        bool worldStarted { get; }
        bool waitingForTopology { get; }
        GunSoulResetFrameView frame { get; }
    }

    internal struct GunSoulResetFrameView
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

    internal sealed class GunSoulResetOwnershipService
    {
        private uint gunSoulSequence, gunSoulCompletedSequence;
        private float gunSoulSendAt;
        private GunSoulResetPlan gunSoulReset;
        private IEnumerator gunSoulRoutine;

        internal uint Sequence { get { return gunSoulSequence; } }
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

        internal bool TryBeginGunSoulReset(GunSoulResetHost host)
        {
            if (gunSoulReset != null) return true;
            int selected = -1;
            byte members = 0;
            for (int slot = 0; slot <= EtgMultiplayerPlugin.MaxPeers; slot++)
            {
                EtgMultiplayerPlugin.Peer peer;
                if (!host.TryGetMember(slot, out peer)) continue;
                members |= (byte)(1 << slot);
                if (!host.IsDown(slot)) return false;
                if (host.WaitingForReset(slot) && selected < 0) selected = slot;
            }
            if (selected < 0) return false;
            gunSoulReset = new GunSoulResetPlan { frame = new GunSoulResetWire.Frame {
                sequence = ++gunSoulSequence, phase = 1, selected = (byte)selected, members = members,
                participant = host.ParticipantForSlot(selected), deaths = host.Deaths(selected) } };
            GameManager.Instance.PauseRaw(true);
            PrepareGunSoulPlayer(host);
            if (!host.BonfirePending) gunSoulReset.localReady = true;
            gunSoulSendAt = 0f;
            return true;
        }

        private void PrepareGunSoulPlayer(GunSoulResetHost host)
        {
            host.ResetMapTeleportPending();
            GunSoulResetPlan plan = gunSoulReset;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (plan.frame.selected == host.LocalSlot)
            {
                host.RestorePlayerForReset(player);
                if (host.IsClient)
                {
                    host.ClearRecoveryRevival();
                    host.BeginSelectedRevival(player, plan.frame.deaths, plan.frame.sequence);
                }
                host.ContinueSelectedReset(player);
                player.CurrentInputState = PlayerInputState.NoInput;
            }
            plan.localReady = !host.BonfirePending;
            plan.receipts[host.LocalSlot] = 1;
            gunSoulRoutine = null;
        }

        private IEnumerator RunGunSoulWorld(GunSoulResetHost host)
        {
            GunSoulResetPlan plan = gunSoulReset;
            plan.worldStarted = true;
            plan.running = true;
            host.ResetMapTeleportPending();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            bool selected = plan.frame.selected == host.LocalSlot;
            IEnumerator native = (IEnumerator)AccessTools.Method(typeof(Dungeon), "HandleDarkSoulsReset_CR")
                .Invoke(GameManager.Instance.Dungeon, new object[] { player, false, selected ? host.CursedMaximum : 0 });
            try { while (native.MoveNext()) yield return native.Current; }
            finally { ((IDisposable)native).Dispose(); plan.running = false; }
            GameManager.Instance.PreventPausing = true;
            plan.localDone = true;
            host.MarkPlanApplied(plan.frame.sequence);
            if (!host.IsClient)
            {
                CaptureGunSoulTopology(host, plan);
                plan.frame.phase = 2;
            }
            plan.receipts[host.LocalSlot] = 2;
            gunSoulRoutine = null;
            gunSoulSendAt = 0f;
        }

        internal void TickGunSoulReset(GunSoulResetHost host)
        {
            if (!host.IsClient) host.CaptureRetirements();
            if (host.IsClient && host.ClientRecoveryRequired && !host.HostResumeRequired) BeginGunSoulWorldRecovery(host);
            host.TickRecoveryAndBonfire();
            GunSoulResetPlan plan = gunSoulReset;
            if (plan == null) return;
            if (host.IsClient && !host.BonfirePending) plan.localReady = true;
            if (!host.IsClient)
            {
                if (plan.frame.phase == 3 && !plan.released)
                {
                    plan.released = FinishGunSoulReset(host);
                    if (plan.released) plan.receipts[0] = 3;
                }
                if (plan.frame.phase == 1) CaptureGunSoulTopology(host, plan);
                plan.waitingForTopology = false;
                bool complete = true;
                for (int slot = 0; slot <= EtgMultiplayerPlugin.MaxPeers; slot++)
                {
                    EtgMultiplayerPlugin.Peer peer;
                    if ((plan.frame.members & (1 << slot)) == 0 || !host.TryGetMember(slot, out peer)) continue;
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
                    gunSoulRoutine = RunGunSoulWorld(host);
                    host.World.StartRoutine(gunSoulRoutine);
                }
                else if (complete && plan.frame.phase == 2)
                {
                    plan.frame.phase = 3;
                    host.CommitSelectedRevival(plan.frame.selected);
                    RememberGunSoulWorldPlan(host, plan);
                    plan.released = FinishGunSoulReset(host);
                    if (plan.released) plan.receipts[0] = 3;
                    foreach (byte[] packet in plan.worldPackets) host.Broadcast(packet);
                    plan.worldPackets.Clear();
                    gunSoulSendAt = 0f;
                }
                else if (complete && plan.frame.phase == 3)
                {
                    gunSoulCompletedSequence = plan.frame.sequence;
                    gunSoulReset = null;
                    GameManager.Instance.ForceUnpause();
                    GameManager.Instance.PreventPausing = false;
                    host.BroadcastCoopLife();
                    return;
                }
            }
            if (host.IsClient && host.World.AppliedTopology < plan.frame.topologyCut) return;
            if (Time.unscaledTime < gunSoulSendAt) return;
            gunSoulSendAt = Time.unscaledTime + 0.15f;
            if (host.IsClient)
            {
                byte reached = plan.released ? (byte)3 : plan.localDone ? (byte)2 : plan.localReady ? (byte)1 : (byte)0;
                if (reached != 0 && !host.BonfirePending) host.Ack(plan.frame.sequence, reached);
                return;
            }
            plan.announced = true;
            int parts = plan.frame.phase == 2 ? Math.Max(1, (plan.steps.Count + GunSoulResetWire.StepsPerPart - 1) / GunSoulResetWire.StepsPerPart) : 1;
            for (int part = 0; part < parts; part++)
            {
                GunSoulResetWire.Frame frame = GunSoulWorldRecoveryFlow.CopyGunSoulFrame(plan.frame);
                frame.part = (ushort)part;
                frame.parts = (ushort)parts;
                if (frame.phase == 2) frame.steps.AddRange(plan.steps.GetRange(part * GunSoulResetWire.StepsPerPart,
                    Math.Min(GunSoulResetWire.StepsPerPart, plan.steps.Count - part * GunSoulResetWire.StepsPerPart)));
                host.Broadcast(GunSoulResetWire.Encode(frame, EtgMultiplayerPlugin.GunSoulWorldRecoveryPort.Revision));
            }
        }

        internal void HandleGunSoulReset(GunSoulResetHost host, byte[] packet)
        {
            GunSoulResetWire.Frame frame;
            if (!GunSoulResetWire.TryRead(packet, EtgMultiplayerPlugin.GunSoulWorldRecoveryPort.Revision, out frame)) return;
            if (frame.mode != GunSoulResetWire.Live)
            {
                if (host.Recovering) host.ReceiveWorldFrame(frame);
                return;
            }
            if (host.ClientRecoveryRequired && !host.HostResumeRequired) BeginGunSoulWorldRecovery(host);
            if (!host.HostResumeRequired && gunSoulReset == null && frame.phase > 1
                && frame.sequence > gunSoulCompletedSequence)
                BeginGunSoulWorldRecovery(host);
            if (!host.HostResumeRequired && gunSoulReset != null && frame.phase == 3
                && frame.sequence == gunSoulReset.frame.sequence && !gunSoulReset.localDone && !gunSoulReset.running)
                BeginGunSoulWorldRecovery(host);
            if (host.Recovering || !host.LivePlayerReady())
            {
                host.ReceiveWorldFrame(frame);
                return;
            }
            HandleGunSoulResetFrame(host, frame);
        }

        internal void HandleGunSoulResetFrame(EtgMultiplayerPlugin owner, GunSoulResetWire.Frame frame)
        {
            HandleGunSoulResetFrame(new GunSoulResetHost(owner), frame);
        }

        private void HandleGunSoulResetFrame(GunSoulResetHost host, GunSoulResetWire.Frame frame)
        {
            if ((frame.members & (1 << host.Slot)) == 0) return;
            if (frame.sequence == gunSoulCompletedSequence) { host.Ack(frame.sequence, 3); return; }
            if (unchecked((int)(frame.sequence - gunSoulCompletedSequence)) < 0) return;
            if (gunSoulReset == null)
            {
                if (frame.phase != 1) return;
                gunSoulReset = new GunSoulResetPlan { frame = frame };
                GameManager.Instance.PauseRaw(true);
                PrepareGunSoulPlayer(host);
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
                if (host.World.AppliedTopology < plan.frame.topologyCut || frame.topologyCut < plan.frame.topologyCut) return;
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
                gunSoulRoutine = RunGunSoulWorld(host);
                host.World.StartRoutine(gunSoulRoutine);
            }
            else if (frame.phase == 3 && plan.localDone)
            {
                plan.frame.phase = 3;
                if (!plan.released && !FinishGunSoulReset(host)) return;
                plan.released = true;
                gunSoulCompletedSequence = frame.sequence;
                GameManager.Instance.ForceUnpause();
                GameManager.Instance.PreventPausing = false;
                gunSoulReset = null;
                host.Ack(frame.sequence, 3);
            }
        }

        internal void HandleGunSoulAck(GunSoulResetHost host, byte[] packet, int slot)
        {
            if ((packet[6] & 128) != 0)
            {
                if (!host.IsClient && packet[5] <= 3) HandleGunSoulWorldRequest(host, packet, slot);
                else if (host.IsClient && packet[5] == 3 && host.OnlineResultApplied && host.World.WorldReady
                    && !host.ClientRecoveryRequired && !host.HostResumeRequired
                    && BitConverter.ToUInt32(packet, 8) == host.World.HistoryApplied)
                {
                    host.AcceptRecoveryReceipt();
                }
                return;
            }
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (packet[5] == 4)
            {
                host.AcknowledgeBonfire(sequence);
                return;
            }
            if (host.IsClient || gunSoulReset == null || sequence != gunSoulReset.frame.sequence
                || packet[5] > gunSoulReset.frame.phase || (gunSoulReset.frame.members & (1 << slot)) == 0) return;
            byte reached;
            gunSoulReset.receipts.TryGetValue(slot, out reached);
            gunSoulReset.receipts[slot] = Math.Max(reached, packet[5]);
        }

        private bool FinishGunSoulReset(GunSoulResetHost host)
        {
            if (gunSoulReset.frame.selected == host.LocalSlot)
            {
                if (!host.TryRestorePlayer()) return false;
                host.CommitPersonalRevival(gunSoulReset.frame.sequence);
            }
            else host.DownLocalPlayer();
            Pixelator.Instance.FadeToBlack(gunSoulReset.fadeDuration, true, gunSoulReset.fadeHold);
            return true;
        }

        internal void ClearGunSoulReset(GunSoulResetHost host)
        {
            host.ClearWorldRecovery();
            if (gunSoulRoutine != null)
            {
                IEnumerator routine = gunSoulRoutine;
                gunSoulRoutine = null;
                host.World.StopRoutine(routine);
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
            host.ClearPlayerAndBonfire();
            gunSoulCompletedSequence = gunSoulSequence = 0;
        }

        internal void BeginGunSoulWorldRecovery(EtgMultiplayerPlugin owner)
        {
            BeginGunSoulWorldRecovery(new GunSoulResetHost(owner));
        }

        private void BeginGunSoulWorldRecovery(GunSoulResetHost host)
        {
            if (!host.BeginWorldRecovery(gunSoulCompletedSequence)) return;
            if (gunSoulRoutine != null)
            {
                IEnumerator routine = gunSoulRoutine;
                gunSoulRoutine = null;
                host.World.StopRoutine(routine);
                ((IDisposable)routine).Dispose();
            }
            if (gunSoulReset != null)
            {
                if (gunSoulReset.localDone) host.MarkPlanApplied(gunSoulReset.frame.sequence);
                bool selected = gunSoulReset.frame.participant == host.ParticipantId;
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

        private void RememberGunSoulWorldPlan(GunSoulResetHost host, GunSoulResetPlan plan)
        {
            GunSoulResetWire.Frame entry = GunSoulWorldRecoveryFlow.CopyGunSoulFrame(plan.frame);
            entry.phase = 3;
            entry.mode = GunSoulResetWire.History;
            entry.history = (uint)host.World.History.Count + 1;
            entry.steps.AddRange(plan.steps);
            host.World.History.Add(entry);
            plan.frame.history = entry.history;
        }

        private void SendGunSoulWorldParts(GunSoulResetHost host, GunSoulResetWire.Frame frame, List<GunSoulResetWire.Step> steps,
            PeerHandle target, int firstPart, int budget)
        {
            int parts = Math.Max(1, (steps.Count + GunSoulResetWire.StepsPerPart - 1) / GunSoulResetWire.StepsPerPart);
            for (int part = firstPart; part < parts && part < firstPart + budget; part++)
            {
                GunSoulResetWire.Frame packet = GunSoulWorldRecoveryFlow.CopyGunSoulFrame(frame);
                packet.part = (ushort)part;
                packet.parts = (ushort)parts;
                packet.steps.AddRange(steps.GetRange(part * GunSoulResetWire.StepsPerPart,
                    Math.Min(GunSoulResetWire.StepsPerPart, steps.Count - part * GunSoulResetWire.StepsPerPart)));
                host.Send(GunSoulResetWire.Encode(packet, EtgMultiplayerPlugin.GunSoulWorldRecoveryPort.Revision), target);
            }
        }

        private void HandleGunSoulWorldRequest(GunSoulResetHost host, byte[] packet, int slot)
        {
            EtgMultiplayerPlugin.Peer peer = host.BoundPeer(slot);
            if (peer == null) return;
            host.CaptureRetirements();
            EtgMultiplayerPlugin.GunSoulWorldReceipt previous;
            host.World.Receipts.TryGetValue(peer, out previous);
            if (packet[5] >= 2)
            {
                bool completed = previous != null && previous.attempt == peer.admissionAttempt
                    && previous.completed && previous.history == BitConverter.ToUInt32(packet, 8)
                    && previous.history == host.World.History.Count && previous.sequence == gunSoulSequence;
                if (completed)
                {
                    if (packet[5] == 3) host.Send(packet, peer.handle);
                    return;
                }
                EtgMultiplayerPlugin.GunSoulWorldReceipt receipt = new EtgMultiplayerPlugin.GunSoulWorldReceipt {
                    attempt = peer.admissionAttempt, history = BitConverter.ToUInt32(packet, 8) };
                host.World.Receipts[peer] = receipt;
                if (packet[5] == 3 && !peer.recoveryRequired && !peer.hostResumeRequired
                    && host.PeerReady(peer))
                {
                    host.BeginDrillReplay(peer);
                    host.Send(packet, peer.handle);
                }
                return;
            }
            bool completedRequest = previous != null && previous.attempt == peer.admissionAttempt && previous.completed
                && previous.history == host.World.History.Count && previous.sequence == gunSoulSequence;
            if (!completedRequest) host.BeginDrillRecovery(peer);
            GunSoulResetWire.Frame end = gunSoulReset != null ? GunSoulWorldRecoveryFlow.CopyGunSoulFrame(gunSoulReset.frame)
                : new GunSoulResetWire.Frame { sequence = gunSoulSequence, phase = 3, members = 1 };
            end.mode = GunSoulResetWire.HistoryEnd;
            end.history = (uint)host.World.History.Count;
            end.topologyCut = completedRequest ? previous.topologyCut : peer.drillRoomReplayCut;
            host.Send(GunSoulResetWire.Encode(end, EtgMultiplayerPlugin.GunSoulWorldRecoveryPort.Revision), peer.handle);
            uint next = BitConverter.ToUInt32(packet, 8);
            int part = packet[6] & 127;
            if (next > 0 && next <= host.World.History.Count)
            {
                GunSoulResetWire.Frame entry = host.World.History[(int)next - 1];
                SendGunSoulWorldParts(host, entry, entry.steps, peer.handle, part, 4);
            }
            else if (next == host.World.History.Count + 1 && gunSoulReset != null)
            {
                var steps = gunSoulReset.frame.phase == 2 ? gunSoulReset.steps : new List<GunSoulResetWire.Step>();
                SendGunSoulWorldParts(host, gunSoulReset.frame, steps, peer.handle, part, 4);
            }
        }

        internal IEnumerator ReplayGunSoulWorldHistory(EtgMultiplayerPlugin owner, EtgMultiplayerPlugin.GunSoulWorldTransfer transfer, bool history)
        {
            GunSoulResetHost host = new GunSoulResetHost(owner);
            GunSoulResetWire.Frame frame = transfer.frame;
            List<GunSoulResetWire.Step> steps = transfer.Steps();
            if (frame.mode == GunSoulResetWire.Retirements)
                foreach (GunSoulResetWire.Step step in steps) host.World.Retire(step);
            else if (!host.World.PlanApplied(frame.sequence))
            {
                GunSoulResetPlan previous = gunSoulReset;
                var replay = new GunSoulResetPlan { frame = frame, running = true };
                replay.steps.AddRange(steps);
                gunSoulReset = replay;
                try { GunSoulResetRooms(host, null); }
                finally { gunSoulReset = previous; }
                host.MarkPlanApplied(frame.sequence);
            }
            yield return null;
            if (history)
            {
                host.RecordAppliedHistory(frame.history);
                if (frame.mode == GunSoulResetWire.History)
                {
                    host.World.Results.Add(frame);
                    gunSoulCompletedSequence = Math.Max(gunSoulCompletedSequence, frame.sequence);
                }
            }
            host.FinishReplay();
        }

        // Native hooks can run outside a multiplayer session. Re-read after native creation
        // because it may synchronously invoke other hooks before the object is captured.
        private static GunSoulResetPlan RunningPlan(GunSoulResetHost host)
        {
            GunSoulResetOwnershipService service = host.Service;
            GunSoulResetPlan plan = service == null ? null : service.gunSoulReset;
            return plan != null && plan.running ? plan : null;
        }

        internal static bool GunSoulRoomShouldReset(GunSoulResetHost host, RoomHandler room)
        {
            GunSoulResetPlan plan = RunningPlan(host);
            if (plan != null && host.IsClient)
            {
                GunSoulResetWire.Step step = plan.steps[plan.stepCursor++];
                GunSoulResetHost.SetReward(room, step.rewarded);
                return step.reset;
            }
            bool rewarded = GunSoulResetHost.RoomReward(room);
            bool reset = GameManager.Instance.PrimaryPlayer.CurrentRoom != room
                && (room.visibility != RoomHandler.VisibilityStatus.OBSCURED
                    || (RunningPlan(host) != null && host.Visited(room)))
                && !(room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS && rewarded);
            plan = RunningPlan(host);
            if (plan != null)
            {
                plan.steps.Add(new GunSoulResetWire.Step { x = (short)room.area.basePosition.x,
                    y = (short)room.area.basePosition.y, reset = reset, rewarded = rewarded });
                if (reset) host.RetireRoomEnemies(room);
            }
            return reset;
        }

        internal static void GunSoulResetRooms(GunSoulResetHost host, RoomHandler room)
        {
            GunSoulResetPlan plan = RunningPlan(host);
            if (plan == null || !host.IsClient) { room.ResetPredefinedRoomLikeDarkSouls(); return; }
            if (plan.roomsApplied) return;
            plan.roomsApplied = true;
            bool previous = host.BeginRoomApply();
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
            finally { host.RestoreRoomApply(previous); }
        }

        internal static GameObject GunSoulResetPlaceable(GunSoulResetHost host, DungeonPlaceable placeable, RoomHandler room,
            IntVector2 location, bool onlyActors, bool deferConfiguration)
        {
            if (RunningPlan(host) != null && host.IsClient) return null;
            int variant;
            GameObject result = placeable.InstantiateObject(room, location, out variant, -1, onlyActors, deferConfiguration);
            GunSoulResetPlan plan = RunningPlan(host);
            if (plan != null
                && result != null && result.GetComponent<AIActor>() == null)
                plan.capturedObjects[result] = new GunSoulResetWire.Step { kind = 3, spawnKind = 1,
                    x = (short)room.area.basePosition.x, y = (short)room.area.basePosition.y,
                    variant = (short)variant, locationX = (short)location.x, locationY = (short)location.y };
            return result;
        }

        internal static GameObject GunSoulResetActors(GunSoulResetHost host, DungeonPlaceableBehaviour prefab, RoomHandler room,
            IntVector2 location, bool deferConfiguration)
        {
            if (RunningPlan(host) != null && host.IsClient
                && prefab.GetComponent<AIActor>() != null) return null;
            GameObject result = prefab.InstantiateObjectOnlyActors(room, location, deferConfiguration);
            GunSoulResetPlan plan = RunningPlan(host);
            if (plan != null && !host.IsClient
                && result != null && result.GetComponent<AIActor>() == null)
                plan.capturedObjects[result] = new GunSoulResetWire.Step { kind = 3, spawnKind = 2,
                    x = (short)room.area.basePosition.x, y = (short)room.area.basePosition.y,
                    locationX = (short)location.x, locationY = (short)location.y };
            return result;
        }

        internal static GameObject GunSoulResetObjects(GunSoulResetHost host, DungeonPlaceableBehaviour prefab, RoomHandler room,
            IntVector2 location, bool deferConfiguration)
        {
            if (RunningPlan(host) != null && host.IsClient
                && prefab.GetComponent<AIActor>() != null) return null;
            GameObject result = prefab.InstantiateObject(room, location, deferConfiguration);
            GunSoulResetPlan plan = RunningPlan(host);
            if (plan != null && !host.IsClient
                && result != null && result.GetComponent<AIActor>() == null)
                plan.capturedObjects[result] = new GunSoulResetWire.Step { kind = 3, spawnKind = 3,
                    x = (short)room.area.basePosition.x, y = (short)room.area.basePosition.y,
                    locationX = (short)location.x, locationY = (short)location.y };
            return result;
        }

        internal static void GunSoulResetFields(GunSoulResetHost host, RoomHandler room, PrototypePlacedObjectData placed, GameObject result)
        {
            GunSoulResetWire.Step step;
            GunSoulResetPlan plan = RunningPlan(host);
            if (plan == null
                || !plan.capturedObjects.TryGetValue(result, out step)) return;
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
                host.TrackObject(step, result, room);
                plan.steps.Add(step);
                plan.capturedObjects.Remove(result);
                break;
            }
        }

        internal static bool GunSoulReplayPlacement(GunSoulResetHost host, RoomHandler room)
        {
            GunSoulResetPlan plan = RunningPlan(host);
            if (plan == null) return false;
            RuntimePrototypeRoomData prototype = room.area.runtimePrototypeData;
            if (!host.IsClient)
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
                    GunSoulResetHost.ObstacleReinitialized(body);
                }
                IPlayerInteractable[] interactables = result.GetInterfacesInChildren<IPlayerInteractable>();
                foreach (IPlayerInteractable interactable in interactables) room.RegisterInteractable(interactable);
                room.HandleFields(placed, result);
                result.transform.parent = room.hierarchyParent;
                host.TrackObject(step, result, room);
                Dictionary<int, RoomEventTriggerArea> triggers = GunSoulResetHost.Triggers(room);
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
            List<PrototypeRoomObjectLayer> reinforcements = GunSoulResetHost.Reinforcements(room);
            if (reinforcements != null) reinforcements.Clear();
            return true;
        }

        internal static RoomHandler GunSoulResetTarget(GunSoulResetHost host, DungeonData data)
        {
            GunSoulResetPlan plan = RunningPlan(host);
            if (plan == null) return data.Entrance;
            if (!host.IsClient)
                plan.target = host.BonfireRoom ?? data.Entrance;
            return plan.target;
        }

        internal static IntVector2 GunSoulResetCell(GunSoulResetHost host, RoomHandler room, int width, int height)
        {
            GunSoulResetPlan plan = RunningPlan(host);
            if (plan == null)
                return room.GetCenteredVisibleClearSpot(width, height);
            GunSoulResetWire.Frame frame = plan.frame;
            if (!host.IsClient)
            {
                IntVector2 cell = room.GetCenteredVisibleClearSpot(width, height);
                frame.targetX = (short)room.area.basePosition.x;
                frame.targetY = (short)room.area.basePosition.y;
                frame.cellX = (short)cell.x;
                frame.cellY = (short)cell.y;
            }
            return new IntVector2(frame.cellX, frame.cellY);
        }

        internal static void GunSoulResetFade(GunSoulResetHost host, Pixelator pixelator, float duration, bool reverse, float hold)
        {
            GunSoulResetPlan plan = RunningPlan(host);
            if (plan != null && reverse)
            {
                plan.fadeDuration = duration;
                plan.fadeHold = hold;
            }
            else pixelator.FadeToBlack(duration, reverse, hold);
        }

        // Drill replay is cumulative. Require the prefix through the last room/shape
        // change, not any chest, player or camera traffic that happens to follow it.
        private void CaptureGunSoulTopology(GunSoulResetHost host, GunSoulResetPlan plan)
        {
            while (plan.drillCursor < host.TopologyCount)
            {
                DrillRoomEvent entry = host.TopologyAt(plan.drillCursor++);
                if (entry.Operation == DrillRoomOperation.Duplicate || entry.Operation == DrillRoomOperation.Fallback
                    || entry.Operation == DrillRoomOperation.CreepyEye || entry.Operation == DrillRoomOperation.Expand
                    || entry.Operation == DrillRoomOperation.Shrink)
                    plan.frame.topologyCut = entry.Sequence;
            }
        }
    }
}
