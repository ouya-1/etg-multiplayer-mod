# #588 宝箱复活：四人单箱单目标

## 2026-11-11 当前组合

基线为已接受main `db138af4977556e8850708b22460fe3a9ff41b92`（PR776），正常合入原PR593 `1913f3b9`；产品候选`0a6174da`，夹具单行修复候选`dcfac2a8`，协议252/0.252.0。逐段保留#579/#548类型0/1/2、Vitals坠落位与8/16、Past gate，#745拒绝kind3/flags/watermark、#474精确源箱退休、#534 Rainbow及#766/#769；本票接入Chest3/4、生命header5模式/header12楼层与环境27双位，不带#604、Clone/GunSoul。夹具用当前两参接口与真实源箱查找/退休成员，非本票回放边界明确假体/不支持，不制造通过。

- 独立执行r1：完整444源/63PNG/18refs编译exit0、0错误73警告；Hero1428/0、Cookie80/0。Chest正控137/1、三负控137/3、115/14、137/7，均编译0/运行1；唯一共同失败为旧夹具`WireProtocol.Revision==197`，所以r1整体failed保留。独立Opus核真实产品252与原始日志后，只把版本期望改252，保断言、不回退协议。
- 新冻结`dcfac2a8`独立r2：Chest正控137/0，三单源负控137/2、115/13、137/6，编译均0、正运行0/负运行1、正常SUMMARY且命中各目标FAIL；wrapper0只表示正确检出回归。Cecil只读原IL送真实transpiler9接点，ClearEnvironment两项仅源绑定，不执行其原体。major-alive额外AST12/0，无CLR/原生运行。
- 两执行者和main实际Git diff确认r1至r2仅测试版本单行，src/tools/build输入为空；完整编译及Hero/Cookie采用r1来源，不称r2重跑、不将r1洗绿。`test_environment_terminal_replay.ps1`含已取消SHA/manifest入口，未运行，保BLOCKED；不以AST代其CLR结果。
- 独立静态有限支持精确源箱/退休、目标升序等距、一调用一提交、个人原恢复外壳与字段共存。原核验简报误加“同房”，另一独立核对原票、全部评论与原版源码后反驳该缺陷：原设计仅同层按箱底最近，不新增room guard。原生数值/动画/完整副作用仍缺证，不把静态当实机通过。

证据在本轮TEMP `etgm-triage-20261110/integrated-588-r1`、`integrated-588-r2`及`etgm588-integrated-{none,target-tie,byte51-drop,restore-true}-r2`；精确命令/超时/退出码见checks.json，旧记录不改。四r2结果清理报告`DELETED_SCRATCH_LIGHT_EVIDENCE_RETAINED`，执行者盘点仅compile/test/result轻量文件、无活消费者；main补读该盘点与结果，不冒独立重做ACL清理。当前产品DLL保留，旧拒绝及local不动。当前进度：已勾2/3（本轮+0），R1实机未验；未用WINDOW、未部署或发行。

## 基线与范围（以下为旧候选记录）

Issue [#588](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/588)，实际[PR593](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/593) open/unmerged，候选`fix/588-team-chest-revival`，协议197/0.197.0；首稿196，发PR前实时核#583/PR590已占196，主动顺延。建票时main为fe515614；创建独立树时另会话正常推进到9d86991f，正常本地纳入开放#579/PR584（含#548/PR553）作为个人原生恢复依赖。S1有限STATIC与S2真实源码PR/CLR/编译已交2/3（本轮+2），R1未原生；没有合Gitea PR、推main或改他人Boss文件/正式插件。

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
- 停止主机末核另发现原death链已设不可伤：HealthHaver:820→Die:876 `IsVulnerable=false`→FinalizeDeath:1314 OnDeath→PlayerController:3570注册Die→本prefix。因此本票取消时原FullHeal已完、clip尚未完仍不可伤。主线先质疑writer来源、实核后接受，在本票finally加原尾同值`IsVulnerable=true`，不改普通恢复数值，Pascal有限复核接受。没有为了理论可能加guard。
- 最后产品编译绑定73a17e8b（含9bb58e62单行取消尾）：Plan `etgm588-p417-plan-d69321435f6d44008d41c97f25368ea3`、full `etgm588-p417-full-79d640a98d9d46edad579d7e56d14744`，392/63/18、0error73warning/exit0，PID74772 waited/drained/EXITED，不Retain/scratch自清。中间1aa源full `etgm588-p417-full-6b60396222e14b5abd7caf1e0410e589`亦0/73但不代最后单行源。
- 新CLR首跑 `etgm588-chest-revival-cc29ae6254844b40a4017ad7a8a2e9e3` compile1，wholeProtocol引用ReliableTransactionReceiver而runner漏实际ReliableStream；未执行tests，不能算负控或产品失败。只补纯CLR原依赖，fresh重跑待结果，旧`OUTPUT_HAS_LIVE_CONSUMER`清理BLOCKED保留不续删。旧Cookie `etgm588-cookie-ea01b5df19074d0781eae5cd3116128e`/Hero `etgm588-hero-f95b2bcdac24416084699793f8ba4086`首兼容编译漏新Chest stub，0checks非产品验收，原脚本fixture归属待执行者核；同样清理BLOCKED不重试。
- 补依赖后none `etgm588-chest-revival-623878130ca84266853d080c3983640c` compile0/test1，99checks/4fail，未到Cecil（0sites）；full-down case只倒1/2/3漏主机0，邻箱10.01与10.0同原半格ID且fake registry留前段箱，导致精确回放误拿旧已开箱/后续空列表。只修fixture为全四槽倒地、每组清fake registry、邻箱10.5仍在旧2.5邻近半径但ID不同；不以此给产品增加理论guard。旧结果保留，cleanup BLOCKED不续删。独立STATIC关于9点只能描述源码路径，不能抢报已运行Cecil。
- 本票集成兼容回归（不当#588功能验收）：Cookie `etgm588-cookie-92eb406cf74d40fb8bfc86e642427d67` compile0/test0/80checks0fail；Hero `etgm588-hero-9f109d9a852541c68f63faadb52fec25` compile0/test0/1418checks0fail，真实原IL1276/六牺牲接点；均audit绝对runner、wrapper exit1仅cleanup `OUTPUT_HAS_LIVE_CONSUMER`，不续删旧输出，不把异常退出藏作全面成功。
- 修夹具fresh none `etgm588-chest-revival-7474823a7ec146c0b803d4db5f916cb7` 实际compile0/test0/137checks0fail，99真实Lifecycle/Environment/Vitals等成员AST投影＋完整ChestRevival直接编译＋完整Protocol/ReliableStream；真实CLR检查选人/接纳/生命包/原外壳调度/取消/环境两位/精确箱与冻结/Vitals完成。原Chest Initialize/Open/OnBroken及ResurrectFromChest的IL映射实际送产品transpiler，`NATIVE_BINDINGS coop=8 startCoroutine=1 total=9`，只metadata资格、不安装Harmony或执行原体。ClearEnvironmentState只是2项源码绑定；FullHeal/Robot6/彩纸/clip/碰撞/native变身/调度/transport均模型，不当原生。wrapper exit1仅cleanup BLOCKED，不续删；三单源负控待实际结果。
- 三单源负控已实际命中（各mutation1、compile0/test1、wrapper cleanup BLOCKED）：target-tie `etgm588-chest-neg-target-tie-162648738fab45e9bb5fd36a97143c04` 137/2，nearest与tie；byte51-drop `etgm588-chest-neg-byte51-drop-bdf72606322d47cdba1e05c4f1a5c59e` 35/5，编码/owner/重复四真实FAIL＋harness NullReference后未到Cecil；restore-true `etgm588-chest-neg-restore-true-82e779abc7f74468a33f6e713e73aebb` 137/6，原满血/6甲被普通tail覆盖。前后两组metadata9点亦到达，byte51不冒已到达。为了让故意丢kind后空routine不终止后续检查，只在已报告FAIL后continue，最后none/byte51另fresh补跑，旧35/5保留。
- 最终fixture none `etgm588-chest-final-none-14b547f8de2c4881a8bb193731c76a39` compile0/test0/137checks0fail；byte51 `etgm588-chest-final-byte51-drop-5b34f6e246c742398afd5cb35a3253fe` mutation1/compile0/test1/115checks13fail，不再harness异常，编码与四组owner/重复真正失败；两组都实际Cecil9点。另两负控不重跑，continue只在byte51失败后跳过空routine，独立STATIC确认没有隐藏已计FAIL。产品未变，不冒最终fixture又做了full或原生；所有wrapper仍cleanup BLOCKED。
- 正向137项中2项ClearEnvironment是字符串源码顺序，135项是产品CLR/metadata条件而非135项原生功能；真实外壳/彩纸/FullHeal/Robot6/clip/碰撞/native变身/场景/调度/transport仍fake，复活外壳fake直接调用adapter与Cecil挂点是两条独立路径，没有执行被Harmony改写的原方法。Pascal独立回读源/137结果可勾S1 LIMITED STATIC，R1不能勾。
- 主线选择/时序修正来自实际代码路径：接纳时commit避免延迟后资格变化吞复活；已commit的host owner仍localDowned等待原动画，不再被全灭判定当新死人；普通恢复数值不替代原body。错误草稿修正不记原生失败或通过。

## 同步与清理

开场450全Issue（9页50/第10空）、82开放PR（50+32/第3空）、3里程碑全部页已读；#6/#10/#548/#579正文与全部唯一评论接续已核，#585补读正文/唯一评论。收尾455全Issue（9页50/第10页5/第11空）、86开放PR（50+36/第3空），未发现重复四人箱选人票。主树main正常推进ce9c45f6仅他会话#116实机量具，本地HEAD=origin/main，不把其结果算本票。

首本票15路径498增38删（10src438增33删/Chest306），后单行取消尾使10src439增33删/Chest307；真实PR相对main首含正常Hero/Cookie依赖21路径、12src929增37删，不冒本票独立无依赖。新增测试与源变更明确路径提交，index与所有待推commit安全检查后正常topic推，不合main。当前进度：已勾2/3（本轮+2），只S1有限STATIC/S2源码PR与CLR/编译，R1未勾。未用WINDOW，N/T不适用。

全部旧保护拒绝不续删；本轮Cookie/Hero、首none/99fail/137none、三负控及finalnone/byte51的cleanup均因OUTPUT_HAS_LIVE_CONSUMER为BLOCKED，入口原声明未完成清理，保全部输入不换过滤/工具。PR417 PlanOnly/full各scratch真实自清、仅result轻量，Cecil目录只轻量报告。自有588两worktree/API已实际只读核绝对父路径、owner=OUYA-PC/17559、祖先/子项无reparse、consumer0、clean/已推、local不存在，三worker已退出释放读取。

随后包含正常移除588-tests与删除本轮API草稿根的唯一请求在CreateProcess前被策略拒绝，整条未执行；新核验与两个删除都没有执行，记CLEANUP BLOCKED_BY_POLICY，不重试、不拆项/换工具。588-tests与TEMP `etgm-chest-revival-api-f1dbff5637b6433884fd0843651a84ac`（已完成列表/正文/JSON，可再生）仍在，不能报已清。未包含在该拒绝范围的588-audit另核绝对路径、owner、祖先/子项无reparse、consumer0、clean/已推、无local输入后正常`git worktree remove`，路径已不存在，源码和最小证据保留在开放PR593。Issue/PR实际回读open/unmerged、2/3（本轮+2）。该阻断不改2/3或原生缺证，不触local/.codegraph/正式插件/资源/存档/配置，不统计回收量。
