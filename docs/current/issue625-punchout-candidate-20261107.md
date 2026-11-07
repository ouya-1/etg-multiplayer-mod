# #625 Punchout 主机权威候选

## 分工、范围与基线

独立分支 `ouya_1/625-minigame-authority`，基线 `ddffe8a4`；最新核 `origin/main=5e83d57c`，后续增量只有文档与既有 companion fixture 修复，不修改本票产品源。Codex 交实际修复代码、离线验证与 PR，Claude Code 最终审查、正常原生验证和合并。本轮不编辑主树、不操控会话 `7ce0d51c-08e6-417f-9a71-7b478333f34a`，不部署、不发行、Codex 不合并。

本候选为 `216/0.216.0`、`0xF9`（State / ReliableNoNagle，floor scope），只处理本层 Punchout。`RunScopedTypes` 没有 F9，正常换层按现役 floor envelope 隔离旧小游戏包；不声称 run-wide 已实现。邪教徒 Past 决斗另为 PR657（215/FB）；整合必须统一协议重验，不能混装独立候选。

## 实际组织与代码

- 主机唯一执行原生 `PunchoutController` 和 AI、奖励、胜敗/逃走与退出；现存 MGR 客机死亡路径 `ReplayBossDeathShow -> ReplayMechDeathShowRoutine` 已拒绝原生 `OnDeathCR`，保留，不重新允许 unsafe director，也不新增无实际 producer 的客机 Init 备用 guard。
- 原生 raw phase `0/1/2` 由 `PhaseTransitionState.Stop` 真正提交。每阶段从当前连接 roster 轮换一个控制席，初始四人通常依次 `0/1/2`；第四席在本次三阶段保持明确观战，不伪造第四阶段或宣称四人都在本场操控。控制席断线选择剩余席，重建实际 connected/spectator masks。
- 客机上行七个实际 `WasPressed` 瞬时事实，host 使用连接 `assignedSlot` 和当前 round 接纳。同 host tick 多包 pressed bits 合并，原生 `WasPressedRaw` 逐 action 一次取走；不把输入缓冲或 Duck 动画当 held。切换 phase/席位清本模块旧 pressed，避免前控制者动作泄漏。
- 主机采样实际玩家/对手 sprite collection、合法 sprite 0、最终 pose/flip/height/clipTime、原生血/星/计时与 raw phase。客机只有自有纯 sprite 与 HUD clone，不实例化或驱动原生小游戏；collection 来自真实 `MetalGearRatDeathController.PunchoutMinigamePrefab` 的纯引用，不激活源 prefab。
- Win/Lose/Bomb fade hook 只保存 pending outcome，淡出尾段仍传场景状态；真正 `TeardownPunchout` postfix 才发布 terminal 的 actual outcome、keys、reward ids。host 的原生 LootEngine/world 通道继续负责奖励，客机不二次发奖或写本地解锁。
- 客机 state 单次锁本机正常输入，controller 只上行专用拳击动作；terminal 清自有视图和锁，保存 host 结果并显示自有 `dfLabel`，换层/会话清理销毁结果 label。双 visible=0 关闭两个既有纯 sprite renderer。

## 已执行与旧失败

- runner `tests/test_minigame_authority.ps1` 使用实际三个产品文件及现役 Protocol/ReliableStream/BossChildrenWire；runtime 编译完整产品 partial，fixture 只替代 Unity/会话依赖，不复制核心方法来证明自身。
- 首轮 `build/216-punchout-first-20261107-032825-011`：wire 30 PASS；runtime CS0104，四个 fixture `Object` 基类歧义，exit 1。第二轮 `build/216-punchout-fixture2-20261107-033052-231`：产品 CS0121 六处 byte/int 重载歧义与 fixture PrimaryPlayer 缺项，exit 1。
- 第三轮 `build/216-punchout-fixture3-20261107-033249-538`：wire 30 / runtime 4 trivial 检查、exit 0，不宣称产品全验；全产品 `build/216-compile-first-20261107-033256-847` 因产品缺 `using Dungeonator` 的 RoomHandler 报 CS0246，exit 1。
- 完整实际产品回归 `build/216-punchout-product4-20261107-034356-993`：wire 30 / runtime 29、exit 0，覆盖真正 Tick 观察 phase、assignedSlot、一次输入消费、旧 phase 不泄漏、pending 到 teardown、纯视图/终态/结果 label、源引用与自有清理；`build/216-compile-final1-20261107-034403-616` 全392源 / 63资源 / 18真实游戏引用，0 error、exit 0。最后又修 actual disconnect mask，提交前以最新 fresh 结果为准。
- 最终 mask 修复后 `build/216-punchout-product5-20261107-034606-360`：wire 30 / 实际 runtime 32、exit 0；`build/216-compile-final2-20261107-034613-325` 全392源 / 63资源 / 18引用，0 error、exit 0。fixture 仅 `Renderer.enabled` 隐藏与 `manualPeer` 未赋值警告；不等于 native/pixel 通过。
- 最后只补真实 `ScopeOf(F9)==ScopeFloor` 断言，`build/216-punchout-scope6-20261107-035101-156` wire 31 / runtime 32、exit 0。产品源码未变，最后全编译仍为 `final2`，没有重跑或改写旧结果。
- 独立静态曾误把反编译 MGR 每进程代码当正常 client 可达，提出“本地拳击与副本并行”和“必须恢复原生副作用”；交叉核现役 `BossDeath` 与 replica lifecycle 后已撤销。这两条不是产品修复或原生通过。真实输入、phase commit、teardown API 已按反编译源核，静态不代 CLR/native。

## 原生未验与交接

未运行游戏、Unity、原生双端、Steam、异地四人或像素。HUD 的 timer/phase 采用自有 dfLabel，health/portrait 引用路径、字体/布局、星级与独立 VFX、相机/世界过渡、fade GPU/音效、严格同序收发与真实奖励到达仍须正常原生验证；不是完整原生 HUD 像素重建验收。现役 MGR room transform/warp 边界仍按已有票追踪，不因本模块把所有死亡导演判已同步。

两源码候选的离线与全编译均已完成，#625 第1/2条勾选，当前进度：已勾 2/3（本轮 +2）；第三条真实多端保持未勾。未用 WINDOW。最终由 Claude 整合 PR641 与第二批所有候选，统一协议保留原能力，再按票面验证与合并；Codex 不合并。

## 已有代码交接索引

| Issue范围 | 实际PR | 独立候选协议/消息 | 主要未验 |
|---|---|---|---|
| #609–#613 | PR627/636/633/632/635，Claude已整合为PR641 | 整合208 | 正常原生双端/负载；保留PR641最新独立修正 |
| #614/#615/#616结局/#619–#622 | PR644 | 214/F5、FA | 真实导演、准星、世界副作用、相位/像素/带宽 |
| #616宇宙材质 | PR645 | 212/F8 | 实际shader/texture/alpha、换体与退休 |
| #617 Door Lord | PR648 | 210/F6 | 多门定位、EyeFire、真实blocker碰撞/音频 |
| #623 RoarDummy | PR649 | 213/0xAD扩展 | 原生override=false时alpha是否影响像素，不强开flag |
| #618 Helicopter | PR652 | 211/F7 | 正常尾VFX/粒子、真实下沉/坑洞后继；one-shot非连续粒子 |
| #625 CoopPast | PR657 | 215/FB | 正常实际伤害/额外生命、冠军/无冠军终态与结算顺序 |
| #625 Punchout | PR659 | 216/F9 | 正常三阶段/四席观战与输入、原生胜败/逃走/退出和奖励 |

以上均为实际代码候选，不是“只建票”；Codex不合并。每个候选的CLR/编译与原生缺证分开，不能把单PR通过顺延到合并树。PR641共享文件冲突合并时保留各消息派发/清理，并主动读最新main/全部相关评论；其已修既有companion fixture不回退。合并前再次核协议号与消息码：当前217已被PR653占用；PR645和PR477独立候选都使用F8，若再整合#476必须分配不同消息码，不能只升版本后混装。

## 清理

保留本轮最终候选与最小证据供后续审查。此前本轮 owned 中间目录清理遭工具策略拒绝后立即停止，不重试或绕过被拒路径；不触碰 `local/`、正式插件、资源、存档或 `.codegraph`。编译/CLR 通过不改变清理阻断和旧失败。

末尾只申请清理本轮 215/216 的具名中间 run，保留最终 215 product6/compile-final3 和 216 product5/scope6/compile-final2；工具在进程启动前拒绝整条清理请求，祖先/活跃依赖检查与删除均未执行，不声称已核清或回收。立即停止，所有该批中间目录仍在，不换方式绕过。
