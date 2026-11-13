# 冷作用域首条枪音频

2026-11-13，关联[#906](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/906)。原受检源码提交 `95640d23784ec7d9782ecddefebe9615865407a7`，原基线6943a9be；下列416/0、416/8和full464均为该历史证据。候选用Git commit/PR，不新增patch/哈希/前后身份回执。

## 当前主线整合

本轮从accepted `eb860a22` 正常融合原PR907 `db13a5ec`，固定Git源码候选 `c2d0d6e9`，保原祖先及#899 Transport退休End、#898 Playback位置修复、#492与全部主线，未触ActiveEffects911；wire255/compat268/0.268.0不变。Capture仍原44行补丁；Residual保RelayEnd六例、#898八例/helper/slot并注册Cold十三例，child保三个路径参数及两组源清单。cold目标未预暖或Copy。

main非实现者固定PS7检查：当前422/0；actualGit eb十一源配同fixture422/8，恰四cold首记录、两sameSwitch新sequence及两savedstop首记录，414其它据summary。full465/63/18、compiler0/0diag100warn，badge42/0+wiring5/268，四outer0/0/1/0。整合树快进到同一Git候选，应用后full/badge另0/0；局部422不重跑。原结果、命令、字面日志及核验见[当前轻证](evidence-audio906-current-20261113/current-r1/execution.md)与[应用后](evidence-audio906-current-20261113/applied-r1/execution.md)。

当前进度：已勾 3/3（本轮 +0），仅原限定离线。已PR913合入main389a29c3，关闭906/原907且正文/state精确回读；源码已合入、实机未验，不关父表。产品、夹具和raw分立限定静态核，不代执行；真实Harmony/Wwise/听感/Steam/wholeSession/native及全部输入独立binding未验，不加第三binding门。新正负生成副本/十一Git源与已归档badge重复日志按来源清，候选/回退/轻证保；旧失败、refuted设计及拒清原样。本轮不实机、存档、部署或发行；未用WINDOW。

## 缺陷与修复

有效cold capture作用域后，第一个其余条件合格并实际进入Publish的Site5 Event/Switch或Site6 duck，原先先取得tenure，再Publish内部CaptureOrigin刷新，清掉同次新建tenure；Current拒收，记录未Complete到Journal。正常floor/session清理及原生Gun Attack的Switch/duck触发链经独立补证成立；不是每层首枪必无声，也不保证第二条必过。旧强化断言unverifiable保留。

首次“名字/capability之后在外层立即refresh”设计被独立反驳：wrong/noowner/非本地枪会新触发原本不会触发的scope清理；该设计未实施。实际改为原GetComponent/owner/slot/id资格通过后、lookup/创建tenure之前刷新，out typedOrigin经原调用链传到Publish，Publish不再refresh。Switch刷新在same-state lookup之前；saved-stop保原Current资格、先清saved引用，refresh后重查，stable保持原saved，scope变化则原CurrentGun fallback。fallback同scope再取Origin不重复Clear，无需helper/cache/新guard；invalid Origin不再建无效tenure是明确边界。

## 原6943历史检查

新fixture四cold-first、四floor/wire目标、五控制；原403项保。cold入口完成Open/ACK后直接核captureEpoch/floor/wire/seq/Journal/tenure仍冷；不InvokeOrigin、不Copy。真实installed Post/SetSwitch prefix入Journal，TryPeek核具体seq/name/对象/lease/scope/位置，再source发送与hostPost/Switch。scope对照预热仅用真实native边界调用，必须新seq+新tenure，不能靠旧JournalCount恒真。

| 范围 | 原95640d23提交 | Git6943原版+同fixture |
|---|---|---|
| 完整音频 | 416 PASS、0 FAIL | 408 PASS、8 FAIL |
| 首记录4目标 | 均过 | Event/Switch/lower/stop均在首记录断言line62失败 |
| scope4目标 | 均过 | floor/wire sameSwitch新sequence在line64失败；savedstop新记录line62失败 |
| 五控制及旧403 | 全过 | 全过 |
| 编译/native IL元数据 | 均exit0 | 均exit0；test为1 |

full464源/63资源/18引用compiler0，0错误/100警告仅builder摘要，非逐条警告审核。三固定outer0/1/0，无超时。执行者main非编辑，不是独立verifier；installed wf-checker旧hash要求冲突保持BLOCKED。原始失败count/seq未打印实际值，不可仅凭raw证明丢记录或未预暖，机制和cold有效性由各自源码核与原文联合判断。

## 独立核验与限制

产品9调查/候选与原版2源限定confirmed：out赋值/资格前置/lookup前refresh/传入Origin/saved-stop与原fence。夹具12调查/6源限定confirmed真实cold及非恒真目标、原对照，child第7源未读保原缺证；另1Read补证confirmed新源完整复制、符号与csc接线及既有seam。raw逐行核416名称/顺序一致、准确8FAIL和408其它PASS，限定confirmed。原设计refuted、旧scope强化断言unverifiable及分核当时缺口不改写。

[轻量原始证据与核验](evidence-weaknet906-20261113/result.json)保命令/commit/退出/raw/限制。四路径diff范围、Git提交、归档和清理由main执行来源，非全部输入独立binding；原三项只要求限定核与来源/失败/缺证保，不新增绑定门。

## 清理与部署边界

四个906-r1 TEMP再生输出已按绝对路径、SID owner、祖先/叶reparse、结束进程与可取得消费者核后退役；留受检提交、Git原版与最小raw。不可取得系统进程字段保持未知。未来重验重新生成原版输入，不改历史结果。旧#898r1/#887/peer拒清、local、正式插件/资源/存档配置/.codegraph未碰，不统计回收字节。

无nativegame/Wwise听感/Steam公网/真实弱网/wholefloor/部署/发行，未用WINDOW。fixture floor/wire设置是外部边界，非完整换层/重连验收。正式候选交顺序整合会话；合入对应PR后行政关功能票，不改父表，不把局部全过当项目完成。
