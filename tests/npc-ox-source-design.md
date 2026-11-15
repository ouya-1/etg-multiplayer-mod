# Ox 个人来源与同层阶段恢复候选

2026-11-15，refs #10。原产品基线 `5bf9ea83` 已正常快进合入392已接受基线 `8eb412c9`；隔离树 `etgm-npc-ox-source-20261115`，分支 `fix/npc-ox-source-20261115`。候选 r2 按11产品路径与本设计提交冻结，产品与交Erdos静核的WIP相同；已有9份旧fixture依赖声明改动留工作区，未纳入本次提交。独立复杂夹具尚未编写，等静核真实缺陷回报后再安排；最终格式分配后的组合另轮冻结。本文件是来源与测试设计，不是执行结果。作者未编译、未运行测试或实机；#1035 原41/0及负控保持原范围，不重跑、不改写。旧 Gunsling 已结束结果与本任务无关。

## 正常链与实际资产

- `brave_resources_001` 数据库415为 `RobotArmItem`（6688091172144349827），416为 `RobotArmBalloonsItem`（4074563680412343632）。`RobotArmPlaceable`（8946880527113432459）实际 `BasicInteractItemGiver` 为415、flag=0、取得后销毁。气球附件实际为 `VFX_BalloonAttach`（4517906338192235348）。
- `dungeons/base_forge` 的 `NPC_Blacksmith_Forge` 有 ArmPoint；FSM -3872438279788387988 接 `armPickedUp`，读40500，进入说明。首次415原生 Pickup 置本人40500并动态分配416；后续目标层 Quest setup 分配415/416。
- `shared_auto_001` Ox FSM 847484998505504048 的 Test Armness 检查本人415，最后对白写40502/40501。原生40502触发成就。未找到发行资产绑定的 Dumbwaiter 组件；全反编译源码仅该类自身出现类型名，setup仅由类内Start调用。r2曾给该类setup和Interact加hook，但没有证据表明它们是本票实际链所必需：已证实链为Quest setup、Arm/Balloons Pickup与Quest Combine。应在下一修订移除这两处patch和两个专属回调，不以未来适配为保留理由；本次不改Erdos正在读取的r2产品，不将该分支列入已证实范围或新增验收条件。
- 原生 `DungeonData.DistributeComplexSecretPuzzleItems` 选择普通非无害、非增援敌人并优先 signature，将物品挂入 AdditionalSimpleItemDrops；真实 `AIActor.HandleRewards→HandleLootPinata` 才产生死亡掉落。当前客机本地敌人隔离、复制体禁奖励，通用 EquipmentKind 不收415/416。
- 原生 CurrentRobotArmFloor 是个人 fsProperty，失焦/正常退出会保存。正常保存后的同层重启不重复生成已组合阶段是反证，保留。需要补的是 journal 已记消费而原生阶段尚未落盘的新进程恢复缺口，不能描述成所有正常退出丢阶段。

## 产品接线

1. `NpcOxSources` 的具名 transpiler 只覆盖 Quest/Dumbwaiter setup、Arm.Pickup 内的资格读取及分发调用。个人 flag 读原生 m_flags，统计按原生 session+character 求和；不修改其它地图生成读数，不修改 host/client 永久旗归属。普通生成和 checkpoint生成覆盖都不会替换这些具名读取。
2. 首次动态/初始请求记录到本人 Ox 状态；0.35秒重报。主机按已准入 participant 接受，来源与 participant 绑定。主机调用真正原生分发器选敌，立即将本次追加条目转存为 Ox 私有来源，避免变成主机通用掉落。没有按ID全队复制，没有在玩家脚下补物。
3. 主机真实 `HandleLootPinata` postfix 将该敌人的所属来源变为地面态，并记录原生掉落位置/精灵中心偏移。只有对应本人收到源状态，在真实 LootEngine.SpawnItem 生成可原生 Pickup 的415/416。气球按本人来源附到真实主机敌人/本端该敌人的复制体，不在敌人奖励禁令中开通通用奖励。
4. 原生 Pickup/CheckForCombination/Combine保留；成功 Pickup 更新 Taken，组合记录绝对 Stage、Completed和两物已消费，并触发现有 journal 写入。来源未分配/携带/已落地/已领取分开；重复请求不重新抽现有携带者。
5. journal保存本人 stage、三个人旗、资格、本层已消费、请求位及两来源。生成前先读已授权 journal，将绝对阶段补回；已有更新的本端阶段/真旗不倒退。#1035 继续装配已持物，其后只补来源状态与已消费来源退役。恢复期间不生成可交互新物，恢复后等待主机当前来源快照确认；主机活进程保同层来源，不增加主机同层崩溃持久恢复。
6. 真正楼层清理沿 ClearNetworkRooms 退休两地面副本/附件并清本层状态；个人阶段仍由原生保存。会话外/前厅原生路径保留。

## 主线整合边界

- 已保392基线的 `ClientJournalFormat=13`（读12）、`HostCheckpointFormat=14`、compat296；Ox没有修改版本常量。当前候选在真实NPC交易尾段之后先完整读写392 jail块，再读写 `NpcOxSourceWire.JournalTag` + presence + 32字节Ox状态。12无尾得到 `jail=null, ox=null`；13仅jail尾得到 `ox=null`，两者均代表缺Ox记录，不能解释为已完成或已恢复。392的个人来源字节3/持钥匙数/开锁旗不参与Ox阶段推断。
- Fermat任务恢复拟使用schema14，尚未整合到本树。主线统一分配最终schema/compat及Gunsling与Ox尾段顺序；当前追加Ox的候选载荷不能冒称是已发布CJ13兼容格式。整合时保392前缀，按主线最终顺序调整后续两个独立块；主机仅楼层边界恢复能力不扩大。
- 消息号暂选本基线空闲 `0x6A`，单文件常量；主线须核并行占用。已接 IsCompletePacket、IsWorldPayload、host/client dispatcher及transport policy。线上Report16字节、Snapshot40字节；外层复用现会话/楼层/来源绑定门。
- 已给既有fixture补明确的无Ox来源边界：RecoveryJournalIncomeTests、RecoveryCommitFixture、RecoverySaveSlotTests、NpcGunPaymentTests、ArkRouteTests、NpcOxRecoveryTests；合入392后另补NpcJailKeyTests，以及提取真实ClearNetworkRooms的NpcGunslingChallengeFixture、RoomAdmissionTests空清理声明。空source捕获/codec及预加载/后装配接口只服务它们原有无来源场景，空codec不读写Ox字节；#1035继续编真实持有partial，但新来源调用为空，不冒称验证新来源。392夹具保真实jail/交易codec和原判据，但不验证最终组合格式。相关runner含 journal-income、floor-receipt、commit-review、save-slot、gun-payment、Ark、旧Ox、jail-key、gunsling-challenge、room-admission；verify_recovery_journal_spans为提取消费者。当前不运行这些旧套或旧hash入口。主线并行schema合并时需保留这些接口，原检查数不因补形状而重记新结果。
- `RecoveryState`、#1035 `NpcOxRecovery` 未改。新增journal接线位于 `RecoveryJournal` / `Reconnect.PrepareRecoveryForFloorLoad` / `RecoveryCommit`，主线合并时与并行392/Gunsling按具名调用并存，不能互相覆盖。

## 独立具名夹具设计（待实现与执行）

夹具应提取完整 `NpcOxSources`、`NpcOxSourceWire`、`NpcOxJournal`，真实hook安装和实际Harmony；原生完整RobotArmItem/Balloons/Quest、DungeonData分发器、AIActor.HandleRewards/HandleLootPinata及所需成员；真实Acquire/Use/ClearPerLevelData、真实BasicInteractItemGiver；不得手写“死亡通知”等价替代原生死亡链。Dumbwaiter待移除hook不新增行为用例或复杂替身。完整死亡函数的随机普通金币/战利品依赖可用明确空资产替身，Ox分支不得替代。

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
| combined-before-native-save | 真实组合后模拟原生stats盘仍旧值、journal已有新值；完整journal解码及生成前Prepare恢复新绝对阶段；不再次减一，不生成已消费来源，主机不同阶段不覆盖本人。 |
| native-save-newer | 原生stats已比旧journal更前进，恢复不得倒退或把旧持物重新变可组合；保正常退出已保存的反证。 |
| floor-and-legacy | 真ClearNetworkRooms清本层来源，跨层只带个人阶段不装旧held/地面；旧无尾journal可读，不伪称缺字段输入已完整恢复首次来源。 |
| jail-tail-coexistence | 提取真实392及Ox codec；实际12历史编码无尾、13历史编码含非空jail尾分别得到ox=null；新组合同时保jail字段与Ox绝对阶段/来源。392个人状态字节3不得使Ox变Completed，主客不同阶段/旗互不覆盖；最终schema及Gunsling尾部合并后另做组合检查。 |
| wire-journal-invalid | 实际codec拒错误长度、kind、padding、非法stage/flags/state、NaN/Infinity及坏尾段；不把编译/解析失败当行为红。 |

负控至少覆盖：个人读取退回主机、动态请求丢失、host忽略client来源、绕过真实死亡/过早落地、owner错投、重复请求重抽、late snapshot回退、消费位不记、journal不写绝对阶段、预生成恢复缺调用、真换层不清来源。只改独占TEMP提取副本，保每项真实FAIL与infra分离。不要重复旧#1035、Gunsling已结束套件。

夹具与执行仍待独立工作者；没有 runner 入口或检查数可报告。Unity实例/动画/附件渲染、Steam/UDP真实时序和实机均未验；未用WINDOW。候选需独立完整编译及静核后才谈验收，不以本文设计当绿。
