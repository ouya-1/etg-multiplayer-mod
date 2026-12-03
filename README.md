# 挺进地牢四人联机 Mod

已有四人会话、IP/Steam联机、大厅与原生前厅、独立探索、战斗奖励、环境交互、倒地救援、重连和HUD/结算实现。**全部玩家可见机制与效果同步仍未完成**；有代码不等于全流程验收。

## 最新下载

[v0.388.7 正式发布 · 2026-12-03](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.388.7)。**联机的所有玩家都要用 0.388.7**（兼容代 **`388`**、玩法内包字节 **`255`**）；兼容代仍为 `388`，原生网络桥接为 **ABI 5（`2026120301`）**（与 `0.388.5`/`0.388.6` 相同）。

- **第一次安装**：下载[整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.7/EtG-Multiplayer-v0.388.7-full-20261203.zip)，退出游戏后解压到含 `EtG.exe` 的目录。整包会覆盖 `doorstop_config.ini`，自定义过请先备份。
- **已有 BepInEx**：下载[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.7/EtG-Multiplayer-v0.388.7.zip)。退出游戏，如从 **`v0.388.4` 或更早版本升级**，**务必把包里的 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 目录一起替换到 `BepInEx/plugins/`**——千万不要只换 DLL（原生桥已于 `v0.388.5` 升级至 **`2026120301`**，不换 `etgm_native/` 会被旧桥检查拦住，无需替换外部加载器）；从 `v0.388.5`/`v0.388.6` 升级可同样覆盖更新。

[本版大白话说明](docs/current/RELEASE-v0.388.7.md)（[上一版 v0.388.6 说明](docs/current/RELEASE-v0.388.6.md)）介绍了这次 **`v0.388.7`** 的四批次定向性能优化（`#2111`–`#2116` / PR `#2113`、`#2114`、`#2117`、`#2118`）：
- **普通房无 Boss 空转治理 + 收包尖峰清零 + 战斗收发缓冲复用 + Goop 第 2 批强类型去反射**：去掉了无 Boss 房间里 `LichIntroDoer` / `DraGun` / `BossStatueController` 等每帧全图扫描、音频所有者 O(N²) 查表、敌怪循环里反复扫 `Camera.main` 和 `EnemyDatabase.GetOrLoadByGuid`；把 `0x11`/`0x1A` 死亡视觉演出（保持立即关碰撞）、未命中索引的环境破坏重放和 `0x01` 零延迟弹壳移出收包热点并预热尸块 Shader；为 12 类高频同步包开启零拷贝借用并池化主机弹丸记录、复用快照/姿态/射击与网格缓冲；把 `EtgMultiplayerGoopNativeAdapter` 及敌怪状态/尸体/弹丸拖尾热路径改成 Publicized 强类型直接访问（Mono.Cecil 实测 47 个目标方法全为 `reflect_ops=0`、`IDictionary_ops=0`、`IntVector2_box=0`）。同机双开 3,120 帧战斗实测对比 `v0.388.6`（零异常、零残留 `EtG.exe`）：主机 `plugin` 总耗时降 **38%–45%**（`combat` 降 **65%–67%**，`bossPresentation` 降 **89%–90%**，`ghostParts.enemies` 降 **52%–56%**，`midKB/f` 中位数 `7.1 → 6.3`）；客机 `plugin` 降 **22.7%**（`net` 降 **53.6%**），`bossPresentation`/`telegraphs`/`0x2C`/`0x01` 尖峰均压降 **94%–98%**，战斗期 `0x11`/`0x1A` 慢包清零，`RECV-SLOW` 由 18 条降至 2 条，`pumpHardStop` 由 32 降至 13（稳态战斗期 0 新增），`FRAME-STATS` p99 由 `19.45ms` 降至 `18.16ms`。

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
