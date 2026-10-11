# 四人联机 Mod 对抗式审查

审查完成日期：2026-09-12（北京时间）。审查对象：2026-09-11 23:10 恢复点及现场工作区。审查方式：读取源码、测试驱动、历史运行产物，核验归档 DLL 和部署 DLL 的 SHA256；未启动游戏、未重建或部署、未修改产品与测试。

## 一、结论与问题清单

**发布判定：未满足计划，不能把现有 PASS 等同于 §11.4 发布通过。** 有真实实现和有效的局部回归，但存在测试假阳性、产品事务与生命周期缺陷，以及缺失的时序设计。尤其是用户补充的“角色持续无意义撞墙”，在驱动中有直接对应的控制路径，不应归入机器噪声。

以下 P1 表示应在继续发布验收前处理，P2 表示需明确限制、补实现或补证据。静态反例表示由代码可推出的执行路径，不冒充本次已完成的游戏内复现。

| 优先级 | 问题 | 位置与后果 |
| --- | --- | --- |
| P1-01 | 自动游玩会撞墙，并把超时当成功 | [战斗直线移动:1114][s-move]；[战斗计数:1095][s-clear]；[下层计数:1216][s-descend]。战斗 20 秒超时仍计“清房”；没电梯或没成功换层也增加 `descended`。路线、清房、下层的验收证据被污染。 |
| P1-02 | 新增业务队列越过会话/楼层屏障 | [环境请求:492][s-envreq]只保存内层包和 slot；[清理:1481][s-envclear]不清主机新队列；[Blank:137][s-blankqueue]及 relay 也无 generation 和清理。旧事件可在新层执行，或被重新套上新层信封广播。延后命中队列也有同类缺口，见 [Combat:421][s-hitdrain]、[重置:608][s-hitreset]。 |
| P1-03 | Blank 请求不可靠且不幂等，16 序号窗口不能证明只执行一次 | [Blank:74][s-blanksend]客户端只发一次；[154][s-blankrequest]主机无请求事务 ID/去重；[171][s-blankdedup]广播窗口只能挡住最近 16 个值。丢包漏清屏、重复上行重复清屏、17 个事件后迟到重发再执行均未解决。 |
| P1-04 | Blank 扩大 hook 后，事件语义仍被丢失，部分入口仍未覆盖 | [Blank:64][s-blankhook]丢弃 `overrideCenter`、半径、持续时间、破墙/破物等参数；[201][s-blankapply]使用接收端 `PrimaryPlayer` 重放。远处触发变成脚下触发，强化 Blank 使用了错误背包。Table Tech 实际走 [TableFlipItem:337][n-table] 的独立入口，不经过此 hook。 |
| P1-05 | 环境伤害重试可重复扣血，邻近状态可错误结束未接纳请求 | [Environment:711][s-envsend]固定 revision=1、按物体 ID 存最后一个请求；[513][s-envapply]每次直接 `ApplyDamage`；[741][s-envack]任意 3 单位内状态清除请求。重复包不是事务去重，旁边物体的回复也不是本事务成功。 |
| P1-06 | 收包/排队统计与实际执行脱节，严重停顿可能被过滤 | [Profiler:359][s-profilepacket]在 handler 返回时结束排队计时，未覆盖随后业务队列；[489][s-profileframe]把任意 >500ms 帧当加载帧排除；GC 优先分类也不能排除 Mod 分配诱发 GC。`netStalls=0` 不等于“没有 Mod 导致的停顿”。 |
| P1-07 | 发布条件被实际放宽，且“20 分钟”驱动只有 900 秒 | [驱动:82][s-roundsoak]；[场景:1577][s-gates]和 [runner:769][s-runnergates]在**普通负载** `frameP50>14ms` 时跳过 `rxP99<=4ms`。该豁免不是计划 §11.3.6 的超载豁免。 |
| P1-08 | 墓碑容量淘汰会重新开放已删除实体的创建路径 | [World:52][s-tombstone]满 8192 即删最旧墓碑；[Mod:888][s-enemyspawn]只依赖当前墓碑拒绝迟到定义。删后灌满墓碑再重放旧定义，可重新创建同 ID；与 §6.4 明确禁止的策略相反。 |
| P2-09 | §6 时序设计没有完成 | [Mod:1248][s-enemyseq]实现敌人 uint 比较，但 [Session:238][s-playerstate]玩家位置无序号；[InterpEntity:1130][s-interp]仍按固定 interval 推速度；无源端模拟采样时间、时钟映射或独立 3 样本历史。不能以 I/O p95 低为由归入可选 C 批。 |
| P2-10 | 负载名称无法证明 B/2B/5B，重武器指标并非实测弹量 | [Stutter:528][s-heavy]用 `projectiles.Count/cooldown` 推算；原版 [ProjectileModule:311][n-projectilemodule]从该列表选择单个弹种，列表长度不通用地等于齐射数。实际四端用“小写字母r”；缺包/字节/活跃弹/出生峰值的 B 定义。 |
| P2-11 | 网格只有一份未完成帧，750ms 超时偏离 §6.6 | [Meshes:357][s-mesh]新 sequence 直接抛弃前一未完成帧；[566][s-meshexpire]超时 0.75s，且收到片段可刷新。乱序交错可使本可完成的帧一直无法发布。完整帧发布本身已做，不能把它等同于整条设计完成。 |
| P2-12 | 公平性、容量和证据驱动仍有缺口 | 环境是全局 FIFO 64，不是按连接轮转；[Pump:1931][s-pump]延后分支不增加 `processed`，200 数据报共同计数未落实；无原始缓存 2MiB 硬上限。重试驱动最多跑 3 次而非文档称的重试一次，并可把合法重启的 CPU 计数回落误判成挂死。 |
| P2-13 | HUD 修复方向合理，但状态作用域和图标恢复没有验收 | [ConsumablesHud:27][s-hud]无会话作用域，强制子控件可见；不处理前厅改过的 `SpriteName/Size`。当前测试证明地牢内数值/可见性，不证明前厅往返、原生隐藏 HUD 或非联机状态。 |

## 二、审查基准与证据身份

实际存在的根目录是 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`。请求中写的 `multiplayer\_mod` 不存在；[计划][plan]内链接也指向实际目录。按要求先读计划，再读 [PROGRESS 最新块][progress]、[PROJECT_STATUS 最新块][status]，旧恢复块仅作历史证据，不覆盖最新块。

根目录没有 `.codegraph/`，故未使用 CodeGraph。`git status --short` 返回不是 Git 仓库；**无法仅凭现场证明历史上某次变更“只改文档”，也不推断修改意图。**

现场哈希：

| 产物 | 核验结果 |
| --- | --- |
| [build DLL][dll]、[部署 DLL][deployed] | 均为 `CE39D6BA1E3485D241A051D1A4B231F678C0F95D7366F36670EF01BC9F7B7F70` |
| [分发 ZIP][dist] 内 `BepInEx/plugins/EtgMultiplayerMod.dll` | `7F5FF2E78333C39CC5ABDE5606BDEC578D998E127AA680BFBF295B3F045FE746`，尚未更新 |
| [environment 单跑归档][e-env-old]、[vitals 单跑归档][e-vitals-old]中的 DLL | 均为 `FD16037A5CA4F39EAD17484516BE15A39D883F7657B7B128AE4FA9390A8521E6`，不是当前 DLL |
| [2x-load 单跑归档][e-load]中的 DLL | `CE39D6BA…`，与当前一致 |
| [最新 smoke 清单][e-smoke-manifest] | 18:31 的 `7F5FF2E7…`；[结果][e-smoke]为 596/596；未找到 `CE39D6BA` 的 smoke manifest |

源码中的 [ProtocolRevision:15][s-protocol]确为 15；[快照常量:65][s-record]为 16B/条、74 条/chunk。长度为 `8+74*16+12=1204B`，不是含信封 1192B。计划说“约 1200B”，4B 超出不是主要缺陷，但若要求严格不超过 1200B，应取 73 条。

### 当前整轮实际覆盖

[b10-round-summary][e-round]确为 22:43:53、`CE39D6BA…`，只有 7 条成功记录，未出现完成标记。下表逐项核验当前 `case-b10-*.log` 的运行目录及归档 DLL，防止把旧日志拼成当前整轮。完整路径均在 [build 目录][build]与 [four-player 目录][runs]下。

| 用例 | 当前 case 日志指向的目录名 | 归档 DLL 前缀 | 日志结果 / 当前构建覆盖 |
| --- | --- | --- | --- |
| exploration | 20260911-224353-766 | CE39D6BA | PASS，当前 |
| vitals | 20260911-224455-504 | CE39D6BA | PASS，当前，131/122/122/123 |
| environment | 20260911-224610-695 | CE39D6BA | PASS，当前，110/109/105/105 |
| spectre | 20260911-224715-540 | CE39D6BA | PASS，当前 |
| meshes | 20260911-224824-983 | CE39D6BA | PASS，当前 |
| lifecycle | 20260911-224931-985 | CE39D6BA | PASS，当前 |
| boss | 20260911-225114-130 | CE39D6BA | PASS，当前 |
| reconnect | 20260911-225247-498 | CE39D6BA | 无最终 PASS，不计失败结论，也不计通过 |
| host-resume | 20260911-214737-774 | FD16037A | 旧版 PASS，当前待跑 |
| shots | 20260911-214934-566 | FD16037A | 旧版 PASS，当前待跑 |
| pickups | 20260911-215033-618 | FD16037A | 旧版 PASS，当前待跑 |
| pause-exit | 20260911-215218-718 | FD16037A | 旧版 PASS，当前待跑 |
| 2x-load | 20260911-215313-558 | FD16037A | case 日志仍是旧版失败；另有当前构建 20260911-224055-038 四端通过 |
| overload-5b | 20260911-215558-581 | FD16037A | 旧版失败，不能以当前已改断言算复跑通过 |
| cache-flood | 20260911-215845-168 | FD16037A | 旧版 PASS，当前待跑 |
| outage-0.5s | 20260911-220202-173 | FD16037A | 旧版失败，当前待跑 |
| outage-2s | 20260911-220447-454 | FD16037A | 旧版失败，当前待跑 |
| gameplay-20min | 20260911-220733-392 | FD16037A | 无最终 PASS，当前待跑；驱动本身是 900 秒 |
| gameplay-weak-80ms | 20260911-205335-712 | DAFA68D0 | 更早版 PASS，当前待跑 |

当前候选覆盖是“整轮 7/19，加一条独立 2x-load”，不是当前 19/19。中断原因是否确由用户暂停，产物只能证明未完成；用户原因取自最新说明，不以其替代运行结果。

## 三、计划偏差矩阵

判定口径：“已满足”只用于该窄项已有实现与对应证据；“部分满足”不代表发布通过；没有当前构建证据时在单元格中明确指出。

### 3.1 设计、预算与逻辑

| 计划条目 | 实现位置 | 断言/测试 | 证据文件 | 判定 |
| --- | --- | --- | --- | --- |
| §6.1 敌人每实体序号、回绕、交错 | [Mod:1248、1264][s-enemyseq]；按实体而非全局新旧 | [WorldRuntimeTests:93][t-world]覆盖 id=0、乱序、uint 回绕、跨实体、出生前姿态 | [smoke 596/596][e-smoke]仅 7F5；当前 [vitals][e-vitals]等提供回归而非全部边界 | 部分满足：算法存在，当前边界 smoke 未跑 |
| §6.1 全部实体键含连接/会话/楼层隔离 | [World:214][s-envelope]有会话/楼层校验；[Session:238][s-playerstate]玩家无位置序号；业务队列丢失隔离信息 | World 会话隔离测试存在；没有新队列非空时切层断线断言 | 当前 [lifecycle][e-life]正常流程通过 | 部分满足；新增队列路径未满足 |
| §6.2 最多 2 pending 与独立 3 样本历史，真实采样差 | [PendingEnemyPose:126][s-pendingpose]仅一份；[InterpEntity:1130][s-interp]两位置、固定 interval | 没有 3 样本、间隔不等、丢中间样本的速度断言 | 未找到对应产物 | 未满足 |
| §6.3 三种时间、跨机映射、暂停/慢动作 | [SampleArrivalTime:1845][s-arrival]只做本机 `now-queueDelay`；[快照编码:1238][s-seqencode]只有 seq | 没有源端模拟时钟、映射误差、暂停/慢动作伪时钟断言 | rx/queue 摘要不是源端采样证据 | 部分满足：本机锚点修正有，核心源端时序无 |
| §6.3 协议不混版 | [Identity:15][s-protocol]15；按新快照长度解码 | Identity/World smoke 有版本校验 | [旧 smoke][e-smoke]，四端当前 DLL 同版 | 已满足版本升级窄项；当前拒旧版专项仍应补跑 |
| §6.4 墓碑、定义依赖、出生/删除补偿 | [World:52][s-tombstone]8192 淘汰/600s 清理；[Projectiles:410][s-projectilecreate]仍强依赖活 owner | [PlanARuntimeTests:102][t-tombstone]仅未淘汰时删后重放；无满容量后重放、死 owner 迟到弹 | [旧 cache-flood][e-flood]要求淘汰计数>0，却不检查被淘汰 ID 复活 | 部分满足；墓碑策略违背明确不变量 |
| §6.5 危险弹创建、碰撞与保守外推 | [Projectiles:255][s-projectilemove]最多重试前24个 pending、0.75s；大误差直接移位并 Reinitialize | ProjectileRuntimeTests 有方向/速度接受测试；vitals 有受伤 | [当前 vitals][e-vitals]；无时间对齐轨迹、出生延迟分位数 | 部分满足 |
| §6.6 完整网格、两未完成帧、250ms、全局字节 | [Meshes:326][s-mesh]只完成才发布，4MiB顶点预算；仅一未完成版本；[566][s-meshexpire]750ms | [PlayerMeshRuntimeTests:139][t-mesh]有缺片/乱序/渲染；无4MiB耗尽断言 | [当前 meshes][e-mesh]通过；旧 smoke | 部分满足，不能称整条 §6.6 完成 |
| §7.1 0.5ms分类、2/4ms总预算、逐项检查、200共同计数 | [Pump:1879][s-pump]2ms软/3ms硬，handler间检查；延后业务另计数限额；延后包不计processed | [PlanARuntimeTests:78][t-budget]只验证分类函数，不是实际泵预算压力测试 | [2x-load A][e-load-a]rx p95/p99=0.25/0.75ms | 部分满足；预算覆盖与计数不符 |
| §7.1 原始1024包或2MiB、可靠每连接256/256KiB、公平 | [Pump:1830][s-pumpcap]仅包数；[Combat:42、70][s-hitfair]仅命中分连接；[Environment:133][s-envdrain]全局64 FIFO | 无全消息类别公平/字节界限测试；命中排队拒绝字段未被 tests 引用 | 2x-load `hitsDeferred=0 hitQueueMax=0`，未触及公平路径 | 部分满足，不能用该跑证明调度公平 |
| §7.2 容量不足不ACK、失败可见、B/2B无可靠溢出 | [Combat:348][s-hitqueue]满时不ACK且计数；[Environment:504][s-envreq]满时静默返回 | 没有 `hostHitsQueueRejected==0` 或环境拒绝断言；环境靠附近状态“结束请求” | 四开 PASS 无上述计数证据 | 部分满足，整体门槛未满足 |
| §7.3 发送频率、自包含、去突发、复用 | [Mod:1195][s-snapshot]敌人分片、广播复用；[Projectiles:227][s-projectiletick]周期发送、立即出生 | 现有同步回归，不等于B向量压力证明 | 当前七项正常回归、独立2x-load | 部分满足；1204B需如实计入信封 |
| §8.1 环境总期限 | [Environment:765][s-envdeadline]5s判断；[886][s-envretry]重试；[711][s-envsend]新攻击覆盖同物体计时 | [PlanARuntimeTests:23][t-envdeadline]覆盖时间决策，不覆盖同物体持续新攻击/真tick调度 | 旧 smoke | 部分满足：实际重试由0.75s环境tick调用，并非每0.35s；未有事务隔离 |
| §8.2 3B删除回复 | [World 的删除构造][s-enemyremovebuild]、[Mod 删除接收][s-enemyremove] | [PlanARuntimeTests:55][t-remove]真接收校验器+旧格式拒绝 | 旧 smoke，当前世界回归无报错 | 已满足格式窄项；当前 smoke 待补 |
| §8.3 环境索引 | [Environment:64][s-envindex]楼层索引、负缓存、按kind扫描预算 | 环境四开、Plan A索引测试 | [当前 environment][e-env] | 部分满足：正常路径证据有，动态复用/弱网当前全面证据不足 |

### 3.2 §11.1 / §11.2 专项

| 计划条目 | 现有测试位置 | 证据/缺口 | 判定 |
| --- | --- | --- | --- |
| §11.1 分包、多实体、乱序、回绕 | [WorldRuntimeTests:93][t-world]、[Plan A:288][t-projectileseq] | 单实体包交错及比较器有证据；未见超过74敌人/24弹的整轮分包记录完整集合断言；当前 smoke 未跑 | 部分满足 |
| §11.1 同伤害事务重发100次，新攻击仍生效 | [CombatRuntimeTests:130][t-combat]已有敌人伤害仲裁 | 不能外推到无事务ID的环境请求和Blank；本次新增队列满/重试边界无证据 | 部分满足 |
| §11.1 单慢handler定位、共同预算、伪时钟、带队列切层 | [Plan A:187][t-profiler]主要验证计数器 | 没有真实慢handler故障注入、frame500ms、队列非空切层/断连断言 | 未满足 |
| §11.2 基线/候选同种子同武器同房间，直线弹均速误差≤5% | [ProjectileRuntimeTests][t-projectile]可检查实例和方向，不是对齐轨迹 | 缺基线/候选逐实体采样与速度比较文件；普通FPS摘要不能替代 | 无法核验；需轨迹与参考伤害记录 |
| §11.2 转弯/加速/追踪/分裂/环形/黑弹/清屏/Boss/激光/拖尾 | [boss][e-boss]、[meshes][e-mesh]、[environment][e-env]有部分真实流程；shots当前未跑 | 有专项，不是完整弹型和碰撞组合矩阵 | 部分满足 |
| §11.2 定点命中/擦边/翻滚/护甲/倒地救援 | [Vitals:67][t-vitals]、lifecycle | 定点伤害、护甲、救援存在；没有系统的擦边/翻滚穿弹参考轨迹与次数一致性断言 | 部分满足 |
| §11.2 子弹先于定义、死owner活弹、同帧生灭、创建积压、终态延迟 | [Projectiles:410][s-projectilecreate]仍依赖活owner | 没有当前专项证据；“画面有弹”和队列总p95不等于此项 | 未满足验收 |

### 3.3 §11.3 负载与网络

| 档位 | 驱动/实现 | 断言与产物 | 判定 |
| --- | --- | --- | --- |
| 1 直连20分钟 | [run_b10_round:82][s-roundsoak]传900s；[Stutter:232][s-soakloop]按该时长结束 | 只验 `frames>=seconds*20`；撞墙、传送、假清房也计入时长；当前无完成产物 | 未满足 |
| 2 单程80±20ms、3%、乱序+重复 | [UdpFaultProxy:65][s-proxy]有丢包及±latency/4抖动，可产生乱序，**没有复制数据包分支** | [旧代理统计][e-proxy]三路80/20/3有效，未测实际送达延迟；当前构建未跑 | 部分满足；重复包档未实现 |
| 3 单程150±50ms、10% | 同代理固定latency/4，150时±37ms而非±50ms | b10没有此档；也无当前产物 | 未满足 |
| 4 0.5s/2s断流 | [Stutter:660][s-outage]双向拦截、集合恢复、陈旧序号；[ACK观察:1640][s-ackobserver]只查同序号不同伤害值 | 当前两个case指向旧版失败；相同值重复应用不会触发ACK冲突计数 | 部分满足；当前待跑，防重复断言不足 |
| 5 B/2B真实峰值 | [run_b10:72][s-roundload]24敌，120s；[Stutter:528][s-heavy]算出的gunBps | [2x-load][e-load]四端有输出；无已定义B的四维峰值，不测实际每帧出生，排队未触发 | 部分满足，不得宣称已覆盖2倍真实峰值 |
| 6 5B超载保护 | [run_b10:73、77][s-roundload]48敌、另有合成ID洪泛 | 48敌未核验为5B；[VerifyCapacityTier:629][s-capacity]只在flood启用时运行，普通48敌档不验缓存；C只证明另一进程在主机发出的洪泛下存活，不证明恶意客户端入站抢占公平 | 部分满足，当前两档未复跑 |
| 正式发布真实四机 | 四开由本机共享文件驱动 | 无四机/公网产物；同机CPU/渲染/loopback不能外推 | 未满足 |

### 3.4 §11.4 每一条发布门槛

| 门槛 | 实际实现/断言 | 证据 | 判定 |
| --- | --- | --- | --- |
| 主线程收包正常p95≤2、p99≤4ms，单项归因 | [PerfReceive:199][s-perfreceive]只包围Pump；[场景][s-gates]/[runner][s-runnergates]有p95，但p99有14ms豁免；deferred Blank/环境/命中未纳入该总成本 | [A/stutter.txt][e-load-a]0.25/0.75ms真实；不能解释为完整网络业务p99 | 部分满足 |
| 本机排队p95≤1帧/p99≤2帧，危险弹出生/终态单列 | [ProfileDatagram:367][s-profilepacket]计到handler结束，不计后续业务执行；只主机场景调用排队门槛，runner未验客户端delay；无危险弹/终态分布 | 当前四端delay=0是已测区间量化值，不证明所有队列为零 | 未满足完整门槛 |
| 同负载整帧p95/p99明显优于卡顿基线，加载单列 | [Stutter:1568][s-gates]只是p95≤40ms；p99仅输出，未与同负载基线比较 | 当前主机14/19/24ms，但场景/武器/驱动已改，不构成成对基线 | 无法核验改善；断言未满足要求 |
| 不再由网络反复制造>50ms停顿 | [Profiler:489][s-profileframe]把>500ms排除，GC优先；插件当前Update耗时与帧间隔不能直接当独立因果证明；hook/异步原生工作不全在Update计时内 | 当前主机35个>50ms，ours=0、调度18、other17；存在启发式分类，不是每帧因果证据 | 部分满足；不能按ours=0判定归因清楚 |
| 无持续积压/倒退/漏实体/删后复活/慢弹/隐形或重复伤害 | 多个功能回归、敌人seq成立；新队列/墓碑/玩家时序存在反例 | 当前7项与2x-load是局部证据；无完整参考碰撞/轨迹比较 | 未满足 |
| B/2B可靠队列无溢出，确认和恢复收敛，失败不静默 | 无 `hostHitsQueueRejected`、环境队列拒绝为0的断言；环境按附近状态结束请求；Blank上行无ACK | 当前2x-load命中deferred=0，根本没测拒绝/公平分支 | 未满足 |
| 所有队列/分片/去重/墓碑生命周期，20分钟不无界增长 | 部分容器有上限/按层清理；新增队列漏清理；[memMB][s-metrics]只是托管内存瞬时值；flood只采3个敌人容器，每0.25s采样 | 没有当前20分钟内存斜率、所有容器峰值和切层回落断言 | 未满足 |

## 四、五项新修复的设计审查

### 4.1 Blank

**有效部分：** Hook `ForceBlank`确实覆盖了普通耗材、护甲耗尽及若干直接调用；`replayingBlank`加`finally`能阻止同步调用栈中重放再次发包；普通客户端→主机、主机→客户端耗材Blank在[当前environment][e-env]回归通过。不能因此宣称所有Blank路径闭环。

| 边界 | 最短反例或缺口 | 应补断言 |
| --- | --- | --- |
| 上行丢失 | 丢弃客户端唯一的0x80请求：本机已消耗/播放，主机和其他端没有该清屏事件；下行六次重发对此无帮助 | 每端发起事件ID有主机接纳/执行确认；丢首包仍恰好执行一次 |
| 上行重复 | 复制一个客户端请求两次：主机两次入队，分别生成新的广播序号，两次原生清屏 | 同请求重发100次，主机执行计数=1，下一合法请求计数+1 |
| 16值窗口 | 接收1…17后再收1：1已被逐出，必当新事件；0.5s节奏的旧重传与高频自动Blank能交错 | 超窗口乱序、延迟3s、17+事件风暴；不得重放旧事件 |
| byte回绕 | 连续255→0本身能工作；但停顿跨256事件，旧/新同byte无法区分；若一个客户端错过中间值，窗口内旧值又能压掉合法新值 | uint序列/窗口位图，含generation；测试回绕、半空间边界、断线后首事件 |
| 满队列 | 客户端先把sequence写入recent，再判断容量；已拒事件的重发也被recent挡住。主机满16静默丢请求，计数却可能先增加 | 只在成功接纳后登记；显式reject计数；重试可恢复 |
| 参数与归属 | 以远处中心`ForceBlank(...overrideCenter=远点, breaksObjects=false)`调用，发包却取玩家脚下，主机固定25/0.5/破物true；接收端自己的被动道具被原生Silencer读取 | 四端实际中心/半径/效果相同；发起人带强化道具、其他人不带及反向组合 |
| Table Tech | [TableFlipItem:354][n-table]直接`InternalForceBlank`→`TriggerSilencer`，并不调用PlayerController.ForceBlank | 专项翻桌触发，按事件记录主机清弹与每端视觉，不只观察桌子翻转 |
| silent复活 | [原版复活:2499][n-revive]发半径5的silent Blank；silent只去视觉/声音，并未去除清弹逻辑；[Silencer:192][n-silence]仍销毁弹丸 | 复活区域实际弹ID删除一致；若设计要保留本地安全清弹，明确该语义及主机补偿。现有Mod复活路径并不能证明注释“已有独立清理” |
| 重放不等于纯视觉 | [Silencer:44][n-silencer]读取本机道具，[101][n-silencer-damage]还会径向伤害；每端PrimaryPlayer不同 | 客户端视觉不再额外触发本机道具/权威伤害；host单次权威效果与发起者一致 |
| 同帧与预算 | [Update:597、625][s-update]同一Update内收包后立即清空pending；没有“下一帧”条件；16×约10ms≈160ms，同帧还可叠加环境和命中工作 | 记录received/enqueued/appliedFrame；每次执行计时、每帧总成本和最老等待时长均有门槛 |

建议采用带连接/会话/楼层的事务事件，保留源事件语义；权威清屏与视觉重放分开。不能仅扩大16到更大数字就宣称幂等，也不应靠延迟可见危险弹来降成本。

### 4.2 Consumables HUD

[原版GameUIRoot:2377][n-hud]确实在前厅元货币为0时隐藏控件，非前厅分支不恢复；新增postfix修复方向正确，也避开了前厅分支，因此**没有证据证明会在同一前厅帧直接争抢元货币文本**。

风险是状态切换而非必然“打架”：前厅正元货币设置`hbux_text_icon`及Size，patch只恢复可见性；如果UI实例跨场景复用，需要恢复金币图标及尺寸。没有`sessionStarted`作用域，插件存在时单机也受影响；没有考虑父HUD隐藏意图；每次更新都查找子sprite，且空catch掩盖失败。不能据此断言已经出现显示回归。

当前[Currency测试:296][t-currency]只断言钱包增加`>0`、label可见且文本等于自己钱包，并非精确`+5`，也没有“其他人领取时我不增加/不减少”的逐端隔离断言。建议覆盖元货币0/正数→地牢→前厅、暂停/地图/过场隐藏、断开联机、控件重建；核验图标/尺寸/父子可见性和四人精确钱包增量。

### 4.3 负载选点及“无意义撞墙”

前缀和最大正方形确实实现，开阔区和每人≥40真实伤害门槛是加强测试，**没有发现“选开阔区”本身是放宽断言**。但它只应用于初始固定房场景，不能替代自动游玩路径正确性。

1. [PickStutterStage:411][s-stage]判断地块是FLOOR，不考虑所有动态碰撞体；[ClearStutterLine:454][s-line]每0.5单位采样，能漏过贴角/细碰撞体，不等于原生射线无阻挡。
2. [GameplayCombatMove:1114][s-move]每次选远处可站地块直接强制直线移动；原版 [ForceMove:7943][n-forcemove]按`dir.normalized`推进直到超时。目标地块可站，不等于途中可通行；这直接解释反复撞墙。战斗内卡住不增加`walkFails`。
3. 跨房路径有Pathfinder，但[WalkStep:1188][s-walk]“距房间几何中心<6”就算到达，即使隔墙/房间不符；没有进度不足早停与动态门重规划。14秒后warp继续，不使验收失败。
4. [战斗阶段:1095][s-clear]20秒后不论是否清空或开门都增加`roomsVisited`；[下层:1245][s-descend]不论成功与否都增加`descended`。且房间队列耗尽会重新枚举，累计计数不是唯一清房数。
5. `stutterAnchor`只在初始主机选点赋值，后续切房/切层刷怪仍拿旧anchor做距离/射线过滤；无候选时又退回全部cells。新增选点保证并未覆盖后续自动游玩。
6. [真实负载归档A][e-load-a]的`bullets=0`取的是`remoteProjectiles`，主机自然不能用它证明原生弹幕密度；客户端末帧3发也不是峰值。`gunBps=30`是估计参数，不是统计出来的每秒出生。

**最短夹具反例：** 在有内柱的房间，给角色选择柱子另一侧的FLOOR格；观察强制输入持续指向墙。另让`GameplayCleared=false`超过20s、让电梯查找返回null，现代码仍增加“清房/下层”指标。无需借助网络故障即可暴露假阳性。

应使用已有原生Pathfinder，逐路点推进并监测实际位移、卡住时重规划。测试恢复传送可以保留在诊断模式，但正式验收必须失败或标为无效。只有原生房间确已清空且开门才计成功、真实floor generation增加才计下层。分别报告有效战斗秒数、走路/卡住/恢复秒数、唯一清房集合、每端输出和原生弹幕峰值；长时间撞墙不能占用“20分钟有效验收”。

### 4.4 环境请求延后

移出泵避免一次收包循环执行多次5–8ms原生破坏，是合理调度方向；当前2x-load的rx指标确实下降。但是：

| 维度 | 审查结果 |
| --- | --- |
| 顺序 | 保持主机接纳顺序的全局FIFO，不保证客户端生成顺序；无事务序号无法区分UDP乱序、新攻击和重传 |
| 公平 | 同一客户端可占满64；其他客户端反复被拒，没有轮转、配额或最老等待时间指标 |
| 吞吐数学 | 每帧1个意味着服务率至多F次/秒；排队64个在60FPS约1.07s、30FPS约2.13s，早已超过正常1–2帧门槛；低于约12.8FPS时排队时长可超过5s客户端期限 |
| 工作预算 | 单次原生5–8ms仍超过2/4ms目标，搬移不消除成本；必须把泵+延后工作合并报告，不能只验rx。当前插件总体计时包含同步tick部分，但其门槛与收包门槛不同，异步原生工作也不能全部归因 |
| 容量与ACK | **满时return没有立即发ACK，因此不能误报“满队列照样直接ACK”。** 真问题是静默丢弃、无过载恢复，以及任意邻近权威状态能从客户端移除尚未接纳请求，形成语义上的假确认 |
| 幂等 | 丢失非终态HP回复触发同请求重试，主机再次扣血；同物体新攻击又覆盖旧pending。§8.1已明确B批需要事务ID，仍未做 |
| 生命周期 | 无epoch/floor/connection generation；ClearEnvironmentState漏清新队列；应用时不再校验当前连接身份 |

最短测试：对100HP大破坏物发10伤害请求，复制100次，期望90HP而非打碎；A物体回复不能确认3单位内B物体请求；连接B灌满队列时C/D合法请求必须获得可量化份额；队列非空切层/重连后旧请求不得产生任何破坏或奖励。

### 4.5 vitals夹具

命中标记后不再补射是正确修复，诊断行也有帮助。[当前vitals主机日志][e-vitals-a]逐阶段accepted为`0/0/0/0/0/1/2/3`，最终精确生命结果仍过，证明“恰好6个远程接触”并不是稳定不变量。

但“观察到命中后停止补射”不等于“每阶段只有一颗可命中弹”：最多4次补射、标记传播延迟和此前在飞弹仍存在。已有0.3s清理不能替代阶段归属。`>=1 && <=6`既可能接受某阶段漏接触、另一阶段多接触，也可能把正常的0次全主机路径判失败。原码还明确把7解释为额外在飞弹，不能仅用“有重复包”解释：同一个已移除ID重传不会再让accepted增加。

应为每阶段保留`stageId→spawnedProjectileIds→命中/删除原因→受害slot→HP/armor delta`，并分别受控强制客户端接触先到、主机终态先到。总伤害每阶段恰好一次；每个ID业务最多一次；被擦过和翻滚避开的阶段恰好零次。`VITALS-DIAG/CONTACT-COUNT`目前是日志，不是这种账本断言。

## 五、“声称 vs 证据”

| 最新块声称 | 核验与可复现入口 | 判定 |
| --- | --- | --- |
| 本轮六项在CE39、build==deployed | 哈希一致；工作区有相关实现/测试；没有源码快照清单来完全证明每份归档的源码来源 | 二进制一致已核验；源码同源完整链需manifest |
| 所有可见Blank走ForceBlank，Table Tech也补齐 | 原版TableFlipItem有绕过入口；远处中心及参数也丢失 | 结论过宽；不是仅缺复跑 |
| 重复Blank是vitals多0.5血的根因且已修 | 原旧“只记最后序号”确会产生重复重放，新16窗减轻该路径；没有事件ID→重放→具体额外伤害的因果日志 | 需补证据，不能称根因已被唯一证明；更不能称完整去重已完成 |
| Blank延迟一帧 | 同一次Update顺序可直接反证 | 文档不符，应写“移到同帧后段”，或实现真实帧边界 |
| 每人金币已实现且钱包+N | 当前environment重新通过；断言实际为`>0`，不是精确N，也没有完整钱包隔离反例 | 部分满足 |
| 场景重做、四人真实伤害853–3588 | 当前[2x-load A结果][e-load-result]有精确输出；最大正方形确有实现 | 固定房改善属实；不覆盖持续撞墙、原生后期混合弹幕和B峰值 |
| 主机rxP99已修 | 当前2x-load的0.75ms属实；原生破坏成本被移出该指标，其他超限场景当前未重跑 | 局部指标改善已证实，完整计划验收未证实 |
| vitals/environment单跑四端通过 | 所指两份归档实际为FD16037A；最终轮CE39已重新通过，见表二 | 通过属实，必须区分构建身份 |
| 5B只把>50ms帧数改为报告，缓存仍硬门槛 | C#同时豁免多项分位数；普通48敌档`VerifyCapacityTier`直接返回；runner对48敌又保留部分普通门槛 | 文档低估了变更范围，且两层门槛不一致；旧失败不能以改断言当新通过 |
| 当前完整轮7/19，smoke未跑，dist未打 | summary、manifest、ZIP核验吻合 | 声称谨慎且正确 |
| 实例卡死自动重试一次 | [驱动:47][s-roundretry]最多3次尝试，即重试2次；case日志覆盖，summary只在重试发生时加attempts | 文档不符；须保留每次尝试与原因，不能自动排除产品阻塞 |
| RECV-SLOW等诊断已加 | [Pump][s-pump]采样、[Blank:191][s-slowflush]tick打印；[2x-load][e-load-a]有slowRecv/worstHandler字段 | 实现/产物存在，但未覆盖延后业务的独立慢项 |
| 同类VFX“111处、21个AI/Boss”，纯视觉 | `rg`得到111个文件、200个`SpawnManager.SpawnVFX`调用点；具名例子在反编译中存在；不是111个调用点，也不能仅凭调用名确定全部纯视觉 | 数量单位需纠正；21项分类清单及危险预警语义无法核验 |
| AMD退出崩溃无Mod托管帧 | [19:38该轮A结果][e-exit]能确认RESULT后EXIT_REQUESTED；现场build内未找到对应原生dump/error.log | 崩溃模块与因果无法独立核验；缺托管帧不能证明无Mod间接关联 |

可复现入口：普通用例为 `tests/run_four_player.ps1 -Scenario <用例名>`；stutter完整参数见 [b10:72–83][s-roundload]。这些入口存在，但将来的运行会重新编译当时的tests，不能把“现在重跑同命令”视为严格重现历史测试源码。当前归档有产品和测试DLL，没有完整的源码/参数/驱动哈希冻结链。

关于“只改文档/只放宽断言/修后未复跑”：没有Git历史，不能断言某个提交仅改文档；**可确定**a、b存在断言条件变动，b在当前48敌档未见复跑；900秒命名为20分钟、fake清房/下层是实现与描述不一致；outage两档、长期直连/弱网、cache-flood、reconnect后半轮、当前smoke与dist都仍有当前构建证据缺口。

## 六、口径变更a–d裁定

| 项 | 裁定 | 理由与替代 |
| --- | --- | --- |
| a 恰好6→1…6 | **需补证据**；撤销==6的动机合理 | 此计数统计的是抢先移除主机弹ID，不等于伤害次数；新区间不能证明无重复。改为上节阶段ID/弹ID/受害者精确账本，并受控覆盖两条合法路径。称“非放宽断言”不准确，应称“删除错误指标并以更强语义断言替换”，目前替换未完成。 |
| b 5B的>50ms帧数只报告 | **原则合理，当前落地需补证据** | 超载不要求低延迟符合§11.3.6；但当前不只改这一条，也未证明48敌=5B、未对该档断言缓存/公平/恢复。明确超载配置，保留容量、最长等待、公平份额、停止洪泛后恢复和错误可见的硬门槛；未复跑则仍未验收。 |
| c 洪泛受淹方延迟报告；frameP50>14豁免rxP99 | **前半合理但需限定；后半不可接受为正常档发布通过** | 14ms约71.4FPS，甚至普通60FPS的16.7ms也会豁免，并非“低于设计60FPS才例外”。计划给正常负载绝对2/4ms门槛，代码把更慢场景自动判宽，C公平证人也受此影响。普通B/2B始终验原门槛；另可报告按帧归一化指标或把严重调度噪声轮标无效，不能PASS。 |
| d C批不启动，因为p95低 | **合理，仅限可选后台I/O；拿它延期§6则不可接受** | §9确由A/B测量决定是否上线程。低rx p95支持暂不上线程，且线程无法解决Break等原生业务。但§6.1/6.3/6.6、B2公平/生命周期不是C批，不得一起留待“有性能瓶颈再做”。纯Socket收+发仍需独立测量，rx总p95只是部分依据。 |

## 七、最多五条高优先级行动

按执行顺序列出，均应先做最小逻辑/夹具测试，再进行会反复启动游戏的四开验收。没有建议把未同步装饰VFX抢在这些工作前面。

| 顺序 | 改哪些文件 | 改成什么性质 | 如何证明 |
| --- | --- | --- | --- |
| 1 | [FourPlayerStutterScenario.cs][s-move]、[run_four_player.ps1][s-runnergates]、[run_b10_round.ps1][s-roundsoak]、[UdpFaultProxy.cs][s-proxy] | 先修验收：路径逐点且卡住早停；成功事件才清房/下层；传送记无效；明确1200秒有效窗口；恢复正常rx绝对门槛；独立抖动/重复参数；冻结每轮源码/驱动/产品哈希，汇总失败返回非零 | 纯夹具反例：墙后目标、门封闭、永不清房、无电梯/换层超时均不能PASS；输入frameP50=16、rxP99=5必须FAIL；四开`stutter -Gameplay 1`先短跑验证有效游玩，再跑真正20分钟 |
| 2 | [EtgMultiplayerBlanks.cs][s-blankhook]及[Identity][s-protocol]；[FourPlayerEnvironmentScenario.cs][t-blank]、[FourPlayerVitalsScenario.cs][t-vitals] | Blank作为可靠幂等事务：保留中心/参数/发起者，分开权威效果与视觉；补Table Tech入口；明确silent语义；uint事务和generation；不先去重后拒收；阶段ID账本替换计数区间 | 逻辑smoke：重复100次、17事件交错、回绕、丢首包、队列满、重连新序号；四开`environment/vitals/lifecycle`覆盖护甲、翻桌、远点、道具不对称、复活清弹，逐事件恰好一次 |
| 3 | [Environment][s-envreq]、[Combat][s-hitdrain]、[World][s-tombstone]、[Mod清理][s-enemyclear]、[SessionLeave][s-leave] | 所有延后事件携带隔离身份且在应用前复核，清理覆盖队列/relay/去重；环境事务ID、精确回复、按连接公平；墓碑不因容量直接遗忘，满时明确恢复/断连或安全退役代际 | smoke：入队后切层/断线/角色复用不产生副作用；100次环境请求只扣一次；邻物回复不确认；B灌满C/D仍有服务；8193墓碑后重放最旧定义不复活。四开`reconnect/host-resume/outage/cache-flood` |
| 4 | [EtgMultiplayerProfiler.cs][s-profileframe]、[Mod.Update][s-update]、[Stutter指标][s-metrics]及runner | 用同一Stopwatch区间记录泵+延后应用，逐事务received→真正applied；危险出生/终态独立分布；只按真实加载标记排除；“未知/GC相关/调度相关”不冒充已排除Mod；量测B的包/字节/实体/出生峰值及所有容器 | smoke故障注入：600ms非加载卡顿必须失败；3客户端重放/Break累积正确计入总工作；实际业务等待100ms不能报告0；四开固定种子混合后期武器/Boss弹幕跑B/2B/5B，受淹方和公平证人都有明确断言 |
| 5 | [Mod插值/解码][s-interp]、[Session玩家状态][s-playerstate]、[Projectiles][s-projectilecreate]、[PlayerMeshes][s-mesh]、[Identity][s-protocol] | 正式补完B阶段：源采样时序、玩家序号、短历史、owner模板元数据、两份完整性重组；另作为独立候选构建，避免把碰撞物理重做混进本次优化 | smoke乱序/回绕/多包/伪时钟/死owner/两网格帧交错；四开直线速度误差≤5%及擦边/翻滚/黑弹/分裂等参考伤害。全部同哈希验收后才更新dist，并安排真实四机验证 |

HUD和装饰性VFX可单独小改小验；危险预警/会影响弹幕判断的VFX需先分类，不能一概按装饰处理。金币测试仍应补精确增量和前厅往返，但不应盖过以上发布阻断项。

## 八、无法核验项与所需材料/命令

| 无法核验 | 需要什么 |
| --- | --- |
| 当前构建完整19项、20分钟、弱网、公平、内存长期门槛 | 先修上述夹具和门槛，再运行下列命令；归档每端result/player/stutter、独立队列与危险弹延迟、所有容器峰值/结束值、真实时长、参数和哈希 |
| 当前源码与每个历史DLL的完整同源关系，以及“只改文档”的历史事实 | 每轮源码/测试/驱动快照及SHA256 manifest，或版本控制历史；旧DLL可反编译复核单个方法，但不能恢复全部构建输入 |
| Blank导致特定health-C额外0.5伤害的唯一因果链 | 事件ID、主机执行次数、各端弹ID/删除原因、伤害前后和阶段ID时间线；未复现该额外伤害前后链不能写唯一根因 |
| 同负载整帧显著改善、直线速度≤5%、复杂弹道碰撞不劣化 | 同种子/武器/房间、原分辨率的基线与候选原始采样/录像/伤害事件；逐实体源/收/用时间，不是平均FPS或最终位置 |
| “111处/21类AI Boss且全部纯视觉” | 111文件/200调用点已可重算；还需21项分类表、原生调用路径和危险预警依赖。具名样例不等于全量盘点验收 |
| 两次AMD退出崩溃的模块、线程栈和与Mod的关联 | 对应Unity crash目录中的`error.log`、dump、Windows应用错误事件、PID/退出时间与每端日志的关联；目前只独立确认部分RESULT/EXIT_REQUESTED顺序 |
| 挂死一定是环境而非Mod | [201235主机监控][e-hang]确有7/7不响应、CPU仅增加0.96875s；这证明挂死现象，不证明原因。需要卡住线程dump、阶段标记和无Mod/有Mod对照；重试统计按PID分段，排除主动重启 |
| 真实四机/公网体验 | 四台机器同哈希，网络参数/RTT与单程口径、丢包乱序统计、全端日志与操作录像；当前共享文件barrier驱动不能直接搬到四台机器 |

以下命令是后续验收入口，**本次没有执行**。需要先修驱动、确保游戏关闭，并安排用户不使用电脑的测试窗口；未修前直接重跑19项仍可能重复得到假阳性。

```powershell
$root = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
# ⚠️ 2026-09-21 追注：下面第一条 runner 自该日起**废弃**（只打印横幅 + exit 2），替代见 multiplayer_mod/tests/runtime-smoke-status.md
# & "$root\tests\run_runtime_smoke.ps1"   # 历史命令，保留不改
& "$root\tests\run_four_player.ps1" -Scenario stutter -Gameplay 1 -StutterSeconds 1200 -StutterEnemies 6 -StutterHeavy 1 -TimeoutSeconds 1500
& "$root\tests\run_four_player.ps1" -Scenario stutter -Gameplay 1 -StutterSeconds 300 -StutterEnemies 6 -StutterHeavy 1 -LatencyMs 80 -PacketLossPercent 3 -TimeoutSeconds 700
& "$root\build\run_b10_round.ps1"
```

注意：[run_runtime_smoke:98][s-smokerunner]会启动一个真实EtG进程（该 runner 已于 2026-09-21 废弃，见 multiplayer_mod/tests/runtime-smoke-status.md），不是完全无引擎的纯逻辑程序；本次不运行它是为了不打断用户使用，并保持审查对象不变。新增真正纯逻辑反例应与该运行时smoke区分。第二条是1200秒总窗口的显式入口，**只有夹具进一步要求有效战斗/正常操作时间后，才满足有效时长要求**。第三条当前代理仍不注入重复包，需先按行动1补齐。

本次无新增“测试通过”声明。最终交付应分别报告：实现完成、当前候选局部通过、完整计划验收、分发包一致、真实四机通过，不合并成一个“全绿”标签。

[plan]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/host-stutter-sync-plan-v2.md>
[progress]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/PROGRESS.md:5>
[status]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/PROJECT_STATUS.md:1>
[build]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build>
[runs]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/four-player>
[dll]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/EtgMultiplayerMod.dll>
[deployed]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/BepInEx/plugins/EtgMultiplayerMod.dll>
[dist]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/dist/EtG联机Mod_v0.8.4.zip>
[e-round]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/b10-round-summary.txt:1>
[e-smoke-manifest]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/smoke-history/20260911-183126-836/build-manifest.csv:1>
[e-smoke]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/smoke-history/20260911-183126-836/smoke-latest.log>
[e-env-old]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/four-player/20260911-212309-703>
[e-vitals-old]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/four-player/20260911-213548-900>
[e-env]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/case-b10-environment.log:3>
[e-vitals]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/case-b10-vitals.log:3>
[e-vitals-a]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/four-player/20260911-224455-504/A/result.log:68>
[e-life]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/case-b10-lifecycle.log:3>
[e-mesh]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/case-b10-meshes.log:3>
[e-boss]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/case-b10-boss.log:3>
[e-load]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/four-player/20260911-224055-038>
[e-load-a]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/four-player/20260911-224055-038/A/stutter.txt:1>
[e-load-result]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/four-player/20260911-224055-038/A/result.log:39>
[e-flood]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/case-b10-cache-flood.log:3>
[e-proxy]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/four-player/20260911-205335-712/proxy-statistics.tsv:1>
[e-exit]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/four-player/20260911-193816-937/A/result.log:56>
[e-hang]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/four-player/20260911-201235-597/process-monitor.csv:1>
[s-move]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:1114>
[s-clear]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:1095>
[s-descend]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:1216>
[s-walk]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:1181>
[s-heavy]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:528>
[s-stage]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:411>
[s-line]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:454>
[s-gates]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:1509>
[s-metrics]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:1384>
[s-capacity]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:627>
[s-outage]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:660>
[s-ackobserver]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:1640>
[s-soakloop]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerStutterScenario.cs:232>
[s-roundsoak]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/run_b10_round.ps1:82>
[s-roundload]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/run_b10_round.ps1:72>
[s-roundretry]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/run_b10_round.ps1:13>
[s-runnergates]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/run_four_player.ps1:677>
[s-smokerunner]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/run_runtime_smoke.ps1:98>
[s-proxy]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tools/UdpFaultProxy.cs:65>
[s-envreq]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnvironment.cs:492>
[s-envapply]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnvironment.cs:513>
[s-envclear]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnvironment.cs:1481>
[s-envdrain]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnvironment.cs:133>
[s-envsend]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnvironment.cs:711>
[s-envack]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnvironment.cs:741>
[s-envdeadline]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnvironment.cs:765>
[s-envretry]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnvironment.cs:886>
[s-envindex]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerEnvironment.cs:64>
[s-blankhook]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:64>
[s-blanksend]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:74>
[s-blankrequest]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:154>
[s-blankdedup]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:171>
[s-blankqueue]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:137>
[s-blankapply]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:201>
[s-slowflush]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBlanks.cs:191>
[s-hitfair]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerCombat.cs:42>
[s-hitqueue]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerCombat.cs:348>
[s-hitdrain]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerCombat.cs:421>
[s-hitreset]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerCombat.cs:608>
[s-update]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:597>
[s-interp]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1130>
[s-arrival]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1845>
[s-pump]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1879>
[s-pumpcap]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1830>
[s-record]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:65>
[s-snapshot]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1195>
[s-seqencode]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1238>
[s-enemyseq]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1248>
[s-enemyspawn]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:888>
[s-enemyremove]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1378>
[s-enemyclear]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:1472>
[s-tombstone]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorld.cs:52>
[s-pendingpose]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorld.cs:126>
[s-envelope]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorld.cs:214>
[s-enemyremovebuild]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorld.cs:327>
[s-protocol]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerIdentity.cs:15>
[s-playerstate]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSession.cs:238>
[s-leave]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSessionLeave.cs:15>
[s-projectilecreate]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProjectiles.cs:410>
[s-projectilemove]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProjectiles.cs:255>
[s-projectiletick]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProjectiles.cs:227>
[s-mesh]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPlayerMeshes.cs:326>
[s-meshexpire]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerPlayerMeshes.cs:566>
[s-hud]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerConsumablesHud.cs:27>
[s-profilepacket]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProfiler.cs:359>
[s-profileframe]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProfiler.cs:489>
[s-perfreceive]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProfiler.cs:199>
[t-world]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/WorldRuntimeTests.cs:93>
[t-tombstone]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/PlanARuntimeTests.cs:102>
[t-budget]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/PlanARuntimeTests.cs:78>
[t-profiler]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/PlanARuntimeTests.cs:187>
[t-remove]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/PlanARuntimeTests.cs:55>
[t-envdeadline]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/PlanARuntimeTests.cs:23>
[t-projectileseq]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/PlanARuntimeTests.cs:288>
[t-combat]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/CombatRuntimeTests.cs:130>
[t-projectile]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/ProjectileRuntimeTests.cs:50>
[t-mesh]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/PlayerMeshRuntimeTests.cs:139>
[t-vitals]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerVitalsScenario.cs:67>
[t-blank]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerEnvironmentScenario.cs:439>
[t-currency]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/FourPlayerEnvironmentScenario.cs:296>
[n-table]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/TableFlipItem.cs:337>
[n-projectilemodule]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/ProjectileModule.cs:311>
[n-revive]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/PlayerController.cs:2499>
[n-silence]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/SilencerInstance.cs:192>
[n-silencer]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/SilencerInstance.cs:44>
[n-silencer-damage]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/SilencerInstance.cs:101>
[n-hud]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/GameUIRoot.cs:2377>
[n-forcemove]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/PlayerController.cs:7943>
