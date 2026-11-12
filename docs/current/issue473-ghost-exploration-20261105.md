# #473：幽灵模式 S3 探索、固定救援与双地图标

## 当前接收（2026-11-12）

已通过PR867合入并关闭#473及原478，5/5(+0)仍有限静态/构建、实机未验；不代可移动ghost或S1/S4/S5。接受后主控按来源/绝对路径/owner/reparse/无消费者退役当前badge重复log、旧848 DLL及结束W-stage DLL，保Git失败/当前轻量原文、当前473/回退849 DLL。新editor W含385 tracked local，未force移除或绕prune，当前保留原因是受控清理尚未评估；原历史保护拒绝不续删。

当前进度：已勾 5/5（本轮 +0）。原PR478正常融合已接受PR854；主控记录候选`b87c47a4`，暂存补丁在PR864后当前组合应用，30deliverable路径与受检候选一致，并保原PR478祖先。Wire255/Compatibility263/Plugin0.263.0；当前Goop与PlayerMeshes已接受变更保，不回退。

- 首轮真实W完整460源/100warnings/0diag、探索6+6内存负控/地图2+7/S2六文本测试、Boss78/0/NumberTwo62（common54）通过；Cookie/Hero/Chest三切片compile1/runtime未达，整轮FAILED保。
- 独立归因后只四测试闭包维护，r2 Cookie80/Hero1434/Chest137均compile/test/outer0、0FAIL，warning26/15/31；独立修补/原始结果限定核完。主控比较只四测试路径改变、src段未变，r1六成功按相同实际输入复用，不冒重跑。
- 锚点/专用复活/wire及探索/双地图接线分别独立limitedconfirmed；完整footprint helper/原生移动/时序/安装/副作用未验，不加guard、不扩S1/S4/S5。
- 已应用新组合不是旧W HEAD直接通过：受检166e53e0，当前完整460源/63资源/18引用/compiler0/0diag100warnings、版本角标42/0+wiring5/0.263.0，child/outer0、执行前后clean。原文独立核confirmed；应用/完整复用合取在该核unverifiable保，主控实际30应用一致/原478祖先/受检subset空diff另记来源，不冒其亲验或整体正确。旧5/5只是原静态/构建，全部实机未验；原失败/清理BLOCKED保。未部署发行/WINDOW。

## 原2026-11-05记录（历史范围，不作当前排期/协议）

## 范围与基线

本轮仅S3，S0 #466/PR468与S2 #469/PR471保留open、不合并、不重做。候选基线`d4f43e5585b2dc994496091403a089ca0ea40690`，独立worktree `../etgm-473-ghost-map`，分支`fix/473-ghost-exploration-r3`。期间origin/main推进到`755aeb62`，差异仅#93 Bosses/专题，未改本票目标文件；共享Bosses及后来出现的高级枪龙夹具在办改动均未触碰。

原三轮BLOCKED因把主树任何dirty当全票阻断，历史记录保留。用户本轮明确**按目标文件判冲突**，其他文件不阻断自有worktree编写/编译/提交。已按此继续。Goal工具只有complete/blocked/paused、没有active恢复接口，实际返回仍blocked；不伪称工具状态已改，不以此阻止获准实施。

## 设计修订与实现

| 判据 | 实现与证据 | 静态边界 |
|---|---|---|
| C1 活人探索并集 | `src/EtgMultiplayerRooms.cs:402`真实本地入房即时记录，`:468`按本地完整脚印/远端已有准入累积本层集合；0x74 bit16，`:622`增量/周期快照同源，`:666`mask31，客机只消费主机位 | `hasEverBeenVisited`在原生REOBSCURED被清，不能作历史；永久秘密身份用WasEverSecretRoom/SECRET，换层与ClearNetworkRooms清空 |
| C2 禁区与自身揭示 | `src/EtgMultiplayerGhostExploration.cs:30`接原生MovementRestrictor，逐真实像素步检查完整碰撞体；`:154`只替换HandleRoomProcessing内的五类房间调用，保留原状态机/ambient | 普通玩家调用原方法；远端合成OnEntered/OnExited不经此替换，保持活人事件。S3不设置IsGhost，移动能力仍待S1 |
| C3 锚点/救援 | `src/EtgMultiplayerLifecycle.cs:549`本人倒地时冻结HitBox中心；`src/EtgMultiplayerVitals.cs:319`0x34尾部8字节，`:333`边界校验，主机按death episode接受；`Lifecycle.cs:369`目标锚点 | 找人/pulse/持续/HUD及`src/EtgMultiplayerNames.cs:294`提示均读anchor，救援者读当前位置；救起回尸体，清旧房/出口状态，保留#413落坑收尾 |
| C4 双标记 | `src/EtgMultiplayerGhostCorpses.cs:29`本地/远端固定尸体与尸体点，`src/EtgMultiplayerMinimap.cs:48`移动ghost点/普通远端点；同identity/deaths/floor冻结 | 尸体可见性来自尸体房，不借移动ghost；复活、楼层、断线、结算回收；地图tick有gameOver门，不会清后重建 |
| C5 验证 | 两个源码checker、13个真实源码内存破坏负控、独立静态审查、只读Cecil与TEMP私有完整编译 | 不等同真实Harmony安装、输入、移动、像素或联机通过；全部运行期unverified |

### 关键反证

- 原自算斜向插值会漏native实际经过的轴向像素。最终不复制算法：`decompiled/SpeculativeRigidbody.cs:22`的MovementRestrictorDelegate由`decompiled/PhysicsEngine.cs:1339`对真实stepList调用，包含速度余数、碰撞续步和ImpartedPixelsToMove。拒绝时引擎在禁区前停止，不传送。尸体所在秘密房只作已有位置的离开口，进入非秘密房后撤销，不能用这条例外再进入秘密房。
- 简单visibility/occlusion不足，房内renderer/light/particle由`decompiled/ObjectVisibilityManager.cs:152`更新。ghost走allowEngagement=false，保留显示，但不冒称“没有任何Behaviour启用”。`GhostRoomEnter`保留TileMap选择、音乐及额外出口处理。ghost自己不置原生m_currentlyVisible=true，否则后续活人OnEntered会跳过BecameVisible/engagement；复活交还原生时才置true，使后续普通退出正确回落。
- corpse prefab含DebrisObject，裸SpawnDebris会注册全局debris/回收。实际只新建表现sprite，用原prefab视觉和原角色现有终帧，不创建PlayerController/HealthHaver/交互对象。偏移以同一body相对root减hitboxOffset，不能用远端netPos与插值sprite相减；同episode不再改尸体坐标。
- 原“只有四处目标位置”遗漏了Names里的长按提示，同步改为固定anchor，避免实际救援在尸体边、提示却跟ghost走。一次性visual清理不能清本人锚点，否则重发0x34会变原点；锚点由生命周期拥有。
- 0x60为run范围，旧life可跨加载到达，保留头12..15用于anchorFloor；目标/尸体要求本层。record56、VitalsRecord104、恢复core56及存档格式未改。楼层checkpoint既有续局仍经`HostContinuation.cs:499/606`与`Floors.cs:644`的PrepareCoopFloorLoad结束旧倒地，不补写新存档字段。

## 协议与验证记录

- 开始时main151、开放候选最高161，临时选择162。提交前重新fetch/读全部开放PR，其他会话候选已用162–167，本票改**168**。旧162编译不当最终候选，最终DLL用Cecil读取Revision核对；未改别人的协议/PR。
- 构建工具只读开放PR417 worktree的同名`../etgm-414-audit/tools/build_review_candidate.ps1`，tip`c9be5d38`。只AST读取build_and_run声明，不执行该脚本。工具21项静态检查通过；main旧入口仍不符合本任务输出边界，旧BLOCKED不改写。
- 本轮独占TEMP根：`%TEMP%/etgm473-final-a7c3b74344c647ec84f0bbda704d5ab1`。PlanOnly/编译均为391源、63PNG、18引用；完整产品编译0错误、73个既有警告、compiler EXITED/drained，scratch清理。r1为自算扫掠首版（编译成功但独立源审发现漏格），r2改原生MovementRestrictor，r3含最终锚点/提示但仍162，r4已168，r5补复活原生可见flag交还，最终r6内联两个单用地图helper。旧版本未实机、无假失败改通过。
- `python -I -B -X utf8 tests/test_ghost_exploration_static.py`：6项源码接线合同/6个源码变异拒绝。`tests/test_ghost_map_static.py`：2组地图合同/7个源码变异拒绝。负控不改磁盘、不靠toy字符串替代实际源码。检查的是产品接线/返回/布局/清理，不运行游戏。
- 只读实际Assembly-CSharp Cecil：HandleRoomProcessing的PlayerEnter2、PlayerExit3、OnBecameVisible3、OnBecameInvisible1、PlayerInCell4；delegate签名为`(SpeculativeRigidbody,IntVector2,IntVector2,ref bool)`，实际PhysicsEngine.LateUpdate调用1处。未运行产品程序集、未测试Harmony安装。
- 独立审查已确认逐像素修复、额外出口、复活显示、checkpoint边界无S3阻断。地图额外静态审查确认冻结坐标、episode/floor回收；远端life匹配peer身份、本地优先同episode主机anchor已补。最后一轮独立复核确认helper内联等价、旧测试锚点参数位置/类型正确，无新增静态阻断。
- 既有RescueInteraction/HUD/RecoveryCompletion/RoomAdmission/BossCoopDeath测试桩及Lifecycle/BossAssembly/ExitGate/Sharing反射调用同步锚点接口与固定目标；其旧ps1 runner仍写build/生成SHA，**本轮不运行**，也不以桩编辑声称旧套件已通过。未绕过取消的hash门。

## 未验收与交叉

没有启动/停止游戏或Steam、探针、部署、联机、存档读写/复制/迁移/删除；没有写共享build/local/product-compile.rsp、正式插件或资源。最终r6观察到他人双端EtG仍在运行，先跑PlanOnly；确认无其他compiler后仅作获准TEMP私有串行编译，不控制其进程/共享路径。不改AGENTS、README规则或decompiled。外部设计稿仅按S3修订，不进入Git。

真实移动/门口/长廊/秘密房内倒地、房间灯光、原角色与飞船终帧、local/remote地图、救援落点、重连/超时/换层/全灭均待实机。空间激活和原生回调完整副作用仍unverified；S3不启用IsGhost，不能把边界源码当可移动ghost已完成。S1仍须清输入/移动锁、原生ghost回拉及灰染；S4弹幕/S5完整边界另票。本轮未用WINDOW，不倒填N/T。

## 交付与清理

当前进度：已勾 5/5（本轮 +5），仅C1–C5静态/构建部分；全部运行期仍unverified。按此更新#473；PR保持open，不推main/合并/关闭票。产品11文件增541/删32行，只提交列明源码、测试、专题及短状态，无二进制/凭据/原始游戏日志。每个待推commit执行仓库安全检查，推自有分支并核远端tip；main后续#93提交不被覆盖。

最终r6候选DLL/result保留作为开放PR审查输入。已核绝对路径、祖先/子项重解析点、同用户所有权和无活跃命令行消费者；工作者旧草稿已整合并撤销，两个自有worktree均clean。随后合并清理命令在CreateProcess前被环境保护拒绝，未执行worktree remove或TEMP删除，**清理BLOCKED，不换方式重试**。因此自有`etgm-473-map-worker`/`etgm-473-ghost-map`与TEMP旧r1–r5/PlanOnly/API输入仍在；前两者和旧输出只是待清理副本，不冒称必要运行输入。local/.codegraph/他人树未动，清理受阻不改变5/5静态结论。
