# 环境 Alive 与未确认伤害事务

关联 [#874](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/874)。基线 `814cd537`；独立分支交付，当前主线 `fd7fd612` 的融合由另一会话另检。本票只修 Alive 误取消，不混入请求乱序账本 #875，不改变协议。

## 当前主线组合

2026-11-13，当前进度：已勾 3/3（本轮 +0）。正常融合PR877最新18f2e144到已接受PR878/S1主线，受检`5238a2cf`；只产品Alive gate，不回退wire255/compat264、S1与首枪。原退役台账/失败不改。

主控非编辑实际三入口各一次：完整461源/63PNG/18refs、compiler0/0diag100warnings；当前local完整5case共30Check/0失败、两compile/run0；旧Major137/0、Terminal49/0、四compile/run0。三outer0/noTimeout、前后clean/frozen；local3警告（1×CS0414+2×CS0649）、Terminal18（17×CS0649+1×CS0169），Major日志无warning。控制区只跳历史negative，完整fixture/提取/flags/30秒/清理保，适配、当前source及数值原文已分立限定核完，已PR879合入main并关功能/原877，3/3(+0)仅离线、实机未验。

原正30/负18项3fail与旧parse/compile/legacyouter1保Git，退役peer输出不复用。完整SDK/原生HP/World收包/像素未验，未WINDOW或实机。当前日志已归档后退役重复streams，交付后退役旧Weapon DLL，保当前Env/回退S1与轻量结果/来源依赖。见[当前执行](evidence-weaknet874-20261113/current-r1/execution.md)。

## 产品修复

`HandleEnvironmentState` 原先把同对象的新权威状态当作全部上行事务的回答。两次普通非致死伤害各生成独立事务，仅第一笔被主机收到并执行时，HP90 的 Alive 包会把尚未主机准入的第二笔也从 pending 清掉；原重试不再枚举它。原生 Projectile→Major 五参数调用与非仿真 UDP 的发送所有权已分别限定静态核验，不是公网/原生复现。

现在只有 `status != EnvironmentAlive` 才调用原对象级清理。Alive 继续原 HP/revision/replay 流程；精确 ACK、Busy、节流/截止与所有既有非 Alive 清理条件不改。重复 Broken 的原特殊路径保留。没有新 guard、备用通路、ACK 字段或普通账本改动。

## 实际执行

编辑者停止写入后，main **非编辑执行者**运行固定入口；不是独立 checker 执行。现有 checker 定义仍要求已取消的哈希收据，能力冲突保留 BLOCKED，未改代理定义或权限。

| 检查 | 实际结果 | 边界 |
|---|---|---|
| 最终新局部回归 | candidate compile/run0，30 checks/0失败；实际 Git 原版同完整 fixture compile0/run1，18已执行 checks/3失败 | 五个 case 在首断言失败时结束；18不是另一套测试，3不是三个独立产品缺陷 |
| 旧 Terminal 完整 CLR | compile/run0，49/0 | 来自 legacy-r2 的 Terminal 子检查；该轮 outer1/Major compile1 保留，不能写整轮通过 |
| 旧 Major 完整 CLR | major-r4 compile/run0，137/0 | 五参数/HP 模型及原断言保持；模型不是原生 Major 方法执行 |
| 完整产品编译 | 460源/63资源/18引用，compiler0、0错误、100警告 | builder汇总，不是逐警告审查；没有运行游戏 |

新局部实际切片覆盖 Capture→Send→Register→State→ACK→Retry→Host admission/drain/apply/publication 和完整产品 TransactionLedger。第二初始数据报明确不交给主机；收到第一 Alive 后，精确第一 ACK 只退休第一笔，原第二 txn 在原期限重试，主机仅一次补伤害，HP100→90→80。另验重复/旧/新 Alive、邻对象、Busy、重复请求、可信 Broken 与无 pending 状态。

原 fixture 的 native ApplyDamage、绝对 HP 回放、Unity/Harmony、发送/选择数据报交付、world lookup 为明确模型边界。未执行原版完整 World/Session dispatcher、真实 UDP socket/Steam、原生 HP/VFX/像素或其它 kind 的真实 ABI。新 fixture 的 Torch/Water kind 最后校正为14/15，并重跑新局部；这些分支仍未执行，不能借此宣称其 ABI/行为通过。

## 失败与输入关联

- 第一提取 parse 因 `EnvironmentSendBurst` 声明/引用双匹配 BLOCKED，改为声明抽取后 parse0；parse不代编译。
- local-r1 两侧 compile1：缺 System.Collections 与 System.dll；行为 NOTRUN。旧 Major/Terminal r1 缺当前 Torch/Water/Curse 分流依赖，行为 NOTRUN。
- 修依赖后 local-r2 正30/0、原18/3；legacy-r2 Terminal49/0，Major仍10个 API 编译错误，outer1。
- Major-only r3 剩1个静态 EnvironmentId 编译错误，行为 NOTRUN；修声明后 r4 137/0。错误10→1→0，未出现连续两轮无进展。
- full-r1 之后产品未变；Terminal-r2、Major-r4 后各自输入未变。main 核最终六个暂存输入：相对 r4 仅新局部 fixture 两常量及正式收录的 legacy adapter；adapter 与已执行入口文本相同。最终 local另跑，旧已过检查不重复。
- 同基线将 editor 暂存 binary diff 用 `git apply --3way` 应用交付分支；main 核六个实际文件与受检候选一致。Git/停写/输入沿用与应用关联为 main 执行来源，不冒独立 verifier 执行。

独立 Opus 分别限定核验产品/新 fixture/runner、旧 fixture 未削弱与完整抽取/实际 Major/Terminal 原文/full结构收据。原两核预算已耗尽时未独立读取最后关联补证，该缺证保留，不改写旧结论；最终局部原文与新增输入另窄核。详情见[原始结果](evidence-weaknet874-20261113/result.json)和[核验范围](evidence-weaknet874-20261113/verification.md)。

## 可复现入口与清理

仓库指定 PowerShell 7 可执行文件为 `$P`，候选根为 `$C`；外层超时120000ms，CLR子进程30000ms，完整编译90秒。输出必须是新的独占 TEMP 目录：

```powershell
& $P -NoProfile -NonInteractive -File "$C\tests\test_environment_alive_pending_temp.ps1" -SourceRoot $C -OutputDirectory "$env:TEMP\etgm-env874-local-new"
& $P -NoProfile -NonInteractive -File "$C\tests\test_environment_legacy_temp.ps1" -CandidateRoot $C -OutputDirectory "$env:TEMP\etgm-env874-legacy-new" -Suite Both
& $P -NoProfile -NonInteractive -File "$Main\tools\build_review_candidate.ps1" -SourceDirectory "$C\src" -OutputDirectory "$env:TEMP\etgm-env874-build-new" -CompileTimeoutSeconds 90
```

原 wrapper 整体的旧哈希、静态机械门、baseline/mutation 模式 **NOTRUN**；正式 adapter 只运行原完整 CLR fixture 与产品抽取区，不将未运行门记通过。

每轮入口已核 TEMP绝对路径、祖先/重解析点、owner和活跃消费者，删除本轮生成 source/ledger/exe/私有 DLL；保轻量 result/原始编译运行日志。旧失败不改写、不保整套运行副本。历史 tracked local 的工作树未强删，local只允许现役 prune；不触碰正式插件、资源、存档配置或 .codegraph，不统计回收字节。

## 本轮交付与退役

PR [#877](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/877)，源码/轻量证据提交 `4ca87f26`，远端一致；Issue正文已回读3/3（本轮+3），只指原三个离线子项。当前主线融合尚待另一会话实际检查，功能票未以本候选直接关闭。

独立核验结束后，main核11个确切owned TEMP输出中的每份result/log已完整归档在该提交；原生PowerShell7先只读检查，再重核绝对路径/祖先与叶重解析点/SID owner/无活跃消费者，仅删除已归档的重复输出目录。三parse、local-r1/r2/final、legacy-r1/r2、major-r3/r4、build-r1已退役，原失败/raw/result内容在Git保持；旧路径失效不伪造重跑。未来主线融合须重新生成输出。

保留活跃candidate/delivery及来源patch/scripts，含历史trackedlocal不强删；未触碰其它TEMP、正式插件/资源/存档/.codegraph/WIP，无本轮清理阻断、无回收字节统计。

本轮未实机、部署、发行或使用 WINDOW；#450/#576历史验收与失败保持，父 #6/#10 不因本票交付关闭。弱网项目全量审查仍未完成。
