// #639 捕获端 + 运行端：玩家 fire meter 跨 1 时原生那一次 12 粒红色径向爆点。
//
// 生产者的身份用**结构**钉住，不用 Fire 位/掉血/身体色猜：
//   1. `PlayerController.LateUpdate` 的 prefix/postfix 记录"当前正处在哪一名玩家的 LateUpdate 里"；
//   2. `GlobalSparksDoer.DoRadialParticleBurst` 的 prefix 只在这段作用域内接受调用。
// 参数本身再做一次契约校验（12 粒 / 15° / 2.25±1 / startSize=null / startLifetime=null /
// Color.red / SPARKS_ADDITIVE_DEFAULT）。任何一项不符都记 `burnBurstMismatch` 后丢弃，不按"差不多"
// 重放——原生改了形状就该在这里看得见，而不是让客机继续播一份猜出来的东西。
//
// 客机侧**只调** `DoRadialParticleBurst`，不碰 ApplyDamage/IncreaseFire，也不改免疫/翻滚/falling 分支。
// 每个接收端按(ownerSlot,binding)记录最近 64 个序号；待发记录保留到每个目标传输接受或连接退休。
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int PlayerBurnBurstQueueLimit = 32;
        private const int PlayerBurnBurstLogLimit = 40;
        private const float PlayerBurnBurstTtl = 2f;
        private const float PlayerBurnBurstRetryMin = 0.05f;
        private const float PlayerBurnBurstRetryMax = 0.4f;

        // 原生那一次调用的常量契约（`decompiled/PlayerController.cs:2170-2180`）。
        private const int PlayerBurnBurstNum = 12;
        private const float PlayerBurnBurstAngleVariance = 15f;
        private const float PlayerBurnBurstBaseMagnitude = 2.25f;
        private const float PlayerBurnBurstMagnitudeVariance = 1f;

        private sealed class PlayerBurnBurstPending
        {
            public byte ownerSlot;
            public uint binding;
            public byte[] packet;
            public float expiresAt;
            public readonly List<PlayerBurnBurstTarget> targets = new List<PlayerBurnBurstTarget>();
        }

        private struct PlayerBurnBurstTarget
        {
            public PeerHandle Key;
            public Peer Value;
            public float retryAt;
            private float delay;

            public void Retry(float now)
            {
                delay = Math.Min(PlayerBurnBurstRetryMax, Math.Max(PlayerBurnBurstRetryMin, delay * 2f));
                retryAt = now + delay;
            }
        }

        private readonly Queue<PlayerBurnBurstPending> playerBurnBurstQueue
            = new Queue<PlayerBurnBurstPending>();
        private sealed class PlayerBurnBurstDisplayState
        {
            internal readonly Dictionary<int, PlayerVfxWindow> playerBurnBurstSeen = new Dictionary<int, PlayerVfxWindow>();
            internal readonly HashSet<PeerHandle> playerBurnBurstBlockedTargets = new HashSet<PeerHandle>();
            internal float playerBurnBurstWakeAt;
            internal uint playerBurnBurstNextEventId;
            internal long playerBurnBurstCaptured, playerBurnBurstMismatch, playerBurnBurstQueueFull;
            internal long playerBurnBurstSent, playerBurnBurstSendFailed, playerBurnBurstSendNotConnected;
            internal long playerBurnBurstExpired;
            internal long playerBurnBurstReceived, playerBurnBurstReplayed, playerBurnBurstRejected;
            internal long playerBurnBurstOwnSlot, playerBurnBurstReplayFailures, playerBurnBurstLogLines;
            internal long playerBurnBurstDuplicate;
        }

        private readonly PlayerBurnBurstDisplayState playerBurnBurstDisplayState = new PlayerBurnBurstDisplayState();
        private static bool playerBurnBurstHooksReady;
        // `LateUpdate` 的 prefix 写入、`DoRadialParticleBurst` 的 prefix 读走后立刻清空。
        [ThreadStatic] private static PlayerController playerBurnBurstScope;
        // 客机重放时置位，避免自己重放的调用又被捕获回传。
        [ThreadStatic] private static int playerBurnBurstReplayDepth;

        private void InstallPlayerBurnBurstHooks(Harmony harmony)
        {
            playerBurnBurstHooksReady = false;
            MethodInfo lateUpdate = AccessTools.Method(typeof(PlayerController), "LateUpdate", Type.EmptyTypes);
            MethodInfo radial = AccessTools.Method(typeof(GlobalSparksDoer), "DoRadialParticleBurst",
                new[] {
                    typeof(int), typeof(Vector3), typeof(Vector3), typeof(float), typeof(float),
                    typeof(float), typeof(float?), typeof(float?), typeof(Color?),
                    typeof(GlobalSparksDoer.SparksType)
                });
            if (lateUpdate == null || radial == null)
                throw new MissingMemberException("PlayerController.LateUpdate / GlobalSparksDoer.DoRadialParticleBurst");
            harmony.Patch(lateUpdate,
                prefix: new HarmonyMethod(typeof(PlayerBurnBurstScope), "Prefix"),
                finalizer: new HarmonyMethod(typeof(PlayerBurnBurstScope), "Finalizer"));
            harmony.Patch(radial,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerBurnBurstRadialPrefix"));
            playerBurnBurstHooksReady = true;
            LogBoth("[burn-burst] hooks ready radial=" + radial.Name + " scope=" + lateUpdate.Name);
        }

        private static class PlayerBurnBurstScope
        {
            public struct State
            {
                internal bool entered;
                internal PlayerController previous;
            }

            public static void Prefix(PlayerController __instance, out State __state)
            {
                __state = new State { entered = true, previous = playerBurnBurstScope };
                playerBurnBurstScope = __instance;
            }

            public static Exception Finalizer(State __state, Exception __exception)
            {
                if (__state.entered) playerBurnBurstScope = __state.previous;
                return __exception;
            }
        }

        public static void PlayerBurnBurstRadialPrefix(int num, Vector3 minPosition, Vector3 maxPosition,
            float angleVariance, float baseMagnitude, float magnitudeVariance, float? startSize,
            float? startLifetime, Color? startColor, GlobalSparksDoer.SparksType systemType)
        {
            if (playerBurnBurstReplayDepth != 0) return;
            PlayerController player = playerBurnBurstScope;
            // 一次性消费：`PlayerController.LateUpdate` 里只有这一个 radial 调用点，读走即清。
            playerBurnBurstScope = null;
            if (player == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !playerBurnBurstHooksReady) return;
            if (!plugin.sessionStarted || (!plugin.hosting && !plugin.IsClient)) return;
            if (GameManager.Instance == null || !ReferenceEquals(GameManager.Instance.PrimaryPlayer, player)) return;
            try
            {
                plugin.CapturePlayerBurnBurst(num, minPosition, maxPosition, angleVariance,
                    baseMagnitude, magnitudeVariance, startSize, startLifetime, startColor, systemType);
            }
            catch (Exception e) { plugin.PlayerBurnBurstLog("capture failed: " + e.Message); }
        }

        private void CapturePlayerBurnBurst(int num, Vector3 min, Vector3 max, float angleVariance,
            float baseMagnitude, float magnitudeVariance, float? startSize, float? startLifetime,
            Color? startColor, GlobalSparksDoer.SparksType systemType)
        {
            if (num != PlayerBurnBurstNum || angleVariance != PlayerBurnBurstAngleVariance
                || baseMagnitude != PlayerBurnBurstBaseMagnitude
                || magnitudeVariance != PlayerBurnBurstMagnitudeVariance
                || startSize.HasValue || startLifetime.HasValue
                || !startColor.HasValue || startColor.Value != Color.red
                || systemType != GlobalSparksDoer.SparksType.SPARKS_ADDITIVE_DEFAULT)
            {
                playerBurnBurstDisplayState.playerBurnBurstMismatch++;
                return;
            }
            PlayerBurnBurstWire.Record record;
            record.eventId = ++playerBurnBurstDisplayState.playerBurnBurstNextEventId;
            record.minX = min.x; record.minY = min.y; record.minZ = min.z;
            record.maxX = max.x; record.maxY = max.y; record.maxZ = max.z;
            if (!PlayerBurnBurstWire.ValidRecord(record)) { playerBurnBurstDisplayState.playerBurnBurstMismatch++; return; }
            EnqueuePlayerBurnBurst((byte)LocalPlayerBurnBurstSlot(), LocalOriginBinding(), record);
            playerBurnBurstDisplayState.playerBurnBurstCaptured++;
            PlayerBurnBurstLog("capture slot=" + LocalPlayerBurnBurstSlot() + " id=" + record.eventId
                + " min=" + record.minX.ToString("0.000") + "," + record.minY.ToString("0.000")
                + " max=" + record.maxX.ToString("0.000") + "," + record.maxY.ToString("0.000"));
        }

        private int LocalPlayerBurnBurstSlot()
        {
            return IsClient ? mySlot : 0;
        }

        private void EnqueuePlayerBurnBurst(byte ownerSlot, uint binding, PlayerBurnBurstWire.Record record)
        {
            PlayerBurnBurstPending pending = new PlayerBurnBurstPending {
                ownerSlot = ownerSlot,
                binding = binding,
                expiresAt = Time.unscaledTime + PlayerBurnBurstTtl,
                packet = PlayerBurnBurstWire.Build(ownerSlot, new[] { record }, 0, 1, ProtocolRevision)
            };
            if (pending.packet == null)
            {
                playerBurnBurstDisplayState.playerBurnBurstSendFailed++;
                return;
            }
            if (IsClient)
            {
                Peer host;
                if (HasManualPeer && peers.TryGetValue(manualPeer, out host))
                    pending.targets.Add(new PlayerBurnBurstTarget { Key = manualPeer, Value = host });
            }
            else
                foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
                    if (pair.Value.assignedSlot > 0 && pair.Value.assignedSlot != ownerSlot
                        && pair.Value.lastRx < PeerTimeout)
                        pending.targets.Add(new PlayerBurnBurstTarget { Key = pair.Key, Value = pair.Value });
            if (pending.targets.Count == 0)
            {
                playerBurnBurstDisplayState.playerBurnBurstSendNotConnected++;
                return;
            }
            if (playerBurnBurstQueue.Count >= PlayerBurnBurstQueueLimit)
            {
                playerBurnBurstQueue.Dequeue();
                playerBurnBurstDisplayState.playerBurnBurstQueueFull++;
            }
            playerBurnBurstQueue.Enqueue(pending);
            playerBurnBurstDisplayState.playerBurnBurstWakeAt = 0f;
        }

        private void TickPlayerBurnBurst()
        {
            if (playerBurnBurstQueue.Count == 0) return;
            if (!sessionStarted || sessionEpoch == 0 || wireSessionId == Guid.Empty
                || (IsClient && (mySlot <= 0 || !HasManualPeer)))
            {
                playerBurnBurstDisplayState.playerBurnBurstSendNotConnected += playerBurnBurstQueue.Count;
                playerBurnBurstQueue.Clear();
                return;
            }
            float now = Time.unscaledTime;
            if (now < playerBurnBurstDisplayState.playerBurnBurstWakeAt) return;
            while (playerBurnBurstQueue.Count > 0 && playerBurnBurstQueue.Peek().expiresAt <= now)
            {
                playerBurnBurstQueue.Dequeue();
                playerBurnBurstDisplayState.playerBurnBurstExpired++;
            }
            if (!IsClient && gunSoulReset != null && gunSoulReset.worldStarted
                && gunSoulReset.frame.phase < 3) return;
            int count = playerBurnBurstQueue.Count;
            float wakeAt = float.MaxValue;
            HashSet<PeerHandle> blockedTargets = playerBurnBurstDisplayState.playerBurnBurstBlockedTargets;
            blockedTargets.Clear();
            for (int queued = 0; queued < count; queued++)
            {
                PlayerBurnBurstPending pending = playerBurnBurstQueue.Dequeue();
                for (int index = pending.targets.Count - 1; index >= 0; index--)
                {
                    PeerHandle target = pending.targets[index].Key;
                    Peer peer;
                    if (!peers.TryGetValue(target, out peer) || !ReferenceEquals(peer, pending.targets[index].Value)
                        || (!IsClient && (peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout)))
                    {
                        playerBurnBurstDisplayState.playerBurnBurstSendNotConnected++;
                        pending.targets.RemoveAt(index);
                        continue;
                    }
                    if (blockedTargets.Contains(target)) continue;
                    PlayerBurnBurstTarget delivery = pending.targets[index];
                    if (now < delivery.retryAt)
                    {
                        blockedTargets.Add(target);
                        wakeAt = Math.Min(wakeAt, delivery.retryAt);
                        continue;
                    }
                    if (TransportReady && PeerSendable(target))
                    {
                        SendResult result = SendWrappedPoseForOrigin(pending.packet,
                            (ushort)(IsClient ? myFloor : hostFloorCounter), pending.binding, target);
                        if (result == SendResult.Sent || result == SendResult.BufferConsumed)
                        {
                            playerBurnBurstDisplayState.playerBurnBurstSent++;
                            pending.targets.RemoveAt(index);
                            continue;
                        }
                        playerBurnBurstDisplayState.playerBurnBurstSendFailed++;
                    }
                    delivery.Retry(now);
                    pending.targets[index] = delivery;
                    blockedTargets.Add(target);
                    wakeAt = Math.Min(wakeAt, delivery.retryAt);
                }
                if (pending.targets.Count > 0) wakeAt = Math.Min(wakeAt, pending.expiresAt);
                if (pending.targets.Count > 0) playerBurnBurstQueue.Enqueue(pending);
            }
            playerBurnBurstDisplayState.playerBurnBurstWakeAt = wakeAt;
            blockedTargets.Clear();
        }

        private void ClearPlayerBurnBurst()
        {
            playerBurnBurstDisplayState.playerBurnBurstSendNotConnected += playerBurnBurstQueue.Count;
            playerBurnBurstQueue.Clear();
            playerBurnBurstDisplayState.playerBurnBurstWakeAt = 0f;
            playerBurnBurstDisplayState.playerBurnBurstSeen.Clear();
            playerBurnBurstScope = null;
        }

        private void ClearPlayerBurnBurstSlot(int slot)
        {
            playerBurnBurstDisplayState.playerBurnBurstSeen.Remove(slot);
            playerBurnBurstDisplayState.playerBurnBurstWakeAt = 0f;
            int count = playerBurnBurstQueue.Count;
            for (int index = 0; index < count; index++)
            {
                PlayerBurnBurstPending pending = playerBurnBurstQueue.Dequeue();
                bool retired = pending.ownerSlot == slot;
                for (int target = pending.targets.Count - 1; target >= 0; target--)
                    if (pending.targets[target].Value.assignedSlot == slot)
                    {
                        pending.targets.RemoveAt(target);
                        retired = true;
                    }
                if (retired) playerBurnBurstDisplayState.playerBurnBurstSendNotConnected++;
                if (pending.ownerSlot != slot && pending.targets.Count > 0)
                    playerBurnBurstQueue.Enqueue(pending);
            }
        }

        // 客机收主机对本目标发送的事件。
        private void HandlePlayerBurnBurst(byte[] data)
        {
            if (!IsClient) return;
            byte ownerSlot;
            PlayerBurnBurstWire.Record[] records;
            if (!PlayerBurnBurstWire.TryRead(data, ProtocolRevision, out ownerSlot, out records))
            {
                playerBurnBurstDisplayState.playerBurnBurstRejected++;
                return;
            }
            if (ownerSlot == mySlot)
            {
                playerBurnBurstDisplayState.playerBurnBurstOwnSlot += records.Length;
                return;
            }
            Peer player;
            if (currentEnvelopeBinding == 0 || !remotePlayers.TryGetValue(ownerSlot, out player)
                || player.originBinding != currentEnvelopeBinding)
            {
                playerBurnBurstDisplayState.playerBurnBurstRejected++;
                return;
            }
            PlayerBurnBurstReplay(records, ownerSlot, currentEnvelopeBinding);
        }

        // 主机收客机上行：本机先播，再广播给其余客机（保留源槽位）。
        private void HandlePlayerBurnBurstUplink(byte[] data, Peer connection)
        {
            if (!hosting || IsClient || connection == null) return;
            byte ownerSlot;
            PlayerBurnBurstWire.Record[] records;
            if (!PlayerBurnBurstWire.TryRead(data, ProtocolRevision, out ownerSlot, out records))
            {
                playerBurnBurstDisplayState.playerBurnBurstRejected++;
                return;
            }
            if (ownerSlot != connection.assignedSlot || currentEnvelopeBinding == 0
                || currentEnvelopeBinding != connection.originBinding)
            {
                playerBurnBurstDisplayState.playerBurnBurstRejected++;
                return;
            }
            PlayerBurnBurstReplay(records, ownerSlot, currentEnvelopeBinding);
        }

        // BurnBurst 和 ItemPoof 各持一张表。位 0 是最新事件；UDP 乱序时只补未见过的位。
        private struct PlayerVfxWindow
        {
            internal uint Binding, Latest;
            internal ulong Seen;
        }

        private static bool AcceptPlayerVfxEvent(Dictionary<int, PlayerVfxWindow> windows,
            byte slot, uint binding, uint sequence)
        {
            PlayerVfxWindow window;
            if (!windows.TryGetValue(slot, out window) || window.Binding != binding)
                window = new PlayerVfxWindow { Binding = binding, Latest = sequence, Seen = 1UL };
            else
            {
                int delta = unchecked((int)(sequence - window.Latest));
                if (delta > 0)
                {
                    window.Seen = delta >= 64 ? 1UL : (window.Seen << delta) | 1UL;
                    window.Latest = sequence;
                }
                else
                {
                    if (delta <= -64) return false;
                    ulong bit = 1UL << -delta;
                    if ((window.Seen & bit) != 0) return false;
                    window.Seen |= bit;
                }
            }
            windows[slot] = window;
            return true;
        }

        private void PlayerBurnBurstReplay(PlayerBurnBurstWire.Record[] records, byte ownerSlot, uint binding)
        {
            if (records == null) return;
            for (int index = 0; index < records.Length; index++)
            {
                PlayerBurnBurstWire.Record record = records[index];
                playerBurnBurstDisplayState.playerBurnBurstReceived++;
                if (!AcceptPlayerVfxEvent(playerBurnBurstDisplayState.playerBurnBurstSeen, ownerSlot, binding, record.eventId))
                {
                    playerBurnBurstDisplayState.playerBurnBurstDuplicate++;
                    continue;
                }
                if (hosting && !IsClient) EnqueuePlayerBurnBurst(ownerSlot, binding, record);
                try
                {
                    playerBurnBurstReplayDepth++;
                    try
                    {
                        GlobalSparksDoer.DoRadialParticleBurst(PlayerBurnBurstNum,
                            new Vector3(record.minX, record.minY, record.minZ),
                            new Vector3(record.maxX, record.maxY, record.maxZ),
                            PlayerBurnBurstAngleVariance, PlayerBurnBurstBaseMagnitude,
                            PlayerBurnBurstMagnitudeVariance, null, null, Color.red);
                    }
                    finally { playerBurnBurstReplayDepth--; }
                    playerBurnBurstDisplayState.playerBurnBurstReplayed++;
                    if (playerBurnBurstDisplayState.playerBurnBurstLogLines < PlayerBurnBurstLogLimit)
                        PlayerBurnBurstLog("replay id=" + record.eventId
                            + " min=" + record.minX.ToString("0.000") + "," + record.minY.ToString("0.000")
                            + " max=" + record.maxX.ToString("0.000") + "," + record.maxY.ToString("0.000"));
                }
                catch (Exception e)
                {
                    playerBurnBurstDisplayState.playerBurnBurstReplayFailures++;
                    PlayerBurnBurstLog("replay failed: " + e.Message);
                }
            }
        }

        // 有界诊断：只印前若干行，避免把 receive pump 刷爆。
        private void PlayerBurnBurstLog(string line)
        {
            if (playerBurnBurstDisplayState.playerBurnBurstLogLines >= PlayerBurnBurstLogLimit) return;
            playerBurnBurstDisplayState.playerBurnBurstLogLines++;
            LogBoth("[burn-burst] " + line);
        }
    }
}
