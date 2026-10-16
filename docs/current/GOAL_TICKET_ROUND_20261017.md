# 逐票收尾进度 — 本轮（2026-10-17 起，ultracode 工作流）

本文件是本轮（2026-10-16 23:2x 起）的进度落盘，供后续会话用**同一份 Goal 提示词**接手。三态只有：
**通过**（关票）/ **退回修正**（保持 open，同一票只退回一次）/ **卡住了**（外部条件缺失，保持 open）。
内容只记事实与指针，不代替票面贴纸。

## 0. 接手须知

- Goal 原文：`docs/current/GOAL_TICKET_SETTLEMENT.md`；ultracode 补充：`docs/current/NEXT_GOAL.md` 顶部。
- 业务命令：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`；动 git/Gitea 前清 `GIT_CONFIG_KEY_0` / `GIT_CONFIG_VALUE_0` / `GIT_CONFIG_COUNT`。
- **并发分档**：#4/#8/#23/#25 伞票不单独成轮；原生实机（双端真起游戏）**同一时间只跑一张**；离线测试与实现可并行，各自独立 build 子目录 + 独立 git worktree。
- 工作流分工：只读扫描 `wf-scanner`/Haiku 5.5；实现 `wf-editor`/Sonnet 5.5 且调用上明确 `isolation: 'worktree'`；核验 `wf-verifier`。
- **上游并发上限（本轮实测）**：同时开 8 个 worktree 工作流会撞 `gateway_concurrency_limit: Concurrency limit exceeded for user`（422 报错）。**同时最多 5 个**工作流并发是安全水位。

## 1. 本轮基线（未变）

- HEAD = origin/main = `95002217ba0001e259243b830f7ccd075a323879`（`feat: 以运行时原版绑定构造回旋弹返还专项 refs #37`），**已同步，无未推送提交**。
- 工作区仅 **#33 WIP 三件**未提交（不属于本轮任何票，原字节保留，不要动）：
  `tests/RealPlayBashelliskPressure.cs`、`tests/RealPlayProjectileInstance.cs`、`tests/projectile-instances/bashellisk-side-wave.json`。
- 所有本轮实现均在独立 worktree 内，**主检出未被改动**（`git status` 只有上述 3 个 M + 既有未跟踪 docs/tools）。

## 2. 本轮核心发现：#36/#37 共享夹具缺陷（两路独立反驳均失败）

**缺陷**：`tests/RealPlayProjectileCases.cs:82` 的 `private List<ProjectileCaseFrame> projectileCaseFrames;` 无初始化。
只有旧 `-ProjectileCase` 驱动与 BulletKing/CrazySpin/Chancebulon/BashelliskPressure/TeammateProjectileCase 会分配
（`:570`、`:317`、`:325`、`:345`、`:285`、`:657`）。共享 instance 路径的 **RedShotgun**（`RealPlayRedShotgunInstance.cs:496`）
与 **Boomerang**（`RealPlayBoomerangInstance.cs:810/813/847/859`）调用 `BeginProjectileCasePhase(...)` 却从不分配
→ `ObserveProjectileCaseFrame:161`（唯一无守卫解引用）在**该序列的第二个采样帧**抛 NRE（第一帧只登记基线，`:173`）。
该调用位于 `RealPlayProbe.LateUpdate:183`，排在 `ObserveProjectileInstanceFrame():184` 与心跳写入 `:196` **之前**，
故每帧异常永久截断 LateUpdate 余下部分。

**三处后果（均有磁盘原始证据）**：
- (a) 客机副本观察器整段不运行 → `#36 runner.log:18` `REJECTED PROBE_FAILED B: ... client observed exactly 5 replica world IDs got=0`。
- (b) 逐帧序列只剩表头 → `issue36-round1-…-motion/native/{A,B}/projectile-instance-frames.tsv` 各 **1 行**。
- (c) 心跳冻结 → `#37 native/A/frame-heartbeat.txt = 4930`（frame-times 显示 4930 在 30.9 s，运行持续到 frame 6000+）
  → `run_real_play_probe.ps1:270-271`（20 s 阈值）抛 `FRAME_HEARTBEAT_STALLED A/B`。

**NRE 计数**：#36 Motion A `5254` / B `5101`；#37 Motion A `1225` / B `1231`、Performance A `1182` / B `1201`。
**判别性对照**：同一提交的 #35（入口自己分配 `RealPlayChancebulonInstance.cs:345`）四端 NRE `0/0/0/0` 且两轮 EXIT=0 并已结算 —— 有分配者干净、无分配者崩。

**核验**：`wf_4a816476-1d2` 两名独立 `wf-verifier`（CODE PATH / CONSEQUENCE 两视角）**均无法反驳**（refuted=false），
各自回溯到真实 `player.log` 堆栈。主控另独立核对 #36 的两份 `case-result.json`（status=`FAIL_NATIVE`，head `8c3237c9`）、
1 行 TSV 与 NRE 计数。

**修复**（worktree `.claude/worktrees/wf_4a816476-1d2-7`，仅 `tests/RealPlayProjectileCases.cs`，+10 行，**已 stage 未 commit**）：
```csharp
private void BeginProjectileCasePhase(int phase)
{
    bool freshSeries = phase == 0 || projectileCasePhase == 0;
    // ...注释...
    if (projectileCaseFrames == null) projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
    projectileCasePhase = phase;
    if (!freshSeries) return;
    ...
}
```
惰性分配：六个自行预分配的入口保持各自 20000 容量与语义不变；不触 `src/`；不动 `LateUpdate`；不改任何断言/阈值/证据字段；
`projectileCaseFrames` 不在 wiring 检查的 guarded-writer 列表内（`test_projectile_case_observation.ps1:114-115`），
且该文件要求 `projectileCaseFrames` 成员声明恰好一处（`Add-ProbeMembers:268-270`）——本修复不新增成员，满足。

**离线证据**（编辑器报告，Check 核验员 `aa8813549e18c2254` 尚未返回）：`run_real_play_probe.ps1` 无 `-LaunchGame` 编译 `EXIT=0`（`COMPILE-ONLY NOT-LAUNCHED`）；
`test_projectile_case_observation.ps1` PASS_OFFLINE 40 用例 / 483 检查 / 0 失败；`test_projectile_case_wave_mutations.ps1` 11 变异 11 捕获。

**未覆盖（如实记录）**：两个 instance 入口仍未分配 `projectileCaseMap` / `projectileCaseStarted`，
故 `worldProjectiles` 列恒为 0、`seconds` 用 `Time.realtimeSinceStartup`；票面要求的 p50/p95/p99 取自 `frame.ms`（现已可用）。
真实原生重跑仍必须起游戏。

## 3. 本轮并发工作流现状（截至本次暂停）

| 工作流 | 票 | 最后阶段 | worktree | 状态 |
| --- | --- | --- | --- | --- |
| `wf_4a816476-1d2` | #36 + #37（共享夹具缺陷） | `check:worktree-diff` | `wf_4a816476-1d2-7`（+10 行，已 stage） | 编辑已完成，Check 核验员运行中 |
| `wf_12523efb-9a8` | #38 `cerebral-bore-attach` | `build:issue38` | `wf_12523efb-9a8-2`（空） | 编辑器运行中 |
| `wf_18686b3a-eb2` | #40 `input-guided-owner-aim` | `build:issue40` | `wf_18686b3a-eb2-2`（空） | 编辑器运行中 |
| `wf_ad1ee5ce-605` | #39 `helix-inverted-phase` | `build:issue39` | `wf_ad1ee5ce-605-2`（空） | 编辑器运行中 |
| `wf_1f38ca70-40b` | #41 `robotech-lock-countercurve` | `scan:issue41` | — | 扫描中 |
| `wf_ba6e19d4-6fa` | #43 `grenade-height-bounce` | `build:issue43` | `wf_ba6e19d4-6fa-2`（空） | 扫描失败（并发 422），编辑器运行中 |
| `wf_a66a5c59-5cd` | #44 `instant-single-target` | — | — | **失败**：并发 422，未做任何工作 |
| `wf_326009ce-ce4` | #42 `tachyon-endpoint-reverse` | — | — | **失败**：并发 422，未做任何工作 |

工作流脚本：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-goal-scratch-20261016\wf-ticket-impl.js`
（参数化三阶段 `scan → build(worktree) → check`；用 `args` 传 `issue/testId/entryId/bodyPath/title`）。
原生重跑脚本：同目录 `wf-native-rerun.js`（`Preflight → Run → Check`，一次一票串行）。
票面正文副本：同目录 `body-<票号>.md`（201 张 open 票全部已落盘）；`ticket-ids.json` 为票号→测试 ID/条目 ID 映射。

## 4. 恢复本轮工作所需的具体指针

### 4.1 合并并落盘夹具修复（**第一步**）
```powershell
# 主检出内（先清 GIT_CONFIG_* ）：
git -C .claude/worktrees/wf_4a816476-1d2-7 diff --cached --binary | git apply --3way
git add tests/RealPlayProjectileCases.cs
# 提交消息带 refs #36 refs #37，不带关闭关键词
./tools/sync_gitea.ps1 -Message "fix: 修复共享弹幕用例帧序列在实例入口下未分配导致的观察面中断 refs #36 refs #37" -Paths tests/RealPlayProjectileCases.cs
```

### 4.2 #36 / #37 的原生重跑（**修复落地后按票面原命令**）
- **#36 冻结身份**（`build/goal-20261016-receipts/issue36-freeze/identity.json`）：
  commit `8c3237c9bedf02256fc8e8beef85ae9518645dae`；snapshot `G:\...\etgm-native-candidate-8c3237c9-20261016-215934`；
  ProductPath `local\issue4-20261016-215906571-d1bef615\EtgMultiplayerMod.dll`；DLL `7AC4F91DB6D812184D6A05891B791CC002A370DC50715A266757079D4527A492`。
  命令见 `issue36-freeze/commands.txt`：`test_red_shotgun_spread_native.ps1 -Measurement Motion -WaveMode legacy -Seconds 15`
  与 `-Measurement Performance -WaveMode script-overlap -Seconds 15`。
  **注意**：该 `commands.txt` 的 `## Results` 段是**陈旧/错误的**（写 EXIT=129、未启动），与磁盘上真实存在的两次运行不符 ——
  两次运行都真的起了游戏并写了 `case-result.json status=FAIL_NATIVE`。重跑时**不要**沿用那段 Results。
  因夹具修复会改变提交，**必须另开新候选提交与快照**（不能复用 `8c3237c9` 与它的 DLL）。
- **#37 冻结身份**（`issue37-freeze/identity.json`）：
  commit `95002217ba0001e259243b830f7ccd075a323879`；snapshot `G:\...\etgm-native-candidate-95002217-20261016-223837`；
  ProductPath `local\issue4-20261016-223820255-4abb78b8\EtgMultiplayerMod.dll`；DLL `B9ADD4D1772669E43E3E58DA030F6E01299831B62B842F31FD7ABE04FCEEE5CF`；
  命令见 `cmd1-motion.command.txt` / `cmd2-performance.command.txt`：`test_boomerang_return_native.ps1 -Measurement Motion -Throws 6 -Seconds 20`
  与 `-Measurement Performance -Throws 6 -Seconds 20`。同样**必须另开新候选**。
- 冻结流程：`HEAD == origin/main` 且无已跟踪改动 → `tools/build_review_candidate.ps1 -RetainCandidate` → `git clone --depth 1` 快照 → `identity.json` 写入**全新** `build/issue<N>-<tag>-freeze-<time>/`。
- **`issue37-freeze/comment37-DRAFT.md` 里那条「需要用户决定」不必再问**：Goal 原文已写明「还欠实现就只改这张票范围内的代码，改完必须测」，
  夹具修复属于票内范围。该草稿可直接改写成三态贴纸。
- #36 已在 comment 2524/2527/2785/2939/2940 有过**唯一一次退回**；本次重跑若再不过，按规则**停止重试、改贴「卡住了」**并列出两次失败点与待决事项。
- 原生重跑脚本入口：`Workflow({scriptPath: "...\\etgm-goal-scratch-20261016\\wf-native-rerun.js", args: {...}})`；
  参数 `issue / freezeDir / snapshot / productPath / outMotion / outPerformance / cmd1 / cmd2`。

### 4.3 三张实现票（#38/#39/#40）与 #41/#43
三个编辑器（#38/#40/#39）注册进**同一批共享文件**（`tests/RealPlayProbe.cs:804` 派发、`tests/run_real_play_probe.ps1:118/131/153/653` 冻结源清单、
`tests/projectile-instances/` 目录），因此它们的 worktree diff **必须串行**应用：
```powershell
git -C .claude/worktrees/<wt> diff --cached --binary | git apply --3way   # 逐个，检查冲突
```
每张票随后按票面自带的测试 ID 独立冻结 + 跑测（原生串行，一次一票）。
- #38 `cerebral-bore-attach` / `PRJ-PLAYER-CEREBRAL-BORE`
- #39 `helix-inverted-phase` / `PRJ-PLAYER-HELIX`
- #40 `input-guided-owner-aim` / `PRJ-PLAYER-INPUT-GUIDED`
- #41 `robotech-lock-countercurve` / `PRJ-PLAYER-ROBOTECH`（扫描中）
- #42 `tachyon-endpoint-reverse` / `PRJ-PLAYER-TACHYON-REVERSE`（**待重开**，因并发 422 失败）
- #43 `grenade-height-bounce` / `PRJ-PLAYER-GRENADE-HEIGHT`
- #44 `instant-single-target` / `ATK-PLAYER-INSTANT-SINGLE`（**待重开**，因并发 422 失败）

## 5. 票面状态（本轮暂停点，已实时复核 201 张 open）

| 票 | 状态 | 说明 |
| --- | --- | --- |
| #30 | 卡住了（open） | 评论1890，不自动恢复 |
| #31 / #32 / #35 | closed | 此前通过 |
| #33 | 卡住了（open） | 评论1907；WIP 三件未提交 |
| #34 | 卡住了（open） | 评论1908 |
| #36 | open | 唯一一次退回（2524/2527/2785/2939/2940）；夹具修复**未提交** |
| #37 | open | 原生两轮均因夹具缺陷失败；夹具修复**未提交** |
| #38 / #39 / #40 | open | 实现中（`source_reviewed_test_pending`） |
| #41 | open | 扫描中 |
| #42 / #43 / #44 | open | #42/#44 因 422 未开工；#43 扫描失败但编辑器在跑 |
| #45–#48 | open | `[弹幕组件待核]` 玩家攻击组件，均 `planned_not_implemented`，下一批 |
| #49–#76 | open | `[弹幕实例/模式]` 小怪/Boss 具名弹幕，均 `planned_not_implemented` |
| #77–#93 | open | `[Boss表现]` 批次 |
| #94–#214 | open | 其余 open（121 张，多为 2026-10-16/17 新增批次） |
| #4/#8/#23/#25 | open（伞票） | 不单独成轮；仅当专项票结论直接改进它时追加一条结论 |

**open 总数 201**（[4..25 伞票及邻近 19 张] + [30/33/34/36] + [37..48 十二张] + [49..76 二十八张] + [77..93 十七张] + [94..214 一百二十一张]）。
**跳过 #17**（Goal 明文）；无贴纸、但评论显示已交给外部终端且无回执的票视为仍在测、跳过。

## 6. 清理（本轮暂停时的实际状态）

- 已删除：陈旧且已完全合入 main 的 worktree `wf_5e4250b1-230-1`（其 7 个文件 6 个与 HEAD 逐字节相同、第 7 个 diff 为空）。
- 已失效未删：`wf_326009ce-ce4-2`（#42，工作流 422 失败，worktree 空，被编辑器进程锁定；`git worktree list` 已不列，`git worktree prune` 亦未清）。
- 残留待清：`local/issue4-20261017-001457290-c01e7d36/`（295077 B，仅 `result.json`，plan-only 回执）。
  `local/` **只能用** `tools/prune_local.ps1` 清，且需 schema 3 精确计划哈希 + `-ConfirmQuiescent`；
  清不掉就记 **BLOCKED** 并保留残留。
- 本轮**未运行**任何原生实机测试，无新的运行副本或缓存；临时测试产物 0B → 0B（除上述既有残留）。

## 7. 2026-10-17 01:4x 更新：#36/#37 已完成本轮判定

### 7.1 夹具修复已落地

- 提交 `4a84cfb337a4ade481eec4cfd40496c5eda7d139`（`fix: 修复共享弹幕用例帧序列在实例入口下未分配导致观察面中断 refs #36 refs #37`），已同步 Gitea（`SYNCED`），HEAD == origin/main。
- 提交内 `tests/RealPlayProjectileCases.cs` blob = `402e493265ab393668d41a9365f0e5e20de4014d`，与核验过的 worktree 副本逐字节相同。
- 主控独立重跑（非作者）：`test_projectile_case_observation.ps1 -Case all` -> `PASS_OFFLINE cases=40 checks=483 failures=0`、`cleanup.status=CLEANED`；`test_projectile_case_wave_mutations.ps1` -> `mutations=11 caught=11 survived=[] workingTreeUnchanged=true`。
- 夹具工作流 `wf_4a816476-1d2` 收尾：8/8 agent，**三名核验员全部 refuted=false**（含 Check 核验员从源码+磁盘日志独立确认）。

### 7.2 第 2 轮冻结身份（#36 与 #37 共用）

- sourceCommit `4a84cfb...`；快照 `G:\...\etgm-native-candidate-4a84cfb-20261017-fixture-fix`；
  ProductPath `local\issue4-20261017-011415672-1226d370\EtgMultiplayerMod.dll`；DLL `1C4C85C7C64D7011522F9159B4B1191B0E3406D66AB8A34147B943DBF5073C7B`；
  manifest `CAB18ABAC602A6AA1182902E46CB523BBB0112906F1767B19AA450A86717C174`（304 源）；
  身份落盘 `build/goal-20261017-receipts/issue36-37-freeze-round2/{identity.json,identity37.json}`。
- 命令均按票面原文，只替换 `-ProductPath` / `-Out`。

### 7.3 贴纸

| 票 | 贴纸 | 评论 | 依据 |
| --- | --- | --- | --- |
| #36 | **卡住了**（open） | 2946 | 第 1 轮已退回（2524/2527/2785/2939/2940），第 2 次仍不通过 -> 按 Goal 停止重试、改贴「卡住了」 |
| #37 | **退回修正**（open） | 2947 | 本票第一次退回（此前 0 评论） |

**#36 第 2 轮原始结果**（夹具已修：NRE 5254/5101 -> **0/0**；逐帧序列 1 行 -> **3840/3758 行**；心跳 9658/7484 正常）：

- Motion `status=FAIL_NATIVE` / `childExit=1`：`bullet 0 keeps continuous straight motion teleports=21`。主控从原始 TSV 复算：脚本位移最大 **0.08334**、超 `scriptBound` **0 行**；`predictionJump` **0 行**（最大 0.083298）-> `instanceTeleports` 只能来自 `rigidJump` 分支，而 `|rigid-predicted|` 单轴最大 **0.11024**、rigid 速度是 759 个连续小量。**轨迹连续，是刚体碰撞响应被判成瞬移**；全部弹体以 `native_termination:HitTile/HitRigidbody` 结束。
- Performance `status=FAIL_NATIVE`：`ended=1611 expected=1640`、`scheduleDrained=False`、`volleysDispatched=328`。
- 分位：Motion p50/p95/p99 = 4.12/5.34/7.21 ms（max 77.48，>50ms 1 帧）；Performance p50/p95/p99 = 5.88/10.11/11.74 ms（max 82.83，>50ms 5 帧）。
- **待用户决定**：`rigidJump` 是 `tests/RealPlayProjectileInstance.cs:1068-1074` 的共享判据（#33/#35 也在用），不自行改。三条方向已写进票面。

**#37 第 2 轮原始结果**（夹具已修：NRE 1225/1231 -> **0/0**；心跳不再冻结；`boomerang-frames.tsv` A 1498 / B 1508 行）：

- Motion 与 Performance 一致：**原版弹体一发未生成**。A 端 `realplay.log` 六次击发都真实发生（`BOOMERANG fire ordinal=0..5`），但 `BOOMERANG-CHECK False the engine really created original boomerang projectiles created=0`，连带 outbound/queue/return/ended/stun/sampled 全 False；B 端 `client really observed the replicated boomerang IDs count=0`。
- 配置/竞技场/目标/装备路径全部成立（`BOOMERANG-CONFIG gunId=656 gun=Glaive prefab=GlaiveProjectile speed=20 damage=25 range=100 stun=5`、`equip gun=656 ammo=100 path=inventory.AddGunToInventory(discovered, makeActive:true)`、`targets=2 AngryBook(Clone)`）。
- 缺口：`DispatchBoomerang`（`tests/RealPlayBoomerangInstance.cs:893-921`）的 `forceAimPoint` + `forceFire/forceFireDown` 同帧脉冲没有触发原版 `Gun.Attack()`（`decompiled/PlayerController.cs:8434/8451`）；`boomerangCreated` 在 `:387` 自增，本轮恒 0。
- 分位：Motion p50/p95/p99 A=16.58/18.95/20.19、B=16.58/18.30/22.21 ms；Performance A=16.59/18.22/19.92、B=16.58/18.41/22.24 ms（max 均 <330 ms，出现在切场景首帧）。

### 7.4 本轮票面状态（更新）

| 票 | 状态 | 说明 |
| --- | --- | --- |
| #36 | **卡住了**（open） | 评论 2946；两次失败点与三条待决方向已写 |
| #37 | **退回修正**（open） | 评论 2947；唯一一次退回已用，下次仍不过即转「卡住了」 |
| #38 / #39 / #40 / #41 / #43 | open | 实现工作流仍在跑（#39 全部 staged，其余在写条目） |

### 7.5 下一会话接手要点

1. **#36 需要用户决定**（`rigidJump` 共享判据），不自动恢复。
2. **#37 需要在本票范围内修 `DispatchBoomerang` 的输入脉冲通路**，改完必须按同一份票面命令重跑（冻结身份另开新候选，`4a84cfb` 的 DLL 不可复用）。
3. **`wf-native-rerun.js` 已修两处真缺陷**：Preflight 曾指派给无 Bash 的 `wf-scanner`（现改默认全工具 agent）；模板字符串内的嵌套反引号导致解析失败（已改）。身份目录只有 `identity.json` 时 Preflight 会**重建**命令而不复述原文 —— 后续应在冻结时同时写 `cmd1/cmd2.command.txt`。
4. **`wf-verifier` 无 Bash**（`C:\Users\17559\.claude\agents\wf-verifier.md` 的 `tools: Read, Grep, Glob, LSP, ToolSearch`），核验员无法自行重跑套件；离线证据由主控以非作者身份独立重跑补足。该 agent 定义现已改为 `model: claude-opus-5-5`。

## 8. 2026-10-17 01:48 交接（用户换会话，只收 #37）

**本轮范围改为：#37 一张。** 其余实现票一律不合并、不跑测、不再开新工作流。

### 8.1 五个实现工作流的中间产物已救援落盘

用户指示停止接新任务并换会话，故把当时仍停在各 worktree 里的**已 stage 全量 diff** 存为 patch
（`build/wf-rescue-20261017/`，gitignored，不改主检出）：

| patch | 票 | 字节 | 文件数 |
| --- | --- | --- | --- |
| `wf_12523efb-9a8-2.patch` | #38 `cerebral-bore-attach` | 118051 | 7 |
| `wf_ad1ee5ce-605-2.patch` | #39 `helix-inverted-phase` | 114021 | 7 |
| `wf_18686b3a-eb2-2.patch` | #40 `input-guided-owner-aim` | 104707 | 7 |
| `wf_ba6e19d4-6fa-2.patch` | #43 `grenade-height-bounce` | 107093 | 7 |
| `wf_1f38ca70-40b-2.patch` | #41 `robotech-lock-countercurve` | 81951 | 1（仅新增 `tests/RealPlayRobotechInstance.cs`，未接注册） |

四张完整 patch 的 `Check` 阶段核验员当时**未返回**（journal 停在 `started check:issueNN`），
即：这些改动**没有通过独立核验**，`#38/#39/#40` 的离线自证来自其作者编辑器本身。
恢复时若要合并，仍须串行 `git apply --3way` 后补独立核验，不得直接当作已核验。
worktree 未删除，恢复可直接用：`.claude/worktrees/<同一目录名>`。

### 8.2 本轮只做 #37

- #37 当前状态：**退回修正**（评论 2947，唯一一次已用）。若此次再不过，按 Goal 转「卡住了」，不再重试。
- 缺口（第 2 轮已定位）：`DispatchBoomerang`（`tests/RealPlayBoomerangInstance.cs:893-921`）的
  `forceAimPoint` + `forceFire/forceFireDown` 同帧脉冲没有触发原版 `Gun.Attack()`
  （`decompiled/PlayerController.cs:8434` `GetButtonDown(Shoot) || forceFireDown`、`:8451` `m_CanAttack && flag`）；
  六次 `BOOMERANG fire` 都发生，但 `boomerangCreated` 恒 0（`:387` 自增点）。
- 修完**必须**按票面原命令重跑，且**另开新候选**（`4a84cfb` 的 DLL 与快照不可复用）：
  `test_boomerang_return_native.ps1 -Measurement Motion -Throws 6 -Seconds 20` 与 `-Measurement Performance -Throws 6 -Seconds 20`。
- #37 第 2 轮冻结身份见 §7.2；命令与冻结流程见 §4.2。

### 8.3 未做

- #38/#39/#40/#41/#43 未合并、未冻结、未跑测；票面一律保持 open，无新贴纸。
- #36 仍待用户决定（`rigidJump` 共享判据），未动。
- 主检出未改：`git status` 仍只有 #33 WIP 三件 + 既有未跟踪 docs/tools。

### 8.4 #37 根因补全（第 3 轮开始前已确证，2026-10-17 01:5x）

第 2 轮日志 `native/A/realplay.log:106` 明写 **`charged=True`**：Glaive 的模块 shootStyle 是
`ProjectileModule.ShootStyle.Charged`。原版充能枪是三段式，单帧脉冲必然产不出弹体：

| 段 | 引擎路径 | 位置 | 该帧是否生成弹体 |
| --- | --- | --- | --- |
| 按下 | `Attack()` -> `HandleInitialGunShoot` 充能分支：`chargeTime=0`、`chargeFired=false`、`return true` | `decompiled/Gun.cs:3962-3976` | **否** |
| 按住 | `HandleSpecificContinueGunShoot` 充能分支：`chargeTime += BraveTime.DeltaTime * ChargeAmountMultiplier` | `decompiled/Gun.cs:4120-4183` | 否 |
| 松手 | `CeaseAttack` -> `HandleSpecificEndGunShoot` 充能分支：`GetChargeProjectile(chargeTime)`，非空且 `canAttack && !IsGunBlocked` 时 `ShootSingleProjectile` | `decompiled/Gun.cs:4281-4360` | **是** |

另有独立缺陷：`DispatchBoomerang`（`tests/RealPlayBoomerangInstance.cs:905-921`）在**同一次同步调用内**
设 true 又立刻翻成 `forceFireUp=true`，而 `PlayerController` 每帧只在 `HandleGunFiringInternal`
读一次这些字段（`decompiled/PlayerController.cs:8434/8456/8481/8491`）—— 脉冲根本没到引擎。

**结论**：`created=0` 不是产品缺陷，是夹具用单帧脉冲驱动一把充能枪。修法是在夹具里改成
跨帧的「按下 -> 按住到真实充能 -> 松手」阶段机，充能时长取自模块自身的 `chargeProjectiles` /
`LongestChargeTime`，并保留全部既有 `BoomerangCheck` 与证据键不 weakening。

## 9. 2026-10-17 02:2x：#37 第 3 轮结束，贴「卡住了」（评论 2954）

### 9.1 本轮唯一的票

用户指示本轮只收 #37。其余实现票（#38/#39/#40/#41/#43）只保留 `build/wf-rescue-20261017/` 里的 diff，
**未合并、未冻结、未跑测、票面无贴纸**。三个插队的实现工作流（#45/#46/#47）已停止。

### 9.2 #37 第 3 轮：夹具根因修好并得到证实

第 2 轮失败点 `created=0` 的根因是**两条夹具缺陷**（见 §8.4）：同帧脉冲被引擎吃掉 + Glaive 模块是
`ShootStyle.Charged` 的三段式。改法：`tests/RealPlayBoomerangInstance.cs` 改成跨帧阶段机
`按下 → 充能 → 松手 → 归零`，充能时长取自模块真实 `chargeProjectiles`/`LongestChargeTime`（有上限）。
提交 `3ef3255b`，已同步 Gitea。

自查中修掉自己引入的两处真缺陷：`Gun.ShootSingleProjectile` 是 void（postfix 永远绑不上，改用既有
`Projectile.Start` 钩子归属）；阶段机到 3 后不回 0（会让后续击发被永久挡住）。

**第 3 轮结果**：`created=6`、`stuns=6 dequeues=6`、`outbound/queue/return/stun` 全 True、
`pulseCharging=True`、`chargeArtifacts=0`。独立核验员 `refuted=false`，判定驱动**确实让枪开火了**，
但生成钩子是池级 `Projectile.Start` 按组件过滤，**不构成排他归属**。

### 9.3 第 3 轮失败点（A 端，三项）+ B 端一项

```
False bounded evidence has no dropped rows or frames rowsDropped=138 frameDrops=0
False no unbound or duplicate native boomerang unbound=330 duplicate=0
False the original projectile really ended ended=0 of 6
B: False the client really observed the replicated boomerang IDs count=0
CHECK False original boomerang outbound/queue/return/stun observations recorded
```

`unbound=330` 是本轮最重信号：活着的本票弹体里没有拿到产品世界 ID 的数量远多于 6 发本体。

### 9.4 冻结身份（第 3 轮）

源码提交 `3ef3255b3f530343ff53d6c7e2f73152cee9a66c`；快照
`G:\...\etgm-native-candidate-3ef3255b-20261017-charge-drive`（干净）；
ProductPath `local\issue4-20261017-020921016-339ca4b8\EtgMultiplayerMod.dll`；
DLL `C86A843D6DC9E2C296EFF3C719B11A3F59546B7B29D72F09E9DB97CC1F87D2CD`；
manifest `9267024C10602F01CC1B961543D3B997AD97F91D5635E741CC1FDB38834B3741`（304 源）；
身份与命令原文 `build/issue37-charge-drive-freeze-round3/`。

分位：Motion A 16.60/18.27/19.82 ms（max 22.51，>50ms 0）；Performance A 16.58/19.02/20.03（max 20.72，>50ms 0）；
B 端 p99 22.70 / 22.22，Performance B max 64.40（>50ms 1 帧）。两次运行 `exit=1`，67.9 s / 65.8 s。

### 9.5 状态

| 票 | 状态 | 说明 |
| --- | --- | --- |
| #37 | **卡住了**（open） | 评论 2954；两次失败点、原始证据、未覆盖项与两项待决事项已写 |
| #38/#39/#40/#41/#43 | open | diff 仅在 `build/wf-rescue-20261017/`，未合并未跑测无贴纸 |

**#37 需要用户决定**：(1) `unbound=330` 与 `ended=0 of 6` 属于产品侧，是否并入本票范围；
(2) 是否换方向重试（例如换非充能回旋配置、或把世界 ID 绑定拆成独立票）。按 Goal 已停止重试，不自动恢复。

### 9.6 清理与终态

- 跑测后 EtG 进程数 0，无 csc/dotnet/MSBuild 残留。
- 冻结目录 14940 B；两份输出目录各约 40 MB，为票面要求的运行副本，保留。
- `local/` 残留：`issue4-20261017-001457290-c01e7d36`（既有，plan-only）、`011415672-1226d370`（第 2 轮候选）、
  `020921016-339ca4b8`（第 3 轮候选，**被本轮被测身份引用，不得清理**）。

### 9.7 清理：`local/` BLOCKED（不自行删除）

按 Goal「每轮结束清理临时产物，`local/` 只用 `tools/prune_local.ps1`；清不掉就记 BLOCKED 和残留」执行：

- `tools/prune_local.ps1 -Before 2026-10-17`（只读盘点）-> `status=BLOCKED`、
  `error="拒绝重解析点：...\local\prune-execution-synthetic-20261011-211128949-8"`。
- 根因：`local/` 下存在 3 个**既有** junction（非本轮产物，属 2026-10-11 的旧测试）：
  `prune-execution-synthetic-20261011-211128949-8`、`prune-execution-synthetic-20261011-211517718-8`、
  `work-governor-review-87e27f20`。工具在 `Assert-PrunePath` 处对重解析点 fail-closed，拒绝继续。
- 因此 `local/` **无法用规定工具清理** -> 记 **BLOCKED**，不自行删除（Goal 明文禁止绕过该工具）。

**本轮新增残留（3 个极小目录，仅 `result.json`）**：`local/prune-20261017-021953-699`、
`local/prune-20261017-022002-468`、`local/prune-20261017-022020-309`（各约 3 KB，来自上面三次盘点尝试）。

**既有残留（本轮未动）**：
- `local/issue4-20261017-001457290-c01e7d36`（295077 B，plan-only 回执，第 1 轮既有）。
- `local/issue4-20261017-011415672-1226d370`（第 2 轮候选产品）。
- `local/issue4-20261017-020921016-339ca4b8`（第 3 轮候选产品，**被本轮被测身份引用，不得清理**）。

`local/` 总条目数 2936（既有大盘），本轮未对其做任何删除。

**清理前后占用**：`build/issue37-charge-drive-freeze-round3/` 14940 B（保留：命令原文、stdout/stderr、身份）；
两份运行副本 `.../build/issue37-round3-20261017-charge-drive-{motion,performance}/` 各 40.4 MB / 40.3 MB（票面要求的运行副本，保留）。
本轮临时编译产物（guard 与 probe DLL）已在编译收尾处删除（`beforeBytes 985149 -> afterBytes 0`）。
