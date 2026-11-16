# 连线与LifeOrb夹具交付

2026-11-16，refs #1131 / #1138。产品原PR1132/1139已合，本轮只接续专用夹具和LifeOrb原ACK删除语句的具名提取。两票均为当前进度：已勾0/3（本轮+0），源码已合入、实机未验。独立静态复核沿用前轮已交付结论；本轮主控承担命令执行与组合核对，不把两者合称独立测试。

| 输入与执行 | 结果 | 输出（TEMP直属目录） |
|---|---|---|
| LifeOrb最终ce3239f0，Current | 23/23 PASS、0 error、编译成功 | `lifeorb-final-0b66506e79ad4993b43141b94633d6cc` |
| 同夹具，git show真基线f34f914b | 22项精确失败、无魂1项预期通过，0 error、编译成功 | `lifeorb-final-base-4b095d2fd9804ddbaf20eb4d561be265` |
| 链电最终b75df98d，Current | 25/25 PASS、0 error、编译成功 | `etgm-chain-link-delivery-current-090ad77458a14f63ae5d63469304f4b8` |
| 同夹具，git show真基线50f973a8 | 精确16项失败/9通过，0 error、编译成功 | `etgm-chain-link-delivery-baseline-6305954b1ade4fdabf01923b83f1f291` |
| 组合adf8b505，链电Current | 25/25 PASS、0 error、编译成功 | `etgm-chain-link-combined-b3ecfaab823b43a8ad2b6fe9f28a12e8` |
| 组合adf8b505，完整产品编译 | 515源码/63PNG/18引用，0错误/103警告、compiled/ok | `etgm-weapon-fixtures-combined-build-1e0e906409f7415c97e5ec26a5cdfcbc` |

PR1141通过平台正常合并到f82037e0；PR1140正常合并到adf8b505，均保留原分支祖先。两个分支最终提交经安全检查；链电f0585474实现提交也单独检查。CRLF夹具使用Git的cr-at-eol空白口径检查，不把行尾CR误记为空格缺陷。

## 2026-11-16 合并后夹具复核

PR1148（933be259）已正常合入main 167e9816：`ChestSourceRetirementTests`补`ClientRecoveryEnvironmentHeld`桩，clover入口补三个wire依赖。只改测试维护，不改变产品行为。合并后重新执行：Chest `130/0`、exit0；Clover candidate `42/0`、team-candidate `107/0`，disabled-override 14失败、diagnostic-cap 1失败、team-legacy-or 24失败、team-no-consumer 30失败、team-live-generation 6失败、team-no-reset 3失败、team-legacy-checkpoint 3失败，全部按预期精确失败且编译exit0。完整产品编译521源/63PNG/18引用、0错误/103警告、compiled/ok。Clover运行目录由入口自清，轻量结果保留为`etgm-main167e-clover-2d6901554a1e473aa92017e0e7e31800.json`；Chest独占输出目录`etgm-main167e-chest-604102ef937a498bb947d61fd5556514`在策略检查期间被创建，删除命令被工具策略拒绝，记清理BLOCKED并保留（含生成源/EXE/result.json），未绕过、未触碰其他产物。以上仅为离线/Mono/CLR夹具与编译，不代Unity、实机、像素、Steam/LAN、四端或正常难度全流程验收，未用WINDOW。

LifeOrb执行真实transpiler/installer、房间选敌/伤害适配器、ACK前缀/确认和pending删除成员，封装为36B布局模型；没有声称执行实际外层dispatcher或完整EnvelopeCodec校验。链电执行真实mesh整类、安装器、resolver、HandleWorldEnvelope与EnvelopeCodec，Unity/tk2d/资源/池为模型。都不代Unity、原生时序、像素、Steam/LAN或四端验收；未用WINDOW，无N/T。

旧`etgm-chain-link-fixture-20261116-current-final3`/`baseline-final3`属于此前夹具形态，分别含26项和2项，不能冒充本次25项/16失败证据；旧结果保留。本次新执行以表内目录和实际stdout为准。LifeOrb runner把JSON结果输出到stdout，目录仅保证compile/test日志；没有伪造result.json。

链电三个新目录的生成源码、EXE和依赖副本由现役runner完成清理，保留日志/spans/result；完整编译scratch已由入口清理，未保留或部署DLL。两个LifeOrb新目录在清理前的所有者核验不符合当前用户SID，记清理BLOCKED并全部保留，未换方式重试。旧r48/base13/r49/base14、build2及历史链电目录未续删，来源/当前消费者未全部核实；原#987与API输入清理BLOCKED不改写。NPC集成树的两处未提交ACK提取与PR产品内容相同，仍保留原状，未以本轮交付覆盖该树。
