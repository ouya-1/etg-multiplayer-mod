# book 真实入口修订验证

2026-11-19。**当前修正后 all 通过：635 检查、0 失败，PASS_OFFLINE_ONLY。** 中间 544 FAIL 原样保留并标为夹具期望错误；前轮六个受影响负控全部精确命中预期失败，最新未重跑。执行者未修改产品或测试，夹具修正由主控完成。

使用候选树 `9cc6ba29` 下主控修改后的 `tests/test_personal_menu_input.ps1`、`PersonalMenuInputTests.cs`、`PersonalMenuInputNativeStubs.cs`；主控报告 src 未再改，启动 status 无 src 修改。PowerShell 7.6.5，`login=false`、`-NoProfile`。每 run 使用全新 TEMP 直子目录，均 `-SourceDirectory <候选>/src -Scenario all`；负控另传 `-NegativeControl <名称>`。只执行 runner 必需的夹具编译，没有重跑产品构建、静态检查、基线复现或旧 loading/clear 负控。

## 结果与诊断

下表退出码依次为脚本 / 夹具编译 / 测试程序；各原始 result.json 直接复制，不改字段。

| Run | 退出码 | 检查行数 | 归档结果 |
|---|---|---:|---|
| 最新 all（closing 期望修正后） | 0 / 0 / 0 | 635 | [book-corrected-all-result.json](book-corrected-all-result.json) |
| 中间 all（夹具期望错误，保留 FAIL） | 1 / 0 / 1 | 544 | [book-revised-all-result.json](book-revised-all-result.json) |
| missing-bestiary-hook | 0 / 0 / 1 | 246 | [book-revised-negative-missing-bestiary-hook-result.json](book-revised-negative-missing-bestiary-hook-result.json) |
| missing-target-hook | 0 / 0 / 1 | 252 | [book-revised-negative-missing-target-hook-result.json](book-revised-negative-missing-target-hook-result.json) |
| bestiary-without-pause | 0 / 0 / 1 | 294 | [book-revised-negative-bestiary-without-pause-result.json](book-revised-negative-bestiary-without-pause-result.json) |
| bestiary-loading-bypass | 0 / 0 / 1 | 300 | [book-revised-negative-bestiary-loading-bypass-result.json](book-revised-negative-bestiary-loading-bypass-result.json) |
| submenu-empty-is-open | 0 / 0 / 1 | 234 | [book-revised-negative-submenu-empty-is-open-result.json](book-revised-negative-submenu-empty-is-open-result.json) |
| submenu-elements-ignored | 0 / 0 / 1 | 394 | [book-revised-negative-submenu-elements-ignored-result.json](book-revised-negative-submenu-elements-ignored-result.json) |

中间 all 唯一失败：`FAIL native closing Cancel exits its pause context host/Cancel/closing/closing-game`。runner 第 211 行抛出 `Menu baseline failed; see test.log.`；编译退出 0，仅 CS0219：生成源码第 754 行变量 lastShiftDir 已赋值但未使用。该原结果继续为 FAIL，不改写为 PASS。

具体夹具矛盾：中间轮次执行时 `tests/PersonalMenuInputTests.cs:542` 先通过 `book.IsOpen && book.closes == 0 && menu.reverts == 0`，第 544 行立即调用 `CheckMenuClosed`；后者第 334 行要求 `!AmmonomiconController.Instance.IsOpen`。两条检查之间没有状态推进，因而失败。真实 `CloseAmmonomicon` 在已 closing/opening 时不启动关闭协程，不能借桩强制关书来使此断言通过。主控确认这是 fixture 期望错误并修正，不归为产品失败。

中间 all 的完整原始日志保留在 `C:\Users\admin\AppData\Local\Temp\etgm-menu-book-revised-all-20261119-3ad1843b\` 下的 `command.log`、`compile.log`、`test.log`，未复制进仓库。该轮第 544 条即终止，后续检查未执行；六负控均在该位置之前命中各自预期失败。

主控随后仅修改 closing 用例：只检查菜单隐藏、world pause 退出，次帧检查个人暂停及输入锁释放；保留书仍 closing/open 的输入，不模拟关闭完成。执行者按新指令仅再跑一次 all，脚本/夹具编译/测试均退出 0，635/0。独占输出为 `C:\Users\admin\AppData\Local\Temp\etgm-menu-book-corrected-all-20261119-3f0e0937\`，保留完整 command/compile/test 日志；本目录只新增其原 result.json。

## 修订边界与历史保留

在原完整菜单方法（含 `GameManager.InvariantUpdate(float)`）基础上，新增提取并执行完整 `AmmonomiconController.OpenAmmonomicon`、`OpenAmmonomiconToTrackable`、`CloseAmmonomicon`，运行其真实 opening/closing 门限。真实 Harmony 安装器继续执行。book 的 `OpenInternal`、`HandleCloseAmmonomicon` 协程实现仍为端点；focus/书签仍为观测端点，动画标志由夹具供给，不执行实际渲染、动画或时间推进。

中间轮次原始 result.json 的 nativeMethods 已列出三个新增方法，但 boundary 字段残留“Ammonomicon open/close/focus are endpoints”旧文案；原记录保留并在此注明描述滞后。最新 all 的 runner 与 result.json 已准确说明 public open/target-open/close 执行真实准入分支，OpenInternal、HandleCloseAmmonomicon 及书签焦点仍为端点。既有 Cancel/opening 返回菜单但拒绝关闭书的原生行为只作特征记录，不声称已修复。

旧 635/0 的 book 端点覆盖过宽，当前 book 适用结论由最新真实入口修正后的 **635/0 离线结果**替代；旧 635 与中间 544 FAIL 的 JSON 均原样保留。两个旧基线 FAIL、旧六负控及 loading/clear 独立路径结果均保留，不重新解释为通过。

网络 floor-loaded/ready 消息、peer barrier、接收循环和多进程调度未执行，readiness 仍为 **UNVERIFIABLE**。未加载游戏程序集、未执行 Unity native、未部署实机；未用 WINDOW。

七个修订 run 及最后一个修正 all 均报告 `DELETED_SCRATCH_LOGS_RETAINED`；只读核验确认各自登记的生成源码、exe、依赖 DLL 均无残留。仓库仅归档这八份轻量结果及说明，并更新同目录 verification；执行者未修改目录外文件。
