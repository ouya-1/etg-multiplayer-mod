# Ox 个人来源专测输入与边界

2026-11-15，refs #1091（父票 #10，产品 WIP PR1093）。测试作者树 `etgm-npc-ox-source-tests-20261115`，分支 `test/npc-ox-source-20261115`；产品基线 `ea90fe4d42902cda4110b5c14a82a9c3ceaffc86`，即自然消失终态 r4。夹具提交仅增加本说明、`NpcOxSourceTests.cs`、`test_npc_ox_sources.ps1`；本次证据提交只更新本说明，不改夹具、runner 或产品，不合并或推送。

冻结提交 `69b2a2d73eca51c1912cf70c06cac993e66e5dbc` 交付时为 **NOT_RUN**；作者只做 PowerShell AST、C# syntax 和具名成员提取静核，没有自行编译或执行。其后主代理完成首独立正控、七个具名负控与 r4 产品完整编译，实际结果见下表。票面由主代理统一维护，本记录不自行勾验收，不复用旧 41/69/477 等结果。未运行 Unity/游戏，未用 WINDOW。

## 已收到的独立结果

2026-11-15，作者只读核对九份现成 `result.json`，以及正控和七个负控的 `test.log`，没有重跑。正控和七个负控的实际 SourceDirectory 均为本测试树、sourceHead 均为 `69b2a2d7`，该提交仅增加三个 tests 文件，产品仍为 `ea90fe4d`。

| 轮次与输入 | 实际结果 | 退出 | 清理与保留 |
|---|---|---|---|
| 夹具 `69b2a2d7`，Case=All / Mutation=None，产品 r4 | 18 cases / 150 checks / 0 failures / 0 infrastructure；Emit 0 errors / 116 warnings | Emit=0、test=0；result runnerExit=0，主代理另明确确认真实 outer=0 | REMOVED_SCRATCH；只读确认 scratch 不存在；日志和 result 保留 |
| 产品 `ea90fe4d` 完整编译 | 502 sources / 18 references / 63 PNG resources；0 errors / 102 warnings | compiler=0，terminal=EXITED；该 result 未单列 outer，本次不据此推断 | cleanup=DELETED、confirmed=true、residual=[]；候选 DLL 保留 |

正控输出：`C:/Users/admin/AppData/Local/Temp/etgm-npc-ox-sources-4c5e0585368345f79cc3002c737da4f1`，含 `result.json`、`compile.log`、`test.log`、`test.err.log`。完整编译输出：`C:/Users/admin/AppData/Local/Temp/issue4-candidate-build-160589afa69640c1bd5d5ba23656550e`，含 `result.json` 和保留的 `EtgMultiplayerMod.dll`；安装主仓 builder toolHead=`4edd143c4231503787187df3423c985553c0233b`。

七个负控均有效命中各自具名行为失败：每轮 Emit=0、0 errors、116 warnings、test=1、result runnerExit=1、infrastructure=0，主代理另逐轮明确确认实际 outer=1；日志均出现下文负控表要求的目标 FAIL，`negativeControl.confirmed=true`。各原始 result 的 status 均保留 **FAILED**，表示预期的产品变异行为红，不改写为正控 PASSED。所有轮次 cleanup=REMOVED_SCRATCH，作者只读确认七个 scratch 均不存在；原日志与失败结果保留。

| Mutation | 实际 Case | cases / checks / failures | 独占输出绝对路径 |
|---|---|---|---|
| PersonalFlag | Authority | 1 / 8 / 3 | `C:/Users/admin/AppData/Local/Temp/etgm-npc-ox-sources-104577efcef9421aa985c88a8b4188f1` |
| DeathHook | Native | 8 / 22 / 8 | `C:/Users/admin/AppData/Local/Temp/etgm-npc-ox-sources-527d5aac60494fa3b297a40ebaf36d5a` |
| SourceLoss | Loss | 3 / 28 / 8 | `C:/Users/admin/AppData/Local/Temp/etgm-npc-ox-sources-d01aaf301adc4f20a88b09e57d6bc6b1` |
| CaptureLoss | Loss | 3 / 28 / 1 | `C:/Users/admin/AppData/Local/Temp/etgm-npc-ox-sources-f4d7526a2cdb4d39bd48e3825da5233a` |
| ReportLoss | Loss | 3 / 28 / 3 | `C:/Users/admin/AppData/Local/Temp/etgm-npc-ox-sources-065ffbfd1b0349628561b3eff1e1f590` |
| Prepare | Restore | 5 / 44 / 1 | `C:/Users/admin/AppData/Local/Temp/etgm-npc-ox-sources-318c8d3e97f9415d8dcfe4d3c2498f83` |
| Clear | Restore | 5 / 44 / 3 | `C:/Users/admin/AppData/Local/Temp/etgm-npc-ox-sources-44cb45281892451b91de31e34193ed2d` |

每个负控目录均保留 `result.json`、`compile.log`、`test.log`、`test.err.log`。以上只覆盖冻结 r4 输入；不声称覆盖主线已告知的 `1e7cb814` / compat302 或待 Gunsling14 合入后分配的最终 Ox schema。后续 schema 组合由主线另协调，不因本次证据更新重跑任何已结束测试或构建。

## 独立执行

先核目标 WT/分支/HEAD/status/AGENTS；明确产品 `SourceDirectory`、原生 `DecompiledRoot` 和安装 `GameDirectory`。runner 不自动旧/新双跑，不自动执行负控，不读取旧产物，也没有隐式完整构建。

```powershell
pwsh -NoProfile -File 'C:/Users/admin/AppData/Local/Temp/etgm-npc-ox-source-tests-20261115/tests/test_npc_ox_sources.ps1' `
  -GameDirectory 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' `
  -DecompiledRoot 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled' `
  -SourceDirectory 'C:/Users/admin/AppData/Local/Temp/etgm-npc-ox-source-tests-20261115'
```

主线另冻产品后，仅把 `SourceDirectory` 换为该产品树。`-Case Authority|Native|Restore|Loss|Codec` 可缩小诊断，默认 `All`。没有 `SourceRevision` 或伪历史 writer；当前 r4 产品边界优先，最终 schema 合并另协调。

首个 compile/加载/提取错误应回作者，不能记行为红。正控绿后，独立执行者按必要性逐个选以下负控；每次仍是新 GUID TEMP，不自动连跑全部：

| Mutation | 建议 Case | scratch 内唯一产品改动 | 必须出现的具名行为失败 |
|---|---|---|---|
| PersonalFlag | Authority | 本人 flag 读取退回被 overlay 覆盖的 GetFlag | `authority: Ox setup ignores host delivered flag` |
| DeathHook | Native | 真正 Pinata hook 换为空 postfix | `native: actual rewards release assigned sources` |
| SourceLoss | Loss | Show 不观察消失 | `loss-show: destroyed source is terminal` |
| CaptureLoss | Loss | Capture 不观察消失 | `loss-capture: capture observes loss before show` |
| ReportLoss | Loss | Report 两来源 State 写 0 | `loss-report: host accepts terminal report` |
| Prepare | Restore | 实际 PrepareRecoveryForFloorLoad 省 Ox 预加载 | `restore-combined: preload restores stage before native setup` |
| Clear | Restore | 实际 ClearNetworkRooms 省 Ox 清理 | `restore-clear: room cleanup clears source state` |

例如同一命令加 `-Case Loss -Mutation SourceLoss`。只有 compile 成功、test exit=1、infrastructure=0 且指定 FAIL 实际出现，才记录负控检出；任意异常不算检出。行为红的 runner **也返回 1**，负控确认不把它改为 0。编译/缺 summary/异常/清理阻断返回 2。Roslyn 在 runner 内 Emit，没有独立 compiler OS 进程；`compileExit` 是 Emit 成功映射的 0/1，`testExit` 是真实 exe 进程退出，`runnerExit` 是最终退出意图，外层调用者仍须收实际 `$LASTEXITCODE`。

## 真实来源

runner 用 Roslyn AST 按类型和成员名提取**完整成员**，每项必须唯一，解析失败中断；不靠行号裁剪、不替换方法体内 Ox 分支。完整源复制与提取均在本轮 scratch。使用现代 Roslyn、.NET Framework 引用和安装现役 Harmony；原生反编译 switch expression/out var 无需降写。

| 来源 | 实际执行部分 |
|---|---|
| NpcOxSources / NpcOxSourceWire / NpcOxJournal / NpcOxRecovery | 四个完整产品文件；真实安装和 Harmony、个人读数、分配、两 handler、wire、Tick/Show/Observe/Clear、journal、已持装配与退休 |
| GenerationAuthority / HostContinuation | 实际 GenAuth flag/stat prefix、override 表条件与解析、CheckpointGeneration 两 prefix；由夹具安装在真实提取 GetFlag/GetPlayerStatValue 上 |
| RecoveryJournal / RecoveryState / PickupState / Vitals | 真 CaptureClientJournal、Validate、Encode/Decode、inventory/equipment/pickup codec、104 字节 vitals、Pack/Unpack（保产品已有 checksum） |
| NpcTradeLedger / NpcContributions / NpcRewardReceipt / NpcJailRecovery | 真 Empty/WriteJournal/ReadJournal/Decode/ValidateOwner，以及 contribution/reward/jail codec；空与非空合法交易嵌套、非空 jail 与 Ox 共存 |
| Reconnect / RecoveryCommit / Rooms | 完整 PrepareRecoveryForFloorLoad、PersistClientRecovery、RestoreClientJournalTransaction、CleanupClientRecoveryStage、ClearNetworkRooms，保 Ox 调用次序与重复事务门 |
| 原生 RobotArmQuestController、RobotArmItem、RobotArmBalloonsItem | 三个完整类；真 setup、Pickup、CheckForCombination、Combine、Arm 动态请求和 balloon attach |
| 原生 DungeonData.DistributeComplexSecretPuzzleItems | 完整原生选择/挂载；signature/harmless/reinforcement 输入，产品只移走本次追加项 |
| 原生 AIActor.HandleRewards → HandleLootPinata | 两个完整方法；wrapper 仅调用 HandleRewards，不手调产品死亡 postfix。既测私有来源退休，也用预先存在的415/416真跑 Pinata SpawnItem 分支，另保777普通 debris |
| 原生 LootEngine.SpawnItem/SpawnInternal/TryGivePrefabToPlayer/BecomeViableItem | 完整方法；不重写 Ox 生成/授予，不加 RespawnsIfPitfall |
| 原生 giver.Start/Interact、Player.AcquirePuzzleItem/UsePuzzleItem/ClearPerLevelData | 完整原生方法；grant 到 Pickup、parenting、消费、换层清理 |
| 原生 DebrisObject.FallIntoPit/MaybeRespawnIfImportant | 完整方法；普通坑输入，真实 !RespawnsIfPitfall 返回和 Destroy 调用，不把产品引用直接设 null |
| 原生 BalloonAttachmentDoer.Initialize/OnDestroy | 真实附件对象/string mesh 创建和销毁；不执行完整 LateUpdate 曲线渲染 |
| 原生 GameStatsManager.GetFlag/GetPlayerStatValue/GetCurrentRobotArmTileset、GameStats.GetStatValue/SetStat | 真实资格读数与阶段映射；枚举取原生完整定义 |

`ProtocolRevision`、Magic、envelope/pickup 尺寸、MaxPeers 从真实 source 提取。不硬编码候选版本，不声明已发布 CJ13 兼容、真实旧12 writer 或 Gunsling 尾段组合通过。合法当前载荷一律由现役公共 writer 生成；坏包修改仅用于拒绝判据。

## 用例范围

- generation/checkpoint overlay 已开启时，实际 Ox setup 读本人资格；本人已交付/不合资格也不借主机状态。会话外保原生分发。
- Forge giver 首次真 Pickup 才请求416；Stage4/3/2/1真 setup 请求两源。各端有独立 stats、PrimaryPlayer、AllPlayers 和 scene registry；两参与者拿同类来源互不改旗/消费位。
- Report/handler/host Tick 到真实分发，实际 HandleRewards/Pinata 到 Snapshot，所属端真实 LootEngine 生成。保原有同 ID 和普通掉落、实际 sprite-center 偏移、死前无可领取源、重复报告/奖励/快照不重抽重造、旧携带态不回退地面态。
- 两种 Pickup 顺序走原生 Combine，一次减阶段；本人持有和完成不影响另一参与者。
- 真 Capture/公共 journal/产品 framing 到新插件和新玩家，实际预加载、原生 setup、恢复事务、#1035持物、来源恢复；两种已持恢复与重复事务、组合已存而 native 盘仍旧、新 native 阶段更早、地面恢复待主机确认、同玩家短重连复用。
- 真实两件 debris 普通坑销毁；显式推进替身帧后 ReferenceEquals 非空而 Unity 重载 ==null。Show 与 Show 前 Capture 分别观察 State4；不改 Taken/Completed/阶段/个人旗；再次 Show 不 Spawn。真实 Report/Snapshot、journal、新进程和旧包/旧 journal 都保终态。
- 新 C# null 字段可首次生成；持有装配/失败 cleanup 不误判来源消失；实际 ClearNetworkRooms 清本层，再跨层事务不装旧来源。
- 公共 codec 中非空 jail、真实 pickup/inventory、完整 vitals、空与非空交易和 owner 校验；wire 长度/kind/padding/stage/flags/state/NaN/Infinity、journal 截断/多尾、产品 checksum 拒绝。

## 替身与缺证边界

本套不是完整游戏程序集或 Unity 实机。Unity Object/scene/component/database/Instantiate/Destroy、随机数、渲染、物理、tween、存档设备和 transport 是夹具边界；每端独立 registry。Object == 区分真正 null、已销毁和不同对象身份；Destroy 仅排队，显式 FlushDestroy 表示销毁完成，不主张真实帧延迟。克隆不复制原生 private m_pickedUp。415/416 prefab 的 RespawnsIfPitfall=false 与实际资产审查一致，但本套不重新加载 Unity 资产验证该值。

死亡入口从真实 HandleRewards 开始。AIActor 物理受伤/ForceDeath/完整坑伤 coroutine、敌人系统与复制体奖励禁令只作源码来源，**没有执行实际敌人受伤或真实坑伤死亡**；执行的是奖励/Pinata 和掉落物普通坑销毁两段。水坑、动画坑、真实碰撞/拾取时机和 Balloon LateUpdate 像素表现未验。静态原生来源见产品 `tests/npc-ox-source-design.md`，其中 AIActor 3034/3014/2715 与 DebrisObject1195/1368 只作定位，提取不依赖这些行号。

transport 收的是实际内包，使用受控 peer/participant/process/binding 和真实 source handler；outer envelope、session/floor admission、host/client dispatcher、UDP/Steam 以及各 transport 时序未运行。没有宣称直接向 handler 投递等同完整网络端到端。

恢复的事务外部 snapshot 所有权/receipt 续期/普通装备装配、wallet/contribution 安装、jail 运行状态捕获和安装由明确替身或空输入界定；capture/codec/事务入口及 Ox 实现真实。保存路径写入内存中的真实 PackRecoveryFile，不访问个人存档，未证明原子磁盘写。普通 equipment capture 不在这些运行用例内，若误入会抛基础设施错误；codec 用例直接构建合法状态走真实 writer。非空 jail 只测 codec，不调用 jail 恢复。

Forge Blacksmith/ArmPoint 和 placeable prefab 由具名替身建模；真正 giver.Start/Interact、LootEngine grant、Pickup 是原生方法。SetFlag 的持久化/成就副作用、通知显示、普通币/自定义掉落是受控边界；普通币/自定义资产输入关闭，误入抛错。未为无关全通道增加替身。

业务正控没有执行最终格式迁移，另由[npc-journal15-freeze.md](npc-journal15-freeze.md)记录真实旧12/13/14及新15的9case106/0和四有效负控。主机同层崩溃恢复、游戏/Steam/实机仍缺证；局部正控不扩大本节替身边界。

## 最终整合

正常合入Gunsling及main `c7903dc5`（含医生、爆炸、链反应/枪口焰），最终候选 `f5560abb` 为compat307/0.307.0、CJ15、HCP14。schema实现仍是已接受的 `77204643`：仅客户端kind2接受旧12/13/14，trade→jail→固定Gunsling tag/count（含空）→Ox。格式正控及四负控运行输入仍绑定77204643，不冒称在307重新执行；旧Ox150/Gunsling192及各自七负控没有重复。

独立静核接受r4完整产品、业务夹具及最终f5560abb合并/schema测试整合；RoomAdmission同时保留医生与Ox清理，0x6A/0x6B和各安装/生命周期接线保留。主代理独立完整编译f5560abb：`%TEMP%/issue4-candidate-build-6196e4ef6702491291ce0e6b4f59e3e7`，508源、18引用、63PNG，compiler/outer0、0错误、103警告。scratch清理DELETED，候选DLL与result保留，未部署；既有旧suite的最小接口适配仍未运行，不借该整编冒称全测试编译或实机验收。未用WINDOW。

## 输出和清理

默认 `%TEMP%/etgm-npc-ox-sources-<GUID>`，创建前即输出绝对路径，不允许外层指定共享目录。结果留下 `compile.log`、`test.log`、`test.err.log`、`result.json`；异常写 error/stage，全部 warnings 计数并保编译诊断原文。不得只看 negativeControl.confirmed 代替实际 test/runner 退出。

只有本轮 scratch 可清理：核绝对父子路径、祖先及子项 reparse、owner、已启动子进程终态和命令行消费者后，用同一 PowerShell Remove-Item -LiteralPath 删除。失败结果也保留，cleanup 阻断保 scratch 并 runner=2。不清旧 TEMP/local，不删保留候选 DLL，不写 hash 身份门或回收字节统计。
