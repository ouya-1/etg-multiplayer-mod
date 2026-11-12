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

## 2026-11-13 当前主线组合

原PR507历史范围和结果保留于上文，不作为当前测试声明。基线accepted main `7f929a61`，正常merge原507 `30c0bd11`并保祖先；受检W提交`51f24075`，C组合`79ab4dc2`。进度仍**5/5（本轮 +0）**，仅原C1–C5静态/构建，实机未验；已PR881合入main `3628b5ed`并关闭功能501/原507，不关父表。

- 保S1同体/速度、60字节life、S4 E2/E3/E4、wire255/compat265/0.265.0。仅8产品文件：换层保所有专用复活/清理，非Alive episode统一FloorLoad且普通路径不回旧anchor；timeout只收对应slot表现/救援而保身份/life；checkpoint只补phase；重连保两枪snapshot、0HP/甲、原heal谓词与hostphase；Mod只接TickGhosts结算门。不改保存格式，不为理论边界新加guard。
- R1实际full464/63PNG/18引用/compile0/0diagnostics100warnings、九源码合同/内存负控、Cookie80/0、Hero1434/0；Chest137/1，后四NOTRUN。R2只Chest合同维护，140/1，futurecase漏remote.floor输入；R3只补该输入，Chest140/0、Boss78/0、NumberTwo62/0/common54/0，Clone首次切片compile1/runtime未到，badge未跑。所有失败保留。
- 独立窄核确认Clone已切入的RestoreCoopPlayer依赖缺fixture定义，不是S5新产品调用；只补ReleaseGhostCorpse空seam后完整Clone327/0及角标42/0/wiring5/0.265.0实际通过，未删断言/改产品迎合测试。空seam不证明真实释放。旧RecoveryCompletion C#仅补Downed phase，旧hashrunnerNOTRUN；S5源码合同生命周期5/18、恢复4/13不当完整CLR或原生验收。
- 分轮通过仅沿用main实际Git确认的未改相关输入；源码/恢复/具体失败/闭包与原始结果分别独立Opus限定核，复用/应用是main命令来源而非verifier执行。永久Recovering的局部推断被既有0.75s正常退出路径反驳，不扩修。应用后C full464/0diagnostics100warnings、角标42/0/wiring5/0.265.0各另跑一次且outer0，见[当前结果](evidence-ghost501-20261113/current-r1/result.json)；不以apply成功代编译。
- 实际命令由main非编辑者执行，非独立checker。原396源/175、旧D6 FAIL、原生/存档/网络/物理/像素及完整生命周期缺证、旧清理BLOCKED保持，父幽灵不关。未WINDOW、正式部署或发行。slice/EXE/scratch入口自清，literal归档后仅退役确认无依赖的重复child日志，保当前/回退和最小证据；W含385 tracked local不force移除，local与旧拒绝不续删。
