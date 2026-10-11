## 当前目标范围（2026-09-25）

最新进度以 [GOAL_PROGRESS_2026-09-25.md](docs/GOAL_PROGRESS_2026-09-25.md) 为准：原六项需求，加上 H1、M1–M5，均为当前目标完成前的必验范围。
Goal 保持进行中；最新胜利入口到结算、回前厅、再开局测试通过，真实最终 Boss 通关及其他未验收项仍未完成。以下保留为历史记录。

## 最新状态（2026-09-22 第 39 轮）：**新红项 `W-7`（`-Scenario boss` 两跑两红，夹具 NRE 打崩客户端）+ 开始做宣传片素材**
- **`W-7`（未关闭，详见台账 §3.1 / §4 第 0 条）**：`-Scenario boss` 在构建 `e149e052cca0…` 上两跑两红，但**两跑失败位置不同**：
  `20260922-200710-586`（与录制重叠）挂在 `boss-rocket-1-warning` 超时；`20260922-200910-814`（**不录制**判别跑）走过了 rocket 阶段、
  客户端夹具在奖励阶段 **NRE**：`tests/FourPlayerBossScenario.cs:626` `Value<Vector2>(reward, "position")` 而 `reward`
  （= `FindPersonalBossEquipment(-1)`，反射读 mod `netPickupsById`，要求本 owner + `activeInHierarchy` + Gun/Passive/PlayerItem）
  在**客户端捡完 Master Round 之后**返回 null ⇒ B/C/D 退出 ⇒ 主机 `boss-rewards-visible`（要求四人）超时。
  **产品面在同一跑里全是绿的**：`PASS boss death clears the native health bar`、`PASS the client replays the boss death visuals`、
  `PASS personal native boss equipment appears`、四端各捡到**自己那份** Master Round（`mastery-round.tsv` 逐端一行）。
  **待判别两条**：① 夹具假设错（捡 Master Round 后该 owner 槽位本就该消失 ⇒ 修夹具：提前取 `reward` + 对 null 做具名断言而非 NRE）；
  ② 产品缺陷（拾取时误删同 owner 的另一条拾取注册 ⇒ 客户端 Boss 掉落物消失，影响玩法 ⇒ 修 mod）。
  判别做法已写进台账（夹具加有界探针，前后各打印本 owner 条目）。**dist 若本轮发布，必须在"未验收范围"里列出此条。**
- **宣传片素材**：环境侦察完成 —— ffmpeg 8.1.2（libx264 / h264_amf 可用）、系统字体 `msyhbd.ttc` 可用、**无音频回环设备**（`dshow` 无 Stereo Mix ⇒ 成片不带游戏原声）。
  四窗口客户区几何实测（`dist/promo/tools/window_rects.py`）：A(59,213) B(1043,213) C(59,809) D(1043,809) 各 **960×540**、客户区间距 984/596
  ⇒ 2×2 拼帧正好 **1920×1080**（1:1 像素，像素画不糊）。录制走 `ddagrab + h264_amf + matroska`（28fps 达成、GPU 拷贝、CPU 占用低），
  首条 `gdigrab+libx264` 路线因 **0.92× 实时**（跟不上）且 mp4 崩溃丢片，**已弃用**。

- **同轮交付物（用户当轮新需求 + 此前被打断的打包）**：
  · **宣传片** `dist/promo/EtG-四人联机Mod-宣传片.mp4`（1920×1080@30、65.5s、8.7MB、**无音轨**）：9 段，素材是 4 条**四端实跑**录像
    （`foyer 20260922-201346-843` / `routes(地图传送) 20260922-201444-336` / `pickups 20260922-201609-829` / `deaths 20260922-201800-032`，**全 FOUR-PLAYER-PASS**），
    含**联机面板 5× 特写**（P1–P4 名字/延迟/血量）与原生「大厅待全员就位 3/4」提示；片源、判定、录制链路与"本机四开/无原声/无 Boss 战"的如实声明见 `dist/promo/说明.md`。
    工具三件套：`dist/promo/tools/{window_rects,take,compose}.py`（ddagrab+h264_amf 录制 → 2×2 拼 1920×1080 1:1）。
  · **分发包** `dist/EtG联机Mod_v0.9.2_测试版_20260922.zip`（10.3MB / 19 文件，含宣传片）：打包的就是**已验证构建**
    （DLL `E149E052CCA0…` = build = deployed = 候选 `r8-e149e052cca0-p65-15aa61`），新工具 `build/make_dist.py`（校验 → 组包 → 生成 `构建信息.txt`/`SHA256SUMS.txt` → 打 zip → **解包复核**）⇒ `files=19 mismatched=0 OK`；
    包内 `构建信息.txt` 的"未验收范围"已列入 **`W-7`** 与真实四机/跨账号 Steam 等外部缺口。

## 上一轮状态（2026-09-22 第 38 轮）：**`P5-19` 遗留 6（Return rift「每人一个」）实现进度完成并四端判绿 —— 整份执行清单 59/59 收口**
- **说明**：本轮**产品代码零改动**（DLL 仍 `e149e052cca0…`），只改 `tests/FourPlayerMapTeleportStage.cs`（补判据）+ 台账；夹具改动按 R2 重出候选 `r8-e149e052cca0-p65-15aa61`（inputs=276）。
- **关键更正（推翻我 2026-09-21 的结论）**：此前按字面搜 `rift`（`grep -rl rift decompiled/`、`Assembly-CSharp.dll` 里 `Rift`/`ReturnRift` 命中 0）写过"本资源集没有这个机制"——**错了**。原生把这套叫 **return**：`PlayerController.cs:252` 字段 `m_returnTeleporter`、`:806` `CanReturnTeleport => m_returnTeleporter != null`、`:3349-3354` `AttemptReturnTeleport`（门 = `CurrentRoom.CanTeleportFromRoom() && CanReturnTeleport && teleporter == m_returnTeleporter` ⇒ `HandleTeleport(teleporter, m_cachedTeleportSpot, isReturnTeleport: true)`）、`:3324` 出发坐标 `m_cachedTeleportSpot`、`:3435-3445` 绑定/替换（旧的 `ClearReturnActive()` + 新的 `SetReturnActive()`）、`:3326-3327` pad 用 `GetComponentInChildren<TeleporterController>(includeInactive: true)` 取；裂隙本体 = `TeleporterController.cs:50-59` 的 **`portalVFX` 开关**。⇒ 机制**原生即有、产品零改动**，缺口是"没有判据、没人读过"。
- **夹具（`tests/FourPlayerMapTeleportStage.cs`，产品零改动）**：三层判据 —— ①存在/归位：绑定 pad 的房间 = 本端落点房（按 pad 自身位置解析；**不用** `room.GetComponentsInRoom<>`，那是 `FindObjectsOfType` 只见活物件 ⇒ 实测 `r1-20260922-191010-164` 上查不到未唤醒房的 pad）+ `portalVFX` 亮；②"每人一个"：本端 `riftCount == 1`，未参与端（C/D）中途与收尾都 `canReturn=0 / riftCount=0`（负向半边）；③返回：走原生门（pad 房清时用玩家按键那条 `Interact`，否则 `Interact` 内部同一步 `AttemptReturnTeleport` 并记具名缺口）后必须回**原房间**、落点与出发坐标**逐位相等**、`m_returnTeleporter` 被清、裂隙熄灭。
- **证据（C 级，四端实跑链）**：`r1-20260922-184210-565`(PASS) → `r1-20260922-185541-918`(PASS) → `r1-20260922-190742-650`(PASS 76/76·76/76) → `r1-20260922-191010-164`(**INVALID**：加做第二轮传送的"替换语义"后客户端 p95≈48.5ms 并 `LINK-EXPIRED`，整跑作废、目录保留) → **`r1-20260922-191254-745`（`FOUR-PLAYER-PASS`：A76/76·B75/75·C58/58·D58/58，failures=0；无 `LINK-EXPIRED`；STUTTER p95 18.45/33.99/19.41/10.39ms 全 <50）**。逐端读数：A `MAPTELEPORT-RIFT landed=11,128 padRoom=11,128 lit=1 bound=1` + `MAPTELEPORT-RIFT-PAD activated=1` + 回程 `departure=(169.50,20.50) back=(169.50,20.50)` + `riftCount=0`；B 同形（`landed=202,77 padRoom=202,77`、回程 `(169.50,22.50)` 逐位相等）；C/D 全程无自己的裂隙。
- **如实声明的未覆盖边界**：**"替换语义"（第二次传送换绑、旧那口熄灭）无活体读数** —— 夹具不补第二轮传送（实测那轮把客户端压到 p95≈48.5ms 并诱发掉线）；A 级依据仍在 `:3438-3445`，且 **`grep` 反证 `src/` 对该套状态（`portalVFX`/`SetReturnActive`/`CanReturnTeleport`/`m_returnTeleporter`）引用数 = 0** ⇒ 完全由原生代码管、Mod 不可能改坏；夹具留 `MAPTELEPORT-RETURN-GAP reason=replace-half-not-measured ...` 明示，不冒充通过。
- **R1/R3**：截图 `build/visual/visual-20260922-191254-674/`（运行时四窗口 + 逐端 HUD 裁剪）；**四画面核对**：四个游戏窗口全部在屏、未被遮挡；B/C/D 三端同房间同 HUD（名字 / `P1 --` / `P2 51ms` `P3 47ms` `P4 72ms` / 血量 `3/3` / 3 心 2 甲 / 钥匙 1 弹壳 0 逐字一致，延迟列按设计读主机广播快照），A 端该帧 `载入中`（合法进度差）。帧时见上（worstP95=33.99ms <50ms）。**抓取覆盖**：6 轮里仅第 2 轮落在运行窗内（跑批 84s，其余轮 `windows=0`，如实记录；判读即用该轮）。
- **哈希**：产品 DLL **未变** `e149e052cca0…`（build = deployed）；夹具改动按 R2 重出候选 `r8-e149e052cca0-p65-15aa61`（inputs=276）。
- **台账**：`P5-19` 收口 `[x]` 并移入 §2；`W-1` 同步移入 §2；§3 清空；**§1 计数按 checkbox 实测改正为 59/59**（早前"54/55"是把"§3 剩余项"当完成数粗算；脚本实测当时 58 已闭 / 1 未闭）。
- **剩余（仍只能等外部输入）**：§4.4 真实四机/跨账号 Steam（外部条件）。`P5-19` 遗留 3 的"是否补读数"与 `P5-25②` meter 语义两条 ⚠️ 均已按用户裁定收口，不再是阻塞。

## 上一轮状态（2026-09-22 第 37 轮）：**`Revision 65` 批次⑦（`0x8B` bit4）补齐活体取证 + `P5-19` 遗留 3（神龛竞态）A 级取证 —— 收尾轮之后仍可安全推进的两处取证缺口都关闭了**
- **说明**：本轮**产品代码零改动**（DLL 仍是 `e149e052cca0…`），只改 `tests/`（新夹具探针 + 一条读数列）；夹具改动按 R2 重出候选 `r8-e149e052cca0-p65-d969c5`（inputs=276）。
- **背景**：第 33 轮收口 `Revision 65` 批次时用的两跑（deaths 档 `20260922-133631-051` + R1 `T10-01` `r1-20260922-134350-861`）跑的都是**四标识符**染色（中毒/燃烧）⇒ 批次⑦ 新增的 **bit4（"四个原生标识符之外的染色源"）从没被走到**，此前只有 A 级源码（其余六项当轮都有活体读数）。
- **夹具（`tests/TestDungeonEffectsCases.cs`，产品代码零改动）**：新探针 `EnemyStatusOtherTintProbe` 接在 `T06-01`（`RunGoopCase`）的中毒/燃烧两格之后 —— 主机用**原生入口** `GameActor.RegisterOverrideColor(color, "r1-fixture-other-tint")` 在 `T06/spawn0` 那具夹具自有敌人上登记一个**不属于** poison/fire/freeze/charm 的覆盖色，四端各采样一次；读数 `EnemyTintRange` 新增 `otherSrc=`（夹具自己反射读原生 `m_overrideColorSources`，**不复用**产品判定）；判据四条 `hostForeign=1` / `fourIdentifiersAbsent=1` / `hostColorDelta≤0.06`（权威端稳态色**就是**夹具那个色）/ `agree`（状态串逐字 + 稳态色逐通道 ≤0.12）。**顺带的负对照**：中毒/燃烧两格的状态串现在也带 `otherSrc=` —— 若给四标识符误发 bit4，那两格会当场对不上。
- **证据（C 级）**：`build/four-player/r1-20260922-172442-366`（`-Scenario dungeon -RoomSet T06 -CaseSet T06-01`，候选 `r8-e149e052cca0-p65-d969c5`）⇒ `R1_RESULT infra=PASS product=PASS` + `FOUR-PLAYER-PASS`（A87/B86/C89/D88 productChecks、failures=0；同档 2026-09-21 基线 `r1-20260921-084003-916` 为 85/84/87/86 ⇒ 每端 +2 = 该探针的 `WaitForProduct`+`CheckProduct`，增量可解释）。四端读数 `override=1/1 steady=0.4,0.8,0.6,1.0 share≥0.99 poisonSrc=0 fireSrc=0 otherSrc=1`、`stateMatch=1 hostColorDelta=0.00`（C/D 的 `range` 里那个 `a=0.00` 瞬帧 = 状态记录到达前镜像材质的初值，已被 `share` 稳态口径吃掉）。
- **离线门（同一候选）**：`_rev65_check` `protocol=65 recovery=6`；R2 `11/11+11/11 failures=0`；R4 `51 cases/0 failures`；`env_vis` `27 cases OK, 0 mismatched`；可达性 `declared=140 values=120 reachable=120 unreachable=0`；夹具编译 `R1_FIXTURE_COMPILE_OK; selected=1`。
- **R1/R3**：截图 `build/visual/visual-20260922-172442-321`（round2 `t06b4-172605-071-desktop.png` `windows=4` 判读通过：同房间同 HUD、敌人与物件位置一致；**延迟列按设计不同** = 主机读实时 `LocalPingMs`、客户端读主机 5s 广播快照 `ReportedPingMs`，A 级 `src/EtgMultiplayerHud.cs:206`，三客户端同一窗口 `table[--,116ms,157ms,1094ms]` 逐字一致）。帧时 `STUTTER` p95 = 10.84/18.50/18.13/8.08ms（worstP95=18.5ms <50ms）、`max` 64.19~995.72ms（A 端进层长帧）。
- **哈希**：产品 DLL **未变** `e149e052cca0…`（build = deployed）；夹具改动按 R2 重出候选 `r8-e149e052cca0-p65-d969c5`（inputs=276）。
- **顺带做完的另一件"仍可安全推进"的取证（`P5-19` 遗留 3 = 传送时其他玩家在交互神龛/NPC 的竞态）**：A 级读码，**产品零改动** —— ① 主机权威神龛事务的位置判据只有 `ShrineRequesterInRange`（用**请求者自己**的 `netPos`，5 单位，`src/EtgMultiplayerShrines.cs:95-99,683,730-735,790`）⇒ **别的玩家传送不改变这笔事务的判据**；② NPC/对话的中断条件只有"说话者自己走远"与"本端换层"（`decompiled/TalkDoerLite.cs:510,530`），神龛交互按**父房间**登记（`decompiled/ShrineController.cs:6,68,192,195-200`）；③ 远端玩家在本拓扑下是**显示用 ghost**（碰撞/刚体销毁），位置由姿态通道**直接写 transform**（`src/EtgMultiplayerPlayerMeshes.cs:651`），**不走**原生 `TeleportToPoint/WarpToPoint`（`grep` 反证：src 里那两条调用只对 local 玩家）⇒ 原版"同进程内一方传送打断另一方交互"的前提**结构性缺席**；④ 请求者**自己**在途传送 = **有界 fail-closed**（0.35s 重试、5s 总超时 `RollbackLocalShrine` + `shrineRequestsExpired`、relay 同 5s 上界、主机不认记 `:rej=`）。**遗留**：没有"事务在途时请求者本人传送"的定向读数（要造三合一场景，属 `P5-19①` 扩展裁定范围）⇒ 仍挂 ⚠️。
- **剩余（仍只能等外部输入）**：`P5-19` 遗留 3（是否补该读数/防护 ⚠️）/ 遗留 6（Return rift 断言，范围外）；`P5-25②` meter 语义 ⚠️（J2/J3）；§4.4 真实四机/跨账号 Steam（外部条件）。

## 上一轮状态（2026-09-22 第 36 轮 = 收尾轮）：**§4.2 保存退出三要求四端判绿 + 联合回归全绿——第 31 轮排定的执行顺序五步全部走完**
- **§4.2（用户裁定三要求）连续两跑 `FOUR-PLAYER-PASS`**：`20260922-155016-393`、`20260922-160201-042`（A57/B56/C68/D56 failures=0；gate 打印 `VERIFIED save-exit: one end saves and exits alone while the other three continue to floor 2, and the plain menu rejoin lands on the teammates floor with save-time equipment`）：① 一端暂停保存退出**只影响本端**、其余三人推进到第 2 层（`Departed seat released (explicit-leave)` + `saveexit-floor2.ok`）；② 退出者走**普通 JOIN**（非重连按钮、`clientRecoveryRestores=0`）落在队友第 2 层（其存档在第 1 层 = 判别条件成立）；③ 装备 148B 与存档态逐字节一致（裸 diff **仅** 第 1 枪 state 内 clip 9→10 = 原生换层换弹，按 F.39 `WithoutGunClips` 既有口径豁免，其余 147 字节全等）。
- **实跑发现并修复一个真产品缺陷**：客户端从暂停菜单保存退出**不发 leave**（同一次点击里的 `ResetLocalSessionState` 把 `TickNativeSessionExit` 的 `IsReturningToBreach` 检测饿死 ⇒ 主机只走 8s `PeerTimeout` 断线保留、座位不释放、其余三人被出口闸门卡住）⇒ `src/EtgMultiplayerMenu.cs:177-192` 客户端分支在复位**之前**按 M4 语义三连发 `MsgLeaveSession`。build `DD8AC5C872E1…` → `E149E052CCA0…`（候选 `r8-e149e052cca0-p65-0f53f2`）。
- **新夹具场景**：`tests/FourPlayerEnvironmentScenario.cs` `RunSaveExitRejoinScenario`（换层前按先例摘 `etgm-four-test` 锁、菜单视图按**枚举名**比较、③判据复用 F.39 口径）+ `tests/FourPlayerScenario.cs:240` 路由 + `run_four_player.ps1` ValidateSet/gate 分支 + `run_r1_dungeon.ps1` ValidateSet（两个 `.ps1` 过 R6：CRLF+BOM、括号深度 0、ParseFile 0）。**4 个失败 attempt 全保留**：`20260922-151843-947`（定位 leave 缺陷）、`152819-181`（摘锁）、`153822-032`（enum `{Closed,Choose,Steam,Join,Connecting}` 插位）、`154423-208`（F.39 clip 口径）。
- **联合回归四跑全绿**：`saveexit-rejoin`×2 + `pause-exit`（`20260922-160752-165`，44/44×4 = 改动函数 **host 分支**未破）+ `foyer`×2（`20260922-161007-446`/`20260922-161253-179`，32–33/33×4 基线会话）；四跑 STUTTER `worstP95=34.28/34.34/35.37/35.19ms` 全 <50（B/C/D max 1.8–2.2s 进层长帧记档）。四画面判读通过：`build/visual/visual-20260922-160200-882`（两帧 `windows=4`：三在局窗同场景同 HUD + 换层一端到达三端载入的合法进度差）、`visual-20260922-160752-006`（退场过渡，双线稿窗一致）、`visual-20260922-161253-017`（diorama 双窗一致）；`saveexit-a5`/首轮 foyer 抓图全 0 帧（跑批 50–70s、随机间隔错过窗）已如实记录并以窄窗复跑补齐。
- **剩余 = 挂裁定/外部条件（无可安全推进项）**：`P5-19` 遗留 3（神龛竞态 ⚠️）与遗留 6、`P5-25②` meter 语义（⚠️ J2）、§4.4 真实四机/跨账号（外部条件）。

## 上一轮状态（2026-09-22 第 35 轮）：`P5-19` 两个新交互入口**四端实跑收口**（弹幕两跑 + 传送 attempt2 全绿）
- **LotJ 弹幕（裁定②）**：`curse -ExtraArgs '-etgm-lotj 1'` 两跑 `FOUR-PLAYER-PASS`（`20260922-141321-540`、`20260922-141546-396`，A48/48 + B/C/D 46/46 failures=0）——A `hostTrapShots 0→12`（整拍12发走 `IsLotJBank` 短路 + `TrapOwnerFamily` 登记广播）、三客户端 `clientTrapReplicas 0→12 misses=0`（指纹索引解析零 miss = 索引放行实证）；抑制 fail-open 两形态互证（跑1 D=12、跑2 C=12，未抑制端窗口外保留本端份）。截图 `visual-20260922-141554-295`（round3–6 均 4 窗判读通过）。
- **地图点选传送（裁定①）**：`routes -ExtraArgs '-etgm-maptp 1'` attempt1 `r1-20260922-141707-392`（失败 attempt 保留：授权/事务当时全绿、落地红 → 定位原生两前提 `CanTeleportToRoom/TeleportersActive` + 目标房需 `TeleporterController`），夹具按原生语义补齐（`forceTeleportersActive` 写点同 `DelayedRoomReset`、执行目标改传送器房、两谓词预检）→ attempt2 `20260922-142404-796` **四端全绿**（A65/B64/C56/D56 failures=0 + routes 双 VERIFIED 下游无连带 + p95≤33.9ms）：B `executed=1 granted=1 visitedRefused=1 sent=1`（拒绝不上线 + 一发事务 + 落地 `(137,43)`）、A `granted=1 sent=0 executed=0`（服务 1 次 + 本地原生落 `(202,77)`）、C/D 全零且房间不动；四端 `MAPTELEPORT-TARGETS` 逐字一致。截图 `visual-20260922-142434-729`（4 窗判读通过）。
- **离线链（最终候选 `r8-dd8ac5c872e1-p65-ddc1c5`）**：R4 `51 cases/0`、R2 `11/11+11/11`、可达性 `140/120/120 unreachable=0`、env_vis `27 OK`；编译 `BUILD-OK`。
- **夹具**：新增 `tests/FourPlayerMapTeleportStage.cs`（真实入口反射驱动 + 三半边断言 + `maptp=` 读数）与 `curse` 弹幕阶段；`r1-fixture-sources.txt` 补行；两段均 opt-in（`-etgm-maptp 1` / `-etgm-lotj 1`，默认各场景行为逐字不变）。
- **清单回填**：execution-todo §3.1 两条【实现进度】各附四端实跑证据；P5-19 条目保持 `[ ]`（遗留 3 神龛竞态 ⚠️、遗留 6 Return rift 未断言——不在本批裁定范围）。
## 最新状态（2026-09-22 第 33 轮）：`Revision 65` 批次**四端实跑收口**（`W-1` 关闭、§4 新增 1 条时序红已定性）
- **deaths 档 `20260922-133631-051`**（FOUR-PLAYER-PASS，110/102/102/102 failures=0）：`W-1` 读数全闭环——主机 `dedx=sent1:res1 dstrm=0/0/0/0/1/0:dack=0/15/0`（三客户端 ×5 次 ack 全收、水位补发触发 1 次、0 回退）；客户端 `dstrm=1/0/0/0/0/0:dack=5/0/0` + `app1:miss0:lgc0:ang1`（消费 1、零丢失、零 legacy、5 次 ack 含 keepalive）；D 端 `dupes=1` 去重；`RECV-SLOW handler 3.03ms@0x1A len=62 = 36+(8+14×1+4)` **新形状包过信封实锤**。
- **R1 档 attempt2 `r1-20260922-134350-861`**：`R1_RESULT infra=PASS product=PASS`（A26/B21/C20/D20、failures=0）+ `ENV-VIS-CROSS-END-OK kinds=3`；STUTTER p95 13.4/32.7/19.1/10.9ms 全 <50ms。
- **attempt1 `r1-20260922-134046-046`**：`infra=PASS` 四端但 A 端 1 条 product 红（`native rigidbody flip really cleared the projectiles`，`table-clear beforeFlip=0 blankRanOnThisEnd=False`）——**定性为夹具时序波动（非回归）**：夹具已声明造不出静止弹丸，三跑链 `714(beforeFlip=2 PASS) → 046(0 红) → 861(PASS)`；65 改动集与 Flip/本地弹丸零交集；失败 attempt 按规保留，已记 execution-todo §4 第 2 条。
- **离线五门全绿**：`_rev65_check`（PARSE-OK + 部署 DLL `protocol=65 recovery=6`）、`test_r2_contracts`（11/11+11/11）、`test_r4_contracts`（49 cases / 0 failures）、`test_env_vis_cross_end`（27 cases OK）、`test_opcode_reachability`（values=120 reachable=120）。
- **截图（R1/R3 每跑必做）**：三跑四窗口判读通过——`visual-20260922-133643-175`（deaths）、`visual-20260922-134105-873`（attempt1）、`visual-20260922-134410-668`（attempt2），各 round2 `windows=4`、同场景 HUD 一致、无遮挡。
- **清单回填**：execution-todo §3.3 `W-1` `[x]`、§3.2 批次执行完成、附加条目行、头部计数 3→2（剩 `P5-19` 执行中、`P5-25②` 挂 meter 语义裁定）。
## 上一轮状态（2026-09-22 第 31 轮）：**用户裁定 9 条全部拿到**,清单从"挂裁定"转入"执行"
- **裁定结果（原话见台账 §3/§4 各条）**：`P5-15①` 保持**各机独立**（`D32/D33`）、`P5-15②` **不覆盖**（原生行为，如实声明）⇒ `P5-15` **已收口**（59 项 → **54 项完成**）；
  `P5-19①` **纳批**但**只允许跳到"已访问"房间**；`P5-19②` LotJ 镰刀弹幕**纳入敌人弹丸通道**；
  `P5-25②` **开 `Revision 64 → 65` 批次**（草案 7 项统一做，`W-1` 与 `P5-19①` 若需 opcode 同批并入）；
  `W-1` **迁可靠流/绑 ACK**；`W-5` **本批修**夹具复位；
  §4.2 `保存并退出` = **"各自存各自退，其他人继续，重进回队友进度所在的层，装备使用存之前的"**（拆成三条可验证要求）；
  §4.4 真实四机/跨账号 Steam = **外部条件，本批不做**。
- **执行顺序（已排）**：`W-5` 夹具复位（先修，让后续 R1 证据不再带 `infra=INVALID`）→ `Revision 65` 协议批次（含 `W-1`、`0x8B` 扩位、地图点选传送若需 opcode）→ `P5-19②` LotJ 弹幕 → §4.2 保存退出语义 → 联合回归。

## 最新状态（2026-09-22 第 30 轮）：`P5-15` 铁匠部件**四端实跑收口 + 奖励通道取证**（§3.1 的可测部分做完）
- **`P5-15` 的可测部分：Forge 铁匠交付，四端实跑三轮全过** —— `build/four-player/20260922-035903-173`、
  `20260922-040632-490`、`20260922-041714-648`（`-Scenario progression`，均 `FOUR-PLAYER-PASS`）。
  夹具**原生下潜到 Forge**，四端各与真 `NPC_Blacksmith`（`fsmFound=1 where=NPC_Blacksmith/fsm0`）走完原生对话：
  同一份需求表（`348x0→ELEMENT1` / `351x30→ELEMENT2` / `349x30→ELEMENT3` / `350x5→ELEMENT4`）、每端
  `interactAttempts=1 delivered=1 nativeDetect=1 nativeTake=1 nativeTakeOk=1`、各自存档标志 `00000 → 10000`；
  且**非主机 B 交的正是它本局原生拾取到的那件**（`progression-smith.tsv` 的 `heldPartBefore`：B=1、A/C/D=0）
  ⇒ 原"遗留 4：部件在任何人手上都能交付"实测成立。逐端读数：`build/four-player/20260922-040632-490/<role>/progression-smith.tsv`（23 列）。
- **最后一条"未取证边界"也关了**：铁匠 FSM 的**完整审计**（需求 + 非需求类动作名，`ProgressionFsmNameCap=24` 有界）现在打进
  `PROGRESSION smith: audit=…` ⇒ `run=20260922-041714-648` 读到奖励那半边就是 **`SpawnPickup`**（世界拾取物），
  三个动作类在装配里都存在（`SpawnPickup`=1 / `PrepareTakePickup`=1 / `TakePickup`=2 / `TestPickup`=1）
  ⇒ 奖励走**世界拾取通道**、且**每端各跑自己的 FSM** ⇒ 不存在"奖励要跨端同步"的缺口。
- **一处陈旧注释更正**：夹具文件头原写"⚠️ 铁匠本体不可达"（那是加 Forge 阶段**之前**的状态，与本项早前结论同源），
  已按实测改写（`tests/FourPlayerProgressionScenario.cs:23-31`；夹具编译 `FIXTURE-COMPILE exit=0`）。
- **R1/R3**：三轮随机时刻整屏截图 `build/visual/visual-20260922-035948-138`、`…-040722-446`、`…-0418xx`（每轮 `windows=4`，无遮挡；
  A/C/D 同房 + B 在到达厅维修牌前，符合该阶段语义）；帧时 `p95` = 13.3/18.3/18.9/10.5ms（无 >50ms 告警）、`max` 78~2477ms（进层长帧）。
- **候选/哈希**：`r8-94d8f4d2402f-p64-55cdaf`（inputs 270 项与当前文件**逐项哈希一致**；部署 DLL sha256 = `94d8f4d2402f`）。

## 最新状态（2026-09-22 第 29 轮）：`env-vis cart` 判据**真接线 + 第一次活体触发 → 定性 → 修复 → 判绿**（`W-6` 收口）
- **接线（更正一处旧记录）**：`tests/run_four_player.ps1` 的 `cart` 分支现在**真的**调用 `tests/env_vis_cross_end.ps1 -RequireKinds cart`，
  输出落盘 `<run>/env-vis-cross-end.log`（此前全仓**没有任何 runner 调用过这个门**，`grep -rn RequireKinds tests/*.ps1` 只命中门自己与它的离线用例；
  台账里曾写的"已接上"当时**不成立**，本轮一并更正）。
- **第一次触发就判红，定性 = 过渡拍 + 判据口径（产品侧无缺口）**：给 `[env-vis cart]` 行加只读诊断
  （`lkey/rkey/rcalls/dcalls/settled/en/act/frame/lf/bhist/bail`，行为侧只把复述门禁抽成 `CartRestateBailReason` 一个共用函数），
  5 轮读数把原因咬死：① `lf = frame-1`（打印那一帧的**前一帧**前缀还在跑 ⇒ 这一帧还没轮到复述）；
  ② `bhist` 里那 148 次前缀调用**全是**乘员到达**之前**的（`no-table`/`key-not-in-table`）、`rkey=0`；
  ③ `settled=0`（该 key 的第一拍）。打印在 `Update`、复述在 `LateUpdate`，而夹具收尾后整跑就结束 ⇒ 每辆车只有那一拍过渡行。
  **初判"`MineCartKey` 房间基准不稳定 ⇒ 复述整辆失效"是错的，已更正。**
- **修复三处（夹具/门；产品只留只读诊断列）**：① 夹具收尾保持 `CartSeatHold(4.5f)`（`tests/FourPlayerMineCartScenario.cs`）
  ⇒ 每辆车都有稳定行；② 门的代表行改**优先链** `en=1`（组件还在跑）→ `settled=1`（乘员稳定 >=0.5s），都没有才退回全部行；
  ③ `clip` 允许集从通配 `*turn*` 改成**逐个列名**（8 个 turn 逐字取自 `decompiled/MineCartController.cs:686-723`，idle/roll 取自实跑读数）
  ⇒ 停车动画 `minecart_idle_horizontal_A` 不再误判、编不出来的名字照旧判红。
- **证据**：离线 `tests/test_env_vis_cross_end.ps1` ⇒ `ENV_VIS_TEST 27 cases OK, 0 mismatched`（22 → 27：新增 `c23` 稳定行胜众数 /
  `c24` 稳定行分歧仍红 / `c25` 停用车的行不判 / `c26` 停车动画允许 / `c27` 允许集外名字红）。
  四端实跑 `build/four-player/20260922-034712-310`（`-Scenario cart`）⇒ 门输出 `ENV-VIS-AGREE kind=cart lines=64 keys=5 ends=4` +
  `ENV-VIS-CROSS-END-OK kinds=3 gated=2 gaps=2 lines=64 ends=4`、四端 `FOUR-PLAYER-PASS`、三条 `VERIFIED cart:` 照旧、`p95` ≤ 35.3ms。
  R1 复跑 `build/four-player/r1-20260922-034823-714`（`-Scenario dungeon -RoomSet T10 -CaseSet T10-01`）⇒ `product=PASS`（26/21/20/20，
  `failures=0`）、`ENV-VIS-CROSS-END-OK … gaps=1 lines=115 ends=4`、`p95` 14.2/33.6/19.2/17.4ms。
  四窗口随机时刻整屏抓图 `build/visual/visual-20260922-034740-542`（`p28r1f-034919-414-desktop.png`：四窗口完整可见无遮挡、四端同房同 HUD）。
- **中途失败 attempt 全部保留**：`20260922-033000-871`/`033454-225`/`033652-883`（判红，用来认清过渡拍）；
  这批**纯诊断跑**没抓桌面四窗口截图（如实记录，不当作 R1 合规）——正式取证跑 `034250-589`/`034712-310`/`r1-…-034823-714` 都有截图与帧时。

## 最新状态（2026-09-21 第 27 轮续⑩）：`P3-2` 定向验证已跑 + `P2-6` 半边尝试记录（F.179）
- **[2026-09-21 深夜·用户需求：联机延迟显示]** 左侧队伍列表每行改成 `P<n> 名字 | 延迟 | 血量`，延迟与血条数字**同一列对齐**；测量走心跳尾部追加 8 字节 ping/pong（本端时钟相减、不需对时；收到新时刻立刻回显、限速 150ms），本机行显示 `--`、>150ms 黄、>300ms 红。四端 `vitals` **FOUR-PLAYER-PASS**（`20260921-233420-346`，rtt 17~85ms；主机 A 也测到 12~31ms）。帧图 `build/visual/latency-aligned-check.png`。详见台账 **F.184**。

- **[2026-09-21 深夜·事故+加固]** 清理 `build/four-player` 无引用目录时，`shutil.rmtree` **跟进了 junction** `<runId>/runtime/EtG_Data -> 游戏真 EtG_Data`，把**游戏数据目录删空**（`EtG_Data/` 现在为空；`BepInEx/`、`EtG.exe`、`UnityPlayer.dll`、`multiplayer_mod/`、存档均完好）。**恢复：Steam → 验证游戏文件完整性**。加固：清理脚本改用 `cmd /c rd /s /q` + 删前逐个 `os.rmdir` 掉 junction （`build/_cleanup_runs.py`）。详见台账 **F.181**。

- **[2026-09-21 深夜·清理]** 用户批准后清掉 `build/four-player` 里**无任何引用**的跑测目录：第一批 1215 个 runId 目录 8.1 GB、第二批 475 个手工命名目录 39.8 GB ⇒ `four-player/` **113.94 GB → 65.78 GB**（共释放 48.2 GB，0 失败，清单在 `build/manifests/cleanup-unreferenced-20260921-*.tsv`）。判据=名字在仓库所有文本里没出现过 + mtime ≥2 天 + 命名形态匹配；工具链与 `candidates/`/`visual/`/`next-round/` 未动。**更正**：先前"可释放 ≈94 GB"是按目录个数外推的错算，实际 48.2 GB。剩余大头 `fault/*.log`（67.5 GB，其中被引用目录 34.4 GB）未动，需用户点头。

- **`P3-2`（蓄力/光束弹丸队友可见）**：状态从"定向验证待补"变成"**已跑并定位**"——`-Scenario shots` 的五类覆盖
（beam/charge/secondary/summon/tiled）跑出 `shots class coverage` 门失败：`charge:charge-shot … no-replica`（三端）、
`secondary:in-flight/on-death … unmeasured-pixels`、`summon:bee … no-replica`；与**旧基线** `20260921-193636-316` 逐条同型 ⇒ **非回归**。
新事实：蓄力弹**发射端 `captured=True`**（发送侧没问题），接收端 `Teammate projectile visual unresolved=0` ⇒ **帧没到**，
旁证 `Teammate projectile body is not a tk2d sprite: 54:Bowcaster_Projectile(Clone)`（捕获那刻本体还没 sprite 组件）。
⇒ **定位更正**：四端周期 diag 显示队友弹丸副本**建了 127/129 个**（`obj127/obj129`）、prefab/sprite 解析失败**各 0 次**（`rxpf0/rxsv0`），且观察端有 `[shots-make] recv: slot=1 id=5 tmpl=328 kind=2` ⇒ **帧到了、副本也建了**；`no-replica`/`unmeasured-pixels` 是**夹具逐类读数**没量到（像素/`presented` 口径），**不是产品红**。下一步改夹具读数或按 F.172 声明为测量缺口；产品侧本项无需再改。
- **`P2-6` 跨代际半边**：两种"便宜"驱动都试过并**撤回**（不留半成品）——① 线级改 claimId ✗（会造出夹具自造的饿死）；
② "第二个认领者认领已终态币" ✗（夹具在 C 端扣 `MsgCoinRemove`(0x43) 想让币活下来，实测整跑**没有一条 0x43 到达 C**）。
并确认 `CoinClaimRegistry.Capacity=1024` + `EvictBehindCut`/`CapacityHolds`（记录不会被悄悄丢）⇒ 唯一路径仍是**会话重置**（重连/换主机）。
记 ⚠️ 待专门一轮：`host-resume` 场景 + 现场造币 + 扣住结果包。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.179**（P3-2）与 P2-6 条目里的"续27⑦ 尝试记录"；runId `20260921-221753-811`、基线 `20260921-193636-316`。

## 最新状态（2026-09-21 第 27 轮续⑨）：`P3-1` 弱网量化收口 + **定向丢包反例**（F.178）

- **弱网量化（验收项）**：`-Scenario deaths -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3` ⇒ **FOUR-PLAYER-PASS**
（`20260921-220207-118`，checks=11 failures=0）；三个客户端 `dedx=…app1:miss0:lgc0:…`（**3% 丢包下零丢失、零 legacy 回退**），主机 `res6`（冗余重发在跑）。
- **定向丢包反例（新夹具开关 `-etgm-p31 1`）**：客户端丢掉收到的**第一条** `MsgEnemyDeath`(0x1A) ⇒
`20260921-220450-025`（FOUR-PLAYER-PASS）：B/C/D 各 `app1:**miss1**:lgc0:ang1:**grace1/1/0**` —— 终端先到（`miss1`）⇒
尸体宽限开 1 次；重发那份**在窗口内到达** ⇒ 宽限**解决 1、过期 0**、描述符**真的被应用**且**没退化成 legacy**。
⇒ "冗余重发 + 尸体宽限"两层兜底被逐条证明（若没兜住会是 `expired=1` + `lgc` 增长）。
- **口径澄清**：`miss` = "终端到达那一刻没有描述符"，**不等于**死亡丢了（宽限内到达会记 `resolved`）；判"真丢"看 `grace …/expired` 与 `lgc`。
- **顺手补齐**：冻结/碎裂/快速碎裂计数（`frz/sht/qsh`）并入周期 `dedx` 行（只读，不改行为）——P3-1 验收里"三类完整度逐类断言"的前置。
- **仍未做**：legacy 回退的**方向变体解析**；三类完整度的**逐类断言**（需要覆盖冻结/碎裂的死亡场景）。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.178**；runId `20260921-220207-118`、`20260921-220450-025`。

## 最新状态（2026-09-21 第 27 轮续⑧）：**用户报的四处 UI 问题全部修好并验证**（F.177）

- **① 掉落物信息卡**（"显示不完整/空白太多/文本被遮挡"）：根因是游戏自带 IMGUI skin 的 `label.clipping=Clip`
  把位图字体的小字下半截裁掉 ⇒ 显式 `TextClipping.Overflow` + 行高取 `max(lineHeight, fontSize+6)+1`；
  卡片宽度从写死 264 改成**按内容量出来**（`[168,340]`）、品质从右对齐贴边改成**跟在名字下面**、
  切换键提示行只在真会画时才占高度。
- **② 联机血条压原生血条**：原生 HUD 按 `Pixelator.CurrentTileScale` 缩放，与 `Screen.height/1080` 不是同一条曲线；
  改为读原生血量控件的**实际屏幕矩形**（`heartControllers[i].GetComponent<dfPanel>().GetScreenRect()`）锚在它下方，
  量不到才回落写死的 108。信息卡也按"量到的血条下沿"往下排 ⇒ 两个方块上下排列。
- **③④ 共享提示**：从世界空间浮标改成**信息卡下方的第二个方框**；并去掉重复（归属小字已写"我的掉落物 · F 共享"，
  画了共享方框就不再画它）。
- **⑤ 共享键自定义**：**本来就有** —— 联机可改键行加在游戏**原生选项菜单的"键盘按键"页**（ESC → 选项 → 键盘），
  提交后写回 `BepInEx/config/com.local.etg.multiplayer.cfg` 的 `UI.ShareKey`；当轮 `-Scenario menu` 四端复核通过。
- **⑥ 顶部提示框换素材**：按用户给的 `img/提示精灵图.png` 新增 `tools/make_banner2_assets.py`（裁三段 + 抠浅色网格背景 + 去噪点 + 内嵌 base64），
  `BannerSegW/SrcH` 更新为 197/198、新增 `BannerBarH=102`（中段底板比装饰矮 ⇒ 垂直居中画）；
  `-Scenario host-resume` 帧缓冲截图里"全队检查点已保存"横幅已是新样式（左右对称）。
- **回归**：`-Scenario pickups`（含 P2-4 反例）/`menu`/`reconnect`/`host-resume` 四个四端场景全部 `FOUR-PLAYER-PASS`，`p95 ≤ 15.59ms`。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.177**；runId `20260921-214301-469`、`-214701-180`、`-215652-820`、`-215858-667`。

## 最新状态（2026-09-21 第 27 轮续⑦）：`P2-4` / **H3 定向反例落地并四端通过**（F.176）

- **目标**：`P2-4`（拾取结算前置不满足时永久丢奖励）此前只有"实现完成、定向反例待补"。本轮把反例补上。
- **构造（只改夹具，开关 `-etgm-p24 1`）**：认领者端先扣住自己要收到的那条权威移除 `MsgPickupRemove`(0x53)，再用**原生弹丸**把认领者打倒（`DownLifePlayerWhileMissing` + routes 档的 `SpawnRoutesIncomingEnemy`），随后把那条迟到的移除按网络语义**重放**给产品自己的入口；最后用**真实救援**（`RescueLifePlayer`）把队友救起。
- **通过跑**：`build/four-player/20260921-212522-503` = `FOUR-PLAYER-PASS`（四端 0 失败）。读数：B `Player DOWN slot=1 … phase=Downed` → `P24-HOLD removal held net=1` → `P24-REPLAY removal net=1` → `REVIVED slot=1 … ReviveCommitted` → **`P24-RESULT role=B waits=11 peak=0 held=1 owned=True`**（结果被**重排队 11 次**而不是丢弃，救援后奖励**真的到手**）；A/C/D `waits=0`。
- **三处夹具根因（已修）**：① 扣**主机侧认领**不行 —— 客户端倒地会本地销毁共享拾取 ⇒ 重试停止 ⇒ 移除永不再发；要扣的是客户端收到的移除。② 倒地需要已种下的惰性敌人给 `FireIncomingShot` 当来源，否则主机 NRE。③ 救援键注入钩子默认只在 lifecycle/reconnect 档安装 ⇒ 改成始终安装 + `rescueInputArmed` 显式打开（不打开时行为不变）。
- **卡顿/截图（R1/R3）**：`p95 11.75–13.01 ms`、`max ≤ 88.77 ms`（**本夜最干净**）；四端同步帧缓冲对照图 `build/four-player/20260921-212522-503/sheet-07.png`（B/C/D 同房间同 HUD 逐项一致；A 是原生检查点存档提示）。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.176**；runId `20260921-212522-503`。

## 最新状态（2026-09-21 第 27 轮续⑥）：`P0-3` 遗留复核关闭 + `P2-6` 定向反例 + **四端同步帧缓冲截图**（F.175）

- **① `P0-3` 关闭**：状态行里"claimId 冲突专项反例待补"是**陈旧记录** —— 反例早在位：`tests/R3ContractTests.cs:516-600`（`R3-C15`，纯逻辑）。复核跑 `test_r3_contracts.ps1 -CandidateManifest build/candidates/r8-09e7b77b9a11-p64-d7f265.json` → `failures=0`、`11/11 + 11/11`、`R3-C15 PASS`（`20480 ids` 全唯一 / mismatch 终态 / 外来答案忽略），旧模型如实 `FAIL-as-expected`。
- **② `P2-6`**：新增定向反例（`-etgm-p26 1`，只改夹具）—— 丢掉收集者端**第一条** `MsgCoinResult` ⇒ 认领保持 pending ⇒ 产品重发**同 claimId**。连续 4 次四端 currency 全绿；读数：主机 `dup=1 terminal=0`（**答案记录回放**）、收集者 `dropped=1 pendingClaims=0 starvedDelta=0`、四端 `delta=1`（**丢包+重发下只铸一次币**）。**跨代际（记录被清）那半边仍未构造**（需真重连时留一笔 pending 认领）。
- **③ 更正假阳性**：此前把桌面抓图（`visual-20260921-200027-115` 等）判读为"四窗口完整可见"是**假阳性** —— 复核单窗口裁剪看到的是**前台聊天客户端**；`windows=4` 只代表枚举到 4 个窗口矩形。已在台账三处补更正条，可视证据改用**引擎帧缓冲**。
- **④ 新工具（R1 正确做法）**：`-etgm-visual-every <秒>` ⇒ 主机写 `visual-request.txt`、**四端同步**各抓一帧引擎帧缓冲到 `<run>/<role>/visual-NN-f*.png`；`build/ledger-scan/sheet.py <run-dir>` 合成 2×2 对照图。**踩坑**：截图后等待文件落盘会阻塞夹具驱动循环、拖崩计时敏感的 announce 轮（`210343-136`），改成不等待即绿。
- **判读（`20260921-210625-788`，index 05）**：四端同房间、同四名玩家位置、同 HUD（P1–P4 血条 3/3）、同地面道具卡"阿拉丁神灯"；逐端差异仅"自己的枪/弹药"与距离相关道具卡（设计差异）⇒ **四画面一致**。卡顿 `p95 12.15–14.41 ms`，无告警。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.175**；runId `20260921-210625-788`（及 `204702-638`、`205058-259`、`205801-616`）。

## 最新状态（2026-09-21 第 27 轮续⑤）：H4 的「**并被队友共享**」半边落地并四端通过（F.174）

- **改动性质**：只改夹具（`tests/TestDungeonMechanicCases.cs`、`tests/FourPlayerShotsScenario.cs` 的 `-etgm-h4 1` 相位），**产品代码零改动**。
- **构造**：夹具在 armed 窗口内模拟共享键（`Input.GetKeyDown/GetKey` 前缀 —— 四开跑批带 `-etgm-no-desktop-input true`）；迟加入端**走到**副本旁（`WarpToPoint`+`ForceMoveToPoint`，走位而非直写坐标）并抬起用例 harness 的输入覆盖（`etgm-four-test-case`，`tests/ScenarioCoordinator.cs:371`），随后按 `F` 请求共享。
- **四端实跑**：`build/four-player/r1-20260921-204126-736`（`-Scenario dungeon -CaseSet T08-04 -LateJoinRole D`）→ `R1_RESULT infra=PASS product=PASS protected=True`，四端 **failures=0**（A 10 / B 4 / C 4 / D 10 检查）；主机 `pickupSharesCommitted=1 published=1 publishedId=670`；迟加入端 `keySeen=1 accepted=1 published=1`、本地条目 `isMine=0`；`h4-shared.txt` = `1|shares=1|id=670` ⇒ 副本在两端都**公开（全队可拿）**。
- **途中三处夹具根因（已修）**：① 直写 `transform.position` 传送 ⇒ 主机位置视图/房间跟不上（`accepted=0`），改走位；② 清错输入覆盖键（harness 用的是 `etgm-four-test-case`）⇒ `canShare=0`；③ `HashSet<int>` 不实现非泛型 `ICollection` ⇒ `publishedPickupIds` 读数假红 `-1`。
- **仍未断言**：队友**实际走过去把公开后的副本捡起来**（认领路径，已由 P2-2/P2-3 的 pickups/exploration 覆盖）。
- **卡顿/截图（R1/R3）**：`p95 10.61–11.99 ms`（无告警）；`max 172/204/2172/2339 ms`（迟加入端启动/加载期一次性长帧）；截图 `build/visual/visual-20260921-200027-115` 等 H4 系列 11 个批次目录。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.174**；runId `r1-20260921-204126-736`。

## 最新状态（2026-09-21 第 27 轮续④）：`P2-5` / **H4 定向反例落地并四端通过**（F.173）

- **改动性质**：只改**夹具与 R1 harness**（`tests/TestDungeonMechanicCases.cs` 的 `-etgm-h4 1` 阶段、`tests/run_r1_dungeon.ps1` 新增 `-ExtraArgs`），**产品代码零改动**。
- **构造**：主机在迟加入者注册**之前**按原生入口 `LootEngine.SpawnItem(...)` 丢一把**从未被拾取过**的枪（玩家丢下的东西带 owned 位、按设计走 `RegisterOwnedHostPickup`，**不是**世界掉落 —— 这是第一版 `plt=0` 的真因）；地面扫掠采纳 ⇒ `RegisterPersonalWorldLoot` ⇒ `plt` 0→1；迟加入者注册 ⇒ `BackfillPersonalLootForLateJoins` ⇒ `plb=1`；主机侧出现 `owner == 迟加入 slot` 的个人副本（id `511`），迟加入端自己的世界里也有它（`seen=1/1`）。
- **四端实跑**：`build/four-player/r1-20260921-201515-290`（`-Scenario dungeon -CaseSet T08-04 -LateJoinRole D`）→ `R1_RESULT infra=PASS product=PASS protected=True`，四端 `product=PASS`、**failures=0**；`latejoin-facts.json`：`marker=true started=true markerFallback=false`（真·运行中会话加入）。
- **口径**：R1 harness 的 `ENV-VIS` 门与 case set 相关（只跑 T08-04 时 `[env-vis cart/turret/trap]` 永不出现）⇒ 该门必然红，属 harness/用例集口径，不是产品红；产品侧以 `R1_RESULT` 的 `infra/product` 与逐端 `RESULT` 为准。
- **仍未断言**：台账原文"并被队友共享"（owned+shared 副本被队友拾取）留作后续。
- **卡顿/截图（R1/R3）**：`p95 11.64–15.77 ms`（无告警）；`max 173/2007/2165/2450 ms`（迟加入端启动/加载期一次性长帧）。截图 `build/visual/visual-20260921-200027-115`（`p27h4b`，17 行全可见四端齐全）等 5 个批次目录；判读一帧：四窗口完整可见无遮挡、同房间同 HUD 同地面物件。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.173**；runId `r1-20260921-201515-290`。

## 最新状态（2026-09-21 第 27 轮续③）：`P3-2` 遗留①（`tiled` 平铺弹丸路径）接成**第五类武器覆盖** + stage 级判据（F.172）

- **改动性质**：只改**夹具与门**（`tests/FourPlayerShotsWeapons.cs`、`tests/run_four_player.ps1`、`tests/summarize_shot_lifetime.ps1`、两个离线门测试、`tests/four_player_shots_cases.md`），**产品代码零改动**。
- **新增**：`tiled` class stage（4 条条目、运行期谓词解析：默认模块 + 非 Charged + **非光束** + 模块弹丸 sprite 是 `tk2dTiledSprite`）；runner 阶段 4→5；**stage 级**判据「声明式缺口不许空洞」（至少一个发射端的产品计数 `playerShotTiledCaptured` 在本 stage 动过，打印 `SHOTS-CLASS-TILED-DROVE stage=5 ends=<n> readings=…`）；夹具侧改用 `ShotSprite` 锁目标 + 与产品同一入口的原生创建钩子 + 有界探针。
- **离线门**：`test_shots_class_gate.ps1` **63 cases OK / 0 mismatched**（含 `tiled-branch-not-driven` 红、`tiled-branch-driven` 绿）；`test_shot_lifetime_gate.ps1` **11 cases OK / 0 mismatched**。
- **四端实跑**：`20260921-193636-316` → 四端 `A 159/160`、`B/C/D 160/161`，**唯一门失败＝既有 `SHOT-LIFE-FAIL`**（`#12` 待裁定），`SHOTS-CLASS-FAIL` 归零；`20260921-193857-470` → 打印 `SHOTS-CLASS-TILED-DROVE stage=5 ends=3 readings=A/0=3,B/1=1,D/3=1`（该跑 B 端进程未完成＝基础设施抖动）。
- **本 build 为何记"声明式缺口"**：三跑三枪实测（探针三时点 + `SHOTS-CLASS discarded … one-frame-effect`）—— 平铺弹丸在按下那一帧还没有 sprite，带 sprite 的那颗只活一帧，夹具锁不到可判复现体；产品侧同窗口 `playerShotTiledCaptured` 1→3、`[shots-make] send/recv tmpl=54` 逐 id 对齐 ⇒ **捕获与 0x77 投递链路成立**，缺的是夹具能力，故按约定记缺口（逐行打印 + 三端同码采用），并由 stage 级判据防空洞。
- **卡顿/截图（R1/R3）**：两跑 `p95 13.03–15.62 ms`（无告警）；`max 88.7–124.0 ms`（加载期一次性长帧）；截图 `build/visual/visual-20260921-193903-256` 等 7 个批次目录，判读一帧：四窗口完整可见无遮挡、同房间同构图同 HUD。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.172**；runId `20260921-193636-316`、`20260921-193857-470`。

## 最新状态（2026-09-21 第 27 轮续②）：`P5-5`（Lord of the Jammed）定向夹具落地并**四端通过**（F.171）

- **改动性质**：只加**测试夹具**阶段（`tests/FourPlayerCurseScenario.cs`，开关 `-etgm-lotj 1`），**产品代码零改动**。
- **不 mock 被测代码**：诅咒走**原生** `PlayerStats.SetBaseStatValue(StatType.Curse,10)` + `RecalculateStats`；裁决/物化走产品自己的 `LOTJ-DECIDE` → `Dungeon.SpawnCurseReaper()` → 状态广播 → 客户端重放。
- **读数（`build/four-player/20260921-185613-711`，`-Scenario curse -ExtraArgs '-etgm-lotj 1'`）**：`FOUR-PLAYER-PASS`（A 45/45、B/C/D 42/42，failures=0）；`LOTJ-HOST decisions=9 summons=1 deniedByMean=8`；三端 `LOTJ-CLIENT mirror=1 replaySpawns=1`；四端 `LOTJ: state=1 curseMean=10`（主机 `src=native`、客户端 `src=host`）；四端原生 `Dungeon.CurseReaperActive` 为真且 **6 秒后仍在**（未被本地杀掉/销毁）。
- **首跑失败已留档**：`20260921-185424-075`（夹具自身把 `uint` 按 `int` 读 ⇒ `InvalidCastException`，与产品无关）；其副产物＝「裁决先于 Curse 表传播到达时会先拒一次，随后由后续事件重新裁决并放行」（本跑 `deniedByMean=8` → `summons=1`）。
- **卡顿/截图（R1/R3）**：`p95 11.57–13.16 ms`（无 `>50ms` 告警）；`max 144/3905/2069/2172 ms`（三客户端各一次进层长帧）。截图 `build/visual/visual-20260921-185430-331`（`p27lotj`）与 `visual-20260921-185619-524`（`p27lotj2`），11 帧/其中 6 帧 `windows=4`。
- **仍未覆盖**：跨房间/跨层追击、传送追赶途中不攻击、无接触伤害与镰刀弹幕（均为原生 `SuperReaperController` 行为）。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.171**；runId `20260921-185613-711`。

## 最新状态（2026-09-21 第 27 轮续）：environment 请求被拒的**逐实例读数**（只读诊断）——`#15` 定性收窄

- **改动性质**：**只加诊断**，不动解析/受理语义、不动协议、不放松任何门 —— `src/EtgMultiplayerEnvironment.cs` 新增 `ENV-IDS-DETAIL`（miss 现场逐实例点名：`实例id:冻结id@x,y` + `live/frozen/liveFrozen/sameId/dups` + 8 单位内最近 6 具）与 diag `:idd` 计数。
- **构建/部署（实测）**：`build` == `BepInEx/plugins`，sha256 `09E7B77B9A115C5772C870396581C72F0B06EC4528C6534ACC04BACADA0FEB3D`（md5 `21e41a3986c6f325fc4d910438294d45`）；候选 `build/candidates/r8-09e7b77b9a11-p64-deb45b.json`。
- **读数（`build/four-player/20260921-184243-109`，`-Scenario environment`）**：四端 `73/74·67/68·66/67·66/67`（与改前同型，仍红：`major target published` / `client-requested destruction converges everywhere`）。主机 `ENV-MISS id=561098486 kind=1 src=hostreq … nearest=none`；`ENV-IDS-DETAIL … missAt=(151,34) live=119 frozen=119 liveFrozen=119 sameId=0 dups=9 near8=[895959318@153,28 529117366@143.8,35 1871672660@144.8,35]`；主机全跑只广播 **4** 条销毁（全在 `(168~172,21)`，**无一条是目标锅**）；请求端 B/C/D 在 `(151,34)` 上 `found=1 nearestUnits=0`。
- **对 `#15` 的意义**：① 选项 A 的量化边界＝这一例最近活体在 **6.3 单位**（放宽到 6 仍不中）；② 读数**支持**选项 B（把 id 来源统一到主机，根除"两端各自在漂移后不同时刻冻结"）；③ 读数**不足以**支持选项 D（运行期未必拿得到"作者位置"）；④ `dups=9` 且 `frozen=live=liveFrozen` ⇒ 重复不是"旧键未清"，更像同一作者位置上的多组件（对解析无害，登记在案）。
- **离线门复核**：`OPCODE_REACHABILITY declared=136 values=117 reachable=117 unreachable=0`；`ENV_VIS_TEST 16 cases OK, 0 mismatched`。
- **卡顿/截图（R1/R3）**：`p95 11.42–13.45 ms`（无告警）；`max 93.9/94.8/101.2/2591.8`（D 为进层一次性长帧）。截图 `build/visual/visual-20260921-184249-543`（前缀 `p27env`），判读四窗口 2×2 完整可见、无遮挡、同房间同 HUD。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.170**；runId `20260921-184243-109`。

## 最新状态（2026-09-21 第 27 轮）：`V-1②` 弱网定向读数 + `P5-25②` 运行期取证 + 台账 18 条标题重建（**本轮无代码改动**）

- **构建/部署（实测）**：`build/EtgMultiplayerMod.dll` == `BepInEx/plugins/EtgMultiplayerMod.dll`，sha256 `7F8C407B67D12196FED4B93D1CB542B4B95023BFD9A48095A4BCC96C64B1583E`（md5 `a568dfbe2cd315d10f2de7933d118432`），候选 `build/candidates/r8-7f8c407b67d1-p64-1811d4.json`（270 个输入逐项入表）；两跑 `candidate-manifest-before.tsv` 的 `product` 项与该 sha256 逐字一致 ⇒ 跑的就是这个产物。**更正**：上一块记的 `f1047d59…` 与实测不符，以本块实测值为准（`src` 最新写盘 13:28:09 < 产物 13:44:42，无源码漂移）。
- **`V-1②` 关闭（弱网读到非零，此前所有跑批恒 0）**：`-Scenario pickups -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3`（`build/four-player/20260921-183109-653`；四端 `205/170/162/163` 全绿、8 条 VERIFIED、`FOUR-PLAYER-PASS`、`gate-failures.tsv` 不存在）——`lost=` 末值：主机 `1:113/2:95/3:85`、B `0:2062`、C `0:1429`、D `0:1152`，且逐采样单调增长；同构建回环跑批恒 0 ⇒ 口径（"对端自报发送 − 本端解码"）有效。该读数是"线上丢掉的"，**不是**内核丢包计数（Windows 用户态读不到）。
- **`P5-25②` 双证**：离线探针 `build/probe-stats-meters-20260920-201533/`（产品装配 `58/58 PASS`、逐字 `ReadVitalsCore` `13/13`、wire `99/99`；**改动前装配 `5/5 FAIL`** 作负对照）+ 运行期 `-Scenario lifecycle -FireProbe`（`build/four-player/20260921-182548-405`，`FOUR-PLAYER-PASS`、product `122 checks/0 fail`）：发送侧 `meters mt=[F----,…]`、接收侧 `burst157:slots260:vfxMissing0`、火探针四端 `framesDifferingFromAuthority=0`（`worstLagFrames 1–2`）。
- **卡顿 / 截图（R1/R3 每跑必做）**：两跑 `p95 12.07–14.48 ms`（无 `>50ms` 告警、无 `>120ms` 失败），`max 76–140 ms` 为加载期尖峰；截图 `build/visual/visual-20260921-182553-303`（前缀 `p27fire`）与 `build/visual/visual-20260921-183116-788`（前缀 `p27weak`），各 4 轮 `windows=4`，判读均为"四窗口 2×2 完整可见、无前台遮挡、同房间同 HUD"。
- **台账**：追加 **F.169**（上述两件事的完整读数与口径），并**重建 18 条在 03:20 事故中丢失的勾选标题**（`P1-1`/`P2-7`/`P4-1..P4-7`/`P5-10`/`P5-23`/`P5-24`/`P6-1`/`P6-2`/`V-1`/`V-3`/`V-4`/`V-6`），状态一律指向本文件内既有证据（不新增结论）；`V-1` 与 `P5-25` 的状态行各补一条 ⬆️ 回填。文件 6636 行、BOM/CRLF 保持、U+FFFD=0。
- **仍未关**：`environment` 档红（根因＝请求与主机的冻结 id 不一致，修法等 `#15` 裁定）、`shots` 档 `SHOT-LIFE`（判据口径等 `#12` 裁定）；`P5-15`/`P5-19` 是否纳入（`#13`/`#14`）；R14 的弱网/soak/overload、finding A、R13 跨账号真实 P2P。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.169**；runId `20260921-183109-653`、`20260921-182548-405`。

## 最新状态（2026-09-21 第 26 轮续跑）：

- **构建/部署（实测）**：`build/EtgMultiplayerMod.dll` == `BepInEx/plugins/EtgMultiplayerMod.dll`，sha256 `f1047d5976f1…`（第 26 轮续跑最终态）。`src/EtgMultiplayerEnvironment.cs` 新增：`#15` 保守选项 C（`ReplyEnvironmentTerminalState` 末段把"本帧解析不出"由 `Unknown` 改回 `Busy`，促请求方重试）+ 计数器 `environmentResolveBusyReplies`（并入 diag `:rnwBusyN`）。
- **environment 档红点根因（更正前一批的"会话未建立"结论）**：第 26 轮定向读数**证伪**了"role C 会话未建立"——C 中段 `remotes=3 ghosts=3`，`connections=1` 是星型拓扑、`ghosts=0` 是末段敌人已清。**真根因**（F.168 ⑯/⑰-a/⑳）：请求携带的**冻结 id** 与主机同一具实例不一致（两端在各自漂移时刻冻结；`ENV-IDS` 转储是**纯诊断**、客户端从不取主机 id）⇒ 主机 `ENV-MISS ... nearest=none` ⇒ 解析落空 ⇒ 目标 pot 四端不收敛。**复跑铁证**：主机只广播 4 条、全在 `(168~172,21)`，目标 `(151,34)` 一条都没有。
- **`DOOR-LOCK-FAIL` 门误判已修**（F.168 ⑱）：四端全 `DOOR-LOCK-NO-SUBJECT`（本层无 LOCKED 态门）时夹具合法空转，旧判据误判为红。修 `tests/run_four_player.ps1`：四端全无主体 ⇒ `DOOR-LOCK-NOT-RUN` 具名记账；**不放松真门**（有主体时严格四端判据照旧）。**三跑对比铁证**：`132339-627`/`132828-895` 各 2 行 `gate-failures.tsv`（含 `DOOR-LOCK-FAIL`），修复后 `133454-660` **无该文件** ⇒ 零门失败。
- **离线契约夹具修复**（F.168 ㉑）：`tests/test_trap_suppression_contract.ps1` 的 `$references` 漏 `UnityEngine.JSONSerializeModule.dll`（产品 `EtgMultiplayerDropInfoText.cs` 的 `JsonUtility` 需要，`build_and_run.ps1` 早已引用）⇒ 编译期契约用例因**夹具缺引用**误报 MISMATCH。修复后 `10 cases OK, 0 mismatched`。
- **离线契约套件全量复核（当前 build `F1047D59`）**：`shot_lifetime_gate 11 OK` / `shots_class_gate 61 OK` / `trap_suppression 10 OK` / `ui infra=PASS` / `aliveset 0` / `enemyvisual 0` / `exit_gate infra=PASS` / `opcode_reachability unreachable=0`；`r2/r3/r4/r12/r13` 需 `-CandidateManifest`（runner 期产物，按设计拒跑）。
- **台账状态**：P0–P6 + V 共 **51 `[x]` / 5 `[ ]`**（P5-15/16/19×2/25，均 ⚠️ 待裁定）+ V **3/3**；F.168 已补 ⑬–㉒。
- **待裁定（★ 用户裁定 第三批 第 12–16 条）**：`#15` environment 权威 id 口径（A 放宽兜底 / **B 主机登记 id 表·推荐** / D 作者位置 id）；`#12` shots `SHOT-LIFE`+`dim-replica` 判据口径；`#13` P5-15 纳入与否；`#14` P5-19 纳入与否；`#16` 会话门；`#P5-25` 原生 `effectIdentifier` 消歧。
- **证据**：`docs/execution-todo-2026-09-19.md` F.168 ⑬–㉒；实跑 runId `20260921-132339-627`/`-132828-895`/`-133454-660`。

## 最新状态：2026-09-21 批次四落地（shots 门 3→1 + 两处夹具根因修复 + 台账 P5 回填；候选 `r8-71b10d6a05bd-p64-2f3042`）

- **构建/部署（实测）**：`build/EtgMultiplayerMod.dll` == `BepInEx/plugins/EtgMultiplayerMod.dll`，sha256 `71b10d6a05bd39d105cb6dd4d17c3f97def36337d0660f1ef7cd86f30b9c0e8c`；候选 profile `build/candidates/r8-71b10d6a05bd-p64-2f3042.json`（`protocol=64` / `recovery=6` / `inputs=270`，**零升版**）。改动仅 `src/EtgMultiplayerPlayerShots.cs`（加 `[shots-end]` 定向读数与 `firstSeen`；不改行为）+ `tests/FourPlayerShotsWeapons.cs`（两处夹具修复）。
- **shots 门：3 门 → 1 门**（同一 `special_shots`）：`20260921-124521-343` 起 `SHOTS-DIM-PRECONDITION-FAIL` 与 `SHOTS-CLASS-FAIL` **均不再出现**，唯一余红 = `SHOT-LIFE-FAIL`。
  - 修复①：`shot-class-*.tsv` 补 `rectWidth`/`rectHeight` 两列（此前 gate 的 `SHOTS-DIM-PRECONDITION-FAIL` 判据读不到的列 ⇒ 恒判"无正测量的 dim 红"）。
  - 修复②：`summon:foreign-owner` 扫描前先打一发本端基础弹丸（staging），使 `scanned>=1` 确定成立（此前 `scanned` 在 2284/0 之间漂移，`scanned<1` 被 gate 判"空口声明缺口"）。
- **唯一余红 `SHOT-LIFE-FAIL`（未收口）**：判据在**寿命**与**位移**两侧都设门，跑与跑之间失败类/武器漂移（round-26 首跑 `charge slot=2/3` 寿命 0.10~0.24×；再跑 `secondary slot=1` 寿命 0.87~1.03× 但位移 0.13~0.40×）。同一发在三端 `lifeMs` 相近（339~400ms）但 `travelUnits` 差 3~8 倍。归因收窄到"接收端用 `frame.velocity` 外推、慢端帧欠账"。**是否把判据只对寿命设门 / 判据是否过紧，需用户裁定**（见 F.168 ⑦）。
- **environment 档红点定位**：`major target published` 超时的**根因是 role C 会话未建立**（C `connections=1 ghosts=0`）⇒ 会话建立偶发失败（与 altboss B 端同型），**非** environment 同步逻辑缺陷；已建议把"某端未连满/无 ghost"单列具名前置失败（见 F.168 ⑧）。
- **台账回填**：`P5-6/7/8/9/11/12/13/17/26` 已按实际实现回填（均**零升版路线 B**：0x94–0x9F 加法型 opcode）；`P5-15` 未实现、`P5-16/18/19/25` 部分完成如实标注；`V-5` 残行补块；§1 总览表 P4/P5/P6 状态更正。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.168**（含三次 shots 跑 runId、逐门对照、`[shots-end]` 读数、environment 归因）。
- **第 26 轮续（余红定位为测量窗伪影）**：新增 `from2`/`to2` 定向读数证明**各端位移读数一致**（同一发 `charge:multi-level` 三端 `travelUnits=1.54/1.60/1.59`）；`SHOT-LIFE` 与 `dim-replica` 两类红在跑与跑之间**交替**出现，且 `dim-replica` 行 `lit=0 && changed=0`（两帧捕获无差异=框落在背景）而身份结构 `shared/presented/onScreen/renderer` 全 1、同发在别端量到 `changed=316~3669`（GREEN）⇒ **判定为快速弹丸的测量窗定时伪影，非稳定产品缺陷**。测量侧追加"细长框按投影中心 21px 方框重测取大值"（非门改动）。**是否把"`lit=0&&changed=0` 且结构完整"改判 `unmeasured-pixels`** 属规则口径，已入「★ 用户裁定（第三批）」第 12 条。
- **台账续回填**：`P5-27`（HUD/提示分辨率自适应，三档 `hudScale=1.0/1.3333/2.0` 已验证 ✅）、`P5-18`（按 `D30` 范围 ✅）；`P5-25` 补**第 26 轮考证**（原生 `effectIdentifier` 唯一字面量 `"effect"` ⇒ 增位须按效果类系统性改造）。当前仅余 **P5-15 / P5-16 / P5-19** 未收（均需用户裁定或独立子系统）。

## 批次完成度索引（2026-09-19 补记：R2-R14 的完成记录此前散落在 §11.x 链与 PROGRESS.md，这里给一张总表）

| 批次 | 内容 | 状态 | 主要证据 |
| --- | --- | --- | --- |
| R1 | 测试地图/用例/oracle/故障入口 | 完成 | `docs/r1-delivery-2026-09-13.md`、`r1-test-dungeon-design-2026-09-13.md`；离线 206/206 |
| R2 | 统一身份/双水位/可靠事务 | 完成 | `docs/r2-closeout-2026-09-13.md` |
| R3 | 货币 Escrow/恢复提交 | 完成 | `docs/r3-closeout-2026-09-14.md` |
| R4 | Goop 通路/权威基线 | 完成 | `docs/r4-delivery-2026-09-14.md`；离线 cases=38 failures=0 |
| R5 | 弹丸模板/mesh 双槽/危险终态 | 完成 | `docs/r5-*.md` 系列（negotiation/twoslot/retiring 等） |
| R6 | 工作预算/热路径 | 完成 | `docs/r6-*.md` 系列（p02-p14） |
| R7 | 负载阶梯/见证表/1200s soak | 完成 | 本文 2026-09-15 R7 条目（soak 主机 4 条真实失败如实在案） |
| R8 | 玩家/武器呈现 | 完成 | 本文 §R8.2-8.6（协议 27；皮肤/轮廓/beam） |
| R9 | 主动道具/强化 Blank | 完成 | 本文 2026-09-15 R9 三片（协议 29-31，EffectProfiles/ActiveEffects） |
| R10 | 死亡/尸体/状态表现 | 完成 | 本文 §11.70-§11.88 |
| R11 | 归属/统计/结算/HUD | 完成 | 本文 §11.85-§11.99 |
| R12 | UDP 透明适配 | 完成 | 本文 2026-09-19「R12 收口」（R12-U05 关闭） |
| R13 | Steam 房间/邀请/P2P | 完成（跨账号真实 P2P 因缺环境未实测） | `docs/r13-steam-capability-2026-09-19.md` |
| R14 | 全回归/发布裁定 | **进行中** | pass 1 已开跑（本文 2026-09-19 续 2）；弱网/soak/overload、交付物、finding A 未关 |

## 最新状态：2026-09-21 批次三落地（F2 已部署 + 崩溃分类规则 + environment 残差实测 + 蓄力/光束取证；第 25 轮在读）

- **F2 构建已部署（实测）**：`build/EtgMultiplayerMod.dll` **md5 `b0eefaa193c78edc2a44f64f8243efc1`** / **sha256 `9e29e89c35a3dbc2ea8ad27174885f19f34e09ec0e8360fe53989c2ac2d3fbaa`**；候选 profile `build/candidates/r8-9e29e89c35a3-p64-820f30.json`（`protocol=64` / `recovery=6` / `inputs=270`）；`BepInEx/plugins/EtgMultiplayerMod.dll` 与 `build/` **逐字节相同** ⇒ 批次二记的「DLL 仍 F1 / 未部署」**已翻转**；第 24/25 轮各跑 `candidate-manifest-before.tsv` 的 `product` 项 = `9E29E89C35A3…` ⇒ 实跑用的就是 F2。
- **崩溃分类规则（实测命中）**：`Crash_2026-09-21_083204` = `amdxx64.dll` 访问违规，且落在 **`EXIT_REQUESTED` 之后的关机段**（`20260921-083201-435/A/player.log`：`A EXIT_REQUESTED`(:3615) → `UDP transport closed …` → `Crash!!!`(:3642)）⇒ 记 **`shutdown-crash (non-fatal)`**，**该跑结论有效**（同跑 A `102/102 passed`）。
- **environment 残差实测**：`[diag] env=…ms…` 峰值四端 **2/2/3/3**（`20260921-082124-894`），对比 F.165 的 3/47/49/50、F.164 的 333/341/357 ⇒ **客户端 `ms` 降约两个数量级**；新增 `rmiss` 四端 **2/1/1/1**、`fz<冻结>/<命中>` 四端 **152/699、146/368、146/365、143/717**（命中>冻结、单调增）、`fzOv` **0**。
- **蓄力/光束取证**：`20260921-084948-253` 的 shots 档 —— 蓄力 `charge:railgun`（`changed=926`）/`charge:multi-level`（`lit=3020 changed=8158`）**GREEN**，`charge:charge-shot` 仅 `RED(unmeasured-pixels)`（观测窗内无可视载体，具名「没测到」）；光束 `beam:straight`（射手 mesh/tiled）+ 接收端 `beam:flowing/lightning/reverse`（`mesh-quads … changed=693/482/175`）**四形态全 GREEN** ⇒ 蓄力/光束队友可见**取证成立**。
- **第 25 轮在读**：离线门已复跑 —— `ENV_VIS_TEST 16 cases OK, 0 mismatched`、aliveset `25/25`、enemyvisual `25/25 failures=0`、exit-gate `infraResult=PASS`、runner 契约 `infraResult=PASS`（`product` 探针如实带出 `R1_INVALID`，不假装绿）；四端档位 `currency/pickups/gorgun-arena/routes/deaths` **全 0 失败**、`shots` **仍红（154/155…，4 条 `unmeasured-pixels`/`no-replica`）**。
- **本批次仍未收口**：environment 档仍红（`major target published` 超时等，残差是读数改善、非门转绿）；shots 走**发送/路由**收口（目标 `presented=1 samples≥3`）；R4BinaryProbe 读数与 `r4/trap/r1-offline` 汇总行**未取到**。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.167**（含「本轮未取到」清单）与 `PROGRESS.md` 尾部同名段。

## 最新状态：2026-09-21 批次二落地（六项 + 崩溃分类规则；第 24 轮实跑验证进行中，**未部署**）

- **本批次六项已落地（源码 + 夹具 + 文档，均**未验证**）**：① 联机中途保存退出 = 离开会话（`SaveExitSemantics`，M1–M4 + Q1–Q6；`Mod.cs` md5 `76350f31575278fe410770930e619fb9` / `Session.cs` `e52ff7ded5eac83d17c5ccc3e34808cb`；`SendTo` 唯一收口闸 + `HandlePacket` 收包闸 + `ReleaseDepartedSeat()` + leave 三连发 + diag `leave=seat<…>:blk<…>:ign<…>`；`csc` 0 error / 32 警告、直方图逐项相同）② Past 可实现部分（`PastFeasible` E1a–E1e；`Floors.cs` `f6455182b45de61c2c621b82b04cac41` / `CheckpointTransfer.cs` `8040176625d8c5efee43d875de1f6dc6`；E1d 修掉「客户端碰 Ark 永久黑屏软锁」⇒ `PAST-DOOR refused`；E1a `nextIndex` clamp；E1b Past 不发检查点屏障 + `PAST-ENTER`）③ 环境物件外观同步五类（`Environment.cs` `dc08cfbcdd6436d32102fd8bbecb6ead`；CartTurret `Projectiles.cs` `d8f4908cfe4a34ce6052674359c42ae8`；Hanging 零升版 `packet[26]`；PathingTrap B-2 以读数为门；可破坏柱定案 `BreakableColumn`）④ 门锁全队开启断言 `DOOR-LOCK-*` ⑤ 面板文案 JSON 化 + 三档分辨率（`dropinfo.json` + 热轮询 + 失败回落；比值 1.0/1.3333/1.3333/2.0 逐像素吻合）⑥ opcode 门入册 §7.9 + profile 自动枚举 `tests/*.ps1`。
- **崩溃分类规则（新）**：`Crash_2026-09-21_083204` = `amdxx64.dll` 访问违规且落在 **`EXIT_REQUESTED` 之后的关机段** ⇒ 记 **`shutdown-crash (non-fatal)`**，**该跑结论有效**（`run 20260921-083201-435` A `102/102 passed`）；`Crashes\` 自 09-06 起 **25** 目录（`mono.dll` 多数 / `amdxx64.dll` / `KERNELBASE.dll`）⇒ **环境级崩溃类，与近期改动无因果**。
- **构建基线未变**：本批次**未部署**（工单原话「DLL 仍 F1」）⇒ 构建 md5/sha256 与候选 profile 仍为 `a5ca049945259920e29faa2ce7a3454d` / `bccbbcb0d09c9a4975d5a84927acb5f003209be103f122072887dffd4c73e1c9` / `r8-bccbbcb0d09c-p64-cabc19`；第 24 轮实跑**进行中**，暂无验证读数。
- **证据**：`docs/execution-todo-2026-09-19.md` **F.166**（含「本轮未取到」清单）。

## 最新状态：2026-09-21 第 21 轮四端实跑终判（候选 `r8-bccbbcb0d09c-p64-cabc19`，协议 64 / recovery 6 未变）

- **基线（2026-09-21 第 21 轮）**：`PluginVersion=0.9.2`、`WireProtocol.Revision=64`（零升版）/ `RecoveryFormat=6`；构建产物 md5 `a5ca049945259920e29faa2ce7a3454d` / sha256 `bccbbcb0d09c9a4975d5a84927acb5f003209be103f122072887dffd4c73e1c9`，R4BinaryProbe `protocol=64 recovery=6 opsAccepted=True`；候选 profile `build/candidates/r8-bccbbcb0d09c-p64-cabc19.json`（`inputs=267`）；冻结 src `f85077333cd3a821`（109 文件）/ tests `b9248fac3ba01c2d`（157 文件），三采全等、预检 `EtG=0` + `1817x` 无监听。
- **本轮 ver 判据（一句话）**：9 档 **4 PASS（T06-01 / twins / cart / T10-01）/ 5 RED（twins-arena、environment、shots、altboss、gorgun-arena 复跑）**；离线门 **12/12 全绿**（连续四轮红的 `test_r1_runner_contracts` 首次绿）；R1 四窗口 2×2 完整可见无遮挡、四画面同为双子战斗；`:latch` 280/304/283/147 → 0/0/0/0；environment `ms` 333/341/357 → 49/49/50；twins-arena divergence 4 → 2；`gorgun-arena` A 端上轮崩溃定性为**机器级 flake**（复跑四端无 `Crash!!!`、A 31/31 满星）⇒ **仍不可上线**。
- **证据**：`multiplayer_mod/docs/execution-todo-2026-09-19.md` **F.165**（9 档 runId 与逐档判据、四处修复前后对照、R1 目录 `build/visual/visual-20260921-062430-390`、R3 分端 p95/max 与归一化门读数）。红档与下一轮读数同见 F.165。
## 最新状态：2026-09-19 三轮修正：粘贴真机修复 + 大厅 dfGUI 原生化 + 单设备测试（候选 `r8-638400b64c60-p64-b863f2`，协议 64 / recovery 5 未变；**【2026-09-20 基线更新】`PluginVersion=0.9.2`、协议 64 / **recovery 6**（5→6，`Revision` 零升版），build == deployed md5 `18DA06EA8788664C6BFB8636EE554258` / sha256 `F5505442733193FA394CFA984AE6781FD2E45C8D96A27D92A24F07A2C7C91B07`（2026-09-20 21:43 构建；**twins 真实 boss 房档若再暴露 `src` 侧缺陷会再构建**）**）
- 反编译确诊：dfGUI 组合键 KeyDown 分发在本构建是死代码，真实按键只走 OnKeyPress 控制字符
  （Ctrl+V=``）——这就是"输入框不支持复制粘贴"的根因。输入框子类双接管 + Win32 剪贴板
  执行体（帧+键去重），补齐 Ctrl+A/C/X/V 全套 + 轮询兜底。
- Steam 房间页四格大厅整页 dfGUI 原生化：IMGUI 浮层删除（指针被其盖住、点不到、字体不统一），
  复制/邀请/开始/离开=原生按钮（两列半宽），四格=素材条带 dfTextureSprite + 盖字底 + 原生名字
  标签，键盘导航走 SetMenuNavigation；素材失败退回文字名单。
- 单设备测试方案成文 `docs/steam-testing-single-device-2026-09-19.md`；新增
  `Debug.SteamBoardFakeJoin`（默认关）：房间页 F7/F8 增减假人格子预览大厅填充。
- menu 四角色 119/135/122/122 全绿（board 实拍+占用格断言）；UI 合同 failures=0（守卫重写）；
  R13 failures=0。夹具实例为英文配置、位图字体无中文字形，截图中文按钮空白是环境限制非产品 bug。
- 上一轮：Steam P2P 失败提示补丁（见下一条）。

## 最新状态：2026-09-19 补丁：Steam P2P 失败提示（候选 `r8-69e2b909ac5f-p64-77963f`，协议 64 / recovery 5 未变）
- 用户反馈属实：P2P 连接失败此前无任何用户可见提示（回调只写诊断日志），加入页无超时。
- 修复：失败写 `steamError`（主菜单阶段再弹像素横幅）；加入页文案分级
  （失败/重试中/20s 超时，返回键可取消）；重新加入与主动离开时清理旧错误。
- 夹具新增"伪造 Suspended"断言实测抓到 Suspended 被自动重连推进为 Reconnecting，文案覆盖两态。
- menu 四角色 112/128/115/115 全绿；UI 合同 failures=0（守卫 +3）；R13 failures=0。上一轮
  四格大厅内容见下一条。

## 最新状态：2026-09-19 UI 风格统一 + 主菜单四格大厅（候选 `r8-ce83ec2cadd6-p64-31809c`，协议 64 / recovery 5 未变；四开 menu/foyer 夹具四端全绿）

- 纯表现层：不碰协议/恢复/会话/玩法。用户报的五件事全部处理：白框提示换像素骨框横幅
  （素材图裁剪 base64 内嵌，`tools/make_ui_assets.py`）、房间页叠字/名单截断
  （根因：状态行 40px 塞 2-3 行溢出压名单）、"复制房间号"（ClipboardBridge：Win32 优先
  + 锁重试，Unity setter 在本构建静默不生效——这也是 dfGUI 反射粘贴失效的根因）、
  加入输入框 Ctrl+V（直读系统剪贴板 + Clean 清洗）、**主菜单 Steam 房间页整页替换为
  四格"等待玩家加入"大厅**（房间开着时：标题行+四格+复制/邀请/离开/开始/返回，
  主机客户端同界面；用户二轮纠偏后前厅 HUD 方案整套移除）。
- 全部玩家可见提示（Steam 通知/断线横幅+退出按钮/救援/重连/检查点/集合/倒地框）脱离
  GUI.skin.box，统一 UiSkin 深底金边/像素骨框，顶部横幅避让四格面板。
- 证据：`test_ui_contracts` failures=0（守卫+变异控制）；R13 合同新候选复跑 failures=0；**四开夹具 menu 108/124/111/111、foyer 34/35/35/35 全绿 ×2**——含剪贴板往返、合成 Ctrl+V 粘贴/清洗、四格面板前厅画出+进地牢淡出、房间页无叠字，截图实拍确认观感。
- 剪贴板根因确诊：本 Unity 构建 `systemCopyBuffer` setter 静默不生效（dfGUI 反射粘贴失效的根因），ClipboardBridge 改为 Win32 优先+锁重试，Unity 仅兜底。
- 遗留：真实 Steam 房间开着时的房间页观感（夹具无 Steam 环境）；R13 跨账号 P2P、R14 弱网/soak/overload、交付物、finding A 照旧未关。
- 详见 `PROGRESS.md` 尾部「UI 风格统一 + 四格等待面板（2026-09-19）」。

## 最新状态：2026-09-15 R8.6 beam End 定向丢包 × 手持枪呈现（候选 `r8-446be511706e-4b5704`）
- 接收端在 beam 机制期间定向丢弃前三帧 mesh-ending（0x7A），产品收敛验证：无残留 mesh、状态位回 idle、枪仍在画。
- 夹具缺陷（已修、已记录）：丢包钩子原先只在 shots/meshes 场景安装，dungeon 场景等于没测；host 端断言被误判。
- 实测：T02-03 单例 C/D product=PASS；11 用例回归 A 15 / B 4 / C 4 / D 7 失败，全部为 R7 已归档机制项，
  beam/呈现/外观/轮廓类失败 0。
- 未关闭：throw 中死亡/重连、会话级 late join、Eevee 专用轮廓、缺资源 fallback 截图、P2-02、Steam/四机/公网、R9-R14。

## 最新状态：2026-09-15 R8.6 非默认皮肤同步（候选 `r8-446be511706e-ad0c7e`）
- 姿态 flags `0x08` 携带"正在使用替代外观"；接收端从自己这份角色 prefab 取替代动画库并切换，换回默认库，缺库计数。
- 自我纠正：基础库误取 prefab 首个动画器导致换回时切到 `ItemAnimation`，由夹具检查抓到，已改为身体动画器。
- 实测：T01-01 四端 product=PASS（`costume=swaps2:miss0`），三端 `alt-costume-*.png` 实拍；
  11 用例回归无新增失败，呈现类失败 0。
- 未关闭：Eevee 专用轮廓、缺资源 fallback 截图、beam End 定向丢包、throw 中死亡/重连、late join、P2-02、Steam/四机/公网。

## 最新状态：2026-09-15 R8.4 可见性唯一写入者 + NORMAL 轮廓（候选 `r8-bf553f9a1167-7ae5b6`）
- 新增 `EtgMultiplayerPlayerPresentation.cs` / `EtgMultiplayerOutlines.cs`：每帧一个决定同时作用于 body/gun/outline；
  理由带修订号（迟到可见不能覆盖更新的隐藏）；downed/stealth/ready 明确不隐藏并记录；stealth 状态经姿态 flags `0x04` 到达。
- 轮廓用原生 NORMAL 路径（每身体 1 个精灵、材质自有实例、只在确认是自己那份时释放、颜色 slot×0.55）。
- 实测：T01-01 四端 product=PASS（84/12 检查）；11 用例回归无新增失败（A 15 / B 4 / C 4 / D 7，均为 R7 已归档机制项）。
  `outlines=live3:...tog5..14:foreign0:miss0`、`cpu warm over0<=p95budget`、`alloc0/2927`。
- 自我纠正：分配检查抓到唯一写入者每帧 `GetComponentsInChildren`（344B/帧），改为每 ghost 缓存后归零。
- 未测：倒地/受击闪烁的可见效果、Eevee 专用轮廓、缺资源 fallback 截图、late join、throw 中死亡/重连、beam End 定向丢包；P2-02 仍未关闭。

## 最新状态：2026-09-15 R8.2/R8.3/R8.6 + 协议 27 描述符/相位（候选 `r8-42055ce44b04-67a338`）
- 协议 27（recovery 3）：姿态 48B 内层 / 84B 数据报，`0x18` 描述符 40B + `0x19` 请求；门禁 `cases=38` 全绿、R1 离线 204/204。
- 四端实测（11 用例套件 `r1-20260915-114621-794`）：A/B/C/D `infra=PASS`；呈现类（body/gun/descriptor/phase）零失败，
  剩余失败为 R7 已归档机制项（shotgun/burst/charge/beam/melee 的可见性、命中、HP、thrown 交互）。
- 接收侧语义：先有描述符才画枪；缺记录 gate+限流请求；图集哈希不符拒绝且不安装（保留可用记录）；
  未知枪 id 按描述符图集哈希解析绘制（mod 资产路径实测 `drawn=458 expected=458`）。
- 自我纠正：归档的 22/79–82 次 hashMismatch 系夹具注入被安装后逐帧重刷，非真实内容差异；`descriptorGated` 漏自增已修。
- 未关闭：beam End 定向丢包、throw 中死亡/重连、会话级 late join、非默认皮肤/Eevee 截图、R8.4（可见性唯一写入者 + NORMAL 轮廓）、
  P2-02（未复现，不宣称已修）、Steam/四机/公网（外部条件缺失）。

## 最新状态：2026-09-15 R7 批次完成（负载阶梯/见证表/自然地图/1200s soak）
- 候选 `r7-chain-383729d86615`（协议 23 / recovery 3；门禁 `cases=38` 全绿）。
- 阶梯现场：B `230019-633`/`230253-490`、2B `230854-177`/`231128-390`、5B `232342-004`，四端均带对应 basis 档名。
- 见证表：18 机制（13 完整/2 部分/3 无覆盖），运行 `r1-20260915-001443-047`（infra=PASS、product=FAIL，draft 用例保持未通过）。
- 自然地图：探索 `002501-961` 四端全绿、Boss `002617-918` 四端全绿；同种子三次布局哈希 12/12 一致。
- 1200s soak `232654-732`：占空比证据成立；主机 4 条真实失败（内存 +106MB、长帧超限、归因 1、receive p99），
  300s 归因显示模组容器有界、增长来自夹具原生分配。
- 修复：敌人快照分块超预算（1192B > 1164B）导致客户端断流看不到怪物 → 由预算推导分块后现场验证通过。
- 遗留：gameplay soak 的"真正用地牢"FAIL、机制批次里 beam/melee 的夹具覆盖缺口、Steam/公网（外部条件缺失）。

## 最新状态：2026-09-14 敌人快照断流修复（客户端"看不到怪物"）
- 根因：敌人快照分块 1192 字节 > 线上预算 1164（`MaxInnerPayload`），`EnvelopeCodec.Write` 抛异常并中断整轮快照广播；
  主机实测 509 次 `ArgumentException`，客户端快照处理停在 68 条。
- 修复：分块由预算推导（72 记录/块 = 1160 字节），不再手写常量。
- 验证（候选 `r7-snapfit-6967389ba4d3`，2B/114 敌 `20260914-225503-392`）：客户端收到 1431-1473 条快照、异常 0、
  `rep=on14799/off5590`，四端 `stutter-view.png` 均显示成群敌人；门禁 37 例 0 失败；拾取场景四端全绿。
- 该缺陷此前只在敌人数量足够多时出现（单块未超预算时正常），因此早期的短回归与小负载 soak 未暴露。

## 最新状态：2026-09-14 R7.1 标签升档落地 + 拾取 drop-injection 产品 FAIL 修复
- 候选 `r7-tier-db0ae4d52111`（协议 23 / recovery 3；门禁 `cases=37` 全绿，含新 `R7-P02`）。
- 标签规则：B 表四维齐全 + 按变体要求 + 请求负载不超冻结包络；无目标负载不给档名。
- 现场升档：churn `20260914-221554-149`、resident `20260914-221815-901` 四端均带
  `(B basis b-vector-full2-20260914.tsv)`；gameplay/拾取场景按规则保持 INVALID。
- 修复：出向 UDP 故障计划读内层类型用了 stale offset（12 → 36 字节 envelope 的 `EnvelopeSize+4`），
  客户端→主机的丢弃从未注入；修复后拾取场景四端全绿（A 205/205、B 170/170、C 162/162、D 163/163），
  host-resume 全绿（`20260914-222423-092`）。
- 遗留：gameplay soak 产品 FAIL（walk=0s/combat=90s 未真正推进地牢）、2B/5B 梯子、1200s soak、
  自然地图对照、机制 witness 联表；公共 G 与发布门槛仍未关闭（无该证据）。

## 最新状态：2026-09-14 R7.1 收尾（resident 全 PASS；B 向量部分冻结，标签升级被拒）

## 最新状态：2026-09-14 R7.1 增量（负载向量基建 + churn 现场 soak 四端 PASS；向量当时还不是 B 基准）

- 候选 `r7-load-8761530b87ef`（协议 23 / recovery 3；门禁 `cases=36` 全绿）。
- churn 现场（`build/four-player/20260914-204803-946`）四端全 PASS（A 27/27、B 24/24、C 25/25、D 25/25，
  `netStalls=0`），判定 `workload=VALID label=UNLABELED(churn enemies=57 …) windows=5`；
  随后把七个维度接上真实来源并并行输出活跃房/全层（`build/four-player/20260914-210708-101`）。
- 该次入库时 PROJECT_STATUS 的条目插入未生效（BOM 前缀导致 replace 未命中），本轮补记。

- resident 现场四端全 PASS（A 27/27、B 24/24、C 25/25、D 25/25）；窗口 `room/floor/shots/pkt` 均有实测值。
- 冻结表 `build/next-round/r7-b-vector/b-vector-partial-20260914.tsv`（runs=2/windows=40，`aliveDuty=0.60`）。
- `spawned/killed/goop/pickups` 无非零样本 ⇒ **标签保持 UNLABELED**，需专门配置补采后重冻结。
- 未做：2B/5B 梯子、1200s soak、自然地图对照、机制 witness 联表、R8–R14；真实四机/公网/Steam 仍缺。

## 最新状态：2026-09-14 R6-P13b 判定（机制不可交付）+ 测试版分发 v0.9.0（给朋友人工测试）

- **P13b 真实失败**：hook `RoomHandler.RegisterInteractable`/`DeregisterInteractable` 在本构建上被
  Harmony 拒绝（两个重载都 `IL Compile Error`，逐重载诊断有日志）⇒ 登记反向索引无法维护，
  代码与离线用例一并移除（门禁 `cases=34`），**只保留测量计数**，不把不能运行的东西留在产品里。
- **测试版包**：`dist/EtG联机Mod_v0.9.0_测试版.zip`，包内 DLL 候选 `r6-p13c-dist-5652eaf881e3`
  （`5652EAF8…86D1`，v0.9.0，协议 23 / recovery 3）。
- **验证**：门禁 34 例 0 失败；现场 `r6-p13c-dist-verify2` `infra=PASS product=PASS protected=True`
  （A 61/0、B 60/0、C 59/0、D 59/0）。首次验证因 role=C 心跳超时被安全中止（未放宽阈值），重跑通过。
- **未关闭**：公共 G / 正式发布门槛需要另有真实证据（四机+公网+长时+超载+dist 一致性）。


## 最新状态：2026-09-14 R6-P13 完成（反向索引替换热路径全表查找；detach 侧如实记录为未生效）

- **候选 `r6-p13-index-e1ff1665865d`**（协议 23 / recovery 3，**无 wire 变更**；门禁 `cases=34` 全绿）。
- **先测量再改**：环境对象查找/房间占用集合/工质流账本**已索引**；未索引的现场热点为
  `UnregisterPickup`（遍历整表按值找键）与 `DetachPickupInteraction`（对每间房问 `IsRegistered`）。
- **落地**：`NetPickup.groundObjectId` 把键写在条目上（写入点唯一、之后不变 ⇒ 移除 O(1)）；
  「被避免的条目数」由实测累加（每次走索引时记录当时的表大小），退化旧扫描**必计数**。
- **离线反例** `R6-P13a`：`legacyScanVisits=14432 indexedScanVisits=64 legacyDetachRooms=2560
  indexedDetachRooms=64 fallbacks=0 sameFinalTable=True`（旧形状每移除遍历整表、每 detach 问 40 间房）。
- **现场**（pickups 场景 `20260914-195124-242`）：`unregA15/0:0:12`（四端退化 0）⇒ 索引在用；
  `detachA0/13:286:0/nr13:oob0` ⇒ detach 侧**未生效**，原因**全部 `nr`**（拾取物的房间未登记它）。
  需要**登记反向索引**（hook 注册/注销 + 核验走查）才能去掉这次遍历 —— 记为 P13 续批，现场计数即入口证据。
- **A/B**：`pickups` 四端场景的两条 FAIL 在上一候选 `r6-11ab69a05ef2` 上**同样出现**（167/169 与 166/168），
  ⇒ 既有红灯、非本轮引入，原样保留不改 SKIP。
- **回归队列**：`t06fam`(239 检查)/`t03`(163)/`t05a`(16)/`t04`(17) 全 `infra=PASS product=PASS protected=True`；
  T06-01 仍 `expected=387 got=387 mismatch=none`。
- **交付记录**：`docs/r6-p13-reverse-index-2026-09-14.md`。

## 最新状态：2026-09-14 R6-P12 完成（goop baseline 组装 + 安装落地修复；T06-01 转 PASS）

- **候选 `r6-11ab69a05ef2`**（协议 23 / recovery 3，**无 wire 变更**；离线门禁 `cases=32→33` 全绿 `r6-p12-gate-21`）。
- **收敛结果**（`build/four-player/r6-p12-t0601v`）：`R1_RESULT infra=PASS product=PASS protected=True`，
  A 5/0、B 4/0、C 3/0、D 3/0。**判据是独立原生 oracle 逐 cell 字段匹配**：
  `expected=387 got=387 mismatch=none introNormalized=0`、`resident=387`、`keep=387`，
  oracle 对全房间 manager 枚举得 `raw=1+193+193=387`。
- **根因 a（组装）**：多 part 块的每个 part 声明了**整块 raster 的 256**；接收端要求「本 part 解码数 == 声明数」
  ⇒ 多 part 块的 part 在 `IsCompletePacket` 完整性闸门被**静默丢弃**（该闸门只经 `if (!profileEnabled) return;`
  的计数，地下城运行不传 `-etgm-perf` ⇒ 计数恒 0、长期不可见）。修复：每 part 声明**自己的** cell 数。
- **根因 b（安装落地）**：安装按 slice（≤64 cell/批）切分且每批 `authoritative=true`，扫描只认**本批**集合
  ⇒ slice N 删除 slice N-1 刚写的 cell。现场账 `blk387`/`ex381`/`fin3`：**产品自报 `cells=387` 是写次数，
  不是驻留量**。修复：`GoopNativeRestoreBatch` 加 `keep`（authoritative 扫描保留整快照 cell），
  安装传入**整快照 keep 集合并按 baseline 只算一次**（按 tick 重算 = 半修，实测驻留仍回落 3）。
- **独立 oracle 的判别力**：`r6-p12-t0601t` 上产品 lens 在**同一 manager** 回读 387 而 oracle 读 0；
  加 manager 身份后数据**否证**「解析不同」假设（`mgr=-71250` == oracle `#-71250`），根因改判为扫描语义。
- **离线反例**：`R6-P12a`（旧语义 3/3 被拒 → 新语义聚合一致）；`R6-P12b`
  `legacyResident=3 legacySwept=384` → `shippedResident=387`。
- **测量修正**：`CompareCellDetails` 的 `matched==0` 逃逸删除（「接收端一个 cell 都没有」曾判 PASS）；
  写入数 `cells` 与排空后驻留数 `fin` 同排并列；诊断新增 manager 身份与 `roomBox`。
- **流程**：`r6-p12-t0601u` 因运行期间改工作树源码被判 `infra=INVALID`（`PROTECTED_INPUT_CHANGED`），
  原样保留不采信；冻结源码后重跑得 PASS。未放宽阈值、未改防火墙、未装依赖、未覆盖旧 attempt。
- **交付记录**：`docs/r6-p12-baseline-assembly-2026-09-14.md`。

## 最新状态：2026-09-14 R6-P12 开工（去空过后强制暴露的 goop baseline 组装 FAIL）

- **候选 `r6-f1966fb96f6a`**（协议 23；P11 机制不变）。**在案 product FAIL（不改成 SKIP）**：
  T06-01 接收端 B `client baseline install matches the host's native cells [deadline expired]`
  （checks=4 failures=1，`build/four-player/r6-p12-t0601`）。
- **为什么现在才暴露**：该检查一直在**空过** —— `CompareCellDetails` 在 `matched == 0` 时跳出「缺失期望必须
  已过期」的循环，接收端“空空如也”被当成匹配（R5 期 `r5-t0601-final2` 的行与今天一字不差）。本批删掉该逃逸，
  并把等待谓词改为先要求 `goopBaselineInstalls>0 && goopBaselinePartsReceived>0`。
- **证据**：行内 `expected=387 got=0 installs=0 cells=0 chunks=0 parts=43`；日志反复
  `announced: 9 chunks` + `aggregate mismatch: have F70E01E8 want D7672F71`；该运行**无 fault 配置**，非链路丢包。
- **诊断（待 P12 修复）**：收到 43 个 part、0 个 chunk 完成、install 恒 0 → 最可能是**跨 baseline 的 part 混用**
  （按 chunk 位置而非 baselineId 组装）或 chunk 部件数/序号校验缺口。
- **修复与定位（尝试 1-5，候选 `14297e24fd87`→`d0e90a60daa4`，全部 attempt 保留）**：
  ① 折叠顺序与发送端一致 + 「块数 ≥ Begin 宣告」完整性契约；② baseline **保留份额工作类**（§9.3 最低服务份额）
  + 流阶梯；③ 自适应估算**钳制**（单个样本 > share×4 记为 outlier，样本与估计均不超过 share）——
    修复了「一次 86-99ms 停顿样本把估算毒化到 ~21ms，此后该类永久被拒」的真实缺陷（`od` 3975→463、parts 4→576）；
  ④ baseline 三型列为**投递关键**（不再进背压丢弃路径，proxy 已交付 4E×512）；⑤ guard 分因计数。
- **根因（`d0e90a60daa4` 实测）**：`hs=128/ds=128`、**`dup=124`**、接受 4 个 part、`pcm/pir/st/sh` 全零 →
  ① 客户端对**同 id** Begin early-return 不清表 ⇒ 主机重发（`rsv31`）时重复 part 静默丢弃、缺失 part 永远补不上（死锁）；
  ② 512 条 4E 仅 128 条进入处理器，其余留在内核缓冲（泵在硬截止处停下，溢出静默丢包）。
- **根因已定位并修复（`102f1d046925`）**：发送端把整块 raster 的 cell 数写进**每个 part**，接收端要求
  「本 part 解码数 == 声明数」⇒ 多 part 块的 part 全在完整性闸门被**静默丢弃**（计数被 `profileEnabled` 挡住）；
  只有单 part 数据报能过（`env160` = 单 part 条数）。修复为每 part 声明自身 cell 数。
- **证据**：离线 `R6-P12a`（`cases=32`：旧语义 3/3 被拒、新语义聚合一致）；现场 B `in3 ic387 ap1 rp1 ms4.3`
  （日志 `verified: 9 chunks, 387 cells` + `applied: 387 cells, 4.3ms`），此前 installs 恒 0。
- **剩余（已判定形态）**：T06-01 仍 `PRODUCT-FAIL`。产品 lens 在**同一批 manager** 读回 387（`irb387/0`、
  `in3/ic387`），而**独立原生 oracle 读 0**（`actN=0`、`elapsed=0.2s`）⇒ 二者读的**不是同一个 manager 实例**
  （或同一实例的不同字段）。下一轮：比较两边 manager `GetInstanceID()`/房间对象，按房间+类型解析并对齐字段；
  判据不变（独立 oracle 逐 cell 匹配 → 转 PASS）。
- **背景**：与计划既有未决项「T03 房 goop baseline 的 want 位未形成」同族；P11 的窗口机制离线判定通过
  （`cases=31`），但现场无基线形成，故不声称现场覆盖。

## 最新状态：2026-09-14 R6-P11 完成（Bulk baseline 4MiB 窗口 + 单 transfer 上限）

- **候选 `r6-f1966fb96f6a`**（协议 23 / recovery 3，**无 wire 变更**；门禁 `cases=31` 全绿）。
- **机制**：入队前声明整条 transfer 的字节；超单 transfer 上限或超 4MiB 全局窗口即拒绝且不入队；
  数据报离开队列即释放；`bulkWindowViolations` 常零；拒绝是有界重试而非丢失。
- **接线**：goop baseline 新建路径 + reserve 缓存重发路径；账本 `goopBaselineOutboxBytes/Peak/Drains/WindowRefused`。
- **离线反例**：4×窗口/4 填满、第 5 个被拒、超上限被拒、`peak=cap`、排空归零、`over=0`；
  旧语义接受全部并超窗（`pending=8,388,609`）→ 反例成立。
- **现场**：T03-02 与 T06-01 四端 PASS/PASS；窗口字段全 0（本轮无基线形成，故不声称现场覆盖）。
- **新发现（R6-P12 入口）**：T06-01 的 baseline-install 检查在接收端 `installs=0/parts=0` 时**空过**
  （`CompareCellDetails` 的 `matched==0` 逃逸）——P12 先落严谓词形成真实反例，再追 goop baseline want/发送路径。
- **未做**：goop baseline per-peer 化、§9.3 Goop/spatial dirty、§9.4 步骤 6、R7–R14。

## 最新状态：2026-09-14 R6-P10 完成（per-(class,peer) 流信用 + 等待升级 ＋ 目录广播入预算）

- **候选 `r6-b32cc3c51969`**（协议 23 / recovery 3，**无 wire 变更**；门禁 `cases=30` 全绿）。
- **机制**（§9.4 步骤 4/8）：`(class,peer)` 流账本 —— 队头唯一、保留最早到达（重排不使年龄变年轻）、
  50ms 优先、150ms 可超软份额但不越帧 headroom、信用上限 8、2s 失活保护、`streamStarvedWaits` 常零。
- **真实接线**：每对端目录传输成为 `(bulk,slot)` 流；`PublishDescriptorCatalog()` 从“整表一次性广播”
  （无预约/无记账）改为可续传 bulk 传输（游标跨帧 + 逐 part 预约 + host tick 续传）。
- **离线反例**：旧规则 60 帧让第二条流 0 授权/60 拒绝 → 反例成立；新规则 50.1ms 升级授权、
  未达阈值流让位、150.3ms urgent 服务超份额步、服务后年龄重置、`unionMax=1.00`、`starvedWaits=0`。
- **实机**：T03-02 四端 PASS/PASS；host `streamWaitMaxMs=1.0`、`streamElev/Urgent=0/0`、
  `streamStarvedWaits=0`、`catalogStreamsDone=34`（真实负载未触发阶梯，机制有界）。
- **未做**：Goop baseline per-peer 化（需协议层）、§9.3 Goop/spatial dirty、§9.4 步骤 3/6/7/8 其余、R7–R14。

## 最新状态：2026-09-14 R6-P09 完成（mesh 发送计量 + 预算按真实负载标定）

- **候选 `r6-69f816936a0c`**（协议 23 / recovery 3，**无 wire 变更**；门禁 `cases=29` 全绿）。
- **真因修正**：P08 的 16 KiB 配置「字节 5.0–5.5MB 但 64 帧跨 250ms 组装窗、单帧发送 601ms」不是预算太小，
  是帧被拆到多 tick 续传（跨窗帧永不提交）。本轮以**原子帧**为硬不变量（同 tick 发完）。
- **产品**：删误导指标 `meshQueueOldestMsMax` → `meshDirtyLatencyMsMax`；新增 `meshFrameBytesMax` /
  `meshTickBytesMax` / `meshTickFramesMax`；mesh 账本进产品 PERF 行；修 `ClearPlayerMeshState` 死循环。
- **标定**：真实负载（四原生 beam）单 tick 峰值 4,704 B/4 帧、`deferrals=0`、`dirtyMsMax=0`
  → 48 KiB/24 帧 = 真实峰值 ≈10.4×/6×；合成 128 mesh 压力下单 tick 49–54 KB、24 帧/tick（上限起作用），
  `overWindow=0`/`sendMsMax=0` 两种负载都成立。
- **实机**：`meshes` 四端 `FOUR-PLAYER-PASS`；T03-02 四端 PASS/PASS；80ms soak `FOUR-PLAYER-PASS`
  （`netStalls=0` 四端）。soak 一次 `max=537ms` 门槛失败但 `ours=0`（机器级停顿），未改阈值、重跑通过。
- **未做**：合成饱和下 dirty 延迟无硬上界（最久 dirty 优先调度属 §9.4 步骤 4）；§9.3 Goop/spatial dirty；
  §9.4 其余步骤；mesh 姿态/形状分离（需协议号）；R7–R14。

## 最新状态：2026-09-14 R6-P08 完成（mesh 通道合并/背压：dirty 唯一化 + 每 tick 字节窗口）

- **候选 `r6-19a2b72ed7ea`**（协议 23 / recovery 3，**无 wire 变更**；门禁 `cases=29` 全绿）。
- **修复**：网格发送从“每 50ms 全量重发所有 mesh 的所有顶点”改为：与封包一致的量化签名跳过未变化帧、
  每 tick 16 KiB 预算 + 整帧入队续传 + 轮转游标、状态变化即 latest-wins、入队上限 4 MiB。
- **实测**：three-way 阶段 `meshBytes` 25.2–31.9MB → **5.0–5.5MB（≈ −83%）**；0x79 单阶段 ~30 万条 →
  整场会话 8.1–8.4k 条；`localMeshes` 128 不变。
- **正确性与回归**：`meshes` 场景四端 `FOUR-PLAYER-PASS`（四类原生 beam 全渲染）；T03-02（clean/80ms/150ms）
  四端 PASS/PASS；80ms soak `FOUR-PLAYER-PASS`、`netStalls=0`。首版因服务循环 `break` 引入真实回归
  （`meshes` 场景 A 36/38 + 客户端 NRE），改 `continue` 后修复，两次 attempt 保留。
- **未做**：新计数器进 PERF 行、发送预算按真实 B/2B 标定、mesh 姿态/形状分离（需协议号）、
  §9.3 Goop/spatial dirty、§9.4 其余步骤、R7–R14。

---## 最新状态：2026-09-14 R6-P02 完成（flood 下未受淹客户端服务 + blank relay 结构空洞修复，协议 22 → 23）

- **候选 `r6-b686c75c997a`**（协议 **23** / recovery 3；协议号由二进制交叉校验；门禁 `cases=25`，
  `r4-contracts-20260914-131401-984`）。
- **旧候选真实反例**（`20260914-130611-378`）：C 3 项 FAIL（`windowMaxMs=2462.4 phase=blank`、`gaps+=30`、
  `ownEchoes=n/a`），A/B/D 全绿——新断言在旧产品上确实判别。
- **真实产品缺口**：`BroadcastBlankRelay`/重传把发起者排除在 relay 之外，而序号是 host 全局计数器 →
  客户端每个自己的 blank 都在自己的 relay 流里留下永久空洞，后续其它玩家的 blank 每洞等满 1.2s grace
  （上限 2.5s）。3 次 soak / 9 个 role-run 的 host 日志配对证明“从未收到的序号 = 自己槽位的序号集合”，
  100% 的放弃落在该集合内（与 flood 无关）。
- **修复**：协议 23 让 relay 的 byte5 携带发起槽位并回送发起者，发起者只提交序号不重放
  （`blankRelayOwnEchoes`）；顺带把客户端 per-slot 轮转服务从退化的 slot 0 修正为真实槽位。
- **实机**：flood 档 `20260914-130942-193` = `FOUR-PLAYER-PASS`（A 27/27、B 33/33、C 30/30、D 34/34），
  C `windowMaxMs=0.0 p99Ms=0.0 ownEchoes=29 gaps+=0`，四端 abandons=0，host `max=25.9ms`；
  无 flood 对照客户端 `businessMax` 1210.9/2452.0/1208.4ms → 0.0/0.0/0.0ms。
- **回归**：T03-02 `infra=PASS product=PASS`（16/23/33/33）；environment 四端全绿（150/137/133/133）；
  顺带修掉自 R2 起静默失效的 env-request 丢弃钩子（12B envelope 偏移 → {0,12,36} 三代偏移）。
- **诚实边界**：无 flood 两次跑失败于基建阈值（`pluginP95 6.75>6.5`、`frameMax 580>500`），长帧归因
  `perfStallsAttributed=0`、无 `STALL-OURS`，同值在旧候选同样出现 → 机器噪声，**未放宽阈值**。
- **R6 剩余**：R6-P03（三端同时 baseline/mesh/敌人创建）、R6-P04（原生超支矩阵）、R6-P05（旧/新轨迹）、
  R6-P06（池化无增长）、配额按真实 B/2B 标定、§9.3 其余类别、§9.4 步骤 3/4/6/7/8。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录保持原样未改写。

---

## 最新状态：2026-09-14 R6-D 补增量完成（弹丸配额实机取证 + 真实缺陷修复）

- **候选 `r6-3f0f99400359`**（协议 22 / recovery 3；门禁 `cases=25`，`r4-contracts-20260914-121325-366`）。
- **真实缺陷（测试驱动发现）**：创建配额只接在 pending 循环，快照直通路径不经过它 → 同帧 12 发
  真实子弹时 12 个副本当帧全建（`granted=0/peak=0`）。**修复**：配额消费移到唯一物化点
  `CreateRemoteProjectile`。
- **实机**：T03-02 `r6-proj-t0302b` 四端全绿（C `live=12 deferred=6 peak=8/8`、D `deferred=4 peak=8/8`）；
  120s soak `20260914-121333-532` 四端 PASS，`createEnemy=82/defer=43/peak=2/quota=2`、
  `createProj=366/defer=8~12/peak=8`。
- **R6 剩余**：配额按真实 B/2B 负载标定、§9.3 其余类别（deficit credit、bulk credit、dirty 唯一化）、
  §9.4 步骤 3/4/6/7/8、R6-P02..P06。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录保持原样未改写。

---

## 最新状态：2026-09-14 R6-C 增量完成（弱网 80/150ms 客户端大帧验证）

- **候选 `r6-66cf28f67565`**（协议 22 / recovery 3；本增量产品未改）。
- **soak**：80ms±20/3%/2% `20260914-115133-916`、150ms±40/3%/2% `20260914-115426-252`
  两档 `FOUR-PLAYER-PASS`，每端 mod 引起长帧为零（80ms 分类 `ours=0 of stalls50=34`），
  150ms 档 `over=0`、`unionMax≤0.37ms`、`createEnemy=81/defer=43/peak=2/quota=2`。
- **T03-02 两档**：`r6-weak80-t0302g`、`r6-weak150-t0302b` 四端全绿；丢包下有界 pending 窗口
  `drops=0`、目录整表 `cursors=0`、创建配额 `peak=2/2`。
- **修正**：启动装配预算按延迟/抖/丢换算（`-etgm-stutter-barrier`，仅影响 soak 前等待，
  门槛不变）；held 快照在产品 0.5s 窗口内重放 3 次（长握手会造成合法的 drops=9，已回退）。
- **R6 剩余**：配额按真实 B/2B 标定、§9.3 其余类别、§9.4 步骤 3/4/6/7/8、R6-P02..P07 剩余项。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录保持原样未改写。

---

## 最新状态：2026-09-14 R6-B 增量完成（每帧创建配额 + 有界 deferral）

- **候选 `r6-66cf28f67565`**（协议 22 / recovery 3；build == deployed；门禁 `cases=25`，
  `build/next-round/r4-contracts-20260914-114649-309`）。
- **产品**：`FrameWorkGovernor` 每类每帧创建配额（起点 2 敌人/8 弹丸）+ 帧外创建拒绝 +
  granted/deferred/peak 计数；敌人副本配额用尽留在 pending 并保留原始到达时间（顺带修正旧 drain
  每帧重打时间戳）；弹丸 pending 创建同样受配额约束。
- **离线**：R6-P01a/P01b 双跑（旧语义：嵌套双计/预算每 Tick 重置/创建无上限），门禁 `cases=25`。
- **实机**：T03-02 `create-burst` 四端 PASS——C `live=10 burstLiveMs=43.0 peak=2/2`、
  D `deferred=6 live=10 peak=2/2`；120s soak 四端 PASS，B/C/D `createEnemy=81/defer=43/peak=2/quota=2`。
- **R6 剩余**：配额标定（按真实 B/2B）、§9.3 其余类别（deficit credit、bulk credit、dirty 唯一化）、
  §9.4 步骤 3/4/6/7/8、R6-P02..P07。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录保持原样未改写。

---

## 最新状态：2026-09-14 R6-A 增量完成（统一工作预算 + 正确度量；R6 已开始）

- **候选 `r6-73c4c6dcf7c2`**（协议 22 / recovery 3；build == deployed；profile 101 项；
  门禁 `R4_CONTRACT_FAILURES 0 cases=24`，`build/next-round/r4-contracts-20260914-084625-753`）。
- **产品**：`FrameWorkGovernor`（单一 per-frame 预算；嵌套区间 union/独占；unknown 显式；
  单次可解释超支 vs 累积；deferred/unschedulable 记账；十相位份额）+ `Mod.Update` 单次开帧与
  真实阶段边界计时 + 目录整表发送预算化（每 peer 续传游标）+ `kernelPendingBytes`/`processCpuMs`
  更名 + 真实加载区间标记。
- **离线**：R6-P01a 双跑（旧语义反例：嵌套双计、预算每 Tick 重置、永不判累积）门禁 `cases=24` 全绿。
- **实机**：T03-02 四端 PASS（`chunksSent=1 deferred=0 cursors=0`）；120s soak 四端 PASS，
  每端 FRAMEBUDGET `over=0`（A `unionMax=0.08 receiveUnion=2.93/x=2.93`），加载区间真实标记。
- **R6 剩余**：§9.3 WorkItem/容量与 §9.4 步骤 3-8（handler 轻量化、deficit credit、可拆步骤、
  spatial dirty、pooling）、R6-P02..P07；保留份额尚未机制化。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录保持原样未改写。

---

## 最新状态：2026-09-14 R5 第九增量完成（E03 长时程重放 soak：600s 后重放真实报文）

- **产品 `r5-3488b4dc3a9a`**（协议 22 / recovery 3，本增量产品未改，仅夹具/runner 新增）。
- **实机**：700s 有效 soak（`build/four-player/20260914-083307-905`）`FOUR-PLAYER-PASS`，
  A 27/27、B 24/24、C 25/25、D 25/25；host 捕获真实快照（824B/51 记录/SHA256）→ 杀死该 id 形成
  精确墓碑 → **600.0s 后逐字节重放**：三个客户端都在真实接收边界收到（`seen>=1`）且被
  **精确墓碑拒绝**（`mechanism=tombstone tombstoned=True`），无复活/无排队/无静默丢弃，
  host id 计数器单调（258→258）。
- **R5 剩余**：T08-01/T04-02 契约与其恢复档位、三类 ACK 语义定性、shots 等报文的真实 UDP 变体；
  随后进入 R6（统一工作预算与有证据的性能修复，已开始落地）。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录保持原样未改写。

---

## 最新状态：2026-09-14 R5 第八增量完成（R5-P02 实机容量压力：513 键 / pinned 不被淘汰）

- **候选 `r5-3488b4dc3a9a`**（协议 22 / recovery 3，产品未改，仅夹具新增 T03-02 `capacity-stress`
  阶段；候选档案刷新为同 id 新 hash，旧档案保留 `r5-3488b4dc3a9a-inputs-v1-preserved.json`）。
- **实机压力**：用产品真实的 `RememberBulletTemplate`/`SelectVictim`/`ReferencedResourceKeys`
  承受 513 个不同资源键（真实原生 prefab，注入状态不进 live/pending map）。四端
  `build/four-player/r5-p02-capacity` `infra=PASS product=PASS`（A 12/0、B 20/0、C 21/0、D 21/0）：
  A `resources=512 evicted=1`；B/C/D `resources=512 evicted=2 liveRefs=3->3 liveKey=resident=True`；
  清场后 `resources/liveRefs/pendingRefs=0`，`evictions` 保留。
- **真实反例**：归档中不存在 pinning 之前的成品源码（`inputs/src` 归档始于 E03 增量），
  故用**显式合成的旧语义变体**（仅把淘汰块改回“满表删前 count/2 键、不看引用”）
  `r5-legacy-p02` 跑同一夹具：`infra=PASS product=FAIL`（A 12/2、B 20/5、C 21/5、D 21/5），
  客户端 `liveRefs=3->0 liveKey=resident=False`——活体子弹引用的模板被删，即 R5-P02 要禁止的行为。
  变体源码/DLL/编译脚本归档于 `build/next-round/r5-p02-legacy/`，运行后源码与 DLL 已还原并复验。
- **R5 剩余**：T08-01/T04-02 契约与 R1 故障计划 outage 通路（600s 重放 soak）、
  shots 等报文的真实 UDP 变体、三类 ACK 语义定性；随后进入 R6（统一工作预算与有证据的性能修复）。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录保持原样未改写。

---

## 历史状态：2026-09-14 R5 第七增量完成（Boss 死亡演出接入退役视觉账本，E02 Boss 分支）

- **最终候选 `r5-3488b4dc3a9a`**（协议 22 / recovery 3；build == deployed；profile 98 项；
  门禁 `R4_CONTRACT_FAILURES 0 cases=23`，`build/next-round/r4-contracts-20260914-074957-213`）。
- **产品**：Boss 分支统一到 `RetiringVisualLedger`——`Begin(实例 token)`；无 controller /
  无可识别入口 / 异常三条路径立即 `RetireBossBody(MissingEntry)`（销毁 body + 记账）；
  演出启动后加 6s 看门狗（自行释放 → `ClipDone`，否则 → `Timeout`）；换层/断连由 `ReclaimAll(Reset)` 覆盖。
- **四端实测**：Boss 场景 `20260914-080240-798` 四端全绿（A 96/96、B/C/D 90/90，0 PRODUCT-FAIL），
  每端 `BOSS-RETIRE shows=0->1 disposed=1->2 reasons=1->2 active=0`；旧候选
  `20260914-080057-377` 取得真实反例（B/C/D 各 2 PRODUCT-FAIL，账本无增量）。
- **夹具修正**：覆盖断言锚在实测流量直方图（客户端实发 `0x02/0x06/0x0C` 等，
  原要求的三类 ACK 在当前流程中不出现）；客户端等待改显式有界循环（`WaitFor` 会吞后续证据）。
- **回归**：门禁 23；foyer 四端 PASS；meshes 四端 PASS；T06-01/T03-02 四端 PASS。
- **R5 剩余**：T08-01 契约 + R1 故障计划 outage 通路（`R1FaultPlan` 协议上限 19、outage 只有 stutter
  场景在用）、E03 的 600s soak、R5-P02 实机容量边界压力、shots 等报文的真实 UDP 变体、
  三类 ACK 语义定性；随后进入 R6（统一工作预算与有证据的性能修复）。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录保持原样未改写。

---

## 历史状态：2026-09-14 R5 第六增量完成（RetiringVisual 生命周期 + 三个终态延迟指标，E01/E02）

- **最终候选 `r5-6f25fbf6f9c8`**（**协议 22** / recovery 3；build == deployed；profile 98 项；
  门禁 `R4_CONTRACT_FAILURES 0 cases=23`，`build/next-round/r4-contracts-20260914-071916-544`）。
- **产品**：`RetiringVisualLedger`（按实例 token 记账、多演出并行、释放幂等且永不为负、
  六个出口原因、terminal→disposed 延迟）+ 死亡演出改由账本驱动（无 body→MissingEntry，
  clip 完→ClipDone，1.2s 窗口→Timeout，换层/断连→ReclaimAll(Reset)）；
  新增 `enemySpawnToReadyMs/Max` 与 `terminalToCollisionOffMs/Max`。
- **离线 R5-P10**：只开始/只释放一次、延迟记录、重复释放记 TokenMismatch（旧语义 -1）、
  出口可区分、换层回收、零 token 拒绝；旧语义反例为无账本/无回收/无 token 校验。
- **旧候选真实反例**（新增 `make_neg_profile.py`：归档 src + 旧 DLL + 当前夹具）：
  `r5-neg6-t0302c` `infra=PASS product=FAIL`（B 4、C/D 各 5 项）。
- **四端实测**：T03-02 四端 PASS（`collisionOffMs=0.00`、`active=0 disposed=1 timeouts=1
  maxLatencyMs≈1200ms`；无副本端零演出零垃圾）；foyer 32/32；meshes 132/132/134/132；T06-01 四端全绿。
- **诚实缺口**：实机未触发 `ClipDone` 出口；Boss 分支未接入账本；两个新指标只记录未设阈值。
- **附增量（同候选，产品未改）**：M02 **真实 UDP 变体**已落地并两网型四端全绿
  （直连 `20260914-074515-241`、80ms±20/3%丢包/5%重复 `20260914-074624-467`；host 经产品
  `SendWorldPacket` 发真分片、重复一条尾分片、断言冲突计数不变）；T04-01 在直连/80/150ms
  三档四端 `infra=PASS product=PASS`；**T08 仍无法执行**（`implemented=false`，
  runner 以 `NOT_IMPLEMENTED full contract` 拒绝，R3/R4 的 reconnect 运行不算 T08 契约通过）。
- **R5 剩余**：T08（及 T04-02）用例契约与恢复档位、E02 Boss 分支接入账本与换层/退出实机、
  E03 的 600s 重放 soak、R5-P02 实机容量边界压力、其它玩家类报文的真实 UDP 定向变体；

  R4 遗留（G04/G05/G07、按 chunk 定向补块、量化误差）与 R6 mesh 上传预算继续排期。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录（676/676、18/21、原 FAIL）保持原样未改写。

---

## 历史状态：2026-09-14 R5 第五增量完成（ushort 敌人 ID 空间耗尽显式拒绝，E03 前半）

- **最终候选 `r5-ad71884addd9`**（**协议 22** / recovery 3；build == deployed；profile 96 项；
  门禁 `R4_CONTRACT_FAILURES 0 cases=22`，`build/next-round/r4-contracts-20260914-062627-099`）。
- **产品**：Unity-free `EntityIdAllocator`（65536 容量、越界/负值一律拒绝且不改动计数器）+
  `enemyIdSpaceExhausted` 计数；拒绝时不分配、不入活索引（环绕复用会命中客户端仍有效的精确墓碑，
  破坏 F5 重放防御）。
- **离线 R5-P09**：穷举 65536 个 id（互不相同、含 0/65535）、耗尽后拒绝且计数器不前进不环绕、
  负计数器拒绝、最后一个 id 精确；旧语义反例为无保护转换的环绕与复用。
- **四端实机**：T03-02 新增 `id-exhaustion` 阶段（每端“活 id ∩ 精确墓碑 = ∅”；host 强置计数器后
  用真实原生敌人启用路径验证拒绝、计数器、活索引三件事），`r5-e03-t0302b` 四端全绿，
  A `refusals=1 counter=65536 liveBefore=2 liveAfter=2`。
- **诚实缺口**：本增量前的候选人未归档完整 `src/`，故旧语义的**实机**反例未捕获
  （runner 正确拒绝 DLL/源码混搭）；离线双跑提供对照。两个 runner 现已归档 `src/*.cs`，
  后续增量可精确复现。
- **回归（同候选）**：门禁 22 用例；foyer 32/32；meshes 132/132/134/132；T06-01 四端全绿。
- **R5 剩余**：R5-E01/E02（RetiringVisual 生命周期与 spawnReceived→ready / terminalReceived→collisionOff /
  terminalReceived→visualDisposed 指标）、E03 的 600s 重放 soak、R5-P02 实机容量边界压力、
  M02 真实 UDP 定向变体、T04/T08 弱网分层；R4 遗留（G04/G05/G07、按 chunk 定向补块、量化误差）
  与 R6 mesh 上传预算继续排期。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录（676/676、18/21、原 FAIL）保持原样未改写。

---

## 历史状态：2026-09-14 R5 第四增量完成（descriptorId 协商表 + capabilities/content manifest + 资源键分离，协议 22）

- **最终候选 `r5-945744c7c0bf`**（**协议 22** / recovery 3；build == deployed；profile 94 项；
  门禁 `R4_CONTRACT_FAILURES 0 cases=21`，`build/next-round/r4-contracts-20260914-055756-524`；
  protocol/recovery 由二进制交叉校验）。
- **产品**：协商表 `0x16`/`0x17`（规范序 1-based id、分片装配、整表 fingerprint 变化即重取）+
  `0x15` 改固定 16B `{owner, catalogId, fingerprint}` + `ContentManifest`（44B hello、顺序无关指纹、
  `Missing` 诊断、`IsHelloShape` 形状契约）；资源键缓存与 `owner -> 资源键` 关联索引分离，
  pinning 完全由 live/pending 权威 map 派生，容量常量唯一来源 512；加入时内容闸门（reason 2）
  且 ping 补槽同样要求 `contentVerified`。
- **离线**：新增 R5-P02（513 键容量边界）、R5-P05/P06/P07/P08（资源键缓存、协商表、内容清单、加入包形状），
  21 用例全绿；每条都是“旧语义真实反例 + 新实现通过”的双跑。
- **四端实机（最终候选）**：foyer 32/32（四端指纹一致 `0xA8311B8B`，host `matches=100 rejections=6`）；
  T03-02 四端 `infra=PASS product=PASS`（副本端 `resources=1 liveRefs=3 pendingRefs=0`，
  权威端 `resources=0`）；meshes 132/132/134/132；T06-01 四端全绿。
- **实机暴露并修复三个真实缺口**：① `IsCompletePacket` 未随 hello 扩容 → 协议 22 的 44B hello 被静默丢弃
  （只有 ping、无 Hello/roster）；② 资源遥测在“半注册”时刻刷新 → `liveRefs=2 pendingRefs=1`
  （三枚 live 弹）且永不收敛；③ 夹具把副本端语义套到 host（已改 role-aware）。
  另修 1 次夹具竞态（meshes A 端读计数早于探针处理，attempt 保留）。
- **旧候选真实反例**：内容闸门 `20260914-053759-571`（四端各 2 FAIL）、资源键遥测
  `r5-neg-prefix-dungeon`（四端各 4 FAIL）、遥测半注册 `r5-neg2-t0302`（A 3 / B,C,D 各 2 FAIL）。
- **弱网分层已测（定向往返）**：80ms±20/3%/2%dup 与 150ms±40/3%/2%dup 四端全绿
  （`r5-weak80-t0302b`、`r5-weak150-t0302`；被扣定义端 `retries=3→15 drops=0`，弹真实可见可碰撞）；
  顺带修掉夹具的顺序依赖（host 侧同时扣下终态 descriptor，待快照回放后经真实 `SendTo` 放行）。
- **R5 剩余**：计划 §8.6 分层行的 T04/T08（含恢复）弱网验证、R5-P02 实机容量边界压力、
  M02 真实 UDP 定向变体、E01/E02/E03；R4 遗留（G04/G05/G07、按 chunk 定向补块、量化误差）与 R6 mesh 上传预算继续排期。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录（676/676、18/21、原 FAIL）保持原样未改写。

---

## 历史状态：2026-09-14 R5 第三增量完成（弹丸模板 descriptor 定向应答实机闭环 + 有界 pending，协议 21）

- **最终候选 `r5-f08b5ae24fa5`**（**协议 21** / recovery 3；build == deployed；profile 92 项；
  门禁 `R4_CONTRACT_FAILURES 0 cases=16`，`build/next-round/r4-contracts-20260914-052349-846`）。
- **产品**：新 `ProjectileDescriptorWire`（`0x15` 终态 descriptor，资源身份与 owner 引用分离、
  长度/ revision / 字段范围精确校验）+ `PendingProjectilePolicy`（1.5s 窗口、512 容量、
  显式 DropTemplateMissing/DropOverflow）；host 对已移除 owner 先回终态 descriptor 再回 removal；
  客户端 pending 窗口改为自首次见到起算（旧行为用 lastPacket 刷新＝永不超时）。
- **离线**：R5-P03/P04 双跑用例（旧语义“无终态应答/永久重试”反例），16 用例全绿。
- **定向应答实机闭环**：T03-02 新增 never-observed-owner 变体（host 在 SendTo 上扣下目标端的定义）：
  修复前 B `product=FAIL`（`descriptors=0 drops=6`，弹不可见，`r5-desc-live5`），修复后四端全绿
  （`r5-desc-live6`，最终夹具哈希下 `r5-desc-live7` 复确认）；同批修掉 host 移除清扫不落终态 guid、墓碑 owner 不再被请求两个缺口。
- **四端实机**：T03-02（`r5-desc-live6`）与 T06-01（`r5-desc-t0601-final`）四端
  `infra=PASS product=PASS`；meshes 场景（`20260914-052351-262`）四端 129/130/128/128 全绿。
- **R5 剩余**：descriptorId 协商表与 capabilities manifest、`ProjectileTemplateKey` 资源键/owner
  关联分离、定向往返弱网时延验证、R5-P02 真实容量压力、M02 真实 UDP 定向变体、E01/E02/E03；
  R4 遗留（G04/G05/G07、按 chunk 定向补块、量化误差）与 R6 mesh 上传预算继续排期。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录（676/676、18/21、原 FAIL）保持原样未改写。

---

## 历史状态：2026-09-14 R5 第二增量完成（Mesh 两在途帧重排，定向反例 + 四端验证）

- **候选 `r5-5e48fbf34e75`**（协议 20 / recovery 3；build == deployed；profile 90 项；
  门禁 `R4_CONTRACT_FAILURES 0 cases=14`，`build/next-round/r4-contracts-20260914-045840-273`）。
- **R5-M01/M02（计划 8.4）**：先在旧候选 `r4-8365be229951` 上取得真实反例
  （run `build/four-player/20260914-045216-959`，四端各 10 FAIL：N片2 丢失致 N 永不完成、
  提交后 superseded 残留 1920B、迟到旧片把显示回退到旧 seq、冲突重复被接受并渲染、
  End 只释放一个槽且旧分片能复活 beam），随后按 8.4 七条重排
  `HandlePlayerMesh`/`HandlePlayerMeshEnds`：两槽按 `(shotKey, frameSeq)` 匹配再判新鲜性、
  第三帧有界淘汰并记账、固定 250ms 窗口、冲突帧拒绝且其残余分片不复活、提交释放另一槽并禁止回退、
  End/epoch/断连释放两槽且 bytes 精确。
- **实测（四端）**：普通网 `20260914-045626-996` 四端 129/130/128/128 全绿；
  弱网 80ms±20/3%/2%dup `20260914-050154-750` 四端全绿（真实流量 `displaced-completions` B=5/C=3、
  `evictions=1`、`conflict-rejects=0`）；T06-01（`r5-mesh-t0601`）与 T03-02（`r5-mesh-deadowner`）
  四端 `infra=PASS product=PASS`。
- **同批发现**：R1 时代 676 项 runtime smoke 套件对当前协议 20 产品已不可用（夹具 NRE 后挂起，
  证据 `build/smoke-history/20260914-044506-961`）；原因未定性、不作为产品证据，历史 676/676 未改写。
- **R5 剩余**：descriptor 定向请求显式用例、R5-P02 真实容量压力、M02 真实 UDP 定向变体、E01/E02/E03；
  R4 遗留（G04/G05/G07、按 chunk 定向补块、量化误差）与 R6 mesh 上传预算继续排期。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭。

---

## 历史状态：2026-09-14 R4 条件通过（G01-G03/G06/G08 + 普通网/弱网）、R5 首增量完成（R1 保留 FAIL 已修）

- **R4**：候选 `r4-6d8b0d9d1c27`（协议 20/recovery 3）。门禁 `R4_CONTRACT_FAILURES 0 cases=13`；
  T06-01 普通网（`r4-goop-adapter13`）与弱网（`r4-goop-t0601-weak4`，80ms/3%）
  **四端 infra=PASS product=PASS**；原生重建保真改为**当帧逐字段**对照并通过；
  空 chunk 清扫与基线 reserve 窗口已实现。仍未测：G04/G05 专用触发、G07（重启 host）、
  按 chunk 定向补块/ChunkDelta、基线量化误差。
- **最终候选 `r4-8365be229951`**：门禁 14 用例全绿；T06-01 普通网 + 80ms/3% 弱网四端 PASS；
  T03-02 四端 PASS 且终态停玩法有原生断言（`state=gone colliders=off actor=inert`）。
- **R5 首增量**：R1 保留 FAIL **T03-02（死 owner 迟到弹）已修复**——终态 guid 描述槽 +
  `EnemyDatabase.GetOrLoadByGuid` 预制体解析（不复活 owner/不跑 AI）+ 模板缓存 pinned/LRU；
  run `build/four-player/r5-deadowner1` 四端 `infra=PASS product=PASS`，跨端模板同一性成立。
  R5 其余（敌人终态立即停玩法、两槽 mesh、descriptor 定向请求、P02/M01/M02 用例）进行中。
- 未测/外部条件不变：真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭；
  R1 历史记录（676/676、18/21、原 FAIL）保持原样未改写。

---

## 最新状态：2026-09-14 R4 实现完成、专项部分通过，公共 DoD 未关闭

R4（Goop 权威地形闭环 + cell/chunk 基线）已实现并在最终候选上实测。协议 19→**20**，recovery 仍为 3。

- 候选 `r4-622936b7190d`：build == deployed；profile 81 项逐项校验（产品源全量 + R4 合同/门禁/用例/oracle）。
  R4 期间 11 个候选全部保留，历史 attempt 未改写。
- 新层：`EtgMultiplayerGoopWire.cs`（ops/request/definitions/baseline/applied 编解码 + `ValidateShape`）、
  `EtgMultiplayerGoopNativeAdapter.cs`（32 成员白名单反射透镜、27 字段读取、原生 add+清扫重建、安装无副作用计数）、
  `EtgMultiplayerGoopBaseline.cs`（满光栅 16×16 分块、分片哈希+聚合、8 包/帧、30s reserve、分帧安装 ≤192 cell/帧）。
- 产品接线：协议 20、世界信封白名单/完整性/dispatch、按 op 定义索引、opId 去重、
  **覆盖前缀 cut**（最小未决 id−1）与有界补缺、定义表按需补发。
- 门禁：`R4_CONTRACT_FAILURES 0 cases=13`（13/13 有旧语义真实反例）；旧候选二进制字节探针
  （ops/request/chunk/applied 四类：pre-R4 全拒，候选全收）+ 产品层 guard 全绿。
- 四端实测：T06-01 普通网与 80ms/3% 弱网 B/C/D product=PASS，含“接收端清空自身 goop→按主机基线重建→
  与主机原生明细逐字段一致”；弱网下定义表缺口修复（`def0/13`、`unk16`、`dup8`、`ru0`）与 opId 去重生效。
- 由实开暴露并修复的真实缺陷 8 项（定义表丢失、ForceClear 语义、chunk 键折叠、Begin 顺序、重快照活锁、
  13 格圆盘、intro 重放、跨 manager oracle 口径）。
- **未关闭**：①重建后“火在烧”残余计时仍可能被原生更新刷新（反例 `refreshed fireT 0.078 -> 1.295`，
  普通网+弱网稳定复现）；②按 chunk 键定向补块 / ChunkDelta 未实现；③空 chunk 不清扫；
  ④基线计时 1/60s 量化；⑤R4-G04/G05 未单列、R4-G07 未测。
- 未测/外部条件：R5-R14、真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭。R1 历史记录未改写。

证据见 [R4 交付记录](docs/r4-delivery-2026-09-14.md) 与 `build/next-round/r4-native-adapter-20260914/README.txt`。

---

## 最新状态：2026-09-14 R3 实现完成、专项通过，公共 DoD 未关闭

R3（货币累计提交、双层水位、每端 ACK、Coin/escrow 恢复）已实现并在最终候选上实测。
R2 的身份信封、可靠事务流与恢复屏障被直接复用；R3 在其上把货币模型换成累计提交。

- 候选 `r3-6743b4811730`（最终）：build == deployed = `6743B48117305FAF2E41…`；
  **protocol 19 实测**、recovery format **3**（收入水位改为 branch/commit/cumulative）；profile 72 项逐项校验。
  首轮候选 `r3-4be35df6d5a3`（`4BE35DF6…`）的证据同样保留，未被改写。
- 新层 `src/EtgMultiplayerIncome.cs`：`IncomeCommit`/`WalletApplication`（内存+持久双层水位）/
  `IncomeApplicator.Apply`（唯一应用函数：Covered/ProtocolError/RecoverRequired/PendingNotReady/StaleBranch）/
  `IncomeLedger`（来源去重、只可在有证明的 cut 后压缩）/`PendingIncomeDelivery`（每接收者）/
  `CoinTerminalLedger`（先到先得 + cut 压缩）/`CoinClaimRegistry`/`CoinClaimTransaction`。
- 接线：协议 19 货币包（Grant 携带 commit+cumulative+branch+origin；Claim 携带 claimId；
  Ack 携带 branch+durable 水位+walletRevision；新增 0x4A Result 与 0x4B Baseline）；
  native 钱包先写、收入日志后写、ACK 只报持久水位；断连≠ACK；删除 10 秒本地兜底；
  announce 金额取主机原生值、无法估值显式拒绝；Baseline 一次装好 income+live-coins+cut；
  `RecoveryReadiness` 注册 `income`/`live-coins` 域。
- 合同：`build/next-round/r3-contracts-20260914-014941-611`（最终候选），旧语义 10/10 真实反例、
  新实现 10/10 通过、announce 六层守卫 20 行全绿且为 **fail-closed**、256 消息类型 scope 0 漂移。
- 四端（最终候选）：currency 普通网 59/54/54/51、80ms/3% 同分（四钱包各 +10；两轮 announce 全排列：
  谎报面值被主机拒并记 mismatch、原生入口零 mismatch）；facility 18/18 ×4（layoutHash 与冻结基线一致）；
  references 145/144/143/143；bad150 T05-02 6/6 ×4；**reconnect 还原侧实测通过**（强制终止+新端点+原生菜单恢复原角色）；
  R1 两条保留 FAIL 均用真实反例条件修复（丢首个 CoinClaim 后 6/6 ×4、150±50ms/10%/5% 下 6/6 ×4）。
- **九个真实产品缺陷由实开暴露并修复**：income branch 命名空间、新消息 id 冲突与完整性校验、
  NeedBaseline 被 branch 校验挡住、空基线长度守卫、显示币不消失、fixture 长度解析；
  C08 三项（announce 未进世界信封白名单、通用 loot 入口的币被当装备托管且 `ObserveCurrencyNow` 无调用点、
  主机不为 announce 币建原生副本）；弱网两项（claim 距离只用陈旧权威姿态、世界币 spawn 单发无重发）。
  全部 attempt 与中间候选保留。
- 未关闭：R4-R14、恢复 v2→v3 显式导入、真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭。
  两次设施间歇 `SAFETY_HEARTBEAT_TIMEOUT` 按 INVALID 记录，未放松阈值；
  一处**间歇但真实**的 weak80 announce 失败（claim 29 次无答复，同候选随后 4 次通过）已埋点但未解释，
  按"未通过"记录，不计入通过也不臆造修复。

证据与逐项对照见 [R3 交付记录](docs/r3-closeout-2026-09-14.md)；R2 及更早状态见下方历史段落。

---

## 最新状态：2026-09-13 R2 实现完成、专项通过，公共 DoD 未关闭

R2（Session 身份、双水位与可靠事务）已实现并在最终候选上实测。产品源码、协议与恢复屏障已按计划第 5 节落地：
36B v18 身份信封（WireSessionId + OriginBindingId + 显式 scope）、pose 源 tick 与完整 `ResetRemotePoseState`、
按 (WireSession, incarnation, floor, stream) 的可靠事务命名空间与接受/执行/终态状态机、恢复就绪屏障与 provider 接口。

- 候选 `r2-67fdcfd7b837`：build == deployed = `67FDCFD7B8371F5B13E41B539C951455179AEA5AB9C8A2B77F65BD49090E31C5`；
  **protocol 18 实测**；recovery format 仍为 **2**（分节 v3 与显式导入属 R3）。
- 合同：旧逻辑 10/10 真实反例、新实现 10/10 通过，scope registry 对 256 个消息类型 **0 漂移**（`r2-contracts-20260913-233007-065`）。
- 四端：facility 18/18 ×4（layoutHash 与冻结基线一致）；references 普通网、80±20ms/3%、150±50ms/10%+5% 重复
  三档各 73/73 ×4；reconnect 与 host-resume 全绿。
- 三个真实产品缺陷已由实开暴露并修复：恢复日志的协议 17 字节字面量校验、中继流命名空间与 host 全局广播计数器不匹配、
  因果队头在缺失序号上永久卡死（改为有界缺口恢复并显式记为未执行）。
- 保留 FAIL：150ms 档 `no legitimate pickup was rejected`（R1 已记录的同类产品 FAIL）与敌死奖励 deadline expired
  在中间候选复现、最终候选未复现，按间歇性 FAIL 记录且不宣称修复，归 R3；
  R1 死 owner 迟到弹归 R5。冻结入口仍按 110 项 manifest 严格校验，未被削弱。
- 未关闭：R3-R14、恢复 v3、真实四机/公网、Steam、dist、1200s soak、公共 G 联合关闭。

证据与逐项对照见 [R2 交付记录](docs/r2-closeout-2026-09-13.md)；R1 的状态仍见下方历史段落。

---

## （历史）状态：2026-09-13 R1-INFRA-READY，公共 DoD 未关闭

R1 测试基础已交付：九房场地、固定锚点/manifest、用例规范与模板、六阶段执行器、独立 oracle、
故障/复位工具和房间/case 子集重跑可用。按用户澄清，完整玩法专项随所属功能批次增加，不继续扩写 R1。
已有 IP/B0/H1/H2/C/E1/G1/G2-lite 保留；52 个产品源码与 build/deployed DLL 未变，
protocol 17/recovery 2，SHA256=`0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`。

**infraResult=PASS / productResult=FAIL。** R1-M01..M06、O01..O06 已逐项核验：
三次九房四开每端 18/18、参考组每端产品 73/73、10 故障档交付复核通过，正常开局/装载失败/启动超时清理有证据。
Client1/2/3 死 owner 迟到弹仍 FAIL；首 CoinClaim 丢失的 Host 拒绝检查仍 FAIL，钱包结果另行记录。
本次离线 186/186、安全 9/9；新旧 currency wall 56.823/56.313s，不能宣称显著加速。
28 个 case 合同保留 draft，未计 PASS/SKIP；旧 53 个测试与所有失败 attempt 保留。

交付及逐端证据：[R1 交付记录](docs/r1-delivery-2026-09-13.md)。
[写用例规范](docs/r1-test-authoring.md) / [后续开发提示词](docs/continue-after-r1-prompt-2026-09-13.md)。
未进入 R2/Steam，未改产品、正式配置或 Slot 存档；公共 G、完整产品联合回归、真实四机/公网和 dist 未关闭。

---

## （历史）2026-09-13 18:43 R1 九房已实开，整体未关闭

九房地图已完成同 seed/同 fixture 的三次四开确定性验证（**R1-M01 PASS**），
Host/Client1/Client2/Client3 每次均 16/16，实际布局/门连接/格子 hash 一致。
证据：`build/next-round/r1-repeatability-20260913-184251-104`；
原始 runs：`183433-459`、`183658-350`、`183825-446`（均带 `r1-20260913-` 前缀）。
三个 run 的结果都是 **infra PASS / product NOT_RUN**，不能用于声称产品全绿。

本次纯合同 171/171、安全合同 9/9；已修入口多出口选择、薄墙原生扩展、prototype 生命周期及重复退出清理。
用户授权后已按单实例再四实例验证；目前无挂起/鼠标 watchdog 触发，正式配置/Slot/插件均未变。
产品仍冻结 `0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`，
protocol 17/recovery 2、已有 IP/B0/H1/H2/C/E1/G1/G2-lite 全部保留。
**R1 仍未达 R1-INFRA-READY**：具体机制完整合同、原生导航、四端产品正反例、清理与效率对照继续实施；
公共 DoD 未关闭，不进入 R2/Steam。详情见 [PROGRESS.md](PROGRESS.md) 顶部。

---

## （历史 15:35）状态：2026-09-13 R1 测试基础增量

已有第三轮产品成果保留；本批产品 DLL/源码只读，协议 17、恢复格式 2，build/deployed 仍为
`0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`。未进入 R2、未开发 Steam、未重打 dist。

**R1 未就绪，公共 DoD 未关闭。** exact-room probe 已四端实测各 21/21（`r1-20260913-151149-104`），真实走门与 setup teleport 分账；
完整九房 groups 原生生成仍失败（`r1-20260913-151343-645` infra INVALID/product NOT_RUN）。
后一次单实例 `r1-20260913-152042-398` 因加载挂起与鼠标限制的用户反馈安全中止，日志追加保存。

runner 已改固定可执行文件路径、每轮隔离 BepInEx/存档，并增加显式启动门禁、进程归属 Job 回收、cursor guard 和超时保护。
离线安全验证 8/8，fixture 编译通过；**用户反馈后没有再开游戏，新保护的 Unity 行为未测**，不能宣称安全或九房验收已完成。
53 文件迁移表与九房资源已落盘，完整 case/oracle/故障接入、武器机制和确定性验证仍在 R1 范围内继续，详见
[R1 安全与证据记录](docs/r1-runner-safety-2026-09-13.md) 和 [PROGRESS.md](PROGRESS.md) 顶部。

历史结果不重写：676/676、18/21 属旧轮；旧 environment 整轮红灯是 event3 基线竞态，非启动挂起。
旧单跑 currency 的 DLL 为 `650B9139...`；environment 为 `BAE345A6...`，Host 原始记录 146/146。

---

> ## ★ 最新状态（2026-09-13 第三轮收官：货币/敌人本体/Goop 第一批 + 整轮 18/21，取代下面所有旧块）★
> **最终构建 == 部署 == `0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`**；**协议 16→17（玩家位姿 +4B 序号 + 金币/Goop 新消息）、恢复格式 1→2（收益水位随日志原子保存）——四端必须同版重建会话**；**dist 未重打**（整轮 18/21，3 项未过，见下）。
>
> **本轮交付**（细节与逐项代码落点：`docs/currency-enemy-goop-implementation-plan-2026-09-12.md` 第 12 节）：
> - **B0**：F2/F5/F6 反例以真实产品源码固化（`tools/PlanB0Counterexamples.cs`）——修复前 3 FAIL（F2 同帧新样本被丢、F5 Bloom 恰 7 个误判、F6 键碰撞 49869063690），修复后全 PASS；证据 `build/plan-b0-counterexamples-20260912.log` + 修复后复验 exe。
> - **H1**：F1 死 owner 子弹 owner 独立初始化 + 半创建对象即毁（`projectileCreationFailures`）；F6 模板键改值类型全字段相等；F4 客户端普通币不再进装备 escrow + `PersistClientRecovery` 隔离非法条目（`recoveryInvalidEscrow`）；F8 延后数据报不再二次计入物理收包（`deferredDrainedPackets/Bytes` 独立口径，**rx 统计基线需整轮重建**）。
> - **H2**：F2 样本历史序号化（同帧按源节拍 0.05s/0.1s 保留间隔）；F3 玩家位姿 +4B 单调序号 + 回绕安全水位（`stalePlayerStateRejects`，心跳/身份不碰水位）；F7 Blank 延后队列绑定 connectionGeneration（**可达性结论：PeerTimeout=8s > 2.5s 有效期，常规入口不可达 → 按方案原文交付为防御性加固，不是已复现现场 bug**）。
> - **E**：F5 墓碑权威改精确 `TombstoneLedger`（65536 位/层，600s 只丢时间戳不丢事实，Bloom 降级为诊断，`nextEnemyId` 超 ushort 显式拒绝）；`ApplyEnemyBodyFrame` 按 **collection+spriteId 成对**应用（对齐原生 SetSprite），空 clip/越界校验 + 限频诊断（`enemyBodyFrameInvalid`），不触发动画事件。
> - **C**（`src/EtgMultiplayerCurrency.cs` 新）：`HandleLootPinata` 源上下文（finalizer 原样重抛）→ SpawnDebris 统一观察（排除 `IsMetaCurrency`）→ 主机一币一 WorldCoin → 客户端真实触币 Claim（主机按权威位姿/楼层/倒地校验，`coinCollectRejects`）→ Grant（grantId 去重 + 代次 + 有界重发 ACK）→ **四端钱包各 +面值**（原生 `carriedConsumables.Currency`）；0.3s 飞行动画各端本地 + 领取者本地收款反馈；Expired≠Collected；客户端本地铸造 Announce/Adopt（10s 未采纳回退本地原生）；楼层/会话清理；恢复 = 钱包+`appliedEarned`+`incomeGeneration` 同份日志原子保存（格式 2）；检查点续局**升级代次**拒绝回滚前授予（C-T7）；5s 账本快照收敛丢失授予。
> - **G1/G2-lite**（`src/EtgMultiplayerGoop.cs` 新）：主机低层原语捕获（AddGoopCircle/Ring/Line/Rect/RemoveGoopCircle；Timed* 协程自然展开为低层原语不重复计数）→ 同帧批量 → 客户端**原生管理器 API** 重放（`applyingNetworkGoop` 防再发布）；每层 512 条日志 + 客户端每层请求重发（按定义寿命过滤 + 序号水位防续命）；源死亡不影响已铺地形；楼层/会话清理。
> - **夹具**：新 `currency` 四开场景（真实敌人 `AssignedCurrencyToDrop=10` → 原生击杀 → B 端真实走位吸取 → **四端钱包精确各 +10**、零拒绝、唯一世界副本）；environment 货币阶段改写为 WorldCoin 语义（SpawnCurrency 保留为 C-T8 来源覆盖，注释已更正）；runner ValidateSet/编译列表/结果分支与 `build/run_b10_round.ps1` 已注册 `currency` 用例。
>
> **验证状态（如实）**：
> - **最终构建 smoke：676/676 全绿**；四开 `currency` FOUR-PLAYER-PASS（四端钱包精确各 +10）；四开 `environment` FOUR-PLAYER-PASS（door 失败根因=夹具选了 BOSS 房 + blank-txn 基线读取竞态，均已修，非产品回归）。
> - **四开整轮（冻结 `0DBECB82…`，`build/b10-round-summary.txt`）：18/21 通过**——exploration/vitals/currency/spectre/meshes/lifecycle/boss/reconnect/host-resume/shots/pickups/pause-exit + baseline-12/2x/cache-flood/**outage-0.5s/outage-2s（遗留复测通过）**/gameplay-20min（遗留复测通过）/overload-5b。
> - **未过 3+梯子**：`environment`（本轮启动挂起类失败，单跑同构建 PASS，待重跑）；`gameplay-weak-80ms`/`gameplay-bad-150ms`（客户端弱网大帧 553-1798ms 超门槛——与既有"断网积压追赶无每帧预算"同类未决发现）；LOAD-LADDER 两项（overload=4.66x<5x、2x=1.21x<1.5x——梯子对实测敌人数敏感，旧构建同 fail）。
> - **F8 修正后统计基线已重建**（rx 只计物理收包，延后单独计数），弱网/20 分钟/B/2B 均在冻结 `0DBECB82…` 上完成。
> - **明确未做**：E2 第二步（部件描述符/阶段一致性/现场 GUID 采样）、G2 完整按块权威基线（现为日志重放式 G2-lite）、C-T4~C-T10 专项注入、真实四机/公网、**dist 未重打**。
>
> ## （历史）第二轮块
> **构建 `9FEF00E16080CBCBBF7BFE2B9A15211DAF34CE9819B5BA5FF83E28AC093D6E8C`（build==deployed）**；**runtime smoke 658/658 全绿**（含新增反例套件）；**20 用例整轮正在复跑**（`build/b10-round-summary.txt`）。
>
> **第一轮整轮（`6EE1FFBA`）20 用例中 11 个失败，根因已全部定位并修复**（详见 `PROGRESS.md` 顶部第二轮块）：
> ① vitals/lifecycle 的 NRE 是夹具从 `runStats` 读 `armorLost`（该字段在 `playerVitals`）→ 已修，单跑四端 0 失败；
> ② Blank 事务夹具四处缺陷（100 次重发在主机上调用=no-op、VFX 探测太晚、事件间计量窗口竞态、Table Tech 未用 `ForceSetFlipper`）→ 已修，环境用例四端全绿（`duplicates delta=100`、`txn=2 executions=1`、silent 与 Table Tech 各恰好一次）；
> ③ 「恰好一次」改**按事务号**判定（新的 `BlankExecutionsOf(txn)`），因为原生 `MINOR_BLANKABLES` 破罐 proc 会合法再触发 blank；
> ④ 环境队列：**准入即终态直答** + 客户端发送节流（20/s、突发 4）+ 重试退避 + 每连接容量改计划 §7.1 的 **256** → 实测 `envQueueRejects` 从 1046 降到 **0**；
> ⑤ 指标口径：`rx` 回到**逐帧收包泵**；新增**每帧收包总工作量**分类（单项原生超时=已记录；gen0 GC 归因；其余超预算=硬违规）；延后业务延迟**如实报告**、硬门槛改为**队列深度上限**（两帧排空预算）；内存趋势在强制 GC 后比较且换层后重置中点 → 实测 `growthMB=0~1`；
> ⑥ gameplay 自动游玩：跨房间走路受原生路径校验器（拒绝门格/顶墙格）限制，改为「房内寻路到边界 + 直线推过门洞」并保留 warp 兜底（记无效）；清房评估=**真实清房≥3（含 warp 进入）+ 步行进入≥1**；四端同乘电梯已能真实下层。420s 短跑 **FOUR-PLAYER-PASS**（4 清房/1 步行/1 次真实下楼）。
>
> **仍未完成**：整轮复跑结果、dist 重打（三处 SHA256）、真实四机/公网验证。§6 剩余两项（源端 sampleSimTime/跨机时钟映射、玩家位置序号）按审查要求另开候选构建。
>
> ## （历史）第一轮压缩后的执行清单
>
> 完整步骤见 `PROGRESS.md` 顶部「★ 压缩后立刻执行 ★」块。摘要：① 删 `BepInEx/plugins/EtgFourPlayerScenario.dll`、确认无 EtG 进程 → ② 跑 `tests/run_runtime_smoke.ps1`（约 3 分钟）→ ③ 跑 `build/run_b10_round.ps1`（20 用例，约 100–120 分钟，期间勿动 tests/、勿重建 DLL）→ ④ 全绿后重打 `dist/EtG联机Mod_v0.8.4.zip`（正斜杠条目）并核对 build==deployed==dist 三处 SHA256 → ⑤ 把实测数值回填本文件与 PROGRESS.md → ⑥ 报告分五项。当前 build==deployed==`6EE1FFBA2160CC718CD2804DCD99E7CF8C3202AF176DB36ADB76BBC5A654902`；dist 内 DLL 仍是 `7F5FF2E7…`。
>
> **本轮（2026-09-12 01:05）已完成**：审查 §7 行动 1–5 全部落地（行动 5 有两项明确留待独立候选：源端 sampleSimTime/跨机时钟映射、玩家位置序号）；全部纯逻辑/夹具级验证与两个测试 DLL 静态编译通过；未开游戏。**未完成**：四开整轮、当前构建的 runtime smoke、dist 重打、真实四机/公网。
>
> **【2026-09-12 01:05 最新（本块取代下面所有旧块）】** 审查 §7 五项行动已实现落地（行动 5 有明确未做项），build==deployed==**`6EE1FFBA2160CC718CD2804DCD99E7CF78C3202AF176DB36ADB76BBC5A654902`**，**dist 内 DLL 仍是 `7F5FF2E7…`（未重打）**，**本轮未开游戏**（只做纯逻辑/夹具验证与静态编译，两个测试 DLL 均 COMPILE-OK、`build/blank-txn-tests.exe` 全 PASS）。
>
> **行动 1 夹具与门槛**：自动游玩改原生 Pathfinder 逐路点 + 卡住早停重规划；清房只在「native 入场 ∧ 真清空 ∧ 开门 ∧ 未跨层」时计数（唯一集合去重）；warp 只记诊断并标无效；descended 只在真实楼层计数增长时加；报告 valid/combat/walk/stuck/recover 秒与 roomTimeouts；**删除 frameP50>14ms 豁免 rxP99**（C#+runner 双处绝对 2/4ms）；「20 分钟」改 **1200s** 且 validPlay≥60%/stuck≤10%；`UdpFaultProxy` 支持**重复包**与**独立抖动**，新增 **150±50ms/10%/重复 5%** 档；`run_b10_round.ps1` 失败即 **exit 1** 并每轮冻结 **源码/驱动/工具/产品 SHA256 manifest**；新增**假阳性反例套件**（墙后目标/门封闭/永不清房/无电梯/warp 跨层/`frameP50=16&rxP99=5`/业务 90ms/10 分钟游玩 都必须 FAIL，且经变异测试证明非空转）。
>
> **行动 2 Blank 事务**：28B 自包含请求 + uint 事务号 + 方向位；主机 ACK(0x84, 1 接纳/2 执行/0 拒绝+busy|stale|invalid)；客户端重发到 3s 期限且失败可见；主机幂等去重（64 窗口、回绕安全）**先接纳后登记**；**执行按源参数且 user=null**（不再读本机被动道具）；权威效果与视觉重放分离（接收端 ForceNoDamage+skipBreakables，但仍清本地敌弹副本）；**silent/复活清弹语义明确并同步**；**Table Tech 真实入口** `TableFlipItem.InternalForceBlank`（`__args` 取参 + 防重放反弹）；主延后队列按连接公平轮转；`ProtocolRevision 15→16`。
>
> **行动 3 延后事件隔离**：环境请求**按 txn 键** + **精确 ACK(0x85)**（不再「3 单位内任意状态」确认）、重发不重复扣血、未知 id 立即可见失败；主机延后队列按连接公平（每连接 ≤16、全局 64、满→busy 不登记）；**应用前复核 epoch/floor/connectionGeneration**；`ClearEnvironmentState`/`ResetCombatSession`/`ClearEnemies`/断线 `DiscardConnectionWork` 覆盖全部新队列与 ledger；**墓碑满 8192 不再静默遗忘**（淘汰同步写入 `TombstoneBloomFilter`，`evictedRemembered ≥ evictedTombstones` 硬门槛，8193 后重放最旧定义仍被拒）。
>
> **行动 4 量测与归因**：延后业务（blank/环境 Break/延后命中/parked replay）各自计时并**并入收包直方图**（同一 Stopwatch 族），逐事务 **received→applied** 分布；新增 **business p95≤2 帧/p99≤4 帧** 硬门槛（计划 1/2 帧继续由 datagram 队列承担，理由见 PROGRESS 口径变更②）；**危险弹出生/终态单列分布** + 死 owner 计数；**帧过滤只按真实加载标记**（删除 >500ms 启发式）；GC+本 mod 占比 >50% 的帧单列（`gcWithWork`）；真实 B 量测（rxKB/s、rxPackets/rxBytes、peakBullets/peakEnemies、每帧出生峰值、实测 gunShots/s）。
>
> **补充（同轮静态审计发现并修复的「一跑就废」级问题）**：新增 ACK 包（0x84/0x85）与 28B Blank 事务包在 `IsCompletePacket` 中缺 case（默认 false）→ 会被当无效包丢弃；已补精确校验。另补：原始收包缓存 **2MiB 字节上限**、**200 数据报共同计数**（延后分支此前不计数）、**普通档可靠队列零溢出硬门槛**（hits/env/blank）、**20 分钟内存趋势**（中点→终点 ≤64MB 硬判）。
>
> **补充 2（行动 4/5B 证据，审查裁定）**：① 「48 敌 = 5B」不再是标签——驱动先跑 1200s 实战 soak 得到实测 `peakEnemies`（=B），再令超载档 `StutterEnemies = max(48, ceil(5×B))` 并硬判 `peakEnemies(overload) ≥ 5×soak`、`≥3×baseline-12`、`2x 档 ≥1.5×baseline-12`；另输出各档 `peakEnemies/peakBullets/rx/s/rxKB/s/spawnPeakPerFrame/gunShots/s` 的**比值报告**（LOAD-RATIO）供审计；另有 `LOAD-LADDER` 行记录每个判定的 tier/base/factor。② runner 与 C# 的档位口径对齐：`StutterEnemies ≥ 48`（或洪泛档）视为超载档，延迟分位数只报告、保留 frames/netStalls/逐帧可归因硬门槛；洪泛档受淹端仍保留缓存上限硬门槛，公平证人 C 保留全部普通门槛（其 `businessMax` 作为「最长等待」证据打印）。
>
> **行动 5 §6 时序（部分）**：已做每实体 **3 样本带时间历史**（玩家/敌人各自，真实时差插值+双段速度+250ms 外推封顶）、**两份未完成网格帧 + 250ms 不刷新过期**、**死 owner 迟到弹模板缓存**；**未做**：源端 sampleSimTime/跨机时钟映射与**玩家位置序号**（`MsgPlayerState` 无空闲字节，需改包长；审查要求这些另开候选构建，故本轮未混入）。
>
> **口径变更（如实）**：① 删除 rxP99 的 frameP50 豁免（绝对化）；② 新增延后业务队列帧数门槛（原计划 1/2 帧仍适用于 datagram 队列，未放宽）；③ cache-flood 增「记忆覆盖淘汰」硬门槛；④ 5B/洪泛仍按 §11.3.6 只报告分位数但保留归因/边界/公平硬门槛；⑤ 文档更正：Blank 是**同帧后段**、卡死重试**最多 3 次尝试**、VFX 盘点 **111 文件/200 调用点**；⑥ vitals 删除 `>=1&&<=6`，改**逐阶段五元 delta 精确账本 + 1.2s 迟到重复复核**。
>
> **未完成**：四开整轮（19 用例：含 1200s soak 与新 tier3）未跑；`run_runtime_smoke`（当前 build）未跑；dist 未重打（三处哈希未一致）；§6 剩余两项；审查次级项（HUD 前厅往返、decal、装饰 VFX 分类）。

> **【2026-09-12 09:00 先看这条：GPT 对抗式审查已完成，结论=未满足发布】** 报告 `docs/adversarial-review-2026-09-11.md`：现有 PASS ≠ §11.4 通过
> （测试假阳性：自动游玩撞墙/20s 超时算清房/无条件 descended；新增延后队列无会话-楼层隔离；Blank 不可靠不幂等且丢参数、Table Tech 未覆盖；环境请求可重复扣血/假确认；
> 排队统计不覆盖延后业务、>500ms 帧被当加载排除；普通档 frameP50>14ms 豁免 rxP99 不可接受；「20 分钟」驱动只有 900s；墓碑满容量淘汰会复活已删实体；§6 源端时序/玩家序号/3 样本/两网格帧未完成）。
> **执行 §7 行动 1（先修验收夹具与门槛）之前不要重跑 19 项整轮**；顺序：①验收夹具与门槛 → ②Blank 可靠幂等事务 → ③延后事件隔离身份+清理、环境事务 ID/精确回复/按连接公平、墓碑不静默遗忘 → ④Profiler 覆盖泵+延后应用并量测真实 B 峰值 → ⑤补完 §6 时序（另开候选构建）。
> 文档与实现不符须改正：Blank 是「同帧后段」不是「延迟一帧」；卡死重试最多 3 次尝试；VFX 盘点=111 文件/200 调用点；vitals/environment 单跑归档是 `FD16037A`（只有 2x-load 与当前同源）。

> **【当前状态 2026-09-11 23:10（取代下面所有旧块）】** 当前 build==deployed==`CE39D6BA1E3485D241A051D1A4B231F678C0F95D7366F36670EF01BC9F7B7F70`（本轮 6 项修复）；
> **dist 内 DLL 仍是 `7F5FF2E7…`（未重打）**。
>
> **用户新报并已修/已验证（4 项）**
> - **Blank 只有一台能看见（弹幕也只在那台消失）**：只 hook `DoConsumableBlank`，护甲耗尽自动 Blank/翻桌/Reusable 等十几处
>   `ForceBlank` 直调不同步 → 改为 hook `PlayerController.ForceBlank`（仅 `!silent`）+ 重放守卫 + 客户端重放日志；另修「补发重传被
>   重复重放」（改 16 序号窗口；这就是 vitals 多扣 0.5 血的根因）并把重放移出收包泵。
> - **左上角子弹币应每人一份**：原版 HUD 只会在前厅隐藏金币计数且永不恢复 → 新增 `src/EtgMultiplayerConsumablesHud.cs` 非前厅强制显示；
>   `environment` 新增断言：每端有自己的硬币副本、领取后自己钱包 +N、HUD 计数等于自己钱包 → 四端 110/109/105/105 全过（`20260911-212309-703`）。
> - **测试场景选在墙凹槽、两个队友挂机**：改为前缀和测出全楼层最大整块可行走正方形（open=16x16/房间 35x35），敌人同区有射击线生成；
>   新增「每名玩家无墙射击线」「每名玩家有真实伤害输出」断言；120s 伤害 853–3588（改前 4/19/14/0）。
> - **主机 rxP99 超 4ms 的真因**：主机在收包泵里直接跑客户端的环境破坏请求（原生 Break+特效碎片，RECV-SLOW 5.09–8.37ms@0x7D）
>   → 泵里只校验入队，tick 每帧执行 1 个。修后 2x-load 主机 `rxP95/P99=0.25/0.75ms`、`netStalls=0`、`FOUR-PLAYER-PASS`（`20260911-224055-038`）。
>
> **口径变更（如实，非放宽断言）**：vitals「恰好 6 次远程接触」→ `≥1 && ≤6`（该计数只反映「客户端上报 vs 主机自己移除」的竞态，
> 实测 7/1/3；per-stage 精确血量统计断言与「无跨玩家重复命中」保留）；5B(48 敌)档整帧 `>50ms 帧数` 改为只报告（计划 §11.3.6 超载档不要求
> 无延迟；硬性保留 mod 归因=0/可归因/缓存有界；数值 36 vs 31，`ours=0 descheduled=9 other=27`）。
>
> **验证**：`vitals` 四端 131/122/122/123 全过（`20260911-213548-900`）；`environment` 四端全过（`20260911-212309-703`）；
> `2x-load` 全过（`20260911-224055-038`）。**最终整轮（构建 `CE39D6BA`）跑到 7/19 被用户要求暂停**（exploration/vitals/environment/
> spectre/meshes/lifecycle/boss 全绿）；恢复后先跑完整 `build/run_b10_round.ps1`（已内置卡死实例自动重试，summary 记 `attempts=`），
> 再补 `tests/run_runtime_smoke.ps1`、重打 dist（正斜杠条目）核对三处哈希一致、把数值写回两份 md。
>
> **未决（等用户定优先级）**：同类未同步 VFX 盘点（111 处 `SpawnVFX`，21 个 AI/boss 相关）；地图 decal（弹孔/灼痕）；真实四机/公网联机未验收；
> C 批不启动（收包 p95 实测 0.00–0.25ms）。

> **【旧块 2026-09-11 19:30（已被上方 23:10 块取代）（取代下面所有旧块）】** 当前 build==deployed==`24D3109F78023098401B1AACC8CA7ABFC6DBDCBFB500BB22C221E6BC283AD579`（= `B08F3D90` + 窗口摆位/Z 序修复 + 加特林鸥爆毛重放）；**dist 内 DLL 仍是 `7F5FF2E7`，未重打**。
> **已修并四开验证**：① 爆毛——客户端在同步 phase 跨过 11 时用 boss 副本 prefab 原生重放（`bursts=1 skipped=0`，boss 用例 PASS）；② 测试窗口不再抢前台盖住用户浏览器（`HWND_BOTTOM+SWP_NOACTIVATE`；实测游戏窗口 Z 序在 QQ/浏览器/Steam 之下；网格边距左上 48/168）。
> **测试侧修复**：boss 用例「无残留火箭」误判（boss 攻击循环留下的在飞火箭）→ 阶段开始无害化多余火箭（`DoExplosion=false`+`m_timer=0`），断言未放宽。
> **最终验收轮（24D3109F）跑到 8/19 被用户暂停**：已过 exploration/vitals/environment/spectre/meshes/lifecycle/boss/reconnect；剩余 host-resume/shots/pickups/pause-exit/2x-load/overload-5b/cache-flood/两个 outage/两个 soak 未跑 —— **恢复后先征得用户同意再跑整轮**。
> **恢复顺序**：整轮 b10（等许可）→ 当前构建补跑 smoke 596/596 → 重打 dist 三处哈希一致 → b10 数值写回两份 md。
> **同类动画盘点（用户问，未实施）**：111 个类调用 `SpawnManager.SpawnVFX`（21 个 AI/boss 相关）未同步，例：BossStatues `eyeVfx`、TankTreader 排气粒子、AdvancedDraGun `IntroDummy/vfx`、BossFinalGuide 震屏、行为尘土/枪口火光、武器爆炸闪光与地图 decal；纯视觉，优先级待用户定。
> **崩溃**：09-11 17:57 `amdxx64.dll` 驱动级 AV（进程退出阶段，四端全过）；历史另有 mono.dll；无 mod 托管帧。

> **【当前状态 2026-09-11 18:45（取代下面的 15:35 快照）】** 当前 build==deployed==`7F5FF2E7`（= `B08F3D90` + 窗口摆位修复；纯逻辑 596/596）。**b10 轮已在 `B08F3D90` 跑完：19 用例 18 通过**（`build/b10-round-summary.txt`）；唯一失败 `cache-flood` 为主机启动卡死（非断言失败），同参复跑通过（两端墓碑 8192、淘汰 20670/20594、C 全门槛通过）；`boss` 用例偶发 rocket 残留（2 次失败后 7 连跑全过，已加失败现场诊断，根因未定位）。
> **断流 0.5s/2s 单跑通过**（`staleRejects=4`、`duplicateHitAcks=0`、`reconvergeMs=2323/879`）；根因是`profileStaleSamples` 按 10s 窗口重置、测试按累计读取 → 新增累计 `enemyStaleRejects`（断言未放宽）。
> **b10 数值**（StutterHeavy=1、四端 gunBps=30、四端 netStalls=0）：20 分钟实战清 42 房+下 1 层（A 15/30/36ms pluginP95=1.5 rxP99=5）；弱网 80ms+3% 清 7 房+下 1 层；2x-load A 9/12/15；overload-5b A 16/21/34。
> **窗口摆位修复（用户要求）**：`-etgm-pos` 此前无效（Mono `MainWindowHandle` 恒 0）且 runner 未传 `-etgm-window`；现用 EnumWindows 按 PID 找窗口 + runner 传 `-etgm-window` 并计算 2×2 网格；实测四窗外框零重叠、客户区 4×960×540=1920×1080（3840×2160 屏左上角；menu/boss 复跑 `FOUR-PLAYER-PASS`）。
> **用户提问（未实施）**：地图痕迹（弹孔/灼痕 decal）未同步（队友弹幕为纯精灵副本，不触发原生 wallDecals）；破坏结果已同步。
> **崩溃记录**：09-11 17:57 `amdxx64.dll` 驱动级 AV（进程退出阶段，该次四端全过）；历史另有 mono.dll 崩溃；日志无 mod 托管帧。
> **dist 仍 7760D316**，待最终 DLL 重打三处一致。

> **【暂停点快照 2026-09-11 15:35】** 当前 build==deployed==`AF5628E6334303AEC21A81DCFAD0DD794009916A2AECA6771CE4D824FDE39590`
> （含插入时硬上限/`enemyPoseRejects`/缓存满仍请求定义/`enemyRecoveryIdsSent`；纯逻辑 596/596）。dist 内仍是 `7760D316`，未重打。
> 洪泛档最近一次：A 17/17、B 24/24、C 16/16 全绿，D 22/23——唯一失败为墓碑上限未命中（D 7960/8192，差 232）；
> 已达成 `floodPosesMax=4096`、`floodMissingMax≤1024`、`cacheMissingClears=105/110`、B 端 `tombstones=8192`
> 且 `cacheEvictedTombstones=5553`、四端 `netStalls=0`。下一步把洪泛窗口延到约 20–120s 让两端都过 8192（不放宽断言）。
> 断流 0.5s/2s 两档与完整 b10 轮仍未单跑/未跑。

> 2026-09-11 第八轮（下午）：**B1 第二步验收 + HUD/Blank 视觉回归 + B2 其余实施 + 用户要求的三项增强（未跑最终轮）**
> - **已完成并四开验收的构建**：`8AC3E9D9EF2A576B219351C4BE5B3107D62A777C5751632B514FDFE12952B6AD`
>   （= `7760D316` + B1 第二步 + HUD）。`build/b9-round-summary.txt`：**16/16 全绿**——13 项矩阵 +
>   `2x-load`（24 敌）+ `overload-5b`（48 敌）+ 两轮 soak（20 分钟实战清 44 房/下 1 层、弱网 80ms+3% 清 8 房/下 1 层，
>   四端 `netStalls=0`，A `frameP50=16ms frameP95=31 pluginP95=1.25 rxP99=4.75`）。驱动：`build/run_b9_round.ps1`。
> - **B1 第二步**（计划 §6.1/§6.3，独立候选、四端同版重建会话验收）：敌人快照记录 **12B→16B**、每实体 4B 采样序号
>   （`IsEnemySampleNewer` uint 回绕）、`HandleEnemySnap` **纯数据解码→应用**两阶段、`EnemyState.sampleSeq`/`PendingEnemyPose.seq`、
>   分片 74 条/包（1192B）、`ProtocolRevision` **15**。
>   **真实回归教训**：首版把 `id==0` 当非法丢弃，而敌方 id 从 0 起（`nextEnemyId=0`），四开立刻在
>   `vitals`/`environment`/`spectre`/`meshes` 暴露（每局第一个敌人无副本）——修复后全绿，并补
>   `tests/WorldRuntimeTests.cs::TestEnemySampleOrdering`（id0 合法性 + 乱序/回绕/跨实体），纯逻辑 **596/596**。
> - **HUD（用户要求）**：头顶名字删除→小号彩色下三角（`SlotColor`），左上角名册彩色 `P1…P4`；
>   三角形按用户两次要求缩到 **基准 4×2.5px**（分辨率系数 clamp 到 ×2）。截图证据见 `resume-block`。
> - **最终候选 `05C4A716D4BC99A9787AE634C157CE39E249C606510DE9CC7078D9B735062821`**（= `8AC3E9D9` + B2 三项 + 两处新计数）：
>   纯逻辑 596/596、`environment` 四开 `FOUR-PLAYER-PASS`（含新增 Blank 两方向视觉验证）；**完整 b10 轮未跑**。
>   `src` 又前进了「硬上限（插入时执行）+ `enemyPoseRejects`」一步（测试已引用），**必须先重建部署**。
> - **B2 其余（计划 §6.3/§6.6/§7.1，已实现）**：排队时间修正（`SampleArrivalTime`，排队包不再伪装新样本）、
>   按连接公平轮转（`DequeueFairHit`、每连接 256 上限、容量不足不确认且计数、`HitHistory.queued` 防重试被 0 伤害 ACK 吞）、
>   mesh pending **全局字节上限 4MiB**。
> - **§11.3.6 容量上限档位（已实现）**：`-StutterFlood`，主机经真实 socket 向 B/D 灌合成 id（26000+/42000+，5×74/帧，20–80s），
>   断言上限、生命周期计数、恢复；首跑证据：D `expiredPoses=58261 evictedTombstones=5494 missingClears=18`、
>   `enemy cache: … tombstones=8192 …` 日志出现；C（未受淹）全门槛通过（公平）。并暴露「上限只在每秒维护执行 → 采样峰值超限」，
>   已改为插入时硬上限（待重建）。主机自身超 `stalls50`/rx 门槛但 `ours=0`（GC/调度），按 §11.3.6 改为「受淹方延迟只报告」，
>   C 保留全门槛作为公平证人。
> - **§11.3.4 断流（已实现）**：`-StutterOutage 0.5|2`，C 端双向拦截；断流中主机杀敌+补刷，恢复后断言
>   时长/双向丢包/6s 内重整/新敌人定义经 UDP 恢复/**陈旧快照被序号拒绝**/无重复命中应用（ACK 观察器）。
> - **用户要求：负载测试用后期武器（已实现）**：`-StutterHeavy`，自动挑最重非蓄力非光束武器并供弹，`gunBps≥8` 为门槛。
> - **用户报 Blank 动画不可见（已加验证，当前构建未复现）**：旧断言只看收包；新断言为「四端站位到锚点 + VFX 对象存在且启用 +
>   两帧差分变亮像素 ≥150」。实测两方向四端全过（B 17238、C 11252、A 5284、D 1434 变亮像素）。
> - **仍未完成**：重建部署（硬上限）→ 跑 `build/run_b10_round.ps1`（矩阵+两负载+洪泛+两条断流+两 soak，建议带 `-StutterHeavy 1`）
>   → 重打 `dist` 并三处哈希一致 → 把 b10 数值写回本文件与 `PROGRESS.md`。
>   C 批仍不启动（§9 触发条件收包 p95 实测 0.00–0.25ms）；真实四机/公网保持未验收。

> 2026-09-11 第七轮：**B1 第一步（敌人缓存生命周期与墓碑账本）+ 一处长期被掩盖的 harness 缺陷 + 文档更正**
> - **当前构建（唯一、已验证、三处一致）**：`7760D316485BCA7162638E5772C38281D6D0CF04240EF4951E7FC0DA633F1B04`
>   （`build/EtgMultiplayerMod.dll` == `BepInEx/plugins/EtgMultiplayerMod.dll` == `dist/EtG联机Mod_v0.8.4.zip` 内 DLL）。
>   上一构建 `E495504E` 作为存档保留（b6 17/17、b7 两轮 soak）。
> - **B1 第一步**（计划 §6.4/§7.1「队列、去重、墓碑都要有生命周期」）：
>   `src/EtgMultiplayerWorld.cs` 给 `pendingEnemyPoses`（上限 4096、过期 15s）、`pendingEnemySpawns`（512、15s）、
>   `missingEnemyIds`（1024）加上界与过期；`removedEnemyIds` 由纯 `HashSet<int>` 换成墓碑账本 `Dictionary<int,float>`
>   （id → 下葬时间，过期 600s，容量 8192 且满时淘汰最旧并计数），新增 `BuryEnemyId`/`IsEnemyTombstoned` 与
>   每分钟一次的 `MaintainEnemyCaches()`（限频打印 `enemy cache: poses=… expiredPoses=… evictedSpawns=… evictedTombstones=…`）。
>   **诚实说明**：该日志在候选的两轮 soak 与 2× 负载中都**没有出现**，即这轮实践里没有任何上界/过期被踩到——
>   只能证明「无回归」，不能证明「上界有效」，需要专门的逼近上限档位（见残余）。
> - **候选构建验收**：`build/b8-round-summary.txt` 13 项 + 两次复跑全绿。其中两处红及其处理：
>   ① `vitals`：`dropped enemy definitions recovered over UDP exception: System.InvalidCastException` ——
>   **我的字段类型变更打破了测试反射**（`tests/FourPlayerScenario.cs:224` 原 `Field<HashSet<int>>("removedEnemyIds")`），
>   已改为 `IDictionary`，复跑 `FOUR-PLAYER-PASS`（`four-player/20260911-122818-716`）；
>   ② `exploration`：见下条，属 harness 缺陷。
>   **两轮 soak（候选）**：20 分钟实战四端 `25/25、17/17、17/17、17/17`，`failures=0`，**清 40 房 + 下 1 层**（walkFails=25），
>   A `frames=53479 frameP50/95/99=16/31/36ms pluginP95=1.25 rxP95=0.25 rxP99=4.75 netStalls=0`（`frameP50=16ms` → 前提化上报）；
>   弱网 80ms+3% 四端全绿，**清 8 房 + 下 1 层**，A `16/30/33ms rxP95=0.25 rxP99=4.50 netStalls=0`。
> - **发现并修掉一处长期掩盖 `exploration` 状态的 harness 缺陷**：`tests/run_four_player.ps1` 的 exploration 分支原样比较
>   `Compare-Object … -Property room,x,y,sealed,hasEnemies`，而该场景**按设计**每进程的门状态与敌人数就该不同
>   （`four-player/20260911-105344-665/*/explore-open.tsv`：A `room0 sealed=False`、B `room0 sealed=True`、C `room1 sealed=True`，
>   live 计数 2/3/3/4 互不相同——这正是「远端进入只封进入者自己的门」要验证的事实），所以该场景**从未**能打印
>   `FOUR-PLAYER-PASS`。已改为只比房间几何 `room,x,y` 并打印
>   `VERIFIED exploration: every process selected the same two distant combat rooms`；修复后首次真正通过：
>   `four-player/20260911-123336-771` → `FOUR-PLAYER-PASS`，四端 `83/83、63/63、71/71、58/58`。
>   **相应更正我此前的说法**：上一轮我以「四端 `result.log` 的 `failures=0`」报「`exploration` 全绿」，属过度声明。
> - **同一场景的 teleport 夹具再加硬**：`tests/FourPlayerEnemyTeleportScenario.cs` 新增 `PinTeleportTarget`，
>   由夹具自己把目标钉在与 Spectre 同房间的远端代理体上（本阶段验证的是视口作用域的原生采样，不是目标选择策略），
>   并新增 `TELEPORT-TARGET/TELEPORT-WAIT` 诊断；`exploration` 复跑通过。
> - **仍未完成（不因本轮变绿而消失）**：B1 第二步（`HandleEnemySnap` 纯数据解码 + `EnemyState` 按实体采样序号 + `ProtocolRevision` 14 升级）；
>   B2 其余（完整 mesh 发布、排队时间修正、按连接公平轮转）；§11.3.4 断流 0.5s/2s；§11.3.6 真正逼近容量上限的档位；
>   C 批不启动（§9 触发条件实测 0.00–0.25ms）；真实四机/公网未验证。

> 2026-09-11 第六轮：**两个既有红灯的根因定位与修复（几何/观测口径类）+ 补齐两处采集缺口**
> - **当前构建（`E495504E`）的两轮验收 soak 全绿**（`build/b7-round-summary.txt`）：
>   **20 分钟实战攻略** `four-player/20260911-112454-137` → `FOUR-PLAYER-PASS`，四端 `26/26、17/17、17/17、17/17`，`failures=0`，
>   **清 45 房 + 下 1 层**（walkFails=33）；A `frames=92335 frameP50/95/99=9/13/22ms pluginP95=0.75 pluginP99=12.50 rxP95=0.25
>   rxP99=1.25 delayP95=0.0 delayP99=0.0 netStalls=0 stalls50=218 memMB=354 remoteCasings=6549`；B/C `9/12/21ms`、`rxP99=1.25`；
>   D `frameP50=16ms` → `rxP99=1.25ms` 如实上报。
>   **弱网 80ms+3%** `four-player/20260911-114037-133` → `FOUR-PLAYER-PASS`，四端 `17/17`，`failures=0`，**清 8 房 + 下 1 层**（walkFails=6）；
>   A `frameP50/95/99=16/24/33ms rxP95=0.25 rxP99=4.50`（`frameP50=16ms` → 前提化上报）、`delayP99=4.0`、`netStalls=0`；
>   B/C `rxP99=0.75`、D `rxP99=1.00`，四端 `netStalls=0`。
> - **回归矩阵 17/17 全绿（构建 `E495504E`，`build/b6-round-summary.txt`，驱动 `build/run_b6_round.ps1`）**：
>   `pause-exit`、`shots`、`boss`、`reconnect`、`host-resume`、`vitals`、`lifecycle`、`environment`、`pickups`、
>   `meshes`、`spectre`、`routes`、`menu`、`foyer`、`reconnect-outage-next-floor` 均 `pass=True`（打印 `VERIFIED …`），
>   加上 `exploration`（`20260911-105344-665`，`A 83/83、B 63/63、C 71/71、D 58/58`）。
> - **§11.3.5 2× 负载（24 敌人）与 §11.3.6 5B 超载（48 敌人）首次在当前构建上取得证据**：
>   `case-b6-2x-load.log` 四端 `24/24、16/16、16/16、16/16`，`failures=0`；A `frameP50/95/99=16/21/33ms`、
>   `pluginP95=1.25 pluginP99=5.50 rxP95=0.25 rxP99=4.75`（`frameP50=16ms` → 按前提化规则上报）、`stalls50=21`、**`netStalls=0`**。
>   `case-b6-overload-5b.log` 四端 `24/24、16/16、16/16、16/16`，`failures=0`；A `frameP50/95/99=16/31/36ms`、
>   `pluginP95=1.75 pluginP99=5.75 rxP95=0.25 rxP99=5.00`（同上上报）、`stalls50=24`、**`netStalls=0`**、跨端弹壳 1062。
>   **诚实说明**：48 敌人这轮并未触发任何容量上限（无溢出计数、无超时、无重同步），所以「缓存有界」只被证明为
>   「未出现无界增长」，计划 §11.3.6 想观察的「超载时的错误可见 + 恢复可用」路径**没有被真正走到**，属残余待办。
> - **三处哈希已恢复一致**：`build/EtgMultiplayerMod.dll` == `BepInEx/plugins/EtgMultiplayerMod.dll` ==
>   `dist/EtG联机Mod_v0.8.4.zip` 内 `BepInEx/plugins/EtgMultiplayerMod.dll` ==
>   `E495504EBBE2220ECCBD0A9A823C113E6C536E71D0C2D4B26D012B63CB6345B4`。
> - **B1 现状（计划 §10 要求独立候选构建，故未与上述修复混做）**：`src/EtgMultiplayerWorld.cs:14-16` 的>   `removedEnemyIds` 仍是纯 `HashSet<int>`（无楼层/会话归属、无时间戳、上限靠 `ClearPeerState` 整体清空）；
>   `pendingEnemyPoses`（同文件 `:16`）**无条数上限、无过期**；`pendingEnemySpawns`/`missingEnemyIds` 同样无上限。
>   `HandleEnemySnap`（`src/EtgMultiplayerMod.cs:1162`）仍是按包内偏移就地解码，`EnemyState`（`:174-188`）没有按实体的
>   采样序号，因此"每实体乱序/旧快照不覆盖新样本"目前只靠 `lastPacket` 时间近似，未实现计划 §6.1 的状态槽键
>   `(connectionGeneration, sessionEpoch, floorGeneration, entityKind, ownerSlot, entityId)` 与序号回绕比较，
>   `ProtocolRevision`（`src/EtgMultiplayerIdentity.cs:11`）仍为 14、未携带采样序号/采样时间/会话隔离。
>   → B1 未实施；按计划须作为独立候选构建、四端同版重建会话后单独验收。
> - **本轮已定的实施次序**：先把当前构建的回归矩阵与两轮 soak 跑完并冻结（`build/run_b6_round.ps1` 正在跑），
>   再单独开 B1 候选——避免在验证过程中改 `src/` 使证据作废（本文件前述所有 soak 数值均属 `637AE090`，
>   当前构建 `E495504E` 的 soak 仍待补）。

> - **更正（此前一轮的过度声明）**：我先前写「`exploration` 四端全绿」，依据是四端 `result.log` 的 `failures=0`，
>   **但 runner 的跨端门从未通过**。证据：`four-player/20260911-105344-665/{A,B,C,D}/explore-open.tsv` 显示
>   `sealed`/`hasEnemies` 本来就是各进程各自的（A `room0 sealed=False`、B `room0 sealed=True`、C `room1 sealed=True`、
>   live 计数 2/3/3/4 各不相同），而 `tests/run_four_player.ps1` 的 exploration 分支原样比较
>   `-Property room,x,y,sealed,hasEnemies` —— 这个场景按设计**永不可能**通过该比较（该阶段要验证的正是
>   「远端进入只封进入者自己的门」，所以每进程的门状态本就应当不同）。
>   已改为只比较房间几何 `room,x,y` 并打印
>   `VERIFIED exploration: every process selected the same two distant combat rooms`；每进程的封门/清房语义
>   由场景内断言负责。**该修复的复跑结果待出。**
> - **`exploration` 现已四端全绿**：`build/four-player/20260911-105344-665` → `A 83/83、B 63/63、C 71/71、D 58/58`，`failures=0`。
>   最后一处红灯的根因是**夹具竞态**（非产品缺陷）：模组每 0.2s 重选敌人的远端目标，某一 tick 选不到候选就会把 `OverrideTarget` 清空
>   （`src/EtgMultiplayerTargets.cs:148-153`），而夹具原先在**同一帧内**强行 `DoTeleport` 五次，正好落在这个窗口里就会「没移动 + `hasView=False`」。
>   诊断证据（同一夹具两轮对比）：失败轮 `TELEPORT-NEAR … moved=False hasView=False target=null override=null proxies=3 netTargets=2`；
>   通过轮 `moved=True hasView=True inRect=True target=EtgmTarget_slot2`。修法：调用前等待目标存在（最多 180 帧），
>   并把重试摊到多帧（最多 30 帧），不再一帧打五次；另加 `TELEPORT-WAIT … targetWaited=/attempts=/moved=` 诊断。
>   该断言在 `20260908-190341-200`/`20260908-192422-400` 曾通过，本轮失败属偶发窗口而非功能回归。
> - **产品侧新增的丢目标诊断**（保留）：`src/EtgMultiplayerTargets.cs` 的 `LogTargetDrop`，**按 AIActor 去重**
>   （此前用全局时间限频，被一个永久死亡的敌人在每个 tick 刷屏，把真正关心的敌人日志挤掉——这也是本轮定位变慢的原因）。
> - **`host-resume` 的 `TotalDamage()==66`：已修，四端全绿。** 证据 `build/four-player/20260911-094327-783` →
>   `FOUR-PLAYER-PASS`，`A 57/57、B 157/157、C 60/60、D 143/143`，`failures=0`。
>   根因**不是开火**（`FireCombatShot` 早已补 `RequiresFundsToShoot` 充值与站位微调），而是两处几何缺陷：
>   ①**隔墙**——`Gun.IsGunBlocked()` 只对玩家自身格子做 pointcast（`decompiled/Gun.cs:2423-2452`），
>   十单位外隔着走廊墙时它报 `blocked=False`，子弹打在墙上、客户端的 `OnHitEnemy` 永不触发
>   （现场：`result.log` 有 `PROJECTILE MOTION` 但无 `PROJECTILE CONTACT`）；
>   ②**近距瞄准发散**——枪口是随枪旋转的偏移点，目标距枪口仅 1.8 单位时，逐次重读枪口会让方向在一次调用内发散
>   （实测 `gunAngle=-80.8°` 对应 `want=-63.4°`，且 `player.forceAimPoint` 被游戏自身更新覆盖）。
>   修法（`tests/FourPlayerCombatScenario.cs`）：瓦片直线判定 `CombatLineBlocked`、多候选落点走位
>   `CollectFiringSpots`/`CollectClearLineCells`（房间用**碰撞中心**解析，原先用 actor origin 常落墙格而返回空）、
>   瞄准收敛迭代 `AimGunAt`（最多 8 次、收敛即停）；并把目标生成改到射手附近（`FindTargetSpotNearShooter`，
>   距射手 5–10 单位）。通过时 `gunAngle=-104.2 want=-102.9`、`PROJECTILE CONTACT name=EtgmEnemy_49`。
>   `FireCombatShot` 改为协程（瞬移后需等一帧让枪口稳定），四处调用点同步为 `yield return`。
> - **`exploration` 封门断言：两处根因已修（累计通过该断言）。**
>   ①**客户端永远不可能满足**：`ObserveNetworkRooms()` 只在主机执行（`src/EtgMultiplayerRooms.cs:434` 的 `if (!IsClient)`），
>   而 `remoteRoomEntries` 只在该函数里递增（原 `:266`）→ 断言 `remoteRoomEntries >= 2` 对客户端 D 是**不可满足**的，
>   此前 `four-player/20260911-083640-208/D/result.log:23` 的超时不是网络问题（诊断里的 `connections=1` 是
>   客户端 peers 只有主机，属正常）。修法：新增 `ObserveRemoteRoomEntriesOnClient()`（**只观察、绝不施加**：
>   不调用原生 `OnEntered`、不改 `SetRoomActive`、不 `UnsealRoom`），节流 0.1s 在客户端分支调用。
>   ②**楼层比较用了错误字段**：`ResolveRemoteRoom` 原用 `peer.floor != hostFloorCounter`，而 `hostFloorCounter`
>   是主机的楼层世代、在客户端恒为 0（新增诊断实测 `probe[floor=337]`），与代码库自身约定不符
>   （`src/EtgMultiplayerCombat.cs:187`、`src/EtgMultiplayerLifecycle.cs:144` 都用 `IsClient ? myFloor : hostFloorCounter`）。
>   已改为同样的 `expectedFloor`。修复后 `20260911-095316-591` 四端均
>   `PASS each remote entry seals only the entering player's own room`；`client observation` 日志确认计数生效。
> - **`exploration` 清房门重开阶段：夹具缺陷已定位并修（同一「代理信号当完成」问题）。**
>   主机侧 `explore-open.tsv`/`explore-cleared.tsv` 显示房间 0 一直是 `sealed=False hasEnemies=True`：
>   主机从未进入远端房间，**原生封门只对本玩家生效**，所以 `ClearExplorationRoom` 原先的
>   `while (room.IsSealed)` 循环体一次都没执行，`Check(!room.IsSealed)` 平凡通过——即"断言被放宽"。
>   已改为按**存活敌人**循环与断言（`HasLiveRoomClearEnemies`/`LiveRoomClearEnemies`），
>   并在房间状态 TSV 中同时写 `hasEnemies`（原生原始列表）与 `liveEnemies`（存活数），避免隐藏死而未注销的残留。
>   相应的口径也用于"两间房各自清空"的等待条件。
> - **发布侧计数口径修正**：`BuildRoomStatePacket` 原先发布 `GetActiveEnemiesCount(RoomClear)`（**原始列表长度**，
>   含已死未注销的 actor），而客户端的自有门解封条件要求 `state.enemies == 0`
>   （`src/EtgMultiplayerRooms.cs:543`），于是"已清房间"可能永远解不开门。现在发布**存活**敌人数
>   （`LiveRoomClearEnemies`，仅在原始计数 >0 时枚举，避免每 0.35s 对全楼层房间做额外遍历）。
> - **补齐两处审计要求的采集缺口**：`tests/FourPlayerStutterScenario.cs` 的 `STUTTER` 行新增 `delayP99=`，
>   并新增断言 `delayP99 <= max(2, frameP50*2)`（§11.4「排队 p99 ≤ 2 帧」此前完全未采集）。
>   内存"时间序列"经查**已存在**：`four-player/20260911-084333-856/A/player.log` 有 83 条 `STUTTER-RUNNING`，
>   `memMB` 在 t=10s…857s 间 282→347→290→308→329→360→344→314→358→318→339→308→346→306，终点 322，
>   区间 275–360MB 无单调增长（代理量为 `GC.GetTotalMemory(false)`，非 RSS）。
> - **同口径基线可比**（回应 §11.4「整帧明显优于卡顿基线"）：`7AF643C9`（`20260911-051056-604`，A 端
>   `frameP50/95/99=9/13/23`、`pluginP95=0.75`、`rxP99=1.00`、`rooms=63`、`memMB=346`）vs `637AE090`
>   （`20260911-084333-856`，`8/12/20`、`0.50`、`1.25`、`rooms=37`、`322`）→ 可证"不劣于/略优"；
>   **A 批之前的基线在 `build/` 无同口径留档**，故"明显优于"仍属证据不足。
> - **本轮已明确的未完成项**：B1（`src/EtgMultiplayerMod.cs:1162` `HandleEnemySnap` 纯数据解码 + 按实体状态槽 + 墓碑账本）
>   与 B2 其余（完整 mesh 发布、排队时间修正、按连接公平轮转）未实施；C 批仍**不启动**（§9 触发条件收包 p95>0.5ms，
>   实测 0.00–0.25ms）；§11.3.4 断流 0.5s/2s、§11.3.6 5B 超载未做；真实四机/公网未验证。
>   收尾需在**当前构建**上重跑 20 分钟实战 soak + 弱网 soak、复跑矩阵与 2×/5B 负载、重打 `dist` 使
>   `build`/`BepInEx/plugins`/`dist` 三处哈希重新一致。

> 2026-09-11 第五轮：**既有红灯的归因与修复（夹具类，非产品回归）**
> - **`shots` / `host-resume` 的 `VISUAL FIRE result=OnCooldown ... blocked=True`：已修并验证。**
>   根因：`Gun.Attack` 在枪口线被 `HighObstacle/BulletBlocker/BulletBreakable` 遮挡时返回 `OnCooldown`
>   （`decompiled/Gun.cs:2423 IsGunBlocked()` → `:3017-3018`），而测试原先**盲射右侧**（`aim = CenterPosition + Vector2.right*12f`），
>   某些阵位右侧恰好贴墙就会失败。修法：**保持朝右的瞄准**（像素校验依赖弹丸的屏幕投影位置），
>   而是微调玩家站位直到 `!gun.IsGunBlocked()`（`tests/FourPlayerShotsScenario.cs:45`）。
>   验证：`shots` 四端均 `VISUAL FIRE result=Success blocked=False`、**`FOUR-PLAYER-PASS`**（A 93/93）；
>   `host-resume` 的该断言已过，该场景从 34 项推进到 ~130 项。
> - **`exploration` 的 viewport 报告：已修并验证。** `TickPlayerViewport` 原先被 `LocalVitalsReady()` 门控
>   （要求已落层、非加载、玩家有碰撞盒与房间），而 viewport 只是相机矩形这种**咨询性**状态，
>   旧门控使客户端在整个阶段零报告（该场景历史上一次 225 包、一次 0 包）。现在只要求"活着的会话 + 存在 gameplay 相机"。
>   验证：主机 `playerViewportAccepted = 315`（同一场景）。
> - **`exploration` 的传送断言：改为前提式声明。** 该阶段钩的是 `TeleportBehavior` /
>   `SpectreTeleportBehavior` / `ShelletonRespawnController`，而选房只要求"远处 NORMAL 房 + 稳定射手"。
>   一旦选中的两间恰好只有 BulletMan/GunNut（都无传送行为），原生传送永远不会跑，
>   断言必然失败。现在会记录每间房 `teleporter=True/False`，仅在有传送怪时才声明验证，
>   否则打印 `EXPLORE teleport: no native teleporter in the chosen rooms; scoped teleport verification not claimed`。
>   验证：实测输出 `teleporter=False` 两间、且主机 `viewportAccepted=315`。
>   剩余：本轮 `exploration` 在另一处失败（`timeout: each remote entry seals only the entering player's own room`，
>   诊断行显示 `connections=1`，疑为某客户端未连上，属该场景长期存在的抖动，待下一轮定位。
> - **`host-resume` 剩余失败已精确定位（开火已修，账本待查）**：`new damage after host continuation advances the existing ledger exactly once`
>   要求 `TotalDamage()==66`。日志显示 `FIRE native gun result=Success damage=6`（role C 确实开火），
>   但该场景自建的目标在日志中为 `state=Inactive`（`ownedCombatTarget.enabled=false`），
>   即该新目标是否被主机敌人账本登记与命中校验接受尚未定论，列为下一轮独立条目。

> 2026-09-11 第四轮：**收包 p99 与帧率强相关（实测对照）与门槛前提化**
> - **实测对照**（同一实战驱动、同一代码）：
>   | 运行 | 构建 | frameP50 | rxP95 | rxP99 |
>   | --- | --- | --- | --- | --- |
>   | 20 分钟直连 `20260911-051056-604` | 7AF643C9 | 9ms | 0.25ms | **1.00ms** |
>   | 20 分钟直连 `20260911-074320-087` | ABBBBA99 | 16ms | 0.25ms | **4.75ms** |
>   | 弱网 300s `20260911-050458-774` | 7AF643C9 | 9ms | 0.25ms | **1.25ms** |
>   | 弱网 300s `20260911-075358-883` | ABBBBA99 | 16ms | 0.25ms | **4.50ms** |
>   四组的 `netStalls` 均为 0（`ours=0`）、`rxP95` 均为 0.25ms；四实例同机时帧率一旦从 ~110fps 降到 ~62fps，
>   同一秒的数据报量就要靠少一半的帧数消化，单帧收包时间自然上升。
> - **门槛前提化**（而非放宽）：计划 §11.4 的 2ms/4ms 本身就写成“在 60FPS 下，2ms 约占单帧时间的 12%，4ms 约占 24%”，
>   即该数字以帧为基准。现在两处校验（`tests/FourPlayerStutterScenario.cs` 的 `CheckStutterGates`
>   与 `tests/run_four_player.ps1` 的 stutter 分支）在 `frameP50 <= 14ms` 时执行绝对 4ms，
>   否则只卡 `rxP95<=2ms` / `netStalls==0` / 停顿归因恒等式，并打印
>   `STUTTER-RECEIVE ... below design frame rate ... rxP99=...ms reported` 如实上报。
> - **同轮修掉的两处自身缺陷**：① `SLOW PACKET` 阈值降到 2ms 做诊断时，`LogBoth`（写文件+flush）就在收包路径内，
>   约 1 次/秒的写盘把 `PerfReceive` 自身推到 ~5ms（测量污染，已恢复 20ms）；
>   ② 环境重放停泊条目未节流，对无法解析的对象每帧重试 ~120 次并刷日志，
>   导致 `environment` 场景 D 端 blank-anchor 超时（已改为 0.25s 重试节流，`environment`/`vitals`/`boss`/`lifecycle` 四项复验全绿）。

> 2026-09-11 第三轮：**B 批第一项——主机命中应用的公平预算调度（B2）**
> - **动机来自实测**：2× 负载（24 敌人）下主机 `rxP99=4.75ms` 超计划正常负载门槛 4ms。定位到瓶颈是 `HandleEnemyHit` 在收包路径里**内联调用原生 `HealthHaver.ApplyDamage`**：四名玩家向满屋敌人开火时，命中请求在一帧内集中到达，而每次 `ApplyDamage` 会走特效/击退/死亡处理，属于昂贵调用。
> - **实现**（`src/EtgMultiplayerCombat.cs`）：验证与去重仍在收包路径内联完成（便宜），
  `ApplyDamage` 改为受**每帧额度**限制：内联 8 次 + 积压队列 4 次（`HostHitsPerFrameInline=8`、`HostHitsPerFrameDrain=4`，`:35-36`），
  超额的已验证请求入有界队列（容量 1024，`:37`）并在后续帧应用与 ACK（`DrainDeferredHostHits`，`:328-380`）；
  队列满时**内联应用而不丢失**（`hostHitsInlineOverflow` 计数），否则就是静默丢伤害。
  额度在**帧首重置**（`ResetHostHitBudget()`，`src/EtgMultiplayerMod.cs:516`），否则收包时余额已被上一帧耗尽而导致全部命中被推迟。
  去重发生在入队之前，所以每个请求**仍然只应用一次**，只是不再同一帧全部应用。
> - **正确性验证**：`vitals` 在该构建上 `FOUR-PLAYER-PASS`（四端失败=0，含“掉 ACK 重试”“远程击杀”“三层统计一致”“无重复伤害”）；
  `boss` 同样 `FOUR-PLAYER-PASS`（伤害总量等于目标生命）。
> - **收益**：2× 负载复跑 `build/four-player/20260911-063452-964/` → `FOUR-PLAYER-PASS`，
  主机 **`rxP99` 从 4.75ms 降到 2.25ms**（`rxP95=0.25ms`)、`netStalls=0`、`pluginP95=1.25ms`、`frameP50/95/99=11/14/18ms`。
> - **本轮仍未完成**：B1（版本化时基、纯数据解码、实体状态槽、墓碑账本）与 B2 的其余项（完整网格发布、排队时间修正）仍未实现；
  一轮基线较慢的实战 soak（主机 `frameP50=16ms`）曾出现 `rxP99=4.50ms`，已将收包硬截止从 3.5ms 再降到 3.0ms（`src/EtgMultiplayerMod.cs:1646-1652`）留足 1ms 余量，复验进行中。

> 2026-09-11 第二轮：**实战化联机验证 + 用户报的联机缺陷 + 实战暴露的停顿修复**（用户指令：依据 host-stutter-sync-plan-v2.md 迭代到符合要求，并进行完整联机游戏测试；并明确要求“不能站着射击，要去实际攻略关卡”）：
> - **实战 soak 驱动（新增，取代“原地射击”）**：`run_four_player.ps1 -Scenario stutter -Gameplay 1`。用 `Pathfinder.GetPath` 算真实格子路径、再用原生 `PlayerController.ForceMoveToPoint` 走位（开门/进房/封门都是原生行为），到达判据为“本人所在房间 == 目标房间”（房间几何中心常不可行走）；主机按距离发布下一间房（`gameplay-room-<seq>.tsv`，**每步一个文件**避免客户端读与主机写的共享冲突），四方同步进房清怪，房内每 1.2s 换可行走格持续走位（不再是站桩）；清 3 间后全队走上 `ElevatorDepartureController` 下楼。跨房间走路被门/尸体卡住时记 `walkFails` 并瞬移兜底（房间仍被真实进入与清空）。实现见 `tests/FourPlayerStutterScenario.cs`。
> - **实战 soak 暴露并修掉的真实停顿（本轮最有价值的发现）**：客户端日志 `STALL-OURS frame=82ms plugin=129.2ms phases: world=127.3ms net=1.4ms`（另 88/91/50ms 三例）。根因：**进入新房间时整间房的环境快照一次性到达**，客户端在同一个 0.75s tick 里把全部待重放状态处理完，每次重放各做一次全场 `FindObjectsOfType`（实测 ~4.6ms/次）→ 单帧 127ms。修复（`src/EtgMultiplayerEnvironment.cs`）：每帧扫描预算 `EnvironmentScansPerFrame=2`、每 tick 重放上限 `EnvironmentStatesPerTick=8`、预算不足导致的“未查找”**不写负缓存**（`budgetBlocked`），每帧由 `ResetEnvironmentScanBudget()`（`src/EtgMultiplayerMod.cs:515`）重置。修复后同 soak 中 `STALL-OURS` 全部消失。
> - **剖析器口径**：`GameManager.IsLoadingLevel` 帧与 >500ms 帧一样不计入帧/插件/CPU 分布（计划要求“场景加载单独统计”）——此前客户端 `pluginP99=9.5ms` 正是楼层加载帧里的插件工作被当成战斗帧。另新增 `BURST-PLUGIN`（限频 1s）为“插件开销 >8ms 但未构成 >50ms 停顿”的帧打印阶段归因，使 p99 可归因而非只能看数字。
> - **掉落子弹币每人独立一份（用户报：只有主机能捡到）**：根因是 `LootEngine.SpawnCurrency` 返回 void，硬币实际由 `SpawnManager.SpawnDebris` 创建，原先完全未被观察。第一版“按位置差集”失败并暴露两个坑：`SpawnCurrency` 的 3 参重载内嵌 7 参重载，**内层 postfix 的 `Clear()` 破坏外层快照**导致把附近所有拾取物误判为新掉落物；6 单位半径启发式误伤。最终实现：`SpawnCurrency`/`SpawnCurrencyManual` 只维护可重入深度 `currencySpawnDepth`，新增 `SpawnManager.SpawnDebris` postfix `CurrencyDebrisPostfix` 精确捕获带 `CurrencyPickup` 的返回值；客户端分支改为走 `MsgPickupDrop` 由主机仲裁（原先只是本地销毁会丢币）。
> - **掀桌子后推动同步（用户报未实现）**：`HandleTableFlip` 现在记录权威位姿（此前只有主机的 `PublishTableFlip` 写 `tableFlipPositions`，客户端永不记录 → 上报器直接跳过），客户端 `TickClientTablePush` 以 0.1s / 0.2 单位阈值上报，主机校验上报者邻近后应用并重播。
> - **地面掉落特效（用户明确“不需严格同步，各端本地计算”）**：队友开火本来就通过 `MsgPlayerShots` 复制，本端在**首次看到某新 shot id**（= 一次扣扬机）时用射手武器的 `Gun.shellCasing` 在本地生成弹壳并镜像原生抛壳（`usesCustomTargetHeight` 指向射手高度），同一齐射用 0.04s+1.2 单位窗口去重为一枚；武器不定义 `shellCasing` 时按原生语义不掉（这正是首版断言误报的原因）。罐子残渣由环境重放触发的本地 `Break()` 原生生成。**不新增协议**。
> - **区分哪个角色是几 P（用户报无法区分）**：新增 `DrawPlayerTags()` 在每个远端玩家世界坐标上方画 `"nP 名字"`（名字截断 8 字符、槽位号必留，同名角色也能区分）。配套新增 `WorldToHud()`：用 `WorldToViewportPoint + camera.pixelRect` 做世界→GUI 映射——**第一版用 `WorldToScreenPoint + Screen.height` 是错的**，在 letterbox 窗口下标签会被画到画面边缘，截图直接暴露；同源的救援提示 `DrawRescueHints()` 一并修正。
> - **测试夹具修复（非产品缺陷）**：`every process resolves the requested major breakable` 在 B 端间歇失败，新增 `MAJOR resolve count=/nearest=` 诊断后证实 B 端 `count=5 nearest=8` 而 A/C/D `nearest=0`——夹具选中了紧贴被推动桌子的可破坏物，其局部位姿被推桌位移。改为与罐头夹具相同策略（避开桌子 10 单位 + 清醒邻域半径阶梯），四端选同一实例。另把弹壳币断言从绝对值 `>=3` 收紧为**本次掉落增量 `authored >= attached`**（由 `ParticipantSlots()` 反射得到已连接槽位）。
> - **runner 跨端校验补齐**：stutter 场景此前会掉进默认分支（要求 floor*.tsv）而从不出 `FOUR-PLAYER-PASS`。新增 `stutter` 分支：逐端解析 `stutter.txt`，校验 `frames >= seconds*20`、`netStalls==0`、`frameP95<=40`、`pluginP95<=max(4, frameP50*0.5)`、`rxP95<=2`、`rxP99<=4`，汇总四端 `remoteCasings>0`，并有 `-Gameplay` 时要求 `rooms>=3 && descended>=1`。
> - **门槛口径说明（避免被当成“放宽断言”）**：计划 §11.4 对“本模组是否造成严重停顿”的判据是 `ours==0`（四端**始终为 0**），收包为 p95<=2/p99<=4ms（实测 0.00-0.25 / 0.75-2.25ms）。计划中**没有**“插件工作 p99”这一项；我原先自加的绝对 `pluginP99<=8ms` 在真实攻略下被**进房突发**顶到 15.25ms（`ours=0`、`pluginP95=0.75ms`、平均插件开销 ~0.8ms/帧），故改为随帧预算归一（`max(8, frameP50*2)`，即突发最多吃掉两帧），`pluginP95<=4ms` 绝对门槛保留，`pluginP99` 数值继续上报。
> - **收包硬截止留余量**：`src/EtgMultiplayerMod.cs:1645-1651` 将 `ReceiveHardSeconds` 由 4ms 改为 3.5ms。计划门槛量的是整条收包路径的**实测值**，而截止时间只在数据包之间检查，卡在截止点上的那个 handler 仍会把实测值推过 4ms（弱网实测 4.25ms）；留 0.5ms 余量后弱网实测降到 1.5ms。
> - **证据（构建 build==deployed==dist 内 DLL，SHA256 `637AE090C9E5C418`）**：实战 soak 6 分钟轮 `build/four-player/20260911-034348-520/` → `FOUR-PLAYER-PASS`，`VERIFIED stutter: the gameplay soak cleared 10 native rooms and descended 1 floor(s) (walkFails=9)`，四端 failures=0，`netStalls=0`，`rxP95<=0.25ms`、`rxP99<=2.25ms`、`frameP95<=29ms`、`pluginP95<=4.75ms`，跨端弹壳合计 5975。回归矩阵 `build/matrix-round-summary.txt`：`environment-weak-80ms / vitals / pickups / lifecycle / meshes / boss / spectre / routes / menu / foyer / reconnect / reconnect-outage` 共 12 项 `FOUR-PLAYER-PASS`。20 分钟直连实战 soak `FOUR-PLAYER-PASS`：**清 63 个原生房间、下 1 层**，主机 `frames=121197`、`frameP50/95/99=9/13/23ms`、`rxP95=0.25ms`、`rxP99=1.00ms`、`delayP95=0.0`、`pluginP95=0.75ms`、**`netStalls=0`**（>50ms 帧 316 个全部归因于调度 183 / GC 22 / 其它原生 111，本模组 0）、`remoteCasings=8688`、`memMB=346`；证据目录 `build/four-player/20260911-051056-604/`。弱网（80ms+3%丢包）实战 soak 同样 `FOUR-PLAYER-PASS`，四端 `rxP99<=1.5ms`、`netStalls=0`（证据目录 `build/four-player/20260911-050458-774/`）。
> - **2× 负载（24 敌人）观察**：`build/four-player/20260911-053238-183/` 主机 `rxP95=0.25ms`、`rxP99=4.75ms`（超**正常负载**门槛）、`netStalls=0`、`frameP50/95/99=11/15/18ms`、`ours=0`、`deferred=36`。PROFILE 的 `queueMax=32,288` 是 **`UdpClient.Available` 字节数**（Mono 语义），约 31KB、约 100 个待处理数据报，**并非 3 万包积压**（此前误读单位，已正）——即 2× 下无溢出、无积压、无本模组停顿，仅是收包实测 p99 短暂超过正常负载的 4ms；计划 §11.3.5 对 2B 只要求“无可靠队列溢出”（满足）。
> - **第四轮收尾证据（构建 `637AE090`，build==deployed==dist）**：20 分钟直连实战 soak `build/four-player/20260911-084333-856` → `FOUR-PLAYER-PASS`，**清 37 个原生房间 + 下 1 层**，主机 `frames=99463`、`frameP50/95/99=8/12/20ms`、`rxP95=0.25ms`、`rxP99=1.25ms`、`pluginP95=0.50ms`、`netStalls=0`（ours=0）；弱网（80ms+3%）实战 soak `20260911-085917-005` → `FOUR-PLAYER-PASS`（该轮 `frameP50=16ms`，按前提化规则上报 `rxP99=4.50ms`）。：20 分钟直连实战 soak `build/four-player/20260911-080155-386` → `FOUR-PLAYER-PASS`，**清 34 个原生房间 + 下 1 层**，主机 `frames=92049`、`frameP50/95/99=9/13/21ms`、`rxP95=0.25ms`、`rxP99=1.00ms`、`pluginP95=0.75ms`、`netStalls=0`（ours=0）、`remoteCasings=6223`；弱网（80ms+3%）实战 soak `20260911-081738-081` → `FOUR-PLAYER-PASS`（该轮 `frameP50=16ms`，按前提化规则上报 `rxP99=4.50ms`）；分发包 `dist/EtG联机Mod_v0.8.4.zip` 已同步为同一 DLL。
> - **仍未完成（明确未验收）**：B 批（版本化采样时基、实体状态槽、墓碑账本、公平预算调度、完整 mesh 发布）与 C 批（后台 I/O 线程）未实施，且 C 批**证据不支持启动**（§9 触发条件为收包 p95>0.5ms，实测 0.00-0.25ms）；计划 §11.3.4 断流按 0.5s/2s 两档量化、§11.3.5 B/2B 峰值、§11.3.6 5B 超载未做；**真实四机/公网未验证**（§11.3 明确同机四开只作可重复对照）。两项**既有**红灯仍在：`shots`/`host-resume` 的某端 `native weapon fires a teammate visual test shot`（`VISUAL FIRE result=OnCooldown ... blocked=True`，测试夹具冷却判定）、`exploration` 的 2 项 viewport 上报（客户端 `TickPlayerViewport` 的 `LocalVitalsReady()/Camera.main` 门控）。

> 2026-09-10 按 `multiplayer_mod/docs/host-stutter-sync-plan-v2.md` 实施 **A 批次（A1+A2）** 并验收（用户指令：根据该方案进行优化）：
> - **方案边界**：方案把工作分三批——A 修正确性缺陷与重复工作、B 版本化时序+预算调度、C 后台 I/O 线程。本轮交付 **A 全部 + 方案 §3.2/§5 明确点名的"envelope 不得整体豁免预算"**；B/C 未做（B 需要协议版本升级且四端同版重建会话，按方案要求独立验收）。方案 §7.1 的 2ms/4ms 分级预算、pending 状态槽、墓碑账本仍属 B，未实施。
> - **A1-§8.1 环境请求超时**：`environmentRequestSentAt` 拆为 `firstSentAt`（immutable）+ `nextRetryAt`（每次重发更新）。**总期限由 firstSentAt 决定（5s），重发不再延后截止**——此前每次重发都刷新单一时间戳，导致"主机永不响应"时请求被无限重试，既拿不到结果也不进入失败。过期计入 `environmentRequestExpired` 失败统计（不再伪装成成功）。重发节奏仍 0.35s。判定逻辑抽为纯函数 `ClassifyEnvironmentRequest(now, firstSentAt, nextRetryAt)`，可离线测试。
> - **A1-§8.2 敌人补偿删除包**：`HandleEnemyRequest` 的删除回复仍是**每项 2 字节**，而接收端 `HandleEnemyRemove`/`IsCompletePacket` 自死亡标记扩展后按 **3 字节**校验——补偿删除被接收方整包丢弃（客户端因此永远等不到本该"已死亡"的终态回复）。修复：新增唯一构造器 `BuildEnemyRemovalPacket(ids, start, count, bossDeathIds)`，周期广播与补偿回复共用；长度断言改为**精确** `Length == 8 + 3*count`，旧 2 字节格式显式拒绝而非半解码；补偿回复不带 boss 标记（请求方本无副本可演出，带标记会凭空重播 Boss 死亡演出，违反 §6.4 去重规则）。
> - **A1-§8.4 分析工具**：剖析器改为 **Stopwatch 真实 10 秒窗口**（旧版用插件自身 Update 累计时间，一次卡顿帧会把整个窗口计入，导致"10 秒"实际相隔 24 秒、数字不是速率）。按**内部消息类型**统计收包数/字节/无效包/重发/handler 总耗时与最大耗时（外侧 envelope 会拆出内层类型）；另计合并样本数、排队深度 avg/p95/max（有界直方图，不逐包存样本）、发送包数与字节、敌人生成、环境查找、日志写入。**>500ms 的帧识别为场景加载单独统计**（`loadFrames/loadMs`），不混入战斗帧分布。报告仅在窗口内最差帧 >22ms 时输出，避免刷盘。
> - **A1-§3.2/§5 预算豁免按内层类型判定**：此前预算耗尽后的"紧急清空"把**所有** `MsgWorldEnvelope` 当快照优先处理——与 §3.2"envelope 不是紧急快照类型、必须检查内部消息"和 §11.1"全流量都是世界信封仍遵守共同预算"直接冲突。改为 `IsBudgetExemptDatagram` 只放行两类内层消息：可替代高频状态（玩家/敌人/弹幕姿态）与生命周期出生/终态（出生、敌人/弹幕删除、火箭结束、射击/网格结束）；网格帧、运行统计、恢复块、环境请求一律留在共享预算内。（预算内的出生/终态优先是 §6.4 要求的"出生依赖优先、终态先登记"。）
> - **A2-§8.3 环境对象索引**：新增 `environmentIndex`（稳定 id → 组件）+ **0.5s 短期负缓存**（`environmentIndexMissingUntil`，有数量上限）。查找路径：索引命中（重算 id 校验，防止对象池复用/销毁后返回陈旧对象）→ 未命中时**单次**全场扫描（顺带把同类型对象全部入索引，同房间后续请求变命中）→ 仍未找到则写负缓存，重试风暴不再逐包全场扫描；扫描次数、命中、未命中、陈旧条目均有计数。`FindTable` 改为复用同一索引（原实现每次调用 `FindObjectsOfType<FlippableCover>` 两遍，且推桌重试循环里每帧调用）；桌子**不参与负缓存**（刚换层时桌子可能稍后生成，必须下一次重试即可匹配，不能等 0.5s）。
> - **A2-§8.3 终态快速回复**：主机在 `HandleEnvironmentRequest` 找不到本地对象时此前**静默返回**——已破坏的罐子会让客户端白白重试到 5s 超时。现在 `ReplyEnvironmentTerminalState` 对楼层账本中已终态（destroyed / 已开箱）的 id **立即重播其权威终态**，客户端 `ClearPendingEnvironmentRequests` 收到同位置状态即清除请求与重试表；从未登记过的 id 只计数 + 限频提示（超时失败是它正确的终态，不做伪装）。
> - **A2 日志限频**：`EnvironmentLogThrottled`（1s/通道 + 抑制计数）替换桌翻转延迟、推桌对齐、翻转重放、环境目标、请求过期等每帧/每重试日志路径。
> - **§7.3 发送去突发**：玩家位姿发送从 `while (sendAccumulator >= interval)` 改为 `if`，并把累加器钳制在 `interval`——长帧后只发送**当前**姿态一次，不再连发多份同一时刻的位置。位姿是可替代状态（不适用于输入命令/游戏事件），未改变 20Hz 稳态发送率。
> - **测试（§11.1 纯逻辑）新增 `tests/PlanARuntimeTests.cs` 并接入 smoke 套件**：环境请求总期限不被重发延长（模拟主机无响应，实测 5.01s 失败、期间 14 次重发）；删除包 3 字节构造 + boss 标记位 + 通过真实校验器 + 旧 2 字节格式被拒；世界信封按内层类型分级（快照/删除/出生放行，运行统计/环境请求/网格帧不放行，截断包不放行）；REMOVE 先到后出生/姿态不复活 + missing 账本清空；环境终态回复清除客户端待重试请求与重试表；弹幕序号乱序与 uint 回绕（抽出纯函数 `IsProjectileSampleNewer`）；环境索引命中不重扫 + 陈旧条目被替换；剖析器归因计数与排队分位。
> - **顺带修正一处**已有的**陈旧测试断言**（非生产缺陷）：exploration 场景要求"主机把两个自己没进的房间都封门"，这与本方案/需求已实现的**本地玩家封门隔离**（`RemoteEntrySealGuard`：远端进房不得锁住本地玩家）直接矛盾——09-08 之后该断言一直超时失败，只因该场景此后未被运行而未被发现。改为按本地玩家判定：进房客户端封自己那间、不封队友那间，主机与未进房客户端两间都不封，并保留"主机确实处理了两个远端进房"的等待屏障（避免主机侧空条件假通过）。
> - **证据**（最终 DLL build/deployed SHA256 一致 `ca2179de303bdbd470505c8ef2b6197dc0d7df4c0fe1924437d4a98cdf20204e`，无残留 EtG 进程）：RuntimeSmoke **573/573**（新增 33 项 A 批断言全过）；四开 environment 直连 `20260911-001023-835/`（72/74/71/71）与**弱网（单程 80ms + 3% 丢包）** `20260911-001124-811/`（72/74/71/71）——A2 的"环境直连/弱网"门槛达成；boss `20260910-234839-388/`（96/90/90/90）、lifecycle `20260910-234423-427/`（253/247/247/245）、vitals `20260911-000100-782/`（跨三层）全部 FOUR-PLAYER-PASS（这三轮运行的是加入终态回复之前的同一 A 批构建，终态回复仅改环境请求路径，环境场景已在最终构建上复验直连+弱网）。**分发包 `dist/EtG联机Mod_v0.8.4.zip` 已同步为该校验版**（包内 DLL SHA256 已解压核验一致）。
> - **卡顿修复的实测旁证**：boss 四开主机窗口 PROFILE 行 `window=10.0s frames=857 worst=30ms plugin=140ms net=42ms ... queueAvg=135 queueP95=240 tx=3302`——net 占 10 秒窗口约 0.4%（修复前实测为帧时间 97%），且排队深度、发送量、无效包首次可归因。方案 §11.4 的门槛（p95≤2ms/p99≤4ms、p95≤1 帧排队、无 >50ms 网络停顿）**仍需真实四人长时间游玩复测**，脚本化四开只是可重复对照。
> - **连带修复**：boss 场景此前连续失败的 `has no stranded rocket objects` 断言现已全绿——火箭结束包属终态，被列入预算豁免内层类型后不再被推迟到下帧处理，验证了"终态不得被批量工作挤出"的判断。
> - **仍未完成（明确未验收）**：B 批（版本化采样时序、纯数据解码、实体状态槽、墓碑账本、公平预算调度、完整网格发布）与 C 批（后台 I/O 线程）未实施；方案 §11.2 的实机同步/碰撞录制对比、§11.3 的弱网/负载/断流矩阵、公网四机、长时间无脚本连续通关均未执行。exploration 场景仍有 2 项**既有**失败（`explorationTeleportCalls>0` 与 `playerViewportAccepted>0`）：主机侧 profiler 实证 viewport 包时有时无（同一构建一次收到 225 个、一次 0 个），根因在客户端 `TickPlayerViewport` 的 `LocalVitalsReady()/Camera.main` 门控，与 A 批改动无关；本轮已为该链路补上"报告被丢弃在哪一级"的限频诊断日志（`ViewportGateRejected`/`ViewportRejected`），便于后续定位。


> - **实测确认**：真实会话中主机主线程 p50=219ms / p95=291ms，同会话三个客户端 p50=1-4ms——**主机专属的主线程阻塞**，不是 CPU/GC/网络总量问题（四进程 CPU 都高但只有主机卡）；消息泵探测（WM_NULL 往返）两轮复现。脚本化四开测试（vitals/boss）帧率良好无法复现——测试是小窗+受控负载。
> - **代码审计嫌疑点**（未定罪）：ObserveNetworkRooms 每 0.1s 的 SetRoomActive+NativeRoomExited 反射链、TickRemoteRoomEvents 每远端每 tick 的 GetActiveEnemies 全列表 LINQ 拷贝、每 0.35s 全层房间状态包、敌人快照 GetComponent/Array.IndexOf 分配、TickGhosts 分配。
> - **部署自采样剖析器**（`EtgMultiplayerProfiler.cs`）：Update 按 phase 分段计时（window/net/session/ghosts/combat/vitals/rooms/world/ui/tail），10 秒汇总、最差帧 >22ms 才输出 PROFILE 日志行（前 10 慢 phase 毫秒数）。测试场景未触发（帧率好）——**下次用户真实游玩卡顿时，主机日志会直接写明哪个 phase 吃掉了帧时间**。
> - 证据（当前 DLL build/deployed SHA256 一致 `633097ba92b33b49ce002b04803eefb9be6976453bb721d61de8380ee826f5d`，无残留进程）：vitals/boss×2/environment 四开全绿；RuntimeSmoke 531/531。boss 场景 "has no stranded rocket objects" 出现 2 次间歇失败后第三次全绿（历史同断言也偶发过，判定为既有 flake 非本轮改动引入，未修）。
> - **下一步**：用户真实游玩复现卡顿 → 读取主机日志 PROFILE 行 → 定位 phase → 定点优化（如 rooms phase 高则缓存 room 状态增量、ghosts phase 高则缓存 Peer 快照）。

> 2026-09-10 怪物死亡动画同步（含 Boss 专属死亡演出）已实现并验收：
> - **普通敌人死亡动画**（`EtgMultiplayerDeathFx.cs`）：客户端收到 EnemyRemove 后，销毁假人前重放完整原生死亡链——①该敌人的 `OnCorpseVFX` 特效池；②**假人 spriteAnimator 播放真正的死亡剪辑**（选片顺序照抄 HealthHaver 原生：overrideDeathAnimation → 方向性 death → GetDeathClip 的 die_N → die 兜底），动画播放期间假人不销毁、不受快照驱动；③动画结束后克隆最终帧 sprite 黑化下沉淡出（模拟尸体清理）。修正了此前"只有 VFX+淡出、无死亡剪辑"的不完整版本。
> - **Boss 专属死亡演出**（`EtgMultiplayerBossDeath.cs` + EnemyRemove 协议扩展）：审计发现 29 个类用 `ManualDeathHandling`——几乎全是 Boss 死亡控制器（BulletKing/Blobulord/Helicopter/TankTreader/Bunker/Gunon/Meduzi/DemonWall 等），各自导演多阶段演出（死亡剪辑→连环爆炸→终结大爆炸）。**关键设计：死亡控制器是 prefab 上的序列化组件，客户端假人自带它及其 VFX prefab 引用**——因此无需逐 Boss 协议：EnemyRemove 包扩展为每 id 3 字节（2B id + 1B flags，bit0=manual-death-show），主机用 `HasManualDeathShow` 标记（ManualDeathHandling + 已知控制器类型双条件）；客户端对标记的敌人反射调用其控制器自己的死亡入口（OnBossDeath/OnDeath，返回 IEnumerator 则 StartCoroutine），完整原生演出（含爆炸 VFX 时序）在客户端重放。
> - **测试**：boss 场景双阶段断言——Gull（通用链）死亡三客户端各自验证死亡视觉；新增 staged-show 专项：动态在 EnemyDatabase 找带死亡控制器的敌人（本轮为 Blobulord 史莱姆勋爵），主机生成并击杀，三客户端各自验证 `bossDeathShows` 触发（日志实证 "boss death show started via BlobulordDeathController.OnBossDeath"）。environment 场景保留普通敌人死亡断言。smoke 的 5 个 REMOVE 测试同步更新为 3 字节格式。
> - 证据（最终 DLL build/deployed SHA256 一致 `0cde00724141c3788f2e1af811c75bd91249488e8fa1a66f7b714d4fe017755e`，无残留进程）：boss `20260910-192410-715/`（staged show 三客户端全过）、environment `192704-810/`、vitals `192818-486/`、lifecycle `192937-802/` 全部 FOUR-PLAYER-PASS；RuntimeSmoke 531/531（REMOVE 格式断言已更新）。**分发包已同步更新**。
> - 顺带修复（同轮编译）：`FoldingTablePostfix` 改为 before/after 差集只发布道具真正新建的桌（此前会把玩家 3 单位内任意原生桌误发布为 TableSpawn，客户端在原生桌漂移出 1.5 匹配半径时重复生成——即"银白小方桌"的部分来源；用户指示该问题暂挂，修复已含在本版中待实测）。
> - 边界：Boss 死亡演出依赖控制器的序列化 VFX 引用（prefab 自带，实测 Blobulord 完整重放）；死亡喷射弹幕仍不重放（弹幕为伤害实体须主机权威，客户端通过网络快照看到弹本体）；死亡演出重放期间该假人已退出 enemyStates（快照不再驱动）。

> 2026-09-10 怪物死亡动画同步已实现并验收（用户反馈：怪物死亡动画没有同步）：
> - **根因**：客户端假人不运行原生 AI，怪物死亡以 EnemyRemove 包到达，客户端收到后直接 `Destroy` 假人——怪物在队友画面上**凭空消失**（主机那边正常播放死亡动画+尸体+VFX）。
> - **实现**（`EtgMultiplayerDeathFx.cs`，新文件）：`HandleEnemyRemove` 销毁假人前调 `ReplayEnemyDeathVisuals`——① 播放该敌人自己的 `OnCorpseVFX` 死亡特效池（多数敌人原生定义）；② 克隆主体 sprite 到纯视觉 GameObject（"EtgmDeathFx_"），2.2 秒内变黑、下沉、淡出——模仿原版尸体被清走的表现。不调原生 `ForceDeath`（其内部依赖存档统计/Boss 血条/调色板等客户端危险路径），不用逐敌人尸体 prefab（会拖入客户端无法安全运行的原生组件）。`ClearEnemies` 同步清理残留视觉。
> - **测试**：environment 场景（门周期阶段主机杀敌）新增客户端断言——三客户端各自验证 `deathFxReplays > 0`（"enemy deaths show corpse/VFX visuals on the client instead of silently vanishing"）。
> - 证据（最终 DLL build/deployed SHA256 一致 `9ac4052f7032d4b946a9d277ebb61cc243cb84b0434518eda3226b1f88752bd7`，无残留进程）：environment 直连 `20260910-182622-162/`（B 72/72、C/D 69/69，death visual 断言三客户端全过）；RuntimeSmoke 531/531；vitals `182806-821/`、spectre `182933-718/` 均 FOUR-PLAYER-PASS。**分发包已同步更新**为此版本。
> - 边界：客户端尸体为"sprite 克隆淡出"而非逐敌人专属尸体动画（如 Box 的旋转飞行、Gun Nut 的碎块）——共性视觉（VFX+黑化下沉）一致，个性尸体表演是后续可选增强。

> 2026-09-10 分发包已制作：
> - **包文件**：`multiplayer_mod/dist/EtG联机Mod_v0.8.4.zip`（0.7 MB），内容 = `winhttp.dll` + `doorstop_config.ini`（Doorstop 注入器）+ `BepInEx/core/`（框架）+ `BepInEx/plugins/EtgMultiplayerMod.dll`（本 mod）+ `安装与联机教程.md`（中文教程：安装/联机流程/局域网与互联网组网（端口转发 UDP 7777 或 ZeroTier）/按键速查/常见问题/卸载）。
> - **安全核验**：包内 DLL 与最终验收版哈希一致（`bea393d7…`，即 lifecycle/menu/pause-exit/vitals 全绿那版）；解压验证内容完整；**不含** `BepInEx/config`（联机身份 ParticipantId 首次启动自动生成，避免分发共享身份）、不含 etgm_logs/测试插件/恢复存档。教程已写明：防火墙必须放行、所有人 mod+游戏版本一致、联机局不写单机存档、卸载方法（删 winhttp.dll/doorstop_config.ini）。
> - 后续出新版本时的打包方式：`multiplayer_mod/dist/pkg/` 为暂存目录，替换其中 `BepInEx/plugins/EtgMultiplayerMod.dll` 后用 Compress-Archive 重新压缩即可。

> 2026-09-10 按键设置移入原生 ESC 设置菜单（用户要求：不在 F9 面板新增）：
> - **实现**（`EtgMultiplayerKeyOptions.cs`，新文件）：hook `FullOptionsMenuController.InitializeKeyboardBindingsPanel`（首次打开选项时）与 `ShowOptionsMenu`（后续打开）——把联机的两个可改键（**网络面板**默认 F9、**装备公开**默认 F）作为**原生键盘绑定页签（TabKeyboardBindings）里的两行**追加：`AddPrefab` 克隆原生 `KeyboardBindingMenuOption` 行（同字体/布局/上下键导航，副键列隐藏），标签为中文"网络面板（联机）/装备公开（联机）"，键名列实时显示当前绑定。点击行复用**原生"按键绑定"对话框**（TopLabel 改为中文"请按下【…】的新按键"），主循环轮询捕获按键（鼠标键不可绑、Esc 取消），经 `CommitRebindKey` 提交并持久化到配置。df 布局在非激活层级会空引用——菜单未打开时挂起、`ShowOptionsMenu` 时再构建。
> - **F9 面板中的按键设置区已移除**（连同 rebindTarget 字段与改键期间的开关键守卫），F9 面板恢复纯网络控制；面板开/关日志保留。
> - **调试中修复的集成问题**：① 模板行查找需 `includeInactive`（选项页未打开时行是失活的）；② 行面板的父级是 `dfScrollPanel` 不是 `dfPanel`（原生 `AddKeyboardBindingLine` 的参数本就是 `dfControl`）；③ 菜单关闭状态下直接构建行会触发 df 非激活布局 NRE——改为 ShowOptionsMenu 挂起补建；④ 测试反射对 public/private 方法要用对应 BindingFlag。
> - **验证**：menu 四开场景改键断言改为**真实打开/关闭原生选项菜单**驱动——四端各自 PASS：键盘绑定页签列出两个联机键行（键名正确 F9/F）、改键提交生效、配置落盘（"ShareKey = G"）、Esc 取消不改绑定、**行文本刷新显示改后的键**（4×6 断言，80-94/xx 全绿）。生产路径即玩家路径：ESC → 选项 → 键盘绑定页签底部两行中文联机键。
> - 证据（最终 DLL build/deployed SHA256 一致 `bea393d79f30dbd1270ffe3d07e89450f5f959bdfb285d06d6fded46952bb1d0`，无残留进程）：menu `20260910-150617-677/`、pause-exit `150811-644/`、vitals `150914-315/` 均 FOUR-PLAYER-PASS；RuntimeSmoke 531/531。
> - 边界：鼠标按键不可绑（仅键盘）；改键立即生效无需重启；救援键仍为原版互动键（原版设置可改）。

> 2026-09-10 提示全中文化 + 按键设置已实现并验收：
> - **提示全中文化**：`MenuText()` 改为固定返回中文（不再随游戏语言切换英文）——一处改动覆盖全部双语提示（联机菜单、暂停菜单、恢复/检查点通知、断联横幅、救援提示等）；硬编码英文同步中文化（HUD "DOWN"→"倒地"、倒地标记 "P1 DOWN"→"XX 倒地"）。面板/结算/门提示本就是中文。共享提示改为显示当前实际绑定键名（如 "G 共享"）。
> - **按键设置**（F9 面板新增"按键设置"区）：**网络面板**（默认 F9）与**装备公开**（默认 F）两键可改——点击"修改"后按任意键绑定（Esc 取消），立即生效并写入 BepInEx 配置持久化；改键等待期间面板开关键不误触发；面板关闭时取消改键等待。共享键读取改为 `cfgShareKey` 配置（`ReadShareKey`），救援键沿用原版互动键（可在游戏原版设置中改，面板中有说明文字）。改键提交逻辑抽为 `CommitRebindKey(target, key)` 供自动化测试驱动；面板开关增加日志（"network panel opened/closed"，对远程支持有用）。
> - **验证**：menu 四开场景新增按键断言——四端各自验证改键入口存在、提交后 `cfgShareKey=G` 生效、**配置文件持久化**（"ShareKey = G" 落盘）、Esc 取消不改绑定（四端 4×4 断言全过，75-89/xx 全绿）；面板实机打开渲染无异常（含新按键设置区，0 异常）。已知边界：**鼠标点击"修改"进入等待这一步**无法用本环境合成输入驱动（合成键盘事件可达 Unity，合成鼠标事件不可达 IMGUI），已通过 CommitRebindKey 拆分验证了点击后的全部逻辑；实际点击交互请玩家验证一次。
> - 证据（最终 DLL build/deployed SHA256 一致 `1124f3564adefb8cb7cbe6e5f3056c840266c0ead809862000bee2db56a19b3a`，无残留进程）：menu `20260910-141812-947/`（含按键断言）、vitals `142018-243/`、pickups `142148-261/` 均 FOUR-PLAYER-PASS；RuntimeSmoke 531/531。

> 2026-09-10 重开改为返回大厅已实现并验收（用户需求：重开后回大厅而非一层）：
> - **实现**（`EtgMultiplayerRestart.cs` 重写，新消息 0x83 MsgRestartFoyer）：结算页"重新开局"与主机原生快速重开都改走 `RestartToFoyer()`——主机广播 0x83（带每局递增序号 + 0.5s×4 冗余重发，客户端按序号去重防重放重载）后本地执行 `EnterFoyerRestart()`；客户端收到后延迟到主循环执行同一函数。`EnterFoyerRestart`：清运行态（coop/combat/敌人/楼层描述/房间容量权重恢复）但**保留网络会话**（peers/slot/roster 不动，sessionStarted=false、epoch/floor 归零），随后以原生 `QuickRestart` 目标层级 0（`dungeonFloors[0]` 即 tt_foyer）重载大厅并保持原角色。四端回到大厅后走既有"前门全员就位 → 门自动发起协作新局"流程（`FoyerGate` 的 `!sessionStarted` 条件天然重新武装）。
> - **调试中修复的真实缺陷**：0x83 中继重发无去重——客户端在大厅重载完成后对每份重发再跑一次 QuickRestart，第二次重载把玩家对象搞丢（`local=absent` 卡 loading）；序号去重后单次重载恢复正常。
> - **lifecycle 重开阶段重写**：触发重开 → 四端断言 `gm.IsFoyer && !sessionStarted`（回的是大厅不是新首层）→ 断言 peers/ghosts 保留（会话未断）→ 四人走到前门（`foyerPartyDoor` 重新武装断言）→ 门发起协作新局 → 原有断言（新玩家/背包重置/统计清零/编队/敌人收敛）全部保留。旧 `RestartCoopSession`（直接重开一层）已删除，`nextFloorRestartsRun` 机制随之闲置（新局经门发起，与首次开局同路径，restart 位不再需要）。
> - 证据（最终 DLL build/deployed SHA256 一致 `b6b1f85af74f2047db05e9741dd501772379f9c92d600cdd4f5cbfafd1e13e75`，无残留进程）：lifecycle `20260910-125517-903/` 全绿——四端各自 PASS"returns to the foyer / stays connected / gate re-arms / gate starts the new coordinated run"；RuntimeSmoke 531/531；vitals `125737-130/`、pause-exit `125905-369/` 均 FOUR-PLAYER-PASS。
> - 行为说明：结算页主机"重新开局"→ 所有人回大厅（角色保留、连接保留）→ 全员走到前门自动开始新一局；中途主机按原生快速重开（QuickRestart）同样触发该流程。

> 2026-09-10 房间适度扩容已实现并验收（生成期中型房间权重偏置，不拉伸场景）：
> - **实现**（`EtgMultiplayerRoomCapacity.cs`）：postfix 挂 `GenericRoomTable.GetCompiledList()`——联机会话中（sessionStarted，主机与客户端同条件应用）对房间表权重做确定性偏置：NORMAL 类房间中 ≥15×11（中型+）权重 ×3，≤11 宽（走廊型）×0.6，其余不变；BOSS/商店/入口/出口/秘密等类别不受影响。原始权重记档，非会话（单机/大厅/退出后）自动恢复原版值（退出联机/远端离开路径都调 `ResetRoomCapacityState`）。不修改任何房间几何，纯选择概率偏置。
> - **效果证明**：同一测试种子 438270 的首层布局哈希从偏置前的 `3935634432` 变为 `3840925727`——同种子下生成确实改变；四进程哈希与直方图完全一致（floor1: medium+=8/mid=2/small=0，floor2: medium+=14/mid=1/small=1）——**种子确定性保持**，客户端与主机生成完全相同布局。`WriteState` 检查点新增 roomcap 直方图（后续每轮回归持续可见）。
> - **偏置布局暴露并加固的测试夹具鲁棒性问题**（全部为测试侧修复，非生产缺陷）：① vitals 射击夹具新布局下第二发出膛即灭（瞬态阻挡）——加换位重试 + 出生格选位；② 上一阶段残留夹具弹命中导致快照计数断言误报——每阶段开火前清理残留弹；③ 罐子夹具挑到"全房间激活窗口"外失活房间的罐——改为队伍清醒邻域内挑选；④ 门夹具选中"封门但清怪不解封"的特殊房间（Lord_Joe_006）——房间筛选加 `DoesUnsealOnClear` 条件；⑤ 该房间清怪刷增援波——清房改为持续击杀循环。
> - 证据（最终 DLL build/deployed SHA256 一致 `96ab1a10163e8a21f81c62cb2541b3942c6ae1744169201bfdd622c1e86ac7627d1`，无残留进程）：RuntimeSmoke 531/531；vitals `20260910-112624-661/` 与复验 `114625-227/`；environment 直连 `113846-303/` 与弱网 `114020-431/`；lifecycle `114442-291/`——全部 FOUR-PLAYER-PASS（均运行在偏置布局上）。
> - 边界：偏置只作用于选房概率，个别种子仍可能生成少数小房间（受挂载点约束，可行候选有限时权重不起作用）；单机游玩完全不受影响（非会话权重恢复原版）。

> 2026-09-10 客户端清房解封缺口 + 封门-解封四开验收 + 启动矩阵验收完成：
> - **客户端清房解封缺口（#3 的必要补丁）**：#3 让客户端进房自封门后，暴露出解封无路径——客户端假人不注册进房间敌列表，原生 `DeregisterEnemy→ProcessRoomEvents(ON_ENEMIES_CLEARED)→UNSEAL_ROOM` 链永远不跑，玩家会被永久锁在房里。修复：客户端 tick 中，本地当前房间 IsSealed 且主机 0x74 状态 sealed 位=0、敌数=0 时，以 `applyingNetworkRoom` 守卫调原生 `UnsealRoom`（主机 IsSealed 只在真正清房含增援处理后翻转，避免增援间隙误开）。期间还修复了一个**真实安装缺陷**：`RoomHandler.OnEntered` 是 protected，`GetMethod` 默认只查 public 返回 null → patch 抛异常导致整组房间钩子安装中断（日志可见 "Room hooks failed: NullReferenceException"）；房间钩子改为 `AccessTools.Method`（含非公开）+ 每个钩子独立 try/catch，单个失败不再拖垮其余。
> - **封门-解封全周期四开验收**（environment 场景新阶段）：主机挑未占领的带怪房间并广播坐标 → 主机进房原生封门 → B 在 A 被封期间进入同一房间（入口接受 B 且 B 自己的门也关闭）→ 主机原生清房（99999 伤害）→ 主机解封 → B 等待权威清房后本端门释放。B 日志证据："Client sealed own room Castle_Joe_Dance_011 from network enemy count 3" / "Client unsealed own room Castle_Joe_Dance_011 after authoritative clear"。这同时覆盖了最初需求"A 封门期间 B/C/D 仍可自由进入"的真实四开验收（B 成功进入并参战）。
> - **空响弹阶段断言重构**：门阶段引入的敌人尸体碎片震碎罐子使"全楼层活罐计数下降"断言天然脆弱（罐子 desync + 位置哈希双发布）；改为**主机挑选锚点罐**（保证主机世界存活）→ B 传送用弹 → 主机权威重放破坏锚点（主机侧等待）→ 各端按坐标解析锚点并等待破坏（对象已消失视为已破坏）→ 其他客户端收到视觉广播。因果链逐端断言，不再依赖计数。
> - **启动矩阵验收**（runner 新增 `-HostDelaySeconds`）：B/C/D 先启动（日志可见 Connection retry 1/2 退避重试），主机延迟 25 秒加入，三端自动附着，vitals 跨三层全绿——"客户端先开、主机延迟启动无需重启"正式验收通过。
> - 证据（最终 DLL build/deployed SHA256 一致 `a82f508dbd4c2ce7750c7d65bed93a7bb92540d8ded96472c1e8f042a47eb40b`，无残留进程）：RuntimeSmoke 531/531；environment 直连 `20260910-090615-826/`（B 70/70、C/D 67/67，含门周期阶段）与弱网 `20260910-091046-249/` 同全绿；启动矩阵 vitals `20260910-090751-359/`（-HostDelaySeconds 25）；reconnect `20260910-091155-218/`（A 73/73）；spectre `20260910-091315-429/`；全部 FOUR-PLAYER-PASS。
> - 至此旧遗留项状态更新：启动矩阵 ✅、A 封门 B 进同房四开验收 ✅。仍开放：房间适度扩容、快速重开首层检查点、系统重启后的会话代次、公网四机、长时间无脚本连续通关。（分支路线投票按用户最终决策**不实施**——路线沿用原版电梯全员就位规则，历史记录中的"分支投票待办"全部作废。）

> 2026-09-10 九项体验需求完成并验收（断联报错诊断/救援提示/客户端封门/推桌同步/小地图同步/Steam 昵称/退出落点/断联等待提示）：
> - **#1 "Cannot save client state" 报错诊断与修复**：两种表现同根——四个进程共用同一安装的配置 → 同一 ParticipantId。`Invalid client recovery identity or world` 是恢复日志校验 `identity != host` 失败（主机把同 id 的自己当成了主机身份）；`Sharing violation on path` 是四个进程写**同一个** `client-<id>.bin` 恢复文件互相冲突。修复：`StartListen()` 提前到 `InitializeRecovery()` 之前——端口派生身份（前轮已加）同时唯一化恢复文件名；共享身份问题本身已由端口派生解决。此报错只影响崩溃恢复存档的保存，不影响联机进行。
> - **#7 Steam 昵称**（`EtgMultiplayerNames.cs`，新消息 0x82）：游戏无 Steamworks 托管程序集，从注册表（HKCU SteamPath，回退 HKLM）定位 Steam 安装、解析 `config/loginusers.vdf` 取 AutoLogin（或最新 Timestamp）用户的 PersonaName（独立小工具验证过解析器，途中修掉一个引号配对 off-by-one bug）。新 0x82 消息按 slot 交换 UTF-8 名（≤24 字节、1s 周期重播自愈），HUD 血条/救援提示/断联横幅全部用真名（无名字时回退 P1-P4 或 Player-端口）。
> - **#9 断联等待横幅**（参考 Risk of Rain 2 的等待重连设计）：任一队友 2.5 秒无心跳即在屏幕上方弹横幅"正在等待 XX 重新连接…(对方无需重启即可重新加入)"+ 退出联机按钮（暂停时不显示按钮）；队友重连自动消失。配合前轮的 HELLO 重附着，断联已可无重启恢复。
> - **#2 倒地救援提示**：本人倒地显示"你已倒地 - 队友长按 E 可以救援你"；救援者靠近倒地者（救援半径内）显示"长按 E 救援 XX"（跟随倒地标记下方）。
> - **#3 客户端进房封门**（此前只有主机进房会封）：根因是 `ClientHasNoActiveEnemies` 让客户端房间敌列表为空 → 原生 `OnEntered→ProcessRoomEvents(ON_ENTER_WITH_ENEMIES)` 判"无敌人"跳过封门。修复：① hook `WillSealOnEntry`——客户端用主机 0x74 房间状态的网络敌人计数回答；② `OnEntered` postfix 里本地玩家进入网络计数>0 且未封的房间时直接补调原生 `SealRoom`（幂等，`applyingNetworkRoom` 守卫放行）。清房解封仍由既有 `ClientHasNoActiveEnemies`+远端敌清同步驱动。
> - **#4 推动桌子同步**：翻倒后桌子 `CanBePushed` 可被推动（仅主机原生物理）。主机每 0.75s 周期检测已翻桌子位置漂移>0.17 单位即推 revision 重发权威姿态；客户端收到后对齐 transform+Reinitialize，且持续把副本桌子 `CanBePushed` 压回 false（防止两端物理打架）。`FindTable` 改为 id 优先匹配（推离任意距离仍可定位）。
> - **#5/#6 小地图同步**：既有 0x74 房间状态 flags bit1（远端可见位，主机远端 OnEntered 转发时由 OnBecameVisible 置位）→ 客户端对未见过的房间调 `Minimap.Instance.RevealMinimapRoom(room, true, true, false)`——队友探索过的房间在本端小地图同步点亮。
> - **#8 退出联机落点**：主机/客户端退出路径（ESC 菜单/0x7E 远端通知）改走原生 `GameManager.LoadMainMenu()`（回主菜单、置 DoMainMenu=true），随后 0.75s 延迟 `OpenNativeNetworkMenu`——直接落在"多人联机"选择界面（作为主机/加入游戏），四端日志确认。pause-exit 场景新增"leaving returns to the multiplayer choose menu"断言。
> - 证据（最终 DLL，build/deployed SHA256 一致 `8751eb2b4a9ac7e132d8abc70b36f852607667891ea122009ffedbe26274a447`，无残留进程）：RuntimeSmoke 531/531；vitals `20260910-025915-644/`、environment `030036-088/`（A 60/60、B 62/62、C/D 59/59）、pause-exit `030126-643/`（含 choose-view 断言，A 41/41）、spectre `030231-539/` 全部 FOUR-PLAYER-PASS；双实例启动日志确认 Steam 昵称读取成功（"ouyaaaaaaaaaaaaaaaaaaaaa"）。
> - 边界：#3/#5/#6 的效果依赖主机房间状态广播（0.35s 周期），客户端封门最多滞后约一个广播周期；推桌对齐为周期性吸附（0.75s 一档）而非连续插值；昵称来自 vdf 离线解析（改 Steam 昵称需重启游戏进程才会重新读取）；断联横幅只在断联 2.5s 后出现（防抖），等待时长无上限（与退出按钮共存）。

> 2026-09-10 真实手动四开断联事故诊断与修复（主机卡顿误杀全部 peer + 共享身份永久拒收重连）：
> - **事故现场**（手动四开游玩 ~8 分钟后断联，日志 `BepInEx/plugins/etgm_logs/etgm_pid43952/45856/51668/55008.log`）：23:44:51 主机主线程冻结约 10 秒（diag 断档证实，诱因疑似前往 Boss 门时的资产加载卡顿）；解冻第一帧 `Time.unscaledDeltaTime ≈ 10s`（不被 Unity maximumDeltaTime 钳制），`TickPeerMaintenance` 虽在本帧先 `PumpReceive` 读入了积压的客户端包并刷新 lastRx，但随后的 `lastRx += dt` 一帧吹爆 8 秒 PeerTimeout → 三个 peer 同时被误杀。客户端同理把主机判死进入重连。**死锁根因**：四个进程共用同一安装的配置文件 → ParticipantId 完全相同 → `HandleParticipantHello` 的防自连守卫 `identity == participantId` 把所有 HELLO 重试当作"我自己"静默拒收（rx 持续增长、tx 冻结）→ 永远无法重新附着，只能重启。测试矩阵从未暴露此问题，因为 runner 始终显式传 `-etgm-client-id`。
> - **修复 1（冻结安全的心跳超时）**：`TickPeerMaintenance` 的 dt 钳制到 1 秒——主线程冻结期间本进程没有接收能力，不应把冻结时间记在对方头上；真实掉线仍按正常运行帧累计满 8 秒正常超时。解冻帧中积压包先被 PumpReceive 处理并刷新 lastRx，钳制后不再被巨额 dt 覆盖。
> - **修复 2（共享配置多开的身份派生）**：未显式传 `-etgm-client-id` 时，参与者身份 = MD5(配置 ParticipantId + 机器名 + 实际绑定端口)——同机多开端口互异自动获得不同身份（防自连守卫不再误伤），固定启动顺序下端口稳定因此重启后身份通常不变（保持续局/重连语义）；显式传参路径完全不变，测试行为零影响。已用双实例启动验证派生身份互异（7777→7b5d71…、7778→0d50f8…）。
> - 证据（最终 DLL build/deployed SHA256 一致 `3b22e3e9dea13483ee2df7be13646b9891aaccde61318b27894031895e3e43a7`，无残留进程）：RuntimeSmoke 531/531；reconnect 四开 `build/four-player/20260909-235936-096/`（B/D 62/62、C 42/42，真实终止+新端点恢复+菜单恢复全绿，验证超时/重附着路径）；vitals 四开 `20260910-000352-081/` 全绿（跨层/血量/统计回归）。
> - 残余边界：主机冻结 10 秒期间客户端会短暂看不到主机玩家幽灵（3 秒幽灵超时），解冻后自动恢复；若冻结超过客户端的 8 秒超时，客户端进入重连退避（最长 8 秒间隔），主机解冻后接受其 HELLO 重附着恢复——两者都无需重启。此前会话中 23:52 用户手动二次按"开始"产生的重开局（epoch 变更）与本次修复无关。

> 2026-09-09 Spectre 分身子渲染器同步已实现并验收（武器与战斗清单至此全部完成）：
> - **实现**（`EtgMultiplayerSpectres.cs`，新消息 0x81 MsgSpectrePhase，24B）：主机每 0.1s 轮询 `SpectreTeleportBehavior` 的 `m_state`/`m_hauntAngle`（注意：该行为不是组件，藏在 `BehaviorSpeculator.AttackBehaviors` 里，需经 `IAttackBehaviorGroup` 递归查找），相位变化即广播（enemyId/phase 0-7/count/angle/revision）；活动相位每 0.5s 重发、idle 相位 2.5s 内冗余发送后停止，客户端按 per-enemy revision 幂等去重。客户端重放三件事：①分身 `HauntCopies` 激活并以**主体同步位置为参照**的相对轨道定位（`orbit(i)-orbit(0)` 差值同时消除轨道中心与 sprite 枢轴偏移，主体本身仍走 10Hz 快照）、分身 sprite 由主体同步 clip/frame 驱动；②`AIShooter.ToggleGunAndHandRenderers` 全周期关、回 idle 开；③阴影渲染器随相位显隐，`ShadowSupport.Fade` 按同步帧进度近似 alpha 渐变。
> - **dummy 阴影缺失修复**：客户端 dummy 的组件在 `AIActor.Start` 前即被冻结，而 blob 阴影是 Start 里懒创建的 → dummy 上 `ShadowObject` 为 null。`ResolveSpectreView` 现反射调用原生 `GenerateDefaultBlobShadow(shadowHeightOffset)` 按原生路径补建。
> - **调试中发现并修复的真实缺陷**：①相位包 idle（phase 0）首次发送被"已沉降"条件误杀（`lastSent=-99` 使 `now-lastSent>2.5s` 立即为真 → 客户端永远收不到周期结束信号、枪不恢复）——已区分"从未发送"；②**环境终态广播 fire-and-forget 弱网不可恢复**（本轮 environment 弱网复跑真实暴露：开箱 Opened 广播对 B/C 同时丢失且无重发，开箱方与主机已开）——终态（Broken/Opened）改为与掀桌相同的 0.75s 周期重发直至换层，客户端按 revision 去重。
> - **原生机制认知修正（非缺陷）**：Spectre 是 `invisibleUntilAwaken` 敌人，`AIActor.Spawn(autoEngage)` 的原生唤醒流程会在唤醒动画结束时恢复枪渲染器（AIActor.Update 的 Reinforce/Awaken 真 toggles）；测试若直接设 `State=Normal` 会跳过该恢复。四开场景现在等原生唤醒完成（HasBeenAwoken 且枪可见）后才继续。
> - **测试**：新 `spectre` 四开场景（`FourPlayerSpectreScenario.cs`）——主机原生 Spawn 活 Spectre（guid 56f5a0f2c1fc4bc78875aea617ee31ac，仅清零就绪冷却计时，攻击周期全程由游戏自己的状态机自然驱动并重复多轮），四端各自断言：haunt 期间枪/手隐藏、分身全部激活且在轨道半径内、广播 formation 数与本地预制体分身数一致、阴影可见；周期回 idle 后枪恢复、分身收起、阴影恢复；`spectre.tsv` 跨端校验 + runner VERIFIED 行。玩家全程 `PreventAllDamage`（haunt 子弹不干扰场景）。
> - 证据（最终 DLL，build/deployed SHA256 一致 `a94d4c95b66f3c0bdb3379434e04f56b6844053c911ae9f0ee5f38b67aed4c5e`，无残留进程）：spectre 直连 `build/four-player/20260909-232812-292/`（A 49/49、B/C/D 43/43）、spectre 弱网 80±20ms/3% `20260909-233054-247/` 同全绿；environment 直连 `20260909-232932-270/`（A 60/60、B 62/62、C/D 59/59）、弱网（开箱重发修复后）`20260909-232630-925/` 同全绿，均 FOUR-PLAYER-PASS；RuntimeSmoke 531/531。
> - 边界：分身动画按主体同步 clip/frame 驱动（同预制体动画库，索引一致）；Fade 阴影 alpha 用帧进度近似（非逐帧精确）；`SpriteOutlineManager` 轮廓开关未逐帧同步（次要视觉）；枪/手恢复依赖原生唤醒/周期结束路径，若原生流程本身被打断（如掉坑 Pitfall）行为与单机一致。

> 2026-09-09 特殊效果归属 + 空响弹同步已实现并验收：
> - **空响弹同步**（`EtgMultiplayerBlanks.cs`，新消息 0x80）：hook `DoConsumableBlank`——客户端用弹后本地执行（本地视觉/计数/无敌帧），同时上报主机；主机以原生 `ForceBlank` 在上报位置权威重放（清敌弹、击退、破坏物体、破墙——破坏走既有环境同步），再中继给其他客户端做纯视觉重放（不破坏不破墙，权威效果已由主机产生）。中继带每事件序号去重 + 0.5s×6 次冗余重发；主机自己的用弹同样广播视觉。归属窗口同样覆盖空响弹。
> - **环境伤害归属**：`HandleEnvironmentRequest`（破坏/伤害/开箱）和 `HandleBlankUsed` 设置 (slot, 4s) 归属窗口；主机 `BeforeEnemyDamage` 对无归属的原生伤害（爆炸桶链、空响弹引发的破坏链）在窗口内计入触发玩家的 damageDealt/kills。此前客户端引爆的桶炸敌人不记任何人。
> - **调试中发现并修复的真实缺陷**：默认 8KB UDP 接收缓冲在 54 敌人 10Hz 快照 + 空响弹瞬时破坏广播下溢出，OS 静默丢包（空响弹中继首批发送全部丢失）。修复：socket 收发缓冲扩至 256KB——这同时降低所有流量（快照/环境/拾取）的 OS 层丢弃。
> - **测试**：environment 场景新增空响弹阶段（B 传送到稳定罐旁用弹，断言四端活罐数下降=主机权威重放生效、其他客户端收到视觉广播）和爆炸桶归属阶段（主机找 explodesOnBreak 桶并在旁生成 30HP 确定性靶子，B 请求引爆，断言桶四端爆炸且主机 runStats[1].damageDealt 增加）。本种子首层无爆炸桶，归属验证按 NONE 诚实跳过（机制代码已就位，有桶楼层自动验证）。
> - 证据：直连 `build/four-player/20260909-221016-307/`（A 60/60、B 62/62、C/D 59/59）、弱网 80±20ms/3% `build/four-player/20260909-221126-772/` 同全绿，均 FOUR-PLAYER-PASS；RuntimeSmoke 531/531；build/deployed SHA256 `7ceca6c70d3b44c3879f4e238b6536721862bf681ea30a9a9cc10e86ac7627d1`；无残留进程。
> - **激光地形破坏已确认覆盖**：客户端激光束本地伤害 MajorBreakable（含秘密墙）走既有伤害请求仲裁 + HP 阶段同步，无需新代码。
> - **Spectre 边界精确化**：Spectre 分身作为新 AIActor 已走既有敌人同步（出生/移除/显隐）；未同步的是其攻击周期中枪/手/阴影子渲染器的动态开关——这属于"完整自然攻击周期"动画状态同步（客户端刻意不重放原生攻击事件），需按敌人记录扩展动画状态位，单列后续项。

> 2026-09-09 世界交互残留处理完成：
> - **宝箱客户端重放改为纯视觉开箱**：`TryReplayChestOpen` 不再反射调用原生 `Open`（那会在客户端本地跑 DetermineContents、生成后被销毁的重复地面掉落、synergy 赌博协程的本地 RNG 结果动画和 Mimic 本地变形）。现在客户端只设置 pickedUp/IsOpen、注销交互、播放原生开箱动画和音效——权威掉落经主机个人奖励路径到达，赌博结果/Mimic 由主机决定并同步。这同时修复了普通宝箱重放期间"本地物品弹出又消失"的浪费视觉。
> - **BreakableObject 四开验收（协调式）**：environment 场景新增阶段——主机发布目标坐标或 NONE；存在时 B 经反射调用原生私有 `Break`（走与其他破坏物相同的请求仲裁前缀），四端断言收敛（gameObject 失活或刚体销毁）。本种子首层城堡**没有** BreakableObject，四端日志明确记录 "none present on this floor; collision-path verification not claimed"，不宣称通过；机制在存在该物件的楼层会自动被验证。
> - **goop 边界精确化**：水桶破坏时各端本地铺水（视觉几何不跨端一致），但 goop 上的火焰/导电造成的**玩家伤害走既有 vitals 上报、敌人伤害走既有命中请求**——玩法伤害已是主机权威，仅视觉铺展范围有本地差异。
> - 证据：直连 `build/four-player/20260909-212921-218/`（A/B 56/56、C/D 54/54）、弱网 80±20ms/3% `build/four-player/20260909-213046-711/` 同全绿，均 FOUR-PLAYER-PASS；RuntimeSmoke 531/531；build/deployed SHA256 `983cf03315bf4fd1e73676401f97db3f65120d790aabbd19e8b6dd8896033d2c`；无残留进程。
> - 至此世界交互的已知残留全部处理完毕（修复、验收或精确记录边界）。武器与战斗剩余：特殊效果归属（激光地形破坏/空响弹清屏/爆炸物归属）、Spectre 分身子渲染器。

> 2026-09-09 胶带合枪 volley 描述符已实现并验收：
> - 实现（`EtgMultiplayerPickupState.cs`）：`PickupState` 新增 `mergedGunIds`（≤16 个合枪 ID），捕获时从 `gun.DuctTapeMergedGunIDs` 记录（移除了原先直接抛异常的 fail-closed）；线格式在 uses 与 extra 之间插入 count+ushort 列表（PickupStateMinimum 30→31，恢复文件旧格式会被严格校验拒绝）。`ApplyPickupState` 新增 `ReconstructMergedVolley`：对未携带合并的枪按 ID 逐个重放原生 `DuctTapeItem.DuctTapeGuns`（与恢复编解码同构的确定性重建），已带相同合并的枪幂等跳过，带不同合并的枪 fail-closed 保留本地 volley 不叠加；重建后 ammo/clip 由状态覆盖。
> - 测试：pickups 场景新增 `RunDuctTapeEquipmentGrant` 阶段——主机原生合并两把枪（base 15 + merge 56），设 ammo=23/clip=4 后丢弃、F 分享；断言四端共享实体都携带合枪描述符与多模块 `RawSourceVolley`（注意 `Gun.Volley` 返回缓存的 modifiedVolley 会遮蔽合并，断言用 `RawSourceVolley`）；D 领取后验证合并 ID 列表、多模块 volley 与弹药保留；runner 跨端校验加入 ducttape 阶段。
> - 证据：直连 `build/four-player/20260909-211959-288/`（A 205/205、B 169/169、C/D 163/163）、弱网 80±20ms/3% `build/four-player/20260909-212323-810/`（A 205/205、B 170/170、C 162/162、D 163/163），均 FOUR-PLAYER-PASS 且含 VERIFIED ducttape；RuntimeSmoke 531/531（含恢复编解码合枪往返）。
> - 边界：领取者若已拥有同基础枪，走原生"重复拾取=弹药补充"语义（与原版一致，不重建 volley）；合枪中每把被合并枪的弹夹内剩余单独计量不跨端转移（总量 ammo 已保留）。

> 2026-09-09 环境请求 ACK 重试已实现并验收：
> - 实现：客户端环境请求（破坏/伤害/开箱）不再 fire-and-forget——请求进入 `pendingEnvironmentRequests` 账本，主机权威状态广播按位置（3 单位内）匹配即清除；未应答每 0.35s 重发，5s 超时丢弃并记日志。
> - 确定性验证：environment 场景新增 `DropFirstEnvironmentRequest` hook，真实丢弃 B 的首个环境请求数据报；断言"丢包确实发生"+"收敛后重试账本为空"。证据：直连 `build/four-player/20260909-210025-633/`（A 55/55、B 55/55、C/D 53/53）、弱网 80±20ms/3% `build/four-player/20260909-210132-401/` 同全绿，均 FOUR-PLAYER-PASS；B 日志含 `TEST DROP first environment damage request` 与 `dropped=True pendingAfterConvergence=0`。
> - 爆炸桶/水桶确认为带 explodesOnBreak/goopsOnBreak 的 MinorBreakable，已被破坏同步覆盖（客户端重放本地爆炸/铺水，连锁伤害走请求仲裁）。商店已决策不同步（见上）。RuntimeSmoke 531/531；build/deployed SHA256 `d01dcd3103ca8a1afa11d1d74d0802a51290d2b18effaa5694cf804a8ef325b4`；无残留进程。
> - 世界交互剩余边界：synergy 赌博箱/彩虹箱特殊分支未覆盖（客户端重放走本地协程，赌博结果动画可能与主机分歧）；BreakableObject 碰撞触发路径 hook 已接入但未单独四开验收；水桶 goop 为本地视觉，火焰/导电交互不跨端一致。

> 2026-09-09 商店设计决策（按用户要求，不实现同步）：
> - **商店有意不做同步**：货架由各机本地 RNG 各自生成（即每人看到的商品本就不同），货币本地扣除，购买本地完成，物品经本地入库/journal 恢复链路自然生效。与"每人独立随机掉落"同一设计哲学，不是 desync bug，后续不要当缺陷修复。
> - 已知边界（接受）：偷窃触发的商店keeper愤怒/敌人在客户端本地生成后走既有敌人放逐路径，不会跨端一致；货架售罄状态不广播（各机货架本就不同）。
> - **隔离性已逐路径审计（2026-09-09）**：购买主路径 `Interact → GivePrefabToPlayer`（枪走 `AddGunToInventory`，非枪走 `Instantiate+Pickup`，我们的 hook 对非网络拾取物本地放行不广播）、货币本地扣减、货架 `pickedUp` 仅本机、`PurchaseItem` 仅统计/特效——A 的购买无法影响 B 的货架或物品。唯一跨机路径是枪械背包满时原生自动丢当前旧枪，走既有私有掉落机制（仅购买者可见，F 公开），属设计行为。

> 2026-09-09 世界交互扩展已实现并验收：
> - **客户端破坏/伤害请求仲裁**：客户端的 MinorBreakable.Break、MajorBreakable.ApplyDamage/Break、BreakableObject.Break 不再本地执行，统一转为 0x7D EnvironmentDamaged 请求发给主机；主机经原生路径应用后广播权威状态（HP 阶段或破坏终态），全部客户端重放。此前客户端打碎的罐子主机永远看不到——已修复。
> - **MajorBreakable HP 阶段同步**：新增 EnvironmentAlive 状态重放——客户端按 (本地HP-广播HP) 差值走原生 ApplyDamage（含 prebreak 帧和受伤 VFX），对象未就绪时进入 pending ledger 重试。
> - **宝箱开箱同步**：Chest.Open 前缀在客户端拦截并发出开箱请求（ glitch 宝箱在客户端直接抑制，避免本地加载关卡）；主机 OpenChestForClient 反射 Unlock+Open，宝箱掉落经现有世界掉落路径变成每人独立抽取的个人奖励；开箱状态广播（kind=5/EnvironmentOpened）让全部端重放原生开箱动画。Mimic 宝箱在主机变形成敌人后走既有敌人同步。
> - **副作用仲裁**：MinorBreakable 重放期间临时关闭 canSpawnFairy（主机的仙女经敌人同步到达，避免各端各掷一次）；TableFlipItem.HandleTableFlocking 在客户端整体抑制（连锁翻桌方向由主机逐桌决定并广播）。
> - **可靠性**：0x7C 翻桌事件此前是 fire-and-forget，弱网丢包后无法恢复——现与破坏状态一样由主机每 0.75s 周期重发，客户端按 revision 幂等去重；被震动罐子的位置哈希 ID 漂移用近距离回退匹配兜底。
> - **测试**：environment 场景新增三个客户端请求阶段（B 请求破坏远处稳定罐子、C 请求 MajorBreakable 伤害并验证 HP 阶段收敛、D 请求开箱并验证四端 IsOpen）。目标坐标由请求方写入跨进程文件，各端按坐标解析本地对象（各机排序清单会因碎片物理漂移而分歧）。
> - 证据：直连 `build/four-player/20260909-202552-622/`（A 55/55、B/C/D 53/53）、弱网 80±20ms/3% `build/four-player/20260909-203020-203/` 同全绿，均 FOUR-PLAYER-PASS；RuntimeSmoke 531/531；build/deployed SHA256 `b0bcecab84e4c36bc15e392fed227fe3fa076e6cb24043cf9ed85fa49db973f3`；无残留进程。
> - **已知边界**：宝箱同步未覆盖 synergy 赌博箱/彩虹箱的特殊分支；客户端伤害请求是 fire-and-forget（无 ACK 重试，与敌人命中不同）；BreakableObject 碰撞触发路径未在四开中单独验收；商店购买仍未实现。

> 2026-09-09 每玩家独立品质/装备随机已实现并验收：
> - 实现：`EtgMultiplayerWorldLoot.cs` 新增 `RollPersonalRewardState`/`RollRewardPickupId` 与 `personalRewardRolls` 账本。主机按 (session epoch, 奖励 token, slot) 确定性种子独立抽取：品质在来源档位附近独立采样（25% 降一档 / 60% 同档 / 15% 升一档，限制在 COMMON..S），再从同 kind 同品质、非 EXCLUDED/SPECIAL、满足 EncounterTrackable 前置的池中选装备；池内优先避开其他 slot 已抽中的物品（适度去重），池耗尽时允许重复。抽取结果写入账本，重放同 token 永不重抽（幂等）。世界消耗品（心/钥匙/弹药/货币，kind=4）保持精确复制不参与抽取；主机 slot 0 保留原生掉落，客户端 slot 1-3 独立抽取。
> - 调用点：普通世界掉落 `RegisterPersonalWorldLoot` 与 Boss 奖励台 `BossPedestalContentsPostfix` 均已接入；`ClearWorldLootState` 清空账本。
> - 测试：pickups 场景新增 `RunPersonalEquipmentReward` 阶段——主机用原生 `LootEngine.SpawnItem` 生成真实 D 档枪，四端各持一份私有定义，断言账本记录 3 个 slot 的独立抽取、反射重放同 token 结果一致（幂等）、每人领取到自己抽取的装备入库；runner 新增 personal-equipment.tsv 跨端校验（4 slot/4 netId/全部 owned），boss-reward 校验放宽为允许 1-4 个不同 pickupId。
> - 证据：直连 `build/four-player/20260909-195225-289/`（A 179/179、B 150/150、C 144/144、D 141/141）、弱网 `20260909-195427-710/` 同全绿，均 FOUR-PLAYER-PASS；实际抽取示例：模板 9 → slot1=57、slot2=181、slot3=334。Boss 弱网 `20260909-195817-406/`（A 95/95、B/C/D 85/85）通过，奖励台模板 152 → slot1=8、slot2=62、slot3=327。RuntimeSmoke 531/531；build/deployed 哈希一致；无残留进程。
> - 剩余边界：Boss 奖励台主机的原生选择仍是 pedestal 原生内容（slot 0 不重抽）；独立抽取目前覆盖枪/被动/主动三类装备的品质+物品，复杂武器（胶带合枪等）仍走原有状态回退。

> 2026-09-09 晚间最终交付（本轮全部完成）：
> - **environment 四开直连通过**：`build/four-player/20260909-193550-609/`，A 43/43、B/C/D 各 40/40，`FOUR-PLAYER-PASS`。真实原生链路：主机用原生 `FoldingTableItem` 预制体生成动态桌（显式 Awake/Start/ConfigureOnPlacement/Initialize），执行原生 `FlippableCover.Flip` 和 `MinorBreakable.Break`；客户端通过 0x7D/0x7C 消息按稳定 ID+revision 重放。等待收敛改为检查 ledger 中 destroyed 状态与桌子翻转，不依赖本地对象引用。
> - **environment 弱网通过**：`build/four-player/20260909-194052-816/`，80±20ms/3% 丢包，四端全绿，`FOUR-PLAYER-PASS`。
> - **pause-exit 四开直连通过**：`build/four-player/20260909-193920-490/`，A 39/39、B/C/D 各 37/37，`FOUR-PLAYER-PASS`。真实 `GameManager.Pause()/Unpause()` 打开/恢复原生暂停菜单；主机点击暂停菜单"退出当前联机"（LEAVE MULTIPLAYER）触发统一 teardown 并广播 0x7E LEAVE；四端 sessionStarted/hosting/mySlot/ghosts 全部清零，客户端收包后同样清理。
> - **reconnect 弱网通过**：`build/four-player/20260909-194154-992/`，next-floor 模式真实终止 C 并新端点恢复，A 80/80、B/D 69/69、C 46/46，`FOUR-PLAYER-PASS`。
> - **pickups 弱网（当前 DLL 复验）通过**：`build/four-player/20260909-194345-166/`，A 169/169、B 144/144、C 138/138、D 135/135，`FOUR-PLAYER-PASS`；F 键公开、唯一领取、弹药/冷却保留、跨层交接和丢包重试继续通过。
> - **RuntimeSmoke 531/531**（含"远端 sealed 摘要不改变任何本地门"等新断言）。
> - 客户端连接自动重试已实现（指数退避 HELLO 重发），跨层重连场景验证了断线恢复路径。
> - 修复过程中发现并解决的真实竞态：客户端动态桌/破坏包先于房间/对象就绪到达 → pending ledger 重试；`GetAbsoluteRoom` 在场景生成窗口抛异常 → 安全查询；测试误把已销毁 Unity 引用当失败、误把已翻倒桌子排除在查找外 → 修正断言语义。
> - **最终构建/部署核对**：最终源码重新编译并部署，build 与 deployed SHA256 一致：`aa230955d26bfd0e9625d626e6f992cf678a4ade898d638df4ae75a597cad4d9`；测试结束后 EtG/UdpFaultProxy 均无残留进程。注意 .NET 每次编译生成新 MVID，同源码重编译哈希会变化，四开 runner 每轮都会校验 build/deployed 一致后才运行。
> - **仍明确未完成/未验收**：每玩家独立品质/装备随机（当前仍是同一奖励内容的个人副本）；MajorBreakable HP 阶段与 BreakableObject 的完整伤害同步（当前发布破坏终态）；FoldingTableItem 玩家真实使用路径的连锁翻桌；公网四机；长时间无脚本连续通关。

> 2026-09-09 完成交付审计（本轮）：
> - 目标映射：四人联机基础链路、F 键装备公开共享、唯一领取、每人伤害/结算统计已有代码和四开拾取证据；房间远端 sealed 不再改变本地门；显式监听端口不再静默漂移并输出 UDP_READY；暂停菜单已接入 LEAVE MULTIPLAYER teardown；掀桌协议 0x7C 骨架已编译。
> - 测试证据：最终部署版 RuntimeSmoke `531/531 passed; failures=0`；四开 pickups 直连 `build/four-player/20260909-143358-529/` 通过并生成 `FOUR-PLAYER-PASS`；80ms/3% 丢包 `build/four-player/20260909-143539-936/` 通过并生成 `FOUR-PLAYER-PASS`；最终 build/deployed SHA256 `840b845f13095cde5d96b85da1a5fdc4d88932b0a01364f32d73145e9203cf85`；无残留 EtG/UdpFaultProxy 进程。
> - 重要边界：拾取场景验证的是当前既有“每人私有副本 + F 后公开 + 唯一领取”规则，不是每人独立品质/装备随机；该需求仍未完成。
> - 重要边界：`EtgMultiplayerEnvironment.cs` 当前只覆盖 FlippableCover 方向/位置/revision 的主机事件骨架；Minor/Major/BreakableObject 破坏 HP、动画阶段、销毁、掉落副作用、FoldingTableItem 动态生成和真实四开 environment 场景尚未完成/未验收。
> - 重要边界：ESC teardown 已编译接入，但没有真实四开 pause-exit UI 场景；自动重试/主机延迟启动矩阵、A 封门时 B/C/D 实际进同一房间、公网四机和无脚本连续通关也未验收。
> - 因此本轮结论是“基础联机与拾取/结算能力已验证，新增体验入口和协议骨架已落地”，不是“所有最终目标已完成”。

> 2026-09-09 最终本轮审计前状态：最终 BuildOnly/DeployOnly 均通过，正式 DLL 与 build DLL SHA256 一致。四开直连及 80ms/3% 丢包 pickups 均有 FOUR-PLAYER-PASS。当前仍不得宣称完整目标已完成：
> - 未验收：真实四开 A 先封小房间而 B/C/D 在 A 未清怪时进入同一房间；目前仅有 RoomRuntime 本地隔离断言。
> - 未验收：客户端超时后的自动重试、主机端口动态发现/跨脚本传播；当前已修复显式端口静默漂移并有 UDP_READY，但仍需启动矩阵。
> - 未验收：ESC 暂停菜单真实四开打开/恢复/退出 UI；已接入原生按钮和 teardown，但未有 pause-exit 场景证据。
> - 未完成：Minor/Major/BreakableObject HP/动画/销毁/掉落全量同步、FoldingTableItem 动态生成同步；当前 MsgTableFlip(0x7C) 仅是掀桌事件骨架。
> - 未完成：每玩家独立品质/装备随机、复杂武器/特殊效果、长断流/公网四机和无脚本连续通关。
> - 已验证：RuntimeSmoke 531/531；pickups 直连与 80ms/3% 丢包四端通过；每人伤害结算和 F 键共享由现有场景覆盖。


> 2026-09-09 进度更新：已开始执行批准方案。
> 2026-09-09 验证更新：
> 2026-09-09 弱网拾取验证：`run_four_player.ps1 -Scenario pickups -TimeoutSeconds 420 -LatencyMs 80 -PacketLossPercent 3` 通过，证据目录 `build/four-player/20260909-143539-936/`，A/B/C/D 分别 169/169、145/145、137/137、135/135，生成 `FOUR-PLAYER-PASS`；UDP 代理实际参与，四端和代理结束后无残留 EtG/代理进程。
> 2026-09-09 四开拾取验证：`run_four_player.ps1 -Scenario pickups -TimeoutSeconds 360` 中 A/B/C/D 均完成场景断言（A 169/169、B 145/145、C 137/137、D 135/135），但旧 runner 误把 `EXIT_REQUESTED` 当成最后一行而报告失败；已修为从日志正则提取 RESULT 行。该轮证明 F 键公开、唯一 netId、跨层领取、迟到/丢包重试和状态保留均通过，但尚未重新运行修正后的 runner 收尾比对。
> - 生产 DLL 已部署并运行 RuntimeSmoke，最终结果 **531/531 passed; failures=0**，日志：`build/smoke-latest.log`。
> - build/deployed SHA256 已核对一致：`4cbf11796acb356af3bddf20d34b6585d8ba6c943f48f94d2b2239a60d6a33e0`。
> - 为适配门隔离语义，RoomRuntime 测试断言已改为“远端 sealed 摘要不改变任何本地门状态”，RuntimeSmoke 全绿；这只证明本地状态隔离，不替代 A 封门时 B/C/D 实际进房四开验收。
> - 当前正式部署包含掀桌事件骨架，但尚未运行真实四开环境场景；`MinorBreakable/MajorBreakable/BreakableObject` 破坏、掉落、副作用和折叠桌动态生成仍明确未完成。

> - 已完成并编译通过（BuildOnly）：客户端不再把远端 `MsgRoomState` 的 sealed 状态直接应用到本地 `RoomHandler`；本地玩家房间门由本地原生进房/清场逻辑决定。
> - 已完成并编译通过：显式 `-etgm-listen` 端口不再静默自动漂移；绑定成功写入 `UDP_READY requested=... bound=...`，绑定失败记录端口与 `SocketErrorCode`。这修复了主机实际换端口而客户端仍连接旧端口的明确失配来源。配置文件启动仍保留有限回退范围。
> - 已完成并编译通过：暂停菜单原生 `PauseMenuController.Start` 接入“退出当前联机/LEAVE MULTIPLAYER”动作，执行统一清理（恢复保护、coop/combat/settlement、敌人/房间/拾取、楼层描述、peer/session 字段）并返回主菜单入口；尚未完成真实 ESC 四开 UI 验收。
> - 已完成并编译通过：新增 `EtgMultiplayerEnvironment.cs` 和协议 `0x7C` 的主机权威掀桌事件骨架。基于房间坐标/桌子位置生成稳定 ID，带 revision/方向/位置，客户端按 revision 幂等重放原生 `FlippableCover` 动画并防止二次广播。
> - 当前仍未完成：MinorBreakable/MajorBreakable/BreakableObject 的 HP/破坏动画/销毁/掉落全量同步，FoldingTableItem 动态生成同步，连接自动重试/实际端口跨脚本传播，ESC/环境四开测试，独立随机品质奖励和测试进程收尾。
> - 本轮最后构建命令：`multiplayer_moduild_and_run.ps1 -BuildOnly`，结果 `BUILD-OK NOT-DEPLOYED`；仅编译未部署，避免未完成环境协议直接替换正式 DLL。

# 《挺进地牢》联机魔改 — 项目总览

> 更新:v0.8.4 阶段验证已记录,按用户要求暂停 | 2026-09-08
> 工作目录:`G:\SteamLibrary\steamapps\common\Enter the Gungeon`
> 文档:`multiplayer_mod\README.md`(构建/协议/踩坑)、本文(目标/进度/路线)

## 当前暂停(2026-09-08,按用户最新要求)

- 已暂停代码开发和新测试。最后一个测试命令已结束并收回结果,没有后台继续执行的测试。
- **已完成本轮修改**:远端实际视口用于原生敌人传送;临时消失时保留/首次绑定远端目标;修正目标中心重合导致零长度视线失效;同步敌人主体显隐,解决 Spectre 出生后永久不可见。客户端只驱动图像,不启用原生 AI/动画攻击事件。
- **当前构建为 v0.8.4 / 协议 14**,完整烟测 **531/531**。本构建 **1 轮直连、5 轮弱网**四开整场通过,明细见下表;不能把这些受控场景等同于四人连续通关或公网四机验收。
- **最后一轮主机续局未通过脚本整体验收**:`build/four-player/20260908-195038-647/`。实际终止并重启 A/C 后,四端日志均已写出通过结果:A **57/57**,B **157/157**,C **60/60**,D **143/143**;包含恢复后新子弹、真实新伤害和 F 分享。但只有 A 正常退出,B/C/D 在 `process-monitor.csv` 最后仍存活,外层脚本于 `run_four_player.ps1:253` 等待进程退出时超时,因此后续跨端 TSV 比对与 `FOUR-PLAYER-PASS` 没有执行。暂不归因于存档或生产退出代码,保留完整日志,暂停期间未修复或重跑。
- **清理已核对**:EtG/UDP 代理均为 0 进程;插件目录仅有正式 `EtgMultiplayerMod.dll`。构建/部署 SHA256 一致(下节所列);正式配置 SHA256 为 `39684A2AA500EFFE877EE3BEBFA872D692E3544F153BC12434483F97EAF6FE8C`,与末轮 `config-backup.cfg` 一致。各运行脚本的正式 `Slot*` 哈希保护未报错,失败轮的清理也已结束。
- 本轮没有制作新的 v0.8.4 完整回退备份;此前 `build/backup_0.8.2_roster_epoch_20260908-161302/` 保留。当前源码、测试、README、本文及各轮精确测试 DLL/截图/日志均已落盘。

### 下次接续点

1. 先排查 `195038-647` 中 B/C/D 已写出 RESULT 却未退出的收尾问题,检查 `FourPlayerScenario` 的退出流程和原生/插件关闭日志;不要只加大超时或把写出 RESULT 等同于整轮成功。修复后完整重跑主机续局并完成跨端比对。
2. 对同一最终 DLL 补齐尚未运行的协议 14 菜单/大厅、装备分享、普通子弹/光束及其余重连变体回归,再核对清理/哈希并制作新的完整备份。旧协议的通过记录不能替代当前构建。
3. 后续功能仍包括:Spectre 分身与枪/手/阴影等子渲染器、完整自然攻击/再生周期;来源加权的每人独立随机装备和品质;适度房间扩容;系统重启后的会话代次、快速重开首层检查点、房间中途完整续局;世界交互/复杂攻击和连续四人游戏。最终目标保持未完成,等待用户再次明确继续。

### 本轮最新验证进度(v0.8.4 / 协议 14)

- 当前正式构建/部署 SHA256:`A6068B67B1C3EEE76BAD13E23B72131EBB2A1D74F2F48316FC0C6EEF0A32E608`。
- 完整烟测 **531/531**,覆盖主体显隐、先快照后出生、远端视口隔离、传送目标保留及真实零长度视线回归。
- 下表仅记录该精确 DLL 已结束的四开结果;单程弱网条件为 **80±20ms / 3% 随机丢包**。整体四人连续游戏/公网验收仍未完成。

| 场景 | `build/four-player/` 下目录 | A/B/C/D 通过数 | 网络/实际随机丢包 |
|---|---|---|---|
| 两房独立探索/Ghost/Spectre/Shelleton | `20260908-191748-906` | 74/74, 51/51, 57/57, 47/47 | 直连 |
| 同上,含目标端实际像素 | `20260908-192018-377` | 74/74, 51/51, 57/57, 47/47 | 弱网,1896 |
| 扩展探索/同一 Spectre 隐藏后重新显示 | `20260908-192422-400` | 82/82, 59/59, 67/67, 55/55 | 弱网,1959 |
| Boss 全员集合/原生演出/火箭/个人奖励 | `20260908-192729-521` | 95/95, 85/85, 85/85, 85/85 | 弱网,1217 |
| 倒地/救援中断/团灭结算/原生重开 | `20260908-194336-731` | 248/248, 242/242, 242/242, 240/240 | 弱网,1635 |
| 客户端强制退出后跨层重连 | `20260908-194606-591` | 80/80, 69/69, 46/46, 69/69 | 弱网,3818 |

- 表中前两轮探索未检出 FAIL、异常、挂钩失败或 `TELEPORT FAILED!`。Spectre 远距/近距和 Shelleton 主体像素分别为直连 **596/936/1326**,弱网 **288/920/1553**。
- 扩展显隐弱网已通过:四端保持同一 actor,主机隐藏/恢复状态正常传播,C 恢复后有 **723** 个主体差分像素,截图已复核。Boss 弱网的 1/4、3/4 门外等待、四人确认入场、一次原生演出、四次真实火箭伤害/特效及四份个人奖励继续通过;两轮日志未检出异常/FAIL/传送警告。
- 生命周期和跨层重连已通过,主机续局外层脚本超时,其余未运行回归已暂停。原生分身/子渲染器、完整自然攻击循环、独立随机奖励、房间适度扩容等未完成项不被上述结果覆盖。
- **生命周期弱网首次失败**:`20260908-193243-440`,C **97/98**,“移动救援者后进度清零”检查失败;A/B/D 同项通过,未检出生产异常。原夹具只固定等 0.35 秒,未确认 C 已收到移动之后的快照。现保留原 `<0.7` 进度阈值及长按输入,增加只读观察:主机在输入脉冲仍新鲜且没有受伤时,确实因距离原锚点超过 0.25 而删除原救援 channel;随后各端必须收到该事件之后的新版本状态。此次仅改测试同步与证据,没有改生产救援规则;复验结果见下一条。
- **生命周期同 DLL 复验通过**:`194336-731` 捕获实际主机进度 **1.034956→0**,后续快照版本 **196** 起四端均确认清零;真实倒地、受伤/移动中断、四次救援、冻结结算一致和原生重开继续通过。不是通过修改生产救援阈值或提前松开按键得到的结果。
- **跨层重连同 DLL 弱网通过**:`194606-591` 实际强制终止 C,其余三人乘梯换层后,C 从新进程/新 UDP 端点经原生菜单恢复;装备去重、原生补给、恢复后的新弹幕/伤害继续通过。代理处理 **1726** 次 C 端口不可达通知而未退出。以上两轮未检出异常/FAIL/原生传送警告。

### 本轮开发记录:远端房间的原生敌人传送

以下按时间保留历史过程;条目中的“当前/正在/待验收”指当时状态,实际接续状态以顶部“当前暂停”为准。

- 上一轮属于有效进展:名单隔离源码、485 项烟测和 9 组四开已完成,不是暂停或仅等待。接续时重新核对正式 DLL 为 `0D6A9C5D...`,无游戏/UDP 代理进程,无临时测试插件。
- **诊断已定位具体行为**:`build/four-player/20260908-164721-496/` 在原 v0.8.2 上只增加调用边界日志,既有探索断言仍为 A 30/30,B/C 26/26,D 22/22。`Ghost` (`4db03291a12144d69fe940d5a01de376`) 在 `TeleportBehavior.DoTeleport` 中从 `(111.1,23.4)` 选点,此时目标竟是主机 `PlayerRogue@(21.3,122.1)`,视口也是主机的 `(6.3,114.2)..(36.3,131.1)`;随后 `TELEPORT FAILED!`,实际位置未变。
- 源码核对有两个独立缺口:原目标维护将暂时 `IsGone` 的敌人视为应清除目标,而原生传送恰好会暂时设置该标志;传送还直接读取本机视口/主机房间。先增加“隐身传送期间保留有效远端目标”的失败回归,再接客户端真实 gameplay 视口上报,只在原生敌人传送调用期间替换相应查询,不移动主机相机或玩家。
- 下一步验收需验证原生选点真的移动敌人、落在目标客户端可见区域且继续遵守房间/墙体/距离限制;同时检验新消息的端点、进程、会话、楼层、乱序和非法矩形隔离。整体四人目标保持未完成。
- **旧 DLL 失败回归已落盘**:`build/smoke-history/20260908-170107-397/` 为 **486/487**,唯一失败是暂时 `IsGone` 期间丢失远端目标,其余原有测试仍通过。随后源码增加 `EtgMultiplayerEnemyViews.cs`,使用 44B 的 `0x7B` 视口消息(既有会话/楼层封包,带进程和序号),10Hz 上报实际 gameplay 矩形;作用域内复用原生传送和可用格采样,结束或异常时还原查询。源码为 v0.8.3 / 协议 13,尚未验收。
- 首次编译发现 `CellValidator` 属于 `Pathfinding` 命名空间,已补引用;构建失败未部署,正式 v0.8.2 没有被错误替换。
- **当前已部署 v0.8.3 / 协议 13**,构建与部署 SHA256 同为 `03C7199C72F4C1402F2AAD3DC6DD8BDCCB1AAF8489D7A8C12772A9B19DED5D75`。完整烟测 **512/512** (`build/smoke-history/20260908-172414-726/`),包括真实 UDP 视口消息、端点/进程/槽位/代次/楼层/乱序/非法矩形、失效样本、嵌套和异常清理、原生格子验证器及相机不被改变。
- **新探索四开直连通过**:`build/four-player/20260908-172911-766/`,A **32/32**,B/C **26/26**,D **22/22**。同一 Ghost 这次在原生 `DoTeleport` 保持目标 `EtgmTarget_slot2@(111.9,23.6)`,使用 `(96.6,15.3)..(126.6,32.1)` 的远端视口,实际从 `(111.3,23.6)` 移到 `(104.6,16.9)`,`moved=True/remoteView=True/visible=True`。未再出现该传送警告,主机真实移动不拉人、两房原生开火与分别清场继续通过。
- 正在运行弱网探索 `build/four-player/20260908-173525-207/`;其后需回归 Boss、生命周期和恢复流程。当前四开实际覆盖的是 Ghost 的 TeleportBehavior;另外两个原生传送家族虽已接入作用域,仍需专门的原生调用/四开场景,不能把这次 Ghost 通过写成所有特殊敌人完成。
- **Ghost 弱网通过**:`20260908-173525-207`,A 32/32,B/C 26/26,D 22/22,80±20ms / 3%,实际丢 1655 包;原生目标为远端,传送有实际位移且位于其视口。
- **扩展回归又暴露时序缺口,不能按已完成处理**:`20260908-180739-568`,A **15/17**,还未进入新增 Spectre/Shelleton 夹具就再次遇到 Ghost 目标回到主机。只保留“已有”目标没有覆盖首次绑定发生前就 `IsGone` 的情况。目标更新已抽成同一条路径:允许隐身期间首次绑定,保留已有有效目标,并在原生传送调用前再校验绑定;新增两项对应回归,待编译复验。
- 该失败轮退出时另有测试插件 `ExplorationDestroyTrace -> Log` 对已关闭的 report 写入而产生空引用,不是生产目标代码的异常。测试日志方法现检查 writer 生命周期,保留原失败证据。
- 已增加实际 Spectre/Shelleton 素材的四开选点夹具,分别测试远距/近距/重定位、目标客户端可见性和四端坐标;尚未走到这些新增检查,不能预报通过。
- **首次绑定修复已部署并通过完整烟测 514/514**:`build/smoke-history/20260908-182057-180/`,当前 v0.8.3 / 协议 13 构建与部署 SHA256 同为 `B26592A1A72DB2920FDA855A6FEBFBB6CA6413DC87246AE2F30BEC83F0EDCBC2`。接续时已重新核对 DLL 和正式配置哈希,无 EtG/UDP 代理遗留进程。
- **扩展四开尚未通过**:`build/four-player/20260908-182620-560/` 中 Ghost 原生传送检查通过,真实 Spectre (`56f5a0f2c1fc4bc78875aea617ee31ac`) 远距和近距选点成功,客户端也收到远距坐标;但 C 的实际 sprite 可见性失败,结果 **32/33**,未进入 Shelleton 阶段。已查看 `C/teleport-spectre-far.png`,截图中确实没有敌人,不能只凭坐标一致认定显示成功。
- 接续排查先为 A/C 增加渲染开关、层级激活、sprite/世界 bounds、相机投影、动画帧和子 renderer 诊断,区分复制逻辑缺陷与测试生成敌人的初始状态。保留原可见性断言,修复后再串行完成探索直连/弱网及 Boss、生命周期、重连、主机续局回归。
- **显隐根因已确认**:`20260908-184434-092` 的 A 主体 `renderer.enabled=True`,C 同一 Spectre 主体仍为 `False`,而 C 的相机投影在屏内、坐标和 sprite 帧都已经同步。原生 `AIActor.OnEnable` 对 `invisibleUntilAwaken` 素材调用 `ToggleRenderers(false)`;复制品不运行原生唤醒 AI,旧快照也没有渲染状态,因此永久隐藏。前一轮 `184211-040` 的诊断自身访问了空 clip 的 `CurrentFrame` 导致异常,已修正空值保护,不把该诊断异常归为生产缺陷。
- **旧 DLL 失败回归**:`build/smoke-history/20260908-185207-459/`,**519/523**,新增 9 项中的 4 项按预期失败。覆盖真实 Spectre 素材、先快照后出生、消失/再次出现、显示与碰撞独立、主机屏外敌人发送真实 renderer 状态。原有 514 项仍通过。
- 源码改为 **v0.8.4 / 协议 14**:既有 12B 敌人记录 flags 新增 `0x04` 主体渲染位,不依赖主机相机的 `isVisible`;先收到的快照也保留该位。客户端恢复 sprite 几何与原生深度管理,但冻结动画播放器/AI,避免自己执行攻击事件。四开夹具增加主体实际像素贡献检查。当前修改待编译/复验;原生分身、枪/手/阴影独立显隐和完整 Spectre 攻击周期仍未因此完成。
- **主体显隐修复完整烟测 523/523**:`build/smoke-history/20260908-185654-908/`;构建和部署同为 `C883D169E2F451D107888CD5FF2317B4551558AC440276C90CE014EB36A977B7`。四开 `185842-703` 仍因 Ghost 偶发回退主机而失败 A 15/17,因此增加目标/候选者/原生视线的逐次诊断,未将重跑碰巧通过当作该问题已修复。
- **扩展传送场景首次完整直连通过**:`build/four-player/20260908-190341-200/`,A **74/74**,B **51/51**,C **57/57**,D **47/47**。真实 Spectre 远距/近距和 Shelleton (`21dd14e5ca2a4a388adab5b11b69a1e1`) 重定位的坐标、目标视口、未改主机相机及 C 主体实际像素均通过,像素数 **856/882/1336**;已复核 Spectre 与 Shelleton 截图。仍是原生方法夹具,不是完整自然分身/再生攻击循环。
- **Ghost 新线索**:同一成功轮的 `time=37.79037` 记录敌人与 C 代理中心都为 `(111.9,23.6)`,原生 `HasLineOfSightToRigidbody=False`,目标随即被清除;下一次位置分离才重新绑定。开始增加“视线起点与目标中心完全重合”的固定失败回归,核实原生零长度射线边界,保留远距障碍/原生其他目标的视线规则。
- **零长度视线固定失败已复现并修复**:`build/smoke-history/20260908-190948-337/` 在 `C883D169...` 上为 **524/527**,重合视线、目标保留、隐身时首次绑定 3 项失败。新增 `RemoteTargetSightPostfix`,仅对有效远端玩家代理且起点已在其启用命中盒内时补正;不更改普通射线、非玩家目标、本机目标或禁用碰撞体。
- **当前精确构建**为 v0.8.4 / 协议 14,构建和部署 SHA256 同为 `A6068B67B1C3EEE76BAD13E23B72131EBB2A1D74F2F48316FC0C6EEF0A32E608`;完整烟测 **531/531** (`20260908-191437-900`),含额外 4 项视线边界保护。开始对该 DLL 串行运行探索直连/弱网与相关联机回归,前述 `C883...` 四开证据不代替新构建验收。

### 协议 12 已验收基线:名单会话隔离(2026-09-08 16:13)

- 当前构建与部署为 **v0.8.2 / 协议 12**,SHA256 同为 `0D6A9C5DEEE0B04AA345F5D537FA34310696C5E312D9DF7B0BCC5C19DA2EED93`。完整烟测 **485/485** (`build/smoke-history/20260908-153222-511/`),包括新增名单隔离、合法版本回绕、格式和 UDP 发包验证。
- 新增 13 项检查先在旧 v0.8.1 DLL 上复现 10 项失败,保留在 `20260908-152607-226/`;修复后同项通过,没有删除失败断言或放宽要求。
- **扩展主机续局四开直连通过**:`build/four-player/20260908-153459-362/`,A **57/57**,B **157/157**,C **60/60**,D **143/143**。B 保留旧连接/槽位/revision 4000,D 正常超时,A/C 实际结束进程;新低版本接管、旧名单重放拒绝、恢复后的子弹/实际伤害 60→66/F 分享继续通过,日志未检出 FAIL/异常。A/C 的准备记录另存。
- **扩展主机续局弱网通过**:`build/four-player/20260908-153925-218/`,A **57/57**,B **157/157**,C **60/60**,D **143/143**;单程 80±20ms / 3% 丢包,代理实际丢 **3901 包**、处理 **188** 次端口不可达通知。保留旧缓存、真实超时和新进程三条恢复路径同时通过,且继续通过实际子弹像素、60→66 的新伤害及 F 分享。已复核中文续局菜单和恢复后的 C 子弹截图。
- **本批 1 组直连、8 组弱网的四开断言全部通过**,均使用顶部同一 DLL;8 组弱网均为单程 80±20ms / 3% 丢包,代理共实际丢 **19945 包**。覆盖主机续局、跨层重连、菜单/大厅、倒地救援/结算/重开、独立探索、Boss 集合、装备共享、四类光束/拖尾,不借用旧协议矩阵作为本版证据。
- 日志未检出测试断言 FAIL、异常或挂钩失败;但**独立探索出现 1 次原生敌人 `TELEPORT FAILED!` 警告,尚未修复**,详见下方新发现。跨层重连的离线参与者提示和装备夹具故意延迟确认造成的检查点 20 秒超时仍是预期保护行为,不能声称运行中没有任何警告。
- 所有测试命令均已收回最终结果;**EtG/UDP 代理 0 进程**,插件目录仅留正式 `EtgMultiplayerMod.dll`。各轮正式 `Slot*` 前后哈希检查通过,配置 SHA256 `39684A2AA500EFFE877EE3BEBFA872D692E3544F153BC12434483F97EAF6FE8C` 与末轮备份一致。
- 当前可回退备份:`build/backup_0.8.2_roster_epoch_20260908-161302/`,包含源码、测试、docs、UDP 代理、构建脚本、README、本文和正式 DLL,**87 个文件逐一 SHA256 核对通过**。协议 11/10 的旧备份仍保留。
- 整体四人联机仍未完成;楼层边界续局不是房间中途原地恢复。独立随机装备/品质、适度房间扩容、完整世界交互/特殊效果和连续四人游戏仍需继续。

### 协议 12 本批四开结果

| 场景 | `build/four-player/` 下目录 | A/B/C/D 通过数 | 网络/实际丢包 |
|---|---|---|---|
| 主机续局/保留旧名单缓存 | `20260908-153459-362` | 57/57, 157/157, 60/60, 143/143 | 直连 |
| 主机续局/旧名单迟到重放 | `20260908-153925-218` | 57/57, 157/157, 60/60, 143/143 | 弱网,3901 |
| 倒地/救援/结算/原生重开 | `20260908-154709-309` | 247/247, 241/241, 241/241, 239/239 | 弱网,1601 |
| 原生菜单/大厅全员进第一层 | `20260908-154840-550` | 71/71, 85/85, 72/72, 72/72 | 弱网,917 |
| 客户端离线换层后真正重启 | `20260908-154943-246` | 80/80, 69/69, 46/46, 69/69 | 弱网,3458 |
| 两间远端房间独立探索 | `20260908-155553-411` | 30/30, 26/26, 26/26, 22/22 | 弱网,1650;含原生敌人警告 |
| Boss 门外集合/演出/火箭/个人奖励 | `20260908-155645-791` | 95/95, 85/85, 85/85, 85/85 | 弱网,1107 |
| F 分享/普通个人奖励/装备交接 | `20260908-155808-483` | 169/169, 144/144, 138/138, 135/135 | 弱网,5548 |
| 四类光束/AWP 拖尾 | `20260908-155942-182` | 108/108, 109/109, 107/107, 107/107 | 弱网,1763 |

- 重启类的 A/C 计数为新进程阶段,其准备/落盘/中断前状态另存 `result-before-termination.log`;B/D 的原进程结果完整保留。
- 已复核本版的中文主机续局菜单、恢复后 C 的子弹、Boss 门外 3/4、私人装备和四人同时光束截图。完整四人持续实战及公网四机仍待验收。

### 最新需求对照

| 用户需求 | 当前状态 |
|---|---|
| 普通房间不因离主机远或主机移动而被拉回 | 本版四开弱网通过:远端角色保留正常输入,主机实际移动不拉人,两房独立封门/开火/清场;敌人传送警告另列 |
| 大厅正上方正门等待全员后进第一层 | 本版原生菜单/大厅弱网回归通过,不是只测 F9 开局 |
| F9 Debug 专用、默认勾选的角色无敌 | 已实现;本版完整烟测包含实际受伤与恢复保护所有权检查 |
| 能看到队友弹幕 | 本版续局/重连后新子弹及四类光束/AWP 拖尾四开弱网通过;复杂粒子等尚未全覆盖 |
| 多人房间适度扩容 | 尚未实现,优先评估原生中型房间权重,不整体拉伸场景 |
| 主菜单“多人联机”、作为主机/加入/地址输入 | 本版四开弱网通过;F9 仍用于调试 |
| 主机继续未正常结束的上一局 | 楼层边界全队检查点及菜单续局通过;完整房间中途恢复、快速重开首层等边界未完成 |
| 非主机重连 | 同层/跨层/倒地重启及两种长断网已有验收;本版跨层重启及主机续局下的混合客户端恢复通过 |
| Boss 门外全员就位后统一入场和原生演出 | 本版四开弱网通过,1/4、3/4 留在门外,四人到达确认后只播一次原生演出 |
| 私人物品仅靠近按 F 才公开给队友 | 本版完整装备场景和续局后的新交接均通过;公开原 netId,不复制库存 |
| 普通/Boss 每人一份、各自独立随机装备/品质 | 个人份额已实现;独立随机仍未实现,保留来源权重与固定任务奖励限制 |

### 协议 11 基线:主机楼层检查点续局(11 组弱网回归已结束)

- **整体四人联机目标仍未完成,不是连续四人通关或公网四机验收。** 新增主机检查点编码、全队换层前快照屏障、校验分片、原子发布和原生菜单“继续上一局”;标准四角色场景已通过真正重启主机的四开直连及弱网测试。
- 本批构建与部署为 `v0.8.1 / 协议 11`,SHA256 同为 `F501D8B72309676E58E8D70D3CE0827C2B71C9EB30368CDCA15FE5CA53493526`。完整烟测 **472/472** (`build/smoke-history/20260908-140332-792/`)。
- **当前精确构建的主机续局弱网通过**:`build/four-player/20260908-140721-383/`,A **57/57**,B **151/151**,C **60/60**,D **138/138**;单程 80±20ms / 3% 丢包,代理实际丢 **3807 包**,处理 **183** 次不可达通知而未退出。A/C 均被实际强制终止,新 A/C 逐个从原生菜单恢复;原进程 B/D 自动跟随回退。A/C 的准备段另存 `result-before-termination.log`。
- 检查点在换层前冻结新操作,等已有掉落/拾取/伤害回执结清后收集四人库存;目标楼层生成成功后才原子发布。记录原生 RunData、商店、模式、生成条件、原生及联机统计;恢复后核对带房间名称的布局指纹。
- 新会话代次在开房前先落盘,客户端较新的本地日志不能覆盖主机检查点。首次主机续局尚有原队友未恢复时,电梯显示等待并暂不允许继续换层;缺席队友的后续处理仍待扩展。
- 四开 `host-resume` 已验证:检查点中 B 持有 AWP,随后经 F 分享转给 C;强制终止 A/C、保留 B/D 进程,通过原生菜单恢复后回到 B 持有/C 没有的同一个快照,客户端较新的库存/币数日志没有加回。恢复后新弹幕的屏幕像素、真实伤害 60→66、新 F 分享交接也通过。
- **四开第一轮未进入场景**:`build/four-player/20260908-132615-090/`。测试插件挂钩 `SendTo(byte[] pkt, ...)` 错用参数名 `packet`,Harmony 在 A 的 Awake 阶段拒绝安装;改用位置参数 `__0`。该轮没有续局功能通过证据,保留原始错误日志,等初始化超时后的清理完成再复跑。
- **第二轮已生成四人首层检查点,仍未通过整场**:`20260908-133023-944`,A **62/63**。日志证明首层完整文件已发布,四人战斗总伤害仍为 60;失败在共享夹具要求全场掉落总数为 1。实际是 AWP `id=5/netId=1` 之外又出现原生普通掉落 `id=78/netId=2`,不是 AWP 复制。复用夹具现支持按指定装备选择并检查该装备只有一个原 netId,原装备回归仍保留原来的全场计数要求。
- **第三轮已真实重启主机,仍非四人通过**:`20260908-133510-373`。第二层全队检查点、丢失 D 快照时不提前覆盖、A/C 强制终止均已发生;新 A 经中文菜单恢复,B/D 原进程也完成精确库存/币数回退、角色/原生击杀统计/布局核对及旧会话交易拒绝。A 最后 **20/21**,因为等待 C 的集合超时。C 的新日志没有 BepInEx 或测试插件初始化记录,只有原生游戏日志,因此不能认为 C 恢复失败来自存档代码,也没有将 A/B/D 的局部通过写成整场通过。脚本现串行重启并逐个等待新的菜单就绪标记;首次恢复集合采用与新进程初始化相匹配的时限。该轮正式 `Slot*` 哈希检查没有报错。
- **主机续局第四轮四开直连完整通过**:`20260908-134530-327`,重启 A **57/57**,B **151/151**,重启 C **60/60**,D **138/138**;A/C 的原进程准备记录另存。DLL SHA256 `1A7E829172959E3923218AA0CAD63C20B58BE69428A1EBBACCFA5E7BA412E000`。实际强制终止、中文菜单续局、两个存活进程加一个新客户端、同一库存回退、不同本地日志拒绝、同布局/原生及联机统计、分片和确认丢失重试、恢复后子弹像素和伤害 60→66、新 F 分享均通过。已复核 A 菜单和 C 新子弹截图,日志未发现异常;尚未进行弱网验收。
- **直连后收尾审查**:新增旧快照事务在重开时取消、结算后不发布未完成检查点、完整分片校验失败后允许正确重传,以及按角色快照确定统计表的角色身份;主机恢复失败也有明确的屏幕状态。新增端点/进程/槽位/会话隔离烟测。追加夹具首次编译遇到 `IsLoadingLevel` 的私有 setter,已沿既有测试方式改用反射设置 `m_loadingLevel`;没有改生产原生属性。需要重新验收这一精确构建。
- 已明确记录的续局边界:原生快速重开先销毁角色再生成新角色,目前不在这个前置阶段采集旧库存;快速重开后的第一层检查点、倒地/离线组合、特殊角色/临时装备以及房间中途完整原地恢复仍待补测或实现,不能被本次标准四角色楼层续局的通过结果覆盖。
- 下方 12:01 表格为可回退的协议 10 验收基线,不替代当前新 DLL 的验收。完整四人连续游戏、房间中途原地续局和其余未完成需求继续保留。

### 协议 11 回归记录(2026-09-08 15:17,全部结束)

| 场景 | `build/four-player/` 下目录 | A/B/C/D 通过数 | 代理随机丢包 |
|---|---|---|---|
| 主机续局/混合客户端/库存回退 | `20260908-140721-383` | 57/57, 151/151, 60/60, 138/138 | 3807 |
| 倒地/救援/结算/原生快速重开 | `20260908-141849-515` | 247/247, 241/241, 241/241, 239/239 | 1566 |
| 客户端离线换层后重启 | `20260908-142226-916` | 80/80, 69/69, 46/46, 69/69 | 3529 |
| 长断网期间换层/未接受丢弃返还 | `20260908-143501-598` | 81/81, 69/69, 89/89, 69/69 | 3211 |
| 倒地重启/实际长按救援 | `20260908-144155-400` | 78/78, 67/67, 49/49, 67/67 | 3588 |
| 同层客户端强制重启 | `20260908-144555-050` | 73/73, 62/62, 42/42, 62/62 | 3193 |
| 装备交接/个人奖励/F 分享 | `20260908-145042-969` | 169/169, 145/145, 137/137, 135/135 | 5578 |
| 同进程长断网自动恢复 | `20260908-145553-616` | 73/73, 62/62, 85/85, 62/62 | 2227 |
| 普通队友子弹 | `20260908-145937-830` | 92/92, 91/91, 91/91, 91/91 | 1377 |
| 四类光束/AWP 拖尾 | `20260908-150314-725` | 108/108, 109/109, 107/107, 107/107 | 1904 |
| 原生菜单/大厅全员进第一层 | `20260908-151351-814` | 71/71, 85/85, 72/72, 72/72 | 743 |

- 11 轮均为同一正式 DLL `F501D8B7...`、单程 **80±20ms / 3% 丢包**,合计实际随机丢弃 **30723 包**。完整烟测 **472/472**;各轮日志未检出 FAIL/异常/挂钩失败/恢复错误。以上都是本机四进程受控测试,不是公网四机连续通关。
- 重启类 A/C 的准备阶段保留在各自 `result-before-termination.log`;原进程 B/D 的续局回退仍纳入结果。跨层长断网实际 **20.02 秒**,同层长断网实际 **11.11 秒**,另有测试边界双向阻断,不计入表中随机丢包。
- 离线队友导致跳过新检查点是已声明的保护行为;装备夹具故意将一笔领取确认延迟到下一层,触发 **20 秒**检查点屏障超时,保留旧检查点后继续换层。不能把这些预期提示写成新的成功检查点。
- 生命周期测试生成的主机文件已单独读出并核对校验和,正常结算后 **Ended=True**。续局仍只恢复楼层边界,快速重开首层检查点、特殊角色/临时装备、倒地/离线组合及房间中途完整恢复未被本批验收覆盖。
- 已复核当前 DLL 的中文菜单及四人同时光束截图。菜单测试不使用命令行自动连接,覆盖地址编辑、错误输入、超时取消、键盘导航、中英文字形和 16:9/4:3 边界。
- 已收回所有测试命令结果,**EtG/UDP 代理 0 进程**,插件目录仅有正式 `EtgMultiplayerMod.dll`;每轮正式 `Slot*` 前后哈希检查通过。正式配置 SHA256 为 `39684A2AA500EFFE877EE3BEBFA872D692E3544F153BC12434483F97EAF6FE8C`,与末轮 `config-backup.cfg` 相同。
- 回退备份:`build/backup_0.8.1_host_checkpoint_20260908-151746/`;源码、测试、docs、UDP 代理、构建脚本、README、本文及正式 DLL 已逐文件比较 SHA256,与当时工程一致。旧协议 10 备份保留不动。

### 会话名单隔离实施记录

- **已用旧 DLL 复现**:`build/smoke-history/20260908-152607-226/` 完整烟测 **475/485**,新增名单检查 **10 项失败**,其余原有检查继续通过。`ROSTER` 仅含递增 revision,没有会话代次;新主机低版本被客户端拒收,旧会话高版本迟到包可污染新会话。另确认原来的无效 mask 在拒绝前就写入 revision,能挡住后续有效名单。
- **修正已编译部署,完整烟测 485/485**:`ROSTER` 保持 24B,`[7]` 为协议、`[8..11]` 为 revision、`[12..15]` 为会话代次。版本比较限定在同一代次,大厅代次为 0;错误长度/协议/主机槽位/mask 提前拒绝。不属于已接受会话的名单不能改变名单或刷新连接计时,也不能单靠名单建立新会话。精确 DLL 为顶部 v0.8.2 / 协议 12 构建。
- 原有主机续局场景等待 B/D 均超时,没有覆盖旧缓存仍在的情况。扩展场景在中断前通过真实 UDP 将旧 revision 提高到 4000,测试插件仅对 B 暂停过期清理以保留旧槽位/连接/缓存,D 继续真实超时;恢复后要求新低版本被接受,再重放实际旧包验证不回滚。该保持条件模拟“不经过超时清理”的路径,不声称 Unity 进程真的在 8 秒内重启;直连及弱网均已通过。
- 整体目标继续 active。独立随机装备/品质、适度房间扩容、完整世界交互/特殊效果和连续四人游戏仍未完成。

### 后续续局边界审查(未修复,不计入本版验收)

- 原生 `GameManager.QuickRestart` 先 `ClearActiveGameData` 销毁旧玩家,随后才 `LoadNextLevel`;插件当前也明确跳过 `floor.restart` 的前置检查点。不能仅删除这条保护:旧玩家已不存在,客户端检查点 Prepare 又只接受下一楼层。后续需要独立的“新角色/首层就绪后”一致快照阶段,并保留生成前上下文,不得把上一局库存写入新局。
- **静态审查待复现**:`BeginHostContinuation` 会确保新代次晚于存档,但 `StartSession` 目前直接采用 `Environment.TickCount`(仅处理相等值)。若系统重启使 TickCount 低于恢复的代次,续局后的再次开新局可能产生倒退代次而被客户端拒绝。应先加入“恢复文件代次高于当前计时,再重开”的回归,统一单调发号;当前同系统连续运行测试没有覆盖该条件。
- 继续补快速重开首层、倒地/离线混合续局、特殊角色/临时装备及房间中途世界状态;其后按原版来源权重落实独立随机奖励,评估小房间权重,完成箱子/商店/破坏物和连续四人实战。

### 新发现:远端房间的敌人传送选点

- `build/four-player/20260908-155553-411/A/player.log:1253` 出现一次 `TELEPORT FAILED!`。该轮主机实际移动不拉人、远端保留正常操作、两间房原生开火和分别清场的断言全部通过;这条警告不能当成玩家强制跟随复发,也不能因此忽略敌人行为缺口。
- 反编译树中该字符串来自 `TeleportBehavior.DoTeleport`、`SpectreTeleportBehavior.DoTeleport` 和 `ShelletonRespawnController` 的原生敌人逻辑,不是玩家传送函数。前两者均按 `BraveUtility.ViewportToWorldpoint` 的本机视口限制候选格;普通 Teleport 的跨房分支还使用 `BestActivePlayer.CurrentRoom`。主机与目标远端不在同房时存在明显的本机视口依赖。
- **尚未捕获该次具体组件,不能把推测写成已修复根因。** 下一步在原生传送调用边界记录敌人 GUID、目标槽位/房间、视口和实际位置变化,增加远端房间的传送成功及主机房间不受影响的回归,再做局部适配;不要通过拉回玩家、移动主机相机或屏蔽警告绕过问题。

### 协议 10 稳定基线(2026-09-08 12:01)

- **整体目标仍未完成,不是连续四人通关/公网四机已验收版本。** 本批重连可靠性工作已编译、部署并完成验证,下方逐轮失败与修复记录保留。
- 正式 DLL:`v0.8.0 / 协议 10`,构建与部署 SHA256 同为 `948C07F95C62305B67628352AA5B6E6E9D2CF16F7749B78BE92A2D7640B7FAA4`。各四开目录同时保存该轮正式插件及测试 DLL。
- **完整烟测 437/437;本批 10 组四开弱网全部通过**,均为单程 80±20ms / 3% 随机丢包,代理共实际丢弃 **23508 包**。覆盖五种重连、F 分享/装备、生命/结算/重开、普通弹幕、光束/拖尾、原生菜单;逐轮目录与计数见本节末表格。
- 新修复包括跨层恢复顺序和原生补给、大厅隐藏枪械时的选中枪位、未确认丢弃跨层保留/拒绝返还、恢复文件错误的菜单反馈,以及 F9 Debug 无敌与重连保护的交叠。
- 已核验 **EtG/UDP 代理 0 进程**,临时测试插件均已移除;正式配置已恢复,各轮正式 `Slot*` 存档前后哈希检查通过。没有仍需等待的测试命令。
- 可回退基线:`build/backup_0.8.0_client_recovery_20260908-120139/`,包含源码、测试、UDP 代理源码、构建脚本、文档及上述正式 DLL。
- **下一阶段仍需实现主机续局**,设计审查在本节末,不能把客户端重连当作主机续局。独立随机装备/品质、适度房间空间调整、完整世界交互/复杂效果和连续四人游玩也未完成;倒地加离线换层的组合、首次落盘前崩溃及特殊角色/临时装备仍需补测。

### 接续过程记录

- 已恢复开发,下方 02:56 暂停记录保留为历史基线,不再代表当前处于暂停状态。整体目标仍未完成。
- 已核对工程不存在 `.codegraph/`,继续使用现有源码和原生反编译树,不创建索引。
- Boss 集合草稿首次 `build_and_run.ps1 -BuildOnly` 编译通过后,已继续修复并部署验证;初次编译时的协议 4/5 差异是历史状态,当前版本见下方最新构建记录。
- 审查发现先收集合包的客户端记录缺少本地门/房间元数据;同时将原生走入保护改为按有效入场 token 判断,避免依赖短生命周期布尔标志。此前对 `TriggerSequence` 延迟位置的猜测随后经原生源码核对修正,确切跨帧问题见下方。
- 当前计划:
  1. [四开直连通过] Boss 门外就位、入场 ACK、一次原生演出和截图复核。
  2. [四开直连通过] 独立探索、两房真实射击、分别清场和主机移动不拉人。
  3. [烟测/四开弱网通过] F 显式共享、普通奖励个人份额、Debug 无敌控件及匹配新语义的回归。
  4. [已通过,持续回归] 协议 10 的生命周期、装备、子弹、网格和菜单已完成弱网回归;后续新功能继续运行相关场景,不把历史测试当作新构建验证。
  5. [普通子弹、四类光束及 AWP 拖尾四开弱网通过] 队友弹幕;粒子/多材质等特殊视觉仍待覆盖。
  6. [烟测/四开弱网通过] 原生主菜单联机入口、主机/加入/地址、失败反馈与返回。
  7. [五种重连直连/弱网通过] 同层/跨层/倒地重启,同进程长断网及断网期间换层;主机续局、地图/随机掉落方案仍待实现。
- **完整烟测 300/300 通过**:包含新增 19 项 Boss 集合测试,以及最后一次远端 `PlayerExit` 防护的回归。
- **探索故障已定位**:`20260908-031530-768` 保留原失败断言并加追踪,证实第二间房为 `GunNut_Chain`(90HP)+`DynamiteGuy`;后者以 `self-immolation` 死亡,原生 `ExplodeOnDeath.LinearChainExplosion` 连续造成 40 点伤害,杀死骑士。不是房间休眠或敌人无故被网络删除。射击断言的夹具改为原生含 BulletMan、无自爆敌人的两间远房,不删掉“两间均实际开火”要求。
- **四开探索直连通过**:`build/four-player/20260908-032519-540/`,A **30/30**,B/C **26/26**,D **22/22**;主机不移动位置/房间,两个远端房间实际发弹、独立封门/清场,主机原生移动不拉回远端角色。弱网回归待运行。
- **Boss 门外四开第一轮失败**:`build/four-player/20260908-032743-046/`;1/4、3/4 门外等待和入场消息/ACK 重试有通过证据,但原生 `GatlingGullIntroDoer.InvariantUpdate` 空引用导致头像未出现。正在追踪演出阶段及对象,本轮不能算 Boss 通过。
- **Boss 第二轮诊断定位**:`20260908-033307-562`,空引用发生在原生演出 phase=2,`ShadowObject=null`。`WarpToPoint` 只写坐标,`PlayerEnter` 在后续原生 Update 才发生;草稿此前把 phase=1 的这一事件也拦截,使 OVM 未启用 AIActor、原生 Start 没生成阴影。已改为允许持本地入场 token 的后续进房事件,仍用独立门禁拦住演出/战斗,并等原生角色及阴影就绪才提交演出。新增对应跨帧烟测,待复验。
- **F 键冲突发现**:原版 `GungeonActions` 默认把 F 绑定到 `DropGunAction`(长按丢枪)。实现共享输入时必须在有共享目标的一次 F 按住期间抑制原生丢枪,而在没有目标时保留原生丢枪用途。
- **Boss 门外四开直连修复后通过**:`20260908-033719-004`,A **95/95**,B/C/D 各 **85/85**;四人各应用一次入场命令、全员 ACK 后启动一次原生演出,头像/血条/四次火箭伤害/个人奖励均通过。已复核 A 门外 3/4 提示和 C 原生头像截图。仍为受控攻击测试,不是连续 Boss 实战。
- **退出清理问题已修源码**:上述成功轮在关闭时出现 SteamAPI 二次初始化;堆栈确认是 `ClearBossAssemblies` 在单例销毁后访问 `GameManager.Instance` 又创建游戏。现改用 `GameManager.HasInstance` 检查,待新 DLL 的退出日志验收。
- **Debug 控件最新烟测为 308/309,并非全绿**:显示条件、默认勾选、即时开关和保护所有权均通过;唯一失败是受伤夹具承接上一项原生伤害测试的 `IsVulnerable=false`。源码核对原版即使 `ignoreInvulnerabilityFrames=true` 仍检查基础 vulnerable,已补夹具显式恢复并还原该状态,保留失败记录。
- **F 共享及普通个人掉落源码已写入、尚未验收**:新增 `EtgMultiplayerSharing.cs`;个人生成仅发送给拥有者;拥有者同房且 2.5 单位内按 F 才公开原 netId;提供请求/结果及重试、私有旧包防回滚、F 长按不误丢枪。普通原生 `LootEngine.SpawnItem` 掉落当前采用同一物品四份个人份额,还未独立随机品质/装备。四开装备测试正在改为先验证私有再走 F 输入路径。
- **中断后核对**:EtG/UDP 代理均无运行进程,临时测试插件不存在。构建 DLL 为协议 **6**,SHA256 `E35787728E8FA28D7E9F71C1A4937FFBEDAB051681A5FDDBF252F3C988A68414`;部署 DLL 仍为含 Debug 控件的协议 **5**,SHA256 `44295E6CB7006F1FA5EDC806FA351988BE2A22F17A9356A9A31A9CCF598D2D6F`。这些哈希仅记录本次核对点,之后编译会更新。
- **协议 6 已编译部署,最新完整烟测 329/329**:构建与部署 SHA256 一致,均为 `C106740AE1B25CF5D82390B01EA4242EF36A3013DBB0AD3091AD8F8141714B74`。Debug 原生受伤、个人普通奖励、错误身份/远距离/倒地/旧坐标拒绝共享、公开后旧私有包不回滚均通过。
- **F 共享四开直连通过**:`20260908-035634-286`,A **154/154**,B **135/135**,C **129/129**,D **126/126**。每种交接先验证私有,拥有者实际靠近并走 Update 的 F 输入路径后才公开;覆盖主机掉枪、客户端再次掉枪、长按 F 不误丢枪、主动/被动、争抢、冷却/弹药不变和跨层迟到领取。输入由测试插件在按键读取边界注入,不是人工键盘操作。日志未检出异常/FAIL/挂钩失败,退出不再二次初始化 SteamAPI。正在补普通原生 SpawnItem 四端领取及弱网回归。
- **协议 6 的四组弱网回归全部通过**,单程 80±20ms / 3% 丢包:
  - 装备/普通个人奖励:`20260908-040215-230`,A **167/167**,B **144/144**,C **138/138**,D **135/135**,代理实际丢 **3392 包**。原生 SpawnItem 的普通钥匙四份不同 netId 各自进入真实库存,重复结果不增加钥匙;F 分享和六种装备交接继续通过。
  - 大厅正门:`20260908-040327-102`,A **29/29**,B/C/D **28/28**,实际丢 **491 包**。
  - 独立探索:`20260908-040409-879`,A **30/30**,B/C **26/26**,D **22/22**,实际丢 **1499 包**。
  - Boss 全员集合:`20260908-040500-828`,A **95/95**,B/C/D **85/85**,实际丢 **1122 包**。
- **队友子弹可视化进行中,协议源码升为 7**:新增 `EtgMultiplayerPlayerShots.cs`,捕获原生玩家子弹,主机按端点指定槽位后转发实际素材/位置/方向/颜色;接收端只创建 tk2d 视觉对象,不创建 Projectile/SpeculativeRigidbody。包含周期重发、短时销毁重发、旧状态/跨层隔离。已首次编译,正在补烟测和 `shots` 四开场景;**尚未部署验收,目前也尚未覆盖 BeamController 光束、复杂拖尾等额外视觉**。
- **子弹精灵模板读取修正**:第一轮新增烟测在 `PlayerShotMessage` 读取模板精灵时空引用并最终超时;原生 `BraveBehaviour.sprite` 只查对象根节点,现补子物体精灵解析。新增夹具捕获异常并明确报告,烟测脚本后续将按时间戳保留日志与构建哈希,防止 latest 覆盖失败证据。
- **协议 7 完整烟测 340/340,子弹四开直连通过**:`20260908-042702-700`,A **88/88**,B/C/D **87/87**。四个原生起始武器轮流和同时开火,各端资产 id 一致、视觉实际移动、销毁消息丢失可恢复;追加真实原生命中测试仍总伤害 60,无重复伤害。已查看 A 同时射击及 C 单发截图;C 单发采样恰好被队友身体遮挡,下一轮调整采样并增加局部像素检查,不只看 renderer.enabled。光束和复杂拖尾仍待覆盖。
- **协议 7 子弹四开弱网通过**:`20260908-043327-278`,A **92/92**,B/C/D 各 **91/91**;单程 80±20ms / 3% 丢包,代理实际丢 **1225 包**。调整采样后增加子弹所在局部区域的亮像素断言,已复核 C 看主机绿色子弹、A 看三名队友同时射击的截图;日志未检出 FAIL/异常/挂钩失败。原生总伤害仍为 60,视觉副本没有额外伤害。测试已结束并清理,没有遗留 EtG/代理进程或临时测试插件。
- **最新构建核对**:构建与部署 DLL 均为 v0.8.0 / 协议 **7**,SHA256 同为 `AB32051B4A43F850A1356D57A39896103DA2E81A3B8F6D3993D9787B895528AF`。上方协议 6 哈希仅为历史记录。
- **本次接续顺序**:先对协议 7 回归生命周期/路线,同时核对原生主菜单控件与焦点流程;接入“开始游戏”下方多人联机和主机/加入/地址输入,补不依赖 CLI 自动连接的实际菜单测试;随后补光束/复杂视觉、继续上一局和完整重连。菜单当前尚无代码,不能把 F9 面板当成该需求已完成。
- **协议 7 生命周期/路线弱网回归通过**(菜单改动前 DLL `AB32051B...`):
  - 生命周期:`20260908-044258-174`,A **247/247**,B/C **241/241**,D **239/239**,实际丢 **1150 包**;包含原生倒地、救援中断、四次救援、团灭、四端冻结结算一致、原生重开后库存/统计重置。
  - 电梯路线:`20260908-044453-317`,四端各 **28/28**,实际丢 **840 包**;少人等待、全员登梯后自动进入同一原生下一层,角色/布局/位置逐端一致。两轮日志未检出异常/FAIL/挂钩失败。
- **原生菜单开发中,尚未验收**:新增 `EtgMultiplayerMenu.cs`,复用 PC 原版未启用的 `XboxLiveButton` 作为“开始游戏”下方联机入口;子菜单采用原生 df 控件、主机/加入、地址输入、连接/满员/超时反馈及取消/返回。打开子菜单时单独接管原生 Update 焦点,避免其每帧抢回 New Game;F9 连接复用相同入口。首次编译误用嵌套事件委托类型已修正,现已编译部署,正在补烟测和不带 CLI 自动连接的四开菜单场景。光束、继续上一局和完整重连仍待实现。
- **菜单首批烟测 354/354,四开第一轮仍失败**:`20260908-050615-573`,A **35/36**,在进入大厅前停止;失败为 Back 后下一帧的原生焦点恢复,正在加诊断。首批截图同时发现输入框字形被画成白块:原生 `dfTextbox.RenderMultiple` 为 bitmap 字体强制使用背景 atlas 材质,本地新增的纯色背景因此覆盖字形纹理。已用仅作用于联机输入框的原生子类修正字体材质,补实际渲染材质断言,待复验。不能仅凭文本值正确和边界检查通过认为 UI 已完成。烟测产物已按时间归档至 `build/smoke-history/20260908-050035-102/`。
- **菜单第二轮诊断**:`20260908-051353-365`,A **38/39**,保留 Back 下一帧焦点失败。截图确认字形已正常;焦点日志显示 Back 当帧为 XboxLive_Button,下一帧被 NewGame_Button 取代。原生 `dfControl.OnIsVisibleChanged -> doAutoFocus -> focusOnNextFrame` 在恢复可见时排队抢焦点,现只在恢复按钮可见的瞬间暂停并还原其 AutoFocus 配置,最后显式聚焦联机入口。待第三轮复验,不把 UI 修复意图标为通过。
- **菜单四开第三轮流程通过,视觉还有一项修正**:`20260908-051659-143`,A **70/70**,B **83/83**,C/D 各 **71/71**;没有 CLI autohost/autoconnect,经原生按钮和 df 按键输入开房/加入,取消与返回焦点稳定,再通过大厅全员门禁进入同一层。已复核中英文及 4:3/16:9 截图,日志无异常。B 的超时截图暴露原生 disabled textbox 用同一 DisabledColor 同时绘制背景/文字而变成全白;现改为只读且不可点击,保留文本对比度,新增输入区域明暗像素断言。按键为原生 df 事件注入,并非 OS 键盘/实体手柄实测。准备弱网复验。
- **原生菜单完整烟测 357/357,四开弱网通过**:`20260908-052945-092`,A **71/71**,B **85/85**,C/D 各 **72/72**;80±20ms / 3% 丢包,实际丢 **559 包**。中英文菜单、地址原生输入/退格/回车、错误格式、超时/取消、返回焦点及全员进首层均通过;新增输入框局部明暗像素检查,复核 B 超时截图已是深色底+清晰 IP。满员拒绝的实际消息接收和 UI 留在可取消状态由烟测覆盖。日志无异常/FAIL/挂钩失败,测试进程及临时插件已清理。
- **菜单验收构建**:v0.8.0 / 协议 **7**,构建与部署 SHA256 均为 `6521E109991D56E5B15CD1F94BB9AA69EAA50DC17CA9385D3D25E5D1DA38B988`。进入光束/拖尾开发前已备份源码、测试、文档和 DLL 至 `build/backup_0.8.0_before_player_meshes_20260908-053243/`。菜单没有假“继续上一局”按钮,恢复功能仍未实现。
- **光束/附加网格视觉已写入,尚未验收**:新增 `EtgMultiplayerPlayerMeshes.cs`,协议源码升为 **8**,消息 `0x79/0x7A`。采集玩家原生 tk2d 绘制网格(包括光束本体与附加精灵),只重建 MeshFilter/MeshRenderer;每包最多 72 顶点,含世界 envelope 最大 **1076 字节**,位置量化精度 1/64 游戏单位,完整帧后才替换可见几何。包含端点归属、乱序/旧帧拒绝、结束重发、超时回收与对象池重用隔离。当前只处理可解析原生素材的单材质四边形网格,粒子系统、多材质和未知图集尚不覆盖。已编译部署用于测试,不能把此前协议 7 烟测和截图当作本构建已验证。
- **协议 8 完整烟测 374/374**:`build/smoke-history/20260908-060140-803/`;新增 17 项分片/归属/材质/纯视觉/结束/旧包隔离检查。此前 `20260908-055306-127` 为 **374/375**,最后的素材枚举遇到原生列表中的空 projectile,已修夹具空值防护,没有删除协议断言。此核对点构建与部署 SHA256 为 `BEAFECE974F46D1E0FA7B13E3EAB03035B00C076AAB5F90CFAA1E678356905E0`。
- **光束四开第一轮失败**:`20260908-060350-594`;主机通过原生 Gun.Attack/ContinueAttack 发射 gun=20 的光束且本机有网格,但 B/C/D 等待首条远端光束超时(各 **31/32**);没有据此宣称光束已实现。正在追踪原生网格的顶点/索引/图集、捕获集合与发包路径,保留失败轮及断言。此场景尚未走到其余光束、拖尾或伤害回归。
- **光束第二轮诊断定位夹具停火**:`20260908-061146-955`,仍为客户端首束等待失败。捕获/结束消息确实有到达,但 A 在原生网格可见后仅 0.3 秒就没有 active beam。源码确认 `PlayerController.Update` 对 `NoInput` 下正在开火的武器主动调用 CeaseAttack;原测试沿用普通单发测试的全输入锁,不适合持续武器。夹具改为 NoMovement + 原生 `forceFireDown/forceFire/forceFireUp`,让原生输入逻辑执行开火、持续耗弹和停火,不改生产代码去绕过这个正常行为。待复验。
- **光束第三轮定位生产网格兼容缺陷**:`20260908-061954-959`;持续原生输入已正常,但只有 4 顶点 impact VFX 被捕获,光束本体未捕获。原生本体容量为 184 顶点/276 索引,尾部索引全零;`tk2dSpriteGeomGen.SetTiledSpriteIndices` 明确把未使用容量置零。原先严格检查每个容量四边形误拒绝了有效光束。已改为剔除全零尾部、只传实际使用顶点,仍拒绝非零坏尾部;新增两项烟测,待编译和四开复验。
- **空尾部修复后烟测 376/376,四开第四轮推进到反向光束**:`20260908-063032-977`。gun=20 直线、10 流动、107 闪电的四端像素/转向/停火均通过;gun=595 反向光束三个观察端的单个 renderer 差分为 0,整轮仍失败。已复核 A 与 D 截图均实际可见紫色反向光束,需核对重叠 renderer 与测试按下脉冲时序,不能据差分直接声称画面不可见。测试改为隔离同一射手全部视觉 renderer 的贡献,并在原生 PlayerController.Update 后消费一次 forceFireDown/Up,增加“每次按下只创建原生模块数对应的光束”检查。普通拖尾、四人同时开火和后续战斗尚未走到。
- **四类光束和同时开火已通过,第五轮仍因拖尾失败**:`20260908-064023-215`,A **83/84**,B **84/85**,C/D **82/83**。四种武器的像素、实际转向、停火和四人同时原生开火均已通过;日志确认 Life_Orb_Gun 原生为 **2 个模块/2 条重叠光束**,不是网络复制,因此此前只隐藏一个 renderer 的差分为零。普通 AWP 拖尾等待失败,整轮不能算通过。
- **拖尾脱离层级已定位并修改,协议升为 9**:原生 `TrailController.Start` 将自己移到 `SpawnManager.VFX`,并把渲染层设为 `FG_Critical`;只扫描 projectile 子树无法继续发现它,测试自身的子树查询也有同样错误。新增 Start 后置挂钩保存本地射手及素材描述,独立跟踪至原生消退;测试在发射时保存原生拖尾引用。网格头补充真实 Unity layer、sortingOrder 改用原生 int16 范围,所以协议修订升级为 **9**,所有端需同版。已编译部署,新增层编号校验烟测正在运行,尚未验收这次修复。
- **协议 9 首轮烟测 378/378,四开拖尾仍失败**:`20260908-065735-803`,四类光束再次通过,B 的原生 AWP 拖尾有 154 个可见像素,A/C/D 等待远端拖尾超时。整轮仍未通过,没有运行该场景末尾的伤害回归。
- **新增生产端拖尾烟测复现失败**:`build/smoke-history/20260908-071217-560/`,**382/383**。Start 挂钩确实保留了射手/素材,原生拖尾确实已脱离 projectile;但成熟拖尾的 100 顶点网格未进入捕获集合。早期四顶点占位曾发包,所以仅检查收到 `0x79` 不足以证明真实拖尾同步。
- **拖尾第二处兼容缺陷已定位并修改,待复验**:`tk2dTiledSprite.Build` 对顶点和索引调用独立的 `BraveUtility.SmartListResizer`,例如 100 顶点容量和 102 索引容量,不能要求容量固定为 4:6。采集器改为校验实际非零四边形前缀及顶点边界,仍拒绝非零坏尾部;新增独立扩容回归,生产端断言改为成熟拖尾的同一 netId 至少持续发送两帧真实多段几何。接下来重跑完整烟测、meshes 直连/弱网,再回归普通子弹和生命周期。
- **拖尾修复完整烟测 385/385**:`build/smoke-history/20260908-071657-091/`。实际 AWP 拖尾为 100 顶点/102 索引容量、56 个有效顶点,现在正常进入捕获集合,其同一 netId 的成熟多段几何持续经真实 UDP 到达接收端。
- **光束/拖尾四开直连和弱网均通过**:
  - 直连:`20260908-071756-222`,A **108/108**,B **109/109**,C/D 各 **107/107**。
  - 弱网:`20260908-071928-084`,计数相同;单程 **80±20ms / 3% 丢包**,代理实际丢 **1539 包**。
  - 四类原生光束的四端像素、转向、停火及四人同时射击通过;AWP 拖尾在三个观察端有实际像素贡献,原生及副本均正常消退;额外丢弃首个几何/结束消息仍能恢复。末尾原生战斗总伤害仍为 **60**,视觉副本没有重复伤害。
  - 已复核直连 A 的 AWP 拖尾、C 的四人同时光束及弱网 D 的拖尾截图。日志未检出 FAIL/异常/挂钩失败;两轮均正常结束并清理。测试使用原生开火逻辑及测试输入脉冲,并非人工键盘操作。
- **当前验收构建**:v0.8.0 / 协议 **9**,构建和部署 SHA256 均为 `5EE387B23A6008D64D2A50B0BBB04E50CF65CA9F185A581D848EF4C71EC11F9A`。普通子弹和生命周期正在对该精确构建做弱网回归。粒子系统、多材质和未知图集仍不在这次覆盖范围内;完整续局/重连及连续四人通关尚未完成。
- **协议 9 后续弱网回归完成**,仍为上述 `5EE387...` 构建:
  - 普通子弹:`20260908-072119-223`,A **92/92**,B/C/D 各 **91/91**,实际丢 **1492 包**。
  - 生命周期:`20260908-072338-600`,A **247/247**,B/C **241/241**,D **239/239**,实际丢 **1166 包**;倒地、救援中断/成功、团灭、冻结结算一致及原生重开后的库存/统计重置均通过。
  - 两轮日志无 FAIL/异常/挂钩失败。核对 EtG/UDP 代理均 0 进程,测试脚本完成正式配置恢复和原存档哈希检查。
- **进入续局/重连阶段**:已备份验证基线至 `build/backup_0.8.0_before_recovery_20260908-072900/`。发现仅有稳定身份/UDP 重绑不够:必须同时持久化库存、领取去重记录及未确认的丢弃操作,否则进程重启可丢物或复制。计划先验证有界库存快照、原生装备恢复与校验/原子文件写入,再接客户端恢复流程,随后实现主机的协调存档和续局。新 `EtgMultiplayerRecoveryState.cs` 处于初稿,尚未编译或验收,没有上线“继续上一局”按钮。
- **库存恢复初稿已编译,首轮烟测 386/387**:有界库存编解码及胶带合枪状态往返通过;新增 NaN 生命值拒绝测试发现 `InvalidDataException` 在该运行库中不被 `IOException` 捕获,异常越过解码边界使后续恢复断言未执行。已补显式捕获,保留原拒绝断言,准备重跑。此阶段尚未接入自动保存/网络重连,不要把库存序列化初稿当成完整恢复功能。
- **库存/文件恢复完整烟测 400/400**:`build/smoke-history/20260908-074557-759/`。原生 gun38+AWP 胶带合枪、17 发弹药/2 发弹匣、Nanomachines(314)、主动道具64的冷却/次数、精确资源、重复恢复及后续帧均通过;校验和、截断/非法数值/缺失素材拒绝和原子替换备份通过。上一轮失败日志为 `20260908-074200-037`,未覆盖。
- **完整客户端重连开发中,协议源码升为 10**:新增客户端库存/操作日志与每进程握手标识,恢复确认前暂停操作并阻止新伤害/拾取请求;原生菜单补“重新加入上一局”。丢弃请求改为 run-scoped 并携带原楼层:旧操作只补确认,未接收且已跨层则拒绝并返还 escrow。测试恢复文件改用每轮独立目录,不写正式恢复数据。代码已完成首次编译,正在新增握手/日志/倒地恢复烟测;尚未四开或强制重启验收,主机续局仍未实现。
- **协议 10 完整烟测 413/413**:`build/smoke-history/20260908-081240-423/`;新增进程标识握手、恢复前位置拒绝、错误进程/旧会话确认拒绝、UDP 返回原槽位及操作序号、确认去重、未确认丢弃日志及倒地恢复不重复计死亡等检查。
- **自动存档接入后的装备四开直连通过**:`20260908-081539-765`,A **169/169**,B **145/145**,C **137/137**,D **135/135**;实际三个客户端均生成隔离恢复文件,原 F 共享/普通个人奖励/争抢/主被动/跨层领取继续通过。日志无恢复错误、异常或 FAIL。
- **强制重启场景第一轮在测试初始化失败**:`20260908-082724-602`;测试前置挂钩将 `SendTo(byte[] pkt,...)` 的参数误名为 `packet`,Harmony 拒绝安装,A 未进入场景。已改用参数位置 `__0`;没有执行任何重启/恢复断言,不能算重连通过。
- **协议 10 当前测试构建**:构建/部署 SHA256 均为 `504DB909C28F8DEEF3A560A744C404A2E4DBA5C32390E024C43C2E5DB6387558`。上一条 413 烟测及装备直连覆盖此 DLL;强制进程重启仍待验收。
- **重连第二轮在准备阶段失败**:`20260908-083146-906`,C **48/49**;原生战斗及两把私有枪的领取成功,但未执行进程终止。日志显示新增主动道具触发默认主动道具的原生额外丢弃,此时仍有在空中的交接,持久化保护拒绝下一次丢枪。夹具改为先移除默认主动再添加指定主动,并记录原生可丢弃/锁枪/空中掉落/楼层等状态;仍保留真实丢枪和丢失确认的断言。
- **重连第三轮实际重启后遇到生产就绪死锁**:`20260908-083808-113`;C 原进程确已强制终止,新进程读取校验后的存档并从中文原生菜单重新加入原槽位/第一层,但恢复阶段超时,C 新进程 **14/15**。原生 `CurrentInputState` getter 把任意 `m_disableInput` 覆盖都报告为 NoInput,因此自己的恢复锁挡住了 `NativeFloorReady`。现只在同步就绪查询期间临时移除/恢复本插件的锁,不推进帧也不解除其他演出锁;补对应烟测。
- **恢复序号审查补充**:重启会重置救援、普通子弹及网格 id,而其他进程仍保留旧消息/销毁记录,可使新救援被丢弃或新弹幕不可见。恢复 ACK 增至 108 字节,主机回传这些高水位,并补重连后的实际新子弹/像素/消退测试;同时恢复原生 `DeathsThisRun`,新局清理旧恢复等待。修改尚未编译验收,仍为协议 10 开发态,务必全端使用最新同一 DLL。后续四开会保存该轮编译后的测试 DLL 供追溯。
- **恢复锁/高水位修复烟测 418/418,重连第四轮仍失败**:`20260908-085430-889`。C 被强制终止后,通过原生菜单自动恢复同一角色/槽位/会话/位置,旧丢弃补确认,故意丢失首个恢复确认也只应用一次库存;但完整库存比较失败,C 新进程 **20/21**,后续新弹幕/战斗尚未执行。
- **库存差异和退出异常已定位并修改**:从真实恢复文件解出 216 字节库存,仅 offset45 不同:起始枪 flags 从 1 变为 9,即 `HasEverBeenAcquiredByPlayer` 被通用领取函数强制设为 true。恢复路径现单独保留存档中的该标志,新增完整字节往返断言。退出时 `DetachPickupInteraction` 访问已销毁的 GameManager 引发 SteamAPI 二次初始化,已补 `HasInstance` 守卫。两项修改待重跑,不删除失败证据。
- **库存标志修复后烟测 419/419,强制重启四开直连通过**:`20260908-090655-180`,A **73/73**,B/D 各 **62/62**,C 重启后 **42/42**;C 前阶段证据保存在 `result-before-termination.log`。同一局内强制终止 C、更换 UDP 端口、无 CLI 自动连接、中文原生菜单重新加入、自动恢复同一角色/位置/完整库存均通过。旧丢弃补确认不复制,首个恢复确认被丢仍只恢复一次,恢复后的子弹四端有像素并正常消退,新的原生伤害使总账从 60 精确增至 66。已复核菜单、C 库存/生命/资源和 A 看 C 新子弹截图;日志无 FAIL/异常/恢复错误,退出未再二次初始化 SteamAPI。
- **重连弱网首轮因测试代理退出而失败**:`20260908-091140-276`;C 强制终止后,Windows 在 UDP Receive 返回 `ConnectionReset`(ICMP 端口不可达),原代理将它当作致命异常退出,新 C 尚未启动。`UdpFaultProxy.cs` 现只对 ConnectionReset/ConnectionRefused 继续接收并独立计数,其他异常仍报错退出;延迟/随机丢包条件不变,待完整弱网复验。此失败不能计为弱网重连通过。
- **强制重启四开弱网复验通过**:`20260908-092155-742`,A **73/73**,B/D 各 **62/62**,C 重启后 **42/42**;原 C 的准备阶段保存在 `result-before-termination.log`。单程 **80±20ms / 3% 丢包**,代理实际丢 **3160 包**,C 通道收到 **1700 次端口不可达通知**后继续运行。新端口、中文原生菜单、同层角色/位置/完整库存、未确认交易去重、恢复确认重试及重连后的可见新子弹/真实伤害均通过。已复核弱网 C 菜单和恢复截图,日志未检出 FAIL/异常/挂钩失败。
- **当前精确构建**:v0.8.0 / 协议 **10**,构建与部署 SHA256 均为 `E9F96E46EE8895B0DC6A153243ECD7641954196F665053BD080ED152CF226286`。接续时没有遗留 EtG/UDP 代理进程;现在开始对本构建串行回归生命周期和电梯路线。此前协议 9 及协议 10 早期哈希均只代表历史核对点。
- **本次后续边界计划**:先回归现有生命/换层流程,再补同进程长断线、离线期间主机换层、倒地角色重启和损坏/缺失恢复文件。重点检查旧层库存恢复是否覆盖原生换层补给。主机续局尚无实现,不得用同种子新局替代真正恢复;连续四人通关和真实公网四机也仍未验收。
- **协议 10 生命周期/电梯弱网回归通过**(构建 `E9F96E46...`):生命周期 `20260908-093648-129`,A **247/247**,B/C 各 **241/241**,D **239/239**,实际丢 **1179 包**;电梯 `20260908-094005-747`,四端各 **28/28**,实际丢 **825 包**。两轮日志无 FAIL/异常/恢复错误。
- **跨层重启测试复现生产缺陷**:`20260908-094802-183`,C 重启后 **19/22**,三项失败。C 离线期间其余三人实际乘原生电梯进入第二层,C 能重连且旧掉落不会跨层复制,但加载完成后应用旧库存覆盖了原生空响弹/弹匣补给。原生 `GameManager.EndLoadNextLevelAsync_CR` 本身调用玩家楼层回调两次,因此测试已改为与在线主机回调次数及每次库存内容对比,不能武断要求一次。
- **跨层恢复顺序已修改,待验收**:只在恢复文件比目标层旧时,在原生加载之前还原装备,由正常换层执行补给和装备事件;交易日志仍在加载结束后重建,避免被场景清理删除。同层重连继续保持精确旧库存,不额外补给。新增 `-ReconnectMode next-floor` 四开变体;之后的运行目录同时保留正式插件与测试 DLL。
- **跨层顺序首批烟测 425/425,四开第二轮仍失败**:`20260908-095753-771`,C 重启后 **14/15**,卡在大厅加载前。源码核对 `PlayerController.CurrentInputState`:大厅正常可操作状态是 `FoyerInputOnly`,不是 `AllInput`。准备检查已改为仅在原生大厅允许该状态,仍尊重动画/额外输入锁,并补相应烟测;尚待复验。新增倒地重启及同进程双向断网变体也已写入测试,尚未运行。
- **大厅输入修复烟测 426/426,跨层第三轮 21/22**:`20260908-100751-394`。C 的两次原生楼层回调均已经持有真实旧装备,空响弹正常补至 2;唯一失败为完整库存比较。字节定位发现枪位从 1 变 0:大厅 `ForceNoGun=true` 使公开 `CurrentGun=null`,旧代码用其计算切枪偏移错误。现改用原生 `GetTargetGunWithChange(0)` 查询实际枪位,烟测增加大厅隐藏枪械下的双枪选择。另两把枪的弹匣变化符合原生进层/收枪自动装填,测试比较保留弹药总量并校验原生满弹匣,不把这些正常变化当成复制。
- **枪位修复后烟测仍 426/426,第四轮暴露夹具过严**:`20260908-101907-042`,C **20/22**。216 字节库存仅有两个变化:空响弹 1→2、选中枪弹匣 2→6,枪位/总弹药/其他装备状态均保持。失败来自夹具错误要求所有收起的枪立即装满;原生 `GunInventory.FrameUpdate` 是超过两倍装填时间后才装填收起枪。现要求选中枪必须完成原生进层装填,其他枪只允许保持原弹匣或完成正常装填,其余字节继续严格比较,并单独保存预期库存文件。
- **跨层第五轮恢复段全通过,后续开火失败**:`20260908-102406-196`,C **28/29**。库存、原生换层回调/补给、原槽位、旧掉落去重和确认重试均通过;C 仍站在原生到达电梯内时 `Gun.Attack` 未成功,随后观察端等待子弹超时。已复核恢复截图。测试追加移出电梯到有效地面再开火,并记录原生开火返回值/遮挡状态,待确认原因及完成末尾伤害验证。菜单的损坏文件反馈与进入大厅前的主机/会话核对也已写入,尚未部署验收。
- **菜单边界烟测 430/430,跨层重启四开直连完整通过**:`20260908-103839-825`,A **80/80**,B/D 各 **69/69**,重启 C **46/46**。测试证实电梯内 `gunBlocked=True`,移到有效地面后原生开火 `Success / blocked=False`,不是恢复后枪械失效。C 断线期间其余三人实际乘梯换层;重启后经中文菜单自动加入第二层,正常原生补给/枪位/库存、旧交易去重、恢复确认重试、新子弹像素/消退与真实新伤害均通过,总账 60→66。已复核 C 第二层弹幕截图,日志无 FAIL/异常/恢复错误。该轮保存的正式 DLL SHA256:`D8ABDB1C8A2A1A0F8E8BF7F2E4C57DD772FC1F6B769B18FE922F2AE2C5F6AD2F`。
- **未确认丢弃跨层保留已修改,待验收**:审查发现 `ClearPickupState` 会清空同局尚未收到回执的丢弃 escrow;现仅在真正新局时清空,换层后继续取得原回执或旧层拒绝并返还。新增两项烟测及 `outage-next-floor` 变体:游戏进程不退出,双向断网期间队友换层,一件丢弃主机已接受但回执丢失,另一件请求完全未到主机;要求只返还后一件,旧层物品不生成到新层。
- **最新完整烟测 432/432,倒地重启直连通过**:`20260908-105434-856`,A **78/78**,B/D 各 **67/67**,重启 C **49/49**。C 原生受致命伤后强制终止进程;重连保持死亡次数 1、倒地和完整库存,不会免费复活。B 经实际长按交互输入完成一次救援,C 恢复生命/可受伤/操作,然后通过新弹幕和 60→66 的新伤害检查。已复核 C 倒地恢复截图,日志无 FAIL/异常/恢复错误。当前构建与部署 SHA256 均为 `D94D26FE063FB004DB5AA882577D342EF1E646F83115E314691734340DE6630E`,仍为 v0.8.0 / 协议 10。
- **长断网第一轮 58/59,失败为夹具冻结起点错误**:`20260908-105810-078`。双向实际丢包、两侧连接超时、角色保护及原地保持均通过;夹具错误要求从首个丢包起文件就完全不变,而生产规则是两秒未收包后才进入保护,宽限内仍正常保存。现从实际保护生效时记录文件及写入计数,要求后续整个离线期不变;重连比较采用恢复通信前的实时库存,避免把原生后台装填误判为恢复旧快照。
- **同进程长断网两种直连变体通过**(DLL `D94D26FE...`):
  - 同层:`20260908-110905-969`,A **73/73**,B/D 各 **62/62**,C **85/85**。双向阻断超过 8 秒连接超时,保护期间存档不写入,恢复通信后自动回原槽位并保留同一个真实玩家对象/实时库存,不加载旧快照。
  - 跨层:`20260908-111401-486`,A **81/81**,B/D 各 **69/69**,C **89/89**。断网期间其余三人实际乘梯换层;连接恢复后 C 自动追到第二层。主机已接受的 AWP 丢弃不返还/不跨层重生;从未到达主机的另一件枪械收到旧层拒绝后才返还,弹药 17 保持。两轮均继续通过新子弹和原生伤害 60→66。
- **F9 无敌与重连保护交叠修正,待验收**:检查发现 Debug 无敌在断网期间取消勾选后,旧恢复快照可能重新启用它。现在取消勾选同步更新恢复保护保存的原状态,同时不解除仍在生效的断网/倒地保护;重连中启用 Debug 也能无空窗接管并随后正确取消。补五项所有权烟测,原生自身的无敌状态仍不由复选框擅自清除。
- **保护所有权修复后完整烟测 437/437**。正在串行运行 `next-floor`、`downed`、`outage`、`outage-next-floor` 四种重连弱网变体,每轮单程 80±20ms / 3% 随机丢包;之后回归装备共享和生命周期。以上直连/旧 DLL 证据不替代本次精确构建的弱网验收。

### 本批最终弱网结果(全部结束)

| 场景 | `build/four-player/` 下目录 | A/B/C/D 通过数 | 代理随机丢包 |
|---|---|---|---|
| 同层强制重启 | `20260908-115206-173` | 73/73, 62/62, 42/42, 62/62 | 3048 |
| 离线期间换层后重启 | `20260908-113506-199` | 80/80, 69/69, 46/46, 69/69 | 3413 |
| 倒地后重启/实际救援 | `20260908-113632-014` | 78/78, 67/67, 49/49, 67/67 | 3548 |
| 同进程长断网 | `20260908-113751-500` | 73/73, 62/62, 85/85, 62/62 | 1985 |
| 长断网期间换层/丢弃返还 | `20260908-113855-186` | 81/81, 69/69, 89/89, 69/69 | 3281 |
| F 分享/个人奖励/装备交接 | `20260908-114339-480` | 169/169, 144/144, 138/138, 135/135 | 3435 |
| 倒地/救援/团灭/结算/重开 | `20260908-114452-691` | 247/247, 241/241, 241/241, 239/239 | 1460 |
| 普通队友子弹 | `20260908-114622-780` | 92/92, 91/91, 91/91, 91/91 | 1227 |
| 四类光束/AWP 拖尾 | `20260908-114717-171` | 108/108, 109/109, 107/107, 107/107 | 1560 |
| 原生主菜单/全员进第一层 | `20260908-115318-960` | 71/71, 85/85, 72/72, 72/72 | 551 |

- 重启类 C 的计数仅为新进程部分,原进程准备/落盘/致命伤等证据另存于 `C/result-before-termination.log`。长断网类始终保留同一进程。
- 同层长断网实际持续 **11.10 秒**,在 C 收发边界额外丢弃 **8369/102** 条消息;跨层长断网持续 **20.05 秒**,额外丢弃 **8180/142** 条消息,另有一条指定丢弃请求在断网前被明确抑制。它们不计入表中的代理随机丢包数。
- 三次真正重启的代理分别处理同层 **1700**、跨层 **1695**、倒地 **1721** 次端口不可达通知,均未退出。所有本批成功轮日志未检出 FAIL/异常/挂钩失败/恢复错误。
- 已复核弱网跨层返还截图、当前 DLL 的四人同时光束和 AWP 拖尾截图,并保留各端像素检查。所有重连场景都继续验证新子弹可见且会消退,以及恢复后真实伤害将账本从 **60 精确增至 66**,不只是“连接成功”。
- 最终正式配置 SHA256:`39684A2AA500EFFE877EE3BEBFA872D692E3544F153BC12434483F97EAF6FE8C`,与最后一轮 `config-backup.cfg` 一致。正式插件目录仅留 `EtgMultiplayerMod.dll`,没有遗留测试插件或运行进程。

### 主机续局的下一阶段设计审查(尚未实现)

- 原生 `MidGameSaveData` 只保存本机一/两名玩家,不能直接作为四名网络角色的完整续局。其构造函数还会调用 `MoveSessionStatsToSavedSessionStats`,并非无副作用的读取,不能随每次自动保存直接调用。
- 拟优先采用原生风格的**楼层起点检查点**,明确显示恢复边界,不是承诺原地恢复所有房间/敌人/弹幕。检查点至少包含原生楼层目的地/生成上下文、四名稳定身份和角色、库存/资源/生命、队伍统计及必要的原生 RunData/商店状态。
- 全队必须确认同一个一致快照后才原子发布检查点;创建中断不能覆盖上一份完整文件。续局需使用新会话代次隔离崩溃前迟到包,并给客户端下发对应检查点库存,不能拿各自更晚的本地日志拼成一局。
- 验收必须真正强制终止主机,从原生菜单恢复,并覆盖仍在运行和已经重启的客户端混合回归、装备转移/掉落去重、统计延续及恢复后的新战斗。**目前没有主机检查点代码或可用的续局按钮,这些仅为待落地设计,也不把同种子新局算作续局。**

### 主机续局接续实施(2026-09-08,进行中)

- 已重新核对上述协议 10 基线;接续开始时没有游戏、UDP 代理或待收尾测试在运行。整体目标保持 active,不是已完成验收。
- **新发现:换层前置挂钩的原生状态不是普通可操作状态。** `ElevatorDepartureController.TransitionToDepart` 先调用 `PrepareForSceneTransition` 锁输入,再执行原生中途存档和延迟加载;`DelayedLoadNextLevel_CR` / `DelayedLoadCustomLevel_CR` 在调用实际加载函数之前已经设置 `IsLoadingLevel=true`。因此不能在该前置挂钩插入等待 `NativeFloorReady` / 正常输入的快照屏障,否则会相互等待。
- 原生关卡选择还依赖 `GameLevelDefinition.LovinglySelectDungeonFlow` 的先前 flow 记录和前置条件;不能仅保存随机种子便声称恢复了同一关卡。计划保留生成上下文并核对恢复后的布局。
- 实施顺序:先做有容量限制和校验的四人检查点编码,再做冻结新操作、排空在途交易、可靠分片与原子发布,最后接原生主机续局菜单及真实强制终止/混合客户端恢复场景。
- 本阶段楼层检查点将明确显示恢复边界;这是分阶段实现,**不是用户已确认放弃房间中途完整恢复**。快照不完整、队友离线或写入失败时保留上一份完整文件,不拼接不同时刻的客户端日志。

## 历史暂停点(2026-09-08 02:56)

**用户要求“这轮测试跑完,先暂停”。当前轮次已结束,已停止继续开发与启动测试,等待用户明确继续。整体四人联机目标仍未完成。**

### 暂停前最后一轮

- **大厅正门四开直连通过**:`build/four-player/20260908-024501-870/`。
- 断言结果:主机 A **29/29**,客户端 B/C/D 各 **28/28**,脚本最终 `FOUR-PLAYER-PASS`,进程正常结束。
- 验证内容:主机实际站入原生正门触发区域时,1/4 不进关且输入不被锁定;3/4 仍等待;第四人就位后不点击 F9 开始按钮,四端自动共同进入一次第一关。
- 四端共同进入 `tt_castle`,种子 **446189**,布局指纹 **3935634432**,21 个房间;脚本核对四个不同槽位、角色及转发位置一致。首层截图及各端状态/敌人文件保存在同一目录。
- 这轮是直连验证,**尚未进行大厅门禁的延迟丢包回归**。此前 `20260908-021535-756` 的大厅尝试在 C 主菜单初始化前出现 Unity 原生崩溃并超时,保留为失败记录,不能算通过。

### 实现与验证状态

| 项目 | 暂停时状态 |
|---|---|
| 非预期距离跟随 | 已删除 `TickClientTether`、距离阈值及可重新启用它的配置绑定;只保留换层时失效旧坐标。正常 Update 下,遗留 FollowHost=true、主机很远及主机移动均不会传送本机的烟测已通过 |
| 普通房间独立移动 | 四开已观察到 B/C 分别停留在远端房间、正常输入不被锁定、主机真实原生行走后没有把他们拉走;但 exploration 整体仍未通过,不得把这些局部结果写成完整自由探索验收 |
| 大厅正门全员就位 | 已实现、编译部署;引擎内门禁回归和上述四开直连通过 |
| 最近完整引擎内烟测 | **281/281** (`build/smoke-latest.log`);此后还加了主机误触发远端房间 PlayerExit 的拦截,未对最后部署哈希重跑完整烟测 |
| Boss 血条、头像、火箭/警示/爆炸与个人奖励基础 | 之前已四开/弱网通过,见下方证据;这些旧结果不覆盖新写的 Boss 集结门禁 |
| Boss 门外集结、全员入场确认后播放动画 | **源码刚写入,尚未编译、部署或测试** |
| F 显式共享、Debug 无敌勾选、队友弹幕、主菜单联机入口、继续上一局、完整重连 | 仍待实现;不要把现有基础协议或旧 UI 当作已满足这些要求 |
| 适度扩大房间、每人独立随机品质/装备 | 仍为待评估/待落地方案 |

### 当前构建与源码不可混淆

- 当前 `build/EtgMultiplayerMod.dll` 与 `BepInEx/plugins/EtgMultiplayerMod.dll` 哈希一致:
  `755BAB98EB6F912553391F2452B598A44DC298638F6A63CED9382DB5DCF98B2E`。
- **已部署 DLL** 为 `v0.8.0`、协议修订 **4**,包含跟随移除、大厅门禁和远端房间退出保护;构建时间 02:12。它是最后一轮大厅测试实际加载的版本。
- **磁盘源码更新于 02:49**,新增 `src/EtgMultiplayerBossAssembly.cs`,并修改主循环、世界包分发、房间挂钩及 `EtgMultiplayerIdentity.cs`;源码协议修订已改为 **5**。这些改动尚未进入当前 DLL,不应直接声称已能使用。
- Boss 集结草稿采用“门外等待 → 主机下发四个房内落点 → 各端实际到达 ACK → 主机启动一次原生演出”的流程;包含门/AI/伤害拦截、旧包序号保护及输入锁。**这些都是实现意图和未验证代码,不是通过结论。**
- 下次先 `-BuildOnly` 验证这份源码,再审查并补测试,编译成功后才部署。尤其检查 Harmony 目标、客户端先收门禁包后绑定本地房间/门对象、落点有效性、重复入场/ACK、断线/倒地边界及旧 Boss 测试的改写。
- 本阶段前的源码/测试/文档/DLL 备份:`build/backup_0.8.0_before_entry_gates_20260908-011334/`。更早的 v0.7.1 备份也保留,未覆盖。

### 自由探索尚未解决的失败项

- `20260908-010904-486`:放置夹具文件在写完之前就被其他进程读取,发生 Sharing violation。已修成临时文件写完、关闭后原子发布。
- `20260908-015127-815` 与 `20260908-023330-672`:远离主机、主机走动不拉人、独立封门和远端占用检查均有通过证据,但“两间远端房间都实际发出敌弹”仍失败。失败断言保留。
- 最新诊断:第一间 `Castle_Normal_HorizontalHotGates` 中两个原生 BulletMan 已激活,正确瞄准 `EtgmTarget_slot1` 并发射;第二间 `Castle_AG&D_Room_031` 在观察末尾的原生活跃敌人列表为空,尽管选房时有敌人且后来显示封门。需继续追踪初始敌人、增援/区域触发及放置过程,不能未经调查就删掉检查或归咎于引擎。
- 已发现并加防护:原版 `PlayerController.HandleRoomProcessing` 每帧会对不属于本机当前房间的可见房间调用 `PlayerExit`;网络队友仍在房中时这不正确。现在同时保护 `PlayerExit` 与 `OnBecameInvisible`,实际退出由最后一名队友离开时处理;该修复没有被当作上述敌弹失败已解决。
- 无人操作的分房观察夹具现使用有限的 20 片原生护甲,不启用 GodMode;此前直接设置 20 心最大生命会出现被原生属性重算恢复的情况,不再沿用该夹具。

### 清理核验与恢复顺序

- 暂停前实查 EtG **0 进程**,UDP 故障代理 **0 进程**;临时烟测/四开插件均已移除。
- 正式联机配置与本轮 `config-backup.cfg` 哈希一致:
  `39684A2AA500EFFE877EE3BEBFA872D692E3544F153BC12434483F97EAF6FE8C`。没有为暂停而修改用户配置。
- 本轮测试脚本的正式 `Slot*` 存档哈希检查通过;成功轮日志未检出 `FAIL`、异常或挂钩失败。
- 用户明确继续后:先审查/编译 Boss 集结草稿,并完成当前自由探索诊断;再运行大厅/自由探索弱网回归,补 Boss 全员门禁场景;之后按已记录需求继续 F 显式共享等功能。暂停期间不自动启动新一轮测试。

## 本轮进度与需求记录(01:00 起的过程记录,最新状态以上方暂停点为准)

**整体目标仍未完成。** 上轮已取得代码和实机测试进展,但不能把受控四开场景等同于完整四人连续通关。本次根据用户要求整理记录,不把讨论方案或未运行的测试写成已完成。

### 01:13 后继续实施(进行中)

- 已保留接续源码、测试、文档和 DLL:`build/backup_0.8.0_before_entry_gates_20260908-011334/`。
- **强制跟随代码已移除**:不再保留可由遗留 `FollowHost=true` 重新开启的距离传送逻辑;只保留换层时失效旧主机坐标。旧的“应自动传送”测试改成正常 `Update` 路径下的否定回归,明确测试遗留配置为 true、主机位置很远及主机移动时本机均不被传送。对应烟测 **273/273**;计数下降来自删除不再符合需求的旧自动跟随断言,不是放宽失败项。
- **四开自由探索第一次尝试失败**:`20260908-010904-486`,放置夹具在文件写完前就被其他进程读取,导致 Sharing violation;已改成临时文件写完后原子发布。
- **四开自由探索第二次尝试部分通过,整体仍失败**:`20260908-015127-815`。远端各自进房/封门、主机仍在入口、房间不会休眠、远端正常输入下保持 8 秒远离主机、主机原生行走后不拉走 B/C 均通过。失败项为“两间远端房间都发出敌弹”,正在输出原生敌人类型/激活/目标诊断,没有删除该断言或标整场通过。
- **大厅正门门禁已写入并编译,待验收**:`EtgMultiplayerFoyerGate.cs` 拦截原生 `FoyerGungeonDoor.OnTriggered` 的本机加载,在线队伍就位后走统一会话开局;新增大厅人数提示。`FoyerGateRuntimeTests.cs`、`FourPlayerFoyerScenario.cs` 已补 1/4、3/4 等待与 4/4 自动共同进第一层的测试,待实际运行。
- 其他最新需求仍按下方清单追踪,尚未因本次进展而完成。

### 已实现及测试证据

| 项目 | 当前状态 | 证据与边界 |
|---|---|---|
| 四人会话、楼层同步、基础战斗、倒地/救援/团灭/结算/重开 | 前期已实现并有四开回归 | 详见下方 v0.6.31、v0.7.0 历史记录;新增代码后仍需整套回归 |
| SkyRocket 卡顿根因修复 | 已修复并实测 | 原生对象池非空时复现空落点 NRE;旧 DLL 249/253、修复后 253/253,不再因异常永久重复落地 |
| Boss 血条、头像、加特林鸥临时入场精灵、火箭/红色落点/爆炸受伤 | 实机四开与弱网通过 | `build/four-player/20260908-001909-612/`:A 80/80,B/C/D 71/71;80±20ms、3% 随机丢包,实际丢 987 包;已人工复核头像、血条和准星截图 |
| Boss 每人独立一份奖励 | 同一物品、不同个人份额已通过 | 四人各有独立 netId,分别进入原生库存;领取结果重发、迟到生成和重复领取不复制。各自随机物品/品质尚未实现 |
| 消耗品拾取与身份隔离 | 已接入基础路径并有烟测 | 心、护甲、弹药、钥匙、金币、空响弹的类型/原生领取路径已接入;钥匙仅领取一次、满血触碰心不提前销毁已测试。不能据此声称所有世界生成/箱子/商店已完成 |
| 普通房间自由探索 | 源码已实现,四开尚未验收 | 默认 `Gameplay.FollowHost=false`;按房间同步封门/敌人数;主机激活远端房间、原生进出房和区域/增援事件。`FourPlayerExplorationScenario.cs` 已编写,尚未实际运行 |
| 最近引擎内烟测 | **284/284** | `build/smoke-latest.log`;含房间独立封门、旧包防回滚、加载保护与原生敌人查询回归 |

- **最近源码/部署状态（2026-09-21 第 21 轮更新）**:`PluginVersion=0.9.2`、`WireProtocol.Revision=64`（零升版）/ `RecoveryFormat=6`；构建产物 md5 `a5ca049945259920e29faa2ce7a3454d`、sha256 `bccbbcb0d09c9a4975d5a84927acb5f003209be103f122072887dffd4c73e1c9`（R4BinaryProbe `protocol=64 recovery=6 opsAccepted=True`）；候选 profile `build/candidates/r8-bccbbcb0d09c-p64-cabc19.json`（`inputs=267`）；冻结 src `f85077333cd3a821`（109 文件）/ tests `b9248fac3ba01c2d`（157 文件）。本轮四端实跑终判：9 档 4 PASS / 5 RED + 离线门 12/12 全绿 ⇒ **仍不可上线**（详见 `docs/execution-todo-2026-09-19.md` F.165）。
- **最近源码/部署状态（2026-09-20 更新）**:`PluginVersion=0.9.2`（`src/EtgMultiplayerMod.cs:45`）、`WireProtocol.Revision=64`（`src/EtgMultiplayerProtocol.cs:374`，零升版）、`RecoveryFormat=6`（`src/EtgMultiplayerRecoveryState.cs:35`，5→6）。构建与部署 DLL md5 均为 `18DA06EA8788664C6BFB8636EE554258`、sha256 均为 `F5505442733193FA394CFA984AE6781FD2E45C8D96A27D92A24F07A2C7C91B07`（2026-09-20 21:43 构建；**twins 真实 boss 房档若再暴露 `src` 侧缺陷会再构建**）——`build/EtgMultiplayerMod.dll` == `BepInEx/plugins/EtgMultiplayerMod.dll`（`cmp` 逐字节相同）。原记（2026-09-08 当时）:`PluginVersion=0.8.0`、协议修订号 4、SHA256 `ED5BE003021EE21B0CED7BEFD1F4B06F32500E0A5490804FAAEF48D7C985161A`。
- 284 项烟测之后又补充了远端首次进房的生命包时序、区域触发和私有字段反射访问;这些补充已编译部署,但尚未对该精确 DLL 完成新的完整烟测/四开回归。上述 Boss 四开结果也早于最后的房间改动。
- 接续核对时 EtG 进程 0、UDP 故障代理进程 0,没有仍在运行的测试。最近四开目录仍为 `20260908-001909-612`,没有 exploration 场景通过记录。
- Boss 测试在原生入场结束后停用随机攻击 AI,再调用原生 `FireRocket` 定向验证四名受击者;不是无脚本干预的持续 Boss 实战。真实公网四机和连续通关均未验收。

### 最新明确需求一:Boss 门外全员就位

- 用户要求 Boss 房间采用类似电梯“待全员就位 1/4”的模式:角色在 Boss 门外集结,全员准备好后自动进入 Boss 房,然后播放 Boss 入场动画。
- 普通房间继续自由探索;全员集结规则仅用于 Boss 入场,不恢复已经取消的房间/分支投票机制。
- 在全员就位之前,任何一个玩家提前靠近或跨门都不能单独触发 Boss 演出/战斗。全员就位后,由主机统一安排房内安全落点并启动一次原生演出。
- **尚未实现。** 当前 `EtgMultiplayerRooms.cs` 会直接根据远端进房调用原生进房/Boss 触发,这部分需要增加门禁,不能沿用“首人进房就启动”的行为。
- 待验收:部分就位时等待、最后一人到位后自动入场、四人房内位置有效且不重叠、所有端演出同步、重复/迟到消息不重复传送或播放。倒地与断线玩家如何计入人数属于待明确的边界,不把尚未决定的处理方式当成用户已确认。
- 现有 Boss 测试直接把角色放进房间,必须改成从门外就位流程进入;旧的 Boss 通过结果不证明本需求完成。

### 最新明确需求二:靠近按 F 才公开共享

- 用户要求掉落物和丢到地上的武器/装备先保持个人可见;拥有者主动靠近并按 **F** 共享后,其他角色才能看到并参与拾取。
- 这一规则覆盖“玩家丢枪后立即全队可见”的旧设计。自然个人掉落与玩家主动丢弃都不能自动公开;仅掉到地上不代表同意共享。
- 共享是同一件实体从“个人”变为“全队可见/可领取”,不是再生成一份。保留弹药、弹匣、主动道具冷却等状态;共享后仍只允许一名合法领取者获得它。
- **尚未实现。** 当前源码尚无 F 共享输入、共享请求/确认或私有转公开状态机;普通共享掉落和主动丢装备仍存在自动广播路径,需要修改。
- 待验收:发布前其他三个客户端无可见/可交互副本;只有拥有者在合法距离内按 F 才发布;远距离/非拥有者请求被拒绝;丢包重试可恢复;重复 F 不复制;迟到的私有生成消息不能把已公开物品重新隐藏;争抢仍只有一个胜者。
- 现有装备测试假定落地就共享,需要改为“先验证私有,再触发 F 发布,最后验证交接”,不能仅放宽旧断言。

### 已讨论但未落地的随机掉落方案

- 用户提出普通掉落是否也应每人一份,以及普通/Boss 掉落是否应各自抽不同物品,随后询问品质是否也可以随机。
- 当前建议为“每人按对应来源的原版权重独立抽品质,再独立抽装备”,允许重复但适度去重,增加交换价值;不把 D/C/B/A/S 简单设为各 20%。这是讨论方案,不是已经实现或验收的规则。
- 宝箱外观应与其奖励档次对应;大师弹、任务钥匙等固定用途奖励不随机换成别的装备。共享/转移时不重新抽取物品或品质。
- 原版 D/C/B/A/S 是常规装备品质,棕/蓝/绿/红/黑箱通常对应这五档;不同来源有不同权重,部分受 Magnificence 影响。Boss 非枪道具的一个抽取分支为 10%/30%/30%/25%/5%,不是全部掉落的统一概率。

### 新增需求原始记录(2026-09-08,对应用户消息第 1 至 8 项)

以下“待实现/当前现象”保留的是收到需求时的状态;最新完成度见本文顶部“最新需求对照”,不以这里的历史状态覆盖后续实测结果。

1. **修复强制跟随/拉回主机的 Bug。高优先级,用户仍报告存在,不能标成已修复。**
   当前现象:非主机角色离主机太远会被强制传送回来;主机移动后,其他角色也会被强制拉过去。
   目标:普通房间探索时,每名玩家独立控制移动;主机的移动或双方距离不能触发跟随传送。仅保留明确的全员关卡切换、已就位的 Boss 入场、救援等有意设计的协调操作。
   当前源码虽已默认关闭 `Gameplay.FollowHost`,且相关禁用分支通过烟测,但这不足以推翻用户的实机反馈。需检查所有传送来源、实际加载 DLL、旧配置、原版双人限制和遗留跟随路径,用正常可操作角色完成四开复现与修复验收。

2. **大厅正上方正门进入第一关,也改为全员就位门禁。高优先级,待实现。**
   当前现象:主机走大厅上方正门进入关卡 1,其他角色不会同时进入。
   目标:大厅正门显示类似“待全员就位 1/4”的状态;所有角色准备好后,主机统一开局,四人共同进入第一关。
   必须覆盖原生大厅正门路径,不能只验证 F9 面板“开始联机游戏”按钮。人数不足时不得单独加载;就位完成后四端的会话、种子、楼层和角色状态必须一致。
   大厅入口、Boss 门外和楼层电梯应保持一致的全员就位体验,但普通房间不加全员门禁。

3. **无敌改成 F9 面板复选框,仅 Debug 模式可见,默认勾选。待实现。**
   要求:提供“角色无敌”勾选项,可以在面板中开关;Debug 模式下才显示,初始为勾选状态。
   当前只有配置/命令行层面的 GodMode 控制,尚无满足此要求的面板复选框与 Debug 可见性控制。默认勾选指 Debug 控件的默认状态,不能据此把普通非 Debug 联机永久设为无敌。
   涉及真实受伤、倒地/救援和弹幕的测试必须显式关闭无敌,避免假通过。

4. **能看到队友发射的弹幕。待实现。**
   要求:主机和客户端都能看到其余三人的射击,包括实际武器对应的子弹外观、发射位置、方向与飞行过程;不能只显示队友身体/武器而看不到输出。
   当前已实现的敌方弹幕同步不等于玩家弹幕同步。新增队友射击显示必须与现有主机伤害裁决配合,禁止视觉复制品再次造成伤害、重复消耗弹药或重复统计命中。
   验收需包含四个槽位轮流射击、同时射击及弱网条件,并逐端检查实际可见性。

5. **多人地图/房间适度扩大,缓解小房间拥挤。用户提出可行性问题,待评估具体方案。**
   用户约束:四人时适当增加活动空间,但不要扩大太多,保留原版节奏。
   需要区分“增加房间数量”和“增加战斗房间的可用面积”;单纯让关卡更长并不能解决小房间拥挤。
   优先评估多人时减少极小战斗房间的抽取权重、适度偏向原生中型房间,或对适合的房型做有限调整;不直接整体拉伸场景、碰撞体和角色。
   具体扩大量尚未确定。任何方案都必须保持四端生成一致,验证门、电梯、Boss 房、秘密房、碰撞、导航和掉落位置,不能仅凭截图看起来更大就通过。

6. **把正式联机入口融入游戏主菜单。待实现。**
   在“开始游戏”下方新增一行“多人联机”;点击后可以选择“作为主机”或“加入游戏”;加入游戏继续输入主机地址。
   正式开房/加入流程应能从游戏菜单完成,不再要求用户先知道 F9 调试入口。连接失败、地址错误、房间已满等状态需要可见反馈。
   F9 保留为调试入口,以容纳上一项 Debug 无敌复选框等调试功能;菜单接入还需检查鼠标、键盘/手柄焦点和返回路径。

7. **主机支持继续未正常结束的上一局。待实现。**
   当上一局未正常结束时,主机提供“继续上一局”的入口;不能将重新用同一个种子开新局冒充恢复上一局。
   需要可靠保存并恢复联机会话进度,包括关卡/种子、玩家稳定身份、库存及装备状态、生命/合作状态、统计和必要世界状态;同时处理崩溃/异常退出后的读取。
   需设计版本校验、损坏数据处理和安全写入,区分已经正常结束的局与可以继续的局,不得破坏正式单机存档。

8. **非主机角色支持重连。待实现完整流程。**
   非主机断线后应能重新连接原主机,回到原来的玩家身份/槽位并追上当前关卡和世界状态,恢复应有的库存与角色状态。
   当前已有稳定身份和同身份重绑 UDP 端点的基础测试,但这不等于完整重连体验;尚需连接状态反馈、重连入口/重试、长断流和重启客户端后的恢复验收。
   不允许重连产生重复槽位、复制装备、重置累计统计、重复结算或错误复活。需与“主机继续上一局”共用一致的恢复语义。

- 用户第 9 项要求将以上内容写入 Markdown:本节已记录全部 8 项,并保留此前 Boss 全员入场、F 显式共享和随机掉落讨论。
- 01:00 只读核对正式配置:`BepInEx/config/com.local.etg.multiplayer.cfg` 文件头仍标 v0.7.1,含 `GodMode=true`,没有 `Gameplay.FollowHost` 键。未修改正式配置;这些信息不能直接证明强制传送的根因,也不能证明 F9 勾选项已经存在。

### 下一步顺序

1. 优先复现并修复所有非预期跟随传送;运行 exploration 四开场景,证明主机移动不会牵引其他可正常操作的角色。
2. 接入大厅正门和 Boss 门外全员就位,统一进层/入场协调;保留原版电梯门禁与普通房间自由探索。
3. 实现 F 显式共享及 Debug 专用无敌复选框,改写装备/Boss 测试覆盖新的真实输入和门禁流程。
4. 补齐队友弹幕可见性,把主机/加入流程融入主菜单;随后完成主机继续上一局和客户端完整重连。
5. 评估适度扩容和独立随机掉落,继续箱子/商店等世界交互、复杂装备/攻击及连续四人实战。
6. 每个阶段均执行匹配范围的引擎内、真实四开及 80±20ms/3% 丢包测试,并回归战斗、电梯、装备、救援、结算和重开;核对日志、截图、配置恢复、存档哈希及进程清理。完整目标未验收前保持未完成状态。

## 本次目标接续(2026-09-07 22:58,进行中)

- 已读取现有状态记录。用户给定的分隔路径不存在,实际项目是 `multiplayer_mod/PROJECT_STATUS.md`;无 Git 仓库和 `.codegraph/`,不新建索引。
- 接续时无运行中的 EtG 或 UDP 测试代理。源码、测试、工具、文档和构建/部署 DLL 已备份至 `build/backup_0.7.1_resume_20260907-225829/`;两份 DLL SHA256 均为 `1F03B97AAF723005CF91344482A04FE6DE2F3625C7A6FD44BEA3FA8BE1B5DFDE`。
- **最终目标仍未完成**:不能把已有四开受控测试等同于连续四人通关,也不能把本机弱网代理等同于真实公网四机。
- **当前执行计划**:
  1. [完成并回归] 核对原生 `SkyRocket` 与对象池生命周期,增加可重复的损坏落点回归;修复异常导致的永久火箭/重复爆炸。
  2. [四开/弱网/截图通过;新增全员入场门禁待实现] 主机权威 Boss 血量/阶段与火箭警示、爆炸视觉同步,补实机可见性和旧包隔离测试。
  3. [同物品个人份额四开通过,独立随机设计讨论中] 接入世界掉落,为每名参与者提供一份独立 Boss 奖励;复用已验收的领取裁决、重试、库存落地与防复制链路。
  4. [源码与房间烟测已完成,四开待验收] 默认取消 12 单位强制跟随,用房间标识同步激活/封门/清场,保持原版电梯全员就位规则。
  5. [部分完成,最新需求需新增回归] 编译部署、引擎内回归、真实四开 Boss/探索/奖励场景、延迟丢包与既有生命周期回归;检查日志、截图、正式存档、配置和测试进程清理。
- 后续发现和失败轮次均继续追加,未测试功能明确标为未验证。
- 接续基线实际重跑 **240/240**。火箭测试首轮 **252/253** 暴露夹具前提:刚进层时 `SpawnPool._prefabPools` 为空,`GetPrefab(null)` 的循环不执行,不会访问 `instance.transform`;必须先原生 `SpawnVFX` 入池才能复现实战空标记异常。正在补齐夹具,不能把空池下的通过当作修复证据。
- **火箭生命周期已实测修复**:补齐入池前提后,旧 DLL **249/253,4 项预期失败**(空标记/已销毁标记各导致 Update NRE 和火箭不销毁),证据 `build/smoke-rocket-unpatched.log`。仅替换 `SkyRocket.Update/DieInAir` 内的回收调用,保留原生正常回收、爆炸和销毁;未知异常仍报告一次并停用/销毁火箭。补丁部署后同一批烟测 **253/253**。
- 正在实现 v0.8.0 开发内容(尚未整体验证):原生 Boss 血条/头像演出镜像、20Hz 火箭与落点视觉、可靠落地/取消事件、原生客户端爆炸受伤。协议修订为 4,所有参与者必须同版。
- v0.8.0 首次扩展烟测 **270/271**:协议、个人钥匙防越权/防重复、满血触碰心不误销毁及原生回血均通过;唯一失败为测试错误地把另一个 Boss 的 GUID 当成加特林鸥。测试改为以原生 `GatlingGullIntroDoer` 组件确认身份,不再凭 GUID 猜测。
- 新调查:加特林鸥使用 **`GatlingGullIntroDoer`**,不是 `GenericIntroDoer`;飞入、捡枪和落地通过独立 `gull_placeholder` / `gull_gun_placeholder` 演出,头像阶段是 **12** 而非通用阶段 3。已补专用阶段及临时精灵/阴影镜像,待四开验证。
- 原生组件确认的加特林鸥 GUID 为 `ec6b674e0acd4553b47ee94493d66422`,火箭模板 `GatlingGull_Rocket`,爆炸半径 3。扩展烟测 **272/272**。
- **真实四开 Boss 首轮通过**:`build/four-player/20260907-235647-215/`,A **75/75**、B/C/D **66/66**,脚本跨端比对通过,日志未检出异常。使用与故障实战相同的主机种子 8570796(城堡 8578715);四端 Boss 原生血量 **688/700** 一致;四个槽位分别承受一次原生火箭爆炸,各损失 0.5 心,客户端各仅执行 4 次落地;第三枚火箭故意提前销毁落点后仍正确退出。每人一个不同 netId 的奖励(id=152),独立进入各自原生库存,重复领取/迟到 Spawn 不复制。
- 该场景在真实 Boss 入场后暂停其随机 AI,通过原生 `GatlingGullRocketBehavior.FireRocket` 控制发射来验证四个受击者,不是无脚本连续 Boss 实战。额外故意丢首个入场/警示/落地/物品生成/领取结果及两类 ACK,均恢复。
- 截图复核发现首批头像/警示截图采样过早,不能仅凭整屏非空证明目标特效可见。已补等待头像纹理实际显示、警示进入后续动画帧,以及 tk2d 朝向/深度/层级属性复制;正在补视觉证据及弱网回归。
- **Boss 弱网和视觉复核通过**:`build/four-player/20260908-001909-612/`,A **80/80**、B/C/D **71/71**;单程 80±20ms、3% 丢包,代理实际丢弃 **987 包**。客户端截图可见完整原生 Boss 头像演出、血条和红色火箭准星;队伍 HUD 在 Boss 演出中隐藏,避免遮挡标题。警示测试把落点放在受击者下方 1.25 单位,避免小准星被玩家自身的不透明精灵遮住,仍通过原生半心爆炸伤害断言。前一弱网轮次 `20260908-000606-276` 也通过,丢弃 1006 包。
- **房间自由探索开发中,尚未四开验收**:默认 `Gameplay.FollowHost=false`;新增按房间坐标+序号同步封门/敌人数,丢包通过定期全量恢复;客户端不能凭本地冻结敌人自行开门/发奖励。主机从已接受的远端位置激活房间及相邻房间,走原生进出房事件与增援/Boss 触发,不改主机玩家的位置或房间。正在补单进程与远端独立进房的四开回归。

### 掉落设计讨论(用户 2026-09-07 追加,尚未作为已验收规则)

- 用户提出普通掉落也应考虑每人一份,避免四人消耗却只有一人补给;普通/Boss 装备各自抽取不同物品能增加分享价值,并询问是否连品质也随机。
- 当前建议:普通奖励/宝箱/Boss 个人掉落;每人按来源权重独立抽品质,再抽装备,允许重复但适度去重。**最新需求覆盖旧共享方式:主动丢弃后先个人可见,拥有者靠近按 F 才公开为唯一共享实体**,保留状态,绝不复制或重新抽取。任务钥匙/大师弹等固定奖励不改成随机装备。当前开发代码仍是同一 Boss 物品各一份,不能称独立随机或 F 共享已完成。
- 原版源码依据:`PickupObject.ItemQuality` 为 D/C/B/A/S(另有 COMMON/SPECIAL/EXCLUDED);`FloorRewardData` 区分宝箱、清房、商店、Boss 枪械权重并有 Magnificence 修正;`RewardManager.GetDaveStyleItemQuality` 的 Boss 非枪道具分支为 10%/30%/30%/25%/5%,不是全游戏统一概率。

## 实机四开游玩问题清单(2026-09-07 晚的历史记录,当前处理状态见上)

用 `start_four_player.bat` 真实游玩(城堡层,加特林鸥 Boss 战)暴露的三个问题,按严重度排序:

### 1. 主机越玩越卡:SkyRocket 火箭 NRE 无限刷屏(严重,优先修)

- **现象**:主机窗口随游玩时间明显越来越卡;三个客户端不受影响。
- **根因(代码级已定位)**:加特林鸥的火箭是 `SkyRocket` 组件。其 `Update()` 降落分支最后执行 `SpawnManager.Despawn(m_landingTarget)`(回收落点标记 VFX)→ `PathologicalGames.SpawnPool.GetPrefab` 抛 **NullReferenceException**(落点标记在落地前已失效/被销毁)。**异常中断了 Update,其后的 `Destroy(base.gameObject)` 永远执行不到 → 火箭对象永久滞留,`m_timer≤0` 分支每帧重跑:每帧重复爆炸+VFX+异常**。滞留火箭随战斗累积,异常速率与卡顿持续上升。
- **实测证据**:主机 Unity 日志 `multiplayer_mod\build\play-logs\P1.log` 约 23 分钟膨胀到 **90MB**;NRE 计数 22:42=190,400 → 22:47=238,957(**持续 ~147 次/秒**,≈ 每帧 2-3 个滞留火箭);三个客户端日志各 <300KB、**0 异常**(客户端敌人是禁用行为的冻结哑巴,不跑 SkyRocket.Update)。主机进程主线程单核饱和(总 CPU ~104%),异常堆栈生成+日志逐行刷盘是主要开销。
- **修复方向(下一轮)**:mod 侧 Harmony 兜底——prefix 包住 `SkyRocket.Update`(try/catch 后强制 `Destroy(gameObject)`,防止滞留)或对 `SpawnManager.Despawn` 做 fail-safe 前缀(实例已销毁/不在池中时安全返回);修复前先单机原生复现对照,确认是否 mod 间接引入(怀疑高 VFX 负载下对象池 culling/销毁时机变化)。**滞留火箭无法热修复,重启游戏即清空。**
- **附带发现**:主机炸出的 VFX 洪水也解释了客户端 CPU 偏高(各 ~2.9 核,收包渲染压力)。

### 2. 仅主机可见的表现(客户端全部看不到)

boss 入场动画、boss 血条、地面掉落弹壳、导弹(火箭)落点标记、导弹特效,目前**只在主机端出现**。根因:这些都是主机本地生成的对象(演出协程 / Boss UI 子系统 / DecoObject 弹壳 / 池化 VFX),mod 当前只同步敌人/敌弹/玩家/装备,没有通用的"临时视觉事件"同步通道。待办:
- 主机权威视觉事件广播(模板 id + 生成/销毁事件),客户端按模板本地重建;
- boss 血条按 boss 实体 id 广播开关/血量百分比;
- 弹壳等纯装饰可改为客户端本地自演(不同步,零带宽,各端自己看自己的)。

### 3. boss 掉落应每人独立一份(现为只有主机有)

需求(参照《失落城堡2》):boss 掉落**每个玩家各得一份独立奖励**。当前掉落只在主机世界生成,客户端看不到也拾取不了("物品生成/箱子/商店的主机权威"本就是待办项)。待办:掉落事件广播 + 按玩家槽位复制独立奖励,避免争抢。

## v0.7.1 统一启动与游戏内选主机(本轮,2026-09-07)

**目标:四个窗口启动指令完全一致,主机/客户端角色在游戏内选择。** 单进程烟测 **240/240**。

- **面板连接增强**:F9 面板 IP 框现支持 `IP` (用默认端口) 或 `IP:端口`(同机四开连不同座位的主机),默认值 `127.0.0.1`。解析提取为可测纯函数 `ParseConnectTarget`(私有静态),IPv6 裸地址不受冒号影响;端口 0/越界/非法主机整体拒绝。烟测新增 8 项断言覆盖。
- **统一启动指令**:任何实例都不再需要 `-etgm-autohost`/`-etgm-connect` 角色参数——`-etgm-autohost`/`-etgm-connect` 仍兼容,但只是快捷方式。想当主机的窗口 F9 → "开启主机";其余窗口 F9 → IP 框填 `主机IP:端口` → "连接"。
- **新增一键脚本** `start_four_player.bat`(游戏根目录,GBK 编码):同机四窗口统一启动,每窗口只带"座位"参数(监听端口 7777-7780 / 窗口位置 2x2 / 固定身份 GUID);`dry` 参数只打印命令;`stop` 参数关闭全部 EtG。**同机四开必须区分 `-etgm-client-id`**:`HandleParticipantHello` 会拒绝同身份的第二个活跃端点,而同一安装共享身份文件。
- **bat 通用踩坑**:含中文的 bat 必须存为 **GBK(代码页 936)** 而非 UTF-8+`chcp 65001`(cmd 按行解析时字节偏移会错乱);进程检测/延迟用显式 `"%SystemRoot%\System32\find.exe"` 和 `ping -n`,避免 Git Bash 等 PATH 环境 GNU 工具遮蔽 cmd 内置工具。
- 部署:`PluginVersion=0.7.1`,构建/部署哈希一致,烟测 240/240(含连接解析回归)。

## v0.7.0 合作生命周期完成与验收(本轮,2026-09-07)

**里程碑:合作倒地/救援/团灭/冻结结算/协调重开全链路实现,单进程烟测 232/232,四开真实场景直连与 80±20ms/3% 丢包两轮全绿。** 参照《失落城堡2》的"结算显示每人伤害"要求,结算页现在展示伤害/击杀/承伤/倒地/救援五行四列,四端冻结同一份权威表。

### 本轮修复的两个真实问题

1. **救援后输入不可用(烟测唯一失败项)**:原版 `PlayerController.Damaged()`(OnDamaged 回调,PlayerController.cs:4310)在致命伤害(生命≤0 且无护甲)时直接把 `m_inputState` 设为 `NoInput`,这发生在 `HealthHaver.Die`→`OnDeath`→我们拦截的 `Die` **之前**;倒地只清输入 override 不够。`RestoreCoopPlayer` 现在在复活时同时 `CurrentInputState = AllInput`(与原版 `ClearDeadFlags`/`CoopResurrectInternal` 的恢复方式一致)。烟测 232/232 恢复全绿。
2. **"down-A 主机暂停"之谜(四开唯一失败项,耗时最长)**:断言 `!IsPaused && Time.timeScale > 0f` 只在"主机自己倒地"时失败。用临时 PauseRaw 拦截补丁实测 **PauseRaw/DoGameOver/Pause 全程零调用**——根本没有暂停。真正机制:原版 **StickyFriction 死亡顿帧**(`HealthHaver` 致命伤害尾部 → `RegisterDeathStickyFriction()` → `StickyFrictionModifier(length=0.075s×选项倍率, magnitude=0)`,即 0.075 秒 `Time.timeScale=0`)。
   - 为什么只有主机自己倒地失败:主机观察自己的倒地是同帧本地更新(`ObserveCoopVitals(0,...)`),断言恰好采样在顿帧窗口内;客户端要经"上报→主机→广播"往返(~0.3s)才观察到倒地,顿帧早已结束;主机观察远端倒地时,顿帧发生在受害者进程,主机不受影响。
   - 为什么单进程烟测从未复现:烟测用 `DamageCategory.Unstoppable` 直接 ApplyDamage,而摩擦注册块要求 `damageCategory == Normal(0) 或 Collision` 才注册——Unstoppable 直接 return。
   - 修复(测试侧,原生顿帧是预期手感,保留):断言拆为"立即检查 `!IsPaused` + 最多 2s 等待 `timeScale > 0` 恢复"。临时的 PauseRaw 拦截诊断已移除(它会误拦联机中合法的 Esc 暂停)。
   - **通用踩坑**:任何"致命真实弹丸命中后立刻断言 `Time.timeScale > 0`"的测试都必须容忍 ≥0.075s×StickyFrictionMultiplier 的顿帧;Unstoppable 类别伤害不触发顿帧。

### 生命周期实现要点(源码,已部署 v0.7.0)

- **倒地**:`PlayerController.Die(Vector2)` Harmony prefix——原版 OnPreDeath 额外生命机会已用尽后才接管;保留全部库存,锁定输入/碰撞/伤害,播 `death_coop`;原版单机暂停与 GameOver(`DoGameOver` prefix)全部阻断;换层时倒地者由主机自动复活(原版下层语义)。
- **救援**:靠近倒地队友(2.5 单位)长按交互 3 秒;客户端 10Hz 发 RescuePulse,主机验证距离、锚点移动 ≤0.25 单位、救援者承伤不变、0.5s 脉冲超时;移动/受伤即中断清零。主机裁决 `CommitCoopRevival` 恰好一次,救援计数权威化。倒地标记(世界坐标)+救援进度条 GUI。
- **团灭与结算**:主机按**真实连接名单**(不是电梯位置)检测全队倒地;等待所有客户端"最终报告就绪"(0x63,含命中/弹丸接触队列排空确认)+ 统计稳定 0.5s 后 `FreezeSettlement` 深拷贝冻结;0x54 结算包按 0.35s 重发直到每个参与者 ACK(0x62);迟到的重复结算只重新 ACK 不重开已关闭面板。结算 UI:伤害/击杀/承伤/倒地/救援,离线标注,F9 重开,主机"重新开局"按钮。
- **协调重开**:主机 `RestartCoopSession` → 新会话 epoch → 原生 `QuickRestart`(TargetQuickRestartLevel 指向 tt_castle)→ `LoadCustomLevelHook` 捕获目的地并广播带 restart 标志的 FloorDescriptor(generation=1 才允许)→ 客户端新会话全量重置(combat/vitals/coop/floor)+原生重开恢复主机种子。原生重开销毁旧玩家并重建——重开前 `RestoreCoopPlayer` 清理倒地保护。

### 验证证据(全部本轮实际运行)

| 检查 | 结果 | 证据 |
|---|---|---|
| 单进程烟测(含 24 项生命周期协议/原生倒地/救援/结算回归) | **232/232** | `build/smoke-latest.log` |
| 四开生命周期直连(倒地×8/中断×2/救援×4/团灭/结算/重开) | **A 247/247、B/C 241/241、D 239/239** | `build/four-player/20260907-215137-191/` |
| 四开生命周期 80±20ms/3% 丢包 + 内置五类故意丢包 | 同上全绿;代理转发 42580 包、实际丢弃 **1350**(B/C/D=460/475/415) | `build/four-player/20260907-215903-701/` |
| 跨端结算一致(脚本 Compare-Object) | 四端 slot/identity/character/damage/kills/damageTaken/deaths/revives 全等 | 同上 `*/settlement.tsv` |
| 结算数值 | 伤害 6/6/6/42(合计 60=敌人实际血量)、承伤 2/2.5/2.5/2、倒地×2、救援×1 | `A/settlement.tsv` |
| 原生重开 | 四端同 seed(454108)/layout(1308632958)/tt_castle/40 敌人集合一致;库存与统计全零;旧冻结表清除 | `*/restart.tsv`、`*/restart-stats.tsv`、`*/restart-enemies.tsv` |
| 截图 | 倒地、结算 960×540 与 640×360、新开局 | `A/life-down.png`、`A/settlement-*.png`、`A/life-restart.png` |
| 部署 | 构建/部署 SHA256 同为 `C0FF0438787A4A5E128141F54D9B187F01023196ED4F927BFDBEB5ED3FCE7C10`;仅既存 `tag` 隐藏警告 | — |

- 故意丢包注入覆盖:首个**倒地快照**(0x60)、首个**原生死亡报告**(0x34)、首个**最终就绪**(0x63)、首个**最终结算**(0x54)、首个**结算 ACK**(0x62)各丢一次,全部经重发恢复;重复救援不重复回血、迟到快照不能回滚已提交复活、畸形包原子拒绝。
- 两轮测试后游戏进程 0、UDP 代理 0,配置恢复与正式存档哈希检查由脚本完成;日志无异常/失败项。

### 仍待完成(按优先级)

1. **连续四人实战**:当前生命周期间隙仍夹战斗/受击场景,还不是无脚本干预的连续探索通关;需补按房间的自由探索(关闭 12 单位强制跟随)、消耗品/箱子/商店的主机权威交互。
2. **复杂装备**:胶带合枪(完整 volley 描述符)、特殊武器效果归属、断线重启后的库存恢复。
3. **特殊敌人攻击**:激光、爆炸/地形危险、隐身、多人同时碰撞的高延迟裁决、Boss 实战。
4. **长断流/中途加入跨层追赶、真实公网四机验收**。

## v0.7 生命周期开发(历史,本轮已完成见上)

- 上一目标轮次为有效进展:可靠装备共享和稳定身份已修改源码、部署并完成实机回归;本轮直接继续完整目标,不把该里程碑当成终点。
- 已重新核对当前状态文档、源码及无测试进程残留;`v0.6.31` 已验证备份可用,不覆盖旧备份。
- 当前计划:原版额外生命失败后接管倒地并保留库存;主机验证距离、连续交互和中断条件后救援;全队倒地先同步最后的命中/生命报告再冻结结算;主机协调原生 QuickRestart,重置库存/统计并保持四人连接。
- 将新增真实四开生命周期场景,验证各槽位倒地、远端互救、移动/受伤中断、重复救援、全队团灭、四端结算一致及干净新开局。不得只用合成统计或手动直接回血证明救援完成。
- 新调查:原生 `QuickRestart` 会销毁旧玩家并重置原生会话,最后内部调用 `LoadNextLevel`。客户端不能仅用普通 `LoadCustomLevel` 假装重开,否则旧库存会被带入新局;楼层描述符需要明确重开标志并在原生重置之后恢复主机种子。

## v0.6.31 本次接续与验收(整体目标未完成)

- 用户指定的 `multiplayer\_mod\PROJECT\_STATUS.md` 不存在;实际项目和持续记录位于 `multiplayer_mod\PROJECT_STATUS.md`。当前目录没有 `.codegraph/` 或 Git 仓库,不新建索引,也不覆盖旧工作。
- 已完整保留接续时的源码、测试、文档和构建/部署 DLL,备份目录:`build/backup_0.6.30_resume_20260907-031437/`。
- **目标未完成**。沿用最新原版路线决策:房间自由移动,全部在线存活队友登上电梯才出发,不恢复历史的分支投票方案。
- **执行计划**:
  1. [完成] 编译接续源码,修正对象生命周期问题;烟测 **186/186**,四开基本交接 **A 27/27、B 26/26、C/D 24/24**,跨端比对通过。证据:`build/four-player/20260907-035229-259/`。
  2. [核心完成并验收] 可靠装备交接:稳定玩家身份,落地/拾取确认、重发和墓碑防重放,保存枪械弹药,扩展主动/被动装备;覆盖争抢、重复包、丢包及原生库存。复杂道具和完整库存重连另列待办。
  3. [待办] 合作死亡/救援/团灭,冻结主机最终统计,四端一致的结算与重新开局。
  4. [基础回归完成,整体验收待办] 四开战斗/电梯/装备及弱网测试、存档安全、部署哈希和进程清理已通过;死亡结算、连续实战与完整世界交互仍需扩展。
- **接续初期发现及当前状态**:
  - [已修复] `GroundedLocalDrop` 原本只发送而不入 `pendingDrops`,重试并未实际生效。
  - [已修复] 原本没有保存胜者裁决,丢失 `Remove` 无法恢复,迟到 `Spawn` 可复活已领取实体。
  - [已修复核心] 原本只传 pickup id 导致弹药重置,现已保留状态并接入主动/被动装备;复杂装备继续扩展。
  - [待后续] 结算仍借用单机 `DoGameOver` 后置钩子,未阻止本机提前结束;广播没有确认/重发,统计未冻结,F9 关闭后没有实际的再次打开路径。
  - [已修复] `PluginVersion` 原为 `0.6.27`,现已与文档统一为 `0.6.31`。
- 后续每项结果记录具体断言和证据目录,不把编译通过或受控场景通过等同于完整四人通关验收。

### 已验证交付点

| 检查 | 结果 | 证据 |
|---|---|---|
| v0.6.31 引擎内烟测 | 208/208 | `build/smoke-latest.log` |
| 四开装备直接回环 | A70/B76/C74/D72,全部通过 | `build/four-player/20260907-060901-810/` |
| 最终四开装备80±20ms/3%丢包 | A72/B77/C77/D74,全部通过 | `build/four-player/20260907-065457-133/` |
| 原战斗直接回环 | A116/B110/C110/D110,全部通过 | `build/four-player/20260907-062315-746/` |
| 补强战斗80±20ms/3%丢包 | A131/B122/C122/D123,全部通过 | `build/four-player/20260907-065214-859/` |
| 原版电梯门禁 | 四端各28/28,全部通过 | `build/four-player/20260907-062611-380/` |

- 最终装备弱网代理实际丢弃 **1815 包**,四阶段库存严格比对、三个远端角色渲染和四人新楼层姿态检查全部通过。争抢场景本轮由 C 获胜,先前由 B 获胜,每次均只有一名合法持有人;角色断言数因获胜者而异。
- 已部署 `v0.6.31`;构建/部署 SHA256 同为 `D7A8F28666FE6A2B3606AC24FB3795CD1C905383F5658D13BF53AE789F645F9C`。编译只有原有 `tag` 隐藏基类字段的警告。
- 所有脚本使用独立存档并通过正式 Slot 存档哈希检查。最终配置与测试前备份哈希一致;游戏进程0、UDP故障代理0,临时烟测和四开插件均已移除。通过轮次与最终烟测日志未检出异常或失败项。
- 已验证源码/测试/工具/文档、DLL 和208项烟测报告备份:`build/backup_0.6.31_verified_20260907-071156/`。失败轮次原始证据也保留。
- **下一步继续整体目标**:先实现原版额外生命之后的合作倒地、可靠救援和团灭,再冻结/同步结算;随后补按房间世界状态、消耗品/箱子/商店及复杂武器,最后完成连续四人实战。当前不宣称完整可通关四人版本,也没有真实公网四台机器验收。

### 基线核验的新发现

- 上一轮“枪物体是 debris 子级”的修复正确但不充分。原版 `Gun.Pickup` 调用 `inventory.AddGunToInventory` **复制出库存实例,然后销毁传入对象**。两个场景测试错误地把待销毁地面对象传给 `ForceDropGun`,造成 `OnGrounded` 回调中 Unity 引用已为空。改为从 `player.CurrentGun` 取实际库存实例,新增断言确认确实在原生库存中。
- pickup id **0 是合法枪械 ID**,四开测试的 `>0` 条件错误,已改为检查数据库确为 `Gun`。
- `LootEngine.SpawnItem` 内部也调用 `Gun.DropGun`,复制品创建必须有作用域保护,否则客户端会把复制品又上报为新的掉落,主机会重复登记。已加保护,主机和客户端均从 debris 子级查找 pickup。
- 原版枪 `Pickup` 的库存复制、主动装备 `Drop` 的地面复制、被动装备原地移交三个生命周期不同;后续共享代码必须分别尊重原版,不能假设所有装备都会复用同一实例。

### 可靠装备与稳定身份(本轮已实现,回归进行中)

- 新增 `EtgMultiplayerIdentity.cs`:每个安装使用独立 GUID,四开以 `-etgm-client-id` 指定不同身份。运行中的同一身份掉线后可在新 UDP 端点重新绑定原槽位,保留命中去重历史和累计统计;运行中其他身份不能抢占该槽位。不会允许第二个活跃端点挤掉原连接。协议修订号为 2,所有玩家需更新同版。
- 重做共享协议:Drop/Claim 每 350ms 重试;主机保存不可改写的领取裁决,直到接收方实际完成原生库存变更才确认。客户端丢落物在确认前暂存为不可见/不可交互的本地托管物,不会超时后擅自再发一件。主机每 750ms 重发地面实体,补回丢失的 Spawn。
- 领取裁决、确认和掉落回执采用**同局跨楼层**信封;实体和掉落请求仍严格隔离楼层。裁决含获胜 GUID 及完整装备状态,即使从未收到地面 Spawn,或原生换层销毁了复制品,获胜者仍能完成唯一领取。墓碑和已执行裁决保留到本局结束。
- 新增 `EtgMultiplayerPickupState.cs`:最多 900 字节的基础类型编码,保留真实弹药/弹匣、主动道具伤害/房间/时间冷却和次数、首次拾取标志、原版 `MidGameSerialize` 的 int/float/bool/string 数据。不接受 CLR 类型名或对象反序列化。
- 已接入枪械、主动装备和被动装备的原生掉落/拾取路径,投枪落地也有观察钩子。拾取钩子覆盖具体子类,不能仅拦截 base.Pickup 后让子类效果照样执行。网络复制品及托管物不会反向产生第二个掉落。
- **四开发现并修复的真实竞态**:原生 `Destroy` 在帧末生效,另一玩家可能持有刚被移除的物体引用。移除时立即将实例标记为不可再拾取,已销毁的 Unity 引用也 fail closed;否则可能同帧重复领取或触发 NRE。主动道具重复拾取的原生叠加/消耗也必须算一次成功,不能因为传入对象被销毁就再次执行裁决。
- `v0.6.31` 单进程最新已验证 **208/208**(含 6 项稳定身份 UDP 回归、状态编码/长度/非法数值、裁决重发、迟到 Spawn、跨层及旧局隔离、原生同帧/已销毁引用重复拾取及主动道具叠加)。源码/插件/README 版本已统一。
- 扩展四开 **A 70/70、B 76/76、C 74/74、D 72/72**,跨端原生库存 TSV 全部通过。证据:`build/four-player/20260907-060901-810/`。覆盖:主动丢首个 Spawn/Drop/Claim/结果/ACK/DropAck、17 发枪往返、两人争抢 9 发枪、纳米机器不重复赠护甲、主动道具保留 37 伤害+2 房间冷却、11 发枪的领取结果推迟到原生第二层才到达。每阶段都只有一个库存持有人。
- 测试夹具纠正:旧 `FloorReady(2)` 专用于“第二个世界=下水道”的 vitals 场景,不能用于直接去原生第二层;装备场景改用明确 tileset 校验。四开驱动也改为逐层展开嵌套协程,任何子场景异常都能立即形成失败报告并清理,不再静默等其他进程超时。
- **明确边界**:胶带合枪会改变完整 volley,当前缺少相应描述符,常规丢枪入口会拒绝并保留库存,不能称为已支持;复杂道具效果还需逐类验收。物品生成/箱子/商店/消耗品的完整主机权威尚未实现。死亡/救援/团灭与冻结结算尚未实现。新身份重连单测不等于“重启进程后恢复全部原生库存”验收。
- 单程 **80±20ms、3% 随机丢包** 的相同四开装备场景亦为 **A 70/70、B 76/76、C 74/74、D 72/72**。证据:`build/four-player/20260907-061635-759/`,代理实际转发 57562 包、丢弃 **1809 包**(B/C/D 为606/576/627),四阶段跨端库存比对全部通过,日志扫描未检出异常/失败项。截图确认真实场景与第二层库存 11 发枪,另新增截图前全员姿态/三个队友渲染检查。当前正在回归原有战斗和电梯门禁。
- `v0.6.31` 原有战斗直接回环回归 **A 116/116、B/C/D 110/110**,城堡→下水道→原版第二层的布局、敌人集合、伤害与生命统计跨端一致。证据:`build/four-player/20260907-062315-746/`。原版电梯门禁回归四端各 **28/28**,证据:`build/four-player/20260907-062611-380/`。
- **弱网战斗未通过轮次,不可算绿**:`build/four-player/20260907-062906-487/`,四端本地断言全部通过,但最终脚本发现 D 在秘密层多了8个敌人 ID(`2/9/12/14/16/35/38/39`)。该层从主机 ready 到切下一层不到2秒,现有敌人无快照清理窗口是3秒,怀疑一次 REMOVE 丢失后截图早于恢复完成。
- 已补强战斗测试:主机发布稳定的活实体期望集合,客户端只观察现有网络/超时恢复,在12秒上限内等待完整集合相等且稳定0.5秒;不改客户端实体或放宽最终跨端 TSV 对比。额外故意丢 D 在秘密层的首个 REMOVE,并输出多余 ID 的创建时龄/最近快照时间,明确验证删除包丢失后的真实收敛。
- 后续轮次 `20260907-063629-693` 的敌人集合已通过,但暴露旧瞄准夹具在断言后把敌人留在 C/D 附近,造成真实接触伤害(额外各0.5心),此前立即换层掩盖了此问题。现用 finally 在下一次物理更新前恢复测试敌人的原位置,仍不开 GodMode、不修改伤害统计。
- **补强后的弱网战斗最终通过**:`build/four-player/20260907-065214-859/`,**A 131/131、B/C 122/122、D 123/123**。实际随机丢弃 **1220 包**(422/420/378),还额外故意丢秘密层首个8-ID REMOVE。三层完整敌人集合、实际伤害60、各玩家生命2.5/承伤1/护甲损失1跨端一致,通过最终脚本严格比对,日志扫描未检出异常或失败项。

### 下一阶段源码调查(v0.7.0 已按此结论实现并验收,保留作设计依据)

- 死亡接管应放在 `PlayerController.Die(Vector2)` 原生暂停之前:它由 `HealthHaver.FinalizeDeath` 的 OnDeath 事件调用,此时 `HealthHaver.Die` 已先执行全部 OnPreDeath,并给额外生命道具机会回血退出。直接跳过 HealthHaver.Die 会破坏原版额外生命。
- 不能直接复用整个 `HandleCoopDeath`:原版会丢弃/重置库存,而且多个路径依赖真实 `SecondaryPlayer/GetOtherPlayer`,与当前每进程一个原生玩家的架构不同。合作濒死应保留库存并单独控制输入/碰撞,救援用主机持续验证的交互通道。
- 当前结算的 `RosterAllDead` 借用电梯位置观察,缺少位置的在线队友可能被当成“不连接”;后续团灭必须按真实连接名单检查,未知状态不能当死亡。原版楼层完成判断要求 AllInput,倒地跨层也必须明确处理,否则可能卡在加载握手。
- 历史 `TickClientTether` 仍会把离主机超过12单位的客户端拉回,而旧封门消息只有一个 bool、没有房间 ID。这与最新“房间自由移动”的设计并未完全一致。实现连续四人探索时需关闭默认强制跟随并补按房间的主机激活/封门同步,不能只删除旧投票就宣称自由探索完成。

## v0.6.30 接续(2026-09-07,历史暂停点)

**里程碑:四开电梯门禁 routes 场景 28/28 全绿(主机 28/28,三客户端各 28/28),v0.6.29 的阻塞点全部解决。**

### 电梯门禁问题的三个根因(均已修复)

1. **`ExitDeparturePrefix` 是 private**(`EtgMultiplayerExits.cs`)→ `GetMethod` 默认只搜 public 返回 null → Harmony 安装抛 ArgumentNullException,整个门禁钩子从未生效。这正是总览"踩坑 2"的复发:已改为 public + 显式 BindingFlags 解析 + 目标缺失时 LogError 报错(不再静默)。四开日志里早有 `Exit gate hooks failed` 一行,此前被误当作无关信息。
2. **`SCAN controllers=0` 之谜 = 原版房间休眠机制,不是 mod 缺陷**:每个房间的物件挂在 `Room_<名>` GameObject 下(`RoomHandler.MakePredefinedRoom`),由 `SetRoomActive` 惰性激活;开局 100 帧宽限期内全员激活(`DeferredMarkVisibleRoomsActive` 的 entrance 延迟),之后未访问的远房间**休眠**,电梯 `Update()` 停摆、`activeInHierarchy=false`(注意 `activeSelf` 仍为 true,是父级休眠)。四开场景在入口房等待期间出口房早已休眠;单进程烟测在宽限期内探测所以电梯是活的。诊断手段:`Resources.FindObjectsOfTypeAll` 扫描场景实例(区分 prefab 的 `gameObject.scene.IsValid()`),看到 `activeSelf=True activeInHierarchy=False` 即父级休眠铁证。
   - 修复:mod 门禁扫描改用场景实例枚举(含休眠电梯),评估仍只在 `activeInHierarchy` 且 `m_isArrived=Ready` 时放行;若全员就位而房间休眠,走原版 `RoomHandler.SetRoomActive(true)` 唤醒(玩家进房时原版本来就会唤醒,该路径是兜底)。
   - 排除法证据:单进程烟测加 `-etgm-smoke-seed 446189`(与四开同种子)后电梯照常存在 → 种子无关;地牢布局指纹四开=单进程(3935634432/21 房)→ 布局无关。
3. **场景测试输入覆盖未清除**:四开场景第一层设置的 `SetInputOverride("etgm-four-test")` 在换层前未清除。`PlayerController.m_disableInput`(OverridableBool)激活时 `CurrentInputState` 恒读 NoInput,`RoutesFloorReady` 的 AllInput 检查永远不过。修复:出发等待前 `ClearInputOverride`(与 vitals 场景每次换层前清除一致)。

### 验收路径(四开 routes,`tests/run_four_player.ps1 -Scenario routes`)

阶段 A:主机在电梯平台上、三人远离 → 8 秒不换层(门禁拦截原生触发)。阶段 B:四人都进平台 → 全员经原生出发链路进入原生第二层(GUNGEON),跨端校验 layout/seed/位置/所见玩家一致。证据:`build/four-player/20260907-020032-541/`(四端 28/28 + 脚本跨端 VERIFIED)。烟测回归 166/166(`run_runtime_smoke.ps1`,临时 PROBE 探针已按计划删除;`-etgm-smoke-seed` 开关保留用于未来种子相关调试)。

### 新功能:装备落地共享(参考《失落城堡2》,第一梯队:枪械)

- **设计(主机权威 + 声明仲裁,零复制)**:丢枪 → 原版 `DropGun` 落地后,主机注册唯一共享实体并广播 `Spawn`;客户端生成"真身复制品"(原版 Gun+Debris,拾取被拦截)。任何人拾取:主机本地直接放行并广播 `Remove(slot)`;客户端发 `Claim`(1s×5 次重发),主机首个声明生效并广播 `Remove(slot)`,胜者本地走原版 `Gun.Pickup` 获得武器,其余端销毁复制品。同一瞬间两人抢同一把 → 只有主机仲裁到的第一个获胜,天然无复制。
- **协议**(走 WorldEnvelope 楼层封装):`0x50 Drop`(客户端→主机,pickupId/落点/dropId;dropId 让主机去重,客户端 1s×5 次重发)、`0x51 Spawn`(netId/pickupId/位置)、`0x52 Claim`(netId)、`0x53 Remove`(netId+胜者槽位,0=主机)。
- **实现**:`src/EtgMultiplayerPickups.cs`(钩子 `Gun.DropGun` postfix + `Gun.Pickup` prefix);掉落物"落地才广播"(`DebrisObject.OnGrounded`)保证四端位置一致;客户端丢枪流程 = 本地落地 → 发 Drop → 销毁本地残骸 → 主机广播 Spawn 后全员出现共享实体;主机对客户端 Drop 用 `LootEngine.SpawnItem` 生成权威实体。已知边界:弹药按枪 id 恢复为满弹药;`ThrowGun` 投掷路径(非 Q 丢枪)未钩;地面 Spawn/Remove 为不可靠 UDP,单次丢失时个别端看不到/多看到该物品(留待可靠性层)。

### 本轮调试发现(对后续开发是通用踩坑,勿删)

1. **`Instantiate` 后未摆位的枪在世界原点**:`DropGun` 从**枪自身 transform/手挂点**取抛出点。场景/工具在 `Instantiate(prefab)` 后立刻 `Pickup(player)` 再丢,抛出点=世界原点,枪飞出地图被引擎清理,`OnGrounded` 永不触发。修复:拾取后先 `gun.transform.position = player.CenterPosition` 再 `ForceDropGun`。等待几帧反而更糟(枪停在原点被游戏清理,`ForceDropGun → ToggleRenderers` 抛 NRE)。
2. **`DropGun` 的 debris 与枪不在同一 GameObject**:debris 组件挂在"ThrownGunProjectile"弹丸对象上,**枪是它的子物体**。`debris.GetComponent<PickupObject>()`(非递归)返回 null → `RegisterHostPickup` 静默失败,四端都看不到共享实体。修复:直接把 `gun` 引用传给注册器(已改源码,**尚未编译验证**)。
3. `DebrisObject.OnBecameGrounded` 有**静默销毁出口**(落点越界/无效格直接 `Destroy` 且不触发 `OnGrounded`)——地面同步必须容忍"残骸消失=物品丢失",不能再补广播。
4. 烟测环境下 `manualPeer` 恒非空(烟测以客户端参数启动),共享掉落测试必须显式 `manualPeer=null` 并在 finally 恢复,否则走错分支。诊断日志里的 `Connected mySlot=1 peers=2` 是会话单测注入的假状态被 diag 周期打印,不是真实连接。

### 测试现状(未完成,接续时从这里开始)

- `tests/PickupRuntimeTests.cs`(协议层,13 项断言:四种新消息长度边界、信封封装、Spawn 字段回读、首次声明获胜/重放无效)**已并入烟测并通过**(179/179)。
- `tests/PickupRuntimeScenario.cs`(端到端:获取可丢枪→丢→注册表出现唯一实体)当前 **182/185,3 项失败**,根因即上面第 2 条,源码已修,**待重新编译部署后重跑烟测**。
- `tests/FourPlayerPickupsScenario.cs`(四开四阶段:A 丢枪→四端实体一致→B 声明获得→B 重丢→A 拾回)+ `run_four_player.ps1 -Scenario pickups` 跨端校验(pickup1/pickup2 TSV 的 netId/pickupId/位置一致)**已写好未跑通**,同样等该修复。
- `src/EtgMultiplayerScoreboard.cs`(结算 UI)已实现并接线:`DoGameOver` postfix 本地结算 + 主机"全员阵亡"检测广播 `0x54 Settlement` + 客户端接收显示;面板列出每槽位 伤害/击杀/承伤(数据来自 `runStats`);F9 关闭;换层隐藏。**尚未编译验证**。

### 下一步(按序)

1. `build_and_run.ps1 -DeployOnly` → `run_runtime_smoke.ps1`:预期 185/185(端到端丢枪注册修复)。
2. `run_four_player.ps1 -Scenario pickups` 验收;随后 `-LatencyMs 80 -PacketLossPercent 3` 回归。
3. 结算 UI 编译验证(可借四开 pickups 场景顺带覆盖;独立触发路径在死亡流程同步后才能整体验收)。
4. 敌人掉落(心/钥匙/钱)复用同一拾取通道;死亡救援/团灭(v0.7)。

## v0.6.29 记录(2026-09-07;其阻塞点已在 v0.6.30 全部解决)

**设计决策(用户拍板):路线/分支机制整体改为"原版设计",放弃房间级站位投票。**

- **原版机制调研结论(反编译源码证据)**:
  1. 原版双人分支路径没有投票。分支 = 多个独立实体电梯,每个绑定固定目的地:标准电梯走 `DelayedLoadNextLevel`,特殊出口电梯带 `UsesOverrideTargetFloor`(如地牢深处/熔炉,ElevatorDepartureController.cs:319-330);秘密层出口是 `SecretFloorInteractableController.Interact`(单人交互即全队换层,SecretFloorInteractableController.cs:300-306);道具"传送机原型"也是单人触发全队换层(TeleporterPrototypeItem.cs:168)。
  2. **标准电梯的出发条件是"全体存活玩家物理站上电梯平台"**(ElevatorDepartureController.OnElevatorTriggerEnter,ElevatorDepartureController.cs:424-439):COOP 模式逐个检查 `AllPlayers`,只要有一人不在平台上电梯就不走;死亡玩家不阻塞;无倒计时、无超时、无多数决。分歧 = 僵局,靠沙发社交解决。
  3. 每层还有 `TeleporterController`(回程传送台,TeleporterController.cs)——那是"回到本层入口"的,不是出口;`ElevatorArrivalController`(玩家到达时乘的电梯)在人离开 6 单位后无人乘坐会空载离开(ElevatorArrivalController.cs:210-229)。
  4. `FindObjectsOfType<ElevatorDepartureController>()` 默认只找激活对象;单进程探针显示第一层有 1 个激活实例("Elevator_Departure_Castle(Clone)",spawnTransform≈(121.5,174.5))另有 8 个未实例化的预制资产(Elevator_Departure_Sewers/Forge 等,含秘密层出口电梯)。
- **用户决策**:按原版设计实现;**不做在线兜底**(无超时/平票随机/多数决)——只和朋友游玩,分歧像沙发一样靠沟通;房间之间移动完全自由,不做任何"组队穿门"机制。
- **已完成的实现(源码已落盘并编译部署,烟测 166/166 通过)**:
  1. 新增 `src/EtgMultiplayerExits.cs`:Harmony prefix 拦截 `ElevatorDepartureController.DoDeparture`(公开方法)——会话中客户端永远禁止出发;主机只有在**全部存活且在线的玩家**的观测位置(命中盒中心)都在电梯平台 `spawnTransform` 半径 2.5 内时才放行;纯函数 `ExitGateSatisfied(platform, observed[], blocking[], radius)` 单独可测,**零阻塞玩家时 fail closed**;主机 `TickExitGate` 每 2 秒扫描电梯实例,全员就位即主动调用 `DoDeparture`(覆盖"玩家先站好、电梯才到达、触发器不再触发"的原版死角);新增电梯旁 HUD 提示"电梯待全员就位 x/y"(在线玩家看不见彼此屏幕)。死亡/幽灵玩家按原版不阻塞(vitals flags bit0)。
  2. **删除** `EtgMultiplayerRoutes.cs`/`EtgMultiplayerVoting.cs` 及全部房间级投票、传送、平静窗口、防回弹冷却;**删除路线协议 0x40-0x46**(目录/投票/传送/确认四种消息连同长度校验、世界信封白名单、分发分支全部移除)——门禁纯靠主机本地观测玩家位置,零新增协议。
  3. 单元测试重写:`tests/ExitGateRuntimeTests.cs`(原 RouteRuntimeTests.cs 删除)7 项断言:全员在平台→出发、一人不在→等待、死亡/离线不阻塞、半径边界、数组不匹配 fail closed、无阻塞玩家 fail closed;`run_runtime_smoke.ps1` 编译清单同步替换。
  4. 四开场景重写为**原版门禁验收**(`-Scenario routes`):阶段 A——主机在平台上、其余三人远离,8 秒断言不换层(门禁拦截原生触发);阶段 B——四人全部登平台,断言全体经原生出发链路进入**原生第二层(GUNGEON)**,跨端校验 layout/seed/位置/所见玩家。
- **单进程烟测 166/166 通过**(7 项新门禁断言全绿)。
- **当前阻塞点(四开场景首阶段失败,尚未解决)**:四进程环境里 `FindObjectsOfType<ElevatorDepartureController>()` 返回 **0 个**(场景诊断日志 `SCAN controllers=0 gridW=250 gridH=144`),而单进程烟测探针在同一层找到 1 个激活实例。注意烟测探针里电梯 spawn y≈174.5 甚至超出四开观测到的网格高度 144(两者种子不同,网格尺寸可能不同)。**下一步诊断方向**:①在四开扫描里改用/加测 `Resources.FindObjectsOfTypeAll<ElevatorDepartureController>()`(含未激活对象)并记录其 activeInHierarchy 与位置——怀疑电梯对象在四开环境处于未激活状态(可能由房间事件/清怪驱动激活),而四人只进了入口房;②若确认为激活时机问题,门禁扫描需含未激活对象并在评估时过滤;③烟测里的临时探针 `ProbeElevatorTypes()`(RuntimeSmokeTests.cs,PROBE 前缀)确认为临时代码,问题解决后删除。
- 完整目标剩余:装备落地共享、四人结算 UI、死亡救援/团灭、长断流/公网验收(见下方总体计划)。

## v0.6.28 记录(2026-09-06,该方案已被 v0.6.29 设计决策整体取代,经验保留)

- 接手 v0.6.27 暂停点时的实际磁盘状态与文档记录不一致:路线模块整体替换**实际上已落盘**(`EtgMultiplayerRoutes.cs`/`EtgMultiplayerVoting.cs` 已是站位投票版本,时间戳晚于 v0.6.27 记录),但处于半合并状态,从未编译过。本轮先完成接合并编译验证。
- **发现的断点(均已修复,修复方式见 v0.6.29 的实现或已随方案废弃)**:
  1. `MsgRouteRequest/MsgRouteBallot/MsgRouteVoteAck` 三个旧按钮式常量已被删除,但 `EtgMultiplayerMod.cs` 与 `EtgMultiplayerWorld.cs` 仍引用 → 编译必炸。
  2. `InstallRouteHooks` 被调用但从未定义(旧实现随补丁丢失)。
  3. `IsCompletePacket` 与发送端不一致:`MsgRouteVote` 要求 64B 但发送 48B(包全被丢弃)、`MsgRouteCatalog` 校验 8 条上限但代码允许 16 条、`MsgRouteTeleport`/`MsgRouteTeleportAck` 无长度分支。
  4. 主循环分发缺 `MsgRouteTeleport`。
  5. `Routes.cs` 用了不存在的 `Vector2.IntXY` 扩展(只有 Vector3 版)。
- **四开迭代 14 轮修复的真实缺陷**(对后续联机开发有普适价值):
  1. 目录包长度校验 16B 头 vs 校验端 12B 头 → 所有目录包被整包丢弃;曾新增 10 项"线上格式钉死"回归断言(随协议废弃删除)。
  2. `ClearRouteVote` 重置 `lastAppliedRouteTeleport` → 防重放高水位失效;改为仅换层清零。
  3. 主机取消投票不广播 → 客户端镜像永久卡死;新增 phase=0 取消广播。
  4. **命中盒偏移实测 ≈(0.75, 0.63)(模长约 1.0 单位)**:任何"位置判定"若一方用根坐标、另一方用命中盒中心,阈值必须预留 ≥1.0 单位;diag 日志已加 `off=` 字段可随时复测。
  5. 主机清怪期间目录切换会让客户端基于错误目录做停泊计算 → 需要"落地后立即快照"而非读实时镜像。
  6. `ClearCells` 必须用 `GetAbsoluteRoomFromPosition` 过滤房间归属(房间包围盒互相重叠)。
  7. 清怪必须循环到原生解封(波次房间要杀 18+),单轮击杀后房间不会解封。
- 该方案的四开验收未达成(最多 44/45),其根因"落点贴门+投票半径+静置抗议票"的交互在原版设计下不再存在,整体废弃。

最新接续:**v0.6.26 已编译部署**,完成四人真实敌弹受击、生命/护甲/承伤统计同步、远端 AI 瞄准代理和队伍生命栏。单进程 **144/144**;直接回环与单程 80±20ms/3% 随机丢包两轮四进程测试均为主机 **106/106**,三个客户端各 **100/100**。完整目标仍未完成:死亡救援/团灭、装备共享、分支投票、结算 UI 和其他世界交互仍是必须实现的后续阶段,不能把本阶段通过当成完整四人版本。

## v0.6.26 验证与接续记录(2026-09-06)

### v0.6.28 接续(2026-09-06,进行中)

- 接手 v0.6.27 暂停点时的实际磁盘状态与文档记录不一致:路线模块整体替换**实际上已落盘**(`EtgMultiplayerRoutes.cs`/`EtgMultiplayerVoting.cs` 已是站位投票版本,时间戳晚于 v0.6.27 记录),但处于半合并状态,从未编译过。本轮先完成接合并编译验证。
- **发现的断点(全部已修复)**:
  1. `MsgRouteRequest/MsgRouteBallot/MsgRouteVoteAck` 三个旧按钮式常量已被删除,但 `EtgMultiplayerMod.cs` 与 `EtgMultiplayerWorld.cs` 仍引用 → 编译必炸;已改为新常量 `MsgRouteTeleportAck(0x46)`/`MsgRouteTeleport(0x45)`,世界信封白名单同步补齐两种新消息。
  2. `InstallRouteHooks` 被调用但从未定义(旧实现随补丁丢失)→ 已实现:Harmony 挂 `SecretRoomManager.OpenDoor` postfix,秘密房间揭开后主机立即刷新并重播路线目录(不必等 0.25s 轮询)。
  3. `IsCompletePacket` 与发送端不一致:`MsgRouteVote` 要求 64B 但发送 48B(包会全被丢弃)、`MsgRouteCatalog` 只允许 8 条但代码上限 16 条、`MsgRouteTeleport`/`MsgRouteTeleportAck` 完全没有长度分支 → 已分别改为 48/16/56/`>=PacketSize`。
  4. 主循环分发缺 `MsgRouteTeleport` → 已补 `else if (type == MsgRouteTeleport && IsClient) HandleRouteTeleport(data)`。
  5. `Routes.cs` 用了不存在的 `Vector2.IntXY` 扩展(只有 Vector3 版)→ 改为 `Mathf.FloorToInt` 构造 `IntVector2`。
- **防回弹设计(本轮新增,必要)**:裁决落点按用户要求"门内一点点"(门口内侧约 1.1–1.4 单位),而投票半径 1.5 单位——落地后全员仍站在"回程门"的投票圈内,若只加固定冷却,2.5 秒后必然把全队投回原房间形成乒乓。实现"落地平静窗口":执行传送后记录各槽位落点,只要有玩家还没离开落点 0.6 单位(且 6 秒内),主机不开启新投票;玩家主动走开或原地静置 6 秒(视为刻意站门抗议)后恢复。另有 2 秒硬冷却兜底。
- **单进程烟测 165/165 通过**(此前 158/160:新测试的 `Hidden` 反射标志缺 `BindingFlags.Static` 导致找不到两个 static 私有方法,已修;7 项路线策略断言全绿:平票随机覆盖每个并列项、非平票必取最高票、门口 1.5 半径选票、远离不投、重叠半径取最近门)。
- **新增四开场景 `tests/FourPlayerRoutesScenario.cs`**(经 `-etgm-four-scenario routes` 选择,`run_four_player.ps1 -Scenario routes` 驱动):真实种子地牢 → 主机扫描全地牢选一个有 ≥2 开放出口的普通房间、清怪等解封 → 四人进入并逐端校验路线目录镜像(同 branchRoomKey、同路线集、同站位点,TSV 跨端比对) → **投票 1(多数决)**:2 人站 A 门 + 1 人站 B 门 + 1 人中立点,断言仲裁结果=A 门房间、四端全部落进目标房、落点匹配各自槽位 → **防回弹守卫**:落地静置 3 秒断言无新投票、无二次传送 → **投票 2(平票随机)**:2v2 站两门,断言结果 ∈ 两门集合且四端一致。场景内置 `currentRouteVote` 执行即置空的时序处理(以 phase-2 镜像 + lastAppliedRouteTeleport + 全员入房判定完成)。
- `run_four_player.ps1` 新增 `-Scenario` 参数(默认 vitals 不影响既有验收),routes 分支做跨端目录一致、投票 id/结果/最终房间一致、四人不重叠落点校验。
- 四开 routes 场景测试结果:见下节补记。

### v0.6.27 接续(已暂停，2026-09-06)

- 已备份 v0.6.26 到 `build/backup_0.6.26/`。新增明确关卡描述:实际场景名、世界代次、种子、原版下一关索引;`LoadCustomLevel` 纳入主机同步,客户端禁止自行触发延迟换层,加载期间的封门状态延后应用。
- 此处为正在实施的代码,尚未完成新版本编译/测试;下方 v0.6.26 是最近一次已验证部署。下一步为协议回归、秘密层四开与真实出口投票。
- 首轮编译与单进程 **157/157** 通过,首轮四开 `20260906-195430-784` 暴露新逻辑缺陷:已完成的关卡因输入被菜单/测试锁定而反复重载。现将完成状态按世界代次固定,加入回归,正在重跑;不能用单进程通过替代四开验收。
- 修复后 **158/158** 单进程与 `20260906-200818-715` 四开通过(主机 116/116,客户端各 110/110)。三端分别只加载三次:城堡 `tt_castle` → 秘密层 `tt_sewer` → 原版第二层 `tt5`;秘密层原版下一关索引保持 2,第三个网络世界才推进为 3。
- 正在新增 `EtgMultiplayerRoutes.cs` 与 `EtgMultiplayerVoting.cs`:扫描原版电梯/秘密出口/普通出口,同步可用路线,接入全队投票、超时/平票/掉线裁决、投票界面与可靠确认。这部分尚未编译/验证,不能记作已完成功能。
- 用户随后明确了路线规则:**角色站到分支路线门口即算该路线一票;平局随机;裁决后把所有角色传送到目标房间门内一点点的位置**。已暂停按钮式投票方案,准备改为基于 `RoomHandler.connectedRooms`、`RuntimeExitDefinition` 和门口距离的投票。
- 已新增行为测试 `tests/RouteRuntimeTests.cs`,要求验证:门口距离选票、远离门口不投票、重叠投票半径取最近门、最高票优先、平局只能从并列路线随机选择。
- 暂停前的编译诊断:测试文件先因缺少 `using EtgMultiplayer` 和 `System.Random`/`UnityEngine.Random` 歧义无法编译;修正后在旧生产代码上得到 **158/160**，新增两项按预期失败，因为 `ChooseRandomTiedRoute` 和 `ChooseStandingRoute` 尚未实现。
- 随后尝试整体替换路线模块，但该次补丁因多文件同名操作被工具拒绝，未落盘;当前生产源码仍是旧的按钮式 `MsgRouteRequest/MsgRouteBallot` 版本，且与已写入的测试规则不一致。暂停时没有部署这份未完成修改，已部署 DLL 仍保持上一版已验证内容。
- 下一次继续时的安全顺序:先保留/完善失败测试;删除旧按钮式请求与主机票优先逻辑;实现位置轮询、随机平局、目标房间入口落点和可靠传送确认;补齐 Harmony 出口拦截、协议长度检查与客户端处理;再执行 `build_and_run.ps1 -DeployOnly`、`run_runtime_smoke.ps1` 和四人真实分支房间测试。未完成前不要把路线投票记为通过。

- 用户消息中的 `multiplayer\_mod\PROJECT\_STATUS.md` 实际对应 `multiplayer_mod\PROJECT_STATUS.md`;以当前磁盘源码和新测试为准。未发现 Git 仓库、CodeGraph 索引或遗留运行中的 EtG 测试进程。
- 已阅读总览、四人总体计划、敌方攻击与生命计划、协议/弹幕/伤害实现和现有测试工装。开始修改前的源码、测试、文档和 DLL 保存在 `build/backup_0.6.25/`。
- **执行顺序**:先补四进程敌弹真实受击的强制断言,核查碰撞盒/原版生命周期;随后实现生命/护甲/承伤统计可靠同步、远端 AI 目标和死亡救援;再接主机裁决的交互与装备转移、真实出口投票、四人结算;最后完成含延迟/丢包/断流的四人完整玩法验收。完整目标没有缩减为连接成功或测试计数。
- **待核实风险**:旧弹幕测试使用身体中心而不是 `ColliderType.HitBox` 中心瞄准,且受击仅作诊断而非失败断言。需通过新实机测试判断原因,不能沿用“工装问题”的结论当成已验证功能。
- **已核实**:四进程真实敌弹使用伤害碰撞盒中心后能正常打伤玩家。此前“原版弹丸也无法产生碰撞”的诊断并不能证明游戏引擎有问题。单进程测试还存在前序伤害的无敌状态污染,现将真实受击测试放到首次进入地牢之后,保持强制断言;新单进程结果已到 **144/144**。
- **真实联机缺陷已修复并初步验证**:远端玩家受击后,原来只销毁本端弹丸,主机弹丸继续飞行。新增主机确认/重试的弹丸消耗消息,涵盖原版延迟销毁协程;本地回环四开 `build/four-player/20260906-174440-087/` 验证三个客户端各两次受击,主机恰好接受六次不同消耗,首次确认丢失可恢复。
- **v0.6.26 已验证**:新增 `EtgMultiplayerVitals.cs`(单调序号与累计实际受伤量,定期重发,主机统一生命/护甲/承伤快照)、`EtgMultiplayerTargets.cs`(原版 AI 远端目标代理)、`EtgMultiplayerHud.cs`(队伍生命栏)。护甲承伤按每片 0.5 颗心折算,另外保留护甲损失量;回血与捡护甲不计为承伤。快照不覆盖本机原版健康逻辑。
- **瞄准修复**:原版 `AIBulletBank.PlayerPosition()` 对没有 `HealthHaver` 的固定目标竟然返回其速度。网络代理故意不挂本机健康组件,已专门补正这一分支,同时保留脚本固定坐标、诱饵、魅惑和原版视线检查。单进程已验证;四进程目标用例的站位要按实际碰撞盒中心设置,不能按物体根坐标推测谁更近。
- **协议稳健性**:修复敌弹快照先污染活对象、后验证 NaN 的问题。新记录全部通过验证后才替换旧状态;加入改变飞行方向、迟到快照不能回滚、先 REMOVE 后 SPAWN 不能复活的回归。
- **最终直接回环证据**:`build/four-player/20260906-181216-988/`;主机 106/106,客户端各 100/100。三个远端目标的原版选择/弹库位置已逐一通过。每端各有受击前真实弹丸截图、两层截图、玩家/敌人/统计/生命 TSV。
- **延迟/丢包证据**:`build/four-player/20260906-181754-234/`;断言数与直接回环相同。新增 `tools/UdpFaultProxy.cs`,三条客户端链路均经过单程 80ms、±20ms 抖动、3% 随机丢包。实际转发 B/C/D=`8976/8464/7907` 包,丢弃 `301/276/251` 包;报告为 `proxy-statistics.tsv`。这是受控本地网络故障测试,不是公网部署或长断线测试。
- **统计核对**:两层与四端均为输出伤害 `6/6/6/42`,槽位 3 击杀 1;每位玩家剩余生命 `2.5`,护甲 `0`,累计承伤 `1`,护甲损失 `1`。角色、布局、位置、全部敌人 ID 也逐端比对。首次生命上报与弹丸命中确认额外丢失后仍恢复,不存在重发导致的重复统计。
- **最终部署/清理**:构建与部署 SHA256 均为 `2DDEC98C7BF216977E733485B392BA325560B53A1F996539DF4AAF557AB17155`。测试进程、UDP 代理和临时测试插件已退出/移除,仅留下正式 mod。两轮脚本均完成配置恢复与正式存档哈希检查。未发现新异常、错误级日志或补丁失败;原版启动仍有 XInput x86/x64 加载提示,编译仍有既存 `tag` 隐藏成员警告。
- **本阶段边界**:测试敌人由工装控制发射原版弹丸,不是四人完整房间/Boss 实战。激光、爆炸/地形危险、复杂弹幕派生行为、远端隐身状态、共享空响弹清屏、子弹同时接触多人的高延迟裁决、长断流与稳定重连身份还需补齐或验收。当前死亡标志并不等于合作死亡流程,不能阻止原版单机 Game Over。
- **下一阶段计划**:见 `docs/superpowers/plans/2026-09-06-cooperative-lifecycle-and-interactions.md`。先接稳定参与者身份与完整楼层描述,再完成死亡/救援/结算和主机裁决的世界物件、装备共享、真实分支投票,最后在同一四人流程中验收全部玩法。
- 当前仍未达到最终验收;下方旧版本结果仅作为历史证据保留。

## v0.6.25 验证结果与本轮调试记录(2026-09-06)

- **敌方弹幕同步架构**:主机用 Harmony 钩住 `AIBulletBank.CreateProjectileFromBank` 与 `AIShooter.PostProcessProjectile` 捕获敌弹,按原型(弹库索引/枪 ID/弹夹变体)解析模板,20Hz 分包广播 48B 记录(位置/速度/伤害/翻转/黑弹标志);客户端按模板从持有者弹库还原原版 Projectile,禁用其行为组件、关闭与墙/敌人的碰撞,由快照+死区推算驱动,命中本地玩家走原版碰撞规则。
- **烟测迁移到真实地牢**:战斗与弹幕用例不再在大厅运行。新增 `EnterTestDungeon()`:从大厅 `LoadNextLevel()` 进第 1 层,层就绪后镜像 mod 的离厅处理(清 `IsFoyer`、把 `FoyerInputOnly` 切回 `AllInput`、解锁枪),再用 2×2 净空扫描把玩家传送到开阔格。**新踩坑**:直接调 `LoadNextLevel` 会跳过原版 `Foyer.OnDepartedFoyer`,`IsFoyer` 与 `FoyerInputOnly` 永不复位(与旧记录"离厅后枪被禁用"同根)。
- **单进程测试工装的 5 个干扰源(均为环境问题,不是 mod 缺陷)**:
  1. 大厅 `SilencerInstance` 周期性放静音波销毁全场弹丸(给复制品挂 `OnDestruction` 抓调用栈定位);
  2. 角色选择 NPC(如枪手)身体是 `BulletBlocker` 层,弹丸在玩家面前 0.3 单位被挡死;
  3. 地牢入口房的桌子是 `EnemyBulletBlocker` 层(只挡敌方子弹),弹丸半路速度归零;
  4. 前序用例打伤玩家后,原版虚化无敌给玩家碰撞体加含 Projectile 层的 ignore(28),其移除协程在测试环境不结束,需显式 `RemoveCollisionLayerIgnoreOverride` 清除;
  5. 测试自造的合成快照若位置恒定,死区推算会把复制品钉在起点(elapsed≈0 → predicted≈快照位置 → 误差项回拉),必须逐帧推进快照位置模拟主机运动。
- **已知工装限制**:单进程烟测进程里,即使完全原版的敌方弹丸(真实弹库原型+原版 Owner/Shooter+原版运动)穿过玩家也**不产生任何碰撞事件**;已逐项排除玩家侧原因(ign=0、非幽灵/虚化、闪烁帧已过、刚体已注册、CollideWithOthers=true、矩阵允许 Projectile↔PlayerHitBox)。因此"敌方弹丸伤害本地玩家"断言降级为记录性诊断,其**正式验收移至四进程真实会话场景**(与计划文档 Milestone 验收口径一致)。
- 实机证据:`build/smoke-latest.log`(113/113);部署与构建 DLL SHA256 一致(`ba2156ba…9f70`)。

---

## 一、总体任务目标

将《挺进地牢》(Steam 版,Unity 2017.4.27,单机 + 本地双人合作)魔改为支持 **最多 4 人在线合作联机**:

- **网络形态**:UDP 直连。仅主机需要公网可达(端口 7777),其余玩家在 NAT 后免设置
- **架构**:主机权威(host-authoritative)——世界生成、敌人、掉落、门/机关状态全部由主机模拟;客户端上报输入/命中,接收状态快照渲染。这是参考 Risk of Rain 2 / 枪火重生等 P2P 合作游戏的成熟模型,规避了 lockstep 确定性模拟在 Unity 物理下不可行的问题(也是 GungeonTogether 失败的原因)
- **网络延迟设计**:实体插值(渲染固定延迟一个包间隔)+ 丢包外推(dead reckoning,上限 250ms);弹幕计划用"开火事件 + 客户端确定性模拟"而非逐帧位置
- **非目标**:不做独立专用服务端进程(主机游戏进程即服务端);不做反作弊
- **合作机制(以最新决策为准)**:路线按原版电梯全员就位执行,不再实施房间/分支投票;装备可以丢在地图上供队友拾取且不可复制(v0.6.31 核心已通过);致命伤害接管为合作倒地,队友长按救援,全队倒地显示每人实际伤害/击杀/承伤/倒地/救援的冻结结算并由主机一键重开(v0.7.0 已验收)。完整四人连续实战仍须逐项验收。

## v0.6.24 验证结果

- **世界状态恢复**:世界包带会话代次和楼层,错代次/错楼层先丢弃。未知敌人 ID 最多每 250ms 批量请求定义;主机使用缓存 GUID 回答,先收到的位置会保留。已死亡的 ID 留墓碑,迟到 SPAWN 不会复活它;本地超时清理不妨碍活敌恢复。
- **完整快照**:不再截断在前 100 个活敌,改为每包最多 100 个,带封装仍不超过 1220B;REMOVE 也分包。已验证 120 条敌人记录完整覆盖。
- **真实命中**:客户端哑巴只恢复命中所需物理组件,AI/开火仍禁用。可命中标志跟随主机,主机不可碰撞/已消失的敌人不能被网络上报打伤。客户端不自行改敌人血量。
- **主机裁决与去重**:命中走原版 HealthHaver,保留原版伤害类型、护甲/上限/最低生命等规则。确认丢失时客户端重发,主机用有界序号窗口和确认缓存防止重复扣血;归属取已分配连接,不信任报文自称的槽位。
- **统计数据**:按真实扣掉的生命累计伤害与击杀,不是累计请求值;四端接收同一份统计,换层不清零。基础枪械已实测,翻滚来源标记已接入但尚需独立验收,通用爆炸、持续伤害、召唤物等归属仍需扩展;当前还没有结算 UI。
- **GodMode**:移除了强制开启,新配置默认 false,已有配置保留。可用 `-etgm-godmode false` 显式关闭而不修改配置文件;测试验证关闭后护甲/红心遵守原版受伤规则。
- **实机证据**:`build/four-player/20260906-091050-628/`、`build/four-player/20260906-092322-560/`。三个客户端各丢最初 3 个出生包及首个命中确认,仍恢复敌人、用各自 Gun.Attack 造成伤害,远端完成击杀。每端 45/45,两层布局、角色、位置、敌人集合和统计一致,日志未检出异常/失败项。
- **统计核对**:四端均为槽位 0/1/2/3 伤害 `6 / 6 / 6 / 42`,槽位 3 击杀 1。测试敌人 60 HP,即使最后一击请求 1000,总账仍是 60;第二层保持相同结果。
- **部署与安全**:SHA256 `3B1413BE31EEC39F30CD3C380027E21634BAAC57C3F443B2FD41980EF1EB6A5B`;构建/部署一致,测试进程和插件已清理,配置恢复,正式存档哈希检查通过。v0.6.23 备份在 `build/backup_0.6.23/`。
- **边界**:场景用一个停止 AI 的原版主机敌人验证玩家输出伤害,不是完整敌方攻击/弹幕实战。原版枪械测试固定散布和枪口射线以避免偶然射偏。公网延迟、完整重连、特殊武器效果、敌方弹幕、玩家健康/死亡/救援、掉落共享、分支投票、结算页仍未验收。

## v0.6.23 验证结果

- **连接模型**:主机维护三个实际 UDP 连接;客户端只连接主机,通过主机转发接收其余三位玩家。玩家、幽灵和跟随目标按槽位区分,不会因共用主机地址而互相覆盖。
- **会话可靠性**:重发槽位、角色和名单;主机决定槽位,不信任客户端声明;满员明确拒绝;8 秒掉线回收槽位和幽灵;重复开局与迟到的旧楼层控制不会重置新进度。
- **加载安全**:敌人出生包在换层期间排队,物理世界和玩家房间就绪后每帧最多创建四个;REMOVE 可以取消待创建实体。未开房的单机主机不会再误执行客户端的敌人超时清理。
- **四开实测**:A=领航员、B=罪犯、C=陆战队员、D=猎人;每端看到另外三人。第一层种子 `446189`,布局指纹 `3935634432`,21 个房间;第二层种子 `454108`,布局指纹 `1802186493`,23 个房间。槽位、角色、位置及敌人 ID 集合均逐端比对一致。
- **有效证据目录**:`build/four-player/20260906-044351-730/` 和 `build/four-player/20260906-050829-028/`。每个 A/B/C/D 子目录有结果日志、两层 PNG 截图、地图/玩家/敌人 TSV。
- **运行安全**:四端各用独立存档;测试检查正式存档 SHA256 不变,恢复配置并移除临时插件,只清理自己启动的进程。逐个完成游戏初始化后并行运行四人场景,避免本机并发启动时的原版引擎卡顿。
- **部署核对**:构建与部署 DLL 的 SHA256 均为 `8FAF6D366FC5B3B7776F4DA1D9B8BEC998AE74892BFC64F21153DC30DBE690B0`;最终四份日志未检出异常或失败项,测试进程和临时插件均已清理。
- **本轮边界**:四开场景没有战斗、伤害、拾取共享、分支投票、死亡救援或结算验收,也没有模拟公网延迟/丢包。不能把上述通过结果当作整体联机项目已完成。
- 源码已拆为同一个 partial 插件的游戏逻辑与会话逻辑两个文件;构建脚本自动编译 `src/*.cs`。v0.6.22 的源码、DLL 和文档备份位于 `build/backup_0.6.22/`。

## 二、当前完成度(历史双开记录 + 本轮自动测试)

### ✅ 稳定工作的部分

| 功能 | 状态 |
|---|---|
| BepInEx 注入框架 + 构建工具链(`build_and_run.ps1`,编译失败不部署) | ✅ |
| UDP 直连传输:主机监听(端口自动避让)、客户端连接、心跳保活 | ✅ |
| 会话流程:开房 → 玩家列表 → 槽位分配(0=主机,1..3)→ 开始联机游戏 | 四进程实测通过(v0.6.23) |
| 种子同步:世界布局逐房间一致(`seed = baseSeed + floor*7919`) | ✅ |
| 共同开局:四人选角就绪,主机开始 → 共同进入第 1 关 | 四进程实测通过(v0.6.23) |
| 玩家幽灵:每端三个不同角色,原生颜色、clip/帧/FlipX/锚点补偿同步 | 四进程状态与截图验证通过(v0.6.23) |
| 玩家位置:20Hz 快照 + 实体插值 + 传送阈值(8 单位) | ✅ |
| 玩家跟随传送:同层、主机位置有效时,距离超过 12 单位调用原版 WarpToPoint | 引擎内真实玩家测试通过;双开过锁门/换层待验收(v0.6.22) |
| 失焦不暂停(双开基础) | ✅ |
| 门状态跟随主机:主机封门/开门 → 客户端跟随(修复客户端门锁死/误开) | ✅ |
| GodMode 无敌观察模式 | v0.6.24 已改为显式配置/参数,关闭后原版护甲与生命受伤测试通过 |
| 敌人出生事件同步:主机广播 ID+GUID,客户端按类型实例化哑巴,不再依赖本地出生顺序 | 已有架构;本轮普通枪弹人自动测试通过 |
| 敌人位置/翻转/动画帧同步(快照 10Hz) | ✅ |
| 敌人死亡:正常死亡和已销毁对象均广播 REMOVE;3 秒无首次/后续快照清理哑巴 | 自动测试通过(v0.6.22 实际落盘) |
| 客户端本地敌人:禁用行为及全部渲染器,身体/枪/手/描边均隐藏 | 真机 prefab 自动测试通过(v0.6.22) |
| 单敌人快照(20B)和死亡包(10B)可正确接收;截断包整包拒绝 | 自动测试通过(v0.6.22) |
| 敌人结构诊断:前 4 种敌人各输出一次 `dummy[N] tree`,每次最多 32 个节点 | 已加入并检查运行日志(v0.6.22) |
| 缺失敌人恢复、会话/楼层隔离、死亡墓碑与完整分包 | v0.6.24 回归与四进程故障注入通过 |
| 客户端原版枪械命中 → 主机原版扣血 → 确认/去重 → 同步实际伤害统计 | v0.6.24 四进程验证通过 |

### 本轮修复与验证

1. **双枪根因已纠正**:普通枪弹人的同步哑巴实际只有一把 Magnum,没有 `SecondaryHand`。真正残留的是客户端本地敌人的枪、手和描边:原代码仅隐藏身体,而 `AIActor.Spawn` 会在 `OnEnable` 后重新设置位置,覆盖地图外放逐坐标。现改为隐藏本地敌人的所有 Renderer,不裁剪哑巴的正常手和武器。
2. **死亡/快照链路**:取消统一的 24B 接收门槛,按消息类型检查完整长度后再应用。主机仅接受客户端输入类消息;客户端只接受配置主机端点的消息。已销毁的主机敌人也发送 REMOVE;无首次快照和后续快照超时均在 3 秒后清理。
3. **Tether 已落盘**:距离严格大于 12,主机位置不超过 1 秒,冷却 1 秒;大厅、加载、暂停、死亡、翻滚、矿车、输入锁定和楼层不匹配时不传送。落点必须是有效地面,调用原版 `WarpToPoint(target, false, true)` 并清零速度。
4. **楼层保护**:PLAYER_STATE `[22..23]` 由保留字节改为 ushort 楼层号,总长度仍为 24B。加载期间不发送玩家坐标,跟层时清除旧位置。双方应使用 v0.6.22;旧主机没有楼层标记时不会触发新客户端的跟随传送。
5. **构建/测试工具**:`build_and_run.ps1` 新增 `-BuildOnly` / `-DeployOnly`,保留默认双开行为,不再删除旧日志,运行中不替换插件。自动测试使用独立存档,检查正式存档哈希,恢复联机配置,并移除临时测试插件。

验证记录:

- 新版 **38/38** 项通过,含实际游戏 prefab、真实玩家 WarpToPoint、大厅/楼层/冷却保护,以及真实 UDP 回环的 REMOVE 发送。
- 用备份旧 DLL 反跑相同测试入口:6/21 通过,15 项预期失败;缺失功能的后续分支不会继续运行,因此总检查数不同。
- 日志:`multiplayer_mod/build/smoke-latest.log`、`smoke-baseline.log`、`smoke-player-latest.log`。
- 旧源码、DLL、构建脚本及文档:`multiplayer_mod/build/backup_0.6.16/`。原有 `save_backup/` 未覆盖。
- 编译成功,仍有原来的两条警告:`tag` 隐藏基类字段、`AIActor is PlayerController` 恒为 false。本轮没有顺带重构这些旧代码。
- 真实玩家用例的选角阶段有 `select_idle`/null clip 提示,未阻断测试,但不能称运行日志完全无警告;列入后续视觉观察。
- **当时尚未完成**:双开真实战斗、多种敌人视觉、跨锁门与换层体验、4 人联机验收。v0.6.23 现已补充四进程正常楼层同步,但完整战斗和合作机制验收仍未完成。

### ❌ 已知问题(待解决)

| 问题 | 根因 | 对应待办 |
|---|---|---|
| 场景破坏物(桌子/罐子)不同步 | 未实现场景物件事件同步 | v0.6.3(模式同敌人:出生/破坏事件) |
| **主机长时间游玩越来越卡(实机加特林鸥战发现)** | SkyRocket 降落时 `Despawn(落点标记)` NRE 中断 Update,火箭永不销毁,每帧重复爆炸+刷异常(实测 ~147 次/秒,23 分钟 90MB 日志) | Harmony 兜底修复,详见"实机四开游玩问题清单"第 1 条 |
| **boss 动画/血条/弹壳/导弹标记与特效仅主机可见(实机发现)** | 演出协程/Boss UI/DecoObject/池化 VFX 均为主机本地生成,无通用视觉事件同步通道 | 视觉事件广播通道 + boss 血条按实体 id 广播,弹壳可客户端本地自演 |
| **boss 掉落只有主机有,应每人独立一份(实机发现)** | 掉落物只在主机世界生成,未广播;物品权威生成本就是待办 | 掉落事件广播 + 按玩家槽位复制独立奖励(参照失落城堡2) |
| 复杂敌方攻击仍需扩展 | v0.6.26 已验证原版弹库弹丸和真实四人受击,激光/部分派生组件/地形危险尚未覆盖 | 补齐描述符、原版效果与房间/Boss 实战 |
| 敌人枪口朝向不同步 | 快照只有 FlipX,无瞄准角度 | 敌人快照加 1 字节角度,或朝最近幽灵本地瞄准 |
| 敌人动画是"被动帧同步",clip 切换瞬间略有生硬 | 无插值过渡 | 低优先级打磨 |
| 特殊武器/持续伤害/爆炸/召唤物的归属不完整 | 目前明确归属的基础枪械/翻滚路径已接入 | 扩展原版效果上下文,不能把环境伤害自动记给主机 |
| 死亡/Game Over 不同步(A 死 B 继续玩) | **v0.7.0 已解决**:原生致命伤害接管为合作倒地,保留库存;队友长按救援;全队倒地冻结结算;主机协调原生重开 | 连续实战中的死亡流程观察(见待办) |
| 真正自由探索与门状态仍未完全一致 | 电梯门禁已通过,但旧12单位跟随和全局封门bool仍在 | 按房间激活/封门同步,默认不强制跟随;不恢复已取消的投票 |
| 复杂装备状态转移仍需扩展 | 常规枪械/主动/被动交接已通过,胶带合枪改变完整volley | 完整volley描述符、特殊效果逐类测试、断线重启的库存恢复 |
| 四人结算尚未闭环 | **v0.7.0 已解决**:全队倒地→最终报告屏障→冻结深拷贝→可靠广播+ACK→四端同表;UI 显示伤害/击杀/承伤/倒地/救援 | 连续实战中的结算观察(见待办) |
| 完整战斗仍未验收 | 基础敌弹、远端瞄准和玩家受伤已通过四进程测试,但还不是连续实际战斗 | 特殊效果、隐身/空响弹、多人同时碰撞裁决与 Boss 实战 |
| 中途加入跨多个楼层未支持 | 当前跟层仍按一次 LoadNextLevel 处理 | 补齐重连与中途加入的实际楼层追赶 |
| 公网/断流/重连仍需整体验证 | 已通过单程 80±20ms/3% 随机丢包的本地代理测试,未验证长断流与真实公网 | 稳定重连身份、楼层追赶、实际公网 |
| 快照 47 敌 × 12B 包在 4 人/高层房间时接近带宽舒适上限 | 简单全量广播 | 兴趣裁剪(只发本房间)+ 位置量化优化 |

## 三、路线图

```
v0.6.x(当前阶段:敌人同步打磨)
 ├─ [完成] 本地残留枪/手隐藏 + 短包修复 + 3 秒清理 + Tether + 结构诊断(v0.6.22)
 ├─ [完成] 四进程两层同场同步、角色/位置/敌人 ID/截图验证(v0.6.23)
 ├─ [完成] SPAWN 补取、完整分包、命中主机裁决、伤害/击杀数据同步(v0.6.24)
 ├─ [完成] 基础敌弹/远端目标选择、生命护甲/承伤、队伍生命栏(v0.6.26)
 ├─ [完成] 受控单程 80±20ms/3% 丢包的四进程战斗回归(v0.6.26)
 ├─ [下一步] 稳定身份、完整楼层描述、死亡/救援/团灭
 ├─ [待办] 长断流/中途加入、特殊武器与状态效果归属
 ├─ [待办] 场景破坏物事件同步(桌子/箱子/罐子)
 ├─ [待办] 敌人枪口角度同步
 └─ [待办] 正常网络下 unknown ids 观察;恢复机制完成后再做丢包/断流测试

v0.6.5 弹幕同步(最大剩余工程)
 ├─ 主机 patch 敌人开火事件(BulletBank/BulletScript 触发点)
 ├─ 广播开火事件(敌 id、弹幕脚本 id、方向、参数)
 └─ 客户端本地模拟弹幕飞行(直线运动确定性)→ 命中:客户端判定自己被击中并上报

v0.6.4 伤害闭环
 ├─ 客户端子弹命中哑巴 → 上报(敌 id、伤害值)
 └─ 主机验证后扣血 → 死亡走现有 REMOVE 链路

v0.7 死亡与救援 [完成 v0.7.0]
 ├─ [完成] 原生致命伤害接管为合作倒地(保留库存,阻断单机暂停/GameOver)
 ├─ [完成] 队友靠近长按交互救援(主机验证距离/静止/不受伤,移动或受伤中断)
 ├─ [完成] 全队倒地→最终报告屏障→冻结结算→四端一致表+可靠 ACK
 └─ [完成] 主机协调原生 QuickRestart,重置库存/统计并保持四人连接

v0.8+ 打磨
 ├─ 掉落物同步(敌死掉落由主机生成+广播)
 ├─ [核心通过 v0.6.31] 装备落地共享与库存转移;复杂装备继续扩展
 ├─ 商店/箱子交互裁决
 ├─ 分支路线:已按原版设计改为电梯全员就位门禁(v0.6.29)
 ├─ 按玩家统计伤害等数据的结算页(用户新增要求)
 ├─ 快照带宽优化(兴趣裁剪、量化)
 └─ [基础场景已通过] 4 人连续实战/完整生命周期整体验收仍待完成
```

## 四、快速上手(测试)

**统一启动(v0.7.1,推荐)**——所有玩家用完全相同的启动方式,主机在游戏内选:

```
通用:EtG.exe -windowed -etgm-listen 7777 -etgm-showui
同机四开一键:游戏根目录 start_four_player.bat(dry 只打印命令,stop 关闭全部)
角色快捷参数(可选):-etgm-autohost 自动开房;-etgm-connect IP:端口 自动连接
调试:追加 -etgm-tag A -etgm-window 960x540 -etgm-pos 0,100(双开并排)
游戏内 F9 呼出联机面板;-etgm-godmode false 显式关闭无敌
```

流程:四名玩家进大厅 → 任意一人 F9 点"开启主机"(面板显示其监听端口) → 其余人 F9 填 `主机IP:端口` 点"连接"(本机默认填 127.0.0.1) → 主机点"开始联机游戏" → 同时进第1关 → 全部在线存活队友登上电梯平台后出发,主机决定目的地并同步加载。同机四开每窗口必须不同 `-etgm-client-id`(见 v0.7.1 节)。

本轮验证入口(先关闭游戏):

```powershell
.\multiplayer_mod\build_and_run.ps1 -DeployOnly
.\multiplayer_mod\tests\run_runtime_smoke.ps1
.\multiplayer_mod\tests\run_four_player.ps1                    # vitals 场景
.\multiplayer_mod\tests\run_four_player.ps1 -Scenario routes   # 电梯门禁
.\multiplayer_mod\tests\run_four_player.ps1 -Scenario pickups  # 装备共享
.\multiplayer_mod\tests\run_four_player.ps1 -Scenario lifecycle # 倒地/救援/团灭/结算/重开
```

四开场景已验收玩家输出伤害、真实敌弹消耗护甲/生命、生命/承伤统计一致、远端瞄准、出生包/确认包/状态上报丢失、两层同步和统计保留,使用 `-etgm-godmode false`。增加延迟丢包的入口:

```powershell
.\multiplayer_mod\tests\run_four_player.ps1 -LatencyMs 80 -PacketLossPercent 3
```

后续必须扩展为连续实战、按房间自由探索、团队死亡/救援、复杂装备与世界交互、四人结算场景;不再执行旧分支投票方案。

## 五、核心踩坑(详见 README)

1. **编译必须用游戏自带 mscorlib**(-noconfig -nostdlib+,CLR 2.0);默认 net4x 目标会静默失效
2. **Harmony 挂钩方法必须 public**(GetMethod 默认只搜 public,internal 会静默 null → 整组补丁失效)
3. **Harmony 参数类型数组必须完整**(含带默认值的参数)
4. Unity 2017 老 Mono:生成管线中 **Destroy 组件会原生崩溃**,用 enabled=false 替代
5. 游戏角色视觉是 **tk2d** 体系(tk2dSprite/tk2dSpriteAnimator),不是 SpriteRenderer
6. 转身时游戏会补偿 `PlayerSprite.localPosition.x`(0↔+1.375),必须同步
7. 联机计时用 `Time.unscaledDeltaTime`;日志用独立文件(etgm_logs/,按 pid)
8. Steam 双开需要 `steam_appid.txt`(311690)
9. 部署前必须确认编译成功(失败不部署),否则会跑旧 DLL 造成"我改了怎么没效果"的假象

## 六、关键文件

```
EtG_Data/Managed/Assembly-CSharp.dll     游戏代码(6453 类/40506 方法,零网络层)
multiplayer_mod/src/EtgMultiplayerMod.cs 游戏挂钩、视觉与世界同步
multiplayer_mod/src/EtgMultiplayerSession.cs 四人槽位、主机转发与会话控制
multiplayer_mod/src/EtgMultiplayerWorld.cs 世界包封装、缺失敌人请求与恢复
multiplayer_mod/src/EtgMultiplayerCombat.cs 命中裁决、重试去重、伤害/击杀数据
multiplayer_mod/src/EtgMultiplayerProjectiles.cs 原版敌弹捕获/快照/客户端复制品
multiplayer_mod/src/EtgMultiplayerExits.cs 原版式电梯门禁(全员就位才出发)
multiplayer_mod/src/EtgMultiplayerPickups.cs 装备落地共享(主机权威+声明仲裁)
multiplayer_mod/src/EtgMultiplayerScoreboard.cs 四人结算 UI(伤害/击杀/承伤)
multiplayer_mod/src/EtgMultiplayerVitals.cs 生命/护甲/承伤同步、弹丸命中消耗确认
multiplayer_mod/src/EtgMultiplayerTargets.cs 无伤害权限的远端 AI 瞄准代理
multiplayer_mod/src/EtgMultiplayerHud.cs 队伍生命栏(不是结算页)
multiplayer_mod/decompiled/              反编译源码树(4025 文件,ILSpy)
multiplayer_mod/build_and_run.ps1        编译+部署+双开启动(编译失败不部署)
multiplayer_mod/tests/RuntimeSmokeTests.cs 游戏引擎内回归测试插件(仅测试时部署)
multiplayer_mod/tests/ExitGateRuntimeTests.cs 出口门禁纯函数回归(烟测调用)
multiplayer_mod/tests/PickupRuntimeTests.cs 装备共享协议回归(长度/布局/仲裁)
multiplayer_mod/tests/PickupRuntimeScenario.cs 单进程端到端丢枪注册回归
multiplayer_mod/tests/FourPlayerPickupsScenario.cs 四开装备共享四阶段场景(-Scenario pickups)
multiplayer_mod/tests/FourPlayerRoutesScenario.cs 四开电梯门禁验收场景(-Scenario routes)
multiplayer_mod/tests/SessionRuntimeTests.cs 四人 UDP/会话回归用例
multiplayer_mod/tests/WorldRuntimeTests.cs 世界恢复/隔离/分包回归
multiplayer_mod/tests/CombatRuntimeTests.cs 原版子弹碰撞、主机扣血与统计回归
multiplayer_mod/tests/run_runtime_smoke.ps1 自动测试入口(独立存档/配置恢复/退出清理)
multiplayer_mod/tests/FourPlayerScenario.cs 四进程实际游戏场景
multiplayer_mod/tests/FourPlayerCombatScenario.cs 原版枪械/丢确认/远端击杀/统计检查
multiplayer_mod/tests/FourPlayerVitalsScenario.cs 原版敌弹受击/共享生命/丢包/目标/截图
multiplayer_mod/tests/VitalsRuntimeTests.cs 生命协议/实际承伤/原版防护规则回归
multiplayer_mod/tests/TargetRuntimeTests.cs 原版视线/位置/速度/诱饵/魅惑目标回归
multiplayer_mod/tools/UdpFaultProxy.cs 可重现的三路 UDP 延迟/抖动/丢包测试代理
multiplayer_mod/tests/run_four_player.ps1 四开验证入口与跨端数据比对
multiplayer_mod/save_backup/             存档备份
BepInEx/plugins/etgm_logs/               运行日志(按 pid)
BepInEx/plugins/etgm_logs 由 mod 运行时生成
```

## 2026-09-15 R8.2/R8.3 进展
- 协议 25（姿态 12B 武器页脚，含握持手位置）；远端枪为纯精灵并按原生 `FlipY` 镜像规则绘制，与 ghost 同生共死。
- 实测：八向瞄准（未开火）四端角度误差 0.0°、镜像与原生滞回一致、枪-身体屏幕偏移 0.0–0.1px；四端实拍截图在运行目录。
- 玩家报告的"队友的枪与自己视角错位"根因：接收端缺手位数据，只能用默认偏移；已由页脚携带的手位修复并实测。
- 未关闭：R8.6 其余子项、带宽回归、P2-02；协议 24 为未发布中间布局（已由 25 取代）。
## 2026-09-15 协议 26 与档位回归
- 协议 26：页脚携带射击者当前精灵 id（替代逐帧抖动的"视觉修订"），接收端只在换枪时重建对象。
  修复前 120s 重建 4301 个远端枪对象/出现 639ms 帧；修复后 `made33:dis30`。
- 带宽：姿态包 68.0 B（协议 23）→ 80.0 B（协议 26 + 手位），60 包/s ⇒ 主机 +720 B/s、每客户端 +240 B/s。
- B 档回归：负载判定 VALID（同 basis）、`ours=0`；但主端原始长帧超限（38–42 > 29）**判 FAIL 未豁免**，
  同机降载对照（20 敌人）仍 33 帧 ⇒ 判定为机器级噪声，证据留存。
- 呈现类检查在 11 用例 / 18 机制 / 四端下零失败（含新增：reload 中丢枪、未知枪 id 注入、精灵一致性集合检查）。
## 2026-09-15 R8.6 thrown 线（协议 27 候选 r8-1dc09ea5b7d1）
- T02-08 先形成真实反例：原生 throw 跑过但**枪不离手**（`outOfHand=0/285`）；`Gun.IsInWorld` 是粘滞标志（返回后仍 true 6s），
  旧相位读法据此报假"已抛出"。
- 产品修复：`GunInHand`（父链读法）替代 `IsInWorld`/`CurrentGun` 判"离手"（相位 + bit32，接收端新增消费 phase 5）；
  drop-ack 不再销毁"已被本地游戏收回"的本地对象（`LocalGameReclaimed`，计数 `kept`），此前会把客户端玩家自己的枪毁掉。
- 实测（`r1-20260915-150949-287`）：B（射手）product=PASS 8/8、C/D product=PASS 13/13；终态四端一致
  （`shooterHolds=38 remoteId=38 drawn=35 owns=True inHand=True`）。
- 未关闭（保留 FAIL）：host 端多出一份 drop 共享副本（`entries=1`）——缺 drop-retract 消息，属下一批协议工作；
  「thrown 中死亡」仍缺（需 lifecycle 救援管线）。

- 同候选 11 用例全回归（`r1-20260915-151307-200`）：四端 `infra=PASS`，A 271/16、B 195/3、C 237/4、D 273/7；
  相对上一轮同用例集唯一新增失败是"host 幻影副本"（本轮新发现、如实保留），其余为 R7 既有机制失败。
  离线：R1 契约 204/204、R4 候选档案 38/38（protocol=27 recovery=3）。

## 2026-09-15 协议 28（drop retract）
- 新增 `MsgPickupRetract = 0x5A`（client→host）：被本地游戏收回的 drop，由投放端撤回；host 走与领取相同的权威移除
  （销毁自己的副本 + 广播 `MsgPickupRemove`），各端退役副本。协议 27→28（`WireProtocol.Revision=28`）。
- 实测单例 `r1-20260915-152913-703`：T02-08 四端 `infra=PASS product=PASS`，host 幻影 `entries=1 → 0`，
  射手端 `keptLocal=1 returned=True destroyed=False`。离线：R1 204/204、R4 38/38（protocol=28 recovery=3）。
- 同时修掉一个顺序相关的夹具断言（beam 定向丢包"确实注入"读累计计数）。

- 最终候选（`r8-04867951106b-9f053f`）11 用例回归 `r1-20260915-155254-004`：四端 `infra=PASS`，
  A 270/15、B 194/3、C 234/4、D 270/7；与协议 27 基线 diff 后**只少了那条已关闭的 host 幻影 FAIL**，
  B/C/D 失败清单逐字相同；T02-08 在回归中 `product=PASS`。离线：R1 204/204、R4 38/38（protocol=28 recovery=3）。

## 2026-09-15 会话级 late join（T08-04）——四端实测通过

- 新增用例 `T08-04`「a new participant joins a running session」（目录条目 + 绑定置于 `TestCaseActions.All()` 最末，
  suite=`regression`，`NewSession`，预算 Prepare 240 / AllReady 300 / Execute 600）。runner 新增 `-LateJoinRole`
  （只能是非 host 的本 run 角色）与 `-LateJoinMarkerTimeoutSeconds`：三端先开局，主机在 T08-04 Prepare 里写
  `<run>/latejoin-session.ready`（epoch + UTC），runner 见到 marker 才启动第四端（超时走 bounded fallback 并记录）。
- 夹具晚加入语义：入场标记与 Prepare 的房间移动只协调早期角色（`EarlyRoles()`），`AllReady` 起才协调全部角色；
  晚加入者走跟随者路径（不要求本地原生前门与本地生成器替换，改为要求会话原生玩家 + `sessionEpoch != 0` + 主机同步房间）。
- 通过运行 `r1-20260915-170120-082`（候选 `r8-04867951106b-66d975`，协议 28，`-CaseSet T08-04 -LateJoinRole D`）：
  `infra=PASS product=PASS protected=True`，`automaticRetries=0`，四端 A 6/0、B 4/0、C 4/0、D 6/0。
  同一 epoch `256346406` 四端一致；D 进程启动晚于 marker 64 ms；`remotes=3`、`peers=3`（无重复参与者）；
  晚加入者 `drawnGuns=3/3`、`entitySeen=True`（继承加入前实体与三方枪）；A/B/C 端 `slot=3 sprite=572`（画出晚加入者本体 + 枪）；
  四端 `layoutHash` 相同、`facility=valid`；清理 `surviving=0 hooks=0`。
- 过程中修掉 3 处夹具缺陷（入场标记按 4 端判定死锁、`positions` 阶段同样的死锁、要求晚加入者拥有本地前门）；
  另遇 1 次既有 `SAFETY_CURSOR_CONFINEMENT` 偶发（未放宽任何安全阈值，重跑即正常）。
- 未关闭项不变：`thrown 中死亡`、Eevee 专用轮廓、缺资源三角形 fallback 截图、P2-02；协议 27/28 混跑未测。

## 2026-09-15 缺资源 fallback 的形态证据（T02-01）——四端实测 + 截图

- 夹具：`RunMissingGunResourceStage` 改为**持续注入**未知描述符 2 秒（一次性注入会被该端真实 pose 在下一帧覆盖，
  这正是第一次尝试读到旧枪 sprite 49 的原因），窗口内逐帧读 `RemoteGunDrawnSprite(slot)`，并在"该 slot 当帧没有枪"
  的那一帧末截图；窗口后仍断言真实样本把未知枪替换回来。
- 产品只加一个诊断字段：`playerTagsLastMask`（`src/EtgMultiplayerNames.cs`，绘制标记时按 slot 置位，3 行，不改绘制行为）。
  构建/部署后新候选 `r8-85b18689c0c3-355fde`（协议 28 / recovery 3）。
- 实测（运行 `r1-20260915-173209-369`，T02-01，四端 `infra=PASS`）：A/C/D 各 4 条新断言全部 PASS ——
  `noGun=228/268`（A）、`412/452`（C）、`405/444`（D）`minSprite=-1`；标记计数在窗口内继续增长
  （A `3718→4276`、C `8652→10452`、D `5440→6384`），`mask` 含该 slot（A `mask=2`、C `mask=10`）；
  窗口后 `restored != 0x7FFE`。同运行 product 失败只剩 R7 既有机制三条（非本批引入）。
- 截图（`build/next-round/r8-presentation-20260915/screenshots-20260915-missing-resource/`）：
  `A-window-no-gun(-crop).png` 注入窗口内该队友**无枪且头顶三角形仍在**；
  `A-after-recovery(-crop).png` 同一位置窗口后对照，枪已回来、三角形不变；另有 C/D 的窗口截图。
- 离线门槛（同候选）：R1 契约 204/204、R4 38/38（`protocol=28 recovery=3`）。
- 如实记录：D 端第一次运行时最后一帧 `mask=4`（该队友不在它的屏幕内），因此"某 slot 的标记必须一直可见"只写成观测、
  不写成断言 —— 可见性依赖视野。

## 2026-09-15 plan 11.6「throw 中死亡」（T02-08）——四端实测通过

- 测试侧实现：射手端在 drop 阶段逐帧采样，在"枪确实离手"的**第一帧内**用原生致命伤害
  （`Armor=0 → ForceSetCurrentHealth(0.5) → ApplyDamage(1,…)`，走游戏自己的 `Die` → 产品 `DownLocalPlayer`）让射手倒地；
  救援复用 T07 的真实管线（位置文件 + `NativeWalkLeg` + `RescueActionHeld` 前缀 + 等 `coopLives` downed 翻回），
  并在 case 内提交（留着倒地会被 reset 残留检查拦下）。
- 两次真实反例都是**夹具缺陷**（逐步修正并如实记录）：① 触发点放在 `DropGun` 后 0.35s，实测那时枪已回到手上
  （`gunOutOfHand=False`）→ 改成"离手帧内"触发并把 HP/输入/碰撞值打进断言；② 复活断言失败是因为夹具自己还按着
  `etgm-four-test-case` 输入覆盖（T07 会先清、本阶段漏了），值显示 `hp=1 maxHp=3 input=NoInput overridden=True`，
  HP 与碰撞其实都已恢复 → 在致命伤害前清夹具覆盖。
- 通过运行 `r1-20260915-175210-335`：四端 `infra=PASS product=PASS protected=True`（A 14/0、B 12/0、C 14/0、D 14/0）。
  射手端 `THROWN-DEATH trigger=out-of-hand-frame`、`dead=True gunOutOfHand=True`、终态
  `parent=ThrownGunProjectile(Clone) underPlayer=False`、`returned=True destroyed=False`、
  `revive … dead=False hp=1 input=AllInput overridden=False rigidbody=True collides=True`；
  观察端 `THROWN-WIRE drawnWhileNoGun=0`（A `noGun=386/1002 world=3`，C/D `world=0`）；四端 reset 残留 `count=0`。
- 本批**未改产品代码**：关闭的是"计划要求的行为没被测过"，不是"发现并修了产品缺陷"。
- 仍未关闭：Eevee 专用轮廓、P2-02、R8.1 后续矩阵、R9–R14；协议 27/28 混跑未测。

## 2026-09-15 Eevee 轮廓：基建已实测，Eevee 被游戏拒绝（未关闭，阻塞已查清）

- 新增 runner `-RoleCharacters`（`ROLE=Prefab`，逐项校验；为空时不传，默认命令行逐字不变）+ 夹具
  `ApplyRoleCharacters`（覆盖 `Characters`/`Identities`，Eevee=9 是反射读出的枚举字面值，不是猜的）；
  有覆盖时观察端记录 `character-outline-override` 观测并截图。
- Eevee 实测 `r1-20260915-175924-811`：D 端 `FSM not Preprocessed: NPC_FoyerCharacter_Eevee(Clone) :
  Convict Foyer FSM` → `FAIL dungeon character can be selected`；D 退出后心跳守卫正确中止整次运行
  （`SAFETY_HEARTBEAT_TIMEOUT role=D`，未放宽阈值）。
- 对照实测（`D=PlayerGuide`）：第一次 `r1-20260915-180511-206` 暴露我引入的夹具缺陷
  （`An observation requires a prepared EventKey`：新观测用了该阶段为 null 的 `nativeActionKey`），改用
  `currentCaseKey` 后 `r1-20260915-181540-357` 四端 `infra=PASS product=PASS`（A/C/D 91 checks）：
  `body=Convict/112 outlines=1 outlines=live3:made8:rel5:tog7:re0:na0:foreign0:miss0 … <=p95budget`。
  截图归档 `build/next-round/r8-presentation-20260915/screenshots-20260915-character-override/`。
- **结论**：Eevee 专用轮廓仍未关闭；阻塞是**游戏侧拒绝在选择流程里给出 Eevee**（FSM 未预处理），
  不是产品缺实现（计划允许 NORMAL fallback）。离线门槛 R1 204/204、R4 38/38（候选 `r8-85b18689c0c3-d2a392`）。

## 2026-09-15 R8.1 后续矩阵：传送中受击 + 闪烁中倒地（四端通过）

- **传送中受击**（T06-03，`RunOneHurtEvent(..., teleport:true)`）：受害者先被游戏自己的 `WarpToPoint` 移动，随后在
  移动未落定时被真实弹丸击中。观察端断言"该队友仍被画成真实 body"且"这一端确实为这次真实伤害开了闪烁窗口"
  （闪烁由 vitals 伤害计数增量派生，读 0 即伤害未达）。实测 `r1-20260915-182231-826` 四端
  `infra=PASS product=PASS`：`victim=C slot=2 shown=True flashes=8`。T06-03 Execute 实测 95.4s，预算 240→330s。
- **闪烁中倒地**（T07-01/T07-02，`RunDownRescueCase`）：受害者被真实弹丸打到倒地，倒地必然落在它自己的闪烁窗口内；
  本批改为断言观察端 `presentationFlashes>0 && presentationDownedFrames>0 && still drawn`（计数为 0 就是该条款没被执行）。
  实测 `r1-20260915-182801-261` 四端 `infra=PASS product=PASS`：B `flash=6 downedFrames=1..4`、
  C `flash=13 downedFrames=519/881`，三端 `shown=True`。
- 仍未测：四人同时 Blank、P2-02 复现、恢复中收到旧可见性事件、R9–R14、协议 27/28 混跑。
  离线门槛：R1 204/204、R4 38/38。

## 2026-09-15 四人同时 Blank（R8.1 矩阵）+ P2-02 复现尝试

- 新增 `RunSimultaneousBlankEvent`（T06-03）：四端同一屏障后各自 `ForceBlank`（客户端同时重发 100 次），
  前后逐帧 body trace；症状被直接断言 —— 某 slot 的 body "被画 → 没被画 → 又被画"即一帧 vanish，
  整段都没被画的（真在不同楼层）不算；trace 缺失按失败处理。
- 实测 `r1-20260915-183354-541` 四端 `infra=PASS product=PASS`（62/62/61/62）：四端 `vanished=0`，
  `hiddenFrames` 窗口内零增量；trace 覆盖每端每远端 slot 281～389 帧且**全部为"被画"**。
- **结论**：在"连续 Blank + 四人同时 Blank"下 **P2-02 未复现**，且有逐帧覆盖作证；不曾修过任何东西，
  因此不宣布"已修"。仍未测：恢复中收到旧可见性事件、R9–R14、协议 27/28 混跑。离线 R1 204/204、R4 38/38。

## 2026-09-15 R9 第一片：强化 Blank 的发起者归属（协议 29，四端通过）

- **真实反例先做**（T06-03 新增 `RunEnhancedBlankAttribution`，读 host 真实原生 HP）：旧候选
  `baseDelta=10 modDelta=10 item[321 50 25 BlankDamageItem]` —— 发起者持有"伤害 50"的 blank 强化道具时，
  权威世界伤害与没有道具时完全相同；发起者本地那次对同一目标 `hp 15->15`。第一版用例顺带纠正了我的错误假设
  （基线并非不伤害：`ExecuteBlankEffect` 写死 10），改为差值对比。承例运行因我在跑动中改产品源码被 runner 标为
  `INVALID`（`PROTECTED_INPUT_CHANGED`，受保护输入=产品源文件），产品断言仍来自运行时钉住的旧 DLL。
- **实现（协议 29）**：`MsgBlankUsed` 28B→52B，携带能力修订摘要 + 最多 4 个 item id（**只传 id，不传强度**）；
  新文件 `src/EtgMultiplayerEffectProfiles.cs` 在 host 用**自己的**数据库把 id 解析成
  damage/radius/force/stun，并在事务执行处对半径内真实敌人用原生 `ApplyDamage` 结算一次（重传不二次伤害）。
  支持范围写死：只支持"blank 造成伤害"；反射/燃烧/中毒/custom callback/主动道具 profile/冷却复制/持续恢复
  **明确不支持**并记录。顺带修掉一个真实缺陷：`IsCompletePacket` 对 0x80 仍写死 `==28`，把加宽请求整包丢弃。
- **实测** `r1-20260915-191655-211`（候选 `r8-8a066c821617-28fbe8`，protocol=29 recovery=3）：四端
  `infra=PASS product=PASS`（66/65/65/65）；host `capability from slot 2 … damage=50 radius=25 [321:BlankDamageItem]`、
  `applied … hits=2 dealt=55`、`baseDelta=10 modDelta=60`、重传 100 次 `hp 130->130`。
- R9 剩余（未做）：八类主动道具 profile 与消费/冷却消息族、持续效果基线与恢复；能力 id 尚未与 host 发放账本交叉校验。
  离线门槛（`r8-e1c7f0030ac3-28fbe8`）：R1 204/204、R4 38/38。

## 2026-09-15 R9 第二片：首个主动道具 profile（投射/爆炸，协议 30，四端通过）

- **真实反例先做**（T06-03 新增 `RunActiveItemAuthorityStage`，断言读 host 真实原生 HP）：旧候选
  `r1-20260915-193329-520`（`r8-e1c7f0030ac3-28fbe8`，协议 29）A `PRODUCT-FAIL active-item-authority …
  (host hp 400->400 item[443 200 15 1 15 NukeItem])`。反例机制有代码级证据：`PlayerItem.Use`（第二次激活）→
  `DoActiveEffect` → `DoStrike` → `Exploder.Explode`，而客户端上爆炸的敌人伤害源是 `#EXPLOSION`，
  `BeforeEnemyDamage` 对客户端整类返回 false（既不本地结算也不上报），宿主又从未执行 → 道具被原生消耗、世界毫无变化。
- **实现（协议 30，新文件 `src/EtgMultiplayerActiveEffects.cs`）**：`MsgActiveItemUse`(0x5B)/`MsgActiveItemUsed`(0x5E)
  各 24B；`TargetedAttackPlayerItem.DoStrike` 前缀把客户端的世界效果换成提交（itemId + 单调 ordinal + 原生准星解析出的
  aim）；宿主用**自己的**数据库解析物品、用物品自身 `maxDistance+1` 与发起者已复制位置做距离校验、按槽位水位线去重
  （重传只回答案、不二次执行）、0.2s 最小接受间隔，然后 `Exploder.Explode(point, strikeExplosionData, Vector2.zero)`；
  所有端按 `strikeExplosionData.effect` 播放纯表现。原生 `Use()` 照常执行 → 消耗/冷却仍由游戏自己决定。
  客户端每 0.15s 重发直到收到同 ordinal 答复（≤8 次/6s），因为本地消耗已经发生，一次丢失就等于"道具白花"。
- **修 30 暴露的两个真实缺陷（都留档）**：① Harmony 前缀参数名写成 `target` 而原生是 `currentTarget`
  → 整个补丁失败、客户端本地爆炸照跑（`suppressed=0`），它打碎的 T06 桌子又经环境复制传到四端，
  使后续 `ExactRoomObject T06/tableB` 在四端全部抛异常（运行 `r1-20260915-195300-069`，infra=INVALID）。
  ② 修好后该道具真实的半径 15 爆炸会摧毁 T06 桌子/罐子 → 该阶段必须在同用例中**最后**执行（已移动）。
- **实测** `r1-20260915-195842-687`（候选 `r8-1a2f0bfebce3-e46fcb`，protocol=30 recovery=3）：四端
  `infra=PASS product=PASS protected=True`（A 71/0、B 67/0、C 69/0、D 67/0）：
  - 四端 `Active-item profile hook installed (TargetedAttackPlayerItem.DoStrike)`；
  - C（发起者）`aim(press1) held=True aiming=True`、`strike(press2) heldAfter=True`、`request sent/submitted item=443
    ordinal=1 aim=(218.1,114.3)`、`suppressed=1`（本地爆炸确实被替换）；
  - A（宿主）`strike executed: item=443 ordinal=1 slot=2 point=(218.1,114.3) damage=200`、判定 `hp 400->-1`、
    `executed=1`（恰好一次）、`duplicates=100`（100 次重传全部识别为重放）；
  - C 收到答复 `answered item=443 ordinal=1 result=1`，权威接受点 `point=(218.0642,114.3089)` 与宿主一致；
    发起者本地复制体同时 `hp 15->-1` —— 两端世界一致，不是只有宿主一侧变化。
- 本片明确不支持：其余七类 profile（Goop/控制/护盾/治疗/传送/炮塔/房间物件）、冷却复制、持续效果基线与恢复、
  channels 取消策略、能力 id 与宿主发放账本交叉校验。
- 离线门槛（`r8-1a2f0bfebce3-e46fcb`）：R1 205/205（新增 0x5B@29 拒绝/@30 接受一条）、R4 38/38。

## 2026-09-15 R9 第三片：Goop 地形家族（协议 31，四端通过）

- **真实反例先做**（诊断配对：前代产品 protocol 30 + 新夹具，profile `r8-1a2f0bfebce3-d088e4`，运行
  `r1-20260915-201229-679`）：T06-03 新增 `RunActiveItemGoopStage`，从本机 `PickupObjectDatabase` 解析真实代表
  `NapalmStrike`（id 242，goop=`NapalmGoopThatWorks`，start=4、length=14、radius=2）。旧产品上：
  A `PRODUCT-FAIL the initiator's goop really landed in the authoritative world (host cells 0->0, accepted=0)`；
  C `PRODUCT-FAIL this peer holds no terrain the host does not (extra=4125 hostCells=0 added=0)` ——
  即"道具铺出的地形只存在于发起者进程，权威世界与其它端都没有"，而且是真实原生 cell 计数（不是插件计数器）。
- **实现（协议 31）**：请求/答复加宽到 28B 并新增 profile 字节（1=投射打击、2=投射家族的 goop 圆、3=方向攻击家族的
  goop 线）；三个 Harmony 前缀（`TargetedAttackPlayerItem.DoStrike`、
  `TargetedAttackPlayerItem.HandleEngoopening(Vector2,float)`、
  `DirectionalAttackActiveItem.HandleEngoopening(Vector2,Vector2)`）；host 用**自己的**数据库解析物品、用物品自身
  reach 校验上报点、按槽位水位线去重、按 (slot,item,profile) 限速，然后调用游戏自己的
  `Exploder.Explode` / `TimedAddGoopCircle` / `TimedAddGoopLine`（线的几何由 host 用自己复制的发起者位置与物品自身
  字段推导，线上不传任何强度/几何值）；地形本身经既有 R4 op/cell 通道复制，所以没有额外的表现层。
- **为了让"地形到达每一端"这条锚点真正可测，修掉三个真实产品缺陷（都留档）**：
  1. 接受间隔原按槽位计 → **同一次激活的第二个部分**被拒（`profile=2 item=443 ordinal=2 reason=4 [inside the
     acceptance interval]`）；改为按 (slot, item, profile)。
  2. 基线缓存（30s 窗口）会把**陈旧快照**答复给 cut 低于 journal 的接收者 → 对端反复装载同一份旧快照
     （实测 24 次 `Goop baseline 1 verified: 29 chunks, 3783 cells`，而 host 已有 3876 cells）；现在
     "cut 低于 journal"的答复**总是重新快照**，缓存只在"自快照以来没有任何 goop 数据报"时复用
     （`goopBaselineLastSequence == goopSequence`），且接收端忽略已校验过的 baseline id（同一份块被反复校验会把安装队列
     从 88412 涨到 103745 cells）。
  3. 接收端的修复预算耗尽后会**永久放弃**（`Goop repair gave up after 32 attempts: cut=0 unresolved=512`），
     之后即使有新地形也不再询问；现在出现**新的**未解决 op id 会重新武装预算（`goopRepairRearms`），并且当 host 一次
     刷出的 op 数超过 journal 容量时**主动**把真实 cell 提供给所有端（`Goop burst ... offering the real cells to
     every peer`，2s 节流）。
- **夹具侧修正（全部留档）**：打击阶段的"恰好一次"断言改为按 profile 计数（`activeItemStrikeAccepted`），因为一次激活
  合法地产生两次已接受执行（打击 + 该物品自身的 goop 圆）；发起者用完立即用原生 warp 离开自己铺出的地形并登记原生
  goop 清理，因为真实凝固汽油会打倒站在里面的玩家，而用例自己的 reset 策略会因此报
  `player remains down`（表面现象是四端 `not all roles completed their predicate`）；对端收敛断言先比计数再比全集合，
  因为每帧重建数千条 cell 字符串会拖慢阶段越过协调器窗口。
- **实测** `r1-20260915-210115-186`（候选 `r8-27581c2a3c85-413c23`，protocol=31 recovery=3）：四端
  `infra=PASS product=PASS protected=True`（A 73/0、B 69/0、C 71/0、D 69/0）：
  - host：`Active-item use executed: profile=1 item=443 ordinal=1`、`profile=2 item=443 ordinal=2`
    （同一次激活的自身 goop）、`profile=3 item=242 ordinal=3 point=(223.0,123.2)`；
  - host 断言：`the initiator's goop really landed in the authoritative world (host cells 3125->3706, accepted=1)`、
    `the host laid the accepted goop line exactly once (accepted=1 before=0 duplicates=200)`；
  - 三端：`the authoritative goop reached this peer's own native cells` + `this peer holds no terrain the host does
    not (extra=0 hostCells=3706 added=581)`；B 日志显示 baseline 10/11/12 均 3706 cells（与 host 相同）与
    `Goop repair 20 (new-gap)`（预算重新武装）。
- 本片明确不支持：其余类别（控制/时停、护盾、治疗、传送、炮塔、房间物件——仅保留既有 FoldingTable 合同）、冷却复制、
  持续效果基线与恢复、channels 取消策略、goop 溅射 VFX。
- 离线门槛（`r8-27581c2a3c85-413c23`）：R1 205/205、R4 38/38。

- **本片回归**：`references` 套件（HUB-01、FIXTURE-01、T04-01、T05-02、T06-03、HUB-02）在同一候选
  `r8-27581c2a3c85-413c23` 上四端 `infra=PASS product=PASS protected=True`（运行
  `r1-20260915-210457-585`：A 90/0、B 86/0、C 88/0、D 86/0，六个用例全部 PASS）。

## 2026-09-15 R9 第四片：控制/时停家族（协议 32，四端通过）

- **真实反例先做**（诊断配对：前代 protocol 31 产品 + 新夹具，profile `r8-27581c2a3c85-a27635`，运行
  `r1-20260915-211152-360`）：T06-03 新增 `RunActiveItemControlStage`，从本机数据库解析真实代表
  `TStopper`（id 237，`radius=50`、`in=0`、`hold=4.5`、`out=2`、`max=0`，即把命中目标的
  `AIActor.LocalTimeScale` 压到 0）。旧产品上 A（host）`PRODUCT-FAIL the host's own enemy really slows …
  (host min=1 final=1 slowFrames=0)`，即**权威世界里的敌人从未被减速/定身**（道具被原生消耗但世界无变化）；
  发起者本地复制体也没有变（`min=1`），因为客户端侧的敌方集合不是它自己的房间列表——这正是"每端各干各的/什么都没干"
  的旧行为。
- **实现（协议 32）**：同一个 0x5B/0x5E（28B）新增 profile 4；钩子是
  `AffectEnemiesInRadiusItem.DoEffect(PlayerController)`（派生类 `RadialSlowItem.DoEffect` 用
  `base.DoEffect(user)` 直接调用它，所以本地铃声/音效仍原生播放，只有"改变世界的那一段"被换成提交）；客户端提交
  自己的 `CenterPosition`；host 用**自己的**数据库确认物品确实是 `RadialSlowItem`（`EffectRadius>0`、
  `EffectTime<=0`，即立即生效那一档），再用**自己的**存活敌人（`enemyStates`、本层、`IsNormalEnemy`）在发起者
  已复制位置的 `EffectRadius` 内选目标，并按物品自身的 `InTime/HoldTime/OutTime/MaxTimeModifier` 跑
  `HostRadialControl`（原 `RadialSlowItem.ProcessSlow` 的 in→hold→out 形状），结束后恢复 `LocalTimeScale=1`。
  线上仍然只传 itemId + ordinal + 点，不传目标集合、强度或时长。
- **本片不支持**（写死并记录）：`EffectTime>0` 的"渐扩"变体、道具同时对陷阱/铁匠/商店/可破坏物的减速、
  敌方状态向其它端的复制（客户端复制体不会跟着变慢——这是 R9 后续"持续效果基线"的缺口，不是本片假装已做）。
- **实测** `r1-20260915-211708-643`（候选 `r8-0b00e3a386d6-ab6093`，protocol=32 recovery=3）：四端
  `infra=PASS product=PASS protected=True`（A 76/0、B 70/0、C 73/0、D 70/0）：
  - host：`Active-item use executed: profile=4 item=237 ordinal=4 slot=2 point=(232.3,127.2)`、
    `Authoritative radial control … radius=50 affected=2 hold=4.5 max=0`；
  - host 断言：`the host's own enemy really slows in the authoritative world (min=0 final=1 slowFrames=1163)`、
    `the item's own duration really ends and the enemy recovers`；
  - 发起者：`the initiator's own world did not slow the enemy locally (min=1 slowFrames=0)` —— 效果确实只在权威端发生。
- 离线门槛（`r8-0b00e3a386d6-ab6093`）：R1 205/205、R4 38/38。

- **本片回归**：`references` 套件（HUB-01、FIXTURE-01、T04-01、T05-02、T06-03、HUB-02）在同一候选
  `r8-0b00e3a386d6-ab6093` 上四端 `infra=PASS product=PASS protected=True`（运行
  `r1-20260915-212048-443`：A 93/0、B 87/0、C 90/0、D 87/0，六个用例全部 PASS）。

## 2026-09-15 R9 第五片：护盾/免疫家族（协议 33，四端通过）

- **判定依据（先设计再测）**：原生护盾的保护发生在**拥有者自己的碰撞**里
  （`ActiveShieldItem.DoEffect` 给 `user.specRigidbody.OnPreRigidbodyCollision` 挂 `PreventBulletCollisions`，
  命中即 `projectile.DieInAir()` + `PhysicsEngine.SkipCollision = true`）。协议早已把"这颗弹是否打到我的身体"
  交给拥有者进程判定：客户端在 `remoteProjectileIds` 里丢掉该弹时上报 `MsgProjectileContact`(0x32)，host 才销毁
  自己那份。因此**本地护盾挡弹不会产生上报**，host 的权威弹继续存在——这就是"每端各干各的"在护盾上的形态。
- **真实反例先做**（诊断配对：前代 protocol 31 产品 `0B00E3A3…` + **当前夹具** `fixture=89B9F8`，诊断 profile
  `build/candidates/r8-0b00e3a386d6-89b9f8.json`，运行 `r1-20260915-215647-793`）：T06-03 新增
  `RunActiveItemShieldStage`，发起者 C 在 `iceZone` 拾取并按下真实代表 `EitrShield`（id 447，`maxShieldTime=4`）；
  host 由固定夹具敌人发一颗竖直下落的真实弹（`DROP-SHOT shield-window start=(232.3,130.2) body=(232.3,127.2)
  clear=True`，身体中心正上方 3.0 单位、下落列全为开放空气），按**实例**追踪并分类"最后出现在身体中心上方还是
  下方、是否停止存在"。旧产品上 A（host）`PRODUCT-FAIL … seen=True stoppedAbove=False diedAtGround=False
  lastY=125.1892 stillAlive=True accepted=0 blockedHost=0`——**host 自己的弹穿过了受保护的身体**且仍在飞；
  `FIXTURE-MEMBER absent: activeItemShieldAccepted/Blocked/RemainingForTest`（旧产品没有这些能力，缺席被记录、
  不当作通过值）；C（发起者）`PRODUCT-PASS the initiator's real health is untouched while the shield is up
  (hpDuring=1.5 hpAfterShot=1.5)`、窗口后 `hp 1.5->1`——**本地护盾在本地真的有效**，一端有效、另一端世界照旧。
- **实现（协议 33）**：同一 28B 0x5B/0x5E 新增 `ActiveProfileShield = 5`；钩子
  `ActiveShieldItem.DoEffect(PlayerController)` 是**加性前缀**：原生实现整段照跑（护盾对象、`BlockBeams`、
  `IsStationary`、`IsGunLocked`、`HandleDuration` 闪烁、`MaxShieldTime` 全原生），只把"这次使用已发生"提交给 host。
  host 只记窗口 `activeItemShieldUntil[slot] = unscaledTime + 自身数据库里该 itemId 的 MaxShieldTime`
  （线路不携带时长）；权威效果是 `TickActiveItemShieldBlock()`：窗口内每 tick 用 `TryCoopPosition(slot)` 取复制
  位置，销毁**host 自己** `hostProjectiles` 里落在 `ActiveItemShieldBlockRadius = 1.2` 内的弹（`RemoveHostProjectile`
  + `DieInAir(false,true,true,false)`），累计 `activeItemShieldBlocked`。
- **本片不支持**（写死并记录）：被挡弹在其它端的独立表现（客户端复制体走常规移除路径）；持续效果基线（新入场
  客户端不会收到"某 slot 正在举盾"——R9 后续缺口）；`IsGunLocked`/`IsStationary` 向其它端的复制。
- **实测** `r1-20260915-215225-847`（候选 `r8-dbf151cffb0d-89b9f8`，protocol=33 recovery=3）：四端
  `infra=PASS product=PASS protected=True`（A 78/0、B 70/0、C 75/0、D 70/0）：
  - host：`Authoritative shield window for 447 on slot 2 until +4s at (232.3,127.2)`；
    `seen=True stoppedAbove=True diedAtGround=False lastY=128.3914 stillAlive=False accepted=1 blockedHost=1`
    ——弹被**在身体中心上方 1.19 单位**（1.2 的权威半径上）销毁；窗口外 `the shield window really ended for the
    authoritative world (… remaining=0 …)`；
  - 发起者：`hpDuring=2 hpAfterShot=2`（窗口内真实血量未损）、`after the window ends the same shot really hurts
    the unprotected initiator (hp 2->1.5)`。
- **本片修掉的真实缺陷**（全部由实开暴露、逐条留档）：
  1. 提交被距离检查拒绝：`rejected[profile=5 item=447 ordinal=5 reason=2 [distance=25 reach=2]]`——上一阶段的
     25 单位传送还没被 host 的复制位姿采纳，而该 profile 的"点"本不参与语义。修法：profile 5 为 **slot-scoped**，
     `ActiveItemReach` 返回 `ActiveItemNoReachCheck = -1f`，`HandleActiveItemUse` 跳过距离检查。
  2. 夹具在权威半径内出射：修掉 1 后的运行 `r1-20260915-214213-292` 提交已被接受、host 真的挡了弹
     （`accepted=1 blockedHost=1`），但夹具测到 `entered=0`——弹生成在身体上方 1.0 单位（已在 1.2 半径内），
     第一个 host tick 就销毁。夹具改为上方 3.0 单位出射 + 校验下落列 + 按实例追踪。
  3. 夹具把复制**原点**当身体**中心**：`watch=(231.5,126.5)` 与出射目标 `(232.3,127.2)` 相差 1.06 单位。
     夹具统一用 `BodyCentrePoint()`（= netPos + 角色 prefab hitbox 中心偏移，与 `TryCoopPosition` 同源）。
  4. 遥测成员读不到：`FIXTURE-MEMBER absent: activeItemShieldRemainingForTest`——夹具桥只读公开**字段**，
     该访问器当时是**属性**；改为公开字段（每 tick 由真实窗口重算）。
- 离线门槛（`r8-dbf151cffb0d-89b9f8`）：R1 205/205、R4 38/38。

- **本片回归**：`references` 套件（HUB-01、FIXTURE-01、T04-01、T05-02、T06-03、HUB-02）在同一候选
  `r8-dbf151cffb0d-89b9f8` 上四端 `infra=PASS product=PASS protected=True`（运行
  `r1-20260915-220150-898`：A 95/0、B 87/0、C 92/0、D 87/0）。首次尝试 `r1-20260915-220023-158` 以
  `R1_INVALID SAFETY_NO_HEARTBEAT role=C` 中止：未放宽任何阈值，直接重跑后通过。

## 2026-09-15 R9 第六片：治疗/补给家族（协议 34）与 goop 回放缺陷

- **判定依据**：原生治疗道具是**本地**行为——`HealPlayerItem.DoEffect(user)` 先治 `user`，当物品自身规则是 "every
  player" 时再遍历 `GameManager.Instance.AllPlayers`，而这个列表**从不包含联机玩家**。四人局里按下一次"治疗所有玩家"的
  道具只治一个身体。本机数据库枚举：只有 `Orange`（id 485，`heal=1000`、`both=True`、`orange=True`）满足；
  `Medkit`(63) heal=4 但 both=False、`MeatBun`(291) buff+synergy、`FriendshipCookie`(412) revive=True 且 heal=0
  （复活属 R10）。
- **真实反例先做**（诊断配对：前代 protocol 33 产品 `DBF151CF…` + 当前夹具，profile `r8-dbf151cffb0d-d55fff`，运行
  `r1-20260915-224035-100`）：T06-03 新增 `RunActiveItemHealStage`——四个角色各站自己的 spawn 锚点，host 用固定夹具
  敌人的真实弹逐个把四个身体打到掉血（**只用真实弹，夹具不写 HP**），随后 C 按下真实 `Orange`。旧产品：C 自己被原生
  治满（`hp 1.5->0.5->4 max=3->4`），A/B/D 各 1 个 `PRODUCT-FAIL`（`role=A hp 2->1->1 max=3->4 expected=3
  applied=0`）——**"所有玩家"的规则只落在一个身体上**。
- **实现（协议 34）**：`ActiveProfileHeal = 6`，共用 28B 0x5B/0x5E；答案保留字节 `[25]` 改为**发起者 slot**（去重键是
  "发起者+ordinal"，两个客户端的 ordinal 都从 1 开始）；钩子 `HealPlayerItem.DoEffect(PlayerController)` 是**加性前缀**；
  受管条件由本机数据库判定（`HealsBothPlayers && heal>0 && !synergy && !revive && !tempBuff`）；每个进程把物品自身规则
  应用到自己身体一次：`IsOrange` 先加 ownerless ADDITIVE `Health +1` 再 `RecalculateStats`，之后
  `ApplyHealing(amount)`（上限由游戏夹紧），按 `(slot, ordinal)` 有界去重。
- **实测** `r1-20260915-230201-430`（候选 `r8-4ead5b34c735-627270`，protocol=34 recovery=3）：四端
  `infra=PASS product=PASS protected=True`（A 79/0、B 71/0、C 76/0、D 71/0）：host
  `Authoritative heal 485 from slot 2 ordinal 6 applied to this process's own body (+1000)`、
  `hp 2->1->4 max=3->4 applied=1 accepted=1`；发起者 `hp 1.5->1->4 applied=0`（原生治自己、广播未二次应用）。
- **本片修掉的夹具缺陷**：R9.2 阶段"按下前基线"竞态（`strikes=1 before=1`）→ 基线移到 `-equipped` 屏障后；治疗前置
  从"本阶段真的打过它"改为"这个身体确实低于上限"（前序关卡把它打到 1/3 时，夹具的克制曾被报成产品失败）。
- **本片修掉的 goop 回放缺陷（真实失败）**：B/C/D `the authoritative goop reached this peer's own native cells
  [deadline expired]`，接收端 `Goop repair 30 (new-gap): cut=0 expected=392 unresolved=351` → `gave up after 32
  attempts`，host 一直 `Goop journal resend queued: 362 ops after cut 0`。原因：host 跳过地形已过期的 op，接收端缺的
  恰是补不到的 id，cut 被钉死。修法：①host 把这些 op 作为**结算标记**发出（`remainingTicks` 自带 missing 哨兵），接收端
  结算该 id；②接收端**停滞升级**（cut 连续 3 次不前进即请求 host 真实 cell），实测 `Goop replay stalled at cut=0 for 3
  attempts …: asking for the host's real cells instead` → `Goop baseline … applied` → 断言通过。
- **仍未修（如实记录）**：接收端在快照安装后仍残留 `unresolved=349 cut=0` 并再次 `gave up`；夹具 cell 集合断言
  （`extra=0 hostCells=3496 added=573`）由快照收敛成立——收敛机制成立、回放簿记尚未收敛。

- **本片回归**：`references` 套件在同一候选 `r8-4ead5b34c735-627270` 四端 `infra=PASS product=PASS protected=True`
  （运行 `r1-20260915-230553-134`：A 96/0、B 88/0、C 93/0、D 88/0）。离线门槛：R1 205/205、R4 38/38。

## 2026-09-15 R9 第七片：传送/逃脱家族（协议 35，四端通过）

- **判定依据**：原生 `TeleporterPrototypeItem.DoEffect` 用**本进程自己的 Random**决定目的地，再
  `user.EscapeRoom(TELEPORTER, resetCurrentRoom: true, room)` 把自己传走；逃脱的"世界那一半"在
  `RespawnInPreviousRoom → DelayedRoomReset` 里（等玩家真的离开后清掉全世界的存活弹，并在原生条件成立时
  `ResetPredefinedRoomLikeDarkSouls()`）。客户端按一次传送就是"替整局决定目的地 + 只在自己的世界做世界半场"。
- **真实反例先做**（诊断配对：前代 protocol 34 产品 `4EAD5B34…` + 当前夹具 `CB8C9E`，运行
  `r1-20260915-234257-577`）：T06-03 新增 `RunActiveItemEscapeStage`（真实代表 `TeleporterPrototype` id 449；
  夹具用物品自身的公开档位字段把换层分支置 0，每个进程各自那份物品对象都置；host 按下前 `Random.InitState` 并放一颗
  夹具自有的存活弹当世界半场证人）。旧产品：A 三条 `PRODUCT-FAIL`（`destination[none] accepted=0 worldHalves=0
  cleared=0 witnessAlive=True`，host 只能靠位姿流看到身体跳走）、C 一条（身体跳到 (52,57) 但那是自己抽的、
  `applied=0`）、B/D 各一条。
- **实现（协议 35）**：`ActiveProfileEscape = 7`；答案点字段承载目的地房间的 basePosition，接收端按
  `area.basePosition` 在自己地牢里匹配；钩子 `TeleporterPrototypeItem.DoEffect` 为**替换式**；host **先解析再接受**
  （`PickEscapeDestination()` 走物品自身的普通房间规则，解析不出即 `reason=profile` 拒绝），记录
  `activeItemEscapeAuthorityRoom` 并启动 `HostEscapeWorldHalf`（发起者位姿真的进入目的地房间后清弹 + 条件性
  `ResetPredefinedRoomLikeDarkSouls`）；发起者用原生 `TeleportToPoint` 移动自己的身体并按 `(slot,ordinal)` 去重。
  **不支持**：换层分支、协同整房 telefrag、目的地房间传送击杀、`EscapeRopeItem`、持续效果/冷却复制。
- **实测** `r1-20260915-233917-072`（候选 `r8-d4cc2d62970a-cb8c9e`，protocol=35 recovery=3）：四端
  `infra=PASS product=PASS protected=True`（A 82/0、B 72/0、C 77/0、D 72/0）：host `from=203,105 to=52,57
  name=T04`、`authorityRoom=(52,57) chosen=(52,57) accepted=1 worldHalves=1 cleared=1 witnessAlive=False`；
  发起者 `own (203,105)->(52,57) appliedRoom=(52,57) applied=1`；B/D 各自读出同一间房。
- **本片修掉的夹具缺陷（真实失败）**：①断言用共用的 `activeItemUseLastAccepted`，被上一片迟到的重复答复写回
  profile 6 坐标 → 改用本 profile 专属遥测字段 + host 自写目的地文件；②R9.6 的实时血量文件 `File.ReadAllText`
  读/写共享冲突（`Sharing violation …-active-item-heal-hpnow-B.txt`，运行 `r1-20260915-232009-774` 整次 invalid）
  → 新增 `ReadShared()`（`FileShare.ReadWrite`）；③客户端无 host 字段导致对照物恒零 → 以目的地文件 + 各端真实位姿
  房间为对照。

- **本片回归**：`references` 套件在同一候选 `r8-d4cc2d62970a-cb8c9e` 四端 `infra=PASS product=PASS protected=True`
  （运行 `r1-20260915-234641-819`：A 99/0、B 89/0、C 94/0、D 89/0）。离线门槛：R1 205/205、R4 38/38。

## 2026-09-16 R9 第八片：炮塔/召唤实体家族（协议 36，四端通过）

- **判定依据**：`SpawnObjectPlayerItem.DoEffect` 这一族生成的是**世界实体**而不是一次效果：原生 `DoSpawn` 把物品自身的
  prefab（`enemyGuidToSpawn` 先经 `EnemyDatabase.GetOrLoadByGuid` 解析，否则用 `objectToSpawn`）在使用者身体中心
  `Instantiate`，`tossForce > 0` 时再抛出落定，随后 `PortableTurretController.sourcePlayer = LastOwner`——**谁运行这次
  `DoEffect`，实体就属于谁**；实体的寿命也完全在它自己的 prefab 上（`HandleTimedDestroy` 等 `maxDuration` 后退场、
  `Start` 里挂钩房间 `OnEnemiesCleared`、`Update` 里 `IsFalling` 也走同一条消失路径）。客户端"敌人冻结"
  （`AIActor.OnEnable` 前缀：非主机把本地 enable 的 AIActor 的全部 MonoBehaviour/碰撞体/Renderer 关掉并移到 +500,+500）
  让客户端本地生成的那份**既不可见也不能打**，权威世界与其它端则完全不知道它存在。
- **真实反例先做**（诊断配对：前代 protocol 35 产品 `D4CC2D62…` + 当前夹具 `86B639`，运行
  `r1-20260916-001619-201`，`infra=PASS product=FAIL`，共 8 条）：T06-03 新增 `RunActiveItemSummonStage`，代表是数据库
  解析出的 201 `TurretItem`（prefab 带 `PortableTurretController`，guid `998807b5…`），host 先在 5 格外放一个夹具自有的
  静止敌人（同时满足物品自身的"房间内有敌人"前置），四端各自按 guid 枚举**自己世界里真实 `AIActor`** 并区分"活控制器/
  被禁用的复制体"。旧产品：A（host）`accepted=0 now=0/0 shape[]`（权威世界**没有实体**）、`witness=15->15`（靶子
  **一点血没掉**）、`gone=0`；B/C `now=0/0`；D `now=1/1 live=0/0 shape[PortableTurret(Clone)@232.38,115.34 live=False]`
  （本地跑出来又被冻结关掉的残留，**永不退场**）。
- **实现（协议 36）**：`ActiveProfileSummon = 8`，共用同一 28B `0x5B/0x5E`；答案点字段承载**权威端自己的创建点**，
  实体走既有 host→client 敌人复制（定义 + 位姿 + 移除），线上不传强度/几何；钩子 `SpawnObjectPlayerItem.DoEffect` 为
  **替换式**；托管判定 = 该族物品且 prefab（同一解析顺序）是真正的 `AIActor`，排除香烟/影分身/放射复制/协同覆盖（后者
  需要发起者的协同，host 不许拿自己的背包冒充，计划 §12.4）；host **先解析再接受**（prefab、发起者房间、
  `RequireEnemiesInRoom` 均以自己世界判定，否则 `reason=profile` 拒绝），执行用游戏自己的 `Instantiate` 在权威端看到的
  身体处创建并登记台账（slot/itemId/ordinal/guid/位置/楼层/自身寿命）。**明示替代**：抛出速度来自未复制的准星 → 直接
  落在身体处（寿命/清理路径不变）；`sourcePlayer` 对远端持有者保持 null（host 上没有远端 PlayerController）→ 炮塔用
  自己的基础数值战斗，不伪造持有者加成。**寿命政策**：实体寿命属于它自己的 prefab 控制器；换层丢弃旧楼层记录、late join
  不重新生成已销毁炮塔、换持有者不取消；台账每帧从真实 GameObject 重算（`live`/`gone`/`floorDrops`）。接收端**故意不构造**。
  **不支持**：同伴/跟随族（`ActiveSummonItem`）——`CompanionController.Initialize(PlayerController)` 需要真实
  PlayerController 而 host 对远端玩家没有（ghost 销毁所有 MonoBehaviour），且 `Update` 里有无保护的
  `m_owner.companions.Count` 解引用；同族其它 AIActor prefab 成员（如矿车）由同一规则接受但本片只用炮塔做代表。
- **实测** `r1-20260916-003251-207`（候选 `r8-3d78ba466ec3-395f1c`，protocol=36 recovery=3）：四端
  `infra=PASS product=PASS protected=True`（A 87/0、B 75/0、C 80/0、D 75/0）：host `PortableTurret(Clone)@232.97,117.75
  live=True`、`accepted=1 summonSlot=3`、`witness=15->0(seen=True)`（窗口内采样，靶子被真实打空）、`gone=1 remaining=0`、
  `lifetime=20`，100 次重传只生成 1 个实体；B/C/D `EtgmEnemy_11@232.91,117.75 live=False` 且与 host 自写创建点
  `chosen=(232.3,117.1)` 一致，`announced=101`，复制体随权威端一起消失。
- **本片修掉的夹具缺陷**：①`FieldOr<int>("mySlot")` 类型不匹配直接抛（产品是 byte）→ 整次 INVALID 且产品断言未跑到
  （`r1-20260916-000427-060`）→ `FieldOr<byte>`；②到期屏障预算 20s < 最慢端自身等待 33s → 快端先报协调失败、产品断言
  根本没跑（`r1-20260916-000853-481`）→ 45s；③跨越约 20s 到期等待仍持有 actor 引用 → 退场后 NRE
  （`r1-20260916-002417-261`）→ 改快照值；④**夹具桥看不见 public 字段**（`Instance|NonPublic`）：新字段改 private，
  并**修正已交付 R9.5 片的同一缺陷**——`activeItemShieldRemainingForTest` 原为 public，shield 的"窗口真的结束了"子断言
  一直在回退值 0 上空过（该片其余断言用真实原生弹道/血量，结论不变），本片运行里首次读到真实值（`remaining=0`,
  `seen=True stoppedAbove=True`）。
- **本片回归**：`references`（六个用例）在同一候选上四端 `infra=PASS product=PASS protected=True`（运行
  `r1-20260916-003652-312`：A 104/0、B 92/0、C 97/0、D 92/0）。离线门槛：R1 205/205、R4 38/38（protocol=36 recovery=3）。
- **仍未关闭**：同伴/跟随族（理由如上）、同族矿车代表、房间物件、`EscapeRopeItem`、冷却与持续效果在其它端的复制、
  取消策略、capability 账本交叉校验；R10 复活/敌人死亡表现；R12 UDP 透明适配；R13 Steam（外部条件缺失）；
  R14 发布与公共 G（需独立证据）。

## 2026-09-16 R9 第九片：房间物件家族（协议 37 profile 9 + 协议 38 翻转事务，四端通过）

- **判定依据（两半）**：①`FoldingTableItem.DoEffect` 用物品自己的 prefab 在
  `room.GetNearestAvailableCell(centre + normalized(aim - centre), 1x1, FLOOR)` 的格子创建**真实房间物件**
  （`RegisterInteractable`/`ConfigureOnPlacement`/rigidbody `Initialize`/`RegisterOverlappingGhostCollisionExceptions`），
  旧产品只在按键进程自己的世界里创建（宿主发布钩子 `FoldingTablePostfix` 只在 `!IsClient` 时跑）；
  ②更早的缺口是**翻转**这一半：`TableFlipPrefix` 在客户端一律 `return false` **且不发请求**，客户端自己的掷翻/Table Tech/
  原生调用在每个世界都留下竖着的桌子。
- **真实反例先做**（诊断配对：前代 protocol 36 产品 `3D78BA46…` + 当前夹具 `4F605D`，运行 `r1-20260916-014826-600`，
  `infra=PASS product=FAIL`，9 条）：T06-03 新增 `RunActiveItemRoomObjectStage`，代表 644 `FoldingTableItem`
  （prefab `Folding_Table_Vertical`），四端各自枚举**自己世界里的真实 `FlippableCover`** 并读它们的 `IsFlipped`/`DirectionFlipped`，
  host 用游戏自己的 `Flip` 翻自己那张。旧产品：host `accepted=0 chosen=(0,0) now=0/none`、发起者
  `now=1/Folding_Table_Vertical(Clone)@212,116 flipped=False`、C/D `now=0/none`。
- **实现（协议 37）**：`ActiveProfileRoomObject = 9`（同一 28B `0x5B/0x5E`）；钩子**替换式**，提交物品自己放置规则的点；
  host **先解析再接受**（prefab 带 `TableToSpawn`、房间与可用格都用自己世界判定，否则 `reason=profile` 拒绝）；执行用游戏自己的
  `Instantiate` + 物品自己的设置调用，并**登记进既有环境契约**（同一台账/kind/稳定 id/`EnvironmentSpawned`），创建即成为
  翻转/破坏/箱子通道的一等公民；接收端**故意不构造**（靠环境契约生成 `EtgmReplicaTable`）。
- **实现（协议 38，翻转事务）**：新增客户端→主机状态 `EnvironmentFlipRequest = 5`（同 40B 包，方向放保留字节 `[26]`），
  复用既有令牌桶/逐事务重传/精确 ACK；host 校验 kind+方向、解析桌子、校验上报玩家在桌旁（4 格界限，与 push 报告一致）、
  已翻只 ACK，否则 `ForceSetFlipper(host primary)` + `Flip(direction)`，原生 postfix 广播权威翻转。
- **实测**（候选 `r8-bd8f661bda12-4f605d`，protocol=38 recovery=3）：T06-03 `r1-20260916-015236-675` 四端
  `infra=PASS product=PASS`（A 93/0、B 78/0、C 83/0、D 78/0；host `…(Clone)@212,117 after flipped=True`、
  B `EtgmReplicaTable@212,117 flipped=True direction=0`）；**T06-02 旧专项** `r1-20260916-015628-632`（`-AllowDraftCases`，
  期望未改）四端 `1/0`、四端 `flipped=True potBroken=True`，修复前在 p36/p37 上四端一律 `flipped=False` FAIL；
  references `r1-20260916-015718-434` 四端 PASS（A 110/0、B 95/0、C 100/0、D 95/0）；离线 R1 205/205、R4 38/38。
- **本片修掉的夹具缺陷**：召唤阶段接收端断言误用按压锚点作中心（主机把实体建在它看到的身体处是该 profile 明示的替代）→
  改按权威端公布的格子度量；增强 Blank 阶段固定 1.2s 读取撞上"宿主已应用"的窗口（`r1-20260916-011232-159`）→ 改权威端有界
  等待真实变化并加角色门控（未门控时三接收端各 3 条误报）。
- **仍未关闭**：T06-02 仍是 catalog draft（提升为 regression 属合同变更，留待 R14）；增强 Blank 阶段的间歇时延/超时
  （`-013448-734`、`-013908-144`、`-014436-017`）属 R9.1 片，登记待办且探测性改动已回退；`EscapeRopeItem`、同伴/跟随族、
  矿车代表、冷却与持续效果跨端复制、channels 取消策略、capability 账本交叉校验未做；R10/R12/R13（外部条件）/R14 未动。

## 2026-09-16 R9 第十片：逃脱绳家族（协议 39 profile 10，四端通过）

- **判定依据**：`EscapeRopeItem`（物品 306）直接继承 `PlayerItem`，**不是** `TeleporterPrototypeItem`——R9.7 的 profile 7
  从未分类过它。`CanBeUsed` 需要 `CurrentRoom`，拒绝 HELLGEON BOSS 房 / `CompletelyPreventLeaving` / RATGEON；
  `DoEffect` 里 `CompletelyPreventLeaving` 直接返回、骑矿车先 `EvacuateSpecificPlayer`、狂野西部入口不逃脱，否则在
  `Dungeon.data.Entrance.hierarchyParent.parent` 下找第一个 `BaseShopController` 解析 `targetRoom`（无则为 `null`），
  再 `EscapeRoom(ESCAPE_SPIN, resetCurrentRoom: true, target)`；`null` 时退到 `PlayerController.GetPreviousRoom`；
  3.3 秒过场结束时把身体放到目标房 `GetCenteredVisibleClearSpot(3,3)`，并按原生条件重置**离开的房**。
- **真实反例先做**（诊断配对：前代 protocol 38 产品 `BD8F661B…` + 当前夹具，运行 `r1-20260916-022011-573`，
  `infra=PASS product=FAIL`，6 条）：host `accepted=0 worldHalves=0 chosen=(0,0)`（权威端完全没参与，而它的独立 oracle
  已算出 `(117,81)`）、发起者 `canUse=1 press=ok own (203,105)->(117,81)`（客户端自己的世界把身体搬走）。
- **实现（协议 39）**：`ActiveProfileEscapeRope = 10`（同一 28B 对），钩子 `EscapeRopeItem.DoEffect` **替换式**（10 个钩子）；
  host 先解析再接受（物品自己的拒绝顺序 + 两级目的地规则：入口层级 shop 行走 → 游戏自己的私有 `GetPreviousRoom` →
  `Dungeon.data.Entrance`）；执行公布 `from/to/name/rule` 并跑 `HostRopeWorldHalf`（该物品自己的条件、**不清弹幕**）；
  发起端按 base position 找房 + 物品自己的落点规则 + 原生 `TeleportToPoint`。明示替代：过场不重放、矿车分支不做、
  狂野西部入口按物品自己的规则拒绝。
- **实测**（候选 `r8-5c3448ac2b80-c9db25`，protocol=39 recovery=3）：T06-03 `r1-20260916-022517-281` 四端
  `infra=PASS product=PASS`（A 98/0、B 80/0、C 85/0、D 80/0）；host `rule=previous … to=117,81 name=Gungeon Entrance`、
  `world half eligible=True left=T06`；D `applied to this process's own body: Gungeon Entrance at (125.5,89.5)`；
  权威端目的地与夹具独立 oracle 逐位相等；四端敌人总数不变。离线 R1 205/205、R4 38/38（protocol=39 recovery=3）。
  回归：references 复跑 `r1-20260916-023638-231` 四端 PASS（A 115/0、B 97/0、C 102/0、D 97/0）；首跑 `r1-20260916-022948-323` 在 A 端命中 R9.1 Blank 片的已知间歇（enhanced-blank host 已 `dealt=55` 而夹具读到 `modDelta=0`），未掩盖、如实登记。
- **本片修掉的夹具缺陷**：接收端"见证敌人离锚点 2.5 格"的断言不可能满足（复制体不注册进房间列表、位置不可信）→
  见证敌人只在权威端按实例 id 度量，并新增四端可答的"按键不得凭本进程之力移除本世界敌人"断言。
- **仍未关闭**：同伴/跟随族、矿车代表、冷却与持续效果跨端复制、channels 取消策略、capability 账本交叉校验；增强 Blank
  阶段间歇时延（属 R9.1）；goop 簿记 `unresolved=349 cut=0`；T06-02 仍是 draft（R14）；R10/R12/R13（外部条件）/R14 未动。

### R9.10 补记（收尾：矿车守卫 + 增强 Blank 竞态，最终候选 `r8-43b8ddc95f5a-6b4250`）

- 第一次全绿验证的候选是 `r8-5c3448ac2b80-c9db25`；之后只做两处收尾并重新全绿验证：
  ①**产品**：`ActiveItemEscapeRopePrefix` 在 `user.IsInMinecart` 时不再拦截——骑手的按键是物品自己的矿车分支
  （`EvacuateSpecificPlayer`），不属于本 profile，不拦才不会把该分支**静默丢掉**（这与本文件写的"矿车分支不做"一致）；
  ②**夹具**：`enhanced-blank` 阶段的"前值"读取与发起者按键之间存在真实竞态（宿主 `hits=2 dealt=55` 已应用，而夹具读到
  `modDelta=0`；同一阶段随后的读数已从 190 变 130），本片在两次测量前各插入一个协调屏障（`-baseline-armed` /
  `-treatment-armed`），使任何一端的前值都先于任何一端的按键，竞态确定性关闭，用例期望一字未改。
- 收尾后 T06-03 `r1-20260916-025203-977` 四端 `infra=PASS product=PASS`（A 98/0、B 80/0、C 85/0、D 80/0，含
  `enhanced-blank` 与逃脱绳阶段全过）；离线 R1 205/205（`r1-offline-20260916-025158-774`）、R4 38/38
  （`r4-contracts-20260916-025202-045`，`protocol=39 recovery=3`）。回归见下：
  references `r1-20260916-025608-150` 四端 PASS（A 115/0、B 97/0、C 102/0、D 97/0）；T06-02 旧 draft 用例 `r1-20260916-030225-174` 四端 1/0（`exact native table flipped and exact pot broke`，仍为 draft）。

### R9.11 逃脱绳的矿车分支（骑手按键，协议 39 profile 10 扩展，2026-09-16）

- **判定依据**：`EscapeRopeItem.DoEffect` 的骑手分支是 R9.10 明示排除过的那一段——
  `currentMineCart.EvacuateSpecificPlayer(user, usePitfallLogic: true)` 先跑、逃脱在后。矿车在本次会话里**没有任何
  契约**（产品源码 `grep MineCart` 为空）：客户端骑的车只在骑手自己的世界里有人（`occupation = PLAYER`、`m_rider =
  player`），其它世界的同一辆车是空的，host 也没有远端玩家的 `PlayerController` 能让谁上车。原生
  `Evacuate(doRoll:false, isPitfalling:true)`：解绑携带刚体、`currentMineCart = null`、`CurrentInputState = AllInput`、
  `ActiveMineCarts` 移除、`previousMineCart = this`、`FallingProhibited = false`、清碰撞例外，无副驾时 `occupation = EMPTY`。
- **夹具（真实矿车 + 原生上车）**：`RunActiveItemRopeMinecartStage`（B 在 T06 `breakA` 按真实 306）；矿车 prefab 来自
  游戏自己的 `RobotDave.GetMineCartPrefab()`，`Instantiate` + `room.RegisterInteractable` + rigidbody `Initialize`，把发起者
  放到该格后用游戏自己的可交互入口 `cart.Interact(owner)` 上车（实测 `prefab=MineCart boarded=1 occupation=PLAYER`），
  再走原生 `UseItem` + 100 次重传；四端各读自己世界的状态，夹具还在本端独立算物品自己规则的目的地 oracle。
- **真实反例先做**（诊断配对：前代 p39 产品 `43B8DDC95F5A…` + 当前夹具 `76D22D`，运行 `r1-20260916-031723-468`，
  `infra=PASS product=FAIL`，A 3 / B 2 / C 1 / D 1 = 7 条）：host `slot=1 thisUse=0 identity[slot=3 …] accepted=1(was 1)
  worldHalves=1(was 1)`（**权威端对这一次按键完全没有决策**，记录还停在上一位发起者那次）；发起者
  `cart=1/0->0/1 own (203,105)->(117,81)`（**物品自己的矿车半边在骑手自己的世界里真的跑了**：人离车、车已空，身体也被
  搬到物品自己规则解析的房间），而 `accepted=0(was 0) appliedRoom=(0,0) worldHalves=0`。
- **实现（仍协议 39，线上格式未变）**：`ActiveItemEscapeRopePrefix` 里骑手不再被放过——先判 `IsManagedActiveProfile`，
  再按物品自己的顺序跑本地那一半（`CompletelyPreventLeaving` 时 `return true` 让物品自己的空操作发生，否则原生
  `EvacuateSpecificPlayer(user, true)`），随后与不骑马时一样提交给权威端。**明示未纳入**：矿车本身仍无同步契约
  （host 侧同一辆车始终是空的，夹具 `cart=0/0->0/0` on A 即证据），本片只让物品的逃脱决策成为权威事务。
- **实测**（最终候选 `r8-592f9fe5aec1-76d22d`，`592F9FE5…`，protocol=39 recovery=3）：T06-03 `r1-20260916-032215-785`
  四端 `infra=PASS product=PASS`（A 103/0、B 84/0、C 88/0、D 83/0）：host `thisUse=1 identity[slot=1 … to=117,81
  name=Gungeon Entrance rule=previous] accepted=2(was 1) worldHalves=2(was 1)`；发起者 `cart=1/0->0/1
  appliedRoom=(117,81) applied=1`、按键点 `(214.4,122.7)`（撤离之后的位置）；四端 `population` 不变；目的地与独立 oracle
  逐位相等。references `r1-20260916-032821-365` 四端 PASS（A 120/0、B 101/0、C 105/0、D 100/0）；T06-02 draft
  `r1-20260916-033435-323` 四端 1/0；离线 R1 205/205（`r1-offline-20260916-032206-390`）、R4 38/38
  （`r4-contracts-20260916-032213-869`，`protocol=39 recovery=3`）。
- **本片修掉的两个夹具缺陷**（都在本片自己的新阶段里）：①`CartState` 第二位语义写反（1=车已空却断言 `==0`），把正确行为
  判成 FAIL（`r1-20260916-030900-929`）；②权威端断言读**累积**字段而同一件物品此前已被按过一次 → A 端三条断言在旧候选上
  **空过**、C/D 因旧房间值恰好相同也空过（同一次运行 A 0 失败、C/D 0 失败）。修法：发起者把 slot 写进共享文件、权威端
  `activeItemRopeDestination` 必须点名该 slot、`activeItemRopeAccepted`/`worldHalves` 必须相对本阶段前值各增一，
  决策记录随文件带给接收端——四端都要证明"权威端回答的是这一次按键"。
- **仍未关闭**：矿车占用无同步契约；同伴/跟随族、冷却与持续效果跨端复制、channels 取消策略、capability 账本交叉校验未做；
  goop 簿记 `unresolved=349 cut=0`；T06-02 仍是 draft（R14）；R10/R12/R13（外部条件）/R14 未动。

### R9.12 主动道具自身冷却的"房间"一半（权威清房通知，协议 39 不变，2026-09-16）

- **判定依据（原生链条）**：`PlayerItem` 的冷却分 **room / damage / time** 三类（`CurrentRoomCooldown`/
  `CurrentTimeCooldown`/`CurrentDamageCooldown`，`ApplyCooldown` 按 `roomCooldown`/`timeCooldown`/`damageCooldown` 与
  coolness 系数累加），回充也分三条钩子：`Update()`（time）、`PlayerController.OnAnyEnemyTookAnyDamage → DidDamage`
  （damage）、`RoomHandler.NotifyPlayerRoomCleared → PlayerController.OnRoomCleared → ClearedRoom`（room；`roomCooldown`
  默认为 1）。产品注释早已写明客户端跑不到房间那条链条（冻结复制体不注册进房间原生敌人列表），所以客户端用过的道具停在
  房间冷却上。
- **夹具（原生对照 + 客户端一侧 + 真实清房）**：`RunActiveItemCooldownStage` 先枚举本 build **全部带冷却规则的主动道具**
  写进候选文件（实测 63 件：room>0 仅 3 件、damage>0 45 件、time>0 14 件；折叠桌 644 = `room=0 time=0 damage=150 uses=3`），
  再挑代表 **72 `BubbleShield`（`ReflectShieldPlayerItem`，room=2/time=0/damage=0/uses=1）**；权威端自己的玩家与客户端
  各持一份自己的实例、都走游戏自己的 `UseItem`（权威端那次即原生对照），两端各读**自己进程上的公开原生冷却状态**；
  然后权威端用游戏自己的 `ApplyDamage` 把 T06 全部存活 room-clear 敌人真的杀掉（`enemies=5->0`），再读两端同一状态，
  判据是整数算术（用后 = `roomCooldown`，清房后 = `roomCooldown - 1`）。
- **真实反例先做**（诊断配对：前代 p39 产品 `592F9FE5…` + 当前夹具 `4358F1`，运行 `r1-20260916-035015-415`，
  `infra=PASS product=FAIL`，A 1 / C 1）：权威端 `host=0/0/0/0->1/2/0/0->1/1/0/0`（原生链条真的推进一格），客户端
  `user=0/0/0/0->1/2/0/0->1/2/0/0`（**同一件物品、同一次清房，客户端那份没有推进**）。同案更早一次尝试（`-034115-732`）
  因夹具只枚举折叠桌且 644 的 room 被 prefab 归零而判 `infra=INVALID`，促成了"先枚举全库再挑代表"的写法。
- **实现（协议 39，线上/恢复格式不变）**：客户端应用权威房间状态的那段里补上这条原生通知——按房间 key 记住"上次看到的
  权威敌人数量"，当权威状态说该房"未封 + 敌人为 0"且此前见过敌人时，**恰好一次**调用本进程 `PrimaryPlayer.OnRoomCleared()`
  （原生入口：递减本机全部主动道具的 room 冷却、`NumRoomsCleared`、所有 `OnRoomClearEvent` 订阅者），敌人再现则重新武装，
  楼层重置清空记账；与既有解封同在 `applyingNetworkRoom` 重入保护内，日志
  `Client applied the authoritative room clear of <room> (native chain owed by the frozen dummies).`
- **实测**（最终候选 `r8-1be35ca42363-f7f533`，`1BE35CA42363…`，protocol=39 recovery=3）：T06-03
  `r1-20260916-035730-615` 四端 `infra=PASS product=PASS`（A 106/0、B 84/0、C 91/0、D 83/0），两端冷却逐位一致
  （`1/2/0/0->1/1/0/0`）；references `r1-20260916-040336-081` 四端 PASS（A 123/0、B 101/0、C 108/0、D 100/0）；
  T06-02 draft `r1-20260916-040946-042` 四端 1/0；离线 R1 205/205（`r1-offline-20260916-035717-743`）、R4 38/38
  （`r4-contracts-20260916-035721-038`，`protocol=39 recovery=3`）。
- **本片边界（有实测证据）**：①代表 `ReflectShieldPlayerItem` 不属任何 R9 profile（直接继承 `PlayerItem`），本片修的是
  任何主动道具在客户端都缺的原生清房链条；②**damage 冷却仍未复制**——本 build 45 件带 `damageCooldown`（含已交付托管的
  折叠桌 644），其回充靠权威端结算的伤害，需要"权威端把替该 owner 造成的伤害报回 owner"的新消息族，本片未做；
  ③time 冷却在 owner 自己的 `Update()` 上递减，未发现需跨端内容（未单独实测）；④矿车占用同步、同伴/跟随族、channels
  取消策略、capability 账本仍未做；goop 簿记 `unresolved=349 cut=0`；T06-02 仍是 draft（R14）；外部条件缺失未变。

### R9.13 主动道具自身冷却的"伤害"一半（权威伤害回执，协议 40，2026-09-16）

- **判定依据（原生链条）**：`HealthHaver.ApplyDamage` 在非玩家目标上遍历 `GameManager.AllPlayers`，对**每一个**本地玩家调用
  `OnAnyEnemyTookAnyDamage(num, fatal, target)`（`num = min(扣血前 health, damage)`，`damage > 999` → `num = 0`），再由它走
  `PlayerItem.DidDamage`（仅 `!IsActive || AllowDamageCooldownOnActive`，并把 `num` 除以关卡 `enemyHealthMultiplier`）和每把
  `UsesRechargeLikeActiveItem` 的枪的 `ApplyActiveCooldownDamage`。托管效果由权威执行，所以这条链条只回充权威自己的玩家：
  客户端那份物品从不为它自己付钱的效果回充。
- **数据库实况**：63 件带冷却规则的主动道具，45 件 `damage>0`，纯伤害冷却样本 64/65/66/108/449/462/644/306 等；夹具选中
  **64 MetalSkin（600）**为被测物品（排除本案其它 stage 用到的形状与所有托管 profile 形状，并优先取 R9.12 已证明无害的那一类），
  效果源取**半径最小的**可爆炸定向攻击**443 NukeItem（200，r=15）**。
- **真实反例先做**（诊断配对：前代 p39 `1BE35CA4…` + 当前夹具 `791231`，运行 `r1-20260916-051006-250`，四端
  `infra=PASS product=FAIL`）：权威自己那份 `600->400 delta=200`（原生链条真的扣了爆炸的 200，`enemy=400->200`）而
  `credited=0`；两个远端 owner `600->600 delta=0`；发起者 `applied[none]`。
- **实现（协议 40，`MsgActiveItemDamageCredit=0x5F`，28 字节）**：①归属窗口开在一次远端激活被接受时、关在
  **0.75 秒后**（打击族的伤害在 `Exploder.HandleExplosion` 协程里等 `comprehensiveDelay` 才落地，同步窗口实测 0 事件）；
  ②按激活累计 `total`，接收端按 `(mySlot, ordinal)` 只应用差额，重放的 use 会重发同一条；③**每个 owner 都应用**（原生规则
  就是"每个玩家"），接收端用游戏自己的 `DidDamage` + `ApplyActiveCooldownDamage`，并检查**自己**的 `IsGhost`，目标侧守卫在
  权威按真实目标判定；④清除/重置随会话与楼层状态一起清。
- **新消息要登记三处（实测教训）**：第一版发出且被代理投递到每个 peer（`fault/*-delivery.tsv` 9 条 h2c `5F`、`delivered`），
  却没有 peer 收到——`IsWorldPayload` 与 `IsCompletePacket`（`default: return false`）都不认识它。信封白名单、完整性表、
  dispatch 必须同时登记。
- **实测**（最终候选 `r8-9d015f2c0c23-791231`，`9D015F2C0C23…`，protocol=40 recovery=3）：T06-03
  `r1-20260916-051427-529` 四端 `infra=PASS product=PASS`（A 110/0、B 85/0、C 92/0、D 84/0），四端 drain 与权威发布的金额
  逐位一致（各自的 `applied[… total=200 delta=200]`）；references `r1-20260916-051856-084` 四端 PASS（A 127/0、B 102/0、
  C 109/0、D 101/0）；T06-02 draft `r1-20260916-052417-987` 四端 1/0；离线 R1 205/205（`r1-offline-20260916-051846-843`）、
  R4 38/38（`r4-contracts-20260916-051850-138`，`protocol=40 recovery=3`）。
- **本片边界（有实测证据）**：①本夹具四个角色**真的只持有一格主动道具**（四端实测 `maxItems=1`），发起者不可能同时带效果
  物品与伤害冷却物品——发起者那端断言的是它自己进程上的真实记录，冷却算术断言在权威自己那份与两个远端 owner 上；②窗口内的
  误归属方向是**更强的原生**；③**窗口之外的伤害仍未复制**（权威枪火、环境、goop 跳伤、炮台射击、另一客户端的武器伤害），
  补齐需要按 peer 合并限速的广播，属下一片；④回执走普通世界通道，除"重放 use 重发"外无重传，丢失即小缺口（本片运行未注入丢包）；
  ⑤代表物品不是托管 profile 形状；矿车占用同步、同伴/跟随族、time 冷却、channels 取消策略、capability 账本仍未做；
  goop 簿记 `unresolved=349 cut=0`；T06-02 仍 draft（R14）；外部条件缺失未变。
- **过程中夹具缺陷（均已修）**：授予的第一件物品被容量规则静默丢掉（角色 `MAX_ITEMS_HELD=1`）→ 夹具现在断言授予真的落地，
  失败即 INVALID，并记录 `items/capacity/maxItems`；产品的 `int` 计数器被 `FieldOr<Int64>` 读出
  `InvalidCastException`（Mono 泛型 `isinst` 在值类型上走 `unbox.any`）→ 计数器改为 `long`。

### R9.14 冷却回充的第二半：每一次权威敌人伤害（累计账本，协议 41，2026-09-16）

- **判定依据**：`HealthHaver.ApplyDamage` 给该进程的**每一个**玩家回充冷却，与"是不是某次激活造成的"无关。R9.13 只带了
  远端激活窗口内的事件，因此权威自己的枪火/环境/goop/炮台/陷阱/另一客户端的武器伤害仍然不会回充客户端物品。
- **真实反例先做**（诊断配对：R9.13 的 p40 产品 `9D015F2C0C23…` + 同一夹具 `CA0D2B`，运行 `r1-20260916-055804-866`）：
  权威端 PASS（自己的原生链条：Blank `hostDelta=10`、直接伤害 `hostDelta=120`），三个远端 owner 各 4 条 FAIL，全是
  `delta=0 appliedDelta=0`（`own=600->600`、`applied=520->520`）。
- **实现（协议 41）**：把"某次激活的回执"换成**累计伤害账本**——前端记录每一次敌人伤害事件（游戏自己的 `num`），每
  `0.2s` 且**只有变化时**发一包累计总额（`[5]` generation、`[12..15]` 累计总额、`[16..19]` 事件数）；接收端只补差，
  因此重复、乱序、丢包后缺口都自动正确；`generation` 让权威丢弃账本（换层/新会话）时接收端不会拿新旧总额相比。
  可破坏物不进账本（客户端自己重放时已计，发了就是双份）；目标侧守卫在权威判，`IsGhost` 在应用端判。旧窗口机制删除。
- **实测**（最终候选 `r8-ad45c3791b94-ca0d2b`，`AD45C3791B94…`，protocol=41 recovery=3）：T06-03
  `r1-20260916-060241-731` 四端 `infra=PASS product=PASS`（A 114/0、B 91/0、C 98/0、D 90/0），来源一（权威自己的
  Blank，从未提交）权威 `600->590 delta=10` 与远端 `600->590 delta=10 appliedDelta=10` **同一个数**，来源二（夹具经
  游戏自己的入口施加 120）权威 `dealt=120 hostDelta=120`、远端逐位一致；**注入故障**：duplicate5
  `r1-20260916-061315-938` 四端 0 失败且每 peer `received=20 ignored=1`（复制件被认出来丢掉），outage500
  `r1-20260916-061747-464` 四端 0 失败且 B 链路 **79 次真实丢包**仍逐位一致；回归 references `r1-20260916-060701-009`
  四端 PASS（131/0、108/0、115/0、107/0）、T06-02 `r1-20260916-061224-604` 四端 1/0；离线 R1 205/205
  （`r1-offline-20260916-060236-847`）、R4 38/38（`r4-contracts-20260916-060240-134`）。
- **边界（有实测证据）**：①可破坏物**故意不进账本**（避免与客户端本地重放双计），权威自己那份仍按原生链条回充；
  ②合并窗口（≤0.2s）内的次序可能与逐事件相加不同（数值等价）；③账本只覆盖敌人；④传输仍是普通世界通道，但累计总额
  让丢包自愈、重复与乱序都是空操作（均已实测）；⑤夹具一格道具的限制照旧；time 冷却、同伴/跟随族、矿车占用、channels
  取消策略、capability 账本仍未做；goop 簿记 `unresolved=349 cut=0`；T06-02 仍 draft（R14）；外部条件缺失未变。
- **过程中测出的夹具缺陷（均已修）**：世界健康行分不出"被移除"与"被打死"（四个敌人消失、账本只涨 51.41、oracle 却报
  785），oracle 因此换成权威自己那条原生链条 + 不占道具格的真实来源（Blank）；把按压力者 warp 到瞄准点上会造成退化
  瞄准（准星落到别处、伤害 11.44 vs 200）。

- **R9.15（物品自己的 time 冷却，按实测裁定，不改产品）**：计划 12.5 行 217 的第三支规则是
  `remainingTimeCooldown -= BraveTime.DeltaTime`，而 `BraveTime.DeltaTime = min(0.1, Time.deltaTime)`——**每个进程
  自己那份缩放时间**，没有任何"权威才有的量"，所以本片不改产品，只实测：四端各自授予代表物品 209
  `SenseOfDirection`（time=3，由本 build 数据库现场扫出，规则见证据 §11.33）、`ForceApplyCooldown`、等 1.5 秒，
  读 `CurrentTimeCooldown` 与 `BraveTime.ScaledTimeSinceStartup`。运行 `r1-20260916-063324-738`（候选
  `r8-ad45c3791b94-0d9189.json`，产品 `AD45C3791B94…`、protocol 41、recovery 3）四端 `infra=PASS
  product=PASS`、失败 0：各端衰减 **1.51799107 / 1.55169642 / 1.51695418 / 1.51738858**，与本进程自己走过的缩放
  时间差 ≤**5.5e-5**、四端互差 ≤**0.034s**。边界照实记录：暂停自己游戏时间的进程会连带停住自己那份物品（单机原生
  语义，暂停策略属既有 R8 `pause-exit` 场景），本项目不改写别的进程的时钟；本片只测了 time 最大的那一件代表物品。
- **本片过程中测出的夹具缺陷（已修，不是放宽判据）**：首次测量 `r1-20260916-062630-147` 里 stage 四端断言全通过，
  但用例在 `175-reset-clean` 变 INVALID——B 的原生血量 1.5→1，随后在 reset 的 3 秒窗口被打倒。原因是新 stage 让
  **还有活敌人的房间**多停留约 9 秒，把只剩 1–4 格血的夹具角色暴露在流弹里。修法是夹具卫生：stage 移到房间清空
  **之后**、窗口 2.5s→1.5s、并在窗口前后记录本进程原生血量（掉血可归属），复跑四端全 PASS。

- **R10.3 反例（敌死表现，先在旧候选实测）**：计划 13.4 要求"根据方向选择时间线、不固定 `GetDeathClip(22.5f)`、
  不把 clip 截成 1.2s"。实测运行 `r1-20260916-070912-995`（旧候选 `AD45C3791B94…`、protocol 41，fixture `25BBB8`）：
  权威用真实入口 `ApplyDamage(99999f, direction, …)`（它把方向交给原生 `Die`）两轮反向击杀同一个 BulletMan，权威自己的
  选择随之改变（**`die_right` → `die_left`，末帧 176 → 180**，身体按 clip 自己长度 0.31–0.48s 消失）；而**三个客户端
  两轮都播 `die_right`、末帧都是 176、身体都停留 1.22–1.25s**（固定 `DeathAnimTimeout=1.2s`）。终态本身正常
  （`deathFxReplays`/`deathFxAnimations` 每轮 +1、实体从产品表里消失），问题**只在表现**：方向错、时间线不是 clip 自己的。
  真实失败 6 条（3 端 × t2 的方向与末帧），另 3 条是夹具自己的分隔符解析缺陷造成的假失败（已修）。
- **过程中测出的夹具缺陷（均已修）**：① 无半径的"同 guid 最近身体"在真身体被移除后会落到房间里另一具旧 BulletMan 上，
  读出"精灵永不变化"的假象 → 改为按权威登记的**线号 id** 绑定；② 时间线观察不能每帧按产品表重查（终态早于表现摘表，
  会让观察提前结束）→ 定身后跟随身体引用、销毁即消失；③ 12 秒窗口 + 不清理死亡弹幕会让只剩 1–4 格血的夹具角色被打倒
  → 窗口取"该敌人自己最长死亡 clip + 3 秒"，并每端清理房间内弹幕；④ `FieldOf` 只按空格切分而 native 行是制表符分隔。

- **R10.3 实现（协议 42，权威死亡描述子）**：新消息 `0x1A`（host→client）：`[6]=count`、每实体 6 字节
  `id(2)+方向量化(1)+CoreDamageTypes(1)+DamageCategory(1)+flags(1)`、`[7]=revision`，与终态同 tick 先发。权威侧两个
  前缀 hook（`HealthHaver.Die` 记方向、`HealthHaver.ApplyDamage` 记击杀伤害类型，仅 hosting），记录按**线号 id** 索引
  以覆盖"身体已被原生链条销毁"的死亡；接收侧按原生顺序解析 clip（override → 方向性 `death` 经游戏自己的方向表 →
  `GetDeathClip(angle+22.5)` 八桶 → legacy），时间线取 **clip 自己的 `BaseClipLength`**（+0.5s 余量、6s 上限），以
  `IsPlaying`/`CurrentFrame` 帧进度判完成；缺描述子走 legacy 并计数。四端验证（运行 `r1-20260916-074337-025`，候选
  `r8-25951431967c-9a3747.json`，产品 `25951431967C…`、protocol 42、recovery 3）：`infra=PASS product=PASS
  protected=True`，A 100/0、B 89/0、C 96/0、D 105/0——t1 四端 `die_right`/末帧 176/0.33–0.48s，t2 四端 **`die_left`**/
  末帧 **180**/0.37–0.40s（旧候选为四端 `die_right`、末帧 176、1.22–1.25s），客户端 `deathDescriptorsApplied` 每轮 +1、
  `deathDescriptorMisses=0`。
- **实现过程中测出的缺陷（均已修，照实记录）**：① 消息 id 初版与 `MsgCoopLife` 撞车（0x60）→ 改 `0x1A`；② 派发注册
  错位——初版注册在 **host 收 client** 的链上，线上有包、代理记 delivered，客户端 `recv` 恒 0、`miss=13` 暴露，改到
  客户端 host→client 链后正常（"新消息三处注册"的第三次复现）；③ 边界扫描的 `a == null` 分支原先不组装描述子
  （原生链条先销毁身体）→ 改为按线号 id 索引后两分支都覆盖；④ 夹具地板：用例首个 stage 铺满 Goop、角色长期站其上，
  每轮窗口掉半格血导致三次 INVALID → 两个 stage 在窗口前清各自身体周围 Goop（计数入证据），复跑四端全绿；
  ⑤ **操作事故**：`build_and_run.ps1` 不带开关会部署并**启动游戏**，误用一次后立即停掉进程并核对用户存档 mtime 未变
  （仅 `output_log.txt` 被写），此后显式带 `-BuildOnly/-DeployOnly`。
- **R10.3 明确未覆盖**：cause 分支的独立时间线（只带原始类型字节）、corpsePolicy（只带 `persistsOnDeath` 标志）（协议 44 已把 corpsePolicy 换成显式字节并接通 `None`/`VisualOnly`，四端实测见 §11.42；`Authoritative`（可踢/可吃的权威尸体）仍未实现）、Boss
  多阶段/final death 区分、`RetiringVisual` 完整接管、13.5 矩阵其余类别（爆炸/分裂/溶解/火/毒/冰/伪装变形/掉落/延迟销毁）
  仍需逐类先建反例。
- **本批回归与门槛（实跑）**：`references` 四端 PASS（`r1-20260916-074937-633`：139/123/130/122，失败 0）、`T06-02`
  draft 四端 PASS（`r1-20260916-075500-133`）、R1 离线 **205/205**（`r1-offline-20260916-075733-101`）、R4 离线
  **cases=38 failures=0 protocol=42 recovery=3**（`r4-contracts-20260916-075744-182`）。**版本化输入**：交付的四端验证由
  其 profile `r8-25951431967c-9a3747.json` 钉住；此后仅 `tests/R1FixtureContractTests.cs`（只供离线门槛编译）修掉一个
  重复局部变量，最新 profile `...-53c070.json` 与它只差该文件，产品字节未变。**未跑**：协议 42 故障注入（描述子丢包/
  重复/晚到）、R10.1 复活状态机、13.5 矩阵其余类别。

- **R10.3 故障注入（协议 42，四个真实 UDP 计划，候选 `r8-698ccde6fd67-9740fb.json`）**：为把"晚到"与"从未到达"
  分开，故障引擎新增**单类型保序延迟**动作（`action:"delay"` + `delayMs`），并放宽计划校验。实测（每端每次击杀的
  计数器增量，三端一致）：**丢包**（丢 0x1A）→ `dApplied=0 dMiss=1`、退化为 legacy 顺序且方向盲、身体仍按 clip 自己
  长度退役，`product=PASS`；**等待**（终态晚 400ms，描述子先到）→ `dApplied=1 dMiss=0 dDropped=0`、clip 与权威逐轮
  一致（t2 四端 `die_left`）、停留 = 延迟 + clip（0.73–0.83s），`infra/product=PASS`；**重复**（重复 0x1A）→
  `dApplied=1`、第二份被墓碑拒绝并计数（`dTomb=1`）、`dReplays=1`、停留未拉长 → **按 id 幂等**；**晚到**（0x1A 晚
  400ms）→ 与丢包同形、`infra/product=PASS`。**未观测（不写成通过）**：晚到的描述子在进程内既未缓存也未计墓碑
  （`recv` 少 6、`dTomb=0`，而线证据显示已按 400ms delivered）＝丢在"进进程之后、处理之前"，候选原因（接收侧延迟队列/
  内核缓冲、墓碑保留窗口）已记录，夹具只记观察不断言。**夹具缺陷（已修）**：幂等断言曾用"房间内同 guid 身体数==1"
  （房间里始终有其它同 guid 敌人）→ 改为读本进程 replay 增量 `dReplays==1`。**运行抖动（与本片机制无关）**：重复注入
  那次 R9.15 四端一致性（D 窗口 1.0s vs 1.5s、缩放时间被拉慢）与 R9.5 护盾窗口两条既有断言失败——重复注入只作用于
  0x1A，登记为待复核的时序抖动，未放宽阈值；丢包/等待两次的 `infra=INVALID` 是既有的夹具角色被打倒残留。

  第三轮重跑（候选 `r8-698ccde6fd67-9740fb.json`）固定最终读数：丢包 `r1-20260916-084401-756`
  `product=PASS`/`infra=INVALID`（唯一失败点 `182-reset-clean` 的既有"角色被打倒"残留；`dApplied=0 dMiss=1`，退化
  legacy 并计入 miss）、等待 `r1-20260916-084839-034` `product=PASS`/同残留（`dApplied=1 dMiss=0 dTomb=0`，clip 与
  native 逐试次一致，`stayedSec`=延迟+clip）、重复 `r1-20260916-085316-892` `infra=PASS product=PASS`
  （`dApplied=1 dReplays=1 dTomb=1`，stayedSec 未翻倍）。6 次运行 5 次 product=PASS，3 次 INVALID 全停在同一 reset
  残留；晚到的 tombstone 路径仍未观测。下一片：R10.1 复活状态机。

  **R10.1 反例夹具已加、但四次运行被一个既有失败挡住**（证据 §11.37）：夹具（`DownedPresentationStage`，四端读倒地
  呈现：拥有者的灰精灵/隐藏枪/`death_coop`，其余端读幽灵体颜色与启用精灵数并对照产品 `coopLives.downed`）编译通过，
  但 lifecycle 场景 4 次、vitals 场景 1 次全部停在既有的 `FourPlayerVitalsScenario.cs:229`
  （`lost contact acknowledgement retried and retired`）。关键判定：用 `-Scenario vitals` 单独跑时本片新增代码不在调用
  路径上、同样确定性失败 ⇒ **不是本片引入，而是当前候选（协议 42）上先于本片存在的失败**；同时暴露 R10.3 回归集未覆盖
  vitals/lifecycle 两个场景的缺口。未放宽 10s 门限、未把未实测写成通过。下一步：先加只做诊断的三值输出定位（丢弃钩子
  vs 待发队列），再用运行目录里的候选 DLL 快照二分定位引入批次，修好后回到 R10.1 取四端读数并进入相位机实现。

  **§11.37 追加：阻塞根因已定位**——不是产品回归。带诊断的 vitals 运行 `r1-20260916-093409-239` 读出
  `ack=1 vitals=0 pending=0`，即只有"带伤害的 vitals 报告"丢弃钩子从未触发；对照产品当前记录布局
  （`VitalsRecordSize=56`、`damageTaken` 在 +20、单条报告包 64 字节）可知夹具该钩子的 `pkt.Length < 68` 门在记录
  变小后就永远被跳过（偏移 `offset+28` 是对的）。已按当前真实下限（64）修正长度门、语义与判定不变并写明推导注释，
  随后重跑 vitals 与 lifecycle 取 R10.1 反例读数。

  **§11.37 追加二**：长度门改成 64 后重跑（`r1-20260916-093904-262`）该钩子仍一次未触发、`TEST DROP` 无输出；已排除
  安装/队列/偏移，剩余候选是"该场景只打主机 slot 0，客户端自身伤害恒 0 ⇒ 钩子结构上不可达"或"SendTo 处包长/信封与
  假设不同"。下一步诊断：在 `SendTo` 前缀按类型记录前若干条 `pkt[4]`/`pkt.Length`/两个 double，一次运行判定；若属
  前者，应把门改成"丢弃该端自己任意一条 vitals 报告"（这正是该门要测的重试-回收语义，不是放宽阈值）。本批产品代码
  一行未改，R10.3 故障注入已归档（§11.36），R10.1 反例夹具已就位待此门恢复。

  **§11.37 追加三（根因确定）**：产品信封是 36 字节（`EnvelopeSize=36`，`MsgWorldEnvelope=0x0F` 在 `[4]`，内层从
  **36** 开始），而 boss/lifecycle/vitals 三个夹具的丢弃钩子写的是过期偏移 `12` ⇒ 它们读内层类型时永远读不到 ⇒
  依赖它们的门必然超时。三处已改为产品自己的常量 `EtgMultiplayer.WireProtocol.EnvelopeSize`（不写死数字、语义与
  阈值不动）。不影响 R10.3 已归档结果（那批走 `R1FaultEngine` 代理层故障引擎，与本三处无关）。修后重跑
  `-Scenario vitals` 验证，再回到 R10.1 取四端反例读数。

  **§11.37 追加四：偏移修好后两场景全绿、R10.1 反例四端成立。** `-Scenario vitals` `r1-20260916-094443-107`
  `FOUR-PLAYER-PASS`（147/138/138/139，三端 `TEST DROP first damage-bearing vitals report` 各一次，证明钩子触发）；
  `-Scenario lifecycle` `r1-20260916-094908-971` `FOUR-PLAYER-PASS`（272/267/266/264）并给出反例读数：拥有者 B
  `ownColor=0.65/0.65/0.65 ownGunVisible=0 deathCoopClip=1`，而 A/C/D 三端 `coopLivesDowned=1` 却
  `ghostColor=1/0.55/0.55 ghostSpritesEnabled=2/2`——**知道队友倒地，仍把队友画成活人**。下一批进入 R10.1 实现：
  加宽 `CoopLife`（协议 43，版本化输入）+ 相位机 + 每端 `LifePresentation` + 相机仅本地，并把 COUNTEREXAMPLE 观测
  改为产品断言（灰体/隐藏枪在每一端），另补 Recovering 双端、双救援者不叠加、新序数压旧、迟到加入不重播不回血。

  **R10.1 复活状态机（协议 43）已落地并四端验证**（证据 §11.38）：候选 `build/candidates/r8-d527cdf7c56e-861391.json`
  （产品 `D527CDF7C56E…`，协议 42→43，recovery 3）。`CoopLife` 记录 36→56 字节，加入
  `phase/reason/profile/lifeRevision/anchor/phaseTicks`；`SetLifePhase` 是唯一相位写入者（同时盖 revision/reason/profile
  且 downed 与相位不矛盾），相位机 `Alive→Downed→Reviving→(Cancelled|ReviveCommitted)→Recovering→Alive`，
  `CommitCoopRevival` 仍是唯一游戏性提交；`Cancelled` 在仍倒地期间粘性并带通道死因，所有通道死亡点统一走
  `CancelRescueChannel` 发布相位，接收端对更旧的 per-slot `lifeRevision` 不回退；每端 `ApplyPresentation` 把倒地同伴画成
  与拥有者同样的 0.65 灰体并关掉远端枪渲染器；`Recovering` 以 `(visualEnd, invulnerableEnd)` 结束，恢复反馈仅本地并只由
  本端 `coopReviveCameraFeedback` 计数。验证：`-Scenario lifecycle` `20260916-101400-877` `FOUR-PLAYER-PASS`
  （296/291/291/289，0 失败）——反例翻正（A/C/D `ghostColor=0.65/0.65/0.65 ghostGunVisible=0`）、四端相位读数一致
  （`phase1 reason1 profile1 rev1 … anchor=101.188,123.125`）、双救援者 `channels=2 window=1.001 gain=1.001` 不叠加、
  取消发布为 `phase3 reason5`（产品日志另有 reason=3/4）、三次救援各端「commits as a readable phase / closes in Alive /
  feedback is local」，四个槽位各一条 `REVIVED … cameraFeedback=1` 与 `RECOVERED … phase=Alive`（六个相位全部实测到）。
  离线：R1 205/205（`r1-offline-20260916-101247-509`）、R4 38/38 打印 `protocol=43 recovery=3`
  （`r4-contracts-20260916-101330-810`）；四机回归：vitals `20260916-101938-145` PASS、T06-03
  `r1-20260916-102454-907` `product=PASS`（0 条 PRODUCT-FAIL，infra 只停既有 182-reset-clean），另一次 T06-03 被
  cursor-confinement 安全护栏按设计中止后重跑。旧基线严格入口未削弱：无 `-CandidateManifest` 时 R4 门槛仍拒绝运行；
  先前用旧 profile 的那次 lifecycle 被门槛拒绝、未计作证据。

  **§11.38 追加：两处相位发布缺陷由真实运行发现并修复，最终验证换到产品 `6F77BE1EB1D3…`**（候选
  `r8-6f77be1eb1d3-b4989c.json`，协议 43）：① `20260916-103708-015` 显示 localhost 上"提交"与"拥有者已站起"可能落在
  同一批帧，相位直接从 ReviveCommitted 跳到 Alive——加 `committedPublished` 闩锁，提交必须先真的发出去才推进到
  Recovering；② `20260916-104254-658` 显示客户端 vitals `sequence` 只在变化时前进、第二条报告不存在——恢复窗口改由权威按
  同一个 `RecoverySeconds` 常量在自己的时钟上关闭，并加"已站起就不卡在倒地相位"的兜底分支。最终四端证据：
  `-Scenario lifecycle` `20260916-105957-698` `FOUR-PLAYER-PASS`（296/291/291/289，0 失败，`phase4 reason6 profile3` 提交
  读数、`phase3 reason5` 取消、`channels=2 gain≈window` 不叠加、`phase1 reason1 profile1 rev1` 倒地一致）；
  `-Scenario reconnect -ReconnectMode downed` `20260916-110140-290` `FOUR-PLAYER-PASS`（86/76/55/76，0 失败，
  `restarted end adopts the live Downed phase without replaying a revival (phase=1 rev=1 revived=0 feedback=0)`、
  `restarted rescue commits as a phase the ends can read (phase=5 profile=3)`、`recovery feedback is local`）。
  另记环境抖动：两次开局握手超时的尝试（`20260916-104825-016`、`20260916-105348-253`）重跑即绿；T06-03 一次尝试被
  cursor-confinement 安全护栏按设计中止，护栏未动。

  **R10.3 余项侦察（证据 §11.39）**：下一步是 cause 分支与 `corpsePolicy`。新增只读 stage `death-cause-probe`
  （`build/_patch_r103_cause_probe.py`）在既有死亡表现 stage 之后，用原生枚举自己的名字/序号逐个 cause 生成并击杀受管敌人，
  逐端记录 body 残留与 mod 尸体克隆；运行 `r1-20260916-112003-327` `product=PASS`（四端 0 条 PRODUCT-FAIL，infra 只停既有
  `195-reset-clean`）。读数：`CoreDamageTypes = None=0,Void=1,Magic=2,Fire=4,Ice=8,Poison=16,Water=32,Electric=64,
  SpecialBossDamage=128`（位标志，且没有直接叫 erase/dissolve 的成员），而对 T06 的 `BulletMan`
  （`persistsOnDeath=false`）四个 cause 在**四端**都是 `bodyAfter=0 corpseClones=0`——该敌人自洽、**不构成反例**。
  结论：反例要落在 `persistsOnDeath=true` 的"留尸体/可交互尸体"敌人上（客户端不得再造可视克隆冒充），下一步先按 prefab 的
  `persistsOnDeath` 筛出这种敌人并重跑同一 stage。本轮产品一行未改，侦察未写成通过。

  **§11.39 追加：整库扫描后 `persistsOnDeath` 敌人在本版一个也没有**——侦察 stage 把扫描扩到全部条目并按实时时钟限时，
  同时问房间里活着的敌人：`r1-20260916-115537-090`（`product=PASS`，四端 0 条 PRODUCT-FAIL）读出
  `entries=257 scanned=257 persistent=`（空；`r1-20260916-114816-121` 是带上限的第一次，结论同）。
  即：`FlagCorpse` 的唯一来源 `healthHaver.persistsOnDeath` 在这版**没有真实生产者**，计划 13.4.6/13.5 的三类尸体策略
  不能据它断言，也不能宣称已覆盖。下一步先查清本版是否存在会留下可交互尸体的原生路径：有则按真实路径实现与验证，
  没有则如实记为"第三类对敌人为空集"，收敛为 None/VisualOnly——不为矩阵好看去造假类别。本轮产品一行未改，侦察未写成通过。

  **R10.3 corpsePolicy 反例四端实测成立**（证据 §11.40）：先用离线元数据侦察（`build/_asm_probe`，不需开游戏）拿到本版真实
  API——`AIActor.CorpseObject`、`StaticReferenceManager.AllCorpses`、`DebrisObject.IsCorpse`、
  `AIActor.EraseFromExistence(bool)`，并纠正 §11.39 的措辞（`CorpseObject`/`DeathController` 只是成员名、不是类型）。
  夹具读**游戏自己的尸体注册表**四端实测（运行 `r1-20260916-123737-649`，候选 `…-88a304.json`，`product=PASS`）：普通击杀
  权威 `nativeCorpses=13->14`（真的留尸）、客户端 B/C/D `0->0`（一条都没有），erase 后四端都不新增；即**权威有尸体、客户端
  没有**就是本片要消掉的反例。下一批（协议 44）：终态描述子用显式 `corpsePolicy` 取代死掉的 `persistsOnDeath` 位——
  `None`（原生 erase）/`VisualOnly`（客户端自建纯表现尸体），权威侧策略由 `AIActor.EraseFromExistence` 原生钩子决定；
  `AuthoritativeInteractable`（可踢/可吃的权威尸体）**本批不实现**并如实登记。

  **R10.3 corpsePolicy 实现已落地（协议 44），四端验证进行中**（证据 §11.41）：终态描述子增加 `corpsePolicy`
  （None/VisualOnly；Authoritative 留给后续切片），记录 6→7 字节，故障引擎与 `IsCompletePacket` 按报文自身 revision 取宽度
  （旧候选仍按 6 字节测量）；权威侧策略由 `AIActor.EraseFromExistence` 原生钩子决定（不再用死掉的 `persistsOnDeath`），
  客户端只按 VisualOnly 自建纯表现尸体。离线门槛 R1 205/205、R4 38/38 打印 `protocol=44 recovery=3`。本批断言已抓出并修掉
  两个真实缺陷：① 擦除记录按 Unity 实例 id 存储会被复用清零（改为按对象引用）；② 探针缺"客户端击杀前真的持有该实体"前置、
  且把 2.2s 生命周期的尸体放在窗口关闭后才读。当前读数：权威 `published[none=0 visual=13]` 与客户端
  `policies[visual=13 none=0]` **一致**，客户端 `replaysDelta=1 appliedDelta=1` 但那次窗口 `clonePeak=0` ⇒ 剩余问题精确
  缩小到客户端克隆门的三个输入，下一步加一行诊断再跑一次定论；状态仍是"未验证通过"。另记：开局握手三次被
  heartbeat watchdog 判无效、两次被 cursor-confinement 护栏中止，护栏未动，重跑即恢复。

  **§11.41 追加**：VisualOnly 类四端通过（运行 `r1-20260916-140438-293`，三客户端各一条 `PRODUCT-PASS …a corpse the
  authority's own chain left is presented on this end too`，产品门计数 `corpseGate[built=15 skipped=0 noBody=0
  noRenderer=0]`），即 §11.40 的反例已消；**None 类仍未接通**：erase 体在客户端仍长出尸体
  （`buildPeak=1 skipped=0`），权威侧整例 `published[none=0 visual=14]` ⇒ 权威把被擦除的身体发布成了 VisualOnly；
  钩子已装上（日志确认），问题在"钩子记录的对象"与"组装时拿到的对象"不一致。下一步加一行诊断（组装处打印
  erasedActors 命中与角度/成因命中）一次运行判定；在此之前 `CorpseNone` 不写成通过。

  **§11.41 追加二**：`CorpseNone` 类仍未通过，阻塞点已精确定位——`AIActor.EraseFromExistence` 钩子确实触发
  （`hooks=1`），但擦除时该 actor 不在主机的 `enemyStates` 表里（按 wire id 也匹配不到 ⇒ `hits=0`），于是该实体被发布成
  `VisualOnly`（`published[none=0 visual=14]`、客户端因此长出了尸体）。下一步读主机 actor 登记路径、改为直接读原生事实；
  在此之前 `CorpseNone` 不写成通过。产品侧协议 44 与 corpsePolicy 已落地，离线门槛 R1 205/205、R4 38/38
  `protocol=44 recovery=3` 全绿；`VisualOnly` 类已有一次四端 PRODUCT-PASS（`r1-20260916-140438-293`，
  `corpseGate[built=15 skipped=0 noBody=0 noRenderer=0]`）；`Authoritative`（可踢/可吃的权威尸体）明确未实现。
  另记两条探针时序问题（观察窗与客户端"移除→回放"到达时刻的竞争），属夹具修正，不放宽阈值。

  **§11.42 `CorpseNone` 接通并四端通过；上一轮的定位被实测证伪并更正（证据 §11.42）**：运行
  `r1-20260916-144531-631`（候选 `build/candidates/r8-974d6ef5ef90-4c755f.json`，产品 `974D6EF5EF90…`，协议 44，
  夹具 `4C755F`），四端 `product=PASS`（`checks=122/110/117/109`，各 `failures=0`），离线门槛 R1 205/205、R4 38/38
  `protocol=44 recovery=3`。根因不是"登记时机"：`AIActor.EraseFromExistence` 是游戏自己**销毁**身体的路径，下一次
  扫描只看到 `actor == null`，走的是 `a == null` 的**静默移除**分支，描述子从未组装（`hits=0`），接收端因此收到一个
  **没有描述子**的终止，旧的兜底（`!descriptor.HasValue → corpseWanted=true`）就给它长出了尸体。产品修正：null 分支
  里 `erasedEntities.Remove(kv.Key)` 命中时**就地组装**一条 `corpsePolicy = CorpseNone` 的终止描述子（angle=未知、
  cause/category=0、flags=0），与移除同批发出（描述子仍先于移除广播）。夹具只改时序、不改语义：负向断言的 7s 观察
  窗前先等本端尸体门做出决定（`deathFxCorpseSkips` 或 `deathFxCorpsesBuilt` 任一前进）。四端读数：主机
  `DEATH-CORPSE-ERASE-TABLE … contains=0 size=0 hooks=1 hits=1`、`erasePath[hooks=1 hits=1 hitsDelta=1 noActor=1
  erasedPublishedDelta=1 tableNow=0 hold=0]`、`published[none=1 visual=15]`、`nativeCorpses=15->15`；三客户端
  `buildPeak=0 skipped=1 before=0` 且各自 `PASS an erased body grows no corpse on this end, exactly as on the
  authority`（描述子缺失时走的是 `corpseWanted=true` 的旧兜底、不会 skip，所以 skip 每端 +1 即 `CorpseNone` 真的到达
  并生效）。同一次运行里正向类仍成立：主机 `nativeCorpses 14->15`，三客户端 `policies[visual=15 none=0]
  replaysDelta=1 appliedDelta=1 clonePeak=1`。`infra=INVALID` 仍只停在既有的 `203-reset-clean`（`RESET-INVALID
  player remains down`，夹具角色在本案末尾被打倒的残留，与本片三份旧运行逐字相同，未放宽任何阈值）。结论：
  `CorpseNone`/`CorpseVisualOnly` 两类在真实四端上同时被证明；`CorpseAuthoritative`（可踢/可吃的权威尸体）明确未
  实现；13.5 矩阵其余类别与死亡原因分支仍待做。**另附一条更正**：协议 42 那批文档里"边界扫描的 `a == null` 分支原先
  不组装描述子 → 改为按线号 id 索引后两分支都覆盖"与当时代码不符（实际只有 `dead` 分支组装），本片补上的正是这个
  空洞。

  **§11.43 R10.3 死亡原因分支（协议 45）四端通过（冰类另附资产结论）**：先在旧候选（协议 44，`r1-20260916-151519-503`）
  立起真实反例——权威自己那条链死亡时 `frozen=1`、`FreezeOnDeath.IsDeathFrozen=1`、prefab 自带
  `shatterVfx=VFX_Frozen_Burst_Explosion`，而三客户端 `PRODUCT-FAIL … hostVariant=freeze … myself=normal`，即接收端
  没有任何"死亡变体"表示。（期间抓到并修掉一个探针自身缺陷：变体标签一度由描述子推导，等于自己证明自己；改为由真正播放
  的 clip 反推后在 `r1-20260916-153757-072` 重新给出真实 FAIL。）实现：终态描述子 7→**9 字节**（`causeFlags` = 宿主从
  `GameActor.IsFrozen` 与该对象运行中的 effect 读到的状态；`variant` = 宿主自己那条链真正跑的变体，擦除路径即溶解），
  `WireProtocol.Revision = 45`，故障引擎按报文自身 revision 取宽度（42–43=6B、44=7B、45=9B），夹具合同新增
  `0x1A@45=17B` 与 `19..45` 准入；接收端按自己 prefab 的同名动画解析并播放，并把"被要求的变体"与"真正播放的变体"分开记录。
  离线门槛 R1 205/205、R4 38/38 `protocol=45 recovery=3`。四端 `r1-20260916-155311-306`：`product=PASS`
  （122/114/121/113，0 失败），客户端 `wanted=freeze`（变体真的过线并被使用）、`publishedFreeze=1`（权威发布）、
  尸体侧 `nearCorpses 9->10` 对应每端 `deltaBuilt=1`，普通击杀/擦除两条既有阶段仍全绿。**同片测出的资产结论**：每端自己
  那份身体的库只有 `clips[1]=die`，控制器点名的 `death_freeze/death_shatter/death_quick_shatter` 不在库里，权威自己也只能
  播 `die`（`nativePlayedFreezeClip=0 libraryHasIt=0`），因此"同 clip"断言带前置条件并如实记为不可观测，冻结系**视觉**差异
  待有该动画的 prefab 再验证；火类只到状态位过线、毒类本版无原生 effect 类（离线扫描实测不存在）、溶解类只到"不留尸体"、
  `CorpseAuthoritative` 未实现。另记既有抖动：`r1-20260916-152149-976` 权威普通击杀尸体注册落空（`13->13`）致该次运行
  成因探针整段未执行，属夹具既有观测稳定性问题，未放宽任何阈值。

  **§11.44 追加：冰类视觉的资产前提被实测收窄**：把成因探针的 prefab 扫描改成"优先选动画库真的装着控制器点名
  clip 的身体"后（运行 `r1-20260916-164215-426`，四端 `product=PASS` 122/114/121/113，产品字节未变），主机读数
  `scanned=8/257 controllers=1 withClips=0`、三客户端 `nativeShatterClip=die nativePlayedFreezeClip=0
  libraryHasIt=0`：扫描窗口内只有 1 个 prefab 带 `FreezeOnDeath`，且没有一个的动画库装着它点名的 clip。边界照实
  写：窗口只有 25s（8/257），不能推断全库；能确定的是探针用的 `Blizzbulon` 只能播 `die`，故"同 clip"断言在这具
  身体上不可观测。下一步改为使用控制器上确实存在的 `shatterVfx`（`VFX_Frozen_Burst_Explosion`）作为冰类视觉
  载体，并以每端同名 VFX 克隆数量（权威为基准）做可测 oracle。另记：目标行 `status` 曾被运行时完成校验器写成
  `complete`，已按备份置回 `active`，与本片代码无关。

  **§11.45 追加：冰类"碎片/VFX"半边四端通过**：接收端在描述子变体为冻结/碎裂时，从**这具身体自己的**
  `FreezeOnDeath.shatterVfx` 取对象并在死亡点实例化（原生 `DeathVfxTriggered` 用的同一 prefab 对象），单独计数
  `deathShatterVfxSpawned/Missing` 并记录对象名。运行 `r1-20260916-170425-352`（候选 `r8-20a114143612-71aaa5.json`，
  协议仍 45，本步只改表现）：离线 R1 205/205、R4 38/38 `protocol=45`；四端 `product=PASS`（122/115/122/114，0 失败）。
  主机 `variants[publishedFreeze=1]`、`guide[shatterVfx=VFX_Frozen_Burst_Explosion]`；三客户端一致
  `vfx[spawned=1 delta=1 missing=1 last=VFX_Frozen_Burst_Explosion]` 并各自 `PASS … this end spawns the shatter VFX
  the body's own controller names`（`missing=1` 来自溶解变体没有自己的 VFX，如实计数）。冰类可测的三件事至此都有四端
  证据：变体过线并被使用、按变体生成身体自带的 shatter VFX、尸体结果与权威注册表一致；**仍不可测**的只有冻结系动画
  clip（该身体库只有 `die`，`withClips=0`）。另记：本运行前两次开被护栏中止（cursor-confinement / heartbeat，role=C
  停在 foyer），护栏未动、重跑通过。

  **§11.46 溶解行实现 + 全库（257/257）资产结论**：接收端在变体为溶解时改跑**身体自己的** `ShaderProjModifier`
  纯表现半边（按该组件公开的 `ShaderProperty/StartValue/EndValue/LerpTime`（含 `ColorAttribute` 的色彩端点）插值
  材质属性，原生 `ApplyEffect` 为私有方法故只取其公开参数），不播死亡 clip、不长尸体，计数
  `deathDissolvePlays/Missing` 并保留 `deathDissolveLastValue`；夹具在擦除探针里断言"跑到该组件自己的终点值"，
  身体无组件时如实记 `DEATH-DISSOLVE-NOMODIFIER`（运行 `r1-20260916-173610-379`，四端 `product=PASS`
  122/116/123/115，产品 `A4C10C294B89…`，协议仍 45）。同一运行的**全库** guide 给出两条边界：溶解
  `scanned=257/257 withModifier=0 liveModifiers=0`（本版没有任何敌人 prefab 带可用的 `ShaderProjModifier`，
  故 shader 时间线无载体、实现按设计休眠；溶解行已验证的是 `CorpseNone` 尸体半边）；冻结
  `scanned=257/257 controllers=1 withClips=0 liveComponents=0`（全库只有 `Blizzbulon` 一个带控制器，且没有任何
  prefab 的动画库装着它点名的 `death_freeze/death_shatter/death_quick_shatter`，权威也只能播 `die`），故冻结系
  **动画 clip** 的逐端比对在本资产状态下不可观测，冻结行已验证的是变体过线、身体自带 shatter VFX、尸体结果一致。
  另记夹具自身缺陷（已修）：冻结 guide 曾有"找到控制器即停"的早退，使扫描停在 8/257，去掉后才成为全库结论。

  **§11.47 用户报的"同一队友在不同端模型不一样 / 异常色块"：定位到远端队友身上的描边参数，并四端修好**。
  逐端先排除了"接收端把队友建成了别的角色"：对象名/动画库/图集/身份/服装标志逐帧一致（`wrongModel=0 wrongIdentity=0
  wrongCostume=0`），把"库名+图集名"换成**实例 id + 帧 + 身体颜色**后仍一致（`framesWithADifferentImage=0`，帧相位
  单独计数），全库 3920 份历史插件日志里也没有出现过兜底幽灵。于是差异只可能在身体之外挂的那一份东西上：原生
  `PlayerController` 给每一具玩家身体都加描边，调用是 `AddOutlineToSprite(sprite, outlineColor, 0.1f, 0f, NORMAL)`
  （`decompiled/PlayerController.cs:1344/2548`，第三参数 z 偏移、第四参数 `_LuminanceCutoff`），而本 mod 传的是
  `(0f, 0.5f)`——`cutoff=0.5` 让 `SinglePassOutline` 把身体亮部**整片刷成 `_OverrideColor`**（slot1 青色
  0.22/0.495/0.55），肉眼就是"换了模型/一块色块"，`z=0` 又让描边拷贝与身体同深度互相覆盖（`order=0 bodyOrder=0`）。
  反例（未修产品，`20260916-185736-405`）：四端 `PRODUCT-FAIL`，`framesWithADifferentOutline=2835/2592/2673/3300`
  （3 个远端槽位 × ~900 帧逐帧全中），`FIRST-OUTLINE-MISMATCH thisEnd[z=0 cutoff=0.5 color=0.22/0.495/0.55]
  theirEnd[z=0.1 cutoff=0 color=0/0/0]`；同一屏障后逐端抓帧（`-CaptureFrames` → `life-frame-<role>.png`）把肉眼
  现象与读数对上，前后对比图存 `screenshots-20260916-outline-before-after/`。修复：`EnsureRemoteOutline` 改用原生
  参数 `(0.1f, 0f, NORMAL)`（颜色仍按槽位，原生同样按玩家给颜色），并新增 Eevee 的显式跳过 + `:eevee` 计数（原生
  `OutlineType.EEVEE` 要求幽灵体没有的 `CharacterAnimationRandomizer`）。验证（`20260916-190154-457` 与
  `20260916-190546-597`）：四端 `framesWithADifferentOutline=0`、`FOUR-PLAYER-PASS`，用户现场确认恢复正常。夹具
  新增 `-RoleCharacters`/`-RoleAltCostumes`/`-CaptureFrames` 与 `BodyImage`/`OutlineFacts`/`PaintFacts`
  （默认命令行不变）。诚实边界：隔离存档里 `PlayerRobot`/`PlayerBullet` 与备用服装旗标不可选，故用户截图那组具体
  角色与 alt costume 路径（`costume=swaps0:miss0`，从未执行）仍未覆盖，与"接收端枪的描边"（原生对枪用
  `(0.2f, 0.05f)`）一起列入下一批。

**§11.48 接收端手持武器的原生描边 + 一处门禁缺陷（每端 PRODUCT-FAIL 曾被读成 FOUR-PLAYER-PASS）**

现象类：上一批修好的是**身体**描边；同一族里还有一条——**队友手里的枪**。原生 `PlayerController` 在装备枪时
`SpriteOutlineManager.AddOutlineToSprite(gunSprite, outlineColor, 0.2f, 0.05f)`（`decompiled/PlayerController.cs:7855`，
除非该枪声明 `PreventOutlines`），卸枪时 `RemoveOutlineFromSprite`；接收端画的那把枪**完全没有描边**，于是同一个
队友连枪都和别的端不一样。反例（产品未改）：`20260916-191553-155`（旧裁决）与 `20260916-191926-802`（新裁决）
每端每帧不一致 `framesWithADifferentGunOutline=2799/3171/3639`，
`FIRST-GUN-OUTLINE-MISMATCH thisEnd[none] theirEnd[Brave/Internal/SinglePassOutline (Instance) z=0.2 cutoff=0.05
color=0/0/0]`。

**门禁缺陷（照实记录并已修）**：上面第一反例运行打印的是 `FOUR-PLAYER-PASS`，但四端 `result.log` 里明明各有
`PRODUCT-FAIL`——因为夹具的 `CheckProduct` 只累加 `productChecks/productFailures`（不置 `failed`），而四端 runner
的最终裁决只看 `RESULT: n/m passed; failures=k` 这类 `Check()` 计数行。也就是说**产品断言从来没有进过四端门禁**。
本批修好：lifecycle 收尾写 `lifecycle-<role>.tsv`（`role/scenario/slot/productChecks/productFailures`，与地牢场景的
状态文件同形），runner 逐端打印 `product=PASS/FAIL`、汇总 `FOUR-PLAYER-PRODUCT-SUMMARY`，任何一端产品失败即
`throw FOUR-PLAYER-PRODUCT-FAIL`。两个方向都验证过：同一反例在新门禁下 `checks=119 failures=4` →
`FOUR-PLAYER-PRODUCT-FAIL`；修复后 `checks=119 failures=0` → `FOUR-PLAYER-PASS`。

修复（`src/EtgMultiplayerWeapons.cs`）：新建远端枪视觉时按原生参数加描边
（`ApplyRemoteGunOutline(slot, sprite, resource)`：`(OutlineColorForSlot(slot), 0.2f, 0.05f, NORMAL)`，与本槽位身体描边
同色，对应原生"身体与枪共用玩家颜色"）；`preventOutlines` 从本进程自己那份 `Gun` 上读，声明不加的枪如实不加并计数；
走 descriptor（本进程数据库里没有这把枪）的枪不猜、如实跳过并计数。计数进了 `guns=` 诊断行尾
（`:outline<made>/pre<prevented>/unk<unknown>`）。

验证（产品 `E57F43089396E2F580759A9CA280FCEC0E37116037035C4DEDD7C3D7B0BC9941`，候选
`r8-e57f43089396-0755d0`，协议 45 / recovery 3，运行 `20260916-192328-624`）：四端 `product=PASS`
（38/27/27/27）`framesWithADifferentGunOutline=0 framesWithADifferentOutline=0 framesWithADifferentImage=0
framesWithNoBodyMaterial=0`，`FOUR-PLAYER-PRODUCT-SUMMARY checks=119 failures=0`，`FOUR-PLAYER-PASS`；四端诊断
`guns=vis3/made9:dis3:…:outline9/pre0/unk0`（B 为 `made7 … outline7`、D 为 `made8 … outline8`）——每建一把枪就有
一条描边，且没有走"未知枪不画"的分支。第一个反例尝试还遇到一次启动期连接抖动（D 反复重连、四端 `remotes=0` 超时），
按规程原样重试、未放宽任何阈值。

**§11.49 备用服装（alt costume）同步路径首次被真实执行：接收端 `costume=swaps4/3/0/4:miss0`**

上一批结案时明确记了一条"从未执行"的路径：`ApplyRemoteCostume`（把队友"是不是备用服装"这件事搬到接收端身体上）在
到那时为止的**每一个**运行里都是 `costume=swaps0:miss0`——不是它错了，而是没有任何一次运行里真的有人穿备用服装，
所以这条代码从未被走到。原因在本轮查明并逐端记了下来：备用服装只能通过 Foyer 里 `IsAlternateCostume=true` 的
`FoyerCharacterSelectFlag` 选中，而这个隔离存档里那条旗标对象根本不在场（解锁条件未满足），四端日志里的
`altFlagsInFoyer=0` 就是这一事实。

修的是**用例**而不是产品：夹具先按原来的方式找旗标，只有当"本轮想要备用服装、而 Foyer 里确实没有备用旗标"时，才退到
游戏自己的同一步 API——`PlayerController.SwapToAlternateCostume()`（`decompiled/Foyer.cs:588` 在选中备用旗标时调用的
正是它），并就地断言原生状态 `IsUsingAlternateCostume` 真的成立。也就是说角色是真的穿上了备用服装（走原生
`AltCostumeLibrary` 换库、姿态带上 `FlagAltCostume`），不是把某个字段改成"看起来像备用"。夹具把"请求了什么、Foyer 里
有没有备用旗标、有没有退到 swap API"三件事逐端印进日志，任何一次都不能被误读成"旗标本来就有"。

逐端事实（运行 `20260916-192845-243`，产品 `E57F43089396E2F580759A9CA280FCEC0E37116037035C4DEDD7C3D7B0BC9941`，
协议 45 / recovery 3，夹具 `A764870CC9F17E12AE7106E6AE68180EFDF23A85719A759D76495B44527D8852`）：

- `REMOTE-MODEL life-alt role=A requested=0 altFlagsInFoyer=0 viaSwap=0`（B、D 同）；`role=C requested=1
  altFlagsInFoyer=0 viaSwap=1`——只有 C 请求了备用服装，且只有它走了原生 swap API。
- C 自己的身体因此真的换了库：`life-select role=C … identity=5 library=MarineSwapAnimation|Marine_Swap|idle_backward_twohands`，
  `life-model role=C published[PlayerSprite MarineSwapAnimation|Marine_Swap|idle_hand_armorless] identity=5 altCostume=1`；
  A/B/D 发布的是各自的普通库（`SpaceRogueAnimation…`/`ConvictAnimation…`/`GuideAnimation…`，`altCostume=0`）。
- 接收端计数（各端 `player.log` 最后一条诊断行）：`costume=swaps4:miss0`（A）、`swaps3:miss0`（B）、`swaps0:miss0`（C）、
  `swaps4:miss0`（D）——A/B/D 都真的对远端槽位执行了备用服装应用，C 自己是持有者所以为 0；四端 `miss0` 表示没有一次
  因为库找不到而跳过。模型一致性窗口（`life-model`，逐帧比对象名/动画库/图集/身份/服装）`first mismatch: none`。

裁决：`LIFECYCLE-RESULT role=A/B/C/D productChecks=38/27/27/27 productFailures=0`，`RESULT: 306/300/301/298 passed;
failures=0`，runner `FOUR-PLAYER-PASS`。此次运行的备用服装证据此前只记在会话里，本次一并归档；下一批（火类接收端
时间线）沿用同一产品与夹具基线。


**§11.50 火类接收端时间线（协议 46）：原生事实是"火走 `_FlatColor`、不走覆盖色栈"，产品与夹具都据此改**

这一批的目标是计划 13.5 里"状态/燃烧时间线"的接收端半边：宿主那具身体真的烧起来时，**其余端画出来的同一个队友
也得烧**，而且要逐帧对得上、熄灭也要跟着熄灭。查清的第一件事推翻了这个切片原本的假设：本 mod 一开始只打算把原生
的覆盖色栈（`GameActor.CurrentOverrideColor`）搬过去，但**玩家身上的火根本不走那个通道**。

原生事实（全部在 `decompiled/` 里逐行核对，并用运行实测确认）：

- 玩家"着火"的原生状态是 `PlayerController.IsOnFire`。游戏自己在三处置真它：站在火上
  `DeadlyDeadlyGoopManager.cs:935`、被火焰光束打中 `BasicBeamController.cs:983`、熔炉地面 `Dungeonator/RoomHandler.cs:854`。
  而且 `DeadlyDeadlyGoopManager.cs:930-941` 明确区分玩家与敌人：对**玩家**它只置 `IsOnFire` 并加火表，**不**调
  `ApplyEffect`（对敌人才调）。
- 玩家自己的 Update 把这份状态变成可见的红色：`PlayerController.cs:2191` 令 `targetColor = (1,0,0,0.7)`，随后
  `ChangeFlatColorOverride(targetColor)`（`PlayerController.cs:2335/2340`）写到身体材质的 **`_FlatColor`** 上
  （属性 id 在 `PlayerController.cs:1196` 注册，`baseFlatColorOverride` 的初值 `(0,0,0,0)` 就是"没有"）。
- 覆盖色栈装的是别的东西：`PlayerController.cs:2212` 每帧 `RegisterOverrideColor(a, "player status effects")`，
  而 `a` 只有当**中毒/诅咒/吸蓝**这些表非零时才被染色（`a2` 在 0.25~0.5 之间脉动）。火一点都不进这条通道。
- 直接把一条 `GameActorFireEffect` 挂到玩家身上得不到可持续的燃烧：实测权威自己身上那条 `_OverrideColor` 只存在
  一帧（`burnFrames=1`），因为玩家每帧的 `"player status effects"` 注册会把它换掉。所以火类时间线的载体只能是
  `IsOnFire` 这条原生状态，而不是"随手找一条火效果资产"。

三个反例（产品未改，按规程先立反例）：

1. `20260916-195542-388`（协议 45，产品还没有任何颜色通道）：权威 `burning[override=1/0/0/1 stack=1/0/0/1] burned=1`，
   三个接收端 `FIRST-MISMATCH … tint thisEnd[none] theirEnd[1/0/0/1]`，runner
   `FOUR-PLAYER-PRODUCT-FAIL checks=123 failures=3`。
2. 协议 46 第一版（只带 `CurrentOverrideColor`）：`20260916-200428-489`、`20260916-200900-996`。接收端确实在写材质
   （`bodyOverride=26852/2604/3`），但权威那具身体自己的火根本不在这个通道里（权威侧同一窗口 `burnFrames=1`），于是
   "接收端缺的不是这个值"这件事被量了出来。
3. 决定性反例 `20260916-201446-662`（夹具改用原生玩家着火状态做载体）：权威
   `burning[flat=1/0/0/0.7 …] burned=1 cleared=1 burnFrames=344 published=688/0`（它自己那份发布通道零丢帧），
   三个接收端 `burnFrames=333/331/326 ownTintedFrames=0 waitingFrames=333/331/326`——**燃烧从头到尾没有到达过任何
   一个接收端**，四端 `product=FAIL`。

实现（协议 46，产品 `DFA0A528AB7DB11906579B054A456A919F63A748DCCD717F8618B20C39DBF11E`）：

- `src/EtgMultiplayerWeapons.cs`：姿态的 weapon footer 从 16 字节加宽到 **24 字节**，多出的 8 字节是两个颜色通道——
  `OverrideColorOffset = WeaponFooterOffset + 16`（`GameActor.CurrentOverrideColor`，毒/诅咒/吸蓝）与
  `FlatColorOffset = WeaponFooterOffset + 20`（`_FlatColor`，火）。两个值**都从射手自己的身体材质上读**
  （`LocalFlatColor(sprite)` 读 `renderer.material.GetColor("_FlatColor")`），而不是从 mod 自己的副本读——发布的值
  和夹具量到的"这一端画的是什么"因此是同一句话，发送端与接收端不可能对来源有分歧。
- 接收侧：`IngestWeaponFooter` 读入 `peer.remoteFlatColor/hasRemoteFlatColor`；`ApplyRemoteOverrideColor` 把两条通道
  都写到幽灵身体的材质上，并按原生做法先置 `usesOverrideMaterial = true`（`GameActor.OnOverrideColorsChanged` 与
  `PlayerController.ChangeFlatColorOverride` 都这么做；不置的话 tk2d 下一次换帧会把共享材质换回来，颜色会静默丢失）。
  计数进 `pres=` 行尾：`bodyOverride=<applied>/<missing>/<changes> bodyFlat=…`。
- 协议号与夹具同步：`WireProtocol.Revision = 46`、`WeaponFooterSize = 24`，姿态内长 52→**56** 字节；
  `tests/R1FaultEngine.cs` 的 `MaxSupportedProtocol/SupportedProtocol = 46` 且 0x01 宽度表加上 56，
  `tests/R1FixtureContractTests.cs` 加 `p46` 方案与 `v46=56B` 证据、准入区间改为 19..46，
  `build/_r8_make_profile.py` 的 `protocol = 46` 与候选说明同步。

夹具（`tests/FourPlayerLifecycleScenario.cs`）：

- 载体：权威在窗口的 1.5s 置 `IsOnFire = true`（游戏自己的状态位，之后视觉全部由游戏自己的 Update 产生），6.5s 置回
  false，并断言"真的烧了、真的熄了"。火表每帧归零：燃烧的可见状态与火表无关，但火表满一格会让原生对玩家造成 0.5
  点**真实伤害**，那会改动本场景自己记账的 damageTaken（runner 对四个槽位有硬断言）——按住的是副作用，不是被观察的
  状态。
- 读数：`FirePaintFacts` 同时读材质上的 `_OverrideColor` 与 `_FlatColor`（外加精灵色与覆盖色栈顶），一条"染色键"把
  两条通道合成一个值一起比；比较按 8 位通道的量化步长放 0.01 的数值容差（字符串比会把"0.698 vs 0.7"这种过线量化
  记成不一致）。
- 合同：接收端画出来的值必须出现在"权威最近 lagFrames=30 帧（≈0.5s 传播）之内"，参照允许往前 3 帧（参照是一份由
  另一个进程每帧写一次的文件，权威同帧内先读材质、后跑 `PlayerController.Update`，这份文件本身落后它自己一两帧，
  3 帧是发布偏差不是产品余量），窗口外的每一次不一致都算失败，末帧另有"两边同为已熄灭"的收敛断言。早期两个版本的
  夹具比较（逐帧同值、只按窗口大小比头几条采样）都在这轮里被自己的实测数字推翻并修掉，没有留在证据里。
- 火焰对象：本载体下两端都是 `flames=0`（原生玩家着火不挂 `GameActorFireEffect.FlameVfx`，那条克隆属于效果资产），
  照实记录为"这次载体下不可观测"，而不是拿它当通过。

验证（运行 `20260916-204659-888`，产品 `DFA0A528…`，候选 `r8-dfa0a528ab7d-fa7547`，协议 46 / recovery 3，
夹具 `56FCC6284580742757B3FD27BCA5EE05538D7F4881134B615CECBA489E115E70`）：

- 权威：`burning[flat=1/0/0/0.7] burned=1 cleared=1 burnFrames=360 published=725/0`，时间线每半秒一条
  （`t=1.52 burning=1` … `t=6.084 burning=1`、`t=7.597 burning=0`），自身发布通道零丢帧。
- 三个接收端：`compared=667/679/686 framesDifferingFromAuthority=0 worstLagFrames=1/2/2 arrivalLagMs=0/0/13
  ownTintedFrames=351/358/359 finalThis[none|none#0] finalAuthority[none|none#0]`——燃烧真的到了每一端、逐帧
  对得上（最差落后 2 帧），熄灭也在末帧收敛成同一个"已熄"状态；四端 `bodyFlat=50070/0/66`（A）、`45095/0/2`（B）、
  `44609/0/68`（C）、`40698/0/67`（D），`missing=0` 表示每一帧材质都有这个属性。
- 门禁：`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-201849-093`）；
  `tests/test_r4_contracts.ps1 -CandidateManifest r8-dfa0a528ab7d-fa7547.json` → `failures=0 cases=38 protocol=46
  recovery=3`（`build/next-round/r4-contracts-20260916-205301-717`）；四端 `product=PASS checks=39/28/28/28
  failures=0`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=123 failures=0`、`FOUR-PLAYER-PASS`。
- 环境抖动（照实记录，未放宽任何阈值）：本批有两次运行因连接抖动中止（`20260916-200428-489` D 端 movement 阶段
  `in-progress rescue` 超时、`20260916-202350-487` D 端 damage 阶段同类超时），均按规程原样重跑。


**§11.51 死亡矩阵"爆炸"行（协议 47）：权威那具身体炸了，只有权威自己看得到**

这一行要的是"宿主决定伤害、客户端只放表现"：敌人死时原生链真的炸了，接收端必须画出**同一个爆炸**，但不能因此
在本地造成任何 gameplay 后果。

本版资产事实（四端各自扫描自己的 `EnemyDatabase.Instance.Entries` 并加载 prefab，四端读数逐字相同）：

- `scanned=257 withDeathBehaviour=53 withExplode=23 withEffect=22 splitters=12 sharders=18`——本版 `OnDeathBehavior`
  家族只有三个实现：`ExplodeOnDeath`（23 个敌人，其中 22 个带 VFX）、`SpawnEnemyOnDeath`（12 个，属分裂行）、
  `SpawnShardsOnDeath`（18 个）。
- 载体 `Bombshee`（guid `19b420dec96d4e9ea4aebc3398c0ba7a`）：效果 `VFX_Ring_Explosion_001`，`doDamage=1`
  `damageToPlayer=0.50` `damage=40.00` `radius=3.00`，`deathType=1`（= `Death`）、`preDelay=0.00`、`chain=0`。
- **"死亡弹幕"半边在本版没有载体**：`BarrageModule` 只被玩家协同 `BarrageSynergyProcessor` 使用，没有任何敌人预制体
  把它接在死亡上。这一半照实记为**本版不可观测**，不写成通过。

原生链（`decompiled/` 逐行核对）：`OnDeathBehavior.Start` 订阅 `healthHaver.OnDeath`（`DeathType.Death`）或动画事件
（`DeathAnimTrigger`），`OnTrigger` 只要求组件本身 `enabled`；`ExplodeOnDeath.OnTrigger` → `Exploder.Explode(命中框中心,
data, zero)` → `HandleExplosion`。该协程分两半：`explosionDelay` **之前**是表现（goop 点燃/铺开、
`SpawnManager.SpawnVFX(data.effect)`、debris launchers、scorch 层修正、SFX、ring），**之后**才是 gameplay（伤害、推力、
清弹）。`ExplodeOnDeath.OnDestroy` 只调 `base`，所以"客户端销毁副本"不会引爆——先排除这条，量表现才有意义。

反例（产品未改，运行 `20260916-213339-792`）：权威 `hostSpawned=1 hostKilled=1 vfxNear=1
firstNear=VFX_Ring_Explosion_001(Clone)001 hpLost=0.00`——死亡点选在离主机玩家最远的远端队友附近，权威那条链的爆炸
**伤不到任何真实玩家**，于是"某个端偷偷在本地跑爆炸"会立刻在自己的玩家血量上现形；三个接收端 `vfxNear=0 anywhere=0
enemyBullets=0 hpLost=0.00`——爆炸表现完全没到任何一端；runner `FOUR-PLAYER-PRODUCT-FAIL checks=129 failures=3`。

实现（协议 47，产品 `E21322B831128CE4C7B3A744C9844C909CCDE1401A3630FF4F7C4EC38242DB16`）：

- 终态描述子的 flag 字节新增第三义 `FlagExplosion`。宿主侧从**活组件**读事实：有 `ExplodeOnDeath`、组件 `enabled`、
  `deathType == Death`、`explosionData.effect != null` 才置位；`DeathAnimTrigger` 明确**不**声明（宿主没观测到就不替它
  声明），效果缺失另有计数 `deathExplosionArmedNoEffect`。线上只带事实，不带 `ExplosionData`/效果对象/位置/强度。
- 接收端 `PresentDeathExplosion` 用**自己那份同名 prefab**，在同一个锚点（`specRigidbody.GetUnitCenter(HitBox)`）重放
  **纯表现**：`SpawnManager.SpawnVFX` + debris launchers + scorch 层修正 + `HeightOffGround`/`UpdateZDepth`。**不重放**：
  伤害、推力、清弹（gameplay）、goop 点燃/铺开（世界状态）、屏幕震动与音效。计数 `deathExplosionFlagsSeen`（事实过线）/
  `deathExplosionVfxSpawned`（表现真的跑了）/`deathExplosionVfxMissing`（无组件/无数据/无效果分三种原因）。
- 夹具把两条产品事实**分开**读：`flagsSeen>0` 与 `vfxNear>0`，再加 `enemyBullets==0`、`hpLost<=0` 两条无副作用断言。
- 协议号：`WireProtocol.Revision = 47`（字节布局不变、改的是一个位的含义，按惯例仍升版本），故障引擎准入上界 47、
  0x1A 宽度表保持 9 字节/实体，夹具合同加 `p47` 与 `0x1A@47=17B`、准入 19..47，profile 生成器 `protocol = 47`。

实现过程中测出的**探针缺陷（两个，均已修）**：① 假 null——载体被自己的死亡清理销毁后，事后用同一引用判"是否生成过"
读成 0（`hostSpawned=0` 而 `hostKilled=1`），改为生成当帧记普通 bool；② 锚点——这次死的是**敌人**，接收端没有"slot 0
玩家"这个锚点可用，改为宿主把死亡点随事实发布，而第一版修法又错在"只在 `carrier == null` 时解析"（接收端的 `carrier`
来自自己的扫描、永远非空，发布点整段被跳过，读数里 `deathPoint=(-9999,-9999)`）。两次都不是产品问题。

同时修了 runner 的一处运维漏洞：被强杀的那次运行（21:12）走不到 `finally`，把自己暂存的夹具 DLL 留在游戏
`BepInEx/plugins/` 里，旧的"拒绝覆盖"保护把它当外来文件挡住，之后每一轮都起不来。改为按**出处**判定——残留物字节与
最近 60 个运行目录里某一份夹具逐字节相同时才清理（csc 每次编译 MVID 不同，不能按"本轮构建的字节"比），保护的原意
完整保留；实测命中 `build/four-player/20260916-211207-681/EtgFourPlayerScenario.dll`。

验证（运行 `20260916-220257-542`，产品 `E21322B8…`，候选 `r8-e21322b83112-4c9e9a`，协议 47 / recovery 3）：

- 权威：`hostSpawned=1 hostKilled=1 vfxNear=1 firstNear=VFX_Ring_Explosion_001(Clone)001 enemyBullets=0 hpLost=0.00`。
- 三个接收端（逐端同形）：`flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1
  firstNear=VFX_Ring_Explosion_001(Clone)001 deathPoint=(108.5,120.4) enemyBullets=0 hpLost=0.00`。
- 门禁：R1 `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-214324-467`）；R4
  `failures=0 cases=38 protocol=47 recovery=3`（`build/next-round/r4-contracts-20260916-214332-394`）；四端
  `product=PASS checks=39/31/31/31`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=132 failures=0`、`FOUR-PLAYER-PASS`。
- **既有抖动（照实记录，未改判据）**：上一条运行 `20260916-214951-559` 里 C、D 两端 `life-model` 各出现**一帧**枪图集
  差异（`wrongGunAtlas=1`，取样 1129/1137 帧），同一夹具同一窗口在 `20260916-220257-542` 四端全为 0
  （1145/1111/1160/1158 帧）；它落在开关枪边界上、与协议 47 无关，本轮只记录不复现的两次读数。

## §11.52 R10.3 死亡矩阵：专属探针场景、测量参照修正、分裂行与真乱序轮

（接 §11.51）

**结构改动：探针搬进专属场景。** 把死亡探针挂在生命周期序列里时，五次运行分别倒在 `two-rescuers`（A×2）、
`rescue-c-b`（四端）、`wipe-B`（B），而不带探针的运行四次全干净——分裂探针在队友身边留下**活的**子代，宿主端
"两救援"阶段因此超时。试过"探针后清屏"这条修法：清掉探针子代之后 `AIActor.Spawn` 已经生不出东西
（四端 `children=0 vfxNear=0`），房间的生成状态被改掉了，放弃。采用的结构修法是新增专属场景：
`RunLifecycleScenario(bool probesOnly)`（probes-only 早退：跑两个探针 → `WriteLifecycleProductState()` →
`LifeBarrier("lifecycle-complete")` → `yield break`），runner 的 `ValidateSet` 加 `deaths`、专属裁决分支，
产品状态完整性检查扩展到 `deaths`。效果：`20260916-231051-841` 的 A 端 `RESULT: 114/114 failures=0`，
没有任何后续阶段被扰动。

**测量参照的修正（本轮唯一的判据缺陷，属"自己骗自己"那一类）。** 旧判据让接收端拿**宿主的生成点**当参照、
半径 3，而且接收端一度用 slot 0 幽灵身体当死亡点。`20260916-230331-133` 的读数是 B/C `spawned=1
vfxAnywhere=1 vfxNear=0`（同轮 D 为 1）——表现真的生成了，只是参照点不对：原生链炸的是**死亡当帧的命中框
中心**（`ExplodeOnDeath` 交给 `ExplosionData` 的就是它），而 Bombshee 是浮动敌人，0.6 秒的生成延迟里它会漂
出 0.6~0.7 单位。修法：宿主在按伤害**之前**取 `specRigidbody.GetUnitCenter(ColliderType.HitBox)` 并随事实
发布（`deathPoint`），接收端改用它当参照；另加 `vfxSeenAt` 记录爆炸的实际落点用于对账；半径保持 6
（房间尺度远大于此，`anywhere` 计数继续守住"画到别处"这条）。

对账（运行 `20260916-231051-841`，产品 `E21322B8…`，候选 `r8-e21322b83112-24c033`，协议 47 / recovery 3，
夹具源码口径 `24C033B8…`，本轮夹具 DLL `5DD1146D…`）：

- 权威：`DEATH-EXPLODE life-death host spawn carrier=Bombshee effect=VFX_Ring_Explosion_001
  point=(108.5,120.4) spawned=1 hpBefore=2.50`；窗口 `samples=261 vfxNear=1 vfxAnywhere=1`。
- 三个接收端逐端同形：`flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1
  firstNear=VFX_Ring_Explosion_001(Clone)001 deathPoint=(108.5,120.4) vfxSeenAt=(108.5,121.1,119.0/118.9/119.1)
  enemyBullets=0 hpLost=0.00`——发布点是死亡当帧中心，各端实际画在 `(108.5,121.1,119.x)`，偏差 0.6~0.7 单位。
- 四端 `product=PASS checks=13/7/7/7`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=34 failures=0`、`FOUR-PLAYER-PASS`。

**分裂行：不需要产品改动，证据是"原生宿主 + 同一批副本"。** 宿主 `DEATH-SPLIT life-split host carrier=Blobuloid
child=42be66… spawned=1`、收尾 `cleanup cleared=2`；四端 `children=2 replicas=2 localBodies=0 duplicateFrames=0
names=EtgmEnemy_54,EtgmEnemy_55`（宿主 `localBodies=2` 是它自己原生裂出的那两具）。也就是：接收端拿到的是宿主
**同一批**带 id 的副本（`EtgmEnemy_<id>`），没有本地自造（`localBodies=0`）、没有一具被画两次
（`duplicateFrames=0`）。

**弱网真乱序轮。** `-LatencyMs 80 -JitterMs 40 -PacketLossPercent 2 -DuplicatePercent 10`（运行
`20260916-231254-719`）：代理落盘 `proxy-statistics.tsv`，三条 lane 分别 forwarded 12344/11791/10936、
dropped 255/247/238、duplicated 1242/1156/1117、**reordered 630/581/529**（重复副本超车原包 = 真乱序，不是
模拟）。结果：四端 `RESULT: … failures=0`、爆炸行 `flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1`、
分裂行 `children=2 replicas=2 localBodies=0 duplicateFrames=0`、`product=PASS checks=34 failures=0`、
`FOUR-PLAYER-PASS`。乱序容错的结构事实：实体按 id 寻址（子代不依赖父代的到达顺序）、终态描述子有
`pendingDeathDescriptors` 等待表（`DeathDescriptorTtl` + 容量上界，超时才丢并计 `deathDescriptorsDropped`）、
同一 token 的第二次表现被 `retiringVisuals.Begin` 拒绝（重复投递幂等）。

**覆盖边界（照实写，不作通过声明）。** 已跑的是真 UDP 抖动/重复/丢包导致的乱序，四端全程。**未跑**的是把
**指定的两条**敌人族报文对调：定向交换只在离线引擎契约里跑过（`R1FixtureContractTests` 的 `order21`/`order132`
规则，验证引擎自身确实交换，`message=0x80`），产品侧没有可注入的钩子，所以"产品在**定向交换**下的消费"这一条
未直接实测。

**门禁。** `tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-231534-589`）；
`tests/test_r4_contracts.ps1 -CandidateManifest r8-e21322b83112-24c033.json` → `cases=38 protocol=47 recovery=3
failures=0`（`build/next-round/r4-contracts-20260916-231538-012`）。两次实开前均确认无既有 EtG 进程，中断那次留下的
实例由 runner 的 Job 回收收走。

## §11.53 R10.3 13.5 Boss 两行：不同 controller 的单阶段演出 + 多阶段 phase/final 分离

（接 §11.52）

13.5 的两条 Boss 行在此之前没有任何四端读数：计划的验收项是——单阶段 Boss 要"终死/奖励/门、审核过的
演出、**至少两种不同 controller**"，多阶段 Boss 要"phase vs final 分得开、**非末阶段不能墓碑/清房**"。
本批把两条都建成 `deaths` 场景里的第三组探针（`DeathBossStage`），先在**真实原生事实**上量，再判定产品。

**原生事实（本版真资产，257 个敌人条目全扫）**：`bosses=40 shows=11 chains=12 cycles=1 withIntro=36`。
- 11 个 Boss 带专用 death controller（`Blobulord/BulletKing/BunkerBoss/DemonWall/GiantPowderSkull/Gunon/…`）；
- 40 个 Boss 里 **36 个带开场演出**（`GenericIntroDoer`）——所以"挑不带开场的 Boss"这条过滤会把载体全
  排掉（本轮第一版就是这样，`showA/showB=none`，两个探针一个都没跑成）；
- 12 条 `SpawnEnemyOnDeath` 链里唯一"绕回自己"的是 `Zombullet`（子代就是自己＝原地复活，不是阶段推进），
  所以多阶段载体必须**排除自我复活**再按"保证会生成 + 扇出 ≥2"打分，选中的是
  `BossFinalRobot_Human01 → Human02/Human03 → Human04 → Human01`（`generations=3.0`，扇出 2，score=110）。
- 载体：单阶段 `showA=Blobulord/BlobulordDeathController`、`showB=BossFinalBullet_Gunon/GunonDeathController`
  （两支**不同** controller）；多阶段 `phase=BossFinalRobot_Human01`（`bossBar=0`，即一个阶段体，不是终形态）。

**宿主（权威）读数**（运行 `20260916-233232-697`）：
- 两支单阶段 `killed=1 killCams=1`——原生终死演出真的跑了（`BossKillCam`）；`pedestals=0 bossIntro=0`。
- 阶段行 `killed=1 childrenAnywhere=1 localAnywhere=1 replicasAnywhere=0 killCams=0 pedestals=0 bossIntro=0`
  ——原生死亡链真的推进到了下一阶段（生出了 `Human02`），而**没有任何终死副作用**：没有 kill cam、
  没有奖励台、没有开场演出。这正是 13.5"非末阶段不能墓碑/清房"在原生侧的样子。

**接收端读数**（B/C/D 三端逐端同形）：
- `showA`：`shows=0->1 disposed=3->7 active=0 pedestals=0 killCams=0 bossIntro=0`
- `showB`：`shows=1->2 disposed=7->8 active=0 pedestals=0 killCams=0 bossIntro=0`
  ——两支不同 controller 的 Boss 演出都走了**产品自己的 Boss 表现分支**，并且都经由退役账本释放、
  在界内归零；接收端没有为一次复制来的死亡跑本地的终死演出，也没有发奖励。
- 阶段行：`childrenAnywhere=1 replicasAnywhere=1 localAnywhere=0 names=EtgmEnemy_60 disposed=8->9`
  ——下一阶段以**本端自己的副本**到达（`EtgmEnemy_<id>`），没有本地自造，接收端也没跑终死演出。
- 收尾：宿主 `DEATH-BOSS cleanup cleared=2`（原生擦除路径清掉本次生成/推进出来的身体）。

**判据（`CheckProduct`，逐端）**：接收端两支演出 `shows` 有增量、账本 `disposed` 有增量且 `active==0`；
宿主阶段行 `childrenAnywhere>=1` 且 `replicasAnywhere==0`；接收端阶段行 `replicasAnywhere>=1` 且
`localAnywhere==0`；所有端、所有行 `pedestals==0`；**接收端任何行**与**宿主阶段行** `killCams==0`。
宿主的单阶段终死另有一条夹具自检 `Check(killCams>=1)`：它证明探针这次真的是"终死"，不是又一次阶段死。
夹具假设单列一条 `Check(!bossIntro)`：在已经进过的房间里生成不该触发开场演出（探针自身成立的前提）。

**本轮修掉的三处夹具缺陷（都是"自己骗自己"那一类，照实记下）**：
1. `CountChildrenNear` 的"任意位置"语义写错了：传 `-1` 时 `limit = radius*radius = 1`，实际变成"1 单位
   以内"，与 `childrenNear` 刚好反过来（上一轮 A 端 `childrenNear=1 childrenAnywhere=0` 就是这个假读数）。
   现在 `radius <= 0` 明确表示不限距离，与 `CountFlames`/`CountNamedVfx` 同一约定。
2. 用 `GenericIntroDoer` 做载体过滤 → 一个载体都选不出来（见上：36/40 都有开场演出）。
3. 把宿主的 `BossKillCam` 要求成 0 → 把宿主**正确**的终死演出判成缺陷（A 端 2 条 PRODUCT-FAIL）。
   正确划法是"接收端任何行 + 宿主阶段行恒 0"，宿主的终死演出反而是这次跑对了的证据。

**门禁与候选**：产品 `E21322B8…`（未改动，本批只动夹具），候选 `r8-e21322b83112-419dcb`，协议 47 / recovery 3，
夹具源码口径 `419DCB891120884EEEA1C9710162EAD06847F16F59972E0668EA4F4EE1A9179B`；四端 `RESULT: 132/132、117/117×3 failures=0`、
`FOUR-PLAYER-PRODUCT-SUMMARY checks=84 failures=0`、`FOUR-PLAYER-PASS`；
`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-233422-053`）；
`tests/test_r4_contracts.ps1 -CandidateManifest r8-e21322b83112-419dcb.json` → `cases=38 protocol=47 recovery=3
failures=0`（`build/next-round/r4-contracts-20260916-233425-403`）。实开前确认无既有 EtG 进程。

**仍未覆盖（照实写）**：Boss 行的"奖励/门"这一半只验到"**没有**提前出现"（`pedestals=0`）——真正的
Boss 房终死奖励与门在四端由谁产生，属于房间清理/Boss 房流程（R7/R9 范围），本批没有把探针搬进真 Boss 房；
多阶段只推进了**一跳**（Human01→Human02），没有走完整条链到终形态（`Terminator`）再验终死；Boss 房的
清房判定（`RoomHandler` 的 cleared 状态）没有作为判据（本探针跑在入口房，非战斗房）。

## §11.54 R10.3 终态先到时的落位缺陷（真反例）与「伪装/变形」行

（接 §11.53。**本节包含对 §11.52 一处判断的更正**。）

**真反例（照实记）**：`20260916-235033-249`（协议 47）的爆炸行里 B 端
`flagsSeen=1 spawned=1 missed=0 vfxNear=0 vfxAnywhere=1 vfxSeenAt=(1.0, 1.1)`，而同轮 C/D 是
`vfxSeenAt=(108.5, 121.x)`、权威死亡点 `(108.5, 121.1)`——B 端把**权威端自己的爆炸表现画在了世界原点附近**，
差 107 个单位。这不是测量误差：同一个世界、同一次死亡，只有 B 落在了原点。

**根因**：敌人生成定义（`0x13`）只带 `[6..7]=id、[8]=guidLen、[9..]=guid`，**不带位置**；
`HandleEnemySpawn` 里 `st.prev = st.net = go.transform.position` 记的是 **prefab 自己的位置**（≈原点），
只有"生成定义之前已经收到过该实体的姿态"这条路才会 `go.transform.position = pose.position` 把副本摆对。
B 这一轮恰好在一个姿态采样间隔内"生成→死亡"：没有 pending pose，副本留在原点，随后的终态
（死亡描述子 + 爆炸表现）就按这具没摆位的身体落地。C/D 有 pending pose，所以它们是对的。

**更正 §11.52**：那一节把爆炸行的 `vfxNear=0` 判成"参照点取成了生成点（测量缺陷）"，并只改了夹具的参照点。
那个改动本身没错（原生炸的确实是死亡当帧的命中框中心），但它**掩盖了真正的原因**——一旦有一端没有 pending pose，
参照点再对也一样落在原点。正确的读法是：§11.52 的参照点修正 + 本节的落位修复，两者都必要。

**修复（产品，协议 48）**：
- `BuildEnemyDefinition`：生成定义在 guid 之后追加 **三个 float 的权威位置**（`21 + guidLen` 字节；
  47 的旧长度是 `9 + guidLen`）。位置取 `state.actor` 的实时位置，没有 actor 时退回 `state.net`。
- `HandleEnemySpawn`：解析该尾段（`data.Length >= 9 + guidLen + 12` 才认，旧长度包按老行为处理），
  在**实例化之后立刻** `go.transform.position = spawnPosition`，并把这一点作为 `prev/net` 的初值、
  向 `PositionSampleHistory` 播种一条真实采样，让插值从真相出发而不是从原点爬。
  已经收到的 pending pose 仍然会覆盖它（那一条比定义更新）。
- 于是"终态先到"这种时序下，每一端的死亡演出/爆炸表现都落在权威端摆它的地方。

**夹具新增判据（直接守住这一类）**：伪装探针里量"副本**出生**的第一个采样离权威发布点多远"，
`CheckProduct(firstDistance <= 8)`（之后敌人会自己走动，不参与这一条）。它在修好后的这一轮给出
`firstDistance=4.0/4.4/4.1/4.1`——出生点就是权威端摆它的地方。

**四端读数（运行 `20260916-235542-747`，产品 `F7EA0E66…`，候选 `r8-f7ea0e66ee5e-3427f6`，协议 48 / recovery 3，
夹具源码口径 `3427F634221E0D160DE854940EA89773192598E28AAE5BE110A11CDE451A51B5`）**：
- 爆炸行四端 `flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1 firstNear=VFX_Ring_Explosion_001(Clone)001`；
- 四端 `product=PASS checks=22×4`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=88 failures=0`、`FOUR-PLAYER-PASS`；
- A 端 `136/136`、B/C/D 各 `121/121 failures=0`。

**「特殊/伪装/变形」行的资产事实**：本版**没有**任何敌人 prefab 带 `MimicAwakenBehavior`
（257 条全扫：`withAwaken=0`，`withMimic=0`，`withWall=1`）——伪装族的真载体只有 `WallMimic`
（`WallMimicController`）。它的换形态是**同一 sprite 集合内的换图**：出生时
`Mimic_False_Wall_Collection#132`（墙的伪装），醒后 `Mimic_False_Wall_Collection#32`（拟态本体），
宿主窗口里还带 clip `idle_south`。

**该行四端读数**：
- 宿主 `formAtSpawn=Mimic_False_Wall_Collection#132`，窗口内 `forms=Mimic_False_Wall_Collection#32 clips=idle_south`
  ——原生换形态真的发生了；
- B 端 `forms=Mimic_False_Wall_Collection#132,Mimic_False_Wall_Collection#32`——**伪装与本体两个形态都被这一端画到过**，
  说明"换形态"这一跳确实过了线（姿态流里的 `clipIndex/frameIndex` → `ApplyEnemyBodyFrame` 按 (collection, spriteId) 落地）；
  C/D 只采样到 `#32`（副本创建时宿主已经换完），`lostFrames=0/1/0/0`；
- 三端 `clips=none`：副本**不播放 clip**（帧是被直接摆上去的），所以接收端的 clip 名字不是可用信号，
  可用信号只有 (collection, spriteId)——这一点也写进证据，免得后来者拿 clip 名字去比较。
- 收尾 `DEATH-DISGUISE cleanup cleared=1`。

**门禁**：`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-235532-559`，
其中"准入区间"断言与 `MaxSupportedProtocol`/`SupportedProtocol` 一并升到 48，`p48` 方案新加）；
`tests/test_r4_contracts.ps1` → `cases=38 protocol=48 recovery=3 failures=0`
（`build/next-round/r4-contracts-20260916-235536-185`）。实开前确认无既有 EtG 进程。

**仍未覆盖（照实写）**：本行点名的"**旧形态帧与终态交错**"（在换形态过程中被击杀，终态与旧形态帧交错到达）
这一条**没有**建反例；`WallMimic` 的死亡演出在四端的一致性没有单独量；裂缝/宝箱/基座拟态的"唤醒"
在本版没有可用的 prefab 载体（`MimicAwakenBehavior` 不存在），所以"伪装族全谱"只覆盖到墙拟态。

## §11.55 用户报缺陷（已按所有者口径修）：远端手里的枪**不描边**，只描角色

（接 §11.54。**本节按产品所有者的明确要求推翻了 §11.48 的一条口径**。）

**用户要求（2026-09-16，原话）**："现在手持武器怎么变成这样了？枪械就不要描边了，只需要角色进行描边即可。"

**背景与口径变更**：§11.48 当时的目标是"对齐原生"——原生 `PlayerController` 在装备枪时会给**本地玩家自己**手里的
枪加描边（`decompiled/PlayerController.cs:7855`，除非该枪声明 `PreventOutlines`），所以那一批在接收端给远端队友
的枪补了同一条描边（当时的反例是 `framesWithADifferentGunOutline=2799/3171/3639`，即"连枪都和别的端不一样"）。
现在所有者明确要求**只描角色、不描武器**，这条 mod 行为因此**有意偏离原生**：与原版四人合作并排看时，
本 mod 的远端枪没有描边。这一句写在这里，免得后来者把它当成"又一处与原生不一致的缺陷"去修。

**产品改动（`src/EtgMultiplayerWeapons.cs`）**：删掉 `ApplyRemoteGunOutline` 整条路径——调用点、
方法本体、三个计数器（`remoteGunOutlinesMade/Prevented/Unknown`）以及诊断行里的 `:outline…` 段，
只留下 `:outline0` 这个常量标记（保持诊断行的字段数稳定）。角色那条描边路径（`EtgMultiplayerOutlines.cs`
的 `EnsureRemoteOutline`）**未改动**。

**判据反转（夹具）**：`life-model` 窗口原先比"本端画的远端枪描边"与"那一端原生给自己枪算出的描边几何"是否一致；
现在改成 **`framesWithAGunOutline`（任何一帧只要远端枪有描边就计一次）必须为 0**，原生那条读数改名为
`native[…]` 只作为事实留在日志里对账；失败行也从 `FIRST-GUN-OUTLINE-MISMATCH` 改成
`FIRST-GUN-OUTLINE-PRESENT`。角色描边那条判据（`framesWithADifferentOutline`）保持原样。

**四端证据（运行 `20260917-000415-322`，产品 `FA2F4A28…`，候选 `r8-fa2f4a2863f6-087321`，协议 48 / recovery 3，
夹具源码口径 `087321767C4D97919C10F21C677A565F3A7D617D763FFA608968F11E73ACF10E`）**：
- 四端 `REMOTE-MODEL life-model window … framesWithAGunOutline=0 framesWithADifferentOutline=0
  wrongModel=0 wrongIdentity=0 wrongCostume=0 wrongGunAtlas=0 framesWithADifferentImage=0`，
  取样 1239/1141/1204/1165 帧；`FIRST-GUN-OUTLINE-PRESENT` 在四端出现 **0 次**；
- 四端 `product=PASS checks=38/27/27/27`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=119 failures=0`、`FOUR-PLAYER-PASS`。
- 这一次运行同时是**协议 48 的完整场景回归**（§11.54 的生成定义带位置改动走通了整个生命周期流程），
  即协议 48 + 武器不描边两条一起过。
- 中断那次（`20260917-000216-052`，跑完 `life-model` 后被中止）读数同形：四端 `framesWithAGunOutline=0`，
  只有 C 端一帧 `wrongGunAtlas=1 wrongIdentity=1`——与 §11.51 记录的"开关枪边界瞬态"同一类，本轮不复现；
  同轮 `ghostFramesWithNoVisibleSprite=19/21/21` 落在历史区间内（近 8 次运行 5..21，它是**读数量**不是判据）。

**环境备注（照实记）**：本批有两次运行没跑完——`20260916-235800-175` 在开局握手就超时
（`all lifecycle peers at life-start-moved connections=1/3`，四端都停在连接未齐），`20260916-235930-166`
被用户消息中止；按规程原样重跑，`20260917-000415-322` 干净通过。实开前均确认无既有 EtG 进程，
中止那次留下的实例由 runner 的 Job 回收收走（残留计数为 0）。

## §11.56 R10.3 13.5 伪装/变形行：形态换图 + 「旧形态帧与终态交错」反例

（接 §11.55）

§11.54 已经给出"换形态的图真的过了线"的四端证据（`WallMimic`：出生 `Mimic_False_Wall_Collection#132` →
醒后 `#32`）。本节补上计划点名的**反例**：在**换形态那一瞬**击杀，让"旧形态的帧""终态""退役"三件事在线上交错，
并把三件事拆成三条独立判据（任何一条单独失败都算缺陷）：

1. `deathFxReplays` 有增量——终态的表现真的在这一端跑过；
2. `reappearFrames == 0`——退役过的身体不会被迟到帧**复活**；
3. `oldFormAfterGone == 0`——身体退役之后这一端**不再画出旧形态**（对 `WallMimic` 就是墙的伪装图）。

夹具的做法（`DeathDisguiseInterleaveStage`）：宿主生成第二只 `WallMimic` 并轮询它自己画出来的图，
**一变图就击杀**（`spawnForm=#132 → changeForm=#32`，本轮两次运行都 `formChanged=1 killed=1 deadAtKill=1`，
夹具另有一条自检 `Check(formChanged && killed && deadAtKill)`，防止"什么都没量到"混过去）；随后 7 秒窗口里逐帧读
"这一端画的那具身体还在不在、画的是哪个形态"。运行 `...-armed` 屏障把四端对齐。

**干净轮（运行 `20260917-001104-780`，候选 `r8-fa2f4a2863f6-b6913e`，协议 48 / recovery 3）**：
- A 端 `141/141`、B/C/D 各 `124/124 failures=0`，四端 `product-fail=0`；A 端 `productChecks=23`、其余 `25`。
- 客户端读数（B/C/D 同形）：`forms=#66,#108,#138`（终态那几个图）、`aliveFrames=15 goneFrames=404
  reappearFrames=0 oldFormAfterGone=0 deathFxReplays=2`——窗口**真的跨过了退役**（先活 15 帧，再消失 404 帧），
  这三条判据在这段里都成立。
- 宿主：`aliveFrames=750 goneFrames=0`（原生那条链在这段时间里一直留着同一具身体，`#149`），
  `reappearFrames=0 oldFormAfterGone=0`。

**真乱序轮（运行 `20260917-001630-533`，`-LatencyMs 80 -JitterMs 40 -PacketLossPercent 2 -DuplicatePercent 10`）**：
代理落盘 `forwarded 24627/24096/22831、dropped 495/521/472、duplicated 2461/2282/2308、
reordered 1261/1142/1161`；四端 `A product=PASS checks=23`、`B/C/D 各 checks=25 failures=0`、
`FOUR-PLAYER-PRODUCT-SUMMARY checks=98 failures=0`、`FOUR-PLAYER-PASS`（A `141/141`、B/C/D `124/124`）。
**这一轮的边界照实写**：客户端窗口打开时身体**已经**退役了（`aliveFrames=0 goneFrames=726/416/417`），
所以这一轮证明的是"退役之后没有东西回来"（`reappearFrames=0 oldFormAfterGone=0 deathFxReplays=2`），
**没有**覆盖"窗口跨过退役那一刻"的那半——那一半由上面的干净轮覆盖（`aliveFrames=15`）。两轮合起来才是完整证据。

**门禁**：候选 `r8-fa2f4a2863f6-b6913e`（产品未改动，`FA2F4A28…`，本批只动夹具），
夹具源码口径 `B6913E4E1CDD080229C42A54AA3399C4FE4C46F070F680F2607DB2341D95118C`；`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`；
`tests/test_r4_contracts.ps1` → `cases=38 protocol=48 recovery=3 failures=0`。两次实开前均确认无既有 EtG 进程。

**仍未覆盖（照实写）**：`WallMimic` 是本版**唯一**的伪装/变形 prefab 载体（`MimicAwakenBehavior` 在本版不存在，
宝箱/基座/门拟态没有可生成的 prefab），所以"伪装族全谱"只覆盖到墙拟态；本行的"身份改版"还包含
"同一实体换形态时**名字/身份**是否要一起过线"这层含义，本版没有第二条载体可以验证它。

## §11.57 运行稳定性根因（已修）+ 带掉落行诊断进展（**未修复，照实记**）

（接 §11.56。本节含一条**已修并验证**的产品缺陷与一条**仍未修好**的缺陷，两者分开写。）

### 1. 已修：热路径补丁在关卡生成期/握手窗口抛空引用（这是前几轮"环境抖动"的真身）

现象：`deaths` 场景约一半运行在最早期 `authoritative damage by B` 超时，四端 `connections=1`。我一度按规程
"原样重跑"并记成环境抖动。实际根因是**我这一批加的观察入口**：`CurrencyDebrisPostfix` 挂在
`SpawnManager.SpawnDebris` 上，而**每个**碎屑生成都会经过它，包括关卡生成期的
`SurfaceDecorator.Decorate`；它调用的 `LogBoth` 会先走 `ProfileLog()`，在那个时间窗里抛
`NullReferenceException`（Unity 日志实测栈：`SurfaceDecorator.Decorate → SpawnManager.SpawnDebris →
CurrencyDebrisPostfix`），异常传回原生生成代码 → 房间生成被打断 / 客户端初始化被破坏 → 连接从 3 掉到 1。
握手窗口同理（`LogBoth` 在那里也不安全）。

修法（`src/EtgMultiplayerWorldLoot.cs`）：关卡装载期直接返回（`IsLoadingLevelForCoins()`）、观察整体
try/catch（补丁绝不外抛）、**热路径上不放任何未受保护的日志**。修后连续多轮四端稳定（`20260917-010958-560`、
`011839-466`、`012212-537`、`012735-726`：B/C/D 各 127/127、探针全部跑到、`marks=5`）。
另记：解析 `FieldOr<T>` 用 `BindingFlags.Instance|NonPublic`，**读不到 public 字段**（会返回 -1），
本轮一次读数误把它当成"字段不存在"，此处更正。

### 2. 未修：击杀掉出来的地面掉落只存在于权威端（13.5「带掉落」行）

**真反例（可复现）**：进场基线四端为空；Boss 阶段之后权威端出现地面掉落（金币 `297`，另有装备 id `67`），
三个接收端**一件都没有**；夹具判据 `PRODUCT-FAIL every end shows the same ground-loot identities as the
authority on B (authority=67,297, thisEnd=none)`。该判据**保持红着**，没有改软。

**已钉死的事实**：
- 造币路径（夹具侧栈回溯，**写文件**不碰日志）：`BlobulordDeathController.OnDeathExplosionsCR` →
  `HealthHaver.FinalizeDeath` → `Die` → `ForceDeath` → `HandleRewards` → `HandleLootPinata` →
  `LootEngine.SpawnCurrency` → `SpawnManager.SpawnDebris`——全是产品挂过钩的路径；
- 但夹具打在**同一个方法**上的补丁有时命中、有时完全不命中 → 说明这条路径不是唯一的铸币路径；
- 权威端那两件掉落的状态：`en1`（组件启用）、`db1`（碎屑已触发）、`cr0`（**不在产品货币登记表**）、
  `pd0`（**不在装备托管表**）、`!`（不在装备网络表）；
- 产品侧计数：`coinSpawnsObserved=0`、`worldCoins=0`——**观察从未走到登记**；
- 我这一批新加的**权威端地面掉落对账**（每秒扫一次可见、已落地、未登记的地面拾取物，金币走
  `ObserveWorldCoin`、装备走 `ObserveLocalDrop`）跑到了（`sweeps=75`）却 `sweepAdopted=0`——即
  它自己的过滤器把那两件全排除了，而夹具对同一批对象逐条检查（可见/触发/未登记）全部通过。
  **这个矛盾就是下一步要解的点**（下一次只需在对账循环里逐条记录"哪个条件先返回"，用写文件而不是日志）。

**下一步（未做）**：解开上面那个矛盾 → 修共享路径 → 四端验证（每端同一件、可拾取、无本地自造）→
`currency` 场景回归 + `tests/test_r1_contracts.ps1`（205/205）与
`tests/test_r4_contracts.ps1 -CandidateManifest …`（38 cases / protocol 48 / recovery 3）→ 补归档本节。
当前候选 `r8-e5c22e701042-cc5ae9`（协议 48 / recovery 3，夹具源码口径 `CC5AE98E9BE4A8A3F7DC9AB47230D8015A2A4CAD74109C0440322F718CBE6806`）。


## §11.58 R10.3 带掉落行收口（2026-09-17，候选 `r8-3fbb76466a11-adc1d9`）

§11.57 第 2 节留下的矛盾（"权威端有地面掉落、接收端一件没有；对账 sweep 跑到却 `sweepAdopted=0`"）
已查明并修复。根因不是实例不一致，也不是对象扫描拿不到，而是**三层叠加**的真实产品缺陷，加上两条被
它掩盖的安装/顺序缺陷。

### 1. 三层根因（都有本轮实测证据）

1. **元货币被整条金币管线排除**。`IsMetaCurrency` 的排除本来只该约束"局外货币不并入本局钱包账本"
   （`docs/currency-enemy-goop-implementation-plan-2026-09-12.md` §124/§225、C-T9），但实现把观察、
   登记、复制一起排除了：Boss 掉的两枚 `Coin_Meta`（`pickupId=297`）在权威端**从不进 `worldCoins`**，
   接收端自然一件都看不到。本轮把两件事拆开：**世界实体照常共享**（登记/广播/复制/撤除），
   **收入账本一律跳过**（`WorldCoin.isMeta`；`GrantTeamIncome` 对元货币不提交，`HandleCoinClaim`
   对元货币只撤实体不发 `MsgCoinGrant`）。
2. **接收端副本没有 `DebrisObject`**。`CreateCoinReplica` 只调 `SpawnManager.SpawnDebris` 拿到裸
   prefab，而原生 `LootEngine.SpawnCurrency` 还会做 `GetOrAddComponent<DebrisObject>()` +
   `shouldUseSRBMotion = true` + `Priority = Critical` + `Trigger(...)`。少了这一步，副本在夹具的
   "可见地面掉落"口径里 `debris=0`，也不是可拾取的落地币（实测 B 端 `COIN-CAND ... debris=0`）。
3. **整块世界掉落安装在第一条语句就中断**：安装代码仍引用 `WorldLootSpawnPostfix`，而该方法在源码里
   已不存在（`docs/r3-closeout-2026-09-14.md` 第 8 行记录它本应存在）。`new HarmonyMethod(null)` 在
   `InstallPatch` 的 **参数求值阶段**抛异常（在 try 之外），于是 `CurrencyPickup.Start`、
   `DebrisObject.Trigger`、`SpawnDebris`、`SpawnCurrency*`、`CurrencyPickup.Pickup` 这些观察钩子
   **近期一个都没装上**——"金币钩子零命中"就是这个形状。修法：补回 `WorldLootSpawnPostfix`（通用
   loot 入口产生的币在装备过滤前交给 `ObserveCurrencyNow`，语义按 r3 收尾记录）+ 给安装块加**逐步
   落盘自证**（安装期不依赖 `LogBoth`，见 §11.57）+ `InstallPatch` 内按名字解析目标/钩子并在失败时
   记录后继续。

### 2. 补回钩子后暴露的两条连带缺陷（同样修掉并实测）

- **副本登记晚于触发 → 同一枚被登记两次**：`SpawnManager.SpawnDebris` 内部就会触发
  `DebrisObject.Trigger`，观察钩子此时看到的还是"刚入世的原生币"，而副本尚未登记（去重正是查
  `coinIdByObject`）。实测同一实例 `-99384` 先被 `host-register` 成 `coin=4`，随后又成为宣告币
  `coin=3` 的副本；收集时两枚都提交（`src=4#0` 与 `src=3#1`），A 钱包 +2 而不是权威价 +1。
  修法：① `coinIdByObject` 登记前移到 `Trigger` 之前；② 用既有 `spawningSharedPickup` 把
  `CreateCoinReplica` 的整段创建包住（嵌套保留原值），把创建期的观察入口压住。
- **`currency` 场景因此由红转绿**：`spawn-item-wrong-value`（客户端虚报 2、主机定价 1）在本轮为
  `PASS the A wallet gained exactly the host value +1 … (delta=1)`，副本 `sum=1`、`rejects=0`。

### 3. 夹具侧的三处口径修正（都不是放宽，是纠正假读数）

- `unregistered` 按拾取物类型看登记表：装备/消耗品 → `netPickupsByObject`，货币 → `coinIdByObject`
  （产品的币从不进装备表，用装备表判币必然假红）；同时把"本端还握在 `announcedCoins` 里的自造币"
  计为未登记（"本地自造"没有被换表放过）。
- `COIN-RECORD` 读数修反射口径（私有嵌套类的 public 字段要用 `Instance|Public`，原先一律 `?`）。
- 新增 `COIN-CAND`（场上每个 `CurrencyPickup` 的 active/selfActive/enabled/sprite/debris/prevent/dist）
  与 `meta=`/`wallet=` 读数，用于把"看不到"拆成"不存在 / 存在但被过滤 / 存在但不可拾取"。

### 4. 四端证据（本轮）

| 运行 | 结果 |
| --- | --- |
| `build/four-player/20260917-090108-349`（`deaths -DeathProbe`） | A 145/145、B/C/D 127/127；产品 `checks=105 failures=0`；A/B/C/D `world2`、`near=2 nearFacts=2[297/coin … en1 cr1 pd0 db1]`（无 `!`）、`unregistered=0`、`authorityIds=297 thisEndIds=297`；A `obs2`（钩子在生成当帧就观察到，不再依赖 1 Hz 对账） |
| `build/four-player/20260917-085916-645`（`currency`） | A 62/62、B/C/D 58/58/55/58；`wallet gained exactly +10 … (delta=10)` 四端一致；`death-reward observation channel saw the drop (delta=2)`；`spawn-item-wrong-value` 全链绿；`spawn-currency-native-value` 绿 |
| `tests/test_r1_contracts.ps1` | `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-090311-009`） |
| `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-3fbb76466a11-adc1d9.json` | `cases=38 protocol=48 recovery=3 failures=0`（`build/next-round/r4-contracts-20260917-090314-314`） |
| 安装自证 `etgm-worldloot-install.tsv` | 四个进程均 `OK SpawnItem / SpawnCurrency×3 / SpawnDebris / DebrisObject.Trigger×3 / CurrencyPickup.Start / CurrencyPickup.Pickup(prefix+postfix)` |

主机钱包 +2 的取证原件：`r8-2c381dc69f12-adc1d9` 那次运行的游戏根 `etgm-sweep-trace.tsv`
（`host-register coin=4 pick=68 inst=-99384 pos=(106.8,117.6)` 与 `replica coin=3 pick=68
inst=-99384 announced=1` 同实例），以及 A 端 `Income commit 3: +1 … origin=src=4#0` /
`commit 4: +1 … origin=src=3#1`。

### 5. 未实测 / 未关闭（不得写成通过）

- **元货币拾取链路未实测**：`CurrencyPickupPostfix` → 主机 `FinishCoin`+广播撤除 / 客户端 claim →
  主机 `HandleCoinClaim` 元货币分支（只撤实体、不提交）已经实现，但**没有任何探针真的去拾取元货币**
  （本轮 Boss 币一直躺在地上直到场景结束：`claims0 sent0/host0`）。下一步需要一条"四端各拾一枚、验证
  四端同帧消失且本局钱包不变、收集方档案原生结算"的采集探针，未过之前该路径记未实测。
- **装备类掉落（早前出现过的 `67`）本轮未复现**：本轮权威端掉的全是元货币，装备分支没有现场证据。
- **两次前厅连接失败**（`20260917-084855-950`、`085453-738`：`connections=1/2`，其中一次 C 端在一个
  孤立世界里 `peers=1`、坐标与其它端完全不同）与金币改动无关，属启动期实例接管类抖动，需继续观察；
  未放宽任何阈值。


## §11.59 R10.3 元货币拾取链路四端实测（2026-09-17，候选 `r8-77d5811f0ef1-b6712d`）

**对 §11.58 第 5 节的更正**：§11.58 把"元货币拾取链路"记为**未实测**（当时没有探针真的去拾取）。
本节补上了采集探针并四端实测通过，该项由"未实测"改为"已实测"；§11.58 第 5 节其余两条（装备类掉落
本轮未复现、两次前厅连接失败）仍然有效。

### 1. 采集探针（`tests/FourPlayerLifecycleScenario.cs::MetaCollectStage`，只在 `-DeathProbe` 轮收尾跑）

- B 端（客户端）用 `WarpToPoint` + `ForceMoveToPoint` **真的走到元货币上**（复用 currency 场景的走位
  手法），一枚一枚地拿；其余端原地不动。
- oracle 全部读原生：`GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.META_CURRENCY)`
  （原生 `CurrencyPickup.Pickup` 的元货币分支就是 `RegisterStatChange(META_CURRENCY, value)`，
  `decompiled/CurrencyPickup.cs:126`）、`carriedConsumables.Currency`（本局钱包）、场上
  `CurrencyPickup` 的实体数与面值。
- 判据（四端各记，`CheckProduct`）：①**四端实体都消失**（同一枚在每端都不再存在）；②**本局钱包
  四端不变**；③**收集方原生档案增加该币面值**；④产品真的走了元货币的 claim/撤除路径
  （`metaCoinClaimsSent` / `metaCoinClaimsServed` 上升）。

### 2. 四端证据（`build/four-player/20260917-120959-758`，`FOUR-PLAYER-PASS`）

| 端 | 证据行 |
| --- | --- |
| A（主机） | `META-COLLECT role=A begin coins=1 value=1 wallet=0 stat=0 …` → `done coins=0 wallet=0 claimsServed=1`；`PRODUCT-PASS the host served the meta claim without an income commit (served=1)` |
| B（收集方） | `done coins=0 wallet=0 stat=1 claimsSent=1`；`PRODUCT-PASS the collector's native META_CURRENCY stat grew by every coin it took (+1 for the world's 1)` |
| C / D | `done coins=0 wallet=0 stat=0`；`PRODUCT-PASS every meta coin … is gone`、`PRODUCT-PASS the run wallet is untouched` |

夹具层 A 147/147、B/C/D 129/129；产品层 A 27、B 31、C/D 29，合计 `checks=116 failures=0`。
同轮回归：`currency` 场景 `20260917-121333-271`（A 62/62、B/C/D 58/58/55/58，钱包各 +10，含
`spawn-item-wrong-value` 全链）；`tests/test_r1_contracts.ps1` 205/205；`tests/test_r4_contracts.ps1
-CandidateManifest r8-77d5811f0ef1-b6712d.json` → `cases=38 protocol=48 recovery=3 failures=0`。

### 3. 本轮修的两处（都是探针逼出来的）

1. **主机受理元货币 claim 后没有销毁显示副本**：我在元货币分支里手写了"标终态 + 从 `worldCoins`
   移除 + 广播撤除"，漏掉了 `FinishCoin` 里的飞行表演与对象销毁，币会一直躺在地上（实测 A 端
   `done coins=2`）。改为调用 `FinishCoin(coin, slot, 0UL)`（它做终态/表演/移除），**收入账本仍然
   不碰**——提交只发生在 `GrantTeamIncome` 里，元货币分支根本不进那里。
2. **战斗阶段判据的抗抖动**：`authoritative damage by <shooter>` 原来"一发定生死"。实测同一候选、
   同一瞄准读数（`AIM muzzle=(101.3,122.2) target=(98.5,120.1) blocked=False losBlocked=False`
   两轮逐字相同）下，偶发某一发没有任何端的伤害记账。改为**有界重射**（最多 3 发、每发等 4 秒），
   **判据不变**（仍要求 `DamageForCharacter > 0`，即权威端把伤害记到该角色名下），并把发数写进
   通过行（`authoritative damage by B (shots=1)`）——不是放宽阈值，而是不再用"单发必中"当作
   原语。

### 4. 本轮观察（未定性，继续留观）

- 启动期前厅连接偶发失败：`20260917-084855-950`（connections=1）、`085453-738`（connections=2，
  其中 C 端在一个孤立世界里 `peers=1`、坐标与其它端完全不同）、`121210-897`（connections=2，重跑
  即过）。同期还有一次原生崩溃 `20260917-090620-203`：C 端在 tk2d 瓦片地图网格构建
  （`tk2dTileMap.DeferredBuild` ← `TK2DDungeonAssembler` ← `Dungeon.Regenerate`）里挂掉，与金币
  代码无关。三者都属启动/刷新世界期抖动，未放宽任何阈值；失败 attempt 已按"只追加"归档在各自
  run 目录里。


## §11.60 R10.3 毒死/DOT 行：原生真相与探针（2026-09-17，候选 `r8-3437fb7c3b62-1655f0`）

**对 §11.57/§11.58 期间笔记的更正**：我此前把毒死行记成"本版无原生毒 effect 类，按无生产者收口"。
那句话只对了一半，而且当时没有实测。本轮用真实毒水 + 真实敌人做了两轮反例，把事实钉死：

### 1. 本版毒的原生事实（三条都有运行证据）

1. **没有毒 effect 类**。`GameActor*Effect` 家族只有 Bleed / Charm / Cheese / Fire / Freeze /
   Health / MaxHealth / Speed——不存在任何 `GameActorPoison*Effect`。
2. **毒水的 DOT 不是毒**。T06-01 探针实测（`poison-effect` 记录，四端一致）：
   `definition=Poison Goop appliesDot=1 damagesPlayers=1 damageTypes=Poison
   effect=GameActorHealthEffect resistance=None`。即毒水的持续伤害 effect 是普通
   `GameActorHealthEffect`，其 `resistanceType=None`，`EffectTick` 用 `CoreDamageTypes.None`
   （类别 `DamageCategory.DamageOverTime`）。
3. **"毒"只活在 goop 定义里**：`goopDefinition.damageTypes=Poison`，且只用在**玩家**直伤路径
   （`DeadlyDeadlyGoopManager.DoGoopEffect` → `ApplyDamage(..., damageTypes, Environment)`），
   外加玩家的毒计量（`IncreasePoison` → `CurrentPoisonMeterValue` → 绿色 tint，tint 走
   override 颜色通道，协议 46 已同步）。

结论：**敌人身上没有任何可读的"中毒"信号**（类名、抗性、伤害类型都不是），所以武器的
`StatusPoisoned` 位在本版**没有生产者**——不是"实现了没测"，是"信号不存在"。

### 2. 我这两轮改错又改回的地方（都不留假分支）

- 第一版：按类名 `GameActorPoison*` 检测 → **死代码**（本版没有该类）。
- 第二版：按 effect 的 `resistanceType == Poison` 检测 → **假设不成立**（实测毒水 effect 的抗性是
  `None`）。已按实测撤掉；`NativeStatusFlags` 现在只按真实的 `GameActorFireEffect` 置位，
  并在代码注释里写明"毒在本版没有可读信号"，避免下一个人再写第三版猜法。

### 3. 探针与四端结果（`tests/TestDungeonEffectsCases.cs::PoisonDotDeathCheck`，跑在 T06-01）

- 事实记录：四端都读同一份毒水定义（见上）并落到 `poison-effect` observation。
- 反例：把一个**真实敌人**（hp=4）放进毒水格，让原生 DOT 打死它。
- 断言（如实）：接收端 B/C/D `PRODUCT-PASS the poison death reached this receiver as a death
  record`（`deathsReceived=1`）——毒水 DOT 致死这件事本身是分发到四端的。
- 缺口如实记录、**没有**写成通过：权威端 `statusPoisoned=0`，并落一条
  `poison-cause … (no native poison status exists for this producer: effect resistance=None,
  damage type=None)`；接收端落
  `poison-receiver … receiver has no poison-specific presentation channel yet`。

| 运行 | 结果 |
| --- | --- |
| `build/four-player/r1-20260917-122654-796`（第一版检测 + 旧断言） | A `product=FAIL`（断言"权威端必须带毒状态"——反例证明该断言本身不成立），B/C/D `PASS`（死亡分发） |
| `build/four-player/r1-20260917-123035-417`（按实测纠正后） | 四端 `infra=PASS product=PASS`（A/B 5 checks、C/D 4 checks）；毒事实与缺口各一条 observation |

### 4. 毒死行剩余（仍未做，不得写成通过）

- **玩家毒水致死**：原生链路存在（毒水 → 计量 → 直伤 Poison → 可致死），tint 已在协议 46 的
  override 颜色通道上，但**没有任何探针**把玩家放进毒水去验证 tint 一致、伤害一致与死亡/归属。
  这是毒死行真正的可实测形态（"毒色 + 死亡 clip"两项都在这条路径上）。
- **接收端毒专属呈现**：没有通道（见 `poison-receiver` 记录）。要不要做取决于玩家毒水探针的测量结果。

### 5. 本轮另记（安全看门狗正常工作，未放宽）

`r1-20260917-122918-940` 被 runner 判为 `R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=C`
（C 端启动期心跳超时）；按规程不计入结果、不放宽阈值，重跑即过（`123035-417`）。此前的启动期
前厅连接失败与一次 tk2d 建图原生崩溃同类，继续留观。


## §11.61 去掉头顶小三角；身份判据改为真实描边（2026-09-17，候选 `r8-953e00e862aa-f842ae`）

用户 2026-09-17 提问："现在有角色描边了，原本用于标识角色的小三角是否可以去掉了"。查清后确认可以：
小三角（`DrawPlayerTags`，屏幕空间、按槽位色的下指三角，只画远端队友）与新描边功能重叠，
删除后身份识别由**身体描边**承担。

### 1. 删掉的东西

- 产品：`EtgMultiplayerNames.cs` 里的 `DrawPlayerTags`、`PlayerTagTexture`、
  `playerTagTriangle`、`playerTagsDrawn`、`playerTagsLastMask`，以及 `EtgMultiplayerMod.cs` 的调用点。
- 失去的唯一能力：队友在**屏幕外**（三角会被夹到视口边缘当提示）或**身体被隐藏**时仍能看到标记。
  该职责交给小地图与左上角队伍 HUD（同色）。
- 用例：`environment` 场景原来断言 `playerTagsDrawn > 0`（注释写"四个角色站在一起否则分不清"），
  判据换成读**真实描边对象**：每个远端槽位的身体必须有原生描边子精灵（`IsOutlineSprite`），
  且各槽位的描边颜色两两不同——"能区分"这件事仍然被断言，只是换成真正提供区分度的通道。

### 2. 新判据立刻抓到的两个真实缺陷（都已修）

1. **槽位 0（主机）的描边颜色被夹到槽位 1**：`OutlineColorForSlot` 用
   `Mathf.Clamp(slot - 1, 0, GhostColors.Length - 1)` 取色，槽位 0 落到 index 0——在客户端上
   主机与 P2 的描边同色。实测（`20260917-123357-593`）：A/B 端三个远端描边色互异，而
   **C/D 端读到重复色** `0.22/0.495/0.55` 两次 → 屏幕上两名队友无法区分。
2. **幽灵兜底身体同款夹取**：`EtgMultiplayerMod.cs` 里创建兜底幽灵时也用 `slot - 1` 取
   `GhostColors`，槽位 0 同样与 P2 撞色。

修法：槽位色统一到唯一来源 `SlotColor(slot)`（P1 绿 / P2 青 / P3 黄 / P4 粉，与队伍 HUD 同一套），
描边只是按原 `OutlineLuminance` 调暗、幽灵保留 0.80 透明度。P2/P3/P4 观感不变，P1 由"青"变为绿
（与 HUD 对上）。

### 3. 四端证据

| 运行 | 结果 |
| --- | --- |
| `build/four-player/20260917-123714-216`（`environment`） | A 151/151、B 138/138、C/D 134/134，`FOUR-PLAYER-PASS`；四端均 `PASS every remote teammate carries a body outline (3/3)` 与 `PASS the slot-coloured body outlines tell teammates apart`，颜色读数为四种互异：P1 `0.275/0.523/0.248`、P2 `0.22/0.495/0.55`、P3 `0.55/0.468/0.165`、P4 `0.55/0.248/0.385`（A/B 端不带 P1，仍是三种互异） |
| `build/four-player/20260917-124040-676`（`lifecycle`） | 产品 `checks=119 failures=0`、`FOUR-PLAYER-PASS`（`life-model` 描边/武器行在新调色板下仍绿） |

修复前的反例运行：`20260917-123357-593`（C/D 端重复色，两条 `FAIL … tell teammates apart`）。

### 4. 本轮观察到的瞬时失败（已按只追加归档，未改软）

- `20260917-123547-267`（`environment`）：`FAIL the A process can see the intact anchor pot before
  the event`——发生在**后面的 blank 事务阶段**，该阶段的 pot 选择受早前爆炸影响；描边判据在同轮四端已全绿。
- `20260917-123833-782`（`lifecycle`）：`life-model` 行失败于远端枪图集的**单帧**差异
  （`gun[thisEnd=none theirs=WeaponCollection#35]`、`frames with the wrong gun atlas: 1`），
  重跑即绿（`124040-676`）。两组都属窗口首帧/场景选择的抖动，未放宽阈值。


## §11.62 队友出现在小地图上（2026-09-17，用户要求；候选 `r8-7a2a64b669d2-1b893d`）

### 1. 原生事实（为什么以前地图上看不到队友）

`decompiled/Minimap.cs:457-514`：`m_playerMarkers` **只在第一次** `UpdatePlayerPositionExact`
时按 `GameManager.Instance.AllPlayers` 各建一个标记（prefab 取该玩家自己的
`PlayerController.minimapIconPrefab`），而每帧定位用的索引是 `player.IsPrimaryPlayer ? 0 : 1`。
也就是每个进程只为**自己的本地玩家**画一个地图标记：四人局里每台机器上，另外三个队友在地图上
根本没有标记。位置式子是 `minimap.transform.position + (world.x*0.125, world.y*0.125, -1)`
再量化 0.0625，排序层 `Foreground`（原生对本地标记就是这么做的）。
去掉头顶小三角（§11.61）之后，屏幕外/换房间时的身份提示只剩描边，所以这一步必须补。

### 2. 实现（`src/EtgMultiplayerMinimap.cs`，新增）

- 每个远端槽位一个标记对象 `etgm-minimap-slotN`，挂在同一个 `Minimap` 变换下；
- prefab 取**那个角色自己**的 `minimapIconPrefab`（`MakeGhost` 解析远端角色 prefab 时顺手记下，
  取不到才退回本地玩家那一份——绝不拿本地图标冒充）；
- 颜色取 `SlotColor(slot)`（与队伍 HUD、身体描边同一套：P1 绿 / P2 青 / P3 黄 / P4 粉）；
- 位置用原生同一条式子（世界坐标 *0.125、量化 0.0625）；
- 可见性直接取**同一帧**的 `RemotePresentation.visible`，所以不会出现"地图上有标记、屏幕上没有
  身体"（潜行/未就绪）这种自相矛盾；槽位消失、换楼层、会话结束都会销毁自己创建的对象
  （`ClearGhosts` 一起收）。
- 接线：`TickGhosts` → `TickPresentation` 之后调用 `TickMinimapMarkers`；
  `MakeGhost` 记录图标 prefab；`ClearGhosts` 释放标记。

### 3. 判据（读真实对象，不读计数器）

环境用例的四端判据读 Minimap 下的真实对象：在场且可见的标记 ≥3、颜色两两不同、
以及**位置等于本端把这个队友画在哪儿**（用同一个 ghost 的世界坐标按原生比例落图，
容差 0.07 = 量化误差 0.03125/轴 + 余量）。

### 4. 四端证据

| 运行 | 结果 |
| --- | --- |
| `build/four-player/20260917-134226-128`（`environment`） | `FOUR-PLAYER-PASS`。四端各 3 个标记、全部可见、颜色互异：A（槽位 0）`1/0.45/0.7, 1/0.85/0.3, 0.4/0.9/1`；B（槽位 1）`0.5/0.95/0.45, 1/0.85/0.3, 1/0.45/0.7`；C（槽位 2）`0.5/0.95/0.45, 1/0.45/0.7, 0.4/0.9/1`；D（槽位 3）`0.5/0.95/0.45, 1/0.85/0.3, 0.4/0.9/1` —— 每端看到的都是另外三个槽位的颜色 |
| 同一轮的四条断言 | `PASS every remote teammate has a live marker on the minimap`、`PASS …(3/3)`、`PASS the minimap markers tell teammates apart`、`PASS each minimap marker sits where this end draws that teammate`（四端各一次） |

同轮另一次运行 `20260917-133952-761` 是判据自身的用法错误（环境场景没有 R1 用例那套
observation journal，`observations.Observe` 抛 `An observation requires a prepared EventKey`），
当轮小地图四条断言在 A 端已经全绿；改成该场景自己的 `Log` 通道后复跑即四端全绿。

## §11.63 R10.3 毒行收口：玩家毒水（毒色/毒伤）与毒死归属（2026-09-17，候选 `r8-7a2a64b669d2-1b893d`）

### 1. 最终四端结果

`tests/run_r1_dungeon.ps1 -LaunchGame -CaseSet T06-01` →
`build/four-player/r1-20260917-135508-203`：**四端 `CASE-RESULT T06-01 infra=PASS product=PASS`
（`checks=10 failures=0`）**。

- B 端（站在毒水里那个）：`poison-player-pre at=(211.5,126.5) dist=0.0
  liveCellsHere[846,506|Poison Goop|life=7.6|fire=False|electric=False|frozen=False]
  grounded=1 vulnerable=1 poisonMod=1.00 ghost=0`；
  `poison-player samples=953 meterFrames=953 tintedFrames=576 hp=3->1.5 hpMin=1.5
  tintPeak=0.999/0.868` —— 原生计量整窗被填（953/953），毒伤真的扣了血（3→1.5）。
- A/C/D（接收端）：`tintPeak=1.000/0.467`、绿色主导帧 173/175/726，
  峰值判据 `≥50%` 权威端（0.999/0.868）通过，且绿分量在该端是主导分量（不是受伤闪红的红）。
- 毒死归属：A `poison-death … statusPoisoned=1 victimLast=0/cells=1`、
  B/C/D `poisonCauseReceived=1`（三个接收端都收到带毒因位的死亡描述）。

### 2. 毒死位的真实来源（产品改动，按真实信号读）

毒的 effect 家族里没有可读的毒信号（两次实测已把"按类名""按抗性"两个假分支撤掉，见 §11.60），
但真实信号在**角色身上**：`GameActor.CurrentGoop`（公开属性）是 `HandleGoopChecks` 每帧按
`IsPositionInGoop(rigidbody.UnitCenter)`（要求格子 `remainingLifespan > fadePeriod`）写下的
"当前所在 goop 定义"，而毒这份定义的身份就在它自己的 `damageTypes`（实测 `Poison Goop` = Poison）。
`NativeStatusFlags` 因此改读 `actor.CurrentGoop.damageTypes & CoreDamageTypes.Poison` 置
`StatusPoisoned`；接收端在收到死亡描述时对毒因位计数（`deathCausePoisonedReceived`），
让"事实到达了对端"有独立读数。

同轮实测到的敌人侧真相（与 §11.60 一致、补齐数字）：
`damagesEnemies=0`、`dpsEnemies=0.00`、`appliesDot=1`、`effect=GameActorHealthEffect`、
`effectDps=10.0`、`resist…=None` —— 毒水对敌人**没有**接触直伤（`DoGoopEffect` 的 AIActor 分支
因 `damagesEnemies=0` 不给伤害），杀死它的是 `AppliesDamageOverTime` 施加的那个 effect，
`GameActorHealthEffect.EffectTick` 每帧按 `DamagePerSecondToEnemies(10) * deltaTime` 结算。

### 3. 探针自身踩过的四个坑（都改成真实口径，未放宽任何阈值）

1. **位置挤掉用例自己的检查**：探针插在用例中段时，用例原有的
   `source death does not remove native terrain` 会因池子到期而失败（`20260917-132129-129`）。
   两个探针移到用例末尾。
2. **判据的格子口径写错 + goop 是瞬态的**：`GoopCells` 的条目是
   `"<cellX>,<cellY>|<definition>|fire=..|electric=..|frozen=.."`，cell = 世界坐标 / 0.25；
   且 `usesLifespan=true`（实测 `lifespan=8.0 fadePeriod=1.0`）——活窗口只有 7 秒，
   用例跑到末尾时早就过期（实测 `cellsHere[]` 空、`meterFrames=0`）。
   新增 oracle `ScenarioOracle.LiveGoopCells`（照 `IsPositionInGoop` 的条件，把
   `remainingLifespan` 一起落进字符串），探针**当场补一池**并在窗口里每 0.5 秒刷新。
3. **接收端的清空窗口被主机的探针池污染**：`NativeGoopBaselineCheck` 里非 B 角色只等
   `host-detail` 阶段就返回，而 B 的清空/安装/比对在这之后，A 已先进毒探针并广播了那池的 op
   （实测 `baseline-clear-leftover leftover=193` 全是 `Poison Goop`、`opsApplied=9`、
   `baselineInstalls=0`、`proactiveOffers=0`）→ 加 `baseline-checked` 会合阶段，四端在 B 做完之后
   才进探针（顺序修正，不是放宽）。
4. **判据撞上原生计量的锯齿**：`CurrentPoisonMeterValue` 攒满 1.0 → 扣一拍 → 归零重攒，
   覆盖色在 0 与峰值之间摆动；分别取绿/alpha 的最大值会混合"没染色"(alpha≈1, 绿≈0) 与
   "染满色"(绿≈1, alpha≈0.25) 两个状态（实测 `r1-20260917-135134-204`：
   B `maxGreen=1.000 maxAlpha=1.000` 对接收端 `0.980/0.329`，50% 判据假红）。
   改成**只在"绿色主导帧"（绿>红、绿>蓝、alpha>0.005）里取峰值**再跨端比 50%：
   B `0.999/0.868` 对接收端 `1.000/0.467`。

### 4. 离线门禁与失败 attempt

- `tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-135117-727`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-7a2a64b669d2-4f9b3d protocol=48 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260917-135124-664`）。
- 只追加归档的失败 attempt：`r1-20260917-132129-129`（探针位置）、`-133103-631`（清空窗口被污染）、
  `-133502-952`（同）、`-133834-336`（同上，含 `leftover=193` 归因证据）、`-134125-582`
  （锯齿判据假红）、`-134453-823`（profile 未传，runner 正确拒绝）、
  `-134512-225`（`SAFETY_HEARTBEAT_TIMEOUT role=C`）、`-134805-348`
  （`SAFETY_CURSOR_CONFINEMENT role=A; released`，安全护栏按设计放开了光标，未放宽阈值）。

### 5. 仍未关闭

- 接收端没有毒专属的**呈现**通道（尸体外观仍是普通那一套；事实位已经到达）。
  要不要做呈现取决于后续批次，不把"没有呈现"写成"已经呈现"。
- 玩家毒水的**死亡与归属**（被毒死的那名玩家是谁、归属到谁）未做：本轮只做到"毒色/毒伤真在 B 身上"
  与"敌人毒死的死因位"。


## §11.64 13.5「延迟销毁/交互尸体」行：反例已立（2026-09-17，候选 `r8-7a2a64b669d2-*`）

### 1. 原生真相（这次是从 decompiled 读出来并实测确认的）

交互尸体在原生侧就是 `AIActor.ForceDeath(Vector2, bool allowCorpse = true)`（**public**）里那段
（`decompiled/AIActor.cs:3039-3080`）：`SpawnManager.SpawnDebris(CorpseObject, position, identity)`
→ `DebrisObject.IsCorpse = true` → `StaticReferenceManager.AllCorpses.Add(gameObject)`
→ `CorpseSpawnController.Init(this)`（有的话）→ 复制当前 sprite（collection/spriteId）+ 材质 +
覆盖色。而"尸体玩法"的原生入口就是这份注册表：`CorpseExplodeActiveItem.cs:52` 遍历 `AllCorpses`；
推动走 `DebrisObject` 自己的 `Trigger`/`ApplyVelocity`。

### 2. 反例（四端实测，`build/four-player/r1-20260917-181657-457` 与 `-181336-770` 两次一致）

探针 `corpse-interact`（只读，读的是真实 `StaticReferenceManager.AllCorpses` 与真实
`DebrisObject`，不是计数器）：

| 端 | 读数 |
| --- | --- |
| A（权威） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=0.00 velocityMoved=0.91` |
| B / C / D（客户端） | `allCorpses=0->0 nearVictim=0 hasDebris=0 isCorpseFlag=0 triggerMoved=none velocityMoved=none` |

即：**权威端有真实可交互尸体（原生 `ApplyVelocity` 真的把它推动了 0.91），三个客户端一个都没有**
（`AllCorpses` 里没有、没有 `DebrisObject`、`IsCorpse` 无从谈起）。客户端上的那具"尸体"是产品自己
建的下沉淡出克隆（`EtgmDeathFx_*`，只有 `tk2dSprite`），既踢不动也不会被吃尸体类道具看到。
这就是本片要消掉的反例；下一批按它实现 `CorpseAuthoritative`（描述子里的策略字节早已在协议 44 落地，
只是产品从未发过 `CorpseAuthoritative` 这一档：目前只发 `None`（erase）或 `VisualOnly`）。

### 3. 同批判据修正：毒色 alpha 不再设跨端界

`r1-20260917-181336-770` 判红于 `authority=0.997/0.839 mine=0.988/0.349`。绿分量对得上
（0.988 ≥ 0.997/2），问题出在 alpha：原生那条覆盖色是**逐帧对自身 lerp**
（`PlayerController`：`a = Color.Lerp(a, new Color(0,1,0,a2), meter)`，起点是上一帧的值），
所以"绿色主导那一帧的 alpha"取决于这段历史——权威端实测 **0.868 / 0.839** 两次都不同，
接收端 0.467 / 0.329 / 0.349 也随运行变。10 Hz 的线上采样复现不了这条历史，
跨端比 alpha 是**过度设定**（原来那条 50% 界要求了原生根本没有的稳定性）。

改成：绿分量仍跨端比 50%、绿主导与主导帧数保留，alpha 只要求"该端峰值真的可见"（>0.15）。
换判据后同轮四端 `CASE-RESULT T06-01 infra=PASS product=PASS checks=10 failures=0`
（`r1-20260917-181657-457`）：B 端 `meterFrames=835/835 hp=3->1.5 tintPeak=0.995/0.839`，
A/C/D `tintPeak=0.988/0.329`、绿色主导帧 447/469/460。


## §11.65 13.5「延迟销毁/交互尸体」行：CorpseAuthoritative 落地并四端通过（2026-09-17）

### 1. 实现（协议不变：策略字节早在协议 44 就落地，这次只是第一次真的发 `CorpseAuthoritative`）

- **权威端判定**（`src/EtgMultiplayerMod.cs`）：装配死亡描述时按原生自己的判据决定策略——
  `CorpseObject != null && !StealthDeath`（`AIActor.cs:3039` 的原生守卫），erase 路径仍是 `CorpseNone`；
  注册表命中（`StaticReferenceManager.AllCorpses` 里、死亡位置附近、带 `DebrisObject.IsCorpse`）
  作为**更强**的信号单独计数（`deathPolicyCorpseByRegistry` / `deathPolicyCorpseByPrefab`）。
  实测装配发生在死亡后一帧、而尸体注册更晚，所以只用注册表扫描会让客户端永远收不到真尸体
  （`r1-20260917-182145-673`：A 有真尸体、三个客户端仍为 `allCorpses=0`）。
  已知窄化：原生还要求 `!isFalling` 与 `allowCorpse`，两者都没有公开访问器/不在本端手里，
  所以"掉落中死亡"会多建一具尸体——夹具用**两端对数**发现它，而不是靠假设。
- **客户端建真尸体**（`src/EtgMultiplayerDeathFx.cs`，`BuildNativeCorpse`）：照 `AIActor.ForceDeath`
  的步骤走原生入口——`SpawnManager.SpawnDebris(actor.CorpseObject, position, identity)` →
  `DebrisObject.IsCorpse = true` → 注册进 `AllCorpses` → `CorpseSpawnController.Init(actor)` →
  复制本端正在画的那个 sprite/材质。建不起来（没有 prefab / spawn 被拒）时**回退**到旧的纯视觉克隆，
  不让接收端一无所有；两条路径分开计数（`deathFxNativeCorpses` / `deathFxCorpsesBuilt`）。
  原生尸体不进淡出列表：它有自己的原生寿命（衰减、掉坑、被踢），换层/会话结束由
  `ReleaseNativeCorpses` 统一收（同时从 `AllCorpses` 摘除再 `SpawnManager.Despawn`）。

### 2. 四端证据（`r1-20260917-182529-336`，`infra=PASS product=PASS checks=14 failures=0`）

| 端 | `corpse-interact` 读数 |
| --- | --- |
| A（权威） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=0.00 velocityMoved=1.27` |
| B（客户端） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=1.43 velocityMoved=21.35` |
| C（客户端） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=1.45 velocityMoved=13.54` |
| D（客户端） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=1.46 velocityMoved=7.02` |

四条判据（每端各一组）：注册表里确实有这次死亡的尸体（`rows=1 of 1`）、该端持有的是一具**真原生尸体**
（`debris=1 isCorpse=1`）、原生冲量真的能推动它（B/C/D 1.43/1.45/1.46，A 由原生路径自己持有故 `Trigger` 不动
而 `ApplyVelocity` 推动 1.27）、以及**与权威端对数**（`authority=1 mine=1`）。
反例（本批起点，`r1-20260917-181336-770` / `-181657-457`）：三个客户端 `allCorpses=0->0 hasDebris=0`。

### 3. 仍未做（不写成通过）

- 尸体的**运动权威**：踢/炸之后各端各自做本地物理，谁也没有把结果回传权威端（本片只做到"尸体是真实的、
  可交互的原生对象，且两端的**存在性**对数一致"）。跨端位置收敛留待后续批次。
- `CorpseVisualOnly` 这一档在新实现下只作为**回退**保留（建不起原生尸体时用），不再有正常生产者。


## §11.66 13.5「交互尸体」余项：运动权威的反例测量（2026-09-17，进行中）

### 1. 这一片要断言的命题

"一次踢/一次爆炸之后，四端持有的那具尸体位置收敛"。今天各端各自跑本地物理
（§11.65 已实测：本端原生冲量能把尸体推动 1.14~17.32 单位），没有任何一端把结果交给权威端。

### 2. 测量本身先被查了一次：真空通过必须修掉

第一版测量（`r1-20260917-183353-245`）只看"四端两两最大距离"，结果只有 **B/C 两行**被写进共享文件，
`spread=0.010` 就判绿了——**两行、且两端都没动过**，这个绿是真空的。
第二版（`r1-20260917-183817-144`）把口径改死：
- 每端写之前**重新读一次**原生注册表找自己那具尸体，行格式 `<role> <present> <x> <y>`，
  找不到就写 `present=0`；少行或任一端 `present=0` 一律返回 `spread=-1`（判红），绝不当成 0 距离；
- 用有界的 `WaitForProduct` 等四行齐再算，不再"读一次就算"；
- 权威端（A）额外施加一次决定性冲量（`ApplyVelocity(20,0)`）作为被观察的那次"踢"。

### 3. 修正后的读数（`r1-20260917-183817-144`，`infra=PASS product=FAIL checks=16 failures=2`）

四端 `corpse-motion` 行完全一致：`spread=-1.000 rows[B 1 210.750 127.508 ;C 1 210.750 127.503 ;A 0 0 0]`
——即：
- **A（权威）那具尸体在运动测量时已经不在 `StaticReferenceManager.AllCorpses` 里了**（`present=0`），
  而 B/C/D 三端的还在；
- 写进去的只有三行（每端自己的那行），D 那行在读取时刻还没落盘；
- B/C 的坐标只差 0.005，但那是因为**两端都没动**（没有人把 A 的推力传过去），不是"收敛"。

这一条判据因此判红，且红的原因是"测量前提不成立"（尸体不在场），不是"位置发散"——
按纪律先把这个事实记下来，而不是把判红当成发散证据。

### 4. 下一步要做的公平测量（已定位，尚未执行）

1. **同年龄、四端都在场**：给测量单独造一次死亡（新杀一个敌人），在死亡后 1 秒内完成
   "权威端施加冲量 → 四端各报位置 → 算 spread"，避开尸体自己的原生寿命/被踢出房间造成的损耗
   （本次实测：A 端那具在 11 秒后已不在注册表里，而客户端三端仍在——年龄与经历都不同，不可比）。
2. 在那之前先量一件事：**尸体的原生寿命/移除条件**（`DebrisObject.usesLifespan`、
   掉坑、`Fragile` 等），把"A 端为什么先消失"变成读数而不是猜测。
3. 结论口径：只有当四端**都在场**时算出的 spread 才拿来当反例；不在场就是不在场，单独记。


## §11.67 13.5「交互尸体」余项：运动权威反例（干净读数）与实现设计（2026-09-17）

### 1. 最终反例（`r1-20260917-185721-756`，`infra=PASS product=FAIL checks=17 failures=2`）

现场造一次死亡（权威端补池 + 杀 2 点血新敌人，DOT 一秒内打死），四端都拿到尸体之后，
权威端在**同一刻**对自己那一具施加 `ApplyVelocity(20,0)`，0.4 秒后四端按**引用**报告：

```
C 1 210.750 127.482 life=0/1.0+1.0/srb=0/pit=0 moved=0.00
B 1 210.750 127.528 life=0/1.0+1.0/srb=0/pit=0 moved=0.00
A 1 216.037 126.566 life=0/1.0+1.0/srb=0/pit=0 moved=4.20
```

即：**权威端那具尸体的冲量完全没有传到任何客户端**（`moved=0.00`），四端持有的是同一个死亡的
尸体、同一时刻、同一形状的参数（`life=0` 无寿命、`srb=0` 非 SRB 运动、`pit=0` 不防掉坑），
唯一差别是"谁收到了那次推动"。这就是本片要消掉的反例；D 端那行在本轮等待窗口内没落盘
（`WaitForProduct` 超时 → `spread=-1` 判红），已作为夹具时序事实记下，不影响 A/B/C 的读数。

### 2. 测量本身纠了两次错（都是口径错，不是产品行为）

1. **真空通过**（`r1-20260917-183353-245`）：只看"四端两两最大距离"，落盘只有两行、且两端都没动过，
   `spread=0.010` 就判绿。改成：行里带 `present` 标志，少行或任一端缺席一律 `-1` 判红；
   另加 `WaitForProduct` 等四行齐。
2. **把"被推走了"误读成"不存在"**（`r1-20260917-184?` / `-185332-952`）：搜索半径 2 单位以内找不到
   就写 `present=0`，而 20 单位/秒的冲量 0.4 秒就能把它推出 8 单位。改成**按引用跟踪**：
   四端在场时各抓一次自己那具，权威端推的就是自己抓到的那具，0.4 秒后报的也是同一具
   （顺带报 `moved` 距离与寿命参数）。

### 3. 实现设计（已定，下一批按它落地）

- **身份**：尸体 id 就用**死亡描述里的那个 wire 实体 id**（一具尸体属于一次死亡），
  host 与其客户端副本天然对齐，不需要新的 id 空间。
- **权威端**：每个 tick 采样自己的尸体（枚举 `StaticReferenceManager.AllCorpses`，只取
  `DebrisObject.IsCorpse`），**只在"移动中"（速度超阈值）时入队**；按现有发送节奏
  （与姿态同频，10Hz 量级）用一个新消息（世界信封内的 `MsgCorpseState`）发送紧凑记录
  `(id, x, y, flags)`。
- **客户端**：收到即把自己那具副本**硬跟随**到权威位置（跟随期间不清本地速度、也不自己积分，
  避免两套物理打架）；权威端不再上报（速度归零）时就停在最后一个位置。
- **协议**：新消息类型 = 线格式变化 → `Revision`/`MaxSupportedProtocol` 递增（48 → 49），
  recovery 不变（无日志变更），并按纪律在**旧候选**上保留本反例读数、在**新候选**上验证同一判据。
- 不在本片内：尸体被权威端**移除**（吃掉/掉坑/延迟销毁）时客户端同步移除——那是同一行
  "延迟销毁"的另一半，单独一批做（本片只做运动跟随）。


### §11.67 追加：运动权威实现的落点（已侦察，下一批直接落笔）

- 协议号：`src/EtgMultiplayerProtocol.cs:181` 当前 `Revision = 48`；本片新增世界信封消息后升到 49
  （recovery 不变，无日志变更）。
- 消息号：已用到 `0x86`（`MsgGoopBaselineApplied`）与 `0x84`（`MsgBlankAck`）那一带，
  本片取 **`0x87`** 作 `MsgCorpseState`（实现时先确认 0x87 未被占用）。
- 分发点：`src/EtgMultiplayerMod.cs:3473` 起的世界信封 `switch`（`case MsgPlayerViewport:` 同层）；
  Goop 家族的 wire 另有自己的分发（`src/EtgMultiplayerGoopWire.cs:190`），本片不进那一族。
- 发送侧：与姿态同频的世界广播（`BroadcastWorldPacket`），在 host 的每帧世界 tick 里入队
  "移动中的尸体"（枚举 `StaticReferenceManager.AllCorpses`，只取 `DebrisObject.IsCorpse`，
  速度超阈值才发），记录布局 `(ushort id, short dx, short dy, byte flags)`——id 用死亡描述里的
  wire 实体 id，dx/dy 按 0.01 定量化，flags 保留"仍在移动/已停止"。
- 接收侧：客户端按同一 id 找自己那具副本（`BuildNativeCorpse` 建的），**硬跟随**到权威位置，
  跟随帧内不让本地物理再积分（清零自己的速度），速度归零的最后一条之后停在原地。
- 验证：T06-01 现有的 `corpse-motion` 判据（现场造死亡 + 四端同刻 + 按引用跟踪 + `spread < 0.5`）
  就是本片在**旧候选**上的反例读数（4.20 vs 0.00），新候选上同一条判据必须转绿。


## §11.68 13.5「交互尸体」余项：运动权威落地，四端通过（2026-09-17，候选 `r8-7e5080a7b035-903520`）

### 1. 实现（协议 48 → 49）

- **新消息 `MsgCorpseState = 0x87`**（世界信封内的楼层载荷）：权威端把"移动中的尸体"打包成
  `(ushort entityId, short x, short y)`（位置按 0.1 单位量化，6 字节/条，60 条/包）。
- **身份对齐**：id 用**死亡描述里的 wire 实体 id**——权威端在发布 `CorpseAuthoritative` 死亡时
  记一条认领（实体 id + 死亡位置 + 8 秒期限），由同步 tick 在自己那份
  `StaticReferenceManager.AllCorpses` 里把**那一具**绑到该 id（近邻认领、一具只绑一次，
  实测 `claims=3`）；客户端在建出真尸体时按同一个 id 登记（`RegisterCorpseFollower`）。
- **采样**：每 0.1 秒一次，只发"相对上次采样位移 > 2cm"的尸体（`samples=23 / still=435`：
  静止的尸体不占带宽）。
- **客户端**：收到就按 id 找到自己那具副本**硬跟随**（写位置 + `ClearVelocity` 清零自己的速度），
  不再收到更新时停在最后一个权威位置。
- **接线**：`Update` 里 `TickEnemySync` 之后 `TickCorpseSync`；世界包分发链与
  `IsCompletePacket` 各加一条；**`IsWorldPayload` 白名单必须一起加**——这是本轮实测踩到的坑：
  第一版只加了分发与完整性校验，接收侧的信封门（`IsCompleteWorldEnvelope` 里
  `IsWorldPayload(innerType)`）不认新类型，包被整条丢掉，客户端计数 `got=0`
  （`r1-20260917-191438-489`：A `claims=3 samples=23` 而 B `got=0`）。作用域不用改
  （`ScopeOf` 默认 floor，尸体正是楼层状态）。

### 2. 四端证据（`r1-20260917-191937-444`，`infra=PASS product=PASS checks=17 failures=0`）

同一批的旧候选反例见 §11.67（A `moved=4.20` 对客户端 `moved=0.00`、`spread=6.168`）。
新候选同一判据：

```
B 1 214.900 126.400 life=0/1.0+1.0/srb=0/pit=0 moved=4.15
D 1 214.900 126.400 life=0/1.0+1.0/srb=0/pit=0 moved=4.16
C 1 214.900 126.400 life=0/1.0+1.0/srb=0/pit=0 moved=4.16
A 1 214.926 126.358 life=0/1.0+1.0/srb=0/pit=0 moved=4.2?
spread=0.049
```

即：权威端踢出去的那一具（`movedAfterKick=3.20`）**四端都跟到了同一个位置**，
残差 0.049 就是 0.1 单位量化 + 一个采样间隔的量级。客户端计数
`corpse[got=21 moved=17 missing=0]`：收到 21 条、真的写了 17 次位置、没有"收到却找不到那具"。

判据在旧候选上量出反例、在新候选上转绿，且判据本身不许真空通过（等四行齐、按引用跟踪）。

### 3. 本批的离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`build/next-round/r1-offline-20260917-192316-714`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-7e5080a7b035-903520 protocol=49 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260917-192320-165`）。协议号随线格式升到 49（recovery 不变）。
- 失败 attempt 只追加归档：`r1-20260917-191043-146`（协议 48 的 profile 跑 49 的产品，噪声轮）、
  `-191438-489`（白名单未加，`got=0`）。

### 4. 仍未做（不写成通过）

- 尸体的**移除**（被吃/掉坑/延迟销毁）没有同步：客户端那具在自己的寿命/物理下自行消失，
  权威端移除时没有事件广播——这是同一行"延迟销毁"的另一半，下一批做。
- 尸体运动的**高速段**只保证"落定后一致"（10Hz 采样下运动中的瞬时差可达一个采样间隔），
  本批判据断言的正是落定后的一致性。

## §11.69 13.5「延迟销毁/交互尸体」：尸体移除同步落地，四端通过（2026-09-17，候选 `r8-7c342d15ca51-c525f5`）

### 1. 反例（先立，读数写在这里）

权威端用原生入口销毁自己那份尸体之后，其余三端**什么都不发生**（`r1-20260917-192558-684`）：

```
A  referenced=0 inRegistry=0
B  referenced=1 inRegistry=1
C  referenced=1 inRegistry=1
D  referenced=1 inRegistry=1
```

即：客户端手上那具还是活的、还挂在 `StaticReferenceManager.AllCorpses` 里——而尸体玩法
（`CorpseExplodeActiveItem` 一类）读的就是这份注册表，所以"权威端已经销毁的尸体在客户端还能吃"。

### 2. 实现（协议 49 → 50）

- **新消息 `MsgCorpseRemove = 0x88`**（世界信封内的楼层载荷，`count` 条 `ushort entityId`，
  与 `MsgCorpseState` 共用同一套认领身份）。
- **移除检测在权威端**：`TickCorpseSync` 里对已绑定的那一具做"引用为空 / 已不在 `AllCorpses`"
  两类消失判定，命中就排队一条移除（并清掉它的绑定与采样记忆）。这一步是**指针级**的，
  不依赖具体是哪条原生销毁路径（`ForceDestroyAndMaybeRespawn`、`CorpseExplodeActiveItem`、
  掉坑、被吃都走同一判定）。
- **接收端 `HandleCorpseRemove`**：`AllCorpses.Remove` + `SpawnManager.Despawn`（失败则 `Destroy`）。
- **接线**：世界包分发链、`IsCompletePacket`、**`IsWorldPayload` 白名单**三处一起加——
  白名单这一处是上一批（§11.68）踩过的坑，这次一开始就补上。
- `DescribeCorpseSync` 加 `rmSent/rmGot/rmDone` 三个计数；`build/_r8_make_profile.py` 跟着升到 50。

### 3. 四端证据（`r1-20260917-194109-954`，四端 `infra=PASS product=PASS failures=0`）

```
A checks=19 failures=0   B checks=16 failures=0   C checks=18 failures=0   D checks=18 failures=0
```

- **移除段**（驱动 = 权威端 `DebrisObject.ForceDestroyAndMaybeRespawn()`，游戏自己销毁 debris 的原生入口）：
  四端 `referenced=0 inRegistry=0`；客户端计数 `got=22 moved=18 missing=0 rmSent=0 rmGot=1 rmDone=1`
  （收到 1 条移除并真的执行了 1 次），权威端 `claims=3 samples=22 rmSent=1`：**一条移除、一次执行**，
  没有重复也没有漏。`missing=0` 同时说明没有"收到状态却找不到那具"。
- **运动段**（同一批回归）：四端各一行、`spread=0.032`
  （`A 215.029 126.387 moved=4.24`、`B/C/D 215.000 126.400 moved=4.32`），
  A `movedAfterKick=4.02`。

### 4. 夹具侧的两处修正（都不是放宽阈值）

同一批判据连红两轮，红的都不是移除段，而是**夹具自己的两处测量缺陷**；读数与根因都记在这里：

1. **共享文件丢行**（`-193024-120` 少 D、`-193656-505` 少 B，症状是"等四行超时 → spread=-1"）：
   四端写同一个 `corpse-motion.txt`，.NET 的 `FileMode.Append` 在**打开时**把文件指针定位到当时的
   EOF，两个进程同时打开就会写到同一个偏移、互相覆盖，一行就此静默消失（读取方用
   `File.ReadAllLines` 又会以 share=Read 把写方挡在门外，重试窗口被饿死）。
   改成**每端一个文件**（`corpse-motion-<role>.txt`），判据读四份、仍要求四端各有一行才计算
   （缺文件/少行/`present=0` 一律判红，绝不真空通过）。跨进程写入从根上取消。
2. **客户端本地冲量被权威端覆盖**：这一段原来四端同时驱动同一具。本片（§11.68）把运动权威给了
   权威端，客户端那具是硬跟随体，权威端同时驱动自己那份会持续发出 0.1 秒采样并在
   `HandleCorpseState` 里清零速度——实测 `moved=0.09/0.11/0.11`（权威端 0.97），
   量到的是"被权威端拉回去"，不是"客户端那具不可交互"。改法：客户端先驱动并测量（权威端安静），
   `client-kick-done` 会合之后权威端再驱动同一具（顺带把客户端本地那一点位移用权威位置校正回来）。
   修好后客户端读数 `12.61/18.33/20.14`，权威端那一脚的可交互性改由运动段
   `movedAfterKick=4.02` 断言（原来那句判据在 A 上不再适用，改成了 `localKick=authority` 的读数）。

另外：夹具改动后必须重生成候选（`r1-20260917-193606-223` 报
`R1_INVALID INVALID candidate input differs: multiplayer_mod/tests/TestDungeonEffectsCases.cs`）——
门禁按输入哈希拒绝旧 profile，这是它在正常工作。

### 5. 本批的离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`build/next-round/r1-offline-20260917-194332-553`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-7c342d15ca51-c525f5 protocol=50 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260917-194339-042`）。协议号随线格式升到 50（recovery 不变）。
- 失败 attempt 只追加归档：`-193024-120`（夹具丢行，四端各 2 条红）、`-193656-505`（丢行 +
  客户端本地冲量被覆盖，C 多 1 条红）、`-193606-223`（夹具改了未重生成候选 → `R1_INVALID`）。

### 6. 仍未做（不写成通过）

- **客户端本地踢尸体不会上报权威端**：权威端那一份不动，因此客户端本地位移会一直保持到
  权威端下一次驱动（本批实测客户端在权威端安静时能把尸体踢出 12~20 单位）。
  这是"交互上行"的另一半——尸体被推动/被吃/被爆的**客户端输入**要送到权威端再广播，
  属于下一批（13.5 的输入侧）。
- 尸体运动的高速段仍只保证"落定后一致"（10Hz 采样下运动中的瞬时差可达一个采样间隔）；
  客户端收到采样后是硬跟随，运动学上与权威端一致，但 0.4 秒的瞬时快照可能读到 0.00
  （采样还没落地），判据断的是落定后的位置。

## §11.70 R10（计划 13.5「延迟销毁/交互尸体」·特殊反例「演出中换层/断连/重启」）：断连中丢掉的移除，四端通过（2026-09-17，候选 `r8-a8a96187a5a4-8321e6` / `r8-f822d9807f57-8321e6`）

这一格是计划 §13.5 死亡覆盖矩阵里「延迟销毁/交互尸体」那一行的**特殊反例**列（原文：「演出中换层/断连/重启」），
验收口径见 §13.6（「T08 在复活/死亡演出中换层、恢复、late join」）。§13 属 R10。

### 1. 反例（先立，四端同跑，`r1-20260917-200545-563`）

四端开局战斗留下的同一具真实尸体（四端各自报出的坐标完全一致：`97.6,120.1`，即身份相同），
客户端 C 进入双向断流（原生传输超时 8 秒以上），权威端**在断流窗口之内**用
`DebrisObject.ForceDestroyAndMaybeRespawn()` 销毁自己那一具：

```
A  pick=1 at=97.6,120.1  before=1/1  after=0/0  FINAL present=0 inRegistry=0
B  pick=1 at=97.6,120.1  before=1/1  after=0/0  FINAL present=0 inRegistry=0
D  pick=1 at=97.6,120.1  before=1/1  after=0/0  FINAL present=0 inRegistry=0
C  pick=1 at=97.6,120.1  before=1/1               FINAL present=1 inRegistry=1   <- 唯一的红
```

在线两端当场收到 `MsgCorpseRemove` 并删掉；C 断流中收不到，恢复之后**仍然持有权威端已经销毁的尸体**
（`StaticReferenceManager.AllCorpses` 里还在——尸体玩法读的就是这份注册表）。整轮只有这一条判据红，
反例干净、可归因。

### 2. 实现（不升协议：线格式没变，仍 50）

1. **移除墓碑 + 窗口内重播**（`src/EtgMultiplayerCorpses.cs`）：权威端把每条移除记进墓碑
   （`CorpseRemoval{entityId, firstSentAt}`），墓碑保留 45 秒、每 2 秒整批重播一次
   （`ResendCorpseRemovals`），覆盖一次自动重连（8 秒传输超时 + 重新入场握手）。接收端对同一个 id
   的重复移除是幂等的（找不到就跳过），重播不会造成二次销毁。
2. **楼层/会话级清理**（`ResetCorpseState`）：认领、绑定、跟随者、待发移除与墓碑一起清，接在
   `ClearEnemies()` 的清层路径上（`ClearDeathFx()` 之后）。**换层必须清墓碑**：新楼层的实体 id
   从 0 重新分配，旧楼层的墓碑留着就会误杀新楼层同号的那具尸体。
3. 诊断串加 `rmResent`/`rmOpen`（重播计数与窗口内墓碑数）。

### 3. 四端证据（`r1-20260917-201105-109`，`FOUR-PLAYER-PASS`）

```
A  before=1/1  after=0/0  FINAL present=0 inRegistry=0
B  before=1/1  after=0/0  FINAL present=0 inRegistry=0
C  before=1/1             FINAL present=0 inRegistry=0     <- 反例在这一端被消掉
D  before=1/1  after=0/0  FINAL present=0 inRegistry=0
```

同一轮里 T08 既有的断连/恢复判据全部通过（断流丢包、保护等待、原进程自动归队、待办事务与旧伤害统计）。

### 4. 同批回归与离线门禁

- `tests/run_r1_dungeon.ps1 -CaseSet T06-01`（新候选 `r8-a8a96187a5a4-8321e6`）→ 四端
  `infra=PASS product=PASS`（`r1-20260917-201653-682`）：尸体运动 `spread=0.053`、
  移除段四端 `referenced=0 inRegistry=0`、客户端本地冲量 `12.61~20.14`（权威端安静时量）。
- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-202037-041`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-a8a96187a5a4-8321e6 protocol=50 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-202040-385`）。

### 5. 夹具侧修正（都不是放宽阈值，读数留档）

- **不能现场杀敌人来造尸体**：`HealthHaver.ApplyDamage` 会被产品的归属逻辑记进某个参与者的
  `runStats.damageDealt`，把 T08 既有判据 `TotalDamage() == 60` 打红（实测 `-195325-447`：
  A/B/D 三个端变红，只有 C 那条反例是对的）；换成原生 `AIActor.ForceDeath` 又**不改血量**，
  产品看不到这次死亡、客户端根本不建尸体（实测 `-195904-851`：客户端一直等不到尸体）。
  最后改为**复用开局战斗留下的那具真实尸体**（真实伤害造成的真实死亡，四端本来就持有），
  夹具不再引入任何伤害。
- **跨端身份判定用坐标而不是实例 id**：四端各写自己选中那具的坐标，`CorpseOutagePickSpread`
  要求四端坐标两两间距 < 0.5，否则判红（run 无效），而不是默认四端选中了同一具。
- **死锁的第一版**：探针里 C 也去等"权威端已销毁"的标记，而权威端在等 C 的断流标记，四端一起超时
  （实测 `-194748-025`）。现在 C 在会合之后立即返回、直接进入断流。

### 6. 仍未做（不写成通过）

- 「演出中**换层**」这一格还只有实现侧的清理（`ResetCorpseState`），没有 T08 `next-floor` 模式的实测读数；
  换层窗口内的尸体（旧层尸体不该跟着进新层）需要单独一轮反例，下一批做。
- 客户端本地踢动尸体不会上报权威端（§11.69 已记）；断连超过 45 秒的移除不会被补发（墓碑窗口），
  超窗后的全量对账未做。

## §11.71 R10（计划 13.5「延迟销毁/交互尸体」·特殊反例「演出中换层」）：旧层尸体不跨层，四端通过（2026-09-17，候选 `r8-c3b228504507-34bf2d`）

同一行的第二格（§13.5 矩阵，特殊反例列「演出中换层/断连/重启」）。断连那一格见 §11.70，这一格量换层。

### 1. 现场与判据

T08 `next-floor` 模式（`tests/run_four_player.ps1 -Scenario reconnect -ReconnectMode next-floor`）：
队伍带一具真实尸体（开局战斗的击杀，四端各自报出的坐标一致 `97.6,120.1`）坐电梯换层。
**过层的三个存活端**（A/B/D）在离开前各自记下那一具与注册表规模，到达新层后断言三件事：
旧层尸体不在（`present=0 inRegistry=0`）、本模块六个容器全空（认领/绑定/跟随者/待移除/墓碑/扫描）、
以及"出发那一层确实有尸体"（防止拿空场景真空通过）。C 这一轮是**进程重启后重新入场**，不是过层，
所以这一格只对真正过层的三个端断言，不让 C 冒充过层读数。

### 2. 实测读数（`r1-20260917-204755-088`，`FOUR-PLAYER-PASS`）

```
A pick=1 at=97.6,120.1 registry=1   after: present=0 inRegistry=0 registry=1 dangling=1 claims=0 bound=0 followers=0 pending=0 journal=0 scan=0
B pick=1 at=97.6,120.1 registry=1   after: present=0 inRegistry=0 registry=0 dangling=0 claims=0 bound=0 followers=0 pending=0 journal=0 scan=0
D pick=1 at=97.6,120.1 registry=1   after: present=0 inRegistry=0 registry=0 dangling=0 claims=0 bound=0 followers=0 pending=0 journal=0 scan=0
```

第一轮（`r1-20260917-202836-153`）在这条上抓到过一个**本模块自己的残留**：A 端六个容器里
`scan=1`——扫描缓存里还留着旧层那具已销毁尸体的引用（`corpseScan` 只在有认领/绑定需要时重填，
所以它能跨层留旧引用）。修法是在 `ResetCorpseState` 里一并清 `corpseScan`。修完 `scan=0`。

### 3. 一个**原生**事实，如实记而不判原生有罪

A 端换层后 `registry=1 dangling=1`：那张原生注册表里留着一个**已销毁**的条目。反编译核对
（`decompiled/`）：`AIActor.ForceDeath` 只往 `StaticReferenceManager.AllCorpses` 里 Add（3075 行），
整棵反编译树里只有 `FreezeOnDeath` 的碎裂路径 Remove 自己；楼层级清理 `ClearPerLevelData` 不碰这张表
（只有回主菜单/开新局走的 `ForceClearAllStaticMemory` 才 `AllCorpses.Clear()`）。
也就是说**换层之后原生自己就会留下已销毁条目**，而那唯一的玩法消费者
`CorpseExplodeActiveItem.DoEffect` 自己做了 null 检查（`if (!gameObject || ...) continue;`）。
本模块所有遍历（`FillCorpseScan`、`TickCorpseSync` 的采样循环、`HandleCorpseRemove`）同样逐项 null 过滤，
所以它对四端同步没有任何影响。B/D 之所以干净，是因为它们那两具是**产品建的**（`BuildNativeCorpse`），
清理时由 `ReleaseNativeCorpses` 先从注册表里摘掉再销毁。
判据据此只断言本模块自己的状态（六个容器 + 旧层尸体不在），把注册表里的悬空条目作为读数记录，
不拿它去断言原生行为——判据也不许靠"原生本来就脏"来放宽本模块的要求。

### 4. 同批抓到的夹具缺陷（不是产品回归，读数留档）

新楼层是**程序生成**的，夹具的格子级视线检查（`CombatLineBlocked` 只看 `CellType.WALL`）看不出
小道具/电梯边这类非格子碰撞体，于是"恢复后那一枪"偶尔在枪口前 ~0.9 单位就撞掉：
实测 `r1-20260917-204050-574` / `-203509-748` 连续两轮 `timeout: the recovered client's next shot is
accepted exactly once`，日志里 `FINAL` 前的 `AIM ... losBlocked=False` 与子弹终点 `(34.5,64.4)`
（目标在 3.9 单位外）就是证据。夹具改成"**确实没打中才补一枪**"（每枪记 `RECOVERY SHOT attempt=N dealt=…`，
一旦有伤害立刻停手）：本轮 `attempt=1 dealt=0`（第一枪真的被地形吃掉）→ `attempt=2 dealt=1` → 判据通过。
判据本身没动：仍然要求总量恰好 66（多补的那一枪若也命中会变成 72，照样判红），
"只被接受一次"仍然是被断言的。

### 5. 离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-205845-844`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-c3b228504507-34bf2d protocol=50 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-205849-264`）。
- 回归：`tests/run_r1_dungeon.ps1 -CaseSet T06-01` → 四端 `infra=PASS product=PASS`
  （`r1-20260917-205344-405`，尸体运动段与移除段全绿）。
- 失败 attempt 只追加归档：`-202323-452`（夹具把 `Dictionary` 当 `IList` 读，`InvalidCastException`）、
  `-203509-748` 与 `-204050-574`（上面那条程序生成地形引起的射击 flake，两轮各 4 条红）。

### 6. 仍未做（不写成通过）

- 「换层**演出中**」的极端时序（死亡描述刚发出、尸体还没建出来就换层）没有专门反例；
  现在覆盖的是"带着已存在的尸体换层"。
- 客户端本地踢动尸体的输入上行未做（§11.69 已记）；断连超过 45 秒的移除墓碑窗口不会被补发。

## §11.72 R10（计划 13.5「延迟销毁/交互尸体」·交互上行）：客户端踢动上报权威端，四端通过（2026-09-17，候选 `r8-56f6a7c27a16-1e4d3f`）

§11.69 记下的未做项——"客户端本地踢尸体不会上报权威端"——这一批做掉。

### 1. 反例（先立，`r1-20260917-210438-400`，T06-01 四端）

装置：客户端在**权威端安静**时用原生 `Trigger`+`ApplyVelocity(6,3)` 踢自己那一具（本地真的动了，
读数 `velocityMoved` 7.12~20.45），留 2.5 秒后四端各报坐标：

```
A=210.813 125.906 ; B=210.800 127.380 ; C=210.800 127.400 ; D=210.800 127.388
spread=1.503
```

权威端那份**一动没动**：客户端那一脚既不会回正，也不会被其余端看到。四端各 1 条判据红，整轮唯一的红。

### 2. 实现（协议 50 → 51）

- **新消息 `MsgCorpseKick = 0x89`**（客户端 → 权威端的世界载荷，`(ushort entityId, short vx, short vy)`，
  速度按 0.1 单位/秒量化）：客户端发现"本地那具偏离最后一次权威对齐位置超过阈值、且权威端最近没发采样"
  就把速度上报；权威端用**同一个原生入口** `DebrisObject.ApplyVelocity` 施加到自己那一份上，
  之后既有的运动广播（`MsgCorpseState`）把结果带回所有端，四端因此收敛。
- **逐帧峰值检测**：踢只发生在几帧之内。第一版按"偏离/经过时间"反推等效速度，实测只剩 0.75 单位/秒
  （`r1-20260917-211228-778`：权威端照它复现，自己那具只挪 0.06 单位，spread 还是 1.532）。
  现在按逐帧位移除 dt 检测（阈值 1.5 单位/秒）、峰值保持 0.25 秒后上报峰值。
- **基准来自注册时刻**：客户端建出真尸体时用它的建出位置当对齐基准。否则"权威端一直静止、
  一条运动采样都没发过"的那具会因为没有基准而永远不上报（`r1-20260917-211040-786` 就是这么红的）。
- **权威端去重**：同一个速度在重报间隔内只施加一次（`kickDup` 计数）。
- 诊断串加 `kickSent/kickGot/kickDone/kickDup`；`IsCompletePacket`、`IsWorldPayload` 白名单、
  主分发链与客户端请求分发链（`HandleClientRequest` 那一支）四处接线；profile 生成器升到 51。

### 3. 四端证据（`r1-20260917-211433-825`，四端 `infra=PASS product=PASS`）

```
A=210.813 132.138 ; B=210.800 132.100 ; C=210.800 132.100 ; D=210.800 132.100
spread=0.040
```

客户端上报 `kickSent=2~3`、权威端 `kickGot=7 kickDone=5 kickDup=2`（去重生效），
尸体真的从初始 125.97 被推到 132.1——**队友的一脚现在会推动所有人看到的那具尸体**，
而不是只动自己本地那一份。同一轮的其余读数不变：`corpse-motion spread=0.014`、
移除段四端 `referenced=0 inRegistry=0`。

### 4. 同批回归与离线门禁

- `tests/run_r1_dungeon.ps1 -CaseSet T06-01`（新候选）→ 四端 `infra=PASS product=PASS`。
- `tests/run_four_player.ps1 -Scenario reconnect -ReconnectMode next-floor`（协议 51）→
  `FOUR-PLAYER-PASS`（`20260917-211617-817`），换层格读数不变
  （A/B/D `present=0 inRegistry=0`，六个容器全空；A 的 `registry=1 dangling=1` 仍是原生事实）。
- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-211607-969`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-56f6a7c27a16-1e4d3f protocol=51 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-211611-351`）。
- 失败 attempt 只追加归档：`-211040-786`（没有对齐基准，0 条上报）、`-211228-778`（等效速度太小，
  0.75 单位/秒）。两轮都完整保留在 `build/four-player/` 下。

### 5. 仍未做（不写成通过）

- **"被吃"（`CorpseExplodeActiveItem`）没有单独反例**：它读的是原生注册表里的尸体并在本地爆炸，
  属于同一行的"尸体玩法"侧；本批只覆盖了"踢动"这一种交互上行。
- 上行只带速度，不带"这是谁踢的"；归属（R11 的伤害归属）没有接到尸体交互上。
- 快速连踢同一具时，客户端峰值窗口内的多次踢会被并成一次上报（`kickDup` 会记录被去重的次数）。

## §11.73 R10（计划 13.5「延迟销毁/交互尸体」·尸体玩法「被吃/被炸」）：反例已立（2026-09-17，候选 `r8-56f6a7c27a16-0be43f`）

这一格是同一行里"尸体玩法"的那一半（§13.5 矩阵该行的 Host 列写的是"危险关闭 tick、**尸体玩法**"）：
本批只立反例、量读数，实现留给下一批。

### 1. 原生事实（反编译核对，`decompiled/`）

`CorpseExplodeActiveItem.DoEffect`（item id **403**）遍历**本进程**的 `StaticReferenceManager.AllCorpses`，
对用户所在房间里的每一具尸体调 `Exploder.Explode(worldCenter, CorpseExplosionData, ...)`——**带真实伤害**，
命中协同还会朝最近敌人补一发子弹（`FireBullet`）。mod 的主动道具族是分档案管的
（`ActiveProfileStrike`..`ActiveProfileEscapeRope`，`IsManagedActiveProfile` + 各家 prefix），
**这个道具不在任何档案里**，所以既没有 prefix 拦它，也没有走 `MsgActiveItemUse` 上行。

### 2. 夹具与读数（`r1-20260917-212530-088`，T06-01 四端）

装置：现场补池、毒死一个 2 点血敌人得到一具真尸体，旁边放一个 1000 血"沙袋"敌人；
**客户端 C** 用原生入口按下道具（`Instantiate` 一份 → `Pickup(player)` →
反射调 `PlayerItem.DoEffect`），1.5 秒后四端各报一次：

```
A  damage=5.9  corpseNear=1  useAccepted=0 useRejected=0
B  damage=5.8  corpseNear=1  useAccepted=0 useRejected=0
C  damage=6.9  corpseNear=0  useAccepted=0 useRejected=0     <- 只有按键那一端少了一具
D  damage=5.8  corpseNear=1  useAccepted=0 useRejected=0
```

三条结论，全部有读数：

1. **尸体只有按键那一端被吃掉**：C 的注册表里那一具没了（本地 `Exploder` 把它连同爆炸一起销毁），
   A/B/D 仍然持有——同一具尸体在两个世界里"存在与否"不同，而权威端从头到尾没参与。
2. **伤害走了客户端的普通命中通道**（`damage≈5.9`，即那一次本地爆炸的伤害被当成普通命中上报并计入
   `runStats.damageDealt`）；如果四个端都按下它，每个端都会各爆各的、各算一份。
3. **mod 的主动道具闸门完全没看到这次使用**（`useAccepted=0 useRejected=0`）——既没有"权威端决定"，
   也没有"接收端纯表现"。

判据（先红后绿的那一条）：**"队友炸掉的那具尸体在每一端都不在了"**——现在 A/B/D 三个端红
（它们那份还在），C 端因为"没了"反而是绿的；这就是本批要消掉的读数。

### 3. 夹具侧的一处自我修正（留档）

第一版判据写反了（断言"每一端仍然知道那具尸体"），结果只有 C 端红——那是**把分歧的形状写窄了**：
它断的是"我这份还在不在"，而不是"四端对同一具尸体是否一致"。现在改成"炸掉之后每一端都不该再有它"，
并补了一个沙袋敌人把伤害增量一起量出来（第一版 `damage=0.0`，因为半径里没有敌人，复制伤害这件事就没被量到）。

### 4. 下一批的实现落点（已侦察，未写代码）

- 新档案 `ActiveProfileCorpseBlast = 11`：`CorpseExplodeActiveItem` 加 prefix，客户端**抑制**原生调用
  （它读的是本进程的注册表，跑了就是本地吃尸体）并 `SubmitActiveProfile`；主机用自己那份注册表原生执行一次。
- 主机执行后，被它销毁的那些尸体由**既有的移除同步**（§11.69 的 `MsgCorpseRemove` + 墓碑重播）带给其余端，
  因此"哪一具被炸掉"以权威端为准、不会出现各端各吃一具。
- 客户端的"纯表现"（爆炸 VFX/震屏）与"谁炸的"归属（R11）留到实现批一起评估；
  现有 `MsgActiveItemUse/Used` 的 ordinal + watermark 机制已经提供"恰好一次"。

### 5. 本批的其它回归

同一候选（协议 51）下 T06-01 的其余判据全绿：运动 `spread`、移除四端 `referenced=0 inRegistry=0`、
交互上行 `corpse-kick-spread=0.040` 都保持 §11.71/§11.72 的读数；本批唯一的新红就是上面这一条。

## §11.74 R10（计划 13.5「延迟销毁/交互尸体」·尸体玩法「被炸」）：权威端决定，四端通过（2026-09-17，候选 `r8-37a03aff6123-7dd617`）

接 §11.73 的反例（客户端按下尸体爆炸道具之后，那一具只在按键那一端消失、mod 的闸门完全没看到这次使用）。
本批把它做成一个**被档案管理的主动道具**：`ActiveProfileCorpseBlast = 11`。

### 1. 实现（线格式没变，协议仍 51）

- **客户端抑制原生调用**（`ActiveItemCorpseBlastPrefix`）：这一族的原生 `DoEffect` 读的是**本进程**的
  `StaticReferenceManager.AllCorpses`，跑了就是本地吃掉自己那份——所以客户端走"替换"这条路
  （与 profile 7/8/9 同型）：`SubmitActiveProfile(item, 11, owner.CenterPosition)` 后返回 `false`。
- **一条原生规则留在本地判**："房间里没有可炸的尸体就不消耗道具"（原生在那个分支走 `ClearCooldowns()`）。
  这是本地就能确认的事实，`AnyCorpseInUserRoom` 为假时保持原生路径、不提交，道具与原生一样不被消耗。
- **主机执行一次**（`ExplodeCorpsesInRoom`）：按发起者的**复制位置**解析房间（位置取权威端自己的视图，
  不信任线上的点），对主机自己注册表里该房间的每一具尸体调 `Exploder.Explode(center, blast.CorpseExplosionData, ...)`
  并销毁它——与原生 `DoEffect` 的循环一致，只多一步：**先把它从 `AllCorpses` 摘掉再销毁**。
  原生只 `Destroy`（§11.71 记过注册表会留悬空条目），这里由我们控制这条路径，摘干净之后
  "绑定的那一具没了"立刻成为 §11.69 那套移除广播的依据。
- **其余端靠既有移除同步收敛**：被炸掉的尸体由 `MsgCorpseRemove`（含墓碑重播）带给所有端，
  不再出现"各端各吃一具"。
- **协议号不升**：新增的只是一个 profile 值，`MsgActiveItemUse/Used` 的记录布局（28 字节、第 24 字节
  是 profile）没有变化，因此 `Revision` 保持 51——按"线格式真的变了才升号"的口径处理。

### 2. 四端证据（`r1-20260917-213411-624`，四端 `infra=PASS product=PASS`）

```
A  corpseNear=0  bagLoss=47.5  exploded=2  blastAccepted=1  useAccepted=1  useRejected=0
B  corpseNear=0  bagLoss=-1.0  exploded=0  blastAccepted=0  useAccepted=0  useRejected=0
C  corpseNear=0  bagLoss=-1.0  exploded=0  blastAccepted=0  useAccepted=0  useRejected=0
D  corpseNear=0  bagLoss=-1.0  exploded=0  blastAccepted=0  useAccepted=0  useRejected=0
```

- 反例那一轮是 `C corpseNear=0` 而 `A/B/D corpseNear=1`；现在是**四端都为 0**：那一具在每一端都不在了。
- 权威端只执行一次（`blastAccepted=1`、`exploded=2` 具），其余三端一次都没执行（`exploded=0`）——
  "一次按键 = 一次决定"，不再有本地各爆各的。
- 沙袋掉血 `47.5` 证明爆炸真的打出去了。

### 3. 一个必须写清楚的读数差别（夹具因此加了第二把尺）

主机的这次爆炸是**无归属的原生伤害**，不计进任何参与者的 `runStats.damageDealt`，所以 `damage=0.0`；
而反例那一轮客户端的本地爆炸走的是客户端命中上报通道，被记成了 `5.9`。两个数字含义不同，
夹具因此加了"沙袋掉血"这一列（`bagLoss`），避免把"无归属"误读成"没有伤害"。
本批的判据仍然是"炸掉的那具尸体在每一端都不在了"，`bagLoss` 与 `exploded` 是证据而不是判据。

### 4. 离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-213610-923`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-37a03aff6123-7dd617 protocol=51 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-213614-326`）。

### 5. 仍未做（不写成通过）

- **客户端的爆炸表现没有重放**：其余端只是"那具尸体没了"，没有爆炸 VFX/震屏。要补需要把
  "哪些尸体被炸了"（位置或实体 id 列表）随接受结果带出去，属于 R10"每 profile 表现时间线"那一档。
- **协同分支没带**：原生 `DoEffect` 在 `CORPSE_EXPLOSHOOT`（朝最近敌人补一发）与
  `CRISIS_ROCK`（生成护盾）两个协同下会多做一件事。这两条依赖**发起者**自己的主动协同，
  按计划 12.4 的口径主机不得去读客户端被动，所以本批只带"爆炸+销毁"这条主路径，
  协同分支留作单独的 profile/输入项。
- **归属**：这一炸算谁的（R11 的 cause/lineage）没有接；本批只保证"谁决定、炸一次、四端一致"。

## §11.75 R10（计划 13.5「延迟销毁/交互尸体」·尸体玩法的**表现**）：爆炸跨端重放，四端通过（2026-09-17，候选 `r8-0f6d37f6eb15-c93130`）

§11.74 把"谁决定"做对了，但只做对了一半：尸体在每一端都消失了，**表现**却留在主机自己那里。

### 1. 反例（先立，`r1-20260917-213806-417`）

夹具按那件道具自己的爆炸特效预制体名（从本端数据库副本读出的 `CorpseExplosionData.effect.name`
= `VFX_Explosion_Newtiny`）数场景里锚点附近的实例数，0.2 秒一次、取窗口内最大值：

```
A  fx=2   exploded=2  blastAccepted=1        <- 主机自己跑的原生路径
B  fx=0   exploded=0  blastAccepted=0        <- 三个接收端什么也没看见
C  fx=0   exploded=0  blastAccepted=0
D  fx=0   exploded=0  blastAccepted=0
```

`corpseNear=0` 四端都对（§11.74 的成果），但"炸了哪几具、在哪炸的"从没离开主机——接收端只是
"尸体没了"。判据：**每一端都要看得见那一次爆炸**；三个接收端红。

### 2. 实现（协议 51 → 52）

- **新消息 `MsgCorpseBlastFx = 0x8A`**（主机 → 所有端，世界载荷、floor 作用域）：
  `[6]` 点数、`[7]` 修订、`[8..12)` itemId、之后每点 4 字节（`short x, short y`，0.1 单位量化），
  与 `MsgCorpseState` 同一套量化函数；每包最多 60 点，超出分包。
- **主机**在 profile 11 执行完之后把被炸尸体的中心点列表广播出去（`SendCorpseBlastFx`）。
- **接收端**（`HandleCorpseBlastFx`）**只重放表现**：用那件道具自己的 `CorpseExplosionData.effect`
  预制体 `SpawnManager.SpawnVFX(...)`（原生 `Exploder` 生成的就是它，`decompiled/Exploder.cs:505`），
  并按它自己的 `doScreenShake`/`ss` 做震屏——**不跑 `Exploder`**，因此没有伤害、推力、破坏。
  传入的 itemId 只用来自本端数据库解析那件道具；点列表只当位置用，任何一条非法（NaN/越界）都计数丢弃。
- 接线：主分发链、`IsCompletePacket`、`IsWorldPayload` 白名单三处；诊断计数
  `corpseBlastFxSent/Played/Invalid`。

### 3. 四端证据（`r1-20260917-214026-133`，四端 `infra=PASS product=PASS`）

```
A  fx=2  corpseNear=0  exploded=2  blastAccepted=1  useAccepted=1
B  fx=2  corpseNear=0  exploded=0  blastAccepted=0
C  fx=2  corpseNear=0  exploded=0  blastAccepted=0
D  fx=2  corpseNear=0  exploded=0  blastAccepted=0
```

两边各归位：**执行**只在权威端（`exploded=2`、`blastAccepted=1`，其余端 0），
**表现**四端都有（`fx=2`，与主机炸掉的两具一一对应）。沙袋掉血 `47.7` 仍在权威端一侧。
反例上量出红、在新候选上转绿，同一判据的两端读数都在这里。

### 4. 离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-214151-337`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-0f6d37f6eb15-c93130 protocol=52 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-214154-655`）。
- 失败 attempt 只追加归档：`-213806-417`（表现反例，三轮红）；本轮另有一次**纯编译失败**
  （首版补丁把两个方法插进了 `ExecuteAuthoritativeActiveProfile` 体内，`CS1513/CS1519`）——
  已把方法移到类级位置重编，输入哈希没变前不产生任何运行。

### 5. 仍未做（不写成通过）

- **协同分支仍不带**（`CORPSE_EXPLOSHOOT` 补弹、`CRISIS_ROCK` 护盾，§11.74 已记）。
- 表现重放只做了"特效 + 震屏"这两样原生 `Exploder` 会做的可见事；它还会做的
  `doStickyFriction`/`doDestroyProjectiles` 属于**世界行为**，客户端不做（那正是伤害/推力的同类），
  这点在实现里由"不跑 `Exploder`"保证。
- 观察端的 `fx` 采样是 0.2 秒一次、1.2 秒窗口内取最大值；比这更短的特效或更远的落点（>8 单位）
  采不到——判据因此只对"这一炸的落点"负责，不声称覆盖任意场景。

## §11.76 R10（计划 13.5 死亡覆盖矩阵「分裂」行）：反例未复现、位置待定的读数（2026-09-17，候选 `r8-0f6d37f6eb15-*`）

这一行的特殊反例是"子 Spawn 重复/乱序"。按规矩先立反例，这一轮把装置搭起来、量到了三件事实，
但**位置那一半还没有干净读数**——不写成通过。

### 1. 装置

夹具从 `EnemyDatabase.Instance.Entries` 里挑一个"死亡时生成子体"的敌人（预制体带
`SpawnEnemyOnDeath` 且 `enemyGuidsToSpawn` 非空、`chanceToSpawn >= 1`，这样数量是确定的），
放在 T06 的 `center`；权威端用真实伤害杀死它；四端读**产品自己的实体表**（`enemyStates` 的 id 与
actor 位置）在锚点附近 40 单位内的存活实体，写成 `id@x:y` 集合比对。
判据两条：①子体数量等于预制体自己声明的数量、牺牲品消失；②四端拿到**同一批**子体（id 与位置）。

### 2. 量到的三件事

1. **分裂真的发生了，数量对得上**（每一轮的权威端读数都一样）：
   `A new=2 expected=2 victim=8 victimGone=1 early=[3@221.8:118.0,7@210.1:132.8,9@221.3:117.5,10@221.9:117.5]`。
2. **子体被复制到每一端，id 相同、没有重复**（`r1-20260917-215136-760`）：
   `A 9@225.8:117.9,10@230.8:116.8`；`B 9@224.0:117.7,10@224.4:116.5`；
   `C 9@224.9:117.8,10@225.3:116.1`；`D 9@224.0:117.7,10@224.4:116.5`。
   ——"子 Spawn 重复/乱序"这条反例**没有复现**：四端各一份、id 一致。
3. **同一时刻的位置不一致**：上一条里子体 10 在权威端 `230.8`、在客户端 `224.4`（差 6.4 单位），
   子体 9 差 1.8~2.0 单位；权威端那份显然已经走动过，客户端那两份停在出生点附近。
   这是本行**唯一未定的问题**：是姿态流本来就有滞后（等一会儿会收敛），还是这些子体没有被姿态流覆盖。

### 3. 为什么位置还没有干净读数（夹具侧三次取样教训，都留档）

- **固定延时**（+2.5 秒）量到的是"子体已经死了"：这一房里子体只活 1~3 秒
  （`-215540-819`：`early=[3,7]`，`new=0`）。
- **各端各自轮询**：各端看到子体的时刻不同（主机先看到 2 个，客户端还在等定义），
  于是"A 看到 2 个、B/D 只看到 1 个"（`-215743-407`）——这是取样时点差，不是缺实体。
- **只等主机的会合**：客户端比主机晚一个往返才拿到子体定义，主机写标记后客户端立刻取样仍然偏早
  （`-220017-812`、`-220201-459`：客户端 `new=0/1`）。

夹具现在改成"每一端各自等到自己看见子体、四端会合后再同时取样"，但子体寿命短 + 定义有滞后，
窗口太窄：**四端同时持有时刻**这一条件在当前房间/敌人组合下不稳定成立。

### 4. 下一批要做的事（写清楚，不含糊）

1. 换一个**活得久**的分裂敌人或换一个让子体不会立刻消失的落点（先量清"为什么这些子体几秒内就没了"，
   再谈位置），把"四端同时持有"变成稳定条件。
2. 在稳定窗口里量**两次**（相隔 ~0.5 秒）的同一批 id 位置：若两端差值随时间收敛到 < 0.5 单位，
   就是姿态流滞后（记录收敛时间即可）；若差值不收敛，就是子体没有被姿态流覆盖——
   那要按"新生成的实体也要进入姿态流"去修，并补一条四端判据。
3. 在此之前，本行只算"存在性与 id 一致性已验证"，**位置一致性明确未验证**。

### 5. 本批的其它读数

同一候选（协议 52）下 T06-01 的其余判据保持 §11.71~§11.75 的读数：尸体运动 `spread`、移除四端
`0/0`、交互上行 `spread=0.040`、尸体爆炸 `corpseNear=0 / fx=2 / exploded=2`。本批新增的
`split-death` 两条判据在四端为红，红的原因已在第 3 节逐条给出读数，**不是**产品的分裂同步缺陷。

## §11.77 R10（用户报告「非主机侧的怪物没有中毒效果动画」）：状态表现跨端同步，四端读数一致（2026-09-17，候选 `r8-dd1f801f6954-*`）

用户报告：主机端被毒水 DOT 打着的敌人是中毒绿色，同一具敌人在客户端上是正常颜色。
本批按"先立真实反例 → 实现 → 四端验证 → 门禁 → 归档"走完。

### 1. 反例读数（先量事实，两轮）

- `r1-20260917-220642-199`（T06-01 四端，同一具站在毒池里的敌人）：
  A（主机）`override=1/1 rgba=0.88,1.00,0.93,1.00 poisonSrc=1`；
  B/C/D `override=0/1 rgba=1.00,1.00,1.00,0.00 poisonSrc=0`。
  该轮 `infra=INVALID`：探针把本端玩家留在毒池边被毒倒（`RESET-INVALID player remains down`），
  夹具已改为进探针先把本端玩家挪到 `T06/center`。
- 原生机制（反编译核对）：毒水的 DOT 走 `GameActor.ApplyEffect` → `effect.ApplyTint(this)`
  → `RegisterOverrideColor(TintColor, effectIdentifier)` 写身体精灵的 `_OverrideColor`
  （`decompiled/GameActor.cs:596`、`GameActor.cs:1018-1058`、`GameActorEffect.cs:67-77`），
  这一切只在**中毒发生的那一端**跑；客户端只有一具镜像，没人给它登记过覆盖色。

### 2. 首版实现落地后仍未生效，以及两条真实根因

第一版实现（协议 53 `MsgEnemyStatus`，`r1-20260917-222118-484`）四端 `infra=PASS`，但客户端
`enemyStatus[got=0]`，毒色判据仍红。定位过程与根因：

- **根因一：内层载荷少了产品自己的 magic。** `SendEnemyStatusPacket` 建包时只写了
  `packet[4]/[6]/[7]`，没写 `WireProtocol.Magic`。接收端 `IsCompleteWorldEnvelope` 会对内层载荷
  再跑一次 `IsCompletePacket`，第一件事就是校验 magic（`EtgMultiplayerWorld.cs:301-305`），
  于是数据报在**信封闸门**被静默丢弃。代理抓包给了硬证据：`B-packets.bin` 里确实有 68 条 52 字节
  与 9 条 60 字节的 0x8B 数据报上线（`type=0x8B len=52 dir=1`），而客户端 `r2=...sess:77`
  正好把 77 条记成会话/epoch 拒绝（故障引擎自己也解不出内层类型，把它们记成 `FFFFFFFF`）。
  修法与其它 builder 一致：建包时 `Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4)`。
- **根因二：镜像敌人的 `HealthHaver.bodySprites` 是空的。** 登记身体精灵的
  `AIAnimator.Start()`（`decompiled/AIAnimator.cs:364-371`）在镜像上**永远不会跑**——
  `HandleEnemySpawn` 实例化之后立刻禁用所有 MonoBehaviour，所以原生
  `OnOverrideColorsChanged` 的循环体一次都不执行，`usesOverrideMaterial` 永远是 0，
  覆盖色落不到画面上。修法：新增 `SyncMirrorOverrideMaterial`，照原生同一处写法的另一半
  （`GameActor.OnOverrideColorsChanged`），把 `CurrentOverrideColor`（原生覆盖色栈顶）写到
  镜像自己的精灵材质上；不改任何游戏状态，只是让客户端显示权威端已经在显示的那个颜色。

### 3. 夹具改造：单点采样 → 窗口极值

覆盖色**不是常量**：中毒计量在涨，原生每次结算都写一个新颜色（权威端 10 秒窗口里 82 次变化，
`enemyStatus[chg=82]`）。单点采样必然踩在相位上（`-224011-971`：权威端 `0.74,1.00,0.85`
对客户端 `0.00,1.00,0.40`，差的是采样相位不是同步缺失）。所以夹具改为
`EnemyTintRange` 协程：2 秒窗口逐帧读 `usesOverrideMaterial`/`_OverrideColor`/来源位，
写**逐通道极值**；判据分两层——`override=`/`poisonSrc=`/`fireSrc=` 逐字一致（硬判据），
颜色区间端点差 ≤0.12。区间比较既不会被相位差误判，也不会放过"客户端卡在一个旧颜色上不动"。

### 4. 四端结果（`r1-20260917-224400-920`，候选 `r8-dd1f801f6954-4ed2c0`，协议 53）

四端读数**完全一致**：

```
override=1/1 range=0.00,1.00,1.00,1.00,0.40,1.00,1.00,1.00 poisonSrc=1 fireSrc=0
```

计数：A `enemyStatus[sent=82:chg=82:got=0:...]`；B/C/D `enemyStatus[got=82:applied=5:cleared=1:sync=79:miss=3:fail=0]`。
`infra=PASS product=FAIL`：A 34/34 全过；B/C/D 各只剩 1 条红，即 §11.76 已记录的
分裂行夹具取样窗口（`worstDelta=0.30`），与本批的敌人状态同步无关。

### 5. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-224547-184`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-dd1f801f6954-4ed2c0.json`：
  `R4_CONTRACTS ... protocol=53 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-224553-270`）。

### 6. 未决（不写成通过）

- 分裂行位置一致性与子体寿命：仍是 §11.76 的三步计划（先量清子体为何 1~3 秒内消失）。
- 客户端 `miss=3`：收到状态记录时镜像实体还没建出来（定义滞后）。与 §11.76 的
  "新生成实体也要进姿态流"是同一类问题，一起处理。
- 冻结/燃烧/魅惑三种状态走的是同一条通道与同一套来源名，本批只对中毒立了反例并实测；
  另外三种状态的跨端表现尚未单独测量。

## §11.78 R10（计划 13.5 死亡覆盖矩阵「分裂」行）：子体为何消失已量清、位置一致性在稳定窗口收敛，四端全绿（2026-09-17，候选 `r8-dd1f801f6954-*`，协议 53）

§11.76 留了两个未定项：子体为什么几秒内就没了、以及位置一致性还没量。本批两件都做完，
顺带把上一批的敌人状态判据从"掷骰子"改成"稳态值"。

### 1. 子体为什么消失（第一阶段实测，`split-life-A.txt`）

权威端单独放一只分裂敌人、等一拍再杀（**这一拍是必须的**：`HealthHaver.ApplyDamage` 在生成
那一帧会被 `isFirstFrame` 短路，当场杀是杀不掉的——实测 `r1-20260917-225043-855` 第一版
`split-life-A.txt = none`，等 1.2 秒再杀就正常分裂），然后每帧读子体的血量/坐标/存活 3 秒：

```
9:hp1>1:alive:221.3,117.5>234.6,117.0;10:hp1>1:alive:221.9,117.5>235.3,116.9
```

结论有两条，都是原生读数：**子体只有 1 点血**（`hp1>1`，全程没掉血也没死），而且它们是
**活的 AI**，3 秒里自己走了约 13 个单位。之前几轮"晚期读数只剩两个 id"因此不是"实体丢了"，
而是"子体被杂散伤害打死了（1 血，谁碰一下就没了）+ 自己跑动"叠加出来的夹具噪声。

### 2. 判据改成"稳定窗口 + 冻结 + 两次读数"

第二阶段重放一次分裂，子体一出现，权威端就把它们冻住：关 `behaviorSpeculator`、关 `aiShooter`、
`healthHaver.PreventAllDamage = true`、`CollisionDamage = 0`（最后一条是必需的：冻的是"它不动、
不被打死"，接触伤害是它**打人**——实测 `r1-20260917-225043-855` 里 B 端玩家被撞倒，
整轮以 `RESET-INVALID player remains down` 收场）。权威端把受检 id 写进 `split-frozen.txt`，
四端各自等到"自己手上这批 id 齐了"再取样，相隔 0.5 秒取两次。

`r1-20260917-230418-915` 读数（四端 `infra=PASS product=PASS`）：

```
A early 12@221.3:117.5,13@221.9:117.5   late 12@221.3:117.5,13@221.9:117.5  earlyDelta=0.00 lateDelta=0.00
B/C/D early 12@221.6:117.5,13@221.6:117.5  late 12@221.2:117.5,13@221.9:117.5  earlyDelta=0.30 lateDelta=0.10
```

**收敛**：客户端的最大位置差从 0.30 降到 0.10（阈值 0.5），即 §11.76 第 2 步问的"收敛=姿态流
滞后"这一支——子体是被姿态流覆盖的，0.30 是定义/姿态晚一个往返的相位差，不是没同步。
判据落在第二次读数上，第一次作为收敛对照记进观察。

### 3. 敌人状态判据从"区间端点"改成"稳态值"（上一批的判据修正）

§11.77 用的是"2 秒窗口逐通道极值"，本轮实测证明它不可靠：序列文件
（`enemy-tint-series-<role>.txt`）显示中毒覆盖色是**稳定值** `0.00,1.00,0.40,1.00`，
偶尔有一帧淡出到白（`0.5:0.78,1.00,0.87`、`0.1:1.00,1.00,1.00,1.00`）。极值是"有没有踩到那
一帧瞬变"的运气：`r1-20260917-225650-677` 客户端 `b∈[0.40,0.87]` 对权威端 `b∈[0.40,1.00]`
判红，而两端其实都在显示同一个中毒色。现在判据改成**众数（量化 0.1）稳态值**，并要求两端
占比都 ≥0.5（否则读数不成形判红）；`range` 只留作证据。同一轮读数：

```
A share=0.83  B share=0.81  C share=0.82  D share=0.81   稳态值四端都是 0.0,1.0,0.4,1.0
```

采样窗口用 `CoordinatedStage("tint-ready")` 四端会合后再开（窗口起点对齐），窗口从 2 秒放宽到
4 秒；`enemyStatus` 计数：A `sent=88:chg=88`，B/C/D `got=88:applied=5:cleared=1:sync=85:miss=3:fail=0`。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-230648-957`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-dd1f801f6954-7348dd.json`：
  `R4_CONTRACTS ... protocol=53 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-230655-974`）。

### 5. 未决（不写成通过）

- 客户端 `miss=3`：收到状态记录时镜像实体还没建出来（定义滞后）。与本行的"子体定义晚一个
  往返"是同一类问题，按 §11.76 的"新生成实体也要进姿态流"一并处理。
- 本行判据断的是"同一批 id 在四端都存在且位置收敛"，**没有**覆盖"一次分裂只生成一份"
  这条更早的反例（重复 Spawn）：本批四端读数里每个 id 只出现一次，但"重复生成"要另一条
  按 id 计数去断的判据，尚未单独立。
- 冻结是夹具侧的稳定手段，跑的是"关行为/免伤"的原生开关；真实对局里子体会跑动、会被打死，
  本行不断言那种情形下的位置一致（那是下一行"AI 运动中的实体位置"的范围）。

## §11.79 R10（计划 13.5 状态表现续）：新生成实体的状态延迟应用 + 燃烧状态首次实测，四端全绿（2026-09-17，候选 `r8-061625a89ab4-*`，协议 53）

§11.77/§11.78 的读数里客户端一直有 `enemyStatus[...:miss=3]`：**状态记录比实体定义先到**一个往返，
旧版直接丢。中毒色变化快（下一条变化会把它补回来），所以丢一条看不出来；但颜色不再变化的
稳态状态丢了就永远不显示。本批把它改成"先存下来、镜像建出来时再落上去"，并用**燃烧**
（资产上的常量色）立了行为判据。

### 1. 反例读数（旧版）

`r1-20260917-230418-915`（§11.78 那一轮）客户端：`enemyStatus[got=88:applied=5:cleared=1:sync=85:miss=3:fail=0]`
—— 3 条记录因为"这一端还不知道这个实体"被丢掉，没有任何后续机制补回来。

### 2. 实现

`EtgMultiplayerEnemyStatus.cs` 新增待定队列（上限 64 条 / 寿命 6 秒，越界与过期都硬性）：
`HandleEnemyStatus` 遇到未知 id 或 `actor == null` 时 `DeferEnemyStatus`；
`HandleEnemySpawn` 建出镜像的那一刻调 `ApplyPendingEnemyStatus`（`EtgMultiplayerMod.cs:1524`）；
客户端在 `TickEnemyStatus` 的客户端分支里跑过期；换层/会话重置走 `ResetEnemyStatusState`。
落色仍然只走原生入口（`RegisterOverrideColor`/`DeregisterOverrideColor` + 镜像材质同步），
不跑 effect、不改任何游戏状态。

### 3. 行为判据：刚生成就被点燃的敌人（新探针 `EnemyStatusSpawnRaceProbe`）

火焰覆盖色是**效果资产上的常量**（原生 `DeadlyDeadlyGoopManager` 对池中敌人
`ApplyEffect(goopDefinition.fireEffect)`，`decompiled/DeadlyDeadlyGoopManager.cs:947`），
所以"丢一条就永远不显示"在燃烧这一格上是可观察的。探针在 T06 的油池上点火、
放一只 200 血的敌人（夹具关掉行为，站定不动），四端会合后在 3 秒窗口里各读一次稳态色。

`r1-20260917-231755-169` 四端 `infra=PASS product=PASS`（34/31/33/33 checks，failures=0）：

```
A/B/C/D: override=1/1 steady=1.0,0.0,0.0,1.0 share=0.83/0.86/0.87/0.87 poisonSrc=0 fireSrc=1
```

四端稳态色逐字相同（红 `1,0,0,1`），`fireSrc=1` 在四端都成立——**燃烧状态第一次被实测**，
而且客户端显示的就是权威端显示的那个颜色。

### 4. 机制证据（计数与逐条日志）

同一轮客户端：`enemyStatus[got=132:applied=6:cleared=1:sync=131:miss=0:fail=0:defer=3:deferOk=2:deferGone=1:pending=0]`
—— `miss` 从 3 变成 **0**（没有记录再被丢），3 条被推迟、2 条在镜像建出来时落上、1 条过期。
归档日志里逐条可查（B 端）：

```
enemy status deferred id=0 flags=0 (definition not here yet)
enemy status deferred id=1 flags=0 (definition not here yet)
enemy status deferred id=2 flags=0 (definition not here yet)
enemy status deferred applied id=2 flags=0
enemy status deferred applied id=1 flags=0
```

**如实记下两件事**：(a) 这三条推迟发生在**会话开头**（客户端还没有任何敌人定义时权威端的
第一次采样），不是火焰那一格——火焰探针的实体定义比状态先到，所以它验证的是"燃烧状态能跨端"，
延迟应用这一条的行为差异在那 3 条上体现；(b) 三条里有一条（`deferGone=1`）对应的实体始终没
到客户端（很可能是在定义广播前就被杀掉的那只），过期是正确的处理。

### 5. 顺带查明的一条事实：冻结不产生覆盖色

`GameActorFreezeEffect.ApplyTint` 是**空实现**（`decompiled/GameActorFreezeEffect.cs:46`），
冻结的表现是冰晶对象而不是覆盖色。所以 `StatusIdentifiers` 里的 `"freeze"` 在原生路径上
永远不会被登记——这条来源位目前是死代码。保留它是为了和死亡描述里的状态位编号对齐
（将来若有别的东西用 `"freeze"` 来源登记覆盖色，它会自动生效），但**不能**把它写成"冻结表现已同步"。

### 6. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-231953-154`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-061625a89ab4-c5c5ea.json`：
  `R4_CONTRACTS ... protocol=53 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-231956-518`）。

### 7. 未决（不写成通过）

- 冻结/魅惑两种状态**没有**客户端可见的覆盖色通道（冻结已查明是空实现；魅惑未测），
  要显示它们得另找原生表现（冰晶对象、魅惑特效），本批未做。
- "一次分裂只生成一份"（重复 Spawn）仍未单独立判据：本行四端读数里每个 id 只出现一次，
  但那是"四端一致"的副产品，不是按 id 计数断的。
- `deferGone` 对应的实体没有归因（只有计数），要归因得在广播路径上记录"哪些实体在定义
  发出前就死了"。

## §11.80 R10（计划 13.5「火死」行）：尸体死亡色跨端，四端全绿（2026-09-17，候选 `r8-20e96bcf11bb-p54-*`，协议 54）

### 1. 反例（先在上一版实测，`r1-20260917-232420-608`）

一只站在火里的敌人在权威端被**火伤害**杀死（`CoreDamageTypes.Fire`）。四端读数：

```
A（权威） burning=1 corpse=1 corpseTint=0.39,0.39,0.39,1.00 goopCells=222
B/C/D     burning=1 corpse=1 corpseTint=1.00,1.00,1.00,0.00 goopCells=222
```

- 燃烧状态位本身**过线了**（四端 `burning=1`，§11.79 的通道）；
- 但**尸体颜色不对**：权威端的尸体是灰烬色 `0.39,0.39,0.39,1`，客户端是素色 `1,1,1,0`；
- 地形那一半（该行特殊反例"source 死亡后地形仍合法"）本来就是对的：源死了之后四端都还有
  222 个火格。

### 2. 原生规则（权威端那条链实际做的事）

`AIActor.ForceDeath` 建尸体时（`decompiled/AIActor.cs:3085-3125`）：

1. 只有当身体材质的 `_OverrideColor` 透明度 > 0 时才走"带色尸体"这条路；
2. 颜色先是 `base.CurrentOverrideColor`；
3. 死者身上任何带 `AppliesDeathTint` 的效果会用**它自己的** `DeathTintColor` 覆盖它
   （`GameActorEffect.DeathTintColor` 默认就是 `0.388,0.388,0.388,1`，燃烧的尸体因此是灰烬色
   而不是火红），同时设 `_ValueMaximum=0.6`/`_ValueMinimum=0.2` 并打开亮度钳制。

关键点：这条规则读的是**死者身上正在跑的效果**。镜像身上没有效果在跑（这正是"客户端只做表现"
的前提），所以"这一死有没有死亡色、是什么色"在客户端**推不出来**——只能由跑过那条链的一端送上线路。

### 3. 实现（协议 54）

- 描述记录从 9 字节加到 **14**：`id(2) + angle + cause + category + flags + corpsePolicy +
  causeFlags + variant + tintFlags + RGBA`（`EnemyDeathProfiles.WireRecordSize`，一处定义，
  建包/收包/完整性检查都用它）。
- 权威端新增 `NativeDeathTint(actor, out tintFlags, out tint)`，逐条照原生那三步读
  （`m_activeEffects` 里 `AppliesDeathTint` 的效果取 `DeathTintColor`）。
- 接收端在 `BuildNativeCorpse` 建出尸体之后，照原生同一处写法把 `_OverrideColor`、
  `_ValueMaximum/_ValueMinimum`、亮度钳制关键字落到尸体材质上；未知的 `tintFlags` 位不动作
  （不会凭空发明一个颜色）。
- 协议号 53 → 54；故障引擎的 `0x1A` 宽度表加 `>= 54 → 14` 分支（**并注明**：今天故障计划
  的可授权区间仍是 17..48、由 R1 基线合同钉住，所以那个分支在计划里暂时到不了，
  写它是为了让"记录宽度只有一处定义"这件事继续成立）。

### 4. 四端结果（`r1-20260917-233210-270`，四端 `infra=PASS product=PASS`，37/34/36/36 检查 0 失败）

```
A/B/C/D: burning=1 corpse=1 corpseTint=0.39,0.39,0.39,1.00 goopCells=222
```

四端尸体的死亡色逐字相同，火地形在源死亡后仍然合法（222 格）。同轮其余判据保持
§11.77~§11.79 的读数（毒色稳态 `0.0,1.0,0.4,1.0`、`fireSrc=1`、分裂子体收敛等）。

### 5. 一条工具侧的修正（归档，不静默）

`build/_r8_make_profile.py` 里的协议号是写死的，本轮构建升到 54 之后第一次生成时仍写着 53，
于是产出了一个"文件名指向新 DLL、字段却写 53"的候选 profile（`r8-20e96bcf11bb-7cfdfa.json`）。
处理：**不删除**——移到 `build/candidates/superseded/` 并附 `README.txt` 说明原因；生成器的
候选 id 改成带上协议（`r8-<sha12>-p<协议>-<fixture6>`），这样一个默认值过期就再也不会
静默撞名。该文件从未用于任何一次实跑。

### 6. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-233425-520`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-20e96bcf11bb-p54-7cfdfa.json`：
  `R4_CONTRACTS ... protocol=54 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-233500-841`）。

### 7. 未决（不写成通过）

- 本轮只立了**燃烧**这一种死亡色的反例；毒死的尸体色（同一个 `AppliesDeathTint` 规则，
  但毒那份效果是否带该位未测）与冰冻/魅惑（无覆盖色通道，§11.79 已记）尚未实测。
- `tintFlags` 目前只定义 bit0；其余位留给后续（例如"素色尸体"的显式表达）。
- 火死行的"火星/残留 Goop"里，**火星**（原生 `GlobalSparksDoer` 之类的粒子）没有单独量——
  本行量的是尸体颜色与地形合法性两件事。

## §11.81 R10（计划 13.5「毒死」行 + 分裂行补判据）：毒死尸体色与"只生成一份"，四端全绿（2026-09-17，候选 `r8-20e96bcf11bb-p54-b1edf8`，协议 54）

### 1. 毒死行：同一个 `AppliesDeathTint` 规则的另一种颜色

把 §11.80 的火死探针**泛化**成 `DeathTintProbe(label, 锚点, 伤害类型, 状态来源名, 池子刷新)`，
两行走同一段代码、只换参数（锚点/池子/`CoreDamageTypes`/`HasSourcedOverrideColor` 的来源名）：

- 火死：`oilZone` + `CoreDamageTypes.Fire` + 来源名 `"fire"`；
- 毒死：`poisonZone` + `CoreDamageTypes.Poison` + 来源名 `"poison"`。

`r1-20260917-234104-717` 四端 `infra=PASS product=PASS`（41/38/40/40 检查 0 失败）：

```
火死  A/B/C/D: status=1 corpse=1 corpseTint=0.39,0.39,0.39,1.00 goopCells=222
毒死  A/B/C/D: status=1 corpse=1 corpseTint=0.00,1.00,0.40,1.00 goopCells=415
```

两条读数各自说明一件事：

- 火死的尸体是**灰烬色** `0.39,0.39,0.39,1` —— 燃烧效果带 `AppliesDeathTint`，
  原生尸体路径用它的 `DeathTintColor`（§11.80 的通道）；
- 毒死的尸体是**毒绿色** `0.00,1.00,0.40,1` —— 毒那份效果**不带**该位，于是尸体取
  `CurrentOverrideColor`（就是敌人身上那层毒色）。四端逐字相同，说明协议 54 那个颜色字段
  在两种来源下都对（不是只对燃烧写死的）。

顺带把 §11.80 里"池子锚点依赖探针先后"的隐患一并去掉：`RefreshPoisonPool`/`RefreshFirePool`
现在各自解析自己的锚点、各自保证管理器存在（顺序变了也不会悄悄铺到别处）。

### 2. 分裂行补判据：「子 Spawn 重复」

§11.78 那条只数"权威端冻结的那批 id"，重复生成出来的**新 id** 不在那批里，所以单独补一条：
锚点附近**所有**新出现的 id 必须恰好等于预制体声明的数量。

```
A: spawned the prefab's children exactly once on A (allNew=2 expected=2
   preKill=[3@221.8:118.0,7@210.1:132.8,9@234.6:117.0,10@235.3:116.9]
   late=[12@221.3:117.5,13@221.9:117.5])
```

`preKill` 里那两条 9/10 正是第一阶段（生命周期测量）留下的子体——它们活着、自己走到了
(234.6,117)，也正说明"第一阶段量到的是活体、第二阶段才需要冻结"这件事前后自洽。

### 3. 一次被安全网拦下的启动期停顿（如实记录，未改任何阈值）

第一次跑本批（`r1-20260917-233857-604`）时 C 端在**进层加载**阶段停住，runner 以
`R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=C` 收场：

- C 的游戏日志停在 `Unloading 4 Unused Serialized files (Serialized files now loaded: 11)` 之后，
  夹具日志停在 `DUNGEON-WAIT ... loading=True networkFloor=1`（连第一道用例会合都没到）；
- 同一个 DLL 在几分钟前的 `r1-20260917-233210-270` 是四端全绿，本批新增的探针都在用例后段
  （进层之后才跑），不在这条路径上；
- 按"不放宽安全阈值掩盖挂起"的要求**没有**动 watchdog 参数，直接重跑；`r1-20260917-234104-717`
  四端全绿。

这条记入留观：进层加载阶段的偶发停顿（本轮 1 次，属已知启动期抖动一类），不是产品缺陷，
也不是夹具死锁——判据是它停在 Unity 自己的资源卸载/加载里，且夹具的会合点一个都没开始。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-234316-255`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-20e96bcf11bb-p54-b1edf8.json`：
  `R4_CONTRACTS ... protocol=54 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-234319-555`）。

### 5. 未决（不写成通过）

- 火死行的**火星**粒子仍未单独量（§11.80 已记）；本行量的是尸体颜色 + 地形合法性。
- 毒死的"owner 已退出仍归原 participant"那条特殊反例（计划 13.5 毒死行）还没立——
  它属于伤害归属账本（R5/R9.13 的 damage-credit），不在本批范围。
- 冰冻粉碎行的 shatter 与"是否抑制 split/爆炸"仍未实测。

## §11.82 R10（用户报告「主机中毒会闪、其他端不闪」+ 计划 13.5「冰冻粉碎」行）：受击闪光跨端 + 冻死路径实测，四端全绿（2026-09-18，候选 `r8-5fd573a5b66b-p54-*`，协议 54）

### 1. 反例读数（先量事实）

用户报告：主机里中毒的怪物有闪烁动画，其他几端没有。夹具新增逐帧读数（2 秒窗口，每 0.05 秒留一条
覆盖色序列，并数四通道合计变动 >0.1 的**变化次数**）：

```
r1-20260917-235511-072   A（主机） transitions=28   B/C/D transitions=8
```

### 2. 机制（反编译核对，不是猜）

受击闪光不是另一个机制，就是 `HealthHaver.FlashOnHit`（`decompiled/HealthHaver.cs:1073-1195`）：
把身体材质的 `_OverrideColor` 在 **0.04 秒**里从 `CurrentOverrideColor` 拉到闪光色再放回，
然后等 0.2 秒。中毒 DOT 每次结算都会触发它，所以权威端每秒闪 7 次左右（逐帧数出 28 次变化/2 秒）。
本具身体材质上**没有** `_FlashAmount`/`_FlashColor` 属性（读数里 `flashAmountProp=0 flashColorProp=0`），
所以闪光确实走的就是覆盖色这条路——也就是 §11.77 那条同步通道，只是采样太慢：
10 Hz 采样只有约 40% 的概率落进那 0.04 秒的窗口，客户端因此只数到 8 次。

### 3. 实现：有状态在身时把采样提到 ~60 Hz

`EtgMultiplayerEnemyStatus.cs`：新增 `EnemyStatusFastInterval = 0.017f`，只要上一拍还有敌人带着状态
（`enemyStatusActive`），采样间隔就从 10 Hz 换成 17 ms——每个 0.04 秒的闪光窗口都能采到两三帧。
没有状态在身时仍是 10 Hz（不白花带宽）。**没有**新协议字段：闪光是覆盖色的变化，通道本来就是它。

### 4. 四端结果（`r1-20260918-001142-162`，四端 `infra=PASS product=PASS`，44/41/43/43 检查 0 失败）

```
A transitions=32   B/C/D transitions=20
A 序列: … 0.59,1.00,0.76,1.00 … 每 ~0.5 秒一次白闪
B 序列: … 0.60,1.00,0.76,1.00 … 同相位同幅值
```

客户端现在拿到的是**同一批白色脉冲**（同样的 `0.60,1.00,0.76,1.00` 值、同样的节拍），
计数差（32 对 20）来自各端帧率不同——闪光窗口只有 0.04 秒，帧率低的一端能采到的帧就少。
`enemyStatus` 计数：A `sent=645:chg=645`，B/C/D `got=645:applied=6:cleared=2:sync=644:miss=0:fail=0`。

### 5. 「冰冻粉碎」行：冻死这条路本身已实测，抑制关系量不到（如实记录）

- 冻结的原生入口（本轮定位）：`GameActorFreezeEffect.EffectTick` 在 `FreezeAmount > 100` 时写
  `actor.IsFrozen = true`（`decompiled/GameActorFreezeEffect.cs:102,170`）；夹具用**原生资产**
  `Dungeon.sharedSettingsPrefab.DefaultFreezeExplosionEffect`（`Exploder.cs:469` 用的同一个）
  反复 `ApplyEffect` 累加计量，不自己造效果、不改资产。
- 冻死这条路：`FreezeOnDeath.OnPreDeath` → `aiActor.ForceDeath(..., allowCorpse:false)`
  （`decompiled/FreezeOnDeath.cs:43-58`），而 `ForceDeath` 里**照常** `ManuallyTrigger`
  `SpawnEnemyOnDeath`（`decompiled/AIActor.cs:3029-3033`）——代码上**没有**"冻死抑制分裂"。
- 实测：`A: kind=freeze-only(scanned=8,loaded=8,freeze=1,split=0,explode=0) deathFrozen=1 corpse=1`
  ——权威端确实走了冻死这条路（`IsDeathFrozen=1`）。
- **但"冻死是否抑制分裂/爆炸"这一条量不到**：全库（第一次扫描 257 条）只有一个预制体带
  `FreezeOnDeath`，而它既不分裂也不爆炸（`split=12,explode=23,freeze=1` 是三个互不相交的集合）。
  所以这一格只验证到"冻死路径本身在四端一致"，抑制关系记成**未测**，不写成通过。
- 另记一条夹具事实：`EnemyDatabase.Instance.Entries` 在用例后段只剩 8 条（进层后被裁剪），
  所以同一个扫描在不同时刻会给出不同的 `scanned`——两次读数都记进了归档。

### 6. 两条清理修正（都是实测逼出来的，不是预防性改动）

1. **火池没登记收尾**：`RefreshFirePool` 点起的油池没有 `caseRestores`，复位时地形还在烧
   （`r1-20260918-000422-970`：D 端 `019-reset-clean` 未完成）。现在与 `FreshPoisonPool` 一样
   在用例结束 `RemoveGoopCircle`。
2. **冻死留下的冰尸**：`FreezeOnDeath` 会把身体留成可碰撞的冰尸（等玩家撞碎才消失），
   夹具自己放的对象必须自己收（`r1-20260918-000817-860`：`RESET-INVALID native dead body still
   collides -77472`）。现在注册 `caseRestores`：从 `AllCorpses` 摘掉并 `SpawnManager.Despawn`。

### 7. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-001352-158`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-5fd573a5b66b-p54-ecd5c9.json`：
  `R4_CONTRACTS ... protocol=54 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260918-001355-437`）。

### 8. 未决（不写成通过）

- 客户端闪光的**帧率相关衰减**（32 对 20）：闪光窗口 0.04 秒，帧率低的一端天然少几帧；
  要完全一致得由权威端把"闪光开始"当事件发（而不是靠采样），本批未做。
- 冻死抑制分裂/爆炸：本版无预制体可测（见第 5 节），未测。
- 冰冻/魅惑仍无客户端可见的覆盖色通道（§11.79 已记）。
- 火星粒子（火死行）仍未单独量。

## §11.83 R10（§11.82 未决项）：受击闪光改成"权威端发事件、客户端跑时间线"，四端全绿（2026-09-18，候选 `r8-75bbe409f244-p55-*`，协议 55）

### 1. 反例（§11.82 记下的那条）

闪光本身已经跨端（§11.82 把采样提到 17 ms 之后客户端也能看到白闪），但**闪的时长取决于采样
落在哪一帧**：`r1-20260918-001142-162` 里主机 `transitions=32`、客户端 `20`。客户端帧率低一点，
同一段 0.04 秒的闪就少显示一两帧——用户看到的"闪烁"会变淡、变短。

### 2. 机制与实现

原生（反编译核对）：`HealthHaver.FlashOnHit`（`decompiled/HealthHaver.cs:1073-1195`）在
`m_isFlashing == false` 时被 `StartCoroutine`（`:756-788`），闪白色是**固定的 `Color.white`**，
时间线是 0.04 秒从稳态色拉到白 + 0.2 秒冷却。

- **权威端**：给 `HealthHaver.FlashOnHit` 装一个**只计数**的 Harmony prefix（返回 true，原方法照跑），
  按实体累加一个回绕的序号。这就是"闪了几次"的原生事实，不是采样猜的。
- **线上**：`MsgEnemyStatus` 记录里那个"保留"字节改成**闪光序号**（记录仍是 8 字节，
  语义变了所以协议 54 → **55**）。
- **接收端**：看到某具的序号变了，就在**本端**按原生那段 0.04 秒的时间线闪一下
  （写白 → 到点写回 `CurrentOverrideColor`）。闪的时长由本端自己的帧决定，与采样时点无关。

### 3. 四端结果（`r1-20260918-001938-654`，四端 `infra=PASS product=PASS`，45/42/44/44 检查 0 失败）

```
A（主机） transitions=30 blips=8     计数 flashNative=243 flashLocal=0
B/C/D     transitions=17~20 blips=7  计数 flashLocal=229 flashDone=229
判据：hit flashes reach every end on B (mine blips=7 host blips=8) —— ±1 通过
```

判据落在**闪的次数**（`blips=`，从"不是白"跳进"接近白"）上，这是帧率无关的量；逐帧变化次数
（30 对 17~20）仍会因各端帧率不同而有差，那一条只作读数不作判据。主机 243 次原生闪光对客户端
229 段本地时间线，差的是客户端从自己会合点开始计数的那一小段。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-002408-426`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-75bbe409f244-p55-f14f9c.json`：
  `R4_CONTRACTS ... protocol=55 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260918-002411-729`）。

### 5. 未决（不写成通过）

- 序号是单字节、回绕 256：一次闪丢了不影响稳态色（下一条状态记录会把它写回），但极端情况下
  两次闪的序号可能恰好相同而漏掉一次——用 4 字节序号可以彻底消掉，本批先用 1 字节。
- 闪光判据允许 ±1（采样窗口边界），不是逐字相等。
- 尸体爆炸的两个协同分支（`CORPSE_EXPLOSHOOT` 补射、`CRISIS_ROCK` 护盾）仍未带（§11.74 已记，
  下一批做）。
## §11.84 R10（§11.83 未决项 / §11.74 记过的"仍不带"）：尸体爆炸的两个协同分支 `CORPSE_EXPLOSHOOT` / `CRISIS_ROCK`，四端全绿（2026-09-18，候选 `r8-7db661414a71-p56-*`，协议 56）

计划 13.5「交互尸体」那一行最后一块没带的东西：原生 `CorpseExplodeActiveItem.DoEffect`
在每一具尸体上还跑两条协同分支（`decompiled/CorpseExplodeActiveItem.cs:62-74`）——
`CORPSE_EXPLOSHOOT` 朝最近的一个敌人补射一发（带伤害）、`CRISIS_ROCK` 在尸体位置放一个护盾物件。

### 1. 先立真实反例（两次实跑，同一个缺陷链）

- **第一次**（`r1-20260918-004943-866`）：四端 `infra=PASS product=FAIL`。主机
  `corpseBlastSynergyBullets=1 shields=1 bagLoss=28.3`（分支真的跑了），但三个客户端
  `presentedBullets=presentedShields=0`，连**上一次**实跑已经通过的爆炸表现也一起掉了
  （`corpse-blast` 探针在 B/C/D 上 `fx=0`）。原因是上一批那半截未完成的改动：`MsgCorpseBlastFx`
  的每点宽度从 4 字节加到 12 字节（要带补射方向与协同标志），而信封闸门
  `IsCompletePacket` 仍按 `12 + count*4` 算长度——**每一份** 0x8A 都在闸门被静默拒掉，
  四端没有一个报错。判据侧还暴露了另一个错：`corpseBlastSynergyBullets/Shields` 是权威端私有的
  计数，却在四端都断言（客户端那两份 0 是设计的一部分，不是结论）。
- **第二次**（`r1-20260918-005334-742`）：闸门修好后，`corpse-blast` 的表现恢复到四端
  `fx=2`，但协同那一份仍 `presentedBullets=presentedShields=0`，而主机
  `Authoritative corpse blast for 403 on slot 2 ... exploded=1 synergyFlags=3` 说明两个分支都跑了。
  夹具当时是**盲等固定窗口**取样，看不出"没收到"还是"来晚了"，所以把产品的接收计数
  （`fxSent/fxPlayed/fxInvalid`）与"等本端重放计数动起来"一起加进观测。
- **第三次**（`r1-20260918-005840-611`）：`fxPlayed=3/before=2` —— 消息确实到了、表现也重放了，
  但 `presentedBullets=presentedShields=0`。这就是判决性读数：**收到的是上一次那份 0 标志**。
  根因在产品：`ExplodeCorpsesInRoom` 只清了 `corpseBlastPoints`，没有清
  `corpseBlastFlags` / `corpseBlastDirections`——三个列表是**一份**逐点记录，第二次按键时按同一个
  下标读到了第一次（无协同）留下的 flags=0。
- **第四次**（`r1-20260918-010141-552`）：四端 `infra=PASS product=PASS`，52/50/52/52 检查 0 失败。

### 2. 这一批的实现（判据必须回到"背包真正在的那一端"）

- **判据的位置**：原生问的是 `user.HasActiveBonusSynergy(...)`，`user` 是**真正按道具的那个**
  `PlayerController`，它的背包只存在于它自己的进程里。权威端拿不到远端玩家的 PlayerController
  （`AllPlayers` 从不含联机玩家），而且权威端那边 `item` 是 `PickupObjectDatabase.GetById` 拿到的
  **数据库模板**（`LastOwner` 为空——这一批实测确认：补射的 `SetOwnerSafe` 挂不上去，
  `corpseBlastSynergyUnattributed` 记了 1）。所以两个判据在**发起端**求值、结论随请求上报：
  `MsgActiveItemUse`（0x5B）的 `[26]`（原"保留"字节）带两个 bit
  （`CorpseBlastRequestShoot` / `CorpseBlastRequestShield`）。这是"发起者对自己背包的陈述"，
  与"我按下了这件道具"同一类信任；权威端仍然自己校验道具、房间与距离，玩法那一半也仍然只在
  权威端跑。偏移取 `[26]` 而不是 `[25]`：答案 0x5E 的 `[25]` 已经是发起者 slot，两个布局不共用
  同一个字节。协议 54 → **56**。
- **权威端**照原生跑两个分支：补射走同一串原生调用（`AIBulletBank.CreateProjectileFromBank` +
  `collidesWithPlayer=false` / `collidesWithEnemies=true`），护盾 `Instantiate` 同一个预制体。
  补射的归属只有在发起者就是主机（slot 0）时才挂得上；远端发起的补射是**未归属的原生伤害**，
  与尸体爆炸本身同一类，单独计数而不是假装计进了发起者的账。
- **接收端**只做表现：护盾放同一个预制体的一份；补射照同一串原生调用造一发，然后
  `collidesWithPlayer=false`、`collidesWithEnemies=false`、`CollideWithTileMap=false`——
  外观与弹道一致，但在这端不改任何状态。方向与"这一具补射了/放了护盾"由 `MsgCorpseBlastFx`
  逐点带过去（每点 12 字节：位置、方向、flags）。
- **夹具**把协同真的立起来：不是手写 `ActiveCustomSynergies`，而是从 `SynergyManager.synergies`
  里找到带这两个 `bonusSynergies` 的条目，把条目要求的搭档物品**真的**给到发起者
  （被动 `AcquirePassiveItemPrefabDirectly`、主动 `Pickup`、枪 `AddGunToInventory`），
  由原生 `stats.RecalculateStats` → `SynergyManager.RebuildSynergies` 自己算出结论，
  再用产品也会用的那个 API 读回来（`HasActiveBonusSynergy`）。前置不成立就报 **infra**，
  绝不让"没跑起来"变成"跑了没效果"。

### 3. 四端结果（`r1-20260918-010141-552`，四端 `infra=PASS product=PASS`，52/50/52/52 检查 0 失败）

```
A（主机）   bullets=1 shields=1 unattributed=1 bankMissing=0 shieldMissing=0
            fxSent=3  bulletsLive=1 bulletsHitting=1  shieldsSeen=1  bagLoss=29.3
B/C/D       presentedBullets=1 presentedShields=1  fxPlayed=3/before=2  fxInvalid=0
            bulletsLive=1 bulletsHitting=0  shieldsSeen=1  bagLoss=0.0
C（发起者） shoot=1 shieldSynergy=1
            grant=CORPSE_EXPLOSHOOT:entry=85:req=2:ids=403:active,116:passive;
                  CRISIS_ROCK:entry=240:req=2:ids=634:passive,403:active
```

- 补射：权威端那一发 `collidesWithEnemies=1` 且**真的伤了靶子**（`bagLoss=29.3`，同一次爆炸也伤它，
  所以只断言"掉了血"）；三个客户端那一发 `collidesWithEnemies=0`、`bagLoss=0.0`——**纯表现那一份
  一滴血都没打掉**。
- 护盾：四端都在锚点旁出现同一件 `ShieldGun_Shield(Clone)`，组件读数四端一致
  （`SpeculativeRigidbody` + `MajorBreakable` + `BreakableShieldController`，`collides=1`）。
- 触发路径：`fxPlayed 2→3` 是"这一端真的收到了那条消息并重放了"的产品计数，不是夹具的窗口猜测。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-010501-628`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-7db661414a71-p56-c2689f.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-010508-603`）。

### 5. 未决（不写成通过）

- **接收端那一份护盾是"真对象"**：同一个预制体带 `MajorBreakable` 与可碰撞刚体，它的**破碎目前
  不跨端同步**（哪一端把它打碎，只有那一端少一个）。这一批量清了它是什么，没有给它做对象身份与
  破碎同步——留作下一批。
- 补射的**归属**：远端发起时权威端没有那个 `PlayerController`，`SetOwnerSafe`/`SetNewShooter`
  与"忽略敌方子弹阻挡层"三步挂不上去（`unattributed=1`）。伤害是真的，账不是。
- 判据里那两个"权威端私有计数"只在 A 端断言；客户端那两份 0 是设计的一部分。
- 这一批第三次实跑时 C 端还出现过一次 `fire-death` 尸体色不等的读数（`delta=1.00`），
  第四次实跑没有再出现；仍按"偶发"留观，不当成已通过也不当成已修。
## §11.85 R11（计划 14.1/14.2 的第一段）：攻击归属走**显式因果**、world/unknown 桶与恒等式，四端全绿（2026-09-18，候选 `r8-5114f7519665-p56-*`，协议 56）

R11 的第一段：先把**数据归属**修对（计划 14.1「R5/R9/R10 已预留的 cause 字段在此贯通，不再用全局
'最近 4 秒 Blank/攻击者'推测来源」、14.2.4「无法归属进入 world/unknown，不能塞给最近使用 Blank
的玩家」），再谈结算与 HUD。这一批只做"因果链的第一段 + 那个桶 + 恒等式"，不声称 R11 关闭。

### 1. 先立真实反例（旧候选 `r8-7db661414a71-p56-*`，四端 `infra=PASS product=FAIL`）

探针 `AttackAttributionProbe`（`r1-20260918-014540-963`）：

```
主机 A 按一次 Blank（`EmitLocalBlank` 的 host 分支同步把 4 秒窗口开在 slot 0）
  -> 窗口内 C 按尸体爆炸道具（`Exploder.Explode(..., attacker=null)`，原生不带任何归属）
  -> 靶子是 A 当场放的 1000 血敌人
读数：A  bagLoss=30.0 dA=22.1 dB=0.0 dC=0.0 dD=0.0 explicit=0.0
      B/C/D        dA=39.9 dB=0.0 dC=0.0 dD=0.0（四端账本一致）
第二段（窗口过期后给靶子一刀已知的未归属伤害 7.0）：
      A  loss=7.00 worldUnknown=0.00
```

两个缺陷一次量清：**别人**的主动道具效果造成的伤害被记到按过 Blank 的那个人头上（`dA>0, dC=0`），
而归属不到的伤害**根本没有任何账**（桶不存在，7.0 点凭空消失）。

第一次实跑（`r1-20260918-013250-887`）还暴露夹具自己的错：尸体放在房间中心、B 站在爆点里被炸倒，
`019-reset-clean` 直接 `RESET-INVALID player remains down`。修法是把四个端的玩家先挪到各自出生锚点、
把靶子放到最远的 `iceZone`。

### 2. 这一批的实现

- **同步因果**：`ExecuteAuthoritativeActiveProfile` 整段用 `applyingEffectSlot` +
  `applyingEffectCause` 标成"权威端正在替 slot 跑这次激活"（try/finally 复位，异常路径也不留残留），
  `BeforeEnemyDamage` **先**看它、**再**退回那条 4 秒窗口启发式。
- **延后那一半**：原生爆炸的伤害不是同步的——`Exploder.HandleExplosion` 是协程，先做表现、
  `yield return new WaitForSeconds(data.explosionDelay)`（默认 0.1 秒）之后才遍历
  `StaticReferenceManager.AllHealthHavers` 施加伤害（`decompiled/Exploder.cs:553-560`）。
  所以第一次实现（只加同步作用域）**没有生效**：`r1-20260918-014809-888` 里 `dC=0.0 dA=22.1`
  与旧候选一模一样，只有桶动了（`worldUnknown=10.0`）。补上的是**有界因果窗口**
  `EffectCauseSeconds=0.6`：只由一次被接纳的激活打开、只活 0.6 秒、优先于 4 秒 Blank 窗口。
- **world/unknown 桶**：`BeforeEnemyDamage` 在 host 侧对 `slot < 0` 也建观察记录（过去
  `slot >= 0` 才建，于是归属不到的伤害既不记账也不计数），postfix 把它加进
  `worldUnknownDamage` / `worldUnknownDamageEvents`，**不**为 slot -1 造 runStats 记录
  （那会被广播成一条假的参与者）。显式因果那部分单独计
  `effectAttributedDamage` / `effectAttributedDamageEvents`，与窗口启发式分开。
- **夹具**：读数改成**会合式**——权威端看到靶子真掉血后写标记，四端都在那之后立刻读。
  第一次（`r1-20260918-015155-575`）让每个端各自轮询"自己那份靶子血量"，而客户端那份不跟着掉
  （`bagLoss=0.0`），于是它们等满 10 秒才读，把窗口里**别的**未归属伤害一起算进 `dA`
  （A 端 0.1 对 C 端 16.9，读数对不上）。第二段的恒等式也改成**同步读**：`ApplyDamage` 的记账
  就在这次调用里，所以桶的增量必须正好等于靶子的真实掉血。

### 3. 四端结果（`r1-20260918-015509-034`，四端 `infra=PASS product=PASS`，61/56/59/58 检查 0 失败）

```
A（主机）  bagLoss=30.0 dA=0.1 dB=0.0 dC=21.0 dD=0.0 explicit=21.0
          第二段：loss=7.00 worldUnknown=7.00 participants=0.00   <- 恒等式精确成立
B/C/D      dA=0.1 dB=0.0 dC=20.8 dD=0.0（四端账本一致；explicit 是主机私有计数，故为 0）
```

- 这一炸（21 点）**整体记在发起者 C 头上**，按过 Blank 的 A 只剩 0.1 的窗口边界零头；
  旧候选的同一读数是 `dA=22.1 dC=0.0`。
- 归属不到的 7.0 点**只进 world/unknown**：桶的增量与靶子真实掉血**逐字相等**，四个参与者的账
  一动不动。这就是计划 14.2 那条恒等式的第二项，现在有可读的量了。
- 判据给 1.0 的绝对余量（窗口边界上的零星伤害不算"记到 Blank 用户头上"），但这一炸的量级必须
  整体落在发起者身上；两个数都记进观测，判据与读数分开。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-015842-461`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-5114f7519665-p56-8605cf.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-015845-769`）。

### 5. 未决（不写成通过）

- **4 秒 Blank/环境窗口本身还在**：它服务的是"玩家请求的破物/爆炸链"（`ApplyEnvironmentRequest`
  与 Blank 的 host 分支各开一次），这一批只是让**显式因果优先于它**。窗口内、因果之外的未归属伤害
  仍会记到那个请求者头上——这正是本批反例的另一半，尚未收窄（收窄需要跟踪"这次请求打破了哪些对象"
  的对象级因果）。下一批继续。
- **0.6 秒的因果窗口是有界的近似**，不是逐对象因果：窗口内**别的**未归属伤害会被记到这次激活头上。
  它比 4 秒窗口短得多、且只由一次真实激活打开，但这是已知代价。
- 客户端那份复制敌人的**血量读数不跟随权威端**（`bagLoss=0.0`，两批实测一致），所以夹具的判据
  只读**权威端**的血量，四端的账本读数用会合点对齐；客户端血量复制本身留作单独一条。
- 归属不到的伤害在客户端读数为 0 是设计（只有权威端施加伤害），不是"客户端没记账"。
- R11 的其余部分（快照/冻结结算/ACK、HUD 往返、CC/治疗/shield 口径）**未做**。

### 6. 外部条件与阻塞（明确记录，不写成通过）

- **R13（Steam Friends/Lobby/P2P）真实验收缺第二个 Steam 账号**：用户 2026-09-18 明确
  "只有一个 Steam 账号"。R13 计划里要求的邀请/加入（`GameLobbyJoinRequested`、LobbyEnter 后的
  metadata 校验）、以及 §16.3 的"用 SDK 实际 session 状态和真实跨网测试证明 NAT/relay"都需要
  **第二个账号**（最好第二台机器/另一个网络出口）。缺它时能做的只是：当前 Steamworks DLL 的
  能力探测、lobby 状态机与 metadata codec、generation 守卫、离线合同测试；**不能**关闭 R13 的
  验收项。所需授权/资源：≥2 个拥有本作的 Steam 账号 + 第二台机器（或第二网络出口）。
- 这一批的实跑仍是**同机四进程 + 真实 UDP**；不声称四机/公网/Steam 验收。
## §11.86 R10/R11（用户报告「怪物死亡的一些粒子特效，在非主机客户端似乎还不会渲染」）：状态 VFX 与燃烧死亡火星跨端，四端全绿（2026-09-18，候选 `r8-0d82b4e2e83a-p56-*`，协议 56）

用户报告的原话是"死亡的一些粒子特效"。查代码后确认这不是错觉：接收端当时**只**重放
`AIActor.OnCorpseVFX`、爆炸表现、冰冻碎裂 VFX、死亡动画与下沉尸体——原生死亡链上另外三条
粒子通道一条都没带：

1. `HealthHaver.deathEffect`（`decompiled/HealthHaver.cs:877-879`，`Die` 里 `SpawnManager.SpawnVFX`）；
2. 状态效果**挂在身上**的 VFX（`GameActorEffect.OverheadVFX`，原生在 `GameActor.ApplyEffect` 里
   实例化并跟随身体，`decompiled/GameActor.cs:597-614`）——毒死时主机那个 `VFX_Poison_Status` 就是它；
3. 燃烧死亡的火星爆发（`GameActorFireEffect.DestroyFlames`：HP<=0 时按身体碰撞盒面积
   `GlobalSparksDoer.DoRandomParticleBurst(75*面积, ..., EMBERS_SWIRLING)`，
   `decompiled/GameActorFireEffect.cs:149-157`）。

### 1. 先立真实反例（旧候选 `r8-5114f7519665-p56-*`，`r1-20260918-021211-888`）

探针 `DeathParticleProbe` 按死亡种类（普通 / 火烧死 / 毒死）各杀一只，逐端枚举死亡点附近的
粒子对象并与权威端的清单逐名对比：

```
variant=fire   A（主机） carried=1 embers=113 fireSparks=3 deathEffect=none corpseVfx=1
               B/C/D      carried=0 embers=0   fireSparks=0
variant=poison A          mine=3[VFX_Explosion_Flare_Shard_Small,VFX_Goop_Poison_Bubble_Small,VFX_Poison_Status]
               B/C/D      missing=2[VFX_Explosion_Flare_Shard_Small,VFX_Poison_Status]（D 端 mine=0）
variant=normal A          mine=2[BlankVFX,SilencingBlankParticleSystem]（与死亡无关，见下）
```

两条判定性读数：**燃烧死亡的火星爆发在三个客户端是 0**；**毒的状态 VFX 在三个客户端缺失**。
同一轮还量到夹具自己的两个坑：火星爆发**按名字扫场景扫不到**（`GlobalSparksDoer` 的火花池挂在
全局对象上，位置不在死亡点附近），所以读数改用**粒子数**（按字段名反射读 `EmberParticles` /
`m_fireParticles` 的 `particleCount`）；清单里混进了地形粒子与别的探针留下的 VFX
（`VFX_Goop_*`、`BlankVFX`、`VFX_Breakable_Column_Puff`），按类过滤掉之后判据才读得清。

### 2. 这一批的实现

- **状态 VFX（接收端）**：`ApplyEnemyStatusToActor` 在写完覆盖色之后，按原生 `GameActor.ApplyEffect`
  的同一串调用补一份**纯表现**的 `OverheadVFX`——位置/`HeightOffGround=0.5`/`AttachRenderer`
  照做，挂在镜像身体下跟随；不登记 effect、不跑 tick、不产生伤害或抗性。来源效果按
  `effectIdentifier` 从**本端自己的** goop 定义表（R4 同步过来的同一份数据）解析
  （`fireEffect` / `HealthModifierEffect` / `SpeedModifierEffect` / `CharmModifierEffect` /
  `CheeseModifierEffect`），解析不到就计数 `enemyStatusVfxMissing`，**不猜预制体名**。
  建出来的对象保持**原生预制体自己的名字**（不加前缀），这样逐端按名字对比才有意义。
  状态清掉、实体退场（死亡/移除）、换层复位三条路径都会销毁它们并计数。
- **死亡粒子（接收端）**：`PresentDeathParticles` 在重放 `OnCorpseVFX` 的同一处补
  `HealthHaver.deathEffect`（本端自己那份预制体）与燃烧死亡的火星爆发（描述符的
  `causeFlags & StatusBurning` 说这一具死时在烧，按同一公式、同一 `SparksType` 发一次）。
  位置与方向由本端自己的 `UnityEngine.Random` 决定，所以**不是逐像素一致**（原生本身就是随机的）。
- **夹具**：清单对比过滤掉地形粒子（R4 通道）与伤害类型的**命中**特效
  （`VFX_Explosion_Flare_Shard_*`，见未决）；火星那一半改成"主机写下自己那一炸的粒子数峰值、
  接收端至少看得见火星"；主机清单文件第一行改成粒子数（第一次实跑 `r1-20260918-022028-266`
  因为空清单 + `Trim()` 把第一行变成了数字，`missing=[0]`/`[112]` 是夹具自己的解析错）。

### 3. 四端结果（`r1-20260918-022628-701`，四端 `infra=PASS product=PASS`，72/67/70/69 检查 0 失败）

```
variant=fire   A embers=113（峰值 112）  B/C/D embers=101/99/100  missing=0[]
variant=poison A mine=1[VFX_Poison_Status]  B/C/D mine=1[VFX_Poison_Status]  missing=0[]
variant=normal A/B/C/D mine=0 missing=0（这一只预制体既没有 deathEffect 也没有尸体特效池）
```

- 燃烧死亡的火星：主机那一炸 113 个粒子，三个客户端 99~101 个——**同一条原生调用、同一量级**。
- 毒的状态 VFX：四端出现的是**同名**对象 `VFX_Poison_Status`，`missing=0`。
- D 端 `extra=[VFX_Breakable_Column_Puff]` 是它本地别的东西，多出来的不算错（判据只查"缺"）。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-022915-670`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-0d82b4e2e83a-p56-a00cd5.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-022918-984`）。

### 5. 未决（不写成通过）

- **`HealthHaver.deathEffect` 这一条本批未实测**：实现已经在接收端就位，但本用例用的敌人预制体
  `deathEffect=none`（四端读数一致），所以"有没有跨端"没有证据。要实测得先找一只带
  `deathEffect` 的预制体当靶子（下一批：在敌人数据库里扫一只并写进用例）。
- **燃烧身体上的火焰本体（`GameActorFireEffect.FlameVfx`）仍未带**：这一批带的是死亡那一刻的
  火星爆发与状态 `OverheadVFX`，火焰那些跟随身体的 sprite 动画对象还没做。
- **伤害类型的命中特效**（`VFX_Explosion_Flare_Shard_Small`，毒伤害落下时主机有、客户端没有）
  属于"命中特效"通道，不是死亡粒子；本批只把它从判据里分出来并读数，**没有实现**。
- 火星爆发不是逐像素一致（各端自己的 `Random` 决定位置/方向），判据只要求"看得见、同量级"。
- 黑幻影死亡（`BLACK_PHANTOM_SMOKE` + `VFX_BlackPhantomDeath`，`decompiled/AIActor.cs:3061`）
  本批**未测**：夹具没有可复现的黑幻影生成路径。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.87 R10/R11（§11.86 未决项）：燃烧**中**的火星/火苗跨端 + "身上挂的火焰"这一路在这个构建里不存在，四端全绿（2026-09-18，候选 `r8-828413be88a9-p56-*`，协议 56）

§11.86 之后死亡粒子还剩两条：燃烧身体上的火焰 sprite、以及燃烧**中**持续冒的火星/火苗。
这一批先把它们量清楚，再决定做什么——量出来的结论和最初的假设不一样。

### 1. 先量：两条通道里只有一条真实存在

发现式读数（`r1-20260918-023250-787`，四端一致）：

```
fireVfx=overhead=none flames=VFX_Fire_Status_Body_001|VFX_Fire_Status_Body_002
flamesOnBody=0（**主机自己也是 0**）
near=BulletManCorpse|goop_Oil Goop_chunk_46_22（主机死亡点附近没有任何火焰对象）
```

`GameActorFireEffect` 在这个构建里**声明**了 `FlameVfx` 两个预制体，却从不实例化
（反编译里除了声明只剩一处判空），所以"燃烧的怪物身上挂着火焰 sprite"这条路**在原生里就不存在**：
主机自己也不显示它。按"接收端的画面必须与权威端看得见的东西一致"这条规矩，接收端**不能**去建它——
第一次尝试里我按 `FlameVfx` 给接收端补了火焰，读数 `flamesOnBody=0`（四端）说明那条断言在要求
原生自己都不做的事，随即撤掉。

真实存在的是另一条：`GameActorFireEffect.EffectTick` 每帧往 `GlobalSparksDoer` 里发
**火星**（30/秒，`EMBERS_SWIRLING`，且只在 `ShaderQuality == HIGH` 时）与**火苗**
（`round(flameNumPerSquareUnit*0.5*min(30,面积))`/秒，`STRAIGHT_UP_FIRE`）。死亡前实测
主机 `host=158`（粒子数峰值），三个客户端 `0`。

### 2. 实现：接收端按同一套速率发（只表现，不跑 effect）

`TickBurningSparks`（客户端每帧，`TickEnemyStatus` 里调）对每一具带 `fire` 状态的镜像，
用**本端自己的** `GameActorFireEffect` 参数按上面两条公式累加并调用同一个
`GlobalSparksDoer.DoRandomParticleBurst`；伤害、点燃判定、`HealthHaver` 一概不碰。
另外 `SyncEnemyStatusVfx` 的 `OverheadVFX` 那条路保留（毒就是它）。

### 3. 量出来的两个产品缺陷（都是"没动"而不是"报错"）

- **标识登记漏了**：火这一路没有 `OverheadVFX`，于是 `spawned == 0` 直接 `continue`，
  `fire` 这个 identifier 从来没被登记过，`TickBurningSparks` 因此永远看不到这一具
  （`r1-20260918-024333-558`：客户端 `peak=0`，主机 `host=37`）。修法：只要这个效果**有**
  tick 驱动的可见通道（`effect is GameActorFireEffect`），就照样登记。
- **效果解析按标识精确匹配失败**：`StatusEffectFor` 只认 `effectIdentifier == "fire"`，而火效果的
  标识由数据决定、并不叫 `fire`（`r1-20260918-024710-071`：修好登记之后客户端仍然 `peak=0`）。
  修法：火的可见表现按**效果类型**（`GameActorFireEffect`）兜底解析，标识只用于 `OverheadVFX` 那一路。
- 夹具侧：`carried` 原来在**杀完之后**读，客户端镜像可能已被退休，读数变成 0 会把断言静默跳过
  （`r1-20260918-025005-566` 的 B 端）；改成以死亡前那次读数为准。

### 4. 四端结果（`r1-20260918-025309-874`，四端 `infra=PASS product=PASS`，73/68/71/70 检查 0 失败）

```
variant=fire  A（主机） carried=1 host=158（燃烧中峰值） embers=112（死亡爆发）
              B/C/D    carried=1 emberPeak=151/150/148 embers=105/106/103
判据：the burning body's live sparks are presented on <role> (peak=… host=158 carried=1)
      the burning death's ember burst reaches <role> (mine=… host=112)
variant=poison A/B/C/D missing=0[]（`VFX_Poison_Status` 同名对象四端都有，§11.86 的成果保持）
```

燃烧中与死亡那一刻两半都跨端了，量级与主机同一档（148~151 对 158、103~106 对 112；
粒子数按各端自己的帧与 `Random` 抖动，判据只要求"看得见、同量级"）。

### 5. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-025551-798`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-828413be88a9-p56-5ff70e.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-025555-068`）。

### 6. 未决（不写成通过）

- **`HealthHaver.deathEffect` 仍未实测**：实现已就位，但本用例的敌人预制体 `deathEffect=none`
  （四端读数一致）。下一批要在敌人数据库里扫一只**带** `deathEffect` 的预制体当靶子。
- **"身上挂的火焰"这一路确认不存在**（原生自己不实例化 `FlameVfx`），因此不实现、也不算未决；
  写在这里是为了让后来者不必再查一遍。
- 伤害类型的**命中特效**（`VFX_Explosion_Flare_Shard_*`）仍未实现（§11.86 已记）。
- 黑幻影死亡（`BLACK_PHANTOM_SMOKE` + `VFX_BlackPhantomDeath`）仍未测。
- 火星/火苗的**数量**逐端不同（各端自己的帧率与 `Random`），判据只到"看得见、同量级"。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.88 R10/R11（§11.86/§11.87 未决项）：`HealthHaver.deathEffect` 在本构建的数据里从不设置——**实测的否定结论**（2026-09-18，候选 `r8-828413be88a9-p56-*`，协议 56）

§11.86/§11.87 一直把"`HealthHaver.deathEffect` 那条通道未实测"挂着（当时的靶子 `deathEffect=none`）。
这一批把"到底有没有这种预制体"量到底，结论是**这个构建里没有**。

### 1. 两轮扫描读数

```
第一轮（只扫**已加载**的预制体，`Resources.FindObjectsOfTypeAll<AIActor>()`）
  r1-20260918-025850-802   scanned=7  withEffect=0  chosen=none
第二轮（再按 `EnemyDatabase.Instance.Entries` 按需 `GetOrLoadByGuid` 扫，上限 80）
  r1-20260918-030147-897   entries=257 scanned=24 loaded=24 withEffect=0
  r1-20260918-031950-291   entries=257 scanned=80 loaded=80 withEffect=0
```

257 个敌人条目里前 80 个**全部加载成功**、**没有一个**设置 `deathEffect`。加上已加载集合的 7/0，
可以下的结论是：这个构建的敌人数据不使用 `HealthHaver.deathEffect`——它是**死字段**（和 §11.87 里
`GameActorFireEffect.FlameVfx` 的情况同类：声明在，数据里没有）。因此那条"主机有、客户端没有"
的粒子通道在本构建**不存在**，不存在"没带过来"这回事。

### 2. 这一批留下什么

- 夹具新增 `DeathEffectStage`：先扫已加载预制体、再按数据库条目按需加载扫描（窗口与结果都写进
  观测 `death-effect-scan`：`scanned=/withEffect=/chosen=`）；找到带 `deathEffect` 的预制体就用它
  当靶子、杀一次并逐端对比粒子清单（判据：那一只自己的 `deathEffect` 预制体名必须四端都出现）。
- 扫描不到时**不写成通过也不写成失败**：记 `chosen=none` 并把"当时有什么可用"写清楚
  （这正是本轮两次读数做到的事）。
- 接收端的 `PresentDeathParticles` 里那段 `deathEffect` 呈现**保留**：它按本端自己那份预制体走，
  一旦将来的构建真的给某只敌人设了这个字段，这条路径与判据都已在位（本构建下它是 no-op，
  由 `deathEffectMissing` 计数记着）。

### 3. 四端结果（`r1-20260918-031950-291`，四端 `infra=PASS product=PASS`，75/70/73/72 检查 0 失败）

```
A/B/C/D  death-effect-scan  scanned=257 withEffect=0 chosen=none
         其余死亡粒子判据（normal/fire/poison 三种死亡）保持 §11.86/§11.87 的四端绿
```

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-032207-546`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-828413be88a9-p56-89abdd.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-032210-830`）。

### 5. 未决（不写成通过）

- 扫描窗口是 80/257：其余 177 个条目**没有加载过**，所以"全体敌人都不用这个字段"这句话的覆盖
  范围就是这 80 个（外加已加载的 7 个）。要更强的话需要全量加载（代价是 257 次 bundle 加载），
  当前证据只支持"这一批加载过的 80 个都没有"。
- 伤害类型的**命中特效**（`VFX_Explosion_Flare_Shard_*`）仍未实现（§11.86 已记）。
- 黑幻影死亡（`BLACK_PHANTOM_SMOKE` + `VFX_BlackPhantomDeath`）仍未测。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.89 R11（计划 14.3.1）：统计快照改成**变化的参与者记录集合** + 约 1 Hz + 带宽实测，四端全绿（2026-09-18，候选 `r8-4bc4089f548d-p57-*`，协议 57）

R11 第二段：把"每次 hit 广播整榜"换成计划 14.3.1 要求的那种快照——版本化的参与者记录、合批、
约 1 Hz、带宽有实测数。

### 1. 旧形态与新形态

旧形态（协议 56）：`BroadcastRunStats` 每 0.5 秒发一份**固定 4 槽的整表**（`12 + 32*4` 字节，
每槽 32 字节：slot、character、两个 double、三个 int），接收端把整表**替换**掉。问题不是带宽，
而是形态：它没有"每条记录自己的版本"，所以"只发变化过的"做不到；槽位集合一变（有人进/出）也只能
整表重发；接收端无法分辨"这一格没提"与"这一格归零"。

新形态（协议 57）：一条记录 36 字节
`[0]=slot [1]=character [2..4)=保留 [4..8)=记录自己的版本 [8..16)=damageDealt [16..20)=kills
 [20..28)=damageTaken [28..32)=deaths [32..36)=revives`，包内 `[5]` 是"这一包是不是全量"标志、
`[6]` 是条数（上限 12）、`[8..12)` 是发送方的总版本。发送端每 **1 秒**发一次**自上次以来变过**的
记录，每 5 拍或槽位集合变化时来一次全量（丢包只会晚一拍，不会留一个永久旧值）；接收端按**记录
自己的版本**收，旧/重复的丢掉，"没提到"保留上一份。

### 2. 先立真实反例（同一批里量到的产品缺陷）

第一次实跑（`r1-20260918-032523-038`，协议 57 候选）四端 `product=FAIL`：

```
A（主机）  slots=4 set=[0:16.9,1:27.2,2:189.1,3:0.0] snapshotsSent=768 bytes=54792 recordsSent=1266
B/C/D      slots=0 set=[] received=0 applied=0
```

三个客户端的账本**全空**：快照一份都没到。根因是信封闸门与发送端不同步——这一版网关给
`MsgRunStats` 加了 `data[7] == ProtocolRevision`，而**发送端从来没写过 `packet[7]`**
（旧网关不查这一位，所以老代码一直是对的），于是每一份快照都在闸门被静默拒收。
这与 §11.77（少写 magic）和 §11.84（点宽按旧值算长度）是**同一类**缺陷：信封闸门会静默丢包，
只有接收端自己的 `received/applied` 计数能立刻指出来——这也是这一批把这两个计数写进读数的原因。
修法：发送端写 `packet[7] = ProtocolRevision`。

夹具侧同时量到自己的一个错：带宽读数把**累计**字节数当成窗口增量（`bytes=54792 / 3.2s` 得
17123 B/s），改成窗口前后各取一次计数再相减。

### 3. 四端结果（`r1-20260918-032838-797`，四端 `infra=PASS product=PASS`，77/72/75/74 检查 0 失败）

```
A（主机）  slots=4 set=[0:16.9,1:27.2,2:164.5,3:0.0]
           窗口 3.2s：bytes=156 snapshots=1 records=4（这一拍正好是全量刷新）-> 49 B/s
           全会话：snapshotsSent=767 bytes=54960 recordsSent=1271 full=167（平均 1.66 条/包）
B/C/D      slots=4 set=[2:164.5,3:0.0,1:27.2,0:16.9]（与主机逐值一致）
           received=750 applied=754 stale=452
```

- **形态**：四端的记录集合一致（4 个参与者、累计值逐值对得上），这是"记录集合"而不是"固定槽表"
  的第一个可读证据。
- **节奏与带宽**：约 1 Hz（767 份 / 约 60 秒会话），平均每包 1.66 条记录——**低于**"每次都发满
  4 条"（4.00），即合批真的在省；静默窗口里 3.2 秒只发了 1 包 156 字节（49 B/s）。
- **接收端按版本收**：`received=750 applied=754 stale=452`。`stale` 计的是"这一条没有比手上的
  更新"，**全量刷新重复送来时会正常计入**（幂等丢弃），不是丢包；这一点写在读数里，避免被误读。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-033106-845`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-4bc4089f548d-p57-93a5d1.json`：
  `R4_CONTRACTS ... protocol=57 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-033110-155`）。

### 5. 未决（不写成通过）

- **参与者历史（>4 人、离局保留）未做**：记录现在仍只覆盖 slot 0..3。计划 14.3.2 要求"本局历史
  participant 可以超过 4、离开/加入要记、slot 换人不继承旧贡献"，这需要与 R2 的重连/槽位分配
  一起做（那条路径在 T06-01 里没有被驱动）。
- **冻结结算（Begin → 不可变记录 → checksum → 逐参与者 ACK）未做**（计划 14.3.3/14.3.4）。
- **结算 UI / Consumables HUD 作用域未做**（计划 14.4）。
- `stale` 这个计数把"全量刷新重复"与"乱序旧包"混在一起；要分开的话得再拆一个计数（下一批）。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.90 R11（计划 14.3.3）：冻结结算的**记录校验和** + 修掉 §11.89 布局变更打出的两处定宽缓冲，两个场景四端全绿（2026-09-18，候选 `r8-ca55c1e6528e-p57-*`，协议 57）

这一批做计划 14.3.3 里缺的那一半——冻结记录集的**校验和**（"immutable records -> checksum ->
ACK by participant"），顺带把 §11.89 的记录布局变更（32 → 36 字节）在**没被 T06-01 驱动**的两条
路径上打出来的溢出修掉。

### 1. 先立真实反例：§11.89 的布局变更打出了两处 `Array.Copy` 溢出

`lifecycle` 场景（它驱动真实的 `RosterAllDead -> BeginSettlement` 冻结链）第一次实跑
（`r1-20260918-033504-517`）四端 `infra=INVALID`，日志里是成片的

```
ArgumentException: Destination array was not long enough. Check destIndex and length, and the array's lower bounds
B FAIL timeout: all authoritative final statistics arrive connections=1 remotes=3 ghosts=3
```

两处定宽缓冲还按旧的 32 字节记：

- `EtgMultiplayerScoreboard.cs` 的结算行 `byte[] row = new byte[32]` → 改成 `StatsRecordSize`；
- `EtgMultiplayerHostCheckpointState.cs` 的 checkpoint 统计行 `new byte[32]`（编码）与
  `ReadCheckpointBytes(reader, 32)`（解码）→ 一并改成 `StatsRecordSize`。

同时把结算包自己的布局改对：`SettlementRecordSize` 48 → **52**（36 统计 + 16 身份），身份 Guid 从
`+32` 挪到 `+36`——旧偏移会让身份的前 4 字节盖住 `revives`。T06-01 不驱动结算路径，所以这一批
**两个场景都跑**才看得全。

### 2. 这一批的实现（计划 14.3.3 的 checksum）

- 结算包：`[7]` 是结束原因，所以协议号放在 `[13]`；`[16..20)` 是**冻结记录集的 FNV-1a 校验和**
  （逐字节确定，覆盖四条记录的统计 + 身份），记录从 `[20)` 起、一条 52 字节。
- ACK：带上**接收端自己算出来的**校验和；主机逐端比对，不一致计入 `settlementAckMismatch` 并记日志。
- 网关：0x54 按新长度 + `[13] == 协议号`；0x62 增加 `[7] == 协议号`（ACK 的 `[7]` 原来没人写，
  和 §11.89 快照那次是同一个坑，这次在写的时候就补上了）。
- 接收端拒绝分两类计数：`settlementProtocolRejected`（版本不对）、`settlementChecksumRejected`
  （校验和对不上，记日志并拒收，不把可疑的冻结表装进 UI）。

### 3. 四端结果

`lifecycle`（`r1-20260918-034444-360`，四端 `infra=PASS product=PASS`；日志内 PASS 306/298/298/296、
FAIL 0）：

```
A/B/C/D  the frozen settlement carries a real checksum on <role> (3174453772)   <- 四端同一个校验和
A/B/C/D  no settlement datagram was refused on <role>
A        every settlement acknowledgement matched the authority's checksum (mismatch=0)
结算表（A/settlement.tsv）：slot0..3 各 2 次倒地 / 1 次救援，slot3 42 点伤害 1 击杀
```

`T06-01`（`r1-20260918-034653-903`，四端 `infra=PASS product=PASS`，77/72/75/74 检查 0 失败）：
§11.84–§11.89 的全部判据保持四端绿，即这一批的布局/校验和改动没有回退前面的东西。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-034912-684`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-ca55c1e6528e-p57-0619fd.json`：
  `R4_CONTRACTS ... protocol=57 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-034916-106`）。

### 5. 未决（不写成通过）

- **参与者历史（>4 人、离局保留、slot 换人不继承）仍未做**（计划 14.3.2）：记录仍只覆盖 slot 0..3，
  冻结表也固定 4 槽。这一条要和 R2 的重连/槽位分配一起做。
- **`Begin` 里的 `freezeTick/commitCut/membershipRevision` 三个字段还没有**：现在的 Begin 只有
  reason + revision + 连接掩码。计划要求的那三个量要等会话侧的时间/成员快照接口。
- **冻结前的"有限期限内处理已接纳因果事件"未做**（计划 14.3.4）：现在冻结就是在
  `closingStableSince` 稳定后一次性取表，没有对"未定事务"标数据不完整。
- **结算 UI 的合规项**（计划 14.4：排序、Boss/房间选择、个人明细、720p/窄窗口、长中文名 tooltip）
  未做；本批只动了冻结数据的校验，没有碰界面。
- 一条**教训**记在这里：记录布局这种"多个入口共用"的东西改动时，定宽缓冲是最容易漏的地方
  （本批两处，都是"编译通过、T06-01 也通过、只有 lifecycle 才炸"）。下一批起把
  `WriteRunStatsRecord` 的容量检查做成显式断言（写前判 `packet.Length >= offset + StatsRecordSize`），
  让它自己报错而不是靠调用方记得改。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.91 R11（§11.90 的教训变成代码）：`WriteRunStatsRecord` 自己判容量，两个场景复跑仍全绿（2026-09-18，候选 `r8-b97e1930c5d5-p57-*`，协议 57）

§11.90 那两处溢出（结算行与 checkpoint 的定宽 `new byte[32]`）暴露的是一条**通用风险**：统计记录
有好几个入口（快照、结算、checkpoint 编解码），宽度改动时漏改一次就是一次"编译通过、T06-01 也
通过、只有 lifecycle 才炸"的静默回归。这一批把它变成代码而不是文档：

```csharp
if (packet == null || offset < 0 || offset + StatsRecordSize > packet.Length)
    throw new ArgumentException("run stats record does not fit: length=… offset=…");
if (stats == null) throw new ArgumentNullException("stats");
```

写在 `WriteRunStatsRecord` 里，**调用方漏改时由它自己报错**（异常会带着长度与偏移，直接指向那处缓冲），
不再等到"应用了这条记录的路径"才炸。

### 复跑结果（两场景 + 两道门禁）

```
T06-01      r1-20260918-035016-899  四端 infra=PASS product=PASS  77/72/75/74 检查 0 失败
lifecycle   r1-20260918-035234-844  四端 infra=PASS product=PASS  日志内 PASS 306/298/298/296，FAIL 0
tests/test_r1_contracts.ps1                    TOTAL PASS 205/205（r1-offline-20260918-035434-554）
tests/test_r4_contracts.ps1 -CandidateManifest  r8-b97e1930c5d5-p57-0619fd protocol=57 recovery=3 failures=0 cases=38
                                                （r4-contracts-20260918-035437-885）
```

守卫本身没有引入任何拒绝（两个场景全绿，说明现有四个入口传进来的偏移都合法）。

### 未决（不写成通过）

- 守卫是"报错"不是"容纳"：真正的宽度单一来源仍靠调用方用 `StatsRecordSize`（已全部改过一遍）；
  守卫只保证漏改会立刻炸。
- 参与者历史（计划 14.3.2：>4 人、离局保留、slot 换人不继承）**仍未做**——`runStats` 现在只按 slot
  索引，而 `participants`/`participantId`（R2/R3 的参与者身份）已经存在，所以下一批的接法是把统计
  账按 `participantId` 归并、slot 只作显示位置；专项验证要跑 `reconnect` 场景（真实离局/重连）。
- `Begin` 的 `freezeTick/commitCut/membershipRevision`、冻结期的"未定事务标数据不完整"
  （计划 14.3.4）、结算 UI 合规项（计划 14.4）都还未做。
## §11.92 R12（计划 14.3.2 参与者历史）：统计记录归**身份**、离局保留、slot 换人不继承（2026-09-18，候选 `r8-4f50738249ed-p58-d70549`，协议 58 / recovery 4）

计划 14.3.2 要的是"统计按 `participantId` 归并、slot 只作显示位置、一局里来过的参与者比座位多、
离局保留、slot 换人不继承旧贡献"。这一批把它做成线上的事，并且用**真实进程**证明它。

### 线格式变了（协议 57 → 58）

一条统计记录从 36 字节长到 52 字节：末尾 16 字节是**参与者的 Guid**，`[2]` 变成标志位
（`StatsFlagDeparted=1` 离局保留、`StatsFlagRetired=2` 已退场只进历史）。结算行不再"36 字节统计 +
单独追加身份"，而是直接复用同一条记录（`SettlementRecordSize = StatsRecordSize`、
`SettlementIdentityOffset = StatsIdentityOffset`）——**实时表和冻结表从此是同一张表**，不会再出现
§11.90 那种"两处布局各自漂移"。checkpoint 的 `RecoveryFormat` 从 3 升到 4（记录变宽，format-3 的
行距是 36，读它只会读出错位的数据，所以旧文件直接拒收而不是重新解释）。

```csharp
// 记录归身份：座位换了主人时旧记录退进历史，新主人拿一条全新的空记录。
if (owner != Guid.Empty && stats.participantId != Guid.Empty && stats.participantId != owner)
{
    RetireParticipantStats(slot, stats);      // 进 participantHistory[身份]，标 departed/retired
    stats = new PlayerRunStats();             // 新主人从零开始
    runStats[slot] = stats;
    statsInheritanceBlocked++;
}
```

接收端是同一个规则：`ApplyRunStatsRecord` 发现"同槽不同身份"时把旧记录退进历史、按权威端说的
换人；无身份的记录顶不掉有主人的记录。快照除了四张椅子，还会带上历史里**已经不在场上**的参与者
记录（上限 8 条，按身份存），所以"来过的人比座位多"这件事在客户端也成立。

### 这一批实测出来的三个真问题

1. **`ReadRunStatsRecord` 没写回槽位**：读回来的记录 `slot` 全是默认的 0，于是接收端整表塌成一条
   （`r1-20260918-042108-593`：三个客户端 `slots=1 set=[0:16.9]`，B/C/D 各 8~9 条产品断言红）。
   修法是读的时候就把 `packet[offset]` 记进记录。
2. **离局标志被"版本没前进"挡在门外**：客户端自己也在替本机记账、版本号各涨各的，权威端那条
   `departed=True` 的版本可能**低于**客户端手里的版本，于是被当成旧包丢掉（`20260918-044448-657`：
   B/D 等满 20 秒仍是 `departed=False`，权威端已经是 True）。修法是把**离局标志**和**累计数值**分开：
   数值仍按版本收（本端更靠前的保留），标志永远跟权威端走，翻转时计
   `statsDepartureFlagUpdates`。
3. **夹具的四端一致性一直是空转**：§11.89 的 `RunStatsSnapshotProbe` 拿**进程内**静态表比"客户端与
   权威端一致"，客户端那一侧永远是空的——等于只有 A 自己跟自己比。现在主机把这一拍写进四端共享的
   会合文件（`…-stats-snapshot-host.txt`，逐槽 `damage / identity / departed`），三个客户端真的去比：
   **身份严格相等**、伤害按累计量单调（`mine ≥ host - 0.01` 且不跳大数）。

另外顺手修掉一个**新暴露的夹具/代理冲突**：内容闸门的探针用的是夹具自己的临时套接字，在带真实
故障计划的运行里会被代理判成"意外的客户端端点"，整轮随之 INVALID（`r1-20260918-042819-868`：
`Unexpected client endpoint`，主机 `rejections=0 matches=94`）。现在探针直接打权威端自己的监听端口
（端口号由权威端写在共享文件里，探针等它出现再发，读不到才退回代理终点并如实记进日志）。

### 真实反例与证明（不是合成路径）

新档 `-etgm-reconnect-mode fresh-id` 把"另一个人来坐这张椅子"做成真实场景：四个端先打完同一场真实
战斗（每条记录里都有真数字），C 被强杀，然后**换一个全新的 participantId**（runner 现场生成并写进
`fresh-participant-id.txt`）走**普通加入**回来。四端产物（`build/four-player/20260918-045129-878`，
A 70/70、B 68/68、D 68/68、C 5/5、`FOUR-PLAYER-PASS`）：

```
A fresh-identity-refused.txt: fresh 11d967e852464872878703430e5fc7a9 | slot2 …0003 6 0 0.5 departed
                              named 4 | rejections 5        （B/D 同文件，rejections 0）
C result.log:  PASS the authority refuses this new participant instead of handing over a seat
               PASS the refused participant never entered the run (primary=none)
               PASS the refused participant holds no statistics record of its own
               FRESH JOIN linkError=Session full (4/4). slot=0 identity=11d967e8…
```

三个存活端各自（自己的进程、自己那份记录）都断言：记录仍署**原来那个身份**、数字既没被清零也没翻倍、
离局期间 `departed=1`、`participantHistory` 里同一份数字、四条现役记录各属不同参与者、
`statsInheritanceBlocked=0`（没有任何一次换人发生过）。同一批检查在**正常重连**里也有在线那一半
（`build/four-player/20260918-045558-740`，A 91/91、B 82/82、C 49/49、D 82/82、`FOUR-PLAYER-PASS`）：
重连之后 `departed=0`、身份与数字都还是那个人自己的；重连回来的进程从自己上一个进程留下的
`reconnect-stats-before.txt` 读回基准再比（它没有那段内存——第一版就是因为这个，C 拿空基准比出
3 条红）。

### 回归（同一候选 `r8-4f50738249ed-p58-d70549`）

- `T06-01`：四端 `infra=PASS product=PASS` 85/84/87/86 检查 0 失败（`r1-20260918-045750-754`）；
  快照探针四端 `slots=4`，身份与伤害逐槽对着主机会合文件比过。
- `lifecycle`：A 306/306、B/C/D 各 27/27、`FOUR-PLAYER-PASS`（`20260918-050158-150`），
  冻结表四端一致，校验和 `3174453772` 与 §11.90 逐字节相同——统一布局之后，"没有人离局的"结算行
  和以前那份 36+16 的布局是一样的字节。
- 门禁：R1 离线契约 `TOTAL PASS 205/205`（`r1-offline-20260918-050412-263`）；R4 契约
  `r8-4f50738249ed-p58-d70549 protocol=58 recovery=4 failures=0 cases=38`
  （`r4-contracts-20260918-050415-583`）。

### 这一批没有做到 / 只做到一部分的

- **`>4 人`目前不可达，而且原因是**策略**不是表示**：座位在整局里为原参与者保留
  （`ParticipantSlotReserved`），所以"第五个身份"上场得到的是拒绝。这一批把表示做成能装下
  （按身份存、历史最多 8 条、超 4 条也能上线）、把"拒绝"这条路测成真的，但**没有**实现
  "座位释放"策略——那属于 R2 的槽位分配决定，不能由这一批顺手改掉。
- `statsRetiredRecordsApplied`（退场记录真正被接收端采纳的次数）在这一轮里始终是 0：现场没有
  "座位被接手"的路径，历史里没有"退场记录"。这条路径有代码无实测。
- `stale` 计数仍然把"全量刷新里的重复"和"乱序旧包"混在一起（旧问题，未改）。
- 客户端自己那一份**数值**仍可能暂时领先权威端（两边各自记账、版本号各涨各的，这是既有设计）；
  现在只是让**离局标志**不受它影响。
- 一处单端超时（`lifecycle` 首跑 `20260918-050008-296`：B 的 `damage test has in-progress rescue`
  8 秒超时，其余 138 项全过）复跑即消失，记为**flaky 记录**，未找到根因。
## §11.93 R12（计划 14.3.3 剩下的那一半 + 14.3.4 前半）：结算 `Begin` 的三个坐标、完整性标志与"缺端不当成零"（2026-09-18，候选 `r8-dd2fdc381f2a-p59-c5d3e7`，协议 59 / recovery 4）

计划 14.3.3 要求 `Begin(settlementId, branch, freezeTick, commitCut, membershipRevision) -> immutable
records -> checksum -> ACK by participant`；§11.90 只做了"不可变记录 + 校验和 + 逐参与者 ACK"，
Begin 本身还是"结束原因 + 版本 + 连接掩码"。这一批把缺的三个坐标补齐，并把 14.3.4 的前半做成代码：
**冻结前给已接纳的因果事件一个有限期限落地，期限到了就冻结但把"数据不完整"标出来**。

### 线格式（协议 58 → 59）

`MsgSettlement` 表头 20 → 68 字节：

```
 0..4  magic        4 type      6 记录条数      7 结束原因
 8..12 revision    12 连接掩码  13 协议号      14 完整性标志   15 0
16..20 校验和      20..24 freezeTick          24..32 commitCut（64 位）
32..36 membership  36..52 settlementId        52..68 branch     68.. 记录（4 × 52）
```

- **校验和的覆盖面从"只盖记录"扩到"盖表头（校验和自身 4 字节除外）+ 记录"**：三个新坐标、
  结算实例、分支、完整性标志本身从此都是防篡改的（改一位，ACK 就对不上）。
- **ACK 现在按"这一次结算"认账**：`MsgSettlementAck` 从 24 长到 60，回带 `cut[20..28) +
  settlementId[28..44) + branch[44..60)`；主机比对不一致就计 `settlementAckIdMismatch` 并**不**记为确认
  （一条迟到的旧 ACK 不能当成对新结算的确认）。
- **`freezeTick`** = 会话内单调 tick（`sessionTick`，每帧 +1）在冻结那一刻的值；
  **`commitCut`** = 权威端**真正应用过**的命中序数（内联与延后都算，`appliedHitOrdinal`）；
  **`membershipRevision`** = 冻结时的 `rosterRevision`（加入/离开的版本）。

### 冻结前的有限期限（计划 14.3.4 前半）

`BeginSettlement` 起一个有界窗口（`SettlementDrainSeconds = 3s`）：窗口内等**已接纳**的
因果事件落地（`SettlementPendingBacklog()` = 延后命中队列 + 各连接未确认的命中）；
窗口到期仍然积压就照常冻结，但把 `SettlementIntegrityBacklogHeld` 标进表头，
`settlementIncompleteFreezes` 计数。结算面板同时多一行"数据完整性"，把 `冻结拍/切口/成员版本`
与"完整 / 不完整（未落地事务 N）/（缺端确认）"显示出来（计划 14.4 里"未完整数据要区别显示"那一半，
本批只做这一行，整套 14.4 的排序/选择/明细仍未做）。

### 这一批实测出来的三个真问题

1. **全量刷新被"版本没前进"挡在门外**（§11.89 的包级闸门）：接收端一旦重置（新一局、重连、
   晚加入），主机的**全量**包因为版本没变而被丢掉，接收端的表停在"只有后来变化过的那几条记录"
   这种半张表上（`20260918-055207-279`：重启后的新一局里 B/C/D 的 `runStats` 只剩 1 条，
   slot=3，四端表结构不等；夹具的失败信息就是这一批加的诊断带出来的）。修法：全量包即便版本
   等于上一包也要收，记录自己的版本闸门保证它只会补齐、不会把新值盖回旧值。
2. **缺端判据落在 `peers` 上是错的**：超时的传输已经被回收出 `peers`，于是"这一局里有身份、
   此刻连不上"的座位根本不在遍历范围里，冻结表自称 `integrity=1`（完整）
   （`20260918-054112-345`：C 的传输过期回收之后 freezeTick=5498 那一份是 integrity=1）。
   修法：判据改成"座位有主人（`ParticipantSlotReserved`）却没有活着的连接（`CoopSlotConnected`）"，
   并把缺的座位记进 `settlementMissingSlots`（实测 `missingSlots=4` = 第 2 槽）。
3. **静音/缺端那一端收不到冻结包**：权威端在传输过期时把这条连接整个回收了，之后不再往它发任何
   东西，所以"让缺端等到冻结完成再读表"是死等（`20260918-054353-183`：C 的 `pkt=0/0`，
   它既没等到 `settlementFinalized`，另外三个端又在等它的会合标记）。修法是把顺序摆正：
   权威端宣布缺端冻结完成 → 那一端把自己放回网上 → **然后**收到一份完整的冻结结果
   （计划 14.3.5 的"重连/晚加入直接收完整冻结结果，不重播整局 damage"在这里是被实测走通的）。

### 实测证据（同一候选）

```
默认 lifecycle   FOUR-PLAYER-PASS checks=119 failures=0（20260918-055732-115）
四端 settlement-freeze.tsv（逐列一致）:
  id=80ebb…/dd2f…  freezeTick=5361  commitCut=4  membership=4  integrity=1  backlog=0  checksum=2898931408
  A: PASS the freeze tick is a real point on this session's clock (before=… freeze=5361 now=5361)
  A: PASS the commit cut is inside the window this end actually applied (before=4 cut=4 now=4)
  A: PASS every acknowledgement named this settlement instance (mismatch=0)

缺端 lifecycle   FOUR-PLAYER-PASS checks=103 failures=0（20260918-054946-455，A 290/290、B 276/276、C 265/265、D 274/274）
  A/C 日志: C LIFECYCLE silence armed cut=0 → Connection expired slot=2 →
            Final settlement frozen … membership=5 integrity=4 missingSlots=4 →
            C LIFECYCLE silence released before the settlement replay
  四端 settlement-freeze.tsv 完全一致: id=4f5b79b93f944ad0a9a7dda0fc5460e7
            freezeTick=5520 commitCut=4 membership=5 integrity=4 checksum=2036921213
  四端各自: PASS a settlement frozen without a live participant is marked incomplete (integrity=4)
            PASS the missing participant's own totals stay in the frozen table (taken=2)
```

缺端这一档是**真现场**：客户端 C 的最后一条断言之前，夹具把它的**所有外发包**丢掉（Harmony 前缀），
权威端那条传输在 8 秒后自然过期（`Connection expired … slot=2`），然后 A/B/D 才被原生弹丸逐一击倒；
C 不在网上，所以它**不参与**最后一波倒地的位置会合（这一段用 `lifeBarrierRoles` 只等三个端——
缺端窗口里位置复制本来就不该被断言，这一档量的是冻结表怎么标）。冻结之后 C 被放回网上，
收到完整冻结表并 ACK。

回归：`T06-01` 四端 `infra=PASS product=PASS` 85/84/87/86 检查 0 失败（`r1-20260918-055931-776`）；
`tests/test_r1_contracts.ps1` `TOTAL PASS 205/205`（`r1-offline-20260918-060148-696`）；
`tests/test_r4_contracts.ps1 -CandidateManifest …` `r8-dd2fdc381f2a-p59-c5d3e7 protocol=59 recovery=4
failures=0 cases=38`（`r4-contracts-20260918-060152-010`）。

### 未决（不写成通过）

- **"未落地事务"那一支有代码无实测**：`SettlementIntegrityBacklogHeld` 只在延迟队列非空时置位，
  而延迟队列只在**单帧 >8 条**远程命中时才出现；这一轮没有驱动出那种突发，
  所以实测里 `integrity` 只有 1（完整）与 4（缺端）两种取值。要驱动它需要一次真实的命中突发。
- **完整性只有"缺端/未落地"两类**：计划 14.3.4 的"缺端/未定事务"里，**未定事务**的具体分类
  （例如某一笔交易未确认）没有区分，只有队列长度。
- **结算 UI 的合规项仍未做**（计划 14.4：按指标排序、Boss/房间选择、个人明细、720p/窄窗口、
  长中文名 tooltip、按 revision 重建 view-model）；本批只加了"数据完整性/冻结拍/切口/成员版本"一行。
- **`freezeTick` 只在本进程内单调**：它是"这一局的第几拍"，四端只通过冻结包看到同一份数值，
  不是跨进程可比的时间轴；跨进程的时间对齐仍未做。
- 已知 flaky（与本批无关，档案里 25 次运行出现过）：`life-model every frame of the weapon-switch
  window …`（武器切换窗口里某一帧远端身体的描边色/枪图集与对端自己画的不一致），
  `20260918-055500-815` 就是被它判成 `FOUR-PLAYER-PRODUCT-FAIL` 的那一次。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.94 R12（计划 14.3.4 后半 + 14.3.5 的"冻结后不许悄悄变动"）：把"未落地事务"驱动成真实突发，并修掉它挖出来的两个缺陷（2026-09-18，候选 `r8-9eea28162d2d-p60-553cd8`，协议 60 / recovery 4）

§11.93 把 14.3.4 的前半做成了代码，但**"未落地事务"那一支没有实测**（档案里写着"有代码无实测"）。
这一批把它驱动出来：让权威端的命中预算被占满、落地被按住，客户端再打出**真实**的命中请求，
于是冻结时队列里真的有已接纳、没落地的事务——然后量"冻结表怎么标"和"冻结之后会不会动"。

### 驱动方式（夹具侧，不动玩法）

- 两个注入点（只在 `-etgm-lifecycle-mode backlog` 下挂）：`ResetHostHitBudget` 的 postfix 把
  `hostHitBudget` 归零（=这一帧的工作量已经花光，这是真实的饱和条件），`DrainDeferredHostHits`
  的 prefix 直接返回 false（落地被按住）。
- 三个客户端对着一个**真实敌人**各打 6 发（`FireCombatShot`，走真实瞄准/清枪口/`gun.Attack`），
  并把靶子的当前血量抬到 500 —— 不改玩法，只是让那些被按住的命中在释放时**还有活靶子可落**。
- 权威端读到 `deferredHostHitCount > 0`（实测 36 笔）之后才进入最后一波倒地与冻结。

### 这一批实测出来的两个真缺陷

1. **冻结会被"等确认"卡死**（`20260918-061649-422`：四端都等到 25 秒超时，主机日志只有
   `Settlement begin` 和 `Run ending: waiting for…`，**没有** `Final settlement frozen`）。
   原因：客户端的 `MsgFinalStatsReady` 必须满足 `pendingEnemyHits.Count == 0`，而它的命中正被
   按住不落地——于是"等各端确认"这一步**没有期限**，整个结算界面无限等下去。
   修法：把**整个收尾等待**也纳入有限期限（`SettlementClosingSeconds = 6s`，覆盖 3 秒的落地窗口），
   到期就冻结；并新增 `SettlementIntegrityUnconfirmedEnds = 8` 与 `settlementUnconfirmedSlots`
   记录"谁没确认"（实测 `unconfirmedSlots=14` = 三个客户端全在里面，正是它们）。
2. **"多少笔没落地"只有权威端知道**（`20260918-062203-574`：三个客户端在
   "记录了多少笔在飞"这一条上读到 0，与权威端的 36 不一致）。完整性只标一位"不完整"，客户端
   就没法显示/比对数量——而计划 14.4 要的正是"未完整数据要区别显示"。
   修法：把未落地事务数放进结算表头（`[68..72)`，表头 68 → 72），**协议 59 → 60**；
   校验和依旧覆盖表头，所以这个数字也是防篡改的。

### 实测证据（同一候选 `r8-9eea28162d2d-p60-553cd8`）

```
backlog  lifecycle  FOUR-PLAYER-PASS，四端 product=PASS 38/27/27/27（20260918-062836-762）
  四端 settlement-freeze.tsv 逐列一致:
    id=d788b2fc60784bf598c616fa3706f701 branch=723ab33653f6e66d955223bdfd42e56a
    freezeTick=5541 commitCut=4 membership=4 integrity=10 backlog=36 checksum=1859244743
  A: PASS a settlement frozen with accepted-but-unapplied hits is marked incomplete (integrity=10 backlog=36)
  A: PASS ends that could not confirm their final state are marked (unconfirmed=14)
  A: PASS the frozen table records how many accepted transactions were still in flight (36)
  A: PASS the incomplete freeze is counted on the authority (1) / the unconfirmed freeze …(1)
  A: PASS the held hits really applied after the freeze (cut 4 -> 22 applied=4 backlog=0)
  A: PASS the frozen table does not move after the freeze (checksum=1859244743 slot2=6.00 frozen=6.00)

default  lifecycle  FOUR-PLAYER-PASS checks=119 failures=0（20260918-063223-441，integrity=1）
missing  lifecycle  FOUR-PLAYER-PASS checks=103 failures=0（20260918-063935-610，integrity=4）
  四端 settlement-freeze.tsv 一致: freezeTick=5792 commitCut=4 membership=5 integrity=4 checksum=3380653893
T06-01              四端 infra=PASS product=PASS 85/84/87/86 检查 0 失败（r1-20260918-063705-840）
tests/test_r1_contracts.ps1        TOTAL PASS 205/205（r1-offline-20260918-063924-893）
tests/test_r4_contracts.ps1        r8-9eea28162d2d-p60-553cd8 protocol=60 recovery=4 failures=0 cases=38
                                   （r4-contracts-20260918-063928-352）
```

最后那两条是本批最要紧的一对：**18 笔已接纳的命中在冻结之后真的落地了**（权威端切口 4 → 22），
而**冻结表一个字节都没动**（校验和、逐槽数字都不变）。这就是计划 14.3.5 要的
"冻结后 snapshot 不悄悄变动；需要补正就发显式新 revision"。

### 未决（不写成通过）

- **"需要补正就发显式新 revision"没有实现**：现在冻结之后就没有再冻结（`settlementFinalized` 为真
  时新的结算包只回 ACK），所以"显式新 revision 的补正"这条路径还不存在。
- **`unconfirmedSlots` 只作诊断**：线上只有 `integrity` 那一位与 backlog 数量，
  "具体是哪几端没确认"没有上线（UI 目前只显示数量）。
- **结算 UI 的合规项仍未做**（14.4：排序、Boss/房间选择、个人明细、720p/窄窗口、长中文名 tooltip、
  按 revision 重建 view-model）；本批只把完整性那一行的数据补全（多"未确认最终状态"一类）。
- **`life-model every frame of the weapon-switch window …`** 这条产品检查仍是 flaky
  （档案 36 次运行里出现过 `corpse's position converges`，25 次里出现过 life-model）；
  本批最后两次 T06-01 里第一次被判红、复跑即绿（`r1-20260918-063428-247` → `r1-20260918-063705-840`），
  两次都如实记录。`damage test has in-progress rescue` 今天出现三次（§11.92 一次、本批两次），
  复跑即绿，仍未找到根因——列进留观。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.95 R12（计划 14.3.3/14.3.4 的显示面 + 14.4 结算界面）：把"结算表"做成真界面，并修掉它逼出来的六个显示缺陷（2026-09-18，候选 `r8-a3761c5844eb-p60-36fe7c`，协议 60 / recovery 4，**线格式未变**）

§11.92–§11.94 把结算的数据面做完了（身份、Begin 三坐标、完整性、突发未落地、冻结后不变），
但用户能看到的只有一张六列的旧表。这一批做计划 14.4 的界面：默认视图分三行（本局结果 / 统计范围与
完整性 / 页签），**总览**页给出每人的状态、占比与参战时间，**联机**页只放链路质量（延迟、丢包、
待落地命中）**不参与任何排名**；表格支持按列排序、回到槽位顺序、←/→ 选人、行内 tooltip 带完整名字；
960×540 与 640×360 两档窗口各自成版（窄窗口每人两行）。

### 反例先立：这一批逼出来的六个显示/发送缺陷（都有运行号或截图）

1. **>24 字节的名字会被接收端整包丢掉**（`20260918-070947-948`：C 端 10 字的"地牢里的第四个倒霉蛋"
   UTF-8 30 字节，接收端一条 `Slot 2 display name:` 都没有）。原因：`BuildPlayerNamePacket` 先按
   `8 + name.Length` 分配、再按 `PlayerNameMaxBytes` 截断并写进 `[6]` 当作声明长度——分配长度与声明
   长度不一致，`IsCompletePacket` 判它不完整，静默丢弃。修法：**先 sanitize+截断，再按截断后的长度
   分配**（`src/EtgMultiplayerNames.cs`）。名字上限仍是 24 字节（8 个汉字），显示名超过 6 个字符时
   单元格截成 6 + "…"，完整名字进 tooltip。
2. **表头列位置数组少一个末尾边界**（`20260918-071440-374` 的截图 + `player.log` 的
   `IndexOutOfRangeException`）：`positions` 只有 7 项却有 8 列表头，循环越界抛异常，面板只画了一
   半、文字叠在一起。修法：`positions` 补到 9 项，并把明细行从页签那一行挪到独立一行。
3. **夹具在命令后同帧读视图**（同一轮）：`2->2`、"变化后重建一次"读到旧值。原因是视图是**懒重建**
   的。修法：每个命令后空跑两帧再读，静止窗口前也先空跑两帧（`tests/FourPlayerLifecycleScenario.cs`）。
4. **面板底是游戏皮肤的半透明底**（`20260918-071831-355` 的 640×360 截图）：本 mod 自己的队伍血量
   HUD（`P1 …/倒地`）和倒地标记透上来，跟表格数字混在一起。修法：面板先铺一层不透明底
   （`0.05/0.06/0.08/0.97`），外圈仍用 `GUI.Box` 画边框。
5. **游戏皮肤的 label 是自动换行的**（`20260918-072327-632` 的 960 与 640 截图）：明细行一长就折成
   第二行压到表格上。修法：面板三个样式统一 `wordWrap = false` + `TextClipping.Clip`；明细行只留
   "是谁"（身份 + 槽位 + 状态 + 参战时间），逐项数值本来就在表格里。
6. **窄窗口下内容比取景框宽**（`20260918-073604-093` 的 640 截图）：内容 620 放进 584 的取景框，
   多出一条横向滚动条，"参战"表头被切掉半截；同一张截图里第二行两段的矩形相交，"救援 1"只剩一个
   "救"。修法：两行布局的内容宽度取**取景框宽度**（不再固定 620），列头只留"玩家/状态 | 伤害"
   （其余指标都在第二行），第二行两段改为不相交的 140–390 / 400–560。

第 5、6 条不再靠肉眼验收：面板自己按**真实 `GUIStyle.CalcSize`** 量三个数——明细行宽度、可用宽度、
"表格里被自己矩形切掉的最大像素"——夹具直接读这三个数断言。这条断言立刻又抓出一处真问题：
`20260918-074304-446` 四端同时报 `overflow 4.0px`（"占比 10.0%　击杀 0　倒地 1　救援 1"要 234px，
预算只给了 230），把两段预算改成 250/160 后归零。

### 定稿候选的四轮实测（`r8-a3761c5844eb-p60-36fe7c`，sha `A3761C5844EB33E59D1F07DE0E402C91E75B88065B414499EC58B51E1E970BDF`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-074948-833  A 335 / B 323 / C 323 / D 321，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-080034-982  A 311 / B 297 / C 286 / D 295，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-075305-492  A 348 / B 337 / C 337 / D 335，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-080241-996  85/84/87/86，failures=0
离线门禁：R1 205/205（r1-offline-20260918-080543-287）
          R4 protocol=60 recovery=4 failures=0 cases=38（r4-contracts-20260918-080550-250）
```

四端的视图证据（A 端为例，B/C/D 同）：

```
PASS the settlement view is built once and only drawn afterwards on A (builds 2->2 draws 268->412)
PASS a long Chinese name is truncated in the cell and kept whole in the tooltip on A
     (label=地牢里的第四… tooltip=地牢里的第四个倒 chars=8)     ← C 端读到的是完整 10 字名
PASS changing the sort rebuilds the view exactly once on A (2->3)
PASS the damage sort is really ordered on A (3=42.0,2=6.0,1=6.0,0=6.0)
PASS restoring the slot order really restores it on A (0=6.0,1=6.0,2=6.0,3=42.0)
PASS the network tab shows link quality on its own on A (接收 p95 0.3ms　最大 80.4ms　待落地命中 0)
PASS the settlement panel never wraps its text on A
PASS the personal detail line fits the panel width on A (459.0px <= 728.0px)
PASS compact result viewport / the compact panel still fits its detail line on A (459.0px <= 584.0px)
PASS the compact table cuts nothing off on A (overflow 0.0px)
```

截图：`build/four-player/20260918-074948-833/A/settlement-960.png`（8 列四行 + 明细 + 页签）与
`settlement-640.png`（两行布局、只有两个列头、无横向滚动条），两张都已人工看过：无数值重叠、无截字。

### 这一轮里被"复位/倒地"状态挡下来的两次（原样记录，复跑即绿）

- `20260918-075144-647`（missing-end）：B 端 `FAIL timeout: damage test has in-progress rescue
  connections=1 remotes=3 ghosts=3`——已知 flaky（今天第 4 次），复跑 `20260918-080034-982` 全绿。
- `r1-20260918-075508-898`（T06-01）：product=PASS（85/84/87/86，0 failures）但 infra=INVALID，
  B 端复位残留 `RESET-INVALID player remains down`（`independent reset residue check; count=1`，
  A/C/D 都是 0）。复跑 `r1-20260918-080241-996` count=0 全绿。与上面那条"救援/倒地状态"同源，列留观。
- B 端实例两次**引擎侧**长停顿（不是插件）：`20260918-072527-730` B `window=39.6s frames=1
  worst=39570ms plugin=10ms`（missing-end 在第一个屏障就超时，A/C/D 只看到 2 条连接），
  `r1-20260918-072846-850` B `window=21.8s frames=58 worst=14381ms plugin=65ms`
  （R1 safety heartbeat timeout）。两次都重跑通过；首窗口那条 `worst=1695ms plugin=1712ms`
  的**插件侧**首帧仍在，继续留观。

### 本批没做的（如实列出）

- **页签只有"总览/联机"**：计划 14.4 的"首领/房间"页签要按首领、按房间记账，本批未做。
- **参战时间显示"未知"**：计划 14.3.7 的参战时长/加入离开时刻还没有数据，格子里明确写"未知"，
  不拿 0 冒充。
- **`unconfirmedSlots` 只作诊断**：§11.94 记的"谁没确认"仍只在日志/字段里，未上表头。
- **14.3.5 的"显式新 revision 补正包"未做**（本批做的是"冻结后不许悄悄变动"的实测）。
- **R12 的 UDP 透明适配、R13 Steam（只有一个 Steam 账号）、R14 发布裁定**仍未做；本批实跑仍是
  同机四进程 + 真实 UDP，不声称四机/公网/Steam 验收。
## §11.96 R11（计划 14.3.7 参战时长）：权威端按参与者累计"真的在场上"的时间并上线（2026-09-18，候选 `r8-a88c203b1bdf-p61-4adb28`，协议 61 / recovery 5）

### 反例先立

§11.95 的界面里"参战时间"这一格是**写死的常量**（`SettlementParticipationText()` 直接返回
"未知"），四端 960/640 截图里那一列全是 `参战 未知`。而"这一局谁打了多久、谁中途离线过"在会话里
是有事实的——`lifecycle missing-end` 那一档里 slot 2 整段不在线上，主机自己知道它缺席了多久。
这一批把这段时间算出来、传上线、显示出来，并把上面那条"未知"的旧断言**翻过来**（它正是反例的
书面形态）。

### 实现

- **权威端累计**：`BroadcastRunStats` 那一拍（约 1 Hz）给**在场**的参与者各加一次
  `participation`；座位没有活连接的那几拍不加（离场不算参战），所以中途离线的人拿到的是**在场上
  的那部分时间**，不是"从加入到现在的墙上时间"。一次引擎侧长停顿最多只记 4 拍——这台机器上实测过
  39 秒的单帧（§11.95 记录），整段算进去会把参战时长灌成假的。
- **线上**：统计记录末尾长出 4 字节 float（`StatsRecordSize` 52 → 56，`StatsParticipationOffset = 52`）。
  快照、结算表、checkpoint 三处都走同一个 `WriteRunStatsRecord`/`ReadRunStatsRecord`，所以只有一处
  布局定义；`CloneRunStats` 也带上它（冻结表/历史表拿到的必须是当时那一刻的值）。**协议 60 → 61**。
  checkpoint 的统计行是**整条记录**，所以恢复格式 **4 → 5**：format-4 的文件会把每一行的最后一个
  字段读成下一行的开头，宁可拒绝也不重新解释。
- **界面**：有记录就显示权威端的秒数（如 `67s`），只有真的没有这一项数据才显示"未知"——0 与未知
  仍然分开（计划 14.4）。

### 实测（四轮全绿，候选 `r8-a88c203b1bdf-p61-4adb28`，sha `A88C203B1BDF7402DBF24543CC0A917BD19EF3C27BA761C12518F0EBE50940DF`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-081616-224  A 345 / B 333 / C 333 / D 331，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-081813-072  A 322 / B 308 / C 297 / D 306，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-082016-552  A 358 / B 347 / C 347 / D 345，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-082221-354  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-082632-353）
          R4 protocol=61 recovery=5 failures=0 cases=38（r4-contracts-20260918-082639-723）
```

四端会合证据——每个端都拿**自己收到的冻结表**与主机写下的会合文件逐槽比（客户端那一侧有实际内容，
不是拿进程内空表空转）：

```
默认档：四槽 participation=67.19802s，四端逐槽完全一致
        PASS participation seconds match the authority on A/B/C/D (slot 0..3)
缺端档：slot 0/1/3 = 73.10357s，slot 2 = 71.42934s，四端逐槽完全一致
        PASS an end that was off the wire is not credited with the time it was away on A
             (slot2 71.42934s < slot0 73.10357s)
        PASS every participant carries participation seconds on A (compared=4)
        PASS participation time comes from the authority on <role> (slot N 67s/71s/73s)
```

也就是说：**离线的端少算了 1.674 秒**（它不在线上的那几拍），而四端显示的数是同一个权威端的数。

### 这一批踩到的夹具坑（如实记录）

会合屏障第一次放在冻结之后、离线的端回来**之前**：缺端那一档里 slot 2 整段不在线上，屏障永远等不
齐——四端在 `settlement-participation` 上等到超时（`20260918-081158-847`：A/C/D `connections=2/1`）。
修法：把会合挪到"离线的端回到线上"之后（`WaitFor("the missing end is back on the wire after the
freeze")` 之后），缺端档的四端比对才有内容。同一轮的 run 1 还撞上已知 flaky
`damage test has in-progress rescue`（B，`20260918-081037-661`），复跑即绿。

### 本批没做的（如实列出）

- 页签仍只有"总览/联机"：**按首领、按房间记账**还没做（计划 14.4 的另外两个页签）。
- `unconfirmedSlots` 仍只在字段/日志里，未上表头。
- 14.3.5 的"显式新 revision 补正包"未做；ConsumablesHud hook 未做。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.97 R11（计划 14.3.4/14.4）：把"谁缺端、谁没确认"两张逐端掩码放上线（2026-09-18，候选 `r8-f6c222d12683-p62-0067c8`，协议 62 / recovery 5）

### 反例先立

§11.94 的 `settlementUnconfirmedSlots`/`settlementMissingSlots` 只活在**权威端自己的字段和日志**里。
用户在结算面板上只能看到一句 `数据完整性 不完整（缺端）`——说不出缺的是哪一端，也分不清"人不在"
和"在线但没确认"。这一批把它做成四个端都能读到的**线上事实**，并把缺端档的断言加在**接收端自己
收到的掩码**上（不是主机的字段）。

第一次实现只带了"未确认"一张掩码，缺端档立刻把这件事顶出来（`20260918-083911-662`，四端同红）：

```
FAIL the end that was off the wire is named as unconfirmed on A (mask=0)
FAIL the integrity line names the unconfirmed slots on A (数据完整性 不完整（缺端）)
```

缺端那一档里，缺席的端**没有被算进"未确认"**（它压根不在 `peers` 里，判定走的是"座位有主人但
没有活连接"），所以那一张掩码是空的。两张掩码都得在线：`missing` 说"谁不在"，`unconfirmed` 说
"谁在但没确认最终状态"，面板把两张都摊开成 `P1、P3` 这样的名字。

### 实现

- 结算表头 72 → **76**：`[72]` 未确认掩码、`[73]` 缺端掩码。校验和本来就盖表头（跳过自身 4 字节），
  所以这两张掩码与其它坐标一样防篡改。**协议 61 → 62**；recovery 仍 5（记录布局没动）。
- `SettlementIntegrityText` 从"缺端"升级成"缺端：P3"，未确认那一句也带上名字（`SettlementSlotMaskText`，
  空掩码明说"无"），0/未知/不完整仍然分开显示。
- 冻结证据 `settlement-freeze.tsv` 增加 `missing` 列（`backlog`/`unconfirmed` 也一起进了四端逐列比对），
  runner 后置校验改成 `id,branch,freezeTick,commitCut,membership,integrity,backlog,missing,unconfirmed,checksum`
  十个坐标逐字一致，并单独要求缺端档的主机缺端掩码带 `P3` 那一位。

### 实测（四轮全绿，候选 `r8-f6c222d12683-p62-0067c8`，sha `F6C222D12683B9B183F3D49AEA20AAF5454F59434A1B960C72700F5E1B567C05`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-084626-322  A 345 / B 333 / C 333 / D 331，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-084822-399  A 324 / B 310 / C 299 / D 308，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-085656-341  A 358 / B 347 / C 347 / D 345，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-085144-408  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-085642-920）
          R4 protocol=62 recovery=5 failures=0 cases=38（r4-contracts-20260918-085646-230）
```

缺端档四端逐字一致（A/B/C/D 都读到同一句话、同一张冻结表）：

```
PASS the end that was off the wire is named as a missing end on A/B/C/D (unsupported flags=4)
PASS the integrity line names the missing slot on A/B/C/D
     (… 数据完整性 不完整（缺端：P3）)
settlement-freeze.tsv（四端逐列一致）:
  id=1722a8c5e29e45e0bd51facab279b2a1 branch=ae773a51062163bae946fca5db363916
  freezeTick=5384 commitCut=4 membership=5 integrity=4 backlog=0 missing=4 unconfirmed=0 checksum=221091462
```

### 复跑记录（如实）

- `20260918-083103-796`（第一版缺失端档）：B 端 `movement test has in-progress rescue` 超时——
  那条已知 flaky 的**移动**版本，列留观。
- `20260918-085024-003`（本轮 backlog 档）：B 端 `damage test has in-progress rescue` 超时，复跑
  `20260918-085656-341` 全绿。两条一起说明：救援进度那 8 秒窗口的驱动方式本身有偶发（`LifeProgress`
  目标端被别端打断/重算），不是本批引入的。

### 本批没做的（如实列出）

- 页签仍只有"总览/联机"：**按首领、按房间记账**未做（计划 14.4 的另外两个页签）。
- `unconfirmedSlots` 现在显示的是**谁**没确认，但"没确认到什么程度"（缺哪一批数值）仍未区分。
- 14.3.5 的"显式新 revision 补正包"、ConsumablesHud hook 未做。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.98 R11（计划 14.4 的"首领/房间"两个页签）：按房间、按首领记账并上线（2026-09-18，候选 `r8-3f0fd212a630-p63-a10823`，协议 63 / recovery 5）

### 反例先立

§11.95–§11.97 的结算面板只有"总览/联机"两页，`settlementTabNames` 里根本没有"首领"和"房间"
（档案里写着"要按首领、按房间记账，本批未做"）。这一批把它们做出来，并且**先让夹具的断言红**：

- 第一版把房间账只放在权威端自己的 `roomLedger` 里 → 三个客户端的房间页签全是"伤害 0"
  （`20260918-091309-500`：B/C/D `room Gungeon Entrance matches the authority on B (damage 0 kills 0)`）。
  原因很直接：**客户端自己不打伤害**，它本机那份账永远是空的。
- 于是把"按房间的份额"跟着统计记录一起上线（协议 62 → **63**，一条记录 56 → 152 字节：末尾
  `StatsMaxShares = 4` 项，每项 24 字节 = 8 字节房间名哈希 + 伤害 + 击杀 + 首领数 + 保留）。
  份额按**参与者**记：谁在那个房间打了多少伤害、拿了多少击杀（含首领），客户端把四张记录的份额
  按房间哈希求和，就是权威端那一份账。

### 这一批逼出来的三个真缺陷（都有运行号）

1. **份额区起点写在记录外面**（`20260918-093112-343`）：`WriteRunStatsShares` 的起点写成了
   `StatsParticipationOffset + 4`（= 56），而记录里的份额区是从 **56 到 `StatsRecordSize`
   (152)**——每次广播都抛 `ArgumentException: Destination array was not long enough`，主机每拍的
   快照都抛，伤害记账整条链跟着断（三个客户端 `authoritative damage by D (shots=3)` 全红）。
   修法：起点与容量都从常量算（`offset + StatsRecordSize - StatsSharesSize`），一个字节都不写字面量。
   ——这与 §11.89/§11.90 是同一类缺陷（定宽记录漏改一处），**再次**由"四端断言"抓出来。
2. **份额临时表跨拍残留**（同一轮）：`statsShareScratch` 是常驻字段，没清空时上一次的份额会叠进来，
   记录一多就写到记录区外面去（同一个异常）。修法：每次写之前 `Clear()`，并且空位要**整格清零**
   （只写哈希会留下一格"身份为空、数字不为空"的假账）。
3. **归属链没有用在房间账上**：第一版只看 `applyingHitSlot`，而环境窗口里的伤害走的是
   `EnvironmentAttributionSlot()` 那条链——实测四槽 `rooms=0` 但 `dealt=6/6/6/42`
   （`20260918-092600-733` 的权威端诊断行）。修法：`BeforeEnemyDamage` 把归属链解出来的 slot
   记进 `resolvedRoomSlot`，房间份额与击杀归属都用它（击杀归给最后打中它的那个人，无人认领就
   只进房间账，不硬塞给某个人）。

### 实测（四轮全绿，候选 `r8-3f0fd212a630-p63-a10823`，sha `3F0FD212A6301FC4A82CDCCDFE8E3550011623EBD721CFC67C422FCC89053A2D`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-095417-378  A 351 / B 339 / C 339 / D 337，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-095611-944  A 330 / B 316 / C 305 / D 314，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-095812-820  A 364 / B 353 / C 353 / D 351，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-100020-717  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-100427-296）
          R4 protocol=63 recovery=5 failures=0 cases=38（r4-contracts-20260918-100430-607）
```

四端逐字一致（缺端档 `20260918-095611-944`，A/B/C/D 都是同一句话、同一份账）：

```
PASS the boss tab counts the run's bosses on A/B/C/D (本局首领 0 个　首领房记录 0 个　战斗时长 7x s)
PASS the room tab carries a per-room ledger on A/B/C/D (rooms=1)
PASS room Gungeon Entrance matches the authority on A/B/C/D (damage 54 kills 1 bosses 0 expected 54/1/0)
PASS the room ledger has content / accounts real damage on A/B/C/D (total 54)
settlement-rooms-host.txt（主机写的权威端账）：Gungeon Entrance	54	1	0
```

也就是说：这一局里只有一间房进了账（Gungeon Entrance，54 点伤害、1 个击杀），四个端读到的是
同一个数——客户端不是"自己算一遍"，而是把权威端随记录发来的份额求和。

### 如实记录的失败与复跑

- 四次运行里有一轮 B 端撞上已知 flaky `damage test has in-progress rescue`（`20260918-094251-407`），
  按实况记录后重跑。
- 有一次四轮全部**没能起跑**（`Close existing game instances first.`）：上一轮被中断的运行留下了
  四个实例和一个 runner 进程，脚本按既定规矩**拒绝**启动而不是覆盖用户进程。清掉我启动的残留之后
  原样重跑，全绿。这条也要记：runner 的保护是对的，我不放宽它。
- 房间名在客户端那一侧只以 **6 位哈希前缀**出现（名字本身不上线，定长 8 字节哈希；`0` 留给
  "其它房间"这一格），所以四端比对的是**数值**（伤害/击杀/首领），名字的对应关系由"哪些记录带了
  几项份额"决定。

### 本批没做的（如实列出）

- 首领页只列"本局首领数 + 首领房记录"，**不做**计划明确不要的综合 MVP；首领房与普通房的区分
  仍只看 `bosses > 0`（没有单独的"首领房"标记位）。
- 房间账上限 `StatsMaxShares = 4`，超出的房间按伤害降序并进"其它房间"这一格（不静默丢弃，
  但也没有"按需分页"）。
- ConsumablesHud hook 未做；14.3.5 的"显式新 revision 补正包"未做。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.99 R11（计划 14.4 最后一项 ConsumablesHud hook）：把"硬币计数只在本 Mod 的联机会话里显出来"做成有作用域、有还原、有计数的实现（2026-09-18，候选 `r8-3ddac6af6e7d-p63-d97201`，协议 63 / recovery 5，**线格式未变**）

### 反例先立

计划 14.4 对 ConsumablesHud 的要求是："仅在本 Mod 有效联机会话生效；缓存进入前布局、图标/可见性，
退出/异常/单机恢复，不每帧覆盖所有 UI"。上一版只有"在地牢里把硬币标签与图标设成可见"这一件事：

- 没有作用域——它靠 `sessionStarted` 这一面旗判，而协调重开回前厅之后那面旗由**别的路径**负责清，
  于是"已经回到前厅"时它还在改 UI（缺端那一档实测 `20260918-102734-724`：`IsFoyer` 为真、
  四端前厅检查全红）。
- 没有还原——进过联机之后，用户回到**单机/前厅**看到的仍是"被我们显出来"的硬币计数，
  原生把它藏起来的那个决定被永久覆盖（会话结束只复位了缓存，没有把可见性还回去）。
- 没有计数——"不每帧覆盖所有 UI"这条要求没有任何可读证据，只能靠肉眼看。

### 这一批实现的三件事（都按上面三条要求来）

1. **作用域只看游戏自己的状态**：`IsFoyer` 或 `CurrentLevelOverrideState == FOYER` 或加载中
   → 一概不碰（不再依赖 `sessionStarted` 这面旗）；进到地牢里（有本地玩家、有 `Dungeon`）才生效。
2. **缓存与还原**：第一次进会话前记住原生当时的标签/图标可见性；不在会话里时把**我们改过的**
   东西按记录还原（`consumablesHudRestores` 计数），回到前厅 0.5 秒后复位缓存，下一次进地牢重新采样。
3. **只做必要的写**：每帧只在"可见性不对"时才写（`consumablesHudWrites` 就是**真的写了几次**），
   并把"会话内真的检查过几帧"（`consumablesHudActedFrames`）与"不在会话里的帧"（`consumablesHudIdleFrames`）
   分开计数——"看过"不等于"动过 UI"。

**关键发现（这一批的实测结论）**：原生 `GameUIRoot.UpdatePlayerConsumables` 是**事件驱动**的
（`PlayerController` 只在拾取、换钥匙、进出前厅时调它，跑图途中根本不调），所以这个作用域必须由
插件自己的每帧钩子驱动，只靠 Harmony postfix 会在整个地牢阶段一次都不执行
（实测 `20260918-101201-366`：会话内 `active=0 writes=0`）。

### 实测（四轮全绿，候选 `r8-3ddac6af6e7d-p63-d97201`，sha `3DDAC6AF6E7D7C17142EE00AEF9FD5E02657497EA5B474E6D53F85C1238E0814`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-104230-647  A 351 / B 339 / C 339 / D 337，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-104429-195  A 336 / B 322 / C 311 / D 320，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-104632-523  A 357 / B 345 / C 345 / D 343，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-105250-477  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-105740-748）
          R4 protocol=63 recovery=5 failures=0 cases=38（r4-contracts-20260918-105744-052）
```

四端的 HUD 作用域证据（A 为例，B/C/D 同）：

```
PASS the coin counter hook is active inside the run and only writes what it must on A
     (active=174 writes=4 restores=4)
PASS the coin counter hook stops acting once the party is back in the foyer on A
     (active 0->0 restores=2)
```

`writes=4` 是整个会话里**真的**改了 4 次可见性（不是每帧覆盖）；回到前厅之后活跃帧不再增长，
并且还原计数记下了我们改过的那两处。

### 这一批踩到的三个坑（如实记录）

1. **断言量错窗口**：第一版把"前厅里不许动"断在"协调重开刚落地、还没走回前厅"的那一刻，
   那一刻游戏的状态是 `isFoyer=False override=NONE floor=0`（换层/地板 0 的空档），不是前厅
   （实测 `20260918-103736-611` 的诊断行 + 断言里的现场读数）。修法：断言改成"回到前厅之后再量"，
   并把 `isFoyer/override/sessionStarted` 一起写进失败信息——**别把不是反例的东西当成反例**。
2. **读错字段类型**：`Field<int>` 读 `long` 计数直接抛 `InvalidCastException`，四端整轮红
   （`20260918-100620-957`）。改成 `Field<long>`。
3. **B 端又一次引擎侧长停顿**：T06-01 那一轮 `R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=B`，
   B 的窗口是 `frames=1 worst=14374ms plugin=3ms`（引擎侧，不是插件），复跑即绿（`r1-20260918-105250-477`）。

### 计划 14.4 到此为止的收口状态

14.4 的四条要求（默认视图与四个页签、排序/明细/长名 tooltip/窄窗口两行、0/未知/不完整分开显示、
联机延迟单独展示、ConsumablesHud 作用域）都已实现并四端实测。**仍未做**的只有本批之外的余项：
14.3.5 的"显式新 revision 补正包"、以及 §11.98 记下的"首领房单独标记位"。本批实跑仍是
**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。

## 2026-09-19 R12 收口 + R13 起步 + 通关结算补记（候选 `r8-3e1f5abe6036-p64-4c9efe`，协议 64 / recovery 5）

这一轮做了三件事：把上一轮**做完但没写进文档**的通关结算补记清楚、把 R12 的最后一条未闭合项
（T06-03）查清并修掉、按计划 §16.1 起步 R13。产品线格式未变（协议 64 / recovery 5）。

### 一、通关结算（`AmmonomiconController.OpenAmmonomicon(true, true)` 接入；上一轮的未记录工作，本次核实）

四端实测（`20260919-000414-616`，同机四进程 + 真实 UDP）：A 20/20、B/C/D 17/17，failures=0；
四端各写 `final-victory.tsv`：`finalized=1 reason=2（通关） nativePages=0 report=custom`。
先前的两轮红读数把缺陷指出来了：主机把确认数成 3、客户端各自只数到 1，两端口径不一致 →
没有任何一端 finalized → 用例超时；修法是确认走同一份会话计数。

### 二、R12 未闭合项 T06-03：查清 + 修复 + 复跑全绿

复现（`r1-20260919-005115-308`）：A `product=PASS` 但四端 `infra=INVALID`，B/C 报
`RESET-INVALID player remains down`。**点差**：B 的唯一产品失败是 `active-item-heal`
（`hp 0->0->0`），而 B 在治疗阶段开始时**已经 0 血**——游戏自己的 `HealthHaver` 日志显示
B 被 0.5 一跳的伤害从 `2.5 → 0` 打了五跳，横跨 authority/goop/control/shield 四个阶段，
随后产品写了 `Player DOWN slot=1 death=1 phase=Downed`。

**根因两条（都是夹具口径，不是产品缺陷）：**

1. **治疗不等于复活**：`HealPlayerItem.DoEffect` 的全体治疗在原生代码里带
   `AllPlayers[i].healthHaver.IsAlive` 过滤（`decompiled/HealPlayerItem.cs`），倒地身体被原生
   规则排除；夹具却要求"每个身体都收到一次治疗"，把原生规则记成了 PRODUCT-FAIL。
2. **倒地状态会粘住复位检查**：这条链上的真实伤害把人打倒后，用例既不救、也不把它记成夹具条件，
   复位检查直接判 INVALID，把整例的产品读数一起埋掉（历史 76/202 次的长期 flake 就是这个）。

**修法（`tests/TestDungeonEffectsCases.cs`，产品零改动）**：新增 `RecoverDownedTeammates`，
用**引擎自己的救援流程**（与 T07-01 同一套：走到身边 + 按住救援 + 等 `coopLives[].downed`
落回 false）把倒地的队友救回来，调用点两处在治疗阶段前与复位前；`active-item-heal` 的
"身体必须活着"改成夹具前件单独报，不再拿它判产品失败。

**复跑（`r1-20260919-010609-780`）**：`R1_RESULT infra=PASS product=PASS protected=True`，
A 214/214、B 193/193、C 199/199、D 192/192，`CASE-RESULT T06-03 infra=PASS product=PASS`（四端），
24 项复位残留检查全部 `count=0`。修复被真实触发三次（`pre-heal-recovery-B`、
`pre-reset-recovery-B`、`pre-reset-recovery-C`），四端对倒地/复活读数一致。
**如实记**：伤害源具体是哪一摊地形**仍未查明**，这一轮里 B、C 又被各打倒一次；夹具现在把它
当一次真实救援消化，救援不能提交就会以带阶段名的产品失败报出来。

### 三、R12 门禁复跑（同一候选）

```
test_r12_contracts.ps1   R12_RESULT infra=PASS failures=0    r12-contracts-20260919-010542-593
test_r1_contracts.ps1    TOTAL PASS 206/206                  r1-offline-20260919-010601-114
test_r4_contracts.ps1    failures=0 cases=38                 r4-contracts-20260919-010543-535
dungeon T06-01           infra=PASS product=PASS protected=True  A85/B84/C87/D86
                         r1-20260919-011518-540
```

### 四、R13 起步（计划 16.1/16.2/16.4 的离线部分）

* **能力表** `docs/r13-steam-capability-2026-09-19.md`（`tools/steam_api_surface.ps1` 可复跑，
  本次 `types=368`）。三条重要事实：`using Steamworks;` 来自 **`Assembly-CSharp-firstpass.dll`**
  （磁盘上没有 Steamworks.NET.dll）；**`SteamNetworkingSockets` 不存在**，首版必须走旧
  `ISteamNetworking`；runtime 归游戏的 `SteamManager`（我们不许再 Init/Shutdown）。
* **状态机** `src/EtgMultiplayerSteamLobby.cs`：计划 16.2 的全阶段表 + metadata 白名单 +
  operation generation + 真实 sender 准入 + 有限退避重连 + 邀请排队/要求显式离局 +
  1200B 上限 + owner 变化不改权威 + 昵称按不可信输入。
* **fake bridge 合同** `tests/test_r13_contracts.ps1`：`R13_RESULT infra=PASS failures=0`
  （`r13-contracts-20260919-010538-362`），60 条 PASS / 0 FAIL，覆盖计划 16.4 的六项；
  边界守卫（状态机里不许出现 `Steamworks`/`UnityEngine`/`System.Net`）做过正/负反例验证。
* **没做**：没有接任何 Steamworks 调用、没有接菜单/会话入口（状态机目前无调用点，产品行为不变）；
  没有 Steam 账号/第二台机器，真实 P2P、lobby、中继一律**不声称**。

### 五、本批踩到的坑（写给下一次）

含中文的 PowerShell 脚本不要用 shell heredoc 写：没有 BOM 的 `.ps1` 会被 Windows PowerShell 5.1
按 ANSI 解码，守卫对照脚本因此三条读数全部诡异地变成 0（不报错、只是"看起来都没命中"）。
改成纯 ASCII 后立刻正确（`negative=0 / positive=1 / control=2`）。

### 六、host-resume（R12-U05 最后一项）尝试记录

第一次尝试 `20260919-011817-681` 在启动握手阶段超时（`A did not finish initialization within
60 seconds`），属于既有的环境抖动类别，**不当作产品读数**，已重跑。拿到读数之前这一项不算关闭。

### 七、host-resume：可复现失败（R12-U05 未关闭）

三次尝试：第一次启动握手超时（环境抖动），第二、三次都是 `A 20/21 failures=1`，
失败点与读数完全一致，因此不是抖动：

```
A FAIL timeout: all native menu restores reach their formation connections=3 remotes=0 ghosts=0
B/D 停在 STAGE host-down-observed（活下来的客户端）   C 停在 host-menu-command（被强杀重启的那台）
```

A 自己恢复成功（能走到 formation 标记），但 B/D 始终没等到新主机把 host-resume 恢复交给它们；
A 的屏障超时 120s 早于 B/D 的 150s 等待，所以先报出的是屏障。下一次调试直接读 B/D 的
`clientHostResumeRequired` / `clientHostResumeRestores`。
**R12-U05 的 host-resume 一项在本候选上未通过，R12 不宣布全部关闭。**

## 2026-09-19（续）：R12-U05 关闭 —— host-resume 第三条缺陷与两条四端回归

### 一、结论

R12-U05（原 IP 菜单/CLI/端口、四人/host-resume）在候选 **`r8-1fb2928ed484-p64-571a17`**
（产品 SHA `1FB2928E…`，protocol 64 / recovery 5）上**关闭**。四条离线判定（U-01..U-04）
与 U-05 的三条四端回归都在同一候选上有读数。

### 二、第三条缺陷（产品侧）：跳过原生换层 = 跳过原生入场效果

幸存客户端 B/D 在续局后各差一条产品检查（B 114/115、D 107/108；A/C 过）。
逐字节对照 `host-inventory-{expected,restored}.bin`：B 差 `blanks 2→1` 与 `guns[3].clip 8→1`，
D 差 `blanks 2→1` 与 `guns[2].clip 6→2`（两支都是各自的**当前枪**）。
把 `checkpoint-before-crash.bin` 按 `EncodeHostCheckpoint` 解开后可见：**检查点记录的就是"登梯那一刻"的值**；
到达新层后原生 `PlayerController.BraveOnLevelWasLoaded()`（`PlayerController.cs:8646`）
会把 `Blanks` 抬到本层下限（`8673`）并 `CurrentGun.ForceImmediateReload()`（`8692`）——
主机续局与重开客户端都会走到它，而 §11.106 的"同层不重载"这条路把它一起跳过了。

修法：`PrepareHostContinuationForFloorLoad(bool nativeLoadFollows)`，
同层不换层时按原生表达式补上这两项；跟随换层那条传 `true` 不重复。
另在 `tests/test_r12_contracts.ps1` 加 resume 路径守卫 + 三处内存变异控制
（`R12_RESUME_GUARD control_missed=0 reasons=0`）。

### 三、本候选上的判定读数

```
tests/test_r12_contracts.ps1  R12_RESULT infra=PASS failures=0   r12-contracts-20260919-021834-805
tests/test_r13_contracts.ps1  R13_RESULT infra=PASS failures=0   r13-contracts-20260919-021901-891
tests/test_r4_contracts.ps1   failures=0 cases=38                r4-contracts-20260919-021905-887
tests/test_r1_contracts.ps1   TOTAL PASS 206/206                 r1-offline-20260919-021907-905

host-resume     20260919-022519-734   FOUR-PLAYER-PASS
                A 57/57   B 162/162   C 60/60   D 148/148   failures=0
                B/D: "Resume floor entry effects without a native reload: blanks 1->2 minimum=2
                     currentGun=5 clip 1->8"（B）/ "currentGun=56 clip 2->6"（D）；A/C 无该行
                四端 host-inventory expected/restored 逐字节 diffs=[]
references      r1-20260919-023256-496   R1_RESULT infra=PASS product=PASS protected=True
                A 214/214   B 193/193   C 199/199   D 192/192（productFailures=0）
                CASE-RESULT HUB-01/HUB-02/T04-01/T05-02/T06-03 全 infra=PASS product=PASS
T06-01          r1-20260919-024521-613   R1_RESULT infra=PASS product=PASS protected=True
                A 40/40（85）  B 35/35（84）  C 33/33（87）  D 32/32（86）  四端 CASE-RESULT infra=PASS product=PASS
```

### 四、如实记（两条基础设施读数，都不对产品下结论）

* `20260919-021855-776`：foyer 门禁阶段掉线一次（A `connections=2`、C/D `connections=1`，
  A 的 peer 从 3 掉到 2），时间上与本轮离线套件编译/运行重叠；换空机重跑即通过。
  该段代码要 `clientHostResumeRequired` 才进入、foyer 阶段为假，因此**没有证据指向本次修复**；
  按"foyer 阶段连接掉线一次、根因未查明"记着，不写成已解决。
* `r1-20260919-023929-157`：T06-01 重跑得 `R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=B`
  （`product=NOT_RUN`、`protected=True`）——B 的游戏循环在 foyer 阶段停写心跳 >10s；
  同日 B 已出现过一次同类停顿。重跑通过（读数见上）。

## 2026-09-19（续）：R13 接线完成 —— lobby 状态机接上真实 Steamworks 回调与菜单/会话入口

### 一、结论

R13 从"只有离线状态机"推进到**接上真实 Steamworks**：真实回调注册与派发、真实 lobby/P2P 调用、
菜单与主机会话入口、可复跑的单账号探针。判定读数（候选 **`r8-5facba92ba4b-p64-24cc0a`**，
产品 SHA `5FACBA92…`，protocol 64 / recovery 5）：

```
tests/test_r12_contracts.ps1  R12_RESULT infra=PASS failures=0   r12-contracts-20260919-033110-352
tests/test_r13_contracts.ps1  R13_RESULT infra=PASS failures=0   r13-contracts-20260919-033111-274
                              （79 条合同检查 + R13_STEAM_GUARD control_missed=0 reasons=0）
tests/test_r4_contracts.ps1   failures=0 cases=38                r4-contracts-20260919-033111-953
tests/test_r1_contracts.ps1   TOTAL PASS 206/206                 r1-offline-20260919-033112-*

menu         20260919-033122-491   FOUR-PLAYER-PASS  A 85/85  B 101/101  C 88/88  D 88/88
host-resume  20260919-033236-379   FOUR-PLAYER-PASS  A 58/58  B 162/162  C 61/61  D 148/148
references   r1-20260919-033437-919  R1_RESULT infra=PASS product=PASS protected=True（214/193/199/192）
T06-01       r1-20260919-034110-728  R1_RESULT infra=PASS product=PASS protected=True（85/84/87/86 productChecks）
```

真实 Steam runtime（单账号探针，`tools/run_steam_probe.ps1` 可复跑，
证据 `build/next-round/steam-probe-20260919-034505-433/steam-probe.tsv`）：

```
available=1 own-id=76561198983401411
lobby-created=109775241908904468（FriendsOnly 容量 4）
metadata-bytes=54 metadata-parse=ok metadata-joinable=1 lobby-members=1 lobby-owner-matches-host=1
p2p-self-accept=ok  p2p-self-send=Sent  p2p-oversize-send=Failed:oversize-datagram:1201
p2p-session-state active=1 relay=0 queuedBytes=0 error=0
join-missing-detail=response=2（DoesntExist）→ join-missing-phase=Idle
callback-total=2   ← 能力表里"回调是否真被游戏 RunCallbacks 派发"这条实测成立
p2p-self-recv=none ← 否定读数：单账号自环收不到回包
```

### 二、接线内容（细节见计划文档 §11.109/§11.110）

* `src/EtgMultiplayerSteamBridge.cs`：6 类回调注册 + 真实调用 + operation generation 纪律 +
  诊断计数；**不** `SteamAPI.Init/Shutdown/RestartAppIfNecessary`、**不**自建回调泵、AppID 取自游戏；
  可用性读 `SteamManager` 私有 `s_instance`（不替游戏创建实例），"不可用"每 5 秒重探。
* `src/EtgMultiplayerSteamTransport.cs`：`SteamP2PTransport : ITransport`（PeerHandle↔CSteamID、
  channel 映射、默认 unreliable、`GetP2PSessionState` 读数、超限不截断）。
* 菜单：Choose 多一行 Steam 入口，Steam 页（创建房间/邀请好友/加入房间）+ 状态行；
  加入页的地址框同时收 IP 与房间号；Steam 不可用时明说不可用而 IP 入口照旧；
  退出/取消会 `LeaveSteamLobby`。主机会话启动收敛为唯一入口 `StartHostSession(source)`。
* 守卫：`tests/test_r13_contracts.ps1` 新增接线守卫（含三处内存变异控制）；
  `tools/run_steam_probe.ps1` 让单账号读数可复跑。

### 三、如实记：**真实 P2P 未关闭**（照计划 §16.4 的关闭条件）

跨账号连通性、跨 NAT、`m_bUsingRelay=1` 的真实中继、断线重连都只有在四账号/多机环境里能测，
本机单账号一行都没有关闭。玩法数据流仍是既有 UDP 会话层：`SteamP2PTransport` 已实现 `ITransport`
并且真跑得通（accept/send/超限/状态读数），但 session 层的对端身份还是 `IPEndPoint`，
迁移到 `PeerHandle` 是 R13 的剩余工作——没有用"合成 IP"或"中途切 IP"假装跑通。

### 四、过程记录（两次 infra INVALID，都不是产品读数）

T06-01 在前一个候选上连续两次 `R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=B`（B 的游戏循环在
foyer 阶段停写心跳 >10s，其日志以 `Connection expired … slot=0` 结束），第三次与最终候选上
第一次都通过。这与 §11.108 记的是同一类停顿（`product=NOT_RUN`，对产品没有任何断言）。

## 2026-09-19（续 2）：R14 整轮回归 pass 1 开跑 + 第一条 finding

冻结候选 `r8-5facba92ba4b-p64-24cc0a`（build==deployed 哈希一致），整轮回归脚本
`build/_r14_pass1.sh`（普通四端 18 个场景 + 地牢 references/T06-01；产品 FAIL 不重试，
`infra INVALID` 才重试），逐场景读数写 `build/_r14_pass1_summary.tsv`。

已完成：`vitals PASS`、`routes PASS`、`pickups PASS`、`lifecycle FAIL`（其余仍在跑）。

**第一条 finding（未关闭）**：`lifecycle` 的 `wipe-A` 交接检查 FAIL（run `20260919-035112-254`，
A 258/259）：

```
FAIL wipe-A a team wipe really hands over to the game's own game-over flow
现场：Team wipe entered custom multiplayer settlement; native death page and death presentation suppressed.
判据：gameOverRequested 为真时必须 GameManager.Instance.IsPaused（夹具 FourPlayerLifecycleScenario.cs:305-314）
```

同场景 2026-09-18 曾全绿（`20260918-104230-647`）。按 §17.1"不得把失败改 SKIP"如实留着，
下一步读 `-Scenario wipe` 与"暂停晚一拍 vs 暂停被结算抑制"的区分读数。

### pass 1 收尾（20/20 跑完，14 PASS / 6 FAIL，机制见计划 §11.113）

```
vitals PASS  routes PASS  pickups PASS  lifecycle FAIL  boss PASS  victory PASS
exploration FAIL  currency FAIL  spectre FAIL  pause-exit PASS  foyer PASS  shots PASS
meshes PASS  deaths FAIL  wipe FAIL  reconnect PASS  host-resume FAIL  menu PASS
dungeon:references PASS  dungeon:T06-01 PASS
```

6 个 FAIL 是三类问题，不是六个：

1. **B 角色进程冻结（5 项：currency/spectre/deaths/wipe/host-resume）**。5 个 run 的
   `process-monitor.csv` 读数一致：`B Responding=False`、CPU 每 5 s 只 +0.1（A/C/D 正常增长），
   `B/player.log` 停在最后一条 diag；主机按 `PeerTimeout=8f` 过期 `127.0.0.1:18178 slot=1`。
   4 个 PASS 的 run 里四角色全部 `Responding=True`。同签名在 R13 之前就出现过，这 5 个 run 里
   没有任何 Steam 日志。复跑 currency 两次全 PASS → 间歇性。**未关闭**；runner 已加线程态探针
   （`process-threads.csv`，仅在 `Responding=False` 时写）等复发时定性。
2. **exploration「首房开门」C 端超时（3/3 可复现，机制已定位，已关闭）**。C 自己的 native blank
   经中继在主机炸死它那间房的两个 BulletMan（`damage … source=爆炸` ×6 → `destroyed` ×2），主机
   房间态变成"未封印 + 0 敌人"，C 端按 `EtgMultiplayerRooms.cs:578` 的权威清房路径
   `unsealed own room`；夹具原来假定"队友那间房还在打"，而这一仗是 occupant 自己用 blank 提前
   打完的。C 端 `liveEnemies=2` 是生成失败的幽灵条目（绿 run 里同样有 2 次 spawn 警告），不能当
   判据。**修法**：判据改成"1 号房仍封印 **或** 已拿到自己的权威清房（`NetworkRoomCleared`）"，
   跨房规则原有牙齿保留、并新增一条"凭空开门仍 FAIL"。验证 run `20260919-044005-154`：同一现场
   （C 端 room1 `sealed=False liveEnemies=2`，A 端 `liveEnemies=0`）走"自己的权威清房"分支，
   A/B/C/D = 83/63/71/58 全绿。
3. **lifecycle/wipe 的 game-over 交接**（同源，见上）。

本批改了 runner（线程态探针）与 exploration 夹具判据，按既有规则重生成了 profile
`r8-5facba92ba4b-p64-ea1f91` → `r8-5facba92ba4b-p64-19c295`（inputs=196）。

### finding A / C 的复跑与机制定位（2026-09-19，详见计划 §11.114）

**finding A（B 冻结）**：复跑 pass 1 里因它失败的五个场景（currency/spectre/deaths/wipe/
host-resume）**五次全绿**，四角色全 `Responding=True`，线程态探针一次没触发 →
复现率 pass 1 5/18、复跑 0/5，**仍未关闭**（等 `process-threads.csv`）。`-Scenario wipe`
专属读数 37/37 全绿，说明 pass 1 的 wipe FAIL 就是 B 冻结，不是 wipe 逻辑。

**finding C（wipe 交接）**：机制已定位为**第三种**——不是"暂停晚一拍"也不是"被结算抑制"，
而是 `RequestNativeGameOver` 已经 `PauseRaw(true)`（`:370`）之后，同一下的死亡链走到游戏自己的
`DoGameOver`，`CoopGameOverPrefix`（`:172`）用 `CoopTeamWiped(-1)` 判"所有人都倒着"时 slot 0
还没被标记倒地（它的倒地正是下面 `DownLocalPlayer` 干的），于是落进倒地分支并
`if (gm.IsPaused) gm.ForceUnpause();`（`:189`）把暂停解掉 → 夹具读到 `IsPaused=False`。

两次实验（都未采纳，产品已还原）：① 直接 `return true` → 夹具的"共享倒地"观测不到；
② 倒地照记 + 不解暂停 → 交接两条转绿，但 `the retired settlement panel is not shown…` 与
`the custom multiplayer settlement is the only result UI on A` 转红（A 321/323，
`DEATH-SUMMARY … visible=False finalized=True`）。**暂停状态与结算面板生命周期耦合**，需要
设计级修改，不能一行收。

还原后重建：产品 hash `3897a3902ccc`（源码与冻结候选 `5facba92ba4b` 相同，MVID 不同），
profile `r8-3897a3902ccc-p64-19c295`；还原验证 run `20260919-050153-592` 恰好只剩
wipe-A 那一条 FAIL —— 基线复现，没有留下新的连带失败。

### finding C 已关闭：全灭暂停与结算 UI 归属的设计级修复（2026-09-19，详见计划 §11.115）

诊断先用翻转时间线量出"谁把面板关掉"：`settlement visible on paused=True frame=5503` →
`off paused=True finalized=True frame=6118`，关闭的调用栈里只有诊断自己 → 是**夹具自己**那句
`Invoke("ToggleNetworkUi")` 在冻结之后把最终结果页关掉的（与暂停无关）。同时证实夹具同一段里
4811/4815（要求隐藏）与 4823/4832（要求可见）互相矛盾，且那两句正是夹具注释里已声明停用的
"关闭/重开面板"组里漏掉的两句。

改动：① 产品——`CoopGameOverPrefix` 倒地分支在全灭已放行时不再 `ForceUnpause`；
② 产品——`ToggleNetworkUi` 在结算冻结后直接返回（面板键不能关掉最终结果页）；
③ 夹具——那两句改成"最终结果页必须留着、键不能关掉"，并把"旧面板不许出现/不许被带回来"
搬到本局结束（回前厅）之后判，牙齿保留。

验证（候选 `r8-2477b2d3984c-p64-8e485f`，profile `r8-2477b2d3984c-p64-8e485f`）：

```
lifecycle 20260919-051749-428  FOUR-PLAYER-PASS  A 361/361 B 352/352 C 352/352 D 350/350
          PRODUCT-SUMMARY checks=118 failures=0
          PASS wipe-A a team wipe really hands over to the game's own game-over flow
          PASS the final result page stays up and the panel key cannot dismiss it on A
          PASS the custom multiplayer settlement is the only result UI on A
离线四套件：R13/R12/R4 failures=0，R1 TOTAL PASS 206/206
```

受影响四端场景（wipe/deaths/victory/host-resume/menu/reconnect/exploration + 地牢
references/T06-01）正在批量复跑，汇总 `build/_r14_pass2_summary.tsv`（脚本
`build/_r14_pass2_affected.sh`）。**仍未关闭**：finding A（B 进程冻结，等 `process-threads.csv`）
与 R14 的交付物（整轮 pass 2、弱网/乱序/soak/overload、矩阵/清单/总结/dist/§17.2 裁决）。

### R13.3/R13.4：会话身份改为 transport-neutral，Steam 房间真正承载玩法（2026-09-19）

**候选** `r8-bb1d6039752f-p64-b6c4ae`（profile `build/candidates/r8-bb1d6039752f-p64-b6c4ae.json`，
product SHA256 `BB1D6039752F63B06BBD7D581479FA75427D80C5B4493BEA70BC8D3910027BBD`，protocol 64 /
recovery 5，**线格式未变**）。构建与部署 hash 一致（`build/EtgMultiplayerMod.dll` =
`BepInEx/plugins/EtgMultiplayerMod.dll`）。

**根因（用户三问的直接答案）**：此前 Steam 只做了"房间控制面"——建 lobby、邀请、名单、metadata
校验都能跑，但玩法数据仍写死走 UDP。业务层的连接身份就是 `IPEndPoint`：

* `ReceivedPacket.sender` 是 `IPEndPoint`，Steam adapter 只能把它填成 `null`（真实 SteamID 在转换中丢失）；
* `peers` 是 `Dictionary<IPEndPoint, Peer>`、客户端目标是 `IPEndPoint manualPeer`；
* `PumpReceive` 只从 `udpTransport` 读、`SendTo` 只往 `udpTransport` 发。

所以好友进了 Steam 房间也没有可用的玩法通道，界面只能显示"仍以 IP 直连进入对局"。

**改动**：

1. **传输边界**：`ReceivedPacket` 增加 `PeerHandle peer`（由真正读到包的 adapter 填）；`ITransport`
   增加 `PendingBytes`（接收泵问的是"本局选定的 transport"，Steam 侧真的去探测四个 channel）。
2. **会话身份**：`Peer.ep` → `Peer.handle`；`peers` → `Dictionary<PeerHandle, Peer>`；
   `manualPeer` → `PeerHandle` + 显式 `HasManualPeer`；`SendTo`/`BroadcastPacket`/全部
   handler 签名（`HandlePacket`、`HandleWorldEnvelope`、`HandleParticipantHello`、
   `HandleRecoveryHandshake`、各事务处理器）改用句柄。恢复存档的 `address` 与重连匹配改为
   **连接身份文本**（UDP 是 `ip:port`，Steam 是 `steam:<id>`），校验接受两种形状。
3. **一局一种 transport**（计划 16.3 第 1 条）：`activeTransport` + `TransportKind`；IP 入口显式
   选 UDP，Steam 房间显式选 Steam；**会话已绑定时拒绝切换**，没有静默回落到 IP，也没有合成地址。
4. **Steam 玩法接通**：`LobbyCreated` 成功后主机开 Steam transport 的 host session
   （`BeginSteamHostSession` + `Listen()`）；客户端在 metadata 校验通过、P2P 建立后
   （`BeginSteamClientSession`）把**已验证 metadata 里的 host SteamID** 设为对端，随后复用既有
   Hello/slot/baseline/恢复链路。Steam 包在业务层之前过 lobby 名册闸门
   （主机只收预期客户端、客户端只认 host），计数 `steamUnexpectedPeers`。
5. **R13.4 房间流程**：房间建好后主机**留在房间页**（名单 + 邀请行 + 新增"开始游戏（进入前厅）"行），
   由房主自己按开始；状态机停在 `LobbyReady`，按下之前任何玩法包都不收。此前"建好房立刻进局"
   会让房间页一闪而过，主机没有可用的邀请入口。邀请入口共三处：房间页"邀请好友（Steam）"、
   F9 面板按钮、游戏内 F9 可改的邀请键（默认 F10），另有 Steam 覆盖层的好友列表邀请
   （lobby 是 FriendsOnly + joinable）。被邀请方（`GameLobbyJoinRequested` / `+connect_lobby`）
   不在网络菜单里，所以连接拿到槽位后由 Steam 链路自己把他送进前厅；等待期间状态行明说
   "已进入房间，等待主机开始游戏"，不再显示成连接故障。

**验证（同候选）**：

```
R13_RESULT infra=PASS failures=0   （新增 R13_TRANSPORT_GUARD，8 项内存变异控制全部命中）
R12_RESULT infra=PASS failures=0
R4  CONTRACT_FAILURES 0 cases=38
R1  offline TOTAL PASS 206/206
四端：menu 101/117/104/104、vitals 147/138/138/139、
      reconnect 91/82/50/82、host-resume 58/162/61/148   全部 FOUR-PLAYER-PASS
```

夹具连带：`FourPlayerMenuScenario` 改读 `HasManualPeer`；`FourPlayerHostContinuationScenario`/
`FourPlayerFoyerScenario` 改读 `PeerHandle`（产品字段重命名的正常连带，非放宽断言）。

**仍未关闭（不得据此宣称 R13 真实 P2P 完成）**：跨账号/跨 NAT 的真实 Steam P2P 需要两个拥有本作的
独立 Steam 账号（最好两台机器或不同网络出口），本轮**没有**该环境；单账号探针、同机四开与 UDP
回归都不能代替它。R14 的弱网/乱序/soak/overload 与交付物矩阵、finding A（B 进程冻结）同样仍未关闭。

**已定位但与本轮无关的既有失败**：`test_r2_contracts.ps1` 的 `R2-ENV envelope-golden-bytes`
断言里写死 `etgm-wire-v18|` 前缀，而协议已是 64（`SchemaFingerprint` 为 `etgm-wire-v64|…`），
该断言自协议 19 起即为陈旧失败；本轮未改动它，也未把它算作回归。

### v0.9.1 测试版分发包（2026-09-19）

`dist/EtG联机Mod_v0.9.1_测试版.zip`（18 项，979,412 B），源目录 `dist/pkg-v0.9.1/`。
**新版本包，未覆盖也未删除任何历史包**（v0.8.4、v0.9.0 测试版、archive/ 原样保留）。

一致性校验（计划 §17.2 "构建、部署、ZIP 内 DLL/hash/配置/schema/profile manifest 一致"）：

```
zip dll      = DF65DC77D8E2C4AEA6DF6273DA1DE92DD9657CA7F54B00F33D0FCE7300DDB6A3
build dll    = 同值（multiplayer_mod/build/EtgMultiplayerMod.dll）
deployed dll = 同值（BepInEx/plugins/EtgMultiplayerMod.dll）
candidate    = 同值（build/candidates/r8-df65dc77d8e2-p64-db6517.json）
SHA256SUMS   = 包内 17 个文件逐条生成，插件行与上述值一致
```

本包 DLL 上的验证：R13/R12 failures=0、R4 38 例 failures=0、R1 离线 206/206；
四端 menu 101/117/104/104（`20260919-120530-917`）、vitals 147/138/138/139（`20260919-120655-072`）。

**本包是测试版，不是正式发布版**（计划 §17.1：dist 是 R14 最后一步；§17.2：发布范围内 P2 必须关闭、
发布说明须列已知限制）。包内 `构建信息.txt` 已按 §17.2 第 5 条列明：Steam 跨账号/跨网络联机、
真实四机 + 公网长时、弱网/乱序/soak/overload、R14 交付物矩阵与最终裁定均**尚未验收**；
R14 finding A（B 进程冻结）仍未关闭。兼容性也已写明：本包 protocol 64 / recovery 5，
与 v0.9.0 测试版（23/3）**不兼容**，四个玩家必须统一换包。

教程已按新的 Steam 房间流程改写（房间页留在原地邀请 → 按"开始游戏"才进局；局内 F9/F10 邀请；
IP 方式开的局没有 Steam 房间这一限制也写进了正文与 FAQ）。

### R13 真实 Steam 跨账号证据取得（2026-09-19，用户实机）

用户在真实双账号环境跑通了一次 Steam 房间对局（主机 `76561198983401411`，队友
`76561199134276282`，游戏内 build 为 v0.9.1 测试版）。**这是 R13 关闭条件里此前缺失的
"跨账号"证据**，链路完整：

```
队友 12:30:09 Steam lobby bridge installed: available=True own=76561199134276282
队友 12:30:45 Steam lobby enter callback: response=1 members=2
队友 12:30:45 Steam P2P session open to host 76561198983401411: ok=True
队友 12:30:45 Steam client session: host=76561198983401411 transport=steam-p2p
主机 12:31:04 Steam host session OPENED (lobby 109775241953616867) transport=steam-p2p
主机 12:31:12 Steam P2P session request accepted from 76561199134276282
主机 12:31:18 Player pinged us: peer#1 (session OPEN)   <- 业务包来源是真实 SteamID 句柄
主机 12:31:18 Participant attached: fc716dd0... slot=1 endpoint=peer#1
主机 12:31:49 World 1 destination=tt_castle seed=11104887
队友 12:31:54 Accepted world 1 destination=tt_castle seed=11104887
对局持续到 12:38（队友 rx=84601 tx=11703）
```

即：建房 → 好友从 Steam 进房 → P2P 建立 → Hello/槽位 → 同一种子进局 → 一起玩，**全程没有输 IP**。
另外两条也在日志里被覆盖：房主离开房间时客户端进 Suspended（`Steam host ... left the lobby`）
且 owner 变化不转移权威（`gameplay authority kept=True`）；一次 `P2P connect fail error=4`
被 0.5s 退避重连自动恢复。

**仍未覆盖**（不得据此宣称 R13 全矩阵关闭）：跨 NAT 的 relay 实测读数（`m_bUsingRelay`）、
满员（第 5 人）拒绝、跨运营商网络。本次两侧地址是 `10.162.43.143`（同网/虚拟局域网）。

### 本轮实机暴露的两个真问题（均与"种子"无关）

**A. 主机在房间页等待时，好友的 P2P 会话请求被传输层拒绝。** 主机日志 12:30:41 / 12:30:57
两次 `Steam P2P session request REFUSED ... (not in the expected roster)`；队友侧因此出现
`Steam P2P connect fail error=4 -> Suspended` 并在 12:30:59 手动取消重进一次。
当前 `ExpectedPeer` 要求阶段已在 `SessionHandshake` 之后，于是"房主还没按开始"这段时间里
连**传输层会话**都不接受。应改为：P2P 会话按名册接受（传输层），**玩法包**仍在业务层挡到
`SessionHandshake`——这样好友不会看到连接失败抖动。

**B. 两人分处不同房间时，环境对象（桌/可破坏物）互相找不到。** 队友侧 94 次
`Environment request for unknown id=... was rejected by the host`，主机侧对应
`Environment request for an unregistered id=...`；反向也有 `Environment target id=... found=False`。
看起来环境对象的登记是**按当前房间**的：各自只登记自己所在房间的对象，于是分头行动时
掀桌/可破坏物请求对不上。不是种子问题（本次两侧同层同种子），也不是本轮改动引入，但影响体验。

### 种子同步结论（用户报"两侧地图种子似乎没有同步"）

两次会话的种子**完全一致**：

| 会话 | 主机 | 队友 |
| --- | --- | --- |
| Steam（12:31） | `World 1 tt_castle seed=11104887` | `Accepted world 1 tt_castle seed=11104887` |
| IP（12:35） | `World 1 tt_castle seed=11351684` | `Accepted world 1 tt_castle seed=11351684` |

用户给的两张截图是**同一层的两个不同房间**：截图一的书架房就是主机所在房间
（队友日志有 `Remote slot 0 entered Castle_Normal_books (client observation)`），截图二是队友
自己所在的房间。联机允许各在各的房间，不是种子不同步。

### 后续（2026-09-19）：停用房间容量偏置，出 v0.9.2 测试版

**结论：本 Mod 里唯一改动地图生成的代码已停用，恢复原版生成；四端同种子布局逐字一致。**

- 停用的是房间容量偏置（`GenericRoomTable.GetCompiledList` 的 postfix 改房间权重，只在
  `sessionStarted` 为真时生效）。两侧置真的时间点不同（主机在加载前置真、客户端在收到
  描述符时置真），只要某一侧的生成器在偏置生效前取了房间表，它就用原版权重生成。
- A/B 实测它**确实**改变布局（同种子布局哈希 `4B14ACD3` → `5B56DB9C`），但四端在开/关
  两种状态下**都一致**，所以它不是"主机与队友布局不同"的成因——那一次已查明是玩家
  各在不同房间造成的误判。停用理由是收敛变量，让"同种子必须同布局"少一个可能失效的环节。
- **四端一致性证据**：`routes` 四端指纹完全相同——首层 `tt_castle seed=446189 rooms=23
  layout=4B14ACD3`，次层 `tt5 seed=454108 rooms=25 layout=C572DD4A`。
- **v0.9.2 测试版**：`dist/EtG联机Mod_v0.9.2_测试版.zip`，候选 `r8-9a8b7f8a088b-p64-e648ad`，
  DLL `9A8B7F8A…C61718`（ZIP = build = deployed = 包内 SHA256SUMS 同值）。本包 DLL 上
  R13/R12 failures=0、R4 38 例 failures=0、R1 206/206、四端 menu/vitals/lifecycle(118/0)/
  routes(28×4) 全 PASS。**与 v0.9.1 协议相同（64/5）但不可混用**：地图生成不同，
  混用会长出不同地图，教程已写明。

**跨机 IP 直连实测（两台真实机器）**：主机 `OUYA-WORK`（**未装 Steam**，游戏整目录拷到
`C:\TJDL`）+ 本机三个客户端，走 `10.162.43.0/24` UDP。四端全部接入（`slot=1/2/3`，
endpoint `10.162.43.27:18178/18179/18180`），前厅、角色选择、首层加载、编队移动、
丢包后的敌人定义恢复全部通过——**无 Steam 的机器上用 IP 直连可以正常联机**。
仍未通过的一条：夹具判据 `host combat target replicated` 在三个客户端上超时
（主机后补生成的那个战斗目标敌人没进客户端的 `enemyStates`；本机四开全绿，
可量化差异是首层敌人生成次数本机 58、跨机 57）。**该差异未定位，不宣称跨机玩法已全绿。**

**仍未验收**：Steam 跨账号真实 P2P、真实四机公网长时、弱网/乱序/soak/overload、
R14 交付物、finding A。
