# 金币暂存候选 r2 实际执行

主控非编辑者执行；不是 wf-checker。现役 wf-checker 的哈希回执要求与仓库取消哈希规则冲突，未改配置或绕过。实际候选为 result.json 所列 W：HEAD2290e8bd、MERGE_HEAD53faedc1，七路径已暂存，r2 导出补丁见主控 `coin751-staged-r2.diff`。Git/来源绑定由主控核对，静态代理不执行 Git。

固定控制器 `check_coin751_staged.ps1 -CandidateRoot <result.candidate> -StagedPathsFile coin751-staged-r2-paths.json -ExpectedBase 2290e8bddcfea29879f15c6f639bd124348b9bb0 -ExpectedCompatibility 266 -Round r2`。实际子命令、绝对输入/输出、启动时间、超时和退出码逐条见 result.json；原文见 raw.json。P 为指定 PowerShell7，所有启动禁 profile/interactive。full 外层180000ms/编译150秒，其余每项120000ms，各执行一次，无超时。

| 项 | 实际结果 |
|---|---|
| 完整编译 | 464源/63 PNG/18引用，compiler/outer0，0 diagnostics、100汇总warning；未逐条审警告 |
| 当前双前缀入口 | compile/run/outer0，Harmony2.9.0.0，18/0 |
| 历史原6db9同夹具负控 | compile0、run/outer1，18/6；recovery/checkpoint各拒绝期间不认领、不改hold、重复暂阻可重试三项FAIL。有效指定负控，不是旧产品通过，也不是最新main修前对照 |
| claim普通回归 | outer0，COIN-RECOVERY101/0；Mutations未启用。此runner不抽取CurrencyPickupPrefix，不能替代改签名direct回归 |
| badge | compile/test/outer0，42/0+wiring5，0.266.0 |

r1实际入口18/6FAILED与旧三轮编译失败独立保留，不由r2洗绿。所有18原断言和两真实Harmony prefix注册调用未改。r2消除了r1六项失败；解除后同币认领由本次前置claims=0及解除后claims=1共同支持，不能单靠累计后值。

改签名 direct fixture `RecoveryCoinPickupTests.cs` 的原入口仅 `tools/sync_implementation.ps1 -CoinPickup`，该入口要求 local 初始化并调用 Identity/SHA256。按现行规则记该完整 direct 回归 BLOCKED/NOTRUN；未启旧 local、未伪造 before.json、未另造免门 runner 绕过。101项 claim 不抽取此prefix/direct fixture，未将其替代为通过；实际18项入口则确实抽取并调用新prefix。

原生OnPreCollision和产品四方法抽取，Harmony真实patch的是fixture假native目标。Unity实体、transport/wallet/NPC/clock/map为stub；非安装游戏hook、非Unity/Steam/像素或玩家现场复现。实际安装库精确IL、全Session及游戏副作用未验。未用WINDOW；未部署发行。

入口退出后主控具名清生成C#/exe和五复制DLL，cleanupError均null，各cleanup.json保留；full scratch、claim和badge由各现役入口自清。当前候选DLL/历史负控实际源码/日志与轻量原文仍保。未碰local、旧拒绝、正式资源、存档配置、.codegraph或主检出三WIP。
