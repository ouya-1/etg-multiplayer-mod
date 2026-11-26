# #1683 Goop 电化冷却候选

基线 `ad2bced5`；范围是基线恢复的原生电火花粒子冷却，不扩成实时变换时长或双端粒子相位。

`decompiled/DeadlyDeadlyGoopManager.cs:1908` 的 `AddGoopedPosition` 将同 manager 的既存格留给末支更新；`frameGooped`/`eternal` 拒绝只在本 manager 无该格且全局表已有他 manager 同位置格时检查。既存格末支只改寿命、`lifespanOverridden`、`HasPlayedFireOutro`、`hasBeenFrozen` 和 `lastSourceID`。基线批次传 `suppressSplashes=true`，不进入水花回调；末支只剩字典查格、`SetDirty` 写 mesh 脏位及 `GetLifespan`/`Mathf` 的数值计算，不构造或更换格，也不经调用重置电化。新格的 `IsElectrified` / `remainingElecTimer` 默认 `false` / `0`。`ElectrifyCell` 在非电化转电化时将冷却设为 0，续电只刷新 `remainingElectrifiedTime`。`LateUpdate` 分别递减两字段，电化到期先清标志，再检查粒子发射条件。

候选路径由实际 `GoopNativeRestoreBatch` 调用原生 Add 后写回 native cell。Native Add 的既存格末支来自反编译源码直接摘取到 `RefreshExistingCell` 执行；编译只包住该末支，明确剔除新格分支、跨 manager 的 all-goop/frame 来源判断和概率水花子句。另以 IL 确认 Add 方法无 `IsElectrified` / `remainingElecTimer` 字段写入。夹具新格仅用存储模型；未加载或执行 Unity 原生函数。

`GoopNativeWrite` 写标志前读实际 native `IsElectrified`：false→true 清冷却；true→true 保留本端冷却；目标非电化时清零。Wire 不传冷却字段，电化剩余时长不冒充冷却。没有跨端粒子相位保证。

以下是本票历史执行命令，结果不改写。当前夹具已随#1706增加必需的`-ResourceJson`输入；现役资源生成和复跑命令见[Goop恢复状态](issue1706-goop-reaction-state.md#当前复跑入口)，使用新的独占输出目录。

```powershell
pwsh -NoProfile -File tests/test_goop_electrified_restore.ps1 -GameDirectory 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' -OutputDirectory 'C:/Users/admin/AppData/Local/Temp/etgm-goop-electrified-1683-run1-20261126'
pwsh -NoProfile -File tests/test_goop_electrified_restore.ps1 -GameDirectory 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' -OutputDirectory 'C:/Users/admin/AppData/Local/Temp/etgm-goop-electrified-1683-negative-20261126' -ResetCooldownOnEveryWrite
```

作者离线验证：最终候选 155 项、0 失败；同版夹具用 `-SourceRevision ad2bced5` 得 155 项、21 失败。无条件清零负控预期退出 1，155 项、11 失败：1 秒组冷却被重置但发射计数仍为 4 对 4；0.5 秒组发射为 4 对 2。最终候选两组分别为 4 对 4、2 对 2。0.5 秒为压力用例，不是实测快照间隔；现役 fresh-cut 节流为 2 秒（非安装间隔）。旧 72/0 首候选保留为已拒绝记录。完整源码私有离线编译：607 源、0 错、48 警告。未实机、未独立验收。

独立静核提出的过期再电化补例已接入：每 0.125 秒执行摘取的原生电化更新，持续 2 秒后 `IsElectrified=false`、电化剩余为 0，粒子冷却仍有 0.275 秒；不手写该残余值、不经过非电化恢复清零。另一端重新原生电化并捕获，实际 RestoreBatch 复用原格后应清冷却，下一次更新发射。作者结果为 168/0；新增 `-KeepCooldownOnElectricEntry` 负控只去掉首次转电化的冷却重置，168 项中两条补例断言失败；原 `-ResetCooldownOnEveryWrite` 负控仍失败 11 项。三组都编译成功，清理生成源码/EXE，只留结果与日志。产品源码未因本次补例改动，未实机、未用 WINDOW；作者结果不充独立验收。
