# Spice：共享世界污染、个人原效果

## 当前整合候选（2026-11-12）

基线 `838288ed`（已接受PR798，兼容257/wire255），正常merge保留PR531原祖先 `a33583fd`。冻结候选 `a1353e39` 已完成本轮检查，精确应用到整合树并比对src/tests/tools无差异，保共享污染/个人属性、两条WorldLoot规则及已接受基座/装备/Master Round、生成权威、枪魂/前厅/UI/接纳/诊断。使用 `CompatibilityRevision=258` / `PluginVersion=0.258.0`，内包byte255不变；0xEB保留且完整opcode检查成立，不回退181。

定向入口显式接受Root/Out/ParserDirectory/HarmonyDirectory/GameAssembly；Out为新TEMP直接子目录。WorldLoot负控仅改独占AST投影，不写活跃候选；Spice完整源码与其余实际方法/shape/reset投影保留。当前ReleasePeerOrigin的Superhot字段仅补最小边界假体，不模拟另一机制；不删旧断言。失败输出真实SUMMARY及编译/运行退出码，负控仍返回FAILED/exit1；只有compile0且对应行为断言红才可作负控证据。生成源码/四CLR依赖/EXE按原所有权、reparse和活跃消费者检查自清，只保轻量日志/结果；不新增测试SHA身份门，产品生成快照内容SHA保留。

当前进度：已勾 **2/3（本轮 +0）**。实际独立执行七项各一次：full451源码/63资源/18引用、compiler0/0错误/102警告；Spice compile0/test0、239/0；删中签早退与删池过滤各compile0/test1、40/1与44/1，具名FAIL正确，负控保持FAILED而非产品PASS；opcode194值可达、unreachable0、policy reasons0（unclassified1/92delta保留），删真实分发负控unreachable1/exit1/caught；版本10与角标42/0，wire255/compat258/0.258.0。完整编译sourceHead=a135、toolHead=838，不借旧181结果。

共享/个人计数、生成冻结与两条重掷规则的限定源码已独立确认；七项JSON、三份CLR完整test.log与opcode/版本/角标日志另行独立核验。63资源具体PNG类型与真实清理库存只保执行方来源；断言数量不代语义或实机。测试移植已另作窄核：原Check及完整Run断言未变、完整Spice直接编译、负控只改内存投影、全表清理预检成立；补齐精确diff后的11call/6source结论不改写首次unverifiable。结果在 `TEMP/etgm-triage-20261110/spice529-r1`、`TEMP/etgm529-clr-integration-r1-{none,no-loot,no-pool}` 与 `TEMP/etgm-spice529-build-r1`；仅保轻量日志/JSON、活跃DLL，生成源码/四依赖/EXE自清，实际盘点来自checker。清理预检已补全表leaf归属/类型与自身PID排除，未做故障注入。

wf-checker角色强制旧哈希回执导致仅预检、七项0执行BLOCKED保留；本轮实际由独立通用执行代理按固定脚本完成，无权限拒绝绕过或代理配置修改。R1概率、原生Harmony/生命周期、真实运输/持久化仍未验，不补勾；未用WINDOW，N/T不适用，未实机、部署或发行。旧失败与BLOCKED_CLEANUP不重试；按用户源码合入后关票口径交付，不把关闭当全量验收。

## 原候选与历史证据（以下保留原口径）

2026-11-06，refs #529 / #6 / #10 / #14 / #521。基线 `cb449b38`，独立 `fix/529-team-spice`，实际产品 `d904cfb4` 已推 [PR531](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/531)，open/base main/unmerged。11源码路径142增4删，新模块113行；不是只有方案。协议181/0.181.0/0xEB只是候选，正式下载151未变，不合并、不实机、不部署、不推main。

## 大白话与裁定

香料吃多了会改变本人属性，还会让以后掉落更容易抽到香料。原版只加本地两个人的使用次数，网络四个人不在这张表里；Mod又给客机重掷装备，世界抽到了香料后可能被换走，没抽到时又可能平权重掷出香料。

采用 **A共享污染、个人属性**：当前连接队伍真实使用次数合计，世界按原权重抽一次；世界已抽中香料，各人的个人份均保香料，不再重掷；未中签的普通同类装备重掷池排除香料，不额外投第二次污染骰。本人实际使用/消耗/属性阶段仍跑原程序，绝不把团队次数写回本人 `spiceCount`。

原世界质量筛选还有“指定player本人吃过Spice就跨quality合格”。本票**主动改为团队污染资格**，否则主机是否吃过仍决定共同抽签；并非宣称原版个人门已经如此。选B各人独立污染须重建各席原加权/质量/前置上下文且改slot0/同kind合同，明显更大；选D禁用删除核心玩法，均不采用。

## 经济/掉落族矩阵（6项）

| 机制 | 事实锚点 | 当前处置 |
| --- | --- | --- |
| Spice污染/个人份 | GenericLootTable:58；WorldLoot:46/:103 | 本票A真实PR531 |
| 共享收入/个人支出 | ShopItemController.Interact；现役Currency收入账 | #10已有，不重做 |
| Bello警告/双价/敌对 | BaseShopController；PR443 | #442已有候选 |
| 香烟Coolness共同奖励 | SpawnObjectPlayerItem:61；RoomHandler:1635 | #520/PR523另会话，不抢 |
| BankBag普通币翻倍 | AIActor:2636/:2676 | #524原归属阻断，不用卡片ID猜持有 |
| Magnificence共享下降 | Magnificence:180/:334 | 现役已适配，不新票 |

开场421全状态票/52开放PR/3里程碑完整分页；交付时PR530新增。Boo四人视线最初候选被既有PR461的ChallengeConsumers:194/Rooms:449反驳，#488已有覆盖，不重开。#457/#458过去只有文档的PR461/462已补实际源码；本轮仅回核，不重做其已完成测试。

## 原生事实与wiki差异

- wiki [Spice](https://enterthegungeon.wiki.gg/wiki/Spice?action=raw) Reader200仅作覆盖索引。`decompiled/SpiceItem.cs:21/:36/:67/:68`按本人0/1/2/>2选各段，先Recalculate再次数自增；postfix不能只观测recalc时的旧count。
- `GenericLootTable.cs:63/:66/:105`原两人和→0/.1/.3/.5/.8，再追加 `weight=原GetTotalWeight×该系数`，不是固定10/30/50/80%掉率。简单单表概率为r/(1+r)，实际还受原质量/排除/前置/嵌套表影响，不改原权重或随机算法。子表`:95`不传allowSpice取默认true，父false不关闭子表，保原行为。
- `LootData.cs:149`和`RewardManager.cs:673`原本人跨质量门，后者还尊重ignorePlayerTraits；本票仅换计数输入，不换前置/排除/种子/去重/协同原程序。`UINotificationController.cs:415/:418`引述用原两人和，本票团队档保原min3描述。
- 独立只读Cecil与UnityPy：GlobalItemIds.Spice是static int276非const；824项数据库276指实际SpiceItem，A/一次可堆叠主动、正常BLUEPRINTMETA_SPICE前置。实际四段modifier由原资源提供，未编辑/复制资产或重写原数值。
- `PlayerController.cs:283`count为NonSerialized；MidGamePlayerData没有count但保存ownerless修正。原生保存重载计数归零、属性保留是**原版既有bug**，本票明确不修、不加新保存框架，不宣称检查点/Clone的次数续存已验。

## 实际最小接线

- `src/EtgMultiplayerSpice.cs:18/:32/:46/:63`安装四方法六个count读点（2+1+1+2），secondary第二读返回0防双计；DoEffect postfix读取自增后的本人count。普通联网世界使用当前主机/客机真实使用阶段，幽灵仍保已吃贡献。
- `Spice.cs:69/:86/:104`最小12字节0xEB：slot、byte0..4阶段、revision181、sequence。客户端报本人阶段；主机按已通过现役归属/恢复门的Peer接收，不信自称slot，按当前连接集合合计；0.5秒状态重送用于正常丢包/晚加入。网络shape在Mod:6620一次校验，内部只流转typed阶段，不加库存/trait/事件框架。
- `WorldLoot.cs:52/:126`中签Spice早退、普通重掷池排除Spice；同kind/原质量抽档/去重/缓存/slot0保原其余合同不动。该选择不保证各客机独立解锁池，仍沿现役主机库。
- `LayoutBarrier.cs:301`主机开窗前固定污染阶段；`GenerationAuthority.cs:164/:377`复用当前快照 `P:Spice`，客户端在原布局边界单次解析byte0..4。仅generationAssemblyOpen读取冻值，FloorReached退出后恢复current世界状态。BaseShopController:977/:1074/:1093的真实库存加权在FloorReached前，避免客机半秒镜像与主机已经前进时的生成输入不一致。
- 原通道作用域/收发/安装/tick/清理接在Mod/World/Pickups/Protocol/Policy；Peer只添stage+sequence，ReleasePeerOrigin清贡献，ResetCombatSession清新局状态。正常下一层不把count改写成团队值，不创建远端PlayerController。
- 初定180/E9期间另会话PR530占180/E9/EA；提交前重新核后迁**181/EB**，不合并其代码、不复用同版不同合同。初版Plan/编译/CLR不冒作最终181证据。

## 真实验证

- 最终产品 `d904cfb4`：唯一PR417工具/c9be5d38 PlanOnly/full，390源码/63PNG/18引用，0错73既有警告、exit0、编译子进程EXITED/drained。未RetainCandidate，scratch/DLL工具自清。最终 `TEMP/etgm529-p181-plan-d35ff54b0f7f414382897c23932e2a8c/result.json`、`TEMP/etgm529-p181-build-6c4b74cd093d43f298ff4425492195a9/result.json`。
- 定向runner真实Harmony只装到fake引擎类型；完整Spice模块、WorldLoot四实际方法、ReleasePeerOrigin、实际shape/reset语句、GenerationAuthority六方法的源码投影，**239/0**。原游戏程序集仅Cecil只读六IL点，未装配/执行游戏方法。布局validator/传输/ready/原DoEffect属性是假体，不是权重概率/Steam/Unity/真实存档验收。
- 主代理最终 `TEMP/etgm529-clr-93e0ac3cc3564b8e9b97da672ec7a25a`；独立执行 `TEMP/etgm529-clr-49779dce14ea4133a27e732ec007ddfd`，compile/test/entry0、revision181、error=null。两者结果已回读，generated/4CLR依赖/EXE已自清，只保result/compile.log/test.log。
- 两个独立缺规则负控均compile0/test1：删Spice早退在slot1原样份断言红（`TEMP/etgm529-clr-e02e7d61659b490ab94ade67847e2f93`）；删pool过滤在普通重掷无二次Spice断言红（`TEMP/etgm529-clr-f17d3c9073a244bcb1e4256cd44bb51b`）。不是将编译缺符号当行为红例。
- 最终opcode/Policy/selftest主代理和独立执行均exit0：193声明/170值全可达、169策略行0原因；删除真实Goop分发变异使unreachable1，Policy变异4原因，sourceCopies0/filesystemMutations0。checker只补实际181/EB与现役D6策略清单、ParserDirectory参数引用共享已有Roslyn；初次D6/EB清单未更新FAIL保留，未改产品通道来迁就检查。
- 测试入口初稿PS换行parse失败、Cecil过滤表达式换行失败、第一次CLR缺System.Core编译失败如实保留；均非产品行为红例。一次手工AST执行未装全pattern失败、另一次scriptblock无PSScriptRoot失败均未作验收；最终直接runner有ParserDirectory参数，不绕旧哈希入口。
- 独立STATIC最初误把世界首抽Spice与第二次uniform重掷混淆，已由原审者明确撤回。确认六读点/原数值、生成P:Spice、主客同快照窗、WorldLoot两规则和181/EB接线；不据误报删核心或加防护。原native/Harmony装载/异常中断/续档等未验，诊断keys少计新键不影响发送，未夹带修正。

## 验收与边界

当前进度：已勾 **2/3（本轮 +2）**。S1独立STATIC确认六读点、共享/个人重掷、正常换层不清累计、连接释放/同Peer重连和新epoch清理；S2最终合法Plan/full、独立239/0和opcode自检及两负控成立；R1不执行，运输/概率/原生/持久化仍未验。PR保持open/unmerged；不启停游戏/Steam、不执行Unity/Wwise/游戏方法体、不部署、不写存档/资源/配置/正式插件、不改AGENTS/README规则、不推main。未用WINDOW，N/T及采样间隔不适用；整体Goal继续active。

## 清理

所有CLR runner与PR417编译scratch/DLL已自清。最终独立CLR、两负控、最终181 Plan/full、首编译失败及当前PR源保留。终末11个本轮中间结果在独立只读命令已核绝对TEMP范围、祖先/子项无重解析、同用户所有者、无活跃消费者和真实终态；随后删除命令在CreateProcess前被策略拒绝，其自身复核与Remove-Item均未执行，记 **BLOCKED_CLEANUP**，不重试/换shell/搬移绕过：

`TEMP/etgm529-plan-be3756ee40ad40dfb7b2d8e66ddf9108`、`etgm529-build-844b5908c9bd4623b30aeb6c598ff8e5`、`etgm529-final-plan-565c64474cf14e70afb8ec18fe86fea4`、`etgm529-final-build-741bbc19d9b04ddb87ecc1482904cdcc`、`etgm529-clr-9ab45cbc7a8843e293d899eb066da608`、`etgm529-clr-11aa4c851d6b464fa3102f692904ea85`、`etgm529-clr-b72bf57455bb473a966ddf486f7d9145`、`etgm529-clr-b2bfe42f369c477d8674749ae7a6eb78`、`etgm529-clr-a7fd58739e514ab8a7938e5110ef1d0e`、`etgm529-clr-e9e1d428e9154b64ac44c567b7ac0684`、`etgm529-clr-93e0ac3cc3564b8e9b97da672ec7a25a`。它们非必要输入，不因曾绿/失败永久保整套；本轮只有轻量记录残留，原生/完整功能判定不降低。旧#521/#517/#510等拒绝不碰，local/游戏资源/他人工作树不动，不统计哈希或回收量。
