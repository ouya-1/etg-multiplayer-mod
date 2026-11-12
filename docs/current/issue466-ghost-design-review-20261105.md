# #466：幽灵模式 S0 设计复核

## 当前接收（2026-11-12）

已随PR833合入并关闭#466/原PR468，保11/11(+0)仅设计，不是S1–S5或实机通过；#469也已按静态/构建口径关闭。Git外方案未改，历史BLOCKED保留。

当前进度：已勾 11/11（本轮 +0），仅原设计交付。原PR468正常融合PR831/main为`501e7101`，本专题原71行保持，旧状态摘要冲突保现行；本轮没有重跑历史UnityPy/Cecil或重新核T1–T9全部源引用。设计给后续#469/S2等独立产品票作约束，不将合入文档当S1–S5实现或运行期通过。旧#414工具BLOCKED保为历史，现已接受TEMP-only构建入口不会反向改写旧失败。独立文档范围/历史与当前口径已限定confirmed（[记录](evidence-ghost469-20261112/current-r1/document-verification.md)），待随S2正常合入，关闭设计交付票和原重复PR，不关闭幽灵整体父范围；不实机/写档/部署/发行/WINDOW，不改Git外原设计文件。下文保持open等仅原阶段口径。

## 原S0记录

本轮只交设计，不实施 S1–S5。Issue #466 与文档 PR 保持 open；静态结论不是功能、像素或原生验收。用户 P1–P8 保留，未发现这些产品边界互相矛盾。

## 基线与输入

- 独立 worktree 基线 `ee6c8564923c34dfee0ddbdba784dc857d8d166b`，分支 `fix/466-ghost-design-review`。开场主树为 `2e58fd13`；期间 main 的 #93 夹具/专题更新不涉及本次 `src/` 或构建入口，已核差异，不覆盖他人工作。
- 设计原件实际在游戏父目录 `杂项/幽灵模式-最终方案.md`，不是 Git 根内；允许更新但不进入 Git。
- 读取本地与 origin/main 的当前入口、最新提交、52 张开放 Issue（50+2）、25 张开放 PR、3 个里程碑；相关 #413/#414 正文及全部评论、#7 恢复正文/评论已读。评论接口忽略分页参数，改为一次读取后本地分段，不把同一批重复响应当新页。
- `decompiled/` 未纳入当前 CodeGraph 索引，直接只读原生源；`src/` 用 CodeGraph 查询，没有 sync、索引重建或数据库直读。

## 产品边界逐项复核

| 项 | 结论与证据 | 实施约束 |
|---|---|---|
| P1 倒地期间存在、救起回角色 | 可实现；阶段见 `src/EtgMultiplayerLifecycle.cs:324`，本地成功恢复后才清 downed 见 `src/EtgMultiplayerLifecycle.cs:767` | 幽灵清理进现有恢复点，不另建复活通道，不先清本地倒地再假称身体已恢复 |
| P2 无敌、不被追击/选中 | 原生伤害排除 `IsGhost`：`decompiled/HealthHaver.cs:608`；原生选活人见 `decompiled/GameManager.cs:1124`；远端目标资格见 `src/EtgMultiplayerTargets.cs:64` | 保持 HP/倒地标志，不为移动先加血；灰色不是目标资格判据 |
| P3 不计存活、无人存活才失败 | 原生 living 排除 ghost：`decompiled/GameManager.cs:629`；多人全灭按已连接槽位倒地判定：`src/EtgMultiplayerLifecycle.cs:371` | 保留现有全灭/结算；不把可移动幽灵当恢复者 |
| P4 非致死、不计击杀 | 原始伤害比较不足，见下表 T8；归属入口见 `src/EtgMultiplayerCombat.cs:383`、`src/EtgMultiplayerCombat.cs:1054` | 最终 HP 减法不得致死；幽灵不写死亡归属、不清存活者既有归属 |
| P5 禁 Blank/主动道具 | ghost 的 Shoot/UseItem/Blank 都会调 `DoGhostBlank`：`decompiled/PlayerController.cs:8086`；道具 `Use` 无统一 ghost 条件：`decompiled/PlayerItem.cs:292` | 不能只挡 ForceBlank 的同步 postfix；输入与真实使用入口都需可读阻断/计数 |
| P6 不穿墙 | 原生 ghost 保留 tile/其他碰撞，只忽略敌人层：`decompiled/PlayerController.cs:4672` | 不整体关碰撞；秘密/未探索限制在移动提交前处理，不传送回拉 |
| P7 倒地瞬间速度 ×1.5 | 原生正常移动还含非战斗倍率与 movement modifiers：`decompiled/PlayerController.cs:1725`、`decompiled/PlayerController.cs:1751` | 冻结倒地时的正常移动能力标量，不用静止/击退的 Velocity 长度；ghost 不再次叠加非战斗倍率，不写角色永久 stat |
| P8 原模型灰染、地图尸体+幽灵两点 | 本体可复用；原生会选 `ghost_idle*` 而不是普通角色 idle/run：`decompiled/PlayerController.cs:6553`；地图见 T7 | 保持角色既有 collection/服装/动画资产，染灰，不新画精灵、不新增可操控玩家实体；尸体/地图对象只做表现 |

## T1–T9 复核表

| 项 | 结论 | 原生与仓库证据 | 原假设 → 新做法 / 影响面 |
|---|---|---|---|
| T1 `IsGhost` / `BecomeGhost` 足够 | **需改** | `decompiled/PlayerController.cs:4664` 只改 ghost/碰撞/渲染/输入；corpse 在 `decompiled/PlayerController.cs:4653` 的 `HandleCoopDeath`，该链先在 `decompiled/PlayerController.cs:4620` 重置装备。当前 mod 在 `src/EtgMultiplayerLifecycle.cs:678` 锁输入/击退并每拍在 `src/EtgMultiplayerLifecycle.cs:1393` 清速度。原生 `decompiled/PlayerController.cs:1623` 的 falling 提前返回仍在；ghost 还有 `decompiled/PlayerController.cs:2248` 的本机双人相机回拉 | 复用 `IsGhost` 的身份/免伤语义，但不调用完整原生死亡链；在现有倒地入口只接所需原生字段，先复用 #413 的实际坑收尾，再解本票自己的移动锁。固定 corpse 用现成原生素材，不造第二个 PlayerController；原角色动画选择与原生双人相机束缚需窄接线。影响 S1、S3、S5 |
| T2 改两灰色字段 | **需改**（字段机制成立） | 两字段私有 `UnityEngine.Color`：`decompiled/PlayerController.cs:502`、`decompiled/PlayerController.cs:504`；实际 Assembly-CSharp 用 Cecil 只读元数据确认同名/类型/私有性。逐帧写色在 `decompiled/PlayerController.cs:2246`；`FlatColorOverridden` 条件只在非 ghost 分支 `decompiled/PlayerController.cs:2213`。普通 Blank 会留下 0.5s 冷却：`decompiled/PlayerController.cs:5437`。mod 原灰 tint 在 `src/EtgMultiplayerLifecycle.cs:698` | 不假定进入时 cooldown 恒 0，不用 FlatColorOverridden 阻止 ghost 写色。两个端点取同一共享灰色值，不新增呼吸动画；原生字段只在入口解析，退出恢复其原值。影响 S1 |
| T3 保留描边 | **成立（静态机制）** | 原生删除见 `decompiled/PlayerController.cs:4679`；原生按角色描边恢复见 `decompiled/PlayerController.cs:2546`；远端已有描边创建/复用见 `src/EtgMultiplayerMod.cs:5255` | 保留既有描边，不额外复制一种 outline 系统。“灰色一定糊、蓝色不用描边”没有像素证据，删除这种已证口吻；可读性仍 unverified。影响 S1 |
| T4 远端复制跳过 ghost 即可 | **需改** | `src/EtgMultiplayerMod.cs:5533` 每帧复制 Override/Flat；`src/EtgMultiplayerMod.cs:5587` 写收到的 Flat；之后 `src/EtgMultiplayerMod.cs:5271` 的呈现 tick 又在 `src/EtgMultiplayerPlayerPresentation.cs:260` 写 0.65 灰顶点 tint。远端 PC 已剥离：`src/EtgMultiplayerMod.cs:5370`。原生气化属性名见 `decompiled/PlayerController.cs:1197` | 不整条跳过状态色复制。ghost 的最终材质写入选择共享灰色、解除旧状态覆盖，并从 life 推导 `_SpecialFlags.x`；同一呈现点避免再次乘旧倒地灰 tint。救起后自动回现有状态色复制。颜色字段仍复用原通道，shader/像素效果待实机。影响 S1 |
| T5 复活直接走 `CoopResurrectInternal` | **错** | 私有协程 `decompiled/PlayerController.cs:2495` 含 ForceBlank `:2499`、FullHeal `:2529`、机器人 6 甲 `:2532`、整表 hide overrides 清空 `:2550`、本机另一玩家重算 `:2570`。当前路径是 `src/EtgMultiplayerLifecycle.cs:790`，保留 1HP/至少2甲与2秒无敌，并调用 #413 `src/EtgMultiplayerLifecycle.cs:842`。重连也调用该恢复点：`src/EtgMultiplayerRecoveryCompletion.cs:253` | 以原生复位组为参照，扩展已有 `RestoreCoopPlayerNative` 的 ghost 退出，不调用整协程；补 IsGhost/shader/敌人层忽略/ghostliness/影子/染色，保留 #413 与装备语义。恢复 snapshot 的 CurrentGun 是 ghost 下为 null 的视图（原生 `:723`），不能被既有 `src/EtgMultiplayerRecoveryCompletion.cs:141` 误当所有权丢失；改对实际 inventory gun 的现有观察，不新增自证 guard。影响 S1、S5 |
| T6 `hasEverBeenVisited` 并集 + `IsSecretRoom` | **错** | `decompiled/Dungeonator/RoomHandler.cs:294` 在 OBSCURED/REOBSCURED 清 false，仅 VISITED 置 true，CURRENT 不置位，且没有玩家归属。开过的秘密房 `decompiled/Dungeonator/RoomHandler.cs:399` 返回非秘密；永久身份见 `decompiled/Dungeonator/RoomHandler.cs:407`。Primary ghost 仍会在 `:530` 揭示，`PlayerInCell :802` 强制揭示；`decompiled/Minimap.cs:557` 也可揭示。mod 已有存活占用入口 `src/EtgMultiplayerRooms.cs:463`，但 `src/EtgMultiplayerRooms.cs:629` 的可见位不是访问历史 | 主机按实际非 ghost 准入累积本层已探索房间（含当前房），ghost 自身不扩充；历史不因访客后来倒地或视觉 reobscure 遗失。用 WasEverSecretRoom/原生 SECRET 房型排除已打开秘密房；移动边界挡禁区，并隔离自身 PlayerEnter/PlayerInCell/Deflag 的揭示来源，不挡正常队友揭示。0x74 加独立访问位，必须改 mask/升协议，不能声称“仅弹幕需协议变化”。不增加局部探索玩法。影响 S3 |
| T7 mod 标记层直接复制第二点 | **需改** | 原生按 AllPlayers 建标记，却仅用索引0/1：`decompiled/Minimap.cs:469`、`:483`；HP为0即隐藏 `:500`。mod 只遍历 remotePlayers，见 `src/EtgMultiplayerMinimap.cs:50`、`:64`；每slot仅一个字典对象 `:33`。life anchor 已有 `src/EtgMultiplayerLifecycle.cs:1287`，但救援找人 `:1004`、收 pulse `:1088`、持续 `:1181`、HUD `:1499` 都读当前移动位置 | 本地 ghost 与远端均覆盖：固定 corpse 标记读 life.anchor，移动标记读本体 pose；救援目标四条路径改读固定尸体锚点，救援者仍读本人当前位置。尸体可见性跟尸体，不借移动 ghost 的 renderer。救起删 corpse、移动点回常规点；换层/断线/结算按各自生命周期回收，删除“全灭销毁但真死保留”的矛盾句。不新增地图位置包。影响 S3、S1、S5 |
| T8 普通 prefab + ApplyDamage 前比0.1即非致死 | **错** | `decompiled/Projectile.cs:813` 即使不走 Gun，Owner 是 PlayerController 仍在 `:891` 自动加穿透/反弹；`decompiled/HealthHaver.cs:627` 有类型/总倍率，`:652` ModifyDamage，`:677` 必中杀、`:685` 按命中数、`:730` 量化；统计/死亡在 `:735` 后。当前归属回退见 `src/EtgMultiplayerCombat.cs:418`、`:438`，击杀写入 `:1064`。现有 prefab 解析见 `src/EtgMultiplayerPlayerShots.cs:310` | 选已静态核实的普通 Pea_Shooter 197 的 Pea_Projectile，不用协同674；shooter 单独记，不设 PlayerController Owner、不跑 PostProcessProjectile；只改克隆的伤害/速度/范围/尺寸/force/墙伤害。客机只意图/表现，主机结算；在原生最终伤害边界（`:699`）比较最终 damage 与量化/夹取后的 HP，失败 return，不置0后继续，不临时改 minimumHealth、不事后回血。显式不进入 ghost 的归属回退/死亡归属写入。专用 shot 家族包含射击/表现/终点/结果，不直接借普通 pendingEnemyHits 的ACK。正常原生 Boss 回调不被静默抑制。影响 S4 |
| T9 断线/重连/换层统一视为救起或全灭 | **需改** | 显式离局/超时保席不同：`src/EtgMultiplayerSession.cs:910`、`:955`；重连保持 hostDown 的0HP：`src/EtgMultiplayerRecoveryCompletion.cs:222`。换层 `src/EtgMultiplayerLifecycle.cs:1433` 会救起，但不是所有slot都立刻得到 Alive/FloorLoad。断流显示还受 `src/EtgMultiplayerMod.cs:226`、`:5139` 的既有宽限控制。life 记录 `src/EtgMultiplayerLifecycle.cs:1252` 与 vitals 核心 `src/EtgMultiplayerVitals.cs:408` 都不含倒地速度 | 四场景分开：显式离局回收；普通丢链依已检测超时，不声称丢线瞬间可知，不免费复活；同身份重连按主机 down/复活事实重建；换层结束旧episode并明确 FloorLoad；全灭只按存活集合结算。倒地锚点/冻结速度在网络倒地报告和life记录携带，不能重连时用当前stat冒充；保现有楼层检查点续局，不新增主机迁移、不改存档格式。影响 S1、S5 |

## prefab 与非致死补证

UnityPy 只读原版 bundle：普通 `Pea_Shooter` 的 PickupObjectId 为 **197**；`Pea_Shooter_Synergy` 为674。197 的 `singleModule.projectiles[0]` 是 `Pea_Projectile`，根组件仅 Transform/SpeculativeRigidbody/Projectile；子级 Sprite 仅 Transform/MeshFilter/MeshRenderer/tk2dSprite，light 为 Transform/Light/ObjectHeightController/TimedObjectKiller，未见穿透/分裂等组件。原始 damage=4、speed=20、range=20、force=3、damagesWalls=true，已读取的 Poison/Speed/Charm/Freeze/Fire/Stun/Bleed/Cheese 开关均 false，onDestroyBulletScript 空。克隆后必须把 force 置0、墙伤害置false；本票弹体表现只复用Sprite，不携带light子级。range 不得仍让18速弹在1.5秒前因20距离到期；原 prefab 不改。运行时实例和委托仍按 S4 核，不把静态层级记录当运行期全量通过。

独立只读核验确认：最终 HP 门不能仅放 ModifyDamage 尾，后面还有必中杀/按命中数/量化。`:699` 可在原生减血及像素统计前拒绝后续伤害；但此前 ModifyDamage、DPS预算、crest/护甲已可能发生，故**不承诺“整次所有副作用归零”**。另由主审核实 `decompiled/HealthHaver.cs:247` 的Armor setter及`:288`的存活条件：0HP只剩甲的对象虽IsAlive，不能进ghost伤害，否则`:691`的耗甲可先变为IsDead。主机命中入口只排这种不满足HP伤害前提的目标，最终门仍负责后续伤害变换，不增加第二层网络解析。无 PlayerController Owner 也不会阻止 `decompiled/HealthHaver.cs:739` 向所有玩家发伤害通知。原“非致死 ⇒ 不触发任何 Boss 分段/回调”错误，新设计保留正常受害者回调，禁的是 ghost 自己发分段提交/击杀归属；连带致死仍 unverified。静态 hook 位置不当作 Harmony 实际安装通过。

## 设计变更与顺序

设计稿已按表中的“原假设 → 新做法”改正，不增加新玩法：

1. 选取原生 ghost 的必要状态，而非完整原生死亡/复活协程；补实际移动锁、falling、原角色动画、独立相机窄接线。
2. 一处灰值、两个插值端点同灰，修正 FlatColorOverridden 口径；保描边，但像素可读性待实机。
3. 固定尸体锚点覆盖救援与地图，移动 ghost 不再带走救援目标。
4. 主机维护真正的非 ghost 访问历史，永久秘密身份排除；0x74 的访问位需协议变化。
5. 最终伤害判定与明确的无 ghost 击杀归属；普通197弹克隆，不把 Owner=PlayerController 当绕开武器链。
6. 倒地速度/锚点需真正网络携带；不复用不含该信息的恢复核心、不新增存档写入。
7. 不再许诺无任何 Boss 回调/断线瞬时感知；保正常受害者机制及既有楼层续局。

后续顺序改为 **S2 → S3 → S1 → S4 → S5**：先挡原生 ghost Shoot/UseItem 触发的 Blank，再接探索边界/固定救援锚点，之后才解锁移动 ghost。S1 包含进入/退出的最小恢复闭环及 P6/P7；S5 补完整边界验证，不能把 S1 新增状态的基本退出拖到最后。本轮不同时开五步、不修改它们的代码。

## 验证与交叉

- 已完成：原生/仓库源逐条复核；实际程序集两个灰色字段的 Cecil 元数据只读核验；UnityPy 普通弹 prefab 静态读取；独立 T8 反证核验。
- 编译/PlanOnly：**未执行，BLOCKED**。当前 main `tools/build_review_candidate.ps1:124` 固定 local 结果目录，`:466` 取旧身份，`:672`/`:715` 即使 PlanOnly 仍写 local。#414 / 开放 PR417 已有工具候选，本轮不改他人票、不合并、不换入口绕过旧门。
- 未触碰另一会话的 #93 源文件/专题、它的构建/夹具输出或任何进程；与同步审计会话共读 Lifecycle/Mod/Rooms/Combat/Minimap/RecoveryCompletion，不改其分支/票。相关源无 tracked dirty hunk；后续同文件变脏时按用户规则只开 blocked 票，不写代码。
- 本轮无游戏/Steam启动或停止、无探针、无正式插件部署、无存档读写/复制/迁移/删除、无共享 build/product-compile.rsp/local 写入；只读查询不执行游戏程序集。未使用 WINDOW，不给N/T倒填依据。
- 临时区只有本票 API JSON 与纯静态读取脚本，结束清理；保留必要设计稿、专题报告和开放候选。主树未切换/提交；仅自有分支正常推送，不推 main。

## 当前进度

S0 清单 11/11：T1–T9 九项复核、设计变更同步、独立文档/边界交付。**当前进度：已勾 11/11（本轮 +11）**。这不是 S1–S5 功能验收，所有运行期项仍 unverified，票保持 open。

下一步先处理获准构建入口 #414/PR417 的前置，再单独做 S2。最值得首个实机窗验证的是“倒地后仍0HP、可移动但不入存活/选靶集合；救援始终指向固定尸体”，随后才看材质/输入/双标记与伤害链；本会话不执行该窗。
