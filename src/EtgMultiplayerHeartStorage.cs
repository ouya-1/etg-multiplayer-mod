using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // 开关（设计包 §5.6：需要 feature gate，默认关；由
        // `Config.Bind("Gameplay","HeartStorageAuthority",false,…)` 打开）。
        // 关掉时：`WorldHeartStoragePrefix` 与非存在这条分支逐字节相同、静态一律不镜像。
        public static bool HeartStorageAuthorityEnabled = true;

        private const byte MsgHeartStorage = EtgMultiplayerHeartStorageWire.MsgStorage;
        private const byte MsgHeartDeposit = EtgMultiplayerHeartStorageWire.MsgDeposit;
        private const byte MsgHeartWithdraw = EtgMultiplayerHeartStorageWire.MsgWithdraw;
        // `CommitHostPickup` 的"无受让人"槽位：`HandlePickupRemove` 接受 255（`:836`），
        // `FinishClientPickupOutcome` 的 `mine = slot <= MaxPeers` 因此为假 ⇒ 四端只移除、不发放收益
        // （`src/EtgMultiplayerPickups.cs:902-917`）。
        private const byte HeartNoGrantee = 255;
        private const float HeartRequestRetryInterval = 0.35f;
        private const float HeartRequestTotalTimeout = 5f;
        private const int HeartColdRecoveryAttempts = 2;

        private readonly int[] heartHalfHearts = new int[EtgMultiplayerHeartStorageWire.MaxSlots];
        private readonly HashSet<ulong> heartTransactions = new HashSet<ulong>();
        private int heartMirrorWritten = -1;
        private bool heartWritingNative;
        private uint heartStorageRevision;
        // 单槽状态按本槽水位接纳；生命周期与整表版本相同，已接纳 full 对齐四槽。
        private readonly uint[] heartSlotRevisions = new uint[EtgMultiplayerHeartStorageWire.MaxSlots];
        private uint heartRequestCounter;
        private long heartDepositsSent, heartDepositsApplied, heartDepositsRejected, heartDepositsWithoutNetId,
            heartWithdrawsSent, heartWithdrawsApplied, heartWithdrawsRejected, heartMirrorWrites,
            heartFloorClears, heartStateBroadcasts, heartStateRejects, heartUnreportedDeltas,
            heartNativeObservedDeposits, heartRequestExpired, heartRequestsDuplicate;
        private float heartReadyLogged;

        private sealed class PendingHeartRequest
        {
            public byte slot;
            public byte[] packet;
            public float firstSentAt;
            public float nextRetryAt;
            public int attempts;
            public int recoveryAttempts;
        }

        private readonly Dictionary<uint, PendingHeartRequest> pendingHeartRequests =
            new Dictionary<uint, PendingHeartRequest>();
        private readonly Dictionary<uint, PendingHeartRequest> coldHeartWithdrawals =
            new Dictionary<uint, PendingHeartRequest>();
        private readonly int[] heartWithdrawalDebt = new int[EtgMultiplayerHeartStorageWire.MaxSlots];
        private readonly List<uint> expiredHeartRequests = new List<uint>();
        // 主机全量组包复用固定四槽 scratch；客户端直接读取已验形状的记录。
        private readonly int[] heartScratchSlots = new int[EtgMultiplayerHeartStorageWire.MaxSlots];
        private readonly int[] heartScratchValues = new int[EtgMultiplayerHeartStorageWire.MaxSlots];

        private int LocalHeartSlot()
        {
            return IsClient ? mySlot : 0;
        }

        private bool HeartStorageOn()
        {
            return HeartStorageAuthorityEnabled && sessionStarted && (!IsClient || mySlot > 0);
        }

        // ------------------------------------------------------------------ 挂点
        private void InstallHeartStorageHooks(Harmony harmony)
        {
            // 每层清零的原生信号（`GameManager.ClearPerLevelData()` 调它；`HeartDispenser.cs:35-39`）。
            MethodInfo clear = AccessTools.Method(typeof(HeartDispenser), "ClearPerLevelData", Type.EmptyTypes);
            if (clear != null)
                harmony.Patch(clear, prefix: new HarmonyMethod(
                    typeof(HeartDispenserClearPatch).GetMethod("Prefix")),
                    finalizer: new HarmonyMethod(typeof(HeartDispenserClearPatch).GetMethod("Finalizer")));
            MethodInfo setter = AccessTools.Method(typeof(HeartDispenser), "set_CurrentHalfHeartsStored", new[] { typeof(int) });
            if (setter != null)
                harmony.Patch(setter, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("HeartStorageNativeSetPrefix")),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("HeartStorageNativeSetPostfix")));
            InstallHeartStorageDropHooks(harmony);
            LogBoth("Heart storage hooks applied (authority=" + (HeartStorageAuthorityEnabled ? 1 : 0)
                + "): the dispenser table is host-authoritative; the native static is a per-end mirror.");
        }

        public static void HeartStorageNativeSetPrefix(out int __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin != null && plugin.HeartStorageOn() && !plugin.heartWritingNative
                ? HeartDispenser.CurrentHalfHeartsStored : -1;
        }

        public static void HeartStorageNativeSetPostfix(int __state)
        {
            if (__state < 0) return;
            EtgMultiplayerPlugin plugin = Instance;
            plugin.heartMirrorWritten = __state;
            plugin.HeartStorageReconcileNative();
            plugin.HeartStorageMirrorToNative();
        }

        private static class HeartDispenserClearPatch
        {
            public struct State
            {
                public EtgMultiplayerPlugin plugin;
                public bool wasWriting;
            }

            public static void Prefix(out State __state)
            {
                __state = new State();
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.HeartStorageOn()) return;
                __state.plugin = plugin;
                __state.wasWriting = plugin.heartWritingNative;
                plugin.heartWritingNative = true;
            }

            public static void Finalizer(State __state, Exception __exception)
            {
                EtgMultiplayerPlugin plugin = __state.plugin;
                if (plugin == null) return;
                plugin.heartWritingNative = __state.wasWriting;
                if (__exception == null && !__state.wasWriting) plugin.OnHeartFloorCleared();
            }
        }

        // ------------------------------------------------------------------ 存入（由 `WorldHeartStoragePrefix` 调用）
        // 与原生 `HealthPickup.Interact` 的门禁**逐条对应**（`decompiled/HealthPickup.cs:283`）：
        // `!m_pickedUp && HeartDispenser.DispenserOnFloor && armorAmount <= 0 && 满血`。
        // `m_pickedUp` 由 `IsNetworkGroundPickup`/调用点保证（已被取走的心不会再进 `Interact`）。
        private bool HeartStorageDepositApplies(HealthPickup pickup, PlayerController player)
        {
            if (!HeartStorageOn() || pickup == null || player == null) return false;
            if (!HeartDispenser.DispenserOnFloor) return false;
            if (pickup.armorAmount > 0f) return false;        // 机器人的心是护甲（台账 §1187）
            if (pickup.healAmount <= 0f) return false;
            if (player.healthHaver == null) return false;
            // Use negated >= 1f so Robot (0f / 0f = NaN, where NaN < 1f is false) cannot bypass!
            if (!(player.healthHaver.GetCurrentHealthPercentage() >= 1f)) return false;
            return true;
        }

        private void RequestHeartDeposit(HealthPickup pickup, PlayerController player)
        {
            byte kind = EtgMultiplayerHeartStorageWire.HeartKindFor(pickup.healAmount);
            uint netId = HeartPickupNetId(pickup);
            if (netId == 0)
            {
                heartDepositsWithoutNetId++;
                return;
            }
            if (!IsClient)
            {
                ApplyHostHeartDeposit(0, kind, netId);
                SendHeartStorageSlot(0);
                return;
            }
            if (!TransportReady || !HasManualPeer) return;
            uint txn = NextHeartTxn();
            byte[] packet = EtgMultiplayerHeartStorageWire.BuildDeposit(ProtocolRevision, mySlot, kind, txn, netId);
            PendingHeartRequest pending = new PendingHeartRequest();
            pending.slot = mySlot;
            pending.packet = packet;
            pending.firstSentAt = Time.unscaledTime;
            pending.nextRetryAt = Time.unscaledTime + HeartRequestRetryInterval;
            pending.attempts = 1;
            pendingHeartRequests[txn] = pending;
            SendWorldPacket(packet, manualPeer);
            heartDepositsSent++;
            LogBoth("Heart deposit request kind=" + kind + " netId=" + netId + " txn=" + txn
                + " (native deposit suppressed)");
        }

        private uint HeartPickupNetId(PickupObject pickup)
        {
            if (pickup == null) return 0;
            NetPickup entry;
            if (!netPickupsByObject.TryGetValue(pickup.GetInstanceID(), out entry) || entry == null) return 0;
            return entry.netId <= 0 ? 0u : (uint)entry.netId;
        }

        private uint NextHeartTxn()
        {
            heartRequestCounter++;
            if (heartRequestCounter == 0) heartRequestCounter++;
            return heartRequestCounter;
        }

        // ------------------------------------------------------------------ 主机：三条消息
        private void HandleHeartDepositPacket(byte[] packet, Peer connection)
        {
            if (IsClient || !hosting || connection == null || connection.assignedSlot <= 0) return;
            if (!HeartStorageOn()) return;
            byte slot, kind;
            uint txn, netId;
            if (!EtgMultiplayerHeartStorageWire.ReadDeposit(packet, ProtocolRevision, out slot, out kind,
                out txn, out netId)) return;
            // 槽位取这一条连接的分配结果，不信包内自称（与 P5-10/P5-5 的同一纪律）。
            if (slot != connection.assignedSlot) { heartDepositsRejected++; return; }
            // 同 (slot, txn) 只裁决一次；重发只回当前槽值和原 txn，不再应用或抬版本。
            if (HeartTxnSeen(slot, txn)) { heartRequestsDuplicate++; SendHeartStorageSlot(slot, txn); return; }
            HeartTxnRecord(slot, txn);
            ApplyHostHeartDeposit(slot, kind, netId);
            SendHeartStorageSlot(slot, txn);
        }

        private void ApplyHostHeartDeposit(byte slot, byte kind, uint pickupNetId)
        {
            if (slot >= EtgMultiplayerHeartStorageWire.MaxSlots) { heartDepositsRejected++; return; }
            NetPickup entry = null;
            if (pickupNetId != 0 && (!netPickupsById.TryGetValue((int)pickupNetId, out entry)
                || entry == null || entry.claimed || !(entry.pickup is HealthPickup)
                || (entry.owner != Guid.Empty && entry.owner != ParticipantForSlot(slot))))
            {
                heartDepositsRejected++;
                return;
            }
            if (!HeartDispenser.DispenserOnFloor)
            {
                // 本端本层没有分配器：不动表，回单槽裁决后请求端把镜像写回权威值。
                heartDepositsRejected++;
                return;
            }
            int before = heartHalfHearts[slot];
            int after = EtgMultiplayerHeartStorageWire.ClampAdd(before, EtgMultiplayerHeartStorageWire.UnitsFor(kind));
            if (after <= before && before >= EtgMultiplayerHeartStorageWire.MaxHalfHearts)
            {
                heartDepositsRejected++;   // 槽位满（255）：明确拒绝，不回绕
                return;
            }
            heartHalfHearts[slot] = after;
            heartStorageRevision++;
            // 复用既有权威移除：winner = 255（无受让人）⇒ 四端只移除那枚心，不发放任何一种收益。
            if (entry != null)
            {
                try { CommitHostPickup(entry, HeartNoGrantee); }
                catch (Exception e) { LogBoth("Heart deposit removal failed: " + e.Message); }
            }
            heartDepositsApplied++;
            LogBoth("Heart deposit applied slot=" + slot + " kind=" + kind + " value=" + after
                + " netId=" + pickupNetId);
        }

        private void HandleHeartWithdrawPacket(byte[] packet, Peer connection)
        {
            if (IsClient || !hosting || connection == null || connection.assignedSlot <= 0) return;
            if (!HeartStorageOn()) return;
            byte slot;
            uint txn;
            if (!EtgMultiplayerHeartStorageWire.ReadWithdraw(packet, ProtocolRevision, out slot, out txn)) return;
            if (slot != connection.assignedSlot) { heartWithdrawsRejected++; return; }
            if (HeartTxnSeen(slot, txn)) { heartRequestsDuplicate++; SendHeartStorageSlot(slot, txn); return; }
            HeartTxnRecord(slot, txn);
            int before = heartHalfHearts[slot];
            int after = EtgMultiplayerHeartStorageWire.ClampRemove(before);
            if (after == before) heartWithdrawsRejected++;
            else heartWithdrawsApplied++;
            heartHalfHearts[slot] = after;
            heartStorageRevision++;
            heartStoragePaidDrops[((ulong)slot << 32) | txn] = after < before ? -1 : 0;
            // 无论接受还是拒绝都回该 slot + txn 的裁决；客户端镜像仍以权威状态为准。
            SendHeartStorageSlot(slot, txn);
            LogBoth("Heart withdraw slot=" + slot + " before=" + before + " after=" + after
                + " txn=" + txn + (after == before ? " (refused: empty)" : ""));
        }

        // 主机本地交互/普通状态没有上行事务，默认 txn0。
        private void SendHeartStorageSlot(byte slot, uint txn = 0)
        {
            if (IsClient || !hosting) return;
            int value = slot < EtgMultiplayerHeartStorageWire.MaxSlots ? heartHalfHearts[slot] : 0;
            byte[] packet = EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, heartStorageRevision,
                slot, value, txn);
            BroadcastWorldPacket(packet);
            heartStateBroadcasts++;
        }

        private void SendHeartStorageFull()
        {
            if (!HeartStorageOn() || IsClient || !hosting) return;
            for (int i = 0; i < heartScratchSlots.Length; i++)
            {
                heartScratchSlots[i] = i;
                heartScratchValues[i] = heartHalfHearts[i];
            }
            byte[] packet = EtgMultiplayerHeartStorageWire.BuildStorage(ProtocolRevision, heartStorageRevision,
                EtgMultiplayerHeartStorageWire.MaxSlots, heartScratchSlots, heartScratchValues, true);
            BroadcastWorldPacket(packet);
            heartStateBroadcasts++;
        }

        // ------------------------------------------------------------------ 客户端：状态包
        private void HandleHeartStoragePacket(byte[] data)
        {
            if (!IsClient || !HeartStorageOn()) return;
            if (!EtgMultiplayerHeartStorageWire.IsStorageShape(data, ProtocolRevision)) { heartStateRejects++; return; }
            uint revision = BitConverter.ToUInt32(data, EtgMultiplayerHeartStorageWire.StorageRevisionOffset);
            bool full = (data[EtgMultiplayerHeartStorageWire.StorageFlagsOffset]
                & EtgMultiplayerHeartStorageWire.StorageFlagFull) != 0;
            if (!full)
            {
                // 裁决关联独立于状态接纳：陈旧/同版本回复仍能确认其原事务，不清别槽或新事务。
                byte slot = data[EtgMultiplayerHeartStorageWire.StorageRecordsOffset];
                uint txn = BitConverter.ToUInt32(data, EtgMultiplayerHeartStorageWire.StorageTxnOffset);
                PendingHeartRequest pending;
                if (txn != 0 && pendingHeartRequests.TryGetValue(txn, out pending) && pending.slot == slot)
                {
                    pendingHeartRequests.Remove(txn);
                    if (pending.packet[4] == MsgHeartWithdraw) heartWithdrawalDebt[slot]--;
                }
                else if (txn != 0 && coldHeartWithdrawals.TryGetValue(txn, out pending) && pending.slot == slot)
                {
                    coldHeartWithdrawals.Remove(txn);
                    heartWithdrawalDebt[slot]--;
                }
            }
            int count = data[EtgMultiplayerHeartStorageWire.StorageCountOffset];
            for (int i = 0; i < count; i++)
            {
                int at = EtgMultiplayerHeartStorageWire.StorageRecordsOffset
                    + i * EtgMultiplayerHeartStorageWire.StorageRecordSize;
                int slot = data[at];
                if (unchecked((int)(revision - heartSlotRevisions[slot])) <= 0) continue;
                heartHalfHearts[slot] = data[at + 1];
                heartSlotRevisions[slot] = revision;
            }
            if (unchecked((int)(revision - heartStorageRevision)) > 0) heartStorageRevision = revision;
            if (full && unchecked((int)(revision - heartSlotRevisions[mySlot])) >= 0)
            {
                HeartStorageRetryPending(false);
                RecoverColdHeartWithdrawals();
            }
            if (verboseLogs)
                LogBoth("Heart storage state rev=" + revision + " full=" + (full ? 1 : 0)
                    + " | " + DescribeHeartStorage());
        }

        private bool HeartTxnSeen(byte slot, uint txn)
        {
            if (txn == 0 || slot >= EtgMultiplayerHeartStorageWire.MaxSlots) return false;
            return heartTransactions.Contains(((ulong)slot << 32) | txn);
        }

        private void HeartTxnRecord(byte slot, uint txn)
        {
            if (txn == 0 || slot >= EtgMultiplayerHeartStorageWire.MaxSlots) return;
            heartTransactions.Add(((ulong)slot << 32) | txn);
        }

        // 换层 / 换局：事务号记忆必须清空（换层后同一槽位的 txn 计数器从本端继续，但语义已变）。
        private void HeartTxnReset()
        {
            heartTransactions.Clear();
        }

        // ------------------------------------------------------------------ 观测环 + 镜像
        private void HeartStorageReconcileNative()
        {
            int observed = HeartDispenser.CurrentHalfHeartsStored;
            if (heartMirrorWritten < 0) { heartMirrorWritten = observed; return; }   // 首帧建立基线
            int delta = observed - heartMirrorWritten;
            if (delta == 0) return;
            heartUnreportedDeltas++;
            heartMirrorWritten = observed;
            if (delta < 0)
            {
                for (int unit = 0; unit < -delta; unit++) RequestHeartWithdraw();
                return;
            }
            // 正 delta：本端出现了"没被拦下的存入"（只可能发生在尚未登记为网络拾取物的地面心上）。
            heartNativeObservedDeposits++;
            if (IsClient) RequestHeartDepositDelta(delta);
            else
            {
                while (delta > 0)
                {
                    byte kind = delta >= 2 ? EtgMultiplayerHeartStorageWire.DepositWholeHeart
                        : EtgMultiplayerHeartStorageWire.DepositHalfHeart;
                    ApplyHostHeartDeposit(0, kind, 0u);
                    delta -= EtgMultiplayerHeartStorageWire.UnitsFor(kind);
                }
                SendHeartStorageSlot(0);
            }
        }

        // 取出上行：本端静态已经按原生减了 1（原生体自己减的），这条上行让主机也减 1。
        private void RequestHeartWithdraw()
        {
            uint txn = NextHeartTxn();
            heartLastNativeWithdrawTxn = txn;
            if (!IsClient)
            {
                int before = heartHalfHearts[0];
                int after = EtgMultiplayerHeartStorageWire.ClampRemove(before);
                if (after == before) heartWithdrawsRejected++;
                else heartWithdrawsApplied++;
                heartHalfHearts[0] = after;
                heartStorageRevision++;
                heartStoragePaidDrops[txn] = after < before ? -1 : 0;
                SendHeartStorageSlot(0);
                return;
            }
            if (heartWithdrawalDebt[mySlot] >= EtgMultiplayerHeartStorageWire.MaxHalfHearts) return;
            byte[] packet = EtgMultiplayerHeartStorageWire.BuildWithdraw(ProtocolRevision, mySlot, txn);
            PendingHeartRequest pending = new PendingHeartRequest();
            pending.slot = mySlot;
            pending.packet = packet;
            pending.firstSentAt = Time.unscaledTime;
            pending.nextRetryAt = Time.unscaledTime + HeartRequestRetryInterval;
            pendingHeartRequests[txn] = pending;
            heartWithdrawalDebt[mySlot]++;
            if (TransportReady && HasManualPeer)
            {
                SendWorldPacket(packet, manualPeer);
                pending.attempts++;
                heartWithdrawsSent++;
            }
        }

        // 非网络化地面心的原生存入（本端已经销毁了那枚心）：带 netId = 0 上报（主机只加表，不移除）。
        private void RequestHeartDepositDelta(int delta)
        {
            while (delta > 0)
            {
                byte kind = delta >= 2 ? EtgMultiplayerHeartStorageWire.DepositWholeHeart
                    : EtgMultiplayerHeartStorageWire.DepositHalfHeart;
                uint txn = NextHeartTxn();
                byte[] packet = EtgMultiplayerHeartStorageWire.BuildDeposit(ProtocolRevision, mySlot, kind, txn, 0u);
                PendingHeartRequest pending = new PendingHeartRequest();
                pending.slot = mySlot;
                pending.packet = packet;
                pending.firstSentAt = Time.unscaledTime;
                pending.nextRetryAt = Time.unscaledTime + HeartRequestRetryInterval;
                pendingHeartRequests[txn] = pending;
                if (TransportReady && HasManualPeer)
                {
                    SendWorldPacket(packet, manualPeer);
                    pending.attempts++;
                    heartDepositsSent++;
                }
                heartDepositsWithoutNetId++;
                delta -= EtgMultiplayerHeartStorageWire.UnitsFor(kind);
                LogBoth("Heart deposit reported without netId (native local deposit) txn=" + txn);
            }
        }

        // 本端那一槽的权威值 → 原生静态（动画 / 小地图 / 原生门禁都读它）。
        private void HeartStorageMirrorToNative()
        {
            int slot = LocalHeartSlot();
            if (slot < 0 || slot >= EtgMultiplayerHeartStorageWire.MaxSlots) return;
            int authoritative = EtgMultiplayerHeartStorageWire.ClampSlot(heartHalfHearts[slot]);
            if (IsClient) authoritative -= heartWithdrawalDebt[slot];
            authoritative = Math.Max(0, authoritative);
            if (heartMirrorWritten == authoritative
                && HeartDispenser.CurrentHalfHeartsStored == authoritative) return;
            bool wasWriting = heartWritingNative;
            heartWritingNative = true;
            try { HeartDispenser.CurrentHalfHeartsStored = authoritative; }
            finally { heartWritingNative = wasWriting; }
            heartMirrorWritten = authoritative;
            heartMirrorWrites++;
        }

        // ------------------------------------------------------------------ 每层清零 + tick
        private void OnHeartFloorCleared()
        {
            heartFloorClears++;
            HeartStorageMirrorToNative();
        }

        private void ResetHeartStorageFloor()
        {
            heartMirrorWritten = 0;
            pendingHeartRequests.Clear();
            coldHeartWithdrawals.Clear();
            Array.Clear(heartWithdrawalDebt, 0, heartWithdrawalDebt.Length);
            HeartTxnReset();
            heartStoragePaidDrops.Clear();
            heartStorageDropSources.Clear();
            pendingHeartStorageDropSpawns.Clear();
            foreach (KeyValuePair<int, PendingDrop> pair in new List<KeyValuePair<int, PendingDrop>>(pendingDrops))
                if (IsHeartStorageDrop(pair.Value.state))
                {
                    DestroyGroundPickup(pair.Value.escrow.pickup, "heart-floor-ended");
                    pendingDrops.Remove(pair.Key);
                }
            for (int i = 0; i < heartHalfHearts.Length; i++) heartHalfHearts[i] = 0;
            Array.Clear(heartSlotRevisions, 0, heartSlotRevisions.Length);
            heartStorageRevision = IsClient ? 0u : 1u;
            if (HeartStorageOn()) HeartStorageMirrorToNative();
        }

        private void ResetHeartStorageSession()
        {
            ResetHeartStorageFloor();
            heartRequestCounter = 0;
        }

        private void ResetHeartStorageSlot(byte slot)
        {
            heartHalfHearts[slot] = 0;
            heartTransactions.RemoveWhere(transaction => (byte)(transaction >> 32) == slot);
            foreach (ulong transaction in new List<ulong>(heartStoragePaidDrops.Keys))
                if ((byte)(transaction >> 32) == slot) heartStoragePaidDrops.Remove(transaction);
            heartStorageRevision++;
            if (HeartStorageOn()) SendHeartStorageSlot(slot);
        }

        private void TickHeartStorage(float dt)
        {
            HeartStorageRetryPending();
            if (!HeartStorageOn()) return;
            HeartStorageMirrorToNative();
            if (heartReadyLogged <= 0f)
            {
                heartReadyLogged = Time.unscaledTime;
                LogBoth("Heart storage authority ready | " + DescribeHeartStorage());
            }
        }

        private void HeartStorageRetryPending(bool resend = true)
        {
            if (!IsClient || pendingHeartRequests.Count == 0) return;
            float now = Time.unscaledTime;
            bool canSend = resend && HeartStorageOn() && TransportReady && HasManualPeer;
            foreach (KeyValuePair<uint, PendingHeartRequest> pair in pendingHeartRequests)
            {
                PendingHeartRequest pending = pair.Value;
                if (now - pending.firstSentAt >= HeartRequestTotalTimeout)
                {
                    heartRequestExpired++;
                    expiredHeartRequests.Add(pair.Key);
                    if (pending.packet[4] == MsgHeartWithdraw) coldHeartWithdrawals.Add(pair.Key, pending);
                    continue;
                }
                if (canSend && pending.slot == mySlot && now >= pending.nextRetryAt)
                {
                    pending.nextRetryAt = now + HeartRequestRetryInterval;
                    pending.attempts++;
                    SendWorldPacket(pending.packet, manualPeer);
                }
            }
            foreach (uint transaction in expiredHeartRequests) pendingHeartRequests.Remove(transaction);
            expiredHeartRequests.Clear();
        }

        private void RecoverColdHeartWithdrawals()
        {
            if (!TransportReady || !HasManualPeer) return;
            foreach (PendingHeartRequest pending in coldHeartWithdrawals.Values)
            {
                if (pending.slot != mySlot || pending.recoveryAttempts >= HeartColdRecoveryAttempts) continue;
                pending.recoveryAttempts++;
                SendWorldPacket(pending.packet, manualPeer);
            }
        }

        private string DescribeHeartStorage()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("heart[on=").Append(HeartStorageAuthorityEnabled ? 1 : 0)
                .Append(":dep=").Append(heartDepositsSent).Append(":depOk=").Append(heartDepositsApplied)
                .Append(":depRej=").Append(heartDepositsRejected).Append(":depNoNet=").Append(heartDepositsWithoutNetId)
                .Append(":wd=").Append(heartWithdrawsSent).Append(":wdOk=").Append(heartWithdrawsApplied)
                .Append(":wdRej=").Append(heartWithdrawsRejected).Append(":mirror=").Append(heartMirrorWrites)
                .Append(":delta=").Append(heartUnreportedDeltas).Append(":nativeDep=").Append(heartNativeObservedDeposits)
                .Append(":dup=").Append(heartRequestsDuplicate)
                .Append(":clear=").Append(heartFloorClears).Append(":cast=").Append(heartStateBroadcasts)
                .Append(":bad=").Append(heartStateRejects).Append(":exp=").Append(heartRequestExpired)
                .Append(":pending=").Append(pendingHeartRequests.Count)
                .Append(":coldWithdraw=").Append(coldHeartWithdrawals.Count).Append("]")
                .Append(EtgMultiplayerHeartStorageWire.Describe(heartHalfHearts, heartStorageRevision));
            return sb.ToString();
        }
    }
}
