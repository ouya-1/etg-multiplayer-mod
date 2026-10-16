# 原生运行记录 #40（2026-10-17）

**票**：#40 `[弹幕组件待核] InputGuidedProjectile：玩家输入持续制导`
**用例 id**：`input-guided-owner-aim`；**条目 id**：`PRJ-PLAYER-INPUT-GUIDED`
**测量**：Motion（本票原生主路径）；`seconds=20`、`throws=6`、两角色 A/B

## 一、被测身份（冻结，运行前后一致）

| 项 | 值 |
| --- | --- |
| 上游提交 | `a330223aad9c6513fa71424255c12bfd1b059e0b` |
| 被测身份提交（worktree HEAD） | `9e5da04d25163f8e9dc8fe76455422a7700eef1c` |
| 被测身份目录 | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-batch-int` |
| `-ProductPath` | `etgm-batch-int\local\issue4-20261017-045839877-539ff3e5\EtgMultiplayerMod.dll` |
| 产品 DLL SHA256 | `631935319FAE897FEF38FBC2B6FEB12FE02F1F571AB8E21FBB6DC32C88C60C53` |
| 候选源摘要 | 304 文件 / `C72AC3285421E5EA44EB994F85FA55A9341AA3ED2B6F77C2BA2C8294323AD9E0` |
| 夹具（instance case）SHA256 | `282EE3459E8DD71538F9BF181A84A00FA25C1537E5057554EBCCD05B91C328B9` |
| wrapper SHA256 | `6534801D0615763F7ABF3C318802F8D7A52785DD1EB5D25AA3F2482108702399` |
| runner SHA256 | `1EE3D3B892E06703820AF13D8E1F40DDF0192FF6C706A19C4DF4015C0E137335` |

以上身份在运行期间**未再改动**；wrapper 内含「冻结输入变更即报错」的前后校验，未触发。

## 二、逐字命令

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile `
  -File 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-batch-int\tests\test_input_guided_owner_aim_native.ps1' `
  -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-batch-int\local\issue4-20261017-045839877-539ff3e5\EtgMultiplayerMod.dll' `
  -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-batch-int\build\native40-20261017-0520' `
  -Measurement Motion -Throws 6 -Seconds 20
```

wrapper 内部再以 `& $pwsh @arguments` 调 `run_real_play_probe.ps1`
（`-LaunchGame -UserAuthorizedLive -SaveProtectionWaived -ProductPath ... -ProjectileInstance input-guided-owner-aim -ProjectileInstanceArena -RoleCount 2 -DifferentCharacters -ClockSource product -CameraView native -GraphicsBackend native -ScreenshotCapture unity -TimeoutSeconds 360`）。

启动命令行（`native\A\launch.json` 逐字）：`-windowed -screen-width 960 -screen-height 540 -screen-fullscreen 0 -etgm-real-character PlayerGuide -etgm-projectile-instance input-guided-owner-aim -etgm-projectile-observation motion` 等。

## 三、原始输出（关键行，逐字）

runner 终态：

```
RUN ...\native40-20261017-0520\native
OWNED A PID=27804
OWNED B PID=39288
REJECTED PROBE_FAILED A: FAIL System.InvalidOperationException: original input-guided dumbfire/owner-aim observations recorded
  at RealPlayProbe.Check (Boolean ok, System.String text)
  at RealPlayProbe+<InputGuidedOwnerAimChecks>d__4ec.MoveNext ()
EXPERIENCE_REPORT ...\experience-20261017-050207-804
Exception: tests\run_real_play_probe.ps1:1036
Real play probe rejected: PROBE_FAILED A ... . Evidence: ...\native40-20261017-0520\native
```

角色 A 的 11 条 check（`native\A\realplay.log:124-134`，逐字）：

```
63.98 INPUT-GUIDED-CHECK True  a running Gun carries the original InputGuidedProjectile configuration
63.98 INPUT-GUIDED-CHECK True  the discovered prefab publishes a real speed and trackingSpeed (not the source defaults)
63.98 INPUT-GUIDED-CHECK False bounded evidence has no dropped rows or frames rowsDropped=2469 frameDrops=0
63.98 INPUT-GUIDED-CHECK True  the other peer's replicated input-guided IDs were really observed count=0
63.98 INPUT-GUIDED-CHECK True  this peer's own shooter really created original input-guided projectiles created=2
63.98 INPUT-GUIDED-CHECK True  no unbound or duplicate native input-guided projectile unbound=0 duplicate=0
63.98 INPUT-GUIDED-CHECK True  the original really left the dumbfire phase and turned (measured onset vs the prefab dumbfireTime)
63.98 INPUT-GUIDED-CHECK True  every per-frame turn stayed inside the original trackingSpeed * deltaTime bound violated=False
63.98 INPUT-GUIDED-CHECK True  the original turned toward its OWN shooter's driven aim source
63.98 INPUT-GUIDED-CHECK False the original projectiles really ended ended=0 of 2
63.98 INPUT-GUIDED-CHECK True  Motion sampled the original trajectory for at least one object sampled=2
```

开火 / 生成（`native\A\realplay.log:106-123`，逐字）：

```
28.66 INPUT-GUIDED-CONFIG gunId=372 gun=Nikita module=0 variant=0 charged=False prefab=WireGuided_Missile speed=10 damage=100 range=200 tracking=240 dumbfire=0.1 player=True tiles=True sprite= material= components=UnityEngine.Transform;SpeculativeRigidbody;ExplosiveModifier;InputGuidedProjectile;ScalingProjectileModifier source=PickupObjectDatabase.Instance.Objects; 3 Gun(s) carry it
28.86 INPUT-GUIDED arena room=T00ARENA33 role=A origin=31,46 lane=7 candidates=8 scans=8 axis=0.311175853,0.9503524 positive=14.731 negative=14.000 required=9.500 gun=372
28.92 INPUT-GUIDED equip gun=372 ammo=50 path=inventory.AddGunToInventory(discovered, makeActive:true)
30.94 INPUT-GUIDED begin requested=6 seconds=20 measurement=Motion role=A aimBranch=gamepad:ActiveActions.Aim.Vector health=1000 dumbfire=0.1 tracking=240
30.94 INPUT-GUIDED fire role=A ordinal=0 at=0.000696182251 aimAngle=71.8698959
33.81 INPUT-GUIDED fire role=A ordinal=1 at=2.86594772 aimAngle=173.83754
36.67 INPUT-GUIDED fire role=A ordinal=2 at=5.73218536 aimAngle=191.8699
39.54 INPUT-GUIDED fire role=A ordinal=3 at=8.598133 aimAngle=191.8699
41.81 INPUT-GUIDED spawn ordinal=0 owned=True prefab=WireGuided_Missile(Clone) gun=372 ... direction=193.3135 player=True tiles=True
42.40 INPUT-GUIDED fire role=A ordinal=4 at=11.4589 aimAngle=191.8699
44.21 INPUT-GUIDED spawn ordinal=1 owned=True prefab=WireGuided_Missile(Clone) gun=372 ... direction=192.527466 player=True tiles=True
45.27 INPUT-GUIDED fire role=A ordinal=5 at=14.32415 aimAngle=191.8699
```

计数（`native\A\projectile-instance.json`，逐字）：`requestedCount=6`、`dispatched=6`、`created=2`、`ownCreated=2`、
`unbound=0`、`duplicate=0`、`rowDrops=2469`、`frameDrops=0`、`guidedObserved=true`、`rateLimitObserved=true`、
`turnViolated=false`、`ownerSteerObserved=true`、`status=FAIL_NATIVE`、`passed=false`。
`shots[]` 只有两条：`ordinal=0`/`ordinal=1`，均 `owned=True`、`rows=32`、`ended=False`、`endedAt=0`。

对端 B（`native\B\realplay.log:123-129`）全 True，`ownCreated=0`、`seenIds=2`：

```
123: 45.35 INPUT-GUIDED-CHECK True a running Gun carries the original InputGuidedProjectile configuration
125: 45.35 INPUT-GUIDED-CHECK True bounded evidence has no dropped rows or frames rowsDropped=0 frameDrops=0
126: 45.35 INPUT-GUIDED-CHECK True the other peer's replicated input-guided IDs were really observed count=2
127: 45.35 INPUT-GUIDED-CHECK True the observing peer produced no InputGuidedProjectile of its own ownCreated=0
128: 45.35 INPUT-GUIDED-CHECK True the observed replica directions were never the viewer's own aim (viewer divergence holds)
```

## 四、样本与负载

- 采样窗口：`begin` 30.94s → 收证 63.98s，约 **33s**；开火节奏 2.87s/发，6 发。
- 角色：A 为射手（`aimBranch=gamepad:ActiveActions.Aim.Vector`），B 为观察者；两角色不同角色（`-DifferentCharacters`）。
- 夹具自报血量为 `health=1000`（提高夹具血量，属允许且已记录）。
- **本票为 Motion，不产出帧耗时分布**：`p50Ms/p95Ms/p99Ms/maximumMs/framesOver50` 字段在证据文件中存在但本票不作为关闭依据；Performance 独立测量**未跑**（Motion 未过）。

## 五、判定

**退回修正**（票保持 open，仅此一次退回）。

**确定的缺口**（可修、有据）：

1. **失败 1 是夹具自设上限自判失败，判据自相矛盾。**
   `RealPlayInputGuidedInstance.cs:68` 声明 `InputGuidedMaximumSamples = 32`；
   `:480-482` 在 `shot.samples.Count >= 32` 时 `inputGuidedRowsDropped++`；
   `:901-903` 又把 `inputGuidedRowsDropped == 0` 作为通过条件。
   即：夹具先规定最多采 32 行，再因「采满 32 行后仍有帧未采」判自己失败。
   这与产品同步行为**无关**（`frameDrops=0`）。

2. **失败 2 的 `ended` 判据没有覆盖原版继承的射程终止。**
   `:276-278` 钩子只挂在 `BulletScriptBehavior.HandleBulletDestruction` 上，`:360-364` 由它写 `shot.ended`；
   `:927` 要求 `ended > 0`。`shots[]` 两发均 `ended=False`、`endedAt=0`。
   ⚠️ **本节初稿曾写「窗口与射程终止恰好等长，终止没被观察到」，该归因已被独立验证者推翻，已撤回。**
   反证（`RealPlayInputGuidedInstance.cs:782-805` 主循环 `seconds` 到点退出后，`:806-807` 仍有最长 10 秒排空、
   `:815` 再等 3 秒、`:825` 才在 `finally` 关 `inputGuidedRunning`）：观察时长并非恰好 20 秒。
   **正确说法：本票证据不足以判定射程终止是否发生，不得据 `ended=0` 判产品失败。**
   `:348-354` 的 `RecordInputGuidedTermination` 还要求对象有匹配的 `braveBulletScript`，覆盖性同样未证。
   注：#37 的业务决定已批准对 `ended` 改判，但该决定明确「只在其票范围内生效」，**不得顺延至本票**；
   本票若要改，须按同样口径单独记。

2b. **`record_type`**：`ended` 判据读的是 `shot.ended`（布尔），而 `:328-335` 的 `OnDestruction` 回调**只写 `endedAt`、不写 `ended`**。
   二者是两条独立写入路径（验证者确认）。因此「`OnDestruction` 跑了但 `ended` 仍为 false」在源码中是可能的，
   `ended=0` 不能单独作为「未终止」的证据。

3. **`created=2` 对 `dispatched=6`：已定位到夹具代码，不再是「未归因」。**
   `:868-884` `DispatchInputGuided` 在**同一次同步调用内**先置 `forceFire=true`/`forceFireDown=true`，
   紧接着又置 `false`/`true`，中间**不经过任何一帧**；而 `PlayerController` 每次 `Update` 只读一次 `forceFire*`。
   因此这次「按下」很可能一次都没被消费。
   同时 `dispatched` 的计数点在调用之后（`:798` 调用、`:800` 计数），只证明调度路径走过，**不证明引擎产出了弹体**。
   ⇒ 正确读法：派发计了 6 次，其中 2 次真的走到生成；4 次差额的证据指向上述单帧脉冲，**但未实测确认**。
   这是**本票夹具的缺陷**，不是产品丢包。下一轮先改成跨帧的按下/保持/松开，再谈 `created`。
   **交叉**：#41 夹具存在**同一个**单帧脉冲写法；其编辑器已独立发现并改为跨帧状态机，且判断这正是该票 `created=0` 的可能原因。


**产品侧已满足项**（据实记录，但不构成通过）：配置身份、prefab 真实 speed/tracking、直飞→制导转换、
逐帧 `trackingSpeed * deltaTime` 转向上限未越界、转向朝向**本方射手**瞄源、`unbound=0`、`duplicate=0`、
对端观察者未自产弹体且方向不随观察者瞄向（`viewer divergence holds`）。

**性能/压力**：未跑，**未覆盖**。

## 六、进程终态与清理

- 进程终态：`case-result.json.remainingGamePids` 为空，收尾核对 `Get-Process -Name EtG` **无残留**；
  A/B 两进程（PID 27804 / 39288）均已退出。`childExit=1`（runner 因 check 失败主动拒绝）。
- 存档审计：`saveAudit.failures = FORMAL_SAVE_METADATA_CHANGED`；使用正式存档的完整备份（`save-before.json` + `formal-save-backup\`）。
- 占用：`build\native40-20261017-0520` = **42,009,001 B（40.1 MB）**。
- 清理：本轮**尚未**清理该目录与 `local\` 残留（`issue4-20261017-045839877-539ff3e5`、`sync-implementation-20261009-084000`），
  待本批全部跑完后统一走 `tools/prune_local.ps1`。

## 七、未覆盖项（本文件不宣称通过）

- #40：上述 3 项缺口；Performance 未跑；4 次未登记弹体未归因。
- 本批其余票（#42/#44/#46/#47/#48/#43）：实机**尚未开跑**。
- `#41`、`#38/#39`：不在本批队列。
- 93 张 #122–#214：有闭合条件，逐张原生证据**未采**，全部仍 open。
