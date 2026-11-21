# #1367 最终差异限定独核

**结论：接受这五文件差异；未发现现役调用、结算数据/model 或原生结果页功能被删除。**

- 候选 `C:\Users\admin\AppData\Local\Temp\etgm-level-flow-audit-20261121`，最终 HEAD `9051468defa747c7666b436db9360ecff2b237d6`；相对 PR #1366 后基线 `86ef55f2`，最终精确为 5 文件、44 删、2 增。工作树 clean。CodeGraph 未初始化，未建索引；按要求仅核这些最终差异，不延展 renderer 搜索。
- `src/EtgMultiplayerScoreboard.cs`：移除无调用的 `SettlementPanelKeys` / `SettlementMeasureCell` / next-frame invalidation、没有读取者或 UI 副作用的 `settlementScroll` 与过时宽度/overflow 数值；保留由 style 初始化设置、旧 style fixture 检查的 `settlementPanelTextWrapFree`。旧 `HandleDeathSummarySwitch` 定义仍在。基线里 `SettlementPanelKeys` 只有定义，没有外部调用；其中 Q/E 对 `HandleDeathSummarySwitch` 的调用也只属于这条无调用链，未移除现役调用。原生死亡页的 hook、tick 与团队页绘制 gate 均不在 diff 中。
- sort/tab/selection 数据链未删：`settlementTab`、`settlementSort`、排序方向、`settlementSelectedSlot`、view-model 输入摘要/构建与 `SettlementCycleSort`、`SettlementCycleTab`、`SettlementSelectSlot` 仍在。四玩家场景仍断言排序、tab 和个人明细 model。
- `tests/FourPlayerLifecycleScenario.cs` 保留数据层个人明细断言，只更新已停用布局量的注释。三个 Settlement fixture 各仅移除未使用的 `settlementScroll` 字段。
- 原生页、portrait capture 与团队页 renderer 不在五文件删除范围；`DrawDropInfoPanel` 的独立 `OnGUI` 调用及实现未改，亦未与 #1365 移除的死表格绘制重复。
- 只读核验，未运行测试/编译/游戏。没有把删除代码行数当功能验收；不主张 Unity 像素/实机效果或任何性能收益。
