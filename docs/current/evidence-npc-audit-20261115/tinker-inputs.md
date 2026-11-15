# Tinker 空响应事件：具名输入与独立验证

2026-11-15，refs #1021。**PR1025已合入，原源码/离线判据3/3关闭，源码已合入、实机未验。** 实施基线 `5dbbe2e3`，产品候选`63c95eb7`，并当前main后的`2819026a`包含compat285、Sell与并行武器/流程修复。分支 `fix/npc-response-null-events-20261115`，专属工作树 `C:\Users\admin\AppData\Local\Temp\etgm-npc-response-null-events-20261115`。实现、独立命令执行和静核分开；实际结果见末节。下列资产/IL依据是只读绑定，不是游戏执行结果。未用 WINDOW，未实机/部署/发行。

## 确定缺陷与限定修改

联机会话中，`TryShowNpcResponses` 将任意 null 选项事件判为非法，在显示菜单前关闭 scope；后续 `NpcResponseUpdatePrefix` 跳过这个已关闭 action。Tinker 的合法交付对白正好使用 `[null, no]`：同意只结束当前对白、继续同一顺序状态；拒绝发送 `no` 转入 Disappointed。原实现使两个选项都无法正常显示，阻断发生在付款和完成旗之前。

产品仅从 `src/EtgMultiplayerNpcResponses.cs` 删除逐元素 null 拒绝。保留数组存在性、数组长度、选择索引、选中事件身份及既有会话/玩家/FSM检查；沿用 `SendNpcResponse` 的 `Finish()` 后 `Fsm.Event(value)`。没有新增 guard，也不把空事件替换成 FINISHED 或另造成功事件。

## 四层实际资源

只读输入：安装游戏的 `EtG_Data/StreamingAssets/Assets/shared_auto_002`；四个 FSM 名称均为 `PRESS_DEMO_SHERPA_FSM`。表中状态编号是该资源 states 数组的零基索引，PathID为资源对象定位值，不是文件身份回执。

| GameObject | GameObject PathID | PlayMakerFSM PathID | 含空同意事件的状态（零基索引） |
|---|---|---|---|
| NPC_Shortcut_Sherpa_Unlock1 | -6572832404708650903 | -4444795183254008227 | Give Blanks（4）、Give Coins and Keys（12）、Give Meta（19）、Give Token（24） |
| NPC_Shortcut_Sherpa_Unlock2 | 5439450159062012480 | 8748484603528869539 | Give Armors（4）、Give Coins and Keys（12）、Give Meta（19）、Give Token（24） |
| NPC_Shortcut_Sherpa_Unlock3 | -3943766826177547970 | 1769218726896592114 | Give Poops（51）、Give Coins and Keys（10）、Give Meta（17）、Give Token（22） |
| NPC_Shortcut_Sherpa_Unlock4 | -1277629902493127038 | 725130059549319545 | bask（51）、Give Coins and Keys（10）、Give Meta（17）、Give Token（22） |

上述16个状态均为 `isSequence=1`，第一个 DialogueBox 含两个 responses、两个 events。第一事件的序列化字节长度为0，第二事件字符串为 `no`。例如 Unlock1/Give Blanks 的响应文本键是 `#SHERPA_UNLOCK1_STEP1_RESPONSE_GIVE` 与 `#SHERPA_RESPONSE_KEEP_GENERIC`；不是缺失事件数组或数量不匹配。

具名流程：条件不足走 Reminder；交付对白选 `no` 走 Disappointed，再沿后续元素检查和 RESTART 返回 Idle；同意则继续 TakeConsumable/TakeSherpaPickup 等原生 action。四组 Test Completion 分别检查30101–30104、30201–30204、30301–30304、30401–30404，再写对应30100/30200/30300/30400个人完成旗。Unlock4 的 `bask` 只检查生命并继续对白/旗，没有扣血 action。以上是资源静态绑定，不声称真实付款、拒绝重试或四层解锁已经运行通过。

## 反序列化与原生语义

主仓 `decompiled/HutongGames.PlayMaker.Actions/DialogueBox.cs:304`：选项消费后清输入/文本，`:306` 调用 Finish，`:318` 调用 `Fsm.Event(events[responseIndex])`。

只读安装版 `EtG_Data/Managed/PlayMaker.dll` 的 IL：

- `ActionData.LoadArrayElement` 在 `IL_025d` 调用 `FsmUtility.ByteArrayToFsmEvent`，`IL_0264` 将结果写入数组。
- `FsmUtility.ByteArrayToFsmEvent` 在 `IL_000a` 判断字符串是否为空，空值分支 `IL_0018: ldnull`、`IL_0019: ret`。所以这里实际得到 null，不能假定为空名的 FsmEvent 实例。
- `Fsm.Event(FsmEvent)` 在 `IL_0001` 对 null 跳至 `IL_0010: ret`。它不派发事件，顺序 action 仍因先前的 Finish 得以继续。

未将反编译源码、游戏 DLL 或资源原件复制进仓库；runner 也不加载或执行 PlayMaker.dll。

## 夹具及替身边界

`tests/NpcResponseTests.cs` 使用现役产品 NpcResponses/CrestConversation/NpcInteraction 和真实 Harmony，继续提取指定反编译根的 `DialogueBox.OnUpdate/OnExit/ShowResponses`、`GameUIRoot.DisplayPlayerConversationOptions/GetPlayerConversationResponse` 方法执行；Crest 原生过渡方法只满足已有编译依赖。

新增用例在主机/客机分支各走相同 `[null, no]` 输入：菜单显示、`Finish → Event(null) → continuation`、继续一次后不重复、`no` 转出且不继续、同一对白 action 重新 OnEnter 后可同意。FSM 的 Event(null) 无副作用、顺序 action 调度和拒绝目标状态由夹具建模；continuation 只记录进入次数，不模拟付款成功。真实 DialogueBox.OnEnter、Unity对象/渲染/协程、完整 PlayMaker FSM、玩家关联收尾、存档及网络仍不在这份运行证据内。

旧“null event refused before display”断言已撤换；保留缺数组、错长度、索引越界和事件身份负控，并增加 null→具名及具名→null 的选择后变更拒绝。保留原12个产品变异负控，新增 `reject-null-event` 和 `skip-null-finish`；执行者必须看到正常编译后的行为失败，编译失败或缺 summary 不算负控通过。未修改公共 `NpcInteractionBatchTests.cs`。

## 独立执行入口

在专属工作树运行以下两个独立进程；第一个选择旧产品源码，第二个选择当前未提交候选，使用同一份当前夹具。`SourceRevision` 同时选择三个产品源文件，不选择历史 runner/测试文件。修前失败应保留为 FAIL，不能反记通过；只有修后 baseline 成功才继续执行14个变异负控。

```powershell
pwsh -NoProfile -File .\tests\test_npc_responses.ps1 -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceRevision 5dbbe2e3
pwsh -NoProfile -File .\tests\test_npc_responses.ps1 -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled'
```

runner 不再使用哈希、旧 manifest 或根据工作树父目录猜安装路径。每次新建 `%TEMP%/etgm-npc-responses-<guid>`，输出 `NPC_RESPONSE_OUTPUT` 与 `NPC_RESPONSE_RESULT`。可显式给 `OutputDirectory`，但须为不存在的同前缀 Temp 直接子目录；不复用旧输出。

准备、编译和执行在 try/finally 内；记录编译/测试进程，仅在它们退出且无当前输出消费者后清理本轮明确生成的源码/EXE/依赖副本。删除前核绝对路径、祖先及文件重解析点、目录/文件所有者；只用 PowerShell LiteralPath 删除已登记文件，不递归删目录，不动 local。保留编译日志、运行日志、stderr 和 result.json；清理受阻标 BLOCKED 并以失败退出，不绕过。功能结果与 cleanup 字段分开读取。

冻结交接路径仅四个：产品文件、`tests/NpcResponseTests.cs`、`tests/test_npc_responses.ps1`、本文。Ox 保留此前“同层新角色未恢复additionalItems，但永久丢物/任务阻断缺证”的限定结论，本候选不改它。

## 实际执行与独立静核

同一当前夹具：旧`5dbbe2e3`为**65检查/12失败**，编译0、test/runner1；候选**65/0**，编译/test/runner均0。14个变异各编译0、test1且有完整summary；候选runner按预期负控失败整体退出0，不以编译错误当检出。

| 负控 | 行为失败数 |
|---|---|
| reject-null-event / skip-null-finish | 12 / 6 |
| no-local / no-epoch / no-dungeon | 9 / 5 / 1 |
| no-player-pair / no-state / no-fsm-active | 1 / 1 / 2 |
| no-action-active / no-action-finished / no-selected-identity | 1 / 1 / 3 |
| finish-before-callback / no-cleanup / no-bar-generation | 16 / 36 / 2 |

每个夹具编译仅1个CS0649警告（BasicInteractItemGiver.m_pickedUp替身未赋值），stderr为空。旧结果`%TEMP%/etgm-npc-responses-9ee92dd58d2c43ff84b21393aa0d01ba`；候选及14负控`etgm-npc-responses-1a56dbec5fdc42c1b24c1794166c88b0`。保result和日志，生成源码/EXE/依赖副本全部按runner清理。

`2819026a`完整编译**489源/18引用/63PNG、0错/102警告**，编译/runner均0；显式引用该DLL的NPC IL **175/0**，夹具编译/test/runner均0。构建结果与保留DLL在`%TEMP%/etgm-npc-tinker-candidate-20261115-121738-43c759efcbc64548b075843c1168354a`，compile scratch已清；IL结果在本树`build/npc-native-il-403972ef498a4fe196d26d14aafd5d81`，EXE/Cecil副本已清。未重复其它已结束套件。

独立静核接受：重新读实际四FSM的16个顺序状态，并核安装PlayMaker的Finish登记、CheckAllActionsFinished移除完成项和ActivateActions接续；null Event无跳转与夹具对应。运行中的顺序调度、no转出、手动OnEnter重进仍是替身，未覆盖完整FSM最终FINISHED、实际付款或四层解锁。人工Select(-1)负控显式hasSelectedOption=true，原生GetPlayerConversationResponse返回该值再由真实产品拒绝负索引，不表示普通UI能够选负数。全部结果只证明限定源码/离线行为。
