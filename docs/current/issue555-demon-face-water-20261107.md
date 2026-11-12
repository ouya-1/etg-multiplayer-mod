# #555：原PR556补恶魔脸饮水实际实现

## 范围与基线

原PR556的85行诊断不是修复，本轮直接补同一PR。原topic `298f92b3` 正常合入main `2764a75e`，接续基线 `b744d3fa`；只在自有无local sparse树实现。产品提交`67a9bd5e`，5src +231/-15；协议225 / 0.225.0，独立候选未合并；224留#676，222留#572。

**A：同一恶魔脸只由主机饮一次、执行原奖励。** 客机Barrel7真实水Projectile命中经现环境事务请求同实例，主机执行原`HitWithWater`；玩家已饮立即成立、奖励仍由原半秒协程产生。后者沿既有world loot分发，不把本地新Gun伪装成owned，也不删除正确的flags0清理门。

本票不包括water beam、黑市传送/同行、任意LootData或个人收益重设计。原`HandleBeam`不改；不能声称所有水来源已同步。正常房间前置是非Castle及四SHOP_HAS_MET旗，不是四过去；先前票面误判、诊断执行失败及tests-only/0src历史原样保留。

## 实际接线

- `src/EtgMultiplayerDemonFaceWater.cs`：原Start登记；仅替换HandleTrigger中原已判water的唯一HitWithWater调用；host/offline保原函数，client不本地roll；同id pending复用原pacer；主机按当前Dungeon+同环境id找原face。
- 原HitWithWater后置发布“已饮”，不是“奖励已生成”。原bool保证一次；已饮请求ACK Terminal，原半秒、原WaterRewardTable、SpawnItem与原碰撞豁免不重写。
- `src/EtgMultiplayerDemonFaceWaterWire.cs`：复用0x7D/40B，新kind13，request status6/slot1–3，state status5/slot0；Sequence分别为事务号/同物终态revision1。只在Mod包边界校验一次，再以typed event流转。
- `src/EtgMultiplayerEnvironment.cs`：原queue/ledger Admit Busy→实际执行后Applied/Terminal，原floor/epoch/connectionGeneration过期写Unknown；client接state立即置原bool，不调用奖励；原0.75环境tick补绑定/复发，非另造可靠层。
- 网络清理照旧清state/queue/ledger；原Start登记不随网络清空，同Dungeon保原已饮，新Dungeon移除旧绑定。没有新guard/catch/哈希回执。`Mod.cs`/`Protocol.cs`仅必要入站和版本。

## 已执行与证据边界

`tests/test_demon_face_water.ps1` 在fresh直接TEMP编译两份实际新src、原TransactionLedger和Roslyn提取的现Environment成员；真实Harmony安装到手写native fake，不手调prefix冒充安装。未用旧含哈希的extract入口，没有修改共享工具。

独立执行输出：`%TEMP%/etgm555-water-clr-37d3ba89c1cc4852b9a3a8abf543ddcb/result.json`。

| 切片 | compile exit | run exit | checks / failures / unexpected |
|---|---:|---:|---:|
| 原产品 | 0 | 0 | 100 / 0 / 0 |
| 允许client本地roll | 0 | 1 | 84 / 6 / 0 |
| 删除client已饮应用 | 0 | 1 | 100 / 3 / 0 |
| 删除主机真实分派 | 0 | 1 | 95 / 5 / 0 |
| 删除原Dungeon归属 | 0 | 1 | 100 / 1 / 0 |

同原入口正控包含client不roll→真实queue/ledger→host同物一次→client立即已饮、重复事务、另事务同物、原host/offline/nonwater/player旁路、Start早于网络、state早于绑定、pacer和旧楼层拒绝。负控均是普通断言失败，不是编译/异常假红；各切片检查数不同来自前置断言失败后的安全跳过，不相加作功能完成率。

Cecil只读游戏IL确认两原water入口、原bool先置后启动协程、0.5秒等待、原表/Spawn各一次。**fake奖励Schedule/Advance不是实际Unity协程或真正掉落**；完整world transport、普通拾取/个人world模板、随机roll、同机/Steam/四端、实际生命周期均未执行。Mod入口/环境慢tick/清理仍有STATIC接线检查，不能当整网络CLR。

唯一PR417入口tool `c9be5d38` 显式本src，Plan→full各一次：397源/63PNG/18refs，full exit0、0错误73警告，未Retain，scratch自清。结果分别为 `%TEMP%/etgm555-water-plan-e8ce92b33382411b82cb0b79f546623e/result.json` 和 `%TEMP%/etgm555-water-full-5c5ada0ee8594079aca6a8ded9142c68/result.json`。工具记录sourceHead为构建时未提交的`b744d3fa`，其实际5src差异随后提交`67a9bd5e`；不把旧base空源当已编译候选。executor首次包装误把cleanup对象当字符串，Plan实际成功但跳过full；纠正后只执行首次full，没重跑Plan、没改旧记录。

独立Maxwell源码终审接受。其最初“Start可能早于Dungeon”疑点，经原`GameManager:1966/2820/545`清缓存→`DungeonAutoLoader:5`实例化→`Dungeon:262/346`生成→`TK2DDungeonAssembler:2325`/`DungeonPlaceableUtility:35`放置链证伪，未为该假设加guard或清Start-only表。独立Banach测试核验确认实际输入、真实Harmony与四负控；“未单独核patch注册”不等于Start/Hit未执行，首次绑定/广播正控沿实际patch触发。ACK handler/超时重试没有新CLR覆盖，静态接线不冒完整transport。

当前进度：已勾2/4（本轮+2）；只勾S1/S2 STATIC/离线，R1/R2仍未验。未用WINDOW，N/T不适用。

## 收尾

只提交src/tests/本专题与短状态；旧诊断不重跑。CLR执行与独立审后核绝对路径、祖先/后代无重解析点、同用户、无scratch可执行消费者，删除本轮compile，保result和十份日志；Plan/full只留result。候选树在topic同步后退役。旧清理拒绝、正式插件、游戏资源、存档/配置和.codegraph不动。未启动/停止游戏或Steam、未部署、未推main、未合并、未发行或关票。
