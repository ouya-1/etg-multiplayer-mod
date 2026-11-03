# #84 夹具的「行上限压在读数之前」缺陷族（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)

夹具把「存行」和「算读数」写成了同一个分支，于是 256/512 条的行上限一旦跑满，
**读数本身也停止更新**。Gorgun 夹具里这一类有四组，本轮全部改成「先算读数，再判上限」。

## 已经造成实际后果的两处

### 1. 客机 crawl 精灵的可见性

客机 crawl 精灵的可见性：

```csharp
// 改前
if (bossPresentationGorgunChildRows.Count >= Cap) { dropped++; continue; }
bossPresentationGorgunChildRows.Add(..., "visible", visible, ...);
```

客机的 256 行覆盖帧 1488..1998（2 帧一采），而 `Gone` 爬行段在 3554 之后。
所以「可见」只在**爬行开始之前**被算过，读数恒为 0。
我一度据此把它写成产品缺口——那不是产品的问题，是采样的问题。
改成逐样本统计后：`visibleFrames=166/167/168`（三个窗口）、`pathRows=614/614/615`，
主机同窗 `activeFrames=339`。（主机逐帧数、客机 2 帧一采，上限 339/2≈170，三个读数都在其下。）

### 2. 碎裂 `burst` 一直被读成 false

修完之后**三个独立窗口**都翻了过来，而修之前的每一个窗口都是 `burst=False`：

```
native84cap-20261104-071500   samples=377  burst=True   （未记帧号）
native84cap2-20261104-075500  samples=400  burst=True   burstFrame=4626
    stored rows 4227..4482 (n=256, 剪辑全是 die)
native84cap3-20261104-083000  samples=377  burst=True   burstFrame=4489
    stored rows 4113..4368 (n=256, 剪辑全是 die)
```

旧代码的判定只在前 256 个采样帧里执行（`DeathRows < 256`），窗口 3 也就是到 4368 为止；
`burst` 在 4489，**结构上不可能被看到**。所以过去每个窗口的 `burst=False`
都不是「没播」，而是「没看」。用「没看」去支撑任何结论都是错的。

（前两个窗口的目录在本轮清理中被误删，见文末。现存收据是
`build/native84cap3-20261104-083000`。）

顺带把首次 `burst` 的帧号也写进收据（`shatterBurstFrame`），
否则布尔值仍然不可复核：只知道播过，不知道是不是在所判的那一段。

## 另外三处（同一形状，本轮一并修）

| 位置 | 读数 | 后果 |
|---|---|---|
| `SampleDeath` | `deathClipSeen` / `shatterBurstPlayed` | **实测已造成误读**，见下 |
| `SampleStone` | `stoneAnimSeen` / `stoneAnimClip` | 上限 512；本轮窗口没跑满，但形状相同 |
| `BossPresentationGorgunCheck` | 分组登记 + `ProductFailed` | **最严重**：第 257 条之后的失败检查直接 `return`，既不进分组也不置失败 ⇒ 整轮可能被判成 PASS |

最后一条是唯一会**把失败洗成通过**的。改法：`Add` 受上限约束，
分组登记与 `ProductFailed` 无条件执行。

## 其他 Boss 夹具里的同形写法（本轮**不改**）

| 夹具 | Check 函数 | 现状 |
|---|---|---|
| Wallmonger | `:1669-1674` | **已经是对的**：`ProductFailed` 与分组登记都在上限之前 |
| Highpriest `:1571` / Mineflayer `:952` / Killpillars `:1278` / Rat `:61` | 上限 `return` 在 `ProductFailed` 之前 | 同形 |

不改的理由：这四个夹具本轮的检查数是 10–48 条，上限 256，那个分支**一次都没跑过**。
按项目规则（不为「理论上更稳」私自膨胀、不追加原票之外的验收条件），
这里只登记，不改别人的夹具。真正跑满时再按同一改法处理。

## 已经是对的（对照）

- `BossPresentationGorgunReplicaOnScreen`（行上限之前递增）
- `SampleGhost` 的 `materialSeen`/`stone`（上限之前）
- `SampleShadow` 的 alpha min/max（上一轮刚修：原来也写在上限之后）
- `SampleCrawl` 的 `stateClipFrames` 配对计数（不在任何上限里）

## 边界

- 全部是**夹具**改动，产品源码一行未动。
- `death.samples` 现在无条件递增并写进收据，这样「行满了之后还有多少帧没被看」
  是可见的，而不是永远等于 256。
- 上一轮的 crawl 可见性读数由独立核验（Opus）复核为 CONFIRMED；它同时指出了
  `SampleDeath` / `SampleStone` / `Check` 三处同形缺陷，本轮据此修完。

## 本轮清理事故（记录，不掩饰）

收尾时我用一段 PowerShell 把四个整窗口瘦身成「只留收据」。脚本有 bug：
`$root` 是相对路径（`build\native84cap…`），而 `$_.FullName` 是绝对路径，
`$keep` 里的相对路径**永远匹配不上任何文件**，于是四个目录被整目录清空，
包括本该留下的 `projectile-instance.json`。受影响：`native84cap-20261104-070100`、
`native84cap-20261104-071500`、`native84cap2-20261104-075500`、`native84child-20261104-062833`。

- 这四个目录的原始日志与收据**已不可恢复**。
- 按项目规则，被删除输入的检查不能记作通过：因此重跑窗口
  `native84cap3-20261104-083000`（同一候选、同一夹具、同一参数），
  本文所有读数改为引用**现存**收据；前两个窗口的数字保留，但标明目录已删。
- 之前的四个瘦身窗口（`native84dive9`/`native84n3g`/`native84n4camc`/`native84water8`）
  未受影响。
- 教训：这类删除必须先打印「将保留 / 将删除」清单并核对绝对路径，再执行。
