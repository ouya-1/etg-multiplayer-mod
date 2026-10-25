# 长期 Goal：Boss 表现同步持续收口（#332）

> **2026-10-25 用户决定**：#114 可以关闭（已 closed）；其余 Boss 表现票「用差不多的标准验收即可」，
> 并设置**长期 goal 持续完成剩下所有 Boss 表现 issue**。本文件即该 goal 的工作记录与接续点。

## 长期验收标准（每票同量级，详见 Gitea #332 正文）
1. 当前源码候选（worktree/HEAD/DLL SHA256/BuildOnly/未部署）。
2. 独立原生双端六维观察：身体、附属对象、粒子拖尾材质、灯光屏幕、镜头 UI、音效音乐起停；
   U 格须补证或给出有依据的不适用理由。
3. 实际负载性能（同轮原生 vs 重放，或等效负载测量），不减弹不隐藏特效。
4. 回收恰好一次、无越权写进度；缺样本记 NOT_REACHED/UNOBSERVED，不用离线/编译/启动冒充通过。
5. 每轮记录身份、进程终态、清理范围与前后占用，每轮结束即清理。

## 进度总览
- closed：**#86 Cannonbalrog、#90 Kill Pillars、#114 Gunon**（3/45）。
- open 42，其中 `lane-blocked` 10：#81 #85 #87 #88 #89 #91 #93 #95 #101 #116。
- 当前在做：**#77 Bullet King**（已有专用通道与完整夹具，先跑基线看缺格）。

# Boss 表现同步收口 Goal（#332）

> 2026-10-25 用户指令：继续完成 #114，完成后继续其他 Boss 表现同步 issue；
> 并核对 `原版游戏逻辑/boss同步/README-同步实现归并总表.md` 是否都完成。

## 总表核对结论（实时逐票读取 Gitea，不是旧快照）

- #77–#121 共 45 票：**closed 2，open 43**。归并总表**远未完成**。
- closed：#86, #90。
- `lane-blocked`（保持阻塞，不自动领）：#81, #85, #87, #88, #89, #91, #93, #95, #101, #116。
- 标 `部分覆盖`：#77, #78, #80, #82。
- 总表第 8 节自己写明：它是能力归并建议，不是实现完成或实机验收声明。
  表中「已有」指 src/ 里存在通道，不等于该 Boss 已验收。

## 阶段 G1：#114 Gunon

已完成（#329 / PR #331 / commit 0ae0548d）：公共协程生命周期 + 客机死亡重放，
R32 双端 NATIVE_OBSERVED、runner 退出码 0、replay Completed、账本恰好回收一次。

仍欠（按 #114 独立验收条款）：

1. 音效/音乐：`Play_BOSS_lichB_explode_01` 是脚本直发，须证明 Wwise voice 真正推进，
   PostEvent 或 ACK 都不算；入场/战斗/结局音乐起停同样要证据。
2. 附属对象与死亡爆炸 VFX、灯光/震屏/淡出、像素结局贴图动画与 credits 的双端观测。
3. N3 转阶段 U 格：补证或给出有依据的不适用理由。
4. 性能：#114 要求「实际负载性能结果」，并未要求 mod-off 对照。采用**同轮原生↔重放对照**：
   A 端跑未修改的原生死亡链，B 端跑产品重放，同一场景同一战斗与死亡窗口，
   分别取 frame-times.tsv 的帧时分布；不发明关闭产品的开关，也不用减弹/隐藏特效改善结果。

本轮已加（夹具侧，不改产品行为）：Wwise `GetPlayingIDsFromGameObject` + `GetSourcePlayPosition`
推进判定、脚本直发 PostEvent 与 SwitchToBossMusic/EndBossMusic 真实调用点观测、
结局 `tk2dSpriteFromTexture.texture` 变化判定、AdditionalBraveLight/vignette/fade/时标/输入锁采样。

## 阶段 G2：其他 Boss

顺序按总表第 8 节：公共生命周期 → 公共快照/边沿 → 六维表现 → 专属规则。
复用 0x70/0xAD/0xC4/0xAF/0xBF/0xC0/Goop/拖尾/Jammed/退役台账，不为每票复制完整驱动。
一次只跑一票原生双端；关闭任何票仍需「当前候选 + 独立双端观察 + 实际负载性能」。

## 边界

- 不正式部署；不动他人未提交工作；不放宽 runner 异常门槛。
- 缺样本记 NOT_REACHED/UNOBSERVED，不用 clip 计数或 PostEvent 推断整段演出通过。
- Steam/异地四端由 #15 追踪，局部关闭不等于整体终验。

## R34 实测（六维扩展后第一轮，候选 DLL 未变 C012770B…）

新取得的双端证据：
- **脚本直发死亡音效在客机确实触发**：A/B `deathExplosionPosted=True`（`Play_BOSS_lichB_explode_01`），
  观测点是真实 `AkSoundEngine.PostEvent(string, GameObject)` 调用点，不是 ACK。
- 死亡附属 VFX：A 2 个 / B 4 个 sprite 挂载爆炸对象（采样为 Gunon sprite 子节点，按名字含 explos/VFX）。
- 屏幕：双端 `fadeSeen=True`（fade 0.00–1.00）、`shakeSeen=True`、`zeroScaleSeen=True`。
- 结局：`endingLight=True`、`manualCamera=True`、`endingInputLock=True`。
- 音乐：A `musicSwitch=1 musicEnd=1 last=Play_MUS_Boss_Theme_Beholster`；
  B `musicSwitch=1 musicEnd=0 last=Play_MUS_Boss_Theme_Gull`。两端曲目名不同，需按原生身份核对，不能当成已对齐。
- 入场音效链在双端事件表都出现：`Play_VO_cannon_intro_01`、`Play_BOSS_cannon_intro_01`，
  A 另有 `Play_UI_boss_intro_01`；战斗 `Play_BOSS_cannon_dash_01`/`Play_BOSS_cannon_guns_01` 双端都有。

仍未通过/未决：
1. `advancingPositions=0`：Wwise 播放位置没有推进，需区分「该 voice 不支持位置查询」与「没发声」。
2. `endingSpriteAnimated=False`：只采到 1 张贴图，像素结局动画未证实。
3. `vignetteSeen=False`、`creditsInputLock=False`、`victoryPage=False`：观察窗口在胜利图鉴页之前结束，
   需要延长到结局后段或明确记录为未到达。
4. R34 整轮 FAIL：`RUNTIME_EXCEPTION B` 仍是原生 `AgunimIntroDoer.OnDestroy → ModifyCamera`
   （AgunimDeathController.cs:38 销毁 intro doer，teardown 时 cameraPoint 已销毁）。
   R33 另有一次探针 Awake 空引用（我自己的守卫在注册前解引用注册表），已修。

## R35–R37：跨 Boss 缺陷 #333（Gull 通道串台）已定位并修复

- 根因：#317 把 boss 帧 bit3 从「本帧是 Gatling Gull」扩为「本帧有可回放入场素材」
  （`SelectBossIntroMaterial` 对任何 GenericIntro Boss 都 `flags=8`），而
  `TrackGullIntroPresentation` 仍按旧语义只看 bit3。结果**所有带入场素材的 Boss**
  在客机都会建 Gull voice、切 `Play_MUS_Boss_Theme_Gull`、播 Gull 帧事件音效。
- 实据：A 端 Gunon 音乐 `Play_MUS_Boss_Theme_Beholster`，B 端 `Play_MUS_Boss_Theme_Gull`，
  B 日志 `GULL INTRO voice created id=3`；B 端 EndBossMusic=0 而 A 端为 1。
- 读数陷阱：`gullFlags=` 打的是 `frame.flags & 9`，`gullFlags=1 flags=5` 是 bit3 **未置位**，
  我一度据此误判方向；最终以 `SelectBossIntroMaterial` 源码 + B 端 Gull 日志为准。
- 修复：Gull 通道增加 `actor.EnemyGuid` 身份门控，不改协议位、不改 #317 素材语义。
- 离线：新增 `tests/GullIntroIdentityTests.cs`（Cecil 读候选 DLL）6 项通过；
  对修复前 DLL 负控 `failures=2` 正确拒绝。
- 已单独立票 **#333**（跨 Boss，不是 #114 专属），#80 Gull 自身入场需回归，防止门控让它失聪。

## 夹具侧本轮修正
- R33 探针 Awake 空引用：诊断注册前读注册表 → 改按启动参数选夹具。
- R34/R36 原生 Agunim teardown 空引用：夹具加仅测试清理守卫，并改用 Unity 语义判空
  （C# `!= null` 对假销毁对象不成立），产品未改、runner 门槛未放宽。
- R36 观察器整窗运行被 teardown 杀掉：窗口改为 `min(configured, postKillHold-8)`，保证能写 verdict。
- preflight 守卫两处：独立离线套件（自己的 csc 套件）显式排除并打印；
  夹具在编译集里被改名 `RealPlayNamedBossFixture.cs`，按叶子名比较恒 False → 归一后再比。

## R38–R42：公共 Boss 音乐通道落地（0xCF，协议 139→140）

新增 `src/EtgMultiplayerBossMusicWire.cs` + `src/EtgMultiplayerBossMusic.cs`，所有 Boss 共用：
主机在真实 `SwitchToBossMusic`/`EndBossMusic(NoVictory)` 调用点取**实际选中的曲目**，
按 State 周期重发当前状态，客机调同一原生方法。Envelope 用 **run 作用域**（跨楼层），
客机应用幂等、过期序列不回滚、stop 区分胜利/无胜利两种原生收尾。

逐轮定位（都是本轮自己引入或暴露的问题，非既有产品缺陷）：
- R38/R39 客机只收到 stop：先看网络，实际是**编码上限**——`Play_MUS_Boss_Theme_Beholster`
  29 字节超过我设的 22 字节字段，`Build()` 返回 null，start 一帧都没发出。改为 64 字节字段，
  并用真实 29 字节曲名做测试（不是截断后的假名）。
- R38 另有两处真问题：stop 每 2 秒重复调用 `EndBossMusicNoVictory`（改为状态变化才应用），
  旧序列帧可回滚当前曲目（改为 wrap-aware 过期拒绝）。
- R38 起把 envelope 改为 run 作用域：主机在大厅楼层选曲、客机随后才进 Past，
  floor 作用域会静默丢 start。
- R41 双端 `musicSwitch=1 last=Play_MUS_Boss_Theme_Beholster`，客机 `client apply ... applies=1`。
- R42 收尾对齐：`client stopped by host state victory=True`，区分原生 `EndBossMusic` 与
  `EndBossMusicNoVictory`（读原生 `m_isVictoryState`，wire flags bit0）。

离线：`tests/BossMusicWireTests.cs` 20 项（含真实曲名、字段边界、stop flags、过期/畸形包拒绝）；
`test_gull_intro_identity` 6 项；Gunon 集成 82 项 + 10 变异；driver 148 项 + 8 变异；
`test_player_impact_audio` 56 项、`test_pickup_sweep_options` 68 项、`test_room_admission` 含变异通过。

**既有失败（与本轮无关，已用基线对照确认）**：
`test_goop_baseline_budget` 在未升版基线上同样 BUDGET_FAIL；
`test_goop_repair_convergence` 缺 `tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.dll`（INPUT_BINDING）；
`test_gull_outro` 基线同样因切片缺 `MimicIntroPool` 等符号编译失败。
`test_fullrun_mode_cache.ps1` 绑定他人冻结的产品哈希与 argv，未改，需其所有者重新冻结。
协议升版同步更新的绑定：GoopRepairConvergence、PlayerImpactAudio、ProjectileCreation、
goop baseline budget/room guard、pickup sweep options、room admission。

## 测试基础设施修复（Gull 回归 g1–g7 暴露，影响所有 Boss 夹具）

1. `ProbeBossRoutePlan.ps1` 读可选字段 `fixture.routeKind` 未做存在性判断：
   非 Past 夹具（Gull 等）在严格模式下直接抛「property routeKind cannot be found」，preflight 无法运行。
   改为 `PSObject.Properties` 存在性判断，past 判定复用同一局部量。
2. preflight 的 TOUCHED_IN_SOURCE_SET 守卫两处系统性误判：
   - 独立离线套件（自己的 csc 套件）被要求编进 RealPlayProbe.dll；改为显式名单排除并打印。
   - **别的 Boss 夹具的驱动**也被要求进本次源集；一次只编译一个 named fixture，
     任何一张夹具改动都会让其他所有夹具 preflight 失败。改为按本次请求的驱动名归一，
     其他夹具驱动显式排除并打印（不静默降级，失败仍打印 TOUCHED_MISSING）。
3. `RealPlayProbe.Awake` 对每个夹具都调诊断安装器，Gunon 的 Harmony 观测钩子却定义在
   按夹具编译的驱动里 ⇒ 其他夹具编译失败。钩子移到常驻 `tests/RealPlayGunonPresentationHooks.cs`
   并登记进 csc 输入清单；驱动只保留采样与判定。
4. Gunon 暗角采样读错字段：`SetVignettePower` 写材质 `_VignettePower`，不是公开 `vignettePower` 字段。
5. Gunon 结局窗口 45s 覆盖不到胜利图鉴页（在 time-tube credits 之后），post-kill hold 改为 90s。

## 当前接续点（2026-10-25 晚，R42/g7 已完成）

- 分支 `feature/boss-gunon-lifecycle-329`，PR #331。已推送提交：`0ae0548d`（Gunon 重放）、
  `f857b2be`（公共 Boss 音乐 + Gull 身份门控）、`f6ee9977`（夹具 preflight 与观测修正）。
- R42：Gunon 双端六维观测成立，音乐起停双端一致，性能原生↔重放对照无额外负载。
- g7：Gull 原生双端 PASS，身份门控未让 Gull 失聪（#333 关键回归已答）。
- R43/R44：暗角双端确认（改读材质 `_VignettePower`）；结局贴图 A 364 / B 368 张。
  R44 证明 **creditsStart=1 creditsEnd=1 双端完成**，而 `OpenAmmonomicon` 调用数双端均为 0，
  未修改的原生主机也一样 ⇒ 不能记为客机结局缺失，详见 #332 comment 8746。
- 已推送提交另有 `5c03fc62`（credits/胜利页调用点观测）。

## 下一张票的建议（#114 收口后）
按归并总表工作包 A，优先 **#77 Bullet King**：它已有专用通道（0xCE 侍从事件、王座子件、死亡灯光），
公共生命周期与公共音乐通道现已就位，剩下的是六维观测与判定，不需要新造传输。
`lane-blocked` 的 10 票（#81 #85 #87 #88 #89 #91 #93 #95 #101 #116）先核实阻塞原因再领。
一次只跑一票原生双端；关闭仍需「当前候选 + 独立双端观察 + 实际负载性能」。

## 阶段 G3：#77 Bullet King（进行中，2026-10-26）

- 基线候选仍为 Gunon 验收的 `DA5ECE609D07D1DCD089F40ED989860A26996BFA558507A648A5CC41E5AFDE08`；
  本轮 b1–b8 首先修夹具证据链，没有夹带未编译的产品修改。当前源码 HEAD=`a59a2e91`，
  分支 `feature/boss-gunon-lifecycle-329` / PR #331，origin/main 仍=`01b72f01`，不得宣称已合并。
- b2/b3 实测客机 `clientIntroSprites=2 clientPhases=4`，推翻旧的「只有 Gull 有入场素材」判据；
  N1 现在按真实素材计数，分析器自检含零素材负控。
- b3 修正观察器周期发布；Unity teardown 不保证执行迭代器 finally，不能只等最后一次总结。
- b4/b5 修正只找存活 Boss 和终态后 `enemyStates` 被移除造成的失明；主机完整死亡链已实测：
  `death>childHidden>throne_fall>lights>throne>retired`，实际动画库显示 `throne_death`，
  不能硬等 `throne_fall` 字面 clip。
- b6/b7 确认客机必须绑定 `enemyStates` 中线上 `EtgmEnemy_<id>`，不能用房间第一个同 GUID 对象。
  b7 还误把任意 `replicaDiscardDeadlines` 条目当本 Boss 死亡，提前 `death-chain` 结束；
  b8 改为精确 wire id，并启用 Performance 帧表与 CPU 计数。
- b8–b12 已逐轮补齐：双端 `childHidden>throne_fall>lights>throne>retired`、开墙、
  `Play_MUS_Boss_Theme_Beholster` 起停、实际 PostEvent 与跨帧 Wwise voice；b12 为完整五轴 +
  音频回执。产品 `src/` 本轮无改动。b13 增加 `retiringVisuals` 台账读数，最终回执待读取。
- 性能必须显式 `-MeasurePerformance`：默认 Full 模式的 frameTiming 是 disabled，不能用于验收。
  区间按真实 realplay 日志时刻切片，明确不是 runner 的 bracketedCombatNotLoading，也不是 GPU 计时。
- 包装层最后修正为调用独立 `analyze_bulletking_receipts.py`，不得把观察器按设计保持的
  INCOMPLETE 直接映射为 presentationPassed。

## 不要重复的旧误区
- `postdeath` clip 在 Gunon 动画库中不存在，不是缺陷。
- `gullFlags=` 是 `flags & 9`，不能当 bit3 单独读。
- `GetSourcePlayPosition` 本机全 AK_Fail，不能当无声证据。
- 观察器在结局一开始就 break ⇒ credits/图鉴页永远 UNOBSERVED；窗口要覆盖整段。
- preflight 的 TOUCHED 守卫对「别的夹具驱动」「独立离线套件」必须显式排除，不能误报 False。
- 探针 Awake 期注册表尚未填充，诊断安装只能按启动参数选夹具。
