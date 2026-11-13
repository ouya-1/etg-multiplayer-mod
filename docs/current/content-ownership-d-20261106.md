# D 房间与秘密：归属裁定与地图知识候选

更新：2026-11-13。关联 [#583](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/583)；正式 [PR909](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/909) head `e074cf4e`，原 [PR590](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/590) 产品`f7522776`、文档/head `3dbad8f2`为其祖先。当前组合已PR915合main79325b03，583/原590/重复909已关闭且正文/state精确回读；保2/4(+0)，源码已合入、实机未验。受检Git`1fced6ed`及旧`6943a9be`/`f4883388`分开，旧结果仍仅历史。完整D32先行矩阵在Issue正文，A38/C45/B44候选及缺证不退役，不称整体完成。

## 当前整合边界

- 新基线为已接受`30305510`（#906/913已合关，含#492/#899/#898，wire255/compat268）；独立工作树正常`merge --no-commit --no-ff e074cf4e16e58e5c65e2e7a6d449e9479c0c106a`融合正式PR909，保原590祖先，不从旧6943候选重起。保全部已接受机制，候选`0.269.0`/compat269、wire255不变，#492的268注释及0xE5/0xE6接线保留。
- 保留main的#473探索bit16及全部既有房间/世界分派；新增bit32取真实RevealedOnMap、mask63，主机只按本层真实origin消费bit32并调用原Minimap API后返回，不采纳上行探索/战斗状态。客机沿原0.35秒/128房分片上行0x74，下行bit2|32揭图。不改随机、物品/EverHadMap、访问、秘密门或传送，不新增helper/guard/fallback/trycatch。
- 三测试保正式909原内容：CLR34项label/断言及当前ghost集合、永久秘密房分类替身、清层依赖，IL14项及269/255版号断言、原runner均不改，不为未来判据加guard。原独立Opus对`3dbad8f2`的三测试diff限定核为历史证据，不代当前检查。
- 当前进度：已勾2/4（本轮+0）。保S1/S2原限定结论，N1/N2实机未验；不执行实机、存档writer、部署或发行，未用WINDOW。旧195/196失败、清理BLOCKED及原缺证均保留。

### 当前组合检查与原候选证据

固定Git `1fced6ed`后，main非editor各一次指定PS7/NoProfile：full465源/63PNG/18refs、compiler0/0diag100warning摘要；CLR34/0、只读IL14/0，IL使用本次full retained.path；opcode201/201可达、policy200/201/1未分类/93delta/reasons0，memory selftest零源副本/文件改写；badge42/0+wiring5/269。五outer0，无超时，命令/原文见[当前轻证](evidence-map583-current-20261113/current-r1/execution.md)。独立产品源码子claim、夹具边界与raw合同限定核完，不代命令或整体正确。产品只核调用点无直接世界/个人写入，原生RevealMinimapRoom内部副作用未覆盖，完整保证仍unverifiable；非发现反例、不加原票验收门，N1/N2仍未验。

整合树快进到同Git候选，src/tests/tools空diff与clean为main实际来源，未重跑已结束检查。新CLR切片/EXE、IL EXE/Cecil及字面归档后的重复日志已按路径/owner/reparse/消费者/依赖清；保当前DLL、回退冷捕获/实际Git/轻证，所有旧拒清不碰。正常PR合入后按实机未验口径关583/原590/重复909，不关父票，不加hash/manifest/patch身份工程。

原初始`wf-checker`因自身旧hash/manifest强制要求与现规冲突而BLOCKED、零执行；不改配置或伪造其通过。原主会话随后作为非实现者执行固定命令，对旧基线6943上的冻结`f4883388`五组检查及安全/whitespace均exit0：全量464源/63PNG/18refs、0诊断100warnings；CLR34/0；只读IL14/0（原Assembly-CSharp与该轮RetainCandidate DLL）；opcode199/199和内存mutation自检、0文件改写；badge42/0。这些不是30305510后继组合结果；opcode原198/199分类覆盖及93项通道差额不是本票已修。

原独立Opus限定核支持bit16/32分离、先完整解析再按真实房origin消费地图、客机周期/分片与原门、269/255及仅离线结论；未建立具体反例，不证明全产品正确。其读取原轮真实CLR/IL日志，不自称执行；票面历史保留不在其核验范围，仍标未核验。旧候选检查前后git clean、HEAD未变、后续仅文档更新的记录保留，不延伸为当前融合已检。

原固定命令与输出（仅历史记录，不复用为当前结果；`W`为原PR源码检出，`P`为AGENTS指定PS7，全部`-NoProfile -NonInteractive`）：
- full：`P -File etgm-integ-1110/tools/build_review_candidate.ps1 -SourceDirectory W/src -OutputDirectory TEMP/etgm-map583-build-20261113-s71-r1 -RetainCandidate -CompileTimeoutSeconds 150`，外层180秒。
- CLR：`P -File W/tests/test_map_knowledge.ps1 -Source W/src -Out TEMP/etgm-map583-clr-20261113-s71-r1`；IL：外部固定`check-map-il.ps1 -Candidate W -Product <该full retained.path> -Out TEMP/etgm-map583-il-20261113-s71-r1`，均120秒，IL仅Cecil读取。
- opcode：`P -File W/tests/test_opcode_reachability.ps1 -SourceDirectory W/src -ParserDirectory multiplayer_mod/tools/sync_audit/bin/Debug/net8.0 -SelfTest`；badge：`P -File W/tests/test_version_badge.ps1 -Root W -Out W/build/map583-badge-r1`，均120秒。
- 原raw logs与命令/exit摘要在`%TEMP%/etgm-map583-check-20261113-s71-r1/`；full/CLR/IL各自`result.json`及原log为原轮证据，无新增hash。

原轮核绝对路径、含隐藏项的祖先、owner与进程依赖后清理CLR切片/EXE和IL EXE/Cecil四文件；full scratch由现役工具自清。当时保活跃候选worktree、DLL和轻量结果用于交接。首次预检漏`-Force`未读到隐藏AppData，当时未删；更正预检后才删。不动local、历史输出或既有清理阻断；清理后未重跑，不补通过。本轮新清理另记当前轻证，不复用原轮清理结论。

## 矩阵与裁定

D32有原源码/现消费者/已有票及四组词汇，分流23沿现或已有候选、6缺证/NO_SAMPLE、3地图候选，不是功能完成率。缺证为D04 Simple正常绑定、D05 Complex正常供物、D06秘密房统计、D19 Rat奖励锁、D23 BlackMarket正常入口/成就、D29 Cryo/playerless消费者。八正常Dungeon的ComplexTriggers实际全0只限定这批输入，不证明全游戏不可达，不据代码存在制造缺陷。

| 对象 | 归属 / 进度 / 模式 / 世界对象 | 个人资格保持 |
|---|---|---|
| D07 Map137 | 全队共享 / 仅会话内临时 / 支持 / 发现即全队可见 | 本人拾取/EverHadMap，原true含秘密房 |
| D08 Ring112 | 全队共享 / 仅会话内临时 / 支持 / 发现即全队可见 | 本人持有/换层，原50%中签、secret=false、pickup=false |
| D09 Blueprint281 | 全队共享 / 仅会话内临时 / 支持 / 发现即全队可见 | 本人持有/下一层资格，原chance=1、secret=true、pickup=true |

共享真实本层地图知识，不共享物品、资格、EverHadMap或任务flag；不重随机/开秘密门，不把知识合成真实进入/幽灵探索bit16。候选乙“各自发现”不采用：原本地合作共用Minimap，未持物伙伴也见同图。

原`decompiled/GungeonMapItem.cs:25`/`:29`本人EverHadMap后RevealAllRooms(true)；`CartographersRingItem.cs:29`/`:33`原随机/秘密布尔；`Minimap.cs:524`写RevealedOnMap并绘图。UnityPy1.25.4内存仅读`brave_resources_001`确认三物品真实参数，不执行游戏程序集；Wiki Map、Cartographer's Ring、Gungeon Blueprint原文已读，错误标题404不当正文。

原`PlayerController.cs:3306`→`RoomHandler.cs:3663`/`:306`仍按visibility/forceTeleportersActive判传送，地图知识不激活传送点。原`CheckEntireFloorVisited.cs:63`接受RevealedOnMap，可满足本人Dave任务，但不直接授全队任务/奖励，M28继续#464/#10。D02方向/裂纹复用#450/#576，D24镜子尾段复用#551；OldCrest原AllPlayers各holder消费，Rat特殊锁原生各自支付，不据普通枝外说全漏。

## 原PR实现（2026-11-06）

源基线`61ef437a`，分支`fix/583-team-map-knowledge`，产品提交`f7522776`已安全推送并核远端/PRhead一致；四产品源27增5删，无前置cherry-pick，PRbase为main。195被#579/PR584占用后仅升候选`0.196.0`/协议196，原195结果不改写。

- `src/EtgMultiplayerRooms.cs:632`在现8B记录加bit32，取真实RevealedOnMap，现一次读边界mask63保bit16。
- `src/EtgMultiplayerRooms.cs:676`host只匹配实际本层房origin/bit32，调原RevealMinimapRoom，不采纳上行combat/visibility/enemies、不写networkRooms。
- `src/EtgMultiplayerRooms.cs:766`client现0.35秒周期/128房分片上行0x74；`:804`下行bit2|32揭图，其余世界逻辑不变。
- `src/EtgMultiplayerWorld.cs:710`真实host分派接HandleRoomState，现连接/recovery/readiness/floor/长度/revision门保持，Mod/Protocol只升版。

没有新opcode/字段/helper/registry/ledger/engine/guard/trycatch/fallback/hash或身份回执；既有防护保留。知识本层单调，换层沿现ClearNetworkRooms，不写个人档/执行真实GSM或平台writer。

## 原PR实际验证与旧失败（2026-11-06）

唯一合法构建工具为`etgm-414-audit/tools/build_review_candidate.ps1`（PR417，工具`c9be5d38`），不走main旧local/hash入口。输出事前登记TEMP独占根。

| 候选/阶段 | 实际终态 | 证据边界 |
|---|---|---|
| 195 r1 Plan/full | 均外层0，389源/63PNG/18引用；full0诊断/73警告、EXITED/drained | Plan ran=false；只编译、不原生 |
| 195 r1 CLR | compile0/test1，34 checks/1 failure | 原失败client-periodic-report-carries-real-current-map-knowledge保留 |
| 195 r1 baseline | 未启动/目录不存在 | 先前错比较已改源/非focused输入World/Mod，不造回归 |
| 195 r1只读IL | compile/test0，14/0 | 仅读原Assembly-CSharp与195候选 |
| 196 Plan/full | 均外层0；full0诊断/73警告、EXITED/drained | 私有候选保留，Plan ran=false |
| 196 CLR | compile/test0，34/0 | PASS_OFFLINE_NOT_NATIVE |
| 196 baseline r1 | compile0/test1，34/18、INCOMPLETE | 原18红是真实回归；PS单字符串splat拆字符，Main未收到baseline |
| 196新runner r2 | 候选compile/test0、34/0；基线compile/test0、34/18、EXPECTED_REGRESSION_OFFLINE | 只修string[]参数类型，不改产品/Main/判据 |
| 196只读IL | compile/test0，14/0 | 真实原Assembly-CSharp与唯一196候选，只读Cecil |

195根`%TEMP%/etgm-583-p195-20261106-1428-{plan,full,tests,baseline,il}-r1`；196根`%TEMP%/etgm-583-p196-20261106-1452-{plan,full,tests,baseline,il}-r1`；修runner后新根`%TEMP%/etgm-583-p196-20261106-1822-{tests,baseline}-r2`，事前均不存在。每段独立fresh0/0，busy未起不当失败；已结束不重跑。

Mill独立核195唯一CLR失败：Tick先周期发送，后应用本Tick下行知识，sent[0]不能提前含该bit32。仅同label断言移到真实下一周期sent[1]，仍34项，不改产品顺序或阈值、不增验收；196对应34/0另记。baseline18红对应缺知识位/host-client知识/三物品结果/周期分片；原INCOMPLETE保留，不改JSON/判据凑green。

执行者与主线程独立无文件argv探针复现：原if赋值是System.String，native首参为b，后续a/s/e/l/i/n/e；显式string[]才传单个baseline。JSON expectedRegression只来自PS switch，不证Main入参。18:20:11fresh0/0仅runner第39加`[string[]]`，外层布尔表达式实测正常，不采用此前无证优先级/退出码覆盖猜测。旧失败保留，新r2另记。此前196IL因执行者误选bash未入PS/未建根/未编译，已撤换执行者，不造checker失败或通过。

Avicenna独立执行新三段：18:24:30/18:24:46/18:24:54逐段freshmain0/EtG0，均绝对PS7/no profile。候选r2/基线r2实际原`result.json`/`test.log`与上表一致；IL实际`run-record.json`/`checker-run.log`，候选为1452-full-r1的EtgMultiplayerMod.dll，不复制/执行原游戏程序集。基线18红仍保留，不称基线产品通过。主线程与Mill独立回读原日志/JSON，有限离线终核已收，不代运行期验收。

CLR只切实际BuildRoomStatePacket/HandleRoomState/NetworkRoomKey/完整Tick，Protocol/Reliable用真源；Unity、Minimap、玩家、物品/RNG、lookup/visibility、readiness/transport/floor cleanup均显式替身。baseline只Rooms/Protocol/Reliable三实际输入与`61ef437a`git diff0，WT414三源本地diff0，不称World/Mod或全产品同源。IL只原方法/产品接线，不执行writer；静态/编译/替身不代Harmony、像素、真实发收、Steam四端或全流程。

## 原PR进度与收尾（2026-11-06）

当前进度：已勾2/4（本轮+1）。S1保留，S2限定编译/CLR/IL、独立终核与实际draft PR590已交；Issue正文及≤300字结论评论已更新回读，仅主题同步，无本票UNSYNCED。N1/N2不实机、未勾：正常轮换三物品/中签/秘密范围、未持者见图、不开墙/不激活敌人/不扩幽灵访问；另验重复/晚加入/恢复/换层/Dave本人领奖，相邻个人存档先备份各自档，未验证。

不启停游戏/Steam/他人进程、不实机/联机/部署、不写或复制玩家档、不合并/关票/推main/Release；规则与README不改。每段freshmain tracked0/EtG0，忙只读/Issue；未用WINDOW，N/T/采样间隔不适用。

195 Plan/full scratch入口自清，原四创建根核TEMP直子、owner、无reparse/消费者；可再生EXE/Cecil/slice清理执行前整体拒绝，BLOCKED且未删，不重试/拆项/换工具。196七根核TEMP直子、全部祖先/文件无reparse、owner为本用户、消费者0；18:32:02新的fresh0/0后删除四组focused slice/exe与IL exe/Cecil共10显式文件，实际无残留，保七根全部JSON/log与唯一196full候选。前两次预检因变量遮蔽/Select-Object参数错误未进入删除，无策略拒绝，不造清理成功；最后一次才完成，主线程已回读剩余文件。旧195与local完全不碰；local的ApprovePlanSha256门BLOCKED，不用worktree remove绕materialized local，清理后未重跑checker，不补记通过。
