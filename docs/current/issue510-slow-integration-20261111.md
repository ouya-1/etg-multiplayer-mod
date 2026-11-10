# #510 径向减速整合

基线`d2cae9ed`，原PR511 `03b11e52`，实际受检候选`4c3e74f8`。产品自动合并，仅旧状态页冲突保main；协议236不变。原三native ProcessSlow factory的host-only postfix与现役remote HostRadialControl返回值共用Compose；原例程的in/hold/out、倍率、期限及yield不变。

actor自有Dictionary以原IEnumerator作来源键。每次先MoveNext，true才采它刚写的LocalTimeScale；false只撤本来源、不采其终点1。剩余来源取min，空集才1，Current原样转交。只组合已经实际运行的radial源，不补其它远端生产缺同步、外部写者或世界时钟。

## 实际检查

独立执行使用指定PowerShell 7、`-NoProfile -NonInteractive -WorkingDirectory C`。C=`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-integ-1110`，TEMP=`C:/Users/17559/AppData/Local/Temp`。clean `4c3e74f8`前后HEAD不变、暂存/工作树/未跟踪为空；各项一次、无超时。

| 命令（路径相对C） | timeout / 顶层exit | 实际结果 |
|---|---|---|
| `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory C/src -OutputDirectory TEMP/etgm-510-build-20261111-r1 -CompileTimeoutSeconds 120` | 180000ms / 0 | 425源/63资源/18引用，0错误73警告 |
| `tests/test_radial_slow_composition.ps1 -SourceDirectory C` | 120000ms / 0 | compile0/test0，44/0，公共35/0 |
| 同入口追加`-SourceRevision d2cae9ed26bcfb5647fb88db75cfc3ff617fde8e` | 120000ms / 1 | compile0/test1，35/8，保baseline FAIL |

current=`TEMP/etgm510-6da210a0665743679e02c76d28e79ce0`；baseline=`TEMP/etgm510-dca3e266e710441da8dd7afc4d021359`。baseline不是编译异常或任意非零：独立执行方完整读取八个具体行为失败（实值/期值）：

| failedName | 实值 / 期值 |
|---|---|
| bells-first-out-second-hold-order-0 | 0.0625 / 0 |
| bells-first-terminal-second-out-order-0 | 1 / 0.0625 |
| strength-min-order-0 | 0.8 / 0.2 |
| three-sources-min | 0.6 / 0.2 |
| first-withdraw-keeps-second | 0.6 / 0.4 |
| zero-does-not-release-live-source | 1 / 0 |
| outside-one-does-not-release-hold | 1 / 0 |
| outside-terminal-keeps-hold | 1 / 0 |

runner提取对应版本完整HostRadialControl；current编完整Composition，SourceRevision模式用原例程adapter。共同35检查和当前9项门/生命周期为假引擎CLR，不执行原生ProcessSlow或Harmony。负例符合预期，baseline文件仍记FAIL，不洗为PASS。

## 静态核验与交付

独立源审确认有限组合机制与具体非恒真测试。Composition正文因工具去重由主控实际Read后带行号转交，不冒称代理亲读。已读HostRadialControl、RadialSlowItem、RadialSlowInterface各true前写scale，符合包装器前提；第三InstantlyDamageAllProjectile本轮只核安装，原body未重审。真实三factory运行/Hook、径向生产及Unity调度保持未验；不为理论停协程或外部写者增加防护。

保持**当前进度：已勾 2/3（本轮 +0）**，合入后按用户要求关闭直接功能票。保[原专题](issue510-radial-slow-composition-20261106.md)和历史旧8项失败，R1不补勾。未实机、未用WINDOW，N/T不适用；未部署发行。

两模型generated.cs/EXE均由入口清理，consumer0、cleanupError/executionError=null；保原result及compile/test日志。主日志`C/build/issue510-{build,current,baseline}-r1.log`。当前完整候选暂留，local、旧拒绝目录、正式插件/资源/存档配置及他人WIP未动。
