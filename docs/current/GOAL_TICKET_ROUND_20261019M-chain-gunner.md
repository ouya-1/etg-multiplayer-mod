# #238 接续（弹幕性能主线）：GunNut_Chain 甩链锤卡顿

## 1. 本轮范围

- 关联票：#238（[弹幕性能] GunNut_Chain 甩链锤时客机稳定卡顿），总票 #23。
- 本轮只做**第一步**：核对票面“初步判断”是否成立，并把下一步要跑的小夹具定下来。
- 本轮没有启动游戏、没有原生跑测、没有改产品代码。记录仪子任务已在 00ba09b 收口，不再追加。

## 2. 票面判断与源码事实

票面“初步判断”写的是：*“冻结副本上仍在跑原生行为：该同步的运动没同步，不该在客机跑的弹丸在跑”*。

源码读下来，这两句都要修正：

### 2.1 冻结副本不可能跑原生 AI

`src/EtgMultiplayerMod.cs:2426-2461` 在复制体建好后逐个关掉**所有** `MonoBehaviour`
（只放行 `PlayParticleSystemDuringBossIntro` 与 `AdditionalBraveLight` 两个显式例外），
随后关掉所有 `Collider`。`BehaviorSpeculator` / `AIActor` 的行为组件因此处于 `enabled=false`。

⇒ 冻结的 `EtgmEnemy_33/34` **没有**在跑自己的甩链锤 AI；票面“不该在客机跑的弹丸在跑”的因果链不成立。

### 2.2 客机上那 24 条链锤球是**复制体弹丸**，不是本地生成

`src/EtgMultiplayerProjectiles.cs:1240-1300`：客机对主机弹丸的镜像走
`SpawnManager.SpawnProjectile(prefab.gameObject, spawnPosition, …, false)`（第四参数 `ignoresPools=false`，
见 `src/EtgMultiplayerProjectilePooling.cs:9-19` 的说明）。`Instantiate` 出来的名字带 `(Clone)`，
与票面日志里的 `chaingunner_ball_trail_projectile(Clone)001` 完全吻合。

⇒ 那是**预期的**主机权威弹丸在客机侧的镜像，不是客机的越权生成；
“客机仍在生成链锤球”这条证据本身仍然成立（24 条、6.7 秒周期），但它证明的是**同步流量**，
而不是本地 AI 越权。

## 3. 因此 6.7 秒三连要重新归因

票面证据仍有效：客机 >100 ms 帧与这些镜像弹丸同拍，形状是 450 + 250 + 250 ms 三连。
但现在候选原因从“本地 AI 越权”变为下面几种，**都还没有测**：

1. 主机每 6.7 秒集中发一批链锤球，客机在一次帧内创建 N 个弹丸镜像（创建预算
   `FrameWorkGovernor.TryConsumeCreate` 会把超出部分推迟，推迟是否造成下一次堆积未测）；
2. 镜像弹丸的物理/渲染在客机跑（关掉物理会让客机冻结，`ETGM_REPLICA_VISUAL_ONLY` 已实测更差）；
3. 与记录仪无关的其它周期性事件同拍（尚未排除）。

## 4. 下一步（票面验收第 4 条）

建一个**可独立选择、独立出结果**的小夹具：单个 `GunNut_Chain` 在固定场景连续甩链锤 N 次，
分别测两端帧耗时分布（p50/p95/p99/max）与 >100 ms 计数。

已知可复用的既有构件（都不需要新引擎能力）：

- 单敌生成与固定场景：`tests/projectile-instances/*.json` 的 `native_entry` 形态 + 对应
  `tests/RealPlay*Instance.cs` 驱动，入口 `tests/run_real_play_probe.ps1 -ProjectileInstance <id>`；
- 弹丸计数与逐帧表：`projectile-case-frames.tsv`（`frameMs`/`gc0`/`worldProjectiles`），
  注意该模式下 `frame-times.tsv` 不写数据行（第 16 节已记录）；
- 帧边界口径：记录仪每帧 `gc0`/`heapDelta` 已与 `wallMs` 同在帧首边界（本轮修复）。

要先确认的两件事（不需要跑游戏）：

1. `GunNut_Chain` 的甩链锤行为有没有可用的确定性触发入口（脚本名 / 状态机相位）；
2. 链锤球弹丸的 prefab 名与资源键，能不能被现有 `enemy-ring` 那类实例驱动直接生成。

## 5. 边界

- 本轮结论只是**源码事实**：复制体 AI 关闭、客机链锤球是镜像。它推翻了票面的因果解释，
  但没有推翻现象本身（客机 6.7 秒三连仍待解释）。
- 票 #238 保持 open；未改产品代码，未跑原生。
