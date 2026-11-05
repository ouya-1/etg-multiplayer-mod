# #442 / PR443：Bello开枪反应实际实现

refs #442；原静态红例候选 `9282d93f`。本轮在 `audit/442-bello-shop-reaction` 补产品源和公共接线，协议163、插件0.163.0、消息0xDF。原PR保持open/unmerged，不推main、不部署、不实机。

## 产品范围

普通Bello店的真实玩家开枪事实，贯通原警告、拔枪双价、敌对、Gone与空店结果；不改买卖/偷窃事务、存档归属或原版伤害。不是只加一条“开枪了”消息，也不以Gun.IsFiring或任意投射物替代PlayerController.IsFiring。

- `src/EtgMultiplayerBelloReaction.cs` 在所属端读取最终原生IsFiring及同店/存活事实，主机原反应链消费远端信息，保原两秒间隔及三阶段推进。
- 主机按该Bello实例共享商店状态；客机应用警告/背叛、动画、价格/锁货、Gone/猫和后续空店标志。重复当前态不再涨价，不在客机调用Hostile setter再开一套AI。
- 敌对商人真实bank接入现役敌弹路径，`EtgMultiplayerProjectiles.cs`在创建后的实际弹体设置Bello owner；不借炮塔身份。
- Mod/Rooms/World/TransportPolicy/Protocol接安装、TickBelloReactions/TickBelloPresentation、已认证上下行、边界校验及清理。Floor envelope和既有店身份继续使用，不重造事务框架。

## 源测试与构建

- `tests/test_bello_reaction.ps1` 编译并运行实际产品源与fake引擎边界，75检查/0失败，结果 `%TEMP%/etgm442-reconnect-tests-79e4a9525ee646d2b6ac4087abfb6260/result.json`。独立审查发现旧槽水位未在断连清理，现役RemoveRemotePlayer已接RemoveBelloParticipant，新增重启客机首个序号1回归与静态复核通过。不是原生Unity或实际网络通过。
- 报告房间与pose是独立流：曾错误追加“旧pose必须先匹配”的条件，使正常报告先到场景5项失败；该额外门已撤回，74检查恢复通过。旧失败不改写，不把重复防护包装为稳定性改进。
- `tests/test_bello_native_il.ps1` 只读真实游戏IL和Harmony metadata，9检查/0失败，结果 `%TEMP%/etgm442-native-il-final-5a89d0bb4121437fb0dfe0093b9ff814/result.json`，未调用游戏方法体。
- 最终修正后PR417 PlanOnly/全构建391源、0错误/73警告，结果 `%TEMP%/etgm442-review-final-build-0bca5c3efa034914be480bfed58919f6/result.json`。编译入口自清scratch/DLL。
- opcode可达性通过；旧policy checker有既存0xD6 BossDialogue登记失败，未改无关checker，不将整套policy写成全绿。

## 验收与未验

S1/S2已按实际源测试、公共接线与独立静态复核验收，当前进度：已勾 2/4（本轮 +2）；不凭旧TEXT红例绿灯。N1/N2仍需正常原生双端：互换开枪者，核文字、动画、双价、锁货、敌对弹幕；主机先离店/全员离店及正常超时分别核Gone与未来空店。未用WINDOW，N/T不适用。

## 清理

只生成私有TEMP，保轻量结果和活跃输入。新离线副本按绝对路径、所有权、重解析点和已结束消费者清理；旧拒绝不重试。worktree带tracked local/assets，现役prune旧SHA门仍BLOCKED，不用worktree remove绕过。不改主树、AGENTS/README规则、正式资源、存档或配置。

收尾实际：指定final-tests/native-il-final/reconnect-tests的CLR及生成源码副本已核路径、祖先/后代无重解析、所有者和无活跃消费者；删除在CreateProcess前被策略拒绝，未执行，保留BLOCKED且不重试。result/log继续作轻量证据，编译入口此前已自清；验收结论不变。
