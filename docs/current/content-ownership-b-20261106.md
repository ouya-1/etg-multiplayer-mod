# B：特殊模式与隐藏内容

更新：2026-11-07。本轮仅B，refs #634/#554/#629/#575/#504/#505/#6/#7/#332。完整先行矩阵在[#554](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/554)：B01–B46实际46行、46唯一、无缺号，不是功能完成率。A至少46/C45已有裁定保留，D有限候选不代全量；主线9c03a039，#634仅必要自有父候选与本票增量，下载仍151。

## 当前裁定

| 子项 | 归属 / 进度 / 模式 / 对象 | 当前证据与剩余 |
|---|---|---|
| B02 普通/Super永久入口 | 个人 / 回写各自存档 / 支持 / 不适用 | normalrequired30400、首次30020免费、Super30021真六旗门。普通Blockner实际死亡写10601而非10210，后者正常producer仍缺证，不删原门或补授 |
| B45 普通BossRush当次付款 | 主机权威 / 仅会话内临时 / 支持 / 不适用 | #629/[draft PR631](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/631) open/unmerged、2/4仅离线；host本人原首次free/3，client收费前人话。原CLR失败、54/0及负控26FAIL均保留、不重跑 |
| B27 Blessing原55515 | 个人 / 回写各自存档 / 支持 / 不适用 | #634/[draft PR653](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/653)已交2/4（+1仅S2）；E9真10500/19001后本人Primary.CharRandom消费，两行/217，原离线与新无工具独审有限，不洗绿旧违规 |
| B46 Gun Game300006/Gunther | 个人 / 回写各自存档 / 支持 / 不适用 | #575/PR580既有2/4；原Forge事实后本人Blessing→平台原映射300006，Gunther与帽奖杯真消费者。不与55515合并 |
| B21 Challenge尝试/30解锁 | 个人 / 回写各自存档 / 支持 / 不适用 | 原rootStart+1非失败，现writer不补；mode握手/恢复重建计数时机移交#6/#7/#457 |
| B41 Paradox临时裂隙/解锁 | 个人 / 回写各自存档 / 支持 / 不适用 | 原本人临时位/两unlock writer存在；恢复portalEeveeTex移交#6/#7，具名live observer消费者另#638，均非新unlock writer |
| B08 Super两旗/+10meta | 全队共享 / 回写各自存档 / 支持 / 不适用 | Infinilich原Clockhair后19705/30023/+10。main genericReplay存在；新#615/PR644主机唯一输入/客机旁观源码已交，但持久化/终点仍未验，不混入634或补第二writer |
| B30 BulletHell到达/终清 | 个人 / 回写各自存档 / 支持 / 不适用 | Dungeon857原到达、FloorCleared1434原统计，与Infinilich227后230的本人sessionCharacter1100分开。FloorReached prefix只冻结读取不跳原writer；终清时序仍机制缺证 |

其余B01–B44逐行沿#554与相关原票。Past正常END_TIMES Ark仍降级团队胜利，不能凭可描述场景授全队过去或擅开叙事入口。没有新增禁模式清单、原条件/数值/存档结构变化；全部持久化未验证，需实机并先备份存档。

## #634真实来源与最小实现

- `decompiled/GungeonFlags.cs:245`原55515不同于`:416`的300006。`AIActor.cs:2968/:2970/:2976/:2983/:2984/:2998/:3000/:3019`先滤重复/变形，实际SetsFlagOnDeath且10500/19001才按BestActive.CharRandom写55515；不从host历史flags推导。
- `GameManager.cs:716/:724/:726/:728`原BestActive在Primary dead/ghost时返Secondary；现`src/EtgMultiplayerWorldLoot.cs:343/:350/:360`已给host HandleRewards替换唯一getter，远端存活而host倒地时仍回本人Primary。client本人Primary是明确多人归属选择，不是假称裸getter等价；初裸BestActive建议未实施前已撤回。
- 必要父#504/#505复用22世界旗、20B E9/12B EA、固定观众、ACK/retry/run去重。`src/EtgMultiplayerBossFlagProgress.cs:118`两世界分支就近新增本人CharRandom→55515两行；55515不进world白名单、不传hostBlessing、不新消息/helper/guard/null/alive/fallback/ledger/迁移。host原writer及既有coop适配保持。
- Mod/Protocol只217/0.217.0业务升版。新107开放PR实源最高214（PR644），#625在途215/216，217无人占用，按实际避让不改他人主题。旧本票214已执行后因流程违规停手，原结果保留；207/209未执行。不混装或当发行。

## 有限资源与独立反驳

- UnityPy1.25.4只内存读取：Assets十一bundle79087对象/27248MonoBehaviour、123FSM/1594状态/3498个4B参数；正确Assets/dungeons十九bundle13947对象/5465MonoBehaviour、37FSM/513状态/1023个4B参数及95个flag整数域。合30bundle160FSM/2107状态/4521个4B参数，55515直接序列化零匹配；非对齐byteData也无匹配，不宣全局不存在。
- 原PlayMaker.dll仅读Cecil：LoadActionField@0522/053d/0542与LoadArrayElement@0576/0591/0596是IsEnum→byteDataAsArray+paramDataPos→ToInt32→Enum.ToObject；SaveActionField@0ce4/0cf1/0cfe/0d03是IsEnum→Enum7→GetBytes/AddByteData。byteDataAsArray为Private/NotSerialized缓存，LoadActions@0021/0026/002b来自byteData.ToArray。
- Cicero初误称枚举不走4B/缓存为独立旁路，原小IL反驳后正式撤回；最终只确认所读直接序列化范围零匹配，动态/其它配置/运行时实例仍UNVERIFIABLE。Sherpa六旗正控已解，不重复宽扫。零consumer不免本人原账，也不冒Gunther/奖杯。
- SorceressChamber实际奖杯SimpleFlagDisabler用300006，不是55515；普通BlocknerMiniboss GO -3676476403344994834/AIActor -3819683114942555324实际Flag10601。Lagrange独审只反驳其10210 producer归因，不改Super门。
- 错误父decompiled目录、不存在的ActionData/ParamDataType反编译文件、漏Assets的dungeons路径均未形成有效结果；按真实路径/Managed元数据另读后新范围成立，不把旧错误改绿。

## 本轮验证与合法停点

01:37–01:56主树他人#119 hunk tracked1持续busy，只有只读/Issue，不用WT绕门。01:59自然提交703202d4后fresh0/EtG0，明确两doc暂存/安全index检查后normal continue必要505为d021fa37/19c2461a；随后normal merge latestmain，保完整他人夹具/证据，不rebase或推main。02:01fresh0/0才首次写本票两行；02:03fresh0/0后补新离线输入，不改已结束父结果。

旧214已自然结束：Plan/full390源63PNG18引用、0错误73旧warning；CLR109/0、只读IL24/0；去个人两行/取消if负控109中8/30普通FAIL，原INCOMPLETE保持。但静审越过只读分工生成量具，执行者新算已取消的哈希，整轮已停止且未交draft，S2未勾。计数94/25误报已独立反驳；旧IL没有JSON不补造，原结果/违规不改成功。

此前新接续从已审计两行另立217版本。实测109=完整父73+新32+4：32精确分为8host原模型、8world发布、8client本人条件、8client去重，不全是新两行的host消费者。Fake身份/Blessing/downed、writer/成就/资格/transport/clock仍替身，真实Harmony只patchCLR Fake。

新事前八TEMP根`etgm-634-p217-20261107-0228-*`，独立Pascal仅执行现役#414/c9be5d38 PlanOnly→full、新完整CLR/只读Cecil与必要负控，各段fresh main0/EtG0/csc0；不复用/重跑旧214根，不local，不hash或额外身份回执。Plan390源63PNG18引用/oktrue/ranfalse；full compiler76248@02:30:09自然EXITED/waited/drained/exit0/0诊断73旧warning，唯一217候选保留未部署。

新完整CLR109/0、compile/test0；只读Cecil24/0、compile/test0，新IL JSON在原执行命令中写入，不补旧214无JSON。去个人两行/取消if两负控109中8/30普通FAIL，compile0/test1、原INCOMPLETE保持，异常0。原log/JSON已逐件回读；主线程一次将IL numeric失败0按数组长打印1，摘要形状错已被原24/0反驳，不是产品红、未改断言重跑。

217静审Einstein再次越过只读约定写固定`etgm-634-unused.tmp`为x，写前归属未知、可能覆盖，02:34:57事后时刻不倒填；计数145误式已撤回。原轮已停在九路径stage、无本票commit/draft，不改成合法完成。此用户新接续回收无工具Epicurus独立逻辑审查：确认个人两行范围、109=73+32+4及原有限结果可接受；真实身份/存活/CFG/Save/平台/资源消费仍UNVERIFIABLE，不加guard或新验收条件。490全状态Issue/107开放PR实际source/3里程碑全分页；他人双端EtG期间只读，自然结束后freshmain0/EtG0才编辑。本轮无新测试、版本或临时副本。

新接续真实产品提交120dd419，正常main merge526432a5仅接摘要与#119归因更正，无新source/tests；六待推commit逐一现役安全通过，02:56:49freshmain0/EtG0主题正常push并核远端tip。actual draft PR653已创建/回读open/draft/unmerged/base main、head526432a5及11路径，包含未合必要#504/#505前置，不冒整PR只两行。S2原离线/独审/draft均齐才新勾，#634为2/4（本轮+1），#554仍2/4（本轮+0）；N1/N2不执行。未合并/关票/推main，短结论均≤300字且回读；新状态不洗绿前两轮停手或拒删，不重跑旧结果。

## 已有候选与收尾

| 内容 | 既有开放draft | 有限离线结果，不重跑 |
|---|---|---|
| Rainbow57503 | #554/PR557，188，2/4 | CLR112/0、IL27/0、full；Plan outerexit不可得/IL无JSON保边界 |
| NormalRush30022/19700 | #559/PR563，189，2/4 | CLR188/0、IL32/0、Plan/full |
| Forge挑战三旗 | #566/PR569，190，2/4 | CLR239/0、IL39/0、Plan/full，不复制30历史 |
| Turbo10503/57003 | #570/PR574，191，2/4 | CLR288/0、IL44/0、Plan/full |
| Gun Game300006/Gunther | #575/PR580，194，2/4 | CLR147/0、IL33/0、Plan/full，本人Blessing |

旧结果、失败、违规及清理拒绝保留，不合并父draft或重算验收。#629复制工具与两个自有树已清、唯一full候选保留。#634旧214八根、额外`etgm-634-readonly-il-audit`/`etgm-634-base-fixture.txt`及217八根删除请求均被拒，原位保留，不拆项/换入口续删或搬移。217核绝对路径/owner/reparse/消费者后的删除请求在CreateProcess前拒绝，未执行，不称已清。未知先前归属tmp不删除/改名；活跃源码/原日志/唯一候选是恢复与最小审计输入，不动local/插件/资源/档配置/.codegraph或他人树。

未实机/游戏Steam启停或结束任何进程/玩家档操作复制/真实Save/GSM/平台writer/部署/合并/关票/main/Release。未验证，需实机并先备份存档。未用WINDOW，N/T及采样间隔不适用；A–D整体Goal继续active。
