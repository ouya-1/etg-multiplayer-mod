# #1063 原型传送夹具交接

产品输入基于 `e687b764`（含眼房前置 `196cef5d`）。首轮交接时作者仅编写、静态审阅和提交安全检查，未运行提取、编译或测试；执行交 Wegener。r1由执行者记录创建输出前的runner空值失败，未编译/测试。修订改用Roslyn `GetLocation().GetLineSpan()`记录来源，作者仅作PowerShell解析与创建输出前的内存抽取定位，95条来源记录无缺失，未写生成物、编译或执行测试。下文说明设计覆盖，不能当运行通过。

入口：PowerShell 7 `-NoProfile -File tests/test_teleporter_prototype.ps1 -SourceDirectory <产品src> -OutputDirectory <新TEMP直属子目录>`。默认游戏路径可用 `-GameDirectory` / `-DecompiledDirectory` 覆盖。原生源码只在运行时抽取到该次TEMP，不纳入Git。

## 真实来源

- `EtgMultiplayerTeleporterPrototype.cs` 完整成员，含选择器、cooldown prefix、telefrag协程、真实Instantiate/Flash transpiler与wrapper。
- ActiveEffects真实prefix/Submit、请求准入/ordinal重放、Execute、Build/Remember/Answer、Apply、结果消费/ACK/重发。仅移除无关profile分支；共同门、异常路径、顺序、profile7完整分支保留。投影删除的原语句写入result.projections。依赖字段按Roslyn标识符闭包选取，不按注释字符串猜测。
- `InstallActiveItemHooks` 中真实teleporter prefix/cooldown/telefrag安装语句；EscapeWorld原安装语句只取DelayedRoomReset，非teleporter重生分支不在本套范围。
- 原版完整 `CanBeUsed`、`DoEffect`、`AfterCooldownApplied`、`HandleTelefragDelay`、`TelefragRandomEnemy`、`TelefragRoom`、`PlayerItem.ApplyCooldown/DidDamage/ForceApplyCooldown`、`EscapeRoom/RespawnInPreviousRoom/DelayedRoomReset`、`BraveUtility.Shuffle`。C#5转换只去命名参数标签，并等价展开EscapeRoom的null条件调用。
- 真实Harmony施加于抽取后的原生方法；负控通过删除安装或改写真实transpiler制造业务失败，不能将编译失败、异常、SUMMARY缺失当负控命中。

## 设计覆盖

- 固定随机值/整数序列；同样输入分别执行原版DoEffect和产品选择器，比较目的地、RNG调用序列、半冷却。资产字段按已确认Next=.01、Eye=.01、Special=.1、Boss=.05、Secret=.01；Boss=0仅用于不可达隐藏层分支的合成验证。
- Forge/Hell下一层无动作；战斗eye落特殊；多个secret取原循环最后命中；目标缺失仍半冷却；原资产隐藏阈值被Boss遮蔽。
- 真实请求/结果metadata、晚到结果、重复请求和ACK、WouldBlock后重发、等待眼房创建时不提前ACK。
- 真实EscapeRoom调用的移动、开锁、清速度/击退保护；真实HostEscapeWorldHalf/原生DelayedRoomReset加真实EscapeWorld补丁保护留守主机、留守远端队友与非源房弹幕。位置桩对本地slot读取实际PrimaryPlayer位置，无人场景显式将主机放到异房。
- telefrag等待/原生单目标或全房调用、伤害归属作用域、真实Harmony插入的Poof记录与Flash分流；发送桩记录recipient及广播区别，协同Flash仅定向使用者，无协同必须零Flash。Flash不退pending/不发事务ACK，重复只闪一次。
- 原生冷却按本人Coolness与楼层enemyHealthMultiplier计算；旧LastCooldownModifier不能在客机原生回调中重复减扣。原CanBeUsed的矿车、Rat、封锁房、Hell Boss、刚封门、不可逃离条件保留；冷却门只由Use外壳替身检验，不宣称抽取了原生Use。

## 明确边界

Unity对象、物理、敌人伤害、Coroutine时钟、资源查找、网络发送及复制位置为受控替身。真实游戏程序集不加载；Wwise、渲染、存档writer、Steam和游戏均不运行。PlayerItem.CanBeUsed桩与原版一样恒真；TeleporterPrototypeItem.CanBeUsed真实抽取。PlayerItem完整Use没有抽取，FixtureTryUse只模拟CanBeUsed→冷却门→DoEffect→ForceApplyCooldown，不覆盖原生Use的其它分支；FixtureUse是越过资格门的机制调用外壳。

眼房创建函数为显式桩，眼房网络创建/历史重放/返回/完整恢复由独立眼房套件负责。本套只检验选择、consumer等待房间与进入动作。Beam特效是计数桩；telefrag原生方法体真实抽取，Instantiate底层创建/ApplyDamage是对象边界桩。Poof真实wrapper只验证入队，通道编解码和远端像素不在此套。楼层loader是调用记录，完整Floors/checkpoint未执行。

负控逐个独立运行，不默认批量；runner要求指定业务FAIL、compile0/run1/errors0和计数吻合。输出保compile.log/test.log/result.json；生成源码、EXE和复制依赖按本次目录边界/owner/reparse/消费者检查清理，拒绝则保BLOCKED。

旧 `ActiveItemAuthorityTests` / `ActiveItemSubmitProfileTests` 及其runner只补新签名/字段/类型依赖，不改旧case期待。Authority的新增眼房、跨层、telefrag动作会显式抛出“范围外”，旧普通房仍由原选择器和原应用helper处理。其固定普通分支RNG/Shuffle、EscapeRoom是旧套边界桩，不借此宣称新玩法通过。
