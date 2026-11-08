# w45：`Timefall_Collection` 补加载生效，客机贴图失败归零

日期：2026-11-08
候选：`d61a9493`（含 Timefall 补加载 `641fe114` + 漂移判据）
窗口：`build/native-619-w45`（runner 在 450s 判 `INCOMPLETE A`，未到 `PilotWriteVerdict`）

## 对照 w43（同一个缺失）

| 读数 | w43 | w45 |
|---|---|---|
| 客机 `PAST-SCENE texture unavailable: Timefall_Collection` | **7556** | **0** |
| 客机 `texture unavailable` 合计 | 7556 | **0** |

**`641fe114` 的补加载路径生效了。** 那个 collection 没有 `<名字>.prefab`
容器路径（它是 bundle 里的游离根对象，father=0、无 container 条目），
但被 `timefallcorpse.prefab` 根 GO 的 `tk2dSprite.collection` 直接引用；
按那个 prefab 加载一次后按名重扫即可取到。

## 同窗口的其他读数

- 光柱图集仍是 `ts1024x1024`，与 w43 一致。
- **boss 被打死**：`335.18 boss health zero frame=39221 fightSeconds=119.5`。
- **两端都进 credits**：客机 340.80s / 主机 350.69s。
  与 w44（340.75 / 350.98）几乎相同，两次独立窗口复现同一模式。

## 这一窗没验到什么

- **漂移判据没跑到**：`PilotWriteVerdict` 在观察窗结束时才执行，
  而 runner 在 450s 就以 `INCOMPLETE A` 收尾，没有 `PILOT-OBSERVE status=` 行。
  所以 `d61a9493` 的 `drifted=` 仍是**未验证**。
- **小飞机可见性修复（`1e006258` 之后的 `PlayerSprite` 提升）未验**：
  这一窗用的是旧 DLL。

## 边界

- `unavailable=0` 只说明贴图解析成功，不证明结局段画面正确。
- 未取得本窗口截图。
