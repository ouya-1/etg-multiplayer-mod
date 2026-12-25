using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    // ============================================================================================
    // P5-7 神龛主机权威事务框架 / P5-8 神龛 14 种 / P5-9 持久状态 —— **Unity-free 的真源层**。
    //
    // 这一层不引用 UnityEngine、不引用 Assembly-CSharp：它只有纯数据 + 纯函数，因此可以被
    // 离线夹具**逐字编译**（与 `JammedRules`/`LordOfTheJammedRules`/`GoopWire` 同一纪律），
    // 逐个断言"包形状 / 成本门禁 10 条 / 加权抽签 / 裁决 / 幂等 / 累计量"。
    //
    // --------------------------------------------------------------------------------------------
    // 1) 为什么"神龛的已用"必须由主机裁决（这是本项的全部理由）
    //    · 原生的"已用"完全活在**每端各自的对象实例**里：`AdvancedShrineController.m_useCount`
    //      （`decompiled/AdvancedShrineController.cs:44-46`）只用于"对话进行中/已用"的互斥，
    //      拒绝对话时 `ResetForReuse()` 自减（`:113-116`），接受时若 `CanBeReused` 也自减（`:519-527`）；
    //      真正"用掉"的语义是 `CanBeReused=false` + `GetRidOfMinimapIcon()`（`:398-401`）。
    //    · 四台机器各自持有一份实例 ⇒ 同一座一次性神龛可以被**四台各用一次**（最多 4 份收益），
    //      而"已用/塌陷/图标消失"的表现也各端不同。本框架把这一个共享决策收成**一次主机提交**。
    //    · **效果侧不需要主机权威**（11/12 个 `ShrineBenefit.ApplyBenefit` 分支只作用于交互者本人）：
    //      `interactor.carriedConsumables`/`healthHaver`/`Blanks`/`inventory`/`stats`/`ownerlessStatModifiers`
    //      都是**交互者自己进程**里的对象（`decompiled/ShrineBenefit.cs:51-185` 逐案核对）。
    //      主机对一名远端玩家**没有 `PlayerController`**（它那边只有 ghost 视图），所以"把收益搬到主机执行"
    //      在这套拓扑下根本不可能；四端里**只有一个进程**拥有该玩家的背包，收益天然单点。
    //      ⇒ 主机只裁决"谁用掉、还算不算数"，收益由交互者本地原生路径执行。
    //    · 唯一的例外是 `SPAWN_CHEST`（`:135-153`）：它生成**世界物件**，而且位置是
    //      `interactor.CurrentRoom.GetBestRewardLocation(...)` —— 默认锚点是
    //      `BraveUtility.ScreenCenterWorldPoint()`（`decompiled/Dungeonator/RoomHandler.cs:1538-1540`），
    //      **四端各自的相机不同 ⇒ 位置必然分叉**；`CellValidator` 还要排除本端玩家的占位
    //      （`GameManager.AllPlayers`，每进程一名真玩家）。同类还有 Blank 神龛的
    //      `OnBlank()` 出箱（`:556-568`，位置用 `GetRandomAvailableCell`，概率状态是本实例字段）
    //      与 Challenge 神龛的三波（`ChallengeShrineController.cs:77-95`，生成的是世界敌人）。
    //      ⇒ 这三处由主机**单点决定**（Blank 连概率一起），再广播给四端各自用原生入口重放。
    //
    // 2) 事务链路（零升版：0x96/0x97 是**加法型** opcode，旧端两处白名单都会静默丢）
    //      交互者 → 主机   `MsgShrineUse` 0x96：请求裁决（谁、哪座、消耗还是只登记、世界物件结果）
    //      主机 → 发起端 `MsgShrineState` 0x97：**兼作 ACK**（`(shrineId, txn)` 幂等；重复提交回同一个裁决）
    //      主机 → 全体   `MsgShrineState` 0x97：消耗登记（分发给其余端把它们各自那份实例也标记"已用"）
    //      主机 → 全体   `MsgShrineUse` 0x96（bit1=relay）：世界物件结果（种类 + **单点决定的位置**）
    //      发起端（收到 Granted 后）：本地跑一次被推迟的原生 `DoShrineEffect`（收益单点执行）
    //      收到 Spent 的其它端：不发收益，只把本地实例标记已用（重放"用掉"）
    //      收到 Rejected 的发起端：本地回退（`m_useCount--` + `RegisterInteractable`），神龛保持可用
    //
    // 3) 消息形状
    //    `MsgShrineUse` 0x96（定长 **28**）：
    //      [0..3] magic | [4]=0x96 | [5]=发送槽位 | [6]=flags | [7]=ProtocolRevision
    //      [8..11] shrineId(u32) | [12..15] txn(u32) | [16..19] x(f32) | [20..23] y(f32)
    //      [24..27] decision(u32)
    //      flags[u8]（本类定义，`UseFlag*`）：bit0..2 世界物件种类 / bit3 本地成本门禁已判失败 /
    //                bit4 请求主机掷点 / bit5..7 Beholster 上交槽位(0..6)
    //      decision[u32]（`UseEffectRequested`/`UseOutcomeRelay`/`UseOutcomeHostDecided`，其余位必须 0）
    //      ⇒ 位置在**请求**里是神龛坐标（phase 1），在**relay** 里是世界物件的坐标（phase 2）。
    //    `MsgShrineState` 0x97（定长 **18**）：
    //      [0..3] magic | [4]=0x97 | [5]=主机槽位(0) | [6]=flags | [7]=ProtocolRevision
    //      [8..11] shrineId(u32) | [12]=verdict | [13..16] txn(u32) | [17]=requesterSlot
    //      flags[u8]（`StateFlag*`）：bit0..2 本次授予带的世界物件种类 / bit3 主机随后会发 relay /
    //                bit4..6 本次授予生效的 Beholster 上交槽位 / bit7 保留 0
    //    `verdict`：`Granted`（收益归 `[17]` 这一槽）/ `Spent`（已被 `[17]` 用掉，别端不得再发收益）/
    //               `Rejected`（不在册/超距/本地门禁失败：主机**不登记任何消耗**）
    // ============================================================================================

    // 原生 `ShrineCost.CostType` 的**同序镜像**（`decompiled/ShrineCost.cs:8-20`，10 项）。
    public enum ShrineCostKind
    {
        Money = 0,
        Health = 1,
        Armor = 2,
        Blank = 3,
        Key = 4,
        CurrentGun = 5,
        BeatenGame = 6,
        Stats = 7,
        MoneyPerCurse = 8,
        SpecificItem = 9
    }

    // 原生 `ShrineBenefit.BenefitType` 的**同序镜像**（`decompiled/ShrineBenefit.cs:9-22`，12 项）。
    public enum ShrineBenefitKind
    {
        Money = 0,
        Health = 1,
        Armor = 2,
        Blank = 3,
        Key = 4,
        AmmoPercentage = 5,
        Stats = 6,
        CleanseCurse = 7,
        SpawnChest = 8,
        SpecificItem = 9,
        Companion = 10,
        Bloodthirst = 11
    }

    // 清单里的 14 种 + Beholster（P5-9 的跨局计数载体）+ 两个兜底家族。
    public enum ShrineKind
    {
        Unknown = 0,
        Simple = 1,
        Ammo = 2,
        Blood = 3,
        Cleanse = 4,
        Dice = 5,
        YV = 6,
        Peace = 7,
        Junk = 8,
        Companion = 9,
        Glass = 10,
        Hero = 11,
        Blank = 12,
        Challenge = 13,
        FallenAngel = 14,
        AlternateGun = 15,
        Beholster = 16
    }

    public enum ShrineVerdict : byte
    {
        Granted = 0,
        Spent = 1,
        Rejected = 2,
        Reserved = 3,
        Failed = 4,
        Recipe = 5
    }

    // 世界物件结果（收益里会生成世界物件的那三种入口）。
    public enum ShrineOutcome : byte
    {
        None = 0,
        RngChest = 1,        // `RewardManager.SpawnTotallyRandomChest`（ShrineBenefit.cs:138）
        RewardChest = 2,     // `RewardManager.SpawnRewardChestAt`（ShrineBenefit.cs:143）
        RoomClearChest = 3   // `RewardManager.SpawnRoomClearChestAt`（AdvancedShrineController.cs:565,570）
    }

    // 一棵神龛的**策略**行。数值（cost/amount/rngWeight/statMods）一律**不在这里**：
    // 它们住在 prefab 实例的 `Costs`/`Benefits` 里，四端同一份 prefab ⇒ 本来一致；
    // 本表只回答"这一座神龛由谁裁决、要不要主机掷点、收益会不会生成世界物件、能不能重复用"。
    public sealed class ShrineRule
    {
        public ShrineKind kind;
        public string name;
        public int costKind;               // ShrineCostKind 的序号；-1 = 无成本（挑战神龛）
        public int[] benefitKinds;         // ShrineBenefitKind 的序号集合
        public bool reusable;              // 家族缺省（原生 `AdvancedShrineController.CanBeReused` 优先）
        public bool hostAuthority;         // "用掉"由主机裁决
        // 收益表里含 `SPAWN_CHEST` ⇒ 收益会生成世界物件 ⇒ 需要 0x96 relay（含位置）。
        // 口径很窄：**只有 Dice 神龛**（它的收益池里有 SPAWN_CHEST，`decompiled/ShrineBenefit.cs:135-153`）。
        // Blank 神龛的出箱走 `OnBlank` 那条路（`hostRoll` 标志），Challenge 神龛的第一波走主机原生 +
        // 既有敌人复制 —— 两者都不靠这张表的这一位，所以这里是假（离线断言 2 断的就是"只有 Dice 为真"）。
        public bool worldObjectBenefit;
        public bool hostExecutes;          // 效果本身必须在主机跑（挑战神龛的波次生成）
        public bool hostOwnedCounter;      // 使用次数/概率状态由主机持有（Blank 概率、Y.V. 递增价、Beholster 上交）
        public bool costIsDiscriminator;   // costKind/benefitKinds 是**判别性**的（Classify 靠它区分）
        public string evidence;            // 依据（反编译行号 / 清单行号）

        public ShrineRule(ShrineKind kind, string name, int costKind, int[] benefitKinds, bool reusable,
            bool hostAuthority, bool worldObjectBenefit, bool hostExecutes, bool hostOwnedCounter,
            bool costIsDiscriminator, string evidence)
        {
            this.kind = kind;
            this.name = name;
            this.costKind = costKind;
            this.benefitKinds = benefitKinds;
            this.reusable = reusable;
            this.hostAuthority = hostAuthority;
            this.worldObjectBenefit = worldObjectBenefit;
            this.hostExecutes = hostExecutes;
            this.hostOwnedCounter = hostOwnedCounter;
            this.costIsDiscriminator = costIsDiscriminator;
            this.evidence = evidence;
        }
    }

    // 从**本端实例**观测到的门禁位（`AdvancedShrineController` 的 9 个公开 bool + 三个家族类 + 家族缺省量）。
    // 之所以全部来自实例：prefab 数据不在线格式里、也不该被本模块复制一份（复制必然与原版漂移，
    // 这正是清单 §0.1「映射表由原版拥有，不需要 mod 复制」的同一结论）。
    public struct ShrineMarkers
    {
        public bool simple;              // ShrineController
        public bool beholster;           // BeholsterShrineController
        public bool challenge;           // ChallengeShrineController
        public bool alternateGun;        // FoyerAlternateGunShrineController
        public bool blank;               // IsBlankShrine
        public bool rng;                 // IsRNGShrine
        public bool healthArmorSwap;     // IsHealthArmorSwapShrine（清单 14 种之外，归 Unknown 但保留策略）
        public bool junk;                // IsJunkShrine
        public bool blood;               // IsBloodShrine
        public bool glass;               // IsGlassShrine
        public bool cleanse;             // IsCleanseShrine
        public bool hero;                // IsLegendaryHeroShrine
        public bool incrementMoneyCost;  // IncrementMoneyCostEachUse
        public bool canBeReused;         // CanBeReused（实例值；Advanced 家族用它覆盖家族缺省）
        public bool advanced;            // 就是 AdvancedShrineController（用来与家族类区分）
        public int costKind;             // Costs.Count > 0 ? (int)Costs[0].costType : -1
        public int benefitKind;          // Benefits.Count == 1 ? (int)Benefits[0].benefitType : -1
        public bool hasSpawnChestBenefit;// 任一 benefit 是 SPAWN_CHEST
        public bool hasCompanionBenefit; // 任一 benefit 是 COMPANION
        public bool costIsCurrentGun;    // 任一带 CURRENT_GUN
        public bool costIsHealthStat;    // 任一带 STATS 且 statMods[0].statToBoost == Health
        public bool benefitIsHealth;     // 任一带 HEALTH
        public bool benefitIsAmmoPercent; // 任一带 AMMO_PERCENTAGE
        public bool benefitIsStats;      // 任一带 STATS
        public bool benefitIsCurse;      // 任一带 STATS 且 statMods 中含 Curse
        public bool benefitIsArmor;      // 任一带 ARMOR
    }

    // 成本门的**纯快照**（主机从自己的活状态或复制状态填；离线夹具直接填）。
    public struct ShrineCostSnapshot
    {
        public int currency;
        public int keyBullets;
        public int blanks;
        public int totalCurse;
        public float health;          // GetCurrentHealth()
        public float maxHealth;       // GetMaxHealth()
        public float armor;
        public bool infiniteKeys;
        public bool robot;
        public bool armorConversion;  // AllowsArmorConversionForRobot
        public bool hasCurrentGun;
        public bool currentGunDroppable;   // CanActuallyBeDropped
        public bool currentGunInfiniteAmmo;
        public bool hasPast;               // GameStatsManager.HasPast(主角角色)
        public bool killedPast;            // GetCharacterSpecificFlag(KILLED_PAST)
        public bool hasSpecificPassive;    // passiveItems 里有 targetItemID
        public bool statIsHealth;          // STATS 成本的 statMods[0].statToBoost == Health
        public float statAmount;           // STATS 成本的 statMods[0].amount
    }

    public struct ShrineUseFields
    {
        public byte senderSlot;
        public byte flags;
        public int shrineId;
        public uint txn;
        public float x, y;
        public uint decision;
        public uint requesterBinding;
        public ShrineChestResult chest;
    }

    public sealed class ShrineChestResult
    {
        public byte prefab, lootKind, chestType, identifier, stateFlags;
        public ushort flags;
        public float x, y, z;
        public const ushort Rainbow = 1, Glitch = 2, Mimic = 4, Locked = 8,
            LockBroken = 16, Sealed = 32, PreventFuse = 64;
    }

    public struct ShrineStateFields
    {
        public byte senderSlot;
        public byte flags;
        public int shrineId;
        public ShrineVerdict verdict;
        public uint txn;
        public byte requesterSlot;
        public uint requesterBinding;
        public byte donationMask;
        public uint donationRevision;
        public uint donationCompletedRevision;
    }

    public static class ShrineRules
    {
        // ---- 线格式（真源只有一份；插件侧与 Mod.cs 的接线都指向这里）----
        public const byte MsgUse = 0x96;      // client -> host（请求）/ host -> all（世界物件结果 relay）
        public const byte MsgState = 0x97;    // host -> all（消耗登记 + 兼作 ACK）
        public const int UseSize = 32;
        public const int ChestResultSize = 51;
        public const int StateSize = 31;
        // 与 `EtgMultiplayerPlugin` 的 magic 同一个值（"ETGM" LE）。本层不引用插件类型，
        // 所以这里自带一份常量，组包函数另收一个 `revision` 参数（形状函数本来就是这个纪律）——
        // 这样这一层可以脱离插件/Unity 离线逐字编译。
        public const uint WireMagic = 0x4D475445;

        public const int UseFlagsOffset = 6;
        public const int UseShrineIdOffset = 8;
        public const int UseTxnOffset = 12;
        public const int UseXOffset = 16;
        public const int UseYOffset = 20;
        public const int UseDecisionOffset = 24;
        public const int UseBindingOffset = 28;

        public const int StateFlagsOffset = 6;
        public const int StateShrineIdOffset = 8;
        public const int StateVerdictOffset = 12;
        public const int StateTxnOffset = 13;
        public const int StateRequesterOffset = 17;
        public const int StateBindingOffset = 18;
        public const int StateDonationMaskOffset = 22;
        public const int StateDonationRevisionOffset = 23;
        public const int StateDonationCompletedRevisionOffset = 27;

        // `decision` 的三态（低三位互斥，高位必须 0）：
        //   `UseEffectRequested`  —— phase 1：发起端请求"把这次消耗/收益裁决给我"
        //   `UseOutcomeRequested` —— phase 2：发起端的本地原生体已经算出世界物件的结果，请主机回放给全体
        //   `UseOutcomeRelay`     —— host → all：这就是主机回放的那一份（不是请求）
        // `UseOutcomeHostDecided` 可与 phase 2 / relay 同置：结果由**主机**掷点（Blank 神龛）。
        public const uint UseEffectRequested = 0x00000001;
        public const uint UseOutcomeRequested = 0x00000002;
        public const uint UseOutcomeRelay = 0x00000004;
        public const uint UseOutcomeHostDecided = 0x00000008;
        public const uint UseCancelled = 0x00000010;
        public const uint UseFailed = 0x00000020;
        public const uint UseKnownDecisionBits = UseEffectRequested | UseOutcomeRequested
            | UseOutcomeRelay | UseOutcomeHostDecided | UseCancelled | UseFailed;

        public const byte UseFlagOutcomeMask = 0x07;
        public const byte UseFlagGateFailed = 0x08;
        public const byte UseFlagHostRollRequested = 0x10;
        public const byte UseFlagDonationShift = 5;
        public const byte UseFlagKnown = UseFlagOutcomeMask | UseFlagGateFailed | UseFlagHostRollRequested
            | (byte)(0x07 << UseFlagDonationShift);

        public const byte StateFlagOutcomeMask = 0x07;
        public const byte StateFlagRelayPending = 0x08;
        public const byte StateFlagDonationShift = 4;
        public const byte StateFlagSpent = 0x80;
        public const byte StateFlagKnown = StateFlagOutcomeMask | StateFlagRelayPending
            | (byte)(0x07 << StateFlagDonationShift) | StateFlagSpent;

        public const int MaxSlots = 4;         // 主机 + 3 客户端（`MaxPeers = 3`）
        public const int NoCostKind = -1;
        public const int CostKindCount = 10;   // ShrineCost.CostType 的项数
        public const int BenefitKindCount = 12;// ShrineBenefit.BenefitType 的项数
        public const int DonationSlotCount = 6;// Beholster 的六把枪

        // ---- P5-8 的 17 行（14 种 + Beholster + 两个兜底家族）----
        // 依据：清单 `docs/4p-sync-and-rulings-master-2026-09-19.md:712-740`（逐座效果表）+
        //       各自的反编译行号（见每行 evidence）。数值由 prefab 提供（见 ShrineRule 注释）。
        private static readonly int[] AmmoBenefits = new int[] { (int)ShrineBenefitKind.AmmoPercentage };
        private static readonly int[] BloodBenefits = new int[] { (int)ShrineBenefitKind.Health };
        private static readonly int[] CleanseBenefits = new int[] { (int)ShrineBenefitKind.CleanseCurse };
        private static readonly int[] DiceBenefits = new int[]
        {
            (int)ShrineBenefitKind.Money, (int)ShrineBenefitKind.Health, (int)ShrineBenefitKind.Armor,
            (int)ShrineBenefitKind.Blank, (int)ShrineBenefitKind.Key, (int)ShrineBenefitKind.AmmoPercentage,
            (int)ShrineBenefitKind.Stats, (int)ShrineBenefitKind.SpawnChest, (int)ShrineBenefitKind.SpecificItem
        };
        private static readonly int[] YvBenefits = new int[] { (int)ShrineBenefitKind.Stats };
        private static readonly int[] PeaceBenefits = new int[] { (int)ShrineBenefitKind.Health };
        private static readonly int[] JunkBenefits = new int[] { (int)ShrineBenefitKind.Armor };
        private static readonly int[] CompanionBenefits = new int[] { (int)ShrineBenefitKind.Companion };
        private static readonly int[] ChestBenefits = new int[] { (int)ShrineBenefitKind.SpawnChest };
        private static readonly int[] HeroBenefits = new int[] { (int)ShrineBenefitKind.Stats };
        private static readonly int[] FallenAngelBenefits = new int[]
        {
            (int)ShrineBenefitKind.Stats, (int)ShrineBenefitKind.Stats
        };
        private static readonly int[] BeholsterBenefits = new int[] { (int)ShrineBenefitKind.SpecificItem };
        private static readonly int[] SimpleBenefits = new int[]
        {
            (int)ShrineBenefitKind.Money, (int)ShrineBenefitKind.Health, (int)ShrineBenefitKind.Armor,
            (int)ShrineBenefitKind.AmmoPercentage, (int)ShrineBenefitKind.Stats, (int)ShrineBenefitKind.CleanseCurse
        };

        public static readonly ShrineRule[] Table = new ShrineRule[]
        {
            // 14 种正文 ---------------------------------------------------------------------------
            new ShrineRule(ShrineKind.Ammo, "Ammo", (int)ShrineCostKind.Money, AmmoBenefits,
                false, true, false, false, false, true,
                "清单 :714（全武器补弹 +3.5 curse）；ShrineBenefit.cs:73-108 AMMO_PERCENTAGE（appliesToAllGuns 分支）"),
            new ShrineRule(ShrineKind.Blood, "Blood", (int)ShrineCostKind.Stats, BloodBenefits,
                false, true, false, false, true, false,
                "清单 :716（−1 心容器、吸取回血、机器人付 2 护甲、两次解锁 Life Orb）；AdvancedShrineController.cs:196-206（TIMES_BLOOD_SHRINED + ITEMSPECIFIC_LIFE_ORB）"),
            new ShrineRule(ShrineKind.Cleanse, "Cleanse", (int)ShrineCostKind.MoneyPerCurse, CleanseBenefits,
                true, true, false, false, false, false,
                "清单 :718（每点 curse 收 5 shells、负 curse 反向付钱）；AdvancedShrineController.cs:432-438 显示、:475-478 门禁、:494-500 报价；ShrineCost.cs:80-81/140-142"),
            new ShrineRule(ShrineKind.Dice, "Dice", NoCostKind, DiceBenefits,
                false, true, true, false, false, false,
                "清单 :722（一好一坏、0.1% 爆炸、三次解锁 Daisuke）；AdvancedShrineController.cs:60,75-166（加权抽签）、:210-345（IsRNGShrine 分支）"),
            new ShrineRule(ShrineKind.YV, "Y.V.", (int)ShrineCostKind.Money, YvBenefits,
                true, true, false, false, true, true,
                "清单 :730（首次 10 shells、每次 +10、每次 +3.7% 多开）；AdvancedShrineController.cs:28-30 IncrementMoneyCostEachUse/Amount、:389-397 累加"),
            new ShrineRule(ShrineKind.Peace, "Peace", (int)ShrineCostKind.CurrentGun, PeaceBenefits,
                false, true, false, false, false, true,
                "清单 :728（用手持枪换回 1 心、不接受无限弹药枪）；AdvancedShrineController.cs:465-472（Costs[0]=CURRENT_GUN 且 Benefits[0]=HEALTH 的满血不可用特例）；ShrineCost.cs:63-64（无限弹药枪被 CheckCost 拒）"),
            new ShrineRule(ShrineKind.Junk, "Junk", (int)ShrineCostKind.SpecificItem, JunkBenefits,
                true, true, false, false, false, false,
                "清单 :726（Junk → 护甲；不收 Lies / Gold Junk / Ser Junkan）；AdvancedShrineController.cs:193-196（IsJunkShrine → ITEMSPECIFIC_SER_JUNKAN_UNLOCKED）"),
            new ShrineRule(ShrineKind.Companion, "Companion", (int)ShrineCostKind.Stats, CompanionBenefits,
                false, true, false, false, true, true,
                "清单 :720（−1 心容器或 2 护甲 → 随机随从、一次性、两次解锁 Turkey、Rainbow 给空）；ShrineBenefit.cs:159-180"),
            new ShrineRule(ShrineKind.Glass, "Glass", (int)ShrineCostKind.SpecificItem, ChestBenefits,
                false, true, false, false, false, false,
                "清单 :724（给 3 个玻璃 Guon、首次使用解锁）；AdvancedShrineController.cs:197-202（IsGlassShrine → ITEMSPECIFIC_GLASS_SHRINE + 碎裂音效）"),
            new ShrineRule(ShrineKind.Hero, "Hero", (int)ShrineCostKind.BeatenGame, HeroBenefits,
                true, true, false, false, true, false,
                "清单 :726（仅杀过自己 Past 的角色可用、curse 设 9、已 ≥9 不可用）；AdvancedShrineController.cs:341-352（curse 目标 5/9）、:479-482（≥9 不可用、两次后 CanBeReused=false）"),
            new ShrineRule(ShrineKind.Blank, "Blank", NoCostKind, ChestBenefits,
                true, true, false, false, true, false,
                "清单 :718（附近用空响弹 90% 出箱、每次 −45%、下限 25%、Elder Blank 不触发、死亡玩家不能激活 D24）；AdvancedShrineController.cs:57,556-568；触发点 PlayerController.cs:5422-5426"),
            new ShrineRule(ShrineKind.Challenge, "Challenge", NoCostKind, ChestBenefits,
                false, true, false, true, false, false,
                "清单 :720（3 波敌人 → 宝箱、离开房间可能消失）；ChallengeShrineController.cs:47-71（Update 推进/解封）、:77-95（DoShrineEffect：封房 + SHRINE_WAVE_A）"),
            new ShrineRule(ShrineKind.FallenAngel, "Fallen Angel", (int)ShrineCostKind.Stats, FallenAngelBenefits,
                false, true, false, false, false, true,
                "清单 :714（−1 心容器、机器人 2 护甲、伤害 +25%、+1.5 curse）；ShrineCost.cs:75-79（STATS 成本的心容器分支与减血钳制）"),
            new ShrineRule(ShrineKind.AlternateGun, "Alt Gun", (int)ShrineCostKind.BeatenGame, BeholsterBenefits,
                true, false, false, false, false, false,
                "清单 :732（Breach 换武器皮肤、纯元进度）；FoyerAlternateGunShrineController.cs（只在 foyer，改本端起始枪外观）"),
            // 附加与兜底 ---------------------------------------------------------------------------
            new ShrineRule(ShrineKind.Beholster, "Beholster", (int)ShrineCostKind.CurrentGun, BeholsterBenefits,
                true, true, false, false, true, false,
                "清单 :716（跨局上交 6 把特定枪 → Behold! 协同）；BeholsterShrineController.cs:53-56 Gun01..06ID、:79-103/113-140 标志与 UpdateSpriteVisibility、:144-166 CheckCanBeUsed(m_useCount>10)、:211-243 集齐给六把枪"),
            new ShrineRule(ShrineKind.Simple, "Simple", (int)ShrineCostKind.Money, SimpleBenefits,
                false, true, false, false, false, false,
                "ShrineController.cs:57-146（heal/armor/money/ammo/takesCurrentGun/statModifiers/cleansesCurse 七条原生收益）、:195-203（一次即用掉）"),
            new ShrineRule(ShrineKind.Unknown, "Unknown", NoCostKind, new int[0],
                false, true, false, false, false, false,
                "兜底：门禁位与 cost/benefit 都对不上的 prefab（含 IsHealthArmorSwapShrine 等清单外变体）。策略取最保守的一档：一次性 + 主机裁决 + 不涉及世界物件")
        };

        public static ShrineRule RuleOf(ShrineKind kind)
        {
            for (int i = 0; i < Table.Length; i++) if (Table[i].kind == kind) return Table[i];
            return Table[Table.Length - 1];
        }

        public static bool IsCostKind(int kind)
        {
            return kind >= 0 && kind < CostKindCount;
        }

        // ---- 分类（纯函数；离线夹具按 prefab 的常见组合逐条断言）----
        public static ShrineKind Classify(ShrineMarkers m)
        {
            if (m.beholster) return ShrineKind.Beholster;
            if (m.challenge) return ShrineKind.Challenge;
            if (m.alternateGun) return ShrineKind.AlternateGun;
            if (m.blank) return ShrineKind.Blank;
            if (m.rng) return ShrineKind.Dice;
            if (m.blood) return ShrineKind.Blood;
            if (m.cleanse) return ShrineKind.Cleanse;
            // 原版 Shrine_Companion 预制体自带 IsJunkShrine=true（用于解锁 Ser Junkan），
            // 必须先按 COMPANION 收益识别，避免误判为垃圾祭坛（#2236）。
            if (m.hasCompanionBenefit) return ShrineKind.Companion;
            if (m.junk) return ShrineKind.Junk;
            if (m.glass) return ShrineKind.Glass;
            if (m.hero) return ShrineKind.Hero;
            if (m.healthArmorSwap) return ShrineKind.Unknown;
            if (m.advanced)
            {
                // 无门禁位的 AdvancedShrineController：靠 cost/benefit 组合区分
                // （清单 :714/:728/:730/:714 各自的"用什么换什么"）。
                if (m.costIsCurrentGun && m.benefitIsHealth) return ShrineKind.Peace;
                if (m.incrementMoneyCost && m.benefitIsStats) return ShrineKind.YV;
                if (m.costIsHealthStat && m.benefitIsStats && m.benefitIsCurse) return ShrineKind.FallenAngel;
                if (m.hasSpawnChestBenefit) return ShrineKind.Blank;   // 只有 Blank 神龛的收益表是 SPAWN_CHEST 且无 IsRNGShrine
                if (m.benefitIsAmmoPercent) return ShrineKind.Ammo;
                if (m.benefitIsArmor) return ShrineKind.Junk;
                return ShrineKind.Unknown;
            }
            if (m.simple) return ShrineKind.Simple;
            return ShrineKind.Unknown;
        }

        // 家族缺省的可重复性（实例有 `CanBeReused` 时以实例为准，见调用点）。
        public static bool ReusableByDefault(ShrineKind kind)
        {
            return RuleOf(kind).reusable;
        }

        // ---- 对象 id（与 `EtgMultiplayerEnvironment.EnvironmentId` 同构的 FNV-1a：
        //      同一座神龛在四端算出同一个 id；`roomBase` 让同坐标不同房间不会撞）
        public static int ShrineIdOf(int roomBaseX, int roomBaseY, int doubledX, int doubledY)
        {
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ (uint)ShrineKindObjectTag) * 16777619u;
                hash = (hash ^ (uint)roomBaseX) * 16777619u;
                hash = (hash ^ (uint)roomBaseY) * 16777619u;
                hash = (hash ^ (uint)doubledX) * 16777619u;
                hash = (hash ^ (uint)doubledY) * 16777619u;
                return (int)(hash & 0x7fffffff);
            }
        }

        // 神龛在环境对象命名空间里的 kind 号（与 1..6 不冲突的独立类号；本批不写进环境包，
        // 只作为 id 公式的一部分，保证与其它环境对象不同名空间）。
        public const int ShrineKindObjectTag = 7;

        // 房间身份（P5-9 的 Cleanse"房产"与断言 4）：房间基准坐标的 FNV-1a。
        public static int RoomHashOf(int baseX, int baseY)
        {
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ 0x524F4F4Du) * 16777619u;   // "MOOR"
                hash = (hash ^ (uint)baseX) * 16777619u;
                hash = (hash ^ (uint)baseY) * 16777619u;
                return (int)(hash & 0x7fffffff);
            }
        }

        // ---- 形状校验（`IsCompletePacket` 的真源；与 JammedRules 同形）----
        public static bool IsUseShape(byte[] data, byte revision)
        {
            return IsUseShapeSlice(new PacketSlice(data), revision);
        }

        internal static bool IsUseShapeSlice(PacketSlice data, byte revision)
        {
            if (data.Length != UseSize && data.Length != ChestResultSize) return false;
            if (data.ReadUInt32(0) != WireMagic || data[4] != MsgUse || data[7] != revision) return false;
            if (data[5] > MaxSlots - 1) return false;
            byte flags = data[UseFlagsOffset];
            if ((flags & ~UseFlagKnown) != 0) return false;
            uint decision = data.ReadUInt32(UseDecisionOffset);
            if ((decision & ~UseKnownDecisionBits) != 0) return false;
            uint mode = decision & ~UseOutcomeHostDecided;
            if (mode == UseOutcomeRelay)
            {
                if (data.Length != ChestResultSize || data[32] < 1 || data[32] > 7
                    || data[33] < 1 || data[33] > 2 || data[34] > 2 || data[35] > 2) return false;
                ushort chestFlags = data.ReadUInt16(36);
                if ((chestFlags & ~127) != 0) return false;
                if (!StateRelayPending(data[50]) || StateOutcomeOf(data[50]) != OutcomeOf(flags)
                    || StateDonationSlotOf(data[50]) > DonationSlotCount) return false;
                for (int offset = 38; offset < 50; offset += 4)
                {
                    float coordinate = data.ReadSingle(offset);
                    if (float.IsNaN(coordinate) || float.IsInfinity(coordinate)) return false;
                }
            }
            else if (data.Length != UseSize) return false;
            if (mode != UseEffectRequested && mode != UseOutcomeRequested
                && mode != UseOutcomeRelay && mode != UseCancelled && mode != UseFailed) return false;
            if ((decision & UseOutcomeHostDecided) != 0 && mode != UseOutcomeRelay) return false;
            if (data.ReadInt32(UseShrineIdOffset) <= 0) return false;
            uint txn = data.ReadUInt32(UseTxnOffset);
            if (txn == 0 || txn == uint.MaxValue || data.ReadUInt32(UseBindingOffset) == 0) return false;
            float x = data.ReadSingle(UseXOffset);
            float y = data.ReadSingle(UseYOffset);
            if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(y) || float.IsInfinity(y)) return false;
            byte outcome = (byte)(flags & UseFlagOutcomeMask);
            if (outcome > (byte)ShrineOutcome.RoomClearChest) return false;
            if (mode == UseOutcomeRelay || mode == UseOutcomeRequested)
            {
                if (mode == UseOutcomeRelay && ((decision & UseOutcomeHostDecided) == 0 || outcome == 0)) return false;
                if ((flags & ~UseFlagOutcomeMask) != 0) return false;
                return outcome == 0 ? x == 0 && y == 0
                    : x >= -32768 && x <= 32767 && y >= -32768 && y <= 32767
                        && x == (float)Math.Truncate(x) && y == (float)Math.Truncate(y);
            }
            if (mode == UseCancelled || mode == UseFailed) return flags == 0 && x == 0 && y == 0;
            return outcome == 0 && DonationSlotOf(flags) <= DonationSlotCount;
        }

        public static bool IsStateShape(byte[] data, byte revision)
        {
            return IsStateShapeSlice(new PacketSlice(data), revision);
        }

        internal static bool IsStateShapeSlice(PacketSlice data, byte revision)
        {
            if (data.Length != StateSize) return false;
            if (data.ReadUInt32(0) != WireMagic || data[4] != MsgState || data[7] != revision) return false;
            if (data[5] != 0) return false;
            if ((data[StateFlagsOffset] & ~StateFlagKnown) != 0) return false;
            if (data[StateVerdictOffset] > (byte)ShrineVerdict.Recipe
                || data[StateDonationMaskOffset] > ShrineMeta.DonationMaskAll
                || data.ReadUInt32(StateDonationCompletedRevisionOffset)
                    > data.ReadUInt32(StateDonationRevisionOffset)) return false;
            if (data[StateVerdictOffset] == (byte)ShrineVerdict.Recipe)
                return data.ReadInt32(StateShrineIdOffset) == 0
                    && data.ReadUInt32(StateTxnOffset) == 0
                    && data[StateRequesterOffset] == 0 && data[StateFlagsOffset] == 0
                    && data.ReadUInt32(StateBindingOffset) != 0
                    && data.ReadUInt32(StateDonationRevisionOffset) != 0;
            if (data.ReadInt32(StateShrineIdOffset) <= 0) return false;
            if (data[StateRequesterOffset] > MaxSlots - 1) return false;
            uint txn = data.ReadUInt32(StateTxnOffset);
            if (txn == 0 || data.ReadUInt32(StateBindingOffset) == 0) return false;
            byte flags = data[StateFlagsOffset];
            if (StateDonationSlotOf(flags) > DonationSlotCount
                || StateOutcomeOf(flags) > (byte)ShrineOutcome.RoomClearChest) return false;
            ShrineVerdict verdict = (ShrineVerdict)data[StateVerdictOffset];
            if (verdict == ShrineVerdict.Reserved || verdict == ShrineVerdict.Rejected || verdict == ShrineVerdict.Failed)
                return flags == 0 && txn != uint.MaxValue;
            if (txn == uint.MaxValue && (verdict != ShrineVerdict.Spent || (flags & StateFlagSpent) == 0)) return false;
            if (StateRelayPending(flags) != (StateOutcomeOf(flags) != 0)) return false;
            return true;
        }

        public static byte DonationSlotOf(byte useFlags)
        {
            return (byte)((useFlags & (0x07 << UseFlagDonationShift)) >> UseFlagDonationShift);
        }

        public static byte OutcomeOf(byte useFlags)
        {
            return (byte)(useFlags & UseFlagOutcomeMask);
        }

        public static byte StateOutcomeOf(byte stateFlags)
        {
            return (byte)(stateFlags & StateFlagOutcomeMask);
        }

        public static byte StateDonationSlotOf(byte stateFlags)
        {
            return (byte)((stateFlags & (0x07 << StateFlagDonationShift)) >> StateFlagDonationShift);
        }

        public static bool StateRelayPending(byte stateFlags)
        {
            return (stateFlags & StateFlagRelayPending) != 0;
        }

        // Match BitConverter's native byte order, including float payload bits.
        [StructLayout(LayoutKind.Explicit)]
        private struct NativeWord
        {
            [FieldOffset(0)] public uint U32;
            [FieldOffset(0)] public float F32;
            [FieldOffset(0)] public ushort U16;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;

            public void Store(byte[] packet, int offset)
            {
                packet[offset] = B0;
                packet[offset + 1] = B1;
                packet[offset + 2] = B2;
                packet[offset + 3] = B3;
            }
        }

        private static void WriteNative(byte[] packet, int offset, uint value)
        {
            new NativeWord { U32 = value }.Store(packet, offset);
        }

        private static void WriteNative(byte[] packet, int offset, float value)
        {
            new NativeWord { F32 = value }.Store(packet, offset);
        }

        private static void WriteNative(byte[] packet, int offset, ushort value)
        {
            NativeWord word = new NativeWord { U16 = value };
            packet[offset] = word.B0;
            packet[offset + 1] = word.B1;
        }

        // ---- 组包 ----
        public static byte[] BuildUse(byte revision, byte senderSlot, int shrineId, uint txn, float x, float y,
            uint decision, byte flags, uint requesterBinding = 0)
        {
            byte[] packet = new byte[UseSize];
            WriteUse(packet, revision, senderSlot, shrineId, txn, x, y, decision, flags, requesterBinding);
            return packet;
        }

        private static void WriteUse(byte[] packet, byte revision, byte senderSlot, int shrineId, uint txn,
            float x, float y, uint decision, byte flags, uint requesterBinding)
        {
            WriteNative(packet, 0, WireMagic);
            packet[4] = MsgUse;
            packet[5] = senderSlot;
            packet[UseFlagsOffset] = flags;
            packet[7] = revision;
            WriteNative(packet, UseShrineIdOffset, unchecked((uint)shrineId));
            WriteNative(packet, UseTxnOffset, txn);
            WriteNative(packet, UseXOffset, x);
            WriteNative(packet, UseYOffset, y);
            WriteNative(packet, UseDecisionOffset, decision);
            WriteNative(packet, UseBindingOffset, requesterBinding);
        }

        public static byte[] BuildState(byte revision, byte senderSlot, int shrineId, ShrineVerdict verdict, uint txn,
            byte requesterSlot, byte flags, uint requesterBinding = 0, byte donationMask = 0, uint donationRevision = 0,
            uint donationCompletedRevision = 0)
        {
            byte[] packet = new byte[StateSize];
            WriteNative(packet, 0, WireMagic);
            packet[4] = MsgState;
            packet[5] = senderSlot;
            packet[StateFlagsOffset] = flags;
            packet[7] = revision;
            WriteNative(packet, StateShrineIdOffset, unchecked((uint)shrineId));
            packet[StateVerdictOffset] = (byte)verdict;
            WriteNative(packet, StateTxnOffset, txn);
            packet[StateRequesterOffset] = requesterSlot;
            WriteNative(packet, StateBindingOffset, requesterBinding);
            packet[StateDonationMaskOffset] = donationMask;
            WriteNative(packet, StateDonationRevisionOffset, donationRevision);
            WriteNative(packet, StateDonationCompletedRevisionOffset, donationCompletedRevision);
            return packet;
        }

        public static byte[] BuildChestResult(byte revision, byte requesterSlot, int shrineId, uint txn,
            float cellX, float cellY, ShrineOutcome outcome, uint requesterBinding, ShrineChestResult result)
        {
            byte[] packet = new byte[ChestResultSize];
            WriteUse(packet, revision, requesterSlot, shrineId, txn, cellX, cellY,
                UseOutcomeRelay | UseOutcomeHostDecided, (byte)outcome, requesterBinding);
            packet[32] = result.prefab;
            packet[33] = result.lootKind;
            packet[34] = result.chestType;
            packet[35] = result.identifier;
            WriteNative(packet, 36, result.flags);
            WriteNative(packet, 38, result.x);
            WriteNative(packet, 42, result.y);
            WriteNative(packet, 46, result.z);
            packet[50] = result.stateFlags;
            return packet;
        }

        public static bool ReadUse(byte[] data, byte revision, out ShrineUseFields fields)
        {
            fields = new ShrineUseFields();
            if (!IsUseShape(data, revision)) return false;
            fields.senderSlot = data[5];
            fields.flags = data[UseFlagsOffset];
            fields.shrineId = BitConverter.ToInt32(data, UseShrineIdOffset);
            fields.txn = BitConverter.ToUInt32(data, UseTxnOffset);
            fields.x = BitConverter.ToSingle(data, UseXOffset);
            fields.y = BitConverter.ToSingle(data, UseYOffset);
            fields.decision = BitConverter.ToUInt32(data, UseDecisionOffset);
            fields.requesterBinding = BitConverter.ToUInt32(data, UseBindingOffset);
            if (data.Length == ChestResultSize)
                fields.chest = new ShrineChestResult { prefab = data[32], lootKind = data[33],
                    chestType = data[34], identifier = data[35], flags = BitConverter.ToUInt16(data, 36),
                    x = BitConverter.ToSingle(data, 38), y = BitConverter.ToSingle(data, 42),
                    z = BitConverter.ToSingle(data, 46), stateFlags = data[50] };
            return true;
        }

        public static bool ReadState(byte[] data, byte revision, out ShrineStateFields fields)
        {
            fields = new ShrineStateFields();
            if (!IsStateShape(data, revision)) return false;
            fields.senderSlot = data[5];
            fields.flags = data[StateFlagsOffset];
            fields.shrineId = BitConverter.ToInt32(data, StateShrineIdOffset);
            fields.verdict = (ShrineVerdict)data[StateVerdictOffset];
            fields.txn = BitConverter.ToUInt32(data, StateTxnOffset);
            fields.requesterSlot = data[StateRequesterOffset];
            fields.requesterBinding = BitConverter.ToUInt32(data, StateBindingOffset);
            fields.donationMask = data[StateDonationMaskOffset];
            fields.donationRevision = BitConverter.ToUInt32(data, StateDonationRevisionOffset);
            fields.donationCompletedRevision = BitConverter.ToUInt32(data, StateDonationCompletedRevisionOffset);
            return true;
        }

        // ---- 数值规则的**纯镜像**（每条都钉在原生行号上；离线夹具逐条断言）----

        // Blank 神龛的递减概率：初始 0.9、每次 −0.45、下限 0.25（`AdvancedShrineController.cs:57` 初值、
        // `:559-560` `Mathf.Max(0.25f, m_curChance - 0.45f)`）。`uses` = 主机累计的已出箱次数。
        public const float BlankShrineChanceStart = 0.9f;
        public const float BlankShrineChanceStep = 0.45f;
        public const float BlankShrineChanceFloor = 0.25f;

        public static float BlankShrineChance(int uses)
        {
            if (uses < 0) uses = 0;
            float chance = BlankShrineChanceStart - BlankShrineChanceStep * uses;
            return chance < BlankShrineChanceFloor ? BlankShrineChanceFloor : chance;
        }

        // Y.V. 神龛：首次 10 shells、每次 +10
        // （`AdvancedShrineController.cs:29-30` 默认 `IncrementMoneyCostAmount = 10`、`:389-397` 每次把
        //  money 成本的 `cost` 加上该量）。`uses` = 主机累计使用次数。
        public const int YvShrineBaseCost = 10;
        public const int YvShrineCostStep = 10;

        public static int YvShrineCost(int uses)
        {
            if (uses < 0) uses = 0;
            return YvShrineBaseCost + YvShrineCostStep * uses;
        }

        // Hero 神龛的 curse 目标（`AdvancedShrineController.cs:341-352`）：`num = (m_useCount <= 0) ? 5 : 9`，
        // 当前 curse ≥ 5 时直接 9；收益是"补到目标值"（差额用 ADDITIVE 写入）。
        // **现场核实的一条**：`Interact`（`:541-556`）在起对话**之前**就 `m_useCount++`，
        // 所以 `DoShrineEffect` 里读到的 `m_useCount` 恒 ≥ 1 ⇒ 原生实际总是取 9（不是清单 §2.7.2
        // 写的"首次 5、第二次 9"）。这个函数只是把那条表达式**照原样**留作规则层的可断言读数，
        // 框架**不应用**它 —— 应用者是交互者本端跑的原生 `DoShrineEffect`。
        public static int HeroShrineCurseTarget(int currentCurse, int uses)
        {
            int target = uses <= 0 ? 5 : 9;
            if (currentCurse >= 5) target = 9;
            return target;
        }

        // Hero 神龛的可用门禁（`:479-482`）：curse ≥ 9 不可用。
        public const int HeroShrineMaxCurse = 9;

        public static bool HeroShrineUsable(int currentCurse)
        {
            return currentCurse < HeroShrineMaxCurse;
        }

        // Cleanse 神龛：报价 = 每点 curse 的单价 × 总 curse（`AdvancedShrineController.cs:494-500` 的
        // 显示串与 `ShrineCost.CheckCost` 的 MONEY_PER_CURSE 分支 `:80-81` 同形）。
        // 负 curse 时 `cost * curse` 为负 ⇒ CheckCost 恒真、ApplyCost 反向付钱（`:140-142`）。
        public static int CleanseShrinePrice(int costPerCurse, int totalCurse)
        {
            return costPerCurse * totalCurse;
        }

        public static bool CleanseShrineUsable(int totalCurse)
        {
            return totalCurse != 0;   // `:475-478`
        }

        // 成本门的 10 条分支镜像（`decompiled/ShrineCost.cs:37-94`）。
        // 机器人/心容器两条特殊分支（`:75-79`）逐字保留。
        public static bool CheckCost(ShrineCostKind kind, int cost, ShrineCostSnapshot s)
        {
            switch (kind)
            {
                case ShrineCostKind.Money:
                    return s.currency >= cost;                                        // :40-41
                case ShrineCostKind.Health:
                    if (s.armorConversion && s.robot) return s.armor > cost * 2;      // :43-45
                    return s.health > cost;                                           // :46
                case ShrineCostKind.Armor:
                    return s.armor >= cost;                                           // :48
                case ShrineCostKind.Blank:
                    return s.blanks >= cost;                                          // :50
                case ShrineCostKind.Key:
                    if (s.infiniteKeys) return true;                                  // :52-53
                    return s.keyBullets >= cost;                                      // :54
                case ShrineCostKind.CurrentGun:
                    return s.hasCurrentGun && s.currentGunDroppable && !s.currentGunInfiniteAmmo;  // :56-57
                case ShrineCostKind.BeatenGame:
                    if (!s.hasPast) return true;                                      // :59-60
                    return s.killedPast;                                              // :62
                case ShrineCostKind.Stats:
                    if (s.robot && s.armorConversion && s.statIsHealth && s.statAmount * -2f < s.armor)
                        return true;                                                  // :66-69
                    if (s.statIsHealth && s.statAmount * -1f >= s.maxHealth) return false;  // :70-73
                    return true;                                                      // :74
                case ShrineCostKind.MoneyPerCurse:
                    return s.currency >= cost * s.totalCurse;                         // :80-81
                case ShrineCostKind.SpecificItem:
                    return s.hasSpecificPassive;                                      // :83-92
                default:
                    return false;                                                     // :93-94
            }
        }

        // 加权抽签：与原生 `GetRandomCost`/`GetRandomBenefit` 的累积和算法同构
        // （`AdvancedShrineController.cs:139-166`：`r = Random.value * total`，累加到 `acc >= r` 的那一项）。
        // `unitRoll` 就是 `Random.value`。**四端给定同一张权重表与同一个 roll 必得同一项**
        // —— 设计包 §4.5 的断言 8 断的就是这个函数（roll 由谁产生见 EtgMultiplayerShrines 的说明）。
        public static int PickWeighted(float[] weights, float unitRoll)
        {
            if (weights == null || weights.Length == 0) return -1;
            float total = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                float weight = weights[i];
                if (float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0f) return -1;
                total += weight;
            }
            if (total <= 0f) return -1;
            if (unitRoll < 0f) unitRoll = 0f;
            if (unitRoll >= 1f) unitRoll = 0.99999994f;
            float target = unitRoll * total;
            float acc = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                acc += weights[i];
                if (acc >= target) return i;
            }
            return weights.Length - 1;
        }

    }

    // ============================================================================================
    // 主机权威的"神龛消耗账"。
    //   · 本层已消耗（`spent`）：**非 reuse 型**神龛一旦被任一端用掉，本层其余端不得再用
    //     （设计包 §4.1 的"现状真问题"就是它每端各存一份）。
    //   · 累计次数（`ShrineMeta.usesByShrine`）：跨层保留（Y.V. 递增价 / Blank 递减概率的输入）。
    //   · (shrineId, txn) 幂等：同一笔提交重发**只登记一次**，回同一个裁决（设计包断言 4）。
    //   · Beholster 上交掩码：主机持有，逐位镜像进各端原生 `GungeonFlags.SHRINE_BEHOLSTER_GUN_0x`。
    // 全部是纯数据 + 纯函数 ⇒ 离线夹具可以直接构造它跑完 8 条边界。
    // ============================================================================================
    // 一笔 0x96 的三种形态（与 `ShrineRules.UseEffectRequested` 等三个 decision 位一一对应）。
    public enum ShrineUseKind
    {
        Consumption = 0,     // phase 1：请求裁决一次"用掉"
        OutcomeRequest = 1,  // phase 2：请主机回放一个世界物件结果
        OutcomeRelay = 2,    // host → all：主机回放
        Cancel = 3,
        Failure = 4
    }

    public struct ShrineUseRequest
    {
        public int shrineId;
        public uint txn;
        public int requesterSlot;
        public uint requesterBinding;
        public ShrineUseKind kind;
        public bool known;              // 主机在本端找得到这座神龛（含换层/漂移后的陈旧请求判负）
        public bool inRange;            // 交互者的观测位置在交互距离内
        public bool gateFailed;         // 发起端自己的本地成本门禁已判失败
        public bool reusable;           // 实例/家族的 CanBeReused
        public ShrineOutcome outcome;   // 收益会生成的世界物件（None = 无）
        public bool hostRoll;           // 请求主机掷点（Blank 神龛）
        public int donationSlot;        // Beholster 上交槽位（0 = 无）
        public bool worldObjectBenefit;
        public int cellX, cellY;
    }

    public struct ShrineTransactionKey : IEquatable<ShrineTransactionKey>
    {
        public readonly int shrineId, slot;
        public readonly uint binding, txn;
        public ShrineTransactionKey(int shrineId, int slot, uint binding, uint txn)
        {
            this.shrineId = shrineId; this.slot = slot; this.binding = binding; this.txn = txn;
        }
        public bool Equals(ShrineTransactionKey other)
        {
            return shrineId == other.shrineId && slot == other.slot && binding == other.binding && txn == other.txn;
        }
        public override bool Equals(object value) { return value is ShrineTransactionKey && Equals((ShrineTransactionKey)value); }
        public override int GetHashCode()
        {
            unchecked { return (((shrineId * 397) ^ slot) * 397 ^ (int)binding) * 397 ^ (int)txn; }
        }
    }

    public struct ShrineDecision
    {
        public ShrineVerdict verdict;
        public byte stateFlags;
        public byte donationMask;
        public uint donationRevision;
        public uint donationCompletedRevision;
        public bool duplicate;          // 这是 (shrineId, txn) 的重复提交
        public bool relay;              // 主机需要回放（phase 2 请求 / relay 本身）
        public bool relayToAll;         // 主机要把这一份 0x96 广播给全体
    }

    public sealed class ShrineUseLedger
    {
        public const int MaxVerdicts = 4096;

        private readonly HashSet<int> spent = new HashSet<int>();
        private readonly Dictionary<int, int> spentOwner = new Dictionary<int, int>();
        private sealed class Transaction
        {
            public ShrineUseRequest request;
            public ShrineDecision decision;
            public ShrineOutcome outcome;
            public int cellX, cellY;
        }
        private readonly Dictionary<ShrineTransactionKey, Transaction> verdicts =
            new Dictionary<ShrineTransactionKey, Transaction>();
        private readonly Dictionary<int, ShrineTransactionKey> reservations = new Dictionary<int, ShrineTransactionKey>();
        private readonly Dictionary<int, float> reservationIssuedAt = new Dictionary<int, float>();
        private readonly Dictionary<int, ShrineTransactionKey> spentTransactions = new Dictionary<int, ShrineTransactionKey>();
        private readonly Dictionary<int, byte> spentFlags = new Dictionary<int, byte>();
        private readonly Dictionary<int, int> uses = new Dictionary<int, int>();
        public byte beholsterDonationMask;
        public uint beholsterDonationRevision;
        public uint beholsterCompletedRevision;

        // 已退役原中继计数（#1453）：OutcomeRelay 被 Decide 拒绝，真实中继包发送已并入 EtgMultiplayerPlugin 的 FlushShrineDeliveries / RefreshShrineChestDeliveries 并由 shrineRelaysSent 统计。
        public long Grants, Spends, Duplicates, Rejects, FloorResets, Donations;

        public static long KeyOf(int shrineId, uint txn)
        {
            return ((long)shrineId << 32) | (long)txn;
        }

        public static ShrineTransactionKey KeyOf(ShrineUseRequest request)
        {
            return new ShrineTransactionKey(request.shrineId, request.requesterSlot, request.requesterBinding, request.txn);
        }

        public bool TrySpent(int shrineId, out ShrineTransactionKey key, out byte flags)
        {
            flags = 0;
            if (!spentTransactions.TryGetValue(shrineId, out key)) return false;
            spentFlags.TryGetValue(shrineId, out flags);
            return true;
        }

        public bool IsSpent(int shrineId)
        {
            return spent.Contains(shrineId);
        }

        public int OwnerOf(int shrineId)
        {
            int slot;
            return spentOwner.TryGetValue(shrineId, out slot) ? slot : -1;
        }

        public int UseCountOf(int shrineId)
        {
            int count;
            return uses.TryGetValue(shrineId, out count) ? count : 0;
        }

        public int SpentCount { get { return spent.Count; } }

        // 已消耗集合的只读拷出（调用方自带 scratch 列表，避免每次重播都分配）。
        public void CopySpentIds(List<int> into)
        {
            if (into == null) return;
            foreach (int id in spent) into.Add(id);
        }

        public int TrackedShrines { get { return uses.Count; } }
        internal bool HasTransaction(ShrineTransactionKey key) { return verdicts.ContainsKey(key); }

        // 换层：本层的"已消耗"与幂等台账都随层清空（每层的神龛是新实例），累计次数保留。
        // 与 `P0-3 H1/H2`（环境账本跨层不清）是同一条纪律的正例。
        public void ClearFloor()
        {
            spent.Clear();
            spentOwner.Clear();
            verdicts.Clear();
            reservations.Clear();
            reservationIssuedAt.Clear();
            spentTransactions.Clear();
            spentFlags.Clear();
            FloorResets++;
        }

        public void ResetRun()
        {
            ClearFloor();
            uses.Clear();
            beholsterDonationMask = 0;
            beholsterDonationRevision = 0;
            beholsterCompletedRevision = 0;
        }

        private void RemoveReservationIfOwned(int shrineId, ShrineTransactionKey key)
        {
            ShrineTransactionKey current;
            if (reservations.TryGetValue(shrineId, out current) && current.Equals(key))
            {
                reservations.Remove(shrineId);
                reservationIssuedAt.Remove(shrineId);
            }
        }

        private bool AwaitingDonationSettlement(ShrineTransactionKey key)
        {
            return key.slot != 0 && verdicts[key].request.donationSlot != 0;
        }

        public int ReleaseReservationsForSlot(int slot, uint requesterBinding)
        {
            if (reservations.Count == 0) return 0;
            List<int> releaseIds = null;
            foreach (KeyValuePair<int, ShrineTransactionKey> entry in reservations)
            {
                ShrineTransactionKey key = entry.Value;
                if (key.slot == slot && (requesterBinding == 0u || key.binding == requesterBinding)
                    && !AwaitingDonationSettlement(key))
                {
                    if (releaseIds == null) releaseIds = new List<int>();
                    releaseIds.Add(entry.Key);
                }
            }
            if (releaseIds == null) return 0;
            for (int i = 0; i < releaseIds.Count; i++)
            {
                int shrineId = releaseIds[i];
                ShrineTransactionKey key = reservations[shrineId];
                reservations.Remove(shrineId);
                reservationIssuedAt.Remove(shrineId);
                Transaction tx;
                if (verdicts.TryGetValue(key, out tx) && tx.decision.verdict == ShrineVerdict.Reserved)
                {
                    tx.decision = new ShrineDecision
                    {
                        verdict = ShrineVerdict.Rejected,
                        donationMask = beholsterDonationMask,
                        donationRevision = beholsterDonationRevision,
                        donationCompletedRevision = beholsterCompletedRevision
                    };
                }
            }
            return releaseIds.Count;
        }

        public int ReleaseExpiredReservations(float nowSeconds, float maxAgeSeconds, bool skipHostSlot)
        {
            if (maxAgeSeconds <= 0f || reservations.Count == 0) return 0;
            List<int> expiredIds = null;
            foreach (KeyValuePair<int, ShrineTransactionKey> entry in reservations)
            {
                if (skipHostSlot && entry.Value.slot == 0) continue;
                if (AwaitingDonationSettlement(entry.Value)) continue;
                float issuedAt;
                if (reservationIssuedAt.TryGetValue(entry.Key, out issuedAt)
                    && (nowSeconds < issuedAt || nowSeconds - issuedAt >= maxAgeSeconds))
                {
                    if (expiredIds == null) expiredIds = new List<int>();
                    expiredIds.Add(entry.Key);
                }
            }
            if (expiredIds == null) return 0;
            for (int i = 0; i < expiredIds.Count; i++)
            {
                int shrineId = expiredIds[i];
                ShrineTransactionKey key = reservations[shrineId];
                reservations.Remove(shrineId);
                reservationIssuedAt.Remove(shrineId);
                Transaction tx;
                if (verdicts.TryGetValue(key, out tx) && tx.decision.verdict == ShrineVerdict.Reserved)
                {
                    tx.decision = new ShrineDecision
                    {
                        verdict = ShrineVerdict.Rejected,
                        donationMask = beholsterDonationMask,
                        donationRevision = beholsterDonationRevision,
                        donationCompletedRevision = beholsterCompletedRevision
                    };
                }
            }
            return expiredIds.Count;
        }

        // Reserve before native work, then commit only the same owner's immutable completion.
        public ShrineDecision Decide(ShrineUseRequest request)
        {
            return Decide(request, 0f);
        }

        public ShrineDecision Decide(ShrineUseRequest request, float nowSeconds)
        {
            ShrineDecision rejected = new ShrineDecision { verdict = ShrineVerdict.Rejected,
                donationMask = beholsterDonationMask, donationRevision = beholsterDonationRevision,
                donationCompletedRevision = beholsterCompletedRevision };
            if (request.shrineId <= 0 || request.txn == 0 || request.txn == uint.MaxValue
                || request.requesterSlot < 0 || request.requesterSlot >= ShrineRules.MaxSlots
                || request.requesterBinding == 0 || request.kind == ShrineUseKind.OutcomeRelay) return rejected;
            ShrineTransactionKey key = KeyOf(request);
            Transaction prior;
            if (verdicts.TryGetValue(key, out prior))
            {
                if (request.kind == ShrineUseKind.Consumption)
                {
                    if (request.gateFailed != prior.request.gateFailed || request.hostRoll != prior.request.hostRoll
                        || request.donationSlot != prior.request.donationSlot) return rejected;
                    return Duplicate(prior.decision);
                }
                if (request.kind == ShrineUseKind.Cancel)
                {
                    if (prior.decision.verdict == ShrineVerdict.Reserved)
                    {
                        RemoveReservationIfOwned(request.shrineId, key);
                        prior.decision = rejected;
                        return rejected;
                    }
                    return Duplicate(prior.decision);
                }
                if (request.kind == ShrineUseKind.Failure)
                {
                    if (prior.decision.verdict == ShrineVerdict.Reserved)
                    {
                        RemoveReservationIfOwned(request.shrineId, key);
                        prior.decision = new ShrineDecision
                        {
                            verdict = ShrineVerdict.Failed,
                            donationMask = beholsterDonationMask,
                            donationRevision = beholsterDonationRevision,
                            donationCompletedRevision = beholsterCompletedRevision
                        };
                    }
                    return Duplicate(prior.decision);
                }
                if (request.kind != ShrineUseKind.OutcomeRequest) return rejected;
                if (prior.decision.verdict == ShrineVerdict.Granted)
                    return request.outcome == prior.outcome && request.cellX == prior.cellX && request.cellY == prior.cellY
                        ? Duplicate(prior.decision) : rejected;
                if (prior.decision.verdict != ShrineVerdict.Reserved
                    || (byte)request.outcome > (byte)ShrineOutcome.RoomClearChest
                    || (request.outcome != ShrineOutcome.None && !prior.request.worldObjectBenefit && !prior.request.hostRoll)
                    || (request.outcome == ShrineOutcome.None && (request.cellX != 0 || request.cellY != 0))) return rejected;
                byte donationSlot = (byte)prior.request.donationSlot;
                if (donationSlot != 0)
                {
                    byte bit = (byte)(1 << (donationSlot - 1));
                    if ((beholsterDonationMask & bit) == 0) { beholsterDonationMask |= bit; Donations++; }
                    beholsterDonationRevision++;
                }
                ShrineDecision committed = new ShrineDecision { verdict = ShrineVerdict.Granted,
                    donationMask = beholsterDonationMask, donationRevision = beholsterDonationRevision,
                    donationCompletedRevision = beholsterCompletedRevision,
                    relay = request.outcome != ShrineOutcome.None,
                    relayToAll = request.outcome != ShrineOutcome.None,
                    stateFlags = ComposeStateFlags(request.outcome, request.outcome != ShrineOutcome.None, donationSlot) };
                if (!prior.request.reusable || (donationSlot != 0 && beholsterDonationMask == 0x3F))
                {
                    committed.stateFlags |= ShrineRules.StateFlagSpent;
                    spent.Add(request.shrineId);
                    spentOwner[request.shrineId] = request.requesterSlot;
                    spentTransactions[request.shrineId] = key;
                    spentFlags[request.shrineId] = (byte)(committed.stateFlags
                        & ~(ShrineRules.StateFlagOutcomeMask | ShrineRules.StateFlagRelayPending));
                    if (donationSlot != 0 && beholsterDonationMask == ShrineMeta.DonationMaskAll)
                    {
                        committed.donationMask = beholsterDonationMask = 0;
                        committed.donationCompletedRevision = beholsterCompletedRevision = beholsterDonationRevision;
                    }
                }
                RemoveReservationIfOwned(request.shrineId, key);
                NoteUse(request.shrineId);
                prior.outcome = request.outcome; prior.cellX = request.cellX; prior.cellY = request.cellY;
                prior.decision = committed;
                Grants++;
                return committed;
            }
            // Tombstones survive until the floor ends; reaching capacity never reopens an old transaction.
            if (verdicts.Count >= MaxVerdicts || (uses.Count >= ShrineMeta.MaxUseEntries && !uses.ContainsKey(request.shrineId)))
                return rejected;
            if (request.kind != ShrineUseKind.Consumption && request.kind != ShrineUseKind.Cancel) return rejected;
            ShrineDecision decision = rejected;
            if (request.kind == ShrineUseKind.Consumption && request.known && request.inRange && !request.gateFailed
                && request.donationSlot >= 0 && request.donationSlot <= ShrineRules.DonationSlotCount
                && (request.donationSlot == 0 || (beholsterDonationMask & (1 << (request.donationSlot - 1))) == 0))
            {
                if (spent.Contains(request.shrineId))
                {
                    decision.verdict = ShrineVerdict.Spent;
                    decision.stateFlags = spentFlags[request.shrineId];
                    Spends++;
                }
                else if (!reservations.ContainsKey(request.shrineId))
                {
                    decision.verdict = ShrineVerdict.Reserved;
                    reservations[request.shrineId] = key;
                    reservationIssuedAt[request.shrineId] = nowSeconds;
                }
            }
            if (decision.verdict == ShrineVerdict.Rejected) Rejects++;
            verdicts.Add(key, new Transaction { request = request, decision = decision });
            return decision;
        }

        private ShrineDecision Duplicate(ShrineDecision decision)
        {
            decision.duplicate = true;
            Duplicates++;
            return decision;
        }

        private int NoteUse(int shrineId)
        {
            int count;
            if (!uses.TryGetValue(shrineId, out count)) count = 0;
            if (count < ShrineMeta.MaxUseCount) count++;
            uses[shrineId] = count;
            return count;
        }

        public static byte ComposeStateFlags(ShrineOutcome outcome, bool relayPending, byte donationSlot)
        {
            byte flags = (byte)((byte)outcome & ShrineRules.StateFlagOutcomeMask);
            if (relayPending) flags |= ShrineRules.StateFlagRelayPending;
            if (donationSlot >= 1 && donationSlot <= ShrineRules.DonationSlotCount)
                flags |= (byte)((donationSlot & 0x07) << ShrineRules.StateFlagDonationShift);
            return flags;
        }

        // 主机 → checkpoint 的持久块（P5-9）。累计次数与上交掩码上线；本层台账不上线。
        public ShrineMeta CaptureMeta()
        {
            ShrineMeta meta = new ShrineMeta();
            meta.beholsterDonationMask = beholsterDonationMask;
            foreach (KeyValuePair<int, int> pair in uses)
            {
                if (pair.Key <= 0 || pair.Value <= 0) continue;
                meta.usesByShrine[pair.Key] = (byte)(pair.Value > ShrineMeta.MaxUseCount
                    ? ShrineMeta.MaxUseCount : pair.Value);
            }
            return meta;
        }

        // checkpoint → 主机（恢复 continuation 时）。累计次数替回，本层台账从零开始。
        public void RestoreMeta(ShrineMeta meta)
        {
            ClearFloor();
            uses.Clear();
            beholsterDonationMask = 0;
            beholsterDonationRevision = 1;
            beholsterCompletedRevision = 0;
            if (meta == null) return;
            beholsterDonationMask = meta.beholsterDonationMask;
            foreach (KeyValuePair<int, byte> pair in meta.usesByShrine) uses[pair.Key] = pair.Value;
        }

        // 跑批可断言的读数。
        public string Describe()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("shrine=[grant=").Append(Grants).Append(":spent=").Append(Spends)
                .Append(":dup=").Append(Duplicates).Append(":rej=").Append(Rejects)
                .Append(":floorReset=").Append(FloorResets)
                .Append(":tracked=").Append(uses.Count).Append(":don=").Append(beholsterDonationMask)
                .Append(":donN=").Append(Donations).Append(']');
            return sb.ToString();
        }
    }
}
