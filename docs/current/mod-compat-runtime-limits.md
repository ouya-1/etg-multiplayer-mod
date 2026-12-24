# 联机时的第三方 Mod 限制 · #3418

适用于[第三方兼容性矩阵](mod-compat-matrix.md)列出的版本和本批源码（v0.412.0 / compat412 / wire255）。**本批未发布、未部署，最高 E4。** 能组合补丁，不代表真实同装能启动；能启动，也不代表主客机的奖励、进度和输入一致。没有 E5/E6 结论。

## 开房前先看这三项

1. **主机和所有客机都关闭 Gungeon Go Vroom 1.7.2 的 `Optimize Goop Updates`。** 包括为 GungeonCraft 安装 GGV 的玩家。该选项能在跳过原方法之前直接增删地面液体，还能替换递归通电协程。拒绝原方法无法撤回这些写入。本批不改设置、不吞异常、不禁用 GGV；若检测到 GGV 已加载且开关为真，启动后下一帧只记录一次明确警告。
2. **不要依赖 `Infinite Beam Ammo Fix` 给联机弹药架补弹。** 如需避开这条路径，各端关闭该选项。GGV 的 `InfiniteBeamAmmoFix` 仍以固定键 `"MagazineRack"` 查询无限弹药；本 Mod 联机按 `MagazineRack:<实例ID>` 分架，只有离线沿用原键。查询可能直接失败并早退。恢复全局键会让多个架互相影响，换加载顺序也不能修复这个问题。
3. **联机避开 ExpandTheGungeon 3.0.9 的 seamless 钻头替代流程。** 它用自己的协程选择、传送玩家，不经过本 Mod 对原生参与者和输入的处理。这里不限制原版钻头。GungeonCraft 的 Ark 第二插入点精确依赖原版 `shotPlayer.characterIdentity == 7` 锚点；本 Mod 的联机分支改写该锚点后，`CheckIfShouldGoToNoRegretsPast` 会静默不插入。即使保留锚点，GungeonCraft 自行 `LoadCustomLevel("cg_armisticefloor")` 仍可绕过联机权威切层队列；有无队列都只跳一次无法单边保证。

## 本批改变了什么

|路径|现在做什么|还不能保证什么|
|---|---|---|
|GGV 弹药架与 Planetside 1.3.208 个人宝箱（#3420）|旧 Transpiler 回写分支后，匹配 `brtrue` / `brfalse` 的另一方读取 `ILLabel` 可能抛 `InvalidCastException`。现改为原位 ILManipulator；离线两种注册顺序都保留标签、每架独立键与销毁清理，个人掉落仍经 `NpcPersonalChestSpewLoot` 调一次原生掉落。|这只解决组合构建冲突。除固定键问题外，直接跳过原生开箱、替代箱自行掉落、清房另生箱子均是独立路径。|
|GungeonCraft 1.35.1 穿甲、反射空响、Pogo|保留第三方依赖的 `ApplyDamage`、`ReflectBullet`、`get_IsFlying` 调用。限制拳套伤害上下文，反射正常返回后观察一次，网络幽灵只在飞行动画选择时屏蔽飞行。|不证明所有武器伤害、反射速度或动画已同步；不处理空响饰品的空玩家问题，也不决定 Ark 切层优先级。|
|远客空响（Frost / Retrash / ChildrenOfKaliber，#3426）|主机执行能力包中的世界数值，但不再直接调用 `ProcessBlankModificationItemAdditionalEffects(..., user:null)`；远客回放不进入用户绑定第三方回调，ACK/relay/去重和异常恢复保持原事务路径。主机本地仍走原生真实 user。|这是安全边界，不是第三方饰品全功能同步：用户绑定的状态、弹药或自定义副作用在无 owner 时跳过；不借主机身份代发。E4 仅覆盖离线正负控，实机仍需 E5/E6。|
|GGV `Optimize Goop Updates` 诊断（#3427）|启动时按 GUID 找到 GGV，下一帧读取 `GGV.GGVConfig.OPT_GOOP` 的 bool 静态字段，开启才一次 warning；无 `Update`/逐帧反射，无配置写入、禁用或异常吞掉。|Goop 先写再拒原体的世界状态风险仍是 E3，警告不改变行为；`InfiniteBeamAmmoFix` 的固定键 `MagazineRack` 与分架键冲突仍是 E3/E5 边界，不能恢复全局键。|
|猎杀任务|仅主机在 `MonsterHuntProgress.ProcessKill` 实际接受该击杀并正常返回时发布。按原生计数加法现场而非入口快照判定；更新前被过滤、异常退出或切换会话不发。|第三方若自行写入进度、统计或存档旗标，这条路径不会撤销它们。|
|死亡图鉴右页|原体被跳过时不再按原生玩家顺序重排未知归属的装备格，左页计数独立。|不保证第三方自绘装备、格子布局或两端 UI 一致。|
|WeaponWheelSelect 1.1.0|只识别已加载的 `morphious86.etg.radialgunselect`、程序集 `RadialGunSelect` 1.0.0.0 和 `HooksManager.HandleMetalGearGunSelect` 的唯一私有静态四参工厂。联机调用原委托一次，不推进迭代器；离线保留轮盘。插件未就绪仅下一帧再试一次。|不追补已打开的轮盘，不接管陌生版本或下游替代。若仍有 0.05 倍慢动作或输入未恢复，先停用轮盘，用原生选枪。单枪、取消和切层仍待实测。|
|接线门禁（#3419）|分别核固定参考和候选的安装顺序、目标、重载、角色与例外；另核 DLL。|不在运行时探测或强装未知插件，不把反射例外和未达站点记为已安装。|

## 仍需按玩法区分

|组合|可见风险及未修原因|
|---|---|
|Planetside 清房彩虹箱、PlusPedestals；Alexandria Glitch Boss 台座；Once More 特定箱|Planetside `HandleRoomClearRewardHook` / `GalaxyChestReward` 可在原体外另生奖励；Alexandria `RoomRewardAPI`、`RewardPedestalDetermineContentsPatch` 和 Glitch 前缀可替代或追加台座；Once More 的 `MakingAnItem` 特定箱路径跳过原体。PlusPedestals 未在 31 ZIP 找到独立 DLL，保持未证。|生产者必须配合主机唯一登记、受益人、复活和重连恢复；不能把所有额外台座/箱子包装成原生首座。当前无安全单边修复。|
|Alexandria、Knife to a Gunfight、Planetside、The Ordinary Magician 自定义货架|Alexandria `CustomShopController.OnPurchaseMethod/OnStealMethod/PurchaseItem`、Knives 的 `NpcApi.CustomShopController`/`ArmsDealer` 可直接扣币、钥匙或空响、授物并记统计；Ordinary Magician 的 `BroomSteal_Transpiler` 仍依赖原生 `AttemptToSteal`，但自定义交易可绕过。|拒绝原生交互不保证副作用未发生。需绑定真实买主、单次结算、余额/实物/统计和恢复记录，不能用普通商店结果代替。当前无安全单边修复。|
|JuneLib 替代发射|`OverrideShootSingleProjectile` 自选并生成弹体、执行 prefire，绕过原方法的模块与命中特效观察；普通和镜像可各自生成弹体。|最后一发不能代表两发；仍需上游逐发提供实际实例、枪、模块及归属后才能接入主机权威。当前无安全单边修复。|
|Frost、Retrash（Blunderbeast）、ChildrenOfKaliber 空响饰品|远客主机路径的 `user` 为空；Afflicted、Crippling、Slime、Barrier、Shatterblank 和 `SprenOrbital` 的用户绑定回调不能安全执行。现不再手动调用该回调，保留能力包数值世界效果；主机本地原生释放另判。|不借主机玩家身份代发，也不把跳过的第三方状态/弹药/自定义副作用宣称为已同步；这是 E4 安全边界，不是全功能兼容。|
|Modular Remastered 随机枪核心、Planetside Malice|持核心的特殊模式可替代 `PlayerController.Update`，绕过宠物互动和尘效；`Malice::PlacePotsIntoRoom` 在 `OnInitialPickup` 与每次 `OnNewLevelFullyLoaded` 直接写 `CellData.containsTrap` 并实例化 Curse Pot。|仅拦原方法不能还原第三方外部状态，也不能撤销已写黑化/进度；不能据此认定普通模式全部失效。当前无安全单边修复。|
|Reloaded HUD、Boss 音乐|暂停、恢复、死亡仍调用原委托，但编辑和淡出状态独立；前置 Stop 也可能早于本 Mod 的本地播放裁决。实际输入、显示和播放结果待验。|

## E5/E6 优先清单

先记录双方实际插件版本、依赖解析、开关及加载顺序，确认真实同装（E5）。再交换主客角色，按同局事件验联机结果（E6）：

- **P0**：GGV + GungeonCraft，主客各关/开 `Optimize Goop Updates` 对照；`InfiniteBeamAmmoFix` 关/开并用两架弹药架核固定键隔离。
- **P1 空响**：Frost / Retrash / ChildrenOfKaliber 远客空响与主机本地对照；验证无 NRE、数值世界效果、跳过的用户绑定副作用和重连。
- **P1 切层与奖励**：GungeonCraft + Alexandria Ark 分有/无权威切层队列；Planetside 清房彩虹箱、Malice、Boss 奖励；Alexandria Glitch 台座及 Once More 特定箱分别核唯一登记和重连。
- **P1 交易/发射**：Alexandria、Knife to a Gunfight、Ordinary Magician 交易；JuneLib 每发实例/枪/模块/归属；Modular Remastered 随机枪模式宠物与尘效。
- **共同**：两架同时生效、销毁其中一架，核另一架状态及真实光束弹药；穿甲、反射、普通与镜像弹体分别核来源和次数。过滤击杀不得多记进度。

本轮只做离线验证，不改变联机准入、主机权威、影子隔离或协议。未用 WINDOW，无双端采样与窗口判定。
