# #1178 领取后状态回写测试范围

测试树基线：`8e1a6ea3a1d852b55377628518906ec5420e032f`。本轮产品输入固定为 acquired-state 树的 `ba52ab482eb18b447bdbe1280a706702d0822627`，不修改产品源码。编辑阶段仅做 PowerShell/C# 语法解析、AST 抽取和静态检查；编译、当前行为、旧控和原有 mutation 均交 Locke 执行，本文不记录预期为实测通过。未用 WINDOW。

## 实际执行结果

Locke独立执行。首轮当前完整90/0，但PowerShell参数`$Mutation`与循环`$mutation`大小写不敏感同名、强类型参数把表转为String，进入负控调度报ContainsKey错误，mutations=[]、整组FAILED；保原工件，不当整组通过。测试提交`0452c051`仅改循环变量与计数文档后，复验当前90/0、replay-native90/4、overwrite-duplicate90/2，三组编译成功、总结完整、无UNHANDLED，负控exit1，最终runner PASS/failure=null。旧控和NPC未因该脚本错误重复运行。

真旧8e1a6ea3同夹具90/7，四个要求的业务失败成立，另命中容量重试及两处理标记，negativeControlDetected=true/failure=null，旧产品保持FAILED。replay-native四失败是未知结果重播、只重试状态应用、重复枪未知结果隔离及容量重试重跑Pickup；overwrite-duplicate两失败是重复枪弹药被覆盖和满弹重复枪消费，不以任意非零充数。

NPC事务ledger350/0＋adapter178/0=528/0、errors0；full sourceHead7eafd1fb为合入已接受主线后的候选，526源码63PNG18引用，0错103警告。生成物均入口清理，保日志/result；未实机、部署发行。

Acquisition输出在`%TEMP%/etgm-712-acquired-tests-20261117-codex/build/`：首轮`pickup-acquisition-724dbfc25fbc4a33ab71d179d142872e`、真旧`pickup-acquisition-8052b5303b534a9bafa90703fcc382f1`、修后`pickup-acquisition-fc38fae2fdc143faac51ccea8c12bb78`。NPC`%TEMP%/etgm-npc-transactions-4dffa746cc3d4a2caa0497856c2db7a0`，full`etgm1178-build-0648b0ad5c714d1e8883e872b91870c0`。每目录保执行命令及实际结果，不改旧失败。

## 真实入口与夹具边界

- `test_pickup_acquisition.ps1` 编译完整的真实 `EtgMultiplayerPickupAcquisition.cs`，通过 AST 投影真实 `PickupState`、`ApplyPickupState`、`ReconstructMergedVolley` 及相关字段；Acquisition fixture 原 Apply 桩已移除，只有 Harmony 前后观察器用于原有故障注入和计数。
- 原样提取九个原生方法：`GunInventory.AddGunToInventory/CreateGunForAdd`、`PlayerController.GetEquippedWith/ChangeToRandomGun`、`Gun.Pickup/CopyStateFrom`、`ProjectileModule.GetModNumberOfShotsInClip`、`PlayerStats.ApplyStatModifier`、`HealthHaver.SetHealthMaximum`。还提取 Gun 的三个容量/弹匣属性，`ClipCapacity` 只将表达式属性改写成 C#5 getter，保留原表达式。
- `Gun.Initialize` 提取 owner 赋值与 module dictionary/volley 初始化相关语句；`PlayerStats.RecalculateStatsInternal` 提取基础数组、ownerless/passive/active 的属性与生命处理循环、最终属性合并和最大生命变化判断。省略协同、渲染、其他枪属性、UI 等无关分支，不能视为完整游戏执行。
- Unity 实例化/销毁、资产查询、GainAmmo/LoseAmmo 写入、被动添加入口等仍为夹具边界；容量算法来自真实 `CreateGunForAdd` 和属性方法，生命算法来自真实 PlayerStats 语句与 `SetHealthMaximum`，没有硬编码授予结果。生命用例中的受伤通过设置当前生命模拟。
- 恢复路径投影真实 `CreateRecoveryItem/MountRecoveryItem/MountRecoveryGun/RecoveryItemMounted/RequireRecovery`。`NpcTradeAdapterTests.cs` 只追加名为 `acquired` 的可选参数以兼容新 named argument；该桩不承担本票状态语义验证，原断言不改。

## 断言范围

既有 `Run` 与 `ShapeTests` 的 50 项 Check 调用及方法体保持不变，覆盖重复 ID、随机枪、未知结果不重放、状态应用重试、被动/主动、原生回调失败和生命周期失效。原 `State` 输入适配真实结构：保留 ammo=7，明确 flags=1 表示已有物品的精确状态，并携带 active uses，避免把旧精确恢复断言混成全新奖励规则。

新增方法包含 24 处静态 Check 调用，展开循环执行 40 次，加既有 50 次，合计应完成 90 项；实际通过/失败数以执行日志为准：

1. 总弹药倍率 1.5 与弹匣倍率 2 分开设置。相同输入分别走直接原生 Add 和真实 ground Apply → TryAcquire → receipt Apply，检查新枪保留原生计算出的 60 弹药或 20 发弹匣，以及重复收据幂等。
2. 新枪原生加入后回写故障，重试只完成状态应用，保持同一份库存与原生 ammo/clip；已有枪 drop 快照经 ground Apply 再领取仍精确恢复 17/4。
3. 真实 `MountRecoveryGun` 使用三参默认调用，特意以 flags=0 验证 `inventory=true` 仍精确恢复 17/4 及处理标记，不能把所有库存恢复当作新领取。
4. 被动、主动各连续领取两个不同 ID 的 +1 最大生命物品。第一件把生命/上限从 3/3 提到 4/4；模拟受伤到 2，期间无额外属性重算；第二件上限到 5，正确生命为 3。与直接原生链对照，检查第一件处理标记不被旧地面快照清掉，第二次不重复补第一件生命。此断言只针对上限发生变化的链，不声称每次重算都会回血。
5. 被动/主动 ground Apply 可恢复或清除处理标记；真实 create/mount recovery 在原生处理后仍恢复快照标记、库存标记、主动冷却与次数。

## 当前与真实旧控

runner 默认读取自身仓库 `src`，`SourceRevision` 默认空；本轮必须显式传固定候选。`-LegacyAcquiredState` 仅把 Acquisition 全文件与 PickupState 成员切到固定 `8e1a6ea3a1d852b55377628518906ec5420e032f`，不改写旧方法字符串，不改 active 源。同一夹具、同一业务期望；恢复方法仍取本轮输入，其实现不属于本票修改。

旧控必须正常编译、完成 90 项 summary、无 UNHANDLED、退出码与失败行数一致，并至少实际出现以下四个具名业务失败：

- `acquired new gun preserves native ammo capacity result`
- `acquired new gun preserves native clip capacity result`
- `acquired passive second health item does not heal the first item twice`
- `acquired active second health item does not heal the first item twice`

旧控保留 `status=FAILED`、退出 1，只有完整业务失败才设置 `negativeControlDetected=true` 且 `failure=null`。编译失败、缺 summary、异常、缺具名失败均为执行错误，不能拿任意非零算负控成功；实际失败数量须从日志/result.json 回读，本轮未运行，不预报数量。原九个 acquisition mutations 保留；默认当前运行全部，旧控跳过它们。当前只跑基线用 `-SkipMutations`；`-Mutation` 可筛选原有负控，不与 Skip/Legacy 混用。本轮选 `replay-native,overwrite-duplicate`，分别验证失败后不能再次原生领取、重复 ID 不能被收据状态覆盖；不重复跑其他无关 mutations。

## Locke 执行命令（编辑者未执行）

在本测试树根目录，以 PowerShell 7 / NoProfile 执行；Acquisition 自动创建本树 `build/pickup-acquisition-<guid>` 独占输出目录，保留编译日志、行为日志与 result.json，现有清理逻辑仅清本轮生成源码、程序和依赖副本。

```powershell
$candidate = 'C:\Users\admin\AppData\Local\Temp\etgm-712-acquired-state-20261117-codex\src'
$game = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
$revision = 'ba52ab482eb18b447bdbe1280a706702d0822627'
pwsh -NoProfile -File tests/test_pickup_acquisition.ps1 -GameDirectory $game -SourceDirectory $candidate -SourceRevision $revision -Mutation replay-native,overwrite-duplicate
pwsh -NoProfile -File tests/test_pickup_acquisition.ps1 -GameDirectory $game -SourceDirectory $candidate -SourceRevision $revision -LegacyAcquiredState
pwsh -NoProfile -File tests/test_npc_transactions.ps1 -SourceDirectory $candidate -NoMutations
```

Npc 现役 runner 不支持 revision 参数，执行者须使用已冻结且无后续修改的候选输入，或主整合后的对应源码；它从 runner 仓库取本次维护的测试 fixture。Npc baseline 为兼容回归，不替代 Acquisition 的真实 Apply 行为验证。执行后分别报告当前 90 项、所选两个 mutations、真实旧控失败明细与 `failure`、Npc 各 summary；有失败保留原结果，不覆写为通过。
