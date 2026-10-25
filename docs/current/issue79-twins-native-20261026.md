# #79 Trigger Twins 原生双端取证记录（2026-10-26）

产品候选 DLL：`B9EC356B34CD7C01EA26D665ADFBF00A481AF0B11E5643D377E2E2A13418ED21`
（`build/EtgMultiplayerMod.dll`，未正式部署）。工作树 `etgm-gunon-goal-329`，
分支 `feature/boss-twins-79-332`。

## 夹具侧修正（不是产品结论）

t1–t4 全部是夹具/包装缺陷，不能当产品判据：

- t1 `NATIVE_STORAGE_ISOLATION_UNVERIFIED`：wrapper 没转发三个实机授权开关。
- t2 `NullReferenceException: Null method for com.local.etg.realplay.snapshot`：
  `AccessTools.Method(SpawnManager,"SpawnVFX",{GameObject})` 找不到可选参数重载，
  改成 `{GameObject,bool}`。
- t3/t4 `INVALID(timeout:plan-read)` / `(timeout:replicas)`：屏障与收据目录语义写反。
  `<Out>/twins` 是共享屏障目录，收据必须落 `<Out>/<role>/twins`；`RunChecks`
  还必须从 `-etgm-real-root`（`<Out>`）推共享根，不能用每端各自的 `output`。
- t5：A 端原生楼层生成期 90 s 无帧心跳，runner 拒绝（`FRAME_HEARTBEAT_STALLED`），
  B 端同窗 48.6 s 主线程停顿；双子 case 未开始。
- t6：两端都在大厅等会话，A 端 150 s 预算耗尽；换种子（`-Seed 123456789`）后才进入。
- t7/t8：`PhaseWaitReplica` 超时。t8 的计数探针给出根因：
  `PluginInstance()` 用 `GetProperty("Instance")` 取产品单例，而
  `src/EtgMultiplayerMod.cs:947` 是**公开静态字段** ⇒ 恒为 null ⇒ `enemyStates` 永远读空。
  Ammoconda 夹具同一写法，一并修正。

## t9/t10 的真实观测

修正后夹具能真实阅读产品注册表：

- t9：原生入场真的跑通（`INTRO trigger native=BulletBrosSmiley(Clone)` / `INTRO complete`），
  两具都播 `intro` 250 帧，`introTriggered/completed=True`，客机 `clientNativeIntroFrames=0`；
  音频 L2 事件抓到 `Play_BOSS_bulletbros_spawn_01/appear_01/Play_VO_bulletbros_cheer_01`。
- t9 的 `pair.bars` 失败是**夹具**问题：原生血条在 `AIActor.OnEngaged`
  （`decompiled/AIActor.cs:2477-2537`）里注册，而 `ObjectVisibilityManager` 只 engage
  非 Boss；受控竞技场从不造成伤害 ⇒ `m_healthHavers` 为空、`barSprites=1`。
  t10 由夹具翻同一个原生 `HasBeenEngaged` 后，A/B 均读到 `bossBars=2 / bossSegments=2`。
- t10 客机退场失败同样是夹具问题：`SpawnManager.Despawn` 对被产品关掉行为的副本无效，
  改成 `UnityEngine.Object.Destroy` 后才走产品自己的移除扫描。

## 仍未通过的两条（产品缺口，不是通道未实现就当豁免）

1. `intro.bodyDummyAndWeapons`：
   - A 端：`intro=250`、`gunHidden=500`、`dummyShown=250`，但 `restored=0`、`cleared=0`
     —— 原生 `BulletBrosIntroDoer.EndIntro` 的恢复窗口在 `m_isRunning` 清位之后，
     t10 只在入场相位内采样，因此结构上必然读不到。已加 `PhasePostIntro` 跨窗采样。
   - B 端：`smileyIntro=0 shadesIntro=0`，`dummyShown=238`、`gunShown` 恒 0。
     产品的客机入场素材通道（`BossFrame` bit3/bit4 + `DrawBossIntroActors`）只画**一具**
     通用 sprite，而且 `EtgMultiplayerEnemyVisuals` 的双子窗口判据靠 `clipName=="intro"`
     —— 客机副本从未收到 `intro` clip 下标，所以双子双体入场、shadow dummy 与武器恢复
     在客机没有真实回放。这是产品缺口，`uncovered` 里的 channel-absent 不能当成验收豁免。
2. `enrage.*` / `clientEnrage.vfx`：`BroController.EnrageCR` 生成 `enrageVfx`（`SpawnManager.SpawnVFX`）
   与 `overheadVfx`（`PlayEffectOnActor`），产品没有任何把这些实例同步到客机的通道。

## 下一步

在 `src/EtgMultiplayerEnemyVisuals.cs` / `EtgMultiplayerBosses.cs` 里补：
双体入场 clip 下发与回放、`BroController` 的 enrage 事件（clip/heal/藏枪/染色/VFX）下发与回放；
随后用同一验收口径重跑 `t11`，并补 analyzer golden 与性能切片。

## t9–t19 追加观察（2026-10-26）

夹具侧又修掉五处会制造假结论的读数，每一处都有原生行号对照：

- `Instance` 取法错误（`GetProperty` 对公开静态字段恒 null），`enemyStates` 永远读空。
- 血条 `m_healthHavers` 只由原生 `AIActor.OnEngaged` 注册（`decompiled/AIActor.cs:2477-2537`），
  受控竞技场从不造成伤害 ⇒ 夹具必须翻同一个原生 `HasBeenEngaged`。
- 原生入场 `FrameDelayedTriggerSequence` 延迟一帧才置 `m_isRunning`，且在
  `PreventPausing` 为真时直接 `yield break`（`decompiled/GenericIntroDoer.cs:537-566,:637`）。
  旧夹具把"未在跑"当"已完成"，于是整段观察都跑在入场自带的 0 倍时间缩放下
  （t15/t16：`Time.timeScale=0.000`、`IsBossIntro=1`），并把倍率持有者先销毁，
  `ClearMultiplier` 永远无机会执行（`sources=<destroyed>=0` 跨 case 传染）。
- 原生 `BossCard` 相位等 `BossCardUIController.CoreSequence`
  （`decompiled/GenericIntroDoer.cs:355-369`、`BossCardUIController.cs:319-380`），
  客机不能用 12 秒通用相位超时去等它（t19 的 `INVALID(timeout:peer-intro)`）。
- 退场销毁副本要显式 `BraveTime.ClearMultiplier`；`SpawnManager.Despawn` 对被产品关掉行为的
  副本无效。

产品侧目前仍缺的两项未被这些修正掩盖：客机双体入场 clip / shadow dummy / 武器恢复没有通道，
`BroController` 的 enrage VFX（`SpawnManager.SpawnVFX` / `PlayEffectOnActor`）没有通道。

## t20/t21：单存活 case 的两个额外根因

- 第二次 case 的 `INTRO complete` 是在 `m_isRunning` 尚未置位的间隙里被误判出来的，因此
  夹具在第二次入场才刚起跑时就进入 KILL。已改成必须观察到「running 由 false→true→false」
  才算完成；同时 `INTRO gate` 把 `preventPausing/isBossIntro/timeScale/sources` 记录到日志。
- 受控夹具的退场若只 `Destroy`，会同时跳过两条原生清理：`HealthHaver.EndBossState`
  （注销 boss 血条）与 `GenericIntroDoer` 自身的收尾（清 0 倍时间缩放）。
  结果是下一个 case 量到 `bars=4/segments=4` 和永久冻结。已改成先走原生 `EndBossState`、
  停入场协程、清倍率，再销毁；这是夹具的清理方式，不是产品验收标准。

## t21：每 case 重置不全

`AdvanceCase` 的每 case 重置仍缺 `introStarted=false`（只改了 `Reset()`），所以第二个 case
沿用上一 case 的「running 已观测」标记，再次踩进 `m_isRunning` 尚未置位的间隙并提前宣布完成。
这是代码层能直接证明的夹具缺陷，不是产品结论；已补齐并记录 `INTRO complete phase=` 作为对照。


## t23–t25：方向动画、0xD0 与双体入场（当前候选）

- t23 产品候选 `F1F22797BE13C1013B343A4BF903B52ED096EB3ADF514E56189D4E7C27505395`。
  A 的 pair 与第一次 Smiley 存活档通过；B 的方向动画已实际到 `anger`，狂暴 tint 过渡采样 33 次。
  B 的 `clientEnrage.vfx=0`，入场 body/武器窗仍为 0。第 2 次 Smiley 档 `intro-owner-gone`，
  wrapper 未进入 analyzer，整窗不通过。清理 61,412,298 → 4,875,310 字节，双进程 disposed=true。
- t24 加入真实 VFX 实例与产品计数。A `BOSS-ACTOR-VISUAL tx` 连续 13 次，B
  `productVisualReceived=0`。定位到 0xD0 漏登记 `EtgMultiplayerWorld.IsWorldPayload`，
  在 envelope 入口被静默拒绝；dispatch/IsCompletePacket/TransportPolicy 已有不等于白名单已有。
  B 的 BOSS-ANIM 同时给出 `stClip=27`（intro）但本地 `clip=idle`，说明不是快照缺帧，
  而是本地自由播放覆盖了线上 intro。t24 后续档 `intro-owner`，整窗不通过；清理
  61,234,056 → 4,859,883 字节，双进程 disposed=true。
- t25 修正两处：登记 0xD0 world payload；带原生血条的 Boss 副本在
  `ApplyEnemyBodyFrame` 直接按权威 clip/frame 贴图，不让本地 idle 覆盖入场。保留
  `frameIndex=255` 的“无当前 clip，保持现状”语义；普通敌人的 #242 本地平滑播放不变。
  这不是另一套 Twins 入场脚本。0xD0 只携带 Bro 狂暴的当前开关与逐实体序号；
  客户端从同 prefab 实例化 `enrageVfx`/`overheadVfx`，不改血、攻击、移速或 EnrageCR。
- 原生 `BroController.enrageAnim="enrage"` 经 `DirectionalAnimation.GetInfo` 映射为根 clip
  `anger`。夹具与产品的藏枪 clip 集合都改为解析方向映射；有限 enrage 结束后，
  `enrage.clip` 判“窗口内到达过”，不再要求最终 clip 仍是 enrage。B 的退休起点用本端收到
  kill 信号的帧，不把两端 frame 时钟混用。
- 离线：产品 BuildOnly、Twins CompileOnly 通过；BossActorVisual wire 11 checks；
  analyzer 10 golden（含 intro/VFX/tint/retirement 负控）通过；revision 单源 9 checks 通过。
- 验收边界不变：t25 结果未出前 #79 保持 open；受控真实 prefab arena 不等于自然路线，
  音频未达到 L4，人耳、GPU、跨机与 Steam 终验未覆盖。

## t26–t40：0xD0 通道、副本动画与最终候选双端通过

### 产品缺陷（按发现顺序，全部有反编译或原生行号对照）

1. **0xD0 在 envelope 入口被静默丢弃**（t24）：dispatch、`IsCompletePacket`、
   `TransportPolicy` 三处都登记了，唯独 `EtgMultiplayerWorld.IsWorldPayload` 白名单没有，
   于是 A 端 `BOSS-ACTOR-VISUAL tx` 连续 13 次、B 端 `productVisualReceived=0`。
   只补白名单一行即打通；"通道已实现"不等于"白名单已放行"。独立复核确认过该行。
2. **Boss 副本的本地动画器盖掉线上入场**（t25）：`stClip=27`（intro）已到达，但副本
   本地 `tk2dSpriteAnimator` 在缩放时间里自由跑 idle 并覆盖贴图。`ApplyEnemyBodyFrame`
   对带原生血条的 Boss 副本改为直接按权威 clip/frame 贴图；`frameIndex=255`
   仍是"权威无当前 clip，保持现状"，普通敌人 #242 的本地平滑播放不变。这不是另一套入场脚本。
3. **客机狂暴 VFX 没有通道**（t23–t38）：副本刻意不跑 `BroController.EnrageCR`，
   因此 `enrageVfx`/`overheadVfx` 不会自行生成。新增 0xD0 `MsgBossActorVisual`
   （16B：magic/type/kind/flags/revision/id/sequence/reserved），主机读
   `BroController.m_isEnraged` 变化即发、随后活跃 0.5 s / 静默 2 s 重发；客机按逐实体
   序号去重后从同 prefab 实例化，`overheadVfx` 按原生 1.5 s 后
   `PlayAndDestroyObject("rage_face_vfx_out")` 退休。只回放表现：不改血、攻击概率、
   移速和任何伤害，也不跑原生狂暴协程。
4. **id 0 被我自己的校验器拒绝**（t37）：`EntityIdAllocator` 的注释明确
   "ids start at 0 and 0 is never a sentinel"，而 `BossActorVisualWire.Valid` 当时要求
   id≠0，主机发 `id=0` 时客机整帧丢弃。改成只要求序号非零。这是产品/校验器缺陷，
   不是夹具读数问题。

### 夹具与包装缺陷（不是产品结论）

- 方向动画：`bro.enrageAnim == "enrage"` 是**动画名**，根 clip 经
  `DirectionalAnimation.GetInfo(angle)` 解析为 `"anger"`。夹具和产品的藏枪 clip 集合
  都用同一解析；`enrage.clip` 判"窗口内到达过"，不要求最终 clip 仍是 enrage。
- VFX plan 原先用空格分隔 `key=value`，而成名 prefab 是 `VFX_Bullet_Bro_Rage 2`（含空格），
  客机因此把两端都读成 authored=false。改为 TSV `key\tvalue`。
- 客户端贴图判据：`stClip` 下标必须按产品同一顺序的动画器解析（先 `GetComponent`，
  再 `GetComponentInChildren`），并用 `actor.sprite.spriteId` 与目标 clip 逐帧精灵比对，
  不能只看下标。
- tint 变更计数：逐帧 `0.02` 阈值在 1 秒 lerp 上永不触发（t35 `tintChanges=0` 而原始
  颜色变化 192 次）。改为相对"已提交基线"的漂移累积。
- 双窗口并排会真实丢焦点，`GameManager.OnApplicationFocus` 在 `PreventPausing` 清位时
  暂停并注册 0x `_GameManager` 倍率，整个观察窗 `timeScale=0.000`。夹具加 A 侧
  `EnsureUnpaused()`（走原生 `Unpause()`），日志 `STAGING resumed paused game`。
  这是观测前置，不是产品判据。
- 收据 PASS 但包装抛错：`AllReceiptsPass` 当时只找 `"verdict": "PASS"`（带空格），
  写入端是 `"verdict":"PASS"`。两种都接受。
- analyzer 从不执行：`& $python.FullName` 在 `Get-Command python` 返回空 `FullName`
  的 `ApplicationInfo` 上抛 "expression after '&' … not valid"，改为 `$pythonPath` 解析链
  （Source/Path/Definition/内置路径）。analyzer 另需把 A/B 两个 role 目录合到同一
  临时根只跑一次，否则每个 case 都报 `missing-peer`；`twins-pair` 的 survivor 字段是
  合法 `null`，已列入 `NULLABLE_TOP`，不再算缺字段。
- 第三档（第二个单存活方向）此前多次 `intro-owner-gone` / `intro-owner` /
  `timeout:replicas` / `TickSpawn` 空引用：加了 `StaticReferenceManager.AllEnemies`
  回退、带名 spawn 失败保护与一次性有界 respawn，最终用 `-Cases` 每窗只跑一个方向。
- t30/t39 `FRAME_HEARTBEAT_STALLED`（B 端 10 s 处、无任何 receipt）是启动期
  大厅/楼层基础设施停顿，不是产品判据；同候选 t40 直接通过该阶段。

### 行尾与构建身份

- 五个被编辑器写成 CRLF 的文件转回仓库的 LF：转码前 `tests/RealPlayBossPresentationTwinsCase.cs`
  的 diff 是 2041/2014 行假差异，转码后是真实的 28/1 行。转码后重跑 wire 11 checks、
  analyzer 10 golden 全绿。
- `build_and_run.ps1 -BuildOnly` 在本机**字节不可重复**：同一源集连续三次得到
  `19C7D068…`、`60DAF7BB…`、不同的 SHA256（含编译期时间戳），因此产品身份以被实际加载的
  DLL 字节为准，不用"重新构建应得到同一哈希"作为等价证据。本轮已恢复被测字节
  `C13B827F4E2CECE288492097F35FCD3B0E479B92E527262449151188704D849C`。
- 夹具身份：`RealPlayBossPresentationTwinsCase.cs` `5FF28766…`（CRLF，即被测那份）、
  `RealPlayBossPresentationTwinsChecks.cs` `2349E60C…`，与 t40 `source-hashes.json` 一致。

### t40 最终候选双端结果

候选 `C13B827F4E2CECE288492097F35FCD3B0E479B92E527262449151188704D849C`，
`-Cases "twins-pair,twins-shades-enraged"`，`-Seed 123456789`，单重复。
wrapper `NATIVE_OBSERVED_REVIEW_REQUIRED`、`receipts=4`、analyzer `exit=0`、
`WINDOW cases=2 failures=0`，双进程 `disposed=true`、`failures=[]`。
t38 已在同一候选上单独跑通 `twins-smiley-enraged`（analyzer `PASS`）。
三个 variant 因此在同一候选上各有 receipt：

| case | 双端 | 关键实测 |
| --- | --- | --- |
| twins-pair | A/B PASS | 两具独立 GUID、`bossBars=2 segments=2`；入场两具各 381/373 帧、`dummyShown` 381/373、`gunHidden` 762/746、`restored` 2612/2618、`cleared` 1665/1661；`noIntroReplay` 双端 0 |
| twins-smiley-enraged (t38) | A/B PASS | A 存活者 `enragedFrames=784`、body VFX live 783、overhead 181、tint 45 次；B `productVisualReceived=1`、body/overhead 各生成 1 次、`bodyLive=713`、`overheadLive=211`、tint 31 次；死亡兄弟 A `gone=1894` / B `gone=2016` |
| twins-shades-enraged | A/B PASS | A `enragedFrames=763`、body 762、overhead 180、tint 44；B `productVisualReceived=1`、`bodyLive=667`、`overheadLive=196`、`tintChanges=33`、`clipEnrageFrames=170`；狂暴 tint 双端 `A=(0.627,0,0,0.641) B=(0.627,0,0,0.639)`；死亡兄弟 A `gone=5054` / B `gone=5209`、存活者 `deadFrames=0`；`retirement.deadBrother frames=102`；`enrage.heal before=310 after=310 max=400`；`moveSpeed 0→5`；行为概率表 `SpawnReinforcementsBehavior 0.1→0`；`noIntroReplay` 双端 0 |

### 性能（同轮原生帧表按 case 窗口切分，非 GPU/跨机/Steam 终验）

- A `twins-pair` 帧 200–2517：2318 帧，p50 8.377 / p95 10.763 / p99 16.987 ms，>50 ms 1 帧（51.8）。
- B 同窗 2293 帧：p50 8.280 / p95 10.253 / p99 13.351 ms，>50 ms 0。
- A `twins-shades-enraged` 3241–5209：1969 帧，p95 10.316 / p99 11.240 ms，>50 ms 0。
- B 同窗 3388–5209：1822 帧，p95 10.589 / p99 13.141 / max 66.875 ms，>50 ms 1（66.9）。
- 死亡→兄弟消失窗（A 103 帧 / B 103 帧）：p95 9.645 / 10.583 ms，>50 ms 0。
- 被排除的首帧尖峰（A 1135 ms、B 24123 ms）都在 `frame<=138` 的启动期
  （`FRAME-SPIKE` 同期 `pluginFrame` 0.9–5.4 ms，即插件自身不在其中）；
  t40 的 137/138 帧是 B 端 24 s 主线程停顿，与 `FRAME_HEARTBEAT_STALLED` 同源，不计入 case 窗。

### 离线

产品 BuildOnly 通过（`BUILD-OK NOT-DEPLOYED`，无新增告警）；wire 11 checks；
analyzer 10 golden 逐目录核对"只挂预期单元格"全部 OK（含 intro/VFX/tint/tint-transition/
retirement/client-vfx 负控与 invalid-missing）；`REVISION_SYNC_OK revision=141 checks=9`。

### 验收边界

受控真实 prefab arena 不等于自然房间路线；`uncovered` 保留
`enrage-audio(not-independently-isolated)` 与 `post-enrage-speed-on-client(indirect)`；
音频只到 L2/L3，无 L4 人耳/录音；无 GPU、跨机、Steam 或异地四端终验。

### 清理

t40：62,439,842 → 5,033,926 字节（wrapper `cleanup.bytesAfter`），范围
"receipts+analysis+logs+identity+frame tables；删除隔离运行副本与缓存"。
t38：54,854,381 → 2,725,988；t39：54,653,555 → 1,650,649；t37：55,079,917 → 2,784,012。
本轮新增临时编译目录 `build/t40-wire`、`build/t40-wire2` 已在离线复验后清除。
