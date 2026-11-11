# 延迟拾取会话清理

2026-11-11，refs #758；基线 `458b5d9a`。只在 `ResetPickupSession` 增加 `deferredPickupOutcomes.Clear()`，不改同局换层用的 `ClearPickupState`。

## 问题与范围

已归客机但倒地暂缓的奖励可跨会话留在延迟队列；新会话完成集合清空、编号从1开始，旧结果仍可能重建物品并写入完成集合。独立静态核验确认此可达条件链。不是每次换局必发生，未实机复现。

独立静态复核确认一行清理位置正确，不新增epoch/floor guard；普通同局换层保留待领奖励。

## 本轮检查

输出根：`%TEMP%/etgm-coin-review-1aec/reset-r1`。全部由主会话执行，**不是独立checker**。

- `tests/test_pickup_session_reset.ps1 -OutputDirectory <root>/current`：提取真实两方法，编译0、运行0，8条状态断言全部通过。
- 同一脚本 `-SourceDirectory <主检出>/src -OutputDirectory <root>/before`：与基线Pickups差异为空；编译0、运行1，8条中3条失败，检出旧队列残留。这3条不算3个缺陷。
- 主检出 `tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -OutputDirectory <root>/full -CompileTimeoutSeconds 120`：440源、0错误、73警告。
- 使用指定PowerShell 7 `-NoProfile`，各命令120000ms；原始外层命令与输出在会话工具记录，轻量结果在上述目录。

夹具把延迟元素简化为PickupOutcome，外围Clear方法用桩；只验证清理作用与同局保留，不证明Drain、新局加载或原生领取。

现有wf-checker定义要求哈希身份回执，与最新项目禁哈希规则冲突，独立执行角色仍 **BLOCKED**。不能把主会话跑测改称独立通过；PR交付保留此限制。不做实机、不部署、不发行，未用WINDOW。
