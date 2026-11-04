# #84 N2「同候选三方向」：夹具驱动（2026-11-07）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)。

## 一、为什么这一格一直是缺量具

票面最后一条 open 项写的是「同候选**三方向**（`MeduziFireLeft/Right/Down` 的
`SampleAnimation` 骨架位姿）、UV、Scream2 电弧、音频、StoneEyes 和退场组合采样完整」，
并注明其余四项**均已两端实测**，只剩三方向「仍缺量具——夹具从未驱动过 `MeduziUziFire*`」。

产品侧本来就有这一路：

- 捕获：`src/EtgMultiplayerMeduziAnimation.cs:84-94` 的 `MeduziUnityAnimationSamplePostfix`
  挂在 `AnimationClip.SampleAnimation` 上，按**动画对象名**判方向
  （`__instance.name == "MeduziFireLeft" ? 1 : ...`）；
- 重放：同文件 `:206-230`，客机取同一 clip，在捕获到的 `time` 上 `SampleAnimation`。

缺的只是**让这三个方向真的跑起来**，从而产生采样点。

## 二、驱动方式

原版三个方向是三个 `BulletScript` 子类，它们只覆写 `UnityAnimationName`：

```csharp
public class MeduziUziFireLeft : MeduziUziFire1
{
    protected override string UnityAnimationName => "MeduziFireLeft";
}
```

`Top()` 在基类里（`decompiled/MeduziUziFire1.cs:13-24`），逐帧
`clip.SampleAnimation(animation.gameObject, i/60f)` 跑满 60 帧。

所以驱动与既有的 `Scream2` 阶段**完全同构**：用真实 `BulletScriptSource`，把
`BulletScript` 指向原版脚本类型本身，`BulletManager` 指向这具 boss 自己的 bank，
然后 `Initialize()`。**不新写弹幕、不改时序、不改伤害**——60 帧是原版自己跑的。

## 三、量具：与产品同源，不另算一套

新增只读 Harmony postfix 挂在 `AnimationClip.SampleAnimation(GameObject, float)`，
按动画对象名把每一次调用归到三个方向。这与产品捕获钩子**是同一个调用点**，
所以夹具数到的就是产品看到的，不存在"夹具自己算了一个数"。

代价是这条读数不会假通过：如果 `Fire(new Offset(...))` 因缺 shoot point 抛异常，
`SampleAnimation` 根本不会被调用，计数保持 0 —— 而不是像数等待帧那样照常递增。

## 四、证据字段

`projectile-instance.json` 的 `audioMusic` 段新增：

```
uziStarted      : 这一档是否真的进去跑过
uziDirections   : 每个方向的 {clip 名, 本轮新增采样数} 或 init-threw/noclip
uziSampleCounts : MeduziFireLeft=N / MeduziFireRight=N / MeduziFireDown=N
uziProblem      : 驱动层问题（no actor / no bullet bank / no unity animation）
```

## 五、边界（先说清楚，避免把读数当结论）

- 计数 > 0 只证明**原版这一路真的产出了骨架位姿**，并且夹具看得到。
  它**不等于**两端逐位一致——跨端比对要两端各自的 `uziSampleCounts` 都非零之后再判。
- 三个 clip 必须都在 boss 的 `bulletBank.GetUnityAnimation()` 上；缺哪个就记 `noclip`，
  那是这具 prefab 不产出它，不是产品缺陷。
- 本轮只改夹具，**产品源码一行未动**。

## 六、原生窗口读数（`native84uzi1-20261107`，两端）

| 端 | `uziStarted` | 每方向采样数 | 说明 |
|---|---|---|---|
| A（权威） | `True` | Left=60 / Right=60 / Down=60 | 原版 `Top()` 的 60 帧，一帧一次 |
| B（客机） | `False` | Left=60 / Right=60 / Down=60 | 客机**不驱动**，这些是产品的重放 |

客机侧另有 `180` 条 `meduzi animation client kind=unity` 日志
（3 方向 × 60 帧，`time` 从 `0.0000` 按 `1/60` 递增），
`object=EtgmEnemy_0` —— 证明这是**产品自己的重放路径**在跑，不是夹具误计。

### 逐位对齐（票面要的那一条）

把两端日志里的 `方向@时间` 去重后比较：

```
A: c856e604509d1f890a304348c17e3a43
B: c856e604509d1f890a304348c17e3a43   ← 完全相同
```

原始条数 A=551 / B=538 的差异来自重发（同一 `方向@时间` 出现多次），
去重后集合一致 ⇒ **三个方向的骨架位姿时间序列两端逐位相同**。

## 七、结论

#84 最后一条 open 项里，「三方向」这一半从**缺量具**变成**两端实测 + 逐位对齐**；
其余四项（UV / 电弧 / 音频 / StoneEyes / 退场）票面已记两端实测。
证据：`build/native84uzi1-20261107/cycle-1/{A,B}/projectile-instance.json` 的
`audioMusic.uziSampleCounts` 与两端 `player.log`。

## 八、独立核验的边界（保留，不改判）

一个独立静态核验（只读、未执行）确认了逐位对齐这条，同时给出两条**必须写在票面旁边**的边界：

1. **「逐位对齐」指什么**：本次逐位比较的是三方向的 `方向@时间` 序列，不是像素、也不是
   骨架矩阵本身。若将来要把判据收紧到矩阵级，这个窗口不构成证据。
2. **电弧那一格的口径**：分析器判的是「每个 netId 在客机存在 + 客机弧度跨度为正」
   （`tests/analyze_gorgun.py:218-242`），**不比较两端的角度/半径数值**。
   所以「电弧完整」是相对该判据成立；它不证明角度逐位相同。

这两条都不推翻本次结论，但它们把「完整」的确切含义钉住了：
**按各格既有的判据成立**，而不是「任意更严的判据也成立」。

