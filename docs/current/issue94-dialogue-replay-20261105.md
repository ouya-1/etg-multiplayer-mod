# #94 鼠王入场对白缺口修复（2026-11-05）

关联 [#94](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/94)。

上一轮（`native94-20261105`）拿到 `verdict=PASS`，但客机 `maxTextBoxes=0` ——
对白框没跟到客机，登记为 `UNCOVERED(product-gap:rat-intro-dialogue)`。
**本轮把这条缺口修掉。**

## 一、为什么之前读不到文本

`TextBoxManager` 把文本框存在私有字段里：

```
decompiled/TextBoxManager.cs:75  private static Dictionary<Transform, GameObject> extantTextBoxMap
decompiled/TextBoxManager.cs:280 public static bool HasTextBox(Transform parent)
```

只有**存在性**可问，文本本身只出现在 `ShowTextBox` 的入参里：

```
decompiled/ResourcefulRatIntroDoer.cs:98
  TextBoxManager.ShowTextBox(pos, transform, 5f, plaintext, "ratboss", instant: false);
```

⇒ 轮询读不到台词，必须在调用点截获。

## 二、修法（新 `0xD6 BossDialogueWire`，产品 +2 文件 / 4 处 1 行接线）

1. **主机**：在 `TextBoxManager.ShowTextBox` 上加 Harmony **prefix**，截获
   `Transform parent` 与已解析的 `string text`。只采鼠王
   （`parent.GetComponentInParent<ResourcefulRatIntroDoer>() != null`）。
2. **不传 stringKey**：原生 `SelectIntroString`
   （`decompiled/ResourcefulRatIntroDoer.cs:30-75`）按 `GameStatsManager` 标记选不同台词，
   让客机自己选会与主机分叉。主机把**已经解析好的文本**逐字带过去。
3. **客机**：用同一个原生 `TextBoxManager.ShowTextBox(pos, actor.transform, seconds, text,
   "ratboss", instant:false)` 在副本上重放；清框走协议位（`FlagVisible=0`）。
4. 去重靠「本端最后画上去的文本」表，避免每 0.2 s 重建一次框（会闪）。

## 三、一处我自己写错、由读数纠正

首版用 `actor.GetInstanceID()` 当 `frame.Enemy`。**跨进程必然不同** ⇒
`sent=3 / rx=3 / applied=0`（诊断行 `BOSS-DIALOGUE`），包到了但一个都画不上去。

改成两端共享的 **wire id**（`enemyStates` 的 key，主机在
`src/EtgMultiplayerMod.cs:2615` 分配、客机用同一个 id 建副本；
客机侧改为 `enemyStates.TryGetValue(frame.Enemy, ...)`）。

## 四、读数

修前（`native94dialogue-20261105`）：

```
B  harness | client sampled the dialogue window | maxTextBoxes=0 controlSeen=True controlMax=1
   BOSS-DIALOGUE sent=3 rx=3 applied=0
```

修后（`native94final2-20261105`）：

```
B  the client replayed the boss dialogue box | maxTextBoxes=1
   BOSS-DIALOGUE rx=3 applied=2 cleared=1   /   rx=4 applied=2 cleared=2
verdict = PASS   failures []   cases = { dialogue: PASS, burrow: PASS, mech-transition: SKIPPED }
```

正控仍在（`controlSeen=True controlMax=2`），证明采样器没被这条改动弄坏。

## 五、判据同步

- 夹具新增客机侧 `screenVisible`「the client replayed the boss dialogue box」；
  缺框时按实测登记 `UNCOVERED(product-gap:rat-intro-dialogue)`。
- 删掉夹具里那条**无条件**的缺口登记，与分析器同口径：缺口闭合后不再一直挂票。
- 分析器运行时那条也改成「客机一个框都没收到才登记」。
- 目录文件 `tests/projectile-instances/boss-presentation-rat.json` 的
  `uncovered_declared` **未改**——它是身份目录（`catalog` 校验要求这些 key 存在），
  不是运行时结论。

自检：`analyze_rat_receipts.py --self-test` → `controls=14 ok=True`。

## 六、边界

- 只服务鼠王入场对白：别的 Boss/物品文本框不走这条通道。
- 嘴型仍不可观测（原生协程没有嘴型调用），`UNCOVERED(cell:rat-dialogue-mouth-animation)` 保留。
- 本轮是**产品改动**（新增通道），与 #91 那种「只改判据」不同；
  客机侧的证明来自两个真实 `EtG.exe` 的同一窗口。
- 性能：`frames=810 p50=17.02 p95=16.51 p99=16.83 max=1018.19`（`over100=1`，启动帧）。
