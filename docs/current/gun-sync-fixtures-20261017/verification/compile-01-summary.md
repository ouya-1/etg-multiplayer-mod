# CompileOnly 第一次调用

**OFFLINE，解析失败；没有执行 C# 编译或 Unity 原生，不能作为通过。**

- 时间：2026-10-17 12:13:00 +08:00。
- 命令、工作目录、前后源码 SHA256：`compile-01-command.json`。
- 原始输出：`compile-01.txt`。
- 退出码：1。
- 完整 test 检查数：0；未执行 `tests/test_gun_sync_fixture.ps1`。
- 编译器调用数：0。
- 本次没有创建编译工作目录；cleanup.json 不适用，不能记作 CLEANED。
- 未修改 src/tests；没有提交、推送、Gitea、build_and_run 或游戏操作。

## 阻塞

`tests/run_gun_sync_fixture.ps1:302`：

```text
ParserError: G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\run_gun_sync_fixture.ps1:302
Line |
 302 |              -or -not $result.inputRestored -or $result.frameRows -le  …
     |              ~~~
     | Missing closing ')' after expression in 'if' statement.
```

这是 `review-01.md` 中原 `:293` 的同一个换行语法问题，集成后行号移动。
本次 runner SHA256 为
`989545EE8D18FB3D27E9E0FAC30D33AFBC5F95808D6FA3FEBDB69B1FC91FFA32`，
调用前后相同。

Actions 的 CodeGraph 源读已覆盖 RunActions 分发、PrepareActionWorld 和基础
helper，文件正在动作 worker 追加中。因为 runner 尚不能解析，**没有新的
C#5/原生引用编译结论**，没有将尚未交付的 family 方法缺失当作回归。

仅运行这一次 CompileOnly，不轮询、不重复编译。等待主线程修正入口及完整
验证通知后再继续；不重复分析已派发的 340 目标控制器修正。
