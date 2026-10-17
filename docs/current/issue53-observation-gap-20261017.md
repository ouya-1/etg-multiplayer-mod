# #53 紫色枪巫 KnightBullet — 基础观察能力补齐（2026-10-17）

> **收口状态（同日晚更新）**：C1-C8 已全部实现并**实跑通过**，Motion 与 Performance 两种测量在同一被测身份 `ea55fab` 上各自 exit 0、四组结论全真、`unobserved`/`uncovered` 均为 0。交付回执与原始数值见 `issue53-knight-receipt-20261017.md`。本文下方保留的是**动工前的缺口核对**，其中「几何」一节仍是推算。

## 一句话

`w1-53-motion-20261017b` 那轮虽然生成了真实弹体对象，但**画面里没有任何弹幕**，用户在主屏看不到任何操作。对象存在 ≠ 屏幕可见。本轮先补基础观察能力，不扩大用例范围、不深挖轨迹评分边界。

## 核对结论（全部来自原始产物）

| # | 用户判断 | 原始证据 |
|---|---|---|
| 1 | `renderer.enabled` 不能当屏幕可见证据 | `RealPlayPurpleWizardInstance.cs:266`、`:313` 是全驱动唯一的 `visible` 定义，且直接喂给 `:781` 的通过判定。全仓库**没有任何 projectile-instance 驱动调用过 `CaptureProbeScreenshot`**。 |
| 2 | B 端 `runs: []` 也 `passed: true` | `:743-751`：B 的全部判词就是「我没跑根脚本」。`B/projectile-instance.json` 为 `"runs": []` + `"passed": true`。而 B 自己的帧序列有 **487 行 `worldProjectiles != 0`（峰值 5）**——远端弹体确实收到了，只是从没按 ID 核对过。 |
| 3 | 观察窗口不覆盖弹幕 | 弹幕循环 `:658-682` 在 `-ProjectileSeconds` 窗口 `:683-685` **之前**就跑完（每轮都等到全部 endTick），所以 20 秒窗口量的是空场。全场仅有两张 PNG，都来自通用 floor 循环 `RealPlayProbe.cs:804`，时间戳 `12:33:58.567`（frame 4617 / unscaled 29.5s），而弹体在 ~11.0s 就全部消亡。两张图都是**空房**。 |
| 4 | 结论必须分开 | 目前所有断言挤在一个 boolean 里；对象存在 / 画面可见 / 主客机同步 / 性能没有各自结论，缺样本还读成通过。 |

## 「画面里看不到弹幕」的可能根因：几何（**推算，非实测**）

> 更正（同日晚）：本节此前写成实测结论，**是过度断言**。原始产物里**不存在任何绝对世界坐标**——`realplay.log` 里 `PURPLE-WIZARD child ... pixel=5,12` 那个 `pixel` 是 `child.pixelOffsetX = offset.x * 16f`（`:304`），是**相对父弹的偏移**（十六分之一格），不是世界位置；`projectile-instance.json` 的 shot 行也完全没有位置字段。所以下面这条「在视野外」是从常量**推出来**的，没有在实活帧量过。实跑才是判据（`onScreenSamples=0` 才是证据）。

- 原生相机半高 = `Pixelator.cs:1198` → `NUM_MACRO_PIXELS_VERTICAL / 32` = `270/32` = **8.44 单位**（由常量推导，未实活测量），视野约 **30 × 16.9**。
- 驱动把玩家传送到 `center + (9,0)`（A）/ `center + (6,0)`（B）（`:605`），却把枪巫生成在 `center + (-16,-10)`（`:612`）。
- 据此推算，相对 A 端相机枪巫在**左 25 单位、下 10 单位**（A 若正对玩家居中）——即令 A 居中于玩家，也在水平方向外。这是**推算**：两个点都由常量算出，但没有任何一帧记录过它们的实际世界坐标。
- 并且 wrapper 传的是 `-CameraView native`，整房相机夹具被关闭（该夹具只认 `"room"`，见 `RealPlayRoomCamera.cs:34`），所以那轮**连一份 room-camera 轨迹都没有**（已在 `etgm-batch-int` 下全盘搜过 `room-camera-gate.tsv`，确无）。
- `run_real_play_probe.ps1` 自己默认 `-CameraView` 就是 `'room'`，是枪巫 wrapper 把它覆写成 `'native'` 的。整房夹具的 `ProbeRoomZoom`（`RealPlayRoomCamera.cs:55-64`）取 `requiredHeight = max(h+4, (w+4)/aspect)` = 40×30 房在 16:9 下 **34 单位**，视野 **69.5 × 69.5**，对比原生 30 × 16.9——能看到的区域大一倍多。
  - 但**整间房并不完全装得下**：房间 40 宽 ÷ 34×16/9=60.4 视宽 = 1.44 倍视宽，30 高 ÷ 34 = 1.77 倍视高。所以夹具看到的是以房间中心为心的 69.5×69.5 区域，四边各切掉一些。够用，但**不能**说成「整个房间装进屏幕」。
  - 而且 `room` 对实例票**无先例**（23 个实例 wrapper 全传 `native`，改后本票是第一个 `room`）。整房夹具在实机上确有工作记录（2026-10-11 那轮 37502 帧里 `applied=True` 14490 帧），但**在实例路径上从未跑过**，且那轮首要拒绝理由是 `input-override`（15831 帧）。已在源码核实 `WarpToPoint`（`decompiled/PlayerController.cs:3268-3290`）不碰 `m_disableInput`，故本票不应触发该项——但这是读出来的，不是跑出来的。

## 附带查实的测量口径缺陷（原第 16 条假失败）

`:854-873` 的「lateral offset cancels close to the player」用 `sample.playerDistance` 划分近/远，而该距离是 `PurpleWizardPlayerDistance`（`:412`）= 到 `player.specRigidbody.UnitCenter`（即 `PixelColliders[0]`）。但 `offsetError` 自己的 3 单位横向阈值用的是**另一个目标点**：`bullet.BulletManager.PlayerPosition()` → `AIBulletBank.PlayerPosition()` → `GetUnitCenter(ColliderType.HitBox)`（优先 `HitboxPixelCollider`）。两把尺子不一致，样本可以按一把「算近」、按另一把「在阈值外」。另外 `:868` 的守卫只挡了 `!sawClose` 和 `IsNaN(farBest)`，**没挡 `IsNaN(closeBest)`**，于是 `Math.Abs(NaN) <= x` 静默为假。该断言由我自己的复审修正提交 `246957f` 引入。

结论：这是**夹具测量缺陷，不是产品缺陷**。修法是把近/远判定改用与 `offsetError` 同一个目标点，并显式挡非有限值；不加新容差、不放宽容差、不删检查。

## 本轮要补的能力

- **C1** 真实屏幕证据：`visible` 正名为 `rendererEnabled`，新增 `WorldToViewportPoint` 视口判定（复用 `RealPlayEnemyVisuals.cs:256-260` 与 `RealPlayRoomCamera.cs:280-283` 的既有写法），逐弹记录 `onScreenSamples` / `firstOnScreenTick` / `lastOnScreenTick` 及所用相机几何。
- **C2** 夹具把弹幕框进画面：wrapper 改用 `-CameraView room`；把 `:605`/`:612` 的站位与生成点收进取景范围。不改原版攻击/预制体/碰撞/伤害/特效。
- **C3** B 端按 ID 真验证：枚举 `remoteProjectiles`，逐 id 记录 `spriteId`/精灵/`rendererEnabled`/视口内/位置轨迹，序列化到顶层 `remoteProjectiles`；A 端另出顶层 `hostIds`。收不到就是**未观测**，不是通过。wrapper 的 `clientIds` 改读新数据，空集算失败。
- **C4** 观察窗口覆盖弹幕：把发射移进 `-ProjectileSeconds` 窗口内，Motion 下窗口期间重复发射；空场段与弹幕段用 `BeginProjectileCasePhase` 分别记录；窗口内若没有「有弹」帧，记夹具未覆盖，不记通过。
- **C5** 四组独立结论 `objectExists` / `screenVisible` / `peersSync` / `performance`，另加 `unobserved` 清单；缺观测不得让 `passed` 为真。
- **C6** 修测量口径（见上），不加新容差。
- **C7** 把逐 tick `motion` 落盘，使失败可从交付 JSON 复算。
- **C8** 开火期间 A、B 两端真实截图：在弹幕存活帧调用既有 `CaptureProbeScreenshot`（`RealPlayCapture.cs:18`），保持 `-ScreenshotCapture unity`（进程内截图，不受副屏窗口位置影响），落盘前按 `DropInfoVisualHarness.cs:325` 的形状等待 PNG 落地，唯一命名，并把文件名/角色/轮次/帧/当时存活弹 id/字节数与 sha256 记进顶层 `inFireCaptures`；缺图记 `unobserved`。

## 身份与隔离

- 基线：`batch-int` tip `7fcb89e`。编辑隔离树 `etgm-w1-53-obs`（分支 `w1-53-obs`），从 `batch-int` 开出——**不能**用 workflow 的 `isolation:'worktree'`，因为它从 `main` 的 HEAD（`6ba986d`）开，而 `main` 根本没有 `tests/RealPlayPurpleWizardInstance.cs`（已实测确认：探针树 `wf_57496f82-9b6-...-1` HEAD = `6ba986d`，`no_driver`；`git diff main batch-int` 显示该文件 `+1101`）。
- 上一轮被测身份（留着对照）：候选 `local/issue4-20261017-123313080-8be8b480/`，DLL `D8DC4BF6DFB9EE09B4376937C2A7535CF2084C0882287E20B73483968342D9A`，源码 304 个。
- 字节约束：仓库 `.gitattributes` 固定 `* -text`，文件为混合历史行尾，**只能逐点编辑，禁止整文件重写**。
- 编译核验素材齐备：`csc.exe` 在 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\`，托管引用在 `EtG_Data\Managed\`，`-r` 产品 DLL 可用上面那个候选；引用集形状见 `tests/run_real_play_probe.ps1:388-390`（15 个游戏 DLL + `BepInEx.dll` + `0Harmony.dll`）。

## 补充查实（避免把错的东西写进检查）

- **`remoteProjectiles` 的值没有 `visual` 字段。** `NetworkProjectile`（`src/EtgMultiplayerProjectiles.cs:79-112`）只有 `id/projectile/owner/kind/template/module/variant/flags/position/velocity/damage/damageTypes/spriteId/angle/scale/sequence/reflection*/lastPacket/receivedAt/createdAt/motion`。`Member<tk2dBaseSprite>(entry.Value,"visual")` 是 **`localPlayerShots`/`teammateShots`** 的形状（见 `RealPlayProjectileVisuals.cs:200-215`），不是 `remoteProjectiles` 的。远端精灵要从副本自己的 `Projectile` 上取：`Member<Projectile>(state,"projectile")` → `projectile.sprite`（照抄 `RealPlayProjectileVisuals.cs:114-139` 的空值守卫结构）。
- **B 端可达的 id 映射是 `remoteProjectileIds`，不是 `hostProjectileIds`。** 驱动的 `RefreshPurpleWizardId`（`:420-426`）写死了 `hostProjectileIds`（权威表），客机上解析不出任何东西。兄弟驱动已选对：`role == "A" ? "hostProjectileIds" : "remoteProjectileIds"`（`RealPlayChancebulonInstance.cs:219`、`RealPlayBulletKingInstance.cs:183-184`）。产品侧注册点 `src/EtgMultiplayerProjectiles.cs:1136-1137`。
- **已有客机轨迹模式可抄**：`RealPlayProjectileInstance.ObserveInstanceReplicas`——走 `remoteProjectileIds` → worldId → `specRigidbody.UnitCenter` 逐帧记录，含轴向反转/min/max/排空。
- **`camera.cullingMask` 不能当可见性证据**：`Pixelator` 每帧渲染后把游戏相机的 mask 清零（`decompiled/Pixelator.cs:1711`、`:2026`），所以 Update/LateUpdate 时刻采到的恒为 0——这正是记录里两端 `cameraMask: 0`、`EnemyVisualRow.cameraLayerVisible` 无用（该轮 `totalSprites: 0, rows: []`）的原因。**不得**为枪巫加 cullingMask/图层可见性字段或检查；也**不得**从 `cameraMask: 0` 推断「相机把弹体剔除了」。C1 只用 `WorldToViewportPoint` 谓词。
- **全仓库没有任何 projectile 代码用过 `Renderer.isVisible` / `camera.WorldToViewportPoint` / `cullingMask`**；`WorldToViewportPoint`/`isVisible` 只出现在敌人（`RealPlayEnemyVisuals.cs:238-262`）和房间/相机（`RealPlayRoomCamera.cs:280-283`）。弹药实例路径上是 `NONE_FOUND`，所以 C1 确实是新地，要小、要抄那两段既有写法。
- **C2 的几何可复用件**：`InstanceBoundsClearance`（`RealPlayProjectileInstance.cs:309-321`，夹取通道采样）+ `ProbeRoomZoom`（`RealPlayRoomCamera.cs:55-64`）。竞技场几何/通道身份已有常量与 `Validate`（`RealPlayProjectileInstanceArena.cs:119-141`、`:314-356`），**不得**改竞技场身份——`Validate` 和 wrapper 的双端身份比对都依赖它。
- 相机包络（原生变焦）＝ **30 × 16.875 世界单位**（半高 `NUM_MACRO_PIXELS_VERTICAL/32` = 8.4375，半宽 = 半高 × aspect）。此数由常量推导，**未**在实活帧测量，所以 C1 代码仍须逐弹记录**实际**的 `orthographicSize`/`aspect`，不要假定该推导值。
- 上一轮**在证据上**就是不够的：`capture-summary.json` 的 `requested` 为 **0**，两端都没有开火期画面（A 端那张 `floor1.png` 比首个 knight 生成早约 5 秒、B 端早约 27 秒），所以**必须新跑一轮**才能拿到开火期图像；已有产物无法用来证明屏幕可见性。
- **`-CameraView room` 对实例票是无先例的**：23 个实例 wrapper **全部**传 `-CameraView native`，没有一个传 `room`。runner 自己默认是 `room`，是每个 wrapper 各自覆写成 `native` 的。C2 改用 `room` 会让 #53 走上没有实例票走过的路，所以必须让驱动**记录那段时间相机是否真由整房夹具接管**（既有 `room-camera-gate.tsv` 的 `applied` 列与 `RecordProbeCameraCapture` 的 `fixture`/`native` 归属列），接管失败要进 `unobserved`，不能静静出一张原生变焦、仍然切掉枪巫的图。已核 `ProbeRoomCameraAllowed`（`RealPlayRoomCamera.cs:66-76`）在实例路径上没有冲突：实例驱动完全不碰 `OverridePosition`/`SetZoomScale`/`ManualControl`/`OverrideZoomScale`。
