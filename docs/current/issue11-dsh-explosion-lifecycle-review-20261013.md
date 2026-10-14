# #11 原生爆炸展示副本：真实销毁漏斗核实与最小加固（DSH，2026-10-13）

任务：`task_9c3540dc52a8` / `ctx_c63080fbe0d9`（F6）。基线 `HEAD=origin/main=23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`（本轮未 rebase/reset/commit/push）。
独占范围：`src/EtgMultiplayerNativeExplosionCapture.cs`、`src/EtgMultiplayerEnemyExplosionWire.cs`、`src/EtgMultiplayerEnemyExplosionVisuals.cs`、`tests/EnemyExplosion*.cs`、`tests/test_enemy_explosion*.ps1`。

> **F7 更新（2026-10-13，`task_0a921d1f1876` / `ctx_dd7d4364abad`，基线 `HEAD=origin/main=5acebfb8624139c151de01612154e43ca62c906c`）**
> 主审要求"防御性加固不能替代完整同步目标"：F6 的 36 行产品改动已**冻结并全部回退**（§7.1，产品面本轮 0 行改动）；本轮改为把该子集的**字段级覆盖**逐项做实（§7.2–§7.3）。结论是诚实的**否定结果**：在原生爆炸展示这条链上，**没有找到玩家可见的未覆盖差异**；剩余边界需要真实引擎证据（§7.4）。§1–§6 的 F6 记录按原样保留为历史，不作为本轮结论。

## 0. 结论摘要（先给最硬的一句）

真实 `Assembly-CSharp.dll` 元数据 IL 证明：**爆炸展示的生成与收尾漏斗在本轮补丁范围内是完整的**——两条原生爆炸路径都调用被补丁的 `SpawnVFX(GameObject,Vector3,Quaternion)`，全部 VFX 收尾都走被补丁的 `Despawn(GameObject)`；**未补丁的两个重载（`SpawnVFX/2`、`SpawnVFX/4`、`Despawn/2`）不承载任何爆炸展示**。
因此**「预警条目持有死对象」这一状态没有任何 IL 可见路径可达**——主审的质疑成立，本轮**不主张它是已确证的产品缺口**，只作为防御性加固（见 §3/§4），并把唯一剩余候选路径（Unity 层级销毁）如实标为**未证实、待调查**。
本轮同时交付：真 capture→真编码字节→真 receiver→创建/续期→End 销毁的完整离线链（33 项断言全绿）、两个精确杀死断言的红证变异体、全新 GUID Temp 夹具与源栅栏 runner。

## 1. 只读元数据 IL 证据（未执行任何 Unity 方法体）

探针：本轮 GUID Temp 夹具内自建 `probe.exe`（普通 CLR，`Assembly.LoadFrom` 后只读方法体 IL 与成员引用；编译/运行/清理都在同一次 pwsh 的 try/finally 内，结束后 Temp 目录已删）。DLL：`EtG_Data/Managed/Assembly-CSharp.dll`（7,888,896 字节）。

### 1.1 SpawnManager 相关签名（精确）

| 签名 | 是否被 Mod 补丁 |
| --- | --- |
| `Despawn/1 (GameObject)` | **是**（prefix `NativeExplosionDespawnPrefix`） |
| `Despawn/2 (GameObject, PrefabPool)` | 否 |
| `SpawnVFX/3 (GameObject, Vector3, Quaternion)` | **是**（postfix `NativeExplosionSpawnPostfix`） |
| `SpawnVFX/2 (GameObject, Boolean)` | 否 |
| `SpawnVFX/4 (GameObject, Vector3, Quaternion, Boolean)` | 否 |
| `Spawn/3`、`Spawn/5`、`SpawnUnpooledInternal/4`、`SpawnDebris/*`、`SpawnDecal/*`、`SpawnParticleSystem/*`、`AddObject/1 (EphemeralObject)`、`RemoveObject/1 (EphemeralObject)` | 否 |

`SpawnManager` 方法体标志（D=自身调用 `Object::Destroy`，P=调用 `Despawn`，S=调用 `GameObject::SetActive`）：
`Despawn/1` = D--，`Despawn/2` = D--，`RemoveObject/1` = ---（只注销不销毁），`ClearRectOfDecals/2`、`ClearRoomForDecal/3` = ---（不直接销毁），其余生成方法均无 D/P/S。**即：把对象真正销毁掉的唯一入口就是 `Despawn` 两个重载。**

### 1.2 调用者分布（按重载精确区分）

- `Despawn(GameObject)`（**已补丁**）：**55 个不同调用者**，其中包含爆炸与通用 VFX 生命周期的全部机制：
  `<HandleChainExplosion>c__Iterator0::MoveNext`、`SpriteAnimatorKiller::FinishDeath`、`ParticleKiller::Update`、`tk2dSpriteAnimator::StopAndDestroyGameObject`、`<TimedDespawn>c__Iterator0::MoveNext`、`VFXComplex::DestroyAll`、`EphemeralObject::TriggerDestruction`、`<DestroyCR>/<DoMeltCR>/<DirtCR>` 迭代器等。
- `Despawn(GameObject, PrefabPool)`（**未补丁**）：**仅 1 个调用者 `Projectile::HandleDestruction`**（弹丸销毁，与爆炸展示无关）。
- `SpawnVFX(GameObject, Vector3, Quaternion)`（**已补丁**）：**94 个调用者**，包含 `<HandleChainExplosion>c__Iterator0::MoveNext` 与 `<HandleExplosion>c__Iterator4::MoveNext`——**正是本通道的两条原生爆炸路径**。
- `SpawnVFX` 其它元数（**未补丁**）：45 个调用者（`GameActor::Update`、`Gun::HandleAimRotation`、`DebrisObject::InvariantUpdate`、`ProjectileImpactVFXPool::SpawnVFXEnemy`、`DungeonDoorController::*` 等），**逐个核对无一是爆炸展示路径**（不含 `ExplodeOnDeath`/`Exploder`/`HandleExplosion`/`HandleChainExplosion`）。

### 1.3 由 IL 得出的边界

1. 链式预警的生成与收尾都在补丁内：链迭代器同时调用 `SpawnVFX/3` 与 `Despawn/1`。
2. 通用 VFX 收尾（动画结束、粒子寿命、定时销毁、复合 VFX 整体销毁）全部经 `Despawn/1`，无绕行。
3. 未补丁重载承载的是弹丸销毁与其它非爆炸 VFX，**不构成本通道缺口**。
4. `SpawnManager` 自身没有任何"批量销毁但不走 Despawn"的方法（`RemoveObject` 只注销）。

## 2. 本轮实际改动（仅 1 个产品文件）

`git diff --stat`：`src/EtgMultiplayerNativeExplosionCapture.cs | 36 insertions(+), 5 deletions(-)`；`src/EtgMultiplayerEnemyExplosionWire.cs` 与 `src/EtgMultiplayerEnemyExplosionVisuals.cs` **零改动**（wire 与 receiver 语义未动）。

三处改动（行号为改后）：

1. `:23-34` 预警登记从 `Dictionary<int, EnemyExplosionWire.Frame>` 改为 `Dictionary<int, NativeExplosionWarning>`，条目同时保存 `GameObject go` 与 `EnemyExplosionWire.Frame frame`：
   ```csharp
   private sealed class NativeExplosionWarning
   {
       public GameObject go;
       public EnemyExplosionWire.Frame frame;
   }
   ```
2. `:217` 登记预警前调用真实清扫；`:225-237` 新增 `SweepNativeExplosionWarnings()`：只删除 `entry.Value == null || entry.Value.go == null` 的条目（Unity 伪空判定）。
3. `:238-242` 新增 `NativeExplosionWarningCurrent(entry, instance)` = `entry != null && entry.frame != null && entry.go != null && ReferenceEquals(entry.go, instance)`；`:243-264` 的 `NativeExplosionDespawnPrefix` 在按 id 取出并移除条目后，**必须通过该门禁才发 End**：
   ```csharp
   NativeExplosionWarning entry;
   if (!plugin.nativeExplosionWarnings.TryGetValue(instance.GetInstanceID(), out entry)) return;
   plugin.nativeExplosionWarnings.Remove(instance.GetInstanceID());
   if (!NativeExplosionWarningCurrent(entry, instance)) return;
   EnemyExplosionWire.Frame start = entry.frame;
   ```

**关键性质（主审明确要求的那一条）**：该门禁**不会**让真实结束的预警失去终止——对象仍存活且就是被销毁的那一个时，End 照常发出（§3 的绿控 12/13 项即此断言）。

## 3. 红绿证据（离线普通 CLR）

命令（完整复跑）：

```
pwsh -NoProfile -File tests/test_enemy_explosion_lifecycle.ps1
```

结果：`PASS checks=33 cases=1 mutants=2 fixture=DELETED bytes=178228->0 fence=STABLE`
结果文件：`local/issue11-20261013-043554329-6a00972e/result.json`（4,758 字节）。

### 3.1 真链路（33 项断言，覆盖 create/renew/end）

| 段 | 真实入口 | 断言要点 |
| --- | --- | --- |
| capture | 真 `NativeExplosionSpawnPostfix`（补丁体）→ 真 `FlushNativeExplosionSpawns` | 记录 1 个生成、广播 1 帧、登记 1 条目 |
| wire | 真 `EnemyExplosionWire.Encode` 字节 → 真 `TryRead` | 96 字节、Kind=Warning、Enemy/Component/Room/Fps 与捕获一致 |
| create | 真 `HandleEnemyExplosionVisual` → 真 `PresentNativeExplosionVisual` | 建 1 视图、`explosionRendered==1`、子对象所有权在去父化前捕获 |
| renew | 真 `PresentNativeExplosionVisual` 的预警分支 | `expires == now + 8/10 + 0.15`（原生引信窗口） |
| end | 真 `NativeExplosionDespawnPrefix` → 真 `HandleEnemyExplosionVisual(End)` | 只销毁被终止的那一个视图，另一个存活 |

### 3.2 红证（两个变异体，均按断言精确杀死；编译失败不计为杀死）

| 变异体 | 变异内容 | 杀死断言 |
| --- | --- | --- |
| `mut-recycled-id` | `NativeExplosionWarningCurrent` 退化为 `entry != null && entry.frame != null`（等价修复前的"只按 id"门禁） | `a recycled instance id never announces an End` |
| `mut-no-sweep` | 移除 `FlushNativeExplosionSpawns` 内的 `SweepNativeExplosionWarnings()` 调用 | `the real sweep drops dead warning entries` |

退出码 `-532462766`（未处理断言异常），即**修复前行为确实产生伪 End 并提前杀掉活视图**。

## 4. 真实 vs 建模边界（不夸大）

- **已确证（IL）**：生成/收尾漏斗完整，未补丁重载不承载爆炸展示（§1）。
- **未证实**：预警条目"持有死对象"的**可达性**。55 个收尾调用者全部经补丁，IL 层面无绕行路径；唯一候选是 Unity 层级销毁（房间卸载/换层时随房间 GameObject 一起销毁，不经 `SpawnManager.Despawn`），**该方法体不在 IL 元数据可调用面内，本轮无法离线证实**。故本轮**不声称产品缺陷已确证**，该改动定位为**防御性加固**：在"条目因该路径残留"的假设下避免 id 复用导致伪 End，并让登记表有界。
- **建模边界（夹具明确声明）**：Unity 面是普通 CLR 模型——`Instantiate` 为深拷贝、不模拟 Awake/Play 时序、`GetInstanceID` 可赋值（用于刻意复现 id 复用）、"未经漏斗销毁"是**建模状态**而非已证事实。未执行任何 Unity 原生方法体、未启动 EtG、未部署、未覆盖正式插件/存档/配置。
- 夹具未抽取：`InstallNativeExplosionHooks`、`MakeNativeExplosionScope`、trigger/chain/iterator 三个 postfix、`ScopeNativeExplosion`、`TickEnemyExplosionVisuals`（共 17 个真实成员被抽取编译）。

## 5. runner 安全与清理

`tests/test_enemy_explosion_lifecycle.ps1`（16,656 字节）：

- 夹具根：`%TEMP%\enemy-explosion-issue11-<新 GUID>`，生成前校验绝对边界（`PATH_ESCAPES_ROOT`）、祖先重解析点、路径不存在（`FIXTURE_ROOT_NOT_FRESH`）；不写 `build/`。
- 抽取：按签名/锚点从三个真实产品文件与测试文件抽取成员并包裹进 `partial class EtgMultiplayerPlugin`；`Member` 区分 `MEMBER_NOT_FOUND`/`MEMBER_NOT_UNIQUE`，`Span` 要求首锚唯一。
- 子进程：`Start-Process -WindowStyle Hidden -PassThru -Wait`，记录 PID/开始时间/退出码（写入 result.json），等待结束。
- 源栅栏：5 个输入 + csc 的**前后** SHA256/字节比对，任何漂移 → `sourceFence=CHANGED` 且整体失败。
- try/finally：准备、编译、执行、变异、写报告全在 try 内；finally 内做栅栏复核 + 清理前复验（绝对路径、祖先与后代重解析、本轮进程是否仍在夹具下）→ 删除 → 复核已消失；受阻则 `BLOCKED_LIVE_PROCESS`/`BLOCKED_RESIDUAL`/`BLOCKED_SAFETY` 且非 0 退出。
- 容量：夹具 `178,228 → 0` 字节（`cleanup=DELETED`，无残留）；本轮 IL 探针 Temp 目录 `18,728 → 0`、`13,519 → 0`、`12,302 → 0`、`3,802 → 0`（每次都在同一 pwsh 的 finally 内删除并复核）。
- `local/` 残留：本轮共 9 个 `local/issue11-20261013-*` 目录，每个只含 1 个 `result.json`（3,847–9,336 字节，合计约 42 KB），均为**结果类**轻量产物（非 `.exe`/`.log`/工具生成 `.cs`），按 #20 属保留项，**未删除、未改名、未搬移、未补录**。未扫描或删除任何旧 local/Temp/build。

## 6. 交付与未覆盖

- 交付：1 个产品文件最小改动（§2）、1 个新夹具 `tests/EnemyExplosionLifecycleTests.cs`、1 个新 runner、本证据文档。
- 未 commit / 未 push / 未改共享 `docs/current` 进度 / 未部署；`#11` 与 Goal 整体终验仍待主审独立复跑与集成。
- 待调查（真实引擎证据才能推进）：房间卸载/换层时爆炸 VFX 的 Unity 层级销毁是否确实绕过 `SpawnManager.Despawn`；若是，本条加固即由防御性升级为缺口修复，届时只需把 §3.2 的红证接上真实引擎观察即可。

## 7. F7：字段级覆盖核查（产品面 0 行改动）

范围：`task_0a921d1f1876` / `ctx_dd7d4364abad`。基线 `HEAD=origin/main=5acebfb8624139c151de01612154e43ca62c906c`。协议 revision 已由 G 升到 **132**（`src/EtgMultiplayerProtocol.cs:501 public const byte Revision = 132;`）；本夹具**不绑定**该共享文件：`Encode`/`TryRead` 以参数接收 revision，夹具提供受控值（`tests/EnemyExplosionLifecycleTests.cs` 内的 `WireProtocol` 存根），因此 G 的协议改动不影响本证据的可复跑性。

### 7.1 F6 候选已冻结并回退（可复核）

- 命令：`git diff -- src/EtgMultiplayerNativeExplosionCapture.cs` → **0 行输出**；`git status --porcelain -- src/EtgMultiplayerNativeExplosionCapture.cs` → **空**。
- 该文件当前 `sha256=DD008278B7C4CE9236BDE372BD3EE351BD8E30449A731148C4E15E682373F314`、**13,941 字节**，与 `HEAD` blob `9972c1246d51cb49bfccd2e2674fcf486b9f30db` 逐字节一致 ⇒ F6 新增的 `NativeExplosionWarning` 类、`SweepNativeExplosionWarnings` 调用与 `NativeExplosionWarningCurrent` 门禁**全部回退**。
- 回退理由（主审已认定，本轮核实一致）：§1 的 IL 证据表明"条目持有死对象"在 `SpawnManager` 补丁面内**无 IL 可达路径**，防御性代码不构成产品缺口修复；保留它会扩大未证实的代码面。**未证明其为实际正确性所需**，故按指令冻结。

### 7.2 逐字段对照：原生动作 → capture 字段 → wire → receiver 消费者

对照方法：真实 DLL 只读元数据 IL（§7.2.1）+ 三个真实产品文件的成员级抽取编译（`Member`/`Span`，15 个真实成员），夹具只提供 Unity/game 面的**受控替身**，不执行任何原生方法体。

| 展示维度 | 原生写入点（IL 可证） | capture 字段（`NativeExplosionFrame`） | receiver 消费者（`PresentNativeExplosionVisual`） | 本轮断言 |
| --- | --- | --- | --- | --- |
| prefab 身份 | `data.effect`（两条爆炸路径的 `SpawnVFX` 实参）、`ExplodeOnDeath::ChainTargetSprite` | 不携带 asset id（设计如此）；仅 `Kind` + `DefaultEffect` | `frame.DefaultEffect ? GameManager.Dungeon.sharedSettingsPrefab.DefaultExplosionData.effect : data.effect` | 默认路径用共享 prefab（根 + 1 子节点 = `owned.Length == 2`，而 blast prefab 为 1），非默认路径用捕获 prefab |
| position | `Transform::set_position`（`SpawnVFX` 的 `position` 实参，来自 `Transform::get_position`） | `X/Y/Z = go.transform.position` | `Instantiate(prefab, new Vector3(X,Y,Z), Quaternion.Euler(0,0,Angle), null)` | 捕获 7.25/-8.5/0.125 与副本位置一致 |
| rotation | **只有 Z**：`ExplosionData::rotateEffectToNormal` → `sourceNormal` → `Vector2Extensions::ToAngle` → `Quaternion::Euler` → `Transform::set_rotation` | `Angle = go.transform.eulerAngles.z` | `Quaternion.Euler(0f, 0f, Angle)` | 33.5° 逐字一致（变异体 `mut-angle-source` 被"blast rotation parity"杀死） |
| scale | `Transform::get_lossyScale` 快照（原生**不写** scale） | `ScaleX/Y/Z` | 消费 `ScaleX/ScaleY`（`ScaleZ` 在原生无消费者，保留为线格式完整性） | 1.25/0.75 一致 |
| height | `tk2dBaseSprite::get_/set_HeightOffGround` | `Height = sprite.HeightOffGround` | `sprite.HeightOffGround = Height` + `UpdateZDepth()` | 0.375 一致且深度更新发生（变异体 `mut-height-dropped` 被"blast height parity"杀死） |
| fps | `tk2dSpriteAnimator::Play` 的 `overrideFps` 实参（由生成时的 `ClipFps` 决定） | `Fps = animator.ClipFps` | `float fps = frame.Fps > 0 ? frame.Fps : animator.DefaultClip.fps; animator.Play(animator.DefaultClip, 0f, fps, true)` | 生成实例 18 fps（prefab 资产 clip 为 12）逐字保留（变异体 `mut-receiver-ignores-fps` 被"receiver animation parity without native events"杀死） |
| clip | `tk2dSpriteAnimator::get_DefaultClip` | 不传（接收端按 prefab 资产解析） | `Play(animator.DefaultClip, …)` | 默认 clip 被播放且 `skipEvents=true`（原生事件不在副本触发） |
| normal | `ExplosionDebrisLauncher::Launch(Vector2)`（正常路径）/ `Launch()`（normal 为零向量时） | `NormalX/NormalY = scope.normal` | `if (normal == Vector2.zero) launcher.Launch(); else launcher.Launch(normal);` | 0.6/0.8 传入 `Launch(Vector2)`（变异体 `mut-receiver-drops-normal` 被"receiver debris normal parity"杀死） |
| 预警续期 | 原生 fuse 由 `Play` 的 clip 帧数/fps 决定 | `Kind=Warning` + `Fps` | `view.expires = now + clip.frames.Length / fps + 0.15f` | 10 帧 / 40 fps + 0.15 = 精确值一致 |
| 收尾 | `SpawnManager::Despawn`（被补丁）+ chain 迭代器 2 处 `Despawn` | `NativeExplosionDespawnPrefix` 发 `Kind=End` + `Target=序列号` | `HandleEnemyExplosionVisual` 命中序列号 → `DestroyExplosionView` | 真 despawn 恰好 1 帧 End、`Target` 等于预警序列号、只销毁该 view、另一 view 不受影响 |
| 身份/存活 | `NativeExplosionScopeCurrent`（Enemy GUID + Component + Room + floor + generation） | 全部随帧传递 | 接收端按 (Enemy, Component) 维护 view | 捕获/接收均通过真实身份门禁（`Enemy`/`Component`/`RoomX`/`RoomY` 逐字一致） |

#### 7.2.1 IL 依据（只读元数据，未执行任何方法体）

- `Exploder/<HandleExplosion>c__Iterator4::MoveNext`（`ilBytes=3728`，1,065 个成员引用）：2 处 `SpawnVFX(GameObject,Vector3,Quaternion)`，**两处都以 `Quaternion::get_identity` 生成**，之后才按 `rotateEffectToNormal` 用 `Vector2Extensions::ToAngle` + `Quaternion::Euler` 写 Z 旋转；期间只有 `tk2dBaseSprite::get_/set_HeightOffGround`、`Transform::get_/set_position`；**没有** color/material/scale/parent/clip 写操作 ⇒ 上表"scale 原生不写、rotation 只有 Z"成立。
- `ExplodeOnDeath/<HandleChainExplosion>c__Iterator0::MoveNext`（`ilBytes=1144`，377 个引用）：`ExplodeOnDeath::ChainTargetSprite` → `SpawnManager::SpawnVFX` → `tk2dSpriteAnimator::get_DefaultClip`（×2）→ `tk2dSpriteAnimator::Play` → `tk2dBaseSprite::UpdateZDepth` → … → `SpawnManager::Despawn`（×2）⇒ 预警分支的字段面与 blast 分支同源。
- `ExplodeOnDeath::OnTrigger`（`ilBytes=82`，12 个引用）：无展示写操作，只做链式触发判定。
- 已核实并**不重做**（主审指定）：`SpawnVFX/3` 重载覆盖、`Despawn/1` 漏斗、`skipEvents`、fps 传递——本轮只把它们纳入字段对照表，不重复造证据。

### 7.3 红绿（离线普通 CLR；每条都有真实不同 setup）

命令：`pwsh -NoProfile -File tests/test_enemy_explosion_lifecycle.ps1`（含变异控制）；`-NoMutations` 为快速模式。

- **绿**：`cases=1`（`lifecycle`）**44 项断言全通过**，`exit=0`，`pid=21824`；覆盖 6 个 setup：①捕获字段全量逐字对照（含 `Target==0 && Sequence!=0`）②接收端创建（位置/旋转/缩放/高度/深度/动画 fps/`skipEvents`/碎片法线/碰撞体禁用/非预警生命周期）③`DefaultEffect` 共享 prefab 解析 ④预警续期 + 真 despawn → End → 只销毁该 view ⑤另一 view 不受影响 ⑥无原生事件触发。
- **红（4/4 全部按断言精确杀死，编译失败不计为杀死）**：`mut-angle-source`→"blast rotation parity"、`mut-height-dropped`→"blast height parity"、`mut-receiver-ignores-fps`→"receiver animation parity without native events"、`mut-receiver-drops-normal`→"receiver debris normal parity"；四个变异体退出码均为 `-532462766`（未处理 CLR 异常 = 断言抛出），`mutantsCompileFailed=0`。
  - 说明：`mut-receiver-ignores-fps` 首版**假存活**——夹具里生成实例的 `ClipFps` 与 prefab 资产 clip 的 fps 恰好都是 12，变异前后取值相同；已把生成实例设为 **18 fps**（资产 clip 仍 12）使该差异可观测，重跑后按断言杀死。这类"同值不构成控制"的陷阱已记入 §7.5。
- **身份（result.json）**：`local/issue11-20261013-051513362-82a5eac9/result.json`（6,067 字节，`sha256=51F4E888D405B95B980CD07B158627C1F7E39D4BCF91931B02DC69510134BC86`）；`ok=True`、`sourceFence=STABLE`、`sourceBound=True`、`compilerChanged=False`、`cleanup=DELETED`。
- 5 个输入（前 16 位 SHA256 / 字节）：`src/EtgMultiplayerNativeExplosionCapture.cs DD008278B7C4CE92 / 13941`、`src/EtgMultiplayerEnemyExplosionWire.cs 444834C6D4F982FE / 5955`、`src/EtgMultiplayerEnemyExplosionVisuals.cs 128E6F61A2D7346B / 12888`、`tests/EnemyExplosionLifecycleTests.cs 92306277121AABCB / 26003`、`tests/test_enemy_explosion_lifecycle.ps1 78A81C0D628AA267 / 18539`。
- 编译器：`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，`sha256=46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00`，`4.8.9221.0 built by: NET481REL1LAST_25H2`（前后一致）。
- 交付物完整身份（SHA256 / 字节）：`tests/EnemyExplosionLifecycleTests.cs 92306277121AABCBB0FB0348B6D2F3DE9A8B134A762B7D6D39E1BB649E6CC118 / 26003`；`tests/test_enemy_explosion_lifecycle.ps1 78A81C0D628AA2678195C619C0BA541D414D6058B8F0BFF47D443B0867861A0C / 18539`；`src/EtgMultiplayerEnemyExplosionWire.cs 444834C6D4F982FEC7F6901325BE0FE0998F186DE078F88EDF51675EDF346743 / 5955`；`src/EtgMultiplayerEnemyExplosionVisuals.cs 128E6F61A2D7346B5EDACDD7C7E36A4CDDDCF5CB1E67FAA96F4679341A003E75 / 12888`（两个 wire/visuals 文件本轮**未改动**，为抽取来源）。

### 7.4 结论与未覆盖边界（不夸大）

- **本轮否定结果**：在"原生爆炸展示 → capture → wire → receiver"这条链上，按 §7.2 逐字段对照，**没有发现玩家可见的未覆盖差异**；也没有为交付而制造一个生命周期再用假 ID 凑"真漏洞"。F6 的假设已由 §1/§7.2.1 的 IL 否证，其 36 行产品改动已回退，产品面本轮 **0 行**。
- **已确证（IL + 离线真链）**：字段传递（prefab/位置/Z 旋转/缩放/高度/fps/clip/法线）、身份门禁、预警续期、End 收尾与单 view 销毁。
- **仍需真实原生证据（离线不可替代）**：①真实 Unity 的 `Instantiate`/`Play` 时序与层级销毁（房间卸载/换层）②真实粒子/Wwise 表现是否随副本播放 ③真实四人异地的到达顺序与迟到帧。这三项都要求启动 EtG/Unity 原生体，本轮**一律未执行**。
- 证据等级如实标注：本文件全部结论属**离线普通 CLR + 真实程序集只读元数据**，**不等于**同机多进程、真实 Steam 或真实异地四人验收。

### 7.5 runner 自审与修复（`tests/test_enemy_explosion_lifecycle.ps1`，18,539 字节）

按主审点名的自审项逐条落实：

1. **生成前校验、不在生成后补验**：`%TEMP%\enemy-explosion-issue11-<全新 GUID>`，创建前完成绝对边界（`PATH_ESCAPES_ROOT`）、祖先重解析（`REPARSE_ANCESTOR`）、路径必须不存在（`FIXTURE_ROOT_NOT_FRESH`）；不写 `build/`。
2. **结果不覆盖**：`local/issue11-<时间戳>-<GUID8>/`，目录已存在 → `RESULT_DIR_EXISTS`；`result.json` 已存在 → `RESULT_EXISTS`；均直接失败，绝不覆盖旧结果。
3. **结果写失败必须非 0**：写入包在独立 try/catch，失败置 `RESULT_WRITE_FAILED` 并让退出码非 0（不再出现"报告没写成却 PASS"）。
4. **绑定门 `sourceBound`**：15 个成员全部从三个真实产品文件抽取成功后才置 `True`；成功路径要求它为真（否则 `SOURCE_NOT_BOUND`），因此**抽取失败/编译失败的运行不可能以通过或"杀死变异体"收尾**（编译失败抛 `FIXTURE_COMPILE_FAILED`，且不计入杀死）。
5. **前后栅栏 + 引用记录**：5 个输入与 csc 的 SHA256/字节**前后**比对（`sourceFence=STABLE`，漂移即 `CHANGED`+失败）；报告新增 `references` 块记录 wire/fixture 的逐字节复制来源与完整编译命令行；`extraction.members=15`、`skipped` 列出未抽取成员。
6. **finally 每段独立**：栅栏复核 / 清理 / 进程复核各自 try/catch，任一失败都置 `ok=False` 并保留 `failure`，不会互相吞掉；清理前复验绝对路径、祖先与后代重解析、本轮进程是否仍在夹具下 → 删除 → 复核已消失（`DELETED`/`BLOCKED_*`）。
7. **禁止扫删**：只操作本轮新 GUID 夹具根；未扫描或删除任何旧 Temp/`local`/`build`。
8. 失败消息统一为 `F7_CASE_FAILED`；`mutations` 块逐条写明每个变异体改的语义。

### 7.6 容量与残留

- 夹具：`276,507 → 0` 字节（`cleanup=DELETED`，无残留）；本轮我启动的 csc/夹具子进程全部 `-Wait` 收尾并记录 PID/退出码。
- `local/`：本轮新增 2 个 `local/issue11-20261013-*`（`051429836` 快速调试、`051513362` 最终），每个只含 1 个 `result.json`，均属**结果类**轻量产物（非 `.exe`/`.log`/工具生成 `.cs`），按 #20 保留、未删未搬；当前 `local/issue11-*` 目录实测 **14 个**（F6 记 9 个 + 本轮 2 个 + 早前同类 3 个），全部只含 `result.json`，一律未删未搬未补录。
- Temp 复核：`%TEMP%\enemy-explosion-issue11-*` 残留 **0 个**（本轮每次运行都在 finally 内删除并复核）。
- 本轮未 commit / 未 push / 未改共享 `docs/current` 进度 / 未部署；`#11` 与 Goal 保持开放，等主审独立复跑后再决定集成。

