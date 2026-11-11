# Number 2：独立进程不等于独自作战

更新：2026-11-06，refs #517 / #6 / #13 / #14。基线 `cb449b38`，独立 `fix/517-number-two-team`，实际产品 `52835bca` 已推并建 [PR518](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/518)（open/未合并、base=main），协议151/0.151.0不变。S1/S2有限STATIC＋CLR接受，票面2/3，R1未验；不把方案/编译当实机。

## 2026-11-11 主线整合检查

本轮基线PR741 `ede93740`，原PR518独立整合候选`14f9f955`，最终与#500/#558顺序整合为`0ab1c484`。不改当前协议244/0.244.0。下文旧候选和旧清理拒绝作为历史保留。

独立候选434源完整编译0错误/73警告，模型compile0/test0、62/0（common54/0和8项合成IL）。现代基线`fa983545`使用原条件adapter+空Tick，compile0/test1、common54/30：14个原单人条件反例与16个缺Tick模型失败；不是历史完整产品的30种缺陷。组合另完整编译435源/63PNG/18引用、0错误/73警告，正例复验62/0。投影源码无Git差异，组合未重跑旧adapter；实际Harmony与原生stats消费未测。独立核验使用直接源码、checker结果及主控转交的两份真实test.log，不把外层仅结果路径的日志当测试全文。

命令与原日志在`%TEMP%/etgm-triage-20261110/parallel-517-r1/`及`integrated-500-517-558-{build,models}-r1/`；模型内部结果`%TEMP%/etgm517-10000000-0000-4000-8000-00000000000{1,2}/`、`etgm517-20000000-0000-4000-8000-000000000001/`。生成源/EXE/full scratch已自清，保日志/result和组合DLL。

**当前进度：已勾 2/3（本轮 +0）**。整合PR合入即按用户要求关闭#517/重复原PR518，R1不补勾；实机、部署、发行未做，未用WINDOW，N/T不适用。

## 大白话与规则

原版 Number 2 是小弟“队友倒了，自己挑大梁”的个人增强。联机每台电脑只有自己的原生玩家，但网络里仍有队友；旧 `SINGLE_PLAYER` 让“电脑里只有自己”被误认成“队伍只剩自己”，大家还活着也可能一直加伤害/移速。

采用 **B 个人化**：仍有任一连接队友能战斗就不触发，队友在另一个房间也算；其他队友都倒地或已按现役名单离开时，只有真实持有者吃原增强。本人倒地期间保原属性，不因此把倒地者算存活/能开火；生命、输入和伤害仍属现役life。原 `THE_TRUE_HERO` 资格保留，不启用被删协同。无联机会话/非本机owner保原完整条件。

## 单例/唯一玩家族矩阵（7项）

| 机制 | 原版事实/单例假设 | 现状与处置 |
| --- | --- | --- |
| Number 2 | `decompiled/PlayerStats.cs:416` SINGLE_PLAYER/Primary死/本人synergy；伙伴只有一人 | 本票B；四人须选“其余全倒”，不是“有人倒/主机倒/同房没人” |
| 普通同伴/轨道owner | `decompiled/CompanionItem.cs:171`换层重建，`PlayerOrbital.cs`本来持有owner | #13及#446/PR447/#448/PR449保已有身份/表现，缺轨迹或类型是同步问题，不造统一owner/转移新票 |
| 老者赠礼 | 原local coop拒赠；进程single不代表network single | #470/PR472已有真实候选，不重复实现 |
| 魔眼神龛供品 | `decompiled/BeholsterShrineController.cs`个人档＋世界单龛 | #464/PR479已有跨局/账号候选，不重复；其它神龛交易仍#10 |
| Clone复活 | `decompiled/PlayerController.cs:3872`唯一partner等待、`:3917`重置世界路线 | 真多人全队重开/物品归属需要独立规则；本轮只读事实，不以简化拦截/禁用冒实现。与全灭/换层强耦合，下轮独立判定，不能借#486普通永久统计通过 |
| Gun Soul/篝火 | `decompiled/ExtraLifeItem.cs:14`全进程LastActivatedBonfire、`PlayerController.cs:4413`本地partner | 全世界房间reset/目标篝火与本人死亡不同，现役网络倒地不等于原重置；本轮不把单字段改成每owner就称完整修复，待独立判定 |
| 香料/七叶草loot traits | `decompiled/SpiceItem.cs:36`本人spiceCount，`SevenLeafCloverItem.cs:7`本人flag | 本人属性已有原生owner，世界抽奖/个人重掷要按#10现有合同核；没有具体完整反例不开空票，不把“只看Primary”当全部缺同步 |

矩阵只作覆盖索引，未探索/未实现/已验收不混计。Number2本轮一票一机制，A0/B1/C0/D0；其它候选不为凑3–6张开空PR。此前#457/PR461、#458/PR462、#488/PR490、#493/PR497、#500/PR503、#510/PR511都有实际源码，原有限验收保留。

## 八项判定与事实

1. **原行为**：wiki [Number 2](https://enterthegungeon.wiki.gg/wiki/Number_2?action=raw)Reader200，原合作伙伴死亡移速+2/伤害+41%，single常驻；`decompiled/PlayerStats.cs:416`布尔条件后`:418`真实item.modifiers循环，`:272`仅重算本进程两人。wiki指出解锁后其它角色/雨虹也可能获得，不把Cultist初始装当唯一入口。
2. **单人假设**：原 `GameType` 表达本地single/coop；网络各进程只有本人Primary，不能代表世界名册。原two-player唯一partner不存在four-player量词。
3. **破坏点**：四人各single进程持326时全员活也放行；只补“主机dead”会在其余两个客机仍活时放行；只补“同房独处”在异房探索误放行。原样同步生命表仍必须先决定“任一/全部”规则。
4. **候选代价**：B其余全倒保原孤军含义，复用已传名册/life、无wire/UI/存档格式变化，只局部bool/本人原重算；B-任一倒人多时过早常驻，不采用；D禁用删内容/需提示，不采用。旧端仍旧条件需更新候选，不为混版加新防护。
5. **推荐B**：效果属于原持有者，“孤军”看队伍而不是CPU进程/主机席位/房间，不把个人增益广播全员。
6. **影响面**：新 `src/EtgMultiplayerNumberTwo.cs:13` predicate/窄transpiler/边沿tick；`src/EtgMultiplayerLifecycle.cs:161`安装，`src/EtgMultiplayerMod.cs:1859`现役life后tick。无新协议/全局GameType修改/最终stat硬写/ownerless modifier/移除再放回物品/try-catch/helper框架。
7. **静态判据**：仅替CoopPassiveItem的完整条件，保原modifier loop及其它stat；network local owner用原synergy或 `CoopTeamWiped(localSlot)`，原函数跳本人/其余连接均倒。tick本机passiveItems初始/恢复均可见，只player/active边沿原RecalculateStats，不每帧重算。接线无session前置，退出也回native。短丢包不当瞬时离局，timeout/leave/恢复由既有连接合同决定。
8. **待实机**：正常双端/四端实际326，逐个自然倒地/救援，最后一名持有者才实际+2/×1.41，任一队友恢复关闭；异房活队友不触发，正常加入/离开按当时名册，原native无网络保持。不得强杀、临时改属性或GameType造通过，本会话不执行。

### 安装资源（本轮只读）

`brave_resources_001` / Number2 / item326，MonoBehaviour `-5640462429726294737`；CanBeDropped0、CanBeSold0、PersistsOnDeath1、passiveStatModifiers空。真实 `modifiers`：stat0/ADDITIVE/2.0，stat5/MULTIPLICATIVE/1.409999966621399。UnityPy1.25.4直接内存读取，无probe/二进制/游戏asset输出，不写存档，不把四舍五入值写回产品。

### 原IL接点（只读Cecil）

`PlayerStats.RecalculateStatsInternal(PlayerController owner)`真实 `get_CurrentGameType` 唯一一处。CoopPassiveItem外门在 `IL_03B7 isinst / IL_03BC brfalse IL_0457`，拟替 `IL_03C1..IL_0409`共17指令为Ldarg1/Call NumberTwoActive，保后面的 `IL_040E brfalse IL_0457`与原modifier循环。该段唯一进入被删内部0402的分支来自内部03E4，也被整段删除；没有外部branch进入段，ExceptionHandlers0。复制start label即可，不加未来布局/哈希门，不修改原GameType getter。只读程序集/元数据，不执行IL/Harmony/Unity方法体。

## 验证与进度

真实产品三路径68加0删，新文件65行及3接线行；实际产品 `52835bca` 已安全检查、正常topic推送并核远端一致。PR417工具 `c9be5d38` 先PlanOnly后full，两入口exit0；390源/63PNG/18引用，full ran=true/exit0/EXITED/drained=true、0错误/73既有警告，无RetainCandidate，scratch/DLL自清，各目录仅resultJSON。Plan结果 `%TEMP%/etgm517-plan-a65bfe7ef1d342e8b2cf89435d357a1f/result.json`，full `%TEMP%/etgm517-build-7bff7c98fa6d4103a3954b0625c89f7d/result.json`，主代理已回读。Plan仅输入/规则检查；编译时sourceHead仍base，实际同一产品diff后提交，不冒提交后重复编译。

定向初稿作者终态交回未冻结C#/无runner，未编译运行；主代理替换为最终候选两tests再交独立执行，没有运行半成品/把构建失败当红。S1独立有限STATIC接受，S2完整源/真实result复核有限接受；票面 **2/3（本轮+2）**，R1未验，不声称装配成功。

独立静审第一轮把“本人活/其余全倒”为true误报为错误、把本机passiveItems扫描误读地面近身、把观察active bool误读只观察物品变化；已经按真实源码纠正，不据此添加self-alive/第二名册循环/复活多点重算。进一步核 `PlayerController.RemoveAllPassiveItems:5525` / `RemovePassiveItem:5588` 均到 `RemovePassiveItemAt:5601`，其移列表/销毁后`:5607`同期RecalculateStats；DropPassiveItem:5276–5282同期重算、RecoveryState:419→442同恢复段重算。已撤回held=false/null旧owner残留指控，没有实际漏调用，不把已明确重算称“碰巧”来膨胀代码。旧实例消失不做未来防护，真实别路径另见事实再修。

### 实际普通CLR夹具

`tests/test_number_two.ps1:1` SourceDirectory为候选仓库根；旧SourceRevision `cb449b38788722acd4f9235df5a685ec33df3992`，当前不传。注入对应Lifecycle的完整CoopSlotConnected/IsCoopDown/CoopTeamWiped方法；当前另编完整真实NumberTwo产品文件，fixture只编一次。旧版没有新文件/新Tick，明确baseline adapter为原native bool/Tick no-op；不是把缺符号编译失败算红，旧版没有新tick的模型检查与旧游戏运行证据分开。

`tests/NumberTwoTests.cs:1` 普通CLR替身，stats只是明确的+2/原×1.4099999666字段consumer，不执行游戏PlayerStats方法。各case重新new GameManager/PrimaryPlayer，localSlot1–3时IsClient/mySlot对应该端本人，其他slot只进连接/life表；是逐端独立配置，不是四个body同进程。覆盖共同54项：4席全活/其余全倒/自己倒而他人活，双人/host倒仍有client活、异层/房不筛、原synergy/native/foreignowner/非持有者、初始passive list、down/revive/7.99vs8秒/timeout/reconnect/leave/join/sessionoff/owner换体、原移除同步重算不叠补。当前另8项只检synthetic Harmony instruction形状，不当真实IL或安装通过；真实Cecil接点由前节只读核另证，R1仍负责原生消费。

| 版本 | 真正入口/编译/普通CLR结果 | 最小证据 |
| --- | --- | --- |
| 原native adapter＋真Lifecycle方法 | 入口1/compile0/test1；共同54项30模型失败、24通过，3fake警告 | `%TEMP%/etgm517-0638b3e98c254cb991e81ab4041182a3/result.json` |
| 完整当前产品＋真Lifecycle方法 | 入口0/compile0/test0；共同54项0失败，另8形状通过，总62/0，1fake警告 | `%TEMP%/etgm517-3cd98ae08d314e8b9c6c795df0a7a6cc/result.json` |

30旧失败含14个原条件在有活队友仍放行的counterexample及16个缺网络边沿tick的模型检查；不能把这30次宣称30种实机缺陷。当前验证真产品predicate/tick/transpiler但stat consumer/外围IL是合成，未执行游戏方法体、未证实际Harmony装配/原stat消费或网络同帧一致。两个result/compile.log/test.log主代理已回读；generated.cs/EXE均REMOVED、owned consumers0、execution/cleanup error均null，各目录仅轻量三文件。current sourceRevision=null是工作树模式，产品已冻结 `52835bca`，通过Git/PR绑定，不新增身份回执。

S2独立审阅曾误要求执行原游戏PlayerStats体（超本会话边界）、误称各client本人Primary映射slot是“四body同进程”、误将baseline明确no-op对照说成缺符号红。已回读Configure每次new GameManager/Primary、client2配置remote0/1的life而非local HP；这些意见撤回，S2按原票限定普通CLR＋只读Cecil＋全编译接受，不新增原生条件来洗失败。8个合成IL形状与真实Cecil证据并列、不能互代；R1完整保持未验。

## 隔离与清理

候选/测试树checkout前稀疏排除local/assets/build/decompiled/.codegraph，不复制他人修改。freshTEMP输出在执行前声明，生成源码/EXE/scratch/DLL结束清掉，保轻量result/日志；原API写票输入只本轮自有目录。当前候选保留供实际PR审查，不用main或正式插件证明候选。旧#510/#500/#493及更早清理拒绝不重试、不换方式、不绕local prune。

测试/专题/短状态提交 `ec892047` 已安全检查、正常topic推送，HEAD＝远端topic＝PR518 head当次回读一致；主树仍 `cb449b38`。结束对重复 `G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-517-tests` 及 `%TEMP%/etgm-number-two-api-4cd8790362cd4ac998cd7431f5f530f7` 中过时create/progress/结论请求拟清理，工具在**CreateProcess前策略拒绝**，整条命令未执行，路径/所有权/重解析/消费者核验及删除均未发生；两范围 **BLOCKED_CLEANUP** 保留，不重试、不换方式。候选最终tests已提交，草稿只是可再生重复副本而非必须保持的功能输入；失败如实记录，不统计回收量或因清理改功能判定。

本会话未启动/停止游戏/Steam、执行Unity/Wwise/原生方法体、部署/发行/写共享资源存档配置、修改规则或README、推main或合并。未用WINDOW，N/T/实测采样间隔不适用。主树#456新增夹具/原生结果保留，不回退；#513/PR516是另一同步会话的未修调查不接管，#515等内容票不抢。
