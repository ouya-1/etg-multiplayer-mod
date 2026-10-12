# #17 全库包号审核与音频 ACK 策略增量

日期：2026-10-12。基线：`22f4a45d8c84752984be8c4a58eea9e39a12f2f3`。
关联 [#17](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17)、
[#6](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/6)。
状态：静态审核阻塞已修复，音频存储 ACK 策略已通过编译回归；
**客户端反射权威、原生反射与整体目标仍开放**。没有部署或启动游戏。
源与结果身份、逐轮清理见[机器可读回执](issue17-opcode-audit-20261012.json)。

## 修改范围

- `tests/test_opcode_reachability.ps1` 使用已有 Roslyn 解析每个字段声明中的各个
  `const byte` 变量，并按 C# 常量语义解析别名和表达式。保留三处分派域及原策略规则。
  纳入 `AckMessage`，支持不以 Msg 命名的依赖、长别名链、注释和换行；
  未解析、循环、溢出、运行时初始化、重复符号及语法错误仍拒绝。
- 策略表按真实五参数 `Row` 结构读取，验证字节、枚举集合和名字字面量；
  保留 B5 视觉例外的符号约束。C0/C1 现有 Control 分类纳入明确差异列表，
  不改旧兼容分类。自测只用内存覆盖，不复制整套源码或写入工作树。
- `EtgMultiplayerTransportPolicy.cs` 仅将 `0xC0` 音频存储 ACK 从 `Reliable`
  改为 `ReliableNoNagle`，维持 Control/lane 1、包格式及协议 131。
  `TrySendTo` 实际读取该表并传给 `activeTransport.TrySend`，不是无效配置。
  未改变音频业务结果、窗口、重试或存储 ACK 的含义。
- `ReviewFixTests.cs` 的既有 A44 增加 C0/C1 的明确通道、投递、lane、SDK flags=9
  及旧 Event fallback 断言。没有降低原先的 Control 不等待 Nagle 规则。

## 失败与回归

输出根目录：`local/issue17-projectile-reflection-20261012/opcode-20261012`。

| 轮次 | 实际结果 |
| --- | --- |
| `before-01` | 原审核失败：`unrecognised opcode initializer: EtgMultiplayerAuthoredAudioDelivery.cs:9 Message = 0xBF, AckMessage = 0xC0` |
| `after-01` | 新审核器调用失败：`Multiple ambiguous overloads found for "GetSemanticModel" and the argument count: "2".`；改为精确签名调用 |
| `after-02` | 常量解析与单分派负控通过，但旧四参数策略读取仍失败，0 行 / 217 原因；没有记为通过 |
| `after-03` | 五参数读取识别 148 行；发现 C0 的 Control/Reliable、C0/C1 未入差异表共 3 项 |
| `after-04` | 精确差异表与参数负控补齐后，只剩真实 C0 策略差异 |
| `adapter-before-01` | 未改产品和 A44 验收前，18 个完整输入编译成功；A44 失败：`0xC0 control must not wait on Nagle` |
| `after-05` | 172 声明 / 149 包号 / 21 别名 / 188 域 token，149 静态可达、0 不可达；148 策略行、0 原因 |
| `adapter-after-01` | 18 个完整输入编译成功，全 managed Adapter 为 68 通过 / 0 失败 / 0 阻塞 |
| `build-01` | 295 产品源码、63 PNG、17 实际引用完整只构建通过，正式插件前后不变 |

最终自测有 9 项常量解析控制；删除唯一别名分派后只增加 1 个不可达包号，
声明数不变且 token 恰减 1。兼容通道漂移、事务不可靠、B5 裸不可靠/错符号、
Control 缓冲可靠、未知通道/投递、错误参数个数均被对应原因检出。
这些是静态内存负控，不称为原生执行或编译产品变异。
149 个包号包含不进入业务策略表的世界信封，不能将数量差当作已覆盖全部业务。

Managed Adapter 使用既有 DTO 假桥及实际托管适配器，不是 Steam、P2P 或真实网络。
本轮没有测量 ACK 延迟，也没有运行 Unity、原生反射或客户端状态恢复；
旧客户端 16 / 10 反例未重跑、未修复。旧失败结果不改写。

当前共享候选 `build/EtgMultiplayerMod.dll`：
`29DF2545C455293854818004136B2FDFACFD5D642C62F8D34EA2FEB064F9CB37`，3,806,208 字节。
正式插件仍为
`28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4`。
共享候选会被后续合法构建更新，不是永久冻结副本或已接受版本。

## 每轮存储

各轮结束立即核验绝对路径、重解析点、相关活跃进程与实际文件用途，
均为 0 重解析点、0 相关活跃进程。量测不包含随后新增的清理回执。

| 范围 | 清理前字节 | 清理后字节 | 处置 |
| --- | ---: | ---: | --- |
| `before-01` | 71,913 | 71,913 | 三份必要输入身份、结果和审核日志，没有源码副本 |
| `after-01` | 73,119 | 73,119 | 同上，保留提取器失败 |
| `after-02` | 211,081 | 211,081 | 同上，保留旧策略读取失败 |
| `after-03` | 150,212 | 150,212 | 同上，保留三项真实差异 |
| `after-04` | 150,290 | 150,290 | 同上，保留产品修复前唯一差异 |
| `after-05` | 150,067 | 150,067 | 同上，保留最终审核及负控 |
| `adapter-before-01` | 354,912 | 354,912 | BLOCKED；可再生 EXE 348,160 字节未删 |
| `adapter-after-01` | 374,809 | 374,809 | BLOCKED；可再生 EXE 349,184 字节未删 |
| `build-01` 加共享 DLL/响应 | 4,063,667 | 4,063,667 | 四份必要构建记录、当前候选及实际参数，无整套副本 |

六次审核记录共 806,682 字节，没有新增临时源码副本。
两个 Adapter 范围共 729,721 字节，删除 0 文件；此前删除被
`rejected: blocked by policy` 拒绝，本轮不重试或换手段绕过。
保留输入身份、封装及真实 harness 结果、短编译/测试日志；EXE 属可再生受阻残留，
不是永久保留要求。两个本地测试驱动与既有构建驱动是必要复现输入。
不将共享 build 与前阶段容量重复相加，也不宣称旧 BLOCKED 已清理。

## 继续工作

本增量解除当前全库静态审核失败，但不关闭 #17、#6、八组或全目标。
继续客户端合法请求、原生必要状态与真实拥有者、唯一授权、父调用者语义及最终结果，
并验证 Agunim、碰撞/伤害/统计、VFX/音频、池化、恢复、四端故障及默认后端性能。
