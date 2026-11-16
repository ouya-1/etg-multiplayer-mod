# #1134 原生结算页边界修复

分支`fix/flow-native-result-20261116`；合并后构建绑定`27d3179a`（`fb462cb4`合入`origin/main=d8e288ab`）。本轮未再沿用#1135的phase0接收端补丁：主机取消pending后并没有已证实会广播phase0的生产者；改为按真实原生结果页与自绘页分流，并修复全灭时前缀重复登记/重复开页。

## 行为

- 原生`OpenAmmonomicon(isDeath:true,isVictory:true)`由`CoopVictoryPagePrefix`以`Priority.First`登记`nativeDeathPageOwnsSettlement`并放行；不再添加同owner `before`（会形成自依赖/反序）。后台共享结算照旧跑，但不冻结输入、不覆盖原生页。
- 直接`RequestVictorySettlement()`（全流程测试探针等）保持自绘结果页；`reason=3`邪教徒决斗也保留自绘页并冻结输入。
- 全灭拆成`StartNativeGameOverSettlement`一次登记与`OpenRegisteredNativeGameOver`一次打开。`CoopGameOverPrefix`只在`gameOverRequested && nativeGameOverEntryPending`时放行那一次`DoGameOver`；裸调用仍拦截。`DoGameOver`抛异常时回退自绘结果并释放原生ownership，不留下空屏。
- 客机Past没有本地导演；收到权威Outcome时`OpenClientPastVictoryPage`在`pastSceneApplyingControl`内调用原生`OpenAmmonomicon(true,true)`并登记原生页；无`AmmonomiconController`时回退自绘页。普通本地`(true,true)`仍被拒绝。
- Past换层加载期间收到Warp帧会丢弃传送并复位`pastSceneApplyingControl`；否则该标志残留会让本机后续原生胜利/重启被误放行。`test_past_scene_outcome.ps1`新增该回归和具名反例。
- `TickPastScene`清理Past场景时只退役画面；原生结果页ownership下不再重新冻结输入或强制暂停。

## 结果（2026-11-16 最终重跑）

| 检查 | 结果 |
|---|---|
| 完整产品编译（当前脏树） | 524源/63 PNG/18引用，0错/103警告，`cleanup=DELETED`，私有候选保留 |
| `test_settlement_correction.ps1` | 256/0 |
| 结算负控 | `victory-blocks-native`1、`gameover-blocks-native`6、`victory-freezes-input`8、`gameover-freezes-input`1、`gameover-resumes-input`1、`direct-victory-loses-page`4、`past-victory-skips-native-open`1、`gameover-reentry-unlimited`1、`gameover-failure-keeps-native`1、`gameover-double-opens`2，均命中具名业务失败 |
| `test_past_scene_outcome.ps1` | 32/0；`warp-loading-reset`负控2条具名失败 |
| `test_past_scene.ps1` | 484/0；`Settlement`负控28条、`SettlementPause`负控8条具名失败 |
| `test_cooppast_duel.ps1` | wire22、state15、runtime43 |
| `test_hero_sacrifice.ps1` | 1434/0；`last-owner`1、`completion-kind`7、`ordinary-tail`8条具名失败 |
| `test_ark_route.ps1 -Suite entry` | 25/0 |
| `test_settlement_duration.ps1` / `test_settlement_boss_count.ps1` | 55/0、83/0 |
| `test_clone.ps1` | 327/0 |
| `test_revival_receipts.ps1 -Mutations` | 基线41/0；12个变异全部具名失败 |
| `test_ghost_lifecycle_static.py` | 5组契约、23个真实源码负控 |
| 四端夹具全量编译 | 用本次私有候选DLL，0错/12条既有警告 |

产品方法抽取/CLR执行，游戏对象、网络、UI与原生页均为替身；以上不是Unity、实际Harmony安装、Steam、实机或四端运行验收，未用WINDOW，N/T不适用。

## 保留失败/缺证

- 四端victory/wipe/lifecycle只做夹具编译，未启动Unity/游戏；不声称四端运行、实机像素或原生副作用。
- `deathSummaryPagesSeen`是扫描/发现计数，只能证明原生页被看到，不能证明“只开一次”。
- 客机`LoadCharacterSelect`触发`TickNativeSessionExit`的跨端语义尚未改；需后续单独Issue，不在本PR混入。
- 完整编译在未提交工作树上执行；`final-build.json`的`baseline.toolHead/sourceHead`绑定`27d3179a`，不声称精确绑定最终提交。文档中的`full-build.json`是较早一次编译结果，仅作历史保留。
