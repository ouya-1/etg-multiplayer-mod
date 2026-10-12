# #20：三批小范围执行准入清单（仅审查）

日期：2026-10-12。关联 [Issue #20](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/20)。
本轮接续基线：`452320e1b52615801dae4b136c65577ae86d00ac`；开工重新读取父子规则、fetch，
核查 #20 评论 219/223 后，以评论 226 登记范围。**不重做上一轮入口审查，不启用 Apply，不删除。**

## 本轮结论

从现有盘点中选了 3 个小批次，逐一核对 **33 文件 / 705,677 逻辑字节**：

| 分类 | 文件数 | 字节 | 决定 |
| --- | ---: | ---: | --- |
| 可提交另审的候选 | **7** | **46,821** | 6 个精确冗余日志 + 1 个可恢复测试源码副本；不是执行许可 |
| 保留来源证据 | 12 | 434,715 | 各批 result、sources、references 和 runner |
| 本轮保留的嵌套输入 | 12 | 205,257 | 来源已证实，但不扩大旧计划直接文件范围；有通用审核消费者 |
| 未知、保留 | 2 | 18,884 | 两个 p127 旧测试源码副本未找到同版可恢复输入 |
| 所选范围命中已查真实策略拒绝 | 0 | 0 | 独立排除集合见下；不等于穷尽不可用终端历史 |

**批准执行 0、删除尝试 0、实际删除 0、回收 0。** #20 保持开放，因为仅完成候选事实审查，
尚缺独立执行评审、静默窗口和抗竞态/中断验证。本轮不修改 `tools/prune_local.ps1` 或其测试，
上轮 43 项只读/拒绝断言仍不能当作真实删除验收。

## 具体范围与日期

下列目录均位于绝对根
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\`：

| 代号 | 目录 | 本轮调查前、结束复核时的文件数/字节 |
| --- | --- | ---: |
| A | `floor-readiness-native-20261011-000256-427` | 11 / 233,657 |
| B | `floor-readiness-native-20261011-005500-821` | 11 / 233,657 |
| C | `floor-readiness-native-20261011-174308-478` | 11 / 238,363 |

每个代号都指这个完整路径，不是任意同名前缀。**Before 继续为 `2026-10-12`，不放大**：
三批都在 10 月 11 日，足以覆盖本轮；10 月 12 日 #17 活跃产物不纳入。
原 `local/prune-20261012-191541-775/plan.json` 中只有三批的 9 个直接命中文件，共 65,705 字节。
本轮进一步分类这 9 项，并只读核验旁边 24 个保留文件；不重跑大盘点，不改旧 plan/manifest。
原计划 SHA256 仍为 `0BEE0EF79ACFFE60E62C519130EDF57D7E9A71D7A16A3B0235594C5F109A7DB6`。

[逐文件 JSON](issue20-admission-20261012.json)列明每批绝对目录、每个相对文件名、字节、完整
SHA256、分类和生成来源引用。目录与文件名组合即逐一核实的绝对路径。没有使用扩展名或日期
自动推断“可删”，也没有将本 JSON 伪装成可传给 Apply 的计划。

## 七个候选：逐文件事实

以下散列为阅读方便列前 12 位，**完整 SHA256 以 JSON 为准**。

| 完整相对范围（接上述绝对根） | 字节 | SHA256 前缀 | 具体理由 |
| --- | ---: | --- | --- |
| `floor-readiness-native-20261011-000256-427/il-test.log` | 2,609 | `40733D75966E` | 内容与 A/result.json 的 ilOutput 按 CRLF 拼接、补末尾 CRLF 后逐字相等 |
| `floor-readiness-native-20261011-000256-427/real-api-compile.log` | 9,420 | `C056946144B6` | 同上，匹配 A/result.json 的 compileOutput |
| `floor-readiness-native-20261011-005500-821/il-test.log` | 2,609 | `40733D75966E` | 匹配 B/result.json 的 ilOutput；不是仅因与 A 同哈希而删 |
| `floor-readiness-native-20261011-005500-821/real-api-compile.log` | 9,420 | `8AE664E38F3C` | 匹配 B/result.json 的 compileOutput |
| `floor-readiness-native-20261011-174308-478/il-test.log` | 2,639 | `BA0B6BCA3FF1` | 匹配 C/result.json 的 ilOutput |
| `floor-readiness-native-20261011-174308-478/real-api-compile.log` | 10,308 | `81630245DA21` | 匹配 C/result.json 的 compileOutput |
| `floor-readiness-native-20261011-174308-478/FloorReadinessNativeIlRegression.cs` | 9,816 | `B60022BA2DB5` | 复制来源明确，result.fixtureSha256、实物和现行受 Git 管理的 tests/FloorReadinessNativeIlRegression.cs 完整哈希一致 |

### 生成链，而不是后缀推断

实际读取 `tests/test_floor_readiness_native.ps1` 与 C 批内副本；三批 runner 的 SHA256 均为
`934961E06DC6FD96C86E4E154AA1ADD149032C392E41FB4DBD4480BD5EDCA583`，与现行脚本相同。

- 11–15 行：从现行 `src/*.cs` 复制到新批次 `src/`，记录 source/snapshot/hash。
- 16–34 行：记录引用身份，复制测试 fixture 与 runner，写 sources/references 清单。
- 37–46 行：由 Framework64 v4.0.30319 的 csc，按本批源清单和引用构造 rsp，调用
  `csc /noconfig @<本批 real-api-compile.rsp>`；输出同时存进日志和 result.compileOutput。
- 53–63 行：编译 `FloorReadinessNativeIlRegression.cs` 与 `src/BossRushRoutes.cs` 的 IL 检查器，
  读取测试用程序集做元数据检查；输出同时存进日志和 result.ilOutput。
- 72–81 行：result 保存输出、fixture/runner 散列和历史运行边界。

历史 result 为 A/B p127、281 源，C p131、287 源，RequireRecoveryIntegration=true；
metadataOnly=true、deployed=false、native execution=false。上述命令链从 runner/result 复原，
**没有原终端完整参数回放，也没有本轮执行编译器/检查器**。仅凭复制到 local 的 runner 路径直接运行
还会改变其 ProjectRoot 推导，不建议这样重放。

6 份日志都做了 `ReadAllText` 与 result 对应数组的区分大小写完整文本比较，6/6 相等，
不是只比行数或是否出现 PASS。保留 result 即保留这些历史输出内容，不另复制日志入 Git。
旧 result 的成功记录不扩张为 Unity/Steam 或本轮测试成功。

### 现行消费者、回退与活跃用途

精确搜索当前受控 tools/tests/docs 与已有轻量本地台账，发现的 B 固定引用是
`local/sync-implementation-20261009-084000/floor-deadline-candidate-20261011-0100.md:60`
指向 B/result.json，保留不影响它。现行生成器从当前 tests/src 输入生成新批次，不将三批旧日志
或旧 fixture 作为固定输入。没有发现它们承担当前接受基线、必要回退或 #17 活跃候选职责。

但不能宣称“完全无消费者”：`tests/FloorReadinessAudit.ps1` 的显式 `-Native` 参数仍可指向旧目录：
23/32 行读 result/sources，82–84 行读取每个 snapshot；219–222 行会把存在的日志列入 rawEvidence。
删除日志会改变**旧证据枚举**。旧批完整输入先前已退役，当前原样重放本来就缺 DLL/其他源文件；
本轮没有运行该旧审核或将缺输入包装成通过。执行前仍需相关维护者确认没有临时手工消费者、
没有需要保留原文件名的活跃调查。找不到进程引用不等于获得此确认。

## 二十六个保留文件：事实与边界

| 每批内文件 | A 字节 | B 字节 | C 字节 | 决定与理由 |
| --- | ---: | ---: | ---: | --- |
| `FloorReadinessNativeIlRegression.cs` | 9,442 | 9,442 | — | A/B 同哈希 F934C37BFA5A…，与现行输入不同；虽有 result 绑定和复制命令，未定位可恢复的 p127 同版输入，未知保留 |
| `result.json` | 20,317 | 20,317 | 21,275 | 精确保留上述日志内容及运行边界、源身份、历史失败/成功事实 |
| `sources.json` | 113,023 | 113,023 | 115,479 | 本次源绑定证明；清单中已删 snapshot 仍按历史原样保留，不改写成现存 |
| `references.json` | 4,367 | 4,367 | 4,367 | 保留历史编译引用身份，未把外部游戏程序集复制进本轮证据 |
| `test_floor_readiness_native.ps1` | 6,060 | 6,060 | 6,060 | 当前来源核验所用生成 runner；并非每个副本永久需要，下轮可另审证据去重 |
| `src/BossRushRoutes.cs` | 2,724 | 2,724 | 2,724 | sources 唯一绑定 + 现行 src 同哈希；属于通用审核 snapshot 输入，本轮不扩大到嵌套删除 |
| `src/MineCartSeats.cs` | 36,806 | 36,806 | 36,806 | 同上 |
| `src/NpcTradeLedger.cs` | 21,315 | 21,315 | 21,315 | 同上 |
| `src/NpcTradeWire.cs` | 7,574 | 7,574 | 7,574 | 同上 |

A/B 旧 fixture 的 Git 路径历史只定位到初始导入，未找到 F934… 对应的受控版本；
“同样复制了两份”不证明现已可重新生成，因此不拿它凑候选数量。
12 个嵌套源码虽**已证明是复制品**，也不是必须永远保留：本轮刻意把首个执行边界限制在
旧计划直接项；以后若评审完整退休旧 Native 重放，可以单独决定这些文件，而不是本轮自动扩张。

## 真实策略拒绝：独立排除，不与代码门禁混淆

本轮只读核对旧退休计划和回执，发现三批的 849 个**其他** DLL/EXE/rsp/源文件已列入历史删除；
33 个本轮现存文件同时位于旧计划的 retained 集合。剩余 v3 计划中这三批删除项为 0，保留项仍 33。
旧首轮回执整体 FAIL 的具体错误是
`Target changed or violates retention policy: ...\local\gitea-sync-test-8jpy2i11\remote.git`，
不是这 33 项遭沙箱拒绝。v3 回执 PASS 也不是本轮 PASS。
两个计划与结果的完整 SHA256 在本轮 JSON，不修改旧记录。

下列已记录的真实阻塞及保守继承范围独立排除，**不调用、不重试**：

| 范围 | 证据及事实 |
| --- | --- |
| `build/fullrun-coverage-test-20261012-005254-572` | `cleanup-verification-20261012.json`，1741 文件 / 25,226,667 字节，真正执行策略阻塞 |
| `local/issue5-owner-transition-20261012/` 及旧回执的关联 build/ledger 目标 | `issue5-owner-transition-20261012.json`，整条命令启动前 `blocked by policy`；不是每个文件独立重试 |
| `local/issue5-world-channel-20261012/` | 该轮 JSON：before01 真正拒绝；后续同类残留继承排除，未伪造新的逐项拒绝 |
| `local/issue17-projectile-reflection-20261012/` 及当天其他 `local/issue17-*/` | before01 真正启动前拒绝，后续同类保守排除；最新 lease-discovery 的残留另有 cleanup 记录。当天活跃所有权也独立禁止纳入 |
| `local/gitea-sync-test-*/` | `local/gitea-migration-20261011/omp-local-audits-report.md:88` 与分类记录明确有策略拒绝；与退休脚本内部 retention validation 失败分开看待 |

所选 33 项与以上已查范围**不相交**，两个历史计划也未尝试删除这些 retained 文件。
这是“已查证据未发现先前策略拒绝”，不是证明所有不可用终端历史不存在拒绝；
后续若补充证据命中候选，立即转入排除集合，不换命令重试。

上轮 `BLOCKED_REVIEW_REQUIRED` / `APPLY_DISABLED_REVIEW_REQUIRED` 是当前 schema 2 的
**代码门禁**，不是新的沙箱拒绝；本轮既不借它给 7 项贴“真实策略拒绝”，也不自行解除它。

## 路径、占用和竞态：已核实与未获准的部分

2026-10-12 19:36:03 的只读核查逐一覆盖 33 个实物及到 `G:\` 的 13 个唯一祖先路径：
未见重解析点，文件为 Archive，所有者均为 `OUYA-PC\17559`，长度及 SHA256 见 JSON。
结束时再次逐项核对文件集合/长度/散列，三批文件数和总字节保持不变。

同一时点 CIM 路径/命令行匹配三批的 3 个进程都是本轮观察命令的 shell 祖先；176 个进程
缺 ExecutablePath 或 CommandLine。没有输出原始命令行，没有结束任何进程，
**没有获得“无占用”许可**。本轮也未取得排他句柄、文件 ID/硬链接数或保证目录不能被替换；
这些是另行执行准入条件，不将普通路径/哈希检查冒充抗 TOCTOU。

## 窄执行设计（未实现、未验证）

建议另审时先只考虑 **A/il-test.log，1 文件 / 2,609 字节**作为 canary，其他 6 项不得连带授权。
前提不是“扩展名是 log”，而是本轮已验证的生成链与 result 精确内容仍成立。

1. **独立复核**：批准字面绝对路径、长度、SHA256、保留 result 身份及消费者确认；
   维护独立真实策略 denylist。任何未知、命中 denylist、路径扩大或当前依赖改变，都拒绝。
2. **静默窗口**：由拥有该输入的维护者确认无活跃手工/自动消费者，不与 #17 工作混用。
   CIM 仅提示；不可读进程信息需外部确认，不能自动略过，更不能关闭他人终端来满足条件。
3. **同一对象复验**：规范化并拒绝根外/设备/UNC 别名、ADS、重解析祖先及目标、多硬链接；
   未来实现需核最终句柄路径、volume/file ID、长度和 SHA256，并以受限共享保持文件身份。
   祖先目录替换也须防护。**Get-FileHash 后再按路径 Remove-Item 不足以消除竞态**。
   Windows 文件/祖先稳定句柄及句柄级删除方案须另做实现和验证，不能在本文件里口头视为已解决。
4. **中断留证**：候选和保留证据复验后，先写并刷盘 intent，才能进入可能删除阶段；
   记录每项未开始/待确认/已删除状态。回执无法安全写入则不得删除；异常或中断就停止，
   不自动续跑、不把缺失文件默认写为成功、不改写旧 plan/manifest。
5. **唯一入口**：上述条件经另审接受后才能讨论修改 `tools/prune_local.ps1`；
   当前仍禁用 Apply，本清单本身不构成更改闸门或执行授权。

### 需要补的负控，不是本轮通过项

| 验证设计 | 预期拒绝/留证行为 |
| --- | --- |
| 同名替换、同长度改内容、源或保留 result 改变 | 任何身份不一致，整个窄批次 0 删除 |
| 根/中间目录 junction、符号链接、检查后换父目录、ADS/硬链接 | 非重解析或对象身份不能保证则拒绝；不能沿链接操作 |
| 另进程读取/映射/写入、取得许可后新消费者打开、权限信息不全 | 句柄/静默条件不满足即停止，不终止他人进程 |
| denylist 命中但生成来源与哈希完全正确 | 在任何删除系统调用前拒绝；不用真实旧拒绝目标做实验 |
| intent 写入失败/磁盘满/删除前后中断 | 不发生无记录删除，保留待确认状态，不自动重试 |
| 注入未知旧 fixture、JSON/runner、嵌套源、当天 #17 或正式插件/存档 | 硬范围拒绝，不自动拓展清单 |

将来如获准做这些验证，只能在预先声明的新微型夹具目录；本轮不生成夹具、不调用任何删除命令。

## 本轮产物、容量及提交边界

本轮输出目录仅 **`docs/current/`**：新增本 MD 与同名 JSON，按需更新 STORAGE_CLEANUP.md。
两份新证据从 **0 文件 / 0 字节**增加到最终量测值（记录于 STORAGE_CLEANUP.md）；
用途为下一次独立执行准入审查。未复制源树、日志、旧计划、API 评论快照或数据库，
未新建 local 文件、测试输出、可再生缓存，故无本轮新增 local 临时物等待清理。
三个调查目录前后均 **33 文件 / 705,677 字节**，保留用途如上；不将只读调查说成清理完成。

只提交这 3 个清理专用文档，不暂存主助手产品改动；提交前检查索引，按 `refs #20`
通过 `tools/sync_gitea.ps1 -Paths` 同步。#17 的输入/候选未受影响，不制造重复 #17 通知。
没有产品源码更改、部署/游戏启动、V48 或全 Mod 同步完成声明。
本轮交付到此，不自动扩张到其他批次；等待用户下一条指令。
