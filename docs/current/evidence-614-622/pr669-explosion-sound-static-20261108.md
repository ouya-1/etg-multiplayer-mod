# #668 / PR #669 静态核验：默认爆炸声复刻正确，与敌人爆炸声是两个通道（2026-11-08）

## 被核对象

PR #669 `fix/668-projectile-explosion-sound`，
`src/EtgMultiplayerProjectilePresentation.cs` +12/-2：

```csharp
if (visual != null && source.playDefaultSFX)
{
    GameObject soundSource = new GameObject("EtgmProjectileExplosionSound");
    Vector3 position = visual.transform.position;
    soundSource.transform.position = new Vector3(position.x, position.y, position.y);
    AkSoundEngine.PostEvent("Play_WPN_grenade_blast_01", soundSource);
    UnityEngine.Object.Destroy(soundSource, 5f);
}
```

## 与原生对照

`decompiled/Exploder.cs:519-529`：

```csharp
Vector3 position2 = gameObject.transform.position.WithZ(gameObject.transform.position.y);
GameObject gameObject2 = new GameObject("SoundSource");
gameObject2.transform.position = position2;
if (data.playDefaultSFX)
    AkSoundEngine.PostEvent("Play_WPN_grenade_blast_01", gameObject2);
UnityEngine.Object.Destroy(gameObject2, 5f);
```

| 原生 | PR #669 |
|---|---|
| z 用 y 顶上：`WithZ(pos.y)` | `new Vector3(pos.x, pos.y, pos.y)` ✔ |
| 事件名硬编码 `Play_WPN_grenade_blast_01` | 同 ✔ |
| 5 秒自毁 | `Destroy(soundSource, 5f)` ✔ |
| `playDefaultSFX` 门 | `source.playDefaultSFX` ✔ |

**顺序差异（功能等价）**：原生先建 `SoundSource` 再判 `playDefaultSFX`，
PR 在 `if` 内才建。原生那样写在关门时也白建一个会被 5 秒销毁的空对象；
PR 少建一个。不影响可听结果。

## 现有平行实现：**不是重复，作用域不同**

`src/EtgMultiplayerEnemyExplosionVisuals.cs:114-134` 已有几乎相同的代码
（`EtgmExplosionSound` + 同一个事件名 + 同样的 `new Vector3(x, y, y)` + 5 秒销毁）。

两者**不重叠**：

| | 敌人爆炸声 | 本 PR |
|---|---|---|
| 文件 | `EtgMultiplayerEnemyExplosionVisuals.cs` | `EtgMultiplayerProjectilePresentation.cs` |
| 驱动 | `TickEnemyExplosionVisuals()`（`EtgMultiplayerMod.cs:1905`） | 弹丸 `0x31` 删除包（`EtgMultiplayerProjectiles.cs:12`） |
| 数据源 | `ExplosionView` / `view.data` | `source.effect` / `source.playDefaultSFX` 的 `ProjectileState` |
| GameObject 名 | `EtgmExplosionSound` | `EtgmProjectileExplosionSound` |

按项目规则「单次使用逻辑就近内联、拒绝提前抽象」，两条各服务不同数据源与
不同 tick 路径，**不合并成共享 helper 是符合规则的**，不记作缺陷。
但合并 PR 时要注意：若将来有弹丸同时触发敌人爆炸视图，可能双响——
当前通道下不会（`0x31` 只删弹丸、不产生 ExplosionView）。

## 结论

**静态核验通过**（S1）：
- 实际 fetch 分支核对 diff；
- 位置向量（z 用 y）、事件名、5 秒自毁、`playDefaultSFX` 门四项与原生一致；
- 确认不是对已有敌人爆炸声实现的重复抄写。

## 边界

- **静态核验，不是原生/听感验收。** 未验证客机真的能听到该声音、
  音量/空间化是否正确、是否与主机重复播放。
- 未验证 `source.playDefaultSFX` 在真实 `0x31` 包上是否被正确填充
  （只核了字段存在与使用方式）。
- **#668 的验收项不因此勾选。**
