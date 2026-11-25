# 恢复容器装备尾部测试：refs #1583 #1587

本轮新增容器测试已由主控独立执行，作者未编译、未执行，双方均未实机。测试入口在肉包工作区，SourceRoot 可指 Vitals 当前源码或最终 integration；不改 Vitals 产品及其原测试，不 amend 已集成肉包提交。

`test_vitals_recovery_containers.ps1` 委托已过肉包 runner 的 `-RecoveryContainers` 模式，复用其边界文件、源码提取、独占输出和清理逻辑。原 398 项 Main 只编译，不选择或执行；不开新模式时仍选择原肉包 Main。报告的 suite 与 boundaries 按模式区分，不能把新容器结果记为原 398 项重跑。

## 实际范围

- 从 SourceRoot 提取实际 Encode/DecodeClientJournal、Encode/DecodeCheckpointPlayer、Encode/DecodeHostCheckpoint，完整执行两人主机外壳的头、嵌套玩家长度、后续统计行、生命记录、NPC 总账及最终统计装备尾部。
- 提取实际 Inventory、PickupState、Crest snapshot 的编解码与 Crest 校验，直接编译同一 SourceRoot 的 CrestOfferingWire。Crest present 包含真实 token、提交交易；有被动装备时同时保留其 305 库存索引。0 件装备的 present 场景保留交易而没有库存 token。
- 实际 ReadRecoveryEquipmentText、库存回退和 CardItemsText/ApplyCardItemsText 执行；测试 0、80、416 个装备 ID。416 件按 128 枪、256 被动、32 主动放入真实 Inventory 编码，避免以超限单个数组伪造输入。
- 新装备字符串故意与库存 ID 不同；主机统计装备字符串又与玩家字符串不同，使删去任一新尾部后只靠库存回退不能假通过。旧容器由 d8dde9b8 的实际 writer 生成，验证无新尾部时回退库存，包含 Crest null/present。
- 检查后续资源、Vitals、原生统计哨兵、协同、已领/待处理记录、NPC 字节总账、世界序号及两名玩家的统计和生命记录没有被装备尾部吞掉。截断非空文本与多余后缀应拒绝；完全省略空文本尾部仍可按旧无尾部语义读取。

## 保留的替身边界

Vitals 与协作统计使用 SourceRoot 的实际记录宽度，内容仍是肉包派生的哨兵替身，不代替真实 Vitals 内容、网络分页或原生统计验收。NPC 交易与原生上下文的内容 codec、路线/NPC 总体校验也为明确替身；NPC 贡献列表为空。实际容器的方法体、长度、顺序和最终尾部未替换。

不执行装备挂载、实际恢复调度、完整 Apply、伤害或 Unity。StatModifier 类型含原生已有布尔字段，默认只作编译边界，不要求尚未集成肉包修复的 Vitals 分支保留它；显式添加 `-ExpectMeatBun` 后，对新容器断言肉包标记保留、同值永久增益未标记，旧 writer 则仍无标记。没有自动探测后跳过断言。

HostCheckpoint 覆盖的是实际 raw payload 整层外壳，不包含磁盘 Pack/Unpack、原生上下文语义、统计内容和恢复 lifecycle。原先 398/0、旧 398/19 FAIL、Turbo 280/0 的结论不改写。

## 第一阶段：Vitals 当前源码

以下第一阶段命令已由主控在 r3 独立执行，作者没有运行；入口默认创建全新独占 TEMP 输出并记录 SourceRoot、模式和预期标记选项。

```powershell
$main = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod'
$tests = Join-Path $env:TEMP 'etgm-audit2-meatbun-20261125/tests'
$pwsh7 = 'C:/Program Files/PowerShell/7/pwsh.exe'
& $pwsh7 -NoProfile -File "$tests/test_vitals_recovery_containers.ps1" -SourceRoot "$env:TEMP/etgm-audit2-vitals-20261125/src" -DecompiledRoot "$main/decompiled"
```

等价共享入口为 `test_recovery_meatbun.ps1 -SourceRoot <Vitals/src> -RecoveryContainers -DecompiledRoot <只读decompiled>`。此次不重复普通肉包旧入口回归。

## 第二阶段：integration 合入 Vitals 后

此阶段已由主控执行718/0，结果见执行状态；第一阶段不带肉包标记断言的通过，不代替两项新行为的组合验证。

```powershell
& $pwsh7 -NoProfile -File "$tests/test_vitals_recovery_containers.ps1" -SourceRoot "$env:TEMP/etgm-audit2-integration-20261125/src" -DecompiledRoot "$main/decompiled" -ExpectMeatBun
```

主控运行前冻结所指源码；若 SourceRoot 的产品依赖闭包变化，先补测试闭包再重新冻结，不以编译失败当行为失败，不静默切回其他检出。未使用 WINDOW，N/T 不适用。

## 执行状态

- 主控 r1、r2 均在抽取 VitalsEquipBytes 时以 `Source member not unique` 停止，保留 NOTRUN，未到编译或行为测试。实际三个常量各自声明；原字段 regex 同时把 VitalsRecordSize 初始化式中的 VitalsEquipBytes 引用当成了声明。已将锚点改为访问修饰符、类型、精确声明名与赋值/分号，并保留唯一匹配校验；Stats 常量链使用同一修正。修正时静态核对 r1 指定目录尚未创建，没有清理或覆盖它。
- 2026-11-25 主控回传独立 r3：SourceRoot 为 `%TEMP%/etgm-audit2-vitals-20261125/src`，`ExpectMeatBun=false`；compile exit 0、run exit 0，670 checks／0 failures，PASS；cleanup=`SCRATCH_REMOVED_LOGS_RETAINED`。此结果是主控执行，作者未重跑，不将之前 NOTRUN 改写为通过。
- 最终 integration 产品`c59e5e08`由主控独立执行`-ExpectMeatBun`，输出`%TEMP%/etgm-audit2-integration-containers-r1`：compile/run均0、718 checks／0 failures，PASS，scratch已清理。新增48项明确核肉包标记与同值永久项，旧writer仍按无标记语义读取；不是原肉包398项重跑或实机通过。原肉包398/0、旧398/19 FAIL、Turbo280/0保留原口径。
