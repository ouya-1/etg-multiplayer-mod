# #1325 反射调用记录寿命回归

基线 `1096cf83793d6df10c166e3690106857c580abe6`。产品仅修改
`EtgMultiplayerProjectileReflectionCallers.cs`、`EtgMultiplayerProjectileReflectionNative.cs`。
删除无消费者的 deferred 列表及旧私有 replay；成功入队后才标 waiting；终态报告副本
释放 deferred/ownerActor，而原执行记录和同父 scope 的其他 pending 不变；在途请求提前拒绝，
不重复编码。没有关闭首颗执行后的共享 scope，没有改消息格式、反射体或原生剑体。

## 独立执行

在候选工作树运行，`Out` 必须是尚不存在的 TEMP 直接子目录：

```powershell
pwsh -NoProfile -File tests/test_projectile_reflection_lifetime_temp.ps1 -Out "$env:TEMP/etgm-reflection1325-executor-20261120-r1"
```

默认 Harmony 依赖为实际游戏的 `BepInEx/core`，Roslyn 为 `$PSHOME`；其他安装可用
`-CoreDirectory`、`-ParserDirectory` 明确指定。`-CompileOnly` 只编译两侧、不执行测试。
`-InstallOnly` 只安装及卸载实际Harmony补丁，两侧均不运行行为用例，与CompileOnly互斥。
实现方做编译及安装排错；最终行为结果由独立 executor 登记，不把这里的期望记作已通过。

runner 使用候选工作树文件和 `git show 1096cf83:src/...` 的真实基线，保持同一夹具。
完整编译 Callers、协议、handoff、codec、delivery、Agunim标量消费者；按 Roslyn 成员节点
原文提取 Native 的请求、caller授权、执行、Apply、报告和结果等成员以及实际 Queue。
没有文本替换产品方法，没有新哈希或身份回执。

10项实际产品行为：

| 用例 | 候选期望 | 真实基线期望 |
|---|---|---|
| completed-sword-releases-parent | PASS | FAIL：Completed sword parent remains rooted. |
| report-tracker-releases-invocation-context | PASS | FAIL：Report tracker retains invocation context. |
| duplicate-request-skips-encoding | PASS | FAIL：In-flight request was encoded again. |
| failed-enqueue-releases-parent | PASS | FAIL：Failed enqueue retains a sword parent. |
| sword-siblings-finish-in-reverse-order | PASS | PASS |
| whole-passive-replays-once-with-recorded-guard | PASS | PASS |
| agunim-parent-and-scalars-survive-retirement | PASS | PASS |
| range-siblings-preserve-postprocess | PASS | PASS |
| report-retry-and-next-request-keep-sequence | PASS | PASS |
| failed-body-reports-without-retaining-parent | PASS | FAIL：Failed report retains invocation context. |

候选预期10/0/0、exit0；基线10/5/0、exit1。只有专用 AssertionFailure 算负控，
其他异常均 ERROR。runner 固定逐项名称、顺序、消息、摘要和退出值；仅全部符合才退出0。
另列静态声明检查（候选无旧列表／旧方法，基线有），不计进行为通过数。

模型边界：Unity对象、原生ReflectBullet及父方法体使用明确CLR模型；Sword仅反射切片与共享工作计数，
不验证原生筛选或伤害。Passive真实产品整入口重放和guard适配运行，模型尾部为计数。
Agunim模型回调改变标量，实际捕获/恢复器运行，不声称原生Boss反弹算法或摩擦、音效已验。
连接准入及世界登记是夹具，实际请求队列、编码、handoff授权与报告运行；主机未选产品分支会抛错。
未跑完整插件、游戏、物理网络、WINDOW。

进程均在独占TEMP输出内运行并有超时。结束删除本轮生成源码、EXE及库副本，保留编译/执行日志、
成员跨度、编译后Range IL及result；失败也保留真实结果，不复用旧输出或处理local目录。

## 2026-11-20 安装失败修正

独立执行 `TEMP/etgm-melee-reflection-1325-r1` 在全局Harmony安装阶段退出
`-532462766`，没有行为摘要，不能算预期负控。原失败日志保持不变。

只读核对原生程序集及旧ParentShape模型：原生用索引for，反射后local0递增，最终
`ldloc.0; ret`。旧本票夹具使用foreach和`/optimize-`，实际编译IL带枚举器finally，
返回为`ldloc.0; stloc.2; br.s; ldloc.2; ret`，不满足现役tail检查接受的返回形状。
修正仅将夹具改为索引for，并以`/optimize+`编译两侧；计数、逐弹反射与postprocess条件不变，
产品tail、10个行为用例和基线五个指定失败预期均未改。

修前编译/IL记录：`TEMP/etgm-reflection1325-shape-before-20261120-r1`。
修后 `TEMP/etgm-reflection1325-install-20261120-r1` 两侧compiler/test exit均0，
各安装及卸载标记一次，无行为用例；状态`INSTALLED_NOT_BEHAVIOR_EXECUTED`。
Release IL返回已是`ldloc.0; ret`。生成物已清理，保留IL/日志/result。

独立executor下一次使用新目录，不覆盖旧r1：

```powershell
pwsh -NoProfile -File tests/test_projectile_reflection_lifetime_temp.ps1 -Out "$env:TEMP/etgm-melee-reflection-1325-r2"
```

## 旧测试影响

- `ProjectileReflectionClientAuthorityTests.cs` 的本地无投影断言改查实际 pending 与当前 caller为空，
  保留“本地入口不等待授权”的原行为条件。
- `ProjectileReflectionParentShapeTests.cs` 的诊断 deferred数改为实际 pending中带调用记录的数量，
  原行为断言不变。
- blank worker拥有的 `test_reflection_pause_retirement_temp.ps1` 的SwordEntry提取清单必须删除
  `clientReflectionDeferredCalls`、`RememberDeferredClientEntry` 两项。本工作树未修改该文件或
  `ProjectileSwordEntryTests.cs`；整合时由blank worker处理，否则旧SwordEntry会在成员提取时报错。
- 老native/client runners仍带历史哈希检查，且依赖游戏父目录布局；本票不运行或扩大修订它们。
  专用runner有明确依赖路径，避免隔离worktree的父目录布局问题。
