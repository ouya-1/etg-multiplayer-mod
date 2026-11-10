# 并行径向减速：各来源取最慢值

更新：2026-11-06。refs #510 / #6 / #8 / #45 / #14。基线 `2150b17d`，分支 `fix/510-radial-slow-composition`，实际产品 `150963bc` 已安全检查、正常topic推送并交 [PR511](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/511)（open/未合并、base=main）；本轮不实机、不部署、不推main，协议151/0.151.0不变。

## 大白话

你和队友各敲一次老化铃，敌人应在仍生效的冻结下停住。旧代码让两次效果直接改同一个速度字段：先敲的铃进入恢复或结束，可能把后敲的铃还没结束的冻结冲掉，直到队友的协程下一次又把它写回。

选择 **A 主机按每敌活跃来源取最慢值**，不相乘、不拒第二次合法使用、不做全局item锁。每次效果保自己的原曲线和期限；结束只撤自己，最后一个结束才恢复1。原版双人也能各持一件并发，不能把原本也有的调度问题假称网络才首次出现。

## 时间/局部减速族矩阵（8项）

| 机制 | 原版事实与假设 | 本轮处置 |
| --- | --- | --- |
| 老化铃RadialSlowItem | `decompiled/RadialSlowItem.cs:98`，每cast直接写同敌LocalTimeScale | 本票A，真实id237程序被wrapper组合，不改物品原值 |
| Bullet Time/协同RadialSlowInterface | `decompiled/RadialSlowInterface.cs:136`，各阶段/径向内外写同字段 | 同一native factory postfix，仅确实在host执行的源纳入；原生产生/远端接线缺同步仍#6，不冒称补齐 |
| 瞬时弹附加slow | `decompiled/InstantlyDamageAllProjectile.cs:153`，原目标调用后独立协程 | 仅组合真实ProcessSlow；#45先前实物doesRadialSlow=false、正常原生结果不重写，枪/攻击同步不接管 |
| 世界手表倍率 | `decompiled/BraveTime.cs:41` / `:83`，进程全局倍率栈 | #418/PR429已有真实候选，不混AIActor局部scale |
| Adrenaline共享世界钟 | `decompiled/DodgeRollGameSpeedChallengeModifier.cs:24` | #458/PR462已真实实现，依#457；不重开无代码PR或借本票验收 |
| 个人Pause/轮盘/揭示 | #419/PR427、#420/PR428、#459/PR463 | 均有实际源码，个人UI不借共享钟；本轮不重复实现 |
| 其它局部scale写者 | `DragunRageChallengeModifier.cs:48` / `CompanionController.cs:322` | 范围外保原行为；本票不是全buff合成，不从wrapper采值推出它们已适配 |
| trap/shop/major-breakable减速 | `decompiled/RadialSlowItem.cs:136` / `:211` / `:239` | 本票只AIActor；不同组件/商店偷窃等同步沿#6/#10，不复制通用engine |

镜头族此次只读补查5项：NPC conversation、拾取文本、map、PastCameraUtility、Boss镜头已有本地归属或既有覆盖票；普通/手动Boss killcam纯缺同步沿#84/#92/#93，不造新C票。#500/PR503独立射击镜头2/3及真实38项红绿保留，不重复验收。矩阵是覆盖索引，不是完成率。

## 八项判定

1. **原版行为**：wiki [Aged Bell](https://enterthegungeon.wiki.gg/wiki/Aged_Bell?action=raw) 本轮Reader200，写冻结5秒；实际UnityPy资源是4.5秒hold＋2秒out，源码按字段执行。wiki只作覆盖索引，不改数值来对齐描述。
2. **单人假设**：`AIActor.cs:269`只有裸 `LocalTimeScale`，每个slow认为自己到期可以写1；没有表示同敌仍有哪些来源。原本地双人各持不同实例也可并发。
3. **多人破坏点**：现役 `HandleActiveItemUse:1683`按slot/incarnation/ordinal保证每次激活一次，但`:419`rate key含slot；`:2385`每次分别StartCoroutine原HostRadialControl。两次都真正执行，仍会互相恢复，不是“缺一个包”。主机原生也直接写，不能只修remote互相叠加而漏主机。
4. **候选代价**：A每敌min活跃来源、不动wire，保原曲线/UI/存档，旧host仍last-write需更新；A-最新覆盖更少状态但旧强效果被弱效果取消；D拒第二次更少代码，却令合法已消耗动作无效并需额外UI。只比较三种，不造全局item锁。
5. **推荐**：A不让任一结束解除另一仍有效来源，又不相乘0倍率或改各cast长度；是明确新多人组合规则，不靠随机协程顺序解释结果。
6. **影响面**：新增 `src/EtgMultiplayerRadialSlowComposition.cs:14`，actor-owned `Dictionary<IEnumerator,float>`；真实routine本身作来源键，无wire/ordinal/全局字典。`src/EtgMultiplayerActiveEffects.cs:741`三native factory postfix、`:2389`remote启动包装；原HostRadialControl完整函数不变。现役资格/事件边界不重复验证，无新helper框架/try-catch/未来guard/原数值改动。
7. **静态判据**：native和remote共用wrapper，每MoveNext true紧接取该源原实际写值、foreach min、yield原Current；false移除自身而不采样终点1。单来源不Clamp≤1，非空min初值float.MaxValue，空集1；每个原true yield前都已赋值，同步返回到读值无其它MonoBehaviour插入。actor消失只退出，state随actor销毁；未找到活敌StopAllCoroutines实际停源，不为潜在风险加架构。
8. **待实机**：两个真实玩家分别持铃、错开2秒对同敌使用，检查A恢复/结束时B仍生效，不因A写值变快，最后按B真实曲线归还；混合真实radial来源另观测。正常伤害、原倍率、原世界钟不改，禁止强写scale/强杀/传送造通过。本会话不执行R1。

## 实物与原例程事实

`brave_resources_001` / `TStopper` / **Aged Bell id237**：Radius50、EffectTime0、In0、Hold4.5、Out2、Max0、AllowStealing1。MonoBehaviour pathID `-4001126038692628863`。UnityPy1.25.4只读；probe自清，最小结果 `%TEMP%/etgm-radial-slow-assets-2b470d19784242128a5e242f5cb47048/result.json`，不提交资源/probe。

两件真实不同实例A t0/B t2：A从t4.5进入out，t4.6建议.05，B仍hold0；A后写会把冻结冲成.05。A t6.5结束，B恰进入out、直到t8.5结束，**不是B在t6.5之后仍hold**。具体运行按各自原elapsed/delta推进，数字只示意、不冒真实same-tick测量。

原 `PlayerItem.Use:303` 对同一instance Active时走DoActiveEffect，不再DoEffect，之前独立反驳的“同instance再按重启slow”已撤回。另一“零时段true未赋值/返回之间被其它源插入”也撤回：零时段直接false，径向出圈写1是真实贡献，wrapper false不采样。撤回错误不增加防护。

只读纯内存Cecil另核真实Assembly-CSharp：三个factory都返回IEnumerator，AIActor参数名均target；实例iterator分别 `RadialSlowItem/<ProcessSlow>c__Iterator2`、`RadialSlowInterface/<ProcessSlow>c__Iterator3`、`InstantlyDamageAllProjectile/<ProcessSlow>c__Iterator1`，MoveNext各有4个LocalTimeScale写点。只读取IL/元数据、没有执行原生方法或生成额外文件；不当Harmony运行证据。

同一次只读IL核调用方：RadialSlowItem.AffectEnemy、RadialSlowInterface.DoRadialSlow、InstantlyDamageAllProjectile.ApplySlowToEnemy中factory调用的下一条IL就是 `MonoBehaviour.StartCoroutine(IEnumerator)`，没有保存到未来帧的插入。源注册回调同样立即启动，不为未证“启动前跨帧销毁”加防护。

## 实现与验证

产品两路径44加2删、净42行已提交/推送并核PR511 head一致，无协议改动；S1独立静审接受绑定native/remote路径，潜在未证Destroy interleave不新增guard，三factory只读IL与真实target名字已核。原11个profile安装计数不改，新3个composition factory不计成新profile，也不由编译推成实际Harmony安装通过。

独立执行先PR417工具 `c9be5d38` PlanOnly后full，两入口exit0，390源/63PNG/18引用；full ran=true/exit0/terminal=EXITED/drained=true、0错误/73既有警告，无RetainCandidate，scratch/DLL自清，两个目录仅result.json，主代理已回读。Plan结果 `%TEMP%/etgm510-plan-5f843ba4257343ec9f6aad334ea5b339/result.json`；full `%TEMP%/etgm510-build-a6acec1c18544c92aacc44cd87b9d78b/result.json`。SourceDirectory是本候选src；Plan只检查输入/规则，不冒称编译。

### 定向普通CLR红绿

`tests/test_radial_slow_composition.ps1:1` 的SourceDirectory为本候选仓库根；旧版传SourceRevision `2150b17d8a04f77f6756218d80dbee74eb234639`，当前不传。每次freshTEMP只编一份夹具，注入对应源码的完整HostRadialControl；当前另编完整composition产品文件，旧版adapter直接返回原routine，不因缺新符号编译失败伪造红。

`tests/RadialSlowCompositionTests.cs:1` 使用普通CLR替身，不加载游戏程序集、Harmony或Unity/Wwise体。共同35项覆盖两铃错开2秒的双调度顺序、先恢复/结束、多来源强弱顺序与各自撤回、单源与原方法逐次同值/同yield/同终点、合法0和>1、零时段直接false及有活来源时不得解除、模拟径向离圈建议1/原Current；当前另9项检查真实postfix的host gate、延迟MoveNext与销毁替身退出。模拟建议值不是实际径向资格、Harmony装配或Unity调度证据。

夹具写死Delta=.125f，二进制精确；B第16步启动，正好错开2秒。第36步A已out建议.0625、B仍hold0；第52步A返回false/B已out建议.0625，**不是B仍hold**；第68步B结束。单铃52次yield，.25/.25/.25/.5的in/hold/out6次yield，>1单源2次yield；用实际原方法作逐次对照，不把浮点累计误差或伪造到期帧当产品缺陷，不改原产品程序。

| 执行 | 普通CLR真实结果 | 最小证据 |
| --- | --- | --- |
| 旧完整HostRadialControl | compile0/test1；共同35项8失败，属于行为红而非编译失败；fake IsClient一个CS0649警告 | `%TEMP%/etgm510-e7de430b02cb4f2fa2f61f1d1d42475f/result.json` |
| 当前完整HostRadialControl＋composition | compile0/test0；共同35项0失败，另9项全部过，总44/0；compile日志为空 | `%TEMP%/etgm510-1f0f4585a74d4f9482b9c47f905f1826/result.json` |

旧8失败：双铃A恢复冲Bhold、A终点冲Bout、强后弱调度、三源min、首源撤回、零时段冲现源、离圈1冲现源、离圈终点冲现源。其余旧27项已过，不能宣称旧所有行为都坏。两个result/compile.log/test.log主代理已回读，两个生成源/EXE均REMOVED、owned consumers0，无execution/cleanup error；独立执行与静审分开，独立源及结果复核接受有限S2，票面**2/3（本轮+2）**，R1仍未验。全产品编译之后未改产品，无理由重复构建。current结果sourceRevision=null只表示工作树模式；实际对应已冻结产品 `150963bc`，通过Git提交/PR绑定，不添加身份回执工程。

新增产品状态只有每活跃来源一条，不人为给人数/来源配额，不新增异常吞掉或备用写法。

## 清理和未覆盖

新候选/测试树checkout前排除local/assets/build/decompiled；当前候选用于开放PR审查，测试树只有本轮两tests写入，未编译/运行。最终夹具在候选集成并独立执行；测试树初稿静态提取/计时错误已替换，没有跑半成品、没有将构建失败记为旧红。fresh TEMP运行前声明，结束已清本轮生成源/EXE/scratch/DLL，保轻量结果。资产probe已自清，旧#500/#493等策略拒绝不重试、不换方式；当前不会清他人RealPlay修改/游戏进程或正式插件/存档。

源码/测试/专题已明确路径提交、安全检查并推到PR511，测试/文档提交 `3566cf08`；HEAD＝远端topic＝PR head当次回读一致，主树HEAD＝origin/main仍 `2150b17d`。重复 `G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-510-tests` 在worker终态后核绝对目标、全部祖先/重解析、所有权、消费者0、仅两个本轮untracked测试与候选已提交替代输入，`git worktree remove --force` 成功，目标不存在。

`%TEMP%/etgm-radial-api-c8806a09fd2142ab9bdc7baa0a7d0b6a` 预检所有权/重解析成立，但发现1个活跃消费者，**BLOCKED_CLEANUP**；删除未执行、不重试或换方式，API输入保留作本轮写票依据。未涉及游戏/Steam进程结束，未扩大旧拒绝范围。两个测试结果仍只保轻量result/log，不因清理阻断降低或改写功能结论。

仅组合host上已经存在的radial源，不证明缺同步的TableFlip/RadialSlowInterface或附加slow均已在四端可达，不处理外部字段写者或全局Clock，不改原#45失败/通过。**未用WINDOW**，N/T与采样间隔不适用。
