# #419 个人菜单候选（2026-11-05）

基线 `f6d04783`，隔离分支 `fix/419-personal-pause`；只处理 B：联机手动菜单仅个人输入/UI，不贡献世界暂停、不新增免伤。工作树 `../etgm-419-audit`，未扩稀疏；原生仍 `unverified`，本轮只交付开放候选 PR，不合并、不实机。规则自主确定，无用户拍板项。

## 实现

- 新 partial `src/EtgMultiplayerPersonalPause.cs`，唯一共享接线在 `InstallNetworkMenuHooks` 增一条调用。联机 `Pause()` 打开原生菜单并对实际 `LastPausingPlayerID` 对应玩家加本项输入 override；无主玩家的原生角色选择入口不制造玩家对象。单人继续原版。
- 仅在原生 `InvariantUpdate` 的菜单判断中把 `m_paused` 读改为“真实暂停或个人菜单”，防暂停读只对已打开的个人菜单放行 UI 输入。ESC/手柄 Pause、Cancel、图鉴切换和选项/绑定确认始终走原生分支；原生“返回游戏”与输入分支的 `Unpause()` 调用改走个人关闭，真实冻结期间也不吞选项确认、不直接弃掉子页。没有全局改写 `IsPaused`、`PreventPausing` 或 `Unpause()`。
- 关闭个人页只隐藏原生菜单、撤本项 UI 原因；本帧仍保留个人输入路由/锁，到下一次原生 invariant update 冲掉本人 BraveInput 缓冲并撤本项 override。关闭键相对输入更新的真实相位仍待原生验证，不以静态顺序证明无穿透。换层释放本项状态；现有 `PauseRaw(true)`、剧情/Boss/多人结算和它们的正常恢复调用不接管。
- `ShowPauseMenu` 的两处 `gm_pause` UI 原因分为本项独立来源，关闭不撤剧情 UI 来源。手柄适配器、光标与菜单 UI 缩放的局部暂停判断也使用个人菜单状态；未改变世界倍率、镜头控制、去像素化协程或伤害/iframe。
- #19 上传行仍走原入口；仅个人输入的子菜单判断排除该上传行，防止原生 `AdditionalMenuElementsToClear.Count` 把它误当子菜单、吞掉关闭。保留真实选项/绑定及其他附加子页。原生菜单上添加不可聚焦提示“联机菜单不暂停游戏，仍会受伤”，不替换原有按钮、图鉴、上传或离会/解散。
- `src/EtgMultiplayerReconnect.cs:314` 的现役楼层输入检查只在个人菜单活跃且本人匹配时临时剥离本项 key，现有 `finally` 还回。其他加载/剧情 key 与纯 ReadinessPolicy 不改，手表采集仍看到真实 NoInput。

## 已读事实与边界

反编译只读主树 `multiplayer_mod/decompiled`。同时只读相邻 `Assembly-CSharp.dll` 元数据：`InvariantUpdate` 有 5 处 `m_paused` 读、1 处防暂停读、3 处手动 `Unpause` 调用；返回按钮有 1 处 `Unpause`；`ShowPauseMenu` 有 2 个 `gm_pause` 字符串；手柄适配器、光标与 UI 缩放确实读 `IsPaused`。这是实现依据，不是 Harmony 应用或运行测试。

## 实际静态与编译证据

- 实现者写候选、主代理执行命令、另一只读审查者复核，职责分离。初版 checker **11/11** 源码契约通过，但独立审查发现个人 NoInput 导致 `NativeFloorReady → pendingStartSeen → TickRemoteProjectiles` 停更新；初版不接受，不能把绿色文本检查当功能通过。
- 仅加现役 readiness 的 4 行接线后，独立定向复核 accepted（仅该 P1 根因闭合）；修后 checker **12/12** 通过。原始 P1/初版结果保留，不改写；没有新增 try/catch、通用放行或理论防护。
- Cecil 仅读取现有程序集元数据，确认 9 个实际靶方法、各调用栈及本机 CodeInstruction 标签/异常块复制。`PreventPausing` getter 正是原字段；AllPlayers 返回前已过滤无效对象，不额外加重复 guard。不是实际 Harmony 安装或游戏 body 运行。
- 使用 #414 开放 PR417 的正常整改入口 `tools/build_review_candidate.ps1`，工具源 `c9be5d38`；直接 `-SourceDirectory` 读此树，不运行 main 旧 hash/local 入口，不合并工具 PR。
- PlanOnly 输出 `%TEMP%/etgm419-plan-09dd3010469b4149b777305d4d9cf39a`：388 源、63 PNG、18 引用，compiler 未调用，scratch DELETED。
- 完整私有编译输出 `%TEMP%/etgm419-build-52a380251ded40d4b5338df151b8ea1f`：csc exit0、0 错误、73 条既有警告，子进程 EXITED/drained=true，scratch DELETED。只保 result 与活跃候选 DLL；DLL 不提交、不部署。
- 候选 DLL 只读元数据能定位 12 个 PersonalPause 方法及 readiness 中本项 key。编译 sourceHead 是隔离树提交前基线，源码修改直接来自此树，不将其写成 main 最新 HEAD。

**未启动游戏/Steam/Unity/Wwise、未联机/实机、未部署、未结束他人进程。** 关闭输入相位、伤害/冻结叠加、选项/图鉴/上传实际功能和像素都 `unverified`。未用 WINDOW，不倒填 N/T。

## 主代理后续检查

1. 后续正常双端加载确认 Harmony 实际安装。只编旧菜单 partial 的局部夹具需要纳入新 partial 与已有诊断行依赖，不能把静态字符串检查当真实 patch 成功。
2. 正常双端/四端键鼠 ESC、手柄 Pause/Cancel、返回按钮及图鉴快捷键：本人输入锁、关闭同帧不射击/翻滚/交互，其他人战斗与世界正常伤害；不新增无敌。手表持有者 NoInput 时可按原版撤其贡献，不承诺最终倍率不变。
3. 开个人菜单后进入现役 `PauseRaw(true)`/剧情/Boss/结算冻结，再关闭；核真正暂停状态、来源、镜头与 UI 不被本项解除，正常原生恢复仍生效。
4. 选项修改/应用提示、按键绑定、图鉴翻页/返回、#19 上传、离会/解散；特别核提示字体/行位置、语言切换、小 UI、原生动画、角色选择及载入时个人状态释放。像素、伤害和这些真实状态组合均尚未验证，不记通过。

## 交付与清理边界

五个明确路径：本专题、新 partial、专属 checker、Menu 单安装、Reconnect 4 行接线；产品 +247 行，不改协议/原版数值/资产/存档。主树他人 WIP 时只读，转净后只编辑独占树，未切主树分支；其他 Boss/同步会话不触碰。

- [x] C1 实际手动菜单与关闭路由的候选源码已实现，静态接线复核。
- [x] C2 原生内容/独立 UI 来源与无新增免伤，限定静态复核接受；真实功能未验。
- [x] C3 合法 PlanOnly、完整候选编译和 checker 实际执行。
- [ ] C4 正常原生四人菜单、输入、伤害及真正冻结场景；本轮不执行。

当前进度：已勾 3/4（本轮 +3）。这是源码/构建子项，不是整票产品验收；保持 open，不合并、不关闭。

编译工具已清自己 scratch/rsp/原始编译日志。保当前候选 DLL/result 供 PR 审查；三份稀疏树没有 materialize 历史 local/资产，结束检查消费者后仅移除本票树，不通过另一方式删 local。先前 TEMP 重复 API 页清理被策略拒绝，保持 BLOCKED_BY_POLICY，不重试绕过、不统计回收量。
