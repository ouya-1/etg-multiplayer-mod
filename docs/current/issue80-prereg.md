# #80 加特林鸥（Gatling Gull）入场/落地与群鸦退场 —— 预注册（a2 lane）

> 当前状态行（发给 sisyphus 的原文）：
> `L80 | 实现 | dae705f4 | 需要:签章 | epoch_ack:5 | 阻塞:无 | rebaselined:a6b820f→dc96827, plan-updated:yes`

本文件是本 lane 的**预注册**：先写清范围、基线、原生链路（file:line）、缺口、实现方案与验收判据，
再动产品代码。任何实现偏差必须回到本文件补充"偏差登记"，不得事后改写已写下的判据。

---

## 0 身份与基线

| 项 | 值 |
| --- | --- |
| 票 | #80 加特林鸥 Gatling Gull（普通一层）入场羽毛、落地、群鸦退场；实例 `bossintro-gull` |
| lane | `hephaestus-80-a2`（a1 已 tombstone，本 lane 唯一执行者） |
| worktree | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\80-a2` |
| 分支 | `wt/80-a2` |
| baseCommit | `dc968279ba7821d7ed40c61ab7939049a60afdb3`（epoch 5 起 rebase 到最新 main；见 §0.2） |
| 远端 | `origin/main` = 同一提交（本 lane fetch 后核对） |
| epoch | 5（实现期按 epoch 5 重放定位/接线；见 §0.2） |
| 入口 | 定位 → 计划 → 实现（本文件同时承载三者） |

### 0.1 候选身份 = 本次构建事实（不作可复现声明）

同一个 `src` 在不同次构建得到过不同 `dll` 的 sha256（历史实测：34d2ad1 与 9f6ab46 两次构建的
`build/EtgMultiplayerMod.dll` 哈希不同），因此**不声明"同源码必得同哈希"**。候选身份只登记"这一次构建的
事实"三元组，且随候选一起报告：

1. `HEAD`（= baseCommit 或本 lane 提交；本 lane 提交前为 baseCommit）；
2. 构建时刻（ISO8601，本机时区）+ 编译器 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`；
3. `build/product-compile.rsp` 的 sha256（响应文件逐行记录了全部 `-r:` 引用、全部 `src/*.cs` 顺序与
   `-resource:` 素材，见 `build_and_run.ps1:47-53`）；
   另附 `build/EtgMultiplayerMod.dll` 的 sha256 与 `src` 文件数，便于事后核对"是不是这一份"。

> 结论句（写进证据回执）：**"候选 = 本次构建事实：HEAD/deployed-at/rsp-sha256/dll-sha256 见附表；
> 不声称可由同源码复现同一 SHA256。"**

### 0.2 rebaseline 记录

- 起始基线 `a6b820f`（本 lane 建 worktree 时的 main）。
- 定位过程中 main 前移三次（用户授权的 #84 WIP 合并进来）：`62a41bc → 34d2ad1 → 9f6ab46 → de8a41c`；
  每次都做了 ff 合并并重放定位，报告过 `REPLAN_DONE | patchHash8=-（无提交）| epoch_ack:N`。
- 本 lane 定位时的基线复核表（`de8a41c` 时点；现基线已前移到 `dc96827`，本票 5 个文件未被后续提交改动）：

| 文件 | 变化 | 复核结论 |
| --- | --- | --- |
| `src/EtgMultiplayerBosses.cs` | +53 行（Meduzi 视觉通道） | `:182` 广播、`:440-568` 客户端应用、`:570-614` 替身绘制、`:793-851` 羽毛重放、`:853` 销毁、`:895-977` 客户端演出起止、`:1022-1038` 清理，语义与定位时一致 |
| `src/EtgMultiplayerAuthoredAudioCapture.cs` | +14 行（#220 uplift lane） | `:842-901 PostAuthoredAudio`、`:939-947` owner 解析、`:991-1013 ObserveAuthoredAudio` 语义未变 |
| `src/EtgMultiplayerMod.cs` | +20 行 | `:1235 InstallNativeCorpseHooks`、`:1274 InstallBossAssemblyHooks`、`:1651 TickGullOutro`、`:5476/:5966/:6198` 路由未变 |
| `src/EtgMultiplayerBossAssembly.cs` / `GullOutro.cs` / `GullOutroWire.cs` / `Corpses.cs` | 未变 | 行号可直接引用 |
| `tests/*`（Gull 夹具/包装/分析器/runner/arena 注册） | 未变 | 行号可直接引用 |

- epoch 5：main 前移到 `89bf7d2`（#82），本 lane 先 `git merge --ff-only` 跟进；随后 main 继续前移
  `0522972`（#93）→ `52fc407`（#85 合入）→ `dc96827`（#92），本 lane 把**单条提交** rebase 跟进
  （**未 reset**；#82/#93/#85/#92 都没有触碰本票的 5 个文件，零冲突）。每次 rebase 后
  `git diff --binary $(git merge-base main HEAD)..HEAD -- src tests` 的 sha256 不变（= `dae705f4…`），
  说明本票 delta 未变。现基线 = `dc96827`。
- 本 lane 自己的 W3 接线会使 `src/EtgMultiplayerBosses.cs` 的后续行号漂移 ≤ +5，引用该文件时以本提交为准。
- **patchHash 口径（epoch 5 起）**：`sha256(git diff --binary $(git merge-base main HEAD)..HEAD -- src tests)`，
  即**只含本 lane 那条提交自身的 delta**；docs（含本文件）不计入。
- **提审前的 G1' 合并前编译门**（epoch 5 要求）：在游戏根 `etgm-80-gate` 建 detached worktree 指向候选 sha →
  先 `New-Item -ItemType Directory -Force <gate>/build`（新 worktree 无 `build/`，否则 rsp 写入失败）→
  在该 gate 跑 `build_and_run.ps1 -BuildOnly` → 报 BUILD_EXIT/error CS/warning/DLL sha+bytes/src 文件数 →
  `git worktree remove --force` + prune。本 lane 仍不启动游戏、不部署、不碰主线工作区。

- **基线含未验收的 #84 WIP**（#84 票仍 open）。本票新增代码**不调用** #84 的 Meduzi/AuthoredAudio 路径
  （不 Patch、不改其文件），但基线本身包含它；若 #84 日后被判失败，本票证据可能需要重跑。
  原文写进证据回执：**"基线含未验收 #84 WIP（#84 票仍 open），若 #84 日后被判失败，依赖它的证据可能作废。"**

---

## 1 六项强制申报

### ① 允许路径（读）

- `decompiled/**`（原生事实来源；只读）
- 当前 `src/**`、`tests/**`、`tools/**`、`docs/current/**`、`build_and_run.ps1`
- Git 元数据（`git log/show/diff/status/worktree`；不改写历史、不 reset、不 rebase 他人工作）

**禁止**：读上一会话的 issue 文档/旧计划/旧证据/旧候选分支；cherry-pick 旧提交；checkout/merge/cherry-pick
`wip/84-scream2`（及其派生分支）；触碰主工作区 WIP。原生链路只从 `decompiled/` + 当前 `src/**` + 票面范围推导。

### ② write_files（需签章批准后才动 `src/`、`tests/`）

| # | 路径 | 性质 | 预算 |
| --- | --- | --- | --- |
| W1 | `docs/current/issue80-prereg.md` | 本文件（唯一已批准写路径） | — |
| W2 | `src/EtgMultiplayerGullIntroPresentation.cs` | 新增：客机侧 Gull 入场演出重放（音效/音乐/落地震动/入场 clip 事件） | 预算 360 / 实测 431（超 71，见 §4.5 D7；51 行为逐相位→原生行号注释，删除后行为不变） |
| W3 | `src/EtgMultiplayerBosses.cs` | 3 处接线（调用/销毁/清理），不改既有语义 | ≤ 12 行净增 |
| W4 | `src/EtgMultiplayerGullOutro.cs` | 1 处接线（客机收到退场复制体时结束 Boss 音乐） | ≤ 6 行净增 |
| W5 | `tests/RealPlayBossPresentationGull.cs` | 夹具：删 2 条已失效 product-gap 声明；新增客机侧断言（震动/音效/羽毛） | 净增 ≤ 90 行 |
| W6 | `tests/analyze_gull_presentation.py` | 分析器：`UNCOVERED_REQUIRED` 去掉 2 个 token；新增跨端音效集合核对；自检同步 | 净增 ≤ 60 行 |

> 预算实测见 §4.5 D7/D8：W2 实测 431 行（超预算 71 行，已登记）；W3/W4/W5/W6 均在预算内。

**不计划改**：`tests/test_bossintro_gull_native.ps1`（wrapper 的 record 准入/静态身份/INVALID 分类一律不动）、
`tests/run_real_play_probe.ps1`、`tests/RealPlayProjectileInstanceArena.cs`、
`tests/projectile-instances/bossintro-gull.json`、`src/EtgMultiplayerMod.cs`（含 #93 独占 token）、
`src/EtgMultiplayerAuthoredAudio*.cs`、`src/EtgMultiplayerMeduzi*.cs`、`src/EtgMultiplayerBossDeath*.cs`、
`src/EtgMultiplayerBossChildren.cs`、`src/EtgMultiplayerCorpses.cs`（仅在 `GullOutro.cs` 内加钩子）。

### ③ watch_files（只读监视；若发现别人改了要停下重放定位）

`src/EtgMultiplayerMod.cs`、`src/EtgMultiplayerBossAssembly.cs`、`src/EtgMultiplayerAuthoredAudioCapture.cs`、
`src/EtgMultiplayerAuthoredAudioPlayback.cs`、`src/EtgMultiplayerCorpses.cs`、`src/EtgMultiplayerBossDeathView.cs`、
`src/EtgMultiplayerRoomMusic.cs`、`src/EtgMultiplayerWorld.cs`、`src/EtgMultiplayerGullOutroWire.cs`、
`tests/test_bossintro_gull_native.ps1`、`tests/run_real_play_probe.ps1`、`tests/RealPlayProjectileInstanceArena.cs`、
`tests/projectile-instances/bossintro-gull.json`、`docs/current/**`（main 上的状态文档）。

### ④ 验收映射（详见 §6）

| 票面验收点 | 本票判据 | 证据来源 |
| --- | --- | --- |
| N1 入场：客机看到同一段入场（替身/枪/影子/镜头/UI/Boss 卡） | 夹具既有 A/B 断言（不改） | 两端 receipt 的 phases/phaseRows/captures |
| N1 落地：客机重放 phase 9 落地屏幕震动（同一 `ScreenShakeSettings` 身份） | 新增 B 侧 `landingShakeSeen` + 震动行 `matched=landing` | 两端口回执 `screenshakes` 行 |
| N1 音效：客机听到 6 处脚本直呼 + 入场 clip 的动画事件音 | 新增 B 侧脚本直呼集合齐全 + 分析器跨端 `A ⊆ B` 集合核对 | 两端口 `audio` 行 |
| N1 音乐：客机播 `Play_MUS_Boss_Theme_Gull`，在死亡/退场处结束 | 新增 B 侧音乐开始/结束行 | `audio` 行 + 分析器 |
| N1 入场羽毛：客机在 phase 11 生成同一 feathers VFX + `numFeathersToSpawn` 羽毛碎片 | 新增 B 侧 `featherSpawnCount`/`debrisSpawnCount` 断言 | 两端口 `spawns` 行 + 截图 |
| N4 死亡：主机死亡链（HealthHaver→EndBossState→killcam→EndBossMusic），客机收到尸体/隐藏本体 | 既有 A 侧断言 + 新增 B 侧音乐结束断言 | 两端口 `deaths`/`outro`/`audio` 行 |
| N5 退场：100 只乌鸦、本体收缩/隐藏、影子销毁、乌鸦飞散；客机复刻并播退场音 | 既有 A/B 断言 + 既有 `Play_ANM_Gull_Outro_01` 行 | 两端口 `outro`/`audio` 行 + 截图 |
| N2 战斗 / N3 转阶段 | 见 §4 矩阵：N3 原生无转阶段（N/A）；N2 只引用既有通道，不重验 | 引用 `src`/`decompiled` 行号 |
| N4/N5 灯光、环境恢复 | 票面标 U/U ⇒ N/A，归灯光/房间票；本票不声称 | `GatlingGullOutroDoer`/`IntroDoer` 全文件无灯光调用 |

### ④-bis 客机入场回放入口自证（Lead 裁定 2026-10-25；必须与 ④ 判据表同处）

**结论：本票归 B 类（已有专属实现）**——Gull 的客机入场由 `src/EtgMultiplayerGullIntroPresentation.cs` 实现，
不走「通用路径」当唯一入口；同时通用 0x70 帧的 **Gull 专属分支**仍在提供入场本体/替身素材（见下第 2 段），
两者叠加，因此本票窗口 **不记** `UNCOVERED(product-gap:client-boss-intro-gull-only)`。

1. **专属入口（B 类自证）**
   - 接线：`src/EtgMultiplayerBosses.cs:512` 在主循环里调用 `TrackGullIntroPresentation(frame, actor)`（同处注释 `:511` 明确指向本文件）；
     实现：`src/EtgMultiplayerGullIntroPresentation.cs:89` `TrackGullIntroPresentation(BossFrame, AIActor)`（431 行文件）。
   - 覆盖项（每条都在本文件内，行号可核）：相位应用 `:191 ApplyGullIntroPhase`；脚本音效 `:253 PostGullIntroEvent`（6 处 `AkSoundEngine.PostEvent`，
     `decompiled/GatlingGullIntroDoer.cs` 相位 2/4/5/7/8/10/12 处的 `Play_ANM_Gull_*`，见文件头注释 `:24-40`）；落地震动 `:283 ApplyGullLandingShake`；
     动画帧事件音 `:304 GullIntroClipEvent`；相位泵 `:336 PumpGullIntroVoices`；Boss 音乐 `:357 StartGullBossMusic`。
   - 为什么必须有它（原生不走通用挂点）：`GatlingGullIntroDoer` **不是** `GenericIntroDoer`（`decompiled/GatlingGullIntroDoer.cs:68-72` 自行 `room.Entered += TriggerSequence`），
     6 处脚本音频直呼 `AkSoundEngine.PostEvent`、直接落震动、直接切音乐 ⇒ 既有两条通道都覆盖不到（本文件头 `:7-20` 有逐条推导，另见 `src/EtgMultiplayerBossAssembly.cs:165-173`、
     `src/EtgMultiplayerAuthoredAudioCapture.cs:939-947`）。
2. **通用路径在同一票上是什么角色（grep 复核：`grep -n "gull" src/EtgMultiplayerBosses.cs`）**
   - `:199` `frame.flags = … | (gull != null ? 8 : 0)`：bit3 **只有 Gull 置位**（Lead 已核成立）；
   - `:223-232` `introSprite/introPosition/introHeight`（+ `flags |= 16`）**只在 `if (gull != null && gull.gullAnimator != null)` 内**填；`:230-236` 枪 `flags |= 32` 同条件；
   - `:599` `if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }` ⇒ 通用入场替身对非 Gull Boss 一律早退；
   - 素材来源仍是原生 `GatlingGullIntroDoer`：`gullAnimator`（`decompiled/GatlingGullIntroDoer.cs:20`）、`gunObject`（同文件 `:54`）、影子 `actor.ShadowObject`（`src/EtgMultiplayerBosses.cs:238-245`）。
   ⇒ 即：**通用路径只承载 Gull（替身/枪/影子），Gull 的入场演出细节由本票专属文件承载**；两者不是二选一，缺一都不完整。
3. **判据落点（改的是窗口判定，不改 ④ 表里的正面断言）**
   - N1 入场的判定必须同时满足：① A/B 两端 `0x70` 帧 `phase` 序列一致（既有断言）；② B 端出现 `GULL INTRO` 行——`script audio event=…`、
     `landing shake replayed`、`boss music start`（本文件 `:261-262`、`:300-301`、`:370`）；③ B 端入场本体/枪/影子按通用帧就位（`src/EtgMultiplayerBosses.cs:599-616`）。
   - 缺 ①②③ 任一 ⇒ 该窗口 **`INCOMPLETE`**，不得 PASS，也**不得**改判成 `UNCOVERED(product-gap:client-boss-intro-gull-only)`（本票素材存在）。
4. **与 atlas 的「Gull-only 泛化」产品票的关系**：那是为 A 类票（如 #82/#85/#86）补通用素材；本票实现独立、不依赖泛化、
   也不因泛化落地而回退。若泛化改动 `src/EtgMultiplayerBosses.cs` 的 Gull 分支（`:199/:223-232/:599`），本票必须重跑 `-CompileOnly` 并在窗口里复核上面 ①②③。
### ④-ter 观察器离线自证（Lead 硬规则 2026-10-25；开窗前置）

**结论：观察器不是桩。** 每个票面字段 N1–N5 都由同一段离线可跑的纯逻辑产出真实数值；空字段只允许是「该相位确实没发生」，
且必须写成 `unobserved(phase-absent:<原因>)`；模板桩标记（gate 与 analyzer 里以 `not-implemented` 命名）**被两道门显式断言禁止**。

1. **实现位置（Unity 侧 + 纯逻辑侧同一文件）**：`tests/fixtures/boss-presentation-gull-room/RealPlayBossPresentationGatlingGull.cs`
   - 纯逻辑块（不含任何引擎类型，由门逐行截取编译）：`pure-observer:begin` `:26` … `pure-observer:end`；
     累加器 `GullRoomAccumulator` `:72`（`Accept` `:97`、`Snapshot` `:143`）、字段文本 `GullRoomText` `:164`、合成器 `GullRoomObservationComposer.Rows` `:195`；
   - Unity 采样（只读原生组件）：`SampleGullRoomFrame` `:296`（`GatlingGullIntroDoer.m_currentPhase/m_isRunning/m_phaseComplete/numFeathersToSpawn/feathersVFX/feathersDebris/m_animators/gullAnimator/gunObject/m_shadowAnimator`、`GatlingGullOutroDoer.CrowVFX/m_extantCrows`）；
   - 回填共享结构：`SummarizeGatlingGullRoomObservation` `:341`，`:345-:349` 依次写 `GatlingGullObservation.N1..N5`，`:350` 状态固定 `INCOMPLETE(read-only-sample-only)`，逐字段日志 `:366-370`。
2. **每字段判据（写进 observation 的内容）**

| 字段 | 判据条件 | 合成最小用例（gate 实跑输出） | 相位缺失时的写法 |
| --- | --- | --- | --- |
| N1 入场 | phase 区间 + runFrames + running/ended + feathersExpected + vfx/debris/clip + animator/shadow/gun | `sampled(intro): phases=0..14 runFrames=26 running=1 ended=1 feathersExpected=15 vfx=GullFeathersVFX debris=GullFeatherDebris clip=fly animators=4 animatorEnabled=1 shadowEnabled=1 gunActive=1` | 无任何采样 ⇒ `unobserved(phase-absent:no-samples)` |
| N2 战斗 | samples + phase 区间 + gun/animator/shadow + `damage=shared-harness`（伤害归共享夹具） | `sampled(combat): samples=33 phases=0..14 gunActive=1 animatorEnabled=1 shadowEnabled=1 damage=shared-harness` | 同上（全字段 no-samples） |
| N3 转阶段 | phase 区间 + `native=none(...)`（原生 `GatlingGullIntroDoer` 无转阶段，票面 N/A） | `sampled(transition): phases=0..14 native=none(GatlingGullIntroDoer has no phase transition; ticket cell N/A)` | 同上 |
| N4 死亡 | bossRetired + outroSeen + crowMax | `sampled(death): bossRetired=1 outroSeen=1 crowMax=100` | 未到退休 ⇒ `unobserved(phase-absent:retirement-not-reached)` |
| N5 退场 | crowMax + crowVfx + outroSeen + bossRetired | `sampled(retirement): crowMax=100 crowVfx=GullCrowVFX outroSeen=1 bossRetired=1` | 无乌鸦读数 ⇒ `unobserved(phase-absent:no-crow-data)` |

3. **负控（全部在离线门内，不静默 0、不崩）**
   - 采样落在退休之后 ⇒ 累加器 `Problems` 出现 `sample-after-retire`（gate 断言 `problems=1`）；
   - 首帧就没有 Boss 对象 ⇒ `sample-without-boss` 且 `samples=0`（gate 断言，不记 0 冒充观测）；
   - 乌鸦/退场输入缺失 ⇒ N5 显式 `unobserved(phase-absent:no-crow-data)`（不是 0、不是通过）；
   - 合成器任何一行出现桩标记 ⇒ gate `no-not-implemented-marker` 与 analyzer `observation ... is the template stub` 双门同时判红。
4. **门与原始输出（离线；`pwsh -File tests/fixtures/boss-presentation-gull-room/observation-gate.ps1`，在 gate checkout `72c8ab6` 内跑）**
   ```
   OBSERVATION-GATE-CHECKS checked=20 failed=[]
   OBSERVATION-GATE-PASS checked=12 failed=[]
   status PASS checks 28 failures []           # 同 checkout 的 route 静态门
   ```
5. **分析器侧（防「unobserved 当通过」）**：`tests/analyze_gull_presentation.py` 新增 `check_observation`（`:41` 起）——
   `roomEntry.observation` 存在时，任一 `Nx` 为空/`unobserved` ⇒ problem（→ INCOMPLETE）；`status` 为 `INCOMPLETE(...)` ⇒ **显式判「sample-only, not a pass」**；
   出现桩标记 ⇒ problem；自检新增 3 条负控（unobserved / sample-only-status / stub-marker），当前 `SELFTEST-PASS positives=2 negatives=20`。

### ⑤ 原生豁免：**不豁免**

- 本票的验收对象是"两只真实 peer 上同时看得见/听得见的演出"，只能由原生两 peer 窗口证明；
  不申请任何原生豁免。
- 本 lane **不得自己启动游戏**（协调硬约束）；原生窗口由 prometheus 执行，两轴都跑，`cameraView=room`。
- 唯一可离线完成的是编译门与夹具静态自检（`-CompileOnly`/`-ValidateOnly`/`--self-test`），它们**不能**代替原生证据。

### ⑥ 依赖自检：**无**

- 无 `blocked_by`；不等待其它票、不依赖其它 lane 的未合并分支。
- 不 cherry-pick、不 merge `wip/84-scream2`；基线里已有 #84 WIP（用户授权合并），仅作为**既有基线事实**，
  本票实现不调用其路径。
- 与 #298（房间 Entered 路由）的关系：本票沿用夹具的"显式 `TriggerSequence`"入口，房间事件路由仍由
  #298 的 harness 覆盖（`GullUncovered` 内保留该条声明，不删除）。

---

## 2 定位：原生链路（file:line）

### 2.1 触发入口

```text
房间进入：RoomHandler.PlayerEnter            decompiled/Dungeonator/RoomHandler.cs:779-786
          └─ DungeonMusicController.NotifyEnteredNewRoom            同文件 :786
          └─ RoomHandler.Entered.Invoke（OnEntered 绑定）           RoomHandler.cs:500, :557-559
放置配置：RoomHandler.ForceConfigure(room)   RoomHandler.cs:2306-2314（遍历 GetComponentsInChildren<IPlaceConfigurable>()）
          └─ ForceConfigure(gameObject2)                          RoomHandler.cs:2425
Gull doer：GatlingGullIntroDoer.ConfigureOnPlacement   decompiled/GatlingGullIntroDoer.cs:68-72
          └─ room.Entered += TriggerSequence                        :72
          └─ TriggerSequence(enterer)                               :189-192
             └─ StartCoroutine(FrameDelayedTriggerSequence)         :191, :194-253
```

- **`GatlingGullIntroDoer` 不是 `GenericIntroDoer`**（`class GatlingGullIntroDoer : TimeInvariantMonoBehaviour, IPlaceConfigurable`），
  绑定必须按类型找，不能套 GenericIntroDoer 的字段/相位。
- 客机侧这条链**整体不执行**：`src/EtgMultiplayerBossAssembly.cs:165-173 BossAssemblyIntroPrefix` 对
  `plugin.IsClient` 直接 `return false`，`TriggerSequence` 前缀被吞 ⇒ 客机没有原生入场、没有原生音乐/音效。
- 主机侧入场可被"编队闸门"接管：`src/EtgMultiplayerBossAssembly.cs:423-466 FindAssembledBossIntro`
  会在房间里找 `GatlingGullIntroDoer`（:452），`:468-488 StartAssembledBossIntro` 在 ack 齐后调用
  `gull.TriggerSequence(...)`（:477-478）；`:564` 是 ack 汇总点。这条不影响客机侧缺失事实。

### 2.2 调用层

| 层 | 位置 | 说明 |
| --- | --- | --- |
| 房间事件 | `GatlingGullIntroDoer.cs:72, :189-192` | `room.Entered` → `TriggerSequence` |
| 协程入口（首帧延迟 2 帧） | `:194-253` | 音乐/暂停/UI/相机/替身/枪/影子都在这里建立；`:252 m_isRunning=true` |
| 每帧驱动 | `:338-357 InvariantUpdate` | `m_animators[i].UpdateAnimation(realDeltaTime)`（**手动泵**，所以 `:247` 关渲染器、`:463` 关 animator 都不影响推进） |
| 相位机 | `:422-566`（switch 0..14） | 每相设置 `m_phaseComplete/m_phaseCountdown`，`InvariantUpdate` 里推进 |
| 动画事件 | `:255-265 HandleAnimationEvent` | `eventTag == frame.eventInfo` 时 `PostEvent(animationAudioEvents[i].eventName, base.gameObject)` |
| 结束 | `:267-317 EndSequence` | 相机/UI/渲染器/影子恢复，`:289-290 IsGone=false, State=Normal`，`:317 m_isRunning=false` |
| 羽毛系统推进 | `:583-586` | `feathersSystem.Simulate(realDeltaTime, ...)`（时间倍率为 0 时靠这里动） |
| 销毁 | `:600-607 OnDestroy` | 解绑、销毁替身/枪 |

### 2.3 N1 入场（相位 0–14，含落地）

| 相位 | 原生行为 | 行 |
| --- | --- | --- |
| 0 | 起手/等待 | `:424` |
| 1 | 走位/等待玩家 | `:434` |
| 2 | 影子动画器入列 + 影子 clip + 音效 `Play_ANM_Gull_Shadow_01` | `:442-452`（`:444-446`，`:449`） |
| 3 | 初始延迟计数 | `:453-456` |
| 4 | 替身渲染器开、描边开、影子 `shadow_out`、音效 `Play_ANM_Gull_Intro_01`、`gullAnimator.enabled=false`、播 `fly` | `:457-470`（`:459-464`） |
| 5 | 销毁枪、播 `pick_up`、音效 `Play_ANM_Gull_Lift_01` | `:471-478` |
| 6 | 影子 `shadow_in`、播 `fly_pick_up`、抬高 3 | `:479-489` |
| 7 | 播 `land_feathered` 后立即 `Stop()` | `:490-496` |
| 8 | `ToggleShadowVisiblity(true)`、影子 `shadow_out`、音效 `Play_ANM_Gull_Descend_01`、0.8s 后播 `land_feathered`、下降运动 | `:497-508` |
| 9 | **落地屏幕震动** `m_camera.DoScreenShake(landingShakeSettings, null)` + 1.5s | `:509-513` |
| 10 | 影子动画器出列、播 `awaken_feathered`、音效 `Play_ANM_Gull_Flex_01` | `:514-520` |
| 11 | 羽毛 VFX + `numFeathersToSpawn` 个碎片 + **羽毛震动** `featherShakeSettings` + 播 `awaken_plucked` | `:521-540` |
| 12 | 音效 `Play_UI_boss_intro_01` + `WaitForBossCard`（`:331-336`） | `:541-546` |
| 13 | `gullAnimator.enabled=true`、出列、`ForceUpdateControllerCameraState(RoomLock)`、相机移动 | `:547-557` |
| 14 | 销毁枪/替身 → `EndSequence` | `:558-566` |
| 资源 | `gullAnimator`（`:232-242`：`new GameObject("gull_placeholder")` + `tk2dSprite.AddComponent(base.sprite.Collection, spriteId)` + `tk2dSpriteAnimator.AddComponent(base.spriteAnimator.Library, DefaultClipId)` + 描边）、`gunObject`（`:243-246`，贴图 `gatling_gun_stationary`）、影子动画器（`:444`） |  |
| 生命周期 | 替身/枪在 `:563`/`:472`/`:560-562` 销毁；`OnDestroy` 兜底 |  |

### 2.4 N2 战斗

- 主体动画/移动：`AIActor` 原生 AI + `tk2dSpriteAnimator`；客机走产品既有"敌人身体帧"通道
  `src/EtgMultiplayerMod.cs:4086-4146`（`:4131 liveAnim.Play(clip, startTime, 0f)`，`:4134-4141` 相位漂移纠偏）。
- Boss 血条：客机 `src/EtgMultiplayerBosses.cs:979-1011 UpdateClientBossBars`（`:528` 起 flags bit1 才允许写血量）。
- 音效/音乐：音乐在入场已切（`:215`），战斗期不切换；战斗音效走既有 authored-audio
  （`src/EtgMultiplayerAuthoredAudioCapture.cs:145-156` 四处呼叫点、`:842-901 PostAuthoredAudio`）。

### 2.5 N3 转阶段

**原生不存在转阶段。** 依据：

- `decompiled/GatlingGullDeathController.cs:5-31`：只挂 `healthHaver.OnPreDeath`（`:7`）并在死亡时清 `SkyRocket`（`:19-30`），
  没有血量阈值/相位回调。
- `decompiled/GatlingGullIntroDoer.cs` 全文只有入场相位（0–14），`m_currentPhase` 属于入场协程，不是战斗转阶段。
- 票面 N3 三格本身标 U/U（无已确认原生来源）⇒ N/A，不发明相位边界。

### 2.6 N4 死亡

```text
HealthHaver 死亡：死亡 clip 选择/播放            decompiled/HealthHaver.cs:932-953
HealthHaver.EndBossState                         HealthHaver.cs:965-1008
  ├─ TriggerBossKillCam                          :989
  ├─ killcam 情形 → EndBossMusic()               :1001   （DungeonFloorMusicController.cs:195-201：Stop_MUS_Boss_Theme + Play_MUS_Victory_Theme_01）
  └─ 否则 → EndBossMusicNoVictory()              :1006
BossKillCam.TriggerSequence                      decompiled/BossKillCam.cs:61-104（:87 targetTimeScale=0.2，:89 停跟随，:90 手动相机）
BossKillCam.EndSequence                          BossKillCam.cs:111-136
  └─ hackGatlingGullOutroDoer.TriggerSequence()  :132-136（静态钩子字段 BossKillCam.cs:35，:106-109 每层清理）
GatlingGullOutroDoer.Start → 注册 killcam 钩子    decompiled/GatlingGullOutroDoer.cs:11-14
```

- 客机侧既有：`src/EtgMultiplayerBossDeathView.cs:22-41`（死亡演出视图流）、`src/EtgMultiplayerCorpses.cs:133`
  （尸体登记 → `RegisterGullOutroReplica`）、`src/EtgMultiplayerEnemyDeathProfiles.cs:171`（死亡 clip 复刻）。
- **缺口**：客机没有 `EndBossMusic`（产品全文 `grep EndBossMusic` 无命中），Boss 音乐在客机永远停在入场曲上。

### 2.7 N5 退场

| 原生行为 | 行 |
| --- | --- |
| `Start` 把 doer 交给 `BossKillCam.hackGatlingGullOutroDoer` | `GatlingGullOutroDoer.cs:11-14` |
| `TriggerSequence`：**退场音 `Play_ANM_Gull_Outro_01`**、`usesOverrideMaterial=true`、`IsPerpendicular=false`、100 只乌鸦 `SpawnVFX(CrowVFX, ..., ignoresPools:true)` | `:16-48`（`:18`、`:19-20`、`:22-46`） |
| `HandleSequence`：8s 等待 → 3s 收缩 → 死亡贴图 → 渲染器关 → 影子销毁 → 乌鸦 `destroyOnArrival` 飞散 | `:50-98`（`:77`、`:78`、`:82`、`:86-97`） |
| 乌鸦运动/销毁 | `GatlingGullCrowController.cs:24-73`（`:24` 随机 fps、`:67-70` `destroyOnArrival`） |

- 客机侧既有：`src/EtgMultiplayerGullOutro.cs:69-88` 注册复制体、`:107-262` 逐帧吃 `0xB7` 帧、
  `:255-259` 一次性重放退场音；wire 常量 `src/EtgMultiplayerGullOutroWire.cs:9 Message = 0xB7`；
  路由 `src/EtgMultiplayerMod.cs:5476/:5966/:6198`、`src/EtgMultiplayerWorld.cs:339`。
- **缺口**：客机退场结束后 Boss 音乐不收（同上 §2.6），且入场音效/音乐整段缺失（§2.8）。

### 2.8 客机回放缺口（本票要补的只有这四处）

| # | 缺口 | 原生依据 | 客机现状 | 本票动作 |
| --- | --- | --- | --- | --- |
| G1 | phase 9 **落地屏幕震动** `landingShakeSettings` | `:509-513` | 只有 phase 11 羽毛震动（`Bosses.cs:843-844`）；`grep landingShake src` 无命中 | 新增重放，使用**本端**复制体 doer 的 `landingShakeSettings`（同一 prefab ⇒ 同一序列化值；夹具用引用相等匹配） |
| G2 | **6 处脚本直呼音效**（Shadow_01/Intro_01/Lift_01/Descend_01/Flex_01/Play_UI_boss_intro_01） | `:449/:462/:475/:501/:517/:542` | `grep Play_ANM_Gull src` 只有退场 `GullOutro.cs:258` | 按相位补发；宿主只发一次、客机一次，不重复 |
| G3 | **Boss 音乐** `Play_MUS_Boss_Theme_Gull` 开始 + 死亡处 `EndBossMusic` | `:215`；`HealthHaver.cs:1001` | 产品全文无 `SwitchToBossMusic`/`EndBossMusic` 调用 | 客机首帧入场（flags bit0+bit3）调 `DungeonFloorMusicController.SwitchToBossMusic`；退场复制体登记时 `EndBossMusic()`；清理兜底 |
| G4 | **入场 clip 的动画事件音**（`fly`/`pick_up`/`fly_pick_up`/`land_feathered`/`awaken_feathered`/`awaken_plucked` 上 `frame.eventInfo` 命中的 `AIActor.animationAudioEvents`） | `:232-242` 替身 + `:255-265`；`AIActor.cs:248, :2126, :2155-2165` | 客机替身是 `tk2dSprite` 贴图，**没有 animator**，事件永不触发；产品 `grep animationAudioEvents` 只在音频捕获处出现 | 客机建一个**隐藏替身动画器**（与原生 `:234-237` 同构造：`CreateRocketSprite` + `tk2dSpriteAnimator.AddComponent`），按相位播同名 clip，事件回调里按原生 `:258-264` 的规则补发 |

> 说明：客机仍**不执行**原生入场协程（`BossAssemblyIntroPrefix` 的 client 分支保持原样），本票只补"看得见/听得见"的
> 表现，不动权威性：镜头/替身/影子/血量仍由 `0x70 BossFrame` 逐帧驱动。

---

## 3 六列矩阵（本票定位结论）

图例：**C** = 现状已覆盖（不改，引用既有通道/断言）；**N** = 本票新增；**N/A** = 原生无此行为（给依据）；
**R** = 票外既有通道，本票只引用不重验。

| 列 \ 行 | N1 入场（含落地） | N2 战斗 | N3 转阶段 | N4 死亡 | N5 退场 |
| --- | --- | --- | --- | --- | --- |
| 身体动画 | **C** 主机替身 `GatlingGullIntroDoer.cs:232-242, :464,:474,:482,:494,:502,:516,:536`；客机 `Bosses.cs:592-613` 按帧画替身/枪 | **C** 敌人身体帧通道 `Mod.cs:4086-4146` | **N/A** 原生无转阶段（`GatlingGullDeathController.cs:5-31`；票面 U/U） | **C** 死亡 clip `HealthHaver.cs:932-953` + 客机死亡档 `EnemyDeathProfiles.cs:171` | **C** `GatlingGullOutroDoer.cs:19-20, :50-98`（收缩/死亡贴图/隐藏）；客机 `GullOutro.cs:107-262` |
| 附属对象 | **C** 影子（`:444-446, :499, :281`）/枪（`:243-246, :472`）；客机影子 `Bosses.cs:576-589`、枪 `:604-613` | **R** Boss 子物体通道 `src/EtgMultiplayerBossChildren.cs` | **N/A** | **C** 尸体 + killcam 钩子（`BossKillCam.cs:35, :132-136`）；客机 `Corpses.cs:133` → `GullOutro.cs:69-88` | **C** 100 乌鸦 `GatlingGullOutroDoer.cs:22-46`、影子销毁 `:82`；客机 bird 复制体 `GullOutro.cs:200-253` |
| 粒子拖尾材质 | **C** 羽毛 VFX/碎片 `:521-540`；客机重放 `Bosses.cs:807-851` + `:565-567 Simulate` | **R** 既有投射物/特效通道（本票不重验） | **N/A** | **R** 既有死亡特效通道 | **C** 乌鸦即 `SpawnVFX`（`:37`），客机按 sprite 状态复刻 |
| 灯光屏幕 | **N/A** 入场不改灯光/后处理（全文只在 `:216` 动时间倍率、`:219-220` UI、`:227-231` 相机） | **N/A**（Gull 无独立战斗灯光；票面 U/U） | **N/A** | **N/A**（票面 U/U，归灯光/房间票） | **N/A**（同上） |
| 镜头UI | **C+N** 相机 `:227-231, :447, :465, :484, :504, :552`；UI `:219-220`；小地图 `:251`；Boss 卡 `:541-543` + `:331-336`；客机 `Bosses.cs:895-929, :545-563, :931-977`。**N**：phase 9 落地震动 | **C** Boss 血条 `Bosses.cs:979-1011` | **N/A** | **R** killcam 慢动作 `BossKillCam.cs:87` + 客机 `BossDeathView.cs:22-41` | **C** 镜头恢复（`:270-271`；客机 `:963-970`）+ killcam 结束 `BossKillCam.cs:111-136` |
| 音效音乐 | **N** 音乐 `:215`、6 处脚本直呼、clip 动画事件（`:232-242, :255-265`） | **R** 既有 authored-audio 四呼叫点（`AuthoredAudioCapture.cs:145-156`）+ 音乐延续 | **N/A** | **N** 音乐结束（`HealthHaver.cs:1001`）；死亡 clip 事件音走既有 site 3 捕获（引用） | **C** 退场音 `GatlingGullOutroDoer.cs:18` / 客机 `GullOutro.cs:255-259`；**N** 音乐结束 |

**结论**：本票真正需要动的产品面只有 §2.8 的 G1–G4；其余格子要么已有通道（引用），要么原生无此行为（N/A，附依据）。

---

## 4 实现方案

### 4.1 新增 `src/EtgMultiplayerGullIntroPresentation.cs`（W2）

```text
partial class EtgMultiplayerPlugin
  // 常量
  GullBossMusicEvent = "Play_MUS_Boss_Theme_Gull"
  GulIntroScriptEvents: phase -> event   // 2:Play_ANM_Gull_Shadow_01 4:Play_ANM_Gull_Intro_01
                                        // 5:Play_ANM_Gull_Lift_01 8:Play_ANM_Gull_Descend_01
                                        // 10:Play_ANM_Gull_Flex_01 12:Play_UI_boss_intro_01
  GullIntroClips: phase -> clip           // 4:fly 5:pick_up 6:fly_pick_up 7:land_feathered+Stop
                                        // 8:(0.8s 后)land_feathered 10:awaken_feathered 11:awaken_plucked
  // 状态（按 boss id）
  sealed class GullIntroVoice { GameObject go; tk2dSpriteAnimator animator; int lastPhase; float delayedAt; bool delayedPlayed; bool stopped; }
  Dictionary<int, GullIntroVoice> gullIntroVoices
  bool gullBossMusicStarted; float gullBossMusicStartedAt; int gullIntroAudioPosts, gullLandingShakes, gullMusicEnds;
  // 入口
  void TrackGullIntroPresentation(BossFrame frame, AIActor actor)
  void PumpGullIntroVoice(int id, float dt)          // 逐帧 UpdateAnimation（等价 :354-357）
  void FinishGullIntroPresentation(int id)           // 销毁隐藏替身
  void ClearGullIntroPresentation()                  // 会话/换层兜底（含音乐）
  void StartGullBossMusic(AIActor actor) / void StopGullBossMusic(string why)
  void PostGullIntroEvent(string eventName, AIActor actor)  // 统一日志/计数
```

规则（逐条对应原生行）：

1. **只对 Gull 生效**：`(frame.flags & 8) == 0` 直接返回（bit3 = isGull，`Bosses.cs:199-200`）。
2. **相位推进**：记录 `lastPhase`，从 `lastPhase+1` 到 `frame.phase` 依次执行（10Hz 可能一次跨多相）：
   发脚本音效、播 clip、触发落地震动；`phase < lastPhase` 视为新演出（重置）。
3. **音乐**：首帧 `flags & 1`（入场运行）且 room 匹配（沿用现有 `roomMatch` 之后的调用位置，见 4.2）
   → `GameManager.Instance.DungeonMusicController.SwitchToBossMusic(GullBossMusicEvent, actor.gameObject)`
   （原生 `:215`，同样传 actor 根对象）。只发一次，`gullBossMusicStarted` 置位。
4. **脚本直呼**：`AkSoundEngine.PostEvent(name, actor.gameObject)`（原生同 `base.gameObject`）。
5. **落地震动**：`gm.MainCameraController.DoScreenShake(intro.landingShakeSettings, null)`
   （原生 `:510`；`intro` = `actor.GetComponent<GatlingGullIntroDoer>()`，用**本端**实例，保证引用相等可被夹具匹配）。
6. **隐藏替身动画器**（G4）：
   - `tk2dSprite voiceSprite = CreateRocketSprite(actor.sprite, "EtgmGullIntroVoice_" + id)`
     （等价原生 `:234-236` 的 collection/spriteId 来源）；
   - `tk2dSpriteAnimator animator = tk2dSpriteAnimator.AddComponent(go, actor.spriteAnimator.Library, actor.spriteAnimator.DefaultClipId)`
     （原生 `:237`），`animator.AudioBaseObject = actor.gameObject`（原生事件用 `base.gameObject`）；
   - `voiceSprite.renderer.enabled = false`（原生 `:247` 只关渲染器）；
   - `animator.AnimationEventTriggered += (a, clip, frameNo) => GullIntroClipEvent(actor, clip, frameNo)`（原生 `:240-241`）；
     回调体按原生 `:255-265`：`if (tag == clip.GetFrame(frameNo).eventInfo && GameManager.AUDIO_ENABLED) PostEvent(eventName, actor.gameObject)`；
   - `animator.enabled` 保持 true 直到首次看到 `phase >= 4` 再置 false（原生 `:463`），逐帧仍由 `PumpGullIntroVoice` 推进
     —— 与原生 `:354-357` 的手动泵一致（相位 0–3 原生确实是"LateUpdate + 手动泵"双推进，这里保持一致，不再自己发明）。
7. **清理**：`DestroyBossIntroActors(id)` / 收到 `(flags & 9) != 9` / `ClearBossState()` → 销毁隐藏对象并清 phase 状态。
8. **音乐结束**：`StopGullBossMusic` 只在 `gullBossMusicStarted` 为真时调 `DungeonMusicController.EndBossMusic()`
   （原生 `:1001`，含 `Stop_MUS_Boss_Theme` + 胜利主题），并计数/打日志；重复调用无副作用。

### 4.2 接线（W3：`src/EtgMultiplayerBosses.cs`，3 处）

| 位置 | 改动 |
| --- | --- |
| `:508-512` 附近（`DrawBossIntroActors(frame, actor); ApplyMeduziVisual(...); TrackGullFeatherPhase(frame, actor);`） | 追加一行 `TrackGullIntroPresentation(frame, actor);`。**放在 room 闸门之前**，与 `TrackGullFeatherPhase` 同层：Boss 音乐按原生是全局 2D 音乐，不应被"玩家在不在这个房间"挡住；替身/镜头仍由后面的 room 闸门决定 |
| `:853-863 DestroyBossIntroActors(int id)` | 追加 `FinishGullIntroPresentation(id);` |
| `:1022-1038 ClearBossState()` | 追加 `ClearGullIntroPresentation();` |
| `:565-567`（`if (clientBossIntro) foreach feathers Simulate(dt)`） | 追加 `foreach (int id in gullIntroVoices.Keys) PumpGullIntroVoice(id, dt);` 或等价循环 |

> 不改 `:440-455` 的应用逻辑、不改 `:182-250` 的广播、不改 wire 布局/协议版本。

### 4.3 接线（W4：`src/EtgMultiplayerGullOutro.cs`，1 处）

- `RegisterGullOutroReplica(int id, GameObject corpse)`（`:69-88`，仅 client 分支有效）末尾追加 `StopGullBossMusic("outro-replica");`
  —— 这是客机**唯一可靠**的"Gull 已死并进入退场"信号（尸体复制体登记），对应主机 `HealthHaver.EndBossState`
  的 `EndBossMusic`；两者相差"死亡→尸体登记"的网络延迟（≤ 一个往返，通常 < 200ms），在证据里如实登记。
- `ClearGullOutro()`（`:278-283`）追加 `StopGullBossMusic("clear");` 作换层/会话兜底。

### 4.4 时间基与权威性

- 相位粒度 10Hz：一帧跨多相时按顺序补齐（音效各发一次、震动各触发一次、clip 以最后一相为准——与原生最终状态一致）。
- 不新增任何权威数据；不改 `BossFrame` 字段；不改 `ProtocolRevision`。
- **客机在入场期间的确会被冻结时间**：`BeginClientBossIntro` 注册了
  `BraveTime.RegisterTimeScaleMultiplier(0f, …)`（`src/EtgMultiplayerBosses.cs:359-366` 的注释即为此事），
  因此 `Time.deltaTime == 0`。原生泵用的是 `realDeltaTime`（`decompiled/GatlingGullIntroDoer.cs:338`、
  `:354-357`，`TimeInvariantMonoBehaviour` 的未缩放增量）⇒ **隐藏替身动画器必须用
  `Time.unscaledDeltaTime` 泵**，否则入场窗口里动画一帧都不走。这是对计划 §4.4 初稿（"客机不缩放时间"）的修正，
  按"偏差登记"处理。

### 4.5 实现结果（与 4.1–4.3 计划的偏差登记）

已实现文件：`src/EtgMultiplayerGullIntroPresentation.cs`（W2，共 431 行；超预算 71 行，见 D7；
其中 `7-57` 共 51 行是"逐相位→原生行号"注释，删除后行为不变、验收面未改）、
`src/EtgMultiplayerBosses.cs`（W3，净 +10 行 ≤ 12）、`src/EtgMultiplayerGullOutro.cs`（W4，净 +6 行 ≤ 6）。

| # | 计划 | 实际 | 原因 |
| --- | --- | --- | --- |
| D1 | `animator.AudioBaseObject = actor.gameObject` | **不设置**，保持默认（= voice 自己的 GameObject） | 原生 `tk2dSpriteAnimator.ProcessEvents` 用 `AudioBaseObject` 发 `frame.eventAudio`（`decompiled/tk2dSpriteAnimator.cs:1020-1025`），而原生占位对象的该属性解析到自己（`decompiled/tk2dSpriteAnimator.cs:232-247`）⇒ 照原生即为"不设置"。`animationAudioEvents` 那条仍按原生 `:258-264` 发到 `actor.gameObject` |
| D2 | 动画器"保持 enabled 直到 phase >= 4" | 更精确：**相位 2 起开始手动泵**、相位 4 `enabled=false`、相位 13 恢复 `enabled=true` 并停止手动泵 | 原生 `m_animators` 是 `:445-446`（相位 2）加入、`:515`/`:550` 移除、`:549` 恢复 enabled ⇒ 相位 0–1 只自动推进、2–12 手动泵、13 起恢复自动推进 |
| D3 | 泵签名 `PumpGullIntroVoice(id, dt)` | 单函数 `PumpGullIntroVoices()`，内部自取 `Time.unscaledDeltaTime` | 见 §4.4 的时间基修正；避免把缩放后的 `dt` 传进来 |
| D4 | 未计划 | 增加 40 s 看门狗（`voice.createdAt`）与 `phase < voice.phase` 重置 | 主机相位流若中断，voice 不能永久泄漏；同 id 重开入场时把本地动画流拉回起点 |
| D5 | 音乐在"首帧 flags bit0+bit3 且 room 匹配"时起播 | 在 **voice 创建时**（首帧 bit0+bit3，room 闸门之前）起播 | 与 `TrackGullFeatherPhase` 同层；原生音乐是全局 2D 音乐（`SwitchToBossMusic` 会置 `m_overrideMusic`），不该被"玩家在不在这个房间"挡住 |
| D6 | 音乐结束用 `EndBossMusic()` | 同；并只在 `gullBossMusicStarted` 为真时调用（幂等） | 反复调用会重复发 `Stop_MUS_Boss_Theme` + 胜利主题 |
| D7 | W2 预算 "≤ 360 行" | **实测 431 行（超 71 行）**，其中 `7-57` 共 51 行是"逐相位→原生行号"的文档注释 | 该注释是评审只读 `src/` 时唯一的原生映射（与 §2.3/§4.1 同源）；若判为超预算，可整段删除注释把文件压到 380 行，行为不变。**未改变任何验收面** |
| D8 | 其余预算 | W3 +10（≤12）、W4 +6（≤6）、W5 +109/−20 = 净 +89（≤90）、W6 +63/−7 = 净 +56（≤60），均在预算内 | — |

---

## 5 夹具与分析器改动（W5/W6，需签章）

### 5.1 `tests/RealPlayBossPresentationGull.cs`

1. **删除两条已失效的 product-gap 声明**（`:1635-1638`、`:1639-1642`）——它们断言"客机没重放落地震动/脚本音效"，
   产品修好后继续保留就是**假证据**。
   - 不删除其它 `GullUncovered`：`:1613-1617`（走位落点）、`:1618-1621`（房间 Entered 路由，归 #298）、
     `:1622-1623`（N3）、`:1624-1626`（N2 武器/召唤/独立灯光）、`:1627-1628`（N4/N5 灯光/淡入）、
     `:1629-1630`（Steam 四端，归 #15）、`:1631-1634`（killcam 触发路径）、`:1643-1645`（粒子计数）全部**保留**。
2. **B 侧震动匹配**：`RecordGullShake`（`:347-368`）现在只在 `role == "A"` 时匹配 landing/feather。
   改为：客户端拿到复制体时把 `replica.GetComponent<GatlingGullIntroDoer>()` 的
   `landingShakeSettings/featherShakeSettings/numFeathersToSpawn` 记进 `gullLandingSettings/gullFeatherSettings/gullExpectedFeathers`
   （`:1189-1196` 的 client 分支），并让 `:354` 的匹配对 B 也生效（引用相等；同一 prefab ⇒ 同一序列化设置，
   若不等会**显式失败**而不是悄悄放过）。
3. **B 侧新增断言**（`GullGroupSync` 的 else 分支 `:1822-1836`）：
   - `gullLandingShakeSeen`（客机 phase 9 落地震动）；
   - `gullFeatherShakeSeen`（客机 phase 11 羽毛震动，现有产品已具备）；
   - `gullIntroAudioCovered`：客机 `audio` 行里 6 个脚本直呼事件名齐全，且 `Play_MUS_Boss_Theme_Gull` 出现、
     `Stop_MUS_Boss_Theme` 或 `Play_MUS_Victory_Theme_01` 在退场/死亡窗口出现（音乐结束）；
   - `gullFeatherSpawnCount > 0 && gullDebrisSpawnCount == 期望碎片数`（客机入场羽毛）。
   - 这些是**新增**断言；A 侧既有断言（`:1798-1821`）一行不改。
4. **证据 JSON** 追加字段（实际命名）：`clientReplayBound`、`scriptAudioEvents`、`scriptAudioSeen`、
   `scriptAudioMissing`、`musicStartSeen`、`musicEndSeen`；`landingShakeSeen`/`featherShakeSeen` 现在对**两端**
   都填（B 端由复制体引用匹配得出）；羽毛计数沿用既有 `featherSpawnCount`/`debrisSpawnCount`/`expectedFeathers`。
   `uncovered` 只剩真实未覆盖项。
5. **实现备注**：`RecordGullSpawn` 的期望 prefab 名改为**每端自己**的 doer 实例（A 从 prefab 发现、B 从复制体
   捕获），并按名字前缀匹配 `feathersVFX`/`feathersDebris`；这样 B 端羽毛碎片计数才有确定来源。

### 5.2 `tests/analyze_gull_presentation.py`

1. `UNCOVERED_REQUIRED` 删掉两个 `product-gap:*`，只保留 `("N3",)`（票面本身 U/U）。
2. `check_run` 新增**跨端音效核对**：`SCRIPT_AUDIO_EVENTS` 里凡 A 的 `audio` 行出现过的事件，
   必须同样出现在 B 的 `audio` 行；`Play_MUS_Boss_Theme_Gull` 同理。
3. `check_peer` **role B 分支**追加：`clientReplayBound` 为真、`landingShakeSeen`/`featherShakeSeen` 双真、
   `scriptAudioMissing` 为空、`musicStartSeen`/`musicEndSeen` 双真、
   `featherSpawnCount >= 1` 且 `debrisSpawnCount >= expectedFeathers`（`expectedFeathers` 取复制体的
   `numFeathersToSpawn`）；role A 既有判据一行不改，并新增"A 端 6 个脚本直呼 + Boss 主题起播"检查。
4. `synthetic_peer`/`self_test` 同步：合成 peer 的 `audio` 行含 6 个脚本直呼 + `Play_MUS_Boss_Theme_Gull` +
   `Stop_MUS_Boss_Theme`，并携带上述全部新字段；负控扩到 17 条（含"客户端少一条脚本音效"、
   "客户端只删 audio 行 ⇒ 必须被跨端集合抓到"、"音乐结束缺失"、"羽毛碎片为 0"、"复制体未绑定"）。
   实测：`SELFTEST-PASS positives=2 negatives=17`（exit 0）。
5. **判据不降级**：只删除"产品缺口声明"（修复后不再成立），并用**更严格**的正面断言替代；不调低任何阈值、
   不改相位容差（`:141-147` 的 ±1 相位差）、不放宽截图/丢弃帧/预算类判据。

### 5.3 工具链约束（F-01 家族）

回执布局的已知缺陷（runner 写 `<cycle>/<role>`，个别读取方找 `<cycle>/native/<role>`）**不在本票修**：
wrapper 与分析器当前都按 `runDir/A|B` 直接读（`analyze_gull_presentation.py:123-125`、
`test_bossintro_gull_native.ps1:152-160`），本票**不新增**任何读取布局的包装/分析器，也就不引入新的 F-01 面。

---

## 6 编译与验证（本 lane 内可做）

0. **结构性约束（先记录，避免把工具缺陷当产品失败）**：`build_and_run.ps1:12` 用
   `$root = Split-Path -Parent $PSScriptRoot` 求游戏根，所以**只能在主线仓根运行**；在本 lane 的 worktree 里
   `$PSScriptRoot` 是 `.../multiplayer_mod`，父目录是 `.claude/worktrees` ⇒ `$managed` 指向不存在的路径。
   同一约束也出现在 `tests/run_real_play_probe.ps1:343`（#85 lane 已把它登记为 G1/G2 门禁：候选产品编译只在主线、
   原生窗口一律主线）。因此：
   - 本 lane 的**离线编译门**：用同一个 `csc.exe`（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`），
     按 `build_and_run.ps1:14-55` 的同一份引用列表 / `-langversion:5` / `-optimize+` / 同一份 `-resource:` 素材，
     生成自己的 `build/lane-80-a2/compile-check/check.rsp`（`src/*.cs` 排序一致、游戏根用绝对路径），
     `-out` 指到 `build/lane-80-a2/compile-check/`，**不部署、不碰主线**；临时物收尾清掉、不入库。
     实测（epoch 5 基线）：`csc_exit=0`，`src=348` 文件、`18` 个 `-r:` 引用、0 个 error CS（只有既有 warning）。
   - **提审前的 G1' 合并前编译门**（epoch 5 硬要求，替代"主线 compile-only"）：在游戏根建
     `etgm-80-gate` detached worktree 指向候选 sha，先建 `<gate>/build`，再在 gate 里跑
     `build_and_run.ps1 -BuildOnly`，报 BUILD_EXIT / error CS / warning / DLL sha256+bytes / src 文件数，
     最后 `git worktree remove --force` + `prune`。本 lane 仍不在主线构建、不部署、不启动游戏。
1. 编译门：要求 `exit 0` 且 `error CS` 计数为 0；失败即修，不改 `-langversion:5`、不改引用列表。
2. 夹具静态自检：`powershell -File tests/test_bossintro_gull_native.ps1 -CompileOnly`、
   `-ValidateOnly`（wrapper 的 record 准入/静态身份哈希）。
3. 分析器自检：`python tests/analyze_gull_presentation.py --self-test`（含新增负控）。
4. 本 lane **不跑原生**（协调硬约束；#85 原生窗口占位）。原生窗口由 prometheus 执行：
   `tests/test_bossintro_gull_native.ps1` 两轴（Performance + Motion），`CameraView=room`，
   每轮 A/B 两 peer，落地与退场各要一张 `cameraView=room` 的真实截图（夹具已按 `gullLandingCaptureDone/gullFeatherCaptureDone`
   的时机抓图，`Bosses.cs` 侧不需要额外截图钩子）。

---

## 7 证据与汇报格式

- 发给 sisyphus 的计划回执（本文件即附件）：
  ```text
  L80 | 实现 | <patchHash8> | 需要:签章 | epoch_ack:5 | 阻塞:无 | rebaselined:a6b820f→dc96827, plan-updated:yes
  patchHash = sha256(git diff --binary $(git merge-base main HEAD)..HEAD -- src tests)
  G1' = BUILD_EXIT/error CS/warning/DLL sha256+bytes/src 文件数（etgm-80-gate detached worktree）
  ticket=#80 instance=bossintro-gull
  worktree=G:\...\worktrees\80-a2 branch=wt/80-a2 base=de8a41ccd0db3ae606a7c2310bee6e102eaed8da
  plan=docs/current/issue80-prereg.md（六项申报齐备：①允许路径 ②write_files ③watch_files ④验收映射 ⑤不豁免原生 ⑥依赖无）
  申请：批准 W2-W6 写范围（src/EtgMultiplayerGullIntroPresentation.cs 新增、Bosses.cs 3 行接线、GullOutro.cs 1 行接线、
        RealPlayBossPresentationGull.cs 与 analyze_gull_presentation.py 的缺口→正面断言替换）
  ```
- 实现完成后的候选回执必须含：ticket / worktree 绝对路径 / branch / baseCommit / patchHash8
  （= sha256(`git diff --binary <base>..HEAD -- src tests`)，docs 不计入）/ 本次构建事实三元组 / 编译结果。
- 证据包只放轻量回执（`receipt.json`、`analysis.json`、`A|B/*.json`、必要截图），不复制原始日志库。

---

## 8 风险 / 回退 / 清理

| 风险 | 处置 |
| --- | --- |
| 10Hz 相位跳变导致某相音效/震动晚 ≤100ms | 按 `lastPhase+1..phase` 顺序补齐；日志记录 `from/to`；不作为失败判据 |
| 隐藏替身动画器与原生"双推进"细节不一致 | 严格照原生 `:234-247, :463` 构造（enabled 在 phase≥4 关），并在日志里记 `enabled` 切换 |
| 音乐生命周期（客机没收到退场复制体 ⇒ 曲子不停） | `ClearGullOutro`/`ClearBossState` 兜底 + 计数日志；不引入新的超时阈值 |
| 客机重复发声（既有机制已发过一次） | 实现前已 `grep` 确认客机侧无入场音效/音乐路径（只有羽毛震动与退场音）；实现后日志断言"每事件每相位一次" |
| 夹具 B 侧震动匹配不到（设置引用不同实例） | 用**本端** doer 的设置实例重放 ⇒ 引用相等必然成立；若不成立，B 侧断言显式失败（不静默通过） |
| 夹具/分析器改动被视为"放宽判据" | 只删已失效缺口声明；新增正面断言；A 侧判据与阈值零改动；改造点逐条列在 §5 |
| 回退 | 删除 W2、撤销 W3/W4 的各 1–3 行接线即回到现状；夹具/分析器改动可单独回退；不动协议、不动 #84 文件 |

清理：`build/` 下的编译产物与临时测试目录在收尾时清；`local/` 只用 `tools/prune_local.ps1`；
收尾前确认本 lane 无在飞任务，再发 `LANE_IDLE`。

---

## 9 不做清单（防越界）

- 不读旧会话 issue 文档/旧计划/旧证据/旧候选分支；不 cherry-pick；不 checkout/merge `wip/84-scream2`。
- 不改 `src/EtgMultiplayerMod.cs`（含 #93 独占 token）、不改 `EtgMultiplayerBossAssembly.cs`（客户端分支保持
  "客机不跑原生入场"）、不改 AuthoredAudio/Meduzi/BossDeath/BossChildren/Corpses 文件（除 W4 的 2 处钩子：
  `RegisterGullOutroReplica` 末尾 + `ClearGullOutro` 末尾）。
- 不改 wire 布局/协议版本/消息号；不改 `tests/run_real_play_probe.ps1` 与 `test_bossintro_gull_native.ps1`。
- 不启动游戏、不做原生、不合并、不 push main、不碰 Gitea 写操作。
- 不与 Lead/user/atlas/minos/prometheus/其它 hephaestus 通信；只与 sisyphus 往来。
- 不用 UNCOVERED 逃票：G1–G4 必须落地为产品行为 + 客机断言，而不是"声明未覆盖"。

---

## 10 合规夹具改造（epoch 14 已实现：夹具 + 离线门；原生窗仍未开）

Lead 的 7 条 gate 要求原生证据只能来自"自建 `tests/fixtures/boss-presentation-<slug>-room/` +
`mode=native-elevator-direct-boss-room` + 原生电梯下行 + 双方在真实 Boss 门前汇合"，并**禁止** `AIActor.Spawn` 直呼。
现有 `tests/RealPlayBossPresentationGull.cs` 是 **arena 夹具**（`tests/RealPlayBossPresentationGull.cs:1155` 直呼
`AIActor.Spawn`），因此它的原生收据**不计入** 7 条 gate；本票的原生窗必须换到合规夹具。

> **结论（本票 a1 阶段遗留的最重要一条，2026-10-25 由 sisyphus 要求固化）**：旧 arena 夹具挑的是 **ENTRANCE 房**
> 做替身——它没有 boss 触发区、也没有 boss 门，所以"显式 `TriggerSequence`（arena 无 boss 触发区）"那套
> instrumented 只能算内测，**不能**当作"真实房间入场"的证据。真实 `GatlingGullRoom05` 是标准 `FLOOR_BOSS` 房，
> 双方经 boss 门进入：`tests/RealPlayBossRoomEntry.cs:394-405` 的 `BossDoor()` 只认
> `BOSS_DOOR_ONLY_UNSEALS`/`FINAL_BOSS_DOOR`；`tests/fixtures/five-floor-repro/success-238/A/realplay.log.txt:1`
> 有原生 `COMBAT-WALK-WARP room=GatlingGullRoom05 reason=stuck seconds=6.0 warps=1` 的**卡住瞬移记录**（只能证明该房间
> 被真实流程进入过，不是进出记录）；`tests/RealPlayBossGullObservation.cs:200` 本身
> 就挂在 `AssembleBossDoor` 前后的原生流程里。⇒ 合规窗口必须走真实房间 + boss 门集合路线。

### 10.1 身份证据（BossGuid / ExpectedRoomName）

- **BossGuid = `ec6b674e0acd4553b47ee94493d66422`**
  - 来源 A（当前身份清单）：`docs/current/enemy-native-presence-inventory-20261019.json` 的 `table1` 条目
    `{"entity":"GatlingGull","guid":"ec6b674e0acd4553b47ee94493d66422","guidCount":1,"floors":[1],"rooms":["GatlingGullRoom05"],…}`
    （22 个 run、floor 1；同一 guid 也出现在客机副本占位名 `EtgmEnemy_39` 行）。这是**当前**身份清单，不是旧结论；
    本票只引用它的 id 字段，不引用任何行为判定。
  - 来源 B（游戏数据交叉核对）：`EtG_Data/StreamingAssets/Assets/shared_auto_001` 里 `GatlingGullRoom01`
    （偏移 9,351,646）附近即出现该 32 hex 串；同一 bundle 还有 `GatlingGullRoom03`（7,442,419）、
    `GatlingGullRoom04`（5,633,227）与 `GatlingGullNest…`（1,184,857）等名字 ⇒ 房间原型确实以该 guid 引用 Gull prefab。
  - 反面证据：`enemies_base_001` 偏移 356,311 一带 `GatlingGullOutroDo…` 旁的 `c08bb01b886a371577487435434d15c0`
    等 32 hex 是 AssetBundle/CAB 名字，**不是** enemy guid，不得混用。
- **ExpectedRoomName = `GatlingGullRoom05`（暂定；必须用"非判定窗口"的收据钉死）**
  - 依据：同一份 `docs/current` 清单里 floor 1 的 Gull actor 观测房名恒为 `GatlingGullRoom05`（22 run）；
    同一 bundle 里另有 01/03/04 三个变体（02/05 未在该 bundle 命中，名字表跨 bundle）。
  - 风险：`tests/RealPlayBossPresentationFixture.cs` 的 room-identity 阶段要求"生成的 FLOOR_BOSS 房名
    **精确等于** `expectedRoom`"（不等即 `INVALID(fixture:seed-baseline-diverged)`），且要求该房间
    真摆了 Gull prefab（`placed > 0`，否则 `INVALID(fixture:boss-not-placed)`）。多 variant + 种子决定 ⇒
    **不能**在冻结期凭空写死。
  - 处理：`fixture.json` 已按清单写 `GatlingGullRoom05`（本段离线用）；**仍未钉死**——首个非判定窗口读回
    `roomName`/`placed`/`bossGuid` 才算成立；若显示 `placed == 0` 或房名不等，该 fixture 对本 Boss 不成立，
    立即上报（`INVALID(fixture:boss-not-placed)` / `INVALID(fixture:seed-baseline-diverged)`），不伪造房间。

### 10.2 夹具结构与驱动

- **已生成**（epoch 14 main 的生成器，含 F1 修复 + route v2）：
  `tests/fixtures/boss-presentation-template/new_fixture.ps1 -BossSlug gull -Issue 80 -BossGuid ec6b674e0acd4553b47ee94493d66422 -TargetFloor 1 -ExpectedRoomName GatlingGullRoom05 -BossType GatlingGull -ObservationSeconds 240`
- 生成物：`tests/fixtures/boss-presentation-gull-room/{README.md,fixture.json,RealPlayBossPresentationGatlingGull.cs,run.ps1,issue-registration.md}`
  + 本 lane 新增的 `static-gate.ps1`（离线合规门，见 §10.4）。
- route v2 形状（生成器输出，逐字段核对）：`kind=elevator-direct`；两步 `elevator(floor 1) → boss-door(floor 1, bossGuid)`；
  每步 `allowRoomClears=false`；`bossDoorStep=1`；`gatherRequired=true`；`budgetSeconds=900`；`saveAdvance=false`；`multiActor=false`；
  `route.json` 与 `fixture.json` 的 `route` 段**逐字段相等**（共享校验器 `Test-BossJsonEqual` 通过）。
- `run.ps1` 的 `FloorCount` 由生成器钉成 **2**（runner `ValidateRange(2,8)` 的静态契约；`targetFloor` 仍为 1，用
  `BossRoomTargetFloor`/`BossPresentationFixtureTargetFloor` 绑定），并绑定 `RoutePlan=route.json`。
- `run.ps1` 必须保持模板的合规预览串：`transport=descend:warp-elevator`、`floorProgressionSwitches=(none)`、
  `normal-room-combat=false`、`characterAttack=unchanged`；`mode=native-elevator-direct-boss-room` 由 `run.ps1` 强制；
  不产出 `floor-progression.json`。
- 驱动：observer 只在 `RegisterBossFixtureObserver` 注册（模板 `observer.cs.txt` 的 39 行骨架），房间由
  `tests/RealPlayBossRoomEntry.cs` 的 `Resolve/Arm/Gather` 负责；**禁止** `AIActor.Spawn` 直呼、禁止
  `RunFloorProgression`、禁止直接 warp 到 Boss 门。
- 观测内容：把 arena 夹具里与本票验收直接相关的部分（B 侧震动/脚本音效/音乐/羽毛计数、A 侧同名事件、
  `cameraView=room` 截图时机）搬进新 observer；arena 夹具保留为**内测/回归**用，不作为原生证据。

### 10.3 文件清单与判据影响（提审前先报 sisyphus，再动 tests）

| 项 | 内容 | 判据是否变化 |
| --- | --- | --- |
| 新增 | `tests/fixtures/boss-presentation-gull-room/`（模板生成的 5 个文件） | 否：判据仍是本文件 §1④ 的 G1–G4 正面断言 |
| 复用 | `tests/RealPlayBossRoomEntry.cs`、`tests/RealPlayBossPresentationFixture.cs`（**不改**共享夹具） | 否 |
| 复用 | `tests/run_real_play_probe.ps1 -BossRoomEntry/-BossPresentationFixture*` 既有参数 | 否 |
| 不改 | `tests/test_bossintro_gull_native.ps1`、`tests/analyze_gull_presentation.py` 的判据阈值 | 否 |

- 若合规 observer 需要新增观测字段，只能加在**新 observer 自己的**文件里；共享
  `RealPlayBossPresentationFixture.cs` 的字段/预算/身份校验一律不动（它同时服务 #84/#85）。
- 依赖顺序：本 lane 先交付 G1–G4 产品修复 + arena 夹具判据（离线可验）→ 等 #86 的 route 基础设施稳定 →
  建合规 fixture → 非判定窗口钉身份 → 判定窗口（`cameraView=room`，落地 + 群鸦退场两张图）→ 证据回执。
- **冻结期一律不开窗**：本段的夹具与门都在离线完成，没有启动游戏、没有写部署目录。

### 10.4 本段实测（epoch 16 base `dcfb193`，离线）

| 门 | 命令 | 结果 |
| --- | --- | --- |
| 合规静态门 | `pwsh -File tests/fixtures/boss-presentation-gull-room/static-gate.ps1` | `status=PASS checks=28 failures=[]`；routePlan sha256 `899e748a82d32d1b10dc8564244f698357b0b915fecb0b9986e940351f75da3f` |
| 共享校验器自检 | `pwsh -File tests/test_boss_route_plan.ps1` | `SUMMARY pass=16 fail=0` |
| 候选编译（G1'） | gate worktree `build_and_run.ps1 -BuildOnly`（绑定候选 HEAD `b71ebc3`） | `BUILD_EXIT=0`、`BUILD-OK NOT-DEPLOYED`、0 error CS、72 warning CS、DLL `166469ac81bd568e8dbae4fce5be740a6e03d210033a9462336f318e331b0581` / 4,451,840 B、src 352 |
| CompileOnly 真门 | `tests/run_real_play_probe.ps1 -CompileOnly -BossPresentationFixtureSource <gull fixture>`（绑定候选 HEAD `b71ebc3`） | `COMPILE_ONLY_SOURCES=133`、`COMPILE_ONLY_FIXTURE_INCLUDED=True`、`cscExit=0`、0 error CS |
| arena 票级门 | `tests/test_bossintro_gull_native.ps1 -ValidateOnly` | `status=VALIDATED_NOT_RUN`（离线身份校验通过，未跑原生） |
| 分析器自检 | `python tests/analyze_gull_presentation.py --self-test` | `SELFTEST-PASS positives=2 negatives=17` |

- **G1' 绑定声明**：候选编译与 CompileOnly 都绑定候选 HEAD `b71ebc3` 的 tests 树；此后若只追加 docs 提交，
  必须 `git diff b71ebc3..HEAD -- src tests` 为空，上述读数才继续有效（本段提交前已用该命令自检）。
- observer 行为：**只读**采样（`GatlingGullIntroDoer` 相位/羽毛期望数/VFX+debris 身份/动画器与影子/枪、`GatlingGullOutroDoer`
  的 `CrowVFX`+`m_extantCrows`），有界 240 s，失败只记一次；`status` 固定 `INCOMPLETE(read-only-sample-only)`，
  **不写 PASS、不触发入场/退场、不直呼 `AIActor.Spawn`、不 warp、不跑楼层推进**（静态门逐条断言）。
- 待办（未闭合）：原生判定窗（`cameraView=room`：落地震动 + 群鸦退场两图）仍未开；`ExpectedRoomName`
  仍需非判定窗口用收据钉死（`seed-baseline-diverged`/`boss-not-placed` 两个 INVALID 码是停止条件）。

### 10.5 观察器自证这一段（epoch 18 绑定候选 `72c8ab6`，全离线）

| 门 | 命令 | 结果（原始行） |
| --- | --- | --- |
| 观察器离线自证 | `pwsh -File tests/fixtures/boss-presentation-gull-room/observation-gate.ps1` | `OBSERVATION-GATE-CHECKS checked=20 failed=[]`；`OBSERVATION-GATE-PASS checked=12 failed=[]` |
| 合规静态门（route v2） | `pwsh -File tests/fixtures/boss-presentation-gull-room/static-gate.ps1` | `status PASS checks 28 failures []` |
| 候选编译 | gate worktree（HEAD `72c8ab6`）`build_and_run.ps1 -BuildOnly` | `BUILD_EXIT=0`、`BUILD-OK NOT-DEPLOYED`、0 error CS、72 warning CS、DLL `40adc4a4de0adbf78c390d9706b72ed9a0e1f49dafa7cbf64ba88bfc3913a8c9` / 4,468,736 B、src 354 |
| CompileOnly 真门 | 同上 checkout，`-BossPresentationFixtureSource tests/fixtures/boss-presentation-gull-room/RealPlayBossPresentationGatlingGull.cs` | `COMPILEONLY_EXIT=0`、`COMPILE_ONLY_SOURCES=133`、`COMPILE_ONLY_FIXTURE_INCLUDED=True`、`compile_errors=0` |
| 分析器自检 | `python tests/analyze_gull_presentation.py --self-test` | `SELFTEST-PASS positives=2 negatives=20`（新增 3 条 observation 负控） |

- **绑定声明（更新）**：上面所有读数都取自 HEAD `72c8ab6` 的 tests 树；此后若只追加 docs 提交，必须 `git diff 72c8ab6..<HEAD> -- src tests` 为空才继续有效。
- 该段**没有开窗、没有部署、没有启动游戏**；原生判定窗仍等 sisyphus 的 GO 与候选（用 GO 指定的 DLL，不用本表的离线候选）。

## 11. 收单形态自评（Lead 收单政策 2026-10-25，立即生效）

### 11.1 三条充分条件逐条对照

1. **P0/主判据要有真实原生读数且 PASS —— 目前未满足。** 本票（#80）尚未开原生判定窗（冻结中）；本分支的产出是离线门（observation-gate / static-gate / analyzer self-test）与文档，**不含任何原生读数**，因此不得写「通过关闭」。
2. **每条 `UNCOVERED(...)` 要有归属 —— 当前无窗口读数，故暂无 UNCOVERED 条目**；若窗口出现，归属预登记为：N3/帧级采样类 → `#316`；客机入场泛化类 → `#317`；route 能力类 → 已在 #101 由 Lead 批准的 `BLOCKED(route:override-rng-1of75)` 口径（本票 route 为 elevator-direct，暂不涉及）。窗口后按实际条目逐条回填票号，不留裸 UNCOVERED。
3. **每条 `INCOMPLETE(...)` 要分类** —— 现存的 `observation.status=INCOMPLETE(read-only-sample-only)` 属「**量具缺陷**」（观察器按 Lead 规则只做有界采样、不判定；判据未接线），**不是**「载体退役」，也**不是**「相位未发生」，更不是「没实现却当没发生」；N1–N5 的空值一律写成 `unobserved(phase-absent:<原因>)`（no-samples / retirement-not-reached / no-crow-data），`not-implemented` 由 observation-gate 与 analyzer 双门断言禁止。

### 11.2 依赖客机入场的项（硬约束）

- 本票 N1（客机入场回放，判据见 §1 ④-bis）与 N5（客机侧群鸦退场）**依赖 `#317` 客机入场泛化落地**；`#317` 未落地前，条件 1 对这两项**不可能满足**（政策明令：不接受推算、不接受主机侧读数冒充客机侧）。
- ⇒ 本票在当前阶段**不能**以「通过关闭」收单；这不是实现缺口，是依赖票未落地。

### 11.3 当前自评结论

- **收单形态：卡住了（BLOCKED）** —— `BLOCKED(native-window:frozen-until-GO)`。结构上可达（合规 fixture、route v2、离线门、观察器全在），缺的是**判定窗执行**与 `#317` 依赖。
- 窗开后的两条出口：①P0 全 PASS + UNCOVERED 归属齐全 ⇒ 转「通过关闭」；②窗口出产品失败读数（属产品问题）⇒ 转「退回修正」，保持 open 回 lane 修。
- 自检记录：本节写入前的离线门读数 = `OBSERVATION-GATE-CHECKS checked=20 failed=[]`、`OBSERVATION-GATE-PASS checked=12 failed=[]`、`static-gate PASS checks 28`、`SELFTEST-PASS positives=2 negatives=20`、`COMPILE_ONLY_SOURCES=133 / FIXTURE_INCLUDED=True / compile_errors=0`。

### 11.4 存档保护豁免 vs 推进存档（语义区分，2026-10-25 窗中止复盘）

- `SaveProtectionWaived` ＝「**本次运行是否豁免存档保护**」（隔离/保护开关）：真实启动必须显式 `$true`，且与 `UserAuthorizedLive=$true` 同真；否则 `Assert-ProbeLaunchMode` 落到 `Assert-ProbeNativeStorageLaunch` 并抛 `NATIVE_STORAGE_ISOLATION_UNVERIFIED`（gull 曾因把前者绑到后者而 0.6 s 中止）。
- `route.saveAdvance` ＝「**该夹具是否推进存档**」（审计元数据）：本票 `false`，由 `static-gate` 的 `route-save-advance-false` 断言。
- **不得互相推导**：wrapper 里写 `SaveProtectionWaived = ($config.route.saveAdvance -eq $true)` 是错的（会恒 false）。

### 11.5 收据结论词表（sisyphus 2026-10-25 定，全线一致）

1. 相位确实没发生 ⇒ `unobserved(phase-absent:<原因>)`。
2. 相位发生了但**没有量具** ⇒ `unobserved(gauge-missing:<field>)`，并在报告末尾单列「量具缺陷清单」（字段 / 缺什么 / 由哪张票补）。
3. `not-implemented` 字样 ⇒ **直接判红**（产品没实现冒充证据，与量具没做不是一类）。
4. 布尔字段（如 `introSeen`）**永不单独支撑 `match`**，只作交叉核对。
5. 若 N1 整条只剩布尔 ⇒ 整条记 `INCOMPLETE(量具缺陷:client-intro-per-field-gauge-missing)`，**不判红**（判红针对产品行为）。

### 11.6 启动门前置断言逐条对照（gull wrapper，2026-10-25，逐条核过）

| 断言（出处） | 本 wrapper 取值 | 结果 |
| --- | --- | --- |
| `go_precheck` flags（`tools/go_precheck.ps1:39-41`） | 不传 `-Flags`，用默认 `LaunchGame,UserAuthorizedLive,SaveProtectionWaived` | 放行 |
| candidate（`:44-49`） | `-Candidate` = GO DLL，存在（4,472,832 B） | 放行 |
| candidate-sha（`:50-52`） | 不传 `-CandidateSha` | 跳过 |
| out-exists（`:55`） | `-Out` 由 wrapper 先判「必须不存在」 | 放行 |
| wrapper（`:58-61`） | `$PSCommandPath` 存在 | 放行 |
| argv-param（`:62-73`） | argv 8 名 = `param()` 8 名（含 `RoutePlan`） | 放行（本次修） |
| argv-preview（`:79-81`） | 预览临时文件已写 | 放行 |
| argv-mode-conflict（`:88-94`） | preview 含 `-BossRoomEntry` + `floorProgressionSwitches=(none)`、无 `etgm-floor-progression` | 放行（`bossRoomEntry=True floorProgression=False`） |
| argv-mode（`:95`） | 场景模式存在 | 放行 |
| argv-mode（`:96`） | `-Argv` 不含 `BossRoomEntry` | 跳过 |
| case-scope（`:100-103`） | 不传 `-SuiteParts` | 跳过 |
| layout（`:108-110`） | 不传 `-AnalysisDir` | 跳过 |
| patch-diff / patch-hash / patch-bytes（`:118-129`） | 不传 `-PatchBase/-PatchHead` | 跳过 |
| file-sha-map（`:133-134`） | 不传 `-FileShaMap` | 跳过 |
| file-sha-format（`:144-146`） | 10 条 `path=sha256` | 放行 |
| file-sha（`:148-152`） | 10 个文件存在且哈希一致；**已传 `-RepoRoot`** 消除 cwd 依赖 | 放行 |
| `Assert-ProbeLaunchMode:4`（`tests/ProbeAuthorizedLive.ps1`） | `UserAuthorizedLive=true` 且 `LaunchRequested=true` | 放行（条件不成立） |
| `Assert-ProbeLaunchMode:5-8` | `SaveProtectionWaived=true` + `LaunchRequested=true` + `UserAuthorizedLive=true` | **在 :7 `return`，不进 native-storage 断言** |
| `Assert-ProbeNativeStorageLaunch`（`tests/ProbeRunRules.ps1:5-13`） | 因上一条 return 不执行；若曾执行则抛 `NATIVE_STORAGE_ISOLATION_UNVERIFIED` | 放行（本次修复点） |
| runner `:167`（`UserAuthorizedLive` 需 `LaunchGame`） | 两者皆 true | 放行 |
| runner `:170`（豁免需 `UserAuthorizedLive`） | true | 放行 |
| runner `:174`（`AllowSaveAdvance` 需 fixture source） | 不传 `AllowSaveAdvance` | 跳过 |
| runner `:353`（已存在 EtG 进程即拒） | 运行期条件：窗时要求无 EtG 进程 | 由执行方保证 |
| runner `:1159`（`Assert-ProbeLaunchMode`） | 见上三条 | 放行 |
| runner `:1168`（`-not LaunchGame` ⇒ `COMPILE-ONLY NOT LAUNCHED`） | 窗时 `LaunchGame=true` | 继续启动 |

### 11.7 `exitReason` 取值域（GO-80e 退回记录项）

观察器/receipt 里的 `exitReason` 只允许以下四个值，越界即视为量具缺陷：

| 值 | 何时出现 | 当前观察器是否产生 |
| --- | --- | --- |
| `running` | 0.25 s 覆盖发布时的中途值（收据任意时刻都可读） | 是 |
| `deadline` | `boundedSeconds`（240 s）到期 | 是 |
| `death-chain` | `BossRetired && OutroSeen`（A 端）或 `BossRetired && clientReplicaSeen`（B 端） | 是 |
| `flow-complete` | **仅供离线 harness 的合成值**：验证 `GULL-SUMMARY` 格式化能携带该原因。当前观察器**不产生**它（流程完成不提前 return）；若将来新增「流程完成即退出」分支，必须使用该值并同步 `static-gate` 的顺序/形状断言 | 否（harness-only） |

### 11.8 临时存档目录 + `FreshHost` 组合（GO-80f，Lead 最终口径）

**① 为什么两条一起（不是二选一）**：`FreshHost=$true` 会把「用进度档」的角色从 A 换成 B（`run_real_play_probe.ps1:1134`：`useProgression = -not $participantSaveDirectory -and $(if ($FreshHost) { $role -ne 'A' } else { $role -eq 'A' })`），而本票 `SaveProtectionWaived=$true` ⇒ **B 若触发保存就会写真实档**。因此必须同时给 B 一个显式临时目录 `-ClientSaveDirectory <B 临时目录>`：B 走 `participantSaveDirectory` 分支 ⇒ 两端 `useProgression=false` ⇒ 都不复制真实 `Slot*.save`，游戏各自起新局（1 层）。

**② 真实验收断言（开窗前/后各一次，逐字节）**：开窗前记录真实存档 6 件的 sha256 基线 —— `SlotA.save`、`SlotA.options`、`SlotA.backup.*`（3 件）、`SlotA.save.before-fullunlock-*`；开窗**后必须逐字节不变**。任一件变化 ⇒ 立即 **STOP** 并记 `BLOCKED(save-risk)`，不得继续、不得用备份覆盖真实档。

**③ 楼层时限**：窗内 `floorCounter` 到 `1` 必须 **< 60 s**（实际观测点：`BOSS-FIXTURE wait native floor 1 elapsed=` 行）；超时 ⇒ stop 并按 `INCOMPLETE(env:floor1-not-ready)` 报，不重试。

**④ 收据三回显**：`freshHost` / `freshClient`（来自 runner `result.json` 原文转发）+ `useProgression`（runner **不回显**，由 wrapper 按 `:1134` 推导并标注 `basis='derived'`：`roleA=false`；`roleB = -not ClientSaveDirectoryBound`）。

**⑤ 已知阻塞（2026-10-25，需 Lead 裁）**：runner 对存档目录有硬校验 —— `run_real_play_probe.ps1:544-549`：`if (-not (Test-Path (Join-Path $ClientSaveDirectory 'SlotA.save') -PathType Leaf)) { throw 'ClientSaveDirectory must contain SlotA.save.' }`。**空临时目录会被直接拒绝**（实测 `CAUGHT: ClientSaveDirectory must contain SlotA.save.`），仓库内也没有可用的 fresh `SlotA.save` 模板。因此「两端空临时档位」需要**一个真实的新档种子**：

- 方案 B（推荐）：先用 `-FreshHost` 单独跑一次（无 `-ClientSaveDirectory`），游戏会在隔离的 `<run>/A/save/` 里生成一个全新 `SlotA.save`；把该目录留作后续窗口的 `-ClientSaveDirectory` 种子（一次生成、多次复用，且可校验 sha）。
- 方案 A（需 Lead 确认风险）：只用 `-FreshHost`（`useProgression = role -ne 'A'` ⇒ A 不复制、B 复制真实档到隔离 `B\save`，真实档只读；由 runner 的 `formal-files-after.json` 审计兜底）。

两方案都要在开窗前记录真实存档 6 件 sha256 基线并在窗后复核（见 ②）。在 Lead 裁定前，本 fixture 的 `-ClientSaveDirectory` 保持**可选且不默认传**（传了就必须带 `SlotA.save`）。

### 11.9 已知限制：空档新局可能没有全解锁武器（GO-80f，Lead/ sis 口径）

`FreshHost` + 显式临时档会让主机以**空档新局**起。GO-80d 里 A 侧出现的 `five-floor gun equip id=338 Mask_Gun acquired=1` 来自全解锁正式档；**空档下可能 `acquired=0`**，combat 段可能起不来。

- 本票 P0 ＝「进 boss room + `GULL-OBSERVER attach` + N1 五字段」，**不要求**补授予枪（补枪会额外引入变量，且属于「制造前提」）。
- 若空档导致 combat 段报问题 ⇒ 收据记 `INCOMPLETE(fixture:loadout-absent-on-fresh-save)`，**不判产品失败**。
- 若因此进不了 boss room（连 attach 都没发生）⇒ 报 `BLOCKED(fixture:fresh-save-cannot-enter-boss-room)`，等 Lead 再定。

### 11.10 GO-80f 复盘（房间变体、freshHost 语义、存档 6 件、loadout 限制）

**A. 房间变体与身份（关键校正）**：`GatlingGullRoom01..05` 是同一 Boss 的**房间变体**：GO-80d = `Room05`/房间实例 `guid=ee3e72b5…`，GO-80f = `Room02`/`guid=aaecab43-…` ⇒ **房间实例 guid 每局不同，不能当身份**；身份判据必须是 **boss guid `ec6b674e0acd4553b47ee94493d66422` + `bossPlacedCount=1`**。

**B. 为什么现在还不能「只改期望」**：房间名比较在**共享 harness** 里是**精确相等**，且三处都要求字面一致：
- `tests/RealPlayBossPresentationFixture.cs:87`：`BossFixtureRegistrationIdentity.expectedRoom != BossFixtureRoomName` ⇒ 抛 `Named fixture identity does not match Issue/config arguments`
- `:1566`：`string.Equals(BossFixtureRoomNameState, BossFixtureRoomName, Ordinal)`
- `:1920`：`!string.Equals(roomName, BossFixtureRoomName, Ordinal)` ⇒ 本窗的 `INVALID(fixture:seed-baseline-diverged) expected=GatlingGullRoom05 actual=GatlingGullRoom02`
而 `BossFixtureRoomName` 来自 argv（`-etgm-boss-room-entry-room-name`，`:134`），由 wrapper 的 `BossPresentationFixtureRoomName` 单值传入。**`fixture.json` 无论怎么写变体集合，都传不出第二个值** ⇒ 「变体集合」必须由**共享文件**支持（`tests/RealPlayBossPresentationFixture.cs` + `tests/run_real_play_probe.ps1` 各加一个参数/分支），两者都不在本票写域。
- 待裁方案 V1（推荐，#86 或 Lead 授权）：harness 增 `-etgm-boss-room-entry-room-variants`（逗号分隔），`:87/:1566/:1920` 改为「精确名 **或** 变体集合命中」，wrapper 从 `fixture.json.expectedRoom.allowed` 传全部变体；身份仍要求 `bossGuidSeen == ec6b674e…` 且 `bossPlacedCount=1`。
- 待裁方案 V2：`fixture.json` 增加 `expectedRoom.variants[]` 且 wrapper 传 `expectedRoom.name` 的最坏情况值——**不可行**（变体随局变化，`seed` 不固定）。
- 待裁方案 V3：固定 `seed` 让变体确定（需 runner 支持 `-Seed` 且属「制造确定性」）——需 Lead 明确授权后才可考虑。

**C. `freshHost` 配置项真实语义（实测）**：不传 `-FreshHost` ⇒ `useProgression = role -eq 'A'`（`run_real_play_probe.ps1:1134`）⇒ A 复制真实存档 6 件、楼层随机（GO-80e 落到 2 层，干等 180 s）；`FreshHost=true` ⇒ `useProgression = role -ne 'A'` ⇒ A 不复制任何 `Slot*.save`、新局从 **1 层**起（GO-80f：`READY native floor 1 seconds=14.5`）。

**D. 真实存档 6 件（开窗前/后逐字节比对，glob 仅说明轮转、不作比对依据）**：

| # | 文件名（固定） | 开窗前 sha256 | 开窗后 sha256 |
| --- | --- | --- | --- |
| 1 | `SlotA.save` | `<待填>` | `<待填>` |
| 2 | `SlotA.options` | `<待填>` | `<待填>` |
| 3 | `SlotA.backup.000` | `<待填>` | `<待填>` |
| 4 | `SlotA.backup.001` | `<待填>` | `<待填>` |
| 5 | `SlotA.backup.002` | `<待填>` | `<待填>` |
| 6 | `SlotA.save.before-fullunlock-<stamp>` | `<待填>` | `<待填>` |

（备份轮转会改编号/时间戳，因此**每次开窗前重新列举实际文件名并逐个记录 sha256**，窗后逐个复核；任一件变化 ⇒ STOP + `BLOCKED(save-risk)`。）

**E. 实测拒绝原文（留档）**：`CAUGHT: ClientSaveDirectory must contain SlotA.save.`，出处 `tests/run_real_play_probe.ps1:544-549`（`if (-not (Test-Path (Join-Path $ClientSaveDirectory 'SlotA.save') -PathType Leaf)) { throw 'ClientSaveDirectory must contain SlotA.save.' }`）。

**F. loadout 限制（已知限制，补记）**：空档新局没有全解锁武器（GO-80d 的 `Mask_Gun acquired=1` 来自正式档）⇒ 战斗推进可能慢。收据记 `INCOMPLETE(fixture:loadout-absent-on-fresh-save)`，**不判产品失败**；**N1 判据不依赖击杀**（N1 只看入场相位/羽毛/枪/影子采样）。

### 11.11 收尾批（GO-80j 止损后交 #316 的基础）：6 项改动与期望字段

**A. 已实现（本批 tests-only）**
1. `run.ps1` 的 `$presentation` 改由字段推导：新增 `Test-GullFieldObserved`，要求两端 `observation.observedSeconds > 0` 且 `N1..N5` 均非空、且不以 `unobserved(phase-absent:` / `unobserved(gauge-missing:` 开头；`observation.status` 只作记录字段，不再参与判定（旧行为：要求 `status -eq 'PASS'`，而观察器恒写 `INCOMPLETE(read-only-sample-only)` ⇒ 永不可能 PASS）。
2. `N1` 增 `introHeight=<n>` 与 `heightSource=<member>`：驱动从 `GatlingGullIntroDoer.gullAnimator.Sprite.GetBounds().size.y * 16` 取整，取不到写 `-1` 且 `heightSource=MISSING(introHeight)`。
3. `dungeonSha` 三行映射 + 存档模式：`fresh+pinned 892756900 → A4FF181E/Room02`、`fresh+unpinned → E91829B6/Room02`、`unlocked → 9EBBE116/Room05`；基线键改为 `floor:seed:saveMode`（`Get-BossSeedRoomBaseline` 增可选 `Mode`，未给 mode 或未命中时回落旧键 `floor:seed`，老夹具零影响）。
4. `fixture.json` 删除自由前缀 `namePattern`；`run.ps1` 不再转发 pattern（runner 参数保留但恒空）；`static-gate` 新增 `fixture-room06-rejected`，`fixture-expected-room-variants` 改为「`allowed` 恰好 5 项 **且** `namePattern` 缺席」。
5. `boss-guid-mismatch` 分支加前置 `!string.IsNullOrEmpty(BossFixtureBossGuid)`：无 guid 的夹具继续走原路径，不会被误判。
6. `N1` 增 `gaugeTarget=<doer|replicaTable>` 与 `replicaTable=<n>`：驱动用反射读产品 `EtgMultiplayerBosses.bossIntroSprites` 的条目数（只读，永不写），读不到写 `-1`；客机侧在读不到时 `gaugeTarget=doer`，**明确标出「当前仍量在未驱动的复刻 doer 上」**。

**B. 未实现（留给 #316）**
- 客机五字段的**实际替身表采样**：`bossIntroSprites` 是产品私表（`src/EtgMultiplayerBosses.cs:21`），驱动只读到了「条目数」；要真正取 `introSprite/spriteId/renderer.enabled/phase` 需要产品侧提供只读访问器或 diag 行（属于产品写域）。在接线前，客机五字段一律记 `unobserved(gauge-missing:<field>)`，**不得**再写 `mismatch`。
- `GULL-SUMMARY` 的 `try/finally` + `windowFull` 收窗补打（下一批）。

**C. 若开窗应看到的字段（#316 直接照此验收）**
| 通道 | 字段 | 期望形态 |
| --- | --- | --- |
| `N1` | `phases` | 主机 `0..14`；客机修复后应 ≥ `0..14`（若仍 `0..0` 即未修好） |
| `N1` | `animators` / `animatorEnabled` | 主机 `2` / `1`；客机修复后应非 0（替身表命中） |
| `N1` | `introHeight` / `heightSource` | 主机 `>0` / `gullAnimator.GetBounds`；客机修复后 `>0`；未接线的读数必须是 `-1` + `MISSING(introHeight)` |
| `N1` | `gaugeTarget` / `replicaTable` | 客机修复后 `replicaTable` + 非 `-1`；未修复时 `doer` + `-1`（两者都是**显式**读数，不是缺省） |
| `N1` | `gunActive` / `shadowEnabled` | 主机 `1/1`；客机修复后 `1/1` |
| 收据 | `x70FlagsRaw` / `x70FlagsState` | 判据只用 **raw**（当前帧）；`x70Flags` 是聚合 OR，仅作「曾出现」证据。本窗：raw `78`（含 bit6=64）、state `"x70Flags=78"`、聚合 `127` |
| 收据 | `clientBossIntroFrames` / `clientIntroSprites` / `clientPhases` | 本窗 `1961` / `[136,376]` / `[8,12,9,25,14]`；`clientPhases` 是 `flags & 0x1F` 派生值，**不是** boss 阶段号 |
| 收据 | `save.real` / `save.isolatedCopy` | `unchanged(6/6)` / `written(files=4)` |
| 收据 | `transportVerdict` / `pinUsed` | `descendNeeded:false, reason:already-on-target-floor, peers.*.passed:true` / `false` |

**D. 量具指向结论（GO-80g/80h/80j 共用）**
`N1` 的 `animators` 等客机字段取的是 `boss.GetComponent<GatlingGullIntroDoer>()`（`RealPlayBossPresentationGatlingGull.cs:399`）上的 `m_animators`（`:408-409`）、`gullAnimator`（`:410-414`）、`gunObject`（`:416`）、`m_shadowAnimator`（`:418`）——**这是客机复刻体上未被产品驱动的 doer**；客机可见的入场替身由产品 `bossIntroSprites`（`src/EtgMultiplayerBosses.cs:751`/`:771`/`:781-782`）绘制，`N1` 采不到。因此 GO-80h 的「判据 A＝客机绘制路径缺陷」**撤回**；80g/80h/80j 的客机五字段统一记 `unobserved(gauge-missing:<field>)`。

**E. 送签口径修正（minos 2026-10-25 要求）**
- **plan 三字段**（每次送签必给）：当前 PREREG `836 行 / 82,298 B / cd6ce6dd…`（本批追加 §11.11-E 后会变，以送签包为准）。
- **两种重叠必须分写**：`overlapFiles = git diff --name-only <base>..HEAD -- <文件>`（base 已= main 时**恒空**）；`oldBaseOverlap = git diff --name-only <旧 base>..<新 base> -- <文件>`（历史重叠，本批 9/9）。两者数都对但口径不同，台账不得只写一个。
- **patch 差异说明模板**：`66249525/31,966 B/9 文件` 是相对 **epoch48 `ac4ed4a2`** 的增量；`105739c9/16,308 B/6 文件` 是相对 **新 main `a5db317b`** 的净增量（+93/−11）；差额不是丢失改动，而是其中 3 个文件随 `17be3673` 已入 main（逐字节相同）。

**F. 送签补充（minos 2026-10-25 二次要求）**
- 判据变更的**受影响方**已登记进 `docs/current/baseline-red-gates.md`「判据变更登记」段：历史收据（GO-80d/e/f/g/h/j）、把 `INCOMPLETE(native-transport-or-runner)` 当产品失败的下游判断、把 `presentation=false` 读成「客机没入场」的结论。
- 新判据的离线正控 token（`static-gate.ps1`）：`presentation-predicate-extractable` / `presentation-accepts-measured` / `presentation-rejects-phase-absent` / `presentation-rejects-gauge-missing`；`static-gate` 现为 `checks=51`、`literal=52`。

### 11.12 #316 量具接线：替身表字段级只读读数（src 改动，本票写域）

> 基线：`996fe34c`（= main）。分支 `wt/316-a1` / worktree `.claude/worktrees/316-a1`。
> 本节先于代码写入（送签纪律：**先 PREREG 后代码**）。

**A. 允许路径点名（送签即此清单）**

| 类型 | 路径 | 允许的改动 |
| --- | --- | --- |
| 产品 | `src/EtgMultiplayerBosses.cs`（唯一产品文件） | 只**新增**只读成员（2 个私有 struct + 6 个 `...Snapshot...`/`...SnapshotId...` 方法），插在 `DestroyBossIntroActors`（base `:1086-1098`）之后、`clientMeduziIntroStarted` 之前；**零删除行、单 hunk** |
| 夹具 | `tests/fixtures/boss-presentation-gull-room/RealPlayBossPresentationGatlingGull.cs` | 消费快照、N1 新增 gauge 字段、`GULL-SUMMARY` try/finally |
| 夹具 | `tests/fixtures/boss-presentation-gull-room/observation-harness.cs.txt` | 三条 `gauge-target-*` 离线正控 + 掩码封闭枚举正负控 |
| 夹具 | `tests/fixtures/boss-presentation-gull-room/static-gate.ps1` | 产品块不变量断言、`driver-no-stale-type-name`（含负控）、谓词新分支 token |
| 夹具 | `tests/fixtures/boss-presentation-gull-room/run.ps1` | `Test-GullFieldObserved` 扩两个 reject 分支 + 对应正例 |
| 文档 | 本文件、`docs/current/baseline-red-gates.md`（判据变更登记） | 口径与受影响读数 |

- **明确不碰** `tests/RealPlayBossPresentationFixture.cs`（单一 owner #86）：`GULL-SUMMARY` 与 `N1` 全部在夹具自有 driver 内，本票**不需要**改共享 harness，因此不产生 `intro_wiring` / `launcher-binding` / `conformance` 三门口读数。若后续确需改动，先向 sisyphus 声明改动点并附三读数再动。
- 不动 `bossIntroSprites` / `bossIntroGuns` 的写入与清空时机；不动绘制判据；不改 wire；不开原生窗（原生槽由 sisyphus/prometheus 在 GO 下执行）。

**B. 访问器签名（原文，C# 5）**

```csharp
private struct BossIntroSpriteSnapshot
{
    public bool found;             // 该 id 是否在表里
    public int id;                 // 命中的网络 id；found=false ⇒ -1
    public int spriteId;           // sprite==null ⇒ -1（不可读，不是 0）
    public bool rendererReadable;  // sprite != null && sprite.renderer != null
    public bool rendererEnabled;   // 仅 rendererReadable=true 时有意义；否则 false
    public int phase;              // 该 id 最近一次被跟踪到的入场相位；未跟踪 ⇒ -1
    public bool phaseTracked;      // phase 是否有独立跟踪（false ⇒ phase 恒 -1）
    public int height;             // sprite.GetBounds().size.y * 16 取整；不可读 ⇒ -1
}
private struct BossIntroTableSnapshot { public int count; public int[] ids; } // ids 不可读 ⇒ null

private int SnapshotBossIntroCount();                                    // 每帧可用：只读 Count，零分配
private BossIntroTableSnapshot SnapshotBossIntroTable();                 // 低频（夹具 ≤1 Hz）
private BossIntroSpriteSnapshot SnapshotBossIntroSprite(int id);         // 每帧可用：返回 struct
private BossIntroSpriteSnapshot SnapshotBossIntroSpriteForActor(AIActor actor); // 每帧可用：内部 enemyStates 反查 id
private BossIntroSpriteSnapshot SnapshotBossIntroGunForActor(AIActor actor);    // bossIntroGuns 同构；phase 恒 -1
private int SnapshotBossIntroIdForActor(AIActor actor);                  // -1 = 不在表里
```

- **空值语义**：表不可达（成员缺失 / `Instance` 为空 / 调用抛异常）⇒ 驱动侧 `replicaTable=-1` = **MISSING**；表可达 0 条 ⇒ `replicaTable=0` = **真 0**；表可达但无目标 id ⇒ `found=false` ⇒ `replicaTableHit=0`；条目在但 sprite 已销毁 ⇒ `spriteId=-1 / rendererReadable=false`（sprite/renderer 两位不置，**不升档**）。

- **签名扩展：`height` 已获 Lead 批准（`PENDING-LEAD-ACK` → APPROVED，2026-10-25），带三条硬条件**（缺一不收）：
  1. **两端同源派生**：主机侧必须用与客机**同一种派生方式**量同一个量 —— 两端都取 `sprite.GetBounds().size.y * 16`（主机 `gullAnimator.GetBounds`、客机 `replicaTable.GetBounds`），**禁止一端 doer 字段、一端 bounds**。
  2. **收据必写 `heightSource=<gullAnimator|replicaTable>.GetBounds`**；**任一端出现非 `.GetBounds` 来源（如 doer 成员字段）⇒ `unobserved(gauge-method-mismatch:introHeight)`，不得判 mismatch**；任一端不可达 ⇒ `MISSING(introHeight)`，**不升档、不伪装成 0**。
  3. **`height` 只作读数、不得进任何 PASS 条件**（`$presentation` 不引用它），直到一次真窗两端都有同源读数。
  - 实现：`GullRoomHeight.Source(clientSide, height)` 给出标签；`GullRoomHeight.Verdict(...)`（wrapper 侧同名判定）给出 `same-source` / `unobserved(gauge-method-mismatch:introHeight)` / `incomplete`；收据字段 `heightSource={A,B,verdict}`。
- **phase 口径**：值来自既有 `bossIntroPhaseSeen`（值是 wire `frame.phase` 的拷贝，**不是 flags 派生**；只在 `flags&9==9` 的入场期更新、离场即 `Remove`）。无跟踪 ⇒ `phase=-1` + `phaseTracked=false` ⇒ 报告写 `phaseSource=MISSING(phase)`，**禁止用 flags 反推相位**。
- **每帧零分配**：`SnapshotBossIntroSprite*` / `SnapshotBossIntroGunForActor` / `SnapshotBossIntroIdForActor` / `SnapshotBossIntroCount` 方法体内**不出现** `new int[` / `new List` / `ToArray` / `ToList` / `foreach`（枚举用 `GetEnumerator()` + `while`，Dictionary 枚举器是 struct，不分配）。`SnapshotBossIntroTable()` 是**唯一**允许 `new int[count]` 的方法，调用点仅限 0.25 s 发布/收据（≤1 Hz，理由：ids 数组只在写收据时需要，per-frame 只用 `Count`）。

**C. 只读＝约定（收据必写）**

返回值全部是值类型/值数组拷贝，不含 `Dictionary`、`tk2dSprite`、`GameObject` 或任何活引用。C# 无法阻止调用方修改**返回结构体**的字段（结构体是拷贝，改了不回写产品状态），因此「只读」是**约定 + 值拷贝**保证，**不是语言级强制**；收据按此注明。

**D. 五处不动 = 机械断言（不靠人读 diff）**

对下列源码块各取**逐字节文本**，在 base `996fe34c` 与 HEAD 两侧分别记 `bytes` + `sha256`，**必须完全相同**；任一块变化即红（token 见 J）。块按**内容锚点**取（票面行号来自更早版本，base 现行号见括注）：

| token | 块（内容锚点） | base 行 |
| --- | --- | --- |
| `product-block-declarations` | `private readonly Dictionary<int, tk2dSprite> bossIntroSprites` 与 `...bossIntroGuns` 两行 | `:21-22` |
| `product-block-sprite-write` | `if (!bossIntroSprites.TryGetValue(frame.id, out sprite) ...` → `sprite.renderer.enabled = (frame.flags & 16) != 0;` | `:786-792` |
| `product-block-gun-write` | `if ((frame.flags & 32) != 0 && (!bossIntroGuns.TryGetValue(...` → `gun.UpdateZDepth();` | `:796-805` |
| `product-block-recycle` | `if (bossIntroSprites.Count > 0)` 回收循环 + `DestroyBossIntroActors` 全体 | `:717-723`、`:1086-1098` |
| `product-block-clear-all` | `foreach (int id in new List<int>(bossIntroSprites.Keys)) DestroyBossIntroActors(id);` | `:1266` |
| `product-block-draw-gate` | `SelectBossIntroDrawState` 全体 + `introSpr=/introOn=` 两行（票面 `:751/:771/:781-782`，base 实为 `:778-784` / `:1006-1007`） | `:229-237`、`:1006-1007` |

**核对方法（送签包附读数）**：
1. `git diff --numstat <base> -- src/EtgMultiplayerBosses.cs` ⇒ 必须 `+N\t0`（**零删除行**）；
2. `git diff -U3 <base> -- src/EtgMultiplayerBosses.cs | Select-String '^@@'` ⇒ **恰好 1 个 hunk**，且落在 `DestroyBossIntroActors` 之后；
3. 上表 6 个块：`git show <base>:src/...` 与工作树各截同一段文本，`SHA256` 与字节数两两相等（`static-gate.ps1` 里跑，token 见 J）。

**E. 档位判据（驱动不得运行时自升档）**

`gaugeTarget` 只由**已读到的字段**推导，纯函数 `GullRoomGauge.Tier(table, hit, fields)`：

| 档 | 条件 | 含义 |
| --- | --- | --- |
| `MISSING` | `table < 0` | 表不可达（访问器缺失/Instance 空/调用抛） |
| `doer` | `table >= 0` 且未满足下一档 | 只拿到条目数（客机此时仍量在**未驱动**的复刻 doer 上） |
| `replicaTable` | `table >= 0` **且** `hit >= 1` **且** `(fields & 12) == 12` | 取到某 id 的 sprite 且 `rendererEnabled` 可读 |

- `replicaTable=0`（空表）与 `replicaTableHit=0`（有表无该 id）**都停留在 `doer`**，不得升级。

**F. 缺失三态不互替**

| 读数 | 写法 | 含义 |
| --- | --- | --- |
| 不可达 | `replicaTable=-1` / `MISSING(...)` / `phaseSource=MISSING(phase)` | 拿不到（不是 0） |
| 真零 | `replicaTable=0`、`replicaTableHit=0`、`animatorEnabled=0` | 真读到 0 |
| 有槽位没测到 | `unobserved(gauge-missing:<field>)` | 该字段本轮无读数（客机 doer 未驱动时的五字段一律走这条） |

`MISSING` 只表示**访问器不可达**（成员缺失 / `Instance` 为空 / 调用抛异常），**不**用来表示「表里没有条目」：表存在但 0 条 = **空表 = 真 0**（`replicaTable=0`，落 `doer`）；有表但无目标 id = `replicaTableHit=0`（同样落 `doer`）。非 Gull 的客机若表里没有该 boss 的条目，属于「空表/无命中」，**不得**写成 `MISSING`；`MISSING` 仅在 `-1` 时出现。

**G. `replicaTableFields` 封闭枚举（4 位掩码，固定位序）**

`count=1 | ids=2 | sprite=4 | renderer=8`，域 `0..15`；报告写 `replicaTableFields=<mask> (<name>)`，如 `=15 (count|ids|sprite|renderer)`、`=3 (count|ids)`、`=0 (none)`。
- **掩码与枚举名必须自洽**：名字由掩码按固定位序生成，不手写。
- **域外/自相矛盾**一律输出 `INVALID(field:unknown)`，且该字符串由**代码路径** `GullRoomGauge.FieldsText` 真抛（负控：`mask=16`、`mask=-1`、以及 `table<0` 却带 `count` 位、`hit=0` 却带 `sprite` 位），不是断言里手写的常量。

**H. 历史语义更正（GO-80g…80j）**

- **根因**：GO-80 收尾批的驱动 `GullReplicaIntroCount()` 反射找的类型名 `EtgMultiplayerBosses` **在产品里不存在**（产品 229 个 partial 文件全部是 `public partial class EtgMultiplayerPlugin`，`grep -rn "class EtgMultiplayerBosses" src/` 无命中），且它按 **property** 取 `Instance`，而 `Instance` 是 `src/EtgMultiplayerMod.cs:916` 的 **public static field** ⇒ 该函数**恒返回 -1**。
- 因此历史 `replicaTable=-1` 一律记作 **`MISSING(replicaTable)`（表不可达）**，**不得**读成「表空(0)」；历史 `gaugeTarget=doer` 是**缺省值而非读数**（当时 Tier 只按 `count>=0` 二选一，且计数恒 -1）。
- 受影响读数：GO-80g / GO-80h / GO-80i / GO-80j 的 `N1 gaugeTarget=` 与 `replicaTable=`；已同步登记到 `docs/current/baseline-red-gates.md`「判据变更登记」；#80 票面另贴一条更正评论（正文由 #316 提供、atlas 代贴）。

**I. `GULL-SUMMARY` 收尾（try/finally + windowFull）**

- 观察协程的循环体包在 `try/finally` 里：**无论**正常到点、`StopCoroutine`/场景切换导致迭代器被 Dispose，`finally` 里**必发一次** `GULL-SUMMARY` + `N1..N5` + `GULL-OBSERVER exit`（旧实现把收尾写在循环之后，协程被停就整份收据丢失）。
- `GULL-SUMMARY` 增 `windowFull=0|1`，口径**两个条件都要**：`observedSeconds >= <该夹具自身 observationSeconds> && exitReason == 'deadline'`（只判时长会把 `death-chain` 早退误标成满窗）。**阈值来源＝夹具配置（`fixture.json.observationSeconds`），不得硬编码**：gull=240 s、bulletking=120 s —— 由 `observation-gate.ps1` 读配置后经 argv 传给离线 harness；驱动侧 `GullRoomBudgetSeconds` 也从夹具身份（`GatlingGullIdentity.observationSeconds`）派生，`WindowFull(observed, exitReason, budget)` 本身不含任何秒数。报告必须同时给 `observedSeconds` / `exitReason` / `windowFull` 三个值。
- 被外部停掉的窗口 `exitReason=disposed`（不是 `deadline`），因此 `windowFull=0`。

**J. 离线正控 token 清单（每个都有可拒负例；各自可独立失败）**

离线 harness（`observation-harness.cs.txt`，csc 编译、无游戏）：
- `gauge-target-missing`：正例 `table=-1` ⇒ `MISSING`；负例 `table=0`（真 0）必须**不**为 MISSING。
- `gauge-target-doer`：正例 `table=1,hit=0,fields=3` 与 `table=0,hit=0,fields=3` ⇒ `doer`；负例 `table=1,hit=1,fields=15` 必须**不**为 doer。
- `gauge-target-replica-table`：正例 `table=1,hit=1,fields=15` ⇒ `replicaTable`；负例 ①`table=0`（空表）②`table=1,hit=0`（有表无该 id）③`table=1,hit=1,fields=7`（renderer 不可读）都**不**得升级。
- `replica-table-fields-closed-enum`：正例 16 个掩码全部自洽；负例 `16` / `-1` / 自相矛盾组合 ⇒ `INVALID(field:unknown)`。
- `summary-window-full`：阈值来自夹具配置（`required=fixture.json.observationSeconds`）。gull 正例 `240/240+deadline` ⇒ 1；负例 `239/240+deadline` ⇒ 0、`240/240+death-chain` ⇒ 0、`240/240+disposed` ⇒ 0；**第二夹具**（bulletking 120 s）`120/120` ⇒ 1、`119/120` ⇒ 0。
- `gauge-target-missing-reason`：正例 `MISSING(accessor-not-found)` 带原因、纯 `MISSING` 仍可用；负例 `replicaTable` 档不得被原因污染。
- `n1-client-accessor-missing`：访问器缺失时 N1 以 `unobserved(gauge-missing:intro)` 开头 + `gaugeTarget=MISSING(accessor-not-found)` + `gaugeAccessor=missing` + `introHeight=-1 heightSource=MISSING(introHeight)`（身高不可达不得写 0）。
- `height-source-labels` / `height-source-verdict`：两端标签为 `<gullAnimator|replicaTable>.GetBounds`；同为 `.GetBounds` ⇒ `same-source`，非 `.GetBounds` ⇒ `unobserved(gauge-method-mismatch:introHeight)`，不可达 ⇒ `incomplete`。

`static-gate.ps1`（静态 + 谓词现场抽取）：
- `production-block-*`（上表 6 条，base/HEAD 逐块 bytes+sha256 相等）
- `product-readonly-no-allocation`（每帧方法体内无 `new int[`/`ToArray`/`ToList`/`foreach`；`SnapshotBossIntroTable` 是唯一允许 `new int[` 的方法）
- `driver-no-stale-type-name`：驱动内**不得**再出现 `EtgMultiplayerBosses` 字面量，且 `Instance` 必须按 static field 语义取；**负控** `driver-no-stale-type-name-negative-control`：把该字面量注入临时副本后断言必须为假。
- `presentation-accepts-measured`（旧正例）/ `presentation-rejects-phase-absent` / `presentation-rejects-gauge-missing`（旧负例）
- `presentation-accepts-replica-table`（新正例：N1 含 `gaugeTarget=replicaTable` + `replicaTableFields=15`）
- `presentation-rejects-replica-fields-invalid`（新负例：含 `replicaTableFields=INVALID(field:unknown)`）
- `presentation-accepts-gauge-target-doer`（新正例：主机 N1 `gaugeTarget=doer` + `replicaTable=0`）
- `presentation-rejects-gauge-target-missing`（新负例：含 `gaugeTarget=MISSING`）
- `summary-window-full-budget-from-fixture`（`observation-gate.ps1`）：观察器文本再出现字面 `>=240`、或 required 未从配置经 argv 传入 ⇒ 红；**负控** `summary-window-full-budget-from-fixture-negative-control`：把 `>= 240` 注入副本 ⇒ 必须红。
- `driver-no-private-table-reflection`（收紧）：驱动**正文（注释除外）完全不出现** `bossIntroSprites` / `bossIntroGuns` 标识符，且 `GetField`/`GetFields` 都不得取私表；**负控** `driver-no-private-table-reflection-negative-control`：注入 `GetField("bossIntroSprites")` + `GetFields()` ⇒ 必须红。
- `driver-window-threshold-from-fixture`：`GullRoomBudgetSeconds` 从 `GatlingGullIdentity.observationSeconds` 派生，`WindowFull(` 调用里不得出现字面 `240`。
- `driver-height-source-getbounds`：驱动含 `gullAnimator.GetBounds` + `replicaTable.GetBounds` + `gauge-method-mismatch:introHeight` 三个标记。
- `height-source-predicate-extractable` / `height-source-symmetric`（正例）/ `height-source-mismatch-negative`（非 GetBounds ⇒ mismatch）/ `height-source-incomplete-negative`（不可达 ⇒ incomplete）。

**K. 验收门**

1. 产品离线正控：`observation-gate.ps1`（harness 全绿）+ `static-gate.ps1`（全绿，含上表 token）。
2. G1' 编译门：游戏根同级 detached worktree `..\etgm-316-gate` 跑 `build_and_run.ps1 -BuildOnly`，要求 `BUILD_EXIT=0`、`error CS=0`、`warning CS=72` 未增；贴 DLL bytes+sha256、rsp sha256、构建时刻；跑完 `worktree remove --force` + `prune`。
3. 五夹具 `-CompileOnly` 回归（gorgun / ammoconda / beholster / bulletking / gull）全绿。
4. 送签包：允许路径点名 + 签名原文 + 三 token + 掩码定义 + 6 块不变量的 base/HEAD 读数 + 六项身份 + cumulative/incremental 两数 + `overlapFiles`。
**L. 第一批送签读数（2026-10-25，本机离线；未开原生窗）**

- **六项身份**
  1. `base` = `996fe34cefbbaf56a39fe170d65fadfa1a60a490`（`git merge-base main HEAD`；本地 main 未前进，送签前 `git merge main` = `Already up to date`）
  2. `HEAD` = `979886e03ac400f24013a50f46d26cae36b4ef44`（分支 `wt/316-a1`）
  3. `patchHash` = `7ddec02268c09bba62f48faaec9182adde7e9d147ca3d6ef0efab0c3fb0e4dcf`（`git diff --binary <base>..HEAD -- src tests | sha256sum`）⇒ 8 位 `7ddec022`
  4. `patchBytes` = `61,617`（同一管道 `wc -c`）
  5. `patchFiles` = `5`（`src/EtgMultiplayerBosses.cs` + gull 夹具 4 件；docs 不计）
  6. `plan`（本文件）= **以送签包为准**：本节追加前为 `sha256=b665fa0fe4d3b26a30d2388cf20716a316ac9afdb76a243c6fdc714b3fae5932`（8 位 `b665fa0f`）/ `979 行` / `96,801 B`；追加本节后的最终三字段由报告行给出（自指文件无法在自身内冻结最终值）

- **增量 / 累积 patch 双数**（本轮两数相同，原因见右列）
  - 累积：`7ddec022` / 61,617 B / 5 文件（base `996fe34c`）
  - 增量：`7ddec022` / 61,617 B / 5 文件（新 main `996fe34c`；本地 main 未前进 ⇒ 与累积逐字节相同，未丢失改动）
  - `overlapFiles`（`git diff --name-only <base>..HEAD -- <共享 harness>`）：**0** —— `tests/RealPlayBossPresentationFixture.cs` 未改，故不需要 `intro_wiring` / `launcher-binding` / `conformance` 三门口读数。

- **G1' 编译门**（游戏根同级 detached worktree `..\etgm-316-gate`，`build_and_run.ps1 -BuildOnly`，`-langversion:5`）

| 构建 | rev | BUILD_EXIT | error CS | warning CS | DLL bytes | DLL sha256 | rsp sha256 | 构建时刻 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| base | `996fe34c` | `0` | `0` | `72` | `4,476,416` | `7D55A0E97863A46244B856D528A6EBECAD4A57C6CC810440753A5E062465EC58` | `FEF5FB22B6940FCDE70210A099964B0FE6899626B48447408899FD513E9E74C7` | `2026-10-25T07:36:32+08:00` |
| head | `979886e0` | `0` | `0` | `72` | `4,477,952` | `CF722628106A780EA60B7F11C05CC365F2F2DE187AC9E3815C3CBFA66944C4C9` | `FEF5FB22B6940FCDE70210A099964B0FE6899626B48447408899FD513E9E74C7` | `2026-10-25T07:36:35+08:00` |

> `warning CS=72` **未增**（两侧相同，逐条不在本轮改动范围）；DLL 增大 `1,536 B` 对应新增的 119 行只读访问器。rsp 两侧相同（同一文件清单/路径/引用），DLL 内容不同 ⇒ 差异来自源码。
> 跑完已执行 `git worktree remove --force` + `git worktree prune`；`..\etgm-316-gate` 已不存在（`GATE_GONE`），`git worktree list | grep 316` 仅剩本 lane 的 `316-a1`。

- **五夹具 `-CompileOnly` 回归**（`tests/check-fixture-conformance.ps1 -Only gorgun,ammoconda,beholster,bulletking,gull -ProductPath <gate>\build\EtgMultiplayerMod.dll`）

| fixture | compile | precheck | launch | keyset | argv | freshHost | 原始行 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| gorgun | PASS | PASS | PASS | PASS | PASS | false | `COMPILE_ONLY_SOURCES=133` / `COMPILE_ONLY_FIXTURE_INCLUDED=True` |
| ammoconda | PASS | PASS | PASS | PASS | PASS | false | `COMPILE_ONLY_SOURCES=133` / `COMPILE_ONLY_FIXTURE_INCLUDED=True` |
| beholster | PASS | PASS | PASS | PASS | PASS | false | `COMPILE_ONLY_SOURCES=133` / `COMPILE_ONLY_FIXTURE_INCLUDED=True` |
| bulletking | PASS | PASS | PASS | PASS | PASS | false | `COMPILE_ONLY_SOURCES=133` / `COMPILE_ONLY_FIXTURE_INCLUDED=True` |
| gull | PASS | PASS | PASS | PASS | PASS | true | `COMPILE_ONLY_SOURCES=133` / `COMPILE_ONLY_FIXTURE_INCLUDED=True` |

> 5/5 行 PASS，`assertions=35`；五个夹具各 133 源（本轮未增删 `.cs`，`ExpectedSources=133` 未变）。

- **离线正控读数**
  - `observation-gate.ps1`：`OBSERVATION-GATE-PASS checked=25 failed=[]`，gate 自检 `checks=20 failed=[]`（新增 8 条：`gauge-target-missing` / `gauge-target-doer` / `gauge-target-replica-table` / `replica-table-fields-closed-enum` / `summary-window-full` / `n1-client-gauge-missing` / `n1-client-replica-table` / `n1-host-gauge-doer`）。
  - `static-gate.ps1`：`status=PASS` / `checks=70`（原 51，+19）/ `failures=[]`。新增 19 条：`presentation-accepts-replica-table` / `presentation-accepts-gauge-target-doer` / `presentation-rejects-replica-fields-invalid` / `presentation-rejects-gauge-target-missing`；`driver-no-stale-type-name` / `driver-no-stale-type-name-negative-control` / `driver-no-private-table-reflection`；`product-base-available` + 9 条 `product-block-*`（逐块 bytes+sha256 两侧相等）+ `product-readonly-no-allocation` + `product-table-ids-single-allocation`。
  - `product-block-*` 实测（base/HEAD 逐块相同）：declarations `202 B/f5b9d929…`、sprite-write `423 B/d8e1798e…`、gun-write `571 B/a1449bc9…`、recycle `346 B/0a2cd7a9…`、destroy `828 B/172bb488…`、clear-all `84 B/a919a473…`、draw-gate `338 B/8d1263f4…`、shadow-write `999 B/427f3037…`、intro-on `198 B/dba05739…`。

- **产品侧 diff 形态**：`src/EtgMultiplayerBosses.cs` = `+119 / -0`、**单 hunk**（插在 `DestroyBossIntroActors` 之后），即「只增不改」；六处写入/清空/绘制代码块的 sha256 与 base 逐块相同（上表）。

- **原生窗**：本批**未开**（产品与夹具都已就绪，`N1` 的客机三档读数要等 prometheus 在 GO 下的原生窗口）。本批可拆为「仅产品侧」先入 main（驱动消费已在同一提交内，但产品侧能力可独立合并）；如需拆，本收据 §11.12-L 的 patch 只含产品 `src/EtgMultiplayerBosses.cs` 部分为 119 行。

- **清理记录**（本轮，测试前明确输出目录 `<worktree>\build\` 与 `%TEMP%`）
  - 删除：`build/fixture-conformance-20261025-073654-709/`（309,872 KB）、`build/compile-preflight-*`（10 项，26,840 KB）、`%TEMP%/gull-observation-gate-*`（3 项，193 KB）、gate worktree `..\etgm-316-gate`（119,391 KB，已 remove+prune）、`%TEMP%/g1_316_gate.ps1`。
  - 占用：worktree `451,675 KB → 114,967 KB`（−336,708 KB），另回收 gate worktree `119,391 KB`；合计约 `456 MB`。
  - 保留：本 lane 源码/夹具/文档、`build/` 空目录；未删除 `.codegraph`、正式插件、游戏资源、存档或配置。

- **未覆盖 / 已知边界**：①本轮无原生窗口 ⇒ `N1` 客机的 `replicaTable`/`replicaTableHit`/`replicaTableFields`/五字段**尚无原生读数**，只有离线合成正控；②`phase` 依赖产品既有 `bossIntroPhaseSeen`（只在 `flags&9==9` 时更新），离场后必然 `-1`，报告按 `phaseSource=MISSING(phase)` 记账；③`introHeight` 由快照从替身 sprite 的 `GetBounds()` 取（值拷贝），若 Lead 认为该字段超出已批准签名，可降级为 `unobserved(gauge-missing:introHeight)`（代码上只需把 `height` 字段的读取删掉）。
**M. 第二批（minos 两条必修 + height 对称派生；base = `c1da9138`）**

- **基线更正**：第一批已合入 main（epoch 58 = `c1da9138`，main `src` 树 `ea6c3e25`，DLL `4,477,952 B` / `961ee5b0…`，构建时刻 `2026-10-25T07:41:16`，rsp `dbb1990d` 未变）⇒ 第二批 `base = c1da9138`，不再用 `996fe34c`。
- **窗口身份纪律（新，明天起每窗适用）**：开窗前回显 `DLL sha + bytes + 构建时刻` 与 `rsp sha`；收据里的 `productHash` 必须与首行**逐字符相同**；主树前进时收据同时写 `window.baseMainTree` 与 `product.srcTree` 两个值。本文件 §11.12-L 的读数仍属第一批（`window.baseMainTree=996fe34c`），**不得**直接引用为第二批的窗口身份。

本批六件（不再扩范围）：
1. **静默降级修复**：`ReadGullReplica` 不再对「访问器缺失/实例为空/反射故障」静默 `return -1`。读数带显式原因：`accessor-not-found`（类型/成员/`Instance` 字段缺失）或 `instance-null`（`Instance` 存在但为空）或 `accessor-fault`（反射抛）或 `table-read-failed`（调用抛/返回空）。N1 写 `gaugeTarget=MISSING(accessor-not-found)` 等，并新增 `gaugeAccessor=bound|missing`（GO 收据必打）。
2. **私表反射断言收紧**：`driver-no-private-table-reflection` 从「只挡 `GetField("bossIntroSprites"`」改为「驱动**正文（注释除外）完全不出现** `bossIntroSprites` / `bossIntroGuns` 标识符，且 `GetField`/`GetFields` 都不得取私表」，并配负控。
3. **身高口径两端同源**：见 §11.12-B 批准段（标签 `<gullAnimator|replicaTable>.GetBounds`、非 `.GetBounds` ⇒ `unobserved(gauge-method-mismatch:introHeight)`、`height` 不进 PASS）。
4. **窗口阈值参数化**：`windowFull` 阈值来自夹具配置（`fixture.json.observationSeconds`，gull=240 / bulletking=120），驱动从 `GatlingGullIdentity.observationSeconds` 派生，离线 harness 由 gate 读配置后经 argv 传入；观察器里再出现字面 `>=240` ⇒ 红。
5. **新 token 与负控**：`summary-window-full-budget-from-fixture`（+负控）、`driver-no-private-table-reflection`（收紧+负控）、`driver-window-threshold-from-fixture`、`driver-height-source-getbounds`、`height-source-predicate-extractable` / `height-source-symmetric` / `height-source-mismatch-negative` / `height-source-incomplete-negative`、`gauge-target-missing-reason`、`n1-client-accessor-missing`、`height-source-labels` / `height-source-verdict`。
6. **边界与两侧读数**：gull `required=240`（`240/240`⇒1、`239`⇒0）；bulletking `required=120`（`120/120`⇒1、`119`⇒0）；`death-chain`/`disposed` ⇒ 0。

> 本批其余读数（六项身份、G1'、五夹具、清理）见 §11.12-N。

**N. 第二批送签读数（2026-10-25，本机离线；未开原生窗）**

- **六项身份**
  1. `base` = `c1da913817d268c25384b455f41cb5a993b20808`（= main，epoch 58；`git merge-base main HEAD` 同值）
  2. `HEAD` = `b4d3b26349c14dcdeb1239a8e5e1bdc53d4bc2c1`（分支 `wt/316-a1`，base 之上 1 个提交）
  3. `patchHash` = `b53be4f6d6582dfc223b9aa41691f40ce13f33f22799f187525551f16ca7ade2`（`git diff --binary c1da9138..HEAD -- src tests | sha256sum`）⇒ 8 位 `b53be4f6`
  4. `patchBytes` = `39,649`
  5. `patchFiles` = `5`（全部在 `tests/fixtures/boss-presentation-gull-room/`：驱动、`observation-gate.ps1`、`observation-harness.cs.txt`、`run.ps1`、`static-gate.ps1`；**产品 0 文件**）
  6. `plan`（本文件）= **以送签包为准**：追加本节前为 `sha256=9c960ec32d716d27fde0c2ee8fcfede590f83bf0f4b9d98d3b584918245814bb`（8 位 `9c960ec3`）/ `1061 行` / `110,400 B`（自指文件无法在自身内冻结最终值）
- **增量 / 累积双数**
  - 累积（`996fe34c..HEAD`）：`41d0fe949ebd8036e626841a90237b20b31ca6b0482b5f60638ea14fb8176137` / `83,594 B` / `6 文件`（含第一批产品文件）
  - 增量（`c1da9138..HEAD`）：`b53be4f6…` / `39,649 B` / `5 文件`（本轮只动夹具+文档）
  - `overlapFiles`（`git diff --name-only main..HEAD -- tests/RealPlayBossPresentationFixture.cs tests/run_real_play_probe.ps1`）：**0** ⇒ 仍不需要 `intro_wiring` / `launcher-binding` / `conformance` 三门口读数。
- **源码身份**：`git rev-parse c1da9138:src` = `git rev-parse HEAD:src` = `ea6c3e25951b543eaf11c24f94cb59fa5a34c02f`（产品树逐字节相同），与 epoch 58 首行 `src 树 ea6c3e25` 一致；**这是「产品未变」的判据，不靠 DLL sha**。
- **G1' 编译门**（detached worktree `..\etgm-316-gate`，`build_and_run.ps1 -BuildOnly`，`-langversion:5`；跑完已 `remove --force` + `prune`）

| 构建 | rev | BUILD_EXIT | error CS | warning CS | DLL bytes | DLL sha256 | rsp sha256 | 构建时刻 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| base | `c1da9138` | `0` | `0` | `72` | `4,477,952` | `AC67AD5FB5C83B747ECE4F05EC0675B54D09496087244EE68A606313538D08A9` | `FEF5FB22B6940FCDE70210A099964B0FE6899626B48447408899FD513E9E74C7` | `2026-10-25T07:47:10+08:00` |
| head | `b4d3b263` | `0` | `0` | `72` | `4,477,952` | `CE27BA77515A1F92E0A95E0D9E833431A49155F2967B05CA0191EEA2B40CE47A` | `FEF5FB22B6940FCDE70210A099964B0FE6899626B48447408899FD513E9E74C7` | `2026-10-25T07:47:11+08:00` |

> `warning CS=72` 未增；两侧 DLL **bytes 相同、sha 不同** —— 本仓库 `csc` 未开 `/deterministic`，PE 时间戳/MVID 每构建不同，因此 **DLL sha 只作当次构建身份**，「产品源码未变」用 `HEAD:src` 树哈希判定（两侧同为 `ea6c3e25`）。rsp 两侧同为 `FEF5FB22…`（文件清单/引用未变）。

- **五夹具 `-CompileOnly` 回归**：`gorgun / ammoconda / beholster / bulletking / gull` = 5/5 行 `PASS`（compile/precheck/launch/keyset/argv 全 PASS，`freshHost` 仅 gull=true），`assertions=35`，每夹具 `COMPILE_ONLY_SOURCES=133` / `COMPILE_ONLY_FIXTURE_INCLUDED=True`（本轮未增删 `.cs`）。
- **离线门读数（本批）**
  - `observation-gate.ps1`：`OBSERVATION-GATE-PASS checked=29 failed=[]`（原 25；新增 `gauge-target-missing-reason`、`n1-client-accessor-missing`、`height-source-labels`、`height-source-verdict`，`summary-window-full` 改为夹具阈值）；gate 自检 `OBSERVATION-GATE-CHECKS checked=23 failed=[]`（+3：`fixture-observation-seconds-present`、`summary-window-full-budget-from-fixture` 及其负控）。
  - `summary-window-full` 实参回显：`observed=240 required=240 (from fixture.json); boundary: 239=>0, 240=>1; death-chain=>0; 第二夹具 120/120=>1, 119=>0`。
  - `static-gate.ps1`：`status=PASS` / `checks=77`（原 70，+7）/ `failures=[]`；新增 `driver-no-private-table-reflection-negative-control`、`driver-window-threshold-from-fixture`、`driver-height-source-getbounds`、`height-source-predicate-extractable`、`height-source-symmetric`、`height-source-mismatch-negative`、`height-source-incomplete-negative`。
  - `product-block-*` 九块 base/HEAD 仍逐块相同（`src` 树未变，读数同 §11.12-L）。
- **清理记录（本轮）**：gate worktree `..\etgm-316-gate` `119,419 KB` → `REMOVED` + `PRUNED`（`GATE_GONE`）；worktree `build/` `336,728 KB → 0`（`fixture-conformance-*` / `compile-preflight-*`）；`%TEMP%/gull-observation-gate-*` 与两个临时脚本删除；worktree `451,719 KB → 114,995 KB`（−336,724 KB），合计约 `456 MB`。未删除：源码/夹具/文档、`build/` 空目录、`.codegraph`、正式插件、游戏资源、存档、配置。
- **未覆盖**：本批仍无原生窗口 ⇒ 客机 `gaugeTarget=replicaTable` / `replicaTableFields=15` / `gaugeAccessor=bound` 与 `heightSource` 两端同源**只有离线合成正控**；`GO-82b`（首查三档真读数）与 `GO-77`（bulletking，阈值 120 s）由 prometheus 在 GO 下开窗。


