# 金币 r2 源码限定核验

verify-coin751-r2-source（wf-verifier/Opus）独立只读，未执行Git/编译/测试；实际11 Read/Grep、6source含diff，另1Glob/1ToolSearch（Context7不可用），已结束，不扩大预算或重复调查。原任务12调查上限，额外两工具也如实记录，不能将工具数仅写11。

**confirmed：限W双prefix fixture闭包及提供补丁。** W为result.json:2–13的HEAD2290e8bd/MERGE53faedc1/七路径，补丁主控T/coin751-staged-r2.diff，Git/冻结仅main来源。

- Currency645–647接bool __runOriginal，最前false返回，尚未访问插件/claim/grant；Pickups501–529暂阻归还latch后拒绝；Currency765–770 Reset不写PreventPickup。
- CoinPickupEntryTests110–133/153–159分别核两次blocked claims0/hold不变，再解除同一coin claims1；真实Harmony两次Patch，runner36–58抽实际前缀/filter/reset及原生OnPreCollision。actual当前18/0、历史6db9同fixture compile0/run1/18-6的原文见raw42–74。解除后认领不是单取最终累计值。
- RecoveryCoinPickupTests41–44 direct传true只模拟正常入口，静态语法/意图已核，不经历前置拒绝链；旧完整direct入口仍BLOCKED/NOTRUN，不用claim101替代。
- 提供补丁没有新增Recovery重复门/排序/协议/收益修改；真实Begin779–829未改，fixture Begin仍stub，不外推真实结算。

原第2句逐分句 **confirmed，足以支持本票离线补勾**：真实Harmony双前缀、提取原生碰撞、两暂阻后同币重新认领、实际历史修前负控检出。只检出每种阻塞claim/income、hold、重复暂阻三项，共六；不是原预计八项锁存FAIL、不是最新main修前，也不是实机/所有prefix顺序/direct回归验收。不另加原票之外条件。

**refuted叙述**：原diff26“false后Harmony跳过金币prefix导致锁存”不符合本机旧负控：latch归还及解除后认领PASS，失败是暂阻已入claim/hold。后继C专题将明示旧解释退役，不改旧冻结历史，不扩全域产品finding。

**unverifiable**：本机安装IL、真实游戏hook顺序/调用次数、其它patch组合、钱包/transport/Unity/Steam/全Session；原direct完整回归受旧local/SHA入口阻挡。官网文档来自main此前Context7，不冒本核独立查询。后应用C的Git匹配/执行不在本核，由main另检查；静态confirmed不是测试执行或全域正确性证明。
