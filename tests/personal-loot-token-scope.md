# #712 个人奖励 token 碰撞回归范围

## 候选与交接

- 测试基线 `2fc7b4e8`，分支 `test/712-token-20261117-codex`。
- 隔离测试树：`C:\Users\admin\AppData\Local\Temp\etgm-712-token-tests-20261117-codex`。
- 产品输入：`C:\Users\admin\AppData\Local\Temp\etgm-712-tests-20261116-codex\src`，由主维护。
- 测试作者只修改 `RainbowLootTests.cs`、`test_rainbow_loot.ps1`、`test_npc_jail_key.ps1`、`PedestalTests.cs` 与本文，不改产品源码。测试提交 `28db6e16` 已正常合入产品候选；编译和行为由 Locke 独立执行，作者未运行。

## 实际方法与断言

Rainbow runner 新增真实字段 `personalLootSequence` 和真实方法 `BossPedestalContentsPostfix` 的 AST 投影，原 `RegisterPersonalWorldLoot`、`MaterializePersonalLoot`、`BackfillPersonalLootForLateJoins`、`ClearWorldLootState` 及抽样方法继续来自产品源码。基座夹具补充 contents、variant、房间与原生基座引用；variant 查找、对象创建、位置、数据库及传输仍是夹具边界。

| 输入场景 | 业务期望 |
| --- | --- |
| world、boss地面、pedestal 各自两个同 ID、同半格不同对象 | 两模板各有 token 和独立缓存字典，各身份各获两份；不要求两次抽取结果不同 |
| 已成功登记的同一地面对象或同一基座再次回调 | 不增加序号、模板、发布、工厂调用或 netId |
| 晚加入者 | 填充两个既有 token 的槽位缓存，不新建奖励 token 或递增序号 |
| 工厂失败与后续补发 | 保留同一模板、token、缓存和抽取 pickupId，恢复后每身份获一份，完成后补发幂等 |
| 跨层清理 | 真实 ClearPickupState 调用 ClearWorldLootState，将序号与模板/缓存/基座登记清空；下一层相同位置同 ID 的新对象从序号1开始，楼层不同使 token 不同 |
| world、pedestal、boss地面、pedestal 交错 | 共用同一序号1至4，两基座与地面各保留缓存及份额 |

失败补发中的“同 ID”指缓存中的物品 `pickupId`；并未要求失败工厂尝试复用 `netId`。slot/token 缓存仍按槽位工作，不扩为跨槽失败抽取结果保持。普通随机抽样允许不同奖励碰巧抽到同一物品，断言检验独立 token/字典与份额，不检验必然不同的抽样结果。

保留原 Rainbow/owner 全部 102 处静态 Check 调用标签；静态调用数不等于运行断言数，不作为验收结果。Pedestal 仅移除已退役的模板 `floor=2` 初始化，其余 floor 字段不动。Jail runner 仅新增计数字段投影，不改 Jail 行为。旧 Pedestal runner 的哈希流程未修改、未运行。

## 真实旧控

`-LegacyRewardToken` 固定读取 `2fc7b4e842a2b9f19dd7ee3c974685076b4c82db:src/EtgMultiplayerWorldLoot.cs`，按 AST 抽取原 `PersonalLootTemplate`、`RegisterPersonalWorldLoot`、`BossPedestalContentsPostfix`。保留旧模板的 floor 字段及最终 owner 记账字段，让两个旧构造方法原样执行；不修改旧方法字符串，不改 active 产品。计数声明和清理来自候选，旧构造方法不会递增它，因此相同业务期望应产生具名失败。

`LegacyOwnerTracking` 保持原来源与夹具字段观察适配；若两个旧控同时启用，owner 旧模板优先，旧 token 两构造方法仍有 floor 可用。通常分别执行两种旧控以便归因。`WithLegacyPersonalLootFailure` 原 AST 定位仍保留。

token 旧控需成功编译并执行至 `REWARD_TOKEN` 和 `SUMMARY`，核对实际 `FAIL reward token ...`、非零 testExit 与空 error，例如：

- `distinct same-half-cell same-item objects have independent tokens and caches`
- `new floor changes the draw token after sequence reset at the same position`
- `reward token ground and two interleaved pedestals share one monotonic authoring sequence`

以上前两条分别带 world/boss/pedestal 标签。不得以任意非零、编译错误、异常或缺总结充当旧控检出成功；失败条数待实际输出回读，不预报。runner 保留 FAILED 状态，不将负控失败转换为产品 PASS。

## 静核与执行入口

编辑者已完成两个 PowerShell runner 语法解析、C# 5 当前/旧owner预处理分支语法、四种模式的66成员投影唯一性及语法检查，旧失败注入 AST 在各模式均唯一；`git diff --check` 通过。这些检查未调用编译器或测试程序。

交执行者的正控与 token 旧控命令如下；使用各自全新 TEMP 输出目录，运行中测试文件保持冻结。

```powershell
$tokenTests = 'C:\Users\admin\AppData\Local\Temp\etgm-712-token-tests-20261117-codex'
$tokenSource = 'C:\Users\admin\AppData\Local\Temp\etgm-712-tests-20261116-codex\src'
$tokenParser = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\sync_audit\bin\Debug\net8.0'
pwsh -NoProfile -File "$tokenTests\tests\test_rainbow_loot.ps1" -SourceDirectory $tokenSource -ParserDirectory $tokenParser -OutputDirectory (Join-Path $env:TEMP ('etgm712-token-current-' + [guid]::NewGuid().ToString('N')))
pwsh -NoProfile -File "$tokenTests\tests\test_rainbow_loot.ps1" -SourceDirectory $tokenSource -ParserDirectory $tokenParser -LegacyRewardToken -OutputDirectory (Join-Path $env:TEMP ('etgm712-token-legacy-' + [guid]::NewGuid().ToString('N')))
```

Jail runner 的 `SourceDirectory` 接受仓库根，与 Rainbow 接受 src 不同；按执行者已有 GameDirectory/DecompiledRoot 输入运行，本轮仅补其产品字段依赖。未使用 WINDOW；未删除旧 BLOCKED 目录。旧 outcome 重放、完整防二领、Unity、Steam、基座原生显示、真实多人及全流程均不在本次验收范围。

## #1170 实际执行

产品提交 `0e17854c`，测试合并 `b2c3f154`；Locke独立执行当前448/0、固定旧控448/17，均成功编译、完整总结、error=null。新token42/0与42/17，原个人77/0、owner89/0均保持。17项均属token；三类“重复登记不消耗序号”组合断言也检查缓存总数，旧失败是先前两个实例共用一个缓存的后果，不据此声称旧对象去重失效。不同独立抽取仍允许同物。

Jail22case/92checks/0失败/0infra。完整产品526源码/63PNG/18引用，编译0错103警告。模型编译当前/旧控各30警告，Jail51警告；这些不是实机验收。

输出根均为`%TEMP%`：当前`etgm1170-token-current-aea960bc676f44d995a07c07c9922e24`、旧控`etgm1170-token-legacy-c986f7df9b93452db8e22e94d0b9b9ef`、Jail`etgm-npc-jail-key-tests-57dbf1a57b5f4fc6956b38e0fdb351df`、full`etgm1170-build-5a37b57499d9495192f213dc978ff0de`。各保result/编译与运行日志，实际命令在当前目录execution.json；生成源/二进制由入口删除，旧清理拒绝未重试。
