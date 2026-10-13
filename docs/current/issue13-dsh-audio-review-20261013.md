# #13 H 增量：AuthoredAudio 测试协议漂移修复 + 播放恢复合同 + 真实线路背压验收（2026-10-13）

本轮只做 #13 里 H 的音频线（`owned-presentation`），不碰同伴（G）、反射、房间、
Goop、NPC、工具与矩阵。本文件含**两件互相独立**的增量，请分别审查、分别提交：

- **增量甲（测试协议漂移修复，§1–§9）**：产品源码零改动；把钉死 127/126 的测试与
  runner 改为跟随 `WireProtocol.Revision`（当前 131）并补正控。**它不是产品缺陷修复**，
  红绿计数（338/1、69/19）只说明“测试量具自己过期了”。
- **增量乙（产品真实缺口修复，§10–§15）**：沿 capture→journal→delivery→playback/lease/recovery
  找到真实行为反例——“客户端队头帧持续失败时整条音频流永久停摆，连回收槽位的 `End`
  都进不来”，只改 `src/EtgMultiplayerAuthoredAudioPlayback.cs` 一处产品文件，并新增
  与其绑定的一组正负控（§11 红、§12 修复、§13 绿与变异）。

两件的文件边界不重叠：甲 = `tests/AuthoredAudioLifecycleTests.cs`、
`tests/AuthoredAudioWorldRouteTests.cs`、`tests/test_authored_audio_world_route.ps1`；
乙 = `src/EtgMultiplayerAuthoredAudioPlayback.cs`、`tests/AuthoredAudioRecoveryTests.cs`、
`tests/AuthoredAudioCaptureTests.cs`、`tests/test_authored_audio_capture.ps1`，以及本文件。

## 1. 基线与本次独占输出身份

| 项目 | 值 |
| --- | --- |
| 工作目录 | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod` |
| HEAD / origin/main | `23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`（已 fetch，未 pull/reset） |
| 本地他人未提交工作 | 一律保留未动（见 §7） |
| 产品协议 | `src/EtgMultiplayerProtocol.cs:497` `public const byte Revision = 131;` |
| 产品音频模块 | `src/EtgMultiplayerAuthoredAudio{Capture,Journal,EmitterLease,Delivery,Transport,Playback}.cs` 六个文件全轮未改 |
| 本轮独占输出（local） | `local/issue13-audio-20261013/route-1`、`local/issue13-audio-20261013/route-2` |
| 本轮独占输出（TEMP 夹具） | `%TEMP%\i13-*`、`%TEMP%\issue13-audio-baseline-*`，每轮全新 GUID，跑完即清 |

产品音频源码身份（本轮起止都一致，可复核）：

```
EtgMultiplayerAuthoredAudioCapture.cs     7E8B2680F69DB8BF93E7ECA51357AD4A86D88A1F7B8C13C47453F75DF68FBDD2
EtgMultiplayerAuthoredAudioDelivery.cs    680215BBB43C5D3702DE18997DC052E09C3337016EA080BCF12A8E095083BAB0
EtgMultiplayerAuthoredAudioEmitterLease.cs FF09E12DE530BC222262F596BB40CB60710C7B0EA334225A1028B972A267E8BD
EtgMultiplayerAuthoredAudioJournal.cs     FFA09DD729CFBAE14A552589DCBA234B17C0E41A95799B0F3C1B6EDF3F0CF358
EtgMultiplayerAuthoredAudioPlayback.cs    964BEC51B719AE66C167DE4DD63E04D2AEE23B646679693CAEF6BC838B1EF80B
EtgMultiplayerAuthoredAudioTransport.cs   7C962FD1580C81404F3591E367AEF2D4074E1E00DDECEDA823F389631743BC5F
```

## 2. 真实缺口（先红后修的对象）

音频链的“**命名空间换代**”闸门由 `WireProtocol.Revision` 单一来源决定：

- 发送侧 `AuthoredAudioDeliveryWire.Encode` 写 `packet[7] = revision;`
- 接收侧 `AuthoredAudioDeliveryWire.TryRead` 要求 `packet[7] == revision`，否则整帧拒收；
- 外层分派 `EtgMultiplayerMod.cs:5510-5512` 用 `AuthoredAudioDeliveryWire.Validate(data, ProtocolRevision)`，
  `ProtocolRevision = WireProtocol.Revision`（`src/EtgMultiplayerIdentity.cs:24`）。

但**验证这条例外的两个控制被钉死在已退役的代次 127/126**，而产品早已是 131：

| 位置 | 修复前 | 后果 |
| --- | --- | --- |
| `tests/AuthoredAudioLifecycleTests.cs:215-216` | `Require(first[7] == 127);` / `pose[7] = 126;` | 断言在产品代次上直接失败，且**从未真正走到“上一代被拒”那一步** |
| `tests/AuthoredAudioWorldRouteTests.cs:11,74,96` | `private const byte Revision = 127;` / `route-real-product-revision-127` / `old[7] = 126;` | 对**真实产品 DLL** 的整套外层路由控制全部腐烂：编码用 127，产品用 131 校验 |

这不是“多了一个陈旧常量”的洁癖问题：第二个文件是音频线**唯一**直接加载完整产品 DLL、
走真实 `IsCompletePacket`/`IsWorldPayload`/`ScopeOf` 外层完整性入口的控制。它一烂，
音频帧的外层路由、包号白名单、楼层次、保留位、截断、尾随字节、非有限坐标、
零序号这些负控对当前产品**全部失效**，而且失败原因与真实回归无法区分。

## 3. 红控（修复前，真实失败）

### 3.1 链内夹具红控（当前源码全链编译）

```
tests\test_authored_audio_capture.ps1 -Journal -Transport -Playback -OutputRoot <TEMP GUID>
```

结果：`SUMMARY checks=338 failures=1`
唯一失败：`FAIL lifecycle-revision-from-product-rejects-previous Exception: assertion failed`
（同轮原生 IL 站点控制 `SUMMARY sites=4 failures=0`，四个 `AkSoundEngine.PostEvent` 站点签名与调用偏移不变。）

### 3.2 产品 DLL 红控（HEAD 私有编译）

从 HEAD 归档出 300 个源码 + 63 张 PNG，用与 `build_and_run.ps1 -BuildOnly` 相同的
引用集与开关私有编译（**没有写共享 `build/`，没有部署**）：

- 源码 300、PNG 63、编译退出 0
- 候选 DLL `EtgMultiplayerMod.dll` = `CE3D3E0C52AEAFF8633DE1BD54B1A170A80389AFF8C587F87E402684B6BB5F88`，3,822,592 字节

把**修复前**的 `tests/AuthoredAudioWorldRouteTests.cs`（取自 `git show HEAD:...`）编译后
对同一 DLL 运行：

```
SUMMARY checks=69 failures=19
FAIL route-real-product-revision-127 assertion
FAIL route-{open,event,open-ack,event-ack,position,end}-{inner-complete,envelope-complete,outer-entry-complete}
FAIL route-{position,end}-{zero-sequence-refused,nonfinite-position-refused,trailing-byte-refused}  （其中部分计 19 项）
```

即：修复前该控制对当前产品有 19 项失败，全是“产品代次已换代”造成的假红，
真回归会被同一片红色淹没。

## 4. 最小修复（红线内，只动测试与 runner）

1. `tests/AuthoredAudioLifecycleTests.cs` — 代次取产品抽取出的单一来源，并补齐同形状正控，
   让负控非空转：

```csharp
byte revision = EtgMultiplayer.AudioFixtureProtocol.Revision;
Require(revision > 0 && first[7] == revision);
var pose = LifecycleFrame(first, 3, 2); pose[7] = (byte)(revision - 1); Feed(c, pose);
Require(c.fixtureSent.Count == 0 && Inbox(c) == 0);
var current = LifecycleFrame(first, 3, 2); current[7] = revision; Feed(c, current);
Require(c.fixtureSent.Count == 1 && Inbox(c) == 1);
```

`AudioFixtureProtocol.Revision` 由 runner 用 Roslyn 从产品
`src/EtgMultiplayerProtocol.cs` 的 `WireProtocol.Revision` 字段原文抽取
（`tests/test_authored_audio_capture.ps1:38-55`，同时落 `identity.json` 记录源偏移与哈希），
所以控制从此**不可能再与产品代次脱钩**。

2. `tests/AuthoredAudioWorldRouteTests.cs` — 代次改为加载产品后读取，恢复整条外层路由控制：

```csharp
private static byte Revision;                       // 不再捕获字面量
Revision = (byte)product.GetType("EtgMultiplayer.WireProtocol").GetField("Revision").GetRawConstantValue();
Check("route-real-product-revision-bound", delegate {
    byte[] packet = EventPacket(1, 1);
    return Revision > 0 && packet[7] == Revision && Complete(packet) && Complete(Wrap(packet));
});
... old[7] = (byte)(Revision - 1);
```

新的 `route-real-product-revision-bound` 不是把常量换成变量：它要求
**DLL 自己声明的代次、音频编码器写入的代次、内层校验器和外层完整性入口三者在同一 DLL 上一致**，
这正是本次 127→131 腐烂的那一类缺陷（编码器/校验器分家的拆分）能被抓住的地方。

3. `tests/test_authored_audio_world_route.ps1` — 两处 provenance 修正：
   证据根从只允许 `local/sync-implementation-20261009-084000` 扩到
   `local/issue13-audio-20261013`；**不再把 3.8 MB 候选 DLL 复制进 local**，
   改为按路径引用并在 `result.json` 记录 `artifact{path,sha256}`
   （schema-3 清理只接受 `.cs/.exe/.log`，DLL 一旦落进 local 就无法按章回收）。

## 5. 绿控与定向变异

| 控制 | 结果 |
| --- | --- |
| 链内夹具（修复后） | `SUMMARY checks=338 failures=0 nativeUnityExecution=false`；原生站点 4/0 |
| 产品 DLL 路由（修复后，route-2） | `SUMMARY checks=69 failures=0 nativeUnityExecution=false`，`testExit=0`，artifact 哈希与上表一致 |
| 变异 `stale-stamp`：`packet[7] = (byte)(revision - 1);` | 编译成功，**117 项失败**被杀，含 `lifecycle-revision-from-product-rejects-previous` |
| 变异 `accept-previous`：`packet[7] != revision` → `(packet[7] != revision && packet[7] != revision - 1)` | 编译成功，**恰好 2 项失败**被杀：`delivery-protocol-and-reserved-framing-refused`、`lifecycle-revision-from-product-rejects-previous` |

第二个变异是关键反证：它模拟“**误纳上一代音频**”（用户明令禁止的“为了刷绿少拒/多纳”），
只有这两项控制能杀它——证明本轮的负控确实在守代次闸门，而不是摆设。

本轮要求齐全的四类正负控，全部落在现网链路上（本轮前后都是绿的，未被我改动）：

| setup | 正控 | 负控 |
| --- | --- | --- |
| 合法新事件 | `delivery-live-hook-drains-to-peer-outbox-not-native-playback`、`playback-live-client-tick-consumes-without-replaying-ai`、`lifecycle-move-without-event-updates-native-position-only` | `delivery-wire-refuses-*`（零 stream/序号/租约、site 越界、保留位、空 guid、超长名、未配对代理对、NaN/Inf） |
| 重复旧事件 | `delivery-event-loss-and-ack-loss-retain-identical-record`、`playback-retired-exact-duplicate-acks-without-replay`、`lifecycle-lost-terminal-retries-identical-and-duplicate-does-not-stop-twice` | `delivery-conflicting-duplicate-does-not-ack`、`playback-retired-conflict-is-not-acknowledged`、`lifecycle-retired-terminal-conflict-not-acked` |
| 命名空间换代 | `lifecycle-pool-reuse-ends-old-before-new-event`、`delivery-peer-replacement-requires-new-open` | `lifecycle-floor-change-fences-old-terminal`、`delivery-scope-fences-pending-{wire,epoch,capture,role}`、`playback-owned-emitter-cleanup-{wire,epoch,floor,role,host,clear,stream}`、**本轮修复的 `lifecycle-revision-from-product-rejects-previous`** |
| 消失回收 | `lifecycle-terminal-remains-available-during-native-post`、`playback-failed-cleanup-retains-owned-object-for-retry` | `lifecycle-terminal-{owner-gone,owner-replaced,guid,companion,emitter-disabled,emitter-reparented,emitter-destroyed}`、`playback-cleanup-stop-exception-does-not-destroy-or-unregister-early` |

## 6. 未覆盖与边界（不得当成已验收）

- **不是原生/听感验收**。本轮全部是离线普通 CLR、真实 DLL 元数据 IL 与私有编译；
  没有执行 Unity/Wwise 原生 body、没有启动 EtG、没有部署、没有动共享 `build/` 与
  `BepInEx/plugins`。远端实际“响没响、停没停”无证据，`nativeUnityExecution=false`。
- 受控播放 adapter 仍由夹具承接（`AkSoundEngine.RegisterGameObj/SetObjectPosition/PostEvent/StopAll/UnregisterGameObj`）。
  夹具签名与真实 DLL 契约对齐（本轮复核：`AkSoundEngine.SetObjectPosition(GameObject,float×9)`
  直通 `CSharp_SetObjectPosition` 无额外转换；`AkGameObj.GetPosition` 做 `WithXYZ` 投影，
  与产品客户端 `(x, y, y)` + forward `(0,0,1)` + up `(0,1,0)` 的写法一致），
  但这只证明调用形状正确，**不证明发声**。
- 真机 4 端播放/停音/租约回收、断连与换层网络时序、`06` 前述的原生验收仍未做。
- 旧独立客户端 16/10 反例与退休提案 231/4 本轮**未重跑**，不改写其历史状态。
- `tests/test_authored_audio_*_review.py` 五个 Python 审核脚本仍绑旧世界：
  它们断言“before 源 = Revision 126、项目源 = Revision 127”并固定
  `COUNT=332`（C# 现为 338 项）。这些脚本**不在本轮独占范围**，本轮未改；
  它们当前对 HEAD 为假红，属于待处理的验证腐烂，不能当作音频线已通过。
- 用户此前明令禁止的“统一框架”“为刷绿静音/永久拒掉合法音频”本轮都没有做：
  产品源码零改动，合法事件正控与代次正控都仍然通过。

## 7. 别人在做的事（只读，未触碰）

`git status` 显示 HEAD 之上还有他人未提交工作，本轮一概未动：
`src/EtgMultiplayerMod.cs`、`EtgMultiplayerProjectileReflection*.cs`、
`EtgMultiplayerRoom*.cs`、`tests/ProjectileReflection*`、`tests/RoomVisibility*`、
`tools/audit_player_visible_sync.ps1`、若干未跟踪的 `docs/current/issue*md` 等。
本轮**没有 commit、没有 push、没有写共享 current 摘要**。

注意：当前工作区**整体编译不过**——`src/EtgMultiplayerGoop.cs` 引用了
`goopSourceCauseZeroCaptured` 与 8 参数 `GoopRecord`，在共享工作区里尚未补全
（Goop 属 E/#9 范围，本轮不碰）。因此 §3.2 的产品 DLL 取自 **HEAD 归档**而不是脏工作区；
音频线六个文件在 HEAD 与工作区逐字节一致（§1 哈希），所以该 DLL 对本轮结论是有效的代表，
但**不能**用它声称当前脏工作区可构建。

## 8. 每轮清理记录

| 轮次 | 输出 | 前 → 后 | 处置 |
| --- | --- | --- | --- |
| 基线红控 | `%TEMP%\issue13-audio-baseline-<GUID>` 1,976,200 B | 有 → 0 | 同 pwsh 复核绝对路径/祖先无 reparse/无活跃进程后整体删除 |
| 修复绿控 | `%TEMP%\i13-fix1-*`、`i13-fix2-*` 各 ≈1.8 MB | 有 → 0 | 同上 |
| 姿态原生契约 | `%TEMP%\i13-pose-*` 380,496 B | 有 → 0 | 同上（保留结论，不留 EXE/日志） |
| 变异两轮 | `%TEMP%\i13-mut-*`、`i13-mut2-*` 共 34,918,398 B | 有 → 0 | 同上 |
| HEAD 私有编译 | `%TEMP%\i13-head-build-*` 107,711,381 B（含 300 源码树、DLL、rsp、编译日志） | 有 → 0 | 同上 |
| 工作区编译失败夹具 | `%TEMP%\i13-private-build-*` 46,739 B | 有 → 0 | 同上（保留 3 条 error 原文于本文 §7） |
| local 证据 | `local/issue13-audio-20261013/route-1` 3,861,446 B / 7 文件、`route-2` 38,807 B / 6 文件 | 0 → 3,900,253 B | 仅保留：`result.json`、`build-result.json`、两份 runner/测试原文、编译与运行日志、以及下面 BLOCKED 的那份候选 DLL |

local 全程 1,063,913,137 B（42,811 文件），本轮新增 3,900,253 B，占 0.37%；
TEMP 夹具实测回收 **148,812,039 B**（8 个夹具目录，逐项复核绝对路径在
`C:\Users\17559\AppData\Local\Temp\` 之内、非 reparse、`csc/cvtres/dotnet` 活跃进程为 0 后删除，
`BLOCKED_COUNT=0`；清理后 `i13-*`/`issue13-audio-*` 残留目录为 0）。
G: 可用 1,036,638,109,696 B。本轮未新增整套源码/DLL 堆积。

本轮轻量结果身份：`local/issue13-audio-20261013/result.json`
= `EC36CD428757C0FDE15F150B9FF3BEFB66D4E365A3F28B20F75EAB5174DBCF45`（3,875 字节），
内含基线、被改文件与产品音频模块哈希、红绿计数、变异结果、BLOCKED 项与
“未覆盖边界”原文，供主协调者离线复核。

### BLOCKED（如实记录，未绕过）

`local/issue13-audio-20261013/route-1/EtgMultiplayerMod.dll`
= `CE3D3E0C52AEAFF8633DE1BD54B1A170A80389AFF8C587F87E402684B6BB5F88`，3,822,592 字节。

- 来源：本轮绿控第一次运行（runner 尚未修 provenance）时被
  `test_authored_audio_world_route.ps1` 按旧逻辑复制进 local。
- 用途：它**就是** §3.2/§5 中 69 项 DLL 级路由控制实际加载的那份候选，且与
  `route-2/result.json` 里记录的 `artifact.sha256` 完全一致；TEMP 原件已按轮次清理，
  它是该候选在磁盘上的留存副本。`route-2/result.json` 的 `artifact.path` 原指 TEMP
  夹具，按本文映射到本文件即可复核。
- 为何不删：`tools/prune_local.ps1` 的 schema 3 执行只准入 `.cs/.exe/.log` 单文件，
  DLL 不在准入扩展名内，任何按章路径都无法回收它；按规则不现场拼接删除、
  不换方式绕过、不补录旧目录回执。因此记为 BLOCKED，残留 3,822,592 字节，
  待主协调者或其授权路径决定处置。
- provenance 已修：`test_authored_audio_world_route.ps1` 现在按路径引用候选并只记录
  `artifact{path,sha256}`，后续轮次不会再往 local 落 DLL（route-2 已验证：6 个文件 38,807 B）。

## 9. 交付与边界

- 改动文件（均为红线内，未提交）：
  - `tests/AuthoredAudioLifecycleTests.cs` `97721ECD319CFF00F2B6DD64FF2C3E8E27E5E31922F752B304D9394D6DE24BD4`
  - `tests/AuthoredAudioWorldRouteTests.cs` `FD944C5598D50D2D865A4889801AFE52F45F7D02DE80F3AE4DD1485CAEE2C4C2`
  - `tests/test_authored_audio_world_route.ps1` `FA9697084762C82E9F5FF05DDE8E71FF555ED8172C128BE01F0326FFF98E6D55`
- 产品源码改动：**无**。因此该增量不需要新的候选 DLL 身份，也没有复用任何旧部署授权。
- 未做：commit、push、共享 current 摘要、关闭 #13、Unity/Wwise 原生执行、启动游戏、部署。

## 10. 增量乙：播放恢复合同（缺口机制 + 被否定的中间版本）

### 10.1 链路事实（读产品源码得出）

1. 可靠层：投递端 `src/EtgMultiplayerAuthoredAudioDelivery.cs` 的 Sender `Capacity = 64`
   （`:117`），`CanEnqueue` 要求 `nextSequence - first < 64`（`:132-138`）；客户端 Inbox
   `Capacity = 1024`（`:202`），**满时 `Receive` 不回 ack 直接拒绝**（`:234`），`Retire`
   只摘队头（`:253`）；收到即 ack、重复再 ack ⇒ 已确认帧永不重传 ⇒ 唯一重试来源是本地 tick。
2. HEAD 播放端 `TickAuthoredAudioPlayback()` 只处理队头，5 处失败分支是 `break`/`throw`
   而不 `Retire` 队头（表满 / 注册返回失败 / 注册异常 / 定位返回失败 / tick 外层 catch）
   ⇒ 队头所属发射者持续失败时整条流停摆，连用来归还槽位的 `End` 都进不来。
3. `authoredAudioDeliveryNeedsBaseline` 在 `src/` 里只写不读（只有测试读），没有生产恢复通道。
4. 三类真实触发：客户端发射者表被 128 个存活发射者占满时又来新事件（活锁：队头建不出来，
   它后面的 `End` 也处理不了，槽位永不释放）；某发射者原生注册持续被拒；某发射者定位持续被拒。

### 10.2 被否定的两个中间版本（审查记录，不伪装成功）

| 版本 | 内容 | 主审给出的反例 | 结局 |
| --- | --- | --- | --- |
| v1 | 队头原地重试上限 16 次，耗尽即 `Retire` 丢帧（`8CDA2221…D790B460`，+56/-3） | 合法瞬态超过 16 拍就**永久丢已 ACK 的合法 Event**；表满/注册失败/定位失败三条分支耗尽时既没有保留可恢复结果、也没有置 NeedsBaseline | 否 |
| v1b | 按 lease 有界待办，但 held lease 收到 `End` 时直接放掉同 lease 未播帧；hold 满 `Retire + NeedsBaseline` 自称闭环（`12DA2359…C503A27303`，20,153 字节，387 行） | `RegisterGameObj` 成功而 `SetObjectPosition` 持续失败超过 16 次 ⇒ Event 已 held ⇒ 该 lease 的 `End` 到达时被放掉，之后恢复仍永久丢；hold 满不是真背压 | 否 |
| v2 | 本节 10.3 的最终合同 | — | 本轮交付 |

- v1 的红控是 HEAD 字节精确源码（`964BEC51B719AE66C167DE4DD63E04D2AEE23B646679693CAEF6BC838B1EF80B`，
  8,602 字节 = `git cat-file -s`），结果 `checks=345 failures=4`（四条缺口控制），绿控 345/0，
  变异 M1/M2/M3 分别 4/10/2 失败被杀；该批证据仍如实保留在上述身份里，不重写为最终成功。
- v1b 的红控是本轮逐字节快照（§11），v2 的绿控与变异见 §13。

### 10.3 最终合同（v2，已实现）

1. 队头**先原地重试 16 次**（`AuthoredAudioPlaybackRetryLimit = 16`）：保持既有
   “瞬时失败保留队头”契约，既有契约测试一行未改。
2. 超过 16 次 → 进入**按发射者 lease 的有界待办**（`AuthoredAudioPlaybackHoldLimit = 64` 帧），
   **不丢帧**：同 lease 的后续帧（`Event`/`Position`/`End` 一律）按到达顺序排在它后面
   （`src/EtgMultiplayerAuthoredAudioPlayback.cs:306` 起的 held 闸门）⇒ 同 owner 顺序不倒置，
   **未播的 `Event` 不会被自己的 `End` 删掉**。
3. 待办每 tick 重试 8 帧（`AuthoredAudioPlaybackHoldBudget = 8`，`:317`）；重试失败时把帧插回
   自己队列的队首并轮转到顺序表末尾（`ReholdAuthoredAudioPlayback` `:148`）⇒ 一个中毒发射者
   既保住自己的顺序，又不挡住其他发射者（公平推进）。
4. 待办满 = **真背压**：`HoldAuthoredAudioPlayback` 直接 `return false`（`:132`），帧**留在
   inbox**；inbox 满则 `Receive` 不回 ack（`src/EtgMultiplayerAuthoredAudioDelivery.cs:234`），
   host 的 64 未确认窗口随即堵住并停发。**不 `Retire`、不置 `NeedsBaseline`、不丢帧。**
5. 只有“确实无法应用”才放弃一帧：未建发射者的生命周期帧（既有 NeedsBaseline 规则）、
   身份不匹配（既有“保留该帧、不 post”契约，`ApplyAuthoredAudioPlaybackFrame` `:221`）、
   非法帧、播放作用域/stream 消失（`AbandonAuthoredAudioPlayback` `:209`）。
6. `PostEvent` 进入后结果不确定：帧在调用**之前**就被消费（`ConsumeAuthoredAudioPlayback`
   `:117` 摘掉 `authoredAudioPlaybackHeldPacket` 标记），异常路径永不重播；tick 外层 catch
   只把“尚未进入 PostEvent”的 held 帧放回原位。
7. `ClearAuthoredAudioPlayback()`（`:49` 起）清空待办/顺序/计数与重试键 ⇒ stream 重绑定
   不继承旧序号、旧待办与旧重试预算。

## 11. 红控（逐字节保存的被否定版本 + 主审反例）

- 红控源码：v1b 版本 `src/` 全树 `Copy-Item` 逐字节快照
  （`%TEMP%\i13-order-red-30c3173331a74856909287912dc3b32b\src`，收尾已清理），
  `EtgMultiplayerAuthoredAudioPlayback.cs` SHA256
  `12DA2359202B09EFD2B9CBF28E44716931314F1D6B982998ED2384C503A27303`（20,153 字节）。
- 跑批里每路都打印 `SOURCE_BOUND=True`：夹具 `inputs\EtgMultiplayerAuthoredAudioPlayback.cs`
  与 `-SourceDirectory` 指向的源码文件**同哈希**，证明跑的是被审的那份真实产品路径。
- 结果：`SUMMARY checks=350 failures=3`；原生站点 `SUMMARY sites=4 failures=0`。
  失败的恰好是主审两条反例加上我自己的一处回归：
  - `playback-held-end-waits-for-its-own-emitter`：`End` 把同 lease 未播的 held `Event` 放掉。
  - `playback-hold-full-applies-real-backpressure`：hold 满丢帧 + 置位，而不是背压。
  - `playback-conflicting-emitter-owner-does-not-post`：v1b 里我把身份冲突改成“消费丢弃”，
    破了既有 `Inbox == 1` 契约；v2 已改回“保留该帧”。
- 红控不是夹具写错：`playback-table-saturates-with-live-emitters`、两条
  `playback-capacity-refusal-*`、`playback-held-event-plays-once-after-long-transient`、
  `playback-held-order-preserved-per-emitter`、`playback-held-register-exception-budget-counts-once`
  等在**同一份红控源码上同样 PASS**。

## 12. 最小修复（只改一个产品文件）

`src/EtgMultiplayerAuthoredAudioPlayback.cs`：HEAD 171 行 → 387 行（+255/-48），
v1b `12DA2359…` → v2 `56AD8935C610E422325C1783BD745C875B9C32652C45F52A9D8A6B959F79BEBA`。

- 新增状态：`authoredAudioPlaybackHold`（lease → 帧队列）、`authoredAudioPlaybackHoldOrder`
  （轮转顺序）、`authoredAudioPlaybackHeld`（帧计数）、`authoredAudioPlaybackHeldPacket`
  （当前出队尝试的 held 帧）。
- 新增方法：`ConsumeAuthoredAudioPlayback`（`:117`）、`HoldAuthoredAudioPlayback`（`:130`，
  满则 `:132` 直接 false）、`ReholdAuthoredAudioPlayback`（`:148`）、
  `TryTakeAuthoredAudioPlayback`（`:164`）、`RecoverAuthoredAudioPlayback`（`:193`）、
  `AbandonAuthoredAudioPlayback`（`:209`）、`ApplyAuthoredAudioPlaybackFrame`（`:221`，
  把原 tick 循环体抽成“是否已消费”的单帧处理）。
- tick 分两段：inbox 段（budget 32，`:306` 的 held 闸门把同 lease 的后续帧全部入待办）+
  待办段（budget 8，`:317`）；catch 段用 `authoredAudioPlaybackHeldPacket` 守卫区分
  “尚未进入 PostEvent（放回）”与“已进入（不重播）”。
- 语义边界（刻意保留）：128 发射者表上限不变；线路字节不变；不静音、不永久拒绝合法音频、
  不驱逐在响发射者；可恢复路径上不置 `NeedsBaseline`（满待办走背压）。

## 13. 绿控与定向变异（同一夹具、同一 runner、同一批控制）

- 绿控：`SUMMARY checks=350 failures=0`；原生站点 `sites=4 failures=0`；六路跑批全部
  `SOURCE_BOUND=True`。
- 既有契约仍 PASS（没有为刷绿牺牲重试语义）：
  `playback-register-failure-preserves-head-for-retry`、
  `playback-position-failure-preserves-head-for-retry`、
  `playback-emitter-capacity-backpressures-without-evicting-sounds`、
  `playback-register-exception-keeps-head-and-cleans-uncertain-registration`、
  `lifecycle-position-native-failure-retries-without-repost`、
  `playback-conflicting-emitter-owner-does-not-post`、`playback-budget-is-thirty-two-per-tick`、
  `playback-distinct-emitter-leases-never-share-native-object`。
- 定向变异（各只改 `src/EtgMultiplayerAuthoredAudioPlayback.cs` 一处，经 `-SourceDirectory`
  编译后跑同一夹具，`checks=350`）：

| 变异 | 改动 | 被杀控制（失败数） | 变异源码 SHA256 |
| --- | --- | --- | --- |
| M1 End 抢先 | held 闸门放行 `End` | `playback-held-end-waits-for-its-own-emitter`（1） | `965D5DDDDB5250309E3D0101887DCAE2FBBC529071ECDA27408C2D0C6CE6FBDA` |
| M2 待办满丢帧 | `return false` → `Retire` + 置 NeedsBaseline | `playback-hold-full-applies-real-backpressure`（1） | `7B426F6EB8A91B0976C49E8AF9EC5C77D2968A5DBC6357DD04FA656155A38618` |
| M3 重播已进入的 PostEvent | 消费时不摘 held 标记 | `playback-held-post-entered-is-never-replayed`（1） | `81A78FEB0FDC692A72AE6DD6CBA8742B2334DC028060FC481B851AA2751BF449` |
| M4 同 lease 顺序倒置 | 插回队首 → 追加队尾 | `playback-held-order-preserved-per-emitter` + End 顺序（2） | `417F6C28790A0956249CFD2EB69C880CEFD4BC74CD20CE49EAC95ED2620E98BD` |

- 每个变异只被**对应那一条**（M4 两条）控制杀掉，说明这些控制各自守住一个独立语义，
  不是顺带通过。

## 14. 覆盖表（主审要求 → 控制）

| 要求 | 控制与判据 |
| --- | --- |
| 长瞬态恢复后仍能正确处理该合法事件 | `playback-held-event-plays-once-after-long-transient`：>16 拍后 `Held == 1 && calls == 1`（另一 emitter 已播），恢复后 `calls == 2` 且最后一帧定位 x=5；再跑 5 拍仍 `calls == 2`（恰好一次） |
| 健康另一 emitter 不停 | 同上（held 期间健康帧照播）；`playback-capacity-refusal-recovers-when-a-slot-returns`（表满 + 槽位归还后 `calls == 129`） |
| End/Position 同 owner 顺序 | `playback-held-end-waits-for-its-own-emitter`（held 期间 `stopped == 0`，恢复后顺序 `["post","stop","unregister"]`）；`playback-held-order-preserved-per-emitter`（最后两次定位 5→7）；负控 `playback-unheld-end-applies-without-waiting`（未被 held 的 End 不等待） |
| 同 lease 未播 Event 不被自己的 End 删掉 | 上一条；红控 v1b 失败清单（§11） |
| 每个 attempt 只计一次 | `playback-held-register-exception-budget-counts-once`：第 16 拍仍在 inbox、第 17 拍才入待办 |
| 64 满要真背压/恢复结果 | `playback-hold-full-applies-real-backpressure`：65 帧时 `Held == 64 && Inbox == 1 && calls == 0`，恢复后 `calls == 65 && Held == 0`（保留帧全部播出） |
| stream 切换/clear 负控 | `playback-held-cleared-on-stream-rebind`（Clear 后待办清空；旧 held 帧不重播进新 stream；新 stream 正常播）；`playback-retry-budget-resets-on-stream-rebind`（被污染的旧计数不缩短新 stream 的 16 拍预算） |
| PostEvent 已进入绝不重播 | `playback-held-post-entered-is-never-replayed`（`during` 抛异常后 `calls == 1`，继续跑不再增长） |
| 表满不驱逐在响、不丢合法音频 | `playback-table-saturates-with-live-emitters`、`playback-capacity-refusal-backpressures-without-evicting`、`playback-capacity-refusal-recovers-when-a-slot-returns` |

## 15. 每轮清理记录与交付边界

- 本轮 TEMP 夹具：`i13-order-red-<guid>`、`i13-order-final-<guid>`、`i13-order-v2-<guid>`、
  `i13-order-v3-<guid>`、`i13-order-dbg-<guid>`、`i13-order-v4-<guid>`（新 HEAD 上的最终复跑）
  共 **6 个目录 133,644,420 字节**；清理前逐项
  核对绝对路径均在 `%TEMP%` 内、祖先链无重解析点、无活跃 `csc/dotnet/pwsh/夹具进程`
  （`ACTIVE_TEMP_PROCESSES=0`）；同一个 `pwsh -NoProfile` 清理后 `BYTES_AFTER=0`、
  `i13-order-*` 残留 0、`BLOCKED_COUNT=0`；C: 可用 280,694,333,440 → 280,836,464,640 字节。
- 基线与收尾实测：本件 fetch 时基线 `23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`；收尾实测
  HEAD = origin/main = `2918355e9f88dc6aef10a6b336eba63c05481192`，其间落地
  `3a23bb8 test: 增加源绑定同步验收矩阵与离线审计 refs #14` 与
  `2918355 fix: 加固离线诊断取回并记录验收边界 refs #19`，两条提交**均未触及本件任何独占文件**
  （`git diff --numstat 23dde1d7 HEAD -- <本件全部路径>` 为空），本件 diff 基数不变、本件无任何提交。
  最后一次绿控（`i13-order-v4-<guid>`）就是在新 HEAD 的工作区上复跑的：`checks=350 failures=0`、
  原生站点 `sites=4 failures=0`，夹具 `inputs\` 里 **9 个被编译的产品文件与工作区 `src\` 逐一同哈希**
  （`INPUTS_CHECKED=9 MISMATCH=0`），`EtgMultiplayerAuthoredAudioPlayback.cs` `SOURCE_BOUND=True`。
- `local/` **未新增、未删除**任何文件：实测 1,092,836,703 字节 / 43,510 文件（相对上轮记录
  的增长来自其他线的运行，不是本件产物）。唯一 BLOCKED 仍是
  `local/issue13-audio-20261013/route-1/EtgMultiplayerMod.dll`（3,822,592 字节，
  `CE3D3E0C…5F88`，来源为旧 runner 复制，schema 3 准入扩展名不含 DLL，如实留存）；
  旧产物一律未删、未补录、未搬移，未调用删除适配器，未改清理工具。
- 交付文件（工作区当前身份，**未提交**）：
  - `src/EtgMultiplayerAuthoredAudioPlayback.cs`
    `56AD8935C610E422325C1783BD745C875B9C32652C45F52A9D8A6B959F79BEBA`（387 行，+255/-48）
  - `tests/AuthoredAudioRecoveryTests.cs`
    `9396AAAF44E1D9C006DC81A23FE041D8718EDAD13BC09E8339659184BA2B96AD`（新增，12 条控制）
  - `tests/AuthoredAudioCaptureTests.cs`（+1 行 `RunRecoveryCases();`）
  - `tests/test_authored_audio_capture.ps1`（`-Playback` 段接入新夹具）
- 私有编译：全部结论来自 `tests/test_authored_audio_capture.ps1` 用 .NET Framework csc
  `-langversion:5` 编译**当前工作区真实产品源码**后运行（350 项），不是只编测试桩；
  未重新构建候选 DLL（工作区整体编译仍被 `src/EtgMultiplayerGoop.cs(710,42) CS1061`、
  `(790,13)/(804,13) CS1501` 挡住，属 E/#9，本件不碰），DLL 级 69 项路由控制沿用增量甲
  在 HEAD 私有编译上的红/绿结论。
- 未覆盖/不得当成已验收：真实 Wwise/Unity 播放与听感（需另授权原生场景）、原生 body 执行、
  启动游戏、部署、覆盖共享 build DLL、动父 BepInEx 正式插件与存档；真实 Steam P2P
  抖动/断连时序；`tests/test_authored_audio_*_review.py` 五个脚本仍钉旧协议假红
  （不在本件独占范围，未改）。
- 未做：commit、push、共享 current 摘要、关闭 #13、派任何子代理。
  `docs/current/issue13-dsh-companion-review-20261013.md` 属同伴线（G），本件只读未触碰。

## 16. 增量丙：真实 delivery/ACK 线路背压验收 + 正式 review / mutation runner

### 16.1 本轮产品改动（只有注释）与身份更新

- 产品语义**零改动**，只纠正一处注释：`src/EtgMultiplayerAuthoredAudioPlayback.cs` 中
  `HoldAuthoredAudioPlayback` 前的 8 行注释改为——held 帧留在 inbox、不被本侧丢弃；
  inbox 满时**接收路径不回 ack 地拒绝**（`src/EtgMultiplayerAuthoredAudioDelivery.cs:234`），
  由此停住 host 的未确认窗口；已 held 帧的恢复是**本地**的（receipt 早已 ACK，host 永不重发）。
  顶部关于 receipt ACK 的注释保持不动（主审认可）。旧注释里 “host keeps it in unacknowledged
  window” 的表述是错的：held 帧不在 host 窗口里，在本地待办里。
- 身份更新（§15 对应行已过期，以本节为准，全部为工作区当前实测）：

  | 文件 | §15 记录 | 当前身份 |
  |---|---|---|
  | `src/EtgMultiplayerAuthoredAudioPlayback.cs` | `56AD8935…`（387 行） | `726A10B85B5091F6A83852C5ECFA7DD72F4A6ED5FE9CC05A71D48C1148C4FAF9`（19,860 B / 381 行，`git diff --numstat HEAD` = `258+/48-`） |
  | `tests/AuthoredAudioRecoveryTests.cs` | `9396AAAF…`（12 条控制） | `FF10B64271715C8E4A4D032961B2E85B78081718F2BE50C6EC8D08CD6AFA3E50`（21,447 B / 13 条控制） |
  | `tests/test_authored_audio_review.ps1` | 无 | `8BC40148959FE105A7D646ABA099E6BC2AA7BB474A0FA33B229DC74A2684C787`（10,265 B，新增正式 review runner） |
  | `tests/test_authored_audio_mutation.ps1` | 无 | `2C62F532688104941B86D162A9B79CE73B7D1E444B1A18C64886E270ABB088AC`（8,836 B，新增红控/变异批） |
  | `local/issue13-audio-20261013/review-last.json` | 无 | `AC3C21F129596618FDE52045FEFEAF6EC458807289A03A8DFA0A22962E92559F`（19,048 B，轻量回执，含 6 行线路观测） |
  | `local/issue13-audio-20261013/mutation-last.json` | 无 | `674110D37B9F0863CFFBCB086E500C2F38051D002995D50110B1D8FDAC90F38C`（6,975 B，六路红绿变异回执） |

### 16.2 真实线路控制：`playback-wire-inbox-saturation-backpressures-and-recovers-without-loss`

不注入任何合成包：host 侧真实 `Play(actor, 3)` → capture → journal → per-peer sender →
`fixtureSent` → `Feed` 进客户端 `HandleAuthoredAudioDelivery` → 客户端 ack 回帧 → `Ack` 回 host。
六段观测（`WIRE_STATE`，原样抄自 `review-last.json` 的 `observations`）：

| 阶段 | 观测行 |
|---|---|
| 填满待办 | `held=64 inbox=0 sent=64 acks=64 outbox=0` |
| 灌满 inbox | `guard=1024 held=64 inbox=1024 sent=1088 acks=1088 outbox=0` |
| 阻塞窗口 | `inbox=1024 held=64 acks=1088 acksAtSat=1088 outbox=64 journal=0 sent=1516 hooks+64 nativeCalls+64 observed+64 refused+0 records+64 capRefusals=0` |
| 窗口冻结 | `outbox=64 outboxBlocked=64 acks=1088 sent=1564` |
| 本地恢复 | `held=0 inbox=0 delta=1088 outbox=64 journal=0` |
| 恢复窗口 | `outbox=0 delta=64 held=0 inbox=0 journal=0` |

断言与它们各自证明的事：

1. **背压是真的**：inbox 满后 `acks` 完全冻结（1088 → 1088），host 侧 `Outbox` 恰好停在
   sender 容量 64，`journal == 0`、`capRefusals == 0`、`hooks/nativeCalls/observed/records`
   全部等于 64 —— 没有丢帧，也没有用布尔位冒充背压；窗口冻结阶段再 pump 6 拍 `Outbox` 不动。
2. **本地恢复不需要 host**：只靠已经 ACK 的 1088 帧（64 待办 + 1024 inbox）恢复，`delta == 1088`
   恰好一次，此时 host 仍握着 64 未确认。
3. **阻塞窗口随后被接收**：`delta == records == 64`（每帧恰好播一次）、`Outbox == 0`、
   `held == 0 && inbox == 0`，再 pump 不增长（无重复）。

夹具事实（本轮踩到并修正，留档）：`Feed`/`Ack`/`Pump` 都会改写静态 `EtgMultiplayerPlugin.Instance`
且不还原，宿主侧 `Play` 必须显式钉住宿主实例，否则 `CaptureAuthoredAudioOrigin` 会因
`IsClient` 直接返回 default、原生调用照发但零观测。未钉住时探针实测
`up=17 flat=47 down=0 hooks+17 nativeCalls+64`（原生 64 次、钩子只进 17 次），钉住后
`up=64 flat=0`、`hooks+64 nativeCalls+64`。这是夹具漂移，不是产品缺陷。

### 16.3 新增/改写的控制（本轮）

- `playback-held-position-and-end-order-after-register-failure`：register 持续失败时，
  Event 在第 17 拍入待办（异常在 catch 里入待办后本 tick 结束），同 lease 的 Position/End
  下一拍才被闸门按到达顺序追加 —— `Held == 3 && HeldLeases == 1 && Inbox == 0 && calls == 0`，
  `order` 里没有 post/stop；解除污染后顺序为 `position → post → position → stop → unregister`，
  位置参数 5f/7f，`stopped.Count == 1`、`LiveEmitters == 0`。
- `playback-held-exception-before-post-keeps-frame`：定位阶段抛异常时帧留在待办（`calls == 0`），
  解除后 `calls == 1 && Held == 0 && Inbox == 0`。
- `playback-hold-full-applies-real-backpressure` 改写：待办是 **per-lease** 的，别的 lease 把
  待办占满并不阻塞健康 emitter —— 实测 `held=64 leases=64 inbox=0 calls=1 live=65`，故断言改为
  “健康帧立即进展（`calls == 1 && Inbox == 0`）→ 解除后 64 帧补齐 `calls == 65` 且不重复”。

### 16.4 红控与四路变异（`tests/test_authored_audio_mutation.ps1`，一条命令六路）

runner 自己完成：`git archive HEAD src` 取**逐字节基线**、每个变异单锚点替换（锚点不唯一即
throw，不猜）、逐变体调 review runner、`finally` 清理 fixture，**变异存活或清理受阻即非 0**。
本轮实测（`mutation-last.json`，基线 `5acebfb8624139c151de01612154e43ca62c906c` = 当时
HEAD = origin/main，`fixtureRemoved=True`、`cleanupBlocked=0`、`fixtureBytes=18,636,682`）：

| 变体 | 失败数 | 被杀控制（回执里的完整列表） |
|---|---|---|
| `green-current`（工作区） | 0 | —（必须全绿） |
| `red-baseline`（HEAD 原样） | 14 | 13 条新恢复控制全部 + `playback-unheld-end-applies-without-waiting`；多数是 `MissingMemberException: authoredAudioPlaybackHeld`（HEAD 根本没有待办状态，无法表达该合同） |
| `m1-end-overtakes`（End 绕过闸门） | 2 | `playback-held-end-waits-for-its-own-emitter`、`playback-held-position-and-end-order-after-register-failure` |
| `m2-hold-full-drops`（满待办丢帧 + NeedsBaseline） | 1 | `playback-wire-inbox-saturation-backpressures-and-recovers-without-loss` |
| `m3-post-replay`（held 帧 PostEvent 后才消费） | 8 | 含 `playback-held-post-entered-is-never-replayed`、`playback-wire-inbox-saturation-…`、`playback-immutable-peek-and-exact-head-retirement`、`lifecycle-saturated-sender-retains-terminal-until-room` 等 |
| `m4-order-inverted`（Rehold 追加到队尾） | 3 | `playback-held-order-preserved-per-emitter`、`playback-held-end-waits-for-its-own-emitter`、`playback-held-position-and-end-order-after-register-failure` |

六路全部 `sourceBound=True`（夹具编译的正是各变体源，不是工作区源）。M2 只被**真实线路**
控制杀掉、M4 只被顺序控制杀掉，说明这两条控制各自是承重的，不是装饰。

### 16.5 各测试层计数（任一层都不能当成整体验收）

| 层 | 本轮计数 | 说明 |
|---|---|---|
| 全链夹具（`-Journal -Transport -Playback`） | `checks=353 failures=0` | capture/emitter/quarantine/listener/order/journal/transport/lifecycle/playback/recovery 各层合起来 353 项；旧 338 项是本轮加入 13 条恢复控制与 2 条甲件控制后的基数 |
| 原生站点 IL 层 | `sites=4 failures=0` | 四个站点各恰好一次 `call PostEvent`；`nativeUnityExecution=false` |
| 产品 DLL 级世界路由 | `checks=69 failures=0` | 增量甲在 HEAD 私有编译 DLL 上的结论，本轮未重跑 |
| 真实 Wwise/Unity 播放与听感 | **未验** | 需要另授权的原生场景，纯 CLR 不得冒称 |

### 16.6 每轮清理记录（本任务各批，不盘整个 local）

| 批次 | 目录 | 字节 | 结果 |
|---|---|---|---|
| 线路探针批 | 4 个 `%TEMP%\i13-wire-dbg-*` | 8,105,539 | 逐项核对绝对路径在 TEMP 内、祖先无重解析点、无活跃进程；同 pwsh 清理，`BLOCKED_COUNT=0` |
| 旧批残留 | `i13-wire-b2069cf5…`（含 `headstage`/`out-RED-head`/`m1..m4`）、`i13-wire-dbg-66171d08…`（含 `authored-audio-…` 子目录） | 60,943,645 | 先按内容辨认归属（都是本件产物）再清理，`BLOCKED=0`、残留 0 |
| 变异批 | `%TEMP%\i13-mut-<guid>` | 18,636,682 | `fixtureRemoved=True`、`cleanupBlocked=0`（runner 自身 finally） |
| review 批 | `%TEMP%\i13-review-<guid>` | 2,045,443 | `fixtureRemoved=True`、`cleanupBlocked=0`（runner 自身 finally） |

本轮合计回收 **89,731,309 字节**，收尾实测 `%TEMP%` 里 `i13-*` 残留 **0**。
`local/` **未新增、未删除**任何旧文件：新增的只有两个轻量回执（`review-last.json` 19,048 B、
`mutation-last.json` 6,975 B，共 26,023 字节），该目录当前合计 3,943,312 字节；未补录旧批、
未搬移旧拒绝目标、未现场删 local、未调用删除适配器、未改清理工具。唯一 BLOCKED 仍是
`local/issue13-audio-20261013/route-1/EtgMultiplayerMod.dll`（3,822,592 字节，`CE3D3E0C…5F88`，
schema 3 准入扩展名不含 DLL，如实留存、不绕过）。

### 16.7 本轮边界（不得当成已验收）

- 真实 Wwise/Unity 播放、听感、原生 body 执行、启动游戏、部署、覆盖共享 build DLL、
  动父 BepInEx 正式插件与存档配置：**全部未做**，旧部署授权未复用。
- 工作区整体编译仍被 `src/EtgMultiplayerGoop.cs(710,42) CS1061`、`(790,13)/(804,13) CS1501`
  挡住（E/#9 范围，本件不碰），因此一切结论来自 `tests/test_authored_audio_capture.ps1` 对
  9 个产品源文件的私有编译（`.NET Framework csc -langversion:5`，`SOURCE_BOUND=True`），
  不是整套 DLL，也不是 Unity 运行时。
- 真实 Steam P2P 抖动/断连时序、跨机丢包与重排：未验；`tests/test_authored_audio_*_review.py`
  五个旧脚本仍钉 126/127 与 `COUNT=332`，对当前树假红（不在本件独占范围，未改）。
- 收尾实测 HEAD = origin/main = `5acebfb8624139c151de01612154e43ca62c906c`（相对 §15 又前进），
  `git diff --numstat 2918355e HEAD -- <本件全部路径>` 为空：**没有任何提交触及本件独占文件**，
  本件 diff 基数不变、无任何提交。
- 未做：commit、push、共享 current 摘要、关闭 #13、派任何子代理。

## 17. 正式 runner 加固与失败控自证（响应主审 m00985）

主审判定上一稿 runner 不能作为独立复跑件。本节记录加固内容、自证结果与自身缺陷。
**产品源码在本节零改动**（冻结供审），改动只落在两个 runner。

### 17.1 要求 → 落实

| 主审要求 | 落实位置 |
|---|---|
| 生成前精确新 GUID 直接 Temp、到卷根查 reparse、不复用 | 两个 runner 的 `Assert-SafePath`：`New-Item` **前**调用、创建后复查，从目标/父级一路查到卷根，任何一级是重解析点即 throw |
| 每段 fence，child/cleanup/结果各自独立 | review runner 六段（identity-before / child / binding / identity-after / cleanup / result）各自 try/catch 写 `$problems`；mutation runner 四段 |
| 漂移 / 绑定 false / 不可读 / 编译或 wrapper 错 / cleanup BLOCKED / 结果写错 **均非 0** | `$problems` 非空即 `exit 1`，`resultWritten` 为假也 `exit 1`；`inputs.changed` 从"记录项"改成 problem；`sourceBound=False` 即 problem；`compile.log` 里 `error [A-Z]{2}[0-9]{4}`、child `compileExit/testExit` 非 0 即 problem |
| 真实 child PID/start/等待/有界终态，不按名字放行 | `Start-Process -PassThru -NoNewWindow` 取 `childPid`/`childStarted`，`WaitForExit(ChildTimeoutSeconds*1000)`，超时 `$proc.Kill($true)` 记 `childTimedOut`；cleanup 依赖判定用进程镜像路径 + `Win32_Process` 命令行，**无进程名白名单** |
| 结果 GUID + CreateNew 不覆盖 | 默认 `-ResultPath = local/issue13-audio-20261013/review-<guid>.json`；`[IO.File]::Open(..., CreateNew, Write, None)`，已存在即 problem（已实测拒绝） |
| 红源固定合法 commit/blob 及 hash、只取所需 9 源 | mutation runner `-Baseline` 默认 `5acebfb8624139c151de01612154e43ca62c906c`，`git archive <commit> -- src/<9 文件>`，逐文件 `git rev-parse <commit>:src/<file>` 与 `git hash-object <解出文件>` 比对，不匹配即 problem；不再 `archive HEAD` 整套 300 源 |

### 17.2 失败控实测（七路，同一 pwsh -NoProfile 同步执行）

| 控制 | 期望 | 实测 exit | 首个 problem |
|---|---|---|---|
| `ctl-green` | 0 | **0** | 无（`result_written=21599`） |
| `ctl-drift`（运行中改输入） | 非 0 | 1 | `input drifted during the run: …\src\EtgMultiplayerAuthoredAudioPlayback.cs 726A10B8… -> C8920BA2…` |
| `ctl-binding`（`-SelfTestFault binding`） | 非 0 | 1 | `selftest binding fault` |
| `ctl-cleanup`（`-SelfTestFault cleanup`，夹具内造 junction） | 非 0 | 1 | `cleanup blocked: reparse point inside fixture: …\selftest-link` |
| `ctl-result-exists`（结果路径已存在） | 非 0 | 1 | `result stage failed: … The file '…\existing.json' already exists.` |
| `ctl-child-missing-src`（缺一个产品源） | 非 0 | 1 | `input missing before run: …EtgMultiplayerMod.cs` + `child exit code 1` + `child announced no AUDIO_OUTPUT` |
| `ctl-timeout`（`-ChildTimeoutSeconds 1`） | 非 0 | 1 | `child 20080 exceeded 1 s and was killed` + `child exit code -1` |

六个负控**每个都仍然写出了自己的结果文件**（18,550–22,352 字节），证明结果阶段独立于前面各段；
`ctl-result-exists` 因 CreateNew 拒绝而未覆盖既有 `{}`（4 字节）。`MISMATCH_TOTAL=0`。

终版（修掉 §17.3 的五个缺陷后）又用真实运行复核了两路：

| 复核 | exit | 回执要点 |
|---|---|---|
| 绿跑，**不传** `-ResultPath`（走默认 GUID 路径） | 0 | `local/issue13-audio-20261013/review-a9b0484e9fd1495e8ce7e7456b03e00b.json`：`passed=true`、`problems=0`、`sourceBound=true`、`stable=true`、`changed=''`、`childExit=0`、`failures=0`、`fixtureRemoved=true`（`SUMMARY checks=353 failures=0 nativeUnityExecution=false`） |
| 漂移负控（运行中改一个输入） | 1 | `passed=false`、`problems=1`、`stable=false`、`changed='…EtgMultiplayerAuthoredAudioPlayback.cs 726A10B8… -> C8920BA2…'`，夹具仍 `fixtureRemoved=true` |

默认路径那次同时证明了"结果 GUID + CreateNew"在**不传参**时也成立（没有覆盖任何既有回执）。

### 17.3 加固中修掉的 runner 自身缺陷（如实留档，不伪装一次成功）

1. `$PSVersionTable.PSVersion.Version.Major` 在 `SemanticVersion` 上取值为空 → `$null -lt 7` 为 True
   → 两个 runner 都误抛 `PowerShell 7 required`（实测 `version_prop=`（空）、`major=7`、`null_lt_7=True`）；
   改用 `.PSVersion.Major`。
2. `return ,$found` 在空数组时返回"含空数组的单元素数组"→ 调用方 `.Count==1` 且元素为空串
   → 幻影 `active dependent: ` 与 `input drifted: ` problem。改为 `Get-FixtureDependents` 与
   `Compare-Identity` 返回 `-join '; '` 字符串，调用方判空串。
3. child 段局部变量 `$resultPath` 与参数 `$ResultPath` 大小写不敏感同名 → 结果阶段去开已被清理掉的
   子 `result.json`，`ctl-green` 曾误报 exit 1。改名 `$childResultFile`。
4. 回执里 `failures = if (…) { @() } else { @(…) }` 这种**语句值**：空数组会被 PowerShell 解包成
   `$null`，`ConvertTo-Json` 于是写成 `"failures": null`——绿跑的回执看起来像"结果未知"。实测对照：
   `statement-if → {"failures":null}`、`@(if …) + [string[]] → {"failures":[]}`。改为 `@(if …)` 包一层
   并显式 `[string[]]`。此前两次变异批（`mutation-2bc11ed3…`、`mutation-92f790c0…`）都带这个瑕疵，
   如实留档为**被取代的回执**，不删（`local/` 内轻量 result 不属可删产物），最终回执以第三次为准。
5. 回执里 `stable = ($changed.Count -eq 0)`：`$changed` 在 ② 之后已改成**字符串**，而 PowerShell 给标量
   也补了 `Count=1`（空串同样为 1）→ 干净跑也会写成 `stable=false`，读起来像"输入漂移了"。
   改为 `[string]::IsNullOrEmpty($changed)`；终版实测绿跑 `stable=True`、`changed=''`，漂移负控
   `stable=False` 且带完整 `旧SHA -> 新SHA`。

### 17.4 本批清理记录

| 批次 | 目录数 | 字节 | 结果 |
|---|---|---|---|
| 失败控第一轮（含 `ctl-cleanup` 留下的 junction 夹具） | 8 | 13,411,834 | 先删 junction 链接再删目录；`BLOCKED=0`、残留 0 |
| 失败控第二轮 + 上一轮 scratch | 4 | 6,373,182 | 同上；`BLOCKED=0`、残留 0 |

合计回收 **19,785,016 字节**；收尾实测 `%TEMP%` 内 `i13-*` 残留 **0**。清理只针对本批新建的
`i13-ctl-*`/`i13-review-*`，未扫任何旧 Temp/local/build 内容，未删 local、未改清理工具。

### 17.5 两个旧 TEMP 目录按内容删除的授权记录（**UNKNOWN**）

早前探针批为腾空间，按内容辨认后删除了两个旧 TEMP 目录；当时**没有**生成前回执
（`tools/prune_local_outputs.ps1` 的回执流程只覆盖 `local/` 内生成物，当时尚未接入）。如实补录：

| 绝对路径 | 字节 | 内容证据 | 生成前回执 |
|---|---|---|---|
| `C:\Users\17559\AppData\Local\Temp\i13-wire-b2069cf557d6418c8800debc8744beb1` | 58,917,990 | `headstage/`、`out-RED-head/`、`out-GREEN-fixed/`、`out-M1..M4/`、`m1..m4/`、`head.tar`（7,895,040 B）——本件红/绿/四路变异跑批产物 | **无** |
| `C:\Users\17559\AppData\Local\Temp\i13-wire-dbg-66171d08893a4e00be59985ab32dfb73` | 2,025,655 | `authored-audio-i13-wire-dbg-66171d08893a4e00be59985ab32dfb73-20261013-041736-118/`——线路探针批产物 | **无** |

- 授权依据：**UNKNOWN**（缺生成前回执）。不以"内容是本件产物"或"新 runner 已通过"作为事后授权背书。
- 可追溯证据：其观测结论已固化在本文件 §16.2 的 `WIRE_STATE` 六段与 §16.4 变异表；目录内容本身不可复原。
- 不做的事：不补录、不搬移、不把该删除写成合规清理；后续同类产物一律先取回执再生成。

### 17.6 本节边界

- 两个 runner 都是离线普通 CLR：`tests/test_authored_audio_capture.ps1` 用 .NET Framework `csc`
  `-langversion:5` 私有编译 9 个产品源并进程内运行，`nativeUnityExecution=false`。
- 真实 Wwise/Unity 播放与听感、原生 body、启游戏、部署、覆盖共享 build DLL、动父 BepInEx 正式插件与
  存档配置：**全部未做**；旧部署授权未复用。
- 真实 Steam P2P 抖动/断连/跨机重排：未验。
- 产品源码本节零改动；未 commit、未 push、未写共享 current 摘要、未关 #13、未派子代理。

## 18. v2 变异批复跑（六路，全部按期望命中）

命令：`pwsh -NoProfile -File tests/test_authored_audio_mutation.ps1 -Label i13-mut-v2-<guid8>`
（`-Baseline` 用默认钉住的 `5acebfb8624139c151de01612154e43ca62c906c`，结果 GUID CreateNew
写在 `local/issue13-audio-20261013/mutation-2bc11ed3fb0a432ba78783429286b6f3.json`）。

| 变体 | failures | exit | mustFail | met | 被谁杀掉（前几条） |
|---|---|---|---|---|---|
| `green-current`（当前工作树） | 0 | 0 | False | True | —— |
| `red-baseline`（钉住提交的 9 源原样） | 14 | 1 | True | True | 13 条恢复控制 + `playback-table-saturates-with-live-emitters`（多为 `MissingMemberException: authoredAudioPlaybackHeld`，钉住提交里根本没有待办状态） |
| `m1-end-overtakes` | 2 | 1 | True | True | `playback-held-end-waits-for-its-own-emitter`、`playback-held-position-and-end-order-after-register-failure` |
| `m2-hold-full-drops` | 1 | 1 | True | True | **`playback-wire-inbox-saturation-backpressures-and-recovers-without-loss`**（独家） |
| `m3-post-replay` | 8 | 1 | True | True | `playback-immutable-peek-and-exact-head-retirement`、`playback-native-reentrant-tick-does-not-duplicate-or-reorder`、`playback-budget-is-thirty-two-per-tick`、`lifecycle-position-waits-through-partial-journal-drain` 等 |
| `m4-order-inverted` | 3 | 1 | True | True | `playback-held-order-preserved-per-emitter`、`playback-held-end-waits-for-its-own-emitter`、`playback-held-position-and-end-order-after-register-failure` |

- 六路 `expectations[*].met` 全为 True，批 `exit=0`、`problems=0`；每个变体由 review runner 独立
  GUID 结果留证，`SOURCE_BOUND=True`。
- 基线 blob 钉：9 个文件 `git rev-parse <commit>:src/<file>` 与 `git hash-object <解出文件>` 全部匹配
  （`baselinePins[*].match=true`），红源是**固定提交**而非漂动 HEAD。
- `m2` 只被真实线路控制杀掉这一点，正是"全窗口背压"合同的独家证据：把待办满改成 `Retire + NeedsBaseline`
  后，只有走完 capture→journal→sender→inbox→ack 全链的那条控制会失败。
- 最终回执：`local/issue13-audio-20261013/mutation-91f5fa0d5b1c4f608e677fa45904837c.json`
  （10,795 字节，`7CA23972C42BDB950A943CCB83C467A978FC111125A6321D64669E6442B7D8FF`），
  `passed=true`、`problems=0`、`baselinePins 9/9 match`、`unmet=0`、`fixtureRemoved=true`（4,591,155 字节已清）。
  同批被取代的回执（`failures` 序列化瑕疵，见 §17.3 第 4 条，如实留存不删）：
  `mutation-2bc11ed3fb0a432ba78783429286b6f3.json`（10,778 B，`E7AB7D35…`）、
  `mutation-92f790c01b1d4558baabe8cfdf44defb.json`（10,799 B，`D0DA656C…`）；三次跑批的变体数字完全一致。
- 边界同 §17.6：离线 CLR、无 Unity/Wwise、无部署、无网络时序；产品源码零改动。

## 19. runner 二次加固（响应主审 m01144：四处定点修改）

主审指出 v2 仍有四处没落实。本轮**只改两个正式 runner**，产品源码继续冻结（`726A10B8…` 未动），
旧失败与旧产物一律保留。

### 19.1 四处定点修改 → 落实（含两处同类隐患收紧）

| 主审要求 | 落实 |
|---|---|
| `test_authored_audio_review.ps1` 的 `Start-Process -NoNewWindow` 改按约定 `-WindowStyle Hidden` | `tests/test_authored_audio_review.ps1:277`：`Start-Process -FilePath $pwsh -ArgumentList $quoted -PassThru -WindowStyle Hidden`（全文 `-NoNewWindow` 计数 0） |
| 六段顺序 try/catch 不是真 finally，生成后至少一个外层 try/finally 保证清理/结果 | 两个 runner 都在 fixture 生成后引入外层 `try/catch/finally`；清理与结果改为函数 `Invoke-ReviewCleanup`（`tests/test_authored_audio_review.ps1:173`）/`Write-ReviewResult`（`:209`）与 `Invoke-MutationCleanup`（`tests/test_authored_audio_mutation.ps1:191`）/`Write-MutationResult`（`:215`）；`finally` 里 `if (!$cleanupDone) { Invoke-… }`（review `:373`、mutation `:282`）与 `if (!$resultDone) { Write-… }`（review `:374`、mutation `:283`）；未捕获的阶段异常先记 `unhandled stage error: …` 再走 finally |
| `Get-FixtureDependents` 不许用 `SilentlyContinue` 把扫描错误当"无人" | 两个 runner 的两处枚举改 `-ErrorAction Stop`（review `:93`/`:100`，mutation `:57`/`:64`）；返回值从裸字符串改为 `[ordered]@{dependents; unreadableImagePaths; scanned}`，扫描失败直接进 `cleanup blocked`；单个进程镜像路径读不到时计数上报，不再静默丢弃 |
| 超时后即使 `childTimedOut` 也要确认终态再删 | review runner：kill 后 `WaitForExit(10000)` 记 `$childTerminal`，仍未终止才补 problem；清理阶段**无条件**复查 `childPid` 存活（不再 `-and !$childTimedOut`），且只有 `ProcessCommandException`（进程确已不存在）算"已走"（`:191-192`） |

同类隐患一并收紧（同属"扫描错误不能当空"）：清理里的存活探测与 fixture 字节统计都从
`-ErrorAction SilentlyContinue` 改成 `Stop`（读不到就不再往回执里写 0）。

### 19.2 失败控复跑（同一 `pwsh -NoProfile` 同步执行，七个控制）

| 控制 | exit | 回执字节 | 关键字段 / 首个 problem |
|---|---|---|---|
| `ctl-green` | **0** | 21,736 | `passed=true problems=0 terminal=True removed=True scan=True unreadable=0` |
| `ctl-drift` | 1 | 22,604 | `input drifted during the run: … 726A10B8… -> C8920BA2…` |
| `ctl-binding` | 1 | 21,783 | `selftest binding fault` |
| `ctl-cleanup`（夹具内 junction） | 1 | 22,136 | `cleanup blocked: reparse point inside fixture: …\selftest-link` + `fixture residue remains` |
| `ctl-child-missing-src` | 1 | 18,941 | `input missing before run: …EtgMultiplayerMod.cs` + `child exit code 1` + `child announced no AUDIO_OUTPUT` |
| `ctl-result-exists` | 1 | 4（既有 `{}` 未被覆盖） | `result stage failed: … already exists` |
| `ctl-timeout`（`-ChildTimeoutSeconds 1`） | 1 | 18,623 | `child 31180 exceeded 1 s and was killed` + `child exit code -1`；`timedOut=True terminal=True`（kill 后终态已确认，故不再报"未达终态"） |

- 六个负控**每个都仍写出自己的结果文件**（18,623–22,604 B）→ 结果段独立于前面各段，外层 finally 生效。
- 回执首次带 `cleanup.processScan`：`{"dependents":"","unreadableImagePaths":0,"scanned":true}`。

### 19.3 加固后的变异批复跑（一条命令六路）

命令：`pwsh -NoProfile -File tests/test_authored_audio_mutation.ps1 -Label v3 -ResultPath local/issue13-audio-20261013/mutation-970e334d81a24ad5a8cfbaccb5879faa.json`
（`-Baseline` 仍是钉住的 `5acebfb8624139c151de01612154e43ca62c906c`）。

| 变体 | failures | exit | met |
|---|---|---|---|
| `green-current` | 0 | 0 | True |
| `red-baseline` | 14 | 1 | True |
| `m1-end-overtakes` | 2 | 1 | True |
| `m2-hold-full-drops` | 1 | 1 | True（仍只被真实线路控制独家杀掉） |
| `m3-post-replay` | 8 | 1 | True |
| `m4-order-inverted` | 3 | 1 | True |

批 `exit=0`、`problems=0`、`baselinePins 9/9 match`、`fixtureRemoved=true`（4,591,975 字节已清）；
回执 `mutation-970e334d81a24ad5a8cfbaccb5879faa.json`（`292399978A1F6EDC954AA80BCAB8C773A4B4A2FCE526F793763E9F455E1CEC80`），
变体数字与 §18 的三次跑批完全一致。

### 19.4 本轮身份与基线变化

- `tests/test_authored_audio_review.ps1` 20,205 B `AF9A3B994BA161075FBF37D10FB56514B936D8716FC884384BCB44F802E52F43`（上一版 17,605 B `B336DB63…`）
- `tests/test_authored_audio_mutation.ps1` 15,526 B `D519E077114C2B67D2694850214D65F09AAF31E4ACE7AE783936474EC6192294`（上一版 13,753 B `E0539F88…`）
- 产品与夹具身份**未动**：`src/EtgMultiplayerAuthoredAudioPlayback.cs` 19,860 B `726A10B8…48C4FAF9`、
  `tests/AuthoredAudioRecoveryTests.cs` 21,447 B `FF10B642…6AFA3E50`、
  `tests/test_authored_audio_capture.ps1` 9,301 B `C03E3472…607488C`、
  `tests/AuthoredAudioCaptureTests.cs` 34,077 B `C3ECD12A…BC2112`。
- 共享分支本轮期间前进：`5acebfb8624139c151de01612154e43ca62c906c` → `b23b663818a14e3a0ca98e343d09ff818cd50d40`
  （`0056532 fix: 续期已完成恢复回执并保持原生只执行一次 refs #7`、`b23b663 fix: 按席位身份维护首层就绪与回执 refs #12`）；
  `git diff --numstat 5acebfb8 HEAD -- <本件全部路径>` 为空，未触及本件任何独占文件；变异红源仍钉旧提交，不受 HEAD 漂动影响。

### 19.5 本批清理记录

| 目标 | 字节 | 结果 |
|---|---|---|
| `%TEMP%\i13-ctl-58a6b72eff73404cb850af3e2dcef18b`（driftsrc/missingsrc + 7 个控制回执） | 1,165,940 | 已删，残留 False |
| `%TEMP%\i13-review-4a3c03213db042f6b80bc71583e73417`（`ctl-cleanup` 留下的 junction，先删链接再删目录） | 2,065,416 | 已删，残留 False |
| `%TEMP%\i13-ctl-run.ps1`（本批控制脚本） | 3,593 | 已删 |

合计回收 **3,234,949 字节**；删除前逐个核对绝对路径在 `%TEMP%` 内、祖先无重解析点；
`%TEMP%` 内 `i13-*` 残留 0、`BLOCKED=0`；未扫旧 Temp/local/build，未删 `local/` 任何文件
（`local/issue13-audio-20261013/` 现 24 文件，本轮新增 1 个变异回执）。`C:` 可用 280,012,189,696 字节。
BLOCKED 仍只有 §8 记录的 `local/issue13-audio-20261013/route-1/EtgMultiplayerMod.dll`（3,822,592 B，`CE3D3E0C…5F88`）。

### 19.6 本节边界

仍是离线普通 CLR + .NET Framework csc 私有编译；**没有** Unity/Wwise 原生 body、没有听感验收、
没有启游戏/部署/覆盖共享 build DLL、没有真实 Steam P2P 时序。本节的"背压/恢复/终态"证据都是
进程内 CLR 行为，不是网络实测；产品语义未改，只加固 runner 与自证。

## 22. 公平性返工（响应主审 m01408：hold 调度饿死其他 lease）

主审在提交前发现：hold 预算只从 `authoredAudioPlaybackHoldOrder[0]` 取，而 `TryTakeAuthoredAudioPlayback`
只在队首 lease **清空**时才换下一个、`ReholdAuthoredAudioPlayback` 只在**失败**时轮转——于是被主流程
每拍持续补货、每拍都成功的队首 lease **永不空**，后面的健康 lease 永远拿不到预算。本轮先红后修，
只解冻这一个调度点；产品其余语义、其他组与其他历史未动。

### 22.1 缺口机制与纯内存探针（0 文件、0 Wwise 调用）

- 探针 `probe-hold-scheduling-does-not-starve-the-next-lease`：反射直接调**真实**
  `TryTakeAuthoredAudioPlayback`（不是抄一份算法），种入真实 hold 与 order，形状就是主审给的
  "首 lease 63 + 第二 lease 1 = 64"；每拍把首 lease 补到 64（在既有 32 帧主循环预算内）、再取 8
  （既有 hold 预算）。全程不写文件、不调 Wwise。
- 修复前 `PROBE_STATE servedFirst=512 servedSecond=0 held=57 leases=2 wwiseCalls=0`：64 拍 × 8 = 512
  帧全给首 lease，第二 lease 恒 0；断言 `servedSecond > 0` 失败 → 红。
- 修复后 `PROBE_STATE servedFirst=511 servedSecond=1 held=56 leases=1 wwiseCalls=0`：总和仍 512，
  第二 lease 在**同一拍**内被轮转到 → 绿。

### 22.2 真实 Tick/inbox 红控与绿控

- `playback-continuously-fed-lease-does-not-starve-other-leases`：真实 inbox 持续供给 + 真实 tick。
  首 lease 经注册失败入 hold，第二 lease 经定位失败入 hold（并预置其重试预算，一次失败即入 hold）；
  之后每拍喂 8 帧首 lease（相位一 hold 住、相位二取 8），首 lease 永不空。
- 红控（同一份最终测试、只把轮转两行去掉的源码副本）：`SUMMARY checks=355 failures=2`，恰好这两条
  新控失败、其余 353 条全过 → `local/issue13-audio-20261013/review-fair-red-final.json`
  （22,240 B，`A6CD89493601E9DB9E285BD43149422ADFEEBA6AAE2532EBB0F24FB37047EA07`，
  `sourceBound=true`、`stable=true`）。
- 绿控：`SUMMARY checks=355 failures=0` → `local/issue13-audio-20261013/review-fair-final2.json`
  （21,753 B，`EB96B5C488FD55D63C062577D620B44C3F7FCA0E0187DEBE207038E9CB4FDC3D`，
  `passed=true`、`problems=0`、`sourceBound=true`、`stable=true`）。
- 同一条控制里按住：`Held(c) <= 64`（容量）、首 lease 落点单调不减（同 lease FIFO）、
  第二 lease **离开 hold**（`HeldLeases == 1`，只有真正被服务才会离开；失败会 `Rehold` 回来）。
  `PostEvent` 进入后不重放由同批既有 8 条控制继续按住（`playback-held-post-entered-is-never-replayed`
  等，全批 355 条一起跑）。
- 绿控实测 `FAIR_STATE calls=348 held=56 leases=1 secondServed=True inbox=30`。

### 22.3 最小修复（只动调度点）

- `src/EtgMultiplayerAuthoredAudioPlayback.cs` 的 `TryTakeAuthoredAudioPlayback`：取走一帧后该 lease
  **仍有帧**时，把它轮转到队尾（`authoredAudioPlaybackHoldOrder.RemoveAt(0); …Add(id);`），hold 预算
  变成按 lease 轮转；顶部 hold 常量注释同步说明。
- 语义不变：轮转只动 lease 不动帧，**每 lease 顺序仍是 FIFO**；容量仍 64；`Rehold` 的失败让位语义不变；
  `PostEvent` 进入后仍绝不重放；`Clear`/换 stream 仍清空 hold 与重试预算。

### 22.4 变异与身份

- 新增 `m5-hold-no-rotation`（删掉轮转两行）：`failures=2`，恰好被这两条新控杀掉，
  `compile/terminal/fence/cleanup/infra/expected` 全 True。
- 同批七路（`local/issue13-audio-20261013/mutation-fair-7b441af3476546a2a12683bf66e0ec42.json`，
  43,400 B，`4CD15DBEDF03B02A4514DB51574169C4E1587B5709F620E7F86AF56B5D3F5133`，`passed=true`、
  `problems=0`、`baselinePins 9/9`、`unmet=0`、`fixtureRemoved=true`）：`green-current` 0；
  `red-baseline` 16（期望表加入两条 fairness 名，`MinFailures 16`）；m1 2、m2 1、m3 8、m4 3、m5 2。
- 身份：`src/EtgMultiplayerAuthoredAudioPlayback.cs` 20,605 B
  `F7CF65B2C87071A086AAA6AC81161D395B3F46D7BA54494C0D78E5DAEE3C41A0`（上一版 19,860 B `726A10B8…`）；
  `tests/AuthoredAudioRecoveryTests.cs` 28,730 B
  `649670EE9110B65C0D96DB81E4D0EDFA1B3B9093D1A575A566AB90CF28A42F02`（上一版 21,447 B `FF10B642…`）；
  `tests/test_authored_audio_mutation.ps1` 28,549 B
  `6C975C992FD4F819E3275676A00C25C4279B2BFEF6E5B3A6A4BAE4D1B1151740`（上一版 28,041 B `96857FBA…`）；
  `tests/test_authored_audio_review.ps1` 未动 20,205 B `AF9A3B99…`。

### 22.5 本轮清理记录

| 目标 | 字节 | 结果 |
|---|---|---|
| `%TEMP%\i13-fairdbg-23e03aa6…`／`-d259e87e…`／`-dbe8051c…`／`-f06cecd0…`（4 次探针调试夹具） | 8,154,053 | 已删，残留 False |
| `%TEMP%\i13-norot-ae5191bc…`（去掉轮转的只读源码副本） | 744,912 | 已删 |
| `%TEMP%\i13-norotout-71e5bf2b…`（变异夹具输出） | 2,037,755 | 已删 |

合计回收 **10,936,720 字节**；删除前逐个核对绝对路径在 `%TEMP%` 内、祖先无重解析点；
`%TEMP%` 内 `i13-*` 残留 0、`BLOCKED=0`；未扫旧 Temp/local/build，`local/` 只新增本轮 result
（不删任何旧产物）。`C:` 可用 278,583,775,232 字节。

### 22.6 本节边界与状态

- 353/0（主审正常复跑）与主审 355 六变体历史**仍然有效，但不覆盖这条新控**；本候选状态明确为
  **"公平性返工"**：新增两条控制后已重跑绑定身份（`sourceBound=true`、`stable=true`、`baselinePins 9/9`），
  但主审尚未对该返工独立复跑，公共摘要与台账已按此改写，不再标"完整合同已验"。
- 主审 msg_c8c803b3b0a6 指出的两处夹具缺陷已按 §22.7 修正并重跑（`checks=355 failures=0`，
  `m5` 仍恰好杀掉两条具名 fairness 控制），产品源码在整个修正期间冻结未动；旧 353/0 与 355 六变体
  只作历史，不充当"本返工已被主审接受"的证据。
- 仍是离线普通 CLR + Wwise 替身；无 Unity/Wwise 原生 body、无听感、无部署、无真实 Steam 时序；
  探针是进程内调度算术，不是网络实测。产品语义只改了这一处调度点。

### 22.7 主审指出的两处夹具缺陷与修正（响应 msg_c8c803b3b0a6）

主审在 2026-10-13 00:54 指出上一版两条新控的**夹具**问题（明确是夹具问题，不算产品再一漏洞，
也不降低 m5 的两个具名红控要求）：

1. 纯内存探针的 `while (first.Count < 64)` 只按第一个 lease 的帧数补料，而第二个 lease 当时仍有 1 帧
   在待办里，实际把**总待办**顶到 65，超过文档化的 64 上界。已改为按总 `authoredAudioPlaybackHeld < 64`
   补料，并断言峰值 `peakHeld <= 64`（本轮实测峰值 64），`servedFirst + servedSecond == 512` 不变。
2. 真实 Tick 控原用 `secondServed` 扫描 `AkSoundEngine.positions` 里是否出现 `x == 5f`；失败的位置尝试
   同样会写入 `positions`，所以"第二 lease 被服务"可以在**从未成功 `PostEvent`** 的情况下成立。
   已改为用 `AkSoundEngine.during` 逐次捕获 `lastEmitter`，只统计绑定到第二 lease 自身 `GameObject`
   （名字以 `_2` 结尾）的**真实 `PostEvent`**，断言恰好一次且在一拍 hold 相位内完成
   （`SecondLeasePosts(posts) == 1`：首个填充 tick 后与最终各一次），并保留 `HeldLeases(c) == 1`
   作为"确实离开待办"的旁证；失败的位置尝试不再计入任何断言。

修正后同批七路重跑（`local/issue13-audio-20261013/mutation-bc77a2819b3a480e9c382505a9a0f127.json`，
43,394 B，`2037C1D4A61725C13A8F7D6045A7D681C98DBFBA0B2C84967666AD457A6EE63A`，`passed=true`、
`problems=0`、`fixtureRemoved=true`、夹具 5,366,704 B 已清、`blocked=[]`、每路 `sourceBound=true`、
`terminal=true`、`expectedOk=true`）：

| 变体 | 失败数 | 期望命中 |
|---|---|---|
| `green-current` | 0（exit 0） | 全链 `checks=355 failures=0` |
| `red-baseline` | 16 | 含两条 fairness 名 |
| `m1-end-overtakes` | 2 | End/顺序两条 |
| `m2-hold-full-drops` | 1 | 线路背压一条 |
| `m3-post-replay` | 8 | 重放/预算等 |
| `m4-order-inverted` | 3 | 顺序三条 |
| `m5-hold-no-rotation` | 2 | **恰好** `probe-hold-scheduling-does-not-starve-the-next-lease` + `playback-continuously-fed-lease-does-not-starve-other-leases` |

产品源码在修正期间未改（`F7CF65B2C87071A086AAA6AC81161D395B3F46D7BA54494C0D78E5DAEE3C41A0` 冻结），
本轮只改夹具断言与必要文档：`tests/AuthoredAudioRecoveryTests.cs` 30,353 B
`FD185CAE1D534B3D30F9C5D60E8CAF215A33876A012728DDF6D61DB1FA14AFEB`（上一版 28,730 B `649670EE…`）。

## 20. mutation driver 严格化（响应主审 m01237）

主审独立跑过 353/0（#13 comment341），产品 `726A10B8…` 暂冻；但**不接受**当时的 mutation 批：
`MustFail` 只看 `failedCount>0 && exit!=0`，坏 fence／cleanup／超时／编译失败都会被误计为"杀死"；
父批没有活 src 九文件／自身／review／工具／fixture 的生成前后 fence；`New-Variant` 逐份读 live src
可跨版本；`Invoke-Variant` 无界且没有即时 child 记录。本轮**只改 mutation driver 与本文档**，
复用 review runner 已验证的有界 child/fence 风格，音频产品零改动。

### 20.1 三处要求 → 落实

| 主审要求 | 落实（`tests/test_authored_audio_mutation.ps1`） |
|---|---|
| 杀死必须"编译成功 + 真正预期反例失败 + 基础设施/源 fence/清理全满足" | `Invoke-Variant` 的 `met` 改成合取：`exit!=0`、`failures.Count>0`、`minFailures` 达标、**预期控制名全部出现**、`compileOk`（`childResult.compileExit==0` 且 `compileErrors` 空）、`terminalOk`（`childTerminal==true` 且 `childTimedOut==false`）、`fenceOk`（`sourceBound==true` 且 `inputs.stable==true` 且 `inputs.changed` 空）、`cleanupOk`（`fixtureRemoved==true` 且 `cleanup.blocked` 空）、`infraOk`（除 `suite reported failures:` 与变异场景下允许的 `child exit code 1`／`child result testExit 1` 外无其它 problem）、`summaryOk`（`SUMMARY … failures=N` 的 N 与 FAIL 名单条数一致）、`driverTerminal`（review 进程自身有界终止）。绿体另要求 `exit==0`、零失败、零 problem。 |
| 父批 fence：活 src 九文件／自身／review／工具／fixture | 批次前后对 20 个 watched 路径做 `Get-Identity`/`Compare-Identity`（9 个 `src/*.cs` + `tests/test_authored_audio_review.ps1` + 自身 + `tests/test_authored_audio_capture.ps1` + `tools/extract_product_members.ps1` + `tests/AuthoredAudio*.cs`），漂移即 `watched input drifted during the batch: …` 并非 0；`New-Variant` 每份拷贝先与批次 before-identity 比对（中途换版本直接 throw），改完再验证**恰好一个文件不同且必为 `EtgMultiplayerAuthoredAudioPlayback.cs`**（`variantPins[*].changed`），否则 throw "does not isolate one variable"。 |
| `Invoke-Variant` 有界 + 即时 child 记录 + 真实后代状态 | 改用 `Start-Process -PassThru -WindowStyle Hidden -RedirectStandardOutput/-RedirectStandardError`：立刻记 `reviewPid` 与 `StartTime`（`startedPids`），`WaitForExit(超时+180 s)`，超时 `Kill($true)` 后必须确认终态；清理阶段对每个记录过的 pid 复查存活，**且比对记录的 StartTime**——PID 被回收给别的进程不算我们的 child，`ProcessCommandException` 之外任何扫描错误一律 BLOCKED。 |

### 20.2 红基线 + 四变异：精确失败名（合取全 True 才计 met）

| 变体 | exit | failures | met | 精确失败控制名 |
|---|---|---|---|---|
| `green-current`（当前工作树） | 0 | 0 | True | —— |
| `red-baseline`（钉住 `5acebfb8…` 的 9 源） | 1 | 14 | True | `playback-table-saturates-with-live-emitters`、`playback-capacity-refusal-recovers-when-a-slot-returns`、`playback-held-event-plays-once-after-long-transient`、`playback-held-order-preserved-per-emitter`、`playback-held-end-waits-for-its-own-emitter`、`playback-unheld-end-applies-without-waiting`、`playback-held-register-exception-budget-counts-once`、`playback-hold-full-applies-real-backpressure`、`playback-held-cleared-on-stream-rebind`、`playback-retry-budget-resets-on-stream-rebind`、`playback-held-post-entered-is-never-replayed`、`playback-held-position-and-end-order-after-register-failure`、`playback-held-exception-before-post-keeps-frame`、`playback-wire-inbox-saturation-backpressures-and-recovers-without-loss` |
| `m1-end-overtakes` | 1 | 2 | True | `playback-held-end-waits-for-its-own-emitter`、`playback-held-position-and-end-order-after-register-failure` |
| `m2-hold-full-drops` | 1 | 1 | True | `playback-wire-inbox-saturation-backpressures-and-recovers-without-loss`（独家） |
| `m3-post-replay` | 1 | 8 | True | `playback-immutable-peek-and-exact-head-retirement`、`playback-native-reentrant-tick-does-not-duplicate-or-reorder`、`playback-budget-is-thirty-two-per-tick`、`lifecycle-position-waits-through-partial-journal-drain`、`lifecycle-saturated-sender-retains-terminal-until-room`、`playback-unheld-end-applies-without-waiting`、`playback-held-post-entered-is-never-replayed`、`playback-wire-inbox-saturation-backpressures-and-recovers-without-loss` |
| `m4-order-inverted` | 1 | 3 | True | `playback-held-order-preserved-per-emitter`、`playback-held-end-waits-for-its-own-emitter`、`playback-held-position-and-end-order-after-register-failure` |

- 批 `exit=0`、`problems=0`、`schema=issue13-dsh-audio-mutation-run-v3`、`inputs.stable=true`；
  回执 `local/issue13-audio-20261013/mutation-9c3844d1401f437dacfa49bb7f873a83.json`
  （38,750 B，`4563EEBD187F21194199AAC96C531423231E84E7E9133F0E35FB0D3F9E4BAAE2`），
  `fixtureRemoved=true`（4,595,199 B 已清）、四个变异体的 `variantPins[*].changed` 均只有
  `EtgMultiplayerAuthoredAudioPlayback.cs`。
- 每个变体的 review 子进程都有界终止并记录 `reviewPid`（20048／14828／32980／34788／3324／25756）。

### 20.3 拒绝控（五个，全部按期望拒绝并退出非 0）

| 控制（`-SelfTestFault`） | 批 exit | 被拒证据 |
|---|---|---|
| `badfence`（review 收到 `binding` 故障） | 1 | 六个变体 `fence=False`、`infra=False`（infraProblems=`selftest binding fault`），即使 `red-baseline` 有 14 条预期失败也 `met=False` |
| `badcleanup`（review 留下 junction） | 1 | 六个变体 `cleanup=False`、`infra=False`（infraProblems=`cleanup blocked: reparse point inside fixture: …` + `fixture residue remains`），`met=False` |
| `timeout`（review `-ChildTimeoutSeconds 1`） | 1 | 六个变体 `terminal=False`、`compile=False`、`failures=0`、`expected=False`，`met=False` |
| `compile`（变异体追加非法 C#） | 1 | 四个变异体 `compile=False`、`expected=False`、infraProblems 含 `child compile reported 2 errors`；同批 `green-current`/`red-baseline` 仍 `met=True`（拒绝是按变体、按原因，不是整批一票否决） |
| `drift`（篡改已记录的 before 身份） | 1 | 批次 fence 报 `watched input drifted during the batch: … SELFTEST-TAMPERED -> 7E8B2680…`，同时 `New-Variant` 报 `copy does not match the batch before-identity` —— 两层 fence 都生效 |

`badcleanup` 留下的 6 个 review 夹具（12,392,664 B，含 junction）由控制脚本按"先删链接再删目录"清掉，
逐条记录在案。

### 20.4 本轮修掉的 driver 自身缺陷（如实留档）

1. 第一版把 `child exit code 1`／`child result testExit 1` 也算成基础设施 problem，导致**所有变异体被误拒**
   （批 `exit=1`，5 条 `variant expectation unmet`）。变异体本来就该让套件失败，故在 `MustFail` 场景把这两条
   列入允许集，其余 problem 仍是基础设施。
2. 清理里"记录过的 pid 还活着"曾对 `green-current` 误报（PID 22340 在清理时仍被 `Get-Process` 命中，
   随后自行消失）。原因是只按 PID 判断，未区分 **PID 回收**。改为记录并比对 `StartTime`：只有 pid+start 都匹配
   才算我们的 child，回收给别人的 pid 不算。
3. 第一版失败后留下的 `%TEMP%\i13-mut-77c3dc72…`（4,595,201 B）已按绝对路径/祖先 reparse/依赖核对后删除；
   删除时命令行匹配 2 条，经核为本机 pwsh 自身命令行里的路径字面量，删除无共享冲突、无残留。

### 20.5 身份与基线

- `tests/test_authored_audio_mutation.ps1` **28,041 B** `96857FBA63AA4E5166ADE7F2608A49432B3539987F0287537B41B46D95FB2412`
  （上一版 15,526 B `D519E077…`；主审点名的问题版）
- `tests/test_authored_audio_review.ps1` 未改：20,205 B `AF9A3B994BA161075FBF37D10FB56514B936D8716FC884384BCB44F802E52F43`
- 产品仍冻：`src/EtgMultiplayerAuthoredAudioPlayback.cs` 19,860 B `726A10B85B5091F6A83852C5ECFA7DD72F4A6ED5FE9CC05A71D48C1148C4FAF9`
- 红源仍钉 `5acebfb8624139c151de01612154e43ca62c906c`（9/9 blob match），不受 HEAD 漂动影响

### 20.6 本批清理记录

| 目标 | 字节 | 结果 |
|---|---|---|
| `%TEMP%\i13-mut-77c3dc72…`（第一版失败留下的夹具） | 4,595,201 | 已删，残留 False |
| `%TEMP%\i13-review-*`（`badcleanup` 拒绝控留下 6 个，含 junction） | 12,392,664 | 已删，残留 False |
| `%TEMP%\i13-mctl-8e982b65…`（拒绝控 scratch） | 181,202 | 已删，残留 False |
| `%TEMP%\i13-mctl-run.ps1`（拒绝控脚本） | 3,246 | 已删 |

`%TEMP%` 内 `i13-*` 残留 **0**、`BLOCKED=0`；未扫旧 Temp/local/build，`local/` 未删任何文件
（本轮新增严格批回执 1 个）。`C:` 可用 279,250,526,208 字节。
BLOCKED 仍只有 §8 的 `local/issue13-audio-20261013/route-1/EtgMultiplayerMod.dll`（3,822,592 B，`CE3D3E0C…5F88`）。

### 20.7 本节边界

同 §19.6：离线普通 CLR + .NET Framework csc 私有编译，无 Unity/Wwise 原生 body、无听感验收、
无启游戏/部署/覆盖共享 build DLL、无真实 Steam P2P 时序。本轮的"杀死/拒绝"证据是**进程内 CLR 行为**，
不是网络实测；正式游戏、Wwise 与 native 均仍未验。产品语义零改动。

## 21. 主审独立复跑结果与提交准备（响应 m01343）

### 21.1 主审独立结果（Gitea #13 comment355，2026-10-13 00:06）

- 主审独立跑**同一版** driver `tests/test_authored_audio_mutation.ps1`
  （`96857FBA63AA4E5166ADE7F2608A49432B3539987F0287537B41B46D95FB2412`），Label=`main-h-strict`，
  外层捕获**真实 exit 0**。
- 同一 353 项套件：当前 **353/0**；钉住 `5acebfb8624139c151de01612154e43ca62c906c` 的 9 份原 blob 全部一致、
  基线 **353/14**；四个定向变异 **353/2（End 越序）、353/1（满 hold 丢帧）、353/8（Post 重放）、353/3（hold 顺序倒置）**；
  每项 compile/terminal/fence/cleanup/infra/expected/summary 真通过，失败来自指定用例而不是编译或清理异常。
- 主审轻量回执：`local/issue13-audio-20261013/mutation-49c10064032d430aa32d37228859d57e.json`
  （38,753 B，`BABCD1BFDEE43C858D222568CD7A63AA6DF9C67CC45D1622AF101B54E0C9891B`）；
  批级 27 输入稳、4 个关键文件 SHA+mtime 前后相同（mutation/review/capture/Playback）、
  6 个 review PID（11936/19224/21140/34496/21668/10056）均 `driverTerminal=true`。
- 父批 Temp `C:\Users\17559\AppData\Local\Temp\i13-mut-49c10064032d430aa32d37228859d57e`：4,595,199 B → 0，
  主审回查不存在、`blocked=[]`、依赖扫描无命中。各子轮清理布尔验证通过，但**父批记录未保留每个子根的容量清单**，
  因此**不把 4,595,199 B 称所有子轮累计占用**。旧 Temp/local/build 与候选均未删除。
- 主审明确边界：这只证明普通 CLR/Wwise 替身下的队列顺序、长瞬态恢复、饱和背压与未知 Post 不重放；
  **尚非真实音频听感/native/Steam/四端/性能终验**，故障驱动模式尚未由主审独立全跑；#13 与 Goal 保持开放、未部署。

### 21.2 本次提交准备集（11 路径，未 commit）

| # | 路径 | bytes | SHA256 | diff |
|---|---|---|---|---|
| 1 | `src/EtgMultiplayerAuthoredAudioPlayback.cs` | 19,860 | `726A10B85B5091F6A83852C5ECFA7DD72F4A6ED5FE9CC05A71D48C1148C4FAF9` | `258+/48-` |
| 2 | `tests/AuthoredAudioCaptureTests.cs` | 34,077 | `C3ECD12ABDFF42483B67BC80FE98326A985C311AAE109CB5D5C4C60219BC2112` | `1+/0-`（`RunRecoveryCases()` 挂接） |
| 3 | `tests/AuthoredAudioLifecycleTests.cs` | 21,605 | `97721ECD319CFF00F2B6DD64FF2C3E8E27E5E31922F752B304D9394D6DE24BD4` | `9+/2-`（代次改为 `AudioFixtureProtocol.Revision`） |
| 4 | `tests/AuthoredAudioRecoveryTests.cs` | 21,447 | `FF10B64271715C8E4A4D032961B2E85B78081718F2BE50C6EC8D08CD6AFA3E50` | 新增文件 |
| 5 | `tests/test_authored_audio_capture.ps1` | 9,301 | `C03E3472FE9DFEAC3B03E2A2E74381F929A56D846F38B70DC6C792554607488C` | `2+/0-`（编译并运行 recovery 夹具） |
| 6 | `tests/test_authored_audio_review.ps1` | 20,205 | `AF9A3B994BA161075FBF37D10FB56514B936D8716FC884384BCB44F802E52F43` | 新增文件 |
| 7 | `tests/test_authored_audio_mutation.ps1` | 28,041 | `96857FBA63AA4E5166ADE7F2608A49432B3539987F0287537B41B46D95FB2412` | 新增文件 |
| 8 | `docs/current/issue13-dsh-audio-review-20261013.md` | 本文件 | 写入本节后定稿，SHA 见交付报告与台账/current 摘要引用 | 新增文件 |
| 9 | `tools/sync_implementation_progress.json` | 259,165 | `AB67C6CEC5D91662E256E3B95339399B083C14867FD614DF8EB8D86031FB146C` | `13+/0-`，剥子项 == HEAD（见 §21.4） |
| 10 | `docs/current/PROJECT_STATUS.md` | 43,703 | `39F1CA8AE98B1FE37A18B81BF73E4280D319E5292584A8EBFB6897A7D9FD0E9E` | `13+/0-` |
| 11 | `docs/current/NEXT_GOAL.md` | 38,942 | `821E958A0EB0D0477461F2DB9F2F4B21D83D6D3E7E50398F9A1EE1C4315B10B3` | `16+/0-` |

依赖核对（8 核心路径内部引用）：`tests/AuthoredAudioCaptureTests.cs` 只额外引用
`tests/AuthoredAudioRecoveryTests.cs`（第 4 项）；`tests/AuthoredAudioLifecycleTests.cs` 只用
`tests/test_authored_audio_capture.ps1` 在编译期生成的 `EtgMultiplayer.AudioFixtureProtocol`（第 5 项）；
两个 runner 依次调用 capture runner 与 review runner（第 5、6 项），并只读 HEAD 已存在的
`tools/extract_product_members.ps1` 与未改动的 `tests/AuthoredAudio*.cs` 夹具；**没有任何一项引用 WorldRoute 两文件**。
故 8 核心 + 台账 + 两 current = 11 条，无遗漏、无需要一并提交的隐藏依赖。

### 21.3 明确留未提交（不回退、不称已验）

`tests/AuthoredAudioWorldRouteTests.cs`、`tests/test_authored_audio_world_route.ps1`（增量甲的协议漂移修复）
只有旧 worker 69/0 证据、**未获主审独立复跑**，本次明确留在工作区待后续验证；改动原样保留，不删除不回退，
也不写成"已验"。

### 21.4 身份、严格 JSON 与剥子项比对

- 台账只追加 `groups` 内 `id=owned-presentation` 的独立子对象 `authoredAudioPlaybackRecovery`
  （`itemsClosed=0`、`nativeExecution=false`），**不改原 `status`/`implemented`/`remaining`、不挂 remaining 序号、
  不改分母、不重排 JSON**；提交前实测：`ConvertFrom-Json` 通过、子对象字段齐全、`strip_match_count=1`，
  把该子对象整块剥掉后与 HEAD 版本**逐字节相同**（两侧均 257,941 B，`strip_equals_head=True`），
  `owned-presentation` 的 `status=partial-regression`、`remaining` 仍为 2 条未变。
- 两个 current 文档只**追加**段落（`PROJECT_STATUS.md` 在 #7/#10 条目后追加 #13 音频摘要；
  `NEXT_GOAL.md` 在 2026-10-13 接续状态里追加 #13 音频条目），不改既有行。
- 说明口径：`protocol=132` 来自**未提交的并发工作区输入**，不等于 origin 现状；正常/变异证据都只在**普通 CLR +
  Wwise 替身**下成立；父批 Temp 字节不是全部子轮累计；旧事故、旧残留与 scope 未知项保持原样，不因本轮通过而改判。

### 21.5 本节边界

提交准备**不含** commit/push、不关闭 #13 或 Goal、不新跑测试、不删除任何产物、不改冻结产品。
正式游戏/Wwise/native/听感/四端/Steam 与性能终验仍未进行。

## 23. H2 提交准备：主审独立验收后的 11 路径收录清单（响应 task_54afa0ac67ef）

### 23.1 主审独立验收（#13 comment365，不是 worker 自报）

`tests/test_authored_audio_mutation.ps1 -Label main-h-fair-v2`，真实外层 exit 0：

| 项 | 值 |
|---|---|
| 当前候选 | `SUMMARY checks=355 failures=0` |
| 固定基线 `5acebfb8624139c151de01612154e43ca62c906c` | `355/16` |
| m1 End 越序 / m2 满队列丢帧 / m3 Post 重放 / m4 同 lease 倒序 / m5 不轮转 | `2 / 1 / 8 / 3 / 2` |
| 严格合同 | 每项 compile/terminal/fence/cleanup/infra/expected/summary 全满足 |
| 稳定性 | 27 批输入稳，4 个关键文件 SHA+mtime 前后相同 |
| 独立回执 | `local/issue13-audio-20261013/mutation-a63f4e74ce5e4676a2ce672273e5dd29.json`，43,404 B，`6AD5981D818A540F163AB5640CAFE13B580E4F0B86F2E0A8C4772D2711B97A2C` |
| 进程与清理 | 七个 review PID（26856/16000/23280/25680/30040/18984/26504）均终态；父 Temp `i13-mut-a63f4e74…` 5,366,700→0，主审回查不存在，无旧产物删除，父字节不是各子轮累计 |

`m5` 恰好命中两条公平性控制：真实 tick 控验证**第二 lease 自身 `GameObject`** 的 `PostEvent` 一拍内恰一次；
纯探针峰值 64。**本次收录仅"主审独立离线窄增量通过"，未同步、未原生**；旧 353 独立结果与公平性红、
以及夹具误把失败位置当成功／65 帧超界的两次返工历史全部保留为历史。

### 23.2 冻结身份（本次收录不改一个字节）

| 文件 | 字节 | SHA256 |
|---|---|---|
| `src/EtgMultiplayerAuthoredAudioPlayback.cs` | 20,605 | `F7CF65B2C87071A086AAA6AC81161D395B3F46D7BA54494C0D78E5DAEE3C41A0` |
| `tests/AuthoredAudioRecoveryTests.cs` | 30,353 | `FD185CAE1D534B3D30F9C5D60E8CAF215A33876A012728DDF6D61DB1FA14AFEB` |
| `tests/test_authored_audio_mutation.ps1` | 28,549 | `6C975C992FD4F819E3275676A00C25C4279B2BFEF6E5B3A6A4BAE4D1B1151740` |
| `tests/test_authored_audio_review.ps1` | 20,205 | `AF9A3B994BA161075FBF37D10FB56514B936D8716FC884384BCB44F802E52F43` |

其余支持源（`tests/AuthoredAudioCaptureTests.cs` `C3ECD12A…BC2112`、`tests/AuthoredAudioLifecycleTests.cs`、
`tests/test_authored_audio_capture.ps1` `C03E3472…607488C`）与产品其它文件同样未改。

### 23.3 收录路径（11 条精确路径 + 本轮字节/SHA）

| # | 路径 | 字节 | SHA256 |
|---|---|---|---|
| 1 | `src/EtgMultiplayerAuthoredAudioPlayback.cs` | 20,605 | `F7CF65B2C87071A086AAA6AC81161D395B3F46D7BA54494C0D78E5DAEE3C41A0` |
| 2 | `tests/AuthoredAudioCaptureTests.cs` | 34,077 | `C3ECD12ABDFF42483B67BC80FE98326A985C311AAE109CB5D5C4C60219BC2112` |
| 3 | `tests/AuthoredAudioLifecycleTests.cs` | 21,605 | `97721ECD319CFF00F2B6DD64FF2C3E8E27E5E31922F752B304D9394D6DE24BD4` |
| 4 | `tests/AuthoredAudioRecoveryTests.cs` | 30,353 | `FD185CAE1D534B3D30F9C5D60E8CAF215A33876A012728DDF6D61DB1FA14AFEB` |
| 5 | `tests/test_authored_audio_capture.ps1` | 9,301 | `C03E3472FE9DFEAC3B03E2A2E74381F929A56D846F38B70DC6C792554607488C` |
| 6 | `tests/test_authored_audio_review.ps1` | 20,205 | `AF9A3B994BA161075FBF37D10FB56514B936D8716FC884384BCB44F802E52F43` |
| 7 | `tests/test_authored_audio_mutation.ps1` | 28,549 | `6C975C992FD4F819E3275676A00C25C4279B2BFEF6E5B3A6A4BAE4D1B1151740` |
| 8 | `docs/current/issue13-dsh-audio-review-20261013.md` | — | 本文件不自 hash；身份见本轮回报与轻量回执 |
| 9 | `tools/sync_implementation_progress.json` | 260,529 | `AD5F991B6D63897F62EB80A67775607620E5AFBD8C4233335F8F0E745BE640EC` |
| 10 | `docs/current/PROJECT_STATUS.md` | 45,433 | `547675B3E001CA591CEDB64F52B6C08AE6EA3848B272F9BBF22A1AA8752E10AC` |
| 11 | `docs/current/NEXT_GOAL.md` | 40,607 | `736552280FE9CFDE9097CBDB5E16C0703F504D83E36440706330143C8BF168C2` |

`git diff --numstat`（vs `eeb7292f131f347cdab773cde39c567a80b43726`）：`src/EtgMultiplayerAuthoredAudioPlayback.cs` 269+/48−、
`tests/AuthoredAudioLifecycleTests.cs` 9+/2−、`tests/AuthoredAudioCaptureTests.cs` 1+/0、`tests/test_authored_audio_capture.ps1` 2+/0、
`tools/sync_implementation_progress.json` 14+/0（纯新增行，全在独立子对象内）、`docs/current/PROJECT_STATUS.md` 与
`docs/current/NEXT_GOAL.md` 本轮 diff 只有本组 H 新增，其他源码 WIP 未收录；新文件
`tests/AuthoredAudioRecoveryTests.cs`、`tests/test_authored_audio_review.ps1`、`tests/test_authored_audio_mutation.ps1`
为 untracked 新增。暂存区为空（`git diff --cached` 0 项），未 commit、未 push。

`tests/AuthoredAudioWorldRouteTests.cs` 与 `tests/test_authored_audio_world_route.ps1` **不在收录内**：它们只有旧 worker
69/0 证据，本次留未提交、不回退、不混为本次已验证；11 条路径中的 7 条代码/测试文件对这两个文件无任何引用
（`AuthoredAudioWorldRoute|test_authored_audio_world_route` 命中 0），文档里的提及只是排除声明本身。

### 23.4 本轮文档校核

- 台账 `tools/sync_implementation_progress.json`：只改 `groups` 内 `id=owned-presentation` 的独立子对象
  `authoredAudioPlaybackRecovery` 的 `state`（→ `fairness-rework-offline-narrow-increment-accepted-not-synced-native-open`）、
  `evidence`（本轮自跑回执）与 `independentEvidence`（主审回执），并更新其 `remaining[0]` 的公平性措辞；
  **组的 `status`/`implemented`/`remaining`/分母/总量不动、不新增完成计数、不重排 JSON**。
- `docs/current/PROJECT_STATUS.md` 与 `docs/current/NEXT_GOAL.md` 的 #13 音频段改为
  "**主审已独立复跑本返工（#13 comment365）**……本次收录仅主审独立离线窄增量通过，未同步、未原生"，
  并保留"不是全 #13 完成、也不是全 Goal 完成"与 WorldRoute 留未提交的边界。
- 严格 `System.Text.Json` 解析通过；剥掉本独立子对象后与 HEAD 其余树结构一致（无新增/缺失键、无重排）。
- 本轮**不自 commit、不自 push、不关闭 #13/Goal、不清旧 Temp/local 回执或 915 B 计划、不覆盖其他 WIP**；
  不改任何冻结源码/测试/runner；`protocol=132` 仍只是工作区并发输入而非 origin 现状。
- 文档写完即停写这 4 个文件，等主审 `sync_gitea.ps1` 收录。

## §24 H4：route runner 返工（薄子 runner + 父 review 白名单 route 模式）

### 24.1 事故与恢复（如实留档，不掩盖）

- `tests/test_authored_audio_world_route.ps1` 曾被一次空 Write 打成 **0 字节**
  （实测 `bytes=0`、SHA `E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855`）；
  该 0 字节状态的 mtime 我没有留下读数 ⇒ **UNKNOWN**，不编。
- 打断后先落的整文件新稿 15,050 B `1AA7AB21A5D66B39F65C6095C223F78E28AE3034AFAA768F6573D8BDA603DE2D` 已作废。
- 恢复来源为只读证据副本 `local/issue13-audio-20261013/route-2/test_authored_audio_world_route.ps1`
  3,429 B `FA9697084762C82E9F5FF05DDE8E71FF555ED8172C128BE01F0326FFF98E6D55`
  （与甲件登记身份一致；与 route-1 旧副本差异恰为甲件 provenance 修 +4/−3），未 checkout、未盲覆盖 WIP。
- 恢复后的最小增量版 13,156 B `AC7D43726B92F0DAD2135A84B3354089EE43FF9D9858FE3C6D958A437138EB5C`
  被主审以"顺序式入口、无真 finally、延迟跟踪 child、吞扫描错误"退回，**未开测**，本轮重做为薄子 runner。

### 24.2 主审退回点 → 修复对照

| 退回点（msg_8ad85daea2d0 / msg_b29c5b379a26） | 本轮修复 |
| --- | --- |
| 生成/编译/identity-after/结果没有真正 finally，任何 throw 跳清理与回执 | 复用已审 review 骨架的外层 `try/finally`；route 前置核也包进 `try/catch` 记 problem，异常仍走 cleanup + 写回执 |
| child 记录延迟返回，异常丢 PID；kill 后终态不更新 | 父进程 `Start-Process -PassThru` 后**立即**记 pid/StartTime；`WaitForExit(timeout)` 超时 `Kill($true)` 后再 `WaitForExit(10000)` 确认终态 |
| 读取日志/祖先扫描吞错；`cleanup.unreadable` 只赋值不阻止删除 | 扫描一律 `-ErrorAction Stop`，`unreadableImagePaths` 计数上报；清理只按 reparse/真实依赖/child 存活/residue 拒绝 |
| 普通测试失败便拒绝全部清理 | 清理判定与用例结果解耦；轻量结果照写（CreateNew + `Flush()`） |
| 只前置核 7 个 routeSource，after 未核它们与实际加载 refs/pwsh | watched 集合前后都核：4 条 SUT 源 + 候选 + 回执 + 4 个 BepInEx 引用 + `System.dll` + `csc.exe` + 抽取器 + 测试源 + 子 runner + 本 runner + 当前 pwsh；漂移致命 |
| 应复用已审 review 骨架的 route 模式，而不是再造顺序式入口 | 父 runner 新增白名单 `-Mode route`（默认空=原 capture 模式不变），子 runner 只做编译/运行/宣布 `ROUTE_OUTPUT` |

### 24.3 本轮身份（未跑任何测试，待静态审）

- 父 `tests/test_authored_audio_review.ps1`：27,468 B / 499 行
  `3ED298EC0138ECD8108BD1181EA4A7AC8C82D9453FD010B5D8EE8E377D470556`，`parseErrors=0`，`git diff --numstat HEAD` = 122+/10−。
- 子 `tests/test_authored_audio_world_route.ps1`：6,016 B / 114 行
  `75B4BB9C82B124660D4CE9E78BA018159644B4638176E45B11CBC61C2B580485`，`parseErrors=0`，`git diff --numstat HEAD` = 107+/40−。
- 默认模式未退化静态核对全 True：capture 子进程、`AUDIO_OUTPUT`、`-Journal -Transport -Playback`、
  `FileMode]::CreateNew` + `$stream.Flush()`、外层 `finally`、`Get-Process/Get-CimInstance -ErrorAction Stop`。
- 本轮零 TEMP 夹具、零 exe、未跑 route；`src`/Protocol/公共 current/ledger/旧产物/正式插件均未动。

### 24.4 第二轮静态修正：真实绑定、清理门与两处误拒绝

- 主审两条新反馈（`msg_a1778d1e3939` / `msg_43028672313c`）**不在本终端可见队列**（终端作用域仍只有
  `msg_1a68cde46318` / `msg_8ad85daea2d0` / `msg_b29c5b379a26` 三条；run 作用域 1 条空记录；协调者队列仅他人
  worker_done）⇒ 记 **UNKNOWN 路由**，不新建、不切 Run，按用户转述的要点静态修正。
- 误拒绝一：允许加载根加入 .NET Framework 目录（`mscorlib`/`System` 实际所在）与夹具子输出目录（编译出的
  测试程序集自身），否则健康跑批会被"loaded assemblies outside the allowed roots"错杀。
- 误拒绝二：清理门在判"活跃消费者"前加 **≤5 s 有界宽限**（250 ms 重扫），刚退出的 csc/测试 exe 不再被当成
  消费者；真消费者熬过窗口后仍然 BLOCKED，门没有放松。
- 真实绑定加严：子 runner 自己的 `result.json` 必须把冻结候选同时写为 `candidate.sha256` 与
  `run.arguments[0]`，否则记 problem；SUT 源仍逐条对回执 `identityFence` 行。
- 修正后父 runner：28,935 B / 521 行 `D7F86CB80C2B3CD515A072182F4821B7F62152BED4E051E3714CB298BC035884`，
  `parseErrors=0`，`git diff --numstat HEAD` = 144+/10−；子 runner 6,016 B
  `75B4BB9C82B124660D4CE9E78BA018159644B4638176E45B11CBC61C2B580485` 未变（该版随后由 §24.5 取代）。仍未跑任何测试。

### 24.5 H4 完整正文八点返工（静态，0 Temp / 0 exe）

| # | 正文要求 | 实际逻辑（本轮落地） |
| --- | --- | --- |
| 1 | `bindingNames` 测试源/子 runner 必须 `tests`，产品 `src` | 绑定项改为 `{name,root}` 对：route 模式两条测试件绑 `$PSScriptRoot`(tests)，默认模式产品源绑 `$SourceDirectory`(src) |
| 2 | fixture `New-Item` 及重查在同一外层 `try/finally`；setup/候选绑定失败禁止启动 child，finally 仍独立 fence/cleanup/result | `New-Item`+`Assert-SafePath -MustExist` 移入外层 `try`（stage 2a）；`$setupFailed` 由 setup 异常或 route SUT/候选绑定 problem 置位；child 段首行 `if ($setupFailed) { throw … }` 直接不启动，`finally` 照走 cleanup+回执 |
| 3 | 子进程 Start 后立即登记 Process identity；父消费 compile/run terminal/drained，不可只凭 result.json 存在；超时先 Kill 登记子树并 bounded 确认，否则 BLOCKED 不删 | 子 runner：`Start-Process` 后立刻 `children.json` 落盘（pid+start+tag），timeout 用 `Kill($true)` 后 `WaitForExit(10000)`，stdout/stderr 必须可读才算 `drained`；父：逐 stage 读 `terminal/drained/exit`，未确认即 `cleanupBlocked`（保留夹具），并按 `children.json` 的 pid+start 精确杀仍存活的登记子树（start 不符即视为 pid 复用、不杀） |
| 4 | 父回执 `CreateNew` + `Flush(true)` + 回读校验 | `$stream.Flush($true)` 后 `Get-Content|ConvertFrom-Json` 回读校验 `schema`，失败即 result stage problem |
| 5 | 候选 hash/result 读取失败不能跳过轻量失败回执 | 新增 `Get-FileShaSafe`（MISSING/UNREADABLE 占位、绝不抛），回执内所有身份读取走它 |
| 6 | 根目录 `StartsWith` 要分隔符边界；fixture 枚举含 mscorlib/framework/本测试 exe，三根会误拒全部正常，要精确登记 framework 与本轮 exe，候选必须真来自冻结地址，不放宽到全盘 | 新增 `Test-UnderRoot`（`$root + '\'` 边界，命令行走分隔符 token）；`Get-FixtureDependents` 改用之；加载门改为**精确名单**（候选、本轮 `AuthoredAudioWorldRouteTests.exe`、framework 的 `mscorlib/System/System.Core`）+ 两条声明根（`Managed`、`BepInEx/core`），并断言候选路径必须等于回执 `retained.path`（冻结地址） |
| 7 | 三个成员真实 declaring type 是 partial Plugin，方法源不能猜成 `EtgMultiplayerMod.cs`；先 CodeGraph 定位并把真实成员源绑到候选 receipt；分别声明冻结时源码与当前可比范围 | CodeGraph 确认 `IsWorldPayload`(src/EtgMultiplayerWorld.cs:313)、`IsCompleteWorldEnvelope`(src/EtgMultiplayerWorld.cs:443)、`IsCompletePacket(byte[])`(src/EtgMultiplayerMod.cs:5364)；SUT 扩到 **5** 源并新增 `sutMembers` 成员→文件→行表；回执同时记 frozen(receipt fence) 与 current(工作区) 哈希，仅这 5 条比较，其余 WIP 树显式 out of scope |
| 8 | 证明反射触发的 static 初始化不执行 Unity/Wwise native，不能因入口名是 validator 就推断纯 managed | 冻结候选 IL（Mono.Cecil，零执行）：`WireProtocol` .cctor 7 唯一引用 / `EnvelopeCodec` 无 .cctor / `AuthoredAudioDeliveryWire` 1 引用 / `TransportPolicy` 1 引用 —— Unity/Ak/BepInEx/Harmony 引用均为 **0**；`EtgMultiplayerPlugin` .cctor 24 唯一引用中 6 条为 `AccessTools.Field/Method`（纯托管反射）与 `Color/Color32` **结构体** 构造/静态属性，无 `AkSoundEngine`、无 `GameObject/Object.Instantiate` 等原生入口；三个被测成员：`IsCompletePacket` 4 引用（`BitConverter`、`Guid`、`UnityEngine.Object::op_Inequality` 纯托管运算符）、`IsWorldPayload` 0 引用、`IsCompleteWorldEnvelope` 1 引用（`Array.Copy`） |

- 纯内存反例（0 Temp/0 exe）：旧前缀判定把 `…\i13-review-<guid>ff` 误判为"在夹具内"（新边界判定为 false）；
  对真实加载集合 {候选, 本轮 exe, framework `mscorlib.dll`, `System.dll`}，旧三根**误拒 3 条**，新精确名单**误拒 0 条**。
- 本轮身份：父 `tests/test_authored_audio_review.ps1` 36,232 B / 628 行
  `A11A561EF6EB18E5900A1077B473391166C364C99581C22A0D1B743D5888364A`（`parseErrors=0`，diff 259+/18−）；
  子 `tests/test_authored_audio_world_route.ps1` 7,376 B / 142 行
  `70C818055FD38F91E8B38D3E8D920AC77B3B0F7677E8203C4FEF10BFBC994DD1`（`parseErrors=0`，diff 135+/40−）。
- 5 条 SUT 源与冻结回执 fence **逐条一致**（Protocol `70171C7A…6213`、Delivery `680215BB…BAB0`、Mod `E2B54D89…ECC2`、
  World `011A77AC…4F87`、TransportPolicy `0F3745F4…233E`）；旧 Playback 仍只作 out-of-scope divergence。
- 仍未跑任何测试（0 Temp 夹具、0 exe）；`src`/Protocol/公共 current/ledger/旧产物/正式插件未动。

### 24.6 H4 正文第二轮八点（静态，0 Temp / 0 exe，A11A/70C8 未放行）

1. **空转绑定检查**：草稿在子回执解析**之前**读 `childResult.candidate/arguments` ⇒ 恒为 `$null` 被静默跳过。已移到子回执解析**之后**，并把"回执缺失/字段缺失"判为 problem（不再跳过）。
2. **夹具独占 + 回执路径**：`New-Item` 前先 `Test-Path` 拒已存在目录（撞车绝不删别人的根）；建目录后写 `.i13-review-owner.json`（`CreateNew`+`Flush(true)`+回读校验 guid），cleanup **只**在 token 匹配时才删。`ResultPath` 在任何落盘前校验：必须在 `local/issue13-audio-20261013` 之下（分隔符边界）、绝对路径、祖先无 reparse；被拒即记 problem 且**完全不写盘**。
3. **子输出目录前置**：父在 `Start-Process` 之前就定好 `route-child-<guid>` 并通过新参数 `-OutputDirectory` 告知子进程；`ROUTE_OUTPUT` 只作交叉核对（不一致即 problem），finally 一律按前置目录读子记录。
4. **子进程身份与终态**：子 runner 先落 pid（`children.json` 立即写盘），`StartTime` 读取单独 try/catch（失败写 `UNREADABLE:` 而不是丢记录）；`Save-Children` 用 `Flush(true)`+回读；整段包在 `try/finally`，失败也保住身份/终态并写出 result。
5. **真实流终止证据**：父不再用 `-ErrorAction SilentlyContinue` 吞读错误；改为对 stdout/stderr 做**独占句柄**打开（`FileShare::None`）才算 drained，失败即 problem。轻量回执新增 `compileRecord`/`runRecord`，保住 compile/run 的 pid/terminal/drained/exit。
6. **进程语义收紧**：`ProcessCommandException` 只在消息为 `*Cannot find a process*` 时算 gone，其余（访问被拒/状态不可读）一律 BLOCKED；镜像路径不可读计数 >0 也 BLOCKED（不再"数一下接着删"）；登记子树 Kill 后有 10 s 有界确认，未确认即 BLOCKED 保留夹具。
7. **0x13 误断言**：删除 `route-foreign-opcode-with-audio-shape-refused`（它要求 `!Complete(0x13 音频形状)`，与产品真实语义冲突）。拆成两条：`route-msg-enemy-spawn-complete-family`（0x13 = MsgEnemySpawn，形状 `len>=9 && data[8]>0 && len>=9+data[8]`，正/负形状各一）与 `route-audio-body-valid-but-routed-by-opcode`（音频 body 仍通过 `AuthoredAudioDeliveryWire.Validate`，但 0x13 的路由 lane **不是**音频投递）。**未改产品**。
8. **IL 传递证明**（冻结候选，Mono.Cecil，零执行）：`IsCompletePacket` 里 `UnityEngine.Object::op_Inequality` 位于 `data.Length == 24 && data[7] == 132` 之后的分支（IL_09A7 `ldlen`→`ldc.i4.s 24`→`bne.un`→`ldelem.u1`→`ldc.i4 132`→`ceq`→`ret`；调用点在 IL_09C0），而 route 夹具构造的包长度分别为音频帧 80+、MsgEnemySpawn 13、wrap 后更大 —— **没有任何 24 字节包**，该分支对夹具不可达。Plugin `.cctor` 第一层传递：直接调用为 `AccessTools.Field/Method`、`Type.GetField/GetProperty`、`Dictionary/List/HashSet` 构造、`IntPtr.op_Explicit`、`Color/Color32` **结构体**构造与 `Color.get_black/white`，无 `AkSoundEngine`、无 `GameObject`/`Object.Instantiate` 等原生入口。5 条 SUT 只覆盖直接成员，传递审计单列（本轮只做到第一层，未展开到闭合集）。
- 本轮身份：父 `tests/test_authored_audio_review.ps1` 42,997 B / 735 行
  `B21408D68A025BA792A27651903D41441DA6A48BCBFA282D146B4515E593088B`（`parseErrors=0`，diff 369+/21−）；
  子 `tests/test_authored_audio_world_route.ps1` 9,773 B / 184 行
  `B28F48E41C943FB21C7AFC774A8611DD4CAB85BAA61EAA1B6F45CE9C8F88C799`（`parseErrors=0`，diff 177+/40−）；
  测试源 `tests/AuthoredAudioWorldRouteTests.cs` diff 142+/6−（C# 未经编译验证，需放行后随批跑）。
- 仍未跑任何测试（0 Temp 夹具、0 exe）；`src`/Protocol/shared/旧产物/正式插件未动；route-1/route-2 原样。

### 24.7 第三轮退回（msg_4292e6cdba16）七点静态修复

1. **子 `Save-Children` 空数组必败**：空 `ArrayList` 管道进 `ConvertTo-Json` 得 `$null`，`GetBytes($null)` 必然抛错（主审 0 文件实测）。现按 `Count -eq 0` 直接写 `'[]'`，并对 `IsNullOrWhiteSpace` 兜底；读回校验**数量相等**（不再只判非 null）。零文件纯内存实测：`empty-array json = '[]'`、`bytes=2`、`readbackCount=0`。
2. **父独立收集子记录**：`children.json`/`result.json` 的读取原先嵌在 `ROUTE_OUTPUT` 公告成功分支里，无公告或抛异常时子记录全丢。新增 `Read-ChildRecords`（独立函数）并在**外层 finally 里、删夹具之前**无条件调用（自带 try/catch，失败只记 problem，不影响清理与回执这两个独立保障）；逐条把子记录的 `not-terminal`/`timed-out`/`drain-unproven`/`gone-unconfirmed`/`probeError`/`start-unreadable` 转成 problem。
3. **子只打印 BLOCKED 不控制 exit**：子 runner 结尾改为汇总 `$blocked` 列表（逐 child 记录 + compile/run 记录缺失 + compile 错误 + test 退出码 + SUMMARY），非空即 `exit 1`；父侧同步按同一组门判 problem（不再"打印了就算报过"）。
4. **`Get-Process` 精确错误 ID**：删除 `catch [ProcessCommandException]` 整类捕获与 `-like '*Cannot find a process*'` 英文字符串匹配（父 3 处、子 1 处，实测残留 0）。改为只认
   `$_.FullyQualifiedErrorId -eq 'NoProcessFoundForGivenId,Microsoft.PowerShell.Commands.GetProcessCommand'`，其余探测错误一律 BLOCKED/记 problem。内存实测该 FQID 与真实 `Get-Process -Id <不存在>` 的 `FullyQualifiedErrorId` **完全一致**。
5. **重定向 EOF 真证据**：`Start-Process -RedirectStandardOutput` + 瞬时 `FileShare::None` 打开**不能**证明泵已到 EOF。子 runner 改用 .NET `Diagnostics.Process`（`RedirectStandardOutput/Error`），在 `Start()` **之前**就把记录放进 `children.json`，`Start()` 后立刻写 pid 并落盘；drain 由 `ReadToEndAsync` 两个任务在**有界窗口**内 `Task.WaitAll` 完成来证明（未完成即 `drained=false` → BLOCKED），随后把捕获文本写入 `*.out.log`/`*.err.log`。`Start-Process` 残留计数 0。
6. **三保障各自独立**：身份 fence、子状态与清理、轻量回执三段各有自己的 try/catch 与 finally 入口；任一失败都不会跳过另外两段，且任一失败都不为绿。
7. **传递闭包未完成（如实声明）**：Plugin `.cctor` 只做到第一层直接调用（AccessTools/Type 反射、泛型容器、`IntPtr.op_Explicit`、`Color/Color32` 结构体），**没有**做到闭合集；本轮**未**实现"按真实源跨度抽取路由成员 + 显式 throw 原生边界的普通 CLR 适配夹具"。该边界保持"未触达"声明，未用第一层结果冒充执行全 DLL。

- 本轮身份：父 `tests/test_authored_audio_review.ps1` 46,283 B / 791 行
  `17E0B9886DA94FB3A320477EB327481E20061FB7ADA46E695D6F8D1C0D07DDF2`（`parseErrors=0`，diff 425+/21−）；
  子 `tests/test_authored_audio_world_route.ps1` 11,623 B / 209 行
  `A644633FBAF8781C64CC92894D9C4221FDFE5A0F0CA9054D4BB50970BA4718FE`（`parseErrors=0`，diff 202+/40−）。
- 自检入口（零文件纯内存，可一条命令跑）：`empty-array json='[]'`/`bytes=2`/`readbackCount=0`；FQID 实测匹配 `True`；坏记录门产出 5 条（`not-terminal`/`timed-out`/`drain-unproven`/`gone-unconfirmed`/`start-unreadable`），好记录门产出 0 条。
- 仍未跑任何测试（0 Temp 夹具、0 exe）；`src`/Protocol/shared/旧产物/正式插件未动。

### 24.8 选定路线：真实源跨度抽取 + 显式 throw 的原生边界适配（静态，0 文件自检）

**放弃**"Plugin `.cctor` 传递闭包"路线（它只证明第一层、且要求执行全 DLL）；**采用**原任务里就摆好的第二条：按真实源跨度抽取路由成员，外部边界一律显式 throw。

- 新库 `tests/extract_authored_audio_route.ps1`（可 dot-source 的纯文本函数库，**不编译、不 `Assembly.LoadFrom`、不执行 Unity/Wwise 方法体**）：
  - `New-RouteAdapter`：按成员名 + 大括号配对从冻结源抽取**逐字跨度**，记录源文件、行区间、跨度 SHA256、生成偏移与长度；把跨度引用的每个 `const` 从其**真实声明**逐字取回；其余依赖若能在真实源里找到签名，就保留**真实签名**并把方法体换成 `throw RouteBoundary.Touched(...)`，找不到签名的（框架静态类）如实列入边界清单。
  - 生成本次自检：`spans=14 consts=42 boundary=79 bytes=59903`，其中 `STUBS 50`（真实签名 + 显式 throw）、`BOUNDARY-NO-SIGNATURE 29`（`BitConverter.*`/`Text.*`/`Guid.Length` 等框架调用，不是替身）。
  - 抽取成员（源行区间 / 跨度 SHA 前 16 / 生成偏移+长度）：`Encode` 38-65 `0DC94A3D03F7B620` @293+1928；`TryRead` 69-103 `9D95CDED1F6908FD` @2221+2483；`Validate` 104-105 `013642ED1F028B94` @4704+148；`ValidEvent` 32-37 `E73F9A239D069D1F` @4852+359；`IsDelivery` 25 `F7F202825277BC93` @5211+121；`Finite` 24 `33BAACFD474B3A89` @5332+118；`Equal` 106-111 `B7E76CE192240967` @5450+285；`TryGet` 119-129 `94CD927CCAA0097A` @5799+501；`IsLossTolerant` 147-152 `AE50807776656EB8` @6300+293；`LaneOf` 61-72 `EF4596D3F4618101` @6593+614；`LiveChannelFor` 79-115 `60E9E30A5AF3DEF3` @7207+2076；`IsWorldPayload` 313-431 `FD04C7C7C0CFEA51` @9339+9459；`IsCompleteWorldEnvelope` 443-455 `066835B3FE24283F` @18798+867；`IsCompletePacket` 5364-5748 `7C3AA676CABAEB04` @19665+26868。
  - **不用布尔替身**：夹具里跑的是上述成员的**逐字源码**，不是重写的等价布尔；路由与编解码语义都由真实成员决定。
- **两码事分开验**：音频 decoder 的拒绝（`TryRead`/`Validate`/`ValidEvent` 的完整性契约）与 dispatcher 的真实约定（`IsCompletePacket` 对 0x13 家族按其**自身**完整包形状判定）分开断言；合法 0x13 其他 family 包**不再**当通用 dispatcher 负例。
- 自检（零文件、纯内存）：`ROUTE_ADAPTER_SELFCHECK ok=True spans=14 consts=42 boundary=79 bytes=59903 problems=0`；对每个跨度做了"生成切片 ↔ 源跨度逐行相等"校验；并断言生成文本中**没有** `Assembly.LoadFrom(...)`/`Assembly.Load(...)`。入口：`tests\extract_authored_audio_route.ps1 -SelfCheck -Detail -SourceRoot <repo>`。
- 已接线（本次静态，未跑）：子 runner 在编译前 dot-source 该库、生成 `route-adapter/RouteAdapter.generated.cs` + `route-adapter.manifest.json`，把 `adapter{generated,spans,consts,boundary,bytes,manifestSha256,problem}` 写进子回执，并把"未生成/生成失败"纳入 `$blocked`（非 0 退出）。
- 身份：`tests/extract_authored_audio_route.ps1` 14,715 B / 247 行 `0D4230E3CC575B5B5832DEB4106C0C3AE7E9EC5D2CB65A6E96E5B5AAF2391047`（`parseErrors=0`，新增未跟踪）；`tests/test_authored_audio_world_route.ps1` 13,722 B / 241 行 `9CD722FEB3F5455F4074408F2DBF3E4979E54CBA49ADC2C0EB31E0E82431E590`（`parseErrors=0`，diff 234+/40−）；`tests/test_authored_audio_review.ps1` 未动（46,283 B `17E0B988…`）。
- 边界（如实）：本轮**未编译、未跑套件、未清旧产物**；生成适配器的**编译可行性尚未验证**（留待放行后随批跑）；`boundary` 里 29 条无签名条目是框架调用而非替身；原生/听感仍未验。

### 24.9 AST 选取 + 字节精确跨度（静态，仍不执行）

- **成员选取改用仓库现成 Roslyn AST**（`tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis{,.CSharp}.dll`，`Add-Type -Path` + `CSharpSyntaxTree.ParseText`）：按 **真实包含类型**（沿祖先找到 `TypeDeclarationSyntax` 的标识符）+ **方法签名参数个数** 选 `MethodDeclarationSyntax`，匹配数 ≠ 1 一律 throw（重名歧义拒绝）。**删除了手写逐字符括号匹配**。
- **字节精确**：跨度直接 `Text.Substring(node.Span.Start, node.Span.Length)`；生成文本**不再加缩进**，按 `generatedOffset/generatedLength` 取出的切片必须与源文件 `sourceStartOffset/sourceLength` 切片 `[StringComparison]::Ordinal` 完全相等（**不再 Trim 归一化**），并复算切片 SHA 与记录值一致、长度一致、AST 签名非空。
- 自检实测：`ROUTE_ADAPTER_SELFCHECK ok=True spans=14 consts=42 boundary=79 bytes=53845 problems=0`（字节数由 59,903 降到 53,845 正是去掉缩进的证据）。跨度 SHA 也随之更正为 AST 节点本身（例：`Encode` `83C9983DE74DC24F`、`TryRead` `2E293F2793AEC1EB`、`IsCompletePacket` `7EA674A308CF5A55`、`IsWorldPayload` `F75BD56AB98E0895`、`IsCompleteWorldEnvelope` `572BCF86EE0F4460`）。
- 库身份：`tests/extract_authored_audio_route.ps1` 17,642 B `4D7F97F6F9AD1E8937E39249F0F3B5AB8F193D899F7614ED4C0D8528BA20362C`（`parseErrors=0`）。
- **尚未接线（下一件，仍不执行）**：子 runner 的 csc 仍只编译 `AuthoredAudioWorldRouteTests.cs`（`:169-170`）、仍把 `$Candidate` 与 `EtG_Data/Managed`、`BepInEx/core` 一起塞给夹具（`:177`），而夹具 `:24`/`:98` 仍 `Assembly.LoadFrom(args[0])` ⇒ 这条路径**仍会踩到未证过的 `Plugin.cctor`**。必须改成：csc 同时编译 `RouteAdapter.generated.cs`，夹具改直接调用抽取成员、**删除 `Assembly.LoadFrom`**，参数与引用清单随之收敛；在此之前**不得**声称该路径不加载插件。

### 24.10 生成器收敛：合并同名容器 + 不重复 stub（静态，仍不执行）

- **同名 class 合并**：consts 容器与 stub 容器改为**一趟并集**（`consts.types ∪ stubs.types`，每类型只出一个 `internal static class`）。实测 `classes=41 unique=41 duplicates=0`。
- **真实成员不重复 stub**：抽取到的 `(containingType, member)` 集合先登记，解析阶段直接跳过 ⇒ 不再给已逐字抽取的成员再造签名 stub。实测 `stubs=49 spans=14 real-members-restubbed=0`（`AuthoredAudioDeliveryWire.Validate` 的重复 stub 已消失），边界计数随之 79 → 78。
- 自检：`ROUTE_ADAPTER_SELFCHECK ok=True spans=14 consts=42 boundary=78 bytes=52121 problems=0`。
- 库身份：`tests/extract_authored_audio_route.ps1` 17,798 B `9607FC7191EBB9849BF93CF75E3D73F5879A703C90883F94C06BB874666B7AA1`（`parseErrors=0`）。
- 依赖清单（完整，生成时随 manifest 输出）：42 条 const 逐字取自真实声明；49 条保留真实签名 + `throw RouteBoundary.Touched(...)`；78 条边界里 29 条无签名（`BitConverter.*`/`Text.*`/`Guid.Length`/`Name.Length`/`Table.Length`/`DeliveryKind.*`/`ChannelId.*` 等框架或枚举调用，**不是替身**）。
- **仍未接的实接线（三刀，下一件）**：①子 csc 加入 `route-adapter/RouteAdapter.generated.cs`（当前 `:169-170` 只有测试源）；②夹具删除 `Assembly.LoadFrom(args[0])`（`:24`/`:98`）并改为直接调用抽取成员，不再需要 `$Candidate`/`Managed`/`BepInEx/core` 三个运行参数（当前 `:177`）；③父 route 参数与冻结输入合同同步收敛（`-Candidate` 退化为仅身份记录，引用清单只保留编译所需）。**在接完前，不声称该路径不加载插件。**

## 25. H4 源绑定离线任务：主审独立最终验收（2026-10-13 归档）

### 25.1 正式结果（主审独立执行，非本人复述为自跑）
- 冻结后真实生成体 -> child 原 projection -> 完整 entryRow 消费者：**8 控全部符合**；307 输入、301 src 集合稳定。
- 正常 route **第二轮**：2026-10-13 **21:14:37 至 21:17:22**，**exit 0**，`SUMMARY checks=90 failures=0 nativeUnityExecution=false`。
- 三个 span：`validatedCount=3` / `validated=true`；333 条围栏记录、319 个唯一路径事后复哈希稳定。

### 25.2 回执与清理
- 新回执：`local/issue13-audio-20261013/route-e6ade6bc7ac34c0f83ec3f70053abe15.json`，**390,493 B**，SHA256 `EDF43CC94C87F42A76FD73F3A5E01F8B4F0F27FAFAC87AE6F3896E056EA260F9`。
- 夹具 `%TEMP%\i13-review-cc48aa1a81fd49acb3af706565259e6e`：**8,653,145 B -> 0**，`verified`/`removed`；主审独立探测 `TestPath=false`；child 侧 parent 23260 / csc 33296 / fixture 16696 均已终止。
- 旧 90/3 失败回执（391,575 B）**保留**；两轮回执合计 **782,068 B**；旧 receipt / candidate / BLOCKED 项未动。

### 25.3 过程实况（不回写成通过）
- 首次联调：8 控符合，但 **A 并发下两源漂移导致 exit 1**；冻结复验后才通过。旧失败记录保持原样，不作为通过。

### 25.4 本轮最终四输入身份（冻结）
- `tests/test_authored_audio_review.ps1` 81,648 B `5118975761CC5338BA7E9E5DC605D195B800C294C4D4CF31CDD9AF8732D9B074`
- `tests/test_authored_audio_world_route.ps1` 19,377 B `FBEB2F76B286C26A0D752F307F8C11E52F487301695A90EFE65FF1887BE5A528`
- `tests/extract_authored_audio_route.ps1` 60,956 B `8FF6C7C4AD28EAD7D04F5DB85A85AF9CEAA8CA35836835FF0FCA99E1303D2EBE`
- `tests/AuthoredAudioWorldRouteTests.cs` 16,915 B `15935704848ADDC5F6E9699F9438E4D1190C5D6EBC53ADF1495A5F61F32D5781`

### 25.5 未覆盖边界（如实）
- 全程离线普通 CLR：**无 Unity / Wwise 原生 body、无 EtG 启动、无部署、无网络时序**；真实听感未验。
- 本件未执行主审套件，未以其结果自称自跑；产品 7 SUT / 旧 receipt / candidate 未改。
- `worker_done outcome=succeeded` **仅指 H4 源绑定离线任务**，不关 #13、不关 Goal；未 commit、未 push。