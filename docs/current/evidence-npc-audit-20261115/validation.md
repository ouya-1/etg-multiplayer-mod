# NPC 审查验证记录

2026-11-15，refs #986。产品基线 `56237532`，wire255/compat284。

实现、命令执行、静态核验由不同工作者承担。全部使用 PowerShell7.6.5 / NoProfile；没有运行游戏、部署或写存档，未用 WINDOW。

## 完整编译

通过安装主仓现役 `tools/build_review_candidate.ps1` 解析真实游戏引用与构建规则，`-SourceDirectory` 指向当前工作树 `src`，`-RetainCandidate`，输出为独占 TEMP：

```text
etgm-npc-review-20261115-020502-2dd97280cea54195b9f69ed92d90c254
PASS stage=compiled sources=487 png=63 refs=18 warnings=102 retained=yes cleanup=DELETED
```

编译退出 0、0 错误，子进程退出，编译 scratch 已清；DLL 暂留供本轮 IL 输入。构建脚本的 toolHead 为 `4edd143c`，sourceHead 为 `56237532`，没有把旧工具工作树当产品基线。

## 原生 IL 检查

在 `etgm-npc-validation-986-20261115` 工作树运行：

```powershell
pwsh -NoProfile -NonInteractive -File tests/test_npc_interaction_native_il.ps1 `
  -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' `
  -ProductPath "$env:TEMP\etgm-npc-review-20261115-020502-2dd97280cea54195b9f69ed92d90c254\EtgMultiplayerMod.dll" `
  -OutputDirectory "$PWD\build\npc-native-il-after-986"
```

| 轮次 | 结果 |
|---|---|
| before，输出 `build/npc-native-il-before-986` | 夹具编译 0；测试进程 -1073741819；`passed=false`、`NPC_NATIVE_IL_SUMMARY_MISSING`。日志有磁盘格式断言 FAIL，执行至 host encoding 后异常终止，异常堆栈不可读。源码核到 Calls 在遍历 extern 时直接读取空 Body；不把推理当可读异常栈。 |
| after，同一产品 DLL | 夹具编译 0、测试 0；175 checks / 0 failures，summary 完整，`passed=true`。 |

两轮都已清理本轮 EXE/Cecil，留下 compile.log、test.log、result.json。before 失败未重写。修改只有：无 Body 方法不可能含 IL 调用，客户端格式按现役12校正，新增真实无 Body 元数据反例；其它 IL 义务保留。

静态独核确认删除旧未实现断言没有活跃调用，runner 要求明确候选路径、失败不伪报通过，并限定本轮生成物清理。以上只证明元数据、调用点和构建契约；不证明调用可达、真实 Harmony 注入、NPC 发奖/付款、UI 或四端流程。奖励旧死分支的行为测试缺口继续由 #989/#991 修复。
