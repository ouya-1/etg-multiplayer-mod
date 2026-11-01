# #371 / #202 黑化钥匙子弹守卫与原生样本（2026-11-01）

## 本次范围与结论

从已同步 `c0a153d7cc35390f08ee42457fec47bcbf683e49` 继续，只修 Keybullet/Chance 消失表现中的黑化守卫，并补专属回归、默认关闭的只读量具及四行名单。已有形态通道、普通淡出、引用身份与两 miss 回收不重做；不改 `0xD4`、协议、AI、伤害、概率、种子或移除权威。

**接纳的是有限方法修复和修后中段离散元数据样本，不是 #202 整项验收。** 两窗完整新判据均 `blocked / exit 2`；Keybullet 尾段仍有退黑失配，普通影子、整条曲线及像素未验。#371 保持 open，#202 清单不勾。没有永久部署正式插件或发布 Release。

配套 [轻量身份与结果](issue371-keybullet-phantom-20261101.json) 保留准确源码、原退出码、失败、清理与未覆盖项。本记录不改写以前的 [形态检查点](issue371-forms-20261031.md)。

## 准确源码与实现

八路径产品/测试候选：

- source index tree：`69af3d268713f05637f3d29158128b165a01312b`。
- 原字节 staged binary patch SHA256：`0750c2f58bd19307404faa3098a71662a945e1f846ffc6532a9acd905d545f01`。
- 完整输入 manifest SHA256：`107cc4ba78c52fb208e173d7efa1bfc9e0d0005e4d04a1b5006417e156690319`。
- r2 独立十门回执：`813558ea74c153028803a5f0c2e613b485e6b021f21d4ea45ca0f6f7a5b3deaa`。
- 原补丁三方应用后，全 3,572 个 tracked 文件实际字节与已测候选相同；独立 checker 再核。应用回执：`0c3210e4a8b92d3190b208f571b928b63e412c4d32dda8554fbf5645c4a13fb7`。

含中文文档的最终提交树与上述被测 source tree 分开记，实际提交/PR/main 身份在 #371 同步评论回读；不得用本树代最终提交。

`ApplyKeybulletFade` 的黑化检查前移到普通 `renderer.material` getter 和退出恢复分支之前：

1. 任意输入 state/adapter 下，真实黑化 actor 不读取/恢复旧普通材质，不写普通 blend 或 `_VertexColor`，不推进普通 alpha 淡出。
2. 原生黑化分支仍会抬高度；消失态保持 `HeightOffGround=1`，离开时只恢复本分支捕获的高度。
3. 已普通淡出后转黑化，清计时、applied 和旧材料目标；只有当前 alpha 与本分支最后实际赋值差 ≤0.0001 才恢复记录值，避免覆盖不同的新 alpha。等值/容差内外部写者不可区分，不称写者身份认证。
4. 保原普通材质/alpha 恢复与 actor 引用绑定，所有记录连续两 miss 回收。

`KeybulletFadeTests.cs` 编译整份真实产品源。Unity `Color` 桩改为 struct，并通过 sprite 属性 setter 计数验证值复制/赋回边界；新增黑化 state0 退回、外部 alpha、新鲜黑化 getter 拒绝和回收用例。这不是 Unity 渲染副作用模拟。

## 量具与判据

- `ETGM_PROBE_KEYBULLET_VISUAL_TRACE=1` 才开 VIS；默认关闭。新 helper 只读 `sharedMaterial`、实际 actor/body/shadow/phantom/动画及按 actor 引用查出的产品 wire/fade 元数据。旧 form 采样链仍有 `.material`，不把 helper 的保证推广整条旧链。
- `phantom=1` 独立于 VIS 开关：只在 A 的原生 Spawn 返回后、首次 yield 前请求 `ForceBlackPhantom=true`。必须实际 actor GUID 与名单相同，健康/正常敌人、无 CompanionOwner、无 Prevent；不调用 champion setter、不在 B 写请求、不清 normal 自然黑化。
- Force 是请求，实际 VIS phantom 与产品 JAMMED 才证明达成。两 GUID 各 normal/request，共四具；normal 自然变黑不能当正常对照。
- wire=0 合法，未知为 -1；未读字段保 `-`，反射错误/cap 显式留证。B 控制器被冻结，消失相位只用 A 的原生 state3/playing1 合格连续段。
- 判据拒收缺 fade/非有限高度、相位外 alpha 假下降及跳过坏 B 再选好 B 的假绿；应用层 raw/gzip 读取有 cap+1，坏 gzip/UTF-8 显式 blocked。41 项合成回归不代原生通过，也不代 64 MiB 实际压力测试。
- shadow 单列诊断；完整曲线、渲染顺序、性能与像素不由该判据认证。

## 离线检查

每门一次、120000 ms，r2 完整输入前后不变：

| 门 | 真实结果 | 边界 |
| --- | --- | --- |
| 真实源 Keybullet 回归 | 77 checks / 0 failures，compile/run exit0 | 方法级离线 |
| 同 suite 修前源负控 | 77 checks / 30 failures，suite exit1；三指定守卫失败标记均出现 | 控制门通过不把原 suite 改绿 |
| 判据直接 unittest 入口 | 41 tests / OK / 0 skip | 合成判据控制 |
| 修前、修后完整产品编译 | 两次 csc exit0；385 源、18 引用、63 资源 | 修前只替换一个源，不改候选 |
| 实际 probe CompileOnly | COMPILE_OK，含 RealPlayEnemyRoster | 不启动游戏 |
| 旧 form-wire / form-visual | 84 / 31 checks，exit0 | 原回归 |
| staged 空白 / 仓库安全 | exit0 | 不证明完整产品正确 |

修前/修后准确 DLL 均 4,723,200 B：

- 修前：`0b97b75fbc5a455bbb4bb58c2e099beddd6f16c43d42af5df49227bf26b3a3e3`。
- 修后：`3eac3e4bb1e46b7421f62b07cf1c573d2aef883694147a67d9f0795d8e7463ba`。

原 r1 的 62/0、修前 62/20 和真实结果仍保留；r2 加入新的方法输入测试后重新冻结检查，未把 r1 结果冒充 r2。

## 两个新原生窗口

按 [长期授权](NATIVE_TEST_AUTHORIZATION.md)，使用现役 `test_floor_progression_native.ps1`，同名单、同量具、各仅一次且不并发：`-Floors 1 -Seconds 180 -TimeoutSeconds 600 -TeammateCapture off`。两准确 DLL 只读共享句柄保持到 owned wrapper 结束。名单的 `steps=2` 非致命伤和原生 Spawn 是受控场景；不是正常战斗、通关或异地四端。

| 窗口 | 时间（+08:00） | wrapper / 原判据 | 源绑定 |
| --- | --- | --- | --- |
| native-preimage-r1 | 06:35:29 → 06:37:46 | exit0 / blocked、exit2、30 errors、1146 failures | 修前 DLL；before/after verified |
| native-fixed-r1 | 07:11:53 → 07:14:11 | exit0 / blocked、exit2、30 errors、85 failures | 修后 DLL；before/after verified |

两窗实际均 `NATIVE_OBSERVED_REVIEW_REQUIRED`，A/B owned GAME disposed、leases released，结束时 EtG 进程为空。`freshHost=false/freshClient=true` 是保存输入策略，不是复用旧主机进程，也不证明双端新存档/隔离成立。

两端完整原日志以 gzip 保存，原字节/ordinal 未筛选：修前源回执 `4e494423af84b3be2fc813c9e4319e00c5749191b9741faaf8d5daa8a1ce99b0`，修后 `fed4739664cb637d3a0a4325eefaf63056646838c10b0e0da8aa3ac5fad5553e`。原判据完整 result 及退出回执仍在；重复 stdout 已退役，不修改原 result。

### 独立确认的有限样本

- **修前**：Chance wire61（A -117356 / B -117818）与 Keybullet wire63（A -127552 / B -126180）的 Force 实际成 phantom，有对应产品 JAMMED。A form3 保 Phantom shader/alpha100，B 真 phantom 副本记录普通 `LitBlendUber`、fadeApplied1、elapsed 推进及 alpha1。两个有限材质/alpha 失败观察已由独立 verifier 逐原行核，非像素证明。
- **修后中段**：Chance wire61（A -117530 / B -118044）同 tc731052796 及 B +110/+250 ms，Keybullet wire63（A -127668 / B -126712）同 tc731090453 及 B +109/+250 ms，所查 B 真 phantom 样本保持 Phantom shader、alpha100、fadeApplied0/elapsed0。对应 A 为 form3/playing1/phantom1。这是离散中段样本，不认证全生命周期。
- **修后反例保留**：Keybullet B 原行3803（tc731091765/frame9323）仍 phantom1，紧接3804（同 tc/frame9324）变 phantom0/`LitCutoutUber`，alpha100/fade0；A 原行3646同 tc仍 form3/phantom1。原 11 条尾部失配不归零、不称相位外；其中首条有完整相位配对，另10条未由 verifier 逐 pair 映射。具体退黑来源/顺序需要下一有限范围，不能说黑化整相位已通过。

两个独立观察范围分别审修前与修后原行；不是同一 verifier 完整对照，也没有独立像素/源码赋值因果实验。

### 为什么原判据仍 blocked

两窗各30 errors：28条 playing=`-`（启动/form0）及2条把不同 B 本地实例归到 wire=-1 未知键的告警。修前四组 A 原生 form3 均有合格段，missing0；这些 error 不证明产品不发包或缺消失相位。

当前判据在 `[hostTc,hostTc+500]` 取第一条即等值，不是允许启动500 ms宽限。修前已独立核到62–109 ms旧→新短差，bodyEnabled首差还在spawn/form0；**短差存在不等于满足产品验收时限**，也不能仅凭即时差认证持续产品失败。这个解释不洗掉跟进后的 Phantom/Blend/alpha 异常。

原失败分类分层保留：修前 Phantom/shader+fade（含alpha）1067、height43、bodyEnabled34、normal2；修后 bodyEnabled28、height44、Phantom11、normal2。数字是原报告条目，不是独立事件数或完成率。normal组最小alpha差/起点shader差也未改为PASS。

## 保存审计与过程偏差

两窗原审计均 **FORMAL_SAVE_CHANGED**，保三失败 `FORMAL_SAVE_MISSING`、`SAVE_FILE_SET_CHANGED`、`FORMAL_SAVE_METADATA_CHANGED`。added8/missing8/metadata3均在 Unity/Analytics；仅已报告差异中未见 Slot。`excludedReason` 文案没有实际排除这些路径，不写“存档完全未变”，更不证明写历史、ACL、ADS、注册表或 OS 隔离。

如实保留过程偏差：初始两个 editor 角色漏配/工具预算超支、判据作者 shell 偏差，r1 verifier 越文件预算，checker 曾误取源项为 DLL/文本 diff hash。主第一次占用对 OrderedDictionary 求和错误0已标 invalid、另新回执更正。占用审计 checker 自建驱动、覆盖自身 v1 blocked 汇总并删除临时原枚举脚本/输出；原全文不可回读，原 SHA `5e9e4342c589e0a2392945006a115777253f15f087aad39d93ab40096406b840` 只来自首次工具输出，不伪造恢复。修前分析 checker 的前6条外推全集误报已撤回，9/8工具偏差保留。后来的有限 passed 不抹掉上述偏差。

## 每轮即时清理

| 范围 | 前 → 后（逻辑字节） | 实际回收 |
| --- | --- | ---: |
| r1 六个无用途编译生成文件 | 10,019,850 → 9,823,258 | 196,592 |
| r2 六个编译生成文件 | 10,027,624 → 9,824,376 | 203,248 |
| r2准确应用后被替代的r1两DLL/旧probe/生成guard | 15,494,244 → 430,119 | 15,064,125 |
| 修前分析重复stdout与旧大摘要 | 9,888,488 → 0 | 9,888,488 |
| 修后分析重复stdout | 9,147,537 → 0 | 9,147,537 |
| 修前原生树（含必要备份） | 84,964,081 → 84,964,081 | **0 / BLOCKED** |
| 修后原生树 | 85,142,967 → 85,142,967 | **0 / BLOCKED** |

五实际退役范围累计 **34,499,990 B**，不是物理回收或整体工作区已清。stdout在删除前实际逐字节核为原result+CRLF；完整result、完整gzip及轻量摘要保留。独立静态仅确认限定路径/回执字节关系，smallsummary正文及NTFS并发/单链接删除安全未由 verifier完整认证，不能说清理安全测试通过。

现役 `tools/prune_build_runtime.ps1:38-46,74-80,136-159` 不准入 `issue371-…/native-…/native/A|B`，独立静态确认；不改名、搬移、改守卫或另写删除脚本重试这些原生树。两个原生树合170,107,048 B残留明确 BLOCKED；保存/配置/备份也不因体量删除。

当前r2源码、双DLL、控制源、必要回退、原结果/退出/审计、完整原行gzip继续作为剩余问题输入。系统Temp与含tracked local的源worktree目录保护边界不绕。旧exe/rsp/DLL及重复stdout的原样回放已退役，需重建；删除后未运行依赖缺失文件的检查，不补记通过。

## 后续与同步

本轮范围评论10672、离线10673和两窗/清理进度 [10675](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371#issuecomment-10675) 已逐字回读。最终源码/文档按明确13路径检查后走正常 refs #371 提交/PR，同步身份与新的清理总账以最终评论为准。

最终三门第一次启动 **BLOCKED**：checker自行预建固定 `final-check-r1` 存身份副本，fresh-output守卫在三门子进程前拒绝；请求3门、报告执行0门、exit1，无原执行回执。这个失误不是候选的通过或失败。原目录/失败不删除、移位或原样重试；新增这条真实失败说明后，另声明r2输入/新输出并检查，已测八产品/测试文件不改。

后续只追当前剩余：Keybullet尾退黑时序、严格判据启动/未知身份的分层、普通shadow和完整曲线/像素。#213及其它总票缺项独立排期，#369 Spectre两槽FAIL与Boss缺项继续优先；#21/#389暂缓。已完成PR401/402、PR399/400与旧原生窗口不重做；目录清理BLOCKED不变成产品前置，也不恢复隔离研究。
