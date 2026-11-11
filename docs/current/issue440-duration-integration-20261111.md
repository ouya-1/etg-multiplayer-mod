# 结算用时整合

2026-11-11，refs #440 / 原PR441。基线PR743 `6db9c5fd`；组合受检`522d2976`。用时分配协议247，随后#548合入，最终协议248 / 0.248.0。按用户授权通过检查后合入、关闭对应功能票，**保2/4（本轮+0），实机R1/R2未验**。

## 合并范围

- 保留主线首领数int64（offset76–83），首次主机冻结用时float放84–87；表头88、记录268、四席整表1160、ACK60，未超过现封包预算。
- 首次Freeze在finalized前取现役RunDurationSeconds一次；finalized直接读冻结值，Republish不重取，Reset=-1。仍是Mod session的unscaled elapsed，不改为原生TIME_PLAYED。
- 外部duration只在接收边界一次检验有限值与-1/非负域，四席整表合法后落字段。保#438已合新版补正、重复ACK及#436首领字段。
- 三结算切片适配当前boss/duration字段及真实IsFinite；duration/correction补保存compile.log/test.log。DurationTests去固定245条件，仅保布局，仍编实际WireProtocol及接收版本门；没有独立packet[13]版本断言。

## 执行与核验

独立候选`4d628123`：全产品433源/63PNG/18引用，compile0、0错误73警告；duration55/0、旧基线`ede93740`55/46（compile0/test1）、boss83/0、correction39/0。独立静态核验有限confirmed。

当前组合`522d2976`由两个独立执行lane检查，每条一次：

| 检查 | 结果 | 边界 |
|---|---|---|
| 全产品440源/63PNG/18引用 | compile0，0错误/73警告，EXITED | 真实游戏引用，未执行游戏 |
| duration | compile0/test0，55/0 | Freeze/codec/Handle/view普通CLR；game/network/UI替身 |
| boss-count | compile0/test0，83/0 | 保原zero-boss else已知限制 |
| correction | compile0/test0，39/0 | 独立于duration用例的新版补正范围 |
| #517 NumberTwo回归 | compile0/test0，62/0，其中common54/0 | 合#548后补null接口；不证明复活中的原生行为 |
| 版本徽标 | 42/0，静态接线5项，0.248.0 | 非视觉验收 |
| #548友情饼 | 80/0；三负控80/1、57/25、80/11 | 详见友情饼专题，负控均compile0/test1 |

旧基线46红包含1布局/版本复合、33组三种elapsed下断言、2坏记录及10非法duration组合；无duration字段和旧84字节布局也会使复合断言失败，不等于46个独立产品缺陷。组合未重跑旧基线。duration日志自身仍标finalized receiver correction未验证，不借另一套39/0改写其范围。所有旧失败与真实缺证保留；未用WINDOW，N/T不适用。

执行命令为指定PS7 `-NoProfile -NonInteractive -File %TEMP%\etgm-triage-20261110\scripts\check_integrated_440_548.ps1 -Lane build`及`-Lane models`；外层600000ms，full180000ms/编译150s，其余每条120000ms。精确子argv、退出和原日志保留：

- `%TEMP%\etgm-triage-20261110\checks-440-r1\`（独立旧基线与当前模型）
- `%TEMP%\etgm-triage-20261110\integrated-440-548-build-r1\checks.json`
- `%TEMP%\etgm-triage-20261110\integrated-440-548-models-r1\checks.json`
- `%TEMP%\etgm-integrated-440-548-build-r1\result.json`与当前候选DLL；各模型输出目录见checks参数。

编译scratch、模型EXE与提取源由本轮runner清理，保日志/result和当前候选；旧清理拒绝与local不续删，不统计回收量。文档提交晚于受检commit时仅文档改变，不称文档tip重编译。未实机、部署或发行。
