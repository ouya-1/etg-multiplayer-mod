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

当前进度：已勾0/3（本轮+0）。产品已写，独立STATIC、合法PR417 PlanOnly/full、完整新产品/真实AST CLR与原Cecil/有效负控待实际完成，真实源码PR随后填；不以写代码或建票当验收。候选不包含已证伪#598的44行，#598已撤并保0/3纠错，不算新产品。

首产品`fb3aa982`已安全检查并正常推PR605，12本票路径、11src215增9删/新Boss179行（PR还含合法父依赖）。Planck独立唯一合法PR417工具c9be5d38：Plan `%TEMP%/etgm604-plan-37893a544fd14cdc929be5c2b1305fb7`、full `%TEMP%/etgm604-full-5273da26daac41339b9b0272a381dfa2`，393src/63PNG/18refs，Plan exit0未compiler/full0error73warning exit0、PID73504 waited/drained/EXITED、noRetain、scratch实际DELETED，只result。这仅编译资格，不是最终CLR/原生验收。

后续主线实际核取消原CR：PlayerController:2502/:2503设IsCurrentlyCoopReviving和revivepause，:2511/:2512尾撤；ClearDeadFlags:5106只AllInput/queuedAnimation，不清上述两项。故在本票finally新增两原tail写入，取消原0.75秒期间也不留输入锁/flag。这是实际可达取消来源而非理论guard；首full不冒已验证这两行，最终源另fresh编译与CLR。原失败/首成功结果均保留。

开票前458全Issue、89openPR、3里程碑全分页；#6/#10/#548/#588正文和全部唯一评论34/18/2/2已读，没有具名GiveCoopPartnerBack/ReturnCoopPlayerOnLand重复票。实现、独立静态、测试编写与命令执行分工；所有待推安全检查、明确路径commit正常topic push，不合main。

测试前各fresh直接TEMP输出登记，结束核绝对路径/owner/reparse/活消费者与依赖、只保轻量结果/必要输入，不重试#588及任何旧BLOCKED。未游戏/Steam启停、他人进程管理、Unity/Wwise原体/游戏Assembly.Load/Harmony安装/实机/部署/发行/规则资源存档配置修改。
