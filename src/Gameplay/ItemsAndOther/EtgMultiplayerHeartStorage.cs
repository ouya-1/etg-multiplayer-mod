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
        private const float HeartColdRetryInterval = 4f;
        private const int HeartColdBudget = 4;

        private readonly int[] heartHalfHearts = new int[EtgMultiplayerHeartStorageWire.MaxSlots];
        // 远端同一份裁决兼作付款凭据：存入不付款，取出为待兑、创建中、拒绝(0)或已兑(netId)。
        private const int HeartDepositDecision = -2, HeartDropPaid = -1, HeartDropCreating = -3;
        private readonly Dictionary<Guid, Dictionary<uint, int>>[] heartTransactions =
            new Dictionary<Guid, Dictionary<uint, int>>[EtgMultiplayerHeartStorageWire.MaxSlots];
        private sealed class HeartStorageLocalState
        {
            public readonly byte[] heartReceipt = new byte[EtgMultiplayerHeartStorageWire.StorageSingleSize];
            public int heartMirrorWritten = -1;
            public bool heartWritingNative;
            public uint heartStorageRevision;
            public uint heartRequestCounter;
            public long heartDepositsSent, heartDepositsApplied, heartDepositsRejected, heartDepositsWithoutNetId,
                heartWithdrawsSent, heartWithdrawsApplied, heartWithdrawsRejected, heartMirrorWrites,
                heartFloorClears, heartStateBroadcasts, heartStateRejects, heartUnreportedDeltas,
                heartNativeObservedDeposits, heartRequestExpired, heartRequestsDuplicate;
            public float heartReadyLogged;
            public readonly List<uint> heartRetryKeys = new List<uint>(EtgMultiplayerHeartStorageWire.MaxHalfHearts);
            public int heartRetryCursor, heartColdCount;
            // 主机全量组包复用固定四槽 scratch；客户端直接读取已验形状的记录。
            public readonly int[] heartScratchSlots = new int[EtgMultiplayerHeartStorageWire.MaxSlots];
            public readonly int[] heartScratchValues = new int[EtgMultiplayerHeartStorageWire.MaxSlots];
        }
        private readonly HeartStorageLocalState heartStorageLocalState = new HeartStorageLocalState();
        private int heartLocalHalfHearts;
        // 单槽状态按本槽水位接纳；生命周期与整表版本相同，已接纳 full 对齐四槽。
        private readonly uint[] heartSlotRevisions = new uint[EtgMultiplayerHeartStorageWire.MaxSlots];

        private sealed class PendingHeartRequest
        {
            public byte slot;
            public byte[] packet;
            public float firstSentAt;
            public float nextRetryAt;
            public bool cold;
        }

        private readonly Dictionary<uint, PendingHeartRequest> pendingHeartRequests =
            new Dictionary<uint, PendingHeartRequest>();
        private readonly int[] heartWithdrawalDebt = new int[EtgMultiplayerHeartStorageWire.MaxSlots];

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
            __state = plugin != null && plugin.HeartStorageOn() && !plugin.heartStorageLocalState.heartWritingNative
                ? HeartDispenser.CurrentHalfHeartsStored : -1;
        }

        public static void HeartStorageNativeSetPostfix(int __state)
        {
            if (__state < 0) return;
            EtgMultiplayerPlugin plugin = Instance;
            plugin.heartStorageLocalState.heartMirrorWritten = __state;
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
                __state.wasWriting = plugin.heartStorageLocalState.heartWritingNative;
                plugin.heartStorageLocalState.heartWritingNative = true;
            }

            public static void Finalizer(State __state, Exception __exception)
            {
                EtgMultiplayerPlugin plugin = __state.plugin;
                if (plugin == null) return;
                plugin.heartStorageLocalState.heartWritingNative = __state.wasWriting;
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
                heartStorageLocalState.heartDepositsWithoutNetId++;
                return;
            }
            if (!IsClient)
            {
                ApplyHostHeartDeposit(0, netId);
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
            pendingHeartRequests[txn] = pending;
            SendWorldPacket(packet, manualPeer);
            heartStorageLocalState.heartDepositsSent++;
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
            heartStorageLocalState.heartRequestCounter++;
            if (heartStorageLocalState.heartRequestCounter == 0) heartStorageLocalState.heartRequestCounter++;
            return heartStorageLocalState.heartRequestCounter;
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
            if (slot != connection.assignedSlot) { heartStorageLocalState.heartDepositsRejected++; return; }
            uint binding = currentEnvelopeBinding;
            Dictionary<uint, int> ledger = HeartLedger(connection, binding);
            if (ledger == null) return;
            if (ledger.ContainsKey(txn)) heartStorageLocalState.heartRequestsDuplicate++;
            else
            {
                ledger.Add(txn, HeartDepositDecision);
                ApplyHostHeartDeposit(slot, netId);
                SendHeartStorageSlot(slot);
            }
            SendHeartReceipt(slot, txn, binding, connection.handle);
        }

        private void ApplyHostHeartDeposit(byte slot, uint pickupNetId)
        {
            NetPickup entry;
            if (slot >= EtgMultiplayerHeartStorageWire.MaxSlots || pickupNetId == 0
                || !netPickupsById.TryGetValue((int)pickupNetId, out entry) || entry == null || entry.claimed
                || (entry.owner != Guid.Empty && entry.owner != ParticipantForSlot(slot)))
            {
                heartStorageLocalState.heartDepositsRejected++;
                return;
            }
            HealthPickup pickup = entry.pickup as HealthPickup;
            if (pickup == null || pickup.armorAmount > 0 || !(pickup.healAmount > 0f)
                || !HeartDispenser.DispenserOnFloor)
            {
                // 本端本层没有分配器：不动表，回单槽裁决后请求端把镜像写回权威值。
                heartStorageLocalState.heartDepositsRejected++;
                return;
            }
            byte kind = EtgMultiplayerHeartStorageWire.HeartKindFor(pickup.healAmount);
            if (heartHalfHearts[slot] >= EtgMultiplayerHeartStorageWire.MaxHalfHearts)
            {
                heartStorageLocalState.heartDepositsRejected++;
                return;
            }
            try { CommitHostPickup(entry, HeartNoGrantee); }
            catch (Exception e) { LogBoth("Heart deposit removal failed: " + e.Message); }
            if (!entry.claimed) { heartStorageLocalState.heartDepositsRejected++; return; }
            CreditHostHeartStorage(slot, EtgMultiplayerHeartStorageWire.UnitsFor(kind));
            LogBoth("Heart deposit applied slot=" + slot + " kind=" + kind + " value=" + heartHalfHearts[slot]
                + " netId=" + pickupNetId);
        }

        private bool CreditHostHeartStorage(byte slot, int units)
        {
            int before = heartHalfHearts[slot];
            int after = EtgMultiplayerHeartStorageWire.ClampAdd(before, units);
            if (after <= before)
            {
                heartStorageLocalState.heartDepositsRejected++;   // 槽位满（255）：明确拒绝，不回绕
                return false;
            }
            heartHalfHearts[slot] = after;
            heartStorageLocalState.heartStorageRevision++;
            heartStorageLocalState.heartDepositsApplied++;
            return true;
        }

        private void HandleHeartWithdrawPacket(byte[] packet, Peer connection)
        {
            if (IsClient || !hosting || connection == null || connection.assignedSlot <= 0) return;
            if (!HeartStorageOn()) return;
            byte slot;
            uint txn;
            if (!EtgMultiplayerHeartStorageWire.ReadWithdraw(packet, ProtocolRevision, out slot, out txn)) return;
            if (slot != connection.assignedSlot) { heartStorageLocalState.heartWithdrawsRejected++; return; }
            uint binding = currentEnvelopeBinding;
            Dictionary<uint, int> ledger = HeartLedger(connection, binding);
            if (ledger == null) return;
            if (ledger.ContainsKey(txn))
            {
                heartStorageLocalState.heartRequestsDuplicate++;
                SendHeartReceipt(slot, txn, binding, connection.handle);
                return;
            }
            int before = heartHalfHearts[slot];
            int after = EtgMultiplayerHeartStorageWire.ClampRemove(before);
            if (after == before) heartStorageLocalState.heartWithdrawsRejected++;
            else heartStorageLocalState.heartWithdrawsApplied++;
            heartHalfHearts[slot] = after;
            heartStorageLocalState.heartStorageRevision++;
            ledger.Add(txn, after < before ? HeartDropPaid : 0);
            SendHeartStorageSlot(slot);
            SendHeartReceipt(slot, txn, binding, connection.handle);
            LogBoth("Heart withdraw slot=" + slot + " before=" + before + " after=" + after
                + " txn=" + txn + (after == before ? " (refused: empty)" : ""));
        }

        // 表值仍广播；只有请求端收到带事务号的回执，封套回显本次请求的 binding。
        private void SendHeartReceipt(byte slot, uint txn, uint binding, PeerHandle target)
        {
            if (!IsWorldSessionEnvelopeReady()) return;
            EtgMultiplayerHeartStorageWire.WriteStorageSlot(heartStorageLocalState.heartReceipt, ProtocolRevision,
                heartStorageLocalState.heartStorageRevision, slot, heartHalfHearts[slot], txn);
            // 发送前复制进独占封套，不保留 scratch。
            SendWrappedPoseForOrigin(heartStorageLocalState.heartReceipt, CurrentWorldFloor(), binding, target);
        }

        private void SendHeartStorageSlot(byte slot)
        {
            if (IsClient || !hosting) return;
            int value = slot < EtgMultiplayerHeartStorageWire.MaxSlots ? heartHalfHearts[slot] : 0;
            byte[] packet = EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, heartStorageLocalState.heartStorageRevision,
                slot, value);
            BroadcastWorldPacket(packet);
            heartStorageLocalState.heartStateBroadcasts++;
        }

        private void SendHeartStorageFull()
        {
            if (!HeartStorageOn() || IsClient || !hosting) return;
            for (int i = 0; i < heartStorageLocalState.heartScratchSlots.Length; i++)
            {
                heartStorageLocalState.heartScratchSlots[i] = i;
                heartStorageLocalState.heartScratchValues[i] = heartHalfHearts[i];
            }
            byte[] packet = EtgMultiplayerHeartStorageWire.BuildStorage(ProtocolRevision, heartStorageLocalState.heartStorageRevision,
                EtgMultiplayerHeartStorageWire.MaxSlots, heartStorageLocalState.heartScratchSlots, heartStorageLocalState.heartScratchValues, true);
            BroadcastWorldPacket(packet);
            heartStorageLocalState.heartStateBroadcasts++;
        }

        // ------------------------------------------------------------------ 客户端：状态包
        private void HandleHeartStoragePacket(byte[] data)
        {
            if (!IsClient || !HeartStorageOn()) return;
            if (!EtgMultiplayerHeartStorageWire.IsStorageShape(data, ProtocolRevision)) { heartStorageLocalState.heartStateRejects++; return; }
            uint revision = BitConverter.ToUInt32(data, EtgMultiplayerHeartStorageWire.StorageRevisionOffset);
            bool full = (data[EtgMultiplayerHeartStorageWire.StorageFlagsOffset]
                & EtgMultiplayerHeartStorageWire.StorageFlagFull) != 0;
            if (!full)
            {
                // 裁决关联独立于状态接纳：陈旧/同版本回复仍能确认其原事务，不清别槽或新事务。
                byte slot = data[EtgMultiplayerHeartStorageWire.StorageRecordsOffset];
                uint txn = BitConverter.ToUInt32(data, EtgMultiplayerHeartStorageWire.StorageTxnOffset);
                if (txn != 0 && !CurrentHeartOrDropReceipt()) return;
                PendingHeartRequest pending;
                if (txn != 0 && slot == mySlot && pendingHeartRequests.TryGetValue(txn, out pending) && pending.slot == slot)
                {
                    pendingHeartRequests.Remove(txn);
                    if (pending.cold) heartStorageLocalState.heartColdCount--;
                    if (pending.packet[4] == MsgHeartWithdraw) heartWithdrawalDebt[slot]--;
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
            if (unchecked((int)(revision - heartStorageLocalState.heartStorageRevision)) > 0) heartStorageLocalState.heartStorageRevision = revision;
            if (verboseLogs)
                LogBoth("Heart storage state rev=" + revision + " full=" + (full ? 1 : 0)
                    + " | " + DescribeHeartStorage());
        }

        private bool CurrentHeartOrDropReceipt()
        {
            if (currentEnvelopeBinding == 0) return false;
            if (currentEnvelopeBinding == localOriginBinding) return true;
            // 旧 C402 主机只用自身 binding 发回执；不接受其他/已退役的客户 binding。
            Peer host;
            return remotePlayers.TryGetValue(0, out host) && RemoteIdentityAdmitted(0, currentEnvelopeBinding, host);
        }

        // Hello 已核定进程。重连换 binding 仍认原付款，重启换进程不复用旧 txn。
        private Dictionary<uint, int> HeartLedger(Peer peer, uint binding)
        {
            if (binding == 0 || binding != peer.originBinding || peer.processIdentity == Guid.Empty) return null;
            int slot = peer.assignedSlot;
            Dictionary<Guid, Dictionary<uint, int>> processes = heartTransactions[slot];
            if (processes == null)
                heartTransactions[slot] = processes = new Dictionary<Guid, Dictionary<uint, int>>();
            Dictionary<uint, int> ledger;
            if (!processes.TryGetValue(peer.processIdentity, out ledger))
                processes.Add(peer.processIdentity, ledger = new Dictionary<uint, int>());
            return ledger;
        }

        // ------------------------------------------------------------------ 观测环 + 镜像
        private void HeartStorageReconcileNative()
        {
            int observed = HeartDispenser.CurrentHalfHeartsStored;
            if (heartStorageLocalState.heartMirrorWritten < 0) { heartStorageLocalState.heartMirrorWritten = observed; return; }   // 首帧建立基线
            int delta = observed - heartStorageLocalState.heartMirrorWritten;
            if (delta == 0) return;
            heartStorageLocalState.heartUnreportedDeltas++;
            heartStorageLocalState.heartMirrorWritten = observed;
            if (delta < 0)
            {
                heartLastNativeWithdrawTxn = 0;
                int localUsed = IsClient ? Math.Min(heartLocalHalfHearts, -delta) : 0;
                heartLocalHalfHearts -= localUsed;
                for (int unit = localUsed; unit < -delta; unit++) RequestHeartWithdraw();
                return;
            }
            // 正 delta：本端出现了"没被拦下的存入"（只可能发生在尚未登记为网络拾取物的地面心上）。
            heartStorageLocalState.heartNativeObservedDeposits++;
            if (IsClient) heartLocalHalfHearts = EtgMultiplayerHeartStorageWire.ClampAdd(heartLocalHalfHearts, delta);
            else
            {
                if (HeartDispenser.DispenserOnFloor && CreditHostHeartStorage(0, delta)) SendHeartStorageSlot(0);
            }
        }

        // 取出上行：本端静态已经按原生减了 1（原生体自己减的），这条上行让主机也减 1。
        private void RequestHeartWithdraw()
        {
            if (IsClient && heartWithdrawalDebt[mySlot] >= EtgMultiplayerHeartStorageWire.MaxHalfHearts)
            {
                heartLastNativeWithdrawTxn = 0;
                return;
            }
            uint txn = NextHeartTxn();
            heartLastNativeWithdrawTxn = txn;
            if (!IsClient)
            {
                int before = heartHalfHearts[0];
                int after = EtgMultiplayerHeartStorageWire.ClampRemove(before);
                if (after == before) heartStorageLocalState.heartWithdrawsRejected++;
                else heartStorageLocalState.heartWithdrawsApplied++;
                heartHalfHearts[0] = after;
                heartStorageLocalState.heartStorageRevision++;
                heartStoragePaidDrops[txn] = after < before ? HeartDropPaid : 0;
                SendHeartStorageSlot(0);
                return;
            }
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
                heartStorageLocalState.heartWithdrawsSent++;
            }
        }

        // 本端那一槽的权威值 → 原生静态（动画 / 小地图 / 原生门禁都读它）。
        private void HeartStorageMirrorToNative()
        {
            int slot = LocalHeartSlot();
            if (slot < 0 || slot >= EtgMultiplayerHeartStorageWire.MaxSlots) return;
            int authoritative = EtgMultiplayerHeartStorageWire.ClampSlot(heartHalfHearts[slot]);
            if (IsClient) authoritative -= heartWithdrawalDebt[slot];
            authoritative = EtgMultiplayerHeartStorageWire.ClampAdd(Math.Max(0, authoritative), heartLocalHalfHearts);
            if (heartStorageLocalState.heartMirrorWritten == authoritative
                && HeartDispenser.CurrentHalfHeartsStored == authoritative) return;
            bool wasWriting = heartStorageLocalState.heartWritingNative;
            heartStorageLocalState.heartWritingNative = true;
            try { HeartDispenser.CurrentHalfHeartsStored = authoritative; }
            finally { heartStorageLocalState.heartWritingNative = wasWriting; }
            heartStorageLocalState.heartMirrorWritten = authoritative;
            heartStorageLocalState.heartMirrorWrites++;
        }

        // ------------------------------------------------------------------ 每层清零 + tick
        private void OnHeartFloorCleared()
        {
            heartStorageLocalState.heartFloorClears++;
            HeartStorageMirrorToNative();
        }

        private void ResetHeartStorageFloor()
        {
            heartStorageLocalState.heartMirrorWritten = 0;
            heartLocalHalfHearts = 0;
            heartLastNativeWithdrawTxn = 0;
            pendingHeartRequests.Clear();
            heartStorageLocalState.heartColdCount = heartStorageLocalState.heartRetryCursor = 0;
            Array.Clear(heartWithdrawalDebt, 0, heartWithdrawalDebt.Length);
            Array.Clear(heartTransactions, 0, heartTransactions.Length);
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
            heartStorageLocalState.heartStorageRevision = IsClient ? 0u : 1u;
            if (HeartStorageOn()) HeartStorageMirrorToNative();
        }

        private void ResetHeartStorageSession()
        {
            ResetHeartStorageFloor();
            heartStorageLocalState.heartRequestCounter = 0;
        }

        private void ResetHeartStorageSlot(byte slot)
        {
            heartHalfHearts[slot] = 0;
            heartTransactions[slot] = null;
            heartStorageLocalState.heartStorageRevision++;
            if (HeartStorageOn()) SendHeartStorageSlot(slot);
        }

        private void TickHeartStorage(float dt)
        {
            HeartStorageRetryPending();
            if (!HeartStorageOn()) return;
            HeartStorageMirrorToNative();
            if (heartStorageLocalState.heartReadyLogged <= 0f)
            {
                heartStorageLocalState.heartReadyLogged = Time.unscaledTime;
                LogBoth("Heart storage authority ready | " + DescribeHeartStorage());
            }
        }

        private void HeartStorageRetryPending()
        {
            if (!IsClient || pendingHeartRequests.Count == 0) return;
            float now = Time.unscaledTime;
            bool canSend = HeartStorageOn() && TransportReady && HasManualPeer;
            // 取出最多欠 255 笔；5 秒后仍复用原包低频对账，直到收到原事务回执。
            // 快照使发送中的回执可以安全摘表；全量状态包不触发额外重试。
            heartStorageLocalState.heartRetryKeys.Clear();
            foreach (uint txn in pendingHeartRequests.Keys) heartStorageLocalState.heartRetryKeys.Add(txn);
            int count = heartStorageLocalState.heartRetryKeys.Count;
            int start = heartStorageLocalState.heartRetryCursor % count, coldBudget = HeartColdBudget;
            for (int i = 0; i < count; i++)
            {
                int index = (start + i) % count;
                uint txn = heartStorageLocalState.heartRetryKeys[index];
                PendingHeartRequest pending;
                if (!pendingHeartRequests.TryGetValue(txn, out pending)) continue;
                if (!pending.cold && now - pending.firstSentAt >= HeartRequestTotalTimeout)
                {
                    heartStorageLocalState.heartRequestExpired++;
                    if (pending.packet[4] != MsgHeartWithdraw)
                    {
                        pendingHeartRequests.Remove(txn);
                        continue;
                    }
                    pending.cold = true;
                    heartStorageLocalState.heartColdCount++;
                }
                if (!canSend || pending.slot != mySlot || now < pending.nextRetryAt) continue;
                if (pending.cold)
                {
                    if (coldBudget == 0) continue;
                    coldBudget--;
                    heartStorageLocalState.heartRetryCursor = index + 1;
                }
                pending.nextRetryAt = now + (pending.cold ? HeartColdRetryInterval : HeartRequestRetryInterval);
                SendWorldPacket(pending.packet, manualPeer);
            }
        }

        private string DescribeHeartStorage()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("heart[on=").Append(HeartStorageAuthorityEnabled ? 1 : 0)
                .Append(":dep=").Append(heartStorageLocalState.heartDepositsSent).Append(":depOk=").Append(heartStorageLocalState.heartDepositsApplied)
                .Append(":depRej=").Append(heartStorageLocalState.heartDepositsRejected).Append(":depNoNet=").Append(heartStorageLocalState.heartDepositsWithoutNetId)
                .Append(":wd=").Append(heartStorageLocalState.heartWithdrawsSent).Append(":wdOk=").Append(heartStorageLocalState.heartWithdrawsApplied)
                .Append(":wdRej=").Append(heartStorageLocalState.heartWithdrawsRejected).Append(":mirror=").Append(heartStorageLocalState.heartMirrorWrites)
                .Append(":delta=").Append(heartStorageLocalState.heartUnreportedDeltas).Append(":nativeDep=").Append(heartStorageLocalState.heartNativeObservedDeposits)
                .Append(":dup=").Append(heartStorageLocalState.heartRequestsDuplicate)
                .Append(":clear=").Append(heartStorageLocalState.heartFloorClears).Append(":cast=").Append(heartStorageLocalState.heartStateBroadcasts)
                .Append(":bad=").Append(heartStorageLocalState.heartStateRejects).Append(":exp=").Append(heartStorageLocalState.heartRequestExpired)
                .Append(":pending=").Append(pendingHeartRequests.Count - heartStorageLocalState.heartColdCount)
                .Append(":coldWithdraw=").Append(heartStorageLocalState.heartColdCount).Append("]")
                .Append(EtgMultiplayerHeartStorageWire.Describe(heartHalfHearts, heartStorageLocalState.heartStorageRevision));
            return sb.ToString();
        }
    }
}
