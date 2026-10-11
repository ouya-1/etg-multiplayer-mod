# SteamNetworkingSockets 第四轮审查与后续计划

**后续更新：用户在本轮审查中要求“不需要长时间测试的直接改掉”，本轮已继续实施 S4-01～S4-07 的核心修复及快速回归。以下发现保留为修前证据，不再表示这些代码原样未修；最新结果见 `SteamNetworkingSockets第四轮快速修复记录_2026-09-29.md`。未做长测/live/游戏部署，完整发布门仍未关闭。**

日期：2026-09-29。性质：代码审查、离线反例、下一轮实施交接；没有修改产品代码，没有部署，没有启动游戏、Steam 测试宿主或操作 VM。

项目根：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`。下文短路径均相对该目录，行号对应本轮磁盘源码。

## 1. 审查结论

**发现 7 项需要修改的问题：6 项产品实现问题、1 项测试宿主与验收范围问题。本轮均按 P2 处理，不应据此把现有成果全部推翻，也不能继续写成“离线门全部关闭，只剩游戏实测”。**

| 编号 | 位置 | 问题 | 证据 |
| --- | --- | --- | --- |
| S4-01 | GoopBaseline:1174、1276 | 零入队快照进入 Installing 后没有完成或失败出口 | 真 wire/产品方法离线复现两种输入 |
| S4-02 | GoopBaseline:728、1599、243 | 最后一个确认删除哈希，但缓存仍可重开同一快照 | 产品确认/tracker 组合反例 + reserve 静态调用链 |
| S4-03 | GoopBaseline:884、1164 | 安装中重收同 ID 会重复入队并重置安装账本 | 真 wire/产品方法离线复现 |
| S4-04 | native bridge:697、2718、2736 | mismatch 退休登记后，第二次 raw close 变成 UNVERIFIED 并放行 | 真实 native 源码 + SDK 桩，连续两次导出调用 |
| S4-05 | native bridge:2295；SteamBridge:313 | context 清理失败被吞掉，context 已关闭，直接重试不可达 | 真实 native 源码 + SDK 桩，导出级失败与重试 |
| S4-06 | ChestCarry:795、830、878 | 同 token 分批移除只缓存第一批，重发无法补后续 ordinal | 缓存方法反例 + 完整 producer 静态调用链 |
| S4-07 | SteamPairHost:387、422 | bulk 在收到远端回执之前自行 NoteApplied；未走 governor 工作准入 | 当前源码及真实五轮报告核对，未新增 live 实验 |

建议优先级：**Goop 三项同批修复 → native 两项 → 箱子多批重发 → 修正宿主证据 → 补跨层验证 → 获授权后重跑真实门。**

### 1.1 已确认保留的成果

- 现候选 `r8-2f5cf218bd71-p79-47054c`，protocol/recovery=79/6，444 项输入逐项 SHA256 核对，**changed=0**。不是 Git 仓库，未初始化 Git。
- 构建 DLL：`2F5CF218BD71E77C269BAE0004C81D2A44C1D304A8422FFA395F41669D0E8052`。
- 已安装 DLL：`4886AC719AB236D7E44DA8BDE52F8907771E05C35A5F60F75214F10321251E21`。仍是 **BUILD-OK NOT-DEPLOYED**，不能拿安装版代替候选测试。
- 本轮核对的 V05 bridge：`19047D722827751A2C19E9D1047CE4D0C71D948C2FEEB99CC05667D8D824137F`。
- L01 请求 lane 数已经与 8 槽 DTO 容量分开，源码 `statsScratch.lanesRequested = laneCount`；不再沿用旧的“请求 8 条仍未修”结论。
- 真实 480 双账号已有通过记录，含三轮、五轮、新 token、四 lane 对账、逐轮清理和 48 KiB 单向 bulk。核对了 `pair-live-20260929-0941-c5/pair-run.json`，报告明确 `productVerified=false`、route=unknown。
- 不能再写“还没有 managed 双账号宿主”“VM 尚未安装”“双端只能失败”。但这些历史成功也不等于游戏恢复安装、四端、弱网或完整 governor 已验收。

## 2. 逐项发现与修法

### S4-01：零入队时安装状态永不结算

位置：`src/EtgMultiplayerGoopBaseline.cs:1157`、`:1163`、`:1174`、`:1260`、`:1276`。

End 通过 aggregate 后，无论有多少格子能够转换，都设置 Installing。安装 tick 的第一句却是 `if (GoopInstallQueued <= 0) return`；看门狗又明确排除 Installing。于是：

1. 定义表非空，但本快照两个非空格子都引用尚不存在的 definitionIndex：Expected=2、Dropped=2、queue=0；十秒后 Applied=0、baselineRequested=false。
2. 合法 256 格全 EmptySlot 光栅：aggregate 验证通过、queue=0，同样停在 Installing。

第一种已有 `RequestGoopReplay("baseline-definition")`，但它不等于请求整份基线；丢掉的格子也没有等待定义后重新转换的待办。不能声称“完全没有 repair 标志”，准确缺口是**安装完成/失败门不可达，未重新请求快照，定义到达本身不能恢复已丢掉的安装输入**。本轮没有运行完整 TickGoopRepair 或 Unity。

修改要求：

- 把安装结算从“本帧实际 dequeue 过格子”中分离；Installing 即便 queue=0 也必须检查本 claim。
- Expected>0 且不能完整转换/写入时，保存有界待办或进入显式重拉状态；不得发完整 Applied。
- 合法空光栅必须有明确的权威清理及结算语义。不能只取消 early return 然后 0==0 发 ACK，留下客户端旧格子。
- 安装中的停滞/不可解析状态必须有有界重试和可观测终态，不能无限卡住信用。

验收：全可解析、仅一个可解析、全部不可解析、定义表完全未到、全 EmptySlot、已有旧格子的空光栅、定义晚到、同 ID 重拉、换楼取消。

### S4-02：缓存快照复用失去确认哈希

位置：`src/EtgMultiplayerGoopBaseline.cs:243`、`:252`、`:426`、`:574`、`:728`、`:1599`。

`ReleaseSentBaselineAggregate` 在最后一个 transfer 完成后立即删除 hash。`goopBaselineLastDatagrams` 却还保留 30 秒，且地形序号未变化时 `SendGoopBaseline` 会走 reserve 分支。该分支只调用 `OpenBaselineTransfers`，没有重新登记 aggregate。

因此 A 安装完成后，B 在缓存有效期内请求同一快照，可以正常收完并安装，但合法 Applied 在 hash 查询处被拒；B 的信用要等超时而非确认释放。

离线反例执行了真实 HandleApplied 和 tracker，得到 `unconfirmed=True hashKnown=False halfRejects=1`。重开步骤直接调用 tracker，模拟已核对的 reserve 行为；**未执行完整 SendGoopBaseline 的 Unity 快照生成入口**。

修改要求：

- 把“可复用缓存持有引用”纳入 hash 生命周期，或在每次成功打开缓存 transfer 时从可信缓存元数据重新注册。
- 缓存、aggregate、floor、baselineId 必须一起有效/失效，避免只补一个散落调用。
- 同时保持原 S3-03 的“活跃 transfer 不被 8 条历史淘汰”，不能改回旧逻辑或仅扩大容量。

验收：A 完成后 B 重开；同一 peer 合法重开；缓存过期/更新；共享 A/B 中先完成一端；7/8 历史边界；断连/换楼/清理；错误 hash、旧 floor、旧 handle 拒绝。

### S4-03：安装期相同 ID 重复 Begin/Chunk/End 会叠加安装

位置：`src/EtgMultiplayerGoopBaseline.cs:884`、`:902`、`:923`、`:1134`、`:1164`。

相同 ID 的 Begin 只在 parts 字典非空时忽略。首次 End 已清空字典，又尚未 MarkVerified；小快照不触发 1536 格 backpressure，于是第二份同 ID 被重新组装。`DropSupersededGoopInstall` 只删除更小 ID，保留第一份同 ID 队列，第二份继续追加。

实测：首次 queue=2，重复后 queue=4。原 S3 桩按传入数量返回 written=4，产品门仍发 Applied；这只证明重复工作和账本问题，**不是实际 Unity 写入四次的证明**。真实 `GoopNativeRestoreBatch` 内部先用位置字典去重（GoopNativeAdapter:392），同一 batch 中重复坐标可能只返回 written=2，而 claimSeen=4，反而导致本来可成功的安装被拒。

修改要求：

- Installing 阶段相同 ID 的重传幂等：不重置 ledger、不追加已排队单元、不刷新无进展 TTL。
- “安装失败后的同 ID 重试”与“仍在安装时的重复传输”明确区分，前者仍必须可达。
- 新 ID 替换要同时处理队列、keep-set、claim、floor 和计数，不能只清 parts。
- 夹具的 restore 返回值应模拟真实按坐标去重契约，另保留 partial-write 注入。

验收：首次 tick 前重复整份；跨安装分帧重复；单独重复 End；重复 Begin 后不再来片；小/大光栅；失败后合法同 ID 重试；不得重复安装或被重复 ACK 虚假结算。

### S4-04：归属失配后第二次操作反而被允许

位置：`native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:697`、`:709`、`:2718`、`:2736`、`:3038`。

第一次 raw Close 发现 token mismatch，退休旧登记并返回 -14，符合预期。但同一 handle 再调用一次时，“未登记”被分类为 UNVERIFIED，调用方继续 raw Close。native 反例在原 Case09 后追加一次调用，得到：

```text
first: mismatch=-14, zero closes, foreign object alive
second: result=0, additionalClose=1, survivor=0
```

SendMessages 同样把 UNVERIFIED 继续放行；本轮动态见证只执行连续 Close，发送重入属于同源静态风险，应补独立测试。没有真实 SDK 误关闭实验，也未证明正常 managed 路径必然发起第二次 raw Close。

修改要求：

- 未登记、不具 token、已退休、有效 owned 必须区分。需要 compatibility/pre-claim 路径时限定明确的 listener/context 准入，不能对任意 raw handle 通用放行。
- 安全默认是没有可验证归属就拒绝操作；不能以“计数已增加”替代阻断。
- Send、Close、Accept/配置等写路径做同一契约审计；测试连续操作而不只测第一次。
- 若改变导出结构，C 头、DTO、loader、fake、probe、stamp 同步；内部修复不为升级而升级 ABI。

验收：mismatch→Close→Close；mismatch→Send；未知 handle；合法 pre-claim；owned 正常；正常 Gone；token 0；重新认领产生的新 token；失败消息释放守恒。

### S4-05：CloseContext 返回成功但 owned 连接仍存活且不能重试

位置：native bridge `:2267`、`:2295`；`src/EtgMultiplayerSteamBridge.cs:313`、`:319`。

`EgmCloseTrackedConnection` 已返回失败，但 CloseContext 不消费该结果；它在清理之前就使 context 无效，之后仍返回 OK。原 native Case04 用 `OpenFakeContext` 直接恢复内部状态，再调用 CloseContext，把桩恢复当成“可重试”。

本轮不插入 OpenFakeContext，执行真实导出顺序：

```text
CloseContext: first=0, tracked=1, SDK object alive
CloseContext retry: -12 (CONTEXT_NOT_OPEN), tracked=1, SDK object alive
```

managed 卸载会清零 token 并 Dispose native；没有下一帧/下次启动可供重试时，登记尚在不等于资源已安全回收。poll group/listener 的销毁返回值也没有汇总，需一并检查，但本轮只注入了连接 Close 失败。

修改要求：

- 明确“正在关闭/清理失败/清理完成”契约，至少不能返回成功掩盖残留。
- 保证不依赖新建 context 或再次游戏 tick 的有界清理/重试路径；无法清理时显式故障并保持必要所有权状态。
- managed 不能在尚有 native 持有资源或回调风险时无条件卸载 bridge。失败处理不可退化为 raw-close foreign handle。
- 修改 Case04：只能通过公开导出或真实 managed 卸载入口重试，禁止重写 g_context 冒充产品恢复。

验收：一次失败后可重试、持续失败有界终态、混合 owned/foreign、listener/poll 失败、重复卸载、部分安装失败、无后续 tick；close结果、live计数、sink/buffer释放共同对账。

### S4-06：0x9D 重发只包含同 token 的第一批移除

位置：`src/EtgMultiplayerChestCarry.cs:51`、`:54`、`:795`、`:830`、`:878`。

一次宣告最多 4 条，一帧最多生成 2 条。`ProcessHostCarry` 每批独立构造 `placed` 并广播 Remove，然后调用 RememberHostCarryResolve。后者发现 token 已存在就 return，所以只保存第一批。

当 ordinal 0/1 已到、2/3 的移除包丢失，重发宣告最终只得到 0/1；客户端对它们幂等跳过，2/3 永远补不齐，30 秒后停止重试。局部缓存桩已证明第二批被忽略；**本轮未执行真实 SpawnCarriedChest，也未以标记数组冒充合法 wire 数据**。

修改要求：

- 按 token 保存全部已决 ordinal，或保存完整有界批次集合，重发时覆盖累计结果。
- 不能只把“首包保留”改成“末包覆盖”，否则丢第一批仍不能恢复。
- partial placement 仍在 host registry 中时，也应能补已成功部分；核对 currently `stillRegistered` 只回 AckDuplicate 的分支。
- 结合 owner/session 和现有 token 生成契约核对键，不能假设任意多 peer 的 token 自然全局唯一；避免顺手改 wire。

验收：4 项分两批、分别丢第一/第二/两批；部分生成失败后跨楼补齐；重复回执；多 peer；128 条历史压力；不重复生成、不重复扣本地缓存。

### S4-07：真实 bulk 验证提前退休 tracker，且没有验证 governor 准入

位置：`native/steamnet_bridge/managed/SteamPairHost.cs:354`、`:371`、`:387`、`:422`；对照 `src/EtgMultiplayerGoopBaseline.cs:809`、`:818`。

RunBulkPhase 本地发送游标完成后立即 `tracker.NoteApplied(...)` 并采集全零账本，之后才进入等待 BulkReceipt 的循环。因此它证明的是“本地模拟确认能够释放 tracker，然后远端确实回报字节”，不是“远端确认之前信用始终保留，正确回执驱动退休”。

它虽然创建真 governor，却只 BeginFrame 一次，不走产品 `TryReserveWorkFor`，忽略 PrepareCurrent 的 bool 返回。48 KiB 负载低于 64 KiB submit 窗口，也没有多 peer 或竞争工作。真实报告中 wouldBlocks=0，不能据此宣称拥塞/预算/公平性已验证。

修改要求：

- 只有校验正确 peer/token/轮次/transfer/floor/字节/hash 的回执才调用 NoteApplied。
- 明确记录 receipt 前 ActiveCount/SnapshotBytes/IsUnconfirmed、receipt 后账本；等待期间同 peer 新 transfer 应被信用拒绝。
- 超时或失联走 suspend/abandon，不提前伪造 Applied；失败报告保留已完成轮次和当前 ledger。
- 宿主调用实际工作准入与逐帧预算，尽量复用产品 pump；如只覆盖记账，就明确报告 `ledgerOnly`，不要称完整 governor 验收。
- 保留 BulkReceipt 的双端对账；对端消失本身仍不能证明回执送达。联合核对必须依赖 host 真实记录到的 receipt，不能仅接受 join 的 peerClosedAfterReceipt。

验收：延迟/缺失/错误/重复/旧轮次回执；本地 Sent 但无 remote receipt；信用在回执前不释放；>64 KiB、WouldBlock、PrepareCurrent=false、预算耗尽正常续帧；多 peer 后续单列。

## 3. 实测证据与边界

基线目录：`build/next-round/s4-review-20260929/`。

| 本轮执行 | 结果 | 边界 |
| --- | --- | --- |
| `tests/test_s3_baseline.ps1` | 18/18，harnessMismatches=0 | 抽取式产品方法 + Unity/native 边界桩 |
| `native/steamnet_bridge/tests/run_registry_fixture.ps1 -PostFix` | 102/0 | 完整 native 源码 + SDK 桩 |
| `tests/test_v04_retransmit.ps1` | 42/0 | helper + source pins，不是完整生成链 |
| Python `unittest discover -s tests/steam-pair` | 17/17 | 离线工具测试，打印 DEPLOYED 来自 mock，不是真部署 |
| 新增 Goop 见证 | 4/4 缺陷场景观察成功 | unknown-only、EmptySlot、重复入队、缓存重开 |
| 新增 native 见证 | 2/2 缺陷场景观察成功 | 第二次误关、清理失败无法直接重试 |
| 新增 carry 见证 | 第二批被忽略 | 仅缓存 helper + 静态 producer 链 |

最终新增见证及输入 SHA256：`build/next-round/s4-witness-20260929-123419-018/`，包含 `inputs.csv`、`review-managed.log`、`review-native.log`、`review-carry.log`。**这些见证 exit 0 表示成功观察到缺陷，不是产品正确性通过。**

审查辅助源码：`docs/review-s4/ReviewWitnesses.cs`、`ReviewNative.cpp`、`ReviewCarry.cs`、`run_review.ps1`。

`run_review.ps1` 读取本轮冻结抽取源/native 镜像，输出到新的时间戳目录；它用于复现本次审查。下一 agent 要把断言转为正确行为，并重新抽取当前/修前源码做双跑，不能只反复运行冻结 EXE 当作修后测试。

当前补充脚本可从 PS7 运行：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' `
  -NoProfile -File '.\docs\review-s4\run_review.ps1'
```

初次编写见证时零 chunk/零 cell 的 Begin 未通过 wire 校验，因此没有采用它；最终 Empty 用例是合法的一块 256 格 EmptySlot 光栅。native 编译有 SDK 头文件代码页警告，无编译错误；没有改头文件编码来消警告。

本轮未重新 BuildOnly、R12/R13、未重跑 live。444 项候选输入无变化，此处不是以旧 PASS 冒充新产品构建。候选对账在 `candidate-audit.csv`。既有文档里 V01～V05 的“完成”应按下述门槛重新细分，而非抹去已有实验。

## 4. 下一轮详细执行计划

### Q4-00：接手与冻结

1. 读本报告、09-28 清单、原迁移进度顶部及最后两次 VM 章节；以当前磁盘和 hash 判定版本。
2. 有 `.codegraph` 先用 CodeGraph；漂移则读磁盘，不擅自重建索引。全程 PS7、NoProfile，禁止自动回退 5.1。
3. 备份本批将改的源/测试，建立新的不可覆盖输出目录；记录候选 444 项及 native/managed宿主/工具/测试各自 hash。
4. 复跑上述基线和本次缺陷见证；改成“正确行为必须 PASS”的修复回归，保证原源码会失败。夹具契约差异单列。
5. 不部署、不变默认、不删 Legacy、不改零售 AppID/DLL；保留 UDP 和 C#5/旧 Mono。

交付：基线 manifest、每条反例的修前失败结果、修改范围。完成后才进入修复。

### Q4-01：Goop 状态、幂等、缓存生命周期

共同处理 S4-01/02/03，避免三个补丁各自重置同一状态。

1. 先明确状态与不变量：Assembling、Installing、InstallFailed/RetryPending、Applied；cache owner 与 live transfer owner 分开。
2. 拆分安装 drain 与 finalize；空队列照样运行 finalize，空光栅验证清理结果。
3. 同 ID 安装中重传不改变 claim；失败后重试先释放旧队列/keep-set 再接受一次。
4. 缓存复用携带可靠 aggregate 元数据；最后一个 peer 完成不破坏有效 cache 的后续重开。
5. 补真实 restore 去重/partial-write 语义，避免假写入数使测试误绿。
6. 回归 S3、S2、V01、V02、Goop wire/原生 adapter 相关套件。

完成门：S4-01/02/03 反例转正且旧正常用例全绿；发送/组装/安装/已确认/缓存字节均有明确硬上限与回收出口。若完整队列硬上限仍缺，单列为未关闭项，不能写整体离线门已过。

### Q4-02：native 所有权与关闭失败

共同处理 S4-04/05。

1. 写出 handle 状态与写操作许可表；不以 token 0/缺记录作为任意操作许可。
2. 补连续 raw close/send 和 checked→raw 组合反例；正常 pre-claim 连接有窄且可审查的准入证明。
3. 定义 CloseContext 失败结果及可重试状态，纳入 connection/listener/poll/message/sink。
4. 调整 managed 卸载：依据真实清理状态做故障报告与必要保留，禁止“清零引用即资源干净”。
5. 复跑 native 102 项扩展版、adapter、loader、V02/V05、部分安装/无后续 tick。
6. 若改 ABI，统一重生成所有绑定和 stamp；若 ABI 不变，也产出新的 source/binary hash，不混用旧 DLL。

完成门：不靠重置 fake context；未知/失配永不伤及新对象；持续失败有界且不假报 clean；所有资源账本能解释。

### Q4-03：事务生产者重发

先修 S4-06，再处理已有 0x5A 未闭合边界。

1. 用真实 ChestCarryWire 与 ProcessHostCarry 抽取入口，生成 4 条分两批的合法 Remove。
2. 缓存累计结果/批次；已注册但部分完成时可重放成功的 ordinal，不重复生成。
3. 逐批丢失、duplicate、跨楼、owner 清理、历史淘汰覆盖。
4. 对 pickup 撤回补真实 HandlePickupDropAck→TickPendingDropRetracts→HandlePickupRetract→Remove 的组合，而非只测 helper。
5. 0x5A 当前三次全部拒发后摘表，并明确日志写“host copy stays until teardown”。确定耗尽后是可靠补偿/恢复还是显式失败；不能把三次尝试视为不可丢已保证。
6. 重复 DropAck 不应重置撤回次数/再次走普通销毁分支；作为待验证边界先建反例，再决定最小修法。

完成门：4 项缓存全覆盖、失败最终可恢复或显式隔离；V04 表里的“业务兜底”有入口级测试支撑，不只 source pin。

### Q4-04：宿主与核对器

修 S4-07，保留已有宿主，不再另写一套。

1. AwaitingReceipt 时保留 tracker，正确远端回执后再 NoteApplied；无回执不释放安装信用。
2. 补 receipt 前/后状态和时间字段，失败轮次也进入 result.json。
3. 按帧驱动工作预算；加入 PrepareCurrent 失败、WouldBlock 和 65/128/256 KiB；报告哪些场景实际触发。
4. retired receipt 测试必须验证真实产品身份/transfer 校验，不仅依赖宿主特设的“看到第一条旧 384 回执就忽略”分支。
5. 核对器增加负例：提前 Applied、没有 receipt 的零账本、没有预算准入、失败缺轮次；旧报告继续可读取但注明旧证据范围。
6. `scope` 在 bulk disabled 时不再仍声称每轮有 bulk；plan 的 cycles/bulk 参数与结果相互核对。

完成门：离线正负例、包六文件/hash/投递工具测试通过；修后同包构建，但未经授权不启动 live。

### Q4-05：重新整理 V 项与离线发布门

- V01：结构上不可达的 receive-overflow 分支是分析结论，不等于通过了那条恢复链；用可达的可靠丢失注入串联真实业务恢复入口和新基线安装。
- V02：加入本轮 context 失败后无 tick、无 fake 重开、最终卸载组合。
- V03：128 个同时活跃连接的上限不自动证明事件队列永远不溢出；给出队列容量、每连接事件数、回收重用、pump 顺序的明确上界或可达反例。
- V04：producer 入口、接收公平性、工作预算和 SendResult 消费分项列证据。
- V05：安装/组装队列界限、token 写路径、导出/DTO/probe 契约逐条对账；D6 不能继续在“全完成”脚注中悬空。

回归集合：S2/S3/S4、Adapter、Native loader、准入/绑定/发送边界/checkpoint、V01～V05、策略门、受影响 UDP。最后一次产品修改后 BuildOnly、生成新候选、R12/R13。脚本若只支持 5.1，优先小步 PS7 兼容并复核行为；未解决则明确 BLOCKED，不绕过限制。

完成门 A：本轮缺陷修复 + 可达跨层正确性 + 构建回归通过，所有未覆盖边界明确列出。仅此不代表 B/C/D。

### Q4-06：获授权后的真实 480 回归

1. 只读预检当下双方 Steam 身份、正在运行应用、worker 用户/Session/心跳；不沿用旧 Session 常量。
2. 复用现有 VM/PS7/worker、六文件包、`run_guest_pair.py`；新包显式选择本批 bridge，两端同 hash。
3. 先一轮正确回执，再三轮/五轮；分别执行 bulk=0、48 KiB、超过64 KiB；交换 host/join。
4. 加入仅测试宿主可控的回执延迟/缺失、连接关闭/重连；不擅自改系统防火墙或宿主网络。
5. 每次联合核对必须匹配两端 run/身份/包/计划/负载/回执/资源，无单端 PASS 替代。
6. worker 中断/部分结果恢复和重启恢复需另列授权与验收；不会因本计划自动获准重启 VM。

完成门 B：修后 adapter/tracker 真实回执与失败恢复证据成立。继续标记 productVerified=false，直到真正连接游戏安装链。

### Q4-07：游戏、四端、弱网及最终迁移

1. 有效许可、部署与启停游戏需用户单独确认；不改零售 AppID、不复制账号令牌、不绕许可。
2. 311690 一主一客先验收大厅、入局、Goop 完整/空/晚定义安装、换楼、断连恢复、箱子分批与 pickup 撤回。
3. 一主三客：慢 peer、公平调度、状态/event/bulk竞争、每端独立安装确认，其他 peer 不被单连接故障拖垮。
4. 真实网络场景分别记录 LAN、公网 NAT、路由观测、延迟/抖动/丢包、帧时间与队列峰值；unknown route 不能改写成 SDR PASS。
5. 对比 Legacy/UDP 受影响行为，完成清理和长时间内存稳定性。
6. C 门通过后才讨论 F01 删除 Legacy/切默认；删除后重建候选并重跑运行时矩阵，D 门单列。

## 5. 台账与交接规则

下一实施 agent 更新原 `SteamNetworkingSockets迁移进度_2026-09-27.md` 顶部的当前状态，同时保留历史章节。不把第三轮“四项修复”改写成从未修过，而是追加第四轮边界回归。

09-28 后续清单的 S3/L01“未修”与当前真实状态不再一致，下一轮应加“后续审查入口”说明，保留原实测失败证据；不能继续从旧起点重做。

每批记录：编号、修前根因、修改入口、源/二进制/runner hash、正确性断言修前失败和修后通过、实际命令/日志、PASS/FAIL/BLOCKED/NOT_RUN、桩与真实边界、部署状态、下一任务。

启动提示词见同目录 `SteamNetworkingSockets第四轮启动提示词_2026-09-29.md`。
