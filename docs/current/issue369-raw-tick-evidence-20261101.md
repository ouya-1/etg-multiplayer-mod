# #369 Spectre 原行序量具与缺证拒收（2026-11-01）

## 当前接续（2026-11-02）

#369保持 **11/23（本轮+0）**。本轮应用默认关闭的`rootpose`只读量具（`tests/RealPlayEnemyRoster.cs`+单Spectre名单），复用现有`EnemyRosterRootBegin/Sample/Emit`与3000行预算：尾追加实际`xyz/hp/dead`，live时再带同一`EnemyState`的`sampleSeq/net/lastPacket/lastPoseAt`，离表即`state=missing`不补0，位置不进去重键。产品src、协议、播放、v7与阈值不变。三门各一次exit0（候选、切片52项OK、真138源csc0/errors0/warnings155），独立静态核验confirmed后按暂存补丁应用，应用后逐字复核两文件一致。

### 本轮rootpose双端窗口

- 一次固定入口exit0/129.8秒，同机Direct/seed892748981/HP100诊断/单层/2角色；A PID16828、B PID4832均disposed、failures空。未开正常难度、真实Steam或四端，不代验。
- **STRICT同seq严格配对**（不是时间窗口）：412对，410对逐轴≤1/32；客机seq 0..411连续、无漏号。两处越界各有来源：seq0出生中心差0.375；seq73主机原生传送瞬变（主机已跳到176.436,25.198，客机seq74才更新net）。
- **死亡后根位移**：主机最后live行`167.750,28.750`，随后8个`obj=`样本滑至`162.438,28.250`，位移5.3355单位（若从死前最后样本起算为5.648）；客机从`168.057,29.507`停到`168.010,29.295`后8样本逐位相同，位移0。两端终点残差5.669单位。
- **独立核验confirmed**（4源文件+两日志，10调用）：`decompiled/AIActor.cs:1232-1236`在`IsDead`时仍把`m_knockbackVelocity`写进刚体；`HealthHaver.Die`不清速度；`DeathFx`只读actor位置、写独立corpse；客机副本`Velocity=0`、`ForceAlwaysUpdate=false`且terminal后不再驱动。故客机不是漏包，是产品死亡重放协程未携带死后根位移——**新表现缺口，未修**。
- 未核项照留：客机运行时刚体标志未打印（只有静止行为证据）、`m_knockbackVelocity`写入者与`FinalizeDeath`体未读。原v7两槽FAIL/max12、N2与旧369q失败均不改判。

### 当前死亡对象窗口

- 独立前置核验确认旧截图采集漏了死亡持有表，两旧die sidecar均rows空；**零行的唯一原因仍未证实**，更不是产品没有绘制。候选正常提交后，固定三门各一次/120000ms/exit0：Git候选、现役probe真实138源编译（csc0/errors0/warnings155，点名本文件）、安全检查。独立限定核验确认实体ushort键/AIActor/float until、只读Member/GetValue及现有去重/512上限；不是原生或像素通过。旧root-wire contract硬要求PS5.1及取消的SHA回执，与本修改无关，明确not_run，不绕过。
- 新独占输出`build/real-play-20261102-spectre-dying-capture-r1`，现役固定入口一次exit0/**124.338秒**。同机Direct/seed892748981/两端/单层/诊断HP100；40秒驻留后10枪3命中、2.61秒自然HealthHaver dead1，正常伤害保留。owned PID20772/15512均disposed、failures空。未开death observer的nativePreDeath0不当产品0；隔离、正常难度、Steam四端及全流程不代验。
- 两条新只读分析各一次/120000ms/exit0。原v7仍**两个FAIL/max12**，两Copy各5113/5114普通比较≤2，切换最大16ms/mismatch0；四个GunNut PASS不替Spectre。两death sidecar真实采到同wire60/GUID`56f5a0f2c1fc4bc78875aea617ee31ac`的10/8精灵，omitted0/error空，不以计数代验。
- **有限对象/几何对应独立confirmed**（六文件/六调用，实际读两Raw JSON/原PNG/各自frame的camera gate）：同`spectre_die_004`的一根与两个同名Copy对应三个绿色死亡图形，B上方Copy与雕像重叠，不验完整轮廓，也未认slot0/1。根B−A为`(-1.8124847,+3.5625019,+2.3125019)`；按相对根位置配两个无序Copy，XY逐轴最大误差`0.0302448 < 1/32`，**不是欧氏距离界**。本对差异主要是共同根平移，不是已经证实根复制错误。
- Raw采样相差54.594ms，图内A H15:01:28.626/B C15:01:28.571约55ms，不叫同刻/原子帧。各自frame11325/10141的prefix/finalizer/render-size均相机`175,21,-10`、内部682×384及rect1/1；原PNG为960×540，二者不混。request的cameraMask0不当无绘制。投影框与绿色图形相符，但异步曝光、同死亡事件根发送/接收/应用位置及实际写者缺证，**产品根因仍unverifiable**，直接修根的充分性主张已反驳。
- **本轮复读同一N3，不重跑**：独立十调用/六文件反驳“后图根差足以认定B死亡前未应用并指定lastPacket/插值修法”。A日志先dead1才标`predeath`；该Raw在15:01:28.2998674已是同wire60的`dying-actor/spectre_die_001`、根XY`170,18.5`，319.6047ms后A的`die_004`才移至`171.8125,14.9375`。B后图根近似A较早死亡根，不能把标签当真正未死边界。当前源码本已在4024–4042接纳新序号并写`lastPacket=arrivalTime`；live tick逐帧落根、普通terminal随后删state，不证明N3实际死后写者。只纠正823旧注释；未认证N3编译输入、未展开callee，也未新增PNG或命令验证。下一窄链是真正未死的最后根样本→B收包/state/落根→terminal及A死后实际写者；原两FAIL不改。

此前`4420746d`默认关闭逐seq量具与七门/N2窗口仍保留：seq2201/2的旧processed2195/6、fc9489的12，随后fc9490处理后实际0已独立confirmed；不能推全FAIL是假红、唯一Seek或全程无lag。N2两FAIL与旧369q的seq5457/失败不倒填、不改绿。完整上一范围通过Git`9396d59b`及本JSON原`currentContinuation`查阅，不为该已确认序号边界重跑。

当前原argv/exit/logs/result在`.claude/goal-20261102-d4/checks/dying-capture-offline-r1`、`dying-capture-native-r1`、`dying-capture-analysis-r1`。初次executor外层PS插值失败未进入Python，随后才是首次实际三门；原失败不改。扫描约30调用超8、Native7超6、分析后续约两次读取超5均保留为流程偏差，不用后来结论洗白，也未让checker补修源。

本轮只重查注释/文档交付，不重启编译、原生或v7。候选`4a10fb1`三门原exit`0/1/0`：文档门用Python微秒截掉Raw第七位小数，算319.605ms而非319.6047ms，超过原0.0001ms界。独立四Read/四文件确认该精度误拒；只把检查器分数秒换为Decimal，保原Raw、文档值与界，原失败记录不改，新执行另记。七份已结束API读取重复物按绝对路径/祖先/重解析点/当前所有者/活跃消费者与依赖检查后退役，保票面前后回读、当前原图/JSON/CSV/logs及检查轻量结果。旧原生运行复制物的SHA清理门仍**BLOCKED**，不换方式、不重试旧保护拒绝；local/正式插件/资源/存档配置/.codegraph未动，不统计回收量。后续只取真正未死根链与死后写者，未永久部署或发行。

## 已结束量具范围

从已同步 main/origin `35a5b9165ee26b53e79266edec84a9ef2d80f3fd` 继续，只新增只读原行量具及回归，纠正过度因果说明。**不改产品 src、0xD2 协议、现 v7 分析器/旧 32 项测试、500 ms 或帧差 ≤2 判据；不运行新原生窗。** 产品 DLL 仍为 `a6169bd3a81d6c7d43cd21c1dd9d345cc8b3e9b86382eabee1c7b8a37c11a86a`（4,723,200 B）。本轮没有永久部署或 Release。

#369 总票保持 open，#161 已关闭只是 2026-10-27 并入总票，不代表验收；本轮不改变清单勾选。源绑定轻量记录见 [JSON 回执](issue369-raw-tick-evidence-20261101.json)。

## 原 369q 仍有两项 FAIL，不改绿

准确原 gzip 与未改 v7 做独立只读诊断，并由新量具再次复核。Spectre wire63、GUID 前缀 `56f5a0f2`、两个 copy 槽均为：

| 槽 | 当前 v7 票面 | 最大帧差 | ≤2 的比较 | 唯一越界 TickCount |
|---|---|---|---|---|
| 0 | **FAIL** | **12** | 3649 / 3650 | 663627203 |
| 1 | **FAIL** | **12** | 3649 / 3650 | 663627203 |

该 tick 的主机原行 frame 为 `[0,0]`，客机为 `[12,0]`。主机 frame12 在早 16 ms 的 tick，不能作为当前同 tick 候选。原行号分别为：槽0主机78901/78907、客机89956/89963；槽1主机78902/78908、客机89957/89964。原行正文只留本地 build，不上传 Git。

v7 是**逐客机样本**取它与同 tick 主机候选的最小差：客机 frame12 仍计12，frame0计0；不跨客机行取一个 tick 的最小值。不因为后行变0、`vis=0`、tuple 排序或同毫秒而排除失败样本。没有同 tick 主机行时仍用不晚于客机、50 ms 内的严格最近回退；切换窗、CENSORED 和 S 影子边界不改。

### 显式撤回旧解释

原 [帧回退记录](issue369-frame-rewind-20261031.md) 与 #369 评论10572 曾称“两端同 tick 都有应用前12/应用后0”“不是产品问题、缺陷已消除”。独立原行与静态核验确认该解释超出证据，**本轮撤回这一因果/完全消除结论**。原发送侧 rewind 立即发送的实现、修前94 ms失败及历史身份保留，不能反过来把已有修复全部回退。

现 `obs` 没有逐条 seq 或应用相位；`rx` 可以带 frame，但不能把通道记录或汇总 applied 计数当作某条 obs 的应用边界。本端原行先12后0只证本端顺序，不证跨端同帧 pre/post-apply。tuple 排序确实会改变同 ms 序列展示，但这不是“当前两项 FAIL 为假红”的证明。

## 新量具与拒收边界

- `tools/enemy_child_tick_evidence.py` 按 magic 读取严格 UTF-8/plain 或 gzip，保留输入 SHA256、原 ordinal、去掉末尾 CR/LF 的原行内容。**不是行终止符或原字节逐行无损保真。** 默认输入/展开字符各64 MiB、100万行、单行65536字符，超预算/损坏拒绝；不落解压副本。
- 原行拆分使用与现 v7 相同的 `LINE` / `PAIR`。TAB、VT、FF、Unicode、空值、重复键和含 `=` 值均按同一语义处理；缺字段保持 null，不補0。
- 每个失败客机样本旁列同 tick 原两端 obs、tx/rx、原序和±32 ms窗口，引用 v7 **完整返回字典**与原票面判定，不自产验收 PASS/FAIL。
- 零 compared **且**零 mismatch 是缺证：槽 `UNVERIFIABLE`，全请求槽缺证时整体 `BLOCKED`、CLI非0；一槽有效一槽缺证保留 `PARTIAL`。纯 mismatch 有失败证据，仍可输出诊断 `OK`，不将它吞为缺证。
- `OK` 仅指量具能忠实列证，不代表 v7 票面 PASS、产品/像素/性能或整票通过。输出必须 fresh，拒覆盖原输入或既有结果。

## 候选失败与有限修正

| 候选 | 实际执行/核验 | 本轮处置 |
|---|---|---|
| r1：tree `48f2d9d…` | 六门各exit0；解析保真 claim 静态 refuted；零对齐仍OK反例静态 confirmed | 不接纳，不把原六门当通用正确性证明 |
| r2：tree `6968ba57…` | 仅作者五项 parser 自查，不是独立整套；测试入口在新增类前、临时helper未登记清理被独立 confirmed | 冻结原记录，不伪称独立通过 |
| r3：tree `90f8c624…` | 补零/零拒收、直接入口移尾、TemporaryDirectory+addCleanup；准确七门实际通过，两个有限静态范围 confirmed | 主三方应用后全部 tracked 字节与被测候选相同 |

r3 staged patch SHA256：`cb164d4c90102c89ea2d79d6f3a5802a7080c0e9296eaae493f8c11eaf9c7ba1`；manifest `a0f99275fa1ad632ff57acdc480b75c8043853b2a55e17356cdeb562f481433f`。

七门由独立 checker 按编排方固定计划，各一次、每命令120000 ms：

1. 新回归实际 **42 tests / OK / exit0**，包括五 parser 与五缺证用例。
2. 原 v7 **32 tests / OK / exit0**，源码和期望未改。
3. 仓库安全 **3565 files、114,334,524 unique blob bytes / exit0**。
4. staged 空白检查 exit0。
5. 原369q gzip新CLI exit0；两槽仍FAIL/max12。
6. 原gzip与完整currentV7/指定原ordinal、行内容对照 exit0。
7. 编排方独立 **9项 reader 控制 / 0失败 / exit0**，含六种分隔符、混合正常+TAB行、真零对齐拒收及旧输出保存。

执行回执 SHA256 `a9cd74007285e16ca938d1f6d6ffc79c8594b9aeae8bed8770ca4e98f57c5e71`，全部实际输入前后同字节，外层exit0；原始命令/日志/身份留本地。有限独立 verifier 已直接读对应执行回执及指定源码：解析语义与缺证控制流分别 confirmed。控制实现、9项详细结果和所有原日志**未由这两个 verifier 直接逐一核验**，该部分保留为独立 checker 执行与主编排直接读证来源；不补称全部静态审过。

七门 executor 的结构完整性子门有限 confirmed，但“任意匹配SHA计划的七个ID必定代表指定测试”泛化保证被 refuted：另签计划可用空操作代命令。此反例不绕本次真实批准计划的SHA。后续极窄核验已确认**本次实际计划**七明确argv及输出要求与回执对应，不是空操作；不因泛化反例修改或重跑旧已执行候选。

### 应用包装的原 BLOCKED

第一次应用包装停在前检，`[string]$Manifest` 与 `$manifest` JSON接收变量发生大小写同名/字符串约束碰撞；未写intent、未执行git apply，主源码没有变化。原BLOCKED保留。独立静态核验确认根因与新wrapper前34行变量分离，主PS7无文件正负控与语法检查另列，不把它们当应用成功。

随后新wrapper即时核全部身份，实际 `git diff --cached --binary | git apply --3way` 成功，应用树为 `90f8c624b6934bf02d345d11f4a0c00f516a09e5`，所有 tracked 字节与准确被测r3相同；应用回执 `2a5feea83caa7c5d490ef68fcaf62e41ef0a293da93d3fd02cb8c6cf0e9b1e3d`。这是准确应用，不是新原生。

## 每轮清理与受阻项

| 范围 | 清理前 B | 清理后 B | 回收 B |
|---|---:|---:|---:|
| 原行诊断重复 after 图 | 30358 | 28783 | 1575 |
| r1重复 after 输入图 | 54838 | 52898 | 1940 |
| r3重复 after 输入图与空临时目录 | 61553 | 59613 | 1940 |
| 三个完整源候选工作树 | 344968662 | 344968662 | **0 / BLOCKED** |

新测试临时输入由生命周期回收，实际0文件/0B；原execution/before身份/每门必要stdout、stderr/原行报告与对照结果保留。三个源工作树各含385个tracked local输入、每份local19,336,936 B，不能通过git或目录删除绕prune；本轮只盘点、未尝试目录移除。旧#318/#370的受阻范围另列，不重复相加。

原369q A/B gzip共1,824,668 B仍是活跃Spectre后续真实输入，不落解压副本；本轮没复制整源码树。r2作者既存C盘临时目录缺确切生成路径/来源回执，不按前缀或日期猜删，清理身份缺证记BLOCKED。原manifest/失败回执不回写，after图退役不再宣称仍可原样读取。

作者流程偏差同样保留：r1/r2实际81/27工具超过20预算，r1额外跑套/原gzip与Bash清自有scratch违反限定；r3总20在追加独立机械修正的22额度内，但11调查超过初始8，另有被拒Bash和未收集测试的launcher错误。作者自查不算独立执行，新的七门不替这些偏差洗白。

## 实际 PR 同步与接纳后退役

源及初始八路径中文记录经 [PR #401](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/401) 正常合入：源提交 `359a393f330d672598571994779cd46e996c8edb`，main/origin `c34fedafb4990105b395e43f269c766c6b9f5806`、tree `3567134cec9844cbb8a5a9255136ec29495e14a7`。独立接受后一次检查实际3567个tracked文件与最终candidate同字节，aggregate `8f51f1a147e55c7024c8f52ce8c76aa57f368f403da5e37f16d698584012c152`；接受后安全exit0，回执 `8daa8bf8b08972b30965b195307ac1d5214ae93bd53a9fd721bff5a3cd9551db`。它不覆盖112历史untracked或产品验收。

接纳后9个重复完整manifest/binarypatch单文件已退役 **4,098,949→0 B**。加本轮三次重复after图回收1575/1940/1940，四范围共 **4,104,404 B**。保留原SHA、候选tree/输入aggregate、失败与原execution；原完整manifest/冗余patch不再保证原样回放，删除之后没有重跑所需输入已退役的旧检查或补造通过。当前Git源码/测试/docs、原369q gzip1824668 B、必要产品DLL/回退和原最小结果仍为继续开发实际输入。三个完整源工作树344968662 B仍含local，目录清理BLOCKED、回收0，不换方式。退役回执 `7d1272ba242d3fe67f13620a062a60146fc3dbad40459729b7b5f32220db71db`。

本次四文档只增补上述实际同步与退役；其最终PR/HEAD由#369最后真实同步评论回读承载，不在旧原生/冻结manifest回填未来身份。原两FAIL、未勾清单、无新原生/部署/Release边界保持。

## 同步与后续

本次仅接纳两新增量具源文件及中文解释修正，最终八条审核路径按正常 `refs #369` 分支/PR同步；准确最终提交、PR与main对齐以本票实际同步评论回读为准，不回填原测试manifest。未满足整个总票验收，不用关闭关键词。

继续按用户优先级处理小怪/Boss缺项；若要确定Spectre具体应用边界，另范围补默认关闭的frame/seq/apply-boundary量具并源绑定实机，不从旧gzip补造字段、不安排tick/隐藏样本救绿。#370/#371/#318/#332按最新实际Issue选择，#21/#389不抢占；已完成PR396–400与旧#370z4不重做。
