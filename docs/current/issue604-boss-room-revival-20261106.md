# #604 Boss原免费同房复活

## 基线与子范围

Issue [#604](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/604)，实际[PR605](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/605) open/unmerged，候选`fix/604-boss-room-revival`，main `c06c8a0c`。正常本地合开放#588/PR593 `1913f3b9`（含#579/#548）到`ea0ff0a8`，不是Gitea合PR或推main。协议199/0.199.0，避#588的197及#595在途198；无新opcode/包长，原0x60 byte51 type5=Boss。主树他人小怪/Boss量具不碰，不把其新main结果算本票。

## 八项判定

1. wiki [Co-op](https://enterthegungeon.wiki.gg/wiki/Co-op)经Reader实际200，只作三种复活/满血索引。wiki说“击败任意Boss立即复活”，源码不是全Boss即时：`decompiled/Dungeonator/RoomHandler.cs:1397` Past/Hell/Rat提前return，`:1428`实际Chest奖励早return，`:1436`奖励台prefab存在才进入；普通`:1446/:1458`仅第一主台标ReturnCoopPlayerOnLand，`RewardPedestal.cs:206`完整原动画/落地/重叠尾才`:208`复活。Forge`:1477/:1482`在独立原分支直接恢复，不等台。保原差异，不按wiki扩大范围。
2. 原版同屏同房、唯一死亡伙伴。四进程Primary本人、remote展示不是真PlayerController；即使同步原恢复，也需决定独立探索该Boss只救本房还是全层。
3. main `CommitCoopRevival`原caller只普通救援/楼层携带；WorldLoot BossRewardPrefix只记房。Pedestal`:142`不跑SpawnBehavior_CR，`:148`关Return标记。普通host单人COOP gate永不成立，不能拿通用救援当Boss免费复活。全层救会让异房死亡白拿该Boss的免费结算。
4. A同房当前同层已连接倒地者全救（采用），需type5但不新包；A全层全救（不采用），改独立探索功劳归属。仅最近一人会缩掉多个本房倒地者共同免费结算，不采用。
5. A房内免费事件+B个人完整原恢复；只救来源房倒地者，活人不另加血/奖励。原第一主台落地/Forge点提交，不提前清Boss/强开门/强杀或额外发奖；Chest早return、额外台/Master/Past/Hell/Rat保持原不触发本票。
6. `src/EtgMultiplayerBossRevival.cs:18`同时用于首台标资格、落地提交、Forge提交，直接按life.anchor房、连接/currentfloor/down过滤；原Commit死亡序号/去重保。WorldLoot精准首三参Spawn返回后标首台，第二CurrentGameType读点是原Forge短路后、Master之前，仅该局部返回Single避旧Secondary体，不改全局GameType。SpawnBehavior_CR.MoveNext唯一Return字段消费原时点。owner真实ResurrectFromBossKill外壳，Secondary仅本票owner scope本人，唯一StartCoroutine捕获完整IEnumerator；原CR复用父Cookie的other/HUD适配。满血/Robot6/clip/ForceBlank5/.5/碰撞/input原体保，尾Restore(false)不普通1HP2甲。type5实际owner报告不down才Alive，不按0.75秒冒原动画完成；pending不误全灭。
7. 原Cecil只读核RoomHandler两个gameType、RewardPedestal唯一Return字段、ResurrectFromBossKill唯一Secondary与StartCoroutine，共本票五接点；真实caller及原reward顺序应独立复核。楼层、recovery、rebind、clear/session只停自有routine并现役Restore，原终于清DeadFlags/IsVulnerable=true，不StopAll、不增加新guard/catch/哈希/身份回执。方法复用都是真多点调用，不拆单次helper。
8. R1未做：自然同房1/2/3倒地/主客轮换、异房/掉线/currentfloor；第一主台vs额外/Master、Forge原点、Chest早return/Past/Hell/Rat；真实动画/clip/位置/满血/Robot6/清弹/输入碰撞、重复、新death、取消换层。时间STRICT，未用WINDOW，N/T不适用。编译/Cecil/fake不代原生。

## 族矩阵

| 死亡族机制 | 原事实 / 现役归属 | 本轮 |
| --- | --- | --- |
| 普通救援与坑复位 | Lifecycle/#6/#413 | 保持 |
| 友情饼单目标原满血 | HealPlayerItem/#548/PR553 | 原CR适配依赖 |
| Clone/GunSoul | #521/#558/#564真实源码PR | 不重做 |
| 猪/圣君坎原豁免 | #579/PR584 | 保父实现 |
| 宝箱单箱最近一人 | #588/PR593 | 保父实现 |
| Boss原免费同房恢复 | RoomHandler:1458/:1477、RewardPedestal:206 | 本票，不扩其他原Boss/幕布 |

## 验证与交付

当前进度：已勾2/3（本轮+2）。S1 LIMITED STATIC经独立Copernicus接受真实来源/同房集合/完整恢复，S2 BUILD/CLR/PR最终产品与有效负控成立；R1原生四端未做，不以源码/编译/fake/统计代验收。候选不包含已证伪#598的44行，#598已撤并保0/3纠错，不算新产品。

首产品`fb3aa982`已安全检查并正常推PR605，12本票路径、11src215增9删/新Boss179行（PR还含合法父依赖）。Planck独立唯一合法PR417工具c9be5d38：Plan `%TEMP%/etgm604-plan-37893a544fd14cdc929be5c2b1305fb7`、full `%TEMP%/etgm604-full-5273da26daac41339b9b0272a381dfa2`，393src/63PNG/18refs，Plan exit0未compiler/full0error73warning exit0、PID73504 waited/drained/EXITED、noRetain、scratch实际DELETED，只result。这仅编译资格，不是最终CLR/原生验收。

后续主线实际核取消原CR：PlayerController:2502/:2503设IsCurrentlyCoopReviving和revivepause，:2511/:2512尾撤；ClearDeadFlags:5106只AllInput/queuedAnimation，不清上述两项。故在本票finally新增两原tail写入，取消原0.75秒期间也不留输入锁/flag。这是实际可达取消来源而非理论guard；首full不冒已验证这两行，最终源另fresh编译与CLR。原失败/首成功结果均保留。

- 最后产品`718c547c`：Plan `%TEMP%/etgm604-final-plan-772113fa729d4f60ad322310411948dd`、full `%TEMP%/etgm604-final-full-959993bf608e4ac4a8f562a916ca7a8c`，合法同tool/393src/63PNG/18refs、Plan exit0未compiler/full0error73warning exit0、PID72708 waited/drained/EXITED/noRetain/DELETED确认，只result；其后仅test/doc，不重跑产品构建。
- Poincare测试writer两路径正常cherry-pick`7c0a38aa`，主线执行前静态纠正三夹具错误到`12005bf8`：sealed类不能声明virtual、lastRx累计超时不是timestamp、fake原routine只有两个yield不多推进。没有编造这三项运行失败，产品不改。
- 独立Planck newnone `%TEMP%/etgm604-boss-none-51f1fcd73dda4ee0b6abebe2f01d21db`：compile0/test0/59checks0fail，完整新Boss直接编译、真实Lifecycle等48+5 AST成员/原kind/Revision投影，原Cecil三方法五接点实际送产品transpiler。59中4项Floors/Reconnect/Environment/Cookie仅源码字符串判据，其他CLR/metadata；外壳fake直接调callback与原Cecil是分开的路径，无Harmony原游戏端到端。Unity/健康/碰撞/clip/输入/原FullHeal6/位置/调度/transport/scene/restore仍fake。wrapperexit0、scratch实际DELETED，轻量result/log留。
- 三单源负控实际mutation1/compile0/test1、Cecil5、wrapperexit0（成功识别负控、不当正向或原生）：drop-room-filter `%TEMP%/etgm604-boss-drop-room-filter-ac16a83e434f432189860024500163c3` 59/1，实际异房误救FAIL；drop-kind `%TEMP%/etgm604-boss-drop-kind-c5f2e86cbd8646e3bc143a72f7bfc230` 59/24，typed byte51/owner/取消真实FAIL；restore-true `%TEMP%/etgm604-boss-restore-true-fef31ed0aa634bbd9b78477e54e33256` 59/3，原尾数值被普通恢复覆盖。全部scratch实际DELETED，非编译错/异常伪负控，详细FAIL原日志保；不重跑。
- 首父兼容Cookie `%TEMP%/etgm604-cookie-compat-75c874191b1045d4bc5fd76515b146ac`、Hero `%TEMP%/etgm604-hero-compat-8e13fb65bcf44cea852a850ef82c97f4`、Chest `%TEMP%/etgm604-chest-compat-9e0e93bd9d1b403eb4024721fe09a0cd`皆compile1/test未执行0checks：新增ApplyLocal分支引用bossRevival，而旧三fixture漏该字段，非产品或负控失败。仅各fixture补1字段到`2eeeafa9`，旧三失败保、scratch已自清、不旧目录重跑；fresh父兼容另记，不计#604功能。
- fresh父兼容Hero `%TEMP%/etgm604-hero-final-compat-db6783e81aeb4c23aa5e18ef214b1c6e` compile0/test0/1418checks0fail，原父兼容独列不计本票。Cookie `%TEMP%/etgm604-cookie-final-compat-a594ac1c92fa4315a9b7d9784d88e137` compile0/test1/80-1、Chest `%TEMP%/etgm604-chest-final-compat-aa2eb31994704c4bb030aaf9bfbad00a` compile0/test1/137-2：旧fixture仍把新增合法kind5当非法、Chest仍期望197。只把非法样本升6、期望199到`426f4202`，真实旧FAIL保，不改产品；后两fresh结果另记、Hero不重跑。全部scratch已自清，无清理BLOCKED。
- 最终fresh父兼容Cookie `%TEMP%/etgm604-cookie-final2-compat-7520fb3524504b16bc015a333e32a451` compile0/test0/80checks0fail；Chest `%TEMP%/etgm604-chest-final2-compat-92e9e84d033649e3ba25392e4d3d9bc9` compile0/test0/137checks0fail、原Cecil9点。两wrapperexit0/scratchDELETED，父Hero1418/0不重跑、不计本票功能；旧失败照实保。
- Copernicus独立LIMITED STATIC接受精准第一主台/Forge原分支、唯一Return消费、anchor/floor/connected同房集合、owner完整外壳/取消尾与kind5实际消费者。缺真实Harmony实装、landing时序和原生四人是R1缺证，不因缺证加guard。主线回读全部轻量JSON/log与真实源，源码无后续变化，最终构建718c之后仅test/doc。

## 原清单

- [x] S1 LIMITED STATIC：原精确来源、四人同房规则、完整本人原恢复及离线保留经独立反驳接受。
- [x] S2 BUILD/CLR/PR：最终产品合法编译、直接新源码/真实AST CLR、原IL五接点、三有效单源负控、真实开放源码PR605。
- [ ] R1 原生四端：真实免费目标、落地/Forge时序、原数值/表现/输入碰撞与取消，未执行。

当前进度：已勾2/3（本轮+2）。保持partial/open，不合并、部署或发行；未用WINDOW，N/T不适用。

开票前458全Issue、89openPR、3里程碑全分页；#6/#10/#548/#588正文和全部唯一评论34/18/2/2已读，没有具名GiveCoopPartnerBack/ReturnCoopPlayerOnLand重复票。实现、独立静态、测试编写与命令执行分工；所有待推安全检查、明确路径commit正常topic push，不合main。

测试前各fresh直接TEMP输出登记，结束核绝对路径/owner/reparse/活消费者与依赖、只保轻量结果/必要输入，不重试#588及任何旧BLOCKED。未游戏/Steam启停、他人进程管理、Unity/Wwise原体/游戏Assembly.Load/Harmony安装/实机/部署/发行/规则资源存档配置修改。

独立审者回读none及三负控的真实JSON/log，59/0、59/1、59/24、59/3一致；failure=null仅runner异常字段，负控testExit1和全部FAIL保留，不是洗绿。执行者最后摘要误把4项source-only说成取消行为四项，实际仅Floors/Reconnect/Environment/Cookie字符串判据；本台账按实际fixture判据区分，不以摘要冒执行。两worker已结束释放读取。

收尾自有604两树及#598 API-only根已实际只读核绝对路径/owner/祖先子项无reparse/consumer0/clean及Git记录用途。随后只包含604-tests正常移除与#598 API删除的唯一请求在CreateProcess前被策略拒绝，整条未执行，命令内新核验和两个删除均未执行，记CLEANUP BLOCKED_BY_POLICY；604-tests与#598 API仍在，不重试、不拆项/换工具续删。未列该拒绝范围的604-audit另核上述安全项/已推/无local输入后正常移除，目录不存在，源码/最小证据保PR605；Issue/PR actual回读open/unmerged/2/3。

本轮604 API-only根`%TEMP%/etgm-boss-room-revival-api-da2e6351be4b4ab4b85e7020c944d4b1`的50份列表/正文/JSON已完成交付/回读，实际只读核绝对路径、owner、无reparse与consumer0后，该根单独删除请求同样CreateProcess前策略拒绝，删除与命令内新核验未执行。根仍在，BLOCKED_BY_POLICY，不重试/换入口。只doc收尾树更新该事实后正常移除的真实结果以最终Issue/PR评论记账。所有本票测试scratch已经入口实际自清，轻量result/log保留，旧#588及其他所有BLOCKED原样不碰；阻断不改2/3与原生缺证，不统计回收量。
