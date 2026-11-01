# #318 蛇王黑化血条补证（2026-11-01）

## 范围和基线

关联 [#318](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) 与 [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。从PR408之后的main继续，复用现役 `boss-presentation-ammoconda-room` 原生二层蛇王房和已有A-only Force前提；本轮增加默认关闭的只读血条量具，不重做已接受的节段通道。

当前分支 `test/318-bossbar-readonly-20261101`；本段候选未提交，最终产物按随后Git commit/PR记录。

## 实际执行

1. r1/r2的编译、测试及量具问题保持失败记录。修正真实enemyStates字典键、boxed Color32、合法负实例，消费者记录错frame身份后不因status=missing降级，重复实例异常可正常写JSON。
2. r3离线52项血条回归、54项旧节段回归、21项真实类型形状和完整产品/探针编译等已通过。这只验证量具与分类契约，不是血条原生/像素验收。
3. 血条第一次新双端窗口 `build/issue332-boss-current-20261101/native-forced-r1` 已结束，wrapper运行层 `NATIVE_OBSERVED_REVIEW_REQUIRED`。A/B均终结；保存豁免不代表隔离成立，也无正式插件永久部署。
4. 原生日志A307条、B289条漏 `selectedBar`、`controllers`、`wireFrame` 三嵌套键，共596条必填形状失败。实际分类exit1/failed保留；不是没有采样，也不据此判断产品HP/UI失效。

## 当前修正

- 用只服务当前DTO的普通JSON写出代 `JsonUtility.ToJson`；支持现有int/string/对象/数组，保字段和字符串转义。没有旧serializer备用分支。
- 新增真实DTO/方法切片回归 `tests/test_bashellisk_bar_json.ps1`，继续执行52/54项回归、真实编译与新双端。
- 按用户2026-11-01规则，当前checker、shared runner、参数自检、FullRun分类/回归、Boss路线和必要存档备份入口取消测试哈希计算/比较。候选用commit/PR，不再生成patch/manifest/inventory身份回执或回收统计；必要备份、owned进程管理和真实功能判据保留。

## 结果边界

- 未新增血条产品子项验收。票正文已更新：#318 `0/6（本轮+0）`、#332 `0/32（本轮+0）`，两票保持open。
- 原生有1.5秒填充动画；不由FillAmount与HP比例短时不等判bug，不把`end-of-frame`当LateUpdate执行证明，不按序号/近TickCount配A/B同刻。
- 工具的 `productAcceptance` / `pixelAcceptance` / `issueClosureEligible`仍false。原样本分类failed不被后续好样本或工具通过覆盖。
- 路线编辑者超出parser-only范围，自行四次运行route测试并删本轮system-temp输出；该自测不作为独立checker证据。调度通知显示20工具调用，编辑者自述15调用，两者未调和，不据其自述记独立验证。

## 每轮清理

第一次血条窗口已删本轮复制的BepInEx core/cache/patcher、两端复制插件、生成探针辅助程序、重复编译输入及冗余Boss截图。保A/B原日志、原failed分类/运行终态、四帧/index、失败时观察器和必要存档配置。完整窗口原样回放已退役；如需再次运行必须从新候选重新生成。未触碰正式插件/资源、local、旧保护拒绝或其它任务文件；不再统计回收字节。

独立新检查、新双端结论、票面更新与最终commit/PR将在执行后追加，不提前填通过。
