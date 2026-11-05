# A：元进度与存档归属

日期：2026-11-05；审计基线`78e6e910`，#480候选基线`d4c2765e`。本轮仅A，B/D未完成；C已有开放draft PR472/479，不合并，不将C证据挪作A验收。

## 边界与事实源

- 开场主树有他人tracked改动及双端EtG，只做只读审计/Issue。22:47后同次核实两者空闲，创建`../etgm-480-audit`；每个编辑/执行阶段再核现场。后续Rat夹具与EtG再次占用时立即停止，未启停任何游戏/Steam或其他进程。
- Issue/PR/里程碑全列表已分页读取；#6/#7/#10/#12/#14/#22/#436及相关Past票读正文和全部唯一评论。评论接口重复页按唯一ID与票面count核全，不无限翻页。#14 comment4525的E14个人永久档合同沿用，不重开全局“没同步”票。
- 原生以只读`decompiled/`及实际prefab字段为准，产品主树CodeGraph优先。wiki raw返回403，改通过Jina Reader读取[Unlocks](https://enterthegungeon.wiki.gg/wiki/Unlocks)、[Achievements](https://enterthegungeon.wiki.gg/wiki/Achievements)、[Save Button](https://enterthegungeon.wiki.gg/wiki/Save_Button)、[Frifle](https://enterthegungeon.wiki.gg/wiki/Frifle_and_the_Grey_Mauser)、[Shortcuts](https://enterthegungeon.wiki.gg/wiki/Shortcuts)及[Co-op](https://enterthegungeon.wiki.gg/wiki/Co-op)。Options/Save_Data/Save_File无正文，不作证据；Unlocks/Achievements后半的Exit条目不混入Enter。
- 未读写、复制、迁移或删除真实玩家存档；未执行真实Save、SetFlag、SetCharacterSpecificFlag或RegisterStatChange。所有持久化行为均**未验证，需实机并先备份存档**。未用WINDOW，N/T不适用。

## 矩阵（30项）

状态“既定/沿原生/已定待实现/缺证/NO_SAMPLE”是审计分类，不是功能完成率。“支持”是所选目标，不是运行期已通过。

| ID / 对象 | 归属 / 进度 | 模式 / 世界对象 | 原生与现状证据 | 裁定 / 剩余 |
| --- | --- | --- | --- | --- |
| A01 全局解锁flags | 个人 / 回写各自存档 | — / — | GameStatsManager:22/450；HostCheckpointState:301只存生成读取上下文；#14 E14 | 既定：不复制整个m_flags，不授予主机旧解锁；逐事件分类 |
| A02 角色flags | 个人 / 回写各自存档 | — / — | GameStatsManager:480/499；Past限定replay；#14/#108–114 | 既定：角色与账号均保真，不把相同角色当同一账号 |
| A03 原生session统计 | 个人 / 回写各自存档 | — / — | GameStatsManager:422/324/201；HostCheckpointState:275；#7 | 既定：恢复本人session，不全量覆盖永久档；mod结算不是该账 |
| A04 成就/解锁提示 | 个人 / 回写各自存档 | — / — | GameStatsManager:465/1081；#14 | 沿原生：本人合法事件才走原条件，不直接解锁平台成就 |
| A05 普通Boss首杀 | 全队共享 / 回写各自存档 | — / 主机裁决后广播 | AIActor:2970/2983/3019；ReplicaLifecycle:28；实际prefab绑定已补读 | 已定待实现：合格团队事件给在场账号，不追授；特殊控制器writer/Past/教程/模板单列，不重放整个HandleRewards |
| A06 Dragun角色条件 | 个人 / 回写各自存档 | — / 主机裁决后广播 | AIActor:2984–2997按PrimaryPlayer Robot/Bullet/Eevee | 已定待实现：按各自实际角色原条件，不复制主机派生结果；Bless/Turbo另属B |
| A07 原生击杀累计 | 全队共享 / 回写各自存档 | — / 主机裁决后广播 | AIActor:3013每合格敌+1，无killer参数；Combat:1054只写个人mod表 | 已定待实现：同一合格世界事件记各在场账号；变形/重复/erase原条件不改 |
| A08 mod击杀/首领结算 | 主机权威 / 仅会话内临时 | — / 主机裁决后广播 | Combat:1054/1123；#436 PR437 | 既定：致命信用与身体总数保持，不把显示总数写永久档 |
| A09 KillsThisRun | 个人 / 仅会话内临时 | — / — | HealthHaver:741；原生DeathPage:240/248；Lifecycle:439自绘结算 | 既定：已核失活旧页消费者，正常联机沿PlayerRunStats，不另开永久统计票 |
| A10 倒地次数 | 个人 / 仅会话内临时 | — / 主机裁决后广播 | PlayerController:4460；Lifecycle:525；#7/#413 | 既定：倒地被救起不等于NUMBER_DEATHS一次永久失败 |
| A11 最终死亡统计 | 个人 / 回写各自存档 | — / — | PlayerController:5096终局else才+1；Lifecycle:206/439与Scoreboard:996/1112无该writer | 已定待实现：普通地牢最终失败一次，不按倒地/胜利/断线次数；飞船override:149及Past原writer单列，未建泛票 |
| A12 Frifle普通猎杀 | 个人 / 回写各自存档 | — / 主机裁决后广播 | MonsterHuntProgress:108；AIActor:2970/2974资格排除；死亡/移除包不携该结果 | 已定待实现：各自任务判断同一合格事件；撤回“所有普通GUID无需协议”，不拿表现终局推永久进度 |
| A13 石柱猎杀/领奖 | 个人 / 回写各自存档 | — / 主机裁决后广播 | BossStatueDeathController:135/139只最终Kali；TriggerNextMonsterHunt:26/29 | 缺证：整组只一次，不按四具；领奖解锁属交互者，5枚币仍是真实世界拾取而非全员余额 |
| A14 铁匠四材料 | 个人 / 回写各自存档 | — / — | BlacksmithDetectItem:48；TakeBlacksmithPickup:34/70；NpcTalkAdmission/NpcInteraction；#10 | 沿原生：谁交谁推进，完整FSM/奖励仍未实机，不因别人完成自动给子弹 |
| A15 机器人电视 | 个人 / 回写各自存档 | — / — | BlacksmithDetectItem:72、TakeBlacksmithPickup；#10历史PHASE-DEGRADED | 沿原生：交付账号解锁，准入不代实际交付/可选角色验收 |
| A16 Ox机械臂层数 | 个人 / 回写各自存档 | — / 主机裁决后广播 | RobotArmQuestController:19/107；Dumbwaiter:89/92 | 缺证：保原5→0与Forge前置，动态部件归属未闭环 |
| A17 机械臂/气球持有 | 个人 / 仅会话内临时 | — / 主机裁决后广播 | RobotArmItem:74、BalloonsItem:75扫本地AllPlayers；QuestController:83消耗relevantPlayer | 缺证：网络远端不是完整PlayerController；不能看副本替人销毁 |
| A18 Tailor/Tinker捷径 | 个人 / 回写各自存档 | — / — | HutongGames.PlayMaker.Actions/SherpaDetectItem:47、TakeSherpaPickup:53/75；Shortcuts内部名Elevator Sherpa | 沿原生：付材料者推进，完整FSM未验；更正此前错误别名拆分，世界进入权留B/D |
| A19 霸权币余额 | 个人 / 回写各自存档 | — / 主机裁决后广播 | CurrencyPickup:131；FourPlayerMetaScenario:22/114；#14 E14 | 既定：仅拾取者余额变，不混普通硬币共享收入 |
| A20 前厅meta库存 | 个人 / 回写各自存档 | — / — | MetaShopController:273/278；ShopItemController:630/649；#10 | 沿原生：谁买谁解锁，不把公共地牢货位当跨账号前厅库存 |
| A21 偷窃解锁 | 个人 / 回写各自存档 | — / — | ShopItemController:604/607；#10/#442 | 既定：行动账号记原统计/flag，仇恨广播不是全员解锁 |
| A22 角色可选/基础皮肤 | 个人 / 回写各自存档 | — / — | FoyerCharacterSelectFlag；GameStatsManager:480；本地FoyerLobby | 缺证：名册/外观同步不授永久角色，完整原条件未逐一核齐 |
| A23 服装/起始枪皮肤 | 个人 / 回写各自存档 | — / — | FoyerCostumeController:19/50；FoyerAlternateGunShrine:70；#10 | 沿原生：解锁个人、穿戴可广播，具体RequiredFlag实例未全绑 |
| A24 Ledge等其余任务 | 个人 / 回写各自存档 | — / — | Unlocks列四次救Ledge；枚举不代完整FSM；#10/#14 | 缺证：Tailor已归A18，不虚构另一裁缝任务或猜修复 |
| A25 Hector | 未裁 / 未裁 | — / — | 未绑定具名源码/FSM或可靠wiki对象 | NO_SAMPLE：保用户点名，不猜成Hegemony或宣称原版不存在 |
| A26 六角色Past完成 | 个人 / 回写各自存档 | — / 主机裁决后广播 | Pilot:284、Marine:251、Guide:270、Convict:332、Robot:265、BulletPastRoom:360；#108–114/#12 | 缺证：看队友过去不授所有Past，既有replay写屏障不删；场景角色/参与者待B核 |
| A27 Cultist过去 | 个人 / 回写各自存档 | — / 主机裁决后广播 | CoopPastController:96/123/124；GameStatsManager:504取SecondaryPlayer | 缺证：四网络席不是本地P2，不把缺P2改成全员flag |
| A28 Infinilich终态 | 个人 / 回写各自存档 | — / 主机裁决后广播 | InfinilichDeathController:230角色完成、264–266模式/10meta、281个人Eevee；通用replay | 缺证：须分团队事件/个人条件/模式，不能统挡或统授 |
| A29 原生槽与联机续局 | 个人 / 回写各自存档 | 支持原槽继续 / 主机裁决后广播 | SaveManager:28/213/313；CheckpointPlayer原无原槽；#480 refs #7/#14 | 已定待实现：按本人原槽，hostA/clientB合法；173候选只代码/draft/BLOCKED，持久化未验证 |
| A30 楼层续局/永久档 | 主机权威 / 仅会话内临时 | 支持楼层边界续局 / 主机裁决后广播 | SaveButton；GameManager:1561/1574；HostCheckpointState:275/284、HostContinuation:206 | 既定：不任意房间回滚，不覆盖永久m_flags；生成只读覆盖不是未接线bug |

分类：既定9、沿原生6、已定待实现6、缺证8、NO_SAMPLE1。只有本票真实检查项计进票面进度，表格行数不代产品验收。

## #480 最小候选

选择甲：个人 / 回写各自存档 / 支持本人原槽继续、拒跨槽代入 / 主机裁决世界检查点。乙安装级唯一继续会把A库存/session记入B，故不采用。主机与客机可以不同槽；网络participant/seat不改、不切槽，不复制或迁移旧记录，不覆盖永久flags。

自然问题链：A槽合法checkpoint→离会→原生选项切B→旧GameManager保存A后ChangeSlot→新Awake调用GameStatsManager.Load。原InitializeRecovery不重跑，旧availableHostCheckpoint仍驱动Continue；文件只按participant，恢复把旧session装到新槽。这是静态自然可达，不称已发生磁盘损坏。

候选`400aad9a`已正常推主题`fix/480-save-slot-recovery`，远端tip一致；[draft PR482](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/482)保持open/unmerged。范围8源、3测试及本专题/短状态；逐提交仓库安全检查通过，非main交付。

- Reconnect新增Load postfix与首次/实际换槽刷新：未Load不先读默认A，同槽Load直接返回；实际换槽清旧恢复cache/preparation，重算host/client两路径，不重写连接框架。
- CheckpointPlayer和ClientRecoveryJournal各加一个原生SaveSlot字段，生产采集读本人CurrentSaveSlot；编码边界检范围。主机Continue、本地client文件准入、远端host记录准入各在真实边界比本人槽一次，不给库存/统计内层重复guard。
- EndHostCheckpoint写记录原槽。旧无槽文件只说明不兼容、不改写；菜单点名当前槽、拒绝理由，已有当前client记录不被旧host错误盖住。
- 远端槽不匹配的SetRecoveryError沿既有DrawRecoveryNotice横幅显示，未另加UI/超时guard；这只核源码可见渠道，不是实机像素验收。
- kind1独立HostCheckpointFormat11、kind2 ClientJournalFormat12；kind3仍RecoveryFormat10、kind4 NPC2。原income/NPC目录与branch校验保持，不能把公共格式常量误升成整套迁移。协议173/插件0.173.0，与151或其他开放候选不可混跑。
- 原产品已有SHA存储校验不倒删；本轮不新增hash断言、身份回执、fallback、try/catch或理论防护。

## 验证与未完成

- 独立静态复核确认同槽Load、换槽cache、hostA/clientB及远端拒绝在应用前；首稿小菜单优先级已修。静态不是运行通过。
- PR417工具路径`../etgm-414-audit/tools/build_review_candidate.ps1`，PlanOnly/full使用候选src与全新TEMP输出。首稿PlanOnly与全编译已通过：389源/63PNG/18引用，0错误/73既有警告；菜单后改仍需最终全编译，不用旧DLL冒充当前。
- 测试`tests/test_recovery_save_slot.ps1`用Roslyn提取实际Load/捕获/准入/codec方法，普通CLR/Harmony只对替身对象。原生session、库存/NPC、transfer、实际文件I/O为替身；旧格式小文件仅新建TEMP假数据。43个具名用例覆盖四槽采集/编解码、首次Load、同槽no-op、换槽失效/回原槽、hostA/clientB/clientC及格式分流。
- r1 fixture缺PeerHandle编译失败；r2 PowerShell解析失败且未创建输出；r3缺4个替身字段编译失败；r4编译通过后12项输出、随后捕获异常（替身体积不足/状态未设），不是测试通过。旧结果保留，后续只修夹具并新目录运行，不改原条件或历史失败。
- r5实际43/0，compile/test exit0；结果`%TEMP%/etgm-480-p173-20261105-2329-tests-r5/result.json`。首稿plan/full为`etgm-480-p173-20261105-2257-plan`/`-compile`，旧r1/r3/r4分别在2315/2326/2327具名目录，r2没有输出。
- 最终PlanOnly/full均exit0，仍389源/63PNG/18引用、0错误/73既有警告；结果`%TEMP%/etgm-480-p173-20261105-2332-plan-final`/`-compile-final`，后者DLL是当前唯一活跃审查候选。只读Cecil `tests/RecoverySaveSlotNativeIlTests.cs`实际21/0、csc/checker exit0，结果在`%TEMP%/etgm-480-p173-20261105-2335-il/test.log`，核真实Load签名/SaveSlot enum、当前DLL字段/捕获/codec/钩子/格式。未执行游戏程序集。
- 独立静态审查接受实际产品和测试范围，先前6个夹具缺项已闭合；剩余是原生/transport/像素/持久化测试边界，不加新验收条件。本票2/4（本轮+1），勾S2仅静态+替身+完整编译；N1/N2不执行。**未验证，需实机并先备份存档**。以后需各账号原槽续局及换另一槽拒绝、另一槽永久进度不变，不能只看ready/收包。
- `tests/HostCheckpointRuntimeTests.cs:97`会写SaveManager.SavePath，本轮禁止执行；老recovery runner含取消的身份/hash门及固定131，不盲跑。

## 保留与移交

主树他人tracked/index不动，仅主题分支正常推送与draft PR，不推main/合并/关Issue/发行。工作树首稿与当前候选DLL是活跃输入，必要结果留TEMP；此前TEMP删除保护拒绝不换方法重试。local只能现役prune入口，旧hash门仍BLOCKED，不用worktree remove绕过。

收尾只读盘点：本票10个预定TEMP根均核绝对路径与所有权，现有9个、r2从未创建，子项无重解析点、无活跃消费者。final compile DLL/结果为活跃审查输入；r5/IL日志是最小证据，旧编译DLL、测试exe/投影源/依赖副本及重复plan为可退役物，但既有TEMP删除拒绝不改方法重试，本轮未手工删除。PR417工具自身已清编译scratch；local现役入口仍要求ApprovePlanSha256，不执行旧hash门，不移除worktree绕过。清理BLOCKED不改变2/4结论，无UNSYNCED。

A05/A06/A07/A11/A12为已选方向的后续窄范围；实际Boss绑定同时含Gull召唤/Past/教程/模板，不能按名字复制flag。猎杀缺资格结果、飞船死亡override、Past及Infinilich需各自原条件闭环。现有#10/#14合同与纯同步/适配缺口移交，不凑票数、不把A全表装进#480实现。
