# #1158 枪魂团队落点的 journal 恢复

基线 `c5f615e4`，隔离分支 `fix/review-gunsoul-recovery-20261116`。只处理枪魂世界重置后的个人位置恢复，不修改 Lifecycle、PastScene、插件版本、协议或总文档。

## 修改与兼容边界

- 客户端 journal 在既有 Winchester 段之后追加可选 `uint gunSoulWorldSequence`，4字节，与 `journal.position` 同次捕获。取现有 `gunSoulCompletedSequence`；个人复活序号保持原语义。没有改变 HCP、GunSoul 子段、线协议或 CJ17 外层编号。
- 这是客户端 payload 的追加扩展：新版能读旧 payload；旧版严格检查 EOF，不能读取带该尾段的新 journal。回退旧插件不能承诺继续使用新 journal。
- 缺尾段以 nullable 表示未知，保留旧保存位置，不以0虚构旧档的世界消费水位。旧档在第一次新版恢复时仍缺少本修复所需的历史水位；完成后的新保存才带水位。
- 同层真实 journal 安装恢复现有运行时 `gunSoulWorldOnlineStartSequence`。世界历史、拓扑和个人复活 helper 完成后，从本席位成员记录选取水位之后的最新落点；本人最新结果已落地时不二次移动，否则沿现有在线路径更新位置、房间、相机，取消旧延迟位置待办，然后才发送恢复握手。未选中队员不治疗、不消费等待资格。
- 跨层不应用旧 journal 的世界位移。消费后推进运行时水位，握手重试不重复移动。未引入额外恢复框架或新防御链。

## 执行入口与范围

```powershell
pwsh -NoProfile -File tests/test_npc_shop_recovery.ps1 -GameDirectory '<游戏目录>' -DecompiledRoot '<反编译目录>' -Case GunSoulPosition
pwsh -NoProfile -File tests/test_npc_shop_recovery.ps1 -GameDirectory '<游戏目录>' -DecompiledRoot '<反编译目录>' -Case GunSoulPosition -Mutation WorldPosition
```

其余负控为 `WorldCursorCapture`、`WorldCursorRestore`、`WorldMember`、`WorldFloor`、`WorldRetry`、`WorldLatest`。runner 对每个负控要求编译成功、业务退出1、零基础设施异常及命中具名断言，任意非零退出不能代替有效负控。

专测复用现有商店恢复夹具，执行完整产品 Capture/Persist、journal 编解码、背包恢复、RestoreClientJournalTransaction 和 TickClientRecovery。覆盖他人结果、本人之后的队友结果、本人最新结果、未完成复活等待、已消费结果、非成员、跨层、缺尾段、重复tick、再次保存/重启及截断/多余尾段。握手发送端点当场记录位置，断言位移先于发送。

Unity 场景、位置/房间/相机调用、磁盘写入和握手发送为替身。枪魂历史与拓扑就绪为输入，个人复活 helper 为保留幂等结果位置的替身；该专测没有执行完整 ACK 消费端或真实世界历史回放。另跑现有 online 与真实 helper/live/断线夹具作为相邻回归，不能把三套局部夹具称作一次联合原生运行。

## 2026-11-16 结果

所有输出均为 `%TEMP%` 下新建独占目录，以下为目录尾名。

| 项目 | 结果 | 目录 |
|---|---|---|
| 最终 All，含本票9场景39检查 | 40场景221检查，0失败/0基础设施异常 | `etgm-npc-shop-recovery-ea0a8404337845e89d1a9d4bf9d05f6a` |
| WorldPosition | 39检查10个预期业务失败 | `etgm-npc-shop-recovery-05e0074a06454cb2a0fcc25d2c270b4a` |
| WorldCursorCapture | 39检查11个预期业务失败 | `etgm-npc-shop-recovery-3065afbba9e244049b9f0733e333b52b` |
| WorldCursorRestore | 39检查3个预期业务失败 | `etgm-npc-shop-recovery-61f063dd86594e4e9d55d88a88d7b26d` |
| WorldMember | 39检查1个预期业务失败 | `etgm-npc-shop-recovery-25dd2bc623434f8d9af8ad591f72b49e` |
| WorldFloor | 39检查1个预期业务失败 | `etgm-npc-shop-recovery-55fae03328b242e38b214584fccbfe14` |
| WorldRetry | 39检查8个预期业务失败 | `etgm-npc-shop-recovery-3ea5958194b34d80b5c0d2b009875ab1` |
| WorldLatest | 39检查6个预期业务失败 | `etgm-npc-shop-recovery-93fb3b2e13bd4d4eaf189fdb8d52041e` |
| 历史schema | 10场景171检查0失败；真实CJ12/13/14 writer，新版空水位兼容 | `etgm-npc-gunsling-task-run-0a1d87fdc4b74cee820958c093fafa81` |
| online恢复 | 8场景18检查0失败 | `etgm-1158-online-a3275ef94fd549b0b25e7fb0d3a1f166` |
| helper/live/断线 | 23场景216检查0失败 | `etgm-1158-revival-1481a1e5ebe3405da1834b601e21f38a` |
| 完整产品编译 | 526源、18引用、63PNG，0错误/103警告 | `etgm-1158-build-de3dfc111b194105bb98aaa43282ec98` |

首轮专测 `etgm-npc-shop-recovery-dfd5c1dcefcc47a78bc0b00f77d48f6a` 为38检查1失败：既有 HealthHaver 替身的 IsDead 是独立字段，ForceSetCurrentHealth(0) 不更新它。修订只明确配置测试初始死亡状态；未改产品迎合测试。其后初版 All 221/0及七负控保留，最后为增加握手发送时位置观测而重跑上述最终结果。

额外 Clone 专项在当前树 `etgm-1158-clone-7759397c3df745c198ef025da6874eee` 编译失败；原始 c5f615e4 源码复核 `etgm-1158-clone-base-7b2bed5e74024665b158e7a3e71472e5` 同样缺 GunSoulRecovery、NpcShopRecovery、NpcWinchesterGame 三种夹具类型。两次均业务 NOT_RUN，未修无关夹具，不计通过。

各runner已核输出归属/绝对路径/重解析点/活跃消费者并清理生成源码、复制依赖与EXE；完整编译scratch亦已清理，只保日志和轻量结果。未触 local、游戏安装、存档配置。未启动Unity/Steam/游戏，未部署、发布或push；独立复核待主线程安排。未使用 WINDOW，N/T不适用。
