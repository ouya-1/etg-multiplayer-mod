# #476：钻头共享战斗房与成员当前状态恢复

日期：2026-11-06/07；[Issue476](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/476) / [PR477](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/477)。空间、原箱/布景、同房成员、客机发起与世界历史已交，本片补已参加成员同层重连的当前状态和离线返程，不另开重复票。**当前进度：已勾0/4（本轮+0）**；S1/S2要求房块、源箱、实际参与者、波次和返还完整链路，源码/替身不能代原生生产消费。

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

采用A共享世界空间，原生个人资格/冷却保持B。旧PR产品基线755aeb62与96fc7733失败报告不改写；第一片起点a85e7a4e，是96fc7733正常本地纳入main54c65059后的隔离topic；第一片已正常推原PR477到1e1443ce。第二片从该点继续。没有Gitea合PR、main push或主树切分支。正式发行仍0.151.0；第一片**0.200.0/协议200、0xF8 36B**的旧验证保留，实时发现新增PR626也用了200，不声称两个候选能混连。原箱事实扩大载荷后当前候选**0.204.0/协议204、0xF8，floor，Event/ReliableNoNagle，52B**，避开放PR624的201、PR627的203，已信箱通知其它在办会话。

原版：`PaydayDrillItem.cs:277`fallback AddRuntimeRoom，`:372`seamless RuntimeDuplicateChunk；后者源basePosition不是目标origin。`Dungeon.cs:2031`/`:2289`按本端data.Width算目标；`:2034`/`:2292`实际扩cellData，`:2082`/`:2321`加入data.rooms，`:2083`/`:2322`造RuntimeTileMap。四端原样各建无法定义同一个世界房，需要主机给唯一目标坐标。另选“各自原流程”会产生不同房/箱/波次，不选禁用/无偿开箱，因为删玩法或跳原战斗；采用复用原生最小结果链，无存档写入、UI资产或数值改写，旧151不能混连200。

实际两新产品文件，公共六处必要接线：
- `src/EtgMultiplayerDrillRooms.cs`在两真实transition工厂外包原IEnumerator；每次Step只把Item/Source/Operation放入作用域，finally恢复。**构造返回postfix立即发创建事件**，不是第一次yield后才发，原host后续搬箱/warp/波次不复制、不提前跳过。
- 实际`Dungeon.RuntimeDuplicateChunk`/`AddRuntimeRoom`保原source参数和整个原body，只改目的IntVector2构造及CellData泛型resize调用的operand；真实目的构造是`call .ctor(ref this,int,int)`，以`DrillInitializeDestination(ref IntVector2,int,int)`同栈void替换。replay作用域给hostOrigin，resize只增不截旧宽/高、保原cell对象；不是把host目标当复制来源，不建立新身份guard。
- 客机一次边界Valid，内部Read→typed sorted队列；每Tick消费下一个实际序号，只在原生调用成功后advance，重复不重建。先真实原source房解析，源缺失保队列不伪造容器。创建后设置原CompletelyPreventLeaving和Pathfinder区域，原生方法自己造cell、RoomHandler、tilemap、遮挡/光源。
- 主机实际ExpandRoom/ShrinkRoom结束后发事实；客机只调用同一真实方法，不跑transition/HandleCombatWaves、不抽敌人或制造胜利。Expand会消费原本地灰尘RNG、音效/遮挡，这是明确C本地表现，不能说“没有任何RNG/副作用”。
- `ActiveEffects`安装，`Mod`完整包边界和host→client分派，`World`白名单，`TransportPolicy`可靠事件，`Rooms`在房观察之前消费并在现ClearNetworkRooms清本片状态。没新try/catch、理论兜底、哈希/manifest或无意义helper。

## 原箱与布景实际第二片

产品9666d8b5仅四src净增135行（159增/24删），没有新增产品文件、catch、理论guard或helper。`DrillTransitionPostfix`真实第二参数sourceChest，在原箱首次移动之前保原EnvironmentId与本端原parent；不从最近箱或当前新位置推另一身份。原构造返回仍立即发创建事实，含未移入箱基态；原IEnumerator每次MoveNext的true和false返回后只观察真实箱态，变化才发ChestState，不替换原战斗/计时/解锁/返还。

- Wire固定52B，byte6为typed `DrillChestFlags`；36为ChestId，40/44/48为实际xyz。单包边界检验一次，内部typed进入原geo顺序队列，箱态/扩缩不会另开相位水位。
- 主机按原箱真实位置、source/target房parent、两房IsRegistered、IsLocked、PreventFuse、majorBreakable.TemporarilyInvulnerable和坐标所属房生产事实；最后MoveNext(false)也观测，所以原返还/重注册不漏。没变化不重复广播。
- 客机先在StaticReferenceManager.AllChests按原作者EnvironmentId绑定一口Chest引用，再执行原建房；后续箱移位置仍用该引用，不重新找最近箱。按事实写xyz/parent，两房注册差异只调用原Register/Deregister。custom/null parent保本端原Transform，位置所属房和parent不互推。
- 仅主机实际IsLocked变false才调用客机原ForceUnlock，保锁动画而不Open、不扣钥匙、不跑第二套DoEffect/waves。PreventFuse进入时原ForceKillFuse，真实临时无敌照写（原transition结束未恢复false，不擅改）；实际移动才原Reinitialize/UpdateZDepth，进入target的同一步原PathBlocker.BlockRigidbody(false)，返程不新标占用。
- seamless另取原c_rewardRoomObjects字段（Dais/GodRay），入场/返程边沿实际调用原private MoveObjectBetweenRooms；保原条件parent改动及该方法原rigidbody/Zdepth。fallback不搬这两具。不是只搬箱漏布景。

事实锚：PaydayDrillItem.cs:275/:369临时无敌，:276/:370注销source，:280/:384搬箱，:326/:417波次后解锁，:347–363/:453–459最后false步返还/注册；:375–383/:454–457两原布景。Chest.cs:716灭引信、:1051仅解锁不Open。RoomHandler.cs:1808/:1821真实注册/注销，后者走PlayerController.cs:8544本人OnExitRange；DungeonPlaceableBehaviour.cs:69按坐标取房，不按parent。独立Godel先按原源码反驳，实际diff复核和命令执行分开。

## 当前剩余边界

空间/扩缩、原箱/布景、成员入返、客机请求、世界历史与个人当前恢复已有源码。第六片仅处理本人pending/未完成context期间Chest.Interact抢开原箱，完整网络/原生与其它peer直接Open仍缺证。按本端顺序先有效room再warp，不拿发送证明到达；原Harmony安装、cell/作者箱身份/品质波次及双方body完整链未原生。完整S1/S2/R1/R2仍0/4；公共preflight/执行主要字符串与全编译，新回执方法另真提取CLR。个人恢复不扩大成任意崩溃房间checkpoint。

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
| 第二片204 Plan/full | 实际391src/63PNG/18refs，exit0、0error/73warning；PID71904 EXITED/waited/drained | noRetain/scratch DELETED，Gauss独立执行，主线程回读原件；src9666，full时HEAD12d仅tests新增 |
| 第二片204首正向 | Cecil60/0、完整两newsrc CLR151/1；compile均0/runtime1 | 唯一FAIL为fixture已留seq2、再两份seq1仍错期待总1；无unexpectedException，不改原结果。writer修断言，4负控尚未执行 |
| 第二片204修后正向 | compile均0、Cecil60/0、CLR151/0，runner0 | tests3e27仅计数断言修正，产品src9666不变，不重跑同源full |
| 第二片204四负控 | compile均0、Cecil60/0、CLR151/5、151/41、151/2、151/7；runtime1/runner0 | 实际FAIL，无unexpectedException；分别原点、顺序、布景返程边沿、绑定ID。只证对应有限判据 |
| 第二片204独立STATIC | Godel接受source箱/布景本片实现，无已证实关键副作用漏项 | 原Harmony安装/cell/作者ID/Transform/物理/动画仍unverifiable，不勾整票 |

合法工具只用`etgm-414-audit/tools/build_review_candidate.ps1`，tool c9be5d38，直接SourceDirectory指本票src，先PlanOnly再full，fresh直接TEMP，默认不Retain；不用main旧哈希/local入口。首输出根：`%TEMP%/etgm476-geometry-plan-55aa03b77f5c4da7b053ce00fd79dedb`、`etgm476-geometry-full-85ff5670e7b84f59b8a8b439b1249ebd`，实际result原件已主线程回读，每根只轻量result.json。

首actual产品07d5b257完整编译但挂点错误，四红根`etgm476-origin-red-84aae2823182430b836915f95418d3d9`；race根`etgm476-origin-red-a8ad9c8752df42df8c2a9d92b6ba383a`。没有把文件缺失/编译错当负控成功。产品修正8f19e08c只改真实call/void-ref栈，原DrillDestinationOrigin单用helper已删；修后完整编译/CLR/Cecil另跑，不拿首编译绿覆盖新源。旧结果与失败保留。

8f19修后Plan/full实际391/63/18、0error/73warning、PID82560 EXITED/waited/drained；输出`etgm476-geometry-plan-4eec90bef4754927a5207dd83ae020fd`/`etgm476-geometry-full-42a9f0af634a4b2aa30f36090c8b3e6e`。执行者重复同源Plan/full另生成`etgm476-final-plan-162e1a1bb4594fd8b689d95fa5f35bc1`/`etgm476-final-full-b4caa4be3b4d47c8a9c77147f6def0d5`；重复不计新功能/验收，未再要求相同源重跑。独立STATIC随后确证Duplicate仍误用客机source.area.dimensions，原生CellArea/tilemap消费该值；实际b2ef4d28改为host发的Width/Height，source origin/room保持。355432a7仅测试加三项，特意让本地10×8、主机12×9，核原生调用/新房取主机尺寸且旧源房不变。该修后候选须新验证，不冒称8f19旧编译覆盖。

最终产品Plan/full根`etgm476-dimensions-plan-3d3e583f26f740d6917d45b21ece4dc8`/`etgm476-dimensions-full-79abdbd5284947e585e1e5c2d70278bc`，原result已回读0error/73warning、进程/自清皆成立。355三段root分别`etgm476-geometry-20261106-230451-090-e19183c5`、`230458-129-46b6617b`、`230506-287-7407fc6e`，每段保JSON/真实stdout日志，scratch均removed。2c425aae仅把“物件尚不存在”作为断言false而不继续空访问，主机坐标/尺寸、顺序、原房保持、几何期待均不变、仍96项；runner拒把任何unexpectedException或编译错认成kill。旧两个不完整负控保留，新结果单独登记。

最终2c三段root：`etgm476-geometry-20261106-231224-883-bd58464e`（none）、`231234-099-311ae158`（drop-origin）、`231243-170-890e87dd`（drop-step-order）。主线程回读原JSON/log：全部compile0、Cecil48/0；CLR96/0、96/4、96/16，后两实际testExit1且无unexpected异常，wrapper0仅表示正确抓负控。每段compile副本/Cecil/EXE自清、轻量日志/result保留。原构造元数据：fallback目的`.ctor`0027在CellArea0091之前；duplicate0016在CellArea007E之前；两处均call，原resize/roomTable/shape没有波次调用的限定元数据判据成立。

新两产品完整直编，不是重写等价算法；fakeDungeon直接调用适配函数、没有安装真实Harmony，元数据/合成指令检查与原生安装分开。96含公共接线/唯一Valid的字符串源码检查，WireProtocol.Magic/Unity/Pathfinder/Drill/物品库/原建房副作用/网络皆fake。不能把元数据48/0当真实像素/物理/发收或完整运输层通过。`test_opcode_reachability.ps1`未实际执行：稀疏树Roslyn缺失，BLOCKED，无checks/result，不换入口或编通过；F8分派/形状/白名单/policy只有现源码判据与全编译。

第二片204实际Plan根`etgm476-chest-plan-1c1946b4b9bc485281c49f01002e802c`、full根`etgm476-chest-full-8c8ecf75c9c3405c82456dc8bde7ad74`，均直接TEMP，原result已回读。首次Gauss见EtG58960而未起任何构建，无result；这是主线程错误加宽“任何EtG活跃禁私有构建”的门，旧阻断事实保留。逐字核原附件限制是“游戏在跑且必须共享路径”，此工具只读引用、不执行游戏/Unity/Wwise、不写共享路径；纠正后只跑新Plan→full一次，不是绕工具或清理拒绝。实际full只编译资格，不是原生验收。

Hubble隔离tests29b4正常集成12d08540；首正向根`etgm476-geometry-20261107-000903-927-dc6a4093`，真实compile0、Cecil60/0、CLR151/1，scratch自清。`ClientOrdering`先挂seq2，再发两份seq1，理应总2，旧断言总1是fixture问题；首151/1保原FAIL，不转写产品FAIL或负控成功。06c55e90集成3e27ac4d，仅改Count2且同时含seq1/2，不削重复约束；修后重新定向，不重跑同源full。第二片fake EnvironmentId直接Identity、Vector3.GetAbsoluteRoom预填AbsoluteRoom、MoveObject只记录调用、OnExitRange无真实玩家、Collider/锁动画是计数替身；因此不声称真实作者hash/格房/布景像素/原动画/输入通过。`drop-chest-return`只改布景入返边沿，kill仅证布景返程判据，不冒原箱xyz返还证明。

修后5段独立Gauss实跑、主线程回读原JSON/log；root均直接TEMP `etgm476-geometry-20261107-`：`001619-618-e435aede`（none）、`001621-750-7ff31528`（drop-origin）、`001623-905-5306acf4`（drop-step-order）、`001625-467-f6698736`（drop-chest-return）、`001627-821-6dab8473`（drop-chest-id）。全部compile0/Cecil60/0，CLR151/0、151/5、151/41、151/2、151/7；后四runtimeExit1，真正FAIL条数5/41/2/7，unexpectedException0，runner只抓此条件才0。实际原点失败5项含目的替换/房表/两支路区域；布景两红为in-target重复搬与返程漏搬；绑定7红包括误选近邻与引用换绑；顺序41项原文保runtime.log。不以失败数字代实际运输/原生验收。全部scratch真实removed、activeProcesses0，仅必要JSON/compile/native/runtime/mutation日志保留。

独立Godel产品只读核两真实__1、creation首基态、最终MoveNext(false)、source/target原注册、临时无敌、原锁/引信/rigidbody/Zdepth、原Dais/GodRay私有字段与搬物方法；认可此子范围静态实现，没有要求额外理论保护。其明确真实Harmony/cell/ID/Transform/副作用未运行仍unverifiable，成员/客机发起/恢复缺口不变。tests另独立静审接受06c三行修正，逐Tick/清空和重复约束未削；runner拒编译错/替身异常冒kill，布景mutation不外推箱体返程。静审不代命令执行通过。

## 环境、清理与后续

未启停游戏/Steam/他人进程、不实机、未部署正式插件/发行/合PR/关票/推main，没动资源、存档/配置、规则文件、local或.codegraph。本轮**未用WINDOW**，N/T/采样间隔不适用。

旧etgm-476-audit带materialized local，旧prune哈希门及以前所有cleanup政策拒绝保留BLOCKED，不移除/拆项/换方式续删。本轮新etgm-476-runtime/test tree采用sparse且不materialize local；第一片测试writer已关闭，test tree实际head b2dd三提交已cherry-pick，核绝对sibling路径/全部祖先及descendant reparse0、owner、消费者0、clean后正常worktree remove，路径已不存在。第二片etgm-476-chest-tests也sparse，无local；Hubble关闭、29b4/06c两提交全部集成，核sibling绝对路径/owner/祖先及descendant reparse0/消费者0/clean后正常worktree remove，目录实际不存在。第二片三个worker全部关闭，最终build/5段CLR scratch由入口自清；实现树也在b3b629b9正常topic push、Issue/PR/评论回读后核绝对路径/owner/reparse0/消费者0/clean/远端tip一致，正常worktree remove，目录实际不存在。仅docs sparse树补此收尾记录，不materialize local或恢复已拒产物。

writer早期runner bug/中断的四个TEMP compile副本：`etgm476-geometry-20261106-223934-825-83138845`、`224157-060-ab5fc3be`、`224312-410-a7649164`、`224454-497-2431698c`。主线程已提出一次限定各自compile子目录的清理请求，但**CreateProcess前被政策拒绝，整条未执行**；保BLOCKED，不再拆项/改filter/换入口重试。轻量原日志/result在compile外；副本不是后续产品输入，只因拒绝未清。清理阻断不改变旧失败或0/4。

独立执行者首red根`etgm476-origin-red-84aae2823182430b836915f95418d3d9`的origin-red.exe及两份旧测试源码复制也已政策拒绝清理，保BLOCKED、不重试；最小stdout/result/meta仍保。race根只编译失败日志，不能编造成测试失败。三个worker已结束/关闭，全部最终build/CLR scratch由现役入口自清，没停止游戏或他人进程。

最终docs sparse树与六份API请求JSON的同一清理命令在CreateProcess前被政策拒绝，**整条未执行**；只读复核docs树仍clean、六文件仍存在，实现/test树先前独立清理已完成。docs树`etgm-476-final-docs`保BLOCKED，不拆项移除或换shell/入口；没有local及活跃worker。六文件只含非秘密票面请求、服务端已回读，均直接TEMP：`etgm476-chest-start-2b8aa66a312d44019dc6a82c75e953df.json`、`etgm476-chest-final-issue-dc49548f42be4bc89b95b1665a4e858e.json`、`etgm476-chest-final-pr-12035827b0f94fed8e423a9d64d01e3b.json`、`etgm476-chest-final-comment-12c6823aad4846b18fe38187301b7fc3.json`、`etgm476-cleanup-issue-ea83218500cc42329823183a3875ec16.json`、`etgm476-cleanup-pr-d3a25d8ab0164189bebf8fb85f49493a.json`。不续删旧拒绝路径，清理阻断不改变0/4或有限离线结果。

## 同房成员与客机发起第三片（2026-11-07）

基线7eb312db为旧2a55d2d9正常本地纳入maine2552826，仅#119测试/文档变化，非Gitea合PR。自有`etgm-476-members` sparse，不动主树他人HighPriest fixture修改、不重试旧docs树或TEMP清理拒绝。旧204与新PR633、开工208与新整合PR641均占号碰撞，旧结果保留；实时485票/102开放PR/3里程碑已分页核，本片6a3346b2改为**209/0.209.0、F8 80B**并在#476/PR641通知，不改他人分支。开工暂记88B已纠正，未加无用途padding：原52＋slot/pad4＋Guid16＋xy8。profile12沿既有0x5B/0x5E 28B，单边界preflight与原重发/记录，不另造ACK/identity框架。

规则沿同房共享A：只带触发时同房的已连接活成员，别房不拉；REWARD每人保原source偏移，fallback沿原epicenter-3，返程各自原点。入场前倒地不加入；期间倒地的已参与body返程随原箱回source，不复活/补健康，原3f靠箱门跳倒地/断线，只等仍连接活成员的实时位置。原主机单套品质波次/原敌人通道、原PlayerItem.Use资格/本人冷却保；普通门/mimic不接管。同source第二箱在已有共享battle时拒绝，不抽另一套房拉同一批人。

`DrillTransitionPostfix`捕真实members/原点与原箱point；两原iterator MoveNext的get_AllPlayers/get_Best/get_CurrentGameType局部同栈替换，不改全局GameType；Primary只是一个原循环载体，真正warp/距离/followers/input/camera均按成员作用，不移动ghost或影响别房。真正WarpToPoint替同栈wrapper、发入返前先实箱态；不拿发送证明到达。Vector2.Distance替参与活成员实时max，仍原>3f门限，缺实时位置继续原等待不造ACK。元数据/编译不代原生相位。

F8 op6Enter/7Return/8Followers/9InputShrink/10InputRelease/11CameraRelease/12CameraHold/13Fade，只本slot/现participant实际Primary消费，native warp/跟随物/输入/本机fade/camera；原clear→fade→camera→warp各callsite分传，不能提前释放镜头。`OriginalChestPosition/LocalEntered`让现active回执只在F8本人实际warp后goto原applied，收到请求结果不冒入房完成。箱VFX按原两offset/原DrillVFXPrefab生灭与DisappearPoof，本人参与才start/stop loop；不广播另一端镜头。

客机DoEffect在原音效前只普通箱提交profile12，保原Use真实消费；主机preflight同source原Chest.GetDistanceToPoint（原边缘距离<1f，不猜中心2f）、锁/坏锁/拟态/room资格，再scene Instantiate原Payday字段/禁Update与item刚体/隐藏renderer、GO active保持nestedCoroutine；原灭引信/PreventFuse/m_inEffect后调用真实两transition工厂。自有clone最终false/Dispose清理；实际MonoBehaviour.StartCoroutine同栈wrapper记录自有owner/coroutine，直接yield IEnumerator也scope包裹，root=false不误dispose；清层只停毁OwnedItem的root/child，普通host原item仅Detach回原native，不停止他人正常道具。

旧1abfbf59 full实际失败两C#5诊断（条件ValueCollection不同类型、外层访问private context），PID46644 EXITED/waited/drained、scratch DELETED；Plan392/63/18成功。957仅cast/字段访问修正，实际全编译0/73（root `etgm476-members-full-38f0291e377343ef955e2ebdf7d1d4fc`），只旧源。独立Popper随后确证两WarpFollowers/Companions原参数带默认bool（PlayerController.cs:3216/:3234），初稿同栈少一bool虽可编译仍非法IL，f33916c3已补真签名并修owned清层、箱/成员序列及输入/镜头原顺序。

f339首full又CS0103：Publish里误用另一函数局部inTarget，PID90660 EXITED/waited/drained、1diagnostic/8warning、scratch DELETED，root`etgm476-members-full-ce023b390ece4d88810b1933eba46265`；bf450一行改当前flags。458f另补client真实返箱后Completed，防本房下一箱永久拒；其full0/73（root`etgm476-members-full-a75f6574ec4947c0b8f43a9a736d982c`、PID22944）。独立最后发现GetAbsoluteParentRoom默认Round，而原DoEffect取transform.GetAbsoluteRoom明确Floor（Vector3Extensions.cs:51/:91、DungeonPlaceableBehaviour.cs:69），de205一行改原入口，不加helper。最新de205全编译392src/63PNG/18refs、0error/73warning、exit0，PID94580 EXITED/waited/drained/noRetain/scratch DELETED，root`etgm476-members-full-14c120a1e5ee46dc98514c5740524d56`。原1ab/f339两FAIL不洗绿，不拿旧204或957代新源；源码变更需新full，已经同源不重复计验收。

三newsrc离线tests先集成f00/9e442/d176/f677/d9db，只有预静态未编译。主线程快审修了mutation文件错选（host slot捕获实际在DrillRooms，不在DrillParticipants）、fallback原无input/camera应N/A而非虚构call、OriginalChestPosition原initializer逗号误写分号、clientCompleted/原Floor选源小回归。首实none根`etgm476-geometry-20261107-014117-030-8b424175`，runtimeCompile1，fake静List与实例bool同名Destroyed及缺UnityEngine namespace五诊断；另`014143-418-e34fb95b`同失败，重复不计新证据。native只compile0、Cecil和CLR都未run，不能当产品运行FAIL/负控成功。951fix集成b808，只改fakeDestroyRecords/using与reset，原期待保。

修后none根`etgm476-geometry-20261107-014610-035-2053e9c9`仍runtimeCompile1：fake Vector3缺+、MonoBehaviour缺StopCoroutine(Coroutine)重载，以及tests重复audio局部、IEnumerator错误直调Dispose。七诊断未运行Cecil/CLR；全部scratch removed、原日志/JSON保。writer定向修fake/test，不动产品，不以编译错认kill。最新成员产品已独立STATIC接受，Harmony/Unity、实际双方body/生命周期仍unverifiable，不凭源码数量勾原四项。

旧208首编译可执行正向根`014916-958-2d0282c9`：compile均0、Cecil94/0、CLR269/4。四红是fixture仍查已退休host mapping、fake sprite未回绑同GO、wrong slot/Id沿旧fade期待两项；f3dffa2只修这些期待/替身，保存context核最终seq且另核mapping摘除，不删真实断言。修后`015314-184-d9d82db8`正向270/0、Cecil94/0；`015332-961-2766a5bf`原点负控270/5、compile0/runtime1且无unexpected，kill有效；`015345-071-984c7d40`顺序负控220/61含一条NullReference（Read空ClientContext），mutationKilled=false、INCOMPLETE，不能只按退出1或61红算成功。writer只把缺context作为false继续断言，不改真实顺序/房箱/成员期待，旧失败保留；新209验证另登记。

独立Pasteur只读tests确认真实三newsrc直编核原点/偏移、slot＋Guid、实时距离与缺pose、返程/CanBeUsed完成、乱序/重复/逐Tick、自有根收尾。Cecil94仅原IL元数据；profile12真正ActiveEffects preflight/execute/receipt是字符串检查，fake Submit不代真实接线运行。child StopCoroutine(Coroutine)是no-op，未核真实child停止。fallback原无camera/input的锚点N/A、fake房/锁/物理/音画明确不是原生。此STATIC不代独立命令或S1/S2验收。

209唯一新全编译在6a3346b2：Plan `etgm476-members-plan-99faeab6af6044d98a5e57529ea13d87`，full `etgm476-members-full-c477edf1e6d4416abd1f775adc42a72b`；392src/63PNG/18refs、0error/73warning、exit0，PID81624 EXITED/waited/drained、noRetain/scratch DELETED。主线程回读原JSON，de205旧208的全编译不外推也不重跑。后续e98b0619仅tests，产品仍6a3346不变；四tests提交核空context断言false不崩、协议从本票源码Main就近内联读、fake静态revision赋值、PluginVersion同比期待，不删门限/身份/几何断言。收尾fetch时main已到703202d4，cbc39cbd在自有topic正常纳入最新#119量具/证据（无产品src变化），不覆盖他人fixture、不合Gitea PR/推main，也不重复本片全编译。

Wegener独立新209定向8段串行，主线程回读每段原JSON/真实日志：全部native/runtime compile0、Cecil94/0，正向CLR270/0；七负控实际runtimeExit1，普通FAIL数5/62/2/7/15/2/1，unexpectedException0、mutationKilled=true。新顺序62含级联，不是62独立产品缺陷；旧220/61异常不改写。全部scratch入口removed、activeProcesses0，无原生Unity/游戏程序集加载。

| 209检查 | 直接TEMP根（共同前缀`etgm476-geometry-20261107-`） | CLR实测 | 限定结论 |
|---|---|---|---|
| none | `020604-072-da0709f1` | 270/0 | 三newsrc CLR/fake与字符串接线，非原生 |
| drop-origin | `020622-012-a1dfe3a8` | 270/5 | 真目标原点/房表替身断言抓红 |
| drop-step-order | `020631-749-a17451d1` | 270/62 | 逐Tick next-seq、依赖箱/成员的级联抓红，无异常 |
| drop-chest-return | `020648-013-0b797a73` | 270/2 | 仅Dais/GodRay布景入返边沿，不冒箱体返程 |
| drop-chest-id | `020649-424-78173e1b` | 270/7 | 假作者ID绑定与近邻不被换绑 |
| drop-participant-slot | `020650-664-37933fc4` | 270/15 | 真host工厂slot/原点、参与warp与live距离 |
| skip-participant-return | `020651-713-f268b63f` | 270/2 | 第二次warp必须return，host本体回原点 |
| skip-distance-gate | `020653-758-2c302f27` | 270/1 | 缺live pose保原等待，不是整个距离算法验收 |

当前整票仍0/4（本轮+0）；晚加入/恢复本层创建历史、完整原生双端仍缺，本轮不实机/合PR/推main/部署。源箱/成员入返实代码不是传送测试作弊；原R1/R2以后分别主客正常两支路验合法空间/正常战斗/箱/返程，本轮不执行。

本片已正常原topic推39e83a8f、回读PR477 head/open/unmerged与Issue0/4，结论评论209字；25个待推commit全部通过现役仓库安全检查（含已在main的119接续），没有游戏/凭据/二进制加入后再删除。三个worker原handle自然终态后已关闭，Pasteur最终delta STATIC未见期待削弱。`etgm-476-member-tests` HEAD3fcbfd29四补丁已全部集成，核直接sibling绝对路径、祖先及子项reparse0、当前owner、无local/index、clean/消费者0后正常worktree remove，目录实际不存在。新build和8段CLR compile副本入口自清，JSON/真实日志留作最小证据；旧docs/TEMP/local政策拒绝全部未重试，未动main他人当前issue119文档修改。

清理补记249cd87c已独立安全检查并正常推topic。最后产品sparse树`etgm-476-members`与七份本片非秘密API-only JSON的同一删除命令在CreateProcess前被策略拒绝，**整条未执行**；只读复核产品树clean仍在、七文件全在，记CLEANUP BLOCKED_BY_POLICY，不拆项/换入口/重试。七文件直接TEMP：`etgm476-p209-reservation-21fed61031334b48ba291f67e7208f1c.json`、`etgm476-members-final-issue-e04bcb7c161f48dc846d28276a45e5f1.json`、`etgm476-members-final-pr-c3c32bce35264f8a8ad7d746cf985ae5.json`、`etgm476-members-final-comment-5c01a04691ef48e8ad9c5ad98fd41df4.json`、`etgm476-members-issue-response-1445cf83476a472693e6a1a6bb936146.json`、`etgm476-members-pr-response-34e18622b23e4be2b520776a43fd66e1.json`、`etgm476-members-comment-response-7cf6ed82cfd64bd6aa3b552a717edc64.json`。均非产品后续必需输入，只因拒绝留存；未把cleanup当功能失败或降低0/4、未统计回收量。

## 本层晚加入世界历史第四片（2026-11-07）

本片新隔离sparse树`etgm-476-history`，基线aeec9f48是原c45cf310正常纳入main90eb1f90的#119文档更正；旧成员树/API清理政策拒绝不重试、不复用，不动主树他人工作。首产品0767d3c8三src40增2删；0348b85c修真实ready切点后累计五src44增2删，无新文件/catch/协议号：保209/F8 80B，只将已有typed事件留在本层history，沿现transport-neutral Peer与TrySendWorldPacketToPeer实际结果推进。唯一新BeginDrillRoomReplay有两个真实ready入口使用，不拆单次helper。

关键实际接线：原BroadcastPacket只看slot/lastRx/PeerSendable，不等loadedFloor（Mod.cs:7722），会提前给加载中的端塞旧个人事件。因此不把history当另一条并发补包链，Publish只记本层history；host TickDrillRooms统一逐端顺序发送。每端最多4包/本tick，WouldBlock等不推进，Sent或BufferConsumed才cursor++，慢端不拦其它端。真实HandleFloorReady/HandleRecoveryHandshake首次正赋loadedFloor时固定cut，周期回执不刷新cut；不是拖到下一次Tick才定，避免ready后先产生的newEnter错归历史。cut前op6–13变为ChestState保同seq/原箱属性，房创建/形变原样，避免晚加入重播过去的warp/followers/输入/fade/镜头；cut后真正个人事件照常发。

ClearDrillRooms清本层history及全部peer游标/cut/start；DiscardConnectionWork三字段随原连接清，不新身份/代际回执。client仍按next-seq每tick一件先造真room/箱/形变再消费；已有世界未清的同层断线会用已应用sequence跳过旧包。本片不复制native wave、不给晚加入补参加资格、不重放旧屏幕，不伪造成员起点/终点或原生ready。主机恢复仍正常楼层边界checkpoint，非同层任意崩溃还原。

Hooke独立首0767 PlanOnly→full各一次，主线程回读原JSON：392src/63PNG/18refs、0error/73warning、exit0，PID67356 EXITED/waited/drained、noRetain/scratch DELETED；根`etgm476-history-plan-0c96e03440414f3db4ea2643218326f1`/`etgm476-history-full-120f88e9a30142899a950f51fe1b7933`。此首编译绿不代修后0348源码。修后真实Plan根`history-cut-plan-90c764f374134d84b54bb395a76834e7`（sourceHead0348），full根`history-cut-full-033097f556cd42468c2d78c8352c4ef5`（sourceHead6ed，只合文档src未改）；同392/63/18、0error/73warning、exit0，PID69848 EXITED/waited/drained/noRetain/scratch DELETED，原JSON已主线程回读。主线程一度按指定前缀查错目录、误以未起；实际两个cut根前缀是history-cut，工具原session均已结束，不重启或重复该源。旧6a209的270/0与七负控只属于上一片。本轮没有实机/合PR/main/部署，未用WINDOW、N/T不适用。完整S1/S2/R1/R2保持0/4（本轮+0）。

Confucius独立只读修后0348产品STATIC ACCEPT，未运行命令。真实PumpReceive在Mod:1728、TickNetworkRooms:1865；同一泵中FloorReady正回执后ActiveEffects:1992/:2363即可同步StartCoroutine到首yield并产Enter，因此在ready入口切cut是真相位修复，不是罕见假设guard。两入口同一Begin只首次定cut、Tick不初始化；逐端结果游标无等待环，同seq重包不二次造房，创建/ExpandShrink/实箱次序保留。明确host每tick4/client每tick1只证明顺序，不证明同帧追平；CheckpointLocalBlocked仍会暂存包，旧个人队列/中途重启原点未重基，本片不得把这些缺口改成恢复成功。

收尾6ed91359在自有topic正常纳入main9c03a039的新#332 8/33/PR641摘要；冲突只在当前文档，保最新数和本票短段、旧#91/#77 FAIL/有限证据，src不变，不推main/合PR或重跑同源编译。PROJECT_STATUS仍≤8KiB，不回退别人已更新状态。

Russell隔离test tree仅三tests路径a6e4cab5/fea40870集成8ddb9b1c/ec53ebec；旧host断言改为实际history观察，不fake自动broadcast来满足旧计数。新增真实host Tick/多个fakePeerResult、cut前转换/以后真live、反复Begin不重切、四包/不同peer回压与BufferConsumed、原箱回source＋fallback/Expand/Shrink历史次序；Session reset与两个ready入口仅source-text。fake PeerTimeout修为原8f，不冒30f。新增三精确product负控为缺record/重播旧个人/错误接受WouldBlock；旧七控保留，所有危险索引/nullable缺值让对应断言false不崩，不把替身异常认kill。

Hooke实际新11段串行，主线程逐件回读原JSON/真实日志：native/runtime compile均0、Cecil94/0；正向304/0/runtime0，十负控普通FAIL5/70/2/7/15/2/1/33/3/2、runtime1、unexpectedException0、mutationKilled=true。缺history负控只有298checks，因为没有6个捕获包所以不执行6次client逐包推进断言，其余捕获/房/箱/无副作用明确红33项，不是304原分母也不靠异常杀变异；顺序70含级联不是70独立缺陷。仍三newsrc完整直编，真实ActiveEffects/Floors/Reconnect/Session主要字符串与全编译；不冒网络/Unity原生。全部11段scratch removed/activeProcesses0，无重跑none或同源full。

| 第四片检查 | 直接TEMP根（共同前缀`etgm476-geometry-20261107-`） | CLR实测 | 限定结论 |
|---|---|---|---|
| none | `025208-978-6c79970e` | 304/0 | history、按端Tick和client消费有限替身，非原生 |
| drop-origin | `025241-851-fd1aac7b` | 304/5 | 目标原点/房表限定回归 |
| drop-step-order | `025243-764-84ead72d` | 304/70 | next-seq与依赖对象级联，无异常 |
| drop-chest-return | `025244-952-2e88bf6f` | 304/2 | 仅布景返搬边沿 |
| drop-chest-id | `025247-289-6f563761` | 304/7 | 原箱假作者ID绑定 |
| drop-participant-slot | `025248-516-0c5e198d` | 304/15 | 原members slot与原点 |
| skip-participant-return | `025249-792-4fd22c29` | 304/2 | 原成员返程 |
| skip-distance-gate | `025250-797-10482069` | 304/1 | 缺pose不通过原靠箱门 |
| skip-history-record | `025251-951-64984526` | 298/33 | 真host记录/逐端补发依赖，缺包断言false不崩 |
| replay-personal-history | `025253-307-52779d12` | 304/3 | 旧成员/屏幕控制不重播，真实client fake副作用红 |
| skip-history-send-result | `025254-286-914324ae` | 304/2 | WouldBlock不推进，BufferConsumed恰好推进 |

Confucius最终三tests delta STATIC LIMITED ACCEPT，未跑编译/tests；真实history观察、逐peer packet/result、cut/live/四包、WouldBlock/BufferConsumed及三mutation断言未削弱。两个ready入口仅源码各一处调用不是运行入口；client捕获只喂duplicate历史，fallback只核host五条history/send，不外推完整fallback client AddRuntimeRoom→Expand/Shrink→箱返程链。真实TrySendWorldPacketToPeer/envelope/Harmony/瓦片不在fake执行中，个人中途恢复/身体原点仍缺证。此独立结论和Hooke11段实际执行分开。

第四片正常原topic推0ae6abb6并核远端，10个待推commit逐件现役仓库安全检查（含两main docs接续），Issue正文/PR标题与第四片有限结论回读、原四项未勾；结论评论201字。三个worker原session自然终态后已关闭。`etgm-476-history-tests` HEADfea40870两test提交已全部集成ec53，核直接sibling绝对路径、所有祖先/子项reparse0、当前owner、无local/index、clean/消费者0后正常worktree remove，目录实际不存在。四full/plan与11CLR scratch由工具自清，轻量result/log保留；产品sparse也在3b5eae7b明确路径文档安全检查/正常topic push后，核同一绝对路径/owner/reparse0/无local/index/clean/消费者0/远端相符，正常worktree remove，目录实际不存在。Issue/PR第四片清理另已回读，0/4不变；只新docs sparse补此实际收尾，旧members/final-docs/TEMP/local所有拒绝路径均未动。

本片最后九份API-only leaf请求/响应/文字稿的清理整条在CreateProcess前政策拒绝，**未执行**；只读复核九份均存在，记CLEANUP BLOCKED_BY_POLICY，不拆项/改入口/重试。均直接TEMP、前缀etgm476-history：start-e0c5/start-response-3613/final-summary-7313/final-comment-eb65、final-patch-476/477-97e4、cleanup-note-481b、cleanup-476/477-5f3b；完整当前正文及响应已服务端回读，不是后续产品必需输入，只因拒绝留存。不是整套编译副本留存，编译scratch/两产品测试树先前已实际清；此拒绝不改变304/0、10有效负控和0/4（+0）。

## 成员同层重连个人状态第五片（2026-11-07）

实时490Issue/108开放PR/3里程碑已分页读完，#476/PR477全文与15评论核完；main9c03a039与本地一致，原topiccc66a33e，仍open/unmerged。新自有sparse`etgm-476-personal-recovery`从此接续，不复用旧members/final-docs/所有清理拒绝。69e587c2首产品七src121增19删；f0d80b6e根因小修后八src129增19删（无新产品文件），保原箱/房/成员/波次；协议**218/0.218.0**，F8仍80B、新op14/byte53当前个人状态位，旧209不能混跑，不加padding/ACK/身份框架。

真实玩法边界：已参加者触发时原点保持，断线只保存最后认可的target位置，不用新进程source出生点覆盖；状态typed位为InTarget/Shrink/CameraHeld/Entered。Return在成员离线时也把目标更新为其OriginalPosition、保待返，不补健康/复活。已正常返且离开target的人不靠重连回旧箱，非参与人不补参加。Begin在ready切点之后将一次ParticipantRestore加进同一geo sequence，后面的真实新事件排在它后，不直接异步写body；客户端先创建有效room，再按本slot＋Guid原Warp/Followers以及必要原输入/镜头当前状态消费，不重播原fade/start/end。旧restore在别人历史cut前转ChestState时清状态byte，不把它当非法F8或旧个人操作。

主机本层drillRoomStates保已退休的有限context与最后箱态，清层一起清；真正DiscardConnectionWork在删远端前捕target pose，同一进程新Hello入场亦先捕旧认可位置。`ResetCurrentClientForReconnect`给已有admissionAttemptId新值（原Hello已携带），host只新attempt重开游标/cut/start/loadedFloor，重复Hello不重开，不FullDiscard其它业务。这是Menu同handle手动重连的现役路径修复，不另造身份工程。Begin不再捕fresh source pose，避免把离线已待返的原点抹掉。client真实断线与Reset入口清未应用旧个人队列，已建世界与applied seq保。

Mencius独立首69e Plan/full各一次，392src/63PNG/18refs、0error/73warning、exit0，PID91948 EXITED/waited/drained/noRetain/scratch DELETED；根`etgm476-personal-plan-8af982ca44884e959f1b906008b04c68`/`etgm476-personal-full-897754e4d5f847ea86d5c37b23858048`。f0是新源码，另新Plan/full各一次，同392/63/18、0error/73warning/exit0、PID21808 EXITED/waited/drained/noRetain/scratch DELETED；根`etgm476-personal-reopen-plan-82b6e12a3c514ef3b5660315bbbb51ad`/`etgm476-personal-reopen-full-4d59b271e86d4492a11a160db5e483ae`。四根原JSON已主线程回读，不把旧绿代新full，也不重复同源full。新tests/STATIC均已收；旧209的304/0与十负控保原证，不冒本片通过。未用WINDOW，N/T不适用，不实机/合PR/推main/部署，当前0/4（本轮+0）。

Faraday独立f0产品STATIC LIMITED ACCEPT，无具名新阻断；原Menu同handle→Reset轮换现attempt→host Hello只新attempt capture/reset→真实ready Begin闭链，周期Hello不重复。确认同层LocalLayoutHash按floor/epoch原首算缓存、重连不清，运行期钻房不会本身卡死ready；不需新增哈希/身份门。已参加downed不因vitals排除返body，Restore不写health、不重播fade/start/end；可靠lane、旧包/新pose相位仍未验，静态不代命令/原生。

Cicero隔离三tests06656917集成6f4195a4，只types/wire更新及个人当前恢复、Capture最后target pose、offline Original/pending、反复Begin、别slot/Id、downed不补health、旧输入/镜头清理、fallback client历史链；fake netPos对齐Vector3/hasPos，预填AbsoluteRoom仍替身。旧10mutations保留，新增skip-offline-return-state/skip-restore-screen/skip-personal-restore，writer只AST/Roslyn语法与diff，不声称运行。

Mencius独立新14段串行，主线程逐件回读原JSON/日志：两compile0、Cecil94/0，正向330/0/runtime0；13负控普通红5/77/2/7/21/5/1/35/4/2/2/3/3，runtime1、unexpectedException0、mutationKilled=true。缺history负控只有324checks/35fail，因为没6个捕获包、6次逐client应用没跑，不冒330原分母；级联失败数不是独立缺陷数。全部scratch removed/activeProcesses0，不重跑旧none或同源full。仍完整三newsrc fake直编，其余真实Identity/Session/Reconnect等只有source-text与全编译，不冒四端真实入口。

| 第五片检查 | 直接TEMP根（共同前缀`etgm476-geometry-20261107-`） | CLR实测 | 有限结论 |
|---|---|---|---|
| none | `033750-198-26e16636` | 330/0 | 个人当前状态与原有限历史/body副作用，非原生 |
| drop-origin | `033905-150-e2addf67` | 330/5 | 原目标空间回归 |
| drop-step-order | `033906-422-2e0bceba` | 330/77 | next-seq及依赖对象级联，无异常 |
| drop-chest-return | `033907-609-1ed6a20c` | 330/2 | 仅布景返搬边沿 |
| drop-chest-id | `033908-808-5443413c` | 330/7 | 假作者箱ID绑定 |
| drop-participant-slot | `033909-887-24306623` | 330/21 | 原members slot/恢复身份限定 |
| skip-participant-return | `033912-524-c941eadd` | 330/5 | 原返程与新离线待返状态 |
| skip-distance-gate | `033914-063-9874de49` | 330/1 | 缺pose不通过原门 |
| skip-history-record | `033915-366-db271e1a` | 324/35 | 缺record/捕获包断言红，不靠异常 |
| replay-personal-history | `033916-348-5ed25703` | 330/4 | cut前个人restore也清state转箱态 |
| skip-history-send-result | `033917-328-2f476863` | 330/2 | WouldBlock/BufferConsumed结果推进 |
| skip-offline-return-state | `033918-486-66dd1a1b` | 330/2 | 不能丢Original待返，fresh source pose不抹掉 |
| skip-restore-screen | `033920-080-d5c91d84` | 330/3 | 真实client fake当前镜头恢复/清理与级联 |
| skip-personal-restore | `033921-197-c05a0c21` | 330/3 | host需生成op14，不以host结构红外推网络接包 |

最后一针把op14改ChestState但保state，属于不合法wire输出；负控只证明host生成/历史净化断言能抓此变异，不声称其通过真实准入。runner SourceIntegration读未mutation产品源，不拿字符串断言替变异执行。原可靠lane/发收到达、真实recovery角色/库存/HealthHaver、shader/像素与完整原生两支路仍未验；当前0/4（本轮+0），没有WINDOW，N/T不适用。

收尾fetch main已到5e83d57c；d869122e在自有topic正常纳入#119计数器文档与#413 companion切片stub/失效说明，仅tests/docs，无src变更。保留他人修复，不推main、不合Gitea PR或回写他人票面，也不重复f0全编译。main当前摘要8/33/PR641及旧有限FAIL照原保存，本票候选摘要另保≤8KiB。

Faraday最终066三tests对f0 delta STATIC LIMITED ACCEPT，未复跑命令；健康仅fake整数Health/MaxHealth未改，不代真实HealthHaver；Vector3.AbsoluteRoom显式字段仅核产品按target过滤，不代Unity实际取房。13mutations是变异探针而非13独立缺陷/完成量，新3针普通Check路径成立。fallback这次把host真实生成的5个fake wire包喂client，补上上一片缺的client replay，但仍非native/network。Mencius全14原session均自然终态、wrapper0、compile0/Cecil94/0、unexpected0、scratch removed；writer没有实际运行，职责分开。0/4未改。

### 第五片交付与清理实际

八个待推提交逐件现役仓库安全检查后，原topic正常推至a671945a，Issue正文与PR标题/正文及191字结论均服务端回读，PR477仍open/unmerged、218候选，原四项全未勾。收尾实时492Issue/111开放PR/3里程碑已分页核完，main仍5e83d57c且主树tracked clean；保留历史untracked和他人候选，不推main。

三个工作者已完成并关闭。`etgm-476-personal-tests`06656917与产品a671945a的src/三tests无差异，核直接sibling绝对路径、所有祖先/子项reparse0、owner、无local/index、clean、消费者0和产品远端匹配后，两树正常worktree remove，目录实际不存在。新Plan/full与14段CLR scratch由入口自清，保轻量原JSON/log；只新docs sparse补实际收尾，未加载local/.codegraph，不复用旧拒绝树。

九份本片非秘密API-only叶文件的清理命令在CreateProcess前政策拒绝，整条未执行，记CLEANUP BLOCKED_BY_POLICY，不拆项/重试/改入口。均直接TEMP，前缀`etgm476-personal-`：start-7f0b/start-response-4c9f、final-summary-886e/final-comment-2a41/final-comment-response-4250、final-patch-476-44bd及response、final-patch-477-bf8f及response。票面/响应已服务端回读，这九份不再是产品、测试或证据必需输入，仅因拒绝留存；旧members/final-docs/API/local拒绝均未动。此阻断不改变330/0、13有限负控或0/4（本轮+0）。未用WINDOW，N/T不适用。

## 抢开原箱窗口第六片（2026-11-07）

原PR477基线b262c2fa，产品19811ec1三个src23增9删，无新产品文件/字段/消息，仍218/F8 80B。先结束第五片再创建新sparse `etgm-476-interaction-window`，不复用旧拒删。真实缺口：原Chest.Interact:1766–1774先扣钥匙/统计/Unlock，再走已被拦的Open；client钻头DoEffect只提交profile12，因此F8未到前本人可抢开同一口箱。原PlayerController:8265–8269先UseItem、:8331–8341再Interact，同帧也能进入这个窗口。

`DrillChestInteractPrefix`仅client/session：现activeItemPending中的profile12/原箱位置或未Completed的同一箱context期间，阻止原Interact；其它箱、profile、主机/离线沿原生，不新增pending字段/通用锁。HandleActiveItemUsed把原Drill Executed的LocalEntered/OriginalChestPosition检查移到摘pending前，未入场不摘/不ACK，入场后现context继续阻断到箱返source/重新注册Completed。Rejected/Deferred沿原合同；不重复内部gate，不新增校验/catch。

Archimedes独立产品STATIC接受此窄片，明确不覆盖直Open/ForceOpen、其它peer环境请求或host OpenChestForClient；Completed放行后仍原ChestOpenPrefix转主机请求，不是client自由本地Open。不因这些外部未验另造理论锁。原四项0/4（本轮+0），未用WINDOW。

Dewey独立唯一#414/c9be工具，显式本票src/fresh直接TEMP，19811ec1 Plan→full各一次：392src/63PNG/18refs、0error73warning、exit0，PID91360 EXITED/waited/drained/noRetain/scratchDELETED。两根分别`etgm476-interaction-plan-90102de2af394818ad52ba17187ead9b`和`etgm476-interaction-full-430b4f52b81d42f18619185a872531ca`，原JSON主线程回读；后续tests/docs不改src，不重复full。

Kant隔离四tests8e1/7b86集成2b6/4ecd，补prefix直编用例及从mutationcopy提取完整真实HandleActiveItemUsed/Pending类型；fakeACKLookup/SendReceipt只是边界，不冒真实SDK/去重，fakeSubmit不代主机preflight/真实Use消费。初不必要native源fallback未执行前已撤，原trackedNativeIlTests实际加载；新scanner单字变量已纠正。writer只AST/diff，未运行。

首次none预检因新tracked DrillActiveResultFakes未sparse加载失败，无TEMP根/result/编译或运行，不当产品FAIL。主线程补真实tracked输入后独立Dewey新三段串行：两compile0/Cecil94/0；none354/0/runtime0，skip-drill-interact354/1，retire-drill-before-enter354/4，负控runtime1/普通Check红/unexpected0/mutationKilled=true。后者三真实pending/ACK期待和一source-text红，不称四独立产品缺陷；前者只缺pending保护，context分支仍在，不冒整prefix全拆。三根原JSON/log主线程回读，scratchremoved/activeProcesses0。旧13针不重复单跑；旧第五片330/0不代新候选绿。

| 第六片检查 | 直接TEMP根（共同前缀`etgm476-geometry-20261107-`） | CLR实测 | 有限结论 |
|---|---|---|---|
| none | `043555-270-2b44048f` | 354/0 | 原330回归加24新检查；三完整src与真实回执方法fake CLR，非网络/原生 |
| skip-drill-interact | `043616-943-f139f4e5` | 354/1 | 同箱pending不能漏拦，context支未删除 |
| retire-drill-before-enter | `043635-470-985758e8` | 354/4 | 早Executed不能摘pending/ACK；含级联与一source-text判据 |

不同slot用例实际GoopCircle只证generic owner过滤，不冒另一Drill入场门全覆盖；typed28B直接调用handler，不是真Mod envelope/SDK接包。真实ACKLookup去重/发送、HealthHaver/Unity房箱/物理/正常战斗/四端与其它直接Open路径仍缺证，S1/S2/R1/R2维持0/4（本轮+0），未用WINDOW，N/T不适用。

Carson独立四tests STATIC LIMITED ACCEPT，核完整回执方法/Pending类从mutationcopy提取、SourceIntegration同copy、旧13针保留、新两针普通FAIL条件和真实输入，无需新框架。其未编译/运行，354/94不是独立产品完成量，fakeACKLookup恒null/SendReceipt只记录；不以旧13未重跑宣称15针全kill。主线程回读与Dewey命令结果分开；原票仍0/4。
