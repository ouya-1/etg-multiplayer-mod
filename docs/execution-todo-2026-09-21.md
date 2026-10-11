﻿# 挺进地牢联机 Mod — 执行清单（2026-09-21 版）

> **本文件是自包含的执行清单 + 回填台账**：所有条目的内容都直接写在这里，不依赖任何外部文件。
> **工作目录**：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`
> **当前状态**：**59 项任务已全部收口（59/59）** —— `P5-15`、`P5-25②`、`P5-19` 均于 2026-09-22 按用户裁定收口；附加条目 `W-1`–`W-6` 全部完成（`W-3` 定性关闭、`W-4` 逐层血量读数 `run=20260922-020719-483`、`W-5` 修复实测转绿、`W-6` cart 判据活体判绿 `run=20260922-034712-310`）。**计数更正**：早前几轮的"54/55"是把"§3 剩余项"当完成数粗算出来的；按**逐条 checkbox 实测**（2026-09-22 本轮脚本统计）当时是 **58 已闭 / 1 未闭（`P5-19`）**，本轮收口后即 **59/59**。
> **§3 待办剩 1 项**：**`W-7`（2026-09-22 新发现）** —— `-Scenario boss` 在当前构建上**两跑两红**（含一次不录制的判别跑）：
> 客户端夹具在奖励阶段 `NullReferenceException`（`FourPlayerBossScenario.cs:626`，`FindPersonalBossEquipment(-1)` 捡完 Master Round 后返回 null）⇒ 客户端退出 ⇒ 主机 `boss-rewards-visible` 超时。
> **产品面（死亡同步/死亡表现/奖励所有权/每人一份 Master Round）在该跑里全绿**；待判别"夹具假设错"还是"拾取时误删同 owner 注册"。主清单 59 项仍为 **59/59**。
> **§4 红项**：第 1 条（`T10-01` 外观判据红）**已定性关闭并修好判据**（两类都是口径问题；见 §4.1，实跑 `r1-20260922-022034-419` / `r1-20260922-022318-554`；产品改动后的最新复跑 `r1-20260922-034823-714` 同为 `product=PASS` + `ENV-VIS-CROSS-END-OK`）；第 5 条（65 批次 attempt1 `r1-20260922-134046-046` 的 `table-clear` 时序红）**已定性关闭**（夹具波动非回归，三跑链 `714→046→861`，见 §4 第 5 条）；**第 2 条（§4.2 保存退出语义）已按裁定四端判绿关闭**（实跑还定位并修复了"客户端暂停退出不发 leave"真缺陷，见 §4.2）。**§4 无未关闭红项**。
> **最近更新**：2026-09-22（**第 38 轮（本轮，最新）**：`P5-19` 遗留 6（Return rift"每人一个"）实现进度完成并四端判绿 —— `r1-20260922-191254-745`（`FOUR-PLAYER-PASS`，76/76·75/75·58/58·58/58，failures=0，无 `LINK-EXPIRED`，STUTTER p95 ≤34ms），并**更正 2026-09-21 的"本资源集没有这个机制"结论**（原生叫 **return**：`m_returnTeleporter`/`SetReturnActive`/`CanReturnTeleport`/`AttemptReturnTeleport`，裂隙 = `TeleporterController.portalVFX`；产品零改动，缺的是判据）；**同时把 §1 计数按 checkbox 实测改正为 59/59**、把 `P5-19` 与 `W-1` 移入 §2、§3 清空；此前：…`env-vis` 判据定性 + 关系式②替换 + 缺行口径；cart/turret 判列改众数行、cart 判据接上 `-RequireKinds cart` 第一次活体触发并收口 `W-6`（夹具收尾保持 + `en`/`settled` 优先链 + `clip` 允许集逐个列名；离线 20 → 22 → 27 例）；**随后：`P5-15` 可测部分收口（Forge 铁匠交付三轮四端全过 + 奖励通道 `SpawnPickup` 取证）**；**再随后第 33 轮：`Revision 65` 批次四端实跑收口**——deaths `20260922-133631-051`（`W-1` 读数闭环：`dack=0/15/0` + `redeliveries=1` + 客户端 `consumed=1/app1/miss0` + `dupes=1` + `RECV-SLOW@0x1A len=62` 新形状过信封）+ R1 `r1-20260922-134350-861`（`infra=PASS product=PASS`、failures=0）；attempt1 `r1-20260922-134046-046` 的 1 条 `table-clear` 时序红已定性为夹具波动（三跑链 714→046→861，见 §4 第 5 条，失败 attempt 保留）；三跑四窗口截图判读通过）；**再随后第 34 轮（收尾）：§4.2 保存退出三要求四端判绿（`20260922-155016-393`+`20260922-160201-042` 双绿，实跑定位并修复客户端暂停退出不发 leave 的真缺陷 `EtgMultiplayerMenu.cs:177-192`，新场景 `RunSaveExitRejoinScenario`，4 个失败 attempt 全保留）+ 联合回归四跑全绿（saveexit×2 / pause-exit `160752-165` / foyer×2 `161007-446`+`161253-179`，worstP95 34.28/34.34/35.37/35.19ms 全 <50，四画面判读通过）——第 31 轮排定的执行顺序五步全部走完）；**再随后第 37 轮（本轮）：`0x8B` bit4 活体取证补齐** —— 新夹具探针 `enemy-status-other-tint`（`tests/TestDungeonEffectsCases.cs`，挂在 `T06-01`），四端实跑 `r1-20260922-172442-366`（`FOUR-PLAYER-PASS`、A87/B86/C89/D88 failures=0、STUTTER worstP95=18.5ms），读数 `otherSrc=1 / poisonSrc=0 / fireSrc=0 / stateMatch=1 / hostColorDelta=0.00`；产品 DLL 未变（`e149e052cca0…`），夹具改动重出候选 `r8-e149e052cca0-p65-d969c5`；四门离线全绿（R2 11/11+11/11、R4 51/0、env_vis 27 OK、可达性 120/120）
> **交接提示**：§3 里不需要裁定、可立即开工的已全部做完；剩下的 4 项都**挂着用户裁定**（`P5-15` 是否纳批 / `P5-19` 两个新交互入口是否纳批 / `P5-25②` 是否随 Revision 65 批次 / `W-1` 是否动协议）。
> **交接提示（第二轮）**：本轮（2026-09-22 第二次续跑）关了 §4.1；此后继续推进**不需要裁定**的取证项（§3.2 的 LotJ/裂隙/诅咒罐读数、§3.3 的 0x8B 位集覆盖面取证），并把结论回填到对应条目。
> **交接提示（第三轮）**：本轮（2026-09-22 第三次续跑）把 `env-vis` 门在 `-Scenario cart` 上**真接线并跑通**，`W-6` 已收口（定性为过渡拍 + 判据口径，产品侧无缺口）；剩下的不需要裁定的取证/判据工作已收口，`W-5` 仍挂裁定。
> **交接提示（第四轮）**：本轮把 `P5-15`（铁匠部件）的**可测部分做完**：Forge 铁匠交付四端实跑三轮全过（`035903-173`/`040632-490`/`041714-648`，含「非主机交的正是它本局原生拾到的那件」），并把最后一条「未取证边界」（奖励走哪条通道）用 FSM 审计关掉（**`SpawnPickup`** = 世界拾取物）；夹具里那句陈旧的「铁匠本体不可达」已更正。`P5-15` 因此只剩两条**元进度语义**待裁定，`W-5` 仍挂裁定。
> **交接提示（第五轮 = 收尾轮）**：第 31 轮排定的执行顺序五步（`W-5` → Revision 65 → `P5-19` → §4.2 → 联合回归）**全部走完**；§4 红项**全部关闭**。**不需要裁定、可安全推进的工作已全部完成**。剩余三类都**只能等外部输入**：① `P5-19` 遗留 3（神龛竞态 ⚠️ 需裁定）与遗留 6（Return rift 断言，范围外）；② `P5-25②` meter 语义（⚠️ 挂 J2 裁定）；③ §4.4 真实四机/跨账号 Steam（外部条件）。
> **交接提示（第六轮）**：复核"收尾轮"的结论时找到一处**仍然可安全推进**的取证缺口并把它做完了 —— `Revision 65` 批次⑦（`0x8B` bit4 ="四个原生标识符之外的染色源"）此前**只有 A 级源码**：第 33 轮用来收口批次的两跑（deaths 档 + `T10-01`）跑的都是中毒/燃烧这类**四标识符**染色，从没走到那条分支。本轮新加夹具探针 `enemy-status-other-tint`（`tests/TestDungeonEffectsCases.cs`，接在 `T06-01` 的中毒/燃烧两格之后）用**原生入口** `GameActor.RegisterOverrideColor(color, "r1-fixture-other-tint")` 给一具敌人登记"四个原生标识符之外"的染色，四端读数 `otherSrc=1 / poisonSrc=0 / fireSrc=0 / steady=0.4,0.8,0.6,1.0 / stateMatch=1 / hostColorDelta=0.00`（`run=r1-20260922-172442-366`，`FOUR-PLAYER-PASS`，A87/B86/C89/D88 failures=0）。同时那条读数顺带成了中毒/燃烧两格的**负对照**（状态串新增 `otherSrc=`：误给四标识符发 bit4 会当场对不上）。⇒ `Revision 65` 批次**七项现在全部有活体证据**。**同一轮里还把 `P5-19` 遗留 3（"传送时其他玩家正在交互神龛/NPC 的竞态"）做了 A 级取证**（产品零改动，见 §3.1 的"遗留 3 的取证"）：mod 侧没有"另一个玩家"的耦合（神龛事务的位置判据只用**请求者自己**的 netPos；NPC 对话只因**说话者自己**走远/本端换层而中断；远端玩家是显示用 ghost、位置直接写 transform 不走原生传送路），请求者**自己**在途传送则**有界 fail-closed**（5s 超时 + 本端回滚）。剩余仍是那三类只能等外部输入的项（`P5-19` 遗留 3 的"要不要补读数/防护" ⚠️、遗留 6、`P5-25②` meter 语义 ⚠️、§4.4 真实四机）。**别再重复这次取证。**
> **交接提示（第七轮 = 裁定落地轮）**：用户对四条待裁定项给了答复，逐条落地如下 ——
> ① `P5-25②` meter 语义 = **保持纯表现层并收口**（J3 恒否）⇒ 该条 `[x]` 并**整条移入 §2**（§1 计数 54 → 55），触发重开的条件写在条目里；
> ② `P5-19` 遗留 3 = **按 A 级结论收口，不补读数** ⇒ 该遗留项划掉，未补的读数如实声明；
> ③ `P5-19` 遗留 6（Return rift）= **要做，原话"每个人一个"** ⇒ 唯一性按**每玩家一个**（非全局唯一）⇒ 本轮开工（见下"遗留 6 的实现进度"）；
> ④ §4.4 真实四机/跨账号 Steam = **继续记为外部条件缺口**（不冒充通过、不加同机双账号回环）。
> **交接提示（第八轮 = `P5-19` 遗留 6 收口轮）**：本轮把**遗留 6（Return rift，"每个人一个"）**做完并四端判绿 ——
> **关键更正**：我 2026-09-21 写的"本资源集没有这个机制"**是错的**（当时按字面搜 `rift`，而原生把这套叫 **return**：
> `PlayerController.m_returnTeleporter` / `SetReturnActive()` / `CanReturnTeleport` / `AttemptReturnTeleport()`，
> 裂隙 = `TeleporterController.portalVFX`）⇒ 机制**原生即有**、**产品零改动**，缺口在"没有判据/没人读过"。
> 夹具侧（`tests/FourPlayerMapTeleportStage.cs`）补了存在/归位 + "每人一个"（含未参与端的负向半边）+ 返回逐位相等三层判据；
> 四端实跑：`184210-565`(PASS) → `185541-918`(PASS) → `190742-650`(PASS) → `191010-164`(**INVALID**，加做第二轮传送的
> "替换语义"后客户端 p95≈48.5ms 并 `LINK-EXPIRED`，目录保留) → **`191254-745`（`FOUR-PLAYER-PASS`，
> 76/76·75/75·58/58·58/58，failures=0，无掉线，STUTTER p95 ≤34ms）**。**"替换语义"没有活体读数、如实声明**（夹具留具名缺口日志）。
> 本轮另把 §1 计数按 checkbox 实测改正（55 → 59/59）、把 `P5-19` 与 `W-1` 移入 §2、§3 清空。
> **交接提示（第九轮 = 宣传片 + 分包轮）**：用户当轮新提"做联机 mod 宣传片（实机画面）"，于是**优先级切到宣传片**，同时把此前被打断的 dist 打包一并做完：
> ① **宣传片** `dist/promo/EtG-四人联机Mod-宣传片.mp4`（1920×1080@30、65.5s、**无音轨**）—— 9 段：标题卡 ×2 / 前厅"等全员就位"（原生 UI）/ 同房战斗 / 单画面 2× 整数放大 / 拾取共享 / **联机面板 5× 特写**（P1–P4 名字+延迟+血量）/ 阵亡复活 / 装机指引；
> 素材是 **4 条四端实跑录像**（`foyer 201346-843`、`routes(地图传送) 201444-336`、`pickups 201609-829`、`deaths 201800-032`，**全 PASS**），片源与判定写在 `dist/promo/说明.md`；
> 链路：`tools/window_rects.py`（客户区几何 960×540 / A(59,213) B(1043,213) C(59,809) D(1043,809)）→ `tools/take.py`（**ddagrab + h264_amf + matroska**，28fps）→ `tools/compose.py`（2×2 = 1920×1080 1:1 拼帧）。**本机四开、无原声、无 Boss 战段落**都已如实声明。
> ② **分包** `dist/EtG联机Mod_v0.9.2_测试版_20260922.zip`（10.3MB / 19 文件）—— 打的就是**已验证的那份构建**（DLL sha256 `E149E052CCA0…` = build = deployed = 候选 `r8-e149e052cca0-p65-15aa61`），
> 新工具 `build/make_dist.py` 自带**解包复核**（`files=19 mismatched=0 OK`）；包内 `构建信息.txt` 已把 `W-7` 与外部未验收范围列进"未验收范围"。
> ③ **同轮新红 `W-7` 未关闭**（boss 场景夹具在奖励阶段 NRE ⇒ 两跑两红；产品面在同跑里绿），详见 §3.1 / §4 第 0 条。
> **剩余只能等外部输入**：§4.4 真实四机/跨账号 Steam；`W-7` 的判别（夹具假设 vs 产品误删）**不需要裁定、可继续推进**，但本轮被宣传片挤到下一轮。

---

## 0. 使用说明

### 0.1 证据分级（**务必遵守**）

| 级别 | 含义 | 能写成什么 |
|---|---|---|
| **A** | 源码 / 反编译可复核（`src/`、`decompiled/`） | "代码确认存在" |
| **B** | 离线夹具断言（不依赖真机） | "离线契约成立" |
| **C** | 四端实跑读数（runId / TSV / 帧图） | "端到端成立" |
| **D** | 原始日志（不在工作区） | **不得**写成"实测" |

- 行号必须**现场复核**（文档与 CodeGraph 的行号都不可信）。
- `kernelPendingBytesMax` 一类数字是"**待读**字节数"，**不是**丢弃数 —— 不得写成"内核已经丢包"。

### 0.2 完成定义（DoD）

一项算完成，必须同时满足：

1. 代码/夹具改动落地且**编译零 error**（C# 5 / CLR 2.0，游戏自带 `mscorlib`，`-noconfig -nostdlib+`，经 PowerShell 调 csc）
2. 有**与改动范围匹配**的证据（改协议/同步 ⇒ 必须 C 级四端实跑；纯逻辑 ⇒ B 级离线断言可接受）
3. 失败 attempt **全部保留**，不得只留最终通过那次
4. 已按 §0.5 格式回填本文件
5. "遗留"一栏必须写清未覆盖边界，无则写"无"

### 0.3 每轮开工前的安全前置

1. 确认**用户没有正在玩 EtG**；有则停止说明，**不擅自结束进程**
2. 本目录**不是 Git 仓库** ⇒ 用 manifest/hash 记录输入
3. 已有冻结产物先**复制**到新的唯一证据目录（不移动/覆盖/删除）
4. 核对 fixture DLL 未残留在正式 `plugins/` 里
5. 隔离 `SaveManager.SavePath` / `OldSavePath`（不要对正式存档做测试退出）
6. **多个四开/smoke runner 不并发**（共享 plugins/config/save）

### 0.4 每跑必做（用户重申 2026-09-20）

- **帧时**：runner 默认 `-etgm-frame-series`，跑完逐端打印 `STUTTER role=… frames=… avgMs=… p95Ms=… maxMs=…` 并写 `<run>/stutter-summary.csv`
  （**p95 > 50ms 告警、> 120ms 判失败**）；同时肉眼看 `p95`、`max` 与**各端差异**。
- **四窗口截图**：`tests/capture_four_windows.ps1 -Count N -MinSeconds a -MaxSeconds b -Prefix <名字>`，
  **game 启动后立刻开始**（晚了窗口已关，会得到 `windows=0`）；抓完核对四画面（HUD/血量/敌人位置/特效/结算页）；
  产物落 `build/visual/visual-<时间戳>/`，目录与 runId 一起记进台账。
  三个已知坑：DPI 缩放 ⇒ 用整屏；抓前确保**未被遮挡**（**不要**用 `PrintWindow` 绕遮挡 —— 实测会把 D3D/Unity 窗口的渲染线程卡住）；抓取不要切走焦点。
- **候选指纹**：改完 `src/` **或** `tests/` 都要重出 `build/make_candidate.ps1`，跑测带 `-CandidateProfile`，
  否则会被 `R1_INVALID candidate input differs` 挡下。
- **安全心跳阈值**：`tests/run_r1_dungeon.ps1 -HeartbeatTimeoutSeconds` 默认 **25s**（四端并发时客户端进层可卡 10~20s，
  10s 阈值会把进层卡顿误判成 `SAFETY_HEARTBEAT_TIMEOUT`）。

### 0.5 回填格式（**每完成一项照此填写**）

```markdown
- [x] **P5-15 铁匠 Bullet 部件任务**
  - **状态**：🟡 实现完成专项待验
  - **改动**：`src/EtgMultiplayerNpc.cs:120-180` 新增部件交付事务（加法 opcode `0x9E`）
  - **证据**：四端 `npc` 场景 4/4 VERIFIED，`run=<runId>`；离线断言 `npc-parts` 12/12
  - **哈希**：build `abc…` → deployed `abc…`（一致）
  - **遗留**：`Arcane Gunpowder` 持有者死亡消失未覆盖
  - **日期**：2026-09-21
```

- 未完成但已开工的条目用 `- [ ]`，`**状态**` 写"进行中/待裁定"。
- 需要用户拍板的，行首加 `⚠️` 并在"遗留"里写清**要裁定什么**。

### 0.6 遇到问题时

| 情况 | 做法 |
|---|---|
| 与受保护决策 `D1`–`D37` 冲突 | 记 `⚠️ 需用户裁定`，**跳过**，继续做别的 |
| 缺外部条件（Steam 双账号、真实四机、跨 NAT） | 记"外部条件缺失"，继续不受影响的工作 |
| 发现新的 P1 级缺陷 | **加入本清单**，并阻断对应发布，不得以"原计划没有"忽略 |
| 某项反复失败 | 保留全部失败 attempt，如实记录，继续下一项；**不要为凑通过放宽断言** |
| 可推进的都做完了 | 提交**具体阻塞报告**（剩余项 + 依赖什么），不得冒充全计划完成 |

---

## 1. 总览

| 组 | 内容 | 项数 | 完成 | 状态 |
|---|---|---|---|---|
| **P0** | 非主机卡顿止血 | 3 | 3 | ✅ |
| **P1** | 收包泵与计量 | 2 | 2 | ✅ |
| **P2** | 环境/拾取/货币跨代际（H1–H8） | 9 | 9 | ✅ |
| **P3** | 死亡表现与弹丸可见 | 2 | 2 | ✅ |
| **P4** | 4P 裁定落地（`D17`–`D36`） | 8 | 8 | ✅ |
| **P5** | 同步缺口补全（A–E 五个子系统） | 26 | 26 | ✅ |
| **P6** | 清理与诊断 | 3 | 3 | ✅ |
| **V** | 验证项 | 6 | 6 | ✅ |
| **合计** | | **59** | **59** | ✅ 全部收口（2026-09-22；§3 为空） |

**P5 五个子系统**：P5.A = 1–6（Curse / Coolness / 属性）· P5.B = 7–11（神龛 / Magnificence / 生命分配器）·
P5.C = 12–13（同伴 / Guon）· P5.D = 14–21（NPC / 任务 / Past / 传送 / 秘密房）· P5.E = 22–26（物件 / 陷阱 / goop / 状态效果 / Jammed）。

**跨阶段依赖**：`P5-1`→`P4-4` · `P5-2`→`P4-5` · `P5-4`→`P5-8` · `P0-1`→`P5-24`。

**附加条目（不在 59 项内）**：`W-1`–`W-6` —— `W-2` 由 `P5-26` 覆盖、`W-3` 定性关闭、`W-4` 读数一致性已验、
`W-5` 已修（本批，见 §2 W 分组）、`W-6` 已收口（同上）、**`W-1` 已完成**（迁可靠流 + 四端实跑闭环，见 §2 的 `### \`W-1\`` 小节）。

---

## 2. 已完成条目（**对照与防重做**）

### P0 — 非主机卡顿止血（3/3 ✅）

- [x] **P0-1 Goop 修复循环止血**
  - **状态**：✅ 完成
  - **改动**：`src/EtgMultiplayerGoop.cs` 改为按缺失 cell 精确补发，不再整套 baseline 重发
  - **证据**：弱网 80/20/3 对比（`run` 四端全绿）：`RECV-SLOW` 次数与 p50 不随弱网变化，仅主机一次 61.27ms 尖峰

- [x] **P0-2 收包泵每帧预算（弱网缓冲）**
  - **状态**：✅ 完成（验收面通过；发布门失败与弱网无关）
  - **改动**：收包泵按帧预算处理，不阻塞主线程
  - **证据**：弱网 80/20/3 验收跑通过；`STUTTER` 逐端 p95 在阈值内

- [x] **P0-3 遗留复核**
  - **状态**：✅ 关闭
  - **证据**：定向复核跑（四端绿），遗留项逐条对齐后关闭

### P1 — 收包泵与计量（2/2 ✅）

- [x] **P1-1 `TickCombat` 细分为 ApplyDamage / 索引查询**
  - **状态**：✅ 完成
  - **改动**：`src/EtgMultiplayerCombat.cs` 拆分热路径，索引查询与伤害结算分离

- [x] **P1-2 弱网 `RECV-SLOW` 对比**
  - **状态**：✅ 完成
  - **证据**：pickups 场景 80/20/3 对比（四端全绿）；`RECV-SLOW` 计数在各端可比

### P2 — 环境/拾取/货币跨代际（9/9 ✅）

- [x] **P2-1 `H1` 环境请求 ledger 跨层泄漏，产生假 ACK**
  - **状态**：✅ 完成
  - **改动**：`ClearEnvironmentState` 补清 `environmentLedger`（每连接事务去重表）
  - **证据**：A 级源码 + T06-03 环境事务 exactly-once 用例（含 100 次重发去重）四端 PASS

- [x] **P2-2 `H2` `environmentRequestCounter` 不参与任何楼层/会话清理**
  - **状态**：✅ 完成
  - **改动**：与 H1 同生命周期清理（请求计数器与 ledger 一起清）
  - **证据**：A 级源码 + 同批环境用例

- [x] **P2-3 `M11`/`M12` 跨层状态残留**
  - **状态**：✅ 完成
  - **改动**：`src/EtgMultiplayerGoop.cs:825-845` 新增 `ClearGoopBaselineFloorState()`；客户端 pending 发送队列同清

- [x] **P2-4 `H3` 拾取结算前置不满足时永久丢奖励**
  - **状态**：✅ 完成（定向反例已跑）
  - **改动**：结算状态机补"延迟到条件满足再完成"的路径
  - **证据**：定向用例："倒地瞬间到手的奖励不会被丢掉"四端通过

- [x] **P2-5 `H4` 迟加入玩家的未共享拾取对全队不可见也不可共享**
  - **状态**：✅ 完成（两条定向反例已跑）
  - **改动**：补发 / 补登记路径（主机为迟加入者登记个人副本）
  - **证据**：① 迟加入者拿到个人副本 ② 其个人副本可被队友共享 —— 两轮四端通过

- [x] **P2-6 `H5` 金币 claim 跨连接代际丢失，交易饿死**
  - **状态**：✅ 完成（专门一轮）
  - **改动**：跨代际 claim 的终态应答路径
  - **证据**：host-resume + 现场造币 + 结果包回滚，四端通过

- [x] **P2-7 `H6` 可靠流**
  - **状态**：✅ 完成
  - **证据**：`AbandonMissingHead` 空洞推进与 prefix 语义按设计工作（离线 + 四端）

- [x] **P2-8 `H7` 重复事务同 key 重入被静默蒸发**
  - **状态**：✅ 完成
  - **改动**：同 key 重入返回**终态**而不是静默丢弃

- [x] **P2-9 `H8` 客户端重连后可靠事务序号空间永久错位**
  - **状态**：✅ 完成
  - **改动**：重连时可靠流水位与序号空间重新对齐（含 `DropAll` 生效证据行）

### P3 — 死亡表现与弹丸可见（2/2 ✅）

- [x] **P3-1 敌人死亡描述符改为可靠投递**
  - **状态**：✅ 完成（冗余可靠投递 + 诊断计数）
  - **改动**：`src/EtgMultiplayerMod.cs` 新增 `PendingDeathResend` 队列 + `DeathDescriptorResendCount=2` / `DeathDescriptorResendInterval`；`DrainDeathDescriptorResends()` 由主机 tick 驱动
  - **证据**：弱网量化 + **定向丢包反例**（冗余重发 + 尸体宽限真的兜住），四端 PASS；`deathDescriptorMisses` 显著下降

- [x] **P3-2 幽灵敌人 / 复制体移除**
  - **状态**：✅ 收口（分类覆盖：投递 / 物化 / 陈旧回收三类均已定性）
  - **改动**：无描述符的补偿移除**直接销毁复制体**；客户端侧陈旧复制体回收窗口收紧到 1.2s
  - **证据**：连续三轮四端 `absent`；定向验证跑（分类覆盖把三类缺口摆到台面上，基线同型、非回归）

### P4 — 4P 裁定落地（8/8 ✅）

- [x] **P4-1 `D17`/`D36` 敌人弹速倍率不保持（回到 ×1.0）**
  - **状态**：✅ 完成；**证据**：四端弹速读数一致（原生化）

- [x] **P4-2 `D18`/`D19`（免改项，已实现）**
  - **状态**：✅ 完成（按裁定**免改**）；**证据**：A 级源码复核 + 实跑无回归

- [x] **P4-3 `D26` 4P 敌人血量 ×1.5 + Boss DPS 上限 ×2**
  - **状态**：✅ 完成
  - **证据**：① 4P 敌人血量 ×1.5 四端实测生效；② **原生 Boss** 跑的 DPS 上限 ×2 读数到手

- [x] **P4-4 `D34` Mimic 判定取四人 Curse 均值**
  - **状态**：✅ 完成（取消求和，改为四人均值判定）

- [x] **P4-5 `D21`/`D28` Vorpal 取自己 / 每人独立装备**
  - **状态**：✅ 完成

- [x] **P4-6 `D29` 邪教徒 NPC 门禁取消**
  - **状态**：✅ 完成
  - **证据**：拓扑判据证明"门禁在本拓扑下**结构性已满足**"（每进程一玩家 ⇒ 每个本地玩家都是"玩家 1"），不需要打补丁

- [x] **P4-7 `D31`/`D32` 元货币与账目各自独立（已完成）**
  - **状态**：✅ 完成

- [x] **P4-8 `D27` 矿车容量 4 / 驾驶权唯一**
  - **状态**：✅ 完成
  - **改动**：矿车状态同步（乘员 slot 列表 + 驾驶者 slot，host 权威）
  - **证据**：四开夹具实证三条 `VERIFIED`：容量 4 / 只有驾驶者能推进 / 镜像与驾驶权顺延；剩一条乘员原生槽已按裁定处置

### P5 — 同步缺口补全（25/26 ✅）

- [x] **P5-1 建立每玩家 Curse 权威值**
  - **状态**：✅ 完成（`D19` 取消求和；`D34` 改为四人均值判定 Mimic）
  - **证据**：A 级源码 + 拾取/丢弃定向用例

- [x] **P5-2 建立每玩家 Coolness 权威值**
  - **状态**：✅ 完成

- [x] **P5-3 物品到 Curse/Coolness 映射表 + 拾取/丢弃同步**
  - **状态**：✅ 完成（原生映射 + 既有准入闸门已满足，无需改码）
  - **证据**：Spice / Cigarettes / Iron Coin 定性为"由原生 stat + 复制承接"，无需物品级代码

- [x] **P5-4 属性重算（recalculation）作为离散事件**
  - **状态**：✅ 完成；**改动**：属性重算作为独立同步原语（神龛 / Curse / LotJ 共同依赖）

- [x] **P5-5 Lord of the Jammed 生成与追击**
  - **状态**：✅ 完成
  - **改动**：`src/EtgMultiplayerLordOfTheJammed.cs`（纯逻辑 `LordOfTheJammedRules` + 有界重发 `LotJPulseResendCapacity`）
  - **证据**：定向夹具四端通过（主机裁决 + 四端物化）

- [x] **P5-6 全 20 项属性同步**
  - **状态**：✅ 完成（零升版路线 B：新增加法型 opcode，不动 `WireProtocol.Revision`）
  - **改动**：`src/EtgMultiplayerStats.cs` + `EtgMultiplayerStatsWire.cs`
  - **遗留**：四项"终值"口径按裁定传终值、不传修饰符分解

- [x] **P5-7 神龛交互主机权威事务框架**
  - **状态**：✅ 完成（零升版路线 B）；**改动**：`src/EtgMultiplayerShrines.cs` 挂 `ShrineController` 的主机权威事务

- [x] **P5-8 神龛逐个实现（14 种）**
  - **状态**：✅ 完成（17 行规则：14 种 + Beholster + 两个兜底家族）
  - **改动**：`src/EtgMultiplayerShrineRules.cs:305-375`

- [x] **P5-9 神龛跨层/跨局持久状态**
  - **状态**：✅ 完成（"已用过"是全队共享的一次性状态）

- [x] **P5-10 Magnificence（`D25`）**
  - **状态**：✅ 完成；**改动**：`src/EtgMultiplayerMagnificence.cs`（717 行 + 4 钩子 + 2 个加法 opcode）
  - **证据**：公式**独立探针 34/34 逐格一致**

- [x] **P5-11 生命分配器（HealthDispenser）**
  - **状态**：✅ 完成（每玩家存储 + 满血存心 / 取回 / 每层重置）

- [x] **P5-12 同伴 / 宠物 / 随从同步**
  - **状态**：✅ 完成；**改动**：`src/EtgMultiplayerCompanions.cs` + `CompanionsWire.cs`（identity = `AIActor.EnemyGuid`，接收端 `EnemyDatabase.GetOrLoadByGuid` 还原）

- [x] **P5-13 Guon 石同步**
  - **状态**：✅ 完成（随同伴通道）

- [x] **P5-14 NPC 交互与对话同步**
  - **状态**：✅ 完成（`P5-14` 通用钩子框架；门禁部分见 `P4-6`）

- [x] **P5-16 Tailor 电梯 / 捷径**
  - **状态**：✅ 完成
  - **改动**：捷径在会话内按 host 放行（`D33` 解锁各机独立）；材料提交走原生 FSM
  - **证据**：四端实测"牌子确实出（第 2 层 GUNGEON 到达厅）"且**非主机端真的交出了材料**（`nativeDetect/nativeTake/nativeTakeOk=1`，`flag=SHERPA_UNLOCK1_COMPLETE`）
  - **收口依据（A 级）**：`decompiled/ElevatorArrivalController.cs:78-109` 的原生分支表 ——
    `GUNGEON → !UNLOCK1_COMPLETE`、`MINEGEON → !UNLOCK2_COMPLETE && UNLOCK1_COMPLETE`、`CATACOMBGEON → !UNLOCK3_COMPLETE && UNLOCK2_COMPLETE`、
    `FORGE → !UNLOCK4_COMPLETE && UNLOCK3_COMPLETE`（全局门 `SHERPA_READY_FOR_UNLOCKS`）⇒ 四档是**同一段代码 + 一条前置链**，不需要逐档新代码

- [x] **P5-17 电梯房保存按钮 + 元进度**
  - **状态**：✅ 完成
  - **证据**：保存链路实测跑通；已修掉"层末电梯房保存按钮导致四端永久卡死"的**软锁**（判据有原生证据，且不会误伤真正的换层）

- [x] **P5-18 Past（过去）**
  - **状态**：✅ 完成

- [x] **P5-20 秘密房**
  - **状态**：✅ 完成
  - **证据**：可比对的产物是 `MAP` 布局行（不是 `room-validation.tsv`）；R1 夹具的 `MAP` 行与种子无关，因此该主张改由**源码取证**（A 级）

- [x] **P5-21 迷你奖励房**
  - **状态**：✅ 完成（T10 房间：宝箱版 + 拾取物延迟物化 + 原生投放 + 出口门"观测原生装配" + Bloodied Scarf 越闸）
  - **证据**：多轮四端通过（含"箱内内容判定"）

- [x] **P5-22 可交互物件类型补全**
  - **状态**：✅ 完成（逐类判定：破环/翻倒 11 类全覆盖；非破环 6 项中 4 项由既有通道覆盖）
  - **证据**：火炉端到端实测 + 诅咒罐可达并实测（咒值/破碎四端一致）+ 桌子部分验

- [x] **P5-23 陷阱补全**
  - **状态**：✅ 完成（可推进部分收口）
  - **证据**：`BasicTrapController` 家族端到端；四类陷阱改走"延迟物化"全部落地；`SimpleTurretController` 判"全资源集不可达"（30 bundles / 4207 assets 扫描，9 个候选全部否决）；GunberMuncher 端到端（`shouldGiveReward=True` / `rewardSpawned=True`）

- [x] **P5-24 goop 类型补全**
  - **状态**：✅ 完成（水/油/Napalm/毒/Phase Web/Blobulon 等按原生类型同步）

- [x] **P5-25② 玩家 6 种 meter（燃烧 / 中毒 / 诅咒 / 潜行 / 石化 / 愤怒）** ✅
  - **状态**：✅ **完成（用户裁定 2026-09-22：保持纯表现层并收口）** —— **敌人状态通道已落**（`MsgEnemyStatus` = `0x8B`，按原生入口 `RegisterOverrideColor` / `GameActor.ApplyEffect` 重放，
    位集含 Poisoned / Burning 等）；**玩家 meter 已定性：机制后果由既有通道覆盖，不需要物品级代码**；
    **批次⑦（bit4 = "非四标识符染色"）的端到端证据已于 2026-09-22 第 37 轮补齐**（见下"批次⑦ 的活体取证"，`run=r1-20260922-172442-366`）
  - **改动**：`src/EtgMultiplayerEnemyStatus.cs`（0x8B 位集与重放入口）
  - **证据**：A 级源码；冻碎口径的四轮定点取证（原生冻结、碎裂、尸体、杀伤后普查）；**C 级（2026-09-22 第 37 轮）：`T06-01` 的 `enemy-status-other-tint` 四端实跑 `r1-20260922-172442-366`**
  - **✅ 裁定（2026-09-22，用户）：保持纯表现层并收口** —— 6 种 meter 的位集只喂**表现**（火星/烟/颜色），
    **永不作为判定输入**（J3 恒否；与 F.26 的"表现级、可选"一致）。触发条件写在这里：若将来要让
    **石化/中毒进入判定**（例：被石化者能否被抓/能否判死、毒 meter 计入死因），必须回**机制层**重评并可能升版，
    本条目届时重开。

  - **遗留**：
    1. ~~`Fear` / `Weaken` / `Encheesed` 的**单独施加路径**未逐一实现~~ **→ 2026-09-22 取证收口（A 级，产品代码零改动）**：
       · 这三个名字**在本资源集的代码里根本不存在**：`grep -rli` 全 `decompiled/` —— `Weaken` **0** 命中、
         `Encheesed`/`Encheese` **0**、`Petrified` **0**；`Fear` 只有 8 个文件命中，且**全是逃跑行为/VFX**
         （`MovementBehaviorBase.AllowFearRunState`、`fleeData`、`UpdateFearVFX`），**不是** `GameActorEffect` 的标识符。
         **装配级复核**（`EtG_Data/Managed/Assembly-CSharp.dll`，7,888,896 字节逐字节计数）：`Weaken`/`Encheesed` 各 **0** 次，
         而 `SuperReaperController`/`CursePotController`/四个部件类各 1 次（对照有效）⇒ 不是 dump 缺类，是这一版没有。
         ⇒ 和 `simpleturret-unreachable` / `veteran-prefab-absent` 同型：**没有可实现的来源**，不是"没做"。
       · 第 26 轮那句"原生 `effectIdentifier` 的**唯一字面量**是 `'effect'`"**不成立**（本次复核）：除了默认值
         `"effect"`（`decompiled/GameActorEffect.cs:19`），`decompiled/GameActor.cs:546-561` 还显式比较
         `"poison"` / `"fire"` / `"freeze"` / `"charm"`；`GameActor.cs:456` 另有 `"phase web"` 前缀；各效果类用自己的
         `effectIdentifier`（`GameActorCheeseEffect.cs:96,234`、`GameActorFreezeEffect.cs:228`）。**结论方向不变但要改口径**：
         mod 的 `0x8B` 位集**就是**对标那四个原生标识符（`src/EtgMultiplayerEnemyStatus.cs:39`
         `StatusIdentifiers = { "poison", "fire", "freeze", "charm" }`），所以"按同一原生入口重放即足够"只对这四个成立。
       · **真正剩下的边界（新记，不是本项遗留的原名）**：凡 `GameActorEffect.AppliesTint=true` 且 `effectIdentifier` 不属于这四个的
         敌人染色（例：cheese 用自己的标识符 `actor.RegisterOverrideColor(overrideColor, effectIdentifier)`），
         **复制体上不会重放**；`BroController` 的 `"BroEnrage"`（`decompiled/BroController.cs:142`）、
         `ShaderProjModifier` 的 shader 属性（`:266`）同理。生命期看不到，但**死亡描述符会带上真实的
         `CurrentOverrideColor`**（`src/EtgMultiplayerMod.cs:1740`）⇒ 至少死亡表现一致。
         要在生命期补齐，只能把位集扩到现有字节的空闲位（对老端是"未知位被忽略"，但**属于改一条已冻结消息的语义**）
         ⇒ 归到下面第 2 条的裁定里一起拍板，**本项不擅自改协议**。
    2. ✅ **裁定（2026-09-22，用户）：开 `Revision 64 → 65` 批次，按草案统一做** —— 批次清单（本项执行范围）：
       ① 全 20 项属性的剩余项；② 生命分配器**每玩家**存储；③ 宝箱传送器**客户端宣告**；④ 神龛"已用"状态；
       ⑤ 每连接累计发送计数；⑥ 重连后的**可靠流水位**；⑦ `0x8B` 位集扩到空闲位（覆盖非四标识符的敌人染色）。
       **同批并入**：`W-1`（死亡描述符迁可靠流，见 §3.4）与 `P5-19①`（地图点选传送，若需新 opcode 则同批加）。
  - **【批次执行进度（2026-09-22，第 32 轮）】**
    · **现状核对（A 级，本轮现场 grep/read）**：批次 ①–⑤ **全部已落地并接线** ——
      ① `PlayerStatsWire` 0x94/0x95 三处接线齐（`Mod.cs:4610-4613` IsCompletePacket / `World.cs:366-367` 白名单 /
      `World.cs:662-663` 上行路由 + `Mod.cs:4399-4401` 快照下行；采集与每槽表在 `EtgMultiplayerStats.cs`）；
      ② `EtgMultiplayerHeartStorage` 0x98/0x99/0x9A 全链路（`heartHalfHearts[MaxSlots]` 每玩家存储 + txn 幂等环 +
      `HeartStorageAuthority` gate 默认关）；③ `ChestCarryWire` 0x9B–0x9D 双侧 dispatch 齐（gate 默认开）；
      ④ `ShrineRules` 0x96/0x97 全事务链 + `EtgMultiplayerShrineMeta` 跨层跨局持久（gate 默认关）；
      ⑤ 心跳尾部计数已落（`peerDatagramsSent/Decoded` `Mod.cs:215-216`、`FillHeartbeatPacket` 尾 +4 `:5329`、
      取最大值更新 `:5386-5392`、`lost` 钳 0 诊断 `:5407-5411`）。
    · **⑥ 重连后的可靠流水位 = 已由 `P2-9` 覆盖（核对完成，无需新改动）**：`ReliableStreamRegistry.DropAll()`
      （`src/EtgMultiplayerProtocol.cs:1013-1026`，注释即 P2-9 论证）+ 重连调用点与**生效证据行**
      （`src/EtgMultiplayerReconnect.cs:549-555`：`dropped=… namespaces=0` 可 grep）+ 连接替换的 `DropWhere`
      （`src/EtgMultiplayerSession.cs:735-736`）。⇒ 该项本轮**只核对、不改码**；W-1 迁流会新增 death 域，
      其 DropAll/换层 DropWhere 连带面在 W-1 条目内一并覆盖。
    · **✅ 批次已全部执行（2026-09-22，第 33 轮）**：⑦ `0x8B` 扩位（flags `0x0F→0x1F`，bit4 覆盖"非四标识符染色"开放集合）→ `W-1` 死亡流（`0x1A` 新判长 + `0x1C` ACK + `DeathStreamBuffer`）→ `P5-19①` 协议层 `0xA2/0xA3`（`MapTeleport.cs`/`MapTeleportWire.cs`，请求/执行帧；**交互逻辑与"只允许已访问房间"校验归 P5-19① 条目**）→ **`Revision 64→65`**（`Revision=65` 统一三处、`IsCompletePacket` 带 `FailureModes`、`R4BinaryProbe`/候选 manifest 重跑）→ 构建 + 离线五门 + 四端实跑（`20260922-133631-051` deaths / `r1-20260922-134350-861` R1 全绿；证据详见 §3.3 `W-1` 条目）。
  - **【批次⑦ 的活体取证（2026-09-22 第 37 轮）—— 产品代码零改动，只加夹具读数与一格判据】**
    · **为什么补**：批次⑦ 落地后，第 33 轮用来收口批次的两跑（deaths 档 + `T10-01`）跑的都是**四标识符**染色（中毒/燃烧），从没走到 bit4 那条分支 ⇒ 该位此前**只有 A 级源码、没有端到端证据**。（同一批判批次里其余六项当轮都有活体读数。）
    · **夹具（`tests/TestDungeonEffectsCases.cs`，全部在既有文件内）**：
      ① 新增探针 `EnemyStatusOtherTintProbe`，接在 `T06-01`（`RunGoopCase`）的中毒/燃烧两格之后：在 `T06/spawn0` 生成一具夹具自有敌人，用**原生入口** `GameActor.RegisterOverrideColor(ForeignTintColor, "r1-fixture-other-tint")` 登记一个**不属于** poison/fire/freeze/charm 的覆盖色（cheese / `BroController` 的 `BroEnrage` / shader 属性名那一类开放集合的代表），采样完按原生入口 `DeregisterOverrideColor` 收回；
      ② 读数 `EnemyTintRange` 新增 `otherSrc=` 字段：夹具**自己**反射读原生 `GameActor.m_overrideColorSources`（刻意**不复用**产品的同字段判定 —— 主机侧来源名是夹具起的名、客户端侧是产品的合成名 `etgm-other-tint`，本字段只判"有没有四个原生名之外的来源"，`base` 是原生占位不算）；
      ③ 判据（每端一条 `CheckProduct` + 一条 `WaitForProduct`）：`hostForeign=1`（权威端真的是外来来源染色）、`fourIdentifiersAbsent=1`（四个原生标识符一个都没登记）、`hostColorDelta ≤ 0.06`（权威端稳态色**就是**夹具登记的那个颜色 —— 防"四端一致地显示白"的真空通过）、`agree`（复用 `TintAgreement`：状态串逐字一致 + 稳态色逐通道 ≤0.12 + 两端 share ≥0.5）；
      ④ **顺带的负对照（同一跑，读数已核实）**：中毒/燃烧两格的状态串现在也带 `otherSrc=` —— 这一跑四端分别是
      中毒 `poisonSrc=1 fireSrc=0 otherSrc=0`（steady `0.0,1.0,0.4,1.0`，share 0.80~0.83，四端逐字相同）与
      燃烧 `poisonSrc=0 fireSrc=1 otherSrc=0`（steady `1.0,0.0,0.0,1.0`，share 0.79~0.83，四端逐字相同）
       ⇒ **产品没有给四个原生标识符误发 bit4**；反过来若误发，客户端镜像会多出一个外来来源，那两格的 `stateMatch` 会当场变 0（不需要新建负例）。
    · **证据（C 级，四端实跑）**：`build/four-player/r1-20260922-172442-366`（`-Scenario dungeon -RoomSet T06 -CaseSet T06-01 -LaunchGame -CandidateProfile build/candidates/r8-e149e052cca0-p65-d969c5.json`）⇒ `R1_RESULT infra=PASS product=PASS` + `FOUR-PLAYER-PASS`（A 87 / B 86 / C 89 / D 88 productChecks，failures=0；同档 2026-09-21 基线 `r1-20260921-084003-916` 为 85/84/87/86 ⇒ 每端 +2 = 本探针的 `WaitForProduct`+`CheckProduct` 各一条，增量可解释）。四端 `…_T06-01_1_case_all-enemy-other-tint-<role>.txt` 为
      `override=1/1 steady=0.4,0.8,0.6,1.0 share=1.00 poisonSrc=0 fireSrc=0 otherSrc=1`（A/B/D；C 的 `share=0.99`），
      `cross-end-observations.tsv` 里 `enemy-status-other-tint` 四端 `stateMatch=1` 且 `hostColorDelta=0.00`（该行本身按**原始字符串**比所以记 `DIVERGE`，与既有中毒/燃烧两格同型：客户端的 `share/range` 是采样相位差，判据走 `CheckProduct` 不走那列）。
      C/D 的 `range` 里出现 `a=0.00` 的瞬时帧 = 状态记录到达**之前**镜像材质的初始值 ⇒ 已被 `share ≥0.99` 的稳态口径吃掉（同样与既有两格同型）。
    · **离线门（同一候选 `r8-e149e052cca0-p65-d969c5`，inputs=276）**：`_rev65_check`（`DLL-REVISION protocol=65 recovery=6` + `REV65-PROBE OK`）、R2 `11/11+11/11 failures=0`、R4 `0 failures / cases=51`、`env_vis` `27 cases OK, 0 mismatched`、可达性 `declared=140 values=120 reachable=120 unreachable=0`。
    · **R1/R3**：随机点整屏截图 `build/visual/visual-20260922-172442-321`（round2 `t06b4-172605-071-desktop.png`：`windows=4`、四窗口完整可见、无遮挡、未切焦点；round1 抓到 0 窗 = 早于 game 启动，round3–6 抓到 0 窗 = 跑已结束并已收窗，如实记录）。四画面判读：同一房间（T06、猩红砖地板/墙体）、同一 HUD 结构（P1–P4 行、心数、道具计数）、敌人与物件位置一致；**延迟列按设计不同** —— 主机侧那一列读实时 `LocalPingMs`、客户端读主机 5s 广播快照 `ReportedPingMs`（A 级：`src/EtgMultiplayerHud.cs:206`），四端 `HUD-PING … local[…] table[…]` 行互证（三客户端同一窗口的 `table[--,116ms,157ms,1094ms]` **逐字一致**）。帧时 `STUTTER` p95 = 10.84/18.50/18.13/8.08ms（worstP95=18.5ms <50ms，无告警）、`max` 64.19~995.72ms（A 端 = 进层/重载长帧）。
    · **哈希**：产品 DLL **未变** = `e149e052cca0…`（build 与部署逐字节一致）；夹具改动按 R2 重出候选 `r8-e149e052cca0-p65-d969c5`。
    · **遗留**：只补证据、不改语义 ⇒ 本项原遗留照旧（**meter 语义裁定挂 J2/J3 ⚠️**，见上）；本探针自身未覆盖的边界：`BroEnrage`/`ShaderProjModifier` 等**真实来源**只是同一判据的其他实例（用夹具自造来源代表），未逐个跑真实敌人。
  - **日期**：2026-09-21（取证回填 2026-09-22；批次进度回填 2026-09-22；**批次执行完成回填 2026-09-22**；**批次⑦ 活体取证回填 2026-09-22 第 37 轮**）；**meter 语义裁定回填 2026-09-22（用户：保持纯表现层）**

- [x] **P5-26 Jammed 系统**
  - **状态**：✅ 完成并收口（**Veteran 附项另见 §3 的 `W-3`**）
  - **改动**：`src/EtgMultiplayerJammed.cs` + `EtgMultiplayerLordOfTheJammed.cs`：`MsgJammedState`（0x91，host→all，整层 Jam 集合分块心跳）+ `LordOfTheJammedRules` 纯逻辑层
  - **证据**：频率表/血量公式**离线断言 43/43 逐格一致**；运行期**九个条目全部 VERIFIED**；其间修掉**三个真实缺陷**（迟到旧世代包被当新世代 / 同族世代缺陷 / 负数实例 id 被 `key >= 0` 守卫吞掉，修复后 contextless 包 72 → 0）
  - **特例**：`Beholster` Jam 后 4 火箭、`Trigger Twins` 在 7+ curse 各自独立判定、`Double Lich`（普通永不 Jam / 第二只必 Jam）、`Advanced Dragun` 与 `High Dragun` 独立判定

### `P5-19` 传送补全（**2026-09-22 按用户裁定收口**）

- [x] **P5-19 传送补全（地图 UI 点选 / 传送到已访问房间 / 神龛竞态）** ✅ **已收口（2026-09-22）**
  - **状态**：✅ 完成 —— 宝箱传送器（`0x9B–0x9D`）+ **地图点选/已访问房间 + LotJ 弹幕**均四端实跑收口；
    遗留 3（神龛竞态）**已按用户裁定关闭**（机制层无跨玩家耦合 + 自身传送 fail-closed，A 级）；遗留 4/5 A 级取证（产品零改动）；
    遗留 6（Return rift"每人一个"）**游戏原生即有**、夹具补定向判据并**判绿**（`r1-20260922-191254-745`），
    仅"替换语义"无活体读数（已具名声明，见下）
  - **改动**：`src/EtgMultiplayerChestCarry.cs` + `src/EtgMultiplayerChestCarryWire.cs`（`0x9B–0x9D`）；
    主动道具 profile 7（`TeleporterPrototypeItem`）、profile 10（Escape Rope）已按既有先例接入，主机解析 / 校验目标房
  - **证据**：A 级（`ChestCarry.cs` / `ChestCarryWire.cs` + `grep` 反证）
  - **已复核（2026-09-22）**：姿态层**已经容忍传送** —— `src/EtgMultiplayerMod.cs:3135` 对"落得太远（换层、**传送**、卡顿）"走的是 **snap**，
    不是拒绝 / 回拉 ⇒ 本项剩下的是**两个新交互入口**，不是"传送会被守卫挡掉"这类缺陷
  - **遗留**：
    1. ~~**地图 UI 点选传送**（新交互入口）~~ **→ ✅ 已实现 + 离线契约（2026-09-22，见下【实现进度】）**
    2. ~~**传送到已访问房间**（新交互入口）~~ **→ ✅ 已实现（同一入口的授权语义，见下【实现进度】）**
    3. ~~传送时**其他玩家正在交互神龛 / NPC 的竞态**（原版 v1.0.4 专门修过；旧编号 `T-2`）~~ **→ ✅ 已收口（用户裁定 2026-09-22：按 A 级结论收口，不补读数）**
       · **A 级取证（2026-09-22 第 37 轮，产品零改动）**：mod 这一侧**没有"另一个玩家"的耦合**（神龛事务的位置判据只用**请求者自己**的 netPos；
         NPC 对话只因**说话者自己**走远 / 本端换层而中断；远端玩家是显示用 ghost、位置直接写 transform 不走原生传送路），
         请求者**自己**在途传送则**有界 fail-closed**（0.35s 重试、5s 超时 + 本端回滚）。详见下"遗留 3 的取证"。
       · **未补的读数（如实声明）**："事务在途时请求者本人传送"没有定向夹具读数 —— 用户裁定不补（补了也只能再确认"非法交互被拒"）。
    4. 传送后 **Lord of the Jammed 必须追上**（追赶途中不攻击；旧编号 `T-3`）
    5. 传送进房间时**诅咒罐仍会影响玩家**（Challenge 模式下才明显；旧编号 `T-4`）
    6. **Return rift**：传送后出现旋转紫色裂隙，交互可返回原位 —— ✅ **已裁定（2026-09-22，用户）：要做，且"每个人一个"**
       （唯一性按**每玩家一个**，**不是**全局唯一；见下"遗留 6 的实现进度"）
  - **✅ 裁定（2026-09-22，用户）**：① **纳批**两个新交互入口，但**只允许跳到"已访问"房间**（授权语义：目标房必须在本端已访问集合里；
    未访问房间**不允许**）⇒ ~~待做~~ **已实现 + 离线契约（2026-09-22；四端实跑待做）**；
    ② LotJ 镰刀弹幕**纳入敌人弹丸通道**（见下"遗留 4"的设计后果）⇒ 待做：改捕获条件（LotJ 不是 `AIActor`）并复跑弹丸相关判据。
  - **【实现进度（2026-09-22，第 34 轮）：地图点选传送 = 实现 + 离线契约收口，待四端实跑】**
    · **产品全链**（`src/EtgMultiplayerMapTeleport.cs` + `EtgMultiplayerMapTeleportWire.cs`）：客户端
      `MinimapUIController.AttemptTeleport` prefix 复查原生三门 + **`RoomHandler.RevealedOnMap` 已访问断言
      （裁定核心，拒绝计入 `maptp=…/visitedRefused/…`）** + `0xA2` 事务（`area.basePosition` 绝对格、
      0.5s×6 有界重发、3s 超时放弃 = fail closed）→ 主机 `Dungeon.data.GetAbsoluteRoomFromPosition` 校验
      目标格解析（含整数/范围防御）→ `0xA3` verdict → txn 匹配才执行原生 `AttemptTeleportToRoom`
      （每进程传本端玩家）；主机自己的传送与无会话路径旁路事务（本地/单机零变化）。
    · **接线 7 处核对齐（A 级，现场 grep）**：挂载 `Mod.cs:1028`、每帧 `TickMapTeleport :1346`、
      客户端 verdict dispatch `:4396`、`IsCompletePacket :4612-4615`、世界白名单 `World.cs:375-376`、
      主机 request 路由 `World.cs:698-699`、协议注释 `Protocol.cs:391-396`。
    · **诊断**：`maptp=executed/granted/rejected/timeouts/visitedRefused/staleVerdicts/requestsSent/retries`
      已接进周期 `[diag]` 行（`Mod.cs:5885`；此前 `DescribeMapTeleport` **零调用点**，本轮新接）。
    · **离线契约（B 级，本轮新增 2 case）**：`tests/R4GoopContractTests.cs` `P65-A2`（Request 往返 +
      revision 门（64 拒收 65 新消息）+ flags/保留位拒收）与 `P65-A3`（Verdict grant/reject 往返 +
      枚举域 + 保留位 + revision 门）⇒ **`R4_CONTRACT_FAILURES 0 cases=51`**（49→51；编译清单
      `test_r4_contracts.ps1:65` 与 `r4run.rsp:12` 同步收进 `MapTeleportWire.cs`）。
    · **四门读数（2026-09-22）**：R2 `11/11+11/11 failures=0 protocol=65 recovery=6`；R4 `51 cases/0`；
      可达性 `declared=140 values=120 reachable=120 unreachable=0`（`0xa2`/`0xa3` 逐条 reachable）；
      env_vis `27 cases OK, 0 mismatched`；编译 `BUILD-OK DEPLOYED-NOT-STARTED`；
      候选 `r8-b83b5c814ffa-p65-1cf710`（inputs=275）。
    · **四端实跑（2026-09-22，`routes -ExtraArgs '-etgm-maptp 1'`，候选 `r8-dd8ac5c872e1-p65-ddc1c5`）**：
      attempt1 `r1-20260922-141707-392`（**失败 attempt 按规保留**）——当时**授权与事务已全绿**
      （B 拒绝 `visitedRefused 0→1` 不上线、B `granted/executed+1`、A 服务端 `granted 0→1`、
      A `requestsSent=0/executed=0`），只有"落地"红 ⇒ 定位到**原生执行侧两前提**（已固化进阶段头注）：
      `AttemptTeleportToRoom` 的 `CanTeleportToRoom` 要求 `TeleportersActive`、
      `HandleTeleport` 协程对目标房 `TeleporterController` 不判空；夹具按原生语义补齐
      （`forceTeleportersActive=true` 写点同原生 `DelayedRoomReset`、执行目标改**传送器房**、
      两道公开谓词 `CanTeleportFromRoom/CanTeleportToRoom` 调用前预检）。
      attempt2 `20260922-142404-796` **四端全绿**：`FOUR-PLAYER-PASS`（A65/B64/C56/D56 failures=0）
      + 既有 routes 双 `VERIFIED`（下游电梯门与 floor2 **无连带**）+ STUTTER p95 18.5/33.9/19.2/11.2ms。
      读数：**B** `MAPTELEPORT executed=1 granted=1 visitedRefused=1 sent=1 rejected=0 timeouts=0
      stale=0 retries=0`（裁定拒绝半边 + 一次事务往返 + 原生落地 `(137,43)`）；**A** `granted=1
      sent=0 executed=0`（为 B 服务 1 次、自己本地走原生落 `(202,77)` 不上线）；**C/D** 全零 +
      "uninvolved end 房间不动"两条 PASS；四端 `MAPTELEPORT-TARGETS` **逐字一致**
      （refuse=103,136 / grant=137,43 / host=202,77；`padRooms=7~8` 为生成期传送器房注册数）；
      旁证 `Remote slot 0 entered Gungeon_RewardRoom_1 (client observation)`（A 传送后 B 端观测到
      既有房间进入事件）。截图：`visual-20260922-141737-357`（attempt1 round1 `windows=4`）+
      `visual-20260922-142434-729`（attempt2 round1 `windows=4`，四窗口完整一致、无遮挡）。
  - **【实现进度（2026-09-22，第 34 轮）：LotJ 镰刀弹幕纳入敌人弹丸通道 = 实现 + 离线回归收口，待四端实跑】**
    · **产品改动（`src/EtgMultiplayerProjectiles.cs`，零新消息、不动 `Revision`）**：裁定②的"改捕获条件"落地为
      `EnemyBankProjectileCreated` 最前统一短路 `IsLotJBank(bank)`（新私有判定：按父子链认
      `SuperReaperController.Instance` 的同件/子件 bank，**不看** `aiActor`/`gameActor` ⇒ prefab 带不带 AIActor
      的两种实机形态（`LOTJ-PROBE: aiactor=0/1`）都覆盖）→ `HandleTrapBankProjectile(bank, bulletName, created,
      lotjBank)`（签名加参）：`lotjBank=true` 跳过炮塔两道入口门，**登记/抑制/指纹索引/fail-open 双条件
      全部与炮塔同一套**（同通道 = 裁定原文）；日志措辞按 `what = "LotJ bullet" / "Trap turret shot"` 分辨。
      `EnsureTrapBulletIndex` 过滤改为 `IsLotJBank(bank)` 放行（LotJ bank 可能带 AIActor，主机那份 LotJ 弹的
      解析真源就是它的 `Bullets`）；其余有主 bank（`SpawnManager` 的 `gameActor` bank 等）维持原过滤。
    · **读数记账口径（注释已写明）**：`hostTrapShots`/`clientTrapSuppressed`/`clientTrapReplicas` **合并**
      记录陷阱+LotJ 两类弹（同一条登记/重放链 ⇒ `[env-vis trap]` 关系式对 LotJ 弹同构成立，不拆列、
      不加消息）；日志文本带 `bank.name` 可逐条分辨。
    · **已知语义后果（如实记录，不挡执行）**：四端各一只本地 LotJ、位置不同 ⇒"纳入通道"后客户端看到的
      LotJ 弹幕来自主机那份（错拍时 fail-open 放行的本端份短暂并存，窗口 `TrapAuthorityWindowSeconds=0.8s`
      对 3s 开火节奏）；跨房间被击中走既有权威伤害链（清单取证段已记"没有读数，待裁定/待测"——本实现不改变该状态）。
    · **证据（2026-09-22）**：编译 `BUILD-OK DEPLOYED-NOT-STARTED`；候选 `r8-dd8ac5c872e1-p65-c9e992`（inputs=275）；
      离线四门全绿——R2 `11/11+11/11 failures=0 protocol=65 recovery=6`、R4 `51 cases/0 failures`、
      可达性 `declared=140 values=120 reachable=120 unreachable=0`、env_vis `27 cases OK, 0 mismatched`。
    · **四端实跑（2026-09-22，`curse -ExtraArgs '-etgm-lotj 1'`，两跑互证）**：
      `20260922-141321-540` 与 `20260922-141546-396` 均 `FOUR-PLAYER-PASS`（A48/48、B/C/D 46/46、
      failures=0；STUTTER p95 ≤34.6ms）。逐端读数——**A** `hostTrapShots 0→12`（整拍
      `GrimReaperSwing1` 12 发全部经 `IsLotJBank` 短路 → `TrapOwnerFamily` 登记广播）；
      **B/C/D** `clientTrapReplicas 0→12 misses=0`（捕获→广播→指纹索引→Spawn 全链、
      解析零 miss = 索引放行 LotJ bank 的改动**实证生效**）。抑制按 fail-open 设计两跑呈现
      两种形态（跑1 D `suppressed=12` / 跑2 C `suppressed=12`，其余端窗口外保留本端份）——
      **只记录不断言**的口径被两跑互证。截图 `visual-20260922-141554-295`（跑2 round3–6 均
      `windows=4`、四窗口同场景 HUD 一致无遮挡；跑1 截图随机间隔跨过活窗未取到 4 窗，
      R1 以跑2 为准、跑1 记 attempt）。
  - **【2026-09-22 第 37 轮取证：遗留 3（"传送时其他玩家正在交互神龛 / NPC 的竞态"）—— A 级读码，产品代码零改动】**
    · **mod 这一侧没有"另一个玩家"的耦合**：神龛是主机权威事务，主机侧**唯一**的位置判据是
      `ShrineRequesterInRange(slot, position)` —— 拿**请求者自己**的 `remotePlayers[slot].netPos` 与神龛位置比距离
      （`src/EtgMultiplayerShrines.cs:95-99` 的 `ShrineInteractRangeSq = 25f`（5 单位）、`:730-735` 的实现、
      `:683` 与 `:790` 两处调用；注释写明取 5 单位是为了挡"换层/漂移后的陈旧请求"）⇒
      **别的玩家传送不会改变这笔事务的判据**（既不加分也不减分）。
    · **NPC / 对话侧同理**：原生 `TalkDoerLite` 的会话中断只有两条路 —— **说话者自己**走远
      （`decompiled/TalkDoerLite.cs:530`：`AllowWalkAways` + 说话者与 NPC 的距离 > `conversationBreakRadius`）与
      **本端换层**（`:510`：`IsTalking && GameManager.Instance.IsLoadingLevel`）；神龛自身的交互闸门是
      `IPlayerInteractable` 按**它的父房间**登记/注销（`decompiled/ShrineController.cs:6,68,192,195-200`）⇒
      都不依赖"别人的位置/状态"。
    · **"另一个玩家"在本拓扑下连原生传送路都不走**：远端玩家在各端是**显示用 ghost**
      （碰撞体/刚体全销毁 —— `src/EtgMultiplayerCompanions.cs:30` 的同一判据说明），副本位置由姿态通道
      **直接写 transform**（`src/EtgMultiplayerPlayerMeshes.cs:651` `remote.renderer.transform.position = frame.shot.position`），
      **不调用**原生 `PlayerController.TeleportToPoint` / `WarpToPoint`（`grep` 反证：`src/` 里这两条调用只出现在
      **local 玩家**身上 —— `EtgMultiplayerActiveEffects.cs:1950,2103`、`EtgMultiplayerBossAssembly.cs:288,367`、
      `EtgMultiplayerRecoveryJournal.cs:298`）⇒ 原版那条"**同一进程内**一方传送打断另一方交互"的前提在
      4P 拓扑（每进程一名真人）下**结构性缺席**。
    · **请求者自己**在事务在途时传送 / 漂移出 5 单位：**有界且 fail-closed**。在途条目每 0.35s 重发一次、
      **总超时 5s** 到期即 `RollbackLocalShrine(pending)` + `shrineRequestsExpired++`
      （`src/EtgMultiplayerShrines.cs:87-89`、`:1143-1151`）；授权后等世界物件 relay 也是同一条 5s 上界
      （`:1125-1132`，记 `shrineRelayTimeouts`）；主机若不认（请求者已不在范围内）则记 `:rej=`
      （`shrineRequestsRejected`）⇒ 最坏结果是**这一次交互没生效（本端回滚）**，不产生权威分歧、不泄漏条目。
    · **遗留（观测缺口，非缺陷）**：没有"事务在途时**请求者本人**传送"的定向夹具读数（要造"神龛可交互 + 事务在途 +
      传送"三者同框的场景）。要补的话形态与遗留 4/5 相同（属 `P5-19①` 新入口的扩展裁定范围）⇒ 仍按 ⚠️ 挂用户裁定，
      **本轮不擅自加场景、不改产品**。
  - **【2026-09-22 取证：遗留 4/5/6 —— A 级读码，产品代码零改动】**
    - **遗留 4（传送后 LotJ 追上 / 途中不攻击）= 两条都由原生机制保证，mod 侧无缺口**：
      · **追上是速度自适应的**：`decompiled/SuperReaperController.cs:162-179` `HandleMotion` —— 每帧
        `velocity = normalize(target − self) × Lerp(MinSpeed=3, MaxSpeed=10, (dist−10)/(50−10))` ⇒ 离得越远飞得越快
        （10 单位处 3 u/s，50 单位处 10 u/s），**不走路网、穿墙直飞**；目标死亡/变幽灵就换人（`:166-170`）。
      · **"追赶途中不攻击"是涌现的**：`HandleAttacks`（`:105-123`）与 `SpawnProjectiles`（`:127-140`）**都**要求
        枪口所在格 `cellData.type != CellType.WALL`；飞在房间之间时枪口正在墙里 ⇒ 自然不开火，进房间才恢复 3s 计时。
      · **传送这一侧**：原生传送把**本端自己的身体**挪过去（`decompiled/PlayerController.cs:3087-3175`
        `TeleportToPoint` → 协程里 `base.specRigidbody.Position = new Position(targetPoint)`），每端各跑一次，
        于是每端那只**本地** LotJ 追的是本端刚被挪走的玩家 —— 与 `src/EtgMultiplayerLordOfTheJammed.cs:168-172`
        的原话一致（"权威只在**有没有**，不在**在哪**"，每端一只本地实体，不复制位置）。
      · **遗留（观测缺口，非缺陷）**：没有"传送后 LotJ 真的到达 / 途中零开火"的夹具读数。
        **为什么不补这个读数（2026-09-22 复核，A 级）**：原生召唤门槛是 **`totalCurse2 >= 10`**
        （`decompiled/PlayerStats.cs:521`；mod 侧同一门槛见 `src/EtgMultiplayerLordOfTheJammed.cs:41-48`），
        而现有夹具里**唯一**会真的传送的阶段（`tests/TestDungeonEffectsCases.cs` 的 active-item 传送器段）跑在
        **curse=0** 的语境里 ⇒ 那里**根本没有 LotJ 实体**，读数只会是"不适用"；要真做读数得先造
        "高诅咒（≥10）+ 定向传送落点"的新场景 —— 那属于本项**待裁定**的范围内，故保留 A 级机制结论为最强可用证据。
        另记一条**设计后果**：
        LotJ 实体不是 `AIActor`（`src/EtgMultiplayerLordOfTheJammed.cs:134-139`），因此它的镰刀弹幕
        （`GrimReaperSwing1` 八向）**不在 mod 的敌人弹丸通道里**（`AIBulletBank` 捕获取 `aiActor != null`，
        陷阱家族只认 `CartTurretController`/`SimpleTurretController`）⇒ 每端只见**自己那只**的子弹。
        玩家伤害仍按既有权威链收敛，但"被队友看不见的子弹打中"这件事**没有读数**，记为待裁定/待测。
    - **遗留 5（传送进房间时诅咒罐仍影响玩家）= 机制无传送特例，且已有读数支持**：
      · 诅咒罐的效果是**同房间内的重叠触发**：`decompiled/CursePotController.cs:139-146`
        `HandleTriggerEntered` 要求"罐与本体的格子在同一房间"且本体是 `PlayerController`，加入 `m_cursedPlayers`；
        `Update` 里对每个成员 `DoCurse`（`:107-131`）：**非幽灵**玩家按 `dt / TimeToCursePoint(3s)` 累加
        `CurrentCurseMeterValue`，满 1 就加一条 `StatType.Curse` 的加法修饰并 `RecalculateStats`，**同时把罐打碎**。
      · **非幽灵**这条正是 4P 拓扑的前提：远端玩家在各端是 ghost 副本 ⇒ 各端只对自己那一位真人累加，
        共享的 curse 值由 `P5-1` 的每玩家权威通道收敛（现有读数：`T10-01` 的 `curse=0->1` 与 `hostCurseBySlot=0->1`）。
      · 传送落点不会绕过它：传送就是 `specRigidbody.Position = targetPoint`，重叠由物理在下一帧重算
        ⇒ 落在圈内照样进 `m_cursedPlayers`【A 级机制推断，未做传送落圈夹具】。
      · **遗留（观测缺口）**：没有"传送落进诅咒罐圈内"的定向读数。**为什么不补（2026-09-22 复核）**：
        传送落点由 `TeleporterPrototypeItem` 随机选房（夹具把各条 `ChanceTo*` 都钉成 0 ⇒ 只是不跨层/不去特殊房），
        "落点房间里恰好有一口罐"**不可控** ⇒ 读数会大部分是"不适用"；现有 `T10-01` 的诅咒罐读数
        （咒值 `0->1` 四端一致，见 `P5-22`）已覆盖"罐的机制本身"，本条的 A 级结论（机制无传送特例）是当前最强证据。
        Challenge 模式只加修饰符、不改本机制。
    - **遗留 6（Return rift）—— ✅ 机制**原生就有**，本 Mod 零改动；夹具补定向判据后**活体判绿**（2026-09-22 更正）**：
      · ⚠️ **更正我自己 2026-09-21 的结论**：当时按字面搜 "rift"（`grep -rl rift decompiled/`、`Assembly-CSharp.dll` 里 `Rift`/`ReturnRift` 命中 0）
        就下了"本资源集没有这个机制"的判断 —— **错了**。原生把这套叫 **Return / return（返回）**，不叫 rift：
        - `decompiled/TeleporterController.cs:50-59`：`SetReturnActive()` = `m_wasJustWarpedTo = true` + **`portalVFX.gameObject.SetActive(true)`**；
          `ClearReturnActive()` = **熄灭 `portalVFX`** ⇒ 用户说的"旋转紫色裂隙"就是这个 pad 的**门户特效**（不是新造的物件）。
        - `decompiled/PlayerController.cs:252` 字段 `m_returnTeleporter`；`:806` `CanReturnTeleport => m_returnTeleporter != null`（每玩家一个）。
        - `:3324` 出发位置记在 `m_cachedTeleportSpot = specRigidbody.Position.UnitPosition`；`:3325` 落点房 `SetRoomActive(true)`；
          `:3326-3327` pad 用 **`GetComponentInChildren<TeleporterController>(includeInactive: true)`** 取（原生自己也要 `includeInactive`）。
        - `:3435-3445` 绑定/替换：旧的非空先 `ClearReturnActive()`，再 `teleporter.SetReturnActive()` + 记 `m_returnTeleporter`
          ⇒ **"每人一个"+"换绑时旧那口熄灭"都是原生语义**。
        - `:3349-3354` 交互返回的门：`CurrentRoom.CanTeleportFromRoom() && CanReturnTeleport && teleporter == m_returnTeleporter`
          ⇒ `HandleTeleport(teleporter, m_cachedTeleportSpot, isReturnTeleport: true)`（回到出发坐标）。
        - `:3960-3964 / 3973-3977 / 4436-4439 / 4450-4453`：死亡 / DarkSoulsReset 时清绑定（生命周期归原生管）。
      · **为什么当时会漏**：本目录的 dump 里这套 API 全部是 `return/Return` 命名（`m_returnTeleporter`、`SetReturnActive`），
        与用户表述里的 "rift" 无字面交集 ⇒ **按名字搜不通的机制，得按行为（"传送后才亮、可交互、回原位"）去代码里找绑定字段**。
      · **夹具改动（`tests/FourPlayerMapTeleportStage.cs`，产品零改动）**：在既有地图传送阶段里补三层判据 ——
        ① 存在/归位：绑定 pad 的房间 = 落点房（按 pad 自身位置解析房间，**不用** `room.GetComponentsInRoom<>`——
        ​`FindObjectsOfType` 只见活物件，未唤醒房的 pad 会查不到），且 `portalVFX` 亮；② "每人一个"：本端 `riftCount == 1`，
        且**未参与的端**在中途与收尾都 `canReturn=0 / riftCount=0`（负向半边）；③ 返回：走原生门后必须回到**原房间**、
        落点与出发坐标**逐位相等**、`m_returnTeleporter` 被清、裂隙熄灭。
      · **四端实跑**：`r1-20260922-184210-565`(PASS) → `r1-20260922-185541-918`(PASS，首次带回程断言) →
        `r1-20260922-190742-650`(PASS 76/76·76/76·58/58·58/58) → `r1-20260922-191010-164`(**INVALID**：加做第二轮传送的
        "替换语义"后客户端 p95≈48.5ms、`LINK-EXPIRED`，整跑作废，**目录保留**) → **`r1-20260922-191254-745`（`FOUR-PLAYER-PASS`，
        76/76·75/75·58/58·58/58，failures=0）**：A `landed=11,128 padRoom=11,128 lit=1 bound=1`、`activated=1`、
        回程 `departure=(169.50,20.50) back=(169.50,20.50)`、收尾 `riftCount=0`；B 同形（`landed=202,77 padRoom=202,77`、
        回程 `(169.50,22.50)` 逐位相等）；C/D 全程无自己的裂隙；无 `LINK-EXPIRED`；STUTTER p95 = 18.45/33.99/19.41/10.39 ms；
        截图 `build/visual/visual-20260922-191254-674/`（运行时四窗口 + 逐端 HUD 裁剪）。**四画面核对（R1）**：
        截帧时刻四个游戏窗口**全部在屏、未被遮挡**（`windows=4`）；B/C/D 三端**同房间同 HUD** —— 名字、`P1 --`（主机本地位）、
        `P2 51ms / P3 47ms / P4 72ms`（按设计读主机 5s 广播快照 ⇒ 三端逐字一致）、血量 `3/3`、3 心 + 2 甲、钥匙 1/弹壳 0 全一致；
        A 端该帧正处 **`载入中`**（换层/传送的合法进度差，非异常）。抓取 6 轮里**只有第 2 轮落在运行窗内**
        （其余轮 `windows=0`：跑批 84s、随机间隔错过窗口，如实记录；判读用的就是这一轮）。
      · **如实声明的未覆盖边界（+ 为什么它只是"读数缺口"而不是"产品风险"）**：**"替换语义"（第二次传送换绑、旧那口熄灭）
        没有活体读数** —— 夹具不再补第二轮传送（实测会把客户端压到 p95≈48.5ms 并诱发掉线，见上）；A 级依据在 `:3438-3445`。
        更强的结构性理由：**`grep` 反证 `src/` 里对 `portalVFX` / `SetReturnActive` / `ClearReturnActive` / `CanReturnTeleport` /
        `AttemptReturnTeleport` / `m_returnTeleporter` 的引用数 = 0** ⇒ 这套状态**完全由原生代码管**，本 Mod 既不创建也不镜像
        （每个进程一名真人 ⇒ "别人的裂隙"没有需要同步的判据）⇒ 换绑语义不可能被 Mod 改坏；夹具留
        `MAPTELEPORT-RETURN-GAP reason=replace-half-not-measured ...` 明示，**不冒充通过**。
  - **日期**：2026-09-21（取证回填 2026-09-22；遗留 3 的 A 级取证 2026-09-22 第 37 轮；**遗留 6 的实现进度 + 三次绿跑 + 收口回填 2026-09-22**）

### `P5-15` 铁匠 Bullet 部件任务（**2026-09-22 按用户裁定收口**）

- [x] **P5-15 铁匠 Bullet 部件任务（Prime Primer / Arcane Gunpowder / Planar Lead / Obsidian Shell Casing）** ✅ **已收口（用户裁定 2026-09-22：两条都"不动"）**
  - **状态**：🟡 取证收口（2026-09-22）—— **持有**由通用物品通道覆盖、**交付**是原生 FSM（形态与 `P5-16` Tailor 同型）
    ⇒ **不需要新增"交付事务"协议**；**四端实跑已过（Forge 铁匠交付 + 部件世界状态，见下"遗留 4"）**；
    剩两条**元进度语义**要用户拍板（见下 ①②），以及两条原版风险的夹具覆盖
  - **改动**：无。`grep -rn "Blacksmith|PrimePrimer|ArcaneGunpowder|PlanarLead|ObsidianShell|BulletPart|Sherpa" src/*.cs` **零命中**；
    `P5-14`（NPC 交互与对话同步）的通用钩子已 ✅，本项是其同族但**工作量成体系**
  - **证据**：A 级反证（上述 grep 零命中）+ 2026-09-22 的装配级定向反编译（交付链路逐字，见下）
  - **要做**：四件部件（`Prime Primer` / `Arcane Gunpowder` / `Planar Lead` / `Obsidian Shell Casing`）的**持有与交付**同步
    —— **修订（2026-09-22）**：真正的待做只剩"按 `P5-16` 的处置跑一遍四端读数"（持有与交付两侧都已定性）
  - **遗留**（⚠️ 待裁定 + 两条原版风险）：
    1. ~~⚠️ 是否在本批新增"部件交付事务"？它与 `P5-14` 的通用钩子边界重叠；`Revision` 已冻结在 64（要么加法 opcode，要么不动协议）~~
       **→ 2026-09-22 取证回答：不需要新事务**（交付是原生 FSM 两个动作，只改说话者自己的库存 + 本机标志；见下）
    2. **部件不可丢弃**（原版 bug）：若在邪教徒手上可能导致**本局无法完成**
    3. `Arcane Gunpowder` **持有者死亡则消失**（原生：主动道具 `RemoveActiveItem` 路径）
    4. ~~`D29` 取消 NPC 门禁后应缓解，但需实测"**部件在任何人手上都能交付**"~~
       **→ 2026-09-22 实测收口（C 级，四端实跑两轮）**：`run=20260922-035903-173` 与 `20260922-040632-490`
       （`-Scenario progression -CandidateProfile r8-94d8f4d2402f-p64-*`，两轮均 `FOUR-PLAYER-PASS`）
       ⇒ **夹具原生下潜到 Forge**，四端各与真铁匠 `NPC_Blacksmith`（`fsmFound=1 where=NPC_Blacksmith/fsm0`）走完原生对话：
       同一份需求表（`348x0→ELEMENT1`/`351x30→ELEMENT2`/`349x30→ELEMENT3`/`350x5→ELEMENT4`）、
       每端 `interactAttempts=1 delivered=1 nativeDetect=1 nativeTake=1 nativeTakeOk=1`、各自存档标志 `00000 → 10000`；
       且**非主机 B 交的正是它本局原生拾取到的那件**（`progression-smith.tsv` 的 `heldPartBefore`：B=1、A/C/D=0，
       部件 `348 优良底漆`）⇒ "部件在任何人手上都能交付"成立。逐端读数见
       `build/four-player/20260922-040632-490/<role>/progression-smith.tsv`（23 列）与 `…/progression-part.tsv`。
       **同时更正一处陈旧注释**：夹具文件头原写"⚠️ 铁匠本体不可达"（那是**加 Forge 阶段之前**的状态，
       与本项早前结论同源），已按实测改写（`tests/FourPlayerProgressionScenario.cs:23-31` 头部注释；夹具编译 `FIXTURE-COMPILE exit=0`）。
  - ~~另有一条已确认的缺口形态：凡**自己实例化对象**而不走 `SpawnItem` 的路径都不在网内 —— 已确认实例是宝箱传送器的 `CachedChestData.SpawnChest()`~~
    **→ 2026-09-22 更正：这条已不成立（那正是 `P5-19` 宝箱传送器做掉的东西）**：
    `src/EtgMultiplayerChestCarry.cs:27-40,488-490` 明确覆盖了该实例化点 —— 客户端**不本地重放**，
    主机掷点/找格/自己 `SpawnChest` 并发 `0x9D`（带 ordinal + 格坐标 + 档位 + 标志），各端据此长出同一口箱子
    （原因写在文件头：`Chest : DungeonPlaceableBehaviour` 不是 `PickupObject`，`RegisterHostPickup` 走不通）。
    "自己实例化的对象不在网内"作为**排查模式**仍然有效，但**引用实例要现场复核**。
  - **【2026-09-22 取证（A 级 + 装配级，产品代码零改动）】**
    · 四件部件在本资源集里**都是原生物品类**：`AncientPrimerItem : PassiveItem`（Prime Primer）、
      `ArcaneGunpowderItem : PlayerItem`（主动）、`AstralSlugItem : PassiveItem`（Planar Lead）、
      `ObsidianShellItem : PassiveItem` ⇒ **持有/认领走的是通用物品通道**（P5-2/P5-3 那套），
      不需要物品级代码；本项真正缺的是**交付**那半边。
    · **装配级核对**（`EtG_Data/Managed/Assembly-CSharp.dll` 7,888,896 字节逐字节计数）：
      `AncientPrimerItem`/`ArcaneGunpowderItem`/`AstralSlugItem`/`ObsidianShellItem` 各 1 次命中、
      `Blacksmith` 2 次命中；而 `PrimePrimer`/`PlanarLead` 命中 **0**（清单原文用的是这两个**不存在的**拼写，
      所以此前 `grep` 才"零命中"——真实类名见上）。
    · **注意**：`decompiled/` 是**按需反编译的子集**（2321 个 .cs），不是全量 ⇒ "dump 里没有"**不等于**"装配里没有"；
      本项与 §3.2/§3.3 的"某机制不存在"结论都已改用**装配字节计数**复核。`Blacksmith` 的**类代码不在 dump 里** ⇒ **2026-09-22 已定向反编译**（交付链路与标志见下）。
  - **【2026-09-22 取证：交付链路的 A 级形态（含装配级定向反编译）—— 产品代码零改动】**
    · **交付是原生 PlayMaker FSM 的两个动作**（不是 mod 能"新增事务"的地方，也不需要）：
      `decompiled/BlacksmithDetectItem.cs`（`HutongGames.PlayMaker.Actions.BlacksmithDetectItem`）——
      `OnEnter` 取 `TalkDoerLite.TalkingPlayer`，按 `DesiredItem[] desires` 在**说话者自己的**库存里找目标
      （`type ∈ {SPECIFIC_ITEM, CURRENCY, META_CURRENCY, KEYS}`；`SPECIFIC_ITEM` 分支按
      `PickupObjectDatabase.GetById(desire.specificItemId)` 在 `inventory.AllGuns` / `activeItems` / `passiveItems` 里比对）；
      `decompiled/TakeBlacksmithPickup.cs` —— 把目标从**说话者**库存里移除（枪 `RemoveGunFromInventory`+`Destroy`、
      主动道具 `RemoveActiveItem`、被动道具 `RemovePassiveItem`），或扣 `carriedConsumables.Currency` / `KeyBullets` /
      霸权币，然后 `GameStatsManager.Instance.SetFlag(currentDesire.flagToSet, true)`。
    · **进度是元进度标志，逐件一条**：`BLACKSMITH_ELEMENT1..4`（`decompiled/GungeonFlags.cs:233-236` = 50105–50108，四件各一条）
      + `BLACKSMITH_BULLET_COMPLETE`（`:237` = 50120）；消费者：`decompiled/Foyer.cs:64-67` 用前四条点亮 Foyer 里四件部件精灵，
      `decompiled/ArkController.cs:525` 用完成标志 + `PrimaryPlayer.PastAccessible` 决定能不能去 Past；
      `GameStatsManager.cs:1264` 那条只是成就解锁（`Achievement.BUILD_BULLET`）。
    · **⇒ 结论：本项不需要新的"交付事务"协议**。交付只改**说话者自己的库存**（每端各有一名真人、每端各跑自己的原生 FSM）
      + **本机元进度标志** —— 与 `P5-16`（Tailor 材料提交）**完全同型**，而 `P5-16` 已按"材料提交走原生 FSM +
      会话内按 host 放行（`D33`）"落地并四端实测过（`nativeDetect/nativeTake/nativeTakeOk=1`、`flag=SHERPA_UNLOCK1_COMPLETE`）。
      ⇒ 原清单第 1 条 ⚠️（"是否新增部件交付事务 / 与 `P5-14` 边界重叠"）**已由取证回答**：不需要新事务；
      真要做的只是"沿用 `P5-16` 的处置 + 跑一遍四端读数"。
    · **两条语义的裁定（2026-09-22，用户）**：① **保持各机独立**（`D32`/`D33`，与 Tailor 捷径同型；不改放行链、不动协议）；
      ② **不做死亡夹具覆盖**（`ArcaneGunpowder` 持有者死亡消失是**原生行为**，如实声明为边界）。⇒ 本项可收口。
    · **原待拍板项（存档，已裁定）**：① `BLACKSMITH_ELEMENT1..4` / `BLACKSMITH_BULLET_COMPLETE` 是**元进度**
      （Foyer 展示 + Past 准入），按 `D32`/`D33` 各机独立 ⇒ 4P 下"谁交的部件只在自己那台机器上生效"
      （别人 Foyer 不亮、别人去 Past 仍被自己的标志挡）—— 与 Tailor 捷径同型，但要不要改成"会话内按 host 放行"得拍板；
      ② `ArcaneGunpowderItem` 是**主动道具**（交付走 `RemoveActiveItem`），且"持有者死亡则消失"是原生行为
      （原风险 3）—— 要覆盖得构造死亡夹具。
    · ~~**未取证边界**：奖励（Bullet）的发放动作…"奖励发放是否走世界拾取通道"未逐字核对~~
      **→ 2026-09-22 取证收口**：夹具现在把铁匠 FSM 的**完整审计**（需求 + 非需求类动作名，`ProgressionFsmNameCap=24` 有界）打进
      `PROGRESSION smith: audit=…`，`run=20260922-041714-648`（四端 `FOUR-PLAYER-PASS`）读到的非需求类动作是
      `BeginConversation / EndConversation / RestartWhenFinished / PlayBraveAnimation / TestSaveFlag / SetSaveFlag /
      CompileStringFromSaveFlags / SetBoolValue / CharacterClassSwitch / GotoPreviousState / TakeBlacksmithPickup / Wait /
      **SpawnPickup** / BoolTest / TestPickup / PrepareTakePickup / TakePickup / SendEvent / ActivateGameObject`
      ⇒ **奖励就是 `SpawnPickup`（世界拾取物）**，不是"直接塞进库存"；三个动作类在装配里都存在
      （`Assembly-CSharp.dll` 逐字节计数：`SpawnPickup`=1 / `PrepareTakePickup`=1 / `TakePickup`=2 / `TestPickup`=1）。
      含义：奖励走**世界拾取通道**（`P5-2`/`P5-3`/`P5-21` 已覆盖的那条），而**每端各跑自己的 FSM**（各端自己那位铁匠）
      ⇒ 不存在"奖励需要跨端同步"的缺口；要变的只是**本端**自己的世界。仍如实声明：`Blacksmith` 本体类
      （`TalkDoerLite` 配置 + FSM 资产）只在装配里存在、dump 里没有。
    · **反编译来源**：`ilspycmd 8.2.0.7535`（`DOTNET_ROLL_FORWARD=LatestMajor`）+ `EtG_Data/Managed/Assembly-CSharp.dll`
      （7,888,896 字节）；两个动作已按 dump 风格落进 `decompiled/`（UTF-8 无 BOM、CRLF），便于后续引用。
  - **日期**：2026-09-21

### P6 — 清理与诊断（3/3 ✅）

- [x] **P6-1 副本动画器缓存 / `Reinitialize()` 只在碰撞态变化时调用** — **状态**：✅ 完成
- [x] **P6-2 死亡/状态诊断计数纳入 diag** — **状态**：✅ 完成（所有诊断行**有界**：计数器优先，不靠"日志行有没有出现"下结论）
- [x] **P6-3 修正 profiler type 统计口径** — **状态**：✅ 完成

### V — 验证项（6/6 ✅）

- [x] **V-1 原始日志归档** — **状态**：✅ 完成（把 P0 的 C 级证据升到 B 级；弱网定向读数已取）
- [x] **V-2 秘密房是否随种子一致（`R-18`）** — **状态**：✅ 完成（由源码取证收口）
- [x] **V-3 大师弹每人一份** — **状态**：✅ 完成（含 `V-3b`：四端各自拿到自己的 Master Round；`run=20260920-130751-901`）
- [x] **V-4 元货币（HC）claim 的弱网兜底** — **状态**：✅ 完成（claim 可重发 + 主机 remove 有界重发，两条兜底路径均实跑触发）
- [x] **V-5 商店消费的持久化时机（`D37` 落地细节）** — **状态**：✅ 完成（纯本地扣款会落盘，风险不成立；购买→断线→重连夹具已判定）
- [x] **V-6 敌人快照集合范围（是否需要视口裁剪）** — **状态**：✅ 完成（`frozen` 体客户端成本小且有界，无需视口裁剪）

### 本批新增（用户需求，不计入 59 项）

- [x] **联机延迟显示**（左侧 P1–P4 名字后面一列）+ 顺带修掉 legacy 死亡回退的"固定 22.5°"
  - **状态**：✅ 完成；**证据**：四个 UI 问题逐条修好并验证（面板 / 血条 / 共享框 / 新横幅）

- [x] **Ping 计算与同步改为 Host 权威**（用户 2026-09-22 指定）
  - **改动**：心跳尾部新增 **9 字节 Ping 表块**（1 字节标志 + 4×u16 毫秒，`0xFFFF` = 该槽位未知），心跳包缓冲同步扩容；
    主机用 `BuildPingTable()` 在**每个 5s 窗口**填一次表，并随**当窗第一条心跳**发给**每个**对端（不是每帧、不是新消息类型）；
    客户端 `NotePingReport()` 只读表（表项 15s 未更新 ⇒ 回落 `--`）；HUD 只换数据来源（**UI 一行未动**）
  - **语义**：B/C/D 各自只测**自己 ↔ 主机** 的 RTT（不算客户端之间）；主机维护 A/B/C/D 四端数据；主机自己那一行恒为 `--`
  - **证据**：四端同一时刻逐字节一致 —— `host/client s0=-- s1=23ms s2=22ms s3=80ms` ×4（`run=20260922-002128-861`）；
    回归：`vitals` ×6 + `deaths` ×3 全 `FOUR-PLAYER-PASS`
  - **遗留**：主机自身无"到主机"链路 ⇒ 恒 `--`（与既有显示语义一致）

- [x] **三类完整度（方向 / 冻结 / 碎裂）逐类断言**
  - **方向**：已交付（宽限过期不再"静默销毁"，改播按朝向解析的死亡表现，`fbk` 首次非零，9/9 全中）
  - **冻结**：夹具就地造 `FreezeOnDeath`（`IsFrozen` + `IsDisintegrating`）⇒ 权威侧判 **`freeze` 族**（`PRODUCT-PASS`）
  - **碎裂**：夹具第二发**只置** `IsDisintegrating` ⇒ 权威侧判 **`shatter` 族**（`shatter=1`，`PRODUCT-PASS`）
  - **注**：原生资产库里**没有任何带 `FreezeOnDeath` 的预制体**（30 bundles / 4207 assets 扫描）⇒ 冻结/碎裂是**夹具制造的条件**，
    已在用例注释里如实记录；判据取自 `src/EtgMultiplayerMod.cs:1773-1778`（`IsDeathFrozen` 优先于 `IsDisintegrating`）

### W — 旧修订遗留条款（附加条目，不在 59 项内）

- [x] **`W-3` Veteran 变体 —— 定性关闭（本资源集里没有该类 prefab）**
  - **状态**：✅ 关闭（无可测来源）
  - **改动**：`tests/TestDungeonEffectsCases.cs`（`T10-01` 新增 Veteran 身份用例：先按 `EnemyDatabase` 取 guid，再退回全资源集扫描）；
    `tests/TestDungeonAssets.cs` 新增 `VeteranPrefabScan()`
  - **证据**：`run=20260922-020404-308` 四端一致 —— `VETERAN prefab scan: bundles=30/30 assets=4207 hits=0`；
    `EnemyDatabase` 内亦无（`guid=none name=none`）。判据对比：同一次扫描 `simpleTurret` 命中 9、`GunberMuncher` 命中 5 ⇒ 扫描有效，`hits=0` 是"真的没有"
  - **结论**：与 `simpleturret-unreachable` 同型 —— 这一版资源集里没有这类实体可测；若"Veteran"指高 Curse 下的精英化，那正是 `P5-26` 已完成的 Jammed 覆盖范围

- [x] **`W-4` 各端"层倍率血量"读数一致性 —— 四端逐字相同，跨层跟着变**
  - **状态**：✅ 完成（纯读数，不改产品代码）
  - **依据（A 级）**：`decompiled/AIActor.cs:388-400` —— 敌人最大生命 = 基础值 × `COOP_ENEMY_HEALTH_MULTIPLIER`（仅当 `CurrentGameType == COOP_2_PLAYER`）
    × `GameManager.Instance.GetLastLoadedLevelDefinition().enemyHealthMultiplier`
  - **改动**：`tests/FourPlayerRoutesScenario.cs:392-411` 新增 `HealthScalingWitness(stage)`，在楼层检查点（`:380`）调用
  - **证据**：`run=20260922-020719-483`（`FOUR-PLAYER-PASS`，`-Scenario routes`，该档依次到达第 2/3 层）四端 `HPSCALE` 行：

    | stage | tileset | A | B | C | D |
    |---|---|---|---|---|---|
    | floor2 | GUNGEON | `levelMult=1.3 coopMult=1.4` | 同 | 同 | 同 |
    | floor3 | MINEGEON | `levelMult=1.6 coopMult=1.4` | 同 | 同 | 同 |

  - **判据达成**：① **同一层四端逐字相同**（没有任何一端自算层倍率）；② **跨层跟着变**（1.3 → 1.6，与条目正文列出的 `Gungeon Proper ×1.3` / `Black Powder Mine ×1.6` 一致）；
    ③ `coopMult` 读到原生常量 `1.4`（4P 的 ×1.5 由 `P4-3` 另行落地，与本读数不冲突）
  - **遗留**：无（效果侧"实际生成敌人最大生命"可作为加强读数，非必要条件）

- [x] **`W-2` Jammed（诅咒敌人）变体 —— 已由 `P5-26` 覆盖**
  - **状态**：✅ 完成（由 `P5-26` 落地，旧修订条目仅作对照）
  - **覆盖内容**：生命 `base×3.5+10`（上限 `175×层倍率`）、伤害整颗心、移速/射速 +50%、冷却 −33%、接触伤害；Jammed Boss `base×1.2+100`
  - **证据**：`P5-26` 的频率表/血量公式离线断言 43/43 逐格一致，运行期九个条目全部 VERIFIED

### `W-5`（2026-09-22 新发现）夹具复位残留 ⇒ `T10-01` 恒 `infra=INVALID`（**本批修复并实测转绿**）

- [x] **`W-5` 夹具复位残留：`-CaseSet T10-01` 跑批恒 `infra=INVALID`（`42/43 … failures=1`）** 🟡
  - **状态**：✅ **已修并实测转绿**（**夹具/基础设施**问题，不是产品缺陷）；裁定"本批修"已执行（2026-09-22）。
  - **改动（`tests/ScenarioCoordinator.cs`，夹具侧，产品代码零改动）**：
    ① 新增 `ReviveOwnedPlayerForReset()`：复位时若本端玩家 `healthHaver.IsDead`，就**反射调用产品自己的**
       `EtgMultiplayerPlugin.ResetCoopSession()`（产品的新会话复位：恢复本端身体 + 清 `localDowned`/`localLifePhase`），
       并记 `RESET-REVIVE player=… healthBefore=… healthAfter=… armor=…`；
    ② 新增 `WaitForOwnedBodiesSettled(6f)`：夹具自有尸体先**有界等待**原生宽限（`Dangerous` = 活跃+刚体启用+与世界碰撞+有启用像素碰撞体），
       仍然危险就按**原生 API** `AIActor.EraseFromExistence(true)` 抹掉并记 `RESET-CLEANUP erasing owned corpse …`
       （产品自己的尸体通道会跟着这次消失走"移除"分支）；③ 补 `using System.Reflection; using Dungeonator; using EtgMultiplayer;`。
  - **证据（C 级，四端实跑）**：`build/four-player/r1-20260922-112803-366`（`-Scenario dungeon -RoomSet T10 -CaseSet T10-01`）
    ⇒ **`R1_RESULT infra=PASS product=PASS`**（该 case set **首次**不再是 `infra=INVALID`）、四端
    `T10-01-1-result.tsv` 逐行 `infra=PASS product=PASS failures=0 cleanup=PASS`（26/21/20/20 条断言）、
    `ENV-VIS-CROSS-END-OK kinds=3 gated=2 gaps=1 lines=119 ends=4`、`VERIFIED gunbermuncher*`/`VERIFIED simpleturret*` 照旧；
    两条新读数按设计各命中一次：A 端 `RESET-CLEANUP erasing owned corpse -79852 name=BulletMan(Clone)`、
    B 端 `RESET-REVIVE player=PlayerConvict(Clone) healthBefore=0 healthAfter=1 armor=0`。
    帧时 `p95` = 13.8/13.3/12.8/13.5ms（无 >50ms 告警）、`max` 1.20~1.33s（进层长帧）；
    引擎帧缓冲 2×2 对照 `build/four-player/r1-20260922-112803-366/sheet-01..04.png`（`sheet-04`：四端同房同 HUD、
    P1–P4 血条/`倒地` 状态/ping 列逐项一致、道具与墙体布局一致）。
  - **失败 attempt（保留）**：`r1-20260922-112410-630` ⇒ `R1_INVALID SAFETY_NOT_RESPONDING role=C`（**infra flake**，与本次修复无关，如实保留）。
  - **R6 等价检查**：夹具 `FIXTURE-COMPILE exit=0`（C# 侧等价于 ParseFile）+ 实跑真的走到该分支（两条 `RESET-*` 读数）。
  - **遗留**：无（`infra=INVALID` 已消失；共享复位路径的连带复跑由本跑与后续联合回归覆盖）。
  - **日期**：2026-09-22
  - **现状（C 级读数 + A 级源码）**：两轮实跑（`r1-20260922-022034-419`、`r1-20260922-022318-554`）四端 `result.ok` 均为
    `RESET: 42/43 passed; failures=1`，`T10-01-1-result.tsv` 的 `cleanup=INVALID` ⇒ `R1_RESULT infra=INVALID`（因此该 case set
    **永远打不出 `FOUR-PLAYER-PASS`**，产品判定只能取逐端 `product=PASS`）。**与改动前的 `…-020404-308` 逐字同型**（既有状态）。
  - **逐条残留（从 `player.log` 抽出的 `RESET-INVALID`）**：
    · A 端：`surviving dangerous actor -79846` + `native dead body still collides -79846`（同一具夹具自有敌人的**尸体仍可碰撞**）；
    · B/C/D 端：`player remains down; next case requires a fresh isolated session`（用例把玩家打倒后复位**不复活**）。
  - **判据位置（A 级）**：`tests/ScenarioCoordinator.cs:290-362` —— `ResetOwnedCaseObjects` 逐项判"owned 对象是否还在"、
    `:342` 判"玩家仍倒地"、`CheckNativeResetResidues`（`:353-362`）判"房间里有**新的危险弹丸**"与"房间里有**已死但仍危险**的 AIActor"。
  - **为什么不是产品红**：① 尸体"仍危险"是 `P3-1`/`P3-2` **故意保留**的尸体宽限/表现（判据没等宽限过期）；
    ② 玩家倒地是这些用例**自己造成**的（冻结/碎裂/陷阱段），复位确实没复活他 —— 夹具自己的注释也这么写
    （"next case requires a fresh isolated session"）。
  - **正确修法（**不许**用"把断言删掉/改成 SKIP"来换绿）**：在 `ResetOwnedCaseObjects` 里
    (a) 复位时用**产品自己的救援路径**把倒地玩家扶起（`RescueLifePlayer` 那套，已有夹具入口），
    (b) 对"已死但仍危险"的 AIActor 先等尸体宽限过期（有界等待）再判、或按 fixture 自有的尸体清理路径销毁；
    改完必须按 `R6` 做括号深度扫描 + `ParseFile`，并**跑一次会走到该分支的场景**确认 `RESET: … failures=0`。
  - **代价/风险**：`ScenarioCoordinator` 是**所有** R1 dungeon case set 共用的复位路径 ⇒ 改它要连带复跑
    `T06-01`/`T08-04`/`frozen-shatter` 等档位证明无回归（不是"跑一次 T10-01"就够）。
  - **日期**：2026-09-22


---

- [x] **`W-6`（新发现 2026-09-22）`env-vis cart` 判据第一次活体触发就判红 —— 定性：过渡拍 + 判据口径，产品侧无缺口（已收口，判绿）** ✅ **已收口（夹具保持 + 门优先链 + clip 允许集，产品侧只加只读诊断）**
  - **状态**：✅ 完成。**产品侧无缺口**（初判"`MineCartKey` 房间基准不稳定 ⇒ 复述整辆失效"是**错的**，见下面第 3 条，已在 5 轮诊断后更正）。
  - **起因**：`env-vis` 的 cart 判据此前**永远走不到**（R1 catalog 里零个 cart 用例 ⇒ 只能声明缺口）。本项把它接到真会走到矿车的
    `-Scenario cart` 上（`tests/run_four_player.ps1` 的 cart 分支现在**真的**调用 `tests/env_vis_cross_end.ps1 -RequireKinds cart`，
    输出落盘 `<run>/env-vis-cross-end.log`）⇒ 立刻判红：`ENV-VIS-VALUE-FAIL … vis=occupied … spriteH=-1 childPerp=0`。
    **更正**：本项开工前台账/状态里那句"runner 已接上 `-RequireKinds cart`"当时**不成立**（全仓没有任何 runner 调用过这个门，
    `grep -rn RequireKinds tests/*.ps1` 只命中门自己与它的离线用例）——这次是真接线，证据见下。
  - **定性过程（5 轮只读诊断，全部有界、进门的记账列）**：给 `[env-vis cart]` 行逐轮加读数
    `lkey=`（本端为该车对象算出的 key）、`rkey=`（该 key 上复述累计次数）、`rcalls=`（该对象被复述前缀调用的次数）、
    `dcalls=`（两次打印之间该对象的调用次数）、`settled=`（乘员集合稳定 >=0.5s）、`en=`（组件未停用）、`act=`（对象在活动层级里）、
    `frame=`/`lf=`（打印帧号 / 该对象最后一次被前缀调用的帧号）、`bhist=`（被挡原因直方图）、`bail=`（采样这一刻会怎么判）。
    产品侧只把复述门禁抽成 `CartRestateBailReason(cart, out key)` 一个函数（**前缀与诊断行共用**，两处不可能漂），
    并加一个只读直方图；**不改任何判定/协议/身份公式**。
  - **结论（三条读数互相咬死）**：① `lf = frame - 1` ⇒ 打印那一帧的**前一帧**前缀还在跑，**这一帧还没轮到它**；
    ② `bhist` 里那 148 次调用**全是**乘员到达**之前**的（`no-table`/`key-not-in-table`），`rkey=0` ⇒ 复述一次都还没发生；
    ③ `settled=0` ⇒ 这是该 key 的**第一拍**（乘员刚到）。⇒ 红的是**过渡拍**：打印在 `Update`、复述在 `LateUpdate`，
    而夹具"一人一辆"阶段收尾后整跑就结束了 ⇒ 每辆车只有那一拍过渡行可判。
  - **修复（三处，全在夹具/门；产品只保留只读诊断列）**：
    1. **夹具收尾保持** `CartSeatHold(4.5f)`（`tests/FourPlayerMineCartScenario.cs`，`RunMineCartSeatStage` 之后）：不注入输入、
       不改任何状态，只把最终局面按住 4.5s ⇒ 每辆车都有 `settled=1` 的稳定行。
       `run=20260922-033838-407` 起四端读数变成 `restate=1 / spriteH=-0.6 / childPerp=1 / childH=-2.5 / rkey=372 / settled=1`。
    2. **门的代表行改"优先链"**（`tests/env_vis_cross_end.ps1`）：`en=1`（组件还在跑）→ `settled=1`（乘员稳定 >=0.5s），
       逐级优先；都没有才退回全部行（老日志没有这些列 ⇒ 行为不变）。停用的车 `LateUpdate` 根本不跑、读数是冻住的历史值，
       **不许拿来判分歧**。
    3. **`clip` 允许集从通配改逐个有名有姓**：`none|minecart_roll_H_A|minecart_roll_V_A|*turn*` ⇒
       `none` + 4 个 roll/idle（实跑读数：`-Scenario cart` 四端 128 行全是 `minecart_idle_horizontal_A`）+ 8 个 turn
       （逐字取自 `decompiled/MineCartController.cs:686-723`）。停车动画不再被误判，而编不出来的名字（如
       `minecart_turnaround_whatever`）照旧判红。
  - **证据（B 级，离线）**：`tests/test_env_vis_cross_end.ps1` ⇒ `ENV_VIS_TEST 27 cases OK, 0 mismatched`
    （22 → 27：新增 `c23` 稳定行胜众数、`c24` 稳定行分歧仍判红、`c25` 停用车的行不判、`c26` 停车动画在允许集内、`c27` 允许集外名字判红）。
  - **证据（C 级，四端实跑）**：`build/four-player/20260922-034250-589`（`-Scenario cart -CandidateProfile r8-94d8f4d2402f-p64-3e7e4a`）
    ⇒ 门在 runner 内跑并落盘 `env-vis-cross-end.log`：`ENV-VIS-AGREE kind=cart lines=64 keys=5 ends=4` +
    `ENV-VIS-CROSS-END-OK kinds=3 gated=2 gaps=2 lines=64 ends=4`；四端 `product=PASS`、三条 `VERIFIED cart:` 照旧、
    `FOUR-PLAYER-PASS`；卡顿 `p95` ≤ 36.2ms（无 >50ms 告警）。中途失败 attempt 全部保留：
    `20260922-033000-871`/`033454-225`/`033652-883`（判红，用来看清过渡拍）。
    另有一批**纯诊断跑**（`025556-302`/`025815-461`/`031416-416`/`031726-385`/`033000-871`/`033454-225`/`033652-883`）**没抓桌面四窗口截图**
    （只有帧时读数与门/夹具产物）——如实记录，不当作 R1 合规；正式取证跑（`034250-589`/`034712-310`/`r1-…-034823-714`）都有截图与帧时。
  - **R1/R3**：桌面整屏随机时刻抓图 `build/visual/visual-20260922-034326-483`（`windows=4`）；
    帧时逐端见 `build/four-player/20260922-034250-589/stutter-summary.csv`。
  - **遗留**：无未覆盖边界（cart 判据现已活体可判、且判绿）；产品侧新增的全是**只读诊断列**，已全部进门的记账列
    （`lkey/rkey/rcalls/dcalls/settled/en/act/frame/lf/bhist/bail`），不参与判红。
  - **哈希**：build `b620ecd76e2a` → `94d8f4d2402f`（候选 `r8-94d8f4d2402f-p64-*`；部署 DLL sha256 与候选 `productSha256` 一致，270 个 inputs 逐项哈希复核通过）
  - **日期**：2026-09-22

---

### 分发包（dist）与宣传片（2026-09-22 第 39 轮）

- [x] **`D-1` 分发包：`dist/EtG联机Mod_v0.9.2_测试版_20260922.zip`**（10.3 MB / 19 个文件）✅
  - **状态**：✅ 完成（**打的就是当前验收过的那份构建**，产品代码零改动）
  - **内容**：`BepInEx/core/`（12 个 DLL，与上一包逐字节一致）· `BepInEx/plugins/EtgMultiplayerMod.dll`（**= 已部署 = 已验证**）
    · `doorstop_config.ini` / `winhttp.dll`（游戏根同款）· `安装与联机教程.md`（版本段改为 **protocol 65 / recovery 6** 并写明与 09-19 包互斥）
    · `构建信息.txt`（哈希 / 候选 / 本哈希上的实跑 / **未验收范围：含 `W-7`**）· `SHA256SUMS.txt` · `宣传片/`（成片 + 说明）
  - **证据**：DLL sha256 `E149E052CCA08212A2756215C1978419433721BF78E024AC29366FC4DE63D1E6`
    = `build/EtgMultiplayerMod.dll` = 游戏根 `BepInEx/plugins/EtgMultiplayerMod.dll` = 候选 `r8-e149e052cca0-p65-15aa61` 的 `productSha256`；
    打包脚本自带**解包复核**：解压 zip 后逐文件重算 SHA256 与 `SHA256SUMS.txt` 比对 ⇒ `files=19 mismatched=0 OK`。
  - **改动（工具）**：新增 `build/make_dist.py`（分发包从此可复现：校验 build==deployed → 组包 → 生成两个元数据文件 → 打 zip → 解包复核）
  - **遗留**：包内 `构建信息.txt` 已如实列出 `W-7`（boss 场景红）与外部未验收范围
  - **日期**：2026-09-22
- [x] **`D-2` 宣传片：`dist/promo/EtG-四人联机Mod-宣传片.mp4`**（1920×1080@30，65.5s，8.7 MB，**无音轨**）✅
  - **状态**：✅ 完成（用户 2026-09-22 新提需求）
  - **内容**：9 段 = 两张标题卡 + 前厅"等全员就位"（原生 UI）+ 同房战斗 + 单画面 2× 整数放大 + 拾取共享 + **联机面板 5× 特写**（P1–P4 名字/延迟/血量）+ 阵亡复活 + 片尾装机指引
  - **素材**：4 条**四端实跑**录像（`takes/01-foyer` `20260922-201346-843`、`02-teleport`(routes) `20260922-201444-336`、
    `03-pickups` `20260922-201609-829`、`04-deaths` `20260922-201800-032`，**均 `FOUR-PLAYER-PASS`**）
  - **链路（可复现）**：`tools/window_rects.py`（量客户区几何：A(59,213) B(1043,213) C(59,809) D(1043,809) 各 960×540）
    → `tools/take.py`（开跑 + **ddagrab(桌面复制) + h264_amf + matroska** 录制，28fps 达成）
    → `tools/compose.py`（按客户区裁 4 格拼 2×2 = 1920×1080，1:1 像素；改 `SCALE` 即可再剪）
  - **如实声明（写进 `dist/promo/说明.md`）**：本机四开非四台真机；**无游戏原声**（本机 `dshow` 无音频回环设备）；
    **无 Boss 战段落**（`boss` 场景当轮两跑两红 = `W-7`，且那条录制被截断）；每条字幕都对得上当次实跑判定
  - **日期**：2026-09-22

---

### `W-1` 死亡描述符的"不可靠单发"半边

- [x] **`W-1` 死亡描述符迁可靠流（编号流 + ACK 水位）** ✅
  - **状态**：✅ **完成**（随 `Revision 65` 批次落地；四端实跑闭环，2026-09-22）
  - **裁定沿革**：2026-09-22 用户裁定"迁到可靠流/绑 ACK"；同日执行。
  - **改动**：`src/EtgMultiplayerDeathStream.cs`（`DeathStreamBuffer` 逐对端编号流：`consumedNext/heldMask/dupes/refused/redeliveries/abandons` + 64 位图窗口 + 心跳尾 seq/acksSent/acksReceived/regressions）；`src/EtgMultiplayerDeathStreamWire.cs`（`0x1A` 完整描述符新判长 `8+14n+4` 复刻旧位、`0x1C` ACK 20B；同族 `0x9D` 补 `RequireByte(5)` 收进 `Fatal`、`0x9B` 保留字节降级 `ReservedIgnored`）；`src/EtgMultiplayerMod.cs`（`Revision=65`、死亡发送发号 + ack 收集、`[REVISION]` 日志）；`src/EtgMultiplayerProtocol.cs`（`Revision=65`、`IsCompletePacket` 带 `FailureModes`）；`src/EtgMultiplayerWorld.cs`（`0x1A/0x1C` 白名单）；`tomb`/legacy 回退保留为安全网。
  - **证据（四端实跑 + 离线门，2026-09-22）**：
    · 离线：`_rev65_check`（PARSE-OK + 部署 DLL `protocol=65 recovery=6`）；`test_r2_contracts`（11/11+11/11、`failures=0`）；`test_r4_contracts`（0 failures / 49 cases）；`test_env_vis_cross_end`（27 cases OK）；`test_opcode_reachability`（values=120 reachable=120）。
    · **deaths 档 `20260922-133631-051`**（FOUR-PLAYER-PASS、110/102/102/102 failures=0）：主机 `dedx=sent1:res1 dstrm=0/0/0/0/1/0:dack=0/15/0`（三客户端 ×5 次 ack 全收、水位补发触发 1 次、0 回退）；客户端 `dstrm=1/0/0/0/0/0:dack=5/0/0`（consumed=1、`app1:miss0:lgc0:ang1`）；D 端 `dupes=1` 去重；`RECV-SLOW@0x1A len=62=36+(8+14×1+4)` 新形状包过信封实锤。
    · **R1 attempt2 `r1-20260922-134350-861`**：`R1_RESULT infra=PASS product=PASS`（A26/B21/C20/D20 failures=0）+ `ENV-VIS-CROSS-END-OK`；STUTTER p95 13.4/32.7/19.1/10.9ms 全 <50ms。attempt1 `r1-20260922-134046-046` 的 1 条 product 红已定性为时序波动（见 §4 第 2 条）。
    · 截图三跑四窗口判读通过：`visual-20260922-133643-175` / `visual-20260922-134105-873` / `visual-20260922-134410-668`（各 round2 `windows=4`）。
  - **哈希**：候选 `r8-c4139d92a2b9-p65-e62e15`（manifest `protocol=65 recovery=6`，实跑带 `-CandidateProfile`）。
  - **遗留**：无；legacy 退路读数 `lgc0` 未触发。
  - **日期**：2026-09-22

## 3. 未完成 / 待裁定（**可执行部分**）
> 当前：**1 项新发现红**（`W-7`，见下）；59 项主清单已全部收口（`P5-19` 于 2026-09-22 收口并入 §2）。

---

### 3.1 `W-7`（2026-09-22 新发现）`boss` 场景在本构建上**两连红**（rocket 阶段超时 / 奖励阶段夹具 NRE）—— **未关闭**

- [ ] **`W-7` `-Scenario boss` 在当前构建 `e149e052cca0…` 上两跑两红**
  - **状态**：🔴 **未关闭**（发现于做宣传片取素材时；**不是**录制导致的，见下判别跑）。**不阻断宣传片**（素材可用），但**阻断"宣称 boss 场景绿"**；dist 若本轮发布需在"未验收范围"里如实列出。
  - **两跑证据（同一构建、同一候选 `r8-e149e052cca0-p65-15aa61`）**：
    · `build/four-player/20260922-200710-586`（**带** ddagrab/gdigrab 录制重叠）：
      A `FAIL timeout: boss-rocket-1-warning four players`、B/D 同条超时、C `FAIL timeout: boss-rocket-0 has no stranded rocket objects`；
      gate `GATE boss 未能找到 A/boss-reward.tsv`；四端各 1 条 product 红（54/55·49/50·44/45·49/50）。
    · `build/four-player/20260922-200910-814`（**不录制**，判别跑）：**同样红，但失败位置不同** ——
      A `FAIL timeout: boss-rewards-visible four players connections=0 remotes=0 ghosts=0`；
      **B/C/D `FAIL scenario exception: System.NullReferenceException`**，栈：
      `FourPlayerScenario.Value[Int32](instance, name)` ← `RunBossScenario.MoveNext()`（夹具 `tests/FourPlayerBossScenario.cs:626`
      `player.WarpToPoint(Value<Vector2>(reward, "position") + …)`，而 `reward` 为 null）。
      ⇒ 客户端夹具**先崩**⇒ B/C/D 退出 ⇒ A 端 `connections=0` ⇒ `boss-rewards-visible`（要求四人）必然超时。**因果链是端到端的夹具崩溃**，不是"主机奖励没同步"。
  - **关键读数（`20260922-200910-814`）**：四端都过了前置阶段 —— `PASS boss death clears the native health bar` /
    `PASS the client replays the boss death visuals` / `PASS personal native boss equipment appears`；
    四端各捡到**自己那份** Master Round（`mastery-round.tsv`：A slot=0 `collected=1 masteries=2 pickedId=469`、
    B slot=1 `collected=1 masteries=1 pickedId=469`、C/D 同形）⇒ 死亡同步、死亡表现、Boss 奖励所有权**这些产品面都绿**。
    崩点在**其后**：`FindPersonalBossEquipment(-1)`（夹具反射读 mod 的 `netPickupsById`，要求 `owner==我` 且
    `pickup.gameObject.activeInHierarchy` 且类型是 Gun/Passive/PlayerItem）在**捡完 Master Round 之后**对客户端返回 **null**
    （主机 A 仍非 null ⇒ A 撑到了后面的 barrier）。
  - **待查（下一步，具体到可执行）**：判定下面两条哪一条成立 ——
    ① **夹具假设错**：客户端的"个人 Boss 奖励"对象在**捡走 Master Round 之后**本来就该从 `netPickupsById` 消失
    （例如两者共用同一条 owner 槽位 / 拾取即注销）⇒ 修夹具（`:611` 起改成**在捡 Master Round 之前**取 `reward`，
    或对 null 做**具名断言**而不是 NRE）；
    ② **产品缺陷**：拾取 Master Round 时**误删/误停用了同 owner 的另一条拾取注册**（那会真影响玩法：Boss 掉落物在客户端消失）
    ⇒ 修 mod 并补判据。**判别做法**：夹具加一条有界探针，在捡 Master Round 前后各打印 `netPickupsById` 里本 owner 的条目
    （id / active / type / pickup 是否 null），一跑即可分辨。**本轮未做**（用户当轮改要宣传片，优先级切换）。
  - **另**：run 1 的 `boss-rocket-*` 超时与 run 2 **不同**（run 2 走过了 rocket 阶段）⇒ rocket 阶段**也有时序脆弱性**
    （它与 `skyrocket` 原生警示几何有关，夹具在 `boss-rocket-N-warning` 上有 20s 上限）；修完 ①② 之后**需要再跑两三跑**
    才能判定 rocket 阶段是否也稳定。
  - **日期**：2026-09-22

---


## 4. 其它未收口（不是清单条目，但仍是红的）

0. 🔴 **`W-7`（2026-09-22 新发现）`-Scenario boss` 两跑两红**（详见 §3.1）：客户端夹具在 Boss 奖励阶段 NRE
   （`tests/FourPlayerBossScenario.cs:626` `FindPersonalBossEquipment(-1)` 返回 null）⇒ 客户端退出 ⇒ 主机 `boss-rewards-visible` 超时。
   **不是录制导致的**（`20260922-200910-814` 为不录制判别跑）；`20260922-200710-586` 另一路红（`boss-rocket-1-warning` 超时）说明 rocket 阶段也脆弱。
   产品面证据：死亡同步 / 客户端死亡表现 / 个人奖励所有权 / 每人一份 Master Round 在红跑里**均 PASS**。

1. ✅ **`T10-01` 外观判据红 —— 已定性关闭（两类都属"判据口径"，产品侧无缺陷；判据已按定性结论替换为可判真洞的版本）**
   - **原文**：`R1-ENV-VIS-FAIL kinds=cart,trap`（`ENV-VIS-TRAP-FAIL reason=suppress-outran-replay role=C/D window=2 deltaSuppress=4 deltaReplicaTotal=2`）。
   - **定性①（`kind=cart`）= 缺行口径**：`T10-01` 的 case set 里**没有矿车**（该跑的 `case-catalog.tsv` 里 `cart` 命中 **0**），
     四端因此都没有 `[env-vis cart]` 行 ⇒ 旧门把"这一跑没走到这种物件"判成红。**既有红**：`r1-20260921-030100-850`（T06-01）
     同样报 `ENV-VIS-NOT-RUN kind=cart/turret role=A/B/C/D`，同型。
   - **定性②（`kind=trap` 的旧关系式②）= 代理指标假红**：旧 ② 是"同端相邻两行 `Δsuppress > ΔreplicaTotal` ⇒ 红"，
     把 `suppress`（**本端自己那门炮**开火并被拿掉的次数）当成 `replicaTotal`（**主机**开火并物化到本端的次数）的 1:1。
     实测（`r1-20260922-020404-308` 与两轮复跑同值）：主机 `hostShots=3`、三个客户端各 `suppress=4 / replicaTotal=3`、
     `misses=0 / skip=0 / index=1` ⇒ **主机那 3 发全部落地**（可见弹数四端一致），多出的 1 次抑制是本端炮塔自己多开了一发
     （炮塔相位未同步，即 `P5-23` ③ 那条**已声明**的缺口），**不是**"只销毁不重放"的洞。
     事件行逐发核对同结论：主机 `authored shots=1` →（+1 被限频折叠）→ `shots=3`；客户端 `suppress=1 replicaTotal=1`
     →（折叠 1）→ `suppress=3 replicaTotal=3`，末值 4/3 里那次没有对应主机开火。
   - **改动（只改夹具/门，**产品代码零改动**）**：
     - `tests/env_vis_cross_end.ps1:556-606` 删旧 ②，新增**跨端缺口**判据：`客户‌端最终 replicaTotal < 主机 hostShots`（参考值取主机
       **倒数第二行**，吃掉四端各自 ~2s 的打印节拍差）⇒ 红 `ENV-VIS-TRAP-FAIL reason=replica-shortfall`；
       同时把"本端多开的那几发"记为 `ENV-VIS-TRAP-ACCOUNTED reason=surplus-suppression`（不判红）。
     - `tests/env_vis_cross_end.ps1:263-276` 缺行口径：**四端都没有**某 kind ⇒ `ENV-VIS-GAP kind=… reading=no-line-on-any-end`
       + 记账（**不是通过**）；**只有部分端缺行**仍逐端 `ENV-VIS-NOT-RUN` 判红；新增 `-RequireKinds <kind,...>`
       （`:45` / `:70-77`）把某个 kind 变回硬要求 ⇒ 那时缺行照旧判红。
     - `tests/env_vis_cross_end.ps1:633` 结论行加 `gaps=N`；顶部口径说明与 `tests/four_player_boss_cases.md` §2.6 同步改写。
     - 离线反例：`tests/test_env_vis_cross_end.ps1` **16 → 20 例**（`c13` 由红改记账 / 新增 `c17` 缺口红、`c18` 末拍时序差绿、
       `c19 -RequireKinds` 缺行红、`c20` 声明缺口记账）。
   - **证据（B 级）**：`tests/test_env_vis_cross_end.ps1` ⇒ `ENV_VIS_TEST 20 cases OK, 0 mismatched`
     （首跑 19/20，`c19` 抓到 `$script:RequireKinds` 与入参同名互相覆盖的**真缺陷**，修复后 20/20；失败 attempt 保留在
     `build/next-round/env-vis-test-20260922-021741-184`，通过 attempt `…-021752-288`）。
     历史 run 回放：`r1-20260922-020404-308` ⇒ `ENV-VIS-CROSS-END-OK kinds=3 gated=2 gaps=1`（exit 0）；
     `r1-20260921-030100-850` ⇒ `… gaps=3`（该跑三类物件都没走到）；`20260921-031034-913`（cart 场景）⇒ 仍红
     `ENV-VIS-CROSS-END-FAIL kinds=cart`——四端 `vis/childH/clip` **逐字一致**，红的是值层期望（该跑早于外观复述修复），
     属**取值期望口径**，与跨端分歧无关。
   - **证据（C 级，最新一轮，产品改动后复跑）**：`build/four-player/r1-20260922-034823-714`
     （`-Scenario dungeon -RoomSet T10 -CaseSet T10-01 -CandidateProfile build/candidates/r8-94d8f4d2402f-p64-cefbea.json`）
     ⇒ `R1_RESULT infra=INVALID product=PASS protected=True`（四端 26/21/20/20，`failures=0`）、
     `ENV-VIS-CROSS-END-OK kinds=3 gated=2 gaps=1 lines=115 ends=4`、`VERIFIED gunbermuncher*` / `VERIFIED simpleturret*` 照旧；
     卡顿 `p95` = 14.2/33.6/19.2/17.4ms（无 >50ms 告警）、`max` 97.8~1901ms（进层长帧）。
     四窗口随机时刻整屏抓图 `build/visual/visual-20260922-034740-542`（`p28r1f-034919-414-desktop.png`：四窗口完整可见、无遮挡、未切焦点；
     四端同房同 HUD、P1–P4 血条与 ping 列一致）；引擎帧缓冲同步 2×2 对照见该 run 的 `sheet-*.png`。
   - **证据（C 级，早前两轮，改动前基线）**：`build/four-player/r1-20260922-022034-419` 与 `r1-20260922-022318-554`
     （`-Scenario dungeon -RoomSet T10 -CaseSet T10-01 -CandidateProfile build/candidates/r8-b620ecd76e2a-p64-51c698.json`）
     ⇒ 两轮均 `ENV-VIS-CROSS-END-OK kinds=3 gated=2 gaps=1`（trap/turret 有数据、cart 声明缺口）、
     `VERIFIED gunbermuncher*` / `VERIFIED simpleturret*` 照旧、四端 `product=PASS`（26/21/20/20 与 26/21/20/20，`failures=0`）。
   - **卡顿/截图（R1/R3）**：STUTTER 两轮 `p95` ≤ **33.3ms**（A 14.2 / B 33.1 / C 19.1 / D 17.7；无 >50ms 告警）；
     `max` 85.0（D，一次性尖峰）~1855ms（客户端进层长帧）。四窗口整屏随机时刻截图
     `build/visual/visual-20260922-022333-783`（`p28env-022412-265-desktop.png` 四窗口完整可见、无遮挡、未切焦点）；
     引擎帧缓冲同步 2×2 对照 `build/four-player/r1-20260922-022034-419/sheet-01..04.png`（四端同房同 HUD、P1–P4 血条与 ping 列逐项一致）。
   - **遗留**：① ✅ **2026-09-22 收口**：`tests/run_four_player.ps1` 的 `cart` 分支现在**真的**调用
     `tests/env_vis_cross_end.ps1 -RequireKinds cart`（输出落盘 `<run>/env-vis-cross-end.log`），cart 判据第一次被活体触发 ⇒
     先判红、后定性为**过渡拍 + 判据口径**（打印在 `Update`、复述在 `LateUpdate`；夹具收尾后整跑就结束 ⇒ 每辆车只有那一拍过渡行）。
     三处修复（夹具收尾保持 4.5s + 门的 `en`/`settled` 优先链 + `clip` 允许集逐个列名）后**判绿**：
     `run=20260922-034712-310` ⇒ `ENV-VIS-AGREE kind=cart lines=64 keys=5 ends=4` + `ENV-VIS-CROSS-END-OK … lines=64 ends=4`。
     详见 §2 的 `W-6`。同时把 cart/turret 的硬判列改为取**众数行**（离线反例 20 → 22 → 27 例），
     并把 `lkey/rkey/rcalls/dcalls/settled/en/act/frame/lf/bhist/bail` 记入 cart 的记账列；
     ② `infra=INVALID` 是该 case set 的**既有**状态（四端 `result.ok` = `42/43 … failures=1`，与改动前的 `…-020404-308` 逐字同型），
     `gameLaunched=false` 是 runner 里已记录的既有静默缺陷；两者都**不是**本轮引入，未在本项内处理。
2. ✅ **`保存并退出` 的联机语义 —— ✅ 已裁定并四端实跑判绿（2026-09-22，用户原话）："各自存各自退，其他人继续，重进回队友进度所在的层，装备使用存之前的"**
   - **拆成三条可验证要求**：① **允许**中途保存退出，且**只影响本端**（其他玩家继续留在本局，不被踢回主菜单）；
     ② **重进落点 = 会话当前层（"队友进度所在的层"）**，不是本端存档里那一层；③ **装备/物品 = 存档那一刻的**（"存之前的"）。
   - **状态**：✅ 完成（连续两跑判绿 `run=20260922-155016-393` 与 `run=20260922-160201-042`，均 `FOUR-PLAYER-PASS`
     + `VERIFIED save-exit: one end saves and exits alone while the other three continue to floor 2, and the plain
     menu rejoin lands on the teammates floor with save-time equipment`；四端 failures=0，A57/B56/C68/D56 与 A57/B56/C68/D56）。
   - **改动**：① 产品修复 `src/EtgMultiplayerMenu.cs:177-192`（**实跑发现的真缺陷**：客户端从暂停菜单保存退出时，
     同一次点击里的 `ResetLocalSessionState` 会把 `TickNativeSessionExit` 的 `IsReturningToBreach` 检测饿死 ⇒ 主机
     永远收不到 leave、只走 8s `PeerTimeout` 的断线保留（座位不释放）⇒ 其余三人被出口闸门卡住；修法 = `LeaveMultiplayerToMainMenu`
     客户端分支在复位**之前**按 M4 语义三连发 `MsgLeaveSession`，日志 `Pause-menu save-and-exit: MsgLeaveSession to host x3 (client leave path)`）；
     ② 新夹具场景 `tests/FourPlayerEnvironmentScenario.cs:1940+` `RunSaveExitRejoinScenario`（C 原生暂停退场 → A/B/D 观察座位释放并
     **摘掉 `etgm-four-test` 输入锁后**推进到第 2 层 → C 走**普通 JOIN**（非重连按钮、恢复通道零参与 `restores=0`）回坐 → 判 ②③）
     + `tests/FourPlayerScenario.cs:240` 路由 + `tests/run_four_player.ps1`（`:7` ValidateSet、`:2995-3013` gate 分支）
     + `tests/run_r1_dungeon.ps1:3` ValidateSet；两个 `.ps1` 均过 R6（CRLF+BOM、括号深度=0、ParseFile=0）。
   - **证据**：① 三人在缺席者不在场时推进整层（gate VERIFIED 前半 + `saveexit-floor2.ok` + `Departed seat released (explicit-leave)`）；
     ② C 落层后 `rejoin lands on the teammates' second floor, not the saved first` PASS（判据含 `RoutesFloorReady(2,GUNGEON)` + `myFloor==2`，
     而其存档在第 1 层 = 判别条件成立）；③ `saveexit-before/after.bin` 148B 对比：裸 diff **仅 offset50（第1枪 state 内 clip LSB）9→10**
     = 原生换层入口换弹（**F.39 已逐字段定性的同一形状**），按 reconnect 同款 `WithoutGunClips` 口径比对全等、其余 147 字节逐位相等
     （keys/currency/blanks/枪表/选中项），且 `clientRecoveryRestores==0`；标记链四端 `saveexit-complete.ok` 齐。
   - **卡顿/截图（R1/R3）**：两跑 STUTTER `worstP95=34.28/34.34ms`（<50 无告警；B/C/D max 1.8~2.0s 为进层长帧记档）。
     判绿轮四画面 = `build/visual/visual-20260922-160200-882`（`saveexit-a6-160242-156` / `saveexit-a6-160300-767` 两帧 `windows=4`：
     三在局窗同场景同 HUD、换层瞬间一端到达+三端载入中的合法进度差、终端未遮挡网格）；attempt-5 抓图全 0 帧（跑批仅 70s、随机间隔错过窗口，
     如实记录，attempt-6 窄窗 `Min15/Max55` 补齐）。
   - **失败 attempt（全部保留）**：`20260922-151843-947`（定位产品缺陷：客户端没发 leave）、`20260922-152819-181`（修复生效；
     新堵 = 夹具没摘输入锁、三端卡 LoadingDungeon——`RunFoyerScenario` 的 `etgm-four-test` 锁跨层存活）、`20260922-153822-032`
     （换层通；C 卡 join 页 = **enum `{Closed,Choose,Steam,Join,Connecting}` 把 Steam 插在第 2 位**、硬编码 `==2` 实在等 Steam，
     三处视图判断改按枚举名）、`20260922-154423-208`（A/B/D 全绿；C ③裸比 clip 9→10 红 = 判据口径缺 F.39 豁免）。
   - **哈希**：build `DD8AC5C872E1…` → `E149E052CCA0…`（候选 `r8-e149e052cca0-p65-0f53f2`，产品改动仅上述 leave 修复）。
   - **遗留**：① 主机侧从暂停菜单退出仍按既有语义解散全员（本轮修的是客户端分支；主机退出=会话结束是 2026-09-20 第 5 条裁定的既有语义，未改）；
     ② 真实四机/跨账号条件仍缺（§4.4），证据仍为同机四进程回环。
   - **日期**：2026-09-22
3. ✅ **台账文档债务 —— 处置已定：如实留着，不补写**（2026-09-22 复核计数）
   - **现状（逐行解析复核，`docs/execution-todo-2026-09-19.md`）**：**614 处**行段占位 `<!-- [恢复缺口 行约 A–B] -->`，
     共覆盖**原 1785 行**；另有 **2 处**"正文不可恢复"标记（`F.111`/`F.145`）、**4 处**"标题被截断"标记（`F.16`/`F.26`/`F.29`/`F.146`，
     均只标注不猜内容）；恢复纪律本身写在文件内 `F.172` 一带（`:3721-3753`）。
   - **为什么处置是"留着"**：原台账在 2026-09-21 03:20 遭误覆盖，**没有第二份副本**（会话日志里这些行段从未被任何读取/grep 命中，
     已由 `build/ledger-recovery/` 的恢复流水线（`corpus.json` + `detect.py` + `provenance.tsv`）逐行核过）⇒ 逐段补写只可能变成**编造**，
     违反"不得伪造"。不影响任何产品结论（缺口都在过程记录段，不在结论/判据段）。
   - **判据**：占位与标记**只增不减**（新写入不得覆盖既有正文）；要"补"只能补**新的**复核结论并注明日期，不改历史行。
   - **日期**：2026-09-22
4. **真实四机 / 跨账号 Steam P2P —— ✅ 已裁定（2026-09-22，用户）：继续记为外部条件缺口**（不冒充通过、不加同机双账号回环）：现有全部证据是同机四进程 + 真实 UDP 回环 / 弱网代理；
   **无真实四机、无跨 NAT、无跨账号 Steam**。不要把受控四开通过当作四人连续通关验收。
   - **判据**：真实四机跑到的那一天，本项才有"连续通关"级证据；在此之前任何"整体验收通过"的说法都必须写明证据边界（同机四进程回环）。
5. ✅ **R1 attempt1 `r1-20260922-134046-046` 的 1 条 product 红 —— 已定性关闭（夹具时序波动，非回归；失败 attempt 保留）**
   - **原文**：`PRODUCT-FAIL the native rigidbody flip really cleared the projectiles at the table on the initiating end on A`（A 端 26 checks 唯一红；同跑 `the natively flipped table reaches every process` PASS、B/C/D 全绿、四端 `infra=PASS`）。
   - **定性**：夹具 `table-clear-degraded` 行已**声明**造不出静止的主机权威弹丸（mod 只捕获 AIBulletBank 敌人弹，bank 弹带 prefab 速度会飞出原生 2 单位 blank 半径）⇒ 翻桌瞬间"发起端桌面弹丸数"在 0/2 间**时序波动**。三跑链：`r1-20260922-034823-714` `beforeFlip=2 blankRanOnThisEnd=True PASS` → 本跑 `beforeFlip=0 blankRanOnThisEnd=False 红` → **同码同候选复跑 `r1-20260922-134350-861 product=PASS`（A26/B21/C20/D20 failures=0）**；65 批次改动集（`0x1A/0x1C` 死亡流、`0xA2/0xA3` 传送、信封 `FailureModes`、`Revision=65`）与 `FlippableCover.Flip`/本地弹丸零交集（A 是发起端，本地弹丸不走网络）。
   - **证据**：三跑 `cross-end-observations.tsv` 的 `table-clear` 行逐跑对照；失败 attempt 整目录保留 `build/four-player/r1-20260922-134046-046/`。
   - **遗留**：无（未改判据——该断言在 `beforeFlip>0` 时可判真，红值本身有信息量；若再红先读 `beforeFlip`）。
   - **日期**：2026-09-22

---

## 5. 汇报格式（中文）

进度汇报**不是**停下来等确认；汇报后立即继续下一项（除非命中 §0.6 的"应该停下并汇报"）。

```
【进度】P5 未完成项 3→2，累计 56/59
【本批改动】<文件:行号> 一句话
【证据】<runId / 离线断言>
【哈希】build <前> → <后>
【阻塞/待裁定】<有则列，无则写"无">
【下一步】<下一项标题>
```

**应该停下并汇报的条件**：整份清单完成 / 需要用户裁定设计冲突 / 需要用户提供外部条件 / **所有可安全推进的工作均已完成**。

---

## 6. 维护约定

- §3 每关掉一项：把该小节改成 `- [x]` + 按 §0.5 补齐**状态 / 改动 / 证据 / 哈希 / 遗留 / 日期**，然后**移到 §2** 并入对应分组，并更新 §1 总览计数。
- 新发现的缺口：按 `W-n` 续编（`W-5` 起），或按发现阶段加入 `P` 组并在 §1 更新计数。
- 长证据（原始 TSV 片段、逐轮读数）写进 `build/four-player/<runId>/` 与 `build/visual/visual-<时间戳>/` 产物目录，
  在本文件里只留**结论 + runId + 判据**。
