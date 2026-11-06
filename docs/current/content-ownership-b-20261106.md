# B：特殊模式与隐藏内容

更新：2026-11-07。本轮仅B，refs #629/#554/#559/#566/#570/#575/#457/#6/#7。A至少46与C45已裁记录保留，D有限候选不代全部；B原44项先行矩阵在[#554](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/554)，当次付款拆为B45，不当功能完成率。最新main`54c65059`，本票独立候选不带入其它未合产品，下载仍151。

## 当前裁定

| 子项 | 归属 / 进度 / 模式 / 对象 | 当前证据与剩余 |
|---|---|---|
| B02 普通永久入口/首次费用 | 个人 / 回写各自存档 / 支持 / 不适用 | 真实normalrequired30400、30020首次free；本人解锁不复制host，原退出/普通电梯消费首次bug不并修 |
| B45 普通Boss Rush当次付款发起 | 主机权威 / 仅会话内临时 / 支持 / 不适用 | #629/2/4，仅S1/S2离线；[draft PR631](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/631) open/unmerged/base main。host本人原3/首次free，clientannounce前拒绝并人话；单src14新增，不跨账号付款/新writer |
| B21 Challenge尝试/30解锁 | 个人 / 回写各自存档 / 支持 / 不适用 | 原根Start+1非失败，现有writer不补；mode握手/恢复重建计数时机纯同步移交#6/#7/#457 |
| B41 Paradox临时裂隙与解锁 | 个人 / 回写各自存档 / 支持 / 不适用 | 原portal个人临时位/两unlock writer存在，不新增API；恢复缺portalEeveeTex纯状态同步移交#6/#7 |
| B08 Super完成两旗/10meta | 全队共享 / 回写各自存档 / 支持 / 不适用 | 原source存在，六旗10210正常writer与客机Clockhair终点缺证；不套枪龙streamed不跑、不改门或新增writer |

其它B01–44沿#554完整逐行矩阵与各原票；现有Past END_TIMES Ark降级团队胜利，不授全队过去，不凭可描述场景开正常Past。没有新禁模式清单或原数值变化，持久化全部未验证，需实机并先备份存档。

## #629真实原资格与最小产品

- `decompiled/ShortcutElevatorController.cs:65/:76`是独立付款trigger，仅normal未paid发`announceBossRush`，不同于144/146/320发车。`ActivateBossRushElevator.cs:14/:15`只本机FindObject/SetBossRushPaymentValid，不能解host自身gate。
- UnityPy1.25.4仅读`shared_auto_001`真实FSM`-8061579921545304590`、GO`4179958420277472078`/NPC_Shortcut_Sherpa_ElevatorRoom：globalannounce→Set Cost float3→Test Meta(type4/cost)→Cost yes→Take Meta(type4/amountcost) yes→Activate。`TakeConsumable.cs:38/:43`与`BravePlayMakerUtility.cs:129/:130/:158/:160`只本机GSM meta，不是客机扣host账户。
- 同FSM两个UnlockState由30020false进入，原Set30020true+Activate，无TakeMeta，首次free；真实`shared_auto_002`组件`671902486525690509`/GO`6214117988718863197`Foyer_ElevatorChamber normalbossrush! required30400、SBR30021，normal显示门不是30020。WikiBossRush Jina raw200核Forge shortcut/free/3作索引，原资源条件保真。
- main`FoyerBossRushPrefix:99`拒client发车，`FoyerRushAvailable:42`看host本机paid。另原付款trigger未hook，client自己付3只能解自己gate；推荐host本人付款，client跟载不进其无效收费入口。乙跨端payer→hostgate需协议/跨账户事务，不取，不把钱包共享。
- `src/EtgMultiplayerFoyerBossRush.cs`14新增：同installer给HandleRushTriggerEntered装prefix，client+Foyer+normal未paid先`SetFoyerLobbyCollapsed(false)`、原`NoteLobbyEvent(MenuText(...))`显示“Boss Rush由主机发起并支付，客机无需付款”，然后false。host/offline/paid/nonRush/Super保持原路；不改TakeConsumable/SetSaveFlag/余额/免费/3/发车/协议151，不新状态/guard/helper/异常/ledger/存档字段。
- Poincare实际两资源独立内存读与源审确认S1 STATIC；此前Pauli资源读取失败保缺证，其虚设“客机扣host”已撤回，不冒他通过。独立STATIC不是正常Harmony/付款缺席或提示像素通过。

## 本轮验证状态

23:13:39与23:13:44 freshmain tracked0/EtG0建自有稀疏629树/写src，local/.codegraph未materialize；每段编辑/验证/提交/推送仍同次核。后续EtG间歇占用只读/Issue，不取消或干預任何进程。

首次CLR原`etgm-629-p151-20261106-2318-clr-r1` compileExit1/CS0103 Fake MaxPeers缺失，test未执行，不当产品失败/基线红；原result/compile.log保留。未执行runner的-and换行CommandAst与Vector2.XY此前已纠；23:32:50新fresh0/0补Fake MaxPeers3，修正输入2332-clr-r2 compile0却testExit=-532462766/检查0，原log只有CLR异常打印失败，未行为判定。Fake旧回调body/source不符合真实Harmony按原参数名otherSpecRigidbody/sourceSpecRigidbody绑定；23:41:32新fresh0/0只对齐Fake两个真实native签名，再用事前独占2342-{clr,missing-payment-hook}-r3，旧r1/r2不重跑或改写。产品14行未变，归因仍需新执行证据，不凭猜测标通过。

原事前`etgm-629-p151-20261106-2318-{plan,full,il}-r1`三阶段已首终态：唯一合法PR417/c9be5d38工具实际`OutputDirectory`/`SourceDirectory`，旧briefOutDir未调用保纠错。Plan389src/63PNG/18refs/oktrue/ranfalse、scratch清；full同输入、compiler70884自然EXITED/exit0/drainedtrue/diag0/73旧警告，唯一私有DLL保留未部署，不再跑已结束阶段。首次精简IL compile/test0、22/0，原JSON/log回读一致；只Cecil ReadAssembly/Dispose核原native字段、两hook及局部调用先后。两UNVERIFIABLE保留：FSM资源与完整CFG另源审、真实付款与UI像素未执行；S1资源另独审不抹掉IL边界。作者旧形状草稿未运行，不用它造假FAIL。

完整FoyerBossRush产品文件与真实Harmony只patch显式CLR假elevator，原资格/NPCFSM/个人meta/notice/peer/clock仍模型；新r3实际54/0、compile/test0，去实际新hook单mutation1/compile0/test1、54中26FAIL，runner0只预期失败检测，不当正向。Dalton最终独立原JSON/log逐核正负/Plan/full/IL有限条件成立；normal未paid8组40断言确有，两误报撤回，不膨胀实现。主线程actualPR631七路径/head/body回读齐，当前2/4（本轮+2），只S1/S2；N1/N2不执行，不把模型当原生。

## 已有B候选不重做

| 内容 | 现有开放草稿 | 有限离线证据 |
|---|---|---|
| Rainbow57503 | #554/PR557，188，2/4 | 112/0、IL27/0/full；Plan工具ok但outerexit不可得，IL原无JSON不补造 |
| NormalRush30022/19700 | #559/PR563，189，2/4 | 188/0、IL32/0/Plan/full，不猜勝利 |
| Forge挑战三旗 | #566/PR569，190，2/4 | 239/0、IL39/0/Plan/full，不复制30失败历史 |
| Turbo10503/57003 | #570/PR574，191，2/4 | 288/0、IL44/0/Plan/full，原mode/倍率不变 |
| Gun Game300006/Gunther | #575/PR580，194，2/4 | 147/0、IL33/0/Plan/full，本人Blessing，不把55515无消费者冒Gunther位 |

旧草稿/结果不合入main、不重跑或重算验收。55515消费与Super10210正常writer仍缺证，Infinilich客机generic原OnBossDeath会启动含writer协程但终点未证，不补造漏授或旁观全Past授旗。

B21独审同时区分main与PR461`764e6413`：main无房组源码；候选只跳绑定房子manager的Start，根Start仍原+1，transport26/66mode变更可重建根。B41原portal39/40设置本人CosmicTex/临时位，GSM508/510和Infinilich279/281各原unlock，RecoveryState88/426只布尔漏纹理。两项只移交机制，不在629新增写入路径。

## 交付与清理边界

产品`d90530b5`已明确七路径提交、index/待推commit安全检查并正常主题push，远端tip一致；actual draft PR631 open/draft/unmerged/base main，七路径/head/body回读。产品/四tests自有效执行后不变，后续仅两摘要收口，不main/合并/关票。

00:06执行者/作者/独审全部停止消费，七本轮TEMP根绝对路径/本人owner/祖先子项reparse0/进程消费者0/依赖核后，删除EXE及复制Harmony/Cecil/MonoMod工具；保原result/log、负控输入、唯一full候选DLL，不重跑旧结束检查。Curie两个未运行形状草稿已apply_patch删、clean且无ignored/local/codegraph后正常worker remove。audit树待最终纯文档安全同步后正常remove，不先记已清；旧被拒范围、local、正式插件/资源/档配置/.codegraph和他人树不碰、不换法续删，不统计回收量。

未实机/联机、未启动游戏Steam或结束任何进程、未操作或复制玩家档/真实Save/GSM/平台writer、未部署/合并/关票/main/Release。未验证，需实机并先备份存档；未用WINDOW，N/T/采样间隔不适用。完整A–D Goal继续active。
