# 环境乱序事务候选

关联 [#875](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/875)、正式PR882（经PR888整合关闭，原head `fe5678794cfc8c6be38279e7b6882a661f2cee44`）。原测试基线 `0cda694b0f09cb606cbcaa7b57d9dab34b8a05b9` 含 #874 Alive 修复与 S1，不是当前主线。原产品窗口/新r2日志/旧Major-Terminal-Common已分立限定核验，完整旧四轴最终均通过，原文/适配器限定核已完成；保 **PARTIAL1/3（本轮+0）**，仅原实际请求/ACK正负控第1条接受，完整退休/全部旧入口提取缺证保第2/3未勾。

## 当前主线融合（PR888已合关）

当前accepted基线 `131a6a58515b57cc5054d4c23d04149ba66542bb`（PR885/881已合关，wire255/compat266/Plugin0.266.0）。独立W正常 `merge --no-ff --no-commit` 原正式head，保PR祖先；产品只新增环境专用账本、Mod field、Environment首次低序准入门与Door局部type，保当前Environment/Mod其余语义及魔眼/S4/S5，不动Protocol/Shrine/Goop/Lifecycle/Reset或频率/ACK/64窗。

冻结21项候选已main固定11入口各执行一次：full464/0错误100警告；乱序91/0与实际旧0cda70/3，Major137/Terminal49/Alive30与旧814cd18/3、Common74、Fireplace134/Kickable146、Torch87/0/Water109/0、Curse75/0和badge42/0+5/0.266.0，各outer0。前两旧四轴原格式不含失败数字，不补0。W正常merge提交`e79c1010`已应用C为`7f2c429f`，只摘要doc冲突；main实际src/tests/tools空diff。应用后full464/0错误100警告及badge42/0+5/266另跑两outer0，原文见[当前证据](evidence-env875-current-20261113/current-r1/result.json)。

产品有限静态、适配器静态子声明和两轮原文分别独立限定核完，无已核实待修反例；完整适配claim仍unverifiable，客机Minor终态重放未在新乱序闭环，完整import/Session/原生缺证不补勾。Git应用匹配只main来源，不冒独立checker。保1/3（本轮+0）和原FAIL；本候选已PR888正常合入main816e6c4d，功能875与原882关闭且正文/state回读；未实机/部署/发行/WINDOW。暂存[原文及核验](evidence-env875-current-20261113/staged-r1/verification.md)、[适配边界](evidence-env875-current-20261113/staged-r1/adapter-verification.md)分立保存，下面原执行/result.json保持历史不改写。生成物自清，literal后重复child日志具名退役，必要当前/回退输入保；合后具名退役stagedEnv重复DLL与旧S5 DLL，保currentEnv/rollbackBeholster和Git轻量证据；local/旧拒绝与正式资源/WIP不动。

## 限定修复

原环境请求使用最高事务号判断新旧。当同一合法连接的不同对象请求 n+1 先被主机准入、n 随后首次到达时，n 未在账本中却被答 Unknown；有效 Unknown ACK 会删除客机 pending，原本被抑制的本地 Break 不再发生。之后新交互可以恢复，不称永久损坏。

新增独立 `EnvironmentTransactionLedger`，原 `TransactionLedger` 全部行为保持。环境入口允许64序号窗口内未知首次迟到请求，已知重试和窗口外未知请求仍走原答复，Busy仍在Admit前。容量64的溢出淘汰最大 unsigned serial age，而不是FIFO；正常 `128 → 65..127 → 129` 插入顺序不会忘记仍age1的128。DoorLock只换同一本账的具体类型，其古老未知幂等处理/已知直接回答语义保持；古老插入不得挤掉窗口内伤害事务。没有提前抽象接口、备用通路、新ACK字段或罕见防护。

## 实际执行与失败

编辑者STOPWRITES后，main非编辑固定执行指定PowerShell7；不是独立checker执行。既有checker新hash要求与现规则冲突仍BLOCKED，未改代理定义或权限。

| 检查 | 实际结果 | 限制 |
|---|---|---|
| 新局部r1 | 两compile0、两run CLR异常，缺新summary | failed；原版虽印指定FAIL不能当有效负控 |
| 仅诊断运行 | 两compile0/run1，case/type/stack明确ContinuousNormalRequests越界，仍无summary | failed；新证据不倒填原r1未知type |
| 修模型clock后r2 | candidate compile/run0，91checks/0；实际Git原版compile0/run1，70checks/3fail | 含旧Alive30；专用classcases仅candidate，非逐项同覆盖；指定FAIL+summary满足负控契约，不代表原版通过 |
| 旧完整Major/Terminal | 四compile/run0，137/0、49/0 | 完整CLR原fixtures与实际产品抽取，模型native边界 |
| 旧完整Alive | 当前30/0；实际Git旧814cd原版18/3/run1 | 此原版只为#874，不是#875原0cda负控 |
| 旧完整Common反例 | compiler/run0，74/0 | 原完整TransactionCounterexamples+五完整product源，literal原harness/source-list AST；不是环境专用类覆盖 |
| 旧完整Curse | compile/run0，75/0 | 正常模式，报告账本仍Common；旧跨型mutation未跑 |
| 四轴旧夹具最终 | Fireplace134、Kickable146、Torch87/0/0、Water109/0/0，均compile/run0 | 完整原fixtures；前两没有failures数字不补造；旧r1/r2编译失败、Fireplace-r3运行失败保 |
| 完整产品 | 461源/63PNG/18引用，compiler0、0错误、100警告 | builder摘要，不是逐警告审查/运行验收 |

r1模型循环12次只设置一次Time30，pacer初始burst4，第5包进入paced队列，夹具立即索引wire[4]越界。仅新fixtureMain加case/GetType/Message/Stack并return1记录；之后仅每loop模型Time=30+i*0.1，真实Send仍按原Refill，保全部断言/Apply/ACK，未直写token或放宽产品节流。

当前新回归逐对象检查请求2→1实际排队、Break计数/ACK各自txn、重复不再作用；Busy恢复、age63/64、连续12请求、真实floor/connection consumer语句清理、共享Door古老插入/重复答复、专用ledger容量/状态/通常wrap。完整World/Session生命周期未切片，不拿局部Clear当全路径完成；DoorDrainModel仅模拟lookup/range/Unlock/BreakLock，实际产品HostHandler与codec被切片，不能宣称产品Door Apply原生通过。

## 当前核验与未完成项

产品窗口4source、修后新fixture/原始日志、旧Major/Terminal/Common与adapter/raw分别获得限定独立核验；各自未读范围保留，不当总体正确证明。额外输入关联只核原main冻结→执行记录及方法，最终16项与历史执行域仍main来源、未独立亲跑Git。新r2/首CLR失败、诊断failed和原负控原文保持。四轴旧夹具实际最终均通过，原r1/r2 compiler失败、Fireplace-r3 invalidrevision测试no-op失败保。Fireplace只版本byte7 invalid输入xor1，保拒绝断言，其它field仍255；适配器补实际wire/完整WireProtocolclass/实际常量及非本轴明示throw边界，不拿这些域作通过覆盖。最终12calls/5source独立核确认四raw/结果/summary非恒真、原fixture断言未删；未读四原wrapper中间正文及精确跨运行输入绑定，整体claimunverifiable。未读范围明确保，原失败不改绿。

新runner使用同一完整Alive+Reorderedfixture，actualModfield按mode绑定，旧Main只rename，Minor callback为明确native模型。候选专用类case以条件编译仅候选运行，原版没该类，不把数量差当测试被删。Curse报告仍Common；旧人为shared-report-ledger mutation跨具体type不可绑定，NOTRUN/blocked，不是行为red，原断言和历史失败不删。

## 输入、清理与边界

原15个stage输入后只改新fixture诊断/clock，产品/full和旧回归inputs未变沿用；固定patch/Git停写及外层命令是main执行来源，sourceHead只是committed baseline。正式Common入口将原样收录后核与已执行版一致；同基线交付树已准备，尚未应用/提交。

每轮明确新TEMP输出，结束核owner/祖先重解析点/活跃消费者，生成source/ledger/exe/私有DLL由入口清；保必要原raw/result/失败。归档后才退役重复输出，不force移除含trackedlocal工作树，不绕local prune，未触碰正式插件/资源/存档/.codegraph/WIP，不统计回收量。

未实机、真实UDP/Steam、公网、像素或使用WINDOW；模型Unity/Harmony/worldlookup/datagram/nativeMajor/Minor/Door明确非原生。旧wrapper机械/hash/mutation门NOTRUN。#450/#576/#874历史保持，父#6/#10不因本子票关闭，整个弱网项目审查尚未完成。
