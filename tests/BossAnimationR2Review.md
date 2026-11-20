# Boss 动画复审独立支线（2026-11-20）

关联 [#1302](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1302)。基线 `81ca2ce3`，隔离树 `%TEMP%/etgm-animation-r2-boss-20261120`，分支 `fix/animation-r2-boss-20261120`。CodeGraph 仅以 SQLite `mode=ro` 读取原仓库旧索引导航，结论以当前源码、decompiled 和资源读数为准。PS 7.6.5、禁 profile。已读 #1290/#1291 正文及全部评论，不重复其已合入修复。

## 确定修复：Meduzi 入场使用错误时钟

原生 `GenericIntroDoer.cs:169` 在 `InvariantUpdate(realDeltaTime)` 中推进登记的动画器；`:293` 登记并禁用身体动画器，`:322` 调用专有入场，再选择 authored `introDirectionalAnim`。`MeduziIntroDoer.DoIntro` 自己只处理影子透明度，身体的推进写者是 GenericIntroDoer。

客机 `EtgMultiplayerBosses.TryStartClientMeduziIntro` 已按实际主机剪辑/帧接入，但随后启用根动画器，其原生 `LateUpdate` 调用 `GetDeltaTime`。`tk2dSpriteAnimator.cs:1096` 先选时钟，有 AIActor 时又取 `AIActor.LocalDeltaTime`；`AIActor.cs:463` 为游戏 DeltaTime 乘局部倍率。零速或减速时，这不是主机入场使用的 invariant delta。

本轮使用既有 `%TEMP%/unitypy_site13` 的 UnityPy 只读 `EtG_Data/StreamingAssets/Assets/enemies_base_001`，按 GameObject 名 `Meduzi` 定位唯一 prefab，遍历真实组件脚本与 typetree：

| 组件 | 实际字段 |
|---|---|
| tk2dSpriteAnimator | `m_Enabled=1, AnimateDuringBossIntros=0, AlwaysIgnoreTimeScale=0` |
| GenericIntroDoer | `preIntroAnim=idle, introAnim="", introDirectionalAnim=intro` |

修复只涉及 `EtgMultiplayerBosses.cs` 和 `EtgMultiplayerMeduziBodyAnimation.cs`：在现有入场记录保存原 `ignoreTimeScale`，入场期间临时设为 true；`EndClientMeduziIntro` 在新动作剪辑早退之前恢复原值。不改协议、Mod、World、版本或任何共享当前文档，不增补清场防护。真实 `ClearBossState` 已先 EndClientBossIntro 再 ClearMeduziVisuals。

## 实际离线验证

扩展原 `test_meduzi_animation_sync.ps1` / `MeduziAnimationSyncTests.cs`，编译实际产品 Animation/BodyAnimation/Wire、实际 Mod 根消费者与 Bosses 入场方法，并抽取实际原生 `LateUpdate/GetDeltaTime/UpdateAnimation/SetFrameInternal/ClipFps` 及 `AIActor.LocalDeltaTime`。Unity对象、动画注册、传输和绘制仍由边界桩承担，未加载游戏。

同一145项：基线 **15失败**，候选 **0失败**。原55项保留；新增90项包含游戏delta为0、0.0025、0.02，局部倍率0.5，原ignore值两种，正常结束、主机离开intro、删除、清场实际调用顺序、新动作先接管五种交还。每组验证入场真实 LateUpdate 的推进、恢复原值，以及战斗重新服从原生时钟。

首版145项21失败也保留在 `build/meduzi-clock-red`：其中6项把直接清内部表当作清场，未经过真实清场的 EndClientBossIntro，不计产品缺陷；夹具改为真实调用顺序后，红绿分别在 `meduzi-clock-red-r2` / `meduzi-clock-green-r2`。未修改旧结果。

在本 worktree 下执行：

```powershell
$nativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled'
$harmonyPath = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core/0Harmony.dll'
pwsh -NoProfile -File tests/test_meduzi_animation_sync.ps1 -OutputDirectory <全新绝对路径> -NativeRoot $nativeRoot -HarmonyPath $harmonyPath -BaselineRevision 81ca2ce3
pwsh -NoProfile -File tests/test_meduzi_animation_sync.ps1 -OutputDirectory <另一全新绝对路径> -NativeRoot $nativeRoot -HarmonyPath $harmonyPath
```

完整编译调用原仓库 `tools/build_review_candidate.ps1 -SourceDirectory <本树/src> -OutputDirectory <本树/build/product-build-r2>`，**545源、0错误100警告**，构建入口已清理自有编译临时目录。无需主控产品接线。组合根夹具的 `EnemyBodyAnimationClockTests.cs` 中 tk2d 桩需要新增 `ignoreTimeScale` 布尔字段，交由该支线维护者整合；本树没有修改根夹具。

## 独立退回：新动作立即交还

首提交 `90a0a40c` 被独立核验退回：BodyFinished/BodyCancelled在入场中起播新剪辑时没有结束入场时钟借用；原145项的action分支随后人工调用End，不能证明命令自身交还。上述旧运行结果保留，不据此声称该缺口已验。

补修在身体动作和潜水命令实际接管前调用既有EndClientMeduziIntro；新动作已由AIAnimator持有时，旧Boss入场标记/根intro样本不重新起播入场。产品仅增加三行，不改战斗时钟、协议、Mod或World。

改原action用例取消人工End，并增加真实入场→BodyFinished/BodyCancelled/UnderwaterDisappear/UnderwaterReappear→立即检查恢复→原生LateUpdate→旧入场样本再到的24组用例。仍覆盖零速/慢速/常速、局部倍率0.5及原ignore值两种，保留静音归属。新动作下次LateUpdate之前没有人工End、Stop、Play或清除Boss入场标记。

同217项以 `-BaselineRevision 90a0a40c` 对首提交执行：**69失败**；补修候选 **0失败**。输出为本树 `build/meduzi-handoff-red` / `meduzi-handoff-green`，命令及NativeRoot/HarmonyPath与前节相同。`build/product-handoff-build/result.json` 完整545源编译 **0错误100警告**。补修仍待独立复核；旧145项和退回结论不改写。

## 其它已核路径与限制

| 模块 | 本轮核查与结论 |
|---|---|
| Meduzi Animation/BodyAnimation/对应 wire | #1290可靠动作和连续姿态独立水位、延迟actor队列、同clip速率消费保持；本轮修复是后续原生时钟来源，非重复修入场初相位。 |
| BossActorVisuals/Wire | 对照BroController与#1291；当前阶段/时间、迟建、回池与墓碑已有实现，不重复建票。D0 Build确有5个GetBytes临时数组，但通常狂暴期仅每0.5秒发送一次，未变的初始非狂暴状态不发包；本轮不单独立性能票、不改此路径。 |
| BossChildren/Wire | 检查完整帧组装、源子件显隐、扁平复制体及姿态/颜色/材质落点；使用主机实际sprite帧，不启用本地子动画器；未证新播放争写。 |
| BossParts | 实现位于ReplicaParts；Bashellisk节段采spriteId及相对姿态，接收端不启本地动画器；本轮未改插值或刚体。 |
| BossNativePresentation Driver/Scheduler | 读Gunon/Guide/Convict消费者。scheduler未推进时driver仍刷新Steps的候选，需要真实调用触发证据；当前消费者由Unity恢复后才Tick，监控走Tick(false)。不为无证候选建票。 |
| Dragun/Advanced Dragun 入场 | 原生dummy登记GenericIntroDoer手动推进；客机Sampler/Visual使用实际sprite与独立复制体，粒子使用主机age。未证与Meduzi同类时钟误用。 |
| Gull 入场 | 原生InvariantUpdate推进登记动画；客机隐藏voice显式UpdateAnimation(unscaledDeltaTime)，身体另走采样。未证与Meduzi同类时钟误用；未声称跳相位声音时间已验。 |
| Old King/通用入场 | 读取BulletKingIntroDoer和Bosses的相位/根/复制体路径。旧“争写”候选仍缺具名资源和产品触发证据，本轮不把怀疑升级为缺陷或验收通过。 |

独立反驳核验及PR由主控安排。未执行实机、部署、发行或WINDOW配对，N/T不适用。未审尸体、爆炸、BeamHold及根/D2子动画实现。没有声称全Boss像素/网络延迟验收完成。

## 本轮自有清理

四个初修及两个交还补修Meduzi切片输出目录的生成C#、测试EXE及Harmony/Cecil/MonoMod依赖副本已清理，保留compile/result日志和轻量JSON；三个完整编译输出由构建入口清临时目录。删除前核绝对路径位于本worktree/build，逐级无重解析点，所有者为当前管理员组，无活跃消费者；仅删本轮明确文件名。未触碰local、原仓库.codegraph、正式插件、游戏资源、存档配置及他人输出。本worktree源码保留供PR与独核。
