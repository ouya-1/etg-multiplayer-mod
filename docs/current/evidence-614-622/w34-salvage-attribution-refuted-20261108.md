# w34：`Salvage` 归因**被证伪**——客机本地那份早就关掉了

## 决定性读数（w34，13:05:14，客机 `PAST-QUAD-DIAG local`）

`names=` 逐条（截取 `FloatingCrap` 部分，前缀统一为
`PilotPastController/Room_Pilot_End_Room[0]/EndingRoom_Pilot(Clone)[0]//`）：

```
...//FloatingCrap/                 = 0
...//FloatingCrap/Gemerald[0]/     = 0
...//FloatingCrap/Gemerald (1)[0]/ = 0
...//FloatingCrap/Gemerald (2)[0]/ = 0
...//FloatingCrap/Gemerald (3)[0]/ = 0
...//FloatingCrap/Gemerald (4)[0]/ = 0
...//FloatingCrap/Salvage (1)[0]/  = 0
...//FloatingCrap/Salvage (2)[0]/  = 0
...//FloatingCrap/Salvage (3)[0]/  = 0
...//FloatingCrap/Salvage (4)[0]/  = 0
...//FloatingCrap/Salvage (5)[0]/  = 0
...//Quad/                         = 1
```

**`Salvage` 的 renderer 全部 `enabled=0`。**

## 这证伪了什么

`w32-client-extra-salvage-20261108.md` 里的归因是：

> 客机跳过了 `PilotPastController.Start()` 的完整开场协程，
> 所以 `ToggleFriendAndJunk(false)`（`:157`）从未执行，
> `Salvage` 的 `renderer.enabled` 保持 prefab 的 `true`。

**实测是 `0`，不是 `1`。** 那条归因不成立。

## 为什么它会变成 0

`RegisterPastSceneObject` 把 `FloatingCrap` 及其子物体登记进
`localPastSceneSources` 之后，`TickPastScene` 的「本地原件让位给远端复制品」循环
（`src/EtgMultiplayerPastScene.cs:641-642`）会把**登记过的** renderer 全设成
`enabled = false`（`Quad` 除外，那是上一处修复）。

**所以客机的本地方块是被这条循环关掉的，不是被跳过的协程漏掉的。**

## 那画面上那两块是什么

**未知。** 现在可以排除：

- 不是 `Salvage` 的本地原件（已关）
- 不是 `Salvage` 的远端复制品（主机侧 `frame.Visible` 为 false，
  因为主机的 `ToggleFriendAndJunk(false)` 已经把 `renderer.enabled` 设为 0）

两者都被排除了，但画面上确实有东西。可能性：

1. 是 `Gemerald` 或别的 `FloatingCrap` 子物体（也在表里且 `=0`，同样排除）
2. 是**别的对象**——比如 `Sprite0` 系列、`Planet`、`Salvage` 之外的美术资源
3. 我把截图里的方块**看错了位置或归属**

**第 3 种最有可能，而且我没有任何读数支持前两种。**
两张截图我都是肉眼比对，没有像素级定位。

## 结论

- **「客机多出 `Salvage`」这条主张撤回。** 它是从肉眼看图 + 未验证的归因推出来的。
- 客机的 `FloatingCrap` 相关 renderer **全部已正确关闭**，这部分工作正常。
- `Quad/ = 1` 与上一处修复（`3ba600fb`）一致，背景板保持可见。

## 教训

这是本轮第三次「先推断后验证」被自己的读数推翻（前两次：几何为空、
激光缺失）。共同点是：**看着截图/静态代码就下结论，没有先去读那个对象
自己的状态**。w34 这一条 `names=` 是唯一直接证据，它一出来结论就翻了。

## 边界

- 只有 w34 一个窗口的 `names=` 读数。
- 画面那两块方块的真实身份**仍未确定**；本轮不再追。
- `Salvage` 缺 `(0)` 编号那条（bundle 有 6 个、表里 5 个）未查。
