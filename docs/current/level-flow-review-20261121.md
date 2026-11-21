# 多人关卡流程复审

2026-11-21，审查起点 `ecca6475`（compat332/wire255）。本轮按普通/隐藏入口、终局生产者、页面交接、恢复与出口分开追踪。原主树的未提交测试和 CodeGraph 配置保持原样，产品在独立工作树修改；游戏父目录及祖先未找到 AGENTS.md，使用 PowerShell 7 禁 profile 和现行仓库规则。CodeGraph 先查调用关系，陈旧位置以当前源码及 `decompiled` 为准，不修改索引。

已读取实时39张开放 Issue、开放 PR（0）、3个里程碑、最新提交及相关票正文/评论。列表不足一页；#12评论21条已逐条读完，但分页接口后续页返回重复内容，未把重复当新评论。既有 #1009/#1134/#1270/#1341 的失败与未验项保留。源码审查不是 Unity、Steam、双端或全流程验收；未用 WINDOW，N/T 不适用。

## 已审路线与边界

| 范围 | 已追踪的当前链 | 剩余边界 |
|---|---|---|
| 主线/隐藏层 | 普通电梯、Oubliette、Abbey献纹章、鼠表面井与地下咬痕锁、迷宫/拳击/奖励门及双出口、R&G卖货坑与直升机、Bullet Hell抓取 | 客机特殊坑伤害及鼠特殊锁确认有缺口；真实主客合法进入、门与换层时序未验 |
| 模式与附加入层 | Shortcut、BossRush/Super专用flow、故障箱、原型传送、教程、Cryo、Continue、Clone | 网络教程入口政策、Rush内原型传送可获得性、Turbo/Blessed全套状态与恢复未核完 |
| 真终点 | Ark直接胜利/角色Past/Hell选路；Pilot、Convict、Marine、Guide、Robot、Bullet、Coop；Lich三阶段/双Lich；Paradox接力；BossRush/Super | 通用Outcome漏覆盖BossRush、Guide/Convict；后两者本地剧情可先于主机开书。Coop旗标归属需进一步核既有裁定，不据原Outro缺席擅自授旗 |
| 结算与退出 | Begin/ready/六秒截止/Freeze/补正/ACK/页面归属；原生胜利书/死亡多人页；QuickRestart/返回菜单/团队回厅 | #1357修页面交接；#1358修结果页早拦截及无效模式收费；通用终点时机仍待后续修复 |
| 恢复与全灭 | 大厅恢复选角、同层/跨层journal、主机checkpoint、Clone、枪魂、猪/圣骑士垃圾骑士、接力新局 | 原枪魂0/4、1134的1/3、五FAIL等不改；离线跨接力、中途协程断点、真实四端和正常难度全流程仍未验 |

## #1357：客机权威胜利页交接

确定链：`OpenClientPastVictoryPage` 直接开书，而原版 `AmmonomiconController.OpenAmmonomicon` 在普通书已开/打开中时不进入结果页，也不暂停。Mod却登记原生结果归属，隐藏自绘结算；随后 `ClearPastScene` 归还唯一客机演出锁并恢复旧 `PreventPausing`。若Outcome先到且此前未清普通书/暂停，可漏结果页；若无其它输入锁，开书阶段可恢复移动或被个人菜单抢占。不是声称每次ESC永久覆盖。

修复只在已有客机helper早退之后增加两次已有调用：先 `ClearPastScene()`，再 `GameManager.Instance.PauseRaw(true)`，然后原授权开书。清演出必须在暂停之前，否则旧保存值会覆盖原生禁退；PauseRaw复用当前PersonalBook关普通书和退出个人菜单，不再另造清理/重试/输入锁框架。主机原生终点、死亡多人页、决斗自绘页及消息结构不变。

独立静核已反驳生产顺序保证，确认两行顺序合理。独立执行相邻Outcome36/0、结算296/0、完整549源0错100警告；真实原生开书/暂停/PersonalBook与Harmony交接套件1703/0，覆盖10个普通书阶段及new/pending/finalized、重复/无书边界。真旧源码反例、去清理/去暂停/交换顺序及两项旧书负控均编译0后命中指定业务FAIL；Warp/settled-world/跳过原生开页负控另保。当前仅源码/离线，完整构建不代运行；实机项不执行。

新套件的`ClearPastScene`只模拟归还输入锁/旧禁退值及状态复位，不执行真实视觉/相机清理；表状态是预置，网络收包/Unity画面/ESC移动未执行。无书null由端点注入，不能称原生ForceInstance返回null。源码方法、原生开书/关闭/PauseRaw及Harmony执行与这些替身边界分开记。轻量结果与独立报告在[证据目录](evidence-level-flow-20261121/1357-book-all-r1.json)。

## #1358：终局重开与无效收费

原生结果页客机QuickRestart先关书、淡出、隐藏UI，到DelayedQuickRestart才被拒绝；暂停菜单早门不覆盖该同名方法。主机在两处选择保留模式会先扣霸主币，随后协调回厅无参数QuickRestart丢弃options。修复在副作用前分主客，两处菜单协程复用零费用选项，仍保主机普通确认/取消、单机和协调接力；按钮显示真实回厅动作。独立实际程序集目标/产品与夹具静核无阻断；键鼠主机按下态仍短暂原生“快速重开”文案，不是错误收费或晚权限回归。

独立重开209/0，8负控均编译0/业务1，FAIL数依次26/3/1/5/11/9/5/84且命中指定断言；相邻个人菜单636/0、readiness仍UNVERIFIABLE。组合550源0错100警告。费用回调用真实提取原生闭包但账存储是桩；QuickRestart主体、网络、UI/调度/标签初始化及存档均替身，非实机。结果在[证据目录](evidence-level-flow-20261121/1358-restart-r1.json)，原失败保留。

## 待修，不提前建无实现票

- 特殊坑：当前客机过滤目的地后走普通PitRespawn伤害，合法入口可能扣半心/护甲/纹章。需保特殊坑无伤属性和主机选层权，普通危险坑仍正常伤害，不造保存退出哨兵。
- 鼠锁：RESOURCEFUL_RAT/RAT_REWARD被请求/状态/周期快照排除；本地消耗咬痕钥匙或鼠奖励钥匙不打开主机物理入口。需复用持有者真实消费与共享锁状态，不能改用普通KeyBullets付费。
- 真终局：通用主机true/true需要发布不依赖视觉active的唯一Outcome；Guide/Convict须保本地完整剧情且等主机真终点，不因简单挡开书丢结尾。BossRush、中间阶段、接力另设反例，不能在Boss死亡/写旗或TimeTube入口提前结算。
- 路线文档有故障箱推进、鼠上游入口、拳击钥匙类型、揭土数值、迷宫失败时刻五处误述，待按原版源码纠正；不是新玩法验收。

## 清理与交付

本轮1357/1358执行目录只保轻量result/log，生成源、EXE/DLL经自有入口或执行者核依赖/重解析点后清理；未触碰正式插件、游戏资源、存档配置、`.codegraph` 或历史BLOCKED。活跃工作树及其历史tracked local输入保持，不绕现役local清理入口。产品与测试已明确路径提交，PR收口中；未部署/发行，不将审查矩阵或闭票数量作为目标完成率。
