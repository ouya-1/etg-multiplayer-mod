# 四个 DSH 的主审独立记录

## 范围与基线

本页记录 2026-10-13 接管后的已完成审查轮次，不是新执行许可。
执行时 HEAD 为 `9996cf38ea43126a86615b865b744dd070271f87`；
更早的 S2 轮执行于 `1231847e342e6a5b8f6a0eaab6e518cdbf4f1d18`。
两者均为文档基线，工作区产品及测试候选尚未随这些提交合并。
当前调度和未完成项以 [项目状态](PROJECT_STATUS.md) 及实时 Gitea 为准。

四个原 Task 均未因这些结果结算。仅 K2 按用户单次授权在原终端换了 DSH 会话；
A/G/H4 未轮换。没有新增工作者、部署插件、启动游戏或执行 Unity/Wwise 原生方法体。
连续明确余额耗尽的确证仍为 0，产品和测试实现继续由原 DSH 负责。

## K2：S2 独立轮

- Issue：[#8 评论 419、420](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-420)。
- 正常入口：PowerShell 7 下执行 `tests/test_s2_integration.ps1`，未传
  `OutputDirectory`、`SourceRoot` 或 `RegressionOnly`。
- 结果：`exit 0`，`pass=15 fail=0 productVerified=false`；
  S201 的 63/64/65/127/128/129/255/256/257/1024 KiB 输入中，
  `peakWirePending=64660`。这是普通 CLR 与受控替身，不是产品、Steam 或四端验收。
- runner SHA256：
  `537BF117149E38E248386346A57C0292DA79C274DE0DE335A332E9502BE8F8D6`；
  `tests/S2IntegrationTests.cs` SHA256：
  `359DA3D3EA99A23C7802A178E2A19731942E3A39B652483CB29B4462191C1432`。
- 回执：
  `C:\Users\17559\AppData\Local\Temp\etgm-k2-s2-66918d7cc0fc4132bfe67d5bc1b02bea\k2-harness.json`，
  44981 B，SHA256
  `C872D8EF21BA79C1D0ADB81F4296500CD72F5E3BBAB3CF28BC5B76005884C160`。
- 33 项输入、20 项冻结副本无漂移；主审另复核 18 项原始输入。
  csc PID 20960 和 fixture PID 12072 均真实 EXITED、exit 0、双流排空，
  运行后 OS 复核均不存在。编译有 21 项 CS0649/CS0414 警告，不能写成零诊断。
- 即时清理：27 文件/1772304 B，删除 25 个再生产物/1754178 B，
  剩 2 文件/18126 B；随后写入结果，最终为 3 文件/63107 B。
  保留 `inputs.csv`、`clock-provider.json` 和回执，分别用于输入、时钟及结果身份。
  旧 S2 失败目录和两处旧 V04 BLOCKED 目录未动。

该轮之后 K2 又修改了五个 runner 的完整 `csc.rsp` 引用围栏。
上述结果不验证后来修改的 runner，也不证明三 Host 或 B/J 联合候选已经通过。

## G：默认 132 与合法 p1 接收链

- Issue：[#13 评论 425、426](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/13#issuecomment-426)。
- 正常入口：PowerShell 7 下执行
  `tests/test_owned_presentation.ps1 -Label g-main-p132`。
- 结果：`exit 0`，`OWNED checks=116 failures=0 nativeUnityExecution=false`。
  相比前一轮增加默认开关、合法 p1 完整接收、第二槽资源选择、续期和回收控制。
  夹具的 `Instantiate` 返回源资源，只证明普通 CLR 的资源选择与产品调用链，
  不证明真实 Unity 实例、画面或四端行为。

| 本轮输入 | SHA256 |
| --- | --- |
| `src/EtgMultiplayerCompanions.cs` | `6B79D37B0BA06077BD3DA8DB72BCDD48FCE50AEEA159BA30B85F832D78AF6CB4` |
| `src/EtgMultiplayerCompanionsWire.cs` | `C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB` |
| `src/EtgMultiplayerProtocol.cs` | `C3C742C425D414FEA4EAA8FDC2D5D4554D148A542AA25E744F0968699AA13AA6` |
| `tests/OwnedPresentationTests.cs` | `D0C62722CD06F0C1DA143CD96EB5092384782C061953800889762EEE0C79569F` |
| `tests/test_owned_presentation.ps1` | `EBF37DD2458696850E1CB1A250229A4B5BA2990BD9B0527BDBAAEBE450A61E54` |

- 回执：`local/issue13-companion-20261013-153347-738/result.json`，
  32084 B，SHA256
  `5BBDA58D54FF1F18C556E10F598ED18E9630AAA7243F83525A8B34FFDFD57C85`。
- 57 个真实成员跨度；14 项原输入与冻结副本围栏无漂移。
  主审在运行后再次复核 14 项原输入，未发现漂移。
- extractor PID 18148、csc PID 35180、fixture PID 12760
  均真实 EXITED、exit 0、双 EOF，无超时或强杀；OS 复核均不存在。
- 即时清理：
  `C:\Users\17559\AppData\Local\Temp\issue13-companion-690a6db07f8a4593be917550e1a19c5b`
  为 `0 -> 526436 -> 0 B`，实际目录已不存在。
  本轮 local 仅留 32084 B 回执用于结果、输入及子进程身份；
  stdout 的 local `0 -> 0` 测量发生在回执落盘前，不能当最终占用。

该轮没有执行 131/132 准入控制。下节记录后来修正初始源身份、冻结副本和
`SourceDirectory` 一致性后，使用新 runner 的独立兼容轮。
更早的 105/1、未经许可执行、编辑事故及旧 BLOCKED 记录不因通过而改写。

### G：131/132 准入兼容轮

- Issue：[#13 评论 430、431](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/13#issuecomment-431)。
- 正常入口：PowerShell 7 下执行
  `tests/test_owned_presentation.ps1 -Label r13-compat-131-132`。
- 真实 `exit 0`；同伴 `116/0`，独立 R13 合同 `91 PASS / 0 FAIL`。
  132 合法入场、131 被 132 会话拒绝并释放半建状态，两条目标 PASS 各恰好 1；
  冻结夹具中的控制也已核实。协议从真实源绑定为 132。编译有 28 项警告。
- 新 runner SHA256：
  `37E24FFE2D4B7E75E4662D640E5656447019BF7A36BCC65DB3DBA556A3FAE0F6`。
  G 产品、协议和 Owned 夹具与上节身份相同；R13 输入如下。

| R13 输入 | SHA256 |
| --- | --- |
| `tests/R13ContractTests.cs` | `481E7C00A0047FFCC8DFC4B64128256F4F21E620AF01236D04094FA3A47157DF` |
| `tests/R13ContractMain.cs` | `8BAC69EB8B82F5AEE26BD6C6886AC1DE1D436D3B35D46CE685001C0CB58291D1` |
| `src/EtgMultiplayerTransport.cs` | `133F9A6B62A7578C5CE0EC6D06E057898044DCB4B6B90DA183D7140966B2CDED` |
| `src/EtgMultiplayerSteamLobby.cs` | `4696E70443F242A4DF40589A4C280C88387783776D54FBB1346433EA3D422D64` |

- 回执：`local/issue13-companion-20261013-160446-543/result.json`，
  51408 B，SHA256
  `1265283E80D8DE53398A7A1C68BDE30909B71CC07345BC9CCDF6A3C33197AC89`。
  57 个真实成员跨度，18 个原始输入主审运行后复核无漂移，
  R13 四个冻结副本与最初 bytes/SHA 全部相符。
  回执另列的 7 项本轮 scratch 输入已按清理合同退役，不是源漂移。
- extractor PID 556、Owned csc PID 30960、Owned PID 31408、
  R13 csc PID 30164、R13 PID 27708 均 EXITED、exit 0、双 EOF，
  无超时、强杀或查询错误；OS 复核均不存在。
- 即时清理：
  `C:\Users\17559\AppData\Local\Temp\issue13-companion-1f8c830c911c4ab9aab279b99cc6df90`
  为 `0 -> 719021 -> 0 B`，实际根不存在。
  清前 R13 日志 7222 B，SHA256
  `4BEA6A14F655199905100E2D614158ADAE79FFC9CFF28FE9105B1A9EB01A1993`，
  已捕获到回执后删除。local 最终仅留 51408 B 回执用于输入、进程及结果身份；
  stdout 的 local `0 -> 0` 仍是写回执前测量。旧 BLOCKED 和其它候选未动。

该轮执行真实 `SteamLobbySession` 源码合同，但不连接 Steam；
同伴实例仍用普通 CLR 替身。没有验证全部 G/C/F/E 协议家族、真实 Unity/Wwise、
四端或整套产品，不能由此关闭 #13 或完整 Goal。

## A：36 检查与 7 个失败

- Issue：[#17 评论 427、428](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-428)。
- 正常入口：PowerShell 7 下执行
  `tests/test_projectile_reflection_client_authority.ps1`，未用 `ExpectFailure`。
- csc exit 0，fixture exit 1，runner exit 1；
  36 检查中 29 PASS、7 FAIL，`status=FAIL_EXECUTION_OR_VALIDATION`。
  编译缺失已不再阻止执行，但这不是反射产品验收通过。

| 本轮输入 | SHA256 |
| --- | --- |
| `tests/test_projectile_reflection_client_authority.ps1` | `0EB1923F70B704A7CC128BF9B6AC73F9416FA9FB785D01095E1107B75194B22D` |
| `tests/ProjectileReflectionLeaseDiscoveryTests.cs` | `02A1C68CA2A0D71200304827FD964D9E7BC32D7C52A0721C2EAE1DE013770A23` |
| `tests/ProjectileReflectionClientAuthorityTests.cs` | `99D6A49CB3EA8E260818251D7A4D824B585683578CFDD3527A4FB81675023DC6` |

七个失败分别为：动画变化后已接受碰撞丢失；旧租约重放未进入出站；
等待应用时重复请求未进入出站；外来所有者请求未进入出站；
旧代请求未进入出站；路由不覆盖租约的请求在主机判断前被拒；
仅清表便让退休投影恢复为本地权威。
其中五个拒绝控制必须验证真实主机入站边界，不能放松正常客户端出站校验凑绿。

- 回执目录：`local/issue17-client-main-6911ae7415cf485a9c2de7158f18847c/`。
  `result.json` 58111 B，SHA256
  `C26756036AD596A10F7BB72B2FAABD0AA15B12F609B21459CF5CC274A3F0DAF6`；
  `test.log` 2680 B，SHA256
  `EF8899D6385D1D130586E8FB4D70F2CC6B2F02F367D9519F677330EF5993DCE5`。
  同目录 `identity.json` 16959 B、`compile.log` 0 B，总计 4 文件/77750 B；
  分别用于失败明细、输入身份和编译空输出证据，未尝试 local 删除。
- csc PID 31720、fixture PID 16156 均真实 EXITED、双 EOF、日志回读通过；
  OS 复核均不存在。75 项输入围栏运行后再次复核无漂移，完整框架/显式引用为 39+4。
- 即时清理：
  `C:\Users\17559\AppData\Local\Temp\etg-reflection-f01a63e63aaa4c7bb433ae69a1428c63`
  中 4 个生成件共 375489 B 已删至 0，实际根不存在，无活跃后代或消费者。
  `closingErrors=[]`、`finalizedClean=true`；
  stdout 的 `RECEIPT_VERIFIED=True SCRATCH_REMOVED=True` 来自真实写后校验，
  没有把回执自验证字段预填为 true。旧 BLOCKED 未动。

### 随后只读发现

[#17 评论 429](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-429)
记录主审通过 Mono.Cecil 读取真实游戏元数据及 IL 的结果。
`EtG_Data/Managed/Assembly-CSharp.dll` SHA256 为
`C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3`。
`PassiveReflectItem.condition` 是 `PassiveReflectItem/Condition` 枚举，
底层为 `System.Int32`，唯一命名值 `WhileDodgeRolling=0`，不是 bool。
`OnPreCollision` 在 `IL_0006` 对该值执行 `brtrue IL_0021`；
为 0 才查询无敌帧，结果为 false 时在 `IL_0020` 返回。
`m_owner` 属于 `PassiveItem` 基类，访问属性为 Family。

因此当时新候选的布尔夹具、`value is bool` 和 `FieldType == typeof(bool)`
不能证明真实门禁；回放恢复接触时旧值还会覆盖 RTT 期间的合法状态变化。
此外，夹具直接调用新增的投影登记 helper，而产品只在分类时调用，
不能证明尚未分类的投影在清表后仍被保护。两项均已退回原 A，
要求真实产品生命周期绑定与类型对齐；本次只读核验无输出目录、无清理动作。

## 未完成边界

H4 仍在真实三入口源适配的内存语义闭包上工作，尚无本批 route 执行结果。
K2 三 Host 的静态锚点结果不是正常入口执行结果。
A 七个父调用者的完整同步副作用与返回合同仍未完成，36 检查不能代替全部合同。
G 的上述兼容控制已经独立通过，最后候选收尾、同步和原任务结算仍未完成。
全部 Issue、原生四端验收、候选归档同步和本批预发布均继续按原 Goal 推进，
不把本文记录或文档提交当作产品已合并。
