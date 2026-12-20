using System;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // P5-10 Magnificence 全局掉落调控器（四人共享一个计数器，主机权威）。
    //
    // 原生机制（反编译逐条核对，这是本模块的全部依据）：
    //   · 分量一 `Item Magnificence`：`PlayerStats.m_magnificence`（跨层保留）+ `m_floorMagnificence`
    //     （层内），getter `PlayerStats.Magnificence` 返回两者之和（`decompiled/PlayerStats.cs:67-73`）。
    //     拾取时由 `PickupObject.HandleMagnficence()`（`decompiled/PickupObject.cs:199-222`）写入：
    //     先加 `additionalMagnificenceModifier`，再按品质 A/S 各 +1 —— 但 `ItemRespectsHeartMagnificence`
    //     为真时**不加品质那一分**（基础心容器就是这一类）。`AddFloorMagnificence` 只加不减，
    //     `ToNextLevel()` 在换层时把 floor 分量并进 permanent（`decompiled/PlayerStats.cs:530-540`）。
    //   · 分量二 `Generated Magnificence`：`Dungeonator.Dungeon.GeneratedMagnificence`（每层一个新
    //     `Dungeon` 实例，因此天然不跨层）。层生成时 `RewardManager.GenerationSpawnRewardChestAt`
    //     对目标品质 A/S 的箱子 +1（`decompiled/RewardManager.cs:1076-1084`）——即"红箱 + 黑箱数量"；
    //     打开或摧毁由 `Chest.HandleGeneratedMagnificence()` −1（`decompiled/Chest.cs:1076-1083`，
    //     调用点 :783 开箱 / :829 摧毁 / :1138）。
    //   · 唯一的读取点：`FloorRewardData.DetermineCurrentMagnificence(bool isGenerationForMagnificence)`
    //     （`decompiled/FloorRewardData.cs:133-145`）—— `PrimaryPlayer.stats.Magnificence + gen`
    //     （`isGenerationForMagnificence` 为真时 `gen × 2`）。**注意它只读主机自己的 PrimaryPlayer**，
    //     所以四人各自的拾取在原生下根本不汇合：谁开到好箱，后面的箱子就开始分叉，并复利累积。
    //   · 降级判定：`MagnificenceConstants.ModifyQualityByMagnificence`（`decompiled/MagnificenceConstants.cs`），
    //     `keep = 0.006260342 + 0.9935921·e^(−1.626339·M)`，`M ≥ 1` 时降到 79.84% 起；
    //     降级后按**同分布去掉 A/S**重掷（dChance/cChance/bChance），所以"只出 D/C/B"是原生行为。
    //     `Seven-Leaf Clover` 在 `GenerationSpawnRewardChestAt`/`SpawnRewardChestAt` 里**在降级判定之后**
    //     直接覆盖目标品质为 A/S（`decompiled/RewardManager.cs:1011,1026`），即"对宝箱房宝箱覆盖 magnificence"。
    //
    // 本模块的形状（为什么不是"再写一份计数器"）：
    //   1) **权威状态在 mod 自己手里**：`magnificenceItem`（跨层保留、永不减少）与 `magnificenceGenerated`
    //      （本层红/黑箱）；主机在会话内是唯一权威。
    //   2) **公式落点**：`FloorRewardData.DetermineCurrentMagnificence` 的 postfix（`MagnificenceCurrentPostfix`）
    //      把 M 钉成 `MagnificenceM()`——`item + gen` / `item + gen×2`。这样无论原生读的是谁的
    //      PrimaryPlayer，四个分量输入都来自同一份全局账；客户端也拿到同一个 M（镜像值），
    //      于是任何一端的本地掷点都不会因为"我这边的 magnificence 还没涨"而分叉。
    //   3) **拾取归属**：`PickupObject.HandleMagnficence` 的 postfix。挂在这里而不是挂
    //      `PassiveItem/Gun/PlayerItem.Pickup` 的理由是"原生门禁一字不改地继承"：
    //      foyer 门禁在 `HandleEncounterable`（`decompiled/PickupObject.cs:190-193`），
    //      `m_pickedUpThisRun`（首次拾取才计数）、`ItemRespectsHeartMagnificence`（心容器不计）、
    //      `additionalMagnificenceModifier`（Lament Configurum 虽是 B 档但要计）、Paradox 起始物品不计/
    //      丢下再捡起计 —— 全部由原生的同一处代码决定，我们只读它算出来的增量。
    //      本端拾取只可能是"本机这名玩家"的（mod 的拾取仲裁前缀要求 `player == PrimaryPlayer`，
    //      见 `EtgMultiplayerPickups.cs:461`），所以归属不需要额外的槽位字段。
    //   4) **生成/开箱的 −1/+1 不重复实现**：`RewardManager`（+1）与 `Chest`（−1）已经是原生权威账，
    //      主机直接读 `Dungeon.GeneratedMagnificence` 当作 `magnificenceGenerated`，再挂钩子
    //      **只会双计**。客户端那一份被我们每帧改写（原生在客户端也会 +1/−1，但那是装饰性的）。
    //   5) **层间保存/退出重置为 0**：权威状态只活在主机进程里，随会话/新局归零（见 `ResetMagnificenceRun`）；
    //      item 分量在**换层**时保留（原版靠 `ToNextLevel`，我们靠自己的字段）。
    //      快速重开时角色起始物会走正常拾取路径（原生 foyer 门禁不拦），因此"快速重开会给 1"
    //      这条原版行为也被继承下来。
    //
    // 协议：两个**加法型** opcode（不动 `WireProtocol.Revision`）。旧端不认识这两个类型，
    // 会在 `IsCompletePacket`/`IsWorldPayload` 两处被丢掉，因此新旧混跑时本机制在新端之间成立。
    //   · `MsgMagnificenceState` (0x8E) 主机 → 全体：整份权威状态（幂等，心跳 + 变化时发）。
    //   · `MsgMagnificencePickup` (0x8F) 客户端 → 主机：**累计量**上报（不是增量事件）。
    //     上报累计量的好处是丢包自愈：主机回执每槽位"已采纳的累计量"，客户端只要发现自己那一格
    //     落后就每 0.5 秒重发一次；重复的包在主机侧是幂等的（delta = sum − 已采纳，重复即 0）。
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgMagnificenceState = MagnificenceWire.State;   // host -> clients（楼层作用域）
        private const byte MsgMagnificencePickup = MagnificenceWire.Pickup;  // client -> host（楼层作用域）
        private const int MagnificenceStateSize = MagnificenceWire.StateSize;
        private const int MagnificencePickupSize = MagnificenceWire.PickupSize;
        private const int MagnificenceSlots = MaxPeers + 1;
        // 主机心跳：即使什么都没变也重播一次，晚加入/刚重连的客户端因此不需要单独的"补发"路径。
        private const float MagnificenceBroadcastInterval = 0.5f;
        // 客户端重发未获回执的上报的间隔。
        private const float MagnificenceReportInterval = 0.5f;
        // 一份上报里最多认这么多（丢掉一份被篡改/陈旧的包不会把计数器顶飞；正常一局的单次上报远小于它）。
        private const float MagnificenceMaxReportDelta = 16f;
        private const float MagnificenceGeneratedCap = 64f;
        private const float MagnificenceItemCap = 4096f;
        private const byte MagnificenceStateAuthoritative = 0x01;

        // ---- 权威状态（主机） / 采纳状态（客户端） ----
        private float magnificenceItem;          // item 分量：跨层保留、永不减少
        private float magnificenceGenerated;     // generated 分量：本层红/黑箱（主机读原生，客户端采纳）
        private uint magnificenceRevision;       // 状态版本（单调；换局归零）
        private byte magnificenceRunEpoch = 1;   // 主机权威的"本局"标识；换局 +1（0 = 未知，客户端专用）
        private int magnificenceFloor;           // 本机当前层（换层只影响 generated 分量）
        private readonly float[] magnificenceAcceptedSum = new float[MagnificenceSlots];
        // 每个槽位"当前采纳的是哪一本账"（客户端在上报里带自己的账本号）。换局/重连后客户端会从 0
        // 重新累计并换号，主机据此把该槽位的基线归零——否则"新账第 1 次拾取"会因为小于旧基线被吞掉。
        private readonly byte[] magnificenceAcceptedLedger = new byte[MagnificenceSlots];
        private bool magnificenceHaveState;      // 客户端：是否已经采纳过至少一份权威状态
        private bool magnificenceRunActive;      // 本局是否已被本模块接管
        private bool magnificenceStateDirty;     // 有待广播的状态变化（主机）
        private sealed class MagnificenceLocalState
        {
            public uint magnificenceSeenEpoch;      // 上一次看到的 `sessionEpoch`（换会话 = 换局）

            // ---- 计数（夹具读取；类型固定，见交付说明） ----
            public long magnificenceDowngrades;         // 实际发生的降级次数（A/S → D/C/B）
            public long magnificenceDowngradeChecks;    // 经过降级判定的次数（A/S 掷点的总数）
            public float magnificenceDowngradeLastM = -1f;
            public long magnificencePickupReports;      // 主机收到的拾取上报包数（含重复）
            public long magnificencePickupReportsRejected;
            public long magnificenceLedgerResets;       // 主机观察到的"上报方换了一本账"次数
            public long magnificenceStateSends;         // 主机实际发出的状态包数
            public long magnificenceStateReceives;      // 客户端收到的状态包数
            public long magnificenceStateApplies;       // 客户端实际采纳的状态数
            public long magnificenceLocalPickups;       // 本端观察到的、真正计分的拾取（含本地已上报的）
            public long magnificencePickupsIgnored;     // 走 `HandleMagnficence` 但增量为 0（心容器、消耗品…）
            public long magnificenceCurrentReads;       // `DetermineCurrentMagnificence` 被接管改写 M 的次数
            public long magnificenceBroadcastSkips;
            public long magnificenceLogged;
            // 交叉验证用（只读）：原生自己的账面动了多少次、一共动了多少。拾取钩子若因任何原因没生效，
            // 诊断里就会是"`nadd` 涨了而 `pk/lop` 不动"这种一眼可辨的形状，而不是静默丢分。
            public long magnificenceNativeAdds;
            public float magnificenceNativeAddTotal;
            // 客户端上报账本
            public float magnificenceLocalSum;          // 本端累计的 A/S 增量（本账内核单调不减；上报的就是它）
            public uint magnificenceLocalSeq;           // 本端上报序号（本账内核；诊断用）
            public byte magnificenceLocalLedger = 1;    // 本端账本号：每次清零累计量就换号（1..255，跳过 0）
            public int magnificenceLocalLastPickupId;
            public int magnificenceReportedFloor;       // 客户端：主机状态包里的层号（只读诊断）
            public float magnificenceBroadcastTimer;
            public float magnificenceReportTimer;
        }
        private readonly MagnificenceLocalState magnificenceLocalState = new MagnificenceLocalState();
        private long magnificencePickupsApplied;     // 已计入 item 分量的拾取事件数
        private long magnificenceResets;

        // ---- 客户端上报账本 ----
        private byte magnificenceAdoptedEpoch;       // 客户端采纳的本局标识（0 = 还不知道，先不上报）

        private static FieldInfo magnificencePermanentField;
        private static FieldInfo magnificenceFloorField;

        // 与原生 `HandleMagnficence` 逐字对应的增量：`additionalMagnificenceModifier`（Lament Configurum
        // 这类"档位不到 A/S 但要计"的例外）+ 品质分（A/S 各 1，`ItemRespectsHeartMagnificence` 为真时不加）。
        // 原版把 additional 增量原样加上（负值就会减），而清单明确"item 分量永不减少"，所以这里对负值取 0。
        private static float MagnificencePickupAmount(int quality, bool respectsHeartMagnificence, float additionalModifier)
        {
            float amount = 0f;
            if (!float.IsNaN(additionalModifier) && !float.IsInfinity(additionalModifier) && additionalModifier > 0f)
                amount += additionalModifier;
            if (!respectsHeartMagnificence
                && (quality == (int)PickupObject.ItemQuality.A || quality == (int)PickupObject.ItemQuality.S))
                amount += 1f;
            return amount;
        }

        // 清单的降级概率公式（`(1 − (0.006260342 + 0.9935921·e^(−1.626339·M))) × 100%`）：
        // M=0 → 0.015%、1 → 79.84%、2 → 95.53%、3 → 98.62%、4 → 99.23%、5 → 99.34%（数值表同）。
        private static float MagnificenceDowngradeChance(float m)
        {
            float keep = 0.006260342f + 0.9935921f * Mathf.Exp(-1.626339f * Mathf.Max(0f, m));
            return Mathf.Clamp01(1f - Mathf.Clamp01(keep));
        }

        // 本层 generated 分量的当前值：主机直接读原生账（层生成/开箱都在原生里记），客户端用采纳值。
        private float MagnificenceGeneratedNow()
        {
            // The received ledger describes the host's completed floor. During assembly
            // use this floor's running total, not that future result or the previous floor.
            if (generationAssemblyOpen)
                return generationAssemblyDungeon == null ? 0f
                    : Mathf.Clamp(generationAssemblyDungeon.GeneratedMagnificence, 0f, MagnificenceGeneratedCap);
            if (!IsClient)
            {
                GameManager gm = GameManager.Instance;
                if (gm != null && gm.Dungeon != null)
                    return Mathf.Clamp(gm.Dungeon.GeneratedMagnificence, 0f, MagnificenceGeneratedCap);
            }
            return magnificenceGenerated;
        }

        // 降级公式里的 M。`floorGeneratedChest` 为真时是"仅对层生成宝箱"的变体（gen × 2）。
        private float MagnificenceM(bool floorGeneratedChest)
        {
            float generated = MagnificenceGeneratedNow();
            return magnificenceItem + generated * (floorGeneratedChest ? 2f : 1f);
        }

        // ------------------------------------------------------------------
        // Harmony 钩子
        // ------------------------------------------------------------------
        private void InstallMagnificenceHooks(Harmony harmony)
        {
            InstallTrace("---- magnificence install begin pid="
                + System.Diagnostics.Process.GetCurrentProcess().Id);
            // ① 拾取归属：`PickupObject.HandleMagnficence` 的 postfix（原生门禁全部继承，只读增量）。
            InstallPatch(harmony, "PickupObject.HandleMagnficence", typeof(PickupObject), "HandleMagnficence",
                null, "MagnificencePickupPostfix");
            // ② 降级公式的输入：`FloorRewardData.DetermineCurrentMagnificence` 的 postfix，
            //    把原生"只读主机自己的 PrimaryPlayer"的结果改写成全局 M。
            InstallPatch(harmony, "FloorRewardData.DetermineCurrentMagnificence",
                typeof(FloorRewardData), "DetermineCurrentMagnificence", null, "MagnificenceCurrentPostfix");
            // ③ 降级计数：`MagnificenceConstants.ModifyQualityByMagnificence` 的 postfix（只计数，不改判定）。
            InstallPatch(harmony, "MagnificenceConstants.ModifyQualityByMagnificence",
                typeof(MagnificenceConstants), "ModifyQualityByMagnificence",
                null, "MagnificenceQualityPostfix");
            // ④ 只读的交叉验证：原生自己的 item 账面每动一次（`AddFloorMagnificence(m>0)`）记一笔。
            //    它不改任何状态；用途是让"拾取钩子真的生效了"在诊断里可证（`pk/lop` 与 `nadd` 必须一起涨）。
            InstallPatch(harmony, "PlayerStats.AddFloorMagnificence", typeof(PlayerStats),
                "AddFloorMagnificence", "MagnificenceNativeAddPrefix", null);
        }

        public static bool MagnificenceNativeAddPrefix(float __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 <= 0f) return true;
            plugin.magnificenceLocalState.magnificenceNativeAdds++;
            plugin.magnificenceLocalState.magnificenceNativeAddTotal += __0;
            return true;
        }

        public static void MagnificencePickupPostfix(PickupObject __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            try
            {
                plugin.NoteLocalMagnificencePickup((int)__instance.quality, __instance.ItemRespectsHeartMagnificence,
                    __instance.additionalMagnificenceModifier, __instance.PickupObjectId);
            }
            catch (Exception e) { plugin.LogBoth("magnificence pickup note failed: " + e.Message); }
        }

        public static void MagnificenceCurrentPostfix(ref float __result, bool __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.magnificenceLocalState.magnificenceCurrentReads++;
            __result = plugin.MagnificenceM(__0);
        }

        public static void MagnificenceQualityPostfix(PickupObject.ItemQuality __0, float __1,
            ref PickupObject.ItemQuality __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.NoteMagnificenceDowngradeRoll(__0, __1, __result);
        }

        // `m` 就是原生这一次判定真正用的 M（也就是本模块在 `DetermineCurrentMagnificence` 里钉下的那一个）。
        private void NoteMagnificenceDowngradeRoll(PickupObject.ItemQuality target, float m,
            PickupObject.ItemQuality result)
        {
            if (target != PickupObject.ItemQuality.A && target != PickupObject.ItemQuality.S) return;
            magnificenceLocalState.magnificenceDowngradeChecks++;
            magnificenceLocalState.magnificenceDowngradeLastM = m;
            if (result == target) return;
            magnificenceLocalState.magnificenceDowngrades++;
            if (magnificenceLocalState.magnificenceLogged < 12)
            {
                magnificenceLocalState.magnificenceLogged++;
                LogBoth("magnificence downgrade " + target + " -> " + result
                    + " M=" + m.ToString("0.##", CultureInfo.InvariantCulture)
                    + " chance=" + MagnificenceDowngradeChance(m)
                        .ToString("0.###", CultureInfo.InvariantCulture));
            }
        }

        // 本端（本机这名玩家）发生了一次 A/S 拾取。主机直接入账，客户端累计后上报。
        private void NoteLocalMagnificencePickup(int quality, bool respectsHeartMagnificence,
            float additionalModifier, int pickupId)
        {
            if (!sessionStarted || settlementFinalized || applyingRecovery) return;
            float delta = MagnificencePickupAmount(quality, respectsHeartMagnificence, additionalModifier);
            if (delta <= 0f)
            {
                magnificenceLocalState.magnificencePickupsIgnored++;
                return;
            }
            magnificenceLocalState.magnificenceLocalPickups++;
            magnificenceLocalState.magnificenceLocalLastPickupId = pickupId;
            if (!IsClient)
            {
                magnificenceItem = Mathf.Clamp(magnificenceItem + delta, 0f, MagnificenceItemCap);
                magnificencePickupsApplied++;
                magnificenceRevision++;
                magnificenceStateDirty = true;
            }
            else
            {
                magnificenceLocalState.magnificenceLocalSum += delta;
                magnificenceLocalState.magnificenceLocalSeq++;
                SendMagnificenceReport();
            }
            // 立刻把权威值写回原生账：本机 `PrimaryPlayer.stats` 里的这一次本地加数不能留下
            // （否则主机的原生读会多算一次、客户端的值会与全局不一致）。
            MirrorMagnificenceToNative();
        }

        // ------------------------------------------------------------------
        // 原生镜像：把权威值写进原生的两个分量，让任何仍走原生读的路径拿到同一个数
        // ------------------------------------------------------------------
        private static void ResolveMagnificenceFields()
        {
            if (magnificencePermanentField == null)
                magnificencePermanentField = AccessTools.Field(typeof(PlayerStats), "m_magnificence");
            if (magnificenceFloorField == null)
                magnificenceFloorField = AccessTools.Field(typeof(PlayerStats), "m_floorMagnificence");
        }

        private void MirrorMagnificenceToNative()
        {
            if (!sessionStarted) return;
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            ResolveMagnificenceFields();
            // item 分量写进 permanent 分、floor 分保持 0：于是原生 getter `Magnificence` 恰好等于权威值，
            // 换层时原生 `ToNextLevel()` 搬的也是 0（不会与我们的跨层保留打架）。
            PlayerController player = gm.PrimaryPlayer;
            if (player != null && player.stats != null)
            {
                try
                {
                    if (magnificencePermanentField != null)
                        magnificencePermanentField.SetValue(player.stats, magnificenceItem);
                    if (magnificenceFloorField != null)
                        magnificenceFloorField.SetValue(player.stats, 0f);
                }
                catch (Exception) { }
            }
            // generated 分量：客户端改写原生账（它自己那份是装饰性的）；主机那一份**就是**权威源，不写回。
            if (IsClient && !generationAssemblyOpen)
            {
                Dungeon dungeon = gm.Dungeon;
                if (dungeon != null)
                {
                    try { dungeon.GeneratedMagnificence = magnificenceGenerated; }
                    catch (Exception) { }
                }
            }
        }

        // ------------------------------------------------------------------
        // 每帧
        // ------------------------------------------------------------------
        private void TickMagnificence(float dt)
        {
            if (!sessionStarted)
            {
                if (magnificenceRunActive) ResetMagnificenceRun("session ended");
                return;
            }
            // 换会话（新的 epoch）= 换局：item 分量从这里归零，原版"层间保存/退出把 magnificence
            // 重置为 0"的那条捷径在 mod 里没有立足点（权威值是主机进程内的内存）。
            if (sessionEpoch != magnificenceLocalState.magnificenceSeenEpoch)
            {
                magnificenceLocalState.magnificenceSeenEpoch = sessionEpoch;
                ResetMagnificenceRun("session epoch changed");
            }
            // 换层（也含"回到 0 层/前厅"）：item 分量**跨层保留**，generated 分量跟着本层重算（不跨层）。
            // "换局"不在这里判定——那是 `sessionEpoch`/`sessionStarted` 的事（两端同时变），
            // 免得出现"一端归零、另一端没归零"的错位（那正是本模块要消灭的分歧）。
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (floor != magnificenceFloor)
            {
                magnificenceFloor = floor;
                magnificenceGenerated = IsClient ? 0f : MagnificenceGeneratedNow();
                magnificenceRevision++;
                magnificenceStateDirty = true;
                if (magnificenceLocalState.magnificenceLogged < 16)
                {
                    magnificenceLocalState.magnificenceLogged++;
                    LogBoth("magnificence floor " + floor + " item="
                        + magnificenceItem.ToString("0.##", CultureInfo.InvariantCulture)
                        + " generated=" + magnificenceGenerated.ToString("0.##", CultureInfo.InvariantCulture));
                }
            }
            if (!magnificenceRunActive)
            {
                magnificenceRunActive = true;
                magnificenceRevision++;
                magnificenceStateDirty = true;
            }
            MirrorMagnificenceToNative();
            if (IsClient) TickMagnificenceClient(dt);
            else TickMagnificenceHost(dt);
        }

        private void TickMagnificenceHost(float dt)
        {
            float generated = MagnificenceGeneratedNow();
            if (Mathf.Abs(generated - magnificenceGenerated) > 0.001f)
            {
                // 层生成 +1 / 开箱摧毁 −1 都是原生的账（`RewardManager.GenerationSpawnRewardChestAt`、
                // `Chest.HandleGeneratedMagnificence`），主机只读它并广播。这里不重复挂钩，免得双计。
                magnificenceGenerated = generated;
                magnificenceRevision++;
                magnificenceStateDirty = true;
            }
            magnificenceLocalState.magnificenceBroadcastTimer += dt;
            if (!magnificenceStateDirty && magnificenceLocalState.magnificenceBroadcastTimer < MagnificenceBroadcastInterval) return;
            magnificenceLocalState.magnificenceBroadcastTimer = 0f;
            magnificenceStateDirty = false;
            BroadcastMagnificenceState();
        }

        private void TickMagnificenceClient(float dt)
        {
            magnificenceLocalState.magnificenceReportTimer += dt;
            if (magnificenceLocalState.magnificenceReportTimer < MagnificenceReportInterval) return;
            magnificenceLocalState.magnificenceReportTimer = 0f;
            if (!MagnificenceReportOutstanding()) return;
            SendMagnificenceReport();
        }

        // ------------------------------------------------------------------
        // 主机 → 客户端：权威状态
        // ------------------------------------------------------------------
        [StructLayout(LayoutKind.Explicit)]
        private struct MagnificenceWord
        {
            [FieldOffset(0)] public uint Bits;
            [FieldOffset(0)] public float Value;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        private byte[] BuildMagnificenceStatePacket()
        {
            byte[] packet = new byte[MagnificenceStateSize];
            new MagnificenceWord { Bits = unchecked((uint)Magic) }.Write(packet, 0);
            packet[4] = MsgMagnificenceState;
            packet[5] = magnificenceRunEpoch;
            packet[6] = MagnificenceStateAuthoritative;
            packet[7] = ProtocolRevision;
            new MagnificenceWord { Bits = magnificenceRevision }.Write(packet, 8);
            new MagnificenceWord { Value = magnificenceItem }.Write(packet, 12);
            new MagnificenceWord { Value = magnificenceGenerated }.Write(packet, 16);
            new MagnificenceWord { Bits = (uint)Mathf.Max(0, magnificenceFloor) }.Write(packet, 20);
            for (int slot = 0; slot < MagnificenceSlots; slot++)
                new MagnificenceWord { Value = magnificenceAcceptedSum[slot] }.Write(packet, 24 + slot * 4);
            new MagnificenceWord { Bits = (uint)magnificencePickupsApplied }.Write(packet, 40);
            return packet;
        }

        private void BroadcastMagnificenceState()
        {
            if (IsClient) return;
            if (BroadcastWorldPacket(BuildMagnificenceStatePacket())) magnificenceLocalState.magnificenceStateSends++;
            else magnificenceLocalState.magnificenceBroadcastSkips++;
        }

        private void AcceptMagnificenceState(byte[] data)
        {
            if (data == null || data.Length != MagnificenceStateSize) return;
            if (data[7] != ProtocolRevision || (data[6] & MagnificenceStateAuthoritative) == 0) return;
            byte epoch = data[5];
            if (epoch == 0) return;
            float item = BitConverter.ToSingle(data, 12);
            float generated = BitConverter.ToSingle(data, 16);
            if (float.IsNaN(item) || float.IsInfinity(item)
                || float.IsNaN(generated) || float.IsInfinity(generated)) return;
            magnificenceLocalState.magnificenceStateReceives++;
            uint revision = BitConverter.ToUInt32(data, 8);
            bool newEpoch = epoch != magnificenceAdoptedEpoch;
            if (!newEpoch && magnificenceHaveState
                && unchecked((int)(revision - magnificenceRevision)) <= 0) return;
            if (newEpoch)
            {
                // 主机的换局：本端累计量/回执基线一起作废（换一本账，见 `ClearMagnificenceLocalLedger`）。
                magnificenceAdoptedEpoch = epoch;
                ClearMagnificenceLocalLedger();
                for (int slot = 0; slot < MagnificenceSlots; slot++) magnificenceAcceptedSum[slot] = 0f;
            }
            magnificenceRevision = revision;
            magnificenceItem = Mathf.Clamp(item, 0f, MagnificenceItemCap);
            magnificenceGenerated = Mathf.Clamp(generated, 0f, MagnificenceGeneratedCap);
            for (int slot = 0; slot < MagnificenceSlots; slot++)
                magnificenceAcceptedSum[slot] = BitConverter.ToSingle(data, 24 + slot * 4);
            // 只读诊断：主机报来的层号（本端自己的层号由 `myFloor` 决定，不用它覆盖换层判定）。
            magnificenceLocalState.magnificenceReportedFloor = (int)BitConverter.ToUInt32(data, 20);
            // 主机报的"已采纳拾取数"（只读诊断：两端的这一格应当收敛到同一个数）。
            magnificencePickupsApplied = BitConverter.ToUInt32(data, 40);
            magnificenceHaveState = true;
            magnificenceRunActive = true;
            magnificenceLocalState.magnificenceStateApplies++;
            MirrorMagnificenceToNative();
            if (magnificenceLocalState.magnificenceLogged < 20)
            {
                magnificenceLocalState.magnificenceLogged++;
                LogBoth("magnificence state epoch=" + epoch + " rev=" + revision + " item="
                    + magnificenceItem.ToString("0.##", CultureInfo.InvariantCulture) + " gen="
                    + magnificenceGenerated.ToString("0.##", CultureInfo.InvariantCulture)
                    + " accepted=" + magnificenceAcceptedSum[mySlot].ToString("0.##", CultureInfo.InvariantCulture)
                    + " mine=" + magnificenceLocalState.magnificenceLocalSum.ToString("0.##", CultureInfo.InvariantCulture));
            }
        }

        // ------------------------------------------------------------------
        // 客户端 → 主机：累计量上报（幂等、丢包自愈）
        // ------------------------------------------------------------------
        private byte[] BuildMagnificenceReportPacket()
        {
            byte[] packet = new byte[MagnificencePickupSize];
            new MagnificenceWord { Bits = unchecked((uint)Magic) }.Write(packet, 0);
            packet[4] = MsgMagnificencePickup;
            packet[5] = magnificenceAdoptedEpoch;
            packet[6] = magnificenceLocalState.magnificenceLocalLedger;
            packet[7] = ProtocolRevision;
            new MagnificenceWord { Value = magnificenceLocalState.magnificenceLocalSum }.Write(packet, 8);
            new MagnificenceWord { Bits = magnificenceLocalState.magnificenceLocalSeq }.Write(packet, 12);
            new MagnificenceWord { Bits = (uint)Mathf.Max(0, myFloor) }.Write(packet, 16);
            new MagnificenceWord { Bits = unchecked((uint)magnificenceLocalState.magnificenceLocalLastPickupId) }.Write(packet, 20);
            return packet;
        }

        private bool MagnificenceReportOutstanding()
        {
            if (!IsClient || mySlot == 0 || mySlot >= MagnificenceSlots) return false;
            if (magnificenceAdoptedEpoch == 0 || magnificenceLocalState.magnificenceLocalSeq == 0) return false;
            // 回执（主机每槽位已采纳的累计量）还没追上本端的累计量 —— 说明有一份上报丢了。
            return magnificenceLocalState.magnificenceLocalSum > magnificenceAcceptedSum[mySlot] + 0.0001f;
        }

        private void SendMagnificenceReport()
        {
            if (!IsClient || mySlot == 0 || mySlot >= MagnificenceSlots) return;
            if (!sessionStarted || magnificenceAdoptedEpoch == 0) return;
            SendWorldPacket(BuildMagnificenceReportPacket(), manualPeer);
        }

        private void HandleMagnificencePickupPacket(int slot, byte[] data)
        {
            if (data == null || data.Length != MagnificencePickupSize || data[7] != ProtocolRevision) return;
            // 槽位取自**这一条连接**的分配结果（`connection.assignedSlot`），不信包里的自称。
            AcceptMagnificenceReport(slot, data[5], data[6], BitConverter.ToSingle(data, 8),
                BitConverter.ToUInt32(data, 12), (int)BitConverter.ToUInt32(data, 16),
                BitConverter.ToInt32(data, 20));
        }

        private bool AcceptMagnificenceReport(int slot, byte epoch, byte ledger, float sum, uint seq,
            int floor, int pickupId)
        {
            if (IsClient || !sessionStarted) return false;
            if (slot <= 0 || slot >= MagnificenceSlots) return false;
            if (float.IsNaN(sum) || float.IsInfinity(sum) || sum < 0f) return false;
            magnificenceLocalState.magnificencePickupReports++;
            if (epoch != magnificenceRunEpoch)
            {
                // 上一局的上报：丢弃，并立刻重播本局状态，让那个客户端带上新的 epoch 重新起算。
                magnificenceLocalState.magnificencePickupReportsRejected++;
                magnificenceStateDirty = true;
                return false;
            }
            if (ledger != magnificenceAcceptedLedger[slot])
            {
                // 上报方换了一本账（换局/重连后从 0 重新累计）：基线归零、记下这本新账，
                // 这一份**不采纳** —— 客户端只要发现自己那一格落后就会继续重发（见
                // `MagnificenceReportOutstanding`），下一份才是正确基线。（直接采纳会把它换账前的
                // 那份旧上报重复计一次，宁可多一个往返。）
                magnificenceAcceptedLedger[slot] = ledger;
                magnificenceAcceptedSum[slot] = 0f;
                magnificenceLocalState.magnificenceLedgerResets++;
                magnificenceStateDirty = true;
                return false;
            }
            float previous = magnificenceAcceptedSum[slot];
            if (sum <= previous + 0.0001f) return true;   // 重复上报：幂等
            float delta = Mathf.Min(sum - previous, MagnificenceMaxReportDelta);
            magnificenceAcceptedSum[slot] = sum;
            magnificenceItem = Mathf.Clamp(magnificenceItem + delta, 0f, MagnificenceItemCap);
            magnificencePickupsApplied++;
            if (magnificenceLocalState.magnificenceLogged < 24)
            {
                magnificenceLocalState.magnificenceLogged++;
                LogBoth("magnificence pickup report slot=" + slot + " seq=" + seq + " sum="
                    + sum.ToString("0.##", CultureInfo.InvariantCulture) + " delta="
                    + delta.ToString("0.##", CultureInfo.InvariantCulture) + " floor=" + floor
                    + " pickup=" + pickupId + " -> item="
                    + magnificenceItem.ToString("0.##", CultureInfo.InvariantCulture));
            }
            magnificenceRevision++;
            MirrorMagnificenceToNative();
            // 立刻回执：上报方看到自己那一格追上就停止重发（不必等心跳）。
            BroadcastMagnificenceState();
            return true;
        }

        // ------------------------------------------------------------------
        // 换局 / 诊断
        // ------------------------------------------------------------------
        private void ResetMagnificenceRun(string reason)
        {
            magnificenceResetReason = reason;   // 只读诊断（见 DescribeMagnificence）
            magnificenceItem = 0f;
            magnificenceGenerated = 0f;
            magnificencePickupsApplied = 0;
            magnificenceRevision = 0;
            for (int slot = 0; slot < MagnificenceSlots; slot++)
            {
                magnificenceAcceptedSum[slot] = 0f;
                magnificenceAcceptedLedger[slot] = 0;
            }
            magnificenceFloor = IsClient ? myFloor : hostFloorCounter;
            magnificenceRunActive = sessionStarted;
            if (IsClient)
            {
                // 客户端：本端累计量归零并换一本账；同时等主机那一份状态带来本局的 epoch，
                // 在那之前不上报（上报会被 epoch 门丢掉）。
                magnificenceAdoptedEpoch = 0;
                magnificenceHaveState = false;
                ClearMagnificenceLocalLedger();
            }
            else
            {
                magnificenceRunEpoch = NextMagnificenceId(magnificenceRunEpoch);
                magnificenceRevision = 1;
                magnificenceStateDirty = true;
                if (sessionStarted) BroadcastMagnificenceState();
            }
            magnificenceResets++;
            LogBoth("magnificence run reset (" + reason + ") epoch=" + magnificenceRunEpoch
                + " item=" + magnificenceItem + " generated=" + magnificenceGenerated);
            MirrorMagnificenceToNative();
        }

        // 本端累计量清零 = 换一本账。上报里带账本号，主机因此能把该槽位的基线归零，
        // 不会把"新账第 1 次拾取"当成"小于旧基线"的重复包吞掉。
        private void ClearMagnificenceLocalLedger()
        {
            magnificenceLocalState.magnificenceLocalSum = 0f;
            magnificenceLocalState.magnificenceLocalSeq = 0;
            magnificenceLocalState.magnificenceLocalLastPickupId = 0;
            magnificenceLocalState.magnificenceLocalLedger = NextMagnificenceId(magnificenceLocalState.magnificenceLocalLedger);
        }

        private static byte NextMagnificenceId(byte current)
        {
            return current >= 255 ? (byte)1 : (byte)(current + 1);
        }

        private string magnificenceResetReason = "";

        private string DescribeMagnificence()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("item=").Append(magnificenceItem.ToString("0.##", CultureInfo.InvariantCulture))
                .Append(":gen=").Append(magnificenceGenerated.ToString("0.##", CultureInfo.InvariantCulture))
                .Append(":M=").Append(MagnificenceM(false).ToString("0.##", CultureInfo.InvariantCulture))
                .Append(":M2=").Append(MagnificenceM(true).ToString("0.##", CultureInfo.InvariantCulture))
                .Append(":rev=").Append(magnificenceRevision)
                .Append(":e=").Append(magnificenceRunEpoch)
                .Append(":fl=").Append(magnificenceFloor);
            if (IsClient)
                sb.Append(":sum=").Append(magnificenceLocalState.magnificenceLocalSum.ToString("0.##", CultureInfo.InvariantCulture))
                    .Append(":led=").Append(magnificenceLocalState.magnificenceLocalLedger)
                    .Append(":ack=").Append(magnificenceAcceptedSum[mySlot < MagnificenceSlots ? mySlot : 0]
                        .ToString("0.##", CultureInfo.InvariantCulture))
                    .Append(":chk=").Append(magnificenceHaveState ? 1 : 0)
                    .Append(":hfl=").Append(magnificenceLocalState.magnificenceReportedFloor);
            else
                sb.Append(":ack=[");
            if (!IsClient)
            {
                for (int slot = 0; slot < MagnificenceSlots; slot++)
                {
                    if (slot > 0) sb.Append(',');
                    sb.Append(magnificenceAcceptedSum[slot].ToString("0.##", CultureInfo.InvariantCulture));
                }
                sb.Append(']');
            }
            sb.Append(":pk=").Append(magnificencePickupsApplied)
                .Append(":lop=").Append(magnificenceLocalState.magnificenceLocalPickups)
                .Append(":ign=").Append(magnificenceLocalState.magnificencePickupsIgnored)
                .Append(":nadd=").Append(magnificenceLocalState.magnificenceNativeAdds).Append('/')
                .Append(magnificenceLocalState.magnificenceNativeAddTotal.ToString("0.##", CultureInfo.InvariantCulture))
                .Append(":rep=").Append(magnificenceLocalState.magnificencePickupReports)
                .Append(":rej=").Append(magnificenceLocalState.magnificencePickupReportsRejected)
                .Append(":ledRst=").Append(magnificenceLocalState.magnificenceLedgerResets)
                .Append(":tx=").Append(magnificenceLocalState.magnificenceStateSends)
                .Append(":rx=").Append(magnificenceLocalState.magnificenceStateReceives)
                .Append(":app=").Append(magnificenceLocalState.magnificenceStateApplies)
                .Append(":down=").Append(magnificenceLocalState.magnificenceDowngrades).Append('/').Append(magnificenceLocalState.magnificenceDowngradeChecks)
                .Append(":read=").Append(magnificenceLocalState.magnificenceCurrentReads)
                .Append(":rst=").Append(magnificenceResets);
            if (magnificenceLocalState.magnificenceBroadcastSkips > 0) sb.Append(":ns").Append(magnificenceLocalState.magnificenceBroadcastSkips);
            if (magnificenceLocalState.magnificenceDowngradeLastM >= 0f)
                sb.Append(":lastM=").Append(magnificenceLocalState.magnificenceDowngradeLastM.ToString("0.##", CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(magnificenceResetReason))
                sb.Append(":rstWhy=").Append(magnificenceResetReason);
            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // 夹具入口（P5-10）：不需要真实 `PickupObject`/真机拾取流程也能驱动同一条状态机。
        // ------------------------------------------------------------------
        public float MagnificenceDowngradeChanceForTest(float m) { return MagnificenceDowngradeChance(m); }

        public float MagnificenceMForTest(bool floorGeneratedChest) { return MagnificenceM(floorGeneratedChest); }

        public float MagnificencePickupAmountForTest(int quality, bool respectsHeartMagnificence,
            float additionalModifier)
        {
            return MagnificencePickupAmount(quality, respectsHeartMagnificence, additionalModifier);
        }

        // 走与 Harmony 钩子完全相同的那条路（含本端角色：主机入账 / 客户端累计上报）。
        public void MagnificenceLocalPickupForTest(int quality, bool respectsHeartMagnificence,
            float additionalModifier)
        {
            NoteLocalMagnificencePickup(quality, respectsHeartMagnificence, additionalModifier, 0);
        }

        public byte[] MagnificenceStatePacketForTest() { return BuildMagnificenceStatePacket(); }

        public void MagnificenceApplyStateForTest(byte[] packet) { AcceptMagnificenceState(packet); }

        public bool MagnificenceAcceptReportForTest(int slot, byte epoch, byte ledger, float sum, uint seq)
        {
            return AcceptMagnificenceReport(slot, epoch, ledger, sum, seq, 0, 0);
        }

        public byte[] MagnificenceReportPacketForTest() { return BuildMagnificenceReportPacket(); }

        public void MagnificenceTickForTest(float dt) { TickMagnificence(dt); }

        // 夹具用它驱动"换局"（主机侧 epoch+1、两分量归零、广播）。
        public void MagnificenceResetRunForTest(string reason) { ResetMagnificenceRun(reason); }

        // 主机侧驱动 generated 分量：直接写原生权威账（`Dungeon.GeneratedMagnificence`），
        // 然后按与每帧 tick 相同的路径读回——夹具因此走的是真路径，不是旁路。
        public void MagnificenceSetGeneratedForTest(float generated)
        {
            if (IsClient) return;
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.Dungeon != null)
                gm.Dungeon.GeneratedMagnificence = Mathf.Clamp(generated, 0f, MagnificenceGeneratedCap);
            magnificenceGenerated = MagnificenceGeneratedNow();
            magnificenceRevision++;
            magnificenceStateDirty = true;
        }
    }
}
