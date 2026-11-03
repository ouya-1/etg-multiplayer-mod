# #84 N4 客机碎裂：一条过时的「产品缺口」被撤回（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N4 行「碎裂/枪/附属对象退休」。

## 原来的登记

夹具里一直挂着一条 UNCOVERED + `productGapCandidates` 条目：

> candidate product-gap:meduzi-shatter-client: the generic replay only invokes
> OnBossDeath (src/EtgMultiplayerBossDeath.cs:110-140) and the shatter is
> collision driven (decompiled/MeduziDeathController.cs:20-27); whether the
> client corpse is hittable inside the 6 s watchdog is not measured

意思是：客机只重放 `OnBossDeath`，而原作的碎裂是**被弹丸撞到**才触发的
（`OnRigidbodyCollision` → `Shatter()`），所以客机可能永远不会碎。

## 这条理由是过时的

它写于 `7d762c93`（2026-10-24）。产品在 10-25/10-26 就补了 **Meduzi 专用重放**：

```csharp
// src/EtgMultiplayerBossDeath.cs:138-142
if (controller.GetType().Name == "MeduziDeathController")
{
    ReplayMeduziDeathShow(actor, controller, token);
    return;                      // 不走下面的通用反射入口
}
```

那段协程自己等死亡剪辑播完，然后直接调用原作的 `Shatter()`
（`src/EtgMultiplayerBossDeath.cs:318-324` 反射取 `Shatter` 并 `Invoke`），
再等 0.75 s 才 `RetireBossBody`。**客机不依赖碰撞路径**，
所以「尸体在 6 秒看门狗内是否可击」这个疑问本身不再成立。

## 实测也不支持那条缺口

| 窗口 | 主机 | 客机 |
|---|---|---|
| `native84cap3-20261104-083000` | `burstFrame=4489` | `burst@2834` → 退休 `@2880` |
| `native84shat-20261104-092500` | `burstFrame=4541` | `burst@2852` → 退休 `@2896` |

两端都真的播到了 `burst`。客机的 `burst` 是从 `clipRuns` 里读到的
（`clipIndex=-1` 表示摘表后按实时剪辑读，见夹具注释）。

两端用的也是同一个剪辑名：主机 `OnBossDeath` 与客机重放都调
`aiAnimator.PlayUntilCancelled("death")`
（`decompiled/MeduziDeathController.cs:31`、`src/EtgMultiplayerBossDeath.cs:281`），
经 directional anim 解析到作者剪辑 `die`。

## 改了什么

- `productGapCandidates` 去掉 `product-gap:meduzi-shatter-client`，只剩
  `product-gap:meduzi-stone-eyes-client-player`。
- 那条 UNCOVERED 改写成「已撤回 + 还剩下什么没验」。

## 还剩下什么没验（这才是该格不勾的原因之一）

夹具**只记录各自的 burst，没有比较两端的 burst 时机**。
时机属时间敏感项，按项目口径必须同 tick 或 ≤2 帧，不能在窗口里配对。
所以「客机碎裂表现得跟主机一样」这件事本轮**没有被证明**，只是
「客机确实碎了」被证明了。

## 窗口

- `native84shat-20261104-092500`：两端 PASS，`burst` 两端都在。
- `analyze_gorgun.py` 判 `INVALID`，原因是**已知夹具 flake**：Goop 覆盖落点
  导致石化项 `UNOBSERVED`（`landingCleared=False`、`damageSource=#GOOP`）。
  这与本轮改动无关，也没有被当成通过；该窗口只用来看 `burst` 与 UNCOVERED 文本。
