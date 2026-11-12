# 弹丸当前源码核验

`verify-shot829-current-source`独立Opus，11调查calls/6源码，无shell/执行。最终`confirmed`只限准确范围的源码与夹具结构；原“只影响非模型分支”被反驳后撤回，不作新产品缺陷、不新增modelEligible门。

候选C `0039ae5b1ffd6f3367c689cf8d38ae99d291043b`，基线PR839 `a2ab3f60`；identity/clean和停止写入由main/checker交接，diff为主控shot829-current.diff，verifier未自行Git。

- `src/EtgMultiplayerPlayerShots.cs:747–768`实际在!SourceClock.Legacy接收门移除负drift超过250ms的拒收，之后才更新模型；并非实现只限非模型。非模型是本轮fixture覆盖场景，model-eligible行为未验。
- 678–737的序列/描述/身份、757–763的正drift拒收与TTL刷新，lease70–102、motion71–89的非递增时间合并，非模型motion305/389–401的120ms外推、shots1104的750ms TTL与1020–1046的0x78结束锁均保留；diff不改伤害权威。
- runner29–69真实AST原文切片Handle/Read/Validate/Tick/资格/arrival，完整clock/history/lease参与编译。fixture68/107的CurvedProjectile由真实精确类型资格判据拒模；187–211逐样本核seq/lastPacket/NewestTime和实际visual推进/单调/上限，不以TRACE accepted=next++当接纳率。28项结构1+4×4+5+2+4。
- 原db5结果只沿历史main非编辑者执行28/0对28/10；两阶跃lastSeq8/advancing0、后四FAIL共用已失败client。它不是本候选负控重跑。

当前checker报告编译/28项结果已收到，但本核未再读执行原文，由另一结果核接续。未model-eligible、负向源钟跳变、Unity/Harmony/Steam/像素/WINDOW；“停旧点”限持续来包情境，不承诺源消失后永久残留。无限定源码阻断，不外推整体正确性。
