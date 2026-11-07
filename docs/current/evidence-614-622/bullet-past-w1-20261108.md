# Bullet Past 窗口 w1：夹具 GUID 字段用错，被守卫当场证伪（2026-11-08）

## 一句话结论

新夹具的第一个原生窗口**没有进入战斗**：`INVALID(fixture:past-boss-not-found)
detail=exact GUID 1ffc5cf829894f0dbb7f7c0ec9785af7 not present; Agunim fallback is forbidden`。
原因是夹具用了 `EncounterTrackable.m_encounterGuid`（图鉴 GUID）当作 boss 身份，
而运行时匹配的是 `AIActor.EnemyGuid`——两者**不同值**。已改正并加了对照组自检。

## 发生了什么

我为 #622 新建 `fs_bullet` 夹具时，从资源的 `EncounterTrackable` 读 GUID，
得到 Agunim `1ffc5cf8…`、Gunon `d60cb515…`，写进 fixture。窗口一跑就被守卫拒绝：

```
34.68 BOSS-FIXTURE past native load scene=fs_bullet seed=892748981
96.36 BOSS-FIXTURE FAIL INVALID(fixture:past-boss-not-found)
      detail=exact GUID 1ffc5cf829894f0dbb7f7c0ec9785af7 not present;
             Agunim fallback is forbidden
```

夹具的守卫（`BossFixtureFindPastBossStrict`）拒绝按名字回退，这是对的——
它当场把错误输入挡下来了，没有产出假的「观测结果」。

## 根因

夹具在运行时按 `actor.EnemyGuid` 精确匹配（`tests/RealPlayBossPastFixture.cs:24`），
那读的是 `AIActor.EnemyGuid`。我读的 `EncounterTrackable.m_encounterGuid`
是同 prefab 上另一个组件的图鉴编号，两套编号体系不同。

**用现役夹具的已知值做对照**即可判定（Pilot 的 `BossFinalRogue` 在
`tests/fixtures/boss-presentation-pilot-past-room/fixture.json` 里是 `b98b10fc…`）：

```
BossFinalRogue        AIActor.EnemyGuid = b98b10fca77d469e80fb45f3c5badec5  ← 与现役夹具一致
BossFinalRogue        EncounterTrackable = （不同的值）
```

## 改正后的值

```
BossFinalRogue        -> b98b10fca77d469e80fb45f3c5badec5   （对照组，matches=true）
BossFinalBullet_Agunim-> 2ccaa1b7ae10457396a1796decda9cf6
BossFinalBullet_Gunon -> 39dca963ae2b4688b016089d926308ab
```

`tools/inspect_bullet_past_boss_guids.py` 现在输出里带 `control.matches`，
下次换人读也不会再拿图鉴 GUID 冒充。产物：
`docs/current/evidence-614-622/bullet-past-boss-guids-20261108.json`。

## 顺带更正

上一提交 `3d68b0e2` 把 `1ffc5cf8…` / `d60cb515…` 写进了
`docs/current/boss-asset-table-20261025.md` 的 #113/#114，那两个值是错的，
已在后续提交改为 `2ccaa1b7…` / `39dca963…`。

## 边界

- 只改夹具与只读工具，**产品源码未动**。
- 未把「跑过一次」当成 #622 验收；本窗 `line1Room=0`、`line4Kill=0`，什么都没验到。
- 本窗只停自己 `OWNED` 的 PID（A=2592、B=31292）。
- 未统计回收字节。
