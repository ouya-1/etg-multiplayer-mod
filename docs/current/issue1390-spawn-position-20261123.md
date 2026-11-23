# #1390 分裂出生位置

基线 `origin/main` `a101ab4f`（compat335/wire255），PR #1398。范围仅限 `SpawnEnemyOnDeath` 子体经原生物理定位后，客机首次快照前暂用旧出生位置。

## 根因与修改

`InsideRadius` 先设置 `ImpartedPixelsToMove`，再调用 `HandleSpawn`；`PhysicsEngine.LateUpdate` 后续才消费位移、处理碰撞并写回 Transform。原先在 `HandleSpawn` postfix 读取位置仍可能得到出生中心。现在将子体暂存，在物理 LateUpdate 完成后、位移清零时发布变化后的定义；未变化位置不重复发送。

`MsgEnemySpawn` 追加可选的 4 字节实体序号，缺尾字段的旧定义仍可读取。主机快照和定义共用序号：快照记录发送位置，定义仅在位置改变时推进序号。客机把完整姿态水位与位置水位分开；较早但尚未处理的完整快照仍更新动画、可见性和可击中状态，不能回退较新的定义位置。pending pose 同样比较两个水位。

旧无序号定义无法与先到的 pending pose 比较先后；该兼容路径仍可解析，但位置先后在此输入下不可判定。新格式有序号的跨通道路径已由独立静态复核确认。

## 验证与边界

- `tests/test_enemy_spawn_position.ps1`：25 项行为检查与接线检查通过，覆盖延迟物理、未变化位置、序号回绕、旧包、pending pose，以及定义/快照两种到达顺序。
- 完整私有编译通过：552 个源文件、63 个 PNG、18 个引用、0 错误、101 个警告；结果见 `C:\Users\admin\AppData\Local\Temp\etgm-enemy-spawn-position-1390-20261123-r5\result.json`。
- 独立静态复核未发现新格式路径待修；静态结论不代表 Harmony 实机、Steam 或像素验收。
- 未实机、未部署/发行；未用 WINDOW，N/T 不适用。
- 清理：旧 f68/r1-r4 临时目录均仅含 `result.json`，只读核实无仓库引用、无重解析点及匹配的非PowerShell进程；显式 PowerShell 清理被策略拒绝，未换方式重试。保留为受阻旧结果；r5 是当前编译证据。

当前进度：已勾 3/3（本轮 +0）。PR #1398由PR #1411整合，补修跨通道旧快照重置预测年龄：位置接收时刻仅随被接受位置更新，完整包新鲜度及动画/存在性独立刷新。新回归36/0，旧候选36项6失败，独立静核通过。最终553源编译通过，实机未验；全量敌人Wiki复审仍未完成。[整合验证](evidence-enemy-integration-20261123/verification.md)。
