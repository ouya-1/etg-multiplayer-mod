# 本人商店恢复候选来源与整合边界

refs #10。基线 `3333de2a`，隔离树 `etgm-npc-shop-recovery-20261115`，分支 `fix/npc-shop-recovery-20261115`。

本轮为产品源码及设计冻结输入；未编译、未运行专测/负控/实机，未push或改票面。没有新增shop专测fixture或runner；本文件是来源设计和待验清单，不能当测试结果。下列验收项均待独立执行，不把源码核对算通过。没有使用WINDOW。

503中断后的已有编辑已保留并明确路径提交为`27a1528b`。随后正常merge指定main `57676130`，提交`c38cb5a4`；唯一冲突在ResetLocalSessionState，保main删除重复ResetCoopSession及shop新增ResetNpcShopRecovery。teleporter的Capture/Commit接线完整保留，未手搬未入main的Gunsling候选。Beetle首次consumer和空action优化随main进入，未重复实现。fetch时origin/main已前进至`5b3091eb`，本轮按明确指定目标合并，未纳入后续提交。

## 范围

地牢本人 `BaseShopController`：NONE、GOOP、BLANK、KEY、CURSE、TRUCK、BLACKSMITH、RESRAT_SHORTCUT。普通购买/偷窃直接给本人原物、支付本人钱包，不全队同步货架。原生 `PersistsOnPurchase` 保持可重复购买。

FOYER_META 和独立 MetaShopController 的大厅蓝图货架继续由原生存档和解锁层级生成，现役client journal不恢复Foyer。本轮只保存与地牢/续局有关的本人Beetle概率和必要资格，不将大厅重建补货改成地牢货位恢复。

Beetle首次清层概率消费者和空 `npcTradeActions` 早return已由主线PR1082完成；本树不改这两个消费者。

## 已核原生链

反编译根为安装游戏 `multiplayer_mod/decompiled`；以下都是源码/资源只读证据。

| 来源 | 实际行为及实现约束 |
| --- | --- |
| `ShopItemController.cs:471,668` | Interact/ForceSteal先给物、扣款，再PurchaseItem；偷窃概率、诅咒、IsThief等发生在后续。周期journal一次捕获结束后的完整inventory/钱包/shop值，不在PurchaseItem内提前落盘混合时点。 |
| `LootEngine.cs:413`、`PlayerController.cs:5314` | GivePrefabToPlayer直接Pickup/GetEquippedWith；满active栏掉旧持有物，不走Lost奖励溢出。 |
| `BaseShopController.cs:471` | 非persistent货位注销并Destroy，controller列表保留原索引。RESRAT的PurchaseItem即使actualPurchase=false也增加计数，并可递归ForceOutOfStock。恢复不得调用这些交易入口。 |
| `BaseShopController.cs:578,591` | 非Bello偷成功后概率0.1；被抓写caught、RefuseService及锁货；离房后Gone。主Bello概率/次数是静态，非Bello为实例。 |
| `BaseShopController.cs:219,661,822` | Start给主Bello概率+0.25；首次入房可重选第一组钥匙。恢复保存entered、第一组数量及实际货位，已恢复的延期Start不再加一次概率/重跑Gone。 |
| `ShopItemController.cs:62,504` | Rat key售价读AMOUNT_PAID_FOR_RAT_KEY总额；不够全款也会把本人现有金币投入分期。只保存装备/币不够。 |
| `BaseShopController.cs:1217` | 原MidGameStaticShopData仅主Bello概率/次数、空店和Junkan。context.shop为host值，不能当client本人值。 |
| `GameStatsManager.cs:589` | GetPlayerStatValue = 当前session + 各角色永久统计，不包括savedSessionStats。本候选从真实字段取总额，绕过生成窗口GetStat覆读；恢复只令当前session分量=快照总额−现永久分量，避免重播RegisterStatChange/成就/Save和重复加款。 |
| `BaseShopController.cs:862`、`ShopSubsidiaryZone.cs:79` | 主货架、第二组、副货架可能有空槽；按物理anchor保存，另外保原controller顺序，不用pickupId或压缩index定位物理货位。副组抽空会停用GameObject/刚体，恢复保有货位时恢复该组原可见/碰撞配置。 |
| `ShopItemController.cs:129,259` | InitializeInternal会写differentiator，祝福枪模式还会ForceOutOfStock并可能消耗鼠商quota/发事件；已确认journal商店的原生DoSetup及后续重建作用域抑制这两个初始化副作用，正常新生成不变。DoSetup finalizer恢复作用域。 |
| `BaseShopController.cs:680` | BeginState包含翻倍价格、锁货、事件、传送、Gone永久旗等副作用。journal直接还原已保存字段/物理和显示状态，不重新进入BeginState/NotifyStealFailed。 |
| `UltraFortunesFavor.cs:63,170` | Bello Gone销毁组件，OnDestroy不移除其两个PixelCollider。HCP留层仅当入层快照有护盾才移除保留的原碰撞体引用并用原配置恢复组件；原生Start完成后更新新引用，支持再次回滚。入层本就Gone不复活护盾。 |
| `tk2dSpriteAnimator.cs:609,769`、`AIAnimator.cs:1198` | Play默认处理起始帧事件，SetFrame(int)也默认处理事件。装配限定本人keeper的Play skipEvents=true，恢复clipTime/Playing及SetFrame(frame,false)，避免重放已过动画帧事件。Bello hide/button的AIAnimator动作也处于该作用域。 |
| `TalkDoerLite.cs:187,255,508` | IsInteractable和ForceNonInteractable分别生效；对话结束会暂设不可交互并启动m_setInteractableTimer。快照同时保存真实计时与标记，取消旧对话后还原，避免永久锁死或由旧计时重新解锁。 |
| `RoomHandler.cs:580,633` | 出生入口在生成完成后初始100帧保持各房激活，之后远房停用层级。恢复枚举当前scene含inactive的shop；原恢复tick等待保存过的shop完成Start后才启动事务及warp，避免warp停用远房终止未完成协程。不强激活全部房间，也不在提交后另装货架。 |
| `RewardManager.cs:728` | 后续选货读ExtantShopTrackableGuids。重建时仅撤换本shop原货单贡献并登记保存货物，同时恢复第一组、第二组及副货架m_shopItems，不保留本次重生成货单。 |

只读UnityPy 1.25.4：`shared_auto_001`五种非Bello商店的Main FSM均以Idle开始，Caught Stealing动作先SetMode为`modeCaughtStealing`，再说话；不应重放caughtStealing。RESRAT的Main有`currentMode`及`talkedThisTime`。本候选一次装回具名变量，等真实FSM Started/激活后设置Idle；绑定applied后不在每次房间re-enable重置后续状态。

Beetle资源为 `shared_auto_001` 的 `NPC_Beetle_Merchant_Foyer`，BaseShop type6、IsBeetleMerchant=true、forced tiers=true、两货位；不是地牢当层商店。原生 `Dungeon.FloorCleared` 按本端真实SHOP_HAS_MET_BEETLE将五主层概率写成.2/.4/.6/.8/1；`StartupFoyerChecks`读取两概率与SHOP_BEETLE_ACTIVE，售罄会清active及两概率。永久蓝图旗不跟随主机context复制。

## 接口与数据

专用实现 `src/EtgMultiplayerNpcShopRecovery.cs`。

- `CaptureNpcShopPersonal(PlayerController)` / `RestoreNpcShopPersonal(PlayerController, NpcShopPersonal)`：Bello stealChance/stolen/empty、本人IsThief、Rat key已付总额/选货seed、AccumulatedBeetleMerchantChance/AccumulatedUsedBeetleMerchantChance、真实m_flags的SHOP_HAS_MET_BEETLE/SHOP_BEETLE_ACTIVE。永久已见资格只补已有true；活动旗按快照true/false还原。没有抹除较新永久解锁，没有GameStatsManager.Save。
- `CaptureNpcShopRecovery(PlayerController)` / `RestoreNpcShopRecovery(ClientJournalRestore)`：个人块加本层shops及对应入层初始货位块。每shop保存类型/位置、购买数、偷窃概率次数/被抓、state/计时、first entry、锁货/keeper启用状态、禁交互及恢复计时、具名FSM mode、动画位置/Playing；每slot保存anchor位置、原index、实际pickup、币种、价格/override、acquired/售罄牌及原显示参数。初始货位随journal保存，用于“先journal新进程恢复、后HCP留层回滚”的连续路径，避免回到新进程随机重生的货架。
- `Write/ReadNpcShopPersonal`供每人CheckpointPlayer；`Write/ReadNpcShopRecovery`供ClientRecoveryJournal。缺块为null未知，不清空货位或推断从未购买。
- 运行期缓存当层实际货位、已销毁货位的状态和HCP留层所需的keeper配置；原生对象/组件引用不入盘。随Dungeon切换/显式session reset退役，没有新增交易或领取ledger。

同层journal在生成时仅识别pendingClientJournal里的旧shop，阻止其Start重复加概率/重跑Gone，不在预加载安装货架；clientHostResumeRequired时不采用较新的journal。`TickClientRecovery`的worldReady增加`NpcShopRecoveryReady`，等本次保存过的商店原生Start完成再进入既有事务。原RestoreClientJournalTransaction先装本人静态值，在warp前装货位，避免warp触发首次入房重选或停用尚在初始化的远房。新建root/售罄牌加入原restore.created，异常仍由原事务写failed并清理；取消时注销可交互、清待恢复状态。没有提交后的第二套安装事务或新恢复账本。

跨层预加载只还原个人块，不把旧层货架/免费次数装到新层；新层原生Start照常发生一次。HCP由每人CaptureCheckpointPlayer采个人块，主/客事务均先应用context，再用对应participant快照覆盖个人静态；不读较新的client journal。留在目的层的客机恢复本层初始货架和keeper，补与一次原生Start相同的Bello +.25，清对应Bello旧反应缓存，避免回滚后再次套入旧Hostile/Gone。FOYER/新局捕获清Bello当局次数/概率/IsThief，不清永久Rat/Beetle数据。

## 实际冻结路径

- 新产品：`src/EtgMultiplayerNpcShopRecovery.cs`。
- 既有接线：`src/EtgMultiplayerNpcInteraction.cs`、`src/EtgMultiplayerRecoveryJournal.cs`、`src/EtgMultiplayerRecoveryCommit.cs`、`src/EtgMultiplayerReconnect.cs`、`src/EtgMultiplayerHostCheckpointState.cs`、`src/EtgMultiplayerHostContinuation.cs`、`src/EtgMultiplayerMod.cs`。
- 唯一新增测试目录文件：本来源设计文档。未创建`NpcShopRecoveryTests.cs`/runner；九份既有fixture补无shop依赖，见下节。未生成DLL/测试目录。当前是供独立完整编译/源码审查的提交，不能宣称编译通过、专测冻结或可部署。

## 主线schema协调（未完成，不能部署）

本树合并后保持 `ClientJournalFormat=13`、`HostCheckpointFormat=14`、`compat301/0.301.0`，没有自行增号。当前新增尾部只是整合草位：CJ在jail后追加shop；CheckpointPlayer在npcTransactions后追加personal。主线须与Gunsling14、Ox后续一起分配最终顺序/格式/compat，然后才生成可部署候选。

旧CJ12无jail/shop，旧CJ13无shop，均保null未知；旧HCP个人无shop也保null，保原有行为，不能猜成全新概率。格式放行只在主线已有UnpackRecoveryFile入口完成，不自建schema框架。原kind和完整性逻辑保持。

## 共享fixture依赖提示

依用户授权，以下现役提取入口的既有fixture已最小接线；无shop场景使用null/缺块替身，非空shop输入明确不支持，不代shop真实实现或codec验收。没有运行这些入口，也没有改历史fixture或hash脚本。

- `test_npc_jail_key.ps1`、`test_npc_ox_recovery.ps1`：CaptureClientJournal/RestoreClientJournalTransaction/CleanupClientRecoveryStage新增shop捕获、安装和取消方法。
- `test_recovery_journal_income.ps1`、`test_recovery_floor_receipt.ps1`、`verify_recovery_journal_spans.ps1`及依赖它的completion/handshake入口：真实journal类型/codec和预加载增加shop成员/方法。
- 上述income/floor入口的TickClientRecovery新增`NpcShopRecoveryReady`明确true替身；HostContinuation选项还需本人覆盖/留层恢复空实现。
- `test_recovery_save_slot.ps1`、`test_npc_gun_payment.ps1`：CheckpointPlayer类型/codec及CaptureCheckpointPlayer增加personal块。
- `test_ark_route.ps1`：PrepareRecoveryForFloorLoad增加个人块消费。通用ApplyCheckpointNativeContext保持原接口，NpcRainbowMode/Shortcut直接调用它的语义不改；真实HCP事务外围增加本人覆盖。
- 需要实际完整编译确认所有声明/提取消费者；本次没有运行或宣称通过。

实际修改九份：`NpcJailKeyTests.cs`、`NpcOxRecoveryTests.cs`、`RecoveryJournalIncomeTests.cs`、`RecoveryCommitFixture.cs`、`RecoveryInventoryFailureTests.cs`、`RecoverySaveSlotTests.cs`、`NpcGunPaymentTests.cs`、`ArkRouteTests.cs`、`TeleporterEyeTests.cs`。HostContinuation所用CheckpointPlayer声明实际在RecoveryInventoryFailureTests，未改RecoveryHostContinuationTests。SaveSlot的capture提供仅供既有newRun字段赋值的空个人对象，writer显式编码缺块，不验shop个人值；ResetLocalSessionState新增reset空入口。gun-payment同时提取CJ与CheckpointPlayer，两个codec尾部都只接受缺块。TeleporterEye保真实位置链，仅新增shop capture=null/restore空边界。

main的teleporter新增Capture/Commit引用也影响上述旧夹具：income/save-slot/jail补明确无teleporter位置的tick/字段，Ox补对应事务字段；这些不是teleporter行为测试。jail schema截断反例改为同时去掉空shop尾字节及jail末字节，仍检验截断jail拒绝，未改变旧12历史writer或合法nested codec。

冻结检查只做Git差异、现役gitea_sync安全检查和C#5语法解析（partial及九fixture共十文件，零语法错误）；没有语义绑定/编译或行为证据。全合并diff-check命中main已存在证据JSON的CRLF，保历史文件不改；候选相对main的diff-check通过。专用partial为937行/38方法，RestoreNpcShopState为180行；其货位重建、keeper状态/FSM及Bello动画处理是独立复杂度审查重点。本轮未为缩行另建通用框架，也未扩展产品范围。

## 待独立验收

1. 真ShopItem Interact成功购买及普通/ForceSteal后，完整journal roundtrip，新player重建同层：物品/钱包/诅咒保留，已买物理货位不再卖；同类重复pickup不同货位、persistent物、空第二组/副组均区分。禁止将给新物/旧active掉落替成Lost成功。
2. 非Bello偷一次0.1、失败拒售、离房Gone恢复；捕获后mode继续自然更新，inactive启用只装一次，不重播对话、支付、概率变化或旗。对话结束短暂不可交互计时与ForceNonInteractable须分别验证；动画已有帧事件不重放，后续正常帧继续。
3. RESRAT第四层已领1/2、第五层额度、达到额度递归售罄恢复；不通过ForceOutOfStock造绿。Rat key部分支付扣款与真实总额一致，已有永久分量/正常退出已写入分量后仍不双算。
4. HCP host/client概率不同；checkpoint之后journal较新；新进程真实加载和仍站本层两路径都按各自checkpoint回到入层状态。检查Bello曾Gone及入层已Gone两种碰撞体、行为/显示恢复、连续两次回滚和旧反应帧退役，不把本轮内存原生Start缓存伪造成磁盘历史证据。保存过的商店Start须完整结束后才启动恢复事务及warp，异常不能放行。
5. 两个Beetle概率、本人已见/active false保存，新进程及HCP按本人值；主线首次消费者另验，不能仅恢复旧0值就宣称首次产生进度已解决。
6. 真实CJ最终新格式/旧12/13合法payload，真实嵌套NpcTradeCodec；HCP真实个人codec、其它kind拒绝规则。格式协调完成前不跑旧hash入口。
7. 分别关闭实际capture、restore、HCP本人覆盖、Rat统计修正作接口负控。若无历史旧源码结果，明确称接口负控，不称真实修前源码红。

Bello物理index错位没有已证真实生成反例，不在本轮新增缺陷结论；Gone原生解锁Payday结论不撤回。瞬态魅惑/隐身来源自身生命周期、全量永久商店成就统计及大厅完整存档事务不由本候选冒充完成。
