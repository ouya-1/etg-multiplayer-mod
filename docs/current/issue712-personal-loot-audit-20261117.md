# #712 个人奖励候选与相邻链审查

基线 `c79c9c9d`，wire255 / compat315；正式安装271，发行315不因本次源码修改改变。主检出在旧整合分支且含未提交文件，全部保留；本次隔离工作树 `etgm-712-tests-20261116-codex`。父游戏目录 AGENTS.md 当前缺失；已按根规则使用 PowerShell 7/-NoProfile、优先查询既有 CodeGraph，随后以最新源码逐段核对。CodeGraph 的无调用结果不能替代实际 partial/钩子调用链。

当前任务是通读项目中与 #712 有关的破坏、不一致、低效及退役内容，不能把一处候选修复当整项审查完成。已完整分页读取55张开放Issue、0开放PR、3里程碑、452条全状态PR和455个远端分支，核#712及#529/#534/#673/#975/#1059正文和全部唯一评论。两条本地712命名分支仍停在基线，无可合入修复。

## 候选资格

`RollRewardPickupId` 原来遍历全数据库。303是S被动、305是B被动，两者无物品前置，因此能混入客机普通奖励。候选改为同类型对应的主机 `RewardManager.GunsLootTable / ItemsLootTable.GetCompiledRawItems()`，继续检查类型、id、档位、Spice排除和物品前置，并检查条目正权重及额外前置。档位判断提前，其他档位不再调用物品前置。

这是普通奖励的资格表，不是每个原箱的专用/强制内容表；保留Mod既定uniform候选抽取，不引入原生完整权重、synergy、Magnificence或库存去重算法。`GenericLootTable` 负责 included table 与 tablePrerequisites；条目额外前置与物品前置分立。已有slot0/kind4/Spice/Master Round、25/60/15档位、token/slot缓存、优先未重复、空池回原件不改。世界与基座共用该资格，NPC个人服务来源已由#1059分流，不能继续称“所有NPC奖励都走重掷”。

Feynman/Jason独立只读安装资源：Python3.13.5，UnityPy1.25.4来自`%TEMP%/unitypy_site13`，三包`brave_resources_001/shared_auto_001/shared_auto_002`；读取`assets/data/aaa_reward_manager.asset`和`assets/resourcesbundle/pickupobjectdatabase.asset`，未写游戏资源。普通枪249条、物品263条均无303/305、included子表、非正权重、条目/表额外前置和重复ID。两表位于`CAB-c08bb01b886a371577487435434d15c0`，pathId分别`-3119490351517448801`、`5090939938936364485`；pre_switch管理器同引用。枪31权重约0.1、其余1，物品表全部1，说明本Mod uniform并非原生完整加权。全库824槽，688解析、136空槽、0解析错误；最初单包尝试因351外部CAB引用失败，后三包成功，旧失败不当成功。资产结果直接stdout，没有假称存在JSON产物。303/S与305/B均BASE、空物品前置、普通表外，支持本次资格修复。

## 验证与边界

实现、测试编写、命令执行及独立源码核验分开。Popper仅编写夹具，主执行者运行真实方法投影和Rainbow；Locke执行完整编译。产品仅WorldLoot一处，测试维护原有对象图、Spice Harmony方法与原断言。

Jason最终独立只读核产品diff、资格runner/fixture、Rainbow/build/Spice结果，按原S1/S2限定CONFIRMED，无阻断性假阳性。先前提出“必须原箱专表/必须原生加权”的要求已由原审者撤回，不扩原票判据；不是把原生差异隐藏为一致。产品15增2删；测试24case保完整名单，旧9具名失败且无异常才接受负控。

| 检查 | 实际结果 |
|---|---|
| 候选资格真实方法投影 | 24 case/0失败/0异常；303从A/S、305从B均不入池；三类/档位/前置/缓存与精确复制成立 |
| 固定原基线同夹具 | 24 case/9指定失败/0异常；303两条、305、三种表路由、零/负权重、额外前置。不能把负控当通过的产品 |
| 档位分布，每组12,000 | 普通B源3008降/7181同/1811升；COMMON为0/10189/1811，S为3008/8992/0；候选/旧相同。离线System.Random观测，不是实机概率 |
| Rainbow与个人创建失败回归 | 317/0，其中个人份额77/0；保创建失败补发、缓存、迟到登记、基座与Rainbow选择 |
| 完整产品编译 | 526源码/63PNG/18引用，0错103警告，compiler退出0；私有输出已清，未部署 |
| Spice首轮 | Cecil错误地从Roslyn目录加载，未编译/未执行；最小result保留，旧owner清理保护BLOCKED不重试 |
| Spice后续 | 修Cecil来源后先缺9个当前外域桩编译失败；仅补空Adrenaline集合、Clover/接续类型字段，原方法与断言不变。最终239/0；删Spice原件早退40/1、删池过滤44/1，编译均0，负控各命中原断言 |

资格投影的引擎、数据库/表内容和前置是桩；CapturePickupState是id/kind端点，真实类型分类/PickupState定义/缓存/四个产品方法原样提取。Rainbow真实序列化与claim/commit方法执行，但对象工厂、原生领取、网络、NPC为模型。不能据此补勾原票S3。未用WINDOW，N/T不适用；无Unity/Steam/双端/四端/像素/全流程测试。

实际输出：资格`%TEMP%/etgm712-loot-6e427be1baae41a986a8f438b3b57aad`及整合后`etgm712-loot-4e678f6c49014dceba6d6154febd9059`，源/EXE和空目录已入口清除，控制台结果如上；Rainbow`etgm712-rainbow-aa271ebcc0864b6d997ff39cc8513a82/result.json`；完整编译`etgm712-build-20261117-001624-5e0166515b934cf6a1be852294bd124f/result.json`；Spice首轮`etgm529-clr-f2ce959380a44bf08d4a9a7eb61c03a6/result.json`。前两产品树WorldLoot实际diff一致；未按行数或断言数报告功能完成率。

Spice缺桩轮`etgm529-clr-3f6b981b77b1427b827d71710b4cffc3`，最终正控`etgm529-clr-3ec5040cff9c44ee96f75b90ed14acd6`，两负控`etgm529-clr-bd515e3dd8054b24bb5d89cd8d3c2ced` / `etgm529-clr-d146d3e308e34b91bd7e54af2ec76ee0`。均在TEMP，已有结果保留；入口按当前用户SID比较目录属主，报`OUTPUT_OWNER_CHANGED`，未删除生成物、不换法续删。该阻断不改写业务正控与负控结果。没有触及local、旧工作树产物、正式插件或资源存档。

## 相邻审查队列

#712已通过PR1163正常合入main `152d3ac7`，票面S1/S2限定勾选、2/3（本轮+2），S3不勾，按“源码已合入、实机未验”关闭；本地交付树已快进与origin/main相同后开始#1164。主检出历史WIP未动。

### #1164 特殊原件

基线`152d3ac7`，两行改动：`RollRewardPickupId`读取原件quality后，SPECIAL/EXCLUDED直接返回原id；沿外层已有分支保留完整原PickupState。不会再把-50/-100 clamp到COMMON，不扫描普通表或投档位骰，原件id仍按原token缓存；没有将特殊物加入普通候选池。

新增三种kind×两种quality的六case，每个128token×slot0–3×两次，固定普通COMMON/D池非空，因此旧方法必定换件，避免仅靠空池回原件假通过。Jason独立源码/夹具CONFIRMED，未运行测试；原始字段/原状态引用及零表扫描成立。普通资格与档位不改。

Locke独立执行：资格30/0，真实旧`c79c9c9d`同夹具累计15指定失败/0异常（#712旧9+#1164新6，不冒充152d实跑15失败）；Rainbow317/0含个人77/0；完整526源/63PNG/18refs、0错103警告，compiler0。执行原文`%TEMP%/etgm1164-execution-766fc0f0c49d49e68cda5a1f1f270ce6/{eligibility,rainbow,build}.log`；full结果`etgm1164-build-766fc0f0c49d49e68cda5a1f1f270ce6/result.json`。资格/full生成物已清，Rainbow目录`etgm534-clr-766fc0f0c49d49e68cda5a1f1f270ce6`报`OUTPUT_HAS_LIVE_CONSUMER`，保BLOCKED不绕过或续删。S1/S2仅静态/离线；R1原生未验，未WINDOW。

| 范围 | 已核实依据与下一步 |
|---|---|
| SPECIAL原件被clamp | #1164两行保原件修复及独立离线/静核完成，见本节；不冒任务/砸箱完整原生验收 |
| 席位换人漏份 | materializedSlots按slot；显式离局释放席位，新Guid复用后Backfill跳过，但NetPickup.owner仍旧Guid。需真实方法复现身份替换/同身份重连/失败补发，再改为身份记账 |
| 同位置token碰撞 | 前缀+半格坐标+kind+id不含原始掉落实例；不同对象可共用缓存。需定向复现并核独立抽取合同，不臆报现场频率 |
| 客机砸箱 | 原票指出OnBroken本地抽奖；继续对照当前Environment/Chest及已有NPC来源修复，不能沿用旧行号认定仍坏 |

已排除：#975创建失败标记现已撤销，重试保缓存；claim/commit与客户端定义重试不重掷；正常换层通过ClearPickupState/ClearWorldLootState清模板与缓存，无已证实跨层token串用。现存产品防护保留，没有为罕见边界新增guard、哈希回执或协议字段。

后续只为确定且有实际修复的发现开新票并交对应PR，不用无修复Issue充数。#712原3项中S3实机未验，当前结论以票面与实际PR状态为准；此文不会把行政关票当全量审查完成。
