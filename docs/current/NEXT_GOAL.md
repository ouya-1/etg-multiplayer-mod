# 当前开发顺序

2026-11-27 用户调整：暂停 `project-review-20261125.md` 泛扫及无关夹具微修，不再开审查散票；按下列顺序实现，每一大项验收、合入 `main` 后简报一次再进入下一项。未合入的 #1900 工作留在隔离分支。核对实际主线，不重复 #1818 弹幕无损列编码、#1820 过去关卡雾查询、#1822 断线横幅。

## 第一梯队

1. **#1901 检查点 0x0E 整份 Deflate（离线验收；[分片实测](steam-stutter-audit-20261120.md)）**：客户端上传和主机恢复都按连接协商，先整份压一次再分片，重发复用；摘要覆盖展开原文，按类型限展开长度和扩展比。原文至少 256 B，含全部应用分片头净省至少 12%，否则走原格式。不压高频战斗包、不改磁盘恢复格式。
2. **#1903 四个性能项（[离线对照与边界](steam-stutter-audit-20261120.md)）**：四人 HUD 稳定文本缓存；结算视图复用键去长串拼接；Goop 逐格安装以强类型委托代替 `Invoke`；排查并收口 Mastery 隐藏楼层每 0.5 秒九次资源枚举。按实际调用核源码，不以旧行号代替。
3. **[#1905 射手本地接触提示](enemy-animation-status-followups-20261114.md)**：客机射手的弹丸接触当前敌怪副本时，不等回包即可绘制短暂空心框。框不表示扣血；不改材质或权威，`0x8B` 照常闪光，`0x21` 不重播本地框。
4. **[#1907 Steam 同延迟卡顿 P0](steam-stutter-audit-20261120.md)**：Sockets 批送已就绪的多目标广播和客机网格分片；控制和心跳不等凑批。UDP 已有同向 Event 回环数据。仍缺同条件的真实 LegacyP2P（两种可靠标志）和 Sockets 双端样本；卡顿未定因，留 #377，不阻塞第二梯队。

## 第二梯队（按用户最新顺序推进）

5. [#1909 房门](level-flow-review-20261121.md)：原生入场规则、房主门态与远端解封动作分开，周期重发不开门。
6. [#1911 四人协作](team-signals.md)：屏外席位方向、`H` 标点、`T` 六句双语轮盘。
7. [#1913 运行时减负](steam-stutter-audit-20261120.md)：姿态缓冲、切层容量、枪身击音按听者裁剪、主机死亡挂钩按需安装。
8. **[当前 #1916：韧性与连接](connection-resilience.md)。** 掉线保座与可选暂停、热加入可行性、LAN+Steam 混联评估。热加入需确认后才实现。

## 第 9 项：Steam 官方能力（第 8 项之后，按规范与实测逐项评估）

- 9a. 原生桥 Sockets 可调 `SendRateMin/Max`，帧末显式 `FlushMessagesOnConnection()`；按房型配置 `P2P_Transport_ICE_Enable`：公开房强制 SDR、不暴露公网 IP，好友房允许 ICE 直连。控制和心跳不等帧末。
- 9b. 主菜单 Steam 就绪时尽早异步预热 `InitRelayNetworkAccess`。
- 9c. 浏览器以 `GetLocalPingLocation` / `EstimatePingTimeBetweenTwoLocations` 零建连估计延迟并排序，区分未知与实测；不兼容房灰显、不可加入。
- 9d. Rich Presence 发布 `steam_player_group`、`steam_player_group_size`、`connect`；满员/禁入清 `connect`，离房 `ClearRichPresence`。邀请仍须正常准入。

## 基线、证据与交付

当前测试发行仍为 [v0.378.0](RELEASE-v0.378.0.md)（Release17，前版 v0.348.0），正式安装 271；合入源码不等于发布或部署。既有核验、失败与未验边界见 [PROJECT_STATUS](PROJECT_STATUS.md)，历史原件按 Git 提交取阅。全仓审查暂停，不表示完成。

开场按父目录及仓内 `AGENTS.md` 与两份当前摘要，从已核实主线继续；检查本地再 fetch、核 Gitea 相关票/评论。每票只勾真实验收项，更新正文与短评论；提交明确路径，逐笔安全检查，正常 PR 合入后关对应功能票，并核本地与远端主线。实现、独立执行与静核分开；不以离线结果代替 Unity、Steam、异地、像素或全流程实测。不改旧失败、不强推、不部署、不绕清理保护。
