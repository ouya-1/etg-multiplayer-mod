# 原生换层阶段诊断

状态：诊断已编译并离线验证；不是电梯卡加载修复。本轮未启动游戏，
未部署正式插件，LOG1004-03、LOG1005-05及关联任务仍开放。

## 问题与证据边界

已有两组用户日志显示：客机收到并回放相同布局，随后仍处于loading。
布局一致不代表原生加载已经完成。

原生 `GameManager.EndLoadNextLevelAsync_CR` 等待场景加载和
`Dungeon.IsGenerating`，随后还要执行玩家回调与淡入，才清除
`IsLoadingLevel`。`Dungeon.Regenerate` 内部依次执行数据应用、瓦片组装、
玩家放置及生成后清理。旧日志缺少这些阶段的直接观测，不能仅凭缺失
`DUNGEON-OBJECTS`或`FloorReached`日志认定某一条原生指令阻塞。

本次没有强制ready、清除原生生成标志、重载场景或设置加载期限兜底。

## 诊断内容

在现有生成随机隔离之外包装原生迭代器，观察六个阶段：

- `GameManager.LoadNextLevelAsync_CR`
- `Dungeon.Regenerate`
- `DungeonData.Apply`
- `TK2DDungeonAssembler.ConstructTK2DDungeon`
- `Dungeon.PostDungeonGenerationCleanup`
- `GameManager.EndLoadNextLevelAsync_CR`

`FLOOR-NATIVE-STAGE`记录楼层、会话epoch、阶段、状态、推进次数、
程序计数器采样及经过时间；异常保留原始异常文本并原样重抛。
`FLOOR-NATIVE-WAIT`附带当前阶段摘要。

每个世界最多保留8条轻量阶段记录，普通输出最多64条，异常事件最多8次；
普通等待日志间隔5秒，单次异常文本上限4096字符。
旧epoch、旧楼层或重置前的包装器继续委托原生操作，但停止写当前诊断。
记录不持有原生协程引用，活动包装器只保留执行所需引用。

`pcSample`是上次诊断采样，不是当前CPU指令；必须结合该版本原生程序集的
迭代器状态分支解释。摘要中的推进次数可比采样更新。达到记录或输出上限后，
未记录阶段或沉默不能解释为没有执行、没有异常或加载成功。未新增覆盖每个
房间、任意嵌套协程或引擎内部异步操作的完整追踪。

## 冻结验证

| 验证 | 结果与证据 |
| --- | --- |
| 实际诊断／随机隔离源码 | 40项检查、10种定向变异检出；`build/generation-trace-20261005-045838-033/result.json` |
| 实际游戏及产品DLL | 20项结构检查，含两种移除指令变异；`build/generation-trace-native-il-20261005-050311-204/result.json` |
| 原加载错误回调 | `tests/test_floor_loading_diagnostics.ps1`，12项通过 |
| 产品编译 | `build_and_run.ps1 -BuildOnly`，BUILD-OK NOT-DEPLOYED，保留已有编译警告 |
| 普通Abbey入口 | `build/real-play-20261005-050424-377/result.json`，COMPILE_ONLY、launched=0、七个世界 |

源码测试验证单次委托、yield对象身份、异常身份、Reset／Dispose、
随机隔离外层状态、会话／楼层／重置隔离和诊断上限，Unity边界使用替身。
实际DLL检查确认六个方法签名及状态字段、包装顺序和钩子接线；
结构检查不是完整控制流证明，也没有运行Unity协程调度。

首次源码测试因夹具在写入器未关闭时读取日志而失败：
`build/generation-trace-20261005-045522-360`。仅调整夹具读文件时机；
该失败不是原生加载异常。最终十个变异均核对指定断言，不以任意异常计通过。

两组最终manifest各5个输入的快照长度、SHA256及当前来源均已核对。
程序集结构检查的`contracts.il`保留相关原生迭代器与产品方法指令。

## 首次诊断构建身份（历史）

协议仍为p100，正式安装的DLL未变。以下身份仅对应本次诊断构建，不替代
后续统一实机批次的源码、DLL、测试配置与存档冻结。

| 文件 | SHA256 |
| --- | --- |
| src/EtgMultiplayerGenerationTrace.cs | DEF48F8BE564ED1CBE62A8E59BCA63AD7CA624AC8C1E2047C9BC0C19BDFB970A |
| src/EtgMultiplayerGenerationRandom.cs | 98B906387A54398B73209D4A5F8ACA5185F3E2DE76FB209DD90677C7B30AEC45 |
| src/EtgMultiplayerFloors.cs | 18E0485DF74E4D628CC1DEAB8E2AACFF6A00213A7A193BD30168E24C45920C5A |
| tests/GenerationTraceTests.cs | AA0744473258CFBFF5605A9093EA99776BCDD25E8970DF0C885EE207493594F4 |
| tests/test_generation_trace.ps1 | 496B6C0E771C77781EE073AA7204A6BA1E027EC73354A1E5EBD2FE0637024DFC |
| tests/GenerationTraceNativeIlTests.cs | 68E895BB580F833959A1720AC7DD6974E69055830006B41AF591A795D2842AB3 |
| tests/test_generation_trace_native_il.ps1 | 0D07490325027E52439D67022449E25E4E9D2E68C222A47E8926CFD64AD823B9 |
| build/EtgMultiplayerMod.dll | EC40DAACE0DE33BB911ED391CA0E06AACA34A8CEC96C0715A4E2D636EDE19B49 |

普通入口编译回执中的正式安装DLL哈希仍为
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`。

## 尚未验证

本轮体验报告位于
`build/real-play-20261005-050424-377/experience-20261005-050426-078/report.md`。
没有运行时帧率、CPU／GC、连接、稳定性或实际加载恢复数据，全部未知；
不能据此声称性能收益或稳定性改善。

后续仍需在同批正常游玩中取得双方实际阶段日志，定位未完成的原生工作，
按证据修复后验证真正完成加载和继续游玩。无需改变原任务的全量验收范围，
也不以此诊断取代老国王实际离房或其它反馈的验收。

## 采样新鲜度修正与第三十三轮

pi报告复核表明，仅凭最后一条PC采样不能定位旧客机阻塞条件。
实际协程反例`build/generation-trace-20261005-210622-502/Baseline/result.log`
复现`wait summary reads current PC after throttled yield`失败：
原生协程已推进，但5秒节流内的摘要仍显示推进前PC。

现在保留有时间和阶段标记的旧采样，另以弱引用读取当前原生PC、
异步完成／场景激活／进度，并记录协程实例、原生类型及最近推进时间。
已回收实例、缺失字段、反向时钟均显式区分，不沿用旧值冒充新状态。
不增加原生MoveNext次数、不读Current推进原生工作、不写异步或生成字段；
时钟读取失败不能阻止原生推进或替换原生异常，原有记录上限和日志节流保持。

`build/generation-trace-20261005-211015-138/`68项／19变异通过；
`build/generation-trace-native-il-20261005-211108-282/`实际程序集28项通过，
包括实际EndLoad协程的async字段及观察代码无原生状态写入。
错误回调12项、BuildOnly及
`build/real-play-20261005-211108-574/`普通FullRun引用编译通过。
这些均不是Unity加载恢复、旧阻塞位置或性能收益证明。

第三十三轮与Meduzi存活判断修正合批，沿用普通Mainline五层、
WaterFixture、既有种子／存档及glcore／single，保留全部83项开放。
产品SHA256为`C91660D280153FF007F6DD392BC36A2AEB3FA9EC25E8038318E65509C5D2EAE5`；
正式插件未部署。历史Forge输入的换层／新加入对照仍需另行确认输入可复现性，
普通主线的成功加载不能替代这一根因验证。
