# 目标票清算 · 第 5 轮（#36–#48 收口）

日期：2026-10-17
基线：`a330223`（main，HEAD == origin/main，SYNCED）

## 本轮已定状态

| 票 | 状态 | 说明 |
|----|------|------|
| #36 | 卡住了 | 前轮贴（comment 2959） |
| #37 | 卡住了 | 前轮贴 + 第 4 轮补充（2954 / 2962） |
| **#38** | **卡住了** | **本轮原生实测后贴（comment 3167）** |
| **#39** | **卡住了** | **本轮原生实测后贴（comment 3168）** |
| #40–#43 | 待测（本轮已合并实现） | #41 实测中；#40/#43 待跑 |
| #44–#48 | 待测（实现中） | #42/#46 实现完成；#44/#47/#48 仍在写 |
| #4–#15、#18、#23、#25 | 卡住了 | 前轮贴（3059–3161） |
| #19、#21、#22 | 退回修正 | 前轮贴（3155–3157） |
| #122–#214 | 卡住了 | 前轮贴（93 张，comment 3010–3057） |

## #38 / #39 同一根因（重要）

两票**同一类结构性缺陷**：夹具的**发现阶段找到了唯一的真实配置，准入阶段又用它自己的规则否掉它**，
于是 `created=0`、无任何原生证据。都不是 mod 同步缺陷，是**票面要求的前置资源不可达**。

| 票 | 夹具找到的唯一配置 | 夹具自己的准入规则 | 冲突点 |
|----|-------------------|-------------------|--------|
| #38 | `Cerebral_Bore` id 362，**只以 synergy 换装存在**（4 把枪全是换装） | `:1110-1111` 要求 `!config.synergy` | 无普通来源 |
| #39 | `Twin_Energy_Blaster` id 230，`paired=false`（**全库 0 对 mirror 模块**） | `:1103` 要求 `config.paired` | 无成对来源 |

两票均已按票面「资源缺失不算通过」判 **卡住了**，并写明所需业务决定（放宽准入 or 指定资源）。

## #38 原生实测结论（卡住了）

被测身份：`a330223` 基线 + 本轮合并；DLL SHA256
`3829A92679D4CCD651AE78AA9CD6CC01B086B07BBBFA4C7D53198EF6D5CE903B`；
命令 `tests/test_cerebral_bore_attach_native.ps1 -Measurement Motion -Throws 4 -Seconds 25`；
证据目录 `build/native-issue38-20261017-035212`（本次在**兄弟工作树**
`etgm-merge-38-48` 内，故路径前缀不同）。

结果：双端真起（`launched=2`），夹具竞技场成立，权威端 15 项检查 **10 项失败**，
根因 `created=0`——**没有一颗原版 cerebral bore 弹体被创建**。

关键：夹具**运行时发现**扫遍全库，得
`4 Gun(s) carry it, only a synergy-swapped configuration exists`，
即 `Cerebral_Bore`(id 362) 只以 synergy 换装形式存在；而夹具**自己的准入规则**
（`RealPlayCerebralBoreInstance.cs:1110-1111` 要求 `!config.synergy`）随即否掉了
自己找到的这唯一配置。两处规则互斥 ⇒ 本票在当前资源条件下**产不出原生证据**。

判为**卡住了**（缺业务决定）：要么接受 synergy 换装配置为合法被测资源（放宽 :1110-1111），
要么另行指定一个非换装的 `CerebralBoreProjectile` 载体。已按票面「资源缺失不算通过」判定。

进程终态：`process-finalization.json` 两端 `disposed:true`、`failures:[]`；
`remainingGamePids=[]`；存档备份 16089685 字节；样本 70 秒（`-Seconds 25`）。
未覆盖：Performance/压力路径、帧分位 p50/p95/p99/max、GC、逐 ID 主客比对（无 ID 可比）。

## #38–#43 合并（本轮核心工作）

### 背景与问题

5 张票（#38 cerebral-bore-attach、#39 helix-inverted-phase、#40 input-guided-owner-aim、
#41 robotech-lock-countercurve、#43 grenade-height-bounce）各自独立实现，**都改同一批共享文件**：
`tests/RealPlayProbe.cs`、`tests/RealPlayProjectileInstanceArena.cs`、`tests/run_real_play_probe.ps1`。
互相直接冲突，单张能过不代表五张共存能过。

### 失败的两次尝试（如实记录）

1. **串行 `git apply --3way`**：第 2 张起共享文件进 `UU` 未合并态，第 3、4 张报
   `does not exist in index`。**放弃**。
2. **上游 merge agent（`wf_8798439b-097`）跑错工作树**：该编辑器无自己的 worktree
   （meta 里没有 `worktreePath`），继承了 session cwd 指向
   `.claude/worktrees/wf_c3fc1818-ac8-4`——**正是 #46 Raiden 编辑器刚写入并 staged 的同一棵树**。
   两个写入者共用一棵树 ⇒ 两份身份都不可信。**弃用该 worktree 的全部产出**（我的 TaskStop
   够不到该 agent，改为不再采信其输出，并将该 worktree 整体作废）。

### 本轮做法（确定性合并）

不再手工解冲突标记，改为按公共基线做**结构化三方合并**：
以 HEAD 为公共基线，用 `difflib` 取每张票相对基线的每个编辑块
（`(偏移, 行数) -> 新增行`），再按偏移**从后往前**回填：

- 块内只有插入 → 直接插入；
- 块是单行替换且各票行**同前缀/同后缀** → 取最长公共前缀与后缀，把各票的**中段拼接**
  （这正是 4 个 allow-list 数组和 `MatchesInstance` 链的形状）；
- 块是同一条语句被各票分别在其**前/后**追加 → 按锚点归并（`if (BoomerangMode)` 行
  robotech 在其**前**插 `if (RobotechMode)`，其余四票在其**后**插 `else if`）。

脚本：`C:\Users\17559\AppData\Local\Temp\etgm-merge\merge_shared.py`

期间修掉的两个自身缺陷：
- Python 写入把 **CRLF 转成 LF**，造成 2148 行假删除；改 `newline=""` 读写后消失（现 7 行删除）。
- `common_suffix` 忘了**反转**再比对，把长行**尾部**拼成了倒序乱码；修正后为干净的单行改动。

### 合并结果

工作树：兄弟目录 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-merge-38-48`
（分支 `merge-38-48-sib`，基线 `a330223`）。

> 注：**必须**放在 mod 目录的兄弟位置。放在 `.claude/worktrees/` 下时，
> `build_and_run.ps1` 的 `$root = Split-Path -Parent $PSScriptRoot` 会解析到
> `.claude\worktrees\`，导致找不到 `EtG_Data\Managed`、`BepInEx\core`。
> 这也是上游 merge 简报写"用主检出"的原因。

23 文件 / +7951 / −7（= 5 个新模块 + 5 个 JSON 记录 + 10 个 wrapper + 3 个共享文件）。
共享文件增删：`Probe` +16/−1、`Arena` +35/−1、`ps1` +15/−10。

### 证据

- **5 张票的 offline wrapper 全绿**：`build/goal-merge-offline-<stamp>/issue{38,39,40,41,43}`
  全部 `EXIT=0`（#38 19 项、#40 19 项、#41 17 项 …）。
- **整夹子编译（关键）**：`build/check_merge_compile.ps1` 把 5 个新模块**连同全部 probe 源**
  一次性交给 csc，`CSC_EXIT=0`、`DLL_BYTES=1178112`。
  单张 wrapper 只编译自己那一个模块，**看不见跨票符号冲突**（重名私有 helper、
  重复 dispatch 分支），只有这个整夹子编译能看见。
- 5 个模块间**无重名私有 helper**（121 个私有/internal 名，无跨模块重复）。

### 合并中修掉的两处真实缺陷（wrapper 报错暴露）

1. **#40** `test_input_guided_owner_aim_options.ps1` 断言
   `'...InputGuidedInstanceId, StringComparison.Ordinal);'`——要求自己那行**以 `;` 结尾**
   （即链尾）。合并后它不是尾行，断言失败。改为按仓库既有风格 `Contains` 只断言**存在**。
2. **#41** `test_robotech_lock_countercurve_options.ps1` 断言
   `-match "'RealPlayBoomerangInstance.cs','RealPlayRobotechInstance.cs'"`——要求
   robotech 在冻结源清单里**紧挨** boomerang。合并后中间插了另外三张。改为两个
   `Contains` 分别断言存在。

两处都是"我是唯一新条目"才成立的位置假设，**不是功能缺陷**，按最小改动放宽为存在性断言。

### 未覆盖 / 已知边界

- **#43 的 offline wrapper 不校验 C# arena 准入**：把
  `string.Equals(instanceId, GrenadeInstanceId, ...)` 删掉后 wrapper **仍然 EXIT=0**
  （13 项全绿）。该票的准入只由原生跑覆盖。已在负向对照中观察到，**记在此处，不改其 scope**。
- 只有 offline + 编译证据；**没有任何一张跑过原生双端**。原生通过尚未取得。

## 下一步

1. 冻结被测身份（`tools/build_review_candidate.ps1 -RetainCandidate`）。
2. **一次一张**跑原生双端（#38/#39/#40/#41/#43），按票贴三态判词。
3. #44/#47/#48 的编辑器仍在写，等其收口后再并入同一合并候选。

## 清理

- 作废：`.claude/worktrees/wf_c3fc1818-ac8-4`（两写入者污染，整体弃用）。
- 本轮临时产物：`build/goal-merge-offline-*`、`build/fixture-compile-check`、
  `build/goal-merge-neg*` 已删。
- `local/` 仍 BLOCKED（schema 3 删除需 Issue #20 的人工清单），残留清单见前轮记录。
