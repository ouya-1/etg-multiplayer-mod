# Clone：全队倒地后保装备回起始路线

## 2026-11-12 当前组合检查

基线接受PR780 `625160ae`（253），正常合原PR526 `ccf76a1c`至prepared `2f76faec`，再与接受PR781 `3fee435b`正常融合，原分支祖先/最新地址族保留；协议254/0.254.0，Clone waiting改用未占位4，保fall2与Hero8/16，floor5/checkpoint72仍携选中slot+1。入站core仅一次接受life0/1/5/9/13/17/21及fall2组合，不把原Clone2碰撞带入主线。目标只全灭主机升序选一件/其余保库存，保原Super有意rush映射，不新增回退、清装备或改变原数值。

自动合并曾把Request入口Clone放在Hero前，而当前结算tick仍Hero先；原票未明确跨玩家优先，独立核只确认可达顺序差异、未判规格违例。main为保已接受Hero入口和两个入口一致，将Clone检查放在现Hero之后，保teamClone/hostLoading早return；夹具仅新增Hero返回pending的边界桩场景，不冒真实Hero消费/动画验证。

实际r1候选`24eac511`独立执行一次：full447源码/63PNG/18引用，编译0错误/73警告；Clone327/0，256位组合与pending Hero边界逐项实际打印；Boss78/0、Chest137/0、Hero1434/0。Cookie切片漏四个Clone状态字段，编译1/四CS0103，运行未达、无SUMMARY，**r1整体FAILED保留**，不能把0检查/0失败当通过。独立核真实投影原因后，`20287ce4`只补Cookie夹具与精确清理预检，不改产品或断言；r2只运行Cookie正控80/0、负控80/1、57/25、80/11，均编译0，负运行1且有目标FAIL及正常SUMMARY。

full/Clone/Boss/Chest/Hero只按r1→r2实际Git输入空差异复用，未在r2重跑；旧75/0与390源码只是历史。当前fixture抽真实10方法/枚举并编完整Clone/Routes；未投影的Hero等仍明确边界桩，256位expected白名单为夹具自写，不代协议推导。Clone及Cookie runner核freshTEMP、owner/重解析点/消费者，命名scratch全名单预检后删除，失败非零；main只读盘点r1/r2无消费者、仅轻量日志/result（产品DLL另保）。不触碰local/旧拒绝范围，不统计字节或哈希。

独立静态限定核位义、两终局入口、全灭真实caller、完整IEnumerator尾与capture/follow源门；r1原始结果与r2 Cookie四raw另独立核完。原生效果/真实消耗/库存、Robot终态、具体路线实际加载/传输及清理故障注入仍缺证，复合功能不宣称整体通过。当前进度：已勾2/3（本轮+0），R1实机未验、未用WINDOW（N/T不适用）、未部署/发行；按用户口径合入后关闭对应功能票，不补原勾选。

轻量证据：`%TEMP%/etgm-triage-20261110/integrated-521-r1/`保六命令、原始日志和失败；`integrated-521-r2/`保四Cookie命令/日志。各独占输出保result/compile/test日志，编译产品在`%TEMP%/etgm-integrated-521-build-r1/`；退役产物需重建，不改旧结果。

## 原候选与历史

2026-11-06，refs #521 / #6 / #7 / #12 / #14 / #486。基线 `cb449b38`，独立 `fix/521-team-clone`；实际产品 `d0154240` 已推并建 [PR526](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/526)（open、base=main、未合并），9产品路径173增10删，新Clone129行。主线151不改，本票177/0.177.0只是开放候选，未实机、未部署。最终编译、普通CLR75/0及独立STATIC成立；S1/S2有限接受2/3(+2)，R1未验，不是功能终验。

## 大白话与裁定

Clone不是原地拉起来：它保留背包，让整局从起始层重跑。原版只认识同一台电脑上的一名伙伴；联网每台电脑却只看见自己的原生玩家。照搬single会让一个先死的人自己改游标、回血并消耗道具，其他三人仍在旧世界，客机加载又会被主机权威挡住。

采用 **A全局共享**：等连接队伍全灭，主机按席位升序选一个已触发Clone的玩家，只消耗他一件；其他玩家及多副本Clone保留。各端跑自己的原Clone效果，保各自装备、钱包、仍存在的属性修正和本局账，回主机本局的起始路线。持有者先倒地不重开、不消耗，可被救起；救起取消本次等待。没有Clone仍正常团队结算，客机先等主机明确终局，不自己抢失败。

## 死亡与复活族矩阵（6项）

| 机制 | 原版事实与多人假设 | 当前处置 |
| --- | --- | --- |
| 普通死亡/全灭 | `decompiled/PlayerController.cs:4458` 唯一partner；现役网络倒地替换Die | 已有Lifecycle及#486普通永久统计，保实现；本票只在全灭前接Clone，不重做结算 |
| 倒地救援/坑复位 | `PlayerController.cs:2495` 原coop复活；网络已有3秒救援与#413坑复位 | 复用现役本体退出；Clone不套普通1HP/2甲/2秒恢复，不声称真实坑样本 |
| Clone | `ExtraLifeItem.cs:73` OnPreDeath；`PlayerController.cs:3872` 唯一伙伴等待、`:3897`世界倒转 | 本票A真实实现；全灭、多个持有者/副本只选一件是新规则 |
| Pig/圣君坎 | `PlayerController.cs:5052` 真死亡演出中的救回，不全在OnPreDeath | #486明确未验；Clone原Pig前置保留，完整网络救回单列，不用本票证明 |
| Gun Soul/篝火 | `ExtraLifeItem.cs:14/:130` 全进程篝火与世界reset | 保原Clone资格前置，不把同步一个静态字段说成完整多人规则；待独立判定 |
| 幽灵/换层/重连 | 原local两人体制；网络同体ghost与固定尸体 | #501/PR507另会话已有实际开放候选，未合并、不改其验收；本票基线仍现役down |

矩阵是覆盖索引，不是完成率；本轮一票A1/B0/C0/D0。不以“原样同步仍缺规则”名义开纯副本缺失票。

## 八项判定与事实源

1. **原行为**：wiki [Clone raw](https://enterthegungeon.wiki.gg/wiki/Clone?action=raw)及Reader HTTP200，说明满血保装备回起始层、Shortcut回其起始层、Robot6甲、Pig/Gun Soul先救。`decompiled/ExtraLifeItem.cs:41/:73/:109` 每件OnPreDeath注册/前置/CLONE直接return；`PlayerController.cs:3872/:3897/:3931/:3986` 等唯一伙伴、完整效果、每效果移一件、最后回血。
2. **单人假设**：本进程single/唯一GetOtherPlayer不等于网络全队；只能有一个世界目的地，不能让各持有者独立倒转。
3. **破坏点**：先死的客机可本地回血、SetNextLevelIndex并消耗，实际DelayedLoad被guard挡下；主机先死可拖仍存活队友回层。现役全灭与自动RosterAllDead直接结算，不会选Clone。普通楼层携带是1HP/至少2甲，不能替原满血。
4. **候选代价**：A等全灭/主机选一人，代价是waiting与选中slot进入现役消息及升协议；A任一先死立即拖全队背离local coop；B原地普通复活删除Clone核心。选A，不以D禁用省代码。
5. **推荐理由**：世界倒转只能共享裁决，消费仍属于选中玩家；最小确定选择不依赖死亡上行包谁先到，不把四人奖励改成四份库存。
6. **影响面**：Clone partial和Lifecycle/Vitals/Floors/BossRush/Checkpoint/Scoreboard/Protocol/Mod，共9产品路径。只四个MoveNext call替换，无新增消息族/通用保存框架/哈希回执/try-catch；完整native数值、等待、fade、UI、状态/returnteleporter程序保留。
7. **静态判据**：waiting随down同份vitals进入原sequence更新；ReadVitalsCore单次校验合法0/1/3。真实全灭两入口先主机选，再现役floor/checkpoint；初CheckpointPrepare本体退出在ProtectForRecovery前，避免把倒地免伤true保存到恢复保护。完整原效果尾结束才quiet/capture/follow；描述符same generation重传不再执行，本次消费先于保存库存。
8. **待实机**：正常双端/四端自然倒地/救起、多持有者和多副本、无Clone失败；各端真实满血/Robot6甲/状态与输入、库存/本局账；普通/Shortcut/BossRush实际加载、generation快照/readiness、检查点续局分开验。Pig/Gun Soul完整网络救回、原生Hive/坑/特殊模式等没有本轮证据，R1不勾。

### 多Clone：纠正初稿的事实过推

单条HandleCloneEffect只移一件，不等于一次死亡只启动一条。各Clone被动各注册OnPreDeath，`HealthHaver.cs:867` 调整组delegate后才在`:872`检查回血；内部没有“已经回血就跳过”判断，多件可能各启动协程并各移一件。wiki的全消耗说明不能凭单协程片段判矛盾。本票**主动选择全队全灭只消费一件**，不是原程序天然一次。`RemovePassiveItem:5588`按ID找首项后`:5601`实际移一个列表/销毁/重算，dock未实测，不把UI猜测当列表缺证。

### 真实资源（只读）

`EtG_Data/StreamingAssets/Assets/brave_resources_001`，ExtraLifeItem pathID `-5540137671338956894`，GameObject NextQuarter；PickupObjectDatabase `6081573529375381590` 的824项中Objects[311]同指。Clone id311，mode2/CLONE、consumedOnUse1、PersistsOnDeath0、CanBeDropped1、passiveStatModifiers空。名称key为`#CLONE_ENCNAME`，sprite `clone_002`。Gun Soul id489/mode1不是Clone。UnityPy只内存读，不输出游戏资源/程序集或写存档。

### 原IL接点（只读Cecil）

`PlayerController.HandleCloneEffect`工厂只new `<HandleCloneEffect>c__Iterator6`并赋本人后ret。MoveNext无异常区域；SetNextLevelIndex在IL_014D、DelayedBossrush IL_016C、DelayedNext IL_0180、RemovePassiveItem IL_0220，各一处。替同栈签名静态桥，不删原指令或分支，其他call不变；原FullHeal、Robot6、.5秒与1秒等待仍原体。只读安装0Harmony的EnumeratorMoveNext可从工厂newobj解析iterator，不执行Harmony装配或native体。

## 产品接线

- `src/EtgMultiplayerClone.cs:16` 前缀只记本人等待；`:24` 主机按连接slot升序选待触发，资格来自原ExtraLifeItem前置；`:40` IEnumerator wrapper去本轮down并推进完整原Clone效果，最后再清pending。
- `src/EtgMultiplayerLifecycle.cs:151` 安装原入口/MoveNext；`:443` 客机未接主机settlement不自行冻结，host先Clone；普通RestoreCoopPlayer取消waiting，session reset清本票状态。原health死亡仍正常发生，没有先加血阻Die制造通过。
- `src/EtgMultiplayerVitals.cs:260` down+waiting同份flags；`:512` 单次边界校验0/1/3，其余位/仅waiting拒绝，内部仍PlayerVitals类型流转。
- `src/EtgMultiplayerClone.cs:83` 两Delayed bridge在原_CR置loading之前开启**既有**checkpoint。否则客机LocalVitalsReady会停上行，检查点与生命状态都卡在旧down。普通/Shortcut按原DescribeNativeDestination，BossRush按NativeNextFloor+1与原BossRushRoutes；target1后的cursor2是Castle不是第二段。**SuperBossRush有意映射**：原Clone只对BOSSRUSH分派rush，Super原会走DelayedNext；候选将Super转真实rush路线以保模式/flow，不声称原Clone dispatch完全不变。此模式的实际加载仍R1未验。
- `src/EtgMultiplayerCheckpointTransfer.cs:99` 仅控制Prepare/Capture header72=selectedslot+1，0无Clone；`:296` 初Prepare先本体准备，再原protection，snapshot等完整尾回血。原上传/恢复digest布局和blob不变，Clone事件不持久编码，不会续局再耗；保存失败沿原CompleteCheckpointBarrier(false)继续加载，不清标后伪装成功或二次选Clone。
- `src/EtgMultiplayerFloors.cs:264` descriptor cloneSlot搭原byte5；Describe/Begin/Build/Accept携主机事件、边界校验≤4。客户端按samegen只执行一次、本地准备/普通carry，实际follow仍原generation/readiness门，不私自设置已ready；自动结算加载期不抢失败。

退出本体只用RestoreCoopPlayer(false)去本轮down键与恢复原collisions/savedDamage，不套普通1HP/2甲/2秒，也不清永久Curse/ownerless表。原spinfall/fallspawn `PlayerController.cs:5786/:5835`会清queuedAnimation并恢复AllInput，不强开原输入。完整角色/衣装/机器人/坑实际画面仍待原生。

## 已跑验证与当前边界

合法构建入口仅PR417 `c9be5d38` 的 `tools/build_review_candidate.ps1`，明确SourceDirectory本票src；最终d0154240先PlanOnly再full：390源码、63PNG、18引用，两个exit0，full0错误/73既有警告，compiler EXITED/drained。index/每待推commit安全检查通过，主题tip与PR526 head实际回核一致；没有推main。无RetainCandidate，scratch/DLL工具自清；最小结果：

- `%TEMP%/etgm521-final-plan-30410bafff744dc68aa16999746e3490/result.json`
- `%TEMP%/etgm521-final-build-7c22e47f6c8e4d6bb86231d7983c62e8/result.json`

r1/r2各Plan/full也合格但不是最终完整wrapper/门形态，不冒充最后资格或复写旧结果。Cecil是只读原接点，不是执行原生。正式插件、游戏、Steam、Unity/Wwise方法体、存档/配置/资源没有本轮操作。主树#456新原生结果保留，不把它当本票测试。

### 普通CLR与独立复核

`tests/test_clone.ps1:1` 明确SourceDirectory为候选仓库根，缺源直接失败，不暗切main；Roslyn抽10个真实方法（CoopSlotConnected/IsCoopDown/CoopTeamWiped/RestoreCoopPlayer/RequestNativeGameOver、ReadVitalsCore、DescribeNativeDestination/BuildFloorDescriptor、BuildCheckpointPacket/IsCompleteCheckpointPacket），另编完整Clone产品与BossRushRoutes。`tests/CloneTests.cs:1` 的native IEnumerator、FullHeal/Robot6、Unity/本体恢复副作用、外层checkpoint/transport和synthetic IL均明确fake；不是运行游戏方法体。每case重新配置本人Primary/本机slot与remote life，不把四body放同一原生进程。

独立执行一次，entry/compile/test均exit0，实际 **75/0**（70个规则/codec/桥与5个合成IL形状），13条fake未使用字段警告；结果 `%TEMP%/etgm521-clr-67f81fcc03de4b5ea40f9ebeef469938/result.json`。主代理回读result/compile.log/test.log，error=null，清理REMOVED_GENERATED_ONLY；投影源、fixture复制、Clone/Routes复制与EXE已删，只有轻量三个文件。覆盖实际waiting入口、原全队predicate/4席选择、timeout/recovery名单、client不抢失败、选中只移一件、同gen重复prepare、完整tail pending、普通救起取消、无Clone正常终局、普通/Shortcut/rush目的地桥、flags0/1/3及控制slot/digest区；外层Checkpoint barrier/FloorAccept/readiness是独立源码审查，**不是这75项的运行证据**。未做旧版本运行红绿，不把缺符号编译失败当旧产品反例。

编辑worker初稿过宽抽取不可运行，未当验收；曾在不存在的CheckpointPlayer抽取阶段退出，compile/test未执行，结果 `%TEMP%/etgm-521-clone-b6141e69d0b24b52926387d6a3f931c9/result.json` 为INCOMPLETE。其清理曾被环境策略拒绝，不换方式重试；主代理接管精简成387行fake/真实投影入口后由另一独立执行者跑最终75/0，旧失败不改写。

独立STATIC核当前d015候选接受S1/S2接线：完整原尾等待、client初Prepare在protection前、真正加载前checkpoint、选中本机只消费、消息单边界与samegen一次；R1缺证不据此拦静态PR，也不刷绿游戏。此前两误报已撤回：cursor2不是第二段；CompleteCheckpointBarrier(false)是**取消保存但继续原加载**，不是撤销Clone。不得据此清slot/二次消耗或造备用路径。多Clone“单协程一件”过推已纠正；Super有意映射明确列R1。

## 清理与接续

新自有候选/测试树checkout前排除local/assets/build/decompiled/.codegraph；新TEMP事前声明，不把历史untracked暂存。最终轻量result保留，最终CLR投影/复制源码/EXE及final Plan/full scratch/DLL已由实际入口清理。worker失败TEMP已发生保护拒绝，**不把失败结果仍在解释成再次删除授权**；旧#517/#510/#500/#493及更早拒绝同样永不重试，不绕local prune旧门。

本轮终末拟删除r1/r2重复Plan/full结果与已用完API输入，整条exec在CreateProcess前被策略拒绝，**路径/祖先重解析/owner/消费者核验及Remove-Item均未执行**。五范围保留BLOCKED_CLEANUP，不统计回收量，不再重试/换shell/改工具或以搬移绕过：

- `%TEMP%/etgm521-plan-6613b2c1f5314183b915875162c5e15e`
- `%TEMP%/etgm521-build-2cea6daa0eeb411ca21a012314c99e30`
- `%TEMP%/etgm521-plan-r2-0f81a048a4bd406ea346bcb8fdf3f022`
- `%TEMP%/etgm521-build-r2-9e8ececaaa5f4c5babd6802c05e58131`
- `%TEMP%/etgm-clone-api-ea6368a2c03a4b07a3156aaca6f6d9c5`

上述只是重复结果/API请求，不伪称功能必要输入或永久pin；实际最终源码/PR与轻量证据不依赖它们。对自有 `G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-521-tests` 未接受测试草稿另行清理，核路径/owner/重解析/进程/仅草稿与移除的整条命令也在CreateProcess前被拒绝，**所有核验、Remove-Item和git worktree remove均未执行**；该树保留BLOCKED_CLEANUP，不重试/换方式、不与被拒TEMP合并续删。当前 `etgm-521-audit` 为已推实际开放候选，保最终源码供PR审查；不是用永久pin保全部复制。清理受阻不改变S1/S2有限2/3或R1未验。

未用WINDOW，无双端采样或N/T。Goal继续active；Clone一票的源码/编译不代表死亡族/全同步完成。此前#457/PR461、#458/PR462、#488/PR490、#493/PR497、#500/PR503、#510/PR511、#517/PR518均有真实产品代码，保有限验收，不再以文档代实现。
