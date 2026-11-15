# Albern 真相箱解封候选与独立执行入口

日期：2026-11-15。源码与专测已由作者冻结、独立执行者验证、独立静核接受；实际结果见末节。未实机、部署或发行，未用WINDOW。

工作树：`C:\Users\admin\AppData\Local\Temp\etgm-npc-truth-chest-20261115`。
分支：`fix/npc-truth-chest-20261115`；基线：`9bcf6f20349871548f05fd29da520a538d0ada5f`。
关联 Issue：[#1046](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1046)；本候选提交使用 `refs #1046`，保留冻结时的验证口径，独立执行结果由主线记录。
首次受检为该基线的冻结候选；随后正常合入shortcut/Bowler/Ox及任务枪候选，最终兼容号与组合构建另记，不将首次491源结果冒充最终组合。

## 冻结路径

- `src/EtgMultiplayerTruthChest.cs`：具名安装方法、原生公共操作入口前缀、真相箱解析/解封/终态发布。
- `src/EtgMultiplayerEnvironment.cs`：复用状态包、请求队列/ACK/事务账本、接收/重复广播/晚生消费者、Opened 补解封。
- `src/EtgMultiplayerChestRevival.cs`：原生 coop 变换正常完成后重施已收到的解封结果。
- `tests/TruthChestTests.cs`、`tests/TruthChestFixture.cs`、`tests/test_truth_chest.ps1`、本说明。

`InstallEnvironmentHooks` 仅新增对 `InstallTruthChestHooks` 的调用。`NpcInteraction` 未编辑，不占用 Ampere 的个人奖励安装接点。不修改其它 NPC、箱子奖励来源、共享商品/个人旗规则。

## 原生与实际资源依据

安装主仓的 `decompiled/HutongGames.PlayMaker.Actions/OpenTruthChest.cs`：OnEnter 26、OnUpdate 40、OnExit 50、private OpenChest 58。计时和 early-exit 都在同一个 OpenChest 汇合；原生方法直接写 IsLocked/IsSealed，不经过 Chest.Open 或 Unlock。补丁仅替换该公共操作，保留 OnEnter/OnUpdate/OnExit/Finish 与 NPC 原生状态调度。

`decompiled/Chest.cs`：IsTruthChest 226；Initialize 609 绑定 OnBreak；OnBroken 792，805 设置 IsBroken、815 销毁锁、828 设置 pickedUp；HandleCoopChestTransform 1812，1833 恢复缓存锁，1873 缓存原锁，1909 改变位置。既有 `CoopChestInitializePrefix` 在变换前冻结 Chest/Major 两个身份；真相箱解析使用既有 Chest 身份，不以变换后的坐标代替身份。

下表是前序实际 UnityPy 读取的轻量定位，非本 runner 的运行结果；不包含资源/反编译原件。

| shared_auto_001 资源 | PathID / 字段 |
| --- | --- |
| NPC_TruthKnower_Room | 5513892774266322306；两个静态放置，各 spawnChance=1、无 instance prerequisite |
| NPC_Truth_Knower | GO -2422245252394698697；TalkDoerLite 4323395579212127732；局部位置 (4,7) |
| TruthChest | GO -8190348136195305104；Chest -5201455547554087579；局部位置 (6,7)；IsLocked=1、IsSealed=1、IsOpen=0、NORMAL |
| MajorBreakable | 8035978389892591648；HP40，usesTemporaryZeroHitPointsState=true，destroyedOnBreak=false |
| Truth Knower FSM | -8072008586635222845；redSelected / blueSelected 均进 Doubt |
| Doubt | 非 sequence；PlayBraveAnimation inspect 等待4秒；OpenTruthChest delay=3、openOnEarlyFinish=true；FINISHED→Success |
| Truth Chest Watcher | 519132839355980812；仅 destroyed→truthChestDestroyed；其余 locked/unlocked/sealed/unsealed/opened 事件为空 |
| 锁层级 | TruthChest / lock / Lock；LockAnimator -4036121190337853229；动画库 8488732804872615289 |
| 锁动画 | truth_lock_idle：8帧、9fps、Loop；truth_lock_open：7帧、9fps、Once |

Success→Vanish 原生 EndConversation；破箱事件→Chest Destroyed→Quick Vanish。前缀不重放远端 NPC 对话，不修改退出行为。仅 UI 清理不等于 action.OnExit；专测的 early-exit 是明确调用原生 action.OnExit，未声称 locked conversation 中正常走开一定可触发。

## 最小闭环

继续使用 40 字节 `MsgEnvironmentState (0x7D)`：Chest kind=5，status=8 表示解封请求/状态；byte27 的 bit2 标记 TruthChest，原 coop/revival bit0/bit1 保留。没有新包、新持久 ledger 或 NPC FSM journal。

客机在原生 OpenChest 时点提交既有环境请求；主机队列入账 Busy，真实实体解封后才 Applied。主机暂未找到该具实体，沿既有队列等待，采用既有5秒请求期限；仍缺实体则 Unknown，客机超时仍是失败。重复事务用原账本回 ACK，重复答题保持同一已解封 revision。

主机每次环境快照重复未开箱的解封状态。客机先收状态后生实体时保留原 pending replay；超过热重试次数后沿现有5秒慢重试。新的 Opened 先到也清除真相锁；普通箱子保持原行为。解封状态只清相同对象的解封请求，保留 Open 的已发/排队请求。

原生 OnBroken 后把终态镜像到 Chest 身份，阻止此后答题或 Doubt 退出把它重新发布成解封。Chest/Broken 仅记终态，实际 Break/掉落仍由原 Major 身份的现役路径执行。Major 先到时，解封消费者看本端 IsBroken，不再播放锁动画。Carried 沿已有不可逆终态。

coop 原生协程正常完成后重施已接受的解封/Opened，防止 m_cachedLockedState 重新锁住；提前 Dispose 不当完成。仍使用原生协程和现有生命周期，不新增恢复调度器。

恢复保证限于主机仍活着、同一层环境账本仍在：同层迟到/重新连接/客机重新生成实体可收到重复状态。未提交到主机的答题随客机进程死亡不持久化。跨层清环境状态、主机 checkpoint 边界恢复和客户端 journal 均沿原政策，本票不承诺中途楼层世界恢复；不改变 HostCheckpoint schema。

## 独立执行

在此工作树运行，使用 PowerShell 7 / NoProfile；当前候选尚未提交，所以**不要给 SourceRevision=HEAD 或基线**，那会选择没有新 partial 的旧代码。

```powershell
& 'C:\Program Files\PowerShell\7\pwsh.exe' -NoProfile -File .\tests\test_truth_chest.ps1 `
  -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' `
  -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled'
```

默认创建独占 `%TEMP%\etgm-truth-chest-<guid>`。可显式 OutputDirectory，但须是此前不存在、名称同前缀的 Temp 直接子目录。提交候选后可用 `-SourceRevision <候选提交>` 选择全部产品输入，夹具和 runner 来自当前树；报告分别记录来源。不使用旧 hash runner 或隐式安装路径。

runner 编译/运行基准和七个定向负控：缺 early-exit、缺破箱镜像、缺 coop 恢复、解封误清 Open 请求、丢晚生 pending、缺重复广播、Opened 未清锁。负控必须编译成功、退出1且命中特定行为断言；异常/编译失败不算成功杀死负控。

runner 使用真实 Harmony；抽取并执行完整原生 OpenTruthChest 类、原生 HandleCoopChestTransform 方法；执行当前 Truth partial、原事务账本及选定真实产品方法（发包、重发、入队、ACK、发布、接收、晚生重放、开箱视效）。周期广播单独抽取 TickEnvironment 最后的真实 foreach，不执行其它服务 tick。专测覆盖主客身份、3秒/零延迟/早退出、重复答题/丢ACK、先 Opened、破箱两身份乱序、排队破箱、Carried、晚生实体、跨层/期限、coop 缓存锁与中止协程。

替身边界：Unity 对象、场景注册/查询、传输、世界 envelope、动画执行、音频、Chest.Open/OnBroken 及掉落、FSM 调度均是夹具。原生 coop 方法与 action 方法是真源，但没有 Unity 引擎执行；红/蓝标签共同进入相同 action 依赖上表资产绑定，未执行 PlayMaker 资源 FSM。完整 ClearEnvironmentState/主机恢复流程、客户端进程重启、真实携箱销毁和玩家对话退出未执行。无实机、无网络时序验收。

清理仅处理本次登记的输出直接子文件；先核绝对路径、祖先/文件重解析点、所有权和活跃消费者，再删生成源码、依赖复制件及可执行文件，保留日志与 result.json。条件不满足记录 cleanup=BLOCKED，不绕过删除拒绝。

完整产品编译、与最新主线合并后的 compat 协调以及既有专项夹具兼容由独立执行/主线处理。此候选增改共享 Environment 方法字段，旧的“只抽取部分方法、手写环境字段”的专项夹具需跟随依赖更新；本专测不据此声称全库测试通过，也不改旧 hash runner 扩大本票。

## 独立执行和静核

冻结产品ab77b42d由Faraday独立执行默认入口。结果`%TEMP%/etgm-truth-chest-3d6e0d6fa8424b94aaa23f1c05be8f33`，实际如下；没有跑不存在新partial的历史版本，不把负控当历史红。

| 输入 | 检查/失败 | compile/test | 编译警告 |
|---|---|---|---|
| 当前候选baseline | 61/0 | 0/0 | 9 |
| early-exit | 47/4 | 0/1 | 10 |
| no-break-terminal | 61/1 | 0/1 | 9 |
| no-coop-restore | 61/1 | 0/1 | 9 |
| clear-open-request | 61/2 | 0/1 | 9 |
| drop-late-entity | 61/4 | 0/1 | 9 |
| no-repeat | 61/1 | 0/1 | 9 |
| opened-with-lock | 61/3 | 0/1 | 9 |

七负控均命中指定断言，编译错误0、运行stderr为空；runner退出0，scratch源码/依赖/EXE已清，保result和日志。early-exit在目标失败后不继续该分支，检查数减少不表示缩减判据。独立完整编译首次491源、18引用、63PNG，0错/102警告、compiler/runner均0，输出`%TEMP%/etgm-npc-truth-chest-candidate-9c8feb5ebfd44345af3d9229c106de99`，compile已清、DLL保候选。

Erdos独核接受产品与夹具限定范围。晚生实体是合成输入，不宣称实际资源必然晚生；ClearEnvironmentState未执行，完整退出/主机续局仍缺运行证据。静核不是实机验收；未用WINDOW，N/T不适用。

最终组合接入#1047、最新武器和隐藏入口：f25bd914/compat291完整编译**494源、18引用、63PNG，0错/102警告，compiler/runner均0**，独立执行者Dewey；输出`%TEMP%/etgm-npc-truth-hidden-candidate-fe02b30c90914a0494e8012ecc7f7254`，compile已清、DLL保当前候选。前一组合53aa217e的493源0错在`etgm-npc-truth-gunsling-candidate-62530504c66748b1ad3fde1ac30aee8f`，归属分开，未重复局部。随后16个非Truth夹具仅补范围外接口、ChestRevival非法bit4改bit8，产品未变。

PR1055已合入；#1046与#1047均按原限定源码/离线3/3关闭，源码已合入、实机未验，父#10保持开放，不将行政关闭作为原生验收。

有限兼容代表未通过，保为既有基础设施阻断：ChestRevival在`%TEMP%/etgm-npc-truth-chest-revival-d0ac6f49788342b3941066557ba99e29`编译4错，缺既有SellPit常量及两个接口，测试未执行，scratch已清。Fireplace normal在`%TEMP%/etgm-npc-truth-fireplace-41dd128cbf654137ae16795a25b56b80`因原owner检查拒绝，编译未开始、cleanup也BLOCKED；目录保留，不换方式绕保护。它们不是Truth行为失败，也不能写成其它环境回归通过；未扩大修复无关旧夹具。
