# C16 静态交付与主审失败

日期：2026-10-13。关联 [Issue #6](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/6)。
本轮结果为 `NOT_ACCEPTED`：静态交付已归档关闭，完整安全入口失败，产品功能未复跑。
本记录不取代 #6 已接受的 owner 应答窄项，也不关闭 Issue 或完整同步 Goal。

## 基线与身份

主审执行前的 Git 基线为 `dd8fac856979af616889842c573f994b0de08521`。
下列工作区候选未随该提交合并，主审执行前后运行器 SHA256 相同：

| 路径 | 字节数 | SHA256 |
| --- | ---: | --- |
| `tests/test_active_item_submit_profiles.ps1` | 90427 | `77562CB395468761BC414448FF0D60FBA6D124A910CE63610A7DD33E8520EC01` |
| `tests/ActiveItemSubmitProfileTests.cs` | 34603 | `BFD61B80F72481BBFC65298D37D00B0361028909E3D04BEFC5DA200624C2D50D` |
| `docs/current/issue6-profile-path-audit-20261013.md` | 32457 | `DA83EA1C196D3521342B75689FB5C3AEFE6D53D686916222EBBF6F2674AA1E34` |
| `src/EtgMultiplayerActiveEffects.cs` | 216673 | `FFD5766270249928585D71572DF5CF727FF84A6D81FA366920A71716D868C3B5` |

前三项是 C16 的交付或输入身份，不代表已接受；产品文件本轮没有修改。

## 独立执行

主审先核对精确运行器 SHA，再用已验证的 PowerShell 7、禁用 profile、无输出 override，
执行一次：

```powershell
& tests/test_active_item_submit_profiles.ps1 -SafetyPath -Label main-c16-safety
```

实际结果：

- 49 项安全控制通过，分支输出 `SAFETY_PATH_OK`。
- 完整入口 `exit 1`，`written=False`、`verified=False`、`verifyWritten=False`。
- `Write-NewTextFile` 在运行器第 89 行调用不存在的 `[IO.File]::Open` 六参数重载；
  实际错误为 `找不到“Open”的参数计数为“6”的重载。`
- 运行器第 1214 行最终拒绝：
  `RUN: safety-disposition-result-not-written (outcome=SAFETY_PATH_OK cleanup=NOT_CREATED)`。
- 主审只读枚举当前运行时的 `File.Open`，可用的是 2、3、4 参数及 `FileStreamOptions`
  形式，没有上述六参数重载。不能用分支的 49/49 覆盖完整入口失败。

没有执行 `-NoMutation`、变异、C# 编译、产品夹具、Unity/Wwise、游戏或部署。
本轮运行器没有启动测试子进程；其后的可读命令行范围检查未见该任务进程，
此检查不声称穷举所有句柄或证明系统级静止。

## 清理与保留

执行前默认结果根不存在；执行后没有产生任何文件，Temp 目标数量为 0。
留下以下两个空目录，逻辑文件占用 `0 -> 0 B`，不是 NTFS 元数据占用为零的声明：

- `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue6-active-submit-20261013`
- `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue6-active-submit-20261013\main-c16-safety-20261013-120002-5008bff8`

`result.json` 和 `result.verify.json` 均未生成。清理状态为
`BLOCKED_LOCAL_EMPTY_DIRECTORIES_NOT_SCHEMA3_FILES`：现行 `local/` schema 3
只接受已审可再生单文件，不删除目录；没有绕过工具、重新准备旧计划或直接删除目录。
候选源码、夹具和审查文档保留作继续审查的必要输入；失败事实由本文及
[#6 comment 390](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/6#issuecomment-390)
保存，不编造缺失的本地回执。

## 工作者收尾

原任务为 `task_274c7115ec79`，Dispatch 为 `ctx_862034debd53`，
终端为 `term_05ce980c-6d96-435b-a27e-59560e3c9b11`。
`msg_ebe6f0dde67f` 在 `2026-10-13T03:57:28.989Z` 被接受为静态交付的 `worker_done`。
这不是主审通过或已合并证明。

主审先读取完成输出、核对身份并归档失败，再处理终端。`worker-release` 明确返回
`retained / user_takeover`，不是 `release_unknown`。依据用户对本批已完成终端的关闭授权，
随后精确关闭该终端，返回 `ptyKilled=true`；没有新增、重启或复用为下一轮 Harness。
关闭回执见 [#4 comment 391](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/4#issuecomment-391)。

本候选的回执 API 缺陷、实际提交入口和 profile 行为验证仍开放。当前不合并已知失败的
运行器，也不把它加入下一版的已修复清单；后续处理须遵守用户最新分工与收尾指令。
