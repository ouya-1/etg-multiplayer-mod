# NPC 交互审查

2026-11-15，起点 `56237532`（wire255/compat284）。用户要求通读项目，找出联机 NPC 交互的错误、不一致、低效和过时内容；确定项修复并交 Issue/PR。总目标仍在进行，不以本轮工具修正或少量回归代替整个审查。当前不做实机、部署或发行，未用 WINDOW。

## 覆盖与边界

| 范围 | 已读内容与当前结论 |
|---|---|
| 对话准入、选项、输入/HUD 锁 | 通读 NpcInteraction、NpcTalkAdmission、NpcResponses、NpcConversationLocks、CrestConversation；对照 TalkDoerLite、BeginConversation、EndConversation、DialogueBox 及对应测试。普通路径已有保护，未随意删除。脚本自动进入的 locked 对话还需具名 FSM 绑定。 |
| 交易与恢复 | 通读 NpcTradeLedger/Wire、NpcTradeAdmission/Network/Storage/Delivery、NpcHostJournal/Checkpoint；追读恢复、库存、楼层、生命周期和网络入口。独立核到主机倒地、奖励落地顺序、半配方重建和不变 Query 的问题，分项列于下表。 |
| 扣枪、配方、奖励来源与 giver | 通读 NpcGunActions/GunPayment/MuncherCycles/Contributions/RewardOrigin/Receipt/Delivery 及对应测试；对照 GunberMuncherController、WitchCauldronController、BasicInteractItemGiver、LootEngine、GunInventory。既有精确实例扣枪、复用周期及 ForceAsExtant 正常路径保留。 |
| 外围 NPC 服务 | 商店/Bello、Sell Creep、Winchester、挑战、前厅模式及任务 NPC 的入口、实际资产 FSM 审查仍在进行。老者 #470、Winchester 镜头 #500、BossRush 费用 #629 的已合入修复与原实机缺证保留。 |
| 验证工具 | 全源码 487 文件完成独立编译；这只证明编译，不表示逐文件行为审查或全部 NPC 可用。NPC 旧 runner 和替身覆盖存在过时内容，按具体消费者修正。 |

本工作树无 CodeGraph 索引；安装主仓已有索引只用于定位，结论逐处对照当前工作树。游戏父目录 AGENTS 不存在，保留本仓 PowerShell7/禁 profile 等现行规则。反编译源码仅只读，不进入提交。

## 确定发现与处理

| 发现 | 处理与证据边界 |
|---|---|
| #986 旧检查与现役代码冲突 | 无调用的 `Audit_NPC05_08.ps1` 已退役；原生 IL runner 改为显式候选和游戏路径、取消哈希。客户端格式断言由 11 校正为 #480 已合入的 12；Calls 对无 IL 的 extern 返回不含调用。独立编译、175/0 IL 检查和静态核验完成，首轮失败保留；这不是原生交互验收。 |
| #989 奖励死分支及重复工作 | RouteAuthorizedNpcReward 恒置 handled，旧 host Track/Publish 路径不可达。旧奖励夹具漏编该实现，仅验证了生产不会执行的分支。发布后仍每 0.5 秒重复比较、编码和分配登记对象；generation 快路已存在，不误报持续写盘。修复及真实授权路由回归进行中。 |
| #991 原生奖励落地丢失 | 维护循环先绑定原始奖励后，HandleAuthorizedNpcGrounded 截获落地，仅写 runtime.debris，漏写 native delivery.grounded；后续领取一直被挡。主机正常 DropGun 空中窗口足以触发；先落地顺序正常。与 #989 同一奖励链候选修复。 |
| #992 主机倒地阻断活客机 | 首次账本读取、写入和提交后复核依赖主机 CanUseLocalNpc，误把主机角色存活作为世界裁决条件。缓存 Query 等只读提前返回是例外。保留实际付款/领取者的存活条件，单独修主机账本可用性。 |
| 普通吞枪机第一枪后重启客机 | 已确认 Paid 账本恢复，但新机器的非序列化 m_first/m_second 与贡献绑定未恢复；第二把被当作新第一把吞掉，账本两笔 Paid 后不能再付款。需要同时恢复配方和贡献关系，尚无候选，不能只补槽位或重扣第一枪。 |
| 不变 Query 回包重复快照 | 回包仍复制账本、增加 generation 并完整捕获恢复快照；最终字节比较会免去不变文件写入，但捕获/编码成本仍在。待补合并状态变化判定和行为回归，不声称已有耗时测量。 |

后两项仍需完成实现和关联修复交付；本表不是关闭总目标的证据。未核完的外围服务、实际资源与缺证保留，既有 #10 总表不因子票合入关闭。

## 当前验证

- 独立完整编译：PowerShell7.6.5/NoProfile，487 源码、63 PNG、18 引用，编译退出 0、0 错误、102 警告；编译临时目录已清，唯一 DLL 保留供本轮 IL 检查，不部署。
- #986 首轮原生 IL：编译退出 0，测试进程 `-1073741819`，无最终 summary。已观察客户端格式断言失败，遍历无 IL 方法时异常；首轮不是通过。生成 EXE/Cecil 已清，仅保日志和结果。
- #986 修后：同一个产品 DLL，夹具编译/执行均退出 0，`NPC-NATIVE-IL checks=175 failures=0 nativeUnityExecution=false`；独立静态核验接受三文件限定改动。原奖励死路径的调用存在性检查还不能证明可达性，随 #989 改为真实授权路由检查。命令及边界见[验证记录](evidence-npc-audit-20261115/validation.md)。
- IL、普通 CLR 替身和完整编译分别记录；都不证明 Unity/Harmony 实机交互、真实付款、存档、Steam 或四人全流程。

仅保本轮当前候选、必要轻量日志和后续修复输入；不动正式插件/存档/资源、旧清理阻断或 local。后续更新此专题，不另建竞争进度表。
