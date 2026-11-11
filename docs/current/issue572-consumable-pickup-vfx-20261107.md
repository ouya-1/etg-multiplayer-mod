# #572：把原拾取闪光送到队友屏幕

日期：2026-11-07；[Issue572](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/572) / [原PR573](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/573)。继续原PR，不再把88行源链诊断当产品实现。原18条FACT、PlanOnly与0/4历史不改写。

## 当前移植（2026-11-12，有限核验）

当前进度：已勾 **2/4（本轮 +0）**。基线已接受PR801/main1187bd92（Spice258/wire255、Gate单遍），先从PR800/main6ca081fe移植再正常merge当前主线；原PR573/85159410正常merge保祖先；两产品源沿实际所选VFX/主机归属/观察者身体挂点接线，保现役Spice、枪魂、Superhot、前厅/F9/接纳。原0xD9已归已接受SuperhotState，新拾取事件迁0x1E；CompatibilityRevision259/插件0.259.0，内包byte255不变。与D9碰撞消除及Floor/Event登记已独立静态核，完整opcode已实际运行；不等于全局运行兼容验收。

完整两产品及原fixture断言保留，fixture的内包版本对齐255；Cecil仅只读原游戏程序集与fake候选，不运行Unity生命周期。runner使用显式游戏Managed/BepInEx依赖、fresh直接TEMP输出，三负控只改临时源码副本；清理先核根/全部leafSID、reparse/类型及消费者再退役scratch，保原raw/result，清理阻断不计PASS。普通技术移植不增加产品guard/寿命或收益框架。

编辑40+20调用预算到界后PARTIAL，主控已完成剩余文档/登记并融合已接受PR801/Gate组合。首轮冻结7fb4b8d5实际五项各一次：完整453源码/63资源/18引用、compile0/0错误/102警告；四fake变体正126/0、capture负106/16、own-echo负126/2、attachment负126/5（全compile0，三负run1/unexpected0）、只读Cecil10/0；版本10/259wire255、角标42/0。opcode可达195/0不可达，但主控误把1E Event注册记作channel delta，唯一policy理由失败，整轮FAILED保留。

独立反驳确认只有LiveChannelFor兼容分类兜底Event，因此没有该channel变化；正式Table缺行仍拒绝，必须保留1E Event/ReliableNoNagle注册。只删测试两行错误期望，冻结65ab7e53单跑opcode新输出；未改src/夹具/runner/版本/构建输入，四成功子检查只据空Gitdiff复用，不冒第二轮全跑。源码/实际Peer与body接线、原断言不删/负控隔离/正常清理结构及首轮原始JSON/5run日志均独立限定确认；不以计数代语义或实机。

r2仅opcode实际exit0：195值可达/0不可达、194策略/reasons0/92delta/unclassified1；11parser/7policy变异均caught，真实删Goop分发负控unreachable1/exit1，sourceCopies0/filesystemMutations0。主控在检查期间只改专题，使wrapper exit1、after仅doc dirty；候选接受层BLOCKED保留，不声称clean pass。随后doc-only冻结 `e4a903d4`，机械Git比较65ab..e4的src/tests/tools/构建/资源空diff、clean；不再重复测试。精确应用整合树并比对index/worktree与e4、src/tests/tools一致；修后opcode及输入复用另作独立限定核。

首轮输出 `TEMP/etgm-triage-20261110/consumable572-r1`、`TEMP/etgm572-current-clr-r1`、`TEMP/etgm-consumable572-build-r1` 及候选build角标，r2两文件在 `TEMP/etgm-triage-20261110/consumable572-r2`。仅留light与活跃DLL，临时源码/EXE按runner退役；实际owner/reparse/消费者盘点只保checker来源。旧222/395/126结果仅历史。R1/R2仍未勾，未WINDOW/部署/发行，旧失败与清理拒绝保持。

## 原PR历史（以下不改口径）

## 大白话与边界

自己捡心、护甲或弹药时，原游戏已经给收益并在身体上闪一下；队友端只处理地面物体消失，没有那一下闪光。这里补的是“这次真正闪了什么”的事件，不是再给队友一次血、甲或弹药。

只承接原73半心、85整心、120护甲、78普通弹药、600散弹药的HealthPickup/AmmoPickup真实调用。保原拒绝、混合heal/armor选择、HealthAndArmorSwapped、mode和收入/库存；不从血量变化、id、grant回执猜发生，不制造远端PlayerController，不扩所有物品VFX/音频/near UI。

## 原源与资源

- `decompiled/HealthPickup.cs:151`：真实成功路径调用PlayEffectOnActor；`:162`先保拾取前是否缺血再选healVFX/armorVFX，`:188`与`:203`保单甲/单心，幽灵`:153`早退。
- `decompiled/AmmoPickup.cs:84`：已拾、空枪/满弹/不可补弹先早退；`:153`实际pickupVFX非空才调用。原散弹队友收益不是观察者这次闪光。
- `decompiled/GameActor.cs:920`：receiver加五形参为原调用栈；SpawnVFX、MiddleCenter/body.WorldCenter、parent、HeightOffGround0.2、AttachRenderer、localPosition量化0.0625原样复用。
- 原票被动UnityPy实际824项数据库：73/85为VFX_Healing_Sparkles_001；120为VFX_Item_Pickup；78/600为VFX_Ammo_Sparkles_001。三者自动ONCE clip、SpriteAnimatorKiller、onlyDisable/fade/delay均0，无SmartOverheadVFXController和帧事件。资源不改，本轮不把旧资源核对冒新原生验证。
- `decompiled/SpriteAnimatorKiller.cs:187`/`:227`：实际动画完成→Cleanup→Despawn；`:145`先解除身体挂接。`SpawnManager.cs:274`对非池实例走Destroy。观察端用非池SpawnVFX，以免ghost先毁使native池留已毁child；自然动画/终点代码仍原版，但不声称池化行为/分配成本与原版一样。

## 候选与实际代码

原诊断`c9a4ca66`，在fresh main tracked/index0、HEAD=origin/main `d88ebf67`时建立自有sparse `etgm-572-consumable-runtime`；正常merge接续`1f168c95`。真实产品`e6b477ac`六src198增2删，两个新产品文件，没有新增产品try/catch、通用反射字段表或自造时长。

- `src/EtgMultiplayerConsumablePickupVfx.cs:15`：仅安装HealthPickup/AmmoPickup.Pickup；转译真实PlayEffectOnActor原入参同栈加当前PickupObject，原函数调用一次及返回值保留。只在真正发声光的调用到达后按实际effect字段引用选择三类VFX；原收益方法不重写。
- 同文件`:76`：host/client本人真实事件立即发送；主机按当前Peer的水位去重，分配一个下行序列，广播并本机回放远端；client下行去重后略过本人。Peer水位不是slot静态表，发送单调不因楼层复用归零，ClearEnemies清本端下行接收状态。
- 同文件`:99`：按remotePlayers真实assignedSlot找到ghost/body，以收到的原物品id+所选字段取原prefab；按原MiddleCenter/0.2/附着/像素量化播放。缺身体不造临时玩家或补播历史，原SpriteAnimatorKiller决定结束，ghost先毁跟随清理。没有独立寿命计时器或常驻对象列表。
- `src/EtgMultiplayerConsumablePickupVfxWire.cs:22`：14B单事件，magic/type/slot/kind/revision/sequence/pickupId。IsCompletePacket边界Valid一次，内部只Read强类型事件；没有重复层层校验。Mod安装/shape/dispatcher、World白名单/uplink、Policy Event/ReliableNoNagle全部接通。
- 候选协议222/0.222.0，独立0xD9。#665已占221；原生会话明确#642改0xDA/154、D9留本票。现有0xD8只消费attached=false的poof，与本attached=true拾取闪光不合并。

## 验证状态

当前进度：已勾 2/4（本轮 +2，仅S1 STATIC、S2构建/有限离线）。真实产品与完整构建已交原PR573；Anscombe独立真实源审有限接受S1，S2见下面实际红绿，旧诊断不代产品通过。原R1/R2双端五物品、实际挂点/画面/自退与历史恢复均未执行。未用WINDOW，N/T不适用。

实现由主线程负责，测试writer在独立`etgm-572-consumable-tests`，命令executor与source-STATIC分开。唯一完整构建仍为`etgm-414-audit/tools/build_review_candidate.ps1`的PlanOnly→full，显式本票已提交src、fresh直接TEMP、不Retain、不读主树dirty。原生owner明确信箱允许纯TEMP完整编译、自己不独占；不据瞬时EtG0自行认释放。

Russell独立实际执行唯一#414/c9be工具，source `e6b477ac`，PlanOnly→full各一次：395src/63PNG/18refs；Plan exit0，full exit0/0错73既有警告。full PID17952自然EXITED/waited/drained，retained=null（未RetainCandidate）、scratch/DLL自清DELETED，两个根仅result.json，主线程已回读原JSON。根为TEMP `etgm572-vfx-plan-e06951a5-ceb9-4bb4-b7df-0b8499d32d35`、`etgm572-vfx-full-a1a4c877-da9b-4aa1-8fd5-9934b49be520`。只证明完整编译，不代CLR/实际资源方法执行/原生验收；同源不重复full。

测试writer初稿未执行：主审发现假计数负控、默认整根删除原证据、runtime依赖缺项、fake错误挂点参数/空补丁、虚构killer计数与Cecil编译错误等，先定向要求修订，后停止writer并接管重写三文件612行。原稿未提交/未执行，不伪造一次测试FAIL；问题和撤回保留。真实test提交`d47ea53e`集成`09902c77`，完整两产品源编入fake CLR，真实产品installer通过Harmony作用于手写Health/Ammo的真实五参数调用；native本体只Cecil读取，未执行Unity。

Russell首独立实际执行：PS7 AST0，runner exit0，fresh TEMP `etgm572-vfx-clr-f5f9bdb1-ff1a-4e61-92ae-a87b68577aaf`原result.json主线程回读：

| 检查 | 实际结果 |
|---|---|
| 正向真实源＋fake | compile/run0，126检查/0失败/unexpected0 |
| 反转ready阻断capture负控 | compile0/run1，106检查/16普通失败/unexpected0；10份未生成packet故少20条只读字段检查，不把少跑写126 |
| 去owner-echo负控 | compile0/run1，126检查/2普通失败/unexpected0 |
| 去AttachRenderer负控 | compile0/run1，126检查/5普通失败/unexpected0 |
| 被动Cecil＋明确源码接线检查 | compile/run0，10/0/unexpected0；真实native五参数/default、Health5处/Ammo1处调用、candidate原调用一次、killer Despawn及actual Mod/World静态接线 |

三针都命中各自具名断言且没有依赖异常，未用假计数红。fake收益/选择、五物品host/client捕获、Peer水位、统一下行/owner略过、原资源挂点/量化与不加收益都实际执行；fake ready不是原LocalVitalsReady原生验证，接收状态reset在CLR只改managed字段，其生产ClearEnemies接线另作STATIC。没有执行真实transport/原native Pickup/killer；nativeLifecycleExecuted=false，池分配/像素/四端仍未验。fatalError=null，compile scratch已入口自清且目录不存在，仅原result+10个轻量log留根，没有重启/重复full。

Mill独立test-STATIC最终LIMITED_ACCEPT上述有限声明，无必改项。其首意见要求负控新增失败只能落目标前缀，后核整体必须none零失败才PASS，确认依赖断言同红合法，撤回新增集合比较要求；其“mixed仅覆盖full”也按实际四组合撤回。未为理论测试漂移加框架，不改已结束运行结果；fake仍仅selected-source模型，不扩大为完整原生。

独立首轮设计反驳把“receiver加五参数”误读为原函数六参数、将Peer水位误读成slot静态表，并提出同一effect引用应再读混合收益条件。主审要求按实际源码重核，Anscombe最终明确撤回三处误报：实际同栈receiver+五参数、current PickupObject；相同资源字段无论kind仍同prefab且原收益不变；上行水位在Peer，下行只有主机seq且reset已接。结论LIMITED_ACCEPT，无具名必改缺陷；没有据误报添加guard。只读审不独立证明真实资源像素/原生终点/分配性能，其三资源onlyDisable0依据原票被动结果，R1/R2继续未验。

## 写集与收尾

原同步缺口owner明确释放#572/555/560/565且不会并行改本分支；本轮只做#572，其余三张仍诊断，不能声称欠账清零。main/u23/u32、integ/332候选均未修改。公共四文件在本轮较早main0时已写入自有候选，随后owner声明其新片仍忙，本会话披露已有接线并暂停后续公共修改；待其#642提交且main tracked/index0时正常推原topic。owner后明确允许公共文件各自隔离、未来合并协调，D9留本票，#642用DA/#643用DB。没有写main或将最新main误绑定为本轮已编译源。

自有test writer树已在接管/明确tests提交集成后，核绝对路径/祖先与后代无reparse/owner/clean/消费者0正常worktree remove，目录不存在。产品树仍为本轮测试与待推文档输入，收尾后按同口径移除；原所有拒绝根不碰。无新API临时文件，本轮Gitea调用仅内存请求；原JSON/log是最小证据继续保留。

PR只开放草稿，不合并、不推main、不关票、不实机/启停游戏Steam/部署/发行，不写正式资源/存档配置/local/.codegraph。新输出保最小原JSON/log，结束核绝对路径/owner/reparse/消费者后清编译副本；既有拒删不重试。12族全量矩阵尚未完成，文件数/检查数不当产品完成率。
