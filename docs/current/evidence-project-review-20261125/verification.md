# 联机项目审查验证

2026-11-26，第十八轮，开场基线`c8323c85`、已快进并行main`f4182d2d`，#44瞬时单目标候选compat375/plugin0.375.0、wire255。实际PR与最终验证待完成，整体Goal未完成。PowerShell7/NoProfile，无游戏/Unity/Wwise/Steam执行、部署或发行；未用WINDOW，N/T不适用。

主线产品/集成、Mill隔离表现、Faraday隔离伤害夹具、Arendt独立资源/静核、Russell独立执行。前十七轮固定在[c8323c85验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/c8323c85ee3c31c2bedd2147ff21b8cecc36ab4a/docs/current/evidence-project-review-20261125/verification.md)，保旧失败/作废/r5接受，不改写。

## 已取得证据

| 项目 | 结果 | 限制 |
|---|---|---|
| 实际资源 | 三共享包379枪/18815组件，gun537启用单一Critical替换，761默认禁用；伤害100/力150/白闪/sticky0.6/Firework | 3空脚本+1内置skin未解析，不代全游戏资产覆盖 |
| 安装程序集IL | Move原房间/active/瞄点/最近目标、ProcessEnemy原伤害8参数及HandleKnockback true,false已核 | 只读Cecil，不执行Unity |
| 伤害阶段全量构建 | 独立638源/63PNG/18引用、0错48警 | 早于表现整合，只算阶段构建 |
| 既有Combat回归 | 独立33/33、compileSuccess=true/testExit0 | 实际Before/Queue/Host/Deferred/ACK，Health/Unity/transport为模型；不代新#44行为验收 |

新候选和相邻模型的最终独立结果待补。本轮未重跑旧实机，不以旧5727作废读数作正控。

## 最小证据与清理

独占输出均在`C:/Users/admin/AppData/Local/Temp/`：

- `etgm-review18-20261126`：开场API与原#44完整正文/评论。
- `etgm-review18-resource-a56669688bc840ffb14fd2b734edd92f/resources.json`、`native-il.json`：独立资源与安装程序集IL只读结果。
- `etgm-r18-independent-combat-481f061803834128969ce362b0727c88/result.json`：33/33；生成源码/程序集由runner清理。

独立构建scratch已清，活跃三工作树暂留。第十七轮作者pyc及包含测试树、此前16文件/七根/14文件/八DLL拒绝保留，不重试、不递归整树绕过；本轮清理不触正式插件、资源、存档、local或.codegraph。
