# 发布台账（RELEASES）

- 仓库：http://192.168.5.4:51873/admin/etg-multiplayer-mod
- 当前源码/最新测试版及本机正式插件 **0.271.0 / wire255 / 兼容代271**。2026-11-13用户另行授权后，只替换正式联机DLL；安装前实际元数据为0.151.0，旧版备份在plugins外，安装后版本/注册/63资源回读成立。未启动游戏或验朋友联机，[部署记录](evidence-release271-20261113/deployment.md)。所有端须同为0.271.0，不仅比较内包byte255。
- 最新发行：[v0.271.0测试版](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.271.0)，2026-11-13，Release7/draft=false/prerelease=true，tag绑定accepted`4da3863cd456ae1335c060fffdec2477807c7bf0`，止于原PR528；后续合并按用户要求暂停。
- [full.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.271.0/full.zip)（asset25）保12个BepInEx core、loader/Doorstop、插件/原生桥build stamp与许可，游戏根目录首次安装；[插件包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.271.0/EtG-Multiplayer-v0.271.0.zip)（asset24）保根DLL升级用途。依赖沿actualRelease6/asset21，不用个人配置或重编桥。
- [累计说明](RELEASE-v0.271.0.md)覆盖v0.151.0@a6b41111→4da3863c：小怪/Boss/Past、弱网/Goop/环境/幽灵、物品/神龛/复活/统计/地图，以及工具与未验边界；附PR715二十旧候选与103平台合入/专题同步索引，不只今日两票。#86048/3功能未修、#6202/3/#3328/33及实机/持久化缺证保留。
- 发行编译466/63/18/exit0/0diag100warnings摘要。首轮包说明换行两项FAILED保；r2文本保真、r3补两同步索引，最终本地及actual上传下载双包各75/0，只验ZIP流/布局/版本/依赖元数据/说明，未安装/启动/Steam/Save/永久部署或产品终验。[轻证](evidence-release271-20261113/verification.md)。
- 本轮旧r1/r2重复ZIP、上一包下载输入及actual回下载副本已按来源清，保最终r3包/发行DLL/轻量结果；不碰local/旧拒清/正式资源/存档配置/.codegraph/他人WIP，不生成新hash/回收字节表。以下旧v0.151.0记录为当时历史。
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
