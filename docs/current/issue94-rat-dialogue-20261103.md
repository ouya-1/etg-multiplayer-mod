# #94 Resourceful Rat：dialogue 用例原生窗 PASS（2026-11-03）

关联 [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) 子项 #94。

候选 `local/issue4-20261103-070000058-01c8b9f5/`（`stage=compiled`、`retained=RETAINED`）。
窗口 `build/goal-20261103-i94rat`，`-Cases dialogue -Seconds 180 -Observation Motion`。
入口 `tests/test_boss_presentation_rat_native.ps1`（是六个 ready lane 里唯一支持 `-Cases` 单用例的）。

## 读数

```json
{"verdict":"PASS","failures":[],"cases":{"dialogue":"PASS","burrow":"SKIPPED","mech-transition":"SKIPPED"}}
```

runner 退出码 0，两端进程正常收尾。分析器另外列出 10 条 UNCOVERED，按类型分：

| 类型 | 条目 | 归属 |
|---|---|---|
| 原生无此调用 | `rat-dialogue-mouth-animation` — 原版对白协议没有嘴巴/口型动画调用（`ResourcefulRatIntroDoer.cs:96-106`、`SpecificIntroDoer.cs:29-31`） | 本来不可观察 |
| 夹具边界 | `rat-intro-writes-gamestats-flags`（`SelectIntroString` 写 GameStatsManager 标记，影响 runtime save） | 夹具不写产品统计 |
| 产品缺口 | `rat-client-intro-root-sprite` — 客机入场根精灵本体未单独观测 | #317 E7 之后只剩 bit0+bit3 |
| 产品缺口 | `rat-intro-dialogue` — 0x70 只发 Boss 状态，不承载 TextBox | 客机对白框恒 0（正控 max=1 证明探针可用） |
| 产品缺口 | `rat-burrow-death-show` — 主机按 `IsDead` 移出 alive 表 | 需要新的死亡演出通道 |
| 夹具边界 | `grate-animation-not-authored`、`staged-same-room`、`pitfall-physics` | arena 是空房，没有原作者资源 |

## 为什么只跑了一个用例

`-Cases` 支持三个：`dialogue` / `burrow` / `mech-transition`。本轮只跑了第一个，
另外两个是 `SKIPPED`，票面的矩阵覆盖远不止这些。

## 票面：不勾

#94 的 N1–N5 矩阵里绝大多数格是 `U`（未观察）或只到 `C`（通道层）。
本轮一个用例的 PASS 只对应 N1 的「对白框/继续输入」一小块，
不足以推进整票「本票 focus 层没有候选接线缺口」这个关闭条件。

同时这三条 UNCOVERED 是**产品缺口**，不是夹具问题：

- `rat-intro-dialogue`：0x70 协议不承载 TextBox，客机对白框永远是 0；
- `rat-burrow-death-show`：主机在 `IsDead` 时把尸体移出 `alive`，钻地演出没有通道；
- `rat-client-intro-root-sprite`：客机入场根精灵没有单独观测。

## 边界

- 同机双端、正常难度；Steam/异地四端由 #15 追踪。
- `Motion` 轴，没有跑 `Performance`；性能结论不由此窗得出。
- 截图/像素未做验收；PASS 来自分析器对回执的判定。


## 补跑 burrow + mech-transition（同轮第二窗）

窗口 `build/goal-20261103-i94rat2`，`-Cases burrow,mech-transition -Seconds 200 -Observation Motion`。

```json
{"verdict":"FAIL_NATIVE",
 "cases":{"dialogue":"SKIPPED","burrow":"CHECKED","mech-transition":"CHECKED"},
 "failures":["A summary status=FAIL_NATIVE",
             "A mech-transition: status=FAIL_NATIVE",
             "A mech-transition: check failed: the native chain overrode player input and spun the players down",
             "mech-transition: the spinfall player state was not observed"]}
```

### mech-transition 在**主机端**就失败了

失败项是「the native chain overrode player input and spun the players down」与
「the spinfall player state was not observed」——这是 A 端（主机原生）自己的检查，
不是客机镜像问题。也就是说这一格在本 arena 里连主机原生链都没走完。

### 两条真实产品缺口（不是夹具）

| 缺口 | 读数 |
|---|---|
| `rat-burrow-death-show` | 主机按 `IsDead` 把尸体移出 `alive` 表（`src/EtgMultiplayerMod.cs:3598-3619`），客机收不到 move/dodge/pitfall 重放：`client ratGoneFrame=3934 lastClip=-` |
| `rat-mech-room-transition` | 客机没有跨房执行器：`client mechId=-1 zoomMax=1.0 clientBossIntro=True`，0x74 只带门状态（`src/EtgMultiplayerRooms.cs:13`），`EtgMultiplayerDungeonLayout.cs:332/:506` 只做静态的 TargetPitfallRoom/DarkSouls 校验 |

这两条与 dialogue 窗里列出的 `rat-intro-dialogue`（0x70 不承载 TextBox）合起来，
是 #94 真正需要实现的三处产品缺口。

## 三个用例的合计

| 用例 | 结果 |
|---|---|
| dialogue | **PASS**（`failures=[]`） |
| burrow | CHECKED，产出 3 条 `rat-burrow-death-show` UNCOVERED |
| mech-transition | **FAIL_NATIVE**，且失败在主机原生链本身 |

票面矩阵远大于这三个用例；本轮结论是「dialogue 通、钻地/机甲过渡暴露产品缺口」，
不构成整票推进。

## 清理

窗口 `build/goal-20261103-i94rat`、`goal-20261103-i94rat2`（各约 60 MB）已删除，只留本文读数。
候选 `local/issue4-20261103-070000058-01c8b9f5/` 保留作后续窗口输入。
