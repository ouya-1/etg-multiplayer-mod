# Ox 个人来源与同层阶段恢复候选

2026-11-15，refs #10。原产品基线 `5bf9ea83` 已正常快进合入392已接受基线 `8eb412c9`；隔离树 `etgm-npc-ox-source-20261115`，分支 `fix/npc-ox-source-20261115`。候选 r4 基于产品r3 `b97b8623` 与9份旧fixture依赖声明 `461872e6`，修复Erdos指出的真实掉坑销毁后反复重生；r3阻断保留，由主线转交Erdos续核。真实Ox夹具后续由Dewey编写，当前作者不自写复杂替身。主线已报main `009f4176`，Gunsling301/CJ14仍WIP；本轮保持原隔离基线，最终格式分配后的组合另轮冻结。本文件是来源与测试设计，不是执行结果。作者未编译、未运行测试或实机；#1035 原41/0及负控保持原范围，不重跑、不改写。旧 Gunsling 已结束结果与本任务无关。

## 正常链与实际资产

- `brave_resources_001` 数据库415为 `RobotArmItem`（6688091172144349827），416为 `RobotArmBalloonsItem`（4074563680412343632）。`RobotArmPlaceable`（8946880527113432459）实际 `BasicInteractItemGiver` 为415、flag=0、取得后销毁。气球附件实际为 `VFX_BalloonAttach`（4517906338192235348）。
- `dungeons/base_forge` 的 `NPC_Blacksmith_Forge` 有 ArmPoint；FSM -3872438279788387988 接 `armPickedUp`，读40500，进入说明。首次415原生 Pickup 置本人40500并动态分配416；后续目标层 Quest setup 分配415/416。
- `shared_auto_001` Ox FSM 847484998505504048 的 Test Armness 检查本人415，最后对白写40502/40501。原生40502触发成就。未找到发行资产绑定的 Dumbwaiter 组件；全反编译源码仅该类自身出现类型名，setup仅由类内Start调用。r3已移除该类setup、Interact两处patch和两个专属回调，产品限定已证实的Quest setup、Arm/Balloons Pickup与Quest Combine链；Dumbwaiter不列入本票支持范围或验收条件。
- 原生 `DungeonData.DistributeComplexSecretPuzzleItems` 选择普通非无害、非增援敌人并优先 signature，将物品挂入 AdditionalSimpleItemDrops；真实 `AIActor.HandleRewards→HandleLootPinata` 才产生死亡掉落。当前客机本地敌人隔离、复制体禁奖励，通用 EquipmentKind 不收415/416。
- Erdos确认415/416实际资产 `RespawnsIfPitfall=false` 且无防坑。源码链为AIActor坑伤 `ApplyDamage(..."enemy pit"...)`（3480）→死亡HandleRewards（3034）→HandleLootPinata（3014）→415/416原生SpawnItem分支（2715）；LootEngine.SpawnInternal（256）不设置防坑。DebrisObject.FallIntoPit（1195）及水坑/动画分支调用MaybeRespawnIfImportant（1368），该方法因RespawnsIfPitfall为false返回，随后原生Destroy销毁拾取物。r3将Unity已销毁引用当尚未生成，State3每tick重造且journal无法表达丢失，属真实阻断，不是测试失败记录。
- 原生 CurrentRobotArmFloor 是个人 fsProperty，失焦/正常退出会保存。正常保存后的同层重启不重复生成已组合阶段是反证，保留。需要补的是 journal 已记消费而原生阶段尚未落盘的新进程恢复缺口，不能描述成所有正常退出丢阶段。

## 产品接线

1. `NpcOxSources` 的具名 transpiler 只覆盖 Quest setup、Arm.Pickup 内的资格读取及分发调用。个人 flag 读原生 m_flags，统计按原生 session+character 求和；不修改其它地图生成读数，不修改 host/client 永久旗归属。普通生成和 checkpoint生成覆盖都不会替换这些具名读取。
2. 首次动态/初始请求记录到本人 Ox 状态；0.35秒重报。主机按已准入 participant 接受，来源与 participant 绑定。主机调用真正原生分发器选敌，立即将本次追加条目转存为 Ox 私有来源，避免变成主机通用掉落。没有按ID全队复制，没有在玩家脚下补物。
3. 主机真实 `HandleLootPinata` postfix 将该敌人的所属来源变为地面态，并记录原生掉落位置/精灵中心偏移。只有对应本人收到源状态，在真实 LootEngine.SpawnItem 生成可原生 Pickup 的415/416。气球按本人来源附到真实主机敌人/本端该敌人的复制体，不在敌人奖励禁令中开通通用奖励。
4. 原生 Pickup/CheckForCombination/Combine保留；成功 Pickup 更新 Taken，组合记录绝对 Stage、Completed和两物已消费，并触发现有 journal 写入。来源State0无来源、1待分配、2敌人携带、3可落地、4已生成后消失；领取仍由Taken记录，State4不设置Taken/Completed、不推进阶段、不改个人旗或原生防坑。重复请求不重新抽现有携带者或State4终态。
5. journal保存本人 stage、三个人旗、资格、本层已消费、请求位及两来源。生成前先读已授权 journal，将绝对阶段补回；已有更新的本端阶段/真旗不倒退。#1035 继续装配已持物，其后只补来源状态与已消费来源退役。恢复期间不生成可交互新物，恢复后等待主机当前来源快照确认；主机活进程保同层来源，不增加主机同层崩溃持久恢复。
6. 真正楼层清理沿 ClearNetworkRooms 退休两地面副本/附件并清本层状态；个人阶段仍由原生保存。会话外/前厅原生路径保留。
7. `ObserveNpcOxSourceLoss`只认现有两件落地引用：State3且未Taken、C#引用非空但Unity对象已销毁，才记State4、递增Revision并催发。首次尚未生成或新进程重建为C#空引用，不记丢失。真实Show在再次生成前观察并尝试持久化；真实Capture也先观察再复制，避免已经销毁却在下次Show前存成State3。Report增加两件来源State；主机只采纳消失终态，仍独占敌人分配/死亡位置，已有终态不被旧Report复活；Snapshot保原单调接收，接受State4也持久化。journal沿原来源State字节保存4，新进程不再造此来源。
8. 清理区别依据实际入口：正常Pickup先置Taken并清对应引用，Combine置Taken3并清引用；#1035 RestoreNpcOxItems只删除本次已持位的场景重复物，随后RestoreNpcOxSources合入实际held位，再RetireNpcOxTakenSources清Taken来源；失败清理仅销毁restore.created，来源地面物在恢复阻塞期间尚不生成。ClearNpcOxSources随ClearNetworkRooms清状态和引用；Show与真实持久化入口已有加载/恢复门，卸载期间不观察。正常同玩家重连不清这两引用；存活State3保原实例，已销毁State3才收敛为4。未增加通用OnDestroy钩子、ledger或坑保护。

## 主线整合边界

- 已保392基线的 `ClientJournalFormat=13`（读12）、`HostCheckpointFormat=14`、compat296；Ox没有修改版本常量。当前候选在真实NPC交易尾段之后先完整读写392 jail块，再读写 `NpcOxSourceWire.JournalTag` + presence + 32字节Ox状态。12无尾得到 `jail=null, ox=null`；13仅jail尾得到 `ox=null`，两者均代表缺Ox记录，不能解释为已完成或已恢复。392的个人来源字节3/持钥匙数/开锁旗不参与Ox阶段推断。
- Fermat任务恢复拟使用schema14，尚未整合到本树。主线统一分配最终schema/compat及Gunsling与Ox尾段顺序；当前追加Ox的候选载荷不能冒称是已发布CJ13兼容格式。整合时保392前缀，按主线最终顺序调整后续两个独立块；主机仅楼层边界恢复能力不扩大。
- 消息号暂选本基线空闲 `0x6A`，单文件常量；主线须核并行占用。已接 IsCompletePacket、IsWorldPayload、host/client dispatcher及transport policy。r4线上Report由16增至18字节（尾两字节为Arm/Balloons State），Snapshot仍40字节、journal状态仍32字节；来源State允许0–4，5以上非法。外层复用现会话/楼层/来源绑定门。未修改compat/schema常量，最终由主线统一分配。
- 已给既有fixture补明确的无Ox来源边界：RecoveryJournalIncomeTests、RecoveryCommitFixture、RecoverySaveSlotTests、NpcGunPaymentTests、ArkRouteTests、NpcOxRecoveryTests；合入392后另补NpcJailKeyTests，以及提取真实ClearNetworkRooms的NpcGunslingChallengeFixture、RoomAdmissionTests空清理声明。空source捕获/codec及预加载/后装配接口只服务它们原有无来源场景，空codec不读写Ox字节；#1035继续编真实持有partial，但新来源调用为空，不冒称验证新来源。392夹具保真实jail/交易codec和原判据，但不验证最终组合格式。相关runner含 journal-income、floor-receipt、commit-review、save-slot、gun-payment、Ark、旧Ox、jail-key、gunsling-challenge、room-admission；verify_recovery_journal_spans为提取消费者。当前不运行这些旧套或旧hash入口。主线并行schema合并时需保留这些接口，原检查数不因补形状而重记新结果。
- `RecoveryState`、#1035 `NpcOxRecovery` 未改。新增journal接线位于 `RecoveryJournal` / `Reconnect.PrepareRecoveryForFloorLoad` / `RecoveryCommit`，主线合并时与并行392/Gunsling按具名调用并存，不能互相覆盖。

## 独立具名夹具设计（待实现与执行）

夹具应提取完整 `NpcOxSources`、`NpcOxSourceWire`、`NpcOxJournal`，真实hook安装和实际Harmony；原生完整RobotArmItem/Balloons/Quest、DungeonData分发器、AIActor.HandleRewards/HandleLootPinata及所需成员；真实Acquire/Use/ClearPerLevelData、真实BasicInteractItemGiver；不得手写“死亡通知”等价替代原生死亡链。Dumbwaiter接线已移除，不需要对应行为用例或替身。完整死亡函数的随机普通金币/战利品依赖可用明确空资产替身，Ox分支不得替代。

| Case | 必须观察的行为 |
|---|---|
| personal-setup-authority | 开启真实普通生成/续局GetFlag/stat覆盖钩子；host已完成/client未完成及反向，实际Quest仍按本人阶段/资格产生来源；非Ox调用仍读主机生成值。 |
| first-arm-dynamic-balloon | 真实giver→415 Pickup→本人旗/对白→真实请求wire→主机真实分发；之前无416请求，之后只分配本人416；不产生主机通用drop，不改变其它参与者旗。 |
| later-stage-both-sources | Stage4/3/2/1真实Quest分别请求两物；两名不同阶段参与者互不串源，主机已完成仍服务本人请求；保持signature/nonharmless/nonreinforcement选择。 |
| real-enemy-death | 正常击杀走实际HandleRewards/HandleLootPinata，来源在死前不可领取、死后位置为敌人掉落点；同ID普通物/其它AdditionalSimpleItemDrops保持原规则；不能靠手调postfix证明死亡接线。 |
| delivery-retry | 丢Report/Snapshot、重复Report、重复死亡、旧Snapshot晚到均不重抽/重造；先到死亡源、后到旧携带态不能撤销地面态；所属身份/楼层由真实分发门保留。 |
| native-pickup-combine | 两种拾取顺序均走真实CheckForCombination/Combine，绝对阶段只减一次；重复源包不再造物；气球玩家附件/敌人附件正常退休；不新增本人击杀/必须到场规则。 |
| held-arm-restart | 真实首次取415→真实CaptureClientJournal/codec→新插件/新玩家预加载恢复→实际setup→#1035装配→主机旧416来源续接；不重跑首次Pickup/对白/分发、不丢另一种未持来源。 |
| ground-source-restart | 真实敌人已死、本人尚未拾物→journal→新玩家同层恢复；等主机确认后原死亡位置重建一次，领取后不能因晚包再造；测试同玩家短断线不清来源。 |
| native-source-loss | 分别对415/416走真实敌人坑伤死亡及DebrisObject原生掉坑销毁；真实Show已生成一次，Unity帧末销毁后为假空引用，后续tick只转State4、不再Spawn，不改Taken/Completed/Stage/个人旗。不能只将字段赋C# null或手调来源postfix冒充自然销毁。 |
| lost-source-recovery | 真Report18→主机接受→真Snapshot40→Capture/codec→新进程同层恢复均保State4；旧Report/旧State3快照不复活，未收到最后report但journal已存4时仍可上报收敛。另测Show前真实Capture先观察已销毁引用，旧journal3由活主机已知4收敛。 |
| source-cleanup-distinction | 首次State3尚未生成、新插件恢复State3均可生成一次；短断线存活实例不补造；真实Pickup/Combine、#1035持有恢复/失败清理、ClearNetworkRooms换层均不制造State4；不得手写清理算法替代真实入口。 |
| combined-before-native-save | 真实组合后模拟原生stats盘仍旧值、journal已有新值；完整journal解码及生成前Prepare恢复新绝对阶段；不再次减一，不生成已消费来源，主机不同阶段不覆盖本人。 |
| native-save-newer | 原生stats已比旧journal更前进，恢复不得倒退或把旧持物重新变可组合；保正常退出已保存的反证。 |
| floor-and-legacy | 真ClearNetworkRooms清本层来源，跨层只带个人阶段不装旧held/地面；旧无尾journal可读，不伪称缺字段输入已完整恢复首次来源。 |
| jail-tail-coexistence | 提取真实392及Ox codec；实际12历史编码无尾、13历史编码含非空jail尾分别得到ox=null；新组合同时保jail字段与Ox绝对阶段/来源。392个人状态字节3不得使Ox变Completed，主客不同阶段/旗互不覆盖；最终schema及Gunsling尾部合并后另做组合检查。 |
| wire-journal-invalid | 实际codec拒错误长度、kind、padding、非法stage/flags/state、NaN/Infinity及坏尾段；不把编译/解析失败当行为红。 |

负控至少覆盖：个人读取退回主机、动态请求丢失、host忽略client来源、绕过真实死亡/过早落地、owner错投、重复请求重抽、late snapshot回退、消费位不记、journal不写绝对阶段、预生成恢复缺调用、真换层不清来源；新增自然消失仍重生、用普通null判断误吞首次生成、Report漏终态、旧来源覆盖终态、Capture漏消失及将消失伪记Taken。Unity替身必须区分ReferenceEquals与销毁后的重载相等，原生掉坑逻辑仍提取真实方法；未执行Unity帧调度的边界须明确。只改独占TEMP提取副本，保每项真实FAIL与infra分离。不要重复旧#1035、Gunsling已结束套件。

夹具与执行仍待独立工作者；没有 runner 入口或检查数可报告。Unity实例/动画/附件渲染、Steam/UDP真实时序和实机均未验；未用WINDOW。候选需独立完整编译及静核后才谈验收，不以本文设计当绿。
