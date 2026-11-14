# #975 个人掉落失败补发：独立离线测试

测试分支 `test/personal-loot-retry-20261114`，基线 `a72a272b`。只改 tests；产品输入为主工作树 `etgm-backlog-20261114-b/src`，执行时 HEAD `a3116d20`，含修复 `686b806b`。保留卖枪修复所需的 `PickupObject.IsBeingSold` 替身字段。

## 方法与结果

沿用 `test_rainbow_loot.ps1` 的 Roslyn 真实方法投影。登记、席位物化、补发、token/席位重掷缓存均执行产品方法；仅物品创建等运行环境使用替身。未复制补发算法到测试。

| 执行 | 编译退出 | 测试/脚本退出 | 总检查/失败 | 个人掉落检查/失败 |
|---|---:|---:|---:|---:|
| 最终候选 | 0 | 0 | 317/0 | 77/0 |
| 修前分支负控 | 0 | 1 | 317/42 | 77/42 |

77 项是断言数量，不是产品完成率。覆盖枪/被动/主动三种装备：席位1持续创建失败时，席位2/3在同次登记仍收到物品；失败不发布、不计成功、不留已发标记；恢复后仅补一份，重复补发无新增。失败后替换可选物品池，仍获得原 token 缓存的物品，避免“确定性重掷碰巧相同”掩盖缓存丢失。另覆盖未登记→晚加入、彩虹已选不重新发放、基座失败回滚/恢复/放置重试时限。

`-WithLegacyPersonalLootFailure` 仅在投影副本中按 AST 节点位置把普通客机的失败分支恢复为修前 `throw new InvalidOperationException("Could not instantiate a personal reward.")`，已对照基线 `git show`；基座分支不变。负控成功编译后实际执行，三种装备各出现14项行为失败，直接重现抛异常中断后续席位、失败标记未清理、恢复后永久跳过。其余既有检查及未注册/彩虹/基座边界通过。

## 复跑命令

在测试工作树中以 PowerShell 7、`login=false` 执行；输出目录必须尚不存在。

```powershell
$source = 'C:\Users\admin\AppData\Local\Temp\etgm-backlog-20261114-b\src'
$parser = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\sync_audit\bin\Debug\net8.0'
pwsh -NoLogo -NoProfile -File tests/test_rainbow_loot.ps1 -SourceDirectory $source -ParserDirectory $parser -OutputDirectory "$env:TEMP\etgm975-loot-positive-20261114-final"
pwsh -NoLogo -NoProfile -File tests/test_rainbow_loot.ps1 -SourceDirectory $source -ParserDirectory $parser -OutputDirectory "$env:TEMP\etgm975-loot-legacy-20261114-final" -WithLegacyPersonalLootFailure
```

两次最终输出目录保留 `result.json`、`test.log`、`compile.log`。两者编译均有28条投影/替身未使用字段警告，无编译错误。

## 边界与清理

Unity对象/物理、实际物品创建、原生拾取、数据库、网络发布、NPC、便条效果、基座落点和金币拾取锁均为替身；未验证创建失败的游戏内触发原因、客户端收包、真实双端表现。未执行完整产品编译、游戏、部署或发行；这些结果不能替代独立产品编译与静态核验。未用 WINDOW，N/T不适用。

初次 `etgm975-loot-positive-20261114-r1` 编译失败（缺投影字段及 `Object` 类型歧义），未运行测试；随后已修。该次清理因创建目录属主为 `BUILTIN\Administrators`、旧规则要求当前用户 SID而记录 `BLOCKED: OUTPUT_OWNER_CHANGED`，保留该目录及投影副本，不绕过已发生的拒绝。后续仅对新建独占目录记录创建时属主，清理时复核属主未变。

后续 positive-r2、legacy-r1、两次final均通过TEMP绝对路径、祖先/子项重解析点、属主和活跃消费者核验，已删除本次生成的投影及exe，仅留小日志和结果。不动 `local/`、游戏资源、正式插件、其他工作树或 `.codegraph`。未新增哈希/身份回执。
