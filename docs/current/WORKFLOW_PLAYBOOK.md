# 多人联机 Mod 协作审查、去反射优化与发版工作流（Playbook）

本文件按需读取，沉淀经多轮实机与发版验证的稳定工作流（不含固定版本号、提交哈希或随轮次变化的断言计数；日常开场规则见 [AGENTS](../../AGENTS.md)，本地构建参数见 [DEVELOPMENT](DEVELOPMENT.md)，Gitea 接口细则见 [GITEA_WORKFLOW](GITEA_WORKFLOW.md)）。

---

## 一、多 Agent 协作与红队交叉审查 SOP

1. **职责分离（发现 vs 修复）**：
   - 主修复 Agent 负责按批次推进源码改造、离线回归与实机压测；
   - 独立视角审校 Agent（红队）负责只读审计不同维度（如：Harmony `__state` 隔离与异常安全、事务/重连状态机、长局内存/材质/集合泄漏、热路径反射/装箱、空转广播与全局扫描、C++/P/Invoke 边界等），输出带精确文件行号、触发链路与严重级梯队的独立报告到统一审查目录（例如 `C:\workbase\审查报告`）。
2. **按梯队分批收口，不混批乱改**：
   - 将所有审出的缺陷按风险与依赖拆为有序批次（Batch），每批固定好 `compat` / `wire` / 原生桥 ABI 约束与回归门槛；
   - 每批完成后要求修复 Agent 如实回报：**真实运行命令、退出码、修改与新增文件、同条件前后对照数据、未覆盖边界**（禁止用静态行数或旧日志冒充当前验收）。
3. **派单提示词骨架**（用于委托独立审校或按梯队修复）：
   - **明确范围与目标**：要查哪类缺陷或修复哪几批条目，明确保持既有兼容代、wire 与原生桥契约（除非明确要求升级原生桥）。
   - **要求防复发核查**：修复某处缺陷后，顺带全仓检索同类反模式（例如共用 `__state`、同类空包广播、Missing 后反复全图扫描、缺 `Finalizer` 的深度计数器）。
   - **强制实证口径**：只允许陈述本轮亲眼在源码、编译、回归或实机日志中观察到的结果；临时分支自审通过后合入 `main` 并关票/清理分支。

---

## 二、Publicized 程序集编译与热路径去反射流程

1. **工作原理与构建接入**（见 [build_and_run.ps1](../../build_and_run.ps1)）：
   - 通过 `-PublicizedAssemblyCSharp` 引用社区 Publicized `Assembly-CSharp.dll`（默认指向本机工具路径）；若该路径缺失，构建脚本自动调用 `Mono.Cecil` 读取游戏原始 `EtG_Data/Managed/Assembly-CSharp.dll` 生成可移植去私有化副本至 `build/publicized/Assembly-CSharp.dll`。
   - 托管程序集声明 `[assembly: IgnoresAccessChecksTo("Assembly-CSharp")]`（[IgnoresAccessChecksToAttribute.cs](../../src/IgnoresAccessChecksToAttribute.cs)），编译器开启 `-unsafe+`（保持 `-langversion:5` 与 `.NET 3.5` / `C# 5` 语法约束）。
   - 若直接访问导致对原版虚方法/受保护方法的 `override` 报错，将对应重写方法可见性改为与公开基类成员一致（通常为 `public override`）。
2. **哪些该改、哪些该留**：
   - **优先去反射**：每帧执行（`Update` / `LateUpdate` / `FixedUpdate`）、弹幕/视觉/状态高频同步、或内联 `AccessTools.Field(...).GetValue(...)` / `MethodInfo.Invoke(...)`（连缓存都没做的热点）全部改为强类型直接读写成员或直接调用，消除字典查找与值类型装箱。
   - **按规则保留**：
     1. `harmony.Patch(...)` 安装期查方法；
     2. 原版 `Assembly-CSharp.dll` 中不存在的可选/继承/运行时探测字段（用 `Mono.Cecil` 先逐个核实字段、嵌套枚举及方法签名是否存在且公开）；
     3. 动态遍历未知控制器字段的泛型循环（如按类型枚举公开字段）；
     4. 被现役静态或切片回归测试作为契约直接断言或提取的低频句柄；
     5. 跨分部文件引用的共享字段（除非同批一并迁移）。
3. **迁移验证三板斧**：
   - **验证字段与签名**：先用 `Mono.Cecil` 核实目标类型、字段、嵌套类型与方法参数列表（避免漏掉默认参数或不存在成员）。
   - **同步更新测试桩而不削弱断言**：测试夹具用正则/Roslyn 从源码抽取单函数并在独立桩类上编译时，若报错通常是因为桩类中对应字段还是 `private` 或缺少公开成员；将测试桩成员补为 `public`（并同步更新显式断言旧反射 `FieldInfo` 名称的 IL/变异目标），绝不放松行为判定。
   - **字节码检查 + 全量构建**：`.\build_and_run.ps1 -BuildOnly` 须 `0` 错误；用 `Mono.Cecil` 扫一遍编译产物 `build/EtgMultiplayerMod.dll` 中已改造的热点方法，确认不存在 `FieldInfo::GetValue/SetValue`、`MethodBase::Invoke` 或热路径内的 `AccessTools.Field/Method`（`reflect_ops=0`）。

---

## 三、离线回归与 3,120 帧双开实机验证清单

> 单开隐藏私有桌面无感截图 / 局部 UI 验证的详细隔离配方与脚本模板，另见 [隔离实机测试指南](ISOLATED_LIVE_TESTING_GUIDE.md)。

1. **PowerShell 执行纪律**：
   - 调用任何测试脚本一律使用 `pwsh -NoProfile -NonInteractive -File ...`，避免脚本缺参时在标准输入死等提示导致任务挂起。
   - 对需要 `-OutputDirectory` 的测试（如 `PastSceneOutcome` / `SendStates` / `Bursts`）在 `$env:TEMP` 建独占临时目录，跑完在 `finally` 中清理。
2. **双开 3,120 帧实机探针（`etg-test-lab/probes/run_real_play_probe.ps1`）实用参数**：
   - 在 **1920×1080 单屏** 跑双开时，设置 `$env:ETGM_PROBE_COMPACT_WINDOW = '1'`（启用 `800×450` 并排窗口，避免默认双 `960×540` 超宽被布局预检拒绝）。
   - 双实例冷启动着色器/首层加载同时吃 CPU 时可能超过默认 30 秒心跳门槛，可按需设置 `$env:ETGM_PROBE_STARTUP_SECONDS = '60'`，并在执行完毕后清理这两个环境变量。
   - 使用 `-PrecompiledProbeDirectory` 时从干净副本复制到 `$env:TEMP` 下独占目录，确保包含 `DesktopCapture`、`EarlyIsolation`、`FailureDump`、`Probe`、`WindowLayout`，`finally` 中删掉临时拷贝。
3. **通过判据（缺一不可）**：
   - `result.json` 为 `STATUS=RECORDED`，窗口布局 `passed=True`；
   - 检索主/客全套日志（`player.log`、`realplay.log`、`BepInEx/LogOutput.log`），确认 `Exception:`、`AccessException`、`FieldAccessException`、`MethodAccessException`、`MissingFieldException`、`MissingMethodException` 全为 **0**；
   - 核实 `EtG.exe` 残留进程数为 **0**；从主/客 steady-state 战斗窗口抽取 `ALLOC-ATTR`（`modKB/f`、`tailKB/f`）与 `FRAME-STATS` 与上一正式版同条件对照；
   - 绝不永久部署到正式 `..\BepInEx\plugins`。

---

## 四、Git 闭环与 Gitea 发版全流程

1. **开发分支 → Issue → PR → `main`**：
   - 在 `multiplayer_mod` 用 `git status --short` 核对精确改动路径（历史未追踪辅助文件如 `tools/_review_ildump.ps1` 绝对不纳入暂存）。
   - 用 `python tools/gitea_api.py POST /api/v1/repos/admin/etg-multiplayer-mod/issues` 创建或更新 Issue，记录改造范围、离线回归与实机数据。
   - 只 `git add -- <明确文件路径>` 后提交，运行 `python tools/gitea_sync.py check --revision HEAD` 确认无大文件/违禁文件，推送分支并在 Gitea 开 PR（正文写 `Fixes #<issue>`）合入 `main`，切回 `main` 拉取并清理远端与本地临时分支。
2. **版本号递增与打 Tag**：
   - 更新 [src/EtgMultiplayerMod.cs](../../src/EtgMultiplayerMod.cs) 的 `PluginVersion`；
   - 更新仓库首页 [README.md](../../README.md) 的最新下载链接（Tag 页、整包、插件升级包）、大白话摘要与升级注意事项；
   - 重新运行 `.\build_and_run.ps1 -BuildOnly` 及核心版本/性能回归（如 `test_version_badge.ps1` 等），确认通过后再提交并 `gitea_sync.py check --revision HEAD`，创建带注释 tag 并推送 `main` 与 tag。
3. **双包构建、草稿上传、回读复验与公开**：
   - 在 `build/notes-v<Version>` 准备 UTF-8 中文四件套：`README.txt`、`KNOWN-ISSUES.txt`、`BUILD-INFO.txt`（严格单行 `产品版本：<Version>`、`兼容代：<Compat>`、`玩法内包wire byte：255`）与 `CHANGELOG.md`。
   - 调用 `tools/release_packages.ps1 -Mode Build`（传入实际 `PreviousFullZip`、当前 `NativeBridgeDll`/`NativeBridgeStamp` 与 `-RequireBridgeBuildId`，`-CecilAssembly ..\BepInEx\core\Mono.Cecil.dll`）生成整包与插件升级包；
   - 调用 `tools/release_packages.ps1 -Mode Verify` 核验本地双包；
   - 通过脚本调用 Gitea API 创建 `draft=true, prerelease=false` 的 Release，上传双包后从 Gitea 下载到临时 `build/download-v<Version>`；
   - 再次对**下载回读的双包**运行 `tools/release_packages.ps1 -Mode Verify`，全通过后再 `PATCH` 设置 `draft=false` 公开，并回读验证 Release 页面 URL 与两件附件的 `browser_download_url` 同 `README.md` 逐字一致。
4. **收尾与文档同步**：
   - 删除临时发版目录 `build/notes-v<Version>`、`build/verify-local-v<Version>`、`build/download-v<Version>`、`build/verify-download-v<Version>`（**保留** `build/release-v<Version>` 中的全包作为下一版的 `PreviousFullZip`）。
   - 新增当版大白话说明 `docs/current/RELEASE-v<Version>.md`，并同步更新 [PROJECT_STATUS.md](PROJECT_STATUS.md)、[NEXT_GOAL.md](NEXT_GOAL.md)、[RELEASES-LEDGER.md](RELEASES-LEDGER.md)、[RELEASING.md](RELEASING.md) 记明精确 commit、tag、Release ID、附件字节数、验证矩阵与未覆盖边界。
   - 提交文档更新、跑 `gitea_sync.py check --revision HEAD` 并 push `main`，最后确认 `git status --short` 干净且无残留 `EtG.exe`。
5. **三端同步发布（Gitea + GitHub + Thunderstore）**：
   - 每次 Gitea 发版除整包/插件升级包外，必须同步打包并附带 Thunderstore 标准包 `ouya_1-EtgMultiplayerMod-<Version>.zip`（Logo 取 `Enter the Gungeon\logo\logo.png`），随后按 [RELEASING.md](RELEASING.md) 顶部的固定同步清单完成公开 GitHub 仓库（`C:\workbase\github-migration-etg-mod\repo`）5 步同步与 Thunderstore 上传。

---

## 五、面向玩家的大白话文档与升级提醒原则

- `README.md`、`RELEASE-vX.Y.Z.md` 与 Gitea Release 正文先用大白话讲清“改了什么、解决什么体验问题”，再附上精确的实测数据与已知限制，不夸大未在原场景复测的结论。
- 只要原生桥（`etgm_native/`）较旧版本发生变化，必须在首页、发布页和交付回复里显式提醒：**已有 BepInEx 的玩家升级时务必同时覆盖 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 目录**，避免只换 DLL 被版本校验拦截。
