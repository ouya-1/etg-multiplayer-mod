# #1259 客机纹章开门交接

基线 `11b81e78`，wire255 / compat321。PR `#1261` 已合入 main（merge `0204b9d0`）。本轮只改“客机确认后请求主机权威开门”，不扩 Abbey 全流程。

## 实现边界

- 客机交谈确认后发送既有 `0x7D` kind 11 的 40 字节请求；请求携带门 id、事务号、槽位与位置，不在本地执行 `Open()`。
- 主机请求走既有环境请求队列、`0x85` ACK 与 `environmentLedger` 去重；校验请求槽位、同层、门绑定和 4 单位距离，并要求该槽已上报 `GlobalItemIds.CathedralCrest=305`。
- 远端装备只来自现有 vitals 上报。持有纹章时 `SelfEquipText()` 将它放在装备串首位，避免现有 48 字节装备区截断；未新增协议字段。
- 主机执行原生 `Open()`，本机原生玩家按原版口径被消耗；远端玩家不在主机 `PlayerController` 列表中。客机等待主机既有完成态广播，再只重放门状态并消费请求时确认的那一件纹章。
- 请求被 Unknown 拒绝或 5 秒过期时只释放对应门的 `requestPending`，允许重新确认；不会误删等待期间换入的替代纹章。
- 同一门请求等待、完成态重放和旧 `queued` 状态分开记录；客机不发布完成态，换层仍走 host descriptor。

## 离线证据

- `offline-result.json`：基线 `CREST-STATE checks=147 failures=0`，33 个变异各自命中预登记 FAIL；环境 ACK/超时直接接入生产方法。
- `native-il-result.json` / `native-il-source-manifest.json`：29 项 IL 契约通过，仅读现有 Assembly-CSharp 与本次候选，未运行 Unity。
- `compile-result.json`：532 源、63 PNG、18 引用，exit 0，0 诊断、102 警告；私有候选编译，未部署。
- `offline-source-manifest.json`：本轮离线输入的路径与旧工具生成的摘要清单，仅作输入定位，不新增产品身份判断。
- 2026-11-19 复跑：`CREST-STATE checks=147 failures=0`；仍为离线夹具，未运行 Unity、游戏程序集或真实双端。

验证分项：请求包形状与发送槽位、主机缺失/错层/远距/未知门拒绝、远端上报持有校验、重复请求幂等、主机无本地纹章仍完成原生开门、客机完成态只消费精确纹章、替换纹章不消费、环境 Unknown ACK 与真实 5 秒超时路径释放请求、客机不发布完成态。均属离线/静态，不等于实机。

## 未验

真实 Steam/局域网双端客机放置、Abbey 入口、host descriptor 跟随与 2.5 层路线未跑；未部署、未改正式插件、存档或资源。按 2026-11-11 口径，PR 合入后已行政关闭功能票，但未将实机边界当作验收通过。

2026-11-19 实机入口核验：双端窗口因 1920×1080 布局预检拒绝；单进程候选在 `frame=1`、主菜单建立前退出，没有 `done.txt`，纹章场景未执行。记 `BLOCKED`，不补勾、不改写离线结果。
