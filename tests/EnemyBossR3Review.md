# Boss 动画第三轮审计（2026-11-20）

关联 [#1310](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1310)。基线 `eb77029b`，分支 `fix/anim-review3-boss-20261120`，工作树 `%TEMP%/etgm-anim-review3-20261120/boss`。启动核验 PowerShell 7.6.5、`-NoProfile`、pwd/Git root/branch/HEAD、初始干净；主仓已有改动不碰。只读主仓 `.codegraph/codegraph.db`（SQLite mode=ro）定位，再核当前源码、主仓 decompiled 及原版资源。fetch 后 origin/main 仍为基线。

先读两轮 `enemy-animation-review[-r2]-20261120.md` 与 `BossAnimationR2Review.md`；回读 #1290/#1291/#1302/#1307/#1308、#84 和新票 #1310。开放票及里程碑已取，API只读。Issue进度、独立核验、整合和PR由主控维护；本支线不编辑当前摘要，不推送，不创建PR。

## 确证修复：旧待绑定状态覆盖已应用的新状态

原生 Meduzi 的 `MeduziUnderwaterBehavior.BeginState(Gone)` 打开 crawl、隐藏身体及枪手；`EndState(Reappear)` 恢复枪手/阴影并退出潜水。资源中三套潜水行为的 `disappearAnim=dive`、`reappearAnim=surface`，属于正常战斗触发。

现有 0xCA 视觉状态可先于 0x0F 实体出生到达，`HandleMeduziVisual` 将其留在 `meduziPendingVisuals`。同次网络轮询随后处理 `HandleEnemySpawn`，再收到较新的 0xCA 时，`TryApplyMeduziVisual` 已能直接落地，却没有清理同 id 的旧 pending。之后 `TickBossSync → TickMeduziVisuals` 对旧记录直接调用 `TryApplyMeduziVisual`，不再经过序号入口，因而把枪手、crawl 激活、描边、阴影恢复成旧状态。已消费的新序号还会让同序重发无法纠正这一回退。

产品仅在 `HandleMeduziVisual` 的成功应用分支增加 `meduziPendingVisuals.Remove(id)`。尚未绑定的合法新包仍按原逻辑替换 pending；非法、旧序、同序包不消费已有 pending。没有新增缓存、helper、超时、协议或防御条件；没有主控 Mod 接线需求。

## 实际回归

`test_meduzi_visual_pending.ps1` 从指定候选/基线用 Roslyn 抽取真实 `HandleMeduziVisual`、`TryApplyMeduziVisual`、`TickMeduziVisuals`、两个 `ApplyMeduziVisual`、材质/枪手应用、清场方法和关联字段，编译完整实际 `MeduziPresentationWire`，序号比较取真实 `BossChildrenWire.IsNewer`。不复制待测收包/应用/排队算法。

同一 **117项**：基线 **31失败**，补丁 **0失败**。覆盖旧pending→绑定→新状态→Tick的入水/出水双向、uint序号回绕、旧序/同序拒绝、未绑定时新记录替换旧记录、不同实体互不清除、9类非法0xCA不消费pending，以及原5秒等待和清场后低序号。红例是真实产品逻辑的行为失败，编译成功。输入状态与Unity GameObject/Renderer/AIShooter、actor绑定和其它通道用边界替身；不证明Unity绘制、Steam投递或原生帧时序。

```powershell
pwsh -NoProfile -File tests/test_meduzi_visual_pending.ps1 -OutputDirectory <全新绝对输出目录> -BaselineRevision eb77029b
pwsh -NoProfile -File tests/test_meduzi_visual_pending.ps1 -OutputDirectory <另一全新绝对输出目录>
pwsh -NoProfile -File '<主仓>/tools/build_review_candidate.ps1' -SourceDirectory '<本工作树>/src' -OutputDirectory '<本工作树>/build/product-build'
```

输出 `build/meduzi-pending-red`、`build/meduzi-pending-green` 保留 compile/result 日志及结果JSON；完整产品 `build/product-build/result.json`：**545源、0错误、100警告**。构建入口已清自己的编译临时目录。不把本支线自测当独立核验。

## 审计覆盖与排除

| 范围 | 本轮核查 | 结论/边界 |
| --- | --- | --- |
| Bosses 入场/持续身体 | 发收旗标、BossTick、影子/身体/描边、专用入场、镜头借还与根采样入口；对照 Generic/BulletKing/Meduzi 原生入口 | #1302 invariant借还已修，不重复。Old King本地播放与根采样争写候选未取得足够资源/运行证据，不立票、不改。 |
| BossChildren及wire | 源对象解析、完整组装、实际spriteId/姿态应用、复制体显隐/材质与Meduzi crawl落点 | 不启动子动画器；未发现新的具名正常播放缺陷。死亡保留/终态不属本支线。 |
| BossActorVisuals及wire | 双子狂暴持续光环与None/Hold/Out脸谱、主机采样/迟建/本地推进与回池 | #1291已含阶段/时间和墓碑修复，未重复。Build的少量GetBytes分配不单独立性能票。 |
| BossAssembly | 集结、原生入场选择、双子初始化、房间归属与提交后启动；原生DraGun房间初始化 | 未发现足以修复的新动画问题；不改变交通、镜头或门的既有验收。 |
| Meduzi Animation/BodyAnimation/Visuals/Crawl | 可靠动作与连续姿态水位、入场交还、实际ClipFps、延迟建体、显隐/枪手/材质；实际原生潜水状态 | 修 #1310。#1290/#1302已合入逻辑不重做。透明shader缓存别名虽然可疑，但三套实际资源requiresTransparency全false，排除正常触发，不做产品补丁。 |
| Meduzi ProjectileVisuals/Muzzle/Audio邻接 | 电弧/UV的pending消费与既有资源来源、OtherVFX与银行区分、入场静音归属 | 电弧/UV先更新同id pending再应用，成功移除，无#1310同型旧记录残留。音频细审由音频支线负责；不修改。 |
| DragunIntro Capture/Sampler/Resources/Transport/Visual/Wire | 宿主采样、资源身份、拼帧/水位、绑定、粒子age、复制体与屏幕写者 | 未形成具名正常新反例；不把每次Apply分配的候选等同实际卡顿，不扩写缓存。死亡/濒死屏幕终态交另一支线。 |
| GullIntro | 具名相位、隐藏voice、延迟land和unscaled手工推进 | 未以相位跳跃推测音频失败；同类深入核查交音频支线。 |
| EnemyBeamHold | 权威四侧束采样/活动态延续、旧UTC窗口和终点驱动，回读#1307全部评论 | 保#1307权威fresh true延寿及false回原窗口，不重新引入本地scaled预测。几何/逐束身份/终点≤2帧没有本轮新实证。 |

表中无新反例只表示本轮源码审计未确证缺陷，不表示该模块全量验收通过。未修改 BossDeath/Outro/NativeCorpse、Mod、当前摘要或 .codegraph。

## 转交主控的具名资源事实

应主控请求，使用既有 `%TEMP%/unitypy_site13` 的 UnityPy 1.25.4 只读 `EtG_Data/StreamingAssets/Assets/enemies_base_001`，扫描38个实际 `BodyPartController`。仅以下两项 `independentFlashOnDamage=1`：

| prefab/部件路径 | myPixelCollider | specifyActor |
| --- | --- | --- |
| MetalGearRat/TailGun | 5 | MetalGearRat根 |
| MetalGearRat/TailGun/Radome | 6 | MetalGearRat根 |

其余36个均为0。原生 `BodyPartController.Awake` 以真实字段调用 `RegisterBodySprite(..., true, myPixelCollider)`，所以命中机械鼠尾炮/雷达碰撞体是具名来源；主控负责状态通道修复，本支线只提供资源事实。资源只读，没有游戏执行；没有将反编译或资源数据文件加入Git。

## 清理与交付边界

完整编译入口已清自己的编译临时目录；两个切片目录的清理命令被自动审批以 `blocked by policy` 拒绝，命令未执行。因此 `build/meduzi-pending-red`、`build/meduzi-pending-green` 的生成C#、EXE以及日志/结果仍保留，清理记 BLOCKED，不改用其它删除路径。没有操作local、正式插件、存档配置、资源或他人产物；生成物不入Git。

未执行游戏、未部署发行；未用WINDOW，N/T不适用。#1310前两项具备本支线源码/离线证据，独立核验及PR条件待主控完成，不自勾第三项，不改既有实机失败或验收。
