# 高延迟弹丸接纳修复

2026-11-12，refs #829，承接#8/#23时钟与弹丸剩余项。候选基线 `db5a4879`。

## 当前接收

2026-11-12，当前进度：已勾 3/3（本轮 +0）。基线已接受PR839/main `a2ab3f60`；原PR835正常融合为`2871e23c`，仅旧PROJECT_STATUS冲突保现行。实现是!SourceClock.Legacy接收门去负drift拒样本，不仅限非模型；非模型只是本轮验证场景，model-eligible仍未验。不加新资格guard，保正异常/非模型120ms外推/TTL/结束闩。实际受检`0039ae5b`：当前完整458源编译compiler0/0diag/100warnings（builder摘要），CLR28/0。四场景lastSeq64/advancing48，阶跃hold184允许存在；TRACE accepted仅投递计数，不冒接纳率。模型/warn:0抑警告，实际compile.log不存在，不补造编译原文；runner保留描述不证明文件存在。源码范围与执行原文分别限定独立确认，见[current-r1](evidence-weaknet829-20261112/current-r1/verification.md)；原db5的28/10只旧来源、后四依赖失败限制保持，不冒本轮重跑。原checker hash冲突BLOCKED保历史，旧实际执行为原会话main非编辑者，不改称独立checker。TRACE accepted只投递计数，不据此报收包率。未实机/部署/发行/WINDOW，已PR842合入并关本票/旧835，不关#8/#23。重复test.log/旧#826 DLL已核归属及无消费者后退役，保当前#829/回退#828与Git完整轻量证据；compile.log本轮未生成，不伪称删除。

## 修改

`HandlePlayerShots` 不再仅因 `mappedSource - DisplayTime` 为负且迟到超过250ms就丢弃已经过身份、描述和递增seq校验的0x77样本。仍保留正向超过250ms的原保护，以及历史同值合并、120ms外推上限、回正限速、750ms TTL和0x78结束链。没有修改offset估计器或伤害权威。

该问题在先40ms单程播种、后持续400ms的非模型弹中出现：旧代码继续刷新lastPacket，却把sequence/history留在第8包，副本停在旧外推终点。现在迟到的新样本持续更新；不声称消除了400ms网络延迟，也不要求HOLD模式归零。

## 实际执行与证据

独立编辑者交出三文件暂存候选并停止写入。指定checker只做预检后因其旧强制哈希规则与项目禁新增哈希冲突返回**BLOCKED，三项零执行**。主编排作为非编辑者执行以下三项，各一次、timeout120000ms；独立verifier随后亲读补丁、测试与原始结果：

```powershell
& $P -NoProfile -NonInteractive -File "$C\tests\test_player_shot_delay_step.ps1" -OutputDirectory "$env:TEMP\etgm-shot-delay-829-r1"
& $P -NoProfile -NonInteractive -File "$B\tests\test_player_shot_delay_step.ps1" -OutputDirectory "$env:TEMP\etgm-shot-delay-829-baseline-r1"
& $P -NoProfile -NonInteractive -File "$Main\tools\build_review_candidate.ps1" -SourceDirectory "$C\src" -OutputDirectory "$env:TEMP\etgm-829-build-r1" -CompileTimeoutSeconds 90
```

P为仓库指定PowerShell 7；C为冻结editor worktree；B为Git `db5a4879` 的九个产品源、既有lease fixture加相同候选测试，由主编排预制。

[原始测试日志、结果和命令](evidence-weaknet829-20261112/result.json)：

- 修后：compile/test/command均0，28检查0失败。主客两个阶跃序列均 `lastSeq=64 / newest=13.19 / advancingUpdates=48`。
- 修前：compile0/test1/command1，28检查10失败。主客阶跃均 `lastSeq=8 / newest=10.39 / advancingUpdates=0`；持续来包不再推进运动。后4个失败依赖已失败client对象，不能解释成10个独立产品缺陷。
- `TRACE accepted=64` 是测试投递循环计数，不是实际样本接受数；判断采用真实seq/history/运动更新断言，不引用该名称冒充收包成功率。
- 稳定40ms、首包起400ms、旧/重复seq、描述/owner拒绝、同值时间、正向异常、停流TTL及结束闩对照在修后通过。
- 完整编译457源、63资源、18引用：compiler0，100警告、0错误。底层warning原文按现役入口清理，仅保result计数，不声称全部warning原文复核。

## 独立核验与边界

独立verifier confirmed：测试原样切片真实Handle/Read/Validate/Tick/模型资格/arrival，完整编译motion/lease；CurvedProjectile替身通过真实精确类型判据进入非模型路径；实际消费和表现位置被断言，不是另一份接收模型。正负控raw和完整编译result已亲读。执行人是主编排，不能改写成独立checker运行通过。

未测模型eligible弹丸、源时钟长时停滞/重置、任意乱序混合、Unity/真实Steam/像素；限定无新反例不是全产品正确证明。未用WINDOW、未部署或发行。生成cs/exe及完整编译scratch/DLL已清理；保留最小证据和待合候选，不触碰正式插件/资源/存档、local或.codegraph。
