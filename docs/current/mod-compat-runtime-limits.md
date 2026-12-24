# 联机时的第三方 Mod 限制 · #3418

适用于[第三方兼容性矩阵](mod-compat-matrix.md)列出的版本。源码继承 #3470/#3472 的 0.414.0 / compat414 / wire255，各端须同更。**v0.413.0 已含第五至八批修复；v0.414.0 发行包不含第九、十批 #3475–3479。** 本批未部署，最高 E4。离线结果不能证明同装可启动（E5）或主客机奖励、进度和输入一致（E6）。

## 开房前

**只启用一个联机引擎。各端启动前停用 Gungeon Online、GungeonOnlineCoOp、GungeonTogether_3Player、ETG_Coop_Online、Gungeon_PVPVE；另停用 CoopBot 和 Coop Versus。** 不要等连线失败再关。Steam 局另停用 Steamroller。详见[第十批](#第十批新样本的运行时边界)。

各端使用同一批联机源码、相同内容包与依赖。十批共 374 个有载荷单包、214 个直接分发托管 DLL 条目，另核两个空壳。按 Thunderstore 包版本对齐，以实际程序集为准。拾取物编号相同，不代表自定义角色、房间、商店或额外掉落有可共用的网络身份。

1. **主机和所有客机都关闭 Gungeon Go Vroom 1.7.2 的 `Optimize Goop Updates`。** 包括为 GungeonCraft 安装 GGV 的玩家。该选项能在跳过原方法之前直接增删地面液体，还能替换递归通电协程。拒绝原方法无法撤回这些写入。本批不改设置、不吞异常、不禁用 GGV；若检测到 GGV 已加载且开关为真，启动后下一帧只记录一次明确警告。
2. **不要依赖 `Infinite Beam Ammo Fix` 给联机弹药架补弹。** 如需避开这条路径，各端关闭该选项。GGV 的 `InfiniteBeamAmmoFix` 仍以固定键 `"MagazineRack"` 查询无限弹药；本 Mod 联机按 `MagazineRack:<实例ID>` 分架，只有离线沿用原键。查询可能直接失败并早退。恢复全局键会让多个架互相影响，换加载顺序也不能修复这个问题。
3. **联机避开 ExpandTheGungeon 3.0.9 的 seamless 钻头替代流程。** 它用自己的协程选择、传送玩家，不经过本 Mod 对原生参与者和输入的处理。这里不限制原版钻头。GungeonCraft 的 Ark 第二插入点精确依赖原版 `shotPlayer.characterIdentity == 7` 锚点；本 Mod 的联机分支改写该锚点后，`CheckIfShouldGoToNoRegretsPast` 会静默不插入。即使保留锚点，GungeonCraft 自行 `LoadCustomLevel("cg_armisticefloor")` 仍可绕过联机权威切层队列；有无队列都只跳一次无法单边保证。
4. **需要可靠结算时，先避开依赖开箱、拾弹事件发奖的物品。** 重点是 Retrash 的 `RepositoryDamned`，以及 Once More 的 `AM0`、`BloodyAmmo`、`MengerAmmoBox`、`RustyCasing` 等。已发现未获授权也能进入回调的条件，尚未实测是否出现重复实物或收益。
5. **使用第二批新包时，关掉 WeaponWheel2 的 `Enable Weapon Wheel`，需要保留联机人数限伤时各端停用 PushingTheLimits 和 MetaLimits。** 还原菜单默认值不能保证无覆盖。不要在网络局用 `playpunchout` 建场。其他组合按下表选用，并非建议禁用所有内容包。

6. **需要多人 Boss 限伤时，各端保持 Loop The Gungeon 的 `Break DPS cap` 为 `Nah`。** 别依靠后缀顺序恢复上限。不要把持盾献祭、独立奖励或自定义随从的重连当成已支持功能。

7. **第四批组合：停用 Item Blacklist 的 `Roll If Blacklisted`，联机局避开 Anti-Key、`spawnspecificchest` 和依赖额外奖励的组合。** 关闭重掷不等于关闭所有抽取过滤。需要可靠续局时，先避开下面列出的未恢复状态。

8. **只保留一个联机引擎。** 使用本 Mod 时停用 Gungeon Online 和独立复活 Mod，不用 ArchipelaGun 跨世界存档续局。LuckyChest、All Undodgeable Bullets 保持默认关闭；要保留多人限伤，启动前关闭 Uncapped。不要用 `openroom`、`unstuck` 或强制伤害代替正常流程。

9. **需要可靠重连时选原版角色，不依赖自定义角色的额外槽位或无限枪。** 各包分目录安装，不平铺覆盖。想让外观一致，固定相同皮肤，关闭随机换肤。若不愿把房名、昵称交给外部服务，进房间列表前停用在线翻译。

10. **联机前各端先停用 AllFloorsSafety，尤其是要跑隐藏层、买鼠钥匙或续局时。** 不要展开它附带的工程 ZIP 安装。Slayer 和 The_Ninja 各留一版，Ralsei 的两份角色配置不要同时载入。详见[第七批矩阵](mod-compat-matrix.md#第七批新样本30-包)。

11. **联机前各端停用 Coop Versus Mod 1.0.1；只是不输入 `vs start` 不够。** 两套八色 Kirby、两种 Skeleton 分别只留一包。需要稳定续局时避开依赖外部角色存档、接触免伤或过坑飞行的组合。见[第八批矩阵](mod-compat-matrix.md#第八批新样本30-包)。

12. **使用本 Mod 时，各端启动前停用 GungeonOnlineCoOp 和 Gungeon Online，不要等告警。** 局中不用 `gungeonseed`，包括 `checkseed`。要保持原生击退和白闪，先停用 Stronger Hit Feedback；需要原版鼠箱分配时停用 Configurable Rat Chests。详见[第九批矩阵](mod-compat-matrix.md#第九批新样本30-包)。

## 第十批新样本的运行时边界

[全量长尾清单](mod-compat-matrix.md#第十批新样本全量长尾)包括根依赖、短名、实发 DLL 和已排除的路径。以下限制按实际触发条件区分；换加载顺序不能分配主机权威。

|先检查什么|如何处理、为什么|
|---|---|
|引擎和邀请|#3476 仅在启动下一帧按五个公开标识提示存活实例，不卸载、不检测热加载。Gungeon Together 即使未建房也可能处理 F8、Steam 邀请或先取旧 P2P 频道 0 的包；争读不适用于本仓默认 Sockets 或 UDP。ETG Co-op 另管切层、钱包、掉落和开箱，外部后置可在原体被拒时发事件。|
|Boss、后台与本地副玩家|PVPVE 未开局也会写后台运行。比赛激活后可截房奖、封房和死亡；入场超时跳过与战斗期清锁不同，后者满足条件可清掉包括联机锁在内的整个禁输入表。CoopBot 不是网络引擎，但可占原生副玩家位，解散或续局还可能销毁非自建影子；换成敌人伙伴不等于关掉续局钩子。|
|角色选择|CC 每个注册键只留一份。批内 Loch、Knight、Mario、Assist、Jamie、sammer、Webber、Calvin、EstélarG、Rat 重名；跨批另查 Knight、Pilgrim、Rat、Sonic、Hitman、Supporter。moonlightcomics 的 Jacket_CC 自带两份 Calvin；Novicegamedev 的 Another_Playable_Sonic 实写 Mario。Character Disabler 给所需角色留出路径，重启后再选；不要把 Rogue 或 SpaceRogue 当独立枚举。|
|依赖和外观|16 个带角色配置的包未列 CC，另核 Chef 的 `kp:` 枪、Zazeco Sonic 的 `tailsmod:` 随从、Receiver 的 Alexandria。勿平铺覆盖，勿导入 Batter 附送的配置备份。两版 ShotgunKinSwapper 二选一；用 Law 黑红包时避开 Jazzy Jailbird 的 Black 和 Hunter Black and Red Alt 的 Black Red。两版 Poorly Translated、OOOOOOO、ABCAD 等英文替换只留一个。RandomFix 的目标不在 EtG，不装。|
|奖励和续局|#3477 只撤旧装备直接挂在玩家上的击杀、清房监听。Looting 不再因旧件多投一次，不能保证币归属；Bonobother 的存活协程、场上实体不随退订撤销。不要依赖 TapePlayer 顺序、Batter 接触免伤或 Judge 的 Boss 限伤恢复。需要原版限伤时避开 Judge 的帽子。|
|房间、商店和共享资源|需要一致收益时停用 RandomEnemies、MoreHPMod、CrowdControl 的相应玩法。随机换敌可污染按 GUID 的模板缓存，心商店可在同一货架换物；裸写共享钥匙会被拒，观众效果可能报成功。Gungeon Legacy 在正常非零局种下停用局内奖励，不能由此推断漏发；仅非种子条件下可能重试或提前记清房。Unfinish the Gun 不覆盖个人重抽；Schrodingers_box 的八房未证自然入池。不要代发钥匙或重播外部奖励。|
|操作与结算|#3479 让拖拽跟随按下时的主栏选择，未改变 ItemDockFix 的快捷键、翻页或原生准丢条件；旧版图标重叠时避免拖丢。鼠机甲镜头避开 ZoomCamera，失焦时停用 Keep Running、NativeMouseAimAssist；各端统一翻滚、幼龙弹幕与常驻着火规则。要保彩虹局先关 FuckYouBowler，菜单被改时停用 GCC4 快启替代。Gungeon Register 的死亡统计不是团队结算。|
|本地副作用|停用 AwesomeMod 的异常惩罚及受伤触发外设的 enter_the_pishock。前者可在异常时对存活玩家请求致命伤害，后者未按网络席位筛选；本次未连设备。#3478 只阻止主机必拒的非正环境伤害入队，不撤主机原生零伤回调，也不改变滑桌或翻桌规则。|

## 第九批新样本的运行时边界

|场景|实际边界与建议|
|---|---|
|双联机引擎|GungeonOnlineCoOp 1.2.8 与第五批 Gungeon Online 不是同一个插件。前者不连接也有菜单和默认 F8 冲突；另一会话激活后还可能拦截死亡、开箱复活及切层，入场出错时可能清原生 Boss 输入锁与镜头。换键或调整顺序不能分配控制权。#3475 只提示启动下一帧已加载的实例，不禁用插件，也不检测后续热加载。|
|种子与房间|GungeonSeedMod 若需设置种子，只在主机开局前做；局中各端避免 `setseed`、`newseed`、`reset`、`checkseed`，查询也可能消耗或重置随机流。Bunker 房配置指向 Hollow，不是说明首段的 R&G。统一房间包与依赖仍不能保证自然入池；要求稳定流程时避开该房，不强行传送或注入。|
|击退与闪光|Stronger Hit Feedback 会放大一条原生击退路径。瞬时单目标即使敌人存活也可走该分支，客机请求不带这项额外倍率。命中同步不等于白闪时长、音效和位移相同。不要全局补倍数。|
|鼠箱|Configurable Rat Chests 关闭 `Use rat items?` 会清指定奖励，随机抽中同一件也不触发固定件个人重掷。开启后，重复件仍按受益人另抽；`Always guns` 还可能被插件自身的随机分支覆盖。不能用某一端看到的奖池推断每个人所得。|
|枪与被动|Clip Overflow 让单发枪参与倍率取整，不保证多一发。各端统一插件和属性来源；无主地面枪、影子与本人持枪读数可以不同。Items And Cool Stuff 的弹匣、生命和空响是被动属性，别把日志当二次拾取、发币或换层补给的凭据。|
|随从|Randomised Familiar Shaders 的轨道体开关独立于总开关。要求一致时关闭轨道体及跟随轨道体效果，避免每层重抽。Owner、动作和姿态对齐不能证明随机颜色或额外材质层相同。|
|自定义角色|Jacket、Ralsei、Rat、Aimbot、Megaman 各只留一份可扫描的 `characterdata.txt`。Ralsei 本包就有两份；Rat 和 Megaman 有同键不同初装。JacketMod、RalseiCustomCharacterMod、Lammi、megamantest 未声明 CC。各端核对实际基底和装备，不靠短名、无限枪或额外槽位续局；AimbotCCReskin 是角色包，拳赛散帧目录不符。Finn 不要只按说明推定依赖已装。|
|换肤与换图|八套十五色描述不要平铺到同一目录。Carrot Sword 与 Blasphemy 即使分组也共用部分武器、弹体和特效帧；Baby Good Kernel 与旧物品换图也有重合。同一目标尽量只启用一个来源。Brawler 的 `ccremove` 针对 Marine 基底表现，不是换肤选项。|

## 第八批新样本的运行时边界

|场景|实际边界与建议|
|---|---|
|Coop Versus Mod|未开对战也会在 Boss 房检查清场、清原生 `bossKillCam` 输入锁，在大厅还可能取消手动镜头。客机暂缺房态与真的清场都可能返回无敌人。它不直接清联机死亡视图的另一把锁；实际帧序未验。`vs start` 要求本地二号玩家，不会把网络 2P 自动变成本地二号。不要混用两套敌人控制、输入和镜头。|
|重名与初装|FunniHeCool 八色包与 Crostil 八色包同键却分别配不同职业装备和无限 Magnum；Skeleman 与 SKELETONZ 同键却分别用 Sling 和 Tear Jerker。另查第六批 Cosmo、kirbygun 和第七批 Akane、Aoi、Lam3y。各组只留一个来源，不能靠文件夹隔离或相同显示名解决；CC 2.2.8 的 21 个大厅位置装不下本批 30 个不同键。|
|依赖和目录|Skeleman、Cap、SKELETONZ 未声明 CC，SKELETONZ 还缺 Alexandria 硬依赖声明。Cap 空护甲值不会提供有效配置。检查 Carnage、bmo、Shadow Rider 的角色目录是否在扫描范围内。Arrness 的角色配置在 ZIP 根，散帧和大厅卡片却在 `plugins/` 下，若照原层次摆放，CC 查找的相邻目录不匹配。勿将多包直接平铺。|
|换肤与换图|MetalBat 和 Power Pole 覆盖同一批 Casey 图；琴叶姐妹另有共享武器图，不只影响本角色。Robot 彩虹和黑红包是同组不同选项，彩虹包与第七批兔子配色还共用配置路径。各端统一选择，不能靠备用装标记同步图集。|
|Knight Templar|外部存档可记录其他角色、替换原生预制体，不能据此恢复网络席位。换装或重连不保证撤掉旧铠甲接触免伤、重建头盔充能或弓弩状态。盾图不是使用回执。念珠协同时本地眩晕由 2 秒改为 4 秒；远客空响不传实例时长，也不代调用户绑定回调，不保证该眩晕。|
|SKELETONZ 与 Arrness|#3474 只阻止旧齐射监听把恢复的新枪改成自动；不接管当前装备的自动换弹、蓄力或在途弹。Arrness 披风在坑上设飞行和翻滚，替换时可能留在玩家身上；无地面液体时其读取也可能报错。不依赖披风跨坑续局。|
|MtgTwitchAPI|频道、投票时钟和回调各端独立，不以投票代替主机决议。无需外部聊天时不要启动连接；`tapi:toggle` 切换集成状态并不等于断开监听。避免多端同时执行投票发奖。|

## 第七批新样本的运行时边界

|场景|实际边界与建议|
|---|---|
|AllFloorsSafety 1.0.2（AFS）的钱包与商店|根清单没列依赖，实际引用 MtG API。货币写入绕过原版非负下限，鼠钥匙不足额时不能指望按原版分期。纹章可免费且重复上架；持有纹章时购买直接返回。若替代交互绕过本仓补丁，发物、扣款、钥匙预留和货架恢复可能不同步。不要把价格、背包图标或售罄牌当交易确认。|
|AFS 的水桶与壁炉|一次性放行标志属于本进程，甚至可能在客机改发请求时就被消耗。#3471 仅修主机未碎报成功；Unknown 会结束该事务并按物件种类和 ID 冷却 2 秒，期满不自动补发。客机也可能拒绝回放；不要反复撞桶或以本地火焰判全队已开路。|
|AFS 的出售与切层|Safety Round 的注册、按名发放、卖价及隐藏层资格由外部决定，不能当作全队大师弹。排队出售中物品移出区域可能仍标为在售，不自动解锁或补发。#3473 只在主机已有活远客扫描命中已炸且确实换图的卖坑时补终态；无活远客、缓存未发现、加载或恢复中不保证即时更新。不重放缺失动画，不代替成交、入坑或到达下一层。|
|角色注册和初装|`Klyntar-ETERNAL_SLAYER` 与 `Law-Doom_Slayer`、Epimetheus 的 Ninja 与 `Warrens-The_Ninja` 分别同键。`CustomCharacters-RalseiCustomCharacter` 内的 Ralsei 与 Ralsei-ENG 也同键。分目录只解决文件覆盖；CC 2.2.8 只有 21 个大厅位置。Niko、该 Ralsei 和 ThePlunderer 均未声明 CC；确认依赖及角色目录后再开房。Maz、Frisk 还需相应物品包。|
|重连与外观|不要依赖 CC 重建额外主动槽、无限武器、翻滚属性或同基底角色。ShotgunKinSwapper 需要本地大厅节点及解锁条件，队友与重连只认备用装位，不传图库或兔子配色。Gungeon Halloween 和 Breach Halloween 在 Windows 平铺会撞同名配置。Goku 的武器贴图是独立替换，不只作用于该角色。|

两项修复仅在离线替身验证到 E4。AFS、换装器的实际挂接及先后、同装表现与联网结果未验。

## 第六批新样本的运行时边界

|场景|实际边界与建议|
|---|---|
|Auto Translate 1.2.15 / Tip Pack|默认未接受声明时退出。接受后即使配置无效也可能装补丁；在线翻译生效时，符合过滤规则且未缓存的英文房名和席位昵称可能随标签交给翻译服务。控件复用时旧译文还可能命中新文本中的相同子串。没有观测到实际发送；不推定所有输入框都会外发。提示文本、弹药描述和隐藏时点不代表结算结果。|
|角色发现、选角与恢复|本批十包在忽略大小写后都含 `plugins/characterdata.txt`，不要把文件直接合并。CC 2.2.8 从插件目录递归发现配置；26 个短名不等于 26 个可用旗位，内置位置仅 21 个。选回同基底原版角色时，装备能挂上也可能失去外观、属性、翻滚伤害或无限枪。两端同装不能消除歧义；不能用注册序号、猜测初装或给同 ID 枪统一加无限来补救。|
|双主动与 #3469|Sakuya 的钟与刀盾、Rat 的奶酪与烟雾弹依赖额外槽位。恢复若要求丢出本次重建的主动道具，会报错并中止；不要反复在同一已隔离玩家上重试。避免误丢和循环不等于恢复成功，也不保证旧背包原样回滚。鼠穴钥匙与鼠箱计数不可互换。|
|Dax 与 #3468|同一玩家重装时撤销旧道具的直接弹丸监听，不追补已经飞出的弹、闭包或池化后的命中。Weird Bell 命中可直接变形；即使客机副本拒绝 `Transmogrify`，延迟分支仍可把原对象生命上限设为当前生命的 1.5 倍。不能靠拒绝变形撤销后续写入。需要稳定敌人状态时避开此道具；**不要用丢弃排障**，其 `Drop` 会调用持有人死亡。|
|受伤与死亡声效|Boom 在原生 Start 返回后订阅事件。口粮自救与致命伤分流，联机倒地可跳过原生真死亡协程；远端受伤表现不代发插件事件。不能靠是否播放判定伤害、倒地或复活成功。|
|帽子、换肤与房态|帽子、Robot 配色及剑气材质不是共享身份。Lamb 的两组武器、剑皮与去色插件可写同一批定义；固定选项也不保证撤销顺序一致。Breach 的两种节庆皮肤是同组选项；Gungeon Christmas 和所依赖的 Breach Christmas 在 Windows 平铺会撞配置文件。门、商店、矿车换图不改变交易与切层授权。Ninja、Aimbot 拳赛散帧目录不等于 CC 要求的 `punchout/sprites/`。|

这里的 C/E3 是静态条件，不代表已经出现死循环、外发、像素偏差或真实联机故障。只有 [#3468、#3469 的本仓恢复路径](mod-compat-matrix.md#第六批交叉定位)有新增离线正负控；第三方自有事务、回调时序和跨端表现仍未实测。

## 第五批新样本的运行时边界

|场景|触发条件、影响与建议|
|---|---|
|跨世界地点（ArchipelaGun 0.1.7）|历史 AP 被动重挂也会调用 `APPickUpItem.Pickup`。若旧件对应 A，而地点队首已是 B，基类返回后会尝试检查 B，正常返回才移除队首；断连且队列非空时可能已入包却在移除前报错。空表不走这条路径，已确认地点可能只出队，不等于每次都重复发奖。联机检查点不管理 AP 槽、收件、DeathLink 或服务器确认。不要靠还原队列、跳过整个拾取或改档补救，等待上游区分领取与恢复。|
|两套联机与独立复活|Gungeon Online 0.122.0 在 `Awake` 装菜单等补丁，未连接也可能抢默认 F8；两套会话同时运作才另争生成和死亡结算。#3465 仅在启动下一帧查一次已加载实例并告警，不卸载、不检测后续热加载。ReviveMod 按原生主副玩家找搭档，非网络席位；若启动救援，会自行移动、复活并写血。即使没有搭档，Y 仍可向本地主玩家请求高伤害，U 只取原生副玩家，均不保证致死。|
|特殊宝箱与独立奖励|LuckyChest 开启后既可改目标模板，也可在放置时销毁旧箱、换协同箱并按旧标志解锁；组合、彩虹、缺模板等分支不同，禁引线也不等于换箱。真理、鼠箱标志及个人奖励不能靠位置或两端同开推回。关开关不会复原已替换的箱子。Sandling 按原生玩家持犬数投骰；Murdoc 八台座要先命中 Glitch 名单，均未证必然双发。|
|随从显示与直伤|Tim 的 41 字节 GUID 超过 Actor 上限 40。#3467 跳过不可表达的身份，不发短前缀；**远端仍不能完整显示 Tim**，旧发送端仍可能发错键。Tails 的 22 字节键合法，但它会过滤禁用的客机敌人复制体。即使选中目标，Tails 斩击和 Tim 踢击直接调用 `ApplyDamage`，缺主人转发上下文时，客机对已登记目标的命中可不入队。姿势同步不等于主机已扣血或正确归属。|
|装备与描边|#3464 只撤同一玩家旧表内实例的直接伤害回调，不迁移 Nexeye 共享计数，也不清闭包或静态监听。#3466 归还借用的品质色和阈值；他方写入与高亮相同的白或零时，无法单凭值区分来源。登记与距离只用于估计原生点亮，多件邻近和自定义白色仍需实测。|
|战斗与进度|Uncapped 默认启用时跳过原生上限初始化，不只影响 Boss。不可闪避补丁不覆盖全部延迟判定；Jammed Lord 的神龛组件可能在授权完成前已写，追兵强化看本地诅咒。RatSolutions 可先揭暗门；激活妖精命令后另有破罐回调。不要凭屏幕、旗标或单端掉落确认队伍进度。|
|操作与加载|NewPerspective 的 4:3 缩放与遮挡回写会影响特定镜头；Aimbot 可在联机菜单期间移动光标。GungeonUnstuck 强写输入、门锁和房间状态，客机开门还可能申请主机解锁。AlwaysDoug 要另核 Alexandria 硬依赖；图鉴别名、房间黑名单与扩展角色均须核实际加载和主机选择结果。|

参见[第五批局部离线修复](mod-compat-matrix.md#第五批局部离线修复)。未改第三方配置。后续先核真实加载、菜单与材质，再交换主客验证恢复后的单次伤害、特殊箱受益人、随从命中与退场；外部地点须另核服务器确认。

## 第四批新样本的运行时边界

|场景|已核触发条件与建议|
|---|---|
|共享物与抽取|`CreateOwnedSharedPickup` 对非枪调用 `LootEngine.SpawnItem`。Item Blacklist 前缀在命中禁表、开启重掷且有替换项时改 `ref item`，返回后仍按原 ID 登记、应用原状态。枪走 `DropGun`，不套这条结论。`RewardManager` 的筛选还依赖第二个不等判断和局部 7；同方法有排重逻辑不代表锚点一定失效。Modded Magnet 会调权/移表，SynergyGungeon 尝试改概率；核同装、配置、注册顺序和最终实物，而非只对 ID。|
|钥匙、宝箱与 Boss 奖励|Anti-Key 首读建立基准，之后镜像增长 1→2 时尝试扣回；主客共享钥匙 setter 会拒绝非镜像写入，但物品仍可加一次属性，稳定在 2 不会每帧加。需要主机确认扣款和受益人，不能开放全局写入。CoopMultipleItems 检查原生数组及存活条件，箱后缀不查原体是否执行；LCC 的 Headhunter 也能在 Boss 清房后缀独立发奖。分别核普通箱、彩虹、单原生玩家、多原生玩家、原体被拒和台座克隆，未证必然双发。|
|恢复与重连|Chunkan 首拾已处理，但它和 LockHeadMortin 可按属性类别批量清理，不能代删。眼镜按新诅咒重算，GunRev 随从重新充能，词缀由原插件决定。既有坏档不按同值反推。GunthersPassive 与 `setstat` 的基础值、两种弹药被动累积、SwanSong 挡死与倒计时、神龛跨局状态不在通用快照内。|
|非空扩展与顺序|雪狐五型继承 Alexandria 的 `AdvancedGunBehavior`。核 0.6.0 的 `IGunInheritable` 实际写八项但不含 `Tracker`，不能当空槽覆盖。玫瑰金每次 +2，达到 30 后的永久伤害不能删。MikuHarmony 非零层读档首次回调在 `Pickup` 前访问 `Owner.inventory`；简单延后仍会击退、碎物、强制当前枪装填并清零击杀数。不能伪造 owner、吞错或一律延迟。|
|角色、镜头与战斗|静态镜头、银夹克扩散、电梯、拖把 Goop、烟雾传送取本地玩家、房间或输入；不能把影子当作原生 2P。Gatling Run 克隆原 GUID 不代表同一追兵。Oops All Jammed 的 `reJamHook` 在原生退黑后可重黑，`PreventUnJam` 不是唯一条件。需交换主客核分房、退黑、陷阱和液体伤害，DPSMod 数字不代替限伤实测。|
|加载、存档与命令|Botanika、Maz 各带 RuntimeDetour / Utils 18.9，实际绑定与宿主版本、Hook 顺序待验。Remove LOJ 的接收者和原方法路径有风险。Keep Last Save 干预原版 `Contains` 分支和继续按钮，不保证联机续局。命令生成箱在 Spawn 后才写强制内容，不能用它证明正常生成顺序。|

以上为下载版静态条件和[四项局部离线回归](mod-compat-matrix.md#第四批恢复反例)，不是 E5/E6。未代改任何外部配置。

## 第三批新样本的运行时边界

|场景|条件、后果及复验重点|
|---|---|
|Boss 与死亡|Loop 开关为 `Yeah` 时可将 Boss 上限写成 −1，早写不再得到有效人数限伤，晚写覆盖结果。关掉后仍需核既有 Boss 的缓存值。No Enemy Health Scaling 改的是楼层系数。RPGworld 受管最后一人持盾并触发 Pig 时，自有死亡迭代器可绕过原体；盾枪店内射击豁免遍历 `AllPlayers`，远端请求不带盾身份。须分别测无盾、主客持盾、同室开火、普通死亡及献祭，不能借用主机身份。|
|货架与奖励|BetterShop 补号仅覆盖已入列、可绑定的商品。旧坏档、控制器移除/重排、同锚多货、独立生成商店未解决。分别核两种补丁顺序、空位与替换、已购、断线及 pending。Little Guy 普通房清房后可延迟 2.84 秒独立出物，Reloaded 的 Bishop 死亡可另生箱；要核实际登记与受益人，不从本地回调断言双发。Justice 只改权重。|
|角色与随从|Little Guy 的 `hasgal` 与 450 秒等待属于单件实例，不由完成旗标决定。Geneticist `GeneticCode` 先按变异体键查库，再使用基因与颜色；同物品号不足以恢复整只随从。不要用随机补种或强发第二只代替原状态。Lamey 的扩展枚举依赖注册顺序；同装先核身份、依赖解析、普通换层和新实例恢复。|
|装备恢复|Minstrel 只恢复连杀，不补播事件；Cut 只处理实际挂在枪上的成长组件，未保证变形、胶带合枪、覆盖原生扩展、调换插件或真实挂载次序。非空原生数据不覆盖；若外部也用完全相同的标签和数值类型，无法仅凭内容判定来源。旧档不反推。Loop 只排除本人活动狂暴的伤害对象，不延长计时、不处理神龛永久层数。|
|短效与世界状态|`GreyJumpsuit`（5 秒）、`ProjectileBloodthirstMod`（3 秒）、Cut 的狂暴及 Vegas 加成由协程持有，活动期快照可复制成脱离清理的属性。不要按数值删同值永久项。另核 Reloaded 破桌先发回调的嵌套顺序、Holy Goop 逃离主角、远端归属、循环切层与出生。|
|操作与表现|Controller Aimer 的原体注入不等于影子弹瞄准。Free Oub 清掉下水道锁后不再匹配共享双锁，免费行为不证明两端切层一致。TheRatPack 变程弹组、先出生后赋主与短程重判需逐发比对。|

以上没有 E5/E6 结果。先记录各端加载顺序、版本与开关，再对照同装、交换主客和断线重入；不靠改原生跳层或伪造玩家证明成功。

## 第二批新样本的运行时边界

以下是版本限定的静态反例或待验条件。联机每端的原生模式可以仍是单人，网络席位数不能充当 `COOP_2_PLAYER`。只凭插件存在无法判断哪条路径在运行，未增加全包告警、自动改配置或强制调整补丁优先级。

|场景|何时有风险，怎么处理|
|---|---|
|WeaponWheel2 2.1.0、Coop_View、Coop_KBnM|轮盘前缀开启时返回自己的枚举器。进入后等待期间减到一把枪可能遗留输入覆盖或全局时间倍率；常规单枪和幽灵原生入口已挡。不能借旧轮盘守卫拦所有替代结果。多屏时 View 可影响单人坑边移动及换层恢复，KBnM 另改鼠标与选人；不需要本地双人输入时停用这组。|
|Jolly_Coop 1.3.7|需要稳定的 Boss 台座位置时先停用。HarmonyX 先插入布尔前缀分支，后运行 IL 操作器；按序号匹配的第 7/12 个长分支可从大师弹条件移到非锻造层/死亡条件，存在一格位置差的静态反例，不是必掉大师弹。箱子另有两序：联机先包装时对方找不到原 `SpewLoot`，反序可保分组；原生 19 条跳转关系未坏。分组还要求原生合作及选项。|
|PushingTheLimits、MetaLimits|二者均可在 `HealthHaver.Start` 按楼层值重写上限，`Vanilla` 或 `Locked` 仍写。例：三人、楼层值 40、Pu 0.75 档，联机后写为 68，Pu 后写为 30，不是 51。Pu 还会覆盖彩虹判据；Me 的 `More Mimics` 依赖被跳过的原体，`Battle Boast` 消房间标志不能抹个人受伤账。不要靠加载顺序维持玩法。|
|奖励、商店与楼层|可靠结算优先时停用 Your Reward、Prismatism；前者高级枪龙三箱的小地图注册不是网络出生登记，后者 `GoldenBox` 不调原开箱掉落。避开 Grin Reaper 交易、用 Ralsei 蛋糕购买钥匙标价的心、Punchout Anywhere 单端建房。答复前直接授物或扣费、预建鼠箱台座都没有通用的单次事务。Expanded 两场扩展战的部位、钥匙与三个短键敌人死亡爆炸分开验；不是所有短键敌人都不能出生。|
|角色、伤害与进度|Banker 未决拾币仍可能触发增伤，Oddments 的 `KeyOfLoveItem` 直接加钥匙被拒。Crewmate 延后刀伤、Captain 的白鲸直写、Tenebrose 无弹体火息需要真实来源，不能借本机身份转发。镜像火焰不是原生 `fire` 效果。角色同基底、局内随机目标、SaveAPI 旗标与解锁不靠复制角色枚举解决。|
|道具状态与时限|有续局需求时避开 Leveler、Siphon Item、Daisuke's Gift、Stabiliser 和携带随从的 Cake。Siphon 的列表即便为空也不是标量；Daisuke 空列表可重抽，Stabiliser 的生命/甲上限可能丢失。Bleaker 的 Horn、Bonk 后续减速、Panic Attack 只在协程保留临时对象，GNC 的 ThreatCassette 无逐个可核的克隆引用；不按数值、同 ID 或持有数量猜删。|
|Bleaker 依赖|插件引用 RuntimeDetour/Utils 22.1.29.1，另附 18.9.0.42435/42433。旧 Utils 泛型返回 `Delegate`，不是调用方要求的 T。标准预加载可能先选核心库，不能由 ZIP 推断必崩。先核实际绑定，不用随包旧库覆盖 BepInEx 核心。|

**为什么不统一删除一次反序列化？** `CreateRecoveryItem` 先应用地面状态，再 `Pickup`，最后对成功挂载的物品调用 `DeserializeRecoveryItem`。Leveler 首次就需要尚未建立的 Owner/GUI，可能到不了第二次；Cake 若两遍成功、含 n 条有效记录，则发起 2n 次生成请求，实际生成数仍受房间及协程影响。每次重读心数再加 3，不是加 6。全面延后会改变首拾事实的可见时间和旧背包清空前的报错边界；全面删后调又会损失依赖新 owner 的逻辑。应按生产者的读写时机解决。

## 本批改变了什么

|路径|现在做什么|还不能保证什么|
|---|---|---|
|Banker 1.2.6、League of Legends Items 3.2.1（#3450、#3451）|恢复挂载前保留金心已发起始币、守护天使已用复活的事实。未用的实例仍有首次机会。|不重写旧档、钱包或死亡顺序，不续跑在途复活、协同治疗。只有已核类型和空原生扩展才写入。|
|Banker、BlammCo 2.2.3（#3452、#3454）|不再另存金心重新创建的属性，或本人所持 Bonk、Buffalo 生效中的六个短效引用；保留同值永久项。|金心默认是零值残留，不是生命翻倍。短效不转成永久值，也不保证恢复剩余时长。|
|Planetside / ChildrenOfKaliber 长图鉴键（#3433）|唯一有效的长 GUID 不再仅因超过 90 字节导致整份目录拒绝。完整键只参与本地建表和指纹，错序本地槽按同一编号互认。|不截断或猜测缺失、重复的键，不扩大外部字段及影子许可。未覆盖第三方延后登记或内容不一致。|
|The Cult of the Lamb 1.1.1（#3434）|新检查点保留罪恶教义生过箱、王冠复活用过的事实，在恢复拾取前还原；未消费的道具仍按原生逻辑工作。|旧档没有该事实；不保证首次生箱的主机归属、Red Crown 阶段和奖励池恢复，也不改变死亡裁决。|
|Auto Reload / The Lich 等全员枚举（#3435）|影子退役排队到销毁回调期间仍从 AllPlayers 和缓存过滤，按对象释放，不误清同槽新影子。|不接管按 PrimaryPlayer、全场搜索或第三方自留引用运行的代码；未证此前一定给影子装过弹。|
|The Lich 1.0.11（#3443）|持书玩家在换弹区域内保存时，不把该区域临时加成写成永久属性。同值的其它来源正常保留。|不清洗旧档；书已丢弃、来源失联及组合附加容量另验。容量关系到主动道具能否挂回，不能按数值扣除。|
|GGV 弹药架与 Planetside 1.3.208 个人宝箱（#3420）|旧 Transpiler 回写分支后，匹配 `brtrue` / `brfalse` 的另一方读取 `ILLabel` 可能抛 `InvalidCastException`。现改为原位 ILManipulator；离线两种注册顺序都保留标签、每架独立键与销毁清理，个人掉落仍经 `NpcPersonalChestSpewLoot` 调一次原生掉落。|这只解决组合构建冲突。除固定键问题外，直接跳过原生开箱、替代箱自行掉落、清房另生箱子均是独立路径。|
|GungeonCraft 1.35.1 穿甲、反射空响、Pogo|保留第三方依赖的 `ApplyDamage`、`ReflectBullet`、`get_IsFlying` 调用。限制拳套伤害上下文，反射正常返回后观察一次，网络幽灵只在飞行动画选择时屏蔽飞行。|不证明所有武器伤害、反射速度或动画已同步；不处理空响饰品的空玩家问题，也不决定 Ark 切层优先级。|
|远客空响（Frost / Retrash / ChildrenOfKaliber，#3426）|主机执行能力包中的世界数值，但不再直接调用 `ProcessBlankModificationItemAdditionalEffects(..., user:null)`；远客回放不进入用户绑定第三方回调，ACK/relay/去重和异常恢复保持原事务路径。主机本地仍走原生真实 user。|这是安全边界，不是第三方饰品全功能同步：用户绑定的状态、弹药或自定义副作用在无 owner 时跳过；不借主机身份代发。E4 仅覆盖离线正负控，实机仍需 E5/E6。|
|GGV `Optimize Goop Updates` 诊断（#3427）|启动时按 GUID 找到 GGV，下一帧读取 `GGV.GGVConfig.OPT_GOOP` 的 bool 静态字段，开启才一次 warning；无 `Update`/逐帧反射，无配置写入、禁用或异常吞掉。|Goop 先写再拒原体的世界状态风险仍是 E3，警告不改变行为；`InfiniteBeamAmmoFix` 的固定键 `MagazineRack` 与分架键冲突仍是 E3/E5 边界，不能恢复全局键。|
|猎杀任务|仅主机在 `MonsterHuntProgress.ProcessKill` 实际接受该击杀并正常返回时发布。按原生计数加法现场而非入口快照判定；更新前被过滤、异常退出或切换会话不发。|第三方若自行写入进度、统计或存档旗标，这条路径不会撤销它们。|
|死亡图鉴右页|原体被跳过时不再按原生玩家顺序重排未知归属的装备格，左页计数独立。|不保证第三方自绘装备、格子布局或两端 UI 一致。|
|WeaponWheelSelect 1.1.0|只识别已加载的 `morphious86.etg.radialgunselect`、程序集 `RadialGunSelect` 1.0.0.0 和 `HooksManager.HandleMetalGearGunSelect` 的唯一私有静态四参工厂。联机调用原委托一次，不推进迭代器；离线保留轮盘。插件未就绪仅下一帧再试一次。|不追补已打开的轮盘，不接管陌生版本或下游替代。若仍有 0.05 倍慢动作或输入未恢复，先停用轮盘，用原生选枪。单枪、取消和切层仍待实测。|
|接线门禁（#3419）|分别核固定参考和候选的安装顺序、目标、重载、角色与例外；另核 DLL。|不在运行时探测或强装未知插件，不把反射例外和未达站点记为已安装。|

## 第三批发现的条件冲突

- **开箱事件（C/E3）**：客机尝试开未锁箱时，`ChestOpenPrefix` 可发送请求并取消原体。HarmonyX 仍会运行 MtG 的 `Chest_Open_Postfix`，后者不检查结果就发 `OnPostOpen`。Retrash `RepositoryDamned.OnOpenedChest` 按箱型进入 `OpenD` 等，直接 `SpawnItem` 并改诅咒。锁箱若已在 Interact 被截走、未持有或已退订，则不能套用。主机代理开箱使用本机 PrimaryPlayer，客机重放只做表现；不能用代理人替代受益人，或用 `IsOpen` 猜测 Mimic、Glitch 的结算结果。
- **拾弹事件（C/E3）**：已登记弹药的外层 `Pickup` 在客机请求时被拒，主机可能内层取得后再取消外层。Alexandria 后缀仍派发 `ExtendedPlayerComponent.OnPickedUpAmmo`。Once More 可加伤、回血、补弹或生币，Knife 的 `WormholeDebuffGun` 可改枪。存在提前触发或内外层都触发的条件。只改原生 Interact 会漏掉 `AmmoPickupFixer` 直接调用。相反，MtG 的 `OnAmmoCollected_MethodCall` 注入原体 Destroy 前，原体取消不会从这里发事件；资格检查另算。
- **拾取前与死亡时的写入**：GungeonCraft `Gradius` 订阅 `OnWillPickUpMinorInteractible`，在实际得到弹药、心、钥匙或空响之前就可能升级；Frost 的 `EnemyBehavior.Start` 登记临死写旗标、死亡在 PrimaryPlayer 房间生成两个箱子的回调。须分别核实际持有、死亡归属与房间，不把一次本地回调当一笔主机结算。
- **为什么不屏蔽这些回调**：其它插件也能取消或替代原体。前缀返回值不证明已发奖，后缀也没有本仓的领取结果、交易编号和真实受益人。需要生产者在实际发奖后关联一次成功事件，不能全局吞掉合法回调、按一帧去重或在客机自行补发。
- **房间与角色**：DL:1 按 GUID、名称、尺寸匹配原型，再验出口。Custom Rooms 经 Alexandria 生成的随机整数 RoomId 不参与键；Expand 和 Planetside 有直接赋随机 GUID 的原型，只有实际入图且客机无同键时才构成缺失。不能退回按名称匹配。Custom Characters 的主角色可沿用基底枚举，注册顺序不稳定，当前不能凭该枚举还原唯一角色、初装与外观；需上游提供跨端稳定资源键。

## 仍需按玩法区分

|组合|可见风险|未修原因或边界|
|---|---|---|
|Planetside 清房彩虹箱、PlusPedestals；Alexandria Glitch Boss 台座；Once More 特定箱|Planetside `HandleRoomClearRewardHook` / `GalaxyChestReward` 可在原体外另生奖励；Alexandria `RoomRewardAPI`、`RewardPedestalDetermineContentsPatch` 和 Glitch 前缀可替代或追加台座；Once More 的 `MakingAnItem` 特定箱路径跳过原体。PlusPedestals 未在 31 ZIP 找到独立 DLL，保持未证。|生产者必须配合主机唯一登记、受益人、复活和重连恢复；不能把所有额外台座/箱子包装成原生首座。当前无安全单边修复。|
|Alexandria、Knife to a Gunfight、Planetside、The Ordinary Magician 自定义货架|Alexandria `CustomShopController.OnPurchaseMethod/OnStealMethod/PurchaseItem`、Knives 的 `NpcApi.CustomShopController`/`ArmsDealer` 可直接扣币、钥匙或空响、授物并记统计；Ordinary Magician 的 `BroomSteal_Transpiler` 仍依赖原生 `AttemptToSteal`，但自定义交易可绕过。|拒绝原生交互不保证副作用未发生。需绑定真实买主、单次结算、余额/实物/统计和恢复记录，不能用普通商店结果代替。当前无安全单边修复。|
|JuneLib 替代发射|`OverrideShootSingleProjectile` 自选并生成弹体、执行 prefire，绕过原方法的模块与命中特效观察；普通和镜像可各自生成弹体。|最后一发不能代表两发；仍需上游逐发提供实际实例、枪、模块及归属后才能接入主机权威。当前无安全单边修复。|
|Frost、Retrash（Blunderbeast）、ChildrenOfKaliber 空响饰品|远客主机路径的 `user` 为空；Afflicted、Crippling、Slime、Barrier、Shatterblank 和 `SprenOrbital` 的用户绑定回调不能安全执行。现不再手动调用该回调，保留能力包数值世界效果；主机本地原生释放另判。|不借主机玩家身份代发，也不把跳过的第三方状态/弹药/自定义副作用宣称为已同步；这是 E4 安全边界，不是全功能兼容。|
|Modular Remastered 随机枪核心、Planetside Malice|持核心的特殊模式可替代 `PlayerController.Update`，绕过宠物互动和尘效；`Malice::PlacePotsIntoRoom` 在 `OnInitialPickup` 与每次 `OnNewLevelFullyLoaded` 直接写 `CellData.containsTrap` 并实例化 Curse Pot。|仅拦原方法不能还原第三方外部状态，也不能撤销已写黑化/进度；不能据此认定普通模式全部失效。当前无安全单边修复。|
|Reloaded HUD、Boss 音乐|暂停、恢复、死亡仍调用原委托，但编辑和淡出状态独立；前置 Stop 也可能早于本 Mod 的本地播放裁决。|实际输入、显示和播放结果待验。|

## E5/E6 优先清单

先记录实际插件版本、依赖解析、开关及加载顺序。每组先查同装（E5），再交换主客角色做同局对照（E6），遇失败保留原记录；以下均未执行：

- **新样本**：先核 Bleaker 库绑定、多人限伤和轮盘时间源；再按已用/未用逐实例断线重建，核金心余额与移除后列表、天使第二次死亡、两件短效期间及结束后重连。另测三箱、台座、共享钥匙、交易、Cake 随从和 Leveler 挂载，记录实际出生数、归属与失败时旧背包状态。

- **E5 首先核装载**：确认实际选中的 Json、System.Xml、JuneLib、MonoMod/Loader 与 `orig_Instantiate` 是否生成；核两处 `BraveResources.Load`、三参克隆、GGV 选择器、Cessil 输入与缓存。检查角色表、拾取目录和实际注册的房间，不能把缺依赖当联机故障。
- **E6 P0 准入与奖励**：两端分别给 Whistler、InfiniteAK 反序槽位，核握手、拾取、切枪、换层、恢复及重复键拒绝。Retrash 持有/未持有、未锁/锁箱、请求在途/成功/拒绝分开；Alexandria 弹药核内外层调用和争抢，逐人核物品、伤害、生命、弹量、金币及重连后数量。
- **E6 P1 恢复与隔离**：COTL 两项分别在未用/已用时断线重入，对照旧档；巫妖书圈内保存、离圈、销毁、丢书、同值永久项与组合容量分列。换角、退房同帧刷新玩家缓存，核 Auto Reload 双枪、影子回调及真实玩家输入；自定义同基底角色另验初装、死亡与复活。
- **E6 P1 世界与弹体**：对照实际入图原型、出口、客机缺键；核 `AIActor.OnPreStart` 的伤害倍率、直接伤害、重连刷怪和旗标。GungeonCraft 同一池对象再次发射、换主和切层时，分别核模块、归属、命中与清理。

- **P0**：GGV + GungeonCraft，主客各关/开 `Optimize Goop Updates` 对照；`InfiniteBeamAmmoFix` 关/开并用两架弹药架核固定键隔离。
- **P1 空响**：Frost / Retrash / ChildrenOfKaliber 远客空响与主机本地对照；验证无 NRE、数值世界效果、跳过的用户绑定副作用和重连。
- **P1 切层与奖励**：GungeonCraft + Alexandria Ark 分有/无权威切层队列；Planetside 清房彩虹箱、Malice、Boss 奖励；Alexandria Glitch 台座及 Once More 特定箱分别核唯一登记和重连。
- **P1 交易/发射**：Alexandria、Knife to a Gunfight、Ordinary Magician 交易；JuneLib 每发实例/枪/模块/归属；Modular Remastered 随机枪模式宠物与尘效。
- **共同**：两架同时生效、销毁其中一架，核另一架状态及真实光束弹药；穿甲、反射、普通与镜像弹体分别核来源和次数。过滤击杀不得多记进度。

本轮只做离线验证，不放宽主机权威或改变协议。未用 WINDOW，无双端采样与窗口判定。
