# #375 靠近信息提示候选覆盖：#294 / #295 / #296

日期：2026-10-30（本机 UTC+8）
分支：`main`（本任务只做产品源码 + 离线测试 + 夹具；协议不动）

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
