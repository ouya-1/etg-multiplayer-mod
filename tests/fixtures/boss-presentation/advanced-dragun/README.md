# 高级枪龙 Advanced Dragun 表现夹具（#93，tests-only）

票面测试 ID：`boss-presentation/advanced-dragun-gold` + `boss-presentation/baby-dragun-associated`
instance：`boss-presentation-advanced-dragun`
驱动：`tests/RealPlayBossPresentationAdvancedDragun.cs` ｜ wrapper：`tests/test_boss_presentation_advanced_dragun_native.ps1`
离线复算：`tests/analyze_advanced_dragun.py`（`--self-test` 正负控在本目录 `golden/`）

## 判据来源（只读核对，不入库）

| 阶段 | 原生来源 | 产品通道 |
| --- | --- | --- |
| A 幼龙合体 | `decompiled/PlayerOrbital.cs:9-13/:21/:180-194`；`decompiled/PlayerOrbitalItem.cs:36-54/:56-76/:164-173`；`decompiled/PassiveItem.cs:233-309`；`decompiled/DraGunController.cs:249-263/:516-523`；`decompiled/BabyDragunController.cs:205-235`；`decompiled/AdvancedDraGunIntroDoer.cs:41-46/:74-104` | 只有 companion 环绕体可视化 `src/EtgMultiplayerCompanions.cs:598-664/:423-487/:1787-1887`；无 BecomeEnemy/Decouple/合体通道（`src` 无 `BabyDragun` 引用；`src/EtgMultiplayerMod.cs:2276-2281`） |
| B 金化换体 | `decompiled/DraGunNearDeathBehavior.cs:107-122`；`decompiled/DraGunController.cs:407-415/:474-524`；`decompiled/AIActor.cs:847-873`；`decompiled/DungeonPlaceableUtility.cs:41-45`；`decompiled/AdvancedDraGunIntroDoer.cs:39-122`；`decompiled/DragunCracktonMap.cs:87-154` | 新体出生/姿态/血条/镜头：`src/EtgMultiplayerMod.cs:2252-2348/:2350-2560`；`src/EtgMultiplayerWorld.cs:777-818`；0x70 `src/EtgMultiplayerBosses.cs:182-284/:427-561`；旧体移除 `src/EtgMultiplayerMod.cs:3741-3824`；**缺** 0xAD（`src/EtgMultiplayerBossChildren.cs:59-71`）与原生入场重播 |
| C 独立死亡 | `decompiled/AdvancedDraGunDeathController.cs:15-37/:39-205/:207-279` | **不在** DV 资格内（`src/EtgMultiplayerBossChildren.cs:73-77`）；手动演出白名单无 `AdvancedDraGunDeathController`（`src/EtgMultiplayerBossDeath.cs:32-49`）；客机只走通用回放（`src/EtgMultiplayerMod.cs:3800-3822`） |

## 收据契约

- 每端每 launch 一份 `advanced-dragun-evidence.json`（见 `receipt.schema.json`）＋每 case 一份 `receipts/receipt-<case>.json`。
- `cases.json` 列出每 case 的 A/B cells 与独立 rules；analyzer 从 cells **独立重算**，不照抄驱动 conclusions。
- `measurement` 必须等于 argv 的 `-etgm-projectile-observation`；缺 `-cin` 转发时一律 INVALID（#84 教训）。
- 三个 case 各自出 verdict：`baby`（幼龙合体）/ `gold`（金化换体）/ `death`（独立死亡），不用一个总判定带过。

## 未覆盖（原样发布，不折进通过）

- `UNCOVERED(product-gap:baby-dragun-merge-not-wired)`：`src/EtgMultiplayerMod.cs:2276-2281`；`src/EtgMultiplayerCompanions.cs:598-664`；`src/EtgMultiplayerBossChildren.cs:59-71`。
- `UNCOVERED(product-gap:advanced-dragun-children-not-mirrored)`：`src/EtgMultiplayerBossChildren.cs:59-71`。
- `UNCOVERED(product-gap:advanced-dragun-death-show-not-replayed)`：`src/EtgMultiplayerBossChildren.cs:73-77`；`src/EtgMultiplayerBossDeath.cs:32-49`；`src/EtgMultiplayerMod.cs:3800-3822`。
- `UNCOVERED(product-gap:client-boss-intro-gull-only)`：`src/EtgMultiplayerMod.cs:2473-2499`；`src/EtgMultiplayerBosses.cs:861-925`。
- `UNCOVERED(product-gap:companion-orbital-proxy-ondestroy-nre)`：`src/EtgMultiplayerCompanions.cs:1823` 在代理构建时销毁所有 MonoBehaviour（含 `PlayerOrbital`），代理未经 `Initialize`，`decompiled/PlayerOrbital.cs:327-335` 的 `OnDestroy` 解引用空 `m_owner` ⇒ 客机 `PlayerOrbital.OnDestroy` NRE（`B/player.log:1093-1096`）。
- `UNCOVERED(fixture:dragun-death-bridge-not-simulated)`：夹具补一个真实 `DraGunRoomPlaceable` 组件（`ConfigureOnPlacement(room)`）只为让原生协程索引 `[0]`（`decompiled/AdvancedDraGunIntroDoer.cs:63-72`；`decompiled/AdvancedDraGunDeathController.cs:145`），不造桥；`ExtendDeathBridge` 需要的 `MovingPlatform` 子物体不存在（`decompiled/DraGunRoomPlaceable.cs:95-101`），`DraGunKilled=true` 后的 bridge 步骤如实声明不可达。
- `UNCOVERED(fixture:dragun-room-placeables-absent)`：仅当房间仍无 placeable 时发布；此时 gold intro / death epilogue 判据 **fail-closed**（`fail-no-placeable` golden 对照），不静默 PASS。
- 动态缺口（只在观测确实缺席时发布）：`UNCOVERED(product-gap:advanced-dragun-swap-not-replicated)`、`UNCOVERED(product-gap:baby-dragun-orbital-not-replicated)`。
- `UNCOVERED(native-audio)`、`UNCOVERED(lighting-and-screenshake)`、`UNCOVERED(arena-trigger-route)`、`UNCOVERED(steam-four-peer)`。

## 离线门

```
python tests/analyze_advanced_dragun.py --self-test
pwsh -NoProfile -File tests/test_boss_presentation_advanced_dragun_native.ps1 -ProductPath <candidate>\EtgMultiplayerMod.dll -Out build/lane-93-a1/compile-1 -CompileOnly
pwsh -NoProfile -File tests/test_boss_presentation_advanced_dragun_native.ps1 -ProductPath <candidate>\EtgMultiplayerMod.dll -Out build/lane-93-a1/validate-1 -ValidateOnly
```
