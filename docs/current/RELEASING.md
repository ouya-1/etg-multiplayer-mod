# 发布流程（RELEASING）— 正式部署与测试版分开记录

## 公开后核对首页

公开测试版后，从 Gitea 回读该次非草稿 Release。逐一对照仓库首页「最新下载」的发行页、首次安装整包、插件升级包和 Thunderstore 标准包：链接应分别等于本次 `html_url` 和相应用途附件的 `browser_download_url`。同时更新安装说明、兼容代、桥是否要一起更换、恢复格式和累计说明链接。ZIP 验证不检查首页；入口全部一致才算下载导航更新完成。

## 发布说明写作规范（大白话 / ELI5，强制）

每次发版面向玩家的说明——包括 `docs/current/RELEASE-v<Version>.md`、Gitea Release 正文、GitHub Release 正文、仓库首页 `README.md` 本版摘要、以及 GitHub `CHANGELOG.md`——**必须全部使用简体中文大白话（ELI5）写法**：
- **讲清玩家体感**：每条修复直接说明“以前玩的时候会踩什么坑 → 现在修好后是什么表现”，按玩家容易理解的主题分组（如战斗与武器手感、角色过去、神龛/宝箱/房间交互、热加入与网络稳定）。
- **严禁堆砌内部代码符号**：不要在玩家向发布说明里堆砌内部类名、方法名或字段名（如 `GoopRecursiveElectrifyPostfix`、`goopTransformDepth`、`recordedBuffOwners`、`Pixelator.HasInstance` 等）；内部技术细节只留在 PR 描述、Commit 信息或内部台账（`RELEASING.md` / `RELEASES-LEDGER.md`）中。

## 每次 Gitea 发版后的固定同步清单（三包发布 + GitHub + Thunderstore）

每次在本地 Gitea 发布新版本，**必须**同步完成以下三件事（`v0.390.1` 起固定执行）：

### 1. Gitea Release 必须附带 Thunderstore `.zip`（三包齐发）
- 除常规 `EtG-Multiplayer-v<Version>.zip`（插件升级包）和 `EtG-Multiplayer-v<Version>-full-<Date>.zip`（首次安装整包）外，每次发版同步打包并上传 Thunderstore 标准包 **`ouya_1-EtgMultiplayerMod-<Version>.zip`**。
- Thunderstore 打包源目录：`C:\workbase\github-migration-etg-mod\thunderstore\stage\`：
  - `icon.png`：使用 `C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\logo\logo.png`（`256x256` PNG）。
  - `manifest.json`：更新 `version_number` 为 `<Version>`，保持 `name="EtgMultiplayerMod"` 与 `dependencies=["BepInEx-BepInExPack_EtG-5.4.2101"]`。
  - `README.md` / `CHANGELOG.md`：更新版本号与本次变更摘要（避免 PowerShell 双引号 here-string 转义乱码）。
  - `plugins/`：放入当版 `EtgMultiplayerMod.dll` 与 `etgm_native/etgm_steamnet_bridge.dll` + `.build.txt`。
  - 压缩时**直接以 `stage/` 内文件为 zip 根目录**（不得多套外层目录，路径用正斜杠）。

### 2. 同步公开 GitHub 仓库（`ouya-1/etg-multiplayer-mod`）
本地同步仓库位于 `C:\workbase\github-migration-etg-mod\repo`（`origin` 为本地 Gitea `http://192.168.5.4:51873/admin/etg-multiplayer-mod.git`，`github` 为公开 GitHub 仓库；两边 API 令牌均保存在本地 `git credential store`，**操作过程中严禁打印令牌**）。自动对比 `origin` 与 `github` 的最新提交和 Release 标签，严格按以下 5 步执行：
1. **干净合并代码**：`git fetch origin main --tags` 后，将 `origin/main` 合并到公开 `main`（使用 `--no-commit --no-ff`）。**严格剔除所有内部文件**（`docs/current/`、`local/`、`AGENTS.md`、`codegraph.json` 等），严禁提交或推送到 GitHub。
2. **维护公开文档**：保留 GitHub 现有的公开版 `README.md` 与 `README.en.md`（不要被 Gitea 版 `README.md` 覆盖），将其中的最新版本号与 Release 下载链接更新为本次同步的最新版本（若存在旧版本的临时 Bug 回退警告且新版已恢复稳定，一并清理），并在 `CHANGELOG.md` 顶部补充本次版本的大白话更新摘要。
3. **推送代码与同步 Release**：将 `main` 及所有新增 Tag 推送到 `github`。通过 Gitea API 拉取 GitHub 尚缺的新版本 Release 说明与附件，脱敏替换所有内网地址（`192.168.5.4:51873`）后，在 GitHub 创建对应 Release 并上传全部附件（含 Thunderstore `.zip`）。
4. **增量同步 Issues / PRs（如有新增）**：检查 Gitea 上晚于 GitHub 已迁移最新编号的已关闭 Issue 与已合并 PR，脱敏后按原有 `gitea-migrated` / `pr-archive` / `pr-merged` 标签及折叠评论格式增量补传到 GitHub。
5. **完成后汇报**：列出推送后的提交哈希、GitHub Release 链接、已上传附件清单以及新增同步的 Issue/PR 数量。

### 3. 同步上传 Thunderstore（Enter the Gungeon，自动 API 上传）
- **凭据位置（严禁入库、严禁打印）**：本机服务账号 Token 存于仓库外纯文本文件 `C:\Users\admin\.thunderstore-token`（仅当前用户可读写的 ACL 权限，格式为纯 Token 文本，不带引号与 `Bearer ` 前缀；如需轮换，在 Thunderstore 团队 `ouya_1` → **Service Accounts** 重新生成覆盖即可）。
- **上传前检查**：确认 `ouya_1-EtgMultiplayerMod-<Version>.zip` 版本号严格高于线上最新版、压缩包根目录直接含 `manifest.json`/`icon.png`/`README.md`/`CHANGELOG.md`/`plugins/` 且路径为正斜杠；**严禁把内部 Gitea 中文 `README.md`（或任何含 `192.168.5.4` 局域网链接的内容）覆盖进 `thunderstore\stage\README.md`**，`stage\README.md` 必须保持公开英文版（使用 `https://github.com/ouya-1/etg-multiplayer-mod/...` 绝对链接），仅更新版本号与兼容区间。
- **Python 4 步自动上传（无需 `tcli` / `.NET SDK`，`Authorization: Bearer <token>`）**：
  1. `POST https://thunderstore.io/api/experimental/usermedia/initiate-upload/`：提交 `{"filename": "ouya_1-EtgMultiplayerMod-<Version>.zip", "file_size_bytes": <字节数>}`，取回 `user_media.uuid` 与 `upload_urls[]`。
  2. 对 `upload_urls[]` 每片按 `offset` / `length` 执行 `PUT <url>`，从响应头收集 `ETag`（注意 `finish-upload` 字段必须用大驼峰 `{"PartNumber": <part_number>, "ETag": <etag>}`）。
  3. `POST https://thunderstore.io/api/experimental/usermedia/<uuid>/finish-upload/`：提交 `{"parts": [...]}`，确认返回 `status == "upload_complete"`。
  4. `POST https://thunderstore.io/api/experimental/submission/submit/`：提交 `{"author_name": "ouya_1", "communities": ["enter-the-gungeon"], "community_categories": {"enter-the-gungeon": ["mods", "misc", "ai-generated"]}, "has_nsfw_content": false, "upload_uuid": "<uuid>"}`（注意分类必须写在 `community_categories` 字典内，不要用全局旧字段 `categories`）。
- **上传后复核**：查询 `GET https://thunderstore.io/api/experimental/package/ouya_1/EtgMultiplayerMod/<Version>/`，确认 `is_active == true` 且主页 `https://thunderstore.io/c/enter-the-gungeon/p/ouya_1/EtgMultiplayerMod/` 正常。

## 2027-01-02 v0.421.7正式发行

- 合入 #3912 / PR #3913（修复联机加载时矛盾随机起始被动漏领），兼容代保持 **421 / wire255**：仅在原版 `AcquirePassiveItemPrefabDirectly` 发放本机矛盾起始被动的调用内放行 `EquipmentPickupPrefix`，避免客机加载收包短暂停顿超 2 秒时误拦唯一一次发放，正常拾取、其他角色及重连/枪魂/检查点恢复保持不变。与 `v0.421.0`～`v0.421.6` 底层互通，**不与 `v0.420.0` 及更早版本互通**，tag `v0.421.7` 固定 `4435c524f94ff0a0283bc1aa4531f63fb7eab35f`。[发布说明（大白话版）](RELEASE-v0.421.7.md)。

- Gitea Release `id=136`、GitHub Release `id=507671724`（脱敏提交 `82205cc67`，增量同步 Issue #3912 → GitHub #3323）、Thunderstore `ouya_1-EtgMultiplayerMod-0.421.7`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 74,858 字符）三平台同步完成。

## 2027-01-02 v0.421.6正式发行

- 合入 #3910 / PR #3911（联机大厅首页与导航改版），兼容代保持 **421 / wire255**：打开多人联机默认进入「联机首页」，顶部页签顺排为「联机首页 / 公开房间 / 好友房间」且按需查询在线目录；左侧一步直达「局域网加入 / 房间号」、「快速建房」和「自定义建房」，右侧常驻「继续上一局」卡片按当前存档槽自动启用房主继续与队员重连，并修正地址加入与自定义建房的返回路径及粘贴提示。与 `v0.421.0`～`v0.421.5` 底层互通，**不与 `v0.420.0` 及更早版本互通**，tag `v0.421.6` 固定 `0f134e00a5f13eb56d4262c8fffc7e3a9dce789d`。[发布说明（大白话版）](RELEASE-v0.421.6.md)。

- Gitea Release `id=135`、GitHub Release `id=507446643`（脱敏提交 `1e012ff1a`，增量同步 Issue #3910 → GitHub #3322）、Thunderstore `ouya_1-EtgMultiplayerMod-0.421.6`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 74,655 字符）三平台同步完成。

## 2027-01-02 v0.421.5正式发行

- 集中合入 #3888 调查下的 10 项实机反馈功能与修复（PR #3899、#3901–#3909），兼容代保持 **421 / wire255**：新增房主在建房页与局内 F9 逐人踢出队友，优化 U 键队友装备面板图集缓存与远端枪械默认图解析，修复主机倒地后击败黄金枪龙无法清场/传送、队友小地图传入电钻临时战斗房、隐藏房宝箱预制体与锁状态不同步、悲伤拼图盒开盒枪械奖励消失、温彻斯特打靶个人箱普通钥匙消失、便携桌子客机 4 张上限与破坏回放、客机三叉戟减速圆圈首包误丢，并补充悲伤拼图盒召怪与 Boss 致死命中追踪日志。与 `v0.421.0`～`v0.421.4` 底层互通，**不与 `v0.420.0` 及更早版本互通**，tag `v0.421.5` 固定 `df632a3c43a7d051e5e6b1ac0b734ecbf824ca24`。[发布说明（大白话版）](RELEASE-v0.421.5.md)。

- Gitea Release `id=134`、GitHub Release `id=507357121`（脱敏提交 `3c0e839dd`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.421.5`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 74,218 字符）三平台同步完成。

## 2027-01-01 v0.421.4正式发行

- 精准修复 2 项联机房间与掉落交互问题（提交 `f7f8a563f`），兼容代保持 **421 / wire255**：在 `EtgMultiplayerCurrencyClaims.ShowPublishedPickup` 补齐 `unassignedInteractableObjects` 与所在房间/相邻已开启密室的交互登记恢复共享掉落物拾取提示；在 `EtgMultiplayerRooms` 中以 `EnterRemoteEntry` / `LeaveRemoteEntry` 包裹 `TickRemoteRoomEvents` 并在 `ClientRoomMutationGuard` 对房主侧 `SealRoom` 委托 `RemoteEntrySealGuard` 延后/拦截非本机进房引发的误封门。与 `v0.421.0`～`v0.421.3` 底层互通，**不与 `v0.420.0` 及更早版本互通**，tag `v0.421.4` 固定 `b24cf6e30c48a0db79b2594fba8feb7b2d168125`。[发布说明（大白话版）](RELEASE-v0.421.4.md)。

- Gitea Release `id=131`、GitHub Release `id=506586754`（脱敏提交 `3c0a08e20`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.421.4`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 76,023 字符）三平台同步完成。

## 2027-01-01 v0.421.3正式发行

- 将「队友装备与协同」面板改为独立快捷键随时呼出（默认 `U` 键，提交 `d7ad04881`），兼容代保持 **421 / wire255**：新增可配置键位 `UI/TeamEquipmentKey` 并接入 `EtgMultiplayerKeyOptions` 原生改键与冲突检测；通过 `TickTeamEquipmentOverlay` 在局内随时开关面板并自动锁定角色移动/射击及 NPC 对话防止误触，移除 `MinimapUIController` 的 Update/Deactivate 钩子并将 Tab 地图顶部按钮改为纯提示条。与 `v0.421.0`～`v0.421.2` 底层互通，**不与 `v0.420.0` 及更早版本互通**，tag `v0.421.3` 固定 `adb491352241ef78284ec58552ac6d5cc657cd28`。[发布说明（大白话版）](RELEASE-v0.421.3.md)。

- Gitea Release `id=130`、GitHub Release `id=506437827`（脱敏提交 `0259e40d3`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.421.3`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 75,782 字符）三平台同步完成。

## 2027-01-01 v0.421.2正式发行

- 新增 Tab 全屏地图「队友装备与协同」总览面板及跨队友协同提示（提交 `281eac507`），兼容代保持 **421 / wire255**：新增无 Unity 依赖的 `TeamEquipmentSynergyCore` 负责只读装备解析、可交换协同匹配（含巫妖眼弹与不可丢弃方向判断）及地面掉落队友匹配；新增 `EtgMultiplayerMinimapTeamEquipment` 在全屏地图顶部提供切换按钮、枪/主/被分组面板、蓝点配对高亮、缓存悬停提示与底层地图输入隔离，并同步接入小地图装备栏悬浮卡与地面掉落物信息面板。与 `v0.421.0`、`v0.421.1` 底层互通，**不与 `v0.420.0` 及更早版本互通**，tag `v0.421.2` 固定 `fc5422190bb3b76678cf1e08064c6314bc67d29c`。[发布说明（大白话版）](RELEASE-v0.421.2.md)。

- Gitea Release `id=129`、GitHub Release `id=506419003`（脱敏提交 `4bd771ac7`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.421.2`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 75,524 字符）三平台同步完成。

## 2026-12-31 v0.421.1正式发行

- 房间浏览器新增「房主模组列表」与差异对比弹窗（Phase 1，提交 `507d844f5`），兼容代保持 **421 / wire255**：新增 `SteamModManifest` 与 `EtgMultiplayerLocalModInventory` 自动扫描并分片上报房主第三方模组清单至 Steam Lobby 元数据；在 `EtgMultiplayerBrowserUi` / `EtgMultiplayerMenu` 新增房间详情模组摘要与「查看 Mod 列表」分页弹窗，支持 `[缺失]`/`[版本不符]`/`[已匹配]`/`[本机多出]` 差异对比、单项复制、一键复制缺失清单及 Thunderstore 页面直达。与 `v0.421.0` 底层互通（旧版房主自动提示未上报模组列表），**不与 `v0.420.0` 及更早版本互通**，tag `v0.421.1` 固定 `09769632d29a5a5a063c46fc079915188377b521`。[发布说明（大白话版）](RELEASE-v0.421.1.md)。

- Gitea Release `id=128`、GitHub Release `id=505419810`（脱敏提交 `6e193156d`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.421.1`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 75,834 字符）三平台同步完成。

## 2026-12-31 v0.421.0正式发行

- 精准修复 5 项来自 `v0.420.0` 实机反馈的联机问题并升级兼容代至 **421 / wire255**（提交 `c80842fa5`）：在 `EtgMultiplayerPickups` 清除隐藏远程掉落副本的 `pendingGroundAlignment` 防止资源鼠偷取逻辑长期跳过；在 `EtgMultiplayerMasteryActiveItemHooks` / `EtgMultiplayerDecoySync` 新增 `ShopSetCapableOfBeingStolenFromPrefix` 并扩展局部键隔离防止商店偷窃权限串扰；在 `EtgMultiplayerMasteryTrapAndReplayHooks` / `EtgMultiplayerRoomDamageControlSummons` 新增 `TryReplayRadialSlowVisualTrapPrefix` 补齐客机三叉戟/范围减速圈地面特效；在 `EtgMultiplayerEnemyStatus` / `EtgMultiplayerEnemyStatusWire` 于 `EliteKindOffset` 新增 `FearVfxFlag = 0x80` 同步 JK-47 敌人恐惧特效；在 `EtgMultiplayerProjectileReflection*` 优化阿古尼姆多段弹反状态连续性。**不与 `v0.420.0` 及更早版本互通**，tag `v0.421.0` 固定 `fad9df11a7fd7b4e0b3fb2a4c72d35869fe8edee`。[发布说明（大白话版）](RELEASE-v0.421.0.md)。

- Gitea Release `id=127`、GitHub Release `id=505360836`（脱敏提交 `5863a7888`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.421.0`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 75,592 字符）三平台同步完成。

## 2026-12-31 v0.420.0正式发行

- 精准修复 5 项联机实机问题并升级兼容代至 **420 / wire255**（提交 `11ef1827b`）：在 `EtgMultiplayerShadowPlayer` 新增兼容模式无实体枪械时的 JK-47 换弹恐惧兜底逻辑；在 `EtgMultiplayerProjectileReflectionNative` / `EtgMultiplayerProjectileReflectionCallers` 清除新一轮房主原生弹反的旧归属并同步刷新 `Owner`/`Shooter`/碰撞掩码修复阿古尼姆多次弹反异常；在 `EtgMultiplayerGunGoopIntent` 支持 `GoopDefinitionModificationSynergyProcessor` 液体改写与可点燃协同同步；在 `EtgMultiplayerRatBossRooms` / `EtgMultiplayerRatBossRoomsWire` 新增 `FlagPhaseTwoEntered (16)` 在房主进入老鼠二阶段（或倒地）前锁定客机落坑并在进入后自动拉客机进房；在 `EtgMultiplayerDrillRooms` / `EtgMultiplayerBossRewardChest` 新增钻头中断恢复解锁逻辑并固定 Boss 奖励宝箱环境 ID。**不与 `v0.419.8` 及更早版本互通**，tag `v0.420.0` 固定 `04b92ff0d03ed5ff8508ca8f99724e5866cf5616`。[发布说明（大白话版）](RELEASE-v0.420.0.md)。

- Gitea Release `id=125`、GitHub Release `id=504843495`（脱敏提交 `1f48c3d20`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.420.0`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 75,800 字符）三平台同步完成。

## 2026-12-30 v0.419.8正式发行

- 精准修复 1 项严重战斗问题（提交 `d237aaf58`）：在 `EtgMultiplayerCombat` 与 `EtgMultiplayerProjectileReflectionNative` 为影子玩家归属的弹反命中清洗缺失的 `SecondaryPlayer` 攻击来源（`secondaryplayer` / `Player ID 1` → `remoteplayer`），避免 `HealthHaver.ApplyDamageDirectional` 在线上联机无本地二号玩家时抛空引用异常导致敌人与子弹永久卡死。兼容代保持 **419 / wire255**（与 `v0.419.0`～`v0.419.7` 底层互通，建议全员升级），tag `v0.419.8` 固定 `6b140d9e7e7f4c016c0cd5a48044964030724b48`。[发布说明（大白话版）](RELEASE-v0.419.8.md)。

- Gitea Release `id=124`、GitHub Release `id=504166585`（脱敏提交 `652755b08`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.419.8`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 75,328 字符）三平台同步完成。

## 2026-12-30 v0.419.7正式发行

- 精准修复 2 项联机实机问题（提交 `01038caf5`）：在 `EtgMultiplayerItemSustainedTxns` 等待客机丢出的地雷/炸弹完整落地停稳后再向房主同步准确落点并补齐 `TIMED` 地雷本地视觉超时（切层/断开自动清理），在 `EtgMultiplayerPickups` 为隐藏中的客机掉落物副本设置 `PreventAbsorption`/`PreventFallingInPits` 并关闭 `DebrisObject` 更新防止水面或深坑房间（如蛇女 Boss 房）误销毁。兼容代保持 **419 / wire255**（与 `v0.419.0`～`v0.419.6` 底层互通，建议全员升级），tag `v0.419.7` 固定 `feac97d3e20d84dae1e3cf3d1265f277edf89689`。[发布说明（大白话版）](RELEASE-v0.419.7.md)。

- Gitea Release `id=121`、GitHub Release `id=503962087`（脱敏提交 `6f86c9bd0`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.419.7`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 75,204 字符）三平台同步完成。

## 2026-12-30 v0.419.6正式发行

- 精准修复 5 项联机实机问题（提交 `76c12bc88`）：提高客机液体捕获优先级并补齐光束末端铺液与冰冻协同同步（`EtgMultiplayerGunGoopIntent`）、Boss 静默开场结束后完整恢复本体及子部件受击碰撞与在场状态修复老鼠二阶段穿模（`EtgMultiplayerBossSilentIntro`）、为钻头挑战宝箱加入安全兜底并将子协程托管至当前地牢层防卡死（`EtgMultiplayerDrillParticipants`）、为客机飞刀护盾补齐敌方弹幕碰撞并忽略友方无害子弹（`EtgMultiplayerKnifeDamage`），以及阻止魅惑号角单独偷窃状态被误广播为全队共享偷窃（`EtgMultiplayerMasteryActiveItemHooks` / `EtgMultiplayerRoomDamageControlSummons`）。兼容代保持 **419 / wire255**（与 `v0.419.0`～`v0.419.5` 底层互通，建议全员升级），tag `v0.419.6` 固定 `942806661eaa7417e02ddb78a1377f81ef4bce20`。[发布说明（大白话版）](RELEASE-v0.419.6.md)。

- Gitea Release `id=120`、GitHub Release `id=503835855`（脱敏提交 `b7e15f172`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.419.6`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 74,993 字符）三平台同步完成。

## 2026-12-30 v0.419.5正式发行

- 新增裂隙大厅开局前文字聊天并精准修复 2 项实机战斗问题（提交 `60ca9d82f`）：复用 `CoopSignalKind.Chat` 在裂隙大厅支持房主/已连线客机打字聊天与大厅昵称/气泡显示、修复客机弹反快照捕获失败时子弹未恢复且优先采用 `remotePlayers` 实时位置，以及限定锻造厂枪龙房空气墙边界仅作用于枪龙房内玩家。兼容代保持 **419 / wire255**（与 `v0.419.0`～`v0.419.4` 底层互通，建议全员升级），tag `v0.419.5` 固定 `a4b417d99e027699b318547e300a34cc29556f55`。[发布说明（大白话版）](RELEASE-v0.419.5.md)。

- Gitea Release `id=119`、GitHub Release `id=503683637`（脱敏提交 `99d9406ee`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.419.5`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 74,612 字符）三平台同步完成。

## 2026-12-29 v0.419.4正式发行

- 精准修复 4 项联机实机问题（提交 `060886ad0` + `19aeea00b`）：在独立掉落与宝箱透视中为 D 级棕箱开出的 `FinishedGun` 覆写品质为 D 级避免向客机泄露 S 级池、新增 `HostDecoyAttractEnemiesPostfix` 将锁定远程队友的敌人仇恨拉向诱饵、在 `GunGoopIntent` 中补齐带冰冻协同的光束液体结冰同步，以及保留客机地雷视觉模型并按引爆/超时/换层自动清理（另补少量掉落与阿古尼姆弹反诊断日志）。兼容代保持 **419 / wire255**（与 `v0.419.0`～`v0.419.3` 底层互通，建议全员升级），tag `v0.419.4` 固定 `469a54eb14aeb6190845415952dcdc3ac20f4c24`。[发布说明（大白话版）](RELEASE-v0.419.4.md)。

- Gitea Release `id=118`、GitHub Release `id=502549898`（脱敏提交 `0c3f14158`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.419.4`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 73,472 字符）三平台同步完成。

## 2026-12-29 v0.419.3正式发行

- 精准修复 3 项联机实机问题（提交 `bbedd54ff`）：补齐 `ScareEnemiesModifier.Update` 钩子让远程影子玩家持 JK-47 换弹时房主按同步换弹态触发恐惧且不顶掉其他玩家的逃跑状态、在 `GenerationAuthority` / `LayoutBarrier` 同步 `QueryEncounterableDifferentiator` / `QueryRoomDifferentiator` / `QueryFlowDifferentiator` 保证房主客机楼层神龛与房间一致，以及新增 `TryLocalReflectionParticipant` 修正客机阿古尼姆挥剑弹反时的本地身份；同时在 Thunderstore 元数据与说明补充 `coop (co-op)` 搜索词。兼容代保持 **419 / wire255**（与 `v0.419.0`～`v0.419.2` 底层互通，建议全员升级），tag `v0.419.3` 固定 `0742f8af063c3d0bd18fedf9a04015747a3513b4`。[发布说明（大白话版）](RELEASE-v0.419.3.md)。

- Gitea Release `id=117`、GitHub Release `id=502280896`（脱敏提交 `182e32e13`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.419.3`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 72,156 字符）三平台同步完成。

## 2026-12-28 v0.419.2正式发行

- 精准修复 4 项联机实机问题（提交 `e19fdedae`）：保留 `SpawnProjModifier.spawnProjecitlesOnDieInAir` 有限射程修复 BSG 全屏爆炸、房主无限钥匙核验放行协同变身态 AKEY-47（ID 726）、修正 `HandleHeroSwordSlash` 挥砍编号并即时发包且将 Tier-0 弹反呈现延迟降至 8～18ms，以及通过 `BossChildren` 同步镜像 `GunonIntroDoer` 红斗篷图层。兼容代保持 **419 / wire255**（与 `v0.419.0`/`v0.419.1` 底层互通，建议全员升级），tag `v0.419.2` 固定 `7a16448b4df19b10d073d1ce4510bbd5268a07ee`。[发布说明（大白话版）](RELEASE-v0.419.2.md)。

- Gitea Release `id=106`（asset `265`/`266`/`267`）、GitHub Release `id=500970055`（asset `958866919`/`958867113`/`958867894`，脱敏提交 `5d85e958d`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.419.2`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 75,073 字符）三平台同步完成。

## 2026-12-28 v0.419.1正式发行

- 精准修复 3 项联机实机问题（提交 `1f8023286`）：客机宝箱透视预览核对实时远端位置避免误拒、客机普通商店买完钥匙立刻传送时结合 8 秒内传送前商店位置放行共享钥匙入账，以及普通商店/铁匠铺附属货架按固定坐标顺序收集。兼容代保持 **419 / wire255**（与 `v0.419.0` 底层互通，建议全员升级），tag `v0.419.1` 固定 `3c4340ec47a98b6e053f306f27a50a1effa0df90`。[发布说明（大白话版）](RELEASE-v0.419.1.md)。

- Gitea Release `id=104`（asset `261`/`262`/`263`）、GitHub Release `id=500420362`（asset `956545949`/`956546100`/`956546234`，脱敏提交 `2346f180a`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.419.1`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 73,831 字符）三平台同步完成。

## 2026-12-28 v0.419.0正式发行

- 新增**全屏小地图点击队友头像直接传送**（悬停/手柄准星白色高亮描边、就近命中、脱战免费无冷却及战斗/封锁房/矿车/倒地自动拦截）与**局内/小地图底部提示栏补全**（加入 `T` 发消息与小地图点队友头像传送提示并放宽显示宽度）。兼容代升级至 **419 / wire255**（不再与 `v0.418.0` 及更早版本互通），tag `v0.419.0` 固定 `c696acea73ef52c1fa3e8bb60d580f74bb7f343e`。[发布说明（大白话版）](RELEASE-v0.419.0.md)。

- Gitea Release `id=92`（asset `237`/`238`/`239`）、GitHub Release `id=499830358`（asset `953576839`/`953576997`/`953577206`，脱敏提交 `ca2f610bb`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.419.0`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 76,065 字符）三平台同步完成。

## 2026-12-27 v0.418.0正式发行

- 新增**局内联机文字聊天、角色头顶气泡与跨层聊天记录流**（默认 `T` 键聊天、信号轮盘顺移 `Y` 键，支持联机按键改键与冲突检测、打字期输入锁隔离及暂停/切层/重连自动收起）。兼容代升级至 **418 / wire255**（不再与 `v0.417.x` 及更早版本互通），tag `v0.418.0` 固定 `bff364eeb35447f3e047a37a3466fc82f7cfe6cc`。[发布说明（大白话版）](RELEASE-v0.418.0.md)。

- Gitea Release `id=91`（asset `234`/`235`/`236`）、GitHub Release `id=499806327`（asset `953461624`/`953461834`/`953461956`，脱敏提交 `a2360797`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.418.0`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 75,355 字符）三平台同步完成。

## 2026-12-27 v0.417.2正式发行

- 覆盖自 `v0.417.1` 以来合入主线的全部 **近 90 项深度修复**（`#3701`–`#3885`，232 个提交）：涵盖宝箱开箱/近邻歧义/私有箱隔离/引信点燃熄灭与拟态怪变身全链路、敌人血量重建/待定表满表过期清理/死亡碎片与枪龙骨屑/双巫妖/Fuselier/杀戮石柱特效、弹丸机关/喷火管/火盆/矿车/密室开关/交互门/挤压门/隐形桥加固、建房期间全入口防误触与 Steam 建房失败提示、大厅悬停昵称与复制提示撤销，以及 UDP 端口/地址防呆与自动开房清理。兼容代保持 **417 / wire255**（与 `v0.417.0`/`v0.417.1` 底层互通，建议全员升级），tag `v0.417.2` 固定 `f6254c895903c973a9522fb74a8907142a18bf6b`。[发布说明（大白话版）](RELEASE-v0.417.2.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`EtgMultiplayerMod.dll` = `9,006,592` B，SHA256 `7EF236277260939D86B0444AD3DFF8FE16CEB80BA5053835F40BB53B00BDA367`；Harmony 静态校验 1,619 补丁点 / 2,710 补丁对 / 19,437 成员引用 0 错 0 警告；Core 离线套件 11/11 全通；`Build` 470 项、本地 `Verify` 462 项、下载回读 `Verify` 462 项均通过。
- Gitea Release `id=90`（asset `231`/`232`/`233`）、GitHub Release `id=499692129`（asset `952925699`/`952925870`/`952926065`，脱敏提交 `4a50b4ff`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.417.2`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 77,506 字符）三平台同步完成。

## 2026-12-26 v0.417.1正式发行

- 覆盖自 `v0.417.0` 以来合入主线的全部 **80 余项边界深度修复**（`#3516`–`#3700`，212 个提交）：涵盖战斗/敌人形态与超时清理/枪巫双巫妖星空材质、道具/武器音效/双持副手蓄力/空响护符/逃生绳/地面液体离滩、全地牢机关精确目标路由与休眠查找、小地图与结算页/大厅昵称与挑战入口，以及客机下行静默防误断连、UDP 直连地址解析与大厅复制提示全场景修复。兼容代保持 **417 / wire255**（与 `v0.417.0` 底层互通，建议全员升级），tag `v0.417.1` 固定 `29e7a4f4c14fdda554befa60868b1ccaa9002286`。[发布说明（大白话版）](RELEASE-v0.417.1.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`EtgMultiplayerMod.dll` = `9,002,496` B，SHA256 `1082AF81827B25A49415B29259E9611D8D46DD49D060566818777D5CC927C771`；Harmony 静态校验 1,619 补丁点 / 2,710 补丁对 / 19,426 成员引用 0 错 0 警告；Core 离线套件 11/11 全通；`Build` 470 项、本地 `Verify` 462 项、下载回读 `Verify` 462 项均通过。
- Gitea Release `id=85`（asset `228`/`229`/`230`）、GitHub Release `id=498813663`（asset `948402319`/`948402457`/`948402590`，脱敏提交 `42ec7f45`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.417.1`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 77,980 字符）三平台同步完成。

## 2026-12-26 v0.417.0正式发行

- 覆盖自 `v0.416.0` 以来合入主线的全部 **6 项双人实机深度修复**（PR `#3515`，关闭 `#3509`–`#3514`）：客机连续打过去关抢在切层清场前锁存原装备快照、宝箱透视随从改走 `0x7D`/`0x85` subtype 26 向房主查询个人专属首件预览奖励、海绵清液由房主按 0.15s 节奏权威执行并消除客机刷屏请求、未同步大型可破坏物受击防编号/队列爆炸且同步后补结伤害方向、金币吸引与房主距离核验统一对齐碰撞体中心，以及 UDP 收包复用 IPv4 端点模板消除每包堆分配。兼容代升级至 **417 / wire255**（**不再与 `v0.416.0` 及更早版本互通**），tag `v0.417.0` 固定 `bfccafad4d375562f734c9ef269ea10c230fec38`。[发布说明（大白话版）](RELEASE-v0.417.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`EtgMultiplayerMod.dll` = `8,991,232` B，SHA256 `8A167950C896C5FA06FAC6502067D99D316652FA6B8941CF528E32D75B284D40`；Harmony 静态校验 1,617 补丁点 / 2,708 补丁对 / 19,387 成员引用 0 错 0 警告；Core 离线套件 11/11 全通；`Build` 470 项、本地 `Verify` 462 项、下载回读 `Verify` 462 项均通过。
- Gitea Release `id=84`（asset `225`/`226`/`227`）、GitHub Release `id=498285536`（asset `945794291`/`945794374`/`945794530`，脱敏提交 `f54ca9d8`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.417.0`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 为 72,601 字符）三平台同步完成。

## 2026-12-26 v0.416.0正式发行

- 覆盖自 `v0.414.0` 以来合入主线的全部 **23 项核心修复与改进**：涵盖六项实机 P0/P1 返修（`#3422` 后续：电钻分房碰撞图、个人币落坑保归属寿命、环境请求风暴治理、诱饵权威实体同步、普通门与跨房水桶、续局随从楼层就绪）、八项最新实机与道具修复（`#3494`–`#3508`：下水道协同箱型、拳赛鼠钥匙余额提示、旧骑士药瓶转交与重连恢复/鼠袋/折叠桌、热加入池过滤、Steam 浏览器统一期限、切语言保自定义掉落文案、死亡附属物校验）、两波冷区盲区深度修复（`#3480`–`#3482`、`#3487`–`#3489`：恢复期结算与通关画面、神龛交易与补片、完整浮点诅咒、抓手怪与救援保护区、矿车全面修复、大地图传送与底栏拖拽、敌人快照调频与死亡前末帧提交）、第 9～10 批第三方 Mod 兼容收官（`#3475`–`#3479`，累计 374 包）以及热路径减负（`#3483`–`#3486`、`#3493`）。兼容代升级至 **416 / wire255**（**不再与 `v0.415.0`、`v0.414.0` 及更早版本互通**），tag `v0.416.0` 固定 `9cdebeffd1285b5dbf81e58978fa58f76904f3e5`。[发布说明（大白话版）](RELEASE-v0.416.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`EtgMultiplayerMod.dll` = `8,986,624` B，SHA256 `964A131B719D3CCBE5A59395224018A3221ADCE57E99C200F30AE58A37DFDD00`；Harmony 静态校验 1,616 补丁点 / 2,707 补丁对 / 19,380 成员引用 0 错 0 警告；Core 离线套件 11/11 全通；`Build` 470 项、本地 `Verify` 462 项、下载回读 `Verify` 462 项均通过。
- Gitea Release `id=83`（asset `221`/`222`/`224`）、GitHub Release `id=498223310`（asset `945462062`/`945462391`/`945467816`，脱敏提交 `dff53c5a`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.416.0`（`is_active=true`；Thunderstore 包内 `CHANGELOG.md` 已按版本边界裁剪至 79,575 字符以满足平台 100,000 字符上限）三平台同步完成。

## 2026-12-24 v0.414.0正式发行

- 覆盖自 `v0.413.0` 以来合入主线的两波原版机制与多人结算修复（`#3470` + `#3472`，共 **18 项**：D2/D3/C3/C4/C2/L2/L1/L3/L4/C1/C5/A2/R1/R2/A1/D1/S1/S2）：涵盖四大 Boss 静默开场收尾、连续过去关按实例恢复防重复首拾、异教徒决斗同批互射、光束逐目标命中租约、变形实伤与异名二变、溢伤分账与旁观单次回调、装瓶唯一来源退休与钥匙瓶跨席/恢复重绑、随从挖掘主机核验、8 格抓钩买钥匙入共享池、客机开箱归属、清场来源房与参战席冷却锁、八类临时增伤排除及白金子弹逐实例重建与丢弃清理。兼容代升级至 **414 / wire255**（**不再与 `v0.413.0` 及更早版本互通**），tag `v0.414.0` 固定 `c6d279bd035bc1af1672abca94a6649030a45684`。[发布说明（大白话版）](RELEASE-v0.414.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`EtgMultiplayerMod.dll` = `8,936,448` B，SHA256 `8941BE7C72A04B0E049B4C9524328BA1EC62221B747533DF7AF5755AB3DC1321`；Harmony 静态校验 1,603 补丁点 / 2,691 补丁对 / 19,247 成员引用 0 错 0 警告；Core 离线套件 11/11 全通；`Build` 470 项、本地 `Verify` 462 项、下载回读 `Verify` 462 项均通过。
- Gitea Release `id=82`（asset `218`/`219`/`220`）、GitHub Release `id=496332529`（asset `935445133`/`935445312`/`935445563`，脱敏提交 `c532311e`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.414.0`（`is_active=true`）三平台同步完成。

## 2026-12-24 v0.413.0正式发行

- 覆盖自 `v0.412.1` 以来合入主线的全部 **18 项核心修复与兼容性加固**（`#3422` 玩家实机反馈 9 项 + `#3418` 第 5～8 批累计 120 个热门第三方 Mod 审计 9 项：`#3464`–`#3469`、`#3471`、`#3473`、`#3474`）：多波增援房与枪王挑战统一增援判定、资源鼠一转二机甲静默开场与防坠坑落点、高级枪龙 20 字节滚石身份、旧盾徽祭坛终态广播、刚落地个人掉落防鼠偷/宝箱怪走廊追击/近边界水桶续踢、宝箱怪牙齿项链普通 Boss 底座生效、魔方盒实例诅咒同步与恢复、续局钱包进度基线防重复发币、重连重试计数重置与 UDP 诊断日志，以及重连监听器清理、主动槽保护、启动冲突提示、拾取描边保留、同伴键校验与 32 槽换出、真破确认与卖货坑终态同步。兼容代升级至 **413 / wire255**（**不再与 `v0.412.x` 及更早版本互通**），tag `v0.413.0` 固定 `dd91963f73ccd7c999b47612441fb4197b43d65c`。[发布说明（大白话版）](RELEASE-v0.413.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`EtgMultiplayerMod.dll` = `8,908,288` B，SHA256 `E5351EB143850C21DA238B4C65E4804A7925452F56C49AA9FDEF0F592F0AA412`；Harmony 静态校验 1,586 补丁点 / 2,670 补丁对 / 19,160 成员引用 0 错 0 警告；Core 离线套件 11/11 全通；`Build` 470 项、本地 `Verify` 462 项、下载回读 `Verify` 462 项均通过。
- Gitea Release `id=81`（asset `215`/`216`/`217`）、GitHub Release `id=496303242`（asset `935320831`/`935321096`/`935321208`，脱敏提交 `6573364d`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.413.0`（`is_active=true`）三平台同步完成。

## 2026-12-24 v0.412.1正式发行

- 覆盖自 `v0.412.0` 以来合入主线的全部 **26 项核心修复与改进**（UDP 域名直连、Steam 离房重入与满编保座、大厅自定义滑块/微调按钮、F 键冲突误报消除、哀悼之星客机蓄力、异教徒决斗空响防异常、黄色膛室延迟/增援隔离、小狗与清房被动掉落、幼龙直授与兜底图文、枪王挑战等待真实清场、矿车连射变道、翻桌归属、超期陷阱丢弃、二层捷径退场保存与坠落切层、弹药巨蛇死亡动画/加农巴尔罗格烟雾/完整单片光束/弱网死亡流、六类队友挂件按楼层维护及燃烧粒子零分配、以及四批共 99 个第三方 Mod 兼容加固）。兼容代保持 **412 / wire255**（底层与 `v0.412.0` 互通，强烈建议全队统一升级至 `v0.412.1`），tag `v0.412.1` 固定 `3a7a17400b7b77e3450eff95e7c9b3b363c633d0`。[发布说明（大白话版）](RELEASE-v0.412.1.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`EtgMultiplayerMod.dll` = `8,903,168` B，SHA256 `5A0F762C6C7341EFE69DAC5AD2F8A149BA271423AEF221B3FCF51A2AD095B707`；Harmony 静态校验 1,587 补丁点 / 2,670 补丁对 / 19,146 成员引用 0 错 0 警告；Core 离线套件 11/11 全通；`Build` 470 项、本地 `Verify` 462 项、下载回读 `Verify` 462 项均通过。
- Gitea Release `id=80`（asset `212`/`213`/`214`）、GitHub Release `id=496077427`（asset `934356778`/`934357274`/`934358194`，脱敏提交 `701ab29e`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.412.1`（`is_active=true`）三平台同步完成。

## 2026-12-23 v0.412.0正式发行

- 覆盖自 `v0.409.2` 以来合入的全部 **554 个提交（51 项逐条大白话改动）**，涵盖 M6 Wave 1/2、全仓渐进重构与 Architecture V2、客机手柄辅助瞄准、分房探索与跨房战斗 R1/R2 缺陷清扫、379 枪视觉/尾迹/光束/蓄力受击特效/Site7 弹体音效闭环、地面液体 2ms 预算让出与 768 重放窗口、天降光柱与 0x79 kind 6 特殊光束 Impact 接管及测试实验室三端升级。兼容代升级至 **412 / wire255**（不再与 `v0.409.x` 及更早版本互通），tag `v0.412.0` 固定 `c0cbebe75937d24db6df658168192e4846cef9c1`。[发布说明（大白话版）](RELEASE-v0.412.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`EtgMultiplayerMod.dll` = `8,865,792` B，SHA256 `B1E987B3D9E851F8132F5E2DA2EC7CFEA953CA45DFC0C05669667A62F6E17C00`；Harmony 静态校验 1,582 补丁点 / 2,666 补丁对 / 18,984 成员引用 0 错 0 警告；`Build` 470 项、本地 `Verify` 462 项、下载回读 `Verify` 462 项均通过。
- Gitea Release `id=79`（asset `209`/`210`/`211`）、GitHub Release `id=494630615`（asset `928195078`/`928195264`/`928195414`，脱敏提交 `af566ac7`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.412.0`（`is_active=true`）三平台同步完成。

## 2026-12-16 v0.409.2正式发行

- 覆盖自 `v0.409.1` 以来合入的 5 类实机联机缺陷修复 + 同类全量加固 + `etg-test-lab` 门禁升级（外星引擎 `#177`/`#742` 与 14 把持续枪口焰武器停火 0 残留与短程弹幕安全回收、子弹蝙蝠四兄弟短循环动画与子动画加固、神光飞镖 `#656`/回旋镖 `#448`/客机追踪选敌过滤未出场增援怪、共享钥匙 `#67`/`#147` 与 `#74` 大金币/Boss 底座拾取音效补齐、小丑面具 `#607` 跨端除零防呆）。兼容代保持 **409 / wire255**，tag `v0.409.2` 固定 `a80d820002393d589eeab56ac7b187e64019cc16`。[发布说明（大白话版）](RELEASE-v0.409.2.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`EtgMultiplayerMod.dll` = `7,903,232` B，SHA256 `F5B71AAB2C2D94E47D03E4639B8A421599513E879E805E1E798FAB240F682BE2`；Harmony 静态校验 424 组补丁 / 17,909 成员引用 0 错 0 警告；无头双端实机 22/22 GREEN；`Build` 470 项、本地 `Verify` 462 项、下载回读 `Verify` 462 项均通过。
- Gitea Release `id=78`（asset `206`/`207`/`208`）、GitHub Release `id=484895287`（asset `890744724`/`890744843`/`890744975`，脱敏提交 `551651d0`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.409.2`（`is_active=true`）三平台同步完成。

## 2026-12-16 v0.409.1正式发行

- 覆盖自 `v0.409.0` 以来合入的全部 30 项改动：`#2419–#2473` 渐进重构、`#2474` 重构实机验证套件 12/12 双端验收、`#2475` `#2410/#2411` 尾项门禁加固与台账同步、`#2476` 远古空响弹（`#499`）豁免 Boss 空响配额、`#2477` 联机大厅双栏重设计与勾选框修复。兼容代保持 **409 / wire255**，tag `v0.409.1` 固定 `662106c0ba68ffcdcba463f6f7c0f1288f5cec67`。[发布说明（大白话版）](RELEASE-v0.409.1.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`EtgMultiplayerMod.dll` = `7,889,920` B，SHA256 `E32AAC93F0619ACB158A7B2ADB279BCD1AB5664C34B344272BBD5136AF23E63F`；Harmony 静态校验 422 组补丁 / 17,887 成员引用 0 错 0 警告；`Build` 470 项、本地 `Verify` 462 项、下载回读 `Verify` 462 项均通过。
- Gitea Release `id=77`（asset `203`/`204`/`205`）、GitHub Release `id=484623314`（asset `889941735`/`889941865`/`889941953`，脱敏提交 `5f2dee92`）、Thunderstore `ouya_1-EtgMultiplayerMod-0.409.1`（`is_active=true`）三平台同步完成。

## 2026-12-16 v0.409.0正式发行

- 覆盖自 `v0.403.0` 以来合入的全部 **联机大厅难度与地牢规则大版本**（PR `#2392` / `#2405`，含难度预设、人数缩放、精英怪、17 场全量 Boss 逐个强化、地狱强制黑化、团队共享钥匙池、困难/地狱 Boss 战单人空响弹上限、`#2173` 大厅挑战模式直选与 17 项对抗审查修复）及 **22 项战斗/武器/同伴/拾取物/机关/Boss 演出/续局同步缺陷修复**（`#2393`～`#2404`、`#2413`～`#2418`、影分身/蜜蜂罐/太空朋友猫头鹰/协同齐射/切枪首枪/卖货坑残留/阿古尼姆非过去守卫/铁钥匙共享/多阶段巫妖解停宽限/运输骡阴影），并完成双端无头实机自动化扫测验收（关闭 `#2409`/`#2410`/`#2411`）。兼容代升级至 **409 / wire255**（不再与 `v0.403.0` 及更早版本互通），tag `v0.409.0` 固定 `8dfff15377236cfdb4073f346c3495eaebf441b5`。[发布说明（大白话版）](RELEASE-v0.409.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\tools\build_and_run.ps1 -BuildOnly` 0 错误（`EtgMultiplayerMod.dll` = `7,883,264` B，SHA256 `42B78B419C9DAB8F8781526688DD2FE069775D06E023D039BD32201ADF4EBDF2`）；`check_harmony_contracts`（422 组补丁 / 17,889 成员引用 0 错 0 警告）、`test_protocol_revision_sync`（9/9）、`test_version_badge`（42/42）、`test_shared_keys`（465 断言 + 3 项地面铁钥匙与混版本拦截）、全部 13 项同步专项离线单测与全套难度离线单测均通过，且已通过双端无头实机自动化测试实验室全量扫测（189/189 普通敌人、37/37 可游玩 Boss、194/194 被动、27/27 主动、10/10 历史协同、商店/神龛/木箱 Mimic/同伴/拾取物）；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=76` 上传 asset 200（`EtG-Multiplayer-v0.409.0.zip`，`3,410,183` B，SHA256 `88E7DEF4FB5F39F91699A975EEDD8AEF5B78BE72B2CD199120F9B38836F050FF`）、asset 201（`EtG-Multiplayer-v0.409.0-full-20261216.zip`，`4,005,957` B，SHA256 `89E172BF6BC6C349009A0603AD80A9731303006A6BED7D5BEC9BF27E68477A7D`）与 asset 202（`ouya_1-EtgMultiplayerMod-0.409.0.zip`，`3,530,610` B，SHA256 `5470C7796221524E9BE191677B2C7C8B10B62AA52CE47443ECA9164513517DE8`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=484253291`，脱敏提交 `41357d21`，三包资产 `888595692` / `888595817` / `888595933`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.409.0`（`is_active=true`）。

## 2026-12-14 v0.403.0正式发行

- 覆盖自 `v0.402.0` 以来合入的全部 **连续 40 轮全仓深度稳定性与流畅度排查修复**（R1–R40，`#2368`～`#2378`）以及 **4 项最新实机联机问题定向修复**（`20261214-1`，`#2386`～`#2389`）。兼容代升级至 **403 / wire255**（不再与 `v0.402.x` 互通），tag `v0.403.0` 固定 `ad05db88f50d181ae34e4e56b998be32edb3782d`。[发布说明（大白话版）](RELEASE-v0.403.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.uild_and_run.ps1 -BuildOnly` 0 错误（`EtgMultiplayerMod.dll` = `7,724,544` B，SHA256 `DE8FF86334A9B9EF8B1A6B0C65030BAEA052F37EBB7B0F4F0F7E46DC61F0E6A0`）；`check_harmony_contracts`（405 组补丁 / 17,539 成员引用 0 错 0 警告）、`test_protocol_revision_sync`（9/9）、`test_version_badge`（42/42）、全部 93 项离线全量回归与 4 项新增实机问题专项离线单测均通过（`未部署、实机未验、未用 WINDOW，N/T 不适用`）；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=75` 上传 asset 197（`EtG-Multiplayer-v0.403.0.zip`，`3,337,858` B，SHA256 `E0CB6D6E618A6D90B5A54BCF0D7296ACEC399FFBD3E428990CB9463A1CA0F09B`）、asset 198（`EtG-Multiplayer-v0.403.0-full-20261214.zip`，`3,933,632` B，SHA256 `487366D63531D35D85D5305FCEC4DA5F959B7F9252F7C8098AEA807EC249BA23`）与 asset 199（`ouya_1-EtgMultiplayerMod-0.403.0.zip`，`3,475,628` B，SHA256 `7CF8FBBA5926356237767B52F6AB44D8BC1F5BAF31C7E2D56EAE8A75D0C657C8`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=481829824`，脱敏提交 `d0a6a7c5`，增量同步 Gitea 已关闭 Issue 15 条至 GitHub `#2008`～`#2022`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.403.0`（`is_active=true`）。

## 2026-12-14 v0.402.0正式发行

- 覆盖自 `v0.401.0` 以来合入的全部 **11 项实机联机核心修复与大规模团战流畅度/内存优化**（`WD-G1` / `WF-4` / `WF-5` / `WF-6` 及 `#2360`～`#2366`）。兼容代升级至 **402 / wire255**（不再与 `v0.401.x` 互通），tag `v0.402.0` 固定 `31a7f1480056b11518e70306712b75b04555be59`。[发布说明（大白话版）](RELEASE-v0.402.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`EtgMultiplayerMod.dll` = `7,613,440` B，SHA256 `9F8222DBE9CA6B364F49E0327CE8CA70B49213A04B53FA99AEE9EB04614DCB13`）；`check_harmony_contracts`（390 组补丁 / 17,205 成员引用 0 错 0 警告）、`test_protocol_revision_sync`（9/9）、`test_version_badge`（42/42）与全套专项离线回归均通过（`未部署、实机未验、未用 WINDOW，N/T 不适用`）；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=74` 上传 asset 194（`EtG-Multiplayer-v0.402.0.zip`，`3,291,204` B，SHA256 `DAC143766B45EACA56A693714AC63FCCBC55B56E318FB803BD73F156EA222788`）、asset 195（`EtG-Multiplayer-v0.402.0-full-20261214.zip`，`3,886,978` B，SHA256 `EAC3EEB5C68AD9BA94170AC9EC540E95F5E00747193D46D6D095335613803DB2`）与 asset 196（`ouya_1-EtgMultiplayerMod-0.402.0.zip`，`3,403,833` B，SHA256 `A840E465A6832A37C2A09EF967B6555F2D2A5A6BDD4023526DBBAD6A16413351`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=480595156`，脱敏提交 `ccb7dc92`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.402.0`（`is_active=true`）。

## 2026-12-13 v0.401.0正式发行

- 覆盖自 `v0.398.0` 以来合入的全部 **27 项实机体验修复、同步能力补齐与大规模团战 GC/带宽优化**（含 `#2359` 老鼠拳赛掉坑奖励/枪龙龙头镜头/休眠传送点、全 Boss 镜头焦点镜像、飞刀护盾与 539 号尸体弹幕、弱网音频 SACK、姿态/命中/残影批处理、直线光束 80B 模型、全仓 4 波封包零分配与 Wave F-1/F-2/F-3 主机热点 0 B 改造）。兼容代升级至 **401 / wire255**（不再与 `v0.398.x` 互通），tag `v0.401.0` 固定 `f1250307b8bcae5e040e2dff21e7edf661438b4c`。[发布说明（大白话版）](RELEASE-v0.401.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`EtgMultiplayerMod.dll` = `7,557,632` B，SHA256 `FE12D7CD6CADD57CDD3744A04A0E88966BE11C4713427D42AB0DD4BBAC40E61F`）；`check_harmony_contracts`（390 组补丁 0 错 0 警告）、`test_protocol_revision_sync`（9/9）、`test_version_badge`（42/42）与全套专项离线回归均通过（`未部署、实机未验、未用 WINDOW，N/T 不适用`）；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=73` 上传 asset 191（`EtG-Multiplayer-v0.401.0.zip`，`3,262,032` B，SHA256 `BDDB83EA648110A7BB189693F1C71E72C3BB12C78AFCA034F89B7FE708255551`）、asset 192（`EtG-Multiplayer-v0.401.0-full-20261213.zip`，`3,857,806` B，SHA256 `25D8ECC769E47EC0D3C94678D06E4395BB3D07E4D666D1F50F7037EC83645987`）与 asset 193（`ouya_1-EtgMultiplayerMod-0.401.0.zip`，`3,393,932` B，SHA256 `8A12D124566BAB8E2692D157C56964D05BBA7A869202B9DEC1006AD71A3BD41D`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=480422280`，脱敏提交 `0f36bd14`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.401.0`（`is_active=true`）。

## 2026-12-12 v0.398.0正式发行

- 覆盖 `20261211-3` 4 人实机联机日志 **4 个 Batch 共 16 项修复（10 项玩家实机问题 + 6 项日志隐藏缺陷）**（Issue #2293/#2294/#2295/#2296）。兼容代升级至 **398 / wire255**（不再与 `v0.397.x` 互通），tag `v0.398.0` 固定 `fcd04dcb574d2d6405f482dd73e6aaadd70ead4a`。[发布说明（大白话版）](RELEASE-v0.398.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`EtgMultiplayerMod.dll` = `7,442,432` B，SHA256 `0003ECCB19D4479C181DBE5DCD740EEF5945BF961D40FDF1C79FDCFD768F4DBA`）；`check_harmony_contracts`（381 组补丁 0 错 0 警告）、全部关键离线单测（含 4 批 93/93）与双端隔离真实 `EtG.exe`（Scene C）全链路实机回归全通；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=72` 上传 asset 188（`EtG-Multiplayer-v0.398.0.zip`，`3,209,256` B，SHA256 `E5EFF42EDACCE76AC17CDBF56046D35BCB9F13296FDF9977ACEF7EB713A141DE`）、asset 189（`EtG-Multiplayer-v0.398.0-full-20261212.zip`，`3,805,030` B，SHA256 `A9DAC0B14EE2FD01D996823F2206801C3D63455052DDF32FDD9B515D8AC2122D`）与 asset 190（`ouya_1-EtgMultiplayerMod-0.398.0.zip`，`3,320,890` B，SHA256 `DE9113188BB0948D71A87C29208FC8C65A851CE8CAD9F4B674DB0B9EB987F55C`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=479117033`，脱敏提交 `49a5d33a`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.398.0`（`is_active=true`）。

## 2026-12-11 v0.397.0正式发行

- 覆盖 `20261210-1` 独立真实性复核终审 **3 个 Batch 共 11 项真实缺陷修复 + 1 项 `#02` MimicBeam 分出口诊断补证**（Issue #2287/#2289/#2291，PR #2288/#2290/#2292）。兼容代升级至 **397 / wire255**（不再与 `v0.396.x` 互通），tag `v0.397.0` 固定 `8ac1fb5b2b5b3f566a5cf6d64294289f8e117bbe`。[发布说明（大白话版）](RELEASE-v0.397.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`EtgMultiplayerMod.dll` = `7,437,824` B，SHA256 `1A5AB40B96ABC6B0CF96DACCEC0B17AA29001F9888C9D03B6184C2EFE3926109`）；`check_harmony_contracts`（381 组补丁 0 错 0 警告）、全部关键离线单测与 Batch 1/2/3 双端隔离真实 `EtG.exe`（Scene C）全链路实机回归全通；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=71` 上传 asset 185（`EtG-Multiplayer-v0.397.0.zip`，`3,207,728` B，SHA256 `2025F5425A5D083908CA77DE5A712C98E5B5BF8EC9C59BFDF7711CD1E478174D`）、asset 186（`EtG-Multiplayer-v0.397.0-full-20261211.zip`，`3,803,502` B，SHA256 `C5C7D0CC363F0DD5A8345B68B7FB5451BF88DB92C38DB9133900F207370E413A`）与 asset 187（`ouya_1-EtgMultiplayerMod-0.397.0.zip`，`3,376,594` B，SHA256 `4D98F14E23194E4E176EA22E3C3994C8CE579DE526C4775CFF6EE7F4294D1577`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=478222121`，脱敏提交 `91408b11`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.397.0`（`is_active=true`）。

## 2026-12-11 v0.396.1正式发行

- 覆盖 `20261211-1` 老鼠层实机反馈 **4 项定向热修**（UDP 同端点重连 8 秒死循环、主客机续局 GunSoul 握手死锁、恢复静默期客机看不见主机人物、移除跨楼层跳坑清扫并改为老鼠 Boss 1→2/2→3 同层地面塌陷联机重投）。兼容代保持 **396 / wire255**（与 `v0.396.0` 完全互通），tag `v0.396.1` 固定 `96d268f995fda080dd1dd4c6ba77ebb7dd3f1b86`。[发布说明（大白话版）](RELEASE-v0.396.1.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`EtgMultiplayerMod.dll` = `7,421,440` B，SHA256 `C6D7AEFF7E4541A08F0F0659B387F754B628982BA8241E2DCB649275910E61F4`）；`check_harmony_contracts`（381 组补丁 0 错 0 警告）、全部关键离线单测与针对性 4 场景隔离真实 `EtG.exe` 实机回归全通；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=70` 上传 asset 182（`EtG-Multiplayer-v0.396.1.zip`，`3,199,121` B，SHA256 `66E864792BE90FF369EF399BC3B5D94E65E34AD5FC179EBC0D427E581E4FBD75`）、asset 183（`EtG-Multiplayer-v0.396.1-full-20261211.zip`，`3,794,895` B，SHA256 `CA8B2A48341B8E025AA64923D4213DFA1B7BCDD791C41DB78F4DD1337D676E1D`）与 asset 184（`ouya_1-EtgMultiplayerMod-0.396.1.zip`，`3,322,488` B，SHA256 `F9F44AC633888F9E5C6DD86DF709693015C3DC8E16DEAE17D03DF16CA71CD274`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=478044043`，脱敏提交 `9f1f0fab`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.396.1`（`is_active=true`）。

## 2026-12-11 v0.396.0正式发行

- 覆盖 `20261210-1` 4 人实机联机 4 批次共 **19 项问题修复与体验优化（4 P0 + 9 P1 + 6 P2）**（Issue #2279/#2281/#2283/#2285，PR #2280/#2282/#2284/#2286 + Harmony 契约修复 `a7d535da`）。兼容代升级至 **396 / wire255**（不再与 `v0.395.x` 互通），tag `v0.396.0` 固定 `a7d535da921c238f63c4303236fc0582e0efa745`。[发布说明（大白话版）](RELEASE-v0.396.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`EtgMultiplayerMod.dll` = `7,420,416` B，SHA256 `A02184C4B09B8F430F9493B688A7A18A6332182897FBE3C02907D9833840DF40`）；`check_harmony_contracts`（384 组补丁 0 错 0 警告）、全部关键离线单测与 4 人隔离联机综合回归 4/4 PASS；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=69` 上传 asset 179（`EtG-Multiplayer-v0.396.0.zip`，`3,200,825` B，SHA256 `3428525441B79062E36A192CAE1EDD789EE036C425C56DE3935C1095DF455E00`）、asset 180（`EtG-Multiplayer-v0.396.0-full-20261211.zip`，`3,796,599` B，SHA256 `AC034819748B643BA2B2E8A9A7FB4B621D1534A353B1353265F85911EB6D7193`）与 asset 181（`ouya_1-EtgMultiplayerMod-0.396.0.zip`，`3,307,299` B，SHA256 `3A2288639C15D712EBB8CA6D27DE35299C18E8BA27AB7744CBF6F29DA3DB6D51`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=477720159`，脱敏提交 `c00ffcfd`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.396.0`（`is_active=true`）。

## 2026-12-10 v0.395.0正式发行

- 覆盖 5 批次共 **35 项全仓深度对抗审查缺陷修复（4 P0 + 18 P1 + 13 P2）** 与各批三路对抗复查后置加固（Issue #2262/#2265/#2268/#2271/#2274，PR #2263/#2264/#2266/#2267/#2269/#2270/#2272/#2273/#2275/#2276/#2277）。兼容代升级至 **395 / wire255**（不再与 `v0.394.x` 互通），tag `v0.395.0` 固定 `8dbcf96e8d7083a7b371b31ac0c87404bc2686ea`。[发布说明（大白话版）](RELEASE-v0.395.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`EtgMultiplayerMod.dll` = `7,268,864` B，SHA256 `3F6ED0AD973A07401FB7565E7A72FD8629E9881E390B6B4259F61898814FE1BE`）；`check_harmony_contracts`（378 组补丁 0 错 0 警告）、`test_version_badge`（42/42）、`test_protocol_revision_sync`（9/9）及全部关联离线回归测试全通；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=68` 上传 asset 176（`EtG-Multiplayer-v0.395.0.zip`，`3,139,743` B，SHA256 `12478B974B7CA14684CECDB8473E43F37AA4CF77DF113ADAFCD54CAF9D117C36`）、asset 177（`EtG-Multiplayer-v0.395.0-full-20261210.zip`，`3,735,517` B，SHA256 `88E6C26E0E0336EDF6E952316E6378FE9F2FD1FAF8C233B6850423059E8CC8CE`）与 asset 178（`ouya_1-EtgMultiplayerMod-0.395.0.zip`，`3,244,003` B，SHA256 `D29F94012B0059D4C0F417B3B256D4F175494DC5C9400752D7761036B80FBA51`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=476590752`，脱敏提交 `2a0f5f12`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.395.0`（`is_active=true`）。

## 2026-12-10 v0.394.4正式发行

- 覆盖 **PR #2261**（refs #2260，集中发布 12 项断线重连与中途热加入实机缺陷修复：5 P0 + 7 P1）。兼容代保持 **394 / wire255**（零协议破坏，与 `v0.394.0`～`v0.394.3` 互通），tag `v0.394.4` 固定 `dd5ae19a7d77775c0895d8cb0fc3ea1f61d922ef`。[发布说明（大白话版）](RELEASE-v0.394.4.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`EtgMultiplayerMod.dll` = `7,254,016` B，SHA256 `53C10C6FBA643DB4CA8EC1507FE2F022BF36699E31CB821BFAC0A0A05ACBB716`）；`check_harmony_contracts`（379 组补丁 0 错 0 警告）、9 组专项离线回归、`test_version_badge`（42/42）与隔离双开真实 `EtG.exe` 实机冒烟验证通过（双端 0 报错、0 残留进程）；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=67` 上传 asset 173（`EtG-Multiplayer-v0.394.4.zip`，`3,166,096` B，SHA256 `AB06EDFC0A4C193A4A34CE4AB806949EABE673C1516AEF4EEDE05A0F68B22D34`）、asset 174（`EtG-Multiplayer-v0.394.4-full-20261210.zip`，`3,761,870` B，SHA256 `7B814B169413A197D78D53267949C1BFB0BF76E78C57DD7EA49B37A4953727ED`）与 asset 175（`ouya_1-EtgMultiplayerMod-0.394.4.zip`，`3,236,874` B，SHA256 `03F1D0F1C9182BE9A98479248562BCD28039CB1A51A0A3744F23612336209E45`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=476374562`，脱敏提交 `bd4f04d6`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.394.4`（`is_active=true`）。
## 2026-12-10 v0.394.3正式发行

- 覆盖自 `v0.394.2` 起合入的 **PR #2259**（refs #2258，修复玩家反馈 3 项联机痛点：客机伙伴祭坛直接发奖不再因 `Vector3.zero` 映射隐藏房被误拦、客机箔条手雷/诱饵/爆炸诱饵/陈年铃铛商店偷窃与主机可偷状态同步、3.5 层老鼠层迷宫/栅栏/机甲房倒地尸体锚点跟随及击败机甲鼠 Boss 击杀复活）。兼容代保持 **394 / wire255**（零协议破坏，与 `v0.394.0`～`v0.394.2` 互通），tag `v0.394.3` 固定 `c6cbee639584c59a0f75d8719d35003f4783e78f`。[发布说明（大白话版）](RELEASE-v0.394.3.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`EtgMultiplayerMod.dll` = `7,254,016` B，SHA256 `C21EF99C9E8C6DE2EF1F6027A45345A93D382D70D8A4035623521ADB50E556D8`）；`check_harmony_contracts`（379 组补丁 0 错 0 警告）、`test_pickup_session_reset`（8/0）、`test_active_item_authority`（20/20）、`test_version_badge`（42/42）与隔离后台真实 `EtG.exe` 端到端实机验证 14/14 全通（BepInEx 0 报错）；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=66` 上传 asset 170（`EtG-Multiplayer-v0.394.3.zip`，`3,164,328` B，SHA256 `4FAA2FBE4AFC71ADF4537BCF7D82C6CB625A68F54E9BA0A3F0045D4DDCA03A41`）、asset 171（`EtG-Multiplayer-v0.394.3-full-20261210.zip`，`3,760,102` B，SHA256 `55CB2E2BED560AD89C4F8A262C7448BFE354944C10319107F4B05C69E33E7D72`）与 asset 172（`ouya_1-EtgMultiplayerMod-0.394.3.zip`，`3,253,990` B，SHA256 `43CBD3BC45F28D4472FB39AAC68EBA7F8566BBC31B049F4AFE3BBB3A925D913D`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=476319420`，脱敏提交 `6fd93515`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.394.3`（`is_active=true`）。

## 2026-12-10 v0.394.2正式发行

- 覆盖自 `v0.394.1` 起合入的 **PR #2257**（closes #2256，第二轮断线重连、局中热加入、Boss 房门、贝洛商店、友情饼干复活、镜头缩放与第三方 Mod 兼容对抗体检 16 项实机缺陷修复）。兼容代保持 **394 / wire255**（零协议破坏，与 `v0.394.0` / `v0.394.1` 互通），tag `v0.394.2` 固定 `9ed0902e58e8d7282ada96a371bf8c7aa6e68dca`。[发布说明（大白话版）](RELEASE-v0.394.2.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,248,384` B，SHA256 `C06E131BA7B01617F54957527A4E1BB9D46F4150659A3A4C598A6B21EB79BBA3`）；`check_harmony_contracts`（379 组补丁 0 错 0 警告）、6 组专项离线回归 + `test_version_badge`（42/42）与隔离双开无头 `EtG.exe` 实机反射断言 9/9 全通（双端日志 0 报错、`RESIDUAL_ETG=0`），未部署至本地插件目录；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=65` 上传 asset 167（`EtG-Multiplayer-v0.394.2.zip`，`3,128,344` B，SHA256 `D930E802EC0707F466EA956AFF96AA78CD09CFC500BD3DA54CB7519F65C28C3D`）、asset 168（`EtG-Multiplayer-v0.394.2-full-20261210.zip`，`3,724,118` B，SHA256 `E4C742E4D4EAF39BF0FA5F5F1902F1CD60D2E6686C1D37A552367781888AC2AE`）与 asset 169（`ouya_1-EtgMultiplayerMod-0.394.2.zip`，`3,234,150` B，SHA256 `B6384CB88FBFD212BFE9D36ED8AA387EF79CF99567FF9C51881D38A1BDB4B065`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=476185028`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.394.2`（`is_active=true`）。

## 2026-12-10 v0.394.1正式发行

- 覆盖自 `v0.394.0` 起合入的 **PR #2255**（closes #2254，断线重连与局中热加入深度审计 15 项缺陷修复）。兼容代保持 **394 / wire255**（零协议破坏，与 `v0.394.0` 互通），tag `v0.394.1` 固定 `90cca3e75009d590cffc08191c0705cef02e70dc`。[发布说明（大白话版）](RELEASE-v0.394.1.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,246,848` B，SHA256 `915E3C4E23578F05142394113828235DA1397CF17618A18E55D493AFBA53E0C7`）；`check_harmony_contracts`（379 组补丁 0 错 0 警告）、9 组离线回归单测 + `test_version_badge`（42/42）与隔离三端无头 `EtG.exe` 实机联机验证全通，未部署至本地插件目录；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=64` 上传 asset 164（`EtG-Multiplayer-v0.394.1.zip`，`3,161,266` B，SHA256 `4C21BB61B61F39D7F817A591052DF81A2F229562A3D8103580F07AF3DDE88A77`）、asset 165（`EtG-Multiplayer-v0.394.1-full-20261210.zip`，`3,757,040` B，SHA256 `67448C71980451B08858D2D416D20154798A5F9C935FB3BFD8A6B5AE11446727`）与 asset 166（`ouya_1-EtgMultiplayerMod-0.394.1.zip`，`3,233,209` B，SHA256 `8BBB1FE7250F235F2F76BFB43C23D8CDAE10DBDD27EA048CBA10FD3547FEA598`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=475625232`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.394.1`（`is_active=true`）。

## 2026-12-09 v0.394.0正式发行

- 覆盖自 `v0.393.0` 起合入的 **PR #2253**（玩家实机联机反馈 6 项问题修复：客机地面火毒归零收敛、大厅「友方火毒伤害」默认开启开关、1.5 层壁炉客机未进房同步开入口、老鼠套/鸬鹚套/收获日面具变身双向同步、枪龙头骨客机禁重复掉落、通关解散清残留「继续」存档）。兼容代升级至 **394 / wire255**（不再与 `v0.393.x` 互通），tag `v0.394.0` 固定 `e79a4a056e70053784e1ac7810395cb9168cee35`。[发布说明（大白话版）](RELEASE-v0.394.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,244,288` B，SHA256 `873E47BE532705A6C0C7145E77714E943DC3111391E46DB87021B46C866A459D`）；`check_harmony_contracts`（379 组补丁 0 错 0 警告）、11 组离线回归单测与隔离双端无头 `EtG.exe` 实机联机 12/12 项全检 PASS，未部署至本地插件目录；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=63` 上传 asset 161（`EtG-Multiplayer-v0.394.0.zip`，`3,159,794` B，SHA256 `9AD9B53AB1D4EB21B1AC23575BA52044020A9E7EE92A73408DA682718F2F04B9`）、asset 162（`EtG-Multiplayer-v0.394.0-full-20261209.zip`，`3,755,568` B，SHA256 `26D8DEB2DFE22B9469B2CF5CF26FEB8B2DB06D76FAA57F101526A5988809B568`）与 asset 163（`ouya_1-EtgMultiplayerMod-0.394.0.zip`，`3,288,383` B，SHA256 `534F44421EAD42CFA7BCA7871F0331EA64CA85AB66D7D3BD0C9EE60786741DB7`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=475418426`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.394.0`（`is_active=true`）。

## 2026-12-09 v0.393.0正式发行

- 覆盖自 `v0.392.15` 起合入的 **PR #2252**（全仓深度审计 28 项 P0–P3 缺陷修复 + 4 项对抗审查收口，断线重连保留资源鼠钥匙与香料层数、切层加载超时放宽至 30 秒等）。兼容代升级至 **393 / wire255**（不再与 `v0.392.x` 互通），tag `v0.393.0` 固定 `ea1e4f92e9b99e768bc574b74560e55556db2931`。[发布说明（大白话版）](RELEASE-v0.393.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,234,560` B，SHA256 `A044AEA98B839B613FDCCA0E703E197168FC30B4988FB928AD7F9FE7FDF01AED`）；`check_harmony_contracts`（379 组补丁 0 错 0 警告）、8 组核心离线回归套件与隔离双端无头 `EtG.exe` 第一层实机战斗回归 PASS，未部署至本地插件目录；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=62` 上传 asset 158（`EtG-Multiplayer-v0.393.0.zip`，`3,156,054` B，SHA256 `C2BF140E1EA61E5DED66738A5DE6258904F5BB840B2E996DC48D697839DC32C7`）、asset 159（`EtG-Multiplayer-v0.393.0-full-20261209.zip`，`3,751,828` B，SHA256 `4E8ECB5AF434928BEF5480922A5E3D6EDDBE8F006E810E6612FE2BFBCA7C4087`）与 asset 160（`ouya_1-EtgMultiplayerMod-0.393.0.zip`，`3,284,606` B，SHA256 `198113B8E145632172774066E66C1C15FC4494BF9F92D5E9CF91853A16FA2493`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=475216970`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.393.0`（`is_active=true`）。

## 2026-12-09 v0.392.15正式发行

- 覆盖自 `v0.392.14` 起合入的 **#2246**（PR #2247 恢复联机资源鼠偷取与资源鼠戒指团队换货）、**#2248**（PR #2249 客机累加 `ITEMS_TAKEN_BY_RAT` 统计）与 **#2250**（PR #2251 修复客机嘲讽 `NoteDoer` 预制体提取）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.14` 互通），tag `v0.392.15` 固定 `80b3013ee9c77df86c1ee24c9bcd58060a1ea704`。[发布说明（大白话版）](RELEASE-v0.392.15.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,225,856` B，SHA256 `6DFD69ECF5537CB20EC2BB63A20904E4718B0962ECD6EFED90BD899601DD664C`）；`check_harmony_contracts`（378 组补丁 0 错 0 警告）、`test_rat_theft_wire`、`test_version_badge`（42/0）与双人隔离实机（S1+S2+S3 PASS）通过，未部署至本地插件目录；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=61` 上传 asset 155（`EtG-Multiplayer-v0.392.15.zip`，`3,153,416` B，SHA256 `DF3169AA65DC2FF1C868CB0C6BDA2952EAE82B00CA70EC21CCEA1F76BFABD2E7`）、asset 156（`EtG-Multiplayer-v0.392.15-full-20261209.zip`，`3,749,190` B，SHA256 `43EDD625E1DEC80B2BB1F9A2C8D009DAE961F4B9F881ADC78CBB80FD20B4B69A`）与 asset 157（`ouya_1-EtgMultiplayerMod-0.392.15.zip`，`3,225,084` B，SHA256 `21F5D7358A1CF94194A5FE9E070ACF88065138B545CF811A695252858D3847E5`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`。

## 2026-12-09 v0.392.14正式发行

- 覆盖自 `v0.392.13` 起合入的三轮静态+实机对抗审查确认的 **25 项深层缺陷修复**（11 项 P1 + 14 项 P2）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.13` 互通），tag `v0.392.14` 固定 `e80399c7e0ab407f1ecdfee5acdffaf12389895c`。[发布说明（大白话版）](RELEASE-v0.392.14.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,210,496` B，SHA256 `5D45BCD1B476674615BBDF3C0BCF2C8C6D9C08A3FA83C6B59276A5C03CBB2877`）；`check_harmony_contracts`（377 组补丁 0 错 0 警告）、`test_heart_coin_conversion`（14/14）、`test_version_badge`（42/0）与隔离实机 `EtG.exe`（12/12 PASS）通过，未部署至本地插件目录；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=60` 上传 asset 152（`EtG-Multiplayer-v0.392.14.zip`，`3,147,235` B，SHA256 `E61A20D429B3E9911786C1A9A340D9DFB2530C5B2735750D1624F4EB77D15AAE`）、asset 153（`EtG-Multiplayer-v0.392.14-full-20261209.zip`，`3,743,009` B，SHA256 `1E6D08EBD22495BCD3BAE9A4CF819E7EF9D26EDDA9564149DD338B53B5D7B2F5`）与 asset 154（`ouya_1-EtgMultiplayerMod-0.392.14.zip`，`3,233,725` B，SHA256 `33130005957172F48CA4D13B2A7ACD6461BFA1BD9E6F7548A86E2C3F920ABFF4`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`。

## 2026-12-09 v0.392.13正式发行

- 覆盖自 `v0.392.12` 起合入的 **#2244**（PR #2245，彻底关闭联机复活宝箱，统一由长按救援、击杀 Boss 复活与切层复活承担）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.12` 互通），tag `v0.392.13` 固定 `ece2cc997e5f8066d8945e74bbba8f4081374048`。[发布说明（大白话版）](RELEASE-v0.392.13.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,203,840` B，SHA256 `C19F60C54FB700527B62016B303090ECE7C93DA7F04A44AD8B4CFC9067439A85`）；`check_harmony_contracts`（376 组补丁 0 错 0 警告）、核心离线套件与 `test_version_badge`（42/0）通过，未部署至本地插件目录；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=59` 上传 asset 149（`EtG-Multiplayer-v0.392.13.zip`，`3,143,464` B，SHA256 `D341664FFDD6BA7F2495C47D96F7AA43C6FD70BA01CD353D7F0024AAB78D6863`）、asset 150（`EtG-Multiplayer-v0.392.13-full-20261209.zip`，`3,739,238` B，SHA256 `84860456F2D82E2D8A9FF5764DEAFE16F3EF5F74E4102AF7F93A3012A8C5DE02`）与 asset 151（`ouya_1-EtgMultiplayerMod-0.392.13.zip`，`3,276,399` B，SHA256 `6B6DE672498A18DC5417162635F8C8610424E151BEAB46D6FCDC31EE504FED62`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`；同步已发布 GitHub Release（`id=474735471`）并通过 Thunderstore API 自动上架 `ouya_1-EtgMultiplayerMod-0.392.13`（`is_active=true`）。

## 2026-12-09 v0.392.12正式发行

- 覆盖自 `v0.392.11` 起合入的 **#2241**（PR #2242 三轮静态+实机对抗审查 3 项 P0 + 16 项 P1 + 25 项 P2 共 44 项实锤修复、PR #2243 合入后三轮对抗复查 9 项回归热修）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.11` 互通），tag `v0.392.12` 固定 `b2cae58a81a78d2ed7d5bea5594d922fdce6067c`。[发布说明（大白话版）](RELEASE-v0.392.12.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,204,352` B，SHA256 `39A6E243749705DA5D34EB99B90EC261CE3CD86A40F622966A3FD35D9D1D406C`）；`check_harmony_contracts`（376 组补丁 0 错 0 警告）、核心离线套件与 `test_version_badge`（42/0）通过，并完成双端真实 UDP 隔离实机 19/19 PASS 回归验证，未部署至本地插件目录；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=58` 上传 asset 146（`EtG-Multiplayer-v0.392.12.zip`，`3,136,064` B，SHA256 `A58E50DA88375C2C86508F2E14FA0136D8BC540261A264B0A1EAD16CA898BBE7`）、asset 147（`EtG-Multiplayer-v0.392.12-full-20261209.zip`，`3,731,838` B，SHA256 `A530FCAF6C25748C4B8E4484749A344F0A53087924F4A2BF31E8588410E91E55`）与 asset 148（`ouya_1-EtgMultiplayerMod-0.392.12.zip`，`3,210,527` B，SHA256 `20C5BCD3A36DA18F61C2EAF150FB3014F668BEDC21840C45C29BBC473D52A309`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`。

## 2026-12-09 v0.392.11正式发行

- 覆盖自 `v0.392.10` 起合入的 **#2238**（PR #2239 静态+实机对抗审查 9 项 P1 + 13 项 P2 实锤修复、PR #2240 修复后对抗复查 7 项热修加固）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.10` 互通），tag `v0.392.11` 固定 `dc6b99a921f2d8ffeab16d4f1bbdf8a48f2e4401`。[发布说明（大白话版）](RELEASE-v0.392.11.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,195,136` B，SHA256 `C66295CF4E5CF129433F834D98AA14D55EE7433053B1A872BC928F71E31CC4BC`）；`check_harmony_contracts`（376 组补丁 0 错 0 警告）、16 项核心离线套件（16/16）与 `test_version_badge`（42/0）通过，并完成两阶段隔离实机 16/16 PASS 回归验证，未部署至本地插件目录；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=57` 上传 asset 143（`EtG-Multiplayer-v0.392.11.zip`，`3,127,864` B，SHA256 `843B2CCB24B427543CD5EBB74DF852E9C85CAE7E558B61B83BEE9F15CE20780A`）、asset 144（`EtG-Multiplayer-v0.392.11-full-20261209.zip`，`3,723,638` B，SHA256 `AE2BE70D381DD4167ABE1392A92FE17B212F8884F70509DE8F81AD34EC4CD98E`）与 asset 145（`ouya_1-EtgMultiplayerMod-0.392.11.zip`，`3,203,386` B，SHA256 `4A6457A95CE1EE9B9E720BF7428891124A3C5034BFFE532B6B938220A3BD6899`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`。

## 2026-12-08 v0.392.10正式发行

- 覆盖自 `v0.392.9` 起合入的 **#2234**（PR #2235，`ArkController.HandleClockhair` 改用 HarmonyX `ILManipulator` 消除 `Alexandria` 启动红字报错）、**#2236**（PR #2237，伙伴祭坛误判为垃圾祭坛修复、伙伴/鲜血祭坛心容器代价文案修正及 11 处 NPC 图鉴别名修复）与 `84b71e62`（`Mono.Cecil` Harmony 静态契约检查器）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.9` 互通），tag `v0.392.10` 固定 `063c2383e83d001d5d4ea272387d70990fa5b621`。[发布说明（大白话版）](RELEASE-v0.392.10.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,192,064` B，SHA256 `D6CBB63B5E8E04369C09C55B66E51BB144B4E8DB2552393E6A41D953A40F2B56`）；`check_harmony_contracts`（376 组补丁 0 错 0 警告）与 `test_version_badge`（42/0）通过；已完成与 `Alexandria 0.5.14` 联合隔离实机 0 报错验证及全量 14 座神龛/12 组 NPC 预制体隔离实机 0 失败回归（`RESIDUAL_ETG=0`），未部署至本地插件目录；`Build` 470 项、本地 `Verify` 462 项、上传回读下载 `Verify` 462 项均通过。
- Release `id=56` 上传 asset 140（`EtG-Multiplayer-v0.392.10.zip`，`3,106,681` B，SHA256 `FA2BEF78F2F4464F7D1C56B384351A2D25740136508390F7D0DB8F90511F7B0D`）、asset 141（`EtG-Multiplayer-v0.392.10-full-20261208.zip`，`3,702,455` B，SHA256 `D4B495FA367ABD3A009417326976ED5B80C8EC0043A42B6F97FDBC5C6F7C4AE3`）与 asset 142（`ouya_1-EtgMultiplayerMod-0.392.10.zip`，`3,239,117` B，SHA256 `7FF262C90F8614EA87593C9FDC28385884BE5B27C1EDA8CDF8148D09D3C732EB`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 462/462 通过，`draft=false`、`prerelease=false`。

## 2026-12-08 v0.392.9正式发行

- 覆盖自 `v0.392.8` 起合入的 **#2230**（PR #2231 修复 3 轮对抗审查实锤 10 项 P1 + 17 项 P2、PR #2232 修复后 3 轮对抗复查 3 项热修、PR #2233 隔离实机 `TableRocketPrefix` 形参名修正）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.8` 互通），tag `v0.392.9` 固定 `e21ff3f0225cee383c576a95e0ff15ee36ed4061`。[发布说明（大白话版）](RELEASE-v0.392.9.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.392.6/EtG-Multiplayer-v0.392.6-full-20261208.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,190,528` B，SHA256 `F416B34150321E395EE2B6BDB731DDE9AE4B9140CD7B0B94E17B2B923D24ED9F`）；`test_version_badge`（42/0）与 10 套受影响离线回归通过；已完成修复后 3 轮对抗复查与无头双端隔离实机验证（双端 0 异常、`RESIDUAL_ETG=0`），未部署至本地插件目录；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=55` 上传 asset 137（`EtG-Multiplayer-v0.392.9.zip`，`3,104,729` B，SHA256 `9BDA0D32DDC4CA73CFB00337D5E8AB46D6ADDDE667C9CF24A4E98F1F90FE35CE`）、asset 138（`EtG-Multiplayer-v0.392.9-full-20261208.zip`，`3,700,503` B，SHA256 `A09EE7DBBE70C47A621E3B8D5C0CD743FDAD70B15317E4E689782FE93560481C`）与 asset 139（`ouya_1-EtgMultiplayerMod-0.392.9.zip`，`3,210,817` B，SHA256 `1E1041461D1FA7E43F47354944F9457080A014609BA64808FB0527F4559F0A7F`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-08 v0.392.8正式发行

- 覆盖自 `v0.392.7` 起合入的 **#2228**（PR #2229，Tab 全屏地图底部道具栏鼠标悬浮效果卡）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.7` 互通），tag `v0.392.8` 固定 `9d9e0e22ef355ba3a2d69d25efd44b2c98592d71`。[发布说明（大白话版）](RELEASE-v0.392.8.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.392.6/EtG-Multiplayer-v0.392.6-full-20261208.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,184,384` B，SHA256 `1D68018E79CE8D03574F625510B1A9F88DF290D4C71120A3BB3AA8774B428A7F`）；`test_version_badge`（42/0）、`test_minimap_dock_hover`、`test_minimap_dock_drop`、`test_minimap_coop`、`test_dropinfo_layout` 通过；已完成红/蓝队两轮对抗审查、真实 `EtG.exe` 第一层隔离实机全链路验证与 `1280×720` DX11 4 张截图验证（0 异常），未部署至本地插件目录；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=54` 上传 asset 134（`EtG-Multiplayer-v0.392.8.zip`，`3,099,975` B，SHA256 `18913895FD7E7F95FE1C6049003A01224A7E98FB4ACC9AEA4D95BDE7FC662D28`）、asset 135（`EtG-Multiplayer-v0.392.8-full-20261208.zip`，`3,695,749` B，SHA256 `68E28330D05C344F6AE24364E46AC60854AE1F56B9D0A002561933F3AFECC897`）与 asset 136（`ouya_1-EtgMultiplayerMod-0.392.8.zip`，`3,245,621` B，SHA256 `453D5847A385143D53E14D2C7146864FF36DD0B782BF55ACEE0B378177A7CBA0`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-08 v0.392.7正式发行

- 覆盖自 `v0.392.6` 起合入的 **#2226**（PR #2227，5 项通用第三方 QoL Mod 兼容原语）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.6` 互通），tag `v0.392.7` 固定 `dc1e26f2ca8bcb30efba80bade2fe2079732d0d5`。[发布说明（大白话版）](RELEASE-v0.392.7.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.392.6/EtG-Multiplayer-v0.392.6-full-20261208.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,174,144` B，SHA256 `326C0831B13E311969D8C6666DEB0E024B21607BC2510BFB2B12DDFA49608F38`）；`test_version_badge`（42/0）通过；已完成 13 轮隔离双端实机测试与 4 轮多子 Agent 对抗审查（双端 0 条 Mod 异常），未部署至本地插件目录；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=53` 上传 asset 131（`EtG-Multiplayer-v0.392.7.zip`，`3,097,305` B，SHA256 `6E739C1A023A85E3D1138C6EDDA397EF89EC22AE662918FC1265BAFF52768015`）、asset 132（`EtG-Multiplayer-v0.392.7-full-20261208.zip`，`3,693,079` B，SHA256 `F77E8F51B818C225066D972EF835AF193EE36D951D473B54DD06876086A43E62`）与 asset 133（`ouya_1-EtgMultiplayerMod-0.392.7.zip`，`3,241,932` B，SHA256 `CE6170E0D9E0BD1030752FA90163345197B51445BCBDB83C045431344DDCE8D1`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-08 v0.392.6正式发行

- 覆盖自 `v0.392.5` 起合入的 **#2208–#2220**（7 批次 PR #2209–#2221 修复 53 项高纯度联机缺陷）与 **#2222 / #2224**（PR #2223 + #2225 合入后两轮独立对抗复审热修与加固）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.5` 互通），tag `v0.392.6` 固定 `5deb8ccfb8de172b02fa0d8d637ca121be7d3ca8`。[发布说明（大白话版）](RELEASE-v0.392.6.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.392.5/EtG-Multiplayer-v0.392.5-full-20261207.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,169,024` B，SHA256 `A873E429615864D51267701E169E7D0747C3CAE60C9F0C43A92604385FCAAD31`）；`test_version_badge`（42/0）与全套离线回归通过；已完成双进程真实 `EtG.exe` 引擎内 9/9 专项验证及有窗口双开实机进图联机（双端 0 条 Mod 异常），未部署至本地插件目录；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=52` 上传 asset 128（`EtG-Multiplayer-v0.392.6.zip`，`3,097,526` B，SHA256 `A3F0A058E63DEB8C70131785575893DB938498A9A4F843EA5EBCD0A34570B216`）、asset 129（`EtG-Multiplayer-v0.392.6-full-20261208.zip`，`3,693,300` B，SHA256 `E8160F6457D5DB1653F190AC1537752D949506C9250F0A44121A2056ECE62534`）与 asset 130（`ouya_1-EtgMultiplayerMod-0.392.6.zip`，`3,232,103` B，SHA256 `7292B5CF0963B17DCF0910F19ACA1474B8D877E3D94DE9C9246AE9B204C6581F`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-07 v0.392.5正式发行

- 覆盖自 `v0.392.4` 起合入的 **#2202**（PR #2203 修复 2 项 P0 + 19 项 P1 联机缺陷 + PR #2204 合入后复审加固单格 Goop 结冰与空投冷却重置 + PR #2207 实机热修 `ActiveShieldItem.PreventBulletCollisions` 双 `__state` Finalizer Harmony IL 冲突）与 **#2205**（PR #2206 修复 16 项 P2 缺陷）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.4` 互通），tag `v0.392.5` 固定 `f9ee33076a688774a35b95da4915fc1151ee7fe5`。[发布说明（大白话版）](RELEASE-v0.392.5.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.392.4/EtG-Multiplayer-v0.392.4-full-20261207.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly -NoDeploy` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,150,080` B，SHA256 `BDEE74D367E8CF14C8F078A961F2A8EC662AF61933E65CB4F3F5F4AF570BC879`）；`test_version_badge`（42/0）及 11 套核心离线回归通过；已完成隔离无头双端全流程实机战斗验证（双端 0 条 Mod 异常，战斗窗口 `60.4 FPS`、`gc=0`），未部署至本地插件目录；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=51` 上传 asset 125（`EtG-Multiplayer-v0.392.5.zip`，`3,092,962` B，SHA256 `8A5BAA4A78D36299BC2310E4897F40FE00347A8160D843BD70F0F277A210E399`）、asset 126（`EtG-Multiplayer-v0.392.5-full-20261207.zip`，`3,688,736` B，SHA256 `3821A2215EECED9D25B6D2E2E2A2AD466B4DFF41FADD5962DA4BD8053EAEF8CB`）与 asset 127（`ouya_1-EtgMultiplayerMod-0.392.5.zip`，`3,226,095` B，SHA256 `6ADC1029985B934A8946D3DC6BAFEAEEEDCF0E9A25F371DC1C1FA2A9269DD119`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-07 v0.392.4正式发行

- 覆盖自 `v0.392.3` 起合入的 **#2197**（PR #2198 修复 12 项 P1 联机隐患 + PR #2199 合入后 1 项回归修复）与 **#2200**（PR #2201 修复 11 项 P2 稳定性与零分配性能隐患）。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.3` 互通），tag `v0.392.4` 固定 `6080cb992c2f2747e97c95701e702bac90f9b5e5`。[发布说明（大白话版）](RELEASE-v0.392.4.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.392.3/EtG-Multiplayer-v0.392.3-full-20261207.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly -NoDeploy` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,142,400` B，SHA256 `0A5DC75BD158CE937196A3BA54764BB5C15419FA12F655A5B643D26B1B1F8962`）；`test_version_badge`（42/0）及核心离线回归通过；已完成隔离无头双端全流程实机战斗验证（双端 0 条 Mod 异常，战斗窗口 `gc=0`），未部署至本地插件目录；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=50` 上传 asset 122（`EtG-Multiplayer-v0.392.4.zip`，`3,088,844` B，SHA256 `CCA70D128260D48FDF0BFD32CDFB39312508E66B70C64998387C8154153EDAB`）、asset 123（`EtG-Multiplayer-v0.392.4-full-20261207.zip`，`3,684,618` B，SHA256 `42AAF3591210508A8561006EBAB66A3302B0F0BEC5D54F27DA0D7CFA0C947882`）与 asset 124（`ouya_1-EtgMultiplayerMod-0.392.4.zip`，`3,222,012` B，SHA256 `58A6BD5B72C67DCBBC313FBD9FA90B8A7103C4CFCA07E73D2D9338425C043A52`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-07 v0.392.3正式发行

- 覆盖自 `v0.392.2` 起合入的 **#2194**（PR #2195 修复三轮对抗审计确认的 15 项 P0/P1 联机缺陷 + PR #2196 修复合入后三轮对抗复审 4 项回归：`GoopRecursiveElectrifyPostfix` `goopTransformDepth` 守卫、`UninstallSteamBridge` `TransportKind.None` 复位、`recordedBuffOwners` 三级回退/`finalizer`/`ResetCombatSession` 清理、`ApplyDrillParticipant` `Pixelator` 判空），并在 `docs/current/ISOLATED_LIVE_TESTING_GUIDE.md` 新增场景 C 无头双端实机战斗指南。兼容代保持 **392 / wire255**（与 `v0.392.0`～`v0.392.2` 互通），tag `v0.392.3` 固定 `edbbecb7428fec731af2a6312ad3d6fe58009dcf`。[发布说明（大白话版）](RELEASE-v0.392.3.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.392.2/EtG-Multiplayer-v0.392.2-full-20261207.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly -NoDeploy` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,137,280` B，SHA256 `3DFDA85E46FCD466C68583626F5FEC9FD36D7F711D3FEC1821A3D7C5AF04159F`）；`test_version_badge`（42/0）及 12 套核心离线回归通过；已完成隔离无头双端实机验证（16/16 Hook 挂载、4,202 帧稳态压测、双端走正式联机门进入第一层 `CASTLEGEON` 同房真实开火 32 发、双端 `LogOutput.log` 0 条 Mod 异常），未部署至本地插件目录；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=49` 上传 asset 119（`EtG-Multiplayer-v0.392.3.zip`，`3,084,866` B，SHA256 `43C71F77F2157A6E330D649F299AD7A58DADD8642ADE11C55C2BB157DECEB33A`）、asset 120（`EtG-Multiplayer-v0.392.3-full-20261207.zip`，`3,680,640` B，SHA256 `5E9B355D88418BB04BC5174736B8D35BAAAE7019A6F25F91BC9392753F31AF76`）与 asset 121（`ouya_1-EtgMultiplayerMod-0.392.3.zip`，`3,218,259` B，SHA256 `0BDE9F1E7E8ABF7B9CCE0683AFE0A2A53579C6382FBD471CF48D4E3DF3B37AF0`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-07 v0.392.2正式发行

- 覆盖自 `v0.392.1` 起合入的 **#2191**（PR #2192 修复三轮对抗审查实锤的 7 项池化/协议/复活/同步缺陷：1) 客户端弹丸差量还原 `CollisionLayerIgnoreOverride`；2) `BirthGroup` 预备弹提前销毁回池恢复可见/碰撞与禁用组件；3) `MsgFoyerShortcutSync` `0xC5` 接入 `IsCompletePacket` 与 `TryValidateHighWorldRange`；4) `FindChestRevivalTarget` 排除 `LifeReasonMidRunWait` 与 `deaths <= 0` / `revivedDeaths >= deaths`；5) `CoopPastDuelBlankRangePostfix` 移除非法静态 `__instance` 改由 `HandleSilence` 协程传递；6) `ForgetClientReflectionBirth` 改用 `spawningRemoteProjectileReplica` 作用域计数；7) `MsgReject` 硬拒绝清 `manualPeer` 停重连并收紧 `LinkState.Connected`；及 PR #2193 2 项弹丸池清理收尾微修：`ClearPooledProjectileState()` 下移至 `ClearBirthGroupState()` 之后与 `colliders == null` 直接返回）。兼容代保持 **392 / wire255**（与 `v0.392.0` / `v0.392.1` 互通），tag `v0.392.2` 固定 `14232eae35664fa59fe2244e4ddd22fcb238537b`。[发布说明（大白话版）](RELEASE-v0.392.2.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.392.1/EtG-Multiplayer-v0.392.1-full-20261206.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly -NoDeploy` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,132,672` B，SHA256 `0F8A0A950B0DE2F30E4DC5654765263A8C2400BC7C106034207704F6839DA842`）；`test_version_badge`（42/0）及 PR #2192/#2193 离线回归通过；**本版本实机联机效果待复测**，未部署至本地插件目录；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=48` 上传 asset 116（`EtG-Multiplayer-v0.392.2.zip`，`3,081,913` B，SHA256 `CE6B20394DCBFF8CDCA4587C1B28BBA8CCC0BE84BBF53E43E4A6A34B5A438A48`）、asset 117（`EtG-Multiplayer-v0.392.2-full-20261207.zip`，`3,677,687` B，SHA256 `E3489484B622379690437D57FFCCEC3FE7160556765BC8EC06549476D841E9E0`）与 asset 118（`ouya_1-EtgMultiplayerMod-0.392.2.zip`，`3,159,982` B，SHA256 `A210CC29292CBC2EC05818342308B8686DF630504DA377EF4CE15EF2B754AF05`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-06 v0.392.1正式发行

- 覆盖自 `v0.392.0` 起合入的 **#2190**（修复自绘“全队战绩结算面板”期间看不到鼠标指针问题：在 `SettlementFlowRules` 新增 `ShouldForceCustomSettlementSystemCursor`，通过 `EtgMultiplayerResultExit.InstallResultExitHooks` 为 `GameCursorController.DrawCursor` 挂载 `TeamSettlementCursorPrefix` 在自绘团队结算期间保持 `Cursor.visible = true` / `CursorLockMode.None` 与无边框解锁裁剪并在退出后恢复，清理 `CursorOverride("ark")` 并在 `DrawTeamSettlement` 开头增加兜底保护）。兼容代保持 **392 / wire255**（与 `v0.392.0` 互通），tag `v0.392.1` 固定 `b45109ce52c493bb589f792fad051fe6aa287685`。[发布说明（大白话版）](RELEASE-v0.392.1.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.392.0/EtG-Multiplayer-v0.392.0-full-20261206.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,130,112` B，SHA256 `D2072B5B512346A1F6BE72B6E7CEDCE6140BA0F0275FA171E421BF4C417B8037`）；离线回归 `test_version_badge`（42/0）、`test_settlement_flow`（7/7）、`test_settlement_styles`（18 项）、`test_past_scene_outcome`（54/0）通过；**本补丁实机联机效果待复测**，未部署至本地插件目录；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=47` 上传 asset 113（`EtG-Multiplayer-v0.392.1.zip`，`3,079,527` B，SHA256 `EFFF7ECFD5B16308EBF7425D4EBF7AE092353E4510C7A5061BDD64A444949E34`）、asset 114（`EtG-Multiplayer-v0.392.1-full-20261206.zip`，`3,675,301` B，SHA256 `2054F4D6070F02470CFF6C9A0F8770EC49F39943D3730C159A80648A29EC1286`）与 asset 115（`ouya_1-EtgMultiplayerMod-0.392.1.zip`，`3,157,818` B，SHA256 `39B4BD5E38CC5B044F2AC7A7D33811BDB006037FBC587EAD74B2AF340862E240`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-06 v0.392.0正式发行

- 覆盖自 `v0.391.2` 起合入的 **#2189**（针对实机日志 `20261206-6` 修复与改进 7 项：1) `ResetIdentityAnnouncements` + `RetireRemoteIdentity` 守卫与 `DropConnection` 清理修复重连后身份误退役导致的冷却液灭火/丢弃受阻，并说明原版机器人自带冷却液本就设 `PreventStartingOwnerFromDropping=true`；2) `SelectMidRunGhostWaitAnchor` 避开 Boss 奖励中心 5 格并赋予 `ComputeLocalGhostSpeed` 与已探房标亮、仅激活 Boss 房拦自动复活；3) `GrantMidRunFloorCatchUp` 钥匙/枪械/被动全部改 `CommitDirectHostPickup` 单人直发并按参与者记录最高已领楼层；4) 异教徒过去 `fs_coop` 移除子弹人/悖论兜底发枪全员空手公平开局；5) `CoopPastDuelSwordArcPostfix` 改用 `CurrentAngle`/`alreadyHit`/唯一 `ShotId` 并接入 `TriggerRemoteHurtPresentation` 白闪闪烁音效；6) 新增 `PastSceneWire.SequentialTransition=20` 与 `EtgMultiplayerSequentialPasts.cs` 自定义 ~2s 过去队列转场；7) `CoopVictoryPagePrefix`/`OnCustomVictorySettlementCleanup` 拦截原版大书胜利页并清时空管道残影，全结局统一 `DrawTeamSettlement` 且新增每卡武器/主被动图标条）。兼容代升级为 **392 / wire255**（**与 `v0.391.x` 及更早版本不互通**），tag `v0.392.0` 固定 `32e6eab7be05997a1c6ba083ca6f6be6b438578a`。[发布说明（大白话版）](RELEASE-v0.392.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.391.2/EtG-Multiplayer-v0.391.2-full-20261206.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,129,600` B，SHA256 `43E5FB1A91E4EEB696304A457E7EE64BF68F96A6A13A8B279444E7ED01E8C5E6`）；11 套离线回归（`test_version_badge` 42/0、`test_hybrid_and_midrun_join` 36/0、`test_cultist_past_ffa` 8/8、`test_cultist_selection` 9/9、`test_settlement_flow` 6/6、`test_settlement_styles` 18 项、`test_reconnect_identity_retirement` 58/0、`test_past_scene_wire` 284 项、`test_past_scene_outcome` 54/0、`test_teammate_presentation_offline` 27/0、`test_active_item_authority` 20/0）全部通过；**本版本尚未执行实机联机复测**，未部署至本地插件目录；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=46` 上传 asset 110（`EtG-Multiplayer-v0.392.0.zip`，`3,081,545` B，SHA256 `8C92C0298030741F0BBDD6BFFA532C038B37ACD2B7B0311FB3246FC34AA348B7`）、asset 111（`EtG-Multiplayer-v0.392.0-full-20261206.zip`，`3,677,319` B，SHA256 `036D854C98EC8F86EE723B133E1ED4DCC59C92BF57D4A1A4606DD165CFAC1C71`）与 asset 112（`ouya_1-EtgMultiplayerMod-0.392.0.zip`，`3,157,118` B，SHA256 `7A531715ED4C8263712BB17AA2FE8521B1233E906FCA347BB3DF3174E9B6009F`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-06 v0.391.2正式发行

- 覆盖自 `v0.391.1` 起合入的 **#2188**（针对实机日志 `20261206-5` 修复三项问题：1) `TryDestroySecretRoomDuplicateCandidate` + `room.hierarchyParent.GetComponentsInChildren<PickupObject>(true)` 清理队友远距未激活隐藏房预置拷贝并延后 `clientSweptSecretRooms` 标记，解决 P2 捡完钥匙/护甲后原地残影；2) `ClientGunDepletionChestPrefix` 为客机方向键武器宝箱挂载 `NpcPersonalRewardSource`，防止开出掉落物被 `drop-escrow` 销毁；3) 新增 `RoomClearRewardChestTranspiler` / `RoomClearRewardChestSpawn` 同步清房奖励宝箱并在 `DrillParticipantsDistance` 过滤非目标房队友，解决主机用电钻后被困电钻房间），兼容代保持 **391 / wire255**（与 `v0.391.0`、`v0.391.1` 互通），tag `v0.391.2` 固定 `56cd340cd2f15a944951acce7459d38f54f4eb10`。[发布说明（大白话版）](RELEASE-v0.391.2.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.391.1/EtG-Multiplayer-v0.391.1-full-20261206.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,120,896` B，SHA256 `AF4F6A71D302CBE15F45C42CB168E3405BE6D9E1E2ED51863B751DF9820153FB`）；离线回归 `test_version_badge`（42/0）、`test_playtest_20261201_regressions`（34/0）、`test_mastery_hidden_floor`、`test_npc_jail_key`（23/109）与 `test_reward_passive_consumers`（58/0）及 CLR 运行时 IL/钻房校验通过；**本补丁尚未执行实机联机复测**，未部署至本地插件目录；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=45` 上传 asset 107（`EtG-Multiplayer-v0.391.2.zip`，`3,074,665` B，SHA256 `B2F24365A90FD44C82F294E8C0D3BE8BFE78B63C7CE3BC8385D9783E12FDAFFF`）、asset 108（`EtG-Multiplayer-v0.391.2-full-20261206.zip`，`3,670,439` B，SHA256 `C2D567D7B04C13417A723173D41753066293F163ACE2D724945AE1E995CEF5F7`）与 asset 109（`ouya_1-EtgMultiplayerMod-0.391.2.zip`，`3,206,489` B，SHA256 `8F9A8CC605FC110A61D7A982E84C1D4CA607A3A0FDBE297A9BF1081C05D50944`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-06 v0.391.1正式发行

- 覆盖自 `v0.391.0` 起合入的 **#2187**（针对实机日志 `20261206-4` 中途加入无武器/切枪卡死问题：新增 `FoyerProcessPlayerEnteredPrefix` 拦截离厅/切层期间的 `HandleFrameDelayedEnteredFoyer` 重锁 `ForceNoGun`、新增 `CheckClientPlayerReadyForFloorLoad` / `OnClientFloorNativeReady` / `UnlockDepartedFoyerGuns`、新增 `CommitDirectHostPickup` 将 `GrantMidRunFloorCatchUp` 补偿武器直接发放到加入玩家背包，不再掉落地面），兼容代保持 **391 / wire255**（与 `v0.391.0` 互通），tag `v0.391.1` 固定 `e66b9bf9cad1775815c83ab84006c3bed306ac70`。[发布说明（大白话版）](RELEASE-v0.391.1.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.391.0/EtG-Multiplayer-v0.391.0-full-20261206.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,118,336` B，SHA256 `2AF43781E815CE8863837A302B57F19B9B7522C00672CB72B103AFF4D55E38AF`）；离线回归 `test_hybrid_and_midrun_join`（30/0）、`test_cultist_past_ffa`（8/0）、`test_version_badge`（42/0）通过；**本补丁尚未执行实机联机复测**（已按用户指示部署至本地游戏 `BepInEx\plugins\`）；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=44` 上传 asset 104（`EtG-Multiplayer-v0.391.1.zip`，`3,073,397` B，SHA256 `980AF47DAE3E3B8BCB2356F30DBCFE024E34CF813D1969863788B3BF118E19E7`）、asset 105（`EtG-Multiplayer-v0.391.1-full-20261206.zip`，`3,669,171` B，SHA256 `661EB16D9E2576408CA3DEE122C2C1EB5B9E1B5E571AD601F40F1940E4482617`）与 asset 106（`ouya_1-EtgMultiplayerMod-0.391.1.zip`，`3,152,226` B，SHA256 `EC83361900B20344C2B3184A352ED32C91037EFE131CB49348A65112BCA674D5`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-06 v0.391.0正式发行

- 覆盖自 `v0.390.5` 起合入的 **PR #2186**（异教徒大厅选角、单人终点拦截与 2–4 人同场混战异教徒过去完整支持 + 4 项实机缺陷修复），兼容代升级为 **391 / wire255**（与 `v0.390.x` 不兼容），tag `v0.391.0` 固定 `69fd518026abb1f6e2c5e416c6d1776b2821ea4e`。[发布说明（大白话版）](RELEASE-v0.391.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.390.5/EtG-Multiplayer-v0.390.5-full-20261205.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly -NoDeploy` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,115,776` B，SHA256 `C1C788A8D8AA1071985CD1698142DBC719B8F4FAE7046DAE84940815ABF3B365`）；阶段 A/B 全量离线回归通过，**三端真实 `EtG.exe` LAN 实机验收通过（0 错误 0 异常）**；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=43` 上传 asset 101（`EtG-Multiplayer-v0.391.0.zip`，`3,074,129` B，SHA256 `0ADC904355EFD2C92589FD59DF0B66289DB0D8FCA35C02029BFEC70DED1184BA`）、asset 102（`EtG-Multiplayer-v0.391.0-full-20261206.zip`，`3,669,903` B，SHA256 `B49DE485A4E741121C9649A0DBB52D591B878CA2BA40ABBC022F3E4C628440A0`）与 asset 103（`ouya_1-EtgMultiplayerMod-0.391.0.zip`，`3,151,144` B，SHA256 `A0C03F09D76D2AD7FF8A59A5F4BC58EEA41C67AE582C8C895D5E6F24A11A9BBE`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-05 v0.390.5正式发行

- 覆盖自 `v0.390.4` 起合入的 **PR #2185**（`#2180`–`#2184` 修复 Blasphemy 防护闪光客机消弹误杀已反射弹丸、武器帧事件音效回环吞音、影子换弹预输入误挥砍/PhaseSlash脉冲/空池VFX计数、鼠王捕鼠夹重连重放及离线测试夹具），兼容代保持 **390 / wire255**（与 `v0.390.0`～`v0.390.4` 兼容），tag `v0.390.5` 固定 `d053d2af4afa80f502a45b23382ec4b4cb1d004d`。[发布说明（大白话版）](RELEASE-v0.390.5.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.390.4/EtG-Multiplayer-v0.390.4-full-20261205.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,079,936` B，SHA256 `B668682ED2A1520D1A03108694D692FE2FD832289A4ED6CA834CB641CB34CD2C`）；核心 18 套离线回归 **18/18**、`test_blasphemy_guard_flash_fixes` **14/14**、`test_h4_weapon_failures` **63/63**、`test_dual_wield_operation_temp -Suite MeleePhase` **18/18** 与 `test_reflection_pause_retirement_temp -EarlyDeath`（57+23 候选与 14+4 基线负控）全部通过；**未执行实机联机验证**；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=42` 上传 asset 98（`EtG-Multiplayer-v0.390.5.zip`，`3,058,459` B，SHA256 `3693D89999D48FA451107AD9A9E739691E6C53128D5A75BAA8A188FF5220A495`）、asset 99（`EtG-Multiplayer-v0.390.5-full-20261205.zip`，`3,654,233` B，SHA256 `FFC7A7F949CFFDEE18CF45CBEC568C9215CF34E2B211609153BAA963CB39CB8A`）与 asset 100（`ouya_1-EtgMultiplayerMod-0.390.5.zip`，`3,188,692` B，SHA256 `D0B2BF4CB849834227E5D03AA062F56DB3CE8F5D0EC90E8EDDE82EBED639DBC2`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-05 v0.390.4正式发行

- 覆盖自 `v0.390.3` 起合入的 **PR #2179**（`#2178` 修复锁定 NPC 对话不可逆中断残留 `HasPlayerLocked`/输入/UI/相机/小地图锁、神龛对话与医生帐篷改由插件跟踪幂等租约并接入 `PlayerController.WarpToPoint` 传送前预清理、`ReleaseStaleTalkPartner` 孤立 `IsTalking` 与同房 `TalkingState.None` 让位、以及直接赋值 `TalkingPlayer` 释放前任未锁定关联），兼容代保持 **390 / wire255**（与 `v0.390.0`～`v0.390.3` 兼容），tag `v0.390.4` 固定 `55229149be1346142a04ca195d76f6f7feda4fa3`。[发布说明（大白话版）](RELEASE-v0.390.4.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.390.3/EtG-Multiplayer-v0.390.3-full-20261205.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,079,424` B，SHA256 `EF78B867DD05B9E1F2A1777EAC22DB3CDB2BA39434B9341A6B2B92DB7AA8CF65`）；核心 18 套离线回归 **18/18**、`test_npc_conversation_locks` **78/0（18 变异全拦截）**、`test_npc_talk_admission` **117/0（11 变异全拦截）** 与 `test_npc_coop_fixes` 9 组回归全部通过；**未执行实机联机验证**；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=41` 上传 asset 95（`EtG-Multiplayer-v0.390.4.zip`，`3,057,984` B，SHA256 `AB33CC481214EA957E1B030DEDE3D2C84FFBD8C16754712A69E07D6638D797D3`）、asset 96（`EtG-Multiplayer-v0.390.4-full-20261205.zip`，`3,653,758` B，SHA256 `71DC07594ED53A80D600CFE8F5021E06E3020D7DF06F3CA186FAECC09F8CA99E`）与 asset 97（`ouya_1-EtgMultiplayerMod-0.390.4.zip`，`3,149,699` B，SHA256 `1FE0F1AEFBFDE54A963B7CBDE34204BAB4930B575D06985D67A1B0F3CC2E44F7`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`，并已核对 `README.md` 首页下载链接与 Gitea 回读完全一致。

## 2026-12-05 v0.390.3正式发行

- 覆盖自 `v0.390.2` 起合入的 **PR #2177**（`#2176` 左侧掉落/NPC 图鉴支持 `F8` 一键开关、`F9` 开关与原生键盘第 5 项改键，并接入基于中文 Wiki「分类-NPC」精炼的 37 条 3~5 行 NPC 实战要点与 `BaseShopController` 枚举优先识别），兼容代保持 **390 / wire255**（与 `v0.390.0`～`v0.390.2` 兼容），tag `v0.390.3` 固定 `5653bb642b512fb2fb6481121dfcd3046ec00cd0`。[发布说明（大白话版）](RELEASE-v0.390.3.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（从 `build/release-v0.390.2/EtG-Multiplayer-v0.390.2-full-20261205.zip` 继承）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.390.2/EtG-Multiplayer-v0.390.2-full-20261205.zip`。全量编译 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,073,792` B，SHA256 `859EE6F9F0E027CDB71A42A66D9C70C58638FAF55C1A9E8A6EF3D6BF60A13213`）；核心 18 套离线回归 **18/18**、`NpcWikiCatalogTests`（37 条）、`test_key_binding_navigation`（45/0）、`test_dropinfo_layout`（39/0）、`test_dropinfo_cycle_hint` 与 `test_version_badge`（42/0）全部通过；**未执行实机联机验证**；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=40` 上传 asset 92（`EtG-Multiplayer-v0.390.3.zip`，`3,055,258` B，SHA256 `DDE1D1C0534099E72663BD5CD9273794297F516A86D7C04D12CA898182C9457E`）、asset 93（`EtG-Multiplayer-v0.390.3-full-20261205.zip`，`3,651,032` B，SHA256 `19B0CEFF8E61CF265CB541B787F286F1DF0C86BBFC233BF240E26F2C624908C8`）与 asset 94（`ouya_1-EtgMultiplayerMod-0.390.3.zip`，`3,184,815` B，SHA256 `6CAFBD2A6D378129DB981CD9E12D5CA8FD22607AB27E995FA07777E5DE197C59`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`。

## 2026-12-05 v0.390.2正式发行

- 覆盖自 `v0.390.1` 起合入的 **PR #2175**（`#2174` 修复非锁定对话 NPC 随房间禁用时未清理 `TalkingPlayer` 导致后续在铁匠等 NPC 按 `E` 被 `NpcTalkAdmissionPrefix` 静默拦截：`TalkDoerLite.OnDisable` 非锁定释放 + `ReleaseStaleTalkPartner` 对已销毁/非锁定失活/非锁定 `Passive` 对象自愈让位 + 1.0 秒节流诊断日志与 6 项回归测试），兼容代保持 **390 / wire255**（与 `v0.390.0`、`v0.390.1` 兼容），tag `v0.390.2` 固定 `77584f724d0ec77c049ff321f8837f8913b24169`。[发布说明（大白话版）](RELEASE-v0.390.2.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.390.1/EtG-Multiplayer-v0.390.1-full-20261205.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,046,656` B，SHA256 `DEE0DDC1D1E4C297949358EDEFB39A548C91EEF147D5E8F6BE33D559DD85804E`）；核心 18 套离线回归 **18/18**、`test_npc_talk_admission` **111/0（11 变异全拦截）** 与 `test_npc_conversation_locks` **74/0（18 变异全拦截）** 全部通过；**未执行实机联机验证**；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=39` 上传 asset 89（`EtG-Multiplayer-v0.390.2.zip`，`3,044,482` B，SHA256 `5CB9F389A5053F2BCC6FCEE1CB3617D73ED6B52672C9F42F191C0ED2FD162847`）、asset 90（`EtG-Multiplayer-v0.390.2-full-20261205.zip`，`3,640,256` B，SHA256 `D9152851AB258993708ACE162B076E69319E4DA0DD4C673AFB62640090B56D2B`）与 asset 91（`ouya_1-EtgMultiplayerMod-0.390.2.zip`，`3,133,961` B，SHA256 `F912F489572070D969B4E7410A02A8B7F08A71D49C8C7165148E38866E47B1B9`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`，并已核对 `README.md` 首页下载链接与 Gitea 回读完全一致。

## 2026-12-05 v0.390.1正式发行

- 覆盖自 `v0.390.0` 起合入的 **PR #2172**（`#2171` `EtgMultiplayerSteamBridge.SteamSocketsBridgeRoot()` 优先读取插件同级 `etgm_native/`、缺失时回退 `BepInEx/plugins/etgm_native/`，兼容 Thunderstore / r2modman 插件子目录安装）并首次在 Release 附带 Thunderstore 标准包 `ouya_1-EtgMultiplayerMod-0.390.1.zip`（含 `256x256` 正式 Logo `icon.png`）；兼容代保持 **390 / wire255**（与 `v0.390.0` 兼容），tag `v0.390.1` 固定 `091ea83c72b5e867b063a88ec759cdecee755a14`。[发布说明（大白话版）](RELEASE-v0.390.1.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.390.0/EtG-Multiplayer-v0.390.0-full-20261205.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,044,096` B，SHA256 `844D5932D37D2D74657A7A57381BF4682EFB770119F5AD5F1E15EE3F51DFD8CF`）；核心离线回归 `tools/build_and_verify.ps1` **18/18** 通过；**未执行实机联机验证**；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=38` 上传 asset 86（`EtG-Multiplayer-v0.390.1.zip`，`3,043,205` B，SHA256 `7F551B492AA9EC0A85A13B301C1C4B332D9F4E74D38483F42AA3A4DDC809959E`）、asset 87（`EtG-Multiplayer-v0.390.1-full-20261205.zip`，`3,638,979` B，SHA256 `D82243CE1D51A74D1F24276E57E9A996A889C67B7E370B04A2A69F2BF3F3BD6C`）与 asset 88（`ouya_1-EtgMultiplayerMod-0.390.1.zip`，`3,172,538` B，SHA256 `5690904AAA1EE19D5B820AECBC826EBCDD0142903628A8C4E8A3F795DFC09C25`），下载回读复验三包 SHA256 逐字节一致且双包 `Verify` 460/460 通过，`draft=false`、`prerelease=false`，并已核对 `README.md` 首页下载链接与 Gitea 回读完全一致。

## 2026-12-05 v0.390.0正式发行

- 覆盖自 `v0.389.0` 起按 Batch 1 → 4 顺序以 merge commit 合入的 4 个 PR：**PR #2167**（`#2163` Batch 1 变形枪影子同步、`Gun.ClearBeams()` + 残留射线 `DestroyBeam()` 清理、`m_moduleData` 补键与夹具真投影）、**PR #2168**（`#2164` Batch 2 过去场景 `0xF5` `MinChangeIntervalSeconds = 0.10f` 节流、`PastSceneWire` 栈上 `ByteReader`/`Buffer.BlockCopy` 零拷贝解码、5 段 `GhostProfile` 与 `enemy cache:` 日志去重）、**PR #2169**（`#2165` Batch 3 `EtgMultiplayerBossRushDrops.cs` 客机每层首枪硬保底/跨槽位软优先分配与 `FloorRewardManifest.GetNextBossReward` 9 基座越界防护）、**PR #2170**（`#2166` Batch 4 `EtgMultiplayerFoyerBossRush.cs` 与 `MsgFoyerShortcutSync (0xC5)` 大厅电梯双向同步、`EnumeratorMoveNext` Transpiler 保护本地 `lastUsedShortcutTarget`、协议兼容代 **389 → 390** 与版本 `0.389.0 → 0.390.0`，不向后兼容旧客户端），兼容代 **390 / wire255**，tag `v0.390.0` 固定 `5d79fe0c8941123d3904c9dff0c7ddd42e58a208`。[发布说明（大白话版）](RELEASE-v0.390.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.389.0/EtG-Multiplayer-v0.389.0-full-20261204.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,043,584` B，SHA256 `9F8FEBAF9BC41C4E4AC3F67C832DDF5DD544EC8421EE1B97EB0A705A800696AB`）；4 个 PR 均通过 18 套核心离线回归 **18/18** 及对应批次专项测试；**未执行实机联机验证**；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=37` 上传 asset 84（`EtG-Multiplayer-v0.390.0.zip`，`3,045,090` B，SHA256 `BDA267737FBB462B83D570BE0BAD1F8B73134FE8C659AE856B1926D0349CCAB1`）与 asset 85（`EtG-Multiplayer-v0.390.0-full-20261205.zip`，`3,640,864` B，SHA256 `CDC326162BC60334825FB76BF4B31C16E462E5DBA994A8B7CA643741FD3B0927`），下载回读复验 SHA256 逐字节一致且 `Verify` 460/460 通过，`draft=false`、`prerelease=false`，并已核对 `README.md` 首页三条链接与 Gitea 回读完全一致。

## 2026-12-04 v0.389.0正式发行

- 覆盖自 `v0.388.9` 起按依赖顺序以 merge commit 合入的 7 个 PR：**PR #2155**（第一轮审查修复 B1–B4/H2/H3/M1/M5 及 `boss_boarding_ownership` 夹具同步）、**PR #2156**（第二轮审查修复 R1–R5）、**PR #2157**（机制 B `DeferredRewardLedger`）、**PR #2158**（机制 C 阶段 1 金币通告队列/每帧预算/HOL 唤醒）、**PR #2159**（协议兼容代 **388 → 389** 与版本 `0.388.9 → 0.389.0`，不向后兼容旧客户端）、**PR #2160**（机制 A Channel A 拟态清壳）、**PR #2161**（机制 C 阶段 2 38B 滑动水位与 `RemovePeerAndRetire` 收口），兼容代 **389 / wire255**，tag `v0.389.0` 固定 `25596be66a0ce93d7ce5ade03be16cf041ae1d61`。[发布说明（大白话版）](RELEASE-v0.389.0.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.388.9/EtG-Multiplayer-v0.388.9-full-20261204.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,023,616` B，SHA256 `62E059B7E6332F271E57DB54B92480CD18A2850BEBD5C9BF1292E0BA55B67EE8`）；全部 7 个 PR 均通过 18 套核心离线回归 **18/18**，专项测试（`test_deferred_reward_ledger` 26/0、`test_minigame_authority` 113+137、`test_gunsling_deferred_drop` 13 controls、`test_coin_announce_c1` 14/0、`test_coin_announce_2136` 39/0、`test_cross_session_coin_reset` 11/0、`test_three_player_mimics` ALL PASSED、`test_version_badge` 42/0）全部通过；**未执行实机联机验证**；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=36` 上传 asset 82（`EtG-Multiplayer-v0.389.0.zip`，`3,035,700` B，SHA256 `D2A2AABB0D5D6E33772B4B18799C8C2B5DAE22A9EBEE88BF7D0A0D0DC3183D3B`）与 asset 83（`EtG-Multiplayer-v0.389.0-full-20261204.zip`，`3,631,474` B，SHA256 `C1ACC384BD0005F8412C749995A640F1F030B0AED87820A50845224F77F1CD8A`），下载回读复验 SHA256 逐字节一致且 `Verify` 460/460 通过，`draft=false`、`prerelease=false`，并已核对 `README.md` 首页三条链接与 Gitea 回读完全一致。
## 2026-12-04 v0.388.9正式发行

- 覆盖自 `v0.388.8` 起合入的 **PR #2125**（`#2123` Batch H1）、**PR #2126**（`#2124` Batch H2）、**PR #2134**（`#2127` Batch H3）、**PR #2133**（`#2128` Batch H4）与 `fcd751c2`（跨批测试桩对齐），兼容代 **388 / wire255**，tag `v0.388.9` 固定 `0ddb62120e56a67c8ce59ebc34c928a689cb5709`。[发布说明（大白话版）](RELEASE-v0.388.9.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.388.8/EtG-Multiplayer-v0.388.8-full-20261203.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`）；打 tag 前 18 套离线回归 **18/18** 与 `test_version_badge.ps1`（42/0）通过；合后 **34/34** 跨批回归全绿（基线 `#2129`–`#2132` 保持开放）；1–6 层带战斗双开实机 `build/real-play-h1h4-floorprog6-20261204-090920`（`native/result.json` `status: PASS`，双端 6 层指纹/布局/Goop 检查点一致，0 NRE / 0 异常 / 0 `DOOR: unresolved=1`，0 残留 `EtG.exe`）及 `Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=35` 先以 `draft=true`、`prerelease=false` 创建并上传 asset 80（`EtG-Multiplayer-v0.388.9.zip`，`3,026,290` B）与 asset 81（`EtG-Multiplayer-v0.388.9-full-20261204.zip`，`3,622,064` B），下载复验 SHA256 一致后再公开并核对 `README.md` 首页三条链接完全一致。

## 2026-12-03 v0.388.8正式发行

- 覆盖自 `v0.388.7` 起合入的 **PR #2121**（`#2120` Batch E）、**PR #2122**（`#2119` Batch F）、`d13d689d`（Phase 1 增量 `_Rooms` 场景 `InteractableLock` 索引与 Abbey 下水道实机通）、`30d1f1d8`（第 6 层切层客户端 `MovingPlatform.OnDestroy` + `SupportingPlatforms` 清理）与 `2ca264f3`（Batch G 6 层 Bullet Hell 实机探针增强），兼容代 **388 / wire255**，tag `v0.388.8` 固定 `f85b2a5f644d8f3ef560643ebe3ad54e56892405`。[发布说明（大白话版）](RELEASE-v0.388.8.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.388.7/EtG-Multiplayer-v0.388.7-full-20261203.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`）；打 tag 前 18 套离线回归 **18/18** 与 `test_version_badge.ps1`（42/0）通过；1–6 层双开实机 `build/real-play-floorprog6-g-r11`（`result.json` `status: PASS`，1–6 层双端指纹/布局/Goop 检查点一致，0 异常，0 `DOOR: unresolved=1`，0 残留 `EtG.exe`）及 `Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过（`test_floor_progression_native.ps1:381` 在 `r11` 后补齐第 5 层 `bullet-hell` 检查并完成 AST + 离层日志回放验证）。
- Release `id=34` 先以 `draft=true`、`prerelease=false` 创建并上传 asset 78（`EtG-Multiplayer-v0.388.8.zip`，3,014,686B）与 asset 79（`EtG-Multiplayer-v0.388.8-full-20261203.zip`，3,610,460B），下载复验通过后再公开并核对 `README.md` 首页三条链接完全一致。

## 2026-12-03 v0.388.7正式发行

- 覆盖自 `v0.388.6` 起合入的 **PR #2113**（`#2111` Batch A）、**PR #2114**（`#2112` Batch B）、**PR #2117**（`#2115` Batch C）与 **PR #2118**（`#2116` Batch D），兼容代 **388 / wire255**，tag `v0.388.7` 固定 `184e81667b40cf02df3d6151de0424debbb3d143`。[发布说明（大白话版）](RELEASE-v0.388.7.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.388.6/EtG-Multiplayer-v0.388.6-full-20261203.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误；Cecil 47/47 `reflect_ops=0`；18 套离线回归、`test_version_badge.ps1`（42/0）、`test_publicized_hotpaths.ps1`、双开 3,120 帧战斗（`build/real-play-batch-cd-e1768380`）及 `Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=33` 先以 `draft=true`、`prerelease=false` 创建并上传 asset 76（`EtG-Multiplayer-v0.388.7.zip`，3,009,511B）与 asset 77（`EtG-Multiplayer-v0.388.7-full-20261203.zip`，3,605,285B），下载复验通过后再公开并核对 `README.md` 首页三条链接完全一致。

## 2026-12-03 v0.388.6正式发行

- 覆盖自 `v0.388.5` 起合入的 **PR #2110**（Fixes `#2109`：Publicized `Assembly-CSharp.dll` + 6 大核心热点文件去反射），兼容代 **388 / wire255**，tag `v0.388.6` 固定 `8f69aa7c0e55b6b85e65e3ae9099bbcde3a49e3c`。[发布说明（大白话版）](RELEASE-v0.388.6.md)。
- 原生桥沿用 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.388.5/EtG-Multiplayer-v0.388.5-full-20261203.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误；打 tag 前 `test_version_badge.ps1`（42/0）与 `test_sewer_perf_latency_fix.ps1`（27/0）、18 套离线回归、双开 3,120 帧战斗及 `Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=32` 先以 `draft=true`、`prerelease=false` 创建并上传 asset 74（`EtG-Multiplayer-v0.388.6.zip`，3,004,435B）与 asset 75（`EtG-Multiplayer-v0.388.6-full-20261203.zip`，3,600,209B），下载复验通过后再公开并核对 `README.md` 首页三条链接完全一致。

## 2026-12-03 v0.388.5正式发行

- 覆盖自 `v0.388.4` 起合入的 **PR #2107**（Closes `#2105`）与 **PR #2108**（Closes `#2106`），兼容代 **388 / wire255**，tag `v0.388.5` 固定 `85fbafa765e7b4c84508021b872778f703491bfb`。[发布说明（大白话版）](RELEASE-v0.388.5.md)。
- 原生桥升级为 ABI 5 / `buildId=2026120301`（`build/bridge-2106-014704/etgm_steamnet_bridge.dll`）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026120301`，`PreviousFullZip` 传 `build/release-v0.388.4/EtG-Multiplayer-v0.388.4-full-20261202.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误；打 tag 前复验与 `Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=31` 先以 `draft=true`、`prerelease=false` 创建并上传 asset 72（`EtG-Multiplayer-v0.388.5.zip`，3,007,478B）与 asset 73（`EtG-Multiplayer-v0.388.5-full-20261203.zip`，3,603,252B），下载复验通过后再公开并核对 `README.md` 首页三条链接完全一致；已明示旧安装必须同时替换 `etgm_native/`。

## 2026-12-02 v0.388.4正式发行

- 覆盖自 `v0.388.3` 起合入的 **PR #2104**（Fixes `#2103`），兼容代 **388 / wire255**，tag `v0.388.4` 固定 `eb4dd333cfdedd7e16bb2ca76a16353add905b5c`。[发布说明（大白话版）](RELEASE-v0.388.4.md)。
- 原生桥沿用 ABI 5 / `buildId=2026112704`（未重建）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026112704`，`PreviousFullZip` 传 `build/release-v0.388.3/EtG-Multiplayer-v0.388.3-full-20261202.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误；`test_personal_spilled_coin.ps1`（42/0）、`test_version_badge.ps1`（42/0）、3,120 帧 `FrameTimingPair Combat` 0 异常与 `Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=30` 先以 `draft=true`、`prerelease=false` 创建并上传 asset 70（`EtG-Multiplayer-v0.388.4.zip`，2,981,777B）与 asset 71（`EtG-Multiplayer-v0.388.4-full-20261202.zip`，3,577,551B），下载复验通过后再公开并核对 `README.md` 首页三条链接完全一致。

## 2026-12-02 v0.388.3正式发行

- 覆盖自 `v0.388.2` 起合入的 **PR #2093**（#2091）、**PR #2094**（#2092）、**PR #2098**（#2095）、**PR #2100**（#2096）与 **PR #2102**（#2097），兼容代 **388 / wire255**，tag `v0.388.3` 固定 `fc6b69032de7d63ebbd2174c2dab1437c66841bd`。[发布说明（大白话版）](RELEASE-v0.388.3.md)。
- 原生桥沿用 ABI 5 / `buildId=2026112704`（未重建）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026112704`，`PreviousFullZip` 传 `build/release-v0.388.2/EtG-Multiplayer-v0.388.2-full-20261202.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误；回归测试 `32/0`、`25/0`、`10/0`、`12/0`、`42/0` 与 `Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=29` 先以 `draft=true`、`prerelease=false` 创建并上传 asset 68（`EtG-Multiplayer-v0.388.3.zip`，2,981,915B）与 asset 69（`EtG-Multiplayer-v0.388.3-full-20261202.zip`，3,577,689B），下载复验通过后再公开并核对 `README.md` 首页三条链接完全一致。

## 2026-12-02 v0.388.2正式发行

- 覆盖自 `v0.388.1` 起合入的 **PR #2086**（#2082–#2085）与 **PR #2090**（#2087–#2089），兼容代 **388 / wire255**，tag `v0.388.2` 固定 `6796f54e8c1eb1518b3295ba3bcb1689c14f0c33`。[发布说明（大白话版）](RELEASE-v0.388.2.md)。
- 原生桥沿用 ABI 5 / `buildId=2026112704`（未重建）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026112704`，`PreviousFullZip` 传 `build/release-v0.388.1/EtG-Multiplayer-v0.388.1-full-20261201.zip`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误；回归测试 `32/0`、`25/0`、`42/0` 与 `Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=28` 先以 `draft=true`、`prerelease=false` 创建并上传 asset 66（`EtG-Multiplayer-v0.388.2.zip`，2,953,496B）与 asset 67（`EtG-Multiplayer-v0.388.2-full-20261202.zip`，3,549,270B），下载复验通过后再公开并核对 `README.md` 首页三条链接完全一致。

## 2026-12-01 v0.388.1正式发行

- 修复 `v0.388.0` 混联大厅显示与进 1 层阻塞并补全完整中英文本地化，兼容代 **388 / wire255**，tag `v0.388.1` 固定 `b3bdbf90ee918b1c713c400400071ff99a756b30`。[发布说明](RELEASE-v0.388.1.md)。
- 原生桥沿用 ABI 5 / `buildId=2026112704`（未重建）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026112704`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=27` 先以 `draft=true`、`prerelease=false` 创建并上传 asset 64（`EtG-Multiplayer-v0.388.1.zip`，2,944,775B）与 asset 65（`EtG-Multiplayer-v0.388.1-full-20261201.zip`，3,540,549B），下载复验通过后再公开并核对 `README.md` 首页三条链接完全一致。

## 2026-12-01 v0.388.0正式发行

- 关联功能票 **#2079**（LAN+Steam 双栈混联）、**#2080**（同层中途热加入，含跨局 `coinTerminals` 修复），兼容代 **388 / wire255**，tag `v0.388.0` 固定 `bb7da3d67d97a5b5afcdc00aa869165be092f4de`。上一整包依据 `v0.386.5` 下载件（`EtG-Multiplayer-v0.386.5-full-20261130.zip`），[累计说明](RELEASE-v0.388.0.md)覆盖自 `v0.386.5` 起至本版的全部合入与当前实现。
- 原生桥沿用 ABI 5 / `buildId=2026112704`（未重建）；`Build`/`Verify` 均传 `-RequireBridgeBuildId 2026112704`。全量编译 `.\build_and_run.ps1 -BuildOnly` 0 错误（48 既有警告）；`Build` 468 项、本地 `Verify` 460 项、上传回读下载 `Verify` 460 项均通过。
- Release `id=26` 先以 `draft=true`、`prerelease=false` 创建并上传 asset 62（`EtG-Multiplayer-v0.388.0.zip`，2,937,545B）与 asset 63（`EtG-Multiplayer-v0.388.0-full-20261201.zip`，3,533,319B），下载复验通过后再公开并核对 `README.md` 首页三条链接完全一致。离线门禁通过，**真实 Steam + LAN 混联与中途热加入尚未实机联机验收**，本机未永久部署正式插件。

## 2026-11-27 v0.383.0测试发行

- 默认 Sockets 测试候选（#1926 / PR #1927 合入 `2b2ff49b`），兼容代 383 / wire 255，上一实际发行 v0.378.0 / Release17 / tag `122ffb8c`。[累计说明](RELEASE-v0.383.0.md)覆盖 378 至 383 之间合入的 60 个 PR：Steam 9a–9d 与默认切换至 `SteamSockets`（`t=sns2`，支持 `-etgm-steam-backend p2p` 显式回退）、四席协作信号、掉线保座可选暂停、原生进房封门、射手接触框、检查点整份 Deflate、弹丸短记录与多处热点分配治理。
- **本版重建 ABI 5 原生桥**：`buildId` 由 `2026112601` 升至 `2026112704`，ABI 4→5，31 个导出，x64 PE32+ `/MT`（263,168 字节，无动态 CRT 依赖）。`Build`/`Verify` 均强制传 `-RequireBridgeBuildId 2026112704`。宿主用私有 TEMP MSVC 14.44 + Windows SDK 10.0.26100 + Steamworks SDK 165 构建。
- 完整 660 源 0 错 48 既有警告（新增警告 0）；`Build` 468 项、本地 `Verify` 460 项及独立只读校验（15 个继承文件与双包产物同哈希）均通过。恢复格式维持 HCP17/CJ18/NPC2，378/383 不能混连；降级须全员恢复旧插件、旧桥与升级前恢复资料。正式 271 不变，不部署、不实机。[发行证据](evidence-release383-20261127/verification.md)。

## 默认 Sockets 测试候选双包规则（已随 v0.383.0 落地）

为候选与本版及后续发行构建双包时，插件与桥是一次升级：Build 显式给出本版 x64 桥 DLL 及其 `.dll.build.txt`，上一发行整包只提供仍适用的加载器、运行库和许可，不能替代本版桥。插件升级包在根 DLL 旁携带整个 `etgm_native/`；整包把相同布局放到 `BepInEx/plugins/` 下。Verify 应分别检查两个 ZIP 中的桥与 stamp，不能因未传可选参数就接受缺桥升级包。当前要求 ABI 5、buildId `2026112704`。DLL 的 PE ImageVersion 直接记录构建号，包检查还要从包内插件读取 `SteamGameBridge.RequiredBuild` 并核对，不执行 ZIP 内的代码；同 ABI 的旧桥、同为 383 但默认 Legacy 的旧插件均不匹配。

## 2026-11-26 v0.378.0测试发行

- #1804，兼容代378/wire255，上一实际发行v0.348.0/Release16/tag`d1aa85f8`。[累计说明](RELEASE-v0.378.0.md)覆盖实际348发行至当前合入的123个PR：老鼠层/拳击、过去关卡与大体型Boss、机关陷阱、道具与协同、Goop恢复、战利品/结算/UI、NPC、性能。
- **本版重建原生桥**：范围内`3576f2e1`(#1604)让`EgmNet_ReceiveMessages`累计`bytesTruncated`，按`EGMT_BUILD_ID`注释约定把buildId由`2026112001`提到`2026112601`，ABI4不变，头文件未变。Build/Verify均传`-RequireBridgeBuildId 2026112601`。宿主无全局MSVC/SDK，用上一轮私有TEMP工具链经子进程环境构建；产物260,096字节、27导出、PE32+、仅KERNEL32/VERSION依赖。接收计数夹具54/0，基线`ae57c42d`负控2项指定失败。
- 完整642源0错49警告；Build458、本地Verify449通过。PR #1805 合入`122ffb8c`并固定tag`v0.378.0`；Release17显式draft/prerelease创建，上传asset44/45后重新下载复验449与独立17项通过才公开。恢复格式升至HCP17/CJ18（NPC2保持），348/378不能混用；降级须全员恢复旧插件、旧桥和升级前恢复资料。正式271不变，不部署、不实机。

## 2026-11-24 v0.348.0测试发行

- #1516，兼容代348/wire255，上一实际发行v0.336.0/Release15/tag`64575cb0`。[累计说明](RELEASE-v0.348.0.md)覆盖实际336发行至当前合入：敌人命中/状态权威十票、敌人与Boss表现、传输与性能、鼠锁口径与流程修复。
- 完整564源0错50警告，Build452、本地Verify443通过；tag`v0.348.0`固定`d1aa85f8`，Release16显式draft/prerelease创建，上传后下载双包再Verify443并独立检查，之后才公开为prerelease；asset42/43回读成立。
- 依据实际下载336整包，桥沿ABI4/buildId 2026112001，未重编。本版沿用HCP16/CJ17/NPC2，但兼容代已变，336/348不能混用；降级须全员恢复旧插件、桥和升级前恢复资料。正式271不变，旧失败/清理BLOCKED保留，未用WINDOW。

## 2026-11-23 v0.336.0测试发行

- #1408/PR1409，兼容代336/wire255，上一实际发行v0.335.0/Release14/tag`4c9eb0b6`。完整551源0错101警告，Build452、本地及下载后Verify各443通过，独立只读7/22条目与63资源过；Release15公开为prerelease，tag`v0.336.0`固定`64575cb0`。
- 发行范围含#1387/#1389/#1392/#1394/#1396及#1406；均源码合入、实机未验，全量敌人同步续。依据实际下载335整包，桥沿ABI4/buildId 2026112001，未重编。TEMP清理BLOCKED保，正式271不变。

## 2026-11-22 v0.335.0测试发行

- #1376/PR1377，兼容代335/wire255，Release14已公开为prerelease，tag`v0.335.0`固定`4c9eb0b6`。[累计说明](RELEASE-v0.335.0.md)覆盖实际330发行至当前合入；包内README/KNOWN-ISSUES/CHANGELOG用玩家可读表述。不部署、不运行游戏，实机未验。
- 用实际下载的v0.330.0整包作为上一输入；330→335无原生源码变化，沿用ABI4/buildId2026112001桥。HCP16/CJ17/NPC2格式号保持，但兼容代已变，330/335不能混用。
- 完整551源0错99警告；Build452、本地与下载后独立Verify443通过，两包63个嵌入资源、桥和产品DLL同源。草稿在创建、上传后、下载前和独核结束均回读，之后才公开；asset38插件包、asset39整包；记录提交`03022395`已同步，TEMP清理BLOCKED保留。
- 只证明源码、离线、完整编译和包检查，不代Unity/Steam/LAN/异地四人/像素/全流程。正式271不变，旧失败/清理BLOCKED保留，未用WINDOW。

## 2026-11-21 v0.330.0测试发行

- #1339/PR1340，兼容代330/wire255，Release13已公开为prerelease，tag`1a86def2`。[ELI5累计说明](RELEASE-v0.330.0.md)覆盖实际325发行至当前合入，包内README/KNOWN-ISSUES/CHANGELOG也用玩家可读表述。不部署、不运行游戏，实机未验。
- 上一整包实际下载自Release12/asset35；325→330无原生源码变化，沿用ABI4/buildId2026112001桥，不重编。托管548源0错100警告；Build452、本地/独立Verify443通过；上传后实际下载双包再Verify443、独立核心检查通过。
- Release13显式draft=true/prerelease=true，创建、上传、下载和独核结束均回读草稿，完成后公开为prerelease。两个附件asset36插件升级包、asset37 `full-20261121`整包；升级包根DLL与`etgm_native`一起复制。
- HCP16/CJ17/NPC2保持；更早HCP15不能直接给325/330续局，CJ17/NPC2新尾段对旧读取器不兼容。降级须恢复旧插件、桥和升级前恢复资料。65刀圈、539尸体弹、Owner/Agunim与旧FAIL/清理BLOCKED保留，总表不关。见[本版证据](evidence-release330-20261121/verification.md)。

## 2026-11-20 v0.325.0测试发行

- #1285，兼容代325/wire255。[累计说明](RELEASE-v0.325.0.md)覆盖实际321发行至当前合入。托管544源0错102警告；当前桥重新构建，保持既有ABI4与运行时加载契约，bridge buildId更新2026112001。不部署、不运行游戏。
- `tools/release_packages.ps1`的Build使用`NativeBridgeDll`/`NativeBridgeStamp`替换整包桥，同时把`etgm_native`放入根DLL升级包。Build和Verify都传`-RequireBridgeBuildId 2026112001`；其它依赖和许可仍来自实际Release11/asset33。插件升级时DLL与桥目录一起复制到`BepInEx/plugins/`。
- SDK头文件构建checker旧哈希门退役；桥加载器仍消费既有stamp的moduleBytes/moduleSha256等字段，该运行依赖保持，不新增发行哈希清单或字节身份验收。包检查只读取stamp元数据、PE导出、托管资源/依赖和ZIP内容语义；新桥运行未验。
- PR1286先合入，tag固定`4a4f1411`；Release12显式draft/prerelease创建，创建后、上传前、下载前后及独核结束均读到草稿。Build452、本地/独立及实际下载/独立Verify443通过后才公开，最终draft=false/prerelease=true，asset34/35与tag回读成立。见[本版证据](evidence-release325-20261120/verification.md)。旧321草稿偏差及S3未勾保持，不追认通过。实机未验、正式271不变，未用WINDOW。

## 2026-11-19 测试版 v0.321.0

- 产品0.321.0/compat321/wire255，Release11，draft=false/prerelease=true。关联#1256、PR1257已合，tag绑定main合入点`829d7fdb`；构建产品基线`a301d7a3`，仅发行文档不同。累计说明覆盖317以来14个产品PR及工具，见[RELEASE-v0.321.0.md](RELEASE-v0.321.0.md)。
- 现役私有构建532源、63PNG、18引用，0错102警告。依赖取实际Release10/asset31整包，生成插件升级包与`EtG-Multiplayer-v0.321.0-full-20261119.zip`首次安装整包，不取个人配置、不重编桥。
- 最终Build404，本地、独立本地及实际下载、独立下载Verify均396项通过；插件asset32、整包asset33。首版说明退回后重建，旧结果保留。[证据](evidence-release321-20261119/verification.md)。
- 先合入PR并固定tag。创建请求显式draft=true/prerelease=true，但上传前再次回读draft=false；立即PATCH恢复并确认草稿，之后才上传。实际下载及独立Verify完成后公开为测试版，最终标志/两个附件/tag均回读。短暂公开原因未断言，不称全程草稿，#1256 S3保持未勾；317旧偏差不改写。
- 本版不安装或启动游戏，正式插件仍271。包检查不代Steam、像素、双端时序和正常难度全流程。未用WINDOW。

## 2026-11-17 测试版 v0.317.0

- v0.317.0 / wire255 / compat317，Release10公开为draft=false/prerelease=true。发行Issue #1221、PR1222已合；tag`63421607`已随PR进入main，与合入树相同。发行始于11-17、11-18完成回读；不启动游戏或永久部署，本机正式安装仍271。
- 插件包 `EtG-Multiplayer-v0.317.0.zip` 为已有环境根DLL升级；`EtG-Multiplayer-v0.317.0-full-20261117.zip` 解压到游戏根，沿实际v0.315.0整包依赖。累计说明见[RELEASE-v0.317.0.md](RELEASE-v0.317.0.md)。
- 产品528源码、63资源、18引用完整编译0错误103警告；最终双包Build412项，本地复验403项，Gitea实际下载及独立下载件Verify各403项通过。asset30插件包、asset31整包；Release/tag/附件元数据已回读。静核曾拒绝累计说明遗漏，补齐后重建；早期上传/下载错误和tag处理记录保留。[证据](evidence-release317-20261117/verification.md)。不宣称实机验收。
- 317未修改HCP15/CJ17恢复格式。315加入CJ17可选团队水位，未支持该尾段的旧插件不能读取，回退使用升级前插件和恢复资料。旧失败、票面缺证与全量边界保持。
- 现役打包入口为 `tools/release_packages.ps1`；Gitea凭据只从用户级安全存储读取，不把二进制放Git。

发布操作审计：创建Release时POST遗漏draft/prerelease字段，Gitea默认先公开；发现后立即改回draft=true/prerelease=true，完成实际附件下载复核后才最终发布。该短暂公开如实留档，不表述为全程草稿；早期API/下载失败及tag处理见[发行证据](evidence-release317-20261117/verification.md)。

## 2026-11-16 当前测试发行

- v0.315.0 / wire255 / compat315，Release9，`draft=false / prerelease=true`；PR1160已合，tag绑定`709ba977a2539f950f877c97a6cbfd96101df33c`。本轮获发布授权，不启动游戏或永久部署，正式安装仍271。
- 插件包`EtG-Multiplayer-v0.315.0.zip`（asset28）用于已有环境的根DLL升级；整包`EtG-Multiplayer-v0.315.0-full-20261116.zip`（asset29）解压到游戏根，保12core、加载器/Doorstop、原生桥/stamp及许可。运行依赖沿实际Release8/asset27，不重编桥、不收个人配置。
- [累计说明](RELEASE-v0.315.0.md)覆盖上一v0.284.0以来武器/NPC/流程合入及六类独核纠正。CJ17新增可选团队水位，旧插件不能读新尾，回滚使用升级前资料。旧失败、原票勾选及全量缺口保持。
- 发行DLL构建源`76fab058`，526源码/63PNG/18引用、0错误103警告；其后仅测试/文档变化。最终双包Build399项、非实现者独立Verify391项、实际上传后下载Verify391项通过。发布前以draft上传并下载复核，再公开为测试版；回读tag目标、Release标志及两个附件成立。[证据](evidence-release315-20261116/verification.md)。这些检查不代Unity/Steam/LAN/像素/实机/全流程。
- 现役入口仍为`tools/release_packages.ps1` Build/Verify；不固定检查数，不新增哈希或逐字节身份清单。BUILD-INFO的产品版本、兼容代、wire必须各为唯一精确具名行。以下284及更早为不可改写的历史发行记录。

## 2026-11-15 上一测试发行

- v0.284.0 / wire255 / compat284，Release8，`draft=false / prerelease=true`；tag绑定`ed1d9f7f`，包含PR984四票、PR972及PR985发行工具/说明。发布获用户明确授权，不自动部署正式插件。
- 两种安装用途保持：`EtG-Multiplayer-v0.284.0.zip`（asset26）为根DLL升级包；`EtG-Multiplayer-v0.284.0-full-20261115.zip`（asset27）为游戏根整包。整包按用户要求使用`EtG-Multiplayer-v<版本>-full-<yyyyMMdd>.zip`，日期取该次发行日期。运行依赖与许可沿上一实际Release7/asset25，含12个core、加载器/Doorstop、原生桥及既有stamp，不取个人配置或重编桥。
- [累计说明](RELEASE-v0.284.0.md)覆盖v0.271.0标签`4da3863c`至本版全部合入，分产品、工具、既有/本轮证据和未验边界，保旧失败；不是只列当前会话。
- 发行DLL构建源`10280f18`，487源码/63资源/18引用、退出0、0错误102警告；本地双包395项、实际上传后下载双包387项检查通过。只检查ZIP流、安装布局、程序集/依赖元数据和说明，不代安装、Steam或产品实机。见[发行证据](evidence-release284-20261115/verification.md)。
- 现役入口`tools/release_packages.ps1`支持Build/Verify，要求独占输出和实际上一整包；Build的`-ReleaseDate yyyyMMdd`默认当天，重建旧版时显式传原发行日期。上传仍使用`tools/gitea_api.py`安全凭据及受控附件请求，上传后下载真实两个附件再验。不得新增SHA、逐字节、manifest或身份回执，不固定总条目数。
- 本机正式安装仍为271，原另授权部署见[记录](evidence-release271-20261113/deployment.md)。271的75项包检查及首轮换行失败保历史，见[上一版](RELEASE-v0.271.0.md)。下文为旧版纠正历史；双包用途/累计原则仍适用，旧SHA和“先部署再发行”不是当前前置。

## 2026-11-01 历史发布方式（双包与累计说明纠正）

- `0.151.0 / Rev151` 为测试版；现有 Release id6 和 tag `v0.151.0` 保持，tag仍指向 `a6b4111103817348d1b7cee723641901bd6ad894`。发行不等于本机永久部署，不增加 DeploySeq。
- 每版仍提供两种既有安装用途：**插件包根目录 DLL，只替换 `BepInEx/plugins/EtgMultiplayerMod.dll`；整包保 `BepInEx/core`、加载器和 `etgm_native`，解压到游戏根目录**。测试版身份不取消双包。首发四文件升级包缺整包且改变插件包安装形态，是本次发布遗漏，不是用户制定的新规范。
- 本版两个推荐附件为 `EtG-Multiplayer-v0.151.0-20261101.zip`、`EtG-Multiplayer-v0.151.0-full.zip`。插件包附README/已知问题/BUILD-INFO/累计CHANGELOG；整包另含12个core DLL、winhttp、Doorstop配置、原生桥/build stamp与第三方许可。运行库和桥取自v0.143.1实际整包；不重新编译、不宣称本轮验证Steam。
- 按2026-11-01修订，不再生成SHA256清单、逐字节/manifest身份回执；因此不沿用旧2/23固定条目或四附件数量。取消校验文件**不**意味着删掉运行库、整包用途或跨会话累计清单。既有原生桥build stamp保持。
- 累计说明必须以**上一发行标签commit到本版标签commit**为范围，读取实际Git合入记录及Gitea正文/评论；产品改动、夹具/工具进度、实际验收和失败缺证分列。不能只列当前会话，也不能把闭票合并或编译当完成。本版范围为 `v0.143.1@2bc7e7fb` → `v0.151.0@a6b41111`，完整说明见 [RELEASE-v0.151.0.md](RELEASE-v0.151.0.md)。
- 新包限定检查安装布局、每条压缩流可读性、包内版本/协议/嵌入资源、依赖元数据和中文说明；上传后下载两个实际附件再检查。此检查不是安装/启动或整体产品验收，不重跑旧原生。
- 原首发四文件包先保留并在正文标记被双包替代；不移动tag、不强推或改写旧失败。蛇王partial、血条failed和小怪未验收保持；本轮对应票+0。
- 更新同一Release正文、README、当前台账/状态/Goal及对应Issue正文、短评论。每轮清理下载副本与过时输入，保必要发行物/轻量结果，不触碰local保护拒绝或正式插件/资源/存档配置。
- 下文保留以前正式部署的历史流程；哈希、固定条目、旧API与冻结基线不是当前前置，双包安装用途和累计说明要求继续适用。

适用：每次**正式插件部署**（`BepInEx/plugins/EtgMultiplayerMod.dll` 被替换）后，跟一个 Gitea Release。
最近实践：v0.143.1（2026-10-28，首个 143 正式版；脚本与回执在 `build/release-0143-0/`）。

## 0. 版本规则

- 版本号 `0.<WireGen>.<DeploySeq>`：`WireGen = 协议 Rev`（当前 **143**），`DeploySeq` 为该 Rev 内正式部署序号（从 1 开始）。
- tag：`v0.<WireGen>.<DeploySeq>`（例 `v0.138.1`）；tag 指向当时 `origin/main` 的版本号 commit。
- 标题：`v<版本> — YYYY-MM-DD`；正式版**不勾 pre-release**（历史 V47 归档除外的 pre-release 保持原样）。

## 1. 前置（缺一不发）

- [ ] 部署回执：`build/release-<版本>/DEPLOY-RECEIPT-*.md`（含 HEAD、构建命令、BUILD_EXIT、sources/png/refs、部署前后 sha、备份路径、smoke、存档审计）。
- [ ] 正式插件 sha/字节与回执一致（独立 `Get-FileHash` 复算）。
- [ ] `origin/main` 含版本号 commit；`git status --porcelain -- src` 为空。
- [ ] 备份存在：新备份 `.bak-pre<版本>-<时间戳>` = 部署前值；保留上一版备份路径供回滚说明。
- [ ] 里程碑/总票仍 open 的（如 #23/#248/#272）不得写成“已修复/全通过”。

## 2. 打包

```powershell
# build/release/assets/：EtgMultiplayerMod.dll（部署件）+ SHA256SUMS.txt
Compress-Archive -Path build/release/assets/EtgMultiplayerMod.dll,build/release/assets/SHA256SUMS.txt `
  -DestinationPath build/release/assets/EtG-Multiplayer-v<版本>-<stamp>.zip -CompressionLevel Optimal
# 生成 <zip>.sha256（sha256sum 格式）
```

- **ZIP 必须**：`tools/gitea_api.ps1 -UploadFile` 只允许 `.zip`/`.sha256`（项目根内、非重解析点）；**DLL 不能直传**。不要为此放宽脚本，除非有明确授权与复核。
- 附件 = 插件包 ZIP + 同名 `.sha256`；另出整包 ZIP + 同名 `.sha256`（见 2b）。插件包内含 DLL + `SHA256SUMS.txt`。

## 2b. 双附件规则（2026-10-22 起）

每个正式部署发布**两个包**，二者插件 DLL 必须是同一文件（本批 `72A06BB4…`）：

| 包 | 条目 | 用途 | 内容 |
|---|---|---|---|
| 插件包 `EtG-Multiplayer-v<版本>-<stamp>.zip` | 2 | 只替换 DLL | `EtgMultiplayerMod.dll` + `SHA256SUMS.txt` |
| 整包 `EtG-Multiplayer-v<版本>-full.zip` | **23（固定）** | 可直接安装 | 见下 |

**整包固定 23 条清单**（沿 V47 形态）：

- `BepInEx/core/` **12 个 DLL**：`0Harmony`、`0Harmony20`、`BepInEx`、`BepInEx.Harmony`、`BepInEx.Preloader`、`HarmonyXInterop`、`Mono.Cecil`、`Mono.Cecil.Mdb`、`Mono.Cecil.Pdb`、`Mono.Cecil.Rocks`、`MonoMod.RuntimeDetour`、`MonoMod.Utils`（BepInEx 5.4.22；与 V47 包逐字节相同）；
- `winhttp.dll`、`doorstop_config.ini`；
- `BepInEx/plugins/EtgMultiplayerMod.dll`（本批部署件）；
- `BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll` + `.build.txt`（本批与 V47 相同 `948E0D45…`；若变更须在 BUILD-INFO 注明）；
- `README.txt`、`KNOWN-ISSUES.txt`、`BUILD-INFO.txt`（含版本/协议/构建源/校验值/未覆盖声明）、`SHA256SUMS.txt`（覆盖除自身外全部 22 个文件）、`RESOURCE-SHA256SUMS.txt`（63 个 PNG 资源，取自构建清单）、`SOURCE-SHA256SUMS.txt`（335 个源文件，取自构建清单）。

规则：

- **不改游戏目录**：整包只从部署目录/构建清单**读取**文件到 `build/release/full-package/`，再压缩；不回写、不替换游戏文件。
- 运行库/桥若与上一版逐字节相同，BUILD-INFO 记 `nativeBridgeNote=unchanged`；若不同必须写清差异与 sha。
- 两个 ZIP 各配同名 `.sha256`（sha256sum 格式）；Release 正文必须写“整包=可直接安装 / 插件包=只替换 DLL”。
- 插件包与整包必须同源同 DLL：打包后核对两包内 `EtgMultiplayerMod.dll` 的 sha256 一致。

## 3. 建 tag 与 Release（API）

```powershell
# tag（target=版本号 commit 的完整 sha）
./tools/gitea_api.ps1 -Method POST -ApiPath 'repos/admin/etg-multiplayer-mod/tags' `
  -Body @{ tag_name='v0.138.1'; target='<full sha>' }

# release
./tools/gitea_api.ps1 -Method POST -ApiPath 'repos/admin/etg-multiplayer-mod/releases' `
  -Body @{ tag_name='v0.138.1'; target_commitish='<full sha>'; name='v0.138.1 — 2026-10-22'; body=$body; draft=$false; prerelease=$false }

# 附件（Gitea 用上传文件名作资产名；不要加 ?name= —— 助手白名单不允许查询串）
./tools/gitea_api.ps1 -Method POST -ApiPath 'repos/admin/etg-multiplayer-mod/releases/<id>/assets' -UploadFile '<zip 路径>'
./tools/gitea_api.ps1 -Method POST -ApiPath 'repos/admin/etg-multiplayer-mod/releases/<id>/assets' -UploadFile '<zip>.sha256'
```

## 4. 正文五段（缺一不发）

1. **版本/协议**：`0.138.1`、`p138 / Rev 138`、**wire 是否变更**（零 wire 时明确“旧端仍可解析”）。
2. **安装与回滚**：DLL 放到 `BepInEx/plugins/`；回滚=覆盖 `.bak-pre<版本>-<stamp>`（给出完整命令）。
3. **校验值**：DLL sha256/字节、ZIP sha256/字节、构建源 `main=<sha>`、构建方式与 sources/png/refs。
4. **累计修复清单**：自上一个 Release（当前基线 `v0.9.6-p131-v47`）以来全部已关闭票，按主题/票号归类，标题+一句话结果；总票仍 open 的不计入“已修复”。
5. **验收边界与 UNCOVERED**：单 run、未覆盖轴、已知缺口与另票修复关系；再列本批 native 证据指针（路径/评论号/回执 sha）。

## 5. 发布后

- [ ] 回读 release：`tag_name/name/draft/prerelease/assets(name,size)` 与正文 `bytes/sha256`。
- [ ] 更新 `docs/current/RELEASES.md`（台账）并随文档提交入库；`docs/current/RELEASING.md`（本文件）同步。
- [ ] 在相关票（如被修复票/主线总票）只做“版本已含”注记，不强关仍 open 的总票。
- [ ] 失败时：不删除已上传资产以外的东西；若正文/附件有误，优先 PATCH 正文或补发勘误评论，保留审计痕迹。
