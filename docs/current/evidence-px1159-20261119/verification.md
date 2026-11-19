# #1159 离线验证

2026-11-19，基线 `7d132589`。当前版 runner：`tests/test_player_explosion_damage_temp.ps1`。

| 项 | 结果 |
|---|---|
| 当前版 | `PLAYER_EXPLOSION cases=24 failures=0 errors=0 nativeUnity=false`，exit 0 |
| 固定基线 `2fe41037` | 16 个精确指定失败（含新增 `matter-antimatter-source`），8 个通过，0 error；runner 判 `EXPECTED_PRODUCT_REGRESSION` |
| 产品编译 | 532 源、63 PNG、18 引用、0 错误、102 警告（`tools/build_review_candidate.ps1 -Target Product`），候选未保留、未部署 |
| 新增正控 | 反物质/正物质两向、`DieInAir` 后来源仍有效、flag 4、12 点伤害 |
| 新增负控 | 非本地 Owner、null Owner 均不产生 `0x20` 请求 |

边界：`Exploder.Explode`/`HandleExplosion`、产品 source transpiler、实际 `BeforeEnemyDamage`/`QueueEnemyHit`/ACK 路径在 CLR 夹具执行；Unity 对象、调度、HealthHaver 本体、物理传输、真实双端未验。未用 WINDOW；不把离线结果当作实机或像素验收。
