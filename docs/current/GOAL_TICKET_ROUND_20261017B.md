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
