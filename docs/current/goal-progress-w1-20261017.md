# Goal 逐票收口进度（每 5 张一记）

本轮从 `batch-int` tip `7fcb89e` 起收口 W1（紫色枪巫家族 #53/#54/#55/#56）。产品 `src/` 全程未改，改动只在 `tests/`（驱动 + wrapper + 夹具记录）与 `docs/`。

**本轮（W1 家族至今）判定：通过 4 —— #53 #54（紫枪巫 Knight / Mage）、#75 #76（Boss Door Mimic Puke1 两族）；退回 2 —— #55（缺碰墙夹具）、#56（缺瞬移隐藏窗口与 VFX 观测）。Gitea 全仓 closed = 17 张，其中本轮新增 #75 #76（合计 #75 #76 两条回执已贴、标签换为「原生与四端 + 证据与范围」）。**

## 已收口

### #50 ShotgrubManAttack1 / GrossBullet：延迟 5 发散射与死亡分裂 — **通过（closed）**

| 项 | 值 |
|---|---|
| 结论 | 通过。Motion 与 Performance 在**同一被测身份**各自 exit 0，A/B 两端四组结论全真，失败检查 0，`uncoveredCount=0`、`unobservedItems=0`、`remoteIdCapDropped=0` |
| 被测身份 | 候选 `96f203ba4b16b0a76defa414be8155390b8a8584`（`etgm-w1-50-51`，分支 `w1-50-51-obs`）；产品源码 `4d05422341476a75d0aeb92b2f36847719315422`，DLL SHA256 `73828BD785B9DEA8290179C505A4B8BF80760067C208C0D14E4A2FEC545FAC30`（3900416 B，`-ProductPath` 指 `etgm-w1-53-obs\local\issue4-20261017-161432310-2593b05b\EtgMultiplayerMod.dll`） |
| 用例 ID | `shotgrub-gross-split` |
| 命令（原文） | `pwsh -NoProfile -File tests	est_shotgrub_gross_split_native.ps1 -ProductPath <上述 DLL> -Out …\etgm-w1-50-51uild
ative50-motion-96f203b -Measurement Motion -Groups 1 -Seconds 30`；Performance 同形 `…
ative50-perf-96f203b -Measurement Performance -Groups 3 -Seconds 30` |
| 证据指针 | `etgm-w1-50-51/build/native50-motion-96f203b/`、`…/native50-perf-96f203b/`；回执 `docs/current/w7-30/receipts/r50.md`；Gitea comment id 4624 |
| 样本与帧耗时 | Motion 30 s / Groups 1（A 5 父 + 30 子；B 收 33、采样 2669）；Performance 30 s / Groups 3（B 收 96）。帧耗时 A p50 16.57 / p95 19.97 / p99 22.05 / max 94.96 ms；B p50 16.56 / p95 19.14 / p99 24.20 / max 345.08 ms；`frameDrops=0`、`framesOver100` A=0 B=1、`nonFiniteMeasurements=0` |
| 未覆盖项 | 无。B 端末帧尖峰 345 ms 与 A 端 94.96 ms 未归因（与 #53 同形），记为观察现象 |
| 顺带修掉 | id 上限 64 → 4096（35 id/volley × `-Groups` 上限 64 = 2240），截断经独立的 `shotgrubRemoteIdCapDroppedIds` 接入 `peersSync` 判定；两轮 `remoteIdCapDropped=0` |


### #75 Boss Door Mimic / Puke1 / PulseBullet 径向呼吸环 — **通过（closed）**

| 项 | 值 |
|---|---|
| 结论 | 通过。Motion 与 Performance 在**同一被测身份**各自 exit 0，A/B 两端四组结论全真、失败检查 0、`unobservedItems=0` |
| 被测身份 | 候选 `56bd89df49341cf5b54891c8926ef80fb724ee02`（`etgm-w1-75-76` 分支 `w1-75-76-run`）；产品源码 `4d05422`，DLL SHA256 `73828BD785B9DEA8290179C505A4B8BF80760067C208C0D14E4A2FEC545FAC30` |
| 其余身份 | 用例记录 `B372D603…EC1F1`，wrapper `2A829CC36927…`，runner `C8BFEC4FF32C…`，清单摘要 `0E17258E…`（304 源） |
| 证据指针 | Motion `etgm-w1-75-76/build/native75-motion-190700`；Performance `…/build/native75-perf-184800`；Gitea comment（本票唯一一条） |
| 已核 | 64 枚 pulse = 两环各 32、根 tick `[0,40]`；两环 11.25° 等分且第二环整环错开 5.625°；`m_initialOffest = 2*index/32` 逐弹相位；呼吸 16037/16067 样本 0 越界、横向漂移 0；渐入（前 60 tick 幅值不超上界、首个样本恰为 0、锚定对防错一拍）；`64 of 64` 原生结束 |
| 被测对象 | A 侧 3 轮共 192 pulse + 210 snake；B 收 402、采样 79173、`remoteIdsDropped=0`、峰值同场 134 |
| 未覆盖项 | 仅「600 tick 夹取分支未走到」（最长飞行 348/353/361 tick），只作上界断言 —— 场景边界，非缺项 |
| 顺带修掉 | 驱动自身 `BossDoorMimicRemoteMaximumIds = 256` 静默截断：界值改为 17280（135/轮 × `-Groups` 64 = 8640，2× 余量）并把截断接入 `peersSync` 判定 |

### #76 Boss Door Mimic / Puke1 / SnakeBullet 错峰蛇形列 — **通过（closed）**

| 项 | 值 |
|---|---|
| 结论 | 通过。与 #75 共用同一身份，Motion 与 Performance 各自 exit 0，A/B 两端 `uncoveredCount=0`、失败检查 0 |
| 被测身份 | 同 #75：`56bd89d` / DLL `73828BD7…FAC30`；用例记录 `D66D24AB…45E3E` |
| 证据指针 | Motion `etgm-w1-75-76/build/native76-motion-185500`；Performance `…/build/native76-perf-190200` |
| 已核 | 70 蛇节 / 14 列、每列 5 节且逐节 +3 tick、同列同 tick 同向同速；首发 8 列 + 40 tick 后 6 列（列间 10 tick，`[0,40,50,60,70,80,90]`）；shouldHome 10 节 / 不追踪 60 节两分支都有原生样本；转向只落在原版 `i∈(20,60)` 窗口内、每 tick ≤6°、390/390 对全中；预测点发射时固定（飞行中从未改目标）；`Wait(m_delay)` 后下一 tick 才动（70/70）；摆动曲线 10877 样本 0 越界 |
| 被测对象 | A 侧 4 轮共 256 pulse + 280 snake；B 收 536、采样 110642、`remoteIdsDropped=0`、峰值同场 134 |
| 未覆盖项 | 无（两端 `uncoveredCount=0`、`unobservedItems=0`） |

### #53 紫色枪巫 KnightBullet — **通过（closed）**

| 项 | 值 |
|---|---|
| 结论 | 通过。Motion 与 Performance 两种测量在**同一被测身份**各自 exit 0，四组结论全真，`unobserved`/`uncovered` 均 0 |
| 被测身份 | 候选 `ea55fab5a00a46ad36456a5114783d31bbad2631`（分支 `w1-53-obs`，已推 origin） |
| 产品身份 | DLL SHA256 `D8DC4BF6DFB9EE09B4376937C32A7535CF2084C0882287E20B73483968342D9A`，源码 `7fcb89e11274a0a15f0edd3fc190f014728b4657`（跑前跑后一致） |
| 其余身份 | 夹具记录 `E597E821…4EC5`、wrapper `A05ED7D1…429B`、runner `7E399D7B…FB88`、驱动 blob `d52ec7aa…f64a` |
| 命令（原文） | `pwsh -NoProfile -File tests\test_purple_wizard_knight_native.ps1 -ProductPath …\EtgMultiplayerMod.dll -Out …\build\w1-53-obs-20261017-6 -Measurement Motion -Groups 1 -Seconds 30`；Performance 同形，`…-5`、`-Measurement Performance -Groups 2` |
| 证据指针 | 回执 `docs/current/issue53-knight-receipt-20261017.md`；缺口核对 `docs/current/issue53-observation-gap-20261017.md`；原始产物 `build/w1-53-obs-20261017-6/native/{A,B}/`（Motion）、`…-5/`（Performance）；Gitea comment id 4529 |
| 开火期画面 | A `purple-wizard-fire-A-round00-01.png`(393061B)/`round01-02.png`(396328B)；B `tail-01.png`(389691B)/`tail-02.png`(400441B)（Motion）；Performance 另有 4 张。均已逐张查看：全房间取景、枪巫与弹丸实心可见 |
| 未覆盖项 | ①**逐 ID 跨端「轨迹逐点相等」未做**（本轮做的是出生/可见/伤害/结束 + 各端各自对原版脚本规则的校验）。②`-CameraView room` 在实例票上仅此一票；整房夹具约 1.44×/1.77× 视口，四边各切掉一些，**不是**「整个房间装进屏幕」。③逐 tick `motion` 落盘上界 400 行。④`Groups=2` 未对 3-4 人规模做压力结论。⑤末端最大帧尖峰（Motion A 326ms / B 318ms、Perf B 322ms）未归因 |
| 修掉的本轮失败 | 夹具自身：`Bullet.DoTick` 后置钩子此前只在 Motion 安装，而它是 `RefreshPurpleWizardId` 唯一逐 tick 调用点；Performance 只在终止时读一次 id，产品此时可能已把该弹移出 `hostProjectileIds`，回读落空发布 0。修法 8 增 4 删，不动容差与判定。**注意 `0` 非 knight 专属**（同轮 mage/bard 亦 0） |
| 静态复核 | `verify-perffix`（Opus，只读）对实质各项确认；身份/整树范围一项原标 `unverifiable`，已由独立 checker 回执补齐（HEAD/父提交/blob/唯一改动文件/`src/` diff 空/8-4/CRLF=0 十项相符） |

### #56 紫色枪巫 RogueBullet / 原生瞬移 — **退回修正（open）**

| 项 | 值 |
|---|---|
| 结论 | 退回。驱动测的部分全绿，但票面点名的两项**一项都没采到** |
| 被测身份 | `4d05422`，产品 DLL `73828BD785B9DEA8290179C505A4B8BF80760067C208C0D14E4A2FEC545FAC30`（`local/issue4-20261017-161432310-2593b05b/`），`head` 与 `productSha256` 一致 |
| 证据指针 | Motion `build/native56-motion4-161456`（A/B `uncoveredCount=0`、`unobservedCount=0`）、Performance `build/native56-perf3-162116`（A/B 同样归零）；缺口说明 `docs/current/issue56-gap-20261017.md` |
| 已核 | 瞬移本身：t133→t134 位移 8.4073（普通 tick 步长 0.1167），朝向由 22.06° 重置到 3.03°；寿命 `endTick 213 ≤ lastTeleportTick 133 + 80 + 2` 且结局是脚本 `Vanish` 的 `DieInAir`；前 60 tick 关闭 / 第 61 tick 启用 |
| **未核（退回理由）** | ①**隐藏窗口**：`teleportPauseTime > 0` 时原版会同时关掉 `renderer/projectile/rigidbody/bulletScript` 四个开关，驱动既没读这个字段也没采这四个开关。②**VFX**：`DoTeleport` 在跳变前后各调一次 `teleportVfx.SpawnAtPosition`，驱动完全没挂这个观测 |
| 补法 | 同仓 `tests/RealPlayTachyonInstance.cs:387/489/506` 已有可照搬的 `VFXPool.SpawnAtPosition` 观测实现（按 pool 实例归属、0.75 距离容差）；隐藏窗口只需读 `teleportPauseTime` 并逐 tick 采四个开关 |
| 边界 | 缺样本不算通过；本轮未减弹、未隐藏特效、未改伤害/碰撞 |

## 进行中 / 待办

- **#56**：已派编辑器补「隐藏窗口 + VFX」两项观测（驱动在 `4d05422` 基础上改），补齐后重跑 Motion→Performance
- **#55**：至少需要一个能控制发射者/玩家位置的夹具，才能让 bard 弹真实碰墙
- **#50**：Motion 通过，待落 Shotgrub id-cap 修复后跑 Performance
- **#51**：**已两次失败**（`843d39a` 自造命中要求；`83dadf9` SmoothStep 丢 `from` 项）。第三次仍不通过 → 停手改贴「卡住了」
- **#61/#62/#63**：`2e675b2` id-cap 修复已提交，待重跑 Motion/Performance
- **#64/#65**：几何取点修复（`w6-geom-fix`）待落，之后重跑
- **#66/#67**：`6137aa9` 已提交，原生未跑
- W7 13 张单票：四个 builder 在 `etgm-w7-a..f` 并发写（只写不跑），基底 `8301a7a`

## 本轮踩到的工程坑（防重复）

- **驱动 agent 写到活的原生跑测目录**：一个 wf-editor 把文件写进了 `etgm-w1-53-obs`（不是它自己的 worktree），
  导致并发的那轮 Performance 编译失败（`CS0102 ShotgrubRound` 重复定义）。已把它的产物搬回 worktree、把该
  目录 `git checkout` 回 HEAD，并确认 Motion 那轮 `native/inputs/` 下三个关键文件与 `4d05422` 逐字节相同，
  所以那轮证据有效。**教训**：给编辑 agent 的 brief 必须明写「只准改自己 worktree，别碰 etgm-w1-53-obs」。
- **Gitea 仓库名**：是 `admin/etg-multiplayer-mod`（etg），写成 etgm 时整条 `repos/...` 路由 404，但
  `/user/repos` 和 `repositories/3` 仍正常——别据此以为仓库没了。
- **凭据弹窗**：自己调 `git credential fill` 不带 `GIT_TERMINAL_PROMPT=0` / `GCM_INTERACTIVE=never` 会弹
  Git Credential Manager。凭据已换成账号密码（Basic 认证），`tools/gitea_api.py` 是新的直连客户端。

### #54 紫色枪巫 MageBullet / mage_fireball — **通过（closed）**

| 项 | 值 |
|---|---|
| 结论 | 通过。两轮原生（Motion / Performance）同一被测身份各自 exit 0，A/B 两端 `uncoveredCount=0`、`unobservedCount=0`，四组结论全真 |
| 被测身份 | 候选 `a976548`（分支 `w1-53-obs`） |
| 产品身份 | DLL SHA256 `353520F5…`（`local/` 下 RetainCandidate 产物，与 `result.json` 清单一致） |
| 证据指针 | Motion `build/native54-motion-155358`、Performance `build/native54-perf-155543`；回执 `docs/current/issue54-observation-rework-20261017.md`；Gitea comment id 4550（5571 字符，逐字节核对一致） |
| 标签 | 收口后经 PUT 端点替换为 `原生与四端` + `证据与范围` |
| 关键口径 | 客户端 replica 表里 knight/mage/rogue 同类共存，因此客机**只能**报 `branch=unattributed`，分支绑定只能由 wrapper 的跨端 `mageIds` id 连接来定；把客机自己猜分支写进证据是错的 |
| 未覆盖项 | 逐 tick 轨迹只落盘上界 400 行；`Groups=2` 未覆盖 3-4 人规模 |

### #55 紫色枪巫 BardBullet — **退回修正（open）**

| 项 | 值 |
|---|---|
| 结论 | 退回。不是产品缺陷，是**样本没打到**：票面要求「让其按真实配置碰一次墙」，而冻结的 40×30 空竞技场里 bard 弹从未碰墙 |
| 被测身份 | 同 #54 的 `a976548` / DLL `353520F5…` |
| 原始数据 | 轨迹 x 26.51..32.62、y 40.47..52.44；`bounces=0`；结局 `DieInAir`（由 `HasLostTarget()` 触发 `Vanish()`） |
| 缺什么 | 夹具能力：能控制发射者/玩家位置，把 bard 弹真正打到墙上。这是夹具缺口，不是产品缺口 |
| 票面处理 | 保持 open，标签 `部分覆盖`，comment id 4555 |
| 驱动行为 | 已确认修对了：现在把未观测到的 ramp 报成 `uncovered` 而不是静默通过 |

## 环境与清理

- `build/` 被 `.gitignore:35` 忽略，运行产物不污染候选；`local/` 只经 `tools/prune_local.ps1`。
- 跑测跑前跑后 `EtG` 进程数均为 0；`process-finalization.json` `failures: []`、两端 `disposed: true`、`auditsReadOnly: true`；存档全量备份 16089684 B。
- 同步：`tools/sync_gitea.ps1 -Check` PASS（2356 files / 77599470 blob bytes）；`-PushOnly` 已把 `fb1cbb6` 推到 origin/main；候选分支 `w1-53-obs` 另行推送，`ea55fab` 可从 origin 取回。

### 本轮清理记账

- `build/`：删除 16 个被取代的轮次目录（4 个 #56 早期 Motion/Perf、12 个 opt9/opt10/opt11 离线目录），
  `415M -> 248M`。保留的是五份**证据本体**：`native54-motion-155358`、`native54-perf-155543`、
  `native55-motion-160055`、`native56-motion4-161456`、`native56-perf3-162116`。
- `local/`：**BLOCKED**。`tools/prune_local.ps1` 默认只出 `PLAN_ONLY`，`-ApplyPlan` 需要 schema 3
  逐文件用途审查 + 精确计划哈希 + `-ConfirmQuiescent`；`-Before 2026-10-18` 的盘点结果是
  `count 0 / reviewCount 0`，即 395 个文件全部因「不属于本入口盘点扩展名」被保留，**没有任何删除授权**。
  残留：5 个被取代的 `local/issue4-*` 候选（各 4.2M，`EtgMultiplayerMod.dll` + `result.json`），
  保留 `issue4-20261017-161432310-2593b05b`（#56 的被测身份）。这是工具约束下的已知残留，不是漏清。
- 同步：`docs(#56)` 提交 `b49647c`，4 个 outgoing commit 已检查。
