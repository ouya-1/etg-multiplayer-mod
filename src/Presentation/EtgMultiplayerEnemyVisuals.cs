using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // 用户实机（2026-09-20）：「打 BOSS Trigger Twins 时，非主机那边会看到 6 把不知道从哪来的
        // 武器，角色靠近会受到碰撞伤害扣血」。两条链的根因、证据与处置都在这里。
        //
        // 甲、视觉栈。那 6 件 = 两具 Boss 的「枪 + 枪描边 + 手」三件套 × 2（实测
        //   `runId=20260920-210821-020/B/bosscase-twins-visual-combat.tsv`：每具 3 个 weapon 节点）。
        //
        //   权威端的真相：枪/手/描边归 `AIShooter` 的两个 `OverridableBool` 管
        //   （`decompiled/AIShooter.cs:355-378/381-404`），而它的语义是
        //   **「只要存在任一 override，就取反 BaseValue」**（`decompiled/OverridableBool.cs:17`：
        //   `Value => (m_overrides.Count <= 0) ? BaseValue : (!BaseValue)`）。于是
        //   「身体 renderer 在画」与「枪 renderer 在画」是**两个独立的位**：原生自己就会造出
        //   「身体在画、枪被按着」的窗口 —— `AIActor.ToggleRenderers(true)` 会在末尾专门重贴一次
        //   枪/手（`decompiled/AIActor.cs:2106-2111`），正是为了把那些 override 重新盖回去。
        //   `ApplyEnemyVisibility`（Mod.cs）只镜像**身体**那一个 renderer，所以这些窗口在客户端
        //   原来统统不生效 ——「身体在、枪还挂着」。副本的 `AIShooter`/`PlayerHandController` 都被
        //   冻结（`LateUpdate` 不跑 ⇒ `UpdateGunRenderers`/`ForceRenderersOff` 对副本无效），
        //   所以这里**直接驱动 renderer**，与 `EtgMultiplayerSpectres.cs` 是同一手法。
        //
        //   「何时藏枪」全部取自**已经在线上**的权威端信号，零升版（Revision 保持 64、不加消息）：
        //     * `state.visible` —— 权威端 body renderer 是否开着。原生整套一起关掉时
        //       （`AIActor.ToggleRenderers(false)` 遍历全部子 renderer：`:2077-2105`）这一位就是
        //       「整套一起关」的精确信号。
        //     * 复制过来的当前 clip —— 原生有几处用**动画**当窗口，clip 名从副本**自己的**组件字段
        //       读（权威端与副本同一份 prefab ⇒ 精确，不是猜的）：BroController 的 `enrageAnim`
        //       （`decompiled/BroController.cs:133-134/163`：PressUntilFinished(enrageAnim) 期间按着枪）、
        //       BulletBroRepositionBehavior 的 `primeAnim/chargeAnim/hitAnim`
        //       （`decompiled/BulletBroRepositionBehavior.cs:216-241`）、SpawnReinforcementsBehavior 的
        //       `DirectionalAnimation`（`:135-141/241-247`）、以及双子的 `"intro"`。
        //     * 开场窗口 —— 只对**开场会藏枪**的实体生效（`GenericIntroDoer.HideGunAndHand`）：
        //       两类权威端信号取并集 —— ① `EtgMultiplayerBosses.cs` 已经在复制"开场序列是否在跑"
        //       （`BossFrame.flags` bit0，源自 `GenericIntroDoer.m_isRunning`：`:637` 置位、`:875` 清位，
        //       与它自己那对 `ToggleGunAndHandRenderers`（`:598`/`:804`）**同帧对齐**），带 3 秒新鲜度
        //       窗口；② `state.hittable` 兜底。
        //       为什么不像 `state.visible` 那样把 `state.hittable` 直接当通用条件：`hittable` 是
        //       `body.enabled && CollideWithOthers && !IsGone` 的合成位，有一批窗口**并不**藏枪
        //       （`ResourcefulRatChamberBehavior.cs:53`、`GripMasterController.cs:53-54`、
        //       `MirrorImageBehavior.cs:96-97`、`AnimationColliderTrigger.cs:35-39` 的 `collider_off` 帧、
        //       `AIActor.ConfigureOnPlacement` 的远处未进场 Boss），通用化会误关可见的枪。
        //
        //   == 本轮（`runId=20260920-210821-020` 的四端读数）定出的**双子专有**缺口 ==
        //   那一跑的实际读数：主机 `combat` 姿 0 个 weapon 节点、三个非主机各 6 个；接触伤害行为判据
        //   绿（`hpDelta=0 armorDelta=0` / 555 touching frames），结构判据红
        //   （`onCollisionAIActorSubscribers=1` × 2）。两条结论都要以"权威端此刻究竟是什么状态"为准：
        //     (1) 双子这对兄弟里，开场那套藏枪**只有一个执行者**：`BulletBrosIntroDoer`
        //         只挂在 Smiley 一具上，而它一处代码同时驱动**两具**的枪/手
        //         （`decompiled/BulletBrosIntroDoer.cs:150-151`；两具的 `OnBossCard`/`EndIntro`
        //         也是成对调 `:97-98`/`109/119`）。Shades 那具既没有这个 doer，也没有
        //         `GenericIntroDoer`：实测那一跑的资产清单
        //         （`DEATH-BOSS asset role=A name=BulletBrosSmiley ... intro=1` /
        //          `name=BulletBrosShades ... bossBar=3 intro=0`，`intro` 就是
        //         `GetComponentInChildren<GenericIntroDoer>(true) != null`，
        //         `tests/FourPlayerLifecycleScenario.cs:3711`）⇒ `EtgMultiplayerBosses.cs:87-89` 对
        //         Shades 读到 `intro == null` ⇒ `running` 恒为 false ⇒ **`BossFrame.flags` bit0 对
        //         Shades 永远不可用**（它自己的 `HasHealthBar` 是过的：`bossBar=3` 是 `CombinedBar`，
        //         `HealthHaver.cs:24-33/304` 只排除 None/SecretBar/SubbossBar —— 所以那具**会**收到
        //         BossFrame，只是里面没有任何"开场在跑"的信息）。
        //         对**两具**副本唯一精确、又确实在线的信号是它们自己的 clip：`DoIntro` 里两具都
        //         `PlayUntilFinished("intro")`（`:142/145`），而按着枪/手那段循环的条件就是这段 clip
        //         还在播（`:148-155` 的 `while (m_smiley.IsPlaying("intro"))`），播完立刻恢复
        //         （`:158-163`）⇒「clip == intro」与「枪/手被按着」是同一段时间。而 clip 下标是
        //         `MsgEnemySnap` 现成的一位（`BroadcastEnemySnapshotChunk` 读权威端 body animator 的
        //         `CurrentClip`），零升版。
        //         反过来，那两个代理位（`hittable` / bit0）对双子**偏宽**：`BulletBrosIntroDoer` 在
        //         `:159-163` 就把枪恢复，而 `CollideWithOthers`（`:110-111/120-121` 与
        //         `GenericIntroDoer.cs:823`）与 `m_isRunning`（`:875`）要到**开场序列收尾**才翻回来，
        //         中间还隔着 DoIntro 末尾的一秒等待 + BossCard + CameraOutro ⇒ 用代理位会把枪多按
        //         两三秒（双子开场结束后光着手站一会儿，是可见的退化）。
        //         故：双子（以两具共有的 `BroController` 认亲，`BroController.cs:73-75`）走 clip，
        //         代理位只留给 `HideGunAndHand` 那一类。
        //         已知的**残余风险**（本批无法用离线证据排除）：如果双子 prefab 把
        //         `GenericIntroDoer.InvisibleBeforeIntroAnim` 设成 true，那么 `PreIntroAnim` 阶段会先
        //         `ToggleRenderers(true)`（`decompiled/GenericIntroDoer.cs:316-318`）把身体点亮、而枪仍被
        //         按着，直到 `DoIntro` 播到 "intro"（中间约一秒）—— 这一段 body=1 而 clip 不是 "intro"，
        //         客户端会照常画枪（只有 Smiley 那具挂 `GenericIntroDoer`，所以只可能是它的三件）。
        //         `replica visuals` 的 `last=` + 双子那两行 `replica weapon stack` 就是为了一眼看出这件事
        //         （`bros=1 ... clipHold=0 stack=on clip=<不是 intro>` 对上一个权威端没枪的画面）。
        //     (2) 那一跑主机 `combat` 姿为什么 0 个 weapon 节点：夹具用**非空** reason 摆姿势
        //         （`BossCaseApplyPose` → `ToggleGunAndHandRenderers(true, "etgm-bosscase-combat")`），
        //         而 `SetOverride(key, value!=BaseValue)` 才是"登记 override"，值等于 BaseValue 时只是
        //         `RemoveOverride(key)`（`decompiled/OverridableBool.cs:85-97`）⇒ 它的请求**盖不过**双子开场
        //         留下的 `"BulletBrosIntroDoer"` override（那份 override 由 `BulletBrosIntroDoer.Update`
        //         一次性登记，本跑里开场没被触发、又没人清它）。夹具自己的 `changed=0` 就是这件事的凭据
        //         （`bosscase-twins-pose.tsv`：combatWeapons=0 hiddenWeapons=0）——**这不是产品侧信号能
        //         看见的状态**（body=1、hittable=1、clip 也不是 intro），产品侧无从镜像。修夹具的办法见交付
        //         说明（用空 reason 的原生重载：`BaseValue = !value` + `ClearOverrides()`）。
        //
        //   == 本轮追加（用户实机 2026-09-20 晚：「非主机 BOSS 是先生成的武器，然后生成的本体」）==
        //   实测（三个非主机端都一样的 `dummy[N] tree` 创建转储，逐字抄自
        //   `runId=20260920-222428-700` 的 B/C/D）：
        //     `dummy[3] tree …: EtgmEnemy_3<-root[sprite=363,rendered=False] GunAttachPoint<-EtgmEnemy_3
        //      Magnum<-GunAttachPoint[sprite=35,rendered=True][gun=38] … BraveOutlineSprite<-Magnum[sprite=35,rendered=True]
        //      BulletManHand(Clone)<-EtgmEnemy_3[sprite=0,rendered=True]`
        //   ⇒ 副本**创建那一刻**：body renderer 是关的（boss prefab 的 `invisibleUntilAwaken` 让
        //   `AIActor.OnEnable` 跑了 `ToggleRenderers(false)`，`decompiled/AIActor.cs:2052-2069`），
        //   而枪/枪描边/手的 renderer 全是开的（prefab 默认）——「武器先亮、本体还没亮」就是这一条。
        //   它与 `EnemyState.visible` 的构造默认值 `true`（Mod.cs:503）合起来，让本判据在副本拿到
        //   第一份权威姿态之前就采信了一个并不存在的"身体在画"。两处修法：
        //     (1) **顺序**：武器栈只在权威姿态落地后才允许显示（`posed`，见 `TickReplicaStackBody`）。
        //         `st.sampleSeq` 由 spawn 时那条 pending pose（Mod.cs:1971）或第一帧快照（Mod.cs:2847）
        //         写入；每一端于是都是"body 位先在 `TickEnemyGhosts` 施加 → 武器栈在同一帧的
        //         `TickCombat` 跟着同一个位走"，不再有"武器先亮"的窗口（`posed=0 pre=1` 那一行是它的凭据）。
        //     (2) **手描边**：同一行转储里 `BraveOutlineSprite` 只挂在枪下面，手下面没有 —— 原生是在
        //         **手自己的 `Start`** 里建（`decompiled/PlayerHandController.cs:31-38`），副本的 Start
        //         永不执行 ⇒ 同一端"枪有描边、手没有"的不对称，也是 twins 层级判据唯一的红点
        //         （`TWINS-VISUAL-GAP … node=/BulletBroHand(Clone)/BraveOutlineSprite`）。按原生同一组
        //         参数补建，见 `BuildReplicaHands`。
        //
        //   == 为什么上一版这个补建"编译部署都成功、运行却零效果"（本轮实测定出的真根因）==
        //   旧写法用**返回数组的长度**当"有没有描边"的判据：`if (GetOutlineSprites(...).Length == 0)
        //   AddOutlineToSprite(...)`。而 `SpriteOutlineManager.GetOutlineSprites` 在**没有描边**时
        //   返回的**不是空数组**——它无条件 `return array;`，而 `array` 是 `new T[4]`、没用到的位置
        //   全是 null（`decompiled/SpriteOutlineManager.cs:104-124`；只有 `Find("BraveOutlineSprite")`
        //   命中才提前 `return new T[1]`）⇒ 那个条件**永远为假**，`AddOutlineToSprite` 一次都没被调到；
        //   又因为整段包在 `try/catch` 里，连异常都不会有 ⇒ 没有任何现象。
        //   证据（`runId=20260920-230951-033`，md5 `fd61eb94…`，即含上一版代码的构建）：
        //   客户端 `B/bosscase-twins-visual-{combat,hidden}.tsv` 里两具都没有
        //   `/BulletBroHand(Clone)/BraveOutlineSprite` 这个节点，而主机 `A/…` 两姿都有；同期
        //   `B/player.log` 里 `replica weapon stack` 的 `posed=1 pre=1`（顺序判据生效 ✓）、
        //   窗口行 `applied=57 hid=53 showed=4 touch=calls:114/detached:57` 说明这套 tick 每一拍都在跑。
        //   ⇒ 判"有没有"必须用**原生自己的存在判据** `SpriteOutlineManager.HasOutline`
        //   （`decompiled/SpriteOutlineManager.cs:38-47`，`AddOutlineToSprite` 内部判的也是它），
        //   而不是任何返回数组的长度。`handOutlines=`（窗口行）与 `replica hand outline …`（创建行）
        //   就是为这件事留下的判据。
        //
        //   代价（本批仍未覆盖）：非 Boss 敌人**战斗中**藏枪的那些窗口（`MeduziUnderwaterBehavior`、
        //   `AttackMoveBehavior`、`MineFlayerShellGameBehavior`、`AshManEngageDoer`、`PotFairyEngageDoer`、
        //   `AIActor` 的 Pitfall/Reinforce 等）仍然没补 —— 它们要么补一个"权威端枪是否在画"的线上位、
        //   要么逐个按 clip 建表，都不属于这一批。
        //
        //   == 戊、剪影类（`kind=other` 的黑物件）：用户 2026-09-21 实机「四个画面里三个有黑色武器
        //      影子、左上角没有」==
        //   同一间双子房（截图里房间名就是 `铅王的城堡主楼 / 膛室1`，与 `bosscase` 的
        //   `BulletBrosRoom01` 同一处），四端逐节点读数（`runId=20260920-232705-646`：
        //   `{A,B,C,D}/bosscase-twins-visual-{live,combat,hidden}.tsv`）里**唯一**跨端不一致的东西
        //   全部落在 `kind=other`：
        //     * `pose=live`：`/intro shadow dummy` —— A(主机)=0，B/C/D=1；
        //     * `pose=hidden`：`/shadow` —— A=0，B/C/D=1；`/intro shadow dummy` 同样 A=0、B/C/D=1；
        //     * 两个姿势：`/BraveOutlineSprite`（**身体**描边）—— A 有这个节点（live/combat rendered=1、
        //       hidden 0），B/C/D **连节点都没有**。
        //   两句都是"黑"的：`/shadow` 是 `GameActor.ShadowObject` 那块黑贴片影子；`/intro shadow dummy`
        //   是 `BulletBrosIntroDoer.shadowDummy` —— 双子开场那具**黑剪影（含枪形）**，正是用户说的
        //   "黑色武器影子"。三端有、主机没有的那一个就是这个假人：它 prefab 里默认开着，而原生只在
        //   `"intro"` clip 期间点亮、播完立刻关（`decompiled/BulletBrosIntroDoer.cs:142/147` → `:156`，
        //   `EndIntro` 的 `:124` 再关一次）；副本的 doer 被冻结 ⇒ 那句"关掉"永不执行 ⇒ 永久留着黑剪影。
        //   处置：`ApplyReplicaSilhouette`（影子按"本体可见 && 不在开场剪影窗口"，有权威 BossFrame 时
        //   以 `flags` bit6 真值为准；假人按"正处在开场剪影窗口"）。判据与诊断见 `replica silhouette`
        //   行与窗口行的 `silhouettes=/shadowOn=/dummyOn=`。
        //   **不在本轮内**（都需要新的线上位或夹具口径，见交付说明）：
        //     * `/shadow` 在产品的 boss-frame 路径里本来就该被带动（`EtgMultiplayerBosses.cs:126` 采
        //       bit6、`:310-318` 应用），但那段应用被写在 `DrawBossIntroActors` 里，而它开头就是
        //       `if ((frame.flags & 9) != 9) return;` —— bit3 是 **GatlingGull 专属**（`:97`），双子这类
        //       普通 Boss 恒 0 ⇒ 那段代码对它们**从不执行** ⇒ 影子只能靠本文件的派生位兜。
        //     * `/BraveOutlineSprite`（身体描边）由 `AIActor.Start` 里 `SetOutlines(true)` 建
        //       （`decompiled/AIActor.cs:1025-1031`，`procedurallyOutlined` 默认 true），副本的 `Start`
        //       永不执行 ⇒ 非主机端没有这层描边（是"少"，不是"多"）。本轮**故意不建**：Boss 的那份可见性
        //       有 bit2 路径可跟（`EtgMultiplayerBosses.cs:232-233`，`ToggleOutlineRenderers` 只能开关
        //       **已存在**的描边），但普通敌人没有任何线上描边位 ⇒ 建出来会在原生"关描边"的动画帧
        //       （`AIActor.cs:2168-2177` 的 `frame.eventOutline`）上与主机不一致，反而多出黑轮廓。
        //
        //   == 己、bit3/bit4：权威端"枪/手在画"（第 20 轮，用户报的"幻影方向反了"）==
        //   实机读数（`runId=20260921-055219-776`）：combat 姿 **主机只画了 8 个 weapon 节点里的 4 个**
        //   （key=18 Shades 的枪/枪描边/手/手描边全 rendered=0），三个非主机端 8/8 ⇒ 4 条
        //   `TWINS-PHANTOM`。**不是回归**：同源码 md5 `e4eaea10` 的 18 跑里 `combatWeapons=8` 有 15 跑
        //   （紧随其后、同 dll 的 `055420-160` 就是 8），而且 `pose=live`（夹具摆姿势**之前**）主机就已经
        //   是 key18 全 0 ⇒ 权威自己的状态。
        //   机制（三处行号）：
        //     * 状态载体：`AIShooter.m_hideGunRenderers/m_hideHandRenderers`
        //       （`decompiled/AIShooter.cs:79/81`，`OverridableBool`，`BaseValue=false`），
        //       语义在 `decompiled/OverridableBool.cs:15`：`Value => overrides.Count<=0 ? BaseValue : !BaseValue`，
        //       生效点 `AIShooter.UpdateGunRenderers/UpdateHandRenderers`（`:371-379`/`:395-403`）。
        //     * 登记（且有 bug 味的那个）：双子换位攻击 `decompiled/BulletBroRepositionBehavior.cs`
        //       在 `Priming`/`Charging` **每帧** `ToggleGunAndHandRenderers(false,"BulletBroRepositionBehavior")`
        //       （`:226-228`/`:237-239`），而**恢复**只写在该行为 `StartContinuousUpdate` 的 `Idle` 分支
        //       （`:218-220`）；`EndContinuousUpdate`（`:193-199`）只把 State 置回 Idle、不恢复
        //       ⇒ **override 活过了它自己的动画**，直到该行为下次重新开始；这段时间 body animator 已经
        //       回到 `idle` ⇒ **线上复制的 clip 完全表达不了它**（实测：客户端那一刻是
        //       `stack=on body=1 clipHold=0 clip=idle`，而权威端着 4 个 rendered=0）。
        //     * 夹具自己的读数印证：`A/result.log:64` 里 `18: gun[base=0 value=1 overrides=?]`
        //       （hide 生效）、`19: … value=0 overrides=none`；夹具那次"硬清"之后到 `:72` 又变回
        //       `value=1 overrides=?` ⇒ 行为在 settle 窗口内重新登记（一次性清除赢不了）。
        //   处置（**零升版**：位 3-4 是敌人姿态 flags 字节里的空位，旧发送端永不置位 ⇒ 缺位回落）：
        //     * 写方 `Mod.cs` 的敌人姿态快照（`pkt[off+6]`）：bit3 = 权威端**枪没在画**、bit4 = **手没在画**
        //       ——**负向**位。极性是刻意的：正向"在画"位没法与旧发送端的沉默区分 ⇒ 真正的隐藏会表达不出来；
        //       负向位下"置位"本身就是新信息，而"缺位"（旧端）与"在画"同值 ⇒ 读方一律回落到原有 clip 规则。
        //       采样走 `SampleAuthorityWeaponRenderBits`（本文件），采的是**实际 renderer**，与
        //       `UpdateGunRenderers/UpdateHandRenderers` 写的对象同一个 ⇒ 连上面那条"override 活过头"也带上。
        //     * 读方 `Mod.cs`：`EnemySnapDefinedFlags`（读方掩码从 `~7` 放宽到 `~31`，**仍拒绝真正未定义的位**
        //       并单列具名计数 `unf`），`EnemyState.gunHidden/handHidden`。
        //     * 消费方（本文件的 `TickReplicaStackBody`/`ApplyReplicaWeaponStack`）：枪/手**分开**驱动
        //       （`gunVisible = visible && !st.gunHidden`、`handVisible = visible && !st.handHidden`），
        //       变更门同时比这两颗位（否则"clip 没变、权威却把枪关了"会被跳过）；缺位时两颗都是 false
        //       ⇒ 与改动前逐字相同。诊断在 `replica weapon stack` 行的 `gun=/hand=/abits=` 与窗口行
        //       的 `|gun=|hand=`。
        //     * 未走这条线的：SPAWN 时那条 pending pose（`EtgMultiplayerWorld.cs:298-311` 的
        //       `PendingEnemyPose`）**故意**不带这两颗位 —— 缺省 false 就是改动前的行为，副本头几帧仍按
        //       clip 规则，之后由活体快照接手（不为此改 `World.cs`）。
        //
        //   == 庚、帧内"最后写入者"：描边子节点（第 21 轮，bit3/bit4 生效后剩下的 2 条 divergence）==
        //   实测（`runId=20260921-062330-364`）：`TWINS-VISUAL-FAIL 2 divergence(s)`，combat 姿
        //   A `weapon=11110000` vs B/C/D `weapon=11110101` —— 逐节点看，差的正好是 key=18 的
        //   `/GunAttachPoint/Bro Revolver Red/BraveOutlineSprite` 与 `/BulletBroHand(Clone)/BraveOutlineSprite`
        //   （**枪/手本体已经四端一致**，hidden 姿四端全 0、`:unf0` 四端）。
        //   成因是**同一帧里两套写入者的顺序**（信息层面什么都不缺）：
        //     * 武器栈在 `TickCombat` 里（`src/EtgMultiplayerMod.cs:1188` 附近 → `EtgMultiplayerCombat.cs` 末尾）；
        //     * `TickBossSync` 排在它**之后**（`src/EtgMultiplayerMod.cs:1269`），其 bit2（"权威端身体在画"）
        //       分支对 `actor.sprite` 调 `SpriteOutlineManager.ToggleOutlineRenderers(actor.sprite, true)`
        //       （`src/EtgMultiplayerBosses.cs:233`）；`actor.sprite` 就是 actor 根节点，而
        //       `ToggleOutlineRenderers` 走 `GetComponentsInChildren<tk2dBaseSprite>`（`decompiled/SpriteOutlineManager.cs:355-365`）
        //       ⇒ **整棵子树**里所有 `IsOutlineSprite` 被点亮，包括枪/手的描边子节点；
        //       `Gun.ToggleRenderers`（`decompiled/Gun.cs:1780-1785`）与 `PlayerHandController` 的 renderer
        //       不属于 `IsOutlineSprite`，所以本体那一半没被覆盖 —— 这正是"只差两条描边"的形状。
        //   处置（第 21 轮先落兜底、第 22 轮再从源头收窄；**不新增位、也不把描边排除出门禁**）：
        //     1) **源头收窄**（第 22 轮，`src/EtgMultiplayerBosses.cs:232-253`）：那条"身体描边跟身体一起
        //        开关"的调用不再传 actor 根节点，而是只开关身体自己那个直系子节点
        //        （`Find("BraveOutlineSprite")` —— 与原生建它/找它的名字一致，
        //        `decompiled/SpriteOutlineManager.cs:143-152` / `:104-108`；判定条件仍是原生的
        //        `IsOutlineSprite`，写入值仍是同一个 `bodyDrawn`）⇒ 是原语句的**严格子集**：
        //        身体描边行为逐字不变，枪/手的描边不再被顺带点亮（顺带去掉了每帧每 Boss 一次
        //        `GetComponentsInChildren` 的数组分配）。该分支只在客户端跑
        //        （`src/EtgMultiplayerBosses.cs:211-216`：`if (!IsClient) { …broadcast…; return; }`），
        //        而客户端的副本**根本没有** `/BraveOutlineSprite` 节点（`AIActor.Start` 的
        //        `SetOutlines(true)` 在冻结副本上不执行，见文件头 戊）⇒ 收窄前后对"身体描边"的可观察
        //        效果都是 nil，对武器描边则是"不再互相抢"。
        //     2) **兜底仍在**（第 21 轮的 `TickReplicaRenderReassert`，`Mod.cs:1270-1274` 的调用点 =
        //        顺序契约："镜像必须是这些 renderer 的最后一个写入者"）：只对"当前处于隐藏态"的副本做
        //        **读-比-写**（不漂移零写入零分配；全可见时整轮两次 bool 判断）。收窄之后它预期**不再**
        //        触发 ⇒ 窗口行 `reasserted=0` 就是"不再互抢"的证人；若哪天又冒出新的写入者，它会立刻
        //        变成非 0 并把差值贴回去（这就是它作为常驻不变式而非一次性补丁的意义）。
        //   给 `EtgMultiplayerBosses.cs` 的进一步说明已在收窄处就地注释；`EtgMultiplayerOutlines.cs:180`
        //   那条**故意**保留了子树语义（它要的是"像原生隐藏玩家那样连挂件描边一起关"，目标也是玩家身体，
        //   与本次收窄的对象不同），未动。
        //   两道防线（保留项，别删）：**源头收窄**（上面 1）+ **兜底不变式**（上面 2）。兜底正常时静默
        //   （`reasserted=0`），一旦有新的写入者出现它会立刻非 0 并贴回去 —— 所以"收窄是否真的生效"可以
        //   用"把 `:233` 改回宽版 ⇒ `reasserted` 立刻 >0"来自证（自证手段，已记台账）。
        //   **回退路径（一行，保留项①）**：`src/EtgMultiplayerBosses.cs:232-253` 换回
        //     `actor.sprite.renderer.enabled = (frame.flags & 4) != 0;`
        //     `SpriteOutlineManager.ToggleOutlineRenderers(actor.sprite, (frame.flags & 4) != 0);`
        //   **触发条件**：出现"**副本侧身体描边**"的回归 —— 即某跑里 `B/C/D` 的 `bosscase-twins-visual-*.tsv`
        //   **出现了** `/BraveOutlineSprite` 节点（说明有人给副本补建了身体描边，例如戊节那条缺口被补），
        //   而它**不再跟随**位 2（不随 combat/hidden 姿切换 rendered）。此时宽版是保守选择（它覆盖整棵子树，
        //   任何身体描边节点都会被一起开关）；回退后第 21 轮的兜底仍在，武器描边不会被长期点着，只会每帧
        //   多一次"擦回"，`reasserted` 转为 >0（这也是回退发生的可读凭据）。
        //   反向也成立：若哪跑 `reasserted` 恒 0 且 `TWINS-VISUAL-FAIL` 0、两具描边节点四端逐字相同
        //   ⇒ 收窄生效、兜底静默 ✓（第 22 轮的验收口径）。
        //
        // 乙、接触伤害。`AIActor.Awake → InitializeCallbacks`（`decompiled/AIActor.cs:929`、绑定在
        //   `:2115-2133`）把 `specRigidbody.OnCollision += OnCollision` 绑死；组件 `enabled = false`
        //   **不会**解绑 C# 委托，而副本的 SRB 被每拍重新打开（`ConfigureEnemyHitCollider` /
        //   `TickEnemyGhosts`）⇒ 引擎照常回调 `AIActor.OnCollision`，把 `CollisionDamage` 打在本端
        //   玩家身上（`decompiled/AIActor.cs:1738-1766`）。处置见 `NeutralizeReplicaTouchDamage`：
        //   **把这一条订阅直接摘掉**（结构判据要的就是"副本不持有原生的接触伤害订阅"），外加玩家身体层
        //   ignore override 与 `CollisionDamage = 0` 两道兜底。
        private static readonly FieldInfo AiShooterHandsField = AccessTools.Field(typeof(AIShooter), "m_attachedHands");
        // 玩家**身体**层。原生对「不该撞玩家」的实体用的就是这两层
        // （`decompiled/CompanionController.cs:102`、`decompiled/ConsumeTargetBehavior.cs:300`）。
        // 子弹是 `CollisionLayer.Projectile`，不在这两层里 ⇒ 本端命中判定一行都没被碰。
        private static readonly int ReplicaPlayerBodyIgnoreMask =
            CollisionMask.LayerToMask(CollisionLayer.PlayerHitBox, CollisionLayer.PlayerCollider);
        // `decompiled/BulletBrosIntroDoer.cs:142/145` 里的字面量：整个开场动画期间枪/手是关着的。
        // 只在双子这对兄弟身上生效（见文件头 (1)），不会借 "intro" 这个通用 clip 名波及别的敌人。
        private const string BulletBrosIntroClip = "intro";
        // 诊断窗口长度，以及"非双子"副本每窗最多打几行变更日志（双子不受限：它们就是用户在追的那对）。
        private const float ReplicaDiagSeconds = 30f;
        private const long ReplicaStackChangeLogCap = 64;
        // 手描边创建日志的上限（每窗；创建只在视图第一次落栈时发生，所以本来就很稀疏）。
        private const long ReplicaHandOutlineLogCap = 8;
        private static readonly string[] NoHeldWeaponClips = new string[0];
        private static readonly ReplicaHand[] NoHands = new ReplicaHand[0];
        private static readonly tk2dSprite[] NoOutlineSprites = new tk2dSprite[0];
        // 副本上的一只手：它的 renderer 与描边子精灵。
        private sealed class ReplicaHand
        {
            public PlayerHandController controller;
            public Vector3 restPosition;
            public Renderer renderer;
            public tk2dSprite[] outlines = NoOutlineSprites;
        }
        private static readonly Renderer[] NoRenderers = new Renderer[0];
        // `decompiled/PlayerHandController.cs:13` 的 `OUTLINE_DEPTH = 0.1f`：原生就是拿这一组参数
        // （`Color.black` + 0.1f）在手的 `Start` 里建描边（`:36`）。副本照抄同一组，见 `BuildReplicaHands`。
        private const float ReplicaHandOutlineDepth = 0.1f;
        // 一具副本的武器栈视图。解析一次后复用；`actor` 换人（id 复用/重建）时重解析。
        private sealed class ReplicaStackView
        {
            public int id;
            public AIActor actor;
            public AIShooter shooter;
            public tk2dSpriteAnimator animator;
            public string[] heldWeaponClips = NoHeldWeaponClips;
            public ReplicaHand[] hands = NoHands;
            public int handCount = -1;
            // 枪的 renderer 缓存（枪本体 sprite + 它的描边）：只给"修复写入"用 —— 那条路径每帧都可能被
            // `TickBossSync` 覆盖（见 `TickReplicaRenderReassert`），而 `Gun.ToggleRenderers` 与
            // `GetOutlineSprites` 每次都会分配一个数组，不能放在每帧循环里。
            public Gun gun;
            public Gun posedGun;
            public EnemyGunPose lastGunPose;
            // #148/#149：`GunHandController` 那一路（拟态）—— 副本上这两个组件被冻结 ⇒ 它们的枪/手
            // 从来不存在。本端自己造一次（只造表现：枪的 sprite + 手），之后与 `AIShooter` 那一路同效地
            // 按权威位开关 renderer。`null` = 还没试过，`NoHands` = 这一具没有这个组件。
            public GunHandController[] gunHands;
            public tk2dBaseSprite gunHandsGunSprite;
            // 本端造出来的枪/手 renderer（`PrepareReplicaGunHands` 填一次），开关时逐个写 `enabled`。
            public ReplicaGunHandStack[] gunHandStacks;
            public tk2dBaseSprite gunSprite;
            public tk2dSprite[] gunOutlines = NoOutlineSprites;
            public bool primed;
            public bool stackVisible = true;
            // 上一次**实际**贴到 renderer 上的枪/手可见性（含线上那两位）：变更门要比这两个，
            // 而不是只比 clip 规则那一颗位 —— 否则"clip 没变、但权威端把枪关了"这种变化会被跳过。
            public bool gunShown = true;
            public bool handShown = true;
            // 该实体带着"开场期间会藏枪"的介绍组件（`GenericIntroDoer.HideGunAndHand`）。双子那一类
            // （`bulletBro`）不走这一位：它们的窗口由 clip 精确给出，用代理位会多按几秒（见文件头甲(1)）。
            public bool introHidesWeapons;
            // 双子那对兄弟（`BroController` 是**两具共有**的组件）。它们的枪/手由**同一个**
            // `BulletBrosIntroDoer` 驱动，所以两具都必须能认出"开场藏枪"这段窗口。
            public bool bulletBro;
            // 视图解析那一刻**武器 renderer 本来是什么状态**（原生留下的）。诊断用：副本创建时
            // body renderer 是关的（`AIActor.OnEnable` 对 `invisibleUntilAwaken` 的 prefab 会
            // `ToggleRenderers(false)`，见 `decompiled/AIActor.cs:2052-2069`），而 prefab 的枪/手
            // 子节点 renderer 是开的（实测 `dummy[N] tree … root[…,rendered=False] … Magnum[…,rendered=True]`）
            // ⇒ 「武器先亮、本体还没亮」就是这一条。`posed=0` 时插件把栈按掉（见 `TickReplicaStackBody`），
            // 所以这个窗口不会再被画出来，而 `pre=1` 留着证明"当时确实亮着"。
            public bool preWeaponsVisible;
            // 没有武器栈的副本（无 AIShooter，或 volley/近战这类没有 `CurrentGun` 的）：武器栈部分跳过，
            // 但**剪影类**（影子 / 开场黑剪影假人）照旧要对位 —— 那两件与 `AIShooter` 无关。
            public bool noStack;
            // == 剪影类（原生 `ToggleRenderers` 一并开关的那些"黑物件"）==
            // 用户 2026-09-21 实机：「四个画面里三个有黑色武器影子、左上角没有」。实测（见文件头戊）
            // 落在两个 `kind=other` 节点上，都在这里对位：
            //   * `GameActor.ShadowObject`（层级里就是 `/shadow`，一块黑贴片影子）；
            //   * `BulletBrosIntroDoer.shadowDummy`（`/intro shadow dummy`，双子开场那段**黑剪影**，
            //     prefab 里默认就是开的，而唯一会关它的代码在副本上永不执行）。
            public Renderer shadow;
            public Renderer introShadowDummy;
            // 影子的 `tk2dBaseSprite`（同一个 `ShadowObject`，只是要拿 spriteId 而不是 renderer）。
            // v3（DoD §7-3）：影子的**精灵**也要跟 —— 主机上有些敌人的影子由行为脚本播动画
            // （`AttackMoveBehavior.shadowInAnim/shadowOutAnim` 等），复制体不跑行为 ⇒ 只跟着
            // prefab 默认贴片（实测 Bullet Shark：主机 `shadow_east` sid=14、客户端恒 4）。
            // 线上带权威端的 `ShadowObject.spriteId`（`MsgEnemySnap` 的 `[off+9]`，revision 68）。
            public tk2dBaseSprite shadowSprite;
            public int shadowSid = -1;
            public string actorGuid = "-";
            public bool silhouettePrimed;
            public bool shadowShown;
            public bool dummyShown;
            public bool hasShadow;
            public bool hasIntroShadowDummy;
            public bool lastTickCached;
            public uint lastTickSampleSeq;
            public int lastTickClipIndex = -2;
            public int lastTickShadowSprite = -1;
            public byte lastTickBits;
        }

        private sealed class EnemyVisualsState
        {
            internal readonly MineFlayerTrailTransport.State mineFlayerTrails = new MineFlayerTrailTransport.State();
            internal readonly Dictionary<int, ReplicaStackView> replicaStackViews = new Dictionary<int, ReplicaStackView>();
            internal readonly List<int> scratchReplicaStackIds = new List<int>();
            internal float replicaStackPruneTimer;
            internal float replicaDiagTimer = ReplicaDiagSeconds;
            internal StatusLogSample replicaIdleLog;
            internal bool replicaFirstWindowPending = true;
            internal long replicaStackApplied, replicaStackHidden, replicaStackShown;
            internal long replicaTouchDetached;
            internal long replicaBrosUnregistered;
            internal long replicaViewsResolved, replicaSkipSpectre, replicaSkipUnresolved, replicaSkipNoStack;
            internal long replicaStackLogged;
            internal long replicaHandOutlinesCreated, replicaHandOutlineLogged;
            internal long replicaSilhouetteApplied;
            internal long replicaRenderReasserted;
            internal int replicaShadowOn, replicaDummyOn;
            internal long replicaShadowSidApplied, replicaShadowSidFailed;
            internal int replicaLastId = -1;
            internal long replicaLastFlags;
            internal string replicaLastGuid = "-";
            internal string replicaLastClip = "-";
            internal int replicaGunHandLogs;
            internal long replicaGunHandFailures;
        }

        // Keep capture and replica records on the gameplay side. The port borrows
        // the live record (not a copy) and never boxes the per-tick lookup.
        internal struct MineFlayerTrailPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal MineFlayerTrailPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal bool Ready { get { return owner.CanCreateEnemyDummies(); } }
            internal bool IsRemoved(uint id) { return owner.projectilesState.removedProjectileIds.Contains(id); }
            internal string ResourceGuid(int id) { return owner.ResourceGuidFor(id); }
            internal AIActor EnemyTemplate(int id) { return owner.ResolveEnemyTemplate(id); }
            internal void Log(string text) { owner.LogBoth(text); }

            internal struct Replica
            {
                private NetworkProjectile value;
                internal bool Find(MineFlayerTrailPort port, uint id)
                { return port.owner.projectilesState.remoteProjectiles.TryGetValue(id, out value); }
                internal bool Matches(uint id, MineFlayerTrailWire.Frame frame)
                {
                    return value != null && value.id == id && value.kind == 0 && value.module == 0
                        && value.variant == 0 && value.owner == frame.Owner && value.template == frame.Template;
                }
                internal object Identity { get { return value; } }
                internal Projectile Projectile { get { return value.projectile; } }
                internal int Owner { get { return value.owner; } }
                internal ushort Template { get { return value.template; } }
            }
        }

        private void PublishMineFlayerTrailCapture(MineFlayerTrailCapture capture)
        {
            if (IsClient || !hosting || !sessionStarted || capture.floor != hostFloorCounter
                || !MineFlayerTrailHostScope()) return;
            if (!MineFlayerTrailTransport.Publish(mineFlayerTrailPending, capture.id, capture))
                MineFlayerTrailCaptureFailed("Mine Flayer trail pending capacity");
        }

        private void HandleMineFlayerTrail(byte[] data)
        {
            if (!IsClient || !sessionStarted || !CanCreateEnemyDummies()) return;
            MineFlayerTrailTransport.Receive(visualState.mineFlayerTrails, new MineFlayerTrailPort(this), ProtocolRevision, data);
        }

        private void TickMineFlayerTrailStreams()
        {
            if (!IsClient || !sessionStarted) { ClearMineFlayerTrailStreams(); return; }
            MineFlayerTrailTransport.Tick(visualState.mineFlayerTrails, new MineFlayerTrailPort(this));
        }

        private void RetireMineFlayerTrail(uint id) { MineFlayerTrailTransport.Retire(visualState.mineFlayerTrails, id); }
        private void ClearMineFlayerTrailStreams() { MineFlayerTrailTransport.Clear(visualState.mineFlayerTrails); }

        private readonly EnemyVisualsState visualState = new EnemyVisualsState();
        private long replicaTouchCalls, replicaTouchSkipHost, replicaTouchSkipNoBody;
        // 每拍（客户端）：让每具副本的武器栈跟着权威端开关；同时挂诊断窗口。
        // 主机上实体是原生实体、原生代码自己开关它们，抢过来会把真实敌人的枪关掉 ⇒ 只跑客户端。
        private void TickReplicaVisualStack(float dt)
        {
            // 窗口计时**先推、与有没有实体无关**。原来它躲在 `enemyStates.Count == 0` 的早退后面，
            // 于是 `runId=20260920-210821-020` 那一跑（客户端进程只活了 45 秒、实体到 +34 秒才生成）
            // 一行窗口日志都没留下 —— 「没调用」与「调用了但判据错」在日志里长得一样，正是本轮要治的病。
            visualState.replicaDiagTimer -= dt;
            if (IsClient && enemyStates.Count > 0) TickReplicaStackBody(dt);
            // 第一次真的有东西可报时立刻打一行（短跑也有凭据），之后回到 30 秒节拍。
            if (visualState.replicaDiagTimer <= 0f
                || (visualState.replicaFirstWindowPending && (visualState.replicaStackApplied > 0 || replicaTouchCalls > 0)))
            {
                visualState.replicaFirstWindowPending = false;
                LogReplicaVisualWindow();
                visualState.replicaDiagTimer = ReplicaDiagSeconds;
            }
        }
        private void TickReplicaStackBody(float dt)
        {
            // 剪影类的"此刻有多少具亮着"是**快照**（每拍覆盖），不是每窗累加 —— 否则窗口行里的数
            // 会变成 30 秒 × 帧率 的噪声。窗口行读的就是这两具的当前值。
            int shadowOnCount = 0, dummyOnCount = 0;
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                EnemyState st = kv.Value;
                AIActor actor = st.actor;
                if (actor == null || actor.gameObject == null) continue;
                // Spectre 链自己重放那个攻击周期的枪/手（`EtgMultiplayerSpectres.cs`）：不抢它的实体。
                if (clientSpectreViews.ContainsKey(kv.Key)) { visualState.replicaSkipSpectre++; continue; }
                ReplicaStackView view;
                if (!visualState.replicaStackViews.TryGetValue(kv.Key, out view) || view.actor != actor)
                {
                    view = ResolveReplicaStackView(kv.Key, st);
                    if (view == null) { visualState.replicaSkipUnresolved++; continue; }
                    visualState.replicaStackViews[kv.Key] = view;
                    visualState.replicaViewsResolved++;
                }
                byte tickBits = (byte)((st.sampleSeq != 0 ? 1 : 0) | (st.visible ? 2 : 0)
                    | (st.hittable ? 4 : 0) | (st.gunHidden ? 8 : 0) | (st.handHidden ? 16 : 0));
                if (view.lastTickCached && view.silhouettePrimed
                    && view.gunHands != null && view.gunHands.Length == 0
                    && (view.primed || view.noStack)
                    && !view.bulletBro && !view.introHidesWeapons && visualState.replicaLastId >= 0
                    && !bossFrames.ContainsKey(kv.Key)
                    && st.sampleSeq == view.lastTickSampleSeq && st.clipIndex == view.lastTickClipIndex
                    && st.shadowSprite == view.lastTickShadowSprite && tickBits == view.lastTickBits
                    && ((!view.stackVisible && !st.visible) || view.noStack))
                {
                    if (view.noStack) visualState.replicaSkipNoStack++;
                    if (view.hasShadow && view.shadowShown) shadowOnCount++;
                    if (view.hasIntroShadowDummy && view.dummyShown) dummyOnCount++;
                    continue;
                }
                if (view.noStack) visualState.replicaSkipNoStack++;
                string clipName = ReplicaClipName(view, st);
                bool clipHold = ReplicaClipHoldsWeapons(view, clipName);
                bool introHold = view.introHidesWeapons && (!st.hittable || ReplicaBossIntroRunning(kv.Key));
                // **顺序判据**：权威端的姿态落地之前不显示武器栈。`st.sampleSeq` 由 spawn 时那条
                // pending pose（Mod.cs:1971）或第一帧快照（Mod.cs:2847）写入；在那之前
                // `st.visible` 还是构造默认值 **true**（Mod.cs:503），而 body renderer 此刻是原生
                // 留下的状态（`invisibleUntilAwaken` 的 boss prefab 在 `AIActor.OnEnable` 里被
                // `ToggleRenderers(false)`，见 `decompiled/AIActor.cs:2052-2069`）—— 直接采信
                // `st.visible` 就会把"武器亮、本体不亮"画出来（实测创建那一刻的层级转储就是
                // `root[…,rendered=False]` 配 `Magnum[…,rendered=True]`）。挂到"本体落地"这个事件上之后，
                // 每一端的顺序都是确定的：body 位先在 `TickEnemyGhosts` 施加，武器栈在同一帧的
                // `TickCombat` 跟着同一个位走。
                bool posed = st.sampleSeq != 0;
                bool actorVisible = posed && st.visible;
                // 「开场剪影窗口」：双子那具黑剪影假人（`BulletBrosIntroDoer.shadowDummy`）在原生里
                // **只**在 `"intro"` 这段 clip 播放期间亮着（`decompiled/BulletBrosIntroDoer.cs:142/147`
                // 由 `ToggleRenderers(true)` 点亮、`:156` 关掉，`EndIntro` 的 `:124` 再关一次），
                // 所以对双子用 clip 名当窗口（与武器栈同源）；带 `HideGunAndHand` 的那一类用同一段
                // 代理窗口（`introHold`），它们的身体本来也不在画。
                bool introWindow = view.bulletBro
                    ? clipName != null && clipName == BulletBrosIntroClip
                    : introHold;
                bool visible = actorVisible && !clipHold && !introHold;
                // 线上那两位（负向位：置位 = **权威端没在画**枪/手）。它们覆盖 clip 表达不了的那类窗口
                // （例如双子换位攻击的 override 活过了自己的动画，见文件头「bit3」），而**缺位**
                // （旧发送端永远不置位）就是 `false` ⇒ 与改动前的 clip 规则逐字相同，绝不清空。
                bool gunVisible = visible && !st.gunHidden;
                bool handVisible = visible && !st.handHidden;
                // 剪影类对位（与武器栈**分开**判定：它的开关时机与枪/手不是同一套）。
                bool shadowOn = SilhouetteShadowEnabled(kv.Key, actorVisible && !introWindow);
                bool dummyOn = introWindow;
                if (view.hasShadow && shadowOn) shadowOnCount++;
                if (view.hasIntroShadowDummy && dummyOn) dummyOnCount++;
                ApplyReplicaSilhouette(view, shadowOn, dummyOn, clipName);
                ApplyReplicaShadowSprite(view, st);
                view.lastTickSampleSeq = st.sampleSeq;
                view.lastTickClipIndex = st.clipIndex;
                view.lastTickShadowSprite = st.shadowSprite;
                view.lastTickBits = tickBits;
                view.lastTickCached = true;
                // 窗口日志的"最后一具"记录：判据每一路的结果都在这里，这样"为什么枪还挂着/为什么被关掉"
                // 不用去猜（即使一条变更日志都没打，`last=` 也能说明这一窗判据读到了什么）。
                // 双子优先占位：稳态势里没有变更行时，这一行就是"那对兄弟此刻被判成了什么"的唯一凭据。
                if (view.bulletBro || visualState.replicaLastId < 0 || (visualState.replicaLastFlags & 32) == 0)
                {
                    visualState.replicaLastId = kv.Key;
                    visualState.replicaLastGuid = st.guid;
                    visualState.replicaLastClip = clipName != null ? clipName : "-";
                    visualState.replicaLastFlags = (st.visible ? 1 : 0) | (st.hittable ? 2 : 0) | (clipHold ? 4 : 0)
                        | (introHold ? 8 : 0) | (visible ? 16 : 0) | (view.bulletBro ? 32 : 0)
                        | (posed ? 64 : 0) | (shadowOn ? 128 : 0) | (dummyOn ? 256 : 0)
                        | (gunVisible ? 512 : 0) | (handVisible ? 1024 : 0);
                }
                // #148/#149：`GunHandController` 那一路（拟态一族）在副本上**没有** `AIShooter`，
                // 它的枪/手是 `GunHandController.Start()` 现造的；副本的 `Start` 被冻结 ⇒ 两端都只剩
                // 两个空手节点。这里补一次「客机侧的造枪」，之后只按权威位开关 renderer。
                if (view.gunHands == null) PrepareReplicaGunHands(view);
                if (view.noStack && (view.gunHands == null || view.gunHands.Length == 0)) continue;
                // #960：原生 `PlayerHandController.LateUpdate` 每帧都贴合挂点，与显隐变更门**无关**。
                // 放在稳定态早退之前，否则"显隐没变、枪转了"这一段挂点就会停在上一次的位置。
                ApplyReplicaGunHandControllers(view, st.gunPose, visible, gunVisible, handVisible);
                if (view.primed && view.stackVisible == visible
                    && view.gunShown == gunVisible && view.handShown == handVisible)
                {
                    ApplyReplicaEnemyGunPose(view, st, handVisible);
                    continue;
                }
                bool first = !view.primed;
                view.primed = true;
                view.stackVisible = visible;
                view.gunShown = gunVisible;
                view.handShown = handVisible;
                ApplyReplicaWeaponStack(view, gunVisible, handVisible);
                ApplyReplicaEnemyGunPose(view, st, handVisible);
                visualState.replicaStackApplied++;
                if (visible) visualState.replicaStackShown++; else visualState.replicaStackHidden++;
                // 变更的**原因**比数字有用：body/clip/intro/posed 哪一路把它关掉的，一行看全。双子永远打，
                // 别的副本每窗有上限（否则一屋子杂兵会把双子那两行冲掉 —— 上一跑就是这样丢的）。
                if (verboseLogs && (view.bulletBro || visualState.replicaStackLogged < ReplicaStackChangeLogCap))
                {
                    visualState.replicaStackLogged++;
                    LogBoth("replica weapon stack id=" + kv.Key + " guid=" + st.guid
                        + " bros=" + (view.bulletBro ? 1 : 0)
                        + " posed=" + (posed ? 1 : 0)
                        + (first ? " pre=" + (view.preWeaponsVisible ? 1 : 0) : "")
                        + " stack=" + (visible ? "on" : "off")
                        + " gun=" + (gunVisible ? 1 : 0) + " hand=" + (handVisible ? 1 : 0)
                        + " abits=" + (st.gunHidden ? 1 : 0) + (st.handHidden ? 1 : 0)
                        + " body=" + (st.visible ? 1 : 0) + " hittable=" + (st.hittable ? 1 : 0)
                        + " clipHold=" + (clipHold ? 1 : 0) + " introHold=" + (introHold ? 1 : 0)
                        + " clip=" + (clipName != null ? clipName : "-"));
                }
            }
            visualState.replicaShadowOn = shadowOnCount;
            visualState.replicaDummyOn = dummyOnCount;
            PruneReplicaStackViews(dt);
        }
        // 每 30 秒取样窗口日志。它要能回答四件事：代码到底进没进（client=）、看见了什么
        // （tracked/views）、做了什么（applied/hid/showed）、以及没生效时是哪条分支拦下的（last=）。
        private void LogReplicaVisualWindow()
        {
            string message = "replica visuals: win=" + Mathf.RoundToInt(ReplicaDiagSeconds - visualState.replicaDiagTimer) + "s"
                + " client=" + (IsClient ? 1 : 0)
                + " tracked=" + enemyStates.Count + " views=" + visualState.replicaStackViews.Count
                + " resolved=" + visualState.replicaViewsResolved
                + " noStack=" + visualState.replicaSkipNoStack + " spectre=" + visualState.replicaSkipSpectre
                + " unresolved=" + visualState.replicaSkipUnresolved
                + " applied=" + visualState.replicaStackApplied + " hid=" + visualState.replicaStackHidden + " showed=" + visualState.replicaStackShown
                + " handOutlines=" + visualState.replicaHandOutlinesCreated
                + " silhouettes=" + visualState.replicaSilhouetteApplied
                + " reasserted=" + visualState.replicaRenderReasserted
                + " shadowOn=" + visualState.replicaShadowOn + " dummyOn=" + visualState.replicaDummyOn
                + " shadowSidApplied=" + visualState.replicaShadowSidApplied + " failed=" + visualState.replicaShadowSidFailed
                + " shadowBuild=reflect:" + replicaShadowReflectionOk + "/nomethod:" + replicaShadowReflectionMissing
                + "/built:" + replicaShadowFallbackOk + "/none:" + replicaShadowFallbackFailed
                + "/skipped:" + replicaShadowSkippedNoHasShadow
                + "/innate:" + replicaShadowInnateFlight
                + " outlineBuild=" + replicaOutlinesRestored + "/fail:" + replicaOutlineFailures
                + "/exc:" + replicaOutlineExceptions
                + " touch=calls:" + replicaTouchCalls + "/detached:" + visualState.replicaTouchDetached
                + "/skipHost:" + replicaTouchSkipHost + "/skipNoBody:" + replicaTouchSkipNoBody
                + " brosRemoved=" + visualState.replicaBrosUnregistered
                + " last=" + ReplicaLastSummary();
            LogStatusSample(ref visualState.replicaIdleLog, message, Time.unscaledTime, !IsClient && enemyStates.Count == 0
                && visualState.replicaStackViews.Count == 0 && visualState.replicaStackApplied == 0 && visualState.replicaSkipUnresolved == 0
                && visualState.replicaShadowSidFailed == 0 && replicaShadowFallbackFailed == 0
                && replicaOutlineFailures == 0 && replicaOutlineExceptions == 0);
            // 打完清零：每个数描述的是刚过去的那一窗（与 `DescribeReplicaPresentation` 同风格）。
            visualState.replicaStackApplied = 0; visualState.replicaStackHidden = 0; visualState.replicaStackShown = 0;
            visualState.replicaViewsResolved = 0; visualState.replicaSkipSpectre = 0;
            visualState.replicaSkipUnresolved = 0; visualState.replicaSkipNoStack = 0;
            replicaTouchCalls = 0; visualState.replicaTouchDetached = 0;
            replicaTouchSkipHost = 0; replicaTouchSkipNoBody = 0;
            visualState.replicaBrosUnregistered = 0;
            visualState.replicaStackLogged = 0;
            visualState.replicaHandOutlinesCreated = 0;
            visualState.replicaHandOutlineLogged = 0;
            visualState.replicaSilhouetteApplied = 0;
            visualState.replicaRenderReasserted = 0;
            visualState.replicaLastId = -1;
        }
        private string ReplicaLastSummary()
        {
            if (visualState.replicaLastId < 0) return "none";
            return "id=" + visualState.replicaLastId + "|guid=" + visualState.replicaLastGuid
                + "|bros=" + ((visualState.replicaLastFlags & 32) != 0 ? 1 : 0)
                + "|posed=" + ((visualState.replicaLastFlags & 64) != 0 ? 1 : 0)
                + "|stack=" + ((visualState.replicaLastFlags & 16) != 0 ? "on" : "off")
                + "|body=" + ((visualState.replicaLastFlags & 1) != 0 ? 1 : 0)
                + "|hittable=" + ((visualState.replicaLastFlags & 2) != 0 ? 1 : 0)
                + "|clipHold=" + ((visualState.replicaLastFlags & 4) != 0 ? 1 : 0)
                + "|introHold=" + ((visualState.replicaLastFlags & 8) != 0 ? 1 : 0)
                + "|shadow=" + ((visualState.replicaLastFlags & 128) != 0 ? 1 : 0)
                + "|dummy=" + ((visualState.replicaLastFlags & 256) != 0 ? 1 : 0)
                + "|gun=" + ((visualState.replicaLastFlags & 512) != 0 ? 1 : 0)
                + "|hand=" + ((visualState.replicaLastFlags & 1024) != 0 ? 1 : 0)
                + "|clip=" + visualState.replicaLastClip;
        }
        private ReplicaStackView ResolveReplicaStackView(int id, EnemyState st)
        {
            try
            {
                AIActor actor = st.actor;
                ReplicaStackView view = new ReplicaStackView();
                view.id = id;
                view.actor = actor;
                view.actorGuid = st.guid;
                view.shooter = actor.aiShooter;
                view.animator = actor.GetComponent<tk2dSpriteAnimator>();
                if (view.animator == null) view.animator = actor.GetComponentInChildren<tk2dSpriteAnimator>();
                if (actor.healthHaver != null)
                {
                    if (actor.sprite != null) actor.healthHaver.RegisterBodySprite(actor.sprite);
                    for (AIAnimator animator = actor.aiAnimator; animator != null; animator = animator.ChildAnimator)
                        if (animator.healthHaver != null && animator.ChildAnimator != null
                            && animator.ChildAnimator.sprite != null && animator.ChildAnimator.IsBodySprite)
                            animator.healthHaver.RegisterBodySprite(animator.ChildAnimator.sprite);
                    SyncRegisteredEnemyStatusBodies(actor);
                }
                // 双子那对兄弟：`BroController` 两具都有（`decompiled/BroController.cs:73-75` 在 Awake 里
                // 把两具都登记进 `StaticReferenceManager.AllBros`，副本也跑得到 Awake），而
                // `BulletBrosIntroDoer` 只有其中一具；这个 doer 一处代码同时开关**两具**的枪/手
                // （`decompiled/BulletBrosIntroDoer.cs:150-151`）⇒ 认亲必须认这一对，不能认那个 doer。
                BroController bro = actor.GetComponent<BroController>();
                view.bulletBro = bro != null || actor.GetComponent<BulletBrosIntroDoer>() != null;
                view.heldWeaponClips = ResolveHeldWeaponClips(actor, view.bulletBro);
                GenericIntroDoer intro = actor.GetComponent<GenericIntroDoer>();
                view.introHidesWeapons = !view.bulletBro && intro != null && intro.HideGunAndHand;
                // 剪影类引用（见 `ReplicaStackView.shadow` 的注释与 `ApplyReplicaSilhouette`）：
                // 影子走原生字段 `GameActor.ShadowObject`（`decompiled/GameActor.cs:26`），
                // 开场黑剪影假人走 `BulletBrosIntroDoer.shadowDummy`（`decompiled/BulletBrosIntroDoer.cs:8`，
                // 只有其中一具挂这个 doer）。都用原生字段而不是按名字找节点，免得 prefab 改名就失效。
                view.shadow = actor.ShadowObject != null ? actor.ShadowObject.GetComponent<Renderer>() : null;
                view.shadowSprite = actor.ShadowObject != null
                    ? actor.ShadowObject.GetComponent<tk2dBaseSprite>() : null;
                BulletBrosIntroDoer brosIntro = actor.GetComponent<BulletBrosIntroDoer>();
                view.introShadowDummy = brosIntro != null && brosIntro.shadowDummy != null
                    ? brosIntro.shadowDummy.renderer : null;
                view.hasShadow = view.shadow != null;
                view.hasIntroShadowDummy = view.introShadowDummy != null;
                List<PlayerHandController> attached = AttachedReplicaHands(view.shooter);
                // 注意：`handCount` 留 -1，让第一次 `ApplyReplicaWeaponStack` 真的把手的 renderer
                // 收上来（它按"数量变了"来决定是否重建）。
                view.noStack = view.shooter == null
                    || (view.shooter.CurrentGun == null && (attached == null || attached.Count == 0));
                // 解析这一刻"武器本来是否亮着"（诊断；见 `ReplicaStackView.preWeaponsVisible` 的注释）。
                // 必须在**任何施加之前**读，所以放在这个函数（视图解析只在第一次进 `TickReplicaStackBody`
                // 时发生，那时插件还没碰过这具副本的 renderer）。
                view.preWeaponsVisible = ReplicaWeaponsRendered(view);
                // P5 型检查：复制体不该留在 `StaticReferenceManager.AllBros` 里。那一队的读者
                // （`BroController.GetOtherBro`、`BulletBrosIntroDoer.Update`）要的是「在场上的一对兄弟」，
                // 副本既不是兄弟、也不该参与配对。客户端上这些组件与行为全被冻结，所以现在这层污染是
                // 惰性的；摘掉它只是把注册表还原成「客户端本来就没有兄弟」的原状（`BroController.OnDestroy`
                // 里原生也会自己摘）。主机侧不动：那里的 BroController 是真实 Boss。
                if (bro != null && StaticReferenceManager.AllBros.Remove(bro)) visualState.replicaBrosUnregistered++;
                // 兜一次接触伤害中和（幂等）。spawn 路径的 `ConfigureEnemyHitCollider` 已经做过一次，
                // 这里覆盖任何「视图解析晚于 spawn」的顺序。
                NeutralizeReplicaTouchDamage(st);
                return view;
            }
            catch (Exception e)
            {
                LogBoth("replica stack resolve failed for enemy " + id + ": " + e.GetType().Name + " " + e.Message);
                return null;
            }
        }
        // 复制体的接触伤害中和。三道一起上，第一道才是结构判据要的那一条：
        //   1) **摘掉 `AIActor.OnCollision` 这条订阅**（`decompiled/AIActor.cs:2115-2133` 绑的）。
        //      绑定只有一处、只在 `AIActor.Awake → InitializeCallbacks`（`:929`）发生一次，而
        //      `SpeculativeRigidbody.Reinitialize`（`decompiled/SpeculativeRigidbody.cs:627-642`）
        //      只重建物理状态、**不碰**委托 ⇒ 摘掉之后不会再被挂回来，不必每次 `Reinitialize()` 之后重摘
        //      （这一条是实跑反证的：`ConfigureEnemyHitCollider` 里 `Reinitialize()` 之后调的那次中和
        //      留下了 `onCollisionAIActorSubscribers=1`，说明问题不在顺序、在"根本没摘"）。
        //   2) 玩家**身体**层 ignore override：`PixelCollider.CollisionLayerIgnoreOverride` 在配对判定里
        //      被**两侧**都减掉（`decompiled/PixelCollider.cs:353/359`）⇒ 引擎不再把玩家身体算成与副本
        //      相撞（顺带消掉接触击退与 `CollisionSetsPlayerOnFire`）。可重复调用（`:961-967` 是 |=）。
        //   3) `CollisionDamage = 0`：兜底。不能只靠它 —— jammed 时 `OnCollision` 把伤害强制成 1f。
        // 不做的事：**不关 SRB**。副本仍要被本端子弹打到（那是 `CollideWithOthers = state.hittable` 与
        // `CollisionLayer.Projectile` 的正常配对，本函数一行都不碰）；`body.enabled` 也不动。
        private void NeutralizeReplicaTouchDamage(EnemyState state)
        {
            if (!IsClient) { replicaTouchSkipHost++; return; }
            AIActor actor = state.actor;
            if (actor == null) { replicaTouchSkipNoBody++; return; }
            SpeculativeRigidbody body = actor.specRigidbody;
            if (body == null || body.PixelColliders == null) { replicaTouchSkipNoBody++; return; }
            replicaTouchCalls++;
            try
            {
                if (!state.touchDamageNeutralized)
                {
                    if (RemoveActorCollisionHandlers(body)) visualState.replicaTouchDetached++;
                    state.touchDamageNeutralized = true;
                }
                SyncReplicaContactGateForBody(body);
                actor.CollisionDamage = 0f;
            }
            catch (Exception e)
            {
                LogBoth("replica touch-damage neutralization failed: " + e.GetType().Name + " " + e.Message);
            }
        }
        // 摘掉 `specRigidbody.OnCollision` 里**目标就是这具 AIActor** 的处理器（原生那条
        // `OnCollision`）。直接用订阅链里的实例做 `Delegate.Remove`，不新建委托 ——
        // `Delegate.CreateDelegate` 面对 `protected virtual void AIActor.OnCollision` 有可见性风险，
        // 而订阅链里的实例本来就是同一个（`Delegate.Remove` 按 target+method 配对）。
        // 别的订阅者（比如 `BulletBroRepositionBehavior.OnCollision`，它的 target 是那个行为组件）
        // 一律不动。
        private static bool RemoveActorCollisionHandlers(SpeculativeRigidbody body)
        {
            Delegate chain = body.OnCollision;
            if (chain == null) return false;
            Delegate[] handlers = chain.GetInvocationList();
            bool removed = false;
            for (int i = 0; i < handlers.Length; i++)
            {
                if (handlers[i] == null || !(handlers[i].Target is AIActor)) continue;
                chain = Delegate.Remove(chain, handlers[i]);
                removed = true;
            }
            if (removed) body.OnCollision = chain as Action<CollisionData>;
            return removed;
        }
        // == 权威端"枪/手在不在画"的采样（写方 `Mod.cs` 的敌人姿态快照与我这边的镜像共用同一套判据）==
        //
        // 采的是**实际 renderer**（原生 `AIShooter.UpdateGunRenderers`（`decompiled/AIShooter.cs:371-379`）
        // 与 `UpdateHandRenderers`（`:395-403`）每帧写的就是这两个东西），不是那两个
        // `OverridableBool` 的裸值 —— 这样连"override 活过了自己的动画"那种窗口（机制见文件头「bit3」）
        // 也一并带上，且不需要反射私有字段。
        // 采样不到（没有 shooter/枪/手，或取组件抛错）一律按**在画**：缺省必须等于改动前的行为。
        private sealed class HostWeaponSampleCache
        {
            public AIActor actor;
            public GunHandController[] gunHands;
            public Gun[] gunHandGuns;
            public PlayerHandController[][] gunHandPlayers;
            public AIShooter shooter;
            public Gun shooterGun;
            public List<PlayerHandController> shooterHands;
        }

        private static EnemyGunPose SampleAuthorityWeaponRenderBits(AIActor actor, out bool gunDrawn, out bool handDrawn)
        {
            return SampleAuthorityWeaponRenderBits(null, actor, out gunDrawn, out handDrawn);
        }

        private static EnemyGunPose SampleAuthorityWeaponRenderBits(EnemyState state, AIActor actor, out bool gunDrawn, out bool handDrawn)
        {
            gunDrawn = true;
            handDrawn = true;
            EnemyGunPose pose = new EnemyGunPose();
            if (actor == null) return pose;
            try
            {
                // 两条武器栈都采：`AIShooter`（常规怪，枪在 `CurrentGun`）与 `GunHandController`
                // （拟态一族，枪要到它自己的 `Start()` 才被造出来，`decompiled/GunHandController.cs:164-211`）。
                // 只要这具身上有 `GunHandController`，就说明「枪/手由那一套造」：还没造出来的时候
                // 权威端画面上**什么都没有**，必须报 `false`。`-370af` 实测：主机 `GunHandController`
                // 造枪前（`tc=655538062`，`gun=0`），客机收到的却仍是「在画」，于是客机把自己造出来的
                // 那把枪提前画了出来（`tc=655538093`，`gunDrawn=1`）—— 旧缺省值对这条通路是错的。
                bool gunSeen = false, gunAny = false, handSeen = false, handAny = false;
                bool handPath = false;
                // `GunHandController` 存在时**只**采它那一条（逐字回到改动前的 `AIShooter` 采样会让
                // 「有 AIShooter 但枪还没造出来」的具读回缺省值 true，正好抵消下面那条判据）。
                HostWeaponSampleCache cache = null;
                GunHandController[] gunHands = null;
                if (state != null)
                {
                    cache = state.hostWeaponCache as HostWeaponSampleCache;
                    if (cache == null || !ReferenceEquals(actor, cache.actor))
                    {
                        if (cache == null)
                        {
                            cache = new HostWeaponSampleCache();
                            state.hostWeaponCache = cache;
                        }
                        cache.actor = actor;
                        cache.shooter = null;
                        cache.shooterGun = null;
                        cache.shooterHands = null;
                        try { cache.gunHands = actor.GetComponentsInChildren<GunHandController>(true); }
                        catch (Exception) { cache.gunHands = null; }
                        if (cache.gunHands != null && cache.gunHands.Length > 0)
                        {
                            int count = cache.gunHands.Length;
                            cache.gunHandGuns = new Gun[count];
                            cache.gunHandPlayers = new PlayerHandController[count][];
                            for (int i = 0; i < count; i++)
                            {
                                GunHandController gh = cache.gunHands[i];
                                cache.gunHandGuns[i] = gh != null ? gh.Gun : null;
                                cache.gunHandPlayers[i] = gh != null
                                    ? gh.GetComponentsInChildren<PlayerHandController>(true) : null;
                            }
                        }
                        else
                        {
                            cache.gunHandGuns = null;
                            cache.gunHandPlayers = null;
                        }
                    }
                    gunHands = cache.gunHands;
                }
                else
                {
                    try { gunHands = actor.GetComponentsInChildren<GunHandController>(true); }
                    catch (Exception) { gunHands = null; }
                }
                bool gunHandPath = gunHands != null && gunHands.Length > 0;
                AIShooter shooter = gunHandPath ? null : actor.aiShooter;
                if (shooter != null)
                {
                    Gun gun = shooter.CurrentGun;
                    tk2dBaseSprite gunSprite = gun != null ? gun.GetSprite() : null;
                    if (gunSprite != null && gunSprite.renderer != null)
                    {
                        gunSeen = true;
                        gunAny |= gunSprite.renderer.enabled;
                    }
                    List<PlayerHandController> hands;
                    if (cache != null)
                    {
                        if (!ReferenceEquals(shooter, cache.shooter)
                            || !ReferenceEquals(gun, cache.shooterGun))
                        {
                            cache.shooter = shooter;
                            cache.shooterGun = gun;
                            cache.shooterHands = AttachedReplicaHands(shooter);
                        }
                        hands = cache.shooterHands;
                    }
                    else
                    {
                        hands = AttachedReplicaHands(shooter);
                    }
                    if (hands != null)
                        for (int i = 0; i < hands.Count; i++)
                        {
                            PlayerHandController hand = hands[i];
                            if (hand == null || hand.renderer == null) continue;
                            handSeen = true;
                            handAny |= hand.renderer.enabled;
                        }
                }
                if (gunHandPath)
                {
                    pose.flags = EnemyGunPose.Pair;
                    handPath = true;
                    for (int i = 0; i < gunHands.Length; i++)
                    {
                        GunHandController gh = gunHands[i];
                        if (gh == null) continue;
                        bool on = gh.gameObject.activeInHierarchy;
                        Gun model = gh.Gun;
                        int slot = on ? EnemyGunPose.NodeActive : 0;
                        tk2dBaseSprite sprite = model != null ? model.GetSprite() : null;
                        if (sprite != null && sprite.renderer != null)
                        {
                            gunSeen = true;
                            bool drawn = on && sprite.renderer.enabled && sprite.gameObject.activeInHierarchy;
                            gunAny |= drawn;
                            slot |= Mathf.RoundToInt(model.transform.parent.localEulerAngles.z / 2f) % 180;
                            if (NativeEnemyGuns.ContainsKey(model)) slot |= EnemyGunPose.Positioned;
                            if (drawn) slot |= EnemyGunPose.GunDrawn;
                            if (sprite.FlipY) slot |= EnemyGunPose.Flipped;
                            if (sprite.HeightOffGround == 0.1f) slot |= EnemyGunPose.InFront;
                            else if (sprite.HeightOffGround == -0.2f) slot |= EnemyGunPose.Behind;
                        }
                        PlayerHandController[] handsOnNode;
                        if (cache != null && cache.gunHandPlayers != null && i < cache.gunHandPlayers.Length)
                        {
                            if (!ReferenceEquals(model, cache.gunHandGuns[i]))
                            {
                                cache.gunHandGuns[i] = model;
                                cache.gunHandPlayers[i] = gh.GetComponentsInChildren<PlayerHandController>(true);
                            }
                            handsOnNode = cache.gunHandPlayers[i];
                        }
                        else
                        {
                            handsOnNode = gh.GetComponentsInChildren<PlayerHandController>(true);
                        }
                        if (handsOnNode != null)
                            for (int k = 0; k < handsOnNode.Length; k++)
                            {
                                PlayerHandController hand = handsOnNode[k];
                                if (hand == null || hand.renderer == null) continue;
                                handSeen = true;
                                bool drawn = on && hand.renderer.enabled && hand.gameObject.activeInHierarchy;
                                handAny |= drawn;
                                if (drawn) slot |= EnemyGunPose.HandDrawn;
                            }
                        if (gh.GunFlipMaster != null) pose.left = (ushort)slot;
                        else pose.right = (ushort)slot;
                    }
                }
                if (gunSeen) gunDrawn = gunAny; else if (handPath) gunDrawn = false;
                if (handSeen) handDrawn = handAny; else if (handPath) handDrawn = false;
            }
            catch (Exception) { }
            return pose.flags == EnemyGunPose.Pair ? pose : SampleEnemyGunPose(actor);
        }
        // == 剪影类对位（用户 2026-09-21 报的「三个画面有黑色武器影子、左上角没有」）==
        //
        // 那一类"黑物件"全部落在 `kind=other` 上（runner 的 twins 视觉门只比 `body`/`weapon`：
        // `tests/run_four_player.ps1` 里 `$_.kind -ne 'other'`，见文件头戊），两个节点：
        //   * `/shadow` —— `GameActor.ShadowObject`（`decompiled/GameActor.cs:26`），一块黑贴片影子。
        //     原生的开关口是 `GameActor.ToggleShadowVisiblity`（`:1065-1071`：只写
        //     `ShadowObject.GetComponent<Renderer>().enabled`），另外 `AIActor.ToggleRenderers`（整具
        //     开关，`decompiled/AIActor.cs:2077-2111`）也会把它一起关掉。
        //   * `/intro shadow dummy` —— `BulletBrosIntroDoer.shadowDummy`（`decompiled/BulletBrosIntroDoer.cs:8`），
        //     双子开场那段**黑剪影**（含枪形，就是用户说的"武器影子"）。它 prefab 里默认开着（所以副本
        //     一出生就是开的），而原生只在 `"intro"` 这段 clip 期间点亮、播完立刻关
        //     （`:142` `ToggleRenderers(true)` 点亮 + `:147` `Play()` → `:156` 关掉，`EndIntro` 的
        //     `:124` 再关一次）。副本的 `BulletBrosIntroDoer` 被冻结 ⇒ 那句"关掉"永不执行
        //     ⇒ 非主机端**永久**画着那具黑剪影。
        // 这里按原生自己的时间线驱动：影子 = "本体可见 && 不在开场剪影窗口"（有权威帧时以 bit6 真值为准），
        // 假人 = "正处在开场剪影窗口"。两件都只写 `Renderer.enabled`（与 `ToggleShadowVisiblity` 同效），
        // 不去动被冻结的 MonoBehaviour，也不碰任何描边（描边由 `AIActor.SetOutlines` 与
        // `EtgMultiplayerBosses.cs` 的 bit2 路径各自负责）。
        // v3（DoD §7-3）：把权威端的影子贴片照抄到复制体的影子上。
        // 为什么需要：主机上有一类敌人的影子由**行为脚本**驱动动画（`AttackMoveBehavior.shadowInAnim/
        // shadowOutAnim`、`GripMasterBehavior`、`GatlingGullIntroDoer`、`BloodbulonController`，
        // `decompiled/AttackMoveBehavior.cs:231/482`），而复制体不跑行为 ⇒ 影子停在 prefab 的默认
        // 贴片上（实测 Bullet Shark：主机 `shadow_east` sid=14、客户端恒 4，影子形状不同）。
        // 判据只比 `spriteId`（同一 prefab ⇒ 同一贴图集合 ⇒ 同一个 id 就是同一张图）。
        private void ApplyReplicaShadowSprite(ReplicaStackView view, EnemyState st)
        {
            if (view.shadowSprite == null) return;
            // #369：影子若是 prefab 的子动画器，0xD2 落地后自己按 clip/帧播放；不能再被根 0x10 的贴片抢写。
            // 尚未收到可应用记录的影子仍用原兼容路径。
            if (enemyChildPresentedSprites.Contains(view.shadowSprite)) return;
            int want = st.shadowSprite;
            // 255 = 权威端这一刻没有影子对象（或旧发送端）：不猜，保持现状。
            if (want == 255 || want == view.shadowSid) return;
            try
            {
                // 与 Boss 通道同一写法（`EtgMultiplayerBosses.cs` 里 `frame.shadowSprite <
                // shadow.Collection.spriteDefinitions.Length` 才 `SetSprite`）：越界的 id 会抛，
                // 先比长度再设，异常只作最后一道兜底。
                if (want < view.shadowSprite.Collection.spriteDefinitions.Length)
                {
                    view.shadowSprite.SetSprite(want);
                    view.shadowSid = want;
                    visualState.replicaShadowSidApplied++;
                }
                else visualState.replicaShadowSidFailed++;
            }
            catch (Exception e)
            {
                visualState.replicaShadowSidFailed++;
                if (visualState.replicaShadowSidFailed <= 3)
                    LogBoth("replica shadow sprite apply failed id=" + st.wireId + " want=" + want + ": " + e.Message);
            }
        }
        private void ApplyReplicaSilhouette(ReplicaStackView view, bool shadowOn, bool dummyOn, string clipName)
        {
            if (view.silhouettePrimed && view.shadowShown == shadowOn && view.dummyShown == dummyOn) return;
            view.silhouettePrimed = true;
            view.shadowShown = shadowOn;
            view.dummyShown = dummyOn;
            try
            {
                if (view.shadow != null) view.shadow.enabled = shadowOn;
                if (view.introShadowDummy != null) view.introShadowDummy.enabled = dummyOn;
                visualState.replicaSilhouetteApplied++;
                if (verboseLogs && (view.bulletBro || visualState.replicaStackLogged < ReplicaStackChangeLogCap))
                {
                    visualState.replicaStackLogged++;
                    LogBoth("replica silhouette id=" + view.id + " guid=" + view.actorGuid
                        + " bros=" + (view.bulletBro ? 1 : 0)
                        + " shadow=" + (view.shadow == null ? "n" : (shadowOn ? "1" : "0"))
                        + " dummy=" + (view.introShadowDummy == null ? "n" : (dummyOn ? "1" : "0"))
                        + " intro=" + (dummyOn ? 1 : 0)
                        + " clip=" + (clipName != null ? clipName : "-"));
                }
            }
            catch (Exception e)
            {
                LogBoth("replica silhouette failed id=" + view.id + ": " + e.GetType().Name + " " + e.Message);
            }
        }
        // 影子的权威位：`BossFrame.flags` bit6 采的就是 `actor.ShadowObject.renderer.enabled`
        // （`src/EtgMultiplayerBosses.cs:126-128` 采样、`(frame.flags & 64) != 0`）。有一帧新鲜
        // （同一个 3 秒窗口）时以它为准 —— 那是权威真值，也保证与产品那条 boss-frame 路径写出**同一个值**
        // （不会互相覆盖）。没有帧的（普通敌人、非 boss）才退回"跟本体可见性同源"的派生位。
        private bool SilhouetteShadowEnabled(int id, bool derived)
        {
            if (Time.unscaledTime - bossReceivedAt <= 3f)
            {
                BossFrame frame;
                if (bossFrames.TryGetValue(id, out frame)) return (frame.flags & 64) != 0;
            }
            return derived;
        }
        // 枪的 renderer 缓存（一次解析，枪换实例才重建）。`GetOutlineSprites` 会分配数组 ⇒ 不能每帧调。
        private static void CacheGunRenderers(ReplicaStackView view, Gun gun)
        {
            if (view == null) return;
            if (view.gun == gun && (gun == null || view.gunSprite != null)) return;
            view.gun = gun;
            view.gunSprite = null;
            view.gunOutlines = NoOutlineSprites;
            if (gun == null) return;
            try
            {
                view.gunSprite = gun.GetSprite();
                if (view.gunSprite != null) view.gunOutlines = SpriteOutlineManager.GetOutlineSprites(view.gunSprite);
                if (view.gunOutlines == null) view.gunOutlines = NoOutlineSprites;
            }
            catch (Exception)
            {
                view.gunSprite = null;
                view.gunOutlines = NoOutlineSprites;
            }
        }
        // == 帧内"最后写入者"修复（第 21 轮：4 条 divergence → 2 条，剩下的全是描边子节点）==
        //
        // 同一帧里有两套写入者在抢同一批 renderer，而**顺序**决定了谁被看见：
        //   * 我的武器栈在 `TickCombat` 里（`Mod.cs:1188` 附近，`EtgMultiplayerCombat.cs` 末尾）；
        //   * `TickBossSync`（`Mod.cs:1269`）在它**之后**，其 bit2（"权威端身体在画"）分支对
        //     `actor.sprite` 调 `SpriteOutlineManager.ToggleOutlineRenderers(actor.sprite, true)`
        //     （`src/EtgMultiplayerBosses.cs:233`）。`actor.sprite` 就是 actor 根节点，而
        //     `ToggleOutlineRenderers` 走的是 `GetComponentsInChildren<tk2dBaseSprite>`（`decompiled/SpriteOutlineManager.cs:355-365`）
        //     ⇒ **整棵子树**里所有 `IsOutlineSprite` 都被点亮，包括枪与手的描边子节点。
        // 实测（`runId=20260921-062330-364`）：combat 姿 A `weapon=11110000` vs B/C/D `weapon=11110101` ——
        // 差的正好是 key=18 的 `/GunAttachPoint/Bro Revolver Red/BraveOutlineSprite` 与
        // `/BulletBroHand(Clone)/BraveOutlineSprite`（枪/手**本体**已经四端一致，因为那条路径只碰描边）。
        // 线上信息够用（bit3/bit4 早就带了权威端的枪/手可见性），缺的只是**最后写入者**：这里在那一帧的
        // 其余写入者之后再对"当前处于隐藏态"的副本贴一次（**读-比-写**：不漂移时零写入、零分配；
        // 全部可见时整个循环只做两次 bool 判断 ⇒ 常态零成本）。只贴武器类，不碰剪影类与身体描边
        // （那两类没有竞争者，见文件头）。
        private void TickReplicaRenderReassert()
        {
            if (!IsClient || visualState.replicaStackViews.Count == 0) return;
            foreach (KeyValuePair<int, ReplicaStackView> kv in visualState.replicaStackViews)
            {
                ReplicaStackView view = kv.Value;
                if (view == null || !view.primed) continue;
                if (view.gunShown && view.handShown) continue;
                ReassertHiddenWeaponRenderers(view);
            }
        }
        private void ReassertHiddenWeaponRenderers(ReplicaStackView view)
        {
            try
            {
                int restored = 0;
                if (!view.gunShown)
                {
                    if (view.gunSprite != null && view.gunSprite.renderer != null && view.gunSprite.renderer.enabled)
                    {
                        view.gunSprite.renderer.enabled = false;
                        restored++;
                    }
                    for (int n = 0; n < view.gunOutlines.Length; n++)
                        if (view.gunOutlines[n] != null && view.gunOutlines[n].renderer != null
                            && view.gunOutlines[n].renderer.enabled)
                        {
                            view.gunOutlines[n].renderer.enabled = false;
                            restored++;
                        }
                }
                if (!view.handShown)
                    for (int i = 0; i < view.hands.Length; i++)
                    {
                        ReplicaHand hand = view.hands[i];
                        if (hand == null) continue;
                        if (hand.renderer != null && hand.renderer.enabled)
                        {
                            hand.renderer.enabled = false;
                            restored++;
                        }
                        for (int n = 0; n < hand.outlines.Length; n++)
                            if (hand.outlines[n] != null && hand.outlines[n].renderer != null
                                && hand.outlines[n].renderer.enabled)
                            {
                                hand.outlines[n].renderer.enabled = false;
                                restored++;
                            }
                    }
                if (restored > 0) visualState.replicaRenderReasserted += restored;
            }
            catch (Exception e)
            {
                LogBoth("replica render reassert failed id=" + view.id + ": " + e.GetType().Name + " " + e.Message);
            }
        }
        // #148/#149：拟态一族的枪/手只由 `GunHandController.Start()` 造
        // （`decompiled/GunHandController.cs:164-211`：`Instantiate(PickupObjectDatabase.GetById(GunId))`、
        // `m_gun.Initialize(m_body)`、`sprite.AttachRenderer`、`m_gun.PrimaryHandAttachPoint` 上挂手），
        // 而副本的 MonoBehaviour 在 `Start` 之前就被冻结了 ⇒ **两端都只有两个空手节点**
        //（`-370aa` 的 `ROSTER-ATTACH`：`gun=0 gunKids=0` 两端一致）。这里在客机上补一次同样的创建，
        // 只做表现：不跑 `Update`（不瞄准、不开火）；
        // 之后枪/手的 renderer 按与 `AIShooter` 那一路完全相同的权威位开关。
        // 失败一律只记一次日志、留 `NoHands`，绝不在每帧重试。
        // #148/#149：拟态一族的枪/手只由 `GunHandController.Start()` 造
        // （`decompiled/GunHandController.cs:164-211`：`Instantiate(PickupObjectDatabase.GetById(GunId))`、
        // `m_gun.Initialize(m_body)`、`sprite.AttachRenderer`、在 `m_gun.PrimaryHandAttachPoint` 上
        // `AttachNewHandToTransform` 造出**那只手**），而副本的 MonoBehaviour 在 `Start` 之前就被冻结
        // ⇒ **两端都只有两个空手节点**（`-370aa`/`-370ac` 的 `ROSTER-ATTACH`：`gun=0 gunKids=0` 两端一致）。
        // 这里在客机上补一次同样的创建，只做表现：不跑 `Update`（不瞄准、不开火）、
        // 不改 `GunHandController` 的任何原生字段（`m_gun` 保持 null，那个组件在本端仍是冻结的）；
        // 之后枪/手的 renderer 按与 `AIShooter` 那一路完全相同的权威位开关。
        // 失败一律只记一次日志、留 `NoGunHands`，绝不在每帧重试。
        private void PrepareReplicaGunHands(ReplicaStackView view)
        {
            view.gunHands = NoGunHands;
            AIActor actor = view.actor;
            if (actor == null || actor.gameObject == null) return;
            GunHandController[] hands = null;
            try { hands = actor.GetComponentsInChildren<GunHandController>(true); }
            catch (Exception) { hands = null; }
            if (hands == null || hands.Length == 0) return;
            view.gunHands = hands;
            List<Renderer> renderers = new List<Renderer>();
            List<ReplicaGunHandStack> stacks = new List<ReplicaGunHandStack>();
            int built = 0;
            try
            {
                for (int i = 0; i < hands.Length; i++)
                {
                    if (hands[i] == null) continue;
                    ReplicaGunHandStack stack = BuildReplicaGunHandStack(hands[i], actor);
                    if (stack == null) continue;
                    built++;
                    stacks.Add(stack);
                    stack.controller = hands[i];
                    // 绑定时把本体和各自描边一起缓存，逐帧只按枪/手自己的可见位写 renderer。
                    if (stack.sprite != null)
                    {
                        renderers.Clear();
                        if (stack.sprite.renderer != null) renderers.Add(stack.sprite.renderer);
                        tk2dSprite[] outlines = SpriteOutlineManager.GetOutlineSprites(stack.sprite);
                        for (int n = 0; n < outlines.Length; n++)
                            if (outlines[n] != null && outlines[n].renderer != null)
                                renderers.Add(outlines[n].renderer);
                        stack.gunDrawn = renderers.ToArray();
                    }
                    if (stack.hand != null)
                    {
                        renderers.Clear();
                        if (stack.hand.renderer != null) renderers.Add(stack.hand.renderer);
                        tk2dSprite[] outlines = SpriteOutlineManager.GetOutlineSprites(stack.hand);
                        for (int n = 0; n < outlines.Length; n++)
                            if (outlines[n] != null && outlines[n].renderer != null)
                                renderers.Add(outlines[n].renderer);
                        // 每只手单独留一份，挂点消失时按原生 `ToggleRenderers(false)` 只关这一只。
                        stack.handDrawn = renderers.ToArray();
                    }
                    if (view.gunHandsGunSprite == null) view.gunHandsGunSprite = stack.sprite;
                }
                // 枪与手**分开**：权威端那两位（`gunHidden`/`handHidden`）本来就是两条独立事实
                // （墙拟态在原生里就会出现「手节点开着、枪不画」的窗口），合成一条会把手也一起关掉。
                view.gunHandStacks = stacks.ToArray();
                if (visualState.replicaGunHandLogs < ReplicaGunHandLogCap)
                {
                    visualState.replicaGunHandLogs++;
                    LogBoth("replica gun-hand stack id=" + view.id + " guid=" + view.actorGuid
                        + " controllers=" + hands.Length + " built=" + built
                        + " gun=" + (view.gunHandsGunSprite != null
                            ? ReplicaNodePath(actor, view.gunHandsGunSprite.transform) : "-"));
                }
            }
            catch (Exception e)
            {
                visualState.replicaGunHandFailures++;
                LogBoth("replica gun-hand stack failed id=" + view.id + ": " + e.GetType().Name + " " + e.Message);
            }
        }

        private static readonly GunHandController[] NoGunHands = new GunHandController[0];
        private const int ReplicaGunHandLogCap = 12;

        // 原生 `Start` 那一套的逐字复刻（见函数头）。
        // 结构：`<手节点>/gun`（空 Transform）→ `<手节点>/gun/<枪的副本>`，手挂在枪的
        // `PrimaryHandAttachPoint` 位置（原生 `AttachNewHandToTransform` 的 `attachPoint`）。
        // 与原生唯一的差别：`Instantiate` 出来的枪脚本**关掉**（副本的枪不是权威端，不开火、不跟随目标）。
        private sealed class ReplicaGunHandStack
        {
            public GunHandController controller;
            public int lastSlot = -1;
            public Renderer[] gunDrawn = NoRenderers;
            public Gun gun;
            public tk2dBaseSprite sprite;
            public tk2dSprite hand;
            public Transform handTransform;
            public Transform handAnchor;
            public Vector3 handRestPosition;
            // 这只手自己的 renderer（本体 + 描边），挂点失效时按原生 `ToggleRenderers(false)` 关它。
            public Renderer[] handDrawn = NoRenderers;
        }

        private ReplicaGunHandStack BuildReplicaGunHandStack(GunHandController controller, AIActor actor)
        {
            if (controller == null || actor == null) return null;
            // 已经造过（实例化过一次）就不重复造：判据是它自己那个 `gun` 子节点在不在。
            Transform existing = controller.transform.Find("gun");
            if (existing != null && existing.childCount > 0) return null;
            Gun model = null;
            try { model = PickupObjectDatabase.GetById(controller.GunId) as Gun; }
            catch (Exception) { model = null; }
            if (model == null) return null;
            Transform holder = new GameObject("gun").transform;
            holder.parent = controller.transform;
            holder.localPosition = Vector3.zero;
            Gun gun = UnityEngine.Object.Instantiate(model);
            gun.transform.parent = holder;
            gun.NoOwnerOverride = true;
            try { gun.Initialize(actor); }
            catch (Exception) { }
            gun.gameObject.SetActive(true);
            ReplicaGunHandStack stack = new ReplicaGunHandStack();
            stack.gun = gun;
            try
            {
                stack.sprite = gun.GetSprite();
                if (stack.sprite != null)
                {
                    stack.sprite.HeightOffGround = 0.05f;
                    if (actor.sprite != null) actor.sprite.AttachRenderer(stack.sprite);
                    SpriteOutlineManager.AddOutlineToSprite(stack.sprite, Color.black, 0.35f);
                }
            }
            catch (Exception) { stack.sprite = null; }
            try
            {
                PlayerHandController prototype = controller.handObject;
                if (prototype != null)
                {
                    GameObject handGo = UnityEngine.Object.Instantiate(prototype.gameObject);
                    // 与原生 `AttachNewHandToTransform` 同一处父级：**手节点本身**
                    // （`decompiled/GunHandController.cs:307` `gameObject.transform.parent = base.transform`），
                    // 不是 `gun` 这个中间 Transform。挂错一层，`<手节点>/gun` 的子树就会混进这只手，
                    // 两端结构对不上（`-370ad` 实测客机 `gunKids=2` 而主机 `gunKids=1`）。
                    handGo.transform.parent = controller.transform;
                    stack.handTransform = handGo.transform;
                    stack.handRestPosition = handGo.transform.localPosition;
                    stack.handAnchor = gun.PrimaryHandAttachPoint;
                    PlayerHandController hand = handGo.GetComponent<PlayerHandController>();
                    if (hand != null) hand.enabled = false;   // 不跑 `LateUpdate`（不跟随、不改高度）
                    Transform anchor = gun.PrimaryHandAttachPoint;
                    if (anchor != null) handGo.transform.position = anchor.position;
                    handGo.transform.position = BraveUtility.QuantizeVector(handGo.transform.position, 16f);
                    tk2dSprite handSprite = handGo.GetComponent<tk2dSprite>();
                    if (handSprite != null)
                    {
                        handSprite.HeightOffGround = 0.05f;
                        // 原生手在 `PlayerHandController.Start` 里做的三件事里，本端只跳过了那一步
                        // `LateUpdate`（跟随挂点）；排序层仍要按同一套处理，否则这只手会落到默认排序层。
                        DepthLookupManager.ProcessRenderer(handSprite.renderer);
                        if (stack.sprite != null) stack.sprite.AttachRenderer(handSprite);
                        SpriteOutlineManager.AddOutlineToSprite(handSprite, Color.black, 0.1f);
                        stack.hand = handSprite;
                        actor.healthHaver.RegisterBodySprite(handSprite);
                        SyncRegisteredEnemyStatusBodies(actor);
                    }
                }
            }
            catch (Exception) { stack.hand = null; }
            try { gun.enabled = false; } catch (Exception) { }
            return stack;
        }

        private void ApplyReplicaGunHandControllers(ReplicaStackView view, EnemyGunPose pose, bool visible, bool gunVisible, bool handVisible)
        {
            if (view.gunHandStacks == null) return;
            // 原生 PlayerHandController.LateUpdate：手的脚本在副本上冻结，直接复用本端真实挂点。
            // 挂点存在且激活：每拍贴合 `QuantizeVector(attachPoint.position, 16f)`；
            // 挂点缺失/未激活：`ToggleRenderers(false)` 并回 cached start，与原生两条分支一致。
            // 与原生的一处已知偏差：激活分支原生写 `ToggleRenderers(!ForceRenderersOff)`，而这条路上
            // `ForceRenderersOff` 从不被写（只有 `AIShooter`/`PlayerController` 会写）⇒ 原生等价于「挂点
            // 活着就显示手」。这里同时服从权威端的手显隐位，
            // 这是 #939 独立显隐位的既定口径，不是 `LateUpdate` 的字面复刻。
            for (int i = 0; i < view.gunHandStacks.Length; i++)
            {
                ReplicaGunHandStack stack = view.gunHandStacks[i];
                bool showNode = gunVisible || handVisible, showGun = gunVisible, showHand = handVisible;
                if (pose.flags == EnemyGunPose.Pair)
                {
                    int slot = stack.controller.GunFlipMaster != null ? pose.left : pose.right;
                    showNode = visible && (slot & EnemyGunPose.NodeActive) != 0;
                    showGun &= (slot & EnemyGunPose.GunDrawn) != 0;
                    showHand &= (slot & EnemyGunPose.HandDrawn) != 0;
                    if (stack.sprite != null && stack.lastSlot != slot)
                    {
                        if (((stack.lastSlot ^ slot) & EnemyGunPose.AngleMask) != 0)
                        {
                            stack.gun.transform.parent.localRotation = Quaternion.Euler(0f, 0f, (slot & EnemyGunPose.AngleMask) * 2f);
                            stack.sprite.ForceRotationRebuild();
                        }
                        if ((slot & EnemyGunPose.Positioned) != 0 && (stack.lastSlot < 0
                            || ((stack.lastSlot ^ slot) & (EnemyGunPose.Positioned | EnemyGunPose.Flipped)) != 0))
                            stack.gun.HandleSpriteFlip((slot & EnemyGunPose.Flipped) != 0);
                        stack.sprite.HeightOffGround = (slot & EnemyGunPose.Behind) != 0 ? -0.2f
                            : (slot & EnemyGunPose.InFront) != 0 ? 0.1f : 0.05f;
                        stack.sprite.UpdateZDepth();
                        stack.lastSlot = slot;
                    }
                }
                stack.controller.gameObject.SetActive(showNode);
                foreach (Renderer renderer in stack.gunDrawn) if (renderer != null) renderer.enabled = showGun;
                foreach (Renderer renderer in stack.handDrawn) if (renderer != null) renderer.enabled = showHand;
                if (stack.handTransform == null) continue;
                if (stack.handAnchor != null && stack.handAnchor.gameObject.activeSelf)
                    stack.handTransform.position = BraveUtility.QuantizeVector(stack.handAnchor.position, 16f);
                else
                {
                    stack.handTransform.localPosition = stack.handRestPosition;
                    for (int n = 0; n < stack.handDrawn.Length; n++)
                        if (stack.handDrawn[n] != null) stack.handDrawn[n].enabled = false;
                }
                // 原生 `LateUpdate` 末句：两条分支之后都 `sprite.UpdateZDepth()`（`PlayerHandController.cs:88`）。
                if (stack.hand != null) stack.hand.UpdateZDepth();
            }
        }

        private void ApplyReplicaWeaponStack(ReplicaStackView view, bool gunVisible, bool handVisible)
        {
            AIShooter shooter = view.shooter;
            if (shooter == null) return;
            // 枪 + 枪描边：原生 `AIShooter.UpdateGunRenderers` 的最后一句就是 `CurrentGun.ToggleRenderers`
            // （`decompiled/AIShooter.cs:372-378`、`decompiled/Gun.cs:1780-1785`：mesh renderer + 描边）。
            Gun gun = shooter.CurrentGun;
            if (gun != null) gun.ToggleRenderers(gunVisible);
            CacheGunRenderers(view, gun);
            // 手：副本的 `PlayerHandController` 被冻结，`LateUpdate` 永不执行，`ForceRenderersOff`
            // 对副本完全无效，所以直接贴 renderer（与 `PlayerHandController.ToggleRenderers` 同效）。
            List<PlayerHandController> attached = AttachedReplicaHands(shooter);
            if (attached != null && attached.Count != view.handCount)
            {
                view.hands = BuildReplicaHands(attached, view);
                view.handCount = attached.Count;
            }
            for (int i = 0; i < view.hands.Length; i++)
            {
                ReplicaHand hand = view.hands[i];
                if (hand.renderer != null) hand.renderer.enabled = handVisible;
                for (int n = 0; n < hand.outlines.Length; n++)
                    if (hand.outlines[n] != null && hand.outlines[n].renderer != null)
                        hand.outlines[n].renderer.enabled = handVisible;
            }
        }
        private static List<PlayerHandController> AttachedReplicaHands(AIShooter shooter)
        {
            if (shooter == null || AiShooterHandsField == null) return null;
            try { return AiShooterHandsField.GetValue(shooter) as List<PlayerHandController>; }
            catch (Exception) { return null; }
        }
        private ReplicaHand[] BuildReplicaHands(List<PlayerHandController> attached, ReplicaStackView view)
        {
            List<ReplicaHand> hands = new List<ReplicaHand>(attached.Count);
            for (int i = 0; i < attached.Count; i++)
            {
                PlayerHandController hand = attached[i];
                if (hand == null) continue;
                ReplicaHand entry = new ReplicaHand();
                entry.controller = hand;
                entry.restPosition = hand.transform.localPosition;
                entry.renderer = hand.renderer;
                // 手的描边：原生在**这只手自己的 `Start`** 里建（`decompiled/PlayerHandController.cs:31-38`：
                // `SpriteOutlineManager.AddOutlineToSprite(base.sprite, Color.black, OUTLINE_DEPTH)`，常量在 `:13`），
                // 而副本的 `Start` 永不执行（组件在 `Start` 之前被禁用：Mod.cs 的 replica 冻结段），
                // 于是同一具副本上出现"枪有描边（`AIShooter.Initialize` 在 Awake 里建的，
                // `decompiled/AIShooter.cs:577`）、手没有"的不对称 —— 创建那一刻的层级转储就是
                // `… Magnum … BraveOutlineSprite<-Magnum[rendered=True] BulletManHand(Clone)[rendered=True]`（手下面没有 outline）。
                // 那一族也是 twins 层级判据唯一的红点：`TWINS-VISUAL-GAP … node=/BulletBroHand(Clone)/BraveOutlineSprite`。
                //
                // **上一版为什么零效果（本轮的教训）**：判"有没有描边"用的是返回数组的长度 ——
                // 而 `SpriteOutlineManager.GetOutlineSprites` 在**没有描边**时返回的**不是空数组**，
                // 它无条件 `return array;`，而那个数组是 `new T[4]`、没用到的位置全是 null
                // （`decompiled/SpriteOutlineManager.cs:104-124`；只有 `Find("BraveOutlineSprite")` 命中
                // 才走 `new T[1]`）。于是 `.Length == 0` 永远为假 ⇒ `AddOutlineToSprite` 一次都没被调到，
                // 而且因为整段包在 try/catch 里，连异常都没有 ⇒ 全跑零效果、日志里也看不出来。
                // 现在改用**原生自己的存在判据** `SpriteOutlineManager.HasOutline`（`AddOutlineToSprite`
                // 内部判的也是它，`decompiled/SpriteOutlineManager.cs:38-47`）。
                try
                {
                    bool created = false;
                    // 目标 sprite 必须真的解析到了才建描边：`AddOutlineToSprite` 会把**目标自己的**
                    // collection/spriteId 拷进描边精灵（`decompiled/SpriteOutlineManager.cs:160-166`），
                    // 目标没有 sprite 时那条路会得到一块没有 geometry 的"描边"（用户实机报的
                    // "黑色剪影/黑块"里最容易混进来的一种）。主机的枪/手描边是在同一份 prefab 上、
                    // 由原生用同一个 API 建的，所以副本这里只补"解析正常"的那些，不做任何推测性创建。
                    bool spriteResolved = hand.sprite != null && hand.sprite.Collection != null && hand.sprite.spriteId >= 0;
                    if (spriteResolved && !SpriteOutlineManager.HasOutline(hand.sprite))
                    {
                        SpriteOutlineManager.AddOutlineToSprite(hand.sprite, Color.black, ReplicaHandOutlineDepth);
                        visualState.replicaHandOutlinesCreated++;
                        created = true;
                    }
                    entry.outlines = spriteResolved ? SpriteOutlineManager.GetOutlineSprites(hand.sprite) : NoOutlineSprites;
                    if (entry.outlines == null) entry.outlines = NoOutlineSprites;
                    if (visualState.replicaHandOutlineLogged < ReplicaHandOutlineLogCap)
                    {
                        visualState.replicaHandOutlineLogged++;
                        // 一行证明"补上了、且挂在比较器看得见的层级上"。fixture 的节点路径是相对
                        // AIActor 根拼的（`BossCaseNodePath`，`tests/FourPlayerBossCasesScenario.cs:602-615`），
                        // 这里按同一套拼出来对照。
                        if (verboseLogs || !created)
                            LogBoth("replica hand outline id=" + view.id + " hand=" + ReplicaNodePath(view.actor, hand.transform)
                                + " child=" + ReplicaOutlinePath(view.actor, entry.outlines)
                                + " created=" + (created ? 1 : 0)
                                + " sprites=" + CountOutlineSprites(entry.outlines));
                    }
                }
                catch (Exception e)
                {
                    entry.outlines = NoOutlineSprites;
                    LogBoth("replica hand outline failed id=" + view.id + ": " + e.GetType().Name + " " + e.Message);
                }
                hands.Add(entry);
            }
            return hands.Count == 0 ? NoHands : hands.ToArray();
        }
        private static int CountOutlineSprites(tk2dSprite[] sprites)
        {
            if (sprites == null) return 0;
            int count = 0;
            for (int i = 0; i < sprites.Length; i++) if (sprites[i] != null) count++;
            return count;
        }
        // 与 fixture 的 `BossCaseNodePath` 同构：从 actor 根往下拼 "/a/b"。
        private static string ReplicaNodePath(AIActor actor, Transform node)
        {
            if (node == null) return "?";
            Transform root = actor != null ? actor.transform : null;
            if (root == null || node == root) return "/";
            System.Text.StringBuilder path = new System.Text.StringBuilder();
            Transform walk = node;
            int guard = 32;
            while (walk != null && walk != root && guard-- > 0)
            {
                path.Insert(0, "/" + walk.name);
                walk = walk.parent;
            }
            return path.Length == 0 ? "/" : path.ToString();
        }
        private static string ReplicaOutlinePath(AIActor actor, tk2dSprite[] outlines)
        {
            if (outlines == null) return "-";
            for (int i = 0; i < outlines.Length; i++)
                if (outlines[i] != null) return ReplicaNodePath(actor, outlines[i].transform);
            return "-";
        }
        // 诊断：这一具副本此刻的武器 renderer 是否亮着（枪优先，其次第一只手）。只在视图解析时读一次，
        // 用来在日志里留下"插件接手之前原生把武器留成了什么状态"。
        private static bool ReplicaWeaponsRendered(ReplicaStackView view)
        {
            try
            {
                AIShooter shooter = view.shooter;
                if (shooter == null) return false;
                Gun gun = shooter.CurrentGun;
                tk2dBaseSprite gunSprite = gun != null ? gun.GetSprite() : null;
                if (gunSprite != null && gunSprite.renderer != null) return gunSprite.renderer.enabled;
                List<PlayerHandController> hands = AttachedReplicaHands(shooter);
                if (hands != null && hands.Count > 0 && hands[0] != null && hands[0].renderer != null)
                    return hands[0].renderer.enabled;
            }
            catch (Exception) { }
            return false;
        }
        // 权威端会用「正在播这段动画」当藏枪窗口的那几处，把 clip 名从副本**自己**的组件字段读出来。
        // 权威端与副本是同一份 prefab，所以这些名字与权威端实际播的完全一致。
        private static string[] ResolveHeldWeaponClips(AIActor actor, bool bulletBro)
        {
            List<string> clips = null;
            BroController bro = actor.GetComponent<BroController>();
            if (bro != null)
            {
                AddHeldWeaponClip(ref clips, bro.enrageAnim);
                AddDirectionalHeldWeaponClips(ref clips, actor.aiAnimator, bro.enrageAnim);
            }
            // 双子：`DoIntro` 在两具身上都播 "intro"，而枪/手正是在这段 clip 播放期间被按着
            // （`decompiled/BulletBrosIntroDoer.cs:142/145` + `:148-155`）。这段窗口**只有** clip 能表达：
            // 那个 doer 只挂在一具身上，而另一具连 `GenericIntroDoer` 都没有（`intro=0`）⇒
            // `EtgMultiplayerBosses.cs:87-89` 对它读到 `intro == null`，bit0 恒 0（见文件头甲(1)）。
            if (bulletBro)
            {
                AddHeldWeaponClip(ref clips, BulletBrosIntroClip);
                AddDirectionalHeldWeaponClips(ref clips, actor.aiAnimator, BulletBrosIntroClip);
            }
            BehaviorSpeculator speculator = actor.behaviorSpeculator;
            if (speculator != null && speculator.AttackBehaviors != null)
                for (int i = 0; i < speculator.AttackBehaviors.Count; i++)
                    CollectHeldWeaponClips(speculator.AttackBehaviors[i], ref clips);
            return clips == null ? NoHeldWeaponClips : clips.ToArray();
        }
        private static void CollectHeldWeaponClips(AttackBehaviorBase attack, ref List<string> clips)
        {
            if (attack == null) return;
            BulletBroRepositionBehavior reposition = attack as BulletBroRepositionBehavior;
            if (reposition != null)
            {
                // `decompiled/BulletBroRepositionBehavior.cs:216-241`：Priming/Charging 藏枪，回到 Idle 才恢复。
                if (reposition.HideGun)
                {
                    AddHeldWeaponClip(ref clips, reposition.primeAnim);
                    AddHeldWeaponClip(ref clips, reposition.chargeAnim);
                    AddHeldWeaponClip(ref clips, reposition.hitAnim);
                }
                return;
            }
            SpawnReinforcementsBehavior reinforcements = attack as SpawnReinforcementsBehavior;
            if (reinforcements != null)
            {
                // `decompiled/SpawnReinforcementsBehavior.cs:135-141/241-247`：召唤期间藏枪。
                if (reinforcements.HideGun) AddHeldWeaponClip(ref clips, reinforcements.DirectionalAnimation);
                return;
            }
            IAttackBehaviorGroup group = attack as IAttackBehaviorGroup;
            if (group != null)
                for (int i = 0; i < group.Count; i++)
                    CollectHeldWeaponClips(group.GetAttackBehavior(i), ref clips);
        }
        private static void AddHeldWeaponClip(ref List<string> clips, string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (clips == null) clips = new List<string>(4);
            if (!clips.Contains(name)) clips.Add(name);
        }
        // PlayUntilFinished uses an authored directional name; MsgEnemySnap carries the resolved
        // root clip. Expand every direction so e.g. BroController.enrageAnim="enrage" also matches
        // the actual root clip "anger" on the client. Both peers load the same prefab animation data.
        private static void AddDirectionalHeldWeaponClips(ref List<string> clips, AIAnimator animator, string authored)
        {
            if (animator == null || string.IsNullOrEmpty(authored)) return;
            try
            {
                List<AIAnimator.NamedDirectionalAnimation> named = animator.OtherAnimations;
                if (named == null) return;
                for (int i = 0; i < named.Count; i++)
                {
                    AIAnimator.NamedDirectionalAnimation item = named[i];
                    if (item == null || item.anim == null || item.anim.Type == DirectionalAnimation.DirectionType.None
                        || !string.Equals(item.name, authored, StringComparison.OrdinalIgnoreCase)) continue;
                    for (int angle = -180; angle <= 180; angle += 15)
                    {
                        DirectionalAnimation.Info info = item.anim.GetInfo((float)angle);
                        if (info != null) AddHeldWeaponClip(ref clips, info.name);
                    }
                    return;
                }
            }
            catch (Exception) { }
        }
        private static bool ReplicaClipHoldsWeapons(ReplicaStackView view, string clipName)
        {
            string[] held = view.heldWeaponClips;
            if (held.Length == 0 || string.IsNullOrEmpty(clipName)) return false;
            for (int i = 0; i < held.Length; i++)
                if (string.Equals(held[i], clipName, StringComparison.Ordinal)) return true;
            return false;
        }
        // 与 `ApplyEnemyBodyFrame` 同一套边界检查：clip 下标来自线上，越界就如实返回空而不是抛。
        private static string ReplicaClipName(ReplicaStackView view, EnemyState st)
        {
            tk2dSpriteAnimator animator = st.animator != null ? st.animator : view.animator;
            if (animator == null || animator.Library == null || animator.Library.clips == null) return null;
            if (st.clipIndex < 0 || st.clipIndex >= animator.Library.clips.Length) return null;
            tk2dSpriteAnimationClip clip = animator.Library.clips[st.clipIndex];
            return clip != null ? clip.name : null;
        }
        // 复制的「开场序列是否在跑」这一位（`EtgMultiplayerBosses.cs` 的 `BossFrame.flags` bit0）。
        // 只在帧还新鲜时采信（与该文件的客户端路径同一个 3 秒窗口）：帧停了就以"不可打"为准，
        // 不能让一个过期位把枪一直按着。双子不走这一位：对 Shades 它恒为 0（那具没有
        // `GenericIntroDoer`，`EtgMultiplayerBosses.cs:87-89`），对 Smiley 它比"枪被按着"那段偏宽
        // （清位在 `GenericIntroDoer.cs:875`，而枪在 `BulletBrosIntroDoer.cs:159-163` 就恢复了）。
        private bool ReplicaBossIntroRunning(int id)
        {
            if (Time.unscaledTime - bossReceivedAt > 3f) return false;
            BossFrame frame;
            return bossFrames.TryGetValue(id, out frame) && (frame.flags & 1) != 0;
        }
        private void PruneReplicaStackViews(float dt)
        {
            visualState.replicaStackPruneTimer -= dt;
            if (visualState.replicaStackPruneTimer > 0f) return;
            visualState.replicaStackPruneTimer = 2f;
            visualState.scratchReplicaStackIds.Clear();
            foreach (KeyValuePair<int, ReplicaStackView> kv in visualState.replicaStackViews)
                if (!enemyStates.ContainsKey(kv.Key)) visualState.scratchReplicaStackIds.Add(kv.Key);
            for (int i = 0; i < visualState.scratchReplicaStackIds.Count; i++)
                visualState.replicaStackViews.Remove(visualState.scratchReplicaStackIds[i]);
            // 兜底扫一遍 `AllBros`：`ResolveReplicaStackView` 只负责主机 SPAWN 建出来的那些镜像，
            // 而本地生成、被 `OnEnemyEnabled` 客户端分支流放到 (500,500) 的那一具同样在 Awake 里
            // 注册过。两具都该摘掉。
            int removed = UnregisterReplicaBros();
            if (removed > 0) visualState.replicaBrosUnregistered += removed;
        }

        private void ClearReplicaStackViews()
        {
            visualState.replicaStackViews.Clear();
            visualState.scratchReplicaStackIds.Clear();
            visualState.replicaStackPruneTimer = 0f;
        }
        // 客户端 `StaticReferenceManager.AllBros` 里只该留下"真正在场上的一对兄弟"——而客户端本来就没有
        // 真正的兄弟：活体一律是插件自己冻结出来的复制体（主机 SPAWN 建的镜像，或本地生成被流放的那具）。
        // 判定用"`AIActor` 组件被禁用"这一条：插件两种复制体都禁用了原生组件，而真正的 Boss（只可能出现在
        // 主机侧或包体装配路径上）组件是启用的。倒序遍历、边删边扫，不分配。
        private int UnregisterReplicaBros()
        {
            List<BroController> bros = StaticReferenceManager.AllBros;
            if (bros == null || bros.Count == 0) return 0;
            int removed = 0;
            for (int i = bros.Count - 1; i >= 0; i--)
            {
                BroController bro = bros[i];
                if (bro == null) continue;
                AIActor actor = bro.aiActor;
                if (actor == null || actor.enabled) continue;
                bros.RemoveAt(i);
                removed++;
            }
            return removed;
        }
    }
}
