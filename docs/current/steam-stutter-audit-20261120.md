# Steam 联机卡顿源码审查

发行后续：本专题修复已随v0.325.0 / Release12发布，#1285/PR1286；含新构建的原生桥，双包实际下载独核完成。[发行说明](RELEASE-v0.325.0.md)。以下“未发行”指原审查结束时状态；原实机缺证、性能总表和失败保持。

基线 `dea93db3`，2026-11-20；关联 #377 / #8。默认后端为 LegacyP2P，Sockets 仅显式启用。开场已 fetch，核对 main、39 张开放功能票、开放 PR 列表与3个里程碑；相关 #377/#8/#23/#248/#860 正文和全部评论另核。父目录 AGENTS 实际缺失，继续使用现行 PowerShell7/禁profile、CodeGraph优先规则。根工作区已有修改保留，本轮在隔离 worktree 编辑。

## 2026-11-27：参与者 GUID 读取不再复制临时数组（#1892）

`ReadParticipantId` 不只服务握手：开局后客机的视口上报在发送前验证进程 ID，主机接纳时核对；检查点的正常分片验形读取偏移 16/32/48 的三个 ID。原实现每读一次都新建 `byte[16]`，复制字段再构造 `Guid`。现在沿用既有 `EnvelopeCodec.ReadGuid`，从原偏移取字段。入站长度、席位、身份、epoch、楼层和序号的比较均未修改；结论限当前小端游戏目标和有效字段，不承诺任意越界调用的异常类型。

独立 PS7 进程用同一 `test_participant_guid_read.ps1` 对照 `783f809f` 和候选：3 个 GUID（含空值、高位与非对称字段）×7 个偏移均一致；预热后 4,096 读分配 163,840→0 B，旧版只在零分配断言退出 1，候选退出 0。#1890 的重复收片回归两版均过：上传、恢复各 55 次重复，不论未齐或已齐，本次剩余分配均由 6,600 降为 0 B；接纳日志仍报 13/1,799/1,799。这是两个托管方法的分配，不是整个收包流程。

现役身份窄夹具按各自源码输入补真实 `EnvelopeCodec.ReadGuid`，不手抄算法。重连 45/45，结算 Boss 数 101/101、时长 56/56、死亡统计 22/22。结算修正与终局两入口在父版和候选编译均缺已有装备分页方法；Boss 复活、玩家复活均缺 `terminalSettlementPhase`，玩家生命缺 `ResetHeartStorageSlot`，父版也复现。这五个入口均未执行业务断言。首层准入入口只接受 `build` 子目录及固定旧对照，此次未跑；神龛身份入口有旧哈希门，未执行。其余只读接线不计作测试通过。游戏引用全编 642 源、0 错 48 警；未测公网、引擎帧耗或像素，未实机、未用 WINDOW。重连 TEMP 的生成物归属为组，未强删。

## 2026-11-27：楼层检查点的重复片与接纳日志（#1890）

主机还在等其他席位时，会保留已接纳玩家的接收器。玩家没收到回执而重发时，原版每片都重新校验整份数据。现在仍核总长、摘要字段和重复片内容：部分接收返回未齐，已校验且相同的片返回已齐，原主机分支可补回执而不再次入册。新片第一次拼齐仍校验整份；失败清空片标记，能正常重收。没有改协议、发送或摘要算法。

`tests/test_checkpoint_receive_repeat.ps1` 在两个独立 PS7 进程提取相同产品方法，对照 `d078af9a` 与候选。49,159 B、55 片逆序到齐；上传和恢复两类的收片方法在 55 次完整重复时分配均由 20,240 降至 6,600 B，与部分接收重复相同（不是零分配）。总长、摘要字段和重复内容冲突均不报已齐，首次拼齐内容损坏后正常重发能收齐。这里测的是收片方法，不是实测网络回执；客机一旦接纳成功，后续片在接纳入口直接返回。

客机真实 `HandleHostRestoreChunk` 取得组装载荷后才调用解码替身。13 B 单片旧报 117；1,799 B 三片正序/逆序旧报 111/1,000，候选依次报 13/1,799/1,799。未齐不解码，解码结果错存档槽不记成功，已接纳重复不再解码或记成功。父版最终业务断言失败（exit 1），候选通过（exit 0）。游戏引用全编 642 源、63 PNG、18 引用，0 错 48 警，未保留编译物。未测真实网络、Unity 帧耗、存档载入或原生恢复；未实机、未用 WINDOW，不重判 #377。

## 2026-11-27：敌人移除诊断只拼实际会打印的 ID 列表（#1878）

这是插件实例前 400 个入站批次的诊断，不是每次击杀的常驻分配。前 12 个可读 ID 里至少一个 ≥20 才原样打印整个前缀（含小 ID 和重复项）；第 401 批起原来就不打印。先统计可读范围并判定是否输出，命中才构造日志，仍先记再把原包交实际移除入口。400 个 `[16,17]` 静默批次在独立 .NET 宿主中两版均交付 800 条记录，诊断分支线程分配 12,800→0 B；旧版只在最后零分配断言失败。额外 401 批对照将大 ID 放在第 1–255 位，只有前 12 位可触发；两版计数均停 400、日志同文同序 14 条、交付消费桩 65,458 条记录，最后一批仍消费。未测整包处理的分配或 Unity 帧耗。

相邻同伴准入正套件实际运行 312/312、接线 6 项（未跑变异套件）；实际游戏引用全编 642 源、0 错 48 警。独占编译物已清，未用 WINDOW、未实机，不重判 #377。

## 2026-11-27：过去场景一次更新多个子网格（#1876）

主机 `ReadRenderer` 按原网格的子网格数采集索引和材质；客机对完整场景帧按原槽顺序写入。安装版 `SetTriangles(int[], int)` 同样传 `calculateBounds=true`，但这里在循环里调用。现在每槽传 `false`，全部槽写完再显式重算。零/一/三（中槽为空）/清零的连续四帧，受控自动+显式请求由 `0+1 / 1+1 / 3+1 / 0+1` 变为每帧 `0+1`，最后计算时的已写槽数仍是 `0/1/3/0`。没有减少任何索引上传或改变粒子分支。

候选现役视觉入口 34/34。相同夹具换父版源码在第 20 项单槽断言停止，不能把后续未执行算成失败；上面的旧新四帧数据来自单独对照。相邻完整 wire 夹具内存运行 277/277；真实引用全编 642 源、0 错 48 警，独占编译物已清。仅测调用与槽位，不代替引擎裁剪、像素或毫秒数。未实机、未部署、未用 WINDOW。

## 2026-11-27：夺心魔反弹弹拖尾的网格包围盒（#1874）

每个新完整帧实际应用时，`MineFlayerTrailVisual.Apply` 写世界坐标顶点、UV、逐顶点颜色，再写单个三角形子网格。安装版 `UnityEngine.CoreModule` 的 `Mesh.SetTriangles(List<int>, int)` 将 `calculateBounds=true, baseVertex=0` 传给四参重载，最终转给 `SetIndicesImpl`；紧随其后的 `RecalculateBounds()` 又在可读写网格上调用 `RecalculateBoundsImpl`。改为写索引时传 `false`，保留上传后的显式计算，对零顶点清帧也相同。这里计 API 请求，不声称引擎内部一定扫两遍、不会剔除优化或游戏毫秒数有任何已测变化。围巾逐帧只改顶点，索引在创建时写，不属于同一情形；其它视觉路径未改。

独立内存编译完整资源、采样和视觉三类，只运行 `MineFlayerTrailTests` 的 `ResourceTests/SamplerTests/VisualTests`，不冒充旧的整套包装。用同一组 80 项比较，父版 77 过、3 败；新增的可见上传、4/2048 顶点交替及空上传单次请求在候选全过（80/80）。原有完整顶点/索引比对、隐藏恢复、坏帧与异常清理仍在这组内。夺心魔分析器另用合成样本 18/18；游戏程序集全编 642 源、0 错 48 警，编译临时物已清。未跑旧含哈希的拖尾包装，未测实际引擎内部耗时或画面，未实机、未用 WINDOW，不重判 #87。

## 2026-11-27：玩家弹收发、可靠标志和诊断边界（#1866）

复核 `0x77`：`EtgMultiplayerTransportPolicy` 给玩家弹 Event/ReliableNoNagle，默认 Legacy 把它映射为 `k_EP2PSendReliable`；普通 Reliable（如 `0x0E`）映射为 `k_EP2PSendReliableWithBuffering`。两者都可靠，不得只查攒包标志就排除队头等待。`SendP2PPacket` 成功仅表示 SDK 接受；`SessionReadings` 的 queued 字段是会话读数，当前调用者是 self-probe，不是实际玩家 `0x77` 的逐包队列时间。`HandlePlayerShots` 的包计数又先于逐条去重、过期及终点过滤；不能拿它当每条都已写入运动历史或实际绘制。未以此改投递策略或宣称已现场归因。

#300 历史试点不重启。当前 `CapturePlayerShotNative` 和 `HandlePlayerShots` 只把方向、现有帧交给创建日志；保留每方向每秒一条与两方向共享的 60 条预算。只有准写后才格式化 ID、模板、属性与坐标，原有 suppress 计数仍在下一条准写日志显示。新测试从实际调用处抽取表达式：初稿错取发送包装器，两版均在编译前中止，不是分配数据。相邻延迟/终态 34/34，Legacy 托管适配器 80/80、音效投递模型 28/28、R13 合同 0 败；没有使用真实 Steam。游戏引用全编 642 源、0 错 48 警。旧含哈希的分配/租约包装未运行，不写成全绿。

修正抽取点后，x64 .NET 10.0.11 中 1,024 次被抑制的接收日志由 376,832 B 降至 0，发送由 344,064 B 降至 0。父版原检查在接收分配断言停止；发送数值来自放行分配要求、仍核实际日志条数与抑制计数的内存对照。收发先后对调四轮结果相同。每方向恰 1 秒可写，共享预算在恰 60 秒不重开；下一条获准日志含先前累计的 `(+1024 suppressed)`，收端仍显示原 slot。没有跳过弹丸处理；这也不是整发玩家弹零分配、Steam 队列时间或真实游戏帧耗。

## 修复范围

每张新增 Issue 均对应[整合修复PR #1284](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1284)，已合入main（`592864fd`）。#1273–#1283均按源码口径关闭，票面更新本轮真实进度；#377保持0/15(+0)、#8保持本轮0/0(+0)开放。11票源码子范围的实现、离线验证和独立核验完成；表中不是产品完成率，行政关票不代实机。

| Issue | 确定问题与修复 | 验证边界 |
|---|---|---|
| #1273 | 信封/控制头/姿态的临时标量数组；OriginKey 临时数组；仅写未读的发送姿态 hash。保字段、Guid命名空间与接收去重。 | 真实方法解码与CLR分配、基线反例；不代表Unity GC暂停减少多少。 |
| #1274 | 检查点末片后同拍绕回首片，绕过整趟节流；Legacy可靠传输未使用现有3秒回执兜底间隔。 | 25/49片尾拍由24次降为1次；保24片预算、UDP100ms、拒发不推进、Sockets回压。0x0E仍Bulk/Reliable。 |
| #1275 | 未指定掉落trace仍逐条同步写盘；渲染分配标记先清后读；满环导出先读旧total。 | 默认不构造trace行/写盘；显式trace保留；有/缺相机回调及两次回绕离线核。 |
| #1276 | 队友弹每展示帧、激光/匕首在需绘制的新采样上重复设置IsPerpendicular，触发原生ForceBuild。 | 复用既有ReplaySpriteMesh，保旋转/缩放/对象变化。匕首同seq原本已早退；ForceRotationRebuild本身有旋转条件，不能把它称为稳定帧恒重建。 |
| #1277 | 反射投影每弹每帧反复解码同一不可变快照。 | 接纳时保存展示用解码状态；保公共TryRead对象隔离、逐帧碰撞重申和组件一次恢复。 |
| #1278 | 子动画音频租约复核错用根actor/site3，活源被End/StopAll后重建。 | 保存实际source/site；核根/子源、换父、禁用、销毁与多peer，Wwise未运行。 |
| #1279 | 加入沿用安装时零指纹；Legacy反复格式化/解析SteamID；空邀请每帧查运行时。 | 刷新加入指纹、复用peer文本且保持动态授权、空队列早退；真实Steam未运行。 |
| #1280 | 普通模式缺ChallengeManager时每帧全场景查找并创建无用占房集合。 | 复用已有None模式缓存及失效钩子，保终态快照和OwnerProfile，不另造缓存体系。 |
| #1281 | Goop已发前缀滞留、持续积压不触发现有cut offer；坐标去重漏有效操作；线段老化误用包围盒。 | 保发送预算/顺序和未发操作；不承诺无限产出有界，不宣称修复#860旧删除交错。 |
| #1282 | 排空把失败采样后的旧零值当新证据；native handed与released双计。 | 目标peer成功新采样、真实桥源与SDK fake所有权用例；不改ABI布局或真实收发语义。 |
| #1283 | 无效AllocSpike环境配置、退役PerfArms候选和P2等价runner缺依赖/旧哈希门。 | [现役工具说明](steam-perf-tools-20261120.md)；A/B/default保持，旧请求不追认生效。 |

## 审查覆盖和未修改候选

- 底层传输：Steam Bridge/Lobby/ConnectFlow/Directory/Recovery/Bindings、两后端、UDP、策略表和native桥/托管relay主链通读；SDK头只作API来源，不入Git。排除Legacy通道不轮转、默认probe Sleep及默认发送切片复制等误报。
- 统一链路：Update、接收200次/2ms soft/3ms hard预算、deferred、发送出口、玩家姿态、心跳、会话维护、检查点/恢复、工作预算与可靠事务。保现有预算和重试正确性，不提高上限掩盖处理成本。
- 展示：221份相关源文件做文件级筛查，深入玩家/敌弹/反射/子动画/Boss预警/死亡/附属呈现热点；对照原生tk2d Build、变换、碰撞和资源生命周期。文件级筛查不等于每条分支都验证。
- 世界：环境/房间/楼层、Goop捕获/重放/队列、音频捕获/投递/播放、增援与具名VFX深入；NPC/同伴/神龛/商店/恢复等入口筛查。Goop baseline全部安装分支、全部NPC持久化、每个prefab和全部Wire边界未逐行深审，不能声称整个产品无剩余缺陷。
- 诊断：Profiler/AllocRecorder/Attribution/Mode/Plan/TickSections、日志出口、PerfArms/Switches、相关工具与当前历史核对。保已停PR698/#695/#711/#713/#714研究，不重新启动原生追测。

保留候选：坦克Boss每帧资源映射/组件数组与路径字符串、玩家Mesh拓扑数组、部分附属临时集合、ForgeHammer/Blockner重复刚体更新、Goop定义指纹/诊断全格扫描、Sockets重复连接查询/单条批量接口。需要保持同seq材质/组件替换等已接受行为，并取得对应成本证据，未按理论重构。

本轮核实其中的 `EtgMultiplayerTargets.TickRemoteTargets` 每个活跃主机tick均构造存活槽位 `HashSet` 与失效槽位 `List`。#1401将这两组暂存改为复用；离线CLR直接编译基线/候选生产方法，Unity/刚体及目标消费逻辑以stub代替。预热后2048 tick在0/1/3名远端玩家下，夹具暂存分配由196608/409600/409600B降为0；剪枝只核槽位键，非Unity override/destroy路径，不代表完整产品tick总分配。PR #1402开放，实机未验。

增援空快照还承担终态补发和音频迟到水位，不能直接删除；全环帧导出和默认日志同步flush仍有成本，现有消费者/报告口径需单独核后调整。#860旧交错48/3 FAILED仍保留，#710收入停摆及历史GC残差仍未定因。

## 独立验证

| 范围 | 当前结果和修前/负控 |
|---|---|
| #1273 构包 | 候选1455项通过；基线同测试语义全过、5项分配反例失败。Envelope 392→200B、header160→0B、pose344→120B、OriginKey72→0B；删除未读发送hash另少96B/pose。均Framework CLR，非游戏Mono实测。 |
| #1274 检查点 | 候选94/0，基线46通过/48失败；heartbeat pose92/0、relay192/0、ping346/0，三心跳变异35/18/23失败。 |
| #1275 诊断 | 候选44/0，基线trace/marker/ring分别12/5/4失败；另真实文件出口6/0。Currency五处trace gate补齐，真实ObserveWorldCoin77/0，前补丁16失败；币业务回归116/0。 |
| #1276 网格 | player34、laser194+82+9、dagger1123+9通过；13/20/23个变异命中。主控执行、独立静核，Unity上传和像素未验。 |
| #1277 反射 | 候选18/0；基线12通过/6项分配失败，含300帧真实解码及应用入口。 |
| #1278 音频 | 最终关联478/0，独立child43/0及原生IL四站点；补修前同测5失败，首版原基线子源28失败。独核发现的混合source身份表与peer不一致已修：全部peer成功入队后更新身份表，容量不足保持旧source。 |
| #1279 Steam入口/身份 | 候选51+17通过，基线5+3失败；200包动态授权保持200次，身份文本复用。 |
| #1280 普通挑战 | driver116、snapshot23、缓存34通过；基线3+2失败。一万tick查找10000→0、占房参与者20000→0；仍有24B/tick旧闭包分配。 |
| #1281 Goop | 最终hotpath43、捕获42、TimedRect28通过；原基线分别21/11/1失败。第一版100产28消已发对象未退休被独核拒绝，最终逐包清引用；未发队列仍可增长。 |
| #1282 排空/桥计数 | managed26/0及A47/A48/A66通过，两个变异分别4/1失败；实际桥C++/SDK stub159/0，基线159/2。 |
| #1283 工具 | PerfArms11模式1565项、Plan41、Mode115通过；P2默认/A/B各19项/0diff、两个变异各10diff/3失败、规则48通过。旧P2投影两个CS0103保留。 |

新增整合版本为0.325.0/compat325，wire255布局不变；尚未发行。最终源码`d279d8a0`完整544源/63PNG/18引用编译0错102警告，候选二进制已清理；之后仅补币夹具依赖和文档。协议常量9项通过，opcode检查在首次缺Roslyn参数后显式使用原仓库依赖成功。ping-hud旧夹具缺GunSoul依赖仍BLOCKED_COMPILE，未计通过、未顺手扩修。

主要独立命令均为PowerShell7/禁profile：`test_packet_allocation.ps1`、`test_checkpoint_sender.ps1`、`test_diagnostics_hot_path.ps1`（另`-CurrencyOnly -BaselineRevision d4c61dd7`）、`test_player_shot_render.ps1`、`test_enemy_laser_sights.ps1`、`test_dagger_reticles.ps1`、`test_projectile_reflection_replica.ps1`、`test_authored_audio_child.ps1`、`test_steam_receive_entry.ps1 -NegativeControl`、挑战driver/snapshot/recovery三个入口、Goop hotpath/cell_capture/TimedRect、`test_steam_evidence.ps1 -NegativeControl`、native `run_registry_fixture.ps1 -NegativeControl`、PerfArms/P2两个入口及`tools/build_review_candidate.ps1 -SourceDirectory <隔离候选src>`。每项在独占输出中保留实际命令/退出码/范围；父基线由Git取，未复活旧日志代执行。

关键独核结果目录均在本机TEMP：`etgm-steam-stutter-build-final-20261120`、`etgm-steam-receive-entry-check-independent-20261120`、`etgm-challenge1280-independent-{driver,snapshot,mode}`、`etgm-goop-independent-20261120-r1`、`etgm-diagnostics-hot-path-independent-20261120-r1`、`etgm-diagnostics-hot-path-currency-independent-20261120-r1`、`etgm-steam-evidence-{managed,native}-independent-20261120`；音频/反射输出保存在本轮整合worktree `build/next-round/independent-1277-*` / `independent-1278-*`。Git仅留本专题轻量结果和可复验测试，不提交运行二进制或原始游戏日志。

## 交付边界

当前不启动游戏/Steam，不部署或发行。源码、CLR离线、SDK fake与独立静态分别记录；不将分配减少、调用次数或行政关票当真实帧率、异地四人或全流程通过。未用 WINDOW，N/T 不适用。

清理只涉及本轮拥有的生成源码/可执行文件，必要最小结果保留；#1273/#1274部分独核输出、#1277/#1278独核输出、#1282临时工具链及本轮临时API请求JSON清理被自动审批以“blocked by policy”拒绝，未给具体理由，原目录保留且不绕过。其它已运行入口按自身记录清理生成物；旧local/拒绝范围、正式插件、资源、存档配置与.codegraph不动。

合入后核绝对路径、祖先/重解析点、owner、无活跃消费者及干净Git状态，正常移除本轮diagnostics/challenge-idle/goop-hotpath/evidence/perf-tools五个无生成物的编辑worktree。整合/检查点/反射/音频工作树含已拒清范围，保持原位；构包/网格/入口工作树保留本轮局部测试结果。源码候选以已合PR和Git为准，不保证旧运行目录重放。
