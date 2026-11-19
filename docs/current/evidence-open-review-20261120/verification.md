# 本轮独立执行索引

PR1272；初始基线b36e61bd，最终受检产品41674455，compat324/wire255。所有结论限源码/离线/编译，实机、真实Steam/LAN、异地四人、像素、正常难度和全流程未跑；未部署/发行，未用WINDOW。

| 范围 | 证据 |
|---|---|
| 全部开放票初审 | `player-review.md`、`network-review.md`、`summary-review.md`；分别15、12、16票，另主控7票，#598追加独核 |
| 湮灭 | `1159-current.json`、`1159-baseline.json`；实际24/0、基线16预期失败/8通过/0error |
| 敌弹贡献 | `491-independent.json`；102/0及12变体执行失败，编译均0 |
| 蓄力与统计 | `491-charge.json`、`491-stats.json`；28/0及基线28/8、70/0 |
| 壁链 | `509-verification.json`为独立读取原始执行记录，`509-runner.txt`为原控制台文本；不是补造缺失的runner result.json |
| 关联纹章队列 | `crest-result.json`、`crest-review.md`，129/0及8指定负控；未跑Persistence |
| 事件退休 | `events-independent.json`、`events-wiring.json`、`events-review.md`；41/0、基线41/20、接线42/0、wire52/45 |
| 图标材质 | `916-current.json/.txt`、`916-baseline.json/.txt`及四变体JSON/TXT；当前64项通过，基线和变体各命中指定失败 |
| 完整编译 | `full-build.json`；544源、0错102警告，编译入口已清scratch |

JSON中的绝对TEMP路径是当次执行位置，退役后不保证原样重放；运行须新独占输出。轻量TXT只保存本轮离线测试控制台，不是原始游戏日志。编译/行为正负控/静态核验各自记账，原生方法体抽取与真实引擎执行严格区分。

#509六场景与三负控均在清理异常前完成；原runner退出1，状态FAILED/CLEANUP_BLOCKED不改。后续报告落盘顺序修订只经AST和源码核验，未重跑。生成CS/EXE由于原拒绝仍在本机，不提交、不再尝试删除。
