# #588 宝箱复活：四人单箱单目标

## 基线与范围

Issue [#588](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/588)，候选`fix/588-team-chest-revival`，协议197/0.197.0；首稿196，发PR前实时核#583/PR590已占196，主动顺延。建票时main为fe515614；创建独立树时另会话正常推进到9d86991f，正常本地纳入开放#579/PR584（含#548/PR553）作为个人原生恢复依赖。没有合并Gitea PR、推main、改他会话Boss文件或正式插件。源码与检查正在交付，R1原生未执行，不能以本文件存在代替实现/验收。

只裁决公共箱复活资格、唯一倒地目标和完整本人原生恢复；普通开箱付款前预约继续属于#10评论C-R1，不另造事务。#585/PR586出生无敌期HP回放、#576/PR578失败回放重排、#474/PR475传送器源箱退休各归原票，不借本票冒称修完。

## 八项判定

1. **原版行为**：wiki [Chests](https://enterthegungeon.wiki.gg/wiki/Chests)、[Co-op](https://enterthegungeon.wiki.gg/wiki/Co-op)作覆盖索引，本次raw均403，不造已读正文。事实`decompiled/Chest.cs:1145`普通NORMAL箱在本地两人仅一人活时用整箱换复活，:1150提前return不走DetermineContents/PresentItem；:839破箱无NORMAL限制，:1111故障箱有独立原复活/隐藏层加载分支。:965普通等0.7秒，破/故障不等；:969只在Primary/Secondary选唯一死人。
2. **单人/本地双人假设**：唯一另一人、共同箱体与本地两人拓扑。四进程每端Primary是本人，remote不是可直接复活的PlayerController。仅补消息仍不能决定三个死人救谁。
3. **多人破坏点**：全救或发箱奖均扩原经济；普通1HP/2甲替代会削掉原满血/Robot6甲。`Chest.cs:594`Initialize清single拓扑的static模式，:1909原变身实际挪箱，现当前位置ID/最近邻查找可能误认邻箱。只靠最新团队mode重放旧开/破箱，会在另一通道已结束复活时丢原coop外形或错误发垃圾。
4. **候选≤3**：A每箱一人、主机按箱底最近倒地者/等距小slot（采用）；A一箱全救（扩大复活数量）；D禁用（删除原玩法）。不修改数值/资产，不额外给奖。
5. **判定**：A公共箱消耗＋B单人恢复。恰好一名同层已连接存活者且有倒地目标，主机接纳时选定一个；原普通0.7秒、破/故障无延迟由owner保留，其他人不复活。选择与commit不拖到0.7秒末尾，不另建预约表；原箱音效仍按原等待。
6. **影响面**：新ChestRevival＋Environment/Lifecycle、父Cookie原CR适配器及取消入口。0x60原56B记录byte51 typed 3=普通箱、4=破/故障；header5=主机箱mode，header12=floor（原run范围不能把旧层模式套新层）。环境40B byte27 bit0=实际coop外形、bit1=原开/破箱复活分支，RAT不变形但可破箱复活，两者不可混作同一bool；普通复活开箱声也保原0.7秒。既有消息/长度不变，协议197拒混版本；未联机。
7. **可复核源码判据**：仅重定向Chest.Initialize/Open/OnBroken内GameType/living与故障GetOtherPlayer/IsGhost；不写全局GameType。原Configure/Spawn触发的变身完整IEnumerator、锁/阴影/hitbox/位置保留，按同一箱避免重复缓存原锁；变身前复用现冻结表固定Chest及Major身份，开箱请求/重放精确id，不再邻近替代。破箱资格在原OnBroken前存入已有环境state，client只消费原无奖分支，不自行选人。owner调用真实ResurrectFromChest外壳，捕获其唯一StartCoroutine并完整转发原CoopResurrectInternal，保彩纸八份、箱底(-.75,-.25)、原clip、isChest:true、FullHeal/Robot6/碰撞/输入；只改原CR的本地另一人/HUD适配。尾Restore(false)，真实owner无down报告才回Alive，普通救援不改。楼层/断线/重绑停止自有routine，表清前原owner停止变身、实际coop箱交原反变身恢复；不StopAll或清全场。
8. **R1待实机**：正常四人三倒一活、主客轮换、近/等距、普通/破/鼠/故障、原免钥匙/Mimic/Fuse/隐藏层、彩纸/动画/满血/Robot6甲、同箱identity、输入/碰撞尾、重复/新死亡/断连/换层。0.7秒及完成先后属STRICT，属性另列；本会话不启停游戏或Steam、不执行Unity/Wwise/游戏原体。未用WINDOW，N/T及采样间隔不适用。

## 族矩阵

| 死亡族机制 | 原源/现役归属 | 本轮处置 |
| --- | --- | --- |
| 团队倒地/救援/坑复位 | Lifecycle，#6/#413 | 保持，不重做原验收 |
| 友情饼最近单目标 | HealPlayerItem:31，#548/PR553 | 原生恢复依赖；兼容不计新产品 |
| Clone全灭回层 | ExtraLife:109，#521/PR526 | 已实际源码PR，不重跑 |
| GunSoul个人尸包/共享reset | PlayerController:4423，#558/PR561、#564/PR577 | 已实际源码PR，不重做 |
| Pig/Holy最后本人 | PlayerController:4466/:4846，#579/PR584 | 已实际源码PR，未原生 |
| 普通/破/故障宝箱复活 | Chest:839/:1111/:1145/:969 | 本票一个目标，不把三分支混成普通箱 |

## 验证与未验边界

- 第一PlanOnly：唯一合法PR417工具`etgm-414-audit/tools/build_review_candidate.ps1`、tool c9be5d38/tracked clean，SourceDirectory本票src；TEMP `etgm588-p417-plan-446e20f40f7d437d98fbb7db01f20d79`，392src/63PNG/18refs、exit0、cases.ran=false、scratch入口自清。不是编译或运行通过。
- 第一full：Euler独立执行同合法入口，TEMP `etgm588-p417-full-118879a16d3a42d690466f605ca865ff`，392src/63PNG/18refs、exit0/0error73warning、child waited/drained/EXITED、scratch已清/no Retain；此时未含后续ChestImmediate与IsGhost字段修正，不冒最后候选编译。最终编译、CLR/负控、独立STATIC与PR结果待实际执行回填。父Hero/Cookie fixture只增加Chest空fake兼容及非法kind改5，不能当本机制验证；环境旧fixture更新真实新签名，旧含哈希/共享build入口不执行。
- 独立Cecil只读发现`IsGhost`实际为字段（Open index38 ldfld），已把错误属性匹配修为FieldInfo/Ldfld；完整编译不会发现漏挂点。原外壳CoopResurrectInternal116/StartCoroutine117，声明MonoBehaviour(IEnumerator)，source adapter栈型相符。报告 `etgm588-cecil-d234d464cd534445ae1ffca67d1d40bb/cecil-facts.json`；早期摘要把Major非空/wood检查误列资格已指出撤回，不改变原范围。
- Pascal独立有限STATIC确认上述两挂点与接纳/floor/wipe主链，指出“停止主机”只停协程残留down层；已单点改清环境时仅本票活跃复活调用现役RestoreCoopPlayer(本人IsDead)，停自有routine并撤保护，已经满血保数值。未以STATIC冒Harmony安装/原动画时序或实机。
- 主线选择/时序修正来自实际代码路径：接纳时commit避免延迟后资格变化吞复活；已commit的host owner仍localDowned等待原动画，不再被全灭判定当新死人；普通恢复数值不替代原body。错误草稿修正不记原生失败或通过。

## 同步与清理

开场450全Issue（9页50/第10空）、82开放PR（50+32/第3空）、3里程碑全部页已读；#6/#10/#548/#579正文与全部唯一评论接续已核，#585补读正文/唯一评论，未发现重复四人箱选人票。所有旧BLOCKED目录不续删、不换入口；本轮仅新独占TEMP与588两自有树，local未materialize，不碰.codegraph/资源/存档/配置。待推提交安全检查、PR回读、票面进度与本轮自有清理按真实结果补记。
