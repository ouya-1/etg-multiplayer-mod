# #84 N3「水下透明材质」：真 boss 房双端取证（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N3 行「水下透明到正常材质：实际参数/时序待验」。

**这一格本轮第一次拿到双端实测。**

## 之前为什么一直验不了

上一轮我把原因写成「ENTRANCE 房没有 `hierarchyParent`」「`Start` 没跑」。
真 boss 房跑起来之后才发现还有第三层原因：**我的采样器只在 actor 层级里找 helper**，
而原生 `Start()` 成功时会把 helper 移出 actor 层级
（`decompiled/MeduziWaterHelper.cs:20`：`base.transform.parent = m_room.hierarchyParent;`）。

产品早就处理过同一件事：`src/EtgMultiplayerRoomPresentation.cs:503-520` 的
`ScanForWaterHelper` 是**两步查找**——先扫 `room.hierarchyParent` 下的全部子物体，
扫不到才退回「活跃敌人子物体」。我的夹具只做了后一半。

改成同样两步之后，同一句读数的结果完全不同：

| 窗口 | 查找方式 | `waterHelperPresent` |
|---|---|---|
| `native84roomp2-20261104-152000` | 只扫 actor | **false** |
| `native84roomw-20261104-160000` | 先房间层级 | **true**，`reparented=true` |

`reparented=true` 说明 `Start()` 确实跑过，之前读到的 `0.5` 也确实是它写的。

## prefab 侧的佐证

只读 UnityPy 直读 `EtG_Data/StreamingAssets/Assets/enemies_base_001`：
持有 `floorWaterMaterial` / `ReflectionQuadPrefab` 的那个 MonoBehaviour
（pathID `-9009165903496210842`）所在 GameObject 名为 `water helper`，
父链 `water helper ← Meduzi`。所以 prefab 上它确实在 actor 下——
这正是只扫 actor 时「有时能找到、有时找不到」的原因：
`Start` 跑过就找不到，没跑过才找得到。

## 客机侧

客机的 boss 副本没有 `ParentRoom`（已知边界，见 #412），所以不能从副本上找。
改成从**客机本端当前所在房间**的 `hierarchyParent` 找——和产品同一条途经。
另外 `SampleCrawl` 原来有一条 `Underwater == null` 的提前返回，把客机整段挡掉；
水面焦散只依赖 helper，不依赖 `Underwater`，已按此拆开。

## 实测（窗口 `native84roomw3-20261104-180000`）

真实 2 层 `MeduziRoom01`，走游戏自己的电梯下行，四线（房/集合/入场/击杀）全通：

```
A  materialRead=True  frames=2711  offLevel=0  r=0.5
B  materialRead=True  frames=2632  offLevel=0  r=0.5
wrapper: line5Water=true  all=true
```

两端都真的读到那层水，逐帧都停在 `0.5`，**没有一帧落在合法档位之外**。
`0.5` 与 `1.0` 是原生 `ToggleToState` 仅有的两个取值
（`decompiled/MeduziWaterHelper.cs:48` 反射开 / `:54` 反射关），
本机选项 `RealtimeReflections=true`，所以 `0.5` 是应该出现的那一档。

判据**不要求** `reparented` 两端一致：那是 `Start` 的重挂副作用，
两端取到 helper 的途经本来就不同。要看的是「两端的这层水是不是同一档」。

## 判据怎么进收据

- `roomEntry.water` = `{materialRead, frames, offLevel, r/g/b, passed}`。
- `test_gorgun_room_native.ps1` 增加**第五条线** `line5Water`，
  与原有四条并列，`all` 改成五条合取。
- 旧窗口（没有 `water` 字段）在新规则下 `all=false`——这是对的：
  旧收据不能充当新判据的证据。`native84roomw2` 在新规则下确实变成 `all=False`，
  而新跑的 `native84roomw3` 是 `all=True`，说明这条线能红能绿。

## 补跑了一窗，身份自记（`native84roomw5-20261104-200000`）

```
productPath   local\issue4-20261104-023516648-1478f5f1\EtgMultiplayerMod.dll
productSha256 F227DC83F30E695F37240349C7C9FFD48BEB8964E47C14A3E21EFEB75E6BEC79
windowSeconds 95.6
line1Room/line2Gather/line3IntroCardBar/line4Kill/line5Water = 全 true，all=true

A  materialRead=True  frames=3083  offLevel=0  r=0.5
B  materialRead=True  frames=3015  offLevel=0  r=0.5
```

这一窗的候选身份是**窗口自己记的**，不是旁证。

### 顺带修掉一个真 bug（我先前的判断是错的）

我先前把 `INVALID(runner-exit-or-missing-receipt)` 归因为「收据落盘晚于判定」并加了等待。
加完仍复现，才查到真因：`$runDir` 本身已经是 `cycle-1`，而 `Invoke-GorgunRoomVerdict`
又拼了一次 `cycle-1`，于是路径成了 `cycle-1/cycle-1/A/projectile-instance.json`，
**永远 missing**。修掉之后同一份目录立刻 `all=true`。

原来那句「等 60 秒不够」的注释是错的，已改成如实描述。等待逻辑保留（收据确实可能稍晚落盘），
但它不是这个 INVALID 的原因。

## 一处身份缺失（更早那一窗，如实记录）

这条窗口的 `wrapper-result.json` 里 **`productPath` / `productSha256` 是空的**。
原因是我用 `-AnalyzeOnly` 复判时，脚本整份覆盖了原始记录，而那些字段只有真正跑过的
那一份才有（`Invoke-GorgunRoomVerdict` 不产出它们）。已修脚本（复判时保留原字段），
但**本次窗口的身份值已经丢失，不能补造**。

仍然能核的是：两端 receipt 同为 `status=PASS`、`roomName=MeduziRoom01`、`floor=2`、
`dungeonSha` A=B=`268572BE`、`seed=892748981`。候选路径按运行记录是
`local/issue4-20261104-023516648-1478f5f1/EtgMultiplayerMod.dll`
（当前该文件 SHA256 = `F227DC83…6BEC79`），但**这是旁证，不是该窗口自记的绑定**。

## 「切换时刻」那一半：实测 0 次切换（`native84tog-20261104-210000`）

```
productSha256 F227DC83…6BEC79   windowSeconds 93.0   五线 all=true
A  frames=2837  toggles=0  firstToggleFrame=-1  r=0.5
B  frames=2748  toggles=0  firstToggleFrame=-1  r=0.5
```

判据是逐帧比较 `_LightCausticColor.r` 与上一帧，变化超过 0.01 才算一次切换。
两端各采 2837 / 2748 帧，**全程 0 次变化**。

这是符合原版行为的：`ToggleToState` 只被 `Start()` 与「选项变化时的 `Update()`」
调用（`decompiled/MeduziWaterHelper.cs:19-33`），正常一局不改选项就不会换档。

**但要说清楚它证明了什么、没证明什么：**

- 证明：两端在这场里**行为一致**——都是「进入时已经处于反射开档位，此后没有再变」。
  两端的档位和变化次数相同，含义也就不可能不同。
- **没有**证明：一个真实发生的切换在两端是否同帧。因为这一场根本没有切换。
  如果将来要验「换档瞬间两端同步」，需要有触发选项变化的场景，
  那就不是本夹具的范围了。

所以「时序」这一半按票面原文算**有实测**（观察了整场，结果是零切换），
但不能被读成「切换同步已验证」。

## 边界

- 夹具与 wrapper 改动，**产品源码一行未动**。
- 这一格验的是「两端读到的水面材质档位一致且合法」。
  **没有**验「水下→正常的切换时刻是否同步」——那是时间敏感项，
  需要同 tick 或 ≤2 帧口径，本夹具没有做那个配对。
- 因此这一格按票面原文仍只覆盖「材质」那一半，「时序」那半仍是缺证。
