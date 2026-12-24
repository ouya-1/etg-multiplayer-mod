# 第三方 Mod 兼容性矩阵 · #3418

**开房前：主机和所有客机都应关闭 Gungeon Go Vroom 的 `Optimize Goop Updates`。** 固定键补弹、额外奖励和自定义交易仍有限制。第三批修复拾取目录、恢复和影子退役；[运行时限制](mod-compat-runtime-limits.md)列出配置与实机复验步骤。

样本索引基线 `582f39672`，首批集成基线 `e1a92ddeb`（中间仅文档变化）。版本标识仍为 **v0.412.0 / compat412 / wire255**。这里的修复指本批源码，不追记到已发行的同版本包。未部署、未启动游戏、未执行样本插件入口，未用 WINDOW。**最高 E4，不表示任何一包已实机兼容。**

## 怎么读表

- **E0** 文件身份；**E1** 元数据、签名或单点；**E2** 调用链与风险；**E3** 从实际方法体确认的条件冲突；**E4** 具体修复及离线正负控。E5 真实同装、E6 联机业务均未验。P0–P3 按风险和处置优先级排列，不是失败率。
- 根清单取自 31 个 ZIP，30 包含 37 个托管 DLL 条目，1 包仅资源。基线交叉索引有 **221 个重合目标签名、1,125 对补丁**（1,005 对签名已解析，108 对重载未定，12 对混合选择器）。表中重合数按包列出，同一目标可见于多包，不可相加当作全局总数。零重合不排除替代协程、反射、预加载改写或资源差异。
- **183 条 UNKNOWN** 另计。按原表逐组回查，分账见下节。它们是修复前的查询记录，不是 183 个冲突，也不能与重合对数或 Stage1.6 的开放站点直接换算。**A** 只表示已排除指定冲突，**C** 表示有条件冲突；同包可两者并存。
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

## 第二批：远客空响与 GGV（#3426 / #3427）

|范围|已核的契约|不作何种推断|
|---|---|---|
|Frost / Retrash / ChildrenOfKaliber 远客空响|`ExecuteBlankEffect(..., authoritative:true, ...)` 不再从能力包手动进入 `ProcessBlankModificationItemAdditionalEffects(..., user:null)`；保留能力包已解析的伤害、半径、力倍率、反射等数值路径。主机本地原生 `TriggerSilencer` 仍携带真实玩家身份。`test_r7_blanks_sync.ps1` 覆盖带能力包回放、一次执行、ACK/relay、空 user 负控和暖路径零分配。|用户绑定的第三方 `BlankModificationItem` 回调在没有安全 owner 时刻意跳过；不借主机身份代发，不声称 Frost 的三种、Retrash 的 Barrier/Shatterblank 或 Children 的 `SprenOrbital` 所有副作用已同步。|
|GGV `Optimize Goop Updates`|启动阶段发现已加载 `pretzel.etg.ggv` 后，下一帧只读取 `GGV.GGVConfig.OPT_GOOP`；开启时记录一次警告，不改配置、不吞异常、不禁用 GGV，且没有逐帧入口。`test_ggv_goop_warning.ps1` 覆盖开启/关闭、字段 ABI 和无关程序集负控。|Goop 的先写后拒原体仍是 E3；主机和所有客机仍须关闭该开关。`InfiniteBeamAmmoFix` 固定查询 `MagazineRack`，与联机 `MagazineRack:<instanceId>` 隔离键冲突，仍不单边绕过。|

## 第三批：源码复审（2026-12-24）

继承 `8eafa3811` 两批成果，复审中纳入 #3429 拾取和恢复改动后重验。31 个本地 ZIP 与 [Thunderstore 目录](https://thunderstore.io/c/enter-the-gungeon/)同版本的包名、版本、上游地址和依赖集合相符，11 份仅依赖排序不同。静读 37 个托管条目，其中 33 个插件、补丁及合并器用 ILSpy 追方法体，另四个随包库核元数据。按生命周期、事件、单例/字典、直接世界写入和资源注册找入口，再沿调用者核安装条件、原委托、消费端及退出清理；不是对每种道具、组合或关卡的穷举。

### 实际程序集优先

- 根清单中 26 个 GitHub 项目取到源码，另有 ItemTips 的 GitLab 源码；JuneLib 清单地址返回 404，Breach Renovations、Miniboss Healthbars、More Map Icons 未给地址。核过的同版例子：[COTL](https://github.com/Ricky2148/ETG-Mod-GungeonCOTL/tree/040ebba39) 两个字段、[Lich](https://github.com/november-23/LichItems/tree/5ae7b5b29) 区域引用、[MtG](https://github.com/ModTheGungeonAPI/ModTheGungeonAPI/tree/3bcdae1db) 单参克隆、[GGV](https://github.com/pcrain/GungeonGoVroom/tree/2875e3708) 固定键、[GungeonCraft](https://github.com/pcrain/GungeonCraft/tree/9027be72c) 池登记。版本相同也逐点看本地方法体，不按仓库 HEAD 推断二进制。
- 反例：Custom Rooms 上游入口标 1.0.2、Knife 2.3.0、Once More 1.32.0、轮盘及 HUD 旧模块 1.0.1、Auto Reload 旧 `ETGModule` 均不能替代下表样本。ChildrenOfKaliber ZIP 4.0.15 与入口 4.0.11 分列。上游 [Custom Characters #6](https://github.com/KyleTheScientist/GungeonCharacters/issues/6) 报告本地合作死亡复活丢初装，仅作复验线索，并非本仓事故。
- **补依赖不扩分母**：另取 `BepInExPack_EtG 5.4.2101`、`Breach_Extended 1.0.0` 静读。后者的 `nevernamed.etg.breachexpansion` 对上 Once More 硬依赖，另有大厅传送/附楼；不是 Renovations。前者含 5.4.21、MonoMod Loader 和独立 MonoMod 20.5.21.5，不能覆盖或等同本机 5.4.22。下表“缺”均指原始 31 ZIP。

### 183 条原始未定记录的去向

按 **24 + 99 + 27 + 21 + 12** 核对。一个工厂可展开多条目标，多条记录也可指同一方法。定位到目标不代表实际安装成功；不得把条件项或下述两条 `Load` 歧义填成“零未知”。

|原索引分组|静态能确定的目标与排除项|仍受什么限制|
|---|---|---|
|本仓 24|按原表 `Site` 为 10 个调用上下文，计时经两个共享安装点，折回 8 个物理站点。拾取 1：仅原生程序集指定家族声明的 `Pickup(PlayerController)`，不直接遍历第三方覆盖。网格 6：Start / DestroyBeam / OnDestroy 两条取类型路径。影子 10：Update / LateUpdatePosition / FrameUpdate / HandleBeamFrame 同样两路，另两条为 Raiden、Reverse 无 FrameUpdate。|普通枚举和 `ReflectionTypeLoadException.Types` 是替代路径，仍依赖装载时点。样本另有 `CwaffRaidenBeamController`，声明 Start、DestroyBeam、Update、LateUpdatePosition、HandleBeamFrame，不多算 OnDestroy、FrameUpdate。发现类型不等于许可影子开枪。|
|本仓 24（续，不另加）|1 个 `void ApplyKnockback` 分支无匹配：原生三重载均返回 `ActiveKnockbackData`。计时 6：两个 tk2d 类未声明 Update；另四条为可选 MonoBehaviour 的无参 Update/LateUpdate 正常/残余类型枚举。|A：缺方法的分支不会在这些目标重复安装；重型计时开启后真实类型集合和耗时仍需实测。|
|第三方缺重载 99|98 可定位。非泛型 `Instantiate` 72：单参 12，父级、父级＋布尔、位置＋旋转、位置＋旋转＋父级各 15；Wwise 14：字符串 SetSwitch ×2、PostEvent 的 2/3/5/6/7/8 参各 ×2；实例 `CheckConditionsFulfilled()` ×7；翻桌、破坏、拾取诅咒粒子、10 参 InitNearbyTileCheck、6 参 GetTile 各 1。|CustomCharacters 的 `BraveResources.Load(string,string)` 与泛型同形，实际绑定未证。72 条中 Items 4、Knives 内嵌 GungeonAPI 5、轮盘和 HUD 各 5 未见初始化链；另有条件安装与实例委托，不能按 72 个生效 Hook 计。|
|动态实参 27|大厅与房间：四库的 `LoopDungeonGenerator(Dungeon,int)` 构造，`m_assignedFlow` 是读取字段；CustomCharacters 的 `SwitchCharacter(string[])`。商店价格/锁定 getter 两库共 4，小 Boss 血条 getter 2。Modular 的 PostEvent 选字符串＋GameObject。Items、Knives、Planetside ×2 共 4 条找 `orig_Instantiate(Object)`。|这 16 条里，构造、getter、音效与 `.mm` 重写不是同一类风险。最后四条依赖方法被实际生成，还须区分是否进入 Init。|
|动态实参 27（续）|四个 UI 站点：ItemTips `CreateHook` 展开 21 处（枪/主动/被动/地图、店、台座、箱、全息、换枪、大厅、描述），HUD `AddHook` 6、轮盘 1；Alexandria 取实际插件 `_tipCache` 后挂私有 `ScanExternalData`。GungeonCraft 7：四个 IL 补丁落在全局 `JunePlayerEvents.OverrideShootSingleProjectile`；图集临时前缀展开 `SpriteFromResource`、三参 `AddSpriteToCollection`、`AddMissingReplacements` 后撤销；另两条是方法/构造计时。|工厂实参可定位；UI 转发不等于交易完成。JuneLib 须已加载。未见 `ProfileType<T>`、`ConstructorProfiler.Enable` 的常规启动调用，不能推断全部构造都被拦截。|
|混合选择器 21|按宿主 HarmonyX 2.9 合并规则：18 组方法多目标、2 组方法覆盖类目标、1 组类合并。按元数据顺序展开 Alexandria 翻滚/复活/拳赛 11、OptimizeIMGUI 8、GungeonCraft 24、GGV 28、Knives 1，合计 72 个目标关联、71 个不同签名；常规直接同靶 21 个关联、20 个签名。|方法覆盖实选 `HealthHaver.get_IsVulnerable`、`Gun.Reload`（空 IL 体）。类双标注按读取顺序落 `ClearReloadData`，运行时属性顺序未证。GGV 的 20＋8 另受 Prepare 开关约束；前缀取消原体不撤销其他前缀的提前写入。|
|其他 12|GGV 动态 3：LinearCast 六参、Pointcast 八参（均含 byref），GenerationShuffle 和 Shuffle 各四种闭泛型；固定 2：`SGUIIMBackend.NextComponentName(SElement)`、`BinaryHeap<PathNodeProxy>.Clear()`。OptimizeIMGUI `GUILayoutUtility.Begin(int)`、JuneLib 的 Alexandria 自定义货架 `InitializeInternal(PickupObject)`。|泛型共享与 IL 命中另验，不能把动态方法当成同名全部重载。|
|其他 12（续）|GungeonCraft 4：`Exceptional.Start` 首次挂通知 HandleNotification 迭代器、`AttachWarpCanvasToLayout` 迭代器、Alexandria 的 `CreateOverheadCard`、玩家弹池三参 Instantiate。Alexandria 1：同形 `BraveResources.Load` 后缀。|两个迭代器取 MoveNext；三参选择器写 GameObject，原生非泛型首参是 Object，非逐字同签名，需核实际 Binder。Alexandria 与 CustomCharacters 都需确认 `Load` 的泛型选择；不推断必抛异常。|

### 四处本仓修复 · C/E3 → 局部 E4

|范围|旧版反例、现行行为与验证边界|
|---|---|
|#3433 [自动拾取键](../../etg-test-lab/offline/Networking/CompatBeamRelayTests.cs)|Planetside `Whistler.Add`、Children `InfiniteAK.Add` 经 MtG 入库，GUID 94/96 字节，`journal:` 键长 134/136。旧版跳过后 `HasUnnamedExternal` 使指纹为零；现用完整本地键排序和计算目录戳，线上仍传编号。旧夹具四处失败，新版长公共前缀、互换本地槽、不同尾部、重复、非法、显式冲突均过。`TryGetPickupKey` 可返回长自动键；显式注册和读取字段仍限 128，不赋予影子许可。|
|#3434 [一次性道具](../../etg-test-lab/offline/Session/test_recovery_mod_equipment.ps1)|GungeonCOTL 1.1.1 的 `DoctrineOfSin.ChestSpawned` 不受首次特效标志保护，`CrownUpgradeResurrection.hasRevived` 在死亡回调消费而道具保留。旧恢复重建后拾取时状态丢失；现在只为已消费且原扩展空的实例保存既有布尔类型（检查点原始载荷多两字节），在 Pickup 前恢复。不补发箱子或复活，不倒推旧档。|
|#3435 [影子退役](../../etg-test-lab/offline/Presentation/test_shadow_player_retirement.ps1)|旧版先删身份再排队 Destroy，延迟期刷新 `AllPlayers` 或原生销毁会失去隔离。活动根保留控制器、Transform、被动标记到回调，按对象释放；未激活根另清理。同槽新旧两代、全清、缓存、真实玩家负控通过。未认定实机已发生误装弹；未覆盖外部强制停用曾激活的根。|
|#3443 [巫妖之书](../../etg-test-lab/offline/Session/test_recovery_mod_equipment.ps1)|The Lich 1.0.11 的 8 秒区域按玩家记录换弹加成，离圈/销毁按原引用移除。原生 `StatModifier.Create` 未置 `ignoredForSaveData`，旧快照按值复制令清理失效。只排除所持 `LichsBookItem.m_instanceBook` 指向区域的 `statModifiers` 中本人的原对象；同值永久项、他人、过期、错误版本和原生忽略标志另验。不扫场景，不写回 live 列表，不猜丢书后失联的来源或组合容量。|

四项均有旧行为反例及独立静核。集成 BuildOnly 成功（既有编译告警保留），Harmony 1,583 站 / 2,666 对，错误/警告 0/0，31 条既有审核例外；Core 11/11 含 Stage1.6、Stage6.16。11 项定向另过上述三入口、wire map、R17-C 影子枪暖路径、W15-02 恢复引用、[W6-03 生产编解码布尔往返](../../etg-test-lab/offline/Gameplay/test_t3_p3_w6_03.ps1)、恢复生命装备、存档槽、客机掉落恢复、Stage5.9–12 身份。测试用生产成员和自编替身，不加载样本；不把分段测试当实际生成、复活、联机重连或 Unity 生命周期证据。未跑整套 Affected/Full，历史失败不改写。

## 31 个根包

|ZIP|根声明依赖|重合|接入点、证据与剩余风险|
|---|---|---:|---|
|Alexandria-Alexandria-0.6.0.zip|M1.9.1↓|47|`AmmoPickupPickupPostfixPatch` 未问原体是否放行即发 `OnPickedUpAmmo`；Once More、Knife 有实写消费者。Glitch Boss 可独立生台座，商店 Interact/ForceSteal 可绕原体。C/E3，P1。|
|ApacheThunder-ExpandTheGungeon-3.0.9.zip|M1.9.2↓|25|`ExpandPaydayDrillItemFixes` 绕开原生参与者和输入修正，E3；`ExpandEntityManager.Update` 可改血，另有随机房间 GUID，须核被选中原型与敌人归属，E2，P2。|
|ApacheThunder-TheGarbageCollector-1.4.5.zip|M1.9.2↓|1|`OnNewLevelFullyLoaded` 订退与 GC 调度，不是预加载改写（A）。暂停时长和重连时序待验，E2，P3。|
|CaptainPretzel-Gunfig-1.2.0.zip|M1.9.2↓|9|`GunfigMenu.Pause` 处理本地菜单和选项，转发不证明输入归还；选项可影响 GGV 实际路径，并非联机协商。E2，P2。|
|CaptainPretzel-GungeonCraft-1.35.1.zip|M1.9.2↓、A0.6.0、G1.1.11↓、V1.7.0↓|79|穿甲、反射、Pogo 局部 E4。Ark 第二锚点仍 E3；`CustodiansBadge.OnRoomCleared` 生币，`DoPickupChecks` 可先升级飞船。弹池按预制体和实例分表，换主、回池及切层清池另核。P1，须关 GGV Goop。|
|CaptainPretzel-Gungeon_Go_Vroom-1.7.2.zip|M1.9.2↓、G1.1.11↓|23|弹药架安装局部 E4；启动警告已 E4，固定键玩法未修。Goop 先写再拒原体，E3，P0。附带 OptimizeIMGUI。|
|Dallan-Breach_Renovations-1.7.0.zip|M1.9.2↓、B缺、R1.2.3↓|0|大厅贴图，无托管生命周期或 Hook（A）；不替代 Breach_Extended。资源显示 E0，P3。|
|Glorfindel-ItemTips-2.2.0.zip|M1.9.2↓、G1.1.8↓|0|`ItemTipsModule` 注册 21 处，含共用的被动拾取处理器。核原委托和提示缓存，排除提示自己结算商店；显示不是成交回执。E2，P3。|
|HellfireJune-JuneLib-1.0.10.zip|M1.5.7↓、A0.2.1↓|7|`OverrideShootSingleProjectile` 绕过原体，普通与镜像发射的扩展回调不对称，E3。`JuneLibCore.Init` 未调 `JuneLibRoomRewardAPI.Init`，样本未见外部直调，不把后者算已安装。P2。|
|KyleTheScientist-Custom_Characters_Mod-2.2.8.zip|M1.8.7↓、A0.4.14↓、B缺|1|`BuildCharacter` 克隆基底并设血甲，登记序号 `storedCharacters.Count` 不是主玩家 `characterIdentity`。同基底不同角色无法仅凭恢复枚举区分，C/E3，P1；次玩家切换写 CoopCultist 不解决此问题。|
|KyleTheScientist-Custom_Rooms-1.0.4.zip|M1.6.1↓、B缺、A0.3.13↓|0|`GungeonAPI.Init` 扫 CustomRoomData 调 Alexandria 工厂；该路径随机的是整数 RoomId，不是 DL:1 使用的 GUID（A）。原型缺失、同键异内容、出口未验，E2，P2。|
|Morphious86-Reloaded_HUD-1.1.1.zip|M1.1.3↓|0|插件标 1.1.0；暂停、恢复、死亡 detour 保留原委托，但编辑和淡出另算。E2，P2。|
|Morphious86-WeaponWheelSelect-1.1.0.zip|M1.1.3↓|0|替代协程绕过禁慢动作，单枪早退可能漏清理。E3，P1；精确工厂守卫局部 E4。|
|MtG_API-Mod_the_Gungeon_API-1.9.3.zip|B缺|15|`Chest_Open_Postfix` 无条件派发，Retrash 持有时 C/E3。弹药回调在原体中，取消后不会从该处调用（A）。单参克隆见下。P1。|
|Neighborino-Frost_and_Gunfire-1.0.5007.zip|B缺、A0.1.3↓|14|三种远客空响无 owner 时保数值跳回调，局部 E4。`ClusterShot` 后处理可另生弹并再次后处理，`EnemyBehavior.Start` 订阅死亡写旗标、生箱；冠军敌和存档非自动同步。P1。|
|Nevernamed-Miniboss_Healthbars_Reloaded-1.0.0.zip|M1.6.0↓|0|`HasHealthBar`、`UsesVerticalBossBar` 以副 Boss 和 GUID 表改显示判定，不改生命值（A）；样式未验。E2，P3。|
|Nevernamed-More_Map_Icons-1.0.0.zip|M1.6.0↓、A0.2.20↓|4|`RoomReveal` 在原委托前登记图标、缓存已揭箱房；不是授权揭图，换层残留待验。E2，P3。|
|Nevernamed-Once_More_Into_The_Breach-1.33.0.zip|M1.9.2↓、A0.4.19↓、G1.1.1↓、Breach_Extended 1.0.0 缺|26|特定箱自行掉落，#3420 不覆盖。`OnPickedUpAmmo` 消费者可改伤害、回血、补弹、生币；另有换层订退和 `BrainBlast` 再后处理。C/E3，P1。|
|Retrash-Retrash_Custom_Items_Collection-5.0.3.zip|M1.5.3↓|4|插件标 5.0.2。Barrier/Shatterblank 无 owner 边界局部 E4；`RepositoryDamned` 订阅 MtG 开箱后置生成掉落，C/E3；`BrittleArmor.Update` 按伤害次数和道具组合授物。P1。|
|Ricky2148-The_Cult_of_the_Lamb_Mod-1.1.1.zip|M1.9.2↓、A0.5.8↓、CC2.2.8、N1.0.2↓|0|有 `PatchAll` 调用，无本程序集 HarmonyPatch 标注（A）。两个被动消费状态 #3434 局部 E4；Red Crown 经验/阶段/共享奖池及 `DoctrineOfLawAndOrder` 对 `AIActor.HealthModifier` 的全局写入未接管。P1。|
|Skilotar-Knife_to_a_Gunfight-2.3.3.zip|M1.7.2↓、A0.3.35↓|19|自定义交易可绕入口，普通店仍转发。`WormholeDebuffGun` 消费弹药事件改枪，`OneGunBloodBroochMod.Update` 可治疗。C/E3，P1。|
|SpecialAPI-No_Base_Specific_CC_Breach_Effects-1.0.3.zip|M1.9.3|1|按名单修改头盔、大厅动作、狗及头顶卡 Gunslinger→Pilot，不替换玩家网络身份（A）。外观 E2，P3。|
|SpecialAPI-Reskin_Switcher-1.2.4.zip|M1.9.3、G1.2.0|0|tk2d 的 Collection、SetSprite、瓦片及 ClearActiveGameData 参与换皮；同名精灵不保证材质和资源一致。E2，P3。|
|TeamLich-The_Lich-1.0.11.zip|M1.9.3、CC2.2.8、A0.5.14↓|0|#3443 区域换弹局部 E4；`ProcessInfinilichStatus` 另改无限钥匙、容量、动画和换层揭图。`Cross_Chamber` 同伴登记不证明唯一出生。P1。|
|TeamOrdinaryMagician-The_Ordinary_Magician-1.0.9.zip|M1.9.3、CC2.2.8、A0.5.14↓|1|扫帚订战斗/空响生弹，偷窃依赖 `AttemptToSteal`，自定义交易可绕过（E3）。Shanghai 死前消耗指定被动、治疗，非 COTL 的实例布尔，不能套用同一修复。P2。|
|TeamPlanetside-Ammonomicon_API-1.0.2.zip|M1.9.2↓、A0.4.24↓|2|右页可自行组格并发 `OnDeathPageFinalizing`；DeathPage 所有权局部 E4，不据此认定背包被写或在线布局一致。P2。|
|TeamPlanetside-Auto_Reload-1.0.0.zip|M1.5.1↓|0|`Start` 建常驻 Reloader，`Update` 枚举 AllPlayers，检查输入后调主副枪 Reload 和回调。未见注册 `OnRoomClearedHook`；已登记影子会过滤，退役另见 #3435。E2，P2。|
|TeamPlanetside-Modular_Remastered-1.3.21.zip|M1.6.2↓、J1.0.7↓、A0.5.6↓、AM1.0.1↓|28|持核心的随机枪分支替代 Update，额外货架可能漏快照。`OPEH` 订阅 AIActor.OnPreStart 给敌人追加伤害倍率，另有清房/切层订退。E3，P1。|
|TeamPlanetside-Planetside_Of_Gunymede_PreRelease-1.3.208.zip|M1.5.1↓、A0.5.10↓、AM1.0.1↓|75|个人箱组合与 Whistler 长键局部 E4；清房彩虹箱、Malice 先写陷阱、Boss 奖励 E3。另有随机 GUID 房间和敌人出生订阅。P0。|
|UnstableStrafe-ChildrenOfKaliber-4.0.15.zip|M1.9.2↓、A0.4.24↓|12|插件标 4.0.11；InfiniteAK 长键和 SprenOrbital 空响边界 E4。`MemeticKill` 订 AIActor.OnPreStart 可直接伤害，SaveAPI 旗标可先写，HuntDelta 不撤销。E3，P1。|
|www_Day_Dream-CessilCellsCeaChells-0.3.6.zip|无|0|双 DLL，一个预加载器；37 个程序集未提出匹配合并请求，本样本无字段或方法改写（A），不外推其它插件与旧缓存。E2，P2。|

## 证据与复核边界

- **装载**：根清单、插件、程序集版本分列。Frost 同 DLL 有两个插件，内嵌清单不计入根依赖。OptimizeIMGUI 为独立插件；原样本 31 个 BepInPlugin GUID 未重名。MtG 随包无签名 Json 11 与四库强名称 Json 13 引用不等价；Alexandria、ItemTips、MtG、Planetside 直接成员分别 7、10、21、4，42/42 有公开签名。Modular 引用 JuneLib 1.0.0.0，样本 0.0.0.0，14/14 可匹配。RuntimeDetour 和 Utils 22.1.29.1 分别 35/35、251/251 可匹配。只排除这些缺成员假设，未证 CLR 绑定成功。本仓直接用 Unity `JsonUtility`，不要求该 Json 库。
- **重名与缺项**：31 ZIP 加宿主 core、Managed 中仅 `System.Xml` 重名，两份 2.0.0.0 公开/受保护签名集合相同。随包 `System.Xml.Linq` 的 `XElement` 引用 `XmlTypeConvertorAttribute`，两份均无此类型或转发，未见其他样本直接引用该 Linq 库。不能由此认定已经报错，也不能随意删除 DLL。
- **预加载**：[Cessil](https://github.com/wwwDayDream/CessilCellsCeaChells/tree/3bc894726) 递归扫 plugins，仅读程序集级 `RequiresField/Property/Method/MethodDefaults/EnumInsertion` 属性。37 个 DLL 的 460 个程序集级属性无一命中；MtG 的类型级 `MonoModPatch` 不是其输入。另补框架的 Loader 在 `monomod` 找 `.mm.dll`，独立 MonoMod 虽非引用的 22.7.31.1 但有 `MonoModPatch(string)`；宿主 core 的 RuntimeDetour/Utils 并不提供它。未在本机 patchers 确认该 Loader，不假定改写已执行。
- **克隆与池化**：MtG `.mm` 拟让单参泛型克隆改经 `Object.Instantiate(Object)` → `orig_Instantiate(Object)`，这会改变 FakePrefab 的可见性。本仓 `EtgMultiplayerGhostShots` 中单参精灵克隆可能经过，三参物理克隆不是该规则。GungeonCraft 的 `PlayerProjectilePooler` 还会截获已登记实例，按对象复用、切层清池；不能以旧实例 ID 证明新弹主人、模块、伤害或挂件相同。未见 31 包调用本仓 `RegisterShadowSafeGun`，自动图鉴键不授权第三方枪的原生影子回放。
- **方法体**：样本清单及只读 Cecil 索引来自 `C:\workbase\挺进地牢热门mod` 的归档。以原版 `EtG_Data/Managed/Assembly-CSharp.dll` 核重载、分支和迭代器，不能用 publicized 参考程序集或旧模板依赖推断实际 IL。ILSpy 辅助静读；UnityExplorer 需进游戏，GAER 面向资源，均非此处的离线验收。未收录第三方二进制、反编译代码或原始索引。
- **第二批方法体复核**：原版 `TriggerSilencer` 只在非空 `user` 下遍历 `passiveItems`；本 Mod 先前的能力包补发却直接调用 `ProcessBlankModificationItemAdditionalEffects(..., null)`，Frost/Retrash/Children 等第三方后置回调因此可解引用空 user。现移除该非法入口，保留主机原生真实 user 路径。GungeonCraft 的 `ArkController.<HandleClockhair>c__Iterator3::MoveNext` 补丁精确匹配 `shotPlayer.characterIdentity == 7` 的原始序列；本 Mod 改写第二锚点后其匹配静默失败，保留原锚点也不能阻止 GungeonCraft 自行 `LoadCustomLevel("cg_armisticefloor")` 绕过联机切层队列，故不单边强修。
- **第二批定案**：Planetside 的 `HandleRoomClearRewardHook` / `GalaxyChestReward`、Alexandria 的 `RoomRewardAPI` / `RewardPedestalDetermineContentsPatch`、Once More 的 `MakingAnItem` 特定箱路径、各自定义商店交互和 JuneLib 的 `OverrideShootSingleProjectile` 都能绕过原生事务边界；Planetside `Malice::PlacePotsIntoRoom` 还会在加载时直接写房间陷阱状态。它们需要生产者提供主机唯一登记、受益人/买主、单次结算、重连恢复或逐发实例证据，本仓没有安全低侵入单边修复。`PlusPedestals` 未在 31 ZIP 中找到独立托管 DLL，保持未证，不把名称当行为证据。
- **优先级**：对照 [#3417](network-il-roi.md)，优先处理能直接写世界状态的 Goop、普通房和 Boss 奖励，再看替代发射、交易、钻头和切层。`TorchController.OnEnterTrigger` 在碰撞调用之前已有火花、铺设与点燃副作用，改成方法级前后置会改变采样时点；未见本组样本冲突，不作此替换。
- **集成**：[Stage6.16](../../etg-test-lab/contracts/test_stage6_16_build_source_discovery.ps1) 981 个源码路径一致；Stage1.6 安装边 481，缺/多 0/0，负控 17/17、9/9。另用 [Harmony 契约](../../tools/check_harmony_contracts.ps1) 核构建 DLL。审核例外、静态目标和实机安装分列。
- **非全绿**：历史 `test_p3b_07.ps1` 的 `LateUpdate` / `InstallStartupProgressAndLifecycleHooks` 漂移和其它旧失败不改写。`test_version_badge.ps1` 的 `profileEnabled`/`AllocNow` OnGUI 投影仅做无风险夹具同步，不替代历史失败或实机证据。
