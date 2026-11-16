# #533 / #524 离线测试范围

状态：测试源码交接冻结；仅做语法静核，未编译、未执行，不能作为验收通过。测试树基线 e82da760；产品持有上报目标为 838333159ea402e0fec0bce5afe87a05ffbc2a85。产品树随后合入 #1178 的外域变化不改变目标方法；执行记录以 runner 输出的实际 productCommit 和 productSourceStatus 为准。

## 最小交付拆分

1. 本树五文件：`RewardPassiveTests.cs`、`CloverGenerationTests.cs`、`TeamCloverTests.cs`、`test_clover_generation.ps1` 和本说明。复用现 runner 的 `RewardPassives` 分组，无新增 runner。抽取三种被动的真实 Pickup/Drop/OnDestroy、PassiveItem 两种查旗方法和基类 OnDestroy、PlayerController RemovePassiveItemAt/RemoveAllPassiveItems；验证产品持有上报、包边界、合法连接/绑定归属、序号、释放与重置后的 Peer 三位状态。
2. Mencius 在独立 consumer-tests 树负责三个原生消费者的 IL/Harmony 和 HandleCloverReport→helper 链。本树不编写、不执行、不声明该部分覆盖，也不等其完成才冻结。
3. 交 Locke 编译执行本专项当前候选、旧 bag producer 负控与 Clover 两个正常回归；本工作者不执行。语法解析不等于编译，缺依赖由执行者反馈。

## 负控分别记账

- `reward-candidate`：只运行本次新增的持有上报组，不运行旧 Clover 生成场景。
- `reward-legacy-bag-producer`：仅把 PublishCloverReport 换成真实 7f278d3d4d386f1352c383383960c74cf2783aaf 的版本，其他代码仍用当前候选。必须产生 `reward-bag-destroy-without-live-inventory-reports-clear` 和 `reward-bag-restored-last-drop-reports-clear` 两个具名失败；编译错误、异常退出不能算有效负控。
- 消费缺失负控属于 Mencius 的专项，不能与本树旧 producer 混为同一旧版本结论。旧 Clover 已结束的无变化负控不重跑、不计为 #533/#524 新功能。

## 真实与替身边界

原生 BankBagItem.OnDestroy 先调用基类，基类清 m_owner，派生随后提前返回的残旗行为保留，包括原生伤害/挂件注销遗漏。销毁后原生旗仍真是复现条件；当前修复仅约束客机 producer 的 bag bit 为 native flag 且本人库存内活 BankBagItem、Owner 本人。本树不验证主机本机 OR/offline。死亡用例仅证明 IsDead 标志不阻断保留库存的报告，不代表完整死亡流程。

Unity 对象、基类 Pickup/Drop、附件/UI/伤害端点、连接建立与 SendWorldPacket 均为替身。CallerDrop 明确模拟 PlayerController 调用者先移出库存、再调用真实派生 Drop；库存移除不放在基类 Drop 桩。挂件/伤害只观察注册和注销，不执行图形或受伤撒币。Destroy 同步触发真实派生 OnDestroy；不声明 Unity 帧末调度得到覆盖。恢复使用真实 RemoveAllPassiveItems 后同 player 重新 Pickup 的序列，不执行整个 ApplyRecoveryInventory。

接收投影保留真实 HandleClientWorldPacket 的合法连接、席位、恢复/readiness 和绑定归属判定及 HandleCloverReport 调用。包形状/序号和 ScopeRun 注册使用实际产品逻辑；发送捕获内包，未执行 WrapWorldPacket/WrapWithScope 或完整外层封套接收。外层协议合同不在此重复证明，不声称真实网络接包或跨层传送通过。

死亡标志、心跳、其他 owner 和清零路径均核动作前后报告数量及序号，不能读取旧 LatestReport 当作新报告。bag 清零前先将 7/4 持有态送入主机并确认，再核清零报告的接收序号，避免从空状态开始的假阳性。

不新增身份哈希；旧 Clover 的 ComputeGenAuthSha256 是产品生成权威算法，保留。旧 sync_implementation 身份 SHA 入口不执行。无实机、Steam、性能、帧序或 WINDOW 结论。

## 交 Locke 的执行命令

在本测试树运行，结果路径应选择尚不存在的文件。runner 使用独占 TEMP 目录，结束按现有所有权/重解析点/活跃进程检查清理临时源码和可执行文件，结果写到指定目录外路径。这些命令尚未执行。

```powershell
pwsh -NoProfile -File tests/test_clover_generation.ps1 -ProductRoot 'C:\Users\admin\AppData\Local\Temp\etgm-712-reward-passives-20261117-codex' -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -ResultPath "$env:TEMP\reward-passives-producer-results.json" -Suite RewardPassives

pwsh -NoProfile -File tests/test_clover_generation.ps1 -ProductRoot 'C:\Users\admin\AppData\Local\Temp\etgm-712-reward-passives-20261117-codex' -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -ResultPath "$env:TEMP\reward-passives-clover-candidates.json" -Suite All -CandidateOnly
```

默认 `-Suite All` 不传 CandidateOnly 仍保留原九变体；本轮不安排其旧负控。专项不传 CandidateOnly 才会同时执行本次新增的旧 bag producer 负控。

## 实际执行

Locke执行，测试de4f5491，产品整合头5a83347（目标六文件相对83833315无差异）。当前75/0、真实旧PublishCloverReport（7f278d3d）75/8，compile0、exit分别0/1、error=null；输出`%TEMP%/etgm533-524-producer-aba9789a25604f089115be200d4b54ca`保result/console/execution。旧8失败含销毁/重建后最后Drop的本端报告与主机清零、周期重报/其他owner；末两序号组合断言因陈旧bag位不为零失败，不表明旧序号算法失效。

既有Clover仅正常candidate42/0、team-candidate107/0，两组compile/exit0、error=null，输出`%TEMP%/etgm533-524-clover-candidates-4616e57ddfe44a41830d2e8dcd54afe5`；没有重跑旧九变体负控。生成源码/程序/依赖副本按入口清理，轻量完整日志保留。此前主控对protected提取的提醒来自旧版，de4f5491实际已包含protected，没有相应执行失败。

83833315现役PlanOnly和full分别为`%TEMP%/etgm533-524-plan-48f0761b1c494be5bdddbc85c6f6b746`、`etgm533-524-build-7f0b5bcd5a594312ad0c8b19bfef5f7f`，均ok/exit0；PlanOnly未调用编译器，full526源63PNG18refs0错103警告。之前7f full保留在`etgm533-524-build-fc06148af6e840a28ea455b266e65a8b`，不冒bag生产者修订后证据。未实机、WINDOW、部署或发行，316仅源码兼容候选。

含已合1178与两套测试的最终5a83347又完成一次full，526源63PNG18refs0错103警告、ok=true，输出`%TEMP%/etgm533-524-final-build-113a45163fe94f1a922c559b58bb4a67`，生成物已清。新增整合源码使该次full必要，未重复PlanOnly或已结束行为检查。Popper实际回读producer/Clover，Jason实际回读consumer，结论仅S1/S2源码/离线。
