# #1172 拾取终态受益资格测试范围

## 输入与冻结交接

测试分支 `test/pickup-outcome-eligibility-20261117-codex` 基于 `2fc7b4e8`。本轮指定产品为 `a19a59f85baa041c71681732dcde9b57bfc71f8b`，位于 `C:\Users\admin\AppData\Local\Temp\etgm-712-outcome-20261117-codex`；runner 通过显式 `SourceRevision` 从该仓库读取固定提交，未修改产品。

runner 日常默认读取其所在仓库的当前 `src`，`SourceRevision` 默认为空。ParserDirectory 默认遵循现有 Rainbow runner 的相邻 `multiplayer_mod/tools/sync_audit/bin/Debug/net8.0` 约定，隔离 TEMP 树需显式传解析器目录。旧控仍固定 `2fc7b4e842a2b9f19dd7ee3c974685076b4c82db`。

交付路径：新增 `PickupOutcomeEligibilityTests.cs`、`test_pickup_outcome_eligibility.ps1`、本文；维护 `RainbowLootTests.cs` 和 `NpcJailKeyTests.cs` 的接线。测试代码冻结供 Locke 执行。未运行编译、行为或实机；没有测试通过结论，未提交或推送。

## 真实调用链与关键场景

runner 按 AST 投影72个真实产品成员，覆盖主机 `HandlePickupClaim → CommitHostPickup → SendPickupOutcomePacket`、`ReleaseDepartedSeat`、重复 claim 与 `TickSharedPickups` 周期重发、客户端 `HandlePickupRemove → Enqueue/DrainDeferredPickupOutcomes → FinishClientPickupOutcome`、`HandlePickupAck`，以及真实 `ApplySpreadAmmoToTeammate`、codec、包构造、对象登记/移除、会话重置和 sale 延迟移除。所有场景先由真实主机提交生成 outcome，不直接构造客户端 outcome 来代替整链。

| 场景 | 判据 |
| --- | --- |
| 原 winner 领取后显式离局，同 Guid 重入 | 真实 ResetPickupSession 清 grants 后不能再领旧装备；终态仍完成并 ACK |
| 新 Guid 复用旧槽、显式离局队友换槽重入 | 不获旧 spread；实际 GainAmmo 与 reload 接收器观察真实 spread 方法副作用 |
| 原队友、自然断线保留席位 | 提交时保留在 participants 的身份恢复未完成收益；winner 未就绪等待后由 tick 完成，重复包不重授予 |
| 持久化暂失败 | 已完成收益不提前 ACK，后续持久化成功和重复包完成 ACK，主机停止该身份周期重发 |
| sale 与 slot255 | 保留 byte23、floor、合法包形状；真实 sale 延迟链结束后无装备/spread 收益，旧层 sale 不等待旧展示 |
| 缓存和不变字段 | 接收者过滤不改原 winner/slot/packet；重复 claim、周期重发及不同无资格身份复用普通移除包引用 |
| 跨层普通旧终态 | 清层后旧装备和 spread 不应产生收益；此项保留为真实失败暴露，不预判运行通过 |
| 未完成 Hello 的裸 peer | Guid.Empty/slot0 不收初次终态；提交后才接纳的身份不补领旧 spread |

Unity 对象、网络传输、原生装备授予、Gun.GainAmmo/reload、数据库弹药比例、恢复持久化和 sale 动画就绪是明确夹具边界。自然断线通过移除连接并保留 participants 建立输入，不执行完整 DropConnection/Hello/Steam 生命周期；显式释放资格执行真实 ReleaseDepartedSeat。没有新增准入 guard。

## 旧控与失败判读

`-LegacyOutcomeEligibility` 原样投影固定旧提交的 `PickupOutcome`、`CommitHostPickup`、`ReleaseDepartedSeat`、`SendPickupOutcomePacket`，其他成员使用指定产品输入。夹具不引用新版资格字段，也不通过反射判断字段存在性；旧控执行相同业务期望，观察旧装备重复授予及旧 spread 实际增加。

旧控必须 `compileExit=0`、`testExit=1`，有完整 `OUTCOME_ELIGIBILITY checks=... failures=...`、空 error，且同时出现：

- `FAIL explicit leave same Guid rejoin does not regain the old equipment after grant reset`
- `FAIL new Guid reusing a slot does not receive old spread ammo`

runner 逐条核对失败数和汇总一致性，并记录 `negativeControlDetected`；异常、编译失败、缺总结或其他任意非零不算检出。即使负控检出成功，实际状态仍为 FAILED，不转成产品 PASS。实际失败总数待 Locke 回读。

## 静核发现与兼容接线

对固定 `a19a59f8` 的静态检查发现：ClearPickupState 保留 pickupOutcomes，普通终态没有楼层字段校验，Finish 对普通装备与 spread 不检查提交楼层。因此跨层普通终态两场景预期暴露现候选缺口；这是源码推导，未记为运行结果。sale 旧层和 slot255 条件单独记录，不替代普通旧终态。

受益名单的 live peers 分支只检 slot、timeout 和非空 Guid，本身不校验 Hello。追溯写入后，主机连接的非空 participantId 在 Hello 完成协议、内容和席位校验后写入，随后同步登记 participants；裸 ping 分配逻辑不写身份，remote identity 写 remotePlayers。当前未找到未接纳连接满足该组合的可达路径，与独核结论一致，不追加防护。恢复中的旧身份属于保留席位，不能等同新未接纳身份。

Rainbow 传输夹具按包引用记录首次逻辑终态，按同包同接收者记录重复重发，以适应首次提交也走 SendPickupOutcomePacket；原102处 Check 调用原样保留。Jail 只补 participants 字典，原86处 Check 调用原样保留。Sell 现有夹具未改。合入主树时保留 #1170 新 token 用例和计数字段投影，本分支没有合并 main 或回退那些改动。

编辑者已做 PowerShell 语法、C#5 语法、正旧控72成员投影唯一性与简单调用依赖静核，以及既有断言未变检查；未调用编译器或行为程序。未用 WINDOW，未删除旧 BLOCKED 目录，未加入哈希流程。

## 本轮固定输入命令（未执行）

```powershell
$outcomeTests = 'C:\Users\admin\AppData\Local\Temp\etgm-712-outcome-tests-20261117-codex'
$outcomeSource = 'C:\Users\admin\AppData\Local\Temp\etgm-712-outcome-20261117-codex\src'
$outcomeParser = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\sync_audit\bin\Debug\net8.0'
$outcomeRevision = 'a19a59f85baa041c71681732dcde9b57bfc71f8b'
pwsh -NoProfile -File "$outcomeTests\tests\test_pickup_outcome_eligibility.ps1" -SourceDirectory $outcomeSource -SourceRevision $outcomeRevision -ParserDirectory $outcomeParser
pwsh -NoProfile -File "$outcomeTests\tests\test_pickup_outcome_eligibility.ps1" -SourceDirectory $outcomeSource -SourceRevision $outcomeRevision -ParserDirectory $outcomeParser -LegacyOutcomeEligibility
```

每次默认建立唯一 TEMP 输出，保留日志和 result.json，清理仅限当次生成的 projection/exe。测试运行中保持代码冻结；产品若换候选，显式传入新的提交，不把旧固定输入结果归给新候选。
