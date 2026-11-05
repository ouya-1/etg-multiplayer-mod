# #457 挑战房生命周期：A，BLOCKED草稿

基线 `5c6e46be`，协议151。refs #457；关联 #14/#7/#6，四挑战Boss原 #117–120→#332。族矩阵见 [挑战审计](challenge-modifier-semantics-20261105.md)；[草稿PR461](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/461)保持open，不合并。本票仅文档，无产品半实现；运行期unverified。

## 1. 原版行为

[wiki实际索引](https://r.jina.ai/https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)写每个战斗房随机modifier及Mega加倍。[官方raw](https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)直连403。源码 `decompiled/ChallengeManager.cs:88` 订Primary进战，`:111` 离战清唯一组，`:289` 从其房抽普通/Boss挑战。`:159` 原教程/Past/suppress/NPC目标房资格、权重/互斥必须保留，不根据wiki固定改数量。

## 2. 单人假设

Primary的一间房与战斗状态代表所有玩家；唯一挑战表和延后运行的modifier.Start能代表整局。本地双人同房并不覆盖四人独立房。

## 3. 多人破坏点

主机离战会销毁远端仍战斗房的挑战；并发房无法归属随机组。Instantiate不传room/owner（`:341`），基类仅`IsValid(room)`（`decompiled/ChallengeModifier.cs:51`）。只替一次CurrentRoom会漏Start、事件订阅、落物、全局状态查找及销毁，例如HighPriest以Primary位置清Goop（`decompiled/HighPriestChallengeModifier.cs:65`）。

## 4. 候选（3项）

- A：房内共享、主机裁决；代价是房组启动/结束/恢复和逐类消费者适配，未来需协议变更。
- B：唯一主机房决定全局；改动小，但其他房挑战与实际敌人/陷阱脱钩，否定独立探索。
- D：多人禁用并提示；省协议，但删除原内容，不作默认。

## 5. 推荐A与规则

同一房的首次合格进战由主机抽取一组，本房合格战斗参与者共享；原生清房/原资格结束，或本房最后一位合格参与者离战时，销毁本房组。**Primary若是最后成员，离战同样结束；若本房还有合格成员，Primary离战不能结束该组**，更不能销毁另一活跃房组。全员撤离但敌人未清也只销毁modifier，不清敌/开门；后来重新发生合格进战就重新抽取，不复用旧组。房间战斗状态不伪造。真正全局钟由主机统一裁决，Adrenaline见 #458。不重做个人物品池或补加入前奖励。

## 6. 影响面与阻塞

现役Rooms `:463`/`:547`已有占用与远端原生房事件，复用其身份，不搬Primary身体、不重造房间框架。Recovery `:90`/`:427`只带枚举，不是房组。完成需要逐类room绑定、事件与副作用消费者；单机制最小PR不能完整闭合，故本轮只交文档WIP，**不预占opcode、不改协议151、不写通用Primary替换**。不擅改Boss旧票验收。

## 7. 静态判据与实际结果

独立反驳已确认唯一组/延迟消费者/远端无PlayerController（`src/EtgMultiplayerMod.cs:5370`）。未来检查必须逐类覆盖订阅、创建、状态查找、收尾属于本房，不能以一次换房/模式枚举或行数当完成。本轮无src/tests改动，没有产品构建或运行期检查。

## 8. 待实机与进度

四人同房与两房进出战斗、Primary换房/倒地而别房续战；普通/Mega/Boss/NPC临时资格及恢复/迟到独立记录，不传送/强开门/强杀。未用WINDOW。

- [ ] C1 按现役房身份完整实现并编译启动/终止与逐类消费者归属。
- [ ] C2 房组主机裁决传递/恢复，保原资格、权重、互斥及NPC目标房。
- [ ] C3 四人原生不同房/同房生命周期验收。

当前进度：已勾 0/3（本轮 +0）。审计不是产品完成，BLOCKED源于实现依赖，不是等待用户决定。

收尾：本轮完整`etgm-457-audit` checkout带历史tracked local/assets，现役local prune仍要求取消的SHA门，故不能直接worktree remove绕过，保留BLOCKED。本轮TEMP结果删除也被策略拒绝，不换方法重试；详情见族报告，不触碰主树或他人工作。
