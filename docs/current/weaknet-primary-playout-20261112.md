# 首枪表现同拍

2026-11-12，refs #868。建票 fa921829，隔离候选基线 `6f8d344cea9d9e25156af6abebf403f3185a3958`；当前主线已前进到 f10f0212，另会话正常组合检查后才能接受。本轮 **PARTIAL 2/3（+2）**，完整接收/发射伤害及原生特效缺证，不做实机、部署或发行。

## 当前接收

2026-11-12，PR876已合入并关#868/原872，PARTIAL2/3(+0)、实机未验及第二完整接收/伤害/VFX缺证保。本轮primary/legacy/playout重复streams/CSV及旧Audio DLL来源退役，Git完整原文、currentWeapon/rollbackGoop和实际ParserRoot/core依赖保，旧保护拒产物不续清。受检当前`856b3290`，已接受PR873/main814cd537，正常融合原PR872，四产品无冲突、263/wire255/GoopAudio保。非编辑四入口各一次：完整460/63PNG/18refs、compiler0/0diag100warnings；primary12/0、charge1/0、weapon104/0；haspos49/0、room290/0；当前Monotonic14828/0及旧28/0。当前primary/legacy/playout compile/run均0且无timeout，warnings20/26/7/0；限定源/适配和当前数值原文分立核完，Git/物理项保执行者来源。控制区只跳旧negative，原完整fixtures/Draw/charge/flags/超时/清理保。原2/3(+0)/第二wholeSession/shotdamage/VFXspawn缺证保，未实机，见[当前执行](evidence-weaknet868-20261112/current-r1/execution.md)。

## 修改

`PlayoutFrame` 随身体样本保存首枪 id/angle/hand offset；Session 在已接收 footer 后 Feed；ghost 每次先清播放标志，选到身体帧才带出同一帧几何。Weapons 只在 id 仍相同时使用历史 angle/offset，换枪、descriptor/资源及当前 state/phase/operation 门维持即时；未缓冲/首样本仍当前几何。次枪、协议、发射或伤害事务不改。

第一次候选独立核验 **refuted**：历史绘制角度与最新 footer 共用 `visual.mirrored`，最新180°后90°进入75–105°迟滞带，charge anchor.y额外翻转。修后新增独立 `footerMirrored`，新visual两个镜像状态都从false开始，成功放置后分别保存；charge仍传最新角与最新镜像。历史refuted记录保留。

**边界**：charge anchor仍挂在gun object下，所以world位置/rotation继承历史枪父变换；不能写“所有VFX完全不受缓冲影响”。UsesVfx=false的具名回归执行实际anchor/flip方法，但原生pool spawn回调未跑。

## 实际执行

编辑者只改代码、语法解析、具名stage，未编译/跑行为。已知wf-checker新哈希要求与本仓禁哈希冲突，保原BLOCKED零执行；本次main作为非编辑执行者运行固定命令。P为指定PowerShell7绝对路径，均 `-NoProfile -NonInteractive -File`，outer120000ms，局部child30000ms、完整编译90秒。

| 检查 | 真实结果 |
|---|---|
| 首枪源切片，完整同夹具 | 候选compile/run0，12/0；真实Git6f8d基线compile0/run1，12/2（A错拍及传送旧几何） |
| 原weapon完整CLR夹具 | 104/0，run0 |
| 蓄力具名anchor | 候选及原Git基线各1/0、run0；未修868单Weapons覆写负控1/1、run1，三compile0 |
| haspos/room完整CLR夹具 | 49/0、290/0，四compile/run0，无timeout |
| monotonic/旧Playout | 14828/0及28/0，原实际输入未变，沿用本候选r1；独立新核未亲读其raw |
| 完整产品 | 460源、63PNG、18引用，compiler0、0诊断错误、100警告；结构证据，不是逐warning审计 |

蓄力输入A0→最新B180→最新C90，身体保持A，同PhaseCharge/op7，descriptor delta.y=.75。候选与原基线actual anchor.y=-.75→-.75；未修868为-.75→+.75。不是恒真计数或手写anchor公式。首枪clock第一查询target=-.01124996，原身体A但枪B；候选身体/枪都A，到B也都B。

正负/charge入口：`tests/test_primary_weapon_playout.ps1 -CandidateRoot C -BaselineCommit 6f8d344c… -ParserDirectory R/tools/sync_audit/bin/Debug/net8.0 -OutputDirectory TEMP/etgm-primary-868-fixed-r3 -ChargeControlSource <修前Weapons源> -ChildTimeoutMs 30000`。修前源来自冻结868候选，不是Git旧基线；负控仅替换Weapons，其余当前产品及完整fixture相同。另原Git基线验证原行为。可用 `-ChargeOnly` 不重跑旧suite。

旧夹具正式入口 `tests/test_primary_weapon_legacy_temp.ps1` 原样收录实际执行的main adapter，需显式CandidateRoot/OutputDirectory/CoreDirectory。只执行完整CLR fixtures与原wrapper extraction；**原wrapper static/mechanical diff、冻结值比对、接线和mutation门均未跑**，不是只跳hash/旧140pin。它们不冒绿。首次haspos/room compile5/11错误、行为NOTRUN保；仅补明确类型/无关cleanup边界后r2实际通过。native owner prefix、Superhot、GunSoul及trap/shop清理仍边界桩。

## 分立核验与候选

- Opus源核：12calls/5source，首枪同拍/current gate与修后镜像分离限定confirmed；亲读patch，未执行命令，初次parallel raw顺序不能绑定路径，原unverifiable保。
- Opus旧fixture/执行核：12calls/6source，四原fixture断言无删除/弱化，adapter完整CLR范围confirmed；亲读49/0、290/0、104/0及full结构result。未亲读monotonic/primary/charge raw，不借未读结果。
- 另窄Opus路径核：6次逐路径Read，亲读r3 commands及candidate/base/control charge、candidate/base primary，原路径歧义已另行confirmed；不改原源核历史。未执行Git/编译/测试。
- main实际冻结10源/测试stage593+/4-后跑，上述输入执行后未变；正式收录原样adapter成11项，原10不变且adapter `git diff --no-index`一致。samebase staged binary patch直接3way应用交付，11项实际内容一致；main来源，不冒verifier Git。候选用本轮commit/PR，不新增哈希。

## 失败、清理和未验

primary r1所有行为完成但清理保护拒绝OUTPUT_HAS_LIVE_CONSUMER，outer1与生成物保留，未续删/搬移；直接-File r2同输入通过，原r1不洗绿。修后r3、legacy r2和full私有生成物各自入口按owner/绝对TEMP/重解析点/活跃消费者核后自清，保raw/result/CSV。含历史tracked local的worktrees保，不force删，不触碰正式插件、游戏资源、存档配置、local/.codegraph，无回收字节统计。

完整SDK/Session dispatcher、发射/伤害、VFX原生spawn/Wwise、tk2d真实像素、Steam/公网/异地四人未执行；第二验收条含这些接收事务，保持未勾。父#8/#374及旧失败不改，未用WINDOW。全项目审查仍未完成。
