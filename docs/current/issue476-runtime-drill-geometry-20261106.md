# #476：旧草稿补运行期空间实际产品

日期：2026-11-06；[Issue476](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/476) / [PR477](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/477)。本轮是原PR的第一片产品，不另开重复同步票。**当前进度：已勾0/4（本轮+0）**；S1/S2要求房块、源箱、实际参与者、波次和返还完整链路，不能因房容器存在就勾完成。

## 先纠正“有PR即有实现”

独立只读审查核实际topic diff、实时正文及评论：#457原纯文档PR461已补真实22个src，当前1/3，精确碰撞几何/原生启动终止及四端仍未验；#458原纯文档PR462已补真实9个src，当前2/3，四端原生未验。大白话：#457管“四个人分房时，每个挑战属于哪间房、哪些人”，#458管“有人翻滚触发挑战加速时，全队到底用哪个世界钟”。两者已有实现，不能把未实机说成没源码，也不能把近似Contact说成测得原生CollisionData。

| 旧票/PR | 本轮核实的产品状态 | 处置 |
|---|---|---|
| #464/PR479 | 四src净增210；供品共享配方、本人旧档、新供品、完成清零已实现 | 旧C文档“未实现”句过期；2/4，持久化未验，不重复写 |
| #470/PR472 | 一个src增15；只老者走原生合作拒赠 | 2/3，真实FSM/UI未验，不补理论guard |
| #466/PR468 | src=0，明确仅S0设计；后续S2/S3/S1/S4/S5已分别有开放实现 | 设计PR不是产品PR，也不把阶段实现塞回S0冒充 |
| #476/PR477 | 旧96fc7733只有tests/tools198行，src=0、三条已知文本红例 | 本轮实际补产品；旧0/4和旧红例保留，不能修checker冒充修产品 |
| #598/PR600 | 曾加44行，独立证明正常四端已读本人后全撤 | REFUTED、0/3；不为了“交源码”留下无收益代码 |

## 输入独占族覆盖矩阵

本轮先按原源码核正常四端：每进程自己的PrimaryPlayer是本人，不是所有端都等于主机；远端玩家弹是纯展示，不执行观察者输入。没有确认需要新规则的输入候选，不为凑3–6张新票改正常玩法。以下12项仅覆盖审计，不是功能完成分母。

| 机制 | 原版行为/只读锚点 | 假设与实际src/既有票 | 本轮判定 |
|---|---|---|---|
| 本人翻滚 | `decompiled/PlayerController.cs:7032`/`:7218`按本PlayerIDX读输入 | `src/EtgMultiplayerLifecycle.cs:1398`本人生命周期；世界加速另#458 | B本人原输入；基础动作表现/延迟属同步，不新增规则 |
| 鼠标/手柄瞄点 | `PlayerController.cs:6693`/`:8108`，鼠标经本端相机 | `EtgMultiplayerBackgroundInputGuard.cs:98`保失焦瞄点；各进程独立本人 | B本人原瞄点；不向各端重映射同一鼠标 |
| RC Rocket/Nikita持续制导 | `InputGuidedProjectile.cs:22`/`:24`读Owner的IDX/Aim | `EtgMultiplayerPlayerShots.cs:224`/`:373`捕获本人；远端纯展示。旧#40→#373 | B真实射手决定轨迹；不是观察者控制，没有新语义票 |
| Remote Bullets | `GuidedBulletsPassiveItem.cs:21`/`:41`/`:49`/`:57`订阅本人枪并读本人输入 | 同上述0x77/0x78，无远端原Move；wiki绑定真实530/GuidedBulletsPassiveItem | B沿本人；表现覆盖另#373/#374，不据无专用hook判没实现 |
| Cog/Rad主动装填 | `CogOfBattleItem.cs:19`/`:35`，`Gun.cs:3228`/`:4863`分本地Primary/Secondary | 四端各自本地Primary，观察端不跑射手Gun/Reload；武器展示#374 | B本人装填时机/增益；静态字段每进程独立，不因static另造全队规则 |
| Shield of the Maiden | `ActiveShieldItem.cs:33`/`:36`/`:127`仅锁user，roll/attack结束 | `ActiveEffects.cs:963`报告主机阻挡窗口并保本人原body | B本人输入锁；剩余shield表现/窗口精度沿现同步，不以原生7秒默认冒prefab |
| Knife Shield投掷 | `KnifeShieldItem.cs:35`/`:76`，`KnifeShieldEffect.cs:120`读m_player瞄点 | 物品实例各持有者独立；主动召唤/碰撞表现沿#7/#13/#14 | B本人原对象/第二次使用；未证完整同步，不据缺专门分支改玩法 |
| C4二次引爆 | `RemoteMineItem.cs:9`/`:50`只引爆本实例m_extantEffect | World/ActiveEffects未给本票完整专用链；爆炸已有通道不能代证引爆完成 | B本人引爆自己的雷，纯同步移交；不变成全队所有雷同时炸 |
| Grappling Hook | `GrappleModule.cs:47`/`:126`用user瞄点，`:68`仅还本人输入 | 没有本票完整远端Grapple副作用证据；归#7/#14既有主动世界链 | B本人移动；抢同一商店货位仍#10，不另造输入规则 |
| 矿车转向 | `MineCartController.cs:596`仅occupation rider读输入 | `EtgMultiplayerMineCart.cs:1263`驾驶者原生、乘员无移动；席位补车现役 | 沿既有唯一驾驶判定，不重复重做 |
| F救援/交互 | `PlayerController`本PlayerIDX输入；按住/按下区别保留 | `Lifecycle.cs:984`/`:1012`/`:1055`按住救援、原交互压下分流 | 沿已实现最近同房目标，不新增全局输入锁 |
| 长按选枪/ESC | `GameUIRoot.cs:1377`UI慢钟，`GameManager.cs:2263`暂停 | #420/PR428个人选枪、#419/PR427个人菜单已写源码 | B现有候选，静态/编译非四端输入相位通过 |

Punchout不是漏项：#95/#96实时票面明确2026-11-06用户要求多人玩法暂缓，本轮不定新规则、不改其产品/票面。独立视口消费者#415/#421/#485、原桌技时间T08→#8、翻桌错owner#502与普通微清弹#591也不重新开票。

wiki仅索引：Remote Bullets、Cog of Battle、C4、Drill、Knife Shield、Shield of the Maiden、Grappling Hook、Co-op正文经Jina Reader实际200；wiki.gg与Fandom raw均403，未声称读raw。`Remote_Mine`/`Nikita`虽200却无正文，另实际读C4及RC_Rocket（准星制导、Metal Gear Nikita参照）；`Dodge_Roll`是开发商页，另实际读`Dodge_Roll_(Move)`动作页，不张冠李戴。Remote Bullets原文“按准星/方向键弯弹”、Cog原文“再按fire/reload成功装填”、C4原文“第二次使用引爆已放的雷”；以具名原方法为行为事实。Knife Shield源码默认5刀/5伤与wiki8刀/30伤、Maiden源码默认7秒与wiki4秒不是已核prefab冲突，不以默认值改原数量/持续期。

## 规则、基线与实际实现

采用A共享世界空间，原生个人资格/冷却保持B。旧PR产品基线755aeb62与96fc7733失败报告不改写；本轮实现起点a85e7a4e，是96fc7733正常本地纳入main54c65059后的隔离topic。没有Gitea合PR、main push或主树切分支。当前正式发行仍0.151.0，本票候选**0.200.0/协议200**避开放197/198/199，新增**0xF8，floor，Event/ReliableNoNagle，36B**。

原版：`PaydayDrillItem.cs:277`fallback AddRuntimeRoom，`:372`seamless RuntimeDuplicateChunk；后者源basePosition不是目标origin。`Dungeon.cs:2031`/`:2289`按本端data.Width算目标；`:2034`/`:2292`实际扩cellData，`:2082`/`:2321`加入data.rooms，`:2083`/`:2322`造RuntimeTileMap。四端原样各建无法定义同一个世界房，需要主机给唯一目标坐标。另选“各自原流程”会产生不同房/箱/波次，不选禁用/无偿开箱，因为删玩法或跳原战斗；采用复用原生最小结果链，无存档写入、UI资产或数值改写，旧151不能混连200。

实际两新产品文件，公共六处必要接线：
- `src/EtgMultiplayerDrillRooms.cs`在两真实transition工厂外包原IEnumerator；每次Step只把Item/Source/Operation放入作用域，finally恢复。**构造返回postfix立即发创建事件**，不是第一次yield后才发，原host后续搬箱/warp/波次不复制、不提前跳过。
- 实际`Dungeon.RuntimeDuplicateChunk`/`AddRuntimeRoom`保原source参数和整个原body，只改目的IntVector2构造及CellData泛型resize调用的operand；真实目的构造是`call .ctor(ref this,int,int)`，以`DrillInitializeDestination(ref IntVector2,int,int)`同栈void替换。replay作用域给hostOrigin，resize只增不截旧宽/高、保原cell对象；不是把host目标当复制来源，不建立新身份guard。
- 客机一次边界Valid，内部Read→typed sorted队列；每Tick消费下一个实际序号，只在原生调用成功后advance，重复不重建。先真实原source房解析，源缺失保队列不伪造容器。创建后设置原CompletelyPreventLeaving和Pathfinder区域，原生方法自己造cell、RoomHandler、tilemap、遮挡/光源。
- 主机实际ExpandRoom/ShrinkRoom结束后发事实；客机只调用同一真实方法，不跑transition/HandleCombatWaves、不抽敌人或制造胜利。Expand会消费原本地灰尘RNG、音效/遮挡，这是明确C本地表现，不能说“没有任何RNG/副作用”。
- `ActiveEffects`安装，`Mod`完整包边界和host→client分派，`World`白名单，`TransportPolicy`可靠事件，`Rooms`在房观察之前消费并在现ClearNetworkRooms清本片状态。没新try/catch、理论兜底、哈希/manifest或无意义helper。

## 本片未完成的根因

只有空间容器和扩缩；没有源箱稳定关联/移动/交互/解锁返还、实际参与者入场/各自返程、客机发起主机执行、晚加入/恢复本层已经发生的创建历史，以及原生视觉RNG跨端一致证据。首次构造后网络延迟仍存在，不能把“before host warp发了包”当“客机已在warp前创建”。这些都不由这次编译、fake or Cecil补造；S1/S2/R1/R2原判据完全不缩小，保持0/4。

## 验证与独立职责

实现由主线程；tests新用例由Zeno隔离编写；Laplace独立执行；Bernoulli只读STATIC，不能互相当原生。旧固定成员文本7项4正3红及资源10/0不重跑、不改结果。

| 阶段 | 实际结果 | 范围 |
|---|---|---|
| 首PlanOnly | exit0，391src/63PNG/18引用 | 仅输入/PS AST规则，compiler ran=false |
| 首完整编译 | exit0、0error/73既有warning；PID78600 EXITED/waited/drained | using Pathfinding已在full启动前补；无保留DLL，scratch自清 |
| 首定向CLR原测试 | compile0/test1，37checks/5fail；4挂点FAIL+1替身异常 | 原生value-type构造是call，初稿误匹配newobj；剩余构造也误改。fake把全局Payday类放Dungeonator并漏继承方法，是另一个harness异常，不当第5个产品缺陷 |
| 首定向编译race | compile1、未执行test | writer同时已改fake接口，旧product没有新函数；只有编译失败，不作产品运行失败 |
| 最终产品b2ef4d28 Plan/full | exit0、391src/63PNG/18引用、0error/73warning；PID72300 EXITED/waited/drained | 355432a7只有tests新增，产品不变，noRetain/scratch自清 |
| 355432a7正向 | 两compile0/Cecil0/CLR0，元数据48/0、CLR96/0 | 实际真两newsrc完整直编，其余native/Harmony/网络/副作用fake；不是原生 |
| 355432a7 drop-origin | compile0/Cecil48/0、CLR74/3 | 两项真实断言红+后续IndexOutOfRange；负控证据不完整，不能只用退出1叫成功 |
| 355432a7 drop-step-order | compile0/Cecil48/0、CLR69/8 | 七项真实断言红+后续NullReference；负控证据不完整 |
| 2c425aae正向 | 两compile0/Cecil48/0/CLR96/0，runner0 | 最终有限离线检查，非原生 |
| 2c425aae drop-origin | 两compile0/Cecil48/0/CLR96/4，runtime1/runner0 | 四项真实FAIL，无unexpectedException，负控有效 |
| 2c425aae drop-step-order | 两compile0/Cecil48/0/CLR96/16，runtime1/runner0 | 十六项真实FAIL，无unexpectedException，负控有效 |
| writer预编译/只读Cecil | f1e40096 compile-only及MetadataOnly48/48 | writer自行预检，不是独立执行或原生；原始输出已回读 |
| 独立STATIC | 修后b2ef产品本片接受，2c测试delta亦接受 | 不代编译/原生，不勾原S1/S2 |

合法工具只用`etgm-414-audit/tools/build_review_candidate.ps1`，tool c9be5d38，直接SourceDirectory指本票src，先PlanOnly再full，fresh直接TEMP，默认不Retain；不用main旧哈希/local入口。首输出根：`%TEMP%/etgm476-geometry-plan-55aa03b77f5c4da7b053ce00fd79dedb`、`etgm476-geometry-full-85ff5670e7b84f59b8a8b439b1249ebd`，实际result原件已主线程回读，每根只轻量result.json。

首actual产品07d5b257完整编译但挂点错误，四红根`etgm476-origin-red-84aae2823182430b836915f95418d3d9`；race根`etgm476-origin-red-a8ad9c8752df42df8c2a9d92b6ba383a`。没有把文件缺失/编译错当负控成功。产品修正8f19e08c只改真实call/void-ref栈，原DrillDestinationOrigin单用helper已删；修后完整编译/CLR/Cecil另跑，不拿首编译绿覆盖新源。旧结果与失败保留。

8f19修后Plan/full实际391/63/18、0error/73warning、PID82560 EXITED/waited/drained；输出`etgm476-geometry-plan-4eec90bef4754927a5207dd83ae020fd`/`etgm476-geometry-full-42a9f0af634a4b2aa30f36090c8b3e6e`。执行者重复同源Plan/full另生成`etgm476-final-plan-162e1a1bb4594fd8b689d95fa5f35bc1`/`etgm476-final-full-b4caa4be3b4d47c8a9c77147f6def0d5`；重复不计新功能/验收，未再要求相同源重跑。独立STATIC随后确证Duplicate仍误用客机source.area.dimensions，原生CellArea/tilemap消费该值；实际b2ef4d28改为host发的Width/Height，source origin/room保持。355432a7仅测试加三项，特意让本地10×8、主机12×9，核原生调用/新房取主机尺寸且旧源房不变。该修后候选须新验证，不冒称8f19旧编译覆盖。

最终产品Plan/full根`etgm476-dimensions-plan-3d3e583f26f740d6917d45b21ece4dc8`/`etgm476-dimensions-full-79abdbd5284947e585e1e5c2d70278bc`，原result已回读0error/73warning、进程/自清皆成立。355三段root分别`etgm476-geometry-20261106-230451-090-e19183c5`、`230458-129-46b6617b`、`230506-287-7407fc6e`，每段保JSON/真实stdout日志，scratch均removed。2c425aae仅把“物件尚不存在”作为断言false而不继续空访问，主机坐标/尺寸、顺序、原房保持、几何期待均不变、仍96项；runner拒把任何unexpectedException或编译错认成kill。旧两个不完整负控保留，新结果单独登记。

最终2c三段root：`etgm476-geometry-20261106-231224-883-bd58464e`（none）、`231234-099-311ae158`（drop-origin）、`231243-170-890e87dd`（drop-step-order）。主线程回读原JSON/log：全部compile0、Cecil48/0；CLR96/0、96/4、96/16，后两实际testExit1且无unexpected异常，wrapper0仅表示正确抓负控。每段compile副本/Cecil/EXE自清、轻量日志/result保留。原构造元数据：fallback目的`.ctor`0027在CellArea0091之前；duplicate0016在CellArea007E之前；两处均call，原resize/roomTable/shape没有波次调用的限定元数据判据成立。

新两产品完整直编，不是重写等价算法；fakeDungeon直接调用适配函数、没有安装真实Harmony，元数据/合成指令检查与原生安装分开。96含公共接线/唯一Valid的字符串源码检查，WireProtocol.Magic/Unity/Pathfinder/Drill/物品库/原建房副作用/网络皆fake。不能把元数据48/0当真实像素/物理/发收或完整运输层通过。`test_opcode_reachability.ps1`未实际执行：稀疏树Roslyn缺失，BLOCKED，无checks/result，不换入口或编通过；F8分派/形状/白名单/policy只有现源码判据与全编译。

## 环境、清理与后续

未启停游戏/Steam/他人进程、不实机、未部署正式插件/发行/合PR/关票/推main，没动资源、存档/配置、规则文件、local或.codegraph。本轮**未用WINDOW**，N/T/采样间隔不适用。

旧etgm-476-audit带materialized local，旧prune哈希门及以前所有cleanup政策拒绝保留BLOCKED，不移除/拆项/换方式续删。本轮新etgm-476-runtime/test tree采用sparse且不materialize local；测试writer已关闭，test tree实际head b2dd三提交已cherry-pick，核绝对sibling路径/全部祖先及descendant reparse0、owner、消费者0、clean后正常worktree remove，路径已不存在。实现树仍活跃，不先声称已清。

writer早期runner bug/中断的四个TEMP compile副本：`etgm476-geometry-20261106-223934-825-83138845`、`224157-060-ab5fc3be`、`224312-410-a7649164`、`224454-497-2431698c`。主线程已提出一次限定各自compile子目录的清理请求，但**CreateProcess前被政策拒绝，整条未执行**；保BLOCKED，不再拆项/改filter/换入口重试。轻量原日志/result在compile外；副本不是后续产品输入，只因拒绝未清。清理阻断不改变旧失败或0/4。

独立执行者首red根`etgm476-origin-red-84aae2823182430b836915f95418d3d9`的origin-red.exe及两份旧测试源码复制也已政策拒绝清理，保BLOCKED、不重试；最小stdout/result/meta仍保。race根只编译失败日志，不能编造成测试失败。三个worker已结束/关闭，全部最终build/CLR scratch由现役入口自清，没停止游戏或他人进程。

下一片沿旧#476/PR477补源箱及实际参与者/客机发起闭环，不另建“已经提过但没实现”的票，不把第一片作为整票完成。原生以后按原R1/R2分别正常REWARD/fallback、主客操作、波次/箱/返程；本轮不执行。
