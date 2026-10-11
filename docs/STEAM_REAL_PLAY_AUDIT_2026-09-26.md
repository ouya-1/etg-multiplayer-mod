# 2026-09-26 真实 Steam 联机问题

## 房间列表误过滤：已修代码，未进行修复后窗口验收

11:31:50（北京时间）只读查询房间 `109775242868956417`，没有 JoinLobby、LeaveLobby、创建或修改房间。

协议 76 筛选和不筛协议的全球查询均返回该房间。实测数据：

- `etgm=p=76;r=6;c=A8311B8B;h=76561199134276282;s=fc716dd0;j=1`
- `etgm_mod=etg-multiplayer`，`etgm_discovery=1`
- `etgm_phase=lobby`，`etgm_visibility=public`，人数 1，容量 4
- `GetLobbyOwner=0`，直接 RequestLobbyData 后仍为 0

旧 `ReadDirectoryRoom` 要求 SDK 房主字符串与元数据 host 完全一致，因而在浏览未加入的房间时丢弃了结果。

修复仅限显示层：公告 host 必须是非零 ulong；SDK 返回非零房主时仍检查一致，返回 0 时以公告 host 查询展示名。真正 LobbyEnter 后的 `ValidateSteamRoomAuthority` 原样保留，必须有实际房主及成员关系，0 不允许打开传输。

证据：`build/steam-directory-109775242868956417.txt`。
实际产品方法回归 35 项，成员规则 364 项，可用性 17 项通过；可用性旧测试桩缺少 `CancelSteamMembershipRecovery`，仅补齐测试替身。构建通过，保留既有编译警告。

候选 DLL SHA256：`92D67A55CD0AC202B4D85337D12DD83C21AFC2BC78902D913AEBAEF455765999`。
协议仍为 76。本次不修改或覆盖此前已冻结的 p75/p76 分发包。

## 地图不一致：两局已确证，具体生成根因未关闭

好友日志目录：游戏根目录下 `真实联机日志输出/etgm_logs (2)/etgm_logs`。
本机日志目录：游戏根目录下 `BepInEx/plugins/etgm_logs`。

| 会话 | 主机日志 | 客户端日志 | 首层种子 | 主机布局 | 客户端布局 |
| --- | --- | --- | --- | --- | --- |
| 11:22 | etgm_pid277496.log | etgm_pid69036.log | 860829715 | E52C9437 | 75D44E4B |
| 11:25 | etgm_pid291668.log | etgm_pid69704.log | 861003981 | 4B8BF83B | 654BB4D8 |

双方每局均是 `tt_castle`、22 房间、nextIndex=2。首局出口电梯主机 `(211.5,135.5)`、客户端 `(176.5,29.5)`；次局主机 `(127.5,131.5)`、客户端 `(17.5,35.5)`。双方生成后仍发出 GAMEPLAY_BEGIN，说明开局屏障没有比较布局。

不要把客户端过渡期间 `foyer=1 rooms=4 layout=B3415992` 误判为首层最终布局。

已排除本次首层描述符未收到、两端种子不同、只有小地图显示不同。尚不能从现有日志确定第一个分歧是哪个 flow、prerequisite 或随机调用；日志没有记录这些生成选择。

静态代码核查：

- `GameManager.CurrentRunSeed` 会设置 `BraveRandom.IgnoreGenerationDifferentiator=true`；`QueryFlowDifferentiator` 此时返回 0。此前“历史布局偏好导致本次问题”的说法缺少支持，不作为结论。
- `DungeonPrerequisite.CheckConditionsFulfilled` 的 FLAG、ENCOUNTER 等分支仍读取各端存档；`MetaInjectionDataEntry.ModifiedChanceToTrigger` 也依赖这些条件。它们是待验证路径，不是已证实的本次唯一根因。
- 加载使用分帧原生生成；还需确认生成随机状态有无被其他逻辑消费。不要直接将同种子视为布局一致保证。
- 既有四端 runner 从同一份 Slot 存档复制四个测试角色，未覆盖真实不同存档，存在测试缺口。

本次大厅修复不修改地图生成，也不将地图缺陷标为完成。后续需在隔离运行环境记录并比对生成选择，补充不同存档测试以及正常开局/换层的布局一致性屏障，不覆盖玩家存档。

### 后续处理（同日）：布局屏障与生成期诊断，已改代码、未编译、未实机验收

根因仍未关闭，本次不修改地图生成，也不改协议号（仍为 76）。新增 `src/EtgMultiplayerLayoutBarrier.cs`：

- 布局屏障：客户端在该层原生就绪时固定 `CheckpointLayoutHash`，写入 `MsgFloorReady` 的 [16..19]（原为恒 0 的 pos.z）；主机在 `HandleFloorReady` 比对，每席位每层记一次 `LAYOUT-MATCH` 或 `LAYOUT-MISMATCH`。首层不一致的席位不计入开局屏障的已加载集合，不发 GAMEPLAY_BEGIN，主机显示提示并在 4 秒后 `RestartToFoyer`。换层不一致只能告警，主机显示横幅并写日志。上报 0（旧构建）视为未上报，不拦截。配置项 `Debug.AllowLayoutMismatch=true` 可放行首层不一致，默认关闭。
- 生成期诊断：从 `InitializeSeed` 到该层 `NativeFloorReady`（或换层、180 秒超时）期间，记录 `GetFlag`、`GetPlayerStatValue`、`GetPlayerMaximum`、`QueryEncounterable`、`QueryRoomEncountered`、`GetNumberPastsBeaten` 的读数，以及 `DungeonPrerequisite.CheckConditionsFulfilled` 的结果和 `EncounterFlow` 选中的 flow。关窗时输出一行 `GEN-DIAG`（包含 flow、读数次数、序列哈希、布局，以及 `NumberRunsValidCellWithoutSpawn`、甲虫商人概率、机械臂楼层、chump、rainbow、anyPast、cull 等直接读取的存档输入），并按首次出现顺序输出多行 `GEN-READS`。拿主机和客户端的 `GEN-READS` 逐行 diff，第一条不同的读数就是分歧起点。窗口内其他逻辑的读数也会混入，这些数据只用于诊断，不作为判据。
- 静态核查补充：生成期间不经过 `DungeonPrerequisite`、直接读存档的点还有 `LoopFlowBuilder`（NumberRunsValidCellWithoutSpawn、迷路冒险家旗标）、`SemioticDungeonGenSettings`（BLACKSMITH_MET_PREVIOUSLY）、`Dungeon`（甲虫商人概率、Eevee、Faceless、NUMBER_DEATHS），以及 `MetaInjectionData`（条件决定是否消耗 `UnityEngine.Random.value`，会使后续随机序列整体错位）。

编译：用 Linux 沙箱中的 mono mcs 6.8 编译，参数与 `build_and_run.ps1` 一致（langversion 5，引用游戏 Managed 目录、BepInEx 与 0Harmony），0 错误，新文件 0 警告。候选产物为 `build/EtgMultiplayerMod.layout-barrier-mcs.dll`（未嵌入精灵资源，仅作编译验证，不可部署），SHA256 为 `051cddcc93062318b1d4a0915a5f307702943b7e0f67e1c883bbeee1bc255ce2`。正式构建仍需用 Windows csc。

验收待办：在 Windows 上运行 `build_and_run.ps1 -BuildOnly` 生成正式 DLL，然后用两份不同存档实机开局：应出现 `LAYOUT-MISMATCH` 并回到大厅；再 diff 双方的 `GEN-READS` 定位根因。根因确定后，再决定是否由主机下发生成相关的存档快照。

## 旧入房失败：协议差异已证实

好友 `etgm_pid284552.log` 和 `etgm_pid284880.log` 分别在 11:08、11:11 发布协议 75；本机当时开发部署为 76。后续好友 `etgm_pid277496.log` 发布协议 76，本机成功打开 P2P 并进入首层。这与本次 p76 房间列表 owner=0 缺陷是两个独立问题。
