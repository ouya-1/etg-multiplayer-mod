# 当前 Ark 源码核验

候选`566d9e68e4798eb65fb6e61ca7d779da4107d2d2`，基线PR823 `c414193c7f3b4ac0e4168b1dd43277a020aff100`。`verify-ark655-current-source`：**confirmed，仅约定源码控制流与测试结构**。报告已在原代理记录中完成，主控从该记录取回；未重启调查或重跑检查。

- `src/EtgMultiplayerFloors.cs:296–306`保原ArkInteractPrefix和InstallRecoveryChallengeHooks，303–304新增OnEnteredRange postfix；335–344为plugin/session门、END主客同文、非END仅client、Ark position+(0,2,0)/parent/5f。
- 主控导出的实际product diff 5–32只14行新增，无路线、结算、个人writer或协议改动。完整产品正确性不由此推出。
- `tests/ArkSettlementTests.cs:88–115`为13个原交互断言，121–153为9个提示断言；116–118真实Harmony只挂18–24的CLR Ark stand-in，不是原生Ark。
- `tests/test_ark_settlement.ps1:14–23`从候选目录复制Floors并切当前两个方法；35–40六个旧交互负控及59–69缺notice负控，53–54/68要求exit1和对应具名FAIL。
- `tests/ArkNoticeNativeIlTests.cs:22–77`共12项局部IL谓词；字符串、调用和常量计数不代完整CFG或原生运行。

共5次调查Read，4源码/脚本文件及1份diff。最初候选归因缺口按主控转述的checker前后clean、当前仅docs且src/tests未变说明补齐，原partial不改写为当时已完整；verifier未运行Git，也未直接审阅执行日志，执行证据另由独立核验负责。无本范围新增缺陷。真实五秒可见、输入、存档/Past、游戏原生Harmony仍未验；无WINDOW。
