# #1158 NPC 当前组合回归与依赖维护

2026-11-16。产品输入 `c5f615e42105f02c91446582e1c41f585ed0d108`，隔离树 `C:/Users/admin/AppData/Local/Temp/etgm-review-npc-tests-20261116`，分支 `test/review-npc-suite-20261116`。只修改测试依赖和 runner；不改产品、Winchester 专测或总文档，不 push/Gitea/部署，不重复完整编译。主线程已执行的 ShopReview、NpcHostAuthority、NpcRewardDelivery 和 Winchester 不计入本报告。

## 执行环境与实际命令

启动核对 cwd/git 根/HEAD/分支，PowerShell 7.6.5、NoProfile；CodeGraph 不可用后用 rg，游戏父 AGENTS 不存在。`$repo` 为上述隔离树；`$game` 为 `C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon`；`$native` 为 `$game/multiplayer_mod/decompiled`，没有 Assembly-CSharp 子目录。

下表命令均在 `$repo` 调用。r3/r4 为 `pwsh -NoProfile -File`；r6 起用 `pwsh -NoProfile -EncodedCommand`，子脚本显式设置：

```powershell
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$OutputEncoding=[Console]::OutputEncoding
```

r7 起子脚本末尾加 `exit $LASTEXITCODE` 保留 runner 退出码。隐藏启动若默认 gb2312，`git show` 的中文源码可能被破坏；不得将这种解析/缺成员错误判作产品回归。参数名保持未引号化，只引号包参数值。所有 runner 使用默认独占 TEMP 输出，未传容易误配前缀的 OutputDirectory。

实际完整参数数组或 EncodedCommand 明文、outer exit、外层日志保留于 `$repo/build/review-npc-1158/<记录名>.json` / `.log`。每份日志打印各 runner 的独占绝对输出目录；该目录内保留 result.json 与编译/行为日志。下列命令用路径变量代替相同的绝对路径，未省略行为选项。

## 正控执行

21 组、合计 3500 检查，行为失败为零，编译/测试/runner 退出均 0；有 errors/infrastructure 字段的组均为零。各组存在重叠检查，合计不表示功能数量或完成率。

| 记录名 | 实际 runner 命令（前缀 `& ./tests/`） | 检查数 |
|---|---|---:|
| replies-r3 | `test_npc_trade_replies.ps1` | 485 |
| schema-r3 | `test_npc_gunsling_task_recovery.ps1 -GameDirectory $game -DecompiledRoot $native -SourceDirectory $repo -Case schema` | 171 |
| tutorial-r3 | `test_npc_tutorial_kill.ps1 -GameDirectory $game -DecompiledRoot $native -IncludeMutations` | 77 |
| blockner-r3 | `test_npc_blockner.ps1 -GameDirectory $game -DecompiledRoot $native -IncludeMutations` | 148 |
| doctor-r3 | `test_npc_doctor_presentation.ps1 -GameDirectory $game -DecompiledRoot $native` | 77 |
| doctor-reconnect-r3 | `test_npc_doctor_presentation.ps1 -GameDirectory $game -DecompiledRoot $native -Case reconnect` | 24 |
| responses-r4 | `test_npc_responses.ps1 -GameDirectory $game -DecompiledRoot $native` | 65 |
| personal-r6 | `test_npc_personal_rewards.ps1 -GameDirectory $game -DecompiledRoot $native` | 477 |
| ox-r7 | `test_npc_ox_sources.ps1 -GameDirectory $game -DecompiledRoot $native` | 150 |
| gunsling-r7 | `test_npc_gunsling_task_recovery.ps1 -GameDirectory $game -DecompiledRoot $native -SourceDirectory $repo` | 192 |
| rat-r7 | `test_npc_personal_rewards.ps1 -GameDirectory $game -DecompiledRoot $native -Case rat` | 204 |
| manservantes-r7 | `test_npc_personal_rewards.ps1 -GameDirectory $game -DecompiledRoot $native -Case manservantes` | 106 |
| manuel-r7 | `test_npc_personal_rewards.ps1 -GameDirectory $game -DecompiledRoot $native -Case manuel` | 106 |
| muncher-r8 | `test_npc_muncher_recovery.ps1 -GameDirectory $game -DecompiledRoot $native` | 296 |
| beetle-r9 | `test_npc_beetle_progress.ps1 -GameDirectory $game` | 53 |
| jail-r10 | `test_npc_jail_key.ps1 -GameDirectory $game -DecompiledRoot $native` | 89 |
| truth-r10 | `test_truth_chest.ps1 -GameDirectory $game -DecompiledRoot $native` | 61 |
| talk-r10 | `test_npc_talk_admission.ps1 -GameDirectory $game -DecompiledRoot $native -SourceDirectory $repo/src` | 97 |
| turbo-r10 | `test_npc_turbo_recovery.ps1 -DecompiledRoot $native` | 280 |
| gunsling-inventory-r10 | `test_npc_gunsling_recovery.ps1 -DecompiledRoot $native` | 165 |
| rainbow-r10 | `test_npc_rainbow_mode.ps1 -GameDirectory $game -DecompiledRoot $native` | 177 |

## 负控执行

内置负控共 56 个：Tutorial 8、Blockner 16、Responses 14、Truth 7、Talk 11。各 result 的 rejected 均 true；逐项 compile=0、test=1，有错误计数字段者为零，具名行为失败成立。Truth 的晚生负控现在唯一命中 DrainEnvironmentReplays 的 Chest 分支，仍检查 status8 在热重试耗尽后保留；没有关闭唯一性检查或改断言。

另选 8 个负控，均 compile=0、test=1、errors/infrastructure=0，并核对下列目标失败。命令沿正控命令增加或替换 Case/Mutation，完整参数保存在记录 JSON。

| 记录名 | 选项 | 检查/失败 | outer exit | 具名失败 |
|---|---|---:|---:|---|
| ox-loss-neg-r8 | `-Case Loss -Mutation SourceLoss` | 28/8 | 1 | destroyed source is terminal |
| rat-source-neg-r8 | `-Case rat -Mutation rat-source-lost` | 184/11 | 0 | rat replacement retains real gift source before first observation |
| personal-cache-neg-r8 | `-Mutation drop-cache-lost` | 453/2 | 0 | teleporter CopyStateFrom transfers personal cache before drop observation |
| gunsling-paid-neg-r8 | `-Case paid -Mutation paid-double-debit` | 11/2 | 1 | next interaction resumes acceptance without another debit or gun |
| schema-legacy-neg-r8 | `-Case schema -Mutation legacy14-rejected` | 149/4 | 1 | current framing/decoder accepts actual format 14 |
| doctor-reconnect-neg-r8 | `-Case reconnect -Mutation Reconnect` | 8/1 | 0 | same-process ready branch republishes retained doctor terminal exactly once |
| jail-restore-neg-r11 | `-Mutation Restore` | 89/20 | 1 | saved key restored without pickup |
| jail-activation-neg-r11 | `-Mutation Activation` | 89/7 | 1 | first native Start is followed by saved mode and conversation restoration |

负控 runner 的退出合同不同：personal/doctor 检出后 outer=0，但结果保持 FAIL；Ox/Gunsling/Jail outer=1。不能仅凭 outer 非零判产品失败，也不能把编译失败或异常当负控检出。共 64 个有效负控，不代表已重跑每套所有历史负控。

## 依赖修改与覆盖边界

- TradeReply 复用主树已经确定的 `int npcShopPurchasing`、`bool npcWinchesterRewardAdvancing` 两字段。
- Ox/Jail/Gunsling 行为组共用 NpcEmptyRecoveryDependencies：shop=null，Winchester 仅空列表/空尾格式；非空明确不支持。GunSoul 类型及读写来自实际产品 codec，业务只支持空枪魂。捕获必须返回实际空结构，因为现 CaptureClientJournal 会读取 waiting。Gunsling 的非空魂堆装备明确不支持；schema 组仍用其独立真实装备与 GunSoul codec。
- Personal、Turbo、指定枪库存组补 null-only GunSoul 调用边界；Personal 的 Winchester 安装/追踪为旁路空适配，不验证 Winchester 恢复。Responses 的新增安装依赖也是空适配。BigShotgun 在 Personal/Truth 组为误入即抛出的范围边界。
- Jail 补当前 IntVector2 构造和 Clone 字段；严格当前 CJ17、真实旧 CJ12、拒绝 CJ11/CJ15/CJ18，保完整性和非客户端 kind 拒绝。未放宽为“任意当前版本”，未替换真实交易 codec；旧 schema 检查仍在，新增 CJ15 与未来格式分开断言。
- Rainbow 提取真实 ValidShortcutRoute，新增 run/branch 字段和既有风格的无关 hook/income reset 替身；实际 FloorDescriptor/原生 Rainbow 分支仍执行。三个 checkpoint source checks 仍只属源码断言，不是完整磁盘/调用者执行。
- Truth 提取真实 ClientRecoveryEnvironmentHeld，补其恢复状态字段；晚生负控仅收窄到原目标成员的唯一文本，不修改产品或行为期望。

全部属于 CLR 产品方法、真实 codec、部分提取原生方法与 Harmony 模型执行。Unity/完整 PlayMaker 调度、像素/音频、真实网络和磁盘、Steam/LAN、四人及正常全流程均未验；未用 WINDOW，N/T 不适用。没有重新编译完整产品，也没有把本次测试作者自查当独立静态审者接受。

## 旧失败和清理

主树 r1/r2 不改。这里 r3/r4 的缺依赖编译失败，r5 的包装器误把参数名引号化，r6 空 GunSoul 捕获导致行为组异常，r8/r9 的剩余依赖错误全部保留。r6 Ox runnerExit=2 而旧外层=1，r7 已保真实退出。r9 Talk 误传仓库根（要求 src）；Truth 正控61/0后负控定位两个匹配，整轮 ERROR，r10 才通过完整七负控。未把这些旧失败改成 PASS。

每个实际创建输出的本轮 runner 均按既有路径/祖先重解析点/owner/活跃消费者检查完成 scratch 或生成输入、EXE、依赖副本清理，result 未报告 cleanup BLOCKED；编译失败轮次也保留日志并清生成物。r5 参数绑定失败未创建 runner 输出。当前只保轻量日志、命令记录与 result，供主线程汇总；不触碰其它工作者、local、正式插件、资源或存档，不续删历史被拒产物，不绕保护。

## 独立源码静核与发行措辞核对（分别于执行）

此前 NPC A 独立静核针对只读 release-review 的 `v0.284.0..c5f615e4`，未确认新增产品回归；既有 Lost 同层重复 Gift 与 Synergrace 已付款/选定奖励/普通地面箱未持久化仍成立，已即时回报。具体真实 FSM 及最小修复边界见 `docs/current/evidence-npc-audit-20261115/peripheral-services.md:73`、`:74`；这不算执行通过。

收尾只读 `C:/Users/admin/AppData/Local/Temp/etgm-release-review-20261116/build/release-review-20261116/issue-*.json` 中 NPC A 23 张原票正文及全部34评论，逐票数量与 metadata 一致：986/989/991/992/994/1001/1002/1003/1004/1013/1021/1035/1046/1047/1052/1059/1065/1073/1076/1081/1091/1096/1101。未重做源码全审，NPC B 的独立发行核对不包含在这里。

对照主树 `docs/current/RELEASE-v0.315.0.md:28` 至 NPC 表与`:60`边界：未见 NPC A 超范围验收声明；商店0/4、Synergrace/Lost/医生本人服务缺口与原票边界一致。两处建议回主线程处理，未修改 docs：第28行“原奖励落地只绑定一次”不准确表达#991，应改“先绑定后落地时补记同一奖励的落地事实”；第30行#1059仅概括来源，遗漏传箱缓存随 Drop/恢复保个人来源及 Mimic/Glitch 接主机原生入口，可补一句，同时保 Glitch 全流程只静核、未实机的限制。#1065若需更完整，可把“来源和消费”扩为“来源、持有/消费、个人锁及NPC状态同层恢复”。

## GunSoul 新尾字段接入后的限定复验

收到主线程通知后，在保留99d19b6a修复的隔离树合并主树 `62c2698cd34fd67262fac690525f9770185d7aeb`，本地合并提交 `93d922d32b9f9075b1880fff0db1ff7459e63c4a`。包含主树 GunSoul `f5b8608c`（原54e6b9d0），本节执行时产品 src 与62c一致；新增补丁只改六个测试/说明路径，不改 ShopRecovery 或 Winchester 专测。主线程后续315版本及0848e3d3不在本轮产品输入中，本节不得标作最终315全套通过，前文3500项也仍属c5f组合。

补共享替身两个实际uint字段 `gunSoulCompletedSequence` / `gunSoulWorldOnlineStartSequence`。新schema使用真实c5f的CJ17 writer生成无尾段旧输入；当前实际codec验证null、显式0、9、uint最大值，并与非空task/jail/trade/Ox/GunSoul共存；部分尾段1–3字节、额外后缀拒绝，完整去掉4字节可读为unknown。新增长度检查针对协议uint布局，不是文件身份或逐字节回执。监牢执行真实Capture→Encode/Decode→RestoreTransaction，确认团队37与个人0独立，覆盖旧journal把旧运行序号91复位为0。未执行实际团队位移/复活，不扩大为枪魂行为验收。

四组正控重新执行，共690检查、零失败，compile/test/outer均0；schema/errors与行为组infra为0：

| 记录名 | 执行命令（仍用前文UTF-8子pwsh包装、默认专属TEMP） | case/检查 |
|---|---|---:|
| schema-r13 | `& ./tests/test_npc_gunsling_task_recovery.ps1 -GameDirectory $game -DecompiledRoot $native -SourceDirectory $repo -Case schema` | 11/256 |
| jail-r13 | `& ./tests/test_npc_jail_key.ps1 -GameDirectory $game -DecompiledRoot $native` | 22/92 |
| ox-r13 | `& ./tests/test_npc_ox_sources.ps1 -GameDirectory $game -DecompiledRoot $native` | 18/150 |
| gunsling-r13 | `& ./tests/test_npc_gunsling_task_recovery.ps1 -GameDirectory $game -DecompiledRoot $native -SourceDirectory $repo` | 9/192 |

四个新定向负控均compile0/test1/outer1，errors/infra0，逐项核具名FAIL而不是只看退出码：

| 记录名 | 相对上述schema或jail命令的选项 | 检查/失败 | 命中的目标 |
|---|---|---:|---|
| schema-world-lost-neg-r14 | schema加 `-Mutation world-cursor-lost` | 253/6 | 写入尾段长度、团队序号与个人/终态Ox独立保存 |
| schema-world-required-neg-r14 | schema加 `-Mutation world-cursor-required` | 126/16 | 实际旧CJ12/13/14/17、移除完整尾段和unknown不可被强制读取破坏 |
| jail-world-capture-neg-r14 | jail加 `-Mutation WorldCapture` | 92/2 | journal捕获团队序号与个人复活独立 |
| jail-world-restore-neg-r14 | jail加 `-Mutation WorldRestore` | 92/2 | 持钥匙事务装回已保存团队序号；旧journal重置为0 |

记录仍位于 `$repo/build/review-npc-1158/<记录名>.json/.log`，本次JSON明确sourceHead、productBase、完整子脚本和outer退出码；各日志打印TEMP result路径。r12旧schema171/0只覆盖缺省null，未声称覆盖新尾段；r12 jail/Ox各两个缺字段编译错误保留。r12外层存在非终止Test-Path参数写法错误，三个runner仍实际执行且各自结果保留；r13起先正确括号化存在性检查并设置Stop，不覆盖旧目录。

本轮全部runner结果均记录生成物/scratch按原保护清理、保留日志，无cleanup BLOCKED；未绕保护、未删旧失败。diff检查与本次限定路径自查完成。未重新做产品独立静核或完整编译，不复用主线程Shop All221/0作本工作者执行证据。
