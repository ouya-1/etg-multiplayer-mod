## 2026-12-26 专题 C 最终离线收口（#3486、#3493）

候选 K 为 `4b09b1d0c`，主线基线为 `eb8a713b7`。仅离线 E4，未启动游戏、部署、使用 WINDOW、打标签或发布。三套 Affected 使用显式路径和同一 K 串行执行，P1=`091b56828→8037a883d` 74 路，P2=`e33f0906e→bf05524e5` 40 路，D=`1975ad01e→4b09b1d0c` 79 路，均为 814 个唯一 ID。三套结果均为 808 PASS / 2 FAIL / 0 TIMEOUT / 0 MISSING / 4 BLOCKED / 0 NOT_RUN_FAILFAST，外层退出 1，逐 ID 状态无差异。两个 FAIL 是矿车入口缺 PlayerController.cs、环境救援入口缺 11 个 native 源。四个 BLOCKED 是未审离线入口。

BuildOnly、Harmony 2692 对且 0 错警、Core 11/11、Stage1.6/6.16 通过。第一波 P 配对 12 场景两序 p50/p99 未升高。第二波 R19 中，196 B 编解码和固定 4 全链正反序方向相反，纯上传 4 的 20 操作块 p99 两序均升高。命中快路不退化未证，#3486 维持 3/4，#3493 维持 6/7，候选暂缓合入。原始 JSON、stdout 和对账见 `C:\workbase\orca-bot-runs\e4-f308\tmp\lead-C\affected-4b09b1d0c-02` 与 `closeout-4b09b1d0c-011`。

# Steam 联机卡顿源码审查

## 2026-12-25 热路径第二波（#3493）

从 `1e679a6be` 续作，合入 `e33f0906e` 的测试治理。A 为 `e33f0906e`，B 为 `bf05524e5`，0.415.0 / compat415 / wire255。仅离线 E4，未启动游戏、部署或使用 WINDOW，N/T 不适用。每项两独立进程各五轮，`pwsh -NoProfile`、仓外独占 TEMP/TMP、`DOTNET_TieredCompilation=0`、CoreCLR 10.0.11。先行为/负控，再比较当前线程分配与步数。时间为两进程各自五轮中位，不外推 Unity/Mono 或实机帧时。

|台账|生产改动、实测与边界|
|---|---|
|02、09、12|常规重叠拍复用发现候选，登记→核销→捕获，补漏仍 0.5 秒。每轮 2,048 次，重叠拍读表 1,024→512、查束 184→64，普通拍查束 120→64，均捕获 64。池边界按弹丸引用清退，线性归属比较 255→0，仍命中 1。复用束图集和粒子绑定，混合查询 3→0，仍发射 16；满表 miss 查找 1→0。均 0 B。反射、晚生子精灵、池复用、替换、失效重试和清层过。未改专用实验扫描、非池销毁或池化整个视觉对象。|
|04|按组、手、操作和模块索引回执，仍在绘制点核 body、上传序列、唯一性、材质、可绘几何。双匹配恢复旧 renderer，不吞 muzzle。每轮十万次全命中、0 B，64 路比较 64→1，703.6/696.0→169.2/174.1 ns；单束 1→1，46.2/46.3→44.8/43.6 ns。前次集成单束另有 48.6→67.5 ns，保留波动。|
|11|非电 Goop 记录末引用归还，电洪泛独立；manifest、claim 各持键快照。每轮 512 包 7,168 条日志 688,128→0 B；32 遍两类扫描 165,632/169,472→0 B，160/192 步不变，均移除 20,480。717/717，含面积、来源、缺口、延迟回放、取消、切片中变更与清层。不含首次扩容和整次原生安装。|
|13、22|分片包头读取 2→1，视图按两种精确长度复用五组数组。每轮 5,000 次 4/48 顶点交替，6,060,000–6,060,504→0 B，约 1,986/1,993→1,568/1,711 ns；固定 4 顶点 0→0 B，423.6/423.5→429.8/446.0 ns。空操作和每轮 16,000 次 196 B 编解码十轮均 0 B，320.1/334.1→345.5/347.8 ns。仓外隔离复跑旧 `f938c7ca9` 探针十轮 0 B，旧单轮 6,224 B 未复现、未定因。错版、截断、乱序、重复、过期、重入和换代负控过。静默重复状态行拼接前跳过，仍调用明细；5,000 次 6,040,000→0 B，保留变化、详细模式、错误和到期重报。|
|03、17|租约记桶号，查桶 2→1 次/包；按桶观测峰值、落空及队头年龄。原泵及时归还，不提前回收排队数组，不改 200 上限。Legacy 游戏接收 1,072 B 包 1,192→0 B，保留实际发送者、拒绝归还、换代和大厅独立所有权；UDP 端点留待目标 Mono。深度 32/33/64/96/200 仍约 0/1,224/39,168/81,408/218,688 B/批。|
|19–25|面板、掉落头标、提示、缺图、结算分别 128/80/192/48/440→0 B，保留切换语言、改键、换席和刷新。时钟/HUD 已有限制；统计内核、未到期及重复日志仍 0 B。协同缓存装备解析并去 LINQ，查库 16→4，命中/未中 1,632/1,640→0 B。恢复值票据分派/拒绝 88→0 B，权限、绑定、异常恢复过。死亡反射无高频证据，保留独立 ACK 捕获及医生快照；反射隔离空表 0 B、零扫描，未改。|

**门禁。** BuildOnly 通过（编译器 41 条警告）；Harmony DLL 2,692 对、错误/警告 0/0、既有审计例外 30。Core 初次 9/11，补角标回调夹具、恢复协同挂点类型解析作用域后 11/11。Stage1.6 清单 2,505、安装边 485、类型上下文 3,309 均缺/多 0/0；Stage6.16 两模式 981 源通过。面板顺序与实际回调、尾迹交接 255、收包对照 697 项通过。首次 Affected 753 过、3 败、58 未准入；补晨星图集、按键桩和 Steam 租约发送者检查后三项单过，按 40 个实际变更路径复跑 814 项：756 PASS / 0 FAIL / 0 TIMEOUT / 58 BLOCKED，缺失、提前跳过均 0，退出 1。R12-C 本次过，旧败保留。单跑尾迹交接通过仍非准入；旧 R4 依赖退役路径未过。#3493 仅勾六个业务子项，固定长度命中耗时未证不退化，集成项不勾。

复核入口（相对 `etg-test-lab/offline/`）：`Gameplay/test_sync_2400_raiden_reverse_beam.ps1`、`Presentation/test_meshes_discovery_dispersal.ps1` 用 `-Baseline e33f0906e` 同进程对照；`Gameplay/test_r19_a_mimicbeam.ps1 -Rounds 5`、`Diagnostics/test_receive_ui_hot_paths.ps1` 分别加/不加 `-Baseline e33f0906e`，后者另跑 `-TraceSteps`；`World/test_r8_a_goopbaseline.ps1` 加/不加 `-WorkspaceBaseline e33f0906e`。收包/UI 等 15 个稳定项共 150 轮样本全为 0 B，另四档超池突发单列。

## 2026-12-24 热路径第一波（#3486）

起点 `f938c7ca9`（compat414 / wire255）的 Affected 为 722 PASS / 14 FAIL / 60 BLOCKED，R12-C 并行失败、单跑通过，R34A 两次失败。架构一波集成后 `4ae1a66cd` 为 747 PASS / 1 FAIL / 60 BLOCKED：R12-C 活跃债务、收发及 End 重试组合判据失败，独跑一过一败。保留历史结果，不据此断定根因。

合入冷区第二波 `8d95ba4b4` 后以 `8037a883d` 为验证候选（0.415.0 / compat415 / wire255）。BuildOnly、Core 11/11、Harmony 2692 对（审计例外 30）、Stage1.6/6.16、K5、F3、到达、请求及 Q2 的 18 项负控均过。按共同基线 `091b56828` 至候选的 74 条变更选测，809 项去重：749 PASS、0 FAIL、0 超时、0 缺失，60 BLOCKED 均未准入，退出 1。R12-C 此次通过，波动另见 #3491。按本轮要求交付源码，第四项全绿条件未达；仅托管 E4，未部署、未实机、未用 WINDOW，未启动性能第二波。

- 07/08/10/18：满 128 键且未命中时按原顺序直填 List；非空瞄准线按值枚举，拾取子树按调用借还，视口独占 44 字节槽。首次容量增长、身份切换和槽占用回退不计入暖态。
- 01/05/08：只给客机同步消费的普通网格、实时 Goop 和瞄准线按精确长度借还，仍做一次 `BlockCopy`，省掉独占副本分配而非字节零复制。房主中继、Goop 回放和延期持有独立；不扩白名单、不改泵预算。瞄准线按值验序、枚举和发送；广播返回成功不代表传输层最终送达。
- 06/14/16/15：房间正负缓存与类型化字段读取；商店去闭包、复用本轮编码区，变化才生成独占日志；控制和分片分槽，试压按含头节省预算写入，原文回退与写成功才发布不变。未变日志只测预建快照、简化世界身份与水位校验、合成 NPC 正文下的编码比较内核。生产完整校验仍分配生命记录数组和操作集合；不含 Unity 采集、物理落盘或异步工作线程分配。

双进程 A/B：A 为 `8d95ba4b4`，B 为 `8037a883d`。行为与负控通过；表现 23、恢复 13、同步内包 6、世界交付 14 组稳定项（含空对照）每进程五轮均为 0 B。另 12 组交替命中逐轮 0 B，两个进程的五轮 p50、p99 中位数均未变差。变长日志等待从约 19,196–19,199 降至 4,528 B/次，逐轮 p99 范围 58.8–100.1 → 35.4–65.6 µs；商店待恢复快照从 352 降至 216 B/次，但 p99 从 0.5–0.9 增至 2.5–3.1 µs。快照、变长编码、压缩及写入不算零分配，耗时不替代实机帧时。

复核：`etg-test-lab/run_offline.ps1` 的 Core 及实际改动 Affected；微测设置 `DOTNET_TieredCompilation=0`，在各自仓外 TEMP/TMP 用 `pwsh -NoProfile` 各起两个进程，执行 `offline/Networking/test_synchronous_wire_allocations.ps1`、`offline/Networking/test_world_delivery_allocations.ps1`、`offline/Presentation/test_presentation_hot_paths.ps1`、`offline/Session/test_recovery_hot_paths.ps1`（均相对 `etg-test-lab/`）。`-Baseline <基线提交>` 读旧源；前两项去掉参数执行候选，表现附加 `-PairedHits` 交替计时，恢复可用 `-BaselineOnly` 分进程。

## 2026-12-13 四人真人反馈（20261213-1，UDP，非 Steam Sockets）

四端自报 `v0.401.0` / wire 255，按标签 `f1250307` 查源码，另对照主线 `7896dde1`。1P 为主机，2P–4P 按客机获分的 slot 1–3 标识，4P 在教堂加入。以下仅用各端自己的时钟及统计段，不据墙钟跨端对帧。只读既有日志，未用 WINDOW，N/T 不适用；未改产品、未另跑实机。七张反馈票均开放，各 0/2。

- [#2360 同层掉帧、战斗回帧](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2360)：按各端楼层描述分段，取 `TICKS window=10.0s`，去首尾各两条，比前后各五条 `frames/10` 中位数。锻造厂 2P 175.5→44.0、3P 59.3→21.1、4P 48.7→13.2 帧/秒；4P 鼠巢 46.9→56.0，不是每层都下降。4P 枪龙封门前、战中、解封后各一份 10 秒 `PROFILE`（截止 22:42:26、22:42:46、22:45:16），分别 132/261/131 帧，`rooms` 7096/46/7823 ms。先量 `TickNetworkRooms` 每帧核对已揭图房间时的 `ResolveMapTeleporter`：战斗跳过，非战斗先查层级、可能回退全场搜索，再比缓存。相位还有其他任务，未证实单函数根因；保留 #2359 休眠传送点可用性。
- [#2363 4P](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2363)：入席后 `STALL-OURS` 中 5275/5431 条首相位为 `rooms`（限频长帧样本，非全部帧）。另有 114 条有效平滑心跳，P95 1078 ms、最大 3350 ms。22:44:06 一段 UDP 待读峰值 2996014 字节，22:45:16 降至 68801 但仍低帧。应拆分本地耗时与收包积压，不能直接推断线路丢包。
- [#2365 激光](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2365)：4P 22:44:16 一段 `playerMeshes` 单帧峰值 14.115 ms，但 22:45:16 低帧段十秒合计仅 2.635 ms。该段打点还含围巾，`0x79` 也非激光专属，缺枪 ID 和开停火对照。另见 [#2366 拳赛](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2366)：本地判定，4P 22:16:08 报最慢帧 409 ms，缺逐键和个人完赛时刻，不能认定漏判。
- 同局另案：[#2361 金币](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2361) 2066 累计拒领 53 次后由主机收取，未证实同一币结算后仍可见；[#2362 鼠箱](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2362) 先入局三人已获鼠靴，4P 鼠箱只得三件套装及普通奖励，查整箱换池；[#2364 支架钥匙](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2364) 439 有转手记录，缺施效证据。

## 2026-12-12 弹幕优化三案复核（#377）

**结论：可作分批路线，不宜整批照做。** 对照 01、02（12:28 版）及 03（10:30 版）、`a31d0c17`（v0.398.0，C398/wire255）、原版调用链与 `20261211-3` 四份 v0.397.0 日志。`0x79` 容量复用已随 #2295 合入，不重复派工。以下行号按复核时主线，文件名省略 `src/EtgMultiplayer` 前缀。仅源码审查和旧日志复算，未改产品或原方案，未编译、未实机、未用 WINDOW，N/T 不适用。#377 当前进度：已勾 0/15（本轮 +0）。

### 第一批减分配（#2297）

基线 `ab59edbe`，C398/wire255 不变。环境三类包共 48 个数值写入点改用现有小端写入；同伴状态与移除仅在主机中继原地改槽；相同完整装备文本按槽去重，不改变分页、生命状态和累计掉落历史。空表仍按原节奏发送。

`tests/test_state_hot_paths.ps1` 使用实际产品成员，替身隔离 Unity、装备映射、同伴应用及网络发送。覆盖翻桌、陷阱、伤害方向、确认 ID、宝箱字段、同版本补页与状态变化、换座、重置后再次入账，以及空表、非空表、移除和错误绑定。预热后各 10,000 次，奖励箱构包相对仅分配结果数组的额外分配、重复装备入账分配、非空同伴中继分配均为 0 B；不代表整条收发链零分配。

全量 732 源编译 0 错 54 警告；Harmony 静态检查 381 组 0 错，751 个动态位置仍未解析。热写入 15/0、环境陷阱 97/0、五层旧场景缓存离线通过。另行静核六个产品文件，未重跑历史失败；未实机、未部署、未用 WINDOW。实际 GC 频率与帧时改善未测，#377 不增勾。

临时编译与专项夹具已清理 scratch，保留轻量日志。`build/environment-trap-index-20261212-183354-158` 为本轮陷阱夹具输出，清理被策略拒绝（BLOCKED），未绕过、不入库。

| 建议 | 处置 | 理由与验证重点 |
|---|---|---|
| `0x35` 装备去重 | 已实现 | 只省已入账的相同完整文本解析。`Vitals.cs:639` 缺页会沿用旧文本；`:855` 同版本仍要接补页并更新生命、状态。保留 `HostContinuation.cs:400` 恢复入账，重置或换座后重新记账。 |
| 环境包直接写数值 | 已实现 | `Environment.cs` 原 48 处 `BitConverter.GetBytes` 是 `0x7D` 28 处、`0x7C` 15 处、`0x85` 5 处，不是每份快照调用 48 次。保留 `:2951` 未对齐的 ID、`:5882` 的 2 字节 flags 与偏移 46 的 z。 |
| `0x9E/0x9F` 中继去拷贝 | 已实现 | 当前内包为独立数组，保留主机按连接改写槽号。不要据此把 `0xBF` 跨帧收件、已消费记录和延后播放队列改为借用临时数组（`AuthoredAudioDelivery.cs:369,394`、`AuthoredAudioPlayback.cs:303`）。 |
| `0x9E` 静默所有空表 | 仅持续空闲静默 | 状态与移除共享序号，转空仍需挡住迟到状态，且不能抢先作废最后一次移除。见 #2300。 |

### 光束命中小型可破坏物去重（#2298）

基线 `5639255d`，C398/wire255 不变。仅在 `BasicBeamController.HandleBeamFrame` 已进入小型可破坏物分支时，把影子和非回放客机命中的刚体加入本次原生忽略列表，不改伤害列表或跨帧缓存。直线、骨骼和矩形查询沿用原参数。保留阻挡、反射、Goop 和后方目标处理。影子在内外两处均不调用 `Break`；真实客机保留 `FindBeamTarget` 首次调用，`OnlyBrokenByCode` 仍走外层原重载。普通主机、单机和回放路径不变。

`tests/test_beam_minor_collision.ps1` 核对安装版 IL 3 项，Harmony 实际挂接替身行为 11 项通过。单障碍后有目标的客机夹具中，查询从 100 次降至 2 次，请求入口从 200 次降至 1 次；这是局部复现，不是实机包量或帧时。另经独立静核。全量 732 源编译 0 错 54 警告，Harmony 契约 381 组 0 错，751 个动态位置未解析。

另跑旧 `tests/test_compat_beam_relay.ps1` 编译失败：抽取夹具缺 `coopPastDuelActive`、`Projectile.transform`，未改旧夹具，不算中继回归通过。专项和编译 scratch 已清理，保留轻量日志。未实机、未部署、未用 WINDOW，N/T 不适用；#377 当前进度：已勾 0/15（本轮 +0）。

### 光束中继离线夹具恢复（#2299）

基线 `58699f0a`。仅候选投影从 `EtgMultiplayerCoopPastDuel.cs` 抽取 `coopPastDuelActive`；弹丸替身复用 `Component.transform`，子精灵同步子节点计数。保留原 94 项，新增决斗时原版光束转网格、普通弹丸无子节点跳过扫描和有子节点执行扫描。`tests/test_compat_beam_relay.ps1` 候选 97/97 通过；`tests/test_beam_minor_collision.ps1` 安装版 IL 3/3、替身行为 11/11 通过。未重跑历史负控，前轮编译失败记录保留。

未改产品或协议，未实机、未部署、未用 WINDOW，N/T 不适用；#377 帧时收益仍未验。中继临时目录、碰撞夹具 scratch 已清理，保留碰撞轻量日志。

### 同伴持续空闲静默（#2300）

基线 `b85f1987`，C398/wire255 不变。按可发送条目判空：初始空表和持续空闲不构包、不推进序号。最后一次移除时先发转空 `0x9E`，再发序号更高的 `0x9F`；部分移除保持原顺序。转空无配套移除时下一拍仅补一次；若恢复则改发带定义的非空包。非空仍按 0.12 秒采样、2 秒补定义。若转空及补发都丢失，迟到状态仍可能短暂恢复旧表现，不宣称可靠交付。

`tests/test_companion_idle.ps1` 抽取收发、判序与租约代码，替换网络、记录应用和 Unity 表现。基线复现移除 11 被先到的空表 12 拒绝；调整后空表 11、移除 12，两种顺序均能移除。专项 30/30，含丢首空包、定义暂不可用、换绑定、重入、19+1 分包和 1.6/15 秒边界。主客各 500 次持续空闲采样均从 500 包降为 0 包，不含转空。

热写入改用非空样本后，20,000 条记录暴露出每条 96 B 临时分配。key 和世界坐标改用现有小端写入器后，相对结果包额外分配 0 B。热写入 16/16、状态热路径通过；全量 732 源编译 0 错 54 警告，Harmony 契约 381 组 0 错，751 个动态位置未解析。独立静核无阻断。

旧悬浮姿态脚本候选姿态 186/186，整套因旧包长断言失败。分开历史与现行布局后，独立运行其形状探针，历史 49/49、现行 50/50；未重跑整套或旧拥有者总夹具。`%TEMP%/etgm-hover858-54bed3274ea64f9faa116c850a7a7764` 输出所有者检查阻塞清理，未绕过；其余本轮离线 scratch 已清，保留轻量日志。未部署、未实机、未用 WINDOW，N/T 不适用；#377 当前进度：已勾 0/15（本轮 +0）。

### 玩家弹幕发送选批（#2301）

基线 `2d571390`，C398/wire255 不变。`FlushPlayerShotProduction` 每包一趟选首，先判时间和优先级，再查条目与目标身份，保留首条索引，不再调用 `IndexOf`。End 优先，同类同到期时刻保留原遍历顺序。仍逐包重选、从首条循环合批，保留本地采样时刻、中继序号、每目标结果和每轮 12 包预算。中继终值首发成功的目标本轮即可发 End。

`tests/test_player_shot_flush.ps1 -BaselineRevision 2d571390` 抽取两版实际选批及结果处理，身份、时钟、本地编码、模型记账、封包和发送用替身。两版各 173 项通过，含 80 组混合窗口、阻塞重试、回调换代、异常及 0.75/1 秒边界。1,795 条有返回结果的发送记录（收件人、类别、条目顺序、结果）一致，抛异常路径另验。未验证真实租约替换、SDK 或线上包量。

256 条 × 3 个目标的离线窗口，普通帧 12 包，目标身份检查调用 18,924→504；结束 6 包，8,406→1,548。两组预热后调度分配均 0 B。全量 732 源编译 0 错 54 警告；Harmony 契约 381 组 0 错，751 个动态位置未解析。独立静核无阻断。scratch 已清，保留轻量日志。未实机、未部署、未用 WINDOW，N/T 不适用；检查次数不是帧时，#377 当前进度：已勾 0/15（本轮 +0）。

### 玩家弹幕中继减分配（#2302）

基线 `c9966a9e`，C398/wire255 不变。主机同步处理 `0x77/0x78` 时按连接原地改槽，不再克隆内包。结束包用固定 240 项数组在处理前整批判首见，避免缓存淘汰影响同包后续 ID。新条目共用同包来源身份，逐目标发送状态和跨帧的 52 B 记录仍独立。普通帧与结束分别保存序号和源时刻，发包时按租约重建 24 B 头，不消耗本地序号。

`tests/test_player_shot_relay.ps1` 两版各 17/17，覆盖缓冲复用、换绑定与换代、回绕、终值重放、重复和仅结束、满包淘汰及目标隔离。普通帧应用、上下文准备和 Unity 表现用替身。预热后各 1,000 包，20 条连续更新每包 1,200→112 B，240 条重复结束每包 1,184→112 B。首次入队分别为 23,016→18,728 B、222,192→169,832 B，含替身开销。仍有来源身份分配，不推算实机 GC 或帧时。

选批对照 `2d571390` 两版各 173/173，1,795 条发送结果轨迹一致。旧时钟夹具仅独立抽跑 F1、F2、F3、F5，4/4 通过，未跑整套。全量 732 源编译 0 错 54 警告；Harmony 契约 381 组 0 错，751 个动态位置未解析。独立静核无阻断。旧 `test_world_packet_ownership.ps1` 基线与候选均报 `ECall methods must be packaged into a system module`，该项仍缺证。

本轮离线 scratch 已清，保留轻量日志。未部署、未实机、未用 WINDOW，N/T 不适用。#377 当前进度：已勾 0/15（本轮 +0）。

### 世界包所有权回归与中继来源复用（#2303）

基线 `fc7cb44b`，C398/wire255 不变。旧所有权夹具在枪魂阶段 2 默认选择本机槽 0，`CoopSlotConnected` 经 `GameManager.Instance` 调用 Unity 原生查询，在离线进程报 `ECall`。改用夹具已连接的远端槽 1，先验证收到确认前两包仍在队列，再调用产品 `HandleGunSoulAck`，验证阶段 3 按原顺序释放。未改原生重置逻辑。对同一基线程序集，旧夹具复现失败，新夹具 110/110，当前候选亦 110/110。网络发送和原生效果仍为替身，不改写 #2302 的失败记录。

主机中继只读复用已登记且与当前连接匹配的来源身份；缺失或过期时只为本包重新捕获，不写回收件人表。保留处理前后身份检查及独立目标发送状态。`tests/test_player_shot_relay.ps1` 两版各 21/21，新增换代、同字段换连接对象、换句柄、未登记来源。身份匹配且条目已建时，预热后各 1,000 包，20 条连续更新和 240 条重复结束均从每包 112 B 降至 0 B。首次入队分别 18,728→18,616 B、169,832→169,720 B。仅为含普通帧应用等替身的离线夹具读数，不代表整个收发链零分配。

选批对照 `2d571390` 两版各 173/173，1,795 条发送结果轨迹一致。全量 732 源编译 0 错 54 警告，Harmony 契约 381 组 0 错，751 个动态位置未解析。独立静核无阻断。临时编译与夹具 scratch 已清，保留轻量日志。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 玩家弹幕首次入队逐目标复用（#2304）

基线 `c2084efa`，C398/wire255 不变。将 `PlayerShotProductionTarget` 中的不可变连接身份快照拆为共享 `PlayerShotRoute`，主客机在首次建目标与补录时复用已登记路由身份，每条每目标的发送、重试与退休状态仍保持独立实例；客机上下文改为持有 `hostTarget` 并复用 `PlayerShotTargetIdentityCurrent`。不改协议、玩法、发送预算和准入规则。

`tests/test_player_shot_relay.ps1` 对照 `c2084efa` 两版各 32/32，覆盖 0/1/2 收件人及换代、身份变更、退休隔离、未准入和恢复阻塞。预热后常态更新与重复结束保持 0 B；首次入队 0 收件人持平（20 条 13,016 B、240 条仅结束 102,520 B），1/2 收件人分别由 16,376→15,096 B、18,616→16,056 B 及 142,840→127,480 B、169,720→139,000 B（每目标少 64 B）。选批对照 173/173（allocated=0），世界包所有权回归 110/110。全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析），独立静核无阻断。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 玩家弹幕生产条目内联三目标槽位（#2305）

基线 `6838317f`，C398/wire255 不变。将 `PlayerShotProductionEntry.targets`（`List<PlayerShotProductionTarget>`）替换为内联 3 个有序目标引用（`target0`/`target1`/`target2`）与 `TargetCount`，保留 `PlayerShotProductionTarget` 为独立引用对象并合并两处同槽重获逻辑，三处 `foreach` 改为计数循环。不改协议、玩法、发送预算、发送时序、owner、record 与链表结构。同步适配 `PlayerShotModelTests.cs`、`PlayerShotProductionTests.cs` 与中继/选批夹具双布局对照。

`tests/test_player_shot_relay.ps1` 对照 `6838317f` 两版各 40/40，新增三目标、恢复后非排序追加、退休重获、`participantId` 变更与客户端身份对象替换。预热后常态更新与重复结束保持 0 B；首次入队六档全降：20 条更新 0/1/2 收件人由 13,016→12,536 B、15,096→13,496 B、16,056→14,456 B；240 条仅结束 0/1/2 收件人由 102,520→96,760 B、127,480→108,280 B、139,000→119,800 B（0 目标每条少 24 B，有目标每条少 80 B）。选批对照 `6838317f` 两版各 173/173，1,795 条发送轨迹一致且检查次数不增（allocated=0）；世界包所有权 110/110；协议同步 9/9。全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 玩家弹幕生产队列侵入式链表去节点化（#2306）

基线 `bc40264b`，C398/wire255 不变。将 `playerShotProductionOrder`（`LinkedList<PlayerShotProductionEntry>`）改为条目自持 `orderPrev`/`orderNext` 侵入式双向链表与头尾/游标指针，统一本地捕获与中继的尾插逻辑 `AddPlayerShotProduction`，删除游标条目时保持原推进与回绕语义。未改协议、玩法、准入、发包预算和发送时序。同步更新 `PlayerShotProductionTests.cs`（补摘链、回绕、清空与捕获失败释放断言）、`PlayerShotModelTests.cs` 与中继/选批双布局脚本。

`tests/test_player_shot_relay.ps1` 对照 `bc40264b` 两版各 40/40：预热后常态更新与重复结束保持 0 B；首次入队六档全降——20 条更新 0/1/2 收件人 12,536→11,736 B、13,496→12,696 B、14,456→13,656 B（均少 800 B）；240 条仅结束 0/1/2 收件人 96,760→87,160 B、108,280→98,680 B、119,800→110,200 B（均少 9,600 B，每条净省 40 B）。选批对照 `bc40264b` 两版各 173/173，1,795 条发送轨迹一致且检查次数不增（allocated=0）；世界包所有权 110/110；协议同步 9/9。全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。本专题至此收口（0 收件人早退会改变满队列准入与扫描序，拆冷字段/对象池复杂度收益比不佳）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 玩家弹命中音效 0xC9 编码去临时数组（#2307）

基线 `1afbc7a7`，C398/wire255 不变。`src/EtgMultiplayerAuthoredAudioPlayerImpactWire.cs` 中 6 处 `BitConverter.GetBytes` 改用现有 `ProjectileWire.WriteUInt32`/`WriteSingle` 小端写入，保留 12 B 头、72 B 记录、槽位/代次/序号/token 校验补零及非有限坐标编码后由接收端拒绝的原语义，未触碰 `0xBF`。

新增 `tests/test_player_impact_encode.ps1` 双命名空间对照 `1afbc7a7` 通过：1–15 条记录逐字节等价且交叉解码一致，`BitConverter.GetBytes` 临时数组分配次数由 `6→0`（1 条）至 `76→0`（15 条）。旧 `tests/test_cold_wire_2096.ps1` 因历史重复定义 `PacketSlice`（CS0101）编译失败，保留记录未改写。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 战斗弹幕与光束三组 Wire 编码去临时数组（#2308）

基线 `c163f968`，C398/wire255 不变。将 `EtgMultiplayerGhostShotWire.cs`（意图少 5、状态少 `3+7N`/32 条少 227、终止少 6）、`EtgMultiplayerMimicBeamWire.cs`（每分片少 13、24 分片少 312）与 `EtgMultiplayerProjectileDestroyAudioWire.cs`（每包少 5）中的 `BitConverter.GetBytes` 全部改用 `ProjectileWire` 小端直接写入，不改包长、偏移与解码逻辑；同步为 `tests/test_ghost_shot_delivery.ps1` 补齐 `ProjectileWire.cs` 编译依赖。

新增 `tests/test_combat_wire_encode.ps1` 双版本对照 `c163f968` 通过（逐字节等价、交叉解码通过且 `GetBytes` 清零）；`tests/test_r2_batch3_shards_routing_diag.ps1` 54/54 通过；旧 `tests/test_ghost_shot_delivery.ps1` 因历史夹具缺少 `scratchGhostShotFrames`/`scratchGhostShotClear` 声明编译失败，保留记录未改写。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 雕像轨迹、玩家尘土与美杜莎弹丸视觉 Wire 编码去临时数组（#2309）

基线 `e44496f0`，C398/wire255 不变。将 `EtgMultiplayerStatueTrailWire.cs`（每分片少 4、每节点少 `12+3P`、每材质名长度少 1）、`EtgMultiplayerPlayerDustWire.cs`（每包少 11）与 `EtgMultiplayerMeduziProjectileVisuals.cs`（每包少 12）中的全部 `BitConverter.GetBytes` 改用 `ProjectileWire` 小端直写，不改包长、偏移与解码逻辑；同步为三份雕像测试脚本补齐 `EtgMultiplayerProjectileWire.cs` 编译依赖。

新增 `tests/test_visual_wire_encode.ps1` 双版本对照 `e44496f0` 通过（覆盖雕像空帧/单分片/多分片/UTF-8 材质名、尘土与美杜莎 UV/Arc，逐字节等价、交叉解码通过且 `GetBytes` 清零）；`tests/test_statue_trail_wire.ps1` 56/56、`tests/test_statue_eye_wire.ps1` 13/13、协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。通用高频战斗路径 Wire 编码减分配至此阶段性收口（剩余 `ChallengeFriendlyFireWire` 与 `ActiveEffects.SendCorpseBlastFx` 属特定模式/道具场景，待实机频次证据）。本轮临时输出目录已清；未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 客机 Boss 状态收包暂存字典复用（#2310）

基线 `f40ad2ec`，C398/wire255 不变。`src/EtgMultiplayerBosses.cs` 中客机 `HandleBossState` 改为复用独立暂存字典 `incomingBossFrames`，每新包先清空、整包校验通过后才发布到 `bossFrames`，会话清理时同步清空。保留旧序号丢弃、拒包不发布半包、合法空包清展示与逐条 `BossFrame` 分配原语义；同步更新 `tests/test_boss_alive_2097.ps1` 抽取字段。

新增 `tests/test_boss_receive_2310.ps1` 对照 `f40ad2ec` 通过：预热后 4,096 包采样，0/1/3 条记录托管分配由 `327,680→0 B`（-100%）、`1,376,256→491,520 B`（-64.3%，每包少 216 B）、`2,359,296→1,474,560 B`（-37.5%，每包少 216 B）。旧 `tests/test_boss_alive_2097.ps1` 因历史夹具缺 `LogUpdatePhaseException` 替身编译失败，保留记录未改写。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 客机敌怪爆炸视图清扫复用 ID 快照（#2312）

基线 `727ea1bb`，C398/wire255 不变。`src/EtgMultiplayerEnemyExplosionVisuals.cs` 中 `TickEnemyExplosionVisuals()` 在非空帧不再每次 `new List<uint>(enemyExplosionViews.Keys)`，改为复用实例级暂存列表 `explosionViewIdsScratch`：进入时先摘除字段引用防重入污染，遍历前填充当前键快照，在 `try/finally` 中清空并归还字段；保留播放回调、异常日志与清理顺序原语义。

新增 `tests/test_explosion_views_2312.ps1` 对照 `727ea1bb` 通过（覆盖播放、重入修改、异常日志与定时清理行为，以及 4,096 轮清扫分配采样）：`views=0` 为 `0→0 B`，`views=1/16/128` 托管分配分别由 `294,912→131,072 B`（-55.6%）、`524,288→360,448 B`（-31.2%）、`2,359,296→2,195,456 B`（-6.9%），每轮稳定减少 `40 B`（4,096 轮 `-163,840 B`）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 客机底座视图清扫复用拾取物快照（#2313）

基线 `d3031f34`（源码与 `c3be8936` 一致），C398/wire255 不变。`src/EtgMultiplayerPedestal.cs` 中 `TickPedestalViews()` 每 0.35s 不再 `new List<NetPickup>(netPickupsById.Values)`，改为复用实例级暂存列表 `pedestalViewScratch`：借出期间置空防重入，在 `try/finally` 中清空并归还，异常与跨会话均不保留拾取物引用（仅保留容量）；保留原遍历顺序、游标、准入与两次尝试预算。

新增 `tests/test_pedestal_view_scratch.ps1` 对照 `c3be8936` 通过（覆盖集合突变、重入、异常、模拟会话重置与扩容，回调与游标轨迹逐项等价）：预热后 10,000 轮清扫，`entries=1/32/256` 托管分配由 `640,000→0 B`、`3,120,112→0 B`、`21,040,000→0 B`（均 -100%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 地液 Wire 浮点小端直接写入（#2314）

基线 `1bfbab38`，C398/wire255 不变。`src/EtgMultiplayerGoopWire.cs:1321–1329` 中 `WriteSingle` 改为在小端正常路径复用已有 `FloatBits` 与 `WriteUInt32` 直接写入目标缓冲区，大端及空数组/越界参数沿用原 `Array.Copy(BitConverter.GetBytes(value), ...)` 保持异常与 NaN 载荷语义；消除实时/重放（`:555–559`）与结算（`:602–606`）每条 5 个、以及单元编码（`:374`）每个 1 个临时数组分配。

新增 `tests/test_goop_float_alloc.ps1` 对照 `1bfbab38` 通过（字节等价、异常一致，4,096 轮采样）：实时/重放/结算 `ops=1` 由 `1,015,808→360,448 B`（-64.5%），`ops=7` 由 `6,029,312→1,441,792 B`（-76.1%），`ops=14` 由 `11,862,016→2,686,976 B`（-77.3%），`cell` 由 `360,448→229,376 B`（-36.4%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 原生音频投递帧坐标直写（#2315）

基线 `2fd364f4`，C398/wire255 不变。`src/EtgMultiplayerAuthoredAudioDelivery.cs:3,116–118,135–152` 中 `Encode()` 将 X/Y/Z 坐标编码由 3 次 `BitConverter.GetBytes` 改为显式布局值类型 `FloatBytes` 按本机字节序直接写入 80 字节帧头的 68–79 字节，保留非有限值拒绝规则与 Open/Ack 提前返回路径。

新增 `tests/test_authored_audio_delivery_alloc.ps1` 对照 `2fd364f4` 通过（六类帧逐字节等价、坐标边界校验与 4,096 轮采样）：Event/Position/End/Switch 各由 `950,272→557,056 B`（-41.4%，每帧少 96 B），Open/Ack 维持 `229,376 B`。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 主机战斗统计快照编码直写（#2316）

基线 `3eddf52f`，C398/wire255 不变。`src/EtgMultiplayerCombat.cs:1672,1680,1828–1879,1887,1896–1909,1931,1955–1960,1982,1997–2001,2008–2016,2020` 中快照编码将数值、小端 GUID 与短 UTF-8 改为按原生字节序直接写入缓冲，空房间槽整段 `Array.Clear`，缓存排序委托并改用减法做容量检查防溢出，超长 UTF-8 与大端 GUID 保留兼容回退；消除每记录 51 个与每包 2 个头部 `BitConverter` 临时数组。

新增 `tests/test_combat_snapshot_alloc.ps1` 对照 `3eddf52f` 通过（288 组逐字节与边界对比通过）：预分配缓冲与短串编码下，1/2/3/4 条记录由 `1,832/3,600/5,368/7,136→0 B/包`（均 -100%，不含建包缓冲与超长串回退）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 单房与压力门房间状态发包去临时列表（#2317）

基线 `20991154`，C398/wire255 不变。`src/EtgMultiplayerRooms.cs:80,781–791,800,841–858` 与 `src/EtgMultiplayerPressureDoorState.cs:70–76` 中单房状态发包改为直接传引用、双房压力门构包器直接接收 0–2 个房间，消除每次发包的临时 `List` 及底层数组；单房/压力门与周期快照分开缓存，嵌套重入独立构包并在 `finally` 还原状态，沿用顺序、去重、会话清理与 Gun Soul 独占包规则。

新增 `tests/test_rooms_state_alloc.ps1` 对照 `20991154` 通过（17 包逐字节、门控、边界、重入与异常恢复均通过）：预热后 4,096 次采样，重复/变更单房发布各由 `360,448→0 B`（-100%，每次少 88 B），双房压力门由 `589,824→229,376 B`（-61.1%，每次少 88 B）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 金币常规同步 5 类构包器直写（#2318）

基线 `d9e128c5`，C398/wire255 不变。`src/EtgMultiplayerCurrency.cs:3388–3462` 中 Spawn/Claim/Grant/Adopt/Remove 五个金币常规同步构包器改为复用现有 `StatsBytes` 值类型按原生字节序直写（`GetBytes` 由 89 处降至 59 处），保留字段偏移、包长、金额截断与独立缓冲区语义；同步更新 `tests/test_coin_wire_pose.ps1:36–37` 与 `tests/test_cross_session_coin_reset.ps1:37–40` 抽取夹具。

新增 `tests/test_coin_packet_alloc.ps1` 对照 `d9e128c5` 通过（1,260 组逐字节、边界与独立缓冲验证，每包 20,000 次采样）：Spawn `456→168 B/包`（-63.2%）、Claim `296→136 B/包`（-54.1%）、Grant `560→272 B/包`（-51.4%）、Adopt `264→136 B/包`（-48.5%）、Remove `216→120 B/包`（-44.4%）。旧 `tests/test_cross_session_coin_reset.ps1` 因历史夹具缺 `ResetPitSweepFloorState` 报 CS0103（基线已存在，保留记录未改写）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 金币基线快照去双列表与直写（#2319）

基线 `a2b333db`，C398/wire255 不变。`src/EtgMultiplayerCurrency.cs:2411–2472` 中金币基线快照构包移除两个筛选列表、逐字段 `BitConverter.GetBytes` 临时数组与二次封包复制，改用 `StatsBytes` 按原生字节序直写定宽包（`54 + 9T + 36C`），保留原筛选顺序、剩余时间处理与 namespace 语义；同步补齐 `tests/test_coin_baseline_pose.ps1:58–62` 切片依赖。

新增 `tests/test_coin_baseline_alloc.ps1` 对照 `a2b333db` 通过（8 档逐字节等价、替换账本、重入与异常恢复均通过）：`0/0` 由 `512→152 B/包`（-70.3%）、`64/64` 由 `39,624→5,616 B/包`（-85.8%）、`512/512` 由 `313,048→43,696 B/包`（-86.0%）、`4096/0` 由 `828,032→201,833 B/包`（-75.6%）、`0/4096` 由 `1,671,912→148,592 B/包`（-91.1%）；`tests/test_coin_baseline_pose.ps1` 19/19 通过。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 匕首准星同步逐帧暂存集合复用（#2320）

基线 `a81207bf`（源码与 `3d6a37ee` 一致），C398/wire255 不变。`src/EtgMultiplayerDaggerReticles.cs:45–49,159–193,260–318,355–370,392–404` 改为复用采样列表、绘制 `HashSet`、键快照列表与过期 ID 列表四组暂存集合：借出即置空防重入，`finally` 中清空归还，保留原键序、销毁顺序与编码 `ToArray()` 独立快照语义。

新增 `tests/test_dagger_reticles_alloc.ps1` 对照 `3d6a37ee` 通过（销毁顺序、重入、异常恢复与会话清理均通过）：预热后 0/1/5/10/20 条线各 4,096 轮，客机由 `393,216/950,272/1,703,936/3,112,960/5,931,008→0 B`（-100%）、主机由 `131,072/360,448/720,896/1,343,488/2,490,368→0 B`（-100%，不含 `Line`/编码/Unity 绘制）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 尸爆表现批量编码直写（#2321）

基线 `b79dc641`，C398/wire255 不变。`src/EtgMultiplayerActiveEffects.cs:2636–2637,2641–2642,2647–2650,2653–2656` 中 `SendCorpseBlastFx` 改用现有 `StatsBytes` 按原生字节序直写（负数以 `unchecked((ushort)...)` 保留 16 位位模式），消除每包 2 个、每点 4 个 `BitConverter.GetBytes` 临时数组，保留原量化、每包最多 60 点分批与偏移算法。

新增 `tests/test_corpse_blast_alloc.ps1` 对照 `b79dc641` 通过（11 档点数逐字节等价、分批边界与分配对比全过）：1/60/61/120/256 点每次发包由 `240→48 B`（-80.0%）、`8,504→760 B`（-91.1%）、`8,744→808 B`（-90.8%）、`17,008→1,520 B`（-91.1%）、`36,360→3,272 B`（-91.0%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### Baby Dragun 姿态构包值类型直写（#2322）

基线 `6f9e0926`，C398/wire255 不变。`src/EtgMultiplayerBabyDragunWire.cs:2,68–91,106–113` 中 75 ms 姿态构包改为局部显式布局值类型按 `BitConverter` 原生字节序直写，每部件消除 8 个临时数组（满包 21 部件消除 168 个），无共享缓存，保留包头、校验、调度与 `ValidRange` 非有限值拒绝语义。

新增 `tests/test_baby_dragun_pose_alloc.ps1` 对照 `6f9e0926` 通过（1–21 部件逐字节一致、越界与非有限值通过，4,096 包采样）：1 部件由 `464→208 B/包`（-55.2%）、11 部件由 `3,344→528 B/包`（-84.2%）、21 部件由 `6,224→848 B/包`（-86.4%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 金币宣告构包 BuildCoinAnnounce 直写（#2323）

基线 `2b829084`，C398/wire255 不变。`src/EtgMultiplayerCurrency.cs:3288,3291–3293,3295–3298,3309` 中 `BuildCoinAnnounce` 改为 `StatsBytes.Put16/32/64` 按原生字节序直写 38 字节载荷加 8 字节命名空间，消除 9 个 `BitConverter.GetBytes` 临时数组，保留字段偏移、独立缓冲区与令牌回绕/回退逻辑。

新增 `tests/test_coin_announce_alloc.ps1` 对照 `2b829084` 通过（逐字节等价、令牌回绕/回退、边界与独立缓冲全过）：由 `456→168 B/包`（-63.2%）；`tests/test_coin_packet_alloc.ps1` 通过。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 金币结果构包 BuildCoinResult 直写（#2324）

基线 `3aaa082c`，C398/wire255 不变。`src/EtgMultiplayerCurrency.cs:1290,1293–1294,1296–1299` 中 `BuildCoinResult` 改用 `StatsBytes` 按原生字节序直写 37 字节载荷加 8 字节命名空间，消除 7 个 `BitConverter.GetBytes` 临时数组，保留金额先转 `int` 再限幅、负累计值位模式与独立缓冲区语义。

新增 `tests/test_coin_result_alloc.ps1` 对照 `3aaa082c` 通过（8 组边界逐字节等价、独立缓冲与 4,096 次采样）：由 `392→168 B/包`（-57.1%，每包少 224 B）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 金币账本哈希 CommitContentHash 分块直写（#2325）

基线 `0e123062`，C398/wire255 不变。`src/EtgMultiplayerCurrency.cs:614–636` 中 `CommitContentHash` 改为先哈希 GUID 16 字节数组，再复用该数组分两轮（`8+8` 与 `4+8+4` 字节）通过 `StatsBytes` 按原生字节序直写，消除 5 个 `BitConverter.GetBytes` 数值数组与 32 字节拼接缓冲，保留 48 字节 FNV-1a 迭代顺序、负数位型与零哈希映射。

新增 `tests/test_coin_commit_hash_alloc.ps1` 对照 `0e123062` 通过（4,100 组哈希完全等价，100,000 次采样）：托管分配由 `25,600,000→4,000,000 B`（-84.4%，每次少 216 B）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。本文件剩余 20 处 `BitConverter.GetBytes`（`SendIncomeAck`/`WriteIncomeJournal`/`baselineIdFrom`/`BuildCoinLedger`），待实机频次采样再排期。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 金币剩余 20 处整数编码直写（#2326）

基线 `273e062c`，C398/wire255 不变。`src/EtgMultiplayerCurrency.cs:1831,1835–1838,1959–1962,2299–2300,3361,3365–3369,3371–3373`（`SendIncomeAck`/`WriteIncomeJournal`/`baselineIdFrom`/`BuildCoinLedger`）全部改用 `StatsBytes` 按原生字节序直写，`BitConverter.GetBytes` 20→0，保留负数 `unchecked((ulong)...)` 位模式与独立缓冲区语义。

新增 `tests/test_coin_remaining_alloc.ps1` 对照 `273e062c` 通过（75 组边界逐字节等价，10,000 批四路径）：`11,200,024→4,800,000 B`（-57.1%，每批少 640 B）；货币全量 5 项回归测试全过。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 挑战友伤线编码直写（#2327）

基线 `273e062c`，C398/wire255 不变。`src/EtgMultiplayerChallengeFriendlyFire.cs:75–139` 线编码改用显式布局值类型按原生字节序直写（最后一字段占 104–107），`BitConverter.GetBytes` 24→0，未触碰 `:838` 碰撞/动画或准入逻辑。

新增 `tests/test_challenge_ff_wire_alloc.ps1` 对照 `273e062c` 通过（50,000 包，覆盖负数/特殊浮点/UTF-8 255/256 截断）：`46,800,000→8,400,000 B`（`936→168 B/包`，-82.1%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### GunSoul 重置线编码直写（#2328）

基线 `273e062c`，C398/wire255 不变。`src/EtgMultiplayerGunSoulResetWire.cs:41–107` 改用显式布局值类型按原生字节序直写 56 字节头与 32 字节步载荷，`BitConverter.GetBytes` 23→0。

新增 `tests/test_gunsoul_reset_wire_alloc.ps1` 对照 `273e062c` 通过（覆盖 0/1/32/33 步、负数、NaN/Inf、截断与越界）：0/1/32 步分配由 `504→120`（-76.2%）、`888→152`（-82.9%）、`12,792→1,144 B/次`（-91.1%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 挑战房线编码直写（#2329）

基线 `273e062c`，C398/wire255 不变。`src/EtgMultiplayerChallengeRoomWire.cs:34–147` 改用显式布局值类型按原生字节序直写事件与快照，`BitConverter.GetBytes` 17→0，保留组+11 留零与上限逻辑。

新增 `tests/test_challenge_room_wire_alloc.ps1` 对照 `273e062c` 通过（15 组对照）：事件 `312→56`（-82.1%）、空快照 `104→40`（-61.5%）、单组空快照 `328→136`（-58.5%）、2/3/2 快照 `968→200`（-79.3%）、4/26/11 快照 `7,472→752 B/次`（-89.9%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 大霰弹枪线编码直写（#2330）

基线 `273e062c`，C398/wire255 不变。`src/EtgMultiplayerBigShotgunWire.cs:21–65` 改用显式布局值类型按原生字节序直写 88 字节包（写入止于 87），`BitConverter.GetBytes` 17→0，保留独立包与 GUID 数组。

新增 `tests/test_big_shotgun_wire_alloc.ps1` 对照 `273e062c` 通过（100,000 包，覆盖边界/负零/NaN/Inf）：`69,600,024→15,200,000 B`（`696→152 B/包`，-78.2%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 矿车线编码直写（#2331）

基线 `273e062c`，C398/wire255 不变。`src/EtgMultiplayerMineCart.cs:840–872,1199–1235` 改用显式布局值类型按原生字节序直写 40 字节包（最大写至 31），`BitConverter.GetBytes` 16→0，保留独立包与玩法逻辑。

新增 `tests/test_minecart_wire_alloc.ps1` 对照 `273e062c` 通过（10,890 组独立包，每类 50,000 次）：请求 `256→64`（-75.0%）、乘员/停泊空车 `224→64`（-71.4%）、旧模式空车 `160→64 B/包`（-60.0%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 神龛规则线编码直写（#2332）

基线 `1639cf57`，C398/wire255 不变。`src/EtgMultiplayerShrineRules.cs:617–714` 改用显式布局值类型按原生字节序直写三类包（32/31/51 字节），`BitConverter.GetBytes` 17→0，保留独立缓冲区与全部玩法规则。

新增 `tests/test_shrine_rules_wire_alloc.ps1` 对照 `1639cf57` 通过：Use `280→56`（-80.0%）、State `248→56`（-77.4%）、Chest `488→80 B/包`（-83.6%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 蛇怪死亡线编码直写（#2333）

基线 `1639cf57`，C398/wire255 不变。`src/EtgMultiplayerBashelliskDeathWire.cs:241–345` 改用显式布局值类型按原生字节序直写，`BitConverter.GetBytes` 16→0，保留非有限浮点拒绝与分包独立语义。

新增 `tests/test_bashellisk_death_wire_alloc.ps1` 对照 `1639cf57` 通过：14 条记录单包分配 `10,184→1,864 B`（-81.7%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 钻头房线编码直写（#2334）

基线 `1639cf57`，C398/wire255 不变。`src/EtgMultiplayerDrillRoomWire.cs:69–124` 改用显式布局值类型按原生字节序直写 80/12 字节包，`BitConverter.GetBytes` 16→0。

新增 `tests/test_drill_room_wire_alloc.ps1` 对照 `1639cf57` 通过：Build `592→144 B/包`（-75.7%）、Ack `104→40 B/包`（-61.5%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 挑战放置物线编码直写（#2335）

基线 `1639cf57`，C398/wire255 不变。`src/EtgMultiplayerChallengePlaceableWire.cs:28–84` 改用显式布局值类型按原生字节序直写每条 60 字节载荷（末 6 字节留零），`BitConverter.GetBytes` 16→0。

新增 `tests/test_challenge_placeable_wire_alloc.ps1` 对照 `1639cf57` 通过：0 条 `104→40`（-61.5%）、1 条 `608→96`（-84.2%）、19 条 `9,752→1,176 B/包`（-87.9%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 门领主场景线编码直写（#2336）

基线 `1639cf57`，C398/wire255 不变。`src/EtgMultiplayerDoorLordSceneWire.cs:91–154` 改用显式布局值类型按原生字节序直写 64 字节包（写至 59、尾 4 字节清零），`BitConverter.GetBytes` 15→0。

新增 `tests/test_door_lord_scene_wire_alloc.ps1` 对照 `1639cf57` 通过（100,000 次采样）：`568→88 B/包`（-84.5%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 锻造锤线编码直写（#2337）

基线 `1639cf57`，C398/wire255 不变。`src/EtgMultiplayerForgeHammerWire.cs:44–125` 改用显式布局值类型按原生字节序直写 `108+4n` 字节包，`BitConverter.GetBytes` 15→0，保留接收上限 64。

新增 `tests/test_forge_hammer_wire_alloc.ps1` 对照 `1639cf57` 通过：0 弹 `1,144→136`（-88.1%）、1 弹 `1,176→136`（-88.4%）、64 弹 `3,448→392`（-88.6%）、255 弹 `10,320→1,152 B/包`（-88.8%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 主动效果剩余 14 处线编码直写（#2338）

基线 `a8f2adfe`，C398/wire255 不变。`src/EtgMultiplayerActiveEffects.cs:101–122,1782–1795,3426–3443,3512–3522` 三类 28 字节包改用显式布局值类型按原生字节序直写，`BitConverter.GetBytes` 14→0。

新增 `tests/test_active_effects_remaining_wire_alloc.ps1` 对照 `a8f2adfe` 通过：请求/应答各 `216→56 B/包`（-74.1%），伤害积分 `184→56 B/包`（-69.6%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 老鼠暗门线编码直写（#2339）

基线 `a8f2adfe`，C398/wire255 不变。`src/EtgMultiplayerRatTrapdoorWire.cs:29–92` 改用显式布局值类型按原生字节序直写，`BitConverter.GetBytes` 14→0。

新增 `tests/test_rat_trapdoor_wire_alloc.ps1` 对照 `a8f2adfe` 通过：State `832→576`（-30.8%）、Dig128 `13,568→1,088`（-92.0%）、Goop `256→96`（-62.5%）、Blank `224→64`（-71.4%）、Explosion `288→64 B/包`（-77.8%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 生命周期线编码直写（#2340）

基线 `a8f2adfe`，C398/wire255 不变。`src/EtgMultiplayerLifecycle.cs:1416–1418,1606–1695` 改用显式布局值类型按原生字节序直写，`BitConverter.GetBytes` 14→0。

新增 `tests/test_lifecycle_wire_alloc.ps1` 对照 `a8f2adfe` 通过：生命周期包 `1,688→440 B/包`（-73.9%），救援脉冲写入 `64→0 B/次`（-100%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 宝箱搬运线编码直写（#2341）

基线 `a8f2adfe`，C398/wire255 不变。`src/EtgMultiplayerChestCarryWire.cs:327–343,408–411,482–499` 改用显式布局值类型按原生字节序直写，`BitConverter.GetBytes` 14→0。

新增 `tests/test_chest_carry_wire_alloc.ps1` 对照 `a8f2adfe` 通过：Carry/Remove 1 条 `248→56`（-77.4%）、4 条 `688→112`（-83.7%）；Ack 1 条 `112→48`（-57.1%）、4 条 `120→56 B/包`（-53.3%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 贝洛店主反应线编码直写（#2342）

基线 `a8f2adfe`，C398/wire255 不变。`src/EtgMultiplayerBelloReactionWire.cs:63–175` 改用显式布局值类型按原生字节序直写，`BitConverter.GetBytes` 13→0。

新增 `tests/test_bello_reaction_wire_alloc.ps1` 对照 `a8f2adfe` 通过：开火/偷窃失败各 `144→48`（-66.7%）、反应满包 `5,168→912`（-82.4%）、空包 `216→56 B/包`（-74.1%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 枪龙入场线编码直写（#2343）

基线 `a8f2adfe`，C398/wire255 不变。`src/EtgMultiplayerDragunIntroWire.cs:61–90,104–136` 改用显式布局值类型按原生字节序直写，`BitConverter.GetBytes` 13→0。

新增 `tests/test_dragun_intro_wire_alloc.ps1` 对照 `a8f2adfe` 通过：每包 17 条精灵 `9,608→1,832 B`（-80.9%）、粒子 `11,784→1,832 B`（-84.5%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 美杜莎视觉线编码直写（#2344）

基线 `56b4fe47`，C398/wire255 不变。`src/EtgMultiplayerMeduziVisuals.cs:17–60,219–227,474–485` 改用显式布局值类型按原生字节序直写，`BitConverter.GetBytes` 13→0。

新增 `tests/test_meduzi_visuals_wire_alloc.ps1` 对照 `56b4fe47` 通过：状态包 `248→56 B`（-77.4%）、事件包 `392→64 B`（-83.7%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 结算计分板线编码直写（#2345）

基线 `56b4fe47`，C398/wire255 不变。`src/EtgMultiplayerScoreboard.cs:719–816,957–962,1150` 改用显式布局值类型按原生字节序直写，`BitConverter.GetBytes` 13→0。

新增 `tests/test_scoreboard_wire_alloc.ps1` 对照 `56b4fe47` 通过：结算 `848→560 B`（-34.0%）、ACK `312→216 B`（-30.8%）、Ready `80→48 B/包`（-40.0%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 医生 NPC 线编码直写（#2346）

基线 `56b4fe47`，C398/wire255 不变。`src/EtgMultiplayerNpcDoctorWire.cs:28–82` 改用显式布局值类型按原生字节序直写 169 字节包，`BitConverter.GetBytes` 13→0。

新增 `tests/test_npc_doctor_wire_alloc.ps1` 对照 `56b4fe47` 通过（60 包逐字节对照）：5 视觉项 `1,512→200 B/包`（-86.8%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 宏伟度线编码直写（#2347）

基线 `56b4fe47`，C398/wire255 不变。`src/EtgMultiplayerMagnificence.cs:408–441,501–514` 改用显式布局值类型按原生字节序直写 44/24 字节包，`BitConverter.GetBytes` 12→0。

新增 `tests/test_magnificence_wire_alloc.ps1` 对照 `56b4fe47` 通过：状态 `392→72 B`（-81.6%）、上报 `208→48 B/包`（-76.9%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 双人过去决斗线编码直写（#2348）

基线 `56b4fe47`，C398/wire255 不变。`src/EtgMultiplayerCoopPastDuelWire.cs:272–334` 改用显式布局值类型按原生字节序直写 64 字节包，`BitConverter.GetBytes` 11→0。

新增 `tests/test_coop_past_duel_wire_alloc.ps1` 对照 `56b4fe47` 通过：`BuildHit` `440→88 B/包`（-80.0%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 拾取物线编码直写（#2349）

基线 `56b4fe47`，C398/wire255 不变。`src/EtgMultiplayerPickups.cs:640,705–768,814,930–931,1779,1859` 改用显式布局值类型按原生字节序直写，`BitConverter.GetBytes` 11→0。

新增 `tests/test_pickups_wire_alloc.ps1` 对照 `56b4fe47` 通过：消息 `280→120`（-57.1%）、控制 `80→48`（-40.0%）、认领 `144→48`（-66.7%）、楼层/回执/撤回各 `112→48 B/次`（-57.1%）。协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 方案 A 第 1 波：18 个高频线编码文件零临时数组直写（#2350）

基线 `9511495d`，C398/wire255 不变。6 路并发将 18 个文件共 154 处 `BitConverter.GetBytes` 全部替换为文件内私有 `[StructLayout(LayoutKind.Explicit)]` 原生序直写（154→0，无跨文件共享依赖）：
- W1（`TreadnaughtPresentationWire` 14→0、`World` 10→0、`StatsWire` 5→0）：每千次 `1,504,000→672,000` / `656,000→144,000` / `2,512,000→400,000 B`。
- W2（`Jammed` 11→0、`DoorLockWire` 10→0、`MovingHazardWire` 1→0）：每万次 Assign `3,120,000→560,000`、State/门 `2,160,000→560,000`、Hazard `1,920,000→640,000 B`。
- W3（`Blanks` 10→0、`HeartStorageWire` 10→0、`DaggerReticleWire` 7→0）：每万轮 `5,360,000→1,200,000` / `5,040,000→1,840,000` / `8,080,008→3,280,000 B`。
- W4（`CrestWire` 10→0、`BeholsterChargeWire` 7→0、`Session` 5→0）：每万轮 `4,480,000→1,280,000` / `7,280,000→2,560,000` / `1,600,000→0 B`。
- W5（`FoyerLobby` 10→0、`BossAssembly` 9→0、`Floors` 9→0）：每万次写入 `3,200,000→0` / `2,880,000→0` / `2,880,000→0 B`。
- W6（`NpcPersonalRewards` 9→0、`MinigameAuthorityWire` 9→0、`Identity` 8→0）：每万批写入 `2,880,000→0` / `2,880,000→0` / `2,560,000→0 B`。

新增 `tests/test_wave1_w{1..6}_wire_alloc.ps1` 全通过，协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析），`dots/dot` 6 路独立复核全部 PASS。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 方案 A 第 2 波：24 个线编码文件零临时数组直写（#2351）

基线 `dd062deb`，C398/wire255 不变。6 路并发将 24 个文件共 179 处 `BitConverter.GetBytes` 全部替换为文件内私有 `[StructLayout(LayoutKind.Explicit)]` 原生序直写（179→0，无跨文件共享依赖）：
- W1（`LordOfTheJammed` 8、`HelicopterDeathWire` 8、`ProjectileDescriptor` 8、`GullOutroWire` 6）：四路径千次合计 `14,896,000→4,944,000 B`（-66.8%）。
- W2（`PlayerBurnBurstWire` 8、`Reconnect` 8、`InstantSlowWire` 8、`GunSoulWorldRecovery` 6）：各 12,000 次 `3,840,000→768,000` / `5,376,000→2,304,000` / `3,744,000→672,000` / `1,344,000→576,000 B`。
- W3（`CompatChestReconnect` 8、`SellDelivery` 8、`TorchWire` 8、`EnemyTransmogrifyWire` 6）：900 例逐字节等价，10,000 轮合计 `14,000,000→4,400,000 B`（-68.6%）。
- W4（`GunSoulReset` 8、`BossFlagProgress` 8、`BigShotgun` 8、`BabyDragunWire` 7）：每万组 `3,760,000→1,200,000` / `3,520,000→960,000` / `3,200,000→640,000` / `10,400,000→2,400,000 B`。
- W5（`NpcBlocknerWire` 8、`AdrenalineWire` 8、`PlayerArmorDropWire` 7、`KickableWire` 7）：5 路万次合计 `12,400,000→2,800,000 B`（-77.4%）。
- W6（`GripMasterBanishWire` 7、`PressureDoorWire` 7、`BossDialogueWire` 7、`FuselierTrapsWire` 7）：万次 `2,800,000→560,000` / `2,880,000→640,000` / `3,200,000→960,000` / `2,800,000→560,000 B`。

新增 `tests/test_wave2_w{1..6}_wire_alloc.ps1` 全通过，协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析），`dots/dot` 6 路独立复核全部 PASS。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 方案 A 第 3 波：24 个线编码文件零临时数组直写（#2352）

基线 `232b292c`，C398/wire255 不变。6 路并发将 24 个文件共 118 处 `BitConverter.GetBytes` 全部替换为文件内私有 `[StructLayout(LayoutKind.Explicit)]` 原生序直写（118→0，无跨文件共享依赖）：
- W1（`CoinBaselineWire` 6、`MapTeleportWire` 6、`NpcTutorialWire` 4、`HuntProgress` 3）：每次 Coin `336→144`、Map 请求 `184→56`/裁决 `104→40`、Npc `176→48`、Hunt `168→72`/`136→40 B`。
- W2（`BossDeathView` 6、`BossMusicWire` 6、`RoomLightingWire` 4、`EnemyKillProgress` 4）：万次 `5,760,000→2,560,000` / `3,440,000→1,520,000` / `2,080,000→800,000` / `2,000,000→720,000 B`。
- W3（`EnemyExplosionWire` 7、`CheckpointTransfer` 6、`Spectres` 4、`GunSoulRecovery` 4）：4,096 次 `3,604,480→983,040` / `1,835,008→1,048,576` / `1,048,576→524,288` / `688,128→163,840 B`。
- W4（`PlayerItemPoofWire` 6、`DemonFaceWaterWire` 5、`ProjectileDescriptorWire` 4、`NpcTradeWire` 4）：千次 `272,000→80,000` / `224,000→64,000` / `168,000→40,000` / `1,960,224→1,704,000 B`。
- W5（`MeduziAnimation` 5、`CompatCustomChest` 5、`GenerationAuthority` 5、`CoopSignalState` 4）：万包 `2,080,000→480,000` / `2,320,000→720,000` / `2,480,000→880,000` / `1,760,000→480,000 B`。
- W6（`FireplaceWire` 5、`RatTheftWire` 5、`BulletKingWire` 5、`BossActorVisualWire` 5）：万次 `2,240,000→640,000` / `2,480,000→880,000` / `2,080,000→480,000` / `2,080,000→480,000 B`。

新增 `tests/test_wave3_w{1..6}_wire_alloc.ps1` 全通过，协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错（751 个动态位置未解析），`dots/dot` 6 路独立复核全部 PASS。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 方案 A 第 4 波（收官）：27 个线编码文件零临时数组直写（#2353）

基线 `3dee28cc`，C398/wire255 不变。6 路并发将最后 27 个生产线编码文件共 49 处 `BitConverter.GetBytes` 全部替换为文件内私有 `[StructLayout(LayoutKind.Explicit)]` 原生序直写（49→0，保留 `EtgMultiplayerDeathStreamWire.cs:112` 测试夹具 1 处，无跨文件共享依赖）：
- W1（`Kickable` 3、`KickableKickAudioWire` 3、`TableRage` 1、`ChallengeCircleWire` 1、`HollowPresentation` 1）：万次 `1,520,000→560,000` / `2,240,008→640,000` / `880,000→560,000 B`。
- W2（`InstantSingleVisualWire` 3、`LichCosmicWire` 3、`CoinNamespace` 1、`Restart` 1、`ReplicaParts` 1）：万次 `3,600,000→2,640,000` / `2,080,000→1,120,000` / `720,000→400,000` / `1,040,000→720,000 B`。
- W3（`VitalsEquipmentWire` 3、`DeathStreamWire` 2 生产清零 + `:112` 测试夹具保留、`RecoveryJournal` 1、`CoinBaselineTransfer` 1、`CompatPersistentVisual` 1）：万次 Vitals `960,000→0`、Death `1,040,000→400,000`、后三项 `320,000→0 B`。
- W4（`StatsEquipment` 3、`ConsumablePickupVfxWire` 3、`Names` 1、`LobbyRemoval` 1）：十万次 `9,600,016→0` / `9,600,000→0` / `3,200,000→0 B`。
- W5（`Superhot` 3、`MeduziCorpseWire` 2、`Spice` 2、`RoomLighting` 1）：万次 Superhot 主机 `1,200,000→560,000`/客机 `1,520,000→560,000`、Meduzi/Spice `1,040,000→400,000`、RoomLighting `880,000→560,000 B`。
- W6（`Clover` 2、`SellPresentation` 2、`PlayerCosmicWire` 2、`LayoutBarrier` 1）：万次 `1,040,000→400,032` / `1,200,000→560,000` / `1,360,000→720,000` / `320,000→0 B`。

新增 `tests/test_wave4_w{1..6}_wire_alloc.ps1` 全通过，协议同步 9/9，全量编译 0 错，Harmony 契约 381 组 0 错，`dots/dot` 6 路独立复核全部 PASS（128.36s）。至此 **方案 A（#2350–#2353）4 波收官**：累计清零 93 个生产文件共 500 处 `BitConverter.GetBytes`；全仓仅余 7 个白名单文件共 21 处（`CompanionsWire` 8 `ForTest`、`PlayerShotLease` 5 / `PlayerShots` 4 `AllocA1Pilot` 对照、`DeathStreamWire:112` 1 测试夹具、`GoopWire:1324` 1 大端/非法参数回退、`Protocol:891` 1 静态构造指纹、`Stats` 1 `ForTest`）。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 弹幕优化三案剩余零协议破坏项第 1 波（#2354）

基线 `69eb3559`，C398/wire255 不变。6 路并发落地 01/02/03 文档剩余 6 项零协议破坏优化：
- G1（`0xFD` `ReinforcementVfx`）：新增通道内 20Hz（50ms）稳态活跃限频（音频唤醒/集合顺序/离散态/变换与缩放/TimeScale/终态即时透传，不改共享 `IdleBroadcastCadence`），复用 `Snapshot` 与 `Record[]` 并新增 count-aware 编码；`tests/test_plan_w1_g1_reinforcement_vfx.ps1` 29/29 通过，60 帧发送 `60→4`，预热快照准备分配 `7,680→0 B`。
- G2（`0xBF` `AuthoredAudioDelivery`）：新增 `AuthoredAudioDeliveryInbox.ReceiveOwnedSequence`，对已核实独占数组的主客机收件入口跳过冗余 `Clone()`（保留 `Receive`/`ReceiveSequence`/`TryPeek` 防御语义）；`tests/test_plan_w1_g2_authored_audio_inbox.ps1` 46,353/46,353 通过，10,000 包（92B）收包+退休分配 `4,555,448→3,350,320 B`（省 `1,205,128 B` / `120.51 B/包`）。
- G3（`WrapPoseForOrigin` 逐点审计）：`EtgMultiplayerWorld.cs` 新增租借归还即时发包辅助，将 16 个文件共 17 处同步发包改用 `RentForSend`/`ReturnAfterSend`（保留 `PlayerRageFace` 跨帧包）；`tests/test_plan_w1_g3_wrap_pose_origin.ps1` 8/8 通过，10,000 次 64B 发送 `1,280,000→0 B`。
- G4（`03 §四` `PostAuthoredAudio`）：`ETGM_AUDIO_FAST` 改为启动期静态缓存（启动期生效），补齐客机隔离早退路径 `aaHookTicks`/`aaHookCalls` 统计，保留重复 actor 冲突拒判；`tests/test_plan_w1_g4_audio_hook_hotpath.ps1` 9/9 通过，100,000 次环境读取 `100,000→0`。
- G5（`03 §三` 跨层缓存清理）：换层/会话 `ClearEnemies()` 联动清理 `sleepingGunslingCacheDungeon`、`gunslingNpcCacheDungeon`、`enemyPrefabsByGuid`、`advancedDragunPrefabResolved`、`enemyTemplateCache`；`tests/test_plan_w1_g5_crossfloor_cache_cleanup.ps1` 5/5 通过。
- G6（`0x35` 分页复用 + `0x3C` 构包 scratch）：`VitalsEquipmentWire` 按槽复用精确校验后的 ASCII 分页对象，`CompatProjectileImpactVfx` 复用重入安全 48B 构包 scratch 并接入同步中继；`tests/test_plan_w1_g6_vitals_impact_alloc.ps1` 15/15 通过，万次分页 `1,360,000→0 B`、冲击构包 `720,000→0 B`。

协议同步 9/9、`test_state_hot_paths.ps1` 全通过、全量编译 0 错、Harmony 契约 381 组 0 错。`dots/dot` 独立复核 R2/R3/R4/R5/R6 PASS，R1 初审补齐变换字段比较后已核实 `AudioSequence` 即唯一单调源 ID。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 弹幕优化三案第 2 波：发包归因、同伴静止降频与衍生热路径清扫（#2355）

基线 `991b2503`，C398/wire255 不变。并发落地 5 组非协议项与首批衍生分配清扫（G1 `enemyStates` 反向索引因 `EtgMultiplayerEnemyTransmogrify.cs:253,299` 原地改写 `actor`/名册，移入敌人登记解耦波次统一处理）：
- G2（`01 §3.1` 发包归因）：`EtgMultiplayerProjectiles.cs` 与 `EtgMultiplayerPlayerShots.cs` 新增零分配发包原因计数（`sprite/velocity/drift/other/keepalive`）；`tests/test_plan_w2_g2_projectile_send_reasons.ps1` 49,152 对用例通过，50 万次额外分配 `0 B`。
- G3（`02 §2.3` 同伴静止降频）：`EtgMultiplayerCompanions.cs` 完整比对所有可发布同伴字段（含动画/可见性/悬浮枪姿态/定义字节/楼层/绑定）并防 NaN 与容量越界，静止稳态降频至 `0.35s`（远短于 `1.6s` 超时）；`tests/test_plan_w2_g3_companion_stationary_throttle.ps1` 39/39（4s 发送 `33→12`，最大间隔 `0.360s`，万次比对 `0 B`）及 `tests/test_companion_idle.ps1` 30/30 全通过。
- G4（衍生清扫 A）：`EtgMultiplayerTreadnaughtPresentation.cs` 直接填充粒子数组；`tests/test_plan_w2_g4_hot_alloc_a.ps1` 13/13，十万包（8 粒子）`34,400,000→12,000,000 B`（省 `224 B/包`）。
- G5（衍生清扫 B）：`EtgMultiplayerEnvironment.cs` 与 `EtgMultiplayerStatueTrail.cs` 复用暂存集合并直建节点数组；`tests/test_plan_w2_g5_hot_alloc_b.ps1` 5/5，万帧 `13,040,000→880,000 B`（-93.3%）。
- G6（衍生清扫 C）：`EtgMultiplayerProjectileReflection{Delivery,Messages,TransportWire}.cs` 消除 7 处冗余 `ToArray()` 与私有编码拷贝；`tests/test_plan_w2_g6_hot_alloc_c.ps1` 10/10，每 10 次编码 `9,848→5,944 B`（-39.6%）。

协议同步 9/9、全量编译 0 错、Harmony 契约 381 组 0 错。`dots/dot` 独立复核 R2/R4/R5/R6 PASS，R3 检出的楼层/NaN/容量三项已全部补齐并重验通过。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 弹幕优化三案第 3 波：C399 协议升级与 Boss 采样热路径清扫（#2356）

基线 `1bb984ed`，协议升级 `C398 → C399`（`PluginVersion = "0.399.0"`，wire255 不变；新增 `0x0A MsgPlayerPoseBatch`、`0x39 MsgEnemyHitBatch`、`0x3A MsgEnemyHitBatchAck`，就地升级 `0xC8` 同源批处理与 `0x79 StraightBeamKind=4`）：
- G1（`01 §4.1` 命中与 ACK 批处理）：`EtgMultiplayerCombat.cs` + `EtgMultiplayer{Protocol,TransportPolicy,Mod,World}.cs` 按序批处理首发/重试命中（绝不求和合并伤害）与逐条批 ACK，客机复用 24B 暂存区调用 `HandleEnemyHitAck` 完整保留 Life Orb / PunchoutStars / MasteryHiddenFloor Harmony 钩子；`tests/test_plan_w3_g1_enemy_hit_batch.ps1` 通过（8 命中 `8→1` 包、8 ACK `8→1` 包、800 次 ACK 解码 `0 B` 分配）。
- G2（`02 §2.4` `0xC8` 残影同源批处理）：`EtgMultiplayerPlayerDownwellAfterImage{Wire,}.cs` 保持 `0x24` 生命周期/销毁不变，`0xC8` 头部共享源字段并按 76B/条追加同源记录（共享字段变化或超限自动拆包，仅在编码发送成功后提交记账）；`tests/test_plan_w3_g2_downwell_batch.ps1` 12/12 通过（8 残影 `8→1` 包，内层 `1,920→772 B`，-59.8%）。
- G3（`02 §三` `0x0A` 多人姿态中继批处理）：`EtgMultiplayerSession.cs` + `EtgMultiplayerPlayerPoseBatchWire.cs` 每条独立携带 `originBinding` 并拷入自有缓冲，不共享信封源也不保留瞬态接收缓冲引用；`tests/test_plan_w3_g3_pose_batch.ps1` 通过（编解码 `3→1` 包，四人房主机远端中继 `6→3` 包）。
- G4（`01 §3.1` 纯视觉循环弹幕本地推进）：`EtgMultiplayerProjectiles.cs` 严格限定默认循环剪辑（无事件/音频/VFX、碰撞顶点不变、帧内 `spriteId` 唯一、排除友伤/过去决斗），主机抑制纯循环帧重发、客机按 `BraveTime.DeltaTime` 推进且每次 `0x30` 权威包均重锚；`tests/test_plan_w3_g4_projectile_loop_anim.ps1` 通过（60 tick 12fps 精灵触发重发 `12→0`）。
- G5（`02 §一` `0x79` 直线光束精简模型）：`EtgMultiplayerCompatBeamRelay.cs` + `EtgMultiplayerPlayerMeshes.cs` 新增 `StraightBeamKind=4`（固定 80B），仅放行已验直线无弯曲无反射光束，复杂光束回落原网格路径；`tests/test_plan_w3_g5_straight_beam_model.ps1` 通过（单矩形 `120→80 B`，-33.3%，万次解码 `0 B`）。
- G6（衍生清扫 D）：`EtgMultiplayer{BashelliskDeathSampler,BeholsterCharge,DaggerReticles,DragunIntroSampler}.cs` 复用暂存列表与定长双缓冲数组，输出字节完全一致；`tests/test_plan_w3_g6_hot_alloc_d.ps1` 通过（万帧模型分配：Bashellisk `8.24 MB→0`、Beholster `2.64 MB→0`、Dagger `0.88 MB→0`、Dragun `8.24 MB→0`）。

协议同步 9/9、全量编译 0 错、Harmony 契约 381 组 0 错（修复初版 `m_reflectedBeam` 字段名）。`dots/dot` 独立复核 R5 PASS，R1（`finally` 清队列）、R2（发送成功后提交残影记账）、R4（唯一 `spriteId` + 默认剪辑锁定 + 同 ID 权威重锚）阻断项已全部修复并重验通过；R6 核实两处生产调用方仅单帧持有 `capture.frame`，双缓冲安全。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 弹幕优化三案第 4 波：敌人名册解耦与 O(1) 索引、0x7D 逐对象终态确认、0x30 列压缩与衍生清扫 E/F（#2357）

基线 `fe125fc9`，C399/wire255 不变。并发落地 5 组跨消费者架构与衍生清扫，并完成全仓 733 个 C# 文件的第 5 波只读深审：
- G1（`03 §二` + `03 §四` 敌人定义名册解耦与 O(1) 反向索引）：`EtgMultiplayer{Mod,World,EnemyTransmogrify}.cs` 将楼层级敌人定义名册与短命 `pendingEnemySpawns` 实例化队列解耦（防 15s/512 淘汰丢定义、姿态自动恢复入队、有界轮转防队头阻塞、预制体解析后重入校验），并以引用同一性 `enemyStatesByActor` 覆盖全部写入与变形重绑站点；`tests/test_plan_w4_g1_enemy_registry_index.ps1` 通过（500 敌人万次查询比较 `2,505,000 → 10,000`，旧引用命中 `0`，512 上限/16s 过期自动恢复通过）。
- G2（`02 §2.1` `0x7D` 逐对象终态确认停发）：`EtgMultiplayerEnvironment.cs` 复用现有 40B `0x7D` 上行请求（`kind=0, status=254` 回执精确 `id/kind/revision/status`，零协议升版，受世界信封楼层/纪元/绑定与 `admissionAttempt/recovering` 保护），全员确认后停止稳态重发，新加入/重连/恢复/切层自动失效重发；`tests/test_plan_w4_g2_env_terminal_ack.ps1` 通过（40 终态对象 × 60 tick 广播 `2,400 → 40`，稳态 `0`，-98.33%）。
- G3（`01 §3.3` `0x30` 弹幕列压缩）：`EtgMultiplayerProjectileWire.cs` 移除未用分配辅助、将 `MinPackRecords` 由 `4` 降至 `2` 并要求严格缩字节；`tests/test_plan_w4_g3_projectile_wire_pack.ps1` 通过（2 条 `120 → 98 B`、3 条 `172 → 126 B`，万次混合突发内层 `2,340,000 → 2,170,000 B`，预热后发送端 GC `0 B`）。
- G4（衍生清扫 E）：`EtgMultiplayer{GullOutro,HelicopterDeath,InstantSingleVisual,ChallengeCircle}.cs` 复用暂存列表与定长数组；`tests/test_plan_w4_g4_hot_alloc_e.ps1` 通过（万帧模型分配：GullOutro `17.25 MB → 0`、HelicopterDeath `17.01 MB → 0`、InstantSingleVisual `7.23 MB → 0`、ChallengeCircle `5.93 MB → 0`）。
- G5（衍生清扫 F）：`EtgMultiplayer{ChallengeConsumers,ChallengeRooms,Companions}.cs` 复用区域/订阅者/幼龙段数组；`tests/test_plan_w4_g5_hot_alloc_f.ps1`（万帧 `4.56 MB → 0`）与 `tests/test_companion_idle.ps1`（30/30）全通过。
- G6（第 5 波全仓只读深审）：扫描 733 个源码文件，输出 6 组互斥第 5 波候选（`Projectiles` 归属者 O(1) 索引、`Combat` `HealthHaver` 索引与批包池化、`AuthoredAudioCapture` 生命周期版本化索引、`Bosses` 去字符串签名、`Environment` 脏/到期队列、`Companions` 发包定长缓冲复用）。

协议同步 9/9、同伴空闲 30/30、5 组专项测试全通过、全量编译 0 错、Harmony 契约 381 组 0 错。`dots/dot` 独立复核 R3/R4/R5 PASS；R1 检出的预制体解析重入已补齐并重验；R2 核实 `0x7D` 回执经 `MsgWorldEnvelope` 楼层/纪元/绑定门与 `admissionAttempt/recovering` 保护。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 弹幕优化衍生第 5 波：热路径 O(1) 索引、去字符串签名与定长发包复用（#2358）

基线 `92c52a02`，C399/wire255 不变。承接第 4 波全仓 733 文件深审清单，6 路并发落地 6 组互斥热路径优化：
- G1（弹幕归属 O(1) 索引）：`EtgMultiplayerProjectiles.cs` 复用 `enemyStatesByActor` 反向索引替代线性扫描（`2295–2317` 保持不动）；`tests/test_plan_w5_g1_projectile_owner_index.ps1` 通过（万次查询探测 `405,000 → 10,000`，回退比较 `0`）。
- G2（战斗 `HealthHaver` 索引与批包复用）：`EtgMultiplayerCombat.cs` 建立 `HealthHaver → EnemyState` O(1) 索引并复用有界定长外发命中/ACK 批包缓冲（重传包仍独立持有）；`tests/test_plan_w5_g2_combat_healthhaver_pool.ps1` 通过（名册遍历 `505,000 → 0`，批包缓冲分配 `440,000 → 0 B`）。
- G3（音效归属 O(1) 索引）：`EtgMultiplayerAuthoredAudioCapture.cs` 复用 `enemyStatesByActor` 与名册计数校验；`tests/test_plan_w5_g3_audio_actor_index.ps1` 通过（查询 `800,000 → 10,000`，回退比较 `0`）。
- G4（Boss 去字符串签名与缓冲缓存）：`EtgMultiplayerBosses.cs` 以零字符串有序 `(bossId, HealthHaver)` 比较替代拼接签名并缓存定长 `MsgBossState` 缓冲；`tests/test_plan_w5_g4_boss_signature_alloc.ps1` 通过（签名分配 `720,000 → 0 B`，状态包分配 `3,520,312 → 0 B`）。
- G5（环境收敛去重待发/到期队列）：`EtgMultiplayerEnvironment.cs` 以去重 `pending` 队列与 `EnvironmentDue` 调度替代稳态全量快照重建，并补齐 `environmentSweepResetGen` 防止发布期间重入切层重置越界；`tests/test_plan_w5_g5_env_due_queue.ps1`（`100,000 → 0` 空闲访问）与 `tests/test_plan_w4_g2_env_terminal_ack.ps1`（`2,400 → 40`，-98.33%）全通过。
- G6（同伴 `0x9E` 编码缓冲复用）：`EtgMultiplayerCompanions{,Wire}.cs` 引入有界线程局部定长缓冲复用；`tests/test_plan_w5_g6_companion_wire_pool.ps1`（`4,532,000 → 0 B`，82 页字节完全一致）与 `tests/test_companion_idle.ps1`（30/30）全通过。

协议同步 9/9、6 组 W5 专项 + 回归全通过、全量编译 0 错、Harmony 契约 381 组 0 错。`dots/dot` 6 路独立复核 R2/R3/R4/R6 PASS；R1 核实全仓 `enemyStatesByActor` 写入仅经 `EtgMultiplayerWorld.cs` 封装；R5 核实 `tablePushScratch.Clear()` 已在 `ClearEnvironmentState` 执行，并补齐 `environmentSweepResetGen` 重入重置保护后重验全过。未部署、未实机、未用 WINDOW，N/T 不适用。帧时和 GC 归因未验，#377 当前进度：已勾 0/15（本轮 +0）。

### 不宜直接实施的部分

- **01 §2、02 §一，纯视觉光束。** 伤害权威不等于场景交互已同步。`ShadowPlayer.cs:1907` 驱动移动回调，原版 `Gun.cs:3667` 进入光束更新；`BasicBeamController.cs:1632` 的 `OnBeamCollision` 能唤醒墙拟态（`WallMimicController.cs:224,239`），`MasteryHiddenFloor.cs:5098` 只补玩家接近。迁移前要验证远程照射由谁触发。除矩形外，骨骼束 `PhysicsEngine.cs:2053,2078,2095` 精查传空 predicate，仍传忽略列表。还应分开统计影子与本机开火：真客机 `Environment.cs:2667,5001` 会拦截破坏并申请新事务，不能连首次合法请求一起过滤。
- **01 §3，动画和调度。** 无事件的循环帧也要比较碰撞顶点和中心：友伤用 `shot.visual` 重建碰撞盒，过去决斗读 `WorldCenter`（`ChallengeFriendlyFire.cs:838`、`CoopPastDuel.cs:1278`）。#2301 已减少选首扫描；中继首发成功会改变同轮后续 End 的发送资格，不能只在轮首算一次。
- **01 §4，逐击确认和特效。** Ack 还需目标 ID 和原请求上下文。Life Orb、拳击星及伤害/击杀回调挂在两层分发入口，逐条回调要在删除 pending 前执行一次（`ActiveEffects.cs:4449`、`PunchoutStars.cs:154`、`MasteryHiddenFloor.cs:5535`）。主机每帧 8 次即时、4 次排队处理，入队不等于落伤，不能按整批提前确认。`0x3C` 按槽位和绑定拒旧序号；终结事件 10 若等 200 ms 重放结束再发，事件 11 已到则 10 被丢弃，即使已关联弹丸 ID 仍不等价（`CompatProjectileImpactVfx.cs:355`、`PlayerShotProduction.cs:417`）。
- **02 §二，增援限频。** `0xFD` 的 `AudioSequence` 还决定 `0xBF` 音效等待、播放或跳过；新快照中缺对应记录可能直接消费音效。保留音频唤醒、首个匹配快照和终态，验证音效先到与短命特效（`ReinforcementVfx.cs:162,253,275`、`AuthoredAudioPlayback.cs:473`）。
- **03 §二，延迟建体。** 客机追踪、连锁、近战只选有实体的目标，追踪看的是弹丸所在房间（`PlayerProjectileTargets.cs:156`、原版 `HomingModifier.cs:32`）。宝箱怪死亡还会触发 `OnChestBroken`，可能回血（`MasteryHiddenFloor.cs:5476`、原版 `ChestBrokenItem.cs:21`）。不要在 `enemyStates` 塞空 actor；回放超过 3 秒的旧姿态还可能导致新实体立即被清掉（`Mod.cs:5337,5823`）。先分开长期定义和待建队列，复用已有出生戳、终局补记及 GUID 原型查询。子动画暂存从 397 的 1.5 秒改为 398 的 **4 秒**；槽位表重试及 VFX 仍是 1.5 秒（`EnemyChildAnimator.cs:27`、`EnemyVfx.cs:38`）。
- **03 §三、四，内存和音效。** 保持强制 GC 停用。除原型外可追踪 `sleepingGunslingCacheDungeon`、`gunslingNpcCacheDungeon` 在换层回收点是否仍引用旧地牢；强引用不等于已证实泄漏。`AUDIO-HOOK` 还受插件 Update 内清零及汇总限制（`AllocAttribution.cs:95,210`），不能覆盖整帧；`EnemyScriptAudio.cs:243` 另有 Owner 查询。

### 日志能说明什么

- 01 表中主机 22:44:47 的 `0x20` 为 2,560 包、61 ms，单次处理最大 0.214 ms。`combatHitApplyMax=11.783` 在 21:59:52 已出现，是累计峰值，不是该 10 秒的落伤峰值（`Profiler.cs:209,1419,1509`；pid23052 第 1887、12143、12148 行）。
- `ghostParts: players` 计整个 `TickGhosts`。主机两窗 1,084.742/1,162 与 188.958/1,143，折合每帧 0.934 与 0.165 ms；前后两次 `gun=658` 只确认两个采样点，不能据此断定中间停束。`ALLOC-ATTR` 与 `PROFILE` 窗口也不同步。应先分测持束时间、查询次数和耗时，再决定是否换协议。
- 02 的 3.4 秒可复算为四端 `0x35`、`0x7D` 子包 1,967.642 + 924.441 ms，加主机纯空表窗口 521 ms。分母 64,816 ms 仅取各窗 Top 6，部分子包的父包未进榜；环境优化是写包，统计却是收包。**5.27% 不是可节省帧时或收益上界。** 同理 pid2372 在 22:45:07 窗的 `projectiles` 单帧峰值 3.936 ms，`0xC8` 子包峰值 280.399 ms；后者也不能据此认定为 GC 起因。收益须用同版本、同负载的前后对照。

## v0.388.7 五层实战后：Batch E（#2120）

基线 `1ddc5f6d`，C388/wire255/ABI5 `2026120301` 不变。五层基线实机矿洞油灯 Host 595、Client 1715 格，相差 1120；`0x11` 最高 14.5 ms、`0x4C` 21.5 ms、`0x48` 19.4 ms 是原始审查结果，不是候选耗时。Abbey 首房 `pedestal acquisition net=1` 旧超时另列 #2119，产品拾取字典仍在提交后回收。

| 路径 | 候选行为 |
|---|---|
| 矿洞油灯 | 客机触发器不落油、不点燃；本地弹上报。主机按碰撞前亮灯状态发火花、在刚体底部落油、按原生半径点燃，再按水/火/普通弹判灯态。重复事务不重复生效。 |
| `0x11` / `0x13` | Boss 灯按 Dungeon 登记并匹配房间；死亡不查整场景。刷怪已有副本即时刷新，新建按首次到达顺序每帧最多一个。 |
| `0xB5` | 已接纳视觉移到 tick，保留房间、时效、终止校验。按 GUID 复用存活原型、按实例缓存安全判定。 |
| 环境 / `0x35` | 通用 `Break`/`Flip` 重放由 tick 每帧最多执行两项；不是所有 `0x7D` 子类都移出收包。Vitals 先完整校验，再原地更新各槽，畸形后项不会泄漏前项变化。环境状态为 `0x7D`，`0x2C` 是敌怪血量；没有改包号。 |
| `0x48` / `0x4C` | 复用解包记录，Goop 操作队列每帧最多 56 条（两个 live 包加两个 replay 包各 14 条），遇首个冷管理器或原生异常让帧；楼层重置清队列。客机跳过逐格复制观测，保留嵌套深度。定义表按内容区分同名定义。 |

离线记录：Torch 110/0（含原生 IL 次序、影子弹去重、Harmony 拦截和水火状态）；Boss 灯 31/0；刷怪位置 70/0；敌怪死亡 156/0；爆炸生命周期 150/0；环境终态 61/0；装备快照 58/0；收包 729/0；源因果正控 209/0、11 个负控均被拒绝。原生 Goop IL 431/0、电化恢复 565/0、原生几何生命周期 147/0、移除顺序 110/0。未用 WINDOW。

**PR #2121 复审候选**：远端光束用既有 `DamageTypes` 的位 30 区分来源，不改包长。水光束熄灯不喷油、不点油、不发火花；火光束复燃后再照不刷请求。实体弹保留原生副作用。冷原型在建体前收到非静默移除，客机在创建预算内解析原型，按出生时房间序号和真实清敌资格记账；超时、容量驱逐及变形静默退役不算击杀。离线油灯 125/0、12 个负控全部检出；刷怪与清敌 110/0，含同房连续两波。旧候选的光束误喷和冷出生漏见证结论保留，不作实机通过。

Goop 接收 FIFO 限 512 项，溢出丢最旧项并请求基线。安装后剪掉切点及以前的操作、保持尾部次序；先判重复再判过期，只有确实填洞才结算，安装后的尾部请求独立保存至传输接受。定向覆盖 `102→101` 正常/过期、阻塞后重试，热路径 88/0、尾部重试 70/0、捕获 90/0；定义 73/0（含单次友伤遇冷/失效命名缓存），友伤 139/0，收包 729/0。卖坑现场跳到阶段 3 仅在主机确实经过爆炸阶段时补播一次；重连终态或原生中断不补播，专项 16/0。旧卖坑综合夹具因拾取接口变更未编译，不以专项替代。复审候选 C# 5、发行 18/18；Cecil 对照 23 个 Goop 方法无新增反射/装箱。未用 WINDOW，油格数、Boss 死亡帧耗、收包尖峰和双端 Abbey 未复测。

旧 Goop ops 饱和缺口（1 项）和无因果挂钩模型（3 项）仍失败；绑定旧 wire 140 的修复收敛/房间守卫、旧拒绝安装和 tail-retry 夹具不是现版绿灯。不以源码、编译或发行套件代替这些判据。

候选 C# 5 构建、发行清单 18/18。定义缓存以场景 tick 预热，缺定义限频重建索引，同帧复用已校验的定义；FIFO 使用游戏缩放时钟扣除有限创建的排队寿命，暂停不老化。Goop 热路径 74/0、单元捕获 87/0、限时矩形 34/0、自定义定义 56/0。对照五层实机 DLL 的 23 个方法：定义/解包无装箱，收包及调用组仍有 17 处装箱和 2 处元数据调用，捕获组 5 处装箱，均无新增；不宣称整个程序集零装箱。每帧一次冷创建限于操作队列，独立基线安装不在该计数内。

## v0.388.6 后定向性能优化

基线 `dc0c55a0`，C388/wire255/ABI5 `2026120301`。#2111 Batch A 将常规战斗房的 Boss 和预警采样限制到已登记的候选，音频所有者按实体 ID 查找；敌怪视口、形态适配器和子动画复用解析结果。尸体补认领按 10 Hz，原生认领与死亡本体位置保留原时机。`tools/build_and_verify.ps1` 调用 C# 5 编译及发行清单的 18 套离线测试。双端 CPU、Wwise 与像素表现待用户复测，未用 WINDOW。

#2112 Batch B 在死亡终包和描述符到达时关碰撞，重表现排到 `Update`，楼层预热普通及调色板尸体 shader。合包分别记录子包耗时和最慢 opcode；环境索引缺失移交既有重放队列，零延迟换弹弹壳从下一帧开始生成。`pumpHardStop` 只计确认仍有积压的停泵，Sockets ABI 5 可见托管暂存数量，SDK 内未取出的数量未知。

两批各自编译 0 错误、核心 18/18。定向检查包括 A 音频 504/0、可见性 71/0、身体运动 534/0、Goop 移除 145/0；B 死亡 156/0、尸体时间线 180/0、收包 729/0、环境终态 57/0、换弹 58/0、队列 63/0。既有辅助夹具的失败保留，包括音频风暴重复测试桩、弹丸运动缺常量、Goop 热路径缺委托、Treadnaught 历史五项失败。双端尖峰、`terminalToCollisionOffMs < 0.1ms` 与性能改善待实机，未部署。

用户验收 A/B：两份独立 Review 均为 PASS WITH MINOR NOTES。种子 892748981，第一层，双端 3,120 帧。主机稳态 10 秒 plugin 917→518 ms，combat 296→85 ms，bossPresentation 176.6→15.9 ms，telegraphs 77.5→32.6 ms，ghosts 279→150 ms，ghostParts.enemies 191.6→79.6 ms。客机战斗期 ≥2 ms 的慢包 18→1，仅剩 0x21 的 2.86 ms；五个 10 秒窗口均未超过 22.0 ms，p99 19.45→17.81 ms。音频采集 ready/256/1074/818/0，日志无异常。Treadnaught 五项失败可追溯到 `c2c03cf7`。同步关碰撞逻辑已复核，默认日志无亚毫秒读数。

#2115 Batch C 将弹丸打包、房主弹丸记录、玩家网格采样及玩家、敌怪、尸体、房间和拾取同步的临时缓冲改为复用。玩家射击按收件人保留上一批内容的独立缓冲，有效长度决定编码边界。Boss 终局后忽略旧唤醒位；清敌和返回大厅都释放房间缓存。离线同长度覆盖 109/0，敌怪快照 20,000 次、各组弹丸写包及池租用 4,000 次预热后分配均为 0 B。C 的实际 `modKB/f` 待同条件双端复测。

| 新借用消息 | 接收缓冲归属 |
|---|---|
| `0x21` 命中确认、`0x7B` 视口 | 当场读取标量，视口对象归 peer 所有。 |
| `0x8B` 状态、`0xD4` 形态、`0xC3` 附属部件 | 接收与待应用项保存解码记录。 |
| `0xD1` VFX、`0xD2` 子动画器、`0xC4` 子动画、`0x1D` 命名子动画、`0xC6` 子姿态 | 播放、排队或重试使用解码结果。 |
| `0x78` 射击终点 | 客机读取实体 ID；主机转发时获取独立副本。 |
| `0x7D` 环境状态和请求 | 客机重放、主机普通请求及 NPC 私有奖励请求在入队时复制。 |

`0x13` 刷怪定义继续使用自有数组。枪魂重置队列在保存广播内包时复制；合包器将有效字节复制到自己的存储。上述结果未使用 WINDOW。

#2116 Batch D 使用 Publicized 程序集，直接访问 Goop 的单元字典、嵌套数据和五个原生增删、点燃、标脏和清除方法。主机/客机基线快照、因果校验和同格替换使用强类型记录。敌怪染色、眩晕和狼减益直接读字段；副本尸体登记时缓存碎片组件；弹丸拖尾直接读写停止位。`tools/build_and_verify.ps1` 在 C、D 各自返回编译成功、18/18；协议 C388/wire255/ABI5 `2026120301`。正式插件未部署。

`tests/test_publicized_hotpaths.ps1` 对最终 DLL 扫描 32 个 Goop 适配器方法、10 个 Goop 调用方法，以及敌怪状态 1、尸体 2、弹丸 2 个方法。五组 `reflect_ops=0`、`IDictionary_ops=0`、`IntVector2_box=0`，五个原生方法的直接调用齐全。另计 2 次诊断或 Harmony 分派所需的元数据名称读取。原生 IL 专项 431/0。Goop 热路径 49/0、标脏 47/0、电化与快照游标 565/0、移除顺序 110/0、捕获 87/0、变异 10022/0、重放时钟 26/0、带原生几何的移除与生命周期 147/0；基线预算通过且检出八个负控。刷新、轻量读取、标脏各 4096 次的预热后分配为 0 B。

S3 汇总的 `P301_install_withheld_on_dropped_cell` 和 `R1_claim_lifecycle` 在 `4edb1064` 和最终候选均失败；无因果钩子的交错诊断模型有三项失败。以上保留。C+D 游戏内 CPU、`ALLOC-ATTR` 分段与整帧 GC 仍待用户最终双端复测。

## #2105 下水道卡顿与同类缺陷

开发基线 `2957d096`，分支 `fix/sewer-world-stall-and-goop-forceclear`，留给用户审核；不更改 `PluginVersion`，未发布 `v0.388.5`。C# 5、compat 388、wire 255、原生桥 ABI 5 / `2026112704`。以下压力数据是离线真实产品方法配测试替身，不是 Steam 或下水道 RTT 实测。

历史输入为 `C:/workbase/真实实机日志/20261202-1` 的三份 `v0.388.3` 日志；楼层一致（`tt_sewer`、`gen=2`、同种子、27 房）。按端从本机就绪截到离会，不做跨端时钟配对。主机／客机 1／客机 2 窗长分别为 273.836／267.873／268.484 秒；窗口内首末累计帧计数之间，超过 100 ms 的帧分别为 8/44,460、1,176/7,247、1,012/9,022。完全落在该层的滚动 P99 中位数分别为 8.67、144.70、126.74 ms。主机日志 `etgm_pid26408.log:1785`、两客机 `etgm_pid11876.log:3269` 和 `etgm_pid9048.log:3252` 是各自就绪边界。上述日志没有逐帧归因，也不是本次候选的 1.5 层重跑。

| 批次 | `src/EtgMultiplayer` 文件（省略公共前缀和扩展名） | 行为和实测 |
|---|---|---|
| 1 液体 | `Goop`、`GoopNativeAdapter` | 仅对有效液体操作发包，保留点火改寿命、冰冻续时和有效电击种子；Line 包含的 Circle 不重复入队。30 万次空池变换入队为 0；清除存在格正常发布，缺适配器保留权威操作。超过 4,096 个同时活跃刷新键不再整表清空。 |
| 2 隐藏房查找 | `EnvironmentExtraTrapCache`、`MasteryHiddenFloor`、`HiddenFloorSceneCache`、`MineCart`、`EnvironmentColumns`、`MeduziVisuals` | 切层清场景引用，缓存包含 inactive；客机可找到沉睡对象但不负责唤醒。20 秒、1,200 帧、4,096 个组件：基线全局查找 10,800 次，候选全局 0 次、场景遍历 10 次；代理分配 588,808 → 243,432 B。素材 fallback 与场景对象分开，不把 prefab 当成房间对象。 |
| 3 重放 | `Shrines`、`ShrineTransactions`、`Environment`、`AuthoredAudioPlayback` | 神龛失配的发现调用 48,000 → 396、12,384,000 → 102,168 B；音频注册尝试 48,000 → 51，同帧最多 8 → 1 次，38,304,000 → 323,496 B。过期的一次性声音和仍需还原的持续状态分开处理。普通环境重试可到达退出条件；后续权威快照可重启冷却后的未完成状态。柱子等终态低频保留；掀桌按快照轮转，不让前八条饿死队尾。 |
| 4 广播 | `Torch`、`Kickable`、`Environment` | 60 秒单对象空闲火把 80 → 5 包，保留丢首包、迟到和客机 Beam 纠偏；未动木桶 80 → 0 包。400 个破坏终态的离线 37.1 秒候选样本共 3,600 包，单帧峰值 6；丢弃最初 2 秒后仍收到全部 400 个。已由木桶专线保存的破坏不重复走通用补发。 |
| 5 资源与队列 | `DoorLordScene`、`BabyDragun`、`RocketSync`、`PastScene`、`PastSceneVisual`、`SceneAssetCache`、`RatBossRooms`、`NpcJailRecovery`、`GunSoulRecovery`、`DoorLock`、`Vitals`、`Pickups`、`HeartStorage`、`ProjectileReflectionNative`、`Mod` | 60 万次预热后资源查询，无全局扫描、0 B；32 条待处理拾取、4,096 轮 drain，2,359,296 → 0 B。联系不到主机时不伪造命中、收益或取心成功。存心请求 5 秒退出热队列，未结原生支取仍扣住可用余额；同事务号有限补投，迟到 ACK 核销。 |

扩展核查扫描了 `src/` 的对象发现、广播、队列写入与循环，原始命中数包含冷路径、方法声明与注释，不能作为缺陷数。`ForgeHammer`、`RoomLighting`、`ChallengeRooms` 的 60 秒空闲包分别为 1,200 → 0、结束后 480 → 3、非挑战主客各 240 → 0；`Reconnect`、`ChallengeFriendlyFire` 和 `FuselierTraps`、`MeduziBodyAnimation`、`LichCosmic` 的等待/失配路径另作了范围检查。`Currency` 80 枚金币三轮仍为 96 份补发，覆盖从 32 枚提高到全部 80 枚；`PlayerBurnBurst` 的背压目标 240 次轮询仅再试 8 次，其他目标正常交付。`GhostExploration` 的可见性切换、`WorldLoot` 的新开密室地面拾取去重、折叠桌原生调用前后的物体集合差集均保留：只缓存旧对象会漏掉刚生成物或改变视觉/物品身份。未调整经济距离判据、协议布局或原生导出。

十个指定入口按题述顺序：Sewer 27、Major Alive 12（静态）、Trap Index 94（另 61 组 Harmony 参数）、Floor5 134、12/01 回归 32、个人掉币 42、版本角标 42、Simple Packet Range 60 种 opcode / 87,173 次差分 / 245,760 次校验 0 B、Packet Range 123、State Frame Coalesce 535。Simple Packet Range 不提供独立断言总数，不把 opcode 数冒充 checks。专项与旧夹具使用独立 PowerShell 7 进程，按真实报告计数；变异负控的预期失败与候选失败区分记录。

| 额外执行的离线检查 | 候选结果（未特别注明者为 checks，通过/失败） |
|---|---|
| Goop | 新专项 10,022/0，含 30 万次空变换、3 万次非捕获 Add；原 CellCapture 87/0、TimedRect 34/0、ReplayTiming 26/0；游戏程序集 IL 431/0；4,096 次字段读 0 B。旧 RemoveOrder 的运行时 Harmony 边界未独立验收，不将静态结果计为通过。 |
| 隐藏楼层、神龛、音频与 Boss | 隐藏楼层压力和旧缓存夹具通过（不输出 checks）；Mastery 147 条 PASS 输出；Column 136/0，Fireplace 134/0，Meduzi Pending 135/0；神龛 225/0、音频 496/0、Fuselier 74/0 与 99/0、Meduzi 动画 220/0、Lich 27/0。 |
| 环境、道具与挑战 | 预算 13/0，环境终态 52/0，Major HP 静态 16/0；TableRage 64/0 且 5/5 负控检出；火把 87/0（5/5 变异）、木桶 197/0（23/23）、铁锤 67/0（5/5）、挑战房 121/0、友伤 139/0、暗房集成 32/0、暗房 wire 100/0。暗房传输 26 项通过但脚本最后所有者检查拒绝清理，保留 `BLOCKED`。 |
| 场景、门与恢复 | 场景资源 45/0；DoorLord 产品 34/0、wire 227/0；BabyDragun 39/0 与 46/0；Past wire/visual/bursts 277/0、36/0、71/0；Rat 19/0；GunSoul 41/0 与 91/0；Reconnect 34/0 与 45/0；门 368/0、敌人出生 57/0。 |
| 交易、队列与扩展 | 生命周期 49/0；心转换 14/0、取心事务产品成员 52/0；旧 #887 CLR 77/0 后脚本被所有者清理门禁阻断。反射授权 12/0、生命周期 10/0、传输 89/0；拾取重置 8/0、出售 77/0、资格 317/0、获取 90/0；金币认领 96/0、烧伤管线 19/0、wire 39/0；新增补发公平性与背压 17/0。 |

扩展中试过给 13 类道具模板一律加空目录缓存；晚到 200 ms 的弹药架模板在冷却窗内会被误报 `Applied` 而不生成。该额外改动已撤回。保留现有模板查询与原生行为，未把这个失败方案计入收益。木桶专线首份和两次快补全丢时，下一次终态补发约为 12 秒加轮转延迟，并非即时收敛。

**拾取容量与原生副作用复核。** `Pickups`、`WorldLoot`、`RecoveryJournal`、`Session`、`SellPresentation` 和 `HeartStorageDrops` 不改包格式或日志格式。1,024 笔暂不能发放的结果保留到持久 ACK，第 1,025 笔在腾位后只发放一次；同身份 2,048 次拒绝占 512 个回执槽，局内最多 64 个身份。当前客户端不让未决操作滑出窗口。旧版客户端跨窗或已确认的存档回滚，原包不能重建未知裁决；不凭空创建物品或回复未确认的成功。普通主动／被迫丢弃在 256 笔托管额度用尽时仍走完原生动作，超额物体留在本地、不占网络托管，不承诺它在重连后恢复。首份及两次撤回全丢仍可能留下主机副本，这是原协议的已知边界。极端满额时个人物品补发仍会逐帧检查待分配的模板，其诊断计数不是实际已生成件数。

`test_pickup_pending_2105` 普通 55/0，启用原生分支和实际 Harmony 后 67/0；先前错误的容量门在同组失败 9 项（蓄力枪先从库存移除，强制腾格须让原生循环取得进展）。`test_npc_jail_key` 的 22 个用例 101/0。心箱原生事务最终 61/0，早一版容量候选 59/61：主机已扣款但拒绝共享掉落，恢复失败时旧版让地上的心提前可碰撞；真实拾取方法配合模拟碰撞/销毁，一次扣半心能回 1.0。修订版仍冻结托管原物，最终仅回 0.5；历史对照仍精确检出 26 项预期失败。`r8-transport-goop-remove-lifetime.ps1 -NativeGeometry` 在最终组合实际挂 Harmony 后 128/0；这是 CLR 上的因果验收，不是 Unity 原生像素验收，旧 `RemoveOrder` 入口本身未解除限制。

**最终实机（本机 UDP）。** 从 `2957d096` 单独编译，基线 `build/real-play-2105-base2957-000839`；分支产品 `5228d402`，候选 `build/real-play-2105-final-001818`。两次都使用种子 892748981、`Castle_Easy_Bulletman_Dance_002`、60 FPS、800×450 和 `PerfCounters`。基线／候选均 `RECORDED`、双端各 3,120 帧、无效负载帧 0、异常 0。候选 3 个活跃敌人，两端敌弹非空 2,782 / 2,772 帧，窗口并排 `passed=true`。四份主机加四份客机日志逐一检索 `Exception:` 皆为 0；退出码 0，`EtG.exe` 残留 0。正式存档根目录前后 14 个文件名称、长度和 UTC 修改时间一致；`nativeStorageIsolationVerified=false`，按用户豁免，仅在测试运行目录加载。未用 WINDOW 配对。早一轮 `real-play-2105-integration-232756` 客机启动心跳超时，保留失败记录。

| 同条件基线 → 最终候选 | 主机 | 客机 |
|---|---|---|
| mod / pre / mid，KB/f | 11.68 / 2.44 / 8.56 → 10.05 / 2.28 / 7.03 | 8.15 / 4.03 / 3.40 → 7.45 / 3.72 / 3.02 |
| tail / session / net，ms/f | .1088 / .1857 / .1785 → .0673 / .1619 / .1379 | .0371 / .1734 / .2068 → .0328 / .1604 / .1737 |
| vitals / telegraphs / bossPresentation，ms/f | .0985 / .2083 / .4961 → .0875 / .1727 / .4012 | 缺 / .0547 / .0694 → .0299（仅 1/4 窗）/ .0490 / .0655 |

`ALLOC-ATTR` 是正净堆变化，不是逐次分配；`PROFILE` 缺窗不作零。没有重测三人下水道的 2,878 ms RTT，不从普通房结果推断该值。最终 BuildOnly 0 错误、48 警告；十个指定入口均退出 0。离线门禁和双开记录位于 `%TEMP%/etgm-2105-main-validation`。清理本轮预编译目录 `%TEMP%/etgm-2105-probe-dbad8462269448b8a7630142a9dd527a` 及该验证目录下的基线构建 `base-2957-79b007cd08224830a6811c18291f1dcb` 时，命令被执行策略拒绝，未绕过，两者保留。工作区无测试部署；本地候选留用户审核，不合并、关票或发布。

## 2026-12-02 五场实机基线与非弹幕卡顿（#2095–#2097）

### Batch 3 场景、Boss 与音频（#2097）

基线 `db9d91da`。保留 C388/wire255/ABI5 `2026112704`。下表是生产代码夹具的离线对照；搜索与音频端点用替身，耗时不代表原生一帧。

| 负载 | 基线 | Batch 3 |
|---|---:|---:|
| `0xF5` 静态过去场景，发包 / 重新编码分片 / 分配 | 4,320 / 4,320 / 22,576,104 B | 2,160 / 144 / 683,096 B |
| `0xF5` 低变，发包 / 重新编码分片 / 分配 | 4,416 / 4,416 / 23,165,200 B | 2,256 / 240 / 774,312 B |
| `0xF5` 1,200 帧解码分配 | 12,284,800 B | 7,363,200 B |
| 陷阱冷 miss；30,000 次 miss 的扫描 / 分配 / 耗时 | 7 次全局；60,017 / 5,280,952 B / 1,941.46 ms | 1 次楼层；10 / 0 B / 39.39 ms |
| 30,000 次邻位 miss，误绑 / 分配 | 30,000 / 2,640,000 B | 0 / 0 B |
| Forge 100 轮等待就绪，扫描 / 等待期分配 / 耗时 | 102,600 / 3,279,200 B / 43.90 ms | 200 / 0 B / 19.80 ms |
| 无 Boss，256 只小怪 × 4,000 tick：小怪访问 / 空包 / 分配 | 4,096,000 / 4,000 / 292,920 B | 0 / 0 / 0 B |
| `0xAD` 20,000 次静态或低变采样：包数 / 分配 | 60,000 / 348,160,000 B | 6,000 / 4,976,000 B |
| `0xAD` 36,000 接收分片分配 | 45,024,000 B | 28,320,000 B |
| 三端音频同帧四次投递：`0xBF` / `0xC0` / 分配 / 五轮中位 | 6,144 / 24,576 / 29.16 MiB / 120.0 ms | 6,144 / 6,144 / 17.15 MiB / 55.4 ms |

`0xF5` 保留原有活跃采样节奏，复用静态编码；验证同一 Mesh/Material 原地变化 150 ms 后恢复，以及缓存 Fog 在销毁后跳过。陷阱共享刷索引，精确命中十万次双方均 0 B，单次计时 15.31 → 18.07 ms。热 miss 不误触发邻位；每次真实复扫后仍保留旧的近邻兼容回退。保留 61 个 Harmony 前缀参数和伤害归属，记录实际 ACK 状态，失配的 Busy 事务在 5 秒内按缓存节奏留队。最后只 Boss 退场仍补三次 `0x70` 空表；前两份 UDP 测试包在发送后被丢弃，第三份在 203 ms 模拟时钟清血条，随后恢复静默。`0xAD` 的静态 / 低变完整编码 20,000 → 0 / 500，保留分片补发和退场序列。音频首次 ACK 不延迟，重复 ACK 改为按端点、流、序号和帧去重，3,072 次清理分配 98,304 → 0 B；换代累计 ACK 跟踪 #2101。

全量编译 0 错误、48 警告，七项指定回归分别通过 535、32、25、10、12、62、1,455。新增 PastScene 压测含 9 项恢复、原生调用替身回归 71 项；陷阱 94，全部 61 个前缀参数校验通过，Floor5 134、Forge 40、兼容道具 104；Boss 生命周期及 UDP 终态专项通过，`0xAD` 重放 1,252；音频 496 + 风暴 25，日志指标工具 7。旧 BossChildren Wire 核心断言及负控通过，脚本末尾旧 ACL 所有者检查阻止清理，原样保留。旧 Owner/Outcome、BossBar 和 Hanging 历史投影的基线失败不计通过。没有绕过旧 SHA256 清理入口，因此保留受保护的本地输出。

最终 `build/real-play-b3-final-ack-184109` 与 Batch 2 同种子、同首层原生战斗房 `Castle_Easy_Bulletman_Dance_002`，两端各 3,120 帧，负载异常帧 0，敌弹非空 2,619 / 2,612 帧，产品、引擎和探针异常两端各 0。初轮候选 `build/real-play-b3-final-183052` 虽进房采完，两端各有 2 条异常记录（同一 Harmony 绑参错误在产品和引擎各记一次），不计通过；恢复参数后中间轮已双端零异常，最终含 ACK 修复重跑。仅隔离运行目录加载候选 DLL；按 12 月 2 日存档豁免，`nativeStorageIsolationVerified=false`，与开跑前比对正式存档根目录 14 个文件的名称、长度、修改时间无变化，退出后 EtG 进程为 0。未用 WINDOW。

| Batch 2 → Batch 3 | 主机 | 客机 |
|---|---|---|
| mod / pre / mid，KB/f | 11.90 / 2.40 / 8.80 → 11.28 / 2.25 / 8.35 | 8.12 / 4.20 / 3.23 → 8.27 / 4.25 / 3.32 |
| tail / session / net，ms/f | .0824 / .1497 / .1441 → .0744 / .1438 / .1255 | .0327 / .1542 / .1703 → .0349 / .1522 / .1833 |
| vitals / telegraphs / bossPresentation，ms/f | .0845 / .1604 / .4304 → .0756 / .1482 / .3490 | .0282（1 窗）/ .0465 / .0638 → 缺 / .0489 / .0618 |

`ALLOC-ATTR` 是正净堆变化，不等于逐分配计数；`PROFILE` 只统计记录到的窗口，未上榜不是零。普通房双开验联机回归，不代过去场景、Boss 重负载、Forge 或真实跨机 Steam 的专项实机。复算：`tools/analyze_batch_play_probe.py build/real-play-b3-final-ack-184109 build/real-play-b2-final-175750`。

### Batch 2 传输与空闲广播（#2096）

`1c40238f` 为本批基线。下表来自本机离线 CLR 或假 Steam SDK 边界实测。满槽测试的 32 槽在 ABI 5 的 64 槽上限内。按实际参数查询连接信息时，生成 DTO 的封送另见 #2099。

| 负载 | 基线 | Batch 2 |
|---|---:|---:|
| 1,136 种长度，30 万次租用与回收 | 186,955,808 B，14.05 M 次/s | 0 B，17.31 M 次/s |
| 12 万包，Steam 成员与身份查询 / 发布名册 | 3,600 / 120,000 | 51 / 1 |
| 4,096 包，满槽原生接收调用 | 512 | 128 |
| 120 帧 3,840 个 Steam 包，双栈 UDP 空读 | 2,040 | 120 |
| 10 万次同步信封写入 | 19,200,000 B，6.49 ms | 0 B，5.22 ms |
| 120 秒无人持有，增援特效 / 超热表 | 7,200 / 14,400 包 | 60 / 120 包 |
| 同条件，血围巾 / 反射查询 | 3,846 / 600 包 | 120 / 0 包 |

收包池压测从预热后开始计量。双栈夹具包含首次 LAN 入站。跨帧排队的 16 份旧包与相邻的 2,048 份新包共享一次额外原生归属查询。`0x2C` 保留子包各自的有效范围，同步发送在调用期间独占信封缓冲，延期处理保留实际长度和租约归属。配套脚本见 `tests/test_receive_pool.ps1`、`tests/test_batch2_2096_steam.ps1`、`tests/test_batch2_envelope_send.ps1`、`tests/test_batch2_idle_broadcasts.ps1`、`tests/test_receive_fairness.ps1 -QueueAudit`。

对候选 DLL 普查 226 个世界信封 opcode，未覆盖 0，探针错误 0。旧判据差分 5,611 次裸包、5,643 次信封。10 万批含 20 万条敌人血量记录的 `0x2C` 派发，分配从 9,600,000 B 降到 0 B。低位范围校验的 21 万次测试，分配从 22,692,632 B 降到 0 B，单次对照的耗时从 16.92 ms 升到 31.45 ms。BossChildren 跨包组装保留各分片所有权。

最终候选 `build/real-play-b2-final-175750` 和 Batch 1 已验候选同种子、同房战斗，两端各 3,120 帧。产品、引擎、探针日志合计主客各 0 条异常。正式 14 个根文件的名称、长度、修改时间一致。EtG 退出后进程数 0。按授权使用存档豁免，`nativeStorageIsolationVerified=false`。未用 WINDOW。

| Batch 1 → Batch 2 | 主机 | 客机 |
|---|---|---|
| mod / pre / mid，KB/f | 14.65 / 4.30 / 9.67 → 11.90 / 2.40 / 8.80 | 11.98 / 7.36 / 3.90 → 8.12 / 4.20 / 3.23 |
| tail / session / net，ms/f | .0708 / .1361 / .1332 → .0824 / .1497 / .1441 | .0287 / .1410 / .1800 → .0327 / .1542 / .1703 |
| vitals / telegraphs / bossPresentation，ms/f | .0712 / .1397 / .3620 → .0845 / .1604 / .4304 | 缺 / .0420 / .0559 → .0282（1 窗）/ .0465 / .0638 |

七项指定回归分别通过 535、32、25、10、12、62、1,455 项。实际收包回放通过 723 项，Sockets 适配器通过 72 项。V01 恢复旧投影在本批入口仍有 36 项编译错误，均在 `1c40238f` 复现。实机使用本机 UDP，Steam 数据来自离线 SDK 边界。

### Batch 1 主线程与日志（#2095）


五场主局覆盖 20261128-1、1129-1、1130-1、1130-2 与 1201-1，共 584,456 行 / 151.00 MiB。按进程的开局、切层和结束分窗，非加载期有 3,888 个 PROFILE 窗和 4,277 个 ALLOC-ATTR 窗。1201-1 主机全部 169 条 `SLOW PACKET` 中 160 条为 `0x0C`。这些读数取自历史客户端与主机，候选需要另采。

`31e4cd65` 与 #2095 候选以同一 23 房间、36,000 帧的 CLR 夹具运行。布局指纹从计算 36,000 次、分配 137,963,264 B、耗时 460.16 ms，降到 300 次、0 B、8.29 ms。计时为单次离线样本。另有 164 项布局哈希对照，覆盖多文化、负数、Unicode 替换、同数量变更和按序哈希。复跑 `tests/test_floor_fingerprint_budget.ps1 -CompareBaseline`，哈希等价用 `tests/test_layout_hash.ps1 -OutputDirectory <TEMP 下新目录>`。

本机按用户 12 月 2 日确认使用存档豁免，`nativeStorageIsolationVerified=false`。候选 `ca803d4f` 与 `31e4cd65` 对照，双方在同一首层原生战斗房各录制 3,120 帧，60 FPS、800×450、相同种子和 loopback UDP。两次采集均 `RECORDED`。候选 A/B 的产品、Unity 和探针日志异常均为 0。两端均有活跃敌人与敌弹。测试目录单独加载 DLL。正式目录根部 14 个文件的名称、长度和修改时间一致，退出后 EtG 进程为 0。未用 WINDOW。

| 基线 → Batch 1 | 主机 | 客机 |
|---|---|---|
| mod / pre / mid，KB/f | 19.17 / 9.29 / 9.26 → 14.65 / 4.30 / 9.67 | 18.86 / 13.85 / 4.27 → 11.98 / 7.36 / 3.90 |
| tail / session / net，ms/f | .6568 / .3152 / .1287 → .0708 / .1361 / .1332 | .0312 / .2100 / .1809 → .0287 / .1410 / .1800 |
| vitals / telegraphs / bossPresentation，ms/f | .0756 / .1330 / .3654 → .0712 / .1397 / .3620 | 缺 / .0403 / .0592 → 缺 / .0420 / .0559 |

数据从 `tools/analyze_batch_play_probe.py build/real-play-b1-unity-candidate-162914 build/real-play-b1-unity-baseline-163206` 复算。客机 vitals 未进入 top-8。另一次自然枪战双端分别命中 83 / 82 次，后续步行上电梯超时。首轮冷启动、两次被遮挡的桌面截图、部分限时探针前厅寻路失败均留原记录。固定帧场景改用 Unity 截图，原有桌面保留可选。

| #2095 离线对照 | 基线 | 独立分支候选 |
|---|---:|---:|
| 隐藏楼层预热后五秒资源扫描 | 18 | 0 |
| Boss 无伤 / 黄环各 4,096 次分配 | 1,310,720 / 262,144 B | 0 / 0 B |
| 远端代理 2,048 tick 的 Reinitialize / 敌人选目标次数 | 6,144 / 245,760 | 0 / 81,920 |
| 门重放 2,048 次的全局扫描 / 分配 | 6,144 / 4,685,824 B | 0 / 0 B，快照仍为 45,056 条 |
| 主机输入锁交替时的门重放 / 心箱补发 | 1,024 / 1,024 | 0 / 1,024 |
| 50,000 条日志的流刷新 / 写入 | 50,001 / 50,000 | 50 / 301 |
| 同负载日志分配 / 耗时（最终集成夹具单次） | 12,800,000 B / 171.92 ms | 2,469,712 B / 22.27 ms |
| Bashellisk 存活捕获扫描 / Downwell 源退役，各万轮分配 | 400,000 / 960,000 B | 0 / 0 B |

五场全档 21 份日志共 646,044 行、176,021,668 B。第一版静默模式按历史日志估算剩 241,390 行、31,788,519 B。本轮合并无变化的数值面板、零调用音频窗口，详细模式可查看成功的生成、击杀和表现明细。连接状态、人数变化及 Dragun 前奏新故障可在默认模式观察。九个战斗子段在每个报告窗合写一行，每段保留名称、调用数、耗时总量、峰值、峰值帧及原精度。单此一项预计少写 37,144 行、2,265,784 B。

全档按候选默认配置重放预计剩 **186,372 行、25,641,266 B**，分别减少 **71.15%、85.43%**。各场字节降幅为 80.54%、82.84%、86.46%、85.86%、87.45%。历史估算以当时已打印的行为输入。成功行让出限流额度后多出的故障行需在实局观察。正式对比采用同场景、时长、角色和日志配置。正常局使用 Performance 采集档的默认日志级别，详细计时另采。

12 月 1 日主局，取每层首段预热后到退层前的完整窗口。`tools/analyze_play_stutter.py` 按窗口内 `FRAME-STATS` 计行数及含换行的原始 UTF-8 字节，按帧加权 `ALLOC-ATTR` 的正净堆变化，`PROFILE` 两个战斗子段单列。后续双开以同一工具取数。

| 历史量 | 主机 | 客机 |
|---|---:|---:|
| 计时段时长 / 日志行 / 字节每秒 | 4,817.72 s / 54,126 / 3,722.264 | 4,680.92 s / 58,761 / 3,169.423 |
| PROFILE / ALLOC-ATTR 完整报告窗 | 471 / 473 | 180 / 457 |
| modKB/f、preKB/f、midKB/f | 30.4918、14.3967、15.3538 | 14.5770、11.5449、2.8068 |
| 已报告 top-8 累计秒，tail / session / net / vitals | 234.608 / 64.362 / 132.340 / 40.833 | 4.054 / 26.957 / 49.691 / 0.737 |
| 累计秒，telegraphs / bossPresentation | 30.759 / 58.276 | 10.295 / 11.062 |

全量 BuildOnly 0 错误、48 警告。七项指定回归均通过（coalesce 535、12/01 回归 32、Goop 25、VFX/音频 10、弹幕压力 12、shot 分配 62、收包分配 1,455）。射击夹具检出 13 个变异。通过的附加检查包括 Heartbeat Relay 192、Ping HUD 28、Ping Display 27、Profiler 93（19 个变异）、Stats Convergence 83、枪表现 106 和 Mimic 8、Dragun 65、静默窗口 31、楼层异常 19、卡顿分析 29、体验报告 184（23 个变异）。生成日志解析通过 3 组种子配对，拒绝 5 组损坏输入。战斗计时编码专项通过 30 项并检出 11 个变异，同 50,000 窗内存输出耗时 354.62 → 260.84 ms，每窗 709 → 325 B（含 CRLF，不含文件时间戳）。日志实写 50,000 行的最新对照为 164.60 → 18.98 ms，12,800,000 → 2,469,712 B。就绪/首层席位、NPC Gunsling 与房间伤害记账的旧夹具仍有缺项。被清理入口拒绝的测试输出原位保留。

## 2026-12-01：#2077 二轮定向补丁（基线 PR #2076）

基线`d60e1660`，分支`fix/review-2076`。仅R1–R4/M1–M6，不回退上一轮可见性、普通State配额、时钟回绕和限幅修复；保留有效断言和下节历史失败。兼容代387、版本0.387.0及wire255布局不变。未部署、未运行真实游戏多端联机、未用WINDOW（N/T不适用）。正式插件、玩家存档、`.codegraph`和已有未跟踪工具未改。

| 范围 | 修改文件（省略src/前缀） | 核心行为与新增回归 |
|---|---|---|
| R1 | EtgMultiplayerProjectileMotion.cs | 中等正延迟上涨继续接收；未来异常相对历史最低包络判定，避免自适应offset上升后回落二次重锚。生产0x30/77入口覆盖客机350ms单端GC批收、+200/300/1000ms延迟及回落到原值/快5ms/快50ms，保持序号、历史、relay和零误重校准；保留±5s真跳钟、损坏首包、回绕和乱序用例。 |
| R2/M4/M5 | EtgMultiplayerProjectiles.cs、PlayerShots.cs | 按原生Time.timeScale编码墙钟速度，暂停为零，避免BraveTime的0.1s截断造成假变速。普通与出生组使用同一首帧刚体换算/步长限制，普通出生也记committedFrame。主机暂停约2s低频零速度保活，恢复按16个id相位分摊至0.4s，首次速度建立仍立即发送；共享表现钟长暂停恢复重新对齐。 |
| R3/M1/M2 | EtgMultiplayerReconnect.cs | allowDisconnected只放行心跳超时，健康断连退局落盘最新背包金币；真正不可捕获不拦退局。重连先重试当前路径失败载荷并重载，延迟解码不清已有恢复状态；其他槽历史失败保留告警，不阻断当前槽/房主。 |
| M3 | EtgMultiplayerCurrency.cs | AdoptIncomeContinuation先等待旧写入，清重试调度与水位；失败收入载荷记所属branch，旧branch不覆写当前共享文件，新成功写入退休旧失败。 |
| R4/M6 | EtgMultiplayerMod.cs、TransportPolicy.cs、PastScene.cs | BF与C0及时入箱回ACK，Wwise仍只在独立播放tick执行预算。合包逐子包核合法opcode/packed位，256种opcode对照现役wire契约；Ark上升沿直接stage4。 |

实现、独立执行、独立静核分工。复核发现延迟回落仅比旧最低值快5ms仍误重锚，红测`checks=49 failures=2`（回落及启动延迟下降），修后49/0；GC排空后的接收时刻改为不倒退。另补真实UpdatePlayerShotModelDecision退模分支：GC后modelLinear保持true，真实变速仍退模并调度全部接收者。测试投影直接提取生产分支，未手抄算法。恢复389项覆盖同槽失败重试、目录晚就绪、断连退局、旧槽错误和收入跨分支。

以下全部实际执行且退出0。CWD为仓库根，`$game = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'`，`$out = 'build/review2077-validation'`；测试前缀均为`pwsh -NonInteractive -NoProfile -File`。输出目录在执行前指定为全新路径；无输出参数的旧入口按其现役规则生成。完整命令/输出/退出码见`$out`下各`.command.txt`、`.log`、`.exit.txt`及两份executor汇总。

| 实际脚本及参数 | 精确输出摘要（exit0） |
|---|---|
| `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`，48警告、0错误；B批、A整合及最终C各有独立编译日志。 |
| `python -I -B -X utf8 tools/gitea_sync.py check --revision HEAD`（三笔产品提交分别执行） | B批`PASS: 8005 files`；A/C批`PASS: 8006 files`。checker另打印自身blob统计，不作为产品指标。 |
| `tests/test_20261201_audio_storm.ps1 -GameDirectory "$game" -OutputDirectory "$out/audio-output"` | `SUMMARY checks=496 failures=0 skipped=0 blocked=0 uncovered=0 only=all nativeUnityExecution=false`；`AUDIO_20261201_SUMMARY checks=25 failures=0 nativeUnityExecution=false`。全量无Only。 |
| `tests/test_20261201_receive.ps1` | `RECEIVE_20261201 checks=711 failures=0 nativeSteam=false` |
| `tests/test_state_frame_coalesce.ps1` | `STATE_FRAME_COALESCE checks=535 failures=0`；`ZERO_GC_HOTPATH iterations=10000 subPackets=40000 allocatedBytes=0` |
| `tests/test_receive_fairness.ps1 -Label review2077-final` | `SUMMARY checks=56 failures=0`；`AUDIO_PUMP_BACKLOG unique=64 sends=64 pending=0 inbox=64 playbackTicks=0 deferredAudio=0 untoleratedDrops=0` |
| `tests/test_meduzi_animation_sync.ps1 -NativeRoot C:/workbase/decompiled -HarmonyPath "$game/BepInEx/core/0Harmony.dll" -OutputDirectory "$out/meduzi-output"` | `MEDUZI_SYNC checks=217 failures=0 nativeUnityExecution=false`；精简WireProtocol stub实际独立编译成功。 |
| `tests/test_20261201_motion.ps1 -Out "$out/motion-final-output"` | `MOTION_20261201 checks=50 failures=0 nativeUnity=false productionMembers=true`；追加真实modelLinear分支前的49/0保留于motion.log。 |
| `tests/test_20261201_motion_regressions.ps1 -Out "$out/motionreg-output" -Game "$game"` | `SOURCE-OFFSET-ESTIMATOR checks=14 failures=0`；`Work governor clocks: 18 checks, 0 failures.`；`WORK-GOVERNOR-CLOCKBUDGET checks=8 failures=0`；`STRESS_SUMMARY passed=29 failed=0`；四子套compileExit/testExit均0。 |
| `tests/test_source_offset_estimator.ps1 -Out "$out/offset-output"` | `SOURCE-OFFSET-ESTIMATOR COMPLETE offline=PASS preFix=False checks=14 failures=0`；旧F0E-HANDLER-DRIFT/F0E-PRODUCT-WIRING仍UNCOVERED，新增handler覆盖另由motion套执行。 |
| `tests/test_20261201_recovery.ps1 -OutputDirectory "$out/recovery-output"` | `SUMMARY checks=389 failures=0`；`RECOVERY_PROCESS_EXIT=0`，夹具编译84警告。 |
| `tests/test_20261201_visibility.ps1 -Mutations -OutputDirectory "$out/visibility-output"` | `VISIBILITY_20261201 PASS checks=65 nativeUnityExecution=False`；`REPLICA-BODY-MOTION PASS checks=534 nativeUnityExecution=False`；13变异拒绝，`VISIBILITY_20261201_SUMMARY failures=0 nativeUnityExecution=False`。 |
| `tests/test_20261201_scene.ps1 -OutputDirectory "$out/scene-output"` | `SCENE_20261201 checks=268 failures=0`；`SCENE_NATIVE_API Start-hooks=4 PASS`；使用脚本默认GameDirectory（即上述$game），API核验不等于游戏执行。 |
| `tests/test_20261201_profiler.ps1 -Mutations -OutputDirectory "$out/profiler-output"` | `PASS: 91 profiler alignment checks`；19变异拒绝。 |
| `tests/test_playtest_20261130_stress.ps1` | `STRESS_SUMMARY passed=29 failed=0`；使用旧入口固定build/stress-20261130，未删除共享目录。 |
| `tests/test_gunhand_outline_visibility.ps1` | `GUNHAND-OUTLINE passed=214 failed=0 combinations=4 applyCalls=12 outlineQueries=4 nativeUnityExecution=False` |
| `tests/test_birth_group_policy.ps1 -Out "$out/birthgroup-output"` | `BIRTH-GROUP-POLICY COMPLETE offline=PASS checks=30 failures=0`；原B22–B27仍明确UNCOVERED。 |

音频生产PumpReceive夹具在每侧1000条普通积压下及时收件/确认64帧，仅64次发送；独立延迟负控保留64→256（BF延后700ms），不能把反例说成实机吞吐。播放仍每tick32、held/uplink各8预算。主机250ms顿帧按真实BraveTime上限0.1s联合模拟：`JOINT_MOTION scale=1 stall=True nativeCap=0.1 sent=21 maxError=1.876912 minStep=0 maxStep=0.333333`；与旧1/30截断模型分列，旧断言未放宽。真实Unity碰撞/Steam帧率未验。

三块独立静核最终未发现剩余阻断。产品分三笔提交：B/R4+M6 `aac4dcd9`、A恢复 `704c583d`、C运动 `7d2868ce`。最后只增加测试断言及文档，不重复未受影响套件。

清理：核验本轮新输出绝对路径、祖先/子项无重解析点、owner及无活跃消费者后，删除主树测试输出目录的请求被自动审批以`blocked by policy`拒绝，未给具体理由，停止且不改方式重试。保留`build/review2077-validation`输出、两个本轮新receive目录、两次fairness及scene-local；三个新`C:/workbase/etgm-review2076-*`隔离树也保留候选、补丁及红绿日志，未继续清理。未重试上一轮受拒范围、未触碰local/。已跟踪工作可正常提交；不能声称磁盘清理完成。

PR #2078正常合入main `59895212`；#2077记录10/10（本轮+10）源码/离线验收，按规则以“源码已合入、实机未验”行政关闭，清理BLOCKED保留。真实Steam改善未验；`ghosts 00:04:32`热点仍待新实机`PROFILE ghostParts:`数据定因，#377保持开放。

## 2026-12-01：#2075 修补 PR #2074 审查回归

基线`7faa5de0`，修补分支`fix/review-2074`。用户明确授权修订过时离线契约，原有效断言保留；下节#2073的旧失败只记录当时结果。本轮未部署、未启动游戏、未用WINDOW；没有改正式插件、存档、`.codegraph`或已有未跟踪`tools/_review_ildump.ps1`。独立实施、执行与静核分工；主树完整日志暂存`build/review2075-validation`。

| 范围 | 修改文件（src/，测试均在tests/） | 核心逻辑 |
|---|---|---|
| A1/A3 | EtgMultiplayerReconnect.cs、Currency.cs、RecoveryCommit.cs、SessionLeave.cs | 保存结果区分不可捕获、在途、已持久及失败；不可捕获不阻断生命周期，真实失败按路径保留载荷，收入写入在读盘/切槽/重置前等待结算；远端离场重试不短路维护。Recovery相关夹具执行退局/切层/掉坑/大厅/断连与跨槽竞态。 |
| A2/A4/A5 | EtgMultiplayerMod.cs、PastScene.cs、Environment.cs、Profiler.cs | inactive GunHand沿Transform祖先过滤；Ark缺失0.5s重试；环境HashSet登记去重；加载帧CPU/GC重武装，LateUpdate容忍管理器缺失。Visibility/Scene/Profiler及变异覆盖。 |
| B1/B2/B4/B5 | EtgMultiplayerTransportPolicy.cs、SteamSocketsTransport.cs、StateCoalesce.cs、Mod.cs | 0x01/10/30/77不占普通State配额、不触发普通熔断；C0恢复Control豁免，BF保留软预算；独立解析校验magic/批版本/flags/count/信封长度，不依赖WireProtocol。Receive抽取执行真实收发方法，Coalesce保留零GC门禁。 |
| B3/B5 | EtgMultiplayerAuthoredAudioTransport.cs、AuthoredAudioDelivery.cs | Duck事件不覆盖既有枪声追踪；运行时显式TryBorrowSend借用，TrySend恢复防御拷贝。#898保持旧位置包接收不重播的断言，新增枪声循环后Duck组合与ACK延迟模型。 |
| C1–C5 | EtgMultiplayerProjectileMotion.cs、Projectiles.cs、PlayerShots.cs、WorkScheduler.cs | 乱序/回绕与持续重锚、墙钟速度/表现钟统一、限幅速度下限仅当帧生效、提交帧只推进一次且初始扫动限幅、保活按id错峰、脚本零速割线与真实停止区分、暂停存活和配额有限数校验。Motion与四子套回归补齐真实生产抽取。 |

A批`6a0ae29d`、B批`111e55f1`、A退出重试补修`cbff572c`、C批`41ecec27`各自BuildOnly及安全检查通过。独立复核额外发现并补修跨槽失败丢失、会话结束后失败载荷无法重试、出生组提交首帧绕过限幅、共享表现钟半速落后和终值重放新序号误重锚。复核意见全部闭环。速度单位变为墙钟秒，兼容代387/版本0.387.0防止旧端混用；wire255及包布局不变。

主树最终验收命令如下。`$game`实际值为`C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon`，`$repo`为其`multiplayer_mod`子目录；各测试命令均使用`pwsh -NonInteractive -NoProfile -File`前缀、CWD为`$repo`。表内输出为真实日志摘录，所有最终命令退出0。完整执行参数/初次失败保留于`build/review2075-validation/commands-results.txt`和各`.log`。

| 实际脚本及参数 | 精确输出摘要 |
|---|---|
| `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`，48条警告；A/B/C及最终编译分别有日志。 |
| `python -I -B -X utf8 tools/gitea_sync.py check --revision HEAD`（四笔产品提交分别执行） | `PASS: 8005 files`，exit0；checker同时打印自身对象统计，不另作为验收指标。 |
| `tests/test_20261201_audio_storm.ps1 -GameDirectory "$game" -OutputDirectory "$repo/build/review2075-validation/audio-output"` | `SUMMARY checks=496 failures=0 skipped=0 blocked=0 uncovered=0 only=all nativeUnityExecution=false`；`AUDIO_20261201_SUMMARY checks=21 failures=0 nativeUnityExecution=false`。无`-Only`。 |
| `tests/test_20261201_receive.ps1` | `RECEIVE_20261201 checks=191 failures=0 nativeSteam=false` |
| `tests/test_state_frame_coalesce.ps1` | `STATE_FRAME_COALESCE checks=535 failures=0`；`ZERO_GC_HOTPATH iterations=10000 subPackets=40000 allocatedBytes=0` |
| `tests/test_20261201_motion.ps1 -Out build/verify-motion` | `MOTION_20261201 checks=40 failures=0 nativeUnity=false productionMembers=true` |
| `tests/test_20261201_motion_regressions.ps1 -Out build/verify-motionreg-final -Game "$game"` | `SOURCE-OFFSET-ESTIMATOR checks=14 failures=0`；`Work governor clocks: 18 checks, 0 failures.`；`WORK-GOVERNOR-CLOCKBUDGET checks=8 failures=0`；`STRESS_SUMMARY passed=29 failed=0`；四套compileExit/testExit均0。 |
| `tests/test_20261201_recovery.ps1 -OutputDirectory build/verify-recovery-final` | `SUMMARY checks=337 failures=0`；`RECOVERY_EXIT_CODE=0` |
| `tests/test_20261201_visibility.ps1 -Mutations -OutputDirectory build/review2075-validation/visibility-output` | `VISIBILITY_20261201 PASS checks=65 nativeUnityExecution=False`；body534通过，13个变异拒绝，`VISIBILITY_20261201_SUMMARY failures=0 nativeUnityExecution=False`。 |
| `tests/test_20261201_scene.ps1 -OutputDirectory build/verify-scene -GameDirectory "$game"` | `SCENE_20261201 checks=266 failures=0`；`SCENE_NATIVE_API Start-hooks=4 PASS`，仅程序集API检查。 |
| `tests/test_20261201_profiler.ps1 -Mutations -OutputDirectory build/review2075-validation/profiler-output` | `PASS: 91 profiler alignment checks`，19个变异拒绝；帧首两个接线检查PASS。 |
| `tests/test_playtest_20261130_stress.ps1` | `STRESS_SUMMARY passed=29 failed=0` |
| `tests/test_gunhand_outline_visibility.ps1` | `GUNHAND-OUTLINE passed=214 failed=0 combinations=4 applyCalls=12 outlineQueries=4 nativeUnityExecution=False` |
| `tests/test_birth_group_policy.ps1 -Out build/verify-birthgroup` | `BIRTH-GROUP-POLICY COMPLETE offline=PASS checks=30 failures=0`；原B22–B27明确UNCOVERED，未冒充覆盖。 |
| `tests/test_meduzi_animation_sync.ps1 -NativeRoot C:/workbase/decompiled -HarmonyPath "$game/BepInEx/core/0Harmony.dll" -OutputDirectory "$repo/build/verify-meduzi"` | `MEDUZI_SYNC checks=217 failures=0 nativeUnityExecution=false`，精简WireProtocol stub实际编译成功。 |
| `tests/test_receive_fairness.ps1 -Label review2075-final` | `SUMMARY checks=53 failures=0` |

首次motionreg/stress因旧GunHand字符串断言失败28/1，更新为限定生产方法的祖先遍历契约后全套重跑通过；实际inactive行为由visibility提取执行和变异验证，未删除隐藏/枪手保护断言。`build/verify-motionreg`初次失败、恢复初次330项及工作者红态日志保留；重跑使用fresh后缀。Meduzi首次误传游戏根而缺`AIAnimator.cs`，改用实际`C:/workbase/decompiled`后217/0。收包fairness旧夹具缺依赖先编译失败，补齐后发现退役0x05断言，替换现役0x0B/0x0C并新增0x05不得抢占断言后53/0。A/B在各批提交前运行，C兼容代更新未重复无关套件；最终完整产品编译和C门禁使用387。

联合运动模拟：正常速主机250ms顿帧`maxError=1.216763 minStep=0 maxStep=0.333333`；半速无顿帧`maxError=0.6083813 minStep=0 maxStep=0.154747`；半速顿帧`maxError=0.6083813 minStep=0 maxStep=0.1666665`。这些是固定50ms单向延迟、生产抽取路径的离线结果，不是实机误差。

清理：恢复和coalesce脚本自身清理成功，coalesce隔离树仅余轻量日志/补丁，无冗余生成物；主树新测试生成物及另五个新隔离工作树的显式清理被自动审批拒绝（仅`blocked by policy`），已停止，未换路径/方法重试。保留生成物及轻量日志/补丁；未删除旧共享`build/stress-20261130`、旧receive目录、旧perf工作树或`local/`。Git仅提交源码/测试/本专题，已有未跟踪工具仍保留；不能声称磁盘清理完成。

PR #2076正常合入main `ef437903`；#2075记15/15（本轮+15）源码/离线验收，按规则以“源码已合入、实机未验”行政关闭。清理BLOCKED和实机热点缺证保留，不将关票当实机改善或清理完成；#377仍开放。最后状态提交仅更新本专题与两个短入口。

音频延迟模型使用生产sender/inbox：RTT100ms、BF额外350ms时3个原帧发送6次；再延迟ACK350ms会升至12次。C0豁免减少放大，BF延后超过重试间隔仍可重传，未声称持续拥塞无重试或真实网络包量改善。未执行真实多端联机；`ghosts 00:04:32`热点仍需新实机`PROFILE ghostParts:`数据定因，#377不关闭。

## 2026-12-01：#2073 三端弹幕与性能修复

基线 `36327ae4`，保留 `b47dd656` 的0x22修复。仅源码和离线，三批独立编译；不改现有测试框架、未跟踪工具、正式插件、存档或.codegraph。父级AGENTS未找到，CodeGraph只读查询后以当前源码核实。

第一批：音频Position最高10Hz、XY死区0.25格，休眠声源停止位置采样，新事件唤醒；duck不发无消费用途的位置包，保留Event/Stop/End；复用scratch与不可变包体。BF/C0取消收包预算豁免（先于Control分类），保留可靠有序和应用ACK重试，因为应用层仍可能拒收。采用用户允许的分流：0x30（含封口）/77即时直发，避免在合包中等待；0x10等可重采样状态仍合包，实时批绕过16包配额/整帧锁存。0x10/30/77及兼容旧0x2C享实时收包优先，并绕过Sockets32包普通配额。实际SDK拒收仍计失败，不宣称跨lane网络保证有序。拆包仅对已核查同步解码的0x10/30/77复用定长缓存；主机0x77中继另建canonical副本，其他handler继续拥有独立包体。

独立执行（主工作树，PowerShell7无profile）：`./build_and_run.ps1 -BuildOnly` → `BUILD-OK NOT-DEPLOYED`；`./tests/test_20261201_audio_storm.ps1 -GameDirectory <游戏目录> -Only audio-20261201-` → 新音频12/0；159Hz、1u/s、10秒离线输入`AUDIO_TRAFFIC frames=1590 positions=33 ack=33 reduction=97.92% speed=1u/s`。这不是整局实测减量，快速声源仅保证10Hz。最终分流版`test_20261201_receive.ps1` → `RECEIVE_20261201 checks=68 failures=0 nativeSteam=false`（含4项源码接线检查）。`test_playtest_20261130_stress.ps1` → `STRESS_SUMMARY passed=29 failed=0`；`test_bashellisk_native_death.ps1` → `BASHELLISK-NATIVE-CONTRACT PASS checks=12 nativeUnityExecution=False productReplayTested=False`。

旧音频496项初版通过，duck修订后实际为492通过/4失败，四项仍要求duck Position，保留旧断言。旧`test_state_frame_coalesce.ps1`最终完整执行：`STATE_FRAME_COALESCE checks=135 failures=23`；17项涉及旧0x30入包/数量/节省公式，6项为旧0x10配额契约。30000子包热路径分配0；旧节省率公式输入失效，不当当前节省证据。曾尝试的未提交重试队列在静核中发现容量/失败语义缺陷，已取消；其69/0不代表最终分流版。独立静核最终分流无阻塞发现，不等于实机通过。日志在`build/verification-2073-batch1*`，最终版为`-final-direct`。第一批提交`c93f9ca5`。总表#377不增勾。未用WINDOW，无双端窗口判定。

第二批：敌弹0.4s保活、变化短确认，首次速度建立即纠偏；预测按推进的游戏时间，hit-stop不污染速度锚。外推上限0.5s，优先最新包瞬时速度，之后HOLD。offset采用四个一秒桶的低延迟包络，支持任意进程启动差、慢速漂移及连续异常重锚；被拒样本在新ID建历史前退出，合法同时间分包仍接纳。每帧前12次弹幕创建尝试不受ghosts已耗时间饿死；模板/就绪等现有条件仍有效。延迟创建有界对齐，首样本纠偏也限步，出生组与主循环同帧仅推进一次；拆分最多8帧，持续低帧率保留正常运动。Projectile视觉偏移上限0.125格。

静核首轮发现新ID未来时间污染、异常首包永久阻挡及持续低帧率限慢，三项均另补生产handler回归并修订；修订静核无新阻断发现。主树独立执行：`build_and_run.ps1 -BuildOnly`为`BUILD-OK NOT-DEPLOYED`；`test_20261201_motion.ps1 -Out build/verification-2073-batch2-motion`为`MOTION_20261201 checks=21 failures=0 nativeUnity=false productionMembers=true`；`test_birth_group_policy.ps1`为30/0（B22–B27仍UNCOVERED），`test_birth_group_flush_seal.ps1`为5/0，原stress29/0。日志`build/verification-2073-batch2`。

第二批旧失败：`test_projectile_motion.ps1`及`test_projectile_smooth_low_bw.ps1`夹具缺新常量HostProjectileKeepaliveSeconds及Time.frameCount，编译失败、业务未跑。新增`test_20261201_motion_regressions.ps1`复用旧套：offset14项7失败（旧绝对年龄、八包锁定/fallback契约）；quota夹具缺UpdatePhases/UpdateSpans/UpdateSpanTotal，编译失败；governor18/0及stress29/0。原框架未改，不报全套回归通过。

修改点与源码（下表文件均在`src/`）：

| 任务 | 文件 | 逻辑与验证边界 |
|---|---|---|
| P0-1 | EtgMultiplayerAuthoredAudioTransport.cs、EtgMultiplayerAuthoredAudioDelivery.cs、EtgMultiplayerAuthoredAudioPlayback.cs、EtgMultiplayerMod.cs | 10Hz/XY死区/休眠和duck处理、scratch与不可变包体、取消BF/C0预算豁免；95%+仅指定离线样本成立。 |
| P0-2 | EtgMultiplayerStateCoalesce.cs、EtgMultiplayerTransportPolicy.cs、EtgMultiplayerSteamSocketsTransport.cs、EtgMultiplayerMod.cs | 出生与队友弹直发、实时批优先、普通配额分层、三个handler拆包缓存；不保证不可靠网络交付。 |
| P0-3 | EtgMultiplayerProjectiles.cs、EtgMultiplayerProjectileMotion.cs | 周期保活、瞬时速度、hit-stop与0.5s有界外推。 |
| P0-4 | EtgMultiplayerProjectileMotion.cs、EtgMultiplayerProjectiles.cs、EtgMultiplayerPlayerShots.cs | 持续估计、异常重锚及接收前拒收；跨进程起点与新ID异常回归。 |
| P0-5 | EtgMultiplayerWorkScheduler.cs、EtgMultiplayerProjectiles.cs、EtgMultiplayerProjectileMotion.cs、EtgMultiplayerPlayerShots.cs、EtgMultiplayerDrawSmoothing.cs | 12次创建许可、有界初始对齐、单帧单次推进、限步和0.125格视觉上限；繁忙帧可能超过原4ms预算。 |
| P1-1 | EtgMultiplayerRecoveryState.cs、EtgMultiplayerRecoveryFileWriter.cs、EtgMultiplayerReconnect.cs、EtgMultiplayerCurrency.cs、EtgMultiplayerPickups.cs及恢复/退出接线 | 后台串行写、3s合并、完成后durable/ACK、退出换层flush；关键事务等待与主线程快照编码成本另记。 |
| P1-2 | EtgMultiplayerMod.cs、EtgMultiplayerReplicaParts.cs、EtgMultiplayerEnvironment.cs、EtgMultiplayerTreadnaughtPresentation.cs、EtgMultiplayerShadowPlayer.cs、EtgMultiplayerPastScene.cs | 可见性缓存、静止碰撞体、事件登记与分帧扫描、直接取舱盖实例、过场去重限频；Companions核查未改，旧日志不足以精确归因gun597/orbital。 |
| P2-1 | EtgMultiplayerProfiler.cs、EtgMultiplayerMod.cs | 次帧结算前帧真实耗时，保留相位/GC/CPU关联；LateUpdate单独计时，不计入游戏间隔。最后退出帧无后继delta，不能完整归因。 |

第三批：恢复快照和收入journal战斗中3s合并，后台单写线程保留WriteThrough、临时文件和原子替换，完成回执后才推进durable与拾取ACK。拾取移除/丢弃ACK只置脏；NPC、祭献、Ox收包事务移到业务tick，保留真实持久成功前不提交的语义。换层、菜单退出、远端离场、原生返厅、退出/卸载先flush；远端离场只在收包时登记，失败保留会话并重试。**低频NPC/祭献、换层及退出仍可能在主线程等待磁盘**；快照采集/编码仍在主线程，3s内未持久窗口明确存在。金币基线用`now >= coinBaselineRequestAt`，不再负号比较。

可见性按renderer缓存和状态变化应用，0.5s复核拓扑，已知子动画/pose写入结合根hidden及权威子可见位；几何深度贡献变化触发更新。静止多部件仅首次/移动/形状或碰撞变更重建。环境首次房间扫描后由Start登记，周期维护分帧；舱盖直接读原生协程实例，无双次全场精灵扫描。0xF5连续姿态最高10Hz、静态1s保活，采样到的碰撞/输入/Ark离散开关变化立即发布，仍受原50ms采样及发送队列影响。

实机原日志只读核实：客机2 `00:04:32.093`为`ghosts=3365ms`/561帧，附近gun597与三个companion proxies计数稳定；仅时间重合，**未精确归因到orbital/影子枪**。`00:07:32.255`的`0xF5 n=2372`/10秒也成立。world缺函数级时间，不能宣称每秒15–20ms毛刺已实测消除。新增ghostParts在相同窗口记录TickGhosts/TickCompanions/TickEnemySync的总量、峰值及峰值帧号，不重复计入plugin；它不是完整ghosts分解。

第三批已执行：恢复新套83/0；可见性61/0及原body534项通过、12个变异拒绝；场景253/0及原生API只读检查；Profiler首轮54项通过、13个变异拒绝，随后帧首CPU/GC接线修订另验。原stress29/0、Bashellisk12项源码契约、combat-profile29/0、gunhand214/0、PastSceneWire277、opcode248值全部可达通过。最终整合日志`build/verification-2073-batch3`。旧夹具及额外失败以实际结果列明，不修改框架凑通过。

第三批原入口12套独立执行为11套退出0、1套退出1：`test_tick_sections.ps1`动态37/0和19/0、11变异拒绝，末尾源码接线检查失败（net→session七个未逐tick计时调用，基线已存在）。详情`build/verification-2073-batch3/final-check-results.json`及`12-original-tick-sections.log`。执行者包装层的首次路径错误/WhatIf失败单列，不当产品失败或原脚本结果。工作者另实际运行的旧profiler_sampling/work_governor_reporting、coin_claim_recovery、recovery_completion、reconnect_wait、treadnaught、shadow_guns、companion_position等抽取夹具缺字段/重复定义编译失败，未改既有框架；新增回归覆盖本轮生产逻辑，不声称这些旧套通过。

Profiler最终修订将前帧结算移至Update首条业务之前，避免本帧NPC前置工作污染前帧CPU/GC；补prelude、epilogue与GunSoul出口计时，无GameManager时不触发其懒初始化。独立最终`build_and_run.ps1 -BuildOnly`退出0、`BUILD-OK NOT-DEPLOYED`（48警告）；`test_20261201_profiler.ps1 -Mutations`退出0、`PASS: 67 profiler alignment checks`、17个变异全部拒绝，日志`build/verification-2073-batch3-final`。独立静核确认帧首污染问题闭合、无新增重复相位计费。恢复与场景修订亦分别独核，菜单退出、子渲染器隐藏及离散控制限频问题已闭合。

#2073票面保留7/8：P0-1至P0-5、P1-1、P2-1的源码/离线项勾选；P1-2已完成源码优化及离线检查，但指定旧窗口精确热点仍缺证，整项不勾。三批提交`c93f9ca5`、`dc566dd9`、`c2c03cf7`已逐笔安全检查并正常推送，PR #2074合入`6860361a`。按既有规则行政关闭功能票，注明源码已合入、实机未验；#377总表仍0/15，不以关闭或断言数量代实机性能验收。

输出与清理：未生成实机运行副本；保留主树当前编译候选、离线结果及本轮隔离候选作为复核输入。部分工作者生成物清理被自动审批以`blocked by policy`拒绝，相关build目录保留，未绕过。没有删除local、正式插件、游戏资源、存档或.codegraph。未用WINDOW。

发行后续：本专题修复已随v0.325.0 / Release12发布，#1285/PR1286；含新构建的原生桥，双包实际下载独核完成。[发行说明](RELEASE-v0.325.0.md)。以下“未发行”指原审查结束时状态；原实机缺证、性能总表和失败保持。

基线 `dea93db3`，2026-11-20；关联 #377 / #8。默认后端为 LegacyP2P，Sockets 仅显式启用。开场已 fetch，核对 main、39 张开放功能票、开放 PR 列表与3个里程碑；相关 #377/#8/#23/#248/#860 正文和全部评论另核。父目录 AGENTS 实际缺失，继续使用现行 PowerShell7/禁profile、CodeGraph优先规则。根工作区已有修改保留，本轮在隔离 worktree 编辑。

## 2026-11-28：试玩热修前九笔联合试合（[#1954](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1954)，未合入）

固定 `f74ec9da..bf52c2ec`，不含活动分支后续提交。在独立树与 C384 试合，4 个共同修改文件无文本冲突，全编 0 错 48 警。指定五项离线检查通过，但试合后的武器夹具由 38/38 变为缺开火锁存字段、未到业务。普通十枪同机 UDP 两端 PASS、异常 0，6 张原图已看；`0x77` 主发/客收 58/58（对照 0/0），未逐弹定因。与 C384 同场对比，A 的合并 P50/P95 为 21.39/50.88→16.81/40.45 ms，B 为 16.05/39.29→16.71/36.50 ms，**B 的 P50 增加 0.66 ms**。未用 WINDOW，未复现五层场景，未测 Steam，不作为卡顿已修证据。

不建议整包合入：隐藏钻脑弹的延迟销毁会进入带原生爆炸的 `OnDestroy`；弹结束也可能只是反射转交。发端动态修饰物、合枪形态与接收端的影子模板可能作出不同分流决策，同兼容代的新旧端也可能漏画或重复。原临时工作树保留。下表按用户的实机试玩报告登记；列出问题不表示本轮已复现或已修复。

| 试玩提交 | 试玩中遇到的问题 / 候选针对的行为 | 合入去向 |
|---|---|---|
| fix1 `75edfc6a` | 影子污染 Tab、图鉴、BossKillCam 输入，激光形态特效丢失 | #1957 优先拆分；不改弹束归属 |
| fix2 `104b0b97` | 影子开火触发 `DoGunScreenShake` 异常，普通子弹消失 | #1957，保留真玩家震屏 |
| fix3 `57f8c14a` | RC 火箭制导、半自动按住连发与冰川弹射射程不对 | #1958，与快速单点分别验证 |
| fix4 `e8ffc600` | RC 与弹射类需要权威轨迹和真实爆炸表现 | #1958，同 PR13/14/18/20 核对 `0x77/78/79`；结束不等于爆炸 |
| fix5 `2c7c09a0` | 旋转、翻转后的枪挂点不一致，弹从错误位置出生 | #1957，分别核主副枪 |
| fix6 `679a0938` | 亚里火箭、追踪、弧线及自定义运动弹的影子与射手不一致 | #1958，先解决钻脑弹销毁副作用和重复绘制 |
| fix7 `d360c1d8` | 极快单点漏射；五层陷阱和枪王 NPC 反复查找卡顿 | 点射 → #1957；缓存 → #1959，不取整笔 |
| fix8 `07461d4c` | `0xEC` 扫 ChallengeManager、`0xF5` 发送风暴、隐藏楼层反复发现、休眠副本仍更新 | #1959，实测五层与过去场景 |
| fix9 `bf52c2ec` | 过去场景文本漏判变更、20 Hz 通道镜头反复查找；发现间隔及 Boss 误跳过 | #1959，核文本、0.25 秒发现、`bossFrames` 不跳过 |

#1957、#1958、#1959 分别开 PR；三组都未合入，不计入兼容路线的 24 项。

**A 组菜单专场（#1957，未勾）。** 首轮旧/新端均在前厅找不到步行路线，未到菜单。修正探针选点后，同一探针分别加载旧 C384 和 A 组候选，均正常走到前厅门口并进入首层。客机依次开关地图、暂停、图鉴，退出后自己开火；主机八阶段都留在游戏。两场四端运行时异常均为 0，32 张 960×540 原图逐张核对：B 两次图鉴返回图均能读出 `Resume` 等暂停选项，A 无菜单；暂停首次返回的 B 图仍有过渡装饰，图鉴退出后两版都可见绿色弹。两次外层运行器均以 1 退出：对 `shot-book-back-B.png` 的稀疏采色将黑白菜单判为近纯色。不是空白图，也不改写原失败或宣称已复现试玩问题。本场没有 BossKillCam、枪挂点、极快点射、震屏或光束的验收。两场安装监测 9 项未变；排除 Analytics 后正式存档集合与元数据未变，各场 Analytics 均为 8 增/8 缺/3 项元数据变化，未逐字节比对。未用 WINDOW。

## 2026-11-27：默认 Sockets 测试候选（#1926 / PR #1927，离线验收）

9d 合入后基线为 `5ffd8250`，仍默认 Legacy。升级时须区别**桥文件存在**与**确为这个插件要求的构建**：9c 的旧 DLL 与本票新 DLL 都是 x64、ABI5，有同样 31 个导出且大小也相同。既不能凭这些特征判新旧，也不应为验包而执行附件。构建器现在把源码的 `EGMT_BUILD_ID` 同时写进标准 PE ImageVersion，链接 30916.1728 对应 `2026112704`，旧 DLL 为 0.0。stamp 和游戏端的运行时版本核验仍保留，不增加发行哈希回执。

主控用 MSVC x64 `/MT`、SDK 1.65 私编 2704，未碰正式安装。目录桥夹具原先把候选身份硬编码为 2703；首次在真实加载成功后仅因旧版号断言中止，未执行后续候选用例。改为从候选源码取期望版号后，独立进程分别验证旧桥 9/9、新桥 9/9、新桥加 SDK 替身 28/28。开发复制入口的离线替身也以同组五例执行：缺 DLL、缺 stamp、两者都缺时，基线仍试写插件；候选三例都在写入前停止，BuildOnly 和双件齐备行为保留。这里没有执行实际部署；运行时默认选择、两种 ZIP 及真实网络分开验收。

**首版反例。** 以实际 v0.378.0 下载整包的加载器、core 和许可为输入，私编产品 660 源、0 错 48 警；真实候选双包 Build 466、Verify 458。对 2703 旧桥换上当版 stamp，包检查已拒绝；但把真实的 9d 基线插件（同为 0.383.0 / compat383，默认仍为 Legacy）搭配正确的 2704 桥时，冻结首版 `b93ed302` 竟也通过 Build 466、Verify 458。因此要核包里**那个插件**要求的桥版本，而不只是核源码树、stamp 和 PE 一致。运行时另有存量房情形：候选显式 Legacy 客机可加入同兼容代旧主机的好友房，旧主机仍能原地改为公开。只查建房、加入和重连不会覆盖已经连上的客机。以上不据初版绿项宣告完成。

**打包修订。** Build 和 Verify 分别用 Cecil 从两种包的产品 DLL 读取 `SteamGameBridge.RequiredBuild`，与源码构建号、桥 PE 版号、stamp 对照。使用与上段完全相同的旧 Legacy 插件和 2704 桥，两个入口现在均报产品缺正确的 `RequiredBuild`；同组真实 Sockets 候选的两包 Verify 460 项通过。这个检查证明组件版本匹配，不是签名或来源认证。无需改变玩法 wire 或两种后端的房间标签。

**运行时修订。** 用同一房号模拟旧主机将已连接的好友房改为公开：首版 88 项中有 6 项失败，入局前后都留下好友状态、房间和玩法角色。修订后 **88/88**。Legacy 客机在正常名册刷新、重连或有效连接请求首次读到 `public` 时，走不发离场包的正常退出路径：撤好友状态、清角色与对端、退房并关闭传输。Sockets 和独立 UDP 对照保持连接。读的是本机 Steam 缓存，不保证房主点击时立即断开，也不追溯此前的在途包。离房与重连另测 48/48。

**最终候选与证据边界。** 无参数 Sockets、显式回退、真实私编桥加载及缺件/混装共 11/11；可用性与邀请 53/53（历史对照五败），目录准入 57/57，浏览器六组含中英提示，房型六组及三个定向负控。安装引用全编 660 源、63 PNG、18 引用，0 错 48 警。取实际 v0.378.0 整包依赖，全新独占目录构建插件升级包和整包，Build 468 项、另起进程 Verify 460 项均通过；新装、覆盖升级及错件夹具 71/71。既有 SteamPending 仍因 16 个夹具编译诊断未运行业务；V02 旧哈希回执入口未跑。没有运行游戏、真实账号、跨网四端或弱网对照，未用 WINDOW。只能据此交付测试候选，不能认定实际路由、好友 UI、时延改善或全量推广达标。

可执行代理与全编 scratch 已由相应入口清理。最终两包与构包输入保留供测试候选使用；主控的中间包和负控输出为管理员组所有，已核无活跃进程引用，原位保留，不改 ACL。未改正式安装、未创建 tag 或 Release。

## 2026-11-27：公开房预测 Ping 与不兼容提示（9c，#1922 / PR #1923）

基线 `f94fe9a7`。目录原来可以构造 `Compatible=false` 的行，但默认 SDK 查询按 `etgm_proto` 等值过滤，呈现又默认只留可加入/兼容房，正常浏览因此看不到这些行。`GetLocalPingLocation` 返回样本年龄，负数代表不可用；两个官方标记之间的估计不需与房主发包，负估计不是零延迟。SDK（1.65，`isteamnetworkingutils.h:101–154`）要求用自己的转换和解析函数：结果预测的是 Valve 网络的往返延迟，不能当作已建连心跳 RTT 或 ICE 直连实测。基线目录/准入套 52/52；未改默认后端。

首版目录测试按同一组输入复跑：基线发布、查询、兼容行、双语显示及好友页共 5 组全失败，首版 5 组通过；原目录仍为 52/52。另以首版 `75b25be1` 的实际 `SteamRoomListing.Compare` 比较两个都显示“未知”的房间：A 可加入、估算返回 −1；B 不可加入、返回 −2。实际排序 B,A，预期 A,B，反例失败。修订只比较两个非负毫秒值。相同扩展夹具在首版 5 组中 1 败，修订 5/5；两个未知值回到可加入、兼容性、人数、ID 的原次序。以上为离线排序/控件行为，不是 UI 像素或真实公网 RTT。

独立集成私编：MSVC x64 `/MT`、ABI5/buildId `2026112703`、31 导出；9b/9c 两个私编桥各 9/9（无 Steam），实际新 DLL 加 SDK 替身 28/28。每次查询用同一份本地标记；本地样本年龄 0–300 秒是本产品的显示策略，300 可用、301 未知；不推算第三方标记的年龄。0 ms 是已知值，负返回不是。官方位置结构不直接序列化，使用 SDK 字符串，无逐房探测；正常的 Steam 目录查询仍有流量。合成包 59/59；9b 原生预热 13/13，连接权属 183/183、接收 54/54（历史负控各两败）。安装引用全编 658 源、63 PNG、18 引用、0 错 48 警。

**离房修订。** SDK 会在原房主离开且仍有成员时转移 lobby owner，并不一并销毁元数据。加入正常房主退出用例，冻结 `cc1d0a77` 只在 `OwnerExit` 失败。最终在关闭可加入后、`LeaveLobby` 前尽力删标记，删键失败或异常也照常退出，非房主不删；同组 6/6，已有离房/重连 47/47。不能保证清除异常退出或第三方已缓存的旧值。整批目录查询失败时界面仍保留上次结果并提示可能过期，不把它当新测量。SteamPending 仍因基线已有的 16 个夹具编译诊断未执行业务。未用 WINDOW；没有运行 Unity、真实 Steam，也不声称估算等于实际延迟。独占桥 SDK 替身与全编 scratch 由入口清理；非个人所有者的私编桥/合成包原位保留，桥供下一候选对照。

## 2026-11-27：主菜单 SDR 预热（9b，#1920 / PR #1921）

基线 `1a61f2b2`。Sockets 已在正常 `Update → TickSteamBridge → InstallSteamBridge → InstallSteamSocketsBackend` 路径调用原生 `EgmNet_InitRelay`，不用先建房；原生入口分别启动中继和认证，随后只读状态，不把 `Waiting` 当失败。未就绪时的安装探测原为五秒重试；Legacy 不安装 Sockets context，不能为了预热把回退路径变成依赖 Sockets 整体安装。SDK 1.65 `isteamnetworkingutils.h:63–71,449` 指定异步启动、状态另查；本票不阻塞等待线路，也不以 SDK 启动调用推断建连省时。独立复跑基线的可用性/邀请夹具 34/34；历史对照在内容尚未就绪、内容刷新和空邀请队列等五处按预期失败。这个基线覆盖既有菜单与回调行为，未测 9b 候选。

**实现及独立复验。** 游戏 `SteamManager.Awake` 成功只唤醒原有下一次主循环探测，不在 postfix 里装桥；游戏先就绪时仍由正常安装进入。Sockets 复用原 context；Legacy 每个插件实例最多尝试一次，借可信桥的可选入口 `EgmNet_WarmRelayAccess` 只取 Utils004，不建 Sockets context 或认证。缺桥、旧桥、接口缺失只跳过此次预热。Sockets 去重只在已加载的桥实例内成立，DLL 真正卸载/重载后可能再次请求。独立静核查了游戏原程序集的就绪字段与退出释放；未运行 Unity 或 Steam。

新菜单用例同组 50 项：冻结基线两种后端的提前触发及 Legacy 可选请求计数共 4 败，候选 50/50；旧 34 项对照仍为 5 败。`native/steamnet_bridge/tests/relay_warmup_fixture.cpp` 用 MSVC 编译实际桥代码、SDK v1.65 头及可计数 Utils 替身（沿用 registry fixture；包含路径为桥的 `src`、`include` 与 SDK 头父目录，定义 `POST_FIX`）；13/13，观察到请求 `CheckPingDataUpToDate(1e10f)` 一次、未开 context，测量仍待定时没有等状态。真实托管加载器对旧/新私编桥在无 Steam 的独立进程调用，分别返回缺可选导出 `-5`、无运行时 `-3`，均未装载 Steam。MSVC x64 /MT、ABI5、buildId `2026112702`、29 导出；安装引用 655 源/63 PNG/18 引用，0 错 48 警；合成升级包与整包共 55/55。没有实测公网选路、实际 SDR 就绪时间或首连提速。未用 WINDOW。可用性/全编 scratch 由入口清理；主控临时原生夹具、私编桥和合成包目录非个人所有者，未删或改 ACL，私编桥仍用作下轮集成对照。

## 2026-11-27：Sockets 连接策略与帧末刷送（9a，#1918 / PR #1919）

基线 `2ccbd575`。旧桥创建监听和出站连接时仅设置连接标签。Steam SDK 将发送速率上下限定义为每连接的字节/秒，并支持在创建时指定配置；`P2P_Transport_ICE_Enable=0` 表示不收集或与对端共享 ICE 候选地址。监听在获知来客身份前不能授予直连。公开房、权限未知与仅为完成移除应答的连接都不应共享候选；原人的保座或邀请人是好友，也不能证明对端现在是好友房的获准好友。

`FlushMessagesOnConnection` 让等待 Nagle 的消息在下一次传输机会送出。控制/心跳即时提交；只有 SDK 受理的发送才标记，帧末对同一活连接刷一次，关闭、换代或空帧不刷；Flush 错误不重发原消息，不当作远端回执。`[SteamSockets] SendRateMin/Max` 单位 B/s，0 不写该选项；拒绝负数和两端非零时的倒置范围，不强制全队固定速率。监听和主动建连在 SDK 创建参数中携带配置，监听一律禁 ICE；入站在已有准入和 token 归属核对后、Accept 前仅为确认的好友放开。公开及未知权限不放开；仅 Sockets 使用 `t=sns2`，不与旧 `sns1` 或 Legacy `p2p1` 混房。

独立集成：安装版引用全编 654 源/63 PNG/18 引用，0 错 48 警；MSVC x64 私编 ABI5/buildId 2026112701、28 导出。原生桥配 SDK 替身，策略/权属 183/183，接收 54/54，各自历史负控保留两败；托管逐条/批送、控制与心跳和按连接 Flush 通过，合成双包 53/53。基线目录 52/52、相位 10/10（原负控两败）、断线恢复 47/47。初版投影缺策略依赖，后两套在编译阶段失败。补该输入后集成树相位 10/10（负控两败）、恢复 47/47；Pending 从 18 个诊断退回基线已有的 16 个，仍未执行业务。旧 SHA 回执宽套未跑。全编与原生回归 scratch 由入口清理；主控 TEMP 的合成包与私编桥目录归管理员组、无活动可执行文件，按所有权边界原位保留，未改 ACL。

**好友转公开的实测修订。** 两个独立托管 adapter：好友客机已按 `allowIce=1` 发起外连，房主尚未收到该连接的回调（已连/待接纳=0/0）。冻结初版 `c2087fe8` 仍写 SDK 房型 1 次、可加入性 3 次、公开标签 1 次，指定反例实际失败。故不按本机连接数判定：Sockets 好友房不能原地改公开，应离房新建；公开收窄为好友、Legacy 转公开仍可。相同输入下修订的三种写入均为 0，仍为 `friends`。房型/速率/准入/早晚 Flush 六组测试通过；只观察了 SDK/桥的替身接口，未观测公网地址。未用 WINDOW，N/T 不适用。

**第 9 项之后的默认后端裁决（已确认排在 9d 后，仅测试版候选，本票未改默认）：** 可做默认 Sockets、显式 `-etgm-steam-backend p2p` 的测试候选，不因 9d 合入直接全量推广。旧计划 `e8d70f1f` 的迁移方案 §11.4/§15、第四轮 Q4-07 区分游戏内双端、四端/弱网与删除 Legacy；历史 App480 双账号确实传过游戏数据，不是零售 311690 原生工厂/大厅。先保证升级包和全新整包必带当版桥及 stamp（378 版是 ABI4），区分安装残缺与等待 Steam，菜单给重装或全队显式回退提示；全入口隔离三种 `t=`，9c/9d 不绕过准入；统一启动说明与发布文案。再以零售原生建房入局、换层恢复及一主三客慢端表现决定普通玩家默认。无新实机证据则停在测试候选，不删除 Legacy。另有一条发布约束：`AllowP2PPacketRelay(true)` 允许但不强制中继；若公开房一律不得向陌生人暴露公网地址，显式 `p2p` 应保留给非公开房，禁止其创建、转为或加入公开房，不能只改标签或文案。本票没有改变 Legacy 行为，不将静态结果当作实际路由、隐 IP、卡顿改善或送达。

## 2026-11-27：运行时减负（#1913，优先项 7）

基线 `62e325bf`，第 6 项四人协作已合。PR #1914：以下分别记录四个离线验收子项。分配、保留容量、投递记录和补丁安装次数不能换算成卡顿消除、Wwise 声部数或 Unity 启动耗时。

**按需挂钩。** 死亡衍生怪最终落点和 DemonWall 死亡观察只服务主机玩法。原版在 `Awake` 调两个安装器；修订在主机正常开局或从检查点直接恢复、`sessionStarted` 置位前安装。独立用安装版 Harmony 和 CLR 目标执行四个新进程：基线冷启安装器各 1 次（3 个目标、4 个补丁项），候选冷启各 0 次（0/0）。两种首次进入路径置位时均各 1 次（3/4），之后复入不增长，四个测试回调各触发一次。既有敌怪落点 57 项及接线通过。静核另查枪手接力重开、前厅/加入与纯客机；首次当过主机后补丁仍在，不声称切回单人已卸载。未实机、未用 WINDOW。

**姿态分配。** 只复用 `0x01` 的 96 B 接收副本和 132 B 发送信封。应用与中继结束才还接收槽，最后一个同步发送返回才还发送槽；重入或错长用独占数组。UDP 延期持自己的副本，业务重传包（例如减速）仍由各自队列持有，不入池。以同样 4096 条姿态在桌面 CLR 复跑：本地发三席 **320→160 B/条**，客机接收 **240→120**，主机收并转给两席 **560→160**。预热计入，稳态收发各 8448 次命中、0 回退、8448 次归还；另测所有权、错长和取消，收 5/2/7、发 8/1/9（命中/回退/归还）。本机 UDP 延期 A 后先消费 B，A 仍完整；人为让接收槽或发送槽提前归还，两种反例均由 B 覆盖 A，被用例检出。独立静核另追 UDP、LegacyP2P 和 Sockets 托管/原生复制。这里不是全链零分配：本地内包、完整性检查的副本和 GUID 字节仍会分配。

**切层容量。** 主机末拍的活弹引用和移除 ID 原来要到下次采样才清；客机活弹遍历快照本就会清空，但底层数组一直保留峰值容量。现在在原有换层/退局清理点将三个列表清空，仅容量超过 256 时缩到 128；本层弹丸墓碑积累超过 1024 个才换新集合，不提前忘记层内移除记录，不强制 GC。独立静核未找到从客机快照枚举同步进入清层的调用链；发包也不保留主机列表。

在安装版 Mono/BCL 上执行同一组分角色合成负载（非 Unity 堆测量）。普通层 96 活弹、48 个移除 ID、192 个墓碑，四表容量保持 128/64/128/251，连跑普通层无增长。五波各 512 弹后，基线切层仍保留 512/512/512/6247；候选降至 128/128/128/12，主机末拍 24 个引用和 8 个 ID 同时清零。下一普通层三个列表不用扩容，墓碑回填到 251 槽需要扩容 **3 次**，再下一普通层不再扩容。未测整局停顿或帧率。

**普通空间音（首版，暂不验收）。** `Gun.ShootSingleProjectile` 的这声单次撞击提示发在枪身，而非远处弹丸的落点。安装版 SFX 数据仅为该事件给出 60 个 Wwise 单位，不把半径推广到普通枪声。主机原发/中继在发给每位听者前，按网络回放坐标 `(x,y,y)` 与已接纳、同层、新鲜姿态的碰撞器足底中点比较；严格超过 60 才不投递，恰在边界、没有可用姿态或其他事件照发。已经收到开始的听者移远，仍能收到结束。四个本机 UDP 端点：源/近/远实收由基线 0/1/1 变为 0/1/0，近端移远后实收 End。独立集成复跑含敌怪 R3 的同套 514 项，父版 5 败，候选 0 败；普通音频回归的 454 项套另计。

**为什么 514 项通过仍未验收：** 静止听者的用例不能排除移动误裁。独立静核找到原发和中继共用的反例：同 Y 的最后脚印距枪 `60+1/16`，下一姿态到达前朝枪走两像素已在 `60−1/16`，首版仍会跳过该席。250 ms 是本机收件后的年龄，不是对端采样至今的时长。用冻结首版源码另跑这两条移动用例：主机原发和中继均因范围内的听者未收到事件而失败（2 项 2 败）。这不改写上面的静止用例结果。Unity/Wwise 均未运行，未用网络投递数推算实际声部或听感。

**音效修订。** 60 仍是原生衰减终点。主机为最近脚印留出项目已有的 8 格连续位移尺度；映射到 `(x,y,y)` 后，任意方向的这段位移最多长 `8√2`，故仅对严格超过 `60+8√2≈71.31` 的目标跳过投递。250 ms 仍只是本机收件新鲜度；未到达的传送或累计位移超过 8 格不在保证内。独立复跑扩展的同一套：基线 518 项 5 败（未剔除明确远端），修订 **518/518**；两种 961→959 像素的移动用例都收到了声音事件。四端回环仍为源/近/远 0/1/0，原近端移远后收到 End（累计 0/2/0）。

**集成验证。** 姿态槽移入独立产品类后，最终安装引用全编 652 源、63 PNG、18 引用，0 错 48 警，借还计数和两种提前归还反例均复验一致；共用世界信封的四席协作 344/344、减速重传 55/55、链状网格 25/25、跨层货币 25/25。同步批送另以托管桥复验一至三席与部分受理。挂钩复跑首次因输出目录前缀不符，在编译前退出；按入口约定用新目录后，冷启、普通开局和直接恢复读数与上文一致。未运行带旧哈希回执的反射宽套，不把只读代码或静态编译当业务通过。未实机、部署或发行；#377 的真实 Steam 卡顿与长局 GC 残差仍未定因。

## 2026-11-27：Sockets 就绪批与 Event 等待（#1907，优先项 4）

基线 `9ff4208e`。`SteamSocketsTransport.TrySend` 调用的是 `EgmNet_SendMessages`，但每次只填一条。SDK 返回正消息号表示受理，不表示对端到达。对照分开记录三件事：本地有几条报文在同一次调用前已经就绪、跨过托管/桥的提交次数、另一条 Event 到收端的时间。心跳和控制不等下一条报文或下个 tick。

`0x77` 目前是 Event/ReliableNoNagle；Legacy 实际使用 Reliable，对照标志是 ReliableWithBuffering。两种都是可靠投递。基线没有同延迟三后端实测；缺少后端或接收观察不得按零等待填写，也不能用 #1901 的包长和 #1903 的分配量定因。

同向对照选 `0x21`：与 `0x77` 同为 Event；不用 State 的 `0x8B` 或 Bulk 的 `0x0E` 冒充同通道。既有 UDP 代理只能记录代理交付；Legacy 自探读到的是会话级 queuedBytes/Packets；Sockets 的 SDK 到达时刻和约 1 Hz 的 lane 队列估计均不等于另一条 Event 的实测等待。旧 N09 SocketPair 是 lane 0 的 20×64 B 消息，不能代替三后端对照。

本轮在改动前实际重跑 Legacy 托管适配器 80/80、音效模型 28/28、R13 零失败；将音效改回缓冲投递后，对应七项失败被检出。这证明标志映射，不是实际 Legacy 为 `0x77` 多等了多少毫秒。Sockets 托管 PairHost 26/26，破坏新读数和排空起点分别有 4/1 败，A47/A48/A66 通过。原生 C++ 桥配 SDK 替身 159/159：Case12 一次送 3 条，返回 1 / -25 / 0，分别表示受理、队满、未尝试；Case11 句柄归属不符时未调 SDK。未使用真实 Steam。

**产品接线**：主机给多个客机广播同一条已就绪的非控制消息，以及客机向主机提交一个已生成且获原预算的 `0x79` 多片网格帧，都同步批送；单条与心跳不等定时器。两人局主机本地网格仍经原世界广播逐片发，保留枪魂暂存。`0x77` 的后续工作依赖前一条结果，仍逐条提交；没有为凑批提前推进出生、版本或结束游标。`Sent` 是 SDK 受理，分片尝试数不是收端交付数。

在同一个托管桥替身上实跑基线与候选：`0x10` / `0x30` 向 1、2、3 个就绪对端广播时，原版分别调用 1、2、3 次；候选均为 1 次，条目数分别是 1、2、3。客机 `0x79` 的 4 顶点单片保持一次；148 顶点的三片由三次单发改为一次三条。同一连接依序返回「受理、NoDelay 拒绝、未尝试」，只对最后一片（起始顶点 144）单发一次，最终受理 2/3，不重复第一片。以上计数是托管传给桥的实际调用，不是网卡包数或公网时延。发送边界 D01–D06、托管 Adapter 68/68、链状网格 25/25、网格租期和旧负控通过；网格归属夹具在父版、候选同缺 `VitalsEquipmentWire`（CS0246），未运行业务。

独立执行另对同一候选跑旧版、现版和三种故意破坏：退回逐席提交在第二席报错；漏记后续成功项在三片网格记账处报错；误把 NoDelay 拒绝当未尝试重发，调用条数成为 `[3,1,1]` 而不是 `[3,1]`。三个变异均编译成功后在目标断言被检出。原 `0x03` 三席控制广播与 `0x02` 单席心跳仍分别即时提交三次和一次。

安装引用全编 647 源、63 PNG、18 引用，0 错 48 警；独立静核未见两条产品发送路径的正确性阻断。新边界曾使减速与 Meduzi 尸体的旧源码抽取在编译阶段分别报 9 / 11 个错误，业务未运行。补齐普通发送路径的夹具后，基线与候选的减速均为 55/55、尸体均为 57/57；新夹具对旧单发修订也跑通减速 55/55。集成产品复跑前述 Legacy 与托管 PairHost 对照仍通过。两套业务夹具本身不证明 Sockets 吞吐或实际画面。

**UDP 首版测台**：[固定工作负载的 72 轮样本](../../tests/event-wait-1907/udp-20261127.csv)。同进程两个产品 UDP adapter，仅回环，无人为延迟/抖动/丢包。A 为单发 60 B 的 `0x21`；B 在同一方向先发 1 或 12 个各 268 B 的 `0x77`。均为合成传输包而非游戏回放。每种负载各 4 轮预热、16 对交替 AB/BA，目标轮距 600 ms、回执超时 500 ms。就绪至对端 `Receive` 返回（毫秒）：

| 前置负载 | A p50 / p95 | B p50 / p95 | 同对 B−A p50 / p95 |
|---|---:|---:|---:|
| 1 包 | 15.602 / 16.546 | 15.576 / 16.580 | −0.412 / +15.414 |
| 12 包 | 15.514 / 16.498 | 15.503 / 16.175 | +0.071 / +14.815 |

正向 306/306，回执 72/72；Event 就绪至进入发送调用的配对中位差分别为 +0.075 / +0.183 ms。16 对的 nearest-rank p95 是最大样本。`Sleep(1)` 的轮询与本机调度都计入收端时间，不能把约 15 ms 尾差归为传输阻塞。Legacy、Sockets 的真实会话在本轮均未测；已编译附接入口不能替代经授权的双端、相同 RTT 和路由的对照，Legacy 两标志的实测差值与玩家卡顿根因仍缺证。

独立复跑仍为 306/306、72/72。1 / 12 个前置包时，Event 进入发送调用的配对中位差为 +0.089 / +0.191 ms；到收端 `Receive` 返回则为 −0.146 / +0.223 ms（配对 p95 为 +15.200 / +13.885 ms）。两次都能测出发送前处理 12 包比处理 1 包费时，不能从接收端这些小差值推出 Steam 排队或玩家可见卡顿。跨机不能相减两台机器的时钟；测台的关联回执要等整轮收齐，往返也不是单向 Event 到达。两次 Steam 入口只编译、未联机。

**最终测台**在收端读到 `0x21` 时立即回 Event echo；若该轮 `0x77` 尚未收齐，则另发完成标记。确定性回环用例扣住最后一个玩家弹包，验证发端先收到 Event 回执、该轮仍未完成；补发尾包后才收到完成标记。跨机只用发端单调钟计 Event 回执往返，不能当单向时间。原样本保留，不改写整轮回执的含义。[新版 72 轮样本](../../tests/event-wait-1907/udp-event-echo-20261127.csv)：正向 306/306，Event 回执 72/72；前置 1 / 12 包时，进入 Event 发送调用的配对中位差 +0.088 / +0.178 ms，收端观察 −0.155 / −0.386 ms，Event 回执往返 −3.000 / −2.871 ms。负差并不表示加负载更快；两线程轮询与调度都在测量内。

[复跑入口](../../tests/event-wait-1907/run.ps1)默认只向本轮本机回环对端发送；`-SteamBuildOnly` 只编译真实适配器及受控宿主的测量入口。真实会话应保持同一对端、路径、RTT、节奏和 Event 标志，只切前置负载与被测 Legacy 标志。无此条件不填差值，#377 / #8 保持开放。未用 WINDOW；按本轮运行号和报文序号关联。未做 Unity 实机、部署或发行。全编及普通回归的临时编译物由入口清理；测台开发侧管理员组所有的临时物按所有权边界保留，不改 ACL。

## 2026-11-27：四处指定热路径（#1903，优先项 2）

基线为 #1901 合入后的 `abb850f0`。仅处理队伍 HUD 行文本、结算视图复用键、Goop 逐格调用与隐藏楼层资源枚举；不以局部托管分配或调用次数推断长局 GC、像素、Unity 帧耗或 Steam 卡顿。

四席 HUD：名字仍取本端姓名、该槽姓名、P1–P4 占位的原优先级；命名行保留席号前缀，紧凑栏仍截 9 个 UTF-16 单元并避开代理对。健康行保持「倒地」优先于断线 `--`，连线时用 `0.#/0.#`；不缓存血条长度、护甲格、延迟或可见性。在同一 PS7 托管进程内，以基线与候选各自的 `DrawTeamVitals` / `DisplayName` 重画四席，固定容量的 `GUI.Label` 替身核提交文字。预热后 2048 次稳定绘制分配 2,359,296→0 B；仅一席交替改名及血量时 1,941,504→245,760 B。该数不含真实 IMGUI 绘制或原生 HUD 定位。昵称截断 89/89、断线横幅 30/30；延迟表/显示契约离线 24/24，另 8 条静态接线核对通过。既有 `test_ping_hud` 在父版及 HUD 候选均因断线/枪魂相关夹具成员未齐而编译失败，未执行业务。带旧哈希回执的救援 HUD 入口未运行。未用 WINDOW。

结算：逐字段比较修订、校验值、视图选项、宽度档、账本计数、装备更新及四席实际显示名；原始未归属伤害变动才重算旧 `F1` 显示值。测 1024 次稳定 `SettlementEnsureView`，四席实名由 1,515,520→0 B、全占位由 1,490,944→0 B，两种情况前后均无重建。只合结算键、不含 HUD 占位常量的中间版本，占位仍分配 360,448 B。新入口 93/93、父版 64/64；现行补正 300/300、终局 573/573、Boss 计数 101/101、时长 56/56。历史内联装备补正以旧源码另跑 298/298。把胜利误接入死亡的负控编译成功、执行业务退出 1，仍命中原来的 7 条失败。测的是视图复用，不是 Unity 整个结算屏零分配。

Goop：安装、清扫、回放和脏块标记的 8 处逐格 `Invoke` 改用 5 个强类型委托。沿用原探针和参数签名，在安装每格 Harmony 补丁后的首次调用绑定，保留可选方法缺失时的处理。桌面 Framework 对实际安装程序集绑定 5 个方法；用托管存储执行 Ignite、Dirty、Remove、ForceClear。4096 次 `SetDirty` 从 360,448→0 B；不推广到整批安装。含 Add 前后缀和 transpiler 的提取用例 128/128，脏块 47/47、热路径 49/49。另用安装版 Mono 对合成实例/静态签名先打补丁后绑委托：反射和委托都恰执行一次前缀、目标、后缀，不等于在 Unity 中执行五个原生方法。

隐藏楼层：只为同层、有位置且存活的远端定时查找。保留原来的九类 Unity 类型查询（含未激活物件），以免遗漏晚出现的同房物件或鼠盖追加的房间。独立的 SellCell 丢弃请求在没有有效缓存时只查自己的类型。以下是产品调度在合成资源集合和时钟上的调用次数，**不是** `Resources.FindObjectsOfTypeAll` 在 Unity 的耗时：

| 测量条件 | 基线 | 候选 |
|---|---:|---:|
| 无合格远端（异层、倒地、无位置、无人各一拍） | 36 次 | 0 次 |
| 有远端，60 Hz 稳态 5 秒 | 90 次，单拍最多 9 | 90 次，单拍最多 1 |
| 同房晚出现九类物件，另增房间，随后半秒 | 9 次 | 9 次，能找到未激活实例 |
| 首个远端、换层或强制刷新 | 各 9 次 | 各 9 次 |

长帧补齐应查类型，超过一整轮时一次查齐 9 类；远端短暂失去资格后回来，也会重查 9 类。60 Hz 对照中各类最大重访间隔原为 0.5000 秒；候选壁炉、鼠盖 0.5167 秒，其余 0.5000 秒。冷/热 SellCell 请求分别查 1/0 次；无人轮询期间又出现新坑，基线沿用旧非空结果而未发现，候选单查一次发现。不以错峰宣称有队友时总次数减少，也不据此推算帧率。

初版错峰另有一处同步请求缺口：缓存非空但只有别房卖坑，目标房的卖坑在卖坑类型的下次扫描前才出现。若此时远端丢物，只查旧数组会错过首次唤醒；下一拍发现不能重放已处理的丢物请求。`HandlePickupDrop` 对首次丢物登记操作后才尝试出售；保持其交易判据不变。

最终版由 `HiddenFloorSceneCache` 独立持有楼层、轮转时钟和九个数组。丢物处理先查目标房，命中不做全局查询；未命中只补查 `SellCellController`。三版同一场景：房 B 的休眠卖坑在 0.30 秒才生成，远端在 0.55 秒首次丢物。原版上一次整扫已发现，额外 0 查且唤醒；初版错峰 0 查、未唤醒；最终版只补 1 查便在当次唤醒，同房下一次丢物 0 查。此例只证明唤醒，不是实机售出。交易代码未改。隐藏入口回归 324/324（含原生方法提取、引擎替身），最终产品按安装引用全编 646 源、63 PNG、18 引用，0 错 48 警。

运行产物：HUD/隐藏扫描计数在内存编译。补正、时长、首领计数、Goop 夹具与产品全编已清理各自的编译临件。终局基线和候选的专属 TEMP 入口保留原生方法投影、引用与运行结果；无活动可执行，目录归 Administrators 组而非当前用户，未强删。未触碰 `local/`、正式插件、存档或配置。

### #2095 Batch 1 子项 2：按楼层发现、列表复用和计时

基线 `31e4cd65`，未合入候选。首次有同层存活远端才发现九类目标；换层、场景状态清理或运行时房间数改变后按需重建。远端暂离只清楼梯停留计时，不丢快照。同房新物件不再靠周期枚举发现；卖坑目标房未命中时仍同步只补查一类。Boss 无伤追踪重用原生两参查询的列表，黄环用可重用槽位快照，保持遍历中可删除。`tail:TickMasteryAndHiddenFloor` 在原位置计时，耗时归 tail 而非 residual。

`test_hidden_floor_scene_cache.ps1`（另跑 `-Previous`）：60 Hz 五秒稳态资源查询 18→0，冷层和每次失效各 9，卖坑冷/命中/未命中 1/0/1；预热后各 4096 次的 CLR 替身分配，Boss 1,310,720→0 B、黄环 262,144→0 B。`test_mastery_hidden_floor.ps1` 通过；`test_tick_sections.ps1` 计时 39/39、堆观测 19/19、11 个变异均拒绝。按安装版引用全编 696 源、63 PNG、18 引用，0 错、48 警。未启动游戏、未部署、未用 WINDOW；数据不代表 Unity GC、原生入口或实机帧耗验收。验证输出清理被保护策略拒绝（BLOCKED），原位保留于 worktree 的 `build/b1-2095-verify/`，不入 Git。

## 2026-11-27：0x0E 整份检查点压缩（#1901，优先项 1）

范围仅客机 `CheckpointUpload` 与主机 `CheckpointRestore`。同一 compat380 的 Hello[7] bit 0 宣告能力，房主仅在接纳该连接后于席位分配 [45] 回选 0/1；旧端或无宣告仍走原文。不同兼容代保持原拒绝，不把 378 测试发行说成能与 380 混联。控制包、战斗包、存档和其它基线不压缩。

发送端只对整份原文试压，不对单片或重发再压。初版同一主机恢复会按席重复编码和压缩。修正后，冻结检查点懒存原文与原文摘要；首个支持席位才试压，结果（含 raw 回退）供后来席位复用。各连接的游标、发包时钟和重试计数独立；新检查点不复用上份缓存。原文 ≥256 B，且实际分片**含头总字节**净省 ≥12% 才选 Deflate；否则原格式。每片最多 896 B 数据。原格式仍是 104 B 头；协商的新格式沿用种类和原文摘要，长度字段 [64..67] 的最高位标示压缩，下 31 位为整份存储长度，[68..71] 为存储偏移，[104..107] 为展开长度。收齐前不解压，上传最多 256 KiB，恢复最多 1 MiB；额外要求原文/压缩数据不超过 64:1，这是本版选值，不是补测观测值。验证展开后的既有 SHA，再交由原种类解码和身份/楼层准入；不新增摘要。相同重复片可再回执，不重复解压，冲突拒绝；失败重收维持原传输头。

离线对照（Windows x64 .NET Framework）：同一份合成背包用产品编码器生成，再分别走原格式与允许协商压缩的发送器。统计发送边界实际收到的应用片；接收端重组、验原文摘要，并走原业务解码器。总量含每片头，不含传输协议或 IP 开销。

| 真实编码容器（合成内容） | 原文 B | raw：片数 / 总 B | 协商：格式 / 存储 B / 片数 / 总 B |
|---|---:|---:|---|
| 上传，0 件 | 228 | 1 / 332 | raw / 228 / 1 / 332 |
| 上传，8 件 | 539 | 1 / 643 | Deflate / 134 / 1 / 242 |
| 上传，80 件 | 3348 | 4 / 3764 | Deflate / 441 / 1 / 549 |
| 恢复，两席各 80 件 | 8358 | 10 / 9398 | Deflate / 1175 / 2 / 1391 |
| 上传，高熵付款账本 | 8564 | 10 / 9604 | raw / 8564 / 10 / 9604 |

两种表示均读回预期席位、身份、装备 ID 与文本；高熵账本仍有一笔付款。另送 2688 B 纯噪声，两路均 raw、3 片/3000 B，传输成功但玩家解码拒绝，不能当作库存。历史试验用一次性 16 B 实验头且摘要覆盖压缩容器，不与本表混用。以上不是 Steam、Unity、玩家存档挂载或帧耗实测。

跨席回归执行实际 `TickHostRestoreTransfers`（编码输入、网络与时钟用替身）：旧端先连不试压，随后两个支持席位共享表示与摘要，各自完成首趟；一席等待不阻另一席，新检查点重新编码。可压缩与高熵回退两组均通过。负控只移除缓存命中条件，编译成功后在后来席位未复用同一表示的断言失败；此负控命中可压缩组，raw 引用相同本身不证明试压次数。

独立角色门覆盖「上传/恢复 × 有/无能力 × raw/Deflate」。未协商的压缩包不建接收器、不调用业务解码、不发回执；另有错身份、端点、传输 ID 与轮次对照。握手正控 59/59，忽略提议、移除 Hello/Assignment 兼容门的变异分别触发 6/4/5 条预期失败。纯 codec 在桌面 CLR、安装版游戏 Mono 的独立宿主各执行通过，包括展开上限、截掉结束标记却仍能产全原文，以及尾随字节；未启动游戏。发送游标 94/94，Clone 327/327，席位分配 70/70，鼠巢重连 196/196。安装引用全编 643 源、63 PNG、18 引用，0 错 48 警。NPC 贡献夹具在基线和集成候选均因 `CrestRecoverySnapshot`、`GunSoulRecovery`、`NpcWinchesterGame` 缺件编译失败，业务未运行。未用 WINDOW。

清理：全编、Clone、鼠巢、NPC 的运行入口已删除编译临件，保留最小结果。发送夹具和席位线格式测试的指定输出归 Administrators 组而非当前用户，保留未删，不改 ACL；不触碰正式插件、用户存档、`local/` 或他人产物。

## 2026-11-27：客机视口矩形的构包与校验（#1894）

客机在开局且有游戏相机时按 0.1 秒节拍取左下、右上两点。44 B 报告仍含进程身份、席位、序号和四个浮点坐标；改用已有小端写入器直接写数值，保留独立数据报和原 GUID 写入。校验用四个标量，不再建 `float[4]`。每个坐标满足 `abs(v) ≤ 1000000` 才接受（NaN 和无穷也被拒）；宽高保持闭区间 `[1,256]`。未改视口有效期、楼层/席位检查、敌人选点或相机。#485 所述旧实验并非本轮输入。

`tests/test_viewport_report.ps1` 在独立 PS7 进程对照 `85055fc7`。两版的头和坐标、空身份/错误席位/版本/保留位/包长、非有限坐标、反向和极限宽高等判定一致；连续两次构包互不覆盖。2,048 次预热后构包：704,512→229,376 B（344→112 B/次），修后等于单独分配返回包和 GUID 数组的对照；校验已有有效报告 81,920→0 B，两版各接受 2,048 次。父版只在最后的分配断言失败，候选通过。642 源、63 PNG、18 引用全编 0 错 48 警。`Rect` 为取值替身，未测 Unity 相机、网络、整条收包或帧耗，未实机、未用 WINDOW。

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
