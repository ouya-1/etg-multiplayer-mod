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
        private bool localGunSoulWaiting { get { return localRecoveryVitals.GunSoulWaiting; } }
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
                if (!plugin.IsClient) { plugin.gunSoulBonfireHandle.Remember(room); return; }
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
        private readonly EtgMultiplayer.GunSoulResetOwnershipService gunSoulResetOwnership = new EtgMultiplayer.GunSoulResetOwnershipService();
        private uint gunSoulSequence { get { return gunSoulResetOwnership.Sequence; } }
        private uint gunSoulCompletedSequence { get { return gunSoulResetOwnership.CompletedSequence; } }
        private EtgMultiplayer.GunSoulResetReadView gunSoulReset { get { return gunSoulResetOwnership.View; } }
        private readonly GunSoulBonfireHandleCore gunSoulBonfireHandle = new GunSoulBonfireHandleCore();

        private sealed class GunSoulBonfireHandleCore
        {
            private RoomHandler networkGunSoulBonfire;
            internal RoomHandler Current { get { return networkGunSoulBonfire; } }
            internal void Remember(RoomHandler room) { networkGunSoulBonfire = room; }
            internal void Clear() { networkGunSoulBonfire = null; }
        }

        private readonly HashSet<RoomHandler> gunSoulVisitedRooms = new HashSet<RoomHandler>();
        private readonly Dictionary<int, uint> gunSoulBonfireReceipts = new Dictionary<int, uint>();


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
            if (!plugin.localRecoveryVitals.TryBeginGunSoulWait()) return false;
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
            return gunSoulResetOwnership.TryBeginGunSoulReset(new EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetHost(this));
        }





        private void TickGunSoulReset()
        {
            gunSoulResetOwnership.TickGunSoulReset(new EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetHost(this));
        }

        private void HandleGunSoulReset(byte[] packet)
        {
            gunSoulResetOwnership.HandleGunSoulReset(new EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetHost(this), packet);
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
            gunSoulResetOwnership.HandleGunSoulAck(new EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetHost(this), packet, slot);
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
                gunSoulBonfireHandle.Remember(room);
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
            gunSoulResetOwnership.ClearGunSoulReset(new EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetHost(this));
        }

        public static bool GunSoulDungeonResetPrefix()
        {
            return Instance == null || Instance.cookieRevivingPlayer == null
                || (Instance.gunSoulReset == null && !Instance.gunSoulWorldRecovering);
        }

        // Keep the transpiler call targets in GunSoulWorld unchanged. Resolve the
        // current game only at that static boundary; recovery iterators carry their own host.
        private static class GunSoulResetOwnershipCore
        {
            private static GunSoulResetHost Current { get { return new EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetHost(Instance); } }

            internal static bool GunSoulRoomShouldReset(RoomHandler room)
            {
                return EtgMultiplayer.GunSoulResetOwnershipService.GunSoulRoomShouldReset(Current, room);
            }

            internal static void GunSoulResetRooms(RoomHandler room)
            {
                EtgMultiplayer.GunSoulResetOwnershipService.GunSoulResetRooms(Current, room);
            }

            internal static GameObject GunSoulResetPlaceable(DungeonPlaceable placeable, RoomHandler room, IntVector2 location, bool onlyActors, bool deferConfiguration)
            {
                return EtgMultiplayer.GunSoulResetOwnershipService.GunSoulResetPlaceable(Current, placeable, room, location, onlyActors, deferConfiguration);
            }

            internal static GameObject GunSoulResetActors(DungeonPlaceableBehaviour prefab, RoomHandler room, IntVector2 location, bool deferConfiguration)
            {
                return EtgMultiplayer.GunSoulResetOwnershipService.GunSoulResetActors(Current, prefab, room, location, deferConfiguration);
            }

            internal static GameObject GunSoulResetObjects(DungeonPlaceableBehaviour prefab, RoomHandler room, IntVector2 location, bool deferConfiguration)
            {
                return EtgMultiplayer.GunSoulResetOwnershipService.GunSoulResetObjects(Current, prefab, room, location, deferConfiguration);
            }

            internal static void GunSoulResetFields(RoomHandler room, PrototypePlacedObjectData placed, GameObject result)
            {
                room.HandleFields(placed, result);
                EtgMultiplayer.GunSoulResetOwnershipService.GunSoulResetFields(Current, room, placed, result);
            }

            internal static bool GunSoulReplayPlacement(RoomHandler room)
            {
                return EtgMultiplayer.GunSoulResetOwnershipService.GunSoulReplayPlacement(Current, room);
            }

            internal static RoomHandler GunSoulResetTarget(DungeonData data)
            {
                return EtgMultiplayer.GunSoulResetOwnershipService.GunSoulResetTarget(Current, data);
            }

            internal static IntVector2 GunSoulResetCell(RoomHandler room, int width, int height)
            {
                return EtgMultiplayer.GunSoulResetOwnershipService.GunSoulResetCell(Current, room, width, height);
            }

            internal static void GunSoulResetFade(Pixelator pixelator, float duration, bool reverse, float hold)
            {
                EtgMultiplayer.GunSoulResetOwnershipService.GunSoulResetFade(Current, pixelator, duration, reverse, hold);
            }
        }

        // Value-type port to this plugin's existing private game/session operations.
        internal struct GunSoulResetHost
        {
            private readonly EtgMultiplayerPlugin owner;
            internal GunSoulResetHost(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal EtgMultiplayer.GunSoulResetOwnershipService Service { get { return owner == null ? null : owner.gunSoulResetOwnership; } }
            internal GunSoulWorldRecoveryPort World { get { return new EtgMultiplayer.EtgMultiplayerPlugin.GunSoulWorldRecoveryPort(owner); } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal byte Slot { get { return owner.mySlot; } }
            internal int LocalSlot { get { return owner.IsClient ? owner.mySlot : 0; } }
            internal Guid ParticipantId { get { return owner.participantId; } }
            internal bool BonfirePending { get { return owner.bonfireRecovery.HasPending; } }
            internal int CursedMaximum { get { return owner.localGunSoulCursedMaximum; } }
            internal RoomHandler BonfireRoom { get { return owner.gunSoulBonfireHandle.Current; } }
            internal bool ClientRecoveryRequired { get { return owner.clientRecoveryRequired; } }
            internal bool HostResumeRequired { get { return owner.clientHostResumeRequired; } }
            internal bool Recovering { get { return owner.gunSoulWorldRecovering; } }
            internal bool OnlineResultApplied { get { return owner.gunSoulOnlineReceipt.ResultApplied; } }
            internal int TopologyCount { get { return owner.drillRoomHistory.Count; } }
            internal DrillRoomEvent TopologyAt(int index) { return owner.drillRoomHistory[index]; }

            internal bool TryGetMember(int slot, out Peer peer)
            {
                peer = null;
                if (!owner.CoopSlotConnected(slot)) return false;
                if (slot != 0) peer = owner.FindPeerBySlot(slot);
                return peer == null || !owner.DrillRoomRecoveryActive(peer);
            }

            internal bool IsDown(int slot) { return owner.IsCoopDown(slot); }
            internal bool WaitingForReset(int slot)
            {
                PlayerVitals vitals;
                return slot == 0 ? owner.localGunSoulWaiting
                    : owner.playerVitals.TryGetValue(slot, out vitals) && (vitals.flags & 32) != 0;
            }
            internal Guid ParticipantForSlot(int slot) { return owner.ParticipantForSlot(slot); }
            internal int Deaths(int slot) { return owner.GetCoopLife(slot).deaths; }
            internal void ResetMapTeleportPending() { owner.ResetMapTeleportPending(); }

            internal void RestorePlayerForReset(PlayerController player)
            {
                owner.RecoverCoopPitFall(player);
                owner.RestoreCoopStatusLayer(player);
            }
            internal void ClearRecoveryRevival() { owner.ClearGunSoulRecoveryRevival(); }
            internal void BeginSelectedRevival(PlayerController player, int deaths, uint sequence)
            {
                owner.BeginGunSoulRecoveryRevival(player, GameManager.Instance.Dungeon.data,
                    deaths, owner.myFloor, owner.sessionEpoch, sequence);
            }
            internal void ContinueSelectedReset(PlayerController player) { owner.ContinueGunSoulNativeReset(player, null, selectedReset: true); }

            internal void CommitSelectedRevival(byte selected)
            {
                PlayerVitals vitals;
                if (selected != 0 && owner.playerVitals.TryGetValue(selected, out vitals))
                    vitals.flags = (byte)(vitals.flags & ~32);
                if (owner.CoopSlotConnected(selected))
                    owner.CommitCoopRevival(selected, owner.GetCoopLife(selected).deaths, -1, owner.hostFloorCounter);
            }

            internal bool TryRestorePlayer()
            {
                owner.localRecoveryVitals.ClearGunSoulWait();
                owner.RestoreCoopPlayer(false);
                return !owner.localDowned;
            }
            internal void CommitPersonalRevival(uint sequence)
            {
                owner.gunSoulWorldProgress.CommitPersonalRevival(sequence);
                owner.BeginLocalRecovery();
            }
            internal void DownLocalPlayer() { owner.ApplyCoopDowningNative(GameManager.Instance.PrimaryPlayer, null); }

            internal void TickRecoveryAndBonfire()
            {
                owner.gunSoulWorldProgress.ResumePendingLive(owner);
                owner.TickGunSoulOnlineRecovery();
                owner.bonfireRecovery.ResendIfDue(owner);
            }

            internal bool BeginWorldRecovery(uint completedSequence)
            {
                if (!owner.gunSoulWorldProgress.BeginClientRecovery(owner.IsClient)) return false;
                owner.gunSoulWorldState.gunSoulWorldEnd = null;
                owner.gunSoulWorldState.gunSoulWorldRequestAt = 0f;
                owner.gunSoulOnlineReceipt.BeginRecovery(completedSequence);
                owner.gunSoulWorldState.gunSoulOnlineRevival = null;
                owner.ResetMapTeleportPending();
                owner.ProtectForRecovery();
                return true;
            }

            internal void AcceptRecoveryReceipt()
            {
                owner.CompleteGunSoulWorldRecovery();
                owner.ReleaseRecoveryProtection();
                owner.MarkClientRecoveryDirty();
                owner.clientRecoveryProgress.RequestPersistence();
            }

            internal void ClearWorldRecovery() { owner.ClearGunSoulWorldRecovery(); }
            internal void ClearPlayerAndBonfire()
            {
                owner.localRecoveryVitals.ClearGunSoulWait();
                owner.bonfireRecovery.ForgetObservation();
                owner.gunSoulBonfireHandle.Clear();
                owner.bonfireRecovery.DiscardNotification();
                owner.gunSoulBonfireReceipts.Clear();
                owner.gunSoulVisitedRooms.Clear();
                owner.bonfireRecovery.ResetSequence();
            }

            internal void RecordAppliedHistory(uint history)
            {
                owner.gunSoulWorldProgress.RecordAppliedHistory(history);
                owner.gunSoulWorldState.gunSoulWorldPending.Remove(history);
            }
            internal void FinishReplay()
            {
                owner.gunSoulWorldProgress.FinishReplay();
                owner.gunSoulWorldState.gunSoulWorldRequestAt = 0f;
            }
            internal void MarkPlanApplied(uint sequence) { owner.gunSoulWorldAppliedPlans.Add(sequence); }
            internal void CaptureRetirements() { owner.CaptureGunSoulWorldRetirements(); }
            internal void ReceiveWorldFrame(GunSoulResetWire.Frame frame) { owner.ReceiveGunSoulWorldFrame(frame); }
            internal bool LivePlayerReady() { return owner.GunSoulLivePlayerReady(); }
            internal void AcknowledgeBonfire(uint sequence) { owner.bonfireRecovery.Acknowledge(sequence); }
            internal void Ack(uint sequence, byte phase) { owner.SendGunSoulAck(sequence, phase); }
            internal void Broadcast(byte[] packet) { owner.BroadcastWorldPacket(packet); }
            internal void Send(byte[] packet, PeerHandle target) { owner.SendWorldPacket(packet, target); }
            internal void BroadcastCoopLife() { owner.BroadcastCoopLife(); }

            internal Peer BoundPeer(int slot)
            {
                Peer peer = owner.FindPeerBySlot(slot);
                return peer != null && owner.currentEnvelopeBinding == peer.originBinding ? peer : null;
            }
            internal bool PeerReady(Peer peer) { return owner.GunSoulPeerWorldRecoveryReady(peer); }
            internal void BeginDrillReplay(Peer peer) { owner.BeginDrillRoomReplay(peer); }
            internal void BeginDrillRecovery(Peer peer) { owner.BeginDrillRoomRecovery(peer); }

            internal bool BeginRoomApply() { return owner.networkRoomLedger.BeginApply(); }
            internal void RestoreRoomApply(bool previous) { owner.networkRoomLedger.RestoreApply(previous); }
            internal bool Visited(RoomHandler room) { return owner.gunSoulVisitedRooms.Contains(room); }
            internal static bool RoomReward(RoomHandler room) { return (bool)GunSoulRoomReward.GetValue(room); }
            internal static void SetReward(RoomHandler room, bool rewarded) { GunSoulRoomReward.SetValue(room, rewarded); }
            internal static void ObstacleReinitialized(SpeculativeRigidbody body) { OnGunSoulWorldObstacleReinitialized(body); }
            internal static Dictionary<int, RoomEventTriggerArea> Triggers(RoomHandler room)
            {
                return (System.Collections.Generic.Dictionary<int, RoomEventTriggerArea>)GunSoulTriggerMap.GetValue(room);
            }
            internal static List<PrototypeRoomObjectLayer> Reinforcements(RoomHandler room)
            {
                return (System.Collections.Generic.List<PrototypeRoomObjectLayer>)GunSoulReinforcements.GetValue(room);
            }
            internal void RetireRoomEnemies(RoomHandler room)
            {
                var actors = (System.Collections.Generic.List<AIActor>)GunSoulActiveEnemies.GetValue(room);
                if (actors != null)
                    foreach (var enemy in owner.enemyStates)
                        if (actors.Contains(enemy.Value.actor)) owner.silentRetiredEnemyIds.Add(enemy.Key);
            }
            internal void TrackObject(GunSoulResetWire.Step step, GameObject value, RoomHandler room)
            {
                if (!owner.IsClient) step.objectId = ++owner.gunSoulWorldState.gunSoulWorldObjectSequence;
                owner.gunSoulWorldState.gunSoulWorldObjects[step.objectId] = new EtgMultiplayer.EtgMultiplayerPlugin.GunSoulWorldObject {
                    value = value, room = room, active = value.activeSelf };
            }
        }
    }
}
