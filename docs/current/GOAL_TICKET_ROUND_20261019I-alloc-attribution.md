# 2026-10-19I 客机每帧分配归因（夜间自主排查）与负结果

## 1. 目的与身份

- 目标：在五层数据（H）指出"客机额外分配在 postUpd/render、关弹丸仍在"之后，找到 render/preRender 段里
  **按弹丸数量增长的那部分分配**，并做成可交付的优化。
- 产品候选（本轮最后一个，仅测试开关默认关）：
  `40ED93A5…`（含 `ETGM_ALLOC_HOOKS`/`ETGM_ALLOC_INTERVAL`/`ETGM_REPLICA_VISUAL_ONLY` 三个默认关开关）。
- 夹具：menagerie 小夹具（`ETGM_HURT_MOVE=1`，`-ProjectileSeconds 60`，其它参数同上）；真实五层用
  `test_floor_progression_native.ps1 -Floors 5 -Seconds 180`。

## 2. 新增测量能力（默认关）

| 开关 | 作用 |
| --- | --- |
| `ETGM_ALLOC_HOOKS=1` | Harmony 包住 `Projectile.Update` 与 `tk2dSpriteAnimator.LateUpdate`，只在最外层采样 `GC.GetTotalMemory`，把分配记到这两个引擎方法上；`ALLOC-ATTR` 行追加 `hookProjKB/f`/`hookProjCalls/f`/`hookAnimKB/f`/`hookAnimCalls/f` |
| `ETGM_ALLOC_INTERVAL=<s>` | `ALLOC-ATTR` 窗口从 10 s 可缩到 0.5–60 s，短夹具也能拿到足够样本做回归 |
| `ETGM_REPLICA_VISUAL_ONLY=1` | 复制弹丸只保留精灵/渲染，关掉原生 `Projectile.Update` 与 `Rigidbody2D` 物理，位置由本模组按同一运动采样直接写 transform；回池前恢复 |

## 3. 归因结果：客机约 3 KB/弹丸/帧，落在 preRender 段

按 `ALLOC-ATTR` 窗口对 `hookProjCalls/f`（≈ 当帧弹丸数）做回归，斜率即"每颗弹丸每帧分配"（KB）：

| run | 变体 | 主机 render 斜率 | 客机 render 斜率 | 客机 preRender 斜率 | 客机 postUpd 斜率 |
| --- | --- | --- | --- | --- | --- |
| run82 | 基线（hooks 开） | −0.24 | **3.06** | 3.35 | 1.05 |
| run83 | `NO_RENDER=1`（关复制体 Renderer） | 0.30 | 4.47 | 4.60 | 2.36 |
| run84 | `NO_RIGIDBODY=1`（关物理） | −0.12 | 2.47 | 2.66 | 0.74 |

- 客机的分配随弹丸数线性增长，**主机没有**（斜率≈0）——这是复制弹丸特有的成本。
- `Projectile.Update`（每帧 300+ 次调用）和 `tk2dSpriteAnimator.LateUpdate` 的 `hookKB/f` 都≈0
  ⇒ 分配**不在**这两个方法里。
- 关 Renderer 后斜率没降（4.47），关 Rigidbody 后只降到 2.47（且两轮各只有 4–5 个窗口，差异在噪声量级）
  ⇒ 单关任何一个组件都解释不了这 ~3 KB/弹丸/帧。

## 4. 其他尝试（全部负结果）

| 尝试 | 结果 |
| --- | --- |
| `MONO_GC_PARAMS=incremental` | 对 GC 暂停无影响（客机 p50 106.5 vs 基线 102.1 ms，25–27 个 GC 帧）⇒ 该 Unity/Mono 构建不接受这个参数 |
| 四个组件全关（Renderer+Rigidbody+Animator+Projectile） | 客机在 9 s 心跳停（`FRAME_HEARTBEAT_STALLED`），该组合不可用 |
| `ETGM_REPLICA_VISUAL_ONLY=1` | 小夹具 `PASS real play`（弹幕可见、抖动轨迹检查通过）。同窗口 60 s 公平 A/B（run87 vs run88）：客机 p99 **70.88 vs 62.02（更差）**、avg 18.45 vs 18.39、over100 19 vs 18、GC 30 vs 28；render 桶 764→511、postUpd 318→277 ⇒ 分配桶降了，**帧指标没有变好**。此前"p99 80.19→70.88"是 30 s vs 60 s 窗口口径差异，不能引用。|
| 五层 hooks 跑测 | 两次客户端 ~10 s 心跳停（run85/86），与 hooks/interval 同时出现，原因未定位 |

## 5. 结论

1. 客机每颗复制弹丸每帧约 **3 KB** 的额外分配，线性、可重复；主机没有。已验证（两轮回归）。
2. 这部分分配**不在**弹丸的 `Update`、动画器、Renderer 或 Rigidbody 单独任何一个里；把它们分别关掉都拿不到
   完整收益，全关又会冻结客户端。已验证的部分只能说明"不在单组件里"。
3. `ETGM_REPLICA_VISUAL_ONLY`（自驱 transform + 关物理）能砍掉约 1/3 的 render 桶，但**同窗口公平 A/B 下帧指标更差**
   （客机 p99 70.88 vs 基线 62.02），且引入"弹丸不撞墙、本地不结算伤害"的语义差异 ⇒ **不作为默认**，只作为测量开关保留。
4. 要真正消掉这 3 KB/弹丸/帧，方向仍是 **减少每颗弹丸一个 GameObject/一套组件**（批量绘制，见 #244）；
   本轮没有实现批量绘制（风险与工期超出单轮夜间范围），先把它变成有数据支撑的设计输入。
5. 两个排除项可以写死：`incremental` GC 参数无效；关单个复制体组件无法改善客机分配。

## 6. 未验证 / 下一步

- 3 KB/弹丸/帧的具体分配者仍未定位（不在两个 hook 覆盖的方法里）。下一步可在 `LateUpdate→onPreRender` 之间
  加按类型计数的探针，或直接做批量绘制的原型并用同一回归口径验证斜率是否降到 ~0。
- 客户端 10 s 心跳停（run85/86）未定位，可能与 hooks 相关；下轮先不叠加 hooks 复跑确认。
- 五层回归（新候选 `40ED93A5…`，全部开关默认关）结果见第 7 节。

## 7. 五层回归（默认路径，新候选 `40ED93A5…`，三个开关全关）

- 第一次 `flowrun-20261019-1230`：floor1、floor2 均 `PROGRESSION-FLOOR passed=True`，floor2 出层走路超时
  （`Combat walk fallback exhausted`），未到 PASS。逐层：floor1 A p99 116.29 / B 120.31、floor2 A 20.11 / B 62.40；
  与 `0945`（旧候选）floor1 A 35.41 / B 89.71 不可直接比——两次生成的楼层布局不同（dungeon SHA 不同），窗口长度也不同。
- 该失败是夹具走路路径问题（同样的失败本轮已出现 3 次），**不是产品异常**：两端都正常进层、正常战斗、无异常日志。
- 第二次补跑 `flowrun-20261019-1310`：floor1–4 全部 `passed=True`，第 4 层出层路线再次超时
  （`Connector_SpookyCatacomb_002`，915.33 s），仍在第 5 层前失败。
- **结论：新候选的五层全通验证未取得**（夹具走路失败，已建 #245）。已确认失败在夹具走路，不在产品：两端进层/战斗/boss/离层都正常，
  逐层 `PROGRESSION-FLOOR passed=True`、无异常栈。新代码三个开关默认关，默认路径与 `5497AA69…` 行为相同，但"五层全通"这一条今晚仍未验证。
- 同批观测：`Connector_SpookyCatacomb_002` 在 `1010`、`1310` 两次都是第 4 层同一房间失败，已单独开 #245。

## 8. 证据

- run：`hurtmove-run82`（hooks 基线）、`-83`（NO_RENDER）、`-84`（NO_RIGIDBODY）、`-85`/`-86`（冻结）、
  `-87`（visual-only）、`build/flowrun-20261019-1230`（回归）。
- 脚本：`local/bullet_slope.py`（斜率回归）、`local/buckets_med.py`（桶中位数）、`local/marker_window.py`（窗口统计）、
  `local/gc_pause_stats.py`、`local/heap_peaks.py`。
