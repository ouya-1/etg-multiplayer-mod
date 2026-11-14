# #705 双巫妖原两旗

## 当前280真实祖先组合（2026-11-14）

从已接受mainb801cc46/compat275正常融合本票原PR及十一真实祖先；kind2..10保当前Day1、原角色/数值/writer资格，未重做Past路线或加存活门。当前进度：已勾2/4（本轮+0），原未验框/FAIL/BLOCKED保留。

实际本套：r1替身LogBoth编译失败保；只补本套后两个序列各25/0、十六真负控case，只读17/0。十套合168负控中58提前返回、无末尾SUMMARY，不冒全部完整末尾；各序列数量不是跨序列累计或功能率。组合完整482源编译0/101警告，源码与分轮原文限定独核完成，见[原轮](evidence-final280-20261114/round1.md)、[补项](evidence-final280-20261114/round2.md)。

本组合已由原PR707正常合入mainb6b1e24c，本功能票按授权行政关闭、原进度2/4（本轮+0），源码已合入、实机未验，不补N/关父。实机/平台/存档/Steam/正常四端未验，正式271不动，未用WINDOW。下列原冻结检查与失败保留，不改写。

## 范围

本票只B31真实双Lich最终体原`GUNSLINGER_PAST_KILLED=52001`、`GUNSLINGER_UNLOCKED=52000`，逐项**全队共享 / 回写各自存档 / 降级现普通Ark团队胜利 / 对象不适用**。原source没有消费者角色门，不按client当时角色猜；不改Paradox临时新局、双体出生/宇宙材质、Clockhair、伤害或正常入口。

用户最新要求仅完成手上#705后停，不再开新范围；整体A–D仍有缺证，不能把本票收尾当全目标完成。B矩阵仍在#554，实际47唯一行；A/C/D此前候选与旧失败不重做。

## 基线与原事实

- main/origin/main `fb92a9be`，主产品707/155；本人`fix/705-gunslinger-past-flags`从origin/main正常合入已交PR703/c55c2771（含PR644、六Past、PR657），父承接`f7fd4c0`。父draft均不合并、不推main。
- `decompiled/LichDeathController.cs:78`检查DoubleLich，`:81`遍历本房，`:83`有其它活Boss且非subboss时不算最后体；`:94`最后体才`:98`启动HandleDoubleLichPostDeathCR。
- 原`:264`、`:265`按52001→52000写两旗，`:267`才首次yield；第一体/普通Lich走其它CR，不能替原最后体完成。无角色1000、Hell1100、stat50或直接meta增量。
- wiki [The Gunslinger](https://enterthegungeon.wiki.gg/wiki/The_Gunslinger?action=raw)经Jina只读200：Paradox普通Lich只给临时Gunslinger新局，真正双体终点才永久解锁。路线/存档未验。
- 52000实际读者：DeathPage664/746、FoyerFloor26、HellDrag34/35、Infinilich231、PauseMenu209；52001尚未绑定独立UI/资源reader，只保明确原writer。GSM637/638不是两旗消费者，不能泛化。

## 最小产品

三源 **6增3删**：`src/EtgMultiplayerBossFlagProgress.cs:32`唯一world集合32→34；`src/EtgMultiplayerMod.cs:1531`精准真实HandleDoubleLichPostDeathCR MoveNext挂现world matcher；两版本234/0.234.0。没有新增guard、状态、helper、try/catch、opcode或角色字段。

必要父`src/EtgMultiplayerPastScene.cs:91`包含LichDeathController，`:98`挂原OnBossDeath；`:161`拒client、`:187`放行host，Mod实际安装。这让原host最终体source仍可运行，不是给被抑制原writer挂死接点。consumer仍kind0原SetFlag/本端m_flags与原评估，不强制Save，可靠层/旧账不变。

## 验证

S1独立`STATIC_LIMITED_CONFIRMED`，S2实际[draft PR707](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/707)及新离线已回读，当前 **2/4**，原生N1/N2不勾。PR707 base为PR703，十个路径、open/draft/unmerged。先前独审ref误认已证伪撤回，不为误报加guard。静态/离线不代真实网络或持久化。

- r1输出：`%TEMP%/etgm-705-20261107-1625-p234-{plan,full}-r1`。PlanOnly404源/63资源/18引用exit0；full16:24:31自然exit1，CS1504内存不足、5重复定义、CS0010页面文件不足，7诊断，候选未保留。CLR/IL未启动，原FAIL不改绿。
- 当时一次工作门返回git异常/EtG=464，不能当可信0；随即停后续。另一次PS7初始化OutOfMemory使票面/通知未执行，后已补记。独立再核FreeVirtualMemory仅316996KiB，未杀进程/改页面文件或系统配置。
- 16:33新门git exit0/main0/EtG0/csc0，FreeVirtualMemory46858040KiB，环境实质恢复；404源路径唯一、5个重复诊断名各只一处，不改对应产品。新r2独占`%TEMP%/etgm-705-20261107-1635-p234-{full,clr,il}-r2`，仅新编译与此前未启动的CLR/IL，沿用输入未变的Plan r1，不重跑旧FAIL。
- 新r2独立执行并回读：full404源/63资源/18引用、exit0/0诊断/73warning；CLR双序各25/0，8类负控双序均compile0/test1普通FAIL；Cecil只读17/0。源未改，旧r1失败仍FAIL，不以新通过覆盖；actual draft707回读后才勾S2。
- CLR编入完整E9/protocol/policy/reliable-stream与实际PastSceneDeathPrefix，selector/账号/调度/平台评估为假类型；完整原活Boss枚举仅源码/IL。原平台成就没有这两旗分支，假评估计数不当成就。

**未验证，需实机并先备份存档**：正常双/四端真正双体终点各账号两旗、退出保存、第一体/普通Lich/Paradox临时重启/晚入负控；不传送、强开门、强杀或改档制造通过。本会话不运行真实游戏/GSM/Save/platform、不操作或复制玩家档、未部署/合并/推main。未用WINDOW，N/T不适用。

## 收尾与遗留

B39 Cultist完成原死亡→outro对白后固定1000，而PR657 CompleteFinal/RequestSettlement混纯断线、ResolveWinner每match过早；只记账无法保原完成条件，`NO_FAITHFUL_HOOK`已在#554附录移交#625，不按冠军或到达推授，不新伪完成票。#699/PR7032/4仍仅两到达旗。

16:42合法stage后提交门遇EtG2即停，等待同两进程正常消失；16:49/50新合法门完成产品`2d1c8ad6`与父承接提交逐个安全检查、正常topic push并核tip一致，UNSYNCED解除，未推main。本人705源码树待本页同步及clean/依赖核后正常移除；此票收尾后按用户要求停止，不再扩范围。

r1/r2 builder scratch已清。五个实际输出根已只读核绝对路径/owner/祖先与后代reparse0/外部consumer0；只申请本次CLR/IL再生源码与执行副本删除，一次命令在CreateProcess前工具策略拒绝，**CLEANUP_BLOCKED_TOOL_POLICY，未执行/未删除**，不换shell/入口/拆项/搬移/重试。保私有候选与原JSON/log最小证据，残留执行副本不是都必需；既有拒删TEMP未碰，不能称全部清完。旧#699编辑重叠、各历史测试FAIL原样保留。
