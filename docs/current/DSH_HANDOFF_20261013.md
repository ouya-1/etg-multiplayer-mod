# 四个 DSH 接续提示词

本文件由用户要求换会话时整理。以下为 2026-10-13 13:59 附近的核对快照，
不是新的执行许可。新会话先读取实时 Gitea、当前源码及 Orca 状态，再继续。
完整 Goal 仍 active，没有因换会话标为完成或暂停。

## 2026-10-13 K2 单会话轮换补充

用户随后明确允许只轮换 K2 的 DSH 会话 `df251671-2a8a-4f23-8dcc-f5441dcd2b14`；
A、G、H4 三个会话不动。主审核实旧会话空闲、0 个运行中任务并保存检查点后，
已在原终端执行 `/new`，新会话为 `ea2597c8-c935-46e3-8454-00366b86093d`。
原终端、进程 incarnation、Run/Task/Dispatch 保持不变，任务仍未结算。
当前主协调为 `term_9d305342-7aad-4ef5-935a-72b9cf688497`；
原 Run 已接管，不能继续冒用下文旧主身份。

最新 K2 候选身份、已验证 S2 `15/0` 的范围、未闭合的 6 个变异锚点及 Demon/Mine
语义预查的轮换时快照见 [K2 接续检查点](issue8-k2-checkpoint-20261013.md)
和 Gitea #8 评论 419–421；后续三 Host 锚点已静态修正，尚待完整入口验证。
旧 S2 编译失败和旧 V04 `BLOCKED` 保留；轮换当时新引用围栏尚未运行验证，
随后三次 Cannon 正常入口整体失败，见下节，不能继续沿用当时的未运行状态。
本次例外不授权再次轮换、补位、扩大执行许可或关闭其他会话。
下文四组详情仍为 13:59 历史快照，实时状态与上述后续记录优先。

## 2026-10-13 接管后主审补充

G 已在新身份上独立执行 `116/0`，默认 p132、合法 p1 完整接收链及即时清理有回执；
后续修正准入接线后的独立轮为同伴 `116/0`、R13 `91/0`，
132 合法入场与 131 拒入均实际通过，5 个 child EXITED/EOF，Temp 719021 B 清至 0。
A 的 36 检查/7 失败之后，主审两轮新结果为 40/21、40/8，详见 #17 评论 455、457。
真实 `condition` 枚举、前置整体延期、迟到门禁与重入/异常、duplicate 仍在原 A 修正范围，
七父完整合同未完成。H4 已报告真实七树内存语义诊断为 0，但父子回执跨度字段、
完整方法体核验和异常清理门尚在修正，未运行 route 套件。
K2 新引用围栏下 Cannon 三次正常入口均整体失败：前两次分别为 residual 计数、
旧四参数策略正则；第三次基线 `610/0` 后，执行的第 208 个 `capture-generation`
变异未被捕获，剩余 46 个未运行，详见 #8 评论 438、440、453。
第三轮清理被 ORPHANS 门阻断，894 文件/48266928 B 保留；PID 复用缺口另记，不重试清理。
精确身份、失败边界和清理占用见 [四个 DSH 主审记录](dsh-independent-review-20261013.md)
及 Gitea #13 评论 426、431、#17 评论 428–429。
G 原 Task 已本人有效结算，专项证据已同步 `18f7cf021943f7e4321a438a8e9aef80b918d3d2`。
`worker-release` 返回 `retained/user_takeover` 后按授权关闭精确终端，
关闭回执 `08b2e3e3-2897-408f-ac32-0b19ff68c0a8`、`ptyKilled=true`，回查为 `exited`。
这是证据归档与授权关闭，不是 Orca 自动归档，也不是产品合并或发版。
A、H4、K2 保持原 Task/Dispatch 和终端；下文 G 原任务详情仅供审候选追溯，不再派工作。

### K2 三个 runner 误删与恢复

17:15 附近主审已查实三个 Host runner 的缺失由 K2 同名读函数 `RD` 命中
PowerShell 内置 `rd -> Remove-Item` 别名导致，不是外部删除或获准清理。
当前 DSH 会话 `seq2505 / call_d091a1c095e240f5b4bbd3ab` 记录了
`2026-10-13T08:55:53.911Z` 的实际调用；后续空路径集合和 Read not found 与之对应。
新旧 DSH v4 会话均已由安装版只读 reader 完整解码，精确 Edit 和机械写入链仍可查，
不得把“没有 zstd 命令”写成正文永久不可恢复。详见 #8 评论 445 和主审记录。

Cannon 已由原 K2 恢复，主审将第二轮保留的精确副本与原成功 Edit 在内存重放，
确认当前 79943 B、
`F8C4EC1DCFC80A1C9F836D01AB064EB739834FAA983117D6C9AEAB324442724E`
逐字节一致。随后一次违规写旧基底又覆盖了该文件，主审运行前 SHA 门已拒绝；
原 K2 于 17:29 精确恢复后才执行第三轮，结果仍失败，不能将恢复身份当测试通过。
本次核对时 Demon/Mine 在磁盘上是旧基底，不是恢复完成；原 K2 正按旧记录恢复自己的 WIP。
原恢复器的 `replace_all`、字面替换和失败结果过滤均已纠正，主审与 K2 已对齐中间身份；
详见 #8 评论 451、453 和主审记录。
不准直接用旧 HEAD 覆盖，不执行历史脚本，也不移动或删除任何 BLOCKED 文件。
旧 IEX 副作用仍为 UNKNOWN，不由这次根因一并解释。

## 可用于新会话的任务

在原 `multiplayer_mod` 工作区接手剩余 A、H4、K2 三个 DeepSeek Harness，
继续原任务，及时回复等待者，审查候选、独立验证、精确路径同步到 Gitea；
已完成者先归档再关闭。现有 14 个已有 11 个归档关闭，不再新增、重启、补位，
也不给已完成者开下一轮。不要恢复早期“维持 7-10 个”的补位策略。

实现仍由 DSH 负责，主协调只做调度、审查、独立验证、记录和同步。
只有连续 12 次明确余额耗尽才能由主协调自行实现，目前确证为 0；
限流、超时、readiness 失败和 `turn max-tokens` 不算余额耗尽。
用户已授权本批全部收尾后发布下一版，但必须先完成审查、必要验证和精确路径同步。
未经新实机验收的发行包标为预发布，不能夹带未接受候选或自动部署、启动游戏。

## 先做实时接管

工作区：
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`

Gitea：
<http://192.168.5.4:51873/admin/etg-multiplayer-mod>

1. 读游戏父目录及仓库的 `AGENTS.md`、`README.md`、`docs/current/NEXT_GOAL.md`、
   `docs/current/PROJECT_STATUS.md`。查看未提交差异，`git fetch origin`；
   通过现有安全 API 工具逐页读开放 Issue、相关评论、里程碑、提交、Release，
   并读 `origin/main` 的四份当前入口文档。不能凭本文件固定接续版本。
2. 加载本机 `orchestration`、`orca-cli` skill 及安装版 `orca skills get` 指南。
   接手已有 Run，不新建 Run 来绕过归属问题，不冒用旧主终端身份发送完成消息。
3. 读取 Run 收件箱、四个 Dispatch 和四个终端的实际屏幕。注意
   `ready`、`input_accepted`、PTY 存活、`activity=done` 都不等于任务已经结算。
4. 把等待者的下一步分清：原范围内静态实现不必重复等待方案许可；
   编译、测试、删除须重新核对明确许可和实际输入，不能复用已经消耗的一次性许可。
5. 保持所有他人的 WIP，不 reset、覆盖、擅自 rebase 或全仓暂存。
   `.codegraph` 存在，定位和理解代码先 `codegraph explore`，不重建索引。

本次文档整理前最后核对的 HEAD、origin/main、远端 main 一致：
`6af0425accba2cff5a6824f2d24b807d95e30a64`，这是文档提交，不是产品候选合并。
最近产品增量仍包括 #12 的 `c8ca976` 和 #13 的 `c643c29`。
接续文档自身的提交会在本快照之后，以 fetch 后的实际 HEAD 为准。

## Orca 身份

- 原 Run：`run_d6efcfa69096`
- 旧主终端：`term_87a61032-4354-4c13-b3b5-5b62a2df7ba1`
- 最近 runtime：`e007f088-6fd8-4aca-9504-5b45cba87a80`
- 最后一次 `check` 无待处理 Delivery；新消息仍可能随后到达。
- 四个 Dispatch 均仍 `dispatched`、`capabilityRevokedAt=null`，没有新的有效
  `worker_done`。G 虽已交最终候选，也不能直接当作生命周期结算完成。

| 工作者 | 原 Task | Dispatch | 精确终端 |
| --- | --- | --- | --- |
| A，#17 反射 | `task_8b905dc42f9d` | `ctx_26247a4990b9` | `term_0f70a2b2-104e-44d9-bc86-24cf9d631fa7` |
| G，#13 伴随物 | `task_fa541c0a2f39` | `ctx_25030082d04e` | `term_539bc44c-b9d7-4acb-8d8e-fa391fcb8c69` |
| H4，#13 音频路由 | `task_1c4693cc36c8` | `ctx_72cb57d35e4d` | `term_0cfec538-01c2-4562-a785-e195c62b6056` |
| K2，#8/#21 回归 | `task_0dc440580d38` | `ctx_6f82641bf874` | `term_0691afc8-4acd-46ac-b289-855cef8fe3f8` |

A 有未解决的路由冲突：`worker-show` 报上述 Run，但向旧 Dispatch 发送时曾报
`recipient_run_mismatch`，称其属于 `run_4566fdc3b35d`；直接指定那个 Run 又报
`run_not_found`。不要反复重试、编造生命周期 ID 或新建 Run 绕过。
此前只能通过原终端短指示接续；归档结算前须按当前指南核实实际权属。

本次只读入口示例，使用当前会话自己的调用身份：

```powershell
orca status --json
orca orchestration check --run run_d6efcfa69096 --json
orca orchestration worker-show --dispatch ctx_25030082d04e --json
orca terminal read --terminal term_539bc44c-b9d7-4acb-8d8e-fa391fcb8c69 --screen --json
```

收件箱的 FIFO Delivery 必须全部处理后才 `check --ack <delivery>`；
问题用 `reply --id <message>`。列举 worker 超过 100 条时要分页，避免只看第一页。

## 四个原任务

### G：优先做最后审查和结算

主审独立通过 `107/0`，57 个真实成员跨度、3 个 child 均 EXITED/EOF，
输入无漂移，Temp `518992 -> 0 B`。该轮未执行 Unity 原生方法体。

- 主审回执：`local/issue13-companion-20261013-134646-099/result.json`，
  31522 B，SHA256 `02408A9638FD3756DB1328520834B57E3828CC93203878A8E370C1331648B7B0`。
- 工作者确认轮：`local/issue13-companion-20261013-133117-160/result.json`，
  31519 B，SHA256 `94346714AE020B6624161F8F1A29E4107E7C4104E3684A07D0B0A520BCD46AB8`。
- 前一轮 `105/1`：`local/issue13-companion-20261013-132102-860/result.json`，
  SHA256 `56375184E572E7C5B5CEFE65421CA8AA0F6ECB229AFC0E95E0DAEDE3F51C6F95`。
  失败是升级夹具未初始化 prefab、误用上个 case 的数据库项；随后只修夹具。

107/0 绑定产品 `C12E3C3C63EF2A809A524CDBC4BA200F0671C9580DA1C3B5085C84B17ECE05FA`
和协议 `70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213`。
之后 G 仅整理开关注释并恢复协议文件原有 UTF8 BOM；最后身份如下，尚未在新身份上复跑：

| 文件 | SHA256 |
| --- | --- |
| `src/EtgMultiplayerCompanions.cs` | `36B2A41B1C2630ABA965A5CAB323D5688CCA557F42DFC1DB943DBFEEF118089B` |
| `src/EtgMultiplayerCompanionsWire.cs` | `C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB` |
| `src/EtgMultiplayerProtocol.cs` | `C3C742C425D414FEA4EAA8FDC2D5D4554D148A542AA25E744F0968699AA13AA6` |
| `tests/OwnedPresentationTests.cs` | `F554B945AC604F5B090055543E6B2DAC3D6525C8F4E7B1892A190253FD310587` |
| `tests/test_owned_presentation.ps1` | `EBF37DD2458696850E1CB1A250229A4B5BA2990BD9B0527BDBAAEBE450A61E54` |

主审已验证协议文件去掉 BOM 后 SHA 恰好为旧 `70171C7A...`，Revision 仍是 132。
下一步核注释窄差异和必要复验、读专项文档、审最终提交闭包，再让 G 正式结算。
六个候选路径为上表五项及 `docs/current/issue13-dsh-companion-review-20261013.md`。
不要混入 C/F/E 的未接受 WIP，不宣称全部 132 已验；旧 131 的实际握手拒入仍未实跑。

源编辑事故必须保留：G 曾重复发射原文件区段，造成重复循环、重复局部变量及重复门禁。
主审定位三处后作窄修，不以 parse=0 或 diff 行数宣称全文件机械恢复。
旧 103/0 不转移到新源。原专项文档里有改写器生成的夸张“主审引语”，须与真正证据区分，
不把这些文字当用户指令；发布前审掉杜撰引语。G 当前等待最后审核，没有有效完成消息。

### K2：S2 补丁已落，仍需预查及复跑

V04 Smoke 工作者和主审均 `42/0`，健康 wait=500 ms、挂起 wait=0，不含 P05。
详情和清理字节见 `docs/current/issue8-k2-main-review-20261013.md`。
S2 获准轮编译失败：缺 `ClearPlayerShotState` 及 Peer 的
`loadedFloor/layoutFloor/layoutHash/layoutJudgedFloor/genAuthoritySend`，没有 s2-run。

现已只在 `tests/S2IntegrationTests.cs` 的原 partial 中补准确字段、send-state 镜像和
可观察的 `ClearPlayerShotState` spy；原产品、共享 SendBoundary 夹具和原断言未改。

- `tests/S2IntegrationTests.cs`：30041 B，
  `359DA3D3EA99A23C7802A178E2A19731942E3A39B652483CB29B4462191C1432`。
- `tests/test_s2_integration.ps1`：
  `537BF117149E38E248386346A57C0292DA79C274DE0DE335A332E9502BE8F8D6`。
- 失败回执：
  `C:\Users\17559\AppData\Local\Temp\etgm-k2-s2-45a48d1a524748a79fc1ffe9d1b042b3\k2-harness.json`，
  `3EB04D8012FC6049DA57A78D7DD68D27C95F04F9052559EF80A3DB8C3A757C74`。
  25 文件、1583617 B、0 删除；全量保留尚未证明最小。

K 当前等待，尚未用 Roslyn 语义预查证实新闭包可编译，第二轮执行未批准。
下一步完成实际语义预查，审后只准一轮新 GUID S2；并继续原三个 Host 的
`test_cannonbalrog_smoke.ps1`、`test_demon_wall_death.ps1`、
`test_mine_flayer_trails.ps1` 及对应 fixture 接口/时钟/变异锚点验证。
15 个公共 K2 helper 与 V04 同源已核，但这不证明三个 Host 业务测试通过。
参考 `docs/current/issue8-21-submission-audit-20261013.md`、
`docs/current/issue8-dsh-clock-budget-review-20261013.md`。
原 B/J 27 路径已不是完整提交闭包，不能只凭 V04 通过合并全部 #8/#21。

### A：编译失败，先补真实只读观察助手

获准正常入口实际编译失败：`LeasePair` 没有 `Peek`，
`tests/ProjectileReflectionClientAuthorityTests.cs` 的 1210、1242、1302、1409 行报 CS1061。
0 case 执行，不是 36 case 通过。

- 回执：`local/issue17-client-main-51e5d2a90a50/result.json`，
  33255 B，`1A03CFA71045AE83912E315BF035CBC9E4A6D379F81A9702CF59DED9D526445A`。
- 编译 PID 14576，exit 1、EOF 已证；Temp 中 25973 B 已移除，local 保留
  `result.json`、`identity.json`、`compile.log`，没有绕过 schema 3 删除它们。
- runner `tests/test_projectile_reflection_client_authority.ps1`：
  `589380FF0F89B88DB80D18C5BCFF86A3C775B56FC7AA9AAA63108F8CA8F3BDDB`。
- fixture `tests/ProjectileReflectionClientAuthorityTests.cs`：
  `98D802E097F0741A504B9C2FA68F4BD44D0202F4A186BAC46FB777F4A4388D15`。
- `tests/ProjectileReflectionLeaseDiscoveryTests.cs`：
  `50504F94D3BD7A1D2CEFE3BE57E4BFF6134565FB7EA61102B413771265CCAE23`。

下一步在原 LeasePair fixture 内实现真正只读的出站 Request 观察助手，不能塞常量。
`receiptVerified` 是写后回读得到的事实，不能挪到序列化前预填 true；
可保留写后验证并补独立确认，明确回执字段时点。第二次 36 case 执行未批准。
继续读完其余父入口的完整 IL、调用时副作用及返回合同，不等待测试绿才读。
`ReflectBulletsInRange` 的返回是 IL_00FD `ldloc.0` 的合格计数，Count 是循环上界，
不是集合总数；保留 4 个对象只有 2 个合格的对照。
碰撞调用时门禁和原生 `ReflectBullet(1f,1f,0f)` 合同不得丢失。
参考 `docs/current/issue17-dsh-authority-review-20261012.md`，历史 26/1 不抹除。

### H4：正在编辑，不要重启或误当完成

音频 route 已改为实际 Plugin 三个入口的源跨度加纯 CLR 真源依赖，不再批准加载整个插件。
最后完整静态结果为 68 个语义错误，之后仍在编辑，接手必须读最新文件和输出。
68 项分为 CS0117 30、CS0103 26、CS8120 12，不是通过。

当前原任务路径：
`tests/extract_authored_audio_route.ps1`、
`tests/test_authored_audio_review.ps1`、
`tests/test_authored_audio_world_route.ps1`、
`tests/AuthoredAudioWorldRouteTests.cs`、
`docs/current/issue13-dsh-audio-review-20261013.md`。

主审已确认并让其修复：`Group-Object -Property declId` 不读取 ordered 字典键，
把不同常量合为一组；改用实际键表达式，声明键包含路径、所属类型和 offset。
跨 partial 常量须按实际声明补齐；无修饰符的方法也须按 AST 取签名，不用访问修饰符正则。
其余包族或原生边界可以显式 throw，音频核心不能改成恒定 bool。
12 个重复 case 必须追到真实声明和值，不能删 switch 分支、改包号来使生成物编译。
内存语义检查与最终 csc 输入须一致，并补完整读取集合身份、初次 Roslyn 初始化。
现在仅允许静态编辑和内存 GetDiagnostics，不 Emit/csc/exe/Temp/原生。

H 曾把指示误当成“提示词改写”任务，只复述未调用工具；最后一次已明确纠正，
现场看到其恢复实际编辑。遇此情况先核屏幕，给短而完整的执行指示，不改 agent 配置、
不新建终端、不把改写器文案当任务结果。

## 通信与 Shell 陷阱

- 长 terminal 指示多次被本机改写器截断。先读屏幕，再发短而完整的一次性指示，
  核实真实工具调用，不以 send 成功认定开工；不要因静默重复发送整项任务。
- 屏幕若显示“回到底部”，可按已显示的提示向原终端送一次 End，不重启。
  工作完成的未来计划句不等于实现，要区分“将做”与真正文件/工具结果。
- 固定 PowerShell：
  `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`。
  禁用 profile。工具的 shell 字段实际可能仍落 WindowsApps 7.6.6；
  需要绑定版本时显式 `& <上述绝对路径> -NoProfile -File <脚本>`，已实测为 7.6.5。
  不用 Windows PowerShell 5.1，不传 `sandbox_permissions`。
- PowerShell 的 `@all` 要加引号，未加引号曾被当 splatting，报
  `--to requires a value; it was passed with none.`，那次未入队。
- 最近协议文件从 70171C7A... 改成 C3C742C4... 仅为 BOM 恢复。
  四 worker 已发协调消息，不要复用旧 hash 的一次性运行许可。

## 归档、关闭、同步、发布

1. 对每个原 Task 给明确结果和边界，审真实 diff、输入身份、测试及清理回执。
   失败候选也可诚实归档，但归档/终端关闭不是产品接受。
2. 原工作者从实际有效 preamble 发送一次带正确 Task/Dispatch 的 `worker_done`；
   G 已有效结算并归档关闭，A/H4/K2 仍未结算；不由主协调冒发完成，
   不把终端 `done` 当作完成消息，不重新派发 G。
3. 先把原任务、文件/SHA、测试/失败、清理/残留、未接受项保存到 Issue 和当前文档。
   按安装版指南 `worker-release --dispatch ...`。G/A/K 目前是 user_owned，H 是 external。
   若明确 retained/user_takeover/external 且原任务已结算、证据归档完整，
   用户已授权对精确已完成终端关闭；先核无活任务进程，再单独 `terminal close --terminal ...`。
   `release_pending`、`release_unknown` 或 A 的权属冲突不能用 terminal close 绕过，
   必须先按恢复指南处理。不要关闭新主会话或任何非这四个终端。
4. 接受的增量用 `tools/sync_gitea.ps1` 精确 Paths 提交，`refs #N`；
   不全仓暂存，不为部分完成关闭整个 Issue，检查每个待推送提交并核 HEAD/origin/远端一致。
   NAS 不可用记 UNSYNCED。未接受的其他 worker WIP 原样保留。
5. 四个全部收尾后，履行用户已授权的下一版 Release：只从明确审核过的提交构建，
   审包、校验值和验收边界；没做新实机验收就标预发布，不自动部署。
   最新原生接受点仍 V47/p131，正式诊断插件不是新的原生接受点。
   发布或全部终端关闭不等于完整玩家可见同步 Goal 完成。

尚未合并的其他候选包括 C14/C16、E2/I18、I14/I15/B3、F20。
不要为修这些已关闭候选重新拉起 DSH；具体未接受边界读当前状态及对应 Issue。
F20 存在未拥有输出目录仍可能清理/写入等拒绝点；C16 安全入口因不存在的
File.Open 六参数重载失败。不能因为 worker 已结束就批量提交。

## 不可绕过的清理边界

- `local/` 一律现有 `tools/prune_local.ps1` schema 3，两阶段、精确 plan SHA、
  ConfirmQuiescent；不补录旧产物、不换路径、不重试旧 BLOCKED，不直接删目录。
- 两个 K2 旧 V04 根维持 BLOCKED/0 删除：
  `C:\Users\17559\AppData\Local\Temp\etgm-k2-v04-a6c78046640541c9805f0dfadeddb637`，
  `C:\Users\17559\AppData\Local\Temp\etgm-k2-v04-a49c0c6539944823ab3fcc1fe946c14a`。
  PID 5068 后来消失不允许改过滤规则重试。
- B 的旧 915 B 清理计划 SHA
  `52720D5A7703BF7BBED439AEB920133E943EFB4D9FFC4C812EE32708C0E56E0F`
  仍 BLOCKED，不重新 Prepare/Apply。
- #7 曾有 HEAD+Recovery 私有隔离组合被 `rejected: blocked by policy` 拒绝，
  没有产物，不换 shell、工具或工作者代跑。
- 每轮只清理已核定的本轮可再生物，留下必要输入和轻量结果，记录实量及用途。
  不把“整根失败产物都保留”写成已证明最小，也不把清理受阻写成已清理。
