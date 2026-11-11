# #548 友情饼：四人单目标原满血复活

## 当前整合（2026-11-11）

基线PR743 `6db9c5fd`；组合受检`522d2976`，协议248 / 0.248.0。按授权通过检查后合入、关闭对应功能票；**当前进度：已勾2/3（本轮+0），R1实机未验**。旧独立PR553及以下历史失败保留，不把关闭当产品终验。

- 保真实412最近同层单目标、等距小slot、原满血复活桥与现0x60 fullRevive；与结算用时、Torch、尘效、NumberTwo共存。
- 五处旧反射调用补第五参false；receipt/ownership/active submit/authority只补切片的新类型/常量/未测端口。旧含哈希门runner本轮未执行，不能写通过。NumberTwo fixture补默认null的cookieRevivingPlayer，当前回归62/0（common54/0），不代表已测复活中该加成。
- 独立候选`45ea77f3`全产品434源compile0、0错误73警告；后续`abefcdab`只补authority测试接口。当前组合全产品440源/63PNG/18引用compile0、0错误73警告；徽标42/0与5项静态接线、版本0.248.0。
- 独立及当前组合CLR均80/0；nearest-tie 80/1、fullrevive-drop 57/25、ordinary-heal-tail 80/11，各compile0/test1、有正常终点/目标FAIL。codec负控少23条来自两fullTarget少14、四cancel少8、error-tail少1，不算通过；tail的Robot红项不是六甲丢失。
- Cookie整源及Lifecycle投影是真源码；Unity/native IEnumerator、HUD、物理、scheduler、active Submit、transport/broadcast/clock/statistics及合成IL为替身，不当真实Harmony装配、库存/VFX/Blank/镜头/input或四端复活通过。独立静态核验仅接受限定范围。

精确执行用指定PS7、禁profile的`%TEMP%\etgm-triage-20261110\scripts\check_integrated_440_548.ps1 -Lane build/models`，每lane一次；full180000ms/compile150s，其余120000ms。原argv/退出/日志在同TEMP根`integrated-440-548-{build,models}-r1/checks.json`；四模型结果在`%TEMP%\etgm548-integrated-{none,nearest-tie,fullrevive-drop,ordinary-heal-tail}-r1`。两lane受检前后522d2976、工作树clean。编译scratch、模型提取源/EXE已清，只保轻量日志/result及当前DLL；旧BLOCKED与local不动。未实机、部署、发行或WINDOW，N/T不适用。

## 原独立候选记录

基线 `cb449b38` / 协议151；独立187 / `0.187.0`、原PR553。以下是2026-11-06原始实现、执行及阻断记录；当时不合并的状态不覆盖上面的当前处置。

## 八项判定

1. 原版：wiki [Friendship Cookie](https://enterthegungeon.wiki.gg/wiki/Friendship_Cookie) raw HTTP200只作覆盖索引。事实 `decompiled/HealPlayerItem.cs:31/:86/:91`仅Primary/Secondary与唯一GetOtherPlayer，调用ResurrectFromBossKill。`PlayerItem.cs:299/:329/:338`先资格、效果、再一份消耗。
2. 假设：本地双人只有唯一另一个真PlayerController。四端只有本人Primary和remote镜像，同步即使完美也不能自动决定一次救哪一人。
3. 破坏：救全队扩原一次一人，照普通救援复活变1HP/2甲；对主机remote镜像调原native既不是真身体，也依赖单一伙伴/HUD拓扑。
4. 候选≤3：A救全部倒地者会扩大一件效果；B主机选当前最近同层倒地队友、等距较小slot，需原life带完整复活类型；D禁用删原co-op内容并需拒绝提示。
5. 推荐B：保原一次一人和原数值，可由独立屏幕解释。复用连接、本层、1.5秒位置合同；不加普通救援2.5半径，允许本层异房。资格时无候选不消耗；host执行时已无候选沿现active终态unknown、不退款，不新增竞争补偿框架。
6. 影响：五src，新Cookie129行；复用profile12及0x60原reserved byte51为typed `fullRevive`，布局/opcode不变但业务需revision187。原state的death/身份/层门、ACK与手动提交去重不另造一套。无新存档、资源、registry、锁或guard。
7. 静态：真实412与单目标nearest/tie；host/client同一提交，原协程全部yield与tail；fullRevive跨Committed/Recovering/Alive保留、新death/普通救援/换层清。两GetOtherPlayer及一ReenableCoopPlayerUI调用点定向适配本人，其它原调用透传。正常换层/退会取消仅自己的IEnumerator。
8. 待实机：正常拾412/使用一份；主客互换、第三端、多倒地者、满血/Robot6甲、异房、原库存/VFX/Blank/clip/镜头/输入与普通救援先后；包丢/重传、新death/换层不重播。全未执行，时间敏感STRICT，其它分列；未用WINDOW，N/T不适用。

## 实物及原生事实

只读UnityPy1.25.4扫描brave_resources_001/shared_auto_001/shared_auto_002，FriendshipCookie唯一本包HealPlayerItem+DoesRevive实物：id412、pathID `-4849233481942162391`，CAB `CAB-a8f24eb0ea0aa32d916e54aecc3fb639`；heal0、both0、revive1、orange0、synergy0、tempBuff0、consumable1、uses1、drop1。首次external unity default resources解析失败保留；改定向同包script读取得到事实，不写资源、不执行对象，不猜测试447。

`PlayerController.cs:2495`原CoopResurrectInternal：ForceBlank(5,.5,silent、非破墙/物)，GhostRevive与原0.75秒，FullHeal，Robot6甲、clip、渲染/碰撞/输入和stats。`HealthHaver.cs:502`FullHeal写AdjustedMaxHealth，不处理甲。只读Cecil先核MoveNext零异常块、ForceBlank1/FullHeal1/GetOtherPlayer2/RecalculateStats2，不执行factory或Unity方法体。

## 实现与真实适配点

当前 `IsManagedActiveProfile`普通heal明确excludeDoesRevive，本票仅412接profile12，不泛化所有复活道具。host直接执行，client SubmitActiveProfile沿既有ordinal/答案；applied=false实际进入ReportActiveItemUnknown，不误称reject或成功。目标所属端消费life恢复，不以active结果在全队重放身体。

目标跑真正native IEnumerator，前置复用坑安全/状态层，完整MoveNext/Current直到tail后RestoreCoopPlayer(false)，不以普通1HP再覆盖FullHeal。原GetOtherPlayer单人返回null：仅本次cookie目标scope把两stats调用的other映射本人，不全局替GameManager。原TransitionToGhostUI空体不新增适配；ReenableCoopPlayerUI对Primary会亮ammo1，已仅本cookie改本人ammo0/item0，保其它native透传。

BeginHostFloor→PrepareCoopFloorLoad和正常退出→ResetLocalSessionState→ResetCoopSession可打断native暂停/clip；原没有等待此新增协程的屏障。保存本次IEnumerator，在既有Restore入口StopCoroutine/Dispose仅此枚举器；成功tail先清handle再Restore，finally清scope、revivepause、IsCurrentlyCoopReviving及公开ClearDeadFlags，不新增epoch/取消helper/StopAll。原ClearDeadFlags只有AllInput及queued标志清除。换层取消仍原carry恢复，不编造cookie完成或退款。

## 族矩阵与去重

| 机制 | 原生/现役 | 归属 |
| --- | --- | --- |
| 团队倒地/救援/全灭 | PlayerController:4458；Lifecycle:206/1226 | #6/#413/#501既有，不重做 |
| 友情饼原满血单目标 | HealPlayerItem:31/86；PlayerController:2529 | #548，B |
| 坑与状态层 | CoopResurrectInternal:2566；Lifecycle:790 | #413现役复用，不改永久属性 |
| Ghost探索/恢复 | PlayerController:4664；#501/PR507 | 已真PR，原生未验 |
| Clone全灭回层 | ExtraLifeItem:109；#521/PR526 | 已交2/3，不重跑 |
| GunSoul/Bonfire整层Reset | PlayerController:4413；Dungeon:1652 | 另项未选，不交空骨架 |
| Pig/Junkan牺牲 | PlayerController:4846/5052 | nativeDie边界，须先分纯恢复/同步，不凑票 |

本轮刷新至432 Issue（9页末32、10空）、64开放PR（50+14、3空）、3里程碑（2空）已读；main仍cb449b38，PR550已占186，本候选187只在自有树。相关#6/#413/#486/#501/#521正文及34/8/2/1/3唯一评论此前全读，本轮#548/#547亦全读。评论API忽略分页时按唯一id核，不把同一评论复读当新评论。未见cookie独立新规则重复。

## 验证与收尾

合法PR417 PlanOnly已真实exit0，390src/63PNG/18refs，未调用编译器，scratch清DELETED，仅result.json留存。路径：`%TEMP%\etgm548-p417-plan-5c8306889d164c9aa8da376f97236758`。首次PTY在工具执行前系统拒绝，后非PTY正常单次执行，不称第一次已运行。

首次full真实exit1，生命周期774处未限定IEnumerator被泛型namespace解析成CS0305；8warning、1error，进程EXITED/waited/drained，scratch清DELETED，无DLL。仅result.json留存 `%TEMP%\etgm548-p417-build-576b9c1a69824d0082ad394e870105a1`，不补造已清编译日志的warning正文。Pascal独立STATIC同样指出该实错，主线已只改为System.Collections.IEnumerator。修后新full真实exit0、390src/63PNG/18refs、0error/73warning，EXITED/waited/drained、scratch/DLL清DELETED；新result在 `%TEMP%\etgm548-p417-build-r2-c8c9ebd68b884e6890ce4ebd1fa2be35`。旧失败保留，编译不代CLR/原生。

Herschel测试草稿被主线静态拒：写build、身份/字节统计、静态成员实例调用、fake原生顺序错误。其擅自误跑09:19:39旧baseline compile1/testnull，CS0509/CS0701/多个重复定义；旧TEMP `etgm-548-cookie-20261106-091939-550-1f0551e3` 与其测试树build/friendship-cookie-clr/20261106-091939-550已删，缺owner/consumer等清理核、日志不再在。仅worker报告，不采用为测试证据、不补造或重跑；不能声称从未写build。未执行游戏/Unity/Wwise或Assembly.Load。

主线弃该草稿，在audit树写504行fixture/157行runner：完整Cookie直接编译，Lifecycle和真实ActiveHealPrefix按AST投影，全部fake边界单列，不复制产品选人/codec算法。普通恢复1HP/2甲、原native三阶段/Blank/VFX/clip/HUD与传输都是明确替身，不能称原生效果验收。

主线runner首轮正向在AST过滤时PS续行把-and识作命令，compile/test均null、members0，无CLR方法执行；cleanup又因null表达式BLOCKED，只有result.json留在 `%TEMP%\etgm548-clr-current-b16d295e4c86483a8f350e10fc04fd0d`。不续清或换入口，旧失败保留；已只修3处operator行尾，修后另fresh目录运行，不称parser0错误代表行为通过。

正向r2实际完成54名称投影，但csc缺System.Core引用使HashSet CS0246，compile1/testnull；日志和result主线实读。cleanup因活消费者BLOCKED，原ProductMembers保留 `%TEMP%\etgm548-clr-current-r2-8daed156042d48cd8e8b78d45ee7f7ce`，不再清/改消费者过滤。r3缺System ISet引用，compile1/testnull、scratch自清 `%TEMP%\etgm548-clr-current-r3-b787baaba3004df58d211fa09c4da2bc`。仅补.NET System/System.Core参考，不改产品。

修后正向r4真实compile0/test0，`SUMMARY checks=80 failures=0 nativeUnityExecution=false`，主线实读日志；路径 `%TEMP%\etgm548-clr-current-r4-d2ec6c73a9f4427fb066b6105ff4b544`。17warning都是fake未赋/未用字段。清理继续既有严格消费者检查，没有删除旧BLOCKED或改过滤来通过。

| 模式 | TEMP目录 | compile/test exit | checks/failures | 意义 |
| --- | --- | --- | --- | --- |
| nearest-tie | etgm548-clr-nearest-d821554e7e91465c8de0f23d4bfd3017 | 0/1 | 80/1 | 原>=改>一处，真实等距小slot失败 |
| fullrevive-drop | etgm548-clr-codec-bdbee30d3855414abc92f7444ce2fd51 | 0/1 | 57/25 | byte51丢标记一处，codec及完整恢复连带失败 |
| ordinary-heal-tail | etgm548-clr-tail-f1d0936fa9cd44619605c070c3f2a801 | 0/1 | 80/11 | false改true一处，真实full值被1HP尾覆盖 |

三个负控各mutations1、script exit0只表示抓到预期test1，不能写测试全部通过。Arendt独立执行/真实wait/drain，主线回读四JSON与所有test.log；正向及三负控scratch/exe均自清，仅JSON/compile.log/test.log。未执行任何Unity/Wwise/原生或真实网络方法体，假native值和HDR/VFX/Blank作用只是明确边界。

Pascal独立回读四份留存JSON/test.log与合法full-r2result，80/0、80/1、57/25、80/11及390src/73warning相合，无矛盾；撤回“Cookie未完整编译/fixture自定CoopLife”误读。完整Cookie直接csc、CoopLife实际Lifecycle投影，依赖全产品另由PR417资格验证；S1 LIMITED STATIC与S2 fake/build分列，R1 native unverified。

Cecil复核实际状态机 `<CoopResurrectInternal>c__Iterator2.MoveNext` 366 IL/零异常块/零参数；GetOtherPlayer两点0x049C/0x04B1，ReenableUI一点0x01CA，Blank0x0069、首Stats0x01E2、FullHeal0x023A、Robot甲writer0x0260、末Stats0x04B8。真实次序Blank→UI→首Stats→Heal→末双other/stats；执行者早期总结把首Stats与Heal倒置已撤。`PlayableCharacters.Robot=2`，唯一set_Armor前const6；“Robot6”是六甲措辞不是类型，早期类型搜索MISSING不当行为缺证。ClearDeadFlags 7IL/AllInput0+queued=false/base资格true、Use一次numberOfUses-1已只读核，不执行游戏。

Pascal先报“缺life/vitals默认down”与实际TryGet&&flag不符，不按误报加guard；后复核真实楼层/退会取消、slot释放删除life、原空TransitionToGhostUI与HUD定向，最小方案在限定类型后S1有限STATIC接受，不新增epoch/fallback。静态不代运行。

本轮自有etgm-548-tests与etgm-548-audit已核绝对路径、owner/祖先/子树reparse及实际消费者后正常worktree remove，实核不存在；未采用草稿不作验证，正式源码/测试均在PR553。main仍cb449b38，主题同步不冒称合main。

API根 `%TEMP%\etgm-cookie-api-714ea1158b76481e9be9e5c9b7303b86` 的本轮一次清理在CreateProcess前被策略拒，命令内路径/owner/消费者检查也未运行；保持BLOCKED、不拆项/换入口/续删。六JSON是已交请求草稿、不含凭据；独立final-cleanup JSON仍为最后票面修订输入，不声称已清。新建仅文档的etgm-548-docs稀疏树补记该实际阻断，不运行任何旧测试；推文档并核head后正常remove。

所有旧BLOCKED不重试；不触local/正式插件/游戏资源/存档/配置/.codegraph。仅保最小轻量证据，不统计回收量、没有后台上传/同步保证。
