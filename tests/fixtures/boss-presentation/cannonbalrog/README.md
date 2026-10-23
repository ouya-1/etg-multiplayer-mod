# #86 Cannonbalrog 表现夹具（cannonbalrog-normal）

票：[#86 Boss表现] 加农巴尔罗格 Cannonbalrog：三类烟雾、黑房与眼睛。独立测试 ID：`boss-presentation/cannonbalrog-normal`。
本目录只放本票的夹具数据：case 表、收据契约、分析器正负控 golden；不复制产品源码，不伪造弹体/粒子。

## 一窗

`tests/test_boss_presentation_cannonbalrog_native.ps1` 一次调用 = 一个窗口；一个窗口内 `-Repeats` 次独立 launch（默认 2）。
每次 launch 两端（A=authority，B=client）同一 argv、同一 fixture arena、同一观察窗；4 个 case 顺序执行：
`intro`（入场，三类烟雾之 intro/main 坡道与 trail 静默）→ `combat`（main+trail 烟雾与两枚独立眼睛）→
`mergo`（Mergo 黑房开始/恢复、显隐、room smoke）→ `clear`（真实死亡与清房后不遗留黑房）。

## 判据来源

- 三类烟雾：`decompiled/GiantPowderSkullIntroDoer.cs:77-100`（main 0→base 坡道）、`:74/:86`（trail 只在 EndIntro 后启用）、
  `decompiled/PowderSkullParticleController.cs:35-54`（main 随身体、trail 随朝向八分角）、
  `decompiled/GiantPowderSkullMergoBehavior.cs:246-293`（room smoke 只在 Mergo）。产品通道 0xBD。
- 黑房：`decompiled/GiantPowderSkullMergoBehavior.cs:92`（BecomeTerrifyingDarkRoom）、`:124-127`（隐藏身体 + room smoke）、
  `:130-165/:191/:208`（恢复）；产品通道 0xB8 + 0x70 bit2 + RoomDarkness 清房兜底。
- 眼睛：`src/EtgMultiplayerBossChildren.cs:168-190` 只镜像 `left eye`/`right eye`；`:429-430` 发布可见位。
- 产品缺口（不改 src，只登记）：`UNCOVERED(product-gap:client-boss-intro-gull-only)`（`src/EtgMultiplayerBosses.cs:199-233,:588,:791`）。

## 离线门

```
pwsh -NoProfile -File tests/test_boss_presentation_cannonbalrog_native.ps1 -ProductPath <dll> -Out build/<fresh> -ValidateOnly
pwsh -NoProfile -File tests/test_boss_presentation_cannonbalrog_native.ps1 -ProductPath <dll> -Out build/<fresh> -CompileOnly
python tests/analyze_cannonbalrog_receipts.py --self-test
```

分析器正负控在 `golden/`：pass(clear) / fail-blackroom(mergo) / fail-smoke(combat) / invalid-missing(combat)。
夹具血量只走上限 100、掉血不补的唯一入口，teardown 由共享夹具恢复；原生只由 prometheus 执行。
