# #17 Agunim 必要标量状态增量

日期：2026-10-12。关联 [#17](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17)、
[#6](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/6)、
[#4](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/4)。
基线为 `c0a04fe93f669bc5fa6ae007d7bac337a2386f3c`；范围先记录于
[#17/179](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-179)。
结构化身份、结果与清理见[同名 JSON](issue17-agunim-state-20261012.json)。

## 实际改动

- 新增明确的 Agunim 标量扩展，包含私有反弹计数、动画倍率和六组数值配置指纹。
  普通弹丸仍输出原有 190 字节观测；扩展为 206 字节，校验版本、种类、标记、
  保留位、完整租约和有限数值。旧观测读取器不会误接受扩展。
- 主机原栈反射的停止采样、最终采样及指纹纳入这两个标量；已知父调用者的
  后处理仍完成后再采样。无法读取的 Agunim 状态不伪装为普通 190 字节观测，
  也不因此阻断原有主机本地反射。
- 提供 `TryRestoreStopped`：只对弹丸与刚体均已禁用、组件形状明确、数值配置匹配
  的对象写入标量。拒绝缺失/重复/派生组件、无动画器、非法计数及配置不匹配。
  最后一击的合法计数可以大于 Boss 返弹数组长度，不把它错误裁剪成提前返弹。
- 不调用 `Awake`、`OnSpawned`、`Reflected`，不启用模拟，不改公共 Owner、速度或伤害。
  `-1` 动画倍率原样保留。该接口不自行授权，调用者仍须另验租约和 grant。
- 既有不透明消息载荷无需修改；四个带状态阶段增加回环承载检查，存储 ACK 后
  业务 inbox 仍保留待消费消息。

配置指纹仅覆盖 `NumBounces`、`SpeedIncreases`、`AnimSpeedMultipliers`、
`BossReflectSpreads`、`PlayerReflectFriction`、`BossReflectFriction` 的数值和长度，
不是鉴权、VFX 资源身份或完整组件兼容证明。

## 原生输入核对

只读实际 `Assembly-CSharp.dll`，使用已有 Mono.Cecil 核对：
`AgunimReflectProjectile.m_playerReflects` 为私有实例 `Int32`，
六组配置分别为 `Int32[]` 和五个 `Single[]`，
`tk2dSpriteAnimator.OverrideTimeScale` 为公开实例 `Single` 字段。
程序集 SHA256：
`C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3`。

本地原生代码复核表明计数参与下一次玩家反射以及 Boss 返回判断，
`enabled = false` 不会自动取消已订阅委托。没有复制原生算法进入测试或仓库，
也没有运行 Unity 场景来证明实际组件恢复。

## 验证与失败

| 轮次 | 命令/输出目录 | 原始结果 |
| --- | --- | --- |
| CLR 钩子与标量 | `tests/test_projectile_reflection_native.ps1 -Out local/issue17-agunim-state-native-20261012-r1` | 编译 0，测试 0；129 项 / 0 失败，原 86 项加 43 项 |
| 投递首轮 | `tests/test_projectile_reflection_delivery.ps1 -Out local/issue17-agunim-state-delivery-20261012-r1` | 编译 1，测试未执行；`FAIL_EXECUTION_OR_VALIDATION` |
| 投递修正后 | `tests/test_projectile_reflection_delivery.ps1 -Out local/issue17-agunim-state-delivery-20261012-r2` | 编译 0，测试 0；70 项 / 0 失败，92 个真实回环 UDP 数据报 |
| 全量构建 | `build_and_run.ps1 -BuildOnly`，记录于 `local/issue17-agunim-state-build-20261012-r1` | 退出 0，`BUILD-OK NOT-DEPLOYED` |

首轮新增用例错误地单参数调用 `ThroughUdp`，真实 helper 需要
`UdpClient sender, UdpClient receiver, byte[] packet`。原编译日志在
`tests/ProjectileReflectionDeliveryTests.cs:348`、`:349` 报 `CS1501`，
不改写该失败。修正用例为两端 socket 和对应方向后，使用新输出目录重跑。
这不是产品网络失败，也不是未执行测试的通过。

原生夹具直接编译 8 个完整产品文件、17 个原文世界成员和显式 CLR 替身；
执行真实 Harmony 安装、主机 scope、状态编码和标量读写，但原生反射体、父调用者、
Unity 对象及 Agunim 生命周期是替身，不是游戏反弹算法。
投递夹具直接编译 7 个完整产品文件，原生委托和业务分派仍是夹具。
四个新增用例覆盖 `Released`、`Grant`、`Applied`、`Result` 的 206 字节载荷、
释放/结果租约区别、数据报预算及 ACK 不消费业务工作。

最终三项验证的全部输入前后及复核时哈希一致：原生 21 项、投递 10 项、
构建 380 项。构建响应集合与 297 个 C#、63 个 PNG、17 个引用逐项相等。
产品总计 7,603,451 字节、135,515 行；数字不是机制完成率。
本轮没有编译变异测试；旧客户端 16 / 10 和退休提案四反例未重跑，未声称已修复。

## 候选身份

| 对象 | 字节 | SHA256 |
| --- | --- | --- |
| 正式插件，前后未变 | 3,739,648 | `28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4` |
| 当前共享候选 | 3,808,768 | `64889FC25CF855ABFEAA7A929B2446D80FFF614E31B43C9D13D55BEFE7F9EF37` |
| 当前构建响应 | 44,314 | `574424B0F63B71E1EE661F603332467F0719F9CE85DCD668522FAE24696CBBF3` |

版本/协议未改，仍为 `0.9.6 / 131`。没有部署、启动游戏或新原生接受检查点；
最近接受的原生检查点仍为 V47。候选不是已接受版本。

## 逐轮清理

测试前明确各输出目录，结束后立即核对绝对工作区边界、重解析点、活跃进程与依赖。
没有整套源/程序集副本。删除被策略拒绝的范围未改换方式重试。

| 范围 | 清理前 -> 后字节 | 状态与保留用途 |
| --- | --- | --- |
| 原生 `r1` | 169,108 -> 169,108 | `BLOCKED`；EXE 137,216、提取源 10,037 字节未删除；21,855 字节为输入/成员身份和结果 |
| 投递 `r1` | 5,861 -> 5,861 | 只有编译失败日志、输入身份、结果；无 EXE 或其他可再生产物 |
| 投递 `r2` | 105,035 -> 105,035 | `BLOCKED`；EXE 96,768 字节未删除；8,267 字节为输入身份和结果 |
| 构建记录 | 100,969 -> 100,969 | 输入身份、编译警告和结果，全部为当前候选必要记录 |

三轮测试合计 280,004 -> 280,004 字节，删除 0 文件 / 0 字节。
受阻的三个可再生产物共 244,021 字节，必要最小记录共 35,983 字节。
两次删除命令均在执行前以 `rejected: blocked by policy` 被拒绝，随后只读确认残留；
没有把它们写成已清理，也没有重试此前其他轮次的 BLOCKED。

构建记录加当前共享 DLL/响应共 3,954,051 字节；共享位置按当前值计一次，
不重复累计先前候选。不包含本证据文档、仓库已有输入或历史 BLOCKED 范围。

## 仍未完成

恢复接口尚无客户端业务消费者。两个标量不是完整组件图，也没有恢复公共物理状态、
委托、摩擦时序、动画播放位置、VFX/音频或其他组件私有状态。完整交接仍须同时满足
旧拥有者停止、合法请求和唯一授权、真实拥有者模拟、父调用者同步返回/库存/物理副作用、
Agunim 正反和连续反射、各端唯一伤害与最终表现。

本轮通过仅支持上述源码、CLR 和回环 UDP 范围，不支持 Unity、Steam、四端争抢、
真实延迟、池化或恢复终验。#17、#6、#4 及整体 Goal 保持开放。
