using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // P5-12（同伴/宠物/随从 16 种）+ P5-13（Guon 石 / 环绕体）——**各端本地重建表现**。
    //
    // ── 用户裁定（2026-09-20）────────────────────────────────────────────
    // 不做主机权威模拟、不造远端 `PlayerController` 代理主体；只保证"别人的屏幕上能看到、
    // 行为与动画表现正确"。于是本文件只做一件事：**持有端上报身份 + 真实位置 + 动画格 + 相位，其余各端用
    // 同一个原生预制体在本地重建一份纯表现副本**。
    //
    // ── 为什么必须走这条路（源码判据）────────────────────────────────────
    // 原生的同伴只有一条管线（4 个入口都汇到它）：
    //   道具 → `EnemyDatabase.GetOrLoadByGuid(guid)` → Instantiate AIActor(预制体)
    //   → `GetOrAddComponent<CompanionController>()` → `CompanionController.Initialize(PlayerController)`
    //   → `owner.companions.Add(base.aiActor)`（`decompiled/CompanionController.cs:94-153`）
    //   入口：`CompanionItem.cs:46-84`、`MulticompanionItem.cs:30-45`、
    //         `CompanionSynergyProcessor.cs:32-46`、`ActiveSummonItem.cs:48-60`
    // 那个 `PlayerController` 只存在于**持有者自己那一端**：主机对远端玩家只有 ghost
    // （`MakeGhost` 销毁除 tk2d 视觉栈以外的全部 MonoBehaviour，`src/EtgMultiplayerMod.cs:3294-3309`），
    // 而 `CompanionFollowPlayerBehavior` 一旦拿不到 `aiActor.CompanionOwner` 就会**回退跟随
    // `GameManager.Instance.PrimaryPlayer`**（`decompiled/CompanionFollowPlayerBehavior.cs:68-71,129-132`）
    // ⇒ 在别的端用原生逻辑重建，远端玩家的所有同伴都会跟着**本机玩家**跑。
    // 所以本模块自己驱动位置/动画，并把原生预制体上除视觉以外的组件全部销毁：
    //   · `AIActor`/`HealthHaver`/`SpeculativeRigidbody`/`AIBulletBank`/`AIShooter`/
    //     `BehaviorSpeculator`/`CompanionController` 全销毁 ⇒ **不参与权威判定、不产生伤害/掉落、不挡子弹**；
    //   · Collider/Rigidbody 全销毁 ⇒ 与 ghost 同判据：不吃子弹、不推人；
    //   · `tk2dSpriteAnimator` 保留但**禁用**，由本模块按持有端上报的 (clip, frame) 逐帧贴图
    //     —— 原生帧上挂着动画事件（音效/VFX/行为），敌人副本也是同一个判据
    //     （"never replay native AI or animation events"，`src/EtgMultiplayerMod.cs:1920-1924`）；
    //     两次上报之间按 clip 自己的 `fps`/`wrapMode` 本地推进（`decompiled/tk2dSpriteAnimationClip.cs:5-27`），
    //     于是动画观感不取决于采样率。
    //   · 跟随目标的**回退坑**在这里被彻底绕开：副本没有 `CompanionController`、没有行为树，
    //     位置按持有端sourceTick插值真实世界XY，锚点只维持既有玩家就绪/租约判据。
    //
    // ── Guon 石（P5-13）与"挡弹"的判断 ──────────────────────────────────
    // Guon 的代码族是 `IounStoneOrbitalItem : PlayerOrbitalItem`（`decompiled/IounStoneOrbitalItem.cs:5`），
    // 每个物品挂在 `PlayerOrbitalItem.OrbitalPrefab`（`PlayerOrbital`）上，由
    // `PlayerOrbitalItem.CreateOrbital` 实例化并 `Initialize(owner)`（`PlayerOrbitalItem.cs:36-54,164-173`、
    // `PlayerOrbital.cs:127-152`）。"转速 2 倍/距离更远"（Blue）与分层全部是**预制体字段**
    // （`PlayerOrbital.orbitRadius:31`、`orbitDegreesPerSecond:33`；分层判据
    // `CalculateTargetTier:106-124`）⇒ 本模块从持有端读真实位置、相位，从预制体读旋转与表现参数，
    // 不硬编码任何一种 Guon。
    //
    // **挡弹属玩法判定，不是表现**：敌方子弹在与 `PlayerHitBox` 层相撞时命中环绕体的
    // `SpeculativeRigidbody`（层矩阵 `decompiled/CollisionLayerMatrix.cs:12`：Projectile 行含
    // PlayerHitBox；环绕体就在该层），弹体侧 `Projectile.OnRigidbodyCollision` 用
    // `otherRigidbody.GetComponent<PlayerOrbital>()` 判出"撞的是石"（`decompiled/Projectile.cs:2026`），
    // 因此**禁止反弹**（:2093）并走 `HandleNormalProjectileDeath(..., allowProjectileSpawns:false)`
    // （:2164、:2337）——弹体是**真的被销毁**，任何观察 projectile 集合的对端都看得见；
    // `BulletScript` 弹同理（`decompiled/Brave.BulletScript/Bullet.cs:277-279`）。
    // 而本 mod 的敌方子弹由**主机**捕获并广播（`src/EtgMultiplayerProjectiles.cs:70-80,203-230`），
    // 客户端副本只是被快照驱动的画像。⇒ 取舍：
    //   · 持有者**本端**的挡弹是原生行为，原样成立（不需要本模块做任何事）；
    //   · 其余端上用一份"没有碰撞体、不参与模拟"的表现副本去挡弹，只会在本地**吃掉权威端仍然
    //     存在的弹体**（下一拍快照又把它建回来 ⇒ 闪烁/跳变），或在主机上凭空造出第二个权威。
    //     ⇒ 本模块**只呈现环绕与动画，不重建挡弹**：这份副本恒有 0 个碰撞体，
    //     诊断行里的 `blocked=0` 就是这条判据的可验证形态。
    //
    // ── 覆盖判据（结构式，不依赖资产名）──────────────────────────────────
    //   kind=1 `AIActor` 同伴：枚举 `PlayerController.companions`（`decompiled/PlayerController.cs:183`；
    //     16 种里所有存在的同伴最终都落在这个列表，`CompanionController.cs:152`），身份取
    //     `AIActor.EnemyGuid`（`AIActor.cs:78`）；接收端用 `EnemyDatabase.GetOrLoadByGuid` 还原
    //     —— 与游戏自己 `CompanionItem.cs:75` 完全同一个入口。
    //   kind=2 环绕体：枚举 `PlayerController.orbitals`（`PlayerController.cs:177`），接受
    //     `PlayerOrbital`；身份优先取 `SourceItem.PickupObjectId`（`PlayerOrbital.cs:83`，由
    //     `PlayerOrbitalItem.CreateOrbital` 回填），`SourceItem == null` 时取**创建者物品**的 id
    //     （`TryResolveSourceLessOrbitalOwner`）⇒ 接收端
    //     `PickupObjectDatabase.GetById(id) as PlayerOrbitalItem` 的 `OrbitalPrefab`，
    //     不命中时回退到该物品上的 `OrbitalSynergyProcessor.OrbitalPrefab`。
    //     9 种 Guon 全在此族内（含神龛发的 Glass Guon，id 565，走
    //     `ShrineBenefit.cs:156-157` → 物品 `Pickup` ⇒ `SourceItem` 一定非空）。
    //   kind=4 悬浮召唤枪（#226）：`HoveringGunController`（`decompiled/HoveringGunController.cs:5`）不是
    //     `PlayerOrbital`：OVERHEAD 形态根本不进 `owner.orbitals`，目标枪/创建者也不在自身可读字段里。
    //     所以在原生创建入口（`HoveringGunSynergyProcessor.Enable` / `OnActiveItemUsedSynergyProcessor.EnableHoveringGun`）
    //     登记 controller→{目标枪 id, hover 下标, 创建者种类}，身份/姿态以 12B definition 上线
    //     （`CompanionsWire.HoverPoseLength`）；接收端只重建纯表现代理，不跑 Initialize/Fire/扣弹。
    // 不在上述三类里的（`PlayerOrbitalFollower`、**连创建者都定不出来**的环绕体、不入 `companions`
    // 的裸召唤物如 MicroCucco）不重建、只计数（`skippedKind`/`skippedId`），原因见各自注释。
    // `SourceItem == null` **本身不是**跳过理由 —— 原生有两条合法链不写它
    // （见 `TryResolveSourceLessOrbitalOwner`），它们按创建者 id 正常上线；诊断行里的
    // `sourceLess=` 就是这条路径的实时计数。
    public partial class EtgMultiplayerPlugin
    {
        // ---- 线上布局（真源在 `CompanionsWire`，此处只做别名）----
        private const byte MsgCompanionState = CompanionsWire.MsgState;   // 0x9E 持有端 -> 主机 -> 全体
        private const byte MsgCompanionEnds = CompanionsWire.MsgEnds;     // 0x9F 同上（显式移除）
        private const byte CompanionKindActor = CompanionsWire.KindActor;
        private const byte CompanionKindOrbital = CompanionsWire.KindOrbital;
        private const byte CompanionKindOrbitalUpgrade = CompanionsWire.KindOrbitalUpgrade;
        // kind=4 悬浮召唤枪：不是 PlayerOrbital（OVERHEAD 形态不进 orbitals），走下面独立的分支。
        private const byte CompanionKindHover = CompanionsWire.KindHover;

        private static bool IsCompanionOrbital(byte kind)
        {
            return kind == CompanionKindOrbital || kind == CompanionKindOrbitalUpgrade;
        }

        // 环绕体身份的**变体标记**（ASCII，跟在 4 字节物品 id 之后上线，见
        // `CompanionsWire.OrbitalVariantMax`）。它回答的是"这具环绕体由哪个创建点产出"：
        // `"i"` = 物品自身的 `PlayerOrbitalItem` 预制体；`"p<N>"` = 该物品上第 N 个
        // `OrbitalSynergyProcessor` 创建的环绕物或跟随物。空串 = 旧语义（接收端按老规则回退）。
        private const string CompanionVariantItem = "i";
        private const string CompanionVariantProcessorPrefix = "p";
        // 扩展变体形式的**放行开关**，由协议号派生（见下方赋值），**不是**固定默认关闭。
        // 理由是一条用 HEAD 旧读入口实测出来的兼容边界：
        //   旧端 `TryReadRecord` 对环绕体要求 `defLength == 4`（HEAD
        //   `src/EtgMultiplayerCompanionsWire.cs:83`），而 `IsStateShape` 只要有一条记录读失败
        //   就 `return false`（同文件 `:134-135`）⇒ 一条带变体的记录会让**旧端丢掉整包**同伴
        //   状态，不是只丢那一条。
        //   会话准入按协议号**完全相等**判定（`src/EtgMultiplayerSteamLobby.cs:231`
        //   `if (Protocol != protocol || Recovery != recovery) return false;`，
        //   `src/EtgMultiplayerSession.cs:149` 的提示是"Host protocol version differs"）
        //   ⇒ 只要协议号没变，旧构建与新构建会被放进同一局。
        // 131 的 `TryReadRecord` 是 `defLength != 4` 直接拒，而 `IsStateShape` **一条记录解析
        // 失败就整包 return false** ⇒ 变体尾会让旧端丢掉**整个**同伴状态包，不是只丢那一条。
        // 会话准入要求对端协议号**完全相等**，所以能进到这里并被接受的对端必然声明了 132 或
        // 更高，扩展形式对它是可读的。这个开关只用于测试里模拟旧端；产品路径由协议号决定，
        // **不是**一个可以长期默认关掉的闸。
        private static bool companionExtendedVariantWireEnabled = ProtocolRevision >= CompanionVariantWireRevision;
        private const byte CompanionVariantWireRevision = 132;
        private static readonly System.Reflection.FieldInfo companionOrbitalInstanceField =
            typeof(PlayerOrbitalItem).GetField("m_extantOrbital", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.FieldInfo companionOrbitalUpgradeField =
            typeof(PlayerOrbitalItem).GetField("m_synergyUpgradeActive", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.FieldInfo companionOrbitalFollowerOwnerField =
            typeof(PlayerOrbitalFollower).GetField("m_owner", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        // `OrbitalSynergyProcessor.m_extantOrbital`（`decompiled/OrbitalSynergyProcessor.cs:19`）是
        // 那条链留下的**唯一原生实例引用** —— 身份只能靠它与 orbital 的 `gameObject` 比对来定，
        // 不靠名字相似、也不靠"就近认领一个主人"。
        private static readonly System.Reflection.FieldInfo companionOrbitalProcessorField =
            typeof(OrbitalSynergyProcessor).GetField("m_extantOrbital", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        // 悬浮召唤枪的创建入口登记（#226）：原生两条创建链都把实例放进各自的私有 m_hovers 列表，
        // 实例本身只有 private m_targetGun。这里反射这三处，只做"原生实例引用"级别的登记，不猜。
        // `HoveringGunSynergyProcessor.Enable`（`decompiled/HoveringGunSynergyProcessor.cs:217-262`）；
        // `OnActiveItemUsedSynergyProcessor.EnableHoveringGun`（`decompiled/OnActiveItemUsedSynergyProcessor.cs:102-124`）；
        // `HoveringGunController.m_targetGun`（`decompiled/HoveringGunController.cs:57`）。
        private static readonly FieldInfo companionHoverProcessorField =
            typeof(HoveringGunSynergyProcessor).GetField("m_hovers", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo companionHoverItemProcessorField =
            typeof(OnActiveItemUsedSynergyProcessor).GetField("m_hovers", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo companionHoverTargetGunField =
            typeof(HoveringGunController).GetField("m_targetGun", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo companionLuteVfxField =
            typeof(CompanionController).GetField("m_luteOverheadVfx", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo companionOrbitalLuteVfxField =
            typeof(PlayerOrbital).GetField("m_luteOverheadVfx", BindingFlags.Instance | BindingFlags.NonPublic);

        // 只有**有来源物品**的 orbital 才谈得上 kind=2/3 之分（升级形态读的是
        // `PlayerOrbitalItem.m_synergyUpgradeActive`，`decompiled/PlayerOrbitalItem.cs:34`）。
        // `SourceItem == null` 是合法的（见 `TryResolveSourceLessOrbitalOwner`），那种情形恒为基础环绕。
        private byte CompanionOrbitalKind(PlayerOrbital orbital)
        {
            PlayerOrbitalItem source = orbital.SourceItem;
            int sourceId = source != null ? source.PickupObjectId : 0;
            GameObject go = orbital.gameObject;
            for (int i = 0; i < companionLocalLive.Count; i++)
            {
                LocalCompanion existing = companionLocalLive[i];
                // 身份约束（**原样保留**）：只有同一个活对象 **且** 仍绑在同一件来源物品上，
                // 才能沿用缓存 kind。少了 `itemId` 这一半，同一个 `PlayerOrbital` 组件被重新
                // `Bind` 到另一件物品后会继续沿用旧的 kind/upgrade —— `m_synergyUpgradeActive`
                // 是**物品侧**字段（`decompiled/PlayerOrbitalItem.cs:34`），重绑后它与旧 kind 不再对应。
                if (existing.target != orbital) continue;
                if (existing.itemId != sourceId) continue;
                // 同活对象约束（新增）：`target` 是 `UnityEngine.Object`，已销毁/池化的实例在
                // Unity 重载的 `==` 下与 null 相等，光靠它分不出"换了一个实例"。
                // 再对齐一次 `gameObject` 引用，确认它还是当初那个活对象。
                if (go == null || !ReferenceEquals(existing.target, orbital)) continue;
                return existing.kind;
            }
            if (source == null || sourceId <= 0) return CompanionKindOrbital;
            if (companionOrbitalInstanceField == null || companionOrbitalUpgradeField == null) return 0;
            if (companionOrbitalInstanceField.GetValue(source) as GameObject != go) return 0;
            return (bool)companionOrbitalUpgradeField.GetValue(source)
                ? CompanionKindOrbitalUpgrade : CompanionKindOrbital;
        }

        // ── source-less orbital 的创建者判定 ───────────────────────────────
        // `PlayerOrbital.SourceItem`（`decompiled/PlayerOrbital.cs:82-83`）全项目只被
        // `decompiled/PlayerOrbitalItem.cs:43` 的 `component.SourceItem = sourceItem;` 写过，
        // 而那个形参缺省就是 null（`decompiled/PlayerOrbitalItem.cs:36`）。于是**两条原生链**
        // 产出的 orbital 永久 `SourceItem == null` 却完全合法：
        //   A. `OrbitalSynergyProcessor.CreateOrbital`（`decompiled/OrbitalSynergyProcessor.cs:37-49`）
        //      自己 Instantiate 后直接 `GetComponent<PlayerOrbital>().Initialize(owner)`，
        //      压根没有写 SourceItem 这一步；激活条件是
        //      `RequiresNoSynergy || HasActiveBonusSynergy(RequiredSynergy)`（:94）。
        //   B. `CompanionItem.CreateCompanion` 的 Baby Good Mimic override 分支
        //      （`decompiled/CompanionItem.cs:52-57`；由
        //      `decompiled/CompanionController.cs:485-486` 置
        //      `BabyGoodMimicOrbitalOverridden`/`OverridePlayerOrbitalItem`）只传三个参数。
        // 两者都经 `PlayerOrbital.Initialize`（`decompiled/PlayerOrbital.cs:134`）进
        // `owner.orbitals`，所以旧代码把它们整条丢掉 ⇒ 这些环绕体在别的端**永远不可见**。
        // 身份取**创建者物品的 PickupObjectId**，接收端按同一个 id 还原：
        //   · 链 B 的创建者就是 `OverridePlayerOrbitalItem`（本身是 `PlayerOrbitalItem`），
        //     接收端 `GetById(id) as PlayerOrbitalItem` 直接命中它的 `OrbitalPrefab`；
        //   · 链 A 的创建者是挂在枪/道具上的 `OrbitalSynergyProcessor`，接收端改读它的
        //     `OrbitalPrefab` —— 与原生 `CreateOrbital` 用的是同一个字段。
        // 判据一律是**原生实例引用**（`ExtantCompanion` / `m_extantOrbital` 对
        // `orbital.gameObject`）；定不出创建者才是真的没有可上线身份。
        private bool TryResolveSourceLessOrbitalOwner(PlayerController player, GameObject go, bool follower,
            out int itemId, out string variant)
        {
            itemId = 0;
            variant = "";
            // 认得出创建者、却证明不了"对端按旧 4 字节形式会解出同一具"的物品 id。必须在进入后面的
            // processor 扫描**之前**存下来：那些扫描用 out 参数写 itemId，会把已认出的创建者抹成 0，
            // 调用方就会把"认得出但不可上线"误记成"没认出创建者"，两种失败在账上分不开。
            int recognizedUnpublishable = 0;
            if (player == null || go == null) return false;
            List<PassiveItem> passives = player.passiveItems;
            if (passives != null)
            {
                for (int i = 0; i < passives.Count; i++)
                {
                    CompanionItem companion = passives[i] as CompanionItem;
                    if (companion == null || !companion.BabyGoodMimicOrbitalOverridden) continue;
                    PlayerOrbitalItem mimicked = companion.OverridePlayerOrbitalItem;
                    if (mimicked == null || mimicked.PickupObjectId <= 0) continue;
                    if (companion.ExtantCompanion != go) continue;
                    if (follower != (mimicked.OrbitalFollowerPrefab != null)) continue;
                    itemId = mimicked.PickupObjectId;
                    // CompanionItem.CreateCompanion 优先复制跟随物，且不使用原物品的升级形态。
                    GameObject native = follower ? mimicked.OrbitalFollowerPrefab.gameObject
                        : CompanionItemPrefab(mimicked, CompanionKindOrbital);
                    if (!CompanionDecideVariant(native,
                            CompanionLegacyTemplatePrefab(itemId, CompanionKindOrbital),
                            CompanionVariantItem, out variant)) { recognizedUnpublishable = itemId; continue; }
                    return true;
                }
                for (int i = 0; i < passives.Count; i++)
                {
                    if (TryResolveProcessorOwner(passives[i], go, follower, out itemId, out variant)) return true;
                    if (itemId != 0) recognizedUnpublishable = itemId;
                }
            }
            GunInventory inventory = player.inventory;
            if (inventory != null && inventory.AllGuns != null)
                for (int i = 0; i < inventory.AllGuns.Count; i++)
                {
                    if (TryResolveProcessorOwner(inventory.AllGuns[i], go, follower, out itemId, out variant)) return true;
                    if (itemId != 0) recognizedUnpublishable = itemId;
                }
            // 走到这里说明没找到可用创建者；但若中途认出来过一个"证明不了可上线"的，要把 id 交回调用方，
            // 让它记成 `unpublishable`（拒绝上线）而不是 `skippedUnidentified`（没看清）。
            if (recognizedUnpublishable != 0) { itemId = recognizedUnpublishable; variant = ""; }
            return false;
        }

        // 主线程暂存，只借用组件到本次查找结束。比对时必须同时保留实例与模板的顺序。
        private readonly List<OrbitalSynergyProcessor> companionLiveProcessors = new List<OrbitalSynergyProcessor>();
        private readonly List<OrbitalSynergyProcessor> companionTemplateProcessors = new List<OrbitalSynergyProcessor>();
        private readonly Dictionary<int, string> companionProcessorVariants = new Dictionary<int, string>();

        private string CompanionProcessorVariant(int index)
        {
            string label;
            if (!companionProcessorVariants.TryGetValue(index, out label))
            {
                label = CompanionVariantProcessorPrefix + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                companionProcessorVariants.Add(index, label);
            }
            return label;
        }

        // 命中的是**哪一个** `OrbitalSynergyProcessor`：同一件物品可以挂多个、各带不同 `OrbitalPrefab`
        // （`decompiled/OrbitalSynergyProcessor.cs:11`）。只回物品 id 的话接收端只能"挑第一个非空的"
        // 来还原 —— 多 processor 时那一具真实可见的环绕体会被重建成**另一个预制体**，也就是把
        // 错误实例同步了出去。索引取自 `GetComponents(list)` 的顺序，与接收端
        // 读数据库模板时的顺序同源（持有端实例是模板的克隆，组件顺序随预制体）⇒ 两端指同一个槽。
        private bool TryResolveProcessorOwner(PickupObject owner, GameObject go, bool follower,
            out int itemId, out string variant)
        {
            itemId = 0;
            variant = "";
            if (owner == null || owner.PickupObjectId <= 0 || companionOrbitalProcessorField == null) return false;
            List<OrbitalSynergyProcessor> processors = companionLiveProcessors;
            try
            {
                owner.GetComponents(processors);
                for (int i = 0; i < processors.Count; i++)
                {
                    OrbitalSynergyProcessor processor = processors[i];
                    if (processor == null) continue;
                    if (companionOrbitalProcessorField.GetValue(processor) as GameObject != go) continue;
                    // 原生处理器优先生成普通环绕物。实际实例必须来自对应的玩家列表。
                    if (follower != (processor.OrbitalPrefab == null)) return false;
                    GameObject native = CompanionProcessorSlotPrefab(processors, i);
                    if (native == null) return false;
                    int id = owner.PickupObjectId;
                    // 先把 id 落进 `out`：调用方靠它区分"认不出创建者"（itemId == 0）与"认得出、
                    // 但身份不可上线"（itemId != 0）。两种拒绝的排查方向完全不同，不能混成一个数。
                    itemId = id;
                    // 同源证明：**持有端实例**的 processor 槽必须与**数据库模板**逐槽一致。
                    // 本函数给出的索引是**实例**上的顺序位，接收端却是拿模板去数的；运行时增删、
                    // 重排、换 prefab 会让两端的"第 i 个"指向不同创建点，那时这个索引是个**假身份**。
                    // 证明不了就拒绝上线，不画错。
                    PickupObject template = CompanionOrbitalTemplate(id);
                    if (template == null) return false;
                    template.GetComponents(companionTemplateProcessors);
                    if (!CompanionProcessorSlotsMatch(processors, companionTemplateProcessors)) return false;
                    string extended = CompanionProcessorVariant(i);
                    if (extended.Length > CompanionsWire.OrbitalVariantMax) return false;
                    GameObject legacy = CompanionLegacyTemplatePrefab(template, CompanionKindOrbital, companionTemplateProcessors);
                    return CompanionDecideVariant(native, legacy, extended, out variant);
                }
                return false;
            }
            finally
            {
                processors.Clear();
                companionTemplateProcessors.Clear();
            }
        }

        // ── 身份能否上线：**唯一一处**打包决策 ────────────────────────────
        // `nativePrefab` = 原生这条创建链实际 Instantiate 的那一具；
        // `legacyPrefab` = 接收端在**旧 4 字节定义**下会在本机数据库模板上解出的那一具。
        //   · 两者是同一个对象 ⇒ 发空变体（旧形式），**新旧两端都读得懂**，且解出的正是同一具。
        //   · 不同 ⇒ 只有扩展形式能表达这个创建点，而扩展形式会让旧端整包丢弃同伴状态
        //     （见 `companionExtendedVariantWireEnabled` 的注释）⇒ 放行开关没开就**拒绝上线**。
        // 返回 false 表示"这条身份不可上线"：调用方计数后跳过，绝不退回旧形式赌一把。
        private static bool CompanionDecideVariant(GameObject nativePrefab, GameObject legacyPrefab,
            string extendedVariant, out string variant)
        {
            variant = "";
            // 两端都解不出预制体（`UpgradeOrbitalPrefab` 为空就是这种情况）是**同一个结果**，
            // 那也是一个可证明的身份，不该被当成"证明不了"而 withhold。
            if (ReferenceEquals(nativePrefab, legacyPrefab)) return true;
            if (!companionExtendedVariantWireEnabled) return false;
            // `"i"` 只命名**创建槽**（物品本体），它**携带不了被替换过的预制体**：接收端拿到
            // itemOwned 之后仍旧照 itemId 去数据库模板取那一具。原生那一具与模板那一具不同源时，
            // 发 `"i"` 等于让远端画成另一个对象 —— 扩展形式在这里证明不了身份，只能 withhold。
            // （`"p<N>"` 不在此列：processor 槽已有逐槽模板证明，见 `CompanionProcessorSlotsMatch`。）
            if (extendedVariant == CompanionVariantItem) return false;
            variant = extendedVariant;
            return true;
        }

        private static PickupObject CompanionOrbitalTemplate(int itemId)
        {
            if (itemId <= 0) return null;
            try { return PickupObjectDatabase.GetById(itemId) as PickupObject; }
            catch (Exception) { return null; }
        }

        private GameObject CompanionLegacyTemplatePrefab(int itemId, byte kind)
        {
            return CompanionLegacyTemplatePrefab(CompanionOrbitalTemplate(itemId), kind, null);
        }

        // 旧格式：物品本体优先，即使本体没有预制体也不回落。否则按模板顺序取第一个非空槽。
        // 持有端已逐槽验证时，直接用刚才的模板列表，避免重复查库/读组件。
        private GameObject CompanionLegacyTemplatePrefab(PickupObject template, byte kind,
            List<OrbitalSynergyProcessor> verifiedSlots)
        {
            PlayerOrbitalItem item = template as PlayerOrbitalItem;
            if (item != null) return CompanionItemPrefab(item, kind);
            if (verifiedSlots != null) return CompanionProcessorSlotPrefab(verifiedSlots, -1);
            return CompanionProcessorPrefab(template, -1);
        }

        // 持有端实例与数据库模板的 processor 槽**同源证明**：数量一致，且逐槽两个 prefab
        // 引用都相等。克隆自同一预制体时这些引用指向同一批资源对象；运行时增删/重排/换
        // prefab 会让它不成立 —— 那时索引不构成精确身份，必须拒绝而不是画错。
        private static bool CompanionProcessorSlotsMatch(List<OrbitalSynergyProcessor> instanceProcessors,
            List<OrbitalSynergyProcessor> templateProcessors)
        {
            if (templateProcessors.Count != instanceProcessors.Count) return false;
            for (int i = 0; i < instanceProcessors.Count; i++)
            {
                OrbitalSynergyProcessor a = instanceProcessors[i];
                OrbitalSynergyProcessor b = templateProcessors[i];
                if (a == null || b == null) return false;
                if (!ReferenceEquals(a.OrbitalPrefab, b.OrbitalPrefab)) return false;
                if (!ReferenceEquals(a.OrbitalFollowerPrefab, b.OrbitalFollowerPrefab)) return false;
            }
            return true;
        }

        private sealed class CompanionCursor
        {
            public Peer owner;
            public Guid session;
            public uint epoch, binding, sequence;
            public int floor;

            // Each page has a different sequence. Only an empty State describes the
            // entire slot; a normal page and an Ends advance only their own keys.
            private readonly Dictionary<uint, uint> latest = new Dictionary<uint, uint>();
            private uint empty, retired;
            private bool hasEmpty, hasRetired;

            public bool Begin(uint next, bool state, bool noRecords)
            {
                if (state && hasEmpty && unchecked((int)(next - empty)) <= 0) return false;
                if (state && noRecords) { empty = next; hasEmpty = true; }
                if (unchecked((int)(next - sequence)) > 0) sequence = next;
                return true;
            }

            public bool Accept(uint key, uint next)
            {
                uint previous;
                if (hasRetired && unchecked((int)(next - retired)) <= 0) return false;
                if (latest.TryGetValue(key, out previous))
                {
                    if (unchecked((int)(next - previous)) <= 0) return false;
                }
                else if (latest.Count == 4 * CompanionsWire.MaxRecords)
                {
                    // Bound churn without reopening the evicted tombstone to stale packets.
                    uint oldest = 0, cutoff = next;
                    foreach (KeyValuePair<uint, uint> pair in latest)
                        if (unchecked((int)(pair.Value - cutoff)) < 0)
                        { oldest = pair.Key; cutoff = pair.Value; }
                    if (oldest == 0) return false;
                    latest.Remove(oldest);
                    retired = cutoff;
                    hasRetired = true;
                }
                latest[key] = next;
                return true;
            }
        }
        private readonly Dictionary<int, CompanionCursor> companionCursors = new Dictionary<int, CompanionCursor>();

        // 一拍全量表的节拍。条目上限见 MaxRecords，按兼容条数和字节预算拆分；
        // 变化（新增/消失）时立即补发，所以"拿到同伴"是当拍可见的。
        private const float CompanionStateInterval = 0.12f;
        // 身份定义在条目出现后的这段时间里随每一拍重发（丢掉一拍不至于让对端永远认不出它）。
        private const float CompanionDefinitionResendSeconds = 2f;
        private const float CompanionIdentityGraceSeconds = 15f;
        private const int CompanionIdentityCapacity = CompanionsWire.MaxRecords * 2;
        // 全量表里某 key 不再出现 ⇒ 宽限期后清理（容忍丢一拍 + 主机中继延迟）。
        private const float CompanionProxyGraceSeconds = 1.6f;
        // 持有端这一拍没上报（链路断了）就整槽清掉，与 ghost 的 3s 判据一致。
        private const float CompanionPeerGoneSeconds = 3f;
        private const float CompanionDiagnosticInterval = 2f;
        private const float CompanionPhaseBlend = 0.3f;
        // `PlayerController.CenterPosition` 相对 `transform.position` 的竖直偏移缺省值；正常情况下用
        // 生命体征通道里那具身体的真实 `hitboxOffset`（`src/EtgMultiplayerVitals.cs:246`）。
        private const float CompanionAnchorFallbackY = 0.5f;
        private const float CompanionOrbitQuantum = 0.0625f;
        // 创建入口 Harmony 钩子万一没装上（私有方法签名变化）时的兜底扫描间隔：只自愈，不替代钩子。
        private const float CompanionHoverScanInterval = 2f;

        // ── 持有端（本机玩家）的状态 ────────────────────────────────────────
        private sealed class LocalCompanion
        {
            // Compatibility 400 still admits peers that reject entire 0x9E/0x9F pages
            // above 20. Keep the sender interoperable until admission excludes those builds.
            public const int CompatiblePageRecords = 20;

            // Unity sender scratch: two lazy slots per exact size, plus the last completed
            // page so consecutive captures stay distinct. Never cache an in-flight page.
            [ThreadStatic] private static byte[][] statePages;
            [ThreadStatic] private static byte[] lastPage;

            public static byte[] RentStatePage(int size)
            {
                if (statePages == null) statePages = new byte[(CompanionsWire.MaxStateBytes + 1) * 2][];
                int slot = size * 2;
                byte[] page = statePages[slot];
                statePages[slot] = statePages[slot + 1];
                statePages[slot + 1] = null;
                return page ?? new byte[size];
            }

            public static void ReturnStatePage(byte[] page)
            {
                if (lastPage != null)
                {
                    int slot = lastPage.Length * 2;
                    if (statePages[slot] != null) slot++;
                    statePages[slot] = lastPage;
                }
                lastPage = page;
            }

            public uint key;
            public byte kind;
            public UnityEngine.Object target;
            public int knifeSlot = -1;   // AIActor 或 PlayerOrbital
            public string guid = "";
            public int itemId;
            public long stamp;
            public float spawnedAt;
            public byte clip;
            public byte frame;
            public byte angle;
            public byte flags;
            public Vector2 position;
            // 身份定义的字节（每个 key 只算一次：guid/itemId 在这个 key 的寿命里不变）——
            // 发送路径每 0.12s 走两遍（算长度 / 写），不缓存就是每拍两次小数组分配。
            public byte[] definition;
            public int definitionLength;
            // 身份**不可上线**：变体取不出字节、又不能退回旧形式（见 `PrepareCompanionDefinition`）。
            // 这种条目整条不发 —— 发出去就是把接收端引到一个猜出来的预制体上。
            public bool definitionUnresolved;
            // kind=4（悬浮召唤枪）身份 + 这一拍的姿态。definition 就是 12B 姿态载荷，随拍重写
            // （`CompanionsWire.WriteHoverPose`）；`clip/frame/angle` 三个旧字段对 hover 恒 0。
            public int hoverTargetGunId;
            public int hoverSpriteId;
            public float hoverAim;
            public float hoverRelX;
            public float hoverRelY;
            public bool hoverFlipY;
            public bool hoverVisible = true;
            public byte hoverCreatorIndex;
            public byte hoverCreatorKind;
        }

        private readonly List<LocalCompanion> companionLocalLive = new List<LocalCompanion>();
        private readonly List<LocalCompanion> companionLocalPool = new List<LocalCompanion>();
        private readonly List<uint> companionRemovedKeys = new List<uint>();
        private long companionTick;
        private uint nextCompanionKey;
        private uint companionSequence;
        private float companionStateTimer;
        private bool companionEmptyFollowup;
        private float companionNextDefinitionAt;
        private sealed class CompanionsState
        {
            public float companionDiagnosticTimer;
            public readonly List<HoveringGunController> companionHoverScratch = new List<HoveringGunController>();
            public bool companionHoverHooksInstalled;
            public bool companionHoverHooksFailed;
            // ═══════════════════════════════════════════════════════════════════
            // 持有端：kind=4 创建入口登记（悬浮召唤枪）
            // ═══════════════════════════════════════════════════════════════════
            // 原生两条创建链都把新实例放进各自 processor 的私有 m_hovers；实例自身只有 private m_targetGun。
            // 身份因此只能在"实际创建入口"登记，不能从 SourceItem / PlayerOrbital 类型猜（后者本来就不成立）。
            // 钩子在本文件首次 tick 惰性安装一次（不改 `EtgMultiplayerMod.cs` 的安装入口）；
            // 私有签名变化时记一次日志并由 2s 兜底扫描自愈。
            public readonly List<KageBunshinController> clones820 = new List<KageBunshinController>();
            public bool cloneHooks820;
            public uint cloneScannedBinding820;
            public PlayerController cloneScannedOwner820;
            public bool companionReplicaHooksFailed;
            public int companionReplicaDestroyGuarded;
        }

        private readonly CompanionsState companionsState = new CompanionsState();
        private int companionFloor = -1;

        // ── 接收端（其它槽位）的表现副本 ───────────────────────────────────
        private sealed class CompanionProxy
        {
            public bool canBePet;
            public Vector2 petBodyOffset, petHitboxOffset;
            public int slot;
            public uint key, lastStateSequence;
            public byte kind;
            public string guid = "";
            public int itemId;
            // 环绕体的**创建点变体**（`"i"` / `"p<N>"` / `""`=旧语义），与 `itemId` 一起构成身份。
            // 只按 `itemId` 缓存预制体时，同一件物品的两个 processor 会共用同一个槽 ⇒ 后到的那具
            // 环绕体会被画成前一具的预制体。
            public string variant = "";
            public bool hasDefinition;
            public float nextBuildAt;
            public GameObject go;
            public Renderer[] renderers;
            public Renderer[] luteRenderers;
            public tk2dBaseSprite sprite;
            public List<MonoBehaviour> babyAnimations;
            public tk2dSpriteAnimationClip[] clips;
            public tk2dSpriteAnimationClip clip;
            public int frame;
            public float frameClock;
            public int pingPongPosition;
            public int appliedFrame = -1;
            public tk2dBaseSprite babyHeadSprite;
            public tk2dSpriteAnimator babyHeadAnimator;
            public Transform[] babySegments;
            public float[] babySegmentDistances;
            public Vector2 pos;
            public readonly PlayoutClock positionClock = new PlayoutClock();
            public readonly PlayoutHistory positionHistory = new PlayoutHistory();
            public float latestPositionTime;
            public float orbitPhase, orbitSampleTime;
            public bool orbitPhaseSet, orbitSamplePending;
            public float orbitSpeed = 90f;
            public byte wireAngle;
            public bool flip;
            public bool luteBuff;
            public GameObject luteVfx;
            public Material knifeMaterial;
            public Vector2 orbitalCenterOffset;
            public bool visible = true;
            public float lastStateAt;
            public byte wireClip;
            public byte wireFrame;
            public long framesApplied;
            public bool shouldRotate = true;
            public bool sineMotion;
            // kind=4（悬浮召唤枪）：目标枪资源 + 每拍姿态。接收端**直接覆盖**这些值，不本地推演轨道；
            // 重建条件只看身份切片（gunId/spriteId/creatorIndex/creatorKind），姿态变化不重建。
            public int hoverGunId = -1;
            public int hoverSpriteId;
            public float hoverAim;
            public float hoverRelX;
            public float hoverRelY;
            public bool hoverFlipY;
            public byte hoverCreatorIndex;
            public byte hoverCreatorKind;
        }

        private readonly Dictionary<int, Dictionary<uint, CompanionProxy>> companionProxies =
            new Dictionary<int, Dictionary<uint, CompanionProxy>>();
        private readonly List<int> companionScratchSlots = new List<int>();
        private readonly List<uint> companionScratchKeys = new List<uint>();
        // 身份 -> 预制体（含"查过但没有"，避免每拍重查数据库并刷日志）。
        private readonly Dictionary<string, GameObject> companionPrefabs = new Dictionary<string, GameObject>();
        private readonly HashSet<string> companionPrefabMissing = new HashSet<string>();

        // kind=4 创建者登记：controller → {目标枪 id, 创建 processor 的 m_hovers 下标, 创建者种类}。
        // 悬浮枪实例自身没有可读的创建者字段，登记点只在原生创建入口（见 `EnsureCompanionHoverHooks`），
        // 兜底扫描只自愈漏钩子的实例。
        private sealed class OwnedHover
        {
            public HoveringGunController controller;
            public int targetGunId;
            public byte creatorIndex;
            public byte creatorKind;
        }
        private readonly Dictionary<HoveringGunController, OwnedHover> companionHovers =
            new Dictionary<HoveringGunController, OwnedHover>();
        private float companionHoverScanAt;
        private long companionHoverRegistered, companionHoverFallbackRegistered, companionHoverProxyCreated,
            companionHoverProxyAwaitingAnchor, companionHoverResourceMissing;

        private long companionStatesSent, companionEntriesSent, companionEndsSent, companionStateReceived,
            companionEndsReceived, companionRelayed, companionSpawned, companionDestroyed, companionStateRejected,
            companionDefinitionPending, companionSkippedKind, companionSkippedUnidentified, companionEntryOverflow,
            companionPrefabUnresolved;
        // `SourceItem == null` 但创建者判定成功的 orbital 数（累计观测，与 `skipped*` 同例）。
        private long companionSourceLessOwned;
        // 持有端**自己**判定身份不可上线而拒绝发送的次数（累计）。与 `companionVariantRejected`
        // （接收端拒绝）对称：两边都必须能把"拒绝"看见，否则"一具环绕体没同步过去"就查不出原因。
        private long companionVariantUnpublishable;
        // 真正进得了这一拍状态包的条目（顺序 = `companionLocalLive` 的子序列）。
        // 只发身份可上线的条目；不可上线的既不能退回旧形式、扩展形式又还没放行。
        private readonly List<LocalCompanion> companionPublishable = new List<LocalCompanion>();
        // 收到**不认识**的创建点变体而拒绝还原的次数（累计），以及为它去重的日志键。
        // 它必须能被看见：拒绝 = 那一具环绕体在本端保持不可见，而不是被画成别的预制体。
        private long companionVariantRejected;
        private readonly HashSet<string> companionVariantLogged = new HashSet<string>();
        // 上面两个 skipped* 是**累计观测量**（每拍把同一个跳过的条目再数一次），不是"当前有几个"：
        // 与 `P5-5` 的 `*Ticks` 计数同例。诊断行里的 `local=`/`proxies=` 才是实时量。
        private int companionProxiesLive;
        private string companionLastEvent = "none";
        private long companionStartupLogged;

        // ═══════════════════════════════════════════════════════════════════
        // 每帧入口（由 `EtgMultiplayerMod.cs` 的每帧 tick 调用一次）
        // ═══════════════════════════════════════════════════════════════════
        private void TickCompanions(float dt)
        {
            if (companionStartupLogged == 0)
            {
                companionStartupLogged = 1;
                LogBoth("Companion presentation: native prefabs rebuilt locally per owner report,"
                    + " no gameplay components, no colliders (blocking stays owner-side).");
            }
            // kind=4 的创建入口钩子在本文件惰性安装一次（不改 `EtgMultiplayerMod.cs` 的安装入口）。
            EnsureCompanionHoverHooks();
            EnsureCloneHooks();
            // #93：复制体拆除守卫 + 幼龙转换登记，同样在本文件惰性安装一次。
            EnsureCompanionReplicaHooks();
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (floor != companionFloor)
            {
                // 换层：原生会把每份同伴/环绕体销毁重建（`CompanionItem.cs:171-178`、
                // `PlayerOrbitalItem.cs:175-179`），key 必然全换 ⇒ 两边一起清，不留悬空的旧副本。
                ClearCompanionProxies("floor " + companionFloor + "->" + floor);
                ReleaseLocalCompanions("floor change");
                ClearCompanionHoverRegistrations();
                companionFloor = floor;
            }
            if (!sessionStarted)
            {
                ClearCompanionProxies("session closed");
                ReleaseLocalCompanions("session closed");
                ClearCompanionHoverRegistrations();
                ReportCompanionDiagnostics(dt, false);
                return;
            }
            bool localReady = CompanionLocalReady();
            if (localReady)
            {
                RecoverLocalClones820(GameManager.Instance);
                RefreshLocalCompanions();
            }
            else
            {
                companionsState.cloneScannedBinding820 = 0;
                ReleaseLocalCompanions("local player not in play");
            }
            SendCompanionChannel(dt, localReady);
            TickCompanionProxies(BraveTime.DeltaTime);
            ReportCompanionDiagnostics(dt, localReady);
        }

        // 本机玩家此刻是否处在一个"它的同伴值得上报"的状态。这里**不**用 `LocalVitalsReady()`：
        // 它要求 `!GameManager.Instance.IsFoyer`，而同伴在裂隙（大厅）里本来就在（Dog 等），
        // 那条门禁会让大厅里的同伴在其他三端不可见。判据只留"会话已开 + 有本机玩家 + 不在载入中"。
        private bool CompanionLocalReady()
        {
            if (!sessionStarted) return false;
            if (IsClient ? mySlot <= 0 : !hosting) return false;
            if (ClientRecoveryBlocked) return false;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.PrimaryPlayer == null) return false;
            return true;
        }

        // ═══════════════════════════════════════════════════════════════════
        // 持有端：枚举本机玩家的同伴与环绕体，分配稳定 key
        // ═══════════════════════════════════════════════════════════════════
        private void RefreshLocalCompanions()
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            companionTick++;
            long stamp = companionTick;
            int previous = companionLocalLive.Count;
            companionRemovedKeys.Clear();

            List<AIActor> companions = player.companions;
            for (int slot = previous - 1; slot >= 0; --slot)
            {
                LocalCompanion entry = companionLocalLive[slot];
                if (entry.kind != CompanionKindActor) continue;
                AIActor actor = (AIActor)entry.target;
                if (actor != null && actor.EnemyGuid == entry.guid && companions.Contains(actor)) continue;
                RetireLocalCompanionAt(slot);
            }

            // 环绕体先枚举：顺序 = `player.orbitals` 的创建顺序。接收端的相位直接来自持有端上报的
            // 实际方位角（含分层与同层均分），所以这里只要求"稳定"，不要求复算原生 tier。
            List<IPlayerOrbital> orbitals = player.orbitals;
            for (int i = 0; i < orbitals.Count; i++)
            {
                IPlayerOrbital entry = orbitals[i];
                PlayerOrbital orbital = entry as PlayerOrbital;
                if (orbital == null)
                {
                    // `HoveringGunController`（`HoveringGunController.cs:5`）也实现 `IPlayerOrbital`
                    // 并把自己塞进 `orbitals`（:92-96），但它的身份（哪件道具/哪把枪）不写在自身
                    // 可读字段里 ⇒ 无法在接收端还原出"同一份预制体"，只计数。
                    // `PlayerOrbitalFollower` 走的是另一张表（`PlayerController.cs:180`），不在本循环。
                    companionSkippedKind++;
                    continue;
                }
                if (orbital.SourceItem == null || orbital.SourceItem.PickupObjectId <= 0)
                {
                    // `SourceItem == null` 是两条原生出生链的**正常形态**（见
                    // `TryResolveSourceLessOrbitalOwner`），不能一律当"没有身份"丢掉。
                    int creatorId;
                    string creatorVariant;
                    if (!TryResolveSourceLessOrbitalOwner(player, orbital.gameObject, false, out creatorId, out creatorVariant))
                    {
                        // `creatorId != 0` = 创建者**认出来了**，但它的身份不可上线
                        // （`CompanionDecideVariant` 证明不了接收端会解出同一具预制体）。
                        // 与"压根认不出创建者"分开计数：一个是同步能力问题，一个是识别问题。
                        if (creatorId != 0) companionVariantUnpublishable++;
                        else companionSkippedUnidentified++;
                        continue;
                    }
                    companionSourceLessOwned++;
                    MarkLocalCompanion(orbital, CompanionKindOrbital, creatorVariant, creatorId, stamp);
                    continue;
                }
                byte kind = CompanionOrbitalKind(orbital);
                if (kind == 0) { companionSkippedUnidentified++; continue; }
                // 有来源物品 ⇒ 原生一定是 `PlayerOrbitalItem.CreateOrbital` 造的（`SourceItem` 只被它写）。
                // 能不能只发物品 id 由 `CompanionDecideVariant` 定：接收端的旧 4 字节路径必须在
                // 本机复算出**同一具**预制体。那条物品同时挂着 `OrbitalSynergyProcessor`、或
                // 模板与实例不同源时它就不成立 —— 那时宁可不上线，也不赌"对端会按老规则猜对"。
                int sourceId = orbital.SourceItem.PickupObjectId;
                string sourceVariant;
                if (!CompanionDecideVariant(CompanionItemPrefab(orbital.SourceItem, kind),
                        CompanionLegacyTemplatePrefab(sourceId, kind), CompanionVariantItem, out sourceVariant))
                {
                    companionVariantUnpublishable++;
                    continue;
                }
                MarkLocalCompanion(orbital, kind, sourceVariant, sourceId, stamp);
            }

            // 跟随型环绕体（PlayerOrbitalFollower，如 Space Friend #232、Owl #249）挂在 player.trailOrbitals
            // 而非 player.orbitals；通过 PlayerOrbitalItem.m_extantOrbital 精确归属后复用 KindOrbital 通道。
            List<PlayerOrbitalFollower> followers = player.trailOrbitals;
            if (followers != null && player.passiveItems != null
                && companionOrbitalInstanceField != null && companionOrbitalUpgradeField != null)
            {
                for (int i = 0; i < followers.Count; i++)
                {
                    PlayerOrbitalFollower follower = followers[i];
                    if (follower == null || follower.gameObject == null) continue;
                    PlayerOrbitalItem source = null;
                    for (int pIdx = 0; pIdx < player.passiveItems.Count; pIdx++)
                    {
                        PlayerOrbitalItem poi = player.passiveItems[pIdx] as PlayerOrbitalItem;
                        if (poi == null) continue;
                        if (!ReferenceEquals(companionOrbitalInstanceField.GetValue(poi), follower.gameObject)) continue;
                        if (source != null) { source = null; break; }
                        source = poi;
                    }
                    if (source == null)
                    {
                        // 拟态复制体和枪械协同跟随物由各自的创建者持有实例引用。
                        int creatorId;
                        string creatorVariant;
                        if (TryResolveSourceLessOrbitalOwner(player, follower.gameObject, true, out creatorId, out creatorVariant))
                        {
                            companionSourceLessOwned++;
                            MarkLocalCompanion(follower, CompanionKindOrbital, creatorVariant, creatorId, stamp);
                        }
                        else if (creatorId != 0) companionVariantUnpublishable++;
                        else companionSkippedUnidentified++;
                        continue;
                    }
                    if (source.PickupObjectId <= 0)
                    {
                        companionSkippedUnidentified++;
                        continue;
                    }
                    int sourceId = source.PickupObjectId;
                    byte kind = source.HasUpgradeSynergy && (bool)companionOrbitalUpgradeField.GetValue(source)
                        ? CompanionKindOrbitalUpgrade : CompanionKindOrbital;
                    string sourceVariant;
                    if (!CompanionDecideVariant(CompanionItemPrefab(source, kind),
                            CompanionLegacyTemplatePrefab(sourceId, kind), CompanionVariantItem, out sourceVariant))
                    {
                        companionVariantUnpublishable++;
                        continue;
                    }
                    MarkLocalCompanion(follower, kind, sourceVariant, sourceId, stamp);
                }
            }

            for (int i = 0; i < companions.Count; i++)
            {
                AIActor actor = companions[i];
                if (actor == null) continue;
                MarkLocalCompanion(actor, CompanionKindActor, actor.EnemyGuid, 0, stamp);
            }

            // kind=4：悬浮召唤枪。实例不在 orbitals 里（OVERHEAD）也没有可读创建者，
            // 身份来自创建入口登记表；兜底扫描只补漏钩子的实例。
            RefreshCompanionHoverRegistrations(player, stamp);
            RefreshKnifeShields(player, stamp);
            for (int n = companionsState.clones820.Count - 1; n >= 0; --n)
            {
                var clone = companionsState.clones820[n];
                if (clone == null || clone.Owner != player || player.IsGhost || IsShadowPlayer(player))
                { companionsState.clones820.RemoveAt(n); continue; }
                var body = clone.sprite;
                if (body == null || body.Collection == null || player.sprite == null
                    || body.Collection != player.sprite.Collection || (uint)body.spriteId > 65535u) continue;
                var row = MarkLocalCompanion(clone, CompanionsWire.KindClone, "", 0, stamp);
                if (row == null) continue;
                row.position = body.transform.position;
                row.clip = (byte)(body.spriteId & 255);
                row.frame = (byte)(body.spriteId >> 8);
                row.flags = (byte)(body.FlipX ? CompanionsWire.FlagFlip : 0);
                if (body.renderer != null && body.renderer.enabled && body.gameObject.activeInHierarchy)
                    row.flags |= CompanionsWire.FlagVisible;
            }

            // 这一拍没被标到的条目 = 在持有端已经不存在（死亡/丢弃/换同伴/换层重建）。
            for (int i = companionLocalLive.Count - 1; i >= 0; i--)
            {
                if (companionLocalLive[i].stamp != stamp) RetireLocalCompanionAt(i);
            }
            if (companionLocalLive.Count != previous || companionRemovedKeys.Count > 0)
                companionStateTimer = 0f;   // 变化当拍就发，不等节拍
        }

        // Item 65 uses an ordinary orbital definition. k + light/flip bits +
        // a prefab atlas selector (0 = prefab sprite, n = default clip frame n-1).
        // Clip/frame are the low/high bytes of the currently displayed sprite ID.
        private const int KnifeShieldPickup = 65;

        private void RefreshKnifeShields(PlayerController player, long stamp)
        {
            PruneKnifeShields(null);
            foreach (OwnedKnifeShield shield in knifeShields)
            {
                if (shield.owner != player) continue;
                for (int slot = 0; slot < shield.blades.Length; ++slot)
                {
                    SpeculativeRigidbody body = shield.blades[slot];
                    if (body == null || body.sprite == null) continue;
                    tk2dBaseSprite sprite = body.sprite;
                    if (sprite.Collection == null || sprite.spriteId < 0 || sprite.spriteId > 65535) continue;
                    int atlas = 0;
                    if (sprite.Collection != shield.collection)
                    {
                        if (shield.clip == null || shield.clip.frames == null) continue;
                        tk2dSpriteAnimationFrame[] frames = shield.clip.frames;
                        for (int f = 0; f < frames.Length && f < 94; ++f)
                            if (frames[f] != null && frames[f].spriteCollection == sprite.Collection)
                            { atlas = f + 1; break; }
                        if (atlas == 0) continue;
                    }
                    LocalCompanion entry = MarkLocalCompanion(shield.effect, CompanionKindOrbital,
                        "k00", KnifeShieldPickup, stamp, knifeSlot: slot);
                    if (entry == null || entry.definitionUnresolved) continue;
                    entry.definition[5] = (byte)('0' + (shield.light ? 1 : 0) + (sprite.FlipY ? 2 : 0));
                    entry.definition[6] = (byte)(32 + atlas);
                    entry.position = sprite.transform.position;
                    entry.clip = (byte)(sprite.spriteId & 255);
                    entry.frame = (byte)(sprite.spriteId >> 8);
                    entry.angle = CompanionsWire.AngleToByte(sprite.transform.eulerAngles.z);
                    entry.flags = 0;
                    if (sprite.FlipX) entry.flags |= CompanionsWire.FlagFlip;
                    if (sprite.renderer != null && sprite.renderer.enabled && sprite.gameObject.activeInHierarchy)
                        entry.flags |= CompanionsWire.FlagVisible;
                }
            }
        }

        private LocalCompanion MarkLocalCompanion(UnityEngine.Object target, byte kind, string guid, int itemId, long stamp,
            byte hoverCreatorKind = CompanionsWire.HoverCreatorKindWeapon, byte hoverCreatorIndex = 0, int knifeSlot = -1)
        {
            for (int i = 0; i < companionLocalLive.Count; i++)
            {
                LocalCompanion existing = companionLocalLive[i];
                if (existing.stamp == stamp) continue;
                // Unity 的 `==` 重载让"已销毁"的比较为真，所以这里能把"销毁"与"换成另一个实例"分开。
                if (existing.target != target || existing.kind != kind || existing.itemId != itemId
                    || !string.Equals(existing.guid, guid ?? "", StringComparison.Ordinal)) continue;
                // kind=4 的身份 = 实例 + 目标枪 id + 创建点（processor m_hovers 下标/种类）。
                // 目标枪 id 已由 itemId 参与比较；创建点不同 ⇒ 不是同一具，交给本轮末尾的 retire 处理。
                if (kind == CompanionKindHover && (existing.hoverCreatorKind != hoverCreatorKind
                    || existing.hoverCreatorIndex != hoverCreatorIndex)) continue;
                if (existing.knifeSlot != knifeSlot) continue;
                existing.stamp = stamp;
                if (knifeSlot < 0) ReadLocalCompanionState(existing, kind);
                return existing;
            }
            if (kind == CompanionKindActor && (string.IsNullOrEmpty(guid)
                || !CompanionsWire.CanEncodeIdentity(guid, CompanionsWire.ActorGuidMax)))
            {
                companionSkippedUnidentified++;
                return null;
            }
            if (kind != CompanionsWire.KindClone && companionLocalLive.Count >= CompanionsWire.MaxRecords)
                for (int n = companionLocalLive.Count - 1; n >= 0; --n)
                {
                    if (companionLocalLive[n].kind != CompanionsWire.KindClone) continue;
                    RetireLocalCompanionAt(n);
                    break;
                }
            if (companionLocalLive.Count >= CompanionsWire.MaxRecords)
            {
                companionEntryOverflow++;
                return null;
            }
            LocalCompanion entry;
            if (companionLocalPool.Count > 0)
            {
                entry = companionLocalPool[companionLocalPool.Count - 1];
                companionLocalPool.RemoveAt(companionLocalPool.Count - 1);
            }
            else entry = new LocalCompanion();
            companionLocalLive.Add(entry);
            entry.key = AllocateCompanionKey();
            entry.kind = kind;
            entry.target = target;
            entry.knifeSlot = knifeSlot;
            entry.guid = guid != null ? guid : "";
            entry.itemId = itemId;
            // kind=4：itemId 就是目标枪 id；创建点由登记表给，PrepareCompanionDefinition 依赖它。
            entry.hoverTargetGunId = kind == CompanionKindHover ? itemId : -1;
            entry.hoverCreatorKind = hoverCreatorKind;
            entry.hoverCreatorIndex = hoverCreatorIndex;
            entry.stamp = stamp;
            entry.spawnedAt = Time.unscaledTime;
            entry.clip = 0;
            entry.frame = 0;
            entry.angle = 0;
            entry.flags = CompanionsWire.FlagVisible;
            PrepareCompanionDefinition(entry);
            if (knifeSlot < 0) ReadLocalCompanionState(entry, kind);
            companionLastEvent = "spawn owner=" + CompanionOwnerSlot() + " key=" + entry.key
                + " kind=" + CompanionKindName(kind) + " id=" + CompanionIdentity(entry);
            LogCompanionEntry(entry, true);
            return entry;
        }

        private void RetireLocalCompanionAt(int index)
        {
            LocalCompanion entry = companionLocalLive[index];
            companionRemovedKeys.Add(entry.key);
            entry.target = null;
            companionLocalLive.RemoveAt(index);
            companionLocalPool.Add(entry);
        }

        private uint AllocateCompanionKey()
        {
            for (;;)
            {
                uint key = ++nextCompanionKey;
                if (key == 0) continue;
                bool used = false;
                for (int i = 0; i < companionLocalLive.Count; i++)
                    if (companionLocalLive[i].key == key) { used = true; break; }
                if (!used && !companionRemovedKeys.Contains(key)) return key;
            }
        }

        private void ReadLocalCompanionState(LocalCompanion entry, byte kind)
        {
            if (kind == CompanionsWire.KindClone) return;
            if (kind == CompanionKindHover)
            {
                ReadLocalCompanionHoverState(entry);
                return;
            }
            tk2dBaseSprite sprite = null;
            tk2dSpriteAnimator animator = null;
            bool moving = false;
            bool luteBuff = false;
            if (kind == CompanionKindActor)
            {
                AIActor actor = entry.target as AIActor;
                if (actor != null)
                {
                    entry.position = actor.transform.position;
                    sprite = actor.sprite;
                    animator = actor.spriteAnimator;
                    if (actor.specRigidbody != null) moving = actor.specRigidbody.Velocity.sqrMagnitude > 0.01f;
                    CompanionController companion = actor.GetComponent<CompanionController>();
                    if (companion != null)
                        luteBuff = companionLuteVfxField.GetValue(companion) as GameObject != null;
                }
            }
            else
            {
                PlayerOrbital orbital = entry.target as PlayerOrbital;
                if (orbital != null)
                {
                    entry.position = orbital.transform.position;
                    BabyDragunController baby = orbital.GetComponent<BabyDragunController>();
                    if (baby != null && IsClient) RememberBabyDragunOrbital(entry.key, orbital);
                    if (baby != null && baby.HeadAnimator != null)
                    {
                        sprite = baby.HeadAnimator.sprite ?? orbital.sprite;
                        animator = baby.HeadAnimator.spriteAnimator ?? orbital.spriteAnimator;
                    }
                    else
                    {
                        sprite = orbital.sprite;
                        animator = orbital.spriteAnimator;
                    }
                    luteBuff = companionOrbitalLuteVfxField.GetValue(orbital) as GameObject != null;
                }
                else
                {
                    PlayerOrbitalFollower follower = entry.target as PlayerOrbitalFollower;
                    if (follower != null)
                    {
                        entry.position = follower.transform.position;
                        sprite = follower.sprite;
                        animator = follower.spriteAnimator;
                    }
                }
            }
            if (animator != null && animator.Library != null && animator.Library.clips != null
                && IsReplicaLoopSectionStartValid(animator.CurrentClip))
            {
                int index = Array.IndexOf(animator.Library.clips, animator.CurrentClip);
                if (index >= 0 && index <= 255) entry.clip = (byte)index;
                entry.frame = (byte)Mathf.Clamp(animator.CurrentFrame, 0, 255);
            }
            byte flags = 0;
            if (sprite != null)
            {
                if (sprite.FlipX) flags |= CompanionsWire.FlagFlip;
                if (sprite.renderer != null && sprite.renderer.enabled) flags |= CompanionsWire.FlagVisible;
            }
            else
            {
                flags |= CompanionsWire.FlagVisible;
            }
            if (moving) flags |= CompanionsWire.FlagMoving;
            if (luteBuff) flags |= CompanionsWire.FlagLuteBuff;
            if (((entry.flags ^ flags) & CompanionsWire.FlagLuteBuff) != 0) companionStateTimer = 0f;
            entry.flags = flags;
            if (IsCompanionOrbital(kind))
            {
                PlayerOrbital orbital = entry.target as PlayerOrbital;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (orbital != null && player != null && orbital.transform != null)
                {
                    // 方位角 = 石头相对主人中心的角度（含原生 `360/同层数量*tierIndex + 时间*转速` 两项），
                    // 接收端据此把相位锁定到持有端的同一格，而不必自己复算分层。
                    Vector2 center = player.CenterPosition;
                    Vector2 position = orbital.transform.position;
                    entry.angle = CompanionsWire.AngleToByte(
                        Mathf.Atan2(position.y - center.y, position.x - center.x) * Mathf.Rad2Deg);
                }
            }
        }

        // kind=4 的持有端采样：sprite 实际资源 + 世界位（相对玩家 transform.position）+ 世界 z 朝向 +
        // FlipY + 可见。姿态每拍写进 12B definition（`CompanionsWire.HoverPoseLength`），
        // 由 `SendCompanionState` 随全量表带上线。
        private void ReadLocalCompanionHoverState(LocalCompanion entry)
        {
            HoveringGunController hover = entry.target as HoveringGunController;
            PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
            if (hover == null || player == null)
            {
                entry.flags = 0;
                PrepareCompanionDefinition(entry);
                return;
            }
            tk2dBaseSprite sprite = hover.sprite;
            bool visible = false;
            bool flipY = false;
            if (sprite != null)
            {
                entry.hoverSpriteId = Mathf.Clamp(sprite.spriteId, 0, 65535);
                Transform transform = sprite.transform;
                Vector3 relative = transform.position - player.transform.position;
                entry.hoverRelX = relative.x;
                entry.hoverRelY = relative.y;
                entry.hoverAim = transform.eulerAngles.z;
                flipY = sprite.FlipY;
                visible = sprite.renderer != null && sprite.renderer.enabled;
            }
            entry.hoverFlipY = flipY;
            entry.hoverVisible = visible;
            byte flags = 0;
            if (visible) flags |= CompanionsWire.FlagVisible;
            // kind=4 不用水平的 `FlagFlip`（旧 kind 语义），垂直翻转走专用 bit4。
            if (flipY) flags |= CompanionsWire.FlagHoverYFlip;
            entry.flags = flags;
            PrepareCompanionDefinition(entry);
        }

        private void ReleaseLocalCompanions(string reason)
        {
            companionSnapshotCount = -1;
            companionNextDefinitionAt = 0f;
            if (companionLocalLive.Count == 0) return;
            for (int i = 0; i < companionLocalLive.Count; i++)
            {
                companionRemovedKeys.Add(companionLocalLive[i].key);
                companionLocalLive[i].target = null;
                companionLocalPool.Add(companionLocalLive[i]);
            }
            companionLocalLive.Clear();
            companionStateTimer = 0f;
            companionLastEvent = "release " + reason;
        }

        // A short reconnect may retain native clones without another InitializeOwner call.
        // Scan once per ready owner/binding; don't borrow controllers from an unloaded floor.
        private void RecoverLocalClones820(GameManager gm)
        {
            var owner = gm.PrimaryPlayer;
            uint binding = LocalOriginBinding();
            if (binding == 0 || owner == null || owner.IsGhost || IsShadowPlayer(owner)
                || (companionsState.cloneScannedBinding820 == binding && companionsState.cloneScannedOwner820 == owner)) return;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var dungeon = gm.Dungeon;
            var data = dungeon != null ? dungeon.data : null;
            if (!scene.isLoaded || (!gm.IsFoyer && data == null)) return;
            companionsState.clones820.Clear();
            foreach (var clone in UnityEngine.Object.FindObjectsOfType<KageBunshinController>())
            {
                if (clone == null || !clone.isActiveAndEnabled || clone.Owner != owner || clone.sprite == null
                    || clone.gameObject.scene != scene) continue;
                if (data != null)
                {
                    var cell = ((Vector2)clone.transform.position).ToIntVector2(VectorConversions.Floor);
                    if (!data.CheckInBounds(cell) || data[cell] == null || data[cell].parentRoom == null) continue;
                }
                companionsState.clones820.Add(clone);
            }
            companionsState.cloneScannedBinding820 = binding;
            companionsState.cloneScannedOwner820 = owner;
        }
        private void EnsureCloneHooks()
        {
            if (companionsState.cloneHooks820) return;
            companionsState.cloneHooks820 = true;
            try
            {
                var h = new Harmony("etgm.820.clone");
                var t = typeof(KageBunshinController);
                h.Patch(AccessTools.Method(t, "OnDestroy"), prefix: new HarmonyMethod(
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "CloneGone820")));
                h.Patch(AccessTools.Method(t, "InitializeOwner", new Type[] { typeof(PlayerController) }),
                    postfix: new HarmonyMethod(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CloneInit820")));
                h.Patch(AccessTools.Method(t, "HandleProjectile"), transpiler: new HarmonyMethod(
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "CloneShot820")));
            }
            catch (Exception ex) { LogBoth("Clone hook: " + ex.Message); }
        }

        private static void CloneInit820(KageBunshinController __instance)
        {
            var p = Instance;
            if (p == null || !p.CompanionLocalReady() || __instance == null
                || __instance.Owner != GameManager.Instance.PrimaryPlayer || IsShadowPlayer(__instance.Owner)
                || __instance.Owner.IsGhost || p.companionsState.clones820.Contains(__instance)) return;
            p.companionsState.clones820.Add(__instance);
        }

        private static void CloneGone820(KageBunshinController __instance)
        {
            if (Instance != null && Instance.companionsState.clones820.Remove(__instance)) Instance.companionStateTimer = 0f;
        }

        // Only this native copy site, after owner and shooter assignment. No gun fire callback.
        private static IEnumerable<CodeInstruction> CloneShot820(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(Projectile), "SetNewShooter", new Type[] { typeof(SpeculativeRigidbody) });
            foreach (var op in instructions)
            {
                if (original != null && original.Equals(op.operand)
                    && op.opcode == System.Reflection.Emit.OpCodes.Callvirt)
                {
                    op.opcode = System.Reflection.Emit.OpCodes.Call;
                    op.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CloneShooter820");
                }
                yield return op;
            }
        }

        private static void CloneShooter820(Projectile shot, SpeculativeRigidbody shooter)
        {
            shot.SetNewShooter(shooter);
            var p = Instance;
            if (p != null && p.CompanionLocalReady() && shot != null && shot.Owner == GameManager.Instance.PrimaryPlayer
                && !IsShadowProjectile(shot) && !IsShadowPlayer(shot.Owner))
            {
                // This marker uses the source table's existing destruction and pool-boundary cleanup.
                // Write before capture: a budget deferral/rescan must classify the same native instance.
                p.firedShotSources[shot] = CloneShotSource820;
                p.WatchProjectile(shot);
                p.CaptureLocalPlayerShot(shot);
            }
        }

        private void EnsureCompanionHoverHooks()
        {
            if (companionsState.companionHoverHooksInstalled || companionsState.companionHoverHooksFailed) return;
            try
            {
                Harmony harmony = new Harmony("etgm.226.hover-owned");
                MethodInfo enable = AccessTools.Method(typeof(HoveringGunSynergyProcessor), "Enable",
                    new Type[] { typeof(int) });
                if (enable != null)
                    harmony.Patch(enable, postfix: new HarmonyMethod(
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionHoverEnablePostfix")));
                MethodInfo itemEnable = AccessTools.Method(typeof(OnActiveItemUsedSynergyProcessor),
                    "EnableHoveringGun", new Type[] { typeof(int) });
                if (itemEnable != null)
                    harmony.Patch(itemEnable, postfix: new HarmonyMethod(
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionHoverItemEnablePostfix")));
                MethodInfo destroy = AccessTools.Method(typeof(HoveringGunController), "OnDestroy");
                if (destroy != null)
                    harmony.Patch(destroy, prefix: new HarmonyMethod(
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionHoverDestroyPrefix")));
                companionsState.companionHoverHooksInstalled = enable != null;
                if (!companionsState.companionHoverHooksInstalled)
                {
                    companionsState.companionHoverHooksFailed = true;
                    LogBoth("COMPANION: hover creation entry not found; hover sync uses the bounded scan only.");
                }
            }
            catch (Exception error)
            {
                companionsState.companionHoverHooksFailed = true;
                LogBoth("COMPANION: hover creation hooks failed: " + error.Message);
            }
        }

        // ═══════════════════════════════════════════════════════════════════
        // #93：客机复制体的"非原生轨道"守卫 + 幼龙转换登记
        // ═══════════════════════════════════════════════════════════════════
        // ① 复制体拆除：`BuildCompanionProxy` 对本文件里的每个 MonoBehaviour 调 `Object.Destroy`
        //    （见下面 :1823 起的循环），其中就有原生 `PlayerOrbital`。复制出来的环绕体从来没有走过
        //    `PlayerOrbital.Initialize(PlayerController)`（`decompiled/PlayerOrbital.cs:127-152` 是
        //    唯一赋值点；接收端没有 PlayerController，`EtgMultiplayerProtocol.cs:346-350` 同结论）
        //    ⇒ `m_owner == null`，而原生 `OnDestroy`（`decompiled/PlayerOrbital.cs:327-337`）无条件
        //    解引用 `m_owner` ⇒ 客机拆复制体就抛 NullReferenceException（整窗被异常闸门拒掉）。
        //    守卫判据只取 `Owner == null`：真轨道在 `DecoupleBabyDragun`（`PlayerOrbital.cs:180-194`）
        //    里先 `orbitals.Remove` 再 `Destroy(this)`，owner 全程非空。原生 `OnDestroy` 体内没有
        //    `base.OnDestroy()`，被跳过的只有 tier 序号回填与自我摘除，对真路径没有语义。
        // ② 幼龙合体：原生 `DraGunController.Update`（`decompiled/DraGunController.cs:249-263`）在
        //    近死阶段调用 `BabyDragunController.BecomeEnemy`（`decompiled/BabyDragunController.cs:205-234`），
        //    把玩家的环绕体幼龙变成脱离 `orbitals` 的附属飞行体；它没有 `AIActor`/`HealthHaver`，
        //    不能作为 `enemyStates` 条目登记。这里只在转换前后捕获真实幼龙、itemId、companion key、
        //    owner slot 和 segments，交给独立的 pose/terminal 通道，客机仅重建纯 sprite 表现。
        private bool companionReplicaHooksInstalled;
        private void EnsureCompanionReplicaHooks()
        {
            if (companionReplicaHooksInstalled || companionsState.companionReplicaHooksFailed) return;
            try
            {
                Harmony harmony = new Harmony("etgm.93.companion-replica");
                MethodInfo orbitalDestroy = AccessTools.Method(typeof(PlayerOrbital), "OnDestroy");
                if (orbitalDestroy != null)
                    harmony.Patch(orbitalDestroy, prefix: new HarmonyMethod(
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionOrbitalDestroyPrefix")));
                MethodInfo followerDestroy = AccessTools.Method(typeof(PlayerOrbitalFollower), "OnDestroy");
                if (followerDestroy != null)
                    harmony.Patch(followerDestroy, prefix: new HarmonyMethod(
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionOrbitalFollowerDestroyPrefix")));
                MethodInfo becomeEnemy = AccessTools.Method(typeof(BabyDragunController), "BecomeEnemy",
                    new Type[] { typeof(DraGunController) });
                if (becomeEnemy != null)
                {
                    harmony.Patch(becomeEnemy,
                        prefix: new HarmonyMethod(AccessTools.Method(
                            typeof(EtgMultiplayerPlugin), "CompanionBabyBecomeEnemyPrefix")),
                        postfix: new HarmonyMethod(AccessTools.Method(
                            typeof(EtgMultiplayerPlugin), "CompanionBabyBecomeEnemyPostfix")));
                }
                companionReplicaHooksInstalled = orbitalDestroy != null && becomeEnemy != null;
                // Both the admission and floor/session gates run before this dispatch.
                harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandleClientWorldPacket"),
                    postfix: new HarmonyMethod(AccessTools.Method(
                        typeof(EtgMultiplayerPlugin), "CompanionBabyReceiptPostfix")));
                if (!companionReplicaHooksInstalled)
                {
                    companionsState.companionReplicaHooksFailed = true;
                    LogBoth("COMPANION: replica teardown or conversion hook missing; native promotion disabled.");
                }
                if (becomeEnemy == null)
                    LogBoth("COMPANION: BabyDragunController.BecomeEnemy not found; baby conversion not registered.");
            }
            catch (Exception error)
            {
                companionsState.companionReplicaHooksFailed = true;
                LogBoth("COMPANION: replica hooks failed: " + error.Message);
            }
        }

        private static bool CompanionOrbitalDestroyPrefix(PlayerOrbital __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return true;
            try
            {
                // 真轨道：原逻辑必须照跑（原生路径 owner 全程非空）。
                if (__instance.Owner != null) return true;
                plugin.companionsState.companionReplicaDestroyGuarded++;
                if (plugin.companionsState.companionReplicaDestroyGuarded <= 3)
                    plugin.LogBoth("COMPANION: replica orbital " + __instance.gameObject.name
                        + " has no owner; native OnDestroy skipped ("
                        + plugin.companionsState.companionReplicaDestroyGuarded + ")");
                return false;
            }
            catch (Exception error)
            {
                plugin.LogBoth("COMPANION: replica orbital guard failed: " + error.Message);
                return true;
            }
        }

        private static bool CompanionOrbitalFollowerDestroyPrefix(PlayerOrbitalFollower __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || companionOrbitalFollowerOwnerField == null) return true;
            try
            {
                if (companionOrbitalFollowerOwnerField.GetValue(__instance) != null) return true;
                plugin.companionsState.companionReplicaDestroyGuarded++;
                if (plugin.companionsState.companionReplicaDestroyGuarded <= 3)
                    plugin.LogBoth("COMPANION: replica follower " + __instance.gameObject.name
                        + " has no owner; native OnDestroy skipped ("
                        + plugin.companionsState.companionReplicaDestroyGuarded + ")");
                return false;
            }
            catch (Exception error)
            {
                plugin.LogBoth("COMPANION: replica follower guard failed: " + error.Message);
                return true;
            }
        }

        private static void CompanionBabyBecomeEnemyPrefix(BabyDragunController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            plugin.CaptureConvertedBabyDragun(__instance);
        }

        private static void CompanionBabyBecomeEnemyPostfix(BabyDragunController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && __instance != null) plugin.RegisterConvertedBabyDragun(__instance);
        }

        // Harmony 注入的方法一律静态：实例从 `Instance` 取，取不到就什么都不做。
        private static void CompanionHoverEnablePostfix(HoveringGunSynergyProcessor __instance, int __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            try
            {
                plugin.RegisterCompanionHover(
                    plugin.ReadHoverProcessorController(__instance, companionHoverProcessorField, __0),
                    CompanionsWire.HoverCreatorKindWeapon, (byte)Mathf.Clamp(__0, 0, 255));
            }
            catch (Exception) { }
        }

        private static void CompanionHoverItemEnablePostfix(OnActiveItemUsedSynergyProcessor __instance, int __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            try
            {
                plugin.RegisterCompanionHover(
                    plugin.ReadHoverProcessorController(__instance, companionHoverItemProcessorField, __0),
                    CompanionsWire.HoverCreatorKindItem, (byte)Mathf.Clamp(__0, 0, 255));
            }
            catch (Exception) { }
        }

        private static void CompanionHoverDestroyPrefix(HoveringGunController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && __instance != null) plugin.UnregisterCompanionHover(__instance);
        }

        private HoveringGunController ReadHoverProcessorController(object processor, FieldInfo field, int index)
        {
            if (processor == null || field == null || index < 0) return null;
            IList hovers = field.GetValue(processor) as IList;
            if (hovers == null || index >= hovers.Count) return null;
            return hovers[index] as HoveringGunController;
        }

        private void RegisterCompanionHover(HoveringGunController controller, byte creatorKind,
            byte creatorIndex)
        {
            if (controller == null) return;
            int targetGunId = -1;
            try
            {
                Gun target = companionHoverTargetGunField != null
                    ? companionHoverTargetGunField.GetValue(controller) as Gun : null;
                if (target != null) targetGunId = target.PickupObjectId;
            }
            catch (Exception) { }
            if (targetGunId < 0) return;   // 目标枪资源定不出来就不上线，不猜一个 id
            OwnedHover owned;
            if (companionHovers.TryGetValue(controller, out owned) && owned != null)
            {
                owned.targetGunId = targetGunId;
                owned.creatorKind = creatorKind;
                owned.creatorIndex = creatorIndex;
                return;
            }
            owned = new OwnedHover();
            owned.controller = controller;
            owned.targetGunId = targetGunId;
            owned.creatorKind = creatorKind;
            owned.creatorIndex = creatorIndex;
            companionHovers[controller] = owned;
            companionHoverRegistered++;
        }

        private void UnregisterCompanionHover(HoveringGunController controller)
        {
            if (controller == null) return;
            companionHovers.Remove(controller);
        }

        private void ClearCompanionHoverRegistrations()
        {
            companionsState.clones820.Clear();
            companionsState.cloneScannedBinding820 = 0;
            companionsState.cloneScannedOwner820 = null;
            knifeShields.Clear();
            companionHovers.Clear();
            companionHoverScanAt = 0f;
        }

        // 每拍把登记表里的活实例标进本地全量表；销毁的实例顺手剔除（OnDestroy 钩子漏了也能自愈）。
        // 兜底扫描按 `CompanionHoverScanInterval` 限频，只补"钩子没装/漏钩"的实例。
        private void RefreshCompanionHoverRegistrations(PlayerController player, long stamp)
        {
            if (Time.unscaledTime >= companionHoverScanAt)
            {
                companionHoverScanAt = Time.unscaledTime + CompanionHoverScanInterval;
                ScanCompanionHoverFallback(player);
            }
            companionsState.companionHoverScratch.Clear();
            foreach (KeyValuePair<HoveringGunController, OwnedHover> pair in companionHovers)
            {
                HoveringGunController controller = pair.Key;
                OwnedHover owned = pair.Value;
                if (controller == null || owned == null)
                {
                    companionsState.companionHoverScratch.Add(controller);
                    continue;
                }
                MarkLocalCompanion(controller, CompanionKindHover, "", owned.targetGunId, stamp,
                    owned.creatorKind, owned.creatorIndex);
            }
            // 兜底剔除：Unity 的 `== null` 对已销毁对象为真，但字典删除按引用，所以这里**无条件**删。
            for (int i = 0; i < companionsState.companionHoverScratch.Count; i++)
                companionHovers.Remove(companionsState.companionHoverScratch[i]);
        }

        // 兜底：只在钩子漏接的实例上自愈。创建者仍按原生实例引用定位（m_hovers 里是同一个 controller），
        // 定不出来就不登记 —— 不按名字/顺序认领。
        private void ScanCompanionHoverFallback(PlayerController player)
        {
            if (player == null || companionHoverTargetGunField == null) return;
            HoveringGunController[] found = null;
            try { found = player.GetComponentsInChildren<HoveringGunController>(true); }
            catch (Exception) { return; }
            if (found == null) return;
            for (int i = 0; i < found.Length; i++)
            {
                HoveringGunController controller = found[i];
                if (controller == null || companionHovers.ContainsKey(controller)) continue;
                byte creatorKind;
                byte creatorIndex;
                if (!TryResolveCompanionHoverCreator(player, controller, out creatorKind, out creatorIndex))
                    continue;
                RegisterCompanionHover(controller, creatorKind, creatorIndex);
                if (companionHovers.ContainsKey(controller)) companionHoverFallbackRegistered++;
            }
        }

        private bool TryResolveCompanionHoverCreator(PlayerController player, HoveringGunController controller,
            out byte creatorKind, out byte creatorIndex)
        {
            creatorKind = CompanionsWire.HoverCreatorKindWeapon;
            creatorIndex = 0;
            if (player == null || controller == null) return false;
            GunInventory inventory = player.inventory;
            if (inventory != null && inventory.AllGuns != null && companionHoverProcessorField != null)
                for (int i = 0; i < inventory.AllGuns.Count; i++)
                {
                    Gun gun = inventory.AllGuns[i];
                    if (gun == null) continue;
                    HoveringGunSynergyProcessor[] processors = gun.GetComponents<HoveringGunSynergyProcessor>();
                    if (processors == null) continue;
                    for (int p = 0; p < processors.Length; p++)
                    {
                        int index = CompanionHoverIndexOf(processors[p], companionHoverProcessorField, controller);
                        if (index < 0) continue;
                        creatorIndex = (byte)Mathf.Clamp(index, 0, 255);
                        return true;
                    }
                }
            List<PassiveItem> passives = player.passiveItems;
            if (passives != null && companionHoverProcessorField != null)
                for (int i = 0; i < passives.Count; i++)
                {
                    PassiveItem item = passives[i];
                    if (item == null) continue;
                    HoveringGunSynergyProcessor[] processors = item.GetComponents<HoveringGunSynergyProcessor>();
                    if (processors == null) continue;
                    for (int p = 0; p < processors.Length; p++)
                    {
                        int index = CompanionHoverIndexOf(processors[p], companionHoverProcessorField, controller);
                        if (index < 0) continue;
                        creatorIndex = (byte)Mathf.Clamp(index, 0, 255);
                        return true;
                    }
                }
            List<PlayerItem> actives = player.activeItems;
            if (actives != null && companionHoverItemProcessorField != null)
                for (int i = 0; i < actives.Count; i++)
                {
                    PlayerItem item = actives[i];
                    if (item == null) continue;
                    OnActiveItemUsedSynergyProcessor[] processors =
                        item.GetComponents<OnActiveItemUsedSynergyProcessor>();
                    if (processors == null) continue;
                    for (int p = 0; p < processors.Length; p++)
                    {
                        int index = CompanionHoverIndexOf(processors[p], companionHoverItemProcessorField, controller);
                        if (index < 0) continue;
                        creatorKind = CompanionsWire.HoverCreatorKindItem;
                        creatorIndex = (byte)Mathf.Clamp(index, 0, 255);
                        return true;
                    }
                }
            return false;
        }

        private static int CompanionHoverIndexOf(object processor, FieldInfo field,
            HoveringGunController controller)
        {
            if (processor == null || field == null || controller == null) return -1;
            IList hovers = field.GetValue(processor) as IList;
            if (hovers == null) return -1;
            for (int i = 0; i < hovers.Count; i++)
                if (ReferenceEquals(hovers[i], controller)) return i;
            return -1;
        }

        // ═══════════════════════════════════════════════════════════════════
        // 持有端：发包
        // ═══════════════════════════════════════════════════════════════════
        private void SendCompanionChannel(float dt, bool localReady)
        {
            if (!localReady)
            {
                companionRemovedKeys.Clear();
                return;
            }
            bool removing = companionRemovedKeys.Count != 0;
            companionStateTimer -= dt;
            if (companionStateTimer > 0f && !removing) return;
            companionStateTimer = CompanionStateInterval;
            bool endingLast = removing && !companionLocalLive.Exists(entry => !entry.definitionUnresolved);
            if (removing && !endingLast) SendCompanionEnds();
            SendCompanionState();
            if (endingLast) SendCompanionEnds();
            companionRemovedKeys.Clear();
        }

        // 只在条目出现/身份变化时算一次，发送路径两遍都读缓存。
        private void PrepareCompanionDefinition(LocalCompanion entry)
        {
            if (entry.kind == CompanionKindHover)
            {
                // kind=4 的 definition 是**每拍姿态载荷**（12B），不是一次性身份：逐拍重写。
                // 目标枪未知（登记时没读出资源）就不上线 —— 与"不认识创建点就不猜"同一判据。
                int wireGun = pickupWireMap != null ? pickupWireMap.ToWirePickupId(entry.hoverTargetGunId, true) : -1;
                entry.definitionUnresolved = wireGun < 0 || wireGun >= ushort.MaxValue;
                if (entry.definitionUnresolved)
                {
                    entry.definition = null;
                    entry.definitionLength = 0;
                    return;
                }
                if (entry.definition == null || entry.definition.Length != CompanionsWire.HoverPoseLength)
                    entry.definition = new byte[CompanionsWire.HoverPoseLength];
                CompanionsWire.WriteHoverPose(entry.definition, wireGun, entry.hoverSpriteId,
                    entry.hoverAim, entry.hoverRelX, entry.hoverRelY, entry.hoverCreatorIndex,
                    entry.hoverCreatorKind);
                entry.definitionLength = CompanionsWire.HoverPoseLength;
                return;
            }
            if (IsCompanionOrbital(entry.kind))
            {
                // 4 字节 LE 物品 id + 可选 ASCII 变体标记（两者的唯一定义见 `CompanionsWire`）。
                // 变体取不出合法字节（超长/非 ASCII）时，**整条不发**：绝不能退回 4 字节旧形式 ——
                // 那等于告诉接收端"按老规则挑一个"，与接收端"不认识就拒绝"的合同正好相反，
                // 会把一具真实可见的环绕体静默画成另一个预制体。宁可不上线，也要保持同一个判据。
                int wireItem = pickupWireMap != null ? pickupWireMap.ToWirePickupId(entry.itemId) : -1;
                if (wireItem <= 0 || !CompanionsWire.CanEncodeIdentity(entry.guid, CompanionsWire.OrbitalVariantMax))
                {
                    entry.definition = null;
                    entry.definitionLength = 0;
                    entry.definitionUnresolved = true;
                    return;
                }
                entry.definitionUnresolved = false;
                int extra = entry.guid.Length;
                byte[] orbitalBytes = new byte[4 + extra];
                ProjectileWire.WriteUInt32(orbitalBytes, 0, (uint)wireItem);
                for (int i = 0; i < extra; i++) orbitalBytes[4 + i] = (byte)entry.guid[i];
                entry.definition = orbitalBytes;
                entry.definitionLength = orbitalBytes.Length;
                return;
            }
            entry.definitionUnresolved = false;
            if (string.IsNullOrEmpty(entry.guid))
            {
                entry.definition = null;
                entry.definitionLength = 0;
                return;
            }
            int count = entry.guid.Length;
            byte[] bytes = new byte[count];
            for (int i = 0; i < count; i++) bytes[i] = (byte)entry.guid[i];
            entry.definition = bytes;
            entry.definitionLength = count;
        }

        // Three normal ticks (0.36s); leave headroom for float timestamp rounding.
        private const float CompanionStationaryIntervalSeconds = 0.35f;
        private float companionLastSentAt;
        private int companionSnapshotCount = -1;
        private int companionSnapshotOwner;
        private uint companionSnapshotFloor;
        private uint companionSnapshotBinding;
        private readonly LocalCompanion[] companionSnapshot = CreateCompanionSnapshot();

        private static LocalCompanion[] CreateCompanionSnapshot()
        {
            int capacity = Math.Max(CompanionsWire.ActorGuidMax,
                Math.Max(4 + CompanionsWire.OrbitalVariantMax, CompanionsWire.HoverPoseLength));
            LocalCompanion[] entries = new LocalCompanion[CompanionsWire.MaxRecords];
            for (int i = 0; i < entries.Length; i++)
                entries[i] = new LocalCompanion { definition = new byte[capacity] };
            return entries;
        }

        private bool CanSkipCompanionState(float sampledAt, int owner, uint floor, uint binding)
        {
            if (companionRemovedKeys.Count != 0 || companionSnapshotCount != companionPublishable.Count
                || companionSnapshotCount < 0 || companionSnapshotCount > companionSnapshot.Length
                || companionSnapshotOwner != owner || companionSnapshotFloor != floor
                || companionSnapshotBinding != binding
                || float.IsNaN(sampledAt) || float.IsNaN(companionLastSentAt)
                || !(sampledAt >= companionLastSentAt)
                || !(sampledAt - companionLastSentAt < CompanionStationaryIntervalSeconds)) return false;
            for (int i = 0; i < companionSnapshotCount; i++)
            {
                LocalCompanion entry = companionPublishable[i];
                LocalCompanion prior = companionSnapshot[i];
                if (sampledAt - entry.spawnedAt < CompanionDefinitionResendSeconds
                    || entry.key != prior.key
                    || entry.kind != prior.kind
                    || entry.guid != prior.guid
                    || entry.itemId != prior.itemId
                    || entry.clip != prior.clip
                    || entry.frame != prior.frame
                    || entry.angle != prior.angle
                    || entry.flags != prior.flags
                    || entry.position.x != prior.position.x
                    || entry.position.y != prior.position.y
                    || entry.hoverTargetGunId != prior.hoverTargetGunId
                    || entry.hoverSpriteId != prior.hoverSpriteId
                    || entry.hoverAim != prior.hoverAim
                    || entry.hoverRelX != prior.hoverRelX
                    || entry.hoverRelY != prior.hoverRelY
                    || entry.hoverFlipY != prior.hoverFlipY
                    || entry.hoverVisible != prior.hoverVisible
                    || entry.hoverCreatorIndex != prior.hoverCreatorIndex
                    || entry.hoverCreatorKind != prior.hoverCreatorKind
                    || entry.definitionLength != prior.definitionLength) return false;
                if (entry.definitionLength > 0 && (entry.definition == null || entry.definitionLength > prior.definition.Length))
                    return false;
                for (int j = 0; j < entry.definitionLength; j++)
                    if (entry.definition[j] != prior.definition[j]) return false;
            }
            return true;
        }

        private void RememberCompanionState(float sampledAt, int owner, uint floor, uint binding)
        {
            int count = companionPublishable.Count;
            if (count > companionSnapshot.Length || float.IsNaN(sampledAt))
            {
                companionSnapshotCount = -1;
                return;
            }
            companionSnapshotCount = count;
            companionSnapshotOwner = owner;
            companionSnapshotFloor = floor;
            companionSnapshotBinding = binding;
            companionLastSentAt = sampledAt;
            for (int i = 0; i < count; i++)
            {
                LocalCompanion entry = companionPublishable[i];
                LocalCompanion prior = companionSnapshot[i];
                prior.key = entry.key;
                prior.kind = entry.kind;
                prior.guid = entry.guid;
                prior.itemId = entry.itemId;
                prior.clip = entry.clip;
                prior.frame = entry.frame;
                prior.angle = entry.angle;
                prior.flags = entry.flags;
                prior.position.x = entry.position.x;
                prior.position.y = entry.position.y;
                prior.hoverTargetGunId = entry.hoverTargetGunId;
                prior.hoverSpriteId = entry.hoverSpriteId;
                prior.hoverAim = entry.hoverAim;
                prior.hoverRelX = entry.hoverRelX;
                prior.hoverRelY = entry.hoverRelY;
                prior.hoverFlipY = entry.hoverFlipY;
                prior.hoverVisible = entry.hoverVisible;
                prior.hoverCreatorIndex = entry.hoverCreatorIndex;
                prior.hoverCreatorKind = entry.hoverCreatorKind;
                prior.definitionLength = entry.definitionLength;
                // Hover pose bytes are rewritten in place, not immutable identity data.
                if (entry.definitionLength > 0 && entry.definition != null && entry.definitionLength <= prior.definition.Length)
                    Array.Copy(entry.definition, prior.definition, entry.definitionLength);
                else if (entry.definitionLength > 0)
                {
                    companionSnapshotCount = -1;
                    return;
                }
            }
        }

        private void SendCompanionState()
        {
            // 只发**身份可上线**的条目。不可上线的条目（`definitionUnresolved`）在这条链上
            // 唯一正确的处置就是不发：退回旧形式 = 让对端去猜一个预制体，扩展开关没开 = 让
            // 旧端整包丢状态。两者都比"这一具暂时不可见"更坏，且后者还会连累同包的其他同伴。
            bool wasEmpty = companionPublishable.Count == 0;
            companionPublishable.Clear();
            for (int i = 0; i < companionLocalLive.Count; i++)
            {
                LocalCompanion candidate = companionLocalLive[i];
                if (candidate.definitionUnresolved) continue;
                if (companionPublishable.Count >= CompanionsWire.MaxRecords) { companionEntryOverflow++; break; }
                companionPublishable.Add(candidate);
            }
            bool empty = companionPublishable.Count == 0;
            if (wasEmpty && empty && !companionEmptyFollowup) return;
            companionEmptyFollowup = !wasEmpty && empty && companionRemovedKeys.Count == 0;
            float sampledAt = Time.unscaledTime;
            uint sourceTick = unchecked((uint)Environment.TickCount);
            bool refreshDefinitions = wasEmpty || sampledAt >= companionNextDefinitionAt;
            int owner = IsClient ? mySlot : 0;
            uint floor = unchecked((uint)(IsClient ? myFloor : hostFloorCounter));
            uint binding = LocalOriginBinding();
            if (!empty && !refreshDefinitions && CanSkipCompanionState(sampledAt, owner, floor, binding)) return;
            int first = 0;
            do
            {
                int end = first;
                int size = CompanionsWire.StateHeader;
                while (end < companionPublishable.Count && end - first < LocalCompanion.CompatiblePageRecords)
                {
                    LocalCompanion entry = companionPublishable[end];
                    bool wantDefinition = entry.definitionLength > 0
                        && (entry.kind == CompanionKindHover || entry.knifeSlot >= 0 || refreshDefinitions
                            || sampledAt - entry.spawnedAt < CompanionDefinitionResendSeconds);
                    int recordSize = CompanionsWire.RecordHeaderSize + (wantDefinition ? entry.definitionLength : 0);
                    if (size + recordSize > CompanionsWire.MaxStateBytes) break;
                    size += recordSize;
                    end++;
                }
                byte[] packet = LocalCompanion.RentStatePage(size);
                packet[20] = packet[21] = 0; // Reserved; no longer zeroed by allocation.
                ProjectileWire.WriteUInt32(packet, 0, Magic);
                packet[4] = MsgCompanionState;
                packet[5] = IsClient ? mySlot : (byte)0;
                packet[6] = (byte)(end - first);
                packet[7] = ProtocolRevision;
                ProjectileWire.WriteUInt32(packet, 8, ++companionSequence);
                ProjectileWire.WriteUInt32(packet, 12, floor);
                ProjectileWire.WriteUInt32(packet, 16, binding);
                ProjectileWire.WriteUInt32(packet, 22, sourceTick);
                int at = CompanionsWire.StateHeader;
                for (int index = first; index < end; index++)
                {
                    LocalCompanion entry = companionPublishable[index];
                    bool wantDefinition = entry.definitionLength > 0
                        && (entry.kind == CompanionKindHover || entry.knifeSlot >= 0 || refreshDefinitions
                            || sampledAt - entry.spawnedAt < CompanionDefinitionResendSeconds);
                    byte flags = entry.flags;
                    if (wantDefinition) flags |= CompanionsWire.FlagDefinition;
                    at = CompanionsWire.WriteRecord(packet, at, entry.key, flags, entry.kind, entry.clip, entry.frame,
                        entry.angle, entry.definition, wantDefinition ? entry.definitionLength : 0,
                        entry.position.x, entry.position.y);
                    companionEntriesSent++;
                }
                // Both paths copy into an envelope, coalescer slot or reset clone.
                try
                {
                    if (IsClient) SendWorldPacket(packet, manualPeer);
                    else BroadcastWorldPacket(packet);
                }
                finally { LocalCompanion.ReturnStatePage(packet); }
                companionStatesSent++;
                first = end;
            } while (first < companionPublishable.Count);
            RememberCompanionState(sampledAt, owner, floor, binding);
            if (refreshDefinitions) companionNextDefinitionAt = sampledAt + CompanionDefinitionResendSeconds;
        }

        private void SendCompanionEnds()
        {
            int total = Math.Min(companionRemovedKeys.Count, CompanionsWire.MaxRecords);
            for (int first = 0; first < total; first += LocalCompanion.CompatiblePageRecords)
            {
                int count = Math.Min(total - first, LocalCompanion.CompatiblePageRecords);
                byte[] packet = new byte[CompanionsWire.EndsHeader + count * 4];
                ProjectileWire.WriteUInt32(packet, 0, Magic);
                packet[4] = MsgCompanionEnds;
                packet[5] = IsClient ? mySlot : (byte)0;
                packet[6] = (byte)count;
                packet[7] = ProtocolRevision;
                ProjectileWire.WriteUInt32(packet, 8, ++companionSequence);
                ProjectileWire.WriteUInt32(packet, 12, unchecked((uint)(IsClient ? myFloor : hostFloorCounter)));
                ProjectileWire.WriteUInt32(packet, 16, LocalOriginBinding());
                for (int i = 0; i < count; i++)
                    ProjectileWire.WriteUInt32(packet, CompanionsWire.EndsHeader + i * 4, companionRemovedKeys[first + i]);
                if (IsClient) SendWorldPacket(packet, manualPeer);
                else BroadcastWorldPacket(packet);
                companionEndsSent++;
            }
        }

        // ═══════════════════════════════════════════════════════════════════
        // 接收端：主机中继 / 全端应用
        // ═══════════════════════════════════════════════════════════════════
        // 与 `RelayPlayerShotPacket`（`src/EtgMultiplayerPlayerShots.cs:322-336`）同一个形状：
        // 主机先按连接的分配结果**改写槽位**（不信包内自称），自己应用一次，再转发给其余连接。
        private void RelayCompanionPacket(byte[] packet, PeerHandle source, bool ending)
        {
            Peer peer;
            if (!peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0) return;
            if (ending ? !CompanionsWire.IsEndsShape(packet, ProtocolRevision)
                : !CompanionsWire.IsStateShape(packet, ProtocolRevision)) return;
            if (BitConverter.ToUInt32(packet, 16) != peer.originBinding
                || BitConverter.ToInt32(packet, 12) != hostFloorCounter) return;
            packet[5] = (byte)peer.assignedSlot;
            if (ending) HandleCompanionEnds(packet);
            else HandleCompanionState(packet);
            companionRelayed++;
            foreach (Peer recipient in peers.Values)
                if (recipient != peer && recipient.assignedSlot > 0) SendWorldPacket(packet, recipient.handle);
        }

        private void HandleCompanionState(byte[] data)
        {
            if (!CompanionsWire.IsStateShape(data, ProtocolRevision))
            {
                companionStateRejected++;
                return;
            }
            int slot = data[5];
            if (slot == mySlot) return;   // 本机自己的同伴是原生实体，没有副本
            if (!TryAcceptCompanionPacket(data)) { companionStateRejected++; return; }
            CompanionCursor cursor = companionCursors[slot];
            uint sequence = BitConverter.ToUInt32(data, 8);
            int count = data[6];
            // Only an empty State covers the whole slot. A newer page may already be here.
            Dictionary<uint, CompanionProxy> map;
            if (count == 0 && companionProxies.TryGetValue(slot, out map))
            {
                companionScratchKeys.Clear();
                foreach (var pair in map)
                    if (unchecked((int)(pair.Value.lastStateSequence - sequence)) <= 0)
                        companionScratchKeys.Add(pair.Key);
                foreach (uint key in companionScratchKeys)
                    DestroyCompanionProxy(map, key, map[key], "empty owner state");
                if (map.Count == 0) companionProxies.Remove(slot);
            }
            int at = CompanionsWire.StateHeader;
            for (int i = 0; i < count; i++)
            {
                int key, defOffset, defLength, next;
                byte flags, kind;
                int clip, frame, angle;
                if (!CompanionsWire.TryReadRecord(data, at, out key, out flags, out kind, out clip, out frame,
                        out angle, out defOffset, out defLength, out next))
                {
                    companionStateRejected++;
                    return;
                }
                at = next;
                if (!cursor.Accept(unchecked((uint)key), sequence)) { companionStateRejected++; continue; }
                ApplyCompanionRecord(slot, unchecked((uint)key), flags, kind, clip, frame, angle,
                    data, defOffset, defLength);
            }
            companionStateReceived++;
        }

        private void HandleCompanionEnds(byte[] data)
        {
            if (!CompanionsWire.IsEndsShape(data, ProtocolRevision))
            {
                companionStateRejected++;
                return;
            }
            int slot = data[5];
            if (slot == mySlot) return;
            if (!TryAcceptCompanionPacket(data)) { companionStateRejected++; return; }
            CompanionCursor cursor = companionCursors[slot];
            uint sequence = BitConverter.ToUInt32(data, 8);
            Dictionary<uint, CompanionProxy> map;
            companionProxies.TryGetValue(slot, out map);
            for (int i = 0; i < data[6]; i++)
            {
                uint key = BitConverter.ToUInt32(data, CompanionsWire.EndsHeader + i * 4);
                if (!cursor.Accept(key, sequence)) { companionStateRejected++; continue; }
                CompanionProxy proxy;
                if (map != null && map.TryGetValue(key, out proxy))
                    DestroyCompanionProxy(map, key, proxy, "owner said gone");
            }
            if (map != null && map.Count == 0) companionProxies.Remove(slot);
            companionEndsReceived++;
        }

        private bool TryAcceptCompanionPacket(byte[] data)
        {
            int slot = data[5], floor = BitConverter.ToInt32(data, 12);
            uint binding = BitConverter.ToUInt32(data, 16), sequence = BitConverter.ToUInt32(data, 8);
            Peer owner;
            if (!sessionStarted || wireSessionId == Guid.Empty || sessionEpoch == 0
                || floor != (IsClient ? myFloor : hostFloorCounter)
                || !remotePlayers.TryGetValue(slot, out owner) || owner == null
                || binding == 0 || owner.originBinding != binding) return false;
            CompanionCursor cursor;
            bool same = companionCursors.TryGetValue(slot, out cursor) && ReferenceEquals(cursor.owner, owner)
                && cursor.session == wireSessionId && cursor.epoch == sessionEpoch
                && cursor.floor == floor && cursor.binding == binding;
            if (!same)
            {
                Dictionary<uint, CompanionProxy> map;
                if (companionProxies.TryGetValue(slot, out map))
                {
                    foreach (KeyValuePair<uint, CompanionProxy> pair in map)
                        DestroyCompanionProxy(null, pair.Key, pair.Value, "origin namespace replaced");
                    companionProxies.Remove(slot);
                }
                cursor = new CompanionCursor { owner = owner, session = wireSessionId,
                    epoch = sessionEpoch, floor = floor, binding = binding, sequence = sequence };
                companionCursors[slot] = cursor;
            }
            return cursor.Begin(sequence, data[4] == MsgCompanionState, data[6] == 0);
        }

        private bool CompanionCursorCurrent(int slot)
        {
            CompanionCursor cursor;
            Peer owner;
            return sessionStarted && companionCursors.TryGetValue(slot, out cursor)
                && remotePlayers.TryGetValue(slot, out owner) && ReferenceEquals(cursor.owner, owner)
                && cursor.session == wireSessionId && cursor.epoch == sessionEpoch
                && cursor.binding == owner.originBinding
                && cursor.floor == (IsClient ? myFloor : hostFloorCounter);
        }

        private void ApplyCompanionRecord(int slot, uint key, byte flags, byte kind, int clip, int frame, int angle,
            byte[] data, int defOffset, int defLength)
        {
            if (IsConvertedBabyDragun(slot, key, companionCursors[slot].binding)) return;
            // Resolve the definition before admitting/replacing its proxy. A rejected wire ID
            // must not consume a slot or retire an existing companion with the same key.
            int itemId = 0, spriteId = 0;
            float aim = 0, relX = 0, relY = 0;
            byte creatorIndex = 0, creatorKind = 0;
            string variant = "";
            if (kind == CompanionKindHover)
            {
                if (!CompanionsWire.HoverPose(data, defOffset, defLength, out itemId, out spriteId, out aim,
                    out relX, out relY, out creatorIndex, out creatorKind)) return;
            }
            else if (IsCompanionOrbital(kind) && (flags & CompanionsWire.FlagDefinition) != 0
                && !CompanionsWire.OrbitalDefinition(data, defOffset, defLength, out itemId, out variant))
            { companionStateRejected++; return; }
            if (kind == CompanionKindHover || itemId != 0)
            {
                itemId = pickupWireMap != null ? pickupWireMap.FromWirePickupId(itemId, kind == CompanionKindHover) : -1;
                if (itemId < 0) { companionStateRejected++; return; }
            }
            Dictionary<uint, CompanionProxy> map;
            if (!companionProxies.TryGetValue(slot, out map))
            {
                map = new Dictionary<uint, CompanionProxy>();
                companionProxies[slot] = map;
            }
            CompanionProxy proxy;
            if (!map.TryGetValue(key, out proxy))
            {
                if (map.Count >= CompanionIdentityCapacity)
                {
                    if (kind == CompanionsWire.KindClone) return;
                    uint oldestKey = 0;
                    CompanionProxy oldest = null;
                    foreach (KeyValuePair<uint, CompanionProxy> pair in map)
                        if (pair.Value.kind == CompanionsWire.KindClone)
                        { oldestKey = pair.Key; oldest = pair.Value; break; }
                        else
                        if (oldest == null || pair.Value.lastStateAt < oldest.lastStateAt)
                        { oldestKey = pair.Key; oldest = pair.Value; }
                    DestroyCompanionProxy(map, oldestKey, oldest, "identity capacity");
                }
                proxy = new CompanionProxy();
                proxy.slot = slot;
                proxy.key = key;
                proxy.kind = kind;
                map[key] = proxy;
            }
            else if (proxy.kind != kind)
            {
                if (kind == CompanionsWire.KindClone) return;
                // 同一个 key 换了身份：只有持有端的 key 分配重启过才会发生，重建最安全。
                DestroyCompanionProxy(null, key, proxy, "identity changed");
                proxy.kind = kind;
                proxy.hasDefinition = false;
                proxy.guid = "";
                proxy.itemId = 0;
                proxy.variant = "";
                proxy.hoverGunId = -1;
                proxy.nextBuildAt = 0f;
                proxy.positionClock.Reset();
                proxy.positionHistory.Clear();
            }
            proxy.lastStateSequence = BitConverter.ToUInt32(data, 8);
            if (kind == CompanionsWire.KindClone)
            {
                proxy.lastStateAt = Time.unscaledTime;
                proxy.pos = new Vector2(BitConverter.ToSingle(data, defOffset - 8), BitConverter.ToSingle(data, defOffset - 4));
                proxy.wireClip = (byte)clip;
                proxy.wireFrame = (byte)frame;
                proxy.flip = (flags & CompanionsWire.FlagFlip) != 0;
                proxy.visible = (flags & CompanionsWire.FlagVisible) != 0;
                return;
            }
            // M2：kind=4 在定义块**之前**独立分派 —— 它的 12B definition 是姿态载荷，
            // 不是 Actor GUID / Orbital 物品 id，绝不能落入下面的分支（也不能计 rejected）。
            if (kind == CompanionKindHover)
            {
                ApplyCompanionHoverRecord(proxy, flags, itemId, spriteId, aim, relX, relY, creatorIndex, creatorKind);
                return;
            }
            if ((flags & CompanionsWire.FlagDefinition) != 0)
            {
                string guid = kind == CompanionKindActor ? ReadAscii(data, defOffset, defLength, proxy.guid) : "";
                // 变体也参与"身份变了"的判据：同一个 key 从 processor A 换成 processor B 时，
                // 旧副本必须拆掉重建，否则会继续用旧预制体代表新的创建点。
                if (proxy.hasDefinition && (proxy.guid != guid || proxy.itemId != itemId
                    || proxy.variant != variant))
                    DestroyCompanionProxy(null, key, proxy, "definition changed");
                proxy.guid = guid;
                proxy.itemId = itemId;
                proxy.variant = variant;
                proxy.hasDefinition = true;
            }
            float worldX = BitConverter.ToSingle(data, defOffset - CompanionsWire.RecordHeaderSize + 10);
            float worldY = BitConverter.ToSingle(data, defOffset - CompanionsWire.RecordHeaderSize + 14);
            proxy.latestPositionTime = proxy.positionClock.Observe(BitConverter.ToUInt32(data, 22), Time.unscaledTime);
            proxy.positionHistory.Add(proxy.latestPositionTime, proxy.lastStateSequence,
                new PlayoutFrame { x = worldX, y = worldY });
            if (proxy.go == null) proxy.pos = new Vector2(worldX, worldY);
            Vector2 anchor;
            if (proxy.go == null && proxy.hasDefinition && Time.unscaledTime >= proxy.nextBuildAt
                && TryCompanionAnchor(slot, out anchor))
            {
                proxy.nextBuildAt = Time.unscaledTime + 1f;
                GameObject prefab;
                if (IsKnifeProxy(proxy)) BuildKnifeProxy(proxy, clip | (frame << 8));
                else if (TryResolveCompanionPrefab(kind, proxy.guid, proxy.itemId, proxy.variant, out prefab)) BuildCompanionProxy(proxy, prefab);
                else companionDefinitionPending++;
            }
            proxy.wireClip = (byte)clip;
            proxy.wireFrame = (byte)frame;
            if (IsCompanionOrbital(kind))
            {
                proxy.wireAngle = (byte)angle;
                proxy.orbitSampleTime = BraveTime.ScaledTimeSinceStartup;
                proxy.orbitSamplePending = true;
            }
            proxy.flip = (flags & CompanionsWire.FlagFlip) != 0;
            proxy.luteBuff = (flags & CompanionsWire.FlagLuteBuff) != 0;
            bool visible = (flags & CompanionsWire.FlagVisible) != 0;
            if (proxy.visible != visible) SetCompanionProxyVisible(proxy, visible);
            if (proxy.go != null && proxy.clips != null && clip >= 0 && clip < proxy.clips.Length)
            {
                tk2dSpriteAnimationClip next = proxy.clips[clip];
                bool playable = IsReplicaLoopSectionStartValid(next);
                if (playable && !ReferenceEquals(next, proxy.clip))
                {
                    // 换了 clip：按上报的帧号落地，本地的帧钟从这一帧继续。
                    proxy.clip = next;
                    proxy.frame = frame;
                    proxy.pingPongPosition = frame;
                    proxy.frameClock = 0f;
                    proxy.appliedFrame = -1;
                }
                else if (playable && frame != proxy.frame)
                {
                    // 同一 clip 内只在**漂了 2 帧以上**才硬对齐（与 ghost 的判据一致，
                    // `src/EtgMultiplayerMod.cs:3449-3451`）：每拍都拉会把本地帧钟钉死在上报帧上，
                    // 8 Hz 的采样配 8~15 fps 的 clip 会变成明显的卡顿。环绕 clip 按帧数取环绕距离，
                    // 于是"本地走到了下一循环"不会被当成漂移。
                    if (CompanionFrameDrift(proxy.clip, proxy.frame, frame) > 2)
                    {
                        proxy.frame = frame;
                        proxy.pingPongPosition = frame;
                        proxy.frameClock = 0f;
                    }
                }
            }
            proxy.lastStateAt = Time.unscaledTime;
        }

        // ═══════════════════════════════════════════════════════════════════
        // 接收端：kind=4 悬浮召唤枪的纯表现代理
        // ═══════════════════════════════════════════════════════════════════
        // 为什么不用 `Instantiate("Global Prefabs/HoveringGun")` 再拆组件：该预制体根上的
        // `HoveringGunController.OnDestroy`（`decompiled/HoveringGunController.cs:433-459`）会无条件
        // `LootEngine.DoDefaultSynergyPoof(base.sprite.WorldCenter)` 并播放 `FinishedShootingAudioEvent`
        // —— 拆掉它的那一刻就会在远端造出一次爆散特效和一次收尾音，正是 R2 要避免的"拆组件触发副作用"。
        // 因此这里走本文件既有的等价实现：**裸 GameObject + tk2dSprite**（与 `Weapons.cs` 的远端枪
        // 视觉同一个已验证做法），sprite 资源与锚点按原生 `Initialize` 的同一套调用设置：
        // `SetSprite(targetGun.GetSprite().Collection, 上报的 spriteId)` + `PlaceAtLocalPositionByAnchor(MiddleCenter)`。
        // 不跑 Initialize/Fire/瞄准/扣弹，恒 0 碰撞体。
        private void ApplyCompanionHoverRecord(CompanionProxy proxy, byte flags, int gunId, int spriteId,
            float aim, float relX, float relY, byte creatorIndex, byte creatorKind)
        {
            // identity 切片 = 目标枪资源 + 实际 sprite + 创建点。只有它变化才拆掉重建；
            // aim/rel/flip/visible 是每拍姿态，**不**触发 Destroy（M2）。
            bool identityChanged = proxy.hoverGunId != gunId || proxy.hoverSpriteId != spriteId
                || proxy.hoverCreatorIndex != creatorIndex || proxy.hoverCreatorKind != creatorKind;
            proxy.hoverGunId = gunId;
            proxy.hoverSpriteId = spriteId;
            proxy.hoverCreatorIndex = creatorIndex;
            proxy.hoverCreatorKind = creatorKind;
            proxy.hoverAim = aim;
            proxy.hoverRelX = relX;
            proxy.hoverRelY = relY;
            proxy.hoverFlipY = (flags & CompanionsWire.FlagHoverYFlip) != 0;
            proxy.visible = (flags & CompanionsWire.FlagVisible) != 0;
            if (proxy.go != null && identityChanged)
                DestroyCompanionProxy(null, proxy.key, proxy, "hover identity changed");
            // 不可见时不建：持有端的 sprite 还没采到（spriteId 可能还是 0）时先不造错的对象，
            // 等可见的那一拍再按真实资源建。
            Vector2 root;
            if (proxy.go == null && proxy.visible && Time.unscaledTime >= proxy.nextBuildAt
                && TryCompanionHoverAnchor(proxy.slot, out root))
            {
                proxy.nextBuildAt = Time.unscaledTime + 1f;
                BuildCompanionHoverProxy(proxy);
            }
            proxy.lastStateAt = Time.unscaledTime;
        }

        private static bool IsKnifeProxy(CompanionProxy proxy)
        {
            return proxy.kind == CompanionKindOrbital && proxy.itemId == KnifeShieldPickup
                && proxy.variant.Length == 3 && proxy.variant[0] == 'k'
                && proxy.variant[1] >= '0' && proxy.variant[1] <= '3';
        }

        private void BuildKnifeProxy(CompanionProxy proxy, int spriteId)
        {
            KnifeShieldItem item = PickupObjectDatabase.GetById(KnifeShieldPickup) as KnifeShieldItem;
            if (item == null || item.knifePrefab == null) return;
            GameObject prefab = item.knifePrefab;
            tk2dBaseSprite source = prefab.GetComponent<tk2dBaseSprite>();
            tk2dSpriteCollectionData collection = source != null ? source.Collection : null;
            int index = proxy.variant[2] - 33;
            if (index >= 0)
            {
                tk2dSpriteAnimator animator = prefab.GetComponent<tk2dSpriteAnimator>();
                tk2dSpriteAnimationClip clip = animator != null ? animator.DefaultClip : null;
                if (clip == null || clip.frames == null || index >= clip.frames.Length || clip.frames[index] == null) return;
                collection = clip.frames[index].spriteCollection;
            }
            if (collection == null || collection.spriteDefinitions == null || spriteId >= collection.spriteDefinitions.Length) return;
            GameObject go = new GameObject("EtgmKnife_" + proxy.slot + "_" + proxy.key);
            proxy.go = go;
            try
            {
                tk2dSprite sprite = go.AddComponent<tk2dSprite>();
                sprite.SetSprite(collection, spriteId);
                sprite.HeightOffGround = 1.5f; // KnifeShieldEffect.Initialize
                if (((proxy.variant[1] - '0') & 1) != 0)
                {
                    Shader shader = Shader.Find("Brave/LitTk2dCustomFalloffTintableTiltedCutoutEmissive");
                    if (shader != null)
                    {
                        sprite.usesOverrideMaterial = true;
                        Material material = sprite.GetComponent<MeshRenderer>().material;
                        proxy.knifeMaterial = material;
                        material.shader = shader;
                        material.SetColor("_OverrideColor", new Color(20f / 51f, 0.8235294f, 0.47058824f));
                        material.SetFloat("_EmissivePower", 130f);
                    }
                }
                proxy.sprite = sprite;
                proxy.renderers = go.GetComponentsInChildren<Renderer>(true);
                SetCompanionProxyVisible(proxy, proxy.visible);
                companionSpawned++;
            }
            catch (Exception)
            {
                DestroyCompanionProxy(null, proxy.key, proxy, "knife sprite unavailable");
                proxy.nextBuildAt = Time.unscaledTime + 1f;
            }
        }

        private void BuildCompanionHoverProxy(CompanionProxy proxy)
        {
            Gun gun = null;
            try { gun = PickupObjectDatabase.GetById(proxy.hoverGunId) as Gun; } catch (Exception) { }
            tk2dBaseSprite gunSprite = gun != null ? gun.GetSprite() : null;
            tk2dSpriteCollectionData collection = gunSprite != null ? gunSprite.Collection : null;
            if (collection == null || collection.spriteDefinitions == null
                || proxy.hoverSpriteId < 0 || proxy.hoverSpriteId >= collection.spriteDefinitions.Length)
            {
                companionHoverResourceMissing++;
                proxy.nextBuildAt = Time.unscaledTime + 1f;
                return;
            }
            GameObject go = null;
            bool previousSpawningDummy = enemyReplicaAdmission.IsSpawningDummy;
            enemyReplicaAdmission.BeginDummySpawn();
            try
            {
                go = new GameObject("EtgmHoverGun_" + proxy.slot + "_" + proxy.key);
                tk2dSprite sprite = go.AddComponent<tk2dSprite>();
                sprite.SetSprite(collection, proxy.hoverSpriteId);
                sprite.PlaceAtLocalPositionByAnchor(Vector3.zero, tk2dBaseSprite.Anchor.MiddleCenter);
                proxy.go = go;
                proxy.renderers = go.GetComponentsInChildren<Renderer>(true);
                proxy.sprite = sprite;
                proxy.clips = null;
                proxy.clip = null;
                proxy.appliedFrame = -1;
                if (sprite.renderer != null) sprite.renderer.enabled = proxy.visible;
            }
            catch (Exception error)
            {
                if (go != null) UnityEngine.Object.Destroy(go);
                proxy.go = null;
                proxy.renderers = null;
                proxy.sprite = null;
                companionHoverResourceMissing++;
                proxy.nextBuildAt = Time.unscaledTime + 1f;
                LogBoth("COMPANION: hover proxy build failed gun=" + proxy.hoverGunId + " sprite="
                    + proxy.hoverSpriteId + ": " + error.Message);
                return;
            }
            finally { enemyReplicaAdmission.EndDummySpawn(previousSpawningDummy); }
            proxy.lastStateAt = Time.unscaledTime;
            companionHoverProxyCreated++;
            companionLastEvent = "hover rebuild slot=" + proxy.slot + " key=" + proxy.key
                + " gun=" + proxy.hoverGunId + " sprite=" + proxy.hoverSpriteId;
            LogCompanionProxy(proxy);
        }

        // 悬浮枪的锚点=这名远端玩家 ghost 的根位置（wire 的 rel 就是相对玩家 transform.position 的
        // sprite 世界位）。没有 ghost 就挂起表现，不拿姿态通道的插值位置冒充 —— 这具代理的
        // 位置是"锚点 + 绝对相对偏移"，锚点错了只会更歪。
        private bool TryCompanionHoverAnchor(int slot, out Vector2 root)
        {
            root = Vector2.zero;
            Peer peer;
            if (!remotePlayers.TryGetValue(slot, out peer) || peer == null) return false;
            if (!peer.hasPos || !peer.hasIdentity) return false;
            if (Time.unscaledTime - peer.lastPacketTime > CompanionPeerGoneSeconds) return false;
            if (peer.floor != (IsClient ? myFloor : hostFloorCounter)) return false;
            GameObject ghost;
            if (!ghosts.TryGetValue(slot, out ghost) || ghost == null) return false;
            Vector3 position = ghost.transform.position;
            root = new Vector2(position.x, position.y);
            return true;
        }

        // 每拍直接覆盖：位置=锚点+上报的相对位；旋转=上报的世界 z；FlipY/可见=上报位。
        // **不**本地推演轨道/跟随（悬浮枪的姿态全在 wire 上，本地推演只会与持有端分叉）。
        private void DriveCompanionHoverProxy(CompanionProxy proxy, Vector2 root, float dt)
        {
            if (proxy.go == null) return;
            Vector2 position = new Vector2(root.x + proxy.hoverRelX, root.y + proxy.hoverRelY);
            proxy.pos = position;
            proxy.go.transform.position = new Vector3(position.x, position.y, 0f);
            proxy.go.transform.rotation = Quaternion.Euler(0f, 0f, proxy.hoverAim);
            if (proxy.sprite != null)
            {
                if (proxy.sprite.FlipY != proxy.hoverFlipY) proxy.sprite.FlipY = proxy.hoverFlipY;
                if (proxy.sprite.renderer != null && proxy.sprite.renderer.enabled != proxy.visible)
                    proxy.sprite.renderer.enabled = proxy.visible;
                proxy.sprite.UpdateZDepth();
            }
        }

        // ═══════════════════════════════════════════════════════════════════
        // 接收端：重建表现副本
        // ═══════════════════════════════════════════════════════════════════
        // 变体标记的解析（**判据只有一处**）：`"i"` = 物品本体；`"p<N>"` = 第 N 个 processor；
        // `""` = 旧语义（由调用方走历史回退）。返回 false = **不认识这个创建点**。
        // 不认识就绝不能"挑一个非空的顶上"——那正是把一具真实可见的环绕体同步成另一个预制体的路径。
        private static bool TryParseCompanionVariant(string variant, out bool itemOwned, out int processorIndex)
        {
            itemOwned = false;
            processorIndex = -1;
            if (string.IsNullOrEmpty(variant)) return true;
            if (variant == CompanionVariantItem)
            {
                itemOwned = true;
                return true;
            }
            if (variant.Length < 2 || variant[0] != CompanionVariantProcessorPrefix[0]) return false;
            int value = 0;
            for (int i = 1; i < variant.Length; i++)
            {
                char c = variant[i];
                if (c < '0' || c > '9') return false;
                value = value * 10 + (c - '0');
                if (value > 4096) return false;
            }
            processorIndex = value;
            return true;
        }

        private static GameObject CompanionItemPrefab(PlayerOrbitalItem item, byte kind)
        {
            if (item == null) return null;
            // `UpgradeOrbitalPrefab`/`UpgradeOrbitalFollowerPrefab` 是 `GameObject`，
            // `OrbitalPrefab`/`OrbitalFollowerPrefab` 是组件（`decompiled/PlayerOrbitalItem.cs`）。
            if (kind == CompanionKindOrbitalUpgrade)
                return item.UpgradeOrbitalPrefab != null ? item.UpgradeOrbitalPrefab : item.UpgradeOrbitalFollowerPrefab;
            if (item.OrbitalPrefab != null) return item.OrbitalPrefab.gameObject;
            return item.OrbitalFollowerPrefab != null ? item.OrbitalFollowerPrefab.gameObject : null;
        }

        private bool TryResolveCompanionPrefab(byte kind, string guid, int itemId, string variant, out GameObject prefab)
        {
            prefab = null;
            // 身份 = kind + 物品 id + **创建点变体**。少了最后一段，同一件物品上两个 processor
            // 会共用同一个缓存槽，后到的那具环绕体直接被画成前一具的预制体。
            string identity = (kind == CompanionKindActor
                ? "actor:" + guid
                : "orbital:" + kind + ":" + itemId + ":" + variant);
            if (companionPrefabs.TryGetValue(identity, out prefab) && prefab != null) return true;
            if (kind == CompanionKindActor)
            {
                if (string.IsNullOrEmpty(guid)) return false;
                AIActor actor = null;
                try { actor = EnemyDatabase.GetOrLoadByGuid(guid); } catch (Exception) { }
                if (actor != null) prefab = actor.gameObject;
            }
            else
            {
                bool itemOwned;
                int processorIndex;
                if (!TryParseCompanionVariant(variant, out itemOwned, out processorIndex))
                {
                    // 非法变体：**不猜**。旧回退（"物品是 PlayerOrbitalItem 就用它的，否则挑第一个
                    // 非空的 processor"）在这里会静默换成一个不同的可见对象，比不可见更坏。
                    companionVariantRejected++;
                    LogCompanionVariantRejected(identity);
                    return false;
                }
                if (itemOwned)
                    // 语义是"本体"，就只有本体；物品不是 `PlayerOrbitalItem` ⇒ 无预制体。
                    // 这里**不回落**到 processor：那件物品同时挂着 processor 时正好就是错的那种。
                    prefab = CompanionItemPrefab(CompanionOrbitalTemplate(itemId) as PlayerOrbitalItem, kind);
                else if (variant.Length == 0)
                    prefab = CompanionLegacyTemplatePrefab(itemId, kind);
                else
                    // 精确槽位：只认持有端实际命中的那一个 `OrbitalSynergyProcessor`。
                    prefab = CompanionProcessorPrefab(CompanionOrbitalTemplate(itemId), processorIndex);
            }
            if (prefab == null)
            {
                // 只报一次：同一个身份反复查同一个数据库是纯浪费，而且会把日志刷满。
                if (companionPrefabMissing.Count < CompanionIdentityCapacity && companionPrefabMissing.Add(identity))
                {
                    companionPrefabUnresolved++;
                    LogBoth("COMPANION: identity unresolved " + identity
                        + " (no native prefab on this end; the entry stays invisible)");
                }
                return false;
            }
            if (companionPrefabs.Count >= CompanionIdentityCapacity) companionPrefabs.Clear();
            companionPrefabs[identity] = prefab;
            return true;
        }

        private void LogCompanionVariantRejected(string identity)
        {
            if (companionVariantLogged.Count >= CompanionIdentityCapacity) return;
            if (!companionVariantLogged.Add(identity)) return;
            LogBoth("COMPANION: unknown creator variant " + identity
                + " (refused instead of silently picking another prefab)");
        }

        private GameObject CompanionProcessorPrefab(PickupObject owner, int index)
        {
            if (owner == null) return null;
            try
            {
                owner.GetComponents(companionTemplateProcessors);
                return CompanionProcessorSlotPrefab(companionTemplateProcessors, index);
            }
            finally { companionTemplateProcessors.Clear(); }
        }

        private static GameObject CompanionProcessorSlotPrefab(List<OrbitalSynergyProcessor> processors, int index)
        {
            if (index >= 0)
            {
                // 精确槽位按 OrbitalSynergyProcessor.CreateOrbital 的顺序选取，不能借用其他槽。
                if (index >= processors.Count) return null;
                OrbitalSynergyProcessor exact = processors[index];
                if (exact == null) return null;
                if (exact.OrbitalPrefab != null) return exact.OrbitalPrefab.gameObject;
                return exact.OrbitalFollowerPrefab != null ? exact.OrbitalFollowerPrefab.gameObject : null;
            }
            // index < 0 = 旧语义回退（对端是旧发送端，只带了物品 id）。
            for (int i = 0; i < processors.Count; i++)
                if (processors[i] != null && processors[i].OrbitalPrefab != null)
                    return processors[i].OrbitalPrefab.gameObject;
            return null;
        }

        private void BuildCompanionProxy(CompanionProxy proxy, GameObject prefab)
        {
            GameObject go = null;
            // `spawningDummy`：本 mod 自己实例化出来的实体，不能在 `AIActor.OnEnable` 的钩子里被当成
            // 场上敌人（主机侧会把它注册进 enemyStates 并复制出去；客户端侧会把它的渲染器全部关掉、
            // 再挪到 500 单位之外）。这一位就是那个用途（`src/EtgMultiplayerMod.cs:1710,1836-1839`）。
            bool previousSpawningDummy = enemyReplicaAdmission.IsSpawningDummy;
            bool prefabWasActive = prefab != null && prefab.activeSelf;
            enemyReplicaAdmission.BeginDummySpawn();
            try
            {
                // #2007: instantiate inactive so AIActor.Awake -> AIShooter.Initialize cannot fire
                // before SpeculativeRigidbody initializes (which threw NRE on Super Space Turtle on every floor).
                if (prefabWasActive) prefab.SetActive(false);
                go = UnityEngine.Object.Instantiate(prefab);
            }
            finally
            {
                if (prefabWasActive) prefab.SetActive(true);
                enemyReplicaAdmission.EndDummySpawn(previousSpawningDummy);
            }
            if (go == null) return;
            go.name = "EtgmCompanion_" + proxy.slot + "_" + proxy.key;

            // 原生参数在**销毁之前**读：跟随参数来自预制体自己的 `CompanionFollowPlayerBehavior`
            // （`decompiled/CompanionFollowPlayerBehavior.cs:11-17`），环绕参数来自
            // `PlayerOrbital`（`decompiled/PlayerOrbital.cs:21-57`）—— Blue Guon 的"转速 2 倍、
            // 距离更远"就是这两个字段的预制体值，所以这里一律读值，不硬编码任何一种。
            ReadCompanionProxySettings(proxy, go);

            // 先同步禁用玩法与物理，再分两帧拆依赖。AIActor 依赖 SpeculativeRigidbody，
            // 同帧先 Destroy 刚体会被 Unity 拒绝（并非排到帧末后自动重试）。
            SpeculativeRigidbody[] bodies = go.GetComponentsInChildren<SpeculativeRigidbody>(true);
            for (int i = 0; i < bodies.Length; i++)
            {
                SpeculativeRigidbody body = bodies[i];
                body.CollideWithOthers = body.CollideWithTileMap = false;
                body.enabled = false;
                if (PhysicsEngine.HasInstance) PhysicsEngine.Instance.Deregister(body);
            }
            // #2007: strip AIShooter immediately while inactive so activating the visual proxy
            // cannot trigger AIActor.Awake -> AIShooter.Initialize -> SpeculativeRigidbody.UnitCenter NRE.
            AIShooter[] shooters = go.GetComponentsInChildren<AIShooter>(true);
            for (int i = 0; i < shooters.Length; i++)
            {
                if (shooters[i] != null) UnityEngine.Object.DestroyImmediate(shooters[i]);
            }
            MonoBehaviour[] behaviours = go.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour == null || behaviour is tk2dBaseSprite) continue;
                behaviour.enabled = false;
                if (behaviour is tk2dSpriteAnimator) continue;
                if (!(behaviour is SpeculativeRigidbody)) UnityEngine.Object.Destroy(behaviour);
            }
            if (bodies.Length > 0) StartCoroutine(RemoveCompanionBodiesAfterScripts(bodies));
            Collider[] colliders = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                colliders[i].enabled = false;
                UnityEngine.Object.Destroy(colliders[i]);
            }
            Collider2D[] colliders2D = go.GetComponentsInChildren<Collider2D>(true);
            for (int i = 0; i < colliders2D.Length; i++)
            {
                colliders2D[i].enabled = false;
                UnityEngine.Object.Destroy(colliders2D[i]);
            }
            Rigidbody[] rigidbodies = go.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < rigidbodies.Length; i++)
            {
                rigidbodies[i].detectCollisions = false;
                rigidbodies[i].isKinematic = true;
                UnityEngine.Object.Destroy(rigidbodies[i]);
            }
            Rigidbody2D[] rigidbodies2D = go.GetComponentsInChildren<Rigidbody2D>(true);
            for (int i = 0; i < rigidbodies2D.Length; i++)
            {
                rigidbodies2D[i].simulated = false;
                rigidbodies2D[i].isKinematic = true;
                UnityEngine.Object.Destroy(rigidbodies2D[i]);
            }

            tk2dBaseSprite sprite = go.GetComponent<tk2dBaseSprite>();
            if (sprite == null) sprite = go.GetComponentInChildren<tk2dBaseSprite>(true);
            tk2dSpriteAnimator animator = go.GetComponent<tk2dSpriteAnimator>();
            if (animator == null) animator = go.GetComponentInChildren<tk2dSpriteAnimator>(true);
            if (proxy.babyHeadSprite != null) sprite = proxy.babyHeadSprite;
            if (proxy.babyHeadAnimator != null) animator = proxy.babyHeadAnimator;
            // 动画器保留但禁用：它是本模块的 clip 库来源，**不能**让它自己跑 —— 原生帧上挂着
            // 动画事件（音效/VFX/行为），敌人副本也是同一个判据（`src/EtgMultiplayerMod.cs:1920-1924`）。
            if (animator != null) animator.enabled = false;

            proxy.go = go;
            proxy.sprite = sprite;
            proxy.clips = animator != null && animator.Library != null ? animator.Library.clips : null;
            proxy.clip = null;
            proxy.appliedFrame = -1;
            proxy.lastStateAt = Time.unscaledTime;
            proxy.framesApplied = 0;
            go.transform.position = new Vector3(proxy.pos.x, proxy.pos.y, 0f);
            if (prefabWasActive)
            {
                enemyReplicaAdmission.BeginDummySpawn();
                try { go.SetActive(true); }
                finally { enemyReplicaAdmission.EndDummySpawn(previousSpawningDummy); }
            }
            proxy.renderers = go.GetComponentsInChildren<Renderer>(true);
            SetCompanionProxyVisible(proxy, proxy.visible);
            companionSpawned++;
            companionLastEvent = "rebuild slot=" + proxy.slot + " key=" + proxy.key
                + " kind=" + CompanionKindName(proxy.kind) + " physics=disabled";
            LogCompanionProxy(proxy);
        }

        private static IEnumerator RemoveCompanionBodiesAfterScripts(SpeculativeRigidbody[] bodies)
        {
            yield return null;
            for (int i = 0; i < bodies.Length; i++)
                if (bodies[i] != null) UnityEngine.Object.Destroy(bodies[i]);
        }

        private void ReadCompanionProxySettings(CompanionProxy proxy, GameObject go)
        {
            BabyDragunController baby = go.GetComponent<BabyDragunController>();
            if (baby != null)
            {
                proxy.babyHeadSprite = baby.HeadAnimator != null ? baby.HeadAnimator.sprite : null;
                proxy.babyHeadAnimator = baby.HeadAnimator != null ? baby.HeadAnimator.spriteAnimator : null;
                if (baby.Segments != null)
                {
                    if (proxy.babySegments == null || proxy.babySegments.Length != baby.Segments.Count)
                        proxy.babySegments = new Transform[baby.Segments.Count];
                    baby.Segments.CopyTo(proxy.babySegments, 0);
                    if (proxy.babySegmentDistances == null || proxy.babySegmentDistances.Length != baby.Segments.Count)
                        proxy.babySegmentDistances = new float[baby.Segments.Count];
                    Vector2 prev = go.transform.position.XY();
                    for (int i = 0; i < proxy.babySegments.Length; i++)
                    {
                        Transform seg = proxy.babySegments[i];
                        if (seg == null)
                        {
                            proxy.babySegmentDistances[i] = 0f;
                            continue;
                        }
                        Vector2 cur = seg.position.XY();
                        float dist = Vector2.Distance(prev, cur);
                        proxy.babySegmentDistances[i] = dist > 0.05f ? dist : 0.35f;
                        prev = cur;
                    }
                }
                else
                {
                    proxy.babySegments = null;
                    proxy.babySegmentDistances = null;
                }
            }
            if (proxy.kind == CompanionKindActor)
            {
                CompanionController companion = go.GetComponent<CompanionController>();
                proxy.canBePet = companion != null && companion.CanBePet;
                if (proxy.canBePet && companion.specRigidbody != null)
                {
                    SpeculativeRigidbody body = companion.specRigidbody;
                    PixelCollider primary = body.PrimaryPixelCollider;
                    PixelCollider hitbox = body.HitboxPixelCollider;
                    if (primary != null)
                    {
                        primary.Regenerate(body.transform, body.UpdateCollidersOnRotation, body.UpdateCollidersOnScale);
                        proxy.petBodyOffset = primary.UnitCenter - (Vector2)go.transform.position;
                    }
                    if (hitbox != null)
                    {
                        hitbox.Regenerate(body.transform, body.UpdateCollidersOnRotation, body.UpdateCollidersOnScale);
                        proxy.petHitboxOffset = hitbox.UnitCenter - (Vector2)go.transform.position;
                    }
                    else if (primary != null)
                    {
                        proxy.petHitboxOffset = proxy.petBodyOffset;
                    }
                }
                return;
            }
            PlayerOrbital orbital = go.GetComponent<PlayerOrbital>();
            if (orbital != null)
            {
                if (orbital.shootProjectile != null && orbital.specRigidbody != null)
                {
                    SpeculativeRigidbody body = orbital.specRigidbody;
                    PixelCollider primary = body.PrimaryPixelCollider;
                    if (primary != null)
                    {
                        primary.Regenerate(body.transform,
                            body.UpdateCollidersOnRotation, body.UpdateCollidersOnScale);
                        proxy.orbitalCenterOffset = primary.UnitCenter - (Vector2)go.transform.position;
                    }
                }
                proxy.shouldRotate = orbital.shouldRotate;
                if (orbital.orbitDegreesPerSecond > 0f) proxy.orbitSpeed = orbital.orbitDegreesPerSecond;
                proxy.sineMotion = orbital.SpecialID == PlayerOrbital.SpecialOrbitalIdentifier.BABY_DRAGUN;
            }
        }

        private void SetCompanionProxyVisible(CompanionProxy proxy, bool visible)
        {
            proxy.visible = visible;
            if (proxy.go == null) return;
            SetCompanionRendererVisibility(proxy.renderers, visible);
            SetCompanionRendererVisibility(proxy.luteRenderers, visible);
        }

        private static void SetCompanionRendererVisibility(Renderer[] renderers, bool visible)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].enabled = visible;
        }

        private void DestroyCompanionProxy(Dictionary<uint, CompanionProxy> map, uint key, CompanionProxy proxy,
            string reason)
        {
            if (proxy == null) return;
            // 投身 Boss 后已显式移交 go。仍在等 BecomeEnemy 的原生体归代理管理。
            if (proxy.knifeMaterial != null) UnityEngine.Object.Destroy(proxy.knifeMaterial);
            proxy.knifeMaterial = null;
            if (proxy.go != null)
            {
                // Destroy is deferred. Exclude an ownerless orbital from the very next Boss poll.
                if (proxy.kind == CompanionsWire.KindClone || proxy.sineMotion || proxy.babyAnimations != null) proxy.go.SetActive(false);
                UnityEngine.Object.Destroy(proxy.go);
                companionDestroyed++;
            }
            proxy.go = null;
            proxy.renderers = null;
            proxy.luteRenderers = null;
            proxy.sprite = null;
            proxy.babyAnimations = null;
            proxy.babyHeadSprite = null;
            proxy.babyHeadAnimator = null;
            proxy.babySegments = null;
            proxy.babySegmentDistances = null;
            proxy.sineMotion = false;
            proxy.luteVfx = null;
            proxy.clips = null;
            proxy.clip = null;
            proxy.nextBuildAt = 0f;
            if (map != null) map.Remove(key);
            companionLastEvent = "destroy slot=" + proxy.slot + " key=" + key + " (" + reason + ")";
            LogCompanionProxy(proxy);
        }

        private void ClearCompanionProxies(string reason)
        {
            ClearCompanionPetting();
            companionCursors.Clear();
            companionLiveProcessors.Clear();
            companionTemplateProcessors.Clear();
            companionProcessorVariants.Clear();
            companionPrefabs.Clear();
            companionPrefabMissing.Clear();
            if (companionProxies.Count == 0) return;
            companionScratchSlots.Clear();
            foreach (KeyValuePair<int, Dictionary<uint, CompanionProxy>> entry in companionProxies)
                companionScratchSlots.Add(entry.Key);
            for (int s = 0; s < companionScratchSlots.Count; s++)
            {
                Dictionary<uint, CompanionProxy> map = companionProxies[companionScratchSlots[s]];
                companionScratchKeys.Clear();
                foreach (KeyValuePair<uint, CompanionProxy> pair in map) companionScratchKeys.Add(pair.Key);
                for (int i = 0; i < companionScratchKeys.Count; i++)
                {
                    CompanionProxy proxy;
                    if (map.TryGetValue(companionScratchKeys[i], out proxy))
                        DestroyCompanionProxy(map, companionScratchKeys[i], proxy, reason);
                }
            }
            companionProxies.Clear();
            companionProxiesLive = 0;
        }

        // ═══════════════════════════════════════════════════════════════════
        // 接收端：每帧驱动（源位置插值 / 朝向 / 逐帧贴图 / 深度）
        // ═══════════════════════════════════════════════════════════════════
        private void TickCompanionProxies(float dt)
        {
            companionProxiesLive = 0;
            if (companionProxies.Count == 0) return;
            companionScratchSlots.Clear();
            foreach (KeyValuePair<int, Dictionary<uint, CompanionProxy>> entry in companionProxies)
                companionScratchSlots.Add(entry.Key);
            for (int s = 0; s < companionScratchSlots.Count; s++)
            {
                int slot = companionScratchSlots[s];
                Dictionary<uint, CompanionProxy> map = companionProxies[slot];
                Vector2 center;
                bool anchored = TryCompanionAnchor(slot, out center);
                bool current = CompanionCursorCurrent(slot);
                companionScratchKeys.Clear();
                foreach (KeyValuePair<uint, CompanionProxy> pair in map)
                {
                    CompanionProxy proxy = pair.Value;
                    if (!current || Time.unscaledTime - proxy.lastStateAt > CompanionIdentityGraceSeconds)
                    {
                        companionScratchKeys.Add(pair.Key);
                        continue;
                    }
                    // kind=4：锚点=ghost 根位置，姿态直接覆盖；不参与下面的跟随/环绕驱动。
                    if (proxy.kind == CompanionKindHover)
                    {
                        if (Time.unscaledTime - proxy.lastStateAt > CompanionProxyGraceSeconds)
                        {
                            if (proxy.go != null)
                                DestroyCompanionProxy(null, pair.Key, proxy, "presentation suspended");
                            continue;
                        }
                        Vector2 hoverRoot;
                        if (!TryCompanionHoverAnchor(slot, out hoverRoot))
                        {
                            // 无 ghost：挂起表现并计数，不拿别的锚点猜。
                            if (proxy.go != null)
                                DestroyCompanionProxy(null, pair.Key, proxy, "presentation suspended");
                            companionHoverProxyAwaitingAnchor++;
                            continue;
                        }
                        DriveCompanionHoverProxy(proxy, hoverRoot, dt);
                        if (proxy.go != null) companionProxiesLive++;
                        continue;
                    }
                    if (!anchored || Time.unscaledTime - proxy.lastStateAt > CompanionProxyGraceSeconds)
                    {
                        // 暂时失去位置/状态只销毁表现，保留有界身份供后续精简包恢复。
                        if (proxy.go != null) DestroyCompanionProxy(null, pair.Key, proxy, "presentation suspended");
                        continue;
                    }
                    if (proxy.kind == CompanionsWire.KindClone)
                    {
                        DriveClone820(proxy);
                        if (proxy.go != null) companionProxiesLive++;
                        continue;
                    }
                    // Native motion while awaiting conversion; namespace, anchor and lease still apply.
                    if (proxy.babyAnimations != null) continue;
                    DriveCompanionProxy(proxy, center, dt);
                    if (proxy.go != null) companionProxiesLive++;
                }
                for (int i = 0; i < companionScratchKeys.Count; i++)
                {
                    uint key = companionScratchKeys[i];
                    CompanionProxy proxy;
                    if (map.TryGetValue(key, out proxy))
                        DestroyCompanionProxy(map, key, proxy,
                            anchored ? "owner stopped reporting" : "owner link gone");
                }
                if (map.Count == 0) companionProxies.Remove(slot);
            }
        }

        // 锚点 = 那名远端玩家**这一帧被画出来的位置**：优先 ghost（各端都有，`TickGhosts` 建的），
        // 否则用姿态通道的插值位置；再加生命体征通道里那具身体的 `hitboxOffset`，
        // 于是锚点与原生 `PlayerController.CenterPosition`（= `specRigidbody.HitBox.UnitCenter`，
        // `decompiled/GameActor.cs:148-161`）是同一个量。
        private bool TryCompanionAnchor(int slot, out Vector2 center)
        {
            center = Vector2.zero;
            Peer peer;
            if (!remotePlayers.TryGetValue(slot, out peer) || peer == null) return false;
            if (!peer.hasPos || !peer.hasIdentity) return false;
            if (Time.unscaledTime - peer.lastPacketTime > CompanionPeerGoneSeconds) return false;
            if (peer.floor != (IsClient ? myFloor : hostFloorCounter)) return false;
            Vector3 position = peer.netPos;
            GameObject ghost;
            if (ghosts.TryGetValue(slot, out ghost) && ghost != null) position = ghost.transform.position;
            Vector2 offset = new Vector2(0f, CompanionAnchorFallbackY);
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null && vitals.hitboxSize.sqrMagnitude > 0.01f)
                offset = vitals.hitboxOffset;
            center = new Vector2(position.x, position.y) + offset;
            return true;
        }

        private void DriveClone820(CompanionProxy proxy)
        {
            GameObject ghost;
            var body = ghosts.TryGetValue(proxy.slot, out ghost) ? BodySpriteFor(proxy.slot, ghost) : null;
            var atlas = body != null ? body.Collection : null;
            int id = proxy.wireClip | (proxy.wireFrame << 8);
            if (!proxy.visible || atlas == null || atlas.spriteDefinitions == null
                || id >= atlas.spriteDefinitions.Length || atlas.spriteDefinitions[id] == null)
            {
                if (proxy.go != null) proxy.go.SetActive(false);
                return;
            }
            try
            {
                bool creating = proxy.go == null;
                if (creating)
                {
                    proxy.go = new GameObject("EtgmShadowClone");
                    proxy.sprite = proxy.go.AddComponent<tk2dSprite>();
                    proxy.sprite.SetSprite(atlas, id);
                }
                var sprite = proxy.sprite;
                if (sprite.Collection != atlas || sprite.spriteId != id) sprite.SetSprite(atlas, id);
                proxy.go.transform.position = new Vector3(proxy.pos.x, proxy.pos.y, 0f);
                sprite.FlipX = proxy.flip;
                sprite.color = new Color(.25f, .25f, .25f, 1f);
                if (!proxy.go.activeSelf) proxy.go.SetActive(true);
                sprite.UpdateZDepth();
                if (creating) companionSpawned++;
            }
            catch (Exception) { DestroyCompanionProxy(null, proxy.key, proxy, "invalid clone"); proxy.visible = false; }
        }

        private void DriveCompanionProxy(CompanionProxy proxy, Vector2 center, float dt)
        {
            if (proxy.go == null) return;
            bool orbital = IsCompanionOrbital(proxy.kind);
            if (dt > 0f)
            {
                float positionX, positionY;
                PlayoutFrame state;
                bool extrapolated;
                if (proxy.positionHistory.Sample(Math.Min(proxy.positionClock.RenderTime(Time.unscaledTime),
                    proxy.latestPositionTime), out positionX, out positionY, out state, out extrapolated))
                    proxy.pos = new Vector2(positionX, positionY);
                if (orbital && !IsKnifeProxy(proxy) && proxy.shouldRotate)
                {
                    float targetPhase = CompanionsWire.AngleFromByte(proxy.wireAngle) - proxy.orbitSampleTime * proxy.orbitSpeed;
                    if (!proxy.orbitPhaseSet)
                    {
                        proxy.orbitPhase = targetPhase;
                        proxy.orbitPhaseSet = true;
                    }
                    else if (proxy.orbitSamplePending)
                        proxy.orbitPhase += CompanionsWire.ShortestAngleDelta(proxy.orbitPhase, targetPhase) * CompanionPhaseBlend;
                    proxy.orbitSamplePending = false;
                    proxy.go.transform.localRotation = Quaternion.Euler(0f, 0f,
                        proxy.orbitPhase + BraveTime.ScaledTimeSinceStartup * proxy.orbitSpeed);
                }
            }
            if (IsKnifeProxy(proxy))
            {
                tk2dBaseSprite blade = proxy.sprite;
                int id = proxy.wireClip | (proxy.wireFrame << 8);
                if (blade == null || blade.Collection == null || blade.Collection.spriteDefinitions == null
                    || id >= blade.Collection.spriteDefinitions.Length)
                {
                    DestroyCompanionProxy(null, proxy.key, proxy, "invalid knife sprite");
                    return;
                }
                if (blade.spriteId != id) blade.SetSprite(id);
                blade.FlipX = proxy.flip;
                blade.FlipY = proxy.variant[1] >= '2';
                proxy.go.transform.position = new Vector3(proxy.pos.x, proxy.pos.y, 0f);
                proxy.go.transform.rotation = Quaternion.Euler(0f, 0f, CompanionsWire.AngleFromByte(proxy.wireAngle));
                blade.UpdateZDepth();
                return;
            }
            AdvanceCompanionFrame(proxy, dt);
            ApplyCompanionFrame(proxy);
            proxy.go.transform.position = new Vector3(proxy.pos.x, proxy.pos.y, 0f);
            if (proxy.babySegments != null && proxy.babySegmentDistances != null)
            {
                Vector2 prev = proxy.pos;
                for (int i = 0; i < proxy.babySegments.Length; i++)
                {
                    Transform seg = proxy.babySegments[i];
                    if (seg == null) continue;
                    Vector2 cur = seg.position.XY();
                    Vector2 delta = cur - prev;
                    float dist = delta.magnitude;
                    float targetDist = proxy.babySegmentDistances[i];
                    if (dist > 0.0001f)
                        cur = prev + delta * (targetDist / dist);
                    else
                        cur = prev + new Vector2(-targetDist, 0f);
                    seg.position = new Vector3(cur.x, cur.y, seg.position.z);
                    prev = cur;
                }
            }
            if (proxy.sprite != null)
            {
                if (proxy.luteBuff && proxy.luteVfx == null)
                {
                    GameObject effect = (GameObject)ResourceCache.Acquire("Global VFX/VFX_Buff_Status");
                    proxy.luteVfx = SpawnManager.SpawnVFX(effect);
                    tk2dBaseSprite buffSprite = proxy.luteVfx.GetComponent<tk2dBaseSprite>();
                    if (!orbital)
                    {
                        Vector2 centerPosition = proxy.sprite.WorldCenter;
                        buffSprite.transform.position = new Vector3(centerPosition.x, centerPosition.y + 1.25f, 0f);
                    }
                    proxy.luteVfx.transform.parent = proxy.go.transform;
                    proxy.luteRenderers = proxy.luteVfx.GetComponentsInChildren<Renderer>(true);
                    if (!orbital)
                    {
                        buffSprite.HeightOffGround = 0.2f;
                    }
                    SetCompanionRendererVisibility(proxy.luteRenderers, proxy.visible);
                    if (!orbital)
                    {
                        proxy.sprite.AttachRenderer(buffSprite);
                    }
                }
                else if (!proxy.luteBuff && proxy.luteVfx != null)
                {
                    if (SpawnManager.HasInstance && SpawnManager.Instance != null && SpawnManager.PoolManager != null)
                    {
                        SpawnManager.PoolManager.Remove(proxy.luteVfx.transform);
                    }
                    UnityEngine.Object.Destroy(proxy.luteVfx);
                    proxy.luteVfx = null;
                    proxy.luteRenderers = null;
                }
                proxy.sprite.UpdateZDepth();
                if (orbital && proxy.luteVfx != null)
                {
                    Vector2 unitCenter = proxy.pos + proxy.orbitalCenterOffset;
                    proxy.luteVfx.transform.position = unitCenter.ToVector3ZisY().Quantize(CompanionOrbitQuantum)
                        + new Vector3(0f, 1f, 0f);
                    proxy.luteVfx.transform.rotation = Quaternion.identity;
                }
            }
        }

        // 两次上报之间按 clip 自己的 `fps`/`wrapMode` 本地推进，所以动画观感与上报频率无关；
        // 同一 clip 的相位由上报里的 frame 对齐。
        private void AdvanceCompanionFrame(CompanionProxy proxy, float dt)
        {
            if (!IsReplicaLoopSectionStartValid(proxy.clip)) return;
            int frames = proxy.clip.frames.Length;
            if (frames <= 1)
            {
                proxy.frame = 0;
                return;
            }
            float fps = proxy.clip.fps > 0f ? proxy.clip.fps : 12f;
            tk2dSpriteAnimationClip.WrapMode mode = proxy.clip.wrapMode;
            bool hold = mode == tk2dSpriteAnimationClip.WrapMode.Once
                || mode == tk2dSpriteAnimationClip.WrapMode.Single
                || mode == tk2dSpriteAnimationClip.WrapMode.RandomFrame;
            if (hold && proxy.frame >= frames - 1) return;
            proxy.frameClock += dt * fps;
            if (proxy.frameClock < 1f) return;
            int advance = (int)proxy.frameClock;
            proxy.frameClock -= advance;
            if (hold)
            {
                proxy.frame = Mathf.Min(proxy.frame + advance, frames - 1);
                return;
            }
            if (mode == tk2dSpriteAnimationClip.WrapMode.PingPong)
            {
                int span = Mathf.Max(1, frames - 1);
                int cycle = (proxy.pingPongPosition + advance) % (span * 2);
                proxy.pingPongPosition = cycle;
                proxy.frame = cycle <= span ? cycle : span * 2 - cycle;
                return;
            }
            if (mode == tk2dSpriteAnimationClip.WrapMode.LoopSection
                && proxy.frame + advance >= proxy.clip.loopStart)
            {
                proxy.frame = proxy.clip.loopStart
                    + (proxy.frame + advance - proxy.clip.loopStart) % (frames - proxy.clip.loopStart);
                return;
            }
            proxy.frame = (proxy.frame + advance) % frames;
        }

        // 两个帧号在同一个 clip 里的最小距离（环绕 clip 取环形距离，直线/pingpong 取绝对值）。
        private static int CompanionFrameDrift(tk2dSpriteAnimationClip clip, int a, int b)
        {
            int distance = Mathf.Abs(a - b);
            if (clip == null || clip.frames == null) return distance;
            int frames = clip.frames.Length;
            tk2dSpriteAnimationClip.WrapMode mode = clip.wrapMode;
            if (mode == tk2dSpriteAnimationClip.WrapMode.LoopSection)
            {
                if (a < clip.loopStart || b < clip.loopStart) return distance;
                frames -= clip.loopStart;
            }
            bool loops = mode != tk2dSpriteAnimationClip.WrapMode.Once
                && mode != tk2dSpriteAnimationClip.WrapMode.Single
                && mode != tk2dSpriteAnimationClip.WrapMode.PingPong
                && mode != tk2dSpriteAnimationClip.WrapMode.RandomFrame;
            if (loops && frames > 2 && frames - distance < distance) distance = frames - distance;
            return distance;
        }

        private void ApplyCompanionFrame(CompanionProxy proxy)
        {
            if (proxy.sprite == null || proxy.clip == null || proxy.clip.frames == null
                || proxy.clip.frames.Length == 0) return;
            int index = Mathf.Clamp(proxy.frame, 0, proxy.clip.frames.Length - 1);
            if (proxy.sprite.FlipX != proxy.flip) proxy.sprite.FlipX = proxy.flip;
            if (index == proxy.appliedFrame) return;
            tk2dSpriteAnimationFrame frame = proxy.clip.frames[index];
            if (frame == null) return;
            tk2dSpriteCollectionData collection = frame.spriteCollection != null
                ? frame.spriteCollection : proxy.sprite.Collection;
            if (collection == null || collection.spriteDefinitions == null) return;
            if (frame.spriteId < 0 || frame.spriteId >= collection.spriteDefinitions.Length) return;
            if (proxy.sprite.spriteId != frame.spriteId || proxy.sprite.Collection != collection)
                proxy.sprite.SetSprite(collection, frame.spriteId);
            proxy.appliedFrame = index;
            proxy.framesApplied++;
        }

        // ═══════════════════════════════════════════════════════════════════
        // 诊断（夹具抓取）：`COMPANION: key=… kind=… owner=… spawned=… ends=…`
        // ═══════════════════════════════════════════════════════════════════
        private void LogCompanionEntry(LocalCompanion entry, bool spawned)
        {
            LogBoth("COMPANION: key=" + entry.key + " kind=" + CompanionKindName(entry.kind)
                + " id=" + CompanionIdentity(entry) + " owner=" + CompanionOwnerSlot()
                + " spawned=" + (spawned ? 1 : 0) + " ends=" + companionRemovedKeys.Count
                + " local=" + companionLocalLive.Count + " clip=" + entry.clip + " frame=" + entry.frame
                + " angle=" + entry.angle + " block=0"
                + (entry.kind == CompanionKindHover
                    ? " hoverGun=" + entry.hoverTargetGunId + " hoverSprite=" + entry.hoverSpriteId
                        + " aim=" + entry.hoverAim.ToString("F1") + " rel=" + entry.hoverRelX.ToString("F2") + ","
                        + entry.hoverRelY.ToString("F2") + " hoverFlip=" + (entry.hoverFlipY ? 1 : 0)
                        + " creator=" + entry.hoverCreatorKind + ":" + entry.hoverCreatorIndex
                    : ""));
        }

        private void LogCompanionProxy(CompanionProxy proxy)
        {
            if (proxy == null) return;
            LogBoth("COMPANION: key=" + proxy.key + " kind=" + CompanionKindName(proxy.kind)
                + " id=" + (proxy.kind == CompanionKindHover
                    ? "hover:" + proxy.hoverGunId + ":" + proxy.hoverCreatorKind + ":" + proxy.hoverCreatorIndex
                    : (proxy.kind == CompanionKindOrbital ? "orbital" : "actor"))
                + " owner=" + proxy.slot + " spawned=" + (proxy.go != null ? 1 : 0)
                + " ends=" + companionDestroyed + " clip=" + proxy.wireClip + " frame=" + proxy.frame
                + " wireFrame=" + proxy.wireFrame + " angle=" + proxy.wireAngle
                + " clipName=" + (proxy.clip != null && !string.IsNullOrEmpty(proxy.clip.name)
                    ? proxy.clip.name : "none")
                + " physicsBodies=" + (proxy.go != null
                    ? proxy.go.GetComponentsInChildren<SpeculativeRigidbody>(true).Length : 0)
                + " colliders=" + (proxy.go != null ? proxy.go.GetComponentsInChildren<Collider>(true).Length : 0)
                + " pos=(" + proxy.pos.x.ToString("F2") + "," + proxy.pos.y.ToString("F2") + ")"
                + (proxy.kind == CompanionKindHover
                    ? " hoverSprite=" + proxy.hoverSpriteId + " aim=" + proxy.hoverAim.ToString("F1")
                        + " rel=" + proxy.hoverRelX.ToString("F2") + "," + proxy.hoverRelY.ToString("F2")
                        + " hoverFlip=" + (proxy.hoverFlipY ? 1 : 0)
                    : ""));
        }

        private void ReportCompanionDiagnostics(float dt, bool localReady)
        {
            if (!verboseLogs) return;
            companionsState.companionDiagnosticTimer -= dt;
            if (dt > 0f && companionsState.companionDiagnosticTimer > 0f) return;
            companionsState.companionDiagnosticTimer = CompanionDiagnosticInterval;
            if (companionLocalLive.Count == 0 && companionProxiesLive == 0
                && companionSpawned == companionDestroyed && companionPrefabUnresolved == 0
                && companionVariantRejected == 0 && companionVariantUnpublishable == 0
                && companionHovers.Count == 0 && companionHoverProxyCreated == 0) return;
            LogBoth("COMPANION: local=" + companionLocalLive.Count + " proxies=" + companionProxiesLive
                + " sent=" + companionStatesSent + "/" + companionEntriesSent + " received=" + companionStateReceived
                + " ends=" + companionEndsSent + "/" + companionEndsReceived + " relayed=" + companionRelayed
                + " spawned=" + companionSpawned + " destroyed=" + companionDestroyed
                + " blocked=0 skippedKind=" + companionSkippedKind + " skippedId=" + companionSkippedUnidentified
                + " sourceLess=" + companionSourceLessOwned
                + " variantRejected=" + companionVariantRejected
                + " unpublishable=" + companionVariantUnpublishable
                + " unresolved=" + companionPrefabUnresolved + " rejected=" + companionStateRejected
                + " pendingDef=" + companionDefinitionPending + " overflow=" + companionEntryOverflow
                + " hover=" + companionHovers.Count + "/" + companionHoverRegistered
                + " hoverProxies=" + companionHoverProxyCreated + " hoverFallback=" + companionHoverFallbackRegistered
                + " hoverAwaitAnchor=" + companionHoverProxyAwaitingAnchor
                + " hoverMissing=" + companionHoverResourceMissing
                + " ready=" + (localReady ? 1 : 0) + " floor=" + companionFloor + " last=" + companionLastEvent);
        }

        private int CompanionOwnerSlot()
        {
            return IsClient ? mySlot : 0;
        }

        private static string CompanionKindName(byte kind)
        {
            if (kind == CompanionsWire.KindClone) return "clone";
            if (kind == CompanionKindHover) return "hover";
            return kind == CompanionKindOrbital ? "orbital" : "actor";
        }

        private static string CompanionIdentity(LocalCompanion entry)
        {
            if (entry.kind == CompanionKindHover) return "gun:" + entry.hoverTargetGunId;
            return entry.kind == CompanionKindOrbital ? entry.itemId.ToString() : entry.guid;
        }

        private static string ReadAscii(byte[] data, int offset, int length, string previous)
        {
            if (length <= 0 || offset < 0 || offset + length > data.Length) return "";
            if (previous.Length == length)
            {
                int index = 0;
                while (index < length && previous[index] == data[offset + index]) index++;
                if (index == length) return previous;
            }
            char[] characters = new char[length];
            for (int i = 0; i < length; i++) characters[i] = (char)data[offset + i];
            return new string(characters);
        }
    }
}
