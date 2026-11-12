# 前厅孤立控件残留清理

关联 #810；当前受检 `c1b95b15`、基于已接受 `bb55d570`（compat261/wire255），正常融合原PR813；进度 **3/3（本轮 +0）**，只原票限定离线范围。原d506基线和原+3保在下节历史，不冒当前组合。

## 当前组合检查（2026-11-12）

正常merge原PR813后候选`c1b95b15`，基于已接受PR814/main `bb55d570`，保Glass/Ammo/UDP产品增量。当前进度3/3（本轮+0），不借原d506 full。独立当前完整455源/63资源/18引用/compiler0、0诊断、**实测100警告**；原foyer prefix规则60/wire69/导航14及接线PASS、六编译/测试退出全0。`FOYER_NATIVE_EXIT`只是命令退出，不是游戏原生验收。

诊断真Reset等切片：current207/0、fixed625207/48、no-log207/45，三compile0/test0/1/1、完整具名FAIL及SUMMARY成立；主控wrapper根据实际result与cleanup成功显式exit0，负控test1未改成0。独立固定检查脚本一次outer0，三子命令各一次；[当前结果及raw](evidence-orphans810-20261112/current-r1/result.json)另记，原r1外层失败/原r2结果不洗绿。

当前source限定独立confirmed（8calls/6source）；原始执行结果核已亲读全部正负CHECK/SUMMARY、退出及foyer/full回执，最初完整claim因未读原诊断契约而unverifiable，另一次窄核已确认其207顺序/固定48–45失败名单/compile0/test0–1–1接受条件。旧解析器会忽略某些畸形额外行的构造反例另获独立确认，但本轮逐行raw未出现，不改runner或新增本票验收。详见[分核限制](evidence-orphans810-20261112/current-r1/verification.md)；已通过 **PR816** 正常合入，#810与原PR813关闭、3/3（本轮+0），不称全runner健壮性或产品终验。物理清理只runner/checker回执；本轮四份重复fixture日志和旧UDP DLL已在原结果及Git完整轻量raw保留后退役，保当前#810/前版Ammo DLL、原result/compile日志与命令退出。退役raw路径不可直接重放，未来检查用新Out重建。后置doc不改实际src/tests输入，不冒新重跑。

## 修改与保留

只删完整private `SelectNextLobbyCharacter`、三个`foyerKickConfirm*`字段及两条Reset写入，共85行，无产品新增。保原生选角归属、Tick检测、角色mask/ready/出发/leave协议、UDP/Steam、diagnostics/输入/Panel兼容及resources。`RemoveLobbyMember`/`ToggleLobbyRules`仍有FourPlayer具名反射入口；旧诊断fixture两同形字段保供固定旧Reset编译。

## 原三项验收

- [x] 实际删除范围及保留接口/消费者/协议/旧fixture独立静态核confirmed（12calls/5source）；Reset只删两写，其余保持。
- [x] r1大厅规则60/wire69/导航14和接线通过，三compile+三test六exit0；r2诊断current207/0、fixed625207/48、no-log207/45，三compile0/test0-1-1、完整具名FAIL匹配，outer0。旧heartbeat/hash尾未跑。
- [x] 实际d506候选完整455source/63PNG/18ref编译0、100warnings，原执行和修后诊断/候选输入独立限定核完；r1/r2前后实际补丁一致，原freeze未读记录保，窄核亲读后另记confirmed。

**原r1诊断outer1失败保持。** 内部负控成立却把最后expected test1误当整套状态，独立核确认主控问题；只改主控验证成功合同后suiteExit0、新Out复验诊断一次，产品/fixture/断言不变，foyer/full不重跑。修前/后主控、原raw/JSON/退出来源与独立限制见[evidence](evidence-orphans810-20261112/execution.md)。

完整100warning流被现役runner自清，保实际数量/JSON，不称无警告。未知外部Mod反射、Unity选角、真实多端LAN、FPS/GC、完整runner总体正确性仍未验；未实机/部署/发行/WINDOW，不给统一功能完成率。原#788结果与失败不改写。

原d506检查完成时main为8f03149d，原full不能代Glass/UDP新组合；当前已另在bb55基线完整检查，详见上节。无hash/manifest/回收bytes。原生成cs/exe自清，r1两个ownedrun已全读归档后退役；r2归档读者结束后退役。local/旧保护拒绝、正式插件资源存档配置/.codegraph/主WIP不碰。
