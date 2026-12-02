# 挺进地牢多人联机 Mod v0.388.6 说明（大白话版）

**发布时间**：2026-12-03
**版本兼容**：产品版本 `0.388.6` · 兼容代 `388` · 玩法内包 wire byte `255` · 原生网络桥接 **ABI 5 (`buildId=2026120301`)**（与 `v0.388.5` 相同）
**包含合并**：**PR #2110**（Fixes `#2109`），Tag `v0.388.6`（`8f69aa7c0e55b6b85e65e3ae9099bbcde3a49e3c`）。

---

## 用大白话讲：这一版帮大家解决了什么？

以前联机 Mod 想读写原版游戏里的“私有”变量或调用内部方法，必须在游戏运行时靠 `AccessTools.Field(...).GetValue(...)` / `MethodInfo.Invoke(...)`（简称**反射**），就好像每帧要从上百个文件柜里按名字现翻资料，遇到数字或布尔值还要额外“装箱”打包一次，战斗热路径里既耗 CPU 又制造多余的托管堆分配。

这一版（`#2109` / PR `#2110`）接入了地牢 Mod 社区推荐的 **Publicized（去私有化）`Assembly-CSharp.dll`**，配合编译期自动生成兜底和 `IgnoresAccessChecksTo("Assembly-CSharp")`，让模组在保证游戏原生运行库完全兼容的前提下，直接在 6 个最常执行的核心热点文件里**删掉高频反射、改成强类型直接访问**：

1. **构建链路与基础支持**（`build_and_run.ps1`、`src/IgnoresAccessChecksToAttribute.cs`、`src/EtgMultiplayerMenu.cs`、`src/EtgMultiplayerNpcDoctorPresentation.cs`）：支持直接引用社区 Publicized `Assembly-CSharp.dll` 并在缺失时用 `Mono.Cecil` 自动生成可移植去私有化副本，补上 `-unsafe+` 与基类重写可见性适配。
2. **队友影子与武器同步**（`src/EtgMultiplayerShadowPlayer.cs`）：10 处位置、持枪索引、蓄力/制导武器热点访问全部改成直接读取游戏字段。
3. **美杜莎弹幕弧线特效**（`src/EtgMultiplayerMeduziProjectileVisuals.cs`）：16 处圆弧位置、速度、半径与渲染刷新全部改为直接调用。
4. **锻造锤与挑战房机关**（`src/EtgMultiplayerForgeHammer.cs`、`src/EtgMultiplayerChallengePlaceables.cs`）：35 处状态、计时、攻击偏移与强制停锤访问改成直接成员读写。
5. **Boss 房集结、枪龙室与直升机**（`src/EtgMultiplayerBossAssembly.cs`）：枪龙控制体/死桥、直升机移动状态、通用入场与双子 Boss 初始化标记全部直连（保留原版中不存在的 `GenericIntroDoer.m_walkingIn` 兜底检查）。
6. **过去关卡演出与特效**（`src/EtgMultiplayerPastScene.cs`）：飞行员/机器人过去关、星云渲染目标、海洋迷雾粒子与状态、子弹过去房触发器、光枪、准星及像素器滤镜全部直连。
7. **全图机关、宝箱、炮台与火盆**（`src/EtgMultiplayerEnvironment.cs`）：普通/矿车炮台 `Update`、宝箱引信/开启/`overrideOpenAnimName`、喷火管、火盆、警报菇、幼龙牢笼、隐形桥、碎物门与可破物体调用全面改成直接访问（仅保留与 4 套既有契约测试或跨分部文件兼容的低频句柄）。

---

## 实机与验证摘要

- **全量编译与静态 IL 复核**：`.\build_and_run.ps1 -BuildOnly` 0 错误；Mono.Cecil 字节码检查确认 6 个文件中已改造的热点方法全部达到 **`reflect_ops=0`**（零 `FieldInfo.GetValue/SetValue` 与 `MethodInfo.Invoke`）。
- **18 套核心离线回归全绿**：`test_forge_hammer_product`（67/0）、`test_compat_beam_relay`（94/0）、`test_boss_intro_selection`（79/0）、`test_boss_intro_native_il`（18/0）、`test_boss_assembly_behavior`（0 查找）、`test_boss_assembly_doors`（71/0）、`test_boss_boarding_ownership`（134/0）、`test_past_scene_outcome`（54/0）、`test_past_scene_send_states`（27/0）、`test_past_scene_bursts`（71/0）、`test_floor5_past_perf_cache`（134/0）、`test_scene_assets_2105`（45/0）、`test_environment_trap_index`（94/0，61 前缀）、`test_sewer_perf_latency_fix`（27/0）、`test_state_frame_coalesce`（535/0）、`test_simple_packet_range`（60 opcode / 87,173 次差分 / 0 B）、`test_packet_range_2096`（123/0）、`test_version_badge`（42/0）。
  （注：3 套早先已存在夹具漂移的历史脚本 `test_boss_combat_camera_and_past.ps1`、`test_past_scene.ps1`、`test_past_fog_query.ps1` 仍因既有基线桩缺失而在上游方法处报错，本次未改动其历史范围外的桩。）
- **双开 3,120 帧战斗实测**（`build/real-play-v03886-candidate`）：`STATUS=RECORDED`、窗口布局通过、全 6 份日志 `Exception:` / `AccessException` 为 `0`、退出后无残留 `EtG.exe`。稳态战斗阶段对比 `v0.388.5`（`real-play-redteam-2106-final-021848`）：
  - **主机 Mod 堆分配**：`9.0–9.9 KB/帧`（尾段 `0.7 KB/帧`）降至 **`8.5–9.4 KB/帧`**（尾段 **`0.0 KB/帧`**），`FRAME-STATS` 均值/p95 由 `17.16 / 19.46 ms` 降至 **`16.66–16.87 / 17.19–17.21 ms`**；
  - **客机 Mod 堆分配**：`7.1–7.5 KB/帧`（尾段 `0.7 KB/帧`）降至 **`6.6–6.8 KB/帧`**（尾段 **`0.0 KB/帧`**），`FRAME-STATS` p95 由 `19.14–21.18 ms` 降至 **`17.22 ms`**。
- **双包与下载回读复验**：`tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、上传后下载回读 `Verify` 460 项全部通过。

---

## 下载与升级注意（重要！）

- **第一次安装**：下载整包 [EtG-Multiplayer-v0.388.6-full-20261203.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.6/EtG-Multiplayer-v0.388.6-full-20261203.zip)，退出游戏解压至含 `EtG.exe` 的根目录。
- **已有 BepInEx 升级**：下载插件包 [EtG-Multiplayer-v0.388.6.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.6/EtG-Multiplayer-v0.388.6.zip)。若你正在从 **`v0.388.4` 或更早版本升级**，退出游戏后**务必同时替换 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 目录到 `BepInEx/plugins/`**（因为原生桥在 `v0.388.5` 已从 `2026112704` 升至 `2026120301`，只换 DLL 会触发旧桥警告）；从 `v0.388.5` 升级可同样覆盖更新。
- 兼容代同为 `388`，但联机所有玩家仍请同步升级到 **`v0.388.6`**。
