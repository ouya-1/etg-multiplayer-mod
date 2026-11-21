# #1363 独核与执行交接

## 候选与状态

- 隔离分支：`fix/rush-ordinary-flow-1363`，基线 `6c814c9e`。不包含 #1360/#1361，不自行合并当前 main。
- 产品写集仅 `src/BossRushRoutes.cs`、`src/EtgMultiplayerBossRushFloors.cs`、`src/EtgMultiplayerFloors.cs`、`src/EtgMultiplayerCheckpointTransfer.cs`。
- 测试写集为 `tests/BossRushFloorTests.cs`、`tests/BossRushOrdinaryFlowTests.cs`、`tests/test_bossrush_floors.ps1` 和本交接。
- 实现者只做 PowerShell/C# 语法解析及 `git diff --check`；没有编译、执行 runner、测试、Unity 或游戏。正负例全部 **NOTRUN**，S1/S2/R1不补勾；没有使用 WINDOW。
- Protocol/Mod/HCP/CJ版本字段未编辑；用户负责集成当前 main 并升 compat334。完整产品编译由独立执行另排，本 runner 不代完整编译。

## 表示与旧零模式逐处差异

复用描述符 byte27：0保普通 NORMAL/SHORTCUT，2/3保专用 Rush/Super，4/5为普通 loader + 原生 BOSSRUSH/SUPERBOSSRUSH。没有新布局、新类型或独立 flag。

| 入口/条件 | 本次变化与保留 |
|---|---|
| `BossRushRoutes.ValidMode/ValidDestination` | 普通分支从0扩至0/4/5，保普通cursor范围；2/3仍用原 `TryResolve`，4/5不走专用路由表。 |
| `DescribeNativeDestination` | 普通目的地捕获实际GameMode，Rush/Super写4/5；0原Shortcut字段捕获不变。 |
| `FloorDestinationAvailable` | 原0普通资源/主线index/custom游标验证扩至0/4/5；没有将普通flow认作专用forceFlow。 |
| `NativeBossRushFloorMatches` | 原0 NORMAL/SHORTCUT精确比较保留；4/5精确比较原生2/3，不要求专用forceFlow；2/3原flow比较不变。 |
| `InvokeNativeFloorDestination` | 普通分支扩至0/4/5；4/5先恢复GameMode和descriptor cursor，再调原 `LoadCustomLevel`；0仍不额外SetNextLevelIndex；Shortcut字段仍恢复/清除。 |
| `ValidPastRoute` | Ark reset合法性中的0改为0/4/5；其他reset/past判据不变。 |
| `NativeFloorDestinationMatches` | 最终Past cursor例外中的0改为0/4/5；非Past仍要求scene/mode/nextIndex精确一致。 |
| `ValidShortcutRoute` | 保0专属，不扩为普通helper；4/5不能带Shortcut或firstShortcut输入。 |
| `CompleteCheckpointBarrier` | 仅2/3续发专用adapter；0/4/5按已有 `barrier.next` 走原Next或custom入口，不把普通Next重放成custom，保InjectedLevelName消费/清除与InjectedFlowPath原行为。 |

`HostCheckpointState` 与 `HostContinuation`无需产品修改：既有byte读写、共享 `ValidDestination/ValidPastRoute`、restore完整mode/cursor比较及adapter调用直接承载4/5。既有原生context的InjectedFlowPath与主机布局恢复保留；没有在descriptor另建flow字段，也不宣称替身验证了真实布局。

普通flow的主线游标保留；随后自然出口仍由原GameMode分派Rush loader，未将原型Next改成RushNext，未归一主机NORMAL。Clone的原普通Rush与Super专用分支保留。教程政策不改。

## Locke 执行入口（实现者未执行）

在该候选或用户集成后的独立源码树执行；`SourceDirectory` 指向该树的 `src`，脚本及两fixture应来自同一候选。不要复用历史 `build` 二进制。

```powershell
& 'C:/Program Files/PowerShell/7/pwsh.exe' -NoProfile -File 'C:/Users/admin/AppData/Local/Temp/etgm-rush-ordinary-flow-1363/tests/test_bossrush_floors.ps1' `
  -SourceDirectory 'C:/Users/admin/AppData/Local/Temp/etgm-rush-ordinary-flow-1363/src' `
  -GameDirectory 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' `
  -DecompiledDirectory 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled' `
  -OutputDirectory 'C:/Users/admin/AppData/Local/Temp/etgm-1363-locke-fresh-01' `
  -Mutations
```

四个Directory参数强制显式。Output必须为尚不存在的OS TEMP直接子目录；例中路径若已存在，另选fresh名称。可选 `-BeforeFloors <真实旧Floors.cs绝对路径>` 添加原 `PriorReadiness` 负控；不传则不跑该可选项，不因旧文件丢失声称通过。

依赖：PowerShell7随附Roslyn、Framework64/v4.0.30319/csc.exe、GameDirectory下BepInEx/core/Mono.Cecil.dll与EtG_Data/Managed/Assembly-CSharp.dll、DecompiledDirectory/GameManager.cs、候选src及fixture。缺文件/成员、提取歧义、语法或编译错误直接失败，不当负控PASS。

现役runner取消源码/程序集身份SHA及manifest门，原历史结果不改写。真实 `PackRecoveryFile/UnpackRecoveryFile` 的既有持久化校验未删，它不是新增源码身份验收。旧 `test_bossrush_native_il.ps1` 等仍带Get-FileHash/旧build门的checker未执行，不将其旧输出沿用本候选。

Baseline要求exit0、真实summary且checks>0；每负控要求编译成功、exit1及完整精确 `FAIL:` 行。日志及 `result.json` 留Output；同步结束后删除本次生成源码/exe/Cecil副本，检查绝对路径、重解析点、所有者与活跃消费者；清理拒绝记 `CLEANUP_BLOCKED`，不伪装PASS。

## 负控表（全部 NOTRUN）

| 负控 | 故障注入目标 | 预期FAIL文本（不含 `FAIL: ` 前缀） |
|---|---|---|
| WireMode | descriptor写mode归零 | wire preserves mode |
| ReadMode | descriptor读mode归零 | receiver preserves native destination |
| SceneIndex | 专用scene/index验证删除 | wrong scene index rejected before state change |
| SameScene | 跳过原生模式/flow匹配 | ordinary same scene is not Boss Rush ready |
| ForceFlow | 专用force条件删除 | unforced flow is not ready |
| FlowName | 专用flow名忽略 | wrong flow is not ready |
| GameMode | 专用原生mode比较删除 | wrong native mode is not ready |
| Loader | 专用loader替换普通 | follow uses native flow not ordinary scene |
| NextIndex | 只错专用cursor，保普通setter | follow uses native flow not ordinary scene |
| SuperBound | Super路由缩短 | native route mapping 3/6 |
| HostMode | host专用descriptor归零 | host authorizes native Boss Rush before generation |
| ClientGuard | 客机独立flow门删除 | client cannot start independent native flow |
| LoadGuard | host重复加载门删除 | duplicate host load refused |
| OfflineValidation | 接包路由校验删除 | unknown mode rejected before state change |
| CheckpointFlow | barrier专用加载删除 | checkpoint completion preserves Boss Rush on every outcome |
| CheckpointBypass | 不撤bypass | checkpoint bypass unwinds on every outcome |
| InjectedNext | 恢复旧mode非零一律adapter | ordinary checkpoint continues original injected Next semantics |
| OrdinaryDescribe | 普通Rush描述为0 | ordinary Rush descriptor preserves mode and mainline cursor |
| OrdinaryMode | 普通Rush加载归一NORMAL | ordinary Rush follow installs mode loader and cursor |
| OrdinaryCursor | 普通custom/Past setter删除 | ordinary Rush custom and Past cursor restored |
| OrdinaryReady | 普通原生mode比较恒真 | ordinary Rush exact native mode required |
| CheckpointModeWrite | checkpoint写mode归零 | ordinary Rush real checkpoint codec preserves mode and cursor |
| CheckpointModeRead | checkpoint读mode归零 | ordinary Rush real checkpoint codec preserves mode and cursor |
| RestoreMode | restore mode比较删除，保持相同seed/scene/cursor | ordinary Rush same scene different loader mode rejected |
| PastLoader | Ark reset退回仅0 | ordinary Rush custom and Past route accepted |
| PastCursor | Past最终cursor例外退回仅0 | ordinary Rush Past retains existing cursor exception |
| CheckpointCursor | checkpoint写cursor归零 | ordinary Rush real checkpoint codec preserves mode and cursor |
| HostResumeLoader | continuation跳过adapter | ordinary Rush real host continuation restores loader and cursor |
| CloneOrdinary | Clone不描述实际普通目的地 | Clone preserves existing ordinary versus Super specialized branch |
| PriorReadiness（可选） | 两个就绪方法用真实旧源码 | ordinary same scene is not Boss Rush ready |

## 真实方法与替身边界

- 从候选提取真实descriptor编解码、普通描述/匹配/adapter、Past/Shortcut规则、checkpoint assembler/native context/codec/barrier、host continuation与client prepare、Clone方法和持久化封装。
- 从显式decompiled提取真实 `LoadNextLevel`、`LoadCustomLevel`、`InstantLoadBossRushFloor`、`DelayedLoadBossrushFloor`、`DelayedLoadBossrushFloor_CR`；Cecil只读实际原版TeleporterPrototypeItem.DoEffect IL，要求保原普通Next调用。
- Harmony仅安装记录替身，未实际patch；Unity/协程时间、生成、音频、输入对象为替身；异步生成端spy记录definition/flow/cursor。七主线definition与Sewer/Pilot Past为显式fixture数据，不代资源加载。
- checkpoint玩家inventory/stats-record、ownership、网络分块、NPC/shrine和layout端点为明确替身；真实checkpoint外层codec/native stats codec仍执行。layout固定1只为进入既有就绪分支，不能称真实完整布局验收。
- 正例包含4/5真实普通GameMode与loader/cursor、descriptor往返、checkpoint保存恢复与同scene错mode/cursor、InjectedNext/flow、Clone、0/4/5 Past及Shortcut first-floor边界；旧2/3原断言和16负控保留（旧非法4改为现非法6），历史FAIL不改写。
- 独核负责代码/IL证据反驳，Locke负责新鲜执行/完整编译。缺证不勾项，不从静态解析推导测试通过。
