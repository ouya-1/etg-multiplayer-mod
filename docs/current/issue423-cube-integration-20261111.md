# #423 立方体冲撞整合

基线`7c1d0212`，原PR424 `9ee0cc93`，整合产品`609333b0`，最终测试候选`8be87ba4`。原PR的152不带回主线；协议/角标升为**233 / 0.233.0**。

只在原ZeldaChargeBehavior.Update最终Continue尾部接远端判定；全部同房合法远端按原lead/Lerp和左/右/下/上inclusive AABB判断，先写方向，再调用原Priming setter并设每帧更新。保原目标/视口/RemoteShoot钩子，不改本机扫描及后续原生前摇/伤害。Vitals采集一次IsFalling到flags bit0x02，ReadCore允许0x03；已有死亡消费仍&1。共用恢复解码可读新增位，但不声称恢复fall状态或严格瞬时配对已实现。

## 实际检查

独立执行使用指定PowerShell 7 `-NoProfile -NonInteractive`，C=`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-integ-1110`，clean `8be87ba4`。每条实际一次，无超时；以下脚本相对C。

| 命令 | timeout / exit | 结果 |
|---|---|---|
| `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory C/src -OutputDirectory TEMP/etgm-423-build-20261111-r1 -CompileTimeoutSeconds 120` | 180000ms / 0 | 422源63资源18引用，0错误73警告 |
| `python -I -B -X utf8 tests/test_cube_charge_static.py -v` | 120000ms / 0 | 4项源/顺序/位/接线检查，非IL或行为执行 |
| `tests/test_recovery_handshake.ps1 -SourceDirectory C/src -OutputRoot C/build -Label 423-r1` | 120000ms / 0 | compile/test均0，91项通过 |
| `tests/test_version_badge.ps1 -Root C -Out TEMP/etgm-423-badge-20261111-r1` | 120000ms / 0 | 42项通过，版本一致，画面未验 |

recovery新增六条逐项打印PASS：flags0/1/2/3经真实WriteVitalsCoreRecord→ReadVitalsCoreRecord保位及sequence/health；未知4/128被拒。不是空枚举/恒真范围判断。其余恢复准入、journal、生命周期是明示边界，不把91项当新冲撞运行验收。

本次runner移除旧哈希记录；公共extract_product_members仅移sha256计算，AST选择/ToFullString生成与source/span/line保持。中间`3b6db4aa`的路径函数替换漏空格在执行前已由`8be87ba4`改为直接路径值；没有将该中间提交记为已运行通过。原历史报告不改写；旧`.identity.json`文件名仅保兼容，不再新增哈希内容。

## 独立核验与缺证

产品静态限定确认：LocalVitalsReady在host要求hosting/session；远端房间/楼层/新鲜度/潜行/活体资格后排fall位，方向与原setter一致，已读死亡消费不把fall当死亡。测试静态确认六条case真实可达、invalid其它字段有效，runner仍拒编译失败、唯一summary及非零测试退出；公共抽取器没有替换产品成员。

当前出货Zelda.Update尾部IL/实际Harmony安装**未执行验证**。原PR只读IL尾ldc.i4.0/ret且无直跳尾的报告保持历史证据；反编译与字符串测试不足以证明本轮插桩实际成功。本轮不扩大为完整正确性/原生冲撞、伤害或fall严格时序结论。执行结果由独立执行方直接核日志/result后交接，静态方未代跑。

## 交付与清理

保持**0/2（本轮+0）**，按用户最新要求合入后关闭直接功能Issue及原PR入口；R1/R2缺证不勾。未实机、未用WINDOW，N/T不适用；未部署或发行。

主日志`C/build/issue423-{build,static,recovery,badge}-r1.log`；恢复输出`C/build/hn-423-r1-20261111-042000-666`保result/compile/tests日志与抽取跨度。生成源码/脚本副本/EXE已核绝对路径、祖先/重解析点、所有权、活跃进程和依赖后清理；badge入口自清，当前完整候选保留。未碰local、旧拒绝根、游戏资源/配置或他人WIP。
