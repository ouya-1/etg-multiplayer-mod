# Tonic库存恢复定向夹具

基线 `1edb9da5`，专属分支 `fix/npc-turbo-recovery-20261115`，refs #1027。**已PR1032合入，原源码/离线判据3/3关闭，源码已合入、实机未验。** 作者编写、主线独立执行，真实红绿与完整编译结果见末节；旧失败保留，不将源码/离线检查当原生验收。

产品只在 `ApplyRecoveryInventory` 创建新 `ownerlessStatModifiers` 后，清空原生三个 `m_turbo*` 引用。后续原生 `LateUpdate → UpdateTurboModeStats` 按当前Turbo开关正常创建、加入和重算。仍不保存 `ignoredForSaveData` 修饰，不改恢复格式、模式开关或恢复调度。当前关联 #1027；作者未执行，独立执行结果如下。

## 来源和边界

- runner从当前产品文件提取完整 `CaptureRecoveryInventory`、库存编解码、校验和 `ApplyRecoveryInventory`；不以手写安装函数替代列表重建。
- 从指定反编译目录提取 `PlayerController.UpdateTurboModeStats`、三个私有缓存字段、`PlayerIDX`、`IsPrimaryPlayer`、`GameManager.IsTurboMode`、`StatModifier.Create`及字段/枚举、属性枚举和Turbo静态默认倍率。唯一语法变换是将 `IsPrimaryPlayer` 表达式体转为等价C#5 getter。
- runner检查 `LateUpdate` 首句调用该方法，夹具直接驱动该方法；不执行Unity帧循环。属性求值器按原生 `PlayerStats.cs` 的 `base * multiplicative + additive` 模型实现，仅消费ownerless列表，不读取Turbo缓存或开关来代填结果。
- 系数采用反编译源码默认值，不宣称已加载实际资源中的序列化系数。NPC实际资源和完整恢复调用链沿用独立静核来源，本runner不加载FSM/资源、不执行网络恢复调度。
- 库存装备列表为空，装备回调和单件物品编解码为抛错边界；恢复的持久修饰及其库存编解码走真实产品。健康、资源、Unity组件是替身，不代完整插件编译、装备副作用或实机。

## 判据

1. 主机本地玩家、客机网络slot1/slot3均为原生 `PlayerIDX=0`。开启Turbo后先由提取的原生逻辑建立缓存，再对同一玩家执行真实库存恢复；新插件/新玩家场景也先正常建立自身缓存，不移植旧玩家缓存。
2. 恢复换列表、清三缓存，模式不变；下一次原生更新建回三个瞬态修饰并重算一次。随后12次更新不换引用、不再重算、不叠乘；再次安装新快照后仍各一份。
3. 持久移动加法/乘法、翻滚和敌弹乘法、伤害加法保持；与Turbo作用于同一属性的持久修饰不能被误删。额外ignored瞬态不进快照，也不被产品保留。
4. 关闭Turbo只清Turbo修饰，持久修饰保留；连续关闭幂等、重新开启恢复。初始关闭和恢复前关闭均覆盖。
5. 原生角色对照单独驱动真正的 `PlayerIDX=1` 分支：只有移动/翻滚缓存，没有额外敌弹因子。此对照不把原生第二玩家塞入产品仅恢复PrimaryPlayer的路径；网络slot不等于原生PlayerIDX。
6. 恢复前角色不符的既有拒绝应保留原列表与缓存，不提前清理。

## 独立执行命令

在本worktree根目录，用PowerShell 7、NoProfile执行。默认每次生成唯一Temp直系子目录，拒绝复用输出；保留日志/result.json，检查路径、祖先重解析点、所有权和活跃消费者后仅删除本次四个scratch文件。

```powershell
pwsh -NoProfile -File .\tests\test_npc_turbo_recovery.ps1 -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled'
pwsh -NoProfile -File .\tests\test_npc_turbo_recovery.ps1 -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceRevision 1edb9da5
```

第二条是同夹具、修前产品的负控：完成编译后出现缓存重建/属性恢复的行为失败。runner仍记录 `FAIL`、返回1，不把预期旧失败改写为通过；编译/提取失败另计，不能充当行为负控。

另外三个既有恢复夹具 `MetronomeRecoveryTests.cs`、`RecoveryJournalIncomeTests.cs`、`RecoveryInventoryFailureTests.cs` 仅补齐原生已有的三个私有字段，使真实恢复方法能访问相同结构；未改旧断言和旧失败。未重跑这些已结束测试。未使用WINDOW。

## 独立执行结果

同夹具对旧`1edb9da5`执行**280检查/105失败**，编译退出0、test/runner1；候选`c43dbc57`的冻结改动为**280/0**，三个退出均0。旧输出`%TEMP%/etgm-npc-turbo-recovery-run-3616efa817aa47d6931ed85488fc4d39`，候选输出`etgm-npc-turbo-recovery-run-fb422ffcb438437c880b137edf6829e2`。生成源码和EXE均已清，仅保result/日志；没有执行游戏或写入实际恢复存档。

正常合并最新main后的`ab3f1543`完整编译：**489源/63PNG/18引用，0错/102警告，编译及runner退出0**。结果和保留DLL在`%TEMP%/etgm-npc-turbo-candidate-d89d13b1608b448996de34c34489d6c9`；编译scratch已清。Tinker/武器等并行修复保留，不重复已结束局部套件。

独立静核接受产品与夹具限定范围：原生换装/死亡已有清三缓存的同类生命周期；当前清理在既有资产/角色/恢复校验和装备预创建之后，持久修饰按原路径随后恢复。真实同一player及PlayerIDX分支成立，未将其它瞬态修饰扩入修复。三个旧fixture只补字段而未重跑。静核和普通CLR结果不代真实资源倍率、帧序、Unity帧循环或原生完整库存副作用验收。
