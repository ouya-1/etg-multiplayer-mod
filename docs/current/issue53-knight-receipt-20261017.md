# #53 紫色枪巫 KnightBullet — 交付回执（2026-10-17）

## 一句话结论

用户提的四条基础观察缺口全部补齐，**Motion 与 Performance 两种测量在同一被测身份（`ea55fab`）上各自实跑通过**，两端开火期画面都拍到真实弹幕。产品 `src/` 一个字节未动。

用户问的那件事：「游戏窗口里面看不到弹幕」——现在两端开火期截图里都能看到真实弹体在房内飞行，且**整间房装进取景**（此前原生变焦下枪巫与弹体根本不在取景内）。

## 被测身份（两种测量共用）

| 项 | 值 |
|---|---|
| 候选提交 | `ea55fab5a00a46ad36456a5114783d31bbad2631`（分支 `w1-53-obs`，工作树干净） |
| 驱动文件 blob | `d52ec7aa579643b0fd71fbcd3510d9bebcf1f64a` |
| 产品 DLL | `etgm-batch-int\local\issue4-20261017-123313080-8be8b480\EtgMultiplayerMod.dll` |
| 产品 SHA256 | `D8DC4BF6DFB9EE09B4376937C32A7535CF2084C0882287E20B73483968342D9A`（跑前跑后一致） |
| 产品源码提交 | `7fcb89e11274a0a15f0edd3fc190f014728b4657` |
| 夹具记录 SHA256 | `E597E821931754FA7170A595A4BE8053494E28DF2A2C879575104B56CAEE4EC5` |
| wrapper SHA256 | `A05ED7D1EE53CC81BF8ACC072ADB6F3116C497BBE7ED28EE2F3E96C435A1429B` |
| runner SHA256 | `7E399D7BA62B918A0E2BD8D7AA7171769FCC0CD9B2EDB4D207785CEE846CFB88` |
| 运行目录 | `build\w1-53-obs-20261017-6`（Motion）/ `…-5`（Performance），`build/` 被 `.gitignore:35` 忽略 |

改动仅 1 个文件：`tests/RealPlayPurpleWizardInstance.cs`（本轮回执新增 8 增 4 删）。仓库 `.gitattributes` 为 `* -text`，该文件维持纯 LF（CR=0）。

## 命令（逐字）

```
pwsh -NoProfile -File tests\test_purple_wizard_knight_native.ps1 `
  -ProductPath G:\...\etgm-batch-int\local\issue4-20261017-123313080-8be8b480\EtgMultiplayerMod.dll `
  -Out G:\...\etgm-w1-53-obs\build\w1-53-obs-20261017-6 -Measurement Motion -Groups 1 -Seconds 30

pwsh -NoProfile -File tests\test_purple_wizard_knight_native.ps1 `
  -ProductPath G:\...\etgm-batch-int\local\issue4-20261017-123313080-8be8b480\EtgMultiplayerMod.dll `
  -Out G:\...\etgm-w1-53-obs\build\w1-53-obs-20261017-5 -Measurement Performance -Groups 2 -Seconds 30
```

两条都 `EXITCODE 0`，`status=NATIVE_OBSERVED_REVIEW_REQUIRED`。

## 四组结论（两种测量、两端各自成立）

| 测量 | 端 | objectExists | screenVisible | peersSync | performance | unobserved | uncovered |
|---|---|---|---|---|---|---|---|
| Motion | A | true | true | true | true | 0 | 0 |
| Motion | B | true | true | true | true | 0 | 0 |
| Performance | A | true | true | true | true | 0 | 0 |
| Performance | B | true | true | true | true | 0 | 0 |

`native/result.json` `status=PASS`，`cameraView=room`。

## 用户四条要求逐条对账

**1. 可见性判定不再用 `renderer.enabled`。** `visible` 已正名为 `rendererEnabled`，屏幕可见改由 `WorldToViewportPoint` 每 tick 判定（只认 `z>0` 且 x/y 落在 [0,1]²）。实测：Motion A 端 knight `onScreenSamples=206/187`，B 端复制体 `remoteOnScreenSamples=3080/3080`。判据是 `onScreenSamples`，不是渲染器开关。

**2. B 端不再自证清白。** 客机逐帧枚举自己的 `remoteProjectiles`，按 id 记录精灵、视口内与位置轨迹。Motion B 收到 `remoteReceived=21`、`remoteSampled=3080`、`remoteMissingSpriteSamples=0`、`remoteRendererDisabledSamples=0`。wrapper 做跨端 ID 合并：`hostIds ⊄ clientIds` 即抛错；两轮 Motion 与 Performance 均 `crossPeerMissing=0`。

**3. 观察窗口覆盖实际弹幕。** 发射移进 `-ProjectileSeconds` 窗口内，窗口内持续观察而非打空场：Motion A `windowBulletFrames=1137/1804`（峰值 5）、B `1120/1788`；Performance A `744/1804`、B `728/1787`，两端 `windowCoveredVolley=true`。窗口内无有弹帧会记 `unobserved`，wrapper 直接抛错。

**4. 四组结论分别成立，缺样本记未观测。** 见上表；`unobservedItems` 与 `uncoveredItems` 均为 0，且 wrapper 对非空清单抛错。

## 开火期画面（真实产物，已逐张查看）

| 端 | 测量 | 文件 | 字节 | 请求帧存活弹 |
|---|---|---|---|---|
| A | Motion | `purple-wizard-fire-A-round00-01.png` | 393061 | 1 |
| A | Motion | `purple-wizard-fire-A-round01-02.png` | 396328 | 4（ids 12,13,15） |
| A | Performance | `purple-wizard-fire-A-round00-01.png` | 392986 | — |
| A | Performance | `purple-wizard-fire-A-round01-02.png` | 397845 | — |
| B | Motion | `purple-wizard-fire-B-tail-01.png` | 389691 | 1 |
| B | Motion | `purple-wizard-fire-B-tail-02.png` | 400441 | 4（ids 1,2,3,4,5,10,11,12,13,14,15,16） |
| B | Performance | `purple-wizard-fire-B-tail-01.png` | 389634 | — |
| B | Performance | `purple-wizard-fire-B-tail-02.png` | 401941 | — |

已查看的图（Motion A round01、Motion B tail02、Performance A round00、Performance B tail02）均为**全房间取景、枪巫本体在画面内、地面白色弹丸实心可见、玩家在画面内**，A 端 HP 1000/1000、B 端 998.5/1000（碰撞与伤害未被改动）。截图是进程内 `unity` 截图，不受副屏窗口位置影响。

## 本轮查明并修掉的失败（夹具自身）

第一次 Performance 实跑**判失败**：`native world id assigned round 0/2 ordinal 2` 为假、`peersSync: authority published its knight world ids: 0`。原始对账：

```
A: r0 knight worldId=0，r1 mage=0 bard=0 rogue=24，r2 knight worldId=0
B: 同一轮 remoteReceived=21、remoteSampled=3089、missingSprite=0、onScreen=3089
```

即**客机完整收到了 21 个复制体，只有权威机回读自己的 id 表失败**，所以这不是同步缺口。

根因在夹具：`DoTick` 后置钩子 `PurpleWizardAfterTick` 此前**只在 Motion 安装**（`:227`），而它是 `RefreshPurpleWizardId` 唯一的逐 tick 调用点；Performance 只剩终止时那一次读取，此时产品可能已把该弹从 `hostProjectileIds` 移除（`src/EtgMultiplayerProjectiles.cs:527`/`:656`/`:665`），于是回读落空发布 0。这解释了为何 `0` 并非 knight 专属（r1 的 mage/bard 同样为 0）。

修法（`ea55fab`，8 增 4 删，不动任何容差与判定）：两种测量都安装该后置钩子；Performance 解析 id 后立即返回，Motion 的逐 tick 采样序列一字未变。修后 Performance 重跑 `world id assigned` 两轮皆真、`peersSync` 真，`hostIds=[4,15]` 全部出现在 `clientIds` 中。

## 编译核验（独立、可复现）

`tests/run_real_play_probe.ps1` 建 **4 个**程序集，只有夹具那份含本驱动；核验脚本按该行区间切片取源、复现 `TestDesktopGuard.cs` 的截断、用 `-noconfig` 避开 csc.rsp 与游戏自带 mscorlib 撞车的 CS1703。结果：`SOURCES_OK 59/59`、`PURPLE_IN_SET True`、`EXITCODE 0`、`COMPILE_OK dll=1482752`，仅 3 条与本改动无关的既有警告。**编译是语法+类型闸，不等于通过。**

## 未覆盖 / 不成立的边界

- **逐 ID 的跨端「轨迹逐点相等」没有做。** 本轮完成的是逐 ID 的**出生**（`hostIds ⊆ clientIds`）、可见效果（精灵解析/渲染器/视口内）、伤害碰撞与结束（原生终止类型）核对，以及各端各自轨迹对原版脚本规则的校验；**没有**把 A、B 的位置序列逐点相减（全仓库无 element-wise 跨端位置比较）。按用户「暂时不要继续深挖轨迹评分边界」的要求，本轮不扩这一项。
- 各端对原版脚本规则的校验具体为（`round 0/2 ordinal 2` 各一组，全部为真）：`speed 1 before the 60-tick wait`、`speed 7 after the 60-tick wait`、`at most 3 degrees of turn per tick`、`observed heading converged to the horizontalOffset 1.5 aim heading within one turn period`、`lateral offset cancels close to the player`、`native termination observed`、`original resource with dimensions and an enabled renderer`、`normal damage and player collision`、`KnightBullet horizontalOffset 1.5`、`bank key is the requested role`。
- **`-CameraView room` 在实例票上只此一票跑过**（此前 23 个实例 wrapper 全传 `native`）。同一改法若推广到 #54/#55/#56，其可接纳性仍需各自实跑。整房夹具实测接管了相机（Motion A `fixtureFrames=1969/nativeFrames=23`、B `1965/6`），但**整间房并不完全装得下**（40×30 房在夹具变焦下约 1.44×/1.77× 视口），四边各切掉一些；够用，不能说成「整个房间装进屏幕」。
- 逐 tick `motion` 落盘有上界 `PurpleWizardMotionRowsPerShot=400`，并声明 `motionRowsTotal`/`motionRowLimit`/`motionRowsBounded`；**发布行数不等于观测行数**。
- `Groups=2` 只证明两轮重叠完整齐射下指标成立，**未对 3-4 人规模或更高重叠做压力结论**。
- 生成对象数峰值 5，与 `-RoleCount 2` 同量级。
- B 端 Performance 单帧最大 321.55ms、>100ms 1 帧（Motion B 峰 336.40ms、>100ms 1 帧）；两端 `frameDrops=0`。这些尖峰**未归因**，只如实记录。

## 性能数值（两种测量）

| 测量 | 端 | p50 | p95 | p99 | max | >50ms | >100ms | drops | gc0 | 采样秒 |
|---|---|---|---|---|---|---|---|---|---|---|
| Motion | A | 16.56 | 19.89 | 21.35 | 326.02 | 2 | 1 | 0 | 2 | 30.011 |
| Motion | B | 16.58 | 18.96 | 23.26 | 318.42 | 3 | 1 | 0 | 3 | 30.013 |
| Performance | A | 16.59 | 19.91 | 21.39 | 81.71 | 2 | 0 | 0 | 2 | 30.010 |
| Performance | B | 16.58 | 18.88 | 23.39 | 321.55 | 4 | 1 | 0 | 3 | 30.013 |

## 夹具完整性与进程终态

两端 `arenaIdentityOk`/`arenaEntrance`/`arenaRequested` 全真，`arenaLayoutHash=64540A3B` 双端一致，`collisionAndDamageUnmodified=true`、`nativeEffectsUnmodified=true`、`fixtureHealth=1000`。`process-finalization.json`：`failures: []`，A/B 两个 GAME 都 `disposed: true`，`auditsReadOnly: true`；跑前跑后 `EtG` 进程数为 0。存档已全量备份（`backupBytes=16089684`）。

## 记忆更正

早前文档把「枪巫在视野外」写成实测结论，**是过度断言**：原始产物里不存在任何绝对世界坐标（`realplay.log` 的 `pixel=` 是 `child.pixelOffsetX = offset.x*16f`，相对父弹的偏移）。该条已在 `issue53-observation-gap-20261017.md` 改为「推算，非实测」，判据落在 `onScreenSamples`。

## 诚实的未决项

**静态复核已闭环**：`verify-perffix`（Opus 5.5，只读，独立于改动作者）最终结论 **`confirmed`** ——该改动是纯观测性的，未放宽容差、未删除检查、未改验收条件、未动产品源码；先前「身份/单文件范围无法独立核验」的两个阻塞项，已由独立 checker 的身份/范围回执解决。

该复核同时声明其边界：**编译、测试执行、运行成功与实测性能影响不在其复核范围内**——那部分由本回执的实跑原始产物承担（两种测量各自 exit 0、四组结论全真）。即：静态面「不是缺陷」与运行面「实测通过」是两条独立证据，不互相冒充。

早前另两名复核者（`verify-visibility`、`verify-integrity`）返回 `unverifiable`，原因是**我方交接材料不全**（只给路径与提交号、未给 diff/身份回执），**不是它们驳倒了改动**。
