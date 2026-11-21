# #1360 特殊落坑单次免伤独立产品 / IL / 静态核验

2026-11-21。候选目录：`C:/Users/admin/AppData/Local/Temp/etgm-special-pit-1360`。最终磁盘 HEAD：`4970ef69025be212fb054191621359ec27afca72`；结束前核实 src 无未提交差异。审查的是 owner.operand 定位版本，不是此前 Array.Find 版本。

## 收口结论

**产品源码与真实原版 IL 的限定独立静态核验可接受，未发现已证实的产品阻断。** 结论限于 #1360 单次被拦特殊落坑的免坑伤作用域、实际 IL 接点、枚举器恢复及与已有 ghost transpiler 的静态兼容。不等于真实 Harmony 同时安装成功、游戏运行通过或完整功能验收。

执行方结果由用户转述：正控 324/0，9 项新增负控各 0/1 且具名命中，550 源候选 full 通过。本独核未重跑、未读取这些执行结果的原始输出，按执行方证据分开记录，不能算独立实测。

没有真实 Harmony 双 transpiler 同时安装 / 运行后的补丁列表或生成方法证据，**该项缺证**。本轮不因此增加产品 guard，不为静态收口制造测试通过结论。

## 独立检查方法与边界

- PowerShell 7.6.5，login:false；只读最终产品、相关原生 decompiled、现有 ScopedNativeIterator 和 ghost 接点。
- 使用当前游戏父目录 BepInEx/core 的 Mono.Cecil，只读 `EtG_Data/Managed/Assembly-CSharp.dll` 的 Fall、FallDownCR、PitRespawn 与两种枚举器 Dispose；没有执行游戏代码、应用 Harmony、编译或运行测试。
- 未修改产品、测试、索引、他人工作；本文件是唯一新增的本轮审计产物。没有 Git 提交、推送、建票或 PR。
- 所有 IL offset 下述均来自实际游戏程序集，不从测试 stub 或 decompiled 行数倒造。

## 1. 产品免伤范围

最终产品文件 `src/EtgMultiplayerHiddenFloorEntry.cs`：

| 位置 | 核验结果 |
|---|---|
| :15 / :17 | ThreadStatic scope 只存这次 player 与 DungeonData，不是常驻玩家免伤标志 |
| :56 | Fall 在缓存被过滤目的地之前记 special，只包装这一调用返回的 FallDownCR 枚举器 |
| :91 | 只在有 session 的客机、非空且非 midgamesave 目的地下生成 special；host、无 session、普通空目的地与 midgamesave 不新增本作用域 |
| :98 | scope 绑定当前 Fall 的 player 与当前地牢 data，未写入全局 ImmuneToPits / PreventAllDamage |
| :107 | PitRespawn 工厂仅在同步 scope player 等于 __instance 时包装子枚举器 |
| :116 / :130 | 从免坑字段读取前的实际 owner 指令取 operand，不按 compiler 字段名或 Array.Find 选玩家 |
| :139 | 返回原 immune 或当前 scope 同 player、同 data 的免坑判据；只注入 PitRespawn 的该 getter 结果 |

没有新增 HealthHaver.ApplyDamage 全局前缀，也没有把火伤、敌弹、普通落坑或后续另一次 Fall 改成无伤。已有原版免坑与 Mermaid Gun 分支保留。

## 2. 真实 IL 与栈

### Fall / 作用域建立

实际 Fall：

- `IL_0173 ldfld PlayerController::LevelToLoadOnPitfall` 后紧接 `IL_0178 stfld PlayerController::m_cachedLevelToLoadOnPitfall`。
- 在此读值之后插入 Dup、special 判别、Stloc，保留原字符串供现有 filter 和 stfld；不额外消费写入对象，栈平衡。
- `IL_01CF call PlayerController::FallDownCR()` 后紧接 `IL_01D4 StartCoroutine(IEnumerator)`。包装函数消费 native iterator、special、player，再返回 IEnumerator，保留 StartCoroutine 的原接收者。
- 实际 Fall.InitLocals=true；未进入正常 Fall 主体的早退不使用新增局部变量。

### 父子枚举器绑定

实际 `PlayerController/<FallDownCR>c__Iterator14.MoveNext`：`IL_0753 call PlayerController::PitRespawn(Vector2)` → `IL_0758 StartCoroutine(IEnumerator)`。该同步调用发生在父 ScopedNativeIterator.MoveNext 的作用域内，所以 PitRespawn postfix 能绑定这次 player 的 scope；之后子枚举器每次恢复自己重新进入同一个 scope。

### 单次免坑 getter

实际 `PlayerController/<PitRespawn>c__Iterator13.MoveNext`：

- `IL_0680 ldarg.0`
- `IL_0681 ldfld PlayerController owner`
- `IL_0686 ldfld OverridableBool PlayerController::ImmuneToPits`
- `IL_068B callvirt OverridableBool::get_Value()`
- `IL_0690 brtrue IL_0700`

最终候选的滚动 owner / previous 在 get_Value 处分别对应 0681 / 0686。owner.operand 的字段类型真实为 PlayerController；插入 ldarg.0、ldfld owner.operand、bool reader 后仍留下一个 bool 给原 brtrue。未发现 owner 空、类型或栈阻断。

实际 PitRespawn 中该相邻免坑读取只有一处。`IL_06FB HealthHaver.ApplyDamage(...)` 仍保留；新增 true 只绕过这一处坑伤分支，不删除伤害调用。原有回坑动画、位置恢复及输入状态尾部留在原枚举器。

## 3. 跨 yield、其它协程、Dispose 与失败

`src/EtgMultiplayerScopedNativeIterator.cs:22` 的 MoveNext 在调用 inner 之前保存 previous、设置 scope，finally 恢复 previous；无论返回 true、false 或抛异常都恢复。scope 不是从一次 yield 到下一次恢复之间常驻的线程状态，所以 Unity 正常调度的其它独立协程不继承此次免伤。

`Dispose`（:34）同样在调用 inner.Dispose 期间进入 scope 并 finally 恢复；inner 不实现 IDisposable 时直接返回且不改变当前 scope。真实 FallDownCR/PitRespawn 的 Dispose 只置 `$disposing=true`、`$PC=-1`，没有伤害或额外剧情副作用。Current 仅读取 inner.Current，未改变 scope。

子协程启动时若同步调用发生在同一父 MoveNext 内，postfix 按 player 引用绑定，这正是所需的 FallDownCR → PitRespawn 传递。这里没有长期 flag、超时 flag 或全局免伤窗口。异常退出不残留 scope；未执行运行时协程调度，因此不将这些静态结果称为实测。

## 4. 与已有 ghost transpiler 并装

现有 ghost hook 安装在同一真实 `PitRespawn.MoveNext`，`src/EtgMultiplayerLifecycle.cs:221`；现有 `GhostPitRespawnTranspiler`（`src/EtgMultiplayerGhostForm.cs:144`）在实际 ApplyDamage 调用后添加 IsNetworkGhost 判断与提前 return。

静态组成关系：

- 新 transpiler 只在原免坑 getter 后插 reader，不删除或替换 ApplyDamage。
- ghost transpiler 的伤害后插入不改变 0681/0686/068B 的 owner / immunity 相邻序列。
- 因而两种排列顺序都保留各自匹配；ghost 的原伤害后提前退出仍然存在，并在实际执行到伤害调用时有效。
- 若 getter 判为 immune，原控制流本来就从 brtrue 跳过 ApplyDamage 及其后的 ghost 插入。新 special reader 返回 true 的情况同样走这个分支。这是条件控制流，不等于 ghost patch 被删除、失配或失效。

此前中间消息提到“special scope + network ghost 会绕过伤害后 early return”仅是上述条件分支推导；未证明该组合的自然触发、运行失效或功能回归，**本次不将它列为实质阻断，不要求添加新的 ghost guard**。不存在把“保留伤害调用”误写成“所有 immune 分支都会执行 ghost early return”的结论。

真实原版 IL 已读；但没有应用当前产品与 ghost patch 的真实 Harmony 同时安装证据。静态兼容与真实安装成功分开。

## 5. 最终证据分层

| 项目 | 本轮结论 |
|---|---|
| 最终产品 owner.operand 定位 | 独立静态接受 |
| 实际原版 IL 接点 / 栈 / 单一免坑 read | 独立只读 IL 接受 |
| scope 同一次 player 绑定 / yield / Dispose / 异常恢复 | 独立静态接受 |
| 与 ghost transpiler 两种静态组成顺序 | 匹配和原伤害后退出保留；未发现已证实阻断 |
| 正控 324/0、9 个负控、550 源 full | 用户转述执行方结果，未独立重跑 |
| 实际 Harmony 同时安装与补丁生成方法 | 缺证，未运行验证 |
| 游戏运行、Steam、多端、像素、正常流程 | 本轮未验 |

本独核可供主代理按源码/执行方证据口径收口；不把缺证补成通过，不将文本/IL 统计当功能完成率。后续 #1361 独立反驳仍与本票分开。
