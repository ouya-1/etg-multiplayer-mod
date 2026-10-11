# 2026-10-05 任务逐项关闭记录

用户要求：已确认修复的任务及时标记，不等待全部任务完成；后续测试发现其它已完成项也同步更新。
本记录区分原反馈修复、特定场景完成与扩展回归，不把一次五层或离线PASS当完整Goal完成。

## 蛇发女巫原反馈

LOG1004-01关闭依据是2026-10-05用户对冰下移动影像的实机确认，以及当前已存在的p95实现。
`src/EtgMultiplayerMeduziCrawl.cs`解析原生`crawlAnimator.sprite`，经
`src/EtgMultiplayerBossChildren.cs`的独立`$etgm-meduzi/crawl/`身份同步纯精灵，
专属材质保留原生`_ReflectionYOffset=1000f`，不启动客机伤害AI。
不是用普通影子、本体显示或Boss死亡替代此反馈。

历史`build/meduzi-crawl-20261004-120034-053/`为25检查／6变异PASS，
`nativeUnityExecution=false`；本次核对Meduzi实现、测试和runner哈希相同，
但BossChildren已发生相邻功能修改，不能称四个输入全部相同。
重新执行`build/meduzi-crawl-20261005-223053-034/`时baseline编译失败：
当前提取的BossChildSources已依赖BossStatuesIntroDoer、
BossStatueController.GetComponentInParent及GameObject，旧替身未定义。
此失败是离线夹具漂移，不伪报为产品回归或抹掉失败记录。
随后仅补`tests/MeduziCrawlTests.cs`的原生边界替身及
`tests/test_meduzi_crawl.ps1`提取前导的`using UnityEngine`；
`build/meduzi-crawl-20261005-223529-118/result.json`为25检查／6变异PASS，
`nativeUnityExecution=false`。产品未改，此结果仍不代替渲染／AI生命周期实机回归。

用户确认未附具体进程／构建哈希，不把它标成当前候选DLL的逐帧取证。
死亡、重建／重连边界仍明确保留在开放VIS-12／NET-01；原反馈不再标成“尚未修复”。

## 第36轮已完成的具体场景

运行：`build/real-play-20261005-222450-194/`。
两端、seed892748981、既定存档、Mainline＋WaterFixture、主屏960×540、
room镜头、glcore／single诊断配置。产品SHA256：
`C91660D280153FF007F6DD392BC36A2AEB3FA9EC25E8038318E65509C5D2EAE5`。
输入在启动前冻结；本次文档修改不追改冻结输入。

| 关闭项 | 实际证据 | 边界 |
| --- | --- | --- |
| LOG1005-07 | A／B `coop-rescue.tsv`：f1-host-postboss、death=1、clearBeforeRescue／committed／recovered=true；随后奖励完成，双方`boss-egress.tsv`从GatlingGullRoom05正常走到Exit_Room_Basic，刚体终点160.4375,210.5625，PASS。 | 不代关二／三层救援、改键、完整复活卡门反馈。 |
| LOG1005-09 | A／B `coop-sharing.tsv`两方向均PASS；net3／item208主→客，net4／item336客→主；shared／claimed／retired／senderUnchanged全部true。 | 当前种子自然奖励；其它布局及完整物品事务仍需回归，不是共享台座。 |
| LOG1005-10 | A／B `water-fixture.tsv`：ID796031808；位移2.75／2.5625；baseline／moved／animated／water／targetOut／controlBurning=true，controlWet=false。 | 目标采样点灭火，不证明整片火堆特效、客机主动踢桶或天然隐藏路线。 |

这些具体场景已完成，不因后续二层普通战斗失败而继续标成开放。
第36轮最终FAIL，四个所属进程已收尾，五个正式文件未变；完整失败、
性能／网络与存档审计见[专项记录](fullrun-coop-water-20261005.md)。
上述独立场景通过不等于整轮成功。
其余任务继续保留；后续出现相同缺陷的有效反例应重新打开对应条目并记录原因。

## 报告总账状态回归

`build/fullrun-coverage-test-20261005-224208-707/`为78检查／6变异PASS，
`nativeUnityExecution=false`。报告区分冻结总账CLOSED和本轮PASS／FAIL／未覆盖，
勾选不产生实机通过；关闭项的新反例仍在本轮报告FAIL。
当前83个稳定ID及顺序与第36轮冻结相同，4项关闭、79项开放。

## 第37轮后新增关闭WORLD-01

现在总账83项、5项关闭、78项开放；以上4／79是前次核验时点。
保留原ID／验收要求，不以未自动映射到任务的UNCOVERED报告否定已经存在的原始证据。

第36、37轮均发生主机Boss战原生倒地、客机战后原生救援；
`coop-rescue.tsv`匹配slot0、rescuer1、death1、committed／recovered=true。
两轮双端`boss-egress.tsv`均从GatlingGullRoom05（116,152）
正常到达Exit_Room_Basic（152,206），刚体终点分别160.4375,210.5625
和160.5,210.5625。第37轮双方`route-stages.tsv`world1电梯PASS，
随后A／B `realplay.log`第2909／3066行验证原生world2场景tt5，
第2924／3086行布局均为`268572BE 23 tt5 19602:9C1E955D`。

更直接的获救者连续通行记录在第37轮`A/player.log`：
第4930行phase5、第4967行phase0，均dead=false、ghost=false、AllInput；
Boss房非sealed，assemblyHeld=false，门无sealed／locked／keepBoss／subBlocker。
第5139行位置155.3,196.6，仍在Boss房；
第5148行房间已为Exit_Room_Basic，位置159.8,206.8，非dead／ghost、AllInput，
共用门仍无阻挡。不是仅凭“调用解封”推断通行。
读取现有夹具正常行走及电梯链路，无重连／强制开门／传送。

因此关闭WORLD-01原反馈。第36轮尚未加入100血规则也通过同一通行场景，
不能把第37轮回血当作卡门修复原因。
旧根因仍不强行归于快照归属修改；老国王门、战中救援、客机战后救援和其它
加载问题继续保留在各自原任务，遇到同类卡门新反例重新打开WORLD-01。
两轮均为同seed892748981、同产品C91660D2开头的glcore／single诊断配置，
不外推多种子、默认D3D11或完整Goal完成。

## 第38轮进行中关闭LOG1005-06

`build/real-play-20261005-234427-807/`双端`coop-rescue.tsv`：

| 场景 | target／rescuer／death | A／B最高进度 | committed／recovered／bossHit |
| --- | --- | --- | --- |
| f2-host-incombat，world2／tt5 | 0／1／2 | 2.984285／2.91611052 | 双端均true／true／true |
| f2-client-incombat，world2／tt5 | 1／0／1 | 2.99316216／2.94823575 | 双端均true／true／true |

两行downBosses=1、clearBeforeRescue=false，实际Boss伤害产生倒地，
原生持续交互提交后恢复控制，并由获救本人再次命中仍存活Boss。
不是仅观察远端恢复外观；双方随后实际离开MeduziRoom01到电梯房。

用户授权的夹具操作单独核验：
- A/realplay.log第4089行468.58秒：主机92.5降1，armor=0；
  第4185行476.65秒：获救主机1恢复100，armor=0。
- B/realplay.log第4660／4704行437.44／441.76秒：
  救主机的客机护盾开启／以committed撤销，HP均83、armor均0。
- B/realplay.log第4814行449.86秒：客机80.5降1；
  第4934行460.31秒：获救客机1恢复100，armor=0。
- A/realplay.log第4338／4385行486.65／491.17秒：
  救客机的主机护盾开启／以committed撤销，HP均98、armor均0。

双方秒数属于各自本地时钟，不直接跨端相减。盾仅保护施救者，
撤销后才进入后续恢复／开火验证；不修改产品3秒读条、移动／受伤中断，
不改护甲、敌人伤害／弹幕，不直接提交复活。
因此关闭此项，当前83项中6项关闭、77项开放。
第37轮无盾超时保留，不能由此声称无盾站位生存或全部Goal已通过；
本段记录时第38轮尚未完成，三层客机战后救援独立等待证据。

## 第38轮继续关闭LOG1005-08及LOG1003-06

以上6／77为前一核验时点。当前新增两项，83个原ID保持，8项关闭、75项开放。

### 三层客机战后救援

同轮双端`coop-rescue.tsv`的f3-client-postboss均PASS，world3／tt_mines，
target1、rescuer0、death2、downBosses1；进度A2.98177147／B2.91043878，
clearBeforeRescue／committed／recovered均true。客机没有提前复活，
主机完成TankTreader原生战斗后才施救。
A/realplay.log第7935／7938行784.04／787.80秒开启／提交后撤销护盾，
HP均70、armor均0。B/realplay.log第7639行687.69秒HP88降1，
第8190行756.95秒获救后1恢复100、armor=0。

双端`pedestal-route.tsv`world3均PASS：A net19/item38，B net20/item508，
实际展示、原生交互、唯一领取收据及退役后3秒库存稳定。
`boss-egress.tsv`world3均PASS；获救客机从TankTreaderRoom（11,100）
实际到Exit_Room_Basic（25,138），刚体终点33.5,142.5625。
因此关闭LOG1005-08，不外推多种子或未测故障恢复。

### 客机首领致死一击

第38轮A/player.log第812行将参与者00000000000000000000000000000002
绑定slot1。第4963行STATS-DEATH和第4966行STATS-ROOM-DEATH针对同一
GatlingGullRoom05／原生实例-77200，仅各出现一次，致死参与者均为该客机，
observed=true、boss=true、totalCredited=true。

核对本轮冻结及当前`src/EtgMultiplayerCombat.cs`哈希均为
63231D2299EC724DB8603E3FFD20D4EF0A983D016E40A8CF2677FCA109391B9B：
第622／628行绑定合法请求槽位并调用原生health.ApplyDamage；
第346行后缀进入NoteEnemyDeathCredit，第1043行起要求
observation.wasDead=false、health.IsDead=true且本敌尚未deathObserved，
不是仅按血条画面、最近一次全局伤害者或镜像隐藏判死。
原生房间死亡记录另要求该HealthHaver已死，且只记录一次。

主机A/combat.tsv从Boss入房到后续电梯，shots=158、hits=97未增加；
一层coop-rescue双端确认主机持续倒地至Boss原生死亡／清场，再由客机救起。
不存在主机补末枪。随后双端pedestal-route的world1均PASS，
A net4/item51、B net3/item208，原生展示／交互／唯一收据／退役后3秒库存稳定，
并双向共享、实际离房和换层。未强杀或直接派发奖励。
因此关闭LOG1003-06原反馈；其它Boss、老国王门、重连／竞争奖励不由此代关。

二层A／B施救截图`f2-client-incombat-rescuing.png`和
`f2-host-incombat-rescuing.png`已查看，960×540的姓名、读条及提示分层可见；
未覆盖全部分辨率／视口边缘／中断状态，LOG1005-11继续开放。

## 第42轮：LOG1004-02入口通行反馈关闭

`build/real-play-20261006-033639-273/`的A／B `fireplace-route.tsv`均为：
barrel-motion、fire-extinguished、switch、secret-passage四项PASS。
不是仅引用PASS文字：主审核对当前及本轮冻结的`RunFullRunFireplace`，
灭火要求本端FireObject inactive且GrateRigidbody disabled；
开关由客机在原生近距／最近交互目标通过后按原生交互键，
双端提交屏障后各自观察secret.IsOpen，未直接调用OpenDoor。
等待原生动画后，CombatRoute从外部走入目标，最终
FullRunBossExitArrived检查当前世界、实际CurrentRoom和刚体落点。

A/realplay.log第731～739行记录就位／提交及开关屏障，第869行进入
`Castle_Special_SewersEntrance_01`，第886行实际步行入室断言通过；
B对应第887～900、1057、1072行。终点A(35.9,92.2)、B(35.9,92.1)。
本轮客户端原生侧踢和北踢、主机身体停桶亦执行，未传送、强开门或改碰撞。
因此关闭原“一端能进、另一端不能进”的LOG1004-02，83项中9关闭、74开放。

原生入口查找随后以`FULLRUN native sewer entrance exists`失败，本轮整体FAIL，
尚未进入下水道；这不撤销已完成的同层暗门实际通行，也不把它扩展成下层加载。
完整移动破碎位置／水迹在LOG1003-04仍开放，单次保桶不替代其它布局回归。
产品9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC，
fixture BFBE667C565800344559F0A10F7FA3F8A4D8D8551B43D01ACB989BA60F048468，
冻结`build/combined-live-abbey-barrel-combat-20261006-033448-594/`；
后续总账关闭不追改本轮冻结中的8项关闭状态。

## 2026-10-06：用户确认水桶原反馈关闭

用户亲自测试后明确确认水桶问题已经修复，据此关闭LOG1003-04。
本次确认未附构建身份、种子或截图，不将这些字段补造为已知。
此前第40轮已有天然客机两次踢桶、主机原生停桶、双端实际位移与壁炉熄灭证据，
见`docs/normal-fullrun-fireplace-20261005.md`；第36／38轮受控桶为另一独立样本。

关闭范围是原“主机只看到原地炸开且火不灭”反馈。完整逐帧轨迹、其它布局、
破碎位置／水迹与重连仍列入下一批扩展回归，但不再作为拒绝关闭原反馈的理由。
壁炉开关距离拒绝、下水道两锁／加载和老国王不是本次用户确认的范围。
历史失败、冻结总账与上文当时仍开放的记载保持原样。

当前83项中10项关闭、73项开放。下一批按用户要求核对全部83项：
已关闭项同样回归；当前实现、已有验收、本批PASS／FAIL／未覆盖分开记录，
没有新反例不能只因本批未触发而重开，确认完成的项目及时写回总账。

## 2026-10-06：用户验收时间、翻桌方向和Meduzi奖励

用户明确说明此前测试时已经看到完成，以下三项直接关闭，无需重新测试：

- LOG1003-01：正常联机版本右上角系统时间。关闭任务，不删除或禁用时间功能。
- LOG1002-01：客机翻桌方向。
- LOG1005-04：蛇发女巫奖励及Item Pedestal缺失。

这是用户验收，不是本轮新增实机数据；未提供对应构建、种子或逐帧范围，
不补造这些字段。原LOG1004-01冰下移动影像继续关闭。独立无伤资格
LOG1003-05、通用恢复NET-01等开放范围仍保留，但不作为这三项关闭的前置。
本次要求覆盖上节“已关闭项同样回归”对这三项的安排，不再为其重复验收。

当前83项中13项关闭、70项开放（包含停止研究的SAFE-01）。
GOAL已整理为当前优先级、简明清单与证据入口；详细要求和旧状态在
`GOAL_HISTORY_2026-10-06_before_priority_cleanup.md`原样保留，
历史失败和冻结不追改。后续顺序为当前共享修正收尾、换层、Boss Rush同步专项。
