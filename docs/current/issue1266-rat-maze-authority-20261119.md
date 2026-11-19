# #1266 鼠迷宫统一推进候选

基线 `a0ce3631`，隔离分支 `fix/rat-maze-authority-20261119`。只实现用户指定鼠迷宫核心、纸条缓存、主机续局答案和场景名长度边界；矿洞隐藏入口不在本候选内。保留 #1258 的原 4/5 与实机缺证。

当前进度：已勾 0/4（本轮 +0）。本工作者未编译、未执行离线测试、未实机、未部署、未修改 Gitea、未推送。下面是待主控接线和独立执行的源码候选，不是验收通过。未用 WINDOW。

## 资产确认

本轮用已有 UnityPy 1.25.4 只读安装资源，无游戏/Unity 执行，无资源改动：

- `dungeons/base_resourcefulrat` 内 Dungeon：`LevelOverrideType=3`，`UsesWallWarpWingDoors=0`；唯一 flow 指向 `ResourcefulRatLair_flow`。
- 该 flow 56 节点；`b71af25c-7e6e-433d-b6eb-7a43917aeaf2` 的固定房是 `RAT_BASE`，概率 1。
- `RAT_BASE` pathId `-6232342318354034050` 的 `(17,11)` 放置 `ResourcefulRatMazeSystemController`，组件 pathId `4105156640088178575`，同在 `CAB-fd8a04dc3f857eaf443ecef04a043a93`。
- 本候选针对这个确实挂载的 SystemController，不启用旧 `ResourcefulRatMazeRoomController` 或 WarpWing 实现。

可复读：

```powershell
python -I -B tests/inspect_rat_maze_assets.py --game 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' --python-site 'C:/Users/admin/AppData/Local/Temp/unitypy_site13'
```

## 实现

原生依据为主仓 `decompiled/ResourcefulRatMazeSystemController.cs:96`、`:165`、`:200`、`:291`、`:297`，以及 `PlayerController.cs:3256`。不复制或提交反编译源码。

主机继续运行完整原生 Update；客机只跳过独立 Update 判路。主机在原生调用结束后读取步骤、居住房序号、错误次数、是否离开入口、迷宫活动状态；变化时发布原生结果。成功仍需原生六步，前两次错误仍去暂时失败房，之后离房才最终失败；回入口仍走原生 ResetMaze。不修改 Boss 门、电梯或伤害。

快照携带完整进度、目标房和真实玩家位置、脚底偏移。客机应用字段后调用原生同行 Warp、ForceChangeRoom、需要的出口遮挡与镜头偏移更新；网络席位各自移动本机真实玩家，没把 ghost 塞进 AllPlayers。主机本地玩家决定路线；客机的独立方向不再生成另一份成功/失败结果。

每次进度变化只增加一次序号；环境 tick 每 0.75 秒重播当前快照及主机当前汇合位置。同序号不再次移动在线客机；丢包后接受最新完整状态，迟到/重启客机首次应用当前状态与汇合位置，不回放旧转向。个人恢复先完成，再应用迷宫基线，避免 journal 的中途坐标覆盖团队汇合位置。楼层就绪还要求该基线已应用。

纸条在 `GetAmmonomiconFullEntry` 前比较当前答案所属描述符，变化时只清理该条纸条缓存；包括鼠层进入、退出、会话结束及新答案。普通图鉴项不处理。主机和客机在鼠层都读取已确定的描述符答案。主机续局直接使用 checkpoint.floor，不重新 Describe/Capture；新鼠层仍正常捕获主机答案。

`IsFloorDescriptorPacket` 在字符串解码前一次检查 `data.Length >= 28 + data[6]`，保留鼠层附加六字节、非鼠层原长度及方向校验。

## 必须由主控完成的共享接线

本提交不编辑 `Mod.cs`、`Protocol.cs`、`Environment.cs`、`TransportPolicy.cs`、`World.cs`、`Session.cs`、Crest 文件或短状态。

1. `src/EtgMultiplayerEnvironment.cs` 的 `HandleEnvironmentState(byte[] packet)`：现有角色/长度/协议检查之后、其他 kind 分派之前加入：

   ```csharp
   if (packet[25] == RatMazeWire.EnvironmentKind)
   {
       HandleRatMazeState(packet);
       return;
   }
   ```

2. 同文件 `TickEnvironment(float dt)`：`if (!sessionStarted || !EnvironmentSceneReady()) return;` 后加入 `TickRatMaze(dt);`。该调用负责初次/延迟接收应用及状态重播。
3. 同文件 `ClearEnvironmentState()`：加入 `ClearRatMaze();`，使换层/离局释放控制器、待应用快照和已应用序号。
4. `src/EtgMultiplayerReconnect.cs` 的 `TickClientRecovery(float dt)`：在处理 `latestWorldResult` 的位置覆盖块之后、递减 `recoveryHandshakeTimer` 之前加入 `if (!ApplyRatMazeBaseline()) return;`。不能提前到个人 journal、枪魂位置恢复之前。本候选已在 `HostContinuation.cs` 的 `clientHostResumeApplied = true;` 之后加入同样调用，覆盖主机续局。
5. 按本轮协调，主控统一将网络变更候选提升到 CompatibilityRevision 323；菜单候选仍为 322。wire byte 仍用现行策略。本工作者不占用版本文件。

缺少第 1–4 项时只是未接线候选：不允许将源码提交或单元测试结果当完整集成。尤其第 1/2 项缺失会使鼠层就绪等待基线，第 4 项缺失会让普通恢复握手先于迷宫汇合。

## 通道容量审查

复用 `MsgEnvironmentState=0x7D`，40 字节，`EnvironmentKind=20`。协调复查确认主仓和本分支的 `src/EtgMultiplayerBigShotgun.cs:14` 已定义 kind 18，且 Environment 主机请求分派、ACK、Mod 包形状分支已经引用；不能把 18 再给迷宫。按用户分配，19 留给 RatTrapdoor，Crest 保持 11，本票从原候选 19 改为当前空闲 20。主控接 kind 最大边界时需覆盖 20，不改 BigShotgun。

沿用 `ChannelId.State / UnreliableNoDelay`、现有 floor envelope 和源主机校验；不新增顶层消息、不改变各通道容量，不改 `World.cs` 或 `Session.cs`。40 字节远低于现有内部载荷限制。变化立即发送，鼠层稳定期每 0.75 秒一份快照；接收端单槽保存最新值。不是 ACK 日志或新可靠传输框架。

该通道没有可靠交付或逐步提交确认保证。正常推进、重置、成功和失败均保留最新完整状态，并在迷宫不再 active 后继续重播，直到楼层/会话清除；收端序号只用于去重和替换旧状态。首次终态包丢失时，后续快照送达才收敛；持续断网不能宣称送达。未收到初始快照时楼层就绪继续等待，未搬到汇合位置时既有 Boss/电梯集结条件继续生效。本票不更改这些条件，不把发送成功当对端完成。

现有 `Mod.cs:IsCompletePacket` 的环境分支允许 40 字节扩展；Rat 的字段/有限数/状态范围由 `RatMazeWire.TryRead` 在 Rat 接收边界一次校验，无需再在全局判型中重复解析。

## 独立验证命令与边界

下列命令本工作者均未执行。每次 `-Out` 必须选不存在的 TEMP 子目录；专用 runner 会清理自己生成的原生源码投影、可执行文件和临时依赖，只保留文本结果。

```powershell
pwsh -NoLogo -NoProfile -File tests/test_rat_maze_authority.ps1 -SourceRoot . -NativeRoot 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled' -Game 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' -Out "$env:TEMP/etgm-rat1266-independent-r1" -IncludeMutations
pwsh -NoLogo -NoProfile -File tests/test_floor_slot_assignment.ps1 -SourceRoot . -Out "$env:TEMP/etgm-rat1266-floor-independent-r1"
pwsh -NoLogo -NoProfile -File tests/test_recovery_save_slot.ps1 -Source ./src -Game 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' -RoslynDirectory $PSHOME -Out "$env:TEMP/etgm-rat1266-save-independent-r1"
```

专用测试在临时目录从真实 `decompiled` 提取完整 SystemController、原生 GetResourcefulRatSolution、WarpToPointAndBringCoopPartner、JournalEntry 缓存方法，与完整 Rat 产品 partial/wire、实际楼层答案前缀、场景长度方法和 LoadCustomLevelHook 一起执行真实 Harmony。

覆盖：客户端先走不同方向、六步正常成功、两次暂时失败与后续最终失败、入口重置、途中重启恢复、重复/倒序快照、迟到汇合、不同角色脚底偏移、纸条缓存进出切换、续局采用保存答案、鼠层描述符全部截断位置。通道协调补充：初始基线缺包、首次成功/失败终态丢包后的周期重播，以及终态重复包不重复移动。负控移除客机权威约束、去重、终态重播、入口进度、纸条失效、保存答案选择和字符串长度检查，应各自触发对应断言。均未执行。

几何/物理、原生加载就绪、个人恢复过程、网络发送由夹具模型提供；不运行 Unity，不测试网络封包路由及四处主控接线。已有 FloorSlot 夹具只将 Rat 基线视为已就绪，以保持其原楼层分派范围；真实 Rat 基线行为由专用测试覆盖。全量编译、共享接线检查、独立静态复核由执行者完成；不要以本测试代替这些工作。
