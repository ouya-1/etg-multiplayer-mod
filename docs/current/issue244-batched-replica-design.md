# #244 设计输入：把复制弹丸从"每颗一个 GameObject"改成批量绘制

## 1. 为什么必须做（数据）

- 关掉客机全部复制弹丸（`ETGM_REPLICA_OFF=1`）：毛分配 −24%（小夹具 84.40→63.93 MB/s）、
  五层实机客机稳态 render 桶 592→140 KB/f、p99 降约 40%。
- 每颗复制弹丸每帧给客机带来约 **3 KB 额外分配**（回归斜率，`GOAL_TICKET_ROUND_20261019I`），主机对应斜率 ≈ 0。
- 这 3 KB 不在 `Projectile.Update`、不在 `tk2dSpriteAnimator.LateUpdate`、不在 Renderer、不在 Rigidbody 单独任一项里
  （分别关闭都不降，四个全关会冻结客户端）——它随"对象存在"而存在。
- 因此：**只批量绘制、仍保留每颗一个 GameObject 不够**；必须把弹丸的"表示"从 GameObject 变成数据。
  这是 #244 的核心结论，也是本轮否决"纯视觉复制体"方案的原因。

## 2. 目标形态

客机侧维护一份`ReplicaBullet`数组（位置、速度、角度、精灵 id、存活期、id），每帧：
1. 网络状态更新只写数组（零 GameObject、零字典分配）；
2. 用采样位置推进数组位置（与现在 `motion.TrySample` 相同的目标点）；
3. 一次性构建四边形网格（每个弹丸 4 顶点），UV 取自 `tk2dSpriteCollectionData` 的精灵定义；
4. 用 `Graphics.DrawMesh`（或按材质分组的少量 DrawMesh）绘制，层级/排序与现有弹丸一致。

保留：每颗弹丸可见、位置与角度按同一采样、动画帧按精灵 id 切换。
去掉：每颗弹丸的 GameObject、Projectile 组件、Rigidbody2D、Collider、tk2d 动画器。

## 3. 已知风险与对策

| 风险 | 对策 |
| --- | --- |
| 精灵图集/材质分组多，DrawMesh 次数上升 | 按 `tk2dSpriteCollectionData` 分组，每组一次 DrawMesh；组数在夹具里统计 |
| 动画弹丸的帧切换 | 每帧按 `spriteId` 从 collection 取当前帧 UV；开头先只支持静态帧，动画弹丸回退到旧路径 |
| 排序/遮挡与原生弹丸不一致 | 用同一 sorting layer/order；截图对比（夹具已有 1 Hz 截图与 grub 轨迹检查） |
| 现有逻辑以 `Projectile` 对象为键（字典、事件、反射身份） | 需要把 `remoteProjectiles` 改成以线上 id 为键，`Projectile` 相关路径只在"旧路径"开关下保留 |
| 会切换层的弹幕（如 MineFlayer 雷落地变小怪） | 该家族继续走旧路径，按弹种开关 |

## 4. 验收

1. 小夹具回归斜率：客机 `hookProjCalls/f` 对 render 桶的斜率从 ~3 KB 降到 < 0.5 KB（用 `ETGM_ALLOC_HOOKS` 同口径）。
2. 同窗口 p99/GC：批量路径 vs 旧路径（开关切换），客机 p99 下降 ≥20%，GC 次数不增。
3. 轨迹/可见性：grub 轨迹检查通过、截图无缺失；`shotgrub-remote-series.tsv` 的 onScreen 比例与旧路径一致。
4. 五层全通：依赖 #245 修好夹具走路；批量路径需跑出 `PROGRESSION PASS floors=5`。

## 5. 分阶段

1. 只读数据面：把位置/精灵状态搬进数组，仍用旧 GameObject 渲染（验证数据一致性）。
2. 接批量绘制、隐藏旧 GameObject 的 Renderer（验证视觉一致）。
3. 删掉每颗弹丸的 GameObject 与其组件（拿到分配收益）。
4. 动画弹丸与特殊家族逐步迁移，保留旧路径开关兜底。

每一阶段都要留小夹具截图与斜率数据，不能只看编译通过。
