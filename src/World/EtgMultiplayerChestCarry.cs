using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace EtgMultiplayer
{
    // P5-19 宝箱传送器（`ChestTeleporterItem`）的**主机权威通道**。
    //
    // 原生链路（A 级源码）：
    //   * 用道具：`DoEffect`（`decompiled/ChestTeleporterItem.cs:186-213`）取最近 1 单位内的未开箱 ⇒
    //     `new CachedChestData(chest)` ⇒ `DeregisterInteractable` + `DeregisterChestOnMinimap` +
    //     `TemporarilyInvulnerable` ⇒ 0.8s 后 `Destroy` ⇒ `m_chestos.Add(item)`；
    //   * 重放：换层时 `HandleNewFloorLoaded`（`:40-46`）⇒ `LaunchChestSpawns()`（`:69-151`）：对每条缓存
    //     `UnityEngine.Random.value <= 0.5`（`DOUBLE_TELEPORTERS` 协同时为 1.0）⇒ 命中则改去 Boss 前厅
    //     （`FindBossFoyer`，`:48-67`）并 `Upgrade()`（`:47-66`）⇒ 在入口房找 5x5 空位
    //     （`CellValidator` `:97-110`）⇒ `GetRandomAvailableCell`（`:111`）⇒ `SpawnChest`（`:115`）⇒
    //     3x3 标 `isOccupied`（`:118-121`）；失败换另一间房再试（`:126-141`），仍失败进 `failedList`
    //     下次换层再试（`:147-151`）；
    //   * 存档：`MidGameSerialize`/`MidGameDeserialize`（`:214-240`，读到就**立刻**重放）。
    //
    // 为什么必须在主机裁决：
    //   * 掷点是 `UnityEngine.Random`（`:92`）⇒ 四端各掷一次会得到不同的目标房/是否升级；
    //   * 实例化点是 `CachedChestData.SpawnChest`（`decompiled/CachedChestData.cs:87-113` 的 `Chest.Spawn`），
    //     **不经** `LootEngine.SpawnItem`，而世界生成观察点只认币（`src/EtgMultiplayerWorldLoot.cs:203-205,379-400`）；
    //   * `Chest : DungeonPlaceableBehaviour`（`decompiled/Chest.cs:7`）**不是** `PickupObject`
    //     （`decompiled/PickupObject.cs:9`）⇒ `RegisterOwnedHostPickup`（`src/EtgMultiplayerPickups.cs:430`）
    //     在宝箱上无从下手 ⇒ 设计包 §6.3 那条"主机登记"改成**主机给落点、各端各自生成同一口箱子**，
    //     开箱的奖励仍走既有"主机权威 + 视觉重放"（`src/EtgMultiplayerEnvironment.cs` 的
    //     `ChestOpenPrefix/Postfix` 与 `TryReplayChestOpen`：客户端只演开箱动画，奖励由主机按个人份额给）。
    //
    // 分工：
    //   * 客户端：使用道具时宣告同一源箱（0x9B，事务式重发），主机确认退休后加入缓存；换层时不本地重放；
    //     收到 0x9D 就按主机给的格坐标/档位/标志在本地长出同一口箱子，并把对应条目从 `m_chestos` 摘掉；
    //   * 主机：登记表 `token -> 缓存列表`，换层时**自己掷点**（含 `DOUBLE_TELEPORTERS`）、自己找格、
    //     自己 `SpawnChest`，然后发 0x9D（每条带 `chestOrdinal + 格坐标 + 档位 + 标志`）；
    //     生成失败的那条留在登记表里，下次换层再试（与原生 `failedList` 同语义）。
    //
    // 与设计包 §6.2/§6.3 的偏差（已核实，见 `ChestCarryWire.cs` 的文件头）：
    //   1) 记录 19 字节（五字段缓存、源位置、源身份与楼层；`pad` 是 u8）；
    //   2) 0x9D 每条带主机的落点与外观（因为宝箱不是 `PickupObject`，`RegisterOwnedHostPickup` 走不通）。
    //
    // 顺序上的唯一硬约束（设计包 §6.6 的最坏情况）：**先**让客户端跳过本地重放，**再**开主机生成 ——
    // 反了就是"客户端那一批没登记 + 主机再生成一批"的箱子翻倍。本文件用两个前置钩子把顺序钉死：
    // `HandleNewFloorLoaded` / `MidGameDeserialize` 在**客户端**一律不跑原生重放。
    public partial class EtgMultiplayerPlugin
    {
        private const int ChestCarryRecordLimit = 4;      // 单条宣告的上限（协议 `count` 1..4）
        private const int ChestCarryRegistryLimit = 64;   // 主机登记表上限（有界，满了回"拒绝"）
        private const int ChestCarryHistoryLimit = 128;   // 已落地 (token, ordinal) 的去重历史（幂等）
        private const int ChestCarrySpawnsPerFrame = 2;   // 每帧最多生成几口（`Chest.Spawn` 会建对象 + 标 3x3）
        private const float ChestCarryAnnounceRetryInterval = 0.5f;
        private const float ChestCarryAnnounceTimeout = 5f;
        // 超过 5s 还没有答复就切成慢重发（同一个 token）—— 见 `TickChestCarryAnnounces` 的注释。
        private const float ChestCarrySlowRetryInterval = 3f;
        // V04 修复（0x9D 无兜底）：主机已经登记（AckRegistered/AckDuplicate）但 0x9D 一直没到时，
        // 客户端用什么节奏、在多大的窗口内用**同一个 token** 重发宣告。0x9D 是 host->all 单发且没有 ACK，
        // 之前客户端在"已登记"分支直接停手（`acknowledged && !slow ⇒ continue`），丢一次就把 pending 项与
        // 本地缓存条目永久卡死。同一个 token 主机判重（登记表 + 已落地 token 记忆）一律回答"重复"并**重发
        // 保留的 0x9D**，不会二次登记；窗口本身也是有界保证（超时记一次明确失败，等换层补发）。
        private const float ChestCarryRemoveResendInterval = 3f;
        private const float ChestCarryRemoveResendWindow = 30f;
        // 主机侧"已经落地过的 token"记忆（有界）：重发的宣告据此回答"重复"，绝不重复登记。
        private const int ChestCarryResolvedTokenLimit = 128;
        private const float ChestCarryFloorPlanDelay = 1f; // 等层生成完（原生 `while (Dungeon.IsGenerating) yield`）
        private const float ChestCarryReannounceDelay = 0.5f;

        private static FieldInfo chestCarryChestosField;
        private static FieldInfo chestCarryIsSpawningField;
        // 功能开关（默认开；关掉时三个钩子一律放行 = 裁定前的行为）。
        private static bool chestCarryAuthorityEnabled = true;

        // 客户端：一条未落地的宣告。
        private sealed class PendingChestCarry
        {
            public uint token;
            public byte[] packet;
            public ChestTeleporterItem item;
            public Chest source;
            public int sourceId;
            public bool sourceAccepted;
            public bool authorityReceived;
            public readonly List<ChestCarryWire.Record> records = new List<ChestCarryWire.Record>();
            public readonly List<CachedChestData> chests = new List<CachedChestData>();
            public readonly List<bool> resolved = new List<bool>();
            public bool acknowledged;
            public bool slow;
            public bool resolveGiveUpLogged;
            public float firstSentAt;
            public float nextRetryAt;
            public int attempts;
        }

        // 主机：一条已登记的宣告（`slot == 0` 且 `localItem != null` 时来自主机自己那件道具）。
        private sealed class HostChestCarry
        {
            public long key;          // (slot << 32) | token：**不同客户端的 token 空间是各自的**，
                                      // 只按 token 建表会让两个客户端的第一条宣告互相覆盖。
            public uint token;
            public int slot;
            public bool doubleTeleporters;
            public int floorReceived;
            public bool awaitingReconnectRebind;
            public ChestTeleporterItem localItem;
            public readonly List<ChestCarryWire.Record> records = new List<ChestCarryWire.Record>();
            public readonly List<CachedChestData> localData = new List<CachedChestData>();
            public readonly List<bool> resolved = new List<bool>();
            public readonly List<int> lastAttemptedFloor = new List<int>();
        }

        private readonly Dictionary<uint, PendingChestCarry> pendingChestCarries =
            new Dictionary<uint, PendingChestCarry>();
        private readonly List<uint> pendingChestCarryOrder = new List<uint>();
        private readonly Dictionary<long, HostChestCarry> hostChestCarries =
            new Dictionary<long, HostChestCarry>();
        private readonly List<long> hostChestCarryOrder = new List<long>();
        private readonly HashSet<long> hostCarryResolvedTokens = new HashSet<long>();
        private readonly List<long> hostCarryResolvedOrder = new List<long>();
        // V04（0x9D）：最近广播过的移除包（有界，与 `hostCarryResolvedTokens` 同一上限）。客户端在同一个
        // token 上重发宣告（`TickChestCarryAnnounces` 的窗口重发）时，主机**只给那一端**重发这一份——
        // 每份结果同时携带 owner slot，其他端只生成，不摘自己的缓存。
        private readonly Dictionary<long, byte[]> hostCarryResolvePackets = new Dictionary<long, byte[]>();
        private readonly List<long> hostCarryResolvePacketOrder = new List<long>();
        private readonly List<CachedChestData> chestCarryScratch = new List<CachedChestData>();

        private sealed class ChestCarryState
        {
            public readonly List<ChestCarryWire.Record> chestCarryRecordScratch = new List<ChestCarryWire.Record>();
            public uint hostChestCarryToken;
            public float chestCarryReannounceAt;
            public bool chestCarryReannouncePending;
            public long chestCarryAnnounces, chestCarryAnnounceRetries, chestCarryAnnounceFailures, chestCarryAcks;
            public long chestCarryDuplicates, chestCarryRejected, chestCarryRegistered, chestCarrySpawned;
            public long chestCarryResolvesSent, chestCarryResolvesReceived, chestCarryIgnored;
            // V04（0x9D）：`resolveResends` 是客户端在窗口内的重发次数，`resolveResent` 是主机应重发而真正
            // 再发出去的 0x9D 份数，`resolveTimeouts` 是窗口耗尽、明确放弃的次数。
            public long chestCarryResolveResends, chestCarryResolveResent, chestCarryResolveTimeouts;
        }

        private readonly ChestCarryState chestCarryState = new ChestCarryState();

        private readonly HashSet<long> chestCarryResolvedKeys = new HashSet<long>();
        private readonly List<long> chestCarryResolvedOrder = new List<long>();

        private readonly ChestCarryFloorPlanCore chestCarryFloorPlan = new ChestCarryFloorPlanCore();

        private long chestCarryFailed;

        private readonly Dictionary<string, float> chestCarryLogLast = new Dictionary<string, float>();

        private void InstallChestCarryHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            int applied = 0;
            MethodInfo effect = AccessTools.Method(typeof(ChestTeleporterItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (effect != null)
            {
                harmony.Patch(effect, prefix: new HarmonyMethod(hooks.GetMethod("ChestCarryEffectPrefix")));
                applied++;
            }
            MethodInfo floorLoaded = AccessTools.Method(typeof(ChestTeleporterItem), "HandleNewFloorLoaded",
                new Type[] { typeof(PlayerController) });
            if (floorLoaded != null)
            {
                harmony.Patch(floorLoaded, prefix: new HarmonyMethod(hooks.GetMethod("ChestCarryFloorPrefix")));
                applied++;
            }
            MethodInfo midGame = AccessTools.Method(typeof(ChestTeleporterItem), "MidGameDeserialize",
                new Type[] { typeof(List<object>) });
            if (midGame != null)
            {
                // 前缀把 `m_isSpawning` 先立起来：原生随后 `StartCoroutine(LaunchChestSpawns())` 的**第一句**
                // 就是 `if (m_isSpawning) yield break;`（`decompiled/ChestTeleporterItem.cs:70-74`），
                // 于是这次重放被原地掐掉（不是拦方法：对 IEnumerator 方法返回 false 会让
                // `StartCoroutine(null)` 直接抛异常，那是另一个坑）。后置钩子读完成型后的 `m_chestos` 再复位。
                harmony.Patch(midGame, prefix: new HarmonyMethod(hooks.GetMethod("ChestCarryMidGamePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("ChestCarryMidGamePostfix")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("ChestCarryMidGameFinalizer")));
                applied++;
            }
            LogBoth("Chest carry hooks applied (" + applied + "/3): the host decides where the teleported"
                + " chests appear and every end spawns the same ones.");
        }

        // ------------------------------------------------------------------
        // 反射：`m_chestos` / `m_isSpawning`（都是私有字段）
        // ------------------------------------------------------------------
        private static List<CachedChestData> ChestCarryChestos(ChestTeleporterItem item)
        {
            if (item == null) return null;
            if (chestCarryChestosField == null)
                chestCarryChestosField = AccessTools.Field(typeof(ChestTeleporterItem), "m_chestos");
            if (chestCarryChestosField == null) return null;
            return chestCarryChestosField.GetValue(item) as List<CachedChestData>;
        }

        private static void ChestCarrySetSpawning(ChestTeleporterItem item, bool value)
        {
            if (item == null) return;
            if (chestCarryIsSpawningField == null)
                chestCarryIsSpawningField = AccessTools.Field(typeof(ChestTeleporterItem), "m_isSpawning");
            if (chestCarryIsSpawningField == null) return;
            chestCarryIsSpawningField.SetValue(item, value);
        }

        // ------------------------------------------------------------------
        // 钩子
        // ------------------------------------------------------------------
        public static bool ChestCarryEffectPrefix(ChestTeleporterItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !chestCarryAuthorityEnabled) return true;
            plugin.SubmitChestCarrySource(__instance, __0);
            return false;
        }

        // 换层：原生那条协程（`LaunchChestSpawns`）一律不再跑 —— 客户端等主机的落点，主机走自己的生成计划。
        // 这里拦的是 `HandleNewFloorLoaded`（普通 void 方法，拦它不会产生 null 协程），而不是
        // `LaunchChestSpawns`（IEnumerator 方法，拦它会 `StartCoroutine(null)`）。
        public static bool ChestCarryFloorPrefix(ChestTeleporterItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !chestCarryAuthorityEnabled) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.CHARACTER_PAST)
                return true;   // 原生在这两种情形下本来也不重放
            plugin.StartNpcPersonalChestCarry(__instance);
            plugin.OnChestCarryFloorLoaded(__instance);
            return false;
        }

        public static void ChestCarryMidGamePrefix(ChestTeleporterItem __instance, out bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !chestCarryAuthorityEnabled) return;
            ChestCarrySetSpawning(__instance, true);
            __state = true;
        }

        public static void ChestCarryMidGamePostfix(ChestTeleporterItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !chestCarryAuthorityEnabled) return;
            ChestCarrySetSpawning(__instance, false);
            plugin.TakeOverChestCarry(__instance);
        }

        public static void ChestCarryMidGameFinalizer(ChestTeleporterItem __instance, bool __state)
        {
            if (__state) ChestCarrySetSpawning(__instance, false);
        }

        private void TakeOverChestCarry(ChestTeleporterItem item)
        {
            if (!sessionStarted || !chestCarryAuthorityEnabled || item.LastOwner == null
                || !item.LastOwner.activeItems.Contains(item)) return;
            List<CachedChestData> chestos = ChestCarryChestos(item);
            if (chestos == null || chestos.Count == 0) return;
            chestCarryScratch.Clear();
            for (int i = 0; i < chestos.Count; i++)
                if (!(chestos[i] is NpcPersonalChestData) && (!IsClient || !HasLiveCarry(chestos[i])))
                    chestCarryScratch.Add(chestos[i]);
            if (chestCarryScratch.Count == 0) return;
            bool doubleTeleporters = LocalHasDoubleTeleporters(item.LastOwner);
            if (IsClient)
            {
                // 缓存的箱子本身没丢（`m_chestos` 还在），逐箱单条宣告以保持与初始登记粒度一致。
                List<CachedChestData> single = new List<CachedChestData>(1);
                for (int i = 0; i < chestCarryScratch.Count; i++)
                {
                    single.Clear();
                    single.Add(chestCarryScratch[i]);
                    AnnounceChestCarry(item, single, doubleTeleporters);
                }
                chestCarryState.chestCarryReannounceAt = Time.unscaledTime + ChestCarryReannounceDelay;
                chestCarryState.chestCarryReannouncePending = true;
            }
            else
            {
                RegisterHostLocalCarry(item, chestCarryScratch, doubleTeleporters);
                // 续局/重连时当前层已经加载好，所以要**当层**把缓存的箱子放出来（原生在同一处立刻重放）。
                chestCarryFloorPlan.RecordHostFloor(hostFloorCounter);
                chestCarryFloorPlan.ScheduleFloorPlan(Time.unscaledTime);
            }
        }

        private bool LocalHasDoubleTeleporters(PlayerController player)
        {
            try
            {
                if (player == null && GameManager.HasInstance) player = GameManager.Instance.PrimaryPlayer;
                if (player == null) return false;
                return player.HasActiveBonusSynergy(CustomSynergyType.DOUBLE_TELEPORTERS);
            }
            catch (Exception) { return false; }
        }

        private void OnChestCarryFloorLoaded(ChestTeleporterItem item)
        {
            if (IsClient)
            {
                // 本层的重放交给主机。缓存条目仍在 `m_chestos` 里：等 0x9D 到达时按条摘除；
                // 若上一层的宣告没被主机登记（超时/丢包），到点再补发一次（见 TickChestCarryAnnounces）。
                chestCarryState.chestCarryReannounceAt = Time.unscaledTime + ChestCarryReannounceDelay;
                chestCarryState.chestCarryReannouncePending = true;
                return;
            }
            chestCarryFloorPlan.RecordHostFloor(hostFloorCounter);
            chestCarryFloorPlan.ScheduleFloorPlan(Time.unscaledTime);
            List<CachedChestData> chestos = ChestCarryChestos(item);
            if (chestos == null || chestos.Count == 0) return;
            chestCarryScratch.Clear();
            for (int i = 0; i < chestos.Count; i++)
                if (!(chestos[i] is NpcPersonalChestData)) chestCarryScratch.Add(chestos[i]);
            bool doubleTeleporters = LocalHasDoubleTeleporters(item.LastOwner);
            RegisterHostLocalCarry(item, chestCarryScratch, doubleTeleporters);
        }

        // ------------------------------------------------------------------
        // 客户端：宣告 / 重发 / 落地
        // ------------------------------------------------------------------
        private void AnnounceChestCarry(ChestTeleporterItem item, List<CachedChestData> chests, bool doubleTeleporters,
            Chest source = null)
        {
            if (!IsClient || !HasManualPeer || chests == null || chests.Count == 0) return;
            int count = Math.Min(chests.Count, ChestCarryRecordLimit);
            chestCarryState.chestCarryRecordScratch.Clear();
            for (int i = 0; i < count; i++)
            {
                ChestCarryWire.Record record;
                string serialized = chests[i] != null ? chests[i].Serialize() : null;
                if (!ChestCarryWire.TryParseSerialized(serialized, out record))
                {
                    chestCarryState.chestCarryAnnounceFailures++;
                    ChestCarryLog("announce", "CHESTCARRY: announce skipped, unparsable cache entry ("
                        + (serialized != null ? serialized : "null") + ")");
                    return;
                }
                if (doubleTeleporters) record.pad = ChestCarryWire.PadDoubleTeleporters;
                if (source != null)
                {
                    record.sourceId = EnvironmentId(EnvironmentChest, source);
                    record.sourceFloor = myFloor;
                    record.x = source.transform.position.x;
                    record.y = source.transform.position.y;
                }
                chestCarryState.chestCarryRecordScratch.Add(record);
            }
            uint token = ++chestCarryRequestCounter;
            if (token == 0u) token = ++chestCarryRequestCounter;
            byte[] packet = ChestCarryWire.BuildCarry(token, mySlot, chestCarryState.chestCarryRecordScratch);
            if (packet == null) { chestCarryState.chestCarryAnnounceFailures++; return; }
            PendingChestCarry pending = new PendingChestCarry();
            pending.token = token;
            pending.packet = packet;
            pending.item = item;
            pending.source = source;
            pending.sourceId = chestCarryState.chestCarryRecordScratch[0].sourceId;
            for (int i = 0; i < count; i++)
            {
                pending.records.Add(chestCarryState.chestCarryRecordScratch[i]);
                pending.chests.Add(chests[i]);
                pending.resolved.Add(false);
            }
            pending.firstSentAt = Time.unscaledTime;
            pending.nextRetryAt = pending.firstSentAt + ChestCarryAnnounceRetryInterval;
            pending.attempts = 1;
            pendingChestCarries[token] = pending;
            pendingChestCarryOrder.Add(token);
            chestCarryState.chestCarryAnnounces++;
            SendWorldPacket(packet, manualPeer);
            ChestCarryLog("announce", "CHESTCARRY: announce token=" + token + " slot=" + mySlot + " count=" + count
                + " syn=" + (doubleTeleporters ? 1 : 0) + " chests=["
                + string.Join(", ", chests.GetRange(0, count).ConvertAll(delegate(CachedChestData c)
                    { return c != null ? c.Serialize() : "null"; }).ToArray()) + "]");
        }

        private void TickChestCarryAnnounces()
        {
            float now = Time.unscaledTime;
            for (int i = pendingChestCarryOrder.Count - 1; i >= 0; i--)
            {
                uint token = pendingChestCarryOrder[i];
                PendingChestCarry pending;
                if (!pendingChestCarries.TryGetValue(token, out pending))
                {
                    pendingChestCarryOrder.RemoveAt(i);
                    continue;
                }
                // 缓存已经不在本端道具里了（道具被丢/被换，或这些条目已经落地）⇒ 这条宣告作废。
                if (!ChestCarryPendingStillHeld(pending))
                {
                    pendingChestCarries.Remove(token);
                    pendingChestCarryOrder.RemoveAt(i);
                    continue;
                }
                if (now < pending.nextRetryAt) continue;
                if (!pending.acknowledged && !pending.slow
                    && now - pending.firstSentAt >= ChestCarryAnnounceTimeout)
                {
                    // 主机 5s 内一次都没回答：**继续用同一个 token 慢重发**，而不是换新号重宣告 ——
                    // 同一个 token 主机的台账/登记表才判得出"这是同一条"；换号会把"主机其实已经登记过"
                    // 变成第二条登记 ⇒ 箱子翻倍（设计包 §6.6 的最坏情况）。
                    pending.slow = true;
                    pending.nextRetryAt = now + ChestCarrySlowRetryInterval;
                    chestCarryState.chestCarryAnnounceFailures++;
                    ChestCarryLog("announce", "CHESTCARRY: announce token=" + token + " has had no answer for "
                        + ChestCarryAnnounceTimeout + "s, switching to slow retries");
                    SendWorldPacket(pending.packet, manualPeer);
                    continue;
                }
                // V04（0x9D）：主机已登记但移除包未到 ⇒ 有界窗口内用同一 token 慢重发宣告（拆分出独立
                // 方法便于离线见证；返回 true 表示这一条本轮已处理完）。
                if (TickChestCarryResolve(pending, token, now)) continue;
                if (pending.acknowledged && !pending.slow) continue;   // 已登记且条目全部落地：等摘表
                float backoff = pending.slow
                    ? ChestCarrySlowRetryInterval
                    : Mathf.Min(2f, ChestCarryAnnounceRetryInterval * Mathf.Pow(1.6f, pending.attempts - 1));
                pending.nextRetryAt = now + backoff;
                pending.attempts++;
                chestCarryState.chestCarryAnnounceRetries++;
                SendWorldPacket(pending.packet, manualPeer);
            }
            if (!chestCarryState.chestCarryReannouncePending || now < chestCarryState.chestCarryReannounceAt) return;
            chestCarryState.chestCarryReannouncePending = false;
            ReannounceHeldCarries();
        }

        // V04（0x9D）：主机已经登记但移除包还没到的处理。不能像以前那样直接停手 —— 0x9D 是 host->all
        // 单发、没有 ACK，丢一次受害端的箱子就永久缺失。在**有界窗口**内用同一个 token 慢重发宣告：
        // 主机判重（回 AckDuplicate）并定向补发保留的移除包，不会二次登记。返回 true 表示这一条本轮
        // 已处理完（调用方 `continue`）。
        private bool TickChestCarryResolve(PendingChestCarry pending, uint token, float now)
        {
            if (!pending.acknowledged || pending.slow || !ChestCarryPendingHasUnresolved(pending)) return false;
            if (now - pending.firstSentAt >= ChestCarryRemoveResendWindow)
            {
                if (!pending.resolveGiveUpLogged)
                {
                    pending.resolveGiveUpLogged = true;
                    chestCarryState.chestCarryResolveTimeouts++;
                    ChestCarryLog("resolve", "CHESTCARRY: token=" + token + " unresolved for "
                        + ChestCarryRemoveResendWindow + "s, stopping the announce retries"
                        + " (entry stays registered; the next floor re-announces leftovers)");
                }
                return true;
            }
            pending.nextRetryAt = now + ChestCarryRemoveResendInterval;
            chestCarryState.chestCarryResolveResends++;
            ChestCarryLog("resolve", "CHESTCARRY: token=" + token + " registered but unresolved; re-asking");
            SendWorldPacket(pending.packet, manualPeer);
            return true;
        }

        private bool ChestCarryPendingStillHeld(PendingChestCarry pending)
        {
            if (pending.item == null) return false;   // UnityEngine.Object 的 null 判定：道具已销毁
            if (pending.sourceId != 0 && !pending.sourceAccepted)
                return pending.records[0].sourceFloor < myFloor
                    || (pending.source != null && !pending.source.IsOpen);
            List<CachedChestData> chestos = ChestCarryChestos(pending.item);
            if (chestos == null) return false;
            for (int i = 0; i < pending.chests.Count; i++)
            {
                if (pending.resolved[i]) continue;
                if (pending.chests[i] != null && chestos.Contains(pending.chests[i])) return true;
            }
            return false;
        }

        // V04（0x9D）：这条宣告还有没有条目没落地（= 移除包还没把这一条覆盖掉）。
        private static bool ChestCarryPendingHasUnresolved(PendingChestCarry pending)
        {
            for (int i = 0; i < pending.resolved.Count; i++)
                if (!pending.resolved[i]) return true;
            return false;
        }

        // 把"还在 `m_chestos` 里、且没有未落地宣告"的缓存条目补发一次（换层补发 / 重连补发）。
        private void ReannounceHeldCarries()
        {
            if (!IsClient || !HasManualPeer) return;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (player == null) return;
            List<ChestTeleporterItem> items = new List<ChestTeleporterItem>();
            ChestTeleporterItem[] found = UnityEngine.Object.FindObjectsOfType<ChestTeleporterItem>();
            for (int i = 0; i < found.Length; i++)
                if (found[i] != null && found[i].LastOwner == player) items.Add(found[i]);
            for (int i = 0; i < items.Count; i++)
            {
                List<CachedChestData> chestos = ChestCarryChestos(items[i]);
                if (chestos == null || chestos.Count == 0) continue;
                chestCarryScratch.Clear();
                for (int k = 0; k < chestos.Count; k++)
                {
                    if (chestos[k] is NpcPersonalChestData) continue;
                    if (HasLiveCarry(chestos[k])) continue;   // 已经有一条未落地的宣告 ⇒ 不重复登记
                    chestCarryScratch.Add(chestos[k]);
                }
                if (chestCarryScratch.Count == 0) continue;
                bool doubleTeleporters = LocalHasDoubleTeleporters(player);
                List<CachedChestData> single = new List<CachedChestData>(1);
                for (int k = 0; k < chestCarryScratch.Count; k++)
                {
                    single.Clear();
                    single.Add(chestCarryScratch[k]);
                    AnnounceChestCarry(items[i], single, doubleTeleporters);
                }
            }
        }

        private bool HasLiveCarry(CachedChestData data)
        {
            for (int i = 0; i < pendingChestCarryOrder.Count; i++)
            {
                PendingChestCarry pending;
                if (!pendingChestCarries.TryGetValue(pendingChestCarryOrder[i], out pending)) continue;
                for (int k = 0; k < pending.chests.Count; k++)
                    if (ReferenceEquals(pending.chests[k], data) && !pending.resolved[k]) return true;
            }
            return false;
        }

        private void HandleChestCarryAck(byte[] packet)
        {
            if (!IsClient) return;
            uint token;
            byte status, reason;
            List<ChestCarryWire.Record> records;
            if (!ChestCarryWire.ReadAck(packet, out token, out status, out reason, out records)) return;
            PendingChestCarry pending;
            if (!pendingChestCarries.TryGetValue(token, out pending)) return;
            if (records.Count != 0 && records.Count != pending.records.Count) return;
            chestCarryState.chestCarryAcks++;
            if (status == ChestCarryWire.AckRejected)
            {
                chestCarryState.chestCarryRejected++;
                if (reason == ChestCarryWire.ReasonSource)
                {
                    pendingChestCarries.Remove(token);
                    pendingChestCarryOrder.Remove(token);
                    return;
                }
                if (reason == ChestCarryWire.ReasonStale)
                {
                    // 主机这台台账/登记表里已经没有这个 token：说明它**已经登记并落地过**（resolve 丢了）。
                    // 停发、等 resolve；条目继续留在 `m_chestos` 与 pending 表里（`HasLiveCarry` 因此拦住
                    // 下一次换层的重宣告），于是不会出现第二条登记。
                    pending.acknowledged = true;
                    ChestCarryLog("ack", "CHESTCARRY: announce token=" + token
                        + " answered stale (already resolved upstream), waiting for the resolve");
                    return;
                }
                // 容量/形状类拒绝：同一个 token 过一会儿再试（容量类拒绝不占台账，主机之后仍可登记）。
                pending.slow = true;
                pending.nextRetryAt = Time.unscaledTime + ChestCarrySlowRetryInterval;
                ChestCarryLog("ack", "CHESTCARRY: announce rejected token=" + token + " reason=" + reason
                    + " (will retry slowly with the same token)");
                return;
            }
            if (records.Count > 0)
            {
                for (int index = 0; index < records.Count; index++)
                {
                    if (pending.resolved[index]) continue;
                    ChestCarryWire.Record record = pending.records[index];
                    record.quality = records[index].quality;
                    record.flags = records[index].flags;
                    record.pad = records[index].pad;
                    pending.records[index] = record;
                    pending.chests[index].Deserialize(ChestCarryWire.Serialize(record.quality, record.flags));
                }
                pending.packet = ChestCarryWire.BuildCarry(token, mySlot, pending.records);
                pending.authorityReceived = true;
                AcceptChestCarrySource(pending);
            }
            pending.acknowledged = true;
            pending.slow = false;
            ChestCarryLog("ack", "CHESTCARRY: announce " + (status == ChestCarryWire.AckDuplicate ? "duplicate" : "registered")
                + " token=" + token);
        }

        private void HandleChestCarryRemove(byte[] packet)
        {
            if (!IsClient) return;
            uint token;
            List<ChestCarryWire.RemoveRecord> entries;
            if (!ChestCarryWire.ReadRemove(packet, out token, out entries)) return;
            byte ownerSlot = packet[ChestCarryWire.SlotOffset];
            PendingChestCarry pending = null;
            if (ownerSlot == mySlot) pendingChestCarries.TryGetValue(token, out pending);
            for (int i = 0; i < entries.Count; i++)
            {
                ChestCarryWire.RemoveRecord entry = entries[i];
                long key = (ChestCarryKey(ownerSlot, token) << 16) | entry.ordinal;
                if (chestCarryResolvedKeys.Contains(key)) { chestCarryState.chestCarryIgnored++; continue; }  // 幂等：重复移除不重播
                string serialized = ChestCarryWire.Serialize(entry.quality, entry.flags);
                bool placedEarlier = entry.floor < myFloor;
                bool spawned = false;
                try
                {
                    if (entry.floor == myFloor && serialized != null)
                    {
                        CachedChestData data = new CachedChestData(serialized);
                        IntVector2 cell = new IntVector2((int)entry.x, (int)entry.y);
                        data.SpawnChest(cell);
                        MarkChestCarryOccupied(cell);
                        spawned = true;
                        chestCarryState.chestCarrySpawned++;
                    }
                }
                catch (Exception error) { LogBoth("Chest carry spawn failed: " + error.Message); }
                if (!spawned && !placedEarlier) continue;
                RememberResolvedCarry(key);
                // 摘掉本端缓存里的同一口箱（按宣告时的对象引用；主机裁决过的条目不再参与下一次重放）。
                if (pending != null && entry.ordinal < pending.chests.Count)
                {
                    CachedChestData cached = pending.chests[entry.ordinal];
                    if (!pending.resolved[entry.ordinal])
                    {
                        pending.resolved[entry.ordinal] = true;
                        RemoveCachedChest(pending.item, cached);
                    }
                    bool allDone = true;
                    for (int k = 0; k < pending.resolved.Count; k++) if (!pending.resolved[k]) { allDone = false; break; }
                    if (allDone)
                    {
                        pendingChestCarries.Remove(token);
                        pendingChestCarryOrder.Remove(token);
                    }
                }
                chestCarryState.chestCarryResolvesReceived++;
                int ends = 1;
                ChestCarryLog("resolve", "CHESTCARRY: token=" + token + " ordinal=" + entry.ordinal
                    + " cell=" + (int)entry.x + "," + (int)entry.y
                    + " quality=" + ChestCarrryQualityName(entry.quality) + " flags=" + entry.flags
                    + " pad=" + entry.pad + " placedFloor=" + entry.floor
                    + " spawned=" + (spawned ? 1 : 0) + " ends=" + ends);
            }
        }

        private static string ChestCarrryQualityName(sbyte quality)
        {
            string name = ChestCarryWire.QualityName(quality);
            return name != null ? name : quality.ToString();
        }

        private void RememberResolvedCarry(long key)
        {
            if (!chestCarryResolvedKeys.Add(key)) return;
            chestCarryResolvedOrder.Add(key);
            while (chestCarryResolvedOrder.Count > ChestCarryHistoryLimit)
            {
                chestCarryResolvedKeys.Remove(chestCarryResolvedOrder[0]);
                chestCarryResolvedOrder.RemoveAt(0);
            }
        }

        private static void RemoveCachedChest(ChestTeleporterItem item, CachedChestData data)
        {
            if (item == null || data == null) return;
            List<CachedChestData> chestos = ChestCarryChestos(item);
            if (chestos == null) return;
            try { chestos.Remove(data); }
            catch (Exception) { }
        }

        private static void MarkChestCarryOccupied(IntVector2 cell)
        {
            // 与原生同口径（`decompiled/ChestTeleporterItem.cs:118-121`）：中心格 +1 起算的 3x3 全标占用。
            // 客户端也标：本地接下来还要正常走路/翻桌/放箱子，不标的话同一格里能再挤进一口箱。
            try
            {
                Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
                if (dungeon == null || dungeon.data == null) return;
                for (int j = 0; j < 3; j++)
                    for (int k = 0; k < 3; k++)
                    {
                        IntVector2 key = cell + IntVector2.One + new IntVector2(j, k);
                        if (!dungeon.data.CheckInBoundsAndValid(key)) continue;
                        dungeon.data[key].isOccupied = true;
                    }
            }
            catch (Exception) { }
        }

        // ------------------------------------------------------------------
        // 主机：登记 / 生成计划 / 广播
        // ------------------------------------------------------------------
        private void HandleChestCarry(byte[] packet, Peer connection)
        {
            if (IsClient || !hosting || connection == null) return;
            int slot = connection.assignedSlot;
            if (slot <= 0 || slot > MaxPeers) return;
            byte slotClaim;
            uint token;
            List<ChestCarryWire.Record> records;
            if (!ChestCarryWire.ReadCarry(packet, out slotClaim, out token, out records)) return;
            long key = ChestCarryKey(slot, token);
            HostChestCarry existing;
            bool stillRegistered = hostChestCarries.TryGetValue(key, out existing);
            bool resolvedAlready = hostCarryResolvedTokens.Contains(key);
            TransactionLedger ledger;
            if (!chestCarryLedgers.TryGetValue(slot, out ledger))
            {
                ledger = new TransactionLedger();
                chestCarryLedgers.Add(slot, ledger);
            }
            bool admittedBefore = !ledger.IsNew(token);
            // 判重的真源是**登记表 + 已落地 token 记忆**（`(slot, token)` 复合键）：同一个 token 的重发
            // 一律回答"重复"且不重复登记；台账只作旁证（它的窗口只有 64 条，晚到的重发会被它忘掉）。
            if (stillRegistered || resolvedAlready)
            {
                if (stillRegistered && existing != null) existing.awaitingReconnectRebind = false;
                chestCarryState.chestCarryDuplicates++;
                SendChestCarryAck(connection.handle, token, ChestCarryWire.AckDuplicate, ChestCarryWire.ReasonNone,
                    stillRegistered ? existing.records : null);
                // V04（0x9D）：这条重发的宣告说明对端还没收到移除包（否则它的 pending 已经摘表，
                // 不会再来问）。已经落地过的 token 就再把保留的移除包定向补一次，不广播。
                RepeatChestCarrySources(stillRegistered ? existing.records : records);
                ResendHostCarryResolve(connection.handle, token, slot);
                return;
            }
            if (admittedBefore)
            {
                // 台账认得这条事务，但登记表与"已落地"记忆都没有它：上一次登记没成功（容量满等）。
                chestCarryState.chestCarryRejected++;
                SendChestCarryAck(connection.handle, token, ChestCarryWire.AckRejected, ChestCarryWire.ReasonStale);
                return;
            }
            HostChestCarry duplicateCarry = FindDuplicateUnresolvedChestCarry(slot, records);
            if (duplicateCarry != null)
            {
                duplicateCarry.awaitingReconnectRebind = false;
                if (duplicateCarry.token != token)
                {
                    long oldKey = duplicateCarry.key;
                    long newKey = ChestCarryKey(slot, token);
                    hostChestCarries.Remove(oldKey);
                    duplicateCarry.token = token;
                    duplicateCarry.key = newKey;
                    hostChestCarries[newKey] = duplicateCarry;
                    int orderIndex = hostChestCarryOrder.IndexOf(oldKey);
                    if (orderIndex >= 0) hostChestCarryOrder[orderIndex] = newKey;
                    else hostChestCarryOrder.Add(newKey);
                }
                chestCarryState.chestCarryDuplicates++;
                SendChestCarryAck(connection.handle, token, ChestCarryWire.AckDuplicate, ChestCarryWire.ReasonNone,
                    duplicateCarry.records);
                return;
            }
            if (hostChestCarries.Count >= ChestCarryRegistryLimit)
            {
                chestCarryState.chestCarryRejected++;
                SendChestCarryAck(connection.handle, token, ChestCarryWire.AckRejected,
                    ChestCarryWire.ReasonCapacity);
                ChestCarryLog("register", "CHESTCARRY: announce rejected (registry full) token=" + token
                    + " slot=" + slot);
                return;
            }
            Chest source = null;
            ChestCarryWire.Record sourceRecord = records[0];
            if (sourceRecord.sourceId != 0)
            {
                if (sourceRecord.sourceFloor == hostFloorCounter && !IsChestCarrySourceTerminal(sourceRecord.sourceId))
                    source = FindChestCarrySource(sourceRecord.sourceId, new Vector2(sourceRecord.x, sourceRecord.y));
                if (source == null || source.IsOpen
                    || (source.majorBreakable != null && source.majorBreakable.IsDestroyed))
                {
                    chestCarryState.chestCarryRejected++;
                    SendChestCarryAck(connection.handle, token, ChestCarryWire.AckRejected, ChestCarryWire.ReasonSource);
                    return;
                }
                ChestCarryWire.Record authoritative;
                ChestCarryWire.TryParseSerialized(new CachedChestData(source).Serialize(), out authoritative);
                sourceRecord.quality = authoritative.quality;
                sourceRecord.flags = authoritative.flags;
                records[0] = sourceRecord;
            }
            ledger.Admit(token, TransactionLedger.Accepted);
            HostChestCarry entry = new HostChestCarry();
            entry.key = key;
            entry.token = token;
            entry.slot = slot;
            entry.doubleTeleporters = false;
            entry.floorReceived = source != null ? hostFloorCounter : hostFloorCounter - 1;
            for (int i = 0; i < records.Count; i++)
            {
                entry.records.Add(records[i]);
                entry.resolved.Add(false);
                entry.lastAttemptedFloor.Add(entry.floorReceived);
                if ((records[i].pad & ChestCarryWire.PadDoubleTeleporters) != 0) entry.doubleTeleporters = true;
                entry.localData.Add(null);
            }
            hostChestCarries[key] = entry;
            hostChestCarryOrder.Add(key);
            chestCarryState.chestCarryRegistered++;
            if (source != null)
                PublishChestCarrySource(source, sourceRecord, slot, token,
                    (ChestTeleporterItem)PickupObjectDatabase.GetById(573));
            else if (chestCarryFloorPlan.IsIdle)
                chestCarryFloorPlan.ScheduleFloorPlan(Time.unscaledTime);
            SendChestCarryAck(connection.handle, token, ChestCarryWire.AckRegistered, ChestCarryWire.ReasonNone, entry.records);
            ChestCarryLog("register", "CHESTCARRY: announce token=" + token + " slot=" + slot + " count="
                + records.Count + " syn=" + (entry.doubleTeleporters ? 1 : 0) + " chests=["
                + string.Join(", ", records.ConvertAll(delegate(ChestCarryWire.Record r)
                    { return ChestCarrryQualityName(r.quality) + "/" + r.flags; }).ToArray()) + "]");
        }

        private void MarkHostChestCarriesAwaitingRebind(int slot)
        {
            if (slot <= 0) return;
            foreach (HostChestCarry carry in hostChestCarries.Values)
                if (carry != null && carry.slot == slot)
                    carry.awaitingReconnectRebind = true;
        }

        private HostChestCarry FindDuplicateUnresolvedChestCarry(int slot, List<ChestCarryWire.Record> records)
        {
            if (records == null || records.Count == 0) return null;
            foreach (HostChestCarry candidate in hostChestCarries.Values)
            {
                if (candidate == null || candidate.slot != slot || candidate.records.Count != records.Count)
                    continue;
                bool matched = true;
                for (int i = 0; i < records.Count; i++)
                {
                    if (i >= candidate.resolved.Count || candidate.resolved[i]) { matched = false; break; }
                    ChestCarryWire.Record a = candidate.records[i];
                    ChestCarryWire.Record b = records[i];
                    if (a.quality != b.quality || a.flags != b.flags) { matched = false; break; }
                    if (b.sourceId != 0)
                    {
                        if (a.sourceId != b.sourceId || a.sourceFloor != b.sourceFloor)
                        {
                            matched = false;
                            break;
                        }
                    }
                    else if (!candidate.awaitingReconnectRebind)
                    {
                        matched = false;
                        break;
                    }
                }
                if (matched) return candidate;
            }
            return null;
        }

        // 主机自己那件道具缓存下来的箱子：直接进登记表（不进线上，因为没有别的端需要"登记"这件事）。
        private void RegisterHostLocalCarry(ChestTeleporterItem item, List<CachedChestData> chests,
            bool doubleTeleporters, Chest source = null)
        {
            if (chests == null || chests.Count == 0) return;
            for (int i = 0; i < chests.Count; i++)
            {
                bool registered = false;
                foreach (HostChestCarry known in hostChestCarries.Values)
                    if (known.localData.Contains(chests[i])) { registered = true; break; }
                if (registered) continue;
                ChestCarryWire.Record record;
                string serialized = chests[i] != null ? chests[i].Serialize() : null;
                if (!ChestCarryWire.TryParseSerialized(serialized, out record))
                {
                    chestCarryState.chestCarryAnnounceFailures++;
                    continue;
                }
                if (doubleTeleporters) record.pad = ChestCarryWire.PadDoubleTeleporters;
                if (source != null)
                {
                    record.sourceId = EnvironmentId(EnvironmentChest, source);
                    record.sourceFloor = hostFloorCounter;
                    record.x = source.transform.position.x;
                    record.y = source.transform.position.y;
                }
                // 主机仍沿用高半区 token；结果归属现在由显式 slot 区分，不依赖客户端计数器的高位。
                chestCarryState.hostChestCarryToken++;
                if (chestCarryState.hostChestCarryToken == 0u || chestCarryState.hostChestCarryToken > 0x7FFFFFFFu) chestCarryState.hostChestCarryToken = 1u;
                HostChestCarry entry = new HostChestCarry();
                entry.token = 0x80000000u | chestCarryState.hostChestCarryToken;
                entry.key = ChestCarryKey(0, entry.token);
                entry.slot = 0;
                entry.doubleTeleporters = doubleTeleporters;
                entry.floorReceived = source != null ? hostFloorCounter : hostFloorCounter - 1;
                entry.localItem = item;
                entry.records.Add(record);
                entry.resolved.Add(false);
                entry.lastAttemptedFloor.Add(entry.floorReceived);
                entry.localData.Add(chests[i]);
                hostChestCarries[entry.key] = entry;
                hostChestCarryOrder.Add(entry.key);
                if (source != null)
                {
                    ChestCarryChestos(item).Add(chests[i]);
                    PublishChestCarrySource(source, record, 0, entry.token, item);
                }
            }
        }

        private void TickChestCarryPlan()
        {
            float now = Time.unscaledTime;
            if (!chestCarryFloorPlan.IsHostFloor(hostFloorCounter))
            {
                chestCarryFloorPlan.RecordHostFloor(hostFloorCounter);
                chestCarryFloorPlan.ScheduleFloorPlan(now);
            }
            if (chestCarryFloorPlan.IsIdle) return;   // 本层已经排空过：失败项等下一次换层（原生 `failedList` 同语义）
            if (chestCarryFloorPlan.IsWaiting(now)) return;
            if (Dungeon.IsGenerating)
            {
                chestCarryFloorPlan.DeferForGeneration(now);
                return;
            }
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.loadedFloor != hostFloorCounter) return;
            int budget = ChestCarrySpawnsPerFrame;
            bool passComplete = true;
            for (int i = 0; i < hostChestCarryOrder.Count; )
            {
                long key = hostChestCarryOrder[i];
                HostChestCarry entry;
                if (!hostChestCarries.TryGetValue(key, out entry))
                {
                    hostChestCarryOrder.RemoveAt(i);
                    continue;
                }
                if (hostFloorCounter <= entry.floorReceived) { i++; continue; }
                int used = ProcessHostCarry(entry, budget);
                budget -= used;
                if (CarryFullyDecided(entry))
                {
                    hostChestCarries.Remove(key);
                    hostChestCarryOrder.RemoveAt(i);
                    RememberResolvedCarryToken(entry.token, entry.slot);
                    if (budget <= 0)
                    {
                        passComplete = false;
                        break;
                    }
                    continue;
                }
                if (budget <= 0)
                {
                    passComplete = false;   // 预算用尽：本帧到此为止，下一帧接着排
                    break;
                }
                i++;
            }
            if (passComplete) chestCarryFloorPlan.CompleteTraversal();
        }

        private static long ChestCarryKey(int slot, uint token)
        {
            return ((long)slot << 32) | token;
        }

        // "这个 token 已经落地过"的有界记忆（128 条 FIFO）：晚到的重发据此回答"重复"，绝不重复登记。
        private void RememberResolvedCarryToken(uint token, int slot = 0)
        {
            long key = ChestCarryKey(slot, token);
            if (token == 0u || !hostCarryResolvedTokens.Add(key)) return;
            hostCarryResolvedOrder.Add(key);
            while (hostCarryResolvedOrder.Count > ChestCarryResolvedTokenLimit)
            {
                hostCarryResolvedTokens.Remove(hostCarryResolvedOrder[0]);
                hostCarryResolvedOrder.RemoveAt(0);
            }
        }

        // V04（0x9D）：保留最近广播过的移除包，并在同一 token 的宣告重发到来时**定向**重发一次。
        private void RememberHostCarryResolve(uint token, byte[] packet)
        {
            if (token == 0u || packet == null) return;
            byte slot = packet[ChestCarryWire.SlotOffset];
            long key = ChestCarryKey(slot, token);
            byte[] previous;
            if (hostCarryResolvePackets.TryGetValue(key, out previous))
            {
                uint previousToken, incomingToken;
                List<ChestCarryWire.RemoveRecord> merged, incoming;
                if (!ChestCarryWire.ReadRemove(previous, out previousToken, out merged)
                    || !ChestCarryWire.ReadRemove(packet, out incomingToken, out incoming)
                    || previousToken != token || incomingToken != token) return;
                for (int i = 0; i < incoming.Count; i++)
                {
                    bool known = false;
                    for (int j = 0; j < merged.Count; j++)
                        if (merged[j].ordinal == incoming[i].ordinal) { known = true; break; }
                    if (!known) merged.Add(incoming[i]);
                }
                byte[] combined = ChestCarryWire.BuildRemove(token, merged, slot);
                if (combined != null) hostCarryResolvePackets[key] = combined;
                return;
            }
            hostCarryResolvePackets[key] = packet;
            hostCarryResolvePacketOrder.Add(key);
            while (hostCarryResolvePacketOrder.Count > ChestCarryResolvedTokenLimit)
            {
                hostCarryResolvePackets.Remove(hostCarryResolvePacketOrder[0]);
                hostCarryResolvePacketOrder.RemoveAt(0);
            }
        }

        private void ResendHostCarryResolve(PeerHandle target, uint token, int slot = 0)
        {
            byte[] packet;
            if (!hostCarryResolvePackets.TryGetValue(ChestCarryKey(slot, token), out packet) || packet == null) return;
            // 幂等：接收端按 (slot, token, ordinal) 去重，重复的移除只算 ignored，不会重播一口箱子。
            chestCarryState.chestCarryResolveResent++;
            ChestCarryLog("resolve", "CHESTCARRY: resolve re-sent token=" + token + " (announce retried)");
            SendWorldPacket(packet, target);
        }

        private static bool CarryFullyDecided(HostChestCarry entry)
        {
            for (int i = 0; i < entry.resolved.Count; i++)
                if (!entry.resolved[i]) return false;
            return true;
        }

        // 返回本帧消耗的预算（尝试生成的条数）。
        private int ProcessHostCarry(HostChestCarry entry, int budget)
        {
            int used = 0;
            bool failedQualityChanged = false;
            List<ChestCarryWire.RemoveRecord> placed = new List<ChestCarryWire.RemoveRecord>();
            for (int i = 0; i < entry.records.Count; i++)
            {
                if (entry.resolved[i] || entry.lastAttemptedFloor[i] >= hostFloorCounter) continue;
                if (used >= budget) break;
                used++;
                entry.lastAttemptedFloor[i] = hostFloorCounter;
                ChestCarryWire.Record decision;
                IntVector2 cell;
                bool toBossFoyer;
                bool spawned = SpawnCarriedChest(entry.records[i], entry.doubleTeleporters,
                    out decision, out cell, out toBossFoyer);
                if (spawned)
                {
                    entry.resolved[i] = true;
                    if (entry.localItem != null) RemoveCachedChest(entry.localItem, entry.localData[i]);
                    ChestCarryWire.RemoveRecord placedEntry = new ChestCarryWire.RemoveRecord();
                    placedEntry.ordinal = (ushort)i;
                    placedEntry.floor = hostFloorCounter;
                    placedEntry.x = cell.x;
                    placedEntry.y = cell.y;
                    placedEntry.quality = decision.quality;
                    placedEntry.flags = decision.flags;
                    placedEntry.pad = decision.pad;
                    placed.Add(placedEntry);
                    chestCarryState.chestCarrySpawned++;
                    ChestCarryLog("spawn", "CHESTCARRY: spawned token=" + entry.token + " ordinal=" + i
                        + " slot=" + entry.slot + " cell=" + cell.x + "," + cell.y
                        + " quality=" + ChestCarrryQualityName(decision.quality) + " flags=" + decision.flags
                        + " upgraded=" + (decision.quality != entry.records[i].quality ? 1 : 0)
                        + " bossFoyer=" + (toBossFoyer ? 1 : 0) + " syn=" + (entry.doubleTeleporters ? 1 : 0));
                    entry.records[i] = decision;
                    continue;
                }
                if (decision.quality != entry.records[i].quality) failedQualityChanged = true;
                entry.records[i] = decision;
                chestCarryFailed++;
                if (entry.localItem != null)
                {
                    // 主机自己的缓存：放回 `m_chestos`（下一次换层重新捕获 = 原生 failedList）。
                    if (entry.localData[i] != null)
                        entry.localData[i].Deserialize(ChestCarryWire.Serialize(decision.quality, decision.flags));
                    List<CachedChestData> chestos = ChestCarryChestos(entry.localItem);
                    if (chestos != null && entry.localData[i] != null && !chestos.Contains(entry.localData[i]))
                        chestos.Add(entry.localData[i]);
                    entry.resolved[i] = true;
                }
                // 远端登记的条目：**不**标记 resolved、也**不**发 0x9D ⇒ 登记表留着，下一次换层再试
                // （原生 `failedList` 语义；客户端那边对应的缓存条目也仍然在它的 `m_chestos` 里）。
                ChestCarryLog("spawn", "CHESTCARRY: placement failed token=" + entry.token + " ordinal=" + i
                    + " slot=" + entry.slot + " (kept for the next floor)");
            }
            if (failedQualityChanged && entry.localItem == null)
            {
                foreach (Peer peer in peers.Values)
                {
                    if (peer.assignedSlot != entry.slot) continue;
                    SendChestCarryAck(peer.handle, entry.token, ChestCarryWire.AckDuplicate,
                        ChestCarryWire.ReasonNone, entry.records);
                    break;
                }
            }
            if (placed.Count > 0)
            {
                byte[] packet = ChestCarryWire.BuildRemove(entry.token, placed, (byte)entry.slot);
                if (packet != null)
                {
                    int ends = 1 + (peers != null ? peers.Count : 0);
                    chestCarryState.chestCarryResolvesSent++;
                    ChestCarryLog("resolve", "CHESTCARRY: resolve sent token=" + entry.token + " slot=" + entry.slot
                        + " placed=" + placed.Count + " ends=" + ends + " " + ChestCarryWire.DescribeRemove(packet));
                    BroadcastWorldPacket(packet);
                    RememberHostCarryResolve(entry.token, packet);
                }
            }
            return used;
        }

        // 主机裁决 + 生成。目标房与升档按原生同一判据（`:87-92` / `:47-66`），落点按原生同一段搜索
        // （`:97-141`：先目标房，失败换另一间房）。
        private bool SpawnCarriedChest(ChestCarryWire.Record record, bool doubleTeleporters,
            out ChestCarryWire.Record decision, out IntVector2 cell, out bool toBossFoyer)
        {
            decision = record;
            cell = IntVector2.Zero;
            toBossFoyer = false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            RoomHandler entrance = gm.Dungeon.data.Entrance;
            if (entrance == null) return false;
            RoomHandler room = entrance;
            int quality = record.quality;
            bool toBoss = ChestCarryWire.TargetsBossFoyer(doubleTeleporters, UnityEngine.Random.value);
            toBossFoyer = toBoss;
            RoomHandler foyer = null;
            if (toBoss)
            {
                try { foyer = ChestTeleporterItem.FindBossFoyer(); }
                catch (NullReferenceException) { foyer = null; }
                if (foyer != null) room = foyer;
                quality = ChestCarryWire.UpgradeCode(quality);
            }
            decision.quality = (sbyte)quality;
            IntVector2? found = ChestCarryFindCell(room);
            if (!found.HasValue)
            {
                if (!toBoss)
                {
                    try { foyer = ChestTeleporterItem.FindBossFoyer(); }
                    catch (NullReferenceException) { foyer = null; }
                }
                RoomHandler other = room == entrance
                    ? (foyer ?? entrance)
                    : entrance;
                if (other != room) found = ChestCarryFindCell(other);
            }
            if (!found.HasValue) return false;
            cell = found.Value;
            try
            {
                string serialized = ChestCarryWire.Serialize(quality, record.flags);
                if (serialized == null) return false;
                CachedChestData data = new CachedChestData(serialized);
                data.SpawnChest(cell);
                MarkChestCarryOccupied(cell);
            }
            catch (Exception error)
            {
                LogBoth("Chest carry host spawn failed: " + error.Message);
                return false;
            }
            return true;
        }

        private static IntVector2? ChestCarryFindCell(RoomHandler room)
        {
            if (room == null) return null;
            // 原生判据（`decompiled/ChestTeleporterItem.cs:97-110`）：5x5 全部在界内、非 PIT、未被占用。
            CellValidator validator = delegate(IntVector2 c)
            {
                for (int n = 0; n < 5; n++)
                    for (int k = 0; k < 5; k++)
                    {
                        IntVector2 probe = new IntVector2(c.x + n, c.y + k);
                        if (!GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(probe)) return false;
                        if (GameManager.Instance.Dungeon.data[probe].type == CellType.PIT) return false;
                        if (GameManager.Instance.Dungeon.data[probe].isOccupied) return false;
                    }
                return true;
            };
            IntVector2? cell = room.GetRandomAvailableCell(IntVector2.One * 5, CellTypes.FLOOR,
                canPassOccupied: false, cellValidator: validator);
            if (!cell.HasValue) return null;
            return cell.Value + IntVector2.One;
        }

        private void SendChestCarryAck(PeerHandle target, uint token, byte status, byte reason,
            List<ChestCarryWire.Record> records = null)
        {
            byte[] packet = ChestCarryWire.BuildAck(token, status, reason, records);
            if (packet == null) return;
            SendWorldPacket(packet, target);
        }

        private void TickChestCarry(float dt)
        {
            if (!sessionStarted || !chestCarryAuthorityEnabled) return;
            if (IsClient) TickChestCarryAnnounces();
            else TickChestCarryPlan();
        }

        private void ChestCarryLog(string channel, string message)
        {
            float last;
            if (chestCarryLogLast.TryGetValue(channel, out last) && Time.unscaledTime - last < 1f)
            {
                chestCarryFloorPlan.CountSuppressedLog();
                return;
            }
            chestCarryLogLast[channel] = Time.unscaledTime;
            LogBoth(message + chestCarryFloorPlan.SuppressionSuffix);
            chestCarryFloorPlan.ClearSuppressedLogs();
        }

    }
}
