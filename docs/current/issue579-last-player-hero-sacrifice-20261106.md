# #579 猪／圣骑士君坎：最后倒地者原生豁免

## 当前组合边界（2026-11-11）

在独立隔离工作树中，以冻结的 #745 候选 `a76bba8646f0493fd978e3e791fe8476bed323b5` 为基线，正常未提交合并已检查的 #579 候选 `43a90e163eb67f223406fda249b6de26bee22858`。保留 #474 协议249、#745 协议250与原主动道具拒绝确认、flags、terminal rejection watermark；本票协议251 / 0.251.0，未部署。Hero/Lifecycle/Vitals/楼层/重连/结算与Cookie enum、五处 runtime 反射适配沿用已检查候选，不重设方案。

当前产品/测试候选`5aac6096`基于已合PR773的`53457c1f`；隔离准备`baeb58a8`正常merge后，主控核src/tests/tools输入无差异再冻结。保#474/249、#745/250注释和拒绝kind3/flags/watermark，本票协议251。五runtime反射调用用真实第五ParameterType的Ordinary枚举，未原生runtime smoke。

独立未编辑Sonnet执行主控固定`%TEMP%/etgm-triage-20261110/scripts/check_integrated_579.ps1 -ExpectedCommit 5aac609694a953bd11fa07c82990a489a86a3eaf`，指定PS7 `-NoProfile -NonInteractive`，外层600000ms，一次exit0；full180000ms，其余10条各120000ms。完整443源/63PNG/18引用、compile0/73警告，Hero1428/0、负1427/1、1372/7、1428/8；Cookie80/0、负80/1、57/25、80/11；NumberTwo62/0及common54/0；authority211/0+10变异。Hero/Cookie均compile0、负test1/正常summary，少跑分支不当通过；1276逐IL标签检查不是功能数。authority11case已独立逐项confirmed compile0/completed、currentrun0/211/0、10mutantrun1/summary211（23/10/3/28/28/5/1/3/18/3），不是仅wrapperPASS。Hero/Cookie正常原始summary由execute579亲读raw，receiptverifier只亲读JSON数值，未亲核summary/少跑归因；旧少跑原因只来源复用，不标本scope新核。cleanup只据回执未盘点，full scratch已入口自清、DLL作为当前候选保留。

本轮原始证据：`%TEMP%/etgm-triage-20261110/integrated-579-r1/{checks.json,product.log,hero-*.log,cookie-*.log,number-two.log,authority.log}`；full `%TEMP%/etgm-integrated-579-build-r1/result.json`与保留DLL；Hero `%TEMP%/etgm579-integrated-{none,last-owner,completion-kind,ordinary-tail}-r1/result.json`；Cookie `%TEMP%/etgm548-integrated-hero-{none,nearest-tie,fullrevive-drop,ordinary-heal-tail}-r1/result.json`；NumberTwo `%TEMP%/etgm517-50000000-0000-4000-8000-000000000001/result.json`；authority `%TEMP%/active-authority-integ579-authority-r1-20261111-205846-958-9206e322/result.json`。大括号对应实际各目录，不是单个路径。full scratch/NumberTwo生成物入口自清，其余cleanup只据回执待核；local与旧拒绝范围不动。

独立Opus12calls/6源限定confirmed：Past claim早return、坠落bit2与Hero8/16域、0/1/2类型+51、普通/Cookie/Hero恢复不互覆、全灭gate不抢正常胜利或终结补正、五runtime反射Ordinary枚举。full回执已核，另receipt Opus12calls/0源读checks+11results确认所有正负数值、authority逐case/正常summary；Hero/Cookie原始summary与少跑原因未独立亲读，采用执行者raw与此前归因，保限制，不说全体产品正确。当前进度保2/3（本轮+0），R1原生未勾；未游戏/Steam/Unity/部署/发行、未用WINDOW。旧历史证据/失败不改写，合入即按用户要求关闭，不当原生验收。

## 历史候选与证据（2026-11-06，非当前组合结果）

原基线origin/main 82c8d328（建票前646808fe；创建自有树期间另会话正常推进#95），正常本地merge开放#548/PR553作为原生个人恢复依赖。原自有`fix/579-last-player-hero-sacrifice`及[PR584](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/584)，当时未合入、未推main、未实机/部署。原候选195/0.195.0，193由#513占、194由#575/PR580占；已由当前组合251替代。此前S1/S2有限STATIC/CLR/完整编译收口2/3（该轮+2），R1缺原生；没有把编译或fake当原生。

## 八项判定

1. wiki [Pig](https://enterthegungeon.wiki.gg/wiki/Pig)、[Ser Junkan](https://enterthegungeon.wiki.gg/wiki/Ser_Junkan)仅覆盖索引，raw403不造已读行为。事实`decompiled/PlayerController.cs:4466/:4475/:4492/:4798/:4846/:4869/:5052/:5072/:5083`：有活本地唯一伙伴不触发；最终本人才扫Pig名/DisplayName或HOLY_KNIGHT。原完整摄影、Clockhair、两秒同伴跑入/牺牲、原FullHeal/ForceZeroHealthState6甲、原选中一份移除、临时协同枪/个人HeroPig旗/音乐/坑与无敌尾保留。
2. 原版假设唯一另一人、同一时钟/屏幕/暂停，Pig无waiting；四进程mod down不是原ghost。现Die前缀整体跳过原CR，纯同步四份body也无法决定是否豁免。
3. 立即救本人背离原有活伙伴时不触发；救所有或前死持有者顶替扩大原一人。只回血删演出/消费/协同/原尾；只客机先判与host结算冲突；只owner pause会让owner为host与client两种世界推进不同。
4. 三方案：B最后down本人+A共享暂停（采用），全持有者复活/此前持有者顶替（扩大权利），D直接结束（删原内容）。不改原数值或以禁用省事。
5. B个人豁免+A共享暂停：host实际接纳down转换次序定义最后，不冒称绝对同时；此前倒地者不waiting、不顶替。最后本人真实Pig/Holy才启动完整原CR，其他保持down。全端据当前life暂停，owner原tail完成报告后host释放；精确跨端同时/延迟未验。
6. 新Hero251行＋Lifecycle/Vitals/Scoreboard/两取消入口/父Cookie typed kind；0x60原56B记录byte51由bool升级内部enum0普通/1饼/2牺牲，资格/完成随原vitals1/9/17，长度/opcode不变。协议195拒旧候选，边界一次合法范围；不新世界reset计划/可靠协议/哈希/存档/资产/独立复活框架。
7. STATIC判据：lastDown只host Observe转换，新death清kind，真实资格就近prefix；其余down不改。原PrivateCR Invoke整IEnumerator转发；原Die PauseRaw/时标0/两声前置保，不重复计death。FullHeal后只撤本票down Prevent/collision让原Pit伤害可运行；三解暂停call延后到host完成；径向50/5由host当前owner位置一次。Pit factory精确wrap完整IEnumerator，不能只等fallfalse（原6197后仍动画yield至6223/碰撞6225/input6246）。正常floor/session/rebind只停本票routine/pit，未完仅清state-machine三自有VFX/原death渲染/Pixelator/rumble，不StopAll。
8. R1本会话不做：正常Pig/Holy自然死亡、主客轮换/早死末死/多持有者/其它形态/原多副本/协同/旗/满血与Robot6/输入/坑0.5与动画/原消费、pause实际时序/完成先后/丢包/断连换层。时间敏感STRICT，其它属性分列，未用WINDOW，N/T不适用。

## 原生接点、真实失败与证据限度

执行者Euler只读Cecil`ReadAssembly/Dispose`，不Assembly.Load游戏、不安装Harmony/执行原体。CR factory私有IEnumerator、Pit factoryprotected IEnumerator(Vector2)、attached-renderer是private。MoveNext原FullHeal1130、ForceUnpause1211、set_PreventPausing1214、ClearMultiplier1217、DoRadialKnockback1224各1；Pit唯一1233，1230/1231$this PlayerController、1232Vector2.zero，1226wasPitFalling/1227brfalse，1234原StartCoroutine/1235pop。六adapter参数栈相符；真实Harmony安装仍缺证。取消fields实际`<spotlightSprite>__0`、`<pigVFX>__0`、`<clockhairTransform>__0`，只这些原创建物，不扫描全场。

Pascal曾误读`if(!life.downed)returnfalse`为down=true拒绝并报死锁；实际!true=false可提交，已反驳撤回，不据误报加guard。全端pause是票面已定规则，不按worker自己此前方案判失败；二次资格是native原扫描，不额外自造guard，原多Pig同ID消费歧义不扩大。

| 场次 | TEMP直下目录 | 真实结果 |
| --- | --- | --- |
| 首Plan | etgm579-p417-plan-b0519915485542c197f586df44962355 | 391src/63PNG/18refs，exit0 |
| 首full | etgm579-p417-full-4b875d73f697434fa0133887e26e503a | exit1/8warning，CS1061 private ToggleAttachedRenderers直调，已单点改反射，旧失败保留 |
| r2Plan | etgm579-p417-plan-r2-4498ae4738be46bfba8d63f688e92a93 | 同391/63/18，exit0 |
| r2full | etgm579-p417-full-r2-4498ae4738be46bfba8d63f688e92a93 | 0error/73warning/exit0，非最后flags0→Alive源 |
| Cookie兼容 | etgm579-cookie-6758821026b34a34ac8ec4613bc7302e | compile0/test0/80checks0fail，只Cookie/普通life；Hero流程明示fake，不计Hero通过 |
| Hero-r1 | etgm579-hero-r1-9646a0d422af49a2807e0e3b8a7ce6fc | 未进compile，PS大小写把PlayerVitals/playerVitals混算，MEMBER_SHAPE；改-ccontains/-ceq |
| Hero-r2 | etgm579-hero-r2-2a4fb0eabd8f47ed98ca1f30320f74f0 | compile1/test未跑，fake Color.white与投影MsgVitalsReport漏，已只补fixture/真实const |
| Hero-r3 | etgm579-hero-r3-79890c540cf94bb5a4c9bc451fc08118 | compile0/test0、1410/0，整Hero＋67真实成员，原Cecil1276IL/六点；非原生 |
| last-owner负控 | etgm579-hero-neg-last-01a9b8a7d0af45428998c89453fdb260 | 单源ternary主机本人资格丢失，compile0/test1、1409/1，命中last host owner |
| completion-kind负控 | etgm579-hero-neg-completion-01a9b8a7d0af45428998c89453fdb260 | 单源byte51丢kind，compile0/test1、1354/7，真实codec/四owner/pause失败 |
| ordinary-tail负控 | etgm579-hero-neg-ordinary-01a9b8a7d0af45428998c89453fdb260 | 单源Restore(false)→true，compile0/test1、1410/8，原值/普通heal覆写失败 |
| 最后Plan/full | etgm579-p417-plan-final-01a9b8a7d0af45428998c89453fdb260 / etgm579-p417-full-final-01a9b8a7d0af45428998c89453fdb260 | 最终src391/63/18、0error73warning、exit0、scratch/DLL已清 |
| 八项补证首none | etgm579-hero-final-none-176e4f5e5f2b4aefb7e322e378536e49 | compile0/test1、1418/1，fake LocalVitalsReady恒true导致offline假失败；真实Vitals:230已检查session，不改产品、只补fake入口合同 |
| 最终none | etgm579-hero-final2-none-c5461af34da24883b0c0fc8c2614b24c | compile0/test0/entry0、1418/0，67真实成员/整Hero/原Cecil1276IL六点；scratch已清只三轻量文件 |

所有完整编译只用etgm-414-audit的合法PR417工具c9be5d38/tracked clean、freshTEMP/本票SourceDirectory、不Retain；child waited/drained/EXITED，scratch/DLL确自清只result。Cookie运行0/0，但cleanup `OUTPUT_HAS_LIVE_CONSUMER`外层exit1；保EXE/投影/log/result，不重试、不改filter，不把未知消费者当空。

三负控各mutations1/预期实际FAIL/compile0/test1，不以编译错当负控；脚本gate通过而cleanup消费者阻断使entry1，保三EXE/四依赖/变异源/投影/log/result，当前无活consumer也不续删、不换filter。主线逐JSON与全部FAIL回读，Pascal独立回读r3与源码接受S1有限STATIC，无已定位阻断。新增八断言不借旧三负控说已负控覆盖；1418/1旧失败保留，fresh修fake另记录。未执行游戏原体/Unity/Wwise/Harmony安装，没有WINDOW。

Herschel未执行草稿有手写12B HeroWire/SharedPause/旧枪魂metadata、只抽部分source而非whole产品，与当前0x60契约不符，主线审读拒绝并叫停，两个草稿apply_patch删除。没有编译/结果，不能拿它们冒源码验证。主线已重写真Hero整源直compile＋真实Lifecycle/Vitals AST成员＋Meter源，原CR/Pit/Unity/transport/restore/scheduler仍明示fake；原Cecil完整IL转换送真六transpiler，不执行body。

## 族矩阵与旧PR实核

| 死亡族 | 原生锚点／现役归属 | 处置 |
| --- | --- | --- |
| 团队down/救援/坑状态 | Lifecycle/#6/#413 | 沿现役、不重做 |
| 友情饼单目标 | HealPlayerItem:31/#548 PR553 | 保依赖，enum兼容80/0非新产品验收 |
| Clone全灭回层 | ExtraLife:109/#521 PR526 | 已真交2/3，不重跑 |
| GunSoul私包/世界reset | PlayerController:4423/Dungeon:1652/#558 PR561/#564 PR577 | 已真交2/3，不重做 |
| Pig/HolyJunkan最后本人 | PlayerController:4466/:4846/:4869 | 本票B个人+A暂停 |
| 原胸箱另一人复活 | Chest:839/:969/:973 | 已有#6归属，另需裁候选，不凑本票 |

独立Herschel只读API复核10票/25唯一评论，全部实际src diff且open/non-draft/unmerged：#418→PR429(7src)、#419→427(3)、#420→428(3)、#459→463(2)、#488→490(1)、#493→497(1)、#500→503(1)、#510→511(2)、#517→518(3)、#529→531(11)。490/497堆叠#457基分支，不冒独立main实现。主线已实核#534/PR536四src75增4删、2/3及全部4评论。此前#457/461、#458/462、#541/544、#548/553、#558/561、#564/577亦全真源码；没有发现doc-only适配PR。不合main不是没实现，C4/R1未验不是已通过。

开场445allIssue/78openPR/3milestone全分页，相关#413/#446/#548/#521/#564/#466/#6/#13/本票正文与全部唯一评论已读。主树Boss/Rat在办变动全部绕开；origin/main继续随他会话正常推进，不reset覆盖/rebase，不整体暂存untracked。所有旧清理BLOCKED不续删，local/正式插件/资源/存档配置/.codegraph不触，不统计字节或哈希。

收尾刷新448allIssue（9末48/10空）、80openPR（50+30/3空）；最后main c9b6bc1e只有#93/#95在途推进，不纳入为本票验收。自有etgm-579-tests未接受草稿撤回后clean，绝对路径/祖先无reparse/owner/消费者0/local不存在核完，正常worktree remove、实不存在；未借拒绝后换法，不碰他人树。

最终15明确路径产品提交4bce3675；本票9src339增18删（新Hero251行），PR相对main含正常#548依赖共17路径/10src498增11删，实际files/head已回读，不把父饼结果重计。安全检查覆盖index及所有待推提交后正常topic push，本地HEAD=远端主题，不合Gitea PR。收尾main61ef437a只另会话BossDeath产品推进，主树HEAD=origin/main、其在办文件不动；本票编译证据只绑定自己的候选，不宣称最新main已编译或接受。

API根`%TEMP%/etgm-hero-sacrifice-api-85a22f16a9a543daa78766d50302c5a8`仅四无凭据JSON草稿，已完成票面/PR/207字评论回读。唯一删除请求在CreateProcess前策略拒绝，命令内绝对路径/owner/reparse/消费者核验及Remove-Item都未执行，记BLOCKED、不拆项/换入口/重试，不称已清。Cookie/三负控旧消费者阻断另列，不能混成全TEMP已清。最终candidate自有树已核绝对路径/祖先无reparse/owner/clean/已推/消费者0/local不存在，两个读者已结束；正常worktree移除另以实际执行结果收尾。
