# Goal 收票轮次记录（2026-10-17 B）

基线：`HEAD = origin/main = 7d1e0a6`。工作区有 3 个 #33 的未提交改动，本轮不触碰。
线上 Gitea `state=open` 实时计数：**201**（不是文档里旧记的 150）。

## 已定状态

| 票号 | 状态 | 被测身份 | 证据指针 | 未覆盖 |
|---|---|---|---|---|
| #36 | **卡住了**（comment 2959） | `build/issue36-native-g188-default-20261016/`，`productSha256 327D4EED…`，`head 234be5be…` | `case-result.json status=FAIL_NATIVE`；`runner.log` 末行 `REJECTED PROBE_FAILED A: FAIL … total=0 expected=5` | 0/5 的二义：未发 vs 未捕获。需业务决定 A/B/C（见评论） |
| #37 | 待第三轮原生 | 冻结身份 `3ef3255b…charge-drive`（**已作废**，新修复必开新候选） | `build/issue37-round3-20261017-charge-drive-motion/native/A/realplay.log:138-149` 的 3 条 False：`rowsDropped=138`、`unbound=330`、`ended=0 of 6` | 两项根因已定位：①扫掠抢走玩家弹道（`src/EtgMultiplayerProjectiles.cs:555` 守卫）②`boomerangByBullet` 从不填 → 两个终止钩子空转 |
| #38 | **退回修正**（comment 2957） | — | 三条行号级缺口 + 一项业务决定（`rowsDropped == 0` vs `MaximumSamples = 48`） | 见评论 |
| #35 | closed（前一轮） | — | — | — |

## #37 第三轮的两项根因（行号级）

1. **敌方通道抢走玩家弹道**：`src/EtgMultiplayerProjectiles.cs:697-698` 的周期扫掠
   `foreach (Projectile p in StaticReferenceManager.AllProjectiles) … CaptureEnemyProjectile(p);`
   对 `Owner` 无过滤；`CaptureEnemyProjectile`（`:548-554`）只挡 `hostProjectileIds` /
   `remoteProjectileIds` / `BeamController`，**从不查 `localPlayerShots`**。于是本模组自己的玩家弹道
   被铸出新的敌方网络 id 写进 `hostProjectileIds`；随后池复用走 `NetworkProjectileReused`
   （`:518-528`）→ `ForgetLocalPlayerShot(__instance, false)`（`:524`）又丢掉玩家通道条目，
   对象被两条通道各复制一次且都不落定。修复：`:555` 加一行 `if (localPlayerShots.ContainsKey(projectile)) return;`。
2. **回旋镖终止事件从未归因**：`tests/RealPlayBoomerangInstance.cs:120`
   `boomerangByBullet` 声明后**从未写入**；`RecordBoomerangTermination`（`:519-534`）
   `if (!boomerangByBullet.TryGetValue(bullet, out shot)) return;` 于是永远提前返回，
   `:392-396` 的两个 Harmony 终止钩子（`AIBulletBank.DestroyBullet`、`BulletScriptBehavior.HandleBulletDestruction`）
   全是空转。真正活着的只有 `:446-452` 的 `projectile.OnDestruction` 回调，它只写 `shot.endedAt`
   （`endedAt`），不写 `shot.ended`；而 `:1132-1141` 的 `BoomerangCheck` 只数 `shot.ended`。
   原始证据：6 发全部 `endedAt != 0`、`ended=false`、`terminations=null`。

## 未开测的大批票（结构性判断，待扫描确认）

- #38–#48：票面**没有原生命令**，入口在 HEAD 不存在 → 多数属 `planned_not_implemented`。#36/#37 是例外。
- #49–#93：弹幕实例 / 模式 / Boss 表现，票面形如 `[弹幕实例] …`，多数缺「固定用例 ID + 独立命令 + 关闭条件」三要素。
- #94–#214：Boss 表现与小怪表现发现批次（`[Boss表现]` / `[小怪表现发现]`），票面是发现清单而非可测用例。

## 未覆盖项（本记录自认）

- 上述结构性判断未经逐票扫描核验，不构成结论。
- 原生实机同一时间只跑一张；本轮尚未跑任何原生。

## 清理状态

- 本轮临时产物：`build/goal-20261016-receipts/comment-36-blocked.md`、`docs/current/tmp-open-issues-*.json`。
- `local/` 已知 BLOCKED（既有 junction）：`local/prune-execution-synthetic-20261011-211128949-8`、
  `local/prune-execution-synthetic-20261011-211517718-8`、`local/work-governor-review-87e27f20`。
- 同步状态：待 `tools/sync_gitea.ps1`。

---

## 追加：#37 第 4 轮（补记，状态仍「卡住了」）

第 3 轮判「缺口不在夹具」被第 4 轮**推翻**。第 4 轮被测身份与结果：

| 项 | 值 |
|---|---|
| 源码提交 = HEAD = origin/main | `a4910b6b2a6ad0e6b1a3d34c42f4eb8268eda845` |
| ProductPath | `local\issue4-20261017-030707149-935c59bd\EtgMultiplayerMod.dll` |
| DLL SHA256 | `D2A05FC62901719D33728217124F9E44A18D72C71F050CF2852DA9FA2943A675` |
| 源码快照 | `etgm-native-candidate-a4910b6-20261017-030733-r4` |
| 运行目录 | `build/goal-20261017-issue37-round4/motion` |
| 结果 | `status=FAIL_NATIVE`、`childExit=1`；3 条 False：`rowDrops=137`、`unbound=329`、`ended=0 of 6` |
| 帧时间 | `p50=16.565 / p95=18.732 / p99=20.168 / max=60.803 ms`，`framesOver50=1`，`frames=1205` |
| 过程终态 | 双端各起一次，判据抛出后 runner 退出 1 |

根因（本轮新证）：回旋弹走**玩家枪口路径**，玩家枪弹体没有 `BulletScriptBehavior`，
故 `BoomerangLiveBullet` 取不到 `Bullet`（`bulletLinked=0 bulletScriptBound=0 bulletLinkRemaining=6`），
两个 Harmony 终止钩子结构上不可达；唯一可达的 `OnDestruction`（`:446-452`）只写 `endedAt`，
而判据（`:1132-1141`）只读 `ended` —— 夹具字段不自洽。`unbound` 同理：
`RefreshBoomerangId`（`:775-780`）只读 `hostProjectileIds`，玩家弹体不在该注册表。

第 4 轮另验证了 `src/EtgMultiplayerProjectiles.cs:555` 守卫**方向正确但非本计数成因**：
独立静态核验 `refuted: false`（未构造出反例），该计数在修复前已是同量级（330→329，噪声）。

#37 唯一一次退回已用完 → 维持「卡住了」，补记见评论 2962。不再重试。

## 本轮落盘总表

| 票号 | 状态 | 证据指针 |
|---|---|---|
| #36 | 卡住了 | 评论 2959；`build/issue36-native-g188-default-20261016/` |
| #37 | 卡住了（第 4 轮补记） | 评论 2962；`build/goal-20261017-issue37-round4/motion/` |
| #38 | 退回修正 | 评论 2957 |
| #35 | closed | 前一轮 |

---

## 追加：#122–#214 共 93 张「小怪表现发现」全部贴「卡住了」

票主决定（2026-10-17）：这一批全部贴「卡住了——缺关闭条件」，`state` 保持 open。

依据（字面统计，非解释）：
- 93/93 票面含「不要求为关闭此票强行证明所有条件组合」
- 93/93 票面含「缺样本不关闭本票」
- 93/93 **没有**「独立验收」段（该段在 `[Boss表现]` 族里是标配）
- 93/93 没有固定用例 ID、没有独立测试命令
- 票面验收段是「后续核验边界」的四条 `[ ]` 待办，不是「什么观测即关闭」

一张没有通过条件的票无法判「通过」；自行编一套关闭条件等于追加票面以外的要求。

贴纸回执：`build/goal-20261017-stickers/receipt.json`（93 条，`ok=93 fail=0`），
评论号区间 3010–3057。脚本：`build/goal-20261017-stickers/carve-blocked.ps1`（可重跑，幂等性由票面文本幂等保证）。

## 追加：#39/#40/#41/#43 + #38 的 rescued 补丁合并

前一轮 5 份 rescue 补丁（`build/wf-rescue-20261017/`）在 4b8ac2c 上**逐份 `git apply --check` 全部通过**。
但 #38/#39/#40/#43 四份都改同样三个共享文件
（`tests/RealPlayProbe.cs`、`tests/RealPlayProjectileInstanceArena.cs`、`tests/run_real_play_probe.ps1`），
串行直接 apply 会在这三处冲突（#41 只加自己的 .cs，不碰共享文件）。

已改用一份合并工作流做手工三路合并，并把合并结果交给 checker 编译 + verifier 反证
「五张票各自被独立准入、独立分发、没有被静默丢掉或交叉接线」。

第一次串行 apply 造成的冲突已完全回退：`git reset` + `git checkout --` 三个共享文件 + 删除补丁新增文件，
工作区回到只剩 3 个 #33 WIP 文件被改的状态（未触碰）。

---

## 追加：低号票与伞票已定状态

| 票号 | 状态 | 评论 | 依据 |
|---|---|---|---|
| #4 | 卡住了（伞票） | 3149 | 票面要求「整体实现、全部表现、全可见同步」，无固定用例 ID / 无命令 / 无关闭条件 |
| #5 | 卡住了 | 3059 | `partial-regression`；剩余验收是整组机制清单，自述「不能据此推导跨通道原子切换…已通过」 |
| #6 | 卡住了 | 3069 | 同上形状（authority-events） |
| #7 | 卡住了 | 3079 | 同上（recovery-namespace） |
| #8 | 卡住了 | 3089 | 同上（clock-and-budget），且属伞票类 |
| #9 | 卡住了 | 3099 | Goop 全生命周期；自述「33 个控制断言不代表全组完成」 |
| #10 | 卡住了 | 3109 | NPC 交互/交易结果 |
| #11 | 卡住了 | 3119 | 展示层租约感知 |
| #12 | 卡住了 | 3129 | 合法楼层就绪 |
| #13 | 卡住了 | 3139 | 自述「代表性画面、身体快照或旧演示视频不能替代全部可见效果验收」 |
| #14 | 卡住了（伞票） | 3150 | 范围清单，无关闭条件 |
| #15 | 卡住了（伞票） | 3151 | 「当前原生路线、真实的端、Steam 与性能」全范围 |
| #23 | 卡住了（伞票） | 3152 | 弹幕基础与冲突主线伞票 |
| #25 | 卡住了（伞票） | 3153 | 圆形弹幕半径伞票 |
| #30/#33/#34 | 卡住了（前一轮已贴） | — | 前一轮评论 |

这些票的共同缺口是**同一件事**：通过条件是一个**开放式合取**（「每种机制的权威语义」
「全部可见效果」「整体流畅」），而有限的原生运行只能覆盖子集。判「通过」等于我替票主划定
清单边界，即追加票面关闭条件以外的要求。

需要的是**一份闭合的机制清单**：把开放式合取收敛成有限、可枚举、每项可观测的清单（#14 是其
自然宿主），这些票才能逐项被判。在此之前全部保持 open，不重试、不自动恢复。

## 本轮已收 Tickets 计数

- **卡住了**：#4,5,6,7,8,9,10,11,12,13,14,15,23,25（14 张）+ #30,33,34,36,37（前一轮/本轮 5 张）
  + #122–#214（93 张）= **112 张**
- **退回修正**：#38（评论 2957）
- **通过**：#35（前一轮 closed）
- **待跑完**：#39,40,41,42,43（rescued 补丁合并中）、#44,45,46,47,48（实现中）、#18,19,21,22（有命令或实测记录，待逐张判）

---

## 追加：#18/#19/#21/#22 定状态

| 票号 | 状态 | 评论 | 依据（行号级） |
|---|---|---|---|
| #19 | **退回修正** | 3155 | 交付物 1（mod 侧 ESC 菜单上传入口）在 `src/` 不存在：`grep -rln "诊断日志\|DiagnosticLog" src/` 无输出；`EtgMultiplayerMenu.cs` 只有一行注释提到诊断；命中的三个 `multipart` 文件是模组自己的分片包编码（`EtgMultiplayerMimicBeamWire.cs:13`），不是 HTTP 上传。维护者侧已绿（评论 c286 `143 passed / 0 failed`，exit 0） |
| #21 | **退回修正** | 3156 | 验收条件 4「移除临时埋点」未做：`src/EtgMultiplayerRoomPresentation.cs` 仍 5 处 `occ-diag/DebugOcclusion/ETGM-DEBUG-BLACK`；`decompiled/Pixelator.cs:774/800` 仍带注入。验收条件 2「定位并修复钩子」无提交（`git log` 对两个文件只有基线提交）。票面自述「尚无 `[occ-diag]` 实测行」 |
| #22 | **退回修正** | 3157 | 离线正控真绿（24/0，exit 0，13 条拒绝路径仍拒），但票面三步只做两步：无**源绑定红例**；产品注释 `EtgMultiplayerPickupState.cs:139-143` 声称的第二项生产者（chest teleporter cached string）未坐实（评论 c541 指出失实）；tag5 在 RecoveryState/132 协议的**兼容方案**未给（票面硬性要求） |
| #18 | **退回修正**（同日自查纠正） | 3158 → **3161 撤回**，`state` 已恢复 open | 我先按「本票只记录可行性结论」判了通过并关闭，随即发现**票面自相冲突**：范围声明写「不含 mod 侧产品代码」，而验收条件 2/3 又要求 mod 侧行为（筛日志+压缩+上传+展示 ID；超 30MB 提示）。两读法互斥时不应关闭，故撤回。需要票主厘清 #18/#19 边界 |

### 一处自查纠正记录（诚实留痕）

#18 关闭是我的判断失误：我把范围声明读成了「mod 侧行为不在验收范围内」，但同一票面的
验收条件 2/3 明确要求 mod 侧行为。按 Goal 规则「只有整票验收满足才用关闭关键词」，
在有冲突时不应关闭。已在评论 3161 公开撤回并恢复 `state=open`。
**这不是能力问题，是票面范围自相冲突**，需要票主决定 #18/#19 的分工。

## 本轮累计

| 状态 | 票数 | 票号 |
|---|---|---|
| 卡住了 | 112 | #4,5,6,7,8,9,10,11,12,13,14,15,23,25,30,33,34,36,37 + #122–#214(93) |
| 退回修正 | 5 | #19,21,22,38(+#18 同日撤回) |
| 通过 | 0（本轮） | #35 系前一轮 |
| 待跑完 | 11 | #39,40,41,42,43（合并中）、#44,45,46,47,48（实现中）、#18（等边界厘清） |

---

## 清理状态（本轮）

**我的临时产物已清：** 删除 `docs/current/tmp-open-issues-1.json`、`docs/current/tmp-open-issues-a.json`、
`docs/current/tmp-38-check.json`（我自己创建的三个探查文件）。
`build/` 下的产物（`goal-20261017-triage/`、`goal-20261017-stickers/`、`goal-20261017-issue37-round4/`、
`goal-20261017-issue22/`）全部在 gitignore 的 `build/` 内，不进仓库。

**`local/` 清理：BLOCKED。**

- 当前 `local/` = **2.3 GB / 2994 项**。
- 尝试 `tools/prune_local.ps1` 的三种模式，全部被工具自身拒绝，未删除任何字节：
  - 无参数 → `PLAN 需要显式 -Before yyyy-MM-dd；没有默认删除截止日期。`（无默认删除，符合设计）
  - `-PrepareManifest build/...` → `EXECUTION_INPUT_SCOPE`
    （`tools/prune_local_execution.ps1:48` 只接受 `local/|tools/|docs/current/` 下的输入）
  - `-PrepareManifest local/goal-20261017-prune-manifest.json` → `INPUT_UNSAFE_OR_MISSING`
    （`tools/prune_local_admission.ps1:48`：该路径必须先存在一份**已审查**的清单文件）
- **根因**：schema 3 的删除路径要求一份 per-file 用途审查清单，其权威是 **Issue #20**，
  且需要 `reviewer` / `issue` / `reviewedAtUtc` 字段与精确计划哈希。那是**人工审查产物**，
  不是我能自己生成的东西——自己写一份就等于伪造审查。按 Goal「清不掉就记 BLOCKED 和残留」，据此记录。

**残留清单（`local/`，未删除）：**

- 既有 junction 残留（**前几轮遗留，非本轮产生**）：
  `local/prune-execution-admission-20261012-01`、`local/prune-execution-legacy-20261012-01`、
  `local/prune-execution-real-20261012-01`、`local/prune-execution-synthetic-20261011-204139468-0`、
  `local/prune-execution-synthetic-20261011-204435957-0`，以及
  `local/prune-20261017-033623-460/`（本轮无参数调用时工具自己写的 PLAN 回执）。
- 本轮**新产生的、必须保留的**：`local/issue4-20261017-030707149-935c59bd/`
  （#37 第 4 轮的冻结候选，`stage=compiled`、`retained.state=RETAINED`、
  DLL SHA256 `D2A05FC6…43A675`）——这是被测身份，按 Goal 不得删除。
- 其余约 2980 项是历轮遗留的 `local/issue4-*` 候选与 `agent-*` 探查目录，时间跨 2026-10-12 至 10-16。
  **我没有清理它们**：它们不属于本轮的产物，且工具要求人工审查授权才能删。

**结论**：本轮未删除 `local/` 任何字节；阻塞点是缺少 Issue #20 的人工审查清单，不是工具故障。
