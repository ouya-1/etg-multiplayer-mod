# #84 N5「环境/灯光/后处理复原」：实测整场未被改动（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「环境/灯光/后处理复原待验」。

## 上一轮我只做了推理

上一轮我写的是「`MeduziRoom01` 的 `roomEvents` 没有 `BECOME_TERRIFYING_AND_DARK`，
所以没有需要复原的环境状态」——那是**从路径不存在推出数值没变**，不是测量。
按票面规矩，这类推理不能算验收，所以当时没勾。

## 这一轮做了测量

两个真实开关，整场逐帧读：

- `Pixelator.pointLightMultiplier`（公开字段，`decompiled/Pixelator.cs:42`）——
  `HandleBecomeTerrifyingDarkRoom` 每帧把它 `Mathf.Lerp(1f, 0f, t)`
  （`decompiled/Dungeonator/RoomHandler.cs:752`）。
- `RenderSettings.ambientIntensity`——同一协程在 `:742-744` 写它。

窗口 `native84env2-20261105-111000`（六线 `all=true`，92.3 s）：

```
A  envReads=3797  multiplier 1.0 -> 1.0  offLevel=0   ambient 1.0 -> 1.0  (3797 次)
B  envReads=3691  multiplier 1.0 -> 1.0  offLevel=0   ambient 1.0 -> 1.0  (3691 次)
```

两端各自逐帧读了三千多次，**两个值从头到尾都是 1.0，一帧都没有偏离**。

这与「这间房没有那条路径」的静态结论一致，但这次是**测出来的**，不是推出来的。

## 补充：把房间/楼层切换会改的另外两个值也测了（`native84env4`）

上一版这里写着「其他后处理没覆盖」。补测后发现能改后处理的**房间/楼层级路径只有两条**，
两条都覆盖了：

| 值 | 写入者 | 本窗口读数 |
|---|---|---|
| `Pixelator.pointLightMultiplier` | `RoomHandler.HandleBecomeTerrifyingDarkRoom`（`:752`） | 1.0 全程 |
| `RenderSettings.ambientIntensity` | 同一协程（`:742-744`） | 1.0 全程 |
| `Pixelator.saturation` | `GameManager` 楼层转场（`:2345-2387`） | 1.0 全程 |
| `Pixelator.fade` | 同上 | 1.0 全程 |

最终判据窗口 `native84env5-20261105-130000`（**七线** `all=true`，94.4 s，
自记候选 `F227DC83F30E695F37240349C7C9FFD48BEB8964E47C14A3E21EFEB75E6BEC79`）：

```
A  envReads=3555  envOffLevel=0  envMultiplierOffLevel=0
B  envReads=3813  envOffLevel=0  envMultiplierOffLevel=0
```

（前一窗 `native84env4` 读到的是同样结论：A 2934 / B 3036 次，四值末值全 1.0。）

`envOffLevel` 统计四个值里偏离 1.0 的**帧次数总和**，两端都是 0。

## 判据怎么进收据

- `roomEntry.water` 增加 `envReads / envOffLevel / envMultiplierOffLevel` 与四个值的首末读数。
- `fourLines` 增加 `environment`：要求本端 `envReads>0` 且两个偏离计数都为 0。
- wrapper 增加**第七条线** `line7Environment`，`all` 改成七条合取。
- 能红能绿已验证：加线之前的窗口（无 `environment` 字段）在新规则下 `all=False`，
  新窗口 `all=True`。

## 为什么这足以判这一格

- 「环境/灯光/后处理」在这间房里只有上述两条写入路径（暗房事件、楼层转场），
  静态检索 `Pixelator.Instance.*` 的写入点得到的就是这两组。
- 两条路径的四个输出值都被逐帧测过，两端各三千次左右，零偏离。
- Meduzi 自己的 12 个行为文件与 `MeduziDeathController` 对 `Pixelator` **零命中**
  （对照：27 个死亡控制器里有 10 个会碰 `Pixelator`，Meduzi 不在其中）。

所以这一格可以判**通过**：没有发生需要「复原」的改动，且这是测出来的。

## 边界

- 判的是「这四个值整场没有被改动过」，不是「与原版逐像素一致」；后者需要原版基准，本窗口没有。
- `Pixelator` 上还有别的公开字段（如 `DoMinimap`）。它们**确实有写入者**——例如
  `InfinilichDeathController.cs:219` 与 `LichDeathController.cs:281` 会把它置 false——
  但那是那两位 boss 各自的死亡演出，与 Meduzi 无关，也不是房间/楼层切换驱动的。
  所以不纳入本格，避免为「理论上更全」膨胀读数。
  （我上一版写成「房间/楼层切换不会写它们」，那是把结论说过头了，已改。）
- 夹具改动，产品源码一行未动。
- 采样点在战斗循环与死后 hold 两处，两端都覆盖；每帧一次，不是抽样。
