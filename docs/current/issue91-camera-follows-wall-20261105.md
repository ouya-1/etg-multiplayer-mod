# #91 Wallmonger：摄像机跟随判据的期望公式不成立（2026-11-05）

关联 [#91](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/91)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

本轮只改分析器判据，**产品源码与夹具一行未动**，也没有开新原生窗——
用的是已保留的 `native91vfxch-20261104` 收据。

## 一、原来的判据是什么

`analyze_wallmonger.py` 的 `camera-follows-wall` 比较夹具算出的期望机位与
本端 `MainCameraController.OverridePosition.y`：

```python
if rows <= 0 or (bad != 0 and not clamped):
    FAIL_NATIVE(camera-follows-wall)
```

期望值来自 `DemonWallMovementBehavior.cs:45` 的公式
`m_startCameraY - m_timer * speed`（再与 `房间底部 + orthoSize` 取 max）。

## 二、两个问题

### 问题一：`clamped` 整片豁免掩盖了读数

`native91vfxch-20261104` 是 `clamped=True`，于是 **892/895 个坏行被整片豁免**，
窗口报 `PASS_OFFLINE 55/0`。夹墙前那 4 行里已经有 3 行坏（残差 0.05 → 0.25 随帧增大）。

豁免的理由是「夹墙后墙的位移公式不成立」。但摄像机公式与墙位移公式是两件事，
不该被同一条豁免一起吞掉。

### 问题二：期望公式本身也不成立

去掉豁免后暴露出 892 个坏行。但深查发现**不是产品不跟随**，而是期望值算错了：

```
期望值：48.00 → 39.44，单调下降，0 次回升
实写 override：44.17 → 42.29 → 45.94 → 37.39，非单调，最大差 6.5
```

一个只有 `start - t*speed` 的单调公式不可能产生非单调的实写值 ⇒
**还存在另一个写 `OverridePosition` 的路径**。我查了 `CameraController` 的
`UpdateOverridePosition` 与 `DemonWallController` 的两处写点，在本窗口条件下都不应触发，
所以那个写者**尚未定性**。

在定性之前，拿这个公式判「不一致」就是把量具缺陷报成产品缺陷。

## 三、本轮改法

- `clamped` 豁免**删除**（它两头都不可信：不夹时报假红、夹时全豁免）。
- 该判据**降级为只读**：`wallMatchRows` 必须有行（否则判红），
  `wallMatchBadRows` 与最大残差照发但**不做判定**。
- 自检从 20 项增到 **22 项**，新增两条负控：

```
camera-no-rows                          -> FAIL_NATIVE
camera-residual-is-reading-not-verdict  -> PASS_OFFLINE
```

第二条锁住「残差大不判过」，防止这条判据被当成隐式通过。

## 四、仍未闭合

- **摄像机跟随仍未验收**：期望公式的第二个写者没找到，所以这一维现在**没有有效判据**，
  只有读数。它既不能判过，也不算已失败。
- `UNCOVERED(arena-clamp-wall-formula)` 仍在：arena 房 40×30，墙只走 6.07 单位就被夹住，
  而公式预期 25.52。这是房型限制，要消除需要更大的房型（属于夹具改造，不是产品）。
- #91 的其余维度（入场相位 0..5、墙 STRICT 458 对、音效 A=B=22、VFX 两端一致、
  死亡眼睛 5/5 与油 12/12）读数都在，本轮**不改动**它们。

## 五、边界

- 本轮没有开新原生窗，也没有改夹具；结论只针对分析器判据的正确性。
- 「降级为只读」不是「判过」：这一维在找到第二个写者之前，票面不应勾。
- 旧窗口的 `PASS_OFFLINE 55/0` 是**被豁免撑起来的**，不能当作这一维已验收的证据。
