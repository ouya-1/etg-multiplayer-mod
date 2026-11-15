# #1085 Clone 等待恢复离线夹具

产品基线 `353c91ee`。本提交只编写夹具和维护现役入口，作者未编译、运行测试、游戏或部署；验收由 Wegener 独立执行。#1085 实时票面为 0/3，本交付不补勾。

执行入口是维护后的 `tests/test_recovery_completion.ps1`。不带 `-CloneRecovery` 执行原 RecoveryCompletionCases；带该开关执行 Clone 专项。两套使用同一份完整 `EtgMultiplayerRecoveryCompletion.cs` 和相同的原生端点替身。每次 `-OutputDirectory` 必须是从未存在的 TEMP 直接子目录，例如：

```powershell
pwsh -NoProfile -File tests/test_recovery_completion.ps1 -CloneRecovery -OutputDirectory "$env:TEMP/etgm-flow1085-clone-r1"
pwsh -NoProfile -File tests/test_recovery_completion.ps1 -OutputDirectory "$env:TEMP/etgm-flow1085-completion-r1"
pwsh -NoProfile -File tests/test_recovery_completion.ps1 -CloneRecovery -NegativeControl capture-waiting -OutputDirectory "$env:TEMP/etgm-flow1085-negative-capture-r1"
```

源码可通过 `-SourceDirectory` 指向整合后的产品 `src`。不要调用旧 `verify_recovery_completion_spans.ps1`：它仍依赖已取消的 SHA/逐字身份规则，不是本 runner 的依赖。当前抽取使用现役 extractor 的 `$PSHOME` Roslyn 和成员位置记录；不生成整库 build/cache，不新增输入身份回执。失败后用新的输出名保留旧失败。

## 真实方法与端点

| 环节 | 实际执行范围 | 明确边界 |
| --- | --- | --- |
| Capture / journal payload | 完整 CaptureClientJournal、ValidateClientJournal、EncodeClientJournal、DecodeClientJournal，完整 Vitals record/core codec | 背包序列化为余额小桩，NPC/交易/监狱为明确空段；托管 payload 不冒充历史格式磁盘文件 |
| ACK completion | 完整 RecoveryCompletion.cs；完整握手 current/matches/build/send/handle、TickClientRecovery、TickClientHostContinuation | admission、ready、ProtectForRecovery、RestoreClientJournal、PersistClientRecovery 是旧套件端点；存盘端点只记调用，立即再捕获在专项中显式调用真实 Capture/codec |
| receipt | 完整 CaptureClientJournalRestore、identity/owned/current/committed/renewable/renew、wallet copy、bytes 比较 | 第一次安装背包/账本由 SavedClone 准备；安装后的 localVitals 指向真实冻结 snapshot.vitals，绝不指向原 journal.vitals |
| 跨层续接 | `FixtureRenewCompletedJournal` 从 RestoreClientJournalTransaction 抽取完整已有 receipt 的 if 分支，再调用完整真实 renewable/renew | 包裹事务、容量管理、首次恢复安装不执行；投影另名和源位置记入结果，不能声称完整 RestoreClientJournalTransaction 已测 |
| Vitals→主机 Clone | 完整 LocalVitalsReady、TickPlayerVitals、Build/AcceptVitalsReport、AcceptPlayerVitals、CoopSlotConnected、TryBeginTeamClone | 传输直接交付数组；stats/curse/meter/ObserveCoopVitals 为端点；PrepareLocalClone/StartCoroutine 只记录所选槽与目标楼层，不执行原版 Clone、消费物品或 Unity 协程 |
| 倒地 / 救起 | 真实 ApplyLocalDowning、Apply/RestoreCoopPlayerNative、RestoreCoopPlayer 等方法 | Unity/HealthHaver/渲染/碰撞为可注入故障替身，pit/status/ghost-shot 等辅助端点不实机执行 |

旧 Managed 比较新增 `localVitals.flags` 和 `localCloneWaiting`，失败及原生回调期间的发布检查包含两者。原套件 journal 替身新增 vitals；为当前真实方法补上 Ark factory 标志、drill/chest/ghost 等依赖。CoopLife 的 `revival` 枚举不在当前产品 CopyRecoveryLife/RecoveryLifeSame 的快照比较范围，因此原反射退休用例明确排除该字段，不能把它算成已验证的 completion 租约；本票不修改产品或扩展该租约。

## 判据与反控

- Capture 独立覆盖 alive/downed × waiting false/true，以及原生已死但 localDowned 尚未置位。输入 localVitals.flags 不预置成功位。
- 同层同死贯通 Capture→payload 编解码→真实 receipt 冻结→完整 ACK→立即 Capture→Vitals tick/codec→主机 Accept→TryBeginTeamClone。主机 life.deaths 为 d−1 的合法滞后单列正例。
- 反例分别覆盖旧缺 bit4、alive journal、ACK 的更新死亡、当前 before 的更新死亡、host life 更新死亡、已经救起、revivedDeaths 已追平但仍倒地、native 已活、receipt 已续 F+1 而原 journal/snapshot 仍 F。原 journal、snapshot、运行时 vitals 的引用关系有显式断言。
- `before-old-death` 仅为隔离 before 判据的合成状态（before=d−1、ACK=d）；不宣称正常恢复会产生死亡计数倒退。更新死亡反例仍独立保留。
- `snapshot-not-journal` 把运行中的 snapshot 位改为 5、原 journal 保持 1，验证资格读取真正原始记录；hostResume waiting false/true 均保持原路径。
- health / clear RecoveryInput / damage-protection 在真实 completion 调用处抛错，验证 flags/waiting 不发布、未 Persist、失败实例不因重复 ACK 重放。正常完成重复 ACK 也不重放。
- 15 个负控直接修改本次抽出的产品体或完整 completion 副本：去捕获、捕获伪造、去 Publish、去楼层/before/after/life/revived/原位/nextDown 条件、把 life≤改成=、错用 snapshot、去 Vitals 等待位、去 Clone consumer、提前发布。每个必须编译成功、测试退出 1、对应具名 FAIL 且摘要数量匹配；编译/抽取失败不算负控证据。

没有真实历史 format12 输入。本套用当前 payload codec 的缺位记录验证不补造 Clone 资格，不将其称为 format12 文件读取通过；外层版本兼容遵循既有产品，本票不自造历史文件。也没有真实进程重启、Unity/Harmony、原生 Clone 消费、网络丢包或全流程验收。未用 WINDOW，N/T 不适用。

## 输出与清理

现役 runner 移除 SHA、输入前后身份断言、默认 local 和回收量统计。日志、result.json、无哈希成员位置元数据保留；生成源码和 exe 在 finally 逐个清理。清理前验证绝对路径、TEMP 父目录、所有祖先/目标无重解析、输出与目标所有权、无活跃进程消费者；拒绝清理会写 BLOCKED 并保持失败，不绕过。不递归删除、不调用 local 清理之外的替代入口。
