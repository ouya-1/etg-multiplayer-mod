using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // ============================================================================================
    // P5-11 生命分配器（HealthDispenser）—— 插件侧（主机权威 + 每端镜像）。
    //
    // 现状真问题（这是本项存在的理由）：`src/EtgMultiplayerWorldLoot.cs` 的 `WorldHeartStoragePrefix`
    // 对**网络化地面心**一律 `EquipmentPickupPrefix(...) + return false` ⇒ 原生 `HealthPickup.Interact`
    // 的存入分支（`decompiled/HealthPickup.cs:281-297`）**永不执行** ⇒ 静态计数恒为 0
    // ⇒ "取出"（`HeartDispenser.cs:116-133`）与"空瓶装瓶"（`EmptyBottleItem.cs:292-308`）都不可达
    // ⇒ 整条分配器机制在 4P 下是死的。
    //
    // 本模块的形状：
    //   1) **权威表在主机**：4 个 `int`（每槽 0..255 半心），槽位 = 玩家槽位（0 主机 / 1..3 客户端）。
    //      消息三条（0x98 状态、0x99 存入、0x9A 取出），形状/校验/钳制的真源在
    //      `EtgMultiplayerHeartStorageWire`（Unity-free，可离线断言）。
    //   2) **存入走上行**（`WorldHeartStoragePrefix` 的新分支）：拦截之后**不跑**原生本地存入，
    //      而是带 `pickupNetId` 上行 → 主机加表 + **复用既有权威移除**（`CommitHostPickup(entry, 255)`：
    //      winner = 255 = "无受让人" ⇒ 四端只移除、不发放任何收益；`src/EtgMultiplayerPickups.cs:531-546`
    //      的既有广播与 `NetPickup` 账本被完整复用，不新造移除语义）。
    //   3) **取出**：原生 `HeartDispenser.Interact` 只看本端静态。本模块把**本端自己那一槽**的权威值
    //      每帧镜像进 `HeartDispenser.CurrentHalfHeartsStored`（setter 是 public static，`HeartDispenser.cs:23-33`）
    //      ⇒ 静态 > 0 就等于"主机说过 > 0"（取出天然是**先申请后执行**：镜像本身就是许可）。
    //      本端任何路径造成的静态净变化再经**观测环**上报（见下），主机扣表后广播新值。
    //   4) **每层清零**照原生信号做：`HeartDispenser.ClearPerLevelData()` 的 postfix（`HeartDispenser.cs:35-39`，
    //      由 `GameManager.ClearPerLevelData()` 在换层时调用）⇒ 主机清 4 槽并广播一次全量（离线断言 6）。
    //
    // 为什么用"观测环"而不是只挂 `HeartDispenser.Interact` 的 postfix（这是对设计包 §5.3 的两处改进）：
    //   · 设计包自己列出**第二消费方** `EmptyBottleItem.cs:292-308`（空瓶直接扣静态，**不经过** `Interact`）
    //     ⇒ 只挂 `Interact` 必然漏掉它；而 `HealthPickup.Interact` 的存入也不是唯一写入点。
    //   · `Interact` 的"扣 1"与"满血时不扣"是同一个原生分支（`:117-133`），postfix 只能靠比对前后值判断，
    //     本质上就是一次净变化观测 —— 那么把观测放在 tick 里、覆盖**所有**写入者，是同一件事的更完整版本。
    //   观测环（每帧）：`observed = CurrentHalfHeartsStored; delta = observed - 本端上次写入值`。
    //     delta < 0 ⇒ 本端少了几颗半心（取出/空瓶）⇒ 每次半心一条 0x9A（有界，超出当帧记拒绝）；
    //     delta > 0 ⇒ 本端多出几颗（**没被拦下的**原生存入）⇒ 带 `pickupNetId = 0` 上报
    //       （0 表示"本端已经自己销毁了那枚心"，主机只加表、不做移除；该情形只可能发生在
    //      "尚未被登记为网络拾取物"的地面心上，见 `heartDepositsWithoutNetId` 计数与 §5.6 的"次坏"口径）。
    //   随后镜像把静态写回权威值 ⇒ 本端的落后窗口只有一次往返（离线断言 8 断的就是"再读镜像仍是 1、不会双重扣"）。
    // ============================================================================================
    public partial class EtgMultiplayerPlugin
    {
        // 开关（设计包 §5.6：需要 feature gate，默认关；由
        // `Config.Bind("Gameplay","HeartStorageAuthority",false,…)` 打开）。
        // 关掉时：`WorldHeartStoragePrefix` 与非存在这条分支逐字节相同、静态一律不镜像。
        public static bool HeartStorageAuthorityEnabled = false;

        private const byte MsgHeartStorage = EtgMultiplayerHeartStorageWire.MsgStorage;
        private const byte MsgHeartDeposit = EtgMultiplayerHeartStorageWire.MsgDeposit;
        private const byte MsgHeartWithdraw = EtgMultiplayerHeartStorageWire.MsgWithdraw;
        // `CommitHostPickup` 的"无受让人"槽位：`HandlePickupRemove` 接受 255（`:836`），
        // `FinishClientPickupOutcome` 的 `mine = slot <= MaxPeers` 因此为假 ⇒ 四端只移除、不发放收益
        // （`src/EtgMultiplayerPickups.cs:902-917`）。
        private const byte HeartNoGrantee = 255;
        private const float HeartRequestRetryInterval = 0.35f;
        private const float HeartRequestTotalTimeout = 5f;
        private const int MaxHeartDeltaPerTick = 8;   // 单帧最多上报多少颗半心的净变化（超出记钳制）

        private readonly int[] heartHalfHearts = new int[EtgMultiplayerHeartStorageWire.MaxSlots];
        // 主机侧的幂等闸门：每槽位记住最近 `HeartTxnMemory` 个**已应用**的事务号。客户端在状态包
        // 丢失时会按 `HeartRequestRetryInterval` 重发**同一条**请求（`heartRequestExpired` 那条链），
        // 主机没有这层记忆就会把同一次存入/取出算两遍——取出那条曾经真的把槽掏空（一次取 1 颗
        // 半心 = 扣掉 5s/0.35s ≈ 14 次）。有界：MaxSlots × 8 个 u32，换层/换局清空。
        private const int HeartTxnMemory = 8;
        private readonly uint[] heartTxnRing = new uint[EtgMultiplayerHeartStorageWire.MaxSlots * HeartTxnMemory];
        private readonly int[] heartTxnRingAt = new int[EtgMultiplayerHeartStorageWire.MaxSlots];
        private int heartMirrorWritten = -1;
        private uint heartStorageRevision;
        private uint heartRequestCounter;
        private UnityEngine.Object heartFloorDungeon;
        private long heartDepositsSent, heartDepositsApplied, heartDepositsRejected, heartDepositsWithoutNetId,
            heartWithdrawsSent, heartWithdrawsApplied, heartWithdrawsRejected, heartMirrorWrites,
            heartFloorClears, heartStateBroadcasts, heartStateRejects, heartUnreportedDeltas,
            heartNativeObservedDeposits, heartRequestExpired, heartDeltaClamped, heartRequestsDuplicate;
        private float heartReadyLogged;

        private sealed class PendingHeartRequest
        {
            public uint txn;
            public byte slot;
            public bool withdraw;
            public int expected;       // 期望的权威值（存入 = 旧值 + 单位数；取出 = 旧值 - 1）
            public byte[] packet;
            public float firstSentAt;
            public float nextRetryAt;
            public int attempts;
        }

        private readonly Dictionary<uint, PendingHeartRequest> pendingHeartRequests =
            new Dictionary<uint, PendingHeartRequest>();
        // 同一对 scratch 数组被"全量组包"与"收包解槽"复用（两者分居主机/客户端，不会同时跑）。
        private readonly int[] heartScratchSlots = new int[EtgMultiplayerHeartStorageWire.MaxSlots];
        private readonly int[] heartScratchValues = new int[EtgMultiplayerHeartStorageWire.MaxSlots];

        private int LocalHeartSlot()
        {
            return IsClient ? mySlot : 0;
        }

        private bool HeartStorageOn()
        {
            return HeartStorageAuthorityEnabled && sessionStarted;
        }

        // ------------------------------------------------------------------ 挂点
        private void InstallHeartStorageHooks(Harmony harmony)
        {
            // 每层清零的原生信号（`GameManager.ClearPerLevelData()` 调它；`HeartDispenser.cs:35-39`）。
            MethodInfo clear = AccessTools.Method(typeof(HeartDispenser), "ClearPerLevelData", Type.EmptyTypes);
            if (clear != null)
                harmony.Patch(clear, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("HeartDispenserClearPostfix")));
            LogBoth("Heart storage hooks applied (authority=" + (HeartStorageAuthorityEnabled ? 1 : 0)
                + "): the dispenser table is host-authoritative; the native static is a per-end mirror.");
        }

        public static void HeartDispenserClearPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.HeartStorageOn()) return;
            plugin.OnHeartFloorCleared();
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
            if (player.healthHaver.GetCurrentHealthPercentage() < 1f) return false;
            return true;
        }

        private void RequestHeartDeposit(HealthPickup pickup, PlayerController player)
        {
            byte kind = EtgMultiplayerHeartStorageWire.HeartKindFor(pickup.healAmount);
            uint netId = HeartPickupNetId(pickup);
            if (netId == 0) heartDepositsWithoutNetId++;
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
            pending.txn = txn;
            pending.slot = mySlot;
            pending.withdraw = false;
            pending.expected = EtgMultiplayerHeartStorageWire.ClampAdd(heartHalfHearts[mySlot],
                EtgMultiplayerHeartStorageWire.UnitsFor(kind));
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
            // 幂等闸门：同 (slot, txn) 只应用一次。重发（状态包丢了）命中时只回当前权威值——
            // 那正是重发方需要的那条状态，而表不再动第二次。
            if (HeartTxnSeen(slot, txn)) { heartRequestsDuplicate++; SendHeartStorageSlot(slot); return; }
            HeartTxnRecord(slot, txn);
            ApplyHostHeartDeposit(slot, kind, netId);
            SendHeartStorageSlot(slot);
        }

        private void ApplyHostHeartDeposit(byte slot, byte kind, uint pickupNetId)
        {
            if (slot >= EtgMultiplayerHeartStorageWire.MaxSlots) { heartDepositsRejected++; return; }
            if (!HeartDispenser.DispenserOnFloor)
            {
                // 本端本层没有分配器：不动表（请求方那端会在超时后把镜像写回权威值）。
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
            if (pickupNetId != 0) RemoveDepositedGroundHeart(pickupNetId, slot);
            heartDepositsApplied++;
            LogBoth("Heart deposit applied slot=" + slot + " kind=" + kind + " value=" + after
                + " netId=" + pickupNetId);
        }

        private void RemoveDepositedGroundHeart(uint netId, byte slot)
        {
            try
            {
                NetPickup entry;
                if (!netPickupsById.TryGetValue((int)netId, out entry) || entry == null) return;
                if (entry.claimed) return;
                // `HeartNoGrantee = 255` 让 `CommitHostPickup` 走 `UnregisterPickup(entry, false)`：
                // 本机那一份地面心被销毁、`MsgPickupRemove` 广播出去、`pickupOutcomes` 记成
                // "无受让人" ⇒ 四端只移除、一个收益都不发放（`FinishClientPickupOutcome` 的
                // `mine = slot <= MaxPeers` 为假，`src/EtgMultiplayerPickups.cs:902-917`）。
                CommitHostPickup(entry, HeartNoGrantee);
            }
            catch (Exception e) { LogBoth("Heart deposit removal failed: " + e.Message); }
        }

        private void HandleHeartWithdrawPacket(byte[] packet, Peer connection)
        {
            if (IsClient || !hosting || connection == null || connection.assignedSlot <= 0) return;
            if (!HeartStorageOn()) return;
            byte slot;
            uint txn;
            if (!EtgMultiplayerHeartStorageWire.ReadWithdraw(packet, ProtocolRevision, out slot, out txn)) return;
            if (slot != connection.assignedSlot) { heartWithdrawsRejected++; return; }
            if (HeartTxnSeen(slot, txn)) { heartRequestsDuplicate++; SendHeartStorageSlot(slot); return; }
            HeartTxnRecord(slot, txn);
            int before = heartHalfHearts[slot];
            int after = EtgMultiplayerHeartStorageWire.ClampRemove(before);
            if (after == before) heartWithdrawsRejected++;
            else heartWithdrawsApplied++;
            heartHalfHearts[slot] = after;
            heartStorageRevision++;
            // 无论接受还是拒绝都回一条单槽状态：请求端据此区分"扣成功"与"主机没有可扣的"
            // （值不变 = 拒绝 ⇒ 本端把镜像写回权威值，离线断言 8 的第二半）。
            SendHeartStorageSlot(slot);
            LogBoth("Heart withdraw slot=" + slot + " before=" + before + " after=" + after
                + " txn=" + txn + (after == before ? " (refused: empty)" : ""));
        }

        private void SendHeartStorageSlot(byte slot)
        {
            if (IsClient || !hosting) return;
            int value = slot < EtgMultiplayerHeartStorageWire.MaxSlots ? heartHalfHearts[slot] : 0;
            byte[] packet = EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, heartStorageRevision,
                slot, value);
            BroadcastWorldPacket(packet);
            heartStateBroadcasts++;
        }

        private void SendHeartStorageFull()
        {
            if (IsClient || !hosting) return;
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
            uint revision;
            bool full;
            for (int i = 0; i < heartScratchSlots.Length; i++)
            {
                heartScratchSlots[i] = -1;
                heartScratchValues[i] = -1;
            }
            // 逐槽读出（`ReadStorage` 要求调用方给的数组足够长；这里用一个"发送槽位"的临时表）。
            if (!EtgMultiplayerHeartStorageWire.IsStorageShape(data, ProtocolRevision)) { heartStateRejects++; return; }
            revision = BitConverter.ToUInt32(data, EtgMultiplayerHeartStorageWire.StorageRevisionOffset);
            full = (data[EtgMultiplayerHeartStorageWire.StorageFlagsOffset]
                & EtgMultiplayerHeartStorageWire.StorageFlagFull) != 0;
            if (!full && unchecked((int)(revision - heartStorageRevision)) <= 0) return;   // 陈旧
            int count = data[EtgMultiplayerHeartStorageWire.StorageCountOffset];
            for (int i = 0; i < count; i++)
            {
                int at = EtgMultiplayerHeartStorageWire.StorageRecordsOffset
                    + i * EtgMultiplayerHeartStorageWire.StorageRecordSize;
                int slot = data[at];
                if (slot < 0 || slot >= EtgMultiplayerHeartStorageWire.MaxSlots) { heartStateRejects++; return; }
                heartScratchSlots[i] = slot;
                heartScratchValues[i] = data[at + 1];
            }
            heartStorageRevision = revision;
            for (int i = 0; i < count; i++)
            {
                if (heartScratchSlots[i] < 0) continue;
                int previous = heartHalfHearts[heartScratchSlots[i]];
                heartHalfHearts[heartScratchSlots[i]] = heartScratchValues[i];
                HeartStorageResolvePending((byte)heartScratchSlots[i], previous, heartScratchValues[i]);
            }
            LogBoth("Heart storage state rev=" + revision + " full=" + (full ? 1 : 0)
                + " | " + DescribeHeartStorage());
        }

        // 幂等闸门的两个操作（有界：每槽位 8 个 u32 的环形缓冲，O(8) 扫描）。
        private bool HeartTxnSeen(byte slot, uint txn)
        {
            if (txn == 0 || slot >= EtgMultiplayerHeartStorageWire.MaxSlots) return false;
            int baseAt = slot * HeartTxnMemory;
            for (int i = 0; i < HeartTxnMemory; i++)
                if (heartTxnRing[baseAt + i] == txn) return true;
            return false;
        }

        private void HeartTxnRecord(byte slot, uint txn)
        {
            if (txn == 0 || slot >= EtgMultiplayerHeartStorageWire.MaxSlots) return;
            int baseAt = slot * HeartTxnMemory;
            heartTxnRing[baseAt + heartTxnRingAt[slot]] = txn;
            heartTxnRingAt[slot] = (heartTxnRingAt[slot] + 1) % HeartTxnMemory;
        }

        // 换层 / 换局：事务号记忆必须清空（换层后同一槽位的 txn 计数器从本端继续，但语义已变）。
        private void HeartTxnReset()
        {
            for (int i = 0; i < heartTxnRing.Length; i++) heartTxnRing[i] = 0;
            for (int i = 0; i < heartTxnRingAt.Length; i++) heartTxnRingAt[i] = 0;
        }

        // 请求端的分辨：值变成了期望值 ⇒ 接受；值回到旧值 ⇒ 主机拒绝（把镜像写回权威值）。
        // 存入与取出**共用这一条判据**：主机应用后的槽值恒等于本端算出的 `expected`
        // （存入 = `ClampAdd(before, units)`、取出 = `ClampRemove(before)`，见两个请求函数）。
        // 此前取出被 `!pending.withdraw` 挡在门外 ⇒ 取出请求**永不出队** ⇒ 每 0.35s 重发到 5s 超时，
        // 而主机当时没有 txn 去重 ⇒ 每发一次再扣 1（取一颗半心会把该槽掏空）。
        private void HeartStorageResolvePending(byte slot, int previous, int value)
        {
            List<uint> done = null;
            foreach (KeyValuePair<uint, PendingHeartRequest> pair in pendingHeartRequests)
            {
                PendingHeartRequest pending = pair.Value;
                if (pending.slot != slot) continue;
                bool accepted = value == pending.expected && value != previous;
                bool refused = value == previous;   // 值没变 = 主机拒绝（槽位已满 / 没有可取的心）
                if (!accepted && !refused) continue;
                if (done == null) done = new List<uint>();
                done.Add(pair.Key);
            }
            if (done == null) return;
            for (int i = 0; i < done.Count; i++) pendingHeartRequests.Remove(done[i]);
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
                int units = -delta;
                if (units > MaxHeartDeltaPerTick) { units = MaxHeartDeltaPerTick; heartDeltaClamped++; }
                for (int i = 0; i < units; i++) RequestHeartWithdraw();
                return;
            }
            // 正 delta：本端出现了"没被拦下的存入"（只可能发生在尚未登记为网络拾取物的地面心上）。
            heartNativeObservedDeposits++;
            if (IsClient) RequestHeartDepositDelta(delta);
            else
            {
                byte kind = delta >= 2 ? EtgMultiplayerHeartStorageWire.DepositWholeHeart
                    : EtgMultiplayerHeartStorageWire.DepositHalfHeart;
                ApplyHostHeartDeposit(0, kind, 0u);
                SendHeartStorageSlot(0);
            }
        }

        // 取出上行：本端静态已经按原生减了 1（原生体自己减的），这条上行让主机也减 1。
        private void RequestHeartWithdraw()
        {
            if (!IsClient)
            {
                int before = heartHalfHearts[0];
                int after = EtgMultiplayerHeartStorageWire.ClampRemove(before);
                if (after == before) heartWithdrawsRejected++;
                else heartWithdrawsApplied++;
                heartHalfHearts[0] = after;
                heartStorageRevision++;
                SendHeartStorageSlot(0);
                return;
            }
            if (!TransportReady || !HasManualPeer) return;
            uint txn = NextHeartTxn();
            byte[] packet = EtgMultiplayerHeartStorageWire.BuildWithdraw(ProtocolRevision, mySlot, txn);
            PendingHeartRequest pending = new PendingHeartRequest();
            pending.txn = txn;
            pending.slot = mySlot;
            pending.withdraw = true;
            pending.expected = EtgMultiplayerHeartStorageWire.ClampRemove(heartHalfHearts[mySlot]);
            pending.packet = packet;
            pending.firstSentAt = Time.unscaledTime;
            pending.nextRetryAt = Time.unscaledTime + HeartRequestRetryInterval;
            pending.attempts = 1;
            pendingHeartRequests[txn] = pending;
            SendWorldPacket(packet, manualPeer);
            heartWithdrawsSent++;
        }

        // 非网络化地面心的原生存入（本端已经销毁了那枚心）：带 netId = 0 上报（主机只加表，不移除）。
        private void RequestHeartDepositDelta(int delta)
        {
            byte kind = delta >= 2 ? EtgMultiplayerHeartStorageWire.DepositWholeHeart
                : EtgMultiplayerHeartStorageWire.DepositHalfHeart;
            uint txn = NextHeartTxn();
            byte[] packet = EtgMultiplayerHeartStorageWire.BuildDeposit(ProtocolRevision, mySlot, kind, txn, 0u);
            PendingHeartRequest pending = new PendingHeartRequest();
            pending.txn = txn;
            pending.slot = mySlot;
            pending.withdraw = false;
            pending.expected = EtgMultiplayerHeartStorageWire.ClampAdd(heartHalfHearts[mySlot],
                EtgMultiplayerHeartStorageWire.UnitsFor(kind));
            pending.packet = packet;
            pending.firstSentAt = Time.unscaledTime;
            pending.nextRetryAt = Time.unscaledTime + HeartRequestRetryInterval;
            pending.attempts = 1;
            pendingHeartRequests[txn] = pending;
            SendWorldPacket(packet, manualPeer);
            heartDepositsSent++;
            heartDepositsWithoutNetId++;
            LogBoth("Heart deposit reported without netId (native local deposit) delta=" + delta + " txn=" + txn);
        }

        // 本端那一槽的权威值 → 原生静态（动画 / 小地图 / 原生门禁都读它）。
        private void HeartStorageMirrorToNative()
        {
            int slot = LocalHeartSlot();
            if (slot < 0 || slot >= EtgMultiplayerHeartStorageWire.MaxSlots) return;
            int authoritative = EtgMultiplayerHeartStorageWire.ClampSlot(heartHalfHearts[slot]);
            if (heartMirrorWritten == authoritative
                && HeartDispenser.CurrentHalfHeartsStored == authoritative) return;
            HeartDispenser.CurrentHalfHeartsStored = authoritative;
            heartMirrorWritten = authoritative;
            heartMirrorWrites++;
        }

        // ------------------------------------------------------------------ 每层清零 + tick
        private void OnHeartFloorCleared()
        {
            heartFloorClears++;
            heartMirrorWritten = -1;
            pendingHeartRequests.Clear();
            HeartTxnReset();
            if (IsClient) return;                       // 客户端等主机的全量包
            for (int i = 0; i < heartHalfHearts.Length; i++) heartHalfHearts[i] = 0;
            heartStorageRevision++;
            SendHeartStorageFull();
            LogBoth("Heart storage cleared for the floor (full broadcast) | " + DescribeHeartStorage());
        }

        private bool HeartStorageTrackingFloor()
        {
            UnityEngine.Object dungeon = null;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null) dungeon = gm.Dungeon;
            if (dungeon == heartFloorDungeon) return false;
            bool transition = heartFloorDungeon != null;
            heartFloorDungeon = dungeon;
            if (transition)
            {
                // 换层：镜像基线重建（原生 `Awake`/`ClearPerLevelData` 会各自改静态；
                // 表本身由 `ClearPerLevelData` 的原生信号负责，不在这里重复清）。
                heartMirrorWritten = -1;
                pendingHeartRequests.Clear();
                HeartTxnReset();
            }
            return transition;
        }

        private void TickHeartStorage(float dt)
        {
            if (!HeartStorageAuthorityEnabled) return;
            bool transition = HeartStorageTrackingFloor();
            if (!sessionStarted) return;
            HeartStorageReconcileNative();
            HeartStorageRetryPending();
            HeartStorageMirrorToNative();
            if (transition && !IsClient && hosting) SendHeartStorageFull();
            if (heartReadyLogged <= 0f)
            {
                heartReadyLogged = Time.unscaledTime;
                LogBoth("Heart storage authority ready | " + DescribeHeartStorage());
            }
        }

        private void HeartStorageRetryPending()
        {
            if (!IsClient || pendingHeartRequests.Count == 0) return;
            float now = Time.unscaledTime;
            List<uint> expired = null;
            foreach (KeyValuePair<uint, PendingHeartRequest> pair in pendingHeartRequests)
            {
                PendingHeartRequest pending = pair.Value;
                if (now - pending.firstSentAt >= HeartRequestTotalTimeout)
                {
                    heartRequestExpired++;
                    if (expired == null) expired = new List<uint>();
                    expired.Add(pair.Key);
                    continue;
                }
                if (now >= pending.nextRetryAt)
                {
                    pending.nextRetryAt = now + HeartRequestRetryInterval;
                    pending.attempts++;
                    SendWorldPacket(pending.packet, manualPeer);
                }
            }
            if (expired == null) return;
            for (int i = 0; i < expired.Count; i++) pendingHeartRequests.Remove(expired[i]);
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
                .Append(":bad=").Append(heartStateRejects).Append(":exp=").Append(heartRequestExpired).Append(":clamp=").Append(heartDeltaClamped)
                .Append(":pending=").Append(pendingHeartRequests.Count).Append("]")
                .Append(EtgMultiplayerHeartStorageWire.Describe(heartHalfHearts, heartStorageRevision));
            return sb.ToString();
        }
    }
}
