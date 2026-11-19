# 菜单独立构建与离线验证

2026-11-19，关联 #1265 / #19 / #1260。**当前 book 修正后 all 为 635/0，PASS_OFFLINE_ONLY；前一轮六个受影响负控均精确命中。** 见 [最新结果](book-corrected-all-result.json) 及 [book 修订验证](book-revision-verification.md)。旧 635/0 的 book 端点覆盖过宽，其当前适用结论由真实 book 入口修订结果替代；中间 544 FAIL 原样保留并登记为夹具期望错误，两个基线 FAIL 及原负控也全部保留。最新仅重跑 all；产品构建、静态、六负控及原 loading/clear 独立负控未再跑。

## 输入与结果

此前执行时使用菜单树 `b75f4486` 加未提交 PersonalPause 修复，以及独立测试树中已静止的三文件升级。随后测试提交为 `54c3aaec`、集成为 `4e968ed8`，产品修复提交为 `9cc6ba29`；主控报告 src 未再改。基线为主仓 `a0ce3631` 的 src。下表保留旧轮次记录；本轮仅因已发现 book 夹具缺陷，另跑修订 all 与六负控。

PowerShell 7.6.5，`login=false`，脚本调用使用 `-NoProfile`。本目录只复制原 result.json 并写本说明，不复制生成源码、原始日志或 DLL。JSON 内原 TEMP 路径用于说明执行来源。

| 执行项 | 脚本 / 编译 / 测试退出码 | 结果 |
|---|---|---|
| 产品构建 | 0 / 0 / 不适用 | [compile-result.json](compile-result.json)：531 源文件、0 错误、102 警告 |
| 旧候选 `-Scenario all` | 0 / 0 / 0 | [candidate-all-result.json](candidate-all-result.json)：635/0，原 PASS_OFFLINE_ONLY 保留；book 适用结论已被修订结果替代 |
| 主仓 `-Scenario equipment-floor` | 1 / 0 / 1 | [baseline-equipment-floor-result.json](baseline-equipment-floor-result.json)：FAIL，主机楼层屏障未阻止 equipment bestiary |
| 主仓 `-Scenario minimap-floor` | 1 / 0 / 1 | [baseline-minimap-floor-result.json](baseline-minimap-floor-result.json)：FAIL，主机楼层屏障未阻止 minimap target bestiary |
| 候选 `missing-bestiary-hook` | 0 / 0 / 1 | [negative-missing-bestiary-hook-result.json](negative-missing-bestiary-hook-result.json) |
| 候选 `missing-target-hook` | 0 / 0 / 1 | [negative-missing-target-hook-result.json](negative-missing-target-hook-result.json) |
| 候选 `bestiary-without-pause` | 0 / 0 / 1 | [negative-bestiary-without-pause-result.json](negative-bestiary-without-pause-result.json) |
| 候选 `bestiary-loading-bypass` | 0 / 0 / 1 | [negative-bestiary-loading-bypass-result.json](negative-bestiary-loading-bypass-result.json) |
| 候选 `submenu-empty-is-open` | 0 / 0 / 1 | [negative-submenu-empty-is-open-result.json](negative-submenu-empty-is-open-result.json) |
| 候选 `submenu-elements-ignored` | 0 / 0 / 1 | [negative-submenu-elements-ignored-result.json](negative-submenu-elements-ignored-result.json) |
| 候选 `loading-takeover` | 0 / 0 / 1 | [negative-loading-takeover-result.json](negative-loading-takeover-result.json) |
| 候选 `level-clear-takeover` | 0 / 0 / 1 | [negative-level-clear-takeover-result.json](negative-level-clear-takeover-result.json) |

八个负控均使用候选 `-Scenario all -NegativeControl <名称>`，结果为 `EXPECTED_BUSINESS_REJECTION`、`expectedFailureMatched=true`；脚本退出 0 表示测试程序退出 1 且 FAIL 文本严格匹配。两个基线结果保持原 status/FAIL/退出码，没有改写为通过。

## 旧轮次完整 native 方法与端点边界

旧轮次离线执行完整产品 personal pause/gun select partial classes，真实 Harmony 安装器依次安装选枪和暂停 hooks，包含两个 bestiary prefix。提取并执行以下完整原生方法；修订轮次另增三个真实 Ammonomicon 方法，见 [修订边界](book-revision-verification.md)：

- `Foyer.HandleCharacterSelect`。
- `GameManager.InvariantUpdate(float)`、`ReturnToBasePauseState`。
- `PauseMenuController.DoShowBestiary`、`DoShowBestiaryToTarget`、`DoReturnToGame`、`DoShowOptions`、`RevertToBaseState`、`ToggleVisibility`、`SetDefaultFocus`。
- `GameUIRoot.HandleMetalGearGunSelect`、`HasOpenPauseSubmenu`、`ReturnToBasePause`、`HidePauseMenu`。
- `MinimapUIController.InfoSelectedItem`。

`InvariantUpdate(float)` 保留原签名及全部分支，替代旧空壳；`GameStatsManager.IsInSession` 记录进入原方法并返回 false，不代表楼层 readiness。提取只移除 C#5 不兼容的命名实参标签并加 NoInlining；负控按名称改动指定 hook/条件。Foyer 和选枪迭代器的真实 MoveNext 由 Harmony patch。

**旧 book 边界（覆盖过宽，已被修订替代）**：Ammonomicon open/close/focus 曾使用可观测端点，错误放行部分动画期打开/关闭行为，旧 635/0 不能证明这些原生门限成立。修订提取真实打开/关闭入口，详见修订结果。Minimap 选择由夹具提供，但完整 `InfoSelectedItem` 分支及目标身份执行。原生 `RevertToBaseState` / `HidePauseMenu` 返回路径执行，ShwoopClosed 立即完成。

Pause/Unpause、ShowPauseMenu、选项 apply/prompt、modal stack、材质/背景、输入设备、玩家操作、时间写入、Foyer 选人结束与轮盘收拢仍为端点。按键模拟不执行设备映射或 df 按钮事件分发；轮盘用三把枪，不覆盖 ≤1 枪提前返回。反复添加上传行仅为每帧提供 AdditionalMenuElementsToClear 的离线故障输入；上传器及其产品 Update 不执行。

**未含网络 readiness**：`hostFloorLoading` / `IsLoadingLevel` 是夹具输入，未执行 floor-loaded/ready 消息、peer state、readiness barrier、接收循环或多进程调度；不能据此宣称主机 ready/客机未 ready 场景活性或无死锁，仍为 **UNVERIFIABLE**。

未加载游戏程序集、未执行 Unity native、未部署/启动游戏；不代表实机输入、时序、像素、Steam 或全流程验收。未用 WINDOW。

## 清理

产品构建已由现役工具清理自有 compile scratch 和 DLL；11 个菜单 run 均完成脚本自身路径、所有权、活跃消费者检查，报告 `DELETED_SCRATCH_LOGS_RETAINED`。独立只读核验确认自有生成源码、测试 exe 与依赖 DLL 无残留，轻量日志/结果保留。未触碰旧拒绝或他人目录。本次归档只写本目录。

新增七个 book 修订 run 同样完成自有 scratch 清理并独立核实无残留；仅将七份原 result.json 及修订说明归档本目录。

closing 夹具期望修正后的最后一个 all run 同样完成自有 scratch 清理并独立核实无残留，新增 `book-corrected-all-result.json`；未覆盖此前任何结果 JSON。
