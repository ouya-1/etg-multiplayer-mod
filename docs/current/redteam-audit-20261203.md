# #2106 红队审计修复与验证

基线 `7ae20706`，开发分支 `fix/redteam-audit-20261203`。`fix/sewer-world-stall-and-goop-forceclear` 保持原头；本轮不推送、不合并、不发布。托管候选为 C# 5，`PluginVersion=0.388.4`、compat 388、wire 255、原生 ABI 5。仅新桥的实现版本递增为 `2026120301`。

## 分批改动

下列为主要产品文件，除桥外均位于 `src/`，省略 `EtgMultiplayer` 公共前缀。`git show --name-only <提交>` 可列出该批完整源码和配套测试路径；通用接线、组合夹具和复审修订分开记账。

| 批次／本地提交 | 文件 | 结果与边界 |
|---|---|---|
| A `db6dcef9` | `Devolver`、`Vitals`、`MasteryHiddenFloor`、`BossAssembly`、`MinigameAuthority`、`NpcConversationLocks`、`Goop`、`Floors`、`BossRushFloors`、`WorldLoot`、`HeartStorage`、`EnemyDeathDrop`、`PlayerExplosionDamage`、`PlayerBurnBurst`、`Lifecycle`、`ReinforcementVfx`、`EnemyScriptAudio`、`Session`、`Mod` | 三组碰撞状态分属不同声明类型。计数/现场恢复与成功发布分开。Boss 登门仍要求存活；进房 ACK 排除不可到场席位，7 秒兜底。拳击按报告来源和局号补终态；拒绝 NPC 对话也结束当前 FSM action。 |
| B `aeaf56a7` | `DoorLock`、`HeartStorage`、`HeartStorageDrops`、`ActiveEffects`、`IdentityAnnouncements`、`RecoveryJournal`、`RecoveryCommit`、`Session`、`HostContinuation`、`Mod`、`PastScene`、`TerminalCoordination`、`GuideDeathReplay`、`ConvictDeathReplay` | 普通钥匙请求预扣，拒绝、他人先开、切层或超时退款，成功不二扣。主机按己方地面心实物入账，未知来源或护甲不入账；客机原生无网络身份的存心独立留在本地。过场断流释放控制、胜利通知等待未启动演出不超过 5 秒；主机面板仅释放仍待续局且未连回的席位。 |
| C `3df9c511` | `Projectiles`、`MasteryHiddenFloor`、`Combat`、`Rooms`、`Mod` | iBomb 不擅自退役远端展示弹，主机裁决权威爆炸弹；修复近战/延时爆炸来源及 Boss 倍率。清房在接收时记见敌，缺少正计数包时要求真实出生/非静默终结与权威开门，不把一间原本空着的房算成清房。故意不把未物化就被墓碑截去的定义当见证。 |
| D `d93c07ff` | `EnemyStatus`、`DeathFx`、`PlayerDust`、`BossChildren`、`Companions`、`Targets`、`Mod`、`AuthoredAudioCapture`、`AuthoredAudioPlayerImpactCapture`、`PlayerShotProduction`、`ReliableStream`；弹丸真实销毁接线在 C | 原生材质所有权和池化寿命明确，楼层清 4 个 AIActor scratch 与 9 个诊断集合。音频热路径用游戏程序集强类型，弹丸 ID 原位写入；可靠重传按完整 `ulong` 和有上限的指数退避调度。未向可能延迟持有内包的发送方共享可变数组。 |
| E `78f96ded` | `Clipboard`、`SteamBridge`、`SteamDirectory`、`SteamRecovery`、`SteamSocketsNative`、`SteamGameBridge.cs`、`native/steamnet_bridge/src/etgm_steamnet_bridge.cpp`、原生 probe/registry、`tests/run_real_play_probe.ps1` | 游戏态 pin 原生模块，剪贴板在所有权未移交时释放；CallResult 回到主线程管理。桥接校验空数据指针，区分创建预约所有者，关闭单个连接失败不再跳过后续清理。测试器可把候选桥和 stamp 放入各自测试插件目录，不写正式目录。 |

## 离线及原生结果

计数都是夹具自身输出，不把负控的预期失败计为候选失败。真实 Harmony 表示在 CLR 上装入补丁，不自动表示在 Unity 中运行了所有特殊场景。全仓按实际声明、目标类型、重载和安装别名审查 261 个涉及 `__state` 的方法，未确认点名弹丸三组以外的第二个同目标冲突；该结果不是对外部 Mod 的证明。

| 范围 | 候选 checks / failures 或其他脚本原口径 |
|---|---|
| A 碰撞与退出 | 三组同装 19/0；旧版 19/9、去掉接触 Finalizer 19/2。三换层入口及断线 53/0，去 Finalizer 的负控检出 3 项。通用作用域 16/0，5 个负控；Goop 因果 145/0（五种 Finalizer 负控）、Cell 87/0、TimedRect 34/0、mutation 10,022/0、replay 26/0。 |
| A 软锁 | Boss 集结 134/0（12 个负控）；拳击 wire 61/0、既有握手 81/0、runtime 105/0；NPC 对话 74/0（18 个负控）。首层席位 196/0。 |
| B 经济和终局 | 门 376/0、原生锁 45/0；原生取心事务（含原 #2105 断言）69/0，历史 36 项中预期 26 项失败。释放席位、结束超时、换代等组合 24/0；主动道具 345/0，NPC 监牢 103/0。过去关 outcome 54/0（旧负控 3 个）、终局结算 581/0（15 个负控）。 |
| C 战斗 | 独立战斗专项 24/0，真实 Harmony；同包重排、原生接触、客户端/主机伤害来源分别判定。普通房双开不代所有道具和过去关专项实机。 |
| D 生命周期和分配 | 呈现 20,013/0（其中 20,000 次重复使用）；闪色复审 35/0，初版 D 对照 35/9；水花 143/0（5 个负控）、BossChildren 1,252/0、同伴 71/0。清理和广播所有权 35/0，去掉清理和退房边分别检出 30/15 项。D17 860/0，包含 256 笔重传三轮；4,096 批 × 48 ID 的输出 884,736 B，含返回数组的分配 991,232 B，不声称发包全程零分配。 |
| E 原生桥及资源 | 剪贴板/CallResult 40/0；MSVC `/MT` x64 构建、31 个导出；模块探针 15/0，原生注册 15,594/0、接收 54/0、另 46/0，发布包校验 71/0。游戏桥加载 10/0，Steam 可用性/入口 53/0 和 17/0；V02 bridge-only 16/0，目录预测 7/0，历史目录 57/0。 |
| #2105 门禁 | Sewer 27/0、MajorAlive 静态 12/0、TrapIndex 94/0 加 61 个 Harmony 绑定、Floor5 134/0、12/01 回归 32/0、个人掉币 42/0、版本角标 42/0、范围 123/0、合批 535/0。Simple Range 为 60 个 opcode、87,173 次差分、245,760 次调用分配 0 B；不虚构单独 checks 总数。满容量拾取原生顺序 67/0，挂起生命周期 49/0。 |

**组合补验。** `6c39e33d` 将闪烁和水花改为 `MaterialPropertyBlock`，只为无法通过属性块改变的 brightness 关键字暂借材质；结束时恢复借用前状态，外部替换和持续状态材质不被销毁。组合版 Boss doors 71/0、行为 8 个 PASS 场景、进场选择 79/0。Devolver 182/0、Freeze 320/0、Stun 272/0、ExplosionFreeze 273/0、Blank 218/0、HealthFire 339/0、Wolf 153/0。Guide / Convict 结局源码检查 57/0、42/0；Past wire 277/0、visual 36/0、send states 27/0、bursts 71/0。音频基础 211/0、完整 496/0、玩家撞击 63/0、音频姿态原生合同 10/0、R2 合同 11/0。D17 终止消息 4,096 批的旧版分配 7,303,320 B，新版 991,232 B。主工作树重新编译的原生 DLL 完整 AppID 480 探针另一次 208/208；真实新旧 DLL 包布局夹具 71/0（未发布）。

原生候选构建产物和 stamp 位于 `build/bridge-2106-014704`（不入 Git）。`tools/release_packages.ps1` 从源声明读 build ID。真实 Steam AppID 480 对照在 `C:/workbase/etgm-redteam-softlocks/build/2106-e-verify/comparison/results.json`：新探针下新桥 208/208 两次，旧桥 208/208 及 207/208，无桥目录探针 31/31 及 30/31。两种失败均为目录未发现；不把异步大厅传播当确定性断言。早轮 188/197 等结果保留，不能覆盖。未做另一 Steam 账号或跨地域对战。

V02 已恢复候选真实 Goop 清理链：完整模式 21/0，主工作树再次复现；首次错误选择 TEMP 输出被夹具拒绝，改用自身规定的 build 目录。配套 Sockets adapter 72/0、Native 10/0、准入 4/0、绑定 6/0、连接相位 10/0、Presence 88/0、RoomPolicy 六组、Legacy 80/0 加音频 28/0、Unicode 13,972/0。旧 PacketMembership、ReadyBatch、PendingEntry 收包投影以及指定旧机器 pwsh 的 RoomText 未获全绿；不将旧投影缺件当作候选通过。

## 恢复持久性

`3a95ab98` 将序号预留到恢复日志后再发送，剩余 32 时续订 128 个序号。已覆盖序号不依赖新写入，写盘失败时未覆盖的请求留队、低频重试。未启用恢复时不阻断正常发包，但不承诺跨进程唯一。原子文件替换前后分别终止独立测试进程并重启：三阶段 4+3+4 项，均无失败；冷启动越过整个已预留区间，不重用已发布序号。主动道具权威 357/0、提交 74/0、恢复组合 28/0、NPC Journal 107/0。本地旧 v18 日志可读取；有新序号的日志不保证能退回旧实现。0x5B 校验既有信封的绑定，0x5E 不携带发起者代际，不能承诺在无应用凭据时辨明所有旧结果；不会假造治疗或回执。盾、钻头和传送器的历史夹具还有投影／目录所有权阻断。

## 本机实机

`build/real-play-2105-final-001818` 的产品源码与 `7ae20706` 相同。与 `3a95ab98` 的 `build/real-play-redteam-2106-final-021848` 比较：同种子 892748981、首层原生战斗房、本机 UDP、800×450、60 FPS、双端各 3,120 帧。候选 `RECORDED`、退出码 0，布局通过；双端各四份日志均无 `Exception:`，无效负载帧 0。候选活跃敌人 2–3、敌弹非空帧 2,742/2,729；基线 3 个、2,782/2,772。不是相同的逐帧负载，未用 WINDOW。仅运行目录加载候选 DLL 及新桥；正式存档根部 14 文件与插件目录 9 文件的名称、长度、UTC 修改时间均未变，退出后 EtG 进程 0。采用用户存档豁免，不声称已验证底层隔离（`nativeStorageIsolationVerified=false`）。

| `7ae20706` → `3a95ab98` | 主机 | 客机 |
|---|---|---|
| mod/pre/mid KB/帧 | 10.05/2.28/7.03 → 9.80/2.15/6.93 | 7.45/3.72/3.02 → 7.23/3.65/2.90 |
| tail/session/net ms/帧 | .0673/.1619/.1379 → .0577/.1312/.1187 | .0328/.1604/.1737 → .0313/.1449/.1717 |
| vitals/telegraphs/bossPresentation ms/帧 | .0875/.1727/.4012 → .0706/.1410/.3330 | .0299（仅一窗）/.0490/.0655 → 缺/.0426/.0592 |

`ALLOC-ATTR` 是正净堆变化而非分配调用总数，未上榜的 `PROFILE` 项不计零。`3a95ab98` 全量编译 0 错、48 警告，`BUILD-OK NOT-DEPLOYED`；之前并行回归一度占用输出 DLL（CS0016），待其退出后已串行重编，重新加载新 DLL 的范围校验 123/0。十项 #2105 指定回归及满容量拾取均退出 0。日志在 `%TEMP%/etgm-redteam-20261203`；早轮 `78f96ded` 的双开为中间验证，不代替本轮结果。
