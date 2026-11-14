# #488：挑战共享单波采点

refs #488、#457；#72已并#373，原预警/链电验收不改。本票是新的多人目标域判定，不是重复同步票。基线为父候选 `764e6413`，主线只读核至 `c6ef1c20`；分支 `fix/488-challenge-burst-placement`，实际产品提交 `06946613` 已推并建立 [PR490](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/490)，base为 `fix/457-challenge-room-semantics`，保持open/unmerged，不推main、不实机。

## 原版行为与问题

wiki Challenge Mode只作Shockwave/Gorgun's Gaze名称索引，官方raw403，前轮Reader可读；事实以 `decompiled/CircleBurstChallengeModifier.cs:74` 为准。原函数要求全部本机玩家到候选格都满足 `NearRadius≤distance≤FarRadius`。只读实资产确认Circle是 **8–9格**、Gorgun是 **5–9格**，不能把Circle源码默认5当实际prefab值。`decompiled/FloorShockwaveChallengeModifier.cs:57` 复用同一入口；原Gorgun波最大半径20。`decompiled/Dungeonator/RoomHandler.cs:4645` 枚举本房实际可通FLOOR/PIT格、收集合格项后均匀抽一格，空集返回null。

共享屏幕假设成员靠近；独立视口允许同房四人分散。#457虽已改用本房真实Participants，仍沿用全员Far上限。四角 `(-7,-7)/(7,-7)/(-7,7)/(7,7)` 对角距离约19.8，超过两倍Far=18，交集数学上必为空。Circle无点时不重置成功波间隔、后续仍查询；FloorShockwave保原间隔并跳过本波。同步原样实现不能消除这个目标域无解，需一条明确新规则。

## 三种候选与判定

- A 房内共享单波：全部成员距点至少Near，至少一人距点不超过Far，原格集合均匀抽一格。
- B 每人各发一波：保持个人环带，但增加波数、难度和网络负载，不选。
- D 无解时禁用或扩大Far：删除原内容或改原数值，不选。

采用A。共享的是一波，不是“四人必受同一波”；全员保各自原Near安全距离，至少对一人形成原距离的压力。新集合是旧集合的超集，规则始终生效，即使旧交集非空也会从更多格中抽，不是“无点时才启用的备用路径”。远方成员可能超过Gorgun20终点半径，是明确的规则取舍，不宣传全员覆盖。原Near/Far、频率、timer协同、波大小和nullable无点行为均不改，不加轮转、重试、fallback或guard。

## 实际最小实现

`src/EtgMultiplayerChallengeRooms.cs:700` 的既有 `RoomChallengeBurstPointPrefix` 内就近改CellValidator：距任何成员小于Near立即拒，至少一成员不超过Far才接受。只改6行、净增2行，无新helper、try/catch或类型框架。既有主机房组、原RoomHandler随机格选择及Circle/StoneWave传输继续使用；不改包布局，协议保持父173/插件0.173.0，不能与main151或另一173独立候选混连。

房组生命周期按父#457，真实成员收集/资格与房内归属不重写。其他房成员不会进入本组；没有成员自然没有近域，正常主机不会生产空组，不为该理论状态添加防护。离线/未绑定group仍让原生运行。

## 验证与验收

本轮独立几何/当前落盘调用链静审支持A：原生只抽一格，不需要每人再抽；正常client不Start两个世界生产modifier，StoneWave/Circle沿主机结果，prefix无必要另加client guard。实际资产的普通/Mega catalog都引用相同Challenge_Shockwave和Challenge_StoneEyes：CircleNear8/Far9、StartDelay3/TimeBetweenWaves10；GorgunNear5/Far9、StoneDuration3.5/TimeBetweenGaze8，原defaultWeight1。两者同时激活会原生交叉调整间隔，raw不是组合后频率。只读结果 `%TEMP%/etgm488-assets-d9a6abdde602405f9ed194a10053cc0e/result.json`，probe已清。

唯一PR417私有入口已先PlanOnly、后独立执行完整403源/63PNG/18引用编译，0错误/74警告、exit0，无RetainCandidate，scratch/DLL自清。结果 `%TEMP%/etgm488-plan-225bd0f31aea4ad888c49810e7654328/result.json` 与 `%TEMP%/etgm488-pr417-full-a8b3a28582634ff4b1afe2e520a828bf/result.json`。

`tests/test_challenge_burst_placement.ps1` 从选定Git版本或当前源完整提取实际方法，再和fixture编译执行；没有把产品predicate抄到测试。独立执行父基线 `764e6413`：19场景119检查、5失败、compile0/run1，结果 `%TEMP%/etgm488-57619a93ac604beabd07e90a4bf3f8c8/result.json`；当前候选同一fixture为19/119/0、compile0/run0，结果 `%TEMP%/etgm488-4b10a78bdb364773a4d7d2e5a7d90997/result.json`。5个失败是Circle/Floor四角新域、另一个原Far拒绝的新合法格及空成员判例，不是5个独立产品缺陷。

覆盖实际Circle8/9与Floor5/9单人Near/Far包含边界、两人/四人聚集、对角距>18分散、第二成员Near否决、完整候选集、其他房排除、无格null与未绑定让原生运行。fake房枚举全部供给格、记录AcceptedCells后返回首格，明确 `nativeUniformity=unmeasured`，只证明接受集合和单次调用；原native均匀选择通过未改的RoomHandler路径静态保留，不宣称测量分布。fake房身份键也不代生产键边界验收。

第二名独立静审已实际读取产品/runner/fixture和红绿结果，支持S1/S2的有限STATIC，没有新增具名阻断。实现、测试编写、命令执行和静审分开；未运行原游戏/Unity方法，不把这些结果当原生。

- [x] S1 全员Near安全/任一Far近域，单人边界、FLOOR/PIT及单次均匀原选择不改。[STATIC]
- [x] S2 实际方法离线、独立静审及PR417私有全编译，旧全员Far红例和当前绿例分记。[STATIC＋fake]
- [ ] R1 四人原生分散/聚集及两房并行，原tell/单波/频率/生命周期。

当前进度：已勾 2/3（本轮 +2，仅STATIC）。未实机、Steam、Unity/Wwise方法、部署/发行、合并PR或推main；未用WINDOW，N/T不适用。原生、像素、真实接包与四端仍未验。

## 本族其他线索与清理

Darkness已经由#457本房激活/退场，视觉沿每端自己的Primary/镜头/Pixelator，当前个人视角无需四席共用shader。Boo主机本房四席OR与本地个人视觉分判，不以共享光锥缺失开伪缺口。诅咒的Mimic/Jammed/LotJ已有四席整数均值，不能把只搜GetTotalCurse误说完全未适配；其余原生全程未在本票验收。

两个红绿输出的生成提取源码/EXE已按TEMP绝对路径、祖先无重解析、owner和已终态消费者核验后清理，只留轻量result及小型compile/test日志。资产probe已清，PR417编译scratch/DLL自清；Issue/PR回读完成后，本轮7份API payload及独占目录也核路径/重解析/owner/consumer后删除成功。自有worktree承袭历史tracked local，现役prune仍要求取消的SHA门，清树BLOCKED，不以worktree remove绕过；旧拒绝、主树他人Rat测试、正式资源/插件/存档配置均不动。
