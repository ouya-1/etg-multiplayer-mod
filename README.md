# 挺进地牢四人联机 Mod

已有四人会话、IP/Steam联机、大厅与原生前厅、独立探索、战斗奖励、环境交互、倒地救援、重连和HUD/结算实现。**全部玩家可见机制与效果同步仍未完成**；有代码不等于全流程验收。

## 最新下载

[v0.392.3 正式发布 · 2026-12-07](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.392.3)。兼容代保持 **`392`**（**与 `v0.392.0` / `v0.392.1` / `v0.392.2` 完全兼容互通，与 `v0.391.x` 及更早版本不再互通**；玩法内包字节 **`255`**；原生网络桥接保持 **ABI 5（`2026120301`）**，与 `0.388.5`～`0.392.2` 相同）。

- **第一次安装**：下载[整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.392.3/EtG-Multiplayer-v0.392.3-full-20261207.zip)，退出游戏后解压到含 `EtG.exe` 的目录。整包会覆盖 `doorstop_config.ini`，自定义过请先备份。
- **已有 BepInEx**：下载[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.392.3/EtG-Multiplayer-v0.392.3.zip)。退出游戏，把包里的 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 目录一并覆盖替换到 `BepInEx/plugins/`（从 `v0.388.4` 或更早版本升级切勿只换 DLL）。
- **Thunderstore / r2modman**：下载[Thunderstore 标准包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.392.3/ouya_1-EtgMultiplayerMod-0.392.3.zip)（含 `256x256` 正式 Logo 与 `manifest.json`，支持插件子目录自动加载 Steam 原生桥接，可直接上传 Thunderstore 或在 r2modman 中本地导入）。

[本版大白话说明](docs/current/RELEASE-v0.392.3.md)（[上一版 v0.392.2 说明](docs/current/RELEASE-v0.392.2.md)）介绍了 **`v0.392.3`** 修复的三轮对抗审计实锤 15 项 P0/P1 联机缺陷（PR #2195）与合入后三轮复审 4 项边界回归（PR #2196，关联 #2194）：粘弹/流血/三愿/俄罗斯方块四类持续伤害 Buff 归属追踪与三级清理、地面积液客机写保护与 `goopTransformDepth` 导电递归守卫、无伤大师弹按玩家独立判定、宝箱重放防重入、电钻参与者 `Pixelator` 空值防护及 Steam 网络桥卸载复位 `TransportKind.None`（**已通过 12 套核心离线回归与隔离无头双端第一层同房实机战斗回归，双端 0 异常**），累计内容延续 `v0.392.2` / `v0.392.1` / `v0.392.0` / `v0.391.x` / `v0.390.x`：
- **7 项对抗审查池化/协议/复活/同步缺陷与 2 项池化清理收尾（v0.392.2，实机已并入 v0.392.3 回归）**：客机复用池化子弹差量还原穿墙位、预备弹提前回池恢复可见/碰撞、大厅捷径 `0xC5` 放行、中途加入等待态不把普通箱变复活箱、教徒过去决斗远端空响弹归属、剑反/反弹改作用域计数、硬拒绝停重连与连接态收紧（#2191 / PR #2192 + #2193）。
- **自绘全队结算面板鼠标可见修复（v0.392.1，实机待复测）**：接管 `GameCursorController.DrawCursor` 每帧保持系统鼠标可见并解锁窗口限制，退回大厅自动恢复（#2190）。
- **中途加入/异教徒过去/过去短过场与自绘结算（v0.392.0，实机待复测）**：修复重连身份误退役（冷却液灭火/丢弃）、Boss 战中途幽灵位置与移速、中途奖励单人直发、异教徒过去空手公平开局与剑弧受击闪白音效、~2 秒过去队列短过场与带装备图标全结局自绘结算（#2189）。
- **隐藏房残影/方向键宝箱/电钻卡房修复（v0.391.2，实机待复测）**：隐藏房客机拾取不再留假影子、客机方向键武器掉箱物品不再消失、清房宝箱电钻打完可正常离房（#2188）。
- **中途加入武器缺失与切枪卡死修复（v0.391.1，实机待复测）**：修复中途加入离厅/切层瞬间手上没枪且捡起地面武器也无法切换卡死，并将追赶补偿武器直接发放到加入玩家背包（#2187）。
- **异教徒大厅选角与 2–4 人同场混战异教徒过去（v0.391.0，已三端实机验收）**：裂隙大厅异教徒普通选角、单人终点拦截与 2–4 人同场混战异教徒过去完整支持（PR #2186，**已完成三端真实 `EtG.exe` LAN 实机验收**）。
- **Blasphemy 防护闪光消弹/帧事件音效/影子换弹与鼠王捕鼠夹修复（v0.390.5，实机未验证）**：修复客机消弹误杀已反射弹丸、武器帧事件音效回环吞音及鼠王房捕鼠夹重连重放（#2180–#2184 / PR #2185）。
- **锁定 NPC/神龛/医生帐篷中断及切房传送残留锁修复（v0.390.4，实机未验证）**：彻底清理锁定对话锁与神龛/医生托管租约及同房 `TalkPartner` 卡死（#2178 / PR #2179）。
- **左侧图鉴 `F8` 一键开关与中文 Wiki 精炼 NPC 图鉴（v0.390.3，实机未验证）**：支持 `F8` 快捷键、`F9` 勾选与原生键位设置，接入 37 条精炼 NPC 要点（#2176 / PR #2177）。
- **非锁定对话 NPC 切房后按 E 无反应修复（v0.390.2，实机未验证）**：补充 `TalkDoerLite.OnDisable` 释放与 `ReleaseStaleTalkPartner` 自愈让位（#2174 / PR #2175）。
- **Thunderstore / r2modman 原生兼容（v0.390.1，实机未验证）**：`SteamSocketsBridgeRoot()` 优先读取插件同级 `etgm_native/` 目录，缺失时回退 `BepInEx/plugins/etgm_native/`（#2171 / PR #2172）。
- **变形枪 / 过去场景 0xF5 / Boss Rush 掉落与大厅电梯双向同步（兼容代 389→390，实机未验证）**：合入 Batch 1 变形枪影子同步与射线清理/防假绿回归（PR #2167 / `#2163`）、Batch 2 过去场景 `0xF5` 最小间隔节流与 `PastSceneWire` 零拷贝解码/5 段 `GhostProfile` 打点（PR #2168 / `#2164`）、Batch 3 Boss Rush 客机每层首枪硬保底/软优先分配与 9 基座越界防护（PR #2169 / `#2165`）、Batch 4 大厅 Boss Rush 入口电梯双向同步（`MsgFoyerShortcutSync 0xC5`）与协议兼容代升级 `389→390`（PR #2170 / `#2166`）。全量编译 0 错误、离线核心门禁 18/18 及全部 4 批次专项离线测试通过；**尚未执行实机联机验收**。
- **三机制治本 + 两轮审查修复（兼容代 388→389，实机未验证）**：合入三人审查两轮修复与 `boss_boarding_ownership` 夹具同步（PR #2155/#2156）、机制 B `DeferredRewardLedger` 延迟奖励账本（PR #2157）、机制 C 阶段 1 金币通告先入表后入队与每帧预算/队头唤醒（PR #2158）、协议兼容代升级 388→389（PR #2159）、机制 A Channel A 主机权威拟态箱清壳（PR #2160）与机制 C 阶段 2 38B 金币滑动水位及 `RemovePeerAndRetire` 收口（PR #2161）。全量编译 0 错误、离线核心门禁 18/18 及全部机制专项测试通过；**尚未执行实机联机验收**。
- **Batch H1–H4 全量审校缺陷修复 + 1–6 层实战全通**：修复客机遥控地雷与诱饵/感应雷软锁残留、Boss 集结等待倒地/中途玩家软锁及跨房复活、无伤跟踪与个人胜者底座；修复 `CustomChest` 零分配校验、主机退席/客机心跳超时/半开握手句柄泄漏、道具过早标记 `attempted` 卡 20 秒切层、心仓冷回退解冻、客机开箱钥匙托管退还与主机环境账本；收敛 Goop/Charm/Speed/冰冻/击退客户端权威、修复远端空响弹反弹敌弹重复反转销毁、主机未结算反射弹残留、死亡流首包宽限与 `NeedBaseline`、Clone/Gun Soul/过去场景/逃生绳/传送眼/NPC 枪械清理；完成弹幕扫描、隔离体障碍、武器与敌怪状态容错与零分配收口。离线 18/18 与 34 项跨批回归全通，同机双开完成 1–6 层（`Castle -> Forge -> EndTimes -> Bullet Hell`）`-CombatCapture` 实机全通（双端指纹、布局哈希、Boss 集结与 Goop 检查点完全一致，0 NRE / 0 异常 / 0 `unresolved=1`）。

## 默认 Steam Sockets 使用说明（v0.383.0 起）

- **正常启动：** Steam 启动选项留空即选 Sockets（`t=sns2`），无须加参数。公开房禁用 ICE；只在好友房且实际对端为好友时才允许 ICE。预测 Ping 不代表已经连上，也不证明这次连接走了哪条线路。
- **提示缺桥或旧桥：** 退出游戏。已有 BepInEx 的安装，从 v0.383.0 插件升级包把 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 一起复制到 `BepInEx/plugins/`。确认 `etgm_native/` 里同时有 `etgm_steamnet_bridge.dll` 和 `etgm_steamnet_bridge.dll.build.txt`，然后重启。全新安装用 v0.383.0 整包，解压到含 `EtG.exe` 的目录。不要只补文本文件，也不要用 378 或其他版本的旧桥。
- **确需旧后端：** 全队退出游戏，在 Steam → 属性 → 启动选项填写 `-etgm-steam-backend p2p`，再重开**非公开房**（`t=p2p1`）。删除该选项并重启即可回到 Sockets。游戏不会因缺桥、连不上或掉线而自动改用 P2P；选择 IP/UDP 是另一个独立入口。旧 `sns1`、`sns2` 和 `p2p1` 房不能混连，能在浏览器看见不表示能加入。

## 新会话入口

工作目录是游戏安装目录下的 `multiplayer_mod`；Gitea私有仓库为上面的发布页所属仓库。

**开场只读**父目录/项目AGENTS、[当前Goal](docs/current/NEXT_GOAL.md)、[短状态](docs/current/PROJECT_STATUS.md)。先检查本地差异、fetch origin并读取Gitea实时待办；专题证据按当前任务读取，不展开历史全文。

| 按需文档 | 内容 |
|---|---|
| [开发验证](docs/current/DEVELOPMENT.md) | 构建、测试与本地依赖 |
| [隔离实机测试指南](docs/current/ISOLATED_LIVE_TESTING_GUIDE.md) | 无感隐藏私有桌面启动、存档与插件三层隔离及 Agent 复用模板 |
| [开发与发版工作流](docs/current/WORKFLOW_PLAYBOOK.md) | 多 Agent 审校、Publicized 去反射、双开实机与发版 SOP |
| [Gitea协作](docs/current/GITEA_WORKFLOW.md) | API、明确路径提交与同步 |
| [文档导航](docs/README.md) | 专题与授权入口 |
| [Git历史](docs/history/INDEX.md) | 已退役文档与旧接续，只读查询 |

Git不包含游戏/BepInEx程序集、SDK、存档配置、生成二进制或大型测试输出。V47是历史接管检查点，不是最新版本；旧统计不作整体完成率。

只编译，不部署/启动游戏（PowerShell7，禁profile）：

```powershell
New-Item -ItemType Directory -Path build -Force | Out-Null
.\build_and_run.ps1 -BuildOnly
```

原生测试、正式部署和发布分别记账。每个小任务更新Issue与短状态，只提交审过的明确路径，正常同步核对远端；无后台自动上传保证。
