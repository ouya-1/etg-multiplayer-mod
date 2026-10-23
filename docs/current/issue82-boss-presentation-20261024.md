# #82 枪弹魔眼 Beholster 表现夹具（lane 82-a1）

- 票：#82 [Boss表现待核] 枪弹魔眼 Beholster：六触手、眼睛、充能与停光束
- 基线：302f7c0 起 lane，合并前 rebase 到 main 6d5293b（#78 已合入 boss-presentation family 的共享行）
- 计划：build/lane-82-a1/PLAN-82.md（sha256 b0184e3e…，sispyhus PLAN-OK）
- 定位结论：有实现缺口 → tests-only 交付（驱动 + 记录 + wrapper + analyzer + 夹具数据）
- 本轮纪律：src 零改动；共享文件只 append 五处登记（W-SHARED-6，合并前 rebase 重报 diffHash）；不跑原生。

## 交付物

| 文件 | 作用 |
| --- | --- |
| tests/RealPlayBossPresentationBeholsterInstance.cs | 驱动：GenericIntroDoer 入场、BeholsterController 充能→眼激光→停光束、六触手、真实死亡/退场；两端观测 |
| tests/projectile-instances/boss-presentation-beholster-normal.json | 实例记录（身份/绑定/验收/产品缺口/收据布局） |
| tests/test_boss_presentation_beholster_native.ps1 | wrapper：-ValidateOnly / -CompileOnly / -Mode / -Case / -Boss / -Repeats / -BudgetSeconds |
| tests/analyze_beholster_presentation.py | 离线复算：5 case 收据、正负控 self-test |
| tests/fixtures/boss-presentation/beholster/ | cases.json / receipt.schema.json / README |
| docs/current/issue82-boss-presentation-20261024.md | 本文件 |

## 离线门（已过）

- wrapper -ValidateOnly：记录准入 + barrier 静态守卫（8 处 StageBarrier 均在 A-only 块外）+ analyzer self-test 正负控 PASS。
- wrapper -CompileOnly：csc 编译 RealPlayProbe 产物存在，COMPILE-ONLY NOT-LAUNCHED，exit=0。

## 原生（未跑）

- 1 GO = 1 窗 = wrapper 一次调用；Repeats=3 次独立 launch，每次 5 个 stage case 收据（intro/combat/transition/death/exit）。
- 窗口预算 1200s（上限 20 分钟），到点截断记 PARTIAL(budget-truncated)。
- 性能轴：票面 A4 明文要求实际负载性能结果 → 需要第二个 GO（同参数 -Mode Performance），由 sisyphus 排。

## 未覆盖

- UNCOVERED(product-gap:client-boss-intro-animation)
- UNCOVERED(product-gap:beholster-tentacle-children)
- UNCOVERED(product-gap:beholster-direct-postevent-audio)
- Steam/异地四端（#15）；环境灯光/后处理复位（房间/灯光票）。
