# #450 伤害上下文整合

## 候选与范围

2026-11-11，基线PR739 `2495c5cc`，正常merge原PR451；受检产品/测试提交 `32397c94`，协议243/插件0.243.0。原票2/4，本轮+0。当前按用户口径合入后关闭功能Issue，源码合入不代实机验收。

`MajorDamagePrefix`保留damage、方向、enemy/explosion/force；既有40B/0x7D中仅major使用byte27三标志及32/36方向，接收边界一次校验后按原参数调用主机原生ApplyDamage。保原100000上限、直Break已有force请求路线、主机伤害和客户端HP重放；不把直Break请求说成任意原生Break的完全等价。普通非force秘密墙的1HP规则留给原生，不再由传输一律强开。

主线CursePot先分流、Fireplace/Kickable及事务队列/ACK不变。旧major切片增加真实CursePot kind常量抽取与会抛出的未测接口，不复制诅咒罐实现或返回假成功。探针一处字符串反射构包调用补足新增四个可选实参；静态调用可省略，MethodInfo.Invoke不能自动补齐。公共反射helper未改。

## 本轮实际检查

独立执行固定`check_450.ps1`各一次，候选前后相同、无未提交输入、8入口exit0且无超时。

| 检查 | 结果与限制 |
| --- | --- |
| 全产品 | 433源/63PNG/18引用，compile0、0错误/73警告；未启动游戏 |
| major候选 | compile0/test0，137检查0失败 |
| 同夹具现代基线2495c5cc | compile0/test1，137检查45普通FAIL；ExpectRegression使入口exit0，不代表基线通过 |
| CursePot回归 | compile0/test0，75检查0失败 |
| Probe | 144源/19引用，compile0、0错误/161警告；引用本轮DLL，只编译未运行 |
| 角标 | 42检查0失败、5接线检查，版本0.243.0；非像素验收 |

独立产品静态、major模型/原日志核验及探针调用参数核验分开完成，未形成需修具体缺陷。45红包括方向16、三位标志14、业务/连续调用12、非法major字段3，含同一缺参机制的级联，不是45个独立缺陷。两个compile.log为空但文件存在且compile0；test.log均有完整137项汇总，不是异常或未执行。

源绑定真实7方法/2类/20常量及完整TransactionLedger；原生Major规则、对象查找、dispatch/drain、ACK为明示模型。Capture直接反射调用，未安装真实Harmony；Probe编译也不证明role-B分支执行。实际网络、秘密墙碰撞/裂纹/房图及主机→客机碎片方向仍未验。

## 证据与清理

精确命令/时间/exit/原logs：`%TEMP%/etgm-triage-20261110/checks-450-r1/`。full/probe各180秒（内部编译150秒），其余120秒。major结果/原compile与test日志在`%TEMP%/etgm-450-{candidate,baseline}-20261111-r1/`；full/probe/badge同前缀；CursePot结果在`%TEMP%/8737e410-d1d3-4b98-bd46-450202611111/`。

入口已删生成源/EXE/编译scratch；本轮收尾核路径、owner、重解析点、消费者后没有剩余需删副本。保原日志/result与当前full DLL，旧local/保护拒绝范围不碰。此前495/442接受DLL已由PR739基线替代而退役，保历史轻量记录；#457 PARTIAL候选不动。

**当前进度：已勾 2/4（本轮 +0）**。R1/R2实机未验，旧勾选/失败/缺证不改写。未部署发行，未用WINDOW，N/T不适用；后续#436首领结算、#440用时逐项整合。
