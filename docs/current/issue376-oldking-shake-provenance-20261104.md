# #376：Old King 夹具的 shake 记录器没有来源归属（2026-11-04）

关联 [#376](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/376)
（原生夹具与工具维护）。

## 缺陷

`tests/RealPlayBossPresentationOldKing.cs` 把 `CameraController.DoScreenShake` 的
prefix 记为「Old King 入场的 screen shake」：

```csharp
public static void BossIntroOldKingBeforeShake(ScreenShakeSettings shakesettings)
{
    RealPlayProbe p = instance;
    if (p == null || !p.bossIntroOldKingRunning || shakesettings == null) return;
    p.RecordBossIntroOldKingShake(shakesettings);
}
```

守卫只有 `bossIntroOldKingRunning` 一个条件。而 patch 的目标是**全局**方法：

```csharp
observation.Patch(AccessTools.Method(typeof(CameraController), "DoScreenShake", ...), prefix: ...);
```

`ScreenShakeSettings` 是纯数据类（`decompiled/ScreenShakeSettings.cs:6`，只有
magnitude/speed/time/falloff/direction 等字段），**不带任何归属对象**，
所以在这个 hook 内无法判断 shake 是谁发起的。

## 谁真的会摇

全仓检索 `DoScreenShake` 的调用方：

- `decompiled/AffectEnemiesInRadiusItem.cs:55`（道具）
- **`decompiled/AIAnimator.cs:963`** —— 具名动画事件 `namedScreenShake`
- `decompiled/BounceProjModifier.cs:132`（弹跳弹幕）

而 Old King 自己的三个相关类**都不摇**：

```
grep DoScreenShake decompiled/BulletKingIntroDoer.cs            → 无
grep DoScreenShake decompiled/GenericIntroDoer.cs               → 无
grep DoScreenShake decompiled/BulletKingDeathController.cs      → 无
```

`decompiled/*Intro*.cs` 里只有 `BossFinalGuideIntroDoer`、`BossStatuesIntroDoer`、
`GatlingGullIntroDoer` 三个会场摇屏，**不含 Old King**。

于是这张表实际记录的是「本进程在窗口内的全部 shake」——Boss 每次攻击的动画事件
都可能被记进来，与 Old King 的入场表现无关。

## 同文件其它记录器都有归属

| 记录器 | 归属判据 |
|---|---|
| 音频 | `tracked` 过滤（`:550-556`） |
| 死亡演出生成物 | `countedAuthored` / `countedBig` + `unrelatedVfxPosts` 吸收无关项（`:611-623`） |
| 侍从 / 灯光 / 附加 owner | 按具体组件类型扫描，语义明确 |
| **shake** | **无** |

## 为什么这是缺陷而不只是「预算太小」

原判据把它当成产品行为：

```csharp
BossIntroOldKingCheck(bossIntroOldKingShakesDropped == 0, "no screen-shake row was dropped ...");
if (dropped > 0) BossIntroOldKingUnobserved("screenVisible", ...);   // ← 让整窗判 FAIL_NATIVE
```

`Unobserved` 会进 `BossIntroOldKingAllChecks()` → `bossIntroOldKingPassed=false` →
收据 `FAIL_NATIVE`。也就是说**房间里打得热闹一点（更多攻击动画摇屏）就能让整窗判失败**，
而这与 Old King 的表现毫无关系。

## 修法

不调预算（调大只是把阈值往后推，问题性质不变），改**语义**：

- 判据文字改为如实描述：「进程级 shake 日志是否落在发布预算内，这是**记录容量**的界限，
  不是 Old King 行为的判定」，并带上实际行数。
- 超预算的出口从 `Unobserved` 改为 `Uncovered`。这两者的差别是**发布形状**：
  `Unobserved` 会额外把 `screenVisible` 组强制置假，`Uncovered` 只登记一项。
  **整窗判定不变**——同一条 `BossIntroOldKingCheck(bossIntroOldKingShakesDropped == 0)`
  仍在，超预算时它照样让本窗判失败。理由是夹具没有把这个序列的 shake 数封顶的手段，
  记不全时它给不出完整读数，按缺证处理。

### 初版的问题（独立核验指出）

最初我把注释写成「超预算时也不该让整窗判失败」，但代码里那条 check 仍会让它失败 ——
**注释与行为自相矛盾**。核验原话是「relabels without implementing its own stated rationale」。
已把注释改成与行为一致，并写清为什么保留失败：夹具无法保证记全。

## 边界

- 夹具改动，**产品源码一行未动**。
- 没有删掉记录能力：行仍然记、超预算仍然被登记、仍然让本窗判失败，只是不再冒充
  「Old King 摇了多少次」这个它回答不了的问题。

## 附一：一次被撤回的改动

最初我据一份已删除窗口的「57 次 shake」把预算从 16 改成 128。该窗口无法复核，
而随后用 128 重跑的一窗两端 `shakes=0`（一次都没摇），既不能证实也不能否证。
按「不为理论上更稳扩大改动」已把常量改回 16，改走上面这条语义修法。

## 附二：验证窗没有走到改动的那条分支

验证窗口 `native376sem-20261104-025419` 两端 `rows=0`，即**没有发生溢出**，
所以 `Uncovered` 那条分支一次都没执行。该窗能证明的只是「新文案在正常窗下正常输出、
整窗仍然 PASS」；溢出时的行为**没有实测**，只有静态阅读。
这一点如实记下，不当成已验证。
