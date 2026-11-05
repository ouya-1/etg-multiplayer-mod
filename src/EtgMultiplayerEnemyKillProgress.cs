using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgEnemyKillProgress = 0xE7;
        private const byte MsgEnemyKillProgressAck = 0xE8;
        private const float EnemyKillProgressRetryInterval = 0.35f;

        private sealed class EnemyKillProgressRecipient
        {
            public uint binding;
            public byte[] packet;
            public float nextSend;
        }

        private readonly Dictionary<uint, Dictionary<PeerHandle, EnemyKillProgressRecipient>> pendingEnemyKillProgress =
            new Dictionary<uint, Dictionary<PeerHandle, EnemyKillProgressRecipient>>();
        private readonly HashSet<uint> appliedEnemyKillProgress = new HashSet<uint>();
        private readonly List<uint> finishedEnemyKillProgress = new List<uint>();
        private readonly List<PeerHandle> departedEnemyKillRecipients = new List<PeerHandle>();
        private WireSessionKey enemyKillProgressRun;
        private uint enemyKillProgressEvent;

        private void RefreshEnemyKillProgressRun()
        {
            WireSessionKey current = new WireSessionKey(wireSessionId, sessionEpoch);
            if (enemyKillProgressRun.Equals(current)) return;
            pendingEnemyKillProgress.Clear();
            appliedEnemyKillProgress.Clear();
            enemyKillProgressEvent = 0u;
            enemyKillProgressRun = current;
        }

        public static IEnumerable<CodeInstruction> EnemyKillStatTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo increment = AccessTools.Method(typeof(GameStats), "IncrementStat");
            MethodInfo recorded = AccessTools.Method(typeof(EtgMultiplayerPlugin), "EnemyKillStatRecorded");
            foreach (CodeInstruction instruction in original)
            {
                yield return instruction;
                if (instruction.Calls(increment))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Call, recorded);
                }
            }
        }

        public static void EnemyKillStatRecorded(TrackedStats stat)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (stat != TrackedStats.ENEMIES_KILLED || plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            plugin.RefreshEnemyKillProgressRun();
            uint eventId = ++plugin.enemyKillProgressEvent;
            Dictionary<PeerHandle, EnemyKillProgressRecipient> recipients =
                new Dictionary<PeerHandle, EnemyKillProgressRecipient>();
            foreach (KeyValuePair<PeerHandle, Peer> connection in plugin.peers)
            {
                Peer peer = connection.Value;
                if (peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout || !plugin.PeerSendable(connection.Key)) continue;
                byte[] packet = new byte[16];
                Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
                packet[4] = MsgEnemyKillProgress;
                packet[7] = ProtocolRevision;
                Array.Copy(BitConverter.GetBytes(eventId), 0, packet, 8, 4);
                Array.Copy(BitConverter.GetBytes(peer.originBinding), 0, packet, 12, 4);
                recipients.Add(connection.Key, new EnemyKillProgressRecipient {
                    binding = peer.originBinding,
                    packet = packet,
                    nextSend = Time.unscaledTime + EnemyKillProgressRetryInterval
                });
                plugin.SendWorldPacket(packet, connection.Key);
            }
            if (recipients.Count != 0) plugin.pendingEnemyKillProgress.Add(eventId, recipients);
        }

        private static bool EnemyKillProgressPacketValid(byte[] data)
        {
            if (data[7] != ProtocolRevision || data[5] != 0 || data[6] != 0) return false;
            if (data[4] == MsgEnemyKillProgressAck) return data.Length == 12 && BitConverter.ToUInt32(data, 8) != 0u;
            return data.Length == 16 && BitConverter.ToUInt32(data, 8) != 0u && BitConverter.ToUInt32(data, 12) != 0u;
        }

        private void HandleEnemyKillProgress(byte[] packet)
        {
            RefreshEnemyKillProgressRun();
            if (BitConverter.ToUInt32(packet, 12) != localOriginBinding) return;
            uint eventId = BitConverter.ToUInt32(packet, 8);
            if (!appliedEnemyKillProgress.Contains(eventId))
            {
                GameStatsManager.Instance.RegisterStatChange(TrackedStats.ENEMIES_KILLED, 1f);
                appliedEnemyKillProgress.Add(eventId);
            }
            byte[] acknowledgment = new byte[12];
            Array.Copy(packet, 0, acknowledgment, 0, 12);
            acknowledgment[4] = MsgEnemyKillProgressAck;
            SendWorldPacket(acknowledgment, manualPeer);
        }

        private void HandleEnemyKillProgressAck(byte[] packet, Peer connection)
        {
            RefreshEnemyKillProgressRun();
            uint eventId = BitConverter.ToUInt32(packet, 8);
            Dictionary<PeerHandle, EnemyKillProgressRecipient> recipients;
            EnemyKillProgressRecipient recipient;
            if (!pendingEnemyKillProgress.TryGetValue(eventId, out recipients)
                || !recipients.TryGetValue(connection.handle, out recipient)
                || recipient.binding != currentEnvelopeBinding || recipient.binding != connection.originBinding) return;
            recipients.Remove(connection.handle);
            if (recipients.Count == 0) pendingEnemyKillProgress.Remove(eventId);
        }

        private void TickEnemyKillProgress()
        {
            RefreshEnemyKillProgressRun();
            finishedEnemyKillProgress.Clear();
            foreach (KeyValuePair<uint, Dictionary<PeerHandle, EnemyKillProgressRecipient>> pending in pendingEnemyKillProgress)
            {
                departedEnemyKillRecipients.Clear();
                foreach (KeyValuePair<PeerHandle, EnemyKillProgressRecipient> target in pending.Value)
                {
                    Peer current;
                    if (!peers.TryGetValue(target.Key, out current) || current.originBinding != target.Value.binding)
                    {
                        departedEnemyKillRecipients.Add(target.Key);
                        continue;
                    }
                    if (Time.unscaledTime < target.Value.nextSend) continue;
                    SendWorldPacket(target.Value.packet, target.Key);
                    target.Value.nextSend = Time.unscaledTime + EnemyKillProgressRetryInterval;
                }
                foreach (PeerHandle target in departedEnemyKillRecipients) pending.Value.Remove(target);
                if (pending.Value.Count == 0) finishedEnemyKillProgress.Add(pending.Key);
            }
            foreach (uint eventId in finishedEnemyKillProgress) pendingEnemyKillProgress.Remove(eventId);
        }
    }
}
