# #1159 274 正反物质湮灭来源

2026-11-19。基线 `7d132589`，源码 compat322 / 0.322.0 / wire255。本票只补客机本地 274 强蓄力湮灭的玩家来源，进入既有宿主裁决；不改原生伤害、半径、`Explode` 参数或其它爆炸入口。

## 实现边界

- `MatterAntimatterProjectileModifier.OnPreCollision` 在原生 `DieInAir` 前由产品前缀捕获 `base.projectile` 的本地玩家来源，随后两处 `Exploder.Explode` 调用沿用该入口捕获，不再从已清空的 `Owner` 读取。
- 捕获条件仍是现有 player 爆炸契约：客户端、会话已开始、Owner 为主机本端 `PrimaryPlayer`；不新增协议、队列或玩家字段。
- 原生 `antimatterExplosion`、两弹消隐、`ForceBlank` 和 `Exploder` 调用顺序保持；爆炸伤害继续走既有 `#EXPLOSION` / flag 4 的 inline/deferred 宿主裁决。

## 离线结果

- `PLAYER_EXPLOSION` 当前版 24/24 通过（新增 `matter-antimatter-source` 正控与 `matter-antimatter-nonlocal-control` 负控）；固定基线 `2fe41037` 精确命中 16 个既有/新增失败，无 error。
- 新正控覆盖反物质/正物质两侧、`DieInAir` 后的参数保留、flag 4 与 12 点爆炸伤害；非本地 Owner 与 null Owner 不发请求。
- 完整产品编译：532 源、63 PNG、18 引用、0 错误、102 警告。
- 夹具使用真实 `Exploder`、产品 source transpiler、实际 `BeforeEnemyDamage`/`QueueEnemyHit` 与 ACK 路径；Unity 对象、调度、HealthHaver 本体和真实传输仍是模型/桩边界。

## 未验

2026-11-20复核：原修复直接入main但未配PR，本轮补实际回归及明确PR关联。当前24个case全部通过、0 error；固定基线仍精确16个预期失败、8控制通过、0 error。`matter-antimatter-source`内扩为两种来源侧×即时/延迟四种配置，选择反物质50伤害并经宿主即时/延迟裁决、ACK及重复投递，客机不自行扣血。证据见[当前](evidence-open-review-20261120/1159-current.json)、[基线负控](evidence-open-review-20261120/1159-baseline.json)。本轮保3/3（+0），不改写上面的旧12伤害结果。

真实 Unity/Steam/局域网客机 274 强蓄力湮灭、像素/VFX、正常难度和全流程未跑；未部署、未改正式插件。离线正控与基线负控不等于实机通过。

## 清理

本轮 34 个 `%TEMP%\etgm-px-1159-*` / `etgm-1159-build-*` / `etgm-issues-1159-*` 目录和 `build\sync-*` 目录的删除被策略拒绝，保留为 `BLOCKED`；未换 shell、未递归绕过。当前无残留 `EtG` 进程，正式插件与用户遗留未跟踪文件未动。
