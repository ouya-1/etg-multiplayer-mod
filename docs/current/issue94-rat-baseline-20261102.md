# #94 Resourceful Rat 原生双端基线（2026-11-02）

## 窗口

`build/real-play-20261102-rat-r1`，`tests/test_boss_presentation_rat_native.ps1`，
候选 `local/issue4-20261102-212820669-9df49af2/EtgMultiplayerMod.dll`。

`result.json status=PASS`，`rat-analysis.json verdict=PASS`、`problems=[]`、
cases `dialogue=PASS` / `burrow=PASS` / `mech-transition=SKIPPED`。

## 不勾 #94 的理由：三条真实 `product-gap`

`rat-analysis.json` 的 `uncovered` 里有三条是产品缺口，不是夹具限制：

1. **`product-gap:client-boss-intro-gull-only`** — 客机入场根精灵只对 Gatling Gull 放开
   （`src/EtgMultiplayerBosses.cs:193-200` / `:588`）。鼠王的客机入场根精灵因此不画。
2. **`product-gap:rat-intro-dialogue`** — 0x70 只发 Boss 状态
   （`src/EtgMultiplayerBosses.cs:182-285`），没有 TextBox；客机副本组件全冻结
   （`src/EtgMultiplayerMod.cs:2473-2498`），客机不跑鼠王入场。
   实测 `client textboxMax=0`（阳性对照 `seen=True max=1`，说明量具本身有效）。
3. **`product-gap:rat-burrow-death-show`** — 死亡当帧 `IsDead` 即移出 0x10 快照 alive 表
   （`src/EtgMultiplayerMod.cs:3298-3303`），手动死亡演出白名单不含
   `ResourcefulRatDeathController`（`src/EtgMultiplayerBossDeath.cs:32-49`；`:3314`）。
   客机实测 `ratGoneFrame=3143`、`lastClip=-`，没有 move/dodge/pitfall 重放。

另有一条夹具侧的 `client-boss-intro-gull-only` 同源缺口，以及若干 arena/资源限制
（无原生格栅 prefab、无 PIT 格、单房间 staged），这些是如实记录的边界，不冒充通过。

## 判据

票面「通过，须同时满足」要求三维度（对白、钻地、机甲衔接）都成立且**无产品缺口**。
`mech-transition=SKIPPED` 本身已是未覆盖。所以不勾。

## 下一步

三条 gap 分别需要：把客机入场根精灵从「只 Gull」放开到按 Boss 判定；给 0x70 加对白文本通道；
把鼠王死亡演出加进手动死亡白名单。三者都是通道级改动，需要各自的原生窗口复验，
不在本轮做。

## 未使用 WINDOW

读数来自同一窗口内的实测与 `rat-analysis.json`，没有跨序号/跨时间窗口配对。
