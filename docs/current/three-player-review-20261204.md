# 12 月 3 日三人日志：独立三审

三端文件第 85 行标识 v0.388.8；当前对照为 `origin/main` 的 `f7915040`（v0.388.9 后文档提交）。未修改输入，未启动游戏，未用 WINDOW。本文区分原日志的观察、当前代码能走到的路径，以及需要新实机才能确定的归因。只查最近 50 个 Issue（含已关闭，不含 PR）。

| Issue / 批 | 原问题 | 三审结论及修复边界 |
|---|---|---|
| #2135 / 1 | Bug 1、2；附加场景、牢房、补车、小蛇笼 | 原生 `GameManager:2120` 加载过渡场景，`RoomHandler:3245` 在活动场景找/建 `_Rooms`。旧陷阱和隐藏房索引只扫 Dungeon 自己的场景，且晚到的陷阱和 FSM 也被单场景过滤。客机两份日志的 2724/2332 行均为八次放弃。`MineCartSeats:260` 本来就会全场找车，但查到已知车后又按缓存重找，连续空表会提前停止补位。`RoomChallengeTrapNearRoom:166` 在本地玩家靠近时已经放行，并非客机恒 false。NPC、GunSoul 及医生帐篷也需区分本层附加场景与其他场景。区别于 #2051 车载机枪、#2097 索引吞吐。 |
| #2136 / 1 | Bug 3；隐藏房、祭坛、金罐、双袋及同层 512 笔 | `Pickups:686` 和 `Currency:715` 两个拾取入口有交叉。主机 11055 行附近能看到个人掉落、收入及拾取提交；不能由此测出指数增长。主机拒收 22,397 条，客机分别 1,000 和 21,396 条，差一条。`HandleCoinAdopt:2662` **已解锁**，缺陷是同一个对象再次以新 token 申报。`RecoveryCoinAdoptTests:193` 明确保留旧裁决以防重铸；删最老键不是合法修复。保留 #2103 原钱包归属及 WorldLoot 的正常金币补扫。 |
| #2137 / 1 | Bug 4；二阶段机甲鼠、巫妖二/三阶段、直升机 | 三种 `EndIntro` 停止协程却不写完成位，主机 `BossAssemblyBehaviorPrefix` 各自等待该位。客机旧记录只显示约 1.2 秒的过场，不能证明所有局、所有阶段必现。直升机已存在部分放行；高级枪龙有独立收尾，不应用同一补丁。 |
| #2138 / 2 | Bug 7；受推物件的 `OnGrounded` | 再次落地会按旧位置对齐，客机收快照还有另一条对齐路径。原生 `GameManager:1036` 集中更新 `AllDebris`，小蛇 `BabyDragunJailController:52` 也遍历该表，不能仅由 `SetActive(false)` 推导一定推不动或看不到。`Pickups:739` 的 `reach-or-stale` 混合多个拒因，不是位置证据。`Pickups:1627` 已处理对象销毁后的撤回，不要重复结算。 |
| #2139 / 2 | Bug 8；小首领、地图传送 | 主机 48031/48034 行证明 Blockner 进入集结，`RoomHandler:3637` 检查普通共用门；不是 Faselier/Fuselier 或 Shadow Magician 的现场门状态证据。`RevealedOnMap` 不等于 `TeleportersActive`，原版仍有战斗、普通门等判据；不要用强行传送绕过这些条件。 |
| #2140 / 2 | Bug 9；原宝箱和底座怪 | `Environment:4228` 未找到壳可当成功，`MasteryHiddenFloor:5077` 在查找前登记已清理。#2047/#2067 虽已增加清理时机，这两处仍在。`kind=2` 是 Major，不是 Chest。无残影对象身份或像素记录，不可断言现场一定是箱壳。没有找到不总是还未生成，重复终态不能误删旁边的普通箱或底座；墙怪假墙是另一条路径。 |
| #2141 / 2 | 敌人副本三秒兜底 | `Mod:5543` 登记后即移出 `enemyStates`，`:5741` 又从该表查找；`:5620` 空表早退会跳过最后一只的待办。须防止编号或池对象重用误删，保留流式死亡、专用演出与尸体宽限。 |
| #2142 / 3 | Bug 5；中文拳击 HUD、菜单、暂停 | 拳击五组实际六次字体赋值；菜单/暂停各一处是复制字体，不是改默认字体。`dfLabel:164/691` 说明单写字体不更新 Atlas，语言变化时才成对更新。历史日志没有字体资源名、语言状态和像素，不可宣称当前版白块已实机复现。 |
| #2143 / 3 | Bug 6；奖励、中途加入、Ox、枪王任务 | 主机 37086 行为 1 钥匙 8 奖励；第四件（index=3）已偏出 ±30°。日志没有格类型或反弹轨迹，`winner=255` 不是撞墙证据。中途加入有初选安全基点但四类补给另加偏移。Ox 的 X/Y 来自主机，枪王任务位置来自掉落快照，均非硬编码；不能让客机独立吸附，也不能复活已丢失奖励。原生最近格选择需明示真实 FLOOR，不能将盖住的 PIT 当地板。 |
| #2144 / 4 | Bug 10；子弹人过去接弹 | `BossFinalBulletAgunimReflect1:63` 先 Fire 后设反射标志，首次快照有时序风险。首次租约查询没有统一 50 ms 门限；授权回放也不是重新扫剑弧。`ProjectileReflectionNative:1613` 恢复数值、记录逻辑归属，未迁移活体 Owner/Shooter。`AgunimReflectProjectile:75` 依赖活体归属；`PassiveReflectItem:95` 又用旧主人的位置决定回球方向，不能简单冒用主机。#2130 是另一个缓存/运动水位问题。 |
| #2145 / 4 | Bug 11；罪犯、猎人过去及连续切关 | Convict `:288` 可重新启用原生 AI，客机又拦截 TriggerSequence，存在端权竞争。`Mod:5651 → :3811` **已经**恢复 IsGone；持枪时跳过的是额外身体渲染器，不是主 sprite。`body/hittable` 不是物理或像素探针。Guide `Start` 会隐藏角色，但也初始化角色、狗和对白，不能整段抑制。客机在 `Floors:1127 → Mod:6483 → Bosses:2265` **已有 ClearPastScene**，且在装新描述符前；本项改为回归检查，不重复清理。原路线未到猎人过去。 |
| #2146 / 专项 | 鼠层 vitals 及 BulletBros、Convict、Soldier | 主机 36806 行 vitals=2161ms/窗口，37350/37370/37388 行为 2014/828/58ms。`Targets:213/341` 每 0.2 秒选目标，可能对未激活或未初始化刚体求 LOS；原生 `AIActor:1845` 可从 LosPoint 而非刚体中心出发，`PhysicsEngine:103` 的格子射线逐像素走完全程。vitals 汇总多个函数，未记录是哪只敌人、射线起止或调用次数。不能把 200ms 写作单次卡住 200ms，也不能为此无条件禁止正常大房间远距追击。 |

四项旧误报不建修复单：Scoreboard 只取字体信息；PastScene 两处只写文本；Soldier 走已接管的 Marine 导演；持枪/手部节点是副本子对象。不要把旧结论改写为新实机通过。

## 2026-12-04 复检修复 R2 候选

基线 `31da71f3`，分支 `fix/3p-review-followups-r2`。本轮按复检任务只处理 R1–R5 与 M-b/c/d/f/g；仅本地提交，不合并、不推送、不部署、不启动游戏。关联 #2136（协议注释）、#2137（入场帧计数）、#2140（mimic 来源）、#2143（拳击与 NPC 奖励）。旧勾选、失败与实机缺证保留，未用 WINDOW。

- R1/R5：所有落点先解析完再生成；无合法 FLOOR 时结算、解坑、隐藏等待 HUD 与终态广播照常完成，发奖保持 pending，以 unscaledTime 每 0.35 秒重试，暂停不推进。缓存只在 Dungeon.data 与目标房间有效后写入；拳击 fallback 也必须属于目标房间。
- R2：无 FLOOR 只延迟枪王地面奖品，恢复事务其余状态仍提交；pending 随原任务保存，恢复 tick 每 0.35 秒重试，30 秒或离层告警放弃。回滚、NPC销毁、任务替换及房间清理均显式处理待发项。独立复核发现提交后的 `ApplyPickupState` 异常会留下活物并重试复制，已用原 finally 清理该件奖品并告警终止，异常仍向原调用方报告；注入该失败的行为测试与负控验证无活物、无 pending、无重复。
- R3/R4：actor/资源为空或 collider 未就绪保留 birth；终态只在真正清壳后完成。取消 512 截断，非终态且无实体时不查询 prefab；每 0.25 秒轮转维护，强制资源加载最多 8 项，持续失败不阻塞后续候选。墙 mimic 仍走原有墙体生命周期。
- M-c/d：运行时清理记录已结算未发奖告警；新局开始前尝试发完上一局，仍不可用则明确告警放弃并清掉旧奖励与锚点。
- M-b：仅补充 `coinId=0` 的 revision 0 永久拒收 / revision 1 可恢复退避及统计计数器语义。
- M-f/g：Ox 无房间待发项超过 30 秒转 SourceGone 并告警；直升机等待计数封顶 4，保留前三次更新等待、第四次放行，依据原生启动协程的两次 yield。

验证：`build_and_run.ps1 -BuildOnly` 为 C#5 全源码编译，结果 `BUILD-OK NOT-DEPLOYED`。`test_three_player_batch3.ps1` 为 27 项正例与 16 个负控；`test_gunsling_deferred_drop.ps1` 为 62 项行为断言与 13 个负控；`test_three_player_mimics.ps1 -Mutations` 为 71 项与 25 个负控；Ox 超时为 22 项与 6 个负控；Boss 行为为 291 项与 11 个负控；金币为 37 项与 10 个负控；协议常量 9 项通过，compat388 / wire255 / ABI5 与包长不变。

旧拳击运行时夹具在基线缺少地板解析器及 Unity/地牢 API 模型而无法编译；补齐模型并接入实际 `GroundDropPosition` 后，协议 61、既有行为 113、运行时 137 项及 5 个负控通过。独立静态核验与离线模型不代替实机验收。

旧 `test_npc_gunsling_task_recovery.ps1` 与 `test_npc_ox_sources.ps1` 用未改动的基线源码复跑，均因 `RecoveryPickupRefs` 等抽取依赖漂移 `COMPILE_FAILED`（Ox 58 个编译错误）；失败保留，不计通过。修复这两套需扩展无关恢复 codec/空状态适配，未纳入本次提交；本次新增枪王专项执行实际恢复事务、任务保存、落点与回滚，Ox 专项执行实际 death/resolve/report 路径。

保留边界：未改 #2149 隐藏掉落、拳击 HUD 字体策略、#2154 距离逻辑、#2148/#2153 主修复及 M5 `roots.Clear()`。原首个 seq0 整包丢失后的来源恢复仍未解决；mimic 候选量随同层 wire ID 增长并在楼层清理时释放。未扩展本轮之外的金币容量与 Ox 换层语义。四张关联票原验收均保留 0/2（本轮 +0）。

轻量结果保留于本轮 `build/third-mimics-*`、`build/minigame-authority-*` 及 TEMP 专属输出；通常脚本已清除生成的源码、exe 和依赖副本。旧拳击夹具输出清理和工作者摘要目录清理被自动审批以 `blocked by policy` 拒绝，未绕过，相关产物保留。完整编译产物作为当前候选保留，未触碰安装插件、资源、存档、local 或 .codegraph。

## 门禁与继续条件

- 保持 compat388 / wire255 / ABI5。每批完整离线零失败才推分支，未推不建 PR。`tools/build_and_verify.ps1` 的 18 套是发行门禁，不是全仓全部离线用例。
- 主线未改动时运行 `tests/test_projectile_reflection_native.ps1 -Out <新 TEMP 子目录>`，225 项失败 6 项，退出 1，与 #2130 六个标识吻合。运行 `tests/test_enemy_status_regressions.ps1 -IndependentFlashChecks -NativeRoot <decompiled> -OutputDirectory <新 TEMP 子目录>`，235 项失败 2 项，退出 1，与 #2131 吻合。首次未给 NativeRoot 的调用未执行断言。这两票票面为仅登记；不降低断言，不代修无关缺陷。
- 三人后续复测：两客机分居不同房，远端触发喷火后上车换座；隐藏房双袋散币，比较三人钱包与重报数；跳过/完整观看鼠二与巫妖过场；中文拳击结算逐项记录落地格；队友用空响弹推落物喂蛇；清小首领前后核验邻房地图；观察普通宝箱、底座和最后一只副本退场；三人轮流接球，连续过去关验证可见和可击中，猎人另跑。鼠层让 2→1→0 名客机离房，分别记录选择器的调用数、实际射线距离以及 vitals 耗时，不用总分段耗时替代归因。
