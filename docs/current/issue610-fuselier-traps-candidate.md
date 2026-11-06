# #610 Fuselier 动态地刺候选

关联 #332 / #105，从 `54c65059` 建立独立工作树。不修改 Claude Code 会话 `7ce0d51c-08e6-417f-9a71-7b478333f34a` 的主工作区；不合并、不部署、不启动游戏。

## 产品范围

原生 `TrapSpawnerController` 在 intro 完成后异步创建四具地刺，死亡时另起销毁协程。既有 Boss 身体与静态环境表不能替代动态陷阱的出生/消失。

- 包装真实 `SpawnTrap` / `DestroyTrap`，每路协程保存自己的 poof scope、ordinal 和真实 trap 绑定，不推算计时或自行播放 Boss AI。
- 只有原生实际 `SpawnVFX` 返回对象才发送 poof；地刺按真实 `m_traps` 新项、销毁前保存的 instance id/位置记录。
- 客机从已收到的真实敌人 definition 解析 `Trap` / `PoofVfx`，原生地刺保留 `BasicTrapController` 与已有环境触发通道；definition 晚到时等待，不猜 prefab。
- trap/poof 按归属清理，换层/会话清表；观看者换房只清已知旧房对象与对应 pending，未知来源房不全清，不抢在死亡协程前销毁地刺。
- 候选 `0xF3` / 协议 201 / `0.201.0`，Event / ReliableNoNagle。各独立候选不能混装，最终整合重新核号。

## 证据与边界

全产品 compile-only 已实际成功：391 个源、63 个资源、退出码 0；没有启动 Unity。最终 traps-7 实际 wire 74 项、capture 96 项通过，总退出码 0。独立静态反驳已复核协程归属、真实 poof、空房/未知房处理与四路交错，不代原生验收。

旧专项失败保留：数组括号语法错误、capture stub 缺 `GetInstanceID` / ordinal 类型错误、两路协程期望多一个 yield、敌人 12 测试误发敌人 9 的 clear、新 prefab 的 poof 仍绑旧闭包、把 Dungeon 缺失误当成 definition 缺失而期待 pending。均按实际 fixture 根因维护，不加产品校验或更改原生时序来迁就测试；真正 pending 正控使用缺敌人 definition 的场景，切房只清旧房，不让已退休地刺复活。

原生四具地刺的位置、poof 先后、触发伤害、死亡回收与离房/换层回归仍未实机；没有可靠性的 UDP 全流程或重连当前状态证明。仅源码候选，不关闭本票或改变 #332 勾选。未用 WINDOW，无虚构 N/T、序列或时间记录。

输出仅本工作树独占 `build/332-gap-validation/`，轻量结果与 PR 保留给复核；不触碰 `local/`、游戏资源、正式插件、存档配置、他人进程或 `.codegraph/`。
