# #347 Bashellisk 逐节死亡流被材质守卫中断 — 修复记录（2026-10-26）

关联：[#347](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/347)、
[#85](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/85)、伞票 #332。
lane = `etgm-347-a1`，分支 `feature/boss-ammoconda-347`。

## #1886（2026-11-27）：长体死亡未登记，区别于材质失败

`BeginBashelliskCapture` 曾以活体 `0xAC` 的 32 节上限加头节点限制整个死亡流。`Body` 包含头，头＋32 节可登记，头＋33 节却在进入采样前抛异常；原生迭代器仍继续。客机即使没收到 `0xB9`，正常玩法移除也会将合法副本交给专用视图，并非必然回退到通用死亡演出。修复只将捕获根数的上限改为死亡流自身 `BashelliskDeathWire.MaxParts`；真正的精灵/粒子身份上限及组帧检查仍在，未改 0xAC 的长度、包格式或原生生长。

本机只读 `enemies_base_001` 的 `bashellisk.prefab` 及原生代码：初始为 10 节，从这里到 33 节需自然吞食 23 次，计时可反复生成拾取物，`Grow()` 在 `segmentCounts` 中选预制体后添加节点。普通头和四型身体各含本体、阴影，正常描边再加一个：头＋33 节为 68 个预置精灵、计普通描边共 102 个；首爆单精灵若与尾节重叠则为 103。此数只说明 B9 的 255 部件不是必然先到的上限，不是现场采样；未测出现频率。本票不改超长活体的 0xAC 表现，也不保证整场所有特效/材料或期限都能覆盖。

独立离线对照：同一最终租约夹具编译父版 `7dc4e931`，77 项中 2 败（头＋33/85 节都在登记前报 `native body exceeds capture bound`，后续未跑）；候选 86 项全过。头＋32/33 节按每根三个精灵分别重组 99/102 个不同 ID，首帧分片逆序到齐前不交付；头＋85 节可登记，258 个精灵仍在采样时受到 255 个身份上限限制。另用独立的 102 部件首帧喂接收端真实组装器和视图，缺首片时没有精灵，补齐后 102 个模型渲染器启用：生命周期 16/16；捕获时钟 7/7。不是同一帧从头到尾在线传输。四组均编译成功、无意外异常，临时源码和 EXE 已清。完整产品编译 642 源、0 错 48 警告，未部署。未跑旧变异包、未实机或使用 WINDOW，不追加 #85/#332 验收。

## #1888（2026-11-27）：视图的创建、应用与日志

`HandleBashelliskDeath` 完成组帧不等于成功应用。`TickBashelliskDeathStreams` 现在先调用真实 `Apply`，只为返回 true 的前三帧写日志；额度用完仍调用，下一个有效姿态照常更新。成功日志在原绘制异常处理之外。B9 End 先于玩法移除时，仍正常退役普通副本，不创建过时视图，也不打印 `view created`。

同一终稿生命周期夹具，四个新序号各 Tick 三次。父版 `0322ce16` 打印的三个 apply 序号为 `1,1,1`，候选为 `1,2,3`；两版第四帧精灵 x 均为 4。End 先到的创建行 1→0、实际创建仍为 1；首帧资源解析失败时的成功应用行 1→0，绘制失败行仍 1。父版在未建却报创建的首条断言退出 1；以上数值来自其断言前实录，后两条未执行。候选 23/23，另测接收端时钟 7/7。初稿两版均因测了替身的 GameObject.transform 而非真实写入的 tk2dSprite.transform，先败在第四帧，没到日志对照；该次不计实锤。终版独核无阻断，642 源编译 0 错 48 警，临时源码及程序已清。只修诊断；#85 旧观察器另读实际视图与部件，不重写其测量。未实机、未用 WINDOW。

## 1. 原生证据（修好诊断后才看清的真实失败对象）

`build/native85c-20261026-201934`（候选 `B050A9F4…`，仅含诊断改动）主机：

```
Bashellisk death observation failed: System.InvalidOperationException:
Bashellisk legacy sampled material changed
 [sprite=VFX_Shelleton_Death(Clone)003 collection=VFX_Enemy_Collection id=75 override=0,
  layer:22!=0,sortingLayerID:-1981987969!=0 legacySource=VFX_Shelleton_Death]
 [descriptor also unavailable: material=lit cutout perp/Brave/LitTk2dCustomFalloffTiltedCutout
  layer=22 sortingOrder=0]
  at EtgMultiplayer.BashelliskDeathResources.CaptureMaterial
  at EtgMultiplayer.BashelliskDeathSampler.Sample
  at EtgMultiplayerPlugin.TickBashelliskDeathCaptures
```

⇒ 失败的是**死亡特效精灵**，不是头/节段材质。两件事叠加：

1. `Brave/LitTk2dCustomFalloffTiltedCutout` 不在材质目录里，只能走 legacy；
2. legacy 先按 collection/kind/override 任取一个 prefab 候选，再要求**运行时**层/排序/材质
   与该候选逐字段相等。同集合里候选不止一个，且原生特效在运行时会改排序层，
   所以合法表现被判为「越界」，`TickBashelliskDeathCaptures` 把整条 capture 丢弃。

## 2. 修法（三层，各自可独立验证）

| 层 | 改动 | 为什么 |
| --- | --- | --- |
| 材质目录 | 新增 `VfxCutout`（kind=3），只接受 `Brave/LitTk2dCustomFalloffTiltedCutout`，shader 由 `ShaderCache.Acquire` 在两端各自取得 | 这类原生特效从此能随流发送**当前材质**，不再被迫退回 legacy |
| 线上记录 | `Flags` bit5 = `FlagRuntimePresentation`，复用普通精灵记录里未使用的 +52..+76 字节携带 `sortingLayerID`（int）/`sortingOrder`（short）/`ignoreTilt`（byte）；旧记录该位为 0，解码行为不变 | 没有材质描述的 legacy 部件以前**只能**继承 prefab 的层/排序，运行时的变化根本无法表达 |
| 准入 | `CaptureMaterial` 先尝试目录捕获；不可描述时按**身份**（声明集合 + kind + override）走 legacy，不再拿 prefab 的表现值当判据；客户端在带表现通道时优先使用线上值 | 「同一份声明资源」与「表现等于 prefab 初值」被混为一谈，是这次丢流的根因 |

**没有放宽资源白名单**：未声明集合、无对应 kind/override 候选、候选歧义仍拒绝；
目录外的其它 shader 仍不可描述。`ResolveCore` 的候选歧义判断只在**不**携带表现通道时
比较层/排序，override 材质身份仍然总是比较。

协议 `WireProtocol.Revision` 141 → **143**（记录布局变了，旧端按 Flags 掩码拒收，不能静默混跑）。142 曾是中间候选，未合并；最终 143 另含运行时 layer。

## 3. 离线验证

- `tests/test_bashellisk_death_visual.ps1`：`BASHELLISK-VISUAL 54`、`PARTICLE 40`、
  `DIAGNOSTICS 31 mutants=15`、`INTEGRATION 107 mutants=19`、真机 API 编译 PASS。
- 其余套件全绿：death_wire、death_sampler、death_resources、death_lifecycle、
  death_transport、death_capture、materials（`1064 checks, 0 failures`）。
- 新增回归用例：`VfxPeer` 构造真实使用 VFX shader 的集合，覆盖
  「VFX 描述随流往返 + 对端用当前材质」「运行时排序/倾斜经表现通道到达对端」
  「无描述 legacy 部件也能收到排序/倾斜」「未声明集合与无候选 override 仍拒绝」。
- 变异负控含：VFX kind 被写成 Lit、编码端不写排序层、采样端不置表现标志、
  应用端忽略表现 tilt——任一退化都会被检出。
- 测试基础设施同步：`Renderer.sortingLayerID`、`SortingOrder`、`ignoresTiltworldDepth` 等 stub
  字段补齐；`kind=3` 由「非法」改为合法后，两条旧负控改为 `kind=4`。

## 4. 验收边界

- 离线全绿 ≠ 原生通过；原生双端窗结果另记于本文件末节/#85 记录。
- `build/native85d-20261026-211324` 是**环境性失败**：A 端心跳停滞 90.2s、未进 Boss 房，
  `runnerError=FRAME_HEARTBEAT_STALLED`，不能当作产品判据。
- `build/native85e-20261026-211944`、`build/native85g-20261026-213023` 同类：B 端停在
  frame=243（`lastFrameSeconds=11.608`），`Responding=False`，A 端持续跑帧；均未进 Boss 房。
  B 端日志只有 `FRAME-SPIKE ms=1941.9` 后无后续，无产品异常栈。这类窗只记环境性失败。
- `build/native85f-20261026-212313` 未进游戏：`COMPILE_PREFLIGHT_FAILED`，原因是
  `COMPILE_ONLY_TOUCHED_NOT_ACCEPTABLE:False`。分支改动过 5 个 Bashellisk **离线测试套件**
  （Lease / MaterialIntegration / MaterialWire / Materials / Sampler），它们本就不链入
  `RealPlayProbe.dll`，却不在 `run_real_play_probe.ps1` 的显式排除清单里。已把这 5 个名字
  补进该清单（排除项仍逐条打印，不是静默降级），提交 `8fd62e4`。
- PR：<http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/351>。

## 5. 第二处原生失败与第二层修复（native85h，2026-10-26）

`build/native85h-20261026-213425` 双端已进 Boss 房（候选 `CDCDE56A…`），但主机仍抛：

```
Bashellisk material capture failed for sprite=shadow collection=Shadow_Collection id=17:
Bashellisk legacy capture candidate ambiguous
 [sprite=shadow id=17 override=0 material=shadow material/Brave/LitTk2dCustomFalloffTintableTilted
  layer=22 sortingOrder=2]
```

⇒ VFX 那处修好以后，下一类部件是**阴影**：同集合有多个已声明源、材质无目录描述、override=0。
采样端把「不同 Source」一律当歧义，而 `ResolveCore` 在带运行时表现时本来就允许这种情况。
两端规则不一致，capture 又被整条丢弃（N4 `clientDeathStreams=0`，不是网络丢包）。

修复分两点：

1. `ResolveLegacyForCapture` 只在 `presentation != null && presentation.HasPresentation` 时
   接受「仅表现不同」的多个源；override 材质身份不同仍拒绝，旧的单参调用形状仍拒绝。
2. 回归用例随即发现：无材质描述的 legacy 部件在客户端**仍继承 prefab 的 layer**
   （实得另一个阴影的 layer=7，而主机是 22）。表现通道必须同时携带 layer。
   普通精灵记录 `+53`（原保留字节）新增 0..31 的 layer；采样端写入并在越界时拒绝，
   `BashelliskDeathVisual` 在 `HasPresentation` 时用线上 layer。
   注：`+75` 不能用作整型 layer，它落在裁切区的 float 有限值检查里；已改走 `+53`。

新增回归 `shadow candidates resolve with runtime presentation` /
`shadow candidates still ambiguous without presentation`，变异负控新增
`shadow-candidate-presentation-gate`、`runtime-presentation-layer`。

### 第二层修复后的离线结果

- `build/bashellisk-death-visual-20261026-215736-325`：VISUAL 54、PARTICLE 40、
  DIAGNOSTICS 31（15 变异）、**INTEGRATION 109（21 变异）**。
- death_wire 5608（16 变异）、death_sampler 433（8 变异）、death_resources（4 变异）、
  death_lifecycle 13、death_capture 22 + LEASE 66（17 变异）、death_transport 真机 API 编译 PASS、
  materials **1064 checks / 142 mutants** 全过。
- 候选 DLL `1F943E5E73652C3097757BA642889DDFD1EEA7671AB92D3401D7E5958C7C0E7E`（`BUILD-OK NOT-DEPLOYED`）。
- `test_bashellisk_death_sampler.ps1` / `death_capture.ps1` 的 stub `GameObject` 原先没有 `layer`，
  已补齐，不是跳过套件。
- `build/native85i-20261026-220013`（候选 `1F943E5E…`，含阴影/layer 修复）：A 端 frame=1310
  停滞 90.1s、B 端随后 FOCUS-STALL，仍未进 Boss 房，属环境性失败，不作产品判据。

## 6. 原生第三窗（native85j）与后续动作

`build/native85j-20261026-220247`（候选 `1F943E5E…`）：
- 双端进入真实 `BashelliskRoom01`，wrapper `NATIVE_OBSERVED_REVIEW_REQUIRED`，
  `transportPassed/presentationPassed=true`（这只是夹具读数齐全，不等于产品验收）。
- **客机首次出现 `clientDeath=1 clientDeathStreams=1`**（此前两窗均为 0）。
- 主机仍有一条 `Bashellisk sampled pose rejected`，`clientDeathPartPeak` 仍
  `unobserved(phase-absent:no-client-death)`，因此 N4 **未通过**，不合并、不关票。
- 采样器与 `BashelliskDeathWire` 增加**失败路径专用**的拒绝原因（部件 id/kind/collection/
  sprite 与具体字段），接受规则不变；下一窗据它定位最后一条打包拒绝。

独立静态核验（Opus，refuted→已修）指出 `ResolveCore` 在无表现通道时的候选歧义比较漏了
`renderer.sortingLayerID`：两个仅排序层不同的已声明源会被静默合并到最后一个 prefab。
已补该字段，并新增 `legacy peer refuses sorting-layer-only ambiguity` 客户端负例。

协议号单一来源门 `tests/test_protocol_revision_sync.ps1` 起初 FAIL（文档仍写 141）；
`docs/current/DIAGNOSTIC_LOG_FETCH_PROMPT.md` 的 6 处已随源码更新为 143，
复跑 `REVISION_SYNC_OK revision=143 checks=9`。

最新离线：`build/bashellisk-death-visual-20261026-220850-656` INTEGRATION **110**（21 变异）；
death_wire 5608、death_sampler 433、death_capture 22 + LEASE 66、death_resources 4 变异均 PASS。

### native85k（候选 `948B32CD…`）

拒绝原因已细化到 `part=3 presentation-bytes parts=10`、`part=4 presentation-bytes parts=7`。
`native85l` 进一步打印 kind 与 +52..+63/+75/+76 的实际字节；本窗仍未通过 N4。

## 7. 最后一条打包拒绝已定位并修复（native85l + 离线复现）

`build/native85l-20261026-221312` 主机：

```
Bashellisk sampled pose rejected
 [part=3 kind=2 presentation-bytes 52=1 53=22 54=0 55=0 62=0 63=0 75=63 76=0
  sortingLayer=-1981987969 order=0 parts=10]
```

- `kind=2` = **裁切精灵**；`+75=63` 是 `ClipTop=0.875f` 的浮点字节，不是非法保留位。
- 我此前把 `+75/+76` 当成表现通道的保留零，实际裁切数据占 `+64..+76`，两段检查重叠。
  这让每个带裁切部件的死亡采样帧被打包校验拒绝，整条流终止。
- 修复：表现通道只校验自己占用的 `+52..+63`；`+64..+76` 仍由原有裁切有限值/顺序检查覆盖。
  **没有放宽资源准入、姿态范围或裁切校验。**
- 新增离线复现 `clipped presentation sampled` / `clipped presentation encodes` /
  `clipped presentation roundtrip`（修复前同一用例报出与原生完全一致的字节串）。

离线最新：VISUAL 54 / PARTICLE 40 / DIAGNOSTICS 31（15 变异）/ INTEGRATION 110（21 变异）、
death_wire 5608（16 变异）、death_sampler **436**（8 变异）、death_capture 22 + LEASE 66、
death_lifecycle 13、death_resources 4 变异、death_transport 真机 API 编译、
materials 1064 / 142 变异，全部 PASS。

### native85m（候选 `8CDF2E6B…`）：采样端已无异常，转查客户端建立视图

- 主机整个窗口**没有** `Bashellisk death observation failed`，说明裁切重叠修复生效。
- 但客机 `clientDeath=0 clientDeathStreams=0 views=0`。当时曾把 `dack=18/0/0` 读成
  「收到 18 个 B9 包」，该读数其实属于通用死亡流，**不能作为 B9 证据**；后文以 native85o 的
  B9 组帧/视图创建日志为准。
- `TryBeginBashelliskDeathView` 的 actor/head、dungeon、enemy state、cell、room、capacity
  六个前置条件原来全部静默返回 false。已加 `Bashellisk death view refused id=… reason=…`
  日志（`src/EtgMultiplayerBashelliskDeathTransport.cs`），下一窗据原因修。
- 本窗仍不满足 N4，不合并。

### native85n/o：视图建立与「无头控制器」日志的真实含义

- 新增 B9 专用计数/日志后（`dack` 是通用死亡流，不可当作 B9 证据），native85o 客机明确出现：
  `Bashellisk death frame assembled id=25 seq=2 parts=35 ended=False`、
  `Bashellisk death view created id=25 packets=9 invalid=0 frames=1 hasFrame=True closed=False`。
- native85n 的 4 条 `no-head-controller`（id=66..69）经 `replica silhouette` 对照，guid 全是
  `f38686671d524feda75261e469f30e0b` = **Bashellisk Body Pickup**，不是头部 id=25。
  这些附属物没有 head controller 属正常；日志已改为带 name/guid 的 `skipped`，不再误读为头部拒绝。
- 但夹具 `BASHELLISK-DEATH-CLIENT` 一次都未打印，N4 仍 `views=0`：需要区分视图被立即
  销毁（leave/过期/close）与夹具读取缺口。已在 `TickBashelliskDeathStreams` 加有界
  `view apply` / `view dropped` 日志，native85p 取证。

## 8. 产品链路已通，最后一处是夹具读取缺口（native85r）

`build/native85r-20261026-223832` 给出完整链路：

```
A Bashellisk death capture begin id=25 segments=13 pools=13
A Bashellisk death publish seq=2 parts=40 chunks=10 ended=False
A Bashellisk death capture end id=25 steps=13 published=139 remaining=0.00
B Bashellisk death frame assembled id=25 seq=2 parts=40 ended=False
B Bashellisk death view created id=25 packets=20 invalid=0 frames=2 hasFrame=True closed=False
B Bashellisk death view apply parts=37 seq=3 closed=False
B Bashellisk death view dropped leave=False expired=True terminal=True
```

即：主机持续发布 139 帧、客机组帧并**实际绘制**，视图按既有 8 秒生命周期正常结束。
没有非法包、没有材质/打包异常、没有 admission/draw failure。

但同一窗夹具仍 `clientDeathStreams=0 views=0`。根因在夹具而不是产品：
`SampleBashelliskClient` 把整段 `bashelliskDeathStreams` 读数放在 `if (replica != null)` 内，
而产品建立死亡视图时会**主动销毁副本**（`TryBeginBashelliskDeathView` 末尾
`UnityEngine.Object.Destroy(actor.gameObject)`）。副本一旦按设计消失，读数就再也不执行。
已把该段移到副本判断之外，并加独立的 `BASHELLISK-DEATH-READ-FAILED` 捕获。
这不改任何判据阈值，只让原本就存在的读数在产品真实的生命周期内被采到。

- `compile-gate.ps1`：`status=PASS errorCS=0`（移动代码块时曾漏一个 `}`，已修并复跑）。
- `selfcheck.ps1`：PASS。
- `test_bashellisk_death_transport.ps1`：变异锚点更新到当前准入/诊断代码后全绿，
  `REAL-ENGINE-API-COMPILE PASS`；测试替身补 `AIActor.name`。
- native85p/q 为环境性停滞/收尾重叠窗，不作产品判据。

### native85s：读数出现但状态机仍丢弃，第二处夹具缺陷

- 夹具日志已能打印 `BASHELLISK-DEATH-CLIENT streams=1 closed=0 views=1 terminal=1 replicaAlive=0`，
  但 N4 汇总仍是 0：`BashelliskObservationState.Client` 自身也有 `if (!sample.ReplicaPresent) return`，
  把刚读到的死亡流峰值丢在同一帧。
- 已把「副本退休记录」与「死亡流读数」拆开；副本不存在只表示 retired，不再 return。
- 新增离线场景 `ScenarioDeathAfterReplicaGone`：副本存在 → 副本被死亡视图销毁而流仍存活 → 关闭。
  该场景初次报 0 时还暴露用例自身把 `HasDeathStreams` 绑到 `present` 的错误，已改为独立输入。
- `build/issue85-selfcheck-final4`：`SELFCHECK-REPLICA-GONE-N4 … clientDeath=1
  clientDeathStreams=1 closed=1 views=1 terminal=1`，`OBSERVATION-GATE-CHECKS checked=18 failed=[]`，
  整体 PASS；compile-gate PASS。

## 9. 原生收单窗与验收边界

**收单窗 `build/native85t-20261026-225331`**，候选 DLL
`E59E97EF8B227275B3B29C46579870CCA44B2BBD2D1BE5050AF9D2918EDFE4C8`，
`NATIVE_OBSERVED_REVIEW_REQUIRED`，`runnerError=null`，双端真实 `BashelliskRoom01`。

| 读数 | A | B |
| --- | --- | --- |
| N1 | intro seen=1 | intro seen=1 clientPhases=4 clientIntroSprites=2 |
| N2 | segments 11→12，growEvents=1 | clientFramesMax=1 clientPartsMax=11 |
| N3 | pickupMax=3 feedCompleted=1 grows=1 | clientPartsGrowth=1 |
| **N4** | hostDeath=1 deathEdgeInferred=1 | **clientDeath=1 clientDeathStreams=1 closed=1 views=1 terminal=1** |
| N5 | hostRetired=1 | clientRetired=1 |

⇒ #347 的「材质/表现守卫把整条逐节死亡流丢弃」在该候选下已不再发生，客机确实建立并绘制死亡视图。

**边界**：`clientDeathPartPeak` 仍 `unobserved(phase-absent:no-client-death)`，逐节死亡粒子峰值、
逐节动画相位与屏幕逐格比对不在本次证明内；A 的 `deathSegments` 在 actor 已移除后按设计
`phase-absent`。本票只关闭已证明的死亡流缺陷，不声称 #85 全矩阵已验收，#85 继续保持 open。
wrapper 的 `productAcceptance=false issueClosureEligible=false` 是夹具固有保守值，未被改写。

最终候选提交前的最后一次构建为 `AB48BD3714ECE0FF3B406A9AB187FB5E2DEACF085EDAFCD82AB36162DB7F1DA8`
（仅比收单窗多有界日志/注释与 capture 采样计数命名差异）；离线门在该源码上复跑：
VISUAL 54 / PARTICLE 40 / DIAGNOSTICS 31（15 变异）/ INTEGRATION 110（21 变异）、
death_wire 5608（16 变异）、death_sampler 436（8 变异）、death_capture 22 + LEASE 66（17 变异）、
death_transport + 真机 API 编译、materials 1064 / 142 变异、
`REVISION_SYNC_OK revision=143 checks=9`，`BUILD-OK NOT-DEPLOYED`。

## 10. 本轮清理（2026-10-26）

- 输出根：`etgm-347-a1/build/`。清理前本轮相关目录合计约 **8.31 GB**（见
  `build/issue347-output-inventory.json`、`build/issue347-cleanup-plan.json`）。
- 已退役：native85c..85s 的窗口运行时副本、bashellisk-* 可再生编译/变异输出、
  预检输出、hang85 诊断工具与 shadow-repro 临时编译目录。
  删除目录 162 个、日志文件 20 个，回收约 8,152,772,013 B。
- 保留（有明确用途）：
  - `build/issue347-final-evidence/`（约 3.3 MB）：收单窗 wrapper/receipt、两端产品+夹具有界日志行、
    少量死亡/退场截图与证据索引，**不含原始整局日志和运行时副本**；
  - `build/bashellisk-death-visual-20261026-225616-285/`、`death-sampler-20261026-225633-631/`、
    `death-transport-20261026-225640-477/`：最终候选源码对应的门结果与输入身份；
  - `build/issue85-selfcheck-final4/`：副本消失场景的轻量自检结果；
  - 当前候选 DLL、`native85c-path.txt`（仍指向已退役的收单窗原名，仅作身份记录，
    完整运行时不再保留，原始收据已收进 evidence bundle）。
- 原始收单窗 `build/native85t-20261026-225331/` 的完整副本不再存在；其收据与关键日志行已保留，
  不据此声称可原样重放。清理回执：`build/issue347-cleanup-receipt.json`。
- 清理后整个 build 约 21,016,233 B。
  未触碰正式插件、游戏资源、存档、配置、`.codegraph`；未使用 `local/`（故无需 prune_local 计划）。
