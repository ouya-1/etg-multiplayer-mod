# #1085：客机同层重启后的Clone等待

基线`009f4176`，产品`353c91ee`，最终验证`13d0ed08`已融合保护顺序PR1099、取消加入PR1095、NPC302。PR1086；3/3仅源码/离线。主代理实现、Turing隔离编写夹具、Wegener执行、Parfit独立静核。未实机/部署/发行，未用WINDOW，N/T不适用。

## 修复与资格

实际CaptureClientJournal仅在本地倒地且localCloneWaiting时保存既有vitals bit4。成功completion以原journal为凭据：同层、before/after死亡次数匹配、host life未推进死亡或已复活、最终仍倒地，才重算after.flags；Publish再同步本地等待。允许host死亡记录滞后，不从持有物/ACK/当前snapshot推导旧缺位资格，无receipt的hostResume保原路径。

复活、消费换层、较新死亡不能复用旧等待；保原全灭优先级、最低连接席位与选中一人耗一件规则。原#521的2/3与实机缺证不变。枪魂待执行上限/hollow/魂堆/篝火/计划与英雄不由此票代验。

## 实际结果与失败

| 检查 | 实际结果 |
|---|---|
| clone-r1（修保护顺序前） | 25/0 |
| completion-r1（修保护顺序前） | 252/49，原结果保留，后续检查当时停止 |
| 最终clone-r2 | 25/0，编译/测试/runner均0 |
| 15目标负控 | 每组25项，编译0/测试1/runner0，所有目标FAIL命中，无INFRA |
| 最终completion-r2 | 277业务项/0失败；五合成观察仍oldAssertion=FAIL，意外观察失败0；整体带已报告限制 |
| 最终完整编译 | 501源码/0错误/102警告，工具/编译退出0，无Retain，自清DELETED |
| 合武器303后的完整编译 | `bee73d1e`，501源码/0错误/102警告，工具/编译退出0，full-r2；恢复本体不变未重跑局部用例 |
| 合入时NPC Gunsling304组合补验 | `3850d86a`，clone-r3为25/0，completion-r3为277业务0失败及五原FAIL观察；full-r3为502源0错/102警告 |

负控失败数：capture-waiting 6、capture-invents 11、publish-waiting 3、same-floor 1、before-death 1、after-death 1、host-death 1、revived-death 1、host-lag 1、journal-bit 3、next-downed 1、snapshot-alias 2、vitals-waiting 4、clone-consumer 5、early-publish 5。后两种先出现其它FAIL时也核指定目标实际存在，不以任意失败代检出。

原49失败揭示既存幽灵恢复保护预期顺序错误，已由独立#1098/PR1099修并验；另外五项合成退休要求每个无回调端点后立即停止，仍执行和单列，不算通过。最终组合的观察继续调用与未发布/未持久化/不重放详见同轮JSON及#1098说明，不写“所有测试零失败”。中间合并runner遗留三行冲突标记由`13d0ed08`在执行前修正，没有运行失败证据，不能伪造为跑过的失败轮次。

命令：`tests/test_recovery_completion.ps1 -CloneRecovery -OutputDirectory <全新TEMP>`；负控加对应`-NegativeControl`。不带CloneRecovery为共用completion回归。完整编译走现役build_review_candidate。最终之后只融合NPC文档，未重跑无变化检查。

PR1086已合入`3850d86a`，#1085按源码已合入、实机未验关闭，合入时独立树HEAD与origin/main一致。合入窗口同时进入Gunsling PR1079，新增journal任务段/Ready，故另做r3组合正控与完整编译。Turing窄核12行Clone完整保留，空任务段与产品EOF语义一致；夹具仍使用空任务/Ready端点，不能代Gunsling+Clone实际混合库存恢复。旧15负控的判据未变未重跑。

## 证据范围

实际完整Capture/Validate/Encode/Decode journal payload、Vitals codec/Tick/host accept、TryBeginTeamClone、完整completion和receipt捕获/续期。串联真实采集→编解码→冻结receipt→ACK完成→即时再采集→Vitals发收→主机Clone选择；初次库存/钱包安装、真实Clone协程、网络发送、持久化和Unity为端点。receipt跨层续期使用具名既有分支投影，不代完整首次恢复事务；原journal与snapshot/runtime vitals引用分离。

没有真实历史format12外层文件；当前payload缺位输入不能冒充历史磁盘兼容验收。合成before=d−1再ACK=d仅用于独立隔离before条件，不宣称正常路径死亡计数倒退。失败中未提前发布、重复ACK/新nonce不重放真实方法已覆盖；真实进程重启、Unity时序、Steam、原Clone库存/消费/路线加载未验。Parfit已复核最终12行和保护顺序组合无阻断。

17组最终测试都清理生成CS/EXE，保JSON/轻量日志/无哈希成员位置；编译仅留result，旧失败保最小证据。路径、重解析点、所有权及活跃消费者检查由维护后的runner执行；未触local、正式插件、游戏资源、存档配置或.codegraph。最新融合源码303，安装271和发行284保持。
