# B：特殊模式与隐藏内容

更新：2026-11-06。refs #570、#566、#559、#554、#504、#505、#534、#121、#332。本轮仅B；A38/C45既有候选与缺证保留，D尚未完成。完整B44先行矩阵与逐行原事实在[#554](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/554)，分类与迁移不是功能完成率。旧结论不改写，逐轮细节查Issue与不可变Git提交，不在当前专题累积流水账。

## 当前裁定与已交候选

| 子项 | 裁定 | 当前交付与真实边界 |
| --- | --- | --- |
| B16 Rainbow57503 | 全队共享 / 回写各自存档 / 支持 / 对象不适用 | #554 [draft PR557](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/557)，188，2/4；CLR112/0、只读IL27/0、full0错误73旧警告。Plan工具ok/ran=false但外层中断后outerexit不可得，不能补0 |
| B07 普通BossRush30022/19700 | 全队共享 / 回写各自存档 / 支持 / 对象不适用 | #559 [draft PR563](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/563)，189，2/4；CLR188/0、IL32/0、Plan/full0。真mode2两终体writer，不以普通枪龙/胜利页猜完成 |
| B23 Forge挑战56515/56530/Mega56525 | 全队共享 / 回写各自存档 / 支持 / 对象不适用 | #566 [draft PR569](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/569)，190，2/4；CLR239/0、IL39/0、Plan/full0。只原FloorCleared，30失败56530与统计/Beetle不重放 |
| B28 Turbo10503/57003 | 全队共享 / 回写各自存档 / 支持 / 对象不适用 | #570 [draft PR574](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/574)，191，2/4；CLR288/0、IL44/0、Plan/full0。只本次原Turbo枪龙writer，不重判客机toggle/角色/存活，不改倍率 |

以上均仅S1有限STATIC、S2替身/只读IL/构建及实际draft交付，N1/N2未验；没有真实双端、全模式、平台副作用或落盘通过。共享的是本次原授旗，不复制host历史档。#504普通22旗、#505本人三角色、#534入口个人八选一、#521 Clone候选保留，不重做或重跑旧窗口。

## 当前#570范围与事实

- 原`decompiled/AIActor.cs:2968/2970/2983/2984/3002/3004/3005`：已rewarded/Transmogrified退出；仅bound10500/19001且原Turbo门成立时10503→57003。`GameManager.cs:455/459/461`读本机GSM.isTurboMode，不证明全会话mode同步。wiki Turbo Mode raw403/Reader200只作覆盖索引。
- 正常Tonic实物FSM1704034995991902809的ToggleTurboMode=true，其它modefalse；真实CrisisStone EncounterTrackable id-1979530789884255966单prereq type4/10503/requireFlag1。10503原成就63；57003没有直接原成就case，fixture achievements只是通用SetFlag副作用替身。
- 基线7f56862d；12:11从origin/main新建WT，再正常cherry-pick十一已审自有前置，保他人main、不改父主题。当前main/origin/main646808fe包含他人Meters1秒修复，本票不冒该新产品验收。PR574 base main、十一累计路径含前置；本票三源4增3删、八路径155增17删分记。
- 产品仅有限集合+10503/57003与191/0.191.0。原HandleRewards hook、transpiler、host先写、20B E9/12B EA、固定观众/本人一次消费/ACK重发、三角色与父mode位均不改；无新source/helper/guard/trycatch/engine/存档结构。
- 四事前独占TEMP根`etgm-570-p191-20261106-1216-{plan,full,tests,il}-r1`。Plan12:23:41/full12:25:06/CLR12:26:31/IL12:26:40各fresh主树tracked0/EtG0首次结束：Plan tool0/ok/390源63PNG18引用/ran=false；full/compiler0、EXITED/drained、0诊断73旧警告；CLR288/0、IL44/0的compile/test0。真实Harmony只patch显式CLR替身，Cecil仅ReadAssembly原模块/唯一191候选；原JSON/log已独立只读认可。
- 八路径与十一前置/本票commit逐个安全检查，正常只推主题；PR574回读open/draft/unmerged，#570正文2/4（本轮+1）与189字评论已回读。最后两文档暂存门一度EtG2，后自然空闲正常同步；无本票UNSYNCED，不代推main/合并/关票/Release。

## 父候选事实与保留结果

- #554原57503在普通/高级DraGun两个真正OnDeathExplosionsCR MoveNext；#559 mode2分别30022→19700→胜利。client枪龙走streamed视图不调用完整iterator，E9消费本人位。BracketKey实物prereq type4/30022/true，19700附加消费者不冒称。原5writer与Rainbow/BossRush各自条件不改。
- #566原`Dungeonator/Dungeon.cs:1410/1412/1461/1463/1464/1465/1467`普通override/Forge/ACTIVE时两旗、Mega再第三旗；`AIActor.cs:3187/3200/3207/3212`最后合格Boss才调用。ForceStop仅清modifier，OnDestroy才清ACTIVE。ChaosBullets原prereq type4/56530/true；56515原同名挑战成就，不冒直接foreach次数或平台等价。
- #554两静态误报、#559计数169/Rainbow污染、#566计数332/41与item+5偏移均已按实际代码/原IL独立撤回，未改正确判据或加guard。#559 IL一次错误shell在根创建/有效执行前失败保留；#566暂停消息到达前CLR/IL已结束，旧“尚未启动”记录已纠正、未再次启动或重跑。
- 父独占根分别`etgm-554-p188-20261106-1012-*`、`etgm-559-p189-20261106-1048-*`、`etgm-566-p190-20261106-1144-*`；完整原结果/先后/安全交付在各Issue，当前不重跑或倒填旧WINDOW。#554 IL只有原test/compile.log、无JSON，不补造。

## 仍缺证与移交

- B08 Super资源确有电梯条目/required30021；Sherpa原FSM按10190/10220/10210/10400/19000/19700全true才写30021。10210当前C#/11bundle正常writer未绑定，BlocknerMiniboss实为10601；不是完整不可达证明，不改门/开模式或新票。Infinilich原两旗+10meta存在且client generic反射可达，不能套枪龙不跑iterator结论。
- B27个人Blessing55515与Gun Game300006分开。55515只有原BestActivePlayer.CharacterUsesRandomGuns门，11bundle直接字段/prereq/packedFSM未找到消费者，保缺证。Gunther实物Mask_Gun前置300006，原FloorCleared1504/1506按本地各玩家Blessing调平台成就→PlatformInterface73/335/340写300006；同步55515不证明Gunther/成就已修，不能把host个人Blessing复制给全队。
- 全Turbo/Rainbow状态、计时/计分、Challenge房组、Past/Paradox、Rat等纯同步或镜头/时钟缺口移交#6/#7/#10/#14。现有Past END_TIMES Ark降级团队胜利，不授全队过去、不因旧BossRush115失败禁现模式。Guide/Convict同步MoveNext三writer fence与Gunon拒ending分开，既有防护不删除。

## 边界与清理

未实机/联机、未启动或停止游戏Steam、未部署、未操作或复制玩家档；未执行真实Save/SetFlag/SetCharacterSpecificFlag/RegisterStatChange。每段编辑/验证/暂存/提交/推送fresh核主树tracked0/EtG0，busy只读/Issue。全部持久化**未验证，需实机并先备份存档**；未用WINDOW，N/T及采样间隔不适用。

只绝对PR417现役工具构建本票src，TEMP候选不是正式插件。Plan/full scratch入口自清；各新根结束已核绝对路径/祖先与子项reparse/本人owner/无活跃消费者，保唯一各活跃候选和轻证。CLR/IL工具副本明确删除请求被策略拒绝、实际未删，不换法。独立核验曾额外计算身份hash的偏差已制止，不作断言/验收/回执。不统计hash/回收量，不触旧拒绝/正式资源/存档配置/codegraph。checkout含历史tracked local，prune仍旧ApprovePlanSha256门BLOCKED，不worktree remove绕过。
