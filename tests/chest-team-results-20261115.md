# 团队七叶草、神龛箱与携带品质回归

本轮在PR980之后处理#976–#978；销售表现#979见当前审查台账。实现、命令执行、静态复核分别进行。以下只列已经结束的执行，不把完整编译、静态检查或替身测试记作实机通过；未用WINDOW。

## #976 团队持有与续局生成

独立执行使用当前产品方法、真实Harmony、临时抽取的原生持旗/道具生命周期/数据库与生成入口。覆盖多个持有者OR、所属连接、拾取/丢弃/离局、快照冻结，以及主机续局首层生成早于客机上报时从检查点被动道具取得持旗。

| 变体 | 检查/失败 | 编译/测试退出 |
|---|---:|---:|
| 团队候选 | 107/0 | 0/0 |
| 恢复本机OR | 107/24 | 0/1 |
| 去实际消息消费者 | 107/30 | 0/1 |
| 生成中读取实时远端值 | 107/6 | 0/1 |
| 去生命周期清理 | 107/3 | 0/1 |
| 去续局检查点输入 | 107/3 | 0/1 |
| 原#974生成回归 | 42/0 | 0/0 |
| 去生成覆盖 | 42/14 | 0/1 |
| 恢复诊断截断 | 42/1 | 0/1 |

执行入口：`tests/test_clover_generation.ps1 -ProductRoot <候选仓库> -GameDirectory <游戏根> -ResultPath <独占结果路径> -Suite All`。实际轻量结果位于测试工作树`build/team-clover976-checkpoint-441e366dfb5446f38ffcadda0d37e8ea/result.json`。临时源/exe已清理，游戏依赖只读；此前被拒清路径未重试。

边界：Unity、资产列表、基础背包、原生放置及网络发送为替身；检查点编解码/完整恢复未执行。分派与reset取实际选中语句，不等于完整会话执行。快照冻结后才收到的新持旗不倒改本层输入；未新增全局等待屏障。正常双端箱型、开箱和掉落未验。

## #977 主机生成结果与发送时序

整合候选`7ac9bd80`独立执行：

| 变体 | 检查/失败 | 编译/测试退出 |
|---|---:|---:|
| 默认完整套件 | 224/0 | 0/0 |
| ClientChestReroll | 224/1 | 0/1 |
| LocalChestInitialization | 224/28 | 0/1 |
| NoLateChestDelivery | 224/8 | 0/1 |
| PrematureChestRelay | 224/3 | 0/1 |
| 原生IL只读 | 22/0 | 无游戏执行 |

负控wrapper均退出0，表示按预期检出行为失败。默认、ClientChestReroll、PrematureChestRelay编译各3警告，LocalChestInitialization/NoLateChestDelivery各4警告，无编译错误。入口已清理生成副本，仅保日志和结果。

```powershell
pwsh -NoProfile -File tests/test_shrine_transactions.ps1 -Source <候选src> -Out <新的TEMP直接子目录> -BepInExCore <游戏BepInEx/core>
pwsh -NoProfile -File tests/test_shrine_transactions.ps1 -Source <候选src> -Out <新的TEMP直接子目录> -BepInExCore <游戏BepInEx/core> -Mutation <上述变体> -ExpectFailure
pwsh -NoProfile -File tests/test_shrine_chest_native.ps1 -GameAssembly <游戏Assembly-CSharp.dll> -CecilAssembly <游戏BepInEx/core/Mono.Cecil.dll>
```

结果在主工作树`build/independent-977-final-20261115-004555-4bc8e407/result.json`。发送补丁的首轮夹具3/1及修正后定向3/0、旧构造3/3保留，见[发送回归](shrine-chest-sender-20261115.md)。运行期重放使用主机已完成的世界结果，原请求者离开不使结果消失；成本和个人收益仍遵循原事务授权。镜子Start调度仍为未证实的调查范围。

## #978 主机源品质与实际携带缓存

独立执行候选`c34445fd`：默认130/0；恢复客机品质130/15、去实际缓存回写130/9、近邻源箱130/10，均编译退出0，负控测试/runner退出1。五次编译均4警告。

`pending`旧负控编译成功，测试异常退出`0xE0434352`、runner退出2，没有完整汇总，不能算有效负控。原因是变异删除pending后，夹具仍直接索引该字典；改为TryGetValue参与原断言，缺项记FAIL而不抛异常，不改产品。整合`fff95100`独立再验：默认130/0（编译/测试/runner均0），pending128/10（编译0、测试/runner均1），均4警告、四项接线检查成立。128是缺项后实际执行数，不补成130；旧异常结果保留。

入口：`python -I -B -X utf8 tests/test_chest_source_retirement.py --source-directory <候选src> --output-directory <新的独占目录>`；负控另加`--mutation client-quality|cache-writeback|neighbor|pending`。原结果在TEMP的`etgm-978-chest-independent-a5bdf506e35d45eabb52ec77abede9f1/result.json`，后验在`etgm-978-pending-followup-2b029d38d28d44cb8018156c27ed1660/result.json`。

主机匹配源实体后构造CachedChestData，ACK回传权威品质和特殊状态；携带端同时改pending记录和实际CachedChestData对象，退休先到时等权威缓存再接纳。不改变精确源匹配和原生双倍传送器规则。Unity销毁、网络和楼层生命周期仍有替身，实机未验。

清理边界：#978独立执行的20个生成副本、实现者7个调试输出清理被自动审批以`blocked by policy`拒绝；未执行删除，未绕过重试。pending后验入口不自动清理，生成物暂保留。必要结果保留，不触碰local、正式插件、游戏资源和个人配置。
