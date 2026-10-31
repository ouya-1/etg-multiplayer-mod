## 原生 Boss 专属房测试夹具登记

- 关联 Issue：#85
- `test_id`：`boss-presentation-ammoconda-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-ammoconda-room/`
- 专属观察器：`RealPlayBossPresentationBashellisk.cs`
- 目标楼层：2；Boss GUID：`da797878d215453abba824ff902e21b4`；原生房间名：`BashelliskRoom01`。
- 选择器：`boss-presentation-ammoconda-room`；使用 #84 的原生电梯直达目标 Boss 层，不清普通小怪，集合进门后保留原角色攻击和原生伤害。
- wrapper：`tests/fixtures/boss-presentation-ammoconda-room/run.ps1`
- 回执：`boss-presentation-ammoconda-room.json`、`boss-presentation-ammoconda-room.trace.log`、`A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`；不使用 `floor-progression.json`。
- 夹具血量上限 100，伤害/碰撞不取消；不能称为正常难度验收。
- 默认 INCOMPLETE。必须补 N1–N5 真实资源、开始、更新、停止/销毁及恢复证据，不得只凭原生清怪或 exit 0 验收。
- 将本文件内容发布到对应 Issue 的评论，保留精确 `test_id` 与目录；不能以仓库已有登记代替 Issue 登记。每 Boss 的专属目录只登记一次，后续证据追加到同一 Issue。
- 本轮生成器、命名、电梯和原攻击主体回归见 `tests/test_boss_presentation_fixture.ps1`；原生证据目录放在专属夹具 `evidence/`，不得复制其他 Boss 的观察结论。

## #318 黑化真实节段增量（2026-11-01）

- 本目录仍沿 #85 的真实2层房间路线；#318只补 `jammed-replica-body-parts` 原生前提/量具，不改变 #85/N1–N5原判据。
- wrapper 新增默认关闭的 `-ForceBlackPhantom`、`-JammedPartsTrace`。Force隐含Trace，只在A本具当前原生准入门满足时于Start前写Force flag；B没有赋值钩子。sharedMaterial只读，root与真实parts分行，缺项不补零。
- 日志复算入口：`python -I -B -X utf8 tests/analyze_bashellisk_jammed_parts.py <run> --mode forced|control --out <新文件>`，输入A/B realplay.log。exit0/1/2分别是日志判据passed/failed/blocked，不自动签产品/像素/票；三项自动验收恒false。回归 `tests/test_bashellisk_jammed_parts.py` 实际54项。
- 2026-10-31本原生 `native-forced-r1` 已取得A本具黑化、B实际节段phantom材料及两帧非根蛇身红黑可见有限证据；原分析器错串failed保留，r5对同一完整原日志严格复算通过。图片realtime/序号不能跨端定同刻；材料/renderer不代像素，未验全帧/全部件/自然性或Beholster等其它Boss，不关闭#318。
- 完整运行副本/重复图像已轮后退役，保留最小原行/四原PNG/index/身份、必要回退；旧完整回放不保证。细节与准确候选身份见 [本轮结果](../../../docs/current/issue318-jammed-parts-native-20261101.md)。不永久部署正式插件、不发布Release。

