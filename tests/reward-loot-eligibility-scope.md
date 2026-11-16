# #712 普通奖励表资格离线投影

编辑基线 `c79c9c9d`，仅测试交付；本编辑者未编译、未执行。候选产品已由另一执行者放入本测试树 `src`。没有实机、Steam、双端或 WINDOW 结论。

2026-11-17 主执行者实跑：资格候选 24/0，真实旧方法恰好 9 个指定 FAIL，Rainbow 317/0。Spice 首轮在依赖加载阶段失败：`ParserDirectory` 下没有 `Mono.Cecil.dll`，未进入编译或测试；同时清理报 `OUTPUT_OWNER_CHANGED`，原阻断及产物保留，不绕过。Cecil 加载已改为既有 `HarmonyDirectory`，清理逻辑未改。

Locke 随后执行 Spice，进入编译后因当前主线 `ReleasePeerOrigin` / `OpenGenerationDiag` 的外域桩缺失失败，未进入测试；日志 `%TEMP%/etgm529-clr-3f6b981b77b1427b827d71710b4cffc3/compile.log` 保留。此次只补 `SpiceTests.cs` 的外域结构和字段，不改产品投影或原断言：按 `EtgMultiplayerAdrenaline.cs` 提供 `Dictionary<int, AdrenalineRoomState>` 及 `Dictionary<uint, uint> RemoteAttempts`；按 Peer 的真实定义补 bool `hasClover` / uint `cloverSequence`；按 Clover/HostContinuation/HostCheckpointState/RecoveryState 源码补生成与接续标志、`HostCheckpoint.players → CheckpointPlayer.inventory → RecoveryInventory.passives → RecoveryEquipment.state` 和 `SevenLeafCloverItem` 类型占位。

这些仅是 Spice 投影编译所需的未测领域模型：房间集合为空，Clover 查询桩固定返回 false，接续标志为 false、检查点为 null；不验证肾上腺素清退、远端 Clover 资格、库存恢复或主机接续。真实方法仍原样执行，既有 Spice 断言不删减；补桩后Locke实际正控239/0，删早退40/1、删池过滤44/1，三次编译均0，负控恰原具名断言失败。三次cleanup仍为OUTPUT_OWNER_CHANGED，保留不删除。

`test_reward_loot_eligibility.ps1` 从 `SourceDirectory` 原样提取 `personalRewardRolls`、`RollPersonalRewardState`、`RollPersonalRewardIdForTest`、`RolledForAnySlot`、`RollRewardPickupId`，以及 `PickupState`、`EquipmentKind`。不改写方法体。另一份投影从本测试仓库的固定 Git 基线读取上述成员，使用同一夹具作为真实旧方法负控。

Unity 对象、数据库、奖励表和前置条件由桩提供；`GetCompiledRawItems()` 返回显式构造的列表。`CapturePickupState` 只建 id/kind，序列化、游戏实际奖励表内容、原生解锁与表合并不在本测试内。新增产品引用仅奖励管理器两张表、`WeightedGameObject`、其权重与额外前置条件。

#1164在PR1163合入后追加六项：三种kind×SPECIAL/EXCLUDED，每项128token、slot0–3、各两次；COMMON/D可选池显式非空，原state引用与字段保持、零普通池遍历。当前总30case，Locke实跑30/0，固定旧c79c9c9d累计15指定失败（原9+新6），0异常，Rainbow317/0及完整编译通过；这不是152d3ac7实跑15失败。资格/full生成物已清，Rainbow本轮OUTPUT_HAS_LIVE_CONSUMER保留。下述24case/9旧反例是#712首次交付记录，新增六项不改旧失败定义。

24 个 case 覆盖：303（S）仅在数据库时分别从 A/S 源排除、305（B）从 B 源排除；枪/被动/主动表路由和同类型；每种类型 12,000 次观测的约 25%/60%/15% 档位选择及 COMMON/S 边界合并（容差 3.5 个百分点）；slot0、kind4、Master Round、Spice 原状态引用；Spice 候选过滤；物品前置、零/负条目权重、额外前置中第一/第二条件失败；正权重及 null/空/全真额外前置；候选档位/id过滤；跨槽优先去重与耗尽后允许重复；token/slot 缓存、重放不重扫、空表回退也缓存。

每个 case 输出 `PASS` / `FAIL ... | 断言码 | 详情` / `ERROR ...`，最后有计数 summary。编译失败、缺 summary、缺 case、异常退出或运行异常都不能通过负控。候选要求全通过；当前旧方法要求精确15项：303的A/S、305、三项表路由、零/负权重、额外前置及六项SPECIAL_SOURCE_REPLACED；其余case通过。脚本总成功仅在候选、具名负控和清理全部成立时输出。

在 PowerShell 7 中执行以下命令；示例使用已放入产品候选的本测试树 `src`：

```powershell
$testRoot = 'C:\Users\admin\AppData\Local\Temp\etgm-712-tests-20261116-codex'
$candidateSource = Join-Path $testRoot 'src'
$parserDirectory = $PSHOME
pwsh -NoProfile -File "$testRoot\tests\test_reward_loot_eligibility.ps1" -SourceDirectory $candidateSource -ParserDirectory $parserDirectory -OutputDirectory (Join-Path $env:TEMP ('etgm712-loot-' + [guid]::NewGuid().ToString('N')))
```

输出目录必须不存在且为 TEMP 的直接子目录。只生成两份投影源码和两个 EXE；结果输出到控制台，执行者自行保留。结束检查绝对路径、owner、祖先/生成文件无 reparse、活跃消费者后，仅删除本次登记的源/EXE；空目录一并删除。清理受阻保留产物并失败，不递归删除、不触及 `local/`，不生成哈希或身份回执。

`RainbowLootTests.cs` 仅补充奖励表桩并把原 `alternate.gameObject` / `replacement.gameObject` 加入表；保持原对象图和重试换池语义。独立执行现役 runner：

```powershell
pwsh -NoProfile -File "$testRoot\tests\test_rainbow_loot.ps1" -SourceDirectory $candidateSource -ParserDirectory $parserDirectory -OutputDirectory (Join-Path $env:TEMP ('etgm712-rainbow-' + [guid]::NewGuid().ToString('N')))
```

`SpiceTests.cs` 在既有 `GenericLootTable` 上增加 `GetCompiledRawItems`，保留 `GetCompiledCollection` 及 `RewardManager.GetItemForPlayer` 原方法体、签名和 `NoInlining`，供既有 Harmony 测试继续使用。现役 `test_spice.ps1` 的 `Root` 同时读取 src/tests，须在已整合本次测试与产品改动的候选根运行：

```powershell
$candidateRoot = Split-Path -Parent $candidateSource
$gameRoot = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
$spiceParser = Join-Path $gameRoot 'multiplayer_mod\tools\sync_audit\bin\Debug\net8.0'
pwsh -NoProfile -File "$testRoot\tests\test_spice.ps1" -Root $candidateRoot -ParserDirectory $spiceParser -HarmonyDirectory (Join-Path $gameRoot 'BepInEx\core') -GameAssembly (Join-Path $gameRoot 'EtG_Data\Managed\Assembly-CSharp.dll') -Out (Join-Path $env:TEMP ('etgm529-clr-' + [guid]::NewGuid().ToString('N')))
```

Spice runner 从 `ParserDirectory` 加载两份 Roslyn DLL，从既有 `HarmonyDirectory` 加载 `Mono.Cecil.dll`；后者也一直是 runner 复制 Cecil 与 Harmony 运行依赖的来源。另需游戏程序集。Popper仅编辑；主执行者与Locke执行结果见本页和当前专题，不当作Unity游戏执行。
