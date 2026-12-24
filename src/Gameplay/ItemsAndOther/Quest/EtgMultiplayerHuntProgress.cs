using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct HuntProgressNative
        {
            [FieldOffset(0)] internal uint U;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Copy4(byte[] target, int at)
            {
                target[at + 0] = b0;
                target[at + 1] = b1;
                target[at + 2] = b2;
                target[at + 3] = b3;
            }
        }

        private const byte MsgHuntProgress = 0xE5;
        private const byte MsgHuntProgressAck = 0xE6;
        private const float HuntProgressRetryInterval = 0.35f;
        private sealed class HuntProgressRecipient
        {
            public uint binding;
            public byte[] packet;
            public float nextSend;
        }
        private sealed class HuntProgressTailState
        {
            internal readonly Dictionary<uint, Dictionary<PeerHandle, HuntProgressRecipient>> pendingHuntProgress =
                new Dictionary<uint, Dictionary<PeerHandle, HuntProgressRecipient>>();
            internal readonly HashSet<uint> appliedHuntProgress = new HashSet<uint>();
            internal readonly List<uint> finishedHuntProgress = new List<uint>();
            internal readonly List<PeerHandle> departedHuntRecipients = new List<PeerHandle>();
            internal WireSessionKey huntProgressRun;
            internal uint huntProgressEvent;
        }
        private readonly HuntProgressTailState huntProgressTailState = new HuntProgressTailState();
        private void RefreshHuntProgressRun()
        {
            WireSessionKey current = new WireSessionKey(wireSessionId, sessionEpoch);
            if (huntProgressTailState.huntProgressRun.Equals(current)) return;
            huntProgressTailState.pendingHuntProgress.Clear();
            huntProgressTailState.appliedHuntProgress.Clear();
            huntProgressTailState.huntProgressEvent = 0u;
            huntProgressTailState.huntProgressRun = current;
        }

        // Stack-local to the original ProcessKill, including reentrant calls and exceptions.
        private struct HuntKillState
        {
            internal EtgMultiplayerPlugin host;
            internal MonsterHuntQuest quest;
            internal int id;
            internal string guid;
            internal WireSessionKey run;
            internal bool accepted;
        }

        private static HuntKillState BeginHuntKill(MonsterHuntProgress owner, AIActor target)
        {
            HuntKillState state = new HuntKillState();
            EtgMultiplayerPlugin host = Instance;
            if (host == null || !host.sessionStarted || host.IsClient || target == null || owner.ActiveQuest == null)
                return state;
            string guid = target.EnemyGuid;
            if (guid == null || guid.Length != 32) return state;
            state.host = host;
            state.quest = owner.ActiveQuest;
            state.id = owner.CurrentActiveMonsterHuntID;
            state.guid = guid;
            state.run = new WireSessionKey(host.wireSessionId, host.sessionEpoch);
            return state;
        }

        // Called immediately AFTER the unique native counter++, BEFORE Complete can change quests.
        private static void MarkHuntKill(ref HuntKillState state, MonsterHuntProgress owner, AIActor target, int incrementOperand)
        {
            if (state.host != null && ReferenceEquals(state.quest, owner.ActiveQuest)
                && state.id == owner.CurrentActiveMonsterHuntID && target != null && target.EnemyGuid == state.guid
                && (long)owner.CurrentActiveMonsterHuntProgress == (long)incrementOperand + 1L)
                state.accepted = true;
        }

        private static void FinishHuntKill(ref HuntKillState state)
        {
            if (!state.accepted) return;
            state.accepted = false;
            EtgMultiplayerPlugin host = Instance;
            if (host != null && ReferenceEquals(state.host, host) && host.sessionStarted && !host.IsClient
                && state.run.Equals(new WireSessionKey(host.wireSessionId, host.sessionEpoch)))
                host.PublishHuntProgress(0, state.guid);
        }

        public static IEnumerable<CodeInstruction> HuntKillTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            FieldInfo count = AccessTools.Field(typeof(MonsterHuntProgress), "CurrentActiveMonsterHuntProgress");
            int store = -1;
            for (int i = 0; i < code.Count; ++i)
            {
                if (code[i].opcode != OpCodes.Stfld || !Equals(code[i].operand, count)) continue;
                if (store >= 0 || i < 5 || code[i-5].opcode != OpCodes.Ldarg_0
                    || code[i-4].opcode != OpCodes.Dup
                    || code[i-3].opcode != OpCodes.Ldfld || !Equals(code[i-3].operand, count)
                    || code[i-2].opcode != OpCodes.Ldc_I4_1 || code[i-1].opcode != OpCodes.Add)
                    throw new InvalidOperationException("Unexpected ProcessKill counter write");
                store = i;
            }
            if (store < 0) throw new InvalidOperationException("ProcessKill counter increment not found");
            LocalBuilder state = generator.DeclareLocal(typeof(HuntKillState));
            LocalBuilder before = generator.DeclareLocal(typeof(int));
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return new CodeInstruction(OpCodes.Ldarg_1);
            yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "BeginHuntKill"));
            yield return new CodeInstruction(OpCodes.Stloc, state);
            for (int i = 0; i < code.Count; ++i)
            {
                if (code[i].opcode == OpCodes.Ret)
                {
                    // Branch targets on a normal return must run Finish too.
                    code[i].opcode = OpCodes.Ldloca;
                    code[i].operand = state;
                    yield return code[i];
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "FinishHuntKill"));
                    yield return new CodeInstruction(OpCodes.Ret);
                    continue;
                }
                yield return code[i];
                // IL_003A loads the actual ++ operand, after ContainsEnemy and any reentrant work.
                if (i == store - 3)
                {
                    yield return new CodeInstruction(OpCodes.Dup);
                    yield return new CodeInstruction(OpCodes.Stloc, before);
                }
                if (i != store) continue;
                yield return new CodeInstruction(OpCodes.Ldloca, state);
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Ldloc, before);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "MarkHuntKill"));
            }
        }
        public static void StatueHuntProgressPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            plugin.PublishHuntProgress(1, string.Empty);
        }

        private void PublishHuntProgress(byte kind, string enemyGuid)
        {
            RefreshHuntProgressRun();
            uint eventId = ++huntProgressTailState.huntProgressEvent;
            Dictionary<PeerHandle, HuntProgressRecipient> recipients =
                new Dictionary<PeerHandle, HuntProgressRecipient>();
            foreach (KeyValuePair<PeerHandle, Peer> connection in peers)
            {
                Peer peer = connection.Value;
                if (peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout || !PeerSendable(connection.Key)) continue;
                byte[] packet = new byte[kind == 0 ? 48 : 16];
                new HuntProgressNative { U = Magic }.Copy4(packet, 0);
                packet[4] = MsgHuntProgress;
                packet[6] = kind;
                packet[7] = ProtocolRevision;
                new HuntProgressNative { U = eventId }.Copy4(packet, 8);
                new HuntProgressNative { U = peer.originBinding }.Copy4(packet, 12);
                if (kind == 0) Encoding.ASCII.GetBytes(enemyGuid, 0, 32, packet, 16);
                recipients.Add(connection.Key, new HuntProgressRecipient {
                    binding = peer.originBinding,
                    packet = packet,
                    nextSend = Time.unscaledTime + HuntProgressRetryInterval
                });
                SendWorldPacket(packet, connection.Key);
            }
            if (recipients.Count != 0) huntProgressTailState.pendingHuntProgress.Add(eventId, recipients);
        }

        private static bool HuntProgressPacketValid(byte[] data)
        {
            return HuntProgressPacketValidSlice(new PacketSlice(data));
        }

        private static bool HuntProgressPacketValidSlice(PacketSlice data)
        {
            return PlayerPacketRules.HuntProgressPacketValidSlice(data, MsgHuntProgressAck);
        }

        private void HandleHuntProgress(byte[] packet)
        {
            RefreshHuntProgressRun();
            if (BitConverter.ToUInt32(packet, 12) != localOriginBinding) return;
            uint eventId = BitConverter.ToUInt32(packet, 8);
            if (!huntProgressTailState.appliedHuntProgress.Contains(eventId))
            {
                MonsterHuntProgress progress = GameStatsManager.Instance.huntProgress;
                if (packet[6] == 1) progress.ProcessStatuesKill();
                else if (progress.ActiveQuest != null && progress.ActiveQuest.ContainsEnemy(Encoding.ASCII.GetString(packet, 16, 32)))
                    progress.ForceIncrementKillCount();
                huntProgressTailState.appliedHuntProgress.Add(eventId);
            }
            byte[] acknowledgment = new byte[12];
            Array.Copy(packet, 0, acknowledgment, 0, 12);
            acknowledgment[4] = MsgHuntProgressAck;
            acknowledgment[6] = 0;
            SendWorldPacket(acknowledgment, manualPeer);
        }

        private void HandleHuntProgressAck(byte[] packet, Peer connection)
        {
            RefreshHuntProgressRun();
            uint eventId = BitConverter.ToUInt32(packet, 8);
            Dictionary<PeerHandle, HuntProgressRecipient> recipients;
            HuntProgressRecipient recipient;
            if (!huntProgressTailState.pendingHuntProgress.TryGetValue(eventId, out recipients)
                || !recipients.TryGetValue(connection.handle, out recipient)
                || recipient.binding != currentEnvelopeBinding || recipient.binding != connection.originBinding) return;
            recipients.Remove(connection.handle);
            if (recipients.Count == 0) huntProgressTailState.pendingHuntProgress.Remove(eventId);
        }

        private void TickHuntProgress()
        {
            RefreshHuntProgressRun();
            huntProgressTailState.finishedHuntProgress.Clear();
            foreach (KeyValuePair<uint, Dictionary<PeerHandle, HuntProgressRecipient>> pending in huntProgressTailState.pendingHuntProgress)
            {
                huntProgressTailState.departedHuntRecipients.Clear();
                foreach (KeyValuePair<PeerHandle, HuntProgressRecipient> target in pending.Value)
                {
                    Peer current;
                    if (!peers.TryGetValue(target.Key, out current) || current.originBinding != target.Value.binding)
                    {
                        huntProgressTailState.departedHuntRecipients.Add(target.Key);
                        continue;
                    }
                    if (Time.unscaledTime < target.Value.nextSend) continue;
                    SendWorldPacket(target.Value.packet, target.Key);
                    target.Value.nextSend = Time.unscaledTime + HuntProgressRetryInterval;
                }
                foreach (PeerHandle target in huntProgressTailState.departedHuntRecipients) pending.Value.Remove(target);
                if (pending.Value.Count == 0) huntProgressTailState.finishedHuntProgress.Add(pending.Key);
            }
            foreach (uint eventId in huntProgressTailState.finishedHuntProgress) huntProgressTailState.pendingHuntProgress.Remove(eventId);
        }
    }
}
