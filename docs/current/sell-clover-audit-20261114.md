# Sell Creep 与七叶草箱子审查

2026-11-14，基线 `a72a272b`（源码282）。任务是围绕两项玩家反馈审查项目调用链，有把握的缺陷修复并提交Issue/PR。正式插件及发行271未动；本轮不做实机。审查包括生成/存档输入、随机隔离、箱体身份与开箱、个人奖励、携带/神龛、主动丢弃、拾取请求/回执/销售与毁物退休，不声称全项目功能已经验收。

## PR交付

[PR980](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/980)已合入main（`d9107e0f`），#973/#974/#975已按规则关闭；各S1/S2限定离线判据完成，2/3（本轮+2），R1实机未验不勾。关闭表示源码已合入，不代实机验收，不关闭#10总表。

| Issue | 确认原因与改动 | 边界 |
|---|---|---|
| [#973](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/973) 卖枪返还 | 原生销售格是`PIT + fallingPrevented`；客机掉落只准FLOOR，拒收后重新入包。接纳原生可落地的防坠落坑；主机创建客机副本后调用原生`AttemptSellItem`，客机禁止重复销售；`IsBeingSold`阻止本地拾取、主机接纳客机claim及F共享 | 原生位置/可售/计价/排队/销毁规则保持，普通坑和墙仍拒。客机动画/秘密坑另票979 |
| [#974](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/974) 七叶草生成箱 | 原生持旗会额外抽A/S且大箱向左移0.5；两端不同旗使随机序列、箱型和坐标身份分叉。实际生成读取记录`P:SevenLeafClover`，沿既有楼层快照下发；客机生成窗口用主机值，包括false | 保留精确位置身份，不用近邻绑定。仅楼层生成一致性，不等于远端持有团队OR或所有后生成箱正确 |
| [#975](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/975) 个人份额失败后永久缺失 | 普通客机份先标materialized、创建失败抛异常，补发永久跳过；改为与基座分支一致的移除席位标记并返回，让现有补发继续 | 保原token重掷缓存和成功幂等；没有证据证明这是玩家本次现场无掉落的触发原因 |

七叶草键直接进入`genDiagSeen`，不受诊断600项截断；`FloorReached`前冻结实际读取，支持原生中途存档先预设持旗的时序。仅新语义升级至源码`0.283.0 / wire255 / compat283`，阻止与不识别此生成输入的旧端混连。未新增消息号、箱体替换或诊断身份工程。

## 原生因果与未解决范围

原生参考来自本机合法游戏的`multiplayer_mod/decompiled`，未入Git：

- `SellCellController.ConfigureOnPlacement`将销售格设为防坠落坑；`DebrisObject`先调用`OnGrounded`再尝试销售。Mod客机落地托管先停用物体，主机私有副本亦停用，必须由主机显式进入原生销售协程。
- `RewardManager.GenerationSpawnRewardChestAt`、`SpawnRewardChestAt`、`SpawnTotallyRandomChest`读取七叶草旗。前者A/S坐标偏移，与`ComputeEnvironmentId`坐标散列和`FindChestCarrySource`精确位置条件共同解释箱型与开箱状态失配。
- 开箱视觉重放与个人掉落通道独立；“外观没打开”不能自动证明所有“没掉落”都由同一原因造成。

| 票据 | 独立确认的剩余问题 | 本轮处置 |
|---|---|---|
| [#976](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/976) | 客机七叶草真实持有未进入主机团队OR；Vitals展示卡不是真实持有来源 | 0/3，未实现；不扩大533戒指票 |
| [#977](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/977) | 神龛箱只传类别/格子，各端重新随机选箱型 | 0/3，未实现；镜子`Start`不在枚举器随机隔离栈是待调查边界，实际分叉未证 |
| [#978](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/978) | 携带已找到主机源箱却仍采用客机缓存品质 | 0/3，未实现；须同步权威缓存回携带者，不能只改单边 |
| [#979](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/979) | 主机销售缩小动画及满足三件/Master条件后的秘密坑缺跨端结果 | 0/3，未实现；本票不重复计价/发币 |

既有#10开箱成本前预约/一次付款与#712个人奖励池剧情道具资格仍保原票。本轮没有修改原生价格、个人25/60/15档位合同或剧情授予规则。已有失败和缺证保留。

## 验证与同步

实现、独立命令执行、独立静态复核分开。产品候选`a3116d20`完整编译退出0；终审发现出售中F共享仍可把私有物改为公共、激活/移动并注册交互，按原生出售语义在`PickupShareInReach`一个入口补齐。该缺陷不能只归为动画表现。修正候选`c553612c`独立重编退出0，483源码/18引用/63资源，102警告；后续仅整合测试。最终静态复核三个限定子范围均BOUNDED CONFIRMED，不替代实机。

| 验证 | 实际结果 | 边界 |
|---|---|---|
| 卖枪实际产品方法、真实Harmony及临时抽取原生销售协程 | 47检查/0失败；恢复坑格拒收、去主机销售、允许客机独卖、去本地/远端销售锁五项负控分别失败3/21/1/6/3，均编译成功、测试退出1、wrapper确认退出0 | Unity/碰撞/协程调度/传输为替身；不是实机 |
| 出售中共享补充回归 | 整合`10d3071e`独立71/0；恢复旧ShareGate条件后71/6，编译0/测试1/wrapper确认0 | 抽取真实本地请求、远端接纳与可共享判据；提交/传输是显式副作用端口，旧47项结果保留 |
| 七叶草生成 | 42/0（40离线行为、2原生IL静态）；禁用覆盖prefix失败14项、恢复诊断截断失败1项 | [详细命令与限制](../../tests/clover974-results-20261114.md)、[结果](../../tests/clover974-result-20261114-r4.json) |
| 个人份额/彩虹奖励 | 317/0，其中本次失败恢复77/0；恢复旧throw后317/42，三类装备各14项行为失败 | [详细命令、旧失败和限制](../../tests/personal-loot-retry-20261114.md) |
| session/reset与金币入口 | 8/0、18/0，退出0 | 离线夹具 |
| 原生拾取接纳 | 50/0，9个真实行为负控均编译成功、测试退出1（失败2/5/3/1/1/1/5/3/2），wrapper退出0 | 现役入口移除取消的哈希回执，原行为夹具保持；真实Harmony+抽取原生方法，不运行Unity |
| 兼容版本文档同步 | 10/0，退出0 | 修正诊断示例与源码283一致，发行仍271 |

独立执行命令（PowerShell7、`-NoProfile`；`$game`为本机合法游戏根，`$source`为本轮`src`）：

```powershell
& "$game/multiplayer_mod/tools/build_review_candidate.ps1" -SourceDirectory $source -OutputDirectory "$env:TEMP/etgm-sell-clover-full-<新唯一目录>" -Target Product
& ./tests/test_sell_creep_drop.ps1 -GameDirectory $game -SourceDirectory $source -OutputDirectory "$PWD/build/sell-creep-<新唯一目录>" -Mutation None
```

卖枪负控同入口分别使用`ProtectedPit/HostSale/ClientAuthority/PickupGate/ClaimGate`。完整原始小结果仍在本轮`build/independent-sell-clover-20261114-224443-a52936e7/result.json`，不提交生成程序集或反编译副本。

早期失败保留：独立执行旧Rainbow夹具缺4个现役依赖而编译失败；已补齐后由个人掉落测试worker跑317/0。协议检查最初10/1，因诊断文档仍写262；更新源码283且明确发行271未升级后10/0。旧acquisition入口含已取消的哈希回执，首次未执行；更新现役入口后独立检查50/0及9负控成立。未把旧失败改成通过。后验原始小结果在`build/independent-acquisition-share-20261114-231713-7334a03c/result.json`，当前必要结果保留。

清理：完整构建与最终销售/共享/拾取/七叶草/个人份额生成副本由现役入口清除，仅留轻量结果。最初七叶草、个人掉落及旧Rainbow输出被属主检查拒绝，保留原BLOCKED；session/coin副本清理被自动审批以`blocked by policy`拒绝，删除未执行，未绕过重试。各拒绝路径见对应测试报告/独立执行结果；未触碰`local/`、正式插件、游戏资源或`.codegraph`。编辑工作树含受现役清理规则约束的tracked local输入，保留作本次候选/测试接续，不用强制移除绕过local入口。

未用WINDOW，无采样窗口，N/T不适用。游戏目录没有现行引用的父`AGENTS.md`，已核缺失；沿已提供的PowerShell7禁profile、CodeGraph优先和工作者启动核验执行。索引属于另一工作树，仅作导航，结论以本轮源码为准。
