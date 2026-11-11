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
