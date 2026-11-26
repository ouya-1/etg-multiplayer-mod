# 左侧图鉴详情与一致性

关联 #954；父范围 #375，玩家反馈 #916。基线为 2026-11-14 main `667053d2`。只改源码/离线测试，不改协议、版本、正式插件或发行包。

## 2026-11-27：滚动正文布局（#1810）

图鉴先量全宽来判断能否放下，再按实际滚动条宽度排正文。保留两种布局，不缓存是否滚动。固定宽度 380/366，离线切片连续四次绘制：长卡构建次数从 `2,2,2,2` 到 `2,0,0,0`，短卡仍为 `1,0,0,0`。同一长卡切换可用高度 360/500，正文仍在 366/380 间切换；失去选中、换物、构建失败或重建样式时均不保留旧布局。建行已不再测量五种旧文本高度，实际绘制的备注高度仍在。现有解析 39/0、详情 58/0；642 源全编 0 错 48 警。此处比较布局构建次数，不是 Unity 帧耗或像素，未用 WINDOW。

## 2026-11-26：弹匣与特殊品质签名（#1711）

原生枪械将弹匣与弹药上限分别计算。安装资源中枪 338 为无限弹、弹匣 15；枪 86 为 SPECIAL、无限弹、弹匣 10，未启用自定价。卡片现在显示真实弹匣，无独立弹匣仍省略；缓存签名同正文一样跳过 SPECIAL/EXCLUDED 基础价，普通枪变价仍会刷新。

旧 54 项未覆盖上述组合；新增判据在未修弹匣、未修签名时分别退出 1。候选独立执行：详情 58/0、图标 64/0、拾取来源 25/0 及接线 11 项；完整 640 源编译 0 错 48 警。未实机、未用 WINDOW（N/T 不适用）；下文旧验收不变。

## 本轮实现

- 卡片仍只跟随描边选中的地面/奖励台/商店物件；名称与品质在顶部，正文滚动，长文不再截成省略号。
- 显示类型、射击风格、枪械类别、实际伤害、爆炸伤害、弹匣、弹药上限、换弹、射击间隔、弹速、射程、击退、散布及模块数；主动道具显示次数和适用冷却。
- 商店取 `ShopItemController.ModifiedPrice/CurrencyType`；地面物品区分基础买价和原生 Sell Pit 回收价（`SellCellController` 的 10% / 特殊品 3），不混淆两者。`Gun.AdjustedMaxAmmo` 是原生 `maxAmmo`（弹匣 + 后备的总上限，UI 也显示 `ammo/maxAmmo`），标签写“弹药上限”，不冒充单独的备弹数。
- DPS 标为“基础估算”：单发伤害 × 原生 `GetEstimatedShotsPerSecond`（含连射/换弹）；光束按每秒语义；蓄力把整段蓄力时间计入周期（原生公式只管冷却与换弹，直接乘会高估）。不含玩家属性、协同改写、特殊控制器、反弹或命中率。
- **变体池修正**：原生 `GetCurrentProjectile` 每次射击只从 `module.projectiles` 取一个变体，不是齐射。面板改为取平均（冲击与爆炸各自平均），不再把每个变体累加成一次射击；蓄力则列各档伤害、DPS 取满蓄力档。
- 光束不借用 `GameManager.PrimaryPlayer` 的实时攻速加成：地面武器无主，展示的是基础值，避免把某名玩家的当前 buff 写进“基础估算”。
- **协同**：从 `GameManager.SynergyManager.synergies`（`AdvancedSynergyDatabase`）读取与选中物品相关的条目，名称走 `StringTableManager.GetSynergyString(NameKey)`；必需搭配用 `+`、可选池用“任选 A / B”，每类最多列 3 个，最多 6 条协同后写“更多协同 N”。激活标记同时要求该索引在 `ActiveExtraSynergies` 内且原生 `SynergyIsActive` 为真（与 `PlayerStats.RecalculateStatsInternal` 同一谓词），未持在手上不算激活。`DEMO`/`INACTIVE` 不显示。换枪会进签名，卡片随手持状态刷新。
- **逐件备注**：`dropinfo.json` 新增 `noteKeys`/`noteTexts`（键 = 物品 ID），用于补 Wiki 独有的交互/典故/版本说明；默认空表，缺省或旧 JSON 不显示该段。外部补充不改写游戏实时字段。
- **物品描述**：`JournalEntry.GetNotificationPanelDescription` 与 `GetAmmonomiconFullEntry` 仍是主内容。Wiki 的“协同、交互、备注”里只有协同能由原生表完整给出；Duct Tape 之类单件交互是 Wiki 独有组合知识，没有原生结构化字段可读，因此留在可编辑备注里，不猜测、不硬编码。
- 名称用真实 `GUIStyle` 测量；完整 `JournalEntry.GetNotificationPanelDescription` 和 `GetAmmonomiconFullEntry` 分段显示（摘要/简介/图鉴标题也走 JSON 文案表）。正文高度统一由 `DropInfoDetailsHeight` + `DropInfoDrawBlock` 计算，类型行、协同、备注全部计入，滚动条出现时按新宽度重排。
- 品质区分 `EXCLUDED`/`SPECIAL` 与 D–S 级；旧 JSON 的新增 `labels`/类别/货币字段可缺省，逐字段回落内置值。绑定新文案同时刷新当前卡片与样式。
- 手动 V 选中后，F 共享及提示指向同一可共享物件；自动仍取最近私有物。两种模式共用 `CanUsePickupSharing` 闸门（倒地/暂停/结算时提示消失）。共享提示在绘制时按当前选中件实时计算（不缓存进行对象），只在卡片下方单独画一次，不再混进正文重复出现。保留同房间/所有权/已领取等原有限制。
- 名称建行时按最大宽度裁剪，绘制时再按真实面板宽度重裁（窄窗口不溢出，宽窗口显示更完整的名称）。
- 图标解析（含缺失）按选中资源对缓存；删除每帧重置解析预算造成的重复离屏渲染。PR953 的异常资源释放与本票分开，不重复实现。

## 实际离线检查

- `test_dropinfo_details.ps1`：实际生产方法切片，含完整 `BuildDropInfoRow`；**44 项、0 失败**。覆盖普通/连射/换弹、变体池平均（冲击 10/6、爆炸平均 12.5、单发 20.5）、光束不借用玩家攻速、蓄力满蓄力/整段蓄力周期/满档弹速/射程/击退、多模块伤害合计与 DPS、自动武器无弹匣与无限弹不打印 `int.MaxValue`、旧 JSON 短数组、原生协同名/可选池/激活与未持枪反例/DEMO 隐藏/缺失表不伪造/6 条上限、卡片简介/长文/价格、开头无空行、选中共享/异房反例及倒地闸门。
- `test_dropinfo_icon_identity.ps1`：实际选中资源对、缓存、换图/隐藏释放、共享图集 UV、原生 mesh 优先及缺图连续绘制不重复渲染，通过。
- `test_pickup_sources.ps1`：25 项、0 失败。
- 用实际游戏程序集与 Unity IMGUI/JSON 模块完整编译 483 源、63 PNG、18 引用，exit 0、0 错误、101 条既有警告；输出在独立 scratch，未部署。`build_review_candidate.ps1` 在本 worktree 下按自身父目录找 `EtG_Data`，因此改用同一组显式引用编译，没有修改构建脚本。

## Wiki 参考（已核实可访问）

- 先前 curl 403 只是该请求方式失败；用正常浏览器请求头后，`Void Core Cannon` 页面与公开 API 均返回 HTTP 200。页面字段：B 级、Burst、EXPLOSIVE、DPS 34.8、10 冲击 + 10 爆炸、弹匣 4、备弹 120、换弹 2.0s、射击间隔 0.2、弹速 40、射程 90、击退 10、散布 8、售价 30；另有协同 The Void Corps、Duct Tape / Lich's Eye Bullets 交互与若干典故备注。
- Wiki 只是字段参考和内容来源：面板继续读当前游戏对象和原生协同表，不硬编码外部版本数值。Wiki 独有的交互/典故可通过 `noteKeys`/`noteTexts` 以物品 ID 补入，但本 PR 未替用户预填任何 Wiki 文本，避免把外部版本内容当成当前游戏事实。

## 独立只读审查（head `4e3d1ea4`）

独立代理只读复核后，确认以下口径**正确**，本 PR 保持原实现：

- 变体池平均：`ProjectileModule.GetCurrentProjectile` 每次只取一个变体（`ProjectileModule.cs:311-332`）。
- 蓄力周期：蓄力不能在冷却内累积（`Gun.cs:3989-3992`、`:4014`），所以 `1/(1/rate + charge)` 成立。
- 光束每秒语义：`BasicBeamController` 的 `damage × RateOfFire` 再乘 `DeltaTime`（`:829-834`、`:873`）。
- 爆炸单次结算：`ExplosionData.damage` 每次命中结算一次（`Exploder.cs:610-615`、`:695`），取平均不取和正确。
- 共享提示用引用相等是安全的（`NetPickup` 是 `sealed class`）；协同“已激活”双条件与 `PlayerStats` 一致。
- 旧 `dropinfo.json` 缺 `labels`/`classKeys`/`currencyKeys`/`noteKeys` 时全部回落内置值，无越界/空引用。

审查报出并已修（`80bcf59f`）：

- `ClipCapacity` 在 `numberOfShotsInClip <= 0` 时回退成总上限，卡片把同一数字写两遍且“弹匣”标签错误；无限弹时打印 `int.MaxValue`。现仅在有真实弹匣且非无限弹时显示。
- `SPECIAL`/`EXCLUDED` 的 `PurchasePrice` 命中原生 `GetBasePrice` 的 `default` 分支并 `Debug.LogError`；面板不再读这两类买价，只保留固定 3 金回收价。
- 多模块武器一次射击同时发射，伤害行改为合计（与 DPS 汇总一致），不再出现“伤害 3 / DPS 60”的自相矛盾。
- 面板高度未给详情区留最小空间，极矮窗口会出现 1px 视口；现在低于 chrome + 两行时不画卡片，chrome 间距与绘制侧统一为 2f。
- `CanUsePickupSharing` 在每帧 OnGUI 路径上解引用 `PrimaryPlayer`，已补 `player == null`。

审查列出但**未改**（保留为已知边界）：

- 多模块的弹速/射程/击退仍取模块 0；`ModulesAreTiers` 只可能来自序列化资源，无法在源码确认。
- 地面物品描述里的 `GameStatsManager` 旗帜（英雄猪/ Junkan 等）变化不进签名，可能显示旧文案直到重选。
- 手动 V 选中奖励台/商店时 F 不共享（`netPickupsByObject` 只登记地面掉落）——这是让“详情/描边/F”指向同一件的既定选择，不是缺陷。
- 图标缺图的“永久缓存”会把一次偶发渲染失败也记住，直到切换选择。

## 未验与边界

本轮整合已执行当前详情54/0、图标31/0、拾取来源25/0及11接线，完整483源/103警告/0错误；真实渲染方法切片与连续缺图缓存检查同时保留。仅离线，#954原0/4、本轮+0；行政关票不代实机。

- 后续窄修候选基于整合提交 `fce3d440`，正常合入 PR959 `cc82a696` 后处理 #955/#954 三处独立发现：Boss 去重按解析出的替身与 `part.source` 比较对象身份；正文新增 `ownerMine` 纯归属文案，旧 `ownerMineShared`/`ownerPendingShare` 仅在实时共享框消费；主动道具 `damageCooldown` 按 `PlayerItem.DidDamage` 的造成伤害量标为“所需伤害”，不带秒。新增用例使用实际 `BossChildPath`、实际归属文案方法和旧 JSON 反例。此候选未执行测试或编译，待独立执行与复核；前述 44/0 不适用于本候选。#955 0/2、#954 0/4（本轮均 +0），实机未验，未使用 WINDOW。

- 本轮没有启动游戏或运行真实 Unity GUI/字体像素验收；滚动手感、原生中文字体换行、各真实武器的最终展示、联机 F 实际副作用、协同段在实际中文字体下的换行均未验。离线桩不替代这些验证。
- 变体池平均是静态语义修正，未逐把武器实机核对；原生特殊控制器（连发、随机弹道、Duct Tape 等）仍不在基础估算内。
- 实现期间追加的夹具编译失败（缺 `ChargeTime`、静态/实例混用、缺常量）保留在开发过程，修正后才得到上述通过；不把开发期失败改写成原始问题，也不把合入或检查数量当实机通过。
- 未使用 WINDOW 双端配对；本票是本地 UI/数值和选中行为，无双端同刻证据。
