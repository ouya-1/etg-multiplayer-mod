# 第三方 Mod 兼容性矩阵 · #3418

**开房前：主机和所有客机都应关闭 Gungeon Go Vroom 的 `Optimize Goop Updates`。** 本批修的是弹药架补丁组合，不是地面液体同步，也没有解决 GGV 固定键补弹。配置、受限玩法和后续验证见[运行时限制](mod-compat-runtime-limits.md)。

样本索引基线 `582f39672`，首批集成基线 `e1a92ddeb`（中间仅文档变化）。版本标识仍为 **v0.412.0 / compat412 / wire255**。这里的修复指本批源码，不追记到已发行的同版本包。未部署、未启动游戏、未执行样本插件入口，未用 WINDOW。**最高 E4，不表示任何一包已实机兼容。**

## 怎么读表

- **E0** 文件身份；**E1** 元数据、签名或单点；**E2** 调用链与风险；**E3** 从实际方法体确认的条件冲突；**E4** 具体修复及离线正负控。E5 真实同装、E6 联机业务均未验。P0–P3 按风险和处置优先级排列，不是失败率。
- 根清单取自 31 个 ZIP，30 包含 37 个托管 DLL 条目，1 包仅资源。基线交叉索引有 **221 个重合目标签名、1,125 对补丁**（1,005 对签名已解析，108 对重载未定，12 对混合选择器）。表中重合数按包列出，同一目标可见于多包，不可相加当作全局总数。零重合不排除替代协程、反射、预加载改写或资源差异。
- **183 条 UNKNOWN** 另计，不是 183 个已证冲突。本仓 24 条来自 8 个物理站点（拾取、光束、影子更新、计时）；第三方 159 条中，99 条缺重载、27 条动态实参、21 条混合选择器、12 条其他未定。先核真实实例、生成归属、商店与关卡，再核性能计时和 UI。此为修复前索引，不能与本批 Stage1.6 的源码开放站点直接换算。
- 根依赖：M = MtG API，A = Alexandria，G = Gunfig，V = GGV，CC = Custom Characters，N = No Base Specific CC Breach Effects，R = Reskin Switcher，AM = Ammonomicon API，J = JuneLib。数字为声明版本，↓ 表示低于样本版；同版也不保证运行时绑定。B缺 = 样本不含 `BepInEx-BepInExPack_EtG-5.4.2101` ZIP，不代表宿主无框架。

## 首批九项：一个门禁、八条产品路径

以下均限 E4。测试链接指向可复核入口。组合夹具使用自编匹配器、替身或投影，不运行第三方 Mod；使用真实补丁框架也不等于安装了对应 Mod。

|范围|已核的契约|不作何种推断|
|---|---|---|
|#3419 [Stage1.6](../../etg-test-lab/contracts/test_stage1_6_harmony_patch_inventory.ps1)|以固定 Git 源码和独立审核表分别核基准与候选。天降 Start/Update、两束 LateUpdate、紧随其后的 Superhot 均核顺序和角色；新增 ILManipulator 两种合法签名与七个反例。|动态反射和未达站点仍列为开放，不能把审核例外当作成功安装。|
|#3420 [GGV 弹药架](../../etg-test-lab/offline/Gameplay/test_ggv_magazine_rack_il.ps1)|`MagazineRackKeyILManipulator` 原位修改 Update/LateUpdate/OnDestroy 的 4/1/2 处键；双序复现旧分支异常并验证新标签、异常区、分架和销毁。|GGV 的 `InfiniteBeamAmmoFix` 仍查固定键 `"MagazineRack"`，不是联机每架独立键。|
|#3420 [Planetside 个人宝箱](../../etg-test-lab/offline/World/test_chest_spew_planetside_il.ps1)|`Chest.SpewContentsOntoGround(List<Transform>)` 只改唯一精确 `SpewLoot` 调用；双序核原生与包装各一次，缺失、重复、宽重载不误改。[鼠箱](../../etg-test-lab/offline/Gameplay/test_plan_2362_rat_chest_per_beneficiary.ps1)另核受益人。|未覆盖第三方直接接管开箱、额外奖励和双端实物归属。|
|[PunchoutStars](../../etg-test-lab/offline/Gameplay/test_gc_armor_punchout_order.ps1)|保留 `HealthHaver.ApplyDamage` 及穿甲插入点；检查伤害作用域、两种顺序及异常恢复。|不是全弹丸、穿甲或联机伤害验收。|
|[Blanks](../../etg-test-lab/offline/Gameplay/test_gc_reflex_blank_order.ps1)|保留 `PassiveReflectItem.ReflectBullet` 及连续参数，原生调用返回后观察一次。|不修复其他空响饰品对空玩家的解引用。|
|[Pogo × GhostForm](../../etg-test-lab/offline/Gameplay/test_gc_pogo_ghost_order.ps1)|保留 `GameActor.get_IsFlying`，只在 `GetBaseAnimationName` 的飞行动画分支掩蔽网络幽灵飞行；保留 `IsGhost` 改写。|不推断实际动画帧或 Ark 切层结果。|
|[HuntDelta](../../etg-test-lab/offline/Gameplay/test_hunt_accepted_delta.ps1)|`ProcessKill` 按实际增量现场取值，正常返回才发布；覆盖过滤、嵌套、异常和事件/ACK。雕像路径仍为 Postfix。|不覆盖 SaveAPI 自写旗标、任务重掷或存档生命周期。|
|[DeathPage](../../etg-test-lab/offline/Presentation/test_death_page_ownership.ps1)|`InitializeDeathPageRight` 原体被跳过时不重排未知归属的装备格；左页计数独立，不写背包和存档。|不保证第三方自绘格子次序或双端 UI 一致。|
|[WeaponWheelSelect 1.1.0](../../etg-test-lab/offline/Gameplay/test_compat_weapon_wheel_guard.ps1)|可选工厂守卫核插件、程序集和四参签名；联机仅转发一次，离线保留轮盘。自编工厂另验真实 Harmony/RuntimeDetour 两种注册顺序。|不覆盖其他版本、已开启的轮盘、下游再次接管或实体输入恢复。|

## 31 个根包

|ZIP|根声明依赖|重合|接入点、证据与剩余风险|
|---|---|---:|---|
|Alexandria-Alexandria-0.6.0.zip|M1.9.1↓|47|综合 API，另软依赖 ItemTips。Glitch Boss 前缀可独立生成台座，商店 Interact/ForceSteal 可绕原体。E3，P1。|
|ApacheThunder-ExpandTheGungeon-3.0.9.zip|M1.9.2↓|25|楼层、道具与钻头 detour；自有迭代器绕过原生参与者和输入修正。E3，P2，仅限替代流程。|
|ApacheThunder-TheGarbageCollector-1.4.5.zip|M1.9.2↓|1|切层后 GC 调度 Hook，不是预加载器。E1，P3，待验切层和重连。|
|CaptainPretzel-Gunfig-1.2.0.zip|M1.9.2↓|9|配置菜单暂停前后有本地副作用；调用原委托不证明输入已归还。E2，P2。|
|CaptainPretzel-GungeonCraft-1.35.1.zip|M1.9.2↓、A0.6.0、G1.1.11↓、V1.7.0↓|79|穿甲、反射空响、Pogo 三处局部 E4；Ark 第二插入点仍有冲突，E3，P1。依赖 GGV，仍须核 Goop 开关。|
|CaptainPretzel-Gungeon_Go_Vroom-1.7.2.zip|M1.9.2↓、G1.1.11↓|23|弹药架安装局部 E4，固定键玩法未修。Goop 先写再拒原体，E3，P0。附带 OptimizeIMGUI。|
|Dallan-Breach_Renovations-1.7.0.zip|M1.9.2↓、B缺、R1.2.3↓|0|大厅贴图，无托管 DLL，不替代 Breach_Extended。E0，P3。|
|Glorfindel-ItemTips-2.2.0.zip|M1.9.2↓、G1.1.8↓|0|反射注册拾取、商店提示；已查两个回调各调原委托一次。提示不代表交易成功。E2，P3。|
|HellfireJune-JuneLib-1.0.10.zip|M1.5.7↓、A0.2.1↓|7|替代发射绕过模块和命中特效观察；普通、镜像每发的实例和来源未齐。替代清房的实际启用条件未定。E3，P2。|
|KyleTheScientist-Custom_Characters_Mod-2.2.8.zip|M1.8.7↓、A0.4.14↓、B缺|1|角色加载和次玩家清理；待核生命、护甲、重连和影子外观。E2，P2。|
|KyleTheScientist-Custom_Rooms-1.0.4.zip|M1.6.1↓、B缺、A0.3.13↓|0|`GungeonAPI.Init` 调 Alexandria 房间工厂，无直接 Hook 也可注册房间。E2，P2。|
|Morphious86-Reloaded_HUD-1.1.1.zip|M1.1.3↓|0|插件标 1.1.0；暂停、恢复、死亡 detour 保留原委托，但编辑和淡出另算。E2，P2。|
|Morphious86-WeaponWheelSelect-1.1.0.zip|M1.1.3↓|0|替代协程绕过禁慢动作，单枪早退可能漏清理。E3，P1；精确工厂守卫局部 E4。|
|MtG_API-Mod_the_Gungeon_API-1.9.3.zip|B缺|15|开箱、弹药拾取事件及 `.mm` 的 Instantiate 改写。待核拒绝后的订阅副作用及实际绑定。E2，P2。|
|Neighborino-Frost_and_Gunfire-1.0.5007.zip|B缺、A0.1.3↓|14|角色、冠军敌和道具；三种 BlankModHook 在原委托后对空 user 调 HasPickupID。E3，P1。|
|Nevernamed-Miniboss_Healthbars_Reloaded-1.0.0.zip|M1.6.0↓|0|小 Boss 血条，两个 getter 未见改 HP；样式未验。E1，P3。|
|Nevernamed-More_Map_Icons-1.0.0.zip|M1.6.0↓、A0.2.20↓|4|机关、揭图图标；本地显示不证明授权揭图。E1，P3。|
|Nevernamed-Once_More_Into_The_Breach-1.33.0.zip|M1.9.2↓、A0.4.19↓、G1.1.1↓、Breach_Extended 1.0.0 缺|26|MakingAnItem 特定箱自行掉落并跳过原体，#3420 不覆盖。E3，P1。|
|Retrash-Retrash_Custom_Items_Collection-5.0.3.zip|M1.5.3↓|4|插件标 5.0.2；Blunderbeast 的 Barrier/Shatterblank 在原委托后读空 user。E3，P1。|
|Ricky2148-The_Cult_of_the_Lamb_Mod-1.1.1.zip|M1.9.2↓、A0.5.8↓、CC2.2.8、N1.0.2↓|0|角色、Red Crown；PatchAll 不证明具体补丁已装。待核角色键、血量与影子。E1，P2。|
|Skilotar-Knife_to_a_Gunfight-2.3.3.zip|M1.7.2↓、A0.3.35↓|19|自定义交易可绕入口，普通店仍走原委托。核扣款、授物、偷窃和影子归属。E3，P1。|
|SpecialAPI-No_Base_Specific_CC_Breach_Effects-1.0.3.zip|M1.9.3|1|大厅外观 Postfix 在原体被跳过时仍可能执行；未证全局身份替换。E1，P3。|
|SpecialAPI-Reskin_Switcher-1.2.4.zip|M1.9.3、G1.2.0|0|tk2d 换皮，同名精灵不保证同资源。E1，P3。|
|TeamLich-The_Lich-1.0.11.zip|M1.9.3、CC2.2.8、A0.5.14↓|0|角色、同伴；运行时登记不等于网络授权，需核稳定键和唯一出生。E1，P2。|
|TeamOrdinaryMagician-The_Ordinary_Magician-1.0.9.zip|M1.9.3、CC2.2.8、A0.5.14↓|1|扫帚偷窃 IL 依赖原生 AttemptToSteal，自定义交易可绕过。未证本仓删锚。E3，P2。|
|TeamPlanetside-Ammonomicon_API-1.0.2.zip|M1.9.2↓、A0.4.24↓|2|图鉴右页自绘后可跳原体；DeathPage 所有权局部 E4，布局和在线 UI 未验。P2。|
|TeamPlanetside-Auto_Reload-1.0.0.zip|M1.5.1↓|0|可直接调主副枪 Reload，无需注册 Hook；待核本地输入及影子隔离。E1，P2。|
|TeamPlanetside-Modular_Remastered-1.3.21.zip|M1.6.2↓、J1.0.7↓、A0.5.6↓、AM1.0.1↓|28|持核心的随机枪分支替代 Update，可绕宠物及尘效；额外货架可能漏快照。E3，P1。|
|TeamPlanetside-Planetside_Of_Gunymede_PreRelease-1.3.208.zip|M1.5.1↓、A0.5.10↓、AM1.0.1↓|75|个人宝箱组合构建局部 E4；清房独立随机彩虹箱、Malice 先写状态、Boss 奖励另有风险。E3，P0。|
|UnstableStrafe-ChildrenOfKaliber-4.0.15.zip|M1.9.2↓、A0.4.24↓|12|插件标 4.0.11；Items.dll、SaveAPI、SprenOrbital 空响，旗标可在原委托前写。HuntDelta 不撤销该写入。E3，P1。|
|www_Day_Dream-CessilCellsCeaChells-0.3.6.zip|无|0|两个 DLL、一个预加载入口；Cecil 合并不在运行时 Hook 索引内。E2，P2。|

## 证据与复核边界

- **装载**：根 `manifest.json`、BepInPlugin、程序集版本分列。Frost 同 DLL 有两个插件，`plugins/manifest.json` 的旧版依赖不计入根清单。GGV 的 `OptimizeIMGUI/OptimizeIMGUI.dll` 是独立插件而非预加载器。MtG 附带四个库及 `UnityEngine.CoreModule.MTGAPIPatcher.mm.dll`；随包 Json 11 与部分引用的 Json 13、`.mm` 引用的 MonoMod 22.7.31.1 与宿主 RuntimeDetour/Utils 22.1.29.1 不齐，实际解析未验。
- **方法体**：样本清单及只读 Cecil 索引来自 `C:\workbase\挺进地牢热门mod` 的归档。以原版 `EtG_Data/Managed/Assembly-CSharp.dll` 核重载、分支和迭代器，不能用 publicized 参考程序集或旧模板依赖推断实际 IL。ILSpy 辅助静读；UnityExplorer 需进游戏，GAER 面向资源，均非此处的离线验收。未收录第三方二进制、反编译代码或原始索引。
- **优先级**：对照 [#3417](network-il-roi.md)，优先处理能直接写世界状态的 Goop、普通房和 Boss 奖励，再看替代发射、交易、钻头和切层。`TorchController.OnEnterTrigger` 在碰撞调用之前已有火花、铺设与点燃副作用，改成方法级前后置会改变采样时点；未见本组样本冲突，不作此替换。
- **集成**：`BuildOnly` 成功（41 条编译警告，未部署），[Stage6.16](../../etg-test-lab/contracts/test_stage6_16_build_source_discovery.ps1) 递归 980 源，八项定向均过。[DLL 契约](../../tools/check_harmony_contracts.ps1) 1,583 站、2,666 对，31 条审核例外，错误/警告 0/0。轮盘例外限定 `TryInstallWeaponWheelGuard` 的 `IL_00EE`、精确选择和前缀；Muncher 只按唯一调用、原 Harmony 参数和未重绑的插件类型定位外层调用边。Stage1.6 角色 2,479 对齐、481 条安装边无缺多，反射 29、未达 3；硬错误 0/0，负控 17/17、9/9。测试清单 705→708 仅加 Hunt、DeathPage、轮盘无外部框架模式，另五项需指定框架。
- **非全绿**：`e1a92ddeb` 对照 Core 9 过 2 失败，集成后 10 过 1 失败。Stage1.6 的缺 7 多 8 已消除；`test_version_badge.ps1` 外层 OnGUI 夹具仍失败，内部 66 项不能代替它。对齐前 Affected 705 过、14 失败、59 阻塞，含 9 项既有失败。本轮仅复跑其中指定的五项，四过；`test_p3b_07.ps1` 已核猎杀首槽，仍报主线已有的 `LateUpdate` 与 `InstallStartupProgressAndLifecycleHooks`（光束安装）漂移。未将其计为通过，也不从定向结果推算全套通过数。
