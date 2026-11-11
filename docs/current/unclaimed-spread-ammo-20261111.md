# 无获奖者散弹补给

2026-11-11，refs #763，基线 `5679a338`，包含彩虹箱新主线。仅在 `ApplySpreadAmmoToTeammate` 的现有资格判断排除 `winnerSlot == byte.MaxValue`。

主机/客机的无获奖者移除结果使用255，旧共享方法仍按散弹补给发队友奖励。独立静态核验已确认两端调用链；原版只在成功Pickup后发队友加成。并未证明任意具体自然销毁原因或频率，尤其不能说已登记物品会被老鼠偷走。

独立静态复核确认单点条件覆盖两端、保持0–3合法槽与销毁/广播/ACK，未另加重复caller检查。

## 验证

主会话执行（非独立checker），每条120000ms，指定PowerShell7 `-NoProfile`：

- `tests/test_unclaimed_spread_ammo.ps1 -OutputDirectory <TEMP>/etgm-coin-review-1aec/ammo-r1/current`：12项/0失败，编译0、运行0。
- 同脚本加 `-SourceDirectory <main>/src`，输出 `.../before`：main WorldLoot对5679a338差异为空；12项/2失败，只255奖励/重装记录失败，编译0、运行1。
- `tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -OutputDirectory .../full -CompileTimeoutSeconds 120`：442源0错误73警告。

切片执行真实共享补弹方法，枪与库存为桩，没有执行网络包；两端接线由独立静态复核，不冒充包测试。执行日志/结果保留轻量文件，临时程序集和提取源可再生。

独立执行角色因wf-checker旧强制哈希要求与项目禁哈希冲突仍 **BLOCKED**；静态核验不是独立跑测。未实机、未部署、未发行，未用WINDOW。

## 最新主线组合复核

基线`d960feb3`、四票候选`0f31a4ff`；保Rainbow/箱子/重置等主线。独立未编辑执行者`execute-548`用指定PowerShell7 `-NoProfile -NonInteractive -File <candidate>/tests/test_unclaimed_spread_ammo.ps1 -SourceDirectory <source> -OutputDirectory <TEMP>/etgm-network-pickup-ammo-<mode>-r1`，每条120000ms、各一次。current为candidate/src；before为从Git基线导出的最小两源码，来源见[#758组合](pickup-session-reset-20261111.md#最新主线组合复核)。

current compile0/run0 **12/0**；before compile0/run1 **12/2**，两FAIL仅`winner 255 ammo amount`与`winner 255 reload and accounting`，四pickup组均抵达正常runtime终点、无少跑。源只在共享入口加255门，不新增caller检查；真实枪/库存、广播/ACK仍未实机。本轮完整442源compile0/73警告另见[#750](issue750-steam-connection-phase-20261111.md#最新主线四票组合)，不搬旧独立编译充当前结果。

原始结果`%TEMP%/etgm-network-pickup-ammo-{current,before}-r1/{result.json,run.log}`；固定命令/日志为`%TEMP%/etgm-triage-20261110/integrated-network-pickups-pickups-r1/{checks.json,ammo-current.log,ammo-before.log,cleanup.json}`。生成CS/EXE已清，baseline最小输入验收后退役，新跑须重建。独立Opus确认共享255门及四组内部结果，baseline全文采用主控转述的独立执行checker结论，未亲读来源回执不标该项独立confirmed；cleanup未盘点。旧checker BLOCKED保留；原3/3本轮+0，未实机/部署/发行或WINDOW。
