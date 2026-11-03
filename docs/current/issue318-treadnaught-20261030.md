# #318 Treadnaught 排气与舱盖通道

## 当前接续与边界（2026-11-02）

当前基线为已同步 `9396d59b`；0xD5实现已合入 `7814f34d`，最新下载仍为v0.151.0。#318保持 **0/6（本轮+0）**，排气与舱盖仍是一个组合项。原资源早退的严格条件结论保留，不把任意active source、总missing或旧分层写成当前确认根因。

本轮只读实际保留的v9输入与现役生命周期，不改产品、不新跑Boss、不复算已结束窗口：

- v9实际位于游戏父目录的`mm_tread318_after/build/goal-20261030/issue318-treadnaught/after-resource-v9/native`。A/B visual/owner TSV、最小diagnostics及八张代表PNG仍在，不采用“截图可能全部退役”的推测。owner表只有role/utc/enemy/canCreate/stateVisible/stateFloor/actorActive/isGone/isDead，**没有rx/apply/seq**；不能从它制造逐序列Accept对应，两端local time/frame也不直接配对。
- 独立反驳核验实际9调用/六文件：A在Start缓存粒子，B仅私字段null时用含inactive枚举；Count不等会Hide，但Draw每次重建map，不是首次拒绝后永久锁存。实际A/B私字段与集合差异缺证，当前产品归因**unverifiable**，不改fallback。Intro关闭emission/renderer但不SetActive，隐藏不能证明A漏了inactive节点。
- 缩Hide至`view.particles`的安全主张**refuted**：初次map拒绝可发生在列表采纳之前，列表仍空；现有Hide-all会停未采纳的原生child PS，不能删掉该防护。Fresh按B本地Accept.At计时，A/B时钟原点差不直接影响它；“只因A停发”已反驳，接收/序列拒绝及未交付新包也能不更新At。门关闭可直接Clear，stale计数还包含`!alive`，不能把stale3当三次Fresh超时。
- 独立实读v9 B最小diagnostics：missing1–5均`receive-owner-or-wire`，233处及后续重复记录rx465/apply435/missing5/stale3，没有`client-particle-count`触发证据。早窗tx1023/missing52不串入v9。原台账204失配、可见390/390与原failed/BLOCKED均保留；这些不是本轮重算或运行通过。

原mapping扫描读六源超过其四源范围，本轮限定反驳不补称扫描流程合规。两项改法没有当前触发证据或存在静态防护反例，均未采用，不新增guard/fallback/协议。下一步若继续集合主张，只取实际同具字段null状态、PS路径/active及Count拒绝对应，不能靠扩大静态阅读代实机；其它Boss/小怪真实缺口继续推进。

本轮只有API读取和轻量记录，没有生成运行副本/缓存，不清理旧v9或任何保护拒绝范围。起始WIP原文仍通过不可变Git提交 `9bcf77ad` 查阅；下方已结束窗口不改写。未永久部署或发行。

新0xD5只传主机实际排气flags与飞舱盖/pop精灵姿态、帧、缩放和资源身份；客机为脱离AI/动画事件的纯视图。0xAD语义未改。任何接收计数、编译通过或旧#88 wrapper的presentationPassed不能替代真实呈现。

## 已结束原生窗口

| 轴 | 修前 | 首次修后 |
|---|---|---|
| 排气 | 客机只有emission=1，未观察停发射；failed | 620稳定配对/210失配、212可见粒子样本；failed |
| 飞舱盖 | A9/B0可见；failed | A9/B4，layer22/frame29，客机4位置/4缩放；仅采样轴passed |
| pop | A24/B0可见；failed | A22/B0，主机frame596–602；failed |

两轮native入口exit0，独立分析均exit1；source/input/index前后无漂移，游戏进程已结束。900秒是预算，实际每窗约130秒。只为100ms量具，不证明像素、随机粒子轨迹或性能。修后210失配按主机renderer分层为190持续关闭、16跨边沿、4持续可见；原失败判据未改低。

## 独立核验与新诊断

首帧空材质/空shader未enroll的停发射路径已修，212检查/0失败、10完整mutation均被杀死、12接线负控通过；独立静态确认仅覆盖该修正。另有已确认条件性反例：捕获可见源解析失败时整帧return，排气也不发送；客机距最后成功Accept超过.35s即Hide。不能把missing49乘.05推时长，也不能据此归因全部210失配或确认layer/collider根因。

新诊断只读资源、当前owner可见/就绪/死亡字段及捕获sprite引用，保留原验收。最新独立编译三条exit0：夹具49项自证实际PASS；runner139源、0 errors/154 warnings；原analyzer7/7。只读/接线已静态确认；缓存新增前拒绝>=256、捕获仅限当前bindId的两处修订另经独立静态确认，不外推为专门执行或原生通过。新的资源诊断窗已结束：native exit0/原analysis exit1，排气854/636样本、620稳定配对/212失配，飞舱盖A10/B4采样passed，pop A20/B0仍failed。资源A15/B3行，owner A427/B335行；实际错误文件两端均未生成，原audit未记录错误。本窗主机最后tx1023/missing52、客机rx457/apply423/stale4/flyer8/pop0；前12条host-sprite-resource已保留，但不将52全归同一理由。

真正captured的pop源layer22，A/B作者prefab层0，材料key同为963843722、colliderNone。独立核验确认layer比较在其他资源检查前必拒绝这组输入，不声称唯一根因或所有排气问题。本轮产品修正只允许Pop已观察的原生layer22，同时保留作者层与不相关层拒绝；正负控及复原旧拒绝的mutation已补。新冻结tree2badc6913dcec3de5b848f5d37411190462a07a7/patcha718fb64508869c6de4646c0c3164df6e8a03fecbcac7172b42540825c242d5d已实际通过完整八门：baseline214/0、11个mutation全部compile0/完整214项execute1且命中预期FAIL、12接线负控；独立静态确认仅该单条件及执行证据。实际新DLL `7ecb638d7bcd018c6423c4e090898ff78496f2e75d451339e4aaf1dffd18a7f9`，原生专用身份另绑定该DLL；新层修正窗（after-resource-v5）已结束：native 138.07秒/exit0，原analysis exit1；排气864/635样本、619稳定配对/214失配，飞舱盖A10/B4、4位置/4缩放采样passed，pop A12/B0仍failed。资源A14/B3、owner A432/B340，两端audit错误文件均未生成。主机最终tx1023/missing43、客机rx458/apply428/missing5/stale4/flyer8/pop0；host-sprite-resource仍出现，不据通用理由推定下一个具体guard。源/index/input与新DLL一致。该修正后失败轴集合未缩小，记本产品修复循环一次无进展，不重跑同候选。结束的编译副本5892752→63046 B，回收5829706；suite自清理另回收2005452 B，保留轻量JSON/主执行rawlogs、必要源码和新DLL。

## 清理与证据退役

修前521569802→9873592 B，回收511696210；首次修后516295949→9868855 B，回收506427094。清理脚本首次算术错误BLOCKED、0删除，两份失败回执保留；修正使用新v2回执。新原生资源诊断518123032→9972198 B，回收508150834，保留新resources/owner TSV及身份。层修正v5本轮527223921→9834285 B，回收517389636（1328文件）；加载复制件SHA已核对为7ecb…，仅为复制件身份而非逐进程模块认证。保留实际三份量具、状态/错误存在性记录、计数器带原行号及来源SHA、必要基线与回退。资源诊断编译四轮依次回收159182、5776193、5826811、5826861 B；各自JSON、源/输入身份和主执行raw stdout/stderr保留。

完整游戏日志、重复截图/其他轴逐帧序列、加载/编译复制件已退役；实际#318双端TSV、最小带原行号诊断、轻量JSON、代表截图、当前基线DLL、实际源码和必要依赖保留。存档/配置、正式插件、游戏资源、.codegraph、local未动。旧完整回放不保证复原，不改写历史manifest，也不把删除输入后的未执行检查记为通过。

本地轻量证据位于 `build/goal-20261030/issue318-treadnaught`：native-before-checker、native-after-checker、audit-checker至audit-checker4、after-resource4-identity、对应cleanup回执。它们是本地开发证据，不提交原始游戏日志/程序集/生成二进制。

## 继续

读取新窗A/B resources/owner TSV及audit-errors，核对主机真正captured的pop资源和隐藏/可见排气时段；必要时修产品并重新冻结、编译、独立核验、实机。之后更新本记录/台账、review明确路径并经PR同步，不能在本WIP直接关闭#318。

## 默认剪辑与隐藏排气补证

已定位并补齐两条限定证据：

1. 正式作者资源只读检查（不开Unity/游戏）实际两次exit0、约2.71/2.56秒；五个资产输入及候选/source/index前后SHA一致。TankTreaderController.hatchPopVfx严格外层1、内层1、slot(0,0) PPtr指向VFX_BossStatue_Die。唯一sprite的默认clip95（Boss_Statue_Die_VFX）只有7帧597/599/602/601/600/598/596，挂在195clips/1350帧的共享库。独立代码核验确认该真实作者库与全库512限制不兼容；早一份扁平化数据缺1×1前置，曾为unverifiable，本次实际结构补证后才确认。不能据此断言v5唯一根因或认证进程库未被改写。

2. 独立代码核验确认主机Sample在IsGone=true而health未死亡时，会把Map取得的真实排气flags全清0。v5原样复算619稳定配对/214失配，其中188行host IsGone=true/render0且B CanCreate=false，另4行双方正常/render1。不同限制分开记录，不将静态反例升格为全部214行运行因果，不改原分析器、不手写IsLoading或放松全局创建门槛。

候选限定修正已准备并冻结：仅使用作者默认clip的集合目录（不播放native动画，仍保留512帧/8集合/资源冲突及layer guards）；存活但IsGone的主机PS保留实际flags，死者仍抑制。增加共享1350/默认7的正控、歧义/未知默认clip/513帧负控与恢复错误的mutation。新tree bfd2ed917c2e9144bdd69c1a0c003a128934959f / patch7fc0c6e854ede6049e5d11eec734e3b3544bcfb52e1a453cfc99fa13139d6fae，全部14交付路径staged；完整八门检查中，尚不声称修后通过，未合入/永久部署。

核验模型边界单列：代理实际环境声明claude-opus-5[1m]，不能认证指定Opus5.5。代码verdict与身份限制分开，指定模型流程记UNVERIFIABLE，不伪报模型或写成指定流程全通过。

两轮离线读取结束：临时Pillow11.3.0目标目录及其生成缓存已退役，15703664→0 B，回收15703664；保留只读脚本、命令/输入/结果SHA、原数据与补证JSON、必要源码和DLL基线。第一次清理辅助脚本因转义把路径写成TAB而BLOCKED/0删除；失败收据未改，实际结构补证阶段继续使用该必要输入，结束后按修正的实际绝对路径重新核验owner/reparse/消费者再退役。全局Python依赖、local、正式插件、游戏资源、存档/配置未动；下次离线读取需按回执固定配方重建临时Pillow目标。

### 两轮离线修正的失败记录

- **v6**（tree bfd2ed91…/patch 7fc0c6e8…）：八条外层检查 7 条 exit0，presentation-offline exit1。真实 baseline 220 checks / 3 failures，均为新增动画资源负控。原因是夹具在 prefab 上新建了第二个 `tk2dSpriteAnimator`，而产品 `GetComponent` 读第一个；不是产品解析失败。14 个 mutation 与 12 个接线负控因此未执行，不记通过。结束输出 5,879,267→51,935 B，回收 5,827,332。
- **v7**（tree 5b73b1ff…/patch a07d3539…）：baseline 实际 220/0 通过；但 `declared-clip` mutation 用 `clips[1]` 在单剪辑库越界抛 `IndexOutOfRangeException`，脚本在首个 UNEXPECTED 止损，后续 6 个 mutation 与全部接线负控未执行。已完整执行并 killed 的 8 个 mutation 中，`native-pop-layer` 同时触发声明剪辑正控，说明该正控在 baseline 已被覆盖。结束输出 5,886,024→57,443 B，回收 5,828,581。mutation 改为取最后一剪辑后重新冻结为 catalog3。

### after-resource-v9（默认剪辑 + 隐藏期采样修正后实机）

默认剪辑与隐藏期采样修正后的实机窗（after-resource-v9）已结束：native 142.60 秒/exit0，原 analysis exit1，三轴 exhaust failed / flyer passed / pop passed，allThreeObserved=false，productAcceptance=false。判据未改。

| 轴 | 本轮实际 |
|---|---|
| 排气 | 主机 858 / 客机 624 样本；598 稳定配对、204 失配；双方都见到 0 和 1 |
| 飞舱盖 | 主机 9 / 客机 10 可见；共享 layer22/frame29；客机 10 个位置、10 个缩放 |
| pop | 主机 24 / 客机 6 **真实可见**；共享 [22,596][22,597][22,598][22,599][22,601] |

pop 首次真正出现在客机：B 末段有 5 条 pure pop 行 `EtgmTreadnaught_37_2_0`，layer22、VFX Collection 002、frames 597/599/601/598/596；B 计数器 rx465/apply435/flyer18/pop10。飞舱盖此前已 passed，本轮复现。

排气 204 个失配的分层（主会话用本窗 A/B TSV 原样复算，未改原分析器）：

- 204 全部是 host=1/client=0，来源只有 exhaust1 与 exhaust2 的 `VFX_TankFart(Clone)`，各 102。
- 失配时间跨度为客机首批样本起 0–11.13 秒，2 秒分桶 34/38/38/36/38/20。
- 该区段 A（主机）IsGone=true、renderer=0；B（客机）`CanCreateEnemyDummies()` 为 false，视图被 Clear/Hide。两端都不绘制任何排气。
- 只统计“主机实际渲染且未消失、客机门控开启”的稳定配对：v9 为 390 配对、390 一致、0 失配，客机可见排气样本 195；同口径 v4 为 414/408（6 失配）、v5 为 407/403（4 失配）。即本次修正把可见窗口内的真实失配清零，剩余 204 全部位于两端皆不可见的时段。

结论边界：原分析器对排气只比较 emission，不比较 renderer，因此把“主机未绘制、客机已按门控隐藏”的时段也计为失配。若要该轴按现判据通过，客机必须在主机隐藏期继续镜像一个不可见的发射器，而客机此时正因 `CanCreateEnemyDummies()` 关闭而销毁视图。这属于既有门控/生命周期语义，不能靠调低阈值或手写 IsLoading 解决；本轮不据此宣称排气通过，也不改原判据。

身份与清理：候选 tree 2f1fd3e384eb72d48f1eb7a49003f2be3016e6c4 / patch 7fe098ace87d9ceee8aff4c81244c7293692de1b7ab900c7fac0a1e7f4041f36，产品 DLL 39e8d7820c27a1a116781a77c1566f40e897b0ae5232621de5d2f2fd3fe50232（4708864B），前后 source/input/index/DLL 一致，EtG 启动前与结束均 0，双端 finalization failures=[]、disposed=true。本窗结束后立即清理 522508673→9833700 B，回收 512674973（1324 文件）；保留双端 visual/resources/owner TSV、audit-status 原文、末条计数器、最小诊断 JSON 与身份回执。离线上轮 after-catalog3 已实际 220 checks/0 failures、14 mutation 全 killed、12 接线负控通过，仅作离线证据。

## 2026-11-03 复算 v9 排气轴（主会话独立重跑，不改原结论）

用现存的 `mm_tread318_after/.../after-resource-v9/native` 直接重跑
`tests/analyze_treadnaught318_visual.py`：`status=failed`，exhaust `failed`
（hostSamples=858 / clientSamples=624 / stablePairs=598 / mismatches=204 / visible=209），
flyer 与 pop 均 `passed`。**与本文原记录一致。**

再把 204 条按可见性分类（用两端 TSV 的 `renderer` 列）：

| 分类 | 条数 |
|---|---:|
| 主机 renderer=0 且客机 renderer=0 | 198 / 204 |
| 客机 renderer=0（无论如何） | **204 / 204** |
| 主机 renderer=1（真·主机在画） | 6 / 204 |

即 **所有失配时刻客机都没有在渲染**，198 条两端都不画。

那 6 条主机可见的全部落在两端样本跨度边缘：`t=+0.35 s`、`+0.45 s`（客机首个样本之后立刻）
与 `t=+11.13 s`（客机跨度末端）。它们都是 `host_emis=1 / client_emis=0 / client_renderer=0`。

### 与本文原「390 / 390 / 0 失配」的关系

我按「主机 renderer=1」单条件复算得到 **396 配对 / 390 一致 / 6 失配**。
原记录写的是 390 配对、0 失配，多了一个**「客机门控开启」**条件——
`CanCreateEnemyDummies()` 的取值没有进 TSV，所以这个条件**无法从现存数据复现**。
两者不矛盾：396 减去 6 条门控关闭的边缘样本正是 390。
**本文原数字不改写**，但补齐这条依赖：该结论依赖一个未落盘的运行时门控值。

### 边界

- 这是对**已结束窗口**原数据的复算，不是新原生验收，不改本票 3/6。
- 「客机在失配时刻不渲染」是 TSV 里 `renderer` 列的直接读数，不是推断。

## 2026-11-03：`curse=N` 取证通道已建，但两轮原生窗都没跑到 roster 阶段

`jammed-replica-body-parts` 的代码早已实现（`a7578b12`，离线 519 checks 全过），
缺的只是「一个 Boss 真的黑化」的原生窗。原 `phantom=1` 走不通：它直接写
`AIActor.ForceBlackPhantom`，且只放行两个 Keybullet GUID。

本轮按原生自己的判据补了一条 `curse=N`（`tests/RealPlayEnemyRoster.cs`）：
Boss 的黑化概率本来就是诅咒值的函数（`AIActor.CheckForBlackPhantomness`,
`decompiled/AIActor.cs:1885-1901`：curse≥10 时 50%），所以在 **Spawn 之前**
走原生 `PlayerStats.SetBaseStatValue(StatType.Curse,N)` + `RecalculateStats`
设值，掷骰仍由原生在 `AIActor.Start()` 里做；夹具不写 `ForceBlackPhantom`、
不调 `BecomeBlackPhantom`、不改概率与种子。事后 `ROSTER-CURSE-RESULT` 如实回报
`isBoss/blackPhantom/force/totalCurse`。配套名单 `roster-318-jammed-boss.tsv`
（Bashellisk=Ammoconda，GUID 直读 prefab）。

**两轮原生窗均未产出证据**，如实记录：

| 窗口 | 结果 |
|---|---|
| `_318jam1`（`-Floors 1 -Seconds 45`） | 1 层 readiness 超时：`inputReady=False`（已知的 Past 场景输入锁，与 curse 改动无关） |
| `_318jam2`（`-Seconds 120 -TimeoutSeconds 420`） | 两端过了选角并进入 1 层战斗，但 roster 阶段排在**整层清完**之后，窗口到时限仍未进入 |

两窗均已终止并删除（71 MB + 75 MB），无残留进程。

**结论**：`curse` 通道已就绪且 `COMPILE errors=0`、离线 519 checks 全过，
但**没有原生证据**，所以第 5 项仍不勾、票面 3/6 不变。
下一步需要一个能在 1 层稳定推进到「清房后 roster 阶段」的入口。

### 2026-11-03 三：`curse=N` 已在原生窗跑通，但这次掷骰没黑化

窗口 `build/_318jam3`（`-Floors 1 -Seconds 300 -TimeoutSeconds 900`，
`ETGM_PROBE_ENEMY_ROSTER=roster-318-jammed-boss.tsv`、`_DWELL=40`）：

```
A: ROSTER-CURSE idx=0 gate=ACCEPTED req=10.00 now=10.00 total=10
A: ROSTER-CURSE-RESULT idx=0 isBoss=1 blackPhantom=0 force=0 total=10
A: ROSTER-SPAWN idx=0 name=Bashellisk ai=1
A: ROSTER end entries=1 spawned=1 missing=0 killed=1 erased=0 scriptAudioCaptured=94
B: ROSTER end role=B    PROGRESSION PASS floors=1 departures=0    PASS real play
```

`status=NATIVE_OBSERVED_REVIEW_REQUIRED`，两端 `PASS real play`，`remainingGamePids=[]`。

**通道本身验证通过**：诅咒按原生路径设到 10（`req=10.00 now=10.00 total=10`），
`isBoss=1`，`force=0`（没有走 `ForceBlackPhantom` 那条捷径），
夹具的「在 Spawn 之前设、由原生在 `AIActor.Start()` 里掷骰」这条路径是通的。

**但这次没掷中**：`blackPhantom=0`。原生 Boss 在 curse=10 时是 50%，
这正是设计里要如实回报的那一半。

**所以第 5 项仍不勾。** 需要再跑窗口直到掷中——但那属于重复采样同一场景，
按纪律不能靠「跑到成功为止」充证据。要稳定复现，得另开一个受控场景（例如
`LichIntroDoer` 那条原生强制源），那是独立工作，不在本票范围内。

**上一段记录的两轮失败也保留**：`_318jam1` 卡在 1 层 `inputReady=False`；
`_318jam2` 是我**提前终止**的（日志当时还在增长），不是窗口本身失败——
那条已从票面更正。

### 2026-11-03 四：`phantom=force` 的三条路，前两条被实测证伪

为了让第 5 项的判据可复现（而不是重跑到掷中），先后试了三种「强制黑化」的写法：

| 窗口 | 做法 | 结果 |
|---|---|---|
| `_318jam4` | 写 **Spawn 之后**的实例 `ForceBlackPhantom` | `PHANTOM-REQUEST gate=ACCEPTED before=0 after=1`，但同刻 `blackPhantom=0` —— 掷骰在 `AIActor.Start()` 里早跑完 |
| `_318jam5` | 写 **Spawn 之前**的 prefab `ForceBlackPhantom` | `PHANTOM-FORCE-PREFAB before=0 after=1`，但生成的实例仍 `force=0 blackPhantom=0` —— `AIActor.Spawn` 走 `DungeonPlaceableUtility.InstantiateDungeonPlaceable`（`decompiled/AIActor.cs:829`）**克隆**，prefab 字段不继承 |
| `_318jam6` | 调原生公开入口 `AIActor.BecomeBlackPhantom()`（`:1903`，即掷中时调的同一个方法） | 窗口在 `Combat native foyer entrance walk` 超时失败，**没跑到 roster 阶段**，无读数 |

前两条是**真结论**（记录在夹具注释里，避免以后重复踩）：黑化掷骰在 `Start()` 内，
而 `Spawn` 会把 prefab 克隆一份 —— 所以「在 Spawn 前写 prefab」这条路根本不通。

第三条的写法本身没问题（`BecomeBlackPhantom` 正是 `CheckForBlackPhantomness` 在
`:1896-1898` 掷中时调用的同一方法，幂等），`COMPILE errors=0` 已过；
但窗口卡在更早的 foyer 入场走位超时（与本次改动无关的夹具 flake），**未取得读数**。

**所以第 5 项仍不勾、3/6 不变。** 下一步只需重跑 `_318jam6` 那条命令；
foyer 超时不是产品问题，也不是这条改动的问题。三次窗口均已删除，无残留进程。

## 合入记录（7814f34d）

Treadnaught 两项缺口（`product-gap:treadnaught-exhaust-particles` / `product-gap:treadnaught-hatch-pop`）实现已合入 `main`，提交 `7814f34dfc97652b3a05871ab24aba8db11dbf5c`，协议 150 / PluginVersion 0.150.0。**未永久部署，也未关闭整票**：排气一项仍 failed。

### 合入内容（只做客机表现通道，不改判定阈值、不改既有 0xAD 语义）

- 新 0xD5（State/UnreliableNoDelay）：主机 20 Hz 采样**实际**排气 ParticleSystem 的 emission/render/active，以及飞舱盖/pop 精灵的实际姿态、帧、缩放、颜色、layer 与资源身份。
- 客机只建脱离 prefab/AI/动画事件的纯 tk2dSprite 视图；不跑原生 AI、控制器或动画事件。
- 本段两处修正：
  1. 资源解析改为只遍历 sprite 的**默认剪辑**（作者库 195 clips/1350 帧，默认 `Boss_Statue_Die_VFX` 仅 7 帧），不再因共享库超 512 帧整库拒绝；仍保留 512 帧/8 集合/资源冲突/collider/layer guards。
  2. 主机 `IsGone=true` 但未死亡的窗口不再把真实排气 flags 清 0；死者仍抑制。

### 实机（after-resource-v9，唯一窗）

native 142.60 s / exit0，原 analysis exit1，判据未改。

| 轴 | 结果 |
|---|---|
| 排气 | failed：主机 858 / 客机 624 样本，598 稳定配对、204 失配（全部 host=1/client=0） |
| 飞舱盖 | passed：A9/B10 可见，共享 layer22/frame29，客机 10 位置 10 缩放 |
| pop | **passed：A24/B6 真实可见**，共享 [22,596][22,597][22,598][22,599][22,601] |

### 排气剩余 204 的分层（主会话用本窗 TSV 原样复算）

- 全部落在客机首批样本起 0–11.13 s；A `IsGone=true`/renderer=0，B `CanCreateEnemyDummies()` 关闭 → 视图被 Hide/Clear，**两端都不绘制排气**。
- 只统计主机实际渲染且未消失、客机门控开启的稳定配对：v9 为 **390 配对 / 390 一致 / 0 失配**；同口径 v4 414/408、v5 407/403。
- 用现有数据模拟“主机只上报真正渲染的排气”：仍会有 2 个 100 ms 样本落后（门控重开瞬间），且原分析器不回读 renderer，故该轴在当前判据下仍会 failed。
- 结论：该轴受既有 `CanCreateEnemyDummies`/隐藏与视图生命周期语义阻挡，不能靠降阈值或手写 `IsLoading` 解决，按票面「不改判定阈值、不改既有通道语义」边界记 **BLOCKED**，不勾此项。

### 离线与主检出

- 候选：220 checks / 0 failures；14 mutation 全部 compile exit0 + 完整 220 项执行 + 预期断言 killed；12 接线负控通过。
- 主检出（应用后）：`BUILD-OK NOT-DEPLOYED`；`TREADNAUGHT OFFLINE PASS`；协议 revision=150 checks=9；version-badge 42/0；opcode reachability 0xD5 已登记；分析器自检 7/7。

### 另一承接项（独立核验结论）

`product-gap:boss-healthbar-jammed`：独立核验 **confirmed（限 `multiplayer_mod\decompiled` 反编译范围）**——`m_championType`/`EnemyChampionType` 全集仅出现在 `AIActor.cs:34/297/554/1909/1946`；`GameUIBossHealthController.cs` 全文 391 行只写 `FillAmount`/`Opacity`/`IsVisible`，无 sprite/collection/material/color 的冠军分支；`GameUIRoot` 只有三个控制器字段与 `BossHealthBarVisible`。故「客机血条黑化未镜像」在原生血条 UI 侧**无对应物**，按 `UNCOVERED(no-evidence)` 归类，非待实现缺陷。边界：静态阅读、未覆盖未反编译类型、未做实机观感判定；黑化在 `AIActor`/`tk2dSpriteAnimator` 渲染层的读取点不并入血条该项。

`product-gap:jammed-replica-body-parts`：`ReplicaParts` 在 decompiled 全集中 0 命中，当前不构成已存在的原生字段证据，仍需按实际 Boss 部件形态另行取证。

### 清理

本段各轮结束即清理：v5 517389636、v6 5827332、v7 5828581、v8 5830435、v9 512674973、离线临时 Pillow 15703664 字节；均保留量具 TSV、最小诊断、身份/结果 JSON 与当前基线。`local`、正式插件、游戏资源、存档/配置、`.codegraph` 未动。

## 2026-10-30 续：`jammed-replica-body-parts` 已实现（提交 a7578b12）

### 证据链（静态，来自 `decompiled/`）

- `decompiled/BashelliskBodyController.cs:65-68`：`Init(headController)` 里 `base.aiActor.healthHaver.bodySprites.Add(base.sprite)`——
  Bashellisk 的每一个身体节段都是**原生 body sprite**。
- `decompiled/AIActor.cs:1304-1345` `UpdateBlackPhantomShaders`：黑化时把 `bodySprites` 里**每一具**
  换成 `Brave/LitCutoutUberPhantom`，写入 `_PhantomGradientScale`/`_PhantomContrastPower`，非主精灵再置 `_ApplyFade=0`。
- 改动前客机 `src/EtgMultiplayerReplicaParts.cs` 只给**根精灵**换材质（`src/EtgMultiplayerJammed.cs` 的 `MirrorJammedShader`），
  节段视图（`EtgmBossPart_*`）保持 prefab 原色——黑化 Boss 的复制体部件在客机上仍是彩色。这是本项的真实缺陷。

### 修法（只做客机表现通道，不改判定阈值、不改通道语义）

- 建节段视图时记下进入前的 shader（`part.phantomRestore`），此后每帧 `ApplyReplicaPartJammed`：
  按**本端** `actor.IsBlackPhantom` 决定是否换 shader、按本端 `BlackPhantomProperties` 写参数、`_ApplyFade=0`；
  解除黑化恢复原 shader。不写控制器私有状态、不发任何新包、0xAC 线格式一字未改。
- 与 `src/EtgMultiplayerBossChildren.cs` 的 `ApplyBossChildJammedMaterial` 同一套边界：拿不到 shader 或
  `BlackPhantomProperties` 时不假装黑化（保持原色），而不是用默认值硬套。

### 离线

- `tests/test_replica_body_motion.ps1`：517 checks / 0 失败（新增 5 条黑化断言：未黑化保持原 shader、
  黑化换 phantom shader、两个参数与本端 properties 相等、`_ApplyFade=0`、解除后恢复）。
- 负控两条，均 KILLED：①不调用 `ApplyReplicaPartJammed`；②不设 `_ApplyFade`。
  （第二条第一次 SURVIVED，因为测试桩的 `Material.GetFloat` 对未设置的键返回 0；已改成返回 `NaN`，
  断言因此不是空的，变异随即被杀死。）
- `tests/test_treadnaught_presentation.ps1` 与 `tests/check-fixture-conformance.ps1` 与改动前逐项一致
  （后者 `FAIL(new-gates)` 是**既有红灯**：`ROUTE_PLAN_SHAPE_*` / `FIXTURE_SEED_BASELINE_DECLARED` /
  `DRIVER_IDENTITY_SECONDS_MATCH_FIXTURE`，改动前后同样失败，不是本轮引入）。
- 主检出 `BUILD-OK NOT-DEPLOYED`，DLL `96fa7b0e0a4c831b6f3eb01d2fdf7b7d855c4fb26f3496f099f6189b9699a960`。

### 仍然缺什么（不勾此项）

- **还没有原生窗**。票面验收要求「每一项至少一个原生窗证明客机侧真实呈现」，本地断言 + 反编译证据不够。
  Ammoconda 夹具（`tests/RealPlayBossPresentationAmmocondaCase.cs`）本身不制造黑化：Boss 是否 Jam 由
  `AIActor.CheckForBlackPhantomness` 的 curse 均值决定，电梯直达窗的 curse 是不受控的。
  要拿这条原生证据，必须先有一个「让这只 Boss 合法黑化」的夹具路径（`ForceBlackPhantom` 只由
  `LichIntroDoer`/`SummonEnemyBehavior`/`SpawningProjectile` 等原生来源置位，产品不新增强制源）。
  这是本项接下来的前置工作，不是本轮能宣称完成的。
- `boss-healthbar-jammed` 维持上一轮的 `UNCOVERED(no-evidence)`（原生血条 UI 无对应物）。

### 清理

- 复制体离线运行目录（10 个 `build/replica-body-motion-20261031-*`）：8,087,747 → 0 B，回执
  `build/cleanup-318-replica-body.json`。
- `local/`、正式插件、游戏资源、存档、配置、`.codegraph` 未动。

### 独立静态核验与据此的收紧（提交 `51c876f4`）

独立核验（只读、未执行）对上面 5 条断言给出 4 confirmed / 1 unverifiable，并指出两处真实问题：

1. **换 prefab 重建时的 shader 回填**：`DestroyBodySprite` 不清 `part.phantomRestore`，而该字段只在为 null 时赋值，
   于是重建后的新精灵会继承**上一个** prefab 的原始 shader，解除黑化时回填错材质（`BossChildren` 用 baseline 现算，没有这个问题）。
   已改为销毁视图时一并清空，由新视图重新捕获。
2. `part.phantomOwned` 只写不读，已删除。

测试同步加强：桩的视图改为继承源 prefab 的材质名（这样「同一 prefab」与「换 prefab」在离线里可区分），
新增三条断言覆盖「黑化 → 换 prefab 重建 → 解除黑化恢复**新精灵自己的** shader」。
**519 checks / 0 失败**；负控 `no-restore-clear` 由 SURVIVED 变为 KILLED（其余两条黑化负控此前已 KILLED）。

核验自己列的 `unverifiable` 是「拿不到 a7578b12 的 patch」：已将两份补丁落盘并给出 SHA256
（`build/tmp/a7578b12-replica.patch` = `149d34aa…4e7e`，`build/tmp/51c876f4-replica.patch` = `c733190f…7779`），
交由同一条复核。
