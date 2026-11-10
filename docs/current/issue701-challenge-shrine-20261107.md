# #701 挑战神龛按房内存活队员续战

2026-11-07；基线`fb92a9be`，协议155。关联#464 S13 / #10 C-R4；本票不是#457的Challenge Mode。当前进度：已勾2/4（本轮+2：S1/S2），R1/R2原生未验，不关闭。

## 大白话与判定

原版检查“主玩家还在不在神龛房”。联机时主机可以逛别的房间：客机明明还在打，主机却以为人走光了，直接解封。现在改成“这间房还有没有活队员”，不再要求主机或最初触发者留在房里。

**A：挑战归房间，全体共享。** 同房任一存活主机/客机可维持挑战；最后活占用离开才走原解封。只认触发者需新归属状态且会中断其他留房队员，禁客机触发则删玩法，因此都不采用。

wiki的[神龛目录](https://enterthegungeon.wiki.gg/wiki/Shrines)用于覆盖索引；三波、离房与奖励以`decompiled/ChallengeShrineController.cs:41`、`:85`、`:103`、`:115`、`:128`为事实。正文逐行读过，未把wiki当实现来源。

## 房间与门族矩阵

以下是本轮按代码核实的15项，不是全量产品完成率；分布A11/B3/C1/D0。除#701外均不在本轮改产品，也不把有代码写成新增实机通过。表内路径的行号以基线为准，新增文件除外。

|机制|原生假设与证据|多人规则/现状|
|---|---|---|
|普通房封门|`decompiled/Dungeonator/RoomHandler.cs:3679`封本地门|B；`src/EtgMultiplayerRooms.cs:295`远端进入不封住主机入口，`src/EtgMultiplayerRoomAdmission.cs:89`仅客机本人入房封门；保留|
|怪物房入战|`decompiled/Dungeonator/RoomHandler.cs:538`按进入事件激活|A；`src/EtgMultiplayerRoomAdmission.cs:109`按本地/远端脚点准入，不要求主机同房；保留|
|入房切物理地图|`decompiled/Dungeonator/RoomHandler.cs:503`改单进程tilemap|C；`src/EtgMultiplayerRoomEntryScope.cs:40`远端事件隔离本地物理范围；不再重做|
|最后离房与可见性|`decompiled/Dungeonator/RoomHandler.cs:664`原退出处理|A；`src/EtgMultiplayerRooms.cs:327`还有远端时保可见，`:497`最后占用离开转原OnExited；保留|
|计时增援|`decompiled/Dungeonator/RoomHandler.cs:647`用IsAnyPlayerInRoom决定续波|A；`src/EtgMultiplayerRooms.cs:361`将远端占用纳入已有查询；不新写计时器|
|房内区域触发|`decompiled/Dungeonator/RoomHandler.cs:863`原本只读本机格子|A；`src/EtgMultiplayerRooms.cs:547`按远端目标体所在格触发原区域；保留|
|普通清房解封|`decompiled/Dungeonator/RoomHandler.cs:885`敌空且无计时波次才解封|A；`src/EtgMultiplayerRooms.cs:563`远端房沿原门限，`:801`客机只按主机空房/解封状态放门；保留|
|本人清房回调|`decompiled/Dungeonator/RoomHandler.cs:1729`只通知原两人|B；`src/EtgMultiplayerRooms.cs:816`本人房清一次、敌人重现后重装，`:830`调用本端OnRoomCleared；保留|
|地图揭图|`decompiled/Dungeonator/RoomHandler.cs:526`围绕原主/副玩家|A；`src/EtgMultiplayerRooms.cs:783`传播已进入房揭图；保留|
|地图传送|`decompiled/MinimapUIController.cs:973`一次调用遍历本地AllPlayers|B；`src/EtgMultiplayerMapTeleport.cs:66`客机发自己的目标请求、沿用已访问/主机房间裁决；不扩成拉全队|
|压力板多人同时踩|`decompiled/PressurePlate.cs:23`HashSet、`:68`仅0→非0触发|A；原生本就支持OR，`src/EtgMultiplayerPressureDoorState.cs:23`接真实接触；不能因多人而造重复触发缺陷|
|压力门一次开启|`decompiled/DungeonDoorController.cs:278`先取消订阅再开门|A；`src/EtgMultiplayerPressureDoorState.cs:44`记录已开状态，`:87`处理后来封门；已有实现不重做|
|钥匙门共享开锁|`decompiled/InteractableLock.cs:174`本人交互付钥匙|A；世界锁状态共享，成本保个人；`src/EtgMultiplayerDoorLock.cs:215`采本地正常开锁，`:459`收请求，`:634`客机应用；保留|
|挑战房持续占用|`decompiled/ChallengeShrineController.cs:43`/`:47`只认PrimaryPlayer|A；此前没有独立适配。#701新增`src/EtgMultiplayerChallengeShrine.cs:7`按活队员占房续战|
|挑战三波与奖励|`decompiled/ChallengeShrineController.cs:85`/`:103`/`:115`/`:128`|A；`src/EtgMultiplayerShrineRules.cs:379`主机执行，`src/EtgMultiplayerShrines.cs:773`执行已预约结果；原波次与宝箱回调不重写|

本轮重点判定四组：挑战房持续占用新增A；普通封/清房沿已有A/B；压力板/一次门沿已有A；本人清房/地图传送沿已有B。其余有实现的格子不重复开票或空PR。

## 最小产品实现

- `src/EtgMultiplayerChallengeShrine.cs:7`：单个Update prefix，42行文件；`src/EtgMultiplayerRooms.cs:75`：两行安装。产品共新增44行，无新状态、helper、try/catch、协议或资源改动。
- 复用`IsLivingLocalRoomOccupant`和`ResolveRemoteRoom`；生命、楼层、姿态有效期与脚点仍由既有入口判定，不再在prefix重复校验。
- 只有`ShrineAuthorityOn()`为真才接管。默认`ShrineAuthority=false`仍不启用；无插件/未开会话/关开关均回原Update，不能说默认配置已实现全神龛权威。
- 客机不自行推进；主机无本地主角或主机倒地，只要还有合法远端存活占用便继续。无活人先清SealAll再原Unseal；敌空按原`BraveTime.DeltaTime`累加，严格`>3f`续波、随后严格`>5f`解封，有敌人归零。
- 未改A/B/C回调、正常奖励箱、单机/本地双人、原DoShrineEffect的Reunite；不新增全队拉人。Prayer/远端副效归属等纯表现同步仍属同步会话，不计本项完成。

## 本轮实际验证

|检查|实际结果|证明边界|
|---|---|---|
|真实prefix及占房方法、真实Harmony|33/33，0失败|假游戏类型/几何；精确安装语句投影、私有字段注入、三席位与生命/新鲜度/阈值分支|
|漏挂负控|33项29失败，exit1，符合预期|证明检查能抓没安装，不伪称旧Git源码红绿或原生运行|
|实际Assembly-CSharp只读IL|12/12，0失败|Update与私有字段ABI、原Primary引用、3/5秒、波次和奖励入口；未执行游戏程序集|
|PlanOnly|398源码/63PNG/18引用，通过|只读构建输入计划|
|完整私有源码编译|398源码/63PNG/18引用，exit0、0错误/73警告|新TEMP输出，未保留DLL；不是Unity运行|
|独立产品审查|LIMITED STATIC，未发现可证实缺陷|只读审查，不替代上述命令或原生验收|

运行入口：`python -I -B -X utf8 tests/test_challenge_shrine.py --output-directory <新的TEMP直接子目录> --core-directory <游戏父目录>/BepInEx/core --game-assembly <游戏父目录>/EtG_Data/Managed/Assembly-CSharp.dll`。脚本要求新目录，不覆盖历史结果。产品直接编入，三个既有方法原样投影；几何解析用假房引用，不声称测了真实地形或网络。

完整编译使用#414现役私有工具树`etgm-414-audit/tools/build_review_candidate.ps1`（工具提交`c9be5d38`），传本票src；先PlanOnly再full，未执行旧主树哈希入口。full子进程已EXITED、waited/drained，工具已清compile临时目录。旧房门/神龛runner含已取消身份检查，本轮未执行，也不换壳宣称它们通过。

最小本地结果：TEMP下`etgm701-hooks-072de867756e46568716e756469b6c38/result.json`、`etgm701-plan-e91578b12a0f4d3ab38dd3819bff61ec/result.json`、`etgm701-full-5c430495ca7b49d8bc0ce27688486bf7/result.json`。不提交原生程序集或生成二进制。

## 未验与清理

- R1/R2未执行：双端主机异房/倒地、四人触发者退出但队友续战、实际门/波次/箱子时序和正常伤害待验。静态只证实与原SealAll解封顺序相容，不提前判运行结果。
- 未用WINDOW，N/T不适用；本轮没有原生采样间隔，不补造。
- Plan/full生成副本由构建工具清理完成。hooks目录的自有投影、EXE及四依赖DLL已确认用途结束，但删除调用被系统policy拒绝，记`CLEANUP-BLOCKED`；不重试、不换删除方式，保留结果与残留供后续处理。未动local、正式插件、资源、存档/配置或.codegraph。
- 只推本票topic、保持PR开放，不合main、不发行、不关票；此机制完成部分静态/离线条件，不代表15项矩阵或12族Goal已完成。
