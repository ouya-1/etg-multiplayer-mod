# #1308 Boss死亡共享寿命双时钟复核

基线 `49ce93d3`，同一隔离分支 `fix/animation-r2-death-20261120`。仅后续共享寿命修复；不改写#1303–#1306的已完成结果。PowerShell 7.6.5禁profile；原生decompiled只读；未执行游戏、未部署发行，未用WINDOW，N/T不适用。

## 具名正常触发

`BossKillCam.EndSequence`（原生 `BossKillCam.cs:111–136`）先逐玩家清 `bossKillCam` 输入锁、恢复时间倍率，再调用 `hackGatlingGullOutroDoer.TriggerSequence()`。`GatlingGullOutroDoer.Start` 把原生尸体控制器登记到此入口；TriggerSequence实际生成100只鸦并启动HandleSequence。

`GatlingGullOutroDoer.HandleSequence:66` 等待8个游戏秒，然后用 `BraveTime.DeltaTime` 缩身3秒，再逐只令鸦飞走。`GatlingGullCrowController.Update:47/58/63` 用同一游戏delta升高、加速和移动。`SuperhotItem.Update:11–34` 在玩家恢复AllInput/OnlyMovement、持有手表且静止时正常设置0.01倍率；因此鸦群尾段并非被击杀镜头锁定的invariant演出，8秒等待可超过45墙秒。只要主机仍采样可见鸦、客户端仍接到有效序号，旧共享寿命却会在45墙秒结束双方展示。这是本次建票的具体触发，不需要改钟或强制导演才能形成。

普通/高级枪龙亦消费同一寿命API，但其死亡首段设置全员输入锁与PreventPausing，手表会暂时退出；不把它们宣称为同一手表触发证据。普通龙 `LerpCrackEmission/LerpCrackColor` 用INVARIANT_DELTA_TIME，其他死亡阶段有动画与WaitForSeconds；本次只修改展示最长保留期，材质/动画仍按主机实际结果采样，原生invariant写者保持不变。恶魔墙的0xBE观察、组包与新鲜度是独立实现，不消费BossPresentationLifetime，未修改。

## 实现范围

- `BossPresentationLifetime` 构造、ObserveSource、AcceptFrame、Finished显式增加 `gameTime` 参数。45秒最大寿命用 `gameTime - startedGameTime`；3秒stale和2秒End重发仍用原 `now` 墙钟，结束重发不因重复ObserveSource延长。不保留旧单钟重载，不增guard/helper或新的超时常数。
- `BossChildren` 全部主客调用、`BossDeathView`和`BossDeathViewWire`、`GullOutro`均同时传 `Time.unscaledTime` 与 `BraveTime.ScaledTimeSinceStartup`。`World.BuildEnemyRemovalPacket:1044`也有一个真实Finished调用，本轮仅该行补参数，主控集成必须带上。
- Gull尚未收到首个完整帧的45墙秒等待仍保留，属于等待接流而非有效演出寿命；首次完整流后采用共享双时钟。部分帧不刷新stale；孤立pending的10墙秒、网络发送节拍均不变。断流即使暂停仍有限清理。
- 无wire格式或兼容号变化，无NativeCorpse45/Claim8扩修，无新的原生特效调用。

## 离线运行

仓库没有名为 `test_boss_presentation_lifetime.ps1` 的旧入口；现役寿命测试是 `test_boss_children_retirement.ps1` 开头执行 `BossPresentationLifetimeTests.cs`。本次更新这个入口及另外两个真实套件。runner接受 `-SourceDirectory`、独占新TEMP `-OutputDirectory` 和仅跳过变异的 `-NoMutations`。`test_boss_death_view.ps1` 移除旧SHA检查，输入直接来自源码；生成源/EXE结束按路径、重解析点、所有者及活跃消费者核验后删除，保留日志。没有新增源身份快照断言。

命令均在隔离树执行：

```powershell
pwsh -NoProfile -File tests/test_boss_children_retirement.ps1 -OutputDirectory <fresh TEMP child>
pwsh -NoProfile -File tests/test_boss_death_view.ps1 -OutputDirectory <fresh TEMP child>
pwsh -NoProfile -File tests/test_gull_outro.ps1 -OutputDirectory <fresh TEMP child>
```

| 套件 | 旧产品真实运行 | 当前候选 | TEMP结果 |
|---|---|---|---|
| 寿命/子件 | 旧寿命59项过；新增调用链在“slow streamed death retains replica beyond 45 wall seconds”失败，中止式夹具不冒报完整失败总数 | 寿命67、子件454项通过，11变异检出 | `etgm-r2-lifetime-children-red-20261120-r1` / `etgm-r2-lifetime-children-green-20261120-r2` |
| 死亡镜头 | 新增真实调用链在“slow death camera retains fresh stream beyond 45 wall seconds”失败，中止式夹具 | 173项通过、8变异检出 | `etgm-r2-lifetime-view-red-20261120-r1` / `etgm-r2-lifetime-view-green-20261120-r1` |
| 鸦群 | 234项4失败 | 同234项0失败、30变异检出、8接线检查 | `etgm-r2-lifetime-gull-red-20261120-r1` / `etgm-r2-lifetime-gull-green-20261120-r1` |

子件与镜头红例在API变更前编译原产品并实际运行失败；早期runner只存stdout，FAIL文本在执行工具stderr回执可见，后续已将stderr并入日志，未重跑或伪造旧日志。鸦群红例完整保存于baseline.log。子件绿r1先发现World真实调用漏参数，编译失败保留为集成失败，不算通过；修正该唯一World调用后r2完整通过。

新增覆盖100墙秒持续0.01倍的双端寿命、70墙秒真实子件/镜头/鸦群流、暂停后2.99/3墙秒stale及晚包拒绝、主机重复End不续命且1.99/2墙秒结束、不同游戏时钟原点、45游戏秒上限不被持续帧延长。旧清场/离房/输入锁释放、源码真实End和部分帧语义由既有套件继续检验。Unity、原生调度、资源播放和网络均是明确边界桩，不属于实机验收。

从原仓执行 `tools/build_review_candidate.ps1 -SourceDirectory <本工作树/src> -OutputDirectory <TEMP>/etgm-r2-lifetime-build-20261120-r1`：545源、0错误100警告，未保留候选DLL，构建scratch已清。各测试目录仅留日志/结果/路径清单；没有重试前轮已拒绝的API提交文件清理。独立反驳及主控集成另记录，不把实现者自核称独立通过。
