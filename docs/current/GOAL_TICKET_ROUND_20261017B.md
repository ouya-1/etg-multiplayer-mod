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
