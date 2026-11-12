# #469：幽灵模式 S2 输入屏蔽

## 当前接收（2026-11-12）

已PR833合入并关#469/原471，保4/4(+0)、运行期未验；#466/原468同步按设计口径关闭。主控接受后核路径/owner/祖先与叶重解析/活跃消费者/证据依赖，退役两轮NumberTwo重复compile/test日志与旧#629 DLL；保Git r1 FAILED/r2完整原文、原result/aggregate、当前#469（r1未变产品）与回退#470 DLL。生成源码/EXE已由runner自清；未来fresh再生，不改旧result，local/旧拒绝/正式资源存档不动。

当前进度：已勾 4/4（本轮 +0）。基线PR831/main `5fe4cdd1`，原PR471正常merge为`5d889f5a`；Lifecycle同位置冲突同时保NumberTwoStatsTranspiler及原幽灵5使用入口/1观察点，旧PROJECT_STATUS保现行。产品仍原45行partial+15行hook/HUD，无启用ghost/移动/探索/弹丸/版本变化。首轮受检`3a1ad09a`：完整458源/100warnings/0diagnostic编译成功，源码6正和六单独内存负控成功；NumberTwo切片6条CS1061/CS0103、compile1且CLR未跑，整轮FAILED。独立核确认fake漏现役CoopRevivalKind/revival，所切三方法未被本票改动，隔离候选`60bbf2fc`只补NumberTwoTests的镜像枚举与revival，独立静态修正核完；r2仅重跑该回归，compile/test0、62/0（其中common54）、4条CS0649。完整编译/源码6正6负只r1来源，实际Git确认修后src/tools及其测试输入未变，不冒r2重跑；最终[分轮原始结果核验](evidence-ghost469-20261112/verification.md)已限定confirmed，旧FAILED与外层退出引用瑕疵保留；成功项按实际输入来源接受，不合并伪造全绿轮次。执行者外层误用PowerShell反斜杠转义，外层exit不单独作为内层退出证据；各child真实记录与原compile.log保留。源码/原生签名和S0文档已分别限定独立核完，结果核待修后收齐；不重做S0全部设计。实际键鼠/手柄/Harmony安装/HUD像素/非ghost及回放运行回归仍缺证；不实机/写档/部署/发行/WINDOW。检查无待修项后正常合入关对应功能票，原下文open/PR417旧BLOCKED等为历史阶段，不改写旧结果。

## 原S2记录

仅 S2，不启用 IsGhost、不做移动/探索/灰染/弹幕。P5 原样保留；S0 的 T1–T9 复核、改序与设计变更见 #466 / 开放 PR468。

## 基线、范围与设计复核

- 开票时 origin/main 为 `8e9b7861`，worktree 创建时为 `a4db52d4948ffdc915b9139f32fa6f3d69e4e380`，二者只差 #93 文档/夹具，S2 相关源未变。分支 `fix/469-ghost-input`，不改主树 branch/index，不碰 #93 在途文件。
- 原生 `decompiled/PlayerController.cs:8086` 的 ghost 分支把 Shoot/UseItem/Blank/手柄动作映射到 `DoGhostBlank:5462`；`:2120` 是冷却提示而非输入。普通 Blank 使用为 `DoConsumableBlank:5411`。
- `decompiled/PlayerItem.cs:292` 的 `Use(PlayerController, out float)` 会经过当前激活/冷却/DoEffect及消费，基类 `CanBeUsed:279` 默认 true。仅在道具家族同步 prefix 里挡，覆盖不了主机/未适配道具和直接调用。
- `src/EtgMultiplayerBlanks.cs:405` 是 ForceBlank 执行后的同步；不能把不发网络包当不执行本地 Blank。队友回放走 `ExecuteBlankEffect:1123`，不是本票的本地使用入口。
- 技术修订：不全局拦 ForceBlank，不重写 HandlePlayerInput；拦两个原生 Blank 使用入口及统一 PlayerItem.Use。ghost 的 UseItem 输入会在原生中转为 Blank，不走普通道具 Use，因此只读记录该键一次，不消费或伪造输入。
- 独立审查发现 `decompiled/PlayerSpaceshipController.cs:70` 在 Use 前发导弹；主审另核 `decompiled/PlayerController.cs:5486` 在 Use 前发 OnUsedPlayerItem。因此加同一前置动作prefix，分别接 UseItem/FireMissileVolley，挡住已定位的前置副作用，不扩成飞船完整支持；飞船 Die override `:114` 不调用base，S1/S5须核生命周期，而不是本票默认支持或排除该路线。

## 最小实现

- `src/EtgMultiplayerGhostInput.cs:9`：Blank prefix 仅在网络会话 + IsGhost 下计 `ghostBlankUseBlocked` 并返回 false。安装同时覆盖 DoGhostBlank/DoConsumableBlank；不会进入音效/Silencer/扣Blank/冷却原方法体。
- `src/EtgMultiplayerGhostInput.cs:17`：统一 Use prefix 在同样产品条件下计 `ghostItemUseBlocked`，设 `destroyTime=-1` / `__result=false` 并跳过原方法体。
- `src/EtgMultiplayerGhostInput.cs:28`：UseItem/FireMissileVolley 前置动作共用prefix，复用道具阻断计数；上层被拒后不再调用下层Use，不双记，也不让前置事件/导弹先执行。
- `src/EtgMultiplayerGhostInput.cs:36`：HandlePlayerInput prefix 用 Harmony 原字段注入读取 `m_activeActions`，对 UseItemAction.WasPressed 计 `ghostItemInputBlocked`；输入为空的原生启动分支仍返回，不重查实体/房间/装备。飞船直接动作在前述prefix计数，不假称基类输入观察覆盖其override。
- `src/EtgMultiplayerLifecycle.cs:161`：安装5个真实使用入口与1个输入观察点，保留原救援交互 transpiler。
- `src/EtgMultiplayerLifecycle.cs:1506`：现有合作HUD只在 PrimaryPlayer.IsGhost 时显示一条“幽灵状态：不能使用道具与 Blank，等待队友救援”。复活退出 IsGhost 后不显示，不新增图标/提示状态机。
- 三个私有计数字段是可直接反射读取的累计事件数：Blank/直接道具调用/ghost道具键分别记账，不宣称它们彼此相等。非会话/非ghost原路径放行。

## 验证

- `python -I -B -X utf8 tests/test_ghost_input_static.py`：6项源码接线检查通过；同6个内存破坏负控均被检查拒绝，未写坏源码。明确不加载游戏程序集、不执行产品方法、不调用编译器。范围是prefix接线、返回/out契约、前置副作用、计数/HUD存在与未改ForceBlank，不能替代真实输入。
- Cecil 只读实际 `Assembly-CSharp.dll`：DoConsumableBlank()/DoGhostBlank() 返回void，HandlePlayerInput()返回Vector2，m_activeActions 为 protected GungeonActions；PlayerItem.Use 为 Boolean(PlayerController, Single&)。仅元数据，不执行游戏代码。
- 同名构建入口使用开放 PR417 候选 `c9be5d38` 的只读 worktree：`../etgm-414-audit/tools/build_review_candidate.ps1`。其构建声明/63PNG资源与当前main无差异，工具静态checker21项通过；不改/合并工具、不复制改写旧入口、不执行build_and_run.ps1。
- PlanOnly 已执行，`sourceDirectory=etgm-469-ghost/src`，390源/63PNG/18引用，ok=true，编译器未调用，compile scratch已清。输出 `%TEMP%/etgm469-plan-9e3f6252f403450d97452ed4f3cdd12a/result.json`。
- 首版全产品编译在另一会话双端窗口结束后串行执行：csc exit0、0错误、73警告、EXITED/drained=true。该版未含后补的两个前置动作入口，不冒称最终候选；首版结论保留，旧DLL不再保留。
- 最终版另跑PlanOnly及完整私有编译：390源/63PNG/18引用，csc exit0、0错误、73警告、EXITED/drained=true，compile临时目录已清。独占输出分别为 `%TEMP%/etgm469-plan-r2-9e3f6252f403450d97452ed4f3cdd12a` 与 `%TEMP%/etgm469-build-r2-9e3f6252f403450d97452ed4f3cdd12a`；后者只留当前候选DLL与result.json。
- 独立静态核验：普通路径确认接线/返回/字段注入/非ghost放行；飞船前置导弹缺口已修，增量回看确认两个前置动作都在事件/导弹/冷却前返回且不双记。没有把飞船完整生命周期写成支持；不把独立源审查当运行期测试。

main 的旧构建入口仍含取消的身份门且写 local，S0 BLOCKED记录不改；本轮新增的是“已审查的开放工具候选 + 本票源码”的构建结果，不声称旧入口被修好或PR417被接受。

## 未验证与交叉

- 运行期全部 unverified：主机/客机键鼠/手柄、Blank及道具不消费/不冷却、HUD中文可读性、真实Harmony安装顺序、普通输入与队友回放回归。
- S2不设置IsGhost，因此现有倒地仍由原Lifecycle锁住；完整玩法需S3/S1/S4/S5后续开放候选，不能拿本票编译当整体完成。
- 未改协议/数值/资源、AGENTS.md/README/decompiled；无新增try/catch、防护状态机或一次性helper。每个条件分别对应网络会话范围、ghost玩法、原生输入未初始化分支。
- 未启动/停止游戏或Steam、未探针/联机/实机/部署、未操作存档、未写共享build/local/product-compile.rsp。未使用WINDOW，不给N/T倒填依据。
- 与实机/同步审计会话共读Lifecycle/Blanks/ActiveEffects，实际编辑仅自有worktree；每次修改前核主树目标文件无tracked dirty，未编辑他人票/分支。

## 当前进度

当前进度：已勾 4/4（本轮 +4）。两条输入/使用、非ghost与提示、静态/构建清单完成；这些勾选不包括运行期。分支正常推送后开放PR、回读票面及PR状态；真实运行期条目保留待实机，不关闭票。

清理只处理本轮自有worktree/API输入/已替代的首版编译输出及PlanOnly输出；最终候选DLL/result保留供开放PR审查，不部署。其他会话worktree、游戏进程与共享产物不动。下一步按S0修订顺序单独做S3；首个实机优先查键鼠/手柄Blank/道具不消费不冷却及恢复后正常使用，本轮不执行。
