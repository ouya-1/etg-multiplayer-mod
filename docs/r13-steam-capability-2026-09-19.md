# R13.1 Steam API 能力表（2026-09-19 实测）

本文件是计划 §16.1 要求的第一件 R13 交付物：**在写任何 Steam 代码之前**，先查清这个构建里
到底有哪些 Steam 能力。全部结论来自对当前游戏文件的直接读取，命令可复跑。

复跑命令：

```powershell
# 枚举 Assembly-CSharp-firstpass.dll 里命名空间 Steamworks 的全部类型/成员
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/steam_api_surface.ps1 `
    -Out build/_r13_steam_surface.txt
# 2026-09-19 结果：types=368
```

## 1. 程序集事实（与计划假设的差异）

| 事实 | 证据 |
| --- | --- |
| `using Steamworks;` 由 **`EtG_Data/Managed/Assembly-CSharp-firstpass.dll`** 提供（Steamworks.NET 的源码直接编译进了这个程序集） | 该 DLL 里有 368 个 `Steamworks.*` 类型；`Assembly-CSharp.dll` 的引用里出现 `Steamworks`/`SteamAPI`/`SteamUser`/`SteamApps` 等符号 |
| 磁盘上**没有** `Steamworks.NET.dll` | `EtG_Data/Managed` 与 `EtG_Data/Plugins` 都没有该文件名；全库 `find -iname "Steamworks*.dll"` 为空 |
| `EtG_Data/Plugins/CSteamworks.dll` 是**原生**绑定，不是托管 API | 它是原生 PE（141KB，PDB 路径 `CSteamworks\build\win\Release\x64`），导出 `Steam_BGetCallback`、`Steam_GetAPICallResult` 这类扁平 C 入口，并在运行时从 `steamclient64.dll` 取 `SteamUser018`/`SteamFriends015`/`SteamUtils007`/`SteamMatchMaking009`/`SteamNetworking005` |
| 我们**不需要**放进第三份 Steamworks | 既然类型来自游戏自己的 `Assembly-CSharp-firstpass.dll`（R1 runner 的引用列表里已经有它），Mod 只要引用该程序集即可，不复制任何 Steam DLL |
| AppID = **311690**，`steam_appid.txt` 与之一致 | `SteamManager.Awake()` 里 `SteamAPI.RestartAppIfNecessary((AppId_t)311690u)`；游戏根目录 `steam_appid.txt` 内容 `311690` |
| 游戏当前**完全没有**用 lobby / P2P | 反编译的 `PlatformInterfaceSteam.cs` 里 `Matchmaking\|Networking\|Lobby\|P2P` 命中 **0** 次；`SteamNetworking`/`SteamMatchmaking` 类型存在但没有调用点 |

## 2. Runtime 归属（计划 16.1 的硬约束）

反编译的 `SteamManager.cs`（105 行）是这个构建里唯一的 Steam 生命周期拥有者：

```csharp
Awake()     : SteamAPI.RestartAppIfNecessary((AppId_t)311690u); m_bInitialized = SteamAPI.Init();
Update()    : if (m_bInitialized) SteamAPI.RunCallbacks();
OnDestroy() : if (m_bInitialized) SteamAPI.Shutdown();
public static bool Initialized => Instance.m_bInitialized;
```

对 R13 的含义：

* **不调用 `SteamAPI.Init` / `Shutdown` / `RestartAppIfNecessary`**：runtime 归游戏，本 Mod 只在
  `SteamManager.Initialized` 为真时接进去。
* **回调泵归游戏的 `Update`**：我们的 `Callback<T>` 注册后由 `SteamAPI.RunCallbacks()` 派发。
  这一条**必须实测**（本文件只证明代码路径存在，不证明 Steamworks.NET 的注册在当前运行时真的被派发）。
* `SteamManager.Initialized` 是现成的"Steam 是否可用"判据；为假时 Steam 入口必须显示不可用而
  **不能**把 IP 入口一起禁掉（计划 16.2 第 1 条）。

## 3. 能力表（逐项：存在 / 签名 / 用途）

### 3.1 初始化与身份

| 能力 | API（`Steamworks.` 命名空间） | 状态 |
| --- | --- | --- |
| 是否已初始化 | `SteamManager.Initialized`（游戏自己的类型） | 有 |
| 本机 SteamID | `SteamUser.GetSteamID() : CSteamID` | 有 |
| 是否 Steam 在跑 | `SteamAPI.IsSteamRunning()` / `SteamAPI_IsSteamRunning()` | 有 |
| AppID | `SteamUtils.GetAppID()` | 有 |
| 语言 | `SteamUtils.GetSteamUILanguage()` | 有 |

`CSteamID` 可直接 `ulong` 转换（`SteamUser.GetSteamID().m_SteamID`），这就是计划 16.2 第 6 条
"payload 不能伪报身份"要用的**真实 sender**来源。

### 3.2 Lobby（发现与邀请）

`Steamworks.SteamMatchmaking`（静态类，3766 行起）与底层 `ISteamMatchmaking_*` 都在：

| 能力 | 签名 | 状态 |
| --- | --- | --- |
| 创建 | `SteamAPICall_t CreateLobby(ELobbyType eLobbyType, Int32 cMaxMembers)` | 有 |
| 加入 | `SteamAPICall_t JoinLobby(CSteamID steamIDLobby)` | 有 |
| 离开 | `Void LeaveLobby(CSteamID steamIDLobby)` | 有 |
| 邀请指定好友 | `Boolean InviteUserToLobby(CSteamID steamIDLobby, CSteamID steamIDInvitee)` | 有 |
| 拉起邀请面板 | `SteamFriends.ActivateGameOverlayInviteDialog(CSteamID steamIDLobby)` | 有 |
| 成员数/成员 | `GetNumLobbyMembers` / `GetLobbyMemberByIndex` | 有 |
| 元数据读 | `String GetLobbyData(CSteamID, String pchKey)`、`Int32 GetLobbyDataCount(CSteamID)` | 有 |
| 元数据写 | `Boolean SetLobbyData(CSteamID, String, String)` | 有 |
| 可加入标志 | `Boolean SetLobbyJoinable(CSteamID, Boolean)` | 有 |
| 房主 | `CSteamID GetLobbyOwner(CSteamID)` | 有 |

回调用结构体（Steamworks.NET 的 `Callback<T>` 载荷）全部存在：
`LobbyCreated_t`、`LobbyEnter_t`、`LobbyChatUpdate_t`、`GameLobbyJoinRequested_t`。
`Callback<T>` / `CallResult<T>` / `SteamAPICall_t` 也已确认存在（含 `CallbackDispatcher`），
所以计划 16.2 的状态机所需的两类异步结果（回调 + API call 结果）都有对应机制。

容量：`cMaxMembers` 由调用方给常量 4；lobby 键长上限有 `Constants.k_nMaxLobbyKeyLength`，
键值上限未导出为常量，按计划 16.3 "超出返回明确错误，不截断"处理。

### 3.3 P2P 传输（计划 16.3 的载体）

**关键否定结论：`SteamNetworkingSockets` / `ISteamNetworkingSockets` 在本构建里 0 命中**
（计划 §16 的警告成立）。可用的是旧 `ISteamNetworking`：

| 能力 | 签名 | 状态 |
| --- | --- | --- |
| 发送 | `Boolean SteamNetworking.SendP2PPacket(CSteamID steamIDRemote, Byte[] pubData, UInt32 cubData, EP2PSend eP2PSendType, Int32 nChannel)` | 有 |
| 可读量 | `Boolean IsP2PPacketAvailable(UInt32& pcubMsgSize, Int32 nChannel)` | 有 |
| 读取 | `Boolean ReadP2PPacket(Byte[] pubDest, UInt32 cubDest, UInt32& pcubMsgSize, CSteamID& psteamIDRemote, Int32 nChannel)` | 有 |
| 接受会话 | `Boolean AcceptP2PSessionWithUser(CSteamID steamIDRemote)` | 有 |
| 关闭会话 | `Boolean CloseP2PSessionWithUser(CSteamID steamIDRemote)` | 有 |
| 会话状态 | `Boolean GetP2PSessionState(CSteamID steamIDRemote, P2PSessionState_t& pConnectionState)` | 有 |
| 允许中继 | `Boolean AllowP2PPacketRelay(Boolean bAllow)` | 有 |

`EP2PSend` 四个值齐全：`k_EP2PSendUnreliable = 0`、`k_EP2PSendUnreliableNoDelay = 1`、
`k_EP2PSendReliable = 2`、`k_EP2PSendReliableWithBuffering = 3`。

`P2PSessionState_t` 的字段正是计划 16.3 需要的证据面：

```
Byte m_bConnectionActive, m_bConnecting, m_eP2PSessionError, m_bUsingRelay
Int32 m_nBytesQueuedForSend, m_nPacketsQueuedForSend
UInt32 m_nRemoteIP, UInt16 m_nRemotePort
```

* `m_bUsingRelay` 是"**真的中继了**"的可观测判据（对应计划 16.3 "允许 relay 不是已中继成功"）；
  它必须在**跨 NAT 实机**上读，本机四开读到的值不构成 relay 证据。
* `m_nBytesQueuedForSend` / `m_nPacketsQueuedForSend` 是发送侧背压读数，可接 R6 的 credit 体系。
* `P2PSessionRequest_t` / `P2PSessionConnectFail_t` 回调结构体存在 → 计划 16.3 的准入
  （只接受本 lobby 预期 peer）与断线进 Suspended 都有回调来源。

**没有** `k_cbMaxSteamNetworkingSocketsMessageSizeSend` 这类尺寸常量（随 Sockets 一起缺席）。
所以"每包上限"在本构建里**没有编译期答案**，必须按计划 16.3 起步用共同 1200B，并在实机上
用超限 send 的返回值+`m_eP2PSessionError` 实测边界，超限返回明确错误而不是截断。

### 3.4 好友信息（展示用，非权威）

| 能力 | 签名 | 状态 |
| --- | --- | --- |
| 昵称 | `String SteamFriends.GetFriendPersonaName(CSteamID)` | 有 |
| 头像 | `Int32 SteamFriends.GetSmallFriendAvatar(CSteamID)` | 有 |
| 好友判定 | `Boolean HasFriend(CSteamID, EFriendFlags)` | 有 |
| 在玩什么 | `Boolean GetFriendGamePlayed(CSteamID, FriendGameInfo_t&)` | 有 |

计划 16.3 最后一条（display name 限长、去控制字符、不当 UI 指令）因此有了真实输入源：
昵称要按不可信输入处理。

## 4. 本文件**不**声称的事

* 不声称回调会被派发、不声称 lobby/P2P 真的能连通：**没有 Steam 账号、没有第二台机器**，
  这些只能在 16.4 的"四真实账号"环境里关闭。本文件关闭的是"接口存在性"这一层。
* 不声称中继行为：`m_bUsingRelay` 只是读法确定，值要在跨 NAT 实机上取。
* 不涉及 Steam 覆盖层/成就等与本计划无关的能力面。

## 5. 对 R13 实施的直接结论

1. `src/EtgMultiplayerSteamBridge.cs` 直接引用 `Assembly-CSharp-firstpass.dll`（现有编译引用里
   已有），用 `Steamworks.SteamMatchmaking` / `SteamNetworking` / `SteamFriends`，**不**再引入任何
   Steam DLL，**不**调用 `SteamAPI.Init/Shutdown`。
2. `EtgMultiplayerSteamTransport.cs` 实现 R12 已经立好的 `ITransport`，映射关系为：
   `PeerHandle ↔ CSteamID`、`ChannelId(4) ↔ nChannel`、`SendResult ↔ EP2PSend 返回值`、
   `DisconnectReason ↔ P2PSessionConnectFail_t/m_eP2PSessionError`。
3. 首版按计划用 **unreliable datagram 复用应用可靠层**（`k_EP2PSendUnreliableNoDelay`），
   这样和 UDP 路径的可靠/恢复 oracle 是同一套；若实测必须 reliable，要单独验证 HOL 阻塞。
4. 因为 `SteamNetworkingSockets` 不存在，"Steam 自己的连接状态/质量 API"这条路也一并没有，
   计划 16.3 里"用 SDK 实际 session 状态证明"只能落在 `GetP2PSessionState` 上。
5. fake bridge（16.4 第一段）因此必须**先于**真机代码成型：它按上面这张表提供可注入的
   回调顺序/迟到/取消，与"Steam unavailable"（`SteamManager.Initialized == false`）分支。

## 6. 接线之后的复跑读数（2026-09-19，单账号）

能力表这一层已经在 §11.109 的接线里用上了：`src/EtgMultiplayerSteamBridge.cs`（真实回调/调用）、
`src/EtgMultiplayerSteamTransport.cs`（`ITransport` over legacy P2P）、菜单与主机会话入口。
本机这一段能测的都测了，读数可复跑：

```powershell
powershell -File tools/run_steam_probe.ps1        # 启动游戏 → 等 steam-probe.tsv → 收进 run 目录
```

最新一次（`build/next-round/steam-probe-20260919-031032-159/steam-probe.tsv`）：

| 能力 | 读数 | 说明 |
| --- | --- | --- |
| 运行时可用 | `available=1 own-id=76561198983401411` | 走游戏自己的 `SteamManager`（不 Init/Shutdown） |
| **回调真的被派发** | `callback-total=2`（lobby-created + lobby-enter） | 能力表 §2 那条"必须实测"的结论：由游戏 `RunCallbacks` 派发 ✓ |
| lobby 创建 | `lobby-created=109775241905062312`（FriendsOnly，容量 4） | 真实 Steam lobby id |
| metadata 写入/读回 | `metadata-bytes=54 metadata-parse=ok metadata-joinable=1` | 写成功**且**读回能过白名单解析 |
| 成员/owner | `lobby-members=1 lobby-owner-matches-host=1 lobby-member0=…` | 只用于发现/管理，不改玩法权威 |
| P2P 会话 | `p2p-self-accept=ok p2p-self-send=Sent` | `AcceptP2PSessionWithUser` + `SendP2PPacket` |
| 1200B 上限 | `p2p-oversize-send=Failed:oversize-datagram:1201` | 明确报错，**不截断**（计划 16.3 第 2 条） |
| session 状态读数 | `p2p-session-state … active=1 relay=0 queuedBytes=0 error=0 remote=…` | `GetP2PSessionState` 是唯一可得的"实际连接状态"来源 |
| 失败加入 | `join-missing-detail=response=2`（`DoesntExist`）→ `join-missing-phase=Idle` | 失败路径不留半成品（`rel=1`） |
| 自环收包 | `p2p-self-recv=none` | **否定读数**：单账号自环收不到回包；P2P 读路径要靠两账号环境验证 |

**仍然不声称**（与 §4 一致，只是范围更精确了）：

* 跨账号/跨 NAT 连通性、`m_bUsingRelay=1` 的真实中继、断线重连：本机单账号测不出来。
* 玩法数据流仍走既有 UDP 会话层；`SteamP2PTransport` 已实现并可调用，但把 session 层的对端身份
  从 `IPEndPoint` 迁到 `PeerHandle` 是 R13 的剩余工作（不做"合成 IP"这种假迁移）。
