# #78 旧王 Old King：定位结论（lane 78-a1，base 302f7c0）

> 本文件是**定位记录**，不是验收通过、不是票面评论。productAcceptance=false。

## 1. 三段判定

| 层 | 判定 | 证据 |
|---|---|---|
| 夹具实现 | **缺口存在 → 写代码（tests-only）** | main(302f7c0) 无任何旧王夹具：`tests/` 无 `*OldKing*`、`tests/fixtures/boss-presentation/` 不存在；票面测试 ID `boss-presentation/old-king-abbey` 仍为 `planned_not_implemented`（`docs/current/boss-presentation-discovery-20261016.md:163`） |
| 产品通道 | **缺口存在 1 处，跨 Boss 共性，本 lane 不改 src** | 客机入场根精灵/入场相位只对 Gatling Gull 放开：采集端 `src/EtgMultiplayerBosses.cs:199-233`（bit3 只在 `gull != null` 置位，introSprite/introPosition/introHeight/introGun 只在 Gull 分支写）、绘制端 `:588`、相位端 `:791` 同一门 |
| 原生证据 | **缺口存在 → 1 个窗** | 旧王无任何 N1/N2/N4/N5 收据 |

结论：**不是「仅缺原生证据」**，故不回 NEEDS-NATIVE；按实现缺口推进，且只写 tests（含 5 处申请批准的共享登记）。

## 2. 产品通道盘点（读码，302f7c0）

- 0x70 Boss 帧：采集 `src/EtgMultiplayerBosses.cs:193-260`；客机入场 begin/镜头/portrait/bar `:520-561`。
- C 通道（Boss 子精灵 0xAD）：白名单是**组件判定** `actor.GetComponent<BulletKingIntroDoer>() != null`（`src/EtgMultiplayerBossChildren.cs:61-66`）⇒ 旧王自带该组件即纳入。
- D 通道（手动死亡演出）：白名单是**组件名判定** `GetComponent("BulletKingDeathController") != null`（`src/EtgMultiplayerBossDeath.cs:39-48`）⇒ 旧王纳入。
- 客机 boss 帧计数 `bossRxAccepted/bossRxStale/bossRxInvalid`（`src/EtgMultiplayerBosses.cs:56,82,290,334,346`）与 `bossIntroSprites/bossIntroGuns/bossIntroPhaseSeen/bossDeathShows/bossChildrenFrames` 均在主树存在 ⇒ 历史驱动用反射读产品计数的写法仍有效。
- 0x75/0x76 集结：`src/EtgMultiplayerBossAssembly.cs:13-15`（旧王 N1 入场是否走集结影响口径，已在计划 watch_files 列出）。

## 3. 客机 Gull 专属门（不裁决，按 UNCOVERED 记录）

```
src/EtgMultiplayerBosses.cs:199  frame.flags = (byte)((running?1:0) | ... | (gull != null ? 8 : 0));
src/EtgMultiplayerBosses.cs:588  if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }
src/EtgMultiplayerBosses.cs:791  if ((frame.flags & 9) != 9) { bossIntroPhaseSeen.Remove(frame.id); return; }
```

⇒ 除 Gull 外所有 Boss（含旧王）客机不播入场根精灵、不发布入场相位。历史 N 轮已把「产品放开 or 夹具不期待」记为**未定**
（`docs/current/GOAL_TICKET_ROUND_20261018N-boss-client-path.md`）。本 lane 处置：
- 夹具**不**对这两格断言，写 `UNCOVERED(product-gap:client-boss-intro-gull-only)` + 上述 file:line；
- 不改 src；由 sisyphus 上报 Lead/用户决定是否另开产品改动。

## 4. 历史实现（只读参考，不入库）

本地分支 `w7w17`：`61f1a37` → `38685f5` → `85d212e` → `236fcfc` → `9810b51`，含
`tests/BossIntroOldKingInstance.cs`（2408 行）、`tests/projectile-instances/bossintro-oldking.json`、
`tests/test_bossintro_oldking_native.ps1` 与 3 处登记。上一版被判「退回修正」（L 轮 barrier 落在 A-only、
N 轮客机整场 0 观测），后续 4 个修正提交已把这些修掉；本 lane 移植时另外按 #314 改血量口径、
按 §3 改客机两格、加 case/repeats/收据。

## 5. 本 lane 不做什么

- 不改 `src/**`；不裁决 §3 的语义分歧；不动别人的夹具子目录；
- 不跑游戏/原生（只有 prometheus）；不写票面、不改标签、不碰 Gitea 凭据；
- 不把「夹具跑通」当产品通过；票面 U 格不造断言。
