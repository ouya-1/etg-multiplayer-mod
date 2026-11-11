# #534：入口彩虹箱按本人八选一

## 当前整合（2026-11-11）

基线PR748 `458b5d9a`，产品组合`6e5ba254`（协议249来自#474，Rainbow无需另升）；后续`149fda98`只修Chest夹具、不动本票输入。按授权检查后合入、关闭功能票，**保2/3（本轮+0），R1实机未验**。

- 独立候选`91046306`全编译434源0错误73警告；组合442源/63PNG/18refs亦compile0、0错误73警告。保GunSoul私有drop scope与Coolness，不覆盖现役普通掉落。
- 独立与组合均正240/0、去Choice212/38（mutation2）、去ExactMenu61/24（mutation1），全compile0、负runtime1且正常SUMMARY/目标FAIL。组合由execute-548一次执行，verify-534-product独立核当前结果与共存，不把240条CLR断言当Unity行为。
- choice少28来自四owner终态payload分支少4×7条，另有终态总数/winner/removal检查；menu只到初始菜单检查，remote为空后continue、初段失败后return，后续选择/分享没有执行。少跑不算通过；24红是三remote×八ID，不是24个独立缺陷。
- runner补显式SourceDirectory/ParserDirectory/OutputDirectory；新输出参数会匹配自身命令行，cleanup仅排自身PID且保其它消费者检查。Pedestal只补group/签名表面，旧含哈希pedestal runner未执行，不能写通过。

精确命令/退出/原日志在`%TEMP%\etgm-triage-20261110\integrated-474-534-models-r1/checks.json`，三个模型目录为`%TEMP%\etgm534-integrated-{none,choice,menu}-r1`，只留result/compile/test日志；full见`integrated-474-534-744-build-r1/checks.json`。组合Chest r1编译失败及r2修复另见[#474](issue474-source-integration-20261111.md)，不以本票绿遮盖。Unity/native入包、库存、物理、数据库、NPC/Note和transport皆替身；真实Harmony、自然入口、Note/poof、双端/四端未验。旧失败/清理BLOCKED保留；未实机、部署、发行或WINDOW，N/T不适用。

## 原独立记录

以下为2026-11-06基线`cb449b38`、协议151的原PR536实现/测试与清理记录；当时open不合并状态不覆盖上面的当前处置。

## 原版与新规则

[Rainbow Mode](https://enterthegungeon.wiki.gg/wiki/Rainbow_Mode?action=raw)直连403、Reader200只作索引。`decompiled/Chest.cs:503/:525/:529/:542`原生八项表、前两项A/S；`:1436/:1477`只对Rainbow Run入口箱启动`:1483`处理。原处理在任一真实物消失后`:1502`毁其它七项，`:1507`出BowlerNote。自然非入口彩虹箱仍拿全部，原模式排除见`LootData.cs:164/:166/:171`。

原全场一个list遇到现役个人份，必须明确谁有一次选择。只有同步八物不足以定义预算，常规个人重掷还会把原A降为B。候选A全队抢一件（最先者独占）；B每owner一件（采用）；C各端生成（随机/前置分叉）。**B个人化**：host真实八项精确复制成每人菜单，可以选同物；每人只选一件，不让别人先选毁掉本人份。不改变原表/数值，不另造随机或库存框架。

## 最小接线

- `src/EtgMultiplayerRainbowLoot.cs:23`仅联网host替换原factory的IEnumerator。首MoveNext保原major.Break，读真实items的PickupObject；枪在父Debris子层，非枪根上。移除GunDropped已有pending登记，避免原grounded再注册，交现役个人模板。`LootEngine.cs:557/:571`、`Gun.cs:2549`、`Projectile.cs:1570`、`DebrisObject.cs:417`说明原Trigger后非Static，原grounded尚未到；被动Cecil继续核，不当原生执行。
- `EtgMultiplayerWorldLoot.cs`仅group份使用原state不再Roll。模板/NetPickup各持同group，`selectedOwners`挡已选者backfill；不存在新的static全局登记。换层现役ClearWorldLootState/ClearPickupState解除引用。晚注册仍按现役尚未物化席位规则，不夹带修泛型席位重用。
- `EtgMultiplayerPickups.cs:610`正常slot终态建立后完成本人选择，以现役255无受让终态撤同group同owner其它份；别人未选菜单保持。重复/255不耗第二次预算。
- `EtgMultiplayerSharing.cs:145`F分享**算选择这一件**，先耗原owner选择再发布；选中物以后分享/领取不二次计数。允许分享已选/已获得装备，不允许先把八个候选都发布绕选择。
- host本人选择后一次原SpawnBowlerNote；本票不新同步client原Note/poof视效协议，也不称这些表现已验。

所有定义/claim/255字段、长度、客户端解读不变，**协议无需升版**（曾预留183已明确撤回）。不动Mod/Protocol/World/Vitals。非联网/自然非入口彩虹箱/普通奖励仍原。不是#533七叶草或其它持有OR同步票。

## 独立核验与未验

Helmholtz独立只读STATIC确认owner隔离、exactstate、分享次序、backfill与现役255。Parfit终审确认63成员/6类/26方法及两个真实变异，批准S1/S2有限STATIC；其初稿误把延迟grounded当重复登记、误把chosen当255siblings删除，已在读取首Remove闸与chosen先清group后**明确撤回**，不留错报、不据此加guard。未发现本范围可达阻断；不是游戏测试。Curie在隔离`../etgm-534-tests`两次tokenlimit未写，父代理接管测试，独立执行另分列。

Noether独立Cecil只读实际Assembly-CSharp：factory为`Chest.HandleRainbowRunLootProcessing(List<DebrisObject> items)`，22B/0EH，IL0008存items、000F存$this；`Chest/<HandleRainbowRunLootProcessing>c__Iterator5.MoveNext`369B/3locals/0EH。caller `SpewContentsOntoGround`564B/0EH，IsRainbowRun@000B、IsRainbowChest@0018/01E3，入口房门01F3–0217，factory@0228、StartCoroutine@022D。不是Harmony装配或协程运行证据。

Gun.DropGun在IL01B6调Projectile.BecomeDebris后0252return；后者调Trigger，Trigger在01A5置hasBeenTriggered、01AC置isStatic=false，未直接OnGrounded。LootEngine非枪OnGrounded绑定PostprocessItemSpawn；该方法只加wiggler/登记交互并移自身delegate，未写pickupflags/数值，提前Capture无已定位属性写回冲突。原物理落地、八条真实来源与量具仍待原生，不因此加罕见防护。

PR417合法初版PlanOnly与full均0：`%TEMP%/etgm534-plan-b46ab5d85f0144c9a98db36b70582122/result.json`、`etgm534-build-9e04816f9643499ab57365c0c4bd40c4/result.json`。内联后主代理直接PR417最终PlanOnly`etgm534-p417-final-plan-f0858130128f4e9abe5ce6bf62f6406c/result.json`、full`etgm534-p417-final-build-d6920fb2f496412b9de409b1be64142f/result.json`均0，sourceHead22952944。各390源/63PNG/18引用，full0错误/73既有警告，compiler终态EXITED/exit0/drained；无RetainCandidate、scratch/DLL均实际清除。EtG两进程属实机会话，仅查询/协调，不启停，不写正式或共享build路径。

Raman独立实际运行首次CLR三档均INCOMPLETE/compile1/test未执行：缺System.dll对ISet的引用；不是产品FAIL或负控红。目录`%TEMP%/etgm534-clr-6a102056ceb44e3f8fb2aa89650367e6`、`etgm534-clr-9d74370be4f94099b444e4e1997d45d1`、`etgm534-clr-040a3852155a4a23a0f587457254bdd6`。修引用后`etgm534-clr-081245faefcd4cd29b15f59f889e207b`compile1（缺SendPickupClaim stub/C#5分支转型），同样不是产品红；均清投影/EXE，只留compile.log/result.json。Curie两次tokenlimit未写文件已关闭，测试由主代理接管真实落源码，Raman独立执行，职责分开。

**独立执行越界保留，不当通过**：Raman随后忽略PR417绝对路径，误用主树旧`tools/build_review_candidate.ps1 -PlanOnly`，并复制/搬移包装和junction至`%TEMP%/etgm534-final-plan-07b1e85d3575471aad3a43a6f7313041`（local/project）。旧入口有已取消SHA256/identity守卫；分别ENTRY_MISSING/REFERENCE_MISSING，未启动compiler，另`%TEMP%/issue4-candidate-build-1442e6e7aa264325bd6dcd1b6d829be6`被中断、终结果未核。主代理发现异常目录后立即停止并关闭该执行者，禁止继续full/包装/清理，不重试或绕旧门。该两输入、junction及TEMP-local留BLOCKED，不能gitremove/直删绕local规则。未报告正式插件/主树src/build被写；主树tracked核仍clean，但未核部分不补造“全路径无副作用”。此前CLR真结果保留独立事实，不借误工具通过。

最终current`%TEMP%/etgm534-clr-4a32ed6776c84dd5b0703e46c077413b/result.json` **228/0、compile0/test0/entry0**；去选择完成两实际调用`etgm534-clr-36bc3d50284348648a297a97aa26cc69` **200/30、compile0/test1/entry1**；去exact菜单条件恢复原Roll`etgm534-clr-894c37e020e247be8eea4948329a4e86` **61/24、compile0/test1/entry1**。负控正常SUMMARY/exit1，exact24为三个remote×八项ID同一缺陷，不称24独立bug。执行者确清生成投影/EXE，各只result/compile/testlog；主代理回读实际输出/负控FAIL。

补同物选择：四owner正常各选同一原枪不互相影响，主代理执行`%TEMP%/etgm534-clr-7c3ee50c822145a885c27b494544b1f5/result.json` **240/0、compile0/test0/entry0**，fake边界不变，测试源只加该场景；第三独立执行者只跑实际三档终核，不再调用构建工具或包装。

Goodall独立终核：current`%TEMP%/etgm534-clr-c401ce3de8e146fc92fa3330340dadc0/result.json` **240/0、compile0/test0/entry0**；去Choice`etgm534-clr-286880e4209c40959c95194d58850bd2` **212/38、compile0/test1/entry1**；去Exact`etgm534-clr-5c9f456c69f34230a2cb0bf1893cac27` **61/24、compile0/test1/entry1**。本轮最终证据使用此三档，旧228结果不改写。新增12检查包含同物场景初始化4条与4owner的8条选择/隔离，同缺规则导致8条额外失败，非新增8bug。其生成物同runner清除，未执行任何旧构建/包装或native。

测试63个真实成员：6类、字段与26个完整方法（Capture/codec、RegisterPersonal/Materialize/Backfill/Clear、RegisterOwner/Track、Filter/HandleClaim/Commit/Unregister/Reset、原Roll和Share/Show）；Rainbow57行整源一起编译。四owner八项ID/kind/flags/extra、根非枪/子枪、拒绝/失败不耗选择、255不选、领取先后、分享=本人选择、选中gift不耗接收者菜单、重复终态/既有重发、晚注册/已选不补、独立group、普通Roll与非联网/client原factory均有实际CLR调用。**Unity对象/物理、native入包/库存、资源库fixture、transport发送/接收、NPC与Note效果是假体**；nativePrefab八项和真实运输/保存/恢复不因228断言通过。

通用opcode源门本轮真实运行：192声明/169值全部reachable，**exit1**来自既有D6 policy-delta-list缺登记；自检移除0x48真实消费者能检出，policy变异同样检出。该错误在main现役工具/源已存在，#529分支有D6清单修正；本票无新opcode，不为刷绿夹带修改。没有保存原输出或把错误改成PASS。

R1留后续自然双端/四端：各自一次真实入包与未选终态、不同选择先后、同层重连/晚注册、原A/S/模式排除、普通和自然彩虹箱、换层与输入/Note/poof。主机重启的同层世界组未保存，不把仅库存恢复称全组恢复。未用WINDOW，N/T不适用，所有原生/Steamunverified。

## 族矩阵与去重

423全状态Issue/55开放PR/3里程碑有界分页；#10正文18唯一评论、#14正文30评论、#12正文20评论、#464正文6评论。#10/#14只有一般容器彩虹验收，没有个人八选一新规则；不接管其全容器总票。

|机制|事实|处置|
|---|---|---|
|入口彩虹八选一|Chest:1477/:1483|#534 B与真实PR536|
|自然彩虹全八项|Chest:1477入口门|原路径保留|
|Spice污染/个人份|GenericLootTable:58|#529/PR531已真交，不重跑|
|Junk/GoldJunk固定SPECIAL|Chest:876/:931|已有pool的sourceclamp是普通消费者缺口，移交，不混入规则票|
|七叶草持有OR|RewardManager:1026|仅漏remote是同步侧；已生效后个人A→B取舍另待收敛，不假称已修|
|Gun Soul/Bonfire重置|Dungeon:1652；ExtraLife:65|事实已读，完整新规则未选，不造空PR|
|Lament个人使用/世界仪式|PuzzleBoxItem:107/:191|事实读全，未收敛不建票|
|老鼠偷物|PickupObject:240；Pickups:441|已有IgnoredByRat豁免，不报全缺|

## 清理

测试输出先写死独占TEMP；结束保最小结果并清生成物。自有稀疏两树均无local/assets/build/decompiled/.codegraph。闲置测试树`../etgm-534-tests`移除前绝对路径/重解析/owner已核，活跃消费者检查触发`TEST_TREE_HAS_CONSUMER`，未执行gitworktreeremove，不改法重试；该树无本轮文件，由父树接管测试，保BLOCKED清理，不声称已删。活跃audit候选终态另核正常移除。

旧#529/#521及其它已拒清理不重试。本次Feynman一次性API根`%TEMP%/etgm-clover-junkan-audit-20261106`与`etg_issues_p1.json`/`etg_issues_all_p1.json`删除已被策略拒绝，未重試；只读输入非功能必要，保BLOCKED_CLEANUP_POLICY，不声称无残留。

本轮六个被最终结果取代的轻量CLR目录（上述4个INCOMPLETE、旧215/0 `etgm534-clr-6d74de44bcee475a9ee352acbda9d3cc`、早去Choice200/30 `etgm534-clr-ad47d08eae704231bd66dbfbeddb0bb2`）已只读核绝对TEMP/祖先与子项无重解析/当前owner/实际runner來源/仅轻量文件/无运行exe依赖。随后唯一删除整条exec在CreateProcess前被策略拒绝，未执行即时核验/Remove-Item；六目录原样暂留，不拆项/换法/重试。原始失败保留文字事实，不因失败永久保整产物；保BLOCKED_CLEANUP_POLICY，不声称无残留。

## 当前交付

S1独立STATIC与S2源绑定CLR/合法构建成立，**当前进度：已勾2/3（本轮+2）**；R1未执行，不关闭。代码/测试真实source已在PR536，最终票面/短摘要正常推topic；协议151，main未修改，不合并。未用WINDOW，N/T不适用。
