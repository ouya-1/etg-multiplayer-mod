# Robot Past 窗口 w3：客机就绪缺陷修复验证通过，双端打完并击杀（2026-11-08）

## 一句话结论

**产品修复验证成功。** 客机 `FLOOR-NATIVE-READY floor=2 waited=1.4`（修复前从未发生）、
`inputReady=True` × 13 零 False（修复前全是 False），A/B 两端
`line4Kill=1 all=1`、`problem=-` —— boss 被击杀、双方都走到 `stage=combat` / `combat-client`。
这是三轮以来第一次双端一起打完 Past 的 boss。

**仍不构成 #621 验收**：观察窗口（180 s）在击杀（260 s）之前到期，
`deathFrames=0 credits=0`，死亡演出/关机/胜利页/结算仍零读数。

## 修复前后的直接对照（同一个夹具、同一条命令）

| 读数 | w1/w2（修复前） | w3（修复后） |
|---|---|---|
| 客机 `FLOOR-NATIVE-READY floor=2` | **从未** | `waited=1.4` |
| 客机 `inputReady` | 全 False | `True` × 13，0 个 False |
| 客机 `past-ready hinge` 反复打印 | 每 5 s 一次，共 180 s | **零条**（首次即过） |
| 客机 overrides | `[etgm-host-past-scene]` × 70 | 同（证明缺陷前提成立） |
| A 端 `line4Kill` | 0 | **1** |
| A 端 `problem` | `UNOBSERVED(stage-timeout:...)` | `-` |

修复只改了 `src/EtgMultiplayerReconnect.cs` 的豁免判据一格
（详见 `client-past-readiness-defect-20261108.md`）。

## 战斗读数

```
212.15 combat begin vulnerable=1 bossIntro=0
... hp 835 → 758 → 71 → 19（观察窗口 180 s 内的采样）
217.49 PILOT-OBSERVE status=INCOMPLETE(robot-native-observation) deathFrames=0 credits=0
260.39 post-kill hold role=A seconds=420     ← boss 在这里之后被打死
680.44 evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
  observerFinalized=1 teardown=ran status=INCOMPLETE(robot-native-observation)
  problem=- elapsed=660.2
```

`heartbeat` 的剪辑族全程 13 个（`m16_attack` / `uzi_attack` / `poison_attack` /
`grenade_attack` / `torch_in|out` / `teleport_in|out` / `move_left|right` / `idle`），
boss 全程在打玩家，不是静止靶。

客机侧同形：`done role=B stage=combat-client problem=- elapsed=1080.3`、`line4Kill=1`。

## 为什么观察窗口没覆盖击杀

`fixture.json` 的 `observationSeconds` 是 **180**，而 boss 战斗持续到 260 s 才结束。
夹具的采样循环 `while (Time.realtimeSinceStartup < until …)` 用这个值作上限，
180 s 一到就退出并写 verdict，之后 420 s 的 `post-kill hold` 期间不再采样。
所以 `deathFrames=0 credits=0` 是**采样窗口太短**，不是没有死亡演出。

这是夹具配置缺口，记在这里，本轮没有改（改完要再跑一窗才能说有效）。

## 客机 boss 副本呈现（新观察，未判定）

w3 客机观测在 447 s 才起（`PILOT-OBSERVE boss=- ... role=B`），
且 `clips=[]`、`death=0 gone=0`。`ROBOT-INSTANT set=1 ...
overrides=[etgm-host-past-scene]` 说明客机侧控制器存在。
客机是否呈现 boss 副本、以何种形式，本轮**没有判据也没有结论**——
`clips=[]` 只说明该夹具读的 animator 路径没读到，不能据此说客机没画 boss。

## 边界

- 产品改动已在 `57d7932f` 提交并验证；夹具本轮未改（除 w2 的走位泵，已在 `94bdb61e`）。
- 未改夹具判据、未放宽验收。
- 只停自己 `OWNED` 的 PID（w3: A=?, B=?，runner 记录在 result）。
- 未统计回收字节。

## 对票面的影响

**#621 第 3 项不勾。** 但本轮消除了一个跨票的产品级阻塞
（客机 Past 楼层永不就绪），并首次让双端把 Past boss 打完。这两件都不是验收，
是可复用的前置能力。
