# 联机项目审查验证

2026-11-26，第十九轮，基线`49986576`，#1706 Goop传播/火退场恢复。独立组合`ac9ca14c`，compat376/plugin0.376.0、wire255；实际PR1708已合`137c1915`，整体目标仍未完成。子票离线2/3行政关、R1未勾，父#9 0/2开。不实机、不部署、不发行，未用WINDOW，N/T不适用。

主线产品、Carver隔离测试、Hubble隔离资源、Darwin独立静核、Ampere命令执行分开。前十八轮结果固定在[49986576验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/499865764adec236feba6105c28fd5824ad7e3d4/docs/current/evidence-project-review-20261125/verification.md)，旧失败、作废、接受结果保持。

## 当前证据

| 项目 | 已取得结果 | 限制 |
|---|---|---|
| 原生字段独核 | totalOnFireTime火冰共用；Outro已消费决定后续粒子分支 | 安装程序集Cecil只读38800方法体及反编译源码，不代Unity执行 |
| 冻结历史假设反证 | IsFrozen仅FreezeCell写true，历史1而未冻结不可达 | 撤新增历史wire字段，不用合成状态宣称真实再次冻结故障 |
| 排除不必要传输 | totalFrozenTime仅写无读；elecSemaphore为局部BFS访问标记 | 不把管理器/局部队列状态单独跨端传输，本轮不改其既有行为 |
| 资源独核 | 三包15Goop定义，8可燃阈值0.01–0.20s、Water可冻0.10s | 4脚本未解析，不代全包完备或真实接触/像素 |
| 最终组合全编译 | ac9ca14c，640源、0错48警、compiler0，scratch已清 | 含并行Boss/道具/测试修复；不代运行验收 |
| Hello与opcode | Hello30/0；opcode原始不可达0，删除分派/策略错误负控均捕获 | compat376源；静态可达性不代真实接包 |
| 独立专项正例 | 558/0；火冰门槛、Outro消费/新周期、full/light及恢复、坏字段、自燃/电化、2560不同run/64片 | 原生分支摘取执行；邻居存储、随机数和粒子计数为夹具；冻结外层循环未执行 |
| 三个定向负控 | 去累计值7失败，去Outro4失败，去RLE比较2失败 | 都编译0、测试1，相关行为失败才算有效；旧schema仅静态对照 |
| 相邻回归 | native-dirty47/0；S3实际67项2旧失败 | P301_install_withheld_on_dropped_cell、R1_claim_lifecycle不改通过；两次执行结果都保留 |

静核与命令执行独立完成。当前结果文件未携新增三负控开关值，运行命令/独占目录与相关失败日志可对应；之后仅补runner结果字段，不改行为或旧结果，不为元数据重复执行。Outro新周期用例证明host false快照覆盖接收端旧true，不扩称所有原生同格重加分支已验证。

## 语义纠正

独核最初把Outro视为仅视觉、不必同步。主线指出现役已同步源fireTimer，恢复false会重播已消费分支；保本地true又不能代表原生重新加Goop后的新燃烧周期。复核后明确按host快照传已消费标志，保持之后本地原生随机行为，不承诺随机相位同步。totalOnFireTime原生同时用于冰/火，不拆两个时间，保float以避免额外量化。初稿hasBeenFrozen故障推论未核IsFrozen可达性，主线发现原生仅写true，独立全IL确认；已据反证撤销新增历史字段和再冻故障口径，Issue/PR同步更正。

## 输出与清理

本轮输出仅在`C:/Users/admin/AppData/Local/Temp/`：

- `etgm-review19-20261126`：开场API，27开放/1014去重评论、3里程碑、0PR、8提交；#9完整17评论保。
- `etgm-goop-resource-r19/goop-resource-fields-20261126-162036-270515.json`：独立被动资源最小字段。
- `etgm-r19-goop26b-stage-build-55bdb37e56684a60b4a78dafb7b0aa8a/result.json`：timer/history阶段640源0错48警，scratch已清。
- `etgm-r19-final-combined-build-a7dad3e067144f85831319afa6df3b0b/result.json`：最终两字段及并行主线640源0错48警，scratch已清。
- `etgm-r19-hello376-85201-f923b91b1d254e97a4ce770576fd1444/result.json`、`etgm-r19-opcode-85201-7e5029048e5a462a8b56516953ed60ad/selftest.log`：兼容与分派回归。
- `etgm-r19-frozen-combined-build-db9ab92ebc4b497cb066c5b55eba735d/result.json`：ac9ca14c最终组合编译。
- `etgm-r19-final-merge-build-13afc1191c2f45d1b52794c629992788/result.json`：d8355dc4含并行变形修复，主线再核640源0错48警，scratch清理通过；不冒充独立重跑。
- `etgm-goop-electrified-r19-positive-118083a925c34029bc1163f811f4a3e3/result.json`：独立558/0。
- `etgm-goop-electrified-r19-drop-total-849cfdb1060e46a7a8193100a6421bbf`、`etgm-goop-electrified-r19-drop-outro-ed1f524cab8444e4a8fa73f73db35e79`、`etgm-goop-electrified-r19-ignore-rle-d3f44dfa08ae41ce92c960f0ca5f0d74`：三有效负控，保result/test.log。
- `etgm-goop-native-dirty-r19-85201-941812e73c9d495a8c439bbdeb7a37a8/result.json`：47/0；`etgm-goop853-9934395b4b174d70943f15f4084cab14`与`etgm-goop853-60931624b4074e5cb13de97e20e3de03`各为67项2旧失败。

本轮产品、资源、测试三工作树均已核路径/祖先/归属/进程及依赖后移除，所有实现已合入。独立专项与构建scratch均清理通过，仅留最小资源、结果与日志。前轮32文件、前十七轮pyc测试树及更早16文件/七根/14文件/八DLL清理拒绝保持原地，不重试或递归包含根绕过。保unitypy_site13作为当前资源提取依赖；不触local、正式插件、资源、存档配置和.codegraph。
