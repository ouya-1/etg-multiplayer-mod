# 援军表现集合复用

2026-11-13，refs #884。**PARTIAL，当前进度：已勾 1/3（本轮 +1）**。只接受原第一项实际方法局部回归；完整旧夹具独立覆盖及执行输入绑定仍缺证，不补第二、三项。关联 #513/#377；#513 原7/9及C4/C8缺证保持，不将性能子项当声画验收。

## 范围与基线

实际受检基线 `3628b5edff6047a28ec600675567a1ffed16d83f`（PR881），候选在独立工作树完成三个具名暂存文件并停止写入：

- `src/EtgMultiplayerReinforcementVfx.cs`
- `tests/ReinforcementCollectionReuseTests.cs`
- `tests/test_reinforcement_collection_reuse_temp.ps1`

产品仅将 host records/ended、client live/view-keys 四个集合变为 readonly 插件实例字段。使用前、正常结束后及现有 Clear 路径清除元素；保容量，未承诺释放集合存储。仍 `records.ToArray()` 生成独立 snapshot 数组，snapshot/payload 不复用。未改变频率、空通知、序号、分片、相位、音频或协议。

“空快照全无用途”已被独立反驳：它退休旧view，补偿首个结束通知丢失，HostMs还参与音频缺席判定。不能通过停发或降频实现本项优化。多分片饥饿没有实际活跃来源闭包，不混入本票。

## 实际执行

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

发布时最新已核 `origin/main` 为 `131a6a58`（PR885）；本候选仍3628基线。**不声称131a6a58或后续875/853组合通过**，合入由顺序整合会话按实际候选重新执行适用检查。PR合入后按现行口径行政关闭功能票，不补勾、不关父票。

## 证据与清理

[轻量结果与原始输出](evidence-weaknet884-20261113/result.json)保实际退出、命令、原输出、两份限定核验及缺证。局部生成12个source/exe和生成目录已由入口核路径/owner/reparse/消费者后删除；full私有DLL/scratch已入口删除，原result不改。

结束后只退役本轮两TEMP的重复日志/result及可从Git重生的原源码输出；保交付/候选源码供当前整合和回退，保Git轻量证据。原TEMP路径可以失效，重新验证需生成新输出。清理不触local、正式插件、游戏资源/存档/配置、.codegraph或他人WIP；不统计回收字节。

没有实机、部署、发行或WINDOW判定；没有实际GC/FPS、Steam/UDP/公网弱网收益测量。整体弱网审查未完成。
