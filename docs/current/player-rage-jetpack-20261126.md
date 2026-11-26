# 愤怒脸谱与喷气背包真实来源

第十四轮基线`2b66ee87`，实际PR1686，统一compat371/wire255。#519历史3/4、旧窗口及失败不改写；#483当前0/4，离线核验仍在进行。本文说明产品与证据边界，不替原生判据。

## #519 真实353脸谱

旧Meters在Rage位持续期间每秒重建脸谱，不能表示原生再次受伤刷新与原实例退出。现从真实`RagePassiveItem.HandleRage`迭代器及`HandleReceivedDamage`捕获`instanceVFX`与`m_player`，注册实际animator；不从伤害累计或装备卡构造对象。原coroutine仍在玩家上运行，Drop只解除伤害订阅，不能因物品已离背包就删脸谱。

原`m_elapsed>1`调用`PlayAndDestroyObject("rage_face_vfx_out")`后清item引用，但out动画仍活着；新通道跟踪该对象直至池OnDespawned/销毁，允许退出中的旧脸与新受伤产生的脸共存。真实SmartOverhead Update的reload UI偏移也由source实际姿态采下，不在remote猜UI状态。接收只建sprite、不跑远端伤害/强装填/属性协程。

0x28 State承接真实sprite/clip/frame/位置/旋转/scale/颜色/可见/深度；0x29可靠Event承接出生、clip/显隐变化和终点。事件先入逐目标队列，仅SDK接受后退休目标；拒收目标不被后续事件越过，其他目标继续。slot退休同时清旧来源和旧目标。每slot事件序号高水位过滤迟到State，终点移除对应instance view；未保永久逐实例墓碑，不按instance全局大小判断另一脸是否活着。

独立Huygens核原caller、池OnDespawned/复借、out尾部、Drop独立协程、父挂点与偏移有限接受。主线发现后撤回的`rageFaceEndedInstances`曾因虚构END10后State11而加入，会误伤多item逆序结束；真实迟到State为seq9，测试和代码均已纠正。事件队列只有Tick发送，插件Update在gunSoul reset phase<3提前return，普通State走原Broadcast屏障；不新增重复guard。

作者真实CLR118/0，六有效负控NoCapture8/2、ReferenceOnly110/16、InventoryOnly110/6、KeepTerminal118/6、NoUiPose118/4、ForgetOnReject108/8。首独立34/2为夹具错把first END/second OUT/third Birth三事件写成两包，及在5帧out剪辑取Frame5；修fixture不改产品后独立green118/0。首ForgetOnReject变异编译失败、首KeepTerminal变异未命中而118/0，均保留为无效负控，不能计成功。

独立Anscombe另执行前五负控，结果依次8/2、110/16、110/6、118/6、118/4；均compile0、test1，命中各自目标，scratch已清。ForgetOnReject仍仅作者执行，不混称独立六负控。上述可靠性限现役身份与发送边界，不证明恢复握手各阶段端到端无损。

UnityPy1.25.4只读9项成立：实际数据库353→VFX_Rage，root含SmartOverhead；clip25使用sprite190–200、clip26使用201–205，均无帧事件，collection固定同原资源。`RageFaceRetirementTests.cs`现承接完整产品与摘取原生类，旧`test_rage_face_retirement.ps1`转现役入口；原#1648旧结果固定历史不改，原烟/身体色保留。

## #483 106喷气背包

JetpackItem是PlayerItem。source枚举本人activeItems定位真实106及私有instanceJetpack；帧末采真实三件已更新的sprite/clip/frame、各层姿态与最终深度。DoActiveEffect停止postfix立即采终点，周期空状态只在曾活跃后重述，从未使用时不发空包。非END_TIMES的原DoEffect创建、切换/Drop/END_TIMES的原DoActiveEffect撤销均留原玩法执行，不在remote调用飞行、goop或冷却。

0x2A State携三部件；consumer保原JetpackAttachment树，额外anchor读取当前最终body当前sprite帧的jetpack定义，逐部件贴真实当前sprite并应用深度残差。禁用/销毁remote animator，不从第0帧任意播放；保原floor的TileSpriteClipper，禁其自动LateUpdate以避免重复更新Z，每次应用后显式调用原DoClip。裁剪函数内部几何/UV及真实像素仍属R1未验，调用边界不是裁剪输出验收。

独立James核资源：root collection为-5010309239192881172，sprite438/439，clip38两帧；exhaust与floor共collection-5723483088783401631，clip7/8各四帧，sprite36–39/37–40；floor原GroundDecal逐帧clipper。初报“clip38/7/8被限制为2/4”是把frame变量误读为clip，已撤回且未据此修改产品。接收使用三个固定原模板collection，不新造通用registry。

独立静核对integration实际Install、world allow、shape、双向route、TickGhosts后consumer、slot/连接/会话/层清理及原组件保留未发现新增静态阻断。作者三源build622/0错48警通过；初fixture手置instance、空send及clipper布尔桩不满足源绑定验证，正在改为真实JetpackItem/PC附着方法与实际采发收展示链，当前不把初稿当S1/S2通过。

前worker曾误写两新未跟踪文件到主库，经确认仅其自身新文件后迁回隔离树；主库原tracked未改，历史`tools/_review_ildump.ps1`未触碰。该writer终态后新writer重写，保前稿问题说明，不把移动当完成产品。

## 共同边界

组合`d797f459`独立626源/63PNG/18引用、0错48警，compiler0、scratch/DLL已清；属于离线构建。真实Steam、双端same tick/像素、frame间隔和正常难度全流程均未验，未用WINDOW。PR合入后按现行口径行政关功能票，原未勾/旧失败保留；全项目审查和父总表继续。
