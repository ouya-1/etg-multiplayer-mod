# 金币与拾取审查

## #2136 本地候选（2026-12-04，PARTIAL）

基线 `f7915040`，独立树 `C:\workbase\etgm-third-coins` / `fix/three-player-coins`。范围仅 Bug3：金币误入个人装备、`applyingPickupGrant`、明确拒绝对象重报和同层 512 宣告回执。未用 WINDOW，未开游戏、部署、推送或写 Gitea；本段不是原票验收更新。

- `FilterEquipmentPickup` 在保留售卖、恢复、checkpoint 和 NPC 门后把金币交给金币入口；`WorldConsumableCollisionPrefix` 也把普通币交给原碰撞流程，避免客机隐藏房先被装备门截断。装备仍个人分发，元货币碰撞门保持。
- 已授权 `applyingPickupGrant` 允许原生发放；`__runOriginal=false` 仍先拒绝。一般金币、钱包喷币不因此走本地加钱路径，钱包 owner 仍来自连接槽位。
- 明确拒绝先移出 `announcedCoins`，以独立 `HashSet<int> rejectedCoinObjects` 记对象，不占 pending、不参与重试或恢复等待。普通拒绝币设 `PreventPickup=true` 并销毁本地对象；同帧后续碰撞/观察/扫地查询常数时间命中标记，不扫 pending 全表、不重新编号、不加钱。元货币沿用独立原生拾取，仍记标记避免再宣告。标记在 `WorldCoinReset`（含会话重置）和 `ClearWorldCoins`（换层）清空；不改变活跃命名空间切换的既有决定。
- **512 限制保留，整票未完成。** 主机按 `(participant, incarnation, token)` 保存同层首个接受/拒绝及原始字段。传输允许乱序，token/source 增长不证明更早号已处理；terminal cut 只证明币实体可收口，不证明宣告端收到 adopt；币 namespace 重装后未决宣告仍可用新 namespace 重发。现 wire 没有宣告决定的持久确认和连续已确认范围，因此 FIFO、按最大 token 丢弃或按 terminal 清理都会二次铸币或吞合法乱序。要移除上限仍需证明可回收的宣告区间及重试终止/断线重连边界，或另案选用同层完整历史存储策略。本轮不改 wire、不扩容量冒充解决。容量拒绝币撤除且不退款，钱包喷出时已扣的钱也不会凭拒绝补回；这是保留限制带来的未解决损失。

验收建议仍为 `当前进度：已勾 0/2（本轮 +0）`：离线入口/钱包机制已验，隐藏房、祭坛、金罐、双袋各原生来源联动未实机；第二项明确缺同层 >512 的接纳能力。不得据本地提交把整项勾选。

### 执行命令与结果

均在独立树以 `pwsh -NoProfile` 执行；`$game` 为实际游戏安装目录，`$env:TEMP` 下各 `etgm-2136-*` 目录仅本轮产物。详见本机保留的 run/result/compile 日志。

| 命令 | 结果与输出 |
|---|---|
| `./build_and_run.ps1 -BuildOnly -BuildGameRoot $game` | C#5 全量通过，`BUILD-OK NOT-DEPLOYED`；日志 `%TEMP%/etgm-2136-full-build-final.log`，候选 `build/EtgMultiplayerMod.dll` |
| `tests/test_coin_pickup_entry.ps1 -GameDirectory $game -OutputDirectory $env:TEMP/etgm-2136-entry-r3` | 39/39；实际 Harmony 2.9 三个前缀、抽取原生 OnPreCollision，Unity/钱包/传输为替身 |
| 同上加 `-SourceRevision f7915040`，输出 `etgm-2136-entry-base3` | 编译成功，39 项中 5 项失败，预期基线负控 |
| `tests/test_coin_announce_2136.ps1 -Mutations -OutputDirectory $env:TEMP/etgm-2136-announce-r6` | 32/32；7 个变异编译成功、各命中预期失败：忘拒绝、保留 pending、FIFO、忘拒绝回执、最大 token 截断、错 owner、忽略 namespace |
| `tests/test_coin_claim_recovery.ps1 -Mutations -OutputDirectory $env:TEMP/etgm-2136-claim-final` | 96/96，18 个原负控均检出；原钱包/距离/claim 规则未放宽 |
| `tests/test_personal_spilled_coin.ps1 -GameRoot $game -Product ./build/EtgMultiplayerMod.dll` | 42/42，三人原钱包归属及重发去重 |
| `tests/test_cross_session_coin_reset.ps1` | 11/11；`%TEMP%/etgm-2136-reset-r2.log` |
| `tests/test_meta_coin_personal_pickup.ps1 -OutputDirectory $env:TEMP/etgm-2136-meta-r2` | 12/12；独立元货币规则保持 |

首次私有 builder 漏掉动态 `Assembly-CSharp` 引用，5230 诊断后失败，保留 `%TEMP%/etgm-2136-build/result.json`；改用现役 BuildOnly 后通过，未改构建工具。新宣告夹具前两次缺 System.Core/WireSessionKey、一次变异换行锚点失败，均非产品通过；最终结果如表。跨会话/元货币旧夹具漏抽 `coinSpawnResendAfter`，此次补其真实字段后复验通过；旧失败不改写。历史 adoption 夹具同步拒绝终点断言，但旧哈希审查链未运行，不报历史整套通过。

清理 BLOCKED：自动审批审查以 `blocked by policy` 拒绝清理本轮 `%TEMP%/etgm-2136-*` 抽取 C#、EXE、复制 Harmony 依赖的命令，未改换入口执行。认领 runner 已自行清理的部分保持原结果；其余临时产物、最小日志/JSON和当前 `build/EtgMultiplayerMod.dll` 及编译参数保留供复核。未碰 `local/`、正式插件、资源、存档配置或 `.codegraph`。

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
