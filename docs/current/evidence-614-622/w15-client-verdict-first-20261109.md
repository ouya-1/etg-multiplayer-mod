# w15：客机 verdict 首次产出，`pastViews` 从 0 变 283（2026-11-09）

## 窗口

`build/native-621-robot-w15`，含 `a87d1c2c`（等 observer）、`66c8682c`（客机等 replica）、
`bb129657`（客机判据）、`16c5e281`（pastViews 采样）、`dad3a8b5`（血条收尾），
以及 `2936c297` 的 Pilot 夹具修复（本窗口不涉及）与 `e7834254`（同上）。

**`result.json` → `status=PASS`、`failure=` 空。**

## 两处判据第一次真正工作

**客机 verdict 产出**（此前 w11–w14 一直是 0 条）：

```
A  PILOT-OBSERVE status=NATIVE_OBSERVED_REVIEW_REQUIRED deathFrames=104 credits=1
B  PILOT-OBSERVE status=INCOMPLETE(robot-native-observation) deathFrames=0 credits=0
B  条数 = 2（修复前恒为 0）
```

**客机 Past-scene 采样**（`16c5e281` 的直接效果）：

```
w13  B 最后心跳  pastViews=0/0on      （采样被 actor==null 挡掉，从未执行）
w15  B 最后心跳  pastViews=283/283on  （283 个 view，全部 activeInHierarchy）
```

产品自己的 `PAST-SCENE views=234`（w13）/ 本窗口同量级 —— 两个数终于对得上。
这说明「客机把 Past 场景画出来了」这件事现在有夹具读数支撑，不再只能靠产品计数器。

## 但 status 仍是 INCOMPLETE，原因是判据用错了对象

`credits=0` 不是产品缺陷。主机的结局走 `TimeTubeCreditsController`；
客机**不走**——它收到主机推的 PAST-SCENE `Credits` 帧
（`src/EtgMultiplayerPastScene.cs:896-897` 把主机的 `IsTimeTubing` 当 `Values[7]` 发出来），
然后由产品自己的结算面接手。

证据（同一窗口，产品自己打的）：

```
B  settlement visible on paused=True finalized=False pending=True retired=False frame=48215
B  Normal victory entered custom multiplayer settlement.
```

所以客机读**本地**静态属性 `TimeTubeCreditsController.IsTimeTubing` 恒假，
判据与产品流程错配。w13 与 w15 的 `credits=0` 是同一件事，与我的改动无关。

## 时间线（关键行号）

```
B  7802  settlement visible on ... frame=48215
B  8779  PILOT-OBSERVE heartbeat（最后一条）
B  8834  PILOT-OBSERVE status=INCOMPLETE(...)
B  9029  BOSS-FIXTURE done
```

observer 在结算之后还跑了约 977 行才写 verdict —— **不是被抢跑**，
是判据本身对客机恒假。

## 修复

`2a47d4ae`：主机读 `IsTimeTubing`、客机读产品的 `settlementVisible`。
w16 验证。

## 边界

- `line1Room..line4Kill all=1` 两端成立（夹具主流程判据）。
- 本窗口不改变任何产品代码；两处都是夹具判据。
- `status` 字段在 w16 之前仍不可用于客机验收。
