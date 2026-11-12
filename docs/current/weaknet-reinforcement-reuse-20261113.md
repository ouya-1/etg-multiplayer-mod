# 援军表现集合复用

2026-11-13，refs #884。**PARTIAL，当前进度：已勾 1/3（本轮 +0），已PR890合入main2290e8bd、关功能884/原886**。保留原第一项实际方法局部回归验收；完整旧夹具独立覆盖及执行输入绑定仍缺证，不补第二、三项。关联 #513/#377；#513 原7/9及C4/C8缺证保持，不将性能子项当声画验收。

## 当前整合范围与基线

当前独立 worktree 从 clean accepted main `939d8b96fc087a27706c2ec546fca368c10488ba` 正常 `merge --no-ff --no-commit` 原 PR886 head `2880551422742d332bdb5989810c66f904c3a952`，保留双方祖先；原正式 head 停写，主检出三 WIP 与历史 untracked 不动。产品和夹具自动合入，仅两份摘要文档冲突按当前内容与 #884 子范围语义融合。保当前 Goop853/环境875/S4/S5/魔眼及 wire255/compat266/0.266.0，不机械增 Version，不改 NEXT_GOAL。

本轮七项冻结三入口实际完成：full464/63PNG/18refs/compiler0/0diag100汇总warning，localcurrentcompile/run0/0、旧wire294/LOCAL-BEHAVIOR/newdriver累计206 PASS，actualGit旧3628 compile0/run1指定缺字段/原294及行为先过，badge42/0+5/0.266.0/三exit0，各outer0。W摘要8194bytes编辑sizeFAILED保，C应用后两个后继摘要人工保875PR888/853PR889合关、压8191；受检W merge0913160f应用为C f3ad6d22，main实际src/tests/tools空diff。应用后full464/100warning0diag及badge42/5/266另两outer0，原文见[当前](evidence-reinforcement884-current-20261113/current-r1/result.json)。**不把原3628结果当939组合通过**。普通 same-thread/nonreentrant、方法正常完成只是现实现范围，不新增理论重入保护、guard、try/catch、ACK 或性能工程。第二、三项及 oldwire 全文独立覆盖/全部执行 input 绑定继续缺证、未勾。

## 原已执行基线（历史证据）

原实际受检基线 `3628b5edff6047a28ec600675567a1ffed16d83f`（PR881），候选在独立工作树完成三个具名暂存文件并停止写入：

- `src/EtgMultiplayerReinforcementVfx.cs`
- `tests/ReinforcementCollectionReuseTests.cs`
- `tests/test_reinforcement_collection_reuse_temp.ps1`

产品仅将 host records/ended、client live/view-keys 四个集合变为 readonly 插件实例字段。使用前、正常结束后及现有 Clear 路径清除元素；保容量，未承诺释放集合存储。仍 `records.ToArray()` 生成独立 snapshot 数组，snapshot/payload 不复用。未改变频率、空通知、序号、分片、相位、音频或协议。

“空快照全无用途”已被独立反驳：它退休旧view，补偿首个结束通知丢失，HostMs还参与音频缺席判定。不能通过停发或降频实现本项优化。多分片饥饿没有实际活跃来源闭包，不混入本票。

## 原实际执行（仅3628）

执行者为主会话非编辑者；不是独立checker。现有checker新增哈希要求与项目规则冲突，保留BLOCKED，未改代理定义/权限。所有检查在editor停止且暂存候选固定后各执行一次。

指定 PowerShell 7：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`，均 `-NoProfile -NonInteractive`。C表示受检候选，R为仓库主检出。

```powershell
# 外层180000ms，四个编译/运行子进程各30000ms。
& $P -NoProfile -NonInteractive -File "$C\tests\test_reinforcement_collection_reuse_temp.ps1" -SourceRoot $C -OutputDirectory "$env:TEMP\etgm-reinforcement884-r1"
# 外层120000ms，编译预算90秒；不会部署私有DLL。
& $P -NoProfile -NonInteractive -File "$R\tools\build_review_candidate.ps1" -SourceDirectory "$C\src" -OutputDirectory "$env:TEMP\etgm-reinforcement884-build-r1" -CompileTimeoutSeconds 90
```

- 当前版 compile/run `0/0`：旧wire输出294，LOCAL-BEHAVIOR通过，新driver累计206通过。
- 实际Git原版3628、同新夹具 compile/run `0/1`：旧wire294、相同行为通过，然后准确失败 `MISSING_REUSE: reinforcementSnapshotRecords`。外层0是指定负控合同成立，不是原版优化通过；原版在首字段缺失处停止，没有运行全部206项。
- 完整产品464源、63资源、18引用，compiler0、0错误、100警告。警告未逐条审计；全编译原始compiler日志未单独留存，保入口result与当次工具输出归属，不补造原文。
- 原wire源和 `ReinforcementVfxWireTests.cs` 未改，runner编入完整文件并调用Run，旧wrapper未运行。六个产品方法按完整括号正文提取；Unity/tk2d/房间/资源/RTT/运输及Unity时钟为明确模型，Environment.TickCount实际调用。
- 局部覆盖空→活动→结束→再空、同帧门、重复/缺新包、首空包丢失后再清理、独立数组、音频缺席时标、房间/暂停/相位、复用实例及正常返回清元素。清理直接调用真实Clear，不等于整个World/Session换层运行通过。
- IL只核切片程序集四组指定集合构造从热方法移走且ToArray保留；206是行为和复用的累计计数，不是206条纯结构断言。不承诺shipping DLL零分配或实测GC/FPS收益。

## 独立核验与缺证

源码verifier完成9次工具调用、4文件范围及冻结补丁核查：普通非重入主线程、方法正常完成路径的四集合复用及上述不变语义，限定 `confirmed`。原始输出verifier完成7次顺序Read（另有报告通信），正负退出与打印结果限定 `confirmed`。两者不执行命令，不把静态审阅当测试通过。

仍 `unverifiable`：完整旧wire294逐项全文覆盖、实际运行输入与当时暂存候选的全部独立绑定、未读stderr/完整警告及清理后状态的独立盘点。编排方在同3628基线应用暂存patch后核实际交付内容与受检源码一致；这一来源不冒充独立核验。

原发布时最新已核 `origin/main` 为 `131a6a58`（PR885），原执行仍3628基线；该限制保留。本轮仅向 accepted `939d8b96` 融合，该当前组合已执行适用检查，源/暂存原文独立限定核完、应用后原文亦限定核完；Git匹配/现场清理只main来源，静态不冒checker执行。PR合入后按现行口径行政关闭功能票，不补勾、不关父票。

## 证据与清理

[轻量结果与原始输出](evidence-weaknet884-20261113/result.json)保实际退出、命令、原输出、两份限定核验及缺证。局部生成12个source/exe和生成目录已由入口核路径/owner/reparse/消费者后删除；full私有DLL/scratch已入口删除，原result不改。

结束后只退役本轮两TEMP的重复日志/result及可从Git重生的原源码输出；保交付/候选源码供当前整合和回退，保Git轻量证据。原TEMP路径可以失效，重新验证需生成新输出。清理不触local、正式插件、游戏资源/存档/配置、.codegraph或他人WIP；不统计回收字节。

合后具名退役staged援军重复DLL与旧Env DLL，保current援军/rollbackGoop及Git最小证据；没有实机、部署、发行或WINDOW判定；没有实际GC/FPS、Steam/UDP/公网弱网收益测量。整体弱网审查未完成。
