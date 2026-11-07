# #664 / PR #666 静态核验：child Launcher 复刻与原生一致（2026-11-08）

## 被核对象

PR #666 `fix/664-projectile-explosion-debris`，`src/EtgMultiplayerProjectilePresentation.cs` +12/-2：

```csharp
if (source.effect != null)
{
    GameObject visual = SpawnManager.SpawnVFX(source.effect, center, source.rotateEffectToNormal
        ? Quaternion.Euler(0f, 0f, Vector2.zero.ToAngle()) : Quaternion.identity);
    if (visual != null)
    {
        Vector2 sourceNormal = state != null && state.terminalCollision != null
            ? new Vector2(state.terminalCollision.normalX, state.terminalCollision.normalY) : Vector2.zero;
        foreach (ExplosionDebrisLauncher launcher in visual.GetComponentsInChildren<ExplosionDebrisLauncher>())
            if (sourceNormal == Vector2.zero) launcher.Launch();
            else launcher.Launch(sourceNormal);
    }
}
```

## 与原生逐行对照

`decompiled/Exploder.cs:518-537`：

```csharp
ExplosionDebrisLauncher[] componentsInChildren =
    gameObject.GetComponentsInChildren<ExplosionDebrisLauncher>();
...
for (int i = 0; i < componentsInChildren.Length; i++)
{
    if ((bool)componentsInChildren[i])
    {
        if (sourceNormal == Vector2.zero) componentsInChildren[i].Launch();
        else                              componentsInChildren[i].Launch(sourceNormal);
    }
}
```

| 原生 | PR #666 |
|---|---|
| `GetComponentsInChildren<ExplosionDebrisLauncher>()` | 同 |
| `sourceNormal == Vector2.zero ? Launch() : Launch(sourceNormal)` | 同 |

`ExplosionDebrisLauncher.cs:24` 确认 `Launch()` / `Launch(Vector2)` 两个重载都存在。

## 关键正确性点：**没有**改成 `Exploder.Explode`

`Exploder.cs:505` 那段是在 `Explode()` 内部，同一函数里前面还有伤害、可破坏物、
goop 点燃、弹体删除与屏幕/混音副作用。PR 只取「SpawnVFX + child launcher」两步，
没有调用 `Exploder.Explode`——这与该文件既有注释
（"This is deliberately SpawnVFX, not Exploder.Explode"）一致，不会造成双倍伤害。

## 已有基础设施核对

`state.terminalCollision` 确实存在且已有使用者：
- `src/EtgMultiplayerProjectiles.cs:244` `public RemoteProjectileCollision terminalCollision;`
- `src/EtgMultiplayerProjectilePresentation.cs:120-123` 已在用它算 `normal` 与 `impact`

所以 PR 不是在造新通道，是复用现有的终点碰撞数据。符合票面
「沿现有 terminalCollision 法线；无碰撞走原 zero 径向分支」。

## 结论

**静态核验通过**（S1）：
- 实际 fetch 分支核对 diff（不是只读 PR 描述）；
- 两处原生语义（child launcher 遍历 + 法线分支）逐行对应；
- 未引入伤害/资源/协议新路径；
- 复用的是既有的 `terminalCollision`。

## 边界

- **静态核验，不是原生/像素验收。** 未验证碎屑在客机画面上是否真的出现、
  数量是否在 5–10、尾粒子是否跟随。
- 未验证 `state.terminalCollision` 在「无碰撞」路径上确实为 null 从而走
  `Vector2.zero` 分支——只核了字段存在与判空写法。
- 未确认该 PR 与 #669（RPG 爆炸声）是否会重复消费同一个 VFX 实例；
  两者改的是不同文件，但都挂在爆炸终态上。这属于合并时的冲突面，
  不是本 PR 的缺陷。
- **#664 的验收项不因此勾选。** 仅记录静态核验通过。
