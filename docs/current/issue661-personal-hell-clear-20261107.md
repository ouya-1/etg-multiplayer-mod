# #661：本人角色 Bullet Hell 终清

## 当前280真实祖先组合（2026-11-14）

从已接受mainb801cc46/compat275正常融合本票原PR及十一真实祖先；kind2..10保当前Day1、原角色/数值/writer资格，未重做Past路线或加存活门。当前进度：已勾2/4（本轮+0），原未验框/FAIL/BLOCKED保留。

实际本套：64/0，六负控compile0/test1及只读24/0。十套合168负控中58提前返回、无末尾SUMMARY，不冒全部完整末尾；各序列数量不是跨序列累计或功能率。组合完整482源编译0/101警告，源码与分轮原文限定独核完成，见[原轮](evidence-final280-20261114/round1.md)、[补项](evidence-final280-20261114/round2.md)。

本组合已由原PR707正常合入mainb6b1e24c，本功能票按授权行政关闭、原进度2/4（本轮+0），源码已合入、实机未验，不补N/关父。实机/平台/存档/Steam/正常四端未验，正式271不动，未用WINDOW。下列原冻结检查与失败保留，不改写。

更新：2026-11-07。关联 [#661](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/661)、#554 B30、#615；本轮仅B内容归属。当前 **2/4（本轮 +2）** 仅STATIC/OFFLINE；[实际draft PR663](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/663)保持open未合。

## 裁定与事实

**个人 / 回写各自存档 / 支持 / 对象不适用**。共享本次合法世界终清资格，角色进度记在各账号本人session角色，不抄主机角色或旧flags。

- wiki [Bullet Hell 原文](https://enterthegungeon.wiki.gg/wiki/Bullet_Hell?action=raw)已读；原四核心Past入口/Gunslinger双Lich条件不改。
- `decompiled/InfinilichDeathController.cs:212` 原死亡迭代器；`:215`等待death、`:227`yield原Clockhair、`:228`Primary存在才在`:230`写`CLEARED_BULLET_HELL=1100`。
- `decompiled/GameStatsManager.cs:475`无角色参数重载按`:477`本机`m_sessionCharacter`转`:480`三参writer；不能用主机角色或本端Primary身份替代。
- 原只读IL：`InfinilichDeathController/<OnDeathExplosionsCR>c__Iterator1.MoveNext`唯一两参数角色writer位于`@012e`，前栈为GSM/1100/true。后续Super两世界旗`@0393/@03a3`、10meta`@03b4`、Eevee旗`@0480`完全分开、不改。

## 必要候选依赖

基线main/origin/main `5e83d57c`；本人稀疏`etgm-661-audit`、`fix/661-personal-hell-clear`，不含local/.codegraph。正常接父#504产品为`1019eecc`、PR644产品为`6ca49840`，只消版本/短状态三冲突，不改父场景产品。

PR644仍draft/open：`src/EtgMultiplayerPastScene.cs:91`包含Infinilich、`:98`安装OnBossDeath prefix、`:157`方法在client`:161`返回false；`:922`Outcome仅结算/重启控制，没有1100消费。**本票必须包含该host-only前置，不得单独装main旧反射链叠第二writer。** 父旧离线记录不计本票；main原writer到达性旧UNRESOLVED不洗绿。

112开放PR真实Protocol/Plugin实源逐页核：PR477已用218，故本票 **219 / 0.219.0**，不改别票候选。所有父PR保持open未合；本票只topic/draft，不推main、合并、关票或Release。

## 三源最小补丁

- `src/EtgMultiplayerMod.cs:1466`只patch原迭代器`AccessTools.EnumeratorMoveNext`，真实0Harmony只读已有该API。
- `src/EtgMultiplayerBossFlagProgress.cs:79`选唯一两参数`SetCharacterSpecificFlag`同栈替换；`:97`wrapper先原writer，再正常host/session业务入口。唯一内部原调用1100/true不再层层复验。
- `src/EtgMultiplayerBossFlagProgress.cs:105`原world/new1100两个真实producer共用sender，不是单次helper；world原22集合/资格/原写保持。
- E9仍20B、EA仍12B；`[5]`由确定的reserved0变小union：0原22世界旗，1仅1100；`[6]`仍0、payloadint32仍16。`:133`唯一包边界闭合union；`:142`原binding/dedup内按kind消费本账号writer，ACK复制kind。原固定观众/run/eventId/0.35s重发/ACK保持，不补晚入/离线历史。
- 未新增消息族、迁移、通用meta引擎/ledger、罕见guard、fallback、hash或身份回执；不改原Clockhair/Primary/Super/Eevee及个人Past。

## 独立核验与执行范围

Dirac严格无工具、只给定原来源及当前三源差异：栈/重载、先原后发、两用途sender、闭合union/本人角色消费符合最小复杂度，未发现实际缺陷。仅STATIC，不代API运行/正常身份/网络/持久化。

四新TEMP根`etgm-661-20261107-0418-{plan,full,clr,il}-r1`事前核不存在，独立命令槽已执行、主线程回读原JSON/log：

- Plan/full用现役无hash`etgm-414-audit/tools/build_review_candidate.ps1`，source为本人候选；不运行旧hash builder，full只留唯一未部署DLL。
- 新CLR使用完整E9/Protocol/Policy/ReliableStream、真实Harmony只patch普通CLR FakeHellDirector生成MoveNext/FakeActor；假GSM/session/peer/clock。`BossFlagProgressTests.cs`仅共享stubs，其旧Main/52项不执行。
- Plan开始04:18:06、full开始04:19:44，各freshmain0/EtG0/csc0。Plan exit0/ok、393源/63PNG/18引用只输入；full exit0/ok、0错误73既有warning、compiler自然EXITED/drained，唯一DLL未部署。
- CLR开始04:21:22，正控实际64/0、compile0/test0。六负控均64项、compile0/test1且普通FAIL：去hook11、去本人消费11、抄host角色5、重复副作用7、错kind14、去binding4；缺消费负控没有被预造模型洗绿。
- CLR脚本原outerexit1来自最后指定负控遗留LASTEXITCODE，原result状态PASS不改；只在runner末尾补成功`exit 0`，不重跑已结束窗口，新增退出行尚未运行。产品/测试判据未改。
- 父测试在本候选仅做直接兼容：旧runner显式选BossFlagProgressTests.Main并编入新角色stubs，版本期望219、kind1/world错配命名和原写后共用publisher调用改为当前合同；原#504冻结提交/52及17结果不改。当前父suite未重新执行，不声称通过；新64/24原结果不重跑。
- 只读IL开始04:21:41，实际24/0、compile/checker exit0；唯一原012e/原栈/重载、PR644来源、两producer/本人消费/dispatch/reset/219已核。不据指令存在冒Clockhair时序或Unity运行通过。
- 新Cecil仅读真实原Module/0Harmony及新候选，不执行原iterator/GSM/Save/平台writer，不复制玩家档。静审与独立命令执行分离；每段freshmain0/EtG0/csc0，busy只读。

S2包括实际draft回读已齐：04:25:56暂存、04:25:58提交、04:26:32正常topic push各freshmain0/EtG0；十本票明确路径及两父待推commits逐个安全检查，主题tip一致。04:27:18创建PR663并回读open/draft/unmerged/base main、27依赖路径、三源219与必要644前置。主线未推改，父PR仍open。S1/S2有限勾2/4，N1/N2未执行。

真实Unity/Harmony、双端/四人、账号binding/Clockhair时序、原保存与退出恢复均**未验证，需实机并先备份存档**；本会话不执行。未用WINDOW，N/T与采样依据不适用。

## 清理与旧边界

四新TEMP根已只读核绝对路径/owner本人/reparse后代0/活跃消费者0，拟退役CLR七case的EXE/四工具DLL/generated source副本与IL EXE/Cecil，仅保原JSON/log和唯一full候选。实际删除命令在CreateProcess前被工具策略拒绝，**CLEANUP_BLOCKED_TOOL_POLICY**：未执行、未删除、不换shell/脚本、不搬移或重试，未清副本与证据保留待合法入口。清理阻断不改产品判定，不写清理通过。

旧TEMP拒删/未知tmp与655含local的哈希入口BLOCKED完全未触碰或续删。本人661稀疏树不含local，待短文档主题同步后可正常移除clean worktree；不能用该操作绕TEMP拒删。旧失败/违规不重写，不重跑#504/634/655及五模式已结束窗口；A–D整体未完成，B47矩阵规模不是功能率。
