# #84 N2「Scream2 电弧」：首次取证（2026-11-06）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N2 行「Scream2 电弧」——按 `docs/current/boss-applicability-survey-20261106.md`
是 #84 唯一的缺量具项。

## 一、为什么此前是零采样

`decompiled/MeduziScream2.cs:43-47`：

```csharp
if (m_bulletsFromSafeDir == 4)
{
    if (m_hasArc)
    {
        BulletArcLightningController orAddComponent =
            Projectile.gameObject.GetOrAddComponent<BulletArcLightningController>();
        orAddComponent.Initialize(m_arcCenter, Speed, Projectile.OwnerName,
                                  m_startAngle, m_endAngle, 0.25f);
    }
    ...
}
```

电弧只挂在那批 `m_bulletsFromSafeDir == 4` 的弹上。夹具此前的 UV 采样只读
`UVScrollTriggerableInitializer` 的两个浮点，从未碰过 `BulletArcLightningController`。

## 二、量具

新增只读 `BossPresentationGorgunSampleArc()`，挂在 `SampleUiAndMusic` 末尾
（A/B 两端逐帧都走的那个出口，与 UV、遗留循环同一位置）。逐帧：

- 数实际存在的 `BulletArcLightningController`（`arcBullets`/`arcMaxLive`）；
- 读它的 `m_currentRadius`/`m_startAngle`/`m_endAngle`（`BulletArcLightningController.cs:5-11`）；
- 读 `LineRenderer.positionCount`（`UpdateRendering` 每次重算 16 个点，`:63-75`）。

**不看 `arc.enabled`**：产品在客机侧把它置 false
（`src/EtgMultiplayerMeduziProjectileVisuals.cs:186`），用 enabled 判「有没有」会把
产品的正确做法读成「没有」。

## 三、读数（窗口 `native84arc3-20261106-173000`，46/0/0 PASS_OFFLINE）

```
A（原生）   screamStarted=True   screamInitialized=True
           arcSamples=5161  arcMaxLive=16  arcLineVertices=16
           arcFirstFrame=6539  arcLastFrame=7140   arcSpanFirst=80.625
           arcIds = 48 个

B（客机）   screamStarted=False  screamInitialized=False     ← 不跑原版脚本
           arcSamples=2540  arcMaxLive=16  arcLineVertices=16
           arcFirstFrame=4244  arcLastFrame=4846   arcSpanFirst=80.625
           arcIds = 48 个
```

**`A−B = ∅`、`B−A = ∅`**：两端电弧的弹 id 集合**完全相同**（48 个，逐个相同）。
角度跨度 `80.625°` 两端一致（`MeduziScream2.cs` 的 `endAngle−startAngle` 由
`16 − 4×` 个 `5.625°` 步长决定，不是随机量）。

客机 `screamStarted=False` 是关键归因：它**不执行** `MeduziScream2`，
所以它身上那 48 个 `BulletArcLightningController` 只可能来自产品重放
（`src/EtgMultiplayerMeduziProjectileVisuals.cs:157-175` 自己 `AddComponent` + `Initialize`）。

### 半径不参与比对

`arcRadiusFirst` 两端不同（A `0.25` / B `0.478`），这是**采样时刻不同**，不是缺陷：
半径按 `m_currentRadius += m_velocity * BraveTime.DeltaTime` 推进
（`BulletArcLightningController.cs:44-49`），两端帧号不同（6539 vs 4244）自然不同。
本格判的是「有没有电弧、几何对不对」，不判两端的瞬时半径相等。

## 四、第一版量具的缺陷（保留）

第一版用 `arcRows`（明细行表，256 行上限）去取 id 集合。同一份数据下
A 只有 9 个 id、B 有 15 个——**主机侧 4810 次采样把 256 行全占满，
id 集合被截断**，`B−A` 多出 6 个假的「客机独有」。

改成独立的去重 `arcIds` 表（不受行上限影响）后，两端都是 48 个、完全相等。

这条留在文里，因为它说明「明细行有上限时不能拿明细当计数」——
与 `issue84-fixture-cap-ordering-20261104.md` 记的「先算读数再判上限」是同一类错误。

## 五、跨端不变式

`tests/analyze_gorgun.py` 新增三条，变异验证全部能红：

```
删掉客机一个 id        → FAIL_NATIVE(cross-peer-arc) ids=[3] host=3 client=2
客机跨度反写成负       → FAIL_NATIVE(cross-peer-arc-span) rows=1
主机自己没产生电弧     → INVALID(cross-peer-arc-unbound)（缺证，不判产品失败）
客机比主机多           → PASS（多出来的不是产品缺陷）
```

用 `arcIds` 而非 `arcRows`：行表有上限，见第四节。

## 六、结论与边界

| 问 | 结论 |
|---|---|
| 原版会产生电弧吗 | 会（`Scream2.cs:45`，仅在 `bulletsFromSafeDir==4` 那批） |
| 客机会画吗 | 会，48/48 弹逐个相同 |
| 几何对不对 | 角度跨度 `80.625°` 两端一致；顶点数 16 |
| 瞬时半径是否同步 | **不判**，两端各按本端时间推进 |

边界：

- 本格判「电弧组件存在 + 几何跨度」，**不判屏幕上的像素外观**。
- 客机侧 `arc.enabled=false` 是产品的正确做法（撞伤由权威端负责，
  `BulletArcLightningController.UpdateCollision` 在客机会重复扣血），
  本格不把它当缺陷，也不把它当「在画」的证据——画不画由 `LineRenderer` 顶点数回答（16）。
- 半径增长速率未做跨端比对（需要同一时刻基准，本窗不具备）。
- 本轮只改夹具与分析器；**产品源码一行未动**。

## 七、清理

| | 占用 |
|---|---|
| `native84arc2`（量具第一版，被 arcIds 取代） | 整目录删除 |
| `native84arc3`（成功窗） | 保留两端 `projectile-instance.json` + `wrapper-result.json` + `gorgun-analysis.*` |
