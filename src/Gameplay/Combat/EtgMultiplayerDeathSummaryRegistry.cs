using System;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class DeathSummaryHookAvailabilityCore
    {
        private bool deathSummaryLifecycleHooked;

        internal bool Available { get { return deathSummaryLifecycleHooked; } }

        internal void BeginInstallation() { deathSummaryLifecycleHooked = false; }

        internal void FinishInstallation(MethodInfo right, MethodInfo left, MethodInfo initialize)
        {
            deathSummaryLifecycleHooked = right != null && left != null && initialize != null;
        }

        internal void PageRegistrationFailed() { deathSummaryLifecycleHooked = false; }
    }

    public partial class EtgMultiplayerPlugin
    {
#if !ETGM_DIFFICULTY_OFFLINE_TEST
        private const byte MsgSettlement = EtgMultiplayer.SettlementScoreboard.MsgSettlement;
        private const byte MsgSettlementAck = 0x62;
        private const byte MsgFinalStatsReady = 0x63;
        // R11（计划 14.3.3）：一条结算记录 = 一条 `MsgRunStats` 记录（统计 + 参与者身份）。
        // §11.89 把统计记录从 32 加到 36 之后，这里原来按 48 写的槽会让身份 Guid 的
        // 前 4 字节盖住 `revives`（结算路径在 T06-01 里没被驱动，所以只有 lifecycle 那一条能看到）。
        // R12（计划 14.3.2）：统计记录自己也长出了身份（36→52），两个布局合并成同一个常量，
        // 于是"结算表"和"实时表"永远是同一张表，不会再有第二次偏移漂移。
        private const int SettlementRecordSize = EtgMultiplayer.SettlementScoreboard.SettlementRecordSize;
        private const int SettlementIdentityOffset = StatsIdentityOffset;
        // R12（计划 14.3.3）：`Begin(settlementId, branch, freezeTick, commitCut, membershipRevision)`。
        //   0..4    magic
        //   4       type
        //   6       记录条数
        //   7       结束原因
        //   8..12   结算 revision
        //   12      连接掩码
        //   13      协议号
        //   14      完整性标志（见 SettlementIntegrity*）
        //   15      0
        //   16..20  记录集校验和
        //   20..24  freezeTick
        //   24..32  commitCut（64 位：权威端应用过的命中序数）
        //   32..36  membershipRevision
        //   36..52  settlementId
        //   52..68  branch
        //   68..72  冻结时仍未落地的已接纳事务数（完整性那一位说的"多少"，四端都能显示）
        //   72..74  未确认/缺席槽位掩码；74..76保留
        //   76..84  主机冻结的首领身体总数（64位）
        //   84..88  主机首次冻结的本局用时（float秒）
        //   88..90  首次冻结的难度档位、特殊玩法掩码
        //   90..92  保留零
        //   92..    记录（4 × StatsRecordSize）
        private const int SettlementHeaderSize = EtgMultiplayer.SettlementScoreboard.SettlementHeaderSize;
        private const int SettlementChecksumOffset = EtgMultiplayer.SettlementScoreboard.SettlementChecksumOffset;
        private const int SettlementProtocolOffset = EtgMultiplayer.SettlementScoreboard.SettlementProtocolOffset;
        private const int SettlementIntegrityOffset = EtgMultiplayer.SettlementScoreboard.SettlementIntegrityOffset;
        private const int SettlementFreezeTickOffset = EtgMultiplayer.SettlementScoreboard.SettlementFreezeTickOffset;
        private const int SettlementCommitCutOffset = EtgMultiplayer.SettlementScoreboard.SettlementCommitCutOffset;
        private const int SettlementMembershipOffset = EtgMultiplayer.SettlementScoreboard.SettlementMembershipOffset;
        private const int SettlementIdOffset = EtgMultiplayer.SettlementScoreboard.SettlementIdOffset;
        private const int SettlementBranchOffset = EtgMultiplayer.SettlementScoreboard.SettlementBranchOffset;
        private const int SettlementBacklogOffset = EtgMultiplayer.SettlementScoreboard.SettlementBacklogOffset;
        private const int SettlementBossesOffset = EtgMultiplayer.SettlementScoreboard.SettlementBossesOffset;
        private const int SettlementDurationOffset = EtgMultiplayer.SettlementScoreboard.SettlementDurationOffset;
        private const int SettlementDifficultyPresetOffset = EtgMultiplayer.SettlementScoreboard.SettlementDifficultyPresetOffset;
        private const int SettlementDifficultyModesOffset = EtgMultiplayer.SettlementScoreboard.SettlementDifficultyModesOffset;
        // R11（计划 14.3.4/14.4）：两张逐端位掩码——**谁没确认最终状态**、**哪几个座位缺端**。
        // §11.94 把它们留在主机的字段和日志里，接收端只能看见一位"不完整"：既说不出缺的是哪一端，
        // 也说不清是"没确认"还是"人不在"（实测 `20260918-083911-662`：缺端那一档四端读到的
        // 掩码都是 0，完整性那一行只有"不完整（缺端）"）。
        private const int SettlementUnconfirmedOffset = EtgMultiplayer.SettlementScoreboard.SettlementUnconfirmedOffset;
        private const int SettlementMissingOffset = EtgMultiplayer.SettlementScoreboard.SettlementMissingOffset;
        // ACK 回带的那几样：revision[8..12) + checksum[12..16) 沿用原布局，后面接
        // cut[20..28) + settlementId[28..44) + branch[44..60)。
        private const int SettlementAckSize = 60;
        private const int SettlementAckCutOffset = 20;
        private const int SettlementAckIdOffset = 28;
        private const int SettlementAckBranchOffset = 44;
        // 冻结那一刻"已接纳的因果事件是不是都落地了"。只有第 1 位（drained）是"完整"，
        // 其余都表示这份表**关于这些事**是不完整的：不是零，也不是等着等着就变成零。
        private const byte SettlementIntegrityDrained = 1;
        private const byte SettlementIntegrityBacklogHeld = 2;
        private const byte SettlementIntegrityMissingEnd = 4;
        // R12（§11.94 实测出来的第三条）：某一端**在线**、却迟迟没有确认"最终状态"
        // （典型的成因是它的命中请求还没被权威端落地/确认，客户端因此一直压在
        // `pendingEnemyHits` 上）。这一条以前会让冻结**无限期等下去**——完整局卡在结算界面。
        private const byte SettlementIntegrityUnconfirmedEnds = 8;
        // 计划 14.3.4：冻结前给已接纳的命中一个**有限**期限落地；到期就冻结并标不完整，
        // 不无限等（这一条是"不当成零、不无限等待"里的后半句）。
        private const float SettlementDrainSeconds = 3f;
        // 整个收尾等待（等各端确认最终状态、等已接纳的事务落地）的总期限。超过它就冻结，
        // 并把"谁没确认"标出来——"不当成零、也不无限等待"里的后半句对**确认**同样成立。
        private const float SettlementClosingSeconds = 6f;
        private Guid settlementId;
        private Guid settlementBranch;
        private uint settlementFreezeTick;
        private long settlementCommitCut;
        private long settlementBossesKilled;
        private float settlementDurationSeconds = -1f;
        private byte FrozenDifficultyPresetId;
        private byte FrozenDifficultyModesMask;
        private uint settlementMembershipRevision;
        private byte settlementIntegrity;
        private long settlementIncompleteBacklog;
        // 冻结时缺的是哪几个座位（诊断与证据用；线上凭完整性标志 + 连接掩码 + 记录身份即可推出）。
        private byte settlementMissingSlots;
        // 没确认最终状态的座位（诊断与证据；线上凭完整性标志即可）。
        private byte settlementUnconfirmedSlots;
        private sealed class ScoreboardState
        {
            internal long settlementUnconfirmedFreezes;
            internal float settlementDrainStarted = -1f;
            internal long settlementAckIdMismatch;
            // 冻结时仍有未定事务（已接纳但没落地）的结算次数——"标不完整"这件事本身要可数。
            internal long settlementIncompleteFreezes;
            internal readonly System.Collections.Generic.HashSet<Guid> settlementAcknowledged = new System.Collections.Generic.HashSet<Guid>();
            internal bool settlementDeathRecorded;
            internal uint closingStatsRevision;
            internal long settlementAckMismatch, settlementChecksumRejected, settlementProtocolRejected;
            internal float closingStableSince = -1f;
            internal float settlementSendTimer;
            internal float finalReadySendTimer;
            internal long settlementViewModelBuilds;
            internal long settlementViewModelDraws;
            internal float runStartUnscaled = -1f;
            internal bool nativeSkinResolved;
            internal readonly TeamSettlementRenderer teamRenderer = new TeamSettlementRenderer();
            // 角色头像：游戏 UI 里每个角色都有一张 `talking_bar_character_window_<角色>_001`。
            // 卡片上那个位置就放这个（参考图里是角色立绘，我们没有立绘，用游戏自己的角色图）。
            internal readonly System.Collections.Generic.Dictionary<int, Texture> nativePortraits = new System.Collections.Generic.Dictionary<int, Texture>();
            internal readonly System.Collections.Generic.Dictionary<int, Rect> nativePortraitUvs = new System.Collections.Generic.Dictionary<int, Rect>();
            internal readonly System.Collections.Generic.Dictionary<int, SettlementPortrait> settlementPortraits =
                new System.Collections.Generic.Dictionary<int, SettlementPortrait>();

            internal int nativeFontSize = 16;

            internal GUIStyle settlementTitleStyle;
            internal GUIStyle settlementHeadStyle;
            internal GUIStyle settlementCellStyle;
            internal GUIStyle settlementNameStyle;
            // 保留旧style夹具直接检查的单行裁剪状态；团队页使用UiTheme，不消费此字段。
            internal bool settlementPanelTextWrapFree;

            // 计划 14.3.5：冻结之后"需要补正就发显式新 revision"。
            //
            // 什么算需要补正：冻结时那一批**已接纳但没落地**的事务（计划 14.3.4 的有限期限把它们留在
            // 了表外，表头因此标了"不完整"）后来真的落地了——权威端的切口因此前进。这时不去改那张
            // 冻结表，而是**再冻一次**（新的 settlementId/冻结拍/切口/revision/校验和），把新版广播出去。
            //
            // 只在"确实前进过"时发一次：`settlementCorrectionCut` 记住上一次发布时的切口，避免同一批
            // 落地反复重发；补正次数、被补上的事务数都记在计数里，夹具可以断言"补正是显式的、有界的"。
            internal long settlementCorrectionsSent;
            internal long settlementCorrectionsApplied;
            internal long settlementCorrectionEvents;
            internal long settlementCorrectionCut = -1;
            internal bool settlementCorrectionPublished;
            internal float settlementCorrectionResendUntil = -1f;
            internal long settlementCorrectionResends;

            // 客户端按记录中的完整房间键归并。零号桶含所有未单列的房间；个人份额不是团队总数。
            internal readonly System.Collections.Generic.Dictionary<string, RoomLedgerEntry> remoteRoomLedger =
                new System.Collections.Generic.Dictionary<string, RoomLedgerEntry>(StringComparer.Ordinal);
            internal readonly System.Collections.Generic.List<string> remoteRoomOrder = new System.Collections.Generic.List<string>();
            internal long remoteRoomLedgerRevision = -1;
            internal readonly System.Collections.Generic.HashSet<int> settlementIconMissing = new System.Collections.Generic.HashSet<int>();
            internal readonly System.Collections.Generic.HashSet<int> settlementIconDiagLogged = new System.Collections.Generic.HashSet<int>();
            internal GameObject settlementIconStage;
            internal Camera settlementIconCamera;
            internal Material settlementIconDisplayMaterial;
            internal long settlementIconNativeRenders;
            internal long settlementIconNativeRenderFailures;
            internal long settlementIconMaterialNormalizations;

            // P5-27（用户要求 2026-09-20）：结算页的字号也必须随分辨率走。
            // 原先 `title=20 / head=13 / cell=14 / pickupName=9` 是**写死**的，而且标题那行还把刚取到的
            // 原生字号立刻覆盖掉（旧 :3051-3052 相邻两行自相矛盾）。这里统一按屏幕高度缩放，并缓存上次的
            // 比例 —— 分辨率变化时把已建好的样式置空，让它们按新比例重建。
            internal float settlementPanelScale = -1f;

            internal System.Collections.Generic.Dictionary<int, GUIStyle> settlementCardCellStyles;
            internal GUIStyle settlementPickupNameStyle;
        }

        private readonly ScoreboardState scoreboardState = new ScoreboardState();
        private readonly System.Collections.Generic.Dictionary<int, PlayerRunStats> settlementStats = new System.Collections.Generic.Dictionary<int, PlayerRunStats>();
        private readonly System.Collections.Generic.Dictionary<int, Guid> settlementIdentities = new System.Collections.Generic.Dictionary<int, Guid>();
        private readonly System.Collections.Generic.Dictionary<int, uint> finalReadyVitals = new System.Collections.Generic.Dictionary<int, uint>();
        private readonly EtgMultiplayer.SettlementScoreboard settlementDisplay = new EtgMultiplayer.SettlementScoreboard();
        private bool settlementPending { get { return settlementDisplay.Pending; } }
        private bool settlementFinalized { get { return settlementDisplay.Finalized; } }
        private bool settlementVisible { get { return settlementDisplay.Visible; } }
        private bool nativeDeathPageOwnsSettlement { get { return settlementDisplay.NativePage; } }
        private byte settlementReason;
        private byte settlementConnectedMask;
        private uint settlementRevision;
        // R11（计划 14.3.3）：冻结记录集的校验和，以及两侧各自拒绝/不一致的计数。
        private uint settlementChecksum;
        private byte[] finalSettlementPacket { get { return settlementDisplay.CopyFinalPacket(); } }
        // ---- R12（计划 14.4）结算视图：view-model 只在一组输入变化时重建 ----
        // 输入 = 冻结表 revision/是否已冻结、页签、排序键与方向、选中的玩家、窗口宽度档、
        // 四席显示名、完整性标志、历史参与者与世界未归属量。读数与字符串都在重建时算一次，
        // 绘制只读；`settlementViewModelDraws` 与 `settlementViewModelBuilds` 的对比就是
        // "不在 OnGUI 每帧重建"的可读证据。
        // 一张卡片 = 一名参与者。字段对齐参考图的卡片：头像/名条、六个统计格（造成伤害/承伤/
        // 首领伤害、击杀/倒地/救援）、道具图标网格、底部资源条。**没有真实来源的格子留空**
        // （用户在 2026-09-18 明确："有真实来源的就填，没有的你自己看看有没有什么可以替代的，
        // 实在没有就不填"），不编数字。
        private sealed class SettlementViewRow : TeamSettlementRenderer.IRow
        {
            public int slot;
            public string label = "-";          // 已截断的显示名
            public string tooltip = "";         // 完整名字（悬停时用）
            public string damage = "-";
            public string share = "-";
            public string kills = "-";
            public string deaths = "-";
            public string revives = "-";
            public string taken = "-";
            public string participation = "-";
            public string state = "";
            public bool present;
            public bool known;
            public double damageValue;
            // 卡片专用：参战等级（用"这一局的首领数 + 击杀数"这类真实读数替代参考图的
            // "梦魔 N"难度标签——我们没有难度等级这个数据，也不能编），六个统计格的标题与数值，
            // 以及每人本局装备的 pickup id 列表（图标网格用真实图标渲染）。
            public string badge = "";
            public string bossDamage = "-";
            public string bossKills = "-";
            public readonly System.Collections.Generic.List<string> statLabels = new System.Collections.Generic.List<string>();
            public readonly System.Collections.Generic.List<string> statValues = new System.Collections.Generic.List<string>();
            // 与 statValues 逐格对应的数值（没有读数时为 NaN），结算页用它标出本队每项最高值。
            public readonly System.Collections.Generic.List<double> statNumbers = new System.Collections.Generic.List<double>();
            public readonly System.Collections.Generic.List<int> items = new System.Collections.Generic.List<int>();
            public string healthLine = "";
            public string armorLine = "";
            public string keysLine = "";
            public string currencyLine = "";
            public string blanksLine = "";
            public bool hasResources;

            int TeamSettlementRenderer.IRow.Slot { get { return slot; } }
            bool TeamSettlementRenderer.IRow.Present { get { return present; } }
            string TeamSettlementRenderer.IRow.Label { get { return label; } }
            string TeamSettlementRenderer.IRow.Badge { get { return badge; } }
            bool TeamSettlementRenderer.IRow.HasResources { get { return hasResources; } }
            string TeamSettlementRenderer.IRow.HealthLine { get { return healthLine; } }
            string TeamSettlementRenderer.IRow.ArmorLine { get { return armorLine; } }
            string TeamSettlementRenderer.IRow.KeysLine { get { return keysLine; } }
            string TeamSettlementRenderer.IRow.CurrencyLine { get { return currencyLine; } }
            string TeamSettlementRenderer.IRow.BlanksLine { get { return blanksLine; } }
            string TeamSettlementRenderer.IRow.Participation { get { return participation; } }
            int TeamSettlementRenderer.IRow.StatCount { get { return statLabels.Count; } }
            int TeamSettlementRenderer.IRow.NumberCount { get { return statNumbers.Count; } }
            double TeamSettlementRenderer.IRow.Number(int n) { return statNumbers[n]; }
            string TeamSettlementRenderer.IRow.StatLabel(int n) { return statLabels[n]; }
            string TeamSettlementRenderer.IRow.StatValue(int n) { return statValues[n]; }
            int TeamSettlementRenderer.IRow.ItemCount { get { return items == null ? 0 : items.Count; } }
            int TeamSettlementRenderer.IRow.Item(int n) { return items[n]; }
        }

        private sealed class SettlementViewModel
        {
            public SettlementViewKeyCache.Key inputs;
            public int tab;
            public int sort;
            public bool descending = true;
            public bool twoRow;
            public int selectedSlot = -1;
            public string titleLine = "";
            public string scopeLine = "";
            public string detailLine = "";
            public string difficultyBadge;
            // 结算页顶栏三枚摘要（与 titleLine 同一份读数，拆开是为了分格排版）。
            public string summaryDamage = "-";
            public string summaryDuration = "-";
            public string summaryBosses = "-";
            public readonly System.Collections.Generic.List<SettlementViewRow> rows = new System.Collections.Generic.List<SettlementViewRow>();
            public readonly System.Collections.Generic.List<string> networkLines = new System.Collections.Generic.List<string>();
            // R11（计划 14.4 的另外两个页签）：按**房间**与按**首领**记账。房间这一页只冻结
            // "属于房间的那一份账"（每个房间里的伤害与击杀），首领这一页只列被击杀的首领。
            public string bossLine = "";
            public readonly System.Collections.Generic.List<string> bossLines = new System.Collections.Generic.List<string>();
            public readonly System.Collections.Generic.List<SettlementViewRoom> rooms = new System.Collections.Generic.List<SettlementViewRoom>();
        }

        private sealed class SettlementViewRoom
        {
            public string room = "";
            public double damage;
            public string damageText = "-";
            public int kills;
            public int bosses;
            public bool frozen;
        }

        private sealed class SettlementViewCacheCore
        {
            private SettlementViewModel settlementView;

            internal void Ensure(EtgMultiplayerPlugin game)
            {
                var inputs = game.SettlementViewInputs();
                if (settlementView != null && settlementView.inputs.Equals(inputs)) return;
                settlementView = game.SettlementBuildView(inputs);
                game.scoreboardState.settlementViewModelBuilds++;
            }

            internal void Invalidate() { settlementView = null; }

            internal void SelectSlot(EtgMultiplayerPlugin game, int delta)
            {
                if (settlementView == null || settlementView.rows.Count == 0) return;
                int index = 0;
                for (int i = 0; i < settlementView.rows.Count; i++)
                    if (settlementView.rows[i].slot == game.settlementSelectedSlot) index = i;
                index = (index + delta + settlementView.rows.Count) % settlementView.rows.Count;
                game.settlementSelectedSlot = settlementView.rows[index].slot;
            }

            internal void PrepareItemIcons(EtgMultiplayerPlugin game)
            {
                if (settlementView == null) return;
                for (int i = 0; i < settlementView.rows.Count; i++)
                {
                    System.Collections.Generic.List<int> items = settlementView.rows[i].items;
                    for (int j = 0; j < items.Count; j++) game.PrepareSettlementItemIcon(items[j]);
                }
            }

            internal void DrawDifficulty(EtgMultiplayerPlugin game) { game.DrawDeathSummaryDifficulty(settlementView); }
            internal void DrawTeam(EtgMultiplayerPlugin game) { game.DrawTeamSettlement(settlementView); }
        }

        private readonly SettlementViewKeyCache settlementViewKeys = new SettlementViewKeyCache();
        private readonly SettlementViewCacheCore settlementViewCache = new SettlementViewCacheCore();
        private int settlementTab;
        private int settlementSort;
        private bool settlementSortDescending;
        private int settlementSelectedSlot = -1;
        private const int SettlementSortCount = 6;   // slot/伤害/击杀/承伤/倒地/救援

        private static string SettlementTabName(int tab)
        {
            switch (tab)
            {
                case 0: return MenuText("Overview", "总览");
                case 1: return MenuText("Bosses", "首领");
                case 2: return MenuText("Rooms", "房间");
                default: return MenuText("Network", "联机");
            }
        }

        // 本局时长：会话开始的那一刻起算（重开一局即重算）。
        private float RunDurationSeconds()
        {
            if (settlementFinalized) return settlementDurationSeconds;
            if (!sessionStarted) return -1f;
            float start = scoreboardState.runStartUnscaled;
            if (start < 0f && scoreboardState.settlementDrainStarted > 0f) start = scoreboardState.settlementDrainStarted;
            return start < 0f ? -1f : Mathf.Max(0f, Time.unscaledTime - start);
        }
        private sealed class SettlementPortrait
        {
            public Texture texture;
            public Rect uv;
        }

        private static string NativeWinPortraitName(PlayableCharacters character)
        {
            switch (character)
            {
                case PlayableCharacters.Convict: return "Win_Pic_Convict_001";
                case PlayableCharacters.Pilot: return "Win_Pic_Pilot_001";
                case PlayableCharacters.Soldier: return "Win_Pic_Marine_001";
                case PlayableCharacters.Guide: return "Win_Pic_Hunter_001";
                case PlayableCharacters.Robot: return "Win_Pic_Robot_001";
                case PlayableCharacters.Bullet: return "Win_Pic_Bullet_001";
                case PlayableCharacters.Gunslinger: return "Win_Pic_Slinger_001";
                case PlayableCharacters.Eevee: return "Win_Pic_Eevee_001";
                default: return null;
            }
        }

        private void ResolveNativePortraits(dfAtlas atlas)
        {
            for (int character = 0; character < 8; character++)
            {
                // 先取游戏自己的胜利/角色图：它们是完整的角色插画，不是透明的 HUD 小图。
                string resourceName = NativeWinPortraitName((PlayableCharacters)character);
                Texture resource = string.IsNullOrEmpty(resourceName) ? null
                    : BraveResources.Load(resourceName, ".png") as Texture;
                if (resource != null)
                {
                    scoreboardState.nativePortraits[character] = resource;
                    scoreboardState.nativePortraitUvs[character] = new Rect(0f, 0f, 1f, 1f);
                    continue;
                }
                string key = NativePortraitName((PlayableCharacters)character);
                string deathKey = DeathSummaryPortrait((PlayableCharacters)character);
                Texture texture = null;
                Rect uv = new Rect(0f, 0f, 1f, 1f);
                bool found = !string.IsNullOrEmpty(key) && atlas != null
                    && TryResolveAtlasSprite(atlas, key, ref texture, ref uv);
                if (!found && !string.IsNullOrEmpty(deathKey) && atlas != null)
                    found = TryResolveAtlasSprite(atlas, deathKey, ref texture, ref uv);
                if (!found && !string.IsNullOrEmpty(deathKey))
                    found = TryResolveDeathAtlasSprite(deathKey, ref texture, ref uv);
                if (found)
                {
                    scoreboardState.nativePortraits[character] = texture;
                    scoreboardState.nativePortraitUvs[character] = uv;
                }
            }
        }

        private static bool TryResolveDeathAtlasSprite(string name, ref Texture texture, ref Rect uv)
        {
            try
            {
                AmmonomiconController book = AmmonomiconController.Instance;
                if (book != null && book.AmmonomiconBasePrefab != null)
                {
                    dfGUIManager manager = book.AmmonomiconBasePrefab.GetComponent<dfGUIManager>();
                    if (manager != null && manager.DefaultAtlas != null
                        && TryResolveAtlasSprite(manager.DefaultAtlas, name, ref texture, ref uv)) return true;
                }
                foreach (dfGUIManager manager in dfGUIManager.ActiveManagers)
                    if (manager != null && manager.DefaultAtlas != null
                        && TryResolveAtlasSprite(manager.DefaultAtlas, name, ref texture, ref uv)) return true;
            }
            catch (Exception) { }
            return false;
        }

        // 游戏自己的角色图（图集里真实存在的键；名字来自反编译源码里游戏自己用的 `SpriteName`）。
        // 只有这几个角色有对应图，其余角色留空——不拿别的东西冒充立绘。
        private static string NativePortraitName(PlayableCharacters character)
        {
            switch (character)
            {
                case PlayableCharacters.Pilot: return "talking_bar_character_window_convict_001";
                case PlayableCharacters.Convict: return "talking_bar_character_window_convict_003";
                case PlayableCharacters.Robot: return "talking_bar_character_window_rogue_003";
                case PlayableCharacters.Soldier: return "talking_bar_character_window_marine_001";
                case PlayableCharacters.Cosmonaut: return "talking_bar_character_window_marine_003";
                case PlayableCharacters.Guide: return "talking_bar_character_window_guide_001";
                case PlayableCharacters.Bullet: return "talking_bar_character_window_bullet_001";
                case PlayableCharacters.Gunslinger: return "talking_bar_character_window_slinger_003";
                default: return null;
            }
        }

        private bool TryMakePortrait(tk2dBaseSprite body, out Texture texture, out Rect uv)
        {
            texture = null;
            uv = new Rect(0f, 0f, 1f, 1f);
            try
            {
                if (body == null || body.Collection == null || body.spriteId < 0
                    || body.spriteId >= body.Collection.spriteDefinitions.Length) return false;
                tk2dSpriteDefinition definition = body.Collection.spriteDefinitions[body.spriteId];
                if (definition == null || definition.uvs == null || definition.uvs.Length < 4) return false;
                Material material = definition.material;
                if (material == null && body.renderer != null) material = body.renderer.sharedMaterial;
                if (material == null || material.mainTexture == null) return false;
                texture = material.mainTexture;
                float uMin = 1f, uMax = 0f, vMin = 1f, vMax = 0f;
                for (int index = 0; index < 4; index++)
                {
                    uMin = Mathf.Min(uMin, definition.uvs[index].x);
                    uMax = Mathf.Max(uMax, definition.uvs[index].x);
                    vMin = Mathf.Min(vMin, definition.uvs[index].y);
                    vMax = Mathf.Max(vMax, definition.uvs[index].y);
                }
                uv = new Rect(uMin, vMin, Mathf.Max(0.0001f, uMax - uMin),
                    Mathf.Max(0.0001f, vMax - vMin));
                return true;
            }
            catch (Exception) { return false; }
        }

        private void CaptureSettlementPortraits()
        {
            scoreboardState.settlementPortraits.Clear();
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                tk2dBaseSprite body = null;
                try
                {
                    GameManager gm = GameManager.Instance;
                    if (slot == mySlot && gm != null && gm.PrimaryPlayer != null)
                        body = gm.PrimaryPlayer.sprite;
                    else
                    {
                        GameObject ghost;
                        if (ghosts.TryGetValue(slot, out ghost) && ghost != null)
                            body = BodySpriteFor(slot, ghost);
                    }
                    Texture texture;
                    Rect uv;
                    if (!TryMakePortrait(body, out texture, out uv)) continue;
                    scoreboardState.settlementPortraits[slot] = new SettlementPortrait { texture = texture, uv = uv };
                }
                catch (Exception) { }
            }
            LogBoth("Settlement portraits captured: " + scoreboardState.settlementPortraits.Count + "/" + (MaxPeers + 1));
        }

        private bool TryResolveBodyPortrait(int slot, out Texture texture, out Rect uv)
        {
            texture = null;
            uv = new Rect(0f, 0f, 1f, 1f);
            SettlementPortrait cached;
            if (scoreboardState.settlementPortraits.TryGetValue(slot, out cached) && cached != null
                && cached.texture != null)
            {
                texture = cached.texture;
                uv = cached.uv;
                return true;
            }
            try
            {
                tk2dBaseSprite body = null;
                GameManager gm = GameManager.Instance;
                if (slot == mySlot && gm != null && gm.PrimaryPlayer != null)
                    body = gm.PrimaryPlayer.sprite;
                else
                {
                    GameObject ghost;
                    if (ghosts.TryGetValue(slot, out ghost) && ghost != null)
                        body = BodySpriteFor(slot, ghost);
                }
                return TryMakePortrait(body, out texture, out uv);
            }
            catch (Exception) { return false; }
        }

        // 卡片顶部优先画当前端真实的角色 sprite（主机用 PrimaryPlayer，队友用 ghost），
        // 不依赖原版死亡页是否已经实例化；只有真实 sprite 不可用时才退回图集头像。
        private void DrawCardPortrait(SettlementViewRow row, Rect area)
        {
            Texture texture;
            Rect uv;
            PlayerRunStats stats = RowStatsOf(row);
            // Wiki.gg 的角色 Icon 是专门的正方形 Face Card，比 Win_Pic 这类大幅插画更适合
            // 放进四人结算卡；资源已嵌入插件，不会在游戏运行时访问网络。
            if (stats != null && stats.character != 255
                && WikiSettlementPortraits.TryGet(stats.character, out texture))
            {
                Color wikiBefore = GUI.color;
                GUI.color = Color.white;
                try { GUI.DrawTextureWithTexCoords(area, texture, new Rect(0f, 0f, 1f, 1f), true); }
                catch (Exception) { }
                GUI.color = wikiBefore;
                return;
            }
            // 完整胜利插画/原版头像优先；它们不会因为死亡后角色对象被隐藏而变透明。
            if (stats != null && stats.character != 255
                && scoreboardState.nativePortraits.TryGetValue(stats.character, out texture) && texture != null
                && scoreboardState.nativePortraitUvs.TryGetValue(stats.character, out uv))
            {
                Color before = GUI.color;
                GUI.color = Color.white;
                try { GUI.DrawTextureWithTexCoords(area, texture, uv, true); }
                catch (Exception) { }
                GUI.color = before;
                return;
            }
            // 资源缺失时再用全灭瞬间缓存下来的真实角色 sprite。
            if (TryResolveBodyPortrait(row.slot, out texture, out uv))
            {
                Color bodyBefore = GUI.color;
                GUI.color = Color.white;
                try { GUI.DrawTextureWithTexCoords(area, texture, uv, true); }
                catch (Exception) { }
                GUI.color = bodyBefore;
                return;
            }
            // 极端情况下该角色的图集资源还没装载：保留角色卡的徽章位和槽位身份，
            // 不用一个空白矩形冒充立绘。
            Color badgeBefore = GUI.color;
            GUI.color = row.slot == mySlot ? new Color(0.30f, 0.17f, 0.08f, 1f)
                : new Color(0.15f, 0.13f, 0.18f, 1f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = row.slot == mySlot ? new Color(0.95f, 0.70f, 0.25f, 1f)
                : new Color(0.62f, 0.58f, 0.72f, 1f);
            GUI.DrawTexture(new Rect(area.x + 2f, area.y + 2f, area.width - 4f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(area.x + 2f, area.y + area.height - 4f, area.width - 4f, 2f), Texture2D.whiteTexture);
            GUI.Label(area, "P" + (row.slot + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                CardCellStyle(Mathf.Max(0.7f, area.width / 42f), Color.white));
            GUI.color = badgeBefore;
        }
        private void ResolveNativeSkin()
        {
            if (scoreboardState.nativeSkinResolved) return;
            scoreboardState.nativeSkinResolved = true;
            string report = "";
            try
            {
                dfFontBase font = null;
                GameUIRoot ui = GameUIRoot.Instance;
                if (ui != null && ui.p_playerCoinLabel != null) font = ui.p_playerCoinLabel.Font;
                if (font == null)
                    foreach (dfGUIManager manager in dfGUIManager.ActiveManagers)
                    {
                        font = manager.DefaultFont;
                        if (font != null) break;
                    }
                if (font != null && font.Material != null && font.Material.mainTexture != null)
                {
                    scoreboardState.nativeFontSize = font.FontSize > 0 ? font.FontSize : 16;
                    report += "font=" + font.name + "(" + scoreboardState.nativeFontSize + ")";
                }
                else report += "font=none";
                dfAtlas atlas = null;
                if (ui != null && ui.p_playerCoinLabel != null && ui.p_playerCoinLabel.GUIManager != null)
                    atlas = ui.p_playerCoinLabel.GUIManager.DefaultAtlas;
                if (atlas != null)
                {
                    report += " atlas=" + atlas.name;
                }
                else report += " atlas=none";
                ResolveNativePortraits(atlas);
            }
            catch (Exception e) { report += " error=" + e.GetType().Name; }
            LogBoth("Settlement native skin: " + report);
        }

        private static bool TryResolveAtlasSprite(dfAtlas atlas, string name, ref Texture texture, ref Rect uv)
        {
            try
            {
                dfAtlas.ItemInfo item = atlas[name];
                if (item == null) return false;
                Material material = atlas.Material;
                Texture source = material == null ? null : material.mainTexture;
                if (source == null) return false;
                float width = source.width, height = source.height;
                if (width <= 0f || height <= 0f) return false;
                Rect region = item.region;
                if (region.width <= 0f || region.height <= 0f) return false;
                uv = region;
                texture = source;
                return true;
            }
            catch (Exception) { return false; }
        }

        private bool RosterAllDead()
        {
            if (!LocalVitalsReady() || CoopPastDuelActive() || HasLivingRecoveringPeer()) return false;
            bool any = false;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!CoopSlotConnected(slot)) continue;
                any = true;
                CoopLife life;
                if (!coopLives.TryGetValue(slot, out life) || !life.downed) return false;
            }
            return any;
        }

        private void BeginSettlement(byte reason)
        {
            if (IsClient || settlementPending || settlementFinalized) return;
            if (personalPauseActive) { EndPersonalBook(); HandoffPersonalPause(); }
            // BeginSettlement is also reached from the host-only fallback when
            // the native result book already owns the screen.  Preserve that
            // ownership instead of popping the custom page over it.
            settlementDisplay.BeginDisplay();
            coopRecoveryInteraction.CloseNetworkPanel();
            settlementReason = reason;
            scoreboardState.closingStableSince = -1f;
            finalReadyVitals.Clear();
            rescueChannels.Clear();
            // R12（计划 14.3.3）：Begin 现在就记下这一份结算的**身份**与它冻结时的会话状态：
            // 结算实例 id（ACK 按它认账）、分支（回滚之后是新分支）、成员版本（谁在场是第几版），
            // 以及"给已接纳的因果事件留多长落地期限"（计划 14.3.4，有限、不无限等）。
            settlementId = Guid.NewGuid();
            settlementBranch = runBranchId;
            settlementMembershipRevision = rosterRevision;
            scoreboardState.settlementDrainStarted = Time.unscaledTime;
            settlementIntegrity = 0;
            settlementIncompleteBacklog = 0;
            LogBoth("Settlement begin: id=" + settlementId.ToString("N") + " branch="
                + settlementBranch.ToString("N") + " membership=" + settlementMembershipRevision
                + " reason=" + reason);
            BroadcastCoopLife();
            LogBoth("Run ending: waiting for acknowledged hits and final native vitals.");
        }

        // 冻结前的"未定事务"读数：权威端已接纳但还没落地的命中（延后队列）与还没收到的确认。
        // 计划 14.3.4 要的是"在有限期限内处理已接纳因果事件；缺端/未定事务标数据不完整"，
        // 所以这里既给出积压量，也给出期限是否已到。
        private long SettlementPendingBacklog()
        {
            long backlog = deferredHostHitCount;
            foreach (System.Collections.Generic.KeyValuePair<Peer, HitHistory> pair in hitHistories)
                if (pair.Key != null && pair.Key.assignedSlot > 0) backlog += pair.Value.queued.Count;
            return backlog;
        }

        private byte SettlementIntegrityNow(out long backlog)
        {
            backlog = SettlementPendingBacklog();
            byte flags = 0;
            if (backlog > 0) flags |= SettlementIntegrityBacklogHeld;
            // 缺端：这一局里**有身份**、但此刻连不上的座位。判据必须落在"座位有主人、却没有活着的
            // 连接"上——过期的传输已经被回收出 `peers` 了，按"peers 里有没有超时记录"来判会得出
            // "完整"（实测 `20260918-054112-345`：C 的传输过期回收之后，冻结表自称 integrity=1）。
            settlementMissingSlots = 0;
            settlementUnconfirmedSlots = 0;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if (!ParticipantSlotReserved(slot) || CoopSlotConnected(slot)) continue;
                flags |= SettlementIntegrityMissingEnd;
                settlementMissingSlots |= (byte)(1 << slot);
            }
            // 在线但没确认最终状态的端：逐条对着 `FinalReportsReady` 的判据再看一遍。
            foreach (Peer peer in peers.Values)
            {
                if (peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout || peer.recoveryRequired) continue;
                uint ready;
                PlayerVitals vitals;
                if (finalReadyVitals.TryGetValue(peer.assignedSlot, out ready)
                    && playerVitals.TryGetValue(peer.assignedSlot, out vitals)
                    && unchecked((int)(vitals.sequence - ready)) >= 0) continue;
                flags |= SettlementIntegrityUnconfirmedEnds;
                settlementUnconfirmedSlots |= (byte)(1 << peer.assignedSlot);
            }
            if (!playerVitals.ContainsKey(0))
            {
                flags |= SettlementIntegrityUnconfirmedEnds;
                settlementUnconfirmedSlots |= 1;
            }
            return flags == 0 ? SettlementIntegrityDrained : flags;
        }

        private bool FinalReportsReady()
        {
            foreach (Peer peer in peers.Values)
            {
                if (peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout || peer.recoveryRequired) continue;
                uint ready;
                PlayerVitals vitals;
                if (!finalReadyVitals.TryGetValue(peer.assignedSlot, out ready)
                    || !playerVitals.TryGetValue(peer.assignedSlot, out vitals)
                    || unchecked((int)(vitals.sequence - ready)) < 0) return false;
            }
            return playerVitals.ContainsKey(0);
        }

        private static int? LocalCollectedMoney()
        {
            if (!GameStatsManager.HasInstance) return null;
            return (int)GameStatsManager.Instance.GetSessionStatValue(TrackedStats.TOTAL_MONEY_COLLECTED);
        }

        private byte[] BuildFinalStatsReady()
        {
            byte[] ready = BuildPacket(MsgFinalStatsReady, mySlot, Vector3.zero);
            WriteSettlementValue(ready, 8, localVitals.sequence);
            // 0x63 的序号后跟拾金标记和总数。旧端尾部全零，缺报与实际零金币分开。
            int? collected = LocalCollectedMoney();
            if (collected.HasValue)
            {
                ready[12] = 1;
                WriteSettlementValue(ready, 16, collected.Value);
            }
            return ready;
        }

        private static void RecordSettlementMoney(PlayerRunStats stats, int? collected)
        {
            if (!collected.HasValue) return;
            // 保留结算卡的五项资源。重复上报只替换累计值，不能让定长串截出半个数字。
            string resources = stats.cardResources.Length == 0 ? "?|?|?|?|?" : stats.cardResources;
            string[] fields = resources.Split('|');
            if (fields.Length > 5) resources = string.Join("|", fields, 0, 5);
            string withMoney = resources + "|" + collected.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            stats.cardResources = System.Text.Encoding.UTF8.GetByteCount(withMoney) < StatsCardResourceBytes
                ? withMoney : resources;
        }

        private void HandleFinalStatsReady(byte[] packet, PeerHandle source)
        {
            if (!settlementPending || settlementFinalized) return;
            Peer peer;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (sequence == 0 || !peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0) return;
            uint previous;
            if (finalReadyVitals.TryGetValue(peer.assignedSlot, out previous)
                && unchecked((int)(sequence - previous)) <= 0) return;
            finalReadyVitals[peer.assignedSlot] = sequence;
            int collected = BitConverter.ToInt32(packet, 16);
            if (packet[12] == 1 && collected >= 0)
                RecordSettlementMoney(GetRunStats(peer.assignedSlot), collected);
            scoreboardState.closingStableSince = -1f;
        }

        private void FreezeSettlement()
        {
            if (settlementFinalized) return;
            // R12（计划 14.3.3）：冻结这一刻的 `freezeTick` 与 `commitCut` 是"这份表算到哪"的
            // 两个坐标；`commitCut` 之后被接纳的命中不在这份表里（它们要么已经落地、要么被
            // 记成不完整，绝不当成零混进去）。
            // 冻结之前先把卡片数据刷到最新：`RefreshCardData` 平时每秒跑一次，冻结可能正好落在
            // 两次之间的空档里，那份快照就会带着上一次（甚至空的）装备列表。实测
            // `20260918-151524-966`：实时报告 `items=4`，冻结表 `items=0`，断言读冻结表所以一直红。
            RefreshCardData();
            RecordSettlementMoney(GetRunStats(0), LocalCollectedMoney());
            settlementDurationSeconds = RunDurationSeconds();
            // 与用时一起只冻结一次；补正统计或重发时不再读取大厅配置。
            RunDifficultyRules rules = GetLockedRunDifficultyRules();
            FrozenDifficultyPresetId = rules.PresetId;
            FrozenDifficultyModesMask = DifficultySettlementFormat.PackModesMask(rules);
            settlementFreezeTick = sessionTick;
            settlementCommitCut = appliedHitOrdinal;
            settlementIntegrity = SettlementIntegrityNow(out settlementIncompleteBacklog);
            if ((settlementIntegrity & SettlementIntegrityBacklogHeld) != 0) scoreboardState.settlementIncompleteFreezes++;
            if ((settlementIntegrity & SettlementIntegrityUnconfirmedEnds) != 0) scoreboardState.settlementUnconfirmedFreezes++;
            if (settlementId == Guid.Empty) settlementId = Guid.NewGuid();
            if (settlementBranch == Guid.Empty) settlementBranch = runBranchId;
            long queuedBacklog = deferredHostHitCount;
            settlementStats.Clear();
            settlementIdentities.Clear();
            settlementConnectedMask = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                byte[] row = new byte[StatsRecordSize];
                WriteRunStatsRecord(row, 0, slot, GetRunStats(slot));
                PlayerRunStats frozen = ReadRunStatsRecord(row, 0);
                if (frozen != null) ApplyCardItemsText(frozen, GetRunStats(slot).cardItemsText);
                if (frozen != null) frozen.slot = slot;
                settlementStats[slot] = frozen;
                settlementIdentities[slot] = ParticipantForSlot(slot);
                if (CoopSlotConnected(slot)) settlementConnectedMask |= (byte)(1 << slot);
            }
            // 房间账与统计表同一时刻冻结（计划 14.4 的"房间"页签：结算面板读的是冻结那一刻的账，
            // 不是"到此为止还在长"的现况）。
            FreezeRoomLedger();
            settlementBossesKilled = bossesKilled;
            LogRunStatsShares();
            settlementRevision = statsRevision + 1;
            if (settlementRevision == 0) settlementRevision = 1;
            settlementDisplay.CommitFinalRows();
            settlementDisplay.RefreshPageVisibility();
            RecordLocalSettlementDeath();
            byte[] frozenPacket = BuildSettlementPacket();
            settlementDisplay.CacheFinalPacket(frozenPacket);
            settlementChecksum = SettlementChecksum(frozenPacket);
            EndHostCheckpoint();
            SendSettlementWithEquipment(BroadcastRunPacket);
            BroadcastCoopLife();
            LogBoth("Final settlement frozen id=" + settlementId.ToString("N") + " revision="
                + settlementRevision + " players=" + settlementStats.Count + " freezeTick="
                + settlementFreezeTick + " commitCut=" + settlementCommitCut + " membership="
                + settlementMembershipRevision + " integrity=" + settlementIntegrity
                + " missingSlots=" + settlementMissingSlots + " unconfirmedSlots="
                + settlementUnconfirmedSlots + " backlog=" + settlementIncompleteBacklog
                + " queued=" + queuedBacklog);
        }

        private static void WriteSettlementValue(byte[] packet, int offset, uint value) { EtgMultiplayer.SettlementScoreboard.WriteSettlementValue(packet, offset, value); }
        private static void WriteSettlementValue(byte[] packet, int offset, int value) { EtgMultiplayer.SettlementScoreboard.WriteSettlementValue(packet, offset, value); }
        private static void WriteSettlementValue(byte[] packet, int offset, float value) { EtgMultiplayer.SettlementScoreboard.WriteSettlementValue(packet, offset, value); }
        private static void WriteSettlementValue(byte[] packet, int offset, long value) { EtgMultiplayer.SettlementScoreboard.WriteSettlementValue(packet, offset, value); }

        private byte[] BuildSettlementPacket()
        {
            return settlementDisplay.BuildSettlementPacket(new SettlementWirePort(this));
        }

        private void WriteSettlementRow(byte[] packet, int offset, int slot)
        {
            PlayerRunStats record = settlementStats[slot];
            // 记录自带身份（R12）：离局保留的那一条按**它自己的**参与者署名，而不是按
            // "此刻谁坐在这个槽位上"。只有记录确实没身份时才回落到槽位解析。
            if (record != null && record.participantId == Guid.Empty)
                record.participantId = settlementIdentities[slot];
            WriteRunStatsRecord(packet, offset, slot, record, true);
            Array.Copy(record.participantId.ToByteArray(), 0, packet,
                offset + SettlementIdentityOffset, 16);
        }

        internal const int ScoreboardRowSize = StatsRecordSize;
        internal const int ScoreboardPeerLimit = MaxPeers;
        internal const uint ScoreboardMagic = Magic;
        internal const byte ScoreboardProtocol = ProtocolRevision;

        private struct SettlementWirePort : EtgMultiplayer.SettlementScoreboard.IWireHost
        {
            private readonly EtgMultiplayer.EtgMultiplayerPlugin owner;
            internal SettlementWirePort(EtgMultiplayer.EtgMultiplayerPlugin owner) { this.owner = owner; }
            public void WriteSettlementRow(byte[] packet, int offset, int slot) { owner.WriteSettlementRow(packet, offset, slot); }
            public byte settlementReason { get { return owner.settlementReason; } }
            public uint settlementRevision { get { return owner.settlementRevision; } }
            public byte settlementConnectedMask { get { return owner.settlementConnectedMask; } }
            public byte settlementIntegrity { get { return owner.settlementIntegrity; } }
            public uint settlementFreezeTick { get { return owner.settlementFreezeTick; } }
            public long settlementCommitCut { get { return owner.settlementCommitCut; } }
            public uint settlementMembershipRevision { get { return owner.settlementMembershipRevision; } }
            public Guid settlementId { get { return owner.settlementId; } }
            public Guid settlementBranch { get { return owner.settlementBranch; } }
            public long settlementIncompleteBacklog { get { return owner.settlementIncompleteBacklog; } }
            public byte settlementUnconfirmedSlots { get { return owner.settlementUnconfirmedSlots; } }
            public byte settlementMissingSlots { get { return owner.settlementMissingSlots; } }
            public long settlementBossesKilled { get { return owner.settlementBossesKilled; } }
            public float settlementDurationSeconds { get { return owner.settlementDurationSeconds; } }
            public byte FrozenDifficultyPresetId { get { return owner.FrozenDifficultyPresetId; } }
            public byte FrozenDifficultyModesMask { get { return owner.FrozenDifficultyModesMask; } }
        }


        // 冻结记录集的校验和（FNV-1a，逐字节确定，四端必须一致）：ACK 把它带回来，主机据此
        // 判"这一端手里的冻结表和我的**逐字节**一样"。R12 起覆盖面从"只盖记录"扩到
        // "盖表头（校验和自身那 4 字节除外）+ 记录"，于是 freezeTick/commitCut/membership/
        // settlementId/branch/完整性标志本身也是防篡改的。
        private static uint SettlementChecksum(byte[] packet) { return EtgMultiplayer.SettlementScoreboard.SettlementChecksum(packet); }

        private void HandleSettlement(byte[] packet)
        {
            if (!IsClient || packet[7] < 1 || packet[7] > 3 || (packet[12] & ~15) != 0) return;
            if (packet[SettlementProtocolOffset] != ProtocolRevision)
            {
                scoreboardState.settlementProtocolRejected++;
                return;
            }
            uint sentChecksum = BitConverter.ToUInt32(packet, SettlementChecksumOffset);
            if (sentChecksum != SettlementChecksum(packet))
            {
                scoreboardState.settlementChecksumRejected++;
                LogBoth("Settlement refused: record checksum mismatch (sent=" + sentChecksum
                    + " computed=" + SettlementChecksum(packet) + ")");
                return;
            }
            uint revision = BitConverter.ToUInt32(packet, 8);
            float duration = BitConverter.ToSingle(packet, SettlementDurationOffset);
            if (!IsFinite(duration) || (duration < 0f && duration != -1f)) return;
            byte preset = packet[SettlementDifficultyPresetOffset];
            byte modes = packet[SettlementDifficultyModesOffset];
            const byte challenges = DifficultySettlementFormat.ModeBitChallengeStandard
                | DifficultySettlementFormat.ModeBitChallengeDouble;
            if (preset > (byte)DifficultyPresetId.Custom || (modes & ~31) != 0
                || (modes & challenges) == challenges || packet[90] != 0 || packet[91] != 0) return;
            if (revision == 0) return;
            if (settlementDisplay.HasPacket)
            {
                // 同一版重传：原样回 ACK。**版本前进**则是计划 14.3.5 的显式补正——收下新版，
                // 旧版作废（表头坐标、校验和、逐槽数字整张换掉），再回 ACK。
                uint previous = settlementRevision;
                int delta = settlementDisplay.IncomingRevisionDelta(revision, previous);
                if (delta < 0) return;
                if (delta == 0)
                {
                    SendSettlementAck();
                    return;
                }
            }
            System.Collections.Generic.Dictionary<int, PlayerRunStats> incoming = new System.Collections.Generic.Dictionary<int, PlayerRunStats>();
            System.Collections.Generic.Dictionary<int, Guid> identities = new System.Collections.Generic.Dictionary<int, Guid>();
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = SettlementHeaderSize + i * SettlementRecordSize;
                int slot = packet[offset];
                PlayerRunStats stats = ReadRunStatsRecord(packet, offset, true);
                if (slot > MaxPeers || stats == null || incoming.ContainsKey(slot)) return;
                if (!ApplySettlementEquipment(ReadParticipantId(packet, SettlementIdOffset), revision, slot, stats)) return;
                incoming[slot] = stats;
                identities[slot] = ReadParticipantId(packet, offset + SettlementIdentityOffset);
            }
            if (!EtgMultiplayer.SettlementScoreboard.HasCompleteRoster(incoming.Count)) return;
            if (settlementDisplay.HasPacket)
            {
                scoreboardState.settlementCorrectionsApplied++;
                LogBoth("Settlement correction applied: revision " + settlementRevision + " -> " + revision
                    + " (superseded the frozen table)");
            }
            settlementStats.Clear();
            settlementIdentities.Clear();
            foreach (System.Collections.Generic.KeyValuePair<int, PlayerRunStats> pair in incoming)
            {
                settlementStats[pair.Key] = pair.Value;
                settlementIdentities[pair.Key] = identities[pair.Key];
                runStats[pair.Key] = CloneRunStats(pair.Value);
            }
            settlementRevision = revision;
            settlementChecksum = sentChecksum;
            settlementReason = packet[7];
            settlementConnectedMask = packet[12];
            // R12（计划 14.3.3）：这一份冻结表的坐标（哪一拍冻结、算到哪、谁在场是第几版、
            // 哪一个结算实例、哪条分支、完整性如何）逐字收下来——四端必须读到同一份。
            settlementFreezeTick = BitConverter.ToUInt32(packet, SettlementFreezeTickOffset);
            settlementCommitCut = BitConverter.ToInt64(packet, SettlementCommitCutOffset);
            settlementBossesKilled = BitConverter.ToInt64(packet, SettlementBossesOffset);
            settlementDurationSeconds = duration;
            FrozenDifficultyPresetId = preset;
            FrozenDifficultyModesMask = modes;
            settlementMembershipRevision = BitConverter.ToUInt32(packet, SettlementMembershipOffset);
            settlementId = ReadParticipantId(packet, SettlementIdOffset);
            settlementBranch = ReadParticipantId(packet, SettlementBranchOffset);
            settlementIntegrity = packet[SettlementIntegrityOffset];
            settlementIncompleteBacklog = BitConverter.ToUInt32(packet, SettlementBacklogOffset);
            settlementUnconfirmedSlots = packet[SettlementUnconfirmedOffset];
            settlementMissingSlots = packet[SettlementMissingOffset];
            settlementDisplay.CacheFinalPacket(packet);
            scoreboardState.remoteRoomLedgerRevision = -1; // 不同局可能复用同一版号；只在真正接纳新表后失效。
            SendSettlementAck();
            if (settlementReason == 2) ReceiveHostVictoryOutcome();
            else ApplyReceivedSettlement();
            LogBoth("Final settlement received id=" + settlementId.ToString("N") + " revision="
                + revision + " freezeTick=" + settlementFreezeTick + " commitCut="
                + settlementCommitCut + " membership=" + settlementMembershipRevision
                + " integrity=" + settlementIntegrity);
        }

        private void ApplyReceivedSettlement()
        {
            settlementDisplay.CommitFinalRows();
            if (settlementReason == 1) RequestCoopGameOver();
            else if (settlementReason == 3) ApplyClientCoopPastDuelSettlement();
            if (personalPauseActive) { EndPersonalBook(); HandoffPersonalPause(); }
            settlementDisplay.RefreshPageVisibility();
            coopRecoveryInteraction.CloseNetworkPanel();
            RecordLocalSettlementDeath();
        }

        private void RecordLocalSettlementDeath()
        {
            if (scoreboardState.settlementDeathRecorded || settlementReason != 1) return;
            if (GameManager.Instance.CurrentLevelOverrideState != GameManager.LevelOverrideState.NONE) return;
            int slot = IsClient ? mySlot : 0;
            if ((settlementConnectedMask & (1 << slot)) == 0
                || settlementStats[slot].participantId != participantId) return;
            GameStatsManager.Instance.RegisterStatChange(TrackedStats.NUMBER_DEATHS, 1f);
            scoreboardState.settlementDeathRecorded = true;
        }

        private void SendSettlementAck()
        {
            // 结算 ACK 现在按"这一次结算"认账，所以比别的包宽：`BuildPacket` 只给 24 字节，
            // 这里显式建一个够长的包再把前缀拷进去（与 `BuildSlotAssignment` 同一个做法）。
            byte[] ack = new byte[SettlementAckSize];
            Array.Copy(BuildPacket(MsgSettlementAck, mySlot, Vector3.zero), ack, PacketSize);
            // [7] 是协议号（网关按它判版本）：`BuildPacket` 的第 5 个参数才是 [7]，这里显式写，
            // 免得又出现"网关要它、发送端没写"的静默丢包（§11.89 刚在快照上踩过一次）。
            ack[7] = ProtocolRevision;
            WriteSettlementValue(ack, 8, settlementRevision);
            // ACK 带回这一端**自己算出来的**校验和：主机据此判"它手里的冻结表和我的一样"。
            WriteSettlementValue(ack, 12, settlementChecksum);
            // R12（计划 14.3.3）：ACK 是"某参与者确认**这一个**结算实例"，所以还要回带
            // settlementId/branch/cut——不然一条迟到的旧 ACK 会被算成对新结算的确认。
            WriteSettlementValue(ack, SettlementAckCutOffset, settlementCommitCut);
            Array.Copy(settlementId.ToByteArray(), 0, ack, SettlementAckIdOffset, 16);
            Array.Copy(settlementBranch.ToByteArray(), 0, ack, SettlementAckBranchOffset, 16);
            SendRunPacket(ack, manualPeer);
        }

        private void MaybePublishSettlementCorrection()
        {
            if (!settlementFinalized || settlementIncompleteBacklog <= 0) return;
            long cut = appliedHitOrdinal;
            if (!settlementDisplay.CorrectionAdvances(scoreboardState.settlementCorrectionPublished, cut, scoreboardState.settlementCorrectionCut)) return;
            // 只在**这一批已接纳的事务真的落地完了**之后补正一次。第一次实跑是每落地一批就补一次
            // （实测 `20260918-111926-061`：同一秒里发了六张表 revision 455 -> 456 -> 456 …），
            // 而"还有多少没落地"要在整批走完之后才归零——于是发出去的表自己还带着旧的
            // `settlementIncompleteBacklog`，六张表互相打架，接收端只能看到最后一张的一部分。
            if (!settlementDisplay.CorrectionReady(deferredHostHitCount)) return;
            long landed = settlementIncompleteBacklog;
            // 顺序很关键：**先**把"这些 ACK 说的是旧表"这件事作废，再让本拍的重发把它送出去。
            // `settlementAcknowledged` 在发布那一刻是满的（实测 `20260918-121101-181`：
            // `peers=3 acked=3`），不清就等于"四个端都确认过了"，补正表永远发不出去。
            scoreboardState.settlementAcknowledged.Clear();
            scoreboardState.settlementCorrectionResendUntil = Time.unscaledTime + 3f;
            scoreboardState.settlementCorrectionPublished = true;
            scoreboardState.settlementCorrectionCut = cut;
            scoreboardState.settlementCorrectionsSent++;
            scoreboardState.settlementCorrectionEvents += landed;
            LogBoth("Settlement correction: accepted transactions landed after the freeze - republishing"
                + " revision " + settlementRevision + " (landed=" + landed + " cut=" + cut
                + " peers=" + peers.Count + " acked=" + scoreboardState.settlementAcknowledged.Count + ")");
            RepublishSettlement();
        }

        // 重新冻一张表：完整走一遍冻结（表头坐标、校验和、房间账），然后当成新 revision 广播。
        private void RepublishSettlement()
        {
            settlementIncompleteBacklog = 0;
            settlementIntegrity = SettlementIntegrityNow(out settlementIncompleteBacklog);
            if ((settlementIntegrity & SettlementIntegrityUnconfirmedEnds) != 0) scoreboardState.settlementUnconfirmedFreezes++;
            settlementStats.Clear();
            settlementIdentities.Clear();
            settlementConnectedMask = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                byte[] row = new byte[StatsRecordSize];
                WriteRunStatsRecord(row, 0, slot, GetRunStats(slot));
                PlayerRunStats frozen = ReadRunStatsRecord(row, 0);
                if (frozen != null) ApplyCardItemsText(frozen, GetRunStats(slot).cardItemsText);
                if (frozen != null) frozen.slot = slot;
                settlementStats[slot] = frozen;
                settlementIdentities[slot] = ParticipantForSlot(slot);
                if (CoopSlotConnected(slot)) settlementConnectedMask |= (byte)(1 << slot);
            }
            FreezeRoomLedger();
            settlementBossesKilled = bossesKilled;
            // 补正必须是**版本前进**：沿用 `statsRevision + 1` 会在几次补正之间算出同一个数
            // （六张表同一个 revision），接收端的"新版本"判定就失效了。这里显式 +1。
            uint next = settlementRevision + 1u;
            if (next == 0u || next <= settlementRevision) next = settlementRevision + 1u;
            settlementRevision = next;
            settlementId = Guid.NewGuid();
            settlementFreezeTick = sessionTick;
            settlementCommitCut = appliedHitOrdinal;
            scoreboardState.settlementAcknowledged.Clear();
            // 补正表在 3 秒里每一拍重发一次，让丢包也能补上（表本身是幂等的：同一 revision 再来
            // 一次只会回一个 ACK）。
            scoreboardState.settlementCorrectionResendUntil = Time.unscaledTime + 3f;
            byte[] frozenPacket = BuildSettlementPacket();
            settlementDisplay.CacheFinalPacket(frozenPacket);
            settlementChecksum = SettlementChecksum(frozenPacket);
            scoreboardState.settlementAckMismatch = 0;
        }

        private void HandleSettlementAck(byte[] packet, PeerHandle source)
        {
            Peer peer;
            if (!settlementFinalized || BitConverter.ToUInt32(packet, 8) != settlementRevision) return;
            uint peerChecksum = BitConverter.ToUInt32(packet, 12);
            if (peerChecksum != settlementChecksum)
            {
                scoreboardState.settlementAckMismatch++;
                LogBoth("Settlement ACK checksum differs: peer=" + peerChecksum
                    + " mine=" + settlementChecksum);
                return;
            }
            // 校验和一样还不够：ACK 必须是在说**这一次**结算（同一个实例、同一条分支、
            // 同一个切口）。对不上的 ACK 一律不记成确认。
            Guid ackId = ReadParticipantId(packet, SettlementAckIdOffset);
            Guid ackBranch = ReadParticipantId(packet, SettlementAckBranchOffset);
            long ackCut = BitConverter.ToInt64(packet, SettlementAckCutOffset);
            if (ackId != settlementId || ackBranch != settlementBranch || ackCut != settlementCommitCut)
            {
                scoreboardState.settlementAckIdMismatch++;
                LogBoth("Settlement ACK names another settlement: id=" + ackId.ToString("N")
                    + " branch=" + ackBranch.ToString("N") + " cut=" + ackCut + " mine="
                    + settlementCommitCut);
                return;
            }
            if (peers.TryGetValue(source, out peer)) settlementDisplay.RememberAck(scoreboardState.settlementAcknowledged, peer.participantId);
        }

        // 逐端位掩码 → "P3、P4"：说得出"是谁没确认"，而不是只给一个数字（§11.94 实测里客户端
        // 只能读到那一位"不完整"，连数量都看不到）。空掩码就明说"无"。
        private static string SettlementSlotMaskText(byte mask)
        {
            string text = "";
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if ((mask & (1 << slot)) == 0) continue;
                if (text.Length > 0) text += MenuText(", ", "、");
                text += "P" + (slot + 1);
            }
            return text.Length > 0 ? text : MenuText("None", "无");
        }

        // 人读的那一句：完整 / 不完整（哪一类、多大的积压）。0、unknown、未完整数据要**分开**
        // 显示（计划 14.4），所以这里既不把它写成 0，也不把它折成一个布尔。
        private string SettlementIntegrityText(long backlog)
        {
            if (settlementIntegrity == SettlementIntegrityDrained) return MenuText("Complete", "完整");
            string text = MenuText("Incomplete", "不完整");
            if ((settlementIntegrity & SettlementIntegrityBacklogHeld) != 0)
                text += MenuText(" (pending ops ", "（未落地事务 ") + backlog + MenuText(")", "）");
            if ((settlementIntegrity & SettlementIntegrityMissingEnd) != 0)
                text += MenuText(" (missing slots: ", "（缺端：") + SettlementSlotMaskText(settlementMissingSlots) + MenuText(")", "）");
            if ((settlementIntegrity & SettlementIntegrityUnconfirmedEnds) != 0)
                text += MenuText(" (unconfirmed final state: ", "（未确认最终状态：") + SettlementSlotMaskText(settlementUnconfirmedSlots) + MenuText(")", "）");
            return text;
        }

        private void FreezeLocalRunControls()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.PrimaryPlayer == null) return;
            PlayerController player = gm.PrimaryPlayer;
            if (player.healthHaver == null || player.specRigidbody == null) return;
            ProtectCoopPlayer(player);
            player.SetInputOverride(CoopResultsInput);
            player.healthHaver.PreventAllDamage = true;
            player.specRigidbody.Velocity = Vector2.zero;
            if (player.CurrentGun != null) player.CurrentGun.CeaseAttack(false);
        }

        private void TickSettlement(float dt)
        {
            if (!sessionStarted) return;
            TickTerminalCoordination();
            if (scoreboardState.runStartUnscaled < 0f) scoreboardState.runStartUnscaled = Time.unscaledTime;
            // 视图（冻结账、参与度、逐槽位卡片数据）**在 tick 里建**，与"面板显不显示"解耦。
            // 之前它只长在绘制路径上：自绘面板一停用，主机这边 `settlementVisible=false`，
            // 视图再也不构建，`CheckRoomLedger` 读到空视图直接 NRE
            // （实测 `r1-20260918-200851-854`：A 端 `builds 0->0` + `scenario exception`）。
            // 这些是事实数据，不是显示内容，所以它们的生命周期不该跟着一张 UI 走。
            if (settlementPending || settlementFinalized)
            {
                SettlementEnsureView();
                // 在 Update 阶段预热 tk2d 离屏图标，避免 Camera.Render 发生在 OnGUI 的 IMGUI
                // 批处理中；卡片绘制阶段只读取已经完成的 RenderTexture。
                PrepareSettlementItemIcons();
            }
            // The native result book owns movement and input once it is open.
            // Do not add a second input override on top of it.
            if (settlementFinalized && LocalVitalsReady() && !nativeDeathPageOwnsSettlement)
                FreezeLocalRunControls();
            if (IsClient)
            {
                if ((!settlementPending && terminalSettlementPhase == 0) || settlementFinalized || settlementDisplay.HasPacket
                    || !LocalVitalsReady()
                    || pendingEnemyHits.Count != 0 || pendingProjectileContacts.Count != 0) return;
                scoreboardState.finalReadySendTimer -= dt;
                if (scoreboardState.finalReadySendTimer <= 0f)
                {
                    scoreboardState.finalReadySendTimer = 0.15f;
                    SendRunPacket(BuildFinalStatsReady(), manualPeer);
                }
                return;
            }
            if (!hosting) return;
            if (settlementFinalized)
            {
                // R11（计划 14.3.5）：**冻结后的补正只能走显式的新 revision**。冻结表本身永不改写
                // （它的 checksum 就是四端对账的凭据）；如果冻结之后还有东西真的落地了，就再冻一次、
                // revision 前进一格、重新校验和、重新广播——接收端按"版本前进"收下新版，旧版作废。
                MaybePublishSettlementCorrection();
                scoreboardState.settlementSendTimer -= dt;
                if (scoreboardState.settlementSendTimer > 0f) return;
                scoreboardState.settlementSendTimer = 0.35f;
                System.Collections.Generic.List<byte[]> settlementPackets = null;
                // 补正之后要把**新表**送到每一端：`settlementAcknowledged` 记的是"这一端回过 ACK"，
                // 但它回的是**旧表**的 ACK——所以补正时这张集合必须清掉（`RepublishSettlement` 里做了），
                // 否则补正表只会发给"还没回过 ACK"的人，四个端手里永远停在被作废的那一版
                // （实测 `20260918-115927-485`：主机 revision 463 -> 464，三个客户端全是 463、
                // `corrections=0`）。同时补正表要在窗口内**重发几次**，不然丢一包就没有第二张。
                foreach (Peer peer in peers.Values)
                {
                    if (peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout) continue;
                    // 补正之后的 3 秒里**每一拍都重发**（丢一包也有第二张），之后回到"只发给没 ACK 的"。
                    bool resend = scoreboardState.settlementCorrectionResendUntil > Time.unscaledTime;
                    if (resend || !scoreboardState.settlementAcknowledged.Contains(peer.participantId))
                    {
                        if (settlementPackets == null)
                        {
                            settlementPackets = new System.Collections.Generic.List<byte[]>();
                            SendSettlementWithEquipment(settlementPackets.Add);
                        }
                        foreach (byte[] packet in settlementPackets) SendRunPacket(packet, peer.handle);
                        if (hostVictoryOutcomePackets != null)
                            foreach (byte[] outcome in hostVictoryOutcomePackets) SendWorldPacket(outcome, peer.handle);
                        if (resend) scoreboardState.settlementCorrectionResends++;
                    }
                }
                return;
            }
            // gameOverRequested：本端已判定全灭并进入多人结算（按状态或死亡边沿），即使花名册里
            // 某一位的倒地记账还没落地，也必须开始结算，否则客户端永远等不到结算表。
            if (!settlementPending && !CoopPastDuelActive() && (RosterAllDead() || gameOverRequested))
            {
                if (hostFloorLoading || teamCloneSlot != 0 || TryBeginHeroSacrifice()
                    || TryBeginTeamClone() || TryBeginGunSoulReset()) return;
                BeginSettlement(1);
            }
            if (!settlementPending) return;
            if (scoreboardState.settlementDrainStarted >= 0f
                && Time.unscaledTime - scoreboardState.settlementDrainStarted >= SettlementClosingSeconds)
            {
                FreezeSettlement();
                return;
            }
            // R12（计划 14.3.4）：冻结前先给**已接纳**的因果事件一个有限期限落地（命中请求的
            // 延后队列、还没收到确认的那些）。期限之内要等；期限到了就冻结，并把"这份表关于
            // 这些事是不完整的"标在表头上——不当成零，也不无限等。
            if (scoreboardState.closingStatsRevision != statsRevision)
            {
                scoreboardState.closingStatsRevision = statsRevision;
                scoreboardState.closingStableSince = -1f;
                return;
            }
            bool drained = SettlementPendingBacklog() == 0;
            bool drainExpired = scoreboardState.settlementDrainStarted >= 0f
                && Time.unscaledTime - scoreboardState.settlementDrainStarted >= SettlementDrainSeconds;
            if (!FinalReportsReady() || (!drained && !drainExpired))
            {
                scoreboardState.closingStableSince = -1f;
                return;
            }
            if (scoreboardState.closingStableSince < 0f) scoreboardState.closingStableSince = Time.unscaledTime;
            if (Time.unscaledTime - scoreboardState.closingStableSince >= 0.5f) FreezeSettlement();
        }

        private void HideSettlement()
        {
            settlementDisplay.Hide();
        }

        private void ToggleNetworkUi()
        {
            // 原生死亡页接管后，结算层是单向交棒；按键不能把自绘结算重新打开叠在原生页上。
            if (nativeDeathPageOwnsSettlement)
            {
                settlementDisplay.Hide();
                return;
            }
            // 结算一冻结，这张表就是这一局的最终结果页：面板键既不能把它关掉（结果页消失），
            // 也不能再叠一层回来。实测 `20260919-051315-498`：夹具按一次面板键就把
            // `settlementVisible` 翻成 false（`settlement visible off paused=True
            // finalized=True frame=6118`），同一段 30 行之后的判据（自绘结算必须可见、
            // 且是唯一的结果界面）随即失败——同一段里两句互相矛盾的断言就是这么被拉开的。
            if (settlementFinalized) return;
            if (settlementPending) settlementDisplay.TogglePendingPage();
            else
            {
                coopRecoveryInteraction.ToggleNetworkPanel();

                LogBoth("network panel " + (panelOpen ? "opened" : "closed"));
            }
        }

        private void ResetSettlement()
        {
            ResetTerminalCoordination();
            ClearSettlementIconCache();
            settlementDisplay.ResetDisplayFlags();
            scoreboardState.settlementDeathRecorded = false;
            // 新一局重新允许显示（这一局是否交棒给原生页由全灭那一刻决定）。
            settlementDisplay.ReleaseNativePage();
            scoreboardState.settlementPortraits.Clear();
            settlementReason = settlementConnectedMask = 0;
            settlementRevision = scoreboardState.closingStatsRevision = 0;
            settlementId = settlementBranch = Guid.Empty;
            settlementFreezeTick = settlementMembershipRevision = 0;
            settlementCommitCut = settlementIncompleteBacklog = 0;
            settlementBossesKilled = 0;
            settlementDurationSeconds = -1f;
            FrozenDifficultyPresetId = 0;
            FrozenDifficultyModesMask = 0;
            settlementIntegrity = 0;
            settlementMissingSlots = settlementUnconfirmedSlots = 0;
            scoreboardState.settlementDrainStarted = -1f;
            scoreboardState.closingStableSince = -1f;
            scoreboardState.settlementSendTimer = scoreboardState.finalReadySendTimer = 0f;
            settlementDisplay.ForgetFinalPacket();
            settlementStats.Clear();
            settlementIdentities.Clear();
            finalReadyVitals.Clear();
            scoreboardState.settlementAcknowledged.Clear();
            scoreboardState.runStartUnscaled = -1f;
            settlementViewCache.Invalidate();
            settlementTab = 0;
            settlementSort = 0;
            settlementSortDescending = false;
            settlementSelectedSlot = -1;
        }

        // ---- R12（计划 14.4）view-model 的构建与输入摘要 ----

        private SettlementViewKeyCache.Key SettlementViewInputs()
        {
            string damageText = settlementViewKeys.FormatDamage(worldUnknownDamage);
            return new SettlementViewKeyCache.Key {
                finalized = settlementFinalized, revision = settlementRevision, checksum = settlementChecksum,
                tab = settlementTab, sort = settlementSort, descending = settlementSortDescending,
                selectedSlot = settlementSelectedSlot, widthBucket = SettlementWidthBucket(),
                integrity = settlementIntegrity, backlog = settlementIncompleteBacklog,
                participants = participantHistory.Count, damageF1 = damageText, roomEvents = roomLedgerEvents,
                bosses = settlementFinalized ? settlementBossesKilled : bossesKilled,
                cardUpdates = statsCardRefreshUpdates,
                name0 = DisplayName(0), name1 = DisplayName(1),
                name2 = DisplayName(2), name3 = DisplayName(3)
            };
        }

        // 窄窗口（计划 14.4）：宽度不够就改两行记录，不把字压小。
        private int SettlementWidthBucket()
        {
            return Screen.width < 900 ? 1 : 0;
        }

        private void SettlementEnsureView()
        {
            settlementViewCache.Ensure(this);
        }

        private string SettlementShortName(string name)
        {
            // 一条名字最多 24 个 UTF-8 字节（8 个汉字），但表格列更窄：显示用 6 个字符，
            // 完整名字走 tooltip（计划 14.4 的"中文长名截断并保留完整 tooltip"）。
            if (string.IsNullOrEmpty(name)) return "";
            if (name.Length <= 6) return name;
            int length = 6;
            if (char.IsHighSurrogate(name[length - 1]) && char.IsLowSurrogate(name[length])) length--;
            return name.Substring(0, length) + "…";
        }

        // 计划 14.3.7 的"参战时长"：权威端按参与者累计的在场秒数（见 `AccumulateParticipation`），
        // 接收端只显示收到的那个数。0 与"未知"分开——没有这条记录、或者记录里根本没有这一项数据时
        // 显示"未知"，真的打了 0 秒才是 0。
        private static string SettlementParticipationText(PlayerRunStats stats)
        {
            if (stats == null || stats.participation <= 0f) return MenuText("Unknown", "未知");
            return Mathf.FloorToInt(stats.participation).ToString(System.Globalization.CultureInfo.InvariantCulture) + "s";
        }

        private SettlementViewModel SettlementBuildView(SettlementViewKeyCache.Key inputs)
        {
            SettlementViewModel view = new SettlementViewModel();
            view.inputs = inputs;
            view.tab = settlementTab;
            view.sort = settlementSort;
            view.descending = settlementSortDescending;
            view.selectedSlot = settlementSelectedSlot;
            view.twoRow = SettlementWidthBucket() == 1;
            System.Collections.Generic.Dictionary<int, PlayerRunStats> table = settlementFinalized ? settlementStats : runStats;
            double total = 0d;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerRunStats counted;
                if (!table.TryGetValue(slot, out counted) || counted == null) continue;
                total += counted.damageDealt;
            }
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                SettlementViewRow row = new SettlementViewRow();
                row.slot = slot;
                string name = DisplayName(slot);
                row.tooltip = name;
                row.label = SettlementShortName(name);
                row.present = CoopSlotConnected(slot) || (settlementConnectedMask & (1 << slot)) != 0;
                PlayerRunStats stats;
                if (!table.TryGetValue(slot, out stats)) stats = null;
                row.known = stats != null;
                if (stats != null)
                {
                    row.damageValue = stats.damageDealt;
                    row.damage = SettlementNumber(stats.damageDealt);
                    // 占比：总量为 0 时不是 0.0% 而是"未知"（0/未知分开显示）。
                    row.share = total > 0.0001d
                        ? (stats.damageDealt / total * 100d).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%"
                        : MenuText("Unknown", "未知");
                    row.kills = stats.kills.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    row.deaths = stats.deaths.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    row.revives = stats.revives.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    row.taken = SettlementNumber(stats.damageTaken);
                }
                row.participation = SettlementParticipationText(stats);
                row.state = row.known ? (row.present ? MenuText("Online", "在线") : MenuText("Offline", "离线")) : MenuText("Absent", "未参战");
                BuildCardStats(row, stats, slot);
                view.rows.Add(row);
            }
            // 排序只在这里做一次，绘制不排序（计划 14.4 的"不在 OnGUI 每帧重建"）。
            view.rows.Sort(SettlementRowCompare);
            if (settlementSortDescending) view.rows.Reverse();
            float duration = RunDurationSeconds();
            long bossCount = settlementFinalized ? settlementBossesKilled : bossesKilled;
            view.titleLine = MenuText("Run Result  Team Damage ", "本局结果　团队总伤害 ") + SettlementNumber(total)
                + MenuText("  Combat Time ", "　战斗时长 ") + (duration < 0f ? MenuText("Unknown", "未知")
                    : duration.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "s")
                + MenuText("  Bosses ", "　首领 ") + bossCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            view.summaryDamage = SettlementNumber(total);
            view.summaryDuration = duration < 0f ? MenuText("Unknown", "未知") : FormatDuration(duration);
            view.summaryBosses = bossCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            view.scopeLine = MenuText("Participants ", "历史参与者 ") + participantHistory.Count
                + MenuText("  Unattributed ", " 人　未归属伤害 ")
                + SettlementNumber(worldUnknownDamage) + MenuText("  Scope: Run (", "　统计范围 本局（") + SettlementTabName(settlementTab)
                + MenuText(")  Integrity: ", "）　数据完整性 ") + (settlementPending
                    ? (SettlementPendingBacklog() > 0
                        ? MenuText("Syncing (pending ", "同步中（未落地 ") + SettlementPendingBacklog() + MenuText(")", "）")
                        : MenuText("Syncing", "同步中"))
                    : SettlementIntegrityText(settlementIncompleteBacklog));
            if (settlementSelectedSlot >= 0)
            {
                SettlementViewRow selected = null;
                for (int i = 0; i < view.rows.Count; i++)
                    if (view.rows[i].slot == settlementSelectedSlot) selected = view.rows[i];
                // 明细行只说"这一行是谁"：逐项数值都在表格里（窄窗口也在第二行里），
                // 把同样的数字再抄一遍只会让这一行长得放不下（§11.95 的换行反例）。
                view.detailLine = selected == null
                    ? MenuText("Player Details: Participant not found", "个人明细：无此参与者")
                    : MenuText("Details  ", "个人明细　") + selected.tooltip
                        + MenuText(" (Slot ", "（槽 ") + selected.slot + MenuText(")  ", "）　") + selected.state
                        + MenuText("  Active ", "　参战时间 ") + selected.participation;
            }
            else view.detailLine = "";
            // 联机页：延迟与链路质量**单独**展示，不参与任何能力排序（计划 14.4）。
            view.networkLines.Add(MenuText("Receive p95 ", "接收 p95 ") + PerfQuantile(perfReceiveHistogram, PerfReceiveBucketMs,
                perfReceiveSamples, 0.95).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + MenuText("ms  Max ", "ms　最大 ") + perfReceiveMaxMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + MenuText("ms  Pending Hits ", "ms　待落地命中 ") + deferredHostHitCount);
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == (IsClient ? mySlot : 0))
                {
                    view.networkLines.Add(MenuText("Slot ", "槽 ") + slot + MenuText(" Local  State ", " 本端　状态 ") + link
                        + MenuText("  Last Rx ", "　最后收包 ") + sinceLastRx.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s"
                        + MenuText("  Pending Hits ", "　待确认命中 ") + pendingEnemyHits.Count);
                    continue;
                }
                Peer peer = null;
                if (IsClient) remotePlayers.TryGetValue(slot, out peer);
                else
                {
                    foreach (Peer candidate in peers.Values)
                        if (candidate.assignedSlot == slot) { peer = candidate; break; }
                }
                if (peer == null)
                {
                    view.networkLines.Add(MenuText("Slot ", "槽 ") + slot + MenuText("  Disconnected (seat reserved)", "　未连接（座位为参与者保留）"));
                    continue;
                }
                int queued = 0;
                HitHistory history;
                if (hitHistories.TryGetValue(peer, out history)) queued = history.queued.Count;
                view.networkLines.Add(MenuText("Slot ", "槽 ") + slot + MenuText("  Last Rx ", "　最后收包 ")
                    + (peer.lastRx >= PeerTimeout ? MenuText("Timeout", "超时")
                        : peer.lastRx.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s")
                    + MenuText("  Pending Hits ", "　待确认命中 ") + queued);
            }
            BuildRoomView(view, bossCount, duration);
            return view;
        }

        // R11（计划 14.4 的"首领/房间"两个页签）：按房间、按首领记账。数据来自权威端自己的房间账
        // （`roomLedger`，冻结之后读的是冻结快照），所以这两个页签与"总览"一样是**服务端事实**，
        // 不是每个端各算一份。首领页只说得出"哪一局杀了几个"——合成 MVP 是计划明确不做的。
        private void BuildRoomView(SettlementViewModel view, long bossCount, float duration)
        {
            // 客户端自己**不模拟**战斗，它的房间账是空的——所以这两个页签在客户端上必须由
            // **权威端发来的数字**重建（就是"总览"那几个累计值，按房间号归位）。只有权威端
            // （以及单机）才读本机自己的房间账。
            System.Collections.Generic.Dictionary<string, RoomLedgerEntry> table;
            System.Collections.Generic.List<string> order;
            if (TryRemoteRoomLedger(out table, out order)) { }
            else
            {
                table = settlementFinalized && frozenRoomLedger != null ? frozenRoomLedger : roomLedger;
                order = settlementFinalized && frozenRoomOrder != null ? frozenRoomOrder : roomLedgerOrder;
            }
            view.bossLine = MenuText("Bosses Defeated: ", "本局首领 ") + bossCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + MenuText("  Boss Rooms Recorded: ", " 个　首领房记录 ") + (table != null ? CountBossRooms(table) : 0)
                + MenuText("  Duration: ", " 个　战斗时长 ") + (duration < 0f ? MenuText("Unknown", "未知") : duration.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "s");
            if (bossCount == 0) view.bossLines.Add(MenuText("No bosses defeated this run (boss room logs still listed).", "本局没有首领被击杀（首领房记录仍单独列出）"));
            if (table == null || order == null || order.Count == 0)
            {
                // 空账和"未知"分开：这一局真的一个房间都没打过账，就说"本局还没有房间入账"。
                view.rooms.Add(new SettlementViewRoom { room = MenuText("(No rooms recorded yet)", "（本局还没有房间入账）"), damageText = "-" });
                return;
            }
            for (int i = 0; i < order.Count; i++)
            {
                RoomLedgerEntry entry;
                if (!table.TryGetValue(order[i], out entry) || entry == null) continue;
                SettlementViewRoom row = new SettlementViewRoom();
                row.room = entry.room;
                row.damage = entry.damage;
                row.damageText = SettlementNumber(entry.damage);
                row.kills = entry.kills;
                row.bosses = entry.bosses;
                view.rooms.Add(row);
                if (bossCount > 0 && row.bosses > 0)
                    view.bossLines.Add(row.room + MenuText("  Bosses ", "　首领 ") + row.bosses
                        + MenuText("  Room Damage ", "　该房间伤害 ") + row.damageText + MenuText("  Room Kills ", "　该房间击杀 ") + row.kills);
            }
        }

        private bool TryRemoteRoomLedger(out System.Collections.Generic.Dictionary<string, RoomLedgerEntry> table,
            out System.Collections.Generic.List<string> order)
        {
            table = null;
            order = null;
            if (!IsClient || !settlementFinalized) return false;
            RebuildRemoteRoomLedger();
            table = scoreboardState.remoteRoomLedger;
            order = scoreboardState.remoteRoomOrder;
            return scoreboardState.remoteRoomLedger.Count > 0;
        }

        private void RebuildRemoteRoomLedger()
        {
            if (scoreboardState.remoteRoomLedgerRevision == settlementRevision && scoreboardState.remoteRoomLedger.Count > 0) return;
            scoreboardState.remoteRoomLedger.Clear();
            scoreboardState.remoteRoomOrder.Clear();
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerRunStats stats;
                if (!settlementStats.TryGetValue(slot, out stats) || stats == null) continue;
                System.Collections.Generic.List<RoomLedgerShare> shares = stats.rooms;
                if (shares == null) continue;
                for (int i = 0; i < shares.Count; i++)
                {
                    RoomLedgerShare share = shares[i];
                    if (share == null || string.IsNullOrEmpty(share.room)) continue;
                    string key = share.wireRoom.Value.ToString("x16");
                    RoomLedgerEntry entry;
                    if (!scoreboardState.remoteRoomLedger.TryGetValue(key, out entry))
                    {
                        entry = new RoomLedgerEntry();
                        entry.room = share.room;
                        scoreboardState.remoteRoomLedger[key] = entry;
                        scoreboardState.remoteRoomOrder.Add(key);
                    }
                    entry.damage += share.damage;
                    entry.kills += share.kills;
                    entry.bosses += share.bosses;
                }
            }
            scoreboardState.remoteRoomLedgerRevision = settlementRevision;
        }

        // 每人本局的装备 id 列表（枪 + 被动 + 主动），按**身份**存在权威端：结算卡片要用真实图标，
        // 而客户端自己只有本机那一份。权威端在冻结时把每人的 id 列表记下来，随结算表一起走
        // （`SettlementCardSlots`），客户端按槽位取。
        private bool SettlementResourcesText(PlayerRunStats stats, SettlementViewRow row)
        {
            if (stats == null) return false;
            string text = stats.cardResources;
            if (string.IsNullOrEmpty(text)) return false;
            // 字段顺序与权威端写的一致：health|armor|keys|currency|blanks（"?" = 没有这一项）。
            string[] parts = text.Split('|');
            if (parts.Length < 5) return false;
            row.healthLine = parts[0] == "?" ? "" : parts[0];
            row.armorLine = parts[1] == "?" ? "" : parts[1];
            row.keysLine = parts[2] == "?" ? "" : parts[2];
            row.currencyLine = parts[3] == "?" ? "" : parts[3];
            row.blanksLine = parts[4] == "?" ? "" : parts[4];
            return row.healthLine.Length > 0 || row.armorLine.Length > 0 || row.keysLine.Length > 0
                || row.currencyLine.Length > 0 || row.blanksLine.Length > 0;
        }

        // 权威端每一拍把**真实装备与资源**写进各人的记录，随快照上线（计划 14.3.3）。
        // 数据源就是下面两个读取函数：本机玩家读他自己的 `PlayerController`（`LocalPlayerItems`），
        // 远端玩家读 checkpoint 屏障里那份（`CheckpointCardItems` → `RecoveryInventoryItems`），
        // 都是原生状态，不是影子。写成短字符串：id 列表用逗号分隔（沿用 `cardResources` 的
        // "空就留空"约定，字段之间用 `|`），变化了才让版本前进一次。
        // 之前这几个入口**没有任何调用者**，于是卡片上的装备网格与底栏永远是空的——
        // 实测 `20260918-135758-829`：`items=0`，四端同红。
        private void RefreshCardData()
        {
            cardRefreshDiag.Length = 0;
            if (!hosting || IsClient || !sessionStarted) return;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerRunStats stats;
                if (!runStats.TryGetValue(slot, out stats) || stats == null) continue;
                if (stats.participantId == Guid.Empty) continue;
                // **本机那一槽才由我们自己读**。远端槽位的装备是**它自己上报**的
                // （`MsgVitalsReport` 带的那一段），主机这边读不到——主机看远端是 ghost，
                // 不是一个真 `PlayerController`。早先每个槽位都去读，读不到就写成空串，
                // 把上报来的装备又抹掉了，卡片因此永远是空的。
                bool own = slot == (IsClient ? mySlot : 0);
                string items = own ? CardItemsText(CheckpointCardItems(slot))
                    : (stats.cardItemsText == null ? "" : stats.cardItemsText);
                string resources = own ? CheckpointCardResources(slot) : stats.cardResources;
                // 远端读取上报缓存，不再按本机原生玩家推断来源。
                if (cardRefreshDiag.Length > 0) cardRefreshDiag.Append(' ');
                cardRefreshDiag.Append(slot).Append(':')
                    .Append(items.Length == 0 ? "0" : items.Split(',').Length.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Append('/').Append(own ? CardItemsSourceOf(slot) : "report/cache");
                if (items == null) items = "";
                if (resources == null) resources = "";
                // `cardItems` 是 `readonly` 的列表（构造时就建好了），这里只清内容不清列表。
                bool changed = stats.cardItemsText != items || stats.cardResources != resources;
                if (!changed) continue;
                stats.cardResources = resources;
                ApplyCardItemsText(stats, items);
                stats.revision++;
                statsCardRefreshUpdates++;
            }
        }

        // 把一行的装备 id 串落进记录：`cardItemsText` 与 `cardItems` 必须一起更新，
        // 两处（权威端自己刷新、客户端上报）走同一个函数，免得两边解析规则不一样。
        private static void ApplyCardItemsText(PlayerRunStats stats, string items)
        {
            if (stats == null) return;
            if (items == null) items = "";
            if (stats.cardItemsText != items) stats.equipmentRevision++;
            stats.cardItemsText = items;
            stats.cardItems.Clear();
            if (items.Length == 0) return;
            string[] parts = items.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                int id;
                if (int.TryParse(parts[i], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out id)
                    && id > 0 && !stats.cardItems.Contains(id))
                    stats.cardItems.Add(id);
            }
        }

        private readonly System.Text.StringBuilder cardRefreshDiag = new System.Text.StringBuilder();

        // 这一槽的装备是从哪条来源读出来的（诊断用；与 `CheckpointCardItems` 的优先级一致）。
        private string CardItemsSourceOf(int slot)
        {
            try
            {
                System.Collections.Generic.List<int> local = LocalPlayerItems(slot);
                if (local != null && local.Count > 0) return "local";
                System.Collections.Generic.List<int> native = NativePlayerItems(slot);
                if (native != null && native.Count > 0) return "native";
                HostCheckpointBarrier barrier = hostCheckpointBarrier;
                if (barrier != null)
                {
                    CheckpointPlayer player;
                    if (barrier.players.TryGetValue(slot, out player) && player != null
                        && player.inventory != null) return "checkpoint";
                }
                return native == null ? "no-player" : "empty-bag";
            }
            catch (Exception) { return "error"; }
        }

        // 装备 id 列表写成一行："12,45,101"（空列表写空串，接收端据此留空而不是显示 0 件）。
        private static string CardItemsText(System.Collections.Generic.List<int> items)
        {
            if (items == null || items.Count == 0) return "";
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] <= 0) continue;
                if (text.Length > 0) text.Append(',');
                text.Append(items[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        private long statsCardRefreshUpdates;

        // 某个座位的装备 id 列表。三条来源，按"离真实状态最近"排：
        //   1. 本机玩家 → 他自己的 `PlayerController`；
        //   2. 联机玩家 → 场上那个真实的 `PlayerController`（四开里每个联机玩家都有一个，
        //      按角色身份匹配到本插件的槽位）；
        //   3. 兜底 → checkpoint 屏障里那一份（只在检查点传输期间有）。
        // 实测 `20260918-152827-493`：只有第 3 条时四个槽位里只有主机自己有装备
        // （`per=[0:4,1:0,2:0,3:0]`）——屏障在结算阶段早就清空了，远端的卡因此永远是空的。
        private System.Collections.Generic.List<int> CheckpointCardItems(int slot)
        {
            System.Collections.Generic.List<int> items = LocalPlayerItems(slot);
            if (items != null && items.Count > 0) return items;
            items = NativePlayerItems(slot);
            if (items != null && items.Count > 0) return items;
            HostCheckpointBarrier barrier = hostCheckpointBarrier;
            if (barrier != null)
            {
                CheckpointPlayer player;
                if (barrier.players.TryGetValue(slot, out player) && player != null
                    && player.inventory != null)
                    return RecoveryInventoryItems(player.inventory);
            }
            return items;
        }

        // 按槽位去场上找那个真实的 `PlayerController`。主机的 slot 0 是 `PrimaryPlayer`，
        // 远端按角色身份匹配（与结算页那份 `SlotOfPlayer` 同一个判据，不另造一套）。
        private System.Collections.Generic.List<int> NativePlayerItems(int slot)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return null;
            PlayerController player = null;
            try
            {
                PlayerController[] players = gm.AllPlayers;
                if (players == null) return null;
                int myOwn = IsClient ? mySlot : 0;
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerController candidate = players[i];
                    if (candidate == null) continue;
                    if (slot == myOwn && candidate.IsPrimaryPlayer) { player = candidate; break; }
                    byte identity = (byte)candidate.characterIdentity;
                    for (int probe = 0; probe <= MaxPeers; probe++)
                    {
                        if (probe != slot) continue;
                        Peer peer;
                        if (remotePlayers.TryGetValue(probe, out peer) && peer != null && peer.hasIdentity
                            && peer.charIdentity == identity && !candidate.IsPrimaryPlayer)
                            player = candidate;
                    }
                    if (player != null) break;
                }
            }
            catch (Exception) { return null; }
            if (player == null || player.inventory == null) return null;
            System.Collections.Generic.List<int> items = new System.Collections.Generic.List<int>();
            for (int i = 0; i < player.inventory.AllGuns.Count; i++)
            {
                Gun gun = player.inventory.AllGuns[i];
                if (gun == null || gun.PickupObjectId <= 0) continue;
                if (!items.Contains(gun.PickupObjectId)) items.Add(gun.PickupObjectId);
            }
            for (int i = 0; i < player.activeItems.Count; i++)
                if (player.activeItems[i] != null && player.activeItems[i].PickupObjectId > 0
                    && !items.Contains(player.activeItems[i].PickupObjectId))
                    items.Add(player.activeItems[i].PickupObjectId);
            for (int i = 0; i < player.passiveItems.Count; i++)
                if (player.passiveItems[i] != null && player.passiveItems[i].PickupObjectId > 0
                    && !items.Contains(player.passiveItems[i].PickupObjectId))
                    items.Add(player.passiveItems[i].PickupObjectId);
            return items;
        }

        private static System.Collections.Generic.List<int> RecoveryInventoryItems(RecoveryInventory inventory)
        {
            System.Collections.Generic.List<int> items = new System.Collections.Generic.List<int>();
            // `RecoveryEquipment` 包着一份 `PickupState`，pickup id 在那里（与 `NetPickup` 同一份定义）。
            for (int i = 0; i < inventory.guns.Count; i++)
                AddRecoveryItem(items, inventory.guns[i]);
            for (int i = 0; i < inventory.passives.Count; i++)
                AddRecoveryItem(items, inventory.passives[i]);
            for (int i = 0; i < inventory.actives.Count; i++)
                AddRecoveryItem(items, inventory.actives[i]);
            return items;
        }

        private static void AddRecoveryItem(System.Collections.Generic.List<int> items, RecoveryEquipment equipment)
        {
            if (equipment == null || equipment.state == null || equipment.state.pickupId <= 0) return;
            if (!items.Contains(equipment.state.pickupId)) items.Add(equipment.state.pickupId);
        }

        // 本机玩家（权威端自己那一张卡）的真实装备：直接读原生对象，不经过 checkpoint。
        private System.Collections.Generic.List<int> LocalPlayerItems(int slot)
        {
            // 本机玩家那一张卡：枪在 `inventory.AllGuns` 上，被动/主动在 `PlayerController` 上
            // （两个 System.Collections.Generic.List 是控制器自己的字段，不在 inventory 里）。
            if (slot != 0 && slot != (IsClient ? mySlot : 0)) return null;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            if (player == null || player.inventory == null) return null;
            System.Collections.Generic.List<int> items = new System.Collections.Generic.List<int>();
            for (int i = 0; i < player.inventory.AllGuns.Count; i++)
            {
                Gun gun = player.inventory.AllGuns[i];
                if (gun == null || gun.PickupObjectId <= 0) continue;
                if (!items.Contains(gun.PickupObjectId)) items.Add(gun.PickupObjectId);
            }
            for (int i = 0; i < player.passiveItems.Count; i++)
                if (player.passiveItems[i] != null && player.passiveItems[i].PickupObjectId > 0
                    && !items.Contains(player.passiveItems[i].PickupObjectId))
                    items.Add(player.passiveItems[i].PickupObjectId);
            for (int i = 0; i < player.activeItems.Count; i++)
                if (player.activeItems[i] != null && player.activeItems[i].PickupObjectId > 0
                    && !items.Contains(player.activeItems[i].PickupObjectId))
                    items.Add(player.activeItems[i].PickupObjectId);
            return items;
        }

        // 资源条：生命/护甲/钥匙/金币/Blank。没有那一项就写 "?"（接收端据此留空，不显示 0）。
        private string CheckpointCardResources(int slot)
        {
            PlayerVitals vitals = null;
            RecoveryInventory inventory = null;
            HostCheckpointBarrier barrier = hostCheckpointBarrier;
            if (barrier != null)
            {
                CheckpointPlayer player;
                if (barrier.players.TryGetValue(slot, out player) && player != null)
                {
                    vitals = player.vitals;
                    inventory = player.inventory;
                }
            }
            PlayerVitals local;
            if (vitals == null && playerVitals.TryGetValue(slot, out local)) vitals = local;
            return (vitals == null ? "?" : vitals.health.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture))
                + "|" + (inventory == null && vitals == null ? "?"
                    : (inventory != null ? inventory.armor.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                        : (vitals != null ? vitals.armor.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "?")))
                + "|" + (inventory == null ? "?" : inventory.keys.ToString(System.Globalization.CultureInfo.InvariantCulture))
                + "|" + (inventory == null ? "?" : inventory.currency.ToString(System.Globalization.CultureInfo.InvariantCulture))
                + "|" + (inventory == null ? "?" : inventory.blanks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        private static int CountBossRooms(System.Collections.Generic.Dictionary<string, RoomLedgerEntry> table)
        {
            int count = 0;
            foreach (System.Collections.Generic.KeyValuePair<string, RoomLedgerEntry> pair in table)
                if (pair.Value != null && pair.Value.bosses > 0) count++;
            return count;
        }

        // 卡片内容：六个统计格 + 名条徽章 + 道具图标 + 底部资源。
        //
        // 参考图里有的格子我们没有真实来源，处理方式（用户 2026-09-18 的答复）：
        //   * "对首领伤害" → 我们**有**：房间账里那个房间的首领击杀与伤害（§11.98），用本局
        //     首领房的房间份额求出来的首领伤害/首领击杀；
        //   * "梦魔 N"难度标签 → 没有难度数据，不编；改用**本局击杀数**当徽章（真实读数）；
        //   * 资源条（红/绿/蓝）→ 用权威端 checkpoint 里每人的**生命/护甲/钥匙/金币/Blank**，
        //     没有那一份数据时整条留空，不显示 0。
        private void BuildCardStats(SettlementViewRow row, PlayerRunStats stats, int slot)
        {
            row.statLabels.Clear();
            row.statValues.Clear();
            row.statNumbers.Clear();
            if (stats == null)
            {
                row.badge = "-";
                return;
            }
            // 徽章：本局击杀数（真实值；参考图的"梦魔 N"是难度标签，我们没有那个数据）。
            row.badge = MenuText("Kills ", "击杀 ") + stats.kills.ToString(System.Globalization.CultureInfo.InvariantCulture);
            // Boss damage is a landed-health subtotal, independent of the last hit.
            double bossDamage = 0d;
            int bossKills = 0;
            for (int i = 0; i < stats.rooms.Count; i++)
            {
                RoomLedgerShare share = stats.rooms[i];
                if (share == null) continue;
                bossDamage += share.bossDamage;
                bossKills += share.bosses;
            }
            row.bossDamage = bossDamage > 0d ? SettlementNumber(bossDamage) : "-";
            row.bossKills = bossKills.ToString(System.Globalization.CultureInfo.InvariantCulture);
            row.statLabels.Add(MenuText("Damage Dealt", "造成伤害"));
            row.statValues.Add(row.damage);
            row.statNumbers.Add(stats.damageDealt);
            row.statLabels.Add(MenuText("Damage Taken", "承受伤害"));
            row.statValues.Add(row.taken);
            row.statNumbers.Add(stats.damageTaken);
            row.statLabels.Add(MenuText("Boss Damage", "对首领伤害"));
            row.statValues.Add(row.bossDamage);
            row.statNumbers.Add(bossDamage > 0d ? bossDamage : double.NaN);
            row.statLabels.Add(MenuText("Kills", "击杀魔物"));
            row.statValues.Add(row.kills);
            row.statNumbers.Add(stats.kills);
            row.statLabels.Add(MenuText("Downs", "倒地次数"));
            row.statValues.Add(row.deaths);
            row.statNumbers.Add(stats.deaths);
            row.statLabels.Add(MenuText("Revives", "救援次数"));
            row.statValues.Add(row.revives);
            row.statNumbers.Add(stats.revives);
            // 道具图标：权威端 checkpoint 里那一个人的装备 id（枪/被动/主动），客户端拿它去
            // `PickupObjectDatabase` 取真实图标。
            for (int i = 0; i < stats.cardItems.Count; i++) row.items.Add(stats.cardItems[i]);
            row.hasResources = SettlementResourcesText(stats, row);
        }

        private int SettlementRowCompare(SettlementViewRow a, SettlementViewRow b)
        {
            int slotOrder = a.slot.CompareTo(b.slot);
            switch (settlementSort)
            {
                case 1: return a.damageValue.CompareTo(b.damageValue) != 0
                    ? a.damageValue.CompareTo(b.damageValue) : slotOrder;
                case 2: return NumericOr(a.kills).CompareTo(NumericOr(b.kills)) != 0
                    ? NumericOr(a.kills).CompareTo(NumericOr(b.kills)) : slotOrder;
                case 3: return NumericOr(a.taken).CompareTo(NumericOr(b.taken)) != 0
                    ? NumericOr(a.taken).CompareTo(NumericOr(b.taken)) : slotOrder;
                case 4: return NumericOr(a.deaths).CompareTo(NumericOr(b.deaths)) != 0
                    ? NumericOr(a.deaths).CompareTo(NumericOr(b.deaths)) : slotOrder;
                case 5: return NumericOr(a.revives).CompareTo(NumericOr(b.revives)) != 0
                    ? NumericOr(a.revives).CompareTo(NumericOr(b.revives)) : slotOrder;
                default: return slotOrder;
            }
        }

        private static double NumericOr(string text)
        {
            double value;
            return double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : -1d;
        }

        // ---- R12（计划 14.4）面板上的按键命令（夹具也走同一条路） ----

        private void SettlementCycleSort()
        {
            settlementSort = (settlementSort + 1) % SettlementSortCount;
            // 指标排序默认从大到小；回到"槽位顺序"时回到升序（计划 14.4 的"恢复 slot 顺序"）。
            settlementSortDescending = settlementSort != 0;
        }

        private void SettlementRestoreSlotOrder()
        {
            settlementSort = 0;
            settlementSortDescending = false;
        }

        private void SettlementCycleTab()
        {
            settlementTab = (settlementTab + 1) % 4;
        }

        private void SettlementSelectSlot(int delta)
        {
            SettlementEnsureView();
            settlementViewCache.SelectSlot(this, delta);
        }

        private static string SettlementNumber(double value)
        {
            return value < 100000d ? value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                : value.ToString("0.##e+0", System.Globalization.CultureInfo.InvariantCulture);
        }

        private long settlementCardsDrawn;
        private string settlementCardReport = "never";

        // 真实道具图标：`PickupObjectDatabase.GetById` 拿到的模板对象上带着原生 sprite
        // （`sprite.Collection`/`spriteId`），用 `SpriteCollection` 的材质与 UV 画一格。
        // 取不到就画一个空框——不拿别的东西冒充图标。
        // 一格图标要画的是**原生 sprite 的那一块**：图集整张画出来是别的东西，所以 UV 从
        // `tk2dSpriteDefinition.uvs` 里取（0..3 是四角），再用 `DrawTextureWithTexCoords` 裁。
        private sealed class SettlementIcon
        {
            public Texture texture;
            public RenderTexture renderedTexture;
            public Rect uv;
            public bool rotateClockwise;
            public float aspect = 1f;
        }

        private readonly System.Collections.Generic.Dictionary<int, SettlementIcon> settlementIcons = new System.Collections.Generic.Dictionary<int, SettlementIcon>();
        private readonly System.Collections.Generic.Dictionary<int, SettlementIcon> settlementRuntimeWeaponIcons =
            new System.Collections.Generic.Dictionary<int, SettlementIcon>();

        private static void DestroySettlementTexture(SettlementIcon icon)
        {
            if (icon == null || icon.renderedTexture == null) return;
            UnityEngine.Object.Destroy(icon.renderedTexture);
            icon.renderedTexture = null;
        }

        private void ClearSettlementIconCache()
        {
            ClearDropInfoIcon();
            foreach (SettlementIcon icon in settlementIcons.Values) DestroySettlementTexture(icon);
            foreach (SettlementIcon icon in settlementRuntimeWeaponIcons.Values)
                if (!settlementIcons.ContainsValue(icon)) DestroySettlementTexture(icon);
            settlementIcons.Clear();
            settlementRuntimeWeaponIcons.Clear();
            scoreboardState.settlementIconMissing.Clear();
            if (scoreboardState.settlementIconStage != null) UnityEngine.Object.Destroy(scoreboardState.settlementIconStage);
            if (scoreboardState.settlementIconCamera != null) UnityEngine.Object.Destroy(scoreboardState.settlementIconCamera.gameObject);
            if (scoreboardState.settlementIconDisplayMaterial != null)
                UnityEngine.Object.Destroy(scoreboardState.settlementIconDisplayMaterial);
            scoreboardState.settlementIconStage = null;
            scoreboardState.settlementIconCamera = null;
            scoreboardState.settlementIconDisplayMaterial = null;
        }

        private SettlementIcon ResolveRuntimeGunIcon(Gun gun)
        {
            if (gun == null) return null;
            try
            {
                tk2dBaseSprite sprite = gun.GetSprite();
                if (sprite == null || sprite.Collection == null) return null;
                int spriteId = gun.DefaultSpriteID;
                if (spriteId < 0 || spriteId >= sprite.Collection.spriteDefinitions.Length) return null;
                return ResolveCollectionIcon(sprite.Collection, spriteId);
            }
            catch (Exception) { return null; }
        }

        private bool EnsureSettlementIconRenderer()
        {
            try
            {
                if (scoreboardState.settlementIconCamera == null)
                {
                    GameObject cameraObject = new GameObject("EtgmSettlementIconCamera");
                    cameraObject.hideFlags = HideFlags.HideAndDontSave;
                    scoreboardState.settlementIconCamera = cameraObject.AddComponent<Camera>();
                    scoreboardState.settlementIconCamera.enabled = false;
                    scoreboardState.settlementIconCamera.orthographic = true;
                    scoreboardState.settlementIconCamera.clearFlags = CameraClearFlags.SolidColor;
                    scoreboardState.settlementIconCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                    scoreboardState.settlementIconCamera.cullingMask = 1 << 31;
                    scoreboardState.settlementIconCamera.useOcclusionCulling = false;
                    scoreboardState.settlementIconCamera.allowHDR = false;
                    scoreboardState.settlementIconCamera.allowMSAA = false;
                    cameraObject.transform.position = new Vector3(0f, 0f, -10f);
                    cameraObject.transform.rotation = Quaternion.identity;
                }
                if (scoreboardState.settlementIconStage == null)
                {
                    scoreboardState.settlementIconStage = new GameObject("EtgmSettlementIconSprite");
                    scoreboardState.settlementIconStage.hideFlags = HideFlags.HideAndDontSave;
                    scoreboardState.settlementIconStage.layer = 31;
                }
                return true;
            }
            catch (Exception e)
            {
                scoreboardState.settlementIconNativeRenderFailures++;
                LogBoth("Settlement native icon renderer setup failed: " + e.GetType().Name + " " + e.Message);
                return false;
            }
        }

        // 原版死亡页不是把 atlas UV 画进 GUI 矩形，而是创建 tk2dClippedSprite，让 tk2d 根据
        // definition.flipped 重排网格 UV。这里复用同一条网格生成路径，离屏渲染后再交给 IMGUI；
        // 因此 TPackerCW/Tk2d 旋转、trimmed bounds 和材质都由游戏自己的 renderer 处理。
        //
        // 武器对象的材质可能带着游戏运行时的弹药状态/角色染色（例如 `_Saturation=0` 或
        // 非白色 `_Color`）。这些状态适合角色手上的枪，却不适合结算页的静态图标；如果直接
        // 把它交给离屏相机，就会把本应是正常颜色的图标渲染成青绿色。只修改 stage 上的
        // renderer.material 实例，不触碰原始武器或图集的共享材质。
        private void NormalizeSettlementIconMaterial(MeshRenderer renderer)
        {
            if (renderer == null) return;
            try
            {
                // 先从 tk2d renderer 取出本 sprite 对应的真实 atlas 纹理，再换成只做
                // 透明采样的显示材质。tk2d 生成的 mesh/UV 仍然保留，因此不会回到错误的
                // 轴对齐 UV 裁剪；被替换的只是会继承角色染色和弹药状态的 shader。
                Material source = renderer.sharedMaterial;
                if (source == null) return;
                Shader cleanShader = Shader.Find("Sprites/Default");
                if (cleanShader != null)
                {
                    Material clean = new Material(cleanShader);
                    clean.name = "EtgmSettlementIconDisplay";
                    clean.mainTexture = source.mainTexture;
                    clean.color = Color.white;
                    if (scoreboardState.settlementIconDisplayMaterial != null)
                        UnityEngine.Object.Destroy(scoreboardState.settlementIconDisplayMaterial);
                    renderer.material = clean;
                    scoreboardState.settlementIconDisplayMaterial = clean;
                    scoreboardState.settlementIconMaterialNormalizations++;
                    return;
                }
                source = renderer.material;
                if (scoreboardState.settlementIconDisplayMaterial != null && scoreboardState.settlementIconDisplayMaterial != source)
                    UnityEngine.Object.Destroy(scoreboardState.settlementIconDisplayMaterial);
                scoreboardState.settlementIconDisplayMaterial = source;
                if (source.HasProperty("_Color")) source.SetColor("_Color", Color.white);
                if (source.HasProperty("_TintColor")) source.SetColor("_TintColor", Color.white);
                if (source.HasProperty("_Saturation")) source.SetFloat("_Saturation", 1f);
                if (source.HasProperty("_Desaturation")) source.SetFloat("_Desaturation", 0f);
                if (source.HasProperty("_EmissionColor")) source.SetColor("_EmissionColor", Color.black);
                if (source.HasProperty("_EmissiveColor")) source.SetColor("_EmissiveColor", Color.black);
                if (source.HasProperty("_EmissivePower")) source.SetFloat("_EmissivePower", 0f);
                scoreboardState.settlementIconMaterialNormalizations++;
            }
            catch (Exception e)
            {
                LogBoth("Settlement icon material normalization failed: "
                    + e.GetType().Name + " " + e.Message);
            }
        }

        private SettlementIcon RenderNativeSettlementIcon(tk2dSpriteCollectionData collection, int spriteId)
        {
            if (collection == null || collection.spriteDefinitions == null || spriteId < 0
                || spriteId >= collection.spriteDefinitions.Length) return null;
            RenderTexture target = null;
            SettlementIcon icon = null;
            try
            {
                if (!EnsureSettlementIconRenderer()) return null;
                tk2dClippedSprite sprite = scoreboardState.settlementIconStage.GetComponent<tk2dClippedSprite>();
                if (sprite == null)
                {
                    sprite = tk2dBaseSprite.AddComponent<tk2dClippedSprite>(scoreboardState.settlementIconStage,
                        collection, spriteId);
                }
                else
                {
                    sprite.SetSprite(collection, spriteId);
                    sprite.scale = Vector3.one;
                    sprite.Build();
                }
                scoreboardState.settlementIconStage.layer = 31;
                scoreboardState.settlementIconStage.transform.localScale = Vector3.one;
                scoreboardState.settlementIconStage.transform.localRotation = Quaternion.identity;
                sprite.color = Color.white;
                sprite.ignoresTiltworldDepth = true;
                MeshRenderer renderer = scoreboardState.settlementIconStage.GetComponent<MeshRenderer>();
                if (renderer == null) return null;
                renderer.enabled = true;
                NormalizeSettlementIconMaterial(renderer);

                Bounds untrimmed = sprite.GetUntrimmedBounds();
                float width = Mathf.Abs(untrimmed.size.x);
                float height = Mathf.Abs(untrimmed.size.y);
                if (width < 0.0001f || height < 0.0001f) return null;
                float aspect = width / height;
                int renderWidth = 128;
                int renderHeight = 128;
                if (aspect >= 1f)
                    renderHeight = Mathf.Max(1, Mathf.RoundToInt(renderWidth / aspect));
                else
                    renderWidth = Mathf.Max(1, Mathf.RoundToInt(renderHeight * aspect));

                target = new RenderTexture(renderWidth, renderHeight, 24,
                    RenderTextureFormat.ARGB32);
                target.filterMode = FilterMode.Point;
                target.wrapMode = TextureWrapMode.Clamp;
                target.Create();
                scoreboardState.settlementIconStage.transform.position = new Vector3(-untrimmed.center.x,
                    -untrimmed.center.y, 0f);
                scoreboardState.settlementIconCamera.aspect = renderWidth / (float)renderHeight;
                scoreboardState.settlementIconCamera.orthographicSize = height * 0.5f * 1.08f;
                scoreboardState.settlementIconCamera.targetTexture = target;
                scoreboardState.settlementIconCamera.Render();

                icon = new SettlementIcon();
                icon.texture = target;
                icon.renderedTexture = target;
                icon.uv = new Rect(0f, 0f, 1f, 1f);
                icon.aspect = aspect;
                icon.rotateClockwise = false;
                scoreboardState.settlementIconNativeRenders++;
                return icon;
            }
            catch (Exception e)
            {
                scoreboardState.settlementIconNativeRenderFailures++;
                LogBoth("Settlement native icon render failed: " + e.GetType().Name + " " + e.Message);
                return null;
            }
            finally
            {
                if (scoreboardState.settlementIconCamera != null) scoreboardState.settlementIconCamera.targetTexture = null;
                if (icon == null && target != null) UnityEngine.Object.Destroy(target);
            }
        }

        private SettlementIcon ResolveCollectionIconFallback(tk2dSpriteCollectionData collection, int spriteId)
        {
            if (collection == null || collection.spriteDefinitions == null || spriteId < 0
                || spriteId >= collection.spriteDefinitions.Length) return null;
            tk2dSpriteDefinition definition = collection.spriteDefinitions[spriteId];
            if (definition == null || definition.uvs == null || definition.uvs.Length < 4) return null;
            if (definition.flipped != tk2dSpriteDefinition.FlipMode.None) return null;
            Material material = definition.materialInst != null ? definition.materialInst : definition.material;
            if (material == null || material.mainTexture == null) return null;
            SettlementIcon icon = new SettlementIcon();
            icon.texture = material.mainTexture;
            Vector3 extents = definition.untrimmedBoundsDataExtents;
            if (Mathf.Abs(extents.y) > 0.0001f)
                icon.aspect = Mathf.Abs(extents.x / extents.y);
            float uMin = 1f, uMax = 0f, vMin = 1f, vMax = 0f;
            for (int i = 0; i < 4; i++)
            {
                uMin = Mathf.Min(uMin, definition.uvs[i].x);
                uMax = Mathf.Max(uMax, definition.uvs[i].x);
                vMin = Mathf.Min(vMin, definition.uvs[i].y);
                vMax = Mathf.Max(vMax, definition.uvs[i].y);
            }
            icon.uv = new Rect(uMin, vMin, Mathf.Max(0.0001f, uMax - uMin),
                Mathf.Max(0.0001f, vMax - vMin));
            icon.rotateClockwise = false;
            return icon;
        }

        private SettlementIcon ResolveCollectionIcon(tk2dSpriteCollectionData collection, int spriteId)
        {
            SettlementIcon native = RenderNativeSettlementIcon(collection, spriteId);
            return native != null ? native : ResolveCollectionIconFallback(collection, spriteId);
        }

        private void CaptureRuntimeWeaponIcons()
        {
            ClearSettlementIconCache();
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.AllPlayers == null) return;
                for (int i = 0; i < gm.AllPlayers.Length; i++)
                {
                    PlayerController player = gm.AllPlayers[i];
                    if (player == null || player.inventory == null) continue;
                    for (int j = 0; j < player.inventory.AllGuns.Count; j++)
                    {
                        Gun gun = player.inventory.AllGuns[j];
                        if (gun == null || gun.PickupObjectId <= 0) continue;
                        SettlementIcon icon = ResolveRuntimeGunIcon(gun);
                        if (icon != null)
                        {
                            SettlementIcon previous;
                            if (settlementRuntimeWeaponIcons.TryGetValue(gun.PickupObjectId, out previous))
                                DestroySettlementTexture(previous);
                            settlementRuntimeWeaponIcons[gun.PickupObjectId] = icon;
                        }
                    }
                }
                // 远端没有 PlayerController，但其 weapon footer/descriptor 已经携带了实际图集和
                // 当前 sprite id。复用远端渲染器使用的同一条资源解析路径，缓存四个槽位的枪图。
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    Peer peer = PeerForSlot(slot);
                    if (peer == null || peer.remoteGunId == NoRemoteGun) continue;
                    GunVisualResource resource = ResolveGunVisual(peer.remoteGunId);
                    RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
                    if (resource == null || resource.collection == null || descriptor == null
                        || descriptor.collectionHash != CollectionHash(resource.collection))
                    {
                        if (descriptor != null)
                            resource = ResolveGunVisualByHash(descriptor.collectionHash, descriptor.baseSpriteId);
                    }
                    if (resource == null || resource.collection == null) continue;
                    int remoteSpriteId = peer.remoteGunSprite;
                    if (remoteSpriteId < 0 || remoteSpriteId >= resource.collection.spriteDefinitions.Length)
                        remoteSpriteId = descriptor != null ? descriptor.baseSpriteId : resource.spriteId;
                    SettlementIcon icon = ResolveCollectionIcon(resource.collection, remoteSpriteId);
                    if (icon != null)
                    {
                        SettlementIcon previous;
                        if (settlementRuntimeWeaponIcons.TryGetValue(peer.remoteGunId, out previous))
                            DestroySettlementTexture(previous);
                        settlementRuntimeWeaponIcons[peer.remoteGunId] = icon;
                    }
                }
                LogBoth("Settlement runtime weapon icons captured: "
                    + settlementRuntimeWeaponIcons.Count);
            }
            catch (Exception e)
            {
                LogBoth("Settlement runtime weapon capture failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        private SettlementIcon ResolveLiveGunIcon(int pickupId)
        {
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm != null && gm.AllPlayers != null)
                {
                    for (int i = 0; i < gm.AllPlayers.Length; i++)
                    {
                        PlayerController player = gm.AllPlayers[i];
                        if (player == null || player.inventory == null) continue;
                        for (int j = 0; j < player.inventory.AllGuns.Count; j++)
                        {
                            Gun gun = player.inventory.AllGuns[j];
                            if (gun != null && gun.PickupObjectId == pickupId)
                            {
                                SettlementIcon live = ResolveRuntimeGunIcon(gun);
                                if (live != null) return live;
                            }
                        }
                    }
                }
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    Peer peer = PeerForSlot(slot);
                    if (peer == null || peer.remoteGunId != pickupId) continue;
                    RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
                    GunVisualResource resource = ResolveGunVisual((ushort)pickupId);
                    if (descriptor != null && (resource == null || resource.collection == null
                        || descriptor.collectionHash != CollectionHash(resource.collection)))
                        resource = ResolveGunVisualByHash(descriptor.collectionHash, descriptor.baseSpriteId);
                    if (resource == null || resource.collection == null) continue;
                    int spriteId = peer.remoteGunSprite;
                    if (spriteId < 0 || spriteId >= resource.collection.spriteDefinitions.Length)
                        spriteId = descriptor != null ? descriptor.baseSpriteId : resource.spriteId;
                    SettlementIcon remote = ResolveCollectionIcon(resource.collection, spriteId);
                    if (remote != null) return remote;
                }
            }
            catch (Exception) { }
            return null;
        }

        private SettlementIcon ResolvePickupIcon(int pickupId)
        {
            PickupObject source = PickupObjectDatabase.GetById(pickupId);
            if (source == null) return null;
            Gun sourceGun = source as Gun;
            if (sourceGun != null)
            {
                // 卡片里的枪只有 pickup id 时，优先从仍在场的真实 Gun 或远端 descriptor
                // 找 collection + 当前 sprite；数据库模板只作为最后的静态回退。
                SettlementIcon live = ResolveLiveGunIcon(pickupId);
                if (live != null) return live;
            }
            tk2dBaseSprite sprite = source.sprite;
            int spriteId = sprite == null ? -1 : sprite.spriteId;
            Gun gun = source as Gun;
            if (gun != null)
            {
                // 这与 AmmonomiconPageRenderer.InitializeDeathPageRight 的来源一致；真正的
                // 网格/UV 由 ResolveCollectionIcon 中的 tk2dClippedSprite 生成。
                sprite = gun.GetSprite();
                spriteId = gun.DefaultSpriteID;
            }
            if (sprite == null || sprite.Collection == null
                || sprite.Collection.spriteDefinitions == null || spriteId < 0
                || spriteId >= sprite.Collection.spriteDefinitions.Length) return null;
            tk2dSpriteDefinition definition = sprite.Collection.spriteDefinitions[spriteId];
            if (definition == null || definition.uvs == null || definition.uvs.Length < 4) return null;
            Material material = definition.materialInst != null ? definition.materialInst : definition.material;
            if (material == null || material.mainTexture == null) return null;
            if (!scoreboardState.settlementIconDiagLogged.Contains(pickupId))
            {
                scoreboardState.settlementIconDiagLogged.Add(pickupId);
                System.Text.StringBuilder uvText = new System.Text.StringBuilder();
                for (int i = 0; i < 4; i++)
                {
                    if (i > 0) uvText.Append(";");
                    uvText.Append(definition.uvs[i].x.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture))
                        .Append(",").Append(definition.uvs[i].y.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture));
                }
                LogBoth("Settlement pickup sprite id=" + pickupId + " name=" + source.name
                    + " gun=" + (gun != null ? 1 : 0) + " spriteId=" + spriteId
                    + " def=" + definition.name + " flip=" + definition.flipped
                    + " extract=" + (definition.extractRegion ? 1 : 0)
                    + " region=" + definition.regionX + "," + definition.regionY + ","
                    + definition.regionW + "x" + definition.regionH
                    + " tex=" + material.mainTexture.width + "x" + material.mainTexture.height
                    + " uvs=" + uvText.ToString());
            }
            return ResolveCollectionIcon(sprite.Collection, spriteId);
        }

        private void PrepareSettlementItemIcons()
        {
            settlementViewCache.PrepareItemIcons(this);
        }

        private void PrepareSettlementItemIcon(int pickupId)
        {
            SettlementIcon icon;
            if (settlementRuntimeWeaponIcons.TryGetValue(pickupId, out icon)
                && icon != null && icon.texture != null) return;
            if (settlementIcons.ContainsKey(pickupId) || scoreboardState.settlementIconMissing.Contains(pickupId)) return;
            icon = ResolvePickupIcon(pickupId);
            settlementIcons[pickupId] = icon;
            if (icon == null) scoreboardState.settlementIconMissing.Add(pickupId);
        }

        private float SettlementPanelScale()
        {
            float wanted = Mathf.Clamp(Screen.height / 1080f, 1f, 2.25f);
            if (Mathf.Abs(wanted - scoreboardState.settlementPanelScale) > 0.001f)
            {
                scoreboardState.settlementPanelScale = wanted;
                scoreboardState.settlementTitleStyle = null;
                scoreboardState.settlementHeadStyle = null;
                scoreboardState.settlementCellStyle = null;
                scoreboardState.settlementNameStyle = null;
                scoreboardState.settlementPickupNameStyle = null;
            }
            return Mathf.Clamp(scoreboardState.settlementPanelScale, 1f, 2.25f);
        }

        private GUIStyle CardCellStyle(float zoom, Color color)
        {
            if (scoreboardState.settlementCardCellStyles == null) scoreboardState.settlementCardCellStyles = new System.Collections.Generic.Dictionary<int, GUIStyle>();
            int key = Mathf.RoundToInt(Mathf.Clamp(zoom, 0.5f, 1.5f) * 100f);
            GUIStyle style;
            if (!scoreboardState.settlementCardCellStyles.TryGetValue(key, out style) || style == null)
            {
                style = new GUIStyle(GUI.skin.label);
                style.fontSize = Mathf.Max(11, Mathf.RoundToInt(14f * zoom));
                style.alignment = TextAnchor.UpperLeft;
                style.clipping = TextClipping.Clip;
                style.wordWrap = false;
                scoreboardState.settlementCardCellStyles[key] = style;
            }
            style.normal.textColor = color;
            return style;
        }

        private GUIStyle PickupNameStyle()
        {
            float panelScale = SettlementPanelScale();
            if (scoreboardState.settlementPickupNameStyle == null)
            {
                scoreboardState.settlementPickupNameStyle = new GUIStyle(GUI.skin.label);
                scoreboardState.settlementPickupNameStyle.fontSize = Mathf.Max(1, Mathf.RoundToInt(9f * panelScale));
                scoreboardState.settlementPickupNameStyle.alignment = TextAnchor.LowerCenter;
                scoreboardState.settlementPickupNameStyle.clipping = TextClipping.Clip;
                scoreboardState.settlementPickupNameStyle.wordWrap = false;
            }
            scoreboardState.settlementPickupNameStyle.normal.textColor = new Color(1f, 0.86f, 0.58f);
            return scoreboardState.settlementPickupNameStyle;
        }

        private struct TeamPage : TeamSettlementRenderer.IPage
        {
            private readonly EtgMultiplayerPlugin game;
            private readonly SettlementViewModel view;

            internal TeamPage(EtgMultiplayerPlugin game, SettlementViewModel view)
            {
                this.game = game;
                this.view = view;
            }

            public int RowCount { get { return view.rows.Count; } }
            public TeamSettlementRenderer.IRow RowAt(int index) { return view.rows[index]; }
            public Guid Identity(TeamSettlementRenderer.IRow row)
            {
                PlayerRunStats stats = game.RowStatsOf((SettlementViewRow)row);
                return stats == null ? Guid.Empty : stats.participantId;
            }
            public string Character(TeamSettlementRenderer.IRow row)
            {
                PlayerRunStats stats = game.RowStatsOf((SettlementViewRow)row);
                return stats == null || stats.character == 255 ? "" : game.ShortNameOf((byte)stats.character);
            }
            public int LocalSlot { get { return game.mySlot; } }
            public bool Duel { get { return game.settlementReason == 3; } }
            public bool Victory { get { return game.settlementReason == 2 || game.victorySettlementRequested; } }
            public int Winner { get { return game.coopPastDuelWinner; } }
            public bool Finalized { get { return game.settlementFinalized; } }
            public bool Client { get { return game.IsClient; } }
            public string DifficultyBadge()
            {
                if (view.difficultyBadge == null)
                    view.difficultyBadge = DifficultySettlementFormat.FormatSettlementBadge(
                        game.FrozenDifficultyPresetId, game.FrozenDifficultyModesMask, UiLanguageIsChinese());
                return view.difficultyBadge;
            }
            public string SummaryDamage { get { return view.summaryDamage; } }
            public string SummaryDuration { get { return view.summaryDuration; } }
            public string SummaryBosses { get { return view.summaryBosses; } }
            public string DetailLine { get { return view.detailLine; } }
            public float Scale(Vector2 screen) { return PanelLayoutScale(screen); }
            public string Text(string english, string chinese) { return MenuText(english, chinese); }
            public Color SlotColor(int slot) { return EtgMultiplayerPlugin.SlotColor(slot); }
            public void PrepareIcons() { game.PrepareSettlementItemIcons(); }
            public void Portrait(TeamSettlementRenderer.IRow row, Rect area) { game.DrawCardPortrait((SettlementViewRow)row, area); }
            public void ItemIcon(int pickupId, Rect cellRect, float s, Color before) { game.DrawTeamItemIcon(pickupId, cellRect, s, before); }
            public void CardDrawn() { game.settlementCardsDrawn++; }
            public void Report(int displayIndex)
            {
                game.settlementCardReport = "cards=" + displayIndex + " style=brass-plum size=" + Screen.width + "x" + Screen.height;
            }
            public void Leave() { game.LeaveMultiplayerToMainMenu(); }
            public void Restart() { game.RestartToFoyer(); }
        }

        private void DrawTeamSettlement(SettlementViewModel view)
        {
            if (view != null) settlementDisplay.DrawTeam(scoreboardState.teamRenderer, new TeamPage(this, view));
        }

        private void DrawTeamItemIcon(int pickupId, Rect cellRect, float s, Color before)
        {
            SettlementIcon icon;
            if (!settlementRuntimeWeaponIcons.TryGetValue(pickupId, out icon) || icon == null || icon.texture == null)
                settlementIcons.TryGetValue(pickupId, out icon);
            if (icon != null && icon.texture != null)
            {
                Rect innerRect = new Rect(cellRect.x + 2f * s, cellRect.y + 2f * s,
                    cellRect.width - 4f * s, cellRect.height - 4f * s);
                float aspect = icon.aspect > 0.01f ? icon.aspect : 1f;
                if (aspect > 1f)
                {
                    float nh = innerRect.height / aspect;
                    innerRect.y += (innerRect.height - nh) * 0.5f;
                    innerRect.height = nh;
                }
                else if (aspect < 1f)
                {
                    float nw = innerRect.width * aspect;
                    innerRect.x += (innerRect.width - nw) * 0.5f;
                    innerRect.width = nw;
                }
                GUI.color = Color.white;
                try { GUI.DrawTextureWithTexCoords(innerRect, icon.texture, icon.uv, true); }
                catch (System.Exception) { }
                GUI.color = before;
            }
        }

        private PlayerRunStats RowStatsOf(SettlementViewRow row)
        {
            PlayerRunStats stats;
            System.Collections.Generic.Dictionary<int, PlayerRunStats> table = settlementFinalized ? settlementStats : runStats;
            return table.TryGetValue(row.slot, out stats) ? stats : null;
        }

        // 自绘面板已退役，绘制只走 DrawTeamSettlement；数据层仍被夹具断言。
        private void DrawSettlement()
        {
            // 不能只依赖 deathSummaryPages.Page：原生页是异步生成的，而 settlementVisible 可能早一帧
            // 就已被打开。owner 标志一旦置上，整个自绘结算入口立即失效，直到下一局 ResetSettlement。
            if (deathSummaryPages.Page != null)
            {
                if (settlementFinalized && deathSummaryPages.Bound)
                {
                    SettlementEnsureView();
                    settlementViewCache.DrawDifficulty(this);
                }
                return;
            }
            if (!settlementDisplay.CanDrawResult) return;
            // Scale changes invalidate every cached style. Do this before creating any of
            // them, including the very first frame (scale starts at -1), not inside an
            // assignment whose next statement dereferences an invalidated field.
            float panelScale = SettlementPanelScale();
            if (scoreboardState.settlementTitleStyle == null)
            {
                ResolveNativeSkin();
                scoreboardState.settlementTitleStyle = new GUIStyle(GUI.skin.label);
                // 有原生字号就用它（+4 是标题的加大），否则按分辨率回退到 20×缩放。
                scoreboardState.settlementTitleStyle.fontSize = scoreboardState.nativeFontSize > 0
                    ? scoreboardState.nativeFontSize + 4 : Mathf.RoundToInt(20f * panelScale);
                scoreboardState.settlementTitleStyle.alignment = TextAnchor.MiddleLeft;
                scoreboardState.settlementHeadStyle = new GUIStyle(GUI.skin.label);
                scoreboardState.settlementHeadStyle.fontSize = Mathf.RoundToInt(13f * panelScale);
                scoreboardState.settlementHeadStyle.alignment = TextAnchor.MiddleCenter;
                scoreboardState.settlementHeadStyle.normal.textColor = new Color(0.78f, 0.8f, 0.83f);
                // §11.95 实测（`20260918-072327-632` 的 960/640 截图）：游戏皮肤的 label 是自动换行的，
                // 明细行一长就折成第二行压到表格上。面板里所有文字都必须单行：放不下就按矩形裁掉，
                // 完整内容走 tooltip。三个样式都由这一份派生，设在这里就够了。
                scoreboardState.settlementHeadStyle.wordWrap = false;
                scoreboardState.settlementHeadStyle.clipping = TextClipping.Clip;
                scoreboardState.settlementPanelTextWrapFree = !scoreboardState.settlementHeadStyle.wordWrap
                    && scoreboardState.settlementHeadStyle.clipping == TextClipping.Clip;
                scoreboardState.settlementCellStyle = new GUIStyle(scoreboardState.settlementHeadStyle);
                scoreboardState.settlementCellStyle.fontSize = Mathf.RoundToInt(14f * panelScale);
                scoreboardState.settlementCellStyle.normal.textColor = Color.white;
                scoreboardState.settlementNameStyle = new GUIStyle(scoreboardState.settlementCellStyle);
                scoreboardState.settlementNameStyle.alignment = TextAnchor.MiddleLeft;
            }
            // 【已停用绘制】用户 2026-09-18：结算只看游戏自己那本原生结算页。
            // 这里**保留数据层**再停：视图构建（冻结账、参与度、逐槽位卡片数据）是事实，
            // 夹具逐条断言它们，原生页的队友装备也读同一份 `cardItems`；停掉的只有 GUI 绘制
            // 与按键接管。先前把整段（含视图构建）一起停掉，结果是 `CheckRoomLedger` 读到空视图
            // 直接 NRE（实测 `r1-20260918-200519-917`：A 端 `scenario exception`）。
            SettlementEnsureView();
            scoreboardState.settlementViewModelDraws++;
            settlementViewCache.DrawTeam(this);
            return;
        }

#endif
        private readonly EtgMultiplayerDeathSummaryPagesCore deathSummaryPages =
            new EtgMultiplayerDeathSummaryPagesCore();
        private readonly DeathSummaryHookAvailabilityCore deathSummaryHooks = new DeathSummaryHookAvailabilityCore();
        private bool deathSummaryLifecycleHooked { get { return deathSummaryHooks.Available; } }

        private void RegisterDeathSummaryPage(AmmonomiconDeathPageController page)
        {
            if (page == null) return;
            try
            {
                // The inactive numbers page belongs to the same native book.
                Transform root = page.transform.root;
                AmmonomiconDeathPageController[] siblings =
                    root.GetComponentsInChildren<AmmonomiconDeathPageController>(true);
                for (int i = 0; i < siblings.Length; i++)
                    RememberDeathSummaryPage(siblings[i]);
                RememberDeathSummaryPage(page);
            }
            catch (Exception e)
            {
                deathSummaryHooks.PageRegistrationFailed();
                LogBoth("Death summary discovery fallback: " + e.Message);
            }
        }

        private void RememberDeathSummaryPage(AmmonomiconDeathPageController page)
        {
            deathSummaryPages.Remember(page);
        }

        private void DiscoverDeathSummaryPages()
        {
            // Seed pages predating hooks once; failed hooks retain legacy discovery.
            if (!deathSummaryPages.BeginDiscovery(deathSummaryLifecycleHooked)) return;
            AmmonomiconDeathPageController[] pages =
                UnityEngine.Object.FindObjectsOfType<AmmonomiconDeathPageController>();
            for (int i = 0; i < pages.Length; i++) RegisterDeathSummaryPage(pages[i]);
        }

        private bool SelectDeathSummaryPages()
        {
            AmmonomiconDeathPageController left, right;
            if (!deathSummaryPages.TryFindPair(out left, out right)) return false;
            if (left != deathSummaryPages.Left || right != deathSummaryPages.Right)
                UnbindDeathSummary("page-changed");
            return deathSummaryPages.Select(left, right);
        }

        public static void DeathSummaryLeftPagePostfix()
        {
            if (Instance != null) Instance.TickDeathSummary(0f);
        }

        public static Exception DeathSummaryInitFinalizer(Exception __exception)
        {
            if (Instance != null) Instance.RestoreDeathSummaryGameType();
            return __exception;
        }
    }
}
