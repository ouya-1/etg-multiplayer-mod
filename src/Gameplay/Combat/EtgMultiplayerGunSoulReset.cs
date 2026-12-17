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
        private uint gunSoulSequence;
        private readonly GunSoulBonfireHandleCore gunSoulBonfireHandle = new GunSoulBonfireHandleCore();

        private sealed class GunSoulBonfireHandleCore
        {
            private RoomHandler networkGunSoulBonfire;
            internal RoomHandler Current { get { return networkGunSoulBonfire; } }
            internal void Remember(RoomHandler room) { networkGunSoulBonfire = room; }
            internal void Clear() { networkGunSoulBonfire = null; }
        }

        private float gunSoulSendAt;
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
            return gunSoulResetOwnership.TryBeginGunSoulReset(this);
        }





        private void TickGunSoulReset()
        {
            gunSoulResetOwnership.TickGunSoulReset(this);
        }

        private void HandleGunSoulReset(byte[] packet)
        {
            gunSoulResetOwnership.HandleGunSoulReset(this, packet);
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
            gunSoulResetOwnership.HandleGunSoulAck(this, packet, slot);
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
            gunSoulResetOwnership.ClearGunSoulReset(this);
        }

        public static bool GunSoulDungeonResetPrefix()
        {
            return Instance == null || Instance.cookieRevivingPlayer == null
                || (Instance.gunSoulReset == null && !Instance.gunSoulWorldRecovering);
        }
    }
}
