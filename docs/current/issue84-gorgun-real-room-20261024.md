# #84 蛇发女妖 Gorgun/Meduzi 真实专属房夹具窗（2026-10-24）

票：#84 [Boss表现] 蛇发女妖 Gorgun/Meduzi（本会话**不重开、不改票面**）；结果记录到父票 #315。
性质：tests-only 真实专属房夹具验证；**productAcceptance=false / issueClosureEligible=false**；不改 src、不部署、不建 Team、不开其他票。
lane：lane-84-gorgun；窗口：build/lane-84-gorgun/native-gorgun-room-1；一个 GO、一个窗口、无静默重跑。

## 1. 结论（先写边界）

- 夹具流程**已跑通**：正常起局到第 1 层 ready → FindRunElevator 找到本层原生电梯 → A/B WarpToPoint 到电梯平台 → **platform-trigger** 原生换层（floor counter 1→2）→ 第 2 层 ready → 生成房 **MeduziRoom01**、boss **Meduzi** → 产品 boss 门集合（present=required=2、phase=2、boardings=1）→ host/client 原生 intro + boss 卡 + 血条 → authority 真实 HealthHaver 击杀 → death / room clear。
- 四行在**窗口级**成立：①A/B 房名与 boss 投放一致；②A/B 集结字段一致；③A/B intro/card/bar 均观测；④以 authority（A）的 health 0 / death / room clear 为准。
- **B 侧 ④ 未观测**：客户端在 Meduzi 入场/战斗期间出现既有签名的 **tk2d 动画委托递归 StackOverflowException**（ENV），导致 client 没有观察到 boss 死亡/清房（详见 §6）。因此本窗**不写“双端击杀”**，也不把该 ENV 当成产品结论。
- 未使用 pin：本驱动不引用 prior-floor boss selection，不调用 Arm/Resolve；收据 pinUsed=false / armWrites=0 / priorFloorSelectedBossRoomTouched=false。
- 未使用 LoadLevel / LoadCustomFlowForDebug / 跨层 WarpToPoint / -StartFloor>1；实际 argv 无 "-etgm-floor-progression"（go-precheck argvMode：bossRoomEntry=True floorProgression=False）。

## 2. 源码身份与 GO

| 项 | 值 |
| --- | --- |
| 候选产品 DLL | local/issue4-20261024-051812063-3b802902/EtgMultiplayerMod.dll |
| 产品 SHA256 / bytes | 4B41B945E5175ACB078C41668A60F15AAC89FE8BB87C8788DA9E2B1A32481001 / 4,365,824 B |
| runner installedHash | 54EB31AA07A9F13DE8548F760EB3030B7102EDA30B3FD6792D80451566930341 |
| fixtureHash（compiled probe） | 70B3751901085D655AA25952B4879A99AC26A0501F2A2E9384C65D32C9260B65 |
| seed / roles / floors | 892748981 / A+B / -etgm-real-floors 2 |
| 观测条件 | -CameraView room；ProbeProfile=Motion；screenshotCapture=unity |
| 窗口 argv 要点 | -etgm-boss-room-entry boss-presentation-gorgun-room、-etgm-boss-room-entry-mode native、target-floor 2、boss-hint Meduzi、-etgm-progression-start-floor 1；**无** floor-progression 开关；**无** pin 相关参数 |
| GO 自检 | tools/go_precheck.ps1 → **PASS**（go-precheck-2.json；含 wrapper/driver/probe/runner 文件 SHA） |
| 窗口时间 | 启动 2026-10-24T14:14:28.535+08:00；A done 14:15:33.120；B done 14:19:29.285；**300.8 s ≤ 600 s**（wrapper-result windowSeconds=301.3） |

窗口 argv 的 launch.json 实盘核对：-etgm-boss-room-entry-mode native、-etgm-progression-start-floor 1、-etgm-boss-room-entry-target-floor 2、-etgm-boss-room-entry-boss-hint Meduzi；**无** -etgm-floor-progression，**无** -StartFloor。
注：runner result.json 的 floorProgression=true 是 runner 对 -BossRoomEntry 的元数据标记（代码：floorProgression=[bool]($FloorProgression -or $BossRoomEntry)），**不代表**实机走了清房推进；以实际 argv 与 go-precheck 为准。

## 3. 四行证据

窗口级判据（wrapper-result.json；收据路径见 §8）：

| 行 | A（authority） | B（client） | 判定 |
| --- | --- | --- | --- |
| ① 房 MeduziRoom01 | roomName=MeduziRoom01；roomGuid=5f3b1549-226c-44a0-9fd8-744855045a89；bossPlacedCount=1；bossActorsInRoom=1；bossGuidMatches=1 | 同 A（name/guid/placed/actor 全部一致） | A/B 成立 |
| ② 集结 | present=2 / required=2 / phase2=true / boarded=true / boardings=1 / visibility=CURRENT / meetingSatisfied=true | 同 A | A/B 成立 |
| ③ intro/card/bar | IsBossIntro 起止 frame 5988→8242（11.30 s）；cardSeen=true；barSeen=true | clientBossIntro frames=1140；clientIntroSprites=1；clientPhases=[4,7,6]；x70Flags=71；intro 11.31 s；cardSeen=true；barSeen=true | A/B 成立 |
| ④ health 0 / death / room clear | healthZero=true（frame 8756）；damageTicks=515；fightSeconds=3.84；deathChain=true；killCam=true；roomCleared=true | healthZero=false；deathChain=false；roomCleared=false | authority 成立；**client 未观测（ENV，§6）** |

- ① 的房名来自生成后的 RoomHandler.GetRoomName()（不是加载前读取）：A/B 都在“native floor 2”复合就绪后读，避开了 pilot 的读时序缺陷。
- ② 的 present/required/phase2/boarded 由产品 GetBossAssembly 门与 RealPlayBossRoomEntry.Gather 读出；boardings 为产品 bossBoardingsApplied 在 gather 前后的差值。
- ④ 的击杀是 authority 通过真实 HealthHaver.ApplyDamage 链逐帧 5% 小剂量完成（不直接调 death/outro）。

## 4. 换层链（原生电梯）

| 项 | A | B |
| --- | --- | --- |
| transport | descend:warp-elevator | descend:warp-elevator |
| departPath | platform-trigger | platform-trigger |
| elevatorScanned | 1 | 1 |
| floorBefore → floorAfter | 1 → 2 | 1 → 2 |
| floor1ReadySeconds | 15.15 | 15.19 |
| floor2ReadySeconds | 22.47 | 27.01 |
| normalRoomsCleared / floor1BossDefeated | 0 / false | 0 / false |
| forbidden / pinUsed / armWrites | none / false / 0 | none / false / 0 |

实盘流程：floor 1 ready → FindRunElevator 扫到 1 台电梯 → 双方 WarpToPoint 到平台 (158.5,214.5) → 电梯自身 Update 到 Ready 后平台触发 → floor counter 1→2；**未使用** DoDeparture 兜底，也未使用任何换层 API。第 2 层在复合“native floor 2”就绪后才读房。

## 5. 房间与相机

- 生成房：MeduziRoom01；房 fingerprint BOSS/-/5f3b1549-226c-44a0-9fd8-744855045a89 at=107,10 dim=46x33；boss 投放 1；boss GUID c367f00240a64d5d9f3c26484dc35833（Meduzi）。
- dungeonSha：**仅窗内 A/B 比对**，A=B=268572BE；不跨窗使用该值，也不以历史窗口相同值充当验收。
- cameraView=room；收据同时写 cameraBasis 与 cameraDeniedReason：
  - 顶层 cameraBasis=product-native，cameraDeniedReason="loading;boss-intro;input-override"（按阶段出现）。
  - A 各阶段：floor1-ready=room；descend=product-native(loading)；floor2-ready=room；gather-pre=room；gather-done=product-native(boss-intro)；intro-start=product-native(boss-intro)；intro-end=room；combat=room；death/done=product-native(input-override)。
  - B 各阶段：floor1-ready/descend/floor2-ready/gather-pre/gather-done/intro-start/intro-end/combat=room；death/done=product-native(input-override)。
- **不做原生相机判据**；room 夹具在 loading/boss-intro/input-override 阶段按设计让位给产品相机。
- 探针桌面截图在本窗不可用（Screenshot outside owned runtime，screenshotCapture=unity）；room-camera 路径另产出 4 张 PNG：A/room-view-f2-107-10.png、A/room-view-f2-123-46.png、B/room-view-f1-152-206.png、B/room-view-f2-107-10.png。截图不是四行判据。

## 6. ENV / deviation：B 侧 tk2d 动画委托递归 StackOverflow

- B（client）player.log 共 **660** 个 StackOverflowException 块（A 为 0）；首块 source line 2621、末块 665483；原文件 sha256=209f021b81148b8c748521c7a0d9b3f8c8067ae9fa8bbca8090d04d957f63240、147,280,320 B；摘录与计数见 build/lane-84-gorgun/native-gorgun-room-1/evidence/。
- 栈为纯 System.Action3<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int> 委托递归；摘录块内没有产品/探针栈帧。首块紧邻 B client 的 BOSS-LOOP frames=2883 ... framesAge=49.1 与 [diag] tag=B ... 行；B 的 clientBossIntro 窗口为 42.8–46.8 s，因此发生时点落在 client 侧 Meduzi 入场/入场结束附近。
- 该签名与 docs/current/LANE-LEDGER-20261023.md §19.44 记录的 A 侧窗口（floor 3）**同签名**，当时裁为引擎/tk2d 侧递归、非产品/探针栈帧。本窗复现在 **B 侧 / floor 2**，按当日“尤其 B 侧或不同层则按重入风险独立跟踪”的附记，只在此文档与 #315 记录；**本会话按用户约束不开新票**，不擅自把 ENV 升级为产品缺陷结论。
- runner 因此判 FAIL / RUNTIME_EXCEPTION B（runner 扫描 player.log/BepInEx/LogOutput.log 的 *Exception 行）；两侧探针 done.txt 均为 PASS real play。窗口级判据以收据为准，wrapper 状态：NATIVE_OBSERVED_REVIEW_REQUIRED，envDeviation=ENV(runtime-exception b ...)。
- 影响：B 侧 ④（health 0/death/room clear）未观测；B 侧 ①–③ 已成立。不能写成“双端击杀通过”。

## 7. 未覆盖项（UNCOVERED，不折进通过）

- B 侧 boss 死亡/清房观测（ENV tk2d SO，见 §6）。
- 原生相机判据（本窗仅 room 夹具；不动原生相机结论）。
- 性能轴（本窗未设帧预算/分位数结论；不把 room view 与 native 基线混算）。
- egress / 进下一层（按任务边界未走）。
- 第 1 层小怪房与第 1 层 boss（按任务边界 0 清、未打；这是设计，不是失败）。
- pin 路径（本会话明确不碰；夹具无 pin 分支）。
- 未开第二窗：单一断点已定位为 B 侧 ENV SO，重跑不能改变该环境事实；按“最多两窗”保留额度、不烧第二窗。

## 8. 产物与复算

- 窗口目录：build/lane-84-gorgun/native-gorgun-room-1
  - 收据：cycle-1/A/projectile-instance.json、cycle-1/B/projectile-instance.json（canonical），以及各自 room-entry/<role>-room-entry.json。
  - 判据复算：wrapper-result.json（-AnalyzeOnly 离线复算，不启动游戏）；runner：cycle-1/result.json。
  - 流程日志：cycle-1/A|B/realplay.log、BepInEx/LogOutput.log；启动身份：launch.json、done.txt、graphics-runtime.json、window-layout.json、isolation.tsv、save-patch.txt、generation-probe-owned.txt。
  - ENV 证据：evidence/B-player-log-stackoverflow-excerpt.txt、evidence/B-player-log-boss-loop-around-onset.txt、evidence/stackoverflow-summary.json。
  - 相机截图：cycle-1/A|B/room-view-*.png。
- 复算命令（离线，不启动游戏）：
  pwsh -NoProfile -File tests/test_gorgun_room_native.ps1 -AnalyzeOnly -RunDir build/lane-84-gorgun/native-gorgun-room-1 → status=NATIVE_OBSERVED_REVIEW_REQUIRED all=True。
- 本窗源码：tests/RealPlayBossPresentationGorgun.cs（新增房间入口区）、tests/RealPlayProbe.cs（dispatch）、tests/run_real_play_probe.ps1（mode token）、tests/test_gorgun_room_native.ps1（wrapper）。窗口编译时的 driver SHA=6C6019BD08CCD668A486582BE52FC3010BC3276BF8F25FF5EF712B4F69061350（与 fixtureHash 一并记录）；窗口后未改 driver/probe/runner，只改 wrapper 的离线判据/报告路径。

## 9. 清理

- 清理前 build/lane-84-gorgun = **410,673,770 B**；清理后 **8,332,702 B**（记录 build/lane-84-gorgun/cleanup-1.txt）。
- 删除（可再生/原始重复）：compile-1/2/3、cycle-1/inputs、B/player.log（147,280,320 B，先摘录并记录 sha256）、experience-20261024-141933-546、A/B room-camera-gate.tsv、A/B frame-times.tsv、run 内插件/夹具 DLL 副本、B BepInEx/plugins/etgm_logs。
- 保留：A/B 收据、realplay.log、BepInEx/LogOutput.log、launch.json、done.txt、相机 PNG、save 备份、身份/状态小文件、ENV 摘录、wrapper-result、go-precheck、argv preview、file-sha-map、抽取脚本。
- 未动 local/；未清理正式插件、游戏资源、存档或配置。

## 10. 提交与票据

- tests/docs 随本轮 tools/sync_gitea.ps1 提交（路径：上述 4 个 tests 文件 + 本文档）；提交号与远端核对见 #315 评论。
- #84：**不重开、不改票面**；#315：记录本窗结果、ENV 与未覆盖项。
