# #1258 资源鼠迷宫答案同步

2026-11-19。源码已随 PR #1263 合入 main（`7aec73d1`）。用户既定口径：PR 合入后行政关闭，实机未验不补勾。

本次[五项反馈复核](player-five-sync-audit-20261119.md)确认：六方向相同仍不能覆盖各端独立推进与传送。网络ghost没有原生PlayerController；SystemController按本地BestActivePlayer判路，只带原生搭档。一方到Boss前厅、一方到失败电梯后，两处集结仍可互等。进程重启恢复只有个人坐标，没有迷宫进度；旧纸条缓存和主机续局答案还存在缺口。由新#1266修复，本票原4/5及既有离线结果保留，不将旧PR解释成整个迷宫已同步。

## 实现边界

- 楼层描述符对 `ss_resourcefulrat` 追加 6 字节，普通/Past/Boss Rush/隐藏层保持 `28+scene`。
- 客机在 `GameManager.GetResourcefulRatSolution` 前缀返回主机答案，不改原生迷宫几何、传送动画或 Boss 战。
- Host checkpoint 格式 16 保存并校验同 6 字节；重连/续局答案不一致则拒收。
- compatibility 322 / plugin 0.322.0，wire byte 255 不变。

## 离线结果

- 全量产品编译 532 源、63 PNG、18 refs、0 diagnostics、102 warnings。
- 楼层专用夹具 64/64：合法捕获/往返、旧鼠层描述符拒绝、截断/填充/非法方向拒绝、非鼠层长度与现有路由不变。
- checkpoint 夹具 51/51：格式 16、答案往返、缺失/截断/非法拒绝、重连同答案接收/异答案拒绝。
- 2026-11-19 复跑：`FLOOR-SLOT checks=64 failures=0`、`SAVE_SLOT checks=51 failures=0`；均为离线夹具，未运行 Unity/游戏程序集。

## 未验

真实双端资源鼠迷宫、两端存档/设备不一致、加入/重连/迟到、Boss 门与终点流程均未运行；离线通过不代实机、Steam/UDP、Unity 或像素验收。

2026-11-19 实机入口核验：双端窗口因当前 1920×1080 显示布局放不下两个 960×540 边框窗口，预检拒绝；单进程候选在 `frame=1`、原生主菜单建立前退出，未生成 `done.txt`，没有进入三项同步场景。该结果为 `BLOCKED`，不是产品失败，也不改变上述离线勾选。
