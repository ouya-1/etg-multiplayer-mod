# 四人地图生成不同步修复记录

日期：2026-09-27。项目：Enter the Gungeon Multiplayer Mod。
插件版本保持 `0.9.2`，协议修订从 `78` 升为 `79`。

## 交付状态

最终候选 DLL 已通过本机四个真实 EtG 进程、不同角色、不同存档状态的主线五层测试。
测试使用 UDP 回环，不是模拟地图生成器，也不是异机 Steam 联机验收。
最后一轮同时通过地图、生成物件、加载后物件、Forge 初始化及运行时异常检查。

按用户要求将同一份已测试 DLL 打包到：
`dist/EtG-Multiplayer-v0.9.2-p79-dungeon-authority-20260927.zip`。
打包不重新编译，不替换游戏目录中当前安装的协议 78 插件，不携带个人存档或测试插件。
所有联机玩家必须使用本包，不能与协议 78 混用。

最终 DLL SHA-256：
`9225F46716D13C1CA11F725E03453508E8E016CD894667807424F809BDD96854`

## 原问题及复现

提供的主机存档配合运行种子 `950689781`，首层派生种子为 `950697700`。
旧版在双方种子相同的情况下，仍得到不同的最终布局：

| 参与端 | 布局哈希 | 房间数 |
| --- | --- | --- |
| Host，协议 78 | `88DA3649` | 22 |
| Client，协议 78 | `958C8C29` | 21 |

复现证据：`build/real-play-20260927-190902-504`。
因此，“相同 seed + 覆盖部分存档读取”不足以保证各端独立 builder 输出一致。
本次没有继续把解决方案建立在不断补充 save flag、玩家状态或随机数钩子上。

## 核心方案：主机拥有布局结果

1. 拦截 `LoopDungeonGenerator.GenerateDungeonLayoutDeferred`。Host 执行原生 builder，
   在 `DungeonData.Apply` 之前捕获已完成的 `DungeonData`；Client 直接还原该结果并跳过本地 builder。
   客户端日志用 `DUNGEON-LAYOUT REPLAY ... localBuilder=skipped` 明确证明没有再次独立选图。
2. 用显式、有界二进制格式保存稀疏格子、房间原型 GUID/名称/尺寸、房间位置和属性、
   程序化格子、房间连接、运行时出口及原生生成过程改写的 `exitLength`。
   不使用任意 CLR 对象反序列化。Host 还会检查编码、解码、再编码的字节一致性。
3. 通过既有 GENAUTH 分片通道携带 `DL:1`，绑定协议、会话、楼层、种子和场景。
   重组后校验 SHA-256；快照缺失或无效时，不允许客户端回退为自行生成。
4. 在创建原生对象或修改素材之前，完整检查长度、计数、分配预算、坐标边界、
   引用范围、重复标识、枚举/布尔/数值和尾随数据。无效入站数据拒绝应用，并请求返回大厅。
5. 客户端根据主机 flow 加载需要的原型，包括延迟加载的 BossManager 素材及已加载资源包中的房间原型。
   房间原型身份不匹配时拒绝使用，不能悄悄换成本地选择。

这里权威化的是原生 builder 的布局输出，并非传输整个 Unity 场景。
后续贴图、场景物件和原生组件仍需在各端装配，因此还必须修正下面实际验证出来的阶段边界问题。

## 实测驱动的配套修复

### 生成快照采集时间

`...192301-145` 中首次 RNG 分歧出现在奖励房。
Host 生成宝箱时 `NUMBER_ATTEMPTS=10`，旧逻辑却在 `Dungeon.FloorReached` 更新统计后发送 `11`，
导致 Client 的 glitch chest 判断不同并多消费一次随机数。

现在在 `FloorReached` 前置阶段冻结已有存档读取表，并在该边界停止对客户端后续进度更新的覆盖。
这是修复既有快照的时机，不是新增一串状态特例。

### 奖励初始化与 magnificence

`...193300-041` 中布局相同，但 Host 的黑箱在 Client 上变成木箱。
原因是客户端使用了主机整层完成后的 magnificence，而不是生成到该宝箱时的累计值。

现在在 `InitializeForRunWithSeed` 之前开启生成上下文；
生成期间使用正在装配的 Dungeon 的累计值，装配尚未开始时使用零。
收到的已完成楼层数值不能覆盖生成中的中间值。

### 物件标识和回放时机

- `...194322-796` 中生成时物件相同，但主机破坏的两支蜡烛未正确同步。
  一是查找遗漏未激活房间层级，二是两个物件落在同一个半格标识中。
  现在将未激活层级纳入登记，并在装配完成时冻结标识；
  破坏物位置精度提高到每单位 16 格，桌子、箱子、陷阱继续沿用原精度。
- `...200806-493` 中 Mines 的随机轨迹一致，却出现物件差异：
  Host 已进入运行阶段，其矿车销毁事件在 Client 场景仍装配时被应用。
  现在通过 `EnvironmentSceneReady()` 统一限制查找、回放、环境更新和客户端破坏请求，
  等本端对应原生楼层真正就绪后再处理。
- `...201447-623`、`...201807-384` 中生成物件一致，剩余比较差异来自运动中的轨道炮台。
  测试现在保存 `PathMover` 及矿车 `carriedCargo` 子物件的生成位置用于静态比较，
  不再把不同帧的运动位置当作地图生成错误。物件存在、类型、销毁状态仍须一致，
  实际运动坐标另存 `*-carts*.tsv`，没有移除这些物件的检查。

### Forge/Dragun 初始化

`real-play-20260927-202305-143` 的四端五层地图和物件检查全部通过，
但 B 端出现 `DraGunRoomPlaceable.Start` 的 `ArgumentOutOfRangeException`，
因此运行脚本正确判定该轮整体失败，不能记作 PASS。

原版协程等待一帧后直接读取 `GetComponentsAbsoluteInRoom<DraGunController>()[0]`。
客户端的主机权威 Boss 此时可能尚未到达，列表可能为空。
现在仅在联机会话客户端替换该初始化协程，检查列表长度，
仍完成死亡桥 `m_deathBridge` 和 `FindPitBounds` 初始化；
缺失控制器的后续绑定沿用原版 `Update` 已有的重试逻辑。
新测试额外断言 Forge 中确实存在 Dragun 房间，且桥和房间边界已经初始化。

## 测试过程与结果

以下目录均位于项目 `build` 下。早期测试使用当时的候选 DLL，不能冒充最终 DLL 的完整覆盖。

| 运行目录 | 配置 | 结果 |
| --- | --- | --- |
| `real-play-20260927-191424-387` | 双进程，提供的存档，两层 | 布局/拓扑通过；当时物件检查较弱 |
| `real-play-20260927-195453-123` | 四进程，提供的主机存档，有进度客户端，种子 950689781，两层 | PASS |
| `real-play-20260927-200230-024` | 四进程，有进度主机，空白客户端，种子 892748981，两层 | PASS |
| `real-play-20260927-202305-143` | 四进程，原复现存档与种子，五层 | 整体 FAIL：地图/物件一致，但 Forge 客户端异常 |
| `real-play-20260927-202958-352` | 最终 DLL，四进程、不同角色，原复现存档与种子，五层 | PASS，含 Forge 检查及运行时异常扫描 |

最终一轮四端一致的结果：

| 层 | 场景 | 房间数 | 布局哈希 | 格子拓扑 |
| --- | --- | --- | --- | --- |
| 1 | `tt_castle` | 22 | `88DA3649` | `14064:EDF3F8BF` |
| 2 | `tt5` | 26 | `7BADBD47` | `18117:0E439255` |
| 3 | `tt_mines` | 24 | `701F7AC4` | `18465:CCE7601E` |
| 4 | `tt_catacombs` | 24 | `8CEFC4B1` | `21844:0F859FA6` |
| 5 | `tt_forge` | 29 | `3660A59A` | `32527:97A80833` |

验证内容不仅是房间数：

- 布局哈希、场景、格子类型及格子所属房间拓扑一致。
- `FloorReached` 时的桌子、破坏物、门、宝箱类型及锁定/mimic/rainbow 状态一致。
- 所有参与端到达后，运行阶段的静态物件状态收敛一致。
- 编解码往返、截断、错误绑定、超限计数、悬空引用、尾随数据及无效解码不改变 RNG。
- 调用真实客户端重组方法，检查倒序分片、重复分片、缺片拒绝、旧会话/旧楼层拒绝、
  损坏摘要拒绝以及重传恢复。
- 最终 DLL 的 `test_genauthority_ingress.ps1`：18 项通过。
- `test_genauthority.ps1`：10 项通过，证据 `genauthority-20260927-203115-429`。
- `test_table_sync.ps1`：34 项通过，证据 `table-sync-20260927-203115-453`；
  此项是 stubbed 回归，不是新一轮真实推桌或战斗验收。

最终实机命令：

```powershell
.\tests\run_real_play_probe.ps1 -LaunchGame -FreshHost `
  -HostSaveDirectory '..\真实联机日志输出\20260927地图不同步\主机存档\Enter the Gungeon' `
  -DifferentCharacters -Seed 950689781 -TimeoutSeconds 240 `
  -GenerationTrace -RoleCount 4 -FloorCount 5
```

每轮保留 `result.json`、各端日志、截图、布局及物件 TSV 和生成阶段轨迹。
脚本检查只结束自己启动的进程、隔离存档路径、正式存档还原后的哈希、
已安装插件哈希未变，以及 Windows 应用故障和游戏异常。最后一轮所有自有进程均已退出。

## 修改文件

| 产品文件 | 作用 |
| --- | --- |
| `src/EtgMultiplayerDungeonLayout.cs`，新增 | 主机布局捕获、显式编解码、客户端还原和原型解析 |
| `src/EtgMultiplayerDungeonLayoutValidation.cs`，新增 | 完整结构预校验及分配预算 |
| `src/EtgMultiplayerGenerationAuthority.cs` | 布局接入 GENAUTH、快照冻结边界及错误处理 |
| `src/EtgMultiplayerGenerationRandom.cs` | 记录正在装配的 Dungeon |
| `src/EtgMultiplayerLayoutBarrier.cs` | 布局就绪边界集成 |
| `src/EtgMultiplayerMagnificence.cs` | 生成中的累计值隔离 |
| `src/EtgMultiplayerEnvironment.cs` | 未激活物件登记、稳定标识及场景就绪回放门禁 |
| `src/EtgMultiplayerMod.cs` | 提前建立生成上下文 |
| `src/EtgMultiplayerProtocol.cs` | 协议升级为 79 |
| `src/EtgMultiplayerBossAssembly.cs` | 客户端 Dragun 房间安全初始化 |

测试文件：`tests/RealPlayProbe.cs`、`tests/run_real_play_probe.ps1`、
新增 `tests/DungeonGenerationTrace.cs`、新增 `tests/DungeonAuthorityCodecChecks.cs`。
打包脚本：`dist/package-p79-dungeon-authority-20260927.ps1`。

本轮修改前的完整源码与原 DLL 备份位于：
`local/generation-authority-before-20260927-190838`。
原已安装 DLL SHA-256：
`CA757BB0CB249B7920B3A1A971C4FC2AD7A51B15DA58DF3715ABC163B7C0942B`。

## 尚未覆盖的风险

- 未验证异机 Steam 会话、真实公网延迟/丢包下的完整流程。
- 未覆盖隐藏楼层、角色过去、中途存档恢复、其他 Mod 新增或镜像房间原型。
- 原型校验包含身份和出口定义，但不是全部素材内容的完整哈希校验；
  不兼容素材在原生装配时失败后的恢复流程仍需单独验证。
- 原生场景装配仍存在既有存档读取表之外的本地状态读取；
  这些测试不证明任意库存、进度和模式都已完全覆盖。
- 测试使用真实原生生成和换层，但不是连续战斗通关；
  不宣称运动物理、Boss 战、奖励内容或每一帧都完全一致。
- 最终 Dragun 修复后只重跑了原复现配置的五层；
  反向存档、另一种子的两层通过记录属于此前候选版本。
