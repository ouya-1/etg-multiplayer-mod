# #17 主机同步反射入口接入

日期：2026-10-12。Issue：[客户端弹丸反射权威闭环](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17)。
基线：`102fce68dfa83ce1781d2d439ce8d10012426e88`。
状态：主机同步入口已接入，离线验证完成；客户端权威与原生终验仍开放。
机器可核对的源与结果身份见 [同名 JSON](issue17-reflection-native-20261012.json)。

## 产品增量

- 在实际 `InstallProjectileHooks` 接入七参数 `PassiveReflectItem.ReflectBullet`。
  只处理会话中可登记的主机世界弹丸，客户端和不适用对象保持原有路径。
  在所有权改变前登记世界来源，不替换世界 ID 或资源描述身份。
- 原调用栈的 prefix 完成身份校验、停止/快照、授权及执行闸门；原生体仍在原调用栈执行。
  finalizer 在原生体及其他 postfix 后记录结果，保留原异常。
  不递归调用已打补丁的方法，不重复其他 Harmony 前后缀。
- 核心增加 `TryBeginExecution` / `CompleteExecution`，执行前标记 Executing。
  结果缺失、异常或撤销进入 Indeterminate，不能重跑原生副作用。
  快照绑定原 Owner/Shooter、运动、伤害、碰撞及表现字段；引用哈希只在当前进程有效，
  **不是可跨端传输的快照协议**。
- 检查会话、epoch、楼层、binding、分支、实例及对象生命周期。
  旧作用域回调失败时停止仍绑定的原刚体，但不停止已经复用的新生对象。
  接入对象池、销毁、世界 ID 移除和世界清理入口。
- 不用主机 PlayerController 冒充远端玩家，不延迟父调用者的弹药、位移或后处理。
  结果边界是 ReflectBullet 与其补丁返回，不覆盖父调用者返回后的全部副作用。

## 验证与失败记录

输出根：`local/issue17-projectile-reflection-20261012/`。以下目录互不覆盖。

| 轮次 | 真实结果 | 解释 |
| --- | --- | --- |
| `native-hook-01` | 29 项 / 0 失败 | 初始入口与生命周期控制；不作为后续最终版本结果 |
| `native-hook-02` | 31 / 7 失败 | 七类作用域变化后，旧刚体仍可能运行 |
| `native-hook-03` | 31 / 0 | 增加 branch/incarnation，并按对象身份隔离旧刚体 |
| `native-hook-04` | 32 / 1 失败 | 原先递归桥重复执行了其他 Harmony 前后缀 |
| `native-hook-05`、`native-hook-06` | 编译成功，运行失败 | 34 条逐项 PASS 后卸载失败，没有合法摘要，不算通过 |
| `native-hook-07` | 35 / 0，退出 0 | 原栈 prefix/finalizer、异常/取消兼容及完整卸载通过 |
| `handoff-native-01` | 55 / 0 | 既有核心回归 |
| `handoff-native-02` | 62 / 0 | 补七个拆分执行接口的直接边界反例 |
| `client-regression-01` | 16 / 10 失败 | 六个控制通过；客户端反射仍被旧世界样本覆盖 |
| `player-shot-regression-01` | 121 / 0 | 已有所有权退休及世界/玩家通道排他回归 |

卸载失败的真实错误为 `HarmonyLib.HarmonyException: IL Compile Error (unknown location)`，
末尾有“由于 Exception.ToString() 失败，因此无法打印异常字符串。”。
夹具现先卸载依赖 `__state` 的 finalizer，再 `UnpatchSelf`，并确认全部自有补丁消失；
不是跳过卸载，也没有把旧失败结果改为成功。

`native-mutations-01` 的三个变异均先成功编译，再由指定行为断言失败：

| 变异 | 检查 / 失败 | 被验证的必要条件 |
| --- | --- | --- |
| `no-native-hook` | 35 / 27 | 必须由真实弹丸安装入口接入反射钩子 |
| `no-branch-incarnation-guard` | 35 / 2 | 分支与实例身份不可缺失 |
| `scope-bound-quarantine` | 35 / 7 | 作用域失效后仍须停止原对象，不能用已失效作用域阻止隔离 |

主机夹具编译四份完整产品文件，以及从真实世界弹丸模块提取的 16 个完整成员；
Roslyn span、原文件 SHA256、生成内容及 14 项输入前后均绑定。
实际运行 CLR Harmony 安装、prefix/finalizer 和卸载；Unity、反射算法体、
资源发现和传输均为显式夹具或边界。**没有运行 Unity 原生反射或真实网络。**
核心为三份完整产品文件直接编译，62 项通过不等于完整插件行为已验收。

## 构建身份

`build-native-01` 使用 `build_and_run.ps1 -BuildOnly`，289 份产品源码、63 PNG、
17 个真实引用全部构建成功，实际编译输入前后哈希匹配。没有复制整套输入。
当前产品为 7,515,565 字节、133,782 行；这些规模数字不是完成率。

| 文件 | SHA256 |
| --- | --- |
| 当前共享候选 `build/EtgMultiplayerMod.dll` | `6437AE274D72922F7A7E65D0AAD0597976339329D2EF2895B5A49A3F03924AAB` |
| 正式 `BepInEx/plugins/EtgMultiplayerMod.dll` | `28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4` |

正式插件构建前后未变，没有部署或启动游戏。共享候选会被以后构建更新，
不是永久冻结快照；V47 仍是最近接受的原生检查点。

## 逐轮清理

每轮结束均核对绝对路径、祖先/子项重解析点、关联活进程及实际依赖，
均为零重解析点、零相关活进程。此前清理执行被 `rejected: blocked by policy`
拒绝，本轮没有重试或改用其他手段绕过。下表均为 BLOCKED、删除 0 文件，
前后容量相同；量测不含随后新增的 `cleanup-current.json`。

| 范围 | 清理前 / 后字节 |
| --- | --- |
| `native-hook-01` | 97,525 / 97,525 |
| `native-hook-02` | 98,886 / 98,886 |
| `native-hook-03` | 97,610 / 97,610 |
| `native-hook-04` | 98,875 / 98,875 |
| `native-hook-05` | 100,903 / 100,903 |
| `native-hook-06` | 101,629 / 101,629 |
| `native-hook-07` | 101,901 / 101,901 |
| `handoff-native-01` | 82,365 / 82,365 |
| `handoff-native-02` | 86,268 / 86,268 |
| `native-mutations-01/no-native-hook` | 346,139 / 346,139 |
| `native-mutations-01/no-branch-incarnation-guard` | 343,339 / 343,339 |
| `native-mutations-01/scope-bound-quarantine` | 344,238 / 344,238 |
| `client-regression-01` | 152,126 / 152,126 |
| `player-shot-regression-01` | 1,346,624 / 1,346,624 |
| 本轮测试范围合计 | 3,398,428 / 3,398,428 |

保留必要输入身份、成员 span、轻量结果和短测试日志，以及本地构建/变异驱动脚本。
复制输入、生成成员和 exe 是可再生受阻残留，不因失败或历史引用变为永久保留项。
变异根汇总、驱动脚本和新回执不在上述测试范围容量中。

构建另保留四份必要记录 210,180 字节、当前候选 3,778,048 字节、
实际编译参数 43,351 字节，共 4,031,579 字节，前后不变；
状态 `NO_DISPOSABLE_COPIES_CREATED`，没有新增整套输入副本。
共享 build 路径不与旧轮统计相加，不因此解除其他测试范围的 BLOCKED。

## 仍未完成

客户端反射的合法请求、主机接受/拒绝、停止与状态交接、授权和结果重试、
真实拥有者模拟，以及反射父调用者的同步语义仍须实现。
当前重跑的 16 / 10 失败明确证明主机接入没有解决客户端覆盖问题。
Agunim 连续/反向反射、伤害与统计归属、碰撞层、VFX/音频、原生池化、
多端竞争、恢复与默认后端性能均未终验。
本轮不关闭 #17、#6、#4 或任何完整机制条目，也不接受 V48。
