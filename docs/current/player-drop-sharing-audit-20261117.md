# 玩家丢武器、丢道具与共享审查

## #3575 资源鼠嘲讽纸条落点

完成包曾沿用物品中心，鼠在左侧半格时客机纸条可能错一格。主机现取偷取完成时的鼠位置，实例已销毁时沿用物品中心。离线用例基线复现，修后半格偏移、移动、缺实例与换货标志均通过，BuildOnly、串行 Core 11/11 通过。未实机，未用 WINDOW。

## #3504 旧骑士药瓶跨席转交

原生 Drop 复制本层余量，队友从预制体重建药瓶时却只收到本局已拾取标记，跳过首次补满。基线 e329ff84f，普通个人装备回归和接入原生方法的对照均重现剩一次变零。候选用现有 PickupState.extra 保存已拾取药瓶余量，在地面重建时恢复次数和图标。原生参考的复制、再喝、跨层重置及满、空、部分通过，首次、旧值、非法值、无关装备负控通过。旧记录缺失的余量无法追溯。BuildOnly 通过（41 条警告），Harmony 2706 对，0 错误、0 警告、30 项既有审计例外，Core 11/11，含 Stage1.6、Stage6.16。

Affected 传入生产文件及五个变动测试路径，-MaxParallel 1 -FailFast。820 项中 104 PASS，offline/Gameplay/test_chaingunner_chain_spin_options.ps1 未准入（BLOCKED），715 NOT_RUN_FAILFAST，退出 1。未跑项不计通过。个人装备、房间清理掉落与瓶子、连续过去和原生恢复参考均另行单跑通过。 两条按包创建路径经静态核查，实测范围为捕获、编解码、落地和领取回填，原生行为对照在内存提取 Pickup、CopyStateFrom、OnPreDrop、DoEffect、CanBeUsed、ResetFlaskForFloor。未实机、未部署、未用 WINDOW。

## 既有审查

起始基线 main `7339027c`，最终产品main `b00bb011`，wire255 / compat316。本次玩家丢弃/共享源码审查已收口：相关入口、原生机制、网络、恢复与展示的确定错误、不一致、浪费和退役共12票均有对应修复PR并合关，包括#1208/PR1210和#1209/PR1211。存心保2/3且runner清理BLOCKED；未知触发与实机缺证如实保留，不代表全产品终验。本轮不实机、不部署发行，正式安装271、发行315保持。

父游戏目录 `AGENTS.md` 当前缺失；使用 PowerShell 7 / 禁profile，现有CodeGraph优先导航，旧索引以当前源码复核。已fetch并安全快进到最新main；原未提交codegraph.json、历史证据、OFFLINE_FAST文件保留。两份与新main同名的原untracked测试移至 `%TEMP%/etg-drop-share-20261117-preserved`，保原件供人工比较，不覆盖或暂存。

Gitea最初分页读完52张开放Issue、全状态功能票15页、0开放PR、3里程碑、最新10提交；读取#973/#22/#758/#1178正文及全部评论。接续重新fetch并读完53张开放Issue、3里程碑、最新提交与#1208正文/全部评论，核当前奖励审查与现有修复，不重复开票。新票必须附实际修复PR。

## 当前确定修复

| Issue | 根因及修法 | 当前证据与边界 |
|---|---|---|
| #1186 / PR1188 已合关 | Tick先按2件Drain，又扫全部outcomes直接Finish，批量终态绕预算，倒地等待重复入队。统一由Drain调度，等待与失败保单个位置，未来楼层钥匙保重试；finally保原有异常出口后重试，异常仍传播 | 2/3，R1实机未勾。最终316/0、修前7339027c同夹具316/63；包含7件突发、128tick等待、领取false/异常、未来钥匙、ACK、混合赢家、Clear/Reset。调用预算不证明帧耗时封顶 |
| #1187 / PR1189 已合关 | Rainbow及普通原state回退的两份远端地面奖励共用PickupState引用；共享后主机领取第二件会命中第一件收据。地面物化沿基座既有Encode/Decode分离每份状态 | 2/3，R1实机未勾。真实物化/分享/领取及原生Passive.Pickup/AcquirePassiveItem组合62/0，修前同夹具62/28；普通回退/Rainbow、在线/迟到两份均分别领取，同份重试仅一次。相邻Rainbow448/0（含个人77/0、owner89/0、token42/0） |
| #1190 / PR1195 已合关 | 普通缓存恢复先创建反序列化、再挂载最终反序列化，旧postfix两次登记不同引用。改由LastOwner实际库存持有后接管；网络领取acquired分支补接管，client复用未决引用判重 | 2/3，实机未验。真实Harmony/原生缓存反序列化与Create/Apply/Mount/Deserialize/Register/Process组合56/0，真旧60/23、errors0；旧多登记使循环断言增加。相邻普通箱130/0、NPC477/0 |
| #1191 / PR1194 已合关 | 主机待生成登记及旧终态包跨局残留。离局ResetLocalSessionState和新局StartSession清六集合/计划；普通换层不清 | 2/3，实机未验。真实Start/Reset与主机登记/放置43/0，九定向负控compile0/run1命中具名失败；原生接力相邻243/0。组合再验43/0 |
| #1192 / PR1193 已合关 | 无合格远端仍周期序列化完整定义。首次匹配peer才构包，同call复用，跨call重建 | 2/3，性能实机未验。真实Publish/Build/Encode52/0、真旧52/9；空peer/私人/超时/入座、公开/重连、字段与包复用成立。无收件人不再触发编码异常，有收件人仍首发前抛 |
| #1196 / PR1199、1202 已合关 | V选中公开物/商店/基座时，旁边未选私人地面物仍吞长按F丢枪。前缀改用与共享/提示相同选择器，保真正共享后的按住锁存 | 2/3，实机未验。真实选择/提示/前缀与原生长按if/else组合116/0、真旧116/22，两种更新顺序；main再验116/0。两套旧投影空端口随1202更新，Ark419/0；GunSoul旧类型缺失编译失败保留 |
| #1197 / PR1200 已合关 | RestoreFallbackGun及“至少不空手”注释无产品/反射调用。删死方法、空桩与三提取名，审核分隔跟随，负控直接注入动作 | 2/2，仅纯退役。三PS语法0错、两Python AST正常，完整编译通过；旧哈希runner未执行，classifier现有unrecognized不当通过 |
| #1198 / PR1201 已合关 | 空待撤回及空待物化表先分配List后判断空。均在快照前直接返回 | 2/2，仅源码/离线。真实撤回V04 48/0、销售/物化相邻116/0；main撤回48/0。非空次数/间隔/预算/游标保持，不称GC/FPS收益 |
| #1203 / PR1204 已合关 | CreateSharedPickup无任何调用；RegisterHostPickup只有两个四人夹具反射调用。删两个包装，夹具直接调用owner核心 | 产品526/0错103警告；R1夹具77/0错12警告，独立静核接受；实机未验 |
| #1205 / PR1206已合 | 可选存心不同txn可重复消费同一地面心。主机先确认活动未领取HealthPickup再记账/提交；网络交互缺netId不伪装native delta，真实原生0-ID对账保持 | 补正后独立当前80/0、实际修前a728373c为80/3、旧协议76/10；零ID原生对账三组均成立。产品526/0错103警告，静核接受；runner清理BLOCKED，保2/3、实机未验 |
| #1208 / PR1210已合关 | 满active栏连续领取两件时，首次Drop尚未落地使第二次Drop前保存被拒；原生100次后仍入包，再进入容量无界循环。客机首次acquisition在Instantiate/attempted前等待pendingLocalDrops清空，已取得收据及主机保持 | 3/3限定离线：独立当前15/0，实际修前959d3714为15/6，其中三项后续因有界停止未观察；真实Drop/Persist门和原生容量链。相邻90/0+九变异、个人62/0、NPC528/0；产品526源0错103警告，实机未验 |
| #1209 / PR1211已合关 | 删除无消费者的ChestCarry诊断/测试包装、对应日志字段及两项旧style文案访问器，共七方法一字段；真实DescribeRemove日志及JSON配置字段保持 | 2/2纯退役：独立静核接受，完整526源0错103警告、缓存56/0、详情54/0；合并1210后的最终组合编译同结果。详情临时CS/EXE清理被审批拒绝，保BLOCKED；实机未验 |

首轮1186正控316/1：Reset测试仍误要求已完成项继续排队等待自主ACK，违背既有主机重发终态触发补ACK合同。仅更正夹具队列5→3及文字，产品未因此改变；保留该FAILED。修前负控两轮均316/63，无编译错误或测试异常，不把预期失败写成产品通过。原组合编译读未提交工作树，只证明当时源码；合入后另从干净main `e273d49f`完整编译526源、63资源、18引用，0错误103警告，独占临时编译输出已清。[轻量回执](evidence-drop-sharing-20261117/main-final-build.json)。

独立静核确认两条产品修复和投影调用链：1186只有Drain执行客户端Finish，主机未ACK终态重发循环仍保留；1187组合确实接入真实物化/分享/收据与原生被动入包方法。未覆盖部分补弹后异常、异常生成后的物化owner退回等路径，不凭罕见假设扩guard。两个PR均由Gitea正常合入；票面正文和短评论已更新并关闭，保2/3与实机未验。最初合并1188误用PUT得到405、改POST成功；1189首次POST暂拒，回读open后重试成功，不改失败为通过。

1190–1192三票独立实现、命令执行与静核分开。最终组合干净树`9dbecb9c`（当前main同产品内容）再验普通缓存56/0、会话43/0，完整526源/63资源/18引用、0错误103警告，[回执](evidence-drop-sharing-20261117/carry-combination-build.json)。静核发现共享ChestSourceRetirement夹具只设LastOwner未加入activeItems，已只补持有setup，产品门不放宽。编写者首轮夹具漏System.IO造成编译失败保留；1192首选输出名不符入口要求在建目录前拒绝，改合法新名字后另记正负控，未当产品失败。

相邻replace-stop首次编译失败：旧PickupOutcome桩没有此前#1172加入的beneficiaries，测试未执行；不为本轮修无关产品。原生枪手接力243/0、普通箱130/0、NPC477/0另有实际结果，不能用它们改写该FAILED。完整ApplyRecoveryInventory、真实原生Drop/切场、Unity、Steam及实机均未覆盖。

清理：专用1190/1192及完整编译只留轻量结果、源码/二进制已清。1191十个测试输出（`etgm1191-positive-*`、九具名负控）删除具名生成物被自动审批以`blocked by policy`拒绝，未执行删除、未拆项或换方式重试；保留生成CS/EXE和result供交付检查。组合session输出及普通箱旧runner输出仍为当前组合证据输入，后续按所有权/活进程复核处理，不触local。五张Issue均已回读源码合入、行政关闭且保2/3，实机项未勾、父总表不关。

1196–1198最终组合`91973186`完整编译526源/0错103警告；合入后的干净产品main `a5e27b0d`再次完整编译同结果，[回执](evidence-drop-sharing-20261117/final-main-build.json)。随后1202仅改两个测试空端口，不改产品。F键专用编写者首轮op_Addition在编译前ERROR、后续静编仅COMPILED_NOT_RUN，两者不代正控；主线复跑错误输出名在建目录前拒绝，改合法新名后116/0。未把入口拒绝/旧失败改写为成功。

独立静核发现Ark/GunSoul旧投影仍只提供Nearest选择空端口，1202将其更名为真实前缀新依赖Private选择，不改断言或产品。Ark route419/0；GunSoul另因先前新增PileOfDarkSoulsPickup类型未定义编译失败，未运行，不为本次补虚假恢复模型。[失败回执](evidence-drop-sharing-20261117/share-key-gunsoul-failed.json)。本轮不实机，所有窗口口径未用。旧V04 runner无自动清理，两个新输出保生成投影/EXE及最小日志供当前检查；不续删此前被拒的1191十目录。

#1203迁移夹具后退役两个纯转发方法；旧#712审查当时保留RegisterHostPickup的判断不改写，新状态以本轮迁移为准。独立静核确认无残余产品/反射/提取消费者，两个夹具明确四参数匹配唯一核心签名。[产品编译](evidence-drop-sharing-20261117/wrapper-product-build.json)使用隔离工作树，526源0错103警告；[夹具编译](evidence-drop-sharing-20261117/wrapper-fixture-compile.json)77源0错12警告，仅编译不执行。主执行四次临时命令失败均为引用路径/参数组织错误，保CS0006三次、CS1703一次；最终正确逐参引用后通过，不把失败改写为成功。

#1205证据补正：旧r1当前80/6来自旧超时/换层setup未登记心，修setup后r2当前80/0；r2–r4对照集合不同，r5按当时checker为true，但其native-delta目标失败无效：旧未映射请求已在sent中，后续原生delta产生第二包，Count=1失败来自场景污染；旧协议也有17字节Deposit/netId@13，原“无netId字段”说明错误。保[旧r5结果](evidence-drop-sharing-20261117/heart-shared-ground-1205.json)，不将该条视为产品反证。补正测试先重建host/client、共同检查0-ID，sameTxn两版比较重试前后量，去掉额外人工Send。新独立执行增加实际修前a728373c（无旧wire宏）：当前80/0、修前80/3（同心跨槽、同槽异txn、未映射显式请求），旧协议2290e8bd为76/10（原7+新3），核心集合对应、全部compile0；[新原始结果](evidence-drop-sharing-20261117/heart-corrected-independent-1205.json)。未改产品、不重复完整编译；独立静核接受。新输出也因SID属主校验BLOCKED，六份存心输出保留，未尝试绕过删除；实机未验，S2未勾、原2/3保持。

## 已读调用范围与后续

#1208候选`1414c25f`只加首次领取等待；`e3137b36`接入完整产品acquisition、Drop前缀/观察/落地、Persist方法，以及原生GetEquippedWith、DropActiveItem、PlayerItem.Drop和UpdateInventoryMaxItems。正常容量2的初始两件均经领取入包，第一替换生成待落地旧物；候选第二件暂缓，真实落地转escrow后同收据继续；已attempted补状态及主机两次替换均保持。原生统计仅健康与容量调用切片，Unity生成/物理、journal捕获/编码/磁盘、NPC与网络为明确夹具边界，不称真实落盘恢复。

[独立结果比较](evidence-drop-sharing-20261117/active-overflow-independent-summary.json)：当前/修前compile0、run0/1，检查名15项及顺序相同，修前完整失败名恰六项。先观察100次Drop拒绝，随后超容循环中同目标/库存3（容量2）连续三次无进展，再用测试专用异常停止；这与源码共同证明该条件循环无进展，不声称实际跑无限循环。六红前三为等待/容量/未实例化行为，后三为停止后落地、继续领取、completed重访未观察，保FAILED，不算三个独立根因。runner自身negativeControlDetected只核前三及探针，精确集合由独立后处理另核。

[完整编译](evidence-drop-sharing-20261117/active-overflow-build.json)、[默认领取90项及九变异](evidence-drop-sharing-20261117/active-overflow-acquisition.json)、[个人份额62项](evidence-drop-sharing-20261117/active-overflow-personal.json)、[NPC350+178项](evidence-drop-sharing-20261117/active-overflow-npc.json)通过。编写者首两次夹具编译失败分别为参数展开CS2007、遗漏System.Text导致CS0103，修的是夹具，旧日志保留；正式独立编译均0。所有本票新输出由现役runner清掉生成源码/二进制，仅留日志报告；未重试此前被拒清理。

#1209候选`f382bdac`全树消费者与提取分隔独核接受；[独立编译](evidence-drop-sharing-20261117/dead-entries-build.json)、[缓存恢复](evidence-drop-sharing-20261117/dead-entries-carry.json)、[详情](evidence-drop-sharing-20261117/dead-entries-details.json)分别0错103警告、56/0、54/0。正常合并1210形成`d200d0bf`后，[最终组合编译](evidence-drop-sharing-20261117/dead-entries-final-build.json)仍526源0错103警告。不是像素/实机验收。详情旧runner未自行清理，核绝对输出、祖先无重解析、属主、0活消费者及真实依赖后，删除本轮CS/EXE被自动审批于CreateProcess阶段以`blocked by policy`拒绝；命令未执行，没有拆项/换方法重试。保留`%TEMP%/etgm1209-dropinfo-ba846b1330a044599a5635867fdda08a`，其他本票生成物已由现役入口清除。

NPC交易、奖励、售卖、恢复、重连/离局与枪魂的限定跨文件静核完成，未发现新的确定owner绕过。#1205以补正后的独立三版行为结果为准，保2/3与清理BLOCKED。撤回正常触发仍UNKNOWN：未找到正ACK时escrow回库存的第一环；正常CeaseAttack/ForceDropGun先出库存，ForceThrowGun仅测试fallback、回旋镖仅加Mover，同进程恢复复用原escrow。普通商店调用GivePrefabToPlayer，满栏掉出的是旧active，不能套TryGive的商品Spew分支；前述商品被全员分发推论已反驳。连续active领取组合已由#1208合入修复，#1209退役无消费者入口已合入，本次源码审查交付收口；没有遗留本次新建但无修复PR的Issue。

收尾独核确认普通枪/active/passive的原生owned状态及Drop hooks接入一致。普通物在落地前入坑会沿原生FallIntoPit销毁，不产生共享packet；重要物沿原生重生路径。当前没有“所有入坑物必须返还/共享”的产品承诺，保留原生语义，不凭此加拦截。真实投枪物理、入坑时序及Drop前保存到落地之间的跨进程恢复仍未验；源码审查收尾不代全产品验收。

| 范围 | 已核事实 / 尚需处理 |
|---|---|
| 原生丢枪、投枪、主动/被动丢弃 | 对照Gun.DropGun/ThrowGun/HandleThrownGunGrounded、PlayerController.ForceDropGun/DropActiveItem/DropPassiveItem、GunInventory.RemoveGunFromInventory及PlayerItem/PassiveItem。正常CeaseAttack先出库存；测试ForceThrowGun直调可仍持有，不拿夹具回收现象当正常复制漏洞 |
| 地面登记、托管、ACK、撤回与售卖 | ObserveLocalDrop→GroundedLocalDrop→HandlePickupDrop/Ack/Retract，原生OnGrounded和SellCell顺序；#973销售坑/主机出售已修。撤回CJ恢复缺阶段，但未找到正常escrow回库存的触发链，保UNKNOWN，不用测试fallback代产品证据 |
| F共享、owner、重放 | 核Sharing、WorldLoot、Rainbow、Pedestal和Identity/World路由。公开定义先到、旧私有定义迟到不回退owner；终态先到不重建。选中基座/商店手动F不共享是现有专题明确边界，暂不当缺陷改变 |
| 领取与状态 | PickupState/Acquisition及NPC交易/枪魂接线；保1178新物原生弹药与生命处理。#1187补此前物化与领取分离夹具遗漏的组合路径 |
| 延迟终态与恢复 | #1186统一预算，保false失败/未来钥匙重试、Clear同局保留及Reset新局清空。领取完成后持久化失败沿既有主机重发终态→completed分支补ACK，不新增自主ACK队列 |
| 展示与键位 | PickupHighlight/Sources/DropInfo相关方法及V/F前缀一致性已1196修；同帧V+F仍沿Update中的旧选择，保持既有更新顺序，未当物理输入实测 |
| 无效分配 / 退役 | #1192惰性构包、#1198空撤回/物化快照早退已修。#1203移除两个无调用包装，四人夹具改调现有owner核心；CaptureCore仍用于恢复，不删除 |
| 传送器库存/丢弃状态 | #1190/1191已修恢复重复和跨局残留。原生PlayerItem.Drop克隆后默认CopyStateFrom为空，ChestTeleporterItem不重写，普通私有缓存无SerializeField，原生不复制普通缓存；本轮保此行为，不把手工序列化的网络ground-transfer测试说成原生Drop验收 |
| 恢复退役 | #1197已退役RestoreFallbackGun，残余名称仅源码分类器的历史字符串负控，无产品/反射执行；精确恢复失败仍抛错、无初始枪兜底 |

实现、命令执行、独立静态核验分开。所有静态/离线结果仅对应具名路径，不代表Unity、Steam、异地四人、整局或性能实测；未用WINDOW，N/T不适用。未修改local、正式插件、游戏资源、存档配置或.codegraph。
