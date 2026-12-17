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
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct EnemyKillProgressBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint U;
            [System.Runtime.InteropServices.FieldOffset(0)] public int I;
            [System.Runtime.InteropServices.FieldOffset(0)] private byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] private byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] private byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] private byte b3;

            public void Write(byte[] target, int offset)
            {
                target[offset] = b0; target[offset + 1] = b1;
                target[offset + 2] = b2; target[offset + 3] = b3;
            }
        }

        private const byte MsgEnemyKillProgress = 0xE7;
        private const byte MsgEnemyKillProgressAck = 0xE8;
        private const float EnemyKillProgressRetryInterval = 0.35f;
        private static readonly HashSet<TrackedStats> sharedKillProgressStats = new HashSet<TrackedStats> {
            TrackedStats.ENEMIES_KILLED, TrackedStats.TIMES_CLEARED_CASTLE, TrackedStats.TIMES_CLEARED_GUNGEON,
            TrackedStats.TIMES_CLEARED_MINES, TrackedStats.TIMES_CLEARED_CATACOMBS, TrackedStats.TIMES_CLEARED_FORGE,
            TrackedStats.TIMES_CLEARED_BULLET_HELL, TrackedStats.TIMES_CLEARED_SEWERS, TrackedStats.TIMES_CLEARED_CATHEDRAL,
            TrackedStats.TIMES_CLEARED_WEST, TrackedStats.TIMES_CLEARED_FUTURE, TrackedStats.TIMES_CLEARED_NAKATOMI,
            TrackedStats.TIMES_CLEARED_JUNGLE, TrackedStats.TIMES_CLEARED_BELLY, TrackedStats.TIMES_CLEARED_PHOBOS,
            TrackedStats.KEYBULLETMEN_KILLED, TrackedStats.MASTERY_TOKENS_RECEIVED
        };

        private sealed class EnemyKillProgressRecipient
        {
            public uint binding;
            public byte[] packet;
            public float nextSend;
        }

        private sealed class EnemyKillProgressTailState
        {
            internal readonly Dictionary<uint, Dictionary<PeerHandle, EnemyKillProgressRecipient>> pendingEnemyKillProgress =
                new Dictionary<uint, Dictionary<PeerHandle, EnemyKillProgressRecipient>>();
            internal readonly List<uint> finishedEnemyKillProgress = new List<uint>();
            internal readonly List<PeerHandle> departedEnemyKillRecipients = new List<PeerHandle>();
            internal WireSessionKey enemyKillProgressRun;
            internal uint enemyKillProgressEvent;
        }

        private readonly EnemyKillProgressTailState enemyKillProgressTailState = new EnemyKillProgressTailState();
        private readonly HashSet<uint> appliedEnemyKillProgress = new HashSet<uint>();

        private void RefreshEnemyKillProgressRun()
        {
            WireSessionKey current = new WireSessionKey(wireSessionId, sessionEpoch);
            if (enemyKillProgressTailState.enemyKillProgressRun.Equals(current)) return;
            enemyKillProgressTailState.pendingEnemyKillProgress.Clear();
            appliedEnemyKillProgress.Clear();
            enemyKillProgressTailState.enemyKillProgressEvent = 0u;
            enemyKillProgressTailState.enemyKillProgressRun = current;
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
            if (!sharedKillProgressStats.Contains(stat) || plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            plugin.RefreshEnemyKillProgressRun();
            uint eventId = ++plugin.enemyKillProgressTailState.enemyKillProgressEvent;
            Dictionary<PeerHandle, EnemyKillProgressRecipient> recipients =
                new Dictionary<PeerHandle, EnemyKillProgressRecipient>();
            foreach (KeyValuePair<PeerHandle, Peer> connection in plugin.peers)
            {
                Peer peer = connection.Value;
                if (peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout || !plugin.PeerSendable(connection.Key)) continue;
                byte[] packet = new byte[20];
                new EnemyKillProgressBytes { U = Magic }.Write(packet, 0);
                packet[4] = MsgEnemyKillProgress;
                packet[7] = ProtocolRevision;
                new EnemyKillProgressBytes { U = eventId }.Write(packet, 8);
                new EnemyKillProgressBytes { U = peer.originBinding }.Write(packet, 12);
                new EnemyKillProgressBytes { I = (int)stat }.Write(packet, 16);
                recipients.Add(connection.Key, new EnemyKillProgressRecipient {
                    binding = peer.originBinding,
                    packet = packet,
                    nextSend = Time.unscaledTime + EnemyKillProgressRetryInterval
                });
                plugin.SendWorldPacket(packet, connection.Key);
            }
            if (recipients.Count != 0) plugin.enemyKillProgressTailState.pendingEnemyKillProgress.Add(eventId, recipients);
        }

        private static bool EnemyKillProgressPacketValid(byte[] data)
        {
            return EnemyKillProgressPacketValidSlice(new PacketSlice(data));
        }

        private static bool EnemyKillProgressPacketValidSlice(PacketSlice data)
        {
            if (data[7] != ProtocolRevision || data[5] != 0 || data[6] != 0) return false;
            if (data[4] == MsgEnemyKillProgressAck) return data.Length == 12 && data.ReadUInt32(8) != 0u;
            return data.Length == 20 && data.ReadUInt32(8) != 0u && data.ReadUInt32(12) != 0u
                && sharedKillProgressStats.Contains((TrackedStats)data.ReadInt32(16));
        }

        private void HandleEnemyKillProgress(byte[] packet)
        {
            RefreshEnemyKillProgressRun();
            if (BitConverter.ToUInt32(packet, 12) != localOriginBinding) return;
            uint eventId = BitConverter.ToUInt32(packet, 8);
            if (!appliedEnemyKillProgress.Contains(eventId))
            {
                TrackedStats stat = (TrackedStats)BitConverter.ToInt32(packet, 16);
                GameStatsManager.Instance.RegisterStatChange(stat, 1f);
                if (GameStatsManager.Instance.m_flags.Contains(GungeonFlags.SHOP_HAS_MET_BEETLE))
                {
                    switch (stat)
                    {
                        case TrackedStats.TIMES_CLEARED_CASTLE: GameStatsManager.Instance.AccumulatedBeetleMerchantChance = 0.2f; break;
                        case TrackedStats.TIMES_CLEARED_GUNGEON: GameStatsManager.Instance.AccumulatedBeetleMerchantChance = 0.4f; break;
                        case TrackedStats.TIMES_CLEARED_MINES: GameStatsManager.Instance.AccumulatedBeetleMerchantChance = 0.6f; break;
                        case TrackedStats.TIMES_CLEARED_CATACOMBS: GameStatsManager.Instance.AccumulatedBeetleMerchantChance = 0.8f; break;
                        case TrackedStats.TIMES_CLEARED_FORGE: GameStatsManager.Instance.AccumulatedBeetleMerchantChance = 1f; break;
                    }
                }
                if (stat == TrackedStats.MASTERY_TOKENS_RECEIVED)
                    GameManager.Instance.PrimaryPlayer.MasteryTokensCollectedThisRun++;
                if (stat == TrackedStats.TIMES_CLEARED_FORGE && GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns)
                    GameManager.Instance.platformInterface.AchievementUnlock(Achievement.COMPLETE_GAME_WITH_ENCHANTED_GUN);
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
            if (!enemyKillProgressTailState.pendingEnemyKillProgress.TryGetValue(eventId, out recipients)
                || !recipients.TryGetValue(connection.handle, out recipient)
                || recipient.binding != currentEnvelopeBinding || recipient.binding != connection.originBinding) return;
            recipients.Remove(connection.handle);
            if (recipients.Count == 0) enemyKillProgressTailState.pendingEnemyKillProgress.Remove(eventId);
        }

        private void TickEnemyKillProgress()
        {
            RefreshEnemyKillProgressRun();
            enemyKillProgressTailState.finishedEnemyKillProgress.Clear();
            foreach (KeyValuePair<uint, Dictionary<PeerHandle, EnemyKillProgressRecipient>> pending in enemyKillProgressTailState.pendingEnemyKillProgress)
            {
                enemyKillProgressTailState.departedEnemyKillRecipients.Clear();
                foreach (KeyValuePair<PeerHandle, EnemyKillProgressRecipient> target in pending.Value)
                {
                    Peer current;
                    if (!peers.TryGetValue(target.Key, out current) || current.originBinding != target.Value.binding)
                    {
                        enemyKillProgressTailState.departedEnemyKillRecipients.Add(target.Key);
                        continue;
                    }
                    if (Time.unscaledTime < target.Value.nextSend) continue;
                    SendWorldPacket(target.Value.packet, target.Key);
                    target.Value.nextSend = Time.unscaledTime + EnemyKillProgressRetryInterval;
                }
                foreach (PeerHandle target in enemyKillProgressTailState.departedEnemyKillRecipients) pending.Value.Remove(target);
                if (pending.Value.Count == 0) enemyKillProgressTailState.finishedEnemyKillProgress.Add(pending.Key);
            }
            foreach (uint eventId in enemyKillProgressTailState.finishedEnemyKillProgress) enemyKillProgressTailState.pendingEnemyKillProgress.Remove(eventId);
        }
    }
}
