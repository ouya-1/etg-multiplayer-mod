# 前厅孤立控件残留清理

关联 #810；实际候选基线 `d506f754`（compat261/wire255），产品未改版本或协议。当前进度：已勾 3/3（本轮 +3），仅原票限定离线范围；待正常PR融合当前主线。

## 修改与保留

只删完整private `SelectNextLobbyCharacter`、三个`foyerKickConfirm*`字段及两条Reset写入，共85行，无产品新增。保原生选角归属、Tick检测、角色mask/ready/出发/leave协议、UDP/Steam、diagnostics/输入/Panel兼容及resources。`RemoveLobbyMember`/`ToggleLobbyRules`仍有FourPlayer具名反射入口；旧诊断fixture两同形字段保供固定旧Reset编译。

## 原三项验收

- [x] 实际删除范围及保留接口/消费者/协议/旧fixture独立静态核confirmed（12calls/5source）；Reset只删两写，其余保持。
- [x] r1大厅规则60/wire69/导航14和接线通过，三compile+三test六exit0；r2诊断current207/0、fixed625207/48、no-log207/45，三compile0/test0-1-1、完整具名FAIL匹配，outer0。旧heartbeat/hash尾未跑。
- [x] 实际d506候选完整455source/63PNG/18ref编译0、100warnings，原执行和修后诊断/候选输入独立限定核完；r1/r2前后实际补丁一致，原freeze未读记录保，窄核亲读后另记confirmed。

**原r1诊断outer1失败保持。** 内部负控成立却把最后expected test1误当整套状态，独立核确认主控问题；只改主控验证成功合同后suiteExit0、新Out复验诊断一次，产品/fixture/断言不变，foyer/full不重跑。修前/后主控、原raw/JSON/退出来源与独立限制见[evidence](evidence-orphans810-20261112/execution.md)。

完整100warning流被现役runner自清，保实际数量/JSON，不称无警告。未知外部Mod反射、Unity选角、真实多端LAN、FPS/GC、完整runner总体正确性仍未验；未实机/部署/发行/WINDOW，不给统一功能完成率。原#788结果与失败不改写。

当前main已8f03149d，包含Glass/UDP产品增量；本票d506full不冒该新组合，通过PR由顺序会话融合并做必要当前检查。无hash/manifest/回收bytes。生成cs/exe自清，r1两个ownedrun已全读归档后退役；r2归档读者结束后退役。local/旧保护拒绝、正式插件资源存档配置/.codegraph/主WIP不碰。
