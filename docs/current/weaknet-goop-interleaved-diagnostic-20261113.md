# Goop交错重放诊断

2026-11-26当前去向：#860已由[PR1661](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1661)实际逐格因果修复并按3/3关闭；新独立128/0与完整编译通过，实机未验，父#9保持开放。本文以下为原诊断记录，48/3 FAILED不改写。新方法、首修退回及边界见[第八轮审查](project-review-20261125.md)。

2026-11-13，refs #860。**tests-only诊断交付，当前进度：已勾 0/3（本轮 +0）**。没有产品修复，不因诊断PR合入关闭功能票或父#9。真实交错失败保留，旧#848限定删除顺序验收没有被改写。

## 当前主线融合与实际诊断

accepted `5faf68a1`（PR893金币合关后）正常融合原PR891 `71e665e2`，受检W commit `08bf03e5`，C正常apply/merge `2ffc999a` 保原祖先，src/tests/tools对应受检输入为空diff只main来源。七paths均为tests/docs，产品/NEXT_GOAL/版本未改，保当前金币API、Goop853/env875/援军/S4S5/魔眼、wire255compat266/0.266.0与三WIP。

停止写入后main非编辑固定P7实际运行两个新TEMP模式，各outer120000ms/child30000ms：当前interleaved compile0/runouter1、48/3真实FAILED仅TARGETkind4/12/14；remove-order compile/runouter0、110/0仅#848。没有新full重编，#751接受编译只历史输入来源不当本輪fullPASS；旧939结果下段独立保。两个mode执行/日志和源模型分别独立限定核完成，源码12calls/6source、原文3Read/0source；static不冒命令执行。

#860仍0/3（本轮+0）open/功能未修；已PR894实际合入main `a71a1db4`，原重复PR891关闭、功能票正文/state回读成功，父9不关。target完全重叠模型Add3成功→旧replayAdd1/Remove2使Existsfalse/cells0→duplicateAdd3无新nativecall，prefix/cut3不当地面恢复；正常Remove4及848先repair后Add3控制继续通过。完整Wire全文/geometry/多manager/worldgrid/Unity/Steam/自动baseline与全Session缺证保。

[当前轻量证据](evidence-goop860-current-20261113/staged-r1/result.json)含命令/member/实际输出和限制；旧冻结diff中的“未执行”仅执行前文档，不用它否定本次actual已跑。生成C#/exe现役入口自清，main核新目录owner/reparse/可读processfields/依赖后退役已literal保存的duplicate logs，各result/aggregate/raw/activecandidate/ParserRoot保，不续local旧拒绝、未实机/部署/发行/WINDOW。

## 原939候选与范围

基线为实际接受的 `939d8b96fc087a27706c2ec546fca368c10488ba`（PR889/#853）。原editor在隔离工作树只暂存三个tests文件并停止写入：

- `tests/GoopInterleavedRemoveTests.cs`：新增partial诊断；不复制产品排序逻辑。
- `tests/GoopOperationTests.cs`：仅Main增加新模式分支，旧所有assert/原生边界模型原样保。
- `tests/test_goop_remove_order.ps1`：增加 `-Mode interleaved`；默认remove-order及其成功/失败合同保持。

产品、协议、游戏资源/配置没有改动。交付树同939基线应用上述暂存patch后，tests内容与实际受检内容一致；这是主会话来源，不冒独立输入绑定证明。

## 原939实际结果

原编辑者停止后，主会话非编辑者执行两个固定命令各一次，不是独立checker执行。历史checker哈希规则冲突BLOCKED保留，未改代理定义/权限；不代表本次融合检查。

指定P：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`。C为实际候选目录，Parser为当前必要输入 `tools\sync_audit\bin\Debug\net8.0` 的绝对路径。

```powershell
# 每个命令外层120000ms，子进程30000ms；输出全新独占TEMP。
& $P -NoProfile -NonInteractive -File "$C\tests\test_goop_remove_order.ps1" -SourceRoot "$C\src" -ParserRoot $Parser -OutputRoot "$env:TEMP\etgm-goop860-interleaved-r1" -Mode interleaved -ChildTimeoutMs 30000
& $P -NoProfile -NonInteractive -File "$C\tests\test_goop_remove_order.ps1" -SourceRoot "$C\src" -ParserRoot $Parser -OutputRoot "$env:TEMP\etgm-goop860-order-regression-r1" -Mode remove-order -ChildTimeoutMs 30000
```

| 模式 | 编译/运行/外层 | 实际检查 | 结论 |
|---|---|---|---|
| interleaved | 0 / 1 / 1 | 48，失败3 | **FAILED**，仅三个TARGET失败；不是expected-red PASS |
| 默认remove-order | 0 / 0 / 0 | 110，失败0 | **PASSED**，只原#848限定模式，不是所有Goop旧Main验收 |

三删除kind：4 RemoveCircle、12 RemoveCell、14 ForceClearCell。host真实Record/RecordCell生成Add1→Remove2→Add3，Build真实报文；client先收Remove2等洞1/2，再收Add3并实际进入原生边界。重放Add1/Remove2后，调用顺序变为Add3/Add1/Remove2，Exists=false/cells=0，prefix/cut却已3、洞清。fresh datagram sequence的duplicate Add3按opId判重，不再增加原生调用，地面仍不在。

每种kind的in-order、后续Remove4和原848 repair-before-Add3控制均通过。TARGET直接检查可变Exists及(1,1)Cells，不以prefix收敛替地面存在；Check失败只累计和打印，不跳过后续控制。

## 模型与核验限制

现役runner按Roslyn完整成员提取actual Record/Cell/Append/Build/Handle/Apply/Mark及选中的cell adapter，完整GoopWire等从实际SourceRoot编入。Native/catalog/transport/clock是原夹具明确边界；这里的Exists/Cells只能证明**完全重叠单manager模型**，不能证明严格圆形、部分重叠、ForceClear世界格方块、多manager、原生副作用或自动baseline最终修复。

独立原文核完成5次顺序Read：两个result及三个运行输出，确认48/3 FAILED、三个精确TARGET和110/0、子进程退出/无超时一致。没有亲执行命令，outer归属仍主会话来源。

正确角色的源码verifier完成12调用/6源范围，限定确认三tests-only/旧assert保留、Goop actual成员排序与判重、target非恒真。**复合claim仍unverifiable**：完整Wire合法校验与Adapter正文未核完（输出折叠/预算结束）；全部执行输入与暂存冻结的独立绑定缺证。错误角色的重复只读报告未用作正式核验证据。报告完整保在[轻量证据](evidence-weaknet860-diagnostic-20261113/result.json)，不将单项静态确认当执行通过或全链证明。

因此本轮没有补勾；不是取消删除、全冻结地面、永久墓碑或通用ACK。此前简单snapshot-required方案活性被反驳的结论保留，未实现它。

## 清理与后续

两个入口已删除各自生成C#/EXE，只保五个stdout/stderr/result。归档到正常提交后，核绝对路径/owner/reparse/活跃消费者/证据依赖，退役两份重复TEMP日志/result；原结果路径不改，重验需生成新输出。必要当前诊断源码和ParserRoot保，ParserRoot是现役输入，不按缓存名机械删除。

不触local、正式插件、资源、存档/配置、.codegraph或他人WIP，不统计回收字节。无实机/部署/发行/WINDOW；原生、完整几何与自动baseline仍缺证。后续产品修复须保部分重叠新区域并删除旧余部，不能仅跳过整个旧删除标成功。整体弱网审查未完成。
