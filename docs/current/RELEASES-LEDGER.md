# 发布台账（RELEASES）

## 2026-12-06 v0.391.0 正式发行

- 覆盖自 `v0.390.5` 起合入的 **PR #2186**（异教徒大厅普通联机选角与生命周期、单人终点拦截、2–4 人同场混战异教徒过去：`0xFB` `aliveMask` 多人掩码、安全出生点与旧门拦截、默认影子枪全武器 PvP 与空响弹、五处死亡隔离与同批裁决/加时重赛、相机与最终对白/片尾交接、`0xE9` 按 `participantId` 定向发奖与 3 秒落盘退厅收口，以及实机验收期间同步修复的 4 项联机缺陷）。产品 `0.391.0` / `compat=391` / `wire=255`（与 `v0.390.x` 不兼容）；tag `v0.391.0` 固定 `69fd518026abb1f6e2c5e416c6d1776b2821ea4e`，[大白话发布说明](RELEASE-v0.391.0.md)。
- 依据 `build/release-v0.390.5/EtG-Multiplayer-v0.390.5-full-20261205.zip` 并沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；全量编译 0 错（`BUILD-OK NOT-DEPLOYED`，主 DLL `7,115,776` B，SHA256 `C1C788A8D8AA1071985CD1698142DBC719B8F4FAE7046DAE84940815ABF3B365`）、阶段 A/B 全量离线回归通过、**三端真实 `EtG.exe` LAN 实机验收通过（0 错误 0 异常）**，`tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项与下载回读 `Verify` 460 项均通过；未永久部署。
- Release `id=43`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.391.0/EtG-Multiplayer-v0.391.0.zip)（asset 101，`3,074,129` B，SHA256 `0ADC904355EFD2C92589FD59DF0B66289DB0D8FCA35C02029BFEC70DED1184BA`）、[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.391.0/EtG-Multiplayer-v0.391.0-full-20261206.zip)（asset 102，`3,669,903` B，SHA256 `B49DE485A4E741121C9649A0DBB52D591B878CA2BA40ABBC022F3E4C628440A0`）与[Thunderstore 标准包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.391.0/ouya_1-EtgMultiplayerMod-0.391.0.zip)（asset 103，`3,151,144` B，SHA256 `A0C03F09D76D2AD7FF8A59A5F4BC58EEA41C67AE582C8C895D5E6F24A11A9BBE`）。

## 2026-12-05 v0.390.5 正式发行

- 覆盖自 `v0.390.4` 起合入的 **PR #2185**（Fixes `#2180`–`#2184`：客机近战消弹与主机 `0x32` 接触退休豁免已反射友方弹丸、非敌人武器帧事件音效在回环归零后转发枪械捕获管线、影子端 `PhaseReload` 屏蔽预输入挥砍、`ShadowShotPulse.Sample` 放行 `PhaseSlash`、空/None 特效池提前返回不误增 `gunVfxDropped`、鼠王捕鼠夹晚加入/重连过滤已触发夹具，以及修复 `test_reflection_pause_retirement_temp.ps1 -EarlyDeath` 并新增 `tests/test_blasphemy_guard_flash_fixes.ps1`）。产品 `0.390.5` / `compat=390` / `wire=255`；tag `v0.390.5` 固定 `d053d2af4afa80f502a45b23382ec4b4cb1d004d`，[大白话发布说明](RELEASE-v0.390.5.md)。
- 依据 `build/release-v0.390.4/EtG-Multiplayer-v0.390.4-full-20261205.zip` 并沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；全量编译 0 错（`BUILD-OK NOT-DEPLOYED`，主 DLL `7,079,936` B，SHA256 `B668682ED2A1520D1A03108694D692FE2FD832289A4ED6CA834CB641CB34CD2C`）、核心 **18/18**、`test_blasphemy_guard_flash_fixes`（14/14）、`test_h4_weapon_failures`（63/63）、`test_dual_wield_operation_temp -Suite MeleePhase -CandidateOnly`（18/18）、`test_reflection_pause_retirement_temp -EarlyDeath`（57+23 候选与 14+4 基线负控）、`tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项与下载回读 `Verify` 460 项均通过；**未执行实机联机验证**，未永久部署。
- Release `id=42`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.5/EtG-Multiplayer-v0.390.5.zip)（asset 98，`3,058,459` B，SHA256 `3693D89999D48FA451107AD9A9E739691E6C53128D5A75BAA8A188FF5220A495`）、[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.5/EtG-Multiplayer-v0.390.5-full-20261205.zip)（asset 99，`3,654,233` B，SHA256 `FFC7A7F949CFFDEE18CF45CBEC568C9215CF34E2B211609153BAA963CB39CB8A`）与[Thunderstore 标准包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.5/ouya_1-EtgMultiplayerMod-0.390.5.zip)（asset 100，`3,188,692` B，SHA256 `D0B2BF4CB849834227E5D03AA062F56DB3CE8F5D0EC90E8EDDE82EBED639DBC2`）。

## 2026-12-05 v0.390.4 正式发行

- 覆盖自 `v0.390.3` 起合入的 **PR #2179**（Fixes `#2178`：锁定 NPC 对话不可逆中断清理原生锁/相机/小地图、神龛与医生帐篷插件托管幂等租约 + `WarpToPoint` 传送前预清理、`ReleaseStaleTalkPartner` 孤立 `IsTalking` 与同房 `TalkingState.None` 让位及直接赋值 `TalkingPlayer` 前任清理）。产品 `0.390.4` / `compat=390` / `wire=255`；tag `v0.390.4` 固定 `55229149be1346142a04ca195d76f6f7feda4fa3`，[大白话发布说明](RELEASE-v0.390.4.md)。
- 依据 `build/release-v0.390.3/EtG-Multiplayer-v0.390.3-full-20261205.zip` 并沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；全量编译 0 错（`BUILD-OK NOT-DEPLOYED`，主 DLL `7,079,424` B，SHA256 `EF78B867DD05B9E1F2A1777EAC22DB3CDB2BA39434B9341A6B2B92DB7AA8CF65`）、核心 **18/18**、`test_npc_conversation_locks`（78/0，18 变异全拦截）、`test_npc_talk_admission`（117/0，11 变异全拦截）、`test_npc_coop_fixes` 9 组回归、`tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项与下载回读 `Verify` 460 项均通过；**未执行实机联机验证**，未永久部署。
- Release `id=41`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.4/EtG-Multiplayer-v0.390.4.zip)（asset 95，`3,057,984` B，SHA256 `AB33CC481214EA957E1B030DEDE3D2C84FFBD8C16754712A69E07D6638D797D3`）、[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.4/EtG-Multiplayer-v0.390.4-full-20261205.zip)（asset 96，`3,653,758` B，SHA256 `71DC07594ED53A80D600CFE8F5021E06E3020D7DF06F3CA186FAECC09F8CA99E`）与[Thunderstore 标准包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.4/ouya_1-EtgMultiplayerMod-0.390.4.zip)（asset 97，`3,149,699` B，SHA256 `1FE0F1AEFBFDE54A963B7CBDE34204BAB4930B575D06985D67A1B0F3CC2E44F7`）。

## 2026-12-05 v0.390.3 正式发行

- 覆盖自 `v0.390.2` 起合入的 **PR #2177**（Fixes `#2176`：左侧掉落/NPC 图鉴支持 `F8` 一键开关、`F9` 面板勾选、原生 `ESC -> 选项 -> 键盘设置` 第 5 项绑定与 1.8s 提示及底栏 `[F8] 隐藏图鉴`；基于中文 Wiki「分类-NPC」接入 35 位功能 NPC + 2 种嚼枪怪共 37 条 3~5 行实战要点，并以 `BaseShopController` 枚举优先+别名最长匹配+父节点回退精确识别）。产品 `0.390.3` / `compat=390` / `wire=255`；tag `v0.390.3` 固定 `5653bb642b512fb2fb6481121dfcd3046ec00cd0`，[大白话发布说明](RELEASE-v0.390.3.md)。
- 依据 `build/release-v0.390.2/EtG-Multiplayer-v0.390.2-full-20261205.zip` 并沿用 ABI 5 / `buildId=2026120301`；全量编译 0 错（`BUILD-OK NOT-DEPLOYED`，主 DLL `7,073,792` B，SHA256 `859EE6F9F0E027CDB71A42A66D9C70C58638FAF55C1A9E8A6EF3D6BF60A13213`）、核心 **18/18**、`NpcWikiCatalogTests`（37 条全通）、`test_key_binding_navigation`（45/0）、`test_dropinfo_layout`（39/0）、`test_dropinfo_cycle_hint`、`test_version_badge`（42/0）、`tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项与下载回读 `Verify` 460 项均通过；**未执行实机联机验证**，未永久部署。
- Release `id=40`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.3/EtG-Multiplayer-v0.390.3.zip)（asset 92，`3,055,258` B，SHA256 `DDE1D1C0534099E72663BD5CD9273794297F516A86D7C04D12CA898182C9457E`）、[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.3/EtG-Multiplayer-v0.390.3-full-20261205.zip)（asset 93，`3,651,032` B，SHA256 `19B0CEFF8E61CF265CB541B787F286F1DF0C86BBFC233BF240E26F2C624908C8`）与[Thunderstore 标准包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.3/ouya_1-EtgMultiplayerMod-0.390.3.zip)（asset 94，`3,184,815` B，SHA256 `6CAFBD2A6D378129DB981CD9E12D5CA8FD22607AB27E995FA07777E5DE197C59`）。

## 2026-12-05 v0.390.2 正式发行

- 覆盖自 `v0.390.1` 起合入的 **PR #2175**（Fixes `#2174`：补充 `TalkDoerLite.OnDisable` 非锁定会话清理与 `NpcTalkAdmissionPrefix.ReleaseStaleTalkPartner` 对已销毁/非锁定失活/非锁定 `Passive` `TalkPartner` 自愈让位，新增 1.0 秒节流诊断日志与 6 项回归单测，解决铁匠等 NPC 切房后按 `E` 无反应问题）。产品 `0.390.2` / `compat=390` / `wire=255`；tag `v0.390.2` 固定 `77584f724d0ec77c049ff321f8837f8913b24169`，[大白话发布说明](RELEASE-v0.390.2.md)。
- 依据 `build/release-v0.390.1/EtG-Multiplayer-v0.390.1-full-20261205.zip` 并沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；全量编译 0 错（`BUILD-OK NOT-DEPLOYED`，主 DLL `7,046,656` B，SHA256 `DEE0DDC1D1E4C297949358EDEFB39A548C91EEF147D5E8F6BE33D559DD85804E`）、核心 **18/18**、`test_npc_talk_admission`（111/0，11 变异全拦截）、`test_npc_conversation_locks`（74/0，18 变异全拦截）、`tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项与下载回读 `Verify` 460 项均通过；**未执行实机联机验证**，未永久部署。
- Release `id=39`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.2/EtG-Multiplayer-v0.390.2.zip)（asset 89，`3,044,482` B，SHA256 `5CB9F389A5053F2BCC6FCEE1CB3617D73ED6B52672C9F42F191C0ED2FD162847`）、[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.2/EtG-Multiplayer-v0.390.2-full-20261205.zip)（asset 90，`3,640,256` B，SHA256 `D9152851AB258993708ACE162B076E69319E4DA0DD4C673AFB62640090B56D2B`）与[Thunderstore 标准包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.390.2/ouya_1-EtgMultiplayerMod-0.390.2.zip)（asset 91，`3,133,961` B，SHA256 `F912F489572070D969B4E7410A02A8B7F08A71D49C8C7165148E38866E47B1B9`）。

## 2026-12-04 v0.388.9 正式发行

- 覆盖自 `v0.388.8` 起经四批次集中审校合并的 **PR #2125**（`#2123` Batch H1：`55f4d561`，遥控地雷/感应雷/诱饵客户端权威与清理、Boss 集结倒地/中途等待防软锁、跨房复活、WalkIn 与无伤底座）、**PR #2126**（`#2124` Batch H2：`a6f269e3`，`CustomChest` 零分配切片、主机退席/客机 Sockets 超时/半开握手清理、拾取 `attempted` 防 20s 屏障、`#2105` 心仓冷回退解冻、客机开箱钥匙托管与 `ref byte` 前缀、主机环境账本）、**PR #2134**（`#2127` Batch H3：`77c9e7ef`，Goop 17 处写拦+精确放行换弹弹幕/骑士枪 550 盾、狼/商店偷窃/敌人 Charm+Speed+未映射状态收敛、QuickRestart/逃生绳/传送眼/NPC 枪械、3 处击退重载、空响弹 `0x20` 反弹防重复反转销毁、主机未结算反射弹退休、死亡流首包宽限/独立 `NeedBaseline`、Clone/Gun Soul/Past 11 项视图恢复）、**PR #2133**（`#2128` Batch H4：`25fd9bd5`，弹幕与隔离体缓冲/分帧、武器故障隔离与回滚、敌怪状态容错、表现热点零分配、P2-04/12/13/14/15/18/26）及 **`fcd751c2`**（合后 6 份跨批测试桩对齐）。产品 `0.388.9` / `compat=388` / `wire=255`；tag `v0.388.9` 固定 `0ddb62120e56a67c8ce59ebc34c928a689cb5709`，[大白话发布说明](RELEASE-v0.388.9.md)。
- 依据 `build/release-v0.388.8/EtG-Multiplayer-v0.388.8-full-20261203.zip` 并沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；打 tag 前 `.\build_and_run.ps1 -BuildOnly` 0 错（`BUILD-OK NOT-DEPLOYED`，主 DLL `6,996,480` B，SHA256 `B27695468C2EB0D56D09CCD6798ABE896BE0919284DAA6549694F3D0E35DE9A0`）、核心 **18/18** 与 `test_version_badge.ps1`（42/0）通过；合后 **34/34** 跨批回归全绿（基线问题单 `#2129`–`#2132` 保持开放另案跟踪）；1–6 层带战斗双开实机 `build/real-play-h1h4-floorprog6-20261204-090920`（`native/result.json` `status: PASS`，1–6 层及 `tt_bullethell` 指纹 `3EFF0330`、布局、Boss 集结与 Goop 检查点一致，0 NRE / 0 异常 / 0 `DOOR: unresolved=1`，0 残留 `EtG.exe`）与 `tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、下载回读 `Verify` 460 项（SHA256 一致）均通过。
- Release `id=35`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.9/EtG-Multiplayer-v0.388.9.zip)（asset 80，`3,026,290` B，SHA256 `86831E4E557613BDEF32892FF217A436608DD1D42DDDE5E969CCA4B66CAC95A7`）与[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.9/EtG-Multiplayer-v0.388.9-full-20261204.zip)（asset 81，`3,622,064` B，SHA256 `D85E2F4958731D3EAF1C7D390761FD1E49C93118A595B8849F3750D4DC54E4F8`）；未永久部署到正式插件目录。

## 2026-12-03 v0.388.8 正式发行

- 覆盖自 `v0.388.7` 起合入的 **PR #2121**（`#2120` Batch E：矿洞油灯光束/实体弹区分、远端副本生成/Boss 灯/死亡与爆炸出热路径+收包帧预算、冷原型清敌见证、Goop 重放 512 上限与基线裁剪及尾部重试）、**PR #2122**（`#2119` Batch F：`FullRun` 底座 119/119+35 负控、协作 486/486+98 负控）、**`d13d689d`**（增量 `_Rooms` 隐藏房锁索引修复 + Abbey 下水道实机通 `build/real-play-fullrun-abbey-doorfix-r4`）、**`30d1f1d8`**（`MovingPlatform.OnDestroy` + `ClearStalePlayerSupportingPlatforms` 修复客户端进第 6 层 `HandlePitChecks` `NullReferenceException`）与 **`2ca264f3`**（Batch G 第 6 层 Bullet Hell 探针跨浮岛翻滚进洞全流程）。产品 `0.388.8` / `compat=388` / `wire=255`；tag `v0.388.8` 固定 `f85b2a5f644d8f3ef560643ebe3ad54e56892405`，[大白话发布说明](RELEASE-v0.388.8.md)。
- 依据 `build/release-v0.388.7/EtG-Multiplayer-v0.388.7-full-20261203.zip` 并沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；Batch E 离线专项与 Cecil 23 个 Goop 方法无新增反射/装箱通过（既有 Goop 饱和缺口 1 项、无因果挂钩模型 3 项及旧 `effects` 夹具编译问题保留）；打 tag 前 `.\build_and_run.ps1 -BuildOnly` 0 错（`BUILD-OK NOT-DEPLOYED`）、18 套核心回归 **18/18** 与 `test_version_badge.ps1`（42/0）通过；1–6 层双开实机 `build/real-play-floorprog6-g-r11`（`result.json` `status: PASS`，1–6 层及 `tt_bullethell` 指纹 `3EFF0330`、布局与 Goop 检查点一致，0 NRE / 0 异常，0 `DOOR: unresolved=1`，0 残留 `EtG.exe`；`test_floor_progression_native.ps1:381` 在 `r11` 后补齐第 5 层 `bullet-hell` 检查并经 AST/离层日志回放验证）与 `tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、下载回读 `Verify` 460 项均通过。
- Release `id=34`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.8/EtG-Multiplayer-v0.388.8.zip)（asset 78，3,014,686B）与[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.8/EtG-Multiplayer-v0.388.8-full-20261203.zip)（asset 79，3,610,460B）；未永久部署到正式插件目录。

## 2026-12-03 v0.388.7 正式发行

- 覆盖自 `v0.388.6` 起合入的四批次性能优化：**PR #2113**（`#2111` Batch A：Boss/预警候选早退、`CanCreateEnemyDummies` 帧缓存、`LocalGameplayViewport` 帧缓存、音频 O(1) 查表与发射器池化、`ReadEnemyForm` 负缓存、雕像节流 bug 修复、尸体兜底 10Hz 门控）、**PR #2114**（`#2112` Batch B：`0x11`/`0x1A` 同步关碰撞+表现延入 `Update`、尸块 Shader 预热、`0x2C` 子包记账、`0x7D` 克隆延迟重放、`0x01` 零延迟弹壳下帧生成、`pumpHardStop` 确认积压计数）、**PR #2117**（`#2115` Batch C：12 类包进 `CanBorrowEnvelopeInner`、快照/姿态/射击/网格缓冲复用、Host `NetworkProjectile` 69 字段池化、附带修复 `TickBossSync` `clientTerminal` 与 `ClearEnemies()` 缓存清理）与 **PR #2118**（`#2116` Batch D：`EtgMultiplayerGoopNativeAdapter` 94 处反射直访 + 敌怪状态/尸体/弹丸去反射）。产品 `0.388.7` / `compat=388` / `wire=255`；tag `v0.388.7` 固定 `184e81667b40cf02df3d6151de0424debbb3d143`，[大白话发布说明](RELEASE-v0.388.7.md)。
- 依据 `build/release-v0.388.6/EtG-Multiplayer-v0.388.6-full-20261203.zip` 并沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；四批独立 Code Review 全过；Cecil 47/47 目标方法 `reflect_ops=0`、`IDictionary_ops=0`、`IntVector2_box=0`；18 套离线回归全绿及 Goop 定向套件全绿（既有 Treadnaught 5 项基线失败与 S3 2 项基线失配确认来自历史提交，非本轮引入）；打 tag 前 `.\build_and_run.ps1 -BuildOnly` 0 错、`test_version_badge.ps1`（42/0）与 `test_publicized_hotpaths.ps1` 通过；双开 3,120 帧战斗实测 `build/real-play-batch-cd-e1768380`（`RECORDED`、0 异常、Goop 钩子 5/5+6/6 与 16/16 失败数为 0、`EtG.exe` 残留为 0；对比 `v0.388.6`：主机 `plugin` 降 38%–45%、`combat` 降 65%–67%、`midKB/f` 中位数 `7.1→6.3`，客机 `plugin` `854→660ms`、`net` `192→89ms`、`RECV-SLOW` `18→2`、战斗期 `0x11`/`0x1A` 慢包清零、`FRAME-STATS` p99 `19.45→18.16ms`）与 `tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、下载回读 `Verify` 460 项均通过。
- Release `id=33`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.7/EtG-Multiplayer-v0.388.7.zip)（asset 76，3,009,511B）与[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.7/EtG-Multiplayer-v0.388.7-full-20261203.zip)（asset 77，3,605,285B）；未永久部署到正式插件目录。

## 2026-12-03 v0.388.6 正式发行

- 覆盖自 `v0.388.5` 起合入的 **PR #2110**（Fixes `#2109`：接入社区 Publicized `Assembly-CSharp.dll` 与 `Mono.Cecil` 可移植兜底 + `IgnoresAccessChecksTo`，完成 `EtgMultiplayerShadowPlayer.cs`、`EtgMultiplayerMeduziProjectileVisuals.cs`、`EtgMultiplayerForgeHammer.cs` (+ `EtgMultiplayerChallengePlaceables.cs`)、`EtgMultiplayerBossAssembly.cs`、`EtgMultiplayerPastScene.cs`、`EtgMultiplayerEnvironment.cs` 六大热点模块去反射与去装箱）。产品 `0.388.6` / `compat=388` / `wire=255`；tag `v0.388.6` 固定 `8f69aa7c0e55b6b85e65e3ae9099bbcde3a49e3c`，[大白话发布说明](RELEASE-v0.388.6.md)。
- 依据 `build/release-v0.388.5/EtG-Multiplayer-v0.388.5-full-20261203.zip` 并沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；插件编译 `BUILD-OK NOT-DEPLOYED`（0 错误）；Cecil IL 复核 6 文件已改热方法 `reflect_ops=0`；18 套离线回归全绿（含 `test_forge_hammer_product` 67/0、`test_compat_beam_relay` 94/0、`test_boss_intro_selection` 79/0、`test_boss_intro_native_il` 18/0、`test_boss_assembly_doors` 71/0、`test_boss_boarding_ownership` 134/0、`test_past_scene_outcome` 54/0、`test_past_scene_bursts` 71/0、`test_floor5_past_perf_cache` 134/0、`test_scene_assets_2105` 45/0、`test_environment_trap_index` 94/0、`test_sewer_perf_latency_fix` 27/0、`test_state_frame_coalesce` 535/0、`test_packet_range_2096` 123/0、`test_version_badge` 42/0）；双开 3,120 帧战斗实测 `build/real-play-v03886-candidate`（`RECORDED`、0 异常、`EtG.exe` 残留为 0，稳态主/客 `modKB/f` 为 `8.5–9.4` / `6.6–6.8`，尾段 `0.0 KB/f`）与 `tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、下载回读 `Verify` 460 项均通过。
- Release `id=32`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.6/EtG-Multiplayer-v0.388.6.zip)（asset 74，3,004,435B）与[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.6/EtG-Multiplayer-v0.388.6-full-20261203.zip)（asset 75，3,600,209B）；未永久部署到正式插件目录。

## 2026-12-03 v0.388.5 正式发行

- 覆盖自 `v0.388.4` 起合入的 **PR #2107**（Closes `#2105`：1.5 层下水道 `0x2C`/Goop 空清理风暴治理、全仓 Goop `Ignite/Freeze/Electrify/RemoveCircle` 空操作与嵌套拦截、`FindSleepingSimpleSecretSwitchPostfix`/柱子/宝箱/矿车/暗墙/商人/神龛/Boss 等按层缓存与退避、火把/木桶/环境 0.75s 广播分片限流）与 **PR #2108**（Closes `#2106`：[Batch A–E 红队集中修复](redteam-audit-20261203.md)：`Projectile.OnRigidbodyCollision` 三组 `__state` 拆类隔离、Boss 集结/鼠王拳击/NPC/过去关/续局软锁、核心 `Finalizer`、`WantKey` 预扣防双锁、`HeartDispenser` 校验、`activeItemUseOrdinal` 持久化预留、`iBomb`/伤害倍率/快速清房、材质与跨层引用清理、音频去反射与原生桥加固）。产品 `0.388.5` / `compat=388` / `wire=255`；tag `v0.388.5` 固定 `85fbafa765e7b4c84508021b872778f703491bfb`，[大白话发布说明](RELEASE-v0.388.5.md)。
- 依据 `build/release-v0.388.4/EtG-Multiplayer-v0.388.4-full-20261202.zip` 并**随包升级原生桥接**至 `build/bridge-2106-014704/etgm_steamnet_bridge.dll`（ABI 5 / `buildId=2026120301`，MSVC `/MT` x64，263,680 B）；插件编译 `BUILD-OK NOT-DEPLOYED`（0 错误）；`#2105` 10 套核心回归与满容量原生回归、`#2106` 全套离线/Harmony/恢复/AppID 480（208/208）回归、打 tag 前复验（`test_version_badge` 42/0、`test_sewer_perf_latency_fix` 27/0、`test_projectile_collision_state`、`test_boss_assembly_behavior`）、同机双开 3,120 帧战斗（`real-play-2105-final-001818` 与 `real-play-redteam-2106-final-021848`，均 `RECORDED`、0 异常）与 `tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、Gitea 下载回读 `Verify` 460 项均通过。
- Release `id=31`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.5/EtG-Multiplayer-v0.388.5.zip)（asset 72，3,007,478B）与[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.5/EtG-Multiplayer-v0.388.5-full-20261203.zip)（asset 73，3,603,252B）；未永久部署到正式插件目录。

## 2026-12-02 v0.388.4 正式发行

- 覆盖自 `v0.388.3` 起合入的 **PR #2104**（Fixes `#2103`：Loot Bag / `LootEngine.SpawnCurrencyManual` 受击个人掉落金币采用“双端可见 + 禁用远端吸附 + 6s 寿命闪烁 + `0x1C` 个人返还仅退原主”，严格守恒 `ΔTeam <= 0` 杜绝全队刷钱；同步修正 `FindOwnWindowHandle` 与 `tests/ProbeWindowLayout.ps1` 的 `UnityWndClass` 窗口识别）。产品 `0.388.4` / `compat=388` / `wire=255`；tag `v0.388.4` 固定 `eb4dd333cfdedd7e16bb2ca76a16353add905b5c`，[大白话发布说明](RELEASE-v0.388.4.md)。
- 依据 `build/release-v0.388.3/EtG-Multiplayer-v0.388.3-full-20261202.zip`（原生桥 ABI 5 / `buildId=2026112704` 未重建）；插件编译 `BUILD-OK NOT-DEPLOYED`（0 错误）；`test_personal_spilled_coin.ps1`（42/0）、`test_version_badge.ps1`（42/0）、同机双开 3,120 帧 `FrameTimingPair Combat`（`RECORDED`、0 异常）、双端普通金币 `PickupSweep Currency`（`PICKUP-SWEEP PASS`）与 `tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、Gitea 下载回读 `Verify` 460 项均通过。
- Release `id=30`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.4/EtG-Multiplayer-v0.388.4.zip)（asset 70，2,981,777B）与[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.4/EtG-Multiplayer-v0.388.4-full-20261202.zip)（asset 71，3,577,551B）；未永久部署到正式插件目录。

## 2026-12-02 v0.388.3 正式发行

- 覆盖自 `v0.388.2` 起合入的 **PR #2093**（#2091 弹幕海残影上限、`0x67`/`0x3D` 合并限流、爆炸音效与表现池化及激光网格复用）、**PR #2094**（#2092 敌弹海密度自适应降频、池化与热路径零分配及我方分段拐点泛化）、**PR #2098**（#2095 主线程布局哈希/隐藏层扫描/代理刚体/`0x0C` 门扫描/缓冲日志与 85.43% 降噪）、**PR #2100**（#2096 收包池分级、世界信封原位校验、Steam 鉴权缓存与增援/超热/围巾/反射空转抑制）与 **PR #2102**（#2097 过去场景瘦身 97%、陷阱未命中缓存、无 Boss 零空包、`0xAD` 去重与音频 ACK 减负）。产品 `0.388.3` / `compat=388` / `wire=255`；tag `v0.388.3` 固定 `fc6b69032de7d63ebbd2174c2dab1437c66841bd`，[大白话发布说明](RELEASE-v0.388.3.md)。
- 依据 `build/release-v0.388.2/EtG-Multiplayer-v0.388.2-full-20261202.zip`（原生桥 ABI 5 / `buildId=2026112704` 未重建）；插件编译 `BUILD-OK NOT-DEPLOYED`（0 错误）；`test_playtest_20261201_regressions.ps1`（32/0）、`test_bouncy_shot_perf_goop.ps1`（25/0）、`test_bullet_hell_vfx_audio_pool.ps1`（10/0）、`test_bullet_hell_audit_stress.ps1`（12/0）、`test_version_badge.ps1`（42/0）与 `tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、Gitea 下载回读 `Verify` 460 项均通过。
- Release `id=29`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.3/EtG-Multiplayer-v0.388.3.zip)（asset 68，2,981,915B）与[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.3/EtG-Multiplayer-v0.388.3-full-20261202.zip)（asset 69，3,577,689B）；未永久部署到正式插件目录。

## 2026-12-02 v0.388.2 正式发行

- 覆盖自 `v0.388.1` 起合入的 **PR #2086**（#2082 隐藏房护甲/空响弹拾取共享、#2083 主机已装备物品不误在隐藏房通道掉落、#2084 客机挑战祭坛激活与注销清理、#2085 弹幕海 GC/CPU 减卡）与 **PR #2090**（#2087 `teammateShots` 对象池与外观脏门控 + 全反弹武器分段拐点接力 + 高密度降频、#2088 `0x3C` 撞墙特效合并限流、#2089 Goop `OpRing minRadius=0` 与换层定义自愈）。产品 `0.388.2` / `compat=388` / `wire=255`；tag `v0.388.2` 固定 `6796f54e8c1eb1518b3295ba3bcb1689c14f0c33`，[大白话发布说明](RELEASE-v0.388.2.md)。
- 依据 `build/release-v0.388.1/EtG-Multiplayer-v0.388.1-full-20261201.zip`（原生桥 ABI 5 / `buildId=2026112704` 未重建）；插件编译 `BUILD-OK NOT-DEPLOYED`（0 错误）；`test_playtest_20261201_regressions.ps1`（32/0）、`test_bouncy_shot_perf_goop.ps1`（25/0）、`test_version_badge.ps1`（42/0）与 `tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、Gitea 下载回读 `Verify` 460 项均通过。
- Release `id=28`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.2/EtG-Multiplayer-v0.388.2.zip)（asset 66，2,953,496B）与[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.2/EtG-Multiplayer-v0.388.2-full-20261202.zip)（asset 67，3,549,270B）；未永久部署到正式插件目录。

## 2026-12-01 v0.388.1 正式发行

- 修复 `v0.388.0` 前厅快照 `0xA6` byte[145]（`lobbySteamOriginMask`）校验拒绝导致的两个联机阻塞 Bug（局域网客机只能看到自己、Steam 与局域网均无法进第 1 层且无 `1/3` 提示），并完成多人联机菜单、大厅/浏览器/暂停退出、原生按键设置与冲突提示、F8/F9 控制面板、掉落物/50 项 NPC 交互物图鉴与 HUD/结算界面的中英文本地化。产品 `0.388.1` / `compat=388` / `wire=255`；tag `v0.388.1` 固定 `b3bdbf90ee918b1c713c400400071ff99a756b30`，[说明](RELEASE-v0.388.1.md)。
- 依据 `build/release-v0.386.6/EtG-Multiplayer-v0.386.6-full-20261130.zip`（原生桥 ABI 5 / `buildId=2026112704` 未重建）；插件编译 `BUILD-OK NOT-DEPLOYED`（0 错误）；`tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、Gitea 下载回读 `Verify` 460 项均通过。
- Release `id=27`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.1/EtG-Multiplayer-v0.388.1.zip)（asset 64，2,944,775B）与[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.1/EtG-Multiplayer-v0.388.1-full-20261201.zip)（asset 65，3,540,549B）；仅离线验证，未实机、未永久部署。

## 2026-12-01 v0.388.0 正式发行

- #2079（LAN+Steam 混联）/ #2080（同层中途热加入），产品 `0.388.0` / `compat=388` / `wire=255`；tag `v0.388.0` 固定 `bb7da3d67d97a5b5afcdc00aa869165be092f4de`，[累计说明](RELEASE-v0.388.0.md)覆盖自 `v0.386.5` 以来全部合入（#1900、#2038–#2078）及当前新增能力与跨局金币账本修复。
- 依据实际下载的 `EtG-Multiplayer-v0.386.5-full-20261130.zip`（3,486,986B），原生桥沿用 ABI 5 / `buildId=2026112704`（未重建）；插件编译 `BUILD-OK NOT-DEPLOYED`（0 错误 48 既有警告）；`tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、下载后 `Verify` 460 项通过。
- Release `id=26`（`draft=false, prerelease=false`）：[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.0/EtG-Multiplayer-v0.388.0.zip)（asset 62，2,937,545B）与[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.0/EtG-Multiplayer-v0.388.0-full-20261201.zip)（asset 63，3,533,319B）；仅离线验证，未实机、未永久部署。

## 2026-11-26 v0.378.0 测试发行

- #1804/发行票，产品0.378.0/compat378/wire255；上一实际发行v0.348.0（Release16/tag`d1aa85f8`）。[累计说明](RELEASE-v0.378.0.md)覆盖实际348以来123个PR：老鼠层与拳击、过去关卡与大体型Boss、机关陷阱、道具与协同、Goop恢复、战利品/结算/UI、NPC与性能，保留全部未验边界。
- 完整642源/63 PNG/18引用，0错误49警告；Build458、本地Verify449与下载后Verify通过，独立只读17项检查成立（两包DLL/桥同源、7/22条目、15个继承文件逐一同哈希、说明字段）。**原生桥由当前源码重建**：`3576f2e1`(#1604)改变接收计数行为，buildId由2026112001升至2026112601，ABI4/27导出/PE32+/仅KERNEL32+VERSION；桥接收计数夹具54/0，基线负控2项指定失败。
- 恢复格式HCP16/CJ17→**HCP17/CJ18**（#1583），NPC2保持。tag`v0.378.0`固定`122ffb8c`，Release17公开为prerelease：asset44插件包2,783,293字节、asset45`full-20261126`整包3,379,067字节；全程草稿至下载复验完成后才公开。TEMP副本收尾清理，正式271不变，不部署、不实机。

## 2026-11-24 v0.348.0 测试发行

- #1516/发行票，产品0.348.0/compat348/wire255；上一实际发行v0.336.0（Release15/tag`64575cb0`）。[累计说明](RELEASE-v0.348.0.md)覆盖实际336以来的敌人命中/状态权威十票、敌人与Boss表现、传输/性能/稳定性、鼠锁口径变更与工具清理，保留全部未验边界。
- 完整564源/63 PNG/18引用，0错误50警告；Build452、本地Verify443与下载后Verify443通过，独立只读检查两包DLL/桥同源、7/22条目、63资源与说明字段过。tag`v0.348.0`固定`d1aa85f8`；Release16公开为prerelease，asset42插件包、asset43`full-20261124`整包。桥沿实际336整包ABI4/buildId2026112001，未重编。TEMP副本收尾已清，正式271不变，不部署、不实机。[证据](evidence-release348-20261124/verification.md)。

## 2026-11-23 v0.336.0 测试发行

- #1408/PR1409，产品0.336.0/compat336/wire255；上一实际发行v0.335.0（Release14/tag`4c9eb0b6`），累计覆盖#1387/#1389/#1392/#1394/#1396及#1406。Release15已公开为prerelease，tag`v0.336.0`固定`64575cb0`；未实机。
- 完整551源/63 PNG/18引用，0错误101警告；Build452、本地及下载后Verify各443通过；asset40插件、asset41`full-20261123`整包，独立只读7/22条目与63资源过。[证据](evidence-release336-20261123/verification.md)。TEMP清理BLOCKED保，正式271不变。

## 2026-11-22 v0.335.0 测试发行

- #1376/PR1377，Release14已公开为prerelease，tag`v0.335.0`固定`4c9eb0b62f1ac5cac79da72f57ffdf231e9b5f63`；0.335.0/compat335/wire255。[累计说明](RELEASE-v0.335.0.md)覆盖330以来玩家反馈、Boss协同箱和关卡流程修复，保留全部未验边界。
- [插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.335.0/EtG-Multiplayer-v0.335.0.zip) asset38的根DLL与etgm_native一起放入BepInEx/plugins；[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.335.0/EtG-Multiplayer-v0.335.0-full-20261122.zip) asset39解压游戏根。依赖沿实际v0.330.0整包，桥沿用ABI4/buildId2026112001；HCP16/CJ17/NPC2格式号保持，兼容代335，330与335不能混用。[证据](evidence-release335-20261122/verification.md)。
- 完整551源0错99警告；Build452、本地与下载后独立Verify443通过。草稿在上传前后及下载独核结束均回读，之后才公开；发布记录提交`03022395`已同步，TEMP副本清理BLOCKED保留。未运行游戏、不部署、正式271不变，未用WINDOW。

## 2026-11-21 v0.330.0 测试发行

- #1339/PR1340，Release13已公开为prerelease，tag`1a86def2af1d7f78fa405d3a6191c74ec9aa0d54`；0.330.0/compat330/wire255。[ELI5累计说明](RELEASE-v0.330.0.md)覆盖325以来敌怪动画三轮、近战两批及真实ActorName Boss倍率补修，并保留全部未验边界。
- [插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.330.0/EtG-Multiplayer-v0.330.0.zip) asset36的根DLL与etgm_native一起放入BepInEx/plugins；[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.330.0/EtG-Multiplayer-v0.330.0-full-20261121.zip) asset37解压游戏根。依赖沿实际Release12/asset35，桥无源码变化，沿用ABI4/buildId2026112001。
- 托管548源0错100警告；Build452、本地与独立Verify443通过。实际下载两个附件后独立Verify443及核心检查通过，创建到独核阶段回读草稿后才公开；未运行游戏，不部署，正式271不变。[证据](evidence-release330-20261121/verification.md)。
- HCP16/CJ17/NPC2保持；更早HCP15不能直接续局，CJ17/NPC2新尾段对旧读取器不兼容。65刀圈、539尸体弹、Owner/Agunim、#332 8/33及旧FAIL/清理BLOCKED保留，未用WINDOW。

## 2026-11-20 v0.325.0 测试发行

- #1285/PR1286，Release12已公开为prerelease，tag固定合入点`4a4f1411831660a67cff406ff0423ffa9a84c913`。0.325.0/compat325/wire255；[累计说明](RELEASE-v0.325.0.md)覆盖321以来8个产品PR及#1159独立修复、工具和全部保留边界。
- [插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.325.0/EtG-Multiplayer-v0.325.0.zip) asset34的根DLL与etgm_native一起放入BepInEx/plugins；[首次安装整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.325.0/EtG-Multiplayer-v0.325.0-full-20261120.zip) asset35解压游戏根。其它依赖沿实际Release11/asset33，新桥MSVC /MT重新构建，ABI4/buildId2026112001。
- 托管544源0错102警告、桥0错2条SDK警告；Build452、本地与独立Verify443、实际上传下载及独立下载Verify443通过。创建、上传、下载和独核阶段均回读草稿，完成后才公开；最终元数据及tag确认。[证据](evidence-release325-20261120/verification.md)。未运行桥或游戏，不部署，正式271不变。
- HCP16拒旧HCP15；CJ17/NPC2新增尾段，321拒新载荷，降级使用升级前资料。旧失败/partial与清理BLOCKED保留，未用WINDOW，不将发行与行政关票当实机验收。

## 2026-11-19 v0.321.0 测试发行

- 0.321.0/compat321/wire255，#1256；Release11公开为prerelease，PR1257已合，tag`829d7fdb`。构建产品基线`a301d7a3`，发行PR不改源码。
- [累计说明](RELEASE-v0.321.0.md)覆盖317以来全部动画、枪姿、帧声、死亡/光斑及成本修复；[插件包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.321.0/EtG-Multiplayer-v0.321.0.zip) asset32与[日期整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.321.0/EtG-Multiplayer-v0.321.0-full-20261119.zip) asset33沿实际Release10/asset31依赖与许可。
- 532源编译0错102警告；最终双包Build404、实际下载及独立Verify396项通过。[证据](evidence-release321-20261119/verification.md)。说明首版退回保留；首次创建后回读draft=false，恢复草稿才上传，复验后公开，S3不称全程满足。
- 正式安装仍271，发行不部署、不做实机。旧失败/partial、317发布偏差及清理BLOCKED保留，未用WINDOW。

## 上一发行与历史

- 仓库：http://192.168.5.4:51873/admin/etg-multiplayer-mod
- 最新源码/测试发行 **0.317.0 / wire255 / compat317**，所有端须同为317，不能只比较内包255。**本机正式安装仍271**；本轮不替换插件或启动游戏。
- [v0.317.0测试版](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.317.0)：Release10，draft=false/prerelease=true，tag绑定`63421607fc63ed6d8008f4fbb7c4cd96e31c7192`，已随PR1222合入main `8c255897`，两提交树相同。发行始于11-17，11-18完成回读。[累计说明](RELEASE-v0.317.0.md)、[证据](evidence-release317-20261117/verification.md)。
- [317插件包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.317.0/EtG-Multiplayer-v0.317.0.zip) asset30：已有环境根DLL升级；[317整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.317.0/EtG-Multiplayer-v0.317.0-full-20261117.zip) asset31：游戏根安装，沿实际315整包依赖。Build412、下载和独核各403项；全量/实机/Steam及像素未验。
- 操作审计：创建Release的POST漏设draft/prerelease，曾短暂默认公开；后置草稿、上传并复验实际附件后公开测试版。未宣称全程草稿，细节见发行证据。
- 上一实际发行：[v0.315.0测试版](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.315.0)，2026-11-16，Release9 / draft=false / prerelease=true，tag绑定`709ba977a2539f950f877c97a6cbfd96101df33c`，复核修复经PR1160合入。
- [315整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.315.0/EtG-Multiplayer-v0.315.0-full-20261116.zip)（asset29）解压游戏根；[315插件包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.315.0/EtG-Multiplayer-v0.315.0.zip)（asset28）根DLL升级。依赖沿实际284整包asset27，保12core、加载器、原生桥/stamp及许可。
- [315累计说明](RELEASE-v0.315.0.md)覆盖284以来三会话全部合入和六类独核纠正，保既有失败/缺证与CJ17回滚限制。526源码完整编译0错103警告，双包Build399/独立Verify391/实际上传下载Verify391通过；[证据](evidence-release315-20261116/verification.md)。未实机/Unity/Steam/LAN/像素，不代全量完成。
- 上一发行：[v0.284.0测试版](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.284.0)，2026-11-15，Release8 / draft=false / prerelease=true，tag绑定`ed1d9f7ffc4434a185bdc1ed99b40052044bf099`，含PR984、972及985。
- [EtG-Multiplayer-v0.284.0-full-20261115.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.284.0/EtG-Multiplayer-v0.284.0-full-20261115.zip)（asset27）为游戏根整包，保12core、loader/Doorstop、插件/原生桥stamp与许可；[插件包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.284.0/EtG-Multiplayer-v0.284.0.zip)（asset26）保根DLL升级用途。依赖来自实际Release7/asset25，不取个人配置或重编桥。
- [累计说明](RELEASE-v0.284.0.md)覆盖v0.271.0@4da3863c以来全部合入：进度/续局槽、挑战/钻头、反馈/小怪/详情、主动道具/RTT、卖枪/箱子与Steam优化，另含工具及流程文档；旧失败与未验边界分记。
- 发行构建487源码/63资源/18引用，退出0、0错误102警告；本地双包395项、实际下载回检387项通过。[轻证](evidence-release284-20261115/verification.md)。不是安装、Steam、持久化或实机终验，不新增SHA/逐字节身份清单。
- 上一[v0.271.0](RELEASE-v0.271.0.md)：Release7，tag`4da3863c`，asset24插件/25整包，累计自151、止于原PR528；当时发行编译466/63/18/100警告、双包75/0，首轮换行失败保留。[历史证据](evidence-release271-20261113/verification.md)。后续合并现已按新授权进入284，不沿用当时暂停排期。
- 以下v0.151.0及更早记录为历史，原版本/部署/失败保留，不作为当前发行前置。
- 历史版本规则：`0.<WireGen=Rev>.<DeploySeq>`；tag `v0.<Rev>.<Seq>`。最后一次本机正式部署仍为 **0.143.1 / Rev143**；当前源码与最新测试版为 **0.151.0 / Rev151**，DeploySeq0表示本代未永久部署。
- 最新发行：[v0.151.0 测试版](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.151.0)，2026-11-01，Release id6，`draft=false`、`prerelease=true`，tag绑定源码`a6b4111103817348d1b7cee723641901bd6ad894`（含PR410），双包与累计说明已补齐，未移动tag。
- [插件包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.151.0/EtG-Multiplayer-v0.151.0-20261101.zip)：根目录联机DLL，只替换已有BepInEx环境的插件；[整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.151.0/EtG-Multiplayer-v0.151.0-full.zip)：含12个BepInEx core DLL、winhttp、Doorstop配置、插件与原生桥/build stamp，首次安装解压到游戏根目录。两包附README/KNOWN-ISSUES/BUILD-INFO/完整CHANGELOG，整包另有第三方许可；依赖从上一实际Release5/asset17取用，不声明重新编译或Steam验证。
- [完整累计清单](RELEASE-v0.151.0.md)覆盖`v0.143.1@2bc7e7fb`到`v0.151.0@a6b41111`：网络/换层、币落点、界面、小怪通道及后续修正、Boss通道、跨会话夹具/工具与真实验收边界。首发只写当前蛇王会话且只给四文件升级包，是交付遗漏；原附件ID19保留为被替代历史，不再推荐下载。
- 当前源码发行编译exit0；纠正双包本地与上传后两个实际下载ZIP的布局/可读性/程序集与依赖/说明检查均exit0，包内0.151.0/协议151/63项嵌入素材。不是安装或产品验收，不生成新发行身份hash/逐字节或manifest回执；取消校验不取消双包用途。
- 既有蛇王原生仍partial（同序列pair0、终帧/对应正常退休缺证），黑化血条failed116及图不可复查、小怪Spectre两槽FAIL、Keybullet尾11失配不改；本轮#369 11/23、#370 5/11、#371 0/10、#318 0/6、#332 0/32全部+0。
- 本轮新下载副本、旧包比较输入和重复取数/错误版本许可已退役；保dist三个实际发行ZIP（含被替代首发）、当前产品DLL、现用说明/许可/打包入口、必要轻量检查和发布结果。local、正式插件、游戏资源、存档、配置、.codegraph及旧保护BLOCKED均不处理。
- 以下表格为已发布历史事实，旧校验值与当时验收边界保持原样，不作为当前测试版前置。

| 版本 | tag | 日期 | 插件 SHA256 | 字节 | 目标 commit | Release | 附件 | 增量说明 |
|---|---|---|---|---|---|---|---|---|
| 0.9.6 / p131 (V47 归档) | `v0.9.6-p131-v47` | 2026-10-11 | `28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4` | — | `9704a0c4a0f9bc972b071b27a895171dac84c642` | [id=1](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.9.6-p131-v47)（pre-release） | ZIP 2,344,878B + `.sha256` | V47 既有发行物归档，非新修复；协议 131 |
| 0.138.1 / p138 | `v0.138.1` | 2026-10-22 | `72A06BB4DBAC13C739478ED53210D0A177FFACADC66620801E669414BD5CDE5C` | 4,315,136 | `333b06226c0cee8c86104b04be2241ce16b38f8a` | [id=2](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.138.1)（正式） | 插件包 `F3F750B3…` / 1,849,606B；整包 `DF5B14D4…` / 2,564,139B；各配 `.sha256` | 版本规则首个 Release；wire 未变；累计 84 条已关闭票；部署 2026-10-22 12:51:40 |
| 0.138.2 / p138 | `v0.138.2` | 2026-10-22 | `4F7AFD0D0E9930F0A8020C8BF76DF28F552D31DA288BA3C93C20286FD899E911` | 4,322,816 | `59aa4ce6d5d755507ded4cbfeab492b4ca3512e3` | [id=3](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.138.2)（正式） | 插件包 `371FAB87…` / 1,841,083B；整包 `A181ABF0…` / 2,540,945B（23 条目）；各配 `.sha256` | #279 长帧拆分 native PASS′、#282 DOWN 可观测/就绪闸 evidence-level、#272 TICKS 默认关（离线门）、#283/#284 测试侧；#281b 已回退（C3 FAIL，转 #286）；wire 未变；部署 2026-10-22 17:42:54 |
| 0.138.3 / p138 | `v0.138.3` | 2026-10-22 | `C1DDC5B26EC59D0735E3DDFD0A4BE28FCAADB37B6D956F35BFCE79472914535C` | 4,337,152 | `73235e850e40094a3f59abff36640ba24dc0b968` | [id=4](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.138.3)（正式） | 插件包 `8DEB98A7…` / 1,847,489B；整包 `D068DC5D…` / 2,547,606B（23 条目）；各配 `.sha256` | #286 r4 客机 beam-hold F3′ 重提 + F4 UTC 墙钟（native 产品 PASS；机器 overall=UNCOVERED 保留；C9 WARN）、#285 F1′ 方向门（离线门 PASS、native 场景轴 UNCOVERED）、#287 wrapper 判据（tests-only）；wire 未变；部署 2026-10-22 18:48:55 |
| 0.143.1 / p143 | `v0.143.1` | 2026-10-28 | `1466123BAA0A7603DCCAAD7591B206B060470E8504E45A2FD0F54CD5C513DF75` | 4,605,952 | `2bc7e7fb42bdd11c053b6113f99c8ac23d377660` | [id=5](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.143.1)（正式） | 插件包 `B2BA64F3…` / 1,941,510B；整包 `36F72920…` / 2,642,953B（23 条目）；各配 `.sha256` | 远端播放缓冲 + 客机上行保活 + 断流保留副本 + 游戏中心跳（#364 #366 #360）、两处长局卡顿（#367）、联机大厅/房间浏览/前厅集结与结算页重设计（#365）、常驻版本角标（含 DLL 身份）；wire 138→143（两端必须同为 Rev 143）；含 0.138.3 以来已合入的 20 张 Boss 表现票与 33 张弹幕/产品/工具票；部署 2026-10-28 02:02:23，smoke errorLines=0、存档 0 差异 |
## 备注
- 回滚点（2026-10-28 0.143.1）：`.bak-pre01431-20261028-020223` = `54EB31AA…`/4,356,608B（0.138.3 部署件，也是本地构建，非 Release 产物）。
- v0.143.1 正文记录：`build/release-0143-0/RELEASE-BODY.md`（`95B8BFB2…`/7,585B，与线上正文同源）；打包脚本 `build/release-0143-0/build_packages.py`（输出 `packages.json`）；部署脚本 `deploy.ps1` + `deploy-receipt.json`；smoke 证据 `build/release-0143-0/smoke/`（版本行、errorLines=0、存档哈希前后一致）。
- v0.143.1 可复现性（2026-10-28 实测）：在 `bf978611` 的干净 worktree 重新 BuildOnly，产物 4,605,952 B 与部署件**同尺寸**，逐字节只差 42 B：PE 头时间戳（偏移 136–137）与 csc 每次随机生成的 `<PrivateImplementationDetails>` GUID（两处）。源码清单 digest `7DB594DD…FEA0` 在两棵树一致，所以这是编译器非确定性，不是源码漂移；发布校验以 DLL sha256 为准。
- v0.143.1 合并票：176 张同族小票打「已合并」并入 #368–#377 与 #332；关闭不代表已实现。
- 回滚点（2026-10-22 0.138.3）：`.bak-pre138-3-20261022-184855` = `4F7AFD0D…`/4,322,816B（0.138.2 部署件）。
- v0.138.3 正文记录：`build/release-0138-3/RELEASE-BODY.md`（4,548B，与线上正文同源）；双包构建脚本 `build/release-0138-3/build_packages.py`；smoke 证据 `build/release-0138-3/smoke/`（`v0.138.3 initialized`、errorLines=0、存档哈希不变）。
- 回滚点（2026-10-22 0.138.2）：`.bak-pre138-2-20261022-174254` = `72A06BB4…`/4,315,136B（0.138.1 部署件）。
- v0.138.2 正文记录：`build/release-0138-2/RELEASE-BODY.md`（4,205B，与线上正文同源）；双包构建脚本 `build/release-0138-2/build_packages.py`；smoke 证据 `build/release-0138-2/smoke/`（`v0.138.2 initialized`、errorLines=0、存档哈希不变）。
- v0.138.2 发布前回退 `24a1790`（#281b F3′，r3 C3 产品侧 FAIL：客机光束拖尾 0.38–0.50s），回退 commit `59aa4ce`；r4 见 #286。


- 回滚点（2026-10-22）：`.bak-pre138-1-20261022-125140` = `F1E92CD2…`（0.9.6 前次 #280 部署件）；更早 `.bak-pre280-20261022-122752` = `9C2A8FB0…`。
- v0.138.1 正文记录：`build/release/RELEASE-BODY-v0.138.1.md`（`FC39836C…`/21,704B，与线上正文同源；首版 20,644B 已加整包附件说明）。
- 整包历史23条清单与当前双包安装方式见 `docs/current/RELEASING.md`；本版停发哈希清单、补中文累计说明和第三方许可，不以旧固定条目数判断安装完整。
- 本地 tag `lane223-fs-fix`（`e47f7a9`）未推远端，不用于 Release。
