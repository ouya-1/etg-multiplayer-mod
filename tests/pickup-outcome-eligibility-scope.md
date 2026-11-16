# #1172 拾取终态受益资格测试范围

## 输入与冻结交接

测试分支 `test/pickup-outcome-eligibility-20261117-codex` 基于 `2fc7b4e8`。本轮指定产品为 `a19a59f85baa041c71681732dcde9b57bfc71f8b`，位于 `C:\Users\admin\AppData\Local\Temp\etgm-712-outcome-20261117-codex`；runner 通过显式 `SourceRevision` 从该仓库读取固定提交，未修改产品。

runner 日常默认读取其所在仓库的当前 `src`，`SourceRevision` 默认为空。ParserDirectory 默认遵循现有 Rainbow runner 的相邻 `multiplayer_mod/tools/sync_audit/bin/Debug/net8.0` 约定，隔离 TEMP 树需显式传解析器目录。旧控仍固定 `2fc7b4e842a2b9f19dd7ee3c974685076b4c82db`。

初版测试提交 `1fe20c46` 包含 `PickupOutcomeEligibilityTests.cs`、`test_pickup_outcome_eligibility.ps1`、本文，以及 `RainbowLootTests.cs` 和 `NpcJailKeyTests.cs` 的接线。此次修正只改 Outcome 用例与本文，runner、产品和其他夹具保持原样。修正后重新冻结交 Locke；编辑者未运行编译、行为或实机，修正版没有测试通过结论。

跨层假设修正版为 `6e353473`。后续 S1 清物小补单独提交，不改其既有断言：同 Guid 显式离局重入后，先经真实 TrackPickup 登记一个可见地面副本，再接无资格 slot255 包，新增三项检查分别确认接包前对象/索引存在、接包后 netPickupsById 与 netPickupsByObject 注销、同一对象 destroyed/active 状态及 outcome 引用释放。销毁与显隐观察仍属于夹具对象边界，不宣称 Unity 原生销毁实测。增补前未发现相关 runner、编译器或测试进程；版本与旧结果分开保留，仅交 Locke 重跑受影响当前用例集及必要旧控。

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
| 跨层未完成领取 | A：自然断线保留 participants 身份，真实 ClearPickupState 后进入新层，仍收原包并完成原装备/spread；B：真实 ReleaseDepartedSeat 后清层，同 Guid 或新 Guid 重入，装备/spread 均收 slot255 终态、无旧收益且 ACK 停重发 |
| 未完成 Hello 的裸 peer | Guid.Empty/slot0 不收初次终态；提交后才接纳的身份不补领旧 spread |

Unity 对象、网络传输、原生装备授予、Gun.GainAmmo/reload、数据库弹药比例、恢复持久化和 sale 动画就绪是明确夹具边界。自然断线通过移除连接并保留 participants 建立输入，不执行完整 DropConnection/Hello/Steam 生命周期；显式释放资格执行真实 ReleaseDepartedSeat。没有新增准入 guard。

## 旧控与失败判读

`-LegacyOutcomeEligibility` 原样投影固定旧提交的 `PickupOutcome`、`CommitHostPickup`、`ReleaseDepartedSeat`、`SendPickupOutcomePacket`，其他成员使用指定产品输入。夹具不引用新版资格字段，也不通过反射判断字段存在性；旧控执行相同业务期望，观察旧装备重复授予及旧 spread 实际增加。

旧控必须 `compileExit=0`、`testExit=1`，有完整 `OUTCOME_ELIGIBILITY checks=... failures=...`、空 error，且同时出现：

- `FAIL explicit leave same Guid rejoin does not regain the old equipment after grant reset`
- `FAIL new Guid reusing a slot does not receive old spread ammo`

runner 逐条核对失败数和汇总一致性，并记录 `negativeControlDetected`；异常、编译失败、缺总结或其他任意非零不算检出。即使负控检出成功，实际状态仍为 FAILED，不转成产品 PASS。实际失败总数待 Locke 回读。

## 静核发现与兼容接线

Locke 已确认初版 `1fe20c46` 当前产品运行出现两项跨层失败，旧控尚未执行。原 `OldFloorOrdinaryOutcome` 把仍在 participants、已获资格但尚未完成的收益判成跨层无资格，属于错误测试假设。保留初次失败记录，不将它改记通过，也不据此要求产品退役这些收益；此前将其称为产品缺口的静态判断撤回。

修正版将旧用例改为 `CrossFloorEligibility`：A 自然断线保留身份、清层后继续发送原包，未就绪 winner 等待后完成领取，spread 队友恢复原收益，重复包不重授予；B 先真实 `ReleaseDepartedSeat` 再清层和重新接纳，覆盖同 Guid/新 Guid 与装备/spread 四种组合，断言 slot255、无收益、保留原 winner 包及 ACK。跨层本身不取消 A 的身份资格；B 的资格失效来自显式离局。固定 `a19a59f8` 产品保持不变，正控及固定旧控均需用修正版重新运行，结果由 Locke 另记。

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

## 实际执行

Locke独立执行，产品固定`a19a59f8`。初版`1fe20c46`当前78/2，失败来自错误要求保留身份跨层退休收益，保原工件，不认作产品缺陷。修正A/B的`6e353473`当前121/0、真旧121/13；新增真实地面副本清物的`ad78eaf8`最终当前124/0、真旧124/14。各compile0，当前test0/旧test1，完整总结、error=null。最终14条具名失败均已逐项回读，不把任意非零当检出。

旧清物失败是winner包使Acquire桩执行、同一对象未销毁，双索引注销和outcome引用释放仍成立；“重复终态后无收益”失败是第一次重入已多领造成累计值超限，不代表每个重包都继续领取。新Guid跨层装备仅包形状失败，未领原winner装备。自然保席跨层、sale和ACK保留通过。

最终输出`%TEMP%/etgm1172-outcome-current-r3-d960daf9a4f24af9a94d56678c582510`与`etgm1172-outcome-legacy-r3-9bfd7416c1c1452da92cb85d4de05627`；初错测`etgm1172-outcome-current-62fbd1d64d9b4610a41d76eaf5ddc3e1`，r2分别`etgm1172-outcome-current-r2-ec88652ea00c4333be2261910e047156`、`etgm1172-outcome-legacy-r2-c0a2ab8c19aa41c59f22e402bd8398ff`。生成物已入口清理，保result/log。

合入main及测试后的相关回归：Rainbow448/0（token42/0、owner89/0、personal77/0）、Jail22case92/0、Sell116/0，均compile/test0。首次输出分别`etgm1172-rainbow-966557837db447da9636d3ff440951f5`、`etgm-npc-jail-key-tests-d5f10dc7a5494b04bfbe7b8dbe030e98`、`etgm-sell-presentation-2323c6f508924d6c9b39ba58b818c6eb`。执行者因交接误解又运行一次，输入未变，重复结果不增加覆盖；目录分别`etgm1172-merged-rainbow-8047b825eadb4b0081ff3c7e89e67d10`、`etgm-npc-jail-key-tests-d346446c37614343ba8ff86eed66b7c9`、`etgm-sell-presentation-d8884ed7879a4ebfb5286c895e6fa0d1`，保记录不继续重跑。

完整候选编译`etgm1172-build-4f65ab4e39cc436e96e383df8c41cd2c`，526源63PNG18refs、0错103警告，sourceHead为a19，不冒最终整合编译。未实机、WINDOW、部署发行。

最后与#1174合并的`8e1a6ea3`一次完整编译通过，526源63PNG18refs、0错103警告，输出`%TEMP%/etgm-final-integration-build-fc875d04dde1430182f35a7c5e8547d1/result.json`。该组合已含#1170/#1171/#1172/#1174源码，生成物已清；不含后续#1176退役候选，不据此代后续修改编译。
