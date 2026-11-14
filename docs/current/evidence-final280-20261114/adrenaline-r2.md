# Adrenaline翻滚查房修补

候选`ef79c3d4`对`95f9243c`仅两个文件：Adrenaline源及其CLR替身。正常pose存在`remotePlayers[连接assignedSlot]`，连接记录只用于originBinding；修后查实际pose房，计数仍按连接binding，不新增协议或状态。首次没有pose正常返回。原generation、房切、换代与重连控制保持；替身不再把连接伪装成位置对象。

独立源码核为limited fixed-source CONFIRMED。命令执行由另一代理承担，各一次：

| 输入 | 编译 | 执行 | 真结果 |
|---|---:|---:|---|
| ef源及修正替身 | 0 | 0 | 94/0，原92控制+2归属检查 |
| 仅Adrenaline源取95，其余fixture/wire/identity同ef | 0 | 1 | 12/1，累计序数恢复lost attempts具名FAIL；正常summary/返回，后82项未跑 |

独立raw核亲读两JSON及完整test.stdout：green94个PASS、单summary94/0；base前11PASS、第12FAIL、单summary12/1。JSON记录无timeout及上述compile/test出口；compile.stderr空等只采用执行者来源，不冒亲读原文。未运行原生、真实transport或游戏writer；r1错误模型92/0保留不改写。

输入/argv/完整输出已轻量归档于本目录adrenaline-r2/{green,base}。读者结束后TEMP生成源与EXE已核路径、重解析、同用户所有权及消费者精确退役；未复跑清理后检查。当前完整构建仍95来源，后续组合产品编译另记。

#458维持2/3（本轮+0），源码已由原PR707合mainb6b1e24c并按授权行政关票；实机/Steam/存档未验，未用WINDOW。
