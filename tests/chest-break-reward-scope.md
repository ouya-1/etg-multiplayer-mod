# #1171 共享宝箱破坏奖励测试边界

基线 `2fc7b4e842a2b9f19dd7ee3c974685076b4c82db`。本次仅编写测试；编辑者不编译、不执行夹具或游戏。下述为待独立执行的判据，不是通过记录。未使用 WINDOW。

实际执行由Locke完成，Jason独立回读结果。当前专用16case/0fail/0error、3317断言，真旧16case/3fail/0error、1128断言；两者compile0，test分别0/1。精确旧失败为native-il缺gate，以及client-shared-ordinary/truth自主奖励。每个case遇首个失败即终止，所以旧两行为case只执行到GoldJunk，不冒称六种奖励都各自跑成失败。runner的PASS表示当前通过且真旧精确检出，不是旧产品通过。

真实IL为513→517指令，奖励入口0x223、回调0x63b，入口/出口空栈；模型Harmony安装成功。复活首轮缺5个符号产生6编译错、行为未执行，原结果保留；仅补当前外域依赖后重跑140/0，compile/test0，33警告。完整产品526源63PNG18引用，0错103警告。实现/测试编写/执行/独核分开，限定S1/S2，不代表游戏实际hook或实机通过。

输出均为`%TEMP%`：专用`etgm1171-chest-8252311497554ef0943d68bf492c0fbe`（含两变体日志、result、execution），复活首轮`etgm1171-revival-ae54ab18dd3e41109fa610ef85059278`，复活r2`etgm1171-revival-r2-47cd12b8fb7e42b18a2f7650bdc2310b`，完整编译`etgm1171-build-b84b8f4bdc0c4878accc899e60da31a4`。生成源/依赖/二进制由各入口清理，仅保轻量结果；旧清理拒绝不重试。

编辑阶段只读 Cecil 元数据确认本机原生 OnBroken 为 513 指令、0 EH：`IL_0213 GiveCoopPartnerBack → IL_0218 StartCoroutine → IL_021d pop → IL_021e br IL_063b`，自主奖励入口 `IL_0223 ldtoken ChestBrokenImprovementItem`，回调 loop-init 为 `IL_063b ldc.i4.0`。PowerShell AST 与两个 C# 文件的 C#5 语法诊断均为零；没有执行产品 transpiler、Harmony patch 或测试 case，编译/行为结果交独立执行者。

## 被测方法与两层证据

`test_chest_break_rewards.ps1` 从显式 `SourceDirectory` 原样提取 `CoopChestTranspiler`、`ShouldSkipReplayedChestRewards`、`CoopChestModeTranspiler` 及现有 game-type/living/ghost adapters 和 `NativeCoopChestMode`。不改写产品算法。基线版本取固定 Git 提交的相同成员（无新 helper）。产品源目录可以与测试目录不同。

1. Cecil 只读指定 `Assembly-CSharp.dll` 的真实 `Chest.OnBroken`，限定当前原生 513 指令版本。不加载游戏程序集执行，不启动 Unity。原指令映射保留未参与产品匹配的 Cecil 操作数；为 Give(bool)、StartCoroutine(IEnumerator)、Type.GetTypeFromHandle、PassiveItem.IsFlagSetAtAll(Type)、AllPlayers getter、OnChestBroken field 和 ldtoken 类型提供 CLR 对应。调用实际产品 transpiler，验证原指令、分支标签、奖励入口标签迁移及 callback loop-init 目标。按真实调用签名与 opcode 栈行为遍历控制流，核所有可达边的栈深度一致，奖励入口和回调入口均空栈，新增 ldarg/call/brtrue 两条出边均为空栈。真实方法无 EH；本测试不扩展异常块合成场景。
2. 真实 Harmony 将同一产品 transpiler 安装到 CLR `Chest.OnBroken` 模型。模型使用同名同形的复活/奖励/回调锚点；清理、统计、抽奖、物品呈现、爆炸、复活 coroutine 和个人回调由可观察计数代替。覆盖 host ordinary/truth/replay、offline、无插件、client 非 replay、client shared ordinary/truth、已消费、host/client revival、personal ordinary/truth/revival-context，共 15 个行为场景（另有 1 个真实 IL case）。每场景遍历金垃圾、降档、心、垃圾、Junkan、爆炸六个模型结果，并第二次调用检查已消费行为。奖励回调主动增加各玩家个人奖励计数，避免仅凭 opcode 或 helper 返回值宣称保留回调。

候选必须全部通过。固定旧基线使用同一 Harmony 模型运行，预期恰好三处失败：真实 IL 缺 gate，client shared ordinary 和 truth 仍执行自主奖励。负控的编译失败、锚点错误、Harmony 安装失败或异常不算检出缺陷。

模型不是游戏奖励概率或 Unity 表现模拟；不证明真实开奖分布、音效/动画像素、网络投递、NPC 绑定实现、实际复活血量或客户端破坏时序。它验证实际插入控制流在列明的上下文中跳过自主奖励且保留其他路径。原生锚点与 CLR 模型分别核验，不能将模型当成真实 OnBroken 的执行。

truth 场景在 CLR 模型中固定选择垃圾，仅用于观察这条奖励路径是否被 gate 跳过；不表示原生真相箱必掉垃圾。原生 `Chest.OnBroken` 仍有金垃圾、ChestBrokenImprovementItem 等判断，truth 对局部权重的调整不消除这些分支。本夹具没有执行或复现原生真相箱完整开奖算法。

## 既有 ChestRevivalTests 维护

扩充上述 Cecil 操作数映射和最小 fake 类型字段。原 `NativeLabelsMatch` 要求输入输出指令数相等，但既有 `CoopChestGameType` 已插入 `ldarg.0`，`m_IsCoopMode` 读取后也插入 `ldarg.0/call CoopChestModeForChest`，新奖励 gate 再插入三条。改为逐原指令验证：只允许这些已知插入和 adapter 替换，所有旧标签仍在对应入口，插入内部不得带绕过入口的标签，原指令顺序和最终指令数量必须精确匹配。保留原调用点的断言，不删除标签检查；不改写既有历史失败或声称本轮修前/修后运行过。

独立执行反馈的 revival 编译失败保留于 `%TEMP%\etgm1171-revival-ae54ab18dd3e41109fa610ef85059278`，当次 compileExit=1、testExit=null。后续仅补外域依赖：结算页归属 bool 默认为 false；卖物坑种类固定为产品值 16，发送/接收桩若被误入即抛出；恢复暂停查询返回 false，表示夹具不处在客户端恢复暂停中。这些桩不验证结算页、卖物坑或恢复机制，原测试断言未改。只交独立执行者重跑受影响 revival；已完成的专用测试不因此重跑。

## 独立执行

全部路径显式传入。OutputDirectory 必须是尚不存在的 TEMP 直接子目录；只删除本 runner 创建的投影、exe 和 Harmony/Cecil 依赖，保留 compile/test 日志及 result.json。清理核目录归属、绝对路径、重解析点和活跃消费者；阻断不绕过。不生成哈希回执，不触碰 local 或游戏资源。

```powershell
pwsh -NoProfile -File C:\Users\admin\AppData\Local\Temp\etgm-712-chest-tests-20261117-codex\tests\test_chest_break_rewards.ps1 `
  -SourceDirectory C:\Users\admin\AppData\Local\Temp\etgm-712-chest-break-20261117-codex\src `
  -GameAssembly 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\EtG_Data\Managed\Assembly-CSharp.dll' `
  -HarmonyDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\BepInEx\core' `
  -ParserDirectory 'C:\Program Files\PowerShell\7' `
  -OutputDirectory (Join-Path $env:TEMP ('etgm1171-chest-' + [guid]::NewGuid().ToString('N')))
```

独立执行者另跑既有 `test_chest_revival.ps1`，使用同一产品源与本测试工作树维护后的 `ChestRevivalTests.cs`；其现有入口同样显式传 source/game/harmony/parser/output。运行结果与既有历史红门分别记录，不以本轮语法静核代替编译或行为通过。
