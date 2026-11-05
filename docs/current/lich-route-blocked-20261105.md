# 三阶段 Lich 的 guid/房间补齐，但路线被证明走不通（2026-11-05）

关联 [#97](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/97)、
[#98](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/98)、
[#99](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/99)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 一、补齐了之前标 UNVERIFIED 的资产数据（真实收获）

用 UnityPy 直读两个 bundle，拿到三阶段的 guid 与房间名：

| 票 | Boss | `AIActor.EnemyGuid` | 房间（`PrototypeDungeonRoom`） |
|---|---|---|---|
| #97 | `Lich` | `cd88c3ce60c442e9aa5b3904d31652bc` | `LichRoom01/02/03` |
| #98 | `Megalich` | `68a238ed6a82467ea85474c595c49c6e` | `LichRoom01` |
| #99 | `Infinilich` | `7c5d5f09911e49b78ae644d2b50ff3bf` | `LichRoom01` |

- guid 来源：`enemies_base_001` 里各 prefab 的 `AIActor` 组件字段
  （`Infinilich` 同时还有 `InfinilichIntroDoer`、`Megalich` 有 `GenericIntroDoer`，
  说明它们各自是独立 Boss 身体，不是同体换阶段）。
- 房间来源：`shared_auto_001` 里 `BossTable_06_Lich` 的
  `includedRooms.elements[0].room`（`GenericRoomTable` → `WeightedRoomCollection`，
  `weight=1.0`），其 pathID `-2338695688953118624` 解析为 `PrototypeDungeonRoom` 的 `LichRoom01`。
  同 bundle 另有 `LichRoom02/03`。

这三行已写进 `docs/current/boss-asset-table-20261025.md`。

## 二、路线被实测证伪：`tt_bullethell` 不是普通第 6 层

按 `GameManager.cs:962/980` 的映射，`FORGEGEON`→`HELLGEON`→floor 6，
我生成并跑了一套 `elevator-direct` 夹具（`boss-presentation-lich-room`）。

结果：

```
BOSS-FIXTURE READY native elevator floor 5 seconds=6.1
BOSS-FIXTURE transport=descend:warp-elevator result=no-elevator scanned=0
BOSS-FIXTURE FAIL INVALID(fixture:elevator-unavailable) detail=no-elevator scanned=0
```

停在**第 5 层**，找不到继续向下的电梯。

根因（源码）：

```csharp
decompiled/GameManager.cs:1645
  case PlayableCharacters.Gunslinger:
      IsGunslingerPast = true;
      DelayedLoadCustomLevel(delay, "tt_bullethell");
      break;
```

`tt_bullethell` 是 **Gunslinger 的 Past 场景**，不是可乘电梯到达的常规楼层。
三阶段 Lich 就在这个 Past 里。

⇒ `elevator-direct` 这条路线对 #97/#98/#99 **结构上不可达**，
与「seed 没选到」或「夹具参数不对」无关。

## 三、我删掉了那三套夹具

没有留下跑不通的夹具。删除理由写在提交里：
guid/房间名保留（真实资产数据），但夹具必须走 **Past 场景路线**
（像 #110 Hunter Past / #111 Convict Past 那样用 `routeKind=past-scene`），
不是电梯直达。

要新建这种夹具需要：Past 场景的进入条件（Gunslinger 通关前置）、
`scene=tt_bullethell` 的 route、以及三阶段之间的转换驱动。
这不是照模板生成能得到的。

## 四、顺带证伪的另一条：Blockner / Door Lord 也不适用电梯直达

同一个模板还试过两个目标，都在跑之前就被源码否掉了：

- **#103 Blockner**：`Blockner` 在 `decompiled/` 里**没有任何脚本**；
  它是 `BlocknerMiniboss_Table_01` 里的**随机小 Boss**，插进第 2 层普通房间，
  不进 `BossFloorData`。实测那扇 boss 门开到的是 `MeduziRoom01`。
  三套夹具（`boss-presentation-blockner-room`）已删。
- **#101 Door Lord**：走 `BossManager.OverrideBosses` 的
  `ChanceToOverride` 随机覆盖（`decompiled/BossManager.cs:46-52`），同样不保证出现。
  夹具已删。

## 五、边界

- 本轮**产品源码一行未改**。
- 三套跑不通的夹具已删除，提交里写明了删除理由；资产表数据保留。
- 这些是**路线能力的边界**，不是产品缺陷，也不构成 #97/#98/#99 的验收结果。
