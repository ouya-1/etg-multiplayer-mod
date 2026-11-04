# #87 驱动 `ShootBehavior`：从「行为起不来」到「行为跑了但 VFX 池零触发」（2026-11-06）

关联 [#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)。

上一轮把具名 VFX 量具接上了，但 `plays=0`——因为夹具从不驱动会播
`bong`/`shoot`/`spin` 剪辑的行为。这一轮把 `ShootBehavior` 驱动起来。

## 一、`ShootBehavior` 怎么找

昵称不在 `ShootBehavior` 上。prefab 的 `BehaviorSpeculator.AttackBehaviors` 顶层是
`AttackBehaviorGroup`，昵称在它的 item 上（`decompiled/AttackBehaviorGroup.cs:9-16`）：

```csharp
public class AttackGroupItem
{
    [InspectorName("Nickname")] public string NickName;
    public float Probability = 1f;
    public AttackBehaviorBase Behavior;
}
```

所以必须走 group 的 item 列表。按昵称挑（不按下标、不按类型——五个全是 `ShootBehavior`）：

| NickName | 关键字段 |
|---|---|
| Spiral Bong | `TellAnimation=bong`、`BulletScript=MineFlayerBong1` |
| Shoot | `TellAnimation=shoot`、`BulletScript=MineFlayerShoot1` |
| Mines (Circle) | `FireAnimation=spin`、`GroupName=mines` |

注意 `bong`/`shoot` **不是剪辑名**，是 `DirectionalAnimation` 名，实际解析到
`mine_flayer_bong_attack` / `mine_flayer_shoot_attack`（prefab 的剪辑库里没有叫 `bong` 的剪辑）。

## 二、三层失败，逐层剥

### 第一层：`Update()` 恒返回 Continue，但 `IsReady()` 读 true

窗口 `native87shoot6` 的读数：

```
ready=True  readyAtUpdate=True  gateRange=0.0  gateMinRange=0.0
gateGroupName=-  gateGroupCooldown=-1.0
result=Continue   continueFrames=725
```

所有门都过了，却持续 725 帧返回 Continue。

**根因**：`ShootBehavior.Update()` 的 `:325` 查的是 **`m_behaviorSpeculator.TargetRigidbody`**，
那个属性转发到 speculator 自己的 `m_aiActor`（`BehaviorSpeculator.cs:219-232`）。
而 `m_aiActor` 只在 `BehaviorSpeculator.Start()`（`:280-283`）里赋值。

夹具 spawn 后立刻把 speculator 关掉（`RealPlayBossPresentationMineflayerDrive.cs:292`），
`Start` 没跑 ⇒ `m_aiActor` 为 null ⇒ 那里恒返回 Continue。

**与 `IsReady()` 的矛盾**：`IsReady()` 用的是**另一个**字段
（`BehaviorBase.m_aiActor`，由行为自己的 `Init` 设）。两个字段来源不同，
所以出现「外部调 `IsReady()` 得 true、`Update()` 里按无目标早退」。

修：反射把 speculator 缺的 `m_aiActor` 补上。只补这一个引用，不跑它整段 `Start`
（那段会订阅死亡事件、设朝向、起行为树）。

### 第二层：异常在我自己的代码里

补完 `m_aiActor` 后 `problem` 变成
`KeyNotFoundException: The given key was not present in the dictionary`，
栈顶落在 `MineflayerRunShootRound` —— 是**我写的**计数器：

```csharp
round["continueFrames"] = Convert.ToInt32(round["continueFrames"] == null ? 0 : ...) + 1;
```

`Dictionary` 索引器在键不存在时**抛异常**，不是返回 null。改成 `TryGetValue`。

这一条记在文里，因为它两次把栈顶指向看似产品的位置。

### 第三层：行为起来了，VFX 池仍零触发

窗口 `native87shoot8`（`PASS_NATIVE 57/0/0`）：

```
A  Spiral Bong  repaired=True  result=RunContinuous  frames=218
   Shoot        repaired=None  result=RunContinuous  frames=348
B  （不驱动，只读）
两端 pool poof/bong/shoot：plays=0  stops=0  maxLive=0  first=-1
```

`RunContinuous` 起并跑了 218/348 帧，说明 `WaitingForTell` 段在跑、`TellAnimation` 确实播了
（`ContinuousUpdate` 在 `WaitingForTell` 里返回 Continue 直到 `!m_aiAnimator.IsPlaying(TellAnimation)`）。
但三个池的 `activeInHierarchy` 计数全程 0。

## 三、为什么还没触发（已排除的与待排除的）

已排除：

- 池配置正常：prefab 直读 `poof`/`bong`/`shoot` 各 `type=Single`、各 1 个 effect、anchor 非空；
- 量具用的 API 与原生一致：`VFXPool.ForEach`（`decompiled/VFXPool.cs:82-88`）遍历 `effects`，
  与 `PlayVfx` 的 `SpawnAtLocalPosition(... keepReferences: true)` 同一批对象；
- 剪辑确实在播（`RunContinuous` 帧数即证据）；
- `bong`/`shoot` 能解析到真实剪辑（方向动画名 → `mine_flayer_*_attack`）。

**待排除**：`tk2dSpriteAnimator` 的帧事件（`ProcessEvents`，`decompiled/tk2dSpriteAnimator.cs:963-969`）
是否真的走到了 `aiAnimator.PlayVfx`。这一步需要观测 `AIAnimator.PlayVfx` 的**调用**，
而不是池的结果。

`AIAnimator.OnPlayVfx` 是 public 委托字段（`:196`），但在夹具里直接 `+=` 会与产品自己的
订阅串在一起；本夹具已有的做法是装 Harmony postfix（`MeduziVfxPlayPostfix` 同款）。
这一轮没做，留作下一步。

## 四、结论

| 项 | 状态 |
|---|---|
| `ShootBehavior` 定位（NickName 在 group item 上） | 完成 |
| speculator `m_aiActor` 接线 | 补上（夹具补自己的接线） |
| 三层失败 | 全部定位并修 |
| 行为起得来 | 是（218/348 帧 `RunContinuous`） |
| 具名 VFX 池 | **仍未触发**，下一步观测 `AIAnimator.PlayVfx` 调用点 |

#87 的「粒子/材质」格**仍未闭合**。

## 五、边界

- 全部改动在夹具；**产品源码一行未动**。
- 反射补 `m_aiActor` 是补夹具自己的接线（speculator 的 `Start` 被夹具关掉了），
  不是绕过产品逻辑——`Update()` 走的仍是原版那段代码。
- 本轮窗口 `native87shoot8` 的 57 项判据全过，但它们不覆盖具名 VFX（那格还没有判据）。

## 六、清理

| | 处理 |
|---|---|
| `native87shoot1`~`shoot7` | 全部整目录删除（都是诊断中间窗） |
| `native87shoot8`（成功窗） | 5 MB，保留两端收据与 `wrapper-result.json` |
| `native87vfx1`（上一轮） | 3 MB，保留 |

删后重跑 `analyze_mineflayer.py` 仍 `PASS_NATIVE 57/0/0`。
