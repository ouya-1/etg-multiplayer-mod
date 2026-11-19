# #1266 ghost 输入增量独立执行

2026-11-19。**FAIL（夹具编译）：命令退出 1，positive.compileExit=1、testExit=null；没有业务断言或十个负控执行结果。** 已即时向主控报告具体错误，未自行修改或重跑。

## 冻结输入与命令

启动核实 `C:\Users\admin\AppData\Local\Temp\etgm-rat-maze-authority-20261119` 是实际 Git 根，HEAD `186b1c4b9ad7f2f554dd1083a54f72639cb723f2`、工作树干净。新增 ghost 主机/活客机及先入场输入逻辑和十负控按此冻结树读取，未读取集成树共享接线。

执行 PowerShell 7.6.5，`login=false`：

```powershell
pwsh -NoLogo -NoProfile -File tests/test_rat_maze_authority.ps1 -SourceRoot 'C:\Users\admin\AppData\Local\Temp\etgm-rat-maze-authority-20261119' -NativeRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -Game 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -Out 'C:\Users\admin\AppData\Local\Temp\etgm-ratmaze-ghost-r2-20261119-6b2644d4' -IncludeMutations
```

独占新 TEMP 直子目录；仅执行这一个入口。此前 Floor83/Save51 未重跑、原 parser 失败记录未覆盖。原始 [result.json](rat-maze-186b1c4b-result.json) 直接复制，命令时间/退出码与完整错误在 [精简诊断](rat-maze-186b1c4b-diagnostics.json)。

## 编译诊断

```text
Native.cs(394,26): error CS0117: “UnityEngine.MonoBehaviour”并不包含“specRigidbody”的定义
```

runner error=`Compile failed: positive`。已越过原 PowerShell parser 错误，正例编译时失败，runner 随即结束；十个负控均未开始，不能写为检出或通过。

只读定位：真实 `decompiled/PlayerController.cs:3262` 的 `WarpToPointAndBringCoopPartner` 使用 `base.specRigidbody`。当前夹具 `tests/RatMazeAuthorityFixture.cs:153` 定义 `PlayerController : MonoBehaviour`，而 `specRigidbody` 定义在该派生类第 156 行；第 17 行的 MonoBehaviour 桩没有该成员。继承层级不能满足原生方法的 base 成员访问。执行者仅报告，不修改夹具或原生方法。

完整诊断保留于 `C:\Users\admin\AppData\Local\Temp\etgm-ratmaze-ghost-r2-20261119-6b2644d4\positive-compile.txt`；同目录 command.log 保存命令与 runner 输出。没有 positive-test.txt 或负控运行日志。

## 边界与清理

原结果中的 realHarmony/native 方法描述代表 runner 计划能力；编译失败前未执行这些业务路径。本次没有验证 ghost 主机推进、先入场活客机、输入序号/超时、带队权、原生迷宫成功/失败或快照应用。共享 Environment 接线、网络 readiness、真实传输、多进程、Unity/像素及全流程均未验，未用 WINDOW。

runner 已清理本轮生成 native/product 投影源码、exe 与依赖 DLL；独立只读枚举确认 `.cs/.exe/.dll` 无残留，仅留文本结果。未重试此前 Save policy 拒绝清理，原 BLOCKED 保留。

只向指定 rat-maze 证据目录新增两份 JSON 和本说明，并更新该目录汇总；未复制原始日志、生成代码或二进制，未改产品/测试、未写 Gitea、未提交推送。
