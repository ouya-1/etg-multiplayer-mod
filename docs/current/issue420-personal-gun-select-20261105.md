# #420 个人选枪轮盘：最小实现候选

日期：2026-11-05。关联 [#420](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/420)，仅处理 B 个人轮盘的直接时间贡献；#418 手表、#419 ESC 独立交付。只交开放候选 PR，不合并、不实机。

## 基线与写集

- 指定隔离树：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-420-audit`，分支 `fix/420-personal-gun-select`，基线 `f6d04783`。开场工作树无改动，fetch 后 `origin/main` 同此基线；未切分支或改稀疏规则。
- 收尾只读发现共享 `origin/main` 已由其他工作推进至 `825d8e70`，新增两提交只涉及 #91 的 `tests/analyze_wallmonger.py` 与专题文档，不含本任务 src/写集。隔离树仍保留指定基线，未合并、rebase 或声称与远端同步。
- 已读取父/root 规则、当前两份入口文档、实时 #420 正文/全部评论、开放 Issue 与里程碑列表；API 只读。
- 最终五个明确路径：`src/EtgMultiplayerPersonalGunSelect.cs`、Menu 单安装、Reconnect 五行 readiness 接线、专属 checker、本中文专题。产品 +67 行，不改协议/插件151、Mod、原版数值/资产/存档或 PROJECT_STATUS。
- `src/EtgMultiplayerMenu.cs:158` 安装 `InstallPersonalGunSelectHooks(harmony)`；实际 Harmony 加载仍未原生验证。
- 反编译源只读主树 `multiplayer_mod\decompiled`，没有复制、编辑或提交原版代码。未创建 local、assets、build、decompiled、save_backup 输出。

## 实现范围

`AccessTools.EnumeratorMoveNext` 从 `HandleMetalGearGunSelect(PlayerController, int)` 工厂定位实际迭代体。只对该 `MoveNext` 安装 transpiler，将其中 Register/Clear 两个调用的 operand 替换为同签名代理；沿用原指令，不改 opcode、标签、异常块、分支或 yield。

最终两代理仅 `sessionStarted` 接管，监听/等待仍原生；网络 Register 登记实际 UI source而不写倍率，Clear仅 Remove本次登记成功时跳过，不重读当前会话态。未登记的离线轮盘原参数 Register/Clear。这样网络打开后离会也不会清共用 UI/Boss 来源，离线打开后仅 F9 hosting不会漏清。没有全局 BraveTime hook、倍率值匹配、ClearAll、协议载荷、资产/数值改动或新时钟框架。

`src/EtgMultiplayerReconnect.cs:314` 现役 readiness 限定实际网络局、活动 MetalGear 和本机 primary，仅检查期间剥 `metal gear` key，在已有 finally还回。其他加载/恢复/剧情 key、ReadinessPolicy不改；实际玩家和手表采集仍看到 NoInput，不承诺总倍率不变。

因此原生 UI、targetPlayer 的输入与覆盖、`0.175` 长按阈值、换枪/短按 quick equip、invariant 菜单动画及原生收尾仍由原协程/调用者执行。本候选没有另修原版分支或添加异常/并发兜底。

网络轮盘实际注册点复用 `SetSteamNotice` 通知“联机选枪不提供慢动作，开菜单仍可能受伤。”；该通知入口仅更新现有文本/显示时限，不调用 Steam API，不创建新 UI。通知不承诺总倍率保持不变：原生 metal gear override 使持有者进入 NoInput，可能正常结束手表贡献，不添加菜单期间手表例外。

## 原生元数据证据（只读，未执行游戏 body）

输入为游戏父目录现有 `EtG_Data\Managed\Assembly-CSharp.dll` 与 `BepInEx\core\0Harmony.dll`，由现有 Mono.Cecil 只读元数据/IL；没有加载或调用游戏类型、工厂、MoveNext 或 Harmony 补丁。

| 观测 | 实际结果 |
|---|---|
| 原生工厂 | `System.Collections.IEnumerator GameUIRoot::HandleMetalGearGunSelect(PlayerController,System.Int32)`；仅见 `DebuggerHiddenAttribute`，没有现代 iterator-state-machine 属性 |
| 工厂构造点 | `IL_0000 newobj` 创建 `GameUIRoot/<HandleMetalGearGunSelect>c__Iterator6` |
| 实际执行体 | `System.Boolean GameUIRoot/<HandleMetalGearGunSelect>c__Iterator6::MoveNext()` |
| Register 点 | `IL_0153 call` → `System.Void BraveTime::RegisterTimeScaleMultiplier(System.Single,UnityEngine.GameObject)`，本迭代体一处 |
| Clear 点 | `IL_14bf call` → `System.Void BraveTime::ClearMultiplier(UnityEngine.GameObject)`，本迭代体一处 |
| Harmony 表面 | 本机 `0Harmony` 版本 `2.9.0.0` 存在 `AccessTools.EnumeratorMoveNext(MethodBase)`、所用 `AccessTools.Method` 与 `CodeInstructionExtensions.Calls(CodeInstruction, MethodInfo)` |
| 迭代体定位实现 | 该版本 `EnumeratorMoveNext` 的 IL 包含构造器识别路径，最终查询 `MoveNext`；不需要执行游戏工厂或依赖缺失的现代属性 |

对应只读源位置：主树 `decompiled/GameUIRoot.cs:1354` 工厂、`:1361` 玩家输入、`:1376` 输入覆盖、`:1377` Register、`:1647` invariant 推进、`:1668` 换枪、`:1675` Clear、`:1676` 清个人覆盖；`decompiled/PlayerController.cs:8187` 长按阈值。主树 CodeGraph 已先查询，未返回所需反编译符号，随后只读原文件；隔离树确认没有索引，src 使用 raw 阅读，未初始化索引。

## 静态检查与剩余验证

新增 Python unittest 仅读取本候选 C# 源，检查实际迭代体安装形状、原生签名、两处 operand 替换、网络提前返回/离线原参数透传、现有风险通知与未介入原生输入/动画等边界。不访问反编译树或游戏程序集，不构建、不启动原生，也不写结果文件。

实现者未执行命令；主代理独立执行，另一只读审查者复核。最终实际命令：

```powershell
python -I -B -X utf8 tests/test_personal_gun_select_static.py -v
```

初版文本 checker 6/6，但独立审查发现实际跨态漏清/误清共用source及个人输入锁停客机弹幕；初版未接受，旧结论保留。只sessionStarted接管、本次登记配收尾、readiness接锁后，独立定向接受（正常每进程一个原生玩家的网络路径）；修后 checker **7/7**，不代测试或原生通过。

使用 #414 开放 PR417 的正常 TEMP-only 构建入口（工具源 `c9be5d38`），直接 SourceDirectory 读本树，未复制源码、未执行 main旧hash/local入口、未合并工具PR。PlanOnly `%TEMP%/etgm420-plan-867322b281994cb58f03f9a85f8208c4`：388源/63PNG/18引用，compiler未调用。完整候选 `%TEMP%/etgm420-build-6a353c3c756c4897875c3e4a06d7f36b`：csc exit0/0错误/73条既有警告，子进程EXITED/drained=true，scratch/rsp/原始日志DELETED。只构建资格，不借他票结果，不提交或部署DLL。

该检查不证明 Harmony实际安装成功或UI/输入/战斗正确。加载收尾时序、真实四人、字体/遮挡/伤害与手表联动仍unverified；本机API不代跨框架兼容。未改用禁用整条轮盘的D路径。

| #420 原票子项 | 本轮状态 |
|---|---|
| C1 网络轮盘不直接贡献倍率、真实入口、离线保原版 | 候选实现与接线，限定静态接受，可勾 |
| C2 UI/输入/阈值/换枪/短按/其他来源保留，独立静态接受 | 定向静态接受，可勾；不代真实原生表现 |
| C3 合法 TEMP-only PlanOnly、编译、checker | 三类命令实际执行，可勾；仅构建/源码资格 |
| C4 正常原生四人分别/同时开关轮盘及战斗/手表联动 | 未实机，未勾 |

当前进度：已勾 3/4（本轮 +3）。状态：`STATIC_REVIEWED / COMPILE_QUALIFIED / RUNTIME_UNVERIFIED`，不是整票产品验收。没有WINDOW、采样或运行窗，不倒填N/T。未启动/停止游戏或Steam、未Unity/Wwise方法体执行、未部署、未改规则；只推本topic建open PR，不推main、不合并、不关闭、不发行。

工具已清自己scratch，保最小result与当前候选DLL供审查。稀疏树从未materialize历史local/资产，结束核路径/消费者后仅移除本票树；先前TEMP缓存删除被策略拒绝，保持BLOCKED_BY_POLICY，不重试绕过、不统计回收量。主树WIP期间只读，转净后只编辑本票树，不触碰他人Boss/同步工作与进程。
