# 大厅文本字节计数

更新：2026-11-12；关联 [#802](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/802)。当前进度：已勾 **3/3（本轮 +3）**，仅本票离线范围，待PR；未实机/部署/发行。

## 当前259组合

当前进度：已勾 **3/3（本轮 +0）**。原PR804/8caff正常merge到已接受PR803/main66a85185，冻结 `8b5b47e6`，只有Clean原size一行，保最新拾取闪光、Gate/F9与Spice；compat259/wire255不变。

独立三检查各一次：完整453源码/63资源/18引用、compiler0/0错误/102警告，source/toolHead均8b5；真类current/固定old6ca文本44具名220/0、65536UTF16×六预算393216对照/1966080sweepchecks/总1966300/0、首差none；directory真源码切片52/0、compile/test0。五项检查存在重叠，不当同数量独立功能判据。限定静态已独立核单行与真实旧类、API oracle/AST提取；实际三JSON/47行文本原日志与directory PASS/52汇总已另行独立核，不造52项逐项记录；旧1187不当本组合通过。

新输出 `TEMP/etgm-triage-20261110/integrated-802-r1`、`TEMP/etgm-integrated-802-build-r1`、`TEMP/etgm-integrated-802-directory-r1` 与整合树 `build/integrated-802-text-r1`；onlylight/currentDLL保，runner已退役source/EXE/privatecompile。实际owner/reparse/consumer盘点只保持checker执行来源。文档后续更新与src/tests/tools/构建输入空diff复用，不冒新跑。未实机/接包/FPS/GC/WINDOW/部署，原清理拒绝保持，父表不因合入关闭。

## 原候选最小改动与检查（保留历史）

实际候选HEAD `1187bd92`、compat **258**/wire **255**，固定修前 `6ca081fe`。editor实际从最新1187隔离启动，本scope与old无差异，未复制main WIP。受检四staged364增1删，产品仅SteamDirectory.Clean的size一行改为 `c <= 0x7F ? 1 : c <= 0x7FF ? 2 : 3`；过滤已先跳control/surrogate/<>[]，预算break/Append/累加/Trim全保。不helper/cache/guard，不扩emoji/Unicode支持，不动版本/协议/调用方预算。

只移每个到达原size行的char[1]，也含最后预算不足未追加的字符；其它StringBuilder/字符串/编码数组仍在。字节预算原本正常，不报告越界bug或实测卡顿收益。

## 实际检查

- Roslyn AST Span提取current与固定old整个SteamRoomText；旧类只标识名改为Baseline，Clean body未手抄。
- 44具名mixed/control/markup/surrogate/Trim/null/negative/zero/UTF8边界例，explicit expected，220checks/0；全部65536 UTF16单元×预算[-1,0,1,2,3,24]，393216comparisons、1966080sweepchecks/0firstdiffnone。每input分别核candidate/old对expected、相互相等和两bytebudget，总1966300/0；sweeporacle真实EncodingAPI，不candidate公式。
- textcompile0/test0；现directory真源码片段52checks、compile0/test0、transportoffline。fixture来自candidate runner目录，原diagnostics里的Cleanstub不作本票证据。
- 完整451源码/63PNG/18引用、compiler0/0diag/102warning、tool/sourceHead1187；编译仅reference读游戏程序集，非游戏执行。
- 三组固定各一次，checker/main执行前后patch无diff，source/tests未变。独立实际patch/fixture/runner/原JSON及小raw核12Read，原三条验收限定confirmed；full原toolstdout另亲读来源，102warning全文已退役/未逐条审，不补造或追加永久留全日志条件。

## 证据与清理

[原执行/命令/限制](evidence-text802-20261112/execution.md)、[静态核](evidence-text802-20261112/static-verification.md)。text真实compile空文件保，raw47行/JSON完整；directory22个CS0649警告与完成stdout、full三行stdout均按真实checker transcript归档，不是新运行或期望文本。

runner临时source/exe/fullcompile正常清理；main归档后固定PS7核owner/reparse/全部leaf/CIM和依赖，退役text/目录两个重复run。TEMPfull仅resultJSON保轻量来源。旧796被拒三run未触，不换方式/搬移；local仅现prune限制不worktreeremove旁路。主WIP/正式插件/游戏/存档配置/.codegraph不触。

没有mutation/WINDOW/实机/Steam-LAN接包、Unicode用户显示、allocbytes/FPS或GC暂停测量。后续main变化须正常融合并核实际新组合，不能把本候选当全LAN或新HEAD通过。
