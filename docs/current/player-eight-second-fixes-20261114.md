# #920 / #921 / #922 / #923 / #926 第二批反馈窄修

2026-11-14。分别提交`67f6a974/88d2a760/9462905a/38830b65/5f438de9`，正常融合已接受main `31d83a2c`及文档后继后，候选 **wire255 / compat276 / 0.276.0**。与合并会话协调次序，未重复占275或覆盖他人产品；正式v0.271.0仍原样，未部署/发行/实机。

## 实现与实际检查

| 子票 | 窄修 | 已执行结果 |
|---|---|---|
| #921 币终态 | remove现有字节传Collected/Expired，Gone新outcome6/7保真实终态；无保留记录不造权威Expired；安装失败按原恢复路径失效ready并重试 | 既有真实handler/domain组合r1 114/0，独核发现请求节流后的持续恢复缺口并补；r2 **116/0**。实际HostRemove→ClientRemove→TryPrepareBaseline、无recordGone+冷却后实际Tick重试；钱包/运输仍stub |
| #922 图标 | row与signature保实际展示collection/spriteId，单张自有缓存不借同ID其他枪；隐藏/换图/结束释放RT；fallback UV取vMin，旋转fallback用原缺图槽 | 实际signature/cache/draw/fallback方法与row赋值片段C#5切片通过，compiler0。renderer/GUI为stub，隐藏接线文本核；不是像素验收 |
| #923 开场 | 本体与已有映射子件不再生成0x70 clone，metadata保；Dummy128/shadow64分离；Gull/Meduzi通道与Gull缺专用素材的旧fallback保 | 五实际纯函数+源码位检查 **48/0**；独核确认root/映射child引用与龙族入口。Gull潜在phase拒收反例通过保旧fallback消除；未测native多通道render |
| #920 敌弹 | 0x30负漂移照#829写历史，正异常/序号门保；未知可靠remove也入现有退休账，旧snapshot不补可伤害活弹 | 实际decoder/tick/writer/remove **29/0**，compiler/test0；新增真实发车50→500ms/60Hz表现钟、unknown先终点、live/pending/prepared终点对照。原生创建/效果/physics仍stub |
| #926 音乐缓存 | 原生调用正常返回才写applied，finally只归还applying；失败下一个主机同态帧可试，成功仍幂等 | 实际Tick四调用模式失败→次帧成功→幂等及loading保pending **5/0**，compiler0；不是Wwise真实发声 |

完整冻结276组合实际编译 **467源/63PNG/18引用，compiler0、100警告**；现役私有构建工具compiler EXITED/drained、scratch清除，无DLL正式替换。版本角标 **42/0**，显示接线/compat276成立，视觉未验。原r1完整467源已过但那时Gone持续恢复尚未补，不当最终候选编译；最终276另编译完成。所有命令PS7禁profile，Python隔离；每待推commit安全检查、明确路径提交、正常分支push与远端tip回读。

独立核职责分开：金币实际diff核发现一处恢复接线并修后读r2原文确认；图标/音乐实际patch核无新增确定错误；开场核未采用新增未知dummy fail-closed，保既有能力及partial；敌弹核读取真实29/0原文，未见新具体缺陷。静态核不冒独立重跑或实机。

## 保留边界

- #921未执行完整换层清理/分片运输/Ready/原生钱包，新增baseline组合cut=0；无recordGone不能制造终态，迟到spawn仍需已有baseline/cut收敛。旧#710 r30失败**未唯一归因**。旧order/namespace夹具remove字节更新为原语义Expired，但旧hash runner未运行，不声称那些整套通过。
- #922正常RT释放成立；既有Camera.Render异常后target未解绑/销毁仍是未修独立异常路径，本轮不声称无泄漏。原生renderer/图集像素、trim效果、现场为何错图未测；旋转fallback明确缺图，不伪造正确图。
- #923其余真正独立dummy沿旧FindReplica资源查询，帧号容量兜底的collection歧义仍 **partial**；不把未知对象藏掉造通过。实机各Boss开场/多通道唯一可见未验。
- #920已结束短命弹不再补危险首显，是明确取舍；纯终点效果沿旧路径。枪龙NegativeSpace2合法中心弹/75ms显示相位分判，未比本次同id双端安全圈位置。旧#65 PASS不改写、不扩大。
- #926只修确定失败缓存；**#924枪龙BGM消失仍UNVERIFIABLE**，缺实际事件/停曲来源/听觉证据，不盲目周期Stop/重播。#413其他隐身reason状态层缺口留原B1，不夹带碰撞修复。

#920 **0/3**，#921/#922/#923/#926各 **0/2**（本轮均+0）；原玩家实机条件未勾。[PR927](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/927)已提交并冻结，正文与各票结论已回写。已正常纳入最终共享280并经原PR707合mainb6b1e24c；相应当前机制/组合编译和限定独核完成，分轮失败保，不把276来源冒作280结果。五实现子票已行政关闭，源码合入、实机未验，保partial/缺证，#924及总#916仍open。未用WINDOW，不倒填N/T；未跑游戏、Steam、四端、正常流程或像素验收。

## 最小证据与清理

- `%TEMP%/etgm921-coin-r2-20261114/{result.json,result.log}`：116/0及既有meta/终态受控场景；r1保原114结果不伪改。
- `%TEMP%/etgm922-icon-r1-20261114/`：切片运行原文见本轮命令记录；可再生C#/EXE退役，不能把生成物当必要产品输入。
- `build/issue920-motion-r1/{result.json,test.log,spans.json}`：29/0，现役入口已删除其generated C#/EXE。
- `%TEMP%/etgm923-intro-r1-20261114/{result.json,stdout.txt}`、`etgm926-music-r1-20261114/{result.json,stdout.txt}`。
- `%TEMP%/etgm276-final-build-20261114/result.json`，`build/issue916-badge276/result.json`；构建/角标入口自清。

来源会话已实际退役本轮917-input、918-919-behavior、922-icon、923-intro、926-music五目录的可再生C#/EXE，核绝对路径/全部祖先无重解析、同用户所有权及零活跃消费者后执行；保result/stdout，图标原文仅其命令记录。coin、private build、motion、badge入口自清。未复跑清理后的检查，不统计回收量。五个编辑worktree清理BLOCKED：来源会话对sibling工作树状态检查被拒，未改道或删除，本会话不代绕该拒绝；不触local、正式插件、资源、存档或.codegraph。最终280生成物与结果另由主控按实际收尾。
