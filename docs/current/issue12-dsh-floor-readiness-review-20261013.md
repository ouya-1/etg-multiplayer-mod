# Gitea #12 · D2 楼层与前厅 readiness 独占证据（2026-10-13）

> ## ⚠ D3 前提更正（主审返工，**先读这一节，下面 D2 的记录作为历史保留**）
>
> **D2 的前提不成立**：运行中的会话里**没有**「8 秒超时 + 30 秒保留窗口到期后才彻底离开」这条链路。
> 逐行源码证据：`src/EtgMultiplayerFoyerLobby.cs:191` `TryHoldLobbySeat` 在 `sessionStarted` 时直接
> `return false`（不建保留）；`:260` `UpdateLobbyHolds` 在 `sessionStarted` 时清空 `lobbyHolds` 并 `return`；
> `src/EtgMultiplayerSession.cs:871` `DropConnection` 只在 `!sessionStarted` 时删 `participants`
> （超时那条路**保留**身份等原身份重连），`:891-896` 只有**显式离开**才调 `ReleaseDepartedSeat`，
> `:1053` 才是真正删 `participants` 的地方。
>
> ⇒ 运行中会话的席位靠**身份记录**留着，不靠 30 秒窗口。D2 用**连通掩码**（`ConnectedLobbyMembers()`，
> 只数 `lastRx < PeerTimeout` 的活连接）收缩 `lobbyLoadMembers`，会把一个**只是掉线、还会带着原身份回来**
> 的队友当成永久离开：要么**提前放行**（其余人就绪即开局），要么把**不足两人的队伍直接判回家**。
> 两条都违反运行会话的保留语义。**这不是补文档能了的事，本轮改了产品判定**。
>
> ### D3 修正后的合同（四条，逐条有正负控）
>
> 1. **只对身份真的释放的座位收缩**：判据是 `participants` 里是否仍持有该席位
>    （新增 `LobbySeatReservationMask()`），**不凭** connected mask / timeout 猜离会。
>    超时断线的座位**保留必需位**，继续阻塞；它回来时仍拿**原席位**。
> 2. **席位绑定到「参与者身份 + 连接句柄」**：新增 `lobbyLoadReadyOwner[slot]` / `lobbyLoadReadyHandle[slot]`，
>    在 `HandleFloorReady` 接受回执时写入、在屏障里消费。**同槽位换新身份**或**同一身份换连接**
>    （端点迁移/重连）都**不继承**旧 ready/ACK；合法重连由身份层清零 `loadedFloor`
>    （`src/EtgMultiplayerIdentity.cs:479` 的 `attached` 分支）后，必须**自己重新装载、重新上报、重新 ACK**。
> 3. **删掉 D2 的「不足两人立即回家」**：那是**新行为**、没有既有合同背书。屏障**仍只缩不长**；
>    人少了就沿用**既有 120 秒有界期限**那条经审路径（`src/EtgMultiplayerFloors.cs` 原 `LOAD_TIMEOUT` 分支原样不动）。
> 4. **同层真实 native ready 条件不放宽**：`NativeFloorReady` / `PeerLayoutAllowsBegin` / `layoutHash != 0`
>    这些判据一行未改；本轮没有强制 ready、没有强开门、没有传送、没有删玩家、没有拿超时丢状态。
>
> ### 一致性核对（只读源码，不改）
>
> - **描述符重发**：`BroadcastSessionState()`（`src/EtgMultiplayerSession.cs:945-957`）只发给 `lastRx < PeerTimeout`
>   的活连接；重连后 `lastRx = 0`（`Identity.cs:471`），所以返回的客户端会重新收到首层描述符。
> - **Begin 匹配**：`AcceptLobbyGameplayBegin` 要求 `IsClient && sessionStarted && generation == 1 && myFloor == 1 && epoch == sessionEpoch`。
> - **ACK 重试**：主机 `lobbyGameplayBegun` 后每 0.5 秒广播 Begin，直到位图取齐；客户端
>   `ready[6] = lobbyGameplayBegun && myFloor == 1`，重开客户端的 0 会**清位**（`Floors.cs` 的 `HandleFloorReady` 分支）。
> - **客户端输入释放**：只在 Begin 被接受、且 `ExplicitFloorRecoveryReady()`、且无 resume/recovery 前置时才放。
>
> ### 本轮实测（同一夹具、同一 runner；命令见 §3）
>
> - **红控（D2 代码，修复前）**：`checks=157 failures=7`，7 条正是上面第 1–3 条合同：
>   `a timed-out seat that still holds its identity never releases the barrier early` /
>   `a timed-out seat keeps its required bit while its identity is reserved` /
>   `a reconnecting identity must load and report readiness again` /
>   `a new identity on the same slot never inherits the previous ready report` /
>   `a stale ready never survives a new connection on the same identity` /
>   `a party below two waits on the existing deadline contract instead of inventing an early return` /
>   `the existing bounded deadline still returns a party below two`。
> - **绿控（D3 代码）**：`checks=157 failures=0`、`testExit=0`；跨度核验 `SPANS exit=0 members=81`（逐成员精确一致）。
> - **兄弟回归**：`test_floor_transition_trace` / `test_bossrush_floors` / `test_foyer_bossrush` /
>   `test_floor_loading_diagnostics` / `test_foyer_lobby` 五套 `exit=0`，`SIBLINGS verdict=ALL-GREEN`。
>   既有子探针 `HEARTBEAT_POSE checks=92 failures=18 runtime=stubbed-not-real-play` 是**桩模式既有读数**，非本轮回归。
> - **清理（每轮即清）**：红 `1,026,772 → 0`；绿 `1,086,738 → 0`；兄弟 `1,498,246 → 0`；
>   `ancestorsChecked=6/7`、`reparseChildren=0`、`residual=none`；三轮 `FENCE before/after: OK`（源码逐字节未变）。
> - **模型局限（不许写满）**：不跑 Unity body、不启动 EtG、不部署；`test_floor_readiness_native.ps1` /
>   `_scheduler.ps1` **未跑**（输出目录硬编码在 `local/` 且不产 prune 生成回执 → 记为 **BLOCKED**，
>   不补录、不改名搬移）。**真实程序集元数据 IL 与原生运行仍未验证**。
> - **#12 仍开放**：原生路径、Steam、真实四端、默认 D3D11 性能终验**均未完成**；不关闭 Issue/Goal。
>
> ### D3 交付身份（相对 `3a23bb8ac665c24ba10a716bcbce076402eddac6`，**未提交**）
>
> | 路径 | 字节 | SHA256 |
> |---|---|---|
> | `src/EtgMultiplayerFloors.cs` | 51,659 | `962F07EAC182C79F1B56D4F9679C3FAD7097640F8B34F422C277E4B7CF0A020F` |
> | `tests/FloorReadinessProductRegression.cs` | 60,377 | `7BD2462B7671790408F732C4CB8EB5A8B25EE2F5C20075EDE4C41AF1A44A7C30` |
> | `tests/test_floor_readiness_product.ps1` | 9,906 | `E310518A250E0C4C002A26AF0FEF118075FAA33E0D96EFF995A713034DB15E41` |
> | `tests/verify_floor_product_spans.ps1` | 8,281 | `CC837BAE023ED6DABBCD2697EB217A7EEB9D2549CE53717D06AAC6D41D5B93A2` |
> | 本文件 | 更新后见提交回执 | — |
>
> 未动的独占文件：`src/EtgMultiplayerFoyerLobby.cs` 80,510 B（`294C56862D4DACB8…`）、
> `src/EtgMultiplayerFoyerGate.cs` 7,900 B（`2A2952E8A4B4A14F…`）、
> `src/EtgMultiplayerFloorTransitionTrace.cs` 7,561 B（`DABD668356CA6E8F…`）。
> 未改任何 Session/Mod/World/协议文件，未改 `participants` 共享生命期。


本轮范围：**#12 楼层/前厅 readiness 同步**（Gitea #12 comment 291 登记）。实现与验证全部由 DSH（D）本人完成，
主协调者只做审查。**未关闭 #12、未宣称整项验收完成。**

- 受审基线：`3a23bb8ac665c24ba10a716bcbce076402eddac6`（= 当时 HEAD = origin/main）
- 母任务：`task_075c7df9ca50` / dispatch `ctx_f3a1d74edc13`（#14 的 `task_95df25464f7e` 已单独完成后**不再复用**）
- 角色名约定：本文件称「D2」。

---

## 1. 缺口：首层出发屏障的成员集合**只冻不缩**

### 1.1 现象（玩家可见）

四人/三人队伍在前厅按下出发 → 全队进入第一层原生装载 → 其中一名客户端在装载期间**彻底掉线**
（8 秒 `PeerTimeout` 判离线 + 30 秒断线保留窗口到期后，座位既不在线也不在保留窗口里）。
**剩下的人装载完成、原生就绪、就绪回执也上报了**，但输入屏障**不放行**：
房主视角全队被锁在输入层 `LobbyLoadInput` 里，直到 **120 秒**期限到达，然后按期限分支
`Floors.cs:522-534` 把**整队送回前厅**（原生装载还在途时更糟：`Floors.cs:525-527` 直接解散会话）。

### 1.2 源码路径与判据（全部为产品真实路径，非注释推断）

| 位置 | 事实 |
|---|---|
| `src/EtgMultiplayerFloors.cs:483-484`（本轮新增） | 屏障判据用的是**出发时冻结的集合** `lobbyLoadMembers` 与**实时连通集合** `ConnectedLobbyMembers()` 的**相等**比较 |
| `src/EtgMultiplayerFloors.cs:513` | `FoyerLobbyRules.CanBeginGameplay(lobbyLoadMembers, ConnectedLobbyMembers(), loaded, hostReady)` |
| `src/EtgMultiplayerLobbyRules.cs:74-80` | `CanBeginGameplay` = `hostLoaded && Count(frozen) >= 2 && frozen == current && (loaded & frozen) == frozen` |
| `src/EtgMultiplayerFoyerLobby.cs:89-99` | `ConnectedLobbyMembers()` = 房主位 ∪ **在线** peer（`lastRx < PeerTimeout`）∪ **断线保留**座位（`lobbyHolds`） |
| `src/EtgMultiplayerSession.cs:26` | `PeerTimeout = 8f` |
| `src/EtgMultiplayerFoyerLobby.cs:37-40,165,215` | 断线保留窗口 30 秒；到期后 `lobbyHolds` 删除该座位 |
| `src/EtgMultiplayerFloors.cs:456` | 屏障入口只要求 `lobbyLoadMembers != 0` |
| `src/EtgMultiplayerFloors.cs:873` | `ResetFloorDescriptors()` 把 `lobbyLoadMembers = lobbyLoadAcks = 0` |

**`lobbyLoadMembers` 全仓只有 3 处写入**：`Floors.cs:204`（写进首层描述符）、`Floors.cs:204` 的客户端侧对应
读点 `Floors.cs:315`、`Mod.cs:2904`（会话开始时 `= lobbyMembers`），外加 `Floors.cs:873` 的归零。
**没有任何一处按"实时连通集合"收缩**。于是座位一旦彻底离开，`frozen != current` **永远成立**，
`CanBeginGameplay` 永假 —— 这正是 1.1 的 120 秒锁。

### 1.3 被源码**反驳**的假设（记录，不制造 bug）

- 「客户端缺来源校验，非配置对端可以直接推进大厅就绪」：**不成立**。`EtgMultiplayerSession.cs:82-91`
  在分发之前就要求 `manualPeer.Equals(from)`，其余来源计入 `srcMismatch` 并丢弃；`MsgLobbyGameplayBegin`
  的分发点（`EtgMultiplayerSession.cs:225`）在这道闸门之后。**未改任何一行**。
- 断线保留中的座位（`lobbyHolds`）继续算作成员：这是设计 §8 的**有意**语义（保留窗口内等原身份重连），
  本轮**不改**；收缩只发生在保留窗口到期、座位彻底离开之后。

---

## 2. 反例与正控（先红后绿，同一夹具同一 runner）

夹具 `tests/FloorReadinessProductRegression.cs` 新增 `Case("lobby-member-departure")`，
驱动**真实抽取的产品方法**（`TickLobbyLoadBarrier`/`CanBeginGameplay`/`ConnectedLobbyMembers` 等），不是复制算法。

### 2.1 红控（修复前，实测 `checks=149 failures=3`）

| 断言 | 修复前 | 语义 |
|---|---|---|
| `two remaining ready members release the first-floor barrier after a seat left for good` | **FAIL** | 槽 2 彻底离开、槽 1 已就绪 ⇒ 剩下两人应放行 |
| `barrier membership shrinks to the live party` | **FAIL** | 屏障成员集合应收缩到实时队伍（`7 → 3`） |
| `a party below two takes the sanctioned foyer return immediately instead of the bounded deadline lock` | **FAIL** | 只剩房主时应立刻走经审的回家路，而不是等满 120 秒 |

同时**已通过**的对照（证明反例不是"夹具不肯放行"）：

- `all three matching layouts release the real first-floor barrier` —— 三人全部真实就绪时**正常放行**（合法场景正控）。
- `one member still loading keeps the whole party in the barrier` —— 仍在装载的成员**仍然挡住**全队。
- `a seat outside the departure set can never grow the barrier or vouch for it` —— 屏障期间新出现的座位**不能替任何人作证**。
- `a departed seat never resolves the barrier through the deadline path` —— 离开的座位**从不**通过期限分支解决屏障。

红控运行：`checks=149 failures=3`、`compileExit=0`、`testExit=1`、源码栅栏前后逐字节一致、
Temp 根 `1,012,014 → 0` 字节、残留 `none`。

### 2.2 最小修复（`src/EtgMultiplayerFloors.cs:478-506`，+29/-0）

```csharp
byte liveLobbyMembers = ConnectedLobbyMembers();
byte departedLobbyMembers = (byte)(lobbyLoadMembers & ~liveLobbyMembers);
if (departedLobbyMembers != 0)
{
    lobbyLoadMembers &= liveLobbyMembers;      // 只收缩，不新增
    lobbyLoadAcks &= lobbyLoadMembers;
    LogBoth("LOBBY LOAD_MEMBER_LEFT dropped=" + departedLobbyMembers + " members=" + lobbyLoadMembers);
    if (FoyerLobbyRules.Count(lobbyLoadMembers) < 2)
    {
        // 与期限同一条经审的回家路，但理由是"没人可等了"，不是"等够时间了"
        if (GameManager.Instance.IsLoadingLevel) { LeaveMultiplayerToMainMenu(); }
        else { RestartToFoyer(); }
        return;
    }
}
```

**为什么它没有越过用户禁令**：

- **不强制 ready**：仍然要求每个留下来的成员交出**真实**就绪回执（`peer.loadedFloor == 1` + 布局指纹 +
  `PeerLayoutAllowsBegin`），收缩本身不给任何人置位。
- **不强行开门/传送/杀敌**：只改屏障的成员集合判据，不动原生门禁、不动房间、不动玩家。
- **不以超时丢状态代替完成**：恰恰相反 —— 去掉了「必须等满 120 秒才回家」这条对超时的依赖；
  少于两人的回家路复用的是**已经在期限分支里经审的**那两条出口。
- **不永久拒绝/不删玩家**：只把"再也提交不了就绪的座位"从等待集合里移除；座位/身份数据一律不动。
- **只许收缩**：`&=` 只可能减少位，屏障期间出现的座位永远进不来（2.1 的第四条对照即为反证）。

**交互检查（未改但已核）**：`src/EtgMultiplayerFoyerBossRush.cs:110-111` 的 Boss Rush 集合判据
`FoyerRushAssemblyMask() == lobbyLoadMembers` —— 收缩后它要求的是**实际留下的队伍**，与"离开的人不可能到场"一致；
未改该文件，`test_foyer_bossrush.ps1` 回归通过（见 §3）。

---

## 3. 验证（可复跑命令 + 实测结果）

唯一驱动：`local/issue12/run_floor_readiness.ps1`（每次全新 GUID Temp 根、前后源码栅栏、finally 全额清理）。
每个 runner 的真实新输出只有它自己的 Temp 根。

| # | 命令 | 实测 |
|---|---|---|
| 1 | `pwsh -NoProfile -File local/issue12/run_floor_readiness.ps1 -Label red7 -ExpectFailure` | `checks=149 failures=3`、`testExit=1`、`RED-AS-EXPECTED` |
| 2 | `pwsh -NoProfile -File local/issue12/run_floor_readiness.ps1 -Label green3 -VerifySpans` | `checks=149 failures=0`、`testExit=0`、`GREEN-OK` |
| 3 | （#2 内含）`tests/verify_floor_product_spans.ps1 -Run <temp> -Out <temp>/spans.json` | `FLOOR-SPANS members=77`、exit 0、抽取合同逐成员精确一致 |
| 4 | `pwsh -NoProfile -File local/issue12/run_floor_siblings.ps1` | 5 套全绿，见下表 |

兄弟套件（#4 实测，全部 exit 0）：

```
test_floor_transition_trace.ps1      exit=0
test_bossrush_floors.ps1             exit=0
test_foyer_bossrush.ps1              exit=0
test_floor_loading_diagnostics.ps1   exit=0   FLOOR_LOADING_DIAGNOSTICS_PASS checks=12
test_foyer_lobby.ps1                 exit=0   （内含 HEARTBEAT_POSE checks=92 failures=18 runtime=stubbed-not-real-play，
                                               属该 runner 自带的桩运行读数，runner 自身判定 exit 0；本轮未改该链路）
```

证据身份（本轮实测，`Get-FileHash -Algorithm SHA256`）：

| 产物 | 字节 | SHA256 |
|---|---|---|
| `src/EtgMultiplayerFloors.cs` | 50,051 | `2822DE7E0FD765C76C17D820FC557B9DDBB4BB3D5EBFD3C89D0B2F46C9EC35AA` |
| `tests/FloorReadinessProductRegression.cs` | 54,721 | `25DF006FFC9E233DA95B546D2F6BB8B464BA2C364EEE9541A6F7584801552C7B` |
| `tests/test_floor_readiness_product.ps1` | 9,814 | `B8EE24C1848B263EE639B96F05130B142F91FDEE19563496A64FB9A64D054744` |
| `tests/verify_floor_product_spans.ps1` | 8,213 | `61EC2DA08F57FEE8D0D9D1C167C603CFDB080D783BDD8C25947AA036C9BAFCD6` |
| 编译产物 `FloorReadinessProductRegression.exe`（#2 那一轮） | — | `7541CF504A9439F1FFB70E89784EBF82C1C0F0078BBBA554C6BD2F282772D55F` |
| `csc.exe`（编译输入身份） | 2,569,832 | `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` |

**源码栅栏**：每一轮在 runner 运行前后对 `Floors.cs`/`FoyerLobby.cs`/`FoyerGate.cs`/`FloorTransitionTrace.cs`/
`LobbyRules.cs`/`LayoutBarrier.cs`/夹具/runner/`csc.exe` 逐一复算 SHA256，实测**全部逐字节未变**。

限定 diff：`git diff --stat HEAD -- src/EtgMultiplayerFloors.cs tests/FloorReadinessProductRegression.cs`
= `2 files changed, 83 insertions(+), 2 deletions(-)`（`Floors.cs` +29/-0 的单一 hunk，夹具 +52/-2）。
**其它 worker 的文件一个未动**（`FoyerLobby.cs`/`FoyerGate.cs`/`FloorTransitionTrace.cs`/`LobbyRules.cs` 的
`git status --porcelain` 输出为空）。

### 3.1 未执行与本轮不覆盖

- **未执行** `tests/test_floor_readiness_native.ps1` 与 `tests/test_floor_readiness_scheduler.ps1`：
  两者的输出目录**硬编码在 `local/` 且不产出 `tools/prune_local_outputs.ps1` 生成回执**
  （`prune_local` 只接受 `tools/`/`tests/` 下的 runner 作为生产者，且申报名只收 `.cs/.exe/.log`）。
  按本轮纪律「不补录无回执 local 残留」，**本轮不制造这类残留，故未运行**。
  ⇒ 因此 **真实游戏程序集元数据 IL 这条覆盖仍记为未验证**，不得用本轮结果代替。
- **未做**：不运行 Unity 原生方法体、不启动游戏、不部署、不覆盖 `build`/正式插件、不读写存档配置、
  不复用任何旧部署授权、不碰飞书。**没有**真实四端 / Steam / 默认 D3D11 性能 / 真机时序证据。

---

## 4. 清理与残留（每轮即清）

| 轮次 | 输出 | 清理前 | 清理后 | 残留 |
|---|---|---|---|---|
| 红控（含中间失败轮） | `%TEMP%\etgm-issue12-d2-red*`（全新 GUID） | 1,012,014 / 1,011,869 / 912,863 字节等（逐轮实测） | 0 | `none` |
| 绿控 #2 | `%TEMP%\etgm-issue12-d2-green-*` | 1,016,317 | 0 | `none` |
| 绿控+抽取合同 #3 | `%TEMP%\etgm-issue12-d2-green2-*` | 1,071,449 | 0 | `none` |
| 绿控（BOM 复原后） | `%TEMP%\etgm-issue12-d2-green3-*` | 1,071,452 | 0 | `none` |
| 兄弟套件 | `build/{floor-transition-trace,bossrush-floors,foyer-bossrush,heartbeat-pose}-*` + 3 个测试 exe | 1,495,024 | 0 | `none` |

- 顶部 Temp 根扫描：`etgm-issue12-*` 目录 **0 个**（跑完全额清理）。
- 兄弟套件的 7 个新增项**逐个**核对：绝对路径必须落在 `build\` 之下、目标自身非重解析点、
  完整祖先链（实测 7 级）无重解析点、子树内无重解析子项，然后按字节记账删除。
- `build/` 的 3 个测试 exe（`FoyerLobbyRulesTests.exe`/`TeamEntryWireTests.exe`/`LobbyNavigationTests.exe`）
  在运行前**不存在**（已实测），运行后按上面的边界核对删除，未触碰任何既有产物或正式插件。

**保留的必要输入（`local/issue12/`，3 文件 / 14,220 字节，不属可删生成物）**：

| 文件 | 字节 | SHA256 | 用途 |
|---|---|---|---|
| `read_gitea_bounded.ps1` | 2,494 | `FF21333475BE7E8A6D6DDE9F0437B65E0A1D9F6BFDC98BD7707E870EA73CB5BB` | 有界只读 #12/#4 正文与评论（无落盘、不建快照） |
| `run_floor_readiness.ps1` | 6,799 | `0337E73BF828BAFBDFDBEE244C47A331180782CA9D49C85B90398254F7BF7B3B` | 产品路径回归驱动（Temp 根 + 源码栅栏 + 全额清理 + 抽取合同） |
| `run_floor_siblings.ps1` | 4,927 | `870DC296AC646E9138BC7BFCFC227B0292BB987940BACE9A24A3AD93A3A90E8D` | 兄弟套件驱动（新增 build 产物逐个核对边界后清理） |

它们是**手写输入**，不是生成物：`prune_local.ps1` schema 3 只接受「已审可再生的单文件生成物」，
故这三个文件**当前不可经 schema 3 清理**，记为 **`BLOCKED`（保留用途明确）**，不补录回执、不改名搬移。

---

## 5. 交付路径（供主审按明确路径提交，`refs #12`，**不关闭 #12**）

```
src/EtgMultiplayerFloors.cs                     M   50,051  2822DE7E0FD765C76C17D820FC557B9DDBB4BB3D5EBFD3C89D0B2F46C9EC35AA
tests/FloorReadinessProductRegression.cs        M   54,721  25DF006FFC9E233DA95B546D2F6BB8B464BA2C364EEE9541A6F7584801552C7B
docs/current/issue12-dsh-floor-readiness-review-20261013.md  ??  本文件
```

- 公共状态文档（`docs/current/PROJECT_STATUS.md`、`NEXT_GOAL.md`）**本轮未改**：按独占范围约定属"先 ask"，
  等主审批准后再更新。
- `local/issue12/` 三个助手**不入 Git**（工作区输入）。

## 6. #12 现状（不许写满）

- 本轮的**离线产品路径**证据：真实 `TickLobbyLoadBarrier` 抽取执行、149 项断言、抽取合同 77 成员精确、
  5 套兄弟回归全绿。
- **未验收**：真实原生就绪（`NativeFloorReady` 的真实 Unity 运行时结果）、真实四端时序、Steam、
  默认 D3D11 性能、真实断流/重连/丢包组合时序，以及**真实游戏程序集元数据 IL**（§3.1）。
- 因此 **#12 保持开放**，本轮不宣称整项完成，也不把离线通过写成终验。

## 7. D4 主审返工：Begin **之后**的收缩与 ACK 失效（2026-10-13）

主审指出 D3 只把「席位收缩 / 回执绑定」放在 `!lobbyGameplayBegun` 块内，因此 Begin 放行之后仍有两个真实缺口。
两个都**不是**文档问题，已在产品里修掉。

### 7.1 缺口 A：Begin 之后永久离开的座位让 Begin 重播占满整层

`TickLobbyLoadBarrier` 末尾的 Begin 重播条件是
`lobbyGameplayBegun && (lobbyLoadAcks & lobbyLoadMembers) != lobbyLoadMembers`（每 0.5 秒一次，`Floors.cs:532-541`）。
D3 的收缩块在 `!lobbyGameplayBegun` 内 ⇒ **主机已经 Begin、某成员还没 ACK 就永久离开**时，
`lobbyLoadMembers` 仍含该座位 ⇒ 条件恒真 ⇒ 这条 0.5 秒一次的广播会**一直持续到本层结束**（真实频道占用，不是显示问题）。

### 7.2 缺口 B：Begin 之后换身份/换连接不会主动使旧 ACK 失效

旧 ACK 只在「新回执带着 `packet[6]==0` 落地」时才可能被清（`Floors.cs:899-907`）。
同槽位换了身份、或同一身份换了连接之后，旧 ACK 仍被当作「这条连接收到过 Begin」。

### 7.3 修法（只在本域，最小）

1. **收缩提到 Begin 之外**：`LobbySeatReservationMask()` 的收缩现在**无条件**跑（Begin 前与后都跑），
   仍然**只收缩不增长**、仍然只认「席位身份是否还被保留」。
2. **冻结掩码随收缩同步**：`currentFloorDescriptor.lobbyMembers = lobbyLoadMembers`，
   否则下一次 `BroadcastSessionState()` 会把已释放的座位随旧描述符并回客户端。
3. **Begin 之后按绑定重核 ACK**：新增 `LobbyAckSeatsStillBound()`，
   `lobbyLoadAcks &= LobbyAckSeatsStillBound()`。**这只影响主机的重播条件**——
   `lobbyGameplayBegun` 不回退、输入不会被重新接管，**没有人被重新锁回屏障**。
4. **连接代次读来源后再定**：`PeerHandle.id` 由进程级分配器发号、跨 UDP/Steam 共用、
   从 1 起、**永不返回 0、到上限明确失败而不回绕**（`Transport.cs:286-301`），`Equals` 只比 id（`Transport.cs:265-268`）
   ⇒「新连接必得不同句柄」是既有契约而非假设。另补 `originBinding`（participant+incarnation 的连接命名空间）
   做附加收紧，但**以句柄为准**：同身份的端点迁移会换句柄而**保留** `originBinding`（`BindPeerOrigin` 命中即原样返回），
   所以 origin 不能替代句柄。
5. **不发明新的回家时机**：删掉 D2/D3 里「不足两人立刻回家」那一支（那是行为变化、也没有既有合同背书）。
   回家时机仍只有既有的 120 秒期限那一条，**未改**。

### 7.4 描述符重放的消费者事实（验证，非假设）

- 主机重建的字节里 `[26]` **就是收缩后的掩码**（本条有断言）。
- 已经持有首层描述符的客户端再收到**同代**描述符时，既有守卫直接拒绝
  （`AcceptFloorDescriptor`：`floor.generation <= currentFloorDescriptor.generation` ⇒ `return`，`Floors.cs:281-282`）
  ⇒ **旧掩码不可能把已释放的座位并回**冻结集合（本条有断言）。

### 7.5 红→绿（同一夹具、同一 runner、同一抽取合同）

| 轮次 | 结果 | 说明 |
|---|---|---|
| D4 红 | `checks=175 failures=7` | 7 条新控制**全部**失败：显式释放后席位与 ACK 未同时掉、重建描述符未带收缩掩码、同代重放、从未 ACK 的座位离开后重播不停、暂断 ACK 未失效、同槽新身份 ACK 未失效、同身份新连接 ACK 未失效 |
| D4 绿 | `checks=175 failures=0` | 同上 7 条全部转绿；`SPANS members=83 exit=0`；`FENCE OK` |

控制覆盖：Begin **前**暂断/显式释放、Begin **后**暂断/显式释放、ACK 已到/从未到、
旧身份+新连接、同槽位新身份、只收缩不长大、契约「不超过实际成员」。
**历史保留**：`149/3`、`157/7`、`157/0` 原样保留，不称新用例已过。

### 7.6 兄弟回归（本轮实跑）

`test_floor_transition_trace.ps1` 42 项、`test_bossrush_floors.ps1` 207 项、
`test_foyer_bossrush.ps1` 135 项、`test_foyer_lobby.ps1` 62+14 项、
`test_floor_loading_diagnostics.ps1` PASS —— 全部 `exit 0`，本次不再重复 `native`/`scheduler` 两套（理由同 §3.1）。

### 7.7 runner 形态（主审可运行）

`local/issue12/run_floor_readiness.ps1`：**独占全新 GUID Temp 根** → 边界断言 →
**完整 `try/finally`** → 前后源码/runner/csc 栅栏（SHA）→ 运行 `-VerifySpans` 抽取合同 →
清理前核**绝对根、完整祖先链、子树重解析点、本轮活跃消费者**（按可执行路径落在本轮目录内逐个确认）→
同 pwsh 删除本轮目录 → 写**轻量结果** `local/issue12/last-<label>.json`（不含任何反编译/原生全文）→
**BLOCKED 或源漂移一律非 0 退出**（BLOCKED=3、DRIFT=4）。

### 7.8 编码栅栏

`src/EtgMultiplayerFloors.cs` 的 UTF-8 **BOM 曾被编辑器剥掉**，已还原（54,870 → 54,873 字节，首三字节 `EF BB BF`），
行尾保持 LF 未变（`crlf=0`）——**没有无关编码变更**。另外三个被改文件在 HEAD 本来就没有 BOM，保持无 BOM。

### 7.9 I3 冻结窗口

`src/EtgMultiplayerFloors.cs` 自本轮结束起**冻结**，身份：
`54,873 字节 / DCD8C4DE6DB6982D7BB6B18D6E9A98C09C80BF6634BD1AAFCF83A9C05C01D6D7`；
直到主审下一轮派工之前不再改动。`src/EtgMultiplayerFoyerLobby.cs` / `FoyerGate.cs` / `FloorTransitionTrace.cs` 本轮**未改**。

### 7.10 本轮清理（每轮即清，同 pwsh）

`932,312`（红·编译期）→ `1,043,997`（红）→ `1,049,996`（绿1）→ `1,050,345`（绿2）→ `1,109,908`（终跑+spans）字节，
删除后**均为 0**，`residual=none`、`liveConsumers=0`；兄弟回归与诊断回归各自 Temp 目录亦为 0 字节后删除。
`local/issue12/` 仅保留**手写输入**（`read_gitea_bounded.ps1`、`run_floor_readiness.ps1`、`check_encoding.ps1`、`restore_bom.ps1`）
与轻量结果 `last-d4-final.json`，**不入 Git**；它们不在 `prune_local.ps1` schema 3 可删范围（未产生成回执）→ 记 `BLOCKED`，
**不补录、不改名、不搬移**。

### 7.11 边界（不许写满）

真实 Unity 运行时、真实四端时序、Steam、默认 D3D11 性能、真实游戏程序集元数据 IL **均未验收**；
本轮只证明**离线产品路径**（真实 `TickLobbyLoadBarrier` / `HandleFloorReady` / `AcceptFloorDescriptor` 抽取执行）。
**#12 保持开放**，不使用关闭关键词，公共 `current` 与台账本轮未改。

## 8. D5：把受审驱动放进仓库（runner 可提交性返工，2026-10-13）

### 8.1 缺口（主审指出的真问题）

`tests/test_floor_readiness_product.ps1`（tracked）默认输出到 `local/floor-readiness-regression-*`，
全段**没有** `finally`、没有结束 fence、也不自动清理；被报告成"已升级"的那个 wrapper 只存在于**未提交**的
`local/issue12/run_floor_readiness.ps1` —— 主审按 tracked 默认命令跑不到，克隆仓库更是没有它。

**修法**：新增 tracked 驱动 `tests/run_floor_readiness_review.ps1`（**12,168 字节 /
`E41D6723C08E2AE8B49DDCDA59C7A059EEA4AE8700F95940BC4A4A30C182AB42`**）作为**唯一正式入口**；
本轮**未改** `test_floor_readiness_product.ps1`（仍是 `B3140EA7…`）与 `verify_floor_product_spans.ps1`（仍是 `7F8EE227…`）的判定逻辑。
`local/issue12/run_floor_readiness.ps1` **不是**入库 runner，只作历史工作区脚本保留（**不删除、不搬移、不改名**）。

### 8.2 正式可复跑命令（唯一入口）

```powershell
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d5-review -VerifySpans
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d5-fence-neg -InjectFenceDrift   # 安全负控
```

边界：输出根是**独占全新 GUID 的直接 Temp 根**（`%TEMP%\etgm-issue12-review-<label>-<guid32>`，
断言必须落在 `%TEMP%` 之下且**拒绝复用已存在目录**）；只有**轻量结果**写到
`local/issue12/review-<label>.json`（判据 + 身份 + 清理前后字节），**不复制程序集、不写仓库其它位置**。

### 8.3 主审点名的三处，逐条改掉

| # | 旧行为 | 现行为 |
|---|---|---|
| 1 | `finally` 里源重哈希抛错会**跳过**清理与轻量结果 | 结束 fence、清理、轻量记录**三段各自 try/catch**：fence 抛错 → `FENCE-FAIL` + `exit 4`；清理抛错 → `CLEANUP-FAIL` + `exit 3`；记录抛错 → `exit 5`。**任一段抛错都不阻止另外两段执行** |
| 2 | `Get-LiveConsumers` 只看 root 下的 exe 镜像，漏掉实际执行的 pwsh/csc，却宣称"无消费者" | 被测 runner 以**真实子进程**启动并记录身份（`pid / file / args / exited / exitCode`），`WaitForExit(600000)` 等它到**终态**（超时即 kill 并 FAIL）；清理前只按"是否还有进程以本轮目录为镜像"做**本轮依赖**核验，不再宣称"所有消费者"。被调用的 `pwsh`/`csc` 身份由父子关系与终态覆盖 |
| 3 | `Get-ChildItem -ErrorAction SilentlyContinue` 可能把**不可枚举**当空目录 | 全部枚举改 `-ErrorAction Stop`：子树不可读、祖先不可读都会让该段抛错并按 `BLOCKED`/`FAIL` 非 0 退出，**不当作"干净"** |

另外：**全部实际输入 15 个**（10 个 src + `decompiled/GameManager.cs` + C# 夹具 + runner + spans 核验器 + `csc.exe`）
前后各算一次 SHA256 并逐项比对，**结束 fence 独立于清理、在清理之前**完成。

### 8.4 本轮实测

| 运行 | 结果 |
|---|---|
| 主路径 `-Label d5-review -VerifySpans` | `checks=175 failures=0`、`SPANS members=83 exit=0`、`FENCE inputs=15 OK`、`CLEANUP 1,111,062 → 0 residual=none liveImages=0`、**exit 0** |
| 安全负控 `-Label d5-fence-neg -InjectFenceDrift` | `FENCE DRIFT <injected>`、**exit 4**，且 **cleanup 仍执行**（`1,050,720 → 0 residual=none`）、轻量结果仍写出 → 证明三段独立 |

轻量结果：`local/issue12/review-d5-review.json`（4,421 字节 / `8003FD0FE3585A9BC4F1D05B46122019A6C116CD01E3A928F93EA9EDA106EE28`）、
`local/issue12/review-d5-fence-neg.json`（4,483 字节 / `1AD93F298C0627B60BC14F816261D62B4B5FC52EB9E8765BAEB88070C9D1EC96`）。

### 8.5 历史保留与边界

`149/3`、`157/7`、`157/0`、`175/7`、`175/0` 全部原样保留，**不改成最新**；D2/D3/D4 的结论与前提更正同样保留。
真实 Unity 运行时、真实四端时序、Steam、默认 D3D11 性能、**真实程序集元数据 IL** 与 `scheduler` 两套**仍未验证**；
本轮只证**离线产品路径**。未 commit/push、未改公共 `current` 与台账、**#12 保持开放**。

## 9. D6：结果合同与真 finally（主审驱动返工，2026-10-13）

D5 的驱动被主审用**纯内存原文 AST 探针**复现出一个真 P1：`$testExit = if ($null -ne $result) { [int]$result.testExit } else { -1 }`
遇到 `compileExit=1 / testExit=null` 会折成 **0**，而且出口**从不看 runner 子进程的 `$exit`** ——
于是**编译失败、子进程 exit 1 也能让 driver 退 0**。这一条已在 D6 修掉，并新增可复跑的安全负控复现它。

### 9.1 结果合同（严格，两模式各有清晰口径）

真实 schema 来自 tracked runner（`test_floor_readiness_product.ps1:151-158`）：
`passed / expectedFailure / compileExit / testExit / protocol / executableSha256 / failures / output / compiler / compiledInputs`。
**没有 `checks` 字段** —— 阳性计数改为从 evidence 的 `output` 里实算 `PASS`/`FAIL` 行数（必须 > 0）。

| 检查 | 正常模式 | `-ExpectFailure` 模式 |
|---|---|---|
| `result.json` 存在且可解析、非空 | 必须 | 必须 |
| 必需字段 `compileExit/testExit/passed/failures/executableSha256/protocol` | 全部存在且类型正确 | 同 |
| `compileExit` | `= 0`（编译错不得 PASS） | `= 0` |
| `testExit` | `= 0` | `= 1` |
| `failures` | 空 | 非空 |
| `passed` | `= true`（结果符合本轮预期） | `= true`（**真的失败过**才算符合预期） |
| `PASS/FAIL` 行数 | `> 0` | `> 0` |
| `executableSha256` | 64 位十六进制 | 同 |
| runner 子进程出口 | `= 0` | `0`（suite 按预期失败时 runner 正常收尾） |
| `VerifySpans`（开启时） | `exit 0` **且** `spans.json` 写出并可解析、`members > 0` | 同 |

**任一条不满足 → `exit 6`**：缺字段 / null / 坏 JSON / 编译错 / runner 结果写后异常 / VerifySpans 没完成，都不 PASS。
出口码：`3` 清理受阻、`4` 源漂移、`5` 结果写失败、`6` 合同不满足、`7` 子进程超时（**infra fail，不是产品红**）、`8` 运行期异常。

### 9.2 其余实际缺口一并修掉

| # | 缺口 | 现行为 |
|---|---|---|
| 1 | 只有前段 try/catch，后三段不在真 `finally` | 整个主体进 `try { … } finally { … }`；fence / 清理 / 记录**三段各自 try/catch**，任一段抛错不吞另外两段，且都影响最终非 0 出口 |
| 2 | `$inputs` 漏本 driver 与真实 pwsh | 输入表 **17 项**：10 个 src + `GameManager.cs` + 夹具 + runner + spans 核验器 + `csc.exe` + **pwsh** + **本 driver** |
| 3 | `ReadToEnd`→`stderr`→`WaitForExit`：超时在阻塞读之后才检查 | `ReadToEndAsync()` 两条异步管道 + `WaitForExit(TimeoutSeconds*1000)` **有界等待**；超时即 `INFRA-FAIL`，只 `Kill($true)` **确证由本 driver 启动**的那棵进程树（`startedByThisDriver=true`），不动 agent/其它 worker |
| 4 | 清理只按"root 里有没有 exe 名字"判断依赖 | 清理前核 **本 driver 那个 child pid 是否已不存在**（`childExited`），并如实记录；`csc`/`pwsh` 在 root 之外不再被当成"没依赖" |
| 5 | Label 未校验；root 只查自己 | `Label` 必须匹配 `^[A-Za-z0-9][A-Za-z0-9._-]{0,39}$` 且不含 `..`；root 必须是 `%TEMP%` 的**直接子目录**；**完整祖先链**逐级查重解析点 |
| 6 | `review-$Label.json` 会被覆盖 | 每轮新文件 `review-<label>-<guid8>.json`（目标已存在即拒绝），**历史不覆盖** |
| 7 | 结果合同只看结果文件 | runner 子进程出口、`compileExit`、`testExit`、`VerifySpans` 出口**全部进合同** |

### 9.3 本轮实测（全部在本轮新 GUID Temp 内）

| 运行 | 结果 |
|---|---|
| 主路径 `-Label d6-review -VerifySpans` | `checks=175 failures=0`、`SPANS members=83`、`FENCE inputs=17 OK`、`CLEANUP 1,111,062 → 0 childExited=True residual=none`、`CONTRACT verdict=OK`、**exit 0** |
| 负控 `-Label d6-neg-result -InjectBadResult missing-test-exit`（P1 复现） | `CONTRACT errors=缺字段 testExit \| 缺字段 failures \| compileExit != 0 \| testExit 缺失或为 null（此前会被 [int]$null 折成 0） \| passed != true`、**exit 6**，且清理仍执行（`1,034,468 → 0`）、轻量结果仍写出 |
| 负控 `-Label d6-neg-fence -InjectFenceDrift` | `FENCE inputs=17 DRIFT <injected>`、**exit 4**，清理仍执行（`1,050,720 → 0`） |

负控证明的正是主审那条：**合同/源身份失败不会被吞，也不会跳过清理与记录**；D5 的 `175/0` 结论按历史保留，**不重标为"主审已通过"**。

### 9.4 暂冻供独立复跑

`tests/run_floor_readiness_review.ps1` 与本文档自本轮结束起**暂冻**（哈希见 §9.5），等主审独立复跑；
`src/EtgMultiplayerFloors.cs`（`DCD8C4DE…`）与 C# 夹具 / 抽取 runner **本轮未动**，仍按 D5 的冻结状态。
未 commit/push、未改公共 `current` 与台账、**#12 与 Goal 保持开放**；旧 local/Temp/build **一律未删未搬**。

### 9.5 D6 冻结身份

```
tests/run_floor_readiness_review.ps1        20,547 B  83115A7B01BB823DB30D5FB5C71E0196FFDCC7D973BDE369DC7FC4E56263420D
```

本轮轻量结果（每轮新 GUID，不覆盖历史）：

```
local/issue12/review-d6-review-a126769b.json       5,054 B  306E96652830FE31F221EDE91E4CCB97D0F8B6DC58D813AD46A965C8885A41D2
local/issue12/review-d6-neg-result-b5b8acac.json   5,504 B  0166C5386FCC8B738CBDDAFACFC58D5D16E166816BC2A0F0DF23F285C2E7C409
local/issue12/review-d6-neg-fence-8baa24b6.json    5,119 B  DB3B948BB743F63666F1241364E5D1741B6F820C682C9D54EA41689AC280DCE8
```

（`review-d6-review-b74007fa.json` / `review-d6-neg-*-*` 的另一份是收紧合同前的中间轮，按"历史不覆盖"原样留着。）

## 10. D7：驱动边界返工（2026-10-13）

主审读 `83115A7B…` 之后点名的残留，**逐条改代码**（不是声明）：

| # | 残留 | 现行为 |
|---|---|---|
| 1 | 生成前只做字符串直接根核对，没走完整祖先 reparse 检查就启动 child 建输出；cleanup 又把 `badAncestor == tempBase` 置 null（**豁免 Temp 根**），与合同相反 | **生成前** `PREFLIGHT` 从 tempBase 走到盘根逐级查重解析点，任一级是 junction/reparse 就 `PREFLIGHT-REFUSE` → **exit 9，不生成任何输出**；**删除前**从目标自身到盘根逐级查，**目标与所有祖先都不豁免**，不满足即 `BLOCKED` 且保留残留 |
| 2 | `ExpectFailure` 下 `childExit` 允许 0 或 1，会把"有效红结果写完后 runner 又抛错"当验收成功；`passed` 用 `-ne $true` 比较，`"True"`/`1` 可能被接纳 | 读真实 runner 合同（`test_floor_readiness_product.ps1:150-161`：符合预期 → `passed=true` → 正常收尾 exit 0；不符合 → 结果已写盘再 throw ⇒ childExit=1）⇒ **两模式都要求 `childExit == 0`**，非 0 一律 contract fail。`testExit`（测试执行码）与 `childExit`（wrapper/基础设施码）**分开校验**；`passed` 必须是**真布尔**、`failures`/`output` 必须是**真数组** |
| 3 | `WaitForExit` 超时后 `Kill` 没有有界终态确认，接着 `GetResult` 仍可永久等管道；`spanVerifier` 也是无界同步调用 | 本轮唯一小助手 `Invoke-BoundedChild` 统一负责 runner 与 span 核验器：准确 PID / 启动 / 有界等待 / 双流 `ReadToEndAsync` 有界读取 / `Kill($true)` 后再 `WaitForExit(10000)` **确认终态**；**未确认退出 → infra fail（exit 7）且不删它消费过的输出根**；超时不算"变异体被杀" |
| 4 | `BLOCKED` 分支 `bytesAfter` 初值 0，会把**未删**的残留写成 0 B；结果写盘是 `Test-Path` + `Set-Content`，不是 CreateNew | `BLOCKED` 时**实测**残留字节（测不到写 `null` + `residualBytesKnown=false`，绝不写 0）；轻量结果改 `[IO.File]::Open(path, FileMode::CreateNew, …)` + 显式 `Flush($true)`，写失败传播为 `exit 5`，**不覆盖任何旧结果** |

出口码：**3** 清理受阻 / **4** 源漂移 / **5** 记录写失败 / **6** 结果合同不满足 / **7** 超时或终态未确认（infra） / **8** 运行期异常 / **9** 生成前预检拒绝。

> **并发漂移如实报**：输入 fence 含 `src/EtgMultiplayerMod.cs` 等 17 项。J2 正在改 Mod 预算时钟，
> 若在运行窗口内落地改动，本轮会**如实**报 `FENCE … DRIFT …` 并 `exit 4` —— 这是设计行为，**不忽略、不豁免**；
> 干净的复跑窗口由主审自选。

### 10.1 本轮实测（全部在本轮新 GUID Temp / 自建 scratch 内）

| 运行 | 结果 |
|---|---|
| 主路径 `-Label d7-review-final -VerifySpans` | `checks=175 failures=0`、`SPANS members=83`、`FENCE inputs=17 OK`、`CLEANUP 1,113,880 → 0 childGone=True residual=none`、**exit 0** |
| 负控 A `-ExpectFailure`（绿套件） | `CHILD exit=1` → **exit 6**（"有效红结果写完后 runner 又抛错"不再被当成功） |
| 负控 B `-InjectBadResult string-passed` | `passed 类型不是布尔` → **exit 6** |
| 负控 C `-InjectBadResult missing-test-exit`（P1 复现） | `缺字段 testExit / executableSha256 / protocol / output｜passed 为 null｜compileExit != 0｜testExit 缺失或为 null｜…` → **exit 6** |
| 负控 F `-InjectBadResult scalar-failures` | `failures 类型不是数组（实际 String）` → **exit 6** |
| 负控 D `-InjectFenceDrift` | `DRIFT` → **exit 4** |
| 负控 E `-TempBaseOverride <junction>` | `PREFLIGHT-REFUSE badChain=<junction> levels=7 rootExists=False（未创建任何输出）`、`createdUnderJunction=0` → **exit 9**；自建 scratch 以**非递归摘链**后整根删除，`bytes=0` |

四个合同负控（A/B/C/F）**清理都照常执行**（各自 `→ 0`、`residual=none`）并写出轻量结果 —— 证明合同失败不吞收尾。

### 10.2 D7 冻结身份

```
tests/run_floor_readiness_review.ps1        25,457 B  FEAA95A9D890310538AA1EFB7AC71516D7B501D35D6E433BFEBF821314D6E740
```

本轮轻量结果（每轮新 GUID + `CreateNew`，不覆盖历史）：

```
local/issue12/review-d7-review-final-63913837.json   5,236 B  A6BF5590576D02325986A5B36A2B8D3C…
local/issue12/review-d7-neg-expect-f43820d6.json     5,492 B  32711F6FF76E85C5EAC3A3444FE6687D…
local/issue12/review-d7-neg-type-eb310e93.json       5,298 B  5A4A9405040BF001E5485A734756CB7B…
local/issue12/review-d7-neg-p1-3ba8efd7.json         5,294 B  84D8C9152C9A16B820FEBF1643729E94…
local/issue12/review-d7-neg-scalar-1849d628.json     5,346 B  4421C4F74DA0B8AA9D83D21C3C642638…
local/issue12/review-d7-neg-fence-4ff80677.json      5,289 B  A9C0DB45B7B48068E9EDFF87FF80D28E…
```

`test_floor_readiness_product.ps1`、`verify_floor_product_spans.ps1`、C# 夹具、`src/EtgMultiplayerFloors.cs`（`DCD8C4DE…`）
本轮**一行未动**；D5/D6 的历史结论（`175/0`）只作历史保留，**不重标为"主审已通过"**。
未 commit/push、未改公共 `current` 与台账、**#12 与 Goal 保持开放**；旧 local/Temp/build **一律未删未搬未扫**；
真实 Unity/原生/Steam/四端/游戏/部署**仍未验证**。

## 11. D8：子进程关闭保证返工（2026-10-13）

主审已**独立复跑 D7 正常路径**（`175/0`、`SPANS 83`、17 输入前后 SHA 相同、`exit 0`、Temp `1,113,268 → 0`，
回执 `local/issue12/review-main-d7-2033-b7315b8b.json` 5,229 B / `0DAE99F0E5DC8DC4B75AA3E1C9BA2CB6BCF539ECD179E45C208E9F38C467D31C`，
已登记 #12 comment 317）。**该回执按原样保留、不重写**；下面是它没覆盖到的**错误分支**返工。

| # | 残留 | 现行为 |
|---|---|---|
| 1 | `outTask.Wait(10000)` 超时后 `elseif ($terminated) { GetResult() }` ⇒ **无界等待**（父进程退出不保证后代关掉继承管道）；stderr 同样 | 只在 `Wait(DrainMs)` **返回 true**（任务确实完成）时才 `GetResult()`；否则记 `stdout/stderr-drain-timeout` → **infra fail（exit 7）**，**绝不**再无界等、也不吞错。`TimeoutSeconds`/`SpanTimeoutSeconds` 强制 `1..600` 有界；helper 内 `try/catch/finally`，异常一律走 finally 并 Dispose |
| 2 | 只把 runner 记为 `script:child`；span 的 `terminated=false` 只设 infraFail，清理仍只看已退出的 runner ⇒ 可能删掉 span 还在用的根 | **Start 成功即登记**进 `$script:liveChildren`（不是 helper 返回后才记）；每个 child 都有 `pid/args/startedAt/terminated/timedOut/streamsDrained/exitCode/waitMs/note`。**清理门禁覆盖本轮全部 child**（runner + span + 注入子进程）：任一 `gone/terminated/streamsDrained` 不成立、或进程列表**枚举失败** ⇒ `BLOCKED` 保留根并实测残留字节；helper 启动后出任何异常都**不会**退化成"没 child / confirmed=true" |
| 3 | 进程对象未及时释放；按进程名放行风险 | 每个 child 在 finally 里 `Dispose()`，但**身份与真实等待记录保留**；**不按进程名放行、不杀非本轮进程**；无法证明被超时终止树的所有消费者都已退出时，**保留根并记 BLOCKED**，不用强删凑"清理通过" |

### 11.1 本轮实测（全部本轮新 GUID Temp）

| 运行 | 结果 |
|---|---|
| 主路径 `-Label d8-review -VerifySpans` | `checks=175 failures=0`、`SPANS members=83`、`CHILD … drained=True`、`SPANS … drained=True`、`FENCE inputs=17 OK`、`CLEANUP 1,113,825 → 0 allConfirmed=True residual=none`、**exit 0** |
| 负控 G `-InjectSpanMode hang -SpanTimeoutSeconds 3` | span 子进程 3s 超时被 `Kill($true)` 且终态确认（`terminated=True drained=True`）→ **exit 7（infra）** |
| 负控 H `-InjectSpanMode nonzero` | `SPANS exit=1` → **exit 6**；`children=2 allConfirmed=True`，清理照常 `→ 0`（证明门禁覆盖全部 child） |
| 回归：P1 合同负控 | **exit 6**（缺 `testExit/executableSha256/protocol/output`、`passed 为 null`、`compileExit != 0`…），`children=1 allConfirmed=True`，清理 `→ 0` |
| 回归：`-InjectFenceDrift` | **exit 4**，清理 `→ 0` |
| 回归：`-ExpectFailure`（绿套件） | **exit 6**（`passed != true`、`testExit != 1`、无失败项、`runner childExit=1`） |
| 负控 I `-InjectChildMode linger`（父退出、后代继承管道） | **本环境不可复现**：两种真实机制（`cmd /d /c start /b …`、`Start-Process -NoNewWindow`）实测 `parentTerminated=True` 且 `drainedWithin1500ms=True` —— 父进程一退，管道就关。因此本项**记为"未复现"**而不是"通过"：该分支的**有界性**由构造保证（只有 `Wait(DrainMs)` 为真才取结果），本轮**没有**用假返回去伪造它 |

### 11.2 D8 冻结身份

```
tests/run_floor_readiness_review.ps1        30,651 B  37B76BC0EA5C7048F72E751752F509BCE3AC7CB585A11851649956B97C944E9E
```

```
local/issue12/review-d8-review-7d3ab0e3.json          5,838 B  A7672CCA6977758F29AFF77737B35D42…
local/issue12/review-d8-neg-spanhang-645f1da1.json    5,856 B  AD171CFC5B663DD164E622F5874E8266…
local/issue12/review-d8-neg-spannonzero-f3551bf2.json 5,891 B  CEA57E6B5CE7EC138335E8A6044BD78A…
local/issue12/review-d8-neg-p1-33b96b65.json          6,037 B  0978D28C350B39F5A924BECF07A12BE4…
local/issue12/review-d8-neg-fence-e6bb8f53.json       5,717 B  9FD0C05D1E706403B0CA53D7028BF59A…
local/issue12/review-d8-neg-expect-7cec56d5.json      5,920 B  A2C0589F9938259C8EB299FCE4450110…
local/issue12/review-d8-neg-linger-34884815.json      6,038 B  E15BAF6598C835FCC58C4C9C2BD7816D…（未复现，按原样保留）
```

> **并发说明**：本轮主路径读到 `protocol=132`（J2 已落地 Mod 预算时钟改动），而 17 项输入 fence 在同一窗口内**仍为 OK**；
> 若改动落在运行窗口内，驱动会**如实报 DRIFT 并 exit 4** —— 这是设计行为。

`test_floor_readiness_product.ps1`、`verify_floor_product_spans.ps1`、C# 夹具、`src/EtgMultiplayerFloors.cs`（`DCD8C4DE…`）
本轮**一行未动**；D5/D6/D7 与主审 `175/0` 回执**原样保留**。未 commit/push、未改公共 `current` 与台账、
**#12 与 Goal 保持开放**；旧 local/Temp/build **未删未搬未扫**；无 Unity/原生游戏/部署/阈值与玩法改动；
未扩大成通用清理框架（仍只有这一个 driver 的一个 helper）。

## 12. D9：主审独立验收回执与待移交草案（2026-10-13）

本节只做**证据归档**：不改代码、不动 runner/fixture/测试、不写 `current`/台账、不删任何目录。

### 12.1 主审独立复跑回执（针对 D8 冻结版 `37B76BC0…`）

| 项 | 主审实测 |
|---|---|
| 正常路径 | `175/0`、`protocol=132`、`SPANS 83`、**17 项输入 SHA 前后相同**、runner 与 span **两个 child 都终态且排空**、**exit 0** |
| 正常路径回执 | `local/issue12/review-main-d8-current-4dd01989.json`（5,850 B / `F5280C630C0E3A97507A6DBD840986E47FFA2F3981B54861006F0F662B04CE5B`） |
| 正常路径清理 | Temp `1,114,233 → 0` |
| 失败分支负控 | `-InjectSpanMode hang -SpanTimeoutSeconds 1`：真实 span 子进程超时 → **infra 拒绝**，脚本退出 **7**；两轮各 Temp `1,052,939 → 0`，源码稳定，**真实 span 被终止且排空后才清** |
| 负控回执 1 | `local/issue12/review-main-d8-span-timeout-a32d5917.json`（5,866 B / `4C7AE2E77F46D23F42D2D07A6691B67D55AB5F81E9E338160598D6E88E424EF3`） |
| 负控回执 2 | `local/issue12/review-main-d8-timeout-exit-cfb26699.json`（5,865 B / `813DCEA7E03C89B14610FF8FD18F1C9F24B16421EAF0635757BEAFFAB66E074A`） |
| 旧 D7 主审回执 | `local/issue12/review-main-d7-2033-b7315b8b.json`（5,229 B / `0DAE99F0…`）**原样保留，不重写** |

### 12.2 正常/失败边界（说准，别外推）

- **正常 = exit 0**，且合同全满足：结果非空可解析、必需字段与真实类型、`compileExit=0`、`testExit=0`、
  `passed=true`、`failures` 空、PASS/FAIL 行数 > 0、`executableSha256` 64hex、runner 与 span 两个 child
  **终态确认且双流排空**、`VerifySpans exit 0` 且 `spans.json` 可解析。
- **span 超时 = infra 拒绝（脚本退出 7）**，**不是产品红、也不是"变异体被杀"**；它的意义只是"本轮没能拿到结论"。
- **外壳退出码与脚本退出码要分开**：第一次调用时外壳没有显式传码，工具只看到 `exit 1`，
  **不能**当成精确的脚本 `7`；主审复跑时立刻捕获 `MAIN_CAPTURED_RUNNER_EXIT=7` 并 `exit 7`，这才算把边界钉住。
- **清理前置条件**：只有 runner 与 span 两个 child 都确认终态、且输出管道在界内排空，才允许删输出根；
  未确认就保留根并记 `BLOCKED`（见 §11 的门禁）。
- **源码稳定**：每轮 17 项输入前后 SHA 逐项相同；`protocol=132` 是**当前工作区**的事实。

### 12.3 身份与"当前事实"边界

冻结身份（本轮未动，仅引用）：

```
tests/run_floor_readiness_review.ps1      37B76BC0EA5C7048F72E751752F509BCE3AC7CB585A11851649956B97C944E9E
src/EtgMultiplayerFloors.cs               DCD8C4DE6DB6982D7BB6B18D6E9A98C09C80BF6634BD1AAFCF83A9C05C01D6D7
tests/FloorReadinessProductRegression.cs  184DFB03465AB269CBB5A5185EF4AFC1B20C9062B6EC047F91FCFC5FFEEFA1F4
tests/test_floor_readiness_product.ps1    B3140EA7F0EC426ADD8AAEC9911DB9553398E52936D01E529AFA6E837759A304
tests/verify_floor_product_spans.ps1      7F8EE227513C1CF5E5E20AF8FC936DB6C9ABED60091EB0CDEAE9311B08EAAC7C
```

> **`protocol=132` 的出处要说清**：它来自 **G 的未提交输入**（J2 的 Mod 预算时钟改动已落在工作区），
> **不是**"origin 上已经全部是这样"。这些数字只证明**普通 CLR / 原生替身**层面的行为，
> **原生、Steam、真实四端、默认 D3D11 性能仍未接受**。

### 12.4 移交前草案（**历史阶段**：当时写权未移交、这三份文件尚未写入；实际落地见 §12.6，本条保留为当时记录）

**（a）floor-readiness 台账窄增量（建议条目）**

```text
- #12 楼层/前厅 readiness：离线产品路径证据（普通 CLR + 原生替身）
  * 主审独立复跑（D8 冻结版 37B76BC0…）：175/0、protocol=132、SPANS 83、17 输入前后 SHA 相同、
    runner/span 两 child 终态且排空、exit 0；回执 review-main-d8-current-4dd01989.json（F5280C63…）。
  * 失败分支：span 超时 → infra exit 7（非产品红）；回执 review-main-d8-span-timeout-a32d5917.json（4C7AE2E7…）、
    review-main-d8-timeout-exit-cfb26699.json（813DCEA7…）；两轮 Temp 1052939 → 0。
  * 未接受：原生 / Steam / 真实四端 / D3D11 性能；linger（父退出后继承管道仍开）本环境未复现，按未复现保留。
  * #12 保持 open，不使用关闭关键词。
```

**（b）`docs/current/PROJECT_STATUS.md` 摘要草案（替换/新增段落）**

```text
2026-10-13 #12 楼层与前厅 readiness（离线层，未接受原生）：
主审独立复跑 D8 冻结版 37B76BC0… 得 175/0、SPANS 83、17 输入前后 SHA 相同、runner 与 span 两 child
终态且排空、exit 0；失败分支（span 超时）被 infra 拒绝为 exit 7，不是产品红。
当前工作区 protocol=132 来自未提交输入，不等于 origin 现状。原生 / Steam / 真实四端 / D3D11 性能仍未验收。
```

**（c）`docs/current/NEXT_GOAL.md` 摘要草案（接续段）**

```text
- #12 离线证据已就绪（175/0、SPANS 83、两 child 终态排空、exit 0；超时分支 infra exit 7）。
  下一步需要的是**真实原生 / 四端 / Steam / 默认 D3D11 性能**验收与主审移交写权后的台账/摘要落地；
  在移交前，driver 与 doc 保持冻结，linger 未复现项继续挂着，不重跑已通过的工作。
```

### 12.5 保留与禁止（**历史阶段**：D9 移交前重申；D9 之后已按 §12.6 落地窄增量，本条记录当时的约束与保留项）

`linger` 未复现按原样保留；`NoNewWindow` 与旧 `cmd` 探针**不构成新的运行许可**；D7/D8 与主审回执**一律不重写**；
本轮**未**改代码/runner/fixture/测试、**未**写 `current` 与台账、**未**删除或搬移任何旧 local/Temp/build、
**未** commit/push、**未**关闭 #12 或 Goal；不为归档目的重跑已通过的工作。

### 12.6 共享写权已移交：三份窄摘要落地（§12.4 的草案已执行）

主审 `msg_fd186bd69eb9` 正式移交共享写权（I 的 12 路径已随 `005653263acfdfdea3e3a048025ad4fbc6a508f7` 同步、
四方 HEAD 一致）。按 §12.4 草案**只做窄增量**；台账侧的关联经 D10 纠正后，
**当前正确落点是 `groups` 内 `id=floor-readiness` 的独立子对象 `lobbySeatReceiptBinding`**（下表即当前事实）：

| 文件 | 落地内容 | 约束遵守 |
|---|---|---|
| `tools/sync_implementation_progress.json` | **当前落点（D10 纠正后）**：在 `groups` 内 `id=floor-readiness` 追加**独立子对象** `lobbySeatReceiptBinding`（`status=independently-accepted-offline` + `cases`/`implementation`/`audit`/`frozenIdentity`/`evidence`/`cleanup`/未覆盖边界），命名**不关联 `remaining` 序号**；**D9 原写的 `closeoutEvidence["floor-readiness:remaining:2"]` 已整条删除、退回未接受** | **不改分母、不动其它组、不重排 JSON**；严格 `System.Text.Json` 无尾逗号；**删除该独立子对象后与父 HEAD 结构逐字节等价**（实测 `WHOLE-STRUCTURE-EQUAL-TO-PARENT-AFTER-REMOVAL=True`，父版本本无该子对象、亦无 D9 的错误 `closeout` 键） |
| `docs/current/PROJECT_STATUS.md` | 新增 #12 离线窄增量段（`175/0`、`protocol=132`、`SPANS 83`、17 输入稳定、两 child 终态排空、`exit 0`；span 超时 = infra `exit 7`；`linger` 未复现；`protocol=132` 来自未提交输入） | 只加 #12 摘要与 #7 已同步状态，**未改分母与其它组** |
| `docs/current/NEXT_GOAL.md` | 同上，以 `#12（D）` / `#7（I）` 两条 bullet 形式落地 | 同上 |

**D9 旧错误已退回未接受（明说，不含糊）**：D9 曾把新离线证据写进 `closeoutEvidence["floor-readiness:remaining:2"]`。
该键**语义上属于** `groups` 里 `id=floor-readiness` 的 `remaining` 第二项
「authorized isolated dual-end preflight and execution of the recorded native probes」——
本轮 `175/0` 是**普通 CLR + 原生替身**、**明确没有跑这些原生探针**（`scope` 里写「未 native」也不改变键的关联语义），
所以 D10 **把该节点整条删除、退回未接受**：不保留、不改名占用、不换算成别的 `closeout` 键。
`closeoutEvidence` 内其余历史节点（如 `remaining:1`）字节与语义均未变。
删除后**严格校验**：`JSON-PARSE-OK`、`ERRONEOUS-CLOSEOUT-KEY-PRESENT=False`、`INDEPENDENT-SUBNODE-REMOVED=True`、
`WHOLE-STRUCTURE-EQUAL-TO-PARENT-AFTER-REMOVAL=True`、`REMAINING-VERBATIM-OK=True`、`REMAINING-COUNT=2`。
**未改**该组原 `status`/`implemented`/`remaining`；**不让任何原生待办变 closed**；不改分母；不重排 JSON。

**引用**：#12 comment 321。**旧记录保留**：I/C/F/D 的既有台账节点与回执、D5–D8 历史结论、
主审 `175/0` 回执（`review-main-d8-current-4dd01989.json` 等）**一律未改未删**；
`src/EtgMultiplayerFloors.cs`（`DCD8C4DE…`）、fixture（`184DFB03…`）、runner（`B3140EA7…`）、
span verifier（`7F8EE227…`）与 driver（`37B76BC0…`）**继续冻结**；本轮**无**新测试、**无**临时脚本、**无**任何删除。
