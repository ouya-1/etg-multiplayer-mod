using System;
using System.Runtime.InteropServices;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct GunSoulResetBytes
        {
            [FieldOffset(0)] public uint Word;
            [FieldOffset(0)] public short Half;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Put16(byte[] packet, int at)
            {
                packet[at] = b0;
                packet[at + 1] = b1;
            }

            public void Put32(byte[] packet, int at)
            {
                packet[at] = b0;
                packet[at + 1] = b1;
                packet[at + 2] = b2;
                packet[at + 3] = b3;
            }
        }

        private static readonly FieldInfo GunSoulRoomReward = AccessTools.Field(typeof(RoomHandler), "m_hasGivenReward");
        private bool localGunSoulWaiting;
        private sealed class GunSoulBonfireRecoveryCore
        {
            private int localGunSoulCursedMaximum;
            private uint localBonfireSequence;
            private byte[] pendingGunSoulBonfire;
            private float gunSoulBonfireSendAt;
            private GameObject observedGunSoulBonfire;

            public int CursedMaximum { get { return localGunSoulCursedMaximum; } }
            public uint Sequence { get { return localBonfireSequence; } }
            public bool HasPending { get { return pendingGunSoulBonfire != null; } }

            public void RememberCursedMaximum(int maximum) { localGunSoulCursedMaximum = maximum; }

            public void ObserveActivation(EtgMultiplayerPlugin plugin, GameObject fire)
            {
                if (observedGunSoulBonfire == fire) return;
                observedGunSoulBonfire = fire;
                RoomHandler room = fire.transform.position.GetAbsoluteRoom();
                if (!plugin.IsClient) { plugin.networkGunSoulBonfire = room; return; }
                ++localBonfireSequence;
                QueueNotification(room.area.basePosition);
            }

            public void RestoreObservation(GameObject fire)
            {
                ExtraLifeItem.LastActivatedBonfire = observedGunSoulBonfire = fire;
            }

            private void QueueNotification(IntVector2 room)
            {
                byte[] packet = new byte[16];
                new GunSoulResetBytes { Word = Magic }.Put32(packet, 0);
                packet[4] = GunSoulResetWire.BonfireMessage;
                packet[7] = ProtocolRevision;
                new GunSoulResetBytes { Word = localBonfireSequence }.Put32(packet, 8);
                new GunSoulResetBytes { Half = (short)room.x }.Put16(packet, 12);
                new GunSoulResetBytes { Half = (short)room.y }.Put16(packet, 14);
                pendingGunSoulBonfire = packet;
                gunSoulBonfireSendAt = 0f;
            }

            public void CapturePendingRoom(GunSoulRecovery saved)
            {
                if (pendingGunSoulBonfire != null)
                    saved.pendingBonfireRoom = new IntVector2(BitConverter.ToInt16(pendingGunSoulBonfire, 12),
                        BitConverter.ToInt16(pendingGunSoulBonfire, 14));
            }

            public void RestoreNotification(GunSoulRecovery saved)
            {
                if (unchecked((int)(saved.bonfireSequence - localBonfireSequence)) < 0) return;
                localBonfireSequence = saved.bonfireSequence;
                pendingGunSoulBonfire = null;
                if (saved.bonfirePending) QueueNotification(saved.pendingBonfireRoom);
            }

            public void ResendIfDue(EtgMultiplayerPlugin plugin)
            {
                if (pendingGunSoulBonfire != null && Time.unscaledTime >= gunSoulBonfireSendAt)
                {
                    plugin.SendWorldPacket(pendingGunSoulBonfire, plugin.manualPeer);
                    gunSoulBonfireSendAt = Time.unscaledTime + 0.15f;
                }
            }

            public void Acknowledge(uint sequence)
            {
                if (sequence == localBonfireSequence) pendingGunSoulBonfire = null;
            }

            public void ForgetObservation() { observedGunSoulBonfire = null; }
            public void DiscardNotification() { pendingGunSoulBonfire = null; }
            public void ResetSequence() { localBonfireSequence = 0; }
        }

        private readonly GunSoulBonfireRecoveryCore bonfireRecovery = new GunSoulBonfireRecoveryCore();
        private int localGunSoulCursedMaximum { get { return bonfireRecovery.CursedMaximum; } }
        private uint gunSoulSequence, gunSoulCompletedSequence;
        private RoomHandler networkGunSoulBonfire;
        private float gunSoulSendAt;
        private readonly HashSet<RoomHandler> gunSoulVisitedRooms = new HashSet<RoomHandler>();
        private readonly Dictionary<int, uint> gunSoulBonfireReceipts = new Dictionary<int, uint>();
        private GunSoulResetPlan gunSoulReset;
        private IEnumerator gunSoulRoutine;

        private sealed class GunSoulResetPlan
        {
            public GunSoulResetWire.Frame frame;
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

        private void InstallGunSoulResetHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "TriggerDarkSoulsReset"),
                prefix: new HarmonyMethod(hooks, "NetworkGunSoulDeathPrefix"));
            harmony.Patch(AccessTools.Method(typeof(Dungeon), "DarkSoulsReset"),
                prefix: new HarmonyMethod(hooks, "GunSoulDungeonResetPrefix"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(Dungeon), "HandleDarkSoulsReset_CR")),
                transpiler: new HarmonyMethod(hooks, "GunSoulWorldTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(RoomHandler), "ResetPredefinedRoomLikeDarkSouls"),
                transpiler: new HarmonyMethod(hooks, "GunSoulRoomTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(ExtraLifeItem), "Update"),
                postfix: new HarmonyMethod(hooks, "GunSoulBonfirePostfix"));
        }

        public static bool NetworkGunSoulDeathPrefix(PlayerController __instance, bool dropItems, int cursedHealthMaximum)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || GameManager.Instance.PrimaryPlayer != __instance) return true;
            if (plugin.localGunSoulWaiting) return false;
            plugin.localGunSoulWaiting = true;
            plugin.bonfireRecovery.RememberCursedMaximum(cursedHealthMaximum);
            __instance.IsOnFire = false;
            __instance.CurrentFireMeterValue = __instance.CurrentPoisonMeterValue = 0f;
            __instance.CurrentCurseMeterValue = __instance.CurrentDrainMeterValue = 0f;
            GameManager manager = GameManager.Instance;
            bool? namedStop = null;
            if (plugin.IsClient)
                foreach (DrillTransitionContext room in plugin.drillClientRooms.Values)
                    namedStop = StopClientDrillLoop(room, manager, namedStop);
            if (!namedStop.HasValue)
                AkSoundEngine.PostEvent("Stop_OBJ_paydaydrill_loop_01", manager.gameObject);
            if (dropItems) { __instance.DropPileOfSouls(); __instance.HandleDarkSoulsHollowTransition(); }
            return false;
        }

        private bool TryBeginGunSoulReset()
        {
            if (gunSoulReset != null) return true;
            int selected = -1;
            byte members = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!CoopSlotConnected(slot)) continue;
                Peer peer = slot == 0 ? null : FindPeerBySlot(slot);
                if (peer != null && DrillRoomRecoveryActive(peer)) continue;
                members |= (byte)(1 << slot);
                if (!IsCoopDown(slot)) return false;
                PlayerVitals vitals;
                bool waiting = slot == 0 ? localGunSoulWaiting
                    : playerVitals.TryGetValue(slot, out vitals) && (vitals.flags & 32) != 0;
                if (waiting && selected < 0) selected = slot;
            }
            if (selected < 0) return false;
            gunSoulReset = new GunSoulResetPlan { frame = new GunSoulResetWire.Frame {
                sequence = ++gunSoulSequence, phase = 1, selected = (byte)selected, members = members,
                participant = ParticipantForSlot(selected), deaths = GetCoopLife(selected).deaths } };
            GameManager.Instance.PauseRaw(true);
            PrepareGunSoulPlayer();
            if (!bonfireRecovery.HasPending) gunSoulReset.localReady = true;
            gunSoulSendAt = 0f;
            return true;
        }

        private void PrepareGunSoulPlayer()
        {
            ResetMapTeleportPending();
            GunSoulResetPlan plan = gunSoulReset;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (plan.frame.selected == (IsClient ? mySlot : 0))
            {
                RecoverCoopPitFall(player);
                RestoreCoopStatusLayer(player);
                if (IsClient)
                {
                    ClearGunSoulRecoveryRevival();
                    gunSoulRecoveryRevival = new GunSoulRecoveryRevival {
                        player = player, data = GameManager.Instance.Dungeon.data,
                        deaths = plan.frame.deaths, floor = myFloor, epoch = sessionEpoch,
                        sequence = plan.frame.sequence };
                }
                PlayerController previousPlayer = cookieRevivingPlayer;
                GunSoulRecoveryRevival previousRevival = startingGunSoulRecoveryRevival;
                cookieRevivingPlayer = player;
                startingGunSoulRecoveryRevival = IsClient ? gunSoulRecoveryRevival : null;
                try { AccessTools.Method(typeof(PlayerController), "ContinueDarkSoulResetCoop").Invoke(player, null); }
                finally
                {
                    cookieRevivingPlayer = previousPlayer;
                    startingGunSoulRecoveryRevival = previousRevival;
                }
                player.CurrentInputState = PlayerInputState.NoInput;
            }
            plan.localReady = !bonfireRecovery.HasPending;
            plan.receipts[IsClient ? mySlot : 0] = 1;
            gunSoulRoutine = null;
        }

        private IEnumerator RunGunSoulWorld()
        {
            GunSoulResetPlan plan = gunSoulReset;
            plan.worldStarted = true;
            plan.running = true;
            ResetMapTeleportPending();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            bool selected = plan.frame.selected == (IsClient ? mySlot : 0);
            IEnumerator native = (IEnumerator)AccessTools.Method(typeof(Dungeon), "HandleDarkSoulsReset_CR")
                .Invoke(GameManager.Instance.Dungeon, new object[] { player, false, selected ? localGunSoulCursedMaximum : 0 });
            try { while (native.MoveNext()) yield return native.Current; }
            finally { ((IDisposable)native).Dispose(); plan.running = false; }
            GameManager.Instance.PreventPausing = true;
            plan.localDone = true;
            gunSoulWorldAppliedPlans.Add(plan.frame.sequence);
            if (!IsClient)
            {
                CaptureGunSoulTopology(plan);
                plan.frame.phase = 2;
            }
            plan.receipts[IsClient ? mySlot : 0] = 2;
            gunSoulRoutine = null;
            gunSoulSendAt = 0f;
        }

        private void TickGunSoulReset()
        {
            if (!IsClient) CaptureGunSoulWorldRetirements();
            if (IsClient && clientRecoveryRequired && !clientHostResumeRequired) BeginGunSoulWorldRecovery();
            if (IsClient && !gunSoulWorldRecovering && gunSoulWorldPendingLive != null && GunSoulLivePlayerReady())
            {
                GunSoulWorldTransfer pending = gunSoulWorldPendingLive;
                if (pending.frame.phase == 1)
                {
                    gunSoulWorldPendingLive = null;
                    HandleGunSoulResetFrame(pending.frame);
                }
                else BeginGunSoulWorldRecovery();
            }
            TickGunSoulOnlineRecovery();
            bonfireRecovery.ResendIfDue(this);
            GunSoulResetPlan plan = gunSoulReset;
            if (plan == null) return;
            if (IsClient && !bonfireRecovery.HasPending) plan.localReady = true;
            if (!IsClient)
            {
                if (plan.frame.phase == 3 && !plan.released)
                {
                    plan.released = FinishGunSoulReset();
                    if (plan.released) plan.receipts[0] = 3;
                }
                if (plan.frame.phase == 1) CaptureGunSoulTopology(plan);
                plan.waitingForTopology = false;
                bool complete = true;
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    if ((plan.frame.members & (1 << slot)) == 0 || !CoopSlotConnected(slot)) continue;
                    Peer peer = slot == 0 ? null : FindPeerBySlot(slot);
                    if (peer != null && DrillRoomRecoveryActive(peer)) continue;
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
                    gunSoulRoutine = RunGunSoulWorld();
                    StartCoroutine(gunSoulRoutine);
                }
                else if (complete && plan.frame.phase == 2)
                {
                    plan.frame.phase = 3;
                    PlayerVitals selectedVitals;
                    if (plan.frame.selected != 0 && playerVitals.TryGetValue(plan.frame.selected, out selectedVitals))
                        selectedVitals.flags = (byte)(selectedVitals.flags & ~32);
                    if (CoopSlotConnected(plan.frame.selected))
                        CommitCoopRevival(plan.frame.selected, GetCoopLife(plan.frame.selected).deaths, -1, hostFloorCounter);
                    RememberGunSoulWorldPlan(plan);
                    plan.released = FinishGunSoulReset();
                    if (plan.released) plan.receipts[0] = 3;
                    foreach (byte[] packet in plan.worldPackets) BroadcastWorldPacket(packet);
                    plan.worldPackets.Clear();
                    gunSoulSendAt = 0f;
                }
                else if (complete && plan.frame.phase == 3)
                {
                    gunSoulCompletedSequence = plan.frame.sequence;
                    gunSoulReset = null;
                    GameManager.Instance.ForceUnpause();
                    GameManager.Instance.PreventPausing = false;
                    BroadcastCoopLife();
                    return;
                }
            }
            if (IsClient && drillRoomAppliedSequence < plan.frame.topologyCut) return;
            if (Time.unscaledTime < gunSoulSendAt) return;
            gunSoulSendAt = Time.unscaledTime + 0.15f;
            if (IsClient)
            {
                byte reached = plan.released ? (byte)3 : plan.localDone ? (byte)2 : plan.localReady ? (byte)1 : (byte)0;
                if (reached != 0 && !bonfireRecovery.HasPending) SendGunSoulAck(plan.frame.sequence, reached);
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
                BroadcastWorldPacket(GunSoulResetWire.Encode(frame, ProtocolRevision));
            }
        }

        private void HandleGunSoulReset(byte[] packet)
        {
            GunSoulResetWire.Frame frame;
            if (!GunSoulResetWire.TryRead(packet, ProtocolRevision, out frame)) return;
            if (frame.mode != GunSoulResetWire.Live)
            {
                if (gunSoulWorldRecovering) ReceiveGunSoulWorldFrame(frame);
                return;
            }
            if (clientRecoveryRequired && !clientHostResumeRequired) BeginGunSoulWorldRecovery();
            if (!clientHostResumeRequired && gunSoulReset == null && frame.phase > 1
                && frame.sequence > gunSoulCompletedSequence)
                BeginGunSoulWorldRecovery();
            if (!clientHostResumeRequired && gunSoulReset != null && frame.phase == 3
                && frame.sequence == gunSoulReset.frame.sequence && !gunSoulReset.localDone && !gunSoulReset.running)
                BeginGunSoulWorldRecovery();
            if (gunSoulWorldRecovering || !GunSoulLivePlayerReady())
            {
                ReceiveGunSoulWorldFrame(frame);
                return;
            }
            HandleGunSoulResetFrame(frame);
        }

        private void HandleGunSoulResetFrame(GunSoulResetWire.Frame frame)
        {
            if ((frame.members & (1 << mySlot)) == 0) return;
            if (frame.sequence == gunSoulCompletedSequence) { SendGunSoulAck(frame.sequence, 3); return; }
            if (unchecked((int)(frame.sequence - gunSoulCompletedSequence)) < 0) return;
            if (gunSoulReset == null)
            {
                if (frame.phase != 1) return;
                gunSoulReset = new GunSoulResetPlan { frame = frame };
                GameManager.Instance.PauseRaw(true);
                PrepareGunSoulPlayer();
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
                if (drillRoomAppliedSequence < plan.frame.topologyCut || frame.topologyCut < plan.frame.topologyCut) return;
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
                gunSoulRoutine = RunGunSoulWorld();
                StartCoroutine(gunSoulRoutine);
            }
            else if (frame.phase == 3 && plan.localDone)
            {
                plan.frame.phase = 3;
                if (!plan.released && !FinishGunSoulReset()) return;
                plan.released = true;
                gunSoulCompletedSequence = frame.sequence;
                GameManager.Instance.ForceUnpause();
                GameManager.Instance.PreventPausing = false;
                gunSoulReset = null;
                SendGunSoulAck(frame.sequence, 3);
            }
        }

        private void SendGunSoulAck(uint sequence, byte phase)
        {
            byte[] packet = new byte[12];
            new GunSoulResetBytes { Word = unchecked((uint)(Magic)) }.Put32(packet, 0);
            packet[4] = GunSoulResetWire.AckMessage;
            packet[5] = phase;
            packet[7] = ProtocolRevision;
            new GunSoulResetBytes { Word = sequence }.Put32(packet, 8);
            SendWorldPacket(packet, manualPeer);
        }

        private void HandleGunSoulAck(byte[] packet, int slot)
        {
            if ((packet[6] & 128) != 0)
            {
                if (!IsClient && packet[5] <= 3) HandleGunSoulWorldRequest(packet, slot);
                else if (IsClient && packet[5] == 3 && gunSoulWorldOnlineResultApplied && gunSoulWorldRecoveryReady
                    && !clientRecoveryRequired && !clientHostResumeRequired
                    && BitConverter.ToUInt32(packet, 8) == gunSoulWorldHistoryApplied)
                {
                    CompleteGunSoulWorldRecovery();
                    ReleaseRecoveryProtection();
                    MarkClientRecoveryDirty();
                    clientRecoveryProgress.RequestPersistence();
                }
                return;
            }
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (packet[5] == 4)
            {
                bonfireRecovery.Acknowledge(sequence);
                return;
            }
            if (IsClient || gunSoulReset == null || sequence != gunSoulReset.frame.sequence
                || packet[5] > gunSoulReset.frame.phase || (gunSoulReset.frame.members & (1 << slot)) == 0) return;
            byte reached;
            gunSoulReset.receipts.TryGetValue(slot, out reached);
            gunSoulReset.receipts[slot] = Math.Max(reached, packet[5]);
        }

        private bool FinishGunSoulReset()
        {
            if (gunSoulReset.frame.selected == (IsClient ? mySlot : 0))
            {
                localGunSoulWaiting = false;
                RestoreCoopPlayer(false);
                if (localDowned) return false;
                gunSoulPersonalSequence = gunSoulReset.frame.sequence;
                BeginLocalRecovery();
            }
            else ApplyCoopDowningNative(GameManager.Instance.PrimaryPlayer, null);
            Pixelator.Instance.FadeToBlack(gunSoulReset.fadeDuration, true, gunSoulReset.fadeHold);
            return true;
        }

        public static void GunSoulBonfirePostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || ExtraLifeItem.LastActivatedBonfire == null) return;
            plugin.bonfireRecovery.ObserveActivation(plugin, ExtraLifeItem.LastActivatedBonfire);
        }

        private void HandleGunSoulBonfire(byte[] packet, int slot, PeerHandle peer)
        {
            uint sequence = BitConverter.ToUInt32(packet, 8), previous;
            IntVector2 origin = new IntVector2(BitConverter.ToInt16(packet, 12), BitConverter.ToInt16(packet, 14));
            RoomHandler room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(origin);
            if (sequence == 0 || room == null || room.area.basePosition != origin) return;
            gunSoulBonfireReceipts.TryGetValue(slot, out previous);
            if (unchecked((int)(sequence - previous)) > 0)
            {
                gunSoulBonfireReceipts[slot] = sequence;
                networkGunSoulBonfire = room;
            }
            byte[] ack = new byte[12];
            new GunSoulResetBytes { Word = unchecked((uint)(Magic)) }.Put32(ack, 0);
            ack[4] = GunSoulResetWire.AckMessage;
            ack[5] = 4;
            ack[7] = ProtocolRevision;
            new GunSoulResetBytes { Word = sequence }.Put32(ack, 8);
            SendWorldPacket(ack, peer);
        }

        private void ClearGunSoulReset()
        {
            ClearGunSoulWorldRecovery();
            if (gunSoulRoutine != null)
            {
                IEnumerator routine = gunSoulRoutine;
                gunSoulRoutine = null;
                StopCoroutine(routine);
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
            localGunSoulWaiting = false;
            bonfireRecovery.ForgetObservation();
            networkGunSoulBonfire = null;
            bonfireRecovery.DiscardNotification();
            gunSoulBonfireReceipts.Clear();
            gunSoulVisitedRooms.Clear();
            bonfireRecovery.ResetSequence();
            gunSoulCompletedSequence = gunSoulSequence = 0;
        }

        public static bool GunSoulDungeonResetPrefix()
        {
            return Instance == null || Instance.cookieRevivingPlayer == null
                || (Instance.gunSoulReset == null && !Instance.gunSoulWorldRecovering);
        }
    }
}
