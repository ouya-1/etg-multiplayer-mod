# 夹具噪声与副本 A/B 开关状态（2026-10-19）

## 1. 结论先行

**同一份代码、同一夹具参数、同一 head 的两次跑测，客机 p95 可以差 2.8 倍。**
因此任何"改前 / 改后"的客机帧耗时对比，**n=1 都不成立**；这条约束适用于本 Goal 的全部验收项。

## 2. 噪声实测（客机，`FRAME-STATS tag=B` 最后一个 4096 帧窗口）

夹具全部为 `-ProductPath ./build/EtgMultiplayerMod.dll -Floors 2 -Seconds 240`；
除 run15 外都是 2 层 240 秒。

| run 目录 | frames | avgMs | p95Ms | maxMs | 该轮候选 | 说明 |
| --- | --- | --- | --- | --- | --- | --- |
| bossawake-run9-20261019-0350 | 13068 | 25.89 | **85.21** | 727.77 | `5CB64F0B…` | boss 修复 |
| allocattr-run11-20261019-0430 | 13259 | 23.09 | 68.49 | 552.49 | `79ACF16A…` | ALLOC-ATTR |
| aboff-run12-20261019-0500 | 16070 | 18.22 | **30.28** | 466.54 | `A8069A7C…` | 开关关（基线） |
| abon-run13-20261019-0515 | 11923 | 21.17 | 76.23 | 237.34 | `A8069A7C…` | 开关**未生效** |
| abon2-run14-20261019-0540 | 12072 | 24.99 | 83.92 | 529.80 | `AD5EA9AA…` | 开关**未生效** |

p95 跨度 30.28 → 85.21（2.8×）、avg 跨度 18.22 → 25.89（1.42×）、总帧数 11923 → 16070。
注意 run12 与 run13 是**同一候选** `A8069A7C`、同一参数的两次跑测。

⇒ 含义：本项目此前"某次跑测 p95 从 X 降到 Y ⇒ 修好了"这类单轮结论都不可信，必须在同一候选上
取 N 次重复后比较中位数。N 取多少：以 p95 极差 2.8× 估，至少要 5 次；本轮没有做。

## 3. 副本 A/B 开关（`ETGM_REPLICA_STRICT_OFF`）

背景：ALLOC-ATTR 实测插件 Update 只占客机总分配 0.1%~5%（见 [alloc-attr-20261019.md](alloc-attr-20261019.md)），
要找的 95% 在插件 Update 之外。副本上唯一还活着的原生组件是
`PlayParticleSystemDuringBossIntro` 与 `AdditionalBraveLight`（`EtgMultiplayerMod.cs` 副本组件循环里的两个例外），
它们是客户端比主机多出来的、不受本插件 Update 计时的负载。

开关行为：`ETGM_REPLICA_STRICT_OFF=1` 时连这两个例外也一起 `enabled=false`。默认关。

验证状态：
- ✅ **环境变量通道已验证**：run15（`abon3-run15-20261019-0600`，候选 `31B12E3C…`）两端 `player.log` 都有
  `diag env ETGM_REPLICA_STRICT_OFF=1`。
- ❌ **开关效果未验证**：run15 参数是 `-Floors 1 -Seconds 150`，客机只跑了 1323 帧、`replica spawn` 0 条，
  根本没有副本被创建，所以 `replica strict-off applied` 一次都没打印。
- ❌ run13 / run14 的 `replica strict-off applied` 也从未出现——那两轮的日志行被我放在组件循环**之前**，
  计数器当时还是 0（已在 `AD5EA9AA` 之后修正到循环之后），所以那两轮**不是**有效的处理组。

⇒ 所以：**"关掉这两个组件能不能降低分配/耗时"这个问题仍然没有答案**；而且即使跑一对 A/B，
按 §2 的噪声，也必须重复 5 次才有判读力。

## 4. 顺带确认的一条负面事实

`-Floors 1 -Seconds 150` 的短跑（run15）客机 avg 12.51ms / p95 17.34ms / 1323 帧：
**短跑进不了战斗**，不能拿它替代 2 层 240 秒的基线，也不能用它证明"没有卡顿"。

## 5. 未验证 / 未做

- 严格关闭副本那两个组件后的分配与帧耗时（需要 ≥5 次重复，且要先让开关在有副本的跑测里打印一次）。
- 为什么同一候选两次跑测 p95 差 2.8×——**成因未查**（可能是 RNG、走位、遭遇的房间不同）。
- 图省事只跑了 run15 一轮来验证环境变量；开关在有副本场景下的实际生效仍属未验证。
## 6. 追加（2026-10-19 晚）：`ETGM_REPLICA_STRICT_OFF` 三次尝试全部失败，停用

- run13 / run14：日志行放在组件循环**之前**，计数器恒 0 ⇒ 不是有效处理组。
- 修正日志位置后重建 `AD5EA9AA…` / `CBCC631D…`，run15 用 `-Floors 1 -Seconds 150` 只跑 1323 帧、`replica spawn` 0 条 ⇒ 无副本。
- run19（`build/strictoff-run19-20261019-0815`，`-Floors 2 -Seconds 240`，env=1）：`native PASS`，但
  `replica strict-off applied` **仍然一条都没有**——而同一候选 run15 已证明 `diag env ETGM_REPLICA_STRICT_OFF=1` 两端都到。
  说明副本创建走的不止这一条代码路径（`src/EtgMultiplayerMod.cs` 里还有第二处 `Collider[] cols = go.GetComponentsInChildren…`），
  本开关只挂在第一处。

⇒ 结论：**这个开关不可依赖，停止使用**。要判定"客户端多出来的副本对象是不是分配源头"，需要重新设计开关（挂在所有副本创建路径上），
  或者换用 `tests/run_four_player.ps1` 的确定性场景（当前被部署闸门挡住，见 §7）。

## 7. 确定性场景夹具当前不可用（本轮实测）

`tests/run_four_player.ps1` 有 `-Scenario gorgun-arena`（真实 boss 房里的非 Gull boss）与
`-Scenario stutter -StutterSeconds/-StutterEnemies`（确定性卡顿档），正是本 Goal 缺的两项能力。但它第 133-136 行要求
全局部署的 `BepInEx/plugins/EtgMultiplayerMod.dll` 与 `build/EtgMultiplayerMod.dll` **哈希相等**，而
`& ./build_and_run.ps1 -DeployOnly` 被 `tests/ProbeRunRules.ps1:8` 拒绝：

```
NATIVE_STORAGE_ISOLATION_UNVERIFIED: native Analytics still uses the formal persistent directory;
gameplay and startup probes remain blocked.
```

⇒ 目前唯一能跑的实机入口是 `test_floor_progression_native.ps1`（它走 `ProbeAuthorizedLive.ps1`）。
要让确定性场景可用，必须先解掉部署闸门；在此之前，非 Gull boss 覆盖与可复现的卡顿 A/B **都做不了**。