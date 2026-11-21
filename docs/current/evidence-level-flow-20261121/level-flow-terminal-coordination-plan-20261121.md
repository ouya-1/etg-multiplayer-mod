# 原生真终局与本地剧情的最小协调方案

2026-11-21；只读方案，未实施。基线 `ecca64756d3418e2242fcdb7df528c2525ec7d9b`。仓库 `C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod`。

本方案按用户收下的最小协调方向整理：统一主机真终局授权，保留 Guide/Convict 原生完整剧情重放，协调本地完成与主机 Outcome。不迁移全场视觉/FSM，不删除已有剧情，不以强行开页、强制停剧情或超时冒充完成。产品修改须等主代理建票并授权 worker；本文件不是实现或测试通过记录。

## 目标与不改范围

- 主机原生 `OpenAmmonomicon(true,true)` 统一发布一次 Outcome；普通图鉴、GameOver、重启接力不是胜利授权。
- 客机普通本地 `true/true` 始终不构成授权；Guide/Convict 仅用它记录本地剧情确实到达原生终点。
- Guide/Convict 保留现有完整原生重放，localReady 与 host Outcome 均成立才开页；主机先到不 Pause 截断剧情，本地先到保持原剧情输入锁等待。
- 已停止本地导演的其它 Past 在 host Outcome 到达后立即交接结果页。
- BossRush 分开判定主机真终局和客机远端死亡视图，不套用 Guide/Convict 的本地协程终点。
- 普通书替换、结果页暂停及输入锁交接沿另一代理的消费者修复；不在本方案新增一套 UI 路径。
- CoopPast 授旗暂不改；不从替换原版 Outro 推导全队或所有角色应获得 Cultist 旗标。

## 1. 单一主机生产者与专用开页准入

已有注册点 `src/EtgMultiplayerLifecycle.cs:175` 对 `AmmonomiconController.OpenAmmonomicon(bool,bool)` 安装 prefix。实施位置是 `CoopVictoryPagePrefix`（`:335`）：主机 session 内原生 true/true 分支、`RequestVictorySettlement`之前发布现有 Outcome，不依赖 `pastSceneActive`。

合并或委托 `src/EtgMultiplayerPastScene.cs:580` 的旧胜利发布，避免同一原生调用重复发布。`PastSceneRestartPrefix` 的 restart Outcome 保持独立语义。现有 Outcome 控制包使用可靠事件通道（`src/EtgMultiplayerTransportPolicy.cs:176`），无需新增协议/哈希工程。

客机准入规则：

1. 普通本地 true/true 一律 return false，不开原版书，不请求胜利结算；即便 host Outcome 已到，也不直接放行这次本地调用。
2. 若调用正处于当前 Guide/Convict 原生重放的同步 MoveNext 栈，标记该 lease 的 `NativeVictoryReached`，仍返回 false。
3. 只有统一结果交接函数发出的开书调用可通过专用短时 `clientVictoryPageOpening` 标记准入。
4. 不复用 `pastSceneApplyingControl` 当授权：它还覆盖 Warp 等控制应用（`src/EtgMultiplayerPastScene.cs:1236`），其真值不代表“这是主机结果开页”。

## 2. Guide/Convict 双条件协调

原生终点依据：Guide `decompiled/GuidePastController.cs:327` credits 结束后 `:328` true/true；Convict `decompiled/ConvictPastController.cs:475` credits 结束后 `:476` true/true。两者之后协程结束。Driver 只在原生枚举器 `MoveNext=false` 时判 Completed（`src/EtgMultiplayerBossNativePresentationDriver.cs:142`）。

| 状态/到达顺序 | 行为 |
|---|---|
| 本地重放仍运行，host 尚未到 | 保留全部原生对白、上车、车灯、驶离、定格、credits；沿现有 Driver 推进，不改剧情/FSM |
| local true/true 先到 | 同步重放栈内只记 NativeVictoryReached；不授权、不请求结算、不直接开书 |
| 随后 Driver Completed，host 未到 | 留住 Finished lease 与原剧情输入锁；不 Restore、不 Pause、不假定已 handedToSettlement；等待 host |
| host 先到，本地仍运行 | 仅记主机授权，不立刻开页、释放演出或启用远端 PastScene；继续本地原生剧情 |
| host 已到，本地 Completed 且 NativeVictoryReached | 在 Driver MoveNext 栈退出后尝试统一开页；成功交接控制权后再释放 lease |
| Driver Completed 但没有 NativeVictoryReached | 不认可 localReady；缺原生终点证据，不开成功页 |
| Failed/Stalled/TimedOut/SourceDestroyed/Aborted | 保留实际失败，不能凭 host Outcome 替代本地完成；走原有失败/恢复处理 |

不要在拦截原生 true/true 的同步 prefix 内开结果页：那时 Driver 尚未记录 Completed，Pause/清理可反过来截断正在推进的枚举器。

## 3. 最小新增状态

| 所在位置 | 字段/派生状态 | 作用 |
|---|---|---|
| 插件、当前关卡/会话 | `hostVictoryReceived` | 记合法 host Outcome 到达，不能由本地 true/true、进度包、最终表、超时生成 |
| 插件、仅交接调用期间 | `clientVictoryPageOpening` | 专用原版开书准入；不作为长期授权状态 |
| GuideEndingReplayLease | `NativeVictoryReached` | 该重放确实经过原生末尾 true/true |
| ConvictEndingReplayLease | `NativeVictoryReached` | 同上 |
| 派生，不另存 | `localReady = lease.Finished && lease.Driver.Result == Completed && lease.NativeVictoryReached` | 避免重复状态与额外不变式 |
| 仅在现有接收无独立缓存时 | 一个待应用的合法最终结算包槽位 | 保留早到数据与 ACK，延后展示状态；不用新结算协议 |

沿已有 `victorySettlementRequested` / 结果交接状态避免重复请求；不要在“收到 host”或“本地 true/true”时提前把它当作页面已成功交接。

## 4. lease 完成、失败与真实清理

当前 `FinishGuideEndingReplay`（`src/EtgMultiplayerGuideDeathReplay.cs:387`）和 `FinishConvictEndingReplay`（`src/EtgMultiplayerConvictDeathReplay.cs:404`）会先清空插件 lease 引用，并在没有 settlement 标志时 Restore。实施必须分开“本地剧情完成等待”与“失败/已交接”两个出口：

- `Completed && NativeVictoryReached`：置 Finished，留住 lease，跳过 Restore，尝试双条件交接。不把等待 host 记成 Aborted，也不虚报已经开页。
- 其它退出：仍按实际失败计数与原有 Restore 处理；host 授权不改写退出类别。
- Finished 等待 lease 不再 Tick Driver，不能让原 watchdog 将已经完成的剧情改判超时。
- Convict Anchor 只为原生 bossPosition 输入；本地完成后可按现有逻辑销毁，无需为等待 host 保留它。
- `ClearGuideReplays` / `ClearConvictReplays` 仍需能处理 Finished 等待 lease；不能因 Finish 的 `lease.Finished` 早退而跳过关卡/会话结束的锁恢复。按已有退出路径解除本轮仍持有的状态，不先标假 Aborted 再假装 Completed。
- 成功开页之前保持 `past` / `time tube` 等原生演出锁；成功之后控制权转交消费者修复，不由 Restore 把玩家重新交回玩法。
- 真实失败后的恢复与原有消费者状态需区分，不能用早到 `settlementPending/finalized` 作为“已成功交接”的替代。现有 Restore 首句会因这些标志跳过，实施应使早到结算数据不冒充展示已开始。

## 5. 关卡识别、迟到和状态生命周期

- 用当前楼层 descriptor 的 `fs_guide` / `fs_convict` 与现有死亡/结尾重放状态判定“本关需要本地剧情终点”。不能只检查 `guideEndingReplay != null` / `convictEndingReplay != null`。
- 真实先后间隙：Guide 的死亡重放在 `src/EtgMultiplayerGuideDeathReplay.cs:273` 才启动 ending lease；Convict 在 `src/EtgMultiplayerConvictDeathReplay.cs:214` 才启动。host Outcome 可能先于死亡包或 lease 创建，仍必须记授权并等待，不立即开页。
- 迟到至今没有重放、控制器缺失或启动失败，不造 localReady、不吞剧情直接过关；保留缺证/失败，由明确失败路径处理。
- `hostVictoryReceived` 属于当前合法关卡/会话。沿正常新关卡、重启、退出清除，防止旧 host 授权和旧 localReady 被下一局消费。
- 不在普通 `ClearPastScene` 视觉清理中清掉授权或待交接 lease；它可以因结果状态触发，并不等于换层/会话终止。
- 不额外添加身份哈希、时间窗口配对或罕见边界防御；沿现有网络入口的关卡/session 校验。

## 6. Outcome 接收不能改变本地剧情导演

`HandlePastScene`（`src/EtgMultiplayerPastScene.cs:1086`）目前接受帧后会设 `pastSceneActive=true`；`PastSceneCreditsPrefix`（`:572`）随后会抑制本地 credits。对 Guide/Convict 若 host 先到，照旧走这条路就会吞掉本地剧情。

普通胜利 Outcome 应先分支给终局协调：

- 接收并记 host 授权；Guide/Convict 不因 Outcome 启用视觉 active，也不立即进入 `ApplyPastSceneFrame` 的开页/身体释放出口。
- 其它已停本地导演的 Past 沿已有视觉流到最终交接，host Outcome 可立即开页；不能为等待本地 true/true 永久卡住它们。
- 不把 `pastSceneActive` 同时当“本地剧情已经停了”的证明。Guide/Convict 是否需要等待来自当前关卡/已有重放，而不是视觉标记的偶然值。

## 7. 结算状态/最终表先到：记账与展示分离

只改胜利 prefix 和 lease Finish 不足以保剧情。现有旁路：

- `HandleCoopLife`（`src/EtgMultiplayerLifecycle.cs:1641`）收到 host 结束状态会设置 `settlementPending` / `settlementVisible`。
- 最终表接收（`src/EtgMultiplayerScoreboard.cs:1201`）设置 finalized；TickSettlement（`:1413`）随后会冻结输入。
- NPC 准入 `CanUseLocalNpc`（`src/EtgMultiplayerNpcInteraction.cs:76`）拒绝 pending/finalized，可破坏尚未完成的 Guide 对话。
- `TickPastScene`（`src/EtgMultiplayerPastScene.cs:648`）在 settlement 状态下会清视觉、并在非 native owner 分支 Freeze/Pause。

最小做法是仅对本关 Guide/Convict 的双条件等待延后结算**展示/玩法锁**启动：合法数据接收、版本判断、缓存和 ACK 保持，不改结算协议；不将早到状态当授权、不提前设会阻断本地剧情的 pending/finalized 展示状态。双条件达到后正常应用缓存并交接。

若既有收包方法没有独立数据缓存，可保留一个已在边界校验完成的待应用最终包槽位；CoopLife 的其它生命状态仍照常接收，只延后本关终局展示部分。不要为绕过这个问题全局放宽 NPC 的 settled 准入，也不要让无关关卡死亡/失败结算被延后。

`MsgFinalStatsReady` 是命中与 vitals 收敛条件，不是“剧情演完”信号；不要把本地剧情时长加入主机冻结表条件或伪造 ready。

消费者具体落点由主代理定实现；这里列的是直接可达的截断副作用，不是要求重写整个结算系统。

## 8. BossRush 单独协调远端死亡视图

主机真正生产点：

- 普通龙 `decompiled/DraGunDeathController.cs:163` 精确判 BOSSRUSH，`:175` true/true。
- 高级龙 `decompiled/AdvancedDraGunDeathController.cs:187` 判 BOSSRUSH，`:199` true/true。
- Super 的龙场不是终局；Infinilich `decompiled/InfinilichDeathController.cs:259` → `:274` 才是 Super 结果。
- Paradox 未解锁接力 `:231` → `:246` QuickRestart / yield break 先于 Super 判断，不产胜利。

客机当前两种龙走 streamed BossChildren / BossDeathView：`src/EtgMultiplayerBossChildren.cs:98`、`:105`，以及 `src/EtgMultiplayerMod.cs:4544` 的分流。它没有 Guide/Convict 式完整本地终局协程，不会必然产生本地 true/true。因此不能给 BossRush 强加“等本地原版结尾调用”的准入。

- host Outcome 是真胜利授权；远端死亡视图未建立、已正常结束、仍持有镜头/锁三种状态分别处理。
- 若仍有视图控制权，交接时正常释放已有视图资源/锁，然后由结果消费者接手，避免后续 `ClearBossDeathView`（`src/EtgMultiplayerBossDeathView.cs:155`）恢复镜头覆盖结果页。
- 若已有非 active 终点帧，可记录显示结束；不为一个可能从未建立的视图无限等待。
- `BossPresentationLifetime.Finished`（`src/EtgMultiplayerBossPresentationLifetime.cs:39`）同时包含 Ended、45 秒最大时长、3 秒陈旧，因此不能用它作为演出成功、localReady 或 host 胜利授权。
- host 真终局可结束显示租约，但不把未见帧/超时回收标为“客机完整演出通过”。不改两种龙原有视觉实现。

## 9. 必需负控与预期

| 负控 | 预期 |
|---|---|
| Guide local先于host、Convict local先于host | 原生 true/true 被拦；Completed留租约与原锁，不Restore、不Pause；host到后开一次 |
| Guide host先于local、Convict host先于local | 白话/FSM、上车、关门、车灯、驶离、定格与credits照原生完成；local终点之前不开页 |
| host在 ending lease 尚未创建时到 | 按关卡等待重放，不立即开页，不造localReady |
| host在本地 TimeTube 子协程启动前到 | 不设置会抑制该协程的视觉active；credits实际执行 |
| host状态或最终表先到，Guide尚在对话 | NPC准入和对白不被 settled 标志提前阻断；不自绘遮挡、不Freeze/Pause |
| host状态或最终表先到，Convict尚未上车 | 本地仍能走到原生上车距离；不锁成无法接近汽车 |
| 本地 true/true 不在当前重放 MoveNext 栈 | 不授权，不标任何lease终点，不请求胜利结算 |
| host已到时本地末尾 true/true | 仍先拦并等待Driver Completed；不在枚举器推进栈里开页 |
| Driver Completed但未到 true/true | 不认可localReady，不开成功页 |
| Stalled/TimedOut/Failed/SourceDestroyed/Aborted | 不由host授权改判Completed；失败保留，按真实退出恢复 |
| Finished等待lease遇换层/退出 | 正常释放本轮锁与引用；旧授权/终点不进入下一关，不因Finished早退遗漏清理 |
| 重复Outcome、重复Finish、重复/补正结算表 | 不双开、不重复请求、不丢合法数据ACK；等待阶段不复活Driver |
| 结算表先于Outcome | 表不替代host Outcome授权，也不启动截断剧情的展示 |
| 非Guide/Convict已停导演的Past | host Outcome立即交接，不等待不存在的本地 true/true |
| BossRush视图未建/先结束/仍活跃 | 均只以host Outcome授权；镜头/输入控制权正确交接，无延迟清理覆盖结果页 |
| BossRush视图超时或陈旧回收 | 不当作成功演出或真胜利；host未到时不开页 |
| 非BossRush龙、Super中途龙、单Lich前两阶段、双Lich第一具、Agunim、Ark继续路线、Paradox接力 | 不统一发布最终胜利 |
| 无session/原版单人，false/false图鉴，true/false GameOver | 不受多人胜利协调误拦或误授权 |

以上为建议的验证输入/预期，不代表已经运行。测试/真实IL检查、产品实现与独立反驳分开执行。

## 交付与下一职责

本文件由 apply_patch 写入指定用户临时目录，并以 Test-Path 核验。没有编辑产品、测试或仓库索引，没有执行游戏或测试，也没有建票/PR/提交。

用户后续分配：待 workerSartre 的 #1360 产品候选出现后，可负责真实 IL 与免伤范围的独立反驳；当前仅等待候选，不主动修改产品，不把本方案当 #1360 已通过证据。
