# 付款提示源码核验

核验者`verify-rush629-fixed-product`，独立Opus只读；8调查调用、4源码，另读差异/旧预核。结论`confirmed`只限以下控制流，不是编译、原生API解析、像素或真实5秒寿命通过。

候选`4792d5e2fd06e1088c3150b8516e9817b020db71`，worktree `agent-a94663567a93a29a0`，基线`5086228f`。提交、clean和停止写入来自主控交接，verifier未执行Git；主控提供`rush629-fixed-source.diff`5–25仅新增hook与prefix。

- `src/EtgMultiplayerFoyerBossRush.cs:20–38`保原发车hook并挂付款trigger；31、33两处旁路保留。client+foyer+选中普通BossRush+未paid时34–36调用ShowInfoBox，位置为电梯transform+(0,2,0)，anchor同一transform，5f，保原中英文本；37 return false。缺实例、非client、非foyer、无选择、非BossRush或已paid均true。
- 同文件40–58、106–125及差异显示原选择、paid资格、发车未改。新增代码不写账号、paid、首次free/3、版本，不恢复旧列表/collapsed，不加sessionStarted门。
- `src/EtgMultiplayerFloors.cs:335–344`既有Ark同样用位置/Transform/5f/string形式，仅支持源码调用形状一致。
- `src/EtgMultiplayerMenu.cs:163–166`MenuText当前固定返回中文；两个字面量保留，不声称游戏语言能切英文。
- `src/EtgMultiplayerMod.cs:1127–1129`IsClient取HasManualPeer，沿原角色谓词。

此核未读执行日志、原生程序集签名或游戏；API编译由另行checker证据支持。未提出新的具体raw defect；未宽审历史原生资格/FSM或整体hook链。旧precheck针对87e9f81b，不能作修后执行证据。
