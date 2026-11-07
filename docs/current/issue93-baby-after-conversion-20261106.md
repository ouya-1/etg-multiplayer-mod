# #93 合体后幼龙：缺口性质更正（2026-11-06）

关联 [#93](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/93)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

**产品源码本轮未改。** 这一轮把「合体后那具身体」的缺口性质查清并更正。

## 一、原来的写法

票面记的是「合体**后**作为独立 enemy 的复制体没登记」，理由是
`BabyDragunFollower` 既无 `AIActor` 也无 `HealthHaver`，产品无处可取。

本轮 UnityPy 直读 `brave_resources_001` 复核，组件清单是：

```
BabyDragunFollower -> AIBulletBank, BabyDragunController, BehaviorSpeculator,
                      PlayerOrbital, SpeculativeRigidbody, Transform
```

确实**没有 `AIActor`、没有 `HealthHaver`**——那一半是对的。

## 二、但「独立 enemy 复制体」这个说法是错的

`decompiled/BabyDragunController.cs:205-234` 的 `BecomeEnemy` 之后，那具身体做的是

```csharp
public void Update()
{
    if (!IsEnemy || !(BraveTime.DeltaTime > 0f)) return;
    Vector2 vector = EnemyTargetPos + new Vector2(1f, 0f)
        .Rotate(Time.realtimeSinceStartup / 3f * 360f).Scale(3f, 1.5f);
    if (ParentHeart.enabled) { EnemySpeed = EnemyFastSpeed; ... }
    m_srb.Velocity = ...;      // 绕 DraGun 的头部飞
}
```

它是**绕枪龙头部环绕飞行的附属攻击体**（`Parent = FindObjectOfType<DraGunController>()`、
`ParentHeart = Parent.GetComponentsInChildren<AutoAimTarget>()[0]`），不是独立 AIActor。
原生 `enemyStates` 里本来就不该有它。

所以「独立 enemy 复制体没登记」这个描述不成立——产品日志那条 `BP93-BABY: converted baby
carries no AIActor` 说的是「按 enemy 登记这条路走不通」，那是**结论**，不是**缺口**。

## 三、真正的缺口

合体前后是两条不同的生命周期，中间断了一截：

| 阶段 | 主机 | 客机 |
|---|---|---|
| 合体**前** | 带 `SourceItem` 的 `PlayerOrbital`（itemId 735） | 走既有 0x9E 同伴通道建代理，实测可见约 31 秒（窗口 `adv93-baby-20261105b`） |
| 合体瞬间 | `DecoupleBabyDragun`（`PlayerOrbital.cs:180-194`）把 `this` 从 `orbitals` 移除并 `Destroy(this)`（只销毁 PlayerOrbital 组件，GameObject 仍在） | 0x9E 发「销毁」⇒ 代理被回收 |
| 合体**后** | 那具 GameObject 变成 DraGun 的附属飞行体，绕头部飞行 | **没有任何东西对应它** |

0xAD 子件镜像只覆盖 `enemyStates` 里 AIActor 的子精灵，而这具身体不是任何 AIActor 的子对象；
0x9E 的生命周期已经在合体瞬间结束了。**中间那一段没有承载通道。**

## 四、为什么不在本票修

`PREREG P1` 写死的退路是「停手报，需要独立关联体通道（新协议位），不在本票静默降级」。
本轮遵守：不建协议位。

性质更正为：**不是「缺一个 enemy 复制体」，是「合体后那具附属飞行体缺一条承载通道」**。

## 五、影响面

合体后那段环绕飞行在客机上不可见。但高级体本身（入场、双臂/头、死亡拆分、金化材质）
全部由 0xAD + 死亡视图覆盖，已经验过（`issue93-children-gauges-20261106.md`、
`issue93-n4-client-arms-20261106.md`）。所以影响面是**同一场战斗里少一只环绕的小飞行体**，
不是整段演出缺失。

## 六、#93 仍 0/2

| 项 | 状态 |
|---|---|
| `advanced-dragun-gold` ③ 金化换体 | 双端成立 |
| `advanced-dragun-gold` ④ 独立死亡 | 双端成立（客机同序） |
| `advanced-dragun-gold` 性能 | GO-93-P 四条全绿 |
| `baby-dragun-associated` N1 合体前可见 | 成立（0x9E，31 秒） |
| `baby-dragun-associated` N1 合体后可见 | **缺承载通道**（性质本轮更正） |

整票仍 0/2：两个 variant 各自都还差这同一条。
