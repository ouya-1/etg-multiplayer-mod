# #712 个人奖励候选与相邻链审查

起始基线 `c79c9c9d`，wire255 / compat315；本轮最终源码0.316.0/compat316、wire255，正式安装271和发行315保持。主检出在旧整合分支且含未提交文件，全部保留；最初隔离树 `etgm-712-tests-20261116-codex`，最终交付树 `etgm-712-capture-20261117-codex`。父游戏目录 AGENTS.md 当前缺失；已按根规则使用 PowerShell 7/-NoProfile、优先查询既有 CodeGraph，随后以最新源码逐段核对。CodeGraph 的无调用结果不能替代实际 partial/钩子调用链。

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

#1164已通过PR1165合main `2a6a2285`，2/3（本轮+2）并按源码已合入/实机未验关闭，R1不勾。本地交付树正常快进核同origin/main。

### #1166 参与者发放记账

基线`2a6a2285`。`PersonalLootTemplate`用Guid集合记录已成功物化身份；入口先解析非空身份再Add，四个失败/等待出口Remove同一owner，Backfill按当前owner判断。旧身份领取/分享/离局不删除标记，旧私有物不换owner，新身份复用旧slot可获自己一份。slot/token抽取缓存保原语义，不能承诺跨slot失败重试仍为同id。Rainbow仍由selectedOwners约束本人菜单。

保留template-major顺序；曾考虑slot-major减少owner读取，被独核以跨模板基座占位/共享retry截止反例否定，没有改入产品。产品8增17删，无新协议/持久字段。Feynman预审与Jason实际diff限定CONFIRMED；测试由Mencius隔离编辑，Locke独立执行，主控正常merge保测试祖先。

实际owner/Rainbow406/0，含新89/0与原个人77/0；固定真旧`2a6a2285`三个成员同夹具406/29且全部29属owner，原个人77/0。恢复创建失败throw负控403/43，其中原77/42、新86/1；捕获throw后continue少3断言，明确少跑不当通过。各compile0、负test1、error为空、总结完整。Jail22case92/0/0infra；完整526源/63PNG/18refs、0错103警告。命令/输出及边界见[测试范围](../../tests/personal-loot-owner-scope.md)，本轮各生成物已入口清理，旧清理BLOCKED保留。旧Pedestal runner仍带哈希流程，未执行；只更新其三处字段断言不记通过。

此修复只保证模板按身份物化次数，不含已提交outcome的重新授予。主机恢复新epoch/楼层重建保持原边界；不扩任意同层恢复。未WINDOW、实机、部署或发行。

Jason最终回读三组result/test.log、编译、Jail及正常merge实际差异，限定S1/S2 CONFIRMED；旧控29项全部owner且非字段自证，null→throw少3的原因与完整总结核实。runner没有自动判精确负控集合，本轮人工逐项审过，不将任意非零当有效。测试/产品/执行/独核四方职责分立。

#1166已通过PR1167正常合main `ff415557`，正文2/3（本轮+2）/短评及关闭回读完成，实机未验/R1不勾。全部四个待推提交均做现役仓库检查；隔离交付树HEAD正常快进与origin/main一致。#712、#1164、#1166均有实际源码PR，不存在本轮只开票未交修复的遗留。

| 范围 | 已核实依据与下一步 |
|---|---|
| SPECIAL原件被clamp | #1164两行保原件修复及独立离线/静核完成，见本节；不冒任务/砸箱完整原生验收 |
| 席位换人漏份 | #1166改Guid标记、独立406/0/旧29反例已核；不包含旧outcome再次授予 |
| 同位置token碰撞 | #1170以楼层+实例序号替代坐标；离线448/0、真旧17反例，见后文，不臆报现场频率 |
| 客机砸箱 | #1171已限定跳过共享客机回放自主奖励分支，保公共尾部/复活/个人箱；主机实际爆炸结果传播仍另缺口 |
| 显式离局后的旧结果 | #1172已按提交时Guid资格分流原包/无收益移除包，保自然恢复与ACK；124/0及真旧14反例见下节 |

已排除：#975创建失败标记现已撤销，重试保缓存；claim/commit与客户端定义重试不重掷；正常换层通过ClearPickupState/ClearWorldLootState清模板与缓存，无已证实跨层token串用。现存产品防护保留，没有为罕见边界新增guard、哈希回执或协议字段。

Feynman进一步只读核token：只有重掷缓存/seed消费，无网络/journal/checkpoint外部消费者；可以本层实例序号代替半格坐标，但若每层清0必须带hostFloorCounter，否则同epoch各层相同序号重复随机种子。保boss/world/pedestal前缀缩小改动；普通对象成功Track后去重、基座converted门保原，不扩称512登记容量失败也一定仅一个模板。待测同位置同id不同对象token独立、同对象重复登记、失败补发缓存不变；独立抽样不等于每次物品必不同。模板floor字段仅声明/两赋值无读可退役，保LocalDrop.floor/epoch真门。SweepTrace满600后仍拼接及路径组合属已证源级额外成本，未测帧收益。

正常305原纹章重掷怀疑已反驳：只读`base_sewer`实际`Cathedral_Special_CrestRoom`的专用`SecretFloor_Crest_Pedestal`设SpecificItem305，非Boss房，Dungeon mastery=-1；DetermineContents仅展示sprite，无PickupObject/Debris，Interact直接GivePrefab。已有Boss分发门不会接管；取得后丢弃带原持有位。不能为305新增无依据源豁免。资源stdout由Feynman本轮读取，未伪造输出文件；303铁匠仍走已合个人来源。

砸箱#1171已在现CoopChestTranspiler仅OnBroken分支实现并合入，独立验证见对应节。只读IL依据：GiveCoopPartnerBack→StartCoroutine→pop→br目标是AllPlayers回调循环初始化；奖励入口为ChestBrokenImprovementItem的ldtoken。限定共享箱客机replayingEnvironment且非revival/个人来源，在空栈入口插判断跳到原公共尾部，迁移入口labels，保原指令/统计/OnChestBroken个人效果。没有写死IL偏移或临时pickedUp=true吞回调。当前只读程序集513指令无EH，未加未来EH兼容处理。主机真实爆炸结果传播仍单独缺口，不能把停止客机随机称完整同步。

Arendt独核旧结果：UDP同一主机局内显式Leave后同Guid重入、甚至主机跨层后，returning已删除，不要求旧journal，completedPickupGrants已清；ScopeRun重包不比楼层，历史winner仍可触发领取。新Guid也会收到历史散弹补给。暂停菜单退出销毁原玩家，证据只支持旧物重新授予新角色，不冒“原背包已实测叠加”；F9保库存路径仍待运行。Steam正常显式离局释放绑定后当前准入阻重入，不能套用UDP结论。自然断线保席并先恢复journal/grants后重发必须保留；ACK是投递与检查点排空，不是资格。#1172候选已记录提交时受益身份，显式离局只退休该身份旧收益，后来参与者仍收slot255/Guid.Empty移除终态，首次/周期/重复claim统一；独立组合测试待完成。不以仅保ACK/删outcome/全局取消重发替代。

### #1170 奖励实例 token

基线`2fc7b4e8`。两模板入口共用楼层内递增序号，token保world/boss/pedestal前缀并含hostFloorCounter，换层随模板/cache清零；原对象和基座去重门保持。失败补发使用已存在token及缓存，不要求不同对象每次抽中不同物。移除仅声明/赋值的模板floor，保实际LocalDrop.floor门。产品`0e17854c`、独立测试`28db6e16`正常合并`b2c3f154`。

Mencius编写测试、Locke执行、Jason静核。当前448/0，固定真旧2fc7b4e8三个成员448/17；token42/0与42/17、原个人77/0及owner89/0。旧17项具名token失败、总结完整、error=null，不能把其中组合“重复登记”断言失败另称旧对象去重坏掉。Jail22case92/0/0infra，完整526源63PNG18refs编译0错103警告。命令/结果与模型边界见[测试范围](../../tests/personal-loot-token-scope.md)。生成物已入口清理，只留轻量结果；旧BLOCKED不重试。限定S1/S2，R1实机不执行，未用WINDOW、未部署发行。

#1170已PR1173合main `47347821`，2/3（本轮+2）关闭，注明源码已合入、实机未验，R1不勾；正文/评论/合并状态均回读，交付树正常快进同origin/main。

### #1171 共享箱破坏自主奖励

产品`331e98d6`仅ChestRevival增加44行，实际OnBroken空栈奖励入口插三指令跳向公共回调循环初始化；非共享客机回放仍走原路径，不改公共破坏/统计/回调、复活与NPC个人箱。主机爆炸结果传播仍未补齐，个人OnChestBroken自身随机效果仍保留，不能称消除全部客机RNG。

Feynman独立测试、Locke执行、Jason源码/IL/结果回读CONFIRMED。真实安装OnBroken513指令0EH，变换517指令，入口0x223/目标0x63b、标签/栈成立；实际游戏方法未执行。Harmony模型16case/0fail/0error3317断言，真旧2fc7b4e8同夹具16case/3fail/0error1128断言，compile0/test1，精确缺gate及共享普通/真理箱自主奖励；旧行为case遇GoldJunk首失即停，不冒六种奖励均跑失败。真理箱模型固定垃圾不是原生必掉垃圾证据。

复活首轮因5个外域符号缺失产生6编译错、未执行，保原失败；最小补依赖且不改原断言后140/0。完整526源63PNG18refs编译0错103警告。各产物清理完毕只留轻量结果，范围/路径见[破箱测试](../../tests/chest-break-reward-scope.md)。限定S1/S2，未实机/WINDOW/部署发行，R1不勾。

#1171已PR1175合main `28b6903d`，2/3（本轮+2）关闭并注明源码已合入、实机未验；票面和PR回读，交付树正常快进同origin/main。

### #1172 历史终态收益资格

产品`a19a59f8`三文件27增7删：提交时记录受益Guid（含自然断线保席），显式Release移除其旧资格及ACK；首次发送/重复claim/周期重发统一用sender，为不在集合者缓存slot255/Guid.Empty移除包，原winner/state/packet不动，sale在独立克隆上加表现标记。保地面注销/销毁、grants、持久化后ACK及检查点排空。裸peer虽可能获slot，但主机非空身份仅Hello校验完成才写入并登记participants，无已证实未接纳身份入选，不另加guard。

Mencius测试、Locke执行、Popper独核。最终真实入口组合124/0，真旧四成员124/14、compile0/test1/error=null；14项逐条归因包括旧同Guid重新领取、新身份spread、跨层显式离局及现存副本未销毁。旧新Guid装备不获原winner物品；部分重包断言失败是首次多领累计值，非每包再授予。自然保席跨层未完成收益保持。初版78/2来自错误跨层假设，撤回测试判据但保原失败；修正版121/0和旧121/13也保。范围与路径见[终态测试](../../tests/pickup-outcome-eligibility-scope.md)。

相关Rainbow448/0、Jail92/0、Sell116/0；执行者误重复三组一次，未变输入、不增加覆盖，结果分别保留。完整a19候选526源0错103警告，不冒最终整合编译。UDP显式离局结论不套Steam准入，旧包跨重新接纳全面防重放及主机跨epoch恢复仍不在本票。未实机/WINDOW/部署发行。

最后组合`8e1a6ea3`已含1170/1171/1172/1174，Locke执行一次完整526源63PNG18refs编译0错103警告，输出`%TEMP%/etgm-final-integration-build-fc875d04dde1430182f35a7c5e8547d1/result.json`，生成物已清。1172与1174各自行为回归和独核保持原范围，没有将编译当实机或重复运行数当覆盖。后续1176另交付。

#1172已PR1177合main `254150fe`，2/3（本轮+2）关闭，源码已合入、实机未验，R1不勾；票面/PR回读，交付树HEAD核同origin/main。

### #1174 诊断额度后的额外工作

产品`94dd6bce`两源码+工具清单：八处调用先检查既有600上限再构造诊断文本，SweepTrace内部先限额再解析路径；单用途NoteCoinObserve转发内联。保默认落盘、首行/计数、扫描/金币业务与其他诊断。工具只维护抽取清单，旧SHA入口继续BLOCKED/NOTRUN，不另造绕行runner。

Feynman维护NPC和Coin缺字段及NPC组合类型依赖，原业务断言保持；Locke执行、Popper/Jason独核CONFIRMED。初NPC477/0与full526源0错103警告归94dd、不冒组合；当前1171组合新NPC477/0/errors0、Coin116/0，最终1172+1174组合full见上。额度前/599→600及满额后只作源码语义核验，不声称已跑专项边界或性能收益。实际路径见[诊断范围](../../tests/loot-trace-cap-scope.md)，生成物清完，旧拒绝不重试。

#1174已PR1179合main `d056ab12`，2/3（本轮+2）关闭，源码已合入、实机未验，R1不勾；正文/PR回读，交付树正常快进同origin/main。

### #1176 重复诊断与空提示入口退役

基线28b6903d，产品`46d20695`仅三文件删除22行：删除每约0.75秒Master Round定义重发的V3B-PUB/RX日志及其专用判断/计数；保原发送集合、接收门、512限额PICKUP-RX、创建等待及V3B-TICK限频。删除空DrawPickupSharingHint及唯一调用，现役DropInfoShareHintText继续绘制。src/tests/tools/配置未见被删标签或空方法消费；未测帧/GC收益。

Arendt实现、Locke执行、Jason静核。当前组合`9ecebe80`的DropInfo54/0（2警告）、full526源63PNG18refs0错103警告；原生/Unity未执行，未WINDOW。输出`%TEMP%/etgm1176-dropinfo-cab5f296088c473fa0fe816363c41bf5`保console.log/execution.txt，full`etgm1176-build-3d98737d630a45f5bad7481d5f1aa04a`保result/execution，编译生成物已入口清。

DropInfo旧runner没有清理步骤，主控仅尝试删除本轮生成的DropInfoDetailTests.cs/.exe，但自动审批在CreateProcess前拒绝，理由仅blocked by policy；整条命令未运行，不能称路径/属主/活进程检查已完成。两文件保留作本轮原始输出，清理BLOCKED，不换法重试，不触local、正式安装或资源存档。功能结果不改写。

### 后续确定子范围

#1178已完成两文件领取后状态回写并通过独立真实方法组合验证，详见下节。新枪保原生弹药/弹匣调整，新物保生命处理标记；仅正常收据传acquired，地面/库存恢复默认精确回写，重复同ID/随机枪保持。未用旧Apply空桩通过代替该机制。

#533/524正文与各3唯一评论已读，已用Clover上报扩本人254/605真实持有位并接原票三个消费点，保原倍率/舍入/协同等；compat316、wire255，独立测试与PR1182合入已完成。旧工作占用只属历史，不作永久BLOCKED。主机箱爆炸实际结果传播仍缺口，敌人来源scope不能代普通箱；不冒1171完整爆炸同步。

#1176已PR1180合main `e82da760`，2/2（本轮+2）关闭，明确只有静态/离线两项、源码已合入实机未验；票面/PR回读，交付树核同origin/main。DropInfo清理拒绝保持BLOCKED。

### #1178 领取后的状态回写

产品`ba52ab48`两文件8增5删。ApplyPickupState新增acquired默认false，仅正常inserted且非random领取收据传true；保对象当前HasBeenStatProcessed，不提前置true。新枪按领取前快照bit1未置保原生ammo/clip；旧枪转交和全部地面/恢复调用保持默认精确回写。重复同ID、随机枪、主动冷却/次数、合枪及Metronome不改，未退役无关Capture参数。

Feynman实现、Mencius测试、Locke执行、Popper产品独核、Jason方法/切片/工件核验。测试执行完整Acquisition与真实Apply，并抽原生枪容量/弹匣及生命处理语句，恢复走真实Mount。当前90/0、真旧90/7；两个原负控replay-native90/4、overwrite-duplicate90/2，具名失败/总结/空failure核实。首次当前90/0后脚本变量名冲突导致负控未跑，原整组FAILED保留；改变量后仅复验该组，旧控/NPC不重跑。NPC528/0；合入主线后的候选full526源0错103警告。范围/切片和输出见[领取状态测试](../../tests/pickup-post-acquisition-state-scope.md)。

此处总弹药倍率与弹匣倍率分别触发不同分歧；额外回血需后次生命上限改变且中间无重算，不称所有重算都回血。恢复仍按快照；实例化、伤害输入和部分原生入包端点是模型，不代完整Unity。未实机/WINDOW/部署发行。

#1178已PR1181合main `cb14ef38`，2/3（本轮+2）关闭，源码已合入、实机未验；正文/PR回读，隔离交付树正常快进同origin/main。

### #533 / #524 远端奖励被动持有

基线e82da760，原两票各四项不扩，旧工作占用保历史。产品7f278d3d及83833315六源码67增12删：0x5C仍12字节、Run作用域，第6字节扩Clover/254/605三位，逐位解码、入口掩码校验；既有序号/0.5秒刷新/Pickup/Drop/Destroy与连接归属不变，Peer两明确bool在现Release/Reset清除。插件0.316.0/compat316、wire255，未发行部署。

消费者仅改RoomHandler的AmazingChest一处、HandleLootPinata的BankBag两处调用operand，保原栈/labels/算术/随机分支；本机原OR加当前有效在线peer持有，非联网/客机原生不改。不读装备展示串，不扩完整trait框架，不改Primary积累/协同、stat30逐人舍入、元币、受伤撒币或账本。

BankBag直接OnDestroy先base清owner导致原生旗残留，正常Drop/原生死亡先Drop不触此形；产品恢复RemoveAll旧袋→同player重装→最后Drop可留正计数。838修仅在远端报告时要求原生旗且库存存在活BankBag/Owner本人；不改原生表、base顺序、本机OR或挂件，不能称主机本地原生残旗也修好。

Arendt实现，Feynman producer/既有Clover，Mencius consumer，Locke执行，Popper与Jason独核。consumer真实报告接收+原生前缀/Harmony当前58/0、去消费者58/9，零errors/完整总结/空failure；三必需业务反例成立。首轮编译路径CS1504未执行，修Join-Path和opcode快照后通过，原失败保。producer当前75/0、真旧7f方法75/8，已有非零peer前态、每次报告Count/seq；末两序号组合失败来自bag残位，不错归序号算法。Clover仅正常42+107=149/0，旧九变体不重跑。

现役PlanOnly/full针对838均通过，full526源63PNG18refs0错103警告。范围与工件见[生产者](../../tests/reward-passives-scope.md)、[消费者](../../tests/reward-passive-consumer-scope.md)。所有本轮生成物入口清理，只保最小日志结果；旧清理拒绝保持。S1/S2源码/CLR/IL不代R1/R2实机，未WINDOW。

最后整合5a83347（含已合1178）一次full仍526源0错103警告，输出`%TEMP%/etgm533-524-final-build-113a45163fe94f1a922c559b58bb4a67`、生成物已清。只因新产品整合补该次full，不重跑PlanOnly/行为；两独核分别回读producer及consumer实际结果。

#533/#524已PR1182合main `5c0bc2f6`，各2/4（本轮+2）关闭，源码已合入、实机未验，R1/R2不勾；原四项与历史失败保持，正文/短评/PR回读，交付树正常快进同origin/main。

### #1183 无读捕获参数退役

基线5c0bc2f6，产品/签名维护`4b66cc06`七路径8增8删：CapturePickupStateCore去未读取bool，两调用去false/true；四fake及primitive精确锚点同步，方法体/胶带ID采集不变，无反射/委托双参消费者。不为新fixture混旧产品加兼容重载，不改冻结历史。

Arendt实现、Popper独核S1。Locke完整4b66产品526源0错103警告，输出`%TEMP%/etgm1183-build-e1e5e7d159f14586985e810105dc7a36`。Metronome首轮因旧fixture缺GunSoulRecovery出现CS0246/CS1750、未执行，输出`etgm1183-metronome-7e45ff2ee1034c7b8b8425bfa05f5418`保失败。Mencius独立30436987只补5行外域类型与null无操作/非null抛错，原15处Check不变；重跑70/0、compile/test0，输出`etgm1183-metronome-r2-7e37d1ab3eab4d59811c5760de9de5cd`。各生成源/程序已入口清，保最小结果/命令，full未因测试补桩重跑。

primitive入口仍要求取消的SHA身份校验，BLOCKED/NOTRUN，只维护签名锚点，不换新runner绕门。此项无行为变化，不新建镜像测试；S1/S2限定静态/既有恢复回归/编译，未实机/WINDOW/部署发行。

#1183已PR1184合main `553bffa5`，2/2（本轮+2）关闭，仅静态/离线两项，源码已合入、实机未验；正文/PR回读、交付树核同origin/main。

## 本轮交付核对

下列12张功能/清理票均有实际修复PR（533/524共用一PR，共11PR），平台merged和closed已逐条回读；勾选只对应各票实际限定证据，不以关闭数或测试数当完成率。

| Issue | 修复PR | 最终限定进度 |
|---|---|---|
| #712 普通候选资格 | #1163 | 2/3，实机不勾 |
| #1164 特殊原件 | #1165 | 2/3，实机不勾 |
| #1166 按身份物化 | #1167 | 2/3，实机不勾 |
| #1170 实例token | #1173 | 2/3，实机不勾 |
| #1171 客机破箱自主奖励 | #1175 | 2/3，实机不勾；主机爆炸传播排除 |
| #1172 旧终态收益资格 | #1177 | 2/3，实机不勾 |
| #1174 诊断限额 | #1179 | 2/3，实机/性能不勾 |
| #1176 重复日志/空提示退役 | #1180 | 2/2，仅静态/离线 |
| #1178 领取后状态 | #1181 | 2/3，实机不勾 |
| #533 / #524 戒指/赃物袋来源 | #1182 | 各2/4，R1/R2不勾 |
| #1183 无读捕获参数 | #1184 | 2/2，仅静态/离线 |

## 项目相关调用范围复核

以下为真实源码入口地图，不是按文件数或断言数计算功能完成率；资源事实沿用本轮已有只读核验，未反复运行资产扫描。

| 范围 | 核实的实现与边界 |
|---|---|
| 敌人、清房、普通箱/拟态、神龛生成箱及搬箱奖励 | 主机地面观察/扫描→ObserveLocalDrop→GroundedLocalDrop，未持有装备进个人模板，金币另走Currency；普通候选/特殊原件/token分别已修。上游254/605旗消费归533/524 |
| Boss、无伤Master Round、Spice、消耗品 | 基座经BossPostfix；Master Round/Spice/kind4保原件，SPECIAL/EXCLUDED不进普通重掷；305原纹章专用非Boss基座直接授予，未被该门接管 |
| NPC、任务与商店 | 303、医生空瓶、Synergrace、Winchester、Lost、Manservantes、教程、个人箱及老鼠替换有来源分流；吞枪/女巫独立事务。Ox机械臂/气球不属于EquipmentKind；牢笼钥匙为明确kind4。正常商店直接原生授予，不据物体生成就判个人复制 |
| 重掷后状态与领取 | 换id捕获新候选prefab，同id保原state，未把旧冷却/extra套新物；领取后覆盖缺陷已1178修。充能枪及若干特殊组件/主动品序列化已读，未确认新的跨物品污染，不代表全组件动态验收 |
| 丢弃、投枪、卖物 | 已持有位走原状态/owner，不重抽；客机原枪已回收时撤回主机副本，以slot255终态收敛。卖物保独立展示/ACK链 |
| 共享与Rainbow | F共享只改既有物件owner，不重物化/重掷；publishedPickupIds阻止迟到私有定义覆盖。Rainbow领取/共享先记该owner已选并退休余项，补发遵守selectedOwners |
| 层、会话与自然恢复 | 换层清地面/模板/cache/序号，保run级终态有实际用途；整局另清outcome/grants/escrow。自然恢复装回grants/待drop后补发，显式离局旧收益由1172退休；主机恢复仍限新epoch/楼层检查点，不承诺任意同层模板恢复 |
| 诊断与退役 | 1174提前限额，1176删重复PUB/RX与空Draw。ObserveCurrencyNow仍有产品调用，RegisterHostPickup/测试roll入口及计数仍有夹具消费者，不凭旧名字误删。Capture无读bool另1183窄退役，方法体不改 |

主机普通箱OnBroken实际抽中爆炸后，当前环境终态无爆炸结果，现有NativeExplosionCapture依赖敌人scope/GUID资源，不能代普通箱。归#14/E10→#10（#14评论4525/4527、#1171评论20265已有残余），718张功能票检索未见另有该具名实现票，不新建无修复空票。完整修复需实际结果投递、事件去重/迟到快照、本地受击/恢复及兼容语义；没有在只跳奖励分支的1171中假称已覆盖。引信ExplodeInSadness也是另入口，当前没有实机或完整爆炸同步结论。

本轮审查及确定可安全窄修已交付，无新建且无修复PR的遗留；功能源码检查点main `553bffa5`，后续收尾文档正常同步。不以已闭票数代完整原生验收，箱爆炸等已述残余继续归既有总表。原主检出旧分支、codegraph.json及历史untracked全部未改。最终交付树保当前基线；其他隔离树保已用源码/夹具输入与交付记录，并含历史tracked local，不能以worktree remove绕现役prune旧SHA闸；不触local、正式安装、资源存档或.codegraph。

文档PR1168已合main `3c1173a0`，三张Issue的closed、2/3复选框与进度正文已回读，隔离树HEAD与origin/main一致。随后仅清理两自有树build内17个已完成API请求草稿的具名命令，在CreateProcess前被自动审批拒绝，仅给`blocked by policy`；整条命令未执行，未做清理、也不把其内路径/owner/进程检查冒记已完成。该清理记BLOCKED，不换shell/拆项/搬移或其他方式重试。相关草稿及本次结尾请求保留作交付记录，旧Spice/Rainbow阻断同样不续删；功能证据不因此更改。

后续只为确定且有实际修复的发现开新票并交对应PR，不用无修复Issue充数。#712原3项中S3实机未验，当前结论以票面与实际PR状态为准；此文不会把行政关票当全量审查完成。
