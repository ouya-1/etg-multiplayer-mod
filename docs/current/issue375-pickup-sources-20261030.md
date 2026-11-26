# #375 靠近信息提示候选覆盖：#294 / #295 / #296

日期：2026-10-30（本机 UTC+8）
分支：`main`（本任务只做产品源码 + 离线测试 + 夹具；协议不动）

## 2026-11-27：复用多候选去重集合（#1868）

在 2.5 单位内有多个候选时，原实现每次扫描都新建来源 ID 集合。现在复用集合的容量，每次处理多候选前清空；只存整数，不持有房间或 Unity 对象。同一来源仍保留第一条观测；同一模板在两个展示位仍是两件。空/单候选不建内部数组，首次多候选或新峰值扩容仍可能分配。没有改枚举次序、排序、选择键、描边或共享。

.NET 10 x64 同一最终夹具、1,024 次交错重复 ID 扫描：修前保留 2,048 件，分配 172,032 B；修后保留数相同，分配 0 B。另测每轮 2,048 次：两件不同来源由 344,064→0 B，32 件不同来源为 2,686,976→0 B；空/单候选两版均为 0。实际比较、切换和选择方法均保留同距按 ID 排序、手动选中项在重排后仍跟随原展示位、消失后回自动最近。测的是预热后的列表填充和去重，不含原生房间枚举或整帧；房间表的 `AsReadOnly()` 包装也不在本修复范围。

桌面 CLR 现役来源夹具最终 29/29，另过 11 项接线；共享/丢枪输入 116/116；真实引用全编 642 源、0 错 48 警。首稿测试用 `List.AddRange` 填充时桌面测到 122,880 B，不算通过；改成生产同样的逐项 Add 后为 0。全编和共享夹具已清临时编译物；来源入口的两组工作树 build 输出非个人归属，未删。未实机、未用 WINDOW，不用性能局部结果更改 #375 及既有验收。

## 范围

三张子票同一根因：`CollectPickupHighlightCandidates` 只遍历
`StaticReferenceManager.AllDebris`、只用 `d.GetComponent<PickupObject>()` 取内容，
于是漏掉

| 子票 | 形态 | 为什么旧代码看不见 |
|---|---|---|
| #294 | 丢出去的枪 | `Gun.DropGun`（`decompiled/Gun.cs:2505-2555`）先 `SpawnProjectile("ThrownGunProjectile")`，再把枪 `parent` 到弹丸；`Projectile.BecomeDebris`（`decompiled/Projectile.cs:1558-1575`）给**弹丸**挂 `DebrisObject`。枪是子物体，同级 `GetComponent` 取不到。 |
| #295 | 奖励台 | 货在 `RewardPedestal.contents`，画面是私有字段 `m_itemDisplaySprite`（`decompiled/RewardPedestal.cs:301-311`），根本不进 `AllDebris`。 |
| #296 | 商店货位 | 货在 `ShopItemController.item`，展示是货位自己建的 sprite（`decompiled/ShopItemController.cs:16/130-190`），同样不进 `AllDebris`。 |

三张子票正文都写明了同一条约束：**内容身份与展示来源要分开**——奖励台/商店的
`contents`/`item` 是资料库模板，拿模板的 sprite 判可见性与位置会判错。

## 实现

新增 `src/EtgMultiplayerPickupSources.cs`（合并进 `EtgMultiplayerPlugin`）：

* `CollectGroundPickupCandidates` —— 地面，含 #294：父级碎片本身不是拾取物时看**直接子物体**
  上的 `PickupObject`；多个直接子拾取物算歧义，**不猜**（返回 null）。
* `CollectRoomPickupCandidates` —— #295 + #296 共用**一趟**遍历 `room.GetRoomInteractables()`。
  奖励台与商店货位都是 `RoomHandler.RegisterInteractable` 登记进这张表的
  （`decompiled/RewardPedestal.cs:181`、`decompiled/BaseShopController.cs:1011/1150`、
  `decompiled/ShopController.cs:226/282`、`decompiled/ShopSubsidiaryZone.cs:62`、
  `decompiled/MetaShopController.cs:394`）。
  **刻意不用 `room.GetComponentsAbsoluteInRoom<T>()`**：它是 `FindObjectsOfType<T>()` 全场景扫描
  （`decompiled/Dungeonator/RoomHandler.cs:1871-1880`），而这段每秒跑 20 次
  （`PickupHighlightScanInterval = 0.05f`）。
* `PickupHighlightDrawn` / `PickupHighlightSameRoom` / `AddPickupHighlightCandidate` / `DedupePickupHighlightCandidates`
  —— 三条来源**共用同一套**可见性（renderer `enabled` + `color.a > 0.01`）、同房间、
  2.5f 半径、最近优先 + InstanceID 稳定序。三处都只读。

候选结构（`src/EtgMultiplayerPickupHighlight.cs`）从 `{pickup, distanceSquared, instanceId}`
扩成 `{pickup, sprite, native, distanceSquared, instanceId}`：

* `pickup` —— 内容（名称/品质/说明/图标），奖励台/商店取的是 `contents`/`item`；
* `sprite` —— **这一处真正画出来的**那一个：地面=物件自己、奖励台=`m_itemDisplaySprite`、
  商店=货位 sprite。描边挂它、面板判可见性判它、距离用它的 `WorldCenter`；
* `native` —— 原生 1f 自亮描边所操作的可交互对象（地面=物件/奖励台=台子/商店=货位），
  退出时"原生此刻还想点亮"必须问它，否则会把原生刚写的白盖回黑；
* `instanceId` —— **候选身份**（地面=碎片、奖励台=台子、商店=货位）。同一件内容模板摆在两处是两件候选。

连带改动：`SyncPickupOutline` 用 `candidateId` 判"选中变了没"（不是内容模板）、
`BeginPickupHighlight` 挂 `candidate.sprite`、`PickupOutlineNativeLit` 改吃 `(interactable, sprite)`、
`src/EtgMultiplayerDropInfoPanel.cs` 的"当帧消失"判据改成判 `candidate.sprite`。

窗口行新增读数（`srcGround/srcPedestal/srcShop/hitPedestal/hitShop/hitChildGun`），
`candidates=` 改为去重后的条数（原先用入列次数，去重后两者不再相等）。

## 离线证据

`tests/test_pickup_sources.ps1` 编译**真源** `src/EtgMultiplayerPickupSources.cs`
（替身只提供它真正调用的成员：`DebrisObject`/`PickupObject`/`RewardPedestal`/`ShopItemController`/
`RoomHandler`/`AccessTools`），25 条行为检查全绿，覆盖：地面正常/禁用 renderer/透明/超半径/异房间/
非拾取残渣/货币排除、#294 子级枪（正常/禁用/歧义不猜）、奖励台（正常/已领/未摆出/透明/超半径）、
商店（正常/已售/超半径/无货）、去重（同一处两条来源合一、同一模板两处不合并）、
候选记的是展示 sprite 与台子身份。

```
PICKUP-SOURCES checks=25 failures=0
```

接线与只读检查（同一脚本）：`CollectGroundPickupCandidates(` / `CollectRoomPickupCandidates(` /
`DedupePickupHighlightCandidates(` 各恰好一次；`src/EtgMultiplayerPickupSources.cs` 内不含
`.IsVisible =` / `.enabled =` / `pickedUp =` / `Acquired =` / `.Interact(` / `GivePrefabToPlayer` /
`CurrentPrice =` / `OverridePrice =` —— 12 条。

产品构建：`build_and_run.ps1 -BuildOnly` → `BUILD-OK NOT-DEPLOYED`。

顺带修掉两条**本来就红**的门：

* `tests/test_pickup_sweep_options.ps1` 钉死了 `Revision = 140`；协议已按 #369/#370/#371 升到 147，
  这条断言长期为红。改为只钉"`public const byte Revision =` 声明还在"，数值一致性交给
  `tests/test_protocol_revision_sync.ps1` 与 `tests/test_version_badge.ps1`。
  （改前改后都在 HEAD 上复现过：`git stash` 验证过它与我本轮改动无关。）
* `docs/current/DIAGNOSTIC_LOG_FETCH_PROMPT.md` 里的会话 tag 前缀还是 `H145-`/`C145-`、
  "当前 `145`"，`test_protocol_revision_sync.ps1` 的 V8 因此一直红。改成 147。

## 实机证据（授权：docs/current/NATIVE_TEST_AUTHORIZATION.md）

候选身份（`build/goal-20261030/issue375/native-375-rounds.json`）：
`productUnchanged=true`；`recompiledByHarness` 只有夹具自己那份 `EtgDropInfoVisual.dll`
（每次启动 csc 重编，输出不确定）——产品源码与产品 DLL 前后逐字节一致。
产品 DLL sha256 `167ef086b4ebee30200f34d075fd020419269736cd7fb7b9db63057ef3da6b9b`（`multiplayer_mod/build/EtgMultiplayerMod.dll` 与
`BepInEx/plugins/EtgMultiplayerMod.dll` 相同）。

场景：**前厅**（`room=Gungeon_Foyer`, `sessionStarted=False`, 1920x1080 hudScale=1.0000）。
这不是降级凑数，而是这一段逻辑的产品事实：

* 候选扫描的闸门只看 `dungeon`/`IsLoadingLevel`/`IsPaused`/玩家/`CurrentRoom`
  （`src/EtgMultiplayerPickupHighlight.cs:205-215`），**不读 `sessionStarted`**；
* 单进程下按不出联机出发：`FoyerLobbyRules.CanStart` 要求大厅 ≥2 名成员
  （`src/EtgMultiplayerLobbyRules.cs:58-64`），实测两轮 `t=97.7 FAIL floor not ready`；
* 夹具自己调原生 `LoadNextLevel()` 也会被宿主换层入口挡在没有会话的那一侧
  （`src/EtgMultiplayerFloors.cs:380-392`）。
* 前厅本身就是一个 `RoomHandler`，四条路径（地面/#294/#295/#296）用的原生入口一个不少。

| 轮 | 来源 | 夹具造了什么 | 产品窗口行 | 卡片 |
|---|---|---|---|---|
| 375a | 奖励台 | `RewardPedestal.Spawn` + `ForceConfiguration`，`contents=MetalSkin(64)`，台上展示在 `34.97,22.03`，模板在 `0.34,0.53` | `srcPedestal=1 hitPedestal=1 candidates=2 sel=[0:MetalSkin@1.06;1:Ammo_Pickup@4.79]` | `rowName=Potion of Lead Skin rowQuality=D rowSub=I'm Invincible!… outline=on` |
| 375b | 商店货位 | 货位 + `ShopItemController.item=MetalSkin(64)` + 自己的 sprite，`IsRegistered=True` | `srcShop=1 hitShop=1 candidates=1 sel=[0:MetalSkin@1.03]` | `rowName=Potion of Lead Skin rowQuality=D` |
| 375c | 丢出的枪 | 原生 `Gun.DropGun`：`debris=ThrownGunProjectile(Clone) self=- child=Dart_Gun(24)` | `srcGround=1 hitChildGun=1 candidates=1 sel=[0:Dart_Gun@5.58]` | `rowName=Dart Gun rowQuality=特殊 rowSub=风格 半自动的 · Sticky` |
| 375d | 地面（回归） | `LootEngine.SpawnItem` 非枪拾取物 | `candidates=2`（本地有第二件） | `rowName=Potion of Lead Skin rowQuality=D`，A/B/C/D 四段文案流程全过 |
| 375e | 地面枪（回归，#294 形态） | `LootEngine.SpawnItem` 一把枪 → 原生内部走 `DropGun` | `candidates=2` | `rowName=Magnum rowQuality=B rowSub=风格 半自动的 · 5 Shots Or 6?` |

三条新来源共同观察到的行为：

* **选中就是本票那一件**：候选清单顺序 = 产品自己的最近优先，`sel[0]` 与卡片同名；
* **换目标会还回去、走开会清掉**：每轮 `SOURCE-LEFT` 都 `candidates=0 sel=[] row=cleared`；
* **只读**：`hitPedestal/hitShop/hitChildGun` 与 `srcXxx` 只加计数，不写游戏状态；
* 奖励台那轮卡片显示的是 `MetalSkin` 的**显示名**（Potion of Lead Skin），不是台子名，
  也不是模板位置——这正是 #295 要求的"内容身份与展示来源分开"。

每一轮的完整报告、截图与 `player.log` 在 `build/goal-20261030/issue375/native-375-{a..e}/`
（夹具报告 `report-375x.log`、PNG `pedestal/shop/thrown-375x.png` 等）。

## 验收边界（如实记录）

* 本轮只在**单进程前厅**里跑。真双端的"主机/客机各自靠近"没有在本轮重跑：候选层是纯本端只读表现
  （不读网络表、不广播），客机侧同一函数同一套输入，但**没有本轮的双端观察**，不当作已验证。
* `srcGround` 在两轮地面回归里分别是 2/2，`debris=` 是 `AllDebris.Count`（9 / 7），
  只说明这一帧扫过多少碎片，不说明画面对不对；画面结论只取"卡片 + 描边 + `applied=`"三项同时成立。
* 描边颜色读数是 `1.00,1.00,1.00,1.00 cutoff=0.00`：这是产品写的白。奖励台/商店的"展示 sprite"
  是货位自己建的，原生 `OnEnteredRange` 操作的是同一个 sprite，所以 `nativeLit` 仍按台子/货位判。
* `PICKUP-HIGHLIGHT win=` 行里 `reassert=` 逐帧增长属于既有设计（每帧重写颜色保证收敛），
  不是本轮新增。

## 2026-10-31 续：三条缺口补齐（已领取 / 售罄 / V 切换 / 同场邻件）

产品源码未改；只补夹具能力并重跑。五轮（前厅单进程，`build/native-375f-*`）：

| 来源 | 取走前的卡片 | 原生取走 | 下一帧的台上/货位 | 之后 |
|---|---|---|---|---|
| 奖励台（已领取） | `rowName=Potion of Lead Skin rowQuality=D candidates=2 selectedName=Potion of Lead Skin(64)` | `RewardPedestal.DoPickup`（`decompiled/RewardPedestal.cs:321`） | `display=destroyed pickedUp=True` | `srcPedestal=0 hitPedestal=0 candidates=1 row=cleared` |
| 商店（售罄） | `rowName=Potion of Lead Skin candidates=2 selectedName=Potion of Lead Skin(64)` | `ShopItemController.ForceOutOfStock`（`:699`） | `acquired=True sprite=alive go=alive` | `srcShop=0 hitShop=0 candidates=1 row=cleared` |

V 切换（`SOURCE-CYCLE-PICK` 与 `SOURCE-CYCLE` 同刻读）：

| 来源 | 切换前 | 切换后 | 一致性 |
|---|---|---|---|
| 奖励台 | `rowName=Potion of Lead Skin / D`，`sel=[0:MetalSkin@1.06;1:KeyBullet@5.49]` | `rowName=Key / 普通`，`selection=1 manual=True selectedId=-45838` | `outlineId=-45838 == selectedId`、`rowId=67 == KeyBullet.PickupObjectId`、`cycles=1` |
| 商店 | `rowName=Potion of Lead Skin / D`，`sel=[0:MetalSkin@1.03;1:SmallHeart@4.43]` | `rowName=Half Heart / 普通`，`selection=1 manual=True` | 同上；`cycles=1` |
| 走开再回来 | — | — | `SOURCE-BACK` 自动回到最近那件（`selection` 回 0、卡片回 `Potion of Lead Skin`） |

### 两个夹具坑（都不是产品缺陷）

1. **销毁必须下一帧读**。`UnityEngine.Object.Destroy` 帧末生效，同一帧读永远是 `alive`——前几轮
   `display=alive` 就是这么来的。判据用 `UnityEngine.Object` 的 `==`（查 `m_CachedPtr`），
   `ReferenceEquals` 只能回答"字段是不是托管 null"。
2. **切换键注入按帧号，不按调用次数**。布尔 + 两帧 arm → 产品数成按了两下（`cycles=2`，正好转一圈
   回到原位，看起来像没切换）；一次性计数 → 同一帧里游戏自己的输入代码先把那一次问走了，产品读到的
   仍是"没按"（`cycles=0`）。按 `Time.frameCount` 注入后 `cycles=1` 且卡片真的换了。

### 试过并放弃的两条邻件路径

* `LootEngine.SpawnItem(Gun)`：枪分支会变成真实丢枪碎片，落点偏 0.4 单位、随后被 2.5f 内的玩家捡走。
* 前厅无会话时 `GivePrefabToPlayer` 后 `inInventory=False`：`GivePrefabToPlayer` 自己再 Instantiate
  一份（`decompiled/LootEngine.cs:432`），前厅里这份不会被收进 `passiveItems`，`DropPassiveItem`
  无物可丢。

### 双端「主机、客机各自靠近」

`tests/RealPlayPickupSweep.cs` 已加只读出口 `PICKUP-HIGHLIGHT-SWEEP <phase> role=… scans=…
srcGround=… srcPedestal=… srcShop=… hitChildGun=… candidates=… selection=… manual=… selected=…`，
在每次 2p 扫描的 `window` / `settle` / `proximity` 三个阶段各写一行（不参与 #239 任何判定）。
### 双端（`build/native-375p-2p`，第 3 次跑通）

同一件东西**两端各自**都进了候选并成为选中项：

```
A（主机）proximity srcGround=1 candidates=1 selection=0 selected=Scope(Clone)(Clone)(102)
B（客机）proximity srcGround=1 candidates=1 selection=0 selected=Scope(Clone)(102)
```

这条读数不是白来的，中间三段各自是夹具缺陷、不是产品缺陷（都写进 `tests/RealPlayPickupSweep.cs` 注释）：

1. **裸 `LootEngine.SpawnItem` 客机收不到**：产品只在 `Gun.DropGun` / `DropPassiveItem` / `DropActiveItem`
   上装 `ObserveLocalDrop`，那种"旁路生成"不在同步通道上（客机 `PICKUP-RX` 一条都没有）。
2. **丢弃出来的东西默认是私有的**：主机侧登记成 `Ground pickup 1 owner=<host guid>`，客机看不到；
   要按一次原生共享键（`F`）才会 `RequestPickupSharing` 发出 0x51 副本。夹具按
   `FourPlayerEquipmentChecks.cs:42` 的同一手法拦 `ReadShareKey` 注入一次按下。
3. **按早了等于没按**：产品要先把它登记成私有地面拾取物（`NearestPrivatePickup` 才不是 null）。
   实测丢弃后 0.4 s 仍是 `nearest=no`，定长等待不够，改成等到 `nearest=yes(1)` 再按。

另一条边界：这一阶段**必须放在 #239 的 settle 之后**。放到 AC1 窗口之前会把「客机原地不动」破坏，
`pickup-sweep` 的失败条目从 1 条涨到 8 / 13 条（`native-375k` / `native-375l`）。现在的位置不影响任何
#239 判定：`native-375p` 的判定与基线完全相同，仍只有既有的 `ac1-direction covered=1/2`
（币 2 `neverReachedClient`，与 #375 无关，已单独如实记 FAIL）。

**三张子票仍不勾**：#294 的「普通主动/被动道具无回归」在 2p 轮里没有单独取证，
#295/#296 的「主机、客机各自靠近」现在还只有 `srcGround` 这一条来源的同场读数——
奖励台/商店在双端里没有布置。单进程侧的四条判据（进候选 / 卡片一致 / V 切换 / 走开或取走清除）已齐。

## 2026-10-31 续二：双端四种来源全部取证（`build/native-376p-2p`）

这一轮把「主机、客机**各自**靠近」从一种来源扩到四种，并且让每段的**内容各不相同**，
于是 `row=<pickupId>/<名称>/<品质>` 能直接指认"选中的是不是这一段摆的东西"。

| 段 | 主机 | 客机 |
|---|---|---|
| 地面（被动道具） | `row=102/瞄准镜/D` | `row=102/瞄准镜/D` |
| 奖励台（#295） | `row=110/魔术糖/A` | `row=110/魔术糖/A` |
| 商店货位（#296） | `row=111/重子弹/C` | `row=111/重子弹/C` |
| 丢枪（#294） | `row=1/温彻斯特霰弹枪/C` | `row=1/温彻斯特霰弹枪/C` |

四段都同时满足：`candidates≥1`、`selection=0`（最近优先）、卡片行 = 选中项的 `pickupId`。

### 这一轮修掉的夹具缺陷（全部是读数问题，不是产品问题）

1. **三种来源原本摆了同一件 `Scope(102)`**：三段的 `row` 一模一样，等于没有读数。改成按 `PickupObjectId`
   升序取第 0/1/2 件被动道具，卡片才分得清。
2. **主机销毁会广播成 0x53，把客机那份副本一起清掉**：主机先收走，客机这一段的读数就是
   `candidates=0`。每段结束时加 barrier，两端都读完再收。
3. **`RewardPedestal.Spawn` 不会自己注册进 `room.GetRoomInteractables()`**
   （`HandleSpawnBehavior` 里的 `m_room.RegisterInteractable(this)` 不在 `Spawn` 路径上）：
   两端 `registered=False inRoomList=0`，产品自然 `srcPedestal=0`。夹具补一次 `RegisterInteractable`
   并把这行诊断留在报告里。**这是夹具事实，不是产品缺陷**——原生台子是在房间生成时走
   `ConfigureOnPlacement` 注册的，不是这条 `Spawn` 重载。
4. **丢枪先要给一把"非开局"的枪**：`CanActuallyBeDropped` 对 `startingGunIds` 返回
   `!PreventStartingOwnerFromDropping`（`decompiled/PickupObject.cs:114-140`），前厅那把 `Knav3` 丢不掉
   （`droppable=False`）。改成先用原生 `GivePrefabToPlayer` 给一把普通枪。
5. **共享键发布的是"最近那件私有物"**：要确认最近的就是这把枪，否则按下去发布的是别人（客机 `hitChildGun=0`）。
6. **奖励台的 `SpawnsTertiarySet` 默认 true**（`decompiled/RewardPedestal.cs:27`），会顺带撒一组钱；
   实测那枚 50 币直接让 #239 的币数断言从 2 变 3。夹具摆台子时关掉它。

### 仍然不取的一条

#294 里的「货币仍直接吸取且不出现货币信息卡」**本轮没有在双端取证**。试过让客机站在一枚活币旁 1.2f
读 `nearCoins` 与候选数，两次都把 #239 自己的断言弄红（客机顺手把这枚币捡走，`claimAccepted` 2→3）。
"证明币在附近却不进候选"与"币被客机全部吸走"在同一窗里互斥，不能靠调站位同时满足。
`PickupHighlightIncludeCurrency = false` 与离线检查仍覆盖这条，但没有本轮的原生读数。

### #239 判定未受影响

`native-376p-2p` 的 `pickup-sweep` 判定与基线完全相同：仍只有既有的
`ac1-direction covered=1/2`（币 2 `neverReachedClient`，与 #375 无关）。
