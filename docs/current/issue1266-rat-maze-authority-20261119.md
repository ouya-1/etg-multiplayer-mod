# #1266 鼠迷宫统一推进候选

基线 `a0ce3631`，隔离分支 `fix/rat-maze-authority-20261119`。只实现用户指定鼠迷宫核心、纸条缓存、主机续局答案和场景名长度边界；矿洞隐藏入口不在本候选内。保留 #1258 的原 4/5 与实机缺证。

当前进度：已勾 4/4（本轮 +4），仅本票源码/离线条件。PR1271已合入main，Issue按源码合入关闭、实机未验；全部共享接线已完成。最终迷宫193/0及16负控、FloorSlot87/0、先前SaveSlot51/0通过；542源完整编译和独立静核有限接受。真实双端未验、未部署、未用WINDOW。[最终证据](evidence-five-sync-20261119/rat-maze/verification-b60ec7c0.md)。以下实现阶段失败与待执行描述保留为当时记录，不代表当前仍未运行。

独立执行反馈：`aa1f6576` 的 Rat runner 在原第 156 行换行开头的 `-or` 处发生 ParserError，主用例与原 7 个负控全部未执行。失败保留在集成树 `docs/current/evidence-five-sync-20261119/rat-maze`，本增量不改旧证据。执行者另报 Floor 83/0、Save 51/0；不外推为 Rat 通过。本增量把 `-or` 放回上一行，仅用 PowerShell `Parser.ParseFile` 检查，解析错误 0；没有运行 runner 或编译。

后续独立执行 `186b1c4b`：parser 已过，positive 编译在 `Native.cs(394,26)` 报 CS0117，夹具的 MonoBehaviour 没有原生 Warp 所需的 `base.specRigidbody`；主用例和负控当时未运行。日志为 TEMP 下 `etgm-ratmaze-ghost-r2-20261119-6b2644d4/positive-compile.txt`。补夹具 BraveBehaviour 刚体属性，不改native方法；主控另报首轮集成541源编译通过，与夹具失败分开记录。最终结果见上文。

1b4 独立静核又确认两项必须修复：同进程同层恢复保留应用序号，导致同 seq 的新汇合位置被跳过；首进迷宫错误调用原生未执行的出口遮挡。以下增量修复这两点，保留已独核的 ghost 输入 IL、脚底补偿和原生 AllInput 行为，不扩大到 readiness 规则。夹具继承修复已在父提交 `a61651e1`；新结果仍待独立执行，不覆盖上述失败。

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

快照携带完整进度、目标房和真实玩家位置、脚底偏移。客机应用字段后调用原生同行 Warp、ForceChangeRoom、需要的出口遮挡与镜头偏移更新；网络席位各自移动本机真实玩家，没把 ghost 塞进 AllPlayers。

`aa1f6576` 的主机本地唯一路线输入有确定缺口：原生 `GameManager.cs:716` 的 BestActivePlayer 在主机 ghost/dead 时返回本机 SecondaryPlayer；网络拓扑下该值为空，`SystemController.cs:113` 因而早退，而活客机的 Update 又被跳过。增量由主机选取进入 RAT_BASE 的首个可用活人输入；同一轮可用时按席位顺序选取。选定后保持带队者，直到倒地/离线/进入恢复不可用才重新选择；主机复活不会抢走仍有效的客机带队权。网络采样的首次可见顺序不等于各端物理到达时间，不宣称严格先到先得。

客机每 0.1 秒上报已应用状态序号、当前房、位置、脚底偏移和 InExitCell。主机只在迷宫 Update 内将 BestActivePlayer、ghost/dead、房间、中心位置、出口格读取路由到所选活人输入；三个原生落点方法只替换源位置/源房间与 Warp 调用。中心偏移沿用现有 PlayerVitals。原生仍计算方向、错误次数、目标与正常输赢；主机真实 ghost/dead 状态不变。原生 Warp 后必须收到对应新状态序号的输入才继续，旧出口样本不能重复触发。输入超过 1.5 秒不再用于判路；不会因超时虚构成功或把仍在线带队者自动换掉。

另一个确定缺口是客机先落入 RAT_BASE、主机仍在入口时，旧初始快照会把客机拉回。增量增加 Move 位：初始未 entered 状态只安装字段、不移动；客机可在完成现有恢复握手后上报自身位置并成为带队者。原生进入、重置与推进才提交团队汇合。明确团队规则为：带队者提交的原生进度使全队汇合，其他玩家独立方向不另生成输赢。不存在让各玩家各走各的六字节方案。

每次进度变化只增加一次序号；环境 tick 每 0.75 秒重播当前快照及带队者当前汇合位置（远端新序号样本未到时保留主机原生落点）。同序号不再次移动在线客机；丢包后接受最新完整状态，迟到/重启客机首次应用当前状态与汇合位置，不回放旧转向。个人恢复先完成，再应用迷宫基线，避免 journal 的中途坐标覆盖团队汇合位置。楼层就绪还要求该基线已应用。

最终恢复策略：`ResetRatMazeRecoveryBaseline()`同时清水位和缓存快照，等待恢复后的新主机位置。真实重连入口及首次/session/binding重新获席都调用，覆盖同epoch第二次短重连不再安装journal的路径。journal成功、主机续局首次应用仍单次清理，随后在枪魂位置处理之后Apply；环境tick只在有主机且ClientRecoveryBlocked解除后自动应用。普通重复获席与在线同seq包不重复拉人，不在每次握手重试清水位。最终夹具提取真实Reset、ClientRecoveryBlocked、AcceptWireSession及SlotAssign，193/0与16负控覆盖先reset/Apply、后到同seq新位置。

出口遮挡改为记录本次主机原生 Update 是否实际调用 `HandleNearestExitOcclusion`，下行保存 Occlusion 位；重播只依该位调用。原生首次进入（`:117`）、ResetMaze 和胜利（`:165`）不调用遮挡；正常继续（`:209`）、暂时失败经继续和最终失败（`:313`）调用。客机和远端带队时的主机初始汇合均不额外揭示出口。该位保留在周期快照中，首次丢包后仍能重放；同 seq 不重复产生该副作用。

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
6. ghost 输入增量新增：同文件 `HandleEnvironmentRequest(byte[] packet, Peer connection)`，在已有角色和 `EnvironmentPacketSize` / revision 检查之后、其他 kind 分派之前加入：

   ```csharp
   if (packet[25] == RatMazeWire.EnvironmentKind)
   {
       HandleRatMazeInput(packet, connection);
       return;
   }
   ```

主控已报告 aa1f 的 Environment / 普通 Reconnect 接线完成。本增量新增第 6 项；测试夹具直接调用接收方法，不能证明该分派已集成。

7. 本次 P1 新增共享接线：`TickClientRecovery` 内 `if (!clientRecoveryApplied && worldReady)` 的 journal 恢复成功分支，在 `RequireRecovery(ClientJournalRestoreCommitted(...), ...)` 之后、`clientRecoveryApplied = true;` 之前加入 `ResetRatMazeRecoveryBaseline();`。第 4 项既有 Apply 保留在 `latestWorldResult` / 枪魂位置处理之后。不得在每次恢复 tick 或每次握手发送时清水位。`HostContinuation.cs` 对应单次入口本提交已修改，无需主控再接。

缺少第 1–4 项时只是未接线候选：不允许将源码提交或单元测试结果当完整集成。尤其第 1/2 项缺失会使鼠层就绪等待基线，第 4 项缺失会让普通恢复握手先于迷宫汇合。

## 通道容量审查

复用 `MsgEnvironmentState=0x7D`，40 字节，`EnvironmentKind=20`。协调复查确认主仓和本分支的 `src/EtgMultiplayerBigShotgun.cs:14` 已定义 kind 18，且 Environment 主机请求分派、ACK、Mod 包形状分支已经引用；不能把 18 再给迷宫。按用户分配，19 留给 RatTrapdoor，Crest 保持 11，本票从原候选 19 改为当前空闲 20。主控接 kind 最大边界时需覆盖 20，不改 BigShotgun。

沿用 `ChannelId.State / UnreliableNoDelay`、现有 floor envelope 和源主机校验；不新增顶层消息、不改变各通道容量，不改 `World.cs` 或 `Session.cs`。40 字节远低于现有内部载荷限制。变化立即发送，鼠层稳定期每 0.75 秒一份快照；接收端单槽保存最新值。不是 ACK 日志或新可靠传输框架。

增量仍使用 kind 20：下行 status 5 的 byte29 bit2 为 Move，初始未进入状态为 false；bit3 为实际原生 Occlusion 调用标记。本次只扩展 flags，无新 opcode、kind 或长度。上行 status 6，40 字节；byte5=席位，8=房键，12=已应用 seq，16/20=位置，26=InExitCell，28/32=脚底偏移，27/36..39 保留零。仍为可替换状态输入，不占 kind18/19。输入格式在 RatMazeInputWire 接收边界校验一次；主控全局扩展判型需允许此 status6/kind20，不把它送入普通环境操作队列。

该通道没有可靠交付或逐步提交确认保证。正常推进、重置、成功和失败均保留最新完整状态，并在迷宫不再 active 后继续重播，直到楼层/会话清除；收端序号只用于去重和替换旧状态。首次终态包丢失时，后续快照送达才收敛；持续断网不能宣称送达。未收到初始快照时楼层就绪继续等待，未搬到汇合位置时既有 Boss/电梯集结条件继续生效。本票不更改这些条件，不把发送成功当对端完成。

现有 `Mod.cs:IsCompletePacket` 的环境分支允许 40 字节扩展；Rat 的字段/有限数/状态范围由 `RatMazeWire.TryRead` 在 Rat 接收边界一次校验，无需再在全局判型中重复解析。

## 独立验证命令与边界

下列命令本工作者均未执行。每次 `-Out` 必须选不存在的 TEMP 子目录；专用 runner 会清理自己生成的原生源码投影、可执行文件和临时依赖，只保留文本结果。

```powershell
pwsh -NoLogo -NoProfile -File tests/test_rat_maze_authority.ps1 -SourceRoot . -NativeRoot 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled' -Game 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' -Out "$env:TEMP/etgm-rat1266-recovery-occlusion-r3" -IncludeMutations
pwsh -NoLogo -NoProfile -File tests/test_floor_slot_assignment.ps1 -SourceRoot . -Out "$env:TEMP/etgm-rat1266-floor-independent-r1"
pwsh -NoLogo -NoProfile -File tests/test_recovery_save_slot.ps1 -Source ./src -Game 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' -RoslynDirectory $PSHOME -Out "$env:TEMP/etgm-rat1266-save-independent-r1"
```

专用测试在临时目录从真实 `decompiled` 提取完整 SystemController、原生 GetResourcefulRatSolution、WarpToPointAndBringCoopPartner、JournalEntry 缓存方法，与完整 Rat 产品 partial/wire、实际楼层答案前缀、场景长度方法和 LoadCustomLevelHook 一起执行真实 Harmony。

ghost 增量还提取原生 BestActivePlayer getter，补主机 ghost/活客机六步成功、远端出口格暂停、旧样本不能重复推进、不同角色落点、客机先进入而主机仍在入口、带队权保持、客机错误分支及倒地交棒用例。新增 ghost 读取、旧输入序号和初始拉回三个负控，现总计 10 个负控；全部待执行者运行。没有把 Parser.ParseFile 作为这些回归通过。

P1/P2 增量保留原 10 个负控，另加恢复水位未清、旧旗推断遮挡、漏采原生遮挡三个负控，合计 13 个待执行。新增同进程同层同 seq 新位置恢复一次、恢复前 journal 顺序、握手重复及恢复后在线重复不拉回用例；恢复入口由夹具模拟调用，仍须独立核真实 Reconnect 接线。遮挡用例使用非空出口及中间格，保留实际 ProcessCell 写入，观察 cell overrideOcclusion 与 Pixelator 更新次数，覆盖首进、远端首进、继续、胜利、入口重置、两次暂时失败和最终失败；不以空出口无副作用掩盖错误。

覆盖：客户端先走不同方向、六步正常成功、两次暂时失败与后续最终失败、入口重置、途中重启恢复、重复/倒序快照、迟到汇合、不同角色脚底偏移、纸条缓存进出切换、续局采用保存答案、鼠层描述符全部截断位置。通道协调补充：初始基线缺包、首次成功/失败终态丢包后的周期重播，以及终态重复包不重复移动。负控移除客机权威约束、去重、终态重播、入口进度、纸条失效、保存答案选择和字符串长度检查，应各自触发对应断言。均未执行。

几何/物理、原生加载就绪、个人恢复过程、网络发送、席位在线及生命查询由夹具模型提供；不运行 Unity，不测试网络封包路由及共享接线。已有 FloorSlot 夹具只将 Rat 基线视为已就绪，以保持其原楼层分派范围；真实 Rat 基线行为由专用测试覆盖。原生方法转译在实际程序集中的挂接、全量编译、共享接线检查、独立静态复核仍需执行者完成；不要以静态阅读或本测试代替这些工作。
