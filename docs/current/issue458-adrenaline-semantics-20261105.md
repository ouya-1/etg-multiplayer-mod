# #458 Adrenaline：A，BLOCKED草稿

基线 `5c6e46be`，协议151。refs #458；关联 #8/#14/#7，依赖 #457；[草稿PR462](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/462)保持open、不合并。族矩阵在 `fix/457-challenge-room-semantics` 分支的 `docs/current/challenge-modifier-semantics-20261105.md`。本票只有语义文档，无产品半实现，运行期unverified。

## 1. 原版行为

[wiki实际索引](https://r.jina.ai/https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)写普通每次翻滚+2.5%、最大150%，Boss+1%、最大130%。[官方raw](https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)直连403。`decompiled/DodgeRollGameSpeedChallengeModifier.cs:5`、`:10` 保默认gain/cap；`:18`订AllPlayers.OnPreDodgeRoll，`:24`每次clear/register自身GO，`:38`注销/清源。原生事件在`decompiled/PlayerController.cs:7046`，早于`:7050`静止拒滚：**保尝试事件，不改成成功起滚，不从动画猜次数**。

## 2. 单人假设

AllPlayers包括所有真实参与者；Primary房类型可代表每次翻滚；一组modifier源代表唯一战斗房。引擎最终写全局Time.timeScale，不存在每个人或每个房自己的世界钟。

## 3. 多人破坏点

远端Ghost剥掉PlayerController（`src/EtgMultiplayerMod.cs:5370`），主机本地订阅收不到其原生事件。各端独立Register会导致命中、冷却和世界推进分叉。跨房用Primary判Boss会错gain/cap；TickSend姿态（`:6993`）没有真实OnPreDodgeRoll事件。

## 4. 候选（3项）

- A：主机按挑战房合格参与者的原生尝试事件累计、共享最终世界钟；需要房实例事件/倍率/结束状态及协议。
- B：改成触发者个人枪/移动加成；省世界干扰，但重做原钟、数值效果与手感，不选。
- D：多人禁用并提示；实现小但删内容，不作默认。

## 5. 推荐A与组合规则

同房合格参与者尝试事件贡献该房source；其他房不贡献该source，但同受最终全局钟。普通每次+0.025、单源≤1.5；Boss+0.01、单源≤1.3。不同活跃挑战房source保原相乘；`decompiled/BraveTime.cs:83`合成后`:95`挑战模式最终Clamp≤1.5，非挑战≤1。**两Boss房可以合成1.5，不是全局1.3，更非无限加速**。

钟状态层级写定为**仅Adrenaline的未Clamp房源乘积**，不发送含手表/Boss等其他源的最终Time.timeScale。主机按房保存原累计因子，合成一个Adrenaline权威输出；主客各以一个专属镜像source通过现有SetTimeScaleMultiplier替值，由各自原BraveTime栈同其他来源相乘并最终Clamp。客机不订roll后自行裁决/Register，只应用这个主机值；它是权威镜像，不是第二个随机/时间裁决源。主机不同时把每房因子再Register到栈，避免自我重复；客机也不把最终钟再次乘入/直接覆盖Time.timeScale。

某房组结束只从主机合成中移去该房因子，重发乘积；全部Adrenaline结束才清专属镜像source。其他活跃房因子、手表、Boss镜头和揭示manager源保持，不ClearAll。两房普通源的乘积可在最终Clamp前超过1.5，**不能提前把Adrenaline乘积夹到1.5**，否则与其他慢镜相乘会改原公式。原生同源Register相乘，更新只用Set。此为待实现协议层级，不声称现有产品已有镜像。

## 6. 影响面与阻塞

依赖 #457分房挑战集合、实际尝试事件与参与者/房关联、倍率终止/恢复状态。未来涉及Rooms/RecoveryState/Clock/Protocol及真实OnPre入口，须实际升版；本轮仅文档WIP，**不改151、不预占opcode、不造新身份/房间框架、不给Ghost加PlayerController、不搬Primary**。#120的Boss局部Rage仍归 #332，不改旧条款。

## 7. 静态判据与实际结果

独立只读反驳确认原事件顺序、普通/Boss默认值、最终Clamp与远端无逻辑。未来检查主机按触发者实际房判Boss、客机无独立裁决源（保权威镜像），某房结束移除贡献重算、全组结束才清镜像，不以收到姿态/播放roll clip当事件成立。本轮无产品代码、无事件/协议测试，不声称编译启动通过。

## 8. 待实机与进度

四人同房交替/同帧尝试翻滚、普通/Boss累计；两房source组合与最终Clamp；房组终止/断线/换层无残留；叠手表/Boss慢镜不清其他源。命中/冷却/发收顺序/超时门限验证只限本加速机制影响，不扩整套网络终验；时间敏感项严格时序，不窗口替代。未用WINDOW。

- [ ] C1 真实OnPreDodgeRoll事件按原语义到主机、关联本房/参与者，编译通过。
- [ ] C2 主机钟保原gain/cap/最终Clamp，房组启动/终止/恢复完整。
- [ ] C3 四人同房/两房原生累计、生命周期与命中/冷却/超时验证。

当前进度：已勾 0/3（本轮 +0）。BLOCKED是房实例与事件依赖，不是等待用户决定。

收尾：本轮完整`etgm-458-audit` checkout带历史tracked local/assets，现役local prune仍要求取消的SHA门，不直接worktree remove绕过，保留BLOCKED。本轮新TEMP结果删除命令被策略拒绝，不换方法重试；不触碰主树或他人工作。
