# Boss附属分片组装

2026-11-12，refs #857。基线 `2c5e744a`，隔离候选只改BossChildrenWire及其测试/窄runner；不涉及具体Boss表现驱动。最新主线组合另核。

## 当前接收

2026-11-12，PR870已合入并关#857/原862，保3/3(+0)、实机未验。完成Boss/Hover重复stream与旧849 DLL清理，保Git原文、当前Wire/回退473及真实ParserRoot依赖，不碰local/旧拒绝/正式资源。基线已接受PR867/main `6f8d344c`，正常融合原PR862/863，兼容263/wire255保。实际当前候选`24196a6f`：非编辑完整460源/63PNG/18refs、compiler0/0diag/100warnings；完整fixture单侧compile/run0、VALIDATION742、TRACE published120、总4521Check0失败，各一次。控制区runner只去旧base取源/编译/run并显式CandidateRoot/独占Output，原完整fixture/flags/超时/清理保；源码及适配、当前数值原文分别独立限定confirmed；outer/Git/物理清理未由原文核亲证，保执行者来源。原r1CS2021与修前指定首FAIL保未重跑，实机未验。见[当前执行](evidence-weaknet857858-20261112/current-r1/execution.md)。

## 修复

合法附属帧每包15部件、最大64。原单pending在N首片→N+1首片→N尾片持续交错时，前一首片被丢、尾片又被判旧，即使无丢包也没有完整发布。

Assembler改为两个按序号排序的pending槽。完整且新于applied才发布；发布后清不新于applied的槽，第三序号只淘汰最旧。按观测到的帧排序，不要求seq差1（主机计数跨Boss共用）。原Valid/ValidPayload、重复片/跨片key、override尾和回绕判据保留；没有无界缓存、ACK或通用抽象。

## 固定执行

编辑者仅实现/静态语法，主编排非编辑者冻结三个暂存路径后执行。外层每命令120000ms、局部child30000ms、完整编译90秒。

- r1局部：base编译exit1/CS2021，runner把`-out:`与全部source拼成一项。正负行为均未运行，不作产品失败/负控成功。原错误与参数原文保留。
- 编辑者只在runner两处给`('-out:' + exe)`加括号，产品/fixture不变，无自主执行复验。
- r2局部：base compile0/run1，先原校验713检查通过，再精确失败于`50/60ms overlap completes frame 0 at 60ms`。异常早停，后续新增案例未运行，不能将4521项都算负控。
- r2候选：compile0/run0，原校验742检查；120帧16部件指定交错全部发布，加最后pending尾片，4521检查无失败。0/15/16/64、五片反序/重复、第三序号淘汰、长期缺片最多2槽/后完整帧恢复、结束/回绕/非连续共享计数双Assembler、非法交错/override等正常执行。
- 原单pending契约中的一条断言仅在base mode保持旧期望；其余原格式校验保留。同一新增trace断言两侧运行，负控不拿编译失败当成功。
- 完整产品r1：458源/63PNG/18refs、compiler0/0诊断100warnings。r2仅runner参数变化，产品source集未变；该完整编译仍只证明这个产品候选，不证明runner行为或最新main组合。完整compiler原文/response自清，结构摘要级证据。

[原始命令与结果](evidence-weaknet857-20261112/result.json)保留r1失败、r2局部stdout/stderr和完整JSON。前后暂存范围/HEAD不变，无unstaged/untracked，main在同基线3way应用交付并核三个actual files相同。独立Opus（12调用、4源码文件）亲读补丁/实际三candidate文件和按Boss隔离消费、r1错误、r2正负raw/exits及fullJSON，限定confirmed。原fullcompiler/rsp和生成程序集已清不可全文重核；冻结/前后Git/同基线apply文件一致为main执行来源，非verifier命令。最新组合另核。

## 限定

局部编译完整真实Wire/Protocol/ReliableStream，不是抄模型。没有具名Boss count>15资源/日志/实机样本，不宣称实际Boss必触发；本票只给定50/60ms交错范围，非任意长重排保证。消费端无完整首帧时缺表现、已有完整包时继续旧姿态，非退休Boss不因不新鲜TTL消失；不据此写必然消失。

未Unity/Steam/公网/像素/实机/部署发行/WINDOW，不关闭父#332或洗旧具名验收。生成base源码/exe与产品DLL/scratch在本轮终态与owner/reparse检查后清理，原始轻量证据保；含历史tracked local的worktree暂保，不force清理，不触正式插件/资源/存档配置/.codegraph，不统计回收字节。
