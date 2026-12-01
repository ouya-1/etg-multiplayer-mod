# v0.388.1 更新说明（修复混联进 1 层与局域网大厅 + 完整中英文本地化）

- **版本 / 协议**：`0.388.1` / 兼容代 **`388`** / 玩法内包 **`wire = 255`** / 原生桥 **ABI 5（`buildId = 2026112704`）**
- **发行追踪**：Release `id=27`（tag `v0.388.1` → `b3bdbf90ee918b1c713c400400071ff99a756b30`），插件升级包 asset 64（2,944,775B）、首次安装整包 asset 65（3,540,549B）。
- **升级说明**：兼容代维持 `388`，但因 `v0.388.0` 存在前厅快照被拒的问题，**所有 `v0.388.0` 房主与客机必须同步更新至 `v0.388.1`**。

---

## 1. 修复 `v0.388.0` 两个 P0 联机阻塞问题

- **问题根因**：`v0.388.0` 的 [SendLobbyStateTo](../../src/EtgMultiplayerFoyerLobby.cs) 在前厅快照 `MsgLobbyState`（`0xA6`，148 字节）第 `145` 字节写入了 Steam 来源掩码 `lobbySteamOriginMask`；房主建房后自身 bit 0 置位导致 `state[145] != 0`，而 [FoyerLobbyRules.ValidateShape](../../src/EtgMultiplayerLobbyRules.cs) 的 `case 0xA6` 仍将 `data[145] != 0` 视为非法，导致所有 `0xA6` 包在客机接收前即被丢弃。
- **症状修复**：
  1. **局域网客机在大厅只能看到自己**：丢弃 `0xA6` 导致客机拿不到全队 `lobbyMembers` 与 `lobbyNames`；现放行 `data[145]` 作为 4-bit 成员子集掩码（`(data[145] & 0xF0) == 0 && (data[145] & ~data[6]) == 0`），并在发送端用 `ConnectedLobbySteamOriginMask() & lobbyMembers` 约束，`[146..147]` 保持 `0`。
  2. **Steam 与局域网均无法进第 1 层且客机无 `1/3` 提示**：丢弃 `0xA6` 导致客机 `lobbyEpoch == 0` 无法上报 `SendOwnFoyerReady()` 且收不到出发阶段与全队人数状态；同源修复后可正常推进。

---

## 2. 完整中英文本地化（跟随游戏语言自动切换）

- 通过 `SyncUiLanguageState()`（主循环与原生菜单生命周期刷新 `ETGM_UI_EN` 状态，保持 `MenuText` 无外部依赖以兼容离线提取测试）：
  - **多人联机入口 / 大厅 / 浏览器 / 暂停**：主菜单入口、IP/房间号加入、公开房间浏览器、四格混联大厅、暂停解散/退出房间、Steam 房间错误、目录查询异常与跨存档槽恢复错误提示。
  - **设置与控制面板**：原生按键绑定 4 行标签随语言动态刷新、改键弹窗、按键冲突扫描与左下角提示条、F8/F9 联机面板（`DrawPanel` 与窗口标题）。
  - **掉落物图鉴与交互物图鉴**：`EtgMultiplayerDropInfoText` 新增 `DropInfoTextBuiltinEnglish()`；未自定义的默认 `dropinfo.json` 模板可随游戏语言自动热切换并覆盖为当前语言模板（保留用户自定义词条或 `noteKeys/noteTexts`）；`EtgMultiplayerInteractableInfo` 补全全部 50 个已知 NPC/设施/神龛条目的英文标题/分类/简介及宝箱、未知神龛/NPC fallback。
  - **局内 HUD 与结算界面**：`TeamHudRowText`（`DOWN` / `倒地`）、幽灵观战提示、楼层等待通知、过去关卡播报、角色回落名、版本角标与四人联机结算页面/页签总览。

---

## 3. 验证记录与已知边界

- **构建与打包**：`.\build_and_run.ps1 -BuildOnly` 通过（`BUILD-OK NOT-DEPLOYED`，0 错误）；`tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、Gitea 下载回读 `Verify` 460 项全部通过（均通过 `-RequireBridgeBuildId 2026112704`）。
- **离线回归**：`test_hybrid_and_midrun_join.ps1`（`23/23`）、`test_dropinfo_cycle_hint.ps1`、`test_dropinfo_layout.ps1`（`39/39`）、`test_version_badge.ps1`（`42/42`）、`test_team_hud_text_cache.ps1`、`test_settlement_flow.ps1`、`test_key_binding_navigation.ps1`（`39/39`）、`test_pause_menu_rows.ps1`、`test_bossrush_payment.ps1`（`54/54`）、`test_personal_menu_input.ps1`（`636/636`）、`test_20261201_recovery.ps1`（`389/389`）、`test_20261201_receive.ps1`、`test_state_frame_coalesce.ps1`（`535/535`）、`test_receive_fairness.ps1`（`56/56`）、`test_playtest_20261130_stress.ps1`（`29/29`）与 `test_foyer_lobby.ps1` 前 4 项均通过；`test_heartbeat_pose` / `test_dropinfo_details` / `test_npc_mode_services` / `test_DelayedQuickRestart` 因既有测试桩/静态提取清单滞后于主线而编译失败（与本次改动逻辑无关）。
- **未验边界**：尚未在本版发布后执行新一轮真实 Steam / 多机局域网实机联机验收。累计前置特性见 [RELEASE-v0.388.0.md](RELEASE-v0.388.0.md)。
