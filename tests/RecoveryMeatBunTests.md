# 肉包恢复标记：#1587 独立执行交接

基线 `main d8dde9b8`，分支 `fix/audit2-meatbun-20261125`，工作区 `%TEMP%/etgm-audit2-meatbun-20261125`。作者负责实现与差异审查，编译和测试由独立执行者及主控完成，未实机、未部署。独核已回传无阻断；票面更新与集成合入由主控处理。

## 格式与边界

产品只改 `EtgMultiplayerRecoveryState.cs` 中 Capture、Encode、Decode、Apply 的 modifiers 段。旧记录仍是 stat 的 Int32、modifyType 的 Byte、amount 的 Single，共九字节。

仅存在 `isMeatBunBuff=true` 时，Inventory 末尾追加 UInt32 标记 `0x3146424D`（MBF1），再按已保存的 modifier 顺序写一个 Boolean。没有重复的数量字段，也没有改旧记录。新解码器允许末尾完全不存在，此时全部标记为 false；有尾部时先识别标记、按原数量读取，并保留原有的严格末尾检查。

客户端日志在 `EtgMultiplayerRecoveryJournal.cs` 的 Encode/Decode 中用 Int32 长度包裹 Inventory；检查点玩家在 `EtgMultiplayerHostCheckpointState.cs` 的 Encode/Decode 中同样按长度截取；NPC 主机日志 `EtgMultiplayerNpcHostJournal.cs` 也使用独立长度。尾部不会占用后续 Vitals、统计或 NPC 段。不修改外层格式常量、文件封装或 Unpack 条件，与 Vitals 修复分开。

这是新读取器对旧无标记 Inventory 的兼容。旧资料本来没有保存来源，不能推断其中哪个相同数值的增益属于肉包，因此保持 false，不宣称能追补已丢失的信息。无标记时新编码仍能由旧解码器读取；带新尾部的 Inventory 不宣称能交给旧二进制读取，也不宣称混合构建互通。

## 测试实际执行什么

- 从所选产品源码提取完整 Capture、Inventory 编解码与校验、Apply，以及客户端日志和检查点玩家编解码，不用手写的恢复函数代替。
- 从只读反编译源码提取原生 HealPlayerItem 的 DoEffect、GetHealingAmount、RemoveTemporaryBuff，以及 PlayerController.Damaged 的末尾 ownerless 清理段。测试启用临时增伤并把治疗量设为零；受伤测试只执行正常非致死路径末尾清理，不模拟完整伤害、死亡或 Unity 帧。
- 同数值永久 Damage 增益与肉包同时存在；检查捕获过滤、编解码、新玩家安装、旧回调无法删除新引用、原生标记清理、多次保存、连续受伤、多个标记与 256 个 modifier 边界。
- 从基线提取旧 Inventory 编解码器和旧容器编码器，覆盖旧无尾部 Inventory／日志／检查点读取，以及无标记新写入仍能由旧解码器读。旧容器编码器仅重命名并改接同基线 Inventory 编码器。
- 日志／检查点测试在 Inventory 后保留 Vitals、统计、交易及世界序号哨兵以检查嵌套边界。Vitals、统计和 NPC 辅助 codec、客户端日志总校验为夹具替身；装备为空，相关回调被调用就失败。未覆盖真实文件封装、NPC 状态语义、装备副作用与真实恢复调度。伤害数值仅用倍率乘积模型，不当作完整 PlayerStats 验收。

相邻既有恢复夹具仅补齐原生已有的 `isMeatBunBuff` 字段，Turbo runner 的原生字段提取名单同步增加该字段；不改旧断言，不重写旧失败。作者未运行这些测试；Turbo 的独立执行结果见下，其他既有恢复测试未重跑。

## 独立执行结果

2026-11-25 主控在本会话回传：Parfit 独核无阻断，当前肉包 fixture 为 398 checks／0 failures；同一 fixture 绑定旧源码为 398 checks／19 failures，保留真实 FAIL，不改记 PASS；Turbo 为 280 checks／0 failures。入口生成物已由执行侧清理。主控完整编译为 572 源、0 错、49 警告。作者没有重跑或冒称亲自执行，上述离线结果不替代真实恢复或正常难度实机验收。

## 给独立执行者的命令

在 PowerShell 7 中执行；每次默认创建独占 TEMP 输出，保留日志与 result.json，清理本次生成的源码与可执行文件。若清理被拒，保留 BLOCKED，不另换路径绕过。

```powershell
$main = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod'
$worktree = Join-Path $env:TEMP 'etgm-audit2-meatbun-20261125'
$pwsh7 = 'C:/Program Files/PowerShell/7/pwsh.exe'
& $pwsh7 -NoProfile -File "$worktree/tests/test_recovery_meatbun.ps1" -DecompiledRoot "$main/decompiled"
```

同一测试对修复前源码复现，预期编译成功、行为 FAIL 且退出非零；不能将编译失败算复现，也不能把预期 FAIL 改记 PASS：

```powershell
& $pwsh7 -NoProfile -File "$worktree/tests/test_recovery_meatbun.ps1" -DecompiledRoot "$main/decompiled" -SourceRevision d8dde9b8
```

完整编译从主仓权威入口调用并显式指定隔离源码，使游戏程序集引用仍解析到安装目录。此命令不启动游戏、不部署：

```powershell
& $pwsh7 -NoProfile -File "$main/tools/build_review_candidate.ps1" -SourceDirectory "$worktree/src"
```

相邻恢复回归可先运行现役 Turbo 入口，其余按独立执行者选定范围运行；不恢复已取消的哈希门或把缺依赖当通过：

```powershell
& $pwsh7 -NoProfile -File "$worktree/tests/test_npc_turbo_recovery.ps1" -DecompiledRoot "$main/decompiled"
```

## 与 Vitals 的后续集成验证准备

这里只记录准备方案，尚未修改或运行未就绪的 integration。肉包标记位于有独立长度的 Inventory 内部；Vitals 新装备文本尾部位于日志／检查点玩家容器末尾，两个层级不同。合入后仍需绑定同一集成源码运行两套 fixture，不能沿用分支结果声称共存已验。

已只读核对 Vitals 当前候选：容器 Decode 新增 `ReadRecoveryEquipmentText` 调用，Encode 新增装备字符串及显式空 Crest presence。肉包 fixture 届时需要补的最小测试闭包如下；本次提交不提前改这些已通过的测试：

1. 提取实际 `ReadRecoveryEquipmentText`，连同其旧载荷回退所需的 `CardItemsText`、`RecoveryInventoryItems`、`AddRecoveryItem`，补 `System.Globalization`；不要用返回空串的假 helper 只求编译通过。
2. 在肉包 PlayerVitals 替身增加 `equipText`，在同一日志／检查点用例同时放入长装备文本、肉包 modifier 和同值永久 modifier。保留实际 container codecs，断言文本完整、内层标记和后续哨兵对齐，再对恢复后的新玩家执行原生受伤清理。
3. 当前空 Crest 替身只允许 EOF／拒绝写入；新容器会显式写空 presence。届时按实际 null Crest presence 读写补齐此替身边界，不能吞掉后续装备字符串，也不能删去实际容器代码绕开依赖。非空 Crest 仍不在此夹具范围。
4. 保留基线旧容器 writer、旧无标记 Inventory 与新版读取测试，同时覆盖无装备文本尾部时的实际库存回退；保留修复前 398／19 的独立旧 FAIL，不用集成后的不同检查数覆盖它。
5. 从同一集成检出运行肉包入口和 Vitals 的 `tests/test_vitals_inventory_temp.ps1 -Out <全新独占TEMP目录>`，后者分别使用 `-Control Current` 与 `-Control Baseline`；实际参数以 Vitals 冻结入口为准。肉包的 5 字节 Vitals 哨兵只检查容器布局，不证明真实 Vitals 网络、分页和结算行为；这些由 Vitals 专项 fixture 验证，完整编译由主控执行。

未使用 WINDOW，N/T 不适用。集成共存尚待上述执行，保留旧 FAIL/BLOCKED。
