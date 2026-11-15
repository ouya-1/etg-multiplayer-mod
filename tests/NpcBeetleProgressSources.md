# 甲虫商人清层概率候选

2026-11-15，refs #10。基线a4b3c941，隔离树etgm-npc-beetle-progress-20261115。当前仅补客机消费真实清层事实时遗漏的个人概率，另清掉每帧空NPC待处理集合的无用List分配；不把这两项当整个商店恢复。商店货位、偷窃、免费额度及HCP个人状态另在完整恢复候选处理。

## 原生依据与产品范围

`decompiled/Dungeonator/Dungeon.cs:1470`的FloorCleared在本人SHOP_HAS_MET_BEETLE时，按CASTLEGEON/GUNGEON/MINEGEON/CATACOMBGEON/FORGEGEON将AccumulatedBeetleMerchantChance设为0.2/0.4/0.6/0.8/1，非相应层不改。AccumulatedUsedBeetleMerchantChance及永久解锁不在此分支写。两个概率为GameStatsManager的fsProperty，正常原生存档有保存；客机清层事实只增统计而未执行此分支，故首次缺消费者，单保存旧概率不能补上。

当前`HandleEnemyKillProgress`在原eventId去重分支内，按收到的五种清层统计映射相同值；资格直接读取本端m_flags，避免生成窗口的主机读取覆盖。保原统计、Mastery、Gungame及ACK顺序；重复事件不覆盖之后已变化的个人概率，旧origin binding不消费。主机原生FloorCleared保留，不重跑整个原生方法，不调用Save，不改协议字段。它只完成首次个人概率产生；同层新进程及HCP个人快照的恢复由独立shop范围继续接入。

空分配由独立审者确认：Update→TickNpcTransactions在会话每帧调用TickNpcTradeActions，普通Dictionary.Values空集合new List没有业务回调或副作用。方法开头Count==0早返回仅省该次分配，外层网络、存储及维护仍运行；非空保快照遍历，因原循环会删除字典项并调用原生动作。不增加缓存/helper，未测帧率或分配量。

## 定向验证边界

`test_npc_beetle_progress.ps1`显式源码目录和可选SourceRevision，新建独占TEMP，复制完整当前EnemyKillProgress、Protocol、TransportPolicy、ReliableStream；复用既有EnemyKillProgressTests声明及提取真实CountMasteryTokenPickup依赖，但通过/main选择只执行NpcBeetleProgressTests，不启动旧176项总套。既有fixture只补实际m_flags与概率字段，原判据不改。

定向覆盖五层×本人已见/未见、原stat/ACK保留、Used概率/旗不改、重复事件不覆盖后续变化、十二种无关事实、旧origin拒收。真实收包/去重/ACK执行；统计对象、传输、资格及存档均为明确替身。原生FloorCleared映射只读源码比对，未执行Unity或真实磁盘，不声称概率影响生成/抽中已验。旧源同fixture应编译成功并在具名个人概率判据报失败；编译/异常为ERROR，不计行为红。

执行者分别运行默认新源及`-SourceRevision a4b3c941`，其余必需GameDirectory一致；不重跑旧NPC或敌人progress套件。实现者未执行测试/完整编译。最终版本、独立静核、完整构建、Issue和PR待收口；无实机、部署或发行，未用WINDOW。
