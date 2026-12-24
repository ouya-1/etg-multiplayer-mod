# 第三方 Mod 兼容性矩阵 · #3418

**开房前：各端关闭 Gungeon Go Vroom 的 `Optimize Goop Updates`，只用一个联机引擎。** [第二批](#第二批新样本24-包)、[第三批](#第三批新样本14-包)、[第四批](#第四批新样本30-包)、[第五批](#第五批新样本30-包)、[第六批](#第六批新样本30-包)、[第七批](#第七批新样本30-包)、[第八批](#第八批新样本30-包)、[第九批](#第九批新样本30-包)另有轮盘、限伤、奖励、跨世界地点、角色重名与恢复、在线翻译、替代交易、本地对战、种子和击退限制。见[运行时限制](mod-compat-runtime-limits.md)。

**[第十批全量长尾](#第十批新样本全量长尾)：十批累计 374 个有载荷单包 / 214 个直接分发托管程序集条目**。另有 2 个无载荷单包，含空壳共核 376 个非合集第三方标识。程序集按 ZIP 直接携带的托管 DLL 计，不等于插件数。首批 v0.412.0 索引基线 `582f39672`，集成基线 `e1a92ddeb`。第六批集成到 #3422 的 `266d6ce05`。第五至八批修复已随 v0.413.0 发行；第九、十批 #3475、#3476 均在 v0.414.0 发行之后。继承 [#3470/#3472](original-mechanics.md) 的 0.414.0、**compat414 / wire255**，本批未改协议。未部署、未启动游戏、未执行样本插件入口，未用 WINDOW。**最高 E4，不表示任何一包已实机兼容。**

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

## 第二批新样本：24 包

2026-12-24，审计起点 `7a6bd4c17`，方法体复核 `a41b7e842`。这里的批次指样本集合，前文三批修复均属于原来的 31 包。取 [Thunderstore 社区目录](https://thunderstore.io/c/enter-the-gungeon/api/v1/package/) 476 项，按不区分大小写的 `owner-name` 排除原 31 包的所有版本，去弃用包，按全版本累计下载量与机制选样，非连续排名。逐包核 ZIP 根清单、版本、托管入口和依赖；新增 **24 包 / 26 个托管 DLL 条目**，其中 Bleaker 另带两个库。两批合计 55 包 / 63 条目，不能把修复数换算成兼容率。

六组使用 Cecil 扫描方法、补丁声明、运行时挂钩、物品和世界写入，再以 ILSpy 11.2 追实际方法体、迭代器及注册条件。**A** 只排除指定推断，**B/E2** 是尚缺触发或结果的风险，**C/E3** 是满足表内前提的冲突；**E4** 仅限下列四个离线修复。表中下载量为目录快照，不表示活跃安装。没有执行第三方代码，未把静态模型当作实际加载顺序。

|包与版本|下载|分级|核实的机制与边界|
|---|---:|---|---|
|KLEIROF-Coop_View 1.1.4|20925|P1 C/E3|多屏启用批量补丁后，`InitializeCallbacks` 可失去原生坑边限制，非原生双人也受影响。双装弹栏调用不等于两次原生成功事件（A）。|
|KLEIROF-Jolly_Coop 1.3.7|18372|P1 C/E3|`HandleBossClearReward` 按第 7/12 个长 `brfalse` 定位；布尔前缀插入分支后可改命中楼层或死亡判据。`SpewLoot` 另有顺序依赖，不是跳转标签损坏。|
|KLEIROF-Coop_KBnM 1.0.8|15828|P2 C/E3|`FoyerCharacterSelectFlag.Update` 序号漂移可改命中 `IsCoopCharacter`，不可能靠改原体重开已被取消的原体（A）；全局鼠标替换另验。|
|CaptainPretzel-WeaponWheel2 2.1.0|14977|P0 C/E3|`pretzel.etg.weaponwheel` 的 `HandleMetalGearGunSelect` 前缀换掉协程，绕过原生 `MoveNext` 的慢动作和个人暂停适配。不是首批 Morphious86 的工厂（A）。|
|TeamExpandedBosses-Expanded_Bossfights 1.0.5|20278|P1 C/E3|`Grunt_exb`、`Gunslinger`、`BurntSniperGoon` 可走变长出生键，但不能建立 32 位 GUID 的 `ExplodeOnDeath` 捕获作用域。部位血量、换房和钥匙仍 B。|
|TeamPlanetside-Punchout_Anywhere 1.0.0|9200|P1 C/E3|`playpunchout` 先建六房、鼠箱及八个台座再调用原生 Init，预置物不在并行拳赛开场或终局奖池里。|
|Nevernamed-Your_Reward 1.0.0|8030|P0 C/E3|按所核 Alexandria 事件链，`AnyHealthHaverKilled → SpawnAdvDragunRewards` 自行增发三箱，不经过原生 Boss 出生登记。未证双发。|
|CaptainPretzel-TheGrinReaper 0.0.5|5857|P0 C/E3|`FakeShopItem.Interact → StrikeADealScript → Purchased` 不等标准成交回执。内置 58 个 Hook 构造点中仅 9 个有直接启动链，不按 58 个实装计（A）。|
|SpecialAPIAndEffDoes-The_Crewmate 1.0.9|20733|P1 C/E3|`HandleSwing` 延后刀伤若没有攻击来源，客机取消后未入队；远客摸宠不经定制偏移后缀。非刀丢弃不受该限制。|
|Lynceus-The_Captain_Custom_Character 2.0.2|17549|P1 C/E3|`WhiteWhaleStatus.OnEnteredCombat` 命中受管敌人时，效果被拒不撤销后续属性写入和死亡订阅。四秒加成不在 ownerless 列表（A）。|
|SpecialAPIAndEffDoes-The_Tenebrose 1.0.11|14145|P1 C/E3|`DragonBreath.Update` 无弹体火息未转发；只有火焰表现时 `GetEffect("fire")` 不保证满足 ×1.5。两处原版 IL 锚点存在（A）。|
|SpecialAPI_and_Lynceus-The_Banker_Custom_Character 1.2.6|12597|P0/P2 局部 E4|#3450 起始币、#3452 金心引用。`BankerGun.DamageUp` 另有拾币未决或被拒仍加伤的风险：依赖的 `GunBehaviour` 有可继承的补丁标注，不能只查派生类。|
|HellfireJune-Oddments 0.2.2|17491|P0 C/E3|`KeyOfLoveItem.Pickup` 直接加钥匙被共享账本拒绝；`DaisukesGift` 空列表重抽；`AbsorptionPlayerItem` 把 `List<int>` 本身写入扩展，不是支持的标量。|
|KyleTheScientist-CustomItems 3.2.2|16561|P1 C/E3|`Leveler.MidGameDeserialize` 的十个原语合规，但普通新克隆首次回调在 `Pickup` 前就要 Owner 和 GUI；不是稳定的双倍升级。|
|BleakBubbles-A_Bleaker_Item_Pack 1.0.5|15297|P1 C/E3|`BleakMod.dll` 所需 `CreateDelegate<T>` 返回 T；随包旧 Utils 有泛型但返回 `Delegate`。绑定结果未证。`HornOfTheDragun` 限时三项只留在迭代器。|
|PRISMATISMSWEEP-Prismatism 2.7.9|12290|P0 C/E3|`katmod.dll` 中 `GoldenBox.OnPostOpenBullshit` 不转发原生开箱掉落；`ActiveStabiliser` 的初始生命/护甲上限不随已拾取位恢复。|
|Qaday-BlammCo_Catalogue 2.2.3|15286|P1 局部 E4|#3454 限两件主动的六个引用。`DoCustomGoopEffects` 先调原委托，特定条件额外 `ForceFall`，非整体替代 Goop（A）。|
|TeamGNC-Project_GNC__Gungeon_n_Celeste 1.1.0|11455|P1 C/E3|若 `ThreatCassette` 临时被动被保存，克隆失去期限。`GetRandomHook` 另有手选流程；`GlassHeart` 查询翻滚深度只选音效（A）。|
|Ricky2148-League_of_Legends_Items 3.2.1|9119|P0 局部 E4|#3451 仅 `GuardianAngel.hasRevived`，不含协同首次治疗、在途复活及死亡网络顺序。|
|TeamPlanetside-Ralsei 1.0.4|8031|P0 C/E3|`Cake.MidGameDeserialize` 完整恢复两遍可启动 2n 次 `DoSpawn`，不是已生成 2n 只，也不是心数 +6。`FakeInteract` 另有共享钥匙结算缺口。|
|TeamPlanetside-Equillibrium 1.0.2|13854|P2 B/E2|改奖励池初始权重与进阶重算，非本仓个人 `GetItemForPlayer` 的同目标替代（A）。关闭进阶重算不撤初始权重。|
|SpecialAPI-Modded_Bug_Fix 1.6.3|13685|P2 B/E2|六组按插件版本选择，继承和注销待验。按英文名查物不在恢复 `GetById` 路径，空 owner 拦截方向一致（A）。|
|Bassforte-PushingTheLimits 1.0.7|12021|P1 C/E3|`HealthHaver.Start` 覆写 Boss 限伤；彩虹 getter 能把客机权威结果改回本地判据。未证两组 IL 必然互毁。|
|Bassforte-MetaLimits 2.1.5|12018|P1 C/E3|同写限伤；主机跳过拟态原体可绕过 `More Mimics`，`Battle Boast` 不能消除个人受伤记录。静态次数与恢复另 B。|

### 新样本的恢复契约

[捕获与挂载](../../src/Session/EtgMultiplayerRecoveryState.cs)只在已核实的完整类型、已加载插件 GUID、实例程序集、插件版本及声明字段匹配后复用两条规则。**没有通用地猜测任意 `hasRevived`、币数或增益值。**

- **消费事实**：原生 `extra` 为空且已用时，沿用 #3434 的单个布尔真值，在 `Pickup` 前写回。[Banker](https://github.com/november-23/BankerItems/tree/1ce3e35c71680d0b3bdaae34b478f08f1c75edf3) 的 `LateUpdate` 不再因克隆丢 `gaveMoney` 而再次尝试 +120；[GuardianAngel](https://github.com/Ricky2148/ETG-Mod-League-of-Legends-Items/tree/6ef7bab7b652ee87797ec8d73373f8f4c4002f95) 仍照常订阅 `OnPreDeath`，已用实例在 `Rebirth` 退出。不倒推旧记录。
- **引用归属**：持有人的金心 `mod` 由 `Pickup` 重新加入，不能另存一份；默认 Health 加成 0，缺陷是移除后残留，不是生命翻倍。`TF2Items.dll` 的 `Bonk_Soda`、`Buffalo_Steak` 生效时按本人实例引用排除 2+4 项；同值永久项仍保存。不删除实时列表或复原剩余秒数。
- **对照**：[装备夹具](../../etg-test-lab/offline/Session/test_recovery_mod_equipment.ps1)在旧宿主上分别观察到已领 80→200、已用仍有复活资格、移除后 2 项而非 1 项、六个短效均被保存。新宿主四组与旧 COTL、巫妖书两组通过；[编解码](../../etg-test-lab/offline/Gameplay/test_t3_p3_w6_03.ps1)另核布尔往返。使用生产成员与自编行为替身，不是实机副作用。

只适用于这些版本的正常可保存实例。已核金心、守护天使原生扩展为空；非空扩展不覆盖，但若另有生产者恰好写入单个 `[true]`，读取时无法与消费标志区分。不可保存的主动件不参与引用排除。协程局部对象、过期来源和旧档不做数值推断。

集成验证：BuildOnly 通过（编译告警保留）；Harmony 1,583 站 / 2,666 对，错误/警告 0/0，31 条既有审核例外。Core 11/11（含 Stage1.6 和 Stage6.16），兼容定向 22/22，其中装备入口包含四项新反例，未重复计数。未跑全套 Affected/Full；历史失败不改写。仅离线，未部署、未用 WINDOW，#3418 仍待 E5/E6。

### 来源差异

以下载版为准。例如 [WeaponWheel2](https://github.com/pcrain/WeaponWheelSelect/tree/2240b9d9b1223ffa893c164e5ce4dd542c59f2c4)、[MetaLimits](https://github.com/bassforte123/MetaLimits/tree/07b6e9cd14f96ad578c7b7aa383079e24feea639) 可逐点对照。BlammCo 公开源码 2.2.1、PushingTheLimits 公开源码 1.0.5、CustomItems 旧 `ETGModule` 只作旁证。Captain、Project GNC 等未找到可靠同版源码处保留缺证。静态交点不是安装数；没有把 24 包增量混进原 31 包的 183 条历史查询。

## 第三批新样本：14 包

2026-12-24，#3418，审计与修复起点 `60fc9d35b`。这里按样本分批，不是首批 31 包的第三轮复审。按 55 份 ZIP 根清单与归档名核包，排除不分大小写的 `owner-name` 全版本。复用[社区目录](https://thunderstore.io/c/enter-the-gungeon/api/v1/package/) 476 项，去弃用和失效版本，按累计下载、点赞及玩法选样；从 Thunderstore 实际下载，逐个核 ZIP、托管目录和程序集。Afflicted 未见托管 DLL，不纳入。**14 包 / 14 托管 DLL，交集 0；累计 31+24+14=69 包、37+26+14=77 个托管条目**，不代表兼容率。

两组分别用 Cecil 静读 7 包，按事件、补丁、存档与世界写入追 IL，ILSpy 11.2 深核关键体，并与生产源码、游戏原版程序集、MtG 和可得上游对照。下表按该目录快照下载量排列。E4 仅限四处恢复路径，其余均为局部排除、风险或条件反例。

|包与版本|下载|分级|方法体交点与结论|
|---|---:|---|---|
|SpecialAPI_and_Lynceus-Cut_Characters_Reborn 1.1.4|13192|P1 局部 E4|#3457 `DotZipCarbine` 成长与两项容量引用。`HandleRage`、Vegas 增益另存于协程；Lamey 动态枚举顺序仍需核。|
|Lynceus-The_Minstrel_Custom_Character 1.2.0|8899|P1 局部 E4|#3456 `Neumetronome` 是直接派生被动件，不是原版节拍器枪链。引用 Alexandria 不等于已装载。|
|SpecialAPI_and_Lynceus-Little_Guy_Companion 1.3.2|8569|P1 C/E3|`StrangeRoot.Pickup` 先按实例 `hasgal` 创建；完成旗标不能恢复等待时间。`LittleGuyFindBehavior` 延迟生物，客机非币不由本仓出生后缀登记。|
|KLEIROF-Controller_Aimer 1.2.1|7126|P2 C/E3|`InputGuidedProjectile.Move` 原体内的瞄准注入不覆盖已接管的影子弹；非影子原体放行（A）。不能把局部变量序号当跨版本 ABI。|
|SpecialAPI-Justice 1.0.2|7030|P2 A/B|`ChangeActiveRarity` 只在容量不足时把主动件权重乘 0.1；全部等比例缩放不改归一化结果。代理人背包可能不同。|
|SpecialAPI-Free_Oub_Entrance 1.0.1|7026|P2 C/E3|`Start` 前清空下水道 `WorldLocks`，不再符合共享双锁判定；未自行扣钥匙或强制切层（A）。|
|NevernamedAndLynceus-The_Geneticist 1.0.1|6793|P1 C/E3|入口 1.0.0。`GeneDriver.DoEffect` 写克隆的变异体 GUID、颜色与基因，`GeneticCode.CreateCompanion` 先查库；同 ID 不能恢复这些字段或未合成采样。|
|RatQueenMarcy-TheRatPack 1.1.6|6471|P2 B/E2|入口 1.1.5。`burstedshells` 改弹组与随机射程，`pocketshotgun` 先出生再赋主；`GMStart` 未见直接注册两种破桌件（A）。|
|RPGteam-RPGworld 1.1.2|6247|P0 C/E3|持 Ankh 盾枪且触发 Pig 献祭时，`HandleDeath_CR` 替代枚举器可绕开原迭代器的联机处理；盾枪开火豁免依赖本机玩家列表。|
|RoundKing-Reloaded_Content_Pack 2.4.0|6029|P1 C/E3|`GreyJumpsuit.Upgrade` 的 5 秒加成依赖原引用；`BulletBishop` 死亡随机箱登记小地图不等于网络登记。|
|Lynceus_and_Round_King-Vammopires 1.2.0|5440|P1 C/E3|`ProjectileBloodthirstMod.Upgrade` 的 3 秒加成同类。Holy Goop 恐惧选 PrimaryPlayer；短敌人键不等于出生失败（A）。|
|Silstrom-BetterShop 1.1.0|5007|P0 局部 E4|入口 1.0.0。#3455 普通店 Group2 空位补货。未覆盖额外 NPC、地狱商店和跨端选房。|
|An3s-No_Enemy_Health_Scaling 1.0.0|4394|P2 A|`DelayedStartCR` 修改已列楼层的生命系数，不抹掉本仓人数因子，也不改 Boss 限伤。|
|Milz-Loop_The_Gungeon 1.1.5|4305|P1 局部 E4|#3458 `HellRageOnCombat` 临时伤害引用。`BossDpsCapPatch` 可选写 -1，循环计数、额外出生与神龛层数另验。|

### 恢复路径与反例

- **#3455** [货架](../../src/World/EtgMultiplayerNpcShopRecovery.cs)：我方 `DoSetup` 后缀先看到空锚，另一后缀 `Initialize` 后才追加控制器。旧初态和现态可写出有货但序号 −1 的记录，读回报 `Invalid shop shelf.`。现在捕获时只为缺号商品按实际控制器列表补号，未入列不猜，已售、空锚与 pending 不重排。[读写对照](../../etg-test-lab/offline/Session/test_client_drop_recovery.ps1)含同 ID 逆序、原位替换、重复与未入列拒绝。
- **#3456、#3457** [装备](../../src/Session/EtgMultiplayerRecoveryState.cs)：只对核实的插件 GUID、版本、程序集、类型和字段使用已有 `extra` 的标签加整型或浮点标量，原生非空时不追加。两件连杀 2/1 旧挂载为 0/0，现于 `Pickup` 前恢复，不模拟击杀。枪旧捕获把两个引用与同值永久项一并保存，移除后留下副本；现只留永久项，保存实际成长值，挂载时写回组件和已创建的两项引用，延迟创建则从该值开始。未修改地面通道、协议、存档格式版本或旧记录。
- **#3458** 玩家组件与枪组件均从已装插件程序集按类型定位。旧快照把同值永久伤害和活动增益两份都保存；现仅排除活动组件持有且属于本人的引用，不依靠倍数、持续时间或物品名推断，不恢复剩余时间。[实例与引用](../../etg-test-lab/offline/Session/test_recovery_mod_equipment.ps1)核反例、缺插件、错版本、异主、异类、清零、旧空档、续杀、即时/延迟挂载和移除。[生产编解码](../../etg-test-lab/offline/Gameplay/test_t3_p3_w6_03.ps1)核标量类型与跨端重编号。使用自编替身，不执行样本入口。

上游按点对照：[Cut](https://github.com/november-23/ReturnUnusedCharacters/tree/92e1cfa208cd034539d232d9640ffea48a995aec)、[Little Guy](https://github.com/november-23/LittleGuy/tree/fced09b2d7621522efa5e724fecc3dc7aab512c6)、[Justice](https://github.com/november-23/Justice/tree/4b3e9413e73df7fb2b7f0138c1514326589c059a)、[Free Oub](https://github.com/november-23/FreeOubEntrance/tree/fa9f35404ea12876ff57da75ca306705342eefd1)、[RPGworld](https://github.com/DainPLay/RPGworld-mod/tree/fd06eb80fb33f31943ac9d19f8e808530de0d455)、[BetterShop](https://github.com/appletree3232/BetterShop/tree/1abd0380eb63c353ffb18217df7e1095ff9de072)。Reloaded 和 Vammopires 均声明 [Reload](https://github.com/Lichton/Reload/tree/ffaae18a26cdd8cb34b214683b9f93e0b152408d)，入口均报 1.0，不能据该仓库替代两份发行 DLL。其他六包清单未声明源码。

隔离树 BuildOnly 和五项定向通过。集成门禁及回读见 [#3418](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3418)。另探未准入旧入口 `test_compat_chest_reconnect.ps1` 缺终态类型、`test_r17_a_compatpersistentvi.ps1` 仍取旧字段，基线失败保留，不计 PASS。正式 M6 复用原宝箱夹具，R19-C、R17-B、R22-C 等按自身覆盖分列，不代旧脚本通过。未跑 Affected/Full，未用 WINDOW。

## 第四批新样本：30 包

2026-12-24，#3418。审计起点 `df1f65f00`，接入 #3459 文档后的 `2f32e4262`，产品相同。实时目录请求返回 403，复用第二批 [Thunderstore](https://thunderstore.io/c/enter-the-gungeon/) 的 476 项快照，按各版下载合计、赞数及机制优先筛选，下载量不是实时排名。核对前三批根清单和归档，以不分大小写、不含版本的 `owner-name` 去重，交集 0。**新增 30 ZIP / 34 个托管 DLL 条目，累计 99 / 111**（31/37 + 24/26 + 14/14 + 30/34）。含两组随包旧库，不是 111 个不同插件。六分片元数据索引与 ILSpy 11.2 复核，未执行样本。以下 E4 仅指四个本仓恢复行为，其他保留 E2/E3。

|根包与版本|累计下载|风险和实际调用点|
|---|---:|---|
|SpecialAPI-WMITF 1.1.1|22978|P3 A/E2：`ItemDB.AddSpecific` 登记来源；范围和描述回调管标签，不发放拾取物。|
|KyleTheScientist-SimpleStats 4.2.1|21731|P2 C/E3：除统计外，显式 `setstat` / `setstat2` 还写本地基础属性或翻滚参数。|
|SimplyFentons_Team-SimpleStatsTweaked 0.6.99|19114|P2 E2：`Gun.Attack`、换弹、重算等 detour；显示区分原生主副玩家，不是远客逐席统计。|
|TeamPlanetside-Hatsune_Miku 1.0.4|11839|P1 C/E3：非零 `MikuHarmony` 提前读取 Owner；Leek 异步换物另需验证。|
|KyleTheScientist-Static_Camera_Mod 1.0.1|9146|P2 E2：`EnteredNewRoom`、手动镜头、缩放与 Boss 冻结看本机玩家与房间。|
|An3s-DPSMod 1.0.2|7880|P2 A/E2：`PlayerController.Start` 后订伤害回调，累计统计，不覆写 Boss 限伤。|
|GhostDog-Remove_LOJ 1.0.0|7194|P1 C/E3：`SuperReaperController.Start` 替换的实例接收者与 Hook 方法声明不符，且未带 orig；不能据此确认死神已清除。|
|Dulsam-The_Reference_Collection 1.4.31|6661|P1 C/E3：五型 Snowfox 单枪 `Tracker` 不在基类存档；受伤/消费弹被动增量不在 ownerless 列表。|
|Accidia-The_mist 1.0.0|6569|P1 E2：`DiffusionSmoke` 用 LastOwner 输入、准星和镜头边界，传送及同房眩晕需另验。|
|Lynceus_and_Round_King-RnG_Dept_Ammonomicon_Entries 1.0.2|6281|P2 A/E2：`EnemyBuilder.Init` 涉及 GUID 查询，图鉴登记不能当作替换实战敌种。|
|Gustaavin-The_Western_Bullet 2.0.3|5439|P2 E2：两枪后处理、装填与角色注册待验；两被动是预制属性，不按临时修正处理。|
|BotanikaDevs-Botanika_Custom_Character 1.0.2|5208|P1 C/E3：拖把读取当前 Goop，`MopProjectile.Start` 依赖源枪和动态容器；随包另带两库。|
|LCC-Lords_Complementary_Compilation 1.0.3|4940|P1 #3460 局部 E4：Chunkan 首拾；Headhunter 独立奖励、批量删属性、GFC 给本地主角回血仍 C/E3。|
|nilt_pl-NoBrain 1.2.0|4936|P3 A/E2：`GetLongString` 后缀及 Reload 翻页改提示，不等于神龛实际交易。|
|SilverJacketTeam-SilverJacket 1.1.1|3715|P1 C/E3：电梯 `DoDeparture` 只查原生主副玩家；反应堆和潮湿扩散取主角当前房。|
|SpecialAPI-Spawn_Specific_Chest_Command 1.0.1|3586|P1 C/E3：手动建箱在 `Chest.Spawn`、解锁之后才写 `forceContentIds`。|
|SimplyFentons_Team-Oops_All_Jammed 1.0.9|3514|P1 C/E3：`UnbecomeBlackPhantom` 后可重新黑化；陷阱、Goop、伤害另有 IL 改写。|
|SpecialAPI-Modded_Magnet 1.0.4|3324|P2 E2：本地编号 >823 才调权，零倍移表；还原追加不保证原顺序。|
|Skilotar-Lets_Do_This 1.0.0|3310|P1 C/E3：SwanSong 重挂重置挡死资格，不保留隔层相位、濒死窗口和协程。|
|HellfireJune-Court_of_the_Crimson_King_GCC2 1.0.0|3176|P1 C/E3：Anti-Key 按钥匙增长加随机属性，写回失败不阻止收益。|
|Th3FlyingSharkTeam-SynergyGungeon 1.0.3|3064|P2 A/E2：定时反射写协同几率，检出彩虹局跳过，不是直接出箱。|
|TeamPlanetside-Gatling_Run 1.3.1|3043|P1 C/E3：启用后克隆原 GUID 追兵，另改无敌、清房与落坑处理；不是默认生效。|
|KLEIROF-Item_Blacklist 1.0.9|2969|P1 C/E3：抽取过滤及 `SpawnItem` 前缀换件，可使共享物实际对象与登记 ID 不同。|
|Averito-ETGCoopMultipleItems 1.0.1|2757|P1 C/E3：按 `AllPlayers.Length` 追加箱物和台座，不是按网络席位发奖。|
|TeamPlanetside-Past_Lives_Remorse_GCC3 1.2.1|2620|P1 C/E3：神龛用次、局间标志及死亡订阅需另验；DemonHeart 首拾已有原生位。|
|HackedGamesStudios-GunthersPassive 0.0.7|2615|P1 C/E3：清房后用当时伤害、对 Boss 伤害的终值加 0.05 回写基础值，非单件被动增量。|
|TeamPlanetside-The_Dimension_Hopper 1.0.2|2559|P1 #3461 局部 E4：眼镜加成；锚点独立奖励与补给箱另验。|
|OrganicallyMaz-MazCustomItems 2.0.3|2475|P2 E2：急救包四次使用已有 `numberOfUses` 记录，非私有次数；旧库绑定另验。|
|KLEIROF-Keep_Last_Save 1.0.1|2416|P2 A/E2：改变原版续档条件和按钮，不写本仓网络恢复记录。|
|NotSoAI-Gundustrial_Revolution 0.1.1|2391|P1 #3462、#3463 局部 E4：随从充能、持枪词缀引用。插件版本 **0.1.0**；不还原充能进度或随机抽词。|

### 第四批恢复反例

[采集与挂载](../../src/Session/EtgMultiplayerRecoveryState.cs) · [正负控](../../etg-test-lab/offline/Session/test_recovery_mod_equipment.ps1)。在实际插件 GUID、版本、程序集和字段契约内复用消费位与引用排除，不按名称片段、物品编号或属性数值推断。未改快照格式、网络包或战斗逻辑。

- **#3460**：`LccMod.Chunkan.Pickup` 用独立的 `effectsApplied`，不是原版已拾位。旧替身重建两件得到三件，挂载时额外加 2 甲（不能推断最终护甲多 2）。现在只在空原生扩展记录已消费事实，`Pickup` 前恢复，仍正常挂载。旧空档不猜。
- **#3461**：`DimensionHopper.Goggles.Update` 以诅咒 ×1.5 重建 Coolness。旧快照带走旧值，诅咒 2→4，另有永久 +3 时总计 12 而非 9。现只排除本人被动持有的对象，换值后为 9。
- **#3462、#3463**：满充随从和三条持枪修正分别使夹具旧快照多存 2、3 项。现从 `ExtantCompanion` 上的活动控制器（含派生 Mox）和枪上已施加的实际词缀收集引用；两例都只留同值永久项。核未激活、退充、换枪、异主、非空原生扩展和错版本。未修改活对象，旧副本无法追溯来源。

交叉核对了 12 个可取源码的仓库，按实际 DLL 定案。例如 [GunRev](https://github.com/Notsoartificialintelligence/Gundustrial-Revolution/tree/5c03881793)、[Anti-Key](https://github.com/blazeykat/JuneGunJamSubmissionTwo/tree/de8d8bd503)、[黑名单](https://github.com/kleirof/Item_Blacklist/tree/f9eeb934d4)、[协作奖励](https://github.com/Averito/ETGCoopMultipleItems/tree/04fcf8ffd5)、[Botanika](https://github.com/Some-Bunny/Botanika_Items/tree/843f755ccd)。来源快照不证明版本相同。四项反例均在同一装备入口内计一次，集成门禁见 [#3418](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3418)。不计入两条历史未准入脚本，不以替身替代真实联机或实际补丁顺序。

## 第五批新样本：30 包

2026-12-24，#3418。`4852bfb3a` 起审，接续含 #3459 和 v0.412.1 发行记录的 `25faff26f`。实时目录返回 403，沿用第二批 476 项快照，按跨版本累计下载量及机制选样，不是实时排名。按忽略大小写和版本的 `owner-name` 排除前四批 99 包，交集为零。新增 **30 ZIP / 30 个托管 DLL**，五批 **129 / 141**（99/111 + 30/30）。每包一个托管 DLL；ArchipelaGun 附带的原生库不计入。

六组静读以归档版本的方法体、宿主和本仓调用链为准，另对照 18 个可取源码的项目。上游 [Gungeon Online](https://github.com/AlexUnknown37/GungeonOnline) 0.161.0、[Sandling Invasion](https://github.com/DarkJune0122/Sandling-Invasion) 0.2.0 均不是样本版。五批索引未见插件 GUID 重名；DifficultyIncreaser 的程序集名 `Mod` 与 The_mist、The_Western_Bullet 相同，不等于已证实加载失败。

|根包与版本|累计下载|静态条件与边界（E2/E3）|
|---|---:|---|
|Glorfindel-RatSolutions 1.0.0|17922|P2 C/E3：箭头不推进迷宫，但启用后加载楼层时客机可先于主机揭开活暗门。|
|HeartbeatStudios-QualityColors 1.0.3|14659|P2 C/E3：插件 1.0.2 给货架和台座加品质色；借用描边后固定还黑会丢色，见 #3466。|
|TeamPlanetside-WhatGunClassIsItFrom 1.0.1|10779|P3 A/E2：修饰 `GetModifiedLongDescription` 返回文本，不改枪种或装备键。|
|SpecialAPI-Hat_Loader 1.3.1|8912|P3 E2：`Start` 后缀和本地装饰；共用挂点不能证明影子也会执行。|
|MaoBoulve-ArchipelaGun_Multiworld_Randomizer 0.1.7|7718|P0 C/E3：重挂历史被动仍走地点队首检查；可能消费下一地点，断连时还可能报错。|
|KCLU-HiddenStats 1.0.4|5525|P3 A/E2：界面查本地对象与统计，不是网络队伍统计或奖励写入。|
|KyleTheScientist-Uncapped 1.0.0|4912|P1 C/E3：启用时替代 `HealthHaver.Start`，写负 Boss 上限并跳过单击上限初始化。|
|ApacheThunder-NewPerspective 1.3.0|4225|P2 C/E3：4:3 模式持续写回缩放，可与机甲鼠镜头冲突；3D 或禁遮挡另改遮挡层。|
|Lynceus_and_Round_King-MiscAmmonomicons 1.0.0|4138|P2 A/E2：17 个图鉴别名可进入目录，不是改写原敌人实体 GUID；注册差异另验。|
|WafflesAreTasty-Playable_Sonic 2.0.3|3367|P1 C/E3：Tails 的 22 字节键合法；选敌会过滤禁用的复制体，斩击直伤另缺归属。|
|Holo-Revolution_Pricing 1.0.1|3024|P2 A/E2：改大厅选角和快速重开的价格，不是普通商店扣款；未证静态目标必崩。|
|Qaday-AlwaysDoug 1.0.2|2653|P2 E2：启动及商店更新写本地旗标；DLL 还要求 Alexandria，不能只按包清单判断准入。|
|TeamDogPig-MurdocInGungeon 1.3.1|2371|P1 C/E3：指定 Glitch 房命中名单时前缀可独立生成八台座；未证本包单独填表。扩展角色和骰筒另验。|
|KonoobiSandlingsUnited-Sandling_Invasion 0.1.8|1522|P1 C/E3：改原犬，按 `AllPlayers` 持犬数计算投骰参数，漏远客；未证双掉。|
|SpecialAPI-Jammed_Lord_of_the_Jammed 1.1.1|1519|P1 C/E3：神龛接受分支可早于实际效果写组件；追兵强化按本地诅咒而非队伍均值。|
|Silstrom-Aimbot 1.0.0|1505|P2 C/E3：本地菜单覆盖期间仍可能移动系统光标；未证客机一定有可选目标。|
|Nevernamed-Tim_Companion 1.1.0|1477|P1 C/E3：完整 41 字节键截为 40 仍可能合法，见 #3467；踢击直伤另判。|
|Silstrom-LuckyChest 1.0.0|1400|P1 C/E3：默认关；开启后可换模板、销毁放置中的特殊箱或禁引线，分支条件不同。|
|GoTeamAlex-Gungeon_Online 0.122.0|1372|P0 C/E3：同装即有菜单及默认 F8 冲突；双会话才另争死亡、血量和生成权，见 #3465。|
|Shi_Gen-ReviveMod 1.0.0|1276|P1 C/E3：插件 4.2 按原生双人找搭档，独立复活和写血；伤害热键不以存在搭档为前提。|
|SpecialAPI-Room_Tool 1.0.1|1243|P2 E2：改变房间和 Boss 候选筛选；主机选房和客机回放所选布局分判。|
|SpecialAPI-Just_In_Case 1.0.1|1206|P2 E2：原地追加双持协同；双手采发不证明影子也会激活原生组件。|
|HackedGamesStudios-DifficultyIncreaser 0.0.0|1186|P2 A/E2：难度令牌是被动属性，不是重写 AI 难度缩放；多件叠加另验。|
|SpecialAPI-All_Undodgeable_Bullets 1.0.3|1045|P1 C/E3：默认关；普通碰撞和延迟伤害有不同的翻滚判定，不能外推为无视全部无敌。|
|KyleTheScientist-Oops_All_Fairies 1.0.2|1010|P1 C/E3：插件 1.0.1，命令启用后破罐完成回调可绕过回放禁生妖精的入口。|
|LingotStudio-PIMod 1.0.2|926|P2 E2：动态登记 `PIstol` 和克隆弹体，未按固定 175 号注册；未证必然失配。|
|UltimateDespair-Ultra_Despair_Mod 1.0.0|858|P1 C/E3：`MonokumasSpecialPoison.Dead` 靠掉落退订，恢复销毁旧实例时仍可触发，见 #3464。|
|Silstrom-GungeonUnstuck 1.0.0|853|P1 C/E3：手动救援强写控制与房间状态，客机开门还可能进入解锁请求。|
|wgowl-PreventJammedCompanions 1.0.0|568|P2 A/E2：仅开关打开且已有 `CompanionOwner` 时截黑化，不接管普通无主敌人。|
|RealmsCrossMyths-Items_from_RealmsCrossMyths_0 1.1.0|366|P1 C/E3：`Nexeye.KilledBoss` 仅掉落前退订，旧实例可重复加共享计数，见 #3464。|

### 第五批局部离线修复

以下只验证本仓路径，不是对样本整包评级。集成门禁见 [#3418](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3418)。

- **#3464 [装备恢复](../../etg-test-lab/offline/Session/test_recovery_mod_equipment.ps1)**：原生按索引销毁不走 `Drop` / `OnPreDrop`。在同一玩家的新件准备完成、两类旧表清空前，按引用只撤旧主被动的直接实例伤害监听。保留绑定旧件为首参的静态方法、闭包、异主和离列对象，不触发掉落或回写共享计数。单击反例从 7→9 改为 7→8。
- **#3465 [启动诊断](../../etg-test-lab/offline/Gameplay/test_ggv_goop_warning.ps1)**：`Awake` 先读表会漏后载项。改在下一帧只读一次，已加载的另一联机引擎与 GGV 真值分别告警；缺实例、假值、错误字段或近似键不报。不轮询、不改配置。
- **#3466 [拾取高亮](../../etg-test-lab/offline/Gameplay/test_t3_p3_w14_12.ps1)**：借入或换绑时记颜色和阈值。第三方单改颜色、单改阈值或同时修改后，直接退出和跨帧重新亮白再退出均保留最新外改，另一项不误存白或零。另核自建回收、换材质与原生仍亮。不是对实际像素或所有白色来源的识别。
- **#3467 [随从身份与容量](../../etg-test-lab/offline/Gameplay/test_plan_13_orbital_knife_capacity.ps1)**：Alexandria 0.6.0 按完整键建模和登记。只发布 1–40 字节可打印 ASCII 的 Actor 键，不截尾、不窄化。登记前先清退离列或换键的旧随从。满 32 槽时 A 变非法、B 同拍进入，两种枚举顺序均只发 A 的退场，克隆与邻项保留原键；无克隆也不迟一拍。轨道变体、分页预算不变；另核 [R14A](../../etg-test-lab/offline/Networking/test_r14_a_companions.ps1)。不支持完整 Tim 显示，不修复旧发送端已经截出的短键。

## 第六批新样本：30 包

2026-12-24，#3418，起点 `dff9ba418`。[Thunderstore 社区 API](https://thunderstore.io/c/enter-the-gungeon/api/v1/package/) 返回 476 项。按不分大小写的 `owner-name` 排除前五批全部版本和弃用、无有效当前版的包；不计两款跨游戏管理器、BepInExPack_EtG 框架和独立制图工具 RoomArchitectTool。按全版本下载合计降序取接下来的 30 个游戏内包，不以是否有 DLL 挑样。Tip Pack 下载入口超时，改从 Thunderstore CDN 取得同版，未替换样本。Afflicted 第三批仅预筛、未入分母，本次按角色配置纳入。

30 份根清单名称、版本、依赖集合与目录相符，和历史 129 包交集 0。四包各有一个托管 DLL，另 26 包只有资源或配置，无纯依赖包；帽子包内嵌 ZIP 仅六张图片。**129/141 + 30/4 = 159/145**。六组交叉静读，以 Cecil 读实际程序集、原版 `Assembly-CSharp.dll` 和本仓构建 DLL 补丁对，另追配置消费者。表中 CC 为 Custom Characters 2.2.8，R 为 Reskin Switcher 1.2.4，另核 MtG 1.9.3、Alexandria 0.6.0、ItemTips 2.2.0 等；不假定与声明的旧版相同。补读 Hat Loader 1.3.0 和 Emulate the Gungeon 1.0.1 只作依赖对照，均不计入样本和 DLL 数。

|根包与版本|累计下载|静态交叉与反证（未注明 DLL 的行均为资源或配置）|
|---|---:|---|
|KLEIROF-Auto_Translate 1.2.15|17878|P1 `AutoTranslate.dll`。A/E2：两处同靶不改切层决策或余额。C/E3：启用在线翻译后，房名、昵称标签可能进入服务队列，见下节。|
|Glorfindel-Glorfindels_Tip_Pack 1.0.1|17084|P3 A/E2：三份 `.tip` 含 98 个物品键、61 条协同。ItemTips 隐藏提示再调原委托，不裁决商店、拾取或台座；Ornate Pistol 提示 300 与 Retrash 注册 200 不符。|
|Dallan-Dallans_Item_Reskin_Pack 7.0.1|14167|P2 E2：R 高级替换含轨道、随从和道具特效，改材质、UV 与顶点。与下一包未见同集合且同名的 PNG；不能由此断定碰撞或缓存一致。|
|Dallan-Dallans_Blasphemy_Reskin_Pack 9.0.0|13735|P2 C/E3：214 份剑皮定义，同名蓄力帧有 13 种尺寸，集合指纹不区分顶点、纹理。与 Lamb 均声明 No Blasphemy Beam Shader 1.0.0，本批读到的是 1.0.1。|
|Retrash-The_Afflicted_Custom_Character 3.0.2|12592|P1 C/E3：Soldier、无限 Ornate Pistol、旧纹章。Blight 根据甲或纹章重算自身被动属性，不能推成重复保存永久增益。|
|Crostil-Kirby_With_a_Gun_Custom_Character 1.0.1|12201|P1 C/E3：Convict、无限 Magnum。普通玩家同 ID 枪可来自已改的本机预制体。|
|Dallan-Omicron_the_Loop_Hero_Lich_Custom_Character 2.4.2|12182|P1 C/E3：Hunter 与 Pilgrim 同为 Guide；无限 Makarov。去基底特效名单指向 `playeromicron`，不等于清走队友的狗。|
|Dallan-Dallans_Hat_Pack 4.0.0|10283|P3 A/E3：540 份帽子定义按所在目录寻图，重名文件不等于登记键冲突。Hat Loader 与 Alexandria 的 Start 后缀涉及玩家；影子实际佩戴与跨端显示仅 E2。|
|Jorindi-JohnWick 1.1.0|8259|P1 C/E3：短名 John、Pilot、无限 Trank Gun，附狗和射击加成；随从键不能还原角色基底上的差异。|
|Gustaavin-CustomCharacterPortPack 1.0.1|7032|P1 C/E3：简介称 14 角，实有 12 份 `characterdata.txt`、11 个内层 manifest。Prince 引用 Bleaker 枪及七颗玻璃石，多个角色共用 Convict 或 Soldier。|
|Dallan-The_Lamb_Skin_Pack 5.0.0|6557|P2 E2：12 份定义覆盖角色和武器，普通、替代武器组有同名 VFX；选择与撤销顺序可能改变本地表现。|
|SpecialAPI-No_Blasphemy_Beam_Shader 1.0.1|6549|P2 `GungeonNoBlasphemyBeamShader.dll`。A/E2：`Awake` 改 417、813 首弹的共享精灵定义，不是逐发拦截。R 撤销与 `materialInst` 写入顺序另判。|
|Dallan-Warmer_Bullet_Kin 1.3.1|6360|P3 A/E2：35 张整图走 MtG，另有可玩 Bullet 换肤与 Lamb 同组；不是改写敌人身份或生成。|
|Dallan-Robot_Alt_Reskin_Colorful_Termbots 1.2.0|6328|P3 E2：15 套替代色共用 Robot 换装位；恢复的服装标志不是配色编号。|
|Dallan-Breach_Christmas 2.1.0|6284|P3 E2：大厅 67 张贴图与 Breach Renovations 同组，和 Halloween 也有同名键；同组选项不作叠加。|
|Stogie-The_Cosmonaut 1.2.0|6279|P1 C/E3：Pilot、无限 Makarov。`nn:moonrock` 生成环绕子弹并调玩家后处理；有效 Owner 的 `OnDestroy` 有退订，不能照搬 Dax 结论。内层 `.md` 不计第二角色。|
|Sussybakaamongmrfeaster-Cultist 1.3.0|6082|P1 C/E3：CoopCultist 基底，Dart Gun、Number 2、Ration；原生自救口粮不是友情饼干，选旗与队伍效果分判。|
|Law-Doom_Slayer 1.0.2|5847|P1 C/E3：Soldier，配置一心四甲；Super Shotgun 由 R 换 `elephant_gun`，不是一把新增的网络枪。|
|Fridgenstuffs-dax_Custom_Character 2.0.0|5751|P1 `Daxmod.dll`。C/E3：Hunter、无限 Witch Pistol。Weird Bell 恢复残留监听见 #3468；自行变形和随后改生命上限仍未接管。|
|An3s-Boom_Damage_Sound 1.0.0|5595|P2 `BoomMod.dll`。C/E3：Detour 调用原委托后订阅受伤和真死亡；倒地截流与远端表现不保证派发这两种原生事件。未见其改伤害。|
|PortsGalore-Sakuya 1.0.1|5308|P1 C/E3：Convict、无限 Klobbe、Aged Bell 和 Knife Shield，额外主动容量 1，见 #3469。`Sakuya/characterdata.txt` 需落在 CC 扫描范围；Emulate 扫 DLL 不代替 CC 读配置。|
|totally_real_team-The_Child_CC 1.0.0|5226|P1 C/E3：`Rogue` 在 CC 解析失败时回落到 0（Pilot），不是稳定新枚举；无限 Tear Jerker 不等于 Demon Head 也无限。|
|EpimetheusEntertainment-EpimetheusEntertainmentsRat 1.0.2|5165|P1 C/E3：Convict、无限鼠层枪、主动容量 +2，见 #3469。Gnawed Key 316 是 `SpecialKeyItem`，727 是 `KeyBulletPickup`，鼠锁退款按实际 `keyType` 判。|
|Dallan-Dallans_Marine_Reskin_Pack 1.2.1|5119|P3 A/E2：四套高级替换修改 Marine、大厅和小地图素材，未见改动角色身份或初装。|
|Sanikymodsnstuff-Sonic_the_Hedgehog 1.1.0|4965|P1 C/E3：Convict、无限 .38 Special、Bullet Time，配置翻滚伤害 90。原生 `ApplyRollDamage` 读本机属性，重选基底并不保留该值。|
|Dallan-Breach_Halloween 1.4.0|4823|P3 A/E2：52 张大厅贴图与 Breach Christmas 共享相对键，门面换图不产生开门或换层事务。|
|Dallan-Hunter_Reskin_Gun_Monk 1.5.0|4817|P3 A/E2：Guide 的两张摸宠帧不是狗的资源，不改变随从 `EnemyGuid`、Owner 或 Petter。|
|Dallan-Gungeon_Christmas 1.4.0|4810|P2 C/E3：清单涉及矿车、商店和瓦片，未列环境整图及 Synergrace 共 32 张；与依赖包的 `Christmas/christmas-resprite.spapi` 仅大小写不同，Windows 平铺可覆盖。|
|Warrens-The_Ninja 1.0.5|4701|P1 C/E3：Pilot，Magnum 与无限 .38 Special 并存，另有血巾、暗影弹和诱饵；恢复枪 ID 不代替围巾及诱饵归属。|
|Golden-AimbotCC 1.0.3|4600|P1 C/E3：Robot 基底，明确写甲 1、无限狙击枪、Scouter 和激光瞄具。不是自动瞄准插件；不能由配置断言最终血甲。|

### 第六批交叉定位

- **同靶与异常**：四个新 DLL 中定位三处直接重合。Auto Translate 的 `GameManager.LoadNextLevel` 无返回值前缀只尝试复制图集，无论先后都不代替本仓的客机拒绝、主机检查点或原生 `nextLevelIndex` 递增。被拒时仍可能执行；`NativeFloorLoadFinalizer` 只按作用域收尾并返回原异常。`GameUIRoot.UpdatePlayerConsumables` 前缀写两个标签的 `autoSize`，本仓后缀维持硬币可见性，不写同一字段；前缀直接解引用标签，不能保证异常后后缀仍运行。Boom 的 `PlayerController.Start` 包装先调下一层再订阅；本仓可拒影子原体，不保证在外层的包装不订阅，也未证影子实际触发伤害或死亡事件。
- **共享 UI**：[房间列表](../../src/Gameplay/ItemsAndOther/UI/EtgMultiplayerBrowserUi.cs)与[席位名](../../src/Session/EtgMultiplayerLobbyPanel.cs)写 `dfLabel.Text`。翻译后缀可经 `DfLabelTextAddCall → AddTranslationRequest → SubmitRequest → TranslateBatchCoroutine → ITranslationService.StartTranslation` 交给服务；须接受声明、配置有效、启用标签翻译、通过筛选且未命中缓存等。不是直接读协议，也未证实际外发。可选 ItemTips 补丁介入字体、换行与提示定位，不能把提示当成交回执。
- **选角**：15 包含 26 份不同短名的角色配置。CC `FoyerCallbacks` 调原委托后追加选角，本仓同挂 `Foyer.SetUpCharacterCallbacks` 处理 Cultist。CC 2.2.8 只有 21 个 `foyerPositions`，`AddCharacterToFoyer` 遇到序号 ≥21 返回空；若全登记，至少五个不能靠该路径摆旗，不预测顺序。`CharacterBuilder` 的顺序号不是主玩家 `characterIdentity`；[恢复选旗](../../src/Session/EtgMultiplayerReconnect.cs)按原版枚举找原版路径，[影子](../../src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatShadowCharacter.cs)的 11–254 扩展身份无法区分同基底。
- **枪与归属**：22 份配置写有 `infinite`。`CheckInfiniteGuns` 首次还写数据库预制体，`ResetInfiniteGuns` 按本机主副玩家恢复备份，不是永久污染，也不是影子枪 `LocalInfiniteAmmo`。本仓 `SelfEquipText` 按持有实例上报有限枪资格，不按主机预制体推断对方资格。重新挂枪取本地库，弹量、弹匣并不还原 CC 的无限、死亡保留、禁丢和初始持有人限制。不能按同 ID 给全员补旗标。
- **换肤与复用**：R 的 `IndividualReplacement` 改 `materialInst`、UV 和可选顶点，撤回时恢复先前记录；剑气插件另改共享 `material` 及 `materialInst`。若后者夹在换皮与撤销之间，二者来源可分离，实际命中同一定义及顺序待验。队友弹 `0x77` 不传材质；同集合同帧复借也可重建材质，掉落卡在暂停等门禁不满足时清图标，不能仅凭缓存键相同断言旧纹理残留。不为此逐帧刷新或改池策略。

### #3468 旧道具的弹丸后处理 · C/E3 → 局部 E4

`weirdbell.Pickup` 在基类前直接订阅 `PostProcessProjectile`，每次派发独立抽取 1/16 的挂命中回调机会。原版 `RemoveAllPassiveItems → RemovePassiveItemAt` 移出并销毁，不走 `Drop`；该类未通过 `DisableEffect` 清理此事件，模拟掉落反而会调用 `HealthHaver.Die`。同一玩家重装后，`DoPostProcessProjectile` 会把新弹交给新旧两件。

[恢复替换](../../src/Session/EtgMultiplayerRecoveryState.cs)在新件准备成功、旧列表尚在时，读取原版私有 `Action<Projectile,float>` 事件委托，按引用筛出本人在列旧主被动的直接实例监听，经事件退订。与 #3464 共用归属判据，不整表覆盖、不碰在途弹丸、不按插件名分支。[装备回归](../../etg-test-lab/offline/Session/test_recovery_mod_equipment.ps1)在修复前宿主复现 `observer,old,new` 和清空后旧件残留，候选为 `observer,new`。覆盖观察者先后注册、两次连续恢复、重复订阅、准备失败、空表、异主、离列、闭包和绑定旧件的静态方法。仅离线替身，非实际插件加载顺序。

### #3469 主动槽不足时的恢复 · C/E3 → 局部 E4

Sakuya 与 Rat 各有两件主动。若重选回单槽 Convict 且没有其它扩槽，原生 `GetEquippedWith` 为第二件调用 `DropActiveItem`。放行会丢出刚恢复的首件；若重连未就绪等条件持续拒绝，试 100 次后仍插入，重算属性时 `UpdateInventoryMaxItems` 会一直尝试丢出末件。返回 `false` 不能终止该循环。

[掉落前缀](../../src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs)在原生确实试图丢弃本次重建的主动实例时抛出恢复错误，沿用挂载失败隔离，退出后释放引用。不预判原生叠放、扩槽与传送器配对规则，不增加容量。装备夹具用有界模型重现误丢和拒绝无进展；两种掉落策略均在第一次冲突中止，正常双槽、同型异物、退出后丢弃另验。未回滚已发生的原生副作用，不是 CC 身份恢复成功。集成门禁见 [#3418](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3418)。

## 第七批新样本（30 包）

2026-12-24，#3418，起点 `c056176f6`。[Thunderstore 社区 API](https://thunderstore.io/c/enter-the-gungeon/api/v1/package/) 本次返回 476 项。沿用第六批范围：按不区分大小写的 `owner-name` 排除前六批 159 包的所有版本、弃用和当前版非活动项，排除 r2modman、GaleModManager、BepInExPack_EtG、RoomArchitectTool。按全版本累计下载量降序，同分按包名排序；首选 CDN TLS 连接失败，改用目录所列官方下载入口，30 包全部取得，未跳包。根清单名称、版本和依赖集合均与目录一致，新增标识 30，历史交集 0。

**159/145 + 30/2 = 189/147**。20 包含 CC 配置，8 包仅换图或换肤配置，2 包各有一个直接分发的托管 DLL。Cecil 另递归静读两个内嵌 ZIP：NinjaSprites 仅 124 PNG；AllFloorsSafety 的工程 ZIP 内另有 **155** 个托管条目（bin 66、obj 1、packages 88），其中 10 个 NuGet 包再含 **88** 个。后两层含游戏、引擎、框架及同 GUID 的调试副本，不是新包或可直接加载的新增插件；本批递归物理条目为 2+155+88，**不把 243 份工程条目加进分发列**。未解包到游戏目录，未用随附旧库推断当前原版。

|根包与版本|累计下载|交叉判定（除标注 DLL 的两行，均为资源或配置）|
|---|---:|---|
|Stogie-Lamey 1.0.0|4311|P1 C/E3：CC 的 Lam3y 用 Convict，配置子弹时间、激光瞄具与太空龟；同基底恢复不选回此旗，跟宠按实例另认。|
|Dallan-Bullet_Reskin_Adventurer 1.4.0|4287|P3 A/E2：R 的 11 份 Bullet 方案替换角色、大厅和小地图素材，不是 11 份角色身份。|
|Klyntar-ETERNAL_SLAYER 1.0.3|4155|P1 C/E3：Soldier，八枪标无限，另有冰弹、钩爪。短名 Slayer 与第六批 Law-Doom_Slayer 相同；声明 R 不代表本包另有换肤代码。|
|PixelFez-Grunt_from_Madness_Combat 1.0.0|4033|P1 C/E3：Convict，一心一甲，只有 M1911 标无限，不含 Machine Pistol；不能按枪 ID 复制无限资格。|
|Vutrizz-Goku 1.0.4|3925|P1 C/E3：Convict，Casey、Glass Cannon 标无限，翻滚伤害 90；两项换图依赖均在本批，贴图不携带这些属性。|
|Astral-Astral 1.0.5|3898|P1 C/E3：Convict，配置四甲、额外主动容量 3 和钩爪；依赖第六批剑皮旧版，恢复装备不保证恢复扩槽。|
|AnimeGungeoneers-The_Metal_Bat 1.1.1|3759|P1 C/E3：`Rouge` 不是枚举，CC 回落 Pilot；无限 Casey、白金子弹和额外主动容量 4。未据此认定累计成长已恢复。|
|TheRotBot-AllFloorsSafety 1.0.2|3745|P0 `ETG_AllFloorsSafety.dll`。C/E3：货币、商店、水桶、卖坑、初装及隐藏层。#3471、#3473 只修主机确认和终态发布，见下。|
|Dallan-Pilot_Reskin_Primerdyne_Cyborg 2.4.1|3718|P3 A/E2：Old Carl 与 Primerdyne Cyborg 同属 R 的 Pilot 组，SpaceRogue 是资源集合，未新增角色枚举。|
|ApacheThunder-ShotgunKinSwapper 1.2.0|3558|P2 `ShotgunKinSwapper.dll`。A/E2：大厅换装而非敌人替换。C/E3：备用装布尔位不能区分指定图库或共享材质，见下。|
|Vutrizz-Kamehameha 1.0.1|3540|P3 A/E2：MtG 精灵目录覆盖 Glass Cannon、光束及图鉴；未改光束命中、弹药或伤害结算。|
|EpimetheusEntertainment-EpimetheusEntertainment_Frisk 1.0.1|3531|P1 C/E3：Convict，初装依赖 Once More 的 `nn:gundertale`，无限与扩槽 1 不是武器映射的一部分。|
|totally_real_team-Jacket_CC 1.0.2|3502|P2 C/E3：Convict，Casey 与 Winchester 未标无限；同基底原版旗不指定 Jacket。|
|totally_real_team-Goose_CC 1.0.0|3497|P2 C/E3：Convict、无限 SAA 和纸箱；枪标志与主动装备各自恢复，不能假定隐身中间态重现。|
|OrganicallyMaz-MazCC 1.2.3|3484|P1 C/E3：Convict、无限信号枪，背包及两个 `mazci:` 初装依赖 MazCustomItems 2.0.3；配置字符串不代替双方内容准入。|
|side_dish-CC_Voiceroid_skin_pack_EtG 1.0.0|3457|P2 C/E3：13 份 CC 配置只列基底与名字，不是 R 换肤。两份 `rogue`、三份 `SpaceRogue` 均回落 Pilot，占用选角名额。|
|CustomCharacters-NikoCustomCharacter 1.0.0|3377|P1 C/E3：只声明 BepInEx，实际要 CC 发现 `Niko Oneshot`；Guide、无限 Cat Claw、燃烧瓶和发射器。|
|CustomCharacters-RalseiCustomCharacter 1.0.0|3369|P1 C/E3：只声明 BepInEx；父目录与 Ralsei-ENG 均写 Ralsei，Guide、无限 Teapot。与第二批 TeamPlanetside-Ralsei 并非同一包。|
|PixelFez-Ray_Gun_from_COD_Zombies 1.0.0|3343|P3 A/E2：Flash Ray 的武器、图鉴及光束帧；两份 `desktop.ini` 不是加载入口，未新增枪或光束补丁。|
|Jorindi-ThePlunderer 1.1.0|3302|P1 C/E3：清单未列 CC；Pirate 的 `Rogue` 回落 Pilot。决斗手枪标无限，Blunderbuss 未标。|
|totally_real_team-The_mimic_CC 1.0.0|3260|P2 C/E3：Marine 解析为 Soldier，四甲、无限 Magnum、两个宝箱相关被动；未见自行接管开箱的代码。|
|LiZ0only-The_Intruder 1.0.2|3187|P2 C/E3：Convict、Casey、Trank Gun、Double Vision；带 `intruder-ccremove.spapi`，注释中的 infinite 不算枪标记。|
|Dallan-Gungeon_Halloween 1.5.2|3172|P2 C/E3：与依赖 Breach Halloween 的 `plugins/Halloween/halloween-resprite.spapi` 仅大小写不同，组名却不同；31 张 Synergrace 图不在该清单所列组内。|
|Vutrizz-Power_Pole 1.0.0|3146|P3 A/E2：Casey 图鉴和武器帧，含一份 `.pdn`；未改变挥击、反弹或持有人。|
|EpimetheusEntertainment-Zagreus 0.0.1|3108|P2 C/E3：Pilot、Blasphemy 和狼；选角、剑气材质和随从 Owner 不是同一状态。|
|Dallan-Bullet_Alt_Reskin_Rabbit_Recolors 1.0.4|3038|P3 A/E2：R 的 15 套 Bullet Alt 配色指向替代装集合；不是 15 个备用槽。|
|EpimetheusEntertainment-EpimetheusEntertainmentsNinja 1.0.3|3038|P1 C/E3：短名与第六批 Warrens-The_Ninja 重合。Ninja 枚举 3 有效，但原版身份选旗回落 PlayerRogue；烟雾弹和爆炸诱饵依赖容量。|
|Nevernamed-The_Mistake_CLASSIC 0.1.2|2999|P1 C/E3：Robot、无限 Klobbe、Derringer、垃圾与玻璃石，配置每层空响修正 −1；不以枪数推断空响或随从状态。|
|PixelTGMD-Pixel_Hunter 1.0.3|2974|P2 C/E3：Hunter 解析为 Guide；有 Casey、全金属外壳等初装，是 CC 角色配置，不是单纯换图。|
|Dallan-Convict_Reskin_Casual_Convict 2.1.0|2963|P3 A/E2：R 的 Convict 高级替换只列角色和大厅素材；不改变过去关资格。|

### 第七批交叉定位

- **重名有两层**。12 包的 `plugins/characterdata.txt` 路径相同，分目录可防文件覆盖。但 CC 2.2.8 的 `Loader.LoadCharacterData` 递归查找，短名空格换下划线、加 `Player` 后转小写，`CharacterBuilder.BuildCharacter` 以此键 `Add`。33 份配置只有 32 个键，13 份配置有非注释的无限枪；`playerralsei` 在同包内重复，`playerslayer`、`playerthe_ninja` 跨第六、七批重复。若均构建到该步，后项不能以同键加入，不预测谁先成功。目录隔离不能增加 21 个旗位或改变[恢复选旗](../../src/Session/EtgMultiplayerReconnect.cs)。本批 20 个 CC 包中 17 个直接声明 CC，另三包须自行核实依赖和扫描位置。R 按 1.2.4、MtG 按 1.9.3 核对，不假定旧版完全等价。
- **ShotgunKinSwapper**：清单 MtG 1.9.2，插件 1.2.0。`GameManager.Awake` 包装调用下一层再安排大厅检查。读取 5005 和目标角色 1000，找到换装器后改 `TargetLibrary` 所用集合的材料及 `materialInst`，清自定义触发并反射调 `Start`；本仓教徒匹配的是 `Update`，未见同靶。原版换装交换两库，离厅清备用槽不等于清当前库。远端按本地预制体选库，[重连](../../src/Session/EtgMultiplayerRecoveryState.cs)只对备用位差异调用无参换装，不能重建具体目标库。不假设场景中的库一定不同。
- **AllFloorsSafety（AFS）**：清单依赖为空，但根程序集引用 MtG API 和 RuntimeDetour 21.12.13.1，插件自报 1.0.0。`GMStart → SetupHooks` 尝试装 10 个业务钩。对照构建 DLL 的 `-ShowPairs`，可直接定位 `MinorBreakable.Break()` / `Break(Vector2)`、`FireplaceController.OnFireExtinguished`、`ShopItemController.Interact(PlayerController)` 和 `ShopSubsidiaryZone.HandleSetup(BaseShopController,RoomHandler,List<GameObject>,List<ShopItemController>)`，分别 4/5/2/5/1 对。本仓 `PlayerItem.Pickup` 另由原版程序集 `GetTypes` 枚举，归于动态审核，不混加。AFS 业务实例回调传入插件对象，换装器实例回调传入类型对象；宿主 Detour 22.1.29.1 构造器的非空检查不能证明接收者正确或必然拒绝。以下按钩生效分析，不由启动先后推断内外层。
- **初装、克隆与随从**。AFS 的 `SetupItems` 直接和经 `ItemBuilder.Init` 两次进入 `FakePrefabHooks.Init`，每次含直领被动、主动拾取及五个非泛型克隆重载；每层只转发一次，双装不是双领。另挂 `EnemyDatabase.GetOrLoadByGuid`，未见本包填充同伴表。`InitializeInventory` 在下一层返回后按名直领 Safety Round；实物是普通 `PassiveItem`，不是原版大师弹。影子 Start 被拦截，恢复按兼容目录及实例重新挂载，不靠名称补发。模板激活、重选初装拦截后的克隆去向及注册失败仍待同装验证。
- **原生事务**。AFS 自写 `m_currency`，不走原版 `Mathf.Max(0, value)`；鼠钥匙不足额路径不能假设仍分期。圆桌的纹章在 `Initialize` 后设免费并改共享 `PersistsOnPurchase`，有纹章时 `Interact` 早退。若外层整段替换不调下一层，可绕过本仓 NPC 准入、钥匙预留或货架登记；下游发物、`PurchaseItem` 和商店生成后重采样仍可能执行，不能判定整笔交易丢失。`Sell Creep (Nakatomi)` 条件可另查本地主玩家的大师弹或 Safety Round，不是远端背包证明，也不能据此断言主机布局快照失效。不接管这些事务。

### #3471 未破碎不确认成功 · C/E3 → 局部 E4

AFS 按城堡、非空且不可点燃的 Goop 判保护对象，不按桶名。两个 `Break` 重载各自判断，不互调。灭火包装在返回后置位，获准破坏前先清位；原版禁用件也可不置 `m_isBroken` 直接返回。旧[主机请求](../../src/World/EtgMultiplayerEnvironmentRequests.cs)却无条件回复 Applied/1。现在只在 `IsBroken` 成立时计成功，否则走既有 Unknown/0；已碎仍 Terminal。与[发布及回放](../../src/World/EtgMultiplayerEnvironmentReplayViews.cs)的破碎判据一致。

[定向回归](../../etg-test-lab/offline/World/test_minor_break_ack.ps1)编译实际请求及前后缀，默认用替身，`-CoreDir` 指向独立框架副本时两次启动自编夹具，交换 Harmony 与 RuntimeDetour 注册顺序。旧版在模型与 Harmony 先装时均复现原生调用及广播 0、却计成功 1。候选两序核放行、拦截、原生禁用、已碎及异常的调用数、回执、计数与发布。只验主机无参请求，不推定真实插件嵌套或客机可回放。

### #3473 替代卖坑开口终态 · C/E3 → 局部 E4

AFS 的 `HandleSoldItem` 迭代器调用自有 `HandleSellPitOpening`，不经过[原版协程包装](../../src/World/EtgMultiplayerSellPresentation.cs)。`OnDisable` 可能晚到；爆炸标记在等待前已置位，单凭该位不能发开坑。两份方法体均在换破栅格后同一步解除防坠。现复用[主机隐藏入口扫描](../../src/World/EtgMultiplayerHiddenFloorEntries.cs)，通过原有同层活远客、楼层和切层门禁且实际看到已炸、非空破栅格时，调用既有单调发布。第一条即可是 revision 1、阶段 3，不伪造阶段 1/2、爆炸或切层。空图仍沿用原来的通行判定，但不作发布证据。

[入口与发布回归](../../etg-test-lab/offline/World/test_stage2_5_hidden_floor_dwell.ps1)旧版替代开口无终态；修后核扫描先到、原生三阶段先到、重复扫描、远离坑口、未炸、完整或缺图、无活远客和加载/恢复屏障。[入口负控](../../etg-test-lab/offline/Networking/test_t3_p2_w7_10.ps1)保留四条路线。验证到发送边界，不代收包或真实同装。集成门禁及未验项见 [#3418](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3418)。

## 第八批新样本（30 包）

2026-12-24，#3418，起点 `f79a778a7`。[Thunderstore 社区目录](https://thunderstore.io/c/enter-the-gungeon/api/v1/package/) 返回 476 项。按 `owner-name` 忽略大小写及版本排除矩阵 189 包，排除弃用、当前版非活动项及前批四种工具/框架；按全版本下载合计降序、同分按标识排序。第 8 位 TeamGAE-Gun_Animation_Editor 1.6.5（2684）是独立制图应用，根包只有说明、图标、清单和两个工具 ZIP，不算游戏 Mod，顺延至 Shadow Rider。MtgTwitchAPI 虽有 Tools 标签，实际是进程内插件，保留。官方下载均可达，无下架或失败补位。30 份根清单的名称、版本及依赖集合与目录一致；新旧标识交集 0，也没有与前七批同名不同作者的根包。

**189/147 + 30/5 = 219/152**。20 包仅 CC 配置及资源，5 包仅贴图或换肤，3 包 CC 加插件，2 包仅插件；后五包各直接分发一个托管 DLL。30 包内未见嵌套工程压缩包。按根清单列依赖，B = BepInExPack_EtG 5.4.2101，其他缩写见表首；“无”只指未声明。DLL 按 Cecil 读到的实际插件版本列出，不用 ZIP 版本代替。A 仅排除表内指明的冲突。

|根包与版本|累计下载|声明依赖|交叉判定|
|---|---:|---|---|
|EpimetheusEntertainment-EpimetheusEntertainmentsShell 1.0.2|2912|M1.6.2、CC2.2.2|P2 C/E2：Shell 基于 Bullet，初装只列 Live Ammo，不能据基底推定剑或装备已恢复。|
|GamandFriends-Blues 1.0.0|2869|M1.5.3、CC2.2.1|P2 C/E2：Convict，一心一甲、无限 Grey Mauser 与节拍器，枪号不携带角色无限标记。|
|bwob-Skeleman 1.3.2|2868|无|P1 C/E3：Skeleton，Sling 无限；与 SKELETONZ 同键而初装不同。|
|PixelFez-Juggernog_Over_Heart_Dispenser 1.0.0|2773|M1.5.3|P3 A/E2：53 张商店集合贴图，不接管取心、存心或扣款。|
|Klyntar-Carnage 1.0.6|2766|M1.5.3、CC2.2.1、R1.2.0|P2 C/E2：`Carnage/characterdata.txt`，Pilot、无限 Mutation、重靴和荆棘铠甲，不是只换外观。|
|MC077-MC07 1.1.14|2736|M1.5.3、CC2.2.1|P1 C/E3：Pilot，额外主动容量 2，Rogue Special、Fightsabre 均标无限。|
|EpimetheusEntertainment-EpimetheusEntertainmentsCosmonaut 1.0.1|2700|M1.6.2、CC2.2.2|P1 C/E3：Pilot，Cosmo 与第六批 Stogie 同键；本版配 Blast Helmet，对方配 `nn:moonrock`。|
|eltiolavara9-Nitra_Resprite 1.3.2|2679|M1.5.7、B|P3 A/E2：72 张 DynamiteGuy 集合贴图，未改爆炸或易碎物事务。|
|FunniHeCool-Kirby_Gungeoneer_skins 1.0.2|2666|CC2.2.2、M1.6.1、B|P1 C/E3：实际有八套 Convict 初装；含伙伴、友谊饼干等，八键均与 Crostil 彩色包重合。|
|kio_stdioh-Custom_Character_Kotonoha_Sisters 1.0.0|2645|M1.8.7、B、CC2.2.7|P1 C/E3：Akane、Aoi 均写 rogue，分别配无限 Shades、Smileys 左轮；与第七批 Voiceroid 重名。另有 24 张共享武器帧、2 张图鉴图。|
|Fluoride-Solid_Snake 1.0.0|2633|M1.9.2、CC2.2.8、A0.4.24|P2 C/E2：Snake 的 Marine 解析为 Soldier，M1911 标无限，另有干扰弹、箱子和腰带。|
|Mistyk1-Speedrunner_Custom_Character 1.0.0|2603|CC2.2.2、M1.6.2、B|P2 C/E2：Robot、无限 AWP、巫妖眼弹；并非修改全局计时的插件。|
|TitanSans-The_Detective 2.0.0|2551|M1.5.3、CC2.2.1|P1 C/E3：Lam3y 与第七批 Lamey 同键，本版初装少激光瞄具。|
|specterjo-The_Hitman_gloved 1.0.0|2526|M1.5.0、B、CC2.2.1|P2 C/E2：Hitman 基于 Pilot，Plunger 无限、银弹与双重视野，不是纯手套换图。|
|FunniHeCool-Kirby_convict_skin 1.0.2|2434|CC2.2.2、M1.6.2、B|P1 C/E3：kirbygun 与第六批 Kirby With a Gun 同键，本版配罪犯初装而非无限 Magnum。|
|atbmo-bmo 2.1.1|2427|M1.6.1、CC2.2.1|P2 C/E2：`bmo/` 内 BMO2.0，Robot、无限 3rd Party Controller；恢复身份不是短名。|
|Dallan-Robot_Reskin_Rainbow_Robot 1.1.0|2426|M1.9.2、R1.2.2|P2 C/E2：15 份 Robot 方案与第七批 Rabbit Recolors 的 15 个配置路径相撞，实际组名不同；与黑红包的 Robot 同组不同选项。|
|Darius_The_Templar-Knight_Templar 1.2.5|2404|M1.9.1、CC2.2.8、R1.2.4、A0.5.14|P1 `TemplarItems.dll` 1.0.0。C/E3：另记本地角色预制体、接触免伤与装备状态。盾后缀不裁决主动道具。|
|Crostil-Kirby_Color_Pack_Custom_Character_Pack 1.0.0|2395|CC2.2.2、M1.6.1、B|P1 C/E3：八套均配无限 Magnum，与 FunniHeCool 八色包同路径同键。|
|Viwi_mods-Cap 1.1.0|2390|B、M1.6.2|P1 C/E3：Cappy，未列 CC；`armor:` 留空，CC 2.2.8 解析失败会报错并跳过该值，不等于拒载整包。|
|TeamTwitchAPI-MtgTwitchAPI 1.1.7|2357|B、M1.6.2|P2 `MtgTwitchAPI.dll` 1.1.7。A/E2：无直接补丁；投票及回调按进程运行，不能代表全队授权。|
|AnimeGungeoneers-MetalBat 1.0.0|2308|M1.5.7、B|P2 A/E2：不是第七批 The Metal Bat 角色，不改挥击。C/E2：Casey 的 26 张武器贴图和一张图鉴图与 Power Pole 同路径。|
|An3s-Coop_Versus_Mod 1.0.1|2307|M1.1.3|P0 `CoopVs.dll` 1.0.1。C/E3：未开对战也可清 Boss 输入锁，另有本地二号玩家操敌。联机前停用插件。|
|itsnottemmy1-Void_Marshal_Custom_Character 1.0.0|2293|M1.5.3、CC2.2.1|P1 C/E3：Convict、额外主动容量 2，Laser Rifle 标无限，Void Marshal 未标。|
|arcabe-SKELETONZ 0.1.7|2274|M1.9.1|P1 `SKELETON.dll` 0.1.5。C/E3：遗漏 A、CC；Skeleton 与 Skeleman 同键，另有 Testman。Gungear Slime 齐射监听见 #3474。|
|AzazelWormwood-Arrness 1.0.3|2266|A0.3.27、B、CC2.2.2、M1.7.2、N1.0.2、Once More 1.30.0、Prismatism 2.7.9|P1 `arness.dll` 1.0.0。C/E3：根目录 CC、`arness-ccremove.spapi`、跨包初装，披风另设飞行与翻滚。|
|Creeper-Druid 1.1.0|2253|CC2.2.1|P2 C/E2：Guide，无限弓、Baby Good Mimic 和 Wolf；两件道具不证明两只随从或命中归属。|
|Law-Black_and_Red_Reskin_Pack 1.0.1|2248|M1.5.3、R1.0.0|P3 A/E2：六份换肤配置，含 Robot、Marine 及四个备用装组，无新增角色或装备。|
|Randoms-JustATestCharacter_BKY 1.5.0|2218|CC2.2.2、M1.6.0、B|P2 C/E2：Bakey 写 Rogue，`Range Multiplier` 不匹配 `RangeMultiplier`；带无限 M1911、弹药架和太空龟，仍须关闭 GGV 固定键补弹。|
|IceInMilk-The_Shadow_Rider_Custom_Character 2.0.0|2175|M1.5.3、CC2.2.1|P2 C/E2：`Shadow Rider/plugins/` 下 Shadow，Rogue、Blooper、Shadow Clone、Scope；不是本仓影子实例。|

### 第八批交叉定位

- **路径和角色键**：23 包共 39 份 `characterdata.txt`，其中 26 份初装标无限，20 包直列 CC。13 包的 `plugins/characterdata.txt` 路径忽略大小写后相同。两套八色 Kirby 在 `plugins/` 下有 3,448 张图和 8 份配置路径重合；分目录能防文件覆盖，不能隔离 CC 的字典。按 2.2.8 `Loader.ParseCharacterData → CharacterBuilder.BuildCharacter` 规则得 **30 个不同键**：`playerkirbg` 加 Blue、Crostil、Gray、Green、Orange、Purple、Red、Yellow 后转小写，另有 `playerskeleton` 重复。与第六、七批缓存另重合 Cosmo、kirbygun、Akane、Aoi、Lam3y 五键。仅当都被扫描并构建到 `Add` 才冲突，不猜加载赢家。
- **选角和装备**：`Rogue` 不在原版枚举和别名中，回落 Pilot。[恢复选旗](../../src/Session/EtgMultiplayerReconnect.cs)对原版身份仅查对应原版路径，找不到即返回空；只有扩展身份才比较预制体枚举，不传 CC 键。#3469 在原生尝试丢弃本次恢复的主动实例时中止，不预判槽位，也不保证回滚先前副作用。换图另判：不同目录仍可能写同一 Casey 集合与帧名，R 同路径配置则可分目录隔离。
- **直接补丁**：以构建 DLL 的 Harmony 配对和原版重载核对。五个 DLL 的程序集版本均为 1.0.0.0，插件 GUID 互异；均要求 MtG，Templar、SKELETON、Arrness 还要求 Alexandria。Templar `PatchAll` 的七处目标中，直接同靶是 `PlayerItem.Use(PlayerController, out float)`。本仓有幽灵、准入等可短路前缀及结算后缀；外部盾后缀只检查活动盾、使用者协同和已有盾图，换渲染与清理组件，不改返回值或结算。即使原方法未跑也不能从后缀或盾图推断使用成功。其余 `PlayerItem.Update`、重靴标志、盾移动及三处存取档补丁不是本仓同一目标，`NoMotionModifier` 在协同时可跳过原方法，不能推定两端位移相同。
- **恢复与共享状态**：Templar 的四参 `MidGameSaveData` 构造后缀按原生存档 GUID、席位另记预制体名；`GetPlayerOnePrefab` 可换返回值，`Dungeon.GeneratePlayerIfNecessary` 前后可改合作预制体或重建本地二号玩家，受合作存档和记录条件限制。不是网络角色凭据。`TemplarArmor` 拾取向 Alexandria 玩家缓存写接触免伤，`Drop` 撤销，`OnDestroy` 只清弩修改、弓弹量并调基类。头盔有本地受伤、清房及蓄力状态；念珠的弹丸/光束、肩甲的受击回调另有销毁退订，不能照搬“永不退订”结论。Arrness 的披风按 `IsOverPitAtAll` 写飞行和空中翻滚，离坑才撤对应键，`DisableEffect` 仅记日志；`CurrentGoop` 直接取字段，外部读 `CanBeElectrified` 无空值判断，未见该分支铺设或通电。不猜测外部键所有权或模拟掉落。
- **空响**：Templar 念珠 `Update` 随协同修改持有实例的 `BlankStunTime`（2/4 秒），原版按每件的伤害半径和时长对目标施加眩晕。远客[能力描述](../../src/Gameplay/ItemsAndOther/Items/EtgMultiplayerEffectProfiles.cs)由 ID 查本地预制体；[主机执行](../../src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBlanks.cs)不单独应用 `spec.stunTime`。用全局最大值无法还原逐件范围与动态值，不借用主机身份，不恢复 #3426 已排除的空玩家回调。
- **本地对战**：CoopVs 在 `StaticCam.Start` 尝试 RuntimeDetour 包装 `PlayerController.EnteredNewRoom`。先调下一层（原版只记进房时刻），再跟踪房间和清场解锁；本仓没有此同靶，不能靠换序隔离相机。`vs start` 的 `Startp2` 要求本地 `SecondaryPlayer`，原版单人 getter 返回空，远端席位不等于本地二号。有二号时可挂主玩家 `OnEnteredCombat`，从其当前房随机选敌，非 Boss 才加操控组件，另改二号弹量、受击和镜头；不是联机主机派发的控制权。不代管外部状态。
- **未开对战也有影响**：`StaticCam.Update` 在检查 `isActive` 前调用 `HandleBossFreeze`。主玩家在 Boss 房且 `HasActiveEnemies(RoomClear)` 为假时，逐个清 `AllPlayers` 的 `bossKillCam`。原版 `BossKillCam` 自行设锁及收尾；[客机房态前缀](../../src/Session/EtgMultiplayerModSessionFloorBridge.cs)缺记录或敌数为零都返回假，主机走原版。外部可提前清此锁，但不会直接清普通或高级枪龙死亡协程的 `DraGunDeathController`，也不清[联机死亡视图](../../src/Gameplay/Combat/EtgMultiplayerBossDeathView.cs)的 `etgm-boss-death-view`。未证真实帧序或输入泄漏，不全局阻止解锁或伪造房间有敌人。
- **投票**：MtgTwitchAPI `GMStart` 注册命令并给 GameManager 挂组件，不自动连接。`Initilize` 按频道连接，`MainPollController` 依据本地大厅、主玩家、暂停和非缩放时间处理队列，`ResolvePoll` 调用提交者委托，未见直接接管拾取、房间或弹幕。外接发奖仍需生产者保证受益人、主机唯一执行及重连去重。

### #3474 旧装备改写恢复后的枪械弹列 · C/E3 → 局部 E4

SKELETONZ 仅 Testman 初装列 `skeletonz:Gungear_slime`，CC 转小写后按 ID 查找；配置不证明注册或持有。实际拾取时 `CloneItem.Pickup` 给 `PlayerStats.AdditionalVolleyModifiers` 挂实例方法，把半自动模块改成自动；两次调用基类不等于注册两次。原版 `RemovePassiveItemAt` 移出并请求 `Destroy`，到 `PassiveItem.OnDestroy → DisableEffect` 才退订。[背包恢复](../../src/Session/EtgMultiplayerRecoveryState.cs)在 `AddGunToInventory` 内和最终重算时都可能经 `RecalculateStatsInternal → RebuildGunVolleys → ModVolley` 写入新枪。若旧件销毁晚到，即使随后退订也不会反转已写的弹列。#3468 的逐弹事件不覆盖这条路径。

新件准备完成、旧表仍在时，复用 #3464 的引用判据，经事件只退本人旧主被动的直接实例回调。[装备回归](../../etg-test-lab/offline/Session/test_recovery_mod_equipment.ps1)用生产替换、挂枪和重算调用配自编事件替身，旧版卸下后仍为自动、调用 `observer,old`，修后保持半自动、仅 `observer`；保留装备连续恢复则各次仅 `observer,new`。覆盖观察者先后注册、提前或延后退订、重复监听、准备失败、异主、离列、闭包及绑定静态方法。仅验证事件顺序，不等于实际插件加载、Unity 销毁时点或联机开火。集成结果见 [#3418](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3418)。

## 第九批新样本（30 包）

2026-12-24 至 25，#3418。从 `400c251d0` 起审，接入 `eb1605a4d` 发行文档后再集成到 `d5611329e`，保留上游开箱动作及恢复调整。[Thunderstore 社区目录](https://thunderstore.io/c/enter-the-gungeon/api/v1/package/) 476 项，按不分大小写的 `owner-name` 排除矩阵 219 包全版本、弃用及当前版非活动项；延续排除两个管理器、框架、RoomArchitectTool 和 Gun Animation Editor。按全版本下载合计降序、同分按标识排序。官方下载前 30 包全部可达，未跳包。ZIP 根清单名称、版本、依赖集合与目录相符，历史交集 0，也无同名不同作者的根包。下载量是本次快照，不是兼容率。

**219/152 + 30/7 = 249/159**。11 包 CC 配置（12 份）、10 包换肤、1 包直接换图、1 包房间，另 7 包各直接带一个 Cecil 可读托管 DLL，无内嵌工程压缩包。表内版本为根包版本，7 个 `BepInPlugin` 版本均与之相符，程序集版本另计。B = BepInExPack_EtG 5.4.2101；无只指根清单未声明。A 仅排除指明的风险。

|包与版本|下载|根依赖|分类、交点与边界|
|---|---:|---|---|
|SimplyFentons_Team-RandomisedFamiliarShaders 1.0.6|2162|M1.5.7、B、G1.0.3|P2 C/E3：轨道初始化后改材质，随从随机色、附加层和切层重抽不随代理姿态传输。|
|LPM-Items_And_Cool_Stuff 1.0.0|2154|M1.5.3、B、A0.4.9|P3 A/E2：11 件被动用原型属性，拾取转基类再记日志，未见额外逐弹、齐射或私有计数监听。|
|KLEIROF-Stronger_Hit_Feedback 1.1.2|2147|M1.9.1|P1 C/E3：不只声光。死亡击退分支力度翻倍，瞬时单目标客机走不同路径；闪光时长也不同。|
|Dallan-Convict_Reskin_Bikini_Convict 1.1.1|2127|M1.5.3、R1.0.0|P3 C/E2：Convict 组 Bikini，散帧和大厅服装图，勿与旧同组换肤混作一项。|
|Dallan-Marine_Reskin_Multicolor_Marine 1.1.0|2125|M1.5.3、R1.0.0|P2 C/E2：Marine 十五色，还改头盔特效、小地图及大厅。|
|Jorindi-JacketMod 1.1.0|2123|B、M1.6.1|P1 C/E3：未声明 CC。Convict 的 jacket 配 Casey、Winchester，与第七批 Jacket_CC 同键。|
|gabpek-The_Brawler_Custom_Character 1.0.3|2100|CC2.2.2、M1.6.2、B、N1.0.2|P2 C/E2：Marine 的 gabpek，拳套标无限、Live Ammo、重靴；另带移除基底效果的配置。|
|Dallan-Pilot_Reskin_Prismatic_Pilot 1.1.0|2080|M1.5.3、R1.0.0|P3 C/E2：Pilot 十五色，SpaceRogue 整图及大厅；不是备用装。|
|ApacheThunder-GungeonSeedMod 1.4.0|2078|M1.1.2|P1 C/E3：命令可改原生局种和随机流；即使只用 `checkseed` 也可能重置。|
|Crippled_chaos-Sans_the_skeleton 1.5.0|2064|M1.9.2、CC2.2.7|P2 C/E2：Convict 的 Sans，血 1、传送原型、坑王护符及血围巾。短名非 Skeleton，不是第八批重名。|
|Dallan-Hunter_Alt_Reskin_Bright_Beastmaster 1.1.0|2053|M1.9.2、R1.2.2|P3 C/E2：Hunter Alt 十五色，Guide_Swap 及大厅。|
|Custom-RalseiCustomCharacterMod 1.1.0|2051|B|P1 C/E3：两层 Ralsei-ENG 都写 Ralsei，Guide、无限 Teapot；与第七批两份同键。未声明 CC。|
|Dallan-Hunter_Reskin_Hunter_Hues 1.1.0|2025|M1.5.3、R1.0.0|P3 C/E2：Hunter 十五色，Guide 及大厅，与 Hunter Alt 分组。|
|ResourcefulRat-The_Resourceful_Rat 1.1.0|2018|M1.5.3、CC2.2.1|P1 C/E3：Rat 同键同为 Convict，却是左轮、短管、照片及燃烧瓶，不是第六批无限鼠枪和额外主动槽。|
|Dallan-Marine_Alt_Reskin_Kaleidoscopic_Knight 1.1.0|1997|M1.9.2、R1.2.2|P3 C/E2：Marine Alt 十五色，Marine_Swap 和大厅，勿用主装色替代。|
|SpecialAPI-ConfigurableRatChests 1.0.4|1971|G1.2.0、M1.9.3|P1 C/E3：房间启动后改权重和池，可清指定掉落。个人重复件重掷不承诺遵从强制枪/物品档。|
|Dallan-Cultist_Reskin_Colorful_Cultist 1.1.0|1946|M1.9.2、R1.2.2|P3 C/E2：Cultist 十五色，含合作角色小地图图标；不分配网络席位。|
|Viwi_mods-Lammi 1.1.0|1944|B、M1.6.2|P2 C/E2：未声明 CC。显示 Lamb，短名 Lammi；Convict 配枪魂、银弹、哀悼之匣、Casey。不同于 The_Lamb。|
|Golden-AimbotCCReskin 1.0.0|1932|CC2.2.1|P1 C/E3：实际再注册 Aimbot，Robot、无限狙击枪、探测器和激光瞄具，与第六批 AimbotCC 同键。|
|GungeonOnline-GungeonOnlineCoOp 1.2.8|1928|B|P0 C/E3：另一套会话、菜单、输入、切层、死亡和复活控制。#3475 仅启动提示达 E4，必须停用。|
|KingOlly-Cormorants_Brother_SCHOOLPROJECT 1.0.2|1926|CC2.2.1|P2 C/E2：Convict 的 cormorant_b，配置无限 Blasphemy、Excaliber 和四件枪骑士装备；不是 Cormorant 同键。|
|SpecialAPI-Clip_Overflow 1.0.1|1893|M1.9.3|P2 C/E3：单发弹匣改走属性倍率计算，非固定加一；持有者属性与补丁不一致会影响容量。|
|Dallan-Pilot_Alt_Reskin_Radiant_Rogue 1.1.0|1886|M1.9.2、R1.2.2|P3 C/E2：Pilot Alt 十五色，SpaceRogue_Swap 及大厅。|
|DevilToast-megamantest 1.0.0|1884|无|P1 C/E3：未声明 CC。Megaman 为 Robot、无限 Megahand，旧移植包同键却为 Marine、五件初装。|
|Dallan-Baby_Good_Shelleton_Reskin_Baby_Good_Kernel 1.1.5|1825|M1.2.2|P2 C/E2：直接换图，图鉴、物品与轨道体帧；和第六批物品包重合 25 个集合/帧目标。|
|Dallan-Gunslinger_Reskin_Gaudy_Gunslinger 1.0.1|1809|M1.9.2、R1.2.2|P3 C/E2：Gunslinger 十五色，仅整图，未写高级模式。|
|Piechu-The_Supporter 1.0.0|1808|CC2.2.2、M1.6.0、B|P2 C/E2：Hunter 的 Supporter 配无限琴、Teapot、友谊饼干、狼和狗；两只随从不等于两份网络复活资格。|
|Gustaavin-Reinplemented_Bunker_Room 1.2.0|1773|M1.5.8、Custom Rooms 1.0.1|P1 C/E2：仅 `.newroom`；指定 Hollow 的楼层 Boss 房，入池和天然可达性未证。|
|Dallan-Dallans_Carrot_Sword_Reskin_Pack 9.0.0|1739|M1.9.2、R1.2.3、No Blasphemy Beam Shader 1.0.0|P2 C/E2：Blasphemy Alt 214 项，含弹体和特效；不同组也能覆盖同一帧。|
|EpimetheusEntertainment-Finn 1.0.0|1737|M1.6.2、CC2.2.2|P2 C/E2：Convict 的 SWFinn，初装含 Casey、喷气背包和 R2G2；清单未列说明所称 Finn Dependency。|

### 第九批交叉定位

- **角色**：CC 2.2.8 递归读配置，`BuildCharacter` 按 `name short` 建 `Player<短名>` 并以小写键 `Add`，重复注册会失败而非后者覆盖。12 份配置只有 11 个键；jacket、Ralsei、Rat、Aimbot、Megaman 在六、七批已有同键。分目录不能隔离注册。`BuildIdentityPacket` 和 `CaptureRecoveryInventory` 用角色枚举，不是 CC 短名；`CheckInfiniteGuns` 本地改枪，恢复的弹量和弹匣不等于逐枪无限标志。Aimbot 的拳赛散帧平铺在 Punchout，不在 CC 取动作的 `punchout/sprites`。
- **换图**：335 份换肤描述中，八个十五色包存在同名相对路径，不等于 R 1.2.4 `LoadReskins` 的同组同选项。Carrot Sword 与第六批 Blasphemy 属不同组，仍有 24 个相同集合/帧目标。`ApplyResprites` 会改贴图、UV，进阶模式还改顶点。备用装位不携带各端图库或当前色。未把图像差异当成弹幕判定差异。
- **随从与背包**：RandomisedFamiliarShaders 经 MtG 的 `AIActor.OnPreStart` 看非普通敌人，不能等同于验证 `CompanionOwner`；RuntimeDetour 包装 `GameStatsManager.BeginNewSession` 及两种轨道体 `Initialize`，后两者先放行原生归属及入列，再按独立开关改图。按 EnemyId 或 spriteId 缓存的本地随机结果及额外材质未随[代理](../../src/Gameplay/Combat/EtgMultiplayerCompanions.cs)传输。iacs 的 11 个 `DisableEffect` 仅记日志，不据此保证基类通知；The Magnum Star 为 EXCLUDED。Robot 以原生已拾取位区分生命转币和恢复，未见本包需要再发一次奖励或订退监听。
- **受击与弹幕**：Stronger Hit Feedback 和[幽灵拒伤](../../src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostDamage.cs)同改 `HealthHaver.ApplyDamageDirectional`，前者找 `Play_ENM_death`，后者在更早的 `NextDamageIgnoresArmor` 写后可返回，不互删锚点（A），也不能由未发声断定补丁失效。#3472 同靶 `RemoteHitDamagePostfix` 对匹配的目标取个人伤害参数，外部音效未改此参数。`FlashOnHit` 改的是迭代器 `MoveNext`，本仓前缀在工厂。外部把 0.04 秒乘九、0.2 秒等待改零；[敌人重放](../../src/Gameplay/Combat/EtgMultiplayerEnemyStatus.cs)按 0.04 秒，另加的受击、死亡音效不保证转发。
- **瞬时击退**：原版 `InstantDamageOneEnemyProjectile.ProcessEnemy` 有主人时先伤害，后传 `killedTarget=true`，不等于真的击杀。未受玩家伤害延后开关拦截且有击退组件时，`Projectile.HandleKnockback` 首个乘法是力度乘死亡系数，外部在其后再乘二。客机[瞬时单体](../../src/Gameplay/ItemsAndOther/Items/EtgMultiplayerInstantSingle.cs)在伤害请求中已写力度，随后跳过副本物理；主机即时或延期消费 `0x3C` 时直接施力，不再经过该修饰点。不能凭原生结果事后改已发请求，也不能在副本上补打一次或全局翻倍。
- **单发弹匣**：Clip Overflow 的 `HarmonyILManipulator` 在 `ProjectileModule.GetModNumberOfShotsInClip` 首个 `bne.un` 前改比较值，原值为 1 时绕开早退；无玩家仍返原值。与本仓无同靶（A）。玩家分支按属性 16 和 29 相乘取整；[属性消息](../../src/Networking/EtgMultiplayerStatsWire.cs)有 16，没有 29。Inscripted Magazine 的 +0.4 单独作用于单发、另一倍率为 1 时仍为 1。[恢复](../../src/Session/EtgMultiplayerRecoveryState.cs)在重算后再按当地 `ClipCapacity` 限制剩余量，不同步补丁或给影子借用主机属性。
- **鼠箱**：`ResourcefulRatRewardRoomController.Start` 洗牌并逐箱写单个指定 ID；外部后缀按权重更新掉落表，关 `Use rat items?` 才清指定列表。`Always guns` 写枪表后仍进第二个判断的随机分支，不能当成强制枪。这里与本仓 `Chest.Interact` 转写不同靶（A）；保留指定件时，[个人重掷](../../src/World/EtgMultiplayerWorldLoot.cs)按受益人持有情况显式选枪或物品表，无法从被写过的表引用反推外部意图。扩充[鼠箱负控](../../etg-test-lab/offline/Gameplay/test_plan_2362_rat_chest_per_beneficiary.ps1)：空指定表却随机出 667，主机和 2P 已有，两个开箱入口均不换池、不退原件、不按固定件重掷。自编替身不验证真实掉落概率。
- **种子与房态**：GungeonSeedMod 不直接改 Harmony 目标。`checkseed` 的查询分支调用 `GetDungeonSeed`，运行种子优先，其次地牢种子；非零经 `InitializeForRunWithSeed` 重设 Unity 与 BraveRandom，之后才判同值是否跳过重建清单。双零也取一次生成随机数。[本仓](../../src/Session/EtgMultiplayerModSessionFloorBridge.cs)由主机取局种、按代次和步长 7919 派生，不协调外部控制台命令。Bunker 配置 44×43、`BOSS/FLOOR_BOSS`、`CATACOMBGEON`、两出口。按 Custom Rooms 1.0.4 和 Alexandria 0.6.0 复核：若 `specialRoomPool` 保留空串，`DungeonHandler.Register` 判非 null 后先走指定池；即使为空引用，通用 Boss 分支两次比较 8，非目标值 32。不能从原生 Boss 存在推出该房自然生成，[布局定位](../../src/World/EtgMultiplayerDungeonLayout.cs)也不能补注册。

### #3475 另一联机引擎未告警 · C/E3 → 仅诊断 E4

GungeonOnlineCoOp 1.2.8 的 `Awake` 安装补丁，菜单默认 F8 与本仓掉落面板抢键，不要求已连接。自身会话激活后，`RunSync.LoadNextLevelPrefix` 可阻止未获许可的客机切层；`PlayerController.Die`、`Chest.GiveCoopPartnerBack` 也与本仓前缀同靶。先短路的一方能阻断原体，调序不能统一双方席位、重播种和复活事务。入场后四秒内还能拒绝远客触发；`FrameDelayedTriggerSequence` 抛异常且该会话激活时，外部终结器可清原生 `BossIntro` 锁、暂停与镜头，非直接清 `etgm-boss-intro`。不把有条件的异常清理算成每次入场都发生。

第五批 `gungeononline.multiplayer` 与本包 `gungeononline` 是两个公开插件标识，不按文件名、GUID 前缀或版本猜测。[启动诊断](../../src/Runtime/EtgMultiplayerThirdPartyCompatibility.cs)沿用 #3465，下一帧一次读表，逐个已加载实例告警，不轮询、不卸载、不改配置。[离线回归](../../etg-test-lab/offline/Gameplay/test_ggv_goop_warning.ps1)在旧版分别复现早载、晚载均 0/1，与旧引擎及 GGV 两种交错顺序均 1/2；修后为 1/1、2/2。覆盖近似键、空实例、撤销加载、错误字段及配置不变。仅验证自编注册表和生产协程，非真实双引擎同装，下一帧后热加载不在范围。集成结果见 [#3418](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3418)。

## 第十批新样本（全量长尾）

2026-12-24 UTC，#3418，起点 `fd28762a9`。[社区目录](https://thunderstore.io/c/enter-the-gungeon/api/v1/package/) 实取 **476 = 93 弃用 + 249 历史 + 5 工具/框架 + 1 自包 + 128 新核**。按不分大小写的 `owner-name` 排除历史全版本；旧矩阵 249 行均能对上归档。全版本下载合计从 1,711 至 52，不再按名次截断。128 份当前版全部从目录所列官网下载，ZIP 根清单名称、版本、依赖集合均相符；历史交集 0。未见当前版非活动、已知旧标识下架或下载失败；不推断目录已移除且从未收录的包。

|分账|实物与计数|
|---|---|
|不算第三方单包|沿用 r2modman、GaleModManager、BepInExPack_EtG、RoomArchitectTool、Gun_Animation_Editor 五项排除；`ouya_1-EtgMultiplayerMod` 是自身，不能拿目录版本替代本仓候选。|
|纯合集 1|`Abnormality-Abnormal_Gungeon_Pack 1.0.0`（1514）仅清单、图标与说明，39 项依赖，未递归计包。|
|无载荷 2|`UltimateDespair-Ultra_Hat_Mod 1.0.0`（749，M1.5.3 B A0.1.3）无帽子实现；`Trickster511-Trick_The_Gungeon_Mod 0.0.0`（518，B M1.9.2 A0.4.24 CC2.2.8）仅预告。均核到 ZIP，不能按说明虚报功能。相反，标有 Modpacks 的 ZoomCamera 实带插件。|
|有载荷 125|**80 个非托管包**（58 角色、14 换肤、7 直接换图、1 房间）＋ **45 个托管包**（其中 5 个兼带角色）。增量 **125/55**；九批 **249/159** → 十批 **374/214**。另列空壳后 127 个非合集新标识全部有去向。|

表中均为 `owner-name 版本`，可按 `https://thunderstore.io/c/enter-the-gungeon/p/owner/name/` 定位。下载为快照。根依赖沿用上文缩写，B = BepInExPack_EtG 5.4.2101，B* = BepInExPack 5.4.2100（本社区目录未列此项），N = No Base Specific CC Breach Effects 1.0.2，O = Once More Into The Breach 1.29.0，S = No Blasphemy Beam Shader 1.0.0，Q = QualityColors 1.0.3，CR = Custom Rooms 1.0.1，— = 未声明。**根依赖不是实际绑定版本**。以下“非托管/托管”只分内容，不是结论 A/C。

### 非托管 · 58 个角色包

表末为短名（空格转下划线）/配置原文基底。全组 A/E2 只排除包本身直接安装方法补丁；P2 C/E2 为选角、初装和续局限制，碰到下列同键或缺项条件为 P1 C/E3。不能把未声明 CC 等同于机器上没有 CC。

|角色包与版本|下载|根依赖|短名/基底|
|---|---:|---|---|
|Teamcoolguy-Lochlan 1.4.3|1696|B M1.6.1 CC2.2.2|Loch/Hunter|
|Sinister-WhackCC_WIP 1.0.3|1660|M1.8.7 B CC2.2.8 A0.4.19 N|whack/Robot|
|Josapr_and_Friends-TheRoaringKnight 0.0.1|1652|B M1.9.2 CC2.2.8|Knight/Pilot|
|fadeshock-Blue_Caped_Bullet_Kin 1.0.0|1596|CC2.2.2 M1.6.2|BlueCapeKin/bullet|
|Novicegamedev-Playable_Mario 1.1.6|1596|M1.5.3 CC2.2.1|Mario/Pilot|
|Kenidur1561-Full_Metal_Bot 1.1.1|1576|CC2.2.2 M1.6.2 B|FMBot/Robot|
|Creeper-Creeper_Gungeoneer 1.2.1|1523|CC2.2.1|GreenThing/Robot|
|Osaka_vevo-Osaka 1.0.0|1515|CC2.2.2 M1.6.0 B|Osaka/Pilot|
|CharacterPeater-Peater 1.0.0|1505|M1.6.2 CC2.2.2|Peater/Cultist|
|HunterBase-The_Payday_Gang 1.0.0|1424|M1.8.7 B CC2.2.8 N|Payday/Convict|
|PixelFez-Gomez_From_FEZ 1.0.9|1423|M1.6.2 B CC2.2.2|Gomez/Rogue|
|TheDivineSauron-The_Slugger 0.0.0|1375|CC2.2.1|Slugger/Robot|
|Wazzock-The_Ninja 1.1.0|1342|M1.8.7 B CC2.2.8 N|plateface/Convict|
|CustomCharacters-FMFCustomCharacter 1.5.0|1303|B|FMF/Rogue|
|thing-PlayerCustomCharacter 1.1.2|1283|O CC2.2.1|Player/Robot|
|Emprotecs-Quote 0.0.1|1257|B M1.6.1 CC2.2.2|Quote/Pilot|
|CustomCharacters-ThePilgrimCustomCharacter 1.0.0|1224|B|Pilgrim/Hunter|
|Bellboy_4dice-Lochlan 1.4.3|1116|B M1.6.1 CC2.2.2|Loch/Hunter|
|BlueNinja2233-Shredder 1.0.0|1107|CC2.2.1|Shredder/Guide|
|LetUsCook-The_Chef 1.0.3|1085|CC2.2.4|Chef/Rogue|
|CustomCharacters-TheSupporterCustomCharacter 1.2.1|1036|B|Supporter/Hunter|
|FeathIna-Cormorant 1.0.0|1026|B|Ranter/SpaceRogue|
|CustomCharacters-ChallengerDominielCustomCharacter 1.0.0|1007|B|CDom/Guide|
|Bacu-BacuCustomCharacter 1.0.0|1000|B|Bacu/Rogue|
|Blaziax_dev-silly 1.1.0|996|B M1.6.1 CC2.2.2|Sniper/Pilot|
|CustomCharacters-AmakoCustomCharacter 1.0.0|979|B|Amako/Hunter|
|CustomCharacters-SwansonCustomCharacter 0.0.1|948|B|Swanson/Rogue|
|TheObeseKidz-ObeseKid 1.1.0|946|—|Kid/Convict|
|paintypaws-Jamie_Mod 1.1.0|897|B CC2.2.2 M1.6.2|Jamie/Convict|
|CodeTeamName-sammer 1.2.1|832|M1.2.2|sammer/Hunter|
|babaint-Babaint_character 1.1.3|830|M1.9.2 B CC2.2.8|babaint/Rogue|
|Zazeco-Another_Playable_Sonic 1.1.1|828|M1.5.3 CC2.2.1|Sonic/Pilot|
|Zazeco-Mouse 1.4.0|782|M1.8.7 B CC2.2.8 A0.5.1|little_mouse/convict|
|LunaSol-Luna 0.0.2|759|CC2.2.1|Luna/Guide|
|Prancer-Assist_Bot_Custom_Character 1.0.0|730|M1.5.3 CC2.2.1|Assist/Robot|
|MgSail-Neurosama 1.0.0|727|M1.8.7 B CC2.2.8 N|Neuro/Convict|
|FeathIna-Dollarstore_V1 1.0.0|715|B|V1Real/Robot|
|SirTemmington-The_Resourceful_Rat_Reratted 1.1.0|711|M1.5.3 CC2.2.1|Rat/Convict|
|EPRB-epoxyCharacter 1.0.2|683|B|Epoxy/Convict|
|FireworksHeart-The_littlefirework_cc 0.1.1|663|M1.6.2 CC2.2.1|firework/Hunter|
|Glottal-Dolly_The_Opper 1.0.1|660|M1.8.7 B CC2.2.8 N|Dolly/Hunter|
|QuirkHopper-Calamari_Jane_port 1.0.0|650|CC2.2.4|Calamari_Jane/gunslinger|
|ValentinesTeam-MYNTOS 1.0.0|635|B|Prototype/Robot|
|specterjo-The_hitman_gloveless 1.0.0|627|M1.5.0 B CC2.2.1|Hitman/Pilot|
|CodeTeamName-gunjammodreal 1.2.1|582|M1.2.2|sammer/Hunter|
|Creeper-Multiplayer_Robot 1.0.0|573|CC2.2.1|Bot/Robot|
|Schoolgaming-Webber 1.0.0|568|CC2.2.4|Webber/Rogue|
|Arborpers-The_Arbop_Mod 1.0.0|553|B M1.7.2 CC2.2.2|Arbop/Convict|
|Lula-Shorty 0.5.1|553|CC2.2.1 M1.6.0|shorty/Convict|
|moonlightcomics-Jacket_CC 1.0.2|492|CC2.2.4|Calvin/Rogue、Calvin/Rogue|
|rheson-Rheson_custom_cormorant 0.5.0|464|CC2.2.1|Knight/robot|
|Novicegamedev-Another_Playable_Sonic 1.1.1|441|M1.5.3 CC2.2.1|Mario/Pilot|
|ElementalStars-EstelarGalaxus 1.0.0|409|M1.6.2 CC2.2.1|EstélarG/Pilot|
|paintypaws-JamieMod 1.1.0|399|M1.6.2|Jamie/Convict|
|Aurora-Character_Testing 1.0.0|361|M1.5.3 CC2.2.1|Rat/Convict|
|Tiru_Tavern-BunTiru 1.0.1|350|CC2.2.1|BunTiru/Convict|
|Schoolgaming-MyModForSchool 1.0.0|324|M1.9.1 CC2.2.8|Webber/Rogue|
|ElementalStars-Estelar_Galaxus 1.0.0|255|M1.6.2 CC2.2.1|EstélarG/Pilot|

**角色交叉定位。** 58 包 59 份，加托管包 Receiver、Triple Pack、Judge、Batter、Steve And Villager 的 8 份，共 **63 包、67 配置、57 个短名键**；16 包根依赖未列 CC（含 Judge）。CC 2.2.8 `LoadCharacterData` 递归找 `characterdata.txt`；`ParseCharacterData` 把空格换成 `_`，`BuildCharacter` 用 `Player` 加短名后小写 `Add`，只有都到达注册才撞键。32 个包有同一相对路径 `plugins/characterdata.txt`；装在不同目录能防文件互盖，不能消除注册重名。

- **批内 10 组**：Loch、Knight、Mario、Assist、Jamie、sammer、Webber、Calvin、EstélarG、Rat。Calvin 两份就在同一 ZIP 的根和 plugins；Assist 分别五甲配自定义机枪、六甲配 MAC-10；Knight 甚至是 Pilot 和 Robot。**跨批 6 组**：Knight 与 Pilgrim 对 CustomCharacterPortPack，Rat 对 EpimetheusEntertainmentsRat、The_Resourceful_Rat，Sonic 对 Sonic_the_Hedgehog、Playable_Sonic，Hitman 对 The_Hitman_gloved，Supporter 对 The_Supporter。两组重叠，合计 14 组。仅按包名忽略作者还会碰 The_Ninja、Jacket_CC、Lochlan、Another_Playable_Sonic；后者 Novicegamedev 实写 Mario，Zazeco 才写 Sonic。
- **载入并不等于恢复**：`GetCharacterFromString` 对原版枚举去掉 `coop` 并另认 Marine/Hunter/Paradox；12 份 Rogue 和一份 SpaceRogue 在该枚举下走失败返回 0（Pilot）。`GetLoadout` 查首词 ID，缺项打印后跳过；第二词包含 `infinite` 才标无限，`M1 infinte` 不命中，`trank_gun (infinite)` 可命中。Chef 只依赖 CC，但 `kp:cheddar_broccoli_berreta` 由 Let Us Cook 的 `BrocChed.Add` 注册；Zazeco 也未声明 `tailsmod:two_tailed_fox` 的提供者。FMBot 写甲 -3，`CustomizeCharacter` 转整后交给原生 `set_Armor`，不把配置值当实测存活值。`CheckInfiniteGuns` 本地改枪；[恢复](../../src/Session/EtgMultiplayerRecoveryState.cs)记录角色枚举、备用装、装备和弹量，不传 CC 键或逐枪无限标记。

### 非托管 · 22 个换肤、换图与房间包

R 行为 `*-resprite.spapi` 的组和描述数，PNG 行为直接图片数。图包 P3 A/E2 仅排除自行改写战斗方法；同键、覆盖条件另列 C。8 份 `*-ccremove.spapi` 属前述 7 个带 N 的角色包，不计入换肤。

|包与版本|下载|根依赖|内容|
|---|---:|---|---|
|Dallan-Convict_Reskin_Chroma_Convict 1.1.0|1683|M1.5.3 R1.0.0|Convict 15|
|Nevernamed-Greg_The_Weird_Egg 1.0.0|1657|M1.5.3|蛋与图鉴 21 PNG|
|Dallan-Convict_Alt_Reskin_Jazzy_Jailbird 1.1.0|1618|M1.9.2 R1.2.2|Convict Alt 15，Black 同键|
|Dallan-Cultist_Alt_Reskin_Auroral_Apple 1.1.0|1567|M1.9.2 R1.2.2|Cultist Alt 15|
|Dallan-Bullet_Reskin_Brilliant_Bullet 1.0.1|1520|M1.5.3 R1.0.0|Bullet 15|
|Dallan-Bullet_Reskin_Snazzy_Shells 1.0.1|1016|M1.9.2 R1.2.2|Bullet 21|
|Dallan-Dallans_Casing_Reskin_Pack 1.1.0|999|M1.9.2 R1.2.3|Casing Reskin 28|
|Dallan-Weapon_Reskin_Shiny_Starters 1.0.1|897|M1.9.2 R1.2.3 S|Default Guns 2|
|Dallan-Bullet_Reskin_Warmer_Brilliant_Bullet 1.0.0|722|M1.9.2 R1.2.2|Bullet 15，Extended 系列|
|Dallan-Blue_High_Priest 1.0.0|713|M1.5.7 B|祭司 163 PNG|
|Law-Hunter_Black_and_Red_Alt_Reskin 1.0.1|695|M1.5.3 R1.0.0|Hunter Alt 1，Black Red 同键|
|Dallan-Hunter_Reskin_RGB_Hunter 1.0.2|656|M1.5.3 R1.0.0|Hunter 1|
|Dallan-Hollowpoint_Reskin_Spectre 1.0.0|648|M1.5.7 B|Ghost 75 PNG|
|Dallan-Hunter_Alt_Reskin_RGB_Beastmaster 1.0.1|628|M1.5.3 R1.0.0|Hunter Alt 1|
|Dallan-Gameboy_Reskin_Pack 1.0.2|554|M1.5.3 R1.0.0|15 组 75|
|Dallan-Killithid_Reskin_Mindflayer 1.0.0|499|M1.9.2 B|夺心魔等 194 PNG|
|Dallan-Photo_Effect_Reskin_Pack 1.0.0|490|M1.5.3 R1.0.0|15 组 180|
|Dallan-Green_Agunim 1.0.0|463|M1.5.7 B|Agunim 160 PNG|
|Dallan-Beholster_Reskin_Toothless_Terror 1.0.0|457|M1.9.2 B|整表 1 PNG|
|Just_ME_FOREVER-Schrodingers_box 2.0.0|391|M1.5.8 CR|8 份 newroom，P1 C/E2|
|Dallan-Virtual_Boy_Reskin_Pack 1.0.1|355|M1.5.3 R1.0.0|15 组 15|
|RRedmond-RRedmonds_Mod 1.0.0|202|M1.5.3|bub_gun 与图鉴 18 PNG|

- **P2 C/E3**：14 包 399 份描述。R 1.2.4 `LoadReskins` 先读可用替换，再向组内字典 `Add`。若均读入，`Convict Alt / Black`、`Hunter Alt / Black Red` 分别与第八批 Law-Black_and_Red_Reskin_Pack 冲突，后注册者不会覆盖已有项。反例：两套 Brilliant Bullet 的 `plugins/Aqua/Playable_Bullet_Man.png` 会在平铺时互盖，但选项分别为 Aqua、Extended Aqua。Shiny Starters 与旧 Blasphemy 另有共同弹体和特效帧。`ApplyResprites` 与 MtG 1.9.3 `HandleCollectionDefinitionReplacements` 都可改本地显示；图库与备用装位不是一回事。
- **房间**：5 NORMAL、2 REWARD、1 SPECIAL。Arachnid_boogie、Digest_this 的 floors 为空；Storage 允许打乱增援位置。Custom Rooms 1.0.4 `Init` 交给 Alexandria 0.6.0 `LoadRoomsFromRoomDirectory`。八份 `specialRoomPool` 均写空串，如解析后仍非 null，`DungeonHandler.Register` 先按指定池收录，并非按所列楼层自然入池。[布局快照](../../src/World/EtgMultiplayerDungeonLayout.cs)不替各端注册房间，不把 Chest_haven 的名称当作个人奖励已同步。

### 托管 · 45 包、55 个 DLL 条目

按实发 DLL 读程序集名、版本、`BepInPlugin`、Harmony 特性及 IL 中的 `Patch`、反射与 RuntimeDetour 注册。对照原版 `Assembly-CSharp.dll` 签名和本仓 `check_harmony_contracts.ps1 -ShowPairs`，五组各 9 包追方法体；动态候选不按同名算命中，未把前缀返回假当作所有外部回调都停。P0 先停用并行引擎；P1 影响归属、奖励、存档或输入，P2 条件行为，P3 指定路径排除。仅四处本仓修复另计 E4。

|托管包与版本|下载|根依赖|实查交点与边界|
|---|---:|---|---|
|Nevernamed-Breach_Extended 1.0.0|1711|M1.9.1 A0.5.14|P2 A/E2：大厅东翼 `AnnexWarper` 锁输入、传送、解锁，只按原生双人拉搭档。FOYER 不归联机布局接管，非全员切层。|
|masterchief00099-Receiver_Expansion 1.0.1|1674|M1.8.7 B CC2.2.8 N|P1 C/E3：Receiver/Rogue。TapePlayer 用私有 `tapeCount` 推进发带，未覆写存档，重挂可回首盘；根未列插件所需 Alexandria。|
|Prancer-Prancer_Triple_Pack 1.1.0|1554|M1.5.3 CC2.2.1 A0.2.11|P3 A/E2：HMG、NMG 克隆模块改弹，未另订逐弹/齐射。Assist/Robot、Dallas/Convict、Tempted_Marine/Marine；Assist 重名。|
|KLEIROF-Custom_Cursor 1.0.1|1417|M1.9.2 G1.1.10|P2 A/E2、C/E3：`DrawCursor` 的暂停读取与纹理锚不同。外部跳转可绕 P1 手柄原绘制，即使开关关；P2 判断用本地输入。|
|LetUsCook-Let_Us_Cook 1.0.3|1376|M1.7.2 B A0.4.0|P3 A/E2：原型增益、换弹音效，未另订弹列。HealingBurger、SpicyPepper 对 user 调正/负 `ApplyHealing`，不等于走伤害链。|
|SpecialAPI-Killed_By_Your_Own_Slow_Reflexes 1.0.1|1355|M1.9.3|P3 A/E2：`DoTheChange` 改非胜利页文案、排版和图，不改 `DeathSummaryPagePostfix` 的装备格归属或死因结算。|
|Salvation-The_Judge_WIP 1.9.2|1308|—|P1 C/E3：Judge/Rogue。`CelestialFedora` 挂 `HealthHaver.Start` 后把 Boss 两限伤设为 −1；正值缩放救不回，静态钩还受旧件销毁时序影响。|
|SpecialAPI-Poorly_Translated_Gungeon 1.0.3|1298|M1.9.3|P2 A/E2、C/E3：`ReplaceFile` 只截特定英文资源；与下列同类包可争同一返回值，不改联机菜单的独立文案选择。|
|Stogie-Batter 1.0.0|1245|M1.5.3 CC2.2.1|P1 C/E3：Batter/Soldier，3 DLL。旧 `ETGModule` 如加载且取得 StripedJersey，拾取关接触伤害，Drop 未见复位；初装不含该件。|
|wgowl-NoMoreRatCostume 1.0.2|1236|B M1.9.2 G1.1.5 A0.4.23|P3 A/E2：`ProcessRatStatus` 先原生后按协同和库名去装扮，不是清鼠变身状态或改鼠箱。|
|An3s-RenameMod 1.4.3|1130|M1.1.3|P3 A/E2：2 DLL。`LoadRenames` 按名查库，再写图鉴等字符串，不重编拾取 ID；JSON 绑定另核。|
|NotABot-FuckYouBowler 1.0.0|1063|M1.5.7|P1 C/E3：`OnEnteredRange` 可先清彩虹开关再毁 NPC；主机锁局前触发会改变规则输入，不是交互后才生效。|
|wgowl-Naseong 1.1.0|1008|B M1.9.2 A0.4.24|P1 C/E3：Bonobother 清房残留见 #3477。睡眠效果非通用转发；Skull Crusher 空匣满足条件时可在下层 Reload 前抹掉附近非 Boss 骷髅。|
|Smrekish-Sliding_Doesnt_Break_Tables 1.0.1|946|M1.9.1|P2 A/E2、C/E3：`Start` 后置滑动伤害为零，不替换翻桌者。零伤仍可调 `ApplyDamage`，见 #3478。|
|ItsYuri-CoopBot 1.0.5|787|M1.9.2 B|P1 A/E2、C/E3：插件 1.1.0，不是网络引擎。Player 分支写原生 2P；解散或续局可清非自建玩家，Enemy 分支不证明续局安全。|
|Rec-GungeonTogether_3Player 0.10.8|759|B M1.9.2|P0 C/E3：进度查询可按共享档降旗，Steam 邀请、旧 P2P、F8 另冲突。`PlayerHealthDiePrefix` 恒放行，排除由此短路死亡。见 #3476。|
|SpecialAPI-Unfinish_the_Gun 1.0.1|756|M1.9.3|P1 A/E2、C/E3：六处 IL 改图鉴完成查询，非本仓克隆锚。`RollRewardPickupId` 与 `RollBossRushPickupId` 仍读真旗。原排除表仅扫默认掉落，不能代替含子表的重抽池。|
|MarsPatrick-Adventurer_Mod 1.0.0|752|M1.9.2 G1.1.10|P2 A/E2：已帮四层且命中指定层时清注入缓存、设概率 1，仍需原版前置与放置；受管层有主机布局，不是必然分叉。|
|prismaforge-Steve_And_Villager 1.0.0|722|M1.8.7 B CC2.2.8 N|P1 C/E3：steve、villager 均 pilot。Looting 击杀残留见 #3477；Totem 主动救援只认原生搭档，非网络席位。|
|RainOnRoof-ETG_Coop_Online 0.3.0|722|B|P0 C/E3：2 DLL。`GuestLoadNext` 可拒切层，按原生副玩家拦拾取；开箱后置不问原体是否执行。见 #3476。|
|SpecialAPI-Poorly_Translated_Gungeon_Deluxe 1.0.1|660|M1.9.3|P2 A/E2、C/E3：独立 bundle，同六条英文路径。两版均补后各写结果；关闭延迟不等于停用。|
|LSQ-ZoomCamera 1.1.0|611|B M1.9.2|P2 C/E3：插件 1.3.1。初始化后 `ZoomBehaviour.Update` 可逐帧覆写镜头倍率，与鼠机甲房客机镜头的基线 ×0.66 争写。|
|Kenshi1453-enter_the_pishock 1.0.3|604|B M1.9.2|P1 A/E2：`OnNewLevelFullyLoaded` 为本地玩家挂受伤队列，未见旧对象解绑。不等于网络席位事件；只核触发条件，未接触外设。|
|Ac1D-Gungeon_Register 2.7.5|596|B Q|P2 A/E2、C/E3：插件 2.7.2。写自身图鉴记录；按正伤入参统计，玩家死亡可提前记本局结束，不代表团队团灭。|
|Terrabyte-ShotgunKinSwapper_by_ApacheThunder_but_red 1.0.0|574|M1.6.2|P2 A/E2、C/E3：大厅换装非换敌；安装效果未证。与 ApacheThunder 版同 GUID，不能当两款独立皮肤加载。|
|konflame-Character_Disabler 1.1.5|481|B G1.1.11|P1 C/E3：`Foyer` 迭代器在设置回调后筛旗标，邪教徒改为普通旗后仍可因路径被禁而隐藏；非直接补旗标 Update。|
|SimplyFentons_Team-Nerfed_Baby_Dragun 1.0.0|477|B M1.7.6|P2 A/E2：`BabyDragunBurst1.Top` 替代迭代体不进原体，原七发不产生；采集器不补发，非改幼龙喂食或重复发射。|
|QnA-Fuck_You_GCC4 1.0.0|430|M1.5.7 A0.2.7|P2 C/E3：替代快启协程，`EnableButtons` 可能在联机面板仍开时重显新游戏与控制键；非直接删联机入口。|
|SpaghettiMonster-AwesomeMod 1.1.0|396|—|P1 C/E3：`logMessageReceived` 见 Exception 时对存活的 `AllPlayers` 暂设一击致命并请求伤害；不等于跨端全队必死。|
|CaptainPretzel-Steamroller 1.0.0|388|M1.9.2|P1 C/E3：`IsSteamBuild` 透传后缀恒假，早装可能跳过 SteamManager 初始化，迟装不销毁既有实例；不能外推为直连失效。|
|OOOOOOOOOO-OOOOOOO 0.0.0|383|B M1.6.2|P2 A/E2、C/E3：`BraveResources.Load` 三参前缀替特定英文表，非全局 Load；同装时争结果。|
|HEARTPULSE-Gungeon_PVPVE 0.6.40|374|B|P0 C/E3：未开战可写后台运行；比赛激活后可清整张输入锁表、短路封房、奖励和死亡。见 #3476。|
|SimplyFentons_Team-Custome_Screenshake 1.0.0|343|B M1.7.7 G1.1.1|P3 A/E2：非零配置尝试写本地震动倍率，不绕影子震屏入口，未证私有字段可写。|
|SpecialAPI-No_More_Dodge_Roll 1.0.1|331|M1.9.3|P2 A/E2：`StartDodgeRoll(Vector2)` 前缀拒原体，主动及强制翻滚均可不进动画；不是联机尘效漏发。|
|CaptainPretzel-Gungeon_Log_Archiver 1.0.0|323|M1.9.2|P3 A/E2：2 DLL。patchers 注册日志监听，不写游戏程序集；`LogOutput_…` 归档不匹配本仓进程日志。|
|JustNikovsTeam-RandomEnemies 1.0.2|322|B M1.9.2|P1 C/E3：插件 1.3.0。`GuidLookupPatch` 在调用栈过滤及随机条件满足时换模板，客机按原 GUID 缓存可能记下另一敌人。|
|ABCDEFGFBE-ABCAD_CEA_FGBFAHB 0.0.0|309|B M1.6.2|P2 A/E2、C/E3：另一内嵌资源，同六路径。切语言可重载，未命中仍放行；不推定哪包最终胜出。|
|GoTeamAlex-Keep_Running 0.1.0|284|B|P1 C/E3：`BeforeGameFocus` 可改焦点字段；即使跳原体，`PreventPausing` 解除时仍可能间接暂停、保存。|
|Ultra_arting-ItemDockFix 1.1.2|216|B|P1 C/E3：鼠按主栏 `FindNearestIndex` 选最近，原版 Update 取首命中；半径 10、中心距 18 时，9.5/8.5 可分歧。见 #3479。|
|JustNikovsTeam-AlwaysOnFire 1.0.1|207|B M1.9.2|P1 C/E3：`Update` 遍历过滤后的玩家，复活清火后可再点燃；非遍历全体网络席。|
|hlopchiks-MoreHPMod 1.0.0|199|B|P2 C/E2：清房改共享掉落权重；商店后置无心时可复用原控制器换货，不能据同实例认同物；未证错购。|
|CrowdControl-CrowdControl_EnterTheGungeon 2.2.0|171|B|P1 A/E2、C/E3：6 DLL。观众效果端非联机引擎；`GiveKey`/`TakeKey` 裸写被共享钥匙挡下仍可返回成功。|
|HD_team-NativeMouseAimAssist 2.3.3|65|—|P1 C/E3：`DetermineAimPointInWorld` 后置只改主角，不查焦点或是否跑过原体，满足锥角条件可再写失焦锁定结果。|
|chanceme52-RandomFix 1.0.0|54|B*|P2 A/E2：目标 `BoplFixedMath.Fix.op_Addition` 不在原版，非本游戏随机数补丁；不代表能加载。|
|KiteFactory-GungeonLegacy 1.0.0|52|B|P2 A/E2、C/E3：正常联机非零局种令 `IsSeeded` 成立，局内奖励停用。仅非种子且满足资格时 `GrantFloor` 赠钥可能回读失败重试，清房后置可能提前记奖。|

**装载交叉。** 十批归档重读，旧 159、新 55 个直接托管 DLL。Let Us Cook 的 `__MACOSX/._LetUsMod.dll` 是 AppleDouble，非 PE。Batter 的 `batteritems.dat` 也是托管映像但非 DLL，另列；其 `.r2z` 包尾有填充，按内层目录读得 2247 项，无 DLL。不要把配置导出当安装包。Batter 带旧 RuntimeDetour/Utils 18.9；RenameMod、MtG 和 CrowdControl 各带 Json 4.5、11、13。两个新 `Mod` 程序集与原三包同名；均未证实际绑定。两版 ShotgunKinSwapper 同 `ApacheThunder.etg.ShotgunKinSwapper`；Log Archiver 则是**同包不同目录**同 `pretzel.etg.logarchiver`，不算两个独立插件。

### 第十批交叉定位与局部离线修复

- **#3476 多引擎提示**：[启动检查](../../src/Runtime/EtgMultiplayerThirdPartyCompatibility.cs)按 BepInEx 注册表精确查五个公开 GUID，显示实际元数据名。`com.llamerrr.gungeontogether` 在取角色前可先读旧 Steam P2P 频道 0；只与显式旧 P2P 争读，非 Sockets/UDP。`etgcoop` 的 Guest 切层前缀只在强制、已放行等路径通过；本仓客机开箱前缀只发请求时，外部后置仍可发开箱事件。`heartpulse.entertherounds` 未开局也能写 `runInBackground`；比赛中 `WatchInputLocks` 满足阶段、存活 Boss 等条件后可整表清 `m_disableInput`，不是只清原生 `BossIntro`。[自编注册表](../../etg-test-lab/offline/Gameplay/test_ggv_goop_warning.ps1)三键早晚各 0/1、两种交错各 2/5，修后 1/1、5/5；覆盖撤销、空实例、近似键、GGV 与非联网 Bot。仅一次诊断，不抢网络、输入或世界控制权。
- **#3477 背包替换**：`Looting.Pickup` 订 `OnKilledEnemyContext`，`Bonobother.Pickup` 订 `OnRoomClearEvent`，都依赖 Drop 退订。原版清旧背包不等于 Drop；`OnDidDamage`、本仓客机确认击杀及 `OnRoomCleared` 仍能触达旧委托。旧件可能再抽币或启动奖励协程，并非必然多发。[恢复](../../src/Session/EtgMultiplayerRecoveryState.cs)在新件准备成功、旧表清空前，统一按旧主被动实例引用撤下伤害、击杀、清房、逐弹与齐射的直接监听；不再按白金子弹方法名特判击杀。[回归](../../etg-test-lab/offline/Session/test_recovery_mod_equipment.ps1)原先两路各多三个旧调用，修后两种注册顺序、连续替换、卸下、重复订阅、异主、闭包和准备失败分别核验；另用[原版投影](../../etg-test-lab/support/native-reference/Session/test_recovery_native_equipment.ps1)核白金子弹。不撤第三方持有的静态钩、协程或随从实体。
- **#3478 环境请求**：滑桌 detour 先原版 Start 后改伤害。`Update` 和 `GetFlipDirection` 仍可调原生零伤；本仓客机 `MajorDamagePrefix` 拒本地执行后原会发 Damaged/0，主机在事务记账前拒绝，无其它清账时重发到超时。[发送边界](../../src/World/EtgMultiplayerEnvironmentRequests.cs)现在与接收方一致，只为有限正伤取事务；不动翻桌、陷阱、回放和主机零伤语义。[自编滑桌与破碎夹具](../../etg-test-lab/offline/World/test_minor_break_ack.ps1)复现零伤发包，修后 Harmony 先装、detour 先装均核零/负/非有限不取号、不建包、不发送，正伤恰一次，主机、离线、回放仍放行。

- **#3479 地图拖拽**：原版鼠按按列表首命中调用 `SelectDockItem`，外部前缀可改索引。[拖拽](../../src/Gameplay/ItemsAndOther/UI/EtgMultiplayerMinimapDockDrop.cs)不再提前另扫一遍，而在本次按下的主栏选择完成后，按实际命中锁定物品、精灵及原位。移动与释放仍按该实例和原准丢条件处理，不强制改为最近。[双序回归](../../etg-test-lab/offline/Presentation/test_minimap_dock_drag_selection.ps1)使用自编改参前缀和真实 Harmony，覆盖重叠、首命中、等距、圈外、副栏、短路、不可丢及拖中重排。几何反例非实机像素验收。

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
