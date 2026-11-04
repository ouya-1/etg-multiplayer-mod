# #93 真实门路线打到的是普通 DraGun，不是 Advanced Dragun（2026-11-05）

关联 [#93](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/93)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

本轮在 #91 收口后按普查顺序做 #93（金化换体是核心）。`-ValidateOnly` 通过，
开了一个真实门路线的原生窗口。**结论：这条路线触不到 Advanced Dragun。**

## 一、窗口

`native93-20261105`，wrapper `tests/test_boss_presentation_advanced_dragun_native.ps1`
（`-Seconds 180 -Repeats 2 -LaunchGame`），两个真实 `EtG.exe`。
wrapper 报 `INVALID(fixture-exit:1)`、`repeatsRun=1`。

## 二、读数：打的是普通枪龙

收据 `native-r1/{A,B}/projectile-instance.json` 的 `routeSteps` 两步都在同一房间：

```
index 0  kind=elevator   floor=5 tileset=FORGEGEON roomName=DraGunRoom01
         bossGuid=465da2bb086a4a88a803f79fe3a27677  dungeonSha=539348B5
index 1  kind=boss-door  ...
```

`465da2bb086a4a88a803f79fe3a27677` 是**普通 DraGun**。

`roomEntry.observation`：

```
N1  normalBodySeen=1  convertedBaby=0  advancedClip=MISSING(field-absent)  samples=356
N2  advancedSeen=0    oldBodyGone=0    crackChar=MISSING  crackAmount=MISSING  advancedIntroEnded=0
N3  advancedDeathPresent=0  advancedAlive=0  deathClip=MISSING  deathView=0
N4  advancedRetired=0  clientSeen=0  clientBodyOnFrames=0  clientChildrenParts=0
N5  clientBodySeen=0  clientRetired=0  hostSeen=1
notes: samples=356 hostSeen=1 clientSeen=0 introSeen=1 introStart=7310 introEnd=9815 clientPhases=0
```

`normalBodySeen=1` 与 `advancedSeen=0` 一起读就是：**普通体在、高级体从未出现**。
所以 N2 金化、N3 换体/高级死亡、N4 高级退场、N5 客机侧全部无从判定。

## 三、为什么这条路线到不了

`docs/current/issue93-advanced-dragun-plan-20261024.md:15-16` 写明换体链是
「幼龙合体 → 变敌 → 被**金化流程**消费 → 高级入场 baby 替身」与
「普通体 → **Spawn 高级体** → 销毁旧体」，需要真实物品与 `MaybeConvertToGold`
这类原生入口。

而 `elevator-direct` 这条路线的 `routePlan` 是
`{kind: elevator-direct, bossDoorStep: 1, gatherRequired: true, saveAdvance: false,
multiActor: false, bossGuids: []}` —— **`bossGuids` 为空**，它只是把两端送到
第 5 层的 Boss 门并集合并击杀，不驱动金化。

## 四、另一个既有断裂（不是本轮引入）

`tests/analyze_advanced_dragun.py` 期望
`native/{A,B}/advanced-dragun-evidence.json` + `receipts/receipt-<case>.json`
（由已标记 **retired** 的 `tests/RealPlayBossPresentationAdvancedDragun.cs:1761` 写出），
而 wrapper 跑的 `tests/fixtures/boss-presentation-advanced-dragun-room/RealPlayBossPresentationAdvancedDragun.cs`
（9.9KB 观测 harness）**不写这些文件**。

⇒ 这条 wrapper 与其分析器之间目前对不上：分析器报 8 条 `INVALID`
（全是 `missing evidence` / `no A cells` / `no B cells`），
而那并不代表产品失败——它代表**产出契约不匹配**。

本轮未改这条断裂（属于该票自己的夹具工作），只如实记录。

## 五、边界

- 本窗口**没有**产生任何 Advanced Dragun 表现读数，因此不能勾 N1–N5 任何一格。
- 不据此断言「产品没实现换体」——换体在那个房间根本没发生，产品没有机会表现。
- 结论只对 `elevator-direct` 路线成立；`bossGuids` 为空的路线不能驱动金化。
- 步进所需的入口能力（真实物品 → `MaybeConvertToGold` → 高级体 Spawn）
  与 #95 的 route v3 需求同族。
