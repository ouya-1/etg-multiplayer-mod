# #917 / #918 / #919 三项窄修离线结果

2026-11-14。产品提交`1758d93d`；正常融合main `114a314f`后候选`20155214`，wire255/compat274/0.274.0不变。原正式0.271.0未替换，无游戏/Steam/资源/存档操作。

## 实现

- #917：真实Shoot Down/Hold单分支发射，消费Down后正常长按；释放Up不被冷却挡住，保SuppressThisClick与UI ConsumeAll语义。原0.2秒、灰弹197与主机非致死结算不改。raw IsPressed仅清抑制、不用于射击。
- #918：只在真实Falling的坑收尾，恢复TileMap时同置Others=true，早于倒地快照；非坑/替换对象原快照不改。
- #919：两处已有owned camera lease释放中，StartTracking脱离ManualControl条件，修原生OnDestroy先关manual后漏tracking；不新加所有权结构。现有“同位置接管”理论边界注明不扩guard。

## 实际执行

| 检查 | 结果/范围 |
|---|---|
| 幽灵源码合同 | 5组/22实际源码负控通过，纯静态 |
| 幽灵实际Tick C#5切片 | candidate12/0；旧入口baseline5/7；GetButton负控7/5；raw负控10/2；各compiler0，负控运行exit1按预期，外层0 |
| 坑/镜头实际方法切片 | 13场景候选13/0；漏Others负控10/3；旧嵌套Tracking负控11/2，各compile0/受控负控exit1，外层0 |
| 初始组合完整编译 | 466源/63PNG/18refs、compiler0、100警告；只编译，不保DLL |
| 融合main274完整编译 | 467源/63PNG/18refs、compiler0、100警告；只编译，scratch已由现役工具清理 |

输入调用均PS7 `-NoProfile`，Python `-I -B`。候选读取明确`SourceDirectory`，未用主树源码替代隔离候选。完整编译使用现役`tools/build_review_candidate.ps1`：compiler正常EXITED，结果不代Unity执行。静态核与命令执行分工：独立入口核确认旧缺陷并反驳raw方案，后又核实际patch未见新确定缺陷；坑/镜头独立核确认最小hunk，并读真实候选hunk、两测试和result/stdout，确认候选13/0及负控3/2失败与限定范围一致，不是独立重跑或整票ready。

最小证据目录（TEMP，自有）：
- `etgm917-input-r1-20261114/result.json`（12类受控检查及实际旧入口/负控结果）。
- `etgm918-919-behavior-r1-20261114/result.json`、`stdout.txt`（13场景和两组负控）。
- `etgm917-919-build-r1-20261114/result.json`、`etgm917-919-build-main274-20261114/result.json`。

## 不扩大验收

幽灵stub仅单Hold、无原生输入队列/过期和真实设备/UI采样；Accept/Send只是记录输出，未测网络、真实弹体或伤害。坑测试执行真实Recover/Protect、镜头执行真实Tick；Clear只取release块，救起仅回写保存碰撞值，**不代表完整Restore/Clear生命周期**。位置/flags/速度、非坑false、savedManual/异位置/intro接管有受控场景，但替换对象完整原生、实际接弹/LOS与死后步行镜头未验。旧#413 A3等证据保留、不重写。

#917/#918/#919各**0/2（本轮+0）**，总#916 **0/8（+0）**。静态/离线/构建不代玩家原验收；实机未验，未使用WINDOW，不倒填N/T。PR合入后按项目口径可行政关子票，须保这些未勾/缺证；总表不关。
