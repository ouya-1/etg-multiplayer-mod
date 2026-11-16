# #533 / #524 奖励被动 consumer 局部测试

测试树基线 `cb14ef387c60a5883554a2ef110e7688af831848`；本轮产品输入为 reward-passives 树 `838333159ea402e0fec0bce5afe87a05ffbc2a85`。已只读核对该提交至产品树 `940f38fb` 的 Clover/WorldLoot 无差异。只新增本 scope、`RewardPassiveConsumerTests.cs`、`test_reward_passive_consumers.ps1`，不改产品或 Feynman 测试树。

## 真实代码与边界

runner 通过 AST 抽取真实 `WorldRewardPassiveFlag`、`WorldRewardPassiveTranspiler`、`HandleCloverReport`、持有位/协议常量、Peer 所需字段和 timeout。测试构造完整12字节报告，直接调用真实接收方法，随后执行消费者。Peer、角色和本地持有表为受控输入；发送端持有生命周期、外层包验证、origin/连接合法性由 Feynman 独立 suite 负责，此套不声称覆盖它们。

原生片段运行时从游戏目录的反编译源读取，不提交反编译原文：

- `Dungeonator.RoomHandler.HandleRoomClearReward`：方法开头至 `float num4` 所在 `if (flag2)` 结束，保留全部前置返回、普通奖励概率、Chamber、早箱条件及 `num4 *= 2f; Max(0.5f, num4); Random.value`。片段尾只增加结果观察字段，省略后续生成、音效和最终通知。`InformRoomCleared` 在此仅记录无奖励出口，不执行 Primary-only 积累或协同。
- `AIActor.HandleLootPinata`：方法开头至 `AdditionalSimpleItemDrops` 之前，保留路线限制、Boss/非Boss条件、普通币与元货币计算、额外币/黑化币、Hollow归零、两个BankBag条件和 stat30逐人舍入。普通币 `GetCurrencyToDrop` 与元货币 `SpawnCurrency` 是独立记录出口，后续散射/物理/渲染不进入。一个非末尾 named argument 仅移除标签以适配 C#5，实参次序不变。
- 原 `PassiveItem.IsFlagSetAtAll/IsFlagSetForCharacter` 原样提取；测试输入设置本地计数表，不重造持有OR算法。

两个片段分别放在同名 `Dungeonator.RoomHandler`、`AIActor` 模型的方法中，真正安装产品 Harmony transpiler 后调用，因此 `__originalMethod.DeclaringType` 与产品目标匹配。Unity对象、资产、位置、随机输入、属性 getter、加权黑化币选择及记录出口是 stub；随机队列记录调用次数，空队列视为异常。CLR片段不是完整原生方法、Unity或网络运行，不证明挂件、本人受伤掉钱、通用币账本或完整奖励生成。

`DoAmmoClipCheck` 桩固定返回 false 且不消耗随机数；Room 的两次 draw 仅指夹具内奖励概率与类型选择，不能代表完整原生清房 RNG 次数。

## 检查内容

- 实际 `Assembly-CSharp.dll` 用 Cecil 只读检查：戒指目标1处、BankBag目标2处，均要求 `ldtoken → Type.GetTypeFromHandle → PassiveItem.IsFlagSetAtAll`；Room的Chamber调用单独计数。
- 将实际IL映射成 `CodeInstruction` 后调用同一产品 transpiler，核只改三个目标operand，指令数/opcode和非目标operand保持，Chamber调用不替换。此映射用于结构检查，不把原程序集装入游戏执行；行为由上述原文片段与真实Harmony负责。
- Room覆盖远端独持的下限0.5和高于下限时×2、本地/多远端/多份只一次、无关位、更新报告清旗；保总概率、无单件表、Prevent、Boss旁路以及Chamber原判据。
- Boss/非Boss各覆盖真实报告后普通币×2、元货币不翻倍、多持有人只一次、先翻倍再逐人舍入、Hollow与ghost、清旗及本地持有。另保非Boss伤害/币资格、额外/黑化币、Boss路线/BossRush/其他Boss和入口排除。
- 消费者会话/角色、timeout、recovery、transport recovery、未分slot分别验证回到本地原生判断；不借这些受控输入宣称外层来源验证已测。

## 正控、负控与执行

默认源为 runner 仓库 `src`，`SourceRevision` 默认空。本轮显式指定候选。`-WithoutConsumers` 只不安装两个消费者补丁，报文接收、真实原生片段、IL静态检查和业务期望完全相同；不是伪造旧算法，也不称为整个旧产品回放。

负控必须编译成功、所有方法完成、summary `completed=1`、`errors=0`，并实际出现以下具名业务失败：

- `room remote ring preserves native half minimum`
- `boss remote bag doubles ordinary coins once`
- `nonboss remote bag doubles ordinary coins once`

退出1、`status=FAILED`、`negativeControlDetected=true`、`failure=null` 才表示有效的去消费者负控。异常、编译错误、缺summary或缺目标失败均不能算负控成功；实际计数由 Locke 回读，不预填失败数。

## 实际执行

Locke执行、Jason独立回读。首轮测试74716f4d编译参数混合分隔符，csc报product.cs/native.cs找不到，未执行行为；保留`build/reward-passive-consumers-2d042899556c44ef9888d8a02087ddf5`失败。4bb43ad4统一Join-Path，同时修opcode值快照（旧输入/输出共享CodeInstruction，不能自比较），不改业务期望。

修后当前58/0/errors0/completed1，去消费者58/9/errors0/completed1，编译均成功且0警告；当前runner0，负runner1、negativeControlDetected=true/failure=null。两目录为本测试树`%TEMP%/etgm-712-passive-consumer-tests-20261117-codex/build/`下`reward-passive-consumers-79e6e90a695d4fbeb91ff7ccc550fa84`与`reward-passive-consumers-cee064bc3e8b46dfba3bc5a7a33b8cfc`。源固定83833315，生成物已入口清理，保完整日志/result/命令。

9失败包括戒指比例2项、Boss袋3项、非Boss袋4项；Hollow ghost/stat30/额外黑化币组合断言失败均由缺袋翻倍导致，不代表原生门或舍入出错。三必需业务FAIL齐，负控仍FAILED。真实IL1+2锚点、operand替换/Chamber不改及Harmony切片实际执行；不把两次受控Random读取当完整原生RNG次数。producer与整票S2另由相应工件支撑。

编辑者仅解析 PowerShell/C# 语法和静核抽取依赖，未编译、未执行行为，未用 WINDOW。Locke 在测试树根目录执行，每次自动创建独占 `build/reward-passive-consumers-<guid>`，保留 compile.log、behavior.log、result.json；生成源、程序和依赖副本按 runner 的路径/归属/活跃消费者检查清理，不触碰旧结果。

```powershell
$candidate = 'C:\Users\admin\AppData\Local\Temp\etgm-712-reward-passives-20261117-codex\src'
$game = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
$revision = '838333159ea402e0fec0bce5afe87a05ffbc2a85'
pwsh -NoProfile -File tests/test_reward_passive_consumers.ps1 -GameDirectory $game -SourceDirectory $candidate -SourceRevision $revision
pwsh -NoProfile -File tests/test_reward_passive_consumers.ps1 -GameDirectory $game -SourceDirectory $candidate -SourceRevision $revision -WithoutConsumers
```
