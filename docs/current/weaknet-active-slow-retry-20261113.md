# 主动道具连续慢重试

## 当前主线融合（2026-11-14）

已接受main`114a314f`正常merge原PR912`b1f0371d`为`9b484d4f`；产品/两个测试与原PR空diff，wire255/compat274不变。另一只执行代理full467/63/18/100warnings、authority290/0（原211+79本轮全部运行）、badge42/0三命令一次outer0无timeout；NoMutation仅不跑额外变异，旧修前负控未重跑。源码/完整raw具名及SUMMARY限定独核完成，未发现可证实新缺陷；[新证据](evidence-active911-20261114/result.json)/[限定核](evidence-active911-20261114/verification.md)。现机PS7已有Roslyn两DLL复制到声明工具目录供当前提取器，必要依赖保、不入Git。

当前进度：已勾3/3（本轮+0），只原有限离线判据。原FAILED/缺证保留，不代实机/Steam/SDK拥塞/性能/原生效果；该次未带#914，后续独立修复见[弱网台账](weak-network-audit-20261112.md)。authority生成GUID scratch入口自清，保最小日志和freshDLL，旧local/保护拒绝不动；正式DLL/Release0.271.0不动，未WINDOW。按授权正常原PR合关功能票，不補勾、不关父。

## 范围与候选

[#911](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/911)，2026-11-13。受检源码/测试commit `f9daa2316171e91b8146fae3d5741463e57ac40b`，基线 `1dcdd616918655aef770945afa4d5016f5560363`（#899/PR910已合）。正式文档后继不改变受检三路径。主线由另一会话顺序整合；主检出原WIP/untracked未带入。协议255/兼容268不变，未部署或发行。

## 已确认缺陷与最小修复

合法请求经SubmitActiveProfile创建pending及首发。尝试8次或时间6秒预算耗尽时，Tick先安排1秒并标deferred；原Send每次又无条件安排150ms，后续因deferred不再进入转慢分支。独立静态确认仅适用于请求持续pending、客户端正常tick且未收到结束请求的答复；不是实测发送Hz、严重GC或FPS下降。

pending新增当前retryInterval，默认150ms；Send用该字段安排next；预算耗尽赋1秒；明确主机Deferred回复赋回150ms。仅9行局部diff，原deferred、期限、结果确认、水位、执行/冷却/退款不改，不加guard/ACK框架。host明确Deferred继续保持原快速策略，deferred=true仍不会再进入普通预算分支；不称八次后重新降慢。

## 实际执行

main非编辑者在editor三路径暂存/STOP、审diff和仓库安全检查后提交源码候选，再固定执行。installed wf-checker仍要求旧内容哈希，与当前规则冲突，保BLOCKED，不冒独立checker执行。独立verifier仅静态核验。

| 检查 | 实际结果 | 边界 |
|---|---|---|
| 当前完整Authority | compile0/run0，290 PASS/0 FAIL | 原211+新增79，真实Submit/Send/Tick/答复；Unity/运输为桩 |
| actual Git修前，同夹具 | compile0/run1，272 PASS/18 FAIL | 仅两budget的slow第2–4间隔各200ms/990ms/1s；第1慢与全部其它控制PASS |
| 当前完整产品 | compiler0，465源/63PNG/18refs、0diag/100warnings | builder摘要，非逐条警告独立审计/实机 |

三命令outer exit0/1/0，均120000ms、未超时；完整编译内90秒。toolHead `eb860a22`，sourceHead为受检f9daa231。旧negative runner记录FAILED且cases为空，错误为CURRENT_BUILD；实际完整run.log和SUMMARY明确290/18，用它判断指定负控，不把runner整体写PASS。完整命令与原始日志见[轻量证据](evidence-weaknet911-20261113/result.json)。无mutation、旧submit_profiles哈希wrapper未运行。

实际命令固定入口：

```powershell
# P为仓库指定pwsh7；C为候选worktree，R为主仓库；B为Git基线七源码导出。
& $P -NoProfile -NonInteractive -File "$C\tests\test_active_item_authority.ps1" -SourceDirectory "$C\src" -ExtractorPath "$R\tools\extract_product_members.ps1" -NoMutation -ResultPathOverride "$env:TEMP\etgm-active911-current-r1" -ResultBaseOverride "$env:TEMP" -Label issue911-current-r1
& $P -NoProfile -NonInteractive -File "$C\tests\test_active_item_authority.ps1" -SourceDirectory $B -ExtractorPath "$R\tools\extract_product_members.ps1" -NoMutation -ResultPathOverride "$env:TEMP\etgm-active911-original-r1" -ResultBaseOverride "$env:TEMP" -Label issue911-original-r1
& $P -NoProfile -NonInteractive -File "$R\tools\build_review_candidate.ps1" -SourceDirectory "$C\src" -OutputDirectory "$env:TEMP\etgm-active911-build-r1" -CompileTimeoutSeconds 90
```

## 夹具与独立核验

新五函数从真实三参数Submit入口，不手造pending/due/deferred。两budget各四间隔，读取真实发送边界的count/time/payload，200ms/990ms不发、1秒恰一发；oldGit只有首慢可过，后续18目标红，DIAG记录实际差异。真实32次Submit/host结果不送receipt形成容量压力，33真Deferred后十次快速控制；真receipt释放容量、真Executed结束请求，后续不发。失联走Send真移除，非client走Tick真clear。旧人工pending seam仍在，不能把原211全称真实Submit入口。

产品（6调查，局部diff补证）、新fixture（10调查/3源）、raw（8调查/0源）分别限定confirmed，静态不是执行PASS。raw逐名/顺序确认原211两侧全PASS；main完整三path diff审核确认原断言/调用与变异逻辑不删。fixture未独立读全旧diff、全量候选/依赖binding、最终归档及清理独立核、outer原始流独立核仍未验，不追加原票之外的全量binding门。初设计结论和请求diff时的缺证报告保留；后补产品diff局部撤销缺证，不洗其它限制。

## 进度与清理

当前进度：已勾 3/3（本轮 +3），只对应原票三项有限源码/离线/限定独立核验。实机/真实Steam弱网/SDK拥塞/冷却与原生效果/GC-FPS、全流程未验；PR合入后按现行口径行政关功能票，不补父表。

测试前预定四个TEMP输出：etgm-active911-current-r1、original-r1、original-input-r1、build-r1。入口自身已清生成程序集/scratch；raw归档且独立读者结束后，主会核绝对路径、owner、祖先/叶reparse、结束进程、可取得消费者和固定文件集合，四目录已实际退役。不可取得系统进程字段不是全机无消费者证明。保Git基线/活跃候选及轻量原始结果，未来检查需重新生成七源码输入；不触旧#887/#898或peer拒清、local、正式插件、资源/存档配置、.codegraph，无回收字节统计。

另一个倒序重试双效果RAW不在本补丁：真实443双字段与显式Sockets未接管前提有新的限定静态补证，未执行真实拥塞，不声称默认Legacy的WouldBlock或整件道具无效。后续串行处理，不能用本票290通过替代它。未使用WINDOW。
