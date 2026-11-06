# B：特殊模式与隐藏内容

更新：2026-11-06。refs #554、#504、#505、#534、#121、#332。本轮只做B，A38/C45既有候选与缺证保留，D尚未完成。主线`cb449b38`；从origin/main新建自有`fix/554-personal-rainbow-completion`，只快进已审自有PR532主题`e62f7a86`；[draft PR557](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/557)实际open/unmerged，base该父主题，不合并父PR。

## 结论与范围

- 完整44行先行矩阵与四组归属词在[#554](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/554)正文。每行先核存在性再裁归属，六Past与Cultist到达/完成分列；矩阵不是功能完成率。
- 保现有BossRush目的地、Rainbow个人八选一、Challenge房组与Clone候选，不因旧115失败禁整个模式。现役END_TIMES Ark降级团队胜利，不能把可描述fs场景当正常过去已进入；不造新禁用UI。
- 本票只原`BOWLER_RAINBOW_RUN_COMPLETE=57503`。推荐**全队共享 / 回写各自存档 / 支持 / 对象不适用**：共享的是本次真实原终点，不是主机历史档；不按客机本地模式、角色、存活、领奖重新计算。
- #534/PR536为入口个人菜单，#504/PR530为22普通Boss旗、#505/PR532为本人三角色条件；它们不包含57503且不重跑。BossRush终点两组旗/10meta、Challenge Forge副作用、Blessing/Turbo完成后续逐项裁定，不冒称已修。

## 原版事实与单人假设

wiki [Rainbow Mode](https://enterthegungeon.wiki.gg/wiki/Rainbow_Mode?action=raw)直连403，[Reader正文](https://r.jina.ai/https://enterthegungeon.wiki.gg/wiki/Rainbow_Mode?action=raw)实读200描述击败High Dragun后Bowler奖杯，只作覆盖索引。

- `decompiled/DraGunDeathController.cs:78`与`decompiled/AdvancedDraGunDeathController.cs:39`是`OnDeathExplosionsCR`工厂；真正完整MoveNext末尾分别`:177`/`:201`原`IsRainbowRun`后`:179`/`:203`写57503。
- `decompiled/GameStatsManager.cs:96`排除Past/Foyer/教程，`:450`在本机旗标集合写入并触发原成就；单进程本地合作共一档不是远端账号共享。
- 客机死亡显示由表现通道管，不从普通枪龙身体死亡推57503；主机旧true仍保本次合法在场观众，不复制旧`m_flags`。

## 当前真实候选

10:06:41.860同次fresh主树tracked0/EtG0后写三个产品路径，7增3删：

- `src/EtgMultiplayerBossFlagProgress.cs:26`有限集合只加57503；wrapper先原SetFlag正常返回，再原E9/EA固定事件时观众、去重与重发。本人消费只同名位，不改父三角色条件或原host写。
- `src/EtgMultiplayerMod.cs:1466`就近给两个真实`OnDeathExplosionsCR`的EnumeratorMoveNext装现有同栈transpiler。只替SetFlag call operand；其它同方法原写因集合未纳不发布，不patch整个GSM。
- `src/EtgMultiplayerProtocol.cs:599`候选188、plugin0.188.0避已用187；20B E9/12B EA、run/Event可靠、原保存结构及算法不变。父22/三角色能力保留，不合并别的主题。

10:08:53.219同次fresh0/0后写完整父CLR夹具与显式正常/高级假iterator、真实Cecil静读检查；10:10:20.248fresh0/0修未执行计划数字为112。尚无执行通过，不把计划数当验收。

## 验证与移交

- S1独立STATIC与S2离线/实际PR交付已收，当前2/4；两原MoveNext各五SetFlag只有57503入新增集合，不产生额外普通22旗source。枪龙先走`TryRetainStreamedBossTerminal`/`streamedDeath`视图，客机不调用完整iterator；E9消费才记本人位。N1/N2保持未勾，不代真实双端/持久化。
- 只读先行矩阵含实际Challenge PR461 mode握手/房组，不说全无同步。Rainbow/Turbo续局context字段和生成覆盖仅各自窗，不证全局会话状态；纯同步移交#6/#7/#10/#14。
- Guide/Convict replay在同步MoveNext禁止三writer，Gunon直接拒ending，两者分开；Paradox内部Eevee身份与临时纹理不混，恢复纹理仍缺；Rat特殊item/奖励key/727掉落分开，保交互者付款。
- BossRush首层先后误报已独立撤回：FloorDestinationAvailable不读CurrentGameMode，加载后NativeFloorDestinationMatches才查模式，不改正确产品。原专用计分producer/入口解锁FSM未绑定，保缺证，不猜不存在。
- S2分支偏移误报已用原IL片段独立撤回：普通get_IsRainbowRun@0783后brfalse@0788，高级@0F41后@0F46，数组索引差1，+2是writer get_Instance。保正确predicate+1，未改断言/重跑；执行者IL短暂暂停解除，不当产品/测试失败。首次busy四输出未创建与后来真实执行分记。

## 本轮新离线结果

四个事前独占TEMP根均为`etgm-554-p188-20261106-1012-{plan,full,tests,il}-r1`，不是旧父182重跑：

- PlanOnly于10:19:28同次fresh0/0首次启动，原`result.json`为ok=true，390源/63PNG/18引用、ran=false；仅输入与AST资格。实际PR417工具c9be5d38，SourceDirectory本票src，无旧hash/local入口。外层命令中断后工具自然退出/drained，父进程退出码不可得，不补记outerexit0、不重跑。
- full原结果ok=true，0错误/73既有警告；compiler于10:21:56.192启动后自然EXITED、exit0/drained=true，唯一188候选保留TEMP未部署。工具scratch已清，候选不是正式插件。
- CLR于10:23:20同次fresh0/0首次执行，原`tests-r1/result.json`为`PASS_OFFLINE_NOT_NATIVE`，compile/test exit0、**112/0**、自然退出无残留。完整产品BossFlagProgress/Protocol/Policy/ReliableStream与真实工具Harmony只patch显式actor/Bro/Statues及两个假iterator；39本票检查覆盖原终点前后、非Rainbow、主机旧true、本人历史/角色不重算、重复/换层、换绑定/晚加入/ACK和原离线路径。原Unity/source资格/transport/clock/player与成就均替身。
- 只读真实Cecil于10:23:29同次fresh0/0首次执行，`il-r1/test.log`为**27/0**、csc/checker exit0自然退出；包含两原factory→MoveNext、原条件跳转和57503 writer、候选两装配接点/有限集合与父分发/reset。真实模块仅ReadAssembly，不执行writer或Harmony patch游戏；本根实际只有test.log/空compile.log，无result.json，不补造。

主线程10:24:15/51分别回读原结果与日志，不冒独立再跑。三产品源未变，旧两静态误报撤回、不改正确断言、不追加guard。真实Unity/Harmony、正常双端/四端、前厅奖杯/退出/恢复/落盘均未验证，需实机并先备份存档。未用WINDOW。

## 安全交付

10:25:58明确九路径暂存、10:27:00补最终专题暂存、10:27:02提交、10:27:15只推主题各同次fresh主树0/EtG0，index与待推commit安全检查通过。产品/三测试/三当前文档commit`4429d834`已正常同步，远端主题tip一致；PR557回读open/draft/unmerged、base PR532主题与九实际路径。两摘要/专题链接收口另作安全纯文档提交，不推main，不以PR开放当原生通过。主树HEAD/origin/main仍`cb449b38`、tracked clean，无UNSYNCED。

## 边界与清理

每段编辑、验证、暂存、提交、推送都同次fresh核主树tracked0/EtG0，busy只读与Issue。不启停游戏/Steam/他人进程，不部署，不操作或复制存档，不执行真实Save/SetFlag/SetCharacterSpecificFlag/RegisterStatChange；**未验证，需实机并先备份存档**。PR仅open draft，不推main、不合并/关票/Release。未用WINDOW，N/T及采样间隔不适用。

四新根10:24:08独立只读核绝对路径/祖先与子项reparse0、owner本人、活跃消费者0；10:28:41终核本轮helper/exec均已自然退出。Plan/full scratch已由入口自清，保唯一188候选与最小结果。CLR/IL EXE、Harmony/Cecil工具副本删除请求被执行策略拒绝、未删，不换法重试；它们非功能输入但保BLOCKED。旧TEMP保护拒绝不换法；自有checkout materialize历史tracked local，现役prune仍旧ApprovePlanSha256门BLOCKED，不worktree remove绕过。不统计回收量/hash回执，不碰正式插件、资源、存档配置或.codegraph。
