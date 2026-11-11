# 大厅门单遍统计

更新：2026-11-12；关联 [#796](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/796)。

## 当前组合（PR800后）

当前进度：已勾 **3/3（本轮 +0）**。基线已接受 `6ca081fe`（Spice258/wire255），原PR799/b843正常merge至冻结 `643f330f`，只改Evaluate原11+/6-，保最新Spice、F9、枪魂与接纳；无需新兼容号。独立源码核已确认返回/两人数/完整槽序与真实旧方法提取，静态不代测试。

本组合四检查各一次：完整451源码/63资源/18引用、compiler0/0错误/102警告，sourceHead/toolHead均643；Gate102case/918check/0失败；F9语句192/0与固定旧192/108（两compile0，旧run1/真实名单）；前厅60/69/14、六真实EXIT0与integration PASS。旧652诊断未重跑，仍是下列历史来源；旧hash heartbeat尾明确未跑。初只读预检的引号/短号失败在测试前、无产物，不改成通过；随后固定入口仅一次实跑。

输出为 `TEMP/etgm-triage-20261110/integrated-796-r1`、`TEMP/etgm-integrated-796-build-r1` 与整合树 `build/integrated-796-{gate,panel,foyer}-r1`。独立checker留下JSON/raw及活跃DLL，临时源码/EXE/私有编译区自清；后检转存的实际盘点由主控读取，不猜不可见残留。四JSON、Gate/F9完整原始日志及前厅四摘要/六EXIT已独立有界核验；盘点仍是checker存储记录，非静审者实时查进程。未实机/FPS/GC/WINDOW/部署；原3/3仅离线判据，不关父总表，旧清理拒绝保持。

## 原候选范围与基线（保留历史）

- 当前进度：已勾 **3/3（本轮 +3）**，仅本票离线范围；待正常分支PR融合，未实机/部署/发行。
- 原编辑基线/固定方法对照 `7d2dfac6`；实际受检候选HEAD `65224d89` + 四staged377增/6删。正常3way应用原editorpatch，main核applied/checker前后/currentpatch无diff，source未改。compat **257** / wire **255** 不变。
- 产品仅 `EvaluateFoyerGate` 一个hunk11增/6删：去每调用两heap数组及第二遍，逐slot一次Observe、同distance累计present/required与allowed。失败继续完整统计、非主门out0、有限center/point、固定有限正半径2.5、边界等号、至少一连接均保。有限极值距离溢出+Inf仍拒绝，断连坏点不阻。延用原判据，不新增guard/cache/field/helper。
- 不改Tick、Observe、FoyerAssemblyMask、共享电梯core、门口时机/开局事务、角色/ready、BossRush或协议。

## 实际检查与独立核

- 真Roslyn Span提取当前及固定7d2旧Evaluate，旧方法仅标识改名；共享IsMainFoyerDoor/FoyerAssemblyPoint、Exits半径/core、Combat的IsFinite和Mod MaxPeers均取真实源，未复制业务body。
- 真方法同程序集102具名场景/918检查、compile0/test0、0FAIL。各方法分别核明确bool/present/required/完整slot观察顺序再核一致；覆盖mask0..15、边界/越界、NaN/±Inf中心与点、断连坏点、有限极值溢出、失败后继续统计、非门/null、刚体优先/transform回退。typedVector2/Observe只边界替身，不代真实Unity观察。
- 受影响诊断切片当前207/0（compile0/test0），固定旧基线207/48、no-log207/45（均compile0/test1，具名失败符合预登记），不编译失败假绿。
- 前厅rules60/wire69/navigation14及integration通过；六编译/运行exit0已从checker原tool_result转录，原runlog仅四摘要，不补造。旧hash heartbeat尾明确未跑。
- 全产品450源/63PNG/18引用、compiler0、0diagnostic、102warning。实际sourceHead652/toolHead838，102warning原全文已工具退役，未逐项读原流。
- 独立实际候选核第一轮12call：验收1/2限定confirmed、3整体unverifiable（缺读原回归raw，完整编译子项已核）。另独立8call窄核亲读前厅原stdout与diagnostic raw补足第3为confirmed；旧unverifiable保，不重跑测试/改源。

## 交付边界与清理

检查期间主线已PR798合F9至838288ed；本次结果只属于652+796，不冒838组合已验。新PR正常融合须保F9/枪魂/接纳/前厅退役，并按新组合实际检查，不wholeMod覆盖。候选用Git commit/PR，不新增hash/身份回执。

各runner正常退役临时source/exe，full私有compile目录删除。轻量JSON/raw在[证据目录](evidence-foyer796-20261112/execution.md)；归档后main删除三个completedrun被工具入口保护拒绝，外层清理BLOCKED，不绕保护/搬文件，重复轻量输出待合法处理。local另受入口限制，不worktreeremove旁路；主WIP/正式插件/资源/存档配置/.codegraph不触。

没有实机/Steam/socket/Unity/WINDOW、清理故障注入或分配字节/FPS/GC暂停测量。收益只源码确认消除两个小数组/第二遍，不声称卡顿根因已解决。Agent请求model标签与实际checker transcript不一致已在执行来源如实注明，不据请求名伪造模型身份。
