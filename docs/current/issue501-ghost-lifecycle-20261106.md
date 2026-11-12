# #501：S5 换层、重连、离线与全灭生命周期

## 范围与基线

父候选为S4开放PR499，分支`fix/487-ghost-shots`、tip`aeb3ad64`，已含S2/S3/S1。自有交付树`../etgm-501-ghost-lifecycle`、分支`fix/501-ghost-lifecycle`；恢复工作者独立`../etgm-501-recovery-worker`，只改RecoveryCompletion与对应checker，整合后撤销重复草稿并正常移除。前置PR468/471/478/484/499均open，不修改、合并或重计验收。

本轮main为`2150b17d`，共享tracked dirty为他人`tests/RealPlayEnemyRoster.cs`和`tests/RealPlayFloorProgressionInstance.cs`，均非本票目标。冲突按文件，不写共享主树/Bosses/他人票分支，不切换主树、不stash/restore/reset。只做S5产品和静态交付，Goal当前active。

## T9 修订与实现

| 判据 | 实现与证据 | 边界 |
|---|---|---|
| C1 换层结束旧episode | `src/EtgMultiplayerLifecycle.cs:1587`在原加载入口先收尸体/地图/弹幕/探索；host将非Alive life统一写Alive/FloorLoad、revivedDeaths=deaths、目标层，清anchor/速度/进度/计时/提交态；正常Alive不额外救起 | 本地只在真实downed时走既有1HP/至少2甲恢复；stale native ghost仅恢复表现，不免费加血。FloorLoad不传回旧anchor、不跨层复用冻结值 |
| C1 检查点续局 | `src/EtgMultiplayerHostContinuation.cs:354`重建life补`phase = life.downed ? LifePhaseDowned : LifePhaseAlive` | 独立审查发现真实缺陷：只拷downed会默认为Alive，被换层循环跳过并发出非法Alive+downed包。一行修复，无新guard/恢复框架；存档格式不改 |
| C2 已检测离线 | `src/EtgMultiplayerSession.cs:866`在RemoveRemotePlayer立即回收该slot弹体/尸体/地图点，取消以该slot为救援者或目标的通道；本地失主slot0不重建自己的corpse/marker | timeout不删life/身份/席位/个人恢复状态、不救起；显式leave仍用原ReleaseDepartedSeat。断线瞬间不可知，保既有超时检测 |
| C3 重连重建 | `src/EtgMultiplayerRecoveryCompletion.cs:213`按hostDown保0HP/0甲并补缺失IsGhost；已救起或stale native ghost用原RestoreCoopPlayerNative退出；`:285`保host life.phase，Alive/FloorLoad不误写Recovering | 保原hostDown/合法heal谓词、本人anchor/ghostSpeed、原恢复snapshot校验和两秒无敌；未知健康分支不擅改。未执行任何存档接口 |
| C4 目标/全灭/退出 | `src/EtgMultiplayerLifecycle.cs:569`本地IsGhost即down；原Targets/Vitals/RoomAdmission与原生IsGhost免伤/活人数排除保留。`:497`先取结算头像再清远端ghost，`:534`只隐藏本地身体/outline并停运动，`src/EtgMultiplayerMod.cs:5160`结算期间不重建 | 不清IsGhost/假Alive/加血制造通过；恢复屏障或slot0不判团队全灭。ResetCoopSession补stale ghost表现退出，并收本票状态；正常玩家路径保持 |

`src/EtgMultiplayerLifecycle.cs:1061`只在非FloorLoad救起时回固定anchor并清旧出口状态；`:1453`在网络边界拒旧楼层life，不给旧run包重新应用过期anchor。`RestoreCoopPlayerNative:896`统一清本票本地anchor/冻结速度；已存在保护不回头删。`src/EtgMultiplayerGhostShots.cs:48`仅在LocalVitalsReady后读ghost Shoot，避免恢复所有权未建立就发弹；无第二接收时钟限频。

## 静态与构建

- `tests/test_ghost_lifecycle_static.py`：5组实际源合同、18个内存源码破坏负控，包含检查点phase重建。`tests/test_ghost_recovery_static.py`：4组/13负控。没有手造证据包、hash或身份回执。
- 前置源码回归：S2原6项，S1形态5/10、颜色4/9，S3探索6/6、地图2/7，S4弹幕5/18、wire2/11均通过。地图checker跟随真实slot0门更新，未删弱判据。RecoveryCompletion旧C#夹具补Downed phase，旧共享build/hash runner未跑，不宣称旧套件通过。
- 只读开放PR417工具`../etgm-414-audit/tools/build_review_candidate.ps1`，工具21项静态检查通过。仅AST读取build_and_run的编译声明，不执行该入口；输出独占TEMP根`etgm-ghost-s5-03538a6757d24935a6a361ff8f393527`。
- r1 PlanOnly/完整编译通过，但其后补检查点phase，不作为最终候选。**最终r2** PlanOnly通过；完整编译396源/63PNG/18引用，exit0、0错误/73既有警告，compiler EXITED/drained，scratch已清。Cecil只读最终DLL确认Revision175及BeginHostContinuation的phase写入，不安装Harmony、不执行产品或游戏方法。
- 两名独立只读审查分工：floor/session/全灭与recovery/目标资格。前者指出检查点phase实际缺陷并修复，最终回看确认C1静态通过；后者确认hostDown、stale ghost退出、原completion校验、FloorLoad集成与目标资格无新增具体缺陷。独立源审不冒称checker/编译/原生测试。
- S4整套opcode checker已有D6 BossDialogue State审计清单漏项的exit1原样保留，本票未改消息/策略，未重跑或洗绿；DA/DB/DC前置源码合同通过不代整套PASS。
- 提交前实时核main协议151、42个开放PR其他最高175，S5不改线格式，沿用父候选175；没有占用新号。未用WINDOW，不设置或倒填N/T。

## 原需求逐项完成审计

本表只审本Goal的源码/开放PR交付，全部运行期仍unverified，不代表项目全可见同步完成。S0修订表在Issue466/PR468，外部最终方案同步但不入Git；P1–P8没有更换。

| 原要求 | 已实现位置/开放候选 | 仍待实机 |
|---|---|---|
| P1/T1/T5/T9 倒地同体、救起及边界退出 | S1/PR484原PC必要ghost字段与既有RestoreCoopPlayerNative；S5统一FloorLoad、timeout、重连、结算/会话退出 | 0HP/仅甲、坑致死、同身份超时重连、显式离局、楼层续局 |
| P2/P3 免伤、不选靶、不计活人 | 原生HealthHaver/GameManager IsGhost语义，原modTargets/Vitals/RoomAdmission与S5 IsCoopDown/全灭 | 敌人实际选靶、真实伤害、全灭结果及普通玩家回归 |
| P4/T8 灰弹主机非致死、无击杀 | S4/PR499普通197实际SRB、client纯Sprite、最终damage门、无普通归属回退 | 动态modifier/受害者连带回调、HP量化、双端出生/终点；不承诺绝无间接致死 |
| P5 输入与文案 | S2/PR471 Blank/主动道具/UseItem/飞船入口及计数，S1复用前置 | Harmony真实安装、普通输入不退化 |
| P6/P7 墙/速度 | S3/PR478原生逐像素MovementRestrictor，S1真实死亡前能力冻结×1.5/同episode携带，不改永久stat | 高速门口/长廊/秘密房内倒地退出、零速/冻结/翻滚/击退与实际相机 |
| P8/T2–T4/T7 角色灰染、描边、尸体/ghost两点 | S1单灰值/端点/最终Flat与SpecialFlags及角色动画；S3固定anchor、本地/远端双标/独立可见性 | 原角色/飞船/服装、shader/outline像素、救援在尸体边与真实落点 |
| T6 活人探索并集/永久秘密身份 | S3真实活人准入累积、0x74 bit16/mask31、自身揭示窄隔离；S5加载清集合 | 房间灯光/显示/原生副作用、幽灵不揭示、普通队友准入 |
| 分步最小PR/不打扰 | S0→S2→S3→S1→S4→S5，分别Issue及开放候选；修改只在自有worktree，私有串行编译 | 本轮不实机/合并/部署/发版，不把旧失败或清理受阻改PASS |

## 交付与清理

**当前进度：已勾5/5（本轮+5）**，只计C1–C5静态/构建交付；运行期全部unverified，Issue501保持open。开放叠加PR **#507**，base为`fix/487-ghost-shots`；产品提交`96306f66`，8产品文件增83/删38行，源码checker/负控/两名独立复核/最终PlanOnly与私有完整编译齐全。只正常推自有`fix/501-ghost-lifecycle`，每个待推commit单独安全检查并核远端tip；不推main、不合并/关票/Release。共享HEAD与origin/main仍`2150b17d`、他人dirty不动，分支候选不冒称已入main。

原Goal的S0设计复核与S2→S3→S1→S4→S5分步源码/开放PR交付已齐，P1–P8/T1–T9逐项审计见本表与Issue466。玩法/像素/真实双端及Steam被本轮明确禁止，全部保留待实机，不以静态计数当功能完成率。最值得首个实机窗的是0HP可动但不入活人/选靶集合、固定尸体边救援与换层/同身份重连；本会话不执行。

未启动/停止游戏Steam/探针/联机/部署，不读写复制迁移删除存档，不写共享build/local/product-compile.rsp，不改AGENTS/README规则/decompiled/游戏资源/正式插件/他人票分支进程。没有新增try/catch、一次性helper、防御或备用框架。独立checker与native行为清楚分开，未用WINDOW。

恢复worker的重复草稿已撤销，核绝对路径、祖先/子项无重解析点、当前用户所有权与无活跃消费者、clean后正常worktree remove成功。最终build-r2 DLL/result与plan-r2最小结论保留审查。旧build-r1/plan-r1/API输入的删除命令在CreateProcess前被环境保护拒绝，**S5 TEMP清理BLOCKED**；随后只读盘点确认真实路径/同用户所有权/无重解析点与活跃消费者，旧副本仍在，仅待清理、不冒称当前运行输入。没有换方式重试，S1/S3/S4此前被拒目录亦不续删；不触碰local/.codegraph/他人对象。清理受阻不改变静态5/5。交付树在最终文档同步/API回读后核clean正常移除，未执行不记成功。

## 2026-11-13 当前主线融合候选（待检）

以上54行保留原PR507的历史范围与证据，不作为当前组合的测试通过声明。当前基线为accepted main `7f929a61`；自有隔离worktree正常`--no-ff --no-commit`合入原PR507 `30c0bd11`，保其父链，不带共享主树tracked WIP或S4文档后继。本轮进度沿原**5/5（本轮 +0）**，仅原静态/构建勾选；未测试、编译或实机，仍待固定入口执行与独立静态核验，未提交、推送、部署或发行。

- 产品仅原8文件：保当前S1同体/速度、60字节life、S4 E2/E3/E4、wire255/compat265/Plugin0.265.0，不退回175、不增新号或shape。换层保Boss/Chest/Hero/GunSoul清理与复活类别重置，非Alive旧episode统一FloorLoad并清anchor/速度/计时；FloorLoad只绕过普通复活旧anchor段，保Cookie/Hero/Chest/Boss与Clone/NumberTwo专用路径。
- `IsCoopDown`保Cookie/Hero复活例外，加入真实native ghost判据；`HandleCoopLife`保当前chestFloor/胸箱模式、revival枚举和Hero暂停，仅更新旧楼层下界。检查点重建只补phase，原income/NPC/initializer不替换。RecoveryCompletion保两枪snapshot inventory、0HP/甲、anchor/速度和原校验/heal谓词；仅补缺失ghost重建、stale ghost退出及host phase发布。离线只收对应slot表现/救援，timeout身份/life保留，不免费救起。Mod只合TickGhosts结算门；Environment/Goop/Protocol无产品改动。
- 原S5源码合同维持生命周期5组/18负控、恢复4组/13负控；生命周期合同跟随当前chestFloor、Cookie/Hero例外及255/265，地图跟随slot0门。旧RecoveryCompletion C#夹具只补Downed phase。真实切片闭包仅补Cookie的IsGhost/Color.white、NumberTwo的IsGhost/HasInstance、Clone的IsGhost及五个已被切入的表现释放seam；Hero/Chest/Boss已有所需成员，不改断言、runner或新增产品接口。六CLR与当前源码合同待检，不把旧共享hash runner标为通过。
- 原396源/175构建、旧S4 D6 FAIL及所有实机缺证/清理BLOCKED原样保留。未用WINDOW，不倒填N/T；未新生成测试输出或续删旧对象，保当前候选及必要输入，worktree不删除。
