# Bullet King合法敌人ID 0修复（2026-11-22）

关联 #1385 / #77 / #6；基线 `origin/main` `588749ec`（compat335/wire255）。与 #1378 `0x15`敌弹模板owner修复范围不同。

`EntityIdAllocator` 从0开始分配，`EnemyState.wireId` 为 `ushort`，`BulletKingToadieWire.Record.Id` 也为 `ushort`，格式验证允许0。客机 `ApplyToadieEvent` 却因 `id <= 0` 丢弃合法事件。死亡接管另把缺失状态编码为0，而 `RestoreBulletKingChildForNativeShow` 只接受 `id > 0`，导致合法0号子件不恢复；简单放开守卫又会让缺状态误操作0号表项。

修复将事件接收的无效界限改为负值；死亡恢复接收 `EnemyState`，仅在状态存在时按其 `wireId` 查找及退休子件。缺状态的诊断sentinel改为-1，不再与合法ID 0混同。

## 验证

- [x] `0xCE` ID 0落杖与带方向丢帽经实际接收/应用方法执行；墓碑仍阻止回放，成功后去重，离线夹具通过。
- [x] 存在 `wireId=0` 时恢复并退休 `bossChildren[0]`/帧状态；状态缺失时保留0号条目及其对象。独立静态复核确认正ID路径未改变。

当前进度：已勾 2/2（本轮 +2）。实现见 [PR #1386](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1386)。

`tests/test_bulletking_presentation.ps1`：71项原有线测试，新增产品方法离线切片覆盖上述行为，观察器67、分析器12、静态接线35项通过。完整构建551源、63 PNG、18引用，0错误99警告。独立静态复核无新增阻断；未启动游戏、未部署/发行、未实机。未使用WINDOW，N/T不适用。真实侍从特效、王座死亡演出及跨端呈现仍未验。

TEMP夹具输出与编译候选清理被执行策略拒绝，记CLEANUP_BLOCKED，未绕过；保留路径与范围见 [敌人同步复审](enemy-sync-audit-20261122.md)。
