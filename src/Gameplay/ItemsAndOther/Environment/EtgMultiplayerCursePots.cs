using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnvironmentCursePot = 13;
        private static readonly FieldInfo CursePotPlayersField = HarmonyLib.AccessTools.Field(
            typeof(CursePotController), "m_cursedPlayers");

        private sealed class CursePotState
        {
            public EnvironmentState wire;
            public byte occupiedSlots;
            public bool reported;
            public bool localActive;
            public float reportAt;
        }

        private readonly Dictionary<int, CursePotState> cursePotStates = new Dictionary<int, CursePotState>();
        private readonly Dictionary<Peer, TransactionLedger> cursePotReportLedgers = new Dictionary<Peer, TransactionLedger>();

        public static bool CursePotUpdatePrefix(CursePotController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.EnvironmentSceneReady()
                || __instance.minorBreakable.IsBroken) return true;
            int id = EnvironmentId(EnvironmentMinor, __instance.minorBreakable);
            CursePotState state;
            int localSlot = plugin.IsClient ? plugin.mySlot : 0;
            if (!plugin.cursePotStates.TryGetValue(id, out state)
                || (state.occupiedSlots & ~(1 << localSlot)) == 0
                || ((List<PlayerController>)CursePotPlayersField.GetValue(__instance)).Count != 0) return true;
            if (!__instance.spriteAnimator.IsPlaying(__instance.AnimToPlayWhenExcited))
                __instance.spriteAnimator.Play(__instance.AnimToPlayWhenExcited);
            return false;
        }

        public static void CursePotUpdatePostfix(CursePotController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.EnvironmentSceneReady()
                || __instance.minorBreakable.IsBroken) return;
            int id = EnvironmentId(EnvironmentMinor, __instance.minorBreakable);
            Vector2 position = __instance.minorBreakable.transform.position;
            bool active = ((List<PlayerController>)CursePotPlayersField.GetValue(__instance)).Count > 0;
            CursePotState state = plugin.GetCursePotState(id, position);
            if (!plugin.IsClient)
            {
                byte occupied = (byte)(active ? state.occupiedSlots | 1 : state.occupiedSlots & ~1);
                plugin.SetCursePotOccupancy(id, occupied, position);
                return;
            }
            if (!active && !state.localActive && (state.occupiedSlots & (1 << plugin.mySlot)) == 0) return;
            if (state.reported && state.localActive == active && Time.unscaledTime - state.reportAt < 0.75f) return;
            state.reported = true;
            state.localActive = active;
            state.reportAt = Time.unscaledTime;
            uint txn = plugin.NextEnvironmentRequestId();
            byte[] packet = plugin.BuildEnvironmentRequestPacket(id, EnvironmentCursePot, 0f, position, txn);
            packet[24] = EnvironmentTrapRequest;
            packet[EnvironmentFlipDirectionOffset] = (byte)(active ? 1 : 0);
            plugin.DispatchEnvironmentRequest(packet, id, txn);
        }

        private CursePotState GetCursePotState(int id, Vector2 position)
        {
            CursePotState state;
            if (!cursePotStates.TryGetValue(id, out state))
            {
                state = new CursePotState();
                state.wire = new EnvironmentState { id = id, kind = EnvironmentCursePot, position = position };
                cursePotStates[id] = state;
            }
            return state;
        }

        private void SetCursePotOccupancy(int id, byte occupied, Vector2 position)
        {
            CursePotState state = GetCursePotState(id, position);
            if (state.occupiedSlots == occupied) return;
            state.occupiedSlots = occupied;
            state.wire.position = position;
            state.wire.revision++;
            PublishEnvironmentState(state.wire, EnvironmentAlive, occupied);
        }

        private void HandleCursePotRequest(byte[] packet, Peer connection)
        {
            int id = BitConverter.ToInt32(packet, 8);
            uint txn = BitConverter.ToUInt32(packet, 12);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            byte active = packet[EnvironmentFlipDirectionOffset];
            if (id <= 0 || txn == 0 || packet[24] != EnvironmentTrapRequest || active > 1
                || !IsFinite(position.x) || !IsFinite(position.y)) return;
            if (EnvironmentRequestAnswersWithoutWork(id, EnvironmentMinor))
            {
                ReplyEnvironmentTerminalState(id, txn, connection.handle);
                return;
            }
            TransactionLedger ledger;
            if (!cursePotReportLedgers.TryGetValue(connection, out ledger))
            {
                ledger = new TransactionLedger();
                cursePotReportLedgers[connection] = ledger;
            }
            if (!ledger.IsNew(txn))
            {
                byte known = ledger.StatusOf(txn);
                SendEnvironmentAck(connection.handle, known == TransactionLedger.Unknown ? EnvironmentAckUnknown : known,
                    txn, id, 0f);
                return;
            }
            ledger.Admit(txn, EnvironmentAckApplied);
            CursePotState state = GetCursePotState(id, position);
            int owner = 1 << connection.assignedSlot;
            byte occupied = (byte)(active != 0 ? state.occupiedSlots | owner : state.occupiedSlots & ~owner);
            SetCursePotOccupancy(id, occupied, position);
            SendEnvironmentAck(connection.handle, EnvironmentAckApplied, txn, id, 0f);
        }

        private void HandleCursePotState(byte[] packet)
        {
            int id = BitConverter.ToInt32(packet, 8);
            uint revision = BitConverter.ToUInt32(packet, 12);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            byte occupied = packet[EnvironmentFlipDirectionOffset];
            if (id <= 0 || revision == 0 || packet[24] != EnvironmentAlive || occupied > 15
                || !IsFinite(position.x) || !IsFinite(position.y)) return;
            if (EnvironmentRequestAnswersWithoutWork(id, EnvironmentMinor)) return;
            CursePotState state = GetCursePotState(id, position);
            if (state.wire.revision != 0 && unchecked((int)(revision - state.wire.revision)) <= 0) return;
            state.wire.revision = revision;
            state.wire.position = position;
            state.occupiedSlots = occupied;
        }

        private void TickCursePotStates()
        {
            if (IsClient) return;
            foreach (KeyValuePair<int, CursePotState> pair in cursePotStates)
            {
                CursePotState state = pair.Value;
                byte occupied = state.occupiedSlots;
                for (int slot = 1; slot <= MaxPeers; slot++)
                    if (!CoopSlotConnected(slot)) occupied = (byte)(occupied & ~(1 << slot));
                if (occupied != state.occupiedSlots)
                    SetCursePotOccupancy(pair.Key, occupied, state.wire.position);
                else if (state.wire.revision != 0 && Time.unscaledTime - state.wire.lastPublished >= 0.75f)
                    PublishEnvironmentState(state.wire, EnvironmentAlive, occupied);
            }
        }

        private void DropCursePotState(MinorBreakable minor)
        {
            int id = EnvironmentId(EnvironmentMinor, minor);
            if (!cursePotStates.Remove(id)) return;
            ClearPendingEnvironmentRequestsForObject(id);
            environmentState.pendingEnvironmentSends.RemoveAll(delegate(byte[] packet)
            {
                return packet[25] == EnvironmentCursePot && BitConverter.ToInt32(packet, 8) == id;
            });
        }
    }
}
