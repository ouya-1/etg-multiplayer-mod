# 水桶踢动权威候选：2026-10-05

## 当前结论

LOG1003-04／LOG1004-02仍开放。已补水桶原生交互的主机权威候选，完成产品编译、真实源码离线检查和实际程序集结构检查；没有启动游戏、部署正式插件或发布新包。旧日志不能证明本实现已经解决用户报告的整条水桶、灭火、开关及暗门通行问题。

主验收继续使用 `tests/run_real_play_probe.ps1 -FullRun` 普通游玩路线。Boss Rush不能替代这些环境交互。当前运行器尚未接入完整水桶、下水道、护甲、修道院和老国王路线，不能因普通五层编译通过认定隐藏路线已覆盖。

## 实现边界

- `src/EtgMultiplayerKickable.cs` 在原生同步Start结束后记录带MinorBreakable的KickableObject及其生成位置身份，移动后仍使用该身份；网络状态清理不重新根据移动位置计算ID，换世界的绑定不可使用，歧义绑定拒绝回放。
- 客机Interact不运行本地Kick，而进入既有环境事务队列。主机检查传输槽位、当前会话／楼层／连接代次、角色状态、位置新鲜度、有限坐标、同原生房间、严格小于1的原生交互距离及物体静止状态。排队返回Busy，实际执行结果才写入事务账本；失效队列不会留下永久Busy。
- 主机调用原生Interact／Kick，保留原生碰撞、速度、动画、占用、破碎计时器和水迹路径；仅在该请求作用域内让GetFlipDirection使用已校验的远端位置及原生VectorToQuadrant，finally恢复作用域，不移动主机角色。远端位置来自现有TryCoopPosition的碰撞框中心，尚未实机证明其与所有角色原生CenterPosition的精确等价。
- 主机发布位置、Z、精灵帧、运动／停止／破碎状态。运动时最高20Hz，静止及终态0.75秒；Kick和StopRolling额外立即发布。客机回放位置并重建刚体，速度归零，不调用原生Kick；运动时注销交互，停止时恢复原生待分配交互对象成员资格。
- 客机每帧最多处理16个待回放状态，状态容量256；更新按序号回绕规则前进，已破碎不可回退为存活。缺失绑定保留等待，原生对象销毁后主机仍重复终态。
- 原有Minor破碎包同样先使用权威XY位置。破碎前关闭该副本的goopsOnBreak；原生FinishBreak可能由动画或爆炸回调延后执行，因此成功破碎后不能马上恢复该字段而重复生成游戏水迹。失败未破碎则恢复字段并允许重试。既有主机Goop同步路径没有被替换，水迹覆盖、灭火时序及视觉仍须实机检查。
- 新增 `src/EtgMultiplayerKickableWire.cs`，复用40字节环境消息和事务队列，kind10，协议从p98升至p99。严格验证消息类型、槽位、有限坐标、状态、序号及保留字节；p97／p98不能与p99混用。

## 离线证据

| 检查 | 本轮证据与结论 |
| --- | --- |
| 真实候选源码／既有队列／Minor回放代码 | `build/kickable-20261005-003903-358-None/`，74项通过；原生对象、时钟、场景、位置查询和传输边界为替身，非Unity执行 |
| 17种源码变异 | 同批 `kickable-20261005-003903-*` 至 `kickable-20261005-003906-110-Reserved/`，全部检出；见下表 |
| 实际原生及当前产品DLL | `build/kickable-native-il-20261005-003903-683/`，22项检查含两种删除调用变异通过，保留 `contracts.il`；这证明签名、字段和调用接入，不证明Harmony运行时调度或物理表现 |
| 相邻壁炉 | `build/fireplace-20261005-003104-467-None/`，81项；当前DLL结构回归 `build/fireplace-native-il-20261005-003701-181/`，20项通过 |
| 桥梁及环境 | `build/dragun-bridge-20261005-003311-635/`，33项及既有变异通过；`build/environment-terminal-replay-20261005-003311-828/`，41项；`build/environment-break-completion-7538a72d278e45369fd9d0bc91e36316/`，10项通过 |
| 压力门 | `build/pressure-door-state-None-20261005-003413-085/`，193项；`build/pressure-door-wire-20261005-003413-087/`，1834项通过，夹具协议检查更新为99 |
| 产品构建 | `build_and_run.ps1 -BuildOnly` 返回BUILD-OK NOT-DEPLOYED，保留既有编译警告 |
| 普通流程入口 | `build/real-play-20261005-003701-144/result.json`：COMPILE_ONLY、launched=0、fullRun=true、floorCount=5、主显示器；未启动Unity |

| 变异 | 构建目录后缀 | 检出的约束 |
| --- | --- | --- |
| ClientKick | 003903-582-ClientKick | 客机不得执行原生Kick |
| Identity | 003903-742-Identity | 移动后身份不变 |
| Range | 003903-891-Range | 距离等于1不可交互 |
| Scope | 003904-054-Scope | 请求结束恢复方向作用域 |
| World | 003904-219-World | 旧世界绑定不可用 |
| Supersession | 003904-372-Supersession | 破碎状态不可回退 |
| BreakPosition | 003904-518-BreakPosition | 运动回放必须更新权威位置 |
| BreakGoop | 003904-673-BreakGoop | 延迟破碎不得产生第二份游戏水迹 |
| GenericBreakPosition | 003904-831-GenericBreakPosition | 普通破碎包先到也使用权威破碎位置 |
| ReplayBudget | 003904-987-ReplayBudget | 每帧16次回放预算 |
| PendingAck | 003905-145-PendingAck | 尚未执行不得返回Applied |
| QueueDispatch | 003905-304-QueueDispatch | 队列必须执行Kickable分派 |
| QueueEpoch | 003905-465-QueueEpoch | 拒绝旧会话 |
| QueueFloor | 003905-627-QueueFloor | 拒绝旧楼层 |
| QueueGeneration | 003905-788-QueueGeneration | 拒绝旧连接代次 |
| StaleLedger | 003905-950-StaleLedger | 失效事务重试不得回到Busy |
| Reserved | 003906-110-Reserved | 保留字节必须为零 |

以上后缀完整前缀均为 `build/kickable-20261005-`。每轮保留输入快照、SHA256、编译日志和测试结果，变异失败是预期反例，不能当作Unity故障。

检查器失败也保留：`build/kickable-native-il-20261005-003701-023/` 的Cardinals字段假设错误。实际DLL使用 `IntVector2::get_Cardinals()`；Update读取Velocity使用 `ldflda`。按实际IL修正检查器，未以此改动产品行为。早期 `build/kickable-20261005-003104-443-None/` 是测试提取边界错误导致的编译失败，已改为先限定实际TryReplayEnvironmentState方法再提取Minor分支。

## 当前身份

| 文件 | SHA256 |
| --- | --- |
| `src/EtgMultiplayerKickable.cs` | `14A15E01119DE10748E5DB35F5F8677EEC3695DA2432521621BE9011F63053E2` |
| `src/EtgMultiplayerKickableWire.cs` | `B220AD1CA31E15F4CEDA196A916D62B68EF00A7BB4B8F7335CB4935C71B74F2C` |
| `src/EtgMultiplayerEnvironment.cs` | `38780E008B6F96C9167197F1A9A3C18A969DEF8912F920BE3EC4BFBDF3759AB6` |
| `src/EtgMultiplayerProtocol.cs` | `8E1BDDEFC7AD0D2678569D070016A057AAE45FE31EB55F6B2956337EAFADCEEE` |
| `build/EtgMultiplayerMod.dll` | `864B73681F5B8924B8F4010CDE3A0403B2270F67221FB306DA15C9B576BB78C7` |
| `tests/KickableTests.cs` | `C7AB03B82869869D3AEFC534B5A7C025E85C309689C46EDCC57D48D50054BDCD` |
| `tests/test_kickable.ps1` | `D187BD7C9F1007D6AFC91429A7C108C4C7C35DA7AEDD69ECF073CFDE750881D7` |
| `tests/KickableNativeIlTests.cs` | `6D84EA4B30D2E19E0E1C33E717894F0217A73E0CB4F75BD7DF22F3DADDDC19AD` |
| `tests/test_kickable_native_il.ps1` | `29F8869E15CEE5D44D31E6BDC8CC3A27DE3141EAEFFE1617ACCBAD7830AD99A0` |

这些是本候选的身份，不是正式发布或最终批次冻结收据。旧壁炉p98文档中的哈希保留为历史证据。

## 仍需统一实机验收

普通路线需要分别记录主机和客机发起交互、原生运动和碰撞停止、破碎位置、水迹、灭火、开关、隐藏门演出完成和双端实际穿门。还需覆盖迟到初始化、丢包／重传、重连、换层、重复事务和其他可踢物体的回归，验证256容量足够且没有静默遗漏。不得直接开门、传送、强杀或用破坏终态替代轨迹。

主机原生物理与客机20Hz位置回放的平滑性、刚体重建成本、不同精灵集合／碰撞尺寸、生成期Start绑定时机、原生水迹回调和火焰生命周期均缺实机证据。没有削減弹幕、伤害或碰撞设置来获取性能通过。

本轮体验报告位于 `build/real-play-20261005-003701-144/experience-20261005-003702-896/report.md`。由于没有启动游戏，帧率、卡顿、连接质量、GC和稳定性均为未知／未采集，不写零卡顿或流畅。统一批次仍须冻结相同源码、DLL和测试配置后集中实跑，本候选不关闭总goal或任何任务。
