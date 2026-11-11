# 主动道具拒绝确认

2026-11-11，关联[#745](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/745)。最终候选以`458b5d9a`为基线，协议250/0.250.0；协议249由另一顺序整合候选#474使用。本PR不带其未提交代码，合入时保留最新版本增量。

## 修复范围

- 普通Rejected新增明确receipt kind3，不冒充效果已执行或结果未知；首达、迟到、重复答案都可确认。
- 无效果拒绝只等待owner，不等待共享效果消费者；answer[26]回带该次拒绝的原flags。Deferred仍pending、不确认。
- 已终态拒绝入表时单调推进现有watermark；确认记录因容量回收后，迟到的同ordinal原请求不再执行。不新增tombstone或抽象。
- 保留#548带来的Cookie边界桩及源码，移除测试里的旧Reach桩，改抽真实Reach和ComposeRadialSlow；原生Cookie行为不是本suite验收内容。

## 执行与独立核验

编辑→独立checker→独立静态verifier。最终冻结的五份交付：ActiveEffects、Mod、Protocol及ActiveItemAuthorityTests、test_active_item_authority。

- 命令：指定PowerShell7 `-NoProfile -NonInteractive -File <candidate>/tests/test_active_item_authority.ps1 -Label issue745-final250`，timeout120000ms，exit0。**current211项/0失败**，其中本修复25项通过；10种既有变异全部被业务断言检出，变异的非零退出是预期负控，不是current失败。控制组SafetyPath未运行。
- 最终候选按现役主检出构建配置完整编译：`tools/build_review_candidate.ps1 -Target Product -SourceDirectory <candidate>/src -OutputDirectory <TEMP>/etgm-full-745-final250-52 -CompileTimeoutSeconds 120`，timeout180000ms，exit0，**440源/63PNG/18引用，0错误、73警告**。不把全部构建输入说成只来自worktree。
- verifier先确认kind3、owner-only、flags与Deferred局部闭环，随后指出旧R3缺口：先成功1，再全拒绝2..34使旧拒绝2逐出，位置变合法后原2会重执行。最终R4补既有水位及该反例；最终静态核验confirmed，版本与fixture均250。

本机证据：`%TEMP%/active-authority-issue745-final250-20261111-162028-823-a775ec2a/current.run.log`及`result.json`；未过滤包装输出`%TEMP%/etgm-check-745-final250-52/authority.raw.log`；完整编译`%TEMP%/etgm-full-745-final250-52/result.json`。原始编译器警告全文被现役runner清理，仅保结构结果与包装输出。

## 失败保留

R1因缺ComposeRadialSlow编译失败，R2因缺System.Collections/IEnumerator编译失败，均0项行为执行；R3为208/0，但被独立静态反例否定完整闭环，不能作为最终通过。最终250候选重新执行，不沿用旧结果。旧日志未修改。此前加入的固定“实跑/编译通过”coverage文案改为中性范围说明，失败不冒充通过。

## 合入前测试器退役补充

原产品候选`1ae45a13`的测试器尚残留进程镜像SHA与清理占用统计。默认suite也调用进程快照及目录测量，并非仅SafetyPath；旧最终结果确有`deletedBytes/afterBytes`，但两次子进程快照为空，不能据此宣称当次计算过镜像SHA。此遗漏另行修正，旧执行结果及合入前入口BLOCKED记录不改写。

本次仅改`tests/test_active_item_authority.ps1`：删除镜像哈希的计算/字段/验证/比较、目录测量helper、清理前后占用字段/阻断/打印，以及SafetyPath对应哈希和计量引用。保留PID/创建时间/镜像路径/命令行消费者检查、重解析点、排他句柄、CreateNew、精确root删除及删除后存在性验证。不再证明同路径镜像内容不变或预存文件逐字不变；SafetyPath按拒绝/存在性口径报告，不填假0。

编辑代理完成并停止写入后，由未编辑此runner的主会话执行：

- 指定PowerShell7 `-NoProfile -NonInteractive -File <candidate>/tests/test_active_item_authority.ps1 -Label pr762-retirement-suite`，timeout120000ms，exit0，current **211/0**，10个原有业务变异仍全部检出。
- 同命令加`-SafetyPath -Label pr762-retirement-safety`，timeout120000ms，exit0，**30个控制通过**；两次均cleanup=CLEANED，构建根确认不存在。新结果无`imageSha256/deletedBytes/afterBytes/beforeBytes`字段。
- 产品、模型、业务断言和10种变异定义未改，不重跑完整产品编译；完整编译证据仍仅指上述原产品候选。旧专用checker定义要求哈希输入回执，与项目当前规则冲突，本次没有调用它，不宣称由checker执行。

受检目录：`.claude/worktrees/agent-a22149f7091beffa5`，基于`1ae45a13`，唯一runner修改。原始输出保留在`%TEMP%/etgm-audit-20261111-52/runner-retirement-{suite,safety}.log`；结构结果分别为`%TEMP%/active-authority-pr762-retirement-suite-20261111-190114-001-9d281283/result.json`与`%TEMP%/active-authority-pr762-retirement-safety-20261111-190311-043-0866e5e0/result.json`。独立静态核验已确认上述定点退役、保留安全路径与业务定义不变；只核本次runner增量，不扩大为产品/原生验收。

## 边界与清理

未游戏/Unity/Steam/真实UDP/异地四端/跨版本运行、未实机或部署发行，未使用WINDOW。静态核验与离线通过不替代原生完整使用效果验收。

runner已清本轮TEMP生成切片/EXE及完整编译目录/DLL，仅留小型结果/日志。两个本机SDK8.0.423 Roslyn依赖只用于构建、未暂存；活跃候选保留，local/.codegraph/正式插件/用户WIP不触碰。
