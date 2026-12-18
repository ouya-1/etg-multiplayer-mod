using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

// 掉落物"靠近白描边 + 左侧信息面板"的**单一目标选择层**（用户需求 2026-09-20 第①项 + 第②项，
// 同日两次更正后的最终语义）。
//
// 用户原话（最终）：「地面有当前角色可见的装备，角色靠近后，对应装备描边高亮，并显示装备信息，
// 若地面有多个装备，则只显示最近的那一个（或者允许使用某个按键对附近装备进行显示切换）」。
//
// ⇒ 本文件的职责就是那段"最近的那一个 / 按切换键轮换"的**唯一判定**：
//   * 候选 = 本端玩家 2.5f 内、本端**可见**、同房间的三类来源（`#375` 合并后统一口径）：
//     地面掉落物（`DebrisObject` + `PickupObject`，含 #294 的"碎片父级 + 子级 Gun"）、奖励台
//     （`RewardPedestal.contents` + 私有 `m_itemDisplaySprite`，#295）、商店货架
//     （`ShopItemController.item` + `sprite`，#296）；奖励台与商店共用一趟房间可交互表遍历。
//     来源枚举在 `src/EtgMultiplayerPickupSources.cs`，
//     按"距离最近优先，同距按 InstanceID 稳定序"排序（`ComparePickupHighlightCandidates`）；
//   * 选中 = 自动模式取候选[0]（最近）；手动模式（按 `PickupCycleKey` 轮换）取候选[i]；
//   * **描边**（`ApplyPickupOutline` 一族）与**左侧面板**（`src/EtgMultiplayerDropInfoPanel.cs`）都只读
//     这一个"选中"，所以"描边围着哪件，面板就显示哪件"是结构上保证的，不是各自算一遍。
//
// 纯本端表现层：
//   * 判定只读本地状态 —— 本端主玩家位置（`PlayerController.CenterPosition`）与本端世界里的三类来源
//     （地面：`StaticReferenceManager.AllDebris`，`decompiled/DebrisObject.cs:257/303` 注册/注销；
//     奖励台与商店：当前房间 `RoomHandler.GetRoomInteractables()` 这条已登记的只读表）；
//     不读网络表、不广播、不发消息、不新增协议面、不升版本；远端玩家靠近本端不掉落物不影响本端显示。
//   * 渲染只写描边子精灵材质的 `_OverrideColor` / `_LuminanceCutoff`（必要时按原生参数新建一条描边
//     子精灵）；不碰拾取/碰撞/伤害/掉落物时序等任何游戏逻辑状态。
//   * 幂等：同一件目标每帧只重写材质颜色，目标不变不重复创建对象；目标被销毁（捡走/换层）后立刻清状态
//     （Unity 假 null 用 `!= null` 比较）。
//
// "可见"的口径（用户 2026-09-20 明确要求写清）：
//   候选必须**确实会画出来** —— 物件未被销毁、`activeInHierarchy` 为真、**它的 sprite renderer
//   `enabled`**、且 sprite 的 `color.a > 0.01`（不透明，被淡出/隐藏的不算）。**不做**"墙后/屏幕外"判定：
//   原生自己找最近可交互物时也只是距离（`decompiled/Dungeonator/RoomHandler.cs:3806-3857` + 1f 窗口），
//   并不考虑遮挡或是否在屏幕内；多加一条原生没有的规则只会让"看得见却不高亮"这类怪现象出现。
//
// 键位冲突核查（2026-09-20；逐条现场核过，改键只需改这一处常量）：
//   * 原生键盘绑定表：`decompiled/GungeonActions.cs:430-529` —— Tab=地图、Space=用道具、E=交互、R=换弹、
//     **F=丢枪**、G=丢道具、I=装备菜单、Q=空响弹、LeftShift=道具切换、LeftControl=快速换枪、
//     Escape/Return=菜单、W/A/S/D 与方向键=移动、Equals/Minus=小地图缩放、鼠标左右/中键与滚轮；
//     另有 `decompiled/PlayerController.cs` 的 F8 与 Alpha0-9（作弊码）。
//   * 本 mod 既有绑定：F9=调试面板（`src/EtgMultiplayerMod.cs:737`）、**F=共享**（`:739`，刻意与原生丢枪
//     同键，由"靠近私有掉落物"这个条件区分）、F10=Steam 邀请（`:741`）。
//   ⇒ **V** 不被原生使用（`V` 只出现在 dfGUI 文本框的字符输入里，`decompiled/dfTextbox.cs`）、
//     也不与本 mod 的 F9/F/F10 冲突，且落在 WASD 左手区 ⇒ 取 V（常量 `PickupCycleKey`）。
//
// 残余 / 未覆盖（本项刻意不做）：
//   * 多人语义：各自本端显示，队友屏幕上的描边/面板不在这里同步（零协议、零广播）。
//   * 拾取瞬间：物件被原生销毁 ⇒ 下一帧（≤1 帧）发现 sprite 假 null 就清状态/收描边，不做淡出动画。
//   * 货币（`CurrencyPickup`）刻意跳过：自动吸附拾取、一次掉落几十枚，白描边与信息面板都只会添噪
//     （常量 `PickupHighlightIncludeCurrency = false`，一行可翻）。
//   * 宝箱本身不是候选；奖励台与商店货架不走碎片表，而走房间可交互表。
//   * 描边的 4 张 cardinal 变体（EEVEE/Scaled 型）只改得到第一张；掉落物用的是 NORMAL 型
//     （`BraveOutlineSprite` 子物体，`decompiled/SpriteOutlineManager.cs:141-172`）。
//   * 切换键只在玩家可控时生效（`CurrentInputState` 是 AllInput/FoyerInputOnly 且输入未被接管，
//     与原生找可交互物的门一致）⇒ 过场/菜单里按键不会被我们抢走。
//   * 性能：候选扫描 20Hz 节流（`PickupHighlightScanInterval`），先判 `IsPickupObject` 再算平方距离，
//     只有进了半径的候选才付 `gameObject`/`GetComponent` 这些原生调用；命中后每帧 2 次材质属性写入
//     （必须每帧，见 `ReassertPickupOutline`）。窗口行的 `hitPeak=`/`debris=` 给出实际规模。
//   * 调试档 `Dungeon.debugSettings.DISABLE_OUTLINES` 打开时**不给描边改色**（并把已加的还回去），
//     与原生 `AddOutlineToSprite` 的行为一致（`decompiled/SpriteOutlineManager.cs:298`）；但候选扫描照做，
//     因为左侧信息面板是文字 UI、不属于"描边"这个调试开关。
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // 触发半径。原生"靠近变白"的窗口是 1f（见 `PlayerController.cs:8296`：
        // `m_currentRoom.GetNearestInteractable(base.CenterPosition, 1f, this)`，五个掉落物类的
        // `GetOverrideMaxDistance()` 都 `return -1f` ⇒ 用调用方的 maxDistance）。这里取 2.5f，与 mod 自己
        // 的"靠近掉落物"语义对齐 —— `PickupShareRadius`（`src/EtgMultiplayerSharing.cs:12`）就是 2.5f。
        // 下界理由（不得更小）：若我们的窗口比原生 1f 还小，会出现"原生已还原成黑、我们还在白"的闪烁区。
        private const float PickupHighlightRadius = 2.5f;

        // 原生 1f 高亮窗口（只用于"退出时该不该动颜色"的例外判断，见 `PickupOutlineNativeLit`）。
        private const float PickupHighlightNativeRadius = 1f;

        // 原生参数照抄（`Gun.cs:5552` 高亮 = AddOutlineToSprite(sprite, Color.white, 0.1f)，第 3 参是 z
        // 偏移、第 4 参 `_LuminanceCutoff` 取默认 0；`:5562` 静息 = Color.black, 0.1f, 0.05f）。
        private const float PickupHighlightZOffset = 0.1f;
        private static readonly Color PickupHighlightColor = Color.white;
        private static readonly Color PickupHighlightRestColor = Color.black;
        internal const bool PickupHighlightIncludeCurrency = false;

        // "可见"判据的透明度下限（见文件头"可见"的口径）。
        internal const float PickupHighlightMinAlpha = 0.01f;

        // Rebindable in the native keyboard-options tab; V remains the default.
        private KeyCode PickupCycleKey { get { return cfgPickupCycleKey != null ? cfgPickupCycleKey.Value : KeyCode.V; } }

        // 候选扫描节流：20Hz 足够（"靠近"是几何事件，玩家 8 单位/秒 ⇒ 50ms 只走 0.4 格），换来把每帧的
        // `AllDebris` 线性扫描降到每 3 帧一次。**每帧仍然重写白色** —— 那只有 2 次材质属性写入，但必须
        // 每帧才能盖过原生同帧的 Remove+Add。
        private const float PickupHighlightScanInterval = 0.05f;

        // 有界日志：窗口行每 10s 一行（与 `[diag]` 的 5s 错开）；进出目标各最多 8 行。
        private const float PickupHighlightLogInterval = 10f;
        private const int PickupHighlightTransitionLogCap = 8;

        // 一件正在被高亮的掉落物记下来的全部东西 —— 只够"把颜色还回去/把自己建的收回去"。
        private sealed class PickupHighlightBinding
        {
            public PickupObject pickup;     // 只用取身份与日志
            public tk2dBaseSprite sprite;   // 描边挂在这个 sprite 上（= 候选的实际展示方块）
            public IPlayerInteractable native; // 原生 1f 高亮操作的那个可交互对象（判"原生还想点亮"）
            public int candidateId;         // 候选身份（地面=物件 / 奖励台=台子 / 商店=货位）
            public Material material;       // 我们写色用的那个材质实例
            public bool owned;              // 该材质实例是否由本 mod 的 AddOutlineToSprite 新建
            public float savedCutoff;       // 改色前该材质的 _LuminanceCutoff（owned=false 时还原用）
            public int pickupId;            // `PickupObject.PickupObjectId`（日志用）
        }

        // 候选：本端 2.5f 内、本端可见、同房间的一件**内容 + 它在这里的实际展示**。
        // `pickup` 只负责内容（名称/品质/说明/图标）；`sprite` 是这一处真正画出来的那一个 ——
        // 地面就是物件自己，奖励台是 `m_itemDisplaySprite`，商店是货位自己建的 sprite。
        // 两者必须分开：奖励台/商店的 `contents`/`item` 是**模板**，拿它的 sprite 判可见性与位置会判错
        //（#295/#296 正文明确要求"不能把它的精灵可见性或位置当作实际展示状态"）。
        // `native` 是原生"靠近 1f 自己点亮描边"所操作的那个可交互对象（地面=物件、奖励台=台子、商店=货位），
        // 退出时判"原生此刻还想点亮"必须问它，否则会把原生刚写的白盖回黑。
        // `instanceId` 是**候选身份**（地面=物件、奖励台=台子、商店=货位）：模板被两处共用时也不会被误并，
        // 同时给"同距稳定序"（`List.Sort` 不稳定，不带它同距两件会在扫描间抖序，描边与面板就会闪）。
        internal struct PickupHighlightCandidate
        {
            public PickupObject pickup;
            public tk2dBaseSprite sprite;
            public IPlayerInteractable native;
            public float distanceSquared;
            public int instanceId;
        }

        private readonly List<PickupHighlightCandidate> pickupHighlightCandidates =
            new List<PickupHighlightCandidate>();
        private static readonly Comparison<PickupHighlightCandidate> PickupHighlightCandidateOrder =
            ComparePickupHighlightCandidates;

        private static int ComparePickupHighlightCandidates(PickupHighlightCandidate a, PickupHighlightCandidate b)
        {
            if (a.distanceSquared < b.distanceSquared) return -1;
            if (a.distanceSquared > b.distanceSquared) return 1;
            return a.instanceId.CompareTo(b.instanceId);
        }

        private PickupHighlightBinding pickupHighlight;      // 当前唯一被高亮的那一件（null = 无目标）
        private int pickupHighlightSelection = -1;           // 选中项在候选列表里的下标（-1 = 无）
        private bool pickupHighlightManual;                  // true = 由切换键指定（否则自动取最近）
        private int pickupHighlightSelectedId;               // 手动模式下记住目标的 InstanceID

        private sealed class PickupHighlightLocalState
        {
            public readonly NativePickupSourceScanner Sources = new NativePickupSourceScanner();
            public long pickupHighlightRestored, pickupHighlightCreated, pickupHighlightForeign,
                pickupHighlightMissing, pickupHighlightDisabled, pickupHighlightLeftNative, pickupHighlightReasserted;
            public long pickupHighlightHitPeak;
            public long pickupHighlightOnLogs, pickupHighlightOffLogs;
            public float pickupHighlightLogAt;
            public float pickupHighlightScanAt;
            public int pickupHighlightLastMissingId;
        }
        private readonly PickupHighlightLocalState pickupHighlightLocalState = new PickupHighlightLocalState();
        private long pickupHighlightApplied, pickupHighlightCycles;
        private readonly PickupHighlightScanCore pickupHighlightScanCore = new PickupHighlightScanCore();

        private void TickPickupHighlight()
        {
            // ① 失效清理：被高亮的那件已被销毁（捡走/换层）⇒ 立刻丢状态并收回自建材质。
            CleanupStalePickupHighlight();
            float now = Time.unscaledTime;

            // ② 调试档关掉了描边：不给描边改色，并把已加的还回去（见文件头）。
            // ⚠ 扫描照做：候选同时供给左侧信息面板。
            bool outlinesDisabled = PickupHighlightOutlinesDisabled();
            if (outlinesDisabled)
            {
                // 计数器语义：被调试开关收回的次数（也让窗口行的 `disabled=` 有读数可查）。
                if (pickupHighlight != null) pickupHighlightLocalState.pickupHighlightDisabled++;
                ReleasePickupHighlight("disabled");
            }

            Vector2 position;
            if (!PickupHighlightScanReady(out position))
            {
                // 暂停 / 加载中 / 本地还没有玩家：清空候选与选中（左侧面板随之消失），但**保留已加的描边**
                //（原生此刻也不会跑 OnExitRange；我们若把颜色写回黑，玩家解暂停后原生不会重进
                // OnEnteredRange，物件会一直显示黑边）。
                pickupHighlightCandidates.Clear();
                pickupHighlightSelection = -1;
                pickupHighlightManual = false;
                EmitPickupHighlightLine(now);
                return;
            }

            if (now >= pickupHighlightLocalState.pickupHighlightScanAt)
            {
                pickupHighlightLocalState.pickupHighlightScanAt = now + PickupHighlightScanInterval;
                CollectPickupHighlightCandidates(position, GameManager.Instance.PrimaryPlayer.CurrentRoom);
                ResolvePickupHighlightSelection();
            }

            // ③ 切换键：在附近候选中轮换（最近 → 次近 → … → 转回最近即恢复"自动取最近"）。
            if (PickupCycleKeyPressed()) CyclePickupHighlightSelection();

            // ④ 描边只跟"选中"那一件走（用户要求：只描边最近那一件，切换时描边与面板一起换）。
            if (!outlinesDisabled) SyncPickupOutline(position);

            EmitPickupHighlightLine(now);
        }

        private void CleanupStalePickupHighlight()
        {
            if (pickupHighlight == null) return;
            if (pickupHighlight.sprite != null) return;
            ReleasePickupHighlight("gone");
        }

        private bool PickupHighlightScanReady(out Vector2 position)
        {
            position = Vector2.zero;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.IsLoadingLevel || gm.IsPaused) return false;
            PlayerController player = gm.PrimaryPlayer;
            if (player == null || player.specRigidbody == null || player.CurrentRoom == null) return false;
            // 位置口径照抄原生：`PlayerController.cs:8296` 找可交互物用的是 `CenterPosition`。
            position = player.CenterPosition;
            return true;
        }

        // The sharing policy remains authoritative, including its opened-secret-room rule.
        internal static bool NativePickupRoomsMatch(RoomHandler playerRoom, RoomHandler pickupRoom)
        {
            return PickupShareRoomMatch(playerRoom, pickupRoom);
        }

        private void CollectPickupHighlightCandidates(Vector2 position, RoomHandler room)
        {
            pickupHighlightCandidates.Clear();
            pickupHighlightScanCore.BeginScan();
            float reach = PickupHighlightRadius * PickupHighlightRadius;
            // #375：三条来源共用下面这一套半径/可见性/同房间/排序，不再各写一遍。
            // 地面（含 #294 的"碎片父级 + 子级 Gun"）、奖励台（#295）、商店（#296）。
            pickupHighlightLocalState.Sources.Collect(position, room, reach, pickupHighlightCandidates, pickupHighlightScanCore);
            // 最近优先 + 同距按 InstanceID：自动模式取 [0]，切换键按这个顺序轮换。
            pickupHighlightCandidates.Sort(PickupHighlightCandidateOrder);
            int count = pickupHighlightCandidates.Count;
            if (count > pickupHighlightLocalState.pickupHighlightHitPeak) pickupHighlightLocalState.pickupHighlightHitPeak = count;
        }

        // 选中项解析（每次扫描后一次）：自动 = 最近；手动 = 记住的那件（还在候选里就保持，不在就回自动）。
        private void ResolvePickupHighlightSelection()
        {
            int count = pickupHighlightCandidates.Count;
            if (count == 0)
            {
                pickupHighlightSelection = -1;
                pickupHighlightManual = false;
                return;
            }
            if (pickupHighlightManual)
            {
                for (int i = 0; i < count; i++)
                    if (pickupHighlightCandidates[i].instanceId == pickupHighlightSelectedId)
                    {
                        pickupHighlightSelection = i;
                        return;
                    }
                // 手动选的那件已经不在范围里（被捡走 / 走远了）⇒ 回到"自动取最近"。
                pickupHighlightManual = false;
            }
            pickupHighlightSelection = 0;
            pickupHighlightSelectedId = pickupHighlightCandidates[0].instanceId;
        }

        private bool TryGetSelectedPickupHighlight(out PickupHighlightCandidate candidate)
        {
            candidate = default(PickupHighlightCandidate);
            if (pickupHighlightSelection < 0 || pickupHighlightSelection >= pickupHighlightCandidates.Count)
                return false;
            candidate = pickupHighlightCandidates[pickupHighlightSelection];
            return candidate.pickup != null && candidate.sprite != null;
        }

        // 切换键：最近 → 次近 → … → 回到下标 0（= 恢复自动），因此"再按一圈"就等于取消手动。
        private void CyclePickupHighlightSelection()
        {
            int count = pickupHighlightCandidates.Count;
            if (count <= 1) return;                      // 只有一件（或没有）没有可切换的
            int index = pickupHighlightManual ? pickupHighlightSelection : 0;
            if (index < 0 || index >= count) index = 0;
            int next = (index + 1) % count;
            pickupHighlightCycles++;
            if (next == 0)
            {
                // 转回最近那件 = 退出手动，恢复"自动取最近"。
                pickupHighlightManual = false;
                pickupHighlightSelection = 0;
                pickupHighlightSelectedId = pickupHighlightCandidates[0].instanceId;
                return;
            }
            pickupHighlightManual = true;
            pickupHighlightSelection = next;
            pickupHighlightSelectedId = pickupHighlightCandidates[next].instanceId;
        }

        private bool PickupCycleKeyPressed()
        {
            if (panelOpen || settlementPending || settlementFinalized) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || player.IsInputOverridden) return false;
            // 与原生找可交互物的门一致（`PlayerController.cs:8292` 两类输入态），过场/菜单里不抢键。
            PlayerInputState state = player.CurrentInputState;
            if (state != PlayerInputState.AllInput && state != PlayerInputState.FoyerInputOnly) return false;
            return Input.GetKeyDown(PickupCycleKey);
        }


        // 描边只服务"选中"那一件：选中变了 ⇒ 先把上一件还回去，再给新的一件上白。
        private void SyncPickupOutline(Vector2 position)
        {
            PickupHighlightCandidate selected;
            bool haveSelection = TryGetSelectedPickupHighlight(out selected);
            if (pickupHighlight != null
                && (!haveSelection || pickupHighlight.candidateId != selected.instanceId))
                ReleasePickupHighlight(haveSelection ? "switch" : "left");
            if (!haveSelection) { pickupHighlightLocalState.pickupHighlightLastMissingId = 0; return; }
            if (pickupHighlight == null)
            {
                if (!NativePickupSourceScanner.PickupHighlightDrawn(selected.sprite))
                {
                    if (pickupHighlightLocalState.pickupHighlightLastMissingId != selected.instanceId)
                    {
                        pickupHighlightLocalState.pickupHighlightLastMissingId = selected.instanceId;
                        pickupHighlightLocalState.pickupHighlightMissing++;
                    }
                    return;
                }
                pickupHighlightLocalState.pickupHighlightLastMissingId = 0;
                BeginPickupHighlight(selected, Mathf.Sqrt(selected.distanceSquared));
            }
            // 奖励台/商店的展示 sprite 还没画出来时**不描边也不补边**，别在一件看不见的东西上建材质。
            else if (NativePickupSourceScanner.PickupHighlightDrawn(selected.sprite)) ReassertPickupOutline(pickupHighlight);
        }

        // 描边挂在 `candidate.sprite`（这一处真正画出来的那一个），不是内容模板的 sprite。
        private void BeginPickupHighlight(PickupHighlightCandidate candidate, float distance)
        {
            PickupObject pickup = candidate.pickup;
            tk2dBaseSprite sprite = candidate.sprite;
            if (!NativePickupSourceScanner.PickupHighlightDrawn(sprite))
            {
                pickupHighlightLocalState.pickupHighlightMissing++;
                return;
            }
            Material material;
            bool owned = false;
            try
            {
                material = SpriteOutlineManager.GetOutlineMaterial(sprite);
                if (material == null)
                {
                    // 原生对这件没建过描边（复制体的 Start 可能从未运行）⇒ 按原生"高亮"参数自建一条，
                    // 并记成"我们建的"，退出时原样收回（只销毁自己建的东西）。
                    SpriteOutlineManager.AddOutlineToSprite(sprite, PickupHighlightColor, PickupHighlightZOffset);
                    material = SpriteOutlineManager.GetOutlineMaterial(sprite);
                    owned = true;
                    if (material == null)
                    {
                        pickupHighlightLocalState.pickupHighlightMissing++;
                        return;
                    }
                    pickupHighlightLocalState.pickupHighlightCreated++;
                }
            }
            catch (Exception e)
            {
                pickupHighlightLocalState.pickupHighlightMissing++;
                LogBoth("PICKUP-HIGHLIGHT create failed id=" + PickupHighlightId(pickup) + " err=" + e.Message);
                return;
            }

            PickupHighlightBinding binding = new PickupHighlightBinding();
            binding.pickup = pickup;
            binding.sprite = sprite;
            binding.native = candidate.native;
            binding.candidateId = candidate.instanceId;
            binding.material = material;
            binding.owned = owned;
            // 先读后写：这是"原生自己的"阈值，退出时写回它（我们只在窗口内把它压成原生高亮用的 0）。
            binding.savedCutoff = owned ? 0f : material.GetFloat("_LuminanceCutoff");
            binding.pickupId = PickupHighlightId(pickup);
            WritePickupOutlineWhite(binding);
            pickupHighlight = binding;
            pickupHighlightApplied++;
            LogPickupHighlightOn(binding, distance);
        }

        private void ReassertPickupOutline(PickupHighlightBinding binding)
        {
            try
            {
                if (binding.sprite == null) return;
                Material current = SpriteOutlineManager.GetOutlineMaterial(binding.sprite);
                if (current == null)
                {
                    // 原生在 1f 窗口内是 `Remove+Add`；万一这条描边整条消失（且原生并未补回），
                    // 就只有"真的没有描边"这一刻会走到这里 ⇒ 自建一条，仍然幂等。
                    SpriteOutlineManager.AddOutlineToSprite(binding.sprite, PickupHighlightColor,
                        PickupHighlightZOffset);
                    current = SpriteOutlineManager.GetOutlineMaterial(binding.sprite);
                    if (current == null)
                    {
                        pickupHighlightLocalState.pickupHighlightMissing++;
                        return;
                    }
                    binding.material = current;
                    binding.owned = true;
                    binding.savedCutoff = 0f;
                    pickupHighlightLocalState.pickupHighlightCreated++;
                }
                else if (current != binding.material)
                {
                    // 原生刚做过 Remove+Add（玩家进了它的 1f 窗口）⇒ 接管新材质：它已经不归我们建，
                    // 退出时只写回静息色、不销毁它。
                    binding.material = current;
                    binding.owned = false;
                    binding.savedCutoff = current.GetFloat("_LuminanceCutoff");
                }
                // 每帧重写是有意的：双方写的是同一个属性，逐帧重写保证"谁最后写都收敛到白"。
                WritePickupOutlineWhite(binding);
                pickupHighlightLocalState.pickupHighlightReasserted++;
            }
            catch (Exception)
            {
                pickupHighlightLocalState.pickupHighlightMissing++;
            }
        }

        private static void WritePickupOutlineWhite(PickupHighlightBinding binding)
        {
            binding.material.SetColor("_OverrideColor", PickupHighlightColor);
            // 原生高亮走的是 3 参重载 ⇒ `_LuminanceCutoff` 取默认 0（`Gun.cs:5552`）。照抄。
            binding.material.SetFloat("_LuminanceCutoff", 0f);
        }

        // 还原。刻意**不**记录"进入时的颜色"再写回去：进入时玩家若已在原生 1f 窗口内，记录到的就是原生
        // 写的白，退出时把白写回去 ⇒ 描边永久变白（原生不会再来纠正它）。原生静息色是常量黑
        //（`Gun.cs:5562`），写它是确定性的：原生自己的 OnExitRange 与我们的写入同值，先后不影响结果。
        private void ReleasePickupHighlight(string reason)
        {
            PickupHighlightBinding binding = pickupHighlight;
            pickupHighlight = null;
            if (binding == null) return;
            try
            {
                if (binding.sprite == null)
                {
                    // 掉落物（连同描边子物体）已经销毁：我们自己建的材质实例要销毁，否则泄漏。
                    if (binding.owned && binding.material != null) UnityEngine.Object.Destroy(binding.material);
                    pickupHighlightLocalState.pickupHighlightRestored++;
                    LogPickupHighlightOff(binding, "gone", reason);
                    return;
                }
                Material current = SpriteOutlineManager.GetOutlineMaterial(binding.sprite);
                if (current != binding.material)
                {
                    // 描边已被原生换成新的一条 ⇒ 当前这条不归我们管，什么都不做（只动自己建的）。
                    pickupHighlightLocalState.pickupHighlightForeign++;
                    LogPickupHighlightOff(binding, "foreign", reason);
                    return;
                }
                Vector2 position;
                if (binding.native != null && PickupOutlineTryPlayerPosition(out position)
                    && PickupOutlineNativeLit(binding.native, binding.sprite, position))
                {
                    // 原生此刻自己就想把它点亮（它在房间的未注册可交互表里、且玩家在它 1f 内）⇒
                    // 把颜色写回黑会盖掉原生刚写的白，玩家站在物件上却看到黑边。这种时刻只放弃所有权。
                    pickupHighlightLocalState.pickupHighlightLeftNative++;
                    LogPickupHighlightOff(binding, "native-lit", reason);
                    return;
                }
                if (binding.owned)
                {
                    SpriteOutlineManager.RemoveOutlineFromSprite(binding.sprite, false);
                    if (binding.material != null) UnityEngine.Object.Destroy(binding.material);
                    LogPickupHighlightOff(binding, "removed", reason);
                }
                else
                {
                    binding.material.SetColor("_OverrideColor", PickupHighlightRestColor);
                    binding.material.SetFloat("_LuminanceCutoff", binding.savedCutoff);
                    LogPickupHighlightOff(binding, "rest", reason);
                }
                pickupHighlightLocalState.pickupHighlightRestored++;
            }
            catch (Exception e)
            {
                pickupHighlightLocalState.pickupHighlightMissing++;
                LogBoth("PICKUP-HIGHLIGHT restore failed: " + e.Message);
            }
        }

        private static bool PickupOutlineTryPlayerPosition(out Vector2 position)
        {
            position = Vector2.zero;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || player.specRigidbody == null) return false;
            position = player.CenterPosition;
            return true;
        }

        // 原生 1f 窗口的复刻判据（`RoomHandler.GetNearestInteractable`，`decompiled/Dungeonator/
        // RoomHandler.cs:3806-3857` + `PlayerController.cs:8296` 的 maxDistance=1f）。
        private static bool PickupOutlineNativeLit(IPlayerInteractable interactable, tk2dBaseSprite sprite,
            Vector2 position)
        {
            if (interactable == null) return false;
            if (!PickupOutlineNativeListed(interactable, sprite)) return false;
            float maxDistance = interactable.GetOverrideMaxDistance();
            if (maxDistance <= 0f) maxDistance = PickupHighlightNativeRadius;
            try { return interactable.GetDistanceToPoint(position) < maxDistance; }
            catch (Exception) { return false; }
        }

        // 原生挑"最近可交互物"时只看两个集合（`RoomHandler.cs:3806-3857` 的两个循环）：房间已注册的
        // 可交互物 + 全局 `unassignedInteractableObjects`。两处都查，才能覆盖"已共享/已注册的复制体"。
        private static bool PickupOutlineNativeListed(IPlayerInteractable interactable, tk2dBaseSprite sprite)
        {
            List<IPlayerInteractable> unassigned = RoomHandler.unassignedInteractableObjects;
            if (unassigned != null && unassigned.Contains(interactable)) return true;
            if (sprite == null) return false;
            RoomHandler room = sprite.WorldCenter.GetAbsoluteRoom();
            return room != null && room.IsRegistered(interactable);
        }

        private static bool PickupHighlightOutlinesDisabled()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            return dungeon != null && dungeon.debugSettings != null && dungeon.debugSettings.DISABLE_OUTLINES;
        }

        private static int PickupHighlightId(PickupObject pickup)
        {
            return pickup != null ? pickup.PickupObjectId : -1;
        }

        private void LogPickupHighlightOn(PickupHighlightBinding binding, float distance)
        {
            if (pickupHighlightLocalState.pickupHighlightOnLogs >= PickupHighlightTransitionLogCap) return;
            pickupHighlightLocalState.pickupHighlightOnLogs++;
            LogBoth("PICKUP-HIGHLIGHT on id=" + binding.pickupId
                + " name=" + (binding.pickup != null ? binding.pickup.name : "-")
                + " kind=" + (binding.owned ? "created" : "recolored")
                + " dist=" + distance.ToString("F2")
                + " sprite=" + (binding.sprite != null ? binding.sprite.name : "-")
                + " mode=" + (pickupHighlightManual ? "manual" : "auto"));
        }

        private void LogPickupHighlightOff(PickupHighlightBinding binding, string state, string reason)
        {
            if (pickupHighlightLocalState.pickupHighlightOffLogs >= PickupHighlightTransitionLogCap) return;
            pickupHighlightLocalState.pickupHighlightOffLogs++;
            LogBoth("PICKUP-HIGHLIGHT off state=" + state + " reason=" + reason
                + " id=" + binding.pickupId
                + " name=" + (binding.pickup != null ? binding.pickup.name : "-"));
        }

        // 有界窗口行（常驻规则 R2：计数为主）。`sel=`（1-based）与 `mode=` 供下一轮判"最近 / 切换"两态；
        // `live=` 恒 ≤1（用户要求：只描边选中那一件）。
        private void EmitPickupHighlightLine(float now)
        {
            if (!verboseLogs || (pickupHighlightLocalState.pickupHighlightLogAt > 0f && now < pickupHighlightLocalState.pickupHighlightLogAt)) return;
            pickupHighlightLocalState.pickupHighlightLogAt = now + PickupHighlightLogInterval;
            if (!sessionStarted && pickupHighlightApplied == 0 && pickupHighlightLocalState.pickupHighlightRestored == 0
                && pickupHighlightLocalState.pickupHighlightMissing == 0 && pickupHighlightLocalState.pickupHighlightDisabled == 0
                && pickupHighlightLocalState.pickupHighlightLeftNative == 0) return;
            int count = pickupHighlightCandidates.Count;
            LogBoth("PICKUP-HIGHLIGHT win=" + PickupHighlightLogInterval.ToString("F0") + "s"
                + " live=" + (pickupHighlight != null ? 1 : 0)
                + " candidates=" + count
                + " sel=" + (pickupHighlightSelection >= 0 ? pickupHighlightSelection + 1 : 0) + "/" + count
                + " mode=" + (pickupHighlightManual ? "manual" : "auto")
                + " applied=" + pickupHighlightApplied
                + " restored=" + pickupHighlightLocalState.pickupHighlightRestored
                + " created=" + pickupHighlightLocalState.pickupHighlightCreated
                + " foreign=" + pickupHighlightLocalState.pickupHighlightForeign
                + " nativeLit=" + pickupHighlightLocalState.pickupHighlightLeftNative
                + " reassert=" + pickupHighlightLocalState.pickupHighlightReasserted
                + " cycles=" + pickupHighlightCycles
                + " miss=" + pickupHighlightLocalState.pickupHighlightMissing
                + " disabled=" + pickupHighlightLocalState.pickupHighlightDisabled
                + " scans=" + pickupHighlightScanCore.Scans
                + " hitPeak=" + pickupHighlightLocalState.pickupHighlightHitPeak
                + " debris=" + pickupHighlightScanCore.DebrisSeen
                // #375：三条来源各自的命中最多个数，用来看清「这一次是谁进来的」。
                + " srcGround=" + pickupHighlightScanCore.GroundSeen
                + " srcPedestal=" + pickupHighlightScanCore.PedestalSeen
                + " srcShop=" + pickupHighlightScanCore.ShopSeen
                + " hitPedestal=" + pickupHighlightScanCore.PedestalHits
                + " hitShop=" + pickupHighlightScanCore.ShopHits
                + " hitChildGun=" + pickupHighlightScanCore.ChildGunHits);
            pickupHighlightLocalState.pickupHighlightHitPeak = 0;
        }
    }
}
