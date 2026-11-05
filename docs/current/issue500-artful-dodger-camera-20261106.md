# Winchester射击房：独立镜头归属

更新：2026-11-06。refs #500 / #10 / #464 M22 / #14。基线 `2150b17d`，候选分支 `fix/500-artful-dodger-camera`，实际产品 `d732311f` 已正常topic推送并交 [PR503](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/503)（open/未合并、base=main）；本专题不代表主线合入、原生验收或发行。

## 大白话与本轮范围

队友在射击房里，你已经去了另一个房间。旧代码仍把队友踩中的区域事件在你的进程全部执行，射击房的镜头事件因此能把你的画面拉回射击场、隐藏你的小地图。问题不是“队友少看到一个特效”，而是“队友踩的区域不该指挥你的屏幕”。

选择 **C 各自独立**：每端本地角色决定自己的射击镜头；远端占区仍触发共享世界事件，但不触发本端的 `ArtfulDodgerCameraManipulator`。本票不改付款、临时枪、目标、奖励箱、成绩或存档，这些继续归 #10 / #464 M22。普通技术选择已经定好，不再询问方向。

## 镜头/独占输入族矩阵（8项）

下表是去重与范围索引，不是全族终验或完成率。现役源指本轮 main 基线；未合入候选单列，不能借候选替 main 背书。

| 机制 | 原版行为/假设证据 | 现状与处置 |
| --- | --- | --- |
| 射击房区域镜头 | `decompiled/ArtfulDodgerCameraManipulator.cs:28` / `:36`，同进程唯一镜头/minimap | 本票 #500，C；现役 remote area 整体派发造成归属混淆，实际最小改动见下节 |
| 射击房本地进入/退出 | `decompiled/Dungeonator/RoomHandler.cs:863`；Artful `:42` / `:48` | 不改原生 PlayerInCell/Trigger/LateUpdate；网络完整射击入口仍未验，不能由保留源码推成产品通过 |
| Winchester付款/目标/成绩/箱 | `decompiled/ArtfulDodgerGunController.cs:35`；`ArtfulDodgerRoomController.cs:95` / `:145` | 纯同步与账号归属缺证沿 #10 / #464 M22；不新开第二张小游戏结果票 |
| Boss镜头租约 | `src/EtgMultiplayerBosses.cs:1739`，按同房 BossFrame 持有与归还 | 已有独立实现及原票证据，不泛化为本射击房镜头，不接管他会话 |
| NPC对话镜头/input租约 | `decompiled/HutongGames.PlayMaker.Actions/BeginConversation.cs:95`；`src/EtgMultiplayerNpcConversationLocks.cs:145` / `:243` | 只覆盖本端合法 conversation，不是全局小游戏锁；沿 #10，不重做 |
| 失焦输入/瞄准偏移 | `src/EtgMultiplayerBackgroundInputGuard.cs:41` / `:110` | 已有输入适配；不是区域相机事件分流，不为失焦重开票 |
| 个人Pause/图鉴 | #419候选 `src/EtgMultiplayerPersonalPause.cs:17` / `:196` | 实际 PR427 已覆盖 Pause hook、图鉴与失焦入口，未合入；不把旧缺实现说法再次当事实 |
| 选枪/挑战揭示 | #420 / PR428；#459 / PR463；原挑战 `decompiled/ChallengeManager.cs:178` | 已有个人UI保留、去自身慢钟候选；#457 / #458 / #488 / #493也都有实际源码，不在本票重做 |

## 八项判定依据

1. **原版行为**：wiki [Winchester_(NPC)](https://enterthegungeon.wiki.gg/wiki/Winchester_(NPC)?action=raw) 是射击游戏覆盖入口，本轮 Jina Reader 返回200。相机行为以只读反编译 Artful `Trigger:28` / `LateUpdate:36` 为准；wiki写四发四目标，不据此改变房参数或奖励。
2. **单人假设**：`RoomEventTriggerArea.Trigger:41` 只接收区域序号，不接触发玩家，原生单人/本地双人共享一块屏幕。网络四席独立探索时，共享世界触发和个人镜头不能继续共用这个归属。
3. **多人破坏点**：现役 `ObserveNetworkRooms:531` → `TickRemoteRoomEvents:547`；仅本地活人同房早退，远端身体命中格后旧 `:557` 整体 `area.Trigger(i)`。该方法 `RoomEventTriggerArea.cs:41` 逐个调用全部事件，Artful后续就写本端唯一镜头、小地图。
4. **候选代价**：A任一占区全端切射击场，需相机裁决/传输，拉走不在场玩家并隐藏其地图，无存档变化；C本地占区决定本地视图，不改协议/数值/UI结构/存档，旧端仍有旧归属错误，需安装新候选但不新加混版门；D多人禁用区域镜头，不需wire，却删掉原射击构图。只比较这三种，不另造个人镜头同步框架。
5. **推荐**：C只切开世界事件与本地镜头的责任；A影响无关玩家，D削弱原内容。独立审查已更正初始“纯同步”分类为 `OWNERSHIP-SPLIT / 新语义`，不是由主代理标签替代反驳。
6. **影响面**：仅 `src/EtgMultiplayerRooms.cs:557`，4行加入/1行删除，净增3行；实际语义是在既有函数内循环 `areas[i].events`，只跳 Artful 类型，其他事件保原顺序和原区域 `i`。协议151/版本0.151.0与报文布局不动；无helper、ThreadStatic、全局camera guard、try/catch、额外数据校验、数值或资源改动。
7. **静态判据**：只过滤单事件，不丢整个area；本地原生进入/释放保持，远端资格和函数后半清null敌、timed wave/clear/unseal完全不改。完整真实方法fake与全编译只证明这些有限源逻辑，不证明实际镜头像素。
8. **待实机**：正常双端各自进区/离区，在下述延迟reward窗口观察另一房玩家镜头/minimap不动，触发者仍原生缩放并在退出/完成归还。用真实动作与位置/手动控制/zoom/minimap观察，不强制Completed、传送或强杀；本轮不执行，R1保持未勾。

## 实际资产与可达反例

- UnityPy **1.25.4** 只读 `EtG_Data/StreamingAssets/Assets/shared_auto_001`：`WinchesterRoom_Joe_003`，25×22、93个placed object、roomEvents=0。
- placedObjects[0]以 `nonenemyBehaviour` 绑定 `ArtfulDodger_CameraPoint`，根只有Transform/Artful组件，`linkedTriggerAreaIDs=[0]`，实际 `OverrideZoomScale=0.75`，房内camera位置(17,11)、spawnChance=1、无instancePrerequisites。
- area0为40格完整矩形，x=5..8、y=7..16。placedObjects[84]也是同area link，但NPC根及四个子对象无 `IEventTriggerable`，按原 `AddGameObject:49` 不成为该区事件。本房静态已知可派发相机，**混合世界事件只作为fake回归，不冒称本房真实存在混合owner**；未穷举其它房/运行时动态加入。
- 正常路径：host先真实Activate射击房，发弹后离房；`ArtfulDodgerGunController.cs:67`销临时枪并开`:39`延迟reward，末发弹仍存活则最多等待5秒BraveTime；`ArtfulDodgerRoomController.cs:41`已激活camera，`:86`到reward才Completed。这段实际原生允许的窗口里remote仍占area0，而local已在另房，旧派发静态可达，不依赖未来小游戏同步或测试强改状态。
- 独立反驳排除了本地同房早退、BossAssemblyHolding、普通conversation相机门和失焦输入门；源链静态可达与资产绑定由不同只读审查者核实。尚无原生复现，不能写真实“已修复画面”。

轻量资产结果：`%TEMP%/etgm-artful-dodger-probe-20261106-a/artful-dodger-room-binding.json`。只提交文字结论，不提交probe/游戏资源/反编译体。

## 交付与验证

- 当前产品最小改动已明确单路径提交、安全检查、正常topic推送并核PR503 head一致；独立静审接受4行diff的有限S1范围，未发现真实可达的世界事件/顺序/继承或本地进入/归还缺陷，不为列表理论风险加guard。S1/S2仅STATIC＋fake，R1未验，票面本轮共+2，不计原生完成。
- 独立执行PR417工具 `c9be5d38`，先PlanOnly后full；两个入口真实exit0，389源/63PNG/18引用，full `ran=true/exit=0/terminal=EXITED/drained=true`，0错误/73警告，无RetainCandidate，scratch/DLL自清。Plan只核输入与编译规则，不冒称执行编译。
- Plan结果 `%TEMP%/etgm500-plan-b107343837a945098b50a21382c814c5/result.json`；full结果 `%TEMP%/etgm500-build-ffdcd5a48a954972a30c589485fa0bc9/result.json`。主代理已回读实际cases/inputs/fixture字段，两根仅留result.json。执行者实测PS7 7.6.5、主代理7.6.9，均显式固定pwsh.exe/no-profile。
- 定向测试编写与命令执行分离；同一完整真实Tick/IsLiving方法夹具 **38项旧7失败→新0**，两轮compileExit=0，旧testExit=1/runnerExit=1、新testExit=0/runnerExit=0，不是把编译失败或工具拒绝当红例。R1未执行。未启动/停止游戏或Steam，未执行Unity/Wwise/游戏方法体，未部署、发行、写存档、改规则、推main或合并。
- 初版runner把SourceRevision也要求已有新camera guard，旧基线会在编译前拒绝；第二版又同时编译已含fixture的combined和fixture，并缺原area.Trigger替身。主审均在执行前发现并修正，**没有跑、不记产品baseline失败**。最终取消产品形状门，完整提取实际Tick/IsLiving方法，只编译combined；fake用global IEventTriggerable、HashSet/List和原area fanout，镜头只记Trigger调用，mixed世界事件保顺序/index。
- 定向输入采用实际40格矩形和合法slot2/3，另核同房活人早退、倒地/ghost/dead非早退、无/空body或areas、非命中、清null敌、timed waves及正常unseal。镜头类型/世界事件fake不执行LateUpdate或游戏方法体，本地镜头原生进入/退出仅静态核验，测试不冒像素通过。
- 旧7项失败分别为camera-only、mixed exact/derived、多area、local downed/ghost/dead的镜头Trigger录数，均是同一归属缺陷的不同输入，不是七个新bug；世界事件顺序/原非零index及清房条件正控均保留通过。初版尚未执行的工具错误与真实旧红分开记录。
- 旧结果 `%TEMP%/etgm500-914963f08a8746888bc2f7955e63def9/result.json`；新结果 `%TEMP%/etgm500-a7919aec2ca04906a6cc879817a1ad5b/result.json`。命令 `pwsh.exe -NoProfile -File tests/test_artful_dodger_room_events.ps1 -SourceDirectory <etgm-500-audit仓库根> -OutputDirectory <fresh etgm500-GUID>`；旧轮仅多 `-SourceRevision 2150b17d`，**SourceDirectory不是src**。两轮同步csc/EXE均完成、cleanupConsumers=0、executionError/cleanupError=null，提取源/EXE自清，仅保result/compile.log/test.log，主代理已回读。
- 第三独立只读审查者接受38项及runner的有限STATIC范围，复核源提取、真实fake契约、旧红不是编译失败、世界/unseal正控和两轮清理。实际两轮由独立执行者运行；主审和静审只读结果，没借静审冒称重新执行，也不要求罕见防御框架。
- **未用WINDOW**；没有双端采样窗口，N/T与采样间隔不适用。

## 清理边界

两个新稀疏树在checkout前排除local/assets/build/decompiled；不复制主树在办文件、不改旧local准入或旁路prune。候选树保留供开放PR审查；测试树是本轮两份测试的重复工作副本，最终仅候选tests版本实际执行。测试/构建均用独占fresh TEMP，提取源/EXE/scratch/DLL自清，保轻量结果，不回头清旧目录。

资产worker两次清理调用均在执行前被策略拒绝，未删除；探针、中间JSON和最小结果仍留，记 `BLOCKED_BY_POLICY`，不改方式重试。此前#493及更旧清理拒绝不再触碰，不将未删包装成全部清空，不统计回收量。

最终回收自有重复测试树 `../etgm-500-tests` 与API payload目录 `%TEMP%/etgm-artful-api-ce88c713be84475497a4ad2e1a26b2d0` 的整条命令又在 `CreateProcess` 前被策略拒绝，**核验与删除均未执行**，两项保留 `BLOCKED_BY_POLICY`，不改方式重试。重复测试树内两份未跟踪旧测试不是继续运行入口，最终已验/已推版本在本候选tests；API payload仅为已回读的票面/PR输入。当前候选 `../etgm-500-audit` 保留供PR503审查，不将这三个树/目录作为永久证据。此前fake/PR417自清真实完成分开记，功能2/3与原生未验不变。
