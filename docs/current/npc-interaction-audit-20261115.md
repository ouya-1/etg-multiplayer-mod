# NPC 交互审查

2026-11-15，起点 `56237532`（wire255/compat284）。用户要求通读项目，找出联机 NPC 交互的错误、不一致、低效和过时内容；确定项修复并交 Issue/PR。总目标仍在进行，不以本轮工具修正或少量回归代替整个审查。当前不做实机、部署或发行，未用 WINDOW。

## 覆盖与边界

| 范围 | 已读内容与当前结论 |
|---|---|
| 对话准入、选项、输入/HUD 锁 | 通读 NpcInteraction、NpcTalkAdmission、NpcResponses、NpcConversationLocks、CrestConversation；对照 TalkDoerLite、BeginConversation、EndConversation、DialogueBox 及对应测试。普通路径已有保护，未随意删除。实际铁匠 FSM 已绑定脚本自动 locked 缺陷，另 #994 修复。 |
| 交易与恢复 | 通读 NpcTradeLedger/Wire、NpcTradeAdmission/Network/Storage/Delivery、NpcHostJournal/Checkpoint；追读恢复、库存、楼层、生命周期和网络入口。独立核到主机倒地、奖励落地顺序、半配方重建和不变 Query 的问题，分项列于下表。 |
| 扣枪、配方、奖励来源与 giver | 通读 NpcGunActions/GunPayment/MuncherCycles/Contributions/RewardOrigin/Receipt/Delivery 及对应测试；对照 GunberMuncherController、WitchCauldronController、BasicInteractItemGiver、LootEngine、GunInventory。既有精确实例扣枪、复用周期及 ForceAsExtant 正常路径保留。 |
| 外围 NPC 服务 | 已追读商店/Bello、Sell Creep、Winchester、挑战及前厅模式、铁匠/Frifle/Ox/Ledge/OldMan/Tinker；直接读取具名资产 FSM。全部商人变体、Winchester 房型与表现、Tinker 各层失败分支、Ox additionalItems 恢复、Ledge 后续生成仍未核完。老者 #470、镜头 #500、BossRush #629 已合入修复及原实机缺证保留。 |
| 验证工具 | 全源码 487 文件完成独立编译；这只证明编译，不表示逐文件行为审查或全部 NPC 可用。NPC 旧 runner 和替身覆盖存在过时内容，按具体消费者修正。 |

本工作树无 CodeGraph 索引；安装主仓已有索引只用于定位，结论逐处对照当前工作树。游戏父目录 AGENTS 不存在，保留本仓 PowerShell7/禁 profile 等现行规则。反编译源码仅只读，不进入提交。

## 确定发现与处理

| 发现 | 处理与证据边界 |
|---|---|
| #986 旧检查与现役代码冲突 | 已经 PR993 合入并关闭，3/3；无调用的 `Audit_NPC05_08.ps1` 退役。IL runner 显式指定候选、取消哈希；客户端格式改12，Calls正确处理extern无Body。独立完整编译、175/0及静核完成，首轮失败保留；不是原生交互验收。 |
| #989 奖励死分支及重复工作 | RouteAuthorizedNpcReward 恒置 handled，旧 host Track/Publish 路径不可达。旧奖励夹具漏编该实现，仅验证了生产不会执行的分支。发布后仍每 0.5 秒重复比较、编码和分配登记对象；generation 快路已存在，不误报持续写盘。修复及真实授权路由回归进行中。 |
| #991 原生奖励落地丢失 | 维护循环先绑定原始奖励后，HandleAuthorizedNpcGrounded 截获落地，仅写 runtime.debris，漏写 native delivery.grounded；后续领取一直被挡。主机正常 DropGun 空中窗口足以触发；先落地顺序正常。与 #989 同一奖励链候选修复。 |
| #992 主机倒地阻断活客机 | 首次账本读取、写入和提交后复核依赖主机 CanUseLocalNpc，误把主机角色存活作为世界裁决条件。缓存 Query 等只读提前返回是例外。保留实际付款/领取者的存活条件，单独修主机账本可用性。 |
| #994 铁匠脚本自动锁定对话被拒 | `base_forge` 的 `NPC_Blacksmith/Blacksmith` FSM `-3872438279788387988`：首次 armPickedUp 且未见40500时进入54 Explain；交坏电视71 Wait 3同状态 End→Begin→Wait。两处 Begin 为 Normal/Default，无预先 TalkingPlayer；当前前缀拒绝原生自动关联。不是 Passive 招呼的缺陷，修复保留原租约。 |
| 普通吞枪机第一枪后重启客机 | 已确认 Paid 账本恢复，但新机器的非序列化 m_first/m_second 与贡献绑定未恢复；第二把被当作新第一把吞掉，账本两笔 Paid 后不能再付款。需要同时恢复配方和贡献关系，尚无候选，不能只补槽位或重扣第一枪。 |
| 不变 Query 回包重复快照 | 回包仍复制账本、增加 generation 并完整捕获恢复快照；最终字节比较会免去不变文件写入，但捕获/编码成本仍在。待补合并状态变化判定和行为回归，不声称已有耗时测量。 |

后两项仍需完成实现和关联修复交付；本表不是关闭总目标的证据。未核完的外围服务、实际资源与缺证保留，既有 #10 总表不因子票合入关闭。

## 外围候选，继续独立反驳

以下已有具名源码/资产线索，尚未提交修复，不能当作已验失败或已完成项。确定最小完整修法后关联 Issue/PR，不先开无修复的空票。

| 候选 | 实际入口与需核闭环 |
|---|---|
| 客机个人服务生成箱没有主机实体 | `SynergraceGiveSelectedPickup.OnEnter` 与 `ArtfulDodgerRoomController.HandleReward` 本地 Chest.Spawn；通用开箱请求寻找主机现存箱，神龛来源只认 authoringShrineChest。需要核个人箱、箱内掉落和领取全过程，不能只放行 Open。资产：shared_auto_001 Synergrace FSM6797059063603321228、Dodger FSM-6925718138578747228。 |
| 主机个人地面奖励被全队重掷 | 铁匠 FSM 状态25/56/78 SpawnPickup303、OffsetFromTalkDoer，303品质5；地面扫描可能收编为普通世界奖励。独立复核来源、分类、分发链；只禁止303重掷仍可能错误复制个人物。 |
| Bello 未变化快照覆盖本地偷窃失败 | HitCount>0持续快照、客机暂停本地PreTeleportAway再应用主机Default，可能覆盖个人偷窃后果且残留本地emptyFutureShops。核本地状态优先与共享推进，不能改成货架/钱包全共享。 |
| Bello 表现包写个人解锁 | ApplyBelloReaction在Gone+零价货位写FlagToSetOnSteal，需核接收者是否具备实际个人结算资格及既定内容裁定，不能把零价表现当永久解锁授权。 |
| Daisuke 客机付费模式被主机覆盖 | 实际Foyer FSM8789146499215399806先TakeConsumable后SetChallenge/MegaChallenge；主机ChallengeRooms下发、客机采用主机模式。核前厅连接/费用时序，若确证须在付款前解决，不能扣费后拒模式。 |
| 客机卖出缺PitDweller原生回应 | 原生SellCell完成发送playerSoldSomething；shared_auto_002 FSM-2918128703257155121的On Sold为Passive/Unlocked对白。现役SellPresentation/Delivery回放缩小、移除和开坑是否承接对白仍须独核，不重跑出售/金币。 |

旧 `solutionSpace/NPC-10-mode-services-trace.md` 的“无模式支持”不能代当前结论；已有ChallengeRooms和BossRush入口不重复实现。NPC专测其它旧runner仍有取消的哈希和过时格式依赖，使用前须逐个迁移，不盲跑整套。

## 当前验证

- 独立完整编译：PowerShell7.6.5/NoProfile，487 源码、63 PNG、18 引用，编译退出 0、0 错误、102 警告；编译临时目录已清，唯一 DLL 保留供本轮 IL 检查，不部署。
- #986 首轮原生 IL：编译退出 0，测试进程 `-1073741819`，无最终 summary。已观察客户端格式断言失败，遍历无 IL 方法时异常；首轮不是通过。生成 EXE/Cecil 已清，仅保日志和结果。
- #986 修后：同一个产品 DLL，夹具编译/执行均退出 0，`NPC-NATIVE-IL checks=175 failures=0 nativeUnityExecution=false`；独立静态核验接受三文件限定改动。原奖励死路径的调用存在性检查还不能证明可达性，随 #989 改为真实授权路由检查。命令及边界见[验证记录](evidence-npc-audit-20261115/validation.md)。
- IL、普通 CLR 替身和完整编译分别记录；都不证明 Unity/Harmony 实机交互、真实付款、存档、Steam 或四人全流程。

本轮原工作目录后来由另一会话切至武器分支，NPC集成转入独立 `etgm-npc-integration-20261115`，main已快进PR993；不触碰对方改动。仅保当前候选、必要轻量日志和后续修复输入；不动正式插件/存档/资源或local。资产读取临时venv `etgm-npc-peripheral-assets-20261115-a` 的清理被自动审批拒绝，仅返回blocked by policy，保留且不重试绕过。后续更新此专题，不另建竞争进度表。
