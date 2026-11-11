# 源箱退休整合

2026-11-11，refs #474 / 原PR475。基线PR748 `458b5d9a`；产品组合`6e5ba254`，协议249 / 0.249.0；宝箱夹具修复`149fda98`只改两测试文件。按授权检查后合入并关闭功能票，**保2/4（本轮+0），R1/R2实机未验**。

## 范围

保真实源id、未取整位置/sourceFloor及owner/token；主机登记/源退休后答复，owner接纳后缓存。Carried不被迟到Open回退；0x9D按ordinal保实际放置floor，旧层只结缓存，不第二次生成。环境清理同时保Torch与Chest来源；major方向/标志、CursePot及普通开箱不覆盖。SpawnChest的void正常返回不是实例readback，未证合法资源缺失，不为理论情况加guard。

## 实际执行

| 候选/轮次 | 结果 | 判定边界 |
|---|---|---|
| 独立e14c7c2a | 全产品434源compile0，0错误73警告；五Chest均compile1/runtime未跑 | fake缺ChestIdentifier/枚举/SubAnimators，不是负控检出 |
| 独立f2d3e081 | 正101/0，负99/6、101/3、101/9、101/6；全部compile0、负runtime1 | 只补特殊箱接口；普通默认NONE，特殊Play抛未测异常 |
| 组合6e5ba254 r1 | 全产品442源/63PNG/18refs compile0、0错误73警告；五Chest仍compile1/runtime未跑 | 抽取当前Torch分流缺TorchWire/HandleTorchState，三CS0103 |
| 组合149fda98 r2 | 正101/0，负pending99/6、same-floor101/3、neighbor101/9、forget-placement101/6 | 全compile0，正runtime0、负runtime1，均正常CHEST_SOURCE终点 |

r2只让runner编完整真实TorchWire.cs、fixture加`HandleTorchState(TorchEvent)`抛未测端口，不复制Torch算法/改产品或断言。接口先经独立verify-596核验，execute-548再单跑五失败组；每组两旧warning，三CS0103消失。pending少2来自两种ACK顺序各从2条分支Check变1条，非异常截断，不算跳过项通过。

负控检出分别对应批准前pending存续、同层禁止放置、精确源不替近邻、保留已放置floor/ordinal不第二落点；失败数不是独立产品缺陷数。实际编译Carry/Source/Wire/Ledger及20个Environment切片，世界/transport/时钟/spawn/VFX仍是端口，四staticWiring只是文本检查，不是Harmony安装或原生0.8s退休验收。

组合r1同时得到Rainbow240/0及两有效负控212/38、61/24，API6test、徽标42/0；完整编译/API/badge由execute-715执行，models由execute-548执行。独立verify-534-product核共存及full/Rainbow/API有限证据；徽标wiring5/0.249.0内部result由主控和checker读，verifier仅读外部42/0日志。r2前限定Git diff证明src/tools/Rainbow/API输入未变，**这些检查复用r1，不称r2重新执行**。

旧169第二落点失败、170让位、旧V04结果和所有清理BLOCKED保留；本轮未运行旧含哈希V04/其它wrapper，不将历史48/0冒充复跑。

## 原始证据与清理

指定PS7、禁profile，外层600000ms；full180000ms/compile150s，模型每条120000ms。精确子argv/退出/原日志在`%TEMP%\etgm-triage-20261110`：`checks-474-r1/r2`、`integrated-474-534-744-build-r1/checks.json`、`integrated-474-534-models-r1/checks.json`、`integrated-474-models-r2/checks.json`；r2五result位于`%TEMP%\etgm474-integrated-{none,pending,same-floor,neighbor,forget-placement}-r2`，内含完整compiler/runtime输出。

r1五组无EXE、只清15个生成.cs；r2清每组3.cs+EXE共20个文件，均保result和wrapper日志。全编译保`%TEMP%\etgm-integrated-474-534-build-r1`当前DLL/result，scratch自清。PR748替代的六份中间DLL已退役、全部轻量证据保留，见TEMP `cleanup-748-intermediates.json`；旧二进制原样回放退役，需重建。local及旧拒绝范围不动，不统计回收量。未实机、部署、发行或WINDOW，N/T不适用。
