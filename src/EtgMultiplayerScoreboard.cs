using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Net;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgSettlement = 0x54;
        private const byte MsgSettlementAck = 0x62;
        private const byte MsgFinalStatsReady = 0x63;
        // R11（计划 14.3.3）：一条结算记录 = 一条 `MsgRunStats` 记录（统计 + 参与者身份）。
        // §11.89 把统计记录从 32 加到 36 之后，这里原来按 48 写的槽会让身份 Guid 的
        // 前 4 字节盖住 `revives`（结算路径在 T06-01 里没被驱动，所以只有 lifecycle 那一条能看到）。
        // R12（计划 14.3.2）：统计记录自己也长出了身份（36→52），两个布局合并成同一个常量，
        // 于是"结算表"和"实时表"永远是同一张表，不会再有第二次偏移漂移。
        private const int SettlementRecordSize = StatsRecordSize;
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
        //   88..    记录（4 × StatsRecordSize）
        private const int SettlementHeaderSize = 88;
        private const int SettlementChecksumOffset = 16;
        private const int SettlementProtocolOffset = 13;
        private const int SettlementIntegrityOffset = 14;
        private const int SettlementFreezeTickOffset = 20;
        private const int SettlementCommitCutOffset = 24;
        private const int SettlementMembershipOffset = 32;
        private const int SettlementIdOffset = 36;
        private const int SettlementBranchOffset = 52;
        private const int SettlementBacklogOffset = 68;
        private const int SettlementBossesOffset = 76;
        private const int SettlementDurationOffset = 84;
        // R11（计划 14.3.4/14.4）：两张逐端位掩码——**谁没确认最终状态**、**哪几个座位缺端**。
        // §11.94 把它们留在主机的字段和日志里，接收端只能看见一位"不完整"：既说不出缺的是哪一端，
        // 也说不清是"没确认"还是"人不在"（实测 `20260918-083911-662`：缺端那一档四端读到的
        // 掩码都是 0，完整性那一行只有"不完整（缺端）"）。
        private const int SettlementUnconfirmedOffset = 72;
        private const int SettlementMissingOffset = 73;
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
        private uint settlementMembershipRevision;
        private byte settlementIntegrity;
        private long settlementIncompleteBacklog;
        // 冻结时缺的是哪几个座位（诊断与证据用；线上凭完整性标志 + 连接掩码 + 记录身份即可推出）。
        private byte settlementMissingSlots;
        // 没确认最终状态的座位（诊断与证据；线上凭完整性标志即可）。
        private byte settlementUnconfirmedSlots;
        private long settlementUnconfirmedFreezes;
        private float settlementDrainStarted = -1f;
        private long settlementAckIdMismatch;
        // 冻结时仍有未定事务（已接纳但没落地）的结算次数——"标不完整"这件事本身要可数。
        private long settlementIncompleteFreezes;
        private readonly Dictionary<int, PlayerRunStats> settlementStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<int, Guid> settlementIdentities = new Dictionary<int, Guid>();
        private readonly Dictionary<int, uint> finalReadyVitals = new Dictionary<int, uint>();
        private readonly HashSet<Guid> settlementAcknowledged = new HashSet<Guid>();
        private bool settlementPending;
        private bool settlementFinalized;
        private bool settlementVisible;
        private bool settlementDeathRecorded;
        private bool nativeDeathPageOwnsSettlement;
        // 自绘面板的显示开关。用**字段**而不是 `return;` 常量，是为了不触发"不可达代码"警告，
        // 也就不需要 `#pragma` 把整段绘制包起来（那段代码要留着备查）。
        // 要恢复这张面板：把这里改成 false 即可。
        private bool settlementPanelRetired = false;
        private byte settlementReason;
        private byte settlementConnectedMask;
        private uint settlementRevision;
        private uint closingStatsRevision;
        // R11（计划 14.3.3）：冻结记录集的校验和，以及两侧各自拒绝/不一致的计数。
        private uint settlementChecksum;
        private long settlementAckMismatch, settlementChecksumRejected, settlementProtocolRejected;
        private float closingStableSince = -1f;
        private float settlementSendTimer;
        private float finalReadySendTimer;
        private byte[] finalSettlementPacket;
        private Vector2 settlementScroll;
        // ---- R12（计划 14.4）结算视图：view-model 只在一组输入变化时重建 ----
        // 输入 = 冻结表 revision/是否已冻结、页签、排序键与方向、选中的玩家、窗口宽度档、
        // 名字表版本、完整性标志、历史参与者与世界未归属量。读数与字符串都在重建时算一次，
        // 绘制只读；`settlementViewModelDraws` 与 `settlementViewModelBuilds` 的对比就是
        // "不在 OnGUI 每帧重建"的可读证据。
        // 一张卡片 = 一名参与者。字段对齐参考图的卡片：头像/名条、六个统计格（造成伤害/承伤/
        // 首领伤害、击杀/倒地/救援）、道具图标网格、底部资源条。**没有真实来源的格子留空**
        // （用户在 2026-09-18 明确："有真实来源的就填，没有的你自己看看有没有什么可以替代的，
        // 实在没有就不填"），不编数字。
        private sealed class SettlementViewRow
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
            public string state = "未知";
            public bool present;
            public bool known;
            public double damageValue;
            // 卡片专用：参战等级（用"这一局的首领数 + 击杀数"这类真实读数替代参考图的
            // "梦魔 N"难度标签——我们没有难度等级这个数据，也不能编），六个统计格的标题与数值，
            // 以及每人本局装备的 pickup id 列表（图标网格用真实图标渲染）。
            public string badge = "";
            public string bossDamage = "-";
            public string bossKills = "-";
            public readonly List<string> statLabels = new List<string>();
            public readonly List<string> statValues = new List<string>();
            // 与 statValues 逐格对应的数值（没有读数时为 NaN），结算页用它标出本队每项最高值。
            public readonly List<double> statNumbers = new List<double>();
            public readonly List<int> items = new List<int>();
            public string healthLine = "";
            public string armorLine = "";
            public string keysLine = "";
            public string currencyLine = "";
            public string blanksLine = "";
            public bool hasResources;
        }

        private sealed class SettlementViewModel
        {
            public string inputs = "";
            public int tab;
            public int sort;
            public bool descending = true;
            public bool twoRow;
            public int selectedSlot = -1;
            public string titleLine = "";
            public string scopeLine = "";
            public string detailLine = "";
            // 结算页顶栏三枚摘要（与 titleLine 同一份读数，拆开是为了分格排版）。
            public string summaryDamage = "-";
            public string summaryDuration = "-";
            public string summaryBosses = "-";
            public readonly List<SettlementViewRow> rows = new List<SettlementViewRow>();
            public readonly List<string> networkLines = new List<string>();
            // R11（计划 14.4 的另外两个页签）：按**房间**与按**首领**记账。房间这一页只冻结
            // "属于房间的那一份账"（每个房间里的伤害与击杀），首领这一页只列被击杀的首领。
            public string bossLine = "";
            public readonly List<string> bossLines = new List<string>();
            public readonly List<SettlementViewRoom> rooms = new List<SettlementViewRoom>();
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

        private SettlementViewModel settlementView;
        private long settlementViewModelBuilds;
        private long settlementViewModelDraws;
        private int settlementTab;
        private int settlementSort;
        private bool settlementSortDescending;
        private int settlementSelectedSlot = -1;
        private float runStartUnscaled = -1f;
        private string settlementNamesVersion = "";
        private const int SettlementSortCount = 6;   // slot/伤害/击杀/承伤/倒地/救援
        private readonly string[] settlementTabNames = new string[] { "总览", "首领", "房间", "联机" };

        // 本局时长：会话开始的那一刻起算（重开一局即重算）。
        private float RunDurationSeconds()
        {
            if (settlementFinalized) return settlementDurationSeconds;
            if (!sessionStarted) return settlementFreezeTick > 0u ? -1f : -1f;
            float start = runStartUnscaled;
            if (start < 0f && settlementDrainStarted > 0f) start = settlementDrainStarted;
            return start < 0f ? -1f : Mathf.Max(0f, Time.unscaledTime - start);
        }
        // 原生画风（用户 2026-09-18：现在的界面太简陋，要和游戏画风一致）。
        //
        // 面板是 IMGUI 叠加层，做不到参考图那种整屏美术，但可以把**游戏自己的资源**用在上面：
        //   * 字体：从本进程活着的 dfGUI 管理器拿 `DefaultFont`，把它的材质贴图与字号装进 GUIStyle，
        //     于是数字与标题用的是游戏自己的字（含中文字形），而不是 Unity 默认的 Arial；
        //   * 底板/名条：从游戏图集（`dfAtlas`）取具名 sprite 的 region + texture，用
        //     `DrawTextureWithTexCoords` 画成卡片底、名条底、按钮底，边框与配色随游戏走。
        // 取不到就退回纯色（老布局仍然可用）——绝不因为资源缺失把面板画没了。
        private bool nativeSkinResolved;
        private GUIStyle nativeTitleStyle, nativeValueStyle, nativeLabelStyle;
        // ---- 原版结算页自己的素材（用户 2026-09-18：自绘面板要"利用原版结算 UI 的素材"）----
        //
        // 之前卡面借的是 `GameUIAtlas` 里的**通用**框（`GenericSlicedFrame` / `item_box_bg_01`），
        // 那是游戏别处的 UI 件，不是结算页自己的美术。原版结算页（那本 `Ammonomicon`）身上带着
        // 一整套具名视觉对象——`Tape Line One/Two` 是那两条仿纸带、`Ammonomicon Top/Bottom` 是
        // 上下装饰条、`Ammonomicon Page Renderer Upper/Lower` 是书页本体（名字来自反编译源码里
        // 游戏自己 `transform.Find("...")` 的那份清单，不是我编的）。
        //
        // 取法：这些对象都是 `dfSprite`（`dfSlicedSprite` 是它的子类），一个 `SpriteInfo` 就同时
        // 给出图集贴图与它在图集里的像素矩形 `region`；拿图集尺寸一除就是 IMGUI 要的 UV。
        // 书的实例由游戏自己的 `AmmonomiconController.Instance` 惰性创建（游戏自己第一次要用时
        // 也是这么干的），所以面板在书没打开时也能取到这些素材；取不到就退回原来那套通用框。
        private sealed class SettlementChromeSprite
        {
            public Texture texture;
            public Rect uv;
            public string source;
        }

        private readonly Dictionary<string, SettlementChromeSprite> settlementChrome =
            new Dictionary<string, SettlementChromeSprite>();
        private bool settlementChromeResolved;
        private string settlementChromeReport = "none";

        // 卡面上每个角色用哪几个具名素材：按优先级试，第一个取到的胜出。
        // 顺序不是随手排的——纸带是横条（适合名条/统计格），书页本体是底（适合卡面）。
        private static readonly string[] ChromeCardBackground = new string[] {
            "Ammonomicon Page Renderer Upper", "Ammonomicon Page Renderer Lower", "Ammonomicon Middle", "Panel" };
        private static readonly string[] ChromeBanner = new string[] {
            "Tape Line One", "Tape Line Two", "Ammonomicon Top" };
        private static readonly string[] ChromeCell = new string[] {
            "Tape Line Two", "Tape Line One", "Ammonomicon Bottom" };

        private void ResolveSettlementChrome()
        {
            if (settlementChromeResolved) return;
            settlementChromeResolved = true;
            try
            {
                // 原版死亡页没打开时 `Instance.Ammonomicon` 可能还没有当前页面，
                // 但 `AmmonomiconBasePrefab` 已经包含了 Core/Tape/Top/Bottom 这些 UI 素材。
                // 原先只扫 `book.Ammonomicon.gameObject`，所以自绘页里 Tape Line 永远走纯色回退。
                AmmonomiconController book = AmmonomiconController.ForceInstance;
                if (book == null) { settlementChromeReport = "no-book"; return; }
                GameObject root = book.AmmonomiconBasePrefab;
                if (root == null && book.Ammonomicon != null) root = book.Ammonomicon.gameObject;
                if (root == null) { settlementChromeReport = "no-book-root"; return; }
                dfSprite[] sprites = root.GetComponentsInChildren<dfSprite>(true);
                for (int i = 0; i < sprites.Length; i++)
                {
                    dfSprite sprite = sprites[i];
                    if (sprite == null || sprite.gameObject == null) continue;
                    dfAtlas.ItemInfo info = null;
                    try { info = sprite.SpriteInfo; } catch (Exception) { }
                    if (info == null || info.texture == null) continue;
                    Texture2D atlasTexture = info.texture;
                    if (atlasTexture.width <= 0 || atlasTexture.height <= 0) continue;
                    SettlementChromeSprite entry = new SettlementChromeSprite();
                    entry.texture = atlasTexture;
                    Rect region = info.region;
                    // 图集 region 是像素坐标、原点在下；IMGUI 的 v 轴向下，所以上下要翻。
                    entry.uv = new Rect(region.x / atlasTexture.width,
                        1f - (region.y + region.height) / atlasTexture.height,
                        Mathf.Max(0.0001f, region.width / atlasTexture.width),
                        Mathf.Max(0.0001f, region.height / atlasTexture.height));
                    entry.source = sprite.gameObject.name;
                    string key = sprite.gameObject.name;
                    if (!settlementChrome.ContainsKey(key)) settlementChrome[key] = entry;
                }
                // 结算页 prefab 有时还没有挂到当前 Ammonomicon 实例，ForceInstance 的 root
                // 因而没有可遍历的 dfSprite。资源已被 Unity 加载时，直接扫描 prefab 资源本身，
                // 只接收原版结算对象的具名节点，不把别处同名的普通面板混进来。
                if (settlementChrome.Count == 0)
                {
                    UnityEngine.Object[] loadedSprites = Resources.FindObjectsOfTypeAll(typeof(dfSprite));
                    for (int i = 0; i < loadedSprites.Length; i++)
                    {
                        dfSprite sprite = loadedSprites[i] as dfSprite;
                        if (sprite == null || sprite.gameObject == null) continue;
                        string key = sprite.gameObject.name;
                        bool wanted = false;
                        for (int n = 0; n < ChromeCardBackground.Length; n++)
                            if (key == ChromeCardBackground[n]) wanted = true;
                        for (int n = 0; n < ChromeBanner.Length; n++)
                            if (key == ChromeBanner[n]) wanted = true;
                        for (int n = 0; n < ChromeCell.Length; n++)
                            if (key == ChromeCell[n]) wanted = true;
                        if (!wanted || settlementChrome.ContainsKey(key)) continue;
                        dfAtlas.ItemInfo info = null;
                        try { info = sprite.SpriteInfo; } catch (Exception) { }
                        if (info == null || info.texture == null) continue;
                        Texture2D atlasTexture = info.texture;
                        if (atlasTexture.width <= 0 || atlasTexture.height <= 0) continue;
                        Rect region = info.region;
                        settlementChrome[key] = new SettlementChromeSprite
                        {
                            texture = atlasTexture,
                            uv = new Rect(region.x / atlasTexture.width,
                                1f - (region.y + region.height) / atlasTexture.height,
                                Mathf.Max(0.0001f, region.width / atlasTexture.width),
                                Mathf.Max(0.0001f, region.height / atlasTexture.height)),
                            source = "loaded-prefab"
                        };
                    }
                }
                // 某些原版纸带是 prefab atlas 的 ItemInfo，并不挂在 dfSprite 的 SpriteInfo 上。
                // 原版自己的 renderer 通过 dfGUIManager.DefaultAtlas 间接取它们，所以这里也扫 atlas。
                dfGUIManager[] managers = root.GetComponentsInChildren<dfGUIManager>(true);
                AmmonomiconInstanceManager instanceManager = root.GetComponent<AmmonomiconInstanceManager>();
                if (instanceManager != null && instanceManager.GuiManager != null)
                {
                    dfGUIManager[] expanded = new dfGUIManager[managers.Length + 1];
                    Array.Copy(managers, expanded, managers.Length);
                    expanded[expanded.Length - 1] = instanceManager.GuiManager;
                    managers = expanded;
                }
                string[] chromeNames = new string[] { "Tape Line One", "Tape Line Two", "Ammonomicon Top",
                    "Ammonomicon Bottom", "Ammonomicon Middle", "DeathScreenFrame" };
                for (int m = 0; m < managers.Length; m++)
                {
                    if (managers[m] == null || managers[m].DefaultAtlas == null) continue;
                    for (int n = 0; n < chromeNames.Length; n++)
                    {
                        if (settlementChrome.ContainsKey(chromeNames[n])) continue;
                        Texture texture = null;
                        Rect uv = new Rect(0f, 0f, 1f, 1f);
                        if (!TryResolveAtlasSprite(managers[m].DefaultAtlas, chromeNames[n], ref texture, ref uv)) continue;
                        settlementChrome[chromeNames[n]] = new SettlementChromeSprite
                        { texture = texture, uv = uv, source = "prefab-atlas" };
                    }
                }
                settlementChromeReport = "n=" + settlementChrome.Count
                    + " page=" + (settlementChrome.ContainsKey("Ammonomicon Page Renderer Upper") ? "y" : "n")
                    + " tape=" + (settlementChrome.ContainsKey("Tape Line One") ? "y" : "n")
                    + " deathFrame=" + (settlementChrome.ContainsKey("DeathScreenFrame") ? "y" : "n");
                LogBoth("Settlement native chrome: " + settlementChromeReport);
            }
            catch (Exception e)
            {
                settlementChromeReport = "failed:" + e.GetType().Name;
            }
        }

        private bool TryChrome(string[] names, out SettlementChromeSprite sprite)
        {
            sprite = null;
            ResolveSettlementChrome();
            for (int i = 0; i < names.Length; i++)
                if (settlementChrome.TryGetValue(names[i], out sprite) && sprite != null
                    && sprite.texture != null) return true;
            return false;
        }

        private Texture nativePanelTexture;
        private Rect nativePanelUv = new Rect(0f, 0f, 1f, 1f);
        private Texture nativeBarTexture;
        private Rect nativeBarUv = new Rect(0f, 0f, 1f, 1f);
        private Texture nativeItemTexture;
        private Rect nativeItemUv = new Rect(0f, 0f, 1f, 1f);
        private string nativePanelName = "", nativeItemName = "";
        // 角色头像：游戏 UI 里每个角色都有一张 `talking_bar_character_window_<角色>_001`。
        // 卡片上那个位置就放这个（参考图里是角色立绘，我们没有立绘，用游戏自己的角色图）。
        private readonly Dictionary<int, Texture> nativePortraits = new Dictionary<int, Texture>();
        private readonly Dictionary<int, Rect> nativePortraitUvs = new Dictionary<int, Rect>();
        private sealed class SettlementPortrait
        {
            public Texture texture;
            public Rect uv;
        }
        private readonly Dictionary<int, SettlementPortrait> settlementPortraits =
            new Dictionary<int, SettlementPortrait>();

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
                    nativePortraits[character] = resource;
                    nativePortraitUvs[character] = new Rect(0f, 0f, 1f, 1f);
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
                    nativePortraits[character] = texture;
                    nativePortraitUvs[character] = uv;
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
                Vector2 a = definition.uvs[0], b = definition.uvs[2];
                float uMin = Mathf.Min(a.x, b.x), uMax = Mathf.Max(a.x, b.x);
                float vMin = Mathf.Min(a.y, b.y), vMax = Mathf.Max(a.y, b.y);
                uv = new Rect(uMin, 1f - vMax, Mathf.Max(0.0001f, uMax - uMin),
                    Mathf.Max(0.0001f, vMax - vMin));
                return true;
            }
            catch (Exception) { return false; }
        }

        private void CaptureSettlementPortraits()
        {
            settlementPortraits.Clear();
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
                    settlementPortraits[slot] = new SettlementPortrait { texture = texture, uv = uv };
                }
                catch (Exception) { }
            }
            LogBoth("Settlement portraits captured: " + settlementPortraits.Count + "/" + (MaxPeers + 1));
        }

        private bool TryResolveBodyPortrait(int slot, out Texture texture, out Rect uv)
        {
            texture = null;
            uv = new Rect(0f, 0f, 1f, 1f);
            SettlementPortrait cached;
            if (settlementPortraits.TryGetValue(slot, out cached) && cached != null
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
                if (body == null || body.Collection == null
                    || body.spriteId < 0 || body.spriteId >= body.Collection.spriteDefinitions.Length)
                    return false;
                tk2dSpriteDefinition definition = body.Collection.spriteDefinitions[body.spriteId];
                if (definition == null || definition.material == null
                    || definition.material.mainTexture == null || definition.uvs == null
                    || definition.uvs.Length < 4) return false;
                texture = definition.material.mainTexture;
                Vector2 a = definition.uvs[0], b = definition.uvs[2];
                float uMin = Mathf.Min(a.x, b.x), uMax = Mathf.Max(a.x, b.x);
                float vMin = Mathf.Min(a.y, b.y), vMax = Mathf.Max(a.y, b.y);
                uv = new Rect(uMin, 1f - vMax, Mathf.Max(0.0001f, uMax - uMin),
                    Mathf.Max(0.0001f, vMax - vMin));
                return true;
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
                && nativePortraits.TryGetValue(stats.character, out texture) && texture != null
                && nativePortraitUvs.TryGetValue(stats.character, out uv))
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
            GUI.Label(area, "P" + (row.slot + 1).ToString(CultureInfo.InvariantCulture),
                CardCellStyle(Mathf.Max(0.7f, area.width / 42f), Color.white));
            GUI.color = badgeBefore;
        }
        private string nativeSkinReport = "unresolved";

        // 游戏自己的字体：任何一个活着的 `dfLabel` 都能给出 DefaultFont（`GameUIRoot` 的那些标签
        // 一定在），拿它的 Material.mainTexture 当字模。
        private void ResolveNativeSkin()
        {
            if (nativeSkinResolved) return;
            nativeSkinResolved = true;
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
                nativeFont = font as dfFont;
                if (font != null && font.Material != null && font.Material.mainTexture != null)
                {
                    nativePanelTexture = nativePanelTexture;   // 字模贴图另行持有
                    nativeFontTexture = font.Material.mainTexture;
                    nativeFontSize = font.FontSize > 0 ? font.FontSize : 16;
                    report += "font=" + font.name + "(" + nativeFontSize + ")";
                }
                else report += "font=none";
                // 游戏图集里的具名底板 sprite。名字取不到就留空（退回纯色卡面）。
                dfAtlas atlas = null;
                if (ui != null && ui.p_playerCoinLabel != null && ui.p_playerCoinLabel.GUIManager != null)
                    atlas = ui.p_playerCoinLabel.GUIManager.DefaultAtlas;
                if (atlas != null)
                {
                    report += " atlas=" + atlas.name;
                    // 游戏自己的具名底板（实测 `GameUIAtlas` 里存在这几个；名字来自反编译源码里
                    // 游戏自己用的 `SpriteName`，不是我编的）。
                    nativePanelName = "";
                    // 名字来自运行时**读出来**的图集清单（`sample=[...]` 那一行诊断），不是我猜的：
                    // `GenericSlicedFrame` 是游戏自己的通用框，`item_box_bg_01/fg_01` 是物品格底/面。
                    string[] panelNames = new string[] { "GenericSlicedFrame", "DeathScreenFrame",
                        "item_box_bg_01", "notification_box" };
                    for (int i = 0; i < panelNames.Length; i++)
                        if (TryResolveAtlasSprite(atlas, panelNames[i], ref nativePanelTexture, ref nativePanelUv))
                        {
                            nativePanelName = panelNames[i];
                            break;
                        }
                    report += nativePanelName.Length > 0 ? " panel=" + nativePanelName : " panel=none";
                    string[] iconNames = new string[] { "item_box_bg_01", "item_box_fg_01" };
                    for (int i = 0; i < iconNames.Length; i++)
                        if (TryResolveAtlasSprite(atlas, iconNames[i], ref nativeItemTexture, ref nativeItemUv))
                        {
                            nativeItemName = iconNames[i];
                            break;
                        }
                    report += nativeItemName.Length > 0 ? " icon=" + nativeItemName : " icon=none";
                    // 诊断：把图集里真实存在的名字列出前若干个（这样"该用哪个底板"这件事是读数，
                    // 不是我猜的）。只在第一次解析时打一次。
                    try
                    {
                        StringBuilder names = new StringBuilder();
                        int listed = 0;
                        List<dfAtlas.ItemInfo> items = atlas.Items;
                        for (int i = 0; i < items.Count && listed < 40; i++)
                        {
                            string n = items[i] != null ? items[i].name : null;
                            if (string.IsNullOrEmpty(n)) continue;
                            string lower = n.ToLowerInvariant();
                            bool interesting = lower.Contains("box") || lower.Contains("panel")
                                || lower.Contains("window") || lower.Contains("bg")
                                || lower.Contains("frame") || lower.Contains("portrait")
                                || lower.Contains("charselect") || lower.Contains("plate");
                            if (!interesting) continue;
                            if (names.Length > 0) names.Append(",");
                            names.Append(n);
                            listed++;
                        }
                        report += " sample=[" + names.ToString() + "]";
                    }
                    catch (Exception) { }
                }
                else report += " atlas=none";
                ResolveNativePortraits(atlas);
            }
            catch (Exception e) { report += " error=" + e.GetType().Name; }
            nativeSkinReport = report;
            LogBoth("Settlement native skin: " + report);
        }

        private Texture nativeFontTexture;
        private int nativeFontSize = 16;

        // 图集里按名字找一格：拿到 region（在图集贴图上的像素矩形）与贴图本体。
        private static bool TryResolveAtlasSprite(dfAtlas atlas, string name, ref Texture texture, ref Rect uv)
        {
            try
            {
                dfAtlas.ItemInfo item = atlas[name];
                if (item == null) return false;
                // 贴图有两个来源：`ItemInfo.texture`（独立图）与图集自己的 `Atlas.Texture`。
                // 只认前一个的话，图集内的大多数格子都会被判成"没有"——实测 `panel=none`
                // 就是这么来的（名字明明在清单里）。
                Texture source = item.texture != null ? (Texture)item.texture
                    : (atlas.Texture != null ? atlas.Texture : null);
                if (source == null) return false;
                float width = source.width, height = source.height;
                if (width <= 0f || height <= 0f) return false;
                Rect region = item.region;
                if (region.width <= 0f || region.height <= 0f) return false;
                uv = new Rect(region.x / width, 1f - (region.y + region.height) / height,
                    region.width / width, region.height / height);
                texture = source;
                return true;
            }
            catch (Exception) { return false; }
        }

        // 原生字模文本：`dfFont.GetGlyph(char)` 给出每个字在图集里的矩形与度量，
        // 于是可以按**游戏自己的字形**逐字画出来（中文由字体自己的 CJK 字形覆盖），
        // 观感与游戏里的标签一致；拿不到字形就退回 GUIStyle 文本。
        private dfFont nativeFont;

        private long nativeTextDrawn, nativeTextFallbacks;
        private bool nativeTextGlyphAsBlocks;
        private string nativeTextGlyphProbe;
        private string cardTextProbe = "n/a";

        private float NativeText(Rect area, string text, float scale, Color color)
        {
            if (nativeFont == null || string.IsNullOrEmpty(text)) { nativeTextFallbacks++; return 0f; }
            // 字形贴图用**解析时记下的那一张**（`dfFontBase.Material.mainTexture`），不是
            // `nativeFont.Atlas.Texture`：两者在这次实测里不是同一张，用后者采样出来接近全透明，
            // 屏幕上就是"方块位置对、字看不见"（诊断截图 `settlement-glyphblocks` 里洋红方块都在、
            // 字只有淡淡的轮廓）。
            Texture glyphTexture = nativeFontTexture;
            if (glyphTexture == null)
            {
                dfAtlas fallbackAtlas = nativeFont.Atlas;
                glyphTexture = fallbackAtlas == null ? null : fallbackAtlas.Texture;
            }
            if (glyphTexture == null) return 0f;
            // 诊断：字体贴图的真实尺寸与第一个字形的原始坐标。UV 换算错（尺寸/翻转）时，
            // 屏幕上表现为"位置对、字很淡或没有"——实测 `settlement-glyphblocks` 就是那样。
            if (nativeTextGlyphProbe == null)
            {
                dfFont.GlyphDefinition probe = nativeFont.GetGlyph('A');
                nativeTextGlyphProbe = "tex=" + glyphTexture.width + "x" + glyphTexture.height
                    + " line=" + nativeFont.LineHeight + " size=" + nativeFont.FontSize
                    + (probe == null ? " A=null" : (" A[x=" + probe.x + " y=" + probe.y
                        + " w=" + probe.width + " h=" + probe.height + " xo=" + probe.xoffset
                        + " yo=" + probe.yoffset + " adv=" + probe.xadvance + "]"));
            }
            float x = area.x;
            float lineHeight = nativeFont.LineHeight > 0 ? nativeFont.LineHeight : nativeFont.FontSize;
            Color before = GUI.color;
            GUI.color = color;
            try
            {
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (c == '　') { x += lineHeight * scale * 0.5f; continue; }
                    if (c == ' ') { x += lineHeight * scale * 0.28f; continue; }
                    dfFont.GlyphDefinition glyph = nativeFont.GetGlyph(c);
                    if (glyph == null)
                    {
                        dfFont.GlyphDefinition fallback = nativeFont.GetGlyph('?');
                        if (fallback == null) continue;
                        glyph = fallback;
                    }
                    if (x + glyph.xadvance * scale > area.x + area.width) break;
                    if (glyph.width > 0 && glyph.height > 0)
                    {
                        float texW = glyphTexture.width, texH = glyphTexture.height;
                        Rect uv = new Rect(glyph.x / texW, 1f - (glyph.y + glyph.height) / texH,
                            glyph.width / texW, glyph.height / texH);
                        // 字形坐标**就是从格子顶起算的**：实测这个字体的
                        // `A: x=12 y=30 w=5 h=14 yoffset=0`（`20260918-160547-911` 的 probe）——
                        // `yoffset` 恒为 0，没有"基线"这回事。之前按"从基线起算"做了
                        // `baseline - yoffset - height` 的修正，等于把每个字往上挪了一整行高，
                        // 屏幕上就是"方块位置对、字几乎看不见"（诊断截图 `settlement-glyphblocks`
                        // 里只在方块上缘露一点轮廓）。直接按格子顶摆即可。
                        Rect at = new Rect(x + glyph.xoffset * scale,
                            area.y + glyph.yoffset * scale,
                            glyph.width * scale, glyph.height * scale);
                        // 诊断开关：把字形画成纯色方块。用来分辨"位置算错"和"贴图采样错"——
                        // 方块出现在格子里说明矩形是对的、问题在图集贴图；方块也不见说明矩形就是错的。
                        if (nativeTextGlyphAsBlocks)
                        {
                            Color keep = GUI.color;
                            GUI.color = Color.magenta;
                            GUI.DrawTexture(at, Texture2D.whiteTexture);
                            GUI.color = keep;
                        }
                        else
                        {
                            // 逐字画字形：**每次都把颜色重新设一遍**。同一个 `GUI` 批处理里
                            // 用同一张贴图的不同 UV 区域时，IMGUI 会把这些矩形合并，
                            // 合并后只有第一次的 tex coords 生效——表现就是"调用计数正常、
                            // 屏幕上一个字都没有"（实测 `20260918-162330-588`：
                            // `ctext[drawn=64 fb=0]` 而截图里卡片内无字）。
                            // 重新赋值颜色会打断合并，让每个矩形保留自己的 UV。
                            GUI.color = color;
                            GUI.DrawTextureWithTexCoords(at, glyphTexture, uv);
                        }
                    }
                    x += glyph.xadvance * scale;
                }
            }
            catch (Exception) { }
            GUI.color = before;
            float drawn = x - area.x;
            if (drawn > 0f) nativeTextDrawn++; else nativeTextFallbacks++;
            return drawn;
        }

        private static float NativeTextWidth(dfFont font, string text, float scale)
        {
            if (font == null || string.IsNullOrEmpty(text)) return 0f;
            float total = 0f;
            float lineHeight = font.LineHeight > 0 ? font.LineHeight : font.FontSize;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '　') { total += lineHeight * scale * 0.5f; continue; }
                if (c == ' ') { total += lineHeight * scale * 0.28f; continue; }
                dfFont.GlyphDefinition glyph = font.GetGlyph(c);
                if (glyph == null) continue;
                total += glyph.xadvance * scale;
            }
            return total;
        }

        private GUIStyle settlementTitleStyle;
        private GUIStyle settlementHeadStyle;
        private GUIStyle settlementCellStyle;
        private GUIStyle settlementNameStyle;
        // §11.95 的换行反例：明细行折行压到表格上。这两项就是量它的尺子——本帧真正画出来的明细行
        // 有多宽（真实 GUIStyle.CalcSize），以及面板可用宽度；样式是不是真的单行裁剪。测试只读
        // 这三项，不需要在测试树里引用 UnityEngine.IMGUIModule。
        private bool settlementPanelTextWrapFree;
        private float settlementDetailLineWidth = -1f;
        private float settlementAvailableWidth = -1f;

        private bool RosterAllDead()
        {
            if (!LocalVitalsReady()) return false;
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
            settlementPending = true;
            // BeginSettlement is also reached from the host-only fallback when
            // the native result book already owns the screen.  Preserve that
            // ownership instead of popping the custom page over it.
            settlementVisible = !nativeDeathPageOwnsSettlement;
            panelOpen = false;
            settlementReason = reason;
            closingStableSince = -1f;
            finalReadyVitals.Clear();
            rescueChannels.Clear();
            // R12（计划 14.3.3）：Begin 现在就记下这一份结算的**身份**与它冻结时的会话状态：
            // 结算实例 id（ACK 按它认账）、分支（回滚之后是新分支）、成员版本（谁在场是第几版），
            // 以及"给已接纳的因果事件留多长落地期限"（计划 14.3.4，有限、不无限等）。
            settlementId = Guid.NewGuid();
            settlementBranch = runBranchId;
            settlementMembershipRevision = rosterRevision;
            settlementDrainStarted = Time.unscaledTime;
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
            foreach (KeyValuePair<Peer, HitHistory> pair in hitHistories)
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
            closingStableSince = -1f;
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
            settlementDurationSeconds = RunDurationSeconds();
            settlementFreezeTick = sessionTick;
            settlementCommitCut = appliedHitOrdinal;
            settlementIntegrity = SettlementIntegrityNow(out settlementIncompleteBacklog);
            if ((settlementIntegrity & SettlementIntegrityBacklogHeld) != 0) settlementIncompleteFreezes++;
            if ((settlementIntegrity & SettlementIntegrityUnconfirmedEnds) != 0) settlementUnconfirmedFreezes++;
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
            settlementPending = false;
            settlementFinalized = true;
            settlementVisible = !nativeDeathPageOwnsSettlement;
            RecordLocalSettlementDeath();
            finalSettlementPacket = BuildSettlementPacket();
            settlementChecksum = SettlementChecksum(finalSettlementPacket);
            EndHostCheckpoint();
            BroadcastRunPacket(finalSettlementPacket);
            BroadcastCoopLife();
            LogBoth("Final settlement frozen id=" + settlementId.ToString("N") + " revision="
                + settlementRevision + " players=" + settlementStats.Count + " freezeTick="
                + settlementFreezeTick + " commitCut=" + settlementCommitCut + " membership="
                + settlementMembershipRevision + " integrity=" + settlementIntegrity
                + " missingSlots=" + settlementMissingSlots + " unconfirmedSlots="
                + settlementUnconfirmedSlots + " backlog=" + settlementIncompleteBacklog
                + " queued=" + queuedBacklog);
        }

        private byte[] BuildSettlementPacket()
        {
            byte[] packet = new byte[SettlementHeaderSize + 4 * SettlementRecordSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgSettlement;
            packet[6] = 4;
            packet[7] = settlementReason;
            Array.Copy(BitConverter.GetBytes(settlementRevision), 0, packet, 8, 4);
            packet[12] = settlementConnectedMask;
            packet[SettlementProtocolOffset] = ProtocolRevision;
            packet[SettlementIntegrityOffset] = settlementIntegrity;
            Array.Copy(BitConverter.GetBytes(settlementFreezeTick), 0, packet,
                SettlementFreezeTickOffset, 4);
            Array.Copy(BitConverter.GetBytes(settlementCommitCut), 0, packet,
                SettlementCommitCutOffset, 8);
            Array.Copy(BitConverter.GetBytes(settlementMembershipRevision), 0, packet,
                SettlementMembershipOffset, 4);
            Array.Copy(settlementId.ToByteArray(), 0, packet, SettlementIdOffset, 16);
            Array.Copy(settlementBranch.ToByteArray(), 0, packet, SettlementBranchOffset, 16);
            // 未落地事务的**数量**也要上线：只标一位"不完整"，客户端那一侧就只能显示
            // "不完整（未落地事务 0）"——那正是这一批实测里三个客户端红掉的那两条。
            uint backlog = settlementIncompleteBacklog < 0L ? 0u
                : settlementIncompleteBacklog > uint.MaxValue ? uint.MaxValue
                : (uint)settlementIncompleteBacklog;
            Array.Copy(BitConverter.GetBytes(backlog), 0, packet, SettlementBacklogOffset, 4);
            packet[SettlementUnconfirmedOffset] = settlementUnconfirmedSlots;
            packet[SettlementMissingOffset] = settlementMissingSlots;
            Array.Copy(BitConverter.GetBytes(settlementBossesKilled), 0, packet,
                SettlementBossesOffset, 8);
            Array.Copy(BitConverter.GetBytes(settlementDurationSeconds), 0, packet,
                SettlementDurationOffset, 4);
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                int offset = SettlementHeaderSize + slot * SettlementRecordSize;
                PlayerRunStats record = settlementStats[slot];
                // 记录自带身份（R12）：离局保留的那一条按**它自己的**参与者署名，而不是按
                // "此刻谁坐在这个槽位上"。只有记录确实没身份时才回落到槽位解析。
                if (record != null && record.participantId == Guid.Empty)
                    record.participantId = settlementIdentities[slot];
                WriteRunStatsRecord(packet, offset, slot, record);
                Array.Copy(record.participantId.ToByteArray(), 0, packet,
                    offset + SettlementIdentityOffset, 16);
            }
            Array.Copy(BitConverter.GetBytes(SettlementChecksum(packet)), 0, packet,
                SettlementChecksumOffset, 4);
            return packet;
        }

        // 冻结记录集的校验和（FNV-1a，逐字节确定，四端必须一致）：ACK 把它带回来，主机据此
        // 判"这一端手里的冻结表和我的**逐字节**一样"。R12 起覆盖面从"只盖记录"扩到
        // "盖表头（校验和自身那 4 字节除外）+ 记录"，于是 freezeTick/commitCut/membership/
        // settlementId/branch/完整性标志本身也是防篡改的。
        private static uint SettlementChecksum(byte[] packet)
        {
            uint hash = 2166136261u;
            int end = SettlementHeaderSize + 4 * SettlementRecordSize;
            for (int i = 0; i < end && i < packet.Length; i++)
            {
                if (i >= SettlementChecksumOffset && i < SettlementChecksumOffset + 4) continue;
                hash ^= packet[i];
                hash *= 16777619u;
            }
            return hash;
        }

        private void HandleSettlement(byte[] packet)
        {
            if (!IsClient || packet[7] < 1 || packet[7] > 3 || (packet[12] & ~15) != 0) return;
            if (packet[SettlementProtocolOffset] != ProtocolRevision)
            {
                settlementProtocolRejected++;
                return;
            }
            uint sentChecksum = BitConverter.ToUInt32(packet, SettlementChecksumOffset);
            if (sentChecksum != SettlementChecksum(packet))
            {
                settlementChecksumRejected++;
                LogBoth("Settlement refused: record checksum mismatch (sent=" + sentChecksum
                    + " computed=" + SettlementChecksum(packet) + ")");
                return;
            }
            uint revision = BitConverter.ToUInt32(packet, 8);
            float duration = BitConverter.ToSingle(packet, SettlementDurationOffset);
            if (!IsFinite(duration) || (duration < 0f && duration != -1f)) return;
            if (revision == 0) return;
            if (finalSettlementPacket != null)
            {
                // 同一版重传：原样回 ACK。**版本前进**则是计划 14.3.5 的显式补正——收下新版，
                // 旧版作废（表头坐标、校验和、逐槽数字整张换掉），再回 ACK。
                uint previous = settlementRevision;
                int delta = unchecked((int)(revision - previous));
                if (delta < 0) return;
                if (delta == 0)
                {
                    SendSettlementAck();
                    return;
                }
            }
            Dictionary<int, PlayerRunStats> incoming = new Dictionary<int, PlayerRunStats>();
            Dictionary<int, Guid> identities = new Dictionary<int, Guid>();
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = SettlementHeaderSize + i * SettlementRecordSize;
                int slot = packet[offset];
                PlayerRunStats stats = ReadRunStatsRecord(packet, offset);
                if (slot > MaxPeers || stats == null || incoming.ContainsKey(slot)) return;
                incoming[slot] = stats;
                identities[slot] = ReadParticipantId(packet, offset + SettlementIdentityOffset);
            }
            if (incoming.Count != 4) return;
            if (finalSettlementPacket != null)
            {
                settlementCorrectionsApplied++;
                LogBoth("Settlement correction applied: revision " + settlementRevision + " -> " + revision
                    + " (superseded the frozen table)");
            }
            settlementStats.Clear();
            settlementIdentities.Clear();
            foreach (KeyValuePair<int, PlayerRunStats> pair in incoming)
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
            settlementMembershipRevision = BitConverter.ToUInt32(packet, SettlementMembershipOffset);
            settlementId = ReadParticipantId(packet, SettlementIdOffset);
            settlementBranch = ReadParticipantId(packet, SettlementBranchOffset);
            settlementIntegrity = packet[SettlementIntegrityOffset];
            settlementIncompleteBacklog = BitConverter.ToUInt32(packet, SettlementBacklogOffset);
            settlementUnconfirmedSlots = packet[SettlementUnconfirmedOffset];
            settlementMissingSlots = packet[SettlementMissingOffset];
            finalSettlementPacket = packet;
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
            settlementPending = false;
            settlementFinalized = true;
            if (settlementReason == 1) RequestCoopGameOver();
            settlementVisible = !nativeDeathPageOwnsSettlement;
            panelOpen = false;
            RecordLocalSettlementDeath();
        }

        private void RecordLocalSettlementDeath()
        {
            if (settlementDeathRecorded || settlementReason != 1) return;
            if (GameManager.Instance.CurrentLevelOverrideState != GameManager.LevelOverrideState.NONE) return;
            int slot = IsClient ? mySlot : 0;
            if ((settlementConnectedMask & (1 << slot)) == 0
                || settlementStats[slot].participantId != participantId) return;
            GameStatsManager.Instance.RegisterStatChange(TrackedStats.NUMBER_DEATHS, 1f);
            settlementDeathRecorded = true;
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
            Array.Copy(BitConverter.GetBytes(settlementRevision), 0, ack, 8, 4);
            // ACK 带回这一端**自己算出来的**校验和：主机据此判"它手里的冻结表和我的一样"。
            Array.Copy(BitConverter.GetBytes(settlementChecksum), 0, ack, 12, 4);
            // R12（计划 14.3.3）：ACK 是"某参与者确认**这一个**结算实例"，所以还要回带
            // settlementId/branch/cut——不然一条迟到的旧 ACK 会被算成对新结算的确认。
            Array.Copy(BitConverter.GetBytes(settlementCommitCut), 0, ack, SettlementAckCutOffset, 8);
            Array.Copy(settlementId.ToByteArray(), 0, ack, SettlementAckIdOffset, 16);
            Array.Copy(settlementBranch.ToByteArray(), 0, ack, SettlementAckBranchOffset, 16);
            SendRunPacket(ack, manualPeer);
        }

        // 计划 14.3.5：冻结之后"需要补正就发显式新 revision"。
        //
        // 什么算需要补正：冻结时那一批**已接纳但没落地**的事务（计划 14.3.4 的有限期限把它们留在
        // 了表外，表头因此标了"不完整"）后来真的落地了——权威端的切口因此前进。这时不去改那张
        // 冻结表，而是**再冻一次**（新的 settlementId/冻结拍/切口/revision/校验和），把新版广播出去。
        //
        // 只在"确实前进过"时发一次：`settlementCorrectionCut` 记住上一次发布时的切口，避免同一批
        // 落地反复重发；补正次数、被补上的事务数都记在计数里，夹具可以断言"补正是显式的、有界的"。
        private long settlementCorrectionsSent;
        private long settlementCorrectionsApplied;
        private long settlementCorrectionEvents;
        private long settlementCorrectionCut = -1;
        private bool settlementCorrectionPublished;
        private float settlementCorrectionResendUntil = -1f;
        private long settlementCorrectionResends;

        private void MaybePublishSettlementCorrection()
        {
            if (!settlementFinalized || settlementIncompleteBacklog <= 0) return;
            long cut = appliedHitOrdinal;
            if (settlementCorrectionPublished && cut <= settlementCorrectionCut) return;
            // 只在**这一批已接纳的事务真的落地完了**之后补正一次。第一次实跑是每落地一批就补一次
            // （实测 `20260918-111926-061`：同一秒里发了六张表 revision 455 -> 456 -> 456 …），
            // 而"还有多少没落地"要在整批走完之后才归零——于是发出去的表自己还带着旧的
            // `settlementIncompleteBacklog`，六张表互相打架，接收端只能看到最后一张的一部分。
            if (deferredHostHitCount != 0) return;
            long landed = settlementIncompleteBacklog;
            // 顺序很关键：**先**把"这些 ACK 说的是旧表"这件事作废，再让本拍的重发把它送出去。
            // `settlementAcknowledged` 在发布那一刻是满的（实测 `20260918-121101-181`：
            // `peers=3 acked=3`），不清就等于"四个端都确认过了"，补正表永远发不出去。
            settlementAcknowledged.Clear();
            settlementCorrectionResendUntil = Time.unscaledTime + 3f;
            settlementCorrectionPublished = true;
            settlementCorrectionCut = cut;
            settlementCorrectionsSent++;
            settlementCorrectionEvents += landed;
            LogBoth("Settlement correction: accepted transactions landed after the freeze - republishing"
                + " revision " + settlementRevision + " (landed=" + landed + " cut=" + cut
                + " peers=" + peers.Count + " acked=" + settlementAcknowledged.Count + ")");
            RepublishSettlement();
        }

        // 重新冻一张表：完整走一遍冻结（表头坐标、校验和、房间账），然后当成新 revision 广播。
        private void RepublishSettlement()
        {
            settlementIncompleteBacklog = 0;
            settlementIntegrity = SettlementIntegrityNow(out settlementIncompleteBacklog);
            if ((settlementIntegrity & SettlementIntegrityUnconfirmedEnds) != 0) settlementUnconfirmedFreezes++;
            settlementStats.Clear();
            settlementIdentities.Clear();
            settlementConnectedMask = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                byte[] row = new byte[StatsRecordSize];
                WriteRunStatsRecord(row, 0, slot, GetRunStats(slot));
                PlayerRunStats frozen = ReadRunStatsRecord(row, 0);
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
            settlementAcknowledged.Clear();
            // 补正表在 3 秒里每一拍重发一次，让丢包也能补上（表本身是幂等的：同一 revision 再来
            // 一次只会回一个 ACK）。
            settlementCorrectionResendUntil = Time.unscaledTime + 3f;
            finalSettlementPacket = BuildSettlementPacket();
            settlementChecksum = SettlementChecksum(finalSettlementPacket);
            settlementAckMismatch = 0;
        }

        private void HandleSettlementAck(byte[] packet, PeerHandle source)
        {
            Peer peer;
            if (!settlementFinalized || BitConverter.ToUInt32(packet, 8) != settlementRevision) return;
            uint peerChecksum = BitConverter.ToUInt32(packet, 12);
            if (peerChecksum != settlementChecksum)
            {
                settlementAckMismatch++;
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
                settlementAckIdMismatch++;
                LogBoth("Settlement ACK names another settlement: id=" + ackId.ToString("N")
                    + " branch=" + ackBranch.ToString("N") + " cut=" + ackCut + " mine="
                    + settlementCommitCut);
                return;
            }
            if (peers.TryGetValue(source, out peer)) settlementAcknowledged.Add(peer.participantId);
        }

        // 逐端位掩码 → "P3、P4"：说得出"是谁没确认"，而不是只给一个数字（§11.94 实测里客户端
        // 只能读到那一位"不完整"，连数量都看不到）。空掩码就明说"无"。
        private static string SettlementSlotMaskText(byte mask)
        {
            string text = "";
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if ((mask & (1 << slot)) == 0) continue;
                if (text.Length > 0) text += "、";
                text += "P" + (slot + 1);
            }
            return text.Length > 0 ? text : "无";
        }

        // 人读的那一句：完整 / 不完整（哪一类、多大的积压）。0、unknown、未完整数据要**分开**
        // 显示（计划 14.4），所以这里既不把它写成 0，也不把它折成一个布尔。
        private string SettlementIntegrityText(long backlog)
        {
            if (settlementIntegrity == SettlementIntegrityDrained) return "完整";
            string text = "不完整";
            if ((settlementIntegrity & SettlementIntegrityBacklogHeld) != 0)
                text += "（未落地事务 " + backlog + "）";
            if ((settlementIntegrity & SettlementIntegrityMissingEnd) != 0)
                text += "（缺端：" + SettlementSlotMaskText(settlementMissingSlots) + "）";
            if ((settlementIntegrity & SettlementIntegrityUnconfirmedEnds) != 0)
                text += "（未确认最终状态：" + SettlementSlotMaskText(settlementUnconfirmedSlots) + "）";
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
            if (runStartUnscaled < 0f) runStartUnscaled = Time.unscaledTime;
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
                if ((!settlementPending && terminalSettlementPhase == 0) || settlementFinalized || finalSettlementPacket != null
                    || !LocalVitalsReady()
                    || pendingEnemyHits.Count != 0 || pendingProjectileContacts.Count != 0) return;
                finalReadySendTimer -= dt;
                if (finalReadySendTimer <= 0f)
                {
                    finalReadySendTimer = 0.15f;
                    byte[] ready = BuildPacket(MsgFinalStatsReady, mySlot, Vector3.zero);
                    Array.Copy(BitConverter.GetBytes(localVitals.sequence), 0, ready, 8, 4);
                    SendRunPacket(ready, manualPeer);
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
                settlementSendTimer -= dt;
                if (settlementSendTimer > 0f) return;
                settlementSendTimer = 0.35f;
                // 补正之后要把**新表**送到每一端：`settlementAcknowledged` 记的是"这一端回过 ACK"，
                // 但它回的是**旧表**的 ACK——所以补正时这张集合必须清掉（`RepublishSettlement` 里做了），
                // 否则补正表只会发给"还没回过 ACK"的人，四个端手里永远停在被作废的那一版
                // （实测 `20260918-115927-485`：主机 revision 463 -> 464，三个客户端全是 463、
                // `corrections=0`）。同时补正表要在窗口内**重发几次**，不然丢一包就没有第二张。
                foreach (Peer peer in peers.Values)
                {
                    if (peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout) continue;
                    // 补正之后的 3 秒里**每一拍都重发**（丢一包也有第二张），之后回到"只发给没 ACK 的"。
                    bool resend = settlementCorrectionResendUntil > Time.unscaledTime;
                    if (resend || !settlementAcknowledged.Contains(peer.participantId))
                    {
                        SendRunPacket(finalSettlementPacket, peer.handle);
                        if (hostVictoryOutcomePackets != null)
                            foreach (byte[] outcome in hostVictoryOutcomePackets) SendWorldPacket(outcome, peer.handle);
                        if (resend) settlementCorrectionResends++;
                    }
                }
                return;
            }
            // gameOverRequested：本端已判定全灭并进入多人结算（按状态或死亡边沿），即使花名册里
            // 某一位的倒地记账还没落地，也必须开始结算，否则客户端永远等不到结算表。
            if (!settlementPending && (RosterAllDead() || gameOverRequested))
            {
                if (hostFloorLoading || teamCloneSlot != 0 || TryBeginHeroSacrifice()
                    || TryBeginTeamClone() || TryBeginGunSoulReset()) return;
                BeginSettlement(1);
            }
            if (!settlementPending) return;
            if (settlementDrainStarted >= 0f
                && Time.unscaledTime - settlementDrainStarted >= SettlementClosingSeconds)
            {
                FreezeSettlement();
                return;
            }
            // R12（计划 14.3.4）：冻结前先给**已接纳**的因果事件一个有限期限落地（命中请求的
            // 延后队列、还没收到确认的那些）。期限之内要等；期限到了就冻结，并把"这份表关于
            // 这些事是不完整的"标在表头上——不当成零，也不无限等。
            if (closingStatsRevision != statsRevision)
            {
                closingStatsRevision = statsRevision;
                closingStableSince = -1f;
                return;
            }
            bool drained = SettlementPendingBacklog() == 0;
            bool drainExpired = settlementDrainStarted >= 0f
                && Time.unscaledTime - settlementDrainStarted >= SettlementDrainSeconds;
            if (!FinalReportsReady() || (!drained && !drainExpired))
            {
                closingStableSince = -1f;
                return;
            }
            if (closingStableSince < 0f) closingStableSince = Time.unscaledTime;
            if (Time.unscaledTime - closingStableSince >= 0.5f) FreezeSettlement();
        }

        private void HideSettlement()
        {
            settlementVisible = false;
        }

        private void ToggleNetworkUi()
        {
            // 原生死亡页接管后，结算层是单向交棒；按键不能把自绘结算重新打开叠在原生页上。
            if (nativeDeathPageOwnsSettlement)
            {
                settlementVisible = false;
                return;
            }
            // 结算一冻结，这张表就是这一局的最终结果页：面板键既不能把它关掉（结果页消失），
            // 也不能再叠一层回来。实测 `20260919-051315-498`：夹具按一次面板键就把
            // `settlementVisible` 翻成 false（`settlement visible off paused=True
            // finalized=True frame=6118`），同一段 30 行之后的判据（自绘结算必须可见、
            // 且是唯一的结果界面）随即失败——同一段里两句互相矛盾的断言就是这么被拉开的。
            if (settlementFinalized) return;
            if (settlementPending) settlementVisible = !settlementVisible;
            else
            {
                panelOpen = !panelOpen;

                LogBoth("network panel " + (panelOpen ? "opened" : "closed"));
            }
        }

        private void ResetSettlement()
        {
            ResetTerminalCoordination();
            ClearSettlementIconCache();
            settlementPending = settlementFinalized = settlementVisible = false;
            settlementDeathRecorded = false;
            // 新一局重新允许显示（这一局是否交棒给原生页由全灭那一刻决定）。
            nativeDeathPageOwnsSettlement = false;
            settlementPortraits.Clear();
            settlementReason = settlementConnectedMask = 0;
            settlementRevision = closingStatsRevision = 0;
            settlementId = settlementBranch = Guid.Empty;
            settlementFreezeTick = settlementMembershipRevision = 0;
            settlementCommitCut = settlementIncompleteBacklog = 0;
            settlementBossesKilled = 0;
            settlementDurationSeconds = -1f;
            settlementIntegrity = 0;
            settlementMissingSlots = settlementUnconfirmedSlots = 0;
            settlementDrainStarted = -1f;
            closingStableSince = -1f;
            settlementSendTimer = finalReadySendTimer = 0f;
            finalSettlementPacket = null;
            settlementStats.Clear();
            settlementIdentities.Clear();
            finalReadyVitals.Clear();
            settlementAcknowledged.Clear();
            settlementScroll = Vector2.zero;
            runStartUnscaled = -1f;
            settlementView = null;
            settlementTab = 0;
            settlementSort = 0;
            settlementSortDescending = false;
            settlementSelectedSlot = -1;
        }

        // ---- R12（计划 14.4）view-model 的构建与输入摘要 ----

        private string SettlementNamesVersion()
        {
            StringBuilder text = new StringBuilder();
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                string name;
                text.Append(playerNames.TryGetValue(slot, out name) ? name : "").Append('|');
            }
            return text.ToString();
        }

        private string SettlementViewInputs()
        {
            return (settlementFinalized ? "F" : "P") + settlementRevision + ":" + settlementChecksum
                + ":" + settlementTab + ":" + settlementSort + (settlementSortDescending ? "d" : "a")
                + ":" + settlementSelectedSlot + ":" + SettlementWidthBucket()
                + ":" + settlementIntegrity + ":" + settlementIncompleteBacklog
                + ":" + participantHistory.Count + ":" + worldUnknownDamage.ToString("F1", CultureInfo.InvariantCulture)
                // 房间账也是输入：新的一笔落进某个房间（或者退场那一刻的冻结）必须触发一次重建，
                // 否则房间页签会一直显示第一笔进账时的样子。
                + ":" + roomLedgerEvents + ":" + (settlementFinalized ? settlementBossesKilled : bossesKilled)
                // 卡片数据（本局装备 id / 资源条）也是输入：`RefreshCardData` 每秒可能刷新一次，
                // 不进摘要的话视图会一直停在第一次构建时的那份（甚至是空的）装备列表上——
                // 实测 `20260918-152343-937`：实时报告 `items=4`，而断言的视图里是 `items=0`。
                + ":" + statsCardRefreshUpdates
                + ":" + SettlementNamesVersion();
        }

        // 窄窗口（计划 14.4）：宽度不够就改两行记录，不把字压小。
        private int SettlementWidthBucket()
        {
            return Screen.width < 900 ? 1 : 0;
        }

        private void SettlementEnsureView()
        {
            string inputs = SettlementViewInputs();
            if (settlementView != null && settlementView.inputs == inputs) return;
            settlementView = SettlementBuildView(inputs);
            settlementViewModelBuilds++;
        }

        private string SettlementShortName(string name)
        {
            // 一条名字最多 24 个 UTF-8 字节（8 个汉字），但表格列更窄：显示用 6 个字符，
            // 完整名字走 tooltip（计划 14.4 的"中文长名截断并保留完整 tooltip"）。
            if (string.IsNullOrEmpty(name)) return "";
            return name.Length <= 6 ? name : name.Substring(0, 6) + "…";
        }

        // 计划 14.3.7 的"参战时长"：权威端按参与者累计的在场秒数（见 `AccumulateParticipation`），
        // 接收端只显示收到的那个数。0 与"未知"分开——没有这条记录、或者记录里根本没有这一项数据时
        // 显示"未知"，真的打了 0 秒才是 0。
        private static string SettlementParticipationText(PlayerRunStats stats)
        {
            if (stats == null || stats.participation <= 0f) return "未知";
            return Mathf.FloorToInt(stats.participation).ToString(CultureInfo.InvariantCulture) + "s";
        }

        private SettlementViewModel SettlementBuildView(string inputs)
        {
            SettlementViewModel view = new SettlementViewModel();
            view.inputs = inputs;
            view.tab = settlementTab;
            view.sort = settlementSort;
            view.descending = settlementSortDescending;
            view.selectedSlot = settlementSelectedSlot;
            view.twoRow = SettlementWidthBucket() == 1;
            Dictionary<int, PlayerRunStats> table = settlementFinalized ? settlementStats : runStats;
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
                        ? (stats.damageDealt / total * 100d).ToString("0.0", CultureInfo.InvariantCulture) + "%"
                        : "未知";
                    row.kills = stats.kills.ToString(CultureInfo.InvariantCulture);
                    row.deaths = stats.deaths.ToString(CultureInfo.InvariantCulture);
                    row.revives = stats.revives.ToString(CultureInfo.InvariantCulture);
                    row.taken = SettlementNumber(stats.damageTaken);
                }
                row.participation = SettlementParticipationText(stats);
                row.state = row.known ? (row.present ? "在线" : "离线") : "未参战";
                BuildCardStats(row, stats, slot);
                view.rows.Add(row);
            }
            // 排序只在这里做一次，绘制不排序（计划 14.4 的"不在 OnGUI 每帧重建"）。
            view.rows.Sort(SettlementRowCompare);
            if (settlementSortDescending) view.rows.Reverse();
            float duration = RunDurationSeconds();
            long bossCount = settlementFinalized ? settlementBossesKilled : bossesKilled;
            view.titleLine = "本局结果　团队总伤害 " + SettlementNumber(total)
                + "　战斗时长 " + (duration < 0f ? "未知"
                    : duration.ToString("0", CultureInfo.InvariantCulture) + "s")
                + "　首领 " + bossCount.ToString(CultureInfo.InvariantCulture);
            view.summaryDamage = SettlementNumber(total);
            view.summaryDuration = duration < 0f ? "未知" : FormatDuration(duration);
            view.summaryBosses = bossCount.ToString(CultureInfo.InvariantCulture);
            view.scopeLine = "历史参与者 " + participantHistory.Count + " 人　未归属伤害 "
                + SettlementNumber(worldUnknownDamage) + "　统计范围 本局（" + settlementTabNames[settlementTab]
                + "）　数据完整性 " + (settlementPending
                    ? (SettlementPendingBacklog() > 0 ? "同步中（未落地 " + SettlementPendingBacklog() + "）" : "同步中")
                    : SettlementIntegrityText(settlementIncompleteBacklog));
            if (settlementSelectedSlot >= 0)
            {
                SettlementViewRow selected = null;
                for (int i = 0; i < view.rows.Count; i++)
                    if (view.rows[i].slot == settlementSelectedSlot) selected = view.rows[i];
                // 明细行只说"这一行是谁"：逐项数值都在表格里（窄窗口也在第二行里），
                // 把同样的数字再抄一遍只会让这一行长得放不下（§11.95 的换行反例）。
                view.detailLine = selected == null
                    ? "个人明细：无此参与者"
                    : "个人明细　" + selected.tooltip + "（槽 " + selected.slot + "）　" + selected.state
                        + "　参战时间 " + selected.participation;
            }
            else view.detailLine = "";
            // 联机页：延迟与链路质量**单独**展示，不参与任何能力排序（计划 14.4）。
            view.networkLines.Add("接收 p95 " + PerfQuantile(perfReceiveHistogram, PerfReceiveBucketMs,
                perfReceiveSamples, 0.95).ToString("0.0", CultureInfo.InvariantCulture)
                + "ms　最大 " + perfReceiveMaxMs.ToString("0.0", CultureInfo.InvariantCulture)
                + "ms　待落地命中 " + deferredHostHitCount);
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == (IsClient ? mySlot : 0))
                {
                    view.networkLines.Add("槽 " + slot + " 本端　状态 " + link
                        + "　最后收包 " + sinceLastRx.ToString("0.0", CultureInfo.InvariantCulture) + "s"
                        + "　待确认命中 " + pendingEnemyHits.Count);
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
                    view.networkLines.Add("槽 " + slot + "　未连接（座位为参与者保留）");
                    continue;
                }
                int queued = 0;
                HitHistory history;
                if (hitHistories.TryGetValue(peer, out history)) queued = history.queued.Count;
                view.networkLines.Add("槽 " + slot + "　最后收包 "
                    + (peer.lastRx >= PeerTimeout ? "超时"
                        : peer.lastRx.ToString("0.0", CultureInfo.InvariantCulture) + "s")
                    + "　待确认命中 " + queued);
            }
            BuildRoomView(view);
            return view;
        }

        // R11（计划 14.4 的"首领/房间"两个页签）：按房间、按首领记账。数据来自权威端自己的房间账
        // （`roomLedger`，冻结之后读的是冻结快照），所以这两个页签与"总览"一样是**服务端事实**，
        // 不是每个端各算一份。首领页只说得出"哪一局杀了几个"——合成 MVP 是计划明确不做的。
        private void BuildRoomView(SettlementViewModel view)
        {
            // 客户端自己**不模拟**战斗，它的房间账是空的——所以这两个页签在客户端上必须由
            // **权威端发来的数字**重建（就是"总览"那几个累计值，按房间号归位）。只有权威端
            // （以及单机）才读本机自己的房间账。
            Dictionary<string, RoomLedgerEntry> table;
            List<string> order;
            if (TryRemoteRoomLedger(out table, out order)) { }
            else
            {
                table = settlementFinalized && frozenRoomLedger != null ? frozenRoomLedger : roomLedger;
                order = settlementFinalized && frozenRoomOrder != null ? frozenRoomOrder : roomLedgerOrder;
            }
            long bossCount = settlementFinalized ? settlementBossesKilled : bossesKilled;
            view.bossLine = "本局首领 " + bossCount.ToString(CultureInfo.InvariantCulture) + " 个"
                + "　首领房记录 " + (table != null ? CountBossRooms(table) : 0) + " 个"
                + "　战斗时长 " + (RunDurationSeconds() < 0f ? "未知"
                    : RunDurationSeconds().ToString("0", CultureInfo.InvariantCulture) + "s");
            if (table == null || order == null || order.Count == 0)
            {
                // 空账和"未知"分开：这一局真的一个房间都没打过账，就说"本局还没有房间入账"。
                view.rooms.Add(new SettlementViewRoom { room = "（本局还没有房间入账）", damageText = "-" });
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
            }
            // 首领页的控制行：每个打过首领的房间一行（没杀到首领就说 0，不拿"未知"冒充）。
            if (bossCount > 0)
                for (int i = 0; i < view.rooms.Count; i++)
                    if (view.rooms[i].bosses > 0)
                        view.bossLines.Add(view.rooms[i].room + "　首领 " + view.rooms[i].bosses
                            + "　该房间伤害 " + view.rooms[i].damageText
                            + "　该房间击杀 " + view.rooms[i].kills);
            else
                view.bossLines.Add("本局没有首领被击杀（首领房记录仍单独列出）");
        }

        // 客户端侧的房间账：结算表的每个角色记录里带**它当时的房间名**（见 `RoomLedgerRecords`），
        // 客户端把收到的（房间，伤害，击杀）按房间名归并，于是房间页签在四个端说的是同一件事。
        // 首领数也随记录走：权威端把自己那一局数到的值原样带走。
        private readonly Dictionary<string, RoomLedgerEntry> remoteRoomLedger =
            new Dictionary<string, RoomLedgerEntry>(StringComparer.Ordinal);
        private readonly List<string> remoteRoomOrder = new List<string>();
        private long remoteRoomLedgerRevision = -1;
        private int remoteBossesKilled;

        private bool TryRemoteRoomLedger(out Dictionary<string, RoomLedgerEntry> table,
            out List<string> order)
        {
            table = null;
            order = null;
            if (!IsClient || !settlementFinalized) return false;
            RebuildRemoteRoomLedger();
            table = remoteRoomLedger;
            order = remoteRoomOrder;
            return remoteRoomLedger.Count > 0;
        }

        private void RebuildRemoteRoomLedger()
        {
            if (remoteRoomLedgerRevision == settlementRevision && remoteRoomLedger.Count > 0) return;
            remoteRoomLedger.Clear();
            remoteRoomOrder.Clear();
            remoteBossesKilled = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerRunStats stats;
                if (!settlementStats.TryGetValue(slot, out stats) || stats == null) continue;
                if (stats.bosses > remoteBossesKilled) remoteBossesKilled = stats.bosses;
                List<RoomLedgerShare> shares = stats.rooms;
                if (shares == null) continue;
                for (int i = 0; i < shares.Count; i++)
                {
                    RoomLedgerShare share = shares[i];
                    if (share == null || string.IsNullOrEmpty(share.room)) continue;
                    RoomLedgerEntry entry;
                    if (!remoteRoomLedger.TryGetValue(share.room, out entry))
                    {
                        entry = new RoomLedgerEntry();
                        entry.room = share.room;
                        remoteRoomLedger[share.room] = entry;
                        remoteRoomOrder.Add(share.room);
                    }
                    entry.damage += share.damage;
                    entry.kills += share.kills;
                    entry.bosses += share.bosses;
                }
            }
            remoteRoomLedgerRevision = settlementRevision;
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
                    .Append(items.Length == 0 ? "0" : items.Split(',').Length.ToString(CultureInfo.InvariantCulture))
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
            stats.cardItemsText = items;
            stats.cardItems.Clear();
            if (items.Length == 0) return;
            string[] parts = items.Split(',');
            for (int i = 0; i < parts.Length && i < StatsMaxCardItems; i++)
            {
                int id;
                if (int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                    && id > 0 && !stats.cardItems.Contains(id))
                    stats.cardItems.Add(id);
            }
        }

        private readonly StringBuilder cardRefreshDiag = new StringBuilder();

        // 这一槽的装备是从哪条来源读出来的（诊断用；与 `CheckpointCardItems` 的优先级一致）。
        private string CardItemsSourceOf(int slot)
        {
            try
            {
                List<int> local = LocalPlayerItems(slot);
                if (local != null && local.Count > 0) return "local";
                List<int> native = NativePlayerItems(slot);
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
        private static string CardItemsText(List<int> items)
        {
            if (items == null || items.Count == 0) return "";
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] <= 0) continue;
                if (text.Length > 0) text.Append(',');
                text.Append(items[i].ToString(CultureInfo.InvariantCulture));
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
        private List<int> CheckpointCardItems(int slot)
        {
            List<int> items = LocalPlayerItems(slot);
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
        private List<int> NativePlayerItems(int slot)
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
            List<int> items = new List<int>();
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

        private static List<int> RecoveryInventoryItems(RecoveryInventory inventory)
        {
            List<int> items = new List<int>();
            // `RecoveryEquipment` 包着一份 `PickupState`，pickup id 在那里（与 `NetPickup` 同一份定义）。
            for (int i = 0; i < inventory.guns.Count; i++)
                AddRecoveryItem(items, inventory.guns[i]);
            for (int i = 0; i < inventory.passives.Count; i++)
                AddRecoveryItem(items, inventory.passives[i]);
            for (int i = 0; i < inventory.actives.Count; i++)
                AddRecoveryItem(items, inventory.actives[i]);
            return items;
        }

        private static void AddRecoveryItem(List<int> items, RecoveryEquipment equipment)
        {
            if (equipment == null || equipment.state == null || equipment.state.pickupId <= 0) return;
            if (!items.Contains(equipment.state.pickupId)) items.Add(equipment.state.pickupId);
        }

        // 本机玩家（权威端自己那一张卡）的真实装备：直接读原生对象，不经过 checkpoint。
        private List<int> LocalPlayerItems(int slot)
        {
            // 本机玩家那一张卡：枪在 `inventory.AllGuns` 上，被动/主动在 `PlayerController` 上
            // （两个 List 是控制器自己的字段，不在 inventory 里）。
            if (slot != 0 && slot != (IsClient ? mySlot : 0)) return null;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            if (player == null || player.inventory == null) return null;
            List<int> items = new List<int>();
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
            return (vitals == null ? "?" : vitals.health.ToString("0.#", CultureInfo.InvariantCulture))
                + "|" + (inventory == null && vitals == null ? "?"
                    : (inventory != null ? inventory.armor.ToString("0.#", CultureInfo.InvariantCulture)
                        : (vitals != null ? vitals.armor.ToString("0.#", CultureInfo.InvariantCulture) : "?")))
                + "|" + (inventory == null ? "?" : inventory.keys.ToString(CultureInfo.InvariantCulture))
                + "|" + (inventory == null ? "?" : inventory.currency.ToString(CultureInfo.InvariantCulture))
                + "|" + (inventory == null ? "?" : inventory.blanks.ToString(CultureInfo.InvariantCulture));
        }

        private static int CountBossRooms(Dictionary<string, RoomLedgerEntry> table)
        {
            int count = 0;
            foreach (KeyValuePair<string, RoomLedgerEntry> pair in table)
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
            row.badge = "击杀 " + stats.kills.ToString(CultureInfo.InvariantCulture);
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
            row.bossKills = bossKills.ToString(CultureInfo.InvariantCulture);
            row.statLabels.Add("造成伤害");
            row.statValues.Add(row.damage);
            row.statNumbers.Add(stats.damageDealt);
            row.statLabels.Add("承受伤害");
            row.statValues.Add(row.taken);
            row.statNumbers.Add(stats.damageTaken);
            row.statLabels.Add("对首领伤害");
            row.statValues.Add(row.bossDamage);
            row.statNumbers.Add(bossDamage > 0d ? bossDamage : double.NaN);
            row.statLabels.Add("击杀魔物");
            row.statValues.Add(row.kills);
            row.statNumbers.Add(stats.kills);
            row.statLabels.Add("倒地次数");
            row.statValues.Add(row.deaths);
            row.statNumbers.Add(stats.deaths);
            row.statLabels.Add("救援次数");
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
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ? value : -1d;
        }

        // ---- R12（计划 14.4）面板上的按键命令（夹具也走同一条路） ----

        private void SettlementCycleSort()
        {
            settlementSort = (settlementSort + 1) % SettlementSortCount;
            // 指标排序默认从大到小；回到"槽位顺序"时回到升序（计划 14.4 的"恢复 slot 顺序"）。
            settlementSortDescending = settlementSort != 0;
        }

        private void SettlementToggleSortDirection()
        {
            settlementSortDescending = !settlementSortDescending;
        }

        private void SettlementRestoreSlotOrder()
        {
            settlementSort = 0;
            settlementSortDescending = false;
        }

        private void SettlementCycleTab()
        {
            settlementTab = (settlementTab + 1) % settlementTabNames.Length;
        }

        private void SettlementSelectSlot(int delta)
        {
            SettlementEnsureView();
            if (settlementView == null || settlementView.rows.Count == 0) return;
            int index = 0;
            for (int i = 0; i < settlementView.rows.Count; i++)
                if (settlementView.rows[i].slot == settlementSelectedSlot) index = i;
            index = (index + delta + settlementView.rows.Count) % settlementView.rows.Count;
            settlementSelectedSlot = settlementView.rows[index].slot;
        }

        // 表格里每一格的文字都按真实 GUIStyle 量过一遍：被矩形切掉的最大像素数（0 = 一处都没切）。
        // 没有这项就只能靠肉眼看截图，而"救援 1 只剩一个救"这类切口在缩略图里根本看不出来。
        private float settlementCellOverflowPx;
        private void SettlementMeasureCell(string text, float budget, GUIStyle style)
        {
            float width = style.CalcSize(new GUIContent(text)).x;
            if (width - budget > settlementCellOverflowPx) settlementCellOverflowPx = width - budget;
        }

        private static string SettlementNumber(double value)
        {
            return value < 100000d ? value.ToString("0.#", CultureInfo.InvariantCulture)
                : value.ToString("0.##e+0", CultureInfo.InvariantCulture);
        }

        // 面板按键（计划 14.4 的"排序与恢复 slot 顺序、页签、个人明细"）：键盘命令与夹具
        // 调的是同一组方法，所以夹具量到的就是玩家能按到的东西。
        private void SettlementPanelKeys()
        {
            if (Input.GetKeyDown(KeyCode.S)) SettlementCycleSort();
            if (Input.GetKeyDown(KeyCode.D)) SettlementToggleSortDirection();
            if (Input.GetKeyDown(KeyCode.R)) SettlementRestoreSlotOrder();
            if (Input.GetKeyDown(KeyCode.T)) SettlementCycleTab();
            if (Input.GetKeyDown(KeyCode.LeftArrow)) SettlementSelectSlot(-1);
            if (Input.GetKeyDown(KeyCode.RightArrow)) SettlementSelectSlot(1);
            // R11（用户 2026-09-18）：**原版结算页**上的队友切换。方向键已经被上面这套自绘面板
            // 用掉了（改键会让既有夹具与玩家的肌肉记忆一起失效），所以这里用 Q/E：
            // 结算页开着时任一下都会被本功能吃掉，页没开时原样放行、不影响玩法。
            if (Input.GetKeyDown(KeyCode.Q)) HandleDeathSummarySwitch(-1);
            if (Input.GetKeyDown(KeyCode.E)) HandleDeathSummarySwitch(1);
        }

        // 参考图那种"每人一张卡片"的排版（用户 2026-09-18 的需求）。一张卡片里从上到下：
        // 名条（名字 + 徽章）、六个统计格（两列三行）、道具图标网格、底部资源条。
        // 没有真实来源的格子留空（不显示 0，也不编数字）。
        private const float CardWidth = 190f, CardHeight = 336f, CardGap = 10f;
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

        private readonly Dictionary<int, SettlementIcon> settlementIcons = new Dictionary<int, SettlementIcon>();
        private readonly Dictionary<int, SettlementIcon> settlementRuntimeWeaponIcons =
            new Dictionary<int, SettlementIcon>();
        private readonly HashSet<int> settlementIconMissing = new HashSet<int>();
        private readonly HashSet<int> settlementIconDiagLogged = new HashSet<int>();
        private GameObject settlementIconStage;
        private Camera settlementIconCamera;
        private Material settlementIconDisplayMaterial;
        private long settlementIconNativeRenders;
        private long settlementIconNativeRenderFailures;
        private long settlementIconMaterialNormalizations;
        private long settlementIconsDrawn, settlementIconsMissing;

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
            settlementIconMissing.Clear();
            if (settlementIconStage != null) UnityEngine.Object.Destroy(settlementIconStage);
            if (settlementIconCamera != null) UnityEngine.Object.Destroy(settlementIconCamera.gameObject);
            if (settlementIconDisplayMaterial != null)
                UnityEngine.Object.Destroy(settlementIconDisplayMaterial);
            settlementIconStage = null;
            settlementIconCamera = null;
            settlementIconDisplayMaterial = null;
        }

        private string PickupDisplayName(int pickupId)
        {
            try
            {
                PickupObject source = PickupObjectDatabase.GetById(pickupId);
                if (source != null)
                {
                    string name = source.name;
                    if (!string.IsNullOrEmpty(name))
                    {
                        int clone = name.IndexOf("(Clone)", StringComparison.OrdinalIgnoreCase);
                        if (clone > 0) name = name.Substring(0, clone);
                        return name.Length > 7 ? name.Substring(0, 7) : name;
                    }
                }
            }
            catch (Exception) { }
            return "ID" + pickupId.ToString(CultureInfo.InvariantCulture);
        }

        private Rect FitSettlementIcon(Rect cell, SettlementIcon icon)
        {
            if (icon == null || icon.aspect <= 0.01f) return cell;
            float availableWidth = cell.width - 4f;
            float availableHeight = cell.height - 13f;
            float width = availableWidth;
            float height = width / icon.aspect;
            if (height > availableHeight)
            {
                height = availableHeight;
                width = height * icon.aspect;
            }
            return new Rect(cell.x + (cell.width - width) * 0.5f,
                cell.y + 1f + (availableHeight - height) * 0.5f, width, height);
        }

        private void DrawPickupIcon(int pickupId, Rect cell)
        {
            SettlementIcon icon;
            // 运行时 Gun/远端 descriptor 是武器的最高优先级；数据库模板只作为被动/主动
            // 图标或运行时资源缺失时的回退。否则武器会被错误地解析成通用 pistol_small。
            if (settlementRuntimeWeaponIcons.TryGetValue(pickupId, out icon)
                && icon != null && icon.texture != null)
            {
                // use the captured native gun resource
            }
            else if (!settlementIconMissing.Contains(pickupId)
                && !settlementIcons.TryGetValue(pickupId, out icon))
            {
                icon = ResolvePickupIcon(pickupId);
                settlementIcons[pickupId] = icon;
                if (icon == null) settlementIconMissing.Add(pickupId);
            }
            else settlementIcons.TryGetValue(pickupId, out icon);
            Color before = GUI.color;
            // 原版 InitializeDeathPageRight 给每个 tk2dClippedSprite 放进 ScrollItemsPanel；
            // 格子底对应 GameUIAtlas 的 item_box_bg_01。自绘页直接复用这一张原版底图，
            // 而不是再造一个黑色矩形。
            if (nativeItemTexture != null)
            {
                GUI.color = Color.white;
                GUI.DrawTextureWithTexCoords(cell, nativeItemTexture, nativeItemUv, true);
            }
            else
            {
                GUI.color = icon != null && icon.texture != null
                    ? new Color(0.16f, 0.13f, 0.14f, 0.96f)
                    : new Color(0.31f, 0.24f, 0.20f, 0.96f);
                GUI.DrawTexture(cell, Texture2D.whiteTexture);
            }
            GUI.color = before;
            if (icon == null || icon.texture == null)
            {
                settlementIconsMissing++;
                GUI.Label(cell, PickupDisplayName(pickupId), CardCellStyle(0.72f, new Color(1f, 0.88f, 0.62f)));
                return;
            }
            try
            {
                Rect iconRect = FitSettlementIcon(cell, icon);
                Matrix4x4 oldMatrix = GUI.matrix;
                Color iconColor = GUI.color;
                GUI.color = Color.white;
                if (icon.rotateClockwise) GUIUtility.RotateAroundPivot(-90f, iconRect.center);
                GUI.DrawTextureWithTexCoords(iconRect, icon.texture, icon.uv, true);
                GUI.matrix = oldMatrix;
                GUI.color = iconColor;
                settlementIconsDrawn++;
                // 即使图标本身是深色/低对比度，也在底部给出真实装备名；不会再出现“有格子但看不出内容”。
                GUI.color = new Color(0.04f, 0.03f, 0.04f, 0.78f);
                GUI.DrawTexture(new Rect(cell.x, cell.y + cell.height - 11f, cell.width, 11f), Texture2D.whiteTexture);
                GUI.color = before;
                GUI.Label(new Rect(cell.x + 1f, cell.y + cell.height - 14f,
                    cell.width - 2f, 14f), PickupDisplayName(pickupId), PickupNameStyle());
            }
            catch (Exception)
            {
                settlementIconsMissing++;
                GUI.Label(cell, PickupDisplayName(pickupId), CardCellStyle(0.72f, Color.white));
            }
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
                if (settlementIconCamera == null)
                {
                    GameObject cameraObject = new GameObject("EtgmSettlementIconCamera");
                    cameraObject.hideFlags = HideFlags.HideAndDontSave;
                    settlementIconCamera = cameraObject.AddComponent<Camera>();
                    settlementIconCamera.enabled = false;
                    settlementIconCamera.orthographic = true;
                    settlementIconCamera.clearFlags = CameraClearFlags.SolidColor;
                    settlementIconCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                    settlementIconCamera.cullingMask = 1 << 31;
                    settlementIconCamera.useOcclusionCulling = false;
                    settlementIconCamera.allowHDR = false;
                    settlementIconCamera.allowMSAA = false;
                    cameraObject.transform.position = new Vector3(0f, 0f, -10f);
                    cameraObject.transform.rotation = Quaternion.identity;
                }
                if (settlementIconStage == null)
                {
                    settlementIconStage = new GameObject("EtgmSettlementIconSprite");
                    settlementIconStage.hideFlags = HideFlags.HideAndDontSave;
                    settlementIconStage.layer = 31;
                }
                return true;
            }
            catch (Exception e)
            {
                settlementIconNativeRenderFailures++;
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
                    if (settlementIconDisplayMaterial != null)
                        UnityEngine.Object.Destroy(settlementIconDisplayMaterial);
                    renderer.material = clean;
                    settlementIconDisplayMaterial = clean;
                    settlementIconMaterialNormalizations++;
                    return;
                }
                source = renderer.material;
                if (settlementIconDisplayMaterial != null && settlementIconDisplayMaterial != source)
                    UnityEngine.Object.Destroy(settlementIconDisplayMaterial);
                settlementIconDisplayMaterial = source;
                if (source.HasProperty("_Color")) source.SetColor("_Color", Color.white);
                if (source.HasProperty("_TintColor")) source.SetColor("_TintColor", Color.white);
                if (source.HasProperty("_Saturation")) source.SetFloat("_Saturation", 1f);
                if (source.HasProperty("_Desaturation")) source.SetFloat("_Desaturation", 0f);
                if (source.HasProperty("_EmissionColor")) source.SetColor("_EmissionColor", Color.black);
                if (source.HasProperty("_EmissiveColor")) source.SetColor("_EmissiveColor", Color.black);
                if (source.HasProperty("_EmissivePower")) source.SetFloat("_EmissivePower", 0f);
                settlementIconMaterialNormalizations++;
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
                tk2dClippedSprite sprite = settlementIconStage.GetComponent<tk2dClippedSprite>();
                if (sprite == null)
                {
                    sprite = tk2dBaseSprite.AddComponent<tk2dClippedSprite>(settlementIconStage,
                        collection, spriteId);
                }
                else
                {
                    sprite.SetSprite(collection, spriteId);
                    sprite.scale = Vector3.one;
                    sprite.Build();
                }
                settlementIconStage.layer = 31;
                settlementIconStage.transform.localScale = Vector3.one;
                settlementIconStage.transform.localRotation = Quaternion.identity;
                sprite.color = Color.white;
                sprite.ignoresTiltworldDepth = true;
                MeshRenderer renderer = settlementIconStage.GetComponent<MeshRenderer>();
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
                settlementIconStage.transform.position = new Vector3(-untrimmed.center.x,
                    -untrimmed.center.y, 0f);
                settlementIconCamera.aspect = renderWidth / (float)renderHeight;
                settlementIconCamera.orthographicSize = height * 0.5f * 1.08f;
                settlementIconCamera.targetTexture = target;
                settlementIconCamera.Render();

                icon = new SettlementIcon();
                icon.texture = target;
                icon.renderedTexture = target;
                icon.uv = new Rect(0f, 0f, 1f, 1f);
                icon.aspect = aspect;
                icon.rotateClockwise = false;
                settlementIconNativeRenders++;
                return icon;
            }
            catch (Exception e)
            {
                settlementIconNativeRenderFailures++;
                LogBoth("Settlement native icon render failed: " + e.GetType().Name + " " + e.Message);
                return null;
            }
            finally
            {
                if (settlementIconCamera != null) settlementIconCamera.targetTexture = null;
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
                        if (icon != null) settlementRuntimeWeaponIcons[gun.PickupObjectId] = icon;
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
                    if (icon != null) settlementRuntimeWeaponIcons[peer.remoteGunId] = icon;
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
            if (!settlementIconDiagLogged.Contains(pickupId))
            {
                settlementIconDiagLogged.Add(pickupId);
                StringBuilder uvText = new StringBuilder();
                for (int i = 0; i < 4; i++)
                {
                    if (i > 0) uvText.Append(";");
                    uvText.Append(definition.uvs[i].x.ToString("0.0000", CultureInfo.InvariantCulture))
                        .Append(",").Append(definition.uvs[i].y.ToString("0.0000", CultureInfo.InvariantCulture));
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
            if (settlementView == null) return;
            for (int i = 0; i < settlementView.rows.Count; i++)
            {
                List<int> items = settlementView.rows[i].items;
                for (int j = 0; j < items.Count; j++)
                {
                    int pickupId = items[j];
                    SettlementIcon icon;
                    if (settlementRuntimeWeaponIcons.TryGetValue(pickupId, out icon)
                        && icon != null && icon.texture != null) continue;
                    if (settlementIcons.ContainsKey(pickupId) || settlementIconMissing.Contains(pickupId)) continue;
                    icon = ResolvePickupIcon(pickupId);
                    settlementIcons[pickupId] = icon;
                    if (icon == null) settlementIconMissing.Add(pickupId);
                }
            }
        }

        // 卡片内的文字样式：字号跟着卡片缩放走，但**下限 11**——再小就不可读。
        // 卡片内不走逐字字形（`NativeText`）：那条路在这一处调用栈位置拿不到可用的
        // GUI 绘制状态，64 次调用全部"成功"却一个像素都没落地（实测 `20260918-162605-928`，
        // 截图里卡片内无字）。面板其余部分的逐字字形是好的，所以只在这里换成标签。

        // P5-27（用户要求 2026-09-20）：结算页的字号也必须随分辨率走。
        // 原先 `title=20 / head=13 / cell=14 / pickupName=9` 是**写死**的，而且标题那行还把刚取到的
        // 原生字号立刻覆盖掉（旧 :3051-3052 相邻两行自相矛盾）。这里统一按屏幕高度缩放，并缓存上次的
        // 比例 —— 分辨率变化时把已建好的样式置空，让它们按新比例重建。
        private float settlementPanelScale = -1f;

        private float SettlementPanelScale()
        {
            float wanted = Mathf.Clamp(Screen.height / 1080f, 1f, 2.25f);
            if (Mathf.Abs(wanted - settlementPanelScale) > 0.001f)
            {
                settlementPanelScale = wanted;
                settlementTitleStyle = null;
                settlementHeadStyle = null;
                settlementCellStyle = null;
                settlementNameStyle = null;
                settlementPickupNameStyle = null;
            }
            return Mathf.Clamp(settlementPanelScale, 1f, 2.25f);
        }

        private GUIStyle CardCellStyle(float zoom, Color color)
        {
            if (settlementCardCellStyles == null) settlementCardCellStyles = new Dictionary<int, GUIStyle>();
            int key = Mathf.RoundToInt(Mathf.Clamp(zoom, 0.5f, 1.5f) * 100f);
            GUIStyle style;
            if (!settlementCardCellStyles.TryGetValue(key, out style) || style == null)
            {
                style = new GUIStyle(GUI.skin.label);
                style.fontSize = Mathf.Max(11, Mathf.RoundToInt(14f * zoom));
                style.alignment = TextAnchor.UpperLeft;
                style.clipping = TextClipping.Clip;
                style.wordWrap = false;
                settlementCardCellStyles[key] = style;
            }
            style.normal.textColor = color;
            return style;
        }

        private Dictionary<int, GUIStyle> settlementCardCellStyles;
        private GUIStyle settlementPickupNameStyle;

        private GUIStyle PickupNameStyle()
        {
            float panelScale = SettlementPanelScale();
            if (settlementPickupNameStyle == null)
            {
                settlementPickupNameStyle = new GUIStyle(GUI.skin.label);
                settlementPickupNameStyle.fontSize = Mathf.Max(1, Mathf.RoundToInt(9f * panelScale));
                settlementPickupNameStyle.alignment = TextAnchor.LowerCenter;
                settlementPickupNameStyle.clipping = TextClipping.Clip;
                settlementPickupNameStyle.wordWrap = false;
            }
            settlementPickupNameStyle.normal.textColor = new Color(1f, 0.86f, 0.58f);
            return settlementPickupNameStyle;
        }

        private PlayerRunStats RowStatsOf(SettlementViewRow row)
        {
            PlayerRunStats stats;
            Dictionary<int, PlayerRunStats> table = settlementFinalized ? settlementStats : runStats;
            return table.TryGetValue(row.slot, out stats) ? stats : null;
        }

        // `zoom` 把卡片坐标系（未缩放像素）映射到屏幕：**不使用 `GUI.matrix`**。
        // 实测 `20260918-154419-467`：矩阵方案下 `DrawTextureWithTexCoords`（逐字画字形用的就是它）
        // 与矩阵变换叠加后矩形算错——几何（格子、描边、图标，走 `DrawTexture`）缩放正常、
        // 字形却整个消失：`nativeTextDrawn` 还在涨，屏幕上一个字都没有。
        // 所以缩放改成显式参数，每个矩形自己乘，两条绘制路径用同一套算术。
        private void DrawSettlementCard(SettlementViewRow row, float x, float y, float width, float zoom)
        {
            // `x`/`y` 是**屏幕绝对坐标**（调用方已经把 origin 算好了），不能再乘 zoom——
            // 早先这里对 y 也乘了一次，卡片就被整体挪到视口上方去了（实测 `20260918-161039-572`：
            // 诊断里 `at=273,228 fit=413x176` 明明在框内，截图上卡片却只在顶部一条）。
            // 乘 zoom 的只有**卡片内部的相对尺寸**。
            float cardH = CardHeight * zoom;
            width = width * zoom;
            Color before = GUI.color;
            // 卡面：原版结算页的纸张比例与深色边线，底图取不到时也必须保持可读，
            // 不能退化成黑色方块。原版书页素材仍用于可用时的装饰条，纸面本身用 EtG
            // 的灰米色与深棕描边重建，保证书没有被打开时四张卡仍然完整可见。
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(x + 4f * zoom, y + 5f * zoom, width, cardH), Texture2D.whiteTexture);
            GUI.color = row.slot == mySlot ? new Color(0.93f, 0.86f, 0.66f, 1f)
                : new Color(0.84f, 0.80f, 0.68f, 1f);
            GUI.DrawTexture(new Rect(x, y, width, cardH), Texture2D.whiteTexture);
            // 原版 Ammonomicon 页面作为低透明度纸纹叠层；底色和边框仍由本卡控制，
            // 这样既能保留 EtG 的书页纹理，又不会像直接拉伸整张页面那样压暗文字和装备。
            SettlementChromeSprite pageTexture;
            if (TryChrome(ChromeCardBackground, out pageTexture))
            {
                GUI.color = row.slot == mySlot ? new Color(1f, 0.94f, 0.70f, 0.18f)
                    : new Color(1f, 0.98f, 0.82f, 0.13f);
                GUI.DrawTextureWithTexCoords(new Rect(x + 2f * zoom, y + 2f * zoom,
                    width - 4f * zoom, cardH - 4f * zoom), pageTexture.texture, pageTexture.uv, true);
            }
            GUI.color = new Color(0.16f, 0.12f, 0.12f, 1f);
            GUI.DrawTexture(new Rect(x, y, width, 2f * zoom), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x, y + cardH - 2f * zoom, width, 2f * zoom), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x, y, 2f * zoom, cardH), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x + width - 2f * zoom, y, 2f * zoom, cardH), Texture2D.whiteTexture);
            GUI.color = row.slot == mySlot ? new Color(0.76f, 0.55f, 0.20f, 1f)
                : new Color(0.32f, 0.30f, 0.28f, 1f);
            GUI.DrawTexture(new Rect(x + 5f * zoom, y + 5f * zoom, 22f * zoom, 2f * zoom), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x + 5f * zoom, y + 5f * zoom, 2f * zoom, 22f * zoom), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x + width - 27f * zoom, y + 5f * zoom, 22f * zoom, 2f * zoom), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x + width - 7f * zoom, y + 5f * zoom, 2f * zoom, 22f * zoom), Texture2D.whiteTexture);
            GUI.color = before;
            // 名条：完整名字在 tooltip 里（长中文名截断的规矩不变）。有原生字模就用原生字形画，
            // 没有就退回 GUIStyle（老路径仍然可用）。
            // 角色图（游戏自己的角色 sprite）：画在名条右侧，与参考图的"右上角立绘"同一个位置。
            // 名条底：原版那两条仿纸带（`Tape Line One/Two`）就是干这个用的。
            // 名条：黑色纸带是原版角色选择/结算画面的共同语汇；有原版纸带就贴原版，
            // 取不到时用同样比例的深色丝带，不让名字漂在背景上。
            SettlementChromeSprite banner;
            if (TryChrome(ChromeBanner, out banner))
            {
                GUI.color = new Color(0.18f, 0.13f, 0.13f, 0.96f);
                GUI.DrawTextureWithTexCoords(new Rect(x + 6f * zoom, y + 56f * zoom,
                    width - 12f * zoom, 22f * zoom), banner.texture, banner.uv);
            }
            else
            {
                GUI.color = new Color(0.10f, 0.075f, 0.09f, 0.98f);
                GUI.DrawTexture(new Rect(x + 6f * zoom, y + 56f * zoom,
                    width - 12f * zoom, 22f * zoom), Texture2D.whiteTexture);
                GUI.color = new Color(0.76f, 0.55f, 0.22f, 0.95f);
                GUI.DrawTexture(new Rect(x + 12f * zoom, y + 56f * zoom,
                    width - 24f * zoom, 1f * zoom), Texture2D.whiteTexture);
            }
            GUI.color = before;
            float portraitSize = 78f * zoom;
            DrawCardPortrait(row, new Rect(x + (width - portraitSize) * 0.5f, y + 3f * zoom,
                portraitSize, 72f * zoom));
            Color nameColor = row.slot == mySlot ? new Color(1f, 0.78f, 0.30f) : new Color(0.94f, 0.92f, 0.98f);
            GUI.Label(new Rect(x + (10f * zoom), y + (77f * zoom), width - (20f * zoom), (18f * zoom)),
                new GUIContent(row.label, row.tooltip + "（槽 " + row.slot + "）"),
                CardCellStyle(zoom, nameColor));
            Color stateColor = new Color(0.26f, 0.22f, 0.22f);
            PlayerRunStats portraitStats = RowStatsOf(row);
            string roleLine = portraitStats == null || portraitStats.character == 255
                ? row.badge
                : ShortNameOf((byte)portraitStats.character) + "　·　" + row.badge;
            GUI.Label(new Rect(x + (10f * zoom), y + (97f * zoom), width - (20f * zoom), (18f * zoom)),
                roleLine, CardCellStyle(zoom, stateColor));
            // 六个统计项改成 EtG 纸卡里的双列信息栏：只保留细分隔线和文字，不再画六个
            // 大块深色矩形。这样信息仍然清楚，但卡片不再像一组空方块。
            float gridTop = y + (116f * zoom);
            float cellW = (width - 24f * zoom) / 2f;
            for (int i = 0; i < row.statLabels.Count && i < 6; i++)
            {
                float cx = x + (8f * zoom) + (i % 2) * (cellW + (8f * zoom));
                float cy = gridTop + (i / 2) * (38f * zoom);
                GUI.color = new Color(0.32f, 0.24f, 0.17f, 0.55f);
                GUI.DrawTexture(new Rect(cx, cy + 34f * zoom, cellW, 1f * zoom), Texture2D.whiteTexture);
                GUI.color = before;
                GUI.Label(new Rect(cx, cy, cellW, 19f * zoom), row.statValues[i],
                    CardCellStyle(zoom, new Color(0.20f, 0.13f, 0.08f)));
                GUI.Label(new Rect(cx, cy + 17f * zoom, cellW, 17f * zoom), row.statLabels[i],
                    CardCellStyle(zoom, new Color(0.40f, 0.30f, 0.20f)));
            }
            // 本局装备数据仍保留在冻结记录和协议中，但暂不在卡片上显示；装备图标渲染
            // 先下线，避免未解决的 atlas/shader 颜色问题影响整张结算卡。
            // 底部资源条：只有真的有那一份数据时才画（`hasResources` 为假就整条留空）。
            float footTop = y + cardH - 26f * zoom;
            if (row.hasResources)
            {
                StringBuilder foot = new StringBuilder();
                if (row.healthLine.Length > 0) foot.Append("生命 ").Append(row.healthLine).Append("　");
                if (row.armorLine.Length > 0) foot.Append("护甲 ").Append(row.armorLine).Append("　");
                if (row.keysLine.Length > 0) foot.Append("钥匙 ").Append(row.keysLine).Append("　");
                if (row.currencyLine.Length > 0) foot.Append("金币 ").Append(row.currencyLine).Append("　");
                if (row.blanksLine.Length > 0) foot.Append("Blank ").Append(row.blanksLine);
                string footText = foot.ToString();
                GUI.Label(new Rect(x + (8f * zoom), footTop, width - (16f * zoom), (20f * zoom)),
                    footText, CardCellStyle(zoom, new Color(0.86f, 0.84f, 0.74f)));
            }
            else
            {
                string footText = "参战 " + row.participation;
                GUI.Label(new Rect(x + (8f * zoom), footTop, width - (16f * zoom), (20f * zoom)),
                    footText, CardCellStyle(zoom, new Color(0.86f, 0.84f, 0.74f)));
            }
        }

        // 卡片排版：四张一排，按比例缩到取景框里（参考图那种"一屏看全"）。
        // **不渲染到贴图**：这一段跑在 `OnGUI` 里面，中途 `SetRenderTarget` 会打断 IMGUI 自己的
        // 批处理，这期间所有 `GUI.*` 调用都被丢掉——实测就是"卡片全是空框"（`20260918-142257-639`
        // 的 960 截图与 `probe=[0/576]` 同时出现，而 `nativeTextDrawn` 还在涨：字形调用发生了、
        // 像素没落下来）。所以直接画在屏幕上，只是把整体位置与缩放算好。
        private void DrawSettlementCards(Rect viewport, SettlementViewModel view)
        {
            int cards = view.rows.Count;
            if (cards <= 0) return;
            float contentW = cards * CardWidth + (cards - 1) * CardGap;
            float contentH = CardHeight;
            float scale = Mathf.Min(1f, (viewport.width - 4f) / contentW, (viewport.height - 4f) / contentH);
            float fitW = contentW * scale, fitH = contentH * scale;
            float originX = viewport.x + (viewport.width - fitW) * 0.5f;
            float originY = viewport.y + (viewport.height - fitH) * 0.5f;
            // **不用 `GUI.matrix`**：改矩阵会让逐字画字形的 `DrawTextureWithTexCoords` 算错矩形，
            // 几何缩放正常而字整个不见（实测 `20260918-154419-467` 的截图：格子、描边、真实道具
            // 图标都在，一个汉字都没有）。缩放改成一个显式系数，卡片内部每个矩形自己乘，
            // 两条绘制路径（`DrawTexture` 与 `DrawTextureWithTexCoords`）用同一套算术。
            for (int i = 0; i < cards; i++)
                DrawSettlementCard(view.rows[i], originX + i * (CardWidth + CardGap) * scale,
                    originY, CardWidth, scale);
            // 卡片内文字的观感用屏幕像素探针量：名条那一带本应被文字覆盖。
            // （卡片内不再用逐字字形，所以数 `NativeText` 调用已经没有意义。）
            cardTextProbe = ProbeScreen(new Rect(originX + 6f * scale, originY + 6f * scale,
                120f * scale, 24f * scale));
            // 逐槽位的装备件数：断言读的是某一槽，所以"谁有装备、谁没有"必须一眼看出来。
            StringBuilder perSlot = new StringBuilder();
            for (int i = 0; i < view.rows.Count; i++)
            {
                if (i > 0) perSlot.Append(',');
                perSlot.Append(view.rows[i].slot).Append(':').Append(view.rows[i].items.Count);
            }
            settlementCardReport = "cards=" + cards + " cw=" + (int)contentW + " vp=" + (int)viewport.width
                + " box=" + (int)viewport.x + "," + (int)viewport.y + " " + (int)viewport.width + "x"
                + (int)viewport.height + " at=" + (int)originX + "," + (int)originY
                + " fit=" + (int)fitW + "x" + (int)fitH
                + " scale=" + scale.ToString("0.00", CultureInfo.InvariantCulture)
                + " items=" + view.rows[0].items.Count + " per=[" + perSlot + "] probe=["
                + ProbeScreen(new Rect(originX + fitW * 0.5f - 14f, originY + 2f, 28f, 28f)) + "]";
        }

        // 屏幕上"卡片名条"那一带本应被字形覆盖，返回那一小块里非底色的像素数与色值，
        // 用来分辨"真的画上去了"和"还是一片空"。屏幕像素之后要翻 y（`ReadPixels` 原点在左下）。
        private static string ProbeScreen(Rect area)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt(area.x), 0, Mathf.Max(0, Screen.width - 1));
            int y = Mathf.Clamp(Mathf.RoundToInt(area.y), 0, Mathf.Max(0, Screen.height - 1));
            int w = Mathf.Clamp(Mathf.RoundToInt(area.width), 1, Screen.width - x);
            int h = Mathf.Clamp(Mathf.RoundToInt(area.height), 1, Screen.height - y);
            Texture2D shot = null;
            RenderTexture previous = RenderTexture.active;
            try
            {
                shot = new Texture2D(w, h, TextureFormat.RGBA32, false);
                shot.ReadPixels(new Rect(x, Screen.height - y - h, w, h), 0, 0);
                shot.Apply(false);
                int painted = 0, total = 0;
                Color first = Color.clear;
                for (int py = 0; py < h; py++)
                {
                    for (int px = 0; px < w; px++)
                    {
                        Color c = shot.GetPixel(px, py);
                        total++;
                        if (c.a > 0.25f && (c.r > 0.45f || c.g > 0.45f || c.b > 0.45f))
                        {
                            painted++;
                            if (painted == 1) first = c;
                        }
                    }
                }
                return painted + "/" + total + " " + first.r.ToString("0.00", CultureInfo.InvariantCulture)
                    + "," + first.g.ToString("0.00", CultureInfo.InvariantCulture)
                    + "," + first.b.ToString("0.00", CultureInfo.InvariantCulture);
            }
            catch (Exception) { return "probe-failed"; }
            finally
            {
                RenderTexture.active = previous;
                if (shot != null) UnityEngine.Object.Destroy(shot);
            }
        }

        // 【已停用】用户 2026-09-18 决定：**结算只看游戏自己那本原生结算页**，这张自绘面板不再显示。
        // 面板的实现（卡片、页签、明细、装备图标）原样保留在这里备查，但绘制入口直接返回——
        // 保留的原因是两个页面解决的不是同一件事：原生页是全灭时的正式结算（原版字体/底板/
        // 装备网格/队友切换），这张面板是"作战中随时可查的联机统计"，将来若要恢复成"按一个键
        // 叫出来的统计页"，改的就是这一个返回。
        // 注意只停**显示**：结算协议（`Begin/Freeze` 的身份、校验和、逐端确认、冻结表）照旧跑，
        // 那些事实仍被夹具逐条断言。
        private void DrawCustomDeathSettlement(SettlementViewModel view)
        {
            if (view == null || view.rows.Count == 0) return;
            float sw = Screen.width;
            float sh = Screen.height;
            Color before = GUI.color;
            // EtG 风格的深色地牢底：不显示暂停前的战斗、准星或弹道，只留下纸牌层。
            GUI.color = new Color(0.018f, 0.012f, 0.045f, 0.96f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), Texture2D.whiteTexture);
            GUI.color = new Color(0.08f, 0.025f, 0.16f, 0.42f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh * 0.20f), Texture2D.whiteTexture);
            GUI.color = new Color(0.03f, 0.01f, 0.08f, 0.58f);
            GUI.DrawTexture(new Rect(0f, sh * 0.80f, sw, sh * 0.20f), Texture2D.whiteTexture);
            GUI.color = before;

            GUI.Label(new Rect(28f, 14f, sw - 56f, 28f), "全员倒地", settlementTitleStyle);
            GUI.Label(new Rect(30f, 41f, sw - 60f, 18f),
                "RUN OVER  ·  本局战斗记录", CardCellStyle(1f, new Color(0.66f, 0.59f, 0.74f)));
            GUI.Label(new Rect(sw - 330f, 18f, 300f, 22f),
                view.detailLine, CardCellStyle(1f, new Color(0.72f, 0.68f, 0.78f)));

            SettlementChromeSprite banner;
            if (TryChrome(ChromeBanner, out banner))
            {
                GUI.color = new Color(0.72f, 0.54f, 0.23f, 0.70f);
                GUI.DrawTextureWithTexCoords(new Rect(28f, 61f, sw - 56f, 3f), banner.texture, banner.uv);
                GUI.color = before;
            }

            float left = 30f;
            float top = 72f;
            float bottom = sh - 52f;
            float gap = Mathf.Clamp(sw * 0.012f, 7f, 14f);
            float cardWidth = (sw - 60f - gap * (view.rows.Count - 1)) / view.rows.Count;
            float cardHeight = Mathf.Max(250f, bottom - top);
            float zoom = cardHeight / CardHeight;
            for (int i = 0; i < view.rows.Count; i++)
            {
                SettlementViewRow row = view.rows[i];
                float x = left + i * (cardWidth + gap);
                DrawSettlementCard(row, x, top, cardWidth / Mathf.Max(0.01f, zoom), zoom);
                settlementCardsDrawn++;
                if (row.slot == settlementSelectedSlot)
                {
                    GUI.color = new Color(1f, 0.80f, 0.30f, 0.95f);
                    GUI.DrawTexture(new Rect(x - 2f, top - 2f, cardWidth + 4f, 2f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(x - 2f, bottom, cardWidth + 4f, 2f), Texture2D.whiteTexture);
                    GUI.color = before;
                }
            }
            settlementCardReport = "cards=" + view.rows.Count + " style=etg-paper full-screen"
                + " size=" + (int)sw + "x" + (int)sh;

            // 主机不显示操作提示；非主机保留结算结束后的状态提示，告诉客户端需要等待房主继续。
            if (IsClient)
                GUI.Label(new Rect(30f, sh - 36f, sw - 60f, 22f),
                    "等待房主继续", CardCellStyle(1f, new Color(0.70f, 0.66f, 0.76f)));
            if (settlementFinalized && !IsClient
                && GUI.Button(new Rect(sw - 164f, sh - 40f, 134f, 28f), "重新开局"))
                RestartToFoyer();
            GUI.color = before;
        }

        private void DrawSettlement()
        {
            // 不能只依赖 deathSummaryPage：原生页是异步生成的，而 settlementVisible 可能早一帧
            // 就已被打开。owner 标志一旦置上，整个自绘结算入口立即失效，直到下一局 ResetSettlement。
            if (!settlementVisible || (!settlementPending && !settlementFinalized)) return;
            if (deathSummaryPage != null) return;
            // Scale changes invalidate every cached style. Do this before creating any of
            // them, including the very first frame (scale starts at -1), not inside an
            // assignment whose next statement dereferences an invalidated field.
            float panelScale = SettlementPanelScale();
            if (settlementTitleStyle == null)
            {
                ResolveNativeSkin();
                settlementTitleStyle = new GUIStyle(GUI.skin.label);
                // 游戏自己的字模：拿得到就用它当字体贴图（配 `GUIStyle.font` 需要 Font 对象，
                // 这里退一步用原生材质画文字底、字号沿用原生读数——见 `NativeFontLabel`）。
                // 有原生字号就用它（+4 是标题的加大），否则按分辨率回退到 20×缩放。
                settlementTitleStyle.fontSize = nativeFontSize > 0
                    ? nativeFontSize + 4 : Mathf.RoundToInt(20f * panelScale);
                settlementTitleStyle.alignment = TextAnchor.MiddleLeft;
                settlementHeadStyle = new GUIStyle(GUI.skin.label);
                settlementHeadStyle.fontSize = Mathf.RoundToInt(13f * panelScale);
                settlementHeadStyle.alignment = TextAnchor.MiddleCenter;
                settlementHeadStyle.normal.textColor = new Color(0.78f, 0.8f, 0.83f);
                // §11.95 实测（`20260918-072327-632` 的 960/640 截图）：游戏皮肤的 label 是自动换行的，
                // 明细行一长就折成第二行压到表格上。面板里所有文字都必须单行：放不下就按矩形裁掉，
                // 完整内容走 tooltip。三个样式都由这一份派生，设在这里就够了。
                settlementHeadStyle.wordWrap = false;
                settlementHeadStyle.clipping = TextClipping.Clip;
                settlementPanelTextWrapFree = !settlementHeadStyle.wordWrap
                    && settlementHeadStyle.clipping == TextClipping.Clip;
                settlementCellStyle = new GUIStyle(settlementHeadStyle);
                settlementCellStyle.fontSize = Mathf.RoundToInt(14f * panelScale);
                settlementCellStyle.normal.textColor = Color.white;
                settlementNameStyle = new GUIStyle(settlementCellStyle);
                settlementNameStyle.alignment = TextAnchor.MiddleLeft;
            }
            // 【已停用绘制】用户 2026-09-18：结算只看游戏自己那本原生结算页。
            // 这里**保留数据层**再停：视图构建（冻结账、参与度、逐槽位卡片数据）是事实，
            // 夹具逐条断言它们，原生页的队友装备也读同一份 `cardItems`；停掉的只有 GUI 绘制
            // 与按键接管。先前把整段（含视图构建）一起停掉，结果是 `CheckRoomLedger` 读到空视图
            // 直接 NRE（实测 `r1-20260918-200519-917`：A 端 `scenario exception`）。
            SettlementEnsureView();
            SettlementViewModel view = settlementView;
            if (settlementPanelRetired) return;
            settlementViewModelDraws++;
            DrawTeamSettlement(view);
            return;
            // 旧表格页保留在本文件下方作为数据/布局参考；全灭结算不再走那套简陋块状入口。
            SettlementPanelKeys();
            Color before = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = before;
            // 卡片排版要横着放得下四张（4 × 190 + 3 × 10 = 790），所以宽窗口下把面板放宽；
            // 窄窗口（两行表格）仍旧用 760。宽度永远不超过屏幕。
            float desired = settlementView != null && !settlementView.twoRow ? 812f : 760f;
            float width = Mathf.Min(desired, Screen.width - 24f);
            // 卡片排版要竖着放得下一整张（页头 + 卡片 336 + 底栏 ≈ 500），400 会把它压到
            // 只能整体缩小、字小到看不清（实测 `20260918-161648-862`：`fit=413x176`，
            // 字高只剩 7px）。所以卡片视图用满屏幕高度，表格视图仍按老高度。
            float desiredHeight = settlementView != null && !settlementView.twoRow ? 520f : 400f;
            float height = Mathf.Min(desiredHeight, Screen.height - 24f);
            float left = (Screen.width - width) * 0.5f;
            float top = (Screen.height - height) * 0.5f;
            // §11.95 实测（`20260918-071831-355` 的 640×360 截图）：`GUI.Box` 用的是游戏皮肤的
            // 半透明底，底层 HUD 的玩家名和"倒地"会透上来，与表格里的数字混在一起。面板自己先铺
            // 一层不透明底，任何窗口尺寸下数值都可读；外圈仍由 `GUI.Box` 画边框。
            GUI.color = new Color(0.05f, 0.06f, 0.08f, 0.97f);
            GUI.DrawTexture(new Rect(left, top, width, height), Texture2D.whiteTexture);
            GUI.color = before;
            GUI.Box(new Rect(left, top, width, height), GUIContent.none);
            GUI.Label(new Rect(left + 16f, top + 8f, width - 64f, 28f), "联机结算", settlementTitleStyle);
            if (GUI.Button(new Rect(left + width - 36f, top + 10f, 24f, 24f),
                new GUIContent("×", "隐藏结算（再按面板键重开）"))) HideSettlement();
            GUI.Label(new Rect(left + 16f, top + 38f, width - 32f, 22f),
                settlementPending ? "正在同步最后的战斗数据" : settlementReason == 1 ? "全队倒地" : "通关",
                settlementNameStyle);
            // 本局结果 / 统计范围 / 数据完整性（计划 14.4 的默认视图第一、二行）。
            GUI.Label(new Rect(left + 16f, top + 60f, width - 32f, 20f), view.titleLine, settlementNameStyle);
            GUI.Label(new Rect(left + 16f, top + 80f, width - 32f, 20f), view.scopeLine, settlementNameStyle);
            // 页面：总览 / 联机（点击或 T 键；首领/房间要按首领、按房间记账，本批未做）。
            for (int tab = 0; tab < settlementTabNames.Length; tab++)
            {
                if (GUI.Button(new Rect(left + 16f + tab * 84f, top + 102f, 78f, 24f),
                    new GUIContent(settlementTabNames[tab],
                        tab == settlementTab ? "当前页" : "查看" + settlementTabNames[tab])))
                {
                    settlementTab = tab;
                    settlementEnsureViewNextFrame();
                }
            }
            // 明细单独一行：它可能很长（计划 14.4 的"长名不覆盖数值"），挤在页签那一行会盖住表格。
            settlementAvailableWidth = width - 32f;
            settlementDetailLineWidth = settlementNameStyle.CalcSize(new GUIContent(view.detailLine)).x;
            GUI.Label(new Rect(left + 16f, top + 130f, width - 32f, 22f), view.detailLine, settlementNameStyle);
            Rect viewport = new Rect(left + 16f, top + 156f, width - 32f, Mathf.Max(80f, height - 220f));
            float contentHeight = view.twoRow ? 24f + view.rows.Count * 46f
                : view.tab == 0 ? CardHeight + 6f : 24f + view.rows.Count * 30f;
            // 窄窗口下内容也用窄的：620 的内容放进 584 的取景框会多出一条横向滚动条，最右边的
            // "参战"列表头被切掉半截（`20260918-073604-093` 的 640 截图）。两行布局本来就不靠列，
            // 收窄之后整张表在 640×360 里一次看全，不需要滚动。
            float cardContent = 4f * CardWidth + 3f * CardGap;
            float contentWidth = view.twoRow ? viewport.width
                : (view.tab == 0 ? Mathf.Max(620f, cardContent) : 620f);
            settlementScroll = GUI.BeginScrollView(viewport, settlementScroll,
                new Rect(0f, 0f, contentWidth, contentHeight));
            if (view.tab == 0 && !view.twoRow)
            {
                // 宽窗口走**卡片**排版（用户 2026-09-18 给的参考图）：每人一张，横排。
                // 总览页在取景框**之外**单独画（见 `DrawSettlementCards`）：它要按比例缩放，
                // 而滚动视图里的坐标会被滚动条影响。这里什么都不画，只留一条说明性诊断。
                settlementCardsDrawn = 0;
                settlementCardReport = "cards-in-viewport";
            }
            else if (view.tab == 0)
            {
                settlementCardReport = "table(twoRow) cards=0";
                string[] headers = new string[] { "玩家/状态", "伤害", "占比", "击杀", "承伤", "倒地", "救援", "参战" };
                // 列位置比列数多一个（第 i 列画在 positions[i]..positions[i+1] 之间）。
                // §11.95 实测：少了这个末尾边界，表头循环会越界抛异常，面板只画出一半
                // （`20260918-071440-374` 的截图里文字叠在一起、表格只剩一行）。
                float[] positions = new float[] { 0f, 140f, 210f, 270f, 330f, 400f, 460f, 530f, 600f };
                // 两行布局只保留这两列的表头：其余指标都在每个玩家的第二行里，逐列的表头在这里
                // 既对不上行、又占掉宽度。
                int headCount = view.twoRow ? 2 : headers.Length;
                for (int column = 0; column < headCount; column++)
                    GUI.Label(new Rect(positions[column], 0f, positions[column + 1] - positions[column], 22f),
                        headers[column], settlementHeadStyle);
                settlementCellOverflowPx = 0f;
                for (int i = 0; i < view.rows.Count; i++)
                {
                    SettlementViewRow row = view.rows[i];
                    float y = 24f + (view.twoRow ? i * 46f : i * 30f);
                    GUI.color = row.slot == mySlot ? new Color(1f, 0.86f, 0.3f) : Color.white;
                    string nameCell = row.label + "　" + row.state;
                    SettlementMeasureCell(nameCell, positions[1] - positions[0], settlementNameStyle);
                    GUI.Label(new Rect(positions[0], y, positions[1] - positions[0], 26f),
                        new GUIContent(nameCell, row.tooltip + "（槽 " + row.slot + "，" + row.state + "）"),
                        settlementNameStyle);
                    if (view.twoRow)
                    {
                        // 窄窗口：每个玩家两行——第一行是身份与伤害，第二行是其余指标。
                        string rest = "占比 " + row.share + "　击杀 " + row.kills + "　倒地 " + row.deaths
                            + "　救援 " + row.revives;
                        string tail = "承伤 " + row.taken + "　参战 " + row.participation;
                        SettlementMeasureCell(row.damage, positions[2] - positions[1], settlementCellStyle);
                        SettlementMeasureCell(rest, 250f, settlementCellStyle);
                        SettlementMeasureCell(tail, 160f, settlementCellStyle);
                        GUI.Label(new Rect(positions[1], y, positions[2] - positions[1], 24f), row.damage,
                            settlementCellStyle);
                        // 第二行两段的矩形不许相交：单行裁剪之后相交就是"后画的把前一段的最后几个字
                        // 吃掉"（`20260918-073604-093` 的 640 截图里"救援 1"只剩一个"救"）。
                        // 宽度按实测给："占比 10.0%　击杀 0　倒地 1　救援 1" 要 234px，230 会切掉 4px
                        // （`20260918-074304-446` 四端同时报 overflow 4.0px）。
                        GUI.Label(new Rect(positions[1], y + 22f, 250f, 22f), rest, settlementCellStyle);
                        GUI.Label(new Rect(400f, y + 22f, 160f, 22f), tail, settlementCellStyle);
                    }
                    else
                    {
                        string[] cells = new string[] { row.damage, row.share, row.kills, row.taken,
                            row.deaths, row.revives, row.participation };
                        for (int column = 0; column < cells.Length; column++)
                        {
                            SettlementMeasureCell(cells[column],
                                positions[column + 2] - positions[column + 1], settlementCellStyle);
                            GUI.Label(new Rect(positions[column + 1], y,
                                positions[column + 2] - positions[column + 1], 26f), cells[column],
                                settlementCellStyle);
                        }
                    }
                }
            }
            else if (view.tab == 1)
            {
                // 首领页（计划 14.4）：只说"本局杀了几个、在哪个房间"。合成 MVP 明确不做。
                GUI.Label(new Rect(0f, 0f, 400f, 22f), "首领（无综合评分，只列事实）", settlementHeadStyle);
                GUI.Label(new Rect(0f, 26f, 600f, 22f), view.bossLine, settlementNameStyle);
                for (int i = 0; i < view.bossLines.Count; i++)
                    GUI.Label(new Rect(0f, 52f + i * 24f, 600f, 22f), view.bossLines[i], settlementNameStyle);
            }
            else if (view.tab == 2)
            {
                // 房间页（计划 14.4）：**只冻结属于房间的那一份账**——每个房间里落了地的伤害与击杀。
                string[] headers = new string[] { "房间", "伤害", "击杀", "首领" };
                float[] positions = new float[] { 0f, 300f, 390f, 470f, 560f };
                float headBudget = positions[positions.Length - 1];
                for (int column = 0; column < headers.Length; column++)
                {
                    SettlementMeasureCell(headers[column], positions[column + 1] - positions[column],
                        settlementHeadStyle);
                    GUI.Label(new Rect(positions[column], 0f, positions[column + 1] - positions[column], 22f),
                        headers[column], settlementHeadStyle);
                }
                for (int i = 0; i < view.rooms.Count; i++)
                {
                    SettlementViewRoom room = view.rooms[i];
                    float y = 24f + i * 24f;
                    string[] cells = new string[] { room.room, room.damageText,
                        room.kills.ToString(CultureInfo.InvariantCulture),
                        room.bosses.ToString(CultureInfo.InvariantCulture) };
                    for (int column = 0; column < cells.Length; column++)
                    {
                        SettlementMeasureCell(cells[column], positions[column + 1] - positions[column],
                            settlementCellStyle);
                        GUI.Label(new Rect(positions[column], y,
                            positions[column + 1] - positions[column], 22f), cells[column],
                            column == 0 ? settlementNameStyle : settlementCellStyle);
                    }
                }
                // 房间名很长时列预算会被切：这行说明本页的账是"按房间"，完整账单在权威端。
                if (contentWidth < headBudget)
                    GUI.Label(new Rect(0f, 24f + view.rooms.Count * 24f + 6f, 600f, 22f),
                        "（本页房间名按列宽截断，完整名字见运行日志）", settlementHeadStyle);
            }
            else
            {
                GUI.Label(new Rect(0f, 0f, 400f, 22f), "联机（延迟与链路质量单独展示，不参与排名）",
                    settlementHeadStyle);
                for (int i = 0; i < view.networkLines.Count; i++)
                    GUI.Label(new Rect(0f, 26f + i * 24f, 600f, 22f), view.networkLines[i], settlementNameStyle);
            }
            GUI.color = before;
            GUI.EndScrollView();
            if (view.tab == 0 && !view.twoRow)
            {
                // 卡片排版单独走合成路径：内容先画进一张与卡片区等大的贴图，再整张贴上去
                // （`ComposeSettlementCards`）。逐字 `GetGlyph` 的度量与 IMGUI 的字号换算不绑定，
                // 直接画在面板上时字会跑到格子外面（实测 `20260918-133707-284`：卡片全是空框）。
                DrawSettlementCards(viewport, view);
            }
            if (settlementFinalized && !IsClient)
            {
                if (GUI.Button(new Rect(left + width - 140f, top + height - 40f, 124f, 28f), "重新开局"))
                    RestartToFoyer();
            }
            else
                GUI.Label(new Rect(left + 16f, top + height - 37f, width - 32f, 24f),
                    settlementPending ? "结算中" : "等待主机开局",
                    settlementNameStyle);
        }

        // 页签被点击之后，下一帧按新页签重建（点击发生在绘制中间，同一帧里改输入摘要会让这一帧
        // 画的还是旧内容——所以只是把输入摘要作废，让下一帧重建一次）。
        private void settlementEnsureViewNextFrame()
        {
            if (settlementView != null) settlementView.inputs = "";
        }
    }
}
