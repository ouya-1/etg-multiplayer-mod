# 同伴姿态编码分配

2026-11-12，refs #858。基线 `2c5e744a`，候选只改CompanionsWire的五字段编码与窄测试。没有改同伴登记、动画、代理、中继或消费者逻辑。

## 当前接收

2026-11-12，PR870已合入并关#858/原863，保3/3(+0)、实机未验。当前生成物自清、重复streams/旧849 DLL退役，保Git原文与当前Wire/回退473。基线已接受PR867/main `6f8d344c`，正常融合原PR862/863，产品/fixture保留。当前`24196a6f`完整460源/63PNG/18refs、compiler0/0diag/100warnings；pose/旧literal四compile/run0、无timeout，ownIL writer/quantise GetBytes0/directArrays0，总186=185功能Check+1IL断言、零失败，literal49 PASS后HOVERWIRE OK。控制区runner仅改candidate循环/baselineExecuted=false/retained三处，原负控未重跑；限定源码/适配与当前数值原文分别独立confirmed，outer/Git/物理清理保执行者来源、该合取unverifiable。兼容263/wire255保，未实机/GC/FPS测量。见[当前执行](evidence-weaknet857858-20261112/current-r1/execution.md)。

## 条件与修改

已登记有效kind4 hover逐帧采样时，WriteHoverPose向复用12B definition写gun/sprite/aim/relX/relY，每字段原用BitConverter.GetBytes生成一个2B临时数组。Refresh先于0.12s发送节拍，稳定条目也先Read再返回，所以发送去重不消除这五次分配。

改为就地小端16位写入。原gun/sprite clamp、角度wrap/round-away、signed QuantiseHoverRel、creator和原guard不变，无helper/unsafe/框架或理论防御。

## 实际执行

主编排非编辑者冻结三暂存路径，局部入口及完整编译各一次。前后HEAD/暂存范围相同，无unstaged/untracked；同基线应用并核交付三个文件与受检内容相同。

- 原轮编译真实完整CompanionsWire/Protocol/ReliableStream，基线取Git原源码，正负同一总186检查（185功能Check+1IL断言）；历史原JSON不改。
- 两侧功能失败0。原产品allocation断言1失败、run1；候选0失败、run0。自编译方法IL原WriteHoverPose有5个GetBytes调用、0个直接newarr；候选0/0，Quantise两侧0/0。该量具不把原产品负控失败记成原测试通过。
- 既有literal HoverWireShapeProbe由旧脚本AST提取，不执行其hash fence或其它wrapper；两侧分别compile/run0、HOVERWIRE OK。
- 完整产品458源/63PNG/18refs、compiler0/0诊断、100warnings。完整compiler原文/response自清，仅结构摘要，不冒称逐warning审计。
- 外层120000ms，局部child30000ms，完整编译90秒。[命令与原始结果](evidence-weaknet858-20261112/result.json)保留compiler/test stdout/stderr及完整JSON。runner已将基线源码输出副本退役成说明文本，不把该说明当Git stdout；行为/编译日志保持原文。

独立Opus亲读原patch/候选Wire/同功能断言/IL解码器/runner、正负pose raw与结果、完整buildJSON，五字段限定confirmed。前后冻结/outer0及同基线apply三个文件相同/安全检查为main执行来源，verifier未亲读命令日志，保该来源限制；不是checker执行。完整compiler/rsp不可全文复核，当前组合另核。

## 不作的主张

IL是本轮自编译方法，不是游戏shipping IL，也不是每秒分配量、GC暂停、FPS或弱网时延测量。实际原生hover登记的反射字段初始化/具名创建频率未完整核，范围从一次合法编码调用开始。移除五字段数组不代表整个CompanionsWire或同伴通道零分配。

未实机/Steam/公网/像素/部署发行/WINDOW，不改#226旧验收或关闭父#377。生成源码/exe与完整产品DLL/scratch本轮已按owner/reparse/终态检查自清，保轻量原文/活跃候选。含历史tracked local的worktree保留，不force删除；不触正式资源/存档配置/.codegraph，不统计回收字节。
