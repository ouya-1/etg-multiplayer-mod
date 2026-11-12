# 金币与拾取审查

## 当前候选与范围

2026-11-13，accepted main `2290e8bd` 正常融合原 PR753 `53faedc1`。受检W正常merge commit `9e0a80fc`；C应用并normalmerge为 `7842772e`，保原祖先及最新Pickup/Currency、Goop/env、S4/S5、魔眼、援军，wire255/compat266/0.266.0不变。已PR893实际合入main `3837882d`，并关闭功能#751/重复PR753，API正文/state回读完成。当前进度：已勾 **3/3（本轮+1）**，原第2离线句逐分句限定核验通过；第1/3原静态/构建勾选保，不补实机验收。

本轮仅#751暂阻币入口，不重做全币域，不改#239旧验收、不混#710跨层钱包或其它会话。主检出三WIP保持。未实机、部署、发行或WINDOW。

## 修复与机制解释更正

保 `FilterEquipmentPickup` 暂阻金币归还原生 `m_hasBeenPickedUp`。本机actual Harmony2.9.0.0首轮证明只清锁不足：recovery/checkpoint各“不入claim”“不改hold”“重复暂阻可重试”失败。旧“false跳后续币prefix导致锁死”解释已退役，不作为当前库/玩家现场事实，冻结旧历史不改。

`CurrencyPickupPrefix`按普通HarmonyX参数接 `bool __runOriginal`，函数首行在此前prefix拒原时返回false；direct fixture传true模拟正常调用。没有内部Recovery/Checkpoint重复门、排序、库替换、距离、收益、NPC、协议/版本改动，既有PreventPickup事务持有不变。仅当前双prefix/fixture闭包成立，不保证所有其它patch组合或真实安装顺序，不将玩家绕飞全部归因于此。

官网语义由main此前Context7 `/bepinex/harmonyx` 提供，非verifier独立核installedIL：[Prefix changes](https://github.com/bepinex/harmonyx/wiki/Prefix-changes)、[Differences](https://github.com/bepinex/harmonyx/wiki/Difference-between-Harmony-and-HarmonyX)、[Parameters](https://github.com/bepinex/harmonyx/wiki/Patch-parameters)。

## 实际检查与旧失败

| 范围 | 结果 |
|---|---|
| 原PR旧基线 | full439/0错误73warn、claim58/0，仅历史 |
| 原入口三compileFAIL | 缺System.Core、缺System、uint/int键；均未运行断言，旧失败保 |
| 当前actual r1 | full464/63/18/compiler0/0diag100汇总warn；入口compile0/runouter1、18/6FAIL；后old/claim/badge NOTRUN |
| 窄修actual r2 | full464/63/18/compilerouter0/0diag100warn；真实Harmony双prefix当前compile/runouter0、18/0 |
| 实际历史6db9同fixture负控 | compile0/runouter1、18/6，每暂阻claim/income、hold、重复暂阻三项FAIL；非旧产品通过/非最新main修前/非旧预计8锁存FAIL |
| r2普通claim | COIN-RECOVERY101/0、outer0，Mutations NOTRUN，不抽prefix不代direct |
| r2badge | compile/test/outer0、42/0+wiring5、0.266.0 |
| 应用后C | full464/63/18/compilerouter0/0diag100warn及badge42/0+wiring5/266另执行一次；src/tests/tools对W受检commit空diff仅main来源 |
| direct完整回归 | 原 `tools/sync_implementation.ps1 -CoinPickup` 只支持local初始化/Identity SHA256，BLOCKED/NOTRUN；不造before.json/免门runner绕过 |

原18assert及两真实Harmony patch注册调用未改。两次blocked claims0/hold不变，再解除同一coin claims1/nativecredit0，共同非恒真支持重新认领；不是只看最终累计值。独立Opus确认第2句每个原离线分句，不追加实机/全部顺序/direct条件。

[暂存r1](evidence-coin751-current-20261113/staged-r1/result.json)、[r2](evidence-coin751-current-20261113/staged-r2/result.json)、[应用后](evidence-coin751-current-20261113/current-r1/result.json)及各raw/execution/verification保真实命令/原文/退出码/限制。源码限定confirmed和原文一致性分开；Git/应用/来源仅main实际核，不冒Opus执行命令或wf-checker。现役checker哈希条款冲突BLOCKED，actual执行者为main非编辑者。

## 未验与清理

实际源抽取四产品方法/原生OnPreCollision；Harmony patch的是fixture假native靶。Unity/maps/terminal/clock/钱包/transport/NPC为stub，full仅读游戏程序集作引用。安装库精确IL、真实hook/钱包/网络/Steam/玩家现场/存档/像素/全Session未验；100warnings仅builder汇总，未逐条审。

本轮生成C#/EXE及五复制DLL退出后具名退役，full/claim/badge现役入口自清；literal归档后只清重复childlogs/cleanupnotes。必要historical input/current/rollback和最小证据保，不续local旧拒绝、不force删含trackedlocal的W，不碰正式插件/资源/存档配置/.codegraph或三WIP，不统计回收字节。行政合关不冒实机通过、不关闭父总表。接受后具名退役r1/r2两stagedDLL、旧GoopDLL及已完成historical negative两源；origin说明和Git原文保，下轮需从Git重生历史输入。保currentCoin与rollbackReinforcementDLL，旧回放不保证原样重现。
