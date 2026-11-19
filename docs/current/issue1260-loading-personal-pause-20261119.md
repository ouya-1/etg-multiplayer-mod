# #1260 换层加载期个人暂停入口

基线 `617717a6`，wire255 / compat321。PR 合入后行政关闭功能票；真实双端场景未跑，关闭不等于实机验收。

本次[五项反馈复核](player-five-sync-audit-20261119.md)：原生热键和小地图指定物品都在Pause之后无条件开图鉴，原Pause拒绝未截住后续调用。#1265在两个菜单入口补交接。没有证据支持“只要任一远端未ready，就禁用已就绪主机菜单”；现役readiness已排除本人个人暂停锁，保此行为。原4/4只覆盖既定源码/离线，不包含这个新漏口或真实双端通过。

## 实现边界

- `PersonalPausePrefix` 在会话存在判断之后检查 `GameManager.IsLoadingLevel` 与本机 `hostFloorLoading`，命中时返回 `false`，不进入个人暂停。
- `PersonalPauseLevelPrefix` 在 `ClearPerLevelData` 置空 `GameUIRoot.Instance` 之前，若个人暂停仍处于打开态，调用原生 `GameUIRoot.HidePauseMenu()` 收起旧面板；随后照旧只清理个人输入锁和 Mod 状态。
- 原生 `InvariantUpdate` 在加载期直接早退；拒绝接管可避免菜单已显示、返回/取消链却不推进的互锁，也避免原生 `Pause()` 冻结换层装载。
- 加载解除后仍走原有个人暂停路径：不改子菜单语义、不强制 `Unpause()`、不清理全部输入，也不改世界暂停或伤害。
- `hostFloorLoading` 只在主机自己的楼层尚未就绪窗口拒绝；普通观战/远端加载不额外改变本地菜单。

## 离线证据

- `menu-result.json`：完整产品个人暂停与枪选 partial 类、真实 Harmony、原生 Foyer/轮盘协程夹具，`PERSONAL_MENU_INPUT checks=233 failures=0`；新增主机/客机“先开菜单、再置加载并清层”的旧面板关闭与输入锁释放、下一层重新打开，以及原有加载期拒绝。
- `menu-negative-result.json`：删除加载守卫后精确命中 `FAIL loading rejects personal pause before menu or input lock host`，`checks=209`；保留原负控。
- `menu-level-clear-negative-result.json`：只删除清层前关闭旧面板的两行后，精确命中 `FAIL level clear closes the personal pause panel before the UI root is released host`，`checks=221`；新负控有效。
- `static-result.txt`：`test_personal_pause_static.py` 17 项通过。
- `compile-result.json`：532 源、63 PNG、18 引用，exit 0、0 诊断、102 警告；私有候选编译，未部署。
- 2026-11-19 复跑：`PERSONAL_MENU_INPUT checks=233 failures=0`（真实 Harmony、原生协程夹具）；未运行 Unity 或真实双端场景。
- 同日限定回归：鼠层描述符 65/65、恢复检查点 51/51 通过；仅证明既有楼层/重连路由未被本轮菜单清理改动破坏，不代真实双端。

上述均属离线/静态，使用真实 Harmony 和原生协程源码但未运行 Unity、游戏程序集、Steam 或双端网络。

## 未验

真实“主机先到下一层、客机仍加载中，主机按物品栏”未跑；未部署、未改正式插件、存档或资源。

2026-11-19 实机入口核验：双端窗口因 1920×1080 布局预检拒绝；单进程候选在 `frame=1`、主菜单建立前退出，没有 `done.txt`，加载期暂停场景未执行。保持 `BLOCKED`，不把离线 233/0 当作真实双端通过。

本轮清层顺序来自完整产品前缀和原生 `GameManager.ClearPerLevelData` 的既有顺序，但夹具的 UI 面板与 GUI 管理器仍是可观测替身；真实 Unity 面板收束、输入恢复和双端换层时序仍未验。

## 清理

本轮可删除的 TEMP 夹具/构建副本共 13 个，删除请求被策略拒绝；未换 shell 或绕过。另保留 `TEMP/etgm-1260-pause-20261119` 独立 worktree：其分支 tip 为已合入的 `271aeff2`，但也有未提交的同名下推改动和旧历史未跟踪内容，归属不明，不能整体删除。两项均记 `BLOCKED`；无活跃游戏/夹具进程，正式插件、存档/配置、`local/` 与 `.codegraph` 未动。
