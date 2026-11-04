# #84 N3「镜头/UI」不适用：补活体反面证据（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N3 行「镜头/UI：适用性与精确绑定待核」。

## 原来只有静态依据

这一格一直挂着「核实为不适用」，依据是 12 个 `decompiled/Meduzi*.cs` 对
`Camera` / `GameUIRoot` / `BossHealth` / `Minimap` 全 0 命中。
按票面规矩，纯静态不算验收，所以没勾。

## 活体怎么补：反面验证

「不适用」没法正面演示，但可以反面证明：**如果转阶段期间 Meduzi 真的不碰镜头/UI，
那么转阶段前后这两样都不该发生变化**。

窗口 `native84cap3-20261104-083000`（常规 ENTRANCE 夹具，含完整
`Disappear → Gone → Reappear → None` 转阶段）：

### 镜头：两端各自恒定

```
A  deathCameraManual=True   preDeathManual=True
B  deathCameraManual=False  preDeathManual=False
```

主机在整个流程里镜头一直是 manual，客机一直不是。**转阶段没有改变任何一端的镜头状态**——
如果 Meduzi 在 `Disappear`/`Reappear` 时碰过镜头，这里会出现变化。

### UI：血条跨转阶段连续可见

```
A  fightBarSeen=True  fightBarFrames=604
B  fightBarSeen=True  fightBarFrames=307
```

`fightBarSeen` 的累加条件是阶段属于 `crawl` / `stone` / `death` / `shatter`
（见夹具的 `SampleUiAndMusic`），而 `crawl` 正是水下转阶段所在阶段。
两端在这四个阶段里血条都在，说明**转阶段期间 UI 没有被收走或改写**。

## 结论

N3「镜头/UI」对 Meduzi 判**不适用**：

- 静态：12 个行为文件对四个 UI/镜头 API 零命中；
- 活体：转阶段期间两端镜头状态各自恒定、血条持续可见。

两条证据同向。

**但我要把活体这条的强度说准**：`fightBarFrames` 是「血条可见帧的累计数」，
它只能证明「这些阶段里血条出现过 N 次」，**不能**证明「转阶段边界前后连续可见」——
如果转阶段中间收走几帧血条，累计数只会变小，不会归零，光看它分辨不出来。
镜头那条（`deathCameraManual` 与 `priorDeathManual` 两端各自相等）更强一些，
因为它是两个时点的状态比较。

真要证明「转阶段边界上 UI 连续」，需要在四个转阶段帧上各记一次
`BossHealthBarVisible`。**这一轮补上了**，见下。

## 补测：转阶段边界帧上的血条（`native84camui3-20261105-150000`）

`SampleCrawl` 在状态切换那一帧把 `BossHealthBarVisible` 一并写进 transition 行，
判据要求「至少 3 个边界、且每个边界都可见」——中间被收走一帧就会红。

```
A  Disappear(f3247) barVisible=True
   Gone     (f3327) barVisible=True
   Reappear (f3666) barVisible=True
   None     (f3717) barVisible=True
   check: boundaries=4 barVisible=4  passed=True
```

`analyze_gorgun.py` 复算 `PASS_OFFLINE 45 / 0 / 0`。

**这条只覆盖主机侧**：客机没有 crawl 状态机（副本不走 `ConfigureOnPlacement`，
`statesSeen=[]`、`updates=0`），所以客机没有转阶段边界可采。
这是设计使然，不是缺口——转阶段这一整格本来就只有主机在跑状态机。

## 边界

- 判的是「转阶段期间 Meduzi 自己没有镜头/UI 动作」。
- **不**判「客机镜头应与主机一致」——那是 N4 死亡镜头与另一批票的问题
  （两端 `cameraBasis` 本来就不同：A `product-native`、B `room`）。
- 它也不覆盖入场阶段的镜头/UI，那一部分走 `GenericIntroDoer`，属 N1 且已勾。
