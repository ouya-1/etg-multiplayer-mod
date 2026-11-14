# #977 神龛结果发送回归与身份边界

本轮在 `629b62a0` 上修正发送时序。`PublishShrineDecision` 只保留事务状态及空结果，状态立即发送；主机实际创建箱子之后，`RefreshShrineChestDeliveries` 才装入完整51字节结果。完成后的重复请求继续复用已保留的结果，传入的null不清空或覆盖它。

不新增opcode，也不需要新增公共接线。现有Mod调用 `ShrineRules.IsUseShape`、现有结果分派及 `ReadUse` 已覆盖新格式。旧32字节结果构造已删除，之前建议的Flush结果长度门不再必要。

## 请求者离开后的边界

已完成的箱结果属于当前楼层的世界实体。51字节结果通过当前主机身份及既有会话/楼层收包通道接收；包内原请求者slot/binding/txn作为稳定的事务去重键，不要求原请求者仍在线。接收者从完整结果创建箱子，无须等待原请求者的状态ACK。

该规则只适用于主机已经生成并保存的世界箱结果。原事务收件人身份保持不变；晚加入或新连接收到的仅是世界结果，不继承原请求者的个人收益授权、成本执行或付款结算。已物化记录仍去重，换层/新会话按既有台账生命周期清理；原有已绑定神龛实例的替换限制保留。它不证明原请求者离开前尚未完成的交易能够继续执行，也不扩大MirrorController.Start的验收范围。

## 本轮定向执行

在测试工作树、PowerShell 7、禁profile下执行。目录必须是新的独占TEMP目录。

```powershell
$source = 'C:\Users\admin\AppData\Local\Temp\etgm-977-20261115\src'
$core = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\BepInEx\core'
pwsh -NoLogo -NoProfile -File tests/test_shrine_transactions.ps1 -Source $source -BepInExCore $core -Out "$env:TEMP\etgm977-sender-20261115-candidate-r2" -ChestSenderOnly
pwsh -NoLogo -NoProfile -File tests/test_shrine_transactions.ps1 -Source $source -BepInExCore $core -Out "$env:TEMP\etgm977-sender-20261115-old-relay-r2" -ChestSenderOnly -Mutation PrematureChestRelay
```

| 执行 | 编译退出 | 测试退出 | 脚本退出 | 用例/失败 |
|---|---:|---:|---:|---:|
| 候选 | 0 | 0 | 0 | 3/0 |
| 恢复修前32字节构造 | 0 | 1 | 0（预期负控成立） | 3/3 |

用例检查实际 `TrySendWorldPacketToPeer` 调用记录：生成前只发状态；所有发送的0x96结果均为51字节且通过shape；完成后重复发布保持原结果对象、重发不再造箱；晚加入只收到合法世界结果。负控在测试副本恢复原 `BuildUse(...UseOutcomeRelay...)` 构造并真实执行，三项分别因早发、非法发送包、晚加入路径中的初始非法包失败，不靠源码文本断言。

初次定向候选3/1记录保留：测试误把Beholster配方投递也计入“世界箱投递总数”，已改为定位非空箱结果；未改产品来迁就该断言。最终正负控及首轮输出均通过属主、路径、重解析点和活跃消费者检查，生成源码/引用程序集/exe已清理，仅留compile.log、test.log和result.json。不触碰local。

本轮未重跑此前221项、三类旧负控、原生IL或完整产品编译；新增三项已接入默认套件，由独立执行者在整合树验证。Unity、原生创建与网络边界仍为夹具替身；实机未验，未用WINDOW。
