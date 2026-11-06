# B：特殊模式与隐藏内容

更新：2026-11-06。refs #575、#570、#566、#559、#554、#508、#515。本轮仅B27个人Gun Game/Gunther；A38/C45候选与缺证、D尚未完成保留。B44先行矩阵在[#554](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/554)，B27须细分55515与300006，矩阵/迁移不是功能完成率。旧结果从各Issue/不可变Git提交查看，不累积当前流水账。

## 当前裁定与范围

- #575 Gun Game300006与Gunther：两项均**个人 / 回写各自存档 / 支持 / 对象不适用**。共享的只是本次真Forge清层事实，本人Blessing决定是否调原成就/解锁，不复制主机条件、不给未blessed账号、不加alive门。
- S1有限独立STATIC、S2新离线与实际[draft PR580](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/580)已收，2/4（本轮+1）；替身147/0、只读IL33/0、Plan/full0，独立终审只读原JSON/log确认。N1/N2未验；候选194、正式下载151，不部署/发行/合并/关票/推main。
- 基线646808fe；12:44:49 fresh主树tracked0/EtG0从origin/main新建`fix/575-personal-gungame-unlock`，12:44:51再fresh0/0正常cherry-pick自有#506/#508/#515六前置→8a464a39。保最新main，不改父主题；计划PR base main，累计前置与本票三源增量分记。

## 原事实与最小候选

- 原`decompiled/Dungeonator/Dungeon.cs:1412/1431/1491/1495/1504/1506`普通override、Forge69原+1在先，后按每名本地玩家CharacterUsesRandomGuns调用原AchievementUnlock(enchanted)。`PlatformInterface.cs:73/75/76/335/339/340`先映射300006再平台原方法。无额外存活/计时/领奖门，不用10500/胜利页/descriptor猜FloorCleared。
- wiki Sorceress/Gunther Reader原文200已读，通关原Gun Game/Gunther；UnityPy1.25.4仅内存核brave_resources_001真实Mask_Gun EncounterTrackable id-8872012079726075392单prerequisite type4/saveFlag300006/requireFlag1。55515只是另一个BestActivePlayer blessed完成位，当前11bundle直接字段/prereq/packedFSM未绑定其消费者，不冒Gunther前置或整体不存在。
- 父E7真实GSM IncrementStat返回后捕获FORGE69的原writer事实，client按本人binding/run事件一次消费。12:44:52同次fresh0/0本票三源6增3删：consumer内typed stat一次解析、本人原+1后仅FORGE69与本人Primary.CharacterUsesRandomGuns就近调用原AchievementUnlock；plugin0.194.0/协议194。source/20B E7/12B E8/有限集合/固定观众/ACK/重发不变。
- 不directSetFlag300006/55515、不patch整平台、不重放整个FloorCleared/Beetle/Challenge、不新source/helper/guard/trycatch/fallback/engine/存档结构。主机原AllPlayers后段照原生，不重复写；客机本人条件独立，不因主机未blessed丢本次Forge事实。

## 当前新离线范围

- 12:46:27/12:47:17各fresh主树0/EtG0写三tests。13:12:23新fresh0/0首次CLR实际147/0、compile/test0；父107+40，四组host/clientBlessing混合/原顺序/本人旧flag/其它stat/重复/换层/绑定/ACK/晚加入/offline/nonordinary。Platform/个人Blessing/原GSMflag显式CLR替身，真实Harmony只patch假GSM，不调用原平台/Unity/保存。
- 13:12:32另一fresh0/0首次Cecil实际33/0、compile/test0，仅读原Assembly-CSharp/唯一194候选：原FORGE69/玩家门/成就顺序、平台300006映射与本票个人primary/原API而非directflag。两段自然结束，原compile/test.log与JSON已回读；父107/27旧窗不重跑。
- 四事前独占TEMP根`etgm-575-p194-20261106-1249-{plan,full,tests,il}-r1`，12:48全不存在。实际PlanOnly外层0、ok/ran=false/390源63PNG18引用；full自然EXITED/exit0/drained、0诊断73旧警告，唯一194候选保留。独立静审确认本票src/PR417工具，不为构建补造compile.log/test.log。各段fresh主树tracked0/EtG0，busy只读/Issue，不重跑Plan/full；13:16:04暂存/19提交/32push均新fresh0/0，八明确路径52285e70与六自有前置逐commit安全检查后主题同步，实际PR580 open/draft/unmerged、base main，累计前置与本票窄增量分记，S2只离线勾。

## 其它B候选与缺证

| 子项 | 当前候选 | 真实边界 |
| --- | --- | --- |
| Rainbow57503 | #554/PR557、188、2/4 | CLR112/0、IL27/0、full仅离线；Plan工具ok但outerexit不可得，IL原无JSON，不补造 |
| 普通BossRush30022/19700 | #559/PR563、189、2/4 | CLR188/0、IL32/0、Plan/full仅离线；原mode2双终体writer，不猜胜利 |
| Forge挑战三旗 | #566/PR569、190、2/4 | CLR239/0、IL39/0、Plan/full仅离线；原FloorCleared，不分享30失败历史 |
| Turbo10503/57003 | #570/PR574、191、2/4 | CLR288/0、IL44/0、Plan/full仅离线；真原Turbo writer、不改倍率、不重判clienttoggle |

这些候选各自open draft/unmerged，本票只复用原stat前置、不合并flag主题或重新算其验收。旧静态误报/错误shell/消息先后与清理拒绝保留，不改旧FAIL/BLOCKED。#504/#505三角色、#534入口个人八选一、#521 Clone候选不重做。全mode/时钟/镜头/纯同步移交#6/#7/#10/#14。

B08 Super资源/原Sherpa六旗入口存在，但10210正常writer未绑定，实际BlocknerMiniboss设置10601；非完整不可达证明，不改条件/开模式/新票。独立反驳核`BossDeath.cs:68/192-216`客机generic会调用原OnBossDeath，再在GameManager启动原迭代器，不能套枪龙streamed不跑或宣称漏两旗/+10。原`InfinilichDeathController.cs:215-227`death与Clockhair、`:228-248`Eevee提前退出门尚无正常客机跨越证据，`:259-266`两旗/原10本身未屏蔽；入口/客机终点仍缺证。Past END_TIMES Ark降级团队胜利，不授全队过去，不因旧115失败禁现BossRush。

## 边界与清理

未实机/联机、未启动或停止游戏Steam、未部署、未操作或复制玩家档，未执行真实Save/SetFlag/SetCharacterSpecificFlag/RegisterStatChange/平台成就。**未验证，需实机并先备份存档**；未用WINDOW，N/T与采样间隔不适用。静态/替身/编译不代真实双端、全mode、平台或落盘。

输出只本四新TEMP根；13:12:45执行者核绝对路径/全部祖先与子项reparse0/owner本人/活跃消费者0，保唯一194候选及最小JSON/log。Plan/full scratch入口自清；可退役CLR EXE/Harmony四工具副本与IL EXE/Cecil删除请求在启动前被策略整体拒绝，未删/BLOCKED、不换法重试。旧TEMP不触，local只现役prune，旧ApprovePlanSha256门BLOCKED不以worktree remove绕过；自有WT保当前输入/PR复核，不视永久豁免。不统计hash/身份回执/回收量，不触正式插件/资源/存档配置/codegraph，清理不能提高验收。
