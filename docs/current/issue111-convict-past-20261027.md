# #111 罪犯过去 BossFinalConvict 双端表现同步

- 父票：#332（Boss 表现同步总票）
- 分支：`feature/boss-convict-111`，基线 `75bc6717`（main）
- 候选：`local/issue4-20261027-202127121-a297ce65/EtgMultiplayerMod.dll`
  （`dll=6A72E851FB15A6B5F295C84C5C7B16A8B7D47AF2DF75BAE66A9BB5B8E82DD14B`，`sources=365/10062081`）
- 原生窗口：`build/native111-convict-27`（run27），`CONVICT_FIXTURE_STATUS NATIVE_OBSERVED_REVIEW_REQUIRED`

## 1. 反编译依据

`BossFinalConvictDeathController` **不设** `ManualDeathHandling`，整个 `OnBossDeath` 只有一句
`ConvictPastController.OnBossKilled(base.transform)`（`decompiled/BossFinalConvictDeathController.cs:5-19`）。
全部表现都在 `ConvictPastController.HandleBossKilled`（`decompiled/ConvictPastController.cs:330-477`）：

- `:332-334` 三条**持久化写**：`SetCharacterSpecificFlag(Convict, KILLED_PAST)`、`SetFlag(BOSSKILLED_CONVICT_PAST)`、`RegisterStatChange(TIMES_KILLED_PAST)` —— 权威归主机。
- `:343-348` Baldo 复活并播 `die`。
- `:352-355` `GoToCarPanel` 预置面板 + motion group。
- `:367-370` 距车 <5 格 → `getaway_car_open`；`:372-399` 距车 <0.8 格 → `getaway_car_close`。
- `:427-431` 尾气 ParticleSystem 全开 + `EnableHeadlights`（`_TintColor` alpha）。
- `:434-456` 2 秒右移 30 格，相机 manual override。
- `:457-471` `FreezeFrame` + 0 时标 + `time tube` credits。
- `:474-476` `AmmonomiconController.OpenAmmonomicon(isDeath, isVictory)`。

## 2. 产品实现

### 2.1 客机死亡表现重放（`src/EtgMultiplayerConvictDeathReplay.cs`，新增）

- `HasManualDeathShow` 提前认领：`BossFinalConvictDeathController` 在
  `ManualDeathHandling == false` 的前提下仍必须被认作"这条命有自己的表现"
  （`src/EtgMultiplayerBossDeath.cs:35-41`）。
- `ReplayBossDeathShow` 里按类型名走专用分支（`src/EtgMultiplayerBossDeath.cs:145-151`），
  因为通用反射入口只在 `ManualDeathHandling` 为真时才找入口方法。
- 复制体死亡剪辑：先播 `die`，再退回 `death`（`BossFinalConvict` 的作者剪辑名是 `die`；
  主机侧 `bodyClips` 里可见）。只问 `death` 会让复制体整段停在 `idle`。
- 复制体 `OnPreDeath` 订阅被摘掉，避免它自己再从健康链进入主机专属结局。
- 结局用**脱离锚点**携带 boss 坐标（复制体在结局开始前已被回收），
  由 `BossNativePresentationDriver` 驱动原生 `HandleBossKilled` enumerator。

### 2.2 权威围栏（同一文件）

- `ConvictClientEndingPrefix`：客机在任何同步 replay `MoveNext` 之外一律拒绝整条 `OnBossKilled`。
- 三个精确重载前缀 `ConvictClientFlagWritePrefix` / `ConvictClientCharacterFlagWritePrefix` /
  `ConvictClientStatWritePrefix` 只在 `ConvictAuthorityWriteActive`（同步 MoveNext 中）时拦截，
  与 #110 Guide 的围栏并存（各答各的 replay）。
- 围栏命中计数 `convictEndingAuthorityWritesBlocked`，run27 客机实测 `blockedWrites=3`。

### 2.3 两个实机暴露的真实产品缺陷

**(a) Past 场景自带输入锁让楼层永不就绪**（`src/EtgMultiplayerReconnect.cs`）

`ConvictPastController.Start` 给两名玩家设 `"past"` override，只有 `PastCameraUtility.UnlockConversation`
解除（`decompiled/PastCameraUtility.cs:5-17`）。`CurrentInputState` 因此读 `NoInput`，
`NativeFloorReady` 的 `InputReady` 恒假 → 主机从不发布 0xAE gen authority →
客机永不 ready（实测 `GEN-DIAG floor=2 closed=timeout layout=00000000`）。

修法只读不写：`IsPastSceneCutsceneScene()` + `PlayerHasOnlyInputOverride(player, "past")`，
即"唯一 override 就是场景自己的 past，且状态 NoInput"时视为就绪。
**绝不** `ClearInputOverride`/`SetInputOverride` `"past"`（第一版那样做会把原生已解除的锁每帧重挂，
玩家被钉在原地，用户截图确认过）。修复后实测 `closed=ready layout=99E50…`。

**(b) 客机复制体在原生 `ChangeToVisibility` 上 NRE**（`src/EtgMultiplayerRoomAdmission.cs` + `EtgMultiplayerRooms.cs`）

`ConvictPastController.HandleBossStart` 直接对 boss 调
`ObjectVisibilityManager.ChangeToVisibility(CURRENT)`（`decompiled/ConvictPastController.cs:288`）。
复制体在被调用时自己的 `Start()` 还没跑，`m_object` 为 null，`AcquireRenderers` 抛
`NullReferenceException`，整条原生开场协程中断（run23 客机实测：

```
NullReferenceException
  at ObjectVisibilityManager.AcquireRenderers ()
  at ObjectVisibilityManager.ChangeToVisibility (VisibilityStatus status, Boolean allowEngagement)
  at ConvictPastController+<HandleBossStart>c__Iterator1.MoveNext ()
```

并被 runner 判成 `RUNTIME_EXCEPTION B`）。
修法：`ChangeToVisibility` 前缀只在客户端、且 `m_object` 为 null 时补成 `__instance.gameObject`。
修复后 run24–run27 双端零 NRE。

## 3. 原生双端读数（run27）

| 格 | A（主机） | B（客机） |
| --- | --- | --- |
| N1 前置剧情 / 死亡剪辑 | `introStarted=True`，`bodyClips=[idle,intro,…,die]`，`BossFinalConvict(Clone)` | `introStarted=True`，`bodyClips=[die]`，`EtgmEnemy_0`（复制体） |
| N2 增援 | `reinforceSeen=True reinforceCount=8 reinforceClips=[rappel]` | `reinforceSeen=False reinforceCount=4`（复制体无 PlayMaker FSM，见 §5） |
| N3 阶段机 | `not-applicable(no-authored-stage-machine in BossFinalConvict*)` | 同 |
| N4 死亡与退休 | `observed:native-body-retired deathFrames=120` | `observed:replay-exit completions=1 deathFrames=74` |
| N5 结局链 | `baldoDied=True goToCarPanel=True carClips=[idle,open,close] exhaust=2/2 headlights=True(alpha=0.21) carDriveDelta=30.0 exitDoorDisabled=True lowerPanelsHidden=True playerHidden=True playerRevealed=True freeze=True timeTube=True credits=True creditsScrolled=True timeTubeFinished=True victorySettlement=True timeRestored=True endingRefusals=0 endingReplays=0 blockedWrites=0` | 同，除 `timeTubeFinished=False`（见 §5）；另 `endingReplays=1 endingCompleted=0 blockedWrites=3 localPastFlag=False` |

两端 `wrapper-result.json` 均为 `NATIVE_OBSERVED_REVIEW_REQUIRED`，`transportPassed=True`。

## 4. 静态门

`tests/test_convict_death_replay.ps1`：PASS 41 项。覆盖：主机认领、专用分支位置、三个精确围栏、
原生 enumerator 调用、Unity 自有 credits 子协程、零时标等待、abort 复原、`HasInstance` 保护、
锚点销毁、Past 就绪锁"只读不写"、复制体 OVM owner 修复。声明 `nativeUnityExecution=$false`。

`tests/test_guide_death_replay.ps1`（#110 回归）：PASS 56 项 —— 共享夹具改动没有破坏 Guide 路径。

`tests/check-fixture-conformance.ps1`：9 个夹具（gorgun/ammoconda/beholster/bulletking/gull/
dragun/highpriest/treadnaught/template）`compile/precheck/launch/keyset/argv` 全 PASS，
`COMPILE_SOURCE_SET=136`。六条断言仍红，且**在 main `75bc6717` 上同样红**，非本轮引入：

- `ROUTE_PLAN_SHAPE_{TEMPLATE,AMMOCONDA,BEHOLSTER,TREADNAUGHT}`（四个夹具的 `run.ps1:11` 路由形状不符）
- `FIXTURE_SEED_BASELINE_DECLARED`（gunon 的 wrapper 完全没有 `seed-baseline-diverged` throw；
  bulletking 的 throw 不在 `if ($LaunchGame …)` 作用域内）
- `DRIVER_IDENTITY_SECONDS_MATCH_FIXTURE`（gunon 驱动无 `observationSeconds=Nf` 字面量）

本轮已给两个 Past wrapper（convict、hunter）补上 launch-scoped 的 seed-baseline 拒绝
（`route.seedBaseline` 为 `not-applicable` 时放行，其它声明一律拒绝）。**没有**去修 gunon /
bulletking 那两处 —— 它们属于既有红项，改它们不在本票范围，且会顺带改动别人的夹具。

## 5. 验收边界（不得含糊）

- `INCOMPLETE` 的点：
  - **B 端 N2**：Hegemony 增援是 PlayMaker `BecomeHostile` 生成的场景 NPC，复制体一侧没有 FSM，
    因此客机不观察 `rappel`。这不是表现缺失（客机本来就不该跑场景 FSM），但**未获客机侧直接证据**。
  - **B 端 `timeTubeFinished=False`**：credits 子协程在窗口结束时仍在跑，`victorySettlement=True`
    已由团队结算接管（`convict client native ending replay finished: exit=Completed steps=473 settlement=1`）。
    即"结局完整播完并交给团队结算"有证据，"credits 自行收尾"没有独立证据。
  - 夹具血量上限 100，**不是正常难度验收**。
- 音频统一转 #334，本票不判音频。
- `NATIVE_OBSERVED_REVIEW_REQUIRED` 不等于产品验收通过；`productAcceptance=false`。

## 6. 清理

- 本轮 `build/` 从 run21–run27 逐轮删除：每轮结束即删 `native111-convict-N`、
  `native111-convict-N.trace.log`、`convictN-outer.log`、`compile-preflight-*`、`fixture-conformance-*`。
- 清理前后：`build/` **90 MB → 12 KB**（run27 一窗 84 MB + 预检 5.4 MB 全部删除），目录已空。
  轻量读数（双端 N1–N5 + wrapper 结论）留在
  [issue111-native-readings-20261027.json](issue111-native-readings-20261027.json)，
  完整窗口不保留、不可原样重放。
- `local/` 仍 BLOCKED（schema 2，`reviewCount=0`），不删。
