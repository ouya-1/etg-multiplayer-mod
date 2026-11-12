# Goop 正常尾部重试独立核验

2026-11-12，refs #851。独立只读Opus `verify-goop851-final`；12次调查、5个源文件，无shell/Git/编译/测试/写入。

## 结论分层

**confirmed（正常分支）**：实际Publish之后，client有效ready同floor、未进入原升级门，正常replay发送未被接受时pending/reason保留；下一次仍normal分支时按0.5秒节流尝试，Sent/BufferConsumed才消费pending；holes为空且无新唤醒时静默。实际Goop/World/Mod返回与准入切片、同fixture正负控成立。

**refuted（更强外推）**：不是任意暂拒链恢复后接受都静默。Publish42后t=1、1.5两次normal WouldBlock，t=2未变signature达到原NoProgressLimit=2，进入原escalation。即使baseline-only发送Sent，仍baselineRequested/pending=true、nextAt=now，后tick继续。这是未改的原政策，不是本补丁新缺陷；22项只测一次WouldBlock→下一normal Sent，不能外推多拒跨升级门。反证保留，不扩修#851。

**unverifiable（证据边界）**：真实安装caller、Unity/floor reset/shipping policy、多拒跨升级门的运行、最新主线组合未核。完整编译结构receipt独立阅读被工具阻断，不能冒verifier已读；main执行并亲读结果为passed，来源单独记录。

## 亲读代码及行为证据

候选 `.claude/worktrees/agent-afcdff27f14a58aaa`，基线dc0e3b42，产品补丁5+/3-。Goop:2892–2907清holes/asks并arm、2951–2955置pending/reason、2734–2747same-floor不再初始化、53/3019–3022节流、3145–3171正常发送消费；definition/busy/escalation未改。World:527–540/574–587同wrap并返回TrySendTo；Mod:8103–8105/6385–6394/8115–8234含真实准入和SendResult/统计。

runner:84–145两mode同字段和完整method提取，同一fixture，无可见缺依赖或模式偷换；fixture:125–142逐字段envelope/request，158–245正常暂拒、时间门、接受/统计、holes/definition/busy/readiness。catalog/native/watchdog/metadata/SDK为显式桩。

亲读TEMP局部result及current/original raw stdout：两compile0，currentrun0=22/0、originalrun1=22/10，关键pending断言原版实红；10失败断言是相关因果链，不是10bugs。outer0/120000ms与32warnings为main报告，未亲读compiler raw；生成物清理和冻结是main执行来源。

## 独立编译receipt阅读阻断

最后一次Read针对 `C:\Users\17559\AppData\Local\Temp\etgm-goop-851-build-r1\result.json` 返回“Wasted call — file unchanged since your last Read. Refer to that earlier tool_result instead.”，没有正文。verifier此前仅亲读另一路局部result，12/12预算已尽，不重试、复制或换入口规避。main已亲读该full result：actual C/sourceHeaddc0、toolHeadfa921、458源63PNG18refs、compiler0/0diag100warnings；这是main非编辑者执行证据，不是独立verifier receipt审阅。fullcompiler/rsp已清，全文警告不可复核。

最新组合另核；没有整体正确性、native/Steam/远端接包或地面收敛验收，未WINDOW/部署/发行。候选变化后按实际影响重检。
