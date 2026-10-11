# 壁炉权威状态候选：2026-10-05

## 状态与范围

LOG1004-02／LOG1003-04仍开放。这次补齐壁炉开关请求和主机灭火／开关状态的客机回放，不等于水桶运动、水迹灭火、暗门碰撞或隐藏层路线已经完成。

没有启动游戏、部署正式插件或打包。普通游玩仍是主验收入口；Boss Rush不能代替这条交互链。

## 当前实现

- `src/EtgMultiplayerFireplace.cs` 包装原生 `Start` 的枚举器，保留所有yield和Dispose；只有原生初始化完整结束后才登记壁炉及其暗门回调。按原生Dungeon身份隔离登记，拒绝未就绪、旧世界或歧义对象。
- 客机原生灭火被拦截；合法本地交互走现有环境事务队列，不直接执行开关。主机校验连接槽位、事务、场景、倒地状态、新鲜位置、有限坐标、同房间及严格小于1的原生交互距离，再调用原生 `Interact`。
- 远端位置采用既有 `TryCoopPosition` 的新鲜命中框中心，不是主机上真实存在的远端 `PlayerController.CenterPosition`。离线边界检查不能证明两种中心在所有角色／姿态下等价，真实接近开关的可用性仍待验收；未放宽距离。
- 壁炉请求入队只记Busy；处理后才提交结果。离线实际队列反例发现旧代次请求被拒后，重复事务仍返回Busy，已修复为保留Unknown终态。其他环境种类的既有事务语义未改。
- 主机每0.75秒发布原生观察状态；客机最多保留64项，每帧最多处理8项，缺失绑定保留重试。序号使用回绕安全比较，已见灭火／开关标志不可回退；重复状态不重跑原生副作用。
- 客机只在授权回放作用域内调用原生灭火和交互入口，作用域在异常后恢复；没有新增直接设置门碰撞、传送、强制开门的路径，也没有执行客机水桶物理模拟。
- `src/EtgMultiplayerFireplaceWire.cs` 使用现有40字节0x7D包体的kind 9。严格校验方向、长度、协议、槽位、序号、有限位置、状态及保留字节。协议由97升至98，不能与已交付p97包混用。

## 不能从回执推导通行

原生 `SecretRoomManager.OpenDoor` 在启动开门协程之前就设置 `IsOpen=true`。本次Applied表示原生开关调用完成且观察到开关及绑定暗门的打开标志，不表示开门动画结束或刚体已可穿越。

原生入口本身包含本地统计、地图、动画和路径更新副作用。程序集检查确认调用链，不证明Unity协程调度、场景配置或双端统计行为已通过。回调抛错后不伪造成功，也不重置原生一次性开关来强行恢复。

## 离线证据

所有以下检查均未执行Unity游戏循环；快照及SHA256在各目录manifest中。已核对主回归的7项输入和程序集检查的5项输入，当前来源与快照一致。

| 检查 | 结果 | 证据目录（相对项目根） |
| --- | --- | --- |
| 实际环境队列反例，修复前 | 按预期失败：`FAIL: stale request duplicate remains terminal` | `build/fireplace-20261005-000950-946-None` |
| 完整壁炉源码、wire、实际请求队列及事务账本，原生边界用替身 | 81项通过 | `build/fireplace-20261005-001226-268-None` |
| 15种变异 | 全部检出；涵盖初始化、客机权威、终态、距离、作用域、世界、重复、保留字节、入队ACK、提交、代次／楼层／连接及分派 | `build/fireplace-20261005-001239-*`、`001240-*`、`001241-*` |
| 桥梁分派及变异 | 32项通过，变异检出 | `build/dragun-bridge-20261005-001226-311` |
| 环境终态回放 | 41项通过 | `build/environment-terminal-replay-20261005-001226-311` |
| 压力门状态／wire | 193／1834项通过 | `build/pressure-door-state-None-20261005-001226-409`、`build/pressure-door-wire-20261005-001239-620` |
| 压力门原生提取回归 | 原生提取60项，总计253项通过；非引擎调度 | `build/pressure-native-sweep-None-20261005-001522-920` |
| 实际游戏程序集及当前产品DLL的Cecil检查 | 20项及两种内存变异通过 | `build/fireplace-native-il-20261005-001639-701` |
| 产品编译 | BUILD-OK NOT-DEPLOYED | `build/EtgMultiplayerMod.dll` |
| 现有普通通关运行器编译 | COMPILE-ONLY NOT-LAUNCHED | `build/real-play-20261005-001705-793` |

程序集检查的首次失败保留在 `build/fireplace-native-il-20261005-001535-109`：检查器误把 `Dungeon.IsGenerating` 字段当成属性；按真实IL的 `ldsfld` 修正检查器，没有修改游戏等待行为。

本次仅编译的体验报告位于 `build/real-play-20261005-001705-793/experience-20261005-001707-495/report.md`。帧率、卡顿、连接质量、CPU／GC和运行稳定性均未采集，不能写作零故障或流畅。

## 当前身份

| 文件 | SHA256 |
| --- | --- |
| `src/EtgMultiplayerFireplace.cs` | `EA07F5CD6CBACFA722D96B3872829606309478DE2B0A3221FAC4EEF3A8633D09` |
| `src/EtgMultiplayerFireplaceWire.cs` | `EC6BD0D632F39FD431FB15A7916AE70911EA95D06A15A961762B43796091F488` |
| `src/EtgMultiplayerEnvironment.cs` | `49554B3CC2613BE3639EE7E5D57BC5D9FFFF9FA1CD4A51854785D2ABABCC6EA2` |
| `src/EtgMultiplayerProtocol.cs` | `93E1EC1E901D5EDD86EDA04382FAEE357022C2FBB495580594EAE889BD461B94` |
| `build/EtgMultiplayerMod.dll` | `3F3D8884D62AB7FEF474CEBDD178A6684AF1A5F42F6BE5CC6CE60469DBE30CBA` |

这是本增量的来源记录，不是最终批次冻结或旧hotfix交付凭据。

## 仍需完成

1. 主机权威水桶踢动、停止、碰撞破坏位置和水迹生命周期，不能用客户端独立重跑物理替代。
2. 同一普通FullRun入口里的壁炉房接近、真实踢桶／灭火／开关、等待原生暗门动画、双端实际穿门和进入隐藏层；当前五层主线没有这些场景。
3. 汇合其他候选修复后冻结统一构建，集中检验主机／客机发起、早到状态、重复／延迟、重连、换层以及正常战斗回归，逐项报告PASS／FAIL／未覆盖。
4. 电梯、老国王离房和弹幕性能的根因及完整GOAL其余开放项。以上离线结果不关闭其中任何一项。
